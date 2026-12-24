using System.Globalization;
using Microsoft.Data.SqlClient;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES CREANCES DES PROCEDURES COLLECTIVES COMME RIG v2 : ce que « Ajouter une créance » (PROC_ADDCREANCE) et « Intégrer des
/// créances » (PROC_INTEGCREANCE) partagent -- l'INTEGRATION d'une creance transitoire en ADMISSION (plan « RIG v3 100 %
/// fonctionnel », lot 12, 27/11/2026). « Modifier une créance » (PROC_MODCREANCE) relit et modifie ce qu'elle cree.
///
/// SOURCE (ancien RIG) : IntegrationCreances.GenereCreances (D:\RigApplication\Source\RIG\DLL\Processus\PROC_INTEGCREANCE\INTCREA\
/// 1 Integration des Creances Transitoires\IntegrationCreances.cs:75-539), puis CreanceTransitoire.SauveImportation
/// (Outils\DLL\RigMetier\JUDICIAIRE\Creances\CreanceTransitoire.cs:1063-1160). Pour UNE creance transitoire en admission :
///   1. la PC par son numero (CRTRA_NUM_PC = PRCLL_NUM_PC, CreanceTransitoire.cs:59-73) ; absente -> « PC absente en base » (:110) ;
///   2. une affaire « Intégration auto de créances » (:97, Affaire.CreateAffaire) et sa demande INTCREA, qualifiee (« Q »),
///      nommee « Admission créance &lt;créancier&gt; » (:127-136, Demande.CreateDemandeSeule) -- CreationV2.CreerDemandeAsync ; ses
///      numeros = le numero de la PC (SauveImportation, :1074-1079) ;
///   3. la creance PC (:149-169) : numero d'ordre = nombre de creances de la PC + 1 (ProcedureCollective.AddCreancePC,
///      ProcedureCollective.cs:1899), les montants declares et admis, la nature admise, les observations, l'etat et le rejete
///      COPIES de la transitoire, CRNPC_NATURE_CREANCE = « Nature », monnaie EUR (DEFAULT de RIG_DEV, CREANCE_PC.sql:6) ;
///   4. son creancier PC (:171-185) : civilite, nom, SIREN, references, mode de presentation « RA » si un mandataire le
///      represente, « A » sinon ; le mandataire et l'adresse de la transitoire (CRTRA_ID_MNDTR, CRTRA_ID_ADRBS_CR) s'ils existent ;
///   5. la PC sauvee (SauveImportation :1070 -> ProcedureCollective.Sauve, ProcedureCollective.cs:2943-2970) : compteur de mise
///      a jour + 1, date de mise a jour, etat info (1-2 garde, 3-6 -> 2, sinon 1) ; et le nom d'affaire du fichier = le debiteur
///      de la transitoire s'il differe (IntegrationCreances.cs:526-533) ;
///   6. la transitoire integree : CRTRA_DATE_INSERTION_RIG = maintenant (ImportationTerminee, CreanceTransitoire.cs:975-977).
/// LA CONTESTATION ET LE DEFAUT DE REPONSE (lot 27, plan-0b5d53ce) : ils creent, dans la V2, une instance numerotee, ses parties, l'appel, la
/// decision, les evenements, la facture et les convocations (IntegrationCreances.cs:186-500). Ils s'integrent par ContestationsCreancesV2.cs,
/// avec la saisie d'audience de l'ecran ; ce fichier n'en prend plus la charge (refus d'avant : IntegrerAdmissionAsync).
/// CE QUI CREE UNE INSTANCE ET RESTE NOMME (refuse, sans rien ecrire) : une admission a l'etat 6 (ordonnance sans debat) ou sur une PC ouverte
/// avant le 15/02/2009 (InstanceACreer, CreanceTransitoire.cs:961-965 ; EditionAvisPC :947-951) : la V2 y cree aussi une instance (lot 8, a reprendre).
// PcAsync et TiersAsync sont extraits de l'admission pour etre partages avec ContestationsCreancesV2 ; le comportement de l'admission ne change pas.
/// AVEC LA DEMANDE (plan-0b5d53ce, lot 8, 03/12/2026) : sa categorie et sa ligne du rapport general, ouverte (CategorieEtLigneAsync,
/// CreateDemandeSeule et CreateLigneRappGene, IntegrationCreances.cs:131-138) ; « Intégrer des créances » la valide ensuite
/// (_CloturerDemandes, EcrivainIntegrationCreances), « Ajouter une créance » la laisse qualifiee.
/// LE MANDATAIRE ET L'ADRESSE EN LIGNES : une transitoire qui n'a que les lignes de son mandataire ou de l'adresse du creancier recoit leurs
/// fiches a l'integration (IntegrationCreances.cs:146-150 ; ImportFichierCreances.MandataireAsync et AdresseAsync, les memes qu'a l'import) ;
/// la reference du mandataire passe au creancier (CREPC_REFERENCES_MAND, :182).
/// LA SAUVEGARDE DE LA PC recalcule son etat, son type et son acte de saisine (EcrivainProceduresCollectives.RecalculerAsync).
/// LE COURRIEL DES ERREURS (Outils.SendMailJudHL) : nomme dans le message de l'ecran, sans envoi (EcrivainIntegrationCreances.cs:109-114,
/// ImportFichierCreances.cs:115-122), comme tout service externe du plan.
/// LES AVIS D'ADMISSION (EditionCreances.CRY_TraiterAdmissions, OPE_CREANCES_ADMISSION.cs:447-487 ; mesure sur RIG_DEV le 03/12/2026 : 11 841
/// avis depuis 2025 pour 8 084 admissions) : posés dans la file des éditions, sur la demande du processus, par <see cref="AvisAsync"/>.
/// </summary>
internal static class CreancesPcV2
{
    /// <summary>L'etat d'une PC ouverte avant cette date : la V2 n'edite pas d'avis, elle cree une instance (EditionAvisPC).</summary>
    internal static readonly DateTime DebutAvis = new(2009, 2, 15);

    /// <summary>Les montants d'une creance (transitoire ou PC), dans l'ordre des colonnes de la V2 (CREANCE_TRANSITOIRE.sql).</summary>
    internal static readonly (string Libelle, string Suffixe)[] Montants =
    [
        ("Privilégié échu", "ADMIS_PRIVI_ECHU"), ("Privilégié non échu", "ADMIS_PRIVI_NONECHU"), ("Privilégié provisionnel", "ADMIS_PRIVI_PROVISIONNEL"),
        ("Chirographaire échu", "ADMIS_CHIRO_ECHU"), ("Chirographaire non échu", "ADMIS_CHIRO_NONECHU"), ("Chirographaire provisionnel", "ADMIS_CHIRO_PROVISIONNEL"),
        ("Super privilégié", "ADMIS_SUPER_PRIVI_ECHU"), ("Rejeté", "REJETE"),
    ];

