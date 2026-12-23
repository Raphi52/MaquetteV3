using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.InscriptionsMasseV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « INSCRIPTIONS EN MASSE » (INS_M, PROC_INS_M ; lot 11 du plan-9ec7f16d, 23/12/2026) : les lots d'inscriptions que les creanciers envoient par fichier
/// (credit-bail, location, reserve de propriete, securite sociale) se controlent ligne par ligne, se valident dans RIG, se facturent et s'impriment.
///
/// SOURCE (D:\RigApplication\Source) : l'ecran RCS\Exe\InscriptionsMasse (ListeLots.vb, ListeInscriptions.vb, InfosInscriptions.vb, DetailsDebiteur.vb,
/// EtatInscription.vb), ses procedures (BaseDeDonnées\RigDatabase\dbo\Stored Procedures\EdiIm*.sql) et l'ecriture VB6 du lot
/// (VB6\Bin Client Serveur Local\RIG_CliSerL_Inscription : LotsInscription.cls, modLesInsert.bas, modLesEditions.bas, colArticle.cls).
///
/// LES GESTES :
///   - « Enregistrer la décision » sur UNE inscription (ici) : acceptee, avec l'entreprise du greffe qui est le debiteur, ou rejetee, avec son motif. Chaque
///     ligne a sa transaction : une ligne refusee n'ecrit rien, les autres restent. La derniere ligne traitee passe le lot a « T » (EdiImUpdateLot.sql) ;
///   - « Valider le lot dans RIG », « Facturer les lots », « Imprimer les bordereaux » sur des lots (EcrivainInscriptionsMasse.Lot.cs).
///
/// ECARTS VOULUS : un controle est refuse AVANT toute ecriture (RIG v2 validait le lot puis annulait). L'index des mots directeurs (RIG_CliSerL_Recherche.
/// Indexation) n'existe plus dans la V3 (modele-cible.tsv) : rien a indexer. NON REPRIS : la reception du fichier de Docapost et le renvoi des resultats
/// (EdiInscriptionInsM*.cs), un echange (traitements.md, EdiInscription) ; le second debiteur d'un lot saisi a la main (bouton « + », jamais offert pour un lot
/// recu : ActiverAjoutDebiteur, « Not NumLot.StartsWith("E") », et RIG_DEV n'a aucun autre lot).
/// </summary>
internal sealed partial class EcrivainInscriptionsMasse : IEcrivainEcran
{
    internal const string CodeProcedure = "PROC_INS_M", CodeProcessus = "INS_M", Libelle = "inscriptions en masse";
    internal const string Decider = "Enregistrer la décision", Valider = "Valider le lot dans RIG", Facturer = "Facturer les lots", Imprimer = "Imprimer les bordereaux";
    internal const string SectionDebiteur = "Débiteur", SectionDecision = "Décision";
    internal const string ChampDecision = "Décision", ChampMotif = "Motif de rejet", ChampCommentaire = "Commentaire", ChampDateCommentaire = "Date du commentaire", ChampPubliable = "Publiable",
        ChampEntreprise = "Entreprise retenue", ChampNouvelle = "Nouvelle entreprise", ChampAdresse = "Adresse retenue", ChampSiren = "SIREN", ChampCivilite = "Civilité",
        ChampDenomination = "Dénomination", ChampDesignation = "Désignation", ChampPatronyme = "Patronyme", ChampPrenoms = "Prénoms", ChampNomUsage = "Nom d'usage",
        ChampForme = "Forme juridique", ChampActivite = "Activité";
    internal const string Acceptee = "Acceptée", Rejetee = "Rejetée";

    // Les messages de RIG v2, au mot pres (ListeInscriptions.vb, EtatInscription.vb, DetailsDebiteur.Designer, DetailsBien.vb, CommentaireInscription.vb).
    internal const string DateTravailAvantArrivee = "La date de travail doit être supérieure ou égale à la date d'arrivée du lot";
    internal const string MotifAChoisir = "Veuillez choisir un motif de rejet";
    internal const string DebiteurAChoisir = "Pour valider une demande d'inscription, sélectionner un débiteur ou cocher « Nouvelle entreprise »";
    internal const string DateCommentaireFausse = "La date saisie est incorrecte";

