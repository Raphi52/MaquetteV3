using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurEditionsDifferees;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Éditions différées » (PROC_EDT_DIFF) : les gestes du detail d'un lot (« Ne pas imprimer », « Remettre à l'impression ») et
/// « Clôturer le lot », dans la base du greffe ; le service d'impression de RIG v2 prend ensuite le lot clos. Mode d'emploi :
/// EcrivainEcran.cs ; la liste : LecteurEditionsDifferees.cs. Plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_EDT_DIFF\EDT_DIFF_LOT\ (proc_edt_diff.md, Detail OPE).
///   - « Ne pas imprimer » / « Remettre à l'impression » : la case « Ne pas imprimer » de la grille d'un lot (DataGridViewListeLot,
///     :54-60), puis TRAITER (OPE_LISTE_LOT._TraiterEditionsCochees, :53-78). Case cochee : DMNED_IMPRESSION = faux, la phase « P »
///     (pret a imprimer) redevient « E » (emis) ; case decochee sur un document non imprime : DMNED_IMPRESSION = vrai, le document
///     rejoint le groupe du lot (DMNED_NUM_GROUPE), « E » redevient « P ». RIG v2 tient ce choix en memoire et ne l'enregistre qu'a la
///     cloture (SauvegardeFinale, :83-88) ; la V3 n'a pas de memoire d'ecran : elle l'ecrit tout de suite, le document RESTANT dans son
///     groupe, barre -- l'etat que la grille de RIG v2 relit et sait defaire (_FillRow, :132-139 ; TRAITER, :66-73). Le retrait du
///     groupe (DMNED_NUM_GROUPE vide, :60) se fait a la cloture, comme la sauvegarde de RIG v2.
///   - « Clôturer le lot » (OPE_EDT_DIFF_LOT._Toolbar_ButtonClick, :64-73) : Processus.Verifier(), SauvegardeFinale (les documents
///     barres quittent le groupe, ci-dessus), puis MetierEdtDiff.Cloturer (Metier\MetierEdtDiff.cs:31-35) : phase PRET_A_IMPRIMER
///     (« P », DemandeEditionPourServices.cs:16-33) et GPIMP_DATE_FIN = maintenant, le groupe sauve -- avec l'imprimante de la liste de la
///     synthese (ultCOMBO_IMPRIMANTE lie a GPIMP_NOM_IMPRIMANTE, OPE_EDT_DIFF_LOT.cs:43) : la saisie « Imprimante » de l'ecran, si elle
///     est remplie, s'ecrit avant la cloture ;
///   - « Choisir l'imprimante » : la meme liste de la synthese, sans cloturer. RIG v2 tient le choix dans l'ecran et l'ecrit a la
///     cloture ; la V3 n'a pas de memoire d'ecran : elle l'ecrit tout de suite (GPIMP_NOM_IMPRIMANTE), comme la case « Ne pas
///     imprimer ». La liste est celle d'ULT_COMBO_IMPRIMANTE (Rig_Ult_Metier\COMBO\EDITION\ULT_COMBO_IMPRIMANTE.cs:16-23) : les
///     imprimantes d'edition du greffe (IMPRIMANTE_EDITION, par leur nom logique).
/// CONTROLES, avant toute ecriture :
///   1. un geste connu, au moins une ligne cochee ;
///   2. le geste vise sa sorte de ligne : un document (« Ne pas imprimer », « Remettre à l'impression ») ou un lot (« Clôturer le
///      lot », « Choisir l'imprimante ») -- RIG v2 porte la case sur la ligne du document et la synthese sur le lot ;
///   3. la ligne est dans un lot ouvert (les requetes de LecteurEditionsDifferees) ;
///   4. la case change (un document deja barre ne se barre pas deux fois) ;
///   5. l'imprimante saisie est une imprimante d'edition du greffe (la liste n'offre qu'elles) -- en rouge sur le champ « Imprimante » ;
///   6. la cloture : une imprimante -- « Vous devez choisir une imprimante pour pouvoir clôturer » (DoVerifier, :52-54), au mot pres,
///      en rouge sur le champ « Imprimante » comme l'ErreurValidation de RIG v2 sur sa liste, et sur la ligne du lot ;
///   7. l'imprimante reservee a Amitel (IMPED_ONLY_AMITEL, :56-58) : l'avertissement de RIG v2, sans blocage, dans le message ;
///   8. la file reservee a Amitel : cloturee par Amitel seul, et pas sur l'imprimante d'Amitel (RefusFileAmitelAsync).
/// Traces : famille « demande », « a modifie », l'impression du document, ou la phase et la date de fin du lot. Ecrivant
/// le lot, la V3 ecrit aussi ce que RIG v2 trace par une Demande « seule » validee « Clôture LOT {nom} ({n} document(s)) »
/// (OPE_LISTE_LOT._CreerDemande, :140-143) : cette demande n'est qu'une trace, remplacee par le journal des gestes (decision du chef du
/// plan) ; son libelle est l'objet de la trace.
///
///   - « Visualiser » un document du lot (DataGridViewListeLot._ColVoirDocuments_ButtonClick, :142-147 : Document.AffichageByIdDemandeEdition) :
///     rien n'est ecrit ; les documents coches viennent dans le tableau des editions du geste, ou chacun s'ouvre par la route du socle
///     (DocumentEdition, lot 5) -- lot 50 du plan-0b5d53ce (12/12/2026), VisualiserAsync.
/// </summary>
// fix-ok: pas un correctif -- lot 10 du plan-0b5d53ce (03/12/2026) ajoute le choix de l'imprimante en plusieurs passes ; cause de depart
// mesuree : la synthese de RIG v2 choisit l'imprimante du lot (OPE_EDT_DIFF_LOT.cs:43), la V3 refusait toute cloture d'un lot sans
// imprimante sans offrir de la choisir.
internal sealed class EcrivainEditionsDifferees : IEcrivainEcran
{
    public string Procedure => "PROC_EDT_DIFF";
    public string Ecran => "Éditions différées";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur, au mot pres : le bouton VALIDER relibelle « Clôturer » (OPE_EDT_DIFF_LOT.cs:26-27) et la
    /// case « Ne pas imprimer » de la grille (DataGridViewListeLot.cs:54-58), cochee ou decochee.</summary>
    internal const string Cloturer = "Clôturer le lot", NePasImprimer = "Ne pas imprimer", Remettre = "Remettre à l'impression",
                          ChoisirImprimante = "Choisir l'imprimante", Visualiser = "Visualiser";