    /// <summary>Le refus de la V2 sans montant (OPE_CREANCE.cs:315-320), au mot pres.</summary>
    internal const string MontantObligatoire =
        "Au moins un montant doit être saisi pour cette créance. Veuillez renseigner au moins un montant de créance dans la ou les cases concernées.";

    /// <summary>Le refus de la V2 quand l'integration echoue (PROC_ADDCREANCE.cs:405-407), ses retours a la ligne en espaces.</summary>
    internal static string EchecIntegration(string erreur)
        => $"Impossible d'intégrer la créance à cause de l'erreur suivante : {erreur}. Veuillez corriger les problèmes pour pouvoir valider l'ajout de la créance.";

    /// <summary>Le refus de la V3 pour une admission qui crée une instance que la V3 ne crée pas encore (état 6, PC ouverte avant le 15/02/2009). La contestation et le défaut de réponse n'y passent plus : ils s'intègrent par ContestationsCreancesV2.cs.</summary>
    internal static string InstanceNonReprise(string cas)
        => $"{cas} : RIG v2 crée alors une instance (numéro de rôle, parties, décision, événements), que la V3 ne crée pas encore. Rien n'est enregistré.";

    internal sealed record Transitoire(int Id, string? NumPc, string Nom, string? Civilite, string? Siren, string? References, int? IdMandataire,
        int? IdAdresse, bool Contestee, bool DefautReponse, string? Etat, string? NomDebiteur, IReadOnlyDictionary<string, decimal?> Admis,
        IReadOnlyDictionary<string, decimal?> Declares, string? NatureAdmise, string? Observations)
    {
        /// <summary>Les lignes du mandataire et de l'adresse du creancier, quand la transitoire n'a pas encore leurs fiches
        /// (CRTRA_NOM_MAND..., CRTRA_LIGNE_ADRESSE_CR...), et la reference du mandataire (CRTRA_REF_MAND).</summary>
        public LignesTransitoire Lignes { get; init; } = new();

        /// <summary>L'audience saisie par la V2 sur la contestation (CRTRA_ID_CAB, CRTRA_TYPE_CLASSEMENT, CRTRA_HEURE_CONVOC,
        /// CRTRA_LIEU_CONTEST_CREANCE), la date de l'acte introductif (CRTRA_DATE_ACTE) et l'adresse du mandataire (CRTRA_ID_ADRBS_MAND).</summary>
        public int? IdCabinet { get; init; }
        public string? Classement { get; init; }
        public string? Heure { get; init; }
        public string? Lieu { get; init; }
        public DateTime? DateActe { get; init; }
        public int? IdAdresseMand { get; init; }
    }

    /// <summary>Les colonnes « en lignes » d'une transitoire (CREANCE_TRANSITOIRE.sql), vides si la base ne les a pas.</summary>
    internal sealed record LignesTransitoire(string CiviliteMand = "", string NomMand = "", string LigneMand = "", string SuiteMand = "",
        string CpMand = "", string VilleMand = "", string? PaysMand = null, string LigneCr = "", string SuiteCr = "", string CpCr = "",
        string VilleCr = "", string? PaysCr = null, string? RefMand = null);

    internal sealed record CreanceIntegree(int IdCreancePc, int NumeroOrdre, int IdCreancier, int IdPc, string NumPc, DemandeCreee Demande);

    private static readonly string[] Declares = ["DECLARE_PRIVI_ECHU", "DECLARE_PRIVI_NONECHU", "DECLARE_CHIRO_ECHU", "DECLARE_CHIRO_NONECHU"];

