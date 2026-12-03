using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Relances comptes annuels » (PROC_DCA_RELANCE) : les dossiers relances pour n'avoir pas depose leurs comptes
/// annuels. Mode d'emploi des lecteurs : LecteurEcran.cs ; le geste de relance : EcrivainRelancesComptesAnnuels.cs.
///
/// SOURCE (ancien RIG). La relance qui TOURNE aujourd'hui est le moteur generique des surveillances : PROC_RSURV
/// (D:\RigApplication\Source\RIG\DLL\Processus\SURVEILLANCES\PROC_RSURV\PROC_RSURV.cs), regle par nature de diligence dans
/// NATURE_DILIGENCE_PARAM (nature SDCA, processus RSURV). La classe que la fiche proc_dca_relance.md nomme, PROC_RDCA
/// (SURVEILLANCES\PROC_SDCA\PROC_DCA_RELANCE\PROC_RDCA.cs), ne compile plus dans l'ancien RIG (PROC_SDCA.csproj,
/// Source\CompilationFull\PowerShell\buildErrors.txt:116 ; sa classe mere PROC_SURVEILLANCE_REL est absente des sources) :
/// elle ne sert ici qu'a nommer les courriers. Relancer un dossier y cree UNE diligence de nature « SDCA » (etat diligence
/// « 1 », etat relance « 2 »), rattachee a une action du dossier et aux exercices relances (EXERCICE.EXRCC_ID_DLGRC), puis
/// une relance RELANCE_RCS par courrier. Une ligne de l'ecran = une diligence SDCA (le dossier relance), son dossier par
/// l'action (DLGRC_ID_ACTRC -> rec.ActionRegistre -> rec.DossierRcs, Serveur/Recopie/FichesV3.cs) ; Id = DLGRC_ID_DLGRC.
///
/// FILTRES. Nature SDCA. Une diligence passee a l'injonction (une relance « IDCA » portant une instance : le test de
/// l'ancien RIG, PROC_DCA.cs:2092 HasOneInjonction) n'est plus une relance : elle est a l'ecran « Injonctions comptes
/// annuels ».
///
/// LA RELANCE 1 (lot 8, plan « RIG v3 100 % fonctionnel », 26/11/2026) : les exercices JAMAIS relances n'ont pas de diligence ;
/// une ligne « A relancer » = un DOSSIER dont des exercices sont dans la recherche de la relance 1 (Id « dossier:<id> »), et
/// la relance 1 leur CREE leur diligence (EcrivainRelancesComptesAnnuels). La recherche : la requete de reglage
/// NATURE_DILIGENCE_PARAM SDCA / RSURV / 1 (SqlSelect de RIG_DEV, lu le 26/11/2026), enveloppee par le moteur
/// (NatureDiligence._GetResultatRechercheRig, NatureDiligence.parametre.cs:615-934) avec les criteres par defaut de la nature
/// (CriteresRechercheSurveillance.GetCriteresRechercheSurveillanceByNatDil, CriteresRechercheSurveillance.cs:513-628 ; reglages
/// SDCA / RSURV de RIG_DEV). La V3 n'execute pas le texte SQL d'un reglage : la requete est traduite ici (ExerciceRelance1Sql) :
///   - le SqlSelect : forme juridique du dossier imposant le depot (FORME_JURIDIQUE_UTI.R_FORMEJURID_DCA_OBLIGATOIRE 1 ou 2 ;
///     3 seulement sans dirigeant ASNC ou ASSO non supprime personne physique, ou personne morale d'une forme juridique
///     renseignee autre que 1) ; aucune demande DCA ou DCADEMAT qualifiee, en attente, interrompue ou en reclamation (Q, W, I,
///     N) ; exercice non depose, sans refus d'approbation, sans reclamation, limite de depot passee ; dossier non radie ;
///   - l'enveloppe : types de dossier B1, D1 (TypeDossier « B,D ») ; AfficherOpeEntreprise « 1 » : pas EIRL, pas de cessation
///     ni de dissolution (CessActivitePrec, EnDissolutionPrec « NONE », CriteresRechercheSurveillance.cs:572-575), pas
///     provisoirement sans activite (ProvSansActivite 0), societe non expiree (SocieteExpiree 0) (parametre.cs:655-678) ;
///     l'exercice n'a pas de diligence SDCA en cours deja relancee (testExistenceDiligenceRcsActive, parametre.cs:798-806) ;
///     pas de procedure collective, ou seulement des solutions et clotures « surveillance DCA » (parametre.cs:819-834, extension
///     « DCA ») ; etat DCA « 0% » (relance 1, parametre.cs:880) ; ni le dossier ni l'exercice exclus de la nature
///     (DILIGENCE_RCS_EXCLUE, parametre.cs:917-931). JusquaCeJourOuPeriode « 0 » (RIG_DEV) met la recherche en mode « du ... au
///     ... » (CriteresRechercheSurveillance.cs:556-560) sans date saisie : aucune borne de date de cloture (parametre.cs:874-877).
///   Ordre de la V2 : dossier croissant (parametre.cs:938).
/// LA RECHERCHE (IRechercheEcran, lot 5 du plan-0b5d53ce, 03/12/2026) : le champ de recherche de l'ecran porte les criteres de
/// numero de RIG v2 (NatureDiligence.parametre.cs:643-652 : un numero de gestion, une liste de numeros de gestion LstNumGestion, une
/// liste de SIREN LstNumSiren) -- un ou plusieurs numeros, separes par une virgule, un point-virgule ou un blanc, cherches a egalite
/// dans le numero de gestion ou le SIREN du dossier -- et, comme les autres listes de la V3, la denomination (texte contenu). Les
/// lignes cherchees sont celles de la liste (memes regles), dans toute la base et non dans les lignes deja lues. Les autres criteres
/// de l'ecran de RIG v2 (bornes de dates de cloture ou d'immatriculation, cases d'entreprise ajoutees) n'ont pas de champ : une file de
/// la V3 n'a que son champ de recherche (FormeFile.tsx, SANS_CRITERE) ; la liste rend la recherche aux criteres par defaut de la
/// nature, ceux que RIG v2 pre-remplit (GetCriteresRechercheSurveillanceByNatDil). La relance 1 d'un dossier relance tous ses
/// exercices trouves (l'arbre des resultats de RIG v2 les coche tous d'office) ; le plafond de l'ecran remplace NbDossiersMax (1000).
///
/// A RELANCER (la relance suivante est due) : la requete de la relance 2 et de la relance 3 de RIG_DEV
/// (NATURE_DILIGENCE_PARAM SDCA / RSURV / 2 et 3, SqlSelect, lu le 26/11/2026) et la jointure du moteur
/// (NatureDiligence.parametre.cs:768-797, :879-884) : diligence en cours (DLGRC_ETAT_DILIGENCE 1), relance N faite
/// (DLGRC_ETAT_RELANCE 2 pour N = 1, 4 pour N = 2), relance N dont la date limite est passee (RLCRC_DATE_LIMITE <
/// aujourd'hui) ; un exercice de la diligence dans la recherche de la relance 1 SANS ce qui ne vaut que pour elle
/// (ExerciceRechercheSql : non depose, sans refus d'approbation ni reclamation, limite de depot passee, forme juridique imposant le
/// depot et filtre des dirigeants ASNC / ASSO -- les SqlSelect 2 et 3 de RIG_DEV portent les memes jointures INSCRIT_PM /
/// FORME_JURIDIQUE_UTI / DIRIGEANT que le 1, relus le 03/12/2026 --, aucune demande DCA ou DCADEMAT en Q, W, I, N, dossier non radie,
/// et l'enveloppe du moteur, commune a toutes les relances : types B et D, entreprise, procedures collectives, exclusions) dont
/// l'etat DCA commence par l'etat relance (EXRCC_ETAT_DCA « 2% », « 4% »). La relance due est N + 1 (2 ou 3 : RIG_DEV n'a pas de
/// requete de relance 4 en SDCA). La fenetre des NbDernierExercARelancer exercices ne vaut qu'en mode « jusqu'a ce jour »
/// (parametre.cs:862-863) : RIG_DEV est en « du ... au ... » (JusquaCeJourOuPeriode 0), comme la relance 1.
///
/// GROUPE (la reponse au courrier, la premiere qui s'applique) :
///   diligence close regularisee (DLGRC_ETAT_DILIGENCE « 9 ») -> « Depot tardif » : les comptes ont ete deposes apres
///                       la relance (DiligenceRcs.cs:506-508, CloreDiligence : date de regularisation, etat 9) ;
///   un exercice relance porte une demande de reclamation (EXRCC_ID_DMND_RECLA) -> « Reclamation » ;
///   une demande DCA ou DCADEMAT refusee (etat O) creee depuis la premiere relance -> « Refus » ;
///   sinon -> « Sans reponse ».
///
/// REGLE D'ETAT (DLGRC_ETAT_DILIGENCE : 1 en cours, 8 clos non regularise, 9 clos regularise ; DLGRC_ETAT_RELANCE :
/// valeurs de ETAT_RELANCE, 1/3/5 « A faire ... », 2/4/6/8 « ... faite » -- RIG_DEV, lu le 25/11/2026) :
///   dossier de la relance 1 (ci-dessus)                 -> AFaire  « A relancer », groupe « Sans reponse » ;
///   relance suivante due (ci-dessus)                    -> AFaire  « A relancer » ;
///   aucune relance envoyee, ou en cours avec reclamation -> EnCours « En cours » ;
///   relance envoyee (en cours ou close)                 -> Validee « Relance ».
/// Les etats relance 1, 3 et 5 (« A faire ... ») ne sont pas « a relancer » : aucune requete de relance de RIG v2 ne les
/// selectionne (elles lisent 2 et 4) ; leur libelle reste dans les precisions. Une relance est « envoyee » si la diligence
/// en a une (RELANCE_RCS) OU si son etat relance le dit (2, 4, 6, 8) -- la copie de dev ne garde que 200 lignes de
/// RELANCE_RCS, l'etat de la diligence fait foi. Faites (forme File : l'ecran ne les lit pas) : dossier et exercices (0, 1),
/// facturation (2) si une relance est facturee (RLCRC_FACTURE), courrier (3) si envoyee, reponse (4) hors « Sans reponse ».
/// Ordre : a relancer (relances dues, puis dossiers de la relance 1 par dossier croissant), en cours, relances en cours, puis
/// closes ; la relance la plus recente en tete.
/// </summary>
internal sealed class LecteurRelancesComptesAnnuels : IRechercheEcran
{
    public string Procedure => "PROC_DCA_RELANCE";

