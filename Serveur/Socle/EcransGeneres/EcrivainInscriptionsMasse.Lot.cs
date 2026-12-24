using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.InscriptionsMasseV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES GESTES DU LOT ENTIER d'INS_M (LotsInscription.cls) : ValiderLot, FacturerLot, ImprimerBordereau. Chaque geste cree la demande INS_M qui le nomme
/// (« Validation lot n° E... », « Facturation lots n° ... », « Impression lot n° ... ») ; la validation cree en plus une demande par inscription.
/// </summary>
internal sealed partial class EcrivainInscriptionsMasse
{
    /// <summary>LotsInscription.cls:545 : au-dela de 60 inscriptions, le lot se valide sans ses bordereaux ; on les imprime ensuite.</summary>
    private const int BordereauxMax = 60;

    /// <summary>Les quatre cases « Impression des bordereaux » (ListeTypeImpression.vb), dans l'ordre du reglage IM_EDITER_BORDEREAU.</summary>
    internal const string BordereauxEnAttente = "Inscriptions en attente de validation dans RIG", BordereauxAcceptees = "Inscriptions validées acceptées",
        BordereauxRejetees = "Inscriptions validées rejetées", BordereauxReservees = "Inscriptions réservées";

    private static async Task<(List<Lot> Lots, IssueGeste? Refus)> LotsVisesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = geste.Demande.Ids.Select(x => Identifiant(x, PrefixeLot)).OfType<int>().Distinct().ToArray();
        if (ids.Length == 0) return ([], IssueGeste.Refuser("Cochez au moins un lot."));
        var lots = await LotsAsync(geste.Base, geste.Transaction, ids, ct);
        return lots.Count == ids.Length ? (lots, null) : ([], IssueGeste.Refuser("Un lot n'est plus dans la base du greffe : relisez la liste."));
    }

    private static string Cle(Lot lot) => PrefixeLot + lot.Id.ToString(CultureInfo.InvariantCulture);
    private static string Texte(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>La demande INS_M (modLesInsert.bas, CreerAffaireArriveeDemandeLigneRappGene et CreerDemandePourValidation) : son affaire et son arrivee au libelle du
    /// processus, sa ligne du rapport. <paramref name="sortie"/> : l'etat de l'inscription, « N » pour une rejetee dont la demande est retournee (« O »).</summary>
    private static async Task<(CreationV2.DemandeCreee? Demande, string? Refus)> DemandeAsync(GesteEnCours geste, string nom, string etat, string sortie, string? numeros, bool facture,
        CancellationToken ct, string? indicatif = null, int? idInscription = null, int? idFormalite = null)
    {
        var (demande, refus) = await CreationV2.CreerDemandeAsync(geste, CodeProcessus, etat, ct);
        if (demande is null) return (null, refus);
        var (_, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, demande.Id, CodeProcessus, sortie, ct);
        if (refusArrivee is not null) return (null, refusArrivee);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_LES_NUMEROS = LEFT(@numeros, 128), DMND_NUM_INDICATIF = @indicatif, DMND_ID_INSCR = @inscription, DMND_ID_FMEDT = @formalite,
                DMND_LIBELLE = @libelle, DMND_LIBELLE_ECRAN = @libelle, DMND_FOCUS = 1, DMND_ETAT_PROSS = '1', DMND_ARRIVEE_SAISIE = 0, DMND_EDITION = 1, DMND_INHIBEE = 0, DMND_FACTURE = @facture,
                DMND_DATE_VALIDATION = @validation WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", nom), new SqlParameter("@numeros", (object?)numeros ?? DBNull.Value), new SqlParameter("@indicatif", (object?)indicatif ?? DBNull.Value),
            new SqlParameter("@inscription", (object?)idInscription ?? DBNull.Value), new SqlParameter("@formalite", (object?)idFormalite ?? DBNull.Value), new SqlParameter("@libelle", Libelle),
            new SqlParameter("@facture", facture), new SqlParameter("@validation", etat == "V" ? geste.Maintenant : DBNull.Value), new SqlParameter("@id", demande.Id));
        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @libelle, AFFRE_ID_UTLST_CREATION = (SELECT DMND_ID_UTLST FROM v2.DEMANDE WHERE DMND_ID_DMND = @id) WHERE AFFRE_ID_AFFRE = @affaire", ct,
            new SqlParameter("@libelle", Libelle), new SqlParameter("@id", demande.Id), new SqlParameter("@affaire", demande.IdAffaire));
        await geste.EcrireAsync("UPDATE v2.ARRIVEE SET ARRV_NOM = @libelle WHERE ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM v2.DEMANDE WHERE DMND_ID_DMND = @id)", ct,
            new SqlParameter("@libelle", Libelle), new SqlParameter("@id", demande.Id));
        return (demande, null);
    }

    /// <summary>Le dossier de la demande : l'inscription recue, au sequenceur 3E (CreerDossierDemande).</summary>
    private static Task<int> LierAsync(GesteEnCours geste, int idDemande, Recue i, CancellationToken ct)
        => geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
        {
            ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = "3E", ["DSSDM_VALEUR_SEQUENCEUR"] = Texte(i.Id),
        }, ct);

    /// <summary>« lot n° E1 », « lots n° E1, E2 » : le nom des demandes et des references (LotsInscription.cls).</summary>
    private static string Nommer(string avant, IReadOnlyCollection<Lot> lots, string apres = "")
        => $"{avant} lot{(lots.Count > 1 ? "s" : "")}{apres} n° {string.Join(", ", lots.Select(l => l.Numero))}".Trim();

    // -------------------------------------------------------------------------------------------- VALIDER LE LOT DANS RIG

    /// <summary>Ce que le type d'une inscription recue donne a l'inscription ecrite (Inscriptions.cls, Charger : INSCRIPTION_PARAMETRE a la date de travail WINS).</summary>
    private sealed record ReglesDuType(string Serie, int Annees, int Mois, bool Renouvelable);

    private static async Task<IssueGeste> ValiderAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (lots, refus) = await LotsVisesAsync(geste, ct);
        if (refus is not null) return refus;
        var travail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        var recues = (await RecuesAsync(geste.Base, geste.Transaction, [.. lots.Select(l => l.Id)], true, ct)).ToLookup(i => i.IdLot);
        // Les controles de RIG v2 (Charger, Inscription.cls VerifierValeursObligatoires, modLesInsert.bas VerifierValeursObligatoiresDebiteur), tous avant d'ecrire : un lot
        // refuse est rouge, avec l'inscription en cause ; les autres partent.
        var regles = new Dictionary<string, ReglesDuType>(StringComparer.Ordinal);
        var rouges = new List<ChampEnErreur>();
        var bons = new List<Lot>();
        foreach (var lot in lots)
        {
            var motif = lot.Fige ? "Le lot en cours de validation a déjà été validé dans RIG. Il ne peut pas être revalidé."
                : lot.Etat != "T" || recues[lot.Id].Any(i => i.Etat is not ("V" or "N" or "R")) ? "Le lot en cours de validation n'a pas été traité. Traiter toutes les inscriptions du lot avant de valider dans RIG."
                : lot.NomCreancier.Length == 0 ? "Aucun créancier n'est associé au lot." : null;
            foreach (var i in recues[lot.Id])
            {
                if (motif is not null) break;
                if (i.Type.Length > 0 && !regles.ContainsKey(i.Type))
                {
                    async Task<string> P(string nom) => await EcrivainInscriptionsEndettement.ParametreAsync(geste, i.Type, nom, travail, ct) ?? "";
                    regles[i.Type] = new(await P("TypeNumeroMetier"), EcrivainInscriptionsEndettement.Entier(await P("NbAnneeDeValidite")),
                        EcrivainInscriptionsEndettement.Entier(await P("NbMoisDeValidite")), await P("IsRenouvelable") == "1");
                }
                motif = Defaut(i, regles.GetValueOrDefault(i.Type)) is { } defaut ? $"Inscription {i.Numero} : {defaut}" : null;
            }
            if (motif is null) bons.Add(lot); else rouges.Add(IssueGeste.Ligne(Cle(lot), motif));
        }
        if (bons.Count == 0) return IssueGeste.Refuser([.. rouges]);

        var mode = (await FacturationV2.ReglageAsync(geste, "IM_EDITER_BORDEREAU", ct) ?? "").Trim();
        var editions = await MaquettesAsync(geste, ct);
        var traces = new List<TraceGeste>();
        var demandes = new List<int>();
        var (acceptees, rejetees, sansBordereaux) = (0, 0, 0);
        foreach (var lot in bons)
        {
            Recue[] lignes = [.. recues[lot.Id]];
            var (globale, refusDemande) = await DemandeAsync(geste, Nommer("Validation", [lot]), "V", "V", lot.Numero, true, ct);
            if (globale is null) return IssueGeste.Refuser(refusDemande!);
            demandes.Add(globale.Id);
            if (lignes.Length > BordereauxMax) sansBordereaux++;
            else
            {
                Recue[] imprimees = [.. lignes.Where(i => i.Etat switch { "V" => Coche(mode, 1), "N" => Coche(mode, 2), "R" => Coche(mode, 3), _ => false })];
                foreach (var i in imprimees) await BordereauAsync(geste, globale, lot, i, editions[i.Etat], ct);
                if (imprimees.Length > 0) await LierAsync(geste, globale.Id, imprimees[^1], ct);
            }
            var creees = new List<object>();
            foreach (var i in lignes)
            {
                var (numero, refusLigne) = await ValiderLigneAsync(geste, lot, i, regles[i.Type], ct);
                if (refusLigne is not null) return IssueGeste.Refuser(refusLigne);
                if (i.Etat == "N") rejetees++; else acceptees++;
                creees.Add(new { Recue = i.Numero, Decision = LibelleDecision(i.Etat), Inscription = numero });
            }
            await geste.EcrireAsync("""
                UPDATE v2.EDI_IM_LOT SET IMLOT_ETAT_TRAITEMENT = 'V', IMLOT_ID_UTLST = (SELECT DMND_ID_UTLST FROM v2.DEMANDE WHERE DMND_ID_DMND = @demande) WHERE IMLOT_ID_IMLOT = @lot
                """, ct, new SqlParameter("@demande", globale.Id), new SqlParameter("@lot", lot.Id));
            traces.Add(new TraceGeste("demande", $"le lot d'inscriptions {lot.Numero}", Texte(lot.Id), "a modifie", new { Etat = LibelleEtat(lot.Etat) },
                new { Etat = LibelleEtat("V"), Demande = globale.Numero, Inscriptions = creees }));
        }
        var message = $"{Nommer("", bons, " validé" + (bons.Count > 1 ? "s" : "") + " dans RIG :")} -- {acceptees} inscription{(acceptees > 1 ? "s" : "")} créée{(acceptees > 1 ? "s" : "")}, {rejetees} rejetée{(rejetees > 1 ? "s" : "")}."
                      + (sansBordereaux > 0 ? " Le lot contient plus de 60 inscriptions : ses bordereaux ne sont pas édités, imprimez-les depuis la liste." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. bons.Select(Cle)]) { Erreurs = [.. rouges], Editions = await EditionsV2.DuGesteAsync(geste, demandes, ct) };
    }

    /// <summary>Ce qui empeche d'ecrire l'inscription <paramref name="i"/>, au message de RIG v2 ; null si rien.</summary>
    private static string? Defaut(Recue i, ReglesDuType? regles)
    {
        if (i.Type.Length == 0) return "le type d'inscription est vide.";
        if (i.Date is null) return "la date d'inscription est vide.";
        if (regles is null || regles.Serie.Length == 0) return $"la file de numérotation du type {i.Type} est vide.";
        if (i.Etat == "N") return i.LibelleMotif.Length == 0 ? "le motif du rejet est vide." : null;
        if (i.Debiteurs.Length == 0) return "aucun débiteur.";
        foreach (var d in i.Debiteurs)
        {
            if (d.IdEntreprise is null) return "il n'y a pas d'entreprise sélectionnée pour le débiteur.";
            if (!d.EntrepriseConnue) return "l'entreprise ciblée n'existe plus.";
            if (d.Designation.Length + d.Denomination.Length == 0) return "la désignation et la dénomination sont vides pour le débiteur.";
        }
        return null;
    }

    /// <summary>Une inscription du lot (ValiderLot) : acceptee, sa creance, l'inscription et ses deux numeros, sa formalite, son bien, sa note, son creancier et ses debiteurs ;
    /// puis, acceptee ou rejetee, sa demande -- retournee avec son motif pour une rejetee. Rend le numero d'inscription.</summary>
    private static async Task<(string? Numero, string? Refus)> ValiderLigneAsync(GesteEnCours geste, Lot lot, Recue i, ReglesDuType regles, CancellationToken ct)
    {
        int? idInscription = null, idFormalite = null;
        string? numero = null, registre = null;
        var date = i.Date!.Value.Date;
        if (i.Etat is "V" or "R")
        {
            int? idCreance = null;
            if (i.Montant is not null || (i.Type == "R" && i.Expiration is not null))
                idCreance = await EcrivainInscriptionsEndettement.EcrireCreanceAsync(geste, i.Montant is null ? null : i.Monnaie, i.Montant, i.Type is "C" or "L" or "R" ? i.Expiration : null, ct);
            (numero, var refus) = await CreationV2.NumeroAsync(geste, regles.Serie, date.Year, ct);
            if (numero is null) return (null, refus);
            (registre, refus) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, date.Year, ct);
            if (registre is null) return (null, refus);
            idInscription = await EcrivainInscriptionsEndettement.EcrireInscriptionAsync(geste,
                new(i.Type, numero, registre, date, date.AddMonths(regles.Mois).AddYears(regles.Annees), date, regles.Renouvelable) { IdCreance = idCreance }, ct);
            idFormalite = await EcrivainInscriptionsEndettement.EcrireFormaliteAsync(geste, idInscription.Value, date, registre, "1", ct);
            if (i.Description.Length > 0) await EcrivainInscriptionsEndettement.EcrireBienAsync(geste, idInscription.Value, null, i.Description, null, ct);
            if (i.DateCommentaire is { } dateCommentaire && i.Commentaire.Length > 0)
                await geste.InsererAsync("v2.ZONE_NOTE", "ZNNT_ID_ZNNT", new Dictionary<string, object?>
                {
                    ["ZNNT_ID_INSCR"] = idInscription, ["ZNNT_DATE"] = dateCommentaire, ["ZNNT_TEXTE"] = i.Commentaire, ["ZNNT_PUBLIABLE"] = i.Publiable,
                }, ct);
            await geste.InsererAsync("v2.CREANCIER", "CREND_ID_CREND", new Dictionary<string, object?>
            {
                ["CREND_ID_INSCR"] = idInscription, ["CREND_ID_ADRBS"] = lot.AdresseCreancier, ["CREND_NUM_ORDRE"] = (short)1, ["CREND_SUBROGE"] = false, ["CREND_RESOLUTION"] = false,
                ["CREND_CIVILITE"] = Vide(lot.CiviliteCreancier), ["CREND_NOM"] = lot.NomCreancier,
            }, ct);
            foreach (var d in i.Debiteurs)
            {
                var idDebiteur = await geste.InsererAsync("v2.DEBITEUR_END", "DBEND_ID_DBEND", new Dictionary<string, object?>
                {
                    ["DBEND_ID_RPRTR"] = d.IdEntreprise, ["DBEND_ID_INSCR"] = idInscription, ["DBEND_ID_ADRBS"] = d.IdAdresse, ["DBEND_NUM_ORDRE"] = d.Ordre, ["DBEND_CIVILITE"] = Vide(d.Civilite),
                    ["DBEND_DESIGNATION"] = Vide(d.Designation), ["DBEND_PATRONYME"] = Vide(d.Patronyme), ["DBEND_PRENOMS"] = Vide(d.Prenoms), ["DBEND_NOM_CONJOINT"] = Vide(d.NomConjoint),
                    ["DBEND_DENOMINATION"] = Vide(d.Denomination), ["DBEND_NUM_SIREN"] = Vide(d.Siren), ["DBEND_DATE_NAISS_FORCEE"] = false,
                }, ct);
                await geste.EcrireAsync("UPDATE v2.EDI_IM_DEBITEUR SET IMDEB_ID_DBEND = @debiteur WHERE IMDEB_ID_IMDEB = @id", ct, new SqlParameter("@debiteur", idDebiteur), new SqlParameter("@id", d.Id));
            }
        }
        var (demande, refusDemande) = await DemandeAsync(geste, $"c/ {i.Premier?.Nom} ({lot.Numero})", i.Etat == "N" ? "O" : i.Etat, i.Etat, registre, false, ct, numero, idInscription, idFormalite);
        if (demande is null) return (null, refusDemande);
        await LierAsync(geste, demande.Id, i, ct);
        if (i.Etat == "N")
        {
            var evenement = await geste.InsererAsync("v2.EVENEMENT_ATTENDU", "EVNAT_ID_EVNAT", new Dictionary<string, object?>
            {
                ["EVNAT_ID_DMND"] = demande.Id, ["EVNAT_TYPE_EVENEMENT"] = "RATT", ["EVNAT_ETAT"] = "0", ["EVNAT_DATE_TRANSMIS"] = date,
            }, ct);
            await geste.InsererAsync("v2.MOTIF_EVENEMENT", "MTFEV_ID_MTFEV", new Dictionary<string, object?>
            {
                ["MTFEV_ID_EVNAT"] = evenement, ["MTFEV_NUM_ORDRE"] = (short)1, ["MTFEV_CODE_MOTIF"] = "9LIB", ["MTFEV_TEXTE_MOTIF"] = i.LibelleMotif, ["MTFEV_ETAT_SURVENU"] = false,
            }, ct);
        }
        await geste.EcrireAsync("""
            UPDATE v2.EDI_IM_INSCRIPTION SET IMINS_ID_DMND = @demande, IMINS_ID_INSCR = ISNULL(@inscription, IMINS_ID_INSCR), IMINS_NUM_INSCRIPTION = ISNULL(@numero, IMINS_NUM_INSCRIPTION)
            WHERE IMINS_ID_IMINS = @id
            """, ct, new SqlParameter("@demande", demande.Id), new SqlParameter("@inscription", (object?)idInscription ?? DBNull.Value), new SqlParameter("@numero", (object?)numero ?? DBNull.Value),
            new SqlParameter("@id", i.Id));
        return (numero, null);
    }

    // -------------------------------------------------------------------------------------------- LES BORDEREAUX

    private static bool Coche(string mode, int rang) => mode.Length > rang && mode[rang] == '1';

    private sealed record Maquette(string Libelle, Dictionary<string, object?> Valeurs);

    /// <summary>Les maquettes des bordereaux (modLesEditions.bas, CreerEditionBordereau) : « A » en attente, « V » acceptee, « N » rejetee, « R » reservee ; une seule lecture par geste.</summary>
    private static async Task<Dictionary<string, Maquette>> MaquettesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var maquettes = new Dictionary<string, Maquette>(StringComparer.Ordinal);
        foreach (var (etat, code, defaut) in new[]
                 {
                     ("A", "IM_BORDEREAU_INS_ATT", "bordereau d'inscription en attente"), ("V", "IM_BORDEREAU_INS_ACC", "bordereau d'inscription acceptée"),
                     ("N", "IM_BORDEREAU_INS_REJ", "bordereau d'inscription rejetée"), ("R", "IM_BORDEREAU_INS_RES", "bordereau d'inscription réservée"),
                 })
            maquettes[etat] = await EditionsV2.RepriseParametreAsync(geste, code, ct) is { } lu ? new(lu.Libelle, lu.Valeurs)
                : new(defaut, new(StringComparer.OrdinalIgnoreCase)
                    { ["DMNED_CODE_PROCESSUS"] = "EDIT_INSCR", ["DMNED_CODE_MAQUETTE"] = etat switch { "A" => "IM_BORD_INS_ATT", "N" => "IM_BORD_INS_REJ", _ => "IM_BORD_INS_ACC" } });
        return maquettes;
    }

    private static Task<int> BordereauAsync(GesteEnCours geste, CreationV2.DemandeCreee demande, Lot lot, Recue i, Maquette maquette, CancellationToken ct)
        => EditionsV2.DemandeEditionAsync(geste, demande.Id, EditionsV2.SansParametre(maquette.Libelle, "FUSION_RIG"),
            Couper($"{maquette.Libelle} c/ {i.Premier?.Nom} n° {i.Numero}{(i.NumeroInscription.Length > 0 ? $" ({i.NumeroInscription})" : "")}", 255), "IM_INSCR", Texte(i.Id), "Emission directe", null, ct,
            new Dictionary<string, object?>(maquette.Valeurs, StringComparer.OrdinalIgnoreCase)
            {
                ["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne", ["DMNED_IMPRESSION"] = true, ["DMNED_GROUPAGE_AUTOMATIQUE"] = false, ["DMNED_CODE_ENTITE_SOURCE"] = "IM_INSCR",
                ["DMNED_PARAMETRE_GENERATION"] = $"<PARAMETRES NUM_DEMANDE=\"{demande.Numero}\" />", ["DMNED_MODE_ENVOI"] = 8,
            });

    /// <summary>« Imprimer le lot » ou « l'inscription » (LotsInscription.cls, ImprimerBordereau ; Inscription.cls, ImprimerBordereau) : un lot qui n'est pas valide dans RIG
    /// s'imprime avec la maquette « en attente », un lot valide avec celle de la decision de chaque ligne, selon les cases cochees (aucune : IM_EDITER_BORDEREAU).
    /// ECART VOULU : un lot « Émis » est valide ; RIG v2 l'imprimait comme en attente des qu'il avait 60 inscriptions ou moins (le test « V ou F » oubliait « E »).</summary>
    private static async Task<IssueGeste> ImprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var maquettes = await MaquettesAsync(geste, ct);
        var idsLignes = geste.Demande.Ids.Select(x => Identifiant(x, PrefixeInscription)).OfType<int>().Distinct().ToArray();
        List<Lot> lots;
        List<Recue> lignes;
        string nom, numeros;
        if (idsLignes is [var idLigne])
        {
            lignes = await RecuesAsync(geste.Base, geste.Transaction, [idLigne], false, ct);
            lots = await LotsAsync(geste.Base, geste.Transaction, [.. lignes.Select(i => i.IdLot)], ct);
            if (lignes.Count == 0 || lots.Count == 0) return IssueGeste.Refuser("L'inscription reçue n'est plus dans la base du greffe : relisez la liste.");
            (nom, numeros) = ($"Bordereau inscription n° {lignes[0].Numero}", $"{lots[0].Numero} - {lignes[0].Numero}");
        }
        else
        {
            (lots, var refus) = await LotsVisesAsync(geste, ct);
            if (refus is not null) return refus;
            var cases = new[] { BordereauxEnAttente, BordereauxAcceptees, BordereauxRejetees, BordereauxReservees }.Select(c => EditionsRcsV2.Coche(geste.Demande.Valeurs.GetValueOrDefault(c)?.Trim())).ToArray();
            var mode = cases.Any(c => c) ? string.Concat(cases.Select(c => c ? '1' : '0')) : (await FacturationV2.ReglageAsync(geste, "IM_EDITER_BORDEREAU", ct) ?? "1111").Trim();
            var figes = lots.Where(l => l.Fige).Select(l => l.Id).ToHashSet();
            lignes = [.. (await RecuesAsync(geste.Base, geste.Transaction, [.. lots.Select(l => l.Id)], true, ct))
                .Where(i => figes.Contains(i.IdLot) ? i.Etat switch { "V" => Coche(mode, 1), "N" => Coche(mode, 2), "R" => Coche(mode, 3), _ => false } : Coche(mode, 0))];
            if (lignes.Count == 0) return IssueGeste.Refuser("Aucune inscription de ces lots ne répond aux bordereaux demandés.");
            (nom, numeros) = (Nommer("Impression", lots), string.Join(", ", lots.Select(l => l.Numero)));
        }
        var (demande, refusDemande) = await DemandeAsync(geste, nom, "V", "V", numeros, false, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        foreach (var lot in lots)
            foreach (var i in lignes.Where(i => i.IdLot == lot.Id)) await BordereauAsync(geste, demande, lot, i, maquettes[lot.Fige ? i.Etat : "A"], ct);
        await LierAsync(geste, demande.Id, lignes[^1], ct);
        return new IssueGeste.Fait($"{lignes.Count} bordereau{(lignes.Count > 1 ? "x" : "")} dans la file des éditions (demande {demande.Numero}).",
            [new TraceGeste("demande", nom, Texte(demande.Id), "a cree", null, new { Demande = demande.Numero, Bordereaux = lignes.Count })], geste.Demande.Ids)
            { Editions = await EditionsV2.DuGesteAsync(geste, [demande.Id], ct) };
    }

    // -------------------------------------------------------------------------------------------- LA FACTURE DES LOTS

    /// <summary>« Facturer les lots » (FacturerLot) : UNE facture pour tous les lots choisis, au client du concentrateur (IM_ID_CLIENT_EXPERIAN) ; une ligne d'article par lot, type et
    /// tarif (EDI_IM_TARIF, colArticle.cls), sa quantite et son commentaire « creancier - lot d'inscriptions n° ... - type ». Des lots dont tout est rejete passent
    /// « Facturé » sans facture.</summary>
    private static async Task<IssueGeste> FacturerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (lots, refus) = await LotsVisesAsync(geste, ct);
        if (refus is not null) return refus;
        ChampEnErreur[] rouges = [.. lots.Where(l => l.Etat != "V").Select(l => IssueGeste.Ligne(Cle(l), $"L'état « {LibelleEtat(l.Etat)} » du lot {l.Numero} ne permet pas sa facturation."))];
        if (rouges.Length > 0) return IssueGeste.Refuser(rouges);
        var recues = (await RecuesAsync(geste.Base, geste.Transaction, [.. lots.Select(l => l.Id)], true, ct)).Where(i => i.Etat == "V").ToLookup(i => i.IdLot);
        var avecCourrier = (await FacturationV2.ReglageAsync(geste, "IM_CODE_ARTICLE_AVEC_COURRIER", ct))?.Trim() == "OUI";
        var tarifs = new List<(string Article, string[] Types, bool Courrier, bool Renouvellement, bool? SousSeuil)>();
        await using (var r = await geste.LireAsync("SELECT IMTRF_CODE_ARTICLE, IMTRF_TYPE_INSCRIPTION, IMTRF_COURRIER, IMTRF_RENOUVELLEMENT, IMTRF_INFERIEUR_SEUIL FROM v2.EDI_IM_TARIF ORDER BY IMTRF_CODE_ARTICLE", ct))
            while (await r.ReadAsync(ct))
                tarifs.Add((FormeLigne.Texte(r, "IMTRF_CODE_ARTICLE").Trim(), FormeLigne.Texte(r, "IMTRF_TYPE_INSCRIPTION").Split(';', StringSplitOptions.TrimEntries), Vrai(r["IMTRF_COURRIER"]) == true,
                            Vrai(r["IMTRF_RENOUVELLEMENT"]) == true, Vrai(r["IMTRF_INFERIEUR_SEUIL"])));
        // colArticle.cls, CodeArticle : le tarif sans seuil d'abord, sinon celui du cote ou tombe le montant (20 800 euros, 136 439 francs).
        string Article(Recue i)
        {
            var possibles = tarifs.Where(t => t.Types.Contains(i.Type) && t.Courrier == avecCourrier && !t.Renouvellement).ToList();
            var sous = (i.Monnaie == "EUR" && (i.Montant ?? 0) < 20800) || (i.Monnaie == "FRF" && (i.Montant ?? 0) < 136439);
            return possibles.FirstOrDefault(t => t.SousSeuil is null).Article ?? possibles.FirstOrDefault(t => t.SousSeuil == sous).Article ?? "";
        }
        var articles = new List<FacturationV2.ArticleDemande>();
        foreach (var lot in lots)
            foreach (var groupe in recues[lot.Id].GroupBy(i => (i.Type, i.LibelleDeveloppe, Article: Article(i))))
            {
                if (groupe.Key.Article.Length == 0) return IssueGeste.Refuser(IssueGeste.Ligne(Cle(lot), $"Aucun article de facturation pour le type {groupe.Key.Type} (EDI_IM_TARIF)."));
                articles.Add(new(groupe.Key.Article, groupe.Count(), $"{lot.NomCreancier} - lot d'inscriptions n° {lot.Numero} - {groupe.Key.LibelleDeveloppe}"));
            }

        async Task EtatAsync(int? demande, string? facture) => await geste.EcrireAsync("""
            UPDATE v2.EDI_IM_LOT SET IMLOT_ETAT_TRAITEMENT = 'F', IMLOT_ID_DMND = ISNULL(@demande, IMLOT_ID_DMND),
                IMLOT_NUMERO_FACTURE = CASE WHEN LEN(@facture) <= COL_LENGTH('v2.EDI_IM_LOT', 'IMLOT_NUMERO_FACTURE') THEN @facture ELSE IMLOT_NUMERO_FACTURE END -- FactureDuLot
            WHERE IMLOT_ID_IMLOT IN (SELECT CONVERT(int, value) FROM OPENJSON(@lots))
            """, ct, new SqlParameter("@demande", (object?)demande ?? DBNull.Value), new SqlParameter("@facture", (object?)facture ?? DBNull.Value), new SqlParameter("@lots", $"[{string.Join(',', lots.Select(l => l.Id))}]"));
        TraceGeste[] Traces(string? demande, string? facture) => [.. lots.Select(l => new TraceGeste("demande", $"le lot d'inscriptions {l.Numero}", Texte(l.Id), "a modifie",
            new { Etat = LibelleEtat(l.Etat) }, new { Etat = LibelleEtat("F"), Demande = demande, Facture = facture }))];
        string[] ids = [.. lots.Select(Cle)];
        if (articles.Count == 0)
        {
            await EtatAsync(null, null);
            return IssueGeste.Ecrit($"{Nommer("", lots)} : toutes les inscriptions sont rejetées, rien à facturer.", ids, Traces(null, null));
        }

        if (!int.TryParse(await FacturationV2.ReglageAsync(geste, "IM_ID_CLIENT_EXPERIAN", ct), NumberStyles.None, CultureInfo.InvariantCulture, out var client))
            return IssueGeste.Refuser("Le réglage IM_ID_CLIENT_EXPERIAN (le client facturé des inscriptions en masse) est vide ou n'est pas un numéro.");
        var (preparee, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, geste.Maintenant.Date, false, ct, clientParDefaut: client);
        if (preparee is null) return refusFacture!;
        if (await EditionsV2.ParametreAsync(geste, "IM_FACTURE", ct) is not { } parametre) return IssueGeste.Refuser("Le paramètre d'édition IM_FACTURE n'existe pas dans la base du greffe.");

        var references = Nommer("", lots, " d'inscriptions");
        var (demande, refusDemande) = await DemandeAsync(geste, Nommer("Facturation", lots), "V", "V", string.Join(", ", lots.Select(l => l.Numero)), true, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        var (facture, _, refusEcrite) = await FacturationV2.EcrireAsync(geste, preparee with { Interlocuteur = new(Couper(references, 95), null, null) }, new(demande.Id, demande.Numero, demande.IdAffaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusEcrite!);
        await EditionsV2.DemandeEditionAsync(geste, demande.Id, parametre, Couper($"facture {references}", 255), null, null, "Emission directe", null, ct, new Dictionary<string, object?>
        {
            ["DMNED_CODE_MAQUETTE"] = "FACT_3_IMP", ["DMNED_CODE_PROCESSUS"] = "FACT", ["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne", ["DMNED_READ_ONLY"] = true, ["DMNED_NUM_ORDRE_GROUPE"] = 1,
            ["DMNED_PARAMETRE_GENERATION"] = $"<PARAMETRES NUM_DEMANDE=\"{demande.Numero}\" />", ["DMNED_MODE_ENVOI"] = 8,
        });
        await EtatAsync(demande.Id, facture.Facture.Numero);
        return new IssueGeste.Fait($"Facture {facture.Facture.Numero} de {facture.Facture.Ttc.ToString("0.00", CultureInfo.GetCultureInfo("fr-FR"))} € TTC pour {references}.", Traces(demande.Numero, facture.Facture.Numero), ids)
            { Editions = await EditionsV2.DuGesteAsync(geste, [demande.Id], ct) };
    }

    private static bool? Vrai(object v) => v is DBNull ? null : v is true || Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() is "1";
}