    /// <summary>La creance transitoire <paramref name="id"/>, sous verrou ; null si absente ou deja integree.</summary>
    internal static async Task<Transitoire?> TransitoireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        var colonnes = string.Join(", ", Montants.Select(m => "CRTRA_" + m.Suffixe).Concat(Declares.Select(d => "CRTRA_" + d)));
        // Les lignes du mandataire et de l'adresse (ChargerMandataire / ChargerAdresseCreancier) : une base de banc partielle ne les a pas.
        var presentes = await RelancesRsurv.ColonnesAsync(geste, "v2.CREANCE_TRANSITOIRE", ct);
        string L(string c) => presentes.Contains(c) ? c : $"NULL AS {c}";
        var lignes = string.Join(", ", LignesColonnes.Select(L));
        var audience = string.Join(", ", AudienceColonnes.Select(L));
        await using var r = await geste.LireAsync($"""
            SELECT CRTRA_ID_CRTRA, CRTRA_NUM_PC, CRTRA_NOM_CR, CRTRA_CIVILITE_CR, CRTRA_SIREN, CRTRA_REFERENCES_CR, CRTRA_ID_MNDTR, CRTRA_ID_ADRBS_CR,
                   CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_ETAT_CREANCE, CRTRA_NOM_DEBITEUR, CRTRA_NATURE_CREANCE_ADM,
                   CRTRA_OBSERVATIONS, {colonnes}, {lignes}, {audience}
            FROM v2.CREANCE_TRANSITOIRE WITH (UPDLOCK, HOLDLOCK)
            WHERE CRTRA_ID_CRTRA = @id AND CRTRA_DATE_INSERTION_RIG IS NULL
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        return new Transitoire(id, T("CRTRA_NUM_PC"), FormeLigne.Texte(r, "CRTRA_NOM_CR"), T("CRTRA_CIVILITE_CR"), T("CRTRA_SIREN"),
            T("CRTRA_REFERENCES_CR"), CriteresConsultation.EntierDe(r, "CRTRA_ID_MNDTR"), CriteresConsultation.EntierDe(r, "CRTRA_ID_ADRBS_CR"),
            CriteresConsultation.Vrai(r, "CRTRA_CREANCE_IS_CONTESTE"), CriteresConsultation.Vrai(r, "CRTRA_DEFAUT_REPONSE"), T("CRTRA_ETAT_CREANCE"),
            T("CRTRA_NOM_DEBITEUR"), Montants.ToDictionary(m => m.Suffixe, m => CriteresConsultation.Decimal(r, "CRTRA_" + m.Suffixe)),
            Declares.ToDictionary(d => d, d => CriteresConsultation.Decimal(r, "CRTRA_" + d)), T("CRTRA_NATURE_CREANCE_ADM"), T("CRTRA_OBSERVATIONS"))
        {
            Lignes = new LignesTransitoire(FormeLigne.Texte(r, "CRTRA_CIVILITE_MAND").Trim(), FormeLigne.Texte(r, "CRTRA_NOM_MAND").Trim(),
                FormeLigne.Texte(r, "CRTRA_LIGNE_ADRESSE_MAND"), FormeLigne.Texte(r, "CRTRA_SUITE_ADRESSE_MAND"), FormeLigne.Texte(r, "CRTRA_CP_MAND"),
                FormeLigne.Texte(r, "CRTRA_VILLE_MAND"), T("CRTRA_PAYS_MAND"), FormeLigne.Texte(r, "CRTRA_LIGNE_ADRESSE_CR"),
                FormeLigne.Texte(r, "CRTRA_SUITE_ADRESSE_CR"), FormeLigne.Texte(r, "CRTRA_CP_CR"), FormeLigne.Texte(r, "CRTRA_VILLE_CR"), T("CRTRA_PAYS_CR"),
                T("CRTRA_REF_MAND")),
            IdCabinet = CriteresConsultation.EntierDe(r, "CRTRA_ID_CAB"), Classement = T("CRTRA_TYPE_CLASSEMENT"),
            Heure = T("CRTRA_HEURE_CONVOC"), Lieu = T("CRTRA_LIEU_CONTEST_CREANCE"), DateActe = FormeLigne.DateDe(r, "CRTRA_DATE_ACTE"),
            IdAdresseMand = CriteresConsultation.EntierDe(r, "CRTRA_ID_ADRBS_MAND"),
        };
    }

    private static readonly string[] LignesColonnes =
    [
        "CRTRA_CIVILITE_MAND", "CRTRA_NOM_MAND", "CRTRA_LIGNE_ADRESSE_MAND", "CRTRA_SUITE_ADRESSE_MAND", "CRTRA_CP_MAND", "CRTRA_VILLE_MAND",
        "CRTRA_PAYS_MAND", "CRTRA_LIGNE_ADRESSE_CR", "CRTRA_SUITE_ADRESSE_CR", "CRTRA_CP_CR", "CRTRA_VILLE_CR", "CRTRA_PAYS_CR", "CRTRA_REF_MAND",
    ];

    /// <summary>Les colonnes de l'audience d'une contestation et l'adresse du mandataire (CREANCE_TRANSITOIRE, SSDT de RIG v2).</summary>
    private static readonly string[] AudienceColonnes =
        ["CRTRA_ID_CAB", "CRTRA_TYPE_CLASSEMENT", "CRTRA_HEURE_CONVOC", "CRTRA_LIEU_CONTEST_CREANCE", "CRTRA_DATE_ACTE", "CRTRA_ID_ADRBS_MAND"];

    /// <summary>La PC d'une creance : son id, son numero, sa date d'ouverture (ou de sauvegarde), son nom de fichier, son etat info, son
    /// entreprise (PRCLL_ID_RPRTR : le representant du defendeur de l'instance, 497611) et son client (PRCLL_ID_CLIEN : la facture).</summary>
    internal sealed record Pc(int Id, string Numero, DateTime? DateSauvOuv, string? NomAffaireFichier, string? EtatInfo, int? IdEntreprise, int? IdClient,
                              int? IdDossier, int? IdNonInscrit);

    /// <summary>La PC de la creance transitoire (CRTRA_NUM_PC = PRCLL_NUM_PC, CreanceTransitoire.cs:59-73) ; null si absente. Son debiteur est lu par
    /// ses liens (PRCLL_ID_DSRCS, PRCLL_ID_NINSC : CreationPcV2.DebiteurDePartieAsync), pas par son numero.</summary>
    internal static async Task<Pc?> PcAsync(GesteEnCours geste, Transitoire t, CancellationToken ct)
    {
        var presentes = await RelancesRsurv.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct);
        string C(string c) => presentes.Contains(c) ? c : $"NULL AS {c}";
        var dossier = C("PRCLL_ID_DSRCS");
        var ninsc = C("PRCLL_ID_NINSC");
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) PRCLL_ID_PRCLL, PRCLL_NUM_PC, ISNULL(PRCLL_DATE_SAUVEGARDE, PRCLL_DATE_OUVERTURE) AS DateSauvOuv,
                   PRCLL_NOM_AFFAIRE_FICHIER, PRCLL_ETAT_INFO, PRCLL_ID_RPRTR, PRCLL_ID_CLIEN, {dossier}, {ninsc}
            FROM v2.PROCEDURE_COLLECTIVE WITH (UPDLOCK, HOLDLOCK) WHERE PRCLL_NUM_PC = @num ORDER BY PRCLL_ID_PRCLL
            """, ct, new SqlParameter("@num", (object?)t.NumPc ?? DBNull.Value));
        if (!await r.ReadAsync(ct)) return null;
        return new Pc(r.GetInt32(0), FormeLigne.Texte(r, "PRCLL_NUM_PC"), FormeLigne.DateDe(r, "DateSauvOuv"),
            r["PRCLL_NOM_AFFAIRE_FICHIER"] as string, r["PRCLL_ETAT_INFO"] as string,
            CriteresConsultation.EntierDe(r, "PRCLL_ID_RPRTR"), CriteresConsultation.EntierDe(r, "PRCLL_ID_CLIEN"),
            CriteresConsultation.EntierDe(r, "PRCLL_ID_DSRCS"), CriteresConsultation.EntierDe(r, "PRCLL_ID_NINSC"));
    }

    /// <summary>
    /// Le mandataire et les adresses de la creance (IntegrationCreances.cs:146-150 ; ChargerMandataire, CreanceTransitoire.cs:303-330 ;
    /// ChargerAdresseCreancier, :442-525) : la transitoire qui n'a que leurs lignes recoit leurs fiches, comme sa sauvegarde dans RIG v2
    /// (Sauve, :550-566). Commun a l'admission et a la contestation (lot 27). Rend (mandataire, adresse du creancier, adresse du mandataire).
    /// </summary>
    internal static async Task<(int? IdMandataire, int? IdAdresse, int? IdAdresseMand)> TiersAsync(GesteEnCours geste, Transitoire t, CancellationToken ct)
    {
        var (idMandataire, idAdresse) = (t.IdMandataire, t.IdAdresse);
        int? idAdresseMand = null;
        var l = t.Lignes;
        if (idMandataire is null && l.NomMand.Length > 0)
        {
            int? adresse = null;
            if (l.CpMand.Trim().Length > 0 && l.VilleMand.Trim().Length > 0)
            {
                var (ville, pays) = ImportFichierCreances.France(l.VilleMand, l.PaysMand);
                adresse = await ImportFichierCreances.AdresseAsync(geste, l.LigneMand.Trim(), l.CpMand.Trim(), ville.Trim(), pays, l.SuiteMand.Trim(), ct);
            }
            (idMandataire, _, idAdresseMand) = await ImportFichierCreances.MandataireAsync(geste, l.CiviliteMand,
                l.NomMand.Length > 128 ? l.NomMand[..128] : l.NomMand, adresse, ct);
        }
        if (idAdresse is null && (l.CpCr.Trim().Length > 0 || l.VilleCr.Trim().Length > 0))
        {
            var (ville, pays) = ImportFichierCreances.France(l.VilleCr, l.PaysCr);
            idAdresse = await ImportFichierCreances.AdresseAsync(geste, l.LigneCr.Trim(), l.CpCr.Trim(), ville.Trim(), pays, l.SuiteCr.Trim(), ct);
        }
        return (idMandataire, idAdresse, idAdresseMand);
    }

    /// <summary>
    /// Integre <paramref name="t"/> en admission (en tete). Rend la creance PC creee, ou l'erreur de la V2 (CRTRA_NATURE_ERREUR) ou le
    /// cas non repris, a refuser par l'ecrivain (le socle annule alors tout ce que le geste a ecrit).
    /// </summary>
    internal static async Task<(CreanceIntegree? Creance, string? Erreur, string? NatureErreurV2)> IntegrerAdmissionAsync(GesteEnCours geste, Transitoire t,
        CancellationToken ct)
    {
        // La contestation et le defaut de reponse s'integrent par ContestationsCreancesV2 (lot 27), avec leur audience : ce chemin ne les prend pas.
        if (t.Contestee || t.DefautReponse)
            return (null, "Une contestation ou un défaut de réponse s'intègre avec son audience (écran « Intégrer des créances »)", null);
        if (t.Etat?.Trim() == "6") return (null, InstanceNonReprise("Une admission à l'état 6 (ordonnance sans débat)"), null);

        var pc = await PcAsync(geste, t, ct);
        if (pc is null) return (null, EchecIntegration("PC absente en base"), "PC absente en base");
        // EditionAvisPC (CreanceTransitoire.cs:947-951) : une PC ouverte (ou sauvegardee) avant le 15/02/2009 n'a pas d'avis.
        // ForcerEditionAvis ne vaut que pour Villefranche (6903) et Aurillac (1501), ParametrageCreance.cs:437-441.
        if (pc.DateSauvOuv is not { } ouverture || ouverture < DebutAvis)
            return (null, InstanceNonReprise($"Une admission sur la PC {pc.Numero}, ouverte avant le 15/02/2009 (sans avis d'admission)"), null);

        // Sans arrivee, comme RIG v2 : l'INTCREA est cree par Demande.CreateDemandeSeule (IntegrationCreances.cs:131, DMND_ID_ARRV nul), et
        // sa ligne du rapport ouverte est posee plus bas (LIGNE_RAPP_GENE). Mesure par le banc PROC_INTEGCREANCE (lot 8).
        var (demande, refus) = await CreerDemandeAsync(geste, "INTCREA", "Q", ct);
        if (demande is null) return (null, refus, null);
        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @libelle WHERE AFFRE_ID_AFFRE = @id", ct,
            new SqlParameter("@libelle", "Intégration auto de créances"), new SqlParameter("@id", demande.IdAffaire));
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_LES_NUMEROS = @num, DMND_NUM_INDICATIF = @num WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", "Admission créance " + t.Nom), new SqlParameter("@num", pc.Numero), new SqlParameter("@id", demande.Id));
        await CategorieEtLigneAsync(geste, demande.Id, ct);

        // Le mandataire et les adresses en lignes (IntegrationCreances.cs:146-150) : TiersAsync, commun a la contestation (lot 27).
        var (idMandataire, idAdresse, idAdresseMand) = await TiersAsync(geste, t, ct);
        var l = t.Lignes;

        var valeursCreancier = new Dictionary<string, object?>
        {
            ["CREPC_CIVILITE"] = t.Civilite, ["CREPC_NOM"] = t.Nom, ["CREPC_SIREN"] = t.Siren, ["CREPC_REFERENCES"] = t.References,
            ["CREPC_MODE_PRESENTATION"] = idMandataire is null ? "A" : "RA", ["CREPC_ID_MNDTR"] = idMandataire,
            ["CREPC_ID_ADRBS"] = idAdresse, ["CREPC_SUBROGE"] = false,
        };
        // creancier.CREPC_REFERENCES_MAND = CRTRA_REF_MAND (IntegrationCreances.cs:182), colonne de RIG_DEV qu'une base de banc peut ne pas avoir.
        if ((await RelancesRsurv.ColonnesAsync(geste, "v2.CREANCIER_PC", ct)).Contains("CREPC_REFERENCES_MAND")) valeursCreancier["CREPC_REFERENCES_MAND"] = l.RefMand;
        var creancier = await geste.InsererAsync("v2.CREANCIER_PC", "CREPC_ID_CREPC", valeursCreancier, ct);
        int ordre;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.CREANCE_PC WITH (UPDLOCK, HOLDLOCK) WHERE CRNPC_ID_PRCLL = @pc", ct,
                         new SqlParameter("@pc", pc.Id)))
        {
            await r.ReadAsync(ct);
            ordre = r.GetInt32(0) + 1;
        }
        var valeurs = new Dictionary<string, object?>
        {
            ["CRNPC_ID_PRCLL"] = pc.Id, ["CRNPC_NUM_ORDRE"] = (short)ordre, ["CRNPC_ID_CREPC"] = creancier, ["CRNPC_MONNAIE"] = "EUR",
            ["CRNPC_NATURE_CREANCE"] = "Nature", ["CRNPC_NATURE_CREANCE_ADM"] = t.NatureAdmise, ["CRNPC_OBSERVATIONS"] = t.Observations,
            ["CRNPC_ETAT_CREANCE"] = t.Etat ?? "0",
        };
        foreach (var (_, suffixe) in Montants) valeurs["CRNPC_" + suffixe] = t.Admis[suffixe];
        foreach (var d in Declares) valeurs["CRNPC_" + d] = t.Declares[d];
        var creance = await geste.InsererAsync("v2.CREANCE_PC", "CRNPC_ID_CRNPC", valeurs, ct);

        await SauverProcedureAsync(geste, pc.Id, t.NomDebiteur, ct);
        // La transitoire integree (ImportationTerminee, CreanceTransitoire.cs:975-977) et les fiches qu'elle a recues (Sauve, :553-566).
        await geste.EcrireAsync("""
            UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_DATE_INSERTION_RIG = @maintenant, CRTRA_NATURE_ERREUR = NULL,
                CRTRA_ID_MNDTR = @mandataire, CRTRA_ID_ADRBS_CR = @adresse,
                CRTRA_ID_ADRBS_MAND = CASE WHEN @mandataire IS NULL THEN CRTRA_ID_ADRBS_MAND ELSE ISNULL(@adresseMand, CRTRA_ID_ADRBS_MAND) END
            WHERE CRTRA_ID_CRTRA = @id
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", t.Id),
            new SqlParameter("@mandataire", (object?)idMandataire ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
            new SqlParameter("@adresse", (object?)idAdresse ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
            new SqlParameter("@adresseMand", (object?)idAdresseMand ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int });
        return (new CreanceIntegree(creance, ordre, creancier, pc.Id, pc.Numero, demande), null, null);
    }

    /// <summary>La procedure sauvee avec chaque creance, admission comme contestation (CreanceTransitoire.SauveImportation, :1069 : procedureCollective.Sauve) : son compteur, sa date de mise a
    /// jour, le nom que le fichier du mandataire lui donne (IntegrationCreances.cs:522-530) et son etat recalcule.</summary>
    internal static async Task SauverProcedureAsync(GesteEnCours geste, int idPc, string? nomDebiteur, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE v2.PROCEDURE_COLLECTIVE SET
                PRCLL_COMPTEUR_MAJ = ISNULL(PRCLL_COMPTEUR_MAJ, 0) + 1, PRCLL_DATE_MAJ = @maintenant,
                PRCLL_ETAT_INFO = CASE WHEN PRCLL_ETAT_INFO IN ('1', '2') THEN PRCLL_ETAT_INFO
                                       WHEN PRCLL_ETAT_INFO IN ('3', '4', '5', '6') THEN '2' ELSE '1' END,
                PRCLL_NOM_AFFAIRE_FICHIER = CASE WHEN @debiteur IS NOT NULL AND @debiteur <> PRCLL_NOM_AFFAIRE
                                                 AND ISNULL(PRCLL_NOM_AFFAIRE_FICHIER, '') <> @debiteur THEN LEFT(@debiteur, 250)
                                                 ELSE PRCLL_NOM_AFFAIRE_FICHIER END
            WHERE PRCLL_ID_PRCLL = @id
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@debiteur", (object?)nomDebiteur ?? DBNull.Value),
            new SqlParameter("@id", idPc));
        // ProcedureCollective.Sauve (:2959-2965) recalcule aussi l'etat et le type de la PC et son acte de saisine : le meme calcul que la fiche
        // « Procédure collective » (EcrivainProceduresCollectives.RecalculerAsync). Le nombre d'etablissements n'est recompte que si la
        // sauvegarde a charge leur liste (:2971), ce que l'integration ne fait pas.
        if (await LecteurProceduresCollectives.LireProcedureAsync(geste.Base, geste.Transaction, $"P-{idPc.ToString(CultureInfo.InvariantCulture)}", ct)
                is { } lue)
            await EcrivainProceduresCollectives.RecalculerAsync(geste, lue, ct);
    }

    /// <summary>LA DEMANDE D'UN LOT de creances d'une procedure : « <paramref name="mode"/> de N créances pour <procedure> » (N créances au pluriel meme pour une, comme RIG v2), validee, au numero
    /// de la procedure, avec son arrivee. Commune aux admissions (OPE_CREANCES_ADMISSION.cs:327-335), aux contestations et aux defauts de reponse.</summary>
    internal static async Task<(DemandeCreee? Demande, string Nom, string? Refus)> DemandeDuLotAsync(GesteEnCours geste, string mode, int nombre, int idPc, string numPc, CancellationToken ct)
    {
        var nomPc = "";
        await using (var r = await geste.LireAsync("SELECT PRCLL_NOM_AFFAIRE FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @id", ct, new SqlParameter("@id", idPc)))
            if (await r.ReadAsync(ct)) nomPc = FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE");
        var (demande, refus) = await CreerDemandeAvecArriveeAsync(geste, "INTCREA", "V", ct);
        if (demande is null) return (null, "", refus);
        var nom = $"{mode} de {nombre} créances pour {nomPc}";
        if (nom.Length > 255) nom = nom[..255];
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_NOM = @nom, DMND_LES_NUMEROS = @num, DMND_NUM_INDICATIF = @num WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@nom", nom), new SqlParameter("@num", numPc), new SqlParameter("@id", demande.Id));
        return (demande, nom, null);
    }

    /// <summary>
    /// Ce que Demande.CreateDemandeSeule et CreateLigneRappGene ecrivent avec la demande d'une creance (Demande.cs:657-683 et :625-631 ;
    /// IntegrationCreances.cs:131-138) : sa CATEGORIE (Metier.CategorieId(« INTCREA ») -- dans la base V3 le type de demande rec.TypeDemande de
    /// reference INTCREA ; aucun, rien, comme RIG_DEV ou aucune CATEGORIE n'a cette reference) et sa LIGNE DU RAPPORT GENERAL (LigneRappGene.cs:53-74 :
    /// la demande, l'agent, la date du jour, ligne 1, l'heure de debut, le poste), qui reste OUVERTE. Ni arrivee (DMND_ID_ARRV vide) ni verrou
    /// d'affaire : mesure sur RIG_DEV le 03/12/2026 (demandes 7024785, 7024786 : sans arrivee, affaire sans agent, ligne sans heure de fin).
    /// C'est ce qui separe cette demande de CreationV2.EnregistrerDemandeAsync (lot 5, socle des demandes de la V3), qui pose l'arrivee
    /// et verrouille l'affaire ; les colonnes ecrites sont les siennes (EcritureDemandes.cs:77). Une table absente (banc) n'est pas ecrite.
    /// </summary>
    internal static async Task CategorieEtLigneAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        if ((await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE", ct)).Contains("DMND_ID_CTGR")
            && await EcransMain.DemandeClotureeV2.ColonneAsync(geste, "rec.TypeDemande", "Reference", ct))
        {
            int? categorie;
            await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.TypeDemande WHERE Reference = 'INTCREA' ORDER BY Id", ct))
                categorie = await r.ReadAsync(ct) ? Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture) : null;
            if (categorie is { } c)
                await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_CTGR = @c WHERE DMND_ID_DMND = @d", ct,
                    new SqlParameter("@c", c), new SqlParameter("@d", idDemande));
        }
        var colLigne = await RelancesRsurv.ColonnesAsync(geste, "v2.LIGNE_RAPP_GENE", ct);
        if (colLigne.Count == 0) return;
        int? agent;
        await using (var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct,
                         new SqlParameter("@c", geste.Agent.CompteWindows)))
            agent = await r.ReadAsync(ct) && r["IdV2"] is int v ? v : null;
        var ligne = new Dictionary<string, object?>
        {
            ["LRPGN_ID_DMND"] = idDemande, ["LRPGN_ID_UTLST"] = agent, ["LRPGN_DATE_EFFECTIVE"] = geste.Maintenant.Date, ["LRPGN_NUM_LIGNE"] = 1,
            ["LRPGN_HEURE_DEBUT_SAISIE"] = geste.Maintenant, ["LRPGN_HEURE_FIN"] = null, ["LRPGN_ETAT_DEMANDE_SORTIE"] = "",
            ["LRPGN_SERVEUR_APPLI"] = $"RIG v3/{geste.Agent.CompteWindows}",
        };
        await geste.InsererAsync("v2.LIGNE_RAPP_GENE", "LRPGN_ID_LRPGN", ligne.Where(c => colLigne.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value), ct);
    }

    /// <summary>La trace d'une admission integree : la creance PC, ses montants admis.</summary>
    internal static TraceGeste Trace(Transitoire t, CreanceIntegree c) =>
        new("affaire", $"la créance n° {c.NumeroOrdre} de la PC {c.NumPc} ({t.Nom})", c.IdCreancePc.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new
            {
                Transitoire = t.Id, Pc = c.NumPc, Creancier = t.Nom, Demande = c.Demande.Numero,
                Montants = Montants.Where(m => t.Admis[m.Suffixe] is not null).ToDictionary(m => m.Libelle, m => t.Admis[m.Suffixe]),
            });

    // ------------------------------------------------------------ LES AVIS D'ADMISSION (lot 8, plan-0b5d53ce, 03/12/2026)

    /// <summary>Les documents des avis d'admission, au mot pres (EditionCreances.cs:514-561 et :568).</summary>
    internal const string AvisCreancier = "Avis au créancier / mandataire", AvisRepresentant = "Avis au représentant des créanciers",
                          AvisAdministrateur = "Avis à l'administrateur judiciaire", Bordereau = "Bordereau d'admission de créances";

    /// <summary>Le code CFEC d'un avis qui va au coffre-fort de l'organe (CRY_CreateDemandeEdition, EditionCreances.cs:1000).</summary>
    internal const string CfecAvis = "AVIS_ADM_CREANCE";

    /// <summary>Les fonctions dont l'avis va au coffre-fort ou a la file Amitel des mandataires (EditionCreances.cs:996).</summary>
    private static readonly string[] FonctionsMandataires = ["LIQ", "LQJ", "RDC", "MDJ", "ADJ", "MJ"];

    /// <summary>L'ordre ou RIG v2 cherche le representant des creanciers (Destinataire_RepresentantCreanciers, CreanceToEdit.cs:410-431) :
    /// la premiere fonction qui a un organe en mission, et chacun de ses organes recoit l'avis.</summary>
    private static readonly string[] Representants = ["RDC", "LIQ", "LQJ", "MDJ", "MJ"];

    private sealed record DestinataireAvis(string? Code, string? Valeur, string Designation, string? Adresse, string? Mail, string? Coffre,
                                           string? Reference);

    private sealed record AvisPrevu(string Titre, string Libelle, string LibelleSource, DestinataireAvis Destinataire, string NomRpt,
                                    string Requete);

    /// <summary>La demande du processus qui porte les avis d'une PC, et le nombre d'editions posees (avis et bordereau).</summary>
    internal sealed record AvisPoses(DemandeCreee Demande, string Nom, int Editions, string NumPc);

    /// <summary>
    /// LES AVIS D'ADMISSION des <paramref name="admissions"/> integrees sur UNE procedure collective (RIG v2 n'integre qu'une PC a la fois :
    /// l'onglet de sa selection). SOURCE : _GenererLesDemandesEdition (OPE_CREANCES_ADMISSION.cs:447-487) -> EditionCreances.CRY_TraiterAdmissions
    /// (Edition des Créances\EditionCreances.cs:181-333), la branche « EditionAvis » (une PC ouverte depuis le 15/02/2009 : la seule que la V3
    /// integre, IntegrerAdmissionAsync) de CRY_GenererRapportsAdmission (:488-561) :
    ///   - pour chaque creance, dans l'ordre de l'integration : « Avis au créancier / mandataire » a son mandataire s'il en a un (CREAN_MDJ, le
    ///     MANDATAIRE), sinon au creancier (CREAN) -- Destinataire_CreancierOuMandataire, CreanceToEdit.cs:345-391 ; « Avis au représentant des
    ///     créanciers » a chaque organe de la premiere fonction RDC, LIQ, LQJ, MDJ, MJ en mission ; « Avis à l'administrateur judiciaire » a
    ///     chaque ADJ en mission (:410-442) ;
    ///   - puis le « Bordereau d'admission de créances » de toutes les creances, au document interne (CRY_GenererRapportsGlobalAdmissions, :564-575) ;
    ///   - l'avis au debiteur n'existe plus (commente, FT 16206, :522-533) : ni avis ni LRAR au debiteur (:278-318, sans edition « débiteur »).
    /// Chaque edition : le titre et son ordre « (i/n) » quand le creancier a plusieurs creances (TexteOrdre, CreanceToEdit.cs:53-60), le libelle
    /// source = le creancier et son ordre (le n° de PC pour le bordereau), son destinataire en colonnes ; un organe a coffre-fort : envoi au
    /// coffre, code CFEC AVIS_ADM_CREANCE, sans impression ; sinon la file Amitel des reglages ETCREA_EDITION_* (ParametrageCreance.cs:320-337 ;
    /// EditionCreances.cs:991-1006). Les editions triees par leur document (:146). Elles sont sur la DEMANDE DU PROCESSUS : « Admissions de N
    /// créances pour » + le nom de la PC, ses numeros = la PC, validee (OPE_CREANCES_ADMISSION.cs:326-332), avec son arrivee AUT (sans DOSSIER_DEMANDE).
    /// Mesure sur RIG_DEV le 03/12/2026 : demande 6985490 « Admissions de 7 créances pour La SAS Groupe XS EVENTS » (2025RJ0510, arrivee
    /// A2604301031 AUT), 7 avis CREAN/CREAN_MDJ, 7 avis LIQ 665 (CFEC AVIS_ADM_CREANCE, sans impression), 1 bordereau « Document interne » ;
    /// demande 7022482 : les avis ADJ d'abord, puis CREAN, puis MDJ.
    /// L'ETAT CRYSTAL : RIG v2 le genere sur le poste (RigCrystalReport -> PDF -> GED, CRY_GenerationCrystal :897-963, CRY_SaveReport :1052-1076)
    /// puis enregistre l'edition emise (EMISSION_SIMPLE, phase G, son document) ; la V3 n'a pas de generateur Crystal : elle pose l'etat dans la
    /// file des editions (phase C), au type et a la maquette que RIG v2 enregistre (EMISSION_SIMPLE, ETCREA_Avis_<greffe>, ETCREA_Bord_<greffe> : DMNED_CODE_MAQUETTE = NomRapport,
    /// EditionCreances.cs:1040 ; les 20 134 de RIG_DEV depuis 2025), avec ce que la V2 donne a l'etat : TitreEtat, Destinataire, AdrDesti
    /// (:862-866), NOMRPT (ETCREA_Avis.rpt, ETCREA_Bord.rpt -- la variante du greffe, ETCREA_Avis_3801 dans RIG_DEV, se trouve sur le poste,
    /// RigGreffe.GetRapportCrystal) et REQUETE, qui relit les creances PC (la V2 : sa table temporaire, :335-486, effacee apres l'etat). Les
    /// parametres du greffe (GreffeNom, GreffeAdresseComplete, GreffeVille, GreffeTelephone) sont relus par le generateur dans la base du
    /// greffe, comme EditionsEtatsV2. Rend la demande et ses editions, ou le refus de sa numerotation (rien n'est alors ecrit : le socle annule).
    /// </summary>
    internal static async Task<(AvisPoses? Avis, string? Refus)> AvisAsync(GesteEnCours geste, IReadOnlyList<(Transitoire T, CreanceIntegree C)> admissions,
        CancellationToken ct)
    {
        if (admissions.Count == 0) return (null, null);
        var (idPc, numPc) = (admissions[0].C.IdPc, admissions[0].C.NumPc);
        var fileAmitel = await CreationPcV2.ParametreAsync(geste, "ETCREA_EDITION_FILE_AMITEL", ct) ?? "";
        var admissionAmitel = (await CreationPcV2.ParametreAsync(geste, "ETCREA_EDITION_ADMISSIONS_AMITEL", ct))?.Trim() == "1";
        var mandataireAmitel = (await CreationPcV2.ParametreAsync(geste, "ETCREA_EDITION_AVIS_MANDATAIRE_AMITEL", ct))?.Trim() == "1";

        // Les organes en mission de la PC (GERER_PC), dans leur ordre.
        var gerer = await EditionsV2.ColonnesAsync(geste, "v2.GERER_PC", ct);
        var numeroInterne = gerer.Contains("GRRPC_NUMERO_INTERNE") ? "g.GRRPC_NUMERO_INTERNE" : "CAST(NULL AS varchar(40))";
        var organes = new List<(string Fonction, int Id, string Abrege, string? Reference)>();
        await using (var r = await geste.LireAsync($"""
            SELECT g.GRRPC_FONCTION_PC, g.GRRPC_ID_MNDPC, ISNULL(RTRIM(m.MNDPC_ABREGE), '') AS Abrege, {numeroInterne} AS Reference
            FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
            WHERE g.GRRPC_ID_PRCLL = @pc AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0 ORDER BY g.GRRPC_NUM_ORDRE, g.GRRPC_ID_MNDPC
            """, ct, new SqlParameter("@pc", idPc)))
            while (await r.ReadAsync(ct))
                organes.Add((FormeLigne.Texte(r, "GRRPC_FONCTION_PC").Trim(), r.GetInt32(1), FormeLigne.Texte(r, "Abrege"),
                    r["Reference"] is string s && s.Trim().Length > 0 ? s.Trim() : null));
        async Task<List<DestinataireAvis>> OrganesAsync(IEnumerable<(string Fonction, int Id, string Abrege, string? Reference)> lus)
        {
            var liste = new List<DestinataireAvis>();
            foreach (var (fonction, id, abrege, reference) in lus)
            {
                var o = await DepotsPcV2.OrganeAsync(geste, fonction, id, abrege, reference, ct);
                liste.Add(new DestinataireAvis(o.Fonction, id.ToString(CultureInfo.InvariantCulture), o.Designation, o.Adresse, o.Mail, o.Coffre, o.Reference));
            }
            return liste;
        }
        var codeRepresentant = Representants.FirstOrDefault(f => organes.Any(o => o.Fonction == f));
        var representants = await OrganesAsync(organes.Where(o => o.Fonction == codeRepresentant));
        var administrateurs = await OrganesAsync(organes.Where(o => o.Fonction == "ADJ"));

        var prevus = new List<AvisPrevu>();
        var ids = string.Join(", ", admissions.Select(a => a.C.IdCreancePc.ToString(CultureInfo.InvariantCulture)));
        foreach (var (t, c) in admissions)
        {
            // TexteOrdre : « (i/n) » parmi les creances du meme creancier (GetListToEditFromTransitoires, CreanceToEdit.cs:540-561).
            var memes = admissions.Where(a => string.Equals(a.T.Nom, t.Nom, StringComparison.OrdinalIgnoreCase)).ToList();
            var ordre = memes.Count == 1 ? "" : $" ({memes.FindIndex(a => a.C.IdCreancePc == c.IdCreancePc) + 1}/{memes.Count})";
            var source = t.Nom.ToUpper(CultureInfo.GetCultureInfo("fr-FR")) + ordre;
            var requete = $"""
                SELECT c.*, cr.* FROM CREANCE_PC AS c JOIN CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC WHERE c.CRNPC_ID_CRNPC = {c.IdCreancePc.ToString(CultureInfo.InvariantCulture)}
                """;
            void Ajouter(string libelle, DestinataireAvis d) => prevus.Add(new AvisPrevu(libelle + ordre, libelle, source, d, "ETCREA_Avis.rpt", requete));
            Ajouter(AvisCreancier, await CreancierAsync(geste, c.IdCreancier, ct));
            foreach (var d in representants) Ajouter(AvisRepresentant, d);
            foreach (var d in administrateurs) Ajouter(AvisAdministrateur, d);
        }
        var francais = StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), ignoreCase: false);
        var ordonnes = prevus.OrderBy(p => p.Libelle, francais).ToList();
        ordonnes.Add(new AvisPrevu(Bordereau, Bordereau, numPc, new DestinataireAvis(null, null, "Document interne", null, null, null, null), "ETCREA_Bord.rpt",
            $"SELECT c.*, cr.* FROM CREANCE_PC AS c JOIN CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC WHERE c.CRNPC_ID_CRNPC IN ({ids}) ORDER BY c.CRNPC_NUM_ORDRE"));

        // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree : ce site ecrivait deja son arrivee par un appel explicite apres la mise a jour du nom
        // (EnregistrerDemandeAsync « V ») ; CreerDemandeAvecArriveeAsync pose la meme arrivee et la meme ligne fermee « V » a la creation,
        // sans changer le resultat. Le site 156 (Demande.CreateDemandeSeule, IntegrationCreances.cs:131) reste sans arrivee, comme RIG v2.
        var (demande, nom, refus) = await DemandeDuLotAsync(geste, "Admissions", admissions.Count, idPc, numPc, ct);
        if (demande is null) return (null, refus);

        var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
        foreach (var p in ordonnes)
        {
            var d = p.Destinataire;
            var colonnes = new Dictionary<string, object?>
            {
                ["DMNED_TYPE_DESTINATAIRE"] = "ENTITE", ["DMNED_CODE_ENTITE_DESTINATAIRE"] = d.Code, ["DMNED_VALEUR_ID_DESTINATAIRE"] = d.Valeur,
                ["DMNED_DESIGNATION_DESTINATAIRE"] = d.Designation, ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = d.Adresse,
                ["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = d.Mail, ["DMNED_REFERENCE_DESTINATAIRE"] = d.Reference, ["DMNED_NOM_COFFRE_FORT"] = d.Coffre,
                ["DMNED_ENVOI_AU_COFFRE"] = false, ["DMNED_ENVOI_PAR_MAIL"] = false, ["DMNED_IMPRESSION"] = true, ["DMNED_LIBELLE_SOURCE"] = p.LibelleSource,
                ["DMNED_CODE_MAQUETTE"] = Path.GetFileNameWithoutExtension(p.NomRpt) + (string.IsNullOrEmpty(greffe) ? "" : "_" + greffe),
                ["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string>
                {
                    ["TitreEtat"] = p.Titre.Length > 255 ? p.Titre[..255] : p.Titre, ["Destinataire"] = d.Designation,
                    ["AdrDesti"] = (d.Adresse ?? "").Replace("|", "\r\n", StringComparison.Ordinal), ["NOMRPT"] = p.NomRpt, ["REQUETE"] = p.Requete,
                }),
            };
            string? lot = null;
            if (d.Code is { } code && FonctionsMandataires.Contains(code))
            {
                if (d.Coffre is { Length: > 0 })
                {
                    colonnes["DMNED_ENVOI_AU_COFFRE"] = true;
                    colonnes["DMNED_CODE_CFECP"] = CfecAvis;
                    colonnes["DMNED_IMPRESSION"] = false;
                }
                else if (mandataireAmitel && fileAmitel.Trim().Length > 0) lot = fileAmitel;
            }
            else if (admissionAmitel && fileAmitel.Trim().Length > 0 && d.Code is { Length: > 0 }) lot = fileAmitel;
            await EditionsV2.DemandeEditionAsync(geste, demande.Id, new EditionsV2.ParametreEdition("", p.Libelle, "EMISSION_SIMPLE", null, null),
                p.Libelle, null, null, lot, null, ct, colonnes);
        }
        return (new AvisPoses(demande, nom, ordonnes.Count, numPc), null);
    }

    /// <summary>Le destinataire de l'avis au creancier (Destinataire_CreancierOuMandataire, CreanceToEdit.cs:345-391) : le MANDATAIRE du creancier
    /// (CREAN_MDJ, sa valeur = le MANDATAIRE), sinon le creancier (CREAN, valeur -1 : RIG_DEV, demande 6985490) ; son nom complet
    /// (l'abrege d'edition de la civilite sauf PM et ND, Outils.FormerNomComplet) et son adresse.</summary>
    private static async Task<DestinataireAvis> CreancierAsync(GesteEnCours geste, int idCreancier, CancellationToken ct)
    {
        var civilites = (await EditionsV2.ColonnesAsync(geste, "ref.Civilite", ct)).Contains("LibelleAbrege");
        string Abrege(string colonne) => civilites
            ? $"(SELECT TOP (1) cv.LibelleAbrege FROM ref.Civilite AS cv WHERE cv.Code = {colonne})" : "CAST(NULL AS varchar(10))";
        var mandataire = (await EditionsV2.ColonnesAsync(geste, "v2.MANDATAIRE", ct)).Contains("MNDTR_NOM");
        string civ = "", abr = "", nom = "";
        int? idMandataire = null, idAdresse = null;
        await using (var r = await geste.LireAsync($"""
            SELECT cr.CREPC_CIVILITE, {Abrege("cr.CREPC_CIVILITE")} AS Abr, cr.CREPC_NOM, cr.CREPC_ID_ADRBS, cr.CREPC_ID_MNDTR
            FROM v2.CREANCIER_PC AS cr WHERE cr.CREPC_ID_CREPC = @id
            """, ct, new SqlParameter("@id", idCreancier)))
            if (await r.ReadAsync(ct))
            {
                (civ, abr, nom) = (FormeLigne.Texte(r, "CREPC_CIVILITE").Trim(), FormeLigne.Texte(r, "Abr").Trim(), FormeLigne.Texte(r, "CREPC_NOM").Trim());
                idAdresse = r["CREPC_ID_ADRBS"] is int a ? a : null;
                idMandataire = r["CREPC_ID_MNDTR"] is int m ? m : null;
            }
        var code = "CREAN";
        var valeur = "-1";
        if (idMandataire is { } idM && mandataire)
        {
            await using var r = await geste.LireAsync($"""
                SELECT m.MNDTR_CIVILITE, {Abrege("m.MNDTR_CIVILITE")} AS Abr, m.MNDTR_NOM, m.MNDTR_ID_ADRBS FROM v2.MANDATAIRE AS m WHERE m.MNDTR_ID_MNDTR = @id
                """, ct, new SqlParameter("@id", idM));
            if (await r.ReadAsync(ct))
            {
                (civ, abr, nom) = (FormeLigne.Texte(r, "MNDTR_CIVILITE").Trim(), FormeLigne.Texte(r, "Abr").Trim(), FormeLigne.Texte(r, "MNDTR_NOM").Trim());
                idAdresse = r["MNDTR_ID_ADRBS"] is int a ? a : null;
                (code, valeur) = ("CREAN_MDJ", idM.ToString(CultureInfo.InvariantCulture));
            }
        }
        var designation = (civ is "PM" or "ND" or "" ? nom : $"{abr} {nom}").Trim();
        var bloc = idAdresse is { } adr && await EditionsEvenement.BlocAdresseAsync(geste, adr, ct) is { Length: > 0 } b ? b : null;
        return new DestinataireAvis(code, valeur, designation, bloc, null, null, null);
    }
}