    /// <summary>Les groupes du descripteur, au mot pres.</summary>
    internal const string SansReponse = "Sans réponse", Reclamation = "Réclamation", Refus = "Refus", DepotTardif = "Dépôt tardif";

    /// <summary>Le prefixe de l'Id d'un dossier de la relance 1 (l'Id d'une diligence est son numero seul).</summary>
    internal const string PrefixeDossier = "dossier:";

    /// <summary>
    /// L'exercice xd du dossier s (rec.DossierRcs) est dans la recherche SDCA du moteur, HORS ce qui depend du numero de relance : la
    /// requete SDCA / RSURV / 1 de RIG_DEV et l'enveloppe du moteur, traduites (en tete du fichier). La relance 1 (ci-dessous) et
    /// l'injonction (LecteurInjonctionsComptesAnnuels.ExerciceAEnjoindreSql) la lisent toutes deux : l'injonction ISURV de SDCA n'a
    /// pas de requete a elle et prend celle de la relance 1 (NatureDiligence.parametre.cs:620-626). Parametre : @aujourdhui.
    /// </summary>
    internal const string ExerciceRechercheSql = """
        xd.EXRCC_ID_DSRCS = s.Id AND xd.EXRCC_DEPOSE = 0 AND ISNULL(xd.EXRCC_NON_APPROBATION_COMPTES, 0) = 0
        AND xd.EXRCC_ID_DMND_RECLA IS NULL AND xd.EXRCC_LIMITE_DEPOT < @aujourdhui
        AND s.DateRadiation IS NULL AND s.TypeRcs IN ('B1', 'D1') AND (s.Eirl = 0 OR @critEirl = 1)
        AND (s.DateCessation IS NULL OR @critCessation = 2
             OR (@critCessation = 1 AND s.DateCessation > xd.EXRCC_DATE_CLOTURE
                 AND NOT EXISTS (SELECT 1 FROM v2.DILIGENCE_RCS AS dc JOIN rec.ActionRegistre AS ac ON ac.Id = dc.DLGRC_ID_ACTRC
                                 WHERE ac.IdDossier = s.Id AND dc.DLGRC_NATURE_DILIGENCE = 'SCES421' AND dc.DLGRC_ETAT_DILIGENCE = '1'
                                   AND TRY_CAST(dc.DLGRC_ETAT_RELANCE AS int) > 0)
                 AND NOT EXISTS (SELECT 1 FROM v2.MENTION_OBSERVATION AS mc WHERE mc.MNTOB_ID_DSRCS = s.Id AND mc.MNTOB_CODE_MENTION = 'CES40')))
        AND (s.ProvisoirementSans = 0 OR @critProvisoirement = 1)
        AND (@clotureDu IS NULL OR xd.EXRCC_DATE_CLOTURE >= @clotureDu) AND (@clotureAu IS NULL OR xd.EXRCC_DATE_CLOTURE <= @clotureAu)
        AND (@annees IS NULL OR (xd.EXRCC_LIMITE_DEPOT > DATEADD(YEAR, -@annees, @aujourdhui)
                                 AND (@avantDepose = 1 OR NOT EXISTS (SELECT 1 FROM v2.EXERCICE AS e2 WHERE e2.EXRCC_ID_DSRCS = xd.EXRCC_ID_DSRCS
                                                                       AND e2.EXRCC_DATE_CLOTURE > xd.EXRCC_DATE_CLOTURE AND e2.EXRCC_DEPOSE = 1))))
        AND (@immatDu IS NULL OR s.DateImmatriculation >= @immatDu) AND (@immatAu IS NULL OR s.DateImmatriculation <= @immatAu)
        AND EXISTS (SELECT 1 FROM v2.INSCRIT_PM AS pm
                    JOIN v2.FORME_JURIDIQUE_UTI AS f1 ON f1.R_FORMEJURID_VALEUR = pm.INSPM_FORME_JURIDIQUE_UTI
                    WHERE pm.INSPM_ID_DSRCS = s.Id
                      AND (pm.INSPM_DATE_DISSOLUTION IS NULL OR @critDissolution = 2
                           OR (@critDissolution = 1 AND pm.INSPM_DATE_DISSOLUTION > xd.EXRCC_DATE_CLOTURE))
                      AND (pm.INSPM_EXPIRATION_PM > @aujourdhui OR pm.INSPM_EXPIRATION_PM IS NULL OR @critExpirees = 1)
                      AND (f1.R_FORMEJURID_DCA_OBLIGATOIRE IN ('1', '2')
                           OR (f1.R_FORMEJURID_DCA_OBLIGATOIRE = '3'
                               AND NOT EXISTS (SELECT 1 FROM v2.DIRIGEANT AS dg
                                               LEFT JOIN v2.DIRIGEANT_PP AS dpp ON dpp.DRGPP_ID_DRGNT = dg.DRGNT_ID_DRGNT
                                               LEFT JOIN v2.DIRIGEANT_PM AS dpm ON dpm.DRGPM_ID_DRGNT = dg.DRGNT_ID_DRGNT
                                               LEFT JOIN v2.FORME_JURIDIQUE_UTI AS fd ON fd.R_FORMEJURID_VALEUR = dpm.DRGPM_FORME_JURIDIQUE_UTI
                                               WHERE dg.DRGNT_ID_DSRCS = s.Id AND dg.DRGNT_SUPPRIME = 0
                                                 AND dg.DRGNT_FONCTION_DIRIGEANT IN ('ASNC', 'ASSO')
                                                 AND (dpp.DRGPP_ID_DRGPP IS NOT NULL
                                                      OR (dpm.DRGPM_FORME_JURIDIQUE_UTI IS NOT NULL AND fd.R_FORMEJURID_DCA_OBLIGATOIRE <> '1'))))))
        AND NOT EXISTS (SELECT 1 FROM v2.DEMANDE AS dq WHERE dq.DMND_ID_DSRCS = s.Id
                        AND dq.DMND_CODE_PROSS IN ('DCA', 'DCADEMAT') AND dq.DMND_ETAT_DEMANDE IN ('Q', 'W', 'I', 'N'))
        AND ((NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS pc WHERE pc.PRCLL_ID_DSRCS = s.Id)
              AND ISNULL(LTRIM(RTRIM(s.ProcedureCollective)), '') = ''
              AND NOT EXISTS (SELECT 1 FROM v2.MENTION_OBSERVATION AS mo
                              JOIN v2.CODE_MENTION AS cm ON cm.R_CODEMENTIO_VALEUR = mo.MNTOB_CODE_MENTION
                              WHERE mo.MNTOB_ID_DSRCS = s.Id AND cm.R_CODEMENTIO_TYPE_MENTION = 'P'))
             OR (EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS pc WHERE pc.PRCLL_ID_DSRCS = s.Id)
                 AND NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS pc
                                 JOIN v2.CODE_SOLUTION AS cs ON cs.R_CODESOLUTI_VALEUR = pc.PRCLL_CODE_SOLUTION
                                      AND cs.R_CODESOLUTI_SURVEILLANCE_DCA = 0
                                 WHERE pc.PRCLL_ID_DSRCS = s.Id)
                 AND NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS pc
                                 JOIN v2.CODE_CLOTURE AS cc ON cc.R_CODECLOTUR_VALEUR = pc.PRCLL_CODE_CLOTURE
                                      AND cc.R_CODECLOTUR_SURVEILLANCE_DCA = 0
                                 WHERE pc.PRCLL_ID_DSRCS = s.Id)))
        AND NOT EXISTS (SELECT 1 FROM v2.DILIGENCE_RCS_EXCLUE AS dx WHERE dx.DLGEX_ID_DSRCS = s.Id AND dx.DLGEX_NATURE_DILIGENCE = 'SDCA'
                        AND (dx.DLGEX_ID_EXRCC IS NULL OR dx.DLGEX_ID_EXRCC = xd.EXRCC_ID_EXRCC))
        """;

