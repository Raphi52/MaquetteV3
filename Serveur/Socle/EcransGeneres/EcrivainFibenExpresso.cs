using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « RAPPORT FIBEN » (PROC_EDIFIBEN) ET « RÉGÉNÉRATION D'UNE LIGNE D'ÉDITION » (PROC_REGENLIGNE) DE L'EXPRESSO : leurs lignes et leurs gestes
/// (lot 26 du plan-0b5d53ce, 11/12/2026 ; descripteurs : Pont/EcransGeneres/ExpressoExpertises.cs). Mode d'emploi : LecteurEcran.cs et
/// EcrivainEcran.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso :
///   - FIBEN : frmEDI_FIBEN.frm cmdImprimer_Click (:18-125) et m_InsererLigneGreffe (:127-569) -- le mois choisi (le mois précédent par
///     défaut, Form_Load :642-645), du 1er à 00:00 au 1er du mois suivant exclu ; les avis RCS envoyés (EDI_BDF_RCS, DBDRC_DATE_ENVOI, hors
///     « REGUL » : « On ne facture pas les REGUL (code BDF 340) », :489-491), le premier et le dernier fichier RCS (DBDRC_ID_TRANSMISSION) ; les
///     avis PC insérés dans un fichier (EDI_BDF, EDIBDF_DATE_INSERTION_DANS_FICHIER), créés (« C ») moins annulés (« A »), le premier et le
///     dernier fichier PC créés (EDIBDF_NUMFICHIER) ; les tarifs saisis (maintenance, télécom, avis RCS, avis PC : SaisieMontant) ; l'état
///     Expresso_EDI_FIBEN.rpt, titre « mmmm aaaa » (:115). LA TRANSMISSION ELLE-MÊME (les fichiers EDI_BDF et EDI_BDF_RCS envoyés à la Banque
///     de France) est faite par le service de RIG v2, qui lit ces tables : la V3 n'appelle aucun service ; elle pose le rapport de la
///     transmission dans la file des éditions, que le service des éditions de RIG v2 reprend (FUSION_CRYSTAL, EditionsEtatsV2.PoserAsync) ;
///   - RÉGÉNÉRATION : frmGenererLigneEdition.frm cmdOK_Click (:12-27 : « Le numéro de demande doit être renseigné »), Generer_Ligne_Edition
///     (:28-90 : « Cette demande n'existe pas ou ne concerne pas une facture. », « La ligne d'édition existe déjà ») -- le destinataire
///     (insertion_infodest :123-212) et la ligne d'édition FACT_3_IMP en « Proximité » (insertion_lgedition :91-122), écrits par les fonctions
///     que la gestion commerciale partage pour son duplicata (GestesGestionCommerciale.DestinataireFactureAsync et LigneEditionFactureAsync,
///     lot 22) ; « La ligne d'édition a été générée correctement ».
/// LIGNES (règle écrite) : FIBEN -- une ligne, le mois : rien de transmis -> AFaire, des avis RCS seulement -> EnCours, RCS et PC -> Validee ;
///   RÉGÉNÉRATION -- les factures des 30 derniers jours (ou la demande cherchée) : sans ligne d'édition FACT_3_IMP -> AFaire, avec -> Validee.
/// NON REPRIS (nommés) : les autres greffes d'Amitel (la V2 se connecte à chacune de leurs bases, « OUI TOUT EN DUR CAR AUCUN SERVEUR AMITEL
///   N'EST MULTI GREFFE », :137 ; la base V3 n'a que son greffe : une ligne, celle du greffe) ; régénération : quand le client de la facture
///   n'a pas d'adresse par défaut, RIG v2 s'arrête sans message (insertion_infodest :152) -- la V3 le dit.
/// TRACE : « demande » pour le rapport posé, « facture » pour la ligne d'édition créée.
/// </summary>
internal sealed class LecteurFibenExpresso : IRechercheEcran
{
    public string Procedure => "PROC_EDIFIBEN";

