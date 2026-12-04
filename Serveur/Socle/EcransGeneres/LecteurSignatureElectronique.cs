using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Signature électronique » (PROC_SIGNJUD) : les decisions a faire signer par le juge (envoi au parapheur Oodrive) puis a
/// contresigner par le greffier (CertSign). Mode d'emploi : LecteurEcran.cs ; les gestes : EcrivainSignatureElectronique.cs. Plan
/// « RIG v3 100 % fonctionnel », lot 10, 27/11/2026.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_SIGNJUD\SignJud\MetierSignJud.cs (proc_signjud.md, Detail OPE, qui fait foi) --
/// _GetSqlDecisionsASigner (:415-613) : DECISION_JUDICIAIRE JOIN INSTANCE, LEFT JOIN DOCUMENT_DOSSIER (le document REDA,
/// DCMDS_VALEUR_ID_METIER = DCJDC_ID_DCJDC), JUGE et GREFFIER_ASSERMENTE de la REDA sinon de la decision (COALESCE, :460-479),
/// OODRIVE_DOCUMENT_SIGNE (OODDS_ID_DCJDC) ; la date de decision COALESCE(DCJDC_DATE, prononce, prevue, delibere) (:450), triee par
/// cette date puis le role. Les deux onglets, aux etats coches par defaut (:43-47, :59-64) :
///   - « Pour le juge » : les decisions signables (:501-509) -- sans document REDA, non rendues, d'un type SANS redaction ; ou avec un
///     document REDA a l'etat de redaction « révisé à rendre » (3) ; ou deja passees par Oodrive -- aux etats A envoyer (aucune ligne
///     Oodrive), A corriger, En erreur ; la V3 y ajoute « chez le juge » (EN_ATTENTE, EN_COURS_JUGE : l'etat « Envoyer » du juge) ;
///   - « Pour le greffier » : les decisions passees par Oodrive (OODDS_ETAT IS NOT NULL) a contresigner (SIGNE_JUGE,
///     EN_COURS_GREFFIER : l'etat « AEnvoyer » du greffier, :683-692).
/// Une decision n'est que dans un groupe : celui qui doit agir. La V3 garde les decisions contresignees AUJOURD'HUI (SIGNE_GREFFIER,
/// OODDS_DATE_MAJ_GREFFIER du jour) : le bilan de RIG v2 apres le traitement (_ResultatsTraiterDecision, OPE_RESULTAT_SIGNJUD.cs:
/// 202-257) ; RIG v2 relance ensuite sa recherche, ou elles n'entrent plus.
///
/// REGLE D'ETAT (etats Oodrive OODRIVE_DOCUMENT_SIGNE_ETAT, conversion :643-693 ; une ligne cochable si CanSignature, :345-357) :
///   - AFaire « À traiter » : aucune ligne Oodrive (juge : a envoyer) ; SIGNE_JUGE ou EN_COURS_GREFFIER (greffier : a contresigner) ;
///   - EnCours « À corriger » : A_CORRIGER (le juge la recoit de nouveau : CanSignature du juge admet ACorriger) ;
///   - EnAttente « Chez le juge » : EN_ATTENTE ou EN_COURS_JUGE (ni le juge ni le greffier ne la cochent) ;
///   - Validee « Signée » : SIGNE_GREFFIER ;
///   - Rejetee « En erreur » : tout autre etat (ERREUR_JUGE, ERREUR_GREFFIER, ERREUR_AUTRE ; « Erreur sur le traitement de la
///     signature », SignJudDecision.cs:508 : non cochable).
/// Id = DCJDC_ID_DCJDC.
///
/// LA RECHERCHE (IRechercheEcran ; lot 10 du plan-0b5d53ce, 03/12/2026) : les criteres de RIG v2 (OPE_RECHERCHE_SIGNJUD : le juge, le
/// greffier, les etats a cocher) sur la liste des etats par defaut -- le texte cherche le role, le nom de l'instance, le juge et le
/// greffier (nom, prenom, abrege) ; « Juge » et « Greffier » ceux de la REDA sinon de la decision (le COALESCE de la liste) ; « État de
/// signature » un etat de l'ecran (« À traiter », « À corriger », « Chez le juge », « Signée », « En erreur ») ou un libelle Oodrive.
/// « Signée » montre aussi les decisions contresignees AVANT aujourd'hui (la case « Signé par le greffier » de RIG v2, :59-64).
/// Les autres criteres de SignJudRechercheParam (5e passage du lot 10, 03/12/2026 ; MetierSignJud.cs:515-599) : « Date du », « Date au »
/// et « Type de date » (prevue par defaut, deliberee, prononcee), « Audience du » et « Chambre de l'audience » (l'audience du delibere ou
/// du prononce ; les dates ne comptent plus ; tri par numero d'appel), « Types de numéro de rôle » (de l'affaire), « Juges avec signature
/// électronique » (onglet du juge : le type de l'instance parmi ceux de son juge), « N° rôle » (ce role seul, quel que soit l'etat).
/// fix-ok: mesure par le controle final du lot 10 (5e passage) -- la forme File n'envoyait aucun critere (FormeFile.tsx, SANS_CRITERE) et
/// ces criteres de RIG v2 manquaient ici ; la file montre maintenant les criteres que ce lecteur declare (LignesEcran.CriteresCherches).
/// 6E PASSAGE (03/12/2026) : les compteurs GED de RIG v2 (MetierSignJud.cs:494, :839-840) -- requetes de l'instance (les erreurs
/// « requete en GED ») et documents en GED de la decision (COUNT_GED_DECISION) -- servent aux controles et aux alertes d'envoi
/// (EcrivainSignatureElectronique.Alertes) ; l'avertissement de la grille (AvertissementRequete) est dans les precisions. Les couleurs de la
/// grille (DataGridViewSignJudDecision.cs:44-47, :590-616) sont l'erreur (ligne rouge, rendue) et l'etat (le badge d'etat de la V3).
/// NON REPRIS (nomme) : le seuil de RIG v2 avant une recherche de plus de 500 / 5 000 decisions (OPE_RECHERCHE_SIGNJUD.cs:80-92) : la V3
/// plafonne la liste et dit combien la base en a (sans objet). Les ERREURS METIER, elles, sont rendues (LigneLue.Erreur, EcrivainSignatureElectronique.ErreursMetier) : ligne rouge.
/// </summary>
internal sealed class LecteurSignatureElectronique : IRechercheEcran
{
    public string Procedure => "PROC_SIGNJUD";