    /// <summary>
    /// L'exercice xd du dossier s est dans la recherche de la relance 1 : la recherche SDCA (ci-dessus), l'etat DCA « 0% »
    /// (parametre.cs:880) et aucune diligence SDCA en cours deja relancee (testExistenceDiligenceRcsActive, parametre.cs:798-806).
    /// Parametre : @aujourdhui. L'ecrivain la relit dans la transaction.
    /// </summary>
    internal const string ExerciceRelance1Sql = $"""
        {ExerciceRechercheSql}
        AND xd.EXRCC_ETAT_DCA LIKE '0%'
        AND NOT EXISTS (SELECT 1 FROM v2.DILIGENCE_RCS AS da WHERE da.DLGRC_ID_DLGRC = xd.EXRCC_ID_DLGRC
                        AND da.DLGRC_NATURE_DILIGENCE = 'SDCA' AND da.DLGRC_ETAT_DILIGENCE = '1' AND TRY_CAST(da.DLGRC_ETAT_RELANCE AS int) > 0)
        """;

    /// <summary>Un exercice xd, du dossier s, de la diligence g a relancer : les requetes SDCA / RSURV / 2 et 3 de RIG_DEV (non depose,
    /// sans refus d'approbation ni reclamation, limite de depot passee ; forme juridique imposant le depot et filtre des dirigeants ASNC /
    /// ASSO, au mot pres celui de la relance 1 ; aucune demande DCA en Q, W, I, N) dans l'enveloppe du moteur, la meme pour toute relance
    /// (types de dossier B et D, entreprise, procedures collectives, exclusions : NatureDiligence.parametre.cs:615-934) -- c'est
    /// <see cref="ExerciceRechercheSql"/> -- et l'etat DCA de la relance faite (parametre.cs:880-884). Parametre : @aujourdhui.</summary>
    internal const string ExerciceARelancerSql = $"""
        {ExerciceRechercheSql}
        AND xd.EXRCC_ETAT_DCA LIKE g.DLGRC_ETAT_RELANCE + '%'
        """;