    internal const string CritereMois = "Mois";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereMois];

    /// <summary>Le mois (le précédent par défaut) : son premier jour et le premier jour du mois suivant (strDateDebut, strDateFin :46-47).</summary>
    internal static (DateTime Debut, DateTime Fin) Mois(RechercheEcran r, DateTime aujourdhui)
    {
        var jour = CriteresConsultation.Date(r.Critere(CritereMois)) ?? aujourdhui.AddMonths(-1);
        var debut = new DateTime(jour.Year, jour.Month, 1);
        return (debut, debut.AddMonths(1));
    }

    /// <summary>Les comptes de m_InsererLigneGreffe (:483-560) sur la période.</summary>
    internal const string Comptes = """
        SELECT (SELECT COUNT(*) FROM v2.EDI_BDF_RCS WHERE DBDRC_DATE_ENVOI >= @debut AND DBDRC_DATE_ENVOI < @fin AND DBDRC_AVIS NOT LIKE '%  REGUL  %') AS NbAvisRcs,
               (SELECT ISNULL(MIN(DBDRC_ID_TRANSMISSION), 0) FROM v2.EDI_BDF_RCS WHERE DBDRC_DATE_ENVOI >= @debut AND DBDRC_DATE_ENVOI < @fin) AS FirstRcs,
               (SELECT ISNULL(MAX(DBDRC_ID_TRANSMISSION), 0) FROM v2.EDI_BDF_RCS WHERE DBDRC_DATE_ENVOI >= @debut AND DBDRC_DATE_ENVOI < @fin) AS LastRcs,
               (SELECT COUNT(*) FROM v2.EDI_BDF WHERE EDIBDF_DATE_INSERTION_DANS_FICHIER >= @debut AND EDIBDF_DATE_INSERTION_DANS_FICHIER < @fin AND EDIBDF_CODE_ACTION = 'C')
             - (SELECT COUNT(*) FROM v2.EDI_BDF WHERE EDIBDF_DATE_INSERTION_DANS_FICHIER >= @debut AND EDIBDF_DATE_INSERTION_DANS_FICHIER < @fin AND EDIBDF_CODE_ACTION = 'A') AS NbAvisPc,
               (SELECT ISNULL(MIN(EDIBDF_NUMFICHIER), 0) FROM v2.EDI_BDF WHERE EDIBDF_DATE_INSERTION_DANS_FICHIER >= @debut AND EDIBDF_DATE_INSERTION_DANS_FICHIER < @fin AND EDIBDF_CODE_ACTION = 'C') AS FirstPc,
               (SELECT ISNULL(MAX(EDIBDF_NUMFICHIER), 0) FROM v2.EDI_BDF WHERE EDIBDF_DATE_INSERTION_DANS_FICHIER >= @debut AND EDIBDF_DATE_INSERTION_DANS_FICHIER < @fin AND EDIBDF_CODE_ACTION = 'C') AS LastPc
        """;

    internal sealed record Transmission(int AvisRcs, long FirstRcs, long LastRcs, int AvisPc, long FirstPc, long LastPc);

    internal static async Task<Transmission> LireAsync(SqlDataReader r, CancellationToken ct)
    {
        await r.ReadAsync(ct);
        long L(int i) => Convert.ToInt64(r.GetValue(i), CultureInfo.InvariantCulture);
        return new Transmission(r.GetInt32(0), L(1), L(2), r.GetInt32(3), L(4), L(5));
    }

    // RIG v2 ouvre cet écran sans liste (frmEDI_FIBEN.frm : le mois, les tarifs et « Imprimer ») : la liste vient des critères (ChercherAsync).
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (debut, fin) = Mois(recherche, aujourdhui);
        Transmission t;
        await using (var r = await LectureV2.LireAsync(baseGreffe, Comptes, ct, new SqlParameter("@debut", debut), new SqlParameter("@fin", fin)))
            t = await LireAsync(r, ct);
        var mois = debut.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        string S(long n) => n.ToString(CultureInfo.InvariantCulture);
        return new LignesLues(plafond <= 0 ? [] :
        [
            new LigneLue("Transmission FIBEN du greffe", FormeLigne.Joindre(mois, $"{t.AvisRcs} avis RCS", $"{t.AvisPc} avis PC"), "Transmission du mois",
                t.AvisRcs == 0 && t.AvisPc == 0 ? "AFaire" : t.AvisPc == 0 ? "EnCours" : "Validee", [])
            {
                Id = $"FIBEN|{debut:yyyy-MM-dd}",
                Valeurs = ["Greffe", S(t.AvisRcs), S(t.AvisPc), S(t.FirstRcs), S(t.LastRcs), S(t.FirstPc), S(t.LastPc)],
            },
        ], 1);
    }
}