    /// <summary>Les criteres du descripteur (ModifierEnvois.cs), au mot pres : ceux de SignJudRechercheParam (OPE_RECHERCHE_SIGNJUD.cs:67-78).</summary>
    internal const string CritereJuge = "Juge", CritereGreffier = "Greffier", CritereEtat = "État de signature", CritereDu = "Date du",
                          CritereAu = "Date au", CritereTypeDate = "Type de date", CritereAudience = "Audience du",
                          CritereChambre = "Chambre de l'audience", CritereTypesRole = "Types de numéro de rôle",
                          CritereCleJuge = "Juges avec signature électronique", CritereRole = "N° rôle";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereJuge, CritereGreffier, CritereEtat, CritereDu, CritereAu, CritereTypeDate, CritereAudience, CritereChambre, CritereTypesRole,
         CritereCleJuge, CritereRole];

    /// <summary>Les groupes du descripteur (ModifierEnvois.cs), au mot pres : les onglets de RIG v2.</summary>
    internal const string PourLeJuge = "Pour le juge", PourLeGreffier = "Pour le greffier";

    /// <summary>Une decision de la liste, avec ce que les controles de RIG v2 lisent (SignJudDecision.UpdateErreursMetier).</summary>
    internal sealed record Decision(int Id, int IdInstance, string Role, string Nom, string TypeInstance, string LibelleType, DateTime? DateDecision,
                                    DateTime? Prevue, DateTime? Rendue, bool Reda, string EtatRedaction, string? EtatOodrive, string LibelleEtat,
                                    int? IdOodrive, string? GuidJuge, string Motif, int? IdJuge, string Juge, string AbregeJuge, string MailJuge,
                                    string TypesDematJuge, int? IdGreffier, string Greffier, string AbregeGreffier, int? UtilisateurGreffier,
                                    bool PieceNumerisee, int EditionsHorsReda, int EditionsReda, bool DeuxJuges = false, bool DeuxGreffiers = false,
                                    bool RequeteSaisine = false, int RequetesGed = 0, bool JugeRemplacant = false, string PrenomNomJuge = "",
                                    int NumOrdre = 1, int DocumentsGed = 0)
    {
        /// <summary>Le greffier de la decision est celui de l'agent qui signe (MetierSignJud.cs:845-853, IsIdGreffierUtilisateurCourant) :
        /// pose par le geste « Signer les décisions » (EcrivainSignatureElectronique.AvecGreffierConnecte).</summary>
        public bool GreffierConnecte { get; init; }

        /// <summary>SignJudDecision.IsEditionHorsREDA (SignJudDecision.cs:293-298) : une seule edition hors REDA, aucune en REDA.</summary>
        public bool EditionHorsReda => EditionsHorsReda == 1 && EditionsReda == 0;
    }

    internal const string Requete = """
        SELECT TOP (@plafond) x.*, COUNT(*) OVER () AS Total
        FROM (
            SELECT d.DCJDC_ID_DCJDC, d.DCJDC_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, i.INSTN_TYPE_INSTANCE, td.R_TYPEDECISI_LIBELLE_ECRAN,
                   COALESCE(d.DCJDC_DATE, apr.AUDNC_DATE, d.DCJDC_DATE_PREVUE, ade.AUDNC_DATE) AS DATE_DECISION, d.DCJDC_DATE_PREVUE, d.DCJDC_DATE,
                   CONVERT(bit, CASE WHEN dd.DCMDS_VALEUR_ID_METIER IS NULL THEN 0 ELSE 1 END) AS Reda, d.DCJDC_ETAT_REDACTION,
                   o.OODDS_ETAT, oe.OODDS_LIBELLE, o.OODDS_ID_OODDS, CONVERT(varchar(36), o.OODDS_GUID_DOSSIER_OO_JUGE) AS GuidJuge, o.OODDS_MOTIF_REJET,
                   COALESCE(jr.JUG_ID_JUG, jd.JUG_ID_JUG) AS IdJuge,
                   LTRIM(RTRIM(COALESCE(jr.JUG_NOM, jd.JUG_NOM, '') + ' ' + COALESCE(jr.JUG_PRENOM, jd.JUG_PRENOM, ''))) AS Juge,
                   COALESCE(jr.JUG_ABREGE, jd.JUG_ABREGE, '') AS AbregeJuge, COALESCE(jr.JUG_ADRESSE_MAIL, jd.JUG_ADRESSE_MAIL, '') AS MailJuge,
                   COALESCE(jr.JUG_SIGNATURE_DEMAT_TYPE_INSTANCES, jd.JUG_SIGNATURE_DEMAT_TYPE_INSTANCES, '') AS TypesDematJuge,
                   COALESCE(gr.GRASS_ID_GRASS, gd.GRASS_ID_GRASS) AS IdGreffier,
                   LTRIM(RTRIM(COALESCE(gr.GRASS_NOM, gd.GRASS_NOM, '') + ' ' + COALESCE(gr.GRASS_PRENOM, gd.GRASS_PRENOM, ''))) AS Greffier,
                   COALESCE(gr.GRASS_ABREGE, gd.GRASS_ABREGE, '') AS AbregeGreffier, COALESCE(gr.GRASS_ID_UTLST, gd.GRASS_ID_UTLST) AS UtilisateurGreffier,
                   d.DCJDC_AVEC_PIECE_NUMERISE,
                   CONVERT(bit, CASE WHEN jr.JUG_ID_JUG IS NOT NULL AND jd.JUG_ID_JUG IS NOT NULL AND jr.JUG_ID_JUG <> jd.JUG_ID_JUG THEN 1 ELSE 0 END) AS DeuxJuges,
                   CONVERT(bit, CASE WHEN gr.GRASS_ID_GRASS IS NOT NULL AND gd.GRASS_ID_GRASS IS NOT NULL AND gr.GRASS_ID_GRASS <> gd.GRASS_ID_GRASS THEN 1 ELSE 0 END) AS DeuxGreffiers,
                   ISNULL(ap.R_CODEACTEPR_ISO, '') AS ActeSaisineIso,
                   (SELECT COUNT(*) FROM v2.VIDIGED_INDEX AS gi JOIN v2.VIDIGED_PARAMETRAGE AS gp ON gi.VGIDX_NATURE_DOC = gp.VGPRM_CODE AND gp.VGPRM_TYPE = 'NATURE_DOC'
                    WHERE gi.VGIDX_ID_ENTITE = i.INSTN_ID_INSTN AND gi.VGIDX_TYPE_ENTITE = 'INSTANCE' AND gp.VGPRM_EXPERIAN_GEIDE IN ('REQ_IP', 'REQ_JC', 'REQUETE', 'REQ_PRSDT')) AS RequetesGed,
                   ISNULL(dd.DCMDS_POUR_LE_PRESIDENT, 0) AS JugeRemplacant, ISNULL(d.DCJDC_NUM_ORDRE, 1) AS NumOrdre,
                   (SELECT COUNT(*) FROM v2.VIDIGED_INDEX AS gd WHERE gd.VGIDX_ID_DCJDC = d.DCJDC_ID_DCJDC) AS DocumentsGed,
                   COALESCE(jr.JUG_PRENOM, jd.JUG_PRENOM, '') + ' ' + COALESCE(jr.JUG_NOM, jd.JUG_NOM, '') AS PrenomNomJuge,
                   (SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_VALEUR_ID_SOURCE = d.DCJDC_NUMERO_SOURCE AND e.DMNED_CODE_ENTITE_SOURCE = 'DECI_JUDICIAIRE'
                      AND e.DMNED_CODE_MAQUETTE NOT LIKE '%[_]CODE[_]BARRE[_]DJ') AS EditionsHorsReda,
                   (SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_VALEUR_ID_SOURCE = CAST(d.DCJDC_ID_DCJDC AS varchar(40)) AND e.DMNED_TYPE_DOCUMENT = 'JGTM') AS EditionsReda,
                   CASE WHEN o.OODDS_ETAT IN ('SIGNE_JUGE', 'EN_COURS_GREFFIER', 'SIGNE_GREFFIER') THEN 1 ELSE 0 END AS Onglet /*tri*/
            FROM v2.DECISION_JUDICIAIRE AS d
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
            LEFT JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
            LEFT JOIN v2.APPEL_AFFAIRE AS ape ON ape.APPAF_ID_APPAF = d.DCJDC_ID_APPAF_DELIBERER
            LEFT JOIN v2.AUDIENCE_CABINET AS ade ON ade.AUDNC_ID_ADNC = ape.APPAF_ID_ADNC
            LEFT JOIN v2.APPEL_AFFAIRE AS app ON app.APPAF_ID_APPAF = d.DCJDC_ID_APPAF_PRONONCER
            LEFT JOIN v2.AUDIENCE_CABINET AS apr ON apr.AUDNC_ID_ADNC = app.APPAF_ID_ADNC
            LEFT JOIN v2.CODE_ACTE_PROCE AS ap ON ap.R_CODEACTEPR_VALEUR = i.INSTN_CODE_ACTE_PROCE
            OUTER APPLY (SELECT TOP (1) dm.DCMDS_VALEUR_ID_METIER, dm.DCMDS_ID_JUG, dm.DCMDS_ID_GRASS, dm.DCMDS_POUR_LE_PRESIDENT FROM v2.DOCUMENT_DOSSIER AS dm
                         WHERE dm.DCMDS_VALEUR_ID_METIER = d.DCJDC_ID_DCJDC ORDER BY dm.DCMDS_ID_DCMDS DESC) AS dd
            LEFT JOIN v2.JUGE AS jr ON jr.JUG_ID_JUG = dd.DCMDS_ID_JUG
            LEFT JOIN v2.JUGE AS jd ON jd.JUG_ID_JUG = d.DCJDC_ID_JUG
            LEFT JOIN v2.GREFFIER_ASSERMENTE AS gr ON gr.GRASS_ID_GRASS = dd.DCMDS_ID_GRASS
            LEFT JOIN v2.GREFFIER_ASSERMENTE AS gd ON gd.GRASS_ID_GRASS = d.DCJDC_ID_GRASS
            LEFT JOIN v2.OODRIVE_DOCUMENT_SIGNE AS o ON o.OODDS_ID_DCJDC = d.DCJDC_ID_DCJDC
            LEFT JOIN v2.OODRIVE_DOCUMENT_SIGNE_ETAT AS oe ON oe.OODDS_ETAT = o.OODDS_ETAT
            WHERE ((dd.DCMDS_VALEUR_ID_METIER IS NULL AND d.DCJDC_DATE IS NULL AND td.R_TYPEDECISI_DECISION_AVEC_REDACTION = 0)
                   OR (dd.DCMDS_VALEUR_ID_METIER IS NOT NULL AND d.DCJDC_ETAT_REDACTION = '3')
                   OR o.OODDS_ETAT IS NOT NULL)
              AND (o.OODDS_ETAT IS NULL OR o.OODDS_ETAT <> 'SIGNE_GREFFIER' OR (o.OODDS_DATE_MAJ_GREFFIER >= @jour AND o.OODDS_DATE_MAJ_GREFFIER < @lendemain)
                   /*signees*/)
              /*id*/ /*recherche*/
        ) AS x
        ORDER BY x.Onglet, x.DATE_DECISION, x.INSTN_NUM_ROLE, x.DCJDC_ID_DCJDC
        """;

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (decisions, total) = await DecisionsAsync((sql, p) => RigV3.Serveur.Socle.Greffes.LectureV2.LireAsync(baseGreffe, sql, ct, p), aujourdhui, plafond, null, ct);
        return new LignesLues([.. decisions.Select(Ligne)], total);
    }

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (decisions, total) = await DecisionsAsync((sql, p) => RigV3.Serveur.Socle.Greffes.LectureV2.LireAsync(baseGreffe, sql, ct, p), aujourdhui, plafond, null, ct,
                                                      recherche);
        return new LignesLues([.. decisions.Select(Ligne)], total);
    }

    /// <summary>Les etats de l'ecran (le descripteur) et les etats Oodrive qu'ils regroupent (<see cref="EtatDe"/>).</summary>
    private static readonly Dictionary<string, string> EtatsCherches = new(StringComparer.OrdinalIgnoreCase)
    {
        ["À traiter"] = "(o.OODDS_ETAT IS NULL OR o.OODDS_ETAT IN ('SIGNE_JUGE', 'EN_COURS_GREFFIER'))",
        ["À corriger"] = "o.OODDS_ETAT = 'A_CORRIGER'",
        ["Chez le juge"] = "o.OODDS_ETAT IN ('EN_ATTENTE', 'EN_COURS_JUGE')",
        ["Signée"] = "o.OODDS_ETAT = 'SIGNE_GREFFIER'",
        ["En erreur"] = "o.OODDS_ETAT NOT IN ('A_CORRIGER', 'EN_ATTENTE', 'EN_COURS_JUGE', 'SIGNE_JUGE', 'EN_COURS_GREFFIER', 'SIGNE_GREFFIER')",
    };

    /// <summary>Le champ date de « Type de date » (MetierSignJud.cs:522-526) : prevue (par defaut), deliberee, prononcee.</summary>
    private static string ChampDate(string? type) => (type ?? "").Trim().ToLowerInvariant() switch
    {
        var t when t.StartsWith("déli", StringComparison.Ordinal) || t.StartsWith("deli", StringComparison.Ordinal) => "ade.AUDNC_DATE",
        var t when t.StartsWith("pron", StringComparison.Ordinal) => "apr.AUDNC_DATE",
        _ => "COALESCE(d.DCJDC_DATE, d.DCJDC_DATE_PREVUE)",
    };

    /// <summary>Le filtre de <paramref name="recherche"/> (en tete), ajoute a la requete ; ses parametres dans <paramref name="parametres"/>.
    /// Signees : la recherche montre aussi les decisions contresignees avant aujourd'hui ; Audience : triee par numero d'appel.</summary>
    private static (string Filtre, bool Signees, bool Audience) Filtre(RechercheEcran recherche, List<SqlParameter> parametres)
    {
        var filtres = new List<string>();
        const string Juge = "COALESCE(jr.JUG_NOM, jd.JUG_NOM, '') + ' ' + COALESCE(jr.JUG_PRENOM, jd.JUG_PRENOM, '') + ' ' + COALESCE(jr.JUG_ABREGE, jd.JUG_ABREGE, '')";
        const string Greffier = "COALESCE(gr.GRASS_NOM, gd.GRASS_NOM, '') + ' ' + COALESCE(gr.GRASS_PRENOM, gd.GRASS_PRENOM, '') + ' ' + COALESCE(gr.GRASS_ABREGE, gd.GRASS_ABREGE, '')";
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add($"(i.INSTN_NUM_ROLE LIKE @texte OR i.INSTN_NOM_COURANT LIKE @texte OR {Juge} LIKE @texte OR {Greffier} LIKE @texte)");
            parametres.Add(new SqlParameter("@texte", FormeLigne.Contient(recherche.Texte)));
        }
        // « N° rôle » : RIG v2 ne cherche alors QUE ce role (MetierSignJud.cs:515, :597-599), quel que soit l'etat de signature -- une
        // decision contresignee l'an dernier comprise.
        if (recherche.Critere(CritereRole) is { } role)
        {
            filtres.Add("i.INSTN_NUM_ROLE = @role");
            parametres.Add(new SqlParameter("@role", role.Trim()));
            return ("AND " + string.Join(" AND ", filtres), true, false);
        }
        // L'audience (ou le cabinet) du delibere ou du prononce (:553-556) : ses dates ne comptent plus (:517, l'operation des dates passe en
        // lecture seule, OPE_RECHERCHE_SIGNJUD.cs:128-131). RIG v2 la choisit dans la liste du jour ; la V3 prend le jour, et la chambre ou
        // la section si elle est saisie.
        var audience = AudiencesV2.Date(recherche.Critere(CritereAudience));
        if (audience is { } jourAudience)
        {
            var chambre = recherche.Critere(CritereChambre) is { } c ? " AND (au.AUDNC_CHAMBRE = @chambre OR au.AUDNC_SECTION = @chambre)" : "";
            filtres.Add($"""
                EXISTS (SELECT 1 FROM v2.AUDIENCE_CABINET AS au WHERE au.AUDNC_ID_ADNC IN (ade.AUDNC_ID_ADNC, apr.AUDNC_ID_ADNC)
                        AND au.AUDNC_DATE >= @audience AND au.AUDNC_DATE < @audienceLendemain{chambre})
                """);
            parametres.Add(new SqlParameter("@audience", jourAudience));
            parametres.Add(new SqlParameter("@audienceLendemain", jourAudience.AddDays(1)));
            if (chambre.Length > 0) parametres.Add(new SqlParameter("@chambre", recherche.Critere(CritereChambre)!.Trim()));
        }
        else
        {
            // Les dates (:518-540) : du 0 h au 24 h ; une seule date saisie borne des deux cotes. RIG v2 refuse « Au » sans « Du » avant de
            // chercher (OPE_RECHERCHE_SIGNJUD.cs:96-101) ; une recherche V3 ne refuse pas : elle cherche ce jour-la, comme sa requete.
            var du = AudiencesV2.Date(recherche.Critere(CritereDu));
            var au = AudiencesV2.Date(recherche.Critere(CritereAu));
            if (du is not null || au is not null)
            {
                var champ = ChampDate(recherche.Critere(CritereTypeDate));
                var plage = $"{champ} >= @dateDu AND {champ} < @dateAuLendemain";
                filtres.Add(champ.StartsWith("COALESCE", StringComparison.Ordinal) ? $"(({plage}) OR d.DCJDC_DATE_PREVUE IS NULL)" : $"({plage})");
                parametres.Add(new SqlParameter("@dateDu", (du ?? au)!.Value));
                parametres.Add(new SqlParameter("@dateAuLendemain", (au ?? du)!.Value.AddDays(1)));
            }
        }
        // Les types de numero de role de l'affaire de l'instance (:543-547), separes par des virgules.
        if (recherche.Critere(CritereTypesRole) is { } types)
        {
            var codes = types.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var noms = codes.Select((_, k) => $"@typeRole{k}").ToArray();
            filtres.Add($"EXISTS (SELECT 1 FROM v2.CODE_AFFAIRE AS ca WHERE ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE AND ca.R_CODEAFFAIR_TYPE_NUM_ROLE IN ({string.Join(", ", noms)}))");
            parametres.AddRange(codes.Select((code, k) => new SqlParameter(noms[k], code)));
        }
        // « Juges avec signature électronique » (:562-565) : l'onglet du juge seul -- le type de l'instance est parmi ceux que son juge signe.
        if (CriteresConsultation.OuiNon(recherche.Critere(CritereCleJuge)) == true)
            filtres.Add("""
                (o.OODDS_ETAT IN ('SIGNE_JUGE', 'EN_COURS_GREFFIER', 'SIGNE_GREFFIER')
                 OR jr.JUG_SIGNATURE_DEMAT_TYPE_INSTANCES LIKE '%' + i.INSTN_TYPE_INSTANCE + '%' OR jd.JUG_SIGNATURE_DEMAT_TYPE_INSTANCES LIKE '%' + i.INSTN_TYPE_INSTANCE + '%')
                """);
        if (recherche.Critere(CritereJuge) is { } juge)
        {
            filtres.Add($"{Juge} LIKE @juge");
            parametres.Add(new SqlParameter("@juge", FormeLigne.Contient(juge)));
        }
        if (recherche.Critere(CritereGreffier) is { } greffier)
        {
            filtres.Add($"{Greffier} LIKE @greffier");
            parametres.Add(new SqlParameter("@greffier", FormeLigne.Contient(greffier)));
        }
        var signees = false;
        if (recherche.Critere(CritereEtat) is { } etat)
        {
            if (EtatsCherches.TryGetValue(etat, out var condition)) filtres.Add(condition);
            else
            {
                filtres.Add("(oe.OODDS_LIBELLE LIKE @etat OR o.OODDS_ETAT LIKE @etat)");
                parametres.Add(new SqlParameter("@etat", FormeLigne.Contient(etat)));
            }
            signees = etat.Equals("Signée", StringComparison.OrdinalIgnoreCase) || etat.Contains("SIGNE_GREFFIER", StringComparison.OrdinalIgnoreCase);
        }
        return (filtres.Count == 0 ? "" : "AND " + string.Join(" AND ", filtres), signees, audience is not null);
    }

    /// <summary>L'etat de la ligne (en tete) et son groupe.</summary>
    internal static (string Groupe, string Etat) EtatDe(string? oodrive) => oodrive switch
    {
        null => (PourLeJuge, "AFaire"),
        "A_CORRIGER" => (PourLeJuge, "EnCours"),
        "EN_ATTENTE" or "EN_COURS_JUGE" => (PourLeJuge, "EnAttente"),
        "SIGNE_JUGE" or "EN_COURS_GREFFIER" => (PourLeGreffier, "AFaire"),
        "SIGNE_GREFFIER" => (PourLeGreffier, "Validee"),
        _ => (PourLeJuge, "Rejetee"),
    };

    private static LigneLue Ligne(Decision d)
    {
        var (groupe, etat) = EtatDe(d.EtatOodrive);
        var precisions = FormeLigne.Joindre($"Rôle {d.Role}", d.LibelleType, d.DateDecision is { } dt ? $"décision du {FormeLigne.Date(dt)}" : "sans date",
            d.Juge.Length > 0 ? $"juge {d.Juge}" : "pas de juge",
            d.Greffier.Length > 0 ? $"greffier {d.Greffier}" : groupe == PourLeGreffier && d.EditionHorsReda ? "pas de greffier : ce sera le greffier qui signe" : "pas de greffier",
            d.EtatOodrive is null ? "à envoyer au juge" : d.LibelleEtat.Length > 0 ? d.LibelleEtat : d.EtatOodrive,
            d.Motif.Length > 0 ? $"motif : {d.Motif}" : null, groupe == PourLeJuge ? AvertissementRequete(d) : null);
        // Les erreurs metier de RIG v2, la ou il les rend visibles (_HasVisibleError, SignJudDecision.cs:573-581) : sur une decision a
        // envoyer, a corriger ou en erreur (juge), a contresigner (greffier). La ligne passe en rouge et ne se coche pas (lot 1 du plan-0b5d53ce).
        var erreurs = etat is "AFaire" or "EnCours" or "Rejetee" ? EcrivainSignatureElectronique.ErreursMetier(d, null, agentConnu: false) : [];
        return new LigneLue(d.Nom.Length > 0 ? d.Nom : d.Role, precisions, groupe, etat, [])
        {
            Id = d.Id.ToString(CultureInfo.InvariantCulture), Erreur = erreurs.Count == 0 ? null : string.Join(" ; ", erreurs),
        };
    }

    /// <summary>L'avertissement de RIG v2 d'une decision du juge (SignJudDecision._UpdateAvertissementMetier, SignJudDecision.cs:558-568 ;
    /// affiche avec les erreurs, sans blocage, GetLibelleErreur, DataGridViewSignJudDecision.cs:566-571) : saisie par requete, UNE requete en
    /// GED et pas la premiere decision de l'instance (DCJDC_NUM_ORDRE, MetierSignJud.cs:760).</summary>
    internal static string? AvertissementRequete(Decision d)
        => d.RequeteSaisine && d.RequetesGed == 1 && d.NumOrdre > 1 ? "La requête ne sera pas ajoutée à la décision, ce n'est pas la première" : null;

    /// <summary>
    /// L'acte de saisine de l'instance est-il une requete ? RIG v2, au caractere pres (MetierSignJud.cs:802 :
    /// « GetCodesActeProcedureBD(Requete).Contains(R_CODEACTEPR_ISO) », CODE_ACTE_PROCE.cs:260-266 : la chaine « '02','03' ») : une
    /// SOUS-CHAINE de « '02','03' », donc aussi un code ISO vide -- une instance sans acte de saisine (LEFT OUTER JOIN, DBString nul = « »,
    /// DBObject.cs:155-159) compte comme une requete.
    /// </summary>
    internal static bool ActeSaisineRequete(string iso) => "'02','03'".Contains(iso, StringComparison.Ordinal);

    /// <summary>Les decisions de la liste (toutes, ou la seule <paramref name="id"/>) et leur nombre ; <paramref name="lire"/> execute un
    /// SELECT (celui du lecteur, ou celui du geste dans sa transaction).</summary>
    internal static async Task<(List<Decision> Lignes, int Total)> DecisionsAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, DateTime aujourdhui,
        int plafond, int? id, CancellationToken ct, RechercheEcran? recherche = null)
    {
        var parametres = new List<SqlParameter> { new("@plafond", plafond), new("@jour", aujourdhui.Date), new("@lendemain", aujourdhui.Date.AddDays(1)) };
        var sql = Requete;
        if (recherche is not null)
        {
            var (filtre, signees, audience) = Filtre(recherche, parametres);
            sql = sql.Replace("/*recherche*/", filtre, StringComparison.Ordinal);
            // « Signée » cherchee : aussi les decisions contresignees avant aujourd'hui (la case de RIG v2).
            if (signees) sql = sql.Replace("/*signees*/", "OR o.OODDS_ETAT = 'SIGNE_GREFFIER'", StringComparison.Ordinal);
            // Une audience cherchee : l'ordre de son appel (NUM_ORDRE_TRI, MetierSignJud.cs:602-604), puis le role.
            if (audience)
                sql = sql.Replace("/*tri*/", """
                    , (SELECT MIN(aa.APPAF_NUM_APPEL) FROM v2.APPEL_AFFAIRE AS aa JOIN v2.AUDIENCE_CABINET AS ac ON ac.AUDNC_ID_ADNC = aa.APPAF_ID_ADNC
                       WHERE aa.APPAF_ID_INSTN = i.INSTN_ID_INSTN AND ac.AUDNC_DATE >= @audience AND ac.AUDNC_DATE < @audienceLendemain) AS NumAppel
                    """, StringComparison.Ordinal)
                         .Replace("ORDER BY x.Onglet, x.DATE_DECISION", "ORDER BY x.Onglet, x.NumAppel, x.DATE_DECISION", StringComparison.Ordinal);
        }
        if (id is { } n)
        {
            sql = sql.Replace("/*id*/", "AND d.DCJDC_ID_DCJDC = @id", StringComparison.Ordinal);
            parametres.Add(new SqlParameter("@id", n));
        }
        static int? Entier(SqlDataReader r, string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
        var lignes = new List<Decision>();
        var total = 0;
        await using var r = await lire(sql, [.. parametres]);
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
            lignes.Add(new Decision(Convert.ToInt32(r["DCJDC_ID_DCJDC"], CultureInfo.InvariantCulture), Convert.ToInt32(r["DCJDC_ID_INSTN"], CultureInfo.InvariantCulture),
                FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "INSTN_NOM_COURANT"), FormeLigne.Texte(r, "INSTN_TYPE_INSTANCE"),
                FormeLigne.Texte(r, "R_TYPEDECISI_LIBELLE_ECRAN"), FormeLigne.DateDe(r, "DATE_DECISION"), FormeLigne.DateDe(r, "DCJDC_DATE_PREVUE"),
                FormeLigne.DateDe(r, "DCJDC_DATE"), r["Reda"] is true, FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION"),
                r["OODDS_ETAT"] is DBNull ? null : FormeLigne.Texte(r, "OODDS_ETAT"), FormeLigne.Texte(r, "OODDS_LIBELLE"), Entier(r, "OODDS_ID_OODDS"),
                r["GuidJuge"] is DBNull ? null : FormeLigne.Texte(r, "GuidJuge"), FormeLigne.Texte(r, "OODDS_MOTIF_REJET"),
                Entier(r, "IdJuge"), FormeLigne.Texte(r, "Juge"), FormeLigne.Texte(r, "AbregeJuge"), FormeLigne.Texte(r, "MailJuge"),
                FormeLigne.Texte(r, "TypesDematJuge"), Entier(r, "IdGreffier"), FormeLigne.Texte(r, "Greffier"), FormeLigne.Texte(r, "AbregeGreffier"),
                Entier(r, "UtilisateurGreffier"), r["DCJDC_AVEC_PIECE_NUMERISE"] is true,
                Convert.ToInt32(r["EditionsHorsReda"], CultureInfo.InvariantCulture), Convert.ToInt32(r["EditionsReda"], CultureInfo.InvariantCulture),
                r["DeuxJuges"] is true, r["DeuxGreffiers"] is true, ActeSaisineRequete(FormeLigne.Texte(r, "ActeSaisineIso")),
                Convert.ToInt32(r["RequetesGed"], CultureInfo.InvariantCulture), r["JugeRemplacant"] is true, FormeLigne.Texte(r, "PrenomNomJuge"),
                Convert.ToInt32(r["NumOrdre"], CultureInfo.InvariantCulture), Convert.ToInt32(r["DocumentsGed"], CultureInfo.InvariantCulture)));
        }
        return (lignes, total);
    }
}