    /// <summary>
    /// La relance DUE d'une diligence g de dossier s (2 ou 3), NULL sinon : la regle « A relancer » en tete du fichier
    /// (requetes SDCA / RSURV / 2 et 3 de RIG_DEV). Parametre : @aujourdhui. L'ecrivain la relit dans la transaction du geste.
    /// </summary>
    internal const string RelanceDueSql = $"""
        CASE WHEN g.DLGRC_ETAT_DILIGENCE = '1' AND g.DLGRC_ETAT_RELANCE IN ('2', '4')
                  AND EXISTS (SELECT 1 FROM v2.RELANCE_RCS AS p WHERE p.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
                              AND p.RLCRC_NUM_ORDRE = CAST(g.DLGRC_ETAT_RELANCE AS int) / 2 AND p.RLCRC_DATE_LIMITE < @aujourdhui)
                  AND EXISTS (SELECT 1 FROM v2.EXERCICE AS xd WHERE xd.EXRCC_ID_DLGRC = g.DLGRC_ID_DLGRC AND {ExerciceARelancerSql})
             THEN CAST(g.DLGRC_ETAT_RELANCE AS int) / 2 + 1 END
        """;

    // Les dossiers de la relance 1 (Rang 0, apres les relances dues : ils n'ont pas de date de relance), puis les diligences SDCA.
    private const string Requete = $"""
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total
        FROM (
        SELECT 0 AS Rang, s.Id AS IdDossierARelancer, CAST(NULL AS int) AS DLGRC_ID_DLGRC,
               CAST(NULL AS varchar(1)) AS DLGRC_ETAT_DILIGENCE, CAST(NULL AS varchar(1)) AS DLGRC_ETAT_RELANCE,
               CAST(NULL AS datetime) AS DLGRC_DATE_REGULARISATION, s.NumeroGestion, s.Siren, e.Denomination,
               CAST(NULL AS smallint) AS RLCRC_NUM_ORDRE, CAST(NULL AS varchar(16)) AS RLCRC_TYPE_RELANCE,
               CAST(NULL AS datetime) AS RLCRC_DATE_RELANCE, CAST(NULL AS datetime) AS RLCRC_DATE_LIMITE,
               r1.Exercices, r1.Cloture, CAST(NULL AS int) AS Reclamation, CAST(NULL AS int) AS Facturee,
               CAST(NULL AS datetime) AS DateRefus, CAST(NULL AS int) AS RelanceDue
        FROM rec.DossierRcs AS s
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        CROSS APPLY (SELECT COUNT(*) AS Exercices, MAX(xd.EXRCC_DATE_CLOTURE) AS Cloture
                     FROM v2.EXERCICE AS xd WHERE {ExerciceRelance1Sql}) AS r1
        WHERE r1.Exercices > 0
        UNION ALL
        SELECT CASE WHEN du.RelanceDue IS NOT NULL THEN 0
                    WHEN NOT {FormeRelance.EnvoyeeSql} OR (g.DLGRC_ETAT_DILIGENCE = '1' AND x.Reclamation IS NOT NULL) THEN 1
                    WHEN g.DLGRC_ETAT_DILIGENCE = '1' THEN 2
                    ELSE 3 END,
               NULL, g.DLGRC_ID_DLGRC, g.DLGRC_ETAT_DILIGENCE, g.DLGRC_ETAT_RELANCE, g.DLGRC_DATE_REGULARISATION,
               s.NumeroGestion, s.Siren, e.Denomination,
               der.RLCRC_NUM_ORDRE, der.RLCRC_TYPE_RELANCE, der.RLCRC_DATE_RELANCE, der.RLCRC_DATE_LIMITE,
               x.Exercices, x.Cloture, x.Reclamation, f.Facturee, o.DateRefus, du.RelanceDue
        FROM v2.DILIGENCE_RCS AS g
        JOIN rec.ActionRegistre AS a ON a.Id = g.DLGRC_ID_ACTRC
        JOIN rec.DossierRcs AS s ON s.Id = a.IdDossier
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        {FormeRelance.DerniereRelance}
        OUTER APPLY (SELECT COUNT(*) AS Exercices, MAX(ex.EXRCC_DATE_CLOTURE) AS Cloture, MAX(ex.EXRCC_ID_DMND_RECLA) AS Reclamation
                     FROM v2.EXERCICE AS ex WHERE ex.EXRCC_ID_DLGRC = g.DLGRC_ID_DLGRC) AS x
        {FormeRelance.Facturee}
        OUTER APPLY (SELECT MAX(d.DMND_DATE_CREATION) AS DateRefus FROM v2.DEMANDE AS d
                     WHERE d.DMND_ID_DSRCS = s.Id AND d.DMND_CODE_PROSS IN ('DCA', 'DCADEMAT') AND d.DMND_ETAT_DEMANDE = 'O'
                       AND d.DMND_DATE_CREATION >= (SELECT MIN(r1.RLCRC_DATE_RELANCE) FROM v2.RELANCE_RCS AS r1
                                                     WHERE r1.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC)) AS o
        CROSS APPLY (SELECT {RelanceDueSql} AS RelanceDue) AS du
        WHERE g.DLGRC_NATURE_DILIGENCE = 'SDCA'
          AND NOT EXISTS (SELECT 1 FROM v2.RELANCE_RCS AS i WHERE i.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
                          AND i.RLCRC_TYPE_RELANCE = 'IDCA' AND i.RLCRC_ID_INSTN IS NOT NULL)
        ) AS l
        WHERE 1 = 1 /*filtres*/
        ORDER BY l.Rang, l.RLCRC_DATE_RELANCE DESC, l.DLGRC_ID_DLGRC DESC, l.IdDossierARelancer
        """;