    public string Procedure => CodeProcedure;
    public string Ecran => "Inscriptions en masse";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom switch
    {
        Decider => DeciderAsync(geste, ct),
        Valider => ValiderAsync(geste, ct),
        Facturer => FacturerAsync(geste, ct),
        Imprimer => ImprimerAsync(geste, ct),
        var autre => Task.FromResult(IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {autre}.")),
    };

    /// <summary>L'entreprise du greffe qui est le debiteur : celle d'un dossier (« D12 »), d'un non-inscrit (« N12 »), ou l'identite deja retenue (« E12 »).</summary>
    private static async Task<int?> EntrepriseAsync(GesteEnCours geste, string choix, CancellationToken ct)
    {
        if (choix.Length < 2 || !int.TryParse(choix.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
        var sql = choix[0] switch
        {
            'D' => "SELECT e.Id FROM rcs.Dossier AS d JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @id",
            'N' => "SELECT e.Id FROM v2.NON_INSCRIT AS n JOIN rcs.Identite AS e ON e.Id = n.NINSC_ID_RPRTR WHERE n.NINSC_ID_NINSC = @id",
            'E' => "SELECT Id FROM rcs.Identite WHERE Id = @id",
            _ => null,
        };
        if (sql is null) return null;
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    private static async Task<IssueGeste> DeciderAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var idTexte] || Identifiant(idTexte, PrefixeInscription) is not { } id
            || (await RecuesAsync(geste.Base, geste.Transaction, [id], false, ct)).SingleOrDefault() is not { } i
            || (await LotsAsync(geste.Base, geste.Transaction, [i.IdLot], ct)).SingleOrDefault() is not { } lot)
            return IssueGeste.Refuser("L'inscription reçue n'est plus dans la base du greffe : relisez la liste.");
        if (lot.Fige) return IssueGeste.Refuser($"Le lot {lot.Numero} est {LibelleEtat(lot.Etat).ToLowerInvariant()} : ses inscriptions ne se modifient plus.");
        var travail = await EcrivainMentionsEnMarge.DateTravailAsync(geste, ct);
        if (lot.Arrive is { } arrive && arrive.Date > travail) return IssueGeste.Refuser(DateTravailAvantArrivee);
        if (i.Premier is not { } debiteur) return IssueGeste.Refuser($"L'inscription {i.Numero} n'a pas de débiteur.");

        var erreurs = new List<ChampEnErreur>();
        string S(string section, string champ) => CreationV2.Saisi(geste, section, champ);
        string Deb(string champ, string recu) => geste.Valeur(SectionDebiteur, champ)?.Trim() ?? recu;
        void Rouge(string section, string champ, string message) => erreurs.Add(IssueGeste.Champ(section, champ, message));

        var decision = S(SectionDecision, ChampDecision);
        if (decision is not (Acceptee or Rejetee)) Rouge(SectionDecision, ChampDecision, CreationV2.Obligatoire(ChampDecision));
        // Le commentaire (CommentaireInscription.vb, Verifier) : sa date, celle du jour de travail par defaut, jamais apres aujourd'hui.
        var commentaire = geste.Valeur(SectionDecision, ChampCommentaire) is { } texte ? texte.Trim() : i.Commentaire;
        if (commentaire.Length > 500) Rouge(SectionDecision, ChampCommentaire, "Le commentaire dépasse 500 caractères.");
        var dateCommentaire = S(SectionDecision, ChampDateCommentaire) is { Length: > 0 } dc ? CreationV2.Date(dc) : i.DateCommentaire ?? travail;
        if (commentaire.Length > 0 && (dateCommentaire is not { } jour || jour.Date > geste.Maintenant.Date)) Rouge(SectionDecision, ChampDateCommentaire, DateCommentaireFausse);
        var publiable = geste.Valeur(SectionDecision, ChampPubliable) is { } coche ? EditionsRcsV2.Coche(coche.Trim()) : i.Publiable;

        string? motif = null;
        if (decision == Rejetee)
        {
            var saisi = S(SectionDecision, ChampMotif).Split(" · ", 2)[0].Trim();
            await using (var r = await geste.LireAsync("SELECT IMREJ_VALEUR FROM v2.EDI_IM_MOTIF_REJET WHERE CONVERT(varchar(18), IMREJ_VALEUR) = @m", ct, new SqlParameter("@m", saisi)))
                if (await r.ReadAsync(ct)) motif = saisi;
            if (motif is null) Rouge(SectionDecision, ChampMotif, MotifAChoisir);
        }
        // Le bien et le montant recus (DetailsBien.vb, Verifier) : leur saisie n'est plus enregistree par RIG v2 (EdiImUpdateInscription.sql), il ne reste que le controle.
        if (decision == Acceptee)
        {
            if (await EcrivainInscriptionsEndettement.ParametreAsync(geste, i.Type, "EtatBienConDescription", travail, ct) == "1" && i.Description.Length == 0)
                Rouge(SectionDecision, ChampDecision, "Description obligatoire");
            if (await EcrivainInscriptionsEndettement.ParametreAsync(geste, i.Type, "IsObliCreEndMontant", travail, ct) == "1" && i.Montant is null or 0)
                Rouge(SectionDecision, ChampDecision, "Montant obligatoire");
        }

        // Le debiteur retenu (DetailsDebiteur.vb, Verifier et UpdateSQL) : seulement pour une inscription acceptee.
        var pm = Deb(ChampCivilite, debiteur.Civilite) == "PM";
        var civilite = Deb(ChampCivilite, debiteur.Civilite);
        var denomination = Deb(ChampDenomination, debiteur.Denomination.Length > 0 ? debiteur.Denomination : debiteur.Designation);
        var (patronyme, prenoms) = (Deb(ChampPatronyme, debiteur.Patronyme), Deb(ChampPrenoms, debiteur.Prenoms));
        var designation = Deb(ChampDesignation, debiteur.Designation.Length > 0 ? debiteur.Designation : $"{patronyme} {prenoms}".Trim());
        var (nomUsage, activite) = (Deb(ChampNomUsage, debiteur.NomConjoint), Deb(ChampActivite, debiteur.Activite));
        var forme = Deb(ChampForme, debiteur.FormeJuridique).Split(" · ", 2)[0].Trim();
        var siren = Deb(ChampSiren, debiteur.Siren).Replace(" ", "", StringComparison.Ordinal);
        int? entreprise = null, adresse = debiteur.IdAdresse;
        var nouvelle = EditionsRcsV2.Coche(S(SectionDebiteur, ChampNouvelle));
        if (decision == Acceptee)
        {
            if (civilite is "" or "ND") Rouge(SectionDebiteur, ChampCivilite, CreationV2.Obligatoire(ChampCivilite));
            else await using (var r = await geste.LireAsync("SELECT 1 FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = @c", ct, new SqlParameter("@c", civilite)))
                if (!await r.ReadAsync(ct)) Rouge(SectionDebiteur, ChampCivilite, $"La civilité « {civilite} » n'existe pas.");
            foreach (var (champ, valeur, vaut, longueur) in new[]
                     {
                         (ChampDenomination, denomination, pm, 500), (ChampDesignation, designation, !pm, 128), (ChampPatronyme, patronyme, !pm, 70), (ChampPrenoms, prenoms, !pm, 62),
                     })
                if (vaut && valeur.Length == 0) Rouge(SectionDebiteur, champ, CreationV2.Obligatoire(champ));
                else if (vaut && valeur.Length > longueur) Rouge(SectionDebiteur, champ, $"« {champ} » dépasse {longueur} caractères.");
            // Un SIREN recu faux (« 66500810 », huit chiffres : E4120664 dans RIG_DEV) ne bloque pas RIG v2 ; un SIREN que l'agent TAPE se controle.
            if (siren.Length > 0 && siren != debiteur.Siren && (siren.Length != 9 || !siren.All(char.IsAsciiDigit))) Rouge(SectionDebiteur, ChampSiren, "Numéro de Siren invalide.");
            if (S(SectionDebiteur, ChampAdresse) is { Length: > 0 } saisie)
            {
                adresse = int.TryParse(saisie, NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : null;
                await using var r = await geste.LireAsync("SELECT 1 FROM rcs.Adresse WHERE Id = @a", ct, new SqlParameter("@a", (object?)adresse ?? DBNull.Value));
                if (!await r.ReadAsync(ct)) Rouge(SectionDebiteur, ChampAdresse, "L'adresse retenue n'est plus dans la base du greffe.");
            }
            var choix = S(SectionDebiteur, ChampEntreprise);
            if (nouvelle == choix.Length > 0) Rouge(SectionDebiteur, ChampEntreprise, DebiteurAChoisir);
            else if (!nouvelle && (entreprise = await EntrepriseAsync(geste, choix, ct)) is null)
                Rouge(SectionDebiteur, ChampEntreprise, "L'entreprise retenue n'est plus dans la base du greffe : cherchez-la de nouveau.");
            if (nouvelle && adresse is null) Rouge(SectionDebiteur, ChampAdresse, "Le débiteur reçu n'a pas d'adresse : une nouvelle entreprise en exige une.");
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // ---------------------------------------------------------------- Ecritures (aucun controle apres).
        var avant = new { Decision = LibelleDecision(i.Etat), Motif = i.Motif, Entreprise = debiteur.IdEntreprise };
        await geste.EcrireAsync("""
            UPDATE v2.EDI_IM_INSCRIPTION SET IMINS_DATE_INSCRIPTION = @travail, IMINS_ETAT_TRAITEMENT = @etat, IMINS_MOTIF_REJET = @motif, IMINS_DATE_COMMENTAIRE = @date,
                IMINS_TEXTE_COMMENTAIRE = @texte, IMINS_COMMENTAIRE_PUBLIABLE = @publiable WHERE IMINS_ID_IMINS = @id
            """, ct, new SqlParameter("@travail", travail), new SqlParameter("@etat", decision == Acceptee ? "V" : "N"), new SqlParameter("@motif", (object?)motif ?? DBNull.Value),
            new SqlParameter("@date", commentaire.Length > 0 ? dateCommentaire!.Value.Date : DBNull.Value), new SqlParameter("@texte", commentaire.Length > 0 ? commentaire : DBNull.Value),
            new SqlParameter("@publiable", publiable), new SqlParameter("@id", id));
        if (decision == Rejetee)
            await geste.EcrireAsync("UPDATE v2.EDI_IM_DEBITEUR SET IMDEB_ID_RPRTR = NULL WHERE IMDEB_ID_IMINS = @id", ct, new SqlParameter("@id", id));
        else
        {
            if (nouvelle)
            {
                var (creee, refus) = await CreerEntrepriseAsync(geste, siren, civilite, pm ? denomination : designation, patronyme, prenoms, nomUsage, forme, adresse!.Value, ct);
                if (creee is null) return IssueGeste.Refuser(refus!);
                entreprise = creee;
            }
            await geste.EcrireAsync("""
                UPDATE v2.EDI_IM_DEBITEUR SET IMDEB_ID_ADRBS = @adresse, IMDEB_ID_RPRTR = @entreprise, IMDEB_NUM_ORDRE = 1, IMDEB_CIVILITE = @civilite, IMDEB_DESIGNATION = @designation,
                    IMDEB_PATRONYME = @patronyme, IMDEB_PRENOMS = @prenoms, IMDEB_NOM_CONJOINT = @conjoint, IMDEB_FORME_JURIDIQUE_UTI = @forme, IMDEB_DENOMINATION = @denomination,
                    IMDEB_ACTIVITE = @activite, IMDEB_NUM_SIREN = @siren WHERE IMDEB_ID_IMDEB = @id
                """, ct, new SqlParameter("@adresse", (object?)adresse ?? DBNull.Value), new SqlParameter("@entreprise", entreprise!.Value), new SqlParameter("@civilite", civilite),
                new SqlParameter("@designation", pm ? "" : designation), new SqlParameter("@patronyme", pm ? "" : patronyme), new SqlParameter("@prenoms", pm ? "" : prenoms),
                new SqlParameter("@conjoint", Couper(nomUsage, 35)), new SqlParameter("@forme", pm ? Couper(forme, 10) : ""), new SqlParameter("@denomination", pm ? denomination : ""),
                new SqlParameter("@activite", Couper(activite, 128)), new SqlParameter("@siren", siren), new SqlParameter("@id", debiteur.Id));
        }
        // EdiImUpdateLot.sql : toutes les lignes acceptees ou rejetees, le lot est « traite ».
        await geste.EcrireAsync("""
            UPDATE v2.EDI_IM_LOT SET IMLOT_ETAT_TRAITEMENT = 'T' WHERE IMLOT_ID_IMLOT = @lot
                AND NOT EXISTS (SELECT 1 FROM v2.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT = @lot AND IMINS_ETAT_TRAITEMENT NOT IN ('V', 'N'))
            """, ct, new SqlParameter("@lot", lot.Id));
        var restantes = (await RecuesAsync(geste.Base, geste.Transaction, [lot.Id], true, ct)).Count(x => x.Etat is not ("V" or "N"));
        return IssueGeste.Ecrit(
            $"Inscription {i.Numero} {decision.ToLowerInvariant()}{(nouvelle ? ", nouvelle entreprise créée" : "")}. " +
            (restantes == 0 ? $"Le lot {lot.Numero} est traité : il peut être validé dans RIG." : $"Il reste {restantes} inscription{(restantes > 1 ? "s" : "")} à traiter dans le lot {lot.Numero}."),
            [idTexte], new TraceGeste("demande", $"l'inscription reçue {i.Numero} du lot {lot.Numero}", id.ToString(CultureInfo.InvariantCulture), "a modifie", avant,
                new { Decision = decision, Motif = motif, Entreprise = entreprise, Commentaire = commentaire }));
    }

    /// <summary>« Nouvelle entreprise » (EdiImNouvelleEntreprise.sql) : l'entreprise, son non-inscrit principal de type TRIN sous un numero RGNI neuf, son etablissement.</summary>
    private static async Task<(int? Id, string? Refus)> CreerEntrepriseAsync(GesteEnCours geste, string siren, string civilite, string denomination, string patronyme, string prenoms,
        string nomUsage, string forme, int adresse, CancellationToken ct)
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "RGNI", geste.Maintenant.Year, ct);
        if (numero is null) return (null, refus);
        var pm = civilite == "PM";
        var formeRetenue = pm ? Vide(Couper(forme, 10)) : "PP";
        var entreprise = await PersonnesRcs.CreerAsync(geste, pm ? PersonnesRcs.Morale : PersonnesRcs.Physique, new Dictionary<string, object?>
        {
            ["IdAdresse"] = adresse, ["SirenDeclare"] = Vide(siren), ["Civilite"] = civilite, ["Denomination"] = denomination, ["Patronyme"] = pm ? null : Vide(patronyme),
            ["Prenom"] = pm ? null : Vide(prenoms), ["NomUsage"] = pm ? null : Vide(nomUsage), ["FormeJuridique"] = formeRetenue,
        }, ct);
        var nonInscrit = await CreationV2.InsererAsync(geste, "v2.NON_INSCRIT", "NINSC_ID_NINSC", new Dictionary<string, object?>
        {
            ["NINSC_ID_RPRTR"] = entreprise, ["NINSC_NUM_SIREN"] = Vide(siren), ["NINSC_CIVILITE"] = civilite, ["NINSC_PATRONYME"] = pm ? null : Vide(patronyme),
            ["NINSC_PRENOMS"] = pm ? null : Vide(prenoms), ["NINSC_DENOMINATION"] = pm ? denomination : null, ["NINSC_ETAT_INFO"] = "1", ["NINSC_NUM_NON_INSCRIT"] = numero,
            ["NINSC_PRINCIPAL"] = true, ["NINSC_PM"] = pm, ["NINSC_FORME_JURIDIQUE_UTI"] = formeRetenue, ["NINSC_INSCRIT_REGISTRE_METIER"] = false, ["NINSC_NI_SECONDAIRE"] = false,
            ["NINSC_TYPE_NON_INSCRIT"] = "TRIN", ["NINSC_DATE_MAJ"] = geste.Maintenant,
        }, ct);
        await CreationV2.InsererAsync(geste, "v2.ETABLISSEMENT", "ETBLS_ID_ETBLS", new Dictionary<string, object?>
        {
            ["ETBLS_ID_ADRBS"] = adresse, ["ETBLS_ID_NINSC"] = nonInscrit, ["ETBLS_NUM_ORDRE"] = 1, ["ETBLS_TYPE_ADRESSE"] = "NQ", ["ETBLS_ACTIVITE_IDEM"] = false, ["ETBLS_ETAT_INFO"] = "1",
            ["ETBLS_COMMERCIAL"] = false, ["ETBLS_SUPPRIME"] = false, ["ETBLS_1ER_OUVERT_EN_FRANCE"] = false,
        }, ct);
        return (entreprise, null);
    }

    private static string? Vide(string valeur) => valeur.Length > 0 ? valeur : null;
    private static string Couper(string texte, int longueur) => texte.Length > longueur ? texte[..longueur] : texte;
}