/// <summary>« Rapport FIBEN » (PROC_EDIFIBEN) : « Imprimer » pose le rapport de la transmission du mois dans la file des éditions.</summary>
internal sealed class EcrivainFibenExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_EDIFIBEN";
    public string Ecran => "Rapport FIBEN";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer";
    internal const string Maintenance = "Maintenance", Telecom = "Télécom", PrixRcs = "Prix d'un avis RCS", PrixPc = "Prix d'un avis PC";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du rapport FIBEN : RIG v2 n'a que « {Imprimer} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        if (valeurs.Critere(LecteurFibenExpresso.CritereMois) is { } m && CriteresConsultation.Date(m) is null)
            return IssueGeste.Refuser(new ChampEnErreur(LecteurFibenExpresso.CritereMois, $"Le mois « {m} » n'est pas une date."));
        // Les tarifs (CM_VBSQL : un champ vide vaut 0, SaisieMontant n'admet qu'un montant).
        var erreurs = new List<ChampEnErreur>();
        decimal Tarif(string libelle)
        {
            if (valeurs.Critere(libelle) is not { } s) return 0m;
            if (CriteresConsultation.Montant(s) is { } v) return v;
            erreurs.Add(new ChampEnErreur(libelle, $"« {libelle} » est un montant."));
            return 0m;
        }
        var (maintenance, telecom, rcs, pc) = (Tarif(Maintenance), Tarif(Telecom), Tarif(PrixRcs), Tarif(PrixPc));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        var (debut, fin) = LecteurFibenExpresso.Mois(valeurs, geste.Maintenant);
        LecteurFibenExpresso.Transmission t;
        await using (var r = await geste.LireAsync(LecteurFibenExpresso.Comptes, ct, new SqlParameter("@debut", debut), new SqlParameter("@fin", fin)))
            t = await LecteurFibenExpresso.LireAsync(r, ct);
        var greffe = (await BodaccV2.CodeGreffeAsync(geste, ct) ?? "").Replace("'", "''", StringComparison.Ordinal);
        string M(decimal d) => d.ToString("0.000", CultureInfo.InvariantCulture);
        // La ligne de ##EDIFIBEN (:546-564 et :94-98), aux colonnes du SELECT de l'état (:101-102).
        var requete = $"SELECT {M(maintenance)} AS PMAINTENANCE, {M(telecom)} AS PTELECOM, {M(rcs)} AS PAVRCS, {M(pc)} AS PAVPC, '{greffe}' AS GREFFE, " +
                      $"{t.AvisRcs} AS NBAVISRCS, {t.AvisPc} AS NBAVISPC, '{t.FirstRcs}' AS FIRSTFICRCS, '{t.LastRcs}' AS LASTFICRCS, '{t.FirstPc}' AS FIRSTFICPC, '{t.LastPc}' AS LASTFICPC";
        var titre = debut.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"));
        var total = maintenance + telecom + t.AvisRcs * rcs + t.AvisPc * pc;
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("EDIFIBEN", titre, "Expresso_EDI_FIBEN.rpt", requete, 1, total), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"Transmission de données Fichier FIBEN de {titre} : {t.AvisRcs} avis RCS (fichiers {t.FirstRcs} à {t.LastRcs}), {t.AvisPc} avis PC " +
                                   $"(fichiers {t.FirstPc} à {t.LastPc}), {CriteresConsultation.Euros(total)} ; le rapport est placé dans la file des éditions.",
            [new TraceGeste("demande", $"le rapport FIBEN de {titre}", cle, "a cree", null,
                new { Etat = "Expresso_EDI_FIBEN.rpt", t.AvisRcs, t.AvisPc, Fichiers = new { t.FirstRcs, t.LastRcs, t.FirstPc, t.LastPc }, Tarifs = new { maintenance, telecom, rcs, pc } })],
            [cle]) { Editions = [edition] };
    }
}

/// <summary>« Régénération d'une ligne d'édition » (PROC_REGENLIGNE) : les factures récentes sans ligne d'édition (voir l'en-tête).</summary>
internal sealed class LecteurRegenerationLigne : IRechercheEcran
{
    public string Procedure => "PROC_REGENLIGNE";