    /// <summary>La saisie de l'ecran : la liste « Imprimante » de la synthese du lot (OPE_EDT_DIFF_LOT.Designer.cs:127, MetierTitre).</summary>
    internal const string ChampImprimante = "Imprimante";

    /// <summary>Le refus de RIG v2 sans imprimante (OPE_EDT_DIFF_LOT.DoVerifier, :53-54).</summary>
    internal const string SansImprimante = "Vous devez choisir une imprimante pour pouvoir clôturer";

    private sealed record Lot(string Groupe, string Nom, string Imprimante, int Documents);

    private sealed record Document(int Id, string Libelle, string Lot, string Groupe, bool Imprime, string Phase);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (Cloturer or NePasImprimer or Remettre or ChoisirImprimante or Visualiser)) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0)
            return IssueGeste.Refuser(nom switch
            {
                Cloturer => "Aucun lot coché : rien n'est clôturé.",
                ChoisirImprimante => "Aucun lot coché : aucune imprimante n'est choisie.",
                Visualiser => "Aucun document coché : rien n'est à visualiser.",
                _ => "Aucun document coché : rien n'est modifié.",
            });
        if (nom == Visualiser) return await VisualiserAsync(geste, ids, ct);
        return nom is Cloturer or ChoisirImprimante ? await LotsAsync(geste, nom, ids, ct) : await ImpressionAsync(geste, ids, nom == Remettre, ct);
    }

    /// <summary>
    /// « Visualiser » des documents du lot : le bouton de la ligne d'un document (DataGridViewListeLot._ColVoirDocuments_ButtonClick, :142-147),
    /// qui ouvre son document produit (Document.AffichageByIdDemandeEdition) sans rien ecrire. La V3 rend les documents coches dans le tableau
    /// des editions du geste (ResultatGeste.Editions), ou chacun s'ouvre par la route du socle (RoutesEcransGeneres.DocumentEdition : PDF dans
    /// l'appli, Word sinon -- decision du chef du lot 5) ; un document que le service d'edition de RIG v2 n'a pas encore produit le dit. Rien
    /// n'est ecrit dans la base du greffe : la seule trace est celle du journal des gestes (« a ouvert »). Lot 50 du plan-0b5d53ce.
    /// </summary>
    private static async Task<IssueGeste> VisualiserAsync(GesteEnCours geste, string[] ids, CancellationToken ct)
    {
        var documents = new List<Document>();
        foreach (var id in ids)
        {
            if (!id.StartsWith("E-", StringComparison.Ordinal))
                return IssueGeste.Refuser($"« {Visualiser} » vaut pour un document du lot, pas pour le lot lui-même ({id}) : dépliez le lot dans « {Documents} ».");
            if (await DocumentAsync(geste, id, ct) is not { } d) return IssueGeste.Refuser($"Document introuvable parmi ceux des lots ouverts ({id}).");
            documents.Add(d);
        }
        var editions = new List<EditionGeste>();
        foreach (var d in documents)
        {
            await using var r = await geste.LireAsync("""
                SELECT ISNULL(DMNED_DESIGNATION_DESTINATAIRE, '') AS Destinataire, ISNULL(DMNED_LOT, '') AS Lot,
                       CONVERT(bit, CASE WHEN DMNED_NUM_DOCUMENT_EDITION IS NULL THEN 0 ELSE 1 END) AS Produite
                FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id
                """, ct, new SqlParameter("@id", d.Id));
            if (!await r.ReadAsync(ct)) continue;
            var produite = Convert.ToBoolean(r["Produite"], CultureInfo.InvariantCulture);
            editions.Add(new EditionGeste(d.Libelle, FormeLigne.Texte(r, "Destinataire"), FormeLigne.Texte(r, "Lot"),
                produite ? "produit" : "pas encore produit par le service d'édition de RIG v2") { IdEdition = d.Id, Produite = produite });
        }
        var traces = documents.Select(d => new TraceGeste("demande", $"le document « {d.Libelle} » du lot {d.Lot}",
            d.Id.ToString(CultureInfo.InvariantCulture), "a ouvert", null, null)).ToArray();
        var ouvrables = editions.Count(e => e.Produite);
        var message = documents.Count == 1
            ? ouvrables == 1 ? $"Document « {documents[0].Libelle} » du lot {documents[0].Lot} : ouvrez-le dans le tableau des éditions."
                             : $"Le document « {documents[0].Libelle} » du lot {documents[0].Lot} n'est pas encore produit par le service d'édition de RIG v2 : rien à ouvrir."
            : $"{documents.Count} documents : {ouvrables} à ouvrir dans le tableau des éditions"
              + (ouvrables < documents.Count ? $", {documents.Count - ouvrables} pas encore produit(s) par le service d'édition de RIG v2." : ".");
        return new IssueGeste.Fait(message, traces, [.. documents.Select(d => "E-" + d.Id.ToString(CultureInfo.InvariantCulture))]) { Editions = [.. editions] };
    }

    /// <summary>« Ne pas imprimer » (<paramref name="imprimer"/> faux) ou « Remettre à l'impression » sur des documents (TRAITER).</summary>
    private static async Task<IssueGeste> ImpressionAsync(GesteEnCours geste, string[] ids, bool imprimer, CancellationToken ct)
    {
        var nom = imprimer ? Remettre : NePasImprimer;
        var documents = new List<Document>();
        foreach (var id in ids)
        {
            if (!id.StartsWith("E-", StringComparison.Ordinal))
                return IssueGeste.Refuser($"« {nom} » vaut pour un document du lot, pas pour le lot lui-même ({id}) : dépliez le lot dans « {Documents} ».");
            if (await DocumentAsync(geste, id, ct) is not { } d) return IssueGeste.Refuser($"Document introuvable parmi ceux des lots ouverts ({id}).");
            if (d.Imprime == imprimer)
                return IssueGeste.Refuser(imprimer ? $"Le document « {d.Libelle} » du lot {d.Lot} est déjà à imprimer."
                                                   : $"Le document « {d.Libelle} » du lot {d.Lot} est déjà marqué « Ne pas imprimer ».");
            documents.Add(d);
        }

        var traces = new List<TraceGeste>();
        foreach (var d in documents)
        {
            // _TraiterEditionsCochees (:58-73) : la phase P <-> E, l'impression ; le groupe reste (voir l'en-tete).
            var phase = imprimer ? (d.Phase == "E" ? "P" : d.Phase) : (d.Phase == "P" ? "E" : d.Phase);
            await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_IMPRESSION = @i, DMNED_PHASE_TRAITEMENT = @p, DMNED_NUM_GROUPE = @g WHERE DMNED_ID_DMNED = @id",
                ct, new SqlParameter("@i", imprimer), new SqlParameter("@p", (object?)NullSiVide(phase) ?? DBNull.Value), new SqlParameter("@g", d.Groupe),
                new SqlParameter("@id", d.Id));
            traces.Add(new TraceGeste("demande", $"le document « {d.Libelle} » du lot {d.Lot}", d.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string> { ["Impression"] = d.Imprime ? "à imprimer" : "ne pas imprimer", ["Phase"] = d.Phase },
                new Dictionary<string, string> { ["Impression"] = imprimer ? "à imprimer" : "ne pas imprimer", ["Phase"] = phase }));
        }
        var n = documents.Count;
        var message = imprimer
            ? (n > 1 ? $"{n} documents remis à l'impression" : $"Document « {documents[0].Libelle} » remis à l'impression") + "."
            : n > 1 ? $"{n} documents marqués « Ne pas imprimer » : ils quitteront leur lot à sa clôture."
                    : $"Document « {documents[0].Libelle} » marqué « Ne pas imprimer » : il quittera le lot à sa clôture.";
        return IssueGeste.Ecrit(message, [.. documents.Select(d => "E-" + d.Id.ToString(CultureInfo.InvariantCulture))], [.. traces]);
    }

    /// <summary>« Clôturer le lot » ou « Choisir l'imprimante » sur des lots : la saisie « Imprimante » (la liste de la synthese) controlee
    /// puis ecrite, et pour la cloture, la fermeture du lot.</summary>
    private static async Task<IssueGeste> LotsAsync(GesteEnCours geste, string nom, string[] ids, CancellationToken ct)
    {
        var saisie = geste.Demande.Valeurs.GetValueOrDefault(ChampImprimante)?.Trim() ?? "";
        string? imprimante = null;
        if (saisie.Length > 0)
        {
            imprimante = await ImprimanteAsync(geste, saisie, ct);
            if (imprimante is null)
                return IssueGeste.Refuser(new ChampEnErreur(ChampImprimante, $"« {saisie} » n'est pas une imprimante d'édition du greffe : choisissez-la dans la liste des imprimantes."));
        }
        else if (nom == ChoisirImprimante)
            return IssueGeste.Refuser(new ChampEnErreur(ChampImprimante, "Choisissez l'imprimante du lot : la liste des imprimantes d'édition du greffe."));

        var lots = new List<Lot>();
        foreach (var id in ids)
        {
            if (id.StartsWith("E-", StringComparison.Ordinal))
                return IssueGeste.Refuser($"« {nom} » se joue sur la ligne du lot (« {LotsOuverts} »), pas sur un de ses documents ({id}).");
            Lot? lot = null;
            await using (var r = await geste.LireAsync(Requete.Replace("/*groupe*/", "AND g.GPIMP_NUM_GROUPE = @g", StringComparison.Ordinal),
                             ct, new SqlParameter("@plafond", 1), new SqlParameter("@g", id)))
                if (await r.ReadAsync(ct))
                    lot = new Lot(FormeLigne.Texte(r, "GPIMP_NUM_GROUPE"), FormeLigne.Texte(r, "LOT_NOM"), FormeLigne.Texte(r, "GPIMP_NOM_IMPRIMANTE"),
                                  Convert.ToInt32(r["NB"], CultureInfo.InvariantCulture));
            if (lot is null) return IssueGeste.Refuser($"Lot introuvable parmi les lots d'éditions différées ouverts ({id}).");
            lots.Add(lot);
        }
        if (nom == Cloturer && await RefusFileAmitelAsync(geste, lots, imprimante, ct) is { } refusAmitel) return refusAmitel;
        // DoVerifier (:52-54) : la liste vide, en rouge sur le champ, et chaque lot sans imprimante sur sa ligne.
        if (nom == Cloturer && imprimante is null && lots.Where(l => l.Imprimante.Length == 0).ToList() is { Count: > 0 } sansImprimante)
            return IssueGeste.Refuser(SansImprimante, [new ChampEnErreur(ChampImprimante, SansImprimante), .. sansImprimante.Select(l => IssueGeste.Ligne(l.Groupe, SansImprimante))]);
        if (nom == ChoisirImprimante && lots.All(l => l.Imprimante == imprimante))
            return IssueGeste.Refuser(lots.Count > 1 ? $"Ces lots ont déjà l'imprimante « {imprimante} »." : $"Le lot {lots[0].Nom} a déjà l'imprimante « {imprimante} ».");

        // L'imprimante choisie, ecrite comme la sauvegarde du groupe de RIG v2 (LotGroupeImpression.Sauve, MetierEdtDiff.cs:34).
        var traces = new List<TraceGeste>();
        if (imprimante is not null)
            foreach (var l in lots.Where(l => l.Imprimante != imprimante))
            {
                await geste.EcrireAsync("UPDATE v2.GROUPE_IMPRESSION SET GPIMP_NOM_IMPRIMANTE = @i WHERE GPIMP_NUM_GROUPE = @g AND GPIMP_DATE_FIN IS NULL", ct,
                    new SqlParameter("@i", imprimante), new SqlParameter("@g", l.Groupe));
                traces.Add(new TraceGeste("demande", $"l'imprimante du lot {l.Nom}", l.Groupe, "a modifie",
                    new Dictionary<string, string> { ["Imprimante"] = l.Imprimante }, new Dictionary<string, string> { ["Imprimante"] = imprimante }));
            }
        var choisis = imprimante is null ? lots : [.. lots.Select(l => l with { Imprimante = imprimante })];
        if (nom == ChoisirImprimante)
        {
            var amitelChoisie = await ImprimanteAmitelAsync(geste, imprimante!, ct);
            var n = traces.Count;
            return IssueGeste.Ecrit((n > 1 ? $"Imprimante « {imprimante} » choisie pour {n} lots." : $"Imprimante « {imprimante} » choisie pour le lot {lots.First(l => l.Imprimante != imprimante).Nom}.")
                                    + (amitelChoisie ? " Attention, l'imprimante choisie est l'imprimante d'Amitel." : ""),
                                    [.. lots.Select(l => l.Groupe)], [.. traces]);
        }
        return await CloturerAsync(geste, choisis, traces, ct);
    }

    private static async Task<IssueGeste> CloturerAsync(GesteEnCours geste, List<Lot> lots, List<TraceGeste> traces, CancellationToken ct)
    {
        var amitel = new List<string>();
        var retires = 0;
        foreach (var l in lots)
        {
            // SauvegardeFinale (:83-88) : un document barre quitte le groupe (_TraiterEditionsCochees, :59-60).
            retires += await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_GROUPE = NULL WHERE DMNED_NUM_GROUPE = @g AND DMNED_IMPRESSION = 0",
                ct, new SqlParameter("@g", l.Groupe));
            await geste.EcrireAsync("UPDATE v2.GROUPE_IMPRESSION SET GPIMP_PHASE_TRAITEMENT = @p, GPIMP_DATE_FIN = @fin WHERE GPIMP_NUM_GROUPE = @g AND GPIMP_DATE_FIN IS NULL",
                ct, new SqlParameter("@p", PhasePret), new SqlParameter("@fin", geste.Maintenant), new SqlParameter("@g", l.Groupe));
            if (await ImprimanteAmitelAsync(geste, l.Imprimante, ct)) amitel.Add(l.Imprimante);
            traces.Add(new TraceGeste("demande", $"Clôture LOT {l.Nom} ({l.Documents} document(s))", l.Groupe, "a modifie",
                new Dictionary<string, string> { ["Phase"] = "en préparation", ["Date de fin"] = "" },
                new Dictionary<string, string> { ["Phase"] = LibellePhase(PhasePret), ["Date de fin"] = FormeLigne.Date(geste.Maintenant) }));
        }
        var n = lots.Count;
        var message = (n > 1 ? $"{n} lots clôturés" : $"Lot {lots[0].Nom} clôturé") + " : prêt à imprimer, le service d'impression de RIG v2 le prend."
                    + (retires == 0 ? "" : retires > 1 ? $" {retires} documents marqués « Ne pas imprimer » quittent le lot." : " 1 document marqué « Ne pas imprimer » quitte le lot.")
                    + (amitel.Count == 0 ? "" : $" Attention, l'imprimante choisie est l'imprimante d'Amitel ({string.Join(", ", amitel.Distinct())}).");
        return IssueGeste.Ecrit(message, [.. lots.Select(l => l.Groupe)], [.. traces]);
    }

    /// <summary>La file réservée à Amitel (nom de lot en « AMI », GroupeImpression.cs:147-158) ne se clôture que par Amitel, et jamais sur son imprimante : elle est au greffe
    /// (OPE_EDT_DIFF_LOT._ClotureAutorisee, 2026.6.6). Les autres files gardent le simple avertissement.</summary>
    private static async Task<IssueGeste?> RefusFileAmitelAsync(GesteEnCours geste, List<Lot> lots, string? imprimante, CancellationToken ct)
    {
        foreach (var l in lots.Where(l => l.Nom.StartsWith("AMI", StringComparison.OrdinalIgnoreCase)))
        {
            if (!geste.Agent.EstAmitel) return IssueGeste.Refuser(FileAmitel, [IssueGeste.Ligne(l.Groupe, FileAmitel)]);
            if (await ImprimanteAmitelAsync(geste, imprimante ?? l.Imprimante, ct)) return IssueGeste.Refuser(FileAmitelImprimante, [new ChampEnErreur(ChampImprimante, FileAmitelImprimante), IssueGeste.Ligne(l.Groupe, FileAmitelImprimante)]);
        }
        return null;
    }

    private const string FileAmitel = "Cette file est réservée à Amitel : seul un utilisateur Amitel peut la clôturer.",
                         FileAmitelImprimante = "La clôture d'une file Amitel ne peut pas imprimer sur l'imprimante d'Amitel. Choisissez une autre imprimante avant de clôturer.";

    /// <summary>Le document « E-&lt;id&gt; » d'un lot ouvert ; null sinon.</summary>
    private static async Task<Document?> DocumentAsync(GesteEnCours geste, string id, CancellationToken ct)
    {
        if (!int.TryParse(id.AsSpan(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return null;
        await using var r = await geste.LireAsync(RequeteDocuments.Replace("/*document*/", "AND e.DMNED_ID_DMNED = @id", StringComparison.Ordinal), ct,
                                                  new SqlParameter("@plafond", 1), new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        var libelle = FormeLigne.Texte(r, "DMNED_LIBELLE_DOCUMENT");
        return new Document(n, libelle.Length > 0 ? libelle : $"Document {n}", FormeLigne.Texte(r, "LOT_NOM"), FormeLigne.Texte(r, "GPIMP_NUM_GROUPE"),
                            r["DMNED_IMPRESSION"] is not bool b || b, FormeLigne.Texte(r, "DMNED_PHASE_TRAITEMENT"));
    }

    private static string? NullSiVide(string s) => s.Length == 0 ? null : s;

    /// <summary>L'imprimante d'edition du greffe de ce nom logique (la liste ULT_COMBO_IMPRIMANTE : IMPED_NOM_LOGIQUE, sans casse) ; null
    /// si elle n'y est pas (une base sans la table, un banc, n'en a aucune).</summary>
    private static async Task<string?> ImprimanteAsync(GesteEnCours geste, string saisie, CancellationToken ct)
    {
        await using (var existe = await geste.LireAsync("SELECT CONVERT(bit, CASE WHEN OBJECT_ID(N'v2.IMPRIMANTE_EDITION') IS NULL THEN 0 ELSE 1 END)", ct))
            if (!await existe.ReadAsync(ct) || !existe.GetBoolean(0)) return null;
        await using var r = await geste.LireAsync("SELECT TOP (1) IMPED_NOM_LOGIQUE FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE = @i", ct,
                                                  new SqlParameter("@i", saisie));
        return await r.ReadAsync(ct) ? r.GetString(0) : null;
    }

    /// <summary>Vrai si <paramref name="imprimante"/> est une imprimante reservee a Amitel (ImprimanteLot2.IMPED_ONLY_AMITEL, :56-58).</summary>
    private static async Task<bool> ImprimanteAmitelAsync(GesteEnCours geste, string imprimante, CancellationToken ct)
    {
        // Une base sans la table (un banc) n'a pas d'imprimante d'Amitel : la table se teste avant d'etre lue (un SELECT qui la nomme
        // echoue a la compilation quand elle manque).
        await using (var existe = await geste.LireAsync("SELECT CONVERT(bit, CASE WHEN OBJECT_ID(N'v2.IMPRIMANTE_EDITION') IS NULL THEN 0 ELSE 1 END)", ct))
            if (!await existe.ReadAsync(ct) || !existe.GetBoolean(0)) return false;
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE = @i AND IMPED_ONLY_AMITEL = 1",
                                                  ct, new SqlParameter("@i", imprimante));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }


    /// <summary>Les phases d'un groupe d'impression (DemandeEditionPourServices.cs, GroupeImpression.cs:175-180).</summary>
    private const string PhaseInitial = "I", PhasePret = "P", PhaseEnCoursEmission = "PT", PhaseEmis = "E";

    /// <summary>Le libelle de la phase dans RIG v2 (GroupeImpression.Phase) : toute phase inconnue est « Erreur ».</summary>
    private static string LibellePhase(string phase) => phase switch
    {
        PhaseEmis => "Emis",
        PhasePret => "Prêt à l'émission",
        PhaseEnCoursEmission => "En cours d'émission",
        PhaseInitial => "Initial",
        _ => "Erreur",
    };
}
