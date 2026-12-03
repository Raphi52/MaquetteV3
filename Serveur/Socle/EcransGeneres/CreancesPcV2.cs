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
/// CE QUI CREE UNE INSTANCE N'EST PAS REPRIS (nomme, refuse) : une contestation, un defaut de reponse, une admission a l'etat 6
/// (ordonnance sans debat) ou sur une PC ouverte avant le 15/02/2009 (InstanceACreer, CreanceTransitoire.cs:961-965 ;
/// EditionAvisPC :947-951) creent, dans la V2, une instance numerotee, ses parties, l'appel, la decision, les evenements et le
/// depot (IntegrationCreances.cs:186-500). La V3 refuse ces cas, sans rien ecrire. Mesure sur RIG_DEV le 03/12/2026 : 49 739 instances
/// creees depuis une creance (INSTN_ID_CRTRA), la derniere le 19/03/2026 (497611 : KCC7, rôle 2026JC01285, deux parties, un appel au cabinet
/// 29026 a 12:00 classement CCBER, evenements 2CONCECDEB et 2CONCEC) ; la saisie de la contestation (cabinet de juge, heure, type de
/// classement, lieu : OPE_CREANCES_CONTESTATION.cs:424-470), sa facture et ses convocations en font une operation a part : decision du chef
/// du plan-0b5d53ce (msg-d08e92a9, 03/12/2026), un lot a part apres le lot 8 et le lot 20 (editions d'instance).
/// AVEC LA DEMANDE (plan-0b5d53ce, lot 8, 03/12/2026) : sa categorie et sa ligne du rapport general, ouverte (CategorieEtLigneAsync,
/// CreateDemandeSeule et CreateLigneRappGene, IntegrationCreances.cs:131-138) ; « Intégrer des créances » la valide ensuite
/// (_CloturerDemandes, EcrivainIntegrationCreances), « Ajouter une créance » la laisse qualifiee.
/// LE MANDATAIRE ET L'ADRESSE EN LIGNES : une transitoire qui n'a que les lignes de son mandataire ou de l'adresse du creancier recoit leurs
/// fiches a l'integration (IntegrationCreances.cs:146-150 ; ImportFichierCreances.MandataireAsync et AdresseAsync, les memes qu'a l'import) ;
/// la reference du mandataire passe au creancier (CREPC_REFERENCES_MAND, :182).
/// LA SAUVEGARDE DE LA PC recalcule son etat, son type et son acte de saisine (EcrivainProceduresCollectives.RecalculerAsync).
/// LE COURRIEL DES ERREURS (Outils.SendMailJudHL) : nomme dans le message de l'ecran, sans envoi (EcrivainIntegrationCreances.cs:109-114,
/// ImportFichierCreances.cs:115-122), comme tout service externe du plan.
/// NON REPRIS (nomme) : les AVIS D'ADMISSION (EditionCreances.GenererDemandesEdition, PROC_INTEGCREANCE\Edition des Créances, 2 065 lignes :
/// maquettes Crystal ETCREA_Avis par destinataire -- creancier ou mandataire, representant des creanciers, administrateur --, table de
/// donnees du report, code CFEC AVIS_ADM_CREANCE ; OPE_CREANCES_ADMISSION.cs:447-487). Mesure sur RIG_DEV le 03/12/2026 : 11 841 avis
/// depuis 2025 pour 8 084 admissions. L'integration les nomme dans son message ; un lot d'editions les reprendra.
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

    /// <summary>Le refus de la V3 pour ce qui cree une instance (en tete).</summary>
    internal static string InstanceNonReprise(string cas)
        => $"{cas} : RIG v2 crée alors une instance (numéro de rôle, parties, décision, événements), que la V3 ne crée pas encore. Rien n'est enregistré.";

    internal sealed record Transitoire(int Id, string? NumPc, string Nom, string? Civilite, string? Siren, string? References, int? IdMandataire,
        int? IdAdresse, bool Contestee, bool DefautReponse, string? Etat, string? NomDebiteur, IReadOnlyDictionary<string, decimal?> Admis,
        IReadOnlyDictionary<string, decimal?> Declares, string? NatureAdmise, string? Observations)
    {
        /// <summary>Les lignes du mandataire et de l'adresse du creancier, quand la transitoire n'a pas encore leurs fiches
        /// (CRTRA_NOM_MAND..., CRTRA_LIGNE_ADRESSE_CR...), et la reference du mandataire (CRTRA_REF_MAND).</summary>
        public LignesTransitoire Lignes { get; init; } = new();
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
        await using var r = await geste.LireAsync($"""
            SELECT CRTRA_ID_CRTRA, CRTRA_NUM_PC, CRTRA_NOM_CR, CRTRA_CIVILITE_CR, CRTRA_SIREN, CRTRA_REFERENCES_CR, CRTRA_ID_MNDTR, CRTRA_ID_ADRBS_CR,
                   CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_ETAT_CREANCE, CRTRA_NOM_DEBITEUR, CRTRA_NATURE_CREANCE_ADM,
                   CRTRA_OBSERVATIONS, {colonnes}, {lignes}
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
        };
    }

    private static readonly string[] LignesColonnes =
    [
        "CRTRA_CIVILITE_MAND", "CRTRA_NOM_MAND", "CRTRA_LIGNE_ADRESSE_MAND", "CRTRA_SUITE_ADRESSE_MAND", "CRTRA_CP_MAND", "CRTRA_VILLE_MAND",
        "CRTRA_PAYS_MAND", "CRTRA_LIGNE_ADRESSE_CR", "CRTRA_SUITE_ADRESSE_CR", "CRTRA_CP_CR", "CRTRA_VILLE_CR", "CRTRA_PAYS_CR", "CRTRA_REF_MAND",
    ];

    private sealed record Pc(int Id, string Numero, DateTime? DateSauvOuv, string? NomAffaireFichier, string? EtatInfo);

    /// <summary>
    /// Integre <paramref name="t"/> en admission (en tete). Rend la creance PC creee, ou l'erreur de la V2 (CRTRA_NATURE_ERREUR) ou le
    /// cas non repris, a refuser par l'ecrivain (le socle annule alors tout ce que le geste a ecrit).
    /// </summary>
    internal static async Task<(CreanceIntegree? Creance, string? Erreur, string? NatureErreurV2)> IntegrerAdmissionAsync(GesteEnCours geste, Transitoire t,
        CancellationToken ct)
    {
        if (t.Contestee) return (null, InstanceNonReprise("Une contestation de créance"), null);
        if (t.DefautReponse) return (null, InstanceNonReprise("Un défaut de réponse"), null);
        if (t.Etat?.Trim() == "6") return (null, InstanceNonReprise("Une admission à l'état 6 (ordonnance sans débat)"), null);

        Pc? pc = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) PRCLL_ID_PRCLL, PRCLL_NUM_PC, ISNULL(PRCLL_DATE_SAUVEGARDE, PRCLL_DATE_OUVERTURE) AS DateSauvOuv,
                   PRCLL_NOM_AFFAIRE_FICHIER, PRCLL_ETAT_INFO
            FROM v2.PROCEDURE_COLLECTIVE WITH (UPDLOCK, HOLDLOCK) WHERE PRCLL_NUM_PC = @num ORDER BY PRCLL_ID_PRCLL
            """, ct, new SqlParameter("@num", (object?)t.NumPc ?? DBNull.Value)))
            if (await r.ReadAsync(ct))
                pc = new Pc(r.GetInt32(0), FormeLigne.Texte(r, "PRCLL_NUM_PC"), FormeLigne.DateDe(r, "DateSauvOuv"),
                    r["PRCLL_NOM_AFFAIRE_FICHIER"] as string, r["PRCLL_ETAT_INFO"] as string);
        if (pc is null) return (null, EchecIntegration("PC absente en base"), "PC absente en base");
        // EditionAvisPC (CreanceTransitoire.cs:947-951) : une PC ouverte (ou sauvegardee) avant le 15/02/2009 n'a pas d'avis.
        // ForcerEditionAvis ne vaut que pour Villefranche (6903) et Aurillac (1501), ParametrageCreance.cs:437-441.
        if (pc.DateSauvOuv is not { } ouverture || ouverture < DebutAvis)
            return (null, InstanceNonReprise($"Une admission sur la PC {pc.Numero}, ouverte avant le 15/02/2009 (sans avis d'admission)"), null);

        var (demande, refus) = await CreerDemandeAsync(geste, "INTCREA", "Q", ct);
        if (demande is null) return (null, refus, null);
        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @libelle WHERE AFFRE_ID_AFFRE = @id", ct,
            new SqlParameter("@libelle", "Intégration auto de créances"), new SqlParameter("@id", demande.IdAffaire));
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_LES_NUMEROS = @num, DMND_NUM_INDICATIF = @num WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", "Admission créance " + t.Nom), new SqlParameter("@num", pc.Numero), new SqlParameter("@id", demande.Id));
        await CategorieEtLigneAsync(geste, demande.Id, ct);

        // « Nouveau mandataire non sauvegardé » (IntegrationCreances.cs:146-150, ChargerMandataire CreanceTransitoire.cs:303-330) et l'adresse du
        // creancier saisie en lignes (ChargerAdresseCreancier, :442-525 ; CreateAndInsertAdresseBase pour une admission, :477-493) : la transitoire
        // qui n'a que leurs lignes recoit leurs fiches, comme sa sauvegarde dans RIG v2 (Sauve, :550-566).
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

        await geste.EcrireAsync("""
            UPDATE v2.PROCEDURE_COLLECTIVE SET
                PRCLL_COMPTEUR_MAJ = ISNULL(PRCLL_COMPTEUR_MAJ, 0) + 1, PRCLL_DATE_MAJ = @maintenant,
                PRCLL_ETAT_INFO = CASE WHEN PRCLL_ETAT_INFO IN ('1', '2') THEN PRCLL_ETAT_INFO
                                       WHEN PRCLL_ETAT_INFO IN ('3', '4', '5', '6') THEN '2' ELSE '1' END,
                PRCLL_NOM_AFFAIRE_FICHIER = CASE WHEN @debiteur IS NOT NULL AND @debiteur <> PRCLL_NOM_AFFAIRE
                                                 AND ISNULL(PRCLL_NOM_AFFAIRE_FICHIER, '') <> @debiteur THEN LEFT(@debiteur, 250)
                                                 ELSE PRCLL_NOM_AFFAIRE_FICHIER END
            WHERE PRCLL_ID_PRCLL = @id
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@debiteur", (object?)t.NomDebiteur ?? DBNull.Value),
            new SqlParameter("@id", pc.Id));
        // ProcedureCollective.Sauve (:2959-2965) recalcule aussi l'etat et le type de la PC et son acte de saisine : le meme calcul que la fiche
        // « Procédure collective » (EcrivainProceduresCollectives.RecalculerAsync). Le nombre d'etablissements n'est recompte que si la
        // sauvegarde a charge leur liste (:2971), ce que l'integration ne fait pas.
        if (await LecteurProceduresCollectives.LireProcedureAsync(geste.Base, geste.Transaction, $"P-{pc.Id.ToString(CultureInfo.InvariantCulture)}", ct)
                is { } lue)
            await EcrivainProceduresCollectives.RecalculerAsync(geste, lue, ct);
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

    /// <summary>
    /// Ce que Demande.CreateDemandeSeule et CreateLigneRappGene ecrivent avec la demande d'une creance (Demande.cs:657-683 et :625-631 ;
    /// IntegrationCreances.cs:131-138) : sa CATEGORIE (Metier.CategorieId(« INTCREA ») -- dans la base V3 le type de demande rec.TypeDemande de
    /// reference INTCREA ; aucun, rien, comme RIG_DEV ou aucune CATEGORIE n'a cette reference) et sa LIGNE DU RAPPORT GENERAL (LigneRappGene.cs:53-74 :
    /// la demande, l'agent, la date du jour, ligne 1, l'heure de debut, le poste), qui reste OUVERTE. Ni arrivee (DMND_ID_ARRV vide) ni verrou
    /// d'affaire : mesure sur RIG_DEV le 03/12/2026 (demandes 7024785, 7024786 : sans arrivee, affaire sans agent, ligne sans heure de fin).
    /// C'est ce qui separe cette demande de CreationV2.EnregistrerDemandeAsync (lot 5, socle des demandes de la V3), qui pose l'arrivee
    /// et verrouille l'affaire ; les colonnes ecrites sont les siennes (EcritureDemandes.cs:77). Une table absente (banc) n'est pas ecrite.
    /// </summary>
    private static async Task CategorieEtLigneAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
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
}