    /// <summary>Les criteres de l'etape de recherche de RIG v2 (CriteresRelance.Libelles : dates, cases entreprise), aussi Parametres de
    /// l'ecran (ParametresCherchent) ; le champ de recherche porte les numeros et la denomination (en tete du fichier).</summary>
    public IReadOnlyCollection<string> Criteres { get; } = CriteresRelance.Libelles;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), CriteresRelance.ParDefaut, aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        var criteres = CriteresRelance.Lire(recherche.Criteres);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            // Les numeros (LstNumGestion, LstNumSiren) : a egalite, blancs du SIREN retires ; sinon la denomination contenue.
            var numeros = recherche.Texte.Split([',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                         .Select(CriteresConsultation.Numero).Distinct(StringComparer.Ordinal).Take(200).ToArray();
            var siren = CriteresConsultation.Numero(recherche.Texte);
            var parametres = numeros.Select((n, i) => ($"@numero{i}", (object?)n)).Append(("@siren", siren))
                                    .Append(("@texte", $"%{recherche.Texte.Trim()}%")).ToArray();
            var liste = string.Join(", ", numeros.Select((_, i) => $"@numero{i}"));
            f.Ajouter($"(l.NumeroGestion IN ({liste}) OR l.Siren IN ({liste}) OR l.Siren = @siren OR l.Denomination LIKE @texte)", parametres);
        }
        return Lire(baseGreffe, f, criteres, aujourdhui, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, CriteresRelance criteres, DateTime aujourdhui, int plafond,
                                         CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
                                  f.Parametres([new SqlParameter("@plafond", plafond),
                                                new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = aujourdhui.Date },
                                                .. criteres.Parametres()]));

    private static LigneLue Ligne(SqlDataReader r)
    {
        if (r["IdDossierARelancer"] is int dossier)
            return new LigneLue(FormeRelance.NomDossier(r), FormeLigne.Joindre(Exercices(r), "Relance 1 due"), SansReponse, "AFaire", [])
            { Id = PrefixeDossier + dossier.ToString(CultureInfo.InvariantCulture) };
        var etatDiligence = FormeLigne.Texte(r, "DLGRC_ETAT_DILIGENCE");
        var etatRelance = FormeLigne.Texte(r, "DLGRC_ETAT_RELANCE");
        var envoyee = FormeRelance.Envoyee(r, etatRelance);
        var dateRefus = FormeLigne.DateDe(r, "DateRefus");
        var reclamation = r["Reclamation"] is not DBNull;
        var due = r["RelanceDue"] is int n ? n : (int?)null;
        var groupe = etatDiligence == "9" ? DepotTardif : reclamation ? Reclamation : dateRefus is not null ? Refus : SansReponse;
        var (etat, faites) = Etat(due, etatDiligence, envoyee, groupe, facturee: r["Facturee"] is int f && f == 1);

        var reponse = groupe switch
        {
            DepotTardif => $"régularisé le {FormeLigne.Date(FormeLigne.DateDe(r, "DLGRC_DATE_REGULARISATION"))}",
            Reclamation => "réclamation reçue",
            Refus => $"refus du {FormeLigne.Date(dateRefus)}",
            _ => etatDiligence == "8" ? "close sans régularisation" : null,
        };
        // Un etat relance « A faire ... » (1, 3, 5) d'une diligence en cours se libelle tel quel (FormeRelance.Relance, AFaire) ;
        // sinon la derniere relance envoyee.
        var relance = etatDiligence == "1" && etatRelance is "1" or "3" or "5"
            ? FormeRelance.Relance(r, etatRelance, "AFaire")
            : FormeRelance.Relance(r, etatRelance, "Validee");
        return new LigneLue(FormeRelance.NomDossier(r),
                            FormeLigne.Joindre(Exercices(r), due is { } d ? $"Relance {d} due" : null, relance, reponse),
                            groupe, etat, faites)
        { Id = FormeLigne.Texte(r, "DLGRC_ID_DLGRC") };
    }

    /// <summary>La regle d'etat (en tete du fichier) : etat du descripteur et parties franchies.</summary>
    internal static (string Etat, int[] Faites) Etat(int? relanceDue, string etatDiligence, bool envoyee, string groupe, bool facturee)
    {
        if (relanceDue is not null) return ("AFaire", []);
        var enCours = etatDiligence == "1";
        var faites = new List<int> { 0, 1 };
        if (facturee) faites.Add(2);
        if (envoyee) faites.Add(3);
        if (groupe != SansReponse) faites.Add(4);
        return (!envoyee || (enCours && groupe == Reclamation) ? "EnCours" : "Validee", [.. faites]);
    }

    /// <summary>« Exercice clos le 31/12/2024 », ou leur nombre et la cloture la plus recente.</summary>
    private static string Exercices(SqlDataReader r)
    {
        var nombre = r["Exercices"] is int n ? n : 0;
        var cloture = FormeLigne.Date(FormeLigne.DateDe(r, "Cloture"));
        return nombre switch
        {
            0 => "",
            1 => $"Exercice clos le {cloture}",
            _ => $"{nombre} exercices, le dernier clos le {cloture}",
        };
    }
}