    internal const string CritereDemande = "N° de demande";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDemande];

    private const string Requete = """
        SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, f.FACTU_NUMERO_FACTURE, f.FACTU_DATE_CREATION, c.Nom,
               CASE WHEN EXISTS (SELECT 1 FROM v2.LIGNE_EDITION AS l WHERE l.LGEDT_ID_DMND = d.DMND_ID_DMND AND l.LGEDT_CODE_MODELE_DOC = 'FACT_3_IMP') THEN 1 ELSE 0 END AS Ligne,
               COUNT(*) OVER () AS Total
        FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE LEFT JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN
        WHERE /*filtres*/
        ORDER BY f.FACTU_DATE_CREATION DESC, d.DMND_NUM_DEMANDE
        """;

    // RIG v2 ouvre cet écran sans liste (frmGenererLigneEdition.frm : un numéro de demande et « OK ») : la liste vient des critères (ChercherAsync).
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var demande = recherche.Critere(CritereDemande) ?? recherche.Texte?.Trim();
        var (filtre, p) = string.IsNullOrEmpty(demande)
            ? ("f.FACTU_DATE_CREATION >= @depuis AND NOT EXISTS (SELECT 1 FROM v2.LIGNE_EDITION AS l WHERE l.LGEDT_ID_DMND = d.DMND_ID_DMND AND l.LGEDT_CODE_MODELE_DOC = 'FACT_3_IMP')",
               new SqlParameter("@depuis", aujourdhui.Date.AddDays(-30)))
            : ("d.DMND_NUM_DEMANDE = @demande", new SqlParameter("@demande", demande));
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", filtre, StringComparison.Ordinal), Ligne, ct, new SqlParameter("@plafond", plafond), p);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var avec = Convert.ToInt32(r["Ligne"], CultureInfo.InvariantCulture) == 1;
        return new LigneLue($"Demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}",
            FormeLigne.Joindre($"facture {FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE")}", $"du {FormeLigne.Date(FormeLigne.DateDe(r, "FACTU_DATE_CREATION"))}", FormeLigne.Texte(r, "Nom"),
                avec ? "ligne d'édition présente" : "sans ligne d'édition"),
            "Factures", avec ? "Validee" : "AFaire", avec ? [0] : [])
        { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }
}

/// <summary>« Régénération d'une ligne d'édition » (PROC_REGENLIGNE) : « Générer » crée le destinataire et la ligne FACT_3_IMP de la facture.</summary>
internal sealed class EcrivainRegenerationLigne : IEcrivainEcran
{
    public string Procedure => "PROC_REGENLIGNE";
    public string Ecran => "Régénération d'une ligne d'édition";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string Etape = "Demande", ChampDemande = "N° de demande";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var numero = geste.Valeur(Etape, ChampDemande)?.Trim() ?? "";
        if (numero.Length == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(Etape, ChampDemande, "Le numéro de demande doit être renseigné. Veuillez saisir le numéro de demande de la ligne d'édition à regénérer."));
        int? idDemande = null, idClient = null;
        DateTime? creee = null;
        string facture = "";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.DMND_ID_DMND, f.FACTU_ID_CLIEN, f.FACTU_DATE_CREATION, f.FACTU_NUMERO_FACTURE
            FROM v2.DEMANDE AS d INNER JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE WHERE d.DMND_NUM_DEMANDE = @n
            """, ct, new SqlParameter("@n", numero)))
            if (await r.ReadAsync(ct))
            {
                idDemande = r.GetInt32(0);
                idClient = CriteresConsultation.EntierDe(r, "FACTU_ID_CLIEN");
                creee = FormeLigne.DateDe(r, "FACTU_DATE_CREATION");
                facture = FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE");
            }
        if (idDemande is null)
            return IssueGeste.Refuser(IssueGeste.Champ(Etape, ChampDemande, "Cette demande n'existe pas ou ne concerne pas une facture."));
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d AND LGEDT_CODE_MODELE_DOC = 'FACT_3_IMP'", ct,
                         new SqlParameter("@d", idDemande)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0)
                return IssueGeste.Refuser(IssueGeste.Champ(Etape, ChampDemande, "La ligne d'édition existe déjà. Choisissez un autre n° de demande."));
        if (await GestesGestionCommerciale.DestinataireFactureAsync(geste, idClient, creee, ct) is not { } destinataire)
            return IssueGeste.Refuser(IssueGeste.Champ(Etape, ChampDemande, "Erreur à la création de la ligne d'édition : le client de la facture n'a pas d'adresse par défaut."));
        var ligne = await GestesGestionCommerciale.LigneEditionFactureAsync(geste, idDemande.Value, destinataire, ct);
        var cle = ligne.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"La ligne d'édition a été générée correctement : facture {facture} de la demande {numero}, FACT_3_IMP en « Proximité ».",
            [idDemande.Value.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("facture", $"la ligne d'édition de la facture n°{facture}", cle, "a cree", null,
                new { Demande = numero, Modele = "FACT_3_IMP", Destination = "Proximité", Destinataire = destinataire }));
    }
}