/// <summary>
/// Les morceaux communs aux lecteurs des relances et injonctions (relances et injonctions des comptes
/// annuels et des beneficiaires) : la derniere relance d'une diligence, sa facturation, le nom du dossier et
/// l'ecriture d'une relance. Les tables : DILIGENCE_RCS et RELANCE_RCS de l'ancien RIG, telles quelles (v2.*).
/// </summary>
internal static class FormeRelance
{
    /// <summary>La derniere relance de la diligence g (numero d'ordre le plus haut) : alias der.</summary>
    internal const string DerniereRelance = """
        OUTER APPLY (SELECT TOP (1) rl.RLCRC_NUM_ORDRE, rl.RLCRC_TYPE_RELANCE, rl.RLCRC_DATE_RELANCE, rl.RLCRC_DATE_LIMITE
                     FROM v2.RELANCE_RCS AS rl WHERE rl.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
                     ORDER BY rl.RLCRC_NUM_ORDRE DESC, rl.RLCRC_ID_RLCRC DESC) AS der
        """;

    /// <summary>Une relance est envoyee : la diligence en a une (der), ou son etat relance est « ... faite » (2, 4, 6, 8,
    /// ETAT_RELANCE) -- la copie de dev ne garde que 200 lignes de RELANCE_RCS, l'etat de la diligence fait foi.</summary>
    internal static bool Envoyee(SqlDataReader r, string etatRelance)
        => r["RLCRC_NUM_ORDRE"] is not DBNull || etatRelance is "2" or "4" or "6" or "8";

    /// <summary>La condition SQL jumelle de <see cref="Envoyee"/> (diligence g, derniere relance der).</summary>
    // fix-ok: mesure sur la copie de dev (route PROC_DCA_RELANCE, 25/11/2026) -- les 274 diligences SDCA closes sortaient
    // « En cours · aucune relance envoyee » : RELANCE_RCS y est tronquee a 200 lignes, DLGRC_ETAT_RELANCE dit « faite ».
    internal const string EnvoyeeSql =
        "(der.RLCRC_NUM_ORDRE IS NOT NULL OR ISNULL(g.DLGRC_ETAT_RELANCE, '') IN ('2', '4', '6', '8'))";

    /// <summary>1 si une relance de la diligence g est facturee (RLCRC_FACTURE) : alias f, colonne Facturee.</summary>
    internal const string Facturee = """
        OUTER APPLY (SELECT MAX(CAST(rf.RLCRC_FACTURE AS int)) AS Facturee FROM v2.RELANCE_RCS AS rf
                     WHERE rf.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC) AS f
        """;

    /// <summary>La designation du dossier et son SIREN, sinon son numero de gestion.</summary>
    internal static string NomDossier(SqlDataReader r)
    {
        var siren = FormeLigne.Siren(FormeLigne.Texte(r, "Siren"));
        return FormeLigne.Joindre(FormeLigne.Texte(r, "Denomination"),
                                  siren.Length > 0 ? $"SIREN {siren}" : FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion")));
    }

    /// <summary>
    /// La relance a faire (libelles de ETAT_RELANCE : « A faire 1ere relance »...), ou la derniere envoyee : son nom
    /// (type de relance de PROC_RDCA.cs:55-78 : S lettre simple, SMD mise en demeure, APRQ avis au parquet), sa date et
    /// sa date limite.
    /// </summary>
    internal static string Relance(SqlDataReader r, string etatRelance, string etat)
    {
        if (etat == "AFaire")
            return etatRelance switch { "1" => "1re relance à faire", "3" => "2e relance à faire", _ => "3e phase à faire" };
        if (r["RLCRC_NUM_ORDRE"] is DBNull)
            return etatRelance switch
            {
                "2" => "1re relance faite",
                "4" => "2e relance faite",
                "6" => "3e phase faite",
                "8" => "4e phase faite",
                _ => "aucune relance envoyée",
            };
        var nom = FormeLigne.Texte(r, "RLCRC_TYPE_RELANCE") switch
        {
            "SMD" => "Mise en demeure",
            "APRQ" => "Avis au parquet",
            _ => $"Relance {FormeLigne.Texte(r, "RLCRC_NUM_ORDRE")}",
        };
        var limite = FormeLigne.DateDe(r, "RLCRC_DATE_LIMITE");
        return FormeLigne.Joindre($"{nom} du {FormeLigne.Date(FormeLigne.DateDe(r, "RLCRC_DATE_RELANCE"))}",
                                  limite is null ? null : $"limite {FormeLigne.Date(limite)}");
    }
}

/// <summary>
/// LES CRITERES DE RECHERCHE DES RELANCES DE RIG v2 (etape ETP_RECHERCHE_CRITERES de PROC_RSURV, Rig_Etape_Surveillance\Recherche ;
/// CriteresRechercheSurveillance, RigMetier Surveillances\CriteresRechercheSurveillance.cs ; leur SQL : NatureDiligence._GetResultatRechercheRig,
/// NatureDiligence.parametre.cs:643-700, :860-877). Lot 5 du plan-0b5d53ce, 03/12/2026. Ce sont les Parametres de l'ecran « Relances comptes
/// annuels » (Pont/EcransGeneres/Surveiller.cs, ParametresCherchent) : la recherche les applique et la relance les relit.
///   - les EXERCICES (OPE_EXERCICES.cs) : « du ... au ... » -- « Clôture du », « Clôture au » (EXRCC_DATE_CLOTURE, :873-877) ; « jusqu'a ce
///     jour » -- « Exercices des dernières années » N (EXRCC_LIMITE_DEPOT apres aujourd'hui - N ans, :865) et « Sauf avant un exercice
///     déposé » (RelancerExerPrecedantExerDepose decoche : pas un exercice clos avant un exercice depose, :867-872) ;
///   - l'IMMATRICULATION : « Immatriculé du », « Immatriculé au » (DSSRC_DATE_IMMAT, :695-697) ;
///   - l'ENTREPRISE (OPE_ENTREPRISE, AfficherOpeEntreprise 1 dans RIG_DEV ; :655-679) : case vide, le dossier est exclu (EIRL, cessation,
///     dissolution, provisoirement sans activite, societe expiree : les criteres par defaut de RIG_DEV, CessActivitePrec et EnDissolutionPrec
///     « NONE ») ; « EIRL », « Provisoirement sans activité », « Sociétés expirées » coches : inclus ; « En cessation d'activité » et « En
///     dissolution » : « Tous les exercices » inclus, « Exercices précédents » seulement les exercices clos avant la cessation (et sans
///     diligence SCES421 relancee ni mention CES40) ou avant la dissolution (eModeRechercheExercices.PREC).
/// Les criteres vides sont ceux que RIG v2 pre-remplit pour SDCA (GetCriteresRechercheSurveillanceByNatDil, :513-628 ; JusquaCeJourOuPeriode
/// « 0 » dans RIG_DEV : « du ... au ... » sans date) : <see cref="ParDefaut"/>.
/// </summary>
internal sealed record CriteresRelance(DateTime? ClotureDu, DateTime? ClotureAu, int? Annees, bool AvantDepose, DateTime? ImmatDu, DateTime? ImmatAu,
                                       bool Eirl, int Cessation, int Dissolution, bool Provisoirement, bool Expirees)
{
    internal const string ClotureDuLib = "Clôture du", ClotureAuLib = "Clôture au", AnneesLib = "Exercices des dernières années",
                          SaufAvantDeposeLib = "Sauf avant un exercice déposé", ImmatDuLib = "Immatriculé du", ImmatAuLib = "Immatriculé au",
                          EirlLib = "EIRL", CessationLib = "En cessation d'activité", DissolutionLib = "En dissolution",
                          ProvisoirementLib = "Provisoirement sans activité", ExpireesLib = "Sociétés expirées";

    /// <summary>Les choix de « En cessation d'activité » et « En dissolution » (eModeRechercheExercices : PREC, ALL).</summary>
    internal const string Precedents = "Exercices précédents", Tous = "Tous les exercices";

    internal static readonly string[] Libelles = [ClotureDuLib, ClotureAuLib, AnneesLib, SaufAvantDeposeLib, ImmatDuLib, ImmatAuLib, EirlLib, CessationLib,
                                                  DissolutionLib, ProvisoirementLib, ExpireesLib];

    /// <summary>Les criteres par defaut de RIG_DEV pour SDCA (en tete).</summary>
    internal static readonly CriteresRelance ParDefaut = new(null, null, null, true, null, null, false, 0, 0, false, false);

    private static bool Coche(string? v) => v?.Trim() is "true" or "1" or "oui" or "Oui";

    private static int Mode(string? v) => v?.Trim() switch { Precedents => 1, Tous => 2, _ => 0 };

    /// <summary>Les criteres saisis (au libelle), les autres par defaut. Une valeur illisible est ignoree a la recherche ; la relance la
    /// refuse (Erreurs).</summary>
    internal static CriteresRelance Lire(IReadOnlyDictionary<string, string> valeurs)
    {
        string? V(string libelle) => valeurs.TryGetValue(libelle, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        return new(CriteresConsultation.Date(V(ClotureDuLib)), CriteresConsultation.Date(V(ClotureAuLib)),
                   int.TryParse(V(AnneesLib), out var n) && n > 0 ? n : null, !Coche(V(SaufAvantDeposeLib)),
                   CriteresConsultation.Date(V(ImmatDuLib)), CriteresConsultation.Date(V(ImmatAuLib)), Coche(V(EirlLib)), Mode(V(CessationLib)),
                   Mode(V(DissolutionLib)), Coche(V(ProvisoirementLib)), Coche(V(ExpireesLib)));
    }

    /// <summary>Les controles de l'etape (CriteresRechercheSurveillance.TestOpeExercice, :404-418 ; OPE_EXERCICES.DoVerifier) : une date
    /// illisible, une borne « au » avant « du », un nombre d'annees nul ou illisible -- chacun sur son champ.</summary>
    internal static IEnumerable<(string Champ, string Message)> Erreurs(IReadOnlyDictionary<string, string> valeurs)
    {
        string? V(string libelle) => valeurs.TryGetValue(libelle, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        foreach (var libelle in new[] { ClotureDuLib, ClotureAuLib, ImmatDuLib, ImmatAuLib })
            if (V(libelle) is { } texte && CriteresConsultation.Date(texte) is null) yield return (libelle, $"« {texte} » n'est pas une date.");
        var c = Lire(valeurs);
        if (c.ClotureDu is { } du && c.ClotureAu is { } au && au < du) yield return (ClotureAuLib, "La date de clôture « au » est avant la date « du ».");
        if (c.ImmatDu is { } idu && c.ImmatAu is { } iau && iau < idu) yield return (ImmatAuLib, "La date d'immatriculation « au » est avant la date « du ».");
        if (V(AnneesLib) is { } annees && c.Annees is null)
            yield return (AnneesLib, "Le nombre d'exercice(s) à relancer est obligatoire");
        foreach (var libelle in new[] { CessationLib, DissolutionLib })
            if (V(libelle) is { } choix && choix is not (Precedents or Tous))
                yield return (libelle, $"« {choix} » : « {Precedents} » ou « {Tous} ».");
    }

    /// <summary>Les parametres SQL de <see cref="LecteurRelancesComptesAnnuels.ExerciceRechercheSql"/>.</summary>
    internal SqlParameter[] Parametres()
    {
        static SqlParameter D(string nom, DateTime? d) => new(nom, System.Data.SqlDbType.DateTime) { Value = (object?)d ?? DBNull.Value };
        return
        [
            D("@clotureDu", ClotureDu), D("@clotureAu", ClotureAu), new("@annees", System.Data.SqlDbType.Int) { Value = (object?)Annees ?? DBNull.Value },
            new("@avantDepose", AvantDepose ? 1 : 0), D("@immatDu", ImmatDu), D("@immatAu", ImmatAu), new("@critEirl", Eirl ? 1 : 0),
            new("@critCessation", Cessation), new("@critDissolution", Dissolution), new("@critProvisoirement", Provisoirement ? 1 : 0),
            new("@critExpirees", Expirees ? 1 : 0),
        ];
    }
}

