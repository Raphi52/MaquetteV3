using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Ordonnances à signer » (PROC_ORDOSIGN) : les decisions judiciaires que le juge ou le greffe signe en lot. Mode d'emploi :
/// LecteurEcran.cs ; le geste : EcrivainOrdonnancesASigner.cs. Plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_ORDOSIGN\ETP_ORDONNANCES\OPE_LISTE_ORDONNANCES.cs (proc_ordosign.md, Detail
/// OPE, qui fait foi). Chaque case de la recherche (ETP_RECHERCHE\OPE_RECHERCHE.Designer.cs, MetierTitre) charge une liste par sa
/// requete ; RIG v2 n'en montre qu'une a la fois (_UpdateUlt decoche les autres, :220-406), la V3 les montre toutes, une case = un
/// GROUPE du descripteur. Socle commun de chaque requete : DECISION_JUDICIAIRE JOIN INSTANCE, « DCJDC_DATE IS NULL » (decision non
/// rendue), triee DCJDC_DATE_PREVUE puis INSTN_NUM_ROLE :
///   « OP » (_ChargerOP, :408-447) : RP, sans PC ni prevention, enrolee depuis ORDOSIGN_DATE_DEBUT_OP, code affaire different de
///     ceux des injonctions DCA et RBE ;
///   « OP (liée à une PC) » (_ChargerOPPC, :579-618) : RP avec PC, depuis ORDOSIGN_DATE_DEBUT_OP, code affaire different des
///     injonctions DCA, RBE et du changement de juge ;
///   « OP (changement de juge) » (_ChargerOPCHJ, :620-659) : RP avec PC, code affaire = CHJCM_CODE_AFFAIRE ;
///   « Prévention » (_ChargerPRV, :661-695) : avec prevention, depuis ORDOSIGN_DATE_DEBUT_PRV, tout type ;
///   « IP » (_ChargerIP, :697-731) : IP sans PC ni prevention, depuis ORDOSIGN_DATE_DEBUT_IP ;
///   « JC » (_ChargerJC, :733-768) : JC sans prevention, depuis ORDOSIGN_DATE_DEBUT_JC ;
///   « Juge RCS » (_ChargerRC, :770-805) : RC sans PC, depuis ORDOSIGN_DATE_DEBUT_IP (sic, :782), sans relance RCS liee ;
///   « Injonction DCA » / « Injonction RBE » (_ChargerINJDCA / _ChargerINJRBE, :449-526) : RP sans PC ni prevention, code affaire =
///     celui de la nature de diligence SDCA / SDBE (NATURE_DILIGENCE_PARAM CritereMetier CodeAffaire, :137-151), depuis
///     ORDOSIGN_DATE_DEBUT_IDCA / _IDBE ;
///   « Injonctions juge commis » (_ChargerJugeCommis, :528-577) : sans PC ni prevention, code affaire = celui d'une nature de
///     diligence du groupe JugeCommis (NATURE_DILIGENCE.R_NATUREDILI_ID_NDILGRP), depuis ORDOSIGN_DATE_DEBUT_IDBE (sic, :553).
///   « Ordonnance Trésor » (_ChargerTPG, RIG v2 2026.6.6, #1288 #2987) : une decision d'une demande au Tresor « E » (TPG_ORDONNANCE,
///     TPG_DEMANDE_TRESOR ; ici fac.LigneDemandeTresor, fac.DemandeTresor), au code affaire ORDOTPG_CODE_AFFAIRE ou _JC, enrolee depuis
///     ORDOSIGN_DATE_DEBUT_JC quand le juge-commissaire signe (ORDOTPG_TYPE_INSTN absent, ou renseigne et different de « OP »), _OP sinon.
///     Les cases OP, OP liee a une PC, changement de juge, injonctions et JC ecartent ces deux codes. Sans aucun des deux codes, case grisee.
/// Une borne absente des reglages laisse sa case grisee (« ult_chb_ip.Enabled = false », :155-174) : sa liste est vide. Les reglages
/// (PARAMETRAGE de RIG v2) sont dans soc.Reglage. Une decision que plusieurs cases chargeraient est rangee dans la plus precise :
/// injonctions, changement de juge, juge commis, OP liee a une PC, OP, prevention, IP, JC, juge RCS.
///
/// REGLE D'ETAT :
///   - EnAttente « Demande en cours » : une demande de RIG v2 verrouille l'instance (VerrouDemandeV2) -- RIG v2 peint la ligne en
///     rouge et refuse de la cocher (_DemandeEnCours, :1597-1602) ; le motif est dans les precisions ;
///   - AFaire « À signer » : la decision n'est pas rendue (DCJDC_DATE IS NULL) ;
///   - Validee « Signée » : la decision a ete signee AUJOURD'HUI -- datee du jour, ou, la date d'une ordonnance etant celle prevue, la derniere
///     datee d'une instance qui a une demande ORDOSIGN du jour -- l'ecran de synthese de RIG v2 apres la
///     signature (ETP_RESUME\OPE_RESUME.cs:11-32 : role, affaire, type, date, numero de minute). RIG v2 ne relit une ordonnance
///     signee un autre jour que par son numero de role (« N° rôle d'une ordonnance à rééditer », _ChargerInstanceDejaSigne,
///     :807-885) : la recherche ci-dessous.
/// Id = DCJDC_ID_DCJDC.
///
/// LA RECHERCHE (IRechercheEcran ; 2e passage du lot 10 du plan-0b5d53ce, 03/12/2026) : le critere « N° rôle d'une ordonnance à
/// rééditer » liste les decisions SIGNEES (DCJDC_DATE renseignee, quel que soit le jour) de l'instance de ce role, comme
/// _ChargerInstanceDejaSigne (:813-818 : « INSTN_NUM_ROLE = <role> AND NOT DCJDC_DATE IS NULL », sans les bornes de date des cases) ;
/// « Rééditer la sélection » (EcrivainOrdonnancesASigner) les rejoue. Sans ce critere, le texte filtre la liste de travail (nom,
/// role, precisions). « Type ordonnance » (5e passage) garde les groupes dont le nom le contient : les cases de types de RIG v2.
/// fix-ok: mesure par le controle final du lot 10 (5e passage) -- la forme File n'envoyait aucun critere (FormeFile.tsx, SANS_CRITERE) :
/// « N° rôle d'une ordonnance à rééditer » ne se saisissait pas ; la file montre maintenant les criteres declares ici (CriteresCherches).
/// « NUMERISEE » (6e passage du lot 10, 03/12/2026) : une decision sans piece en GED (aucune ligne VIDIGED_INDEX a son VGIDX_ID_DCJDC,
/// decision.VidigedIndex nul) est rouge dans la grille de RIG v2 (OPE_LISTE_ORDONNANCES.cs:1017-1022 ; la marque « Non_num » n'est relue
/// nulle part : elle ne bloque rien) -- en V3, « non numérisée » a la fin des precisions.
/// Le parametrage des copies (bouton de la recherche, OPE_RECHERCHE.cs:26 -> FORM_ORDOCOPIE) n'est pas un geste de cet ecran : c'est un
/// processus a part, PROC_ORDOCOPIE (PROC_ORDOCOPIE.cs:19-48), absent des codes releves au terrain (docs/reconstruction/operations-
/// terrain.md:43), qui change deux valeurs de PARAMETRAGE (le type de copie conforme et le type de papier) ; dans la V3, ces reglages du
/// greffe se modifient par l'ecran « Reglages du greffe » (Serveur/Socle/Greffes/EcritureReglage.cs).
/// </summary>
internal sealed class LecteurOrdonnancesASigner : IRechercheEcran
{
    /// <summary>Les criteres du descripteur (ModifierEnvois.cs), au mot pres : le type d'ordonnance (les cases de types de RIG v2,
    /// OPE_RECHERCHE.Designer.cs, une par groupe) et le role d'une ordonnance signee a rééditer.</summary>
    internal const string CritereType = "Type ordonnance", CritereReedition = "N° rôle d'une ordonnance à rééditer";

    /// <summary>Les saisies de la ligne (ModifierEnvois.cs, SaisiesDeLigne), au mot pres : les colonnes « Date de décision » et « LRAR » de RIG v2
    /// (OrdonnanceDataGridView.cs:84-100).</summary>
    internal const string DateDecision = "Date de décision", Lrar = "LRAR";

    internal const string IpEuropeenneNonSignable = "IP européenne : elle ne se signe pas dans cette liste";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereType, CritereReedition];

    public string Procedure => "PROC_ORDOSIGN";

    /// <summary>Les groupes du descripteur (ModifierEnvois.cs), au mot pres : les cases de la recherche de RIG v2.</summary>
    internal const string Op = "OP", OpPc = "OP (liée à une PC)", OpChangementJuge = "OP (changement de juge)", Prevention = "Prévention",
                          Ip = "IP", Jc = "JC", JugeRcs = "Juge RCS", InjonctionDca = "Injonction DCA", InjonctionRbe = "Injonction RBE",
                          JugeCommis = "Injonctions juge commis", Tresor = "Ordonnance Trésor";

    /// <summary>Les groupes dans l'ordre du descripteur (le rang de la requete).</summary>
    internal static readonly string[] Groupes = [Op, OpPc, OpChangementJuge, Prevention, Ip, Jc, JugeRcs, InjonctionDca, InjonctionRbe, JugeCommis, Tresor];

    /// <summary>Les bornes et codes affaire de la recherche (OPE_LISTE_ORDONNANCES.DoChargerDonnees, :136-174).</summary>
    internal sealed record Reglages(DateTime? DebutOp, DateTime? DebutIp, DateTime? DebutJc, DateTime? DebutPrv, DateTime? DebutIdca,
                                    DateTime? DebutIdbe, string? AffaireDca, string? AffaireRbe, string? AffaireChangementJuge, string AffairesJugeCommis)
    {
        /// <summary>« ,code,code, » : les codes affaire des ordonnances au Tresor (ORDOTPG_CODE_AFFAIRE et _JC) ; null sans aucun.</summary>
        public string? AffairesTresor { get; init; }

        /// <summary>La borne d'enrolement des ordonnances au Tresor (_ChargerTPG : celle du JC quand il signe, TpgOrdonnance.EstSignatureJugeCommissaire).</summary>
        public DateTime? DebutTresor { get; init; }
    }

    /// <summary>Une decision de la liste.</summary>
    internal sealed record Ordonnance(int Id, int IdInstance, string Role, string Nom, string Groupe, DateTime? Date, DateTime? Prevue,
                                      string Minute, string TypeDecision, string LibelleType, string SerieMinute, DateTime? Saisine, string? Verrou)
    {
        /// <summary>La decision a une piece en GED (VIDIGED_INDEX de la decision, decision.VidigedIndex) ; sans elle, RIG v2 met la ligne en
        /// rouge (OPE_LISTE_ORDONNANCES.cs:1017-1022), sans bloquer : la V3 le dit dans les precisions (« non numérisée »).</summary>
        public bool Numerisee { get; init; } = true;

        /// <summary>INSTN_IP_EUROPEENNE : RIG v2 peint la ligne en violet et fige sa case « Décision rendue » (OPE_LISTE_ORDONNANCES.cs:1028-1033).</summary>
        public bool IpEuropeenne { get; init; }

        public string CodeAffaire { get; init; } = "";

        /// <summary>La colonne LRAR se coche (OPE_LISTE_ORDONNANCES.cs:1608-1611) : une OP, liee ou non a une PC, de ces affaires.</summary>
        public bool AdmetLrar => Groupe is Op or OpPc && CodeAffaire is "IPCADSO" or "IPCAD" or "IPNAVSO";
    }

    // Le rang de la case qui charge la decision (null : aucune), dans l'ordre de precision de l'en-tete ; le groupe s'en deduit.
    // « <> @code » laisse de cote un code affaire NULL, comme le SQL de RIG v2 (« INSTN_CODE_AFFAIRE <> 'X' »).
    private const string Liste = """
        WITH signees AS (
            SELECT (SELECT TOP (1) x.Id FROM pcol.Decision AS x WHERE x.IdInstance = ds.IdInstance
                    AND x.DateDecision IS NOT NULL ORDER BY x.DateDecision DESC, x.Id DESC) AS ID
            FROM rcs.Demande AS s JOIN rcs.DemandeObjet AS ds ON ds.IdDemande = s.Id AND ds.IdInstance IS NOT NULL
            WHERE s.CodeFonction = 'ORDOSIGN' AND s.Etat = 'V' AND s.CreeLe >= @jour AND s.CreeLe < @lendemain)
        SELECT TOP (@plafond) o.*, v.NumeroDemande AS Verrou, COUNT(*) OVER () AS Total
        FROM (
            SELECT d.Id AS DCJDC_ID_DCJDC, d.DateDecision AS DCJDC_DATE, d.DatePrevue AS DCJDC_DATE_PREVUE, d.NumeroRepertoire AS DCJDC_NUM_REPERTOIRE, d.TypeDecision AS DCJDC_TYPE_DECISION,
                   td.Libelle AS R_TYPEDECISI_LIBELLE_ECRAN, td.SerieRepertoire AS R_TYPEDECISI_NUM_REPERTOIRE,
                   i.Id AS INSTN_ID_INSTN, i.NumeroRole AS INSTN_NUM_ROLE, i.NomCourant AS INSTN_NOM_COURANT, i.DateSaisine AS INSTN_DATE_SAISINE_GREFFE, i.TypeAffaire AS INSTN_CODE_AFFAIRE, CONVERT(bit, ISNULL(/*ipe*/, 0)) AS IpEuropeenne,
                   CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM v2.VIDIGED_INDEX AS gx WHERE gx.VGIDX_ID_DCJDC = d.Id) THEN 1 ELSE 0 END) AS Numerisee,
                   CASE
                     WHEN CHARINDEX(',' + i.TypeAffaire + ',', @cTresor) > 0
                          THEN CASE WHEN i.DateEnrolement >= @dTresor AND EXISTS (SELECT 1 FROM fac.LigneDemandeTresor AS lt JOIN fac.DemandeTresor AS dt ON dt.Id = lt.IdDemandeTresor
                                                                                  WHERE lt.IdDecision = d.Id AND (dt.Etat = 'E' OR @signees = 1)) THEN 10
                                    WHEN i.IdPrevention IS NOT NULL AND i.DateEnrolement >= @dPrv THEN 3 END
                     WHEN i.TypeInstance = 'RP' AND i.IdProcedure IS NULL AND i.IdPrevention IS NULL AND i.DateEnrolement >= @dIdca
                          AND i.TypeAffaire = @cDca AND (@cRbe IS NULL OR i.TypeAffaire <> @cRbe) THEN 7
                     WHEN i.TypeInstance = 'RP' AND i.IdProcedure IS NULL AND i.IdPrevention IS NULL AND i.DateEnrolement >= @dIdbe
                          AND i.TypeAffaire = @cRbe AND (@cDca IS NULL OR i.TypeAffaire <> @cDca) THEN 8
                     WHEN i.TypeInstance = 'RP' AND i.IdProcedure IS NOT NULL AND i.DateEnrolement >= @dOp
                          AND i.TypeAffaire = @cChj AND (@cDca IS NULL OR i.TypeAffaire <> @cDca)
                          AND (@cRbe IS NULL OR i.TypeAffaire <> @cRbe) THEN 2
                     WHEN i.IdProcedure IS NULL AND i.IdPrevention IS NULL AND i.DateEnrolement >= @dIdbe
                          AND CHARINDEX(',' + i.TypeAffaire + ',', @cJugeCommis) > 0 THEN 9
                     WHEN i.TypeInstance = 'RP' AND i.IdProcedure IS NOT NULL AND i.DateEnrolement >= @dOp
                          AND (@cDca IS NULL OR i.TypeAffaire <> @cDca) AND (@cRbe IS NULL OR i.TypeAffaire <> @cRbe)
                          AND (@cChj IS NULL OR i.TypeAffaire <> @cChj) THEN 1
                     WHEN i.TypeInstance = 'RP' AND i.IdProcedure IS NULL AND i.IdPrevention IS NULL AND i.DateEnrolement >= @dOp
                          AND (@cDca IS NULL OR i.TypeAffaire <> @cDca) AND (@cRbe IS NULL OR i.TypeAffaire <> @cRbe) THEN 0
                     WHEN i.IdPrevention IS NOT NULL AND i.DateEnrolement >= @dPrv THEN 3
                     WHEN i.TypeInstance = 'IP' AND i.IdProcedure IS NULL AND i.IdPrevention IS NULL AND i.DateEnrolement >= @dIp THEN 4
                     WHEN i.TypeInstance = 'JC' AND i.IdPrevention IS NULL AND i.DateEnrolement >= @dJc THEN 5
                     WHEN i.TypeInstance = 'RC' AND i.IdProcedure IS NULL AND i.DateEnrolement >= @dIp
                          AND NOT EXISTS (SELECT 1 FROM rcs.Relance AS rr WHERE rr.IdInstance = i.Id) THEN 6
                   END AS Rang
            FROM pcol.Decision AS d
            JOIN pcol.Instance AS i ON i.Id = d.IdInstance
            LEFT JOIN pcol.TypeDecision AS td ON td.Code = d.TypeDecision
            WHERE (d.DateDecision IS NULL OR (d.DateDecision >= @jour AND d.DateDecision < @lendemain) OR d.Id IN (SELECT ID FROM signees)) /*id*/
        ) AS o
        OUTER APPLY (SELECT TOP (1) dm.NumeroDemande FROM rcs.Demande AS dm
                     JOIN rcs.DemandeObjet AS dd ON dd.IdDemande = dm.Id
                     WHERE dd.IdInstance = o.INSTN_ID_INSTN
                       AND (dm.EstEnCours = 1 OR dm.Etat IN ('W', 'I', 'N'))
                     ORDER BY dm.Id) AS v
        WHERE o.Rang IS NOT NULL
        ORDER BY o.Rang, o.DCJDC_DATE_PREVUE, o.INSTN_NUM_ROLE, o.DCJDC_ID_DCJDC
        """;

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var reglages = await ReglagesAsync((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p), ct);
        var (ordonnances, total) = await OrdonnancesAsync((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p), reglages, aujourdhui, plafond, null, ct);
        var lignes = new List<LigneLue>();
        foreach (var o in ordonnances)
        {
            // Le motif du verrou, au message de RIG v2 (une instance verrouillee est rare : une lecture de plus, la meme que le geste).
            var motif = o.Verrou is null ? null
                : await VerrouDemandeV2.MotifAsync(baseGreffe, null, "Instance", DemandesRcs.Instance,
                                                   o.IdInstance.ToString(CultureInfo.InvariantCulture), ct);
            lignes.Add(Ligne(o, motif));
        }
        return new LignesLues(lignes, total);
    }

    /// <summary>1900-01-01 : la borne « toujours » des ordonnances signees (les parametres de date de la requete sont des datetime).</summary>
    private static readonly DateTime? Jadis = new DateTime(1900, 1, 1);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        // « Type ordonnance » : les groupes dont le nom le contient (« Injonction » : DCA, RBE et juge commis ; « OP » : les trois OP), comme
        // les cases cochees de RIG v2 ne chargent que leurs types.
        var type = recherche.Critere(CritereType)?.Trim();
        bool DuType(LigneLue l) => type is null || l.Groupe.Contains(type, StringComparison.OrdinalIgnoreCase);
        if (recherche.Critere(CritereReedition) is not { } role)
        {
            var toutes = await LireAsync(baseGreffe, aujourdhui, plafond, ct);
            var texte = recherche.Texte?.Trim() ?? "";
            if (texte.Length == 0 && type is null) return toutes;
            var retenues = toutes.Lignes.Where(l => DuType(l) && (l.Nom.Contains(texte, StringComparison.OrdinalIgnoreCase)
                                                                  || l.Precisions.Contains(texte, StringComparison.OrdinalIgnoreCase))).ToList();
            return new LignesLues(retenues, retenues.Count);
        }
        var reglages = await ReglagesAsync((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p), ct);
        var (ordonnances, total) = await OrdonnancesAsync((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p), reglages, aujourdhui, plafond, null, ct,
                                                          signees: true, role: role);
        var lignes = ordonnances.Select(o => Ligne(o, null)).ToList();
        if (type is null) return new LignesLues(lignes, total);
        var duType = lignes.Where(DuType).ToList();
        return new LignesLues(duType, duType.Count);
    }

    private static LigneLue Ligne(Ordonnance o, string? motif)
    {
        var etat = o.Verrou is not null ? "EnAttente" : o.Date is null ? "AFaire" : "Validee";
        var precisions = FormeLigne.Joindre($"Rôle {o.Role}", o.LibelleType.Length > 0 ? o.LibelleType : o.TypeDecision,
            o.Date is { } d ? $"signée le {FormeLigne.Date(d)}" : o.Prevue is { } p ? $"prévue le {FormeLigne.Date(p)}" : "date prévue non renseignée",
            o.Minute.Length > 0 ? $"minute {o.Minute}" : null, motif, o.Numerisee ? null : "non numérisée");
        return new LigneLue(o.Nom.Length > 0 ? o.Nom : o.Role, precisions, o.Groupe, etat, [])
        {
            Id = o.Id.ToString(CultureInfo.InvariantCulture),
            Erreur = etat == "AFaire" && o.IpEuropeenne ? IpEuropeenneNonSignable : null,
            Saisies = Saisies(o, etat),
        };
    }

    /// <summary>Ce que l'agent saisit sur la ligne : la date de la decision, pre-remplie par la date prevue (vide sans elle : le jour quand la ligne
    /// se coche, OPE_LISTE_ORDONNANCES.cs:1000-1005, :1671-1674), et la case LRAR des seules lignes qui l'admettent. Une ordonnance signee ou tenue
    /// par une demande ne se saisit pas (DATE_DJ en lecture seule).</summary>
    private static Dictionary<string, string> Saisies(Ordonnance o, string etat)
    {
        if (etat != "AFaire" || o.IpEuropeenne) return [];
        var saisies = new Dictionary<string, string> { [DateDecision] = o.Prevue?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "" };
        if (o.AdmetLrar) saisies[Lrar] = "";
        return saisies;
    }

    /// <summary>Les bornes et codes affaire de la recherche, lus comme RIG v2 (en tete) : <paramref name="lire"/> execute un SELECT
    /// (celui du lecteur ou celui du geste, dans sa transaction).</summary>
    internal static async Task<Reglages> ReglagesAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        await using (var r = await lire("SELECT Code, Valeur FROM soc.Reglage WHERE Code LIKE 'ORDOSIGN[_]DATE[_]DEBUT[_]%' OR Code IN ('CHJCM_CODE_AFFAIRE', 'ORDOTPG_CODE_AFFAIRE', 'ORDOTPG_CODE_AFFAIRE_JC', 'ORDOTPG_TYPE_INSTN')", []))
            while (await r.ReadAsync(ct)) valeurs[FormeLigne.Texte(r, "Code")] = FormeLigne.Texte(r, "Valeur");
        DateTime? Date(string code) => valeurs.TryGetValue(code, out var v)
            && DateTime.TryParse(v, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var d) ? d.Date : null;
        string? Texte(string code) => valeurs.TryGetValue(code, out var v) && v.Length > 0 && !string.Equals(v, "NULL", StringComparison.Ordinal) ? v : null;

        // Les codes affaire des natures de diligence (NatureDiligence.GetParametreValeur(CodeAffaire, CritereMetier)) : SDCA, SDBE, et
        // celles du groupe JugeCommis. Une base sans ces tables (un banc) n'en a aucun.
        string? dca = null, rbe = null;
        var jugeCommis = new List<string>();
        bool existe;
        await using (var r = await lire("SELECT CONVERT(bit, CASE WHEN OBJECT_ID(N'rcs.ReglageDiligence') IS NOT NULL AND OBJECT_ID(N'rcs.NatureDiligence') IS NOT NULL AND OBJECT_ID(N'rcs.GroupeDiligence') IS NOT NULL THEN 1 ELSE 0 END)", []))
            existe = await r.ReadAsync(ct) && r.GetBoolean(0);
        if (existe)
        {
            await using var r = await lire("""
                SELECT p.NatureDiligence, p.Valeur,
                       CONVERT(bit, CASE WHEN g.Code = 'JugeCommis' THEN 1 ELSE 0 END) AS JugeCommis
                FROM rcs.ReglageDiligence AS p
                LEFT JOIN rcs.NatureDiligence AS n ON n.Code = p.NatureDiligence
                LEFT JOIN rcs.GroupeDiligence AS g ON g.Code = n.GroupeDiligence
                WHERE p.Niveau = 'Nature' AND p.TypeParametre = 'CritereMetier' AND p.Nom = 'CodeAffaire' AND p.Valeur <> ''
                ORDER BY p.Id
                """, []);
            while (await r.ReadAsync(ct))
            {
                var nature = FormeLigne.Texte(r, "NatureDiligence");
                var code = FormeLigne.Texte(r, "Valeur");
                if (nature == "SDCA") dca ??= code;
                if (nature == "SDBE") rbe ??= code;
                if (r["JugeCommis"] is true && !jugeCommis.Contains(code)) jugeCommis.Add(code);
            }
        }
        var tresor = new[] { Texte("ORDOTPG_CODE_AFFAIRE"), Texte("ORDOTPG_CODE_AFFAIRE_JC") }.OfType<string>().ToArray();
        var signeParJc = !valeurs.TryGetValue("ORDOTPG_TYPE_INSTN", out var signataire) || signataire.Length > 0 && signataire != "OP";
        return new Reglages(Date("ORDOSIGN_DATE_DEBUT_OP"), Date("ORDOSIGN_DATE_DEBUT_IP"), Date("ORDOSIGN_DATE_DEBUT_JC"),
            Date("ORDOSIGN_DATE_DEBUT_PRV"), Date("ORDOSIGN_DATE_DEBUT_IDCA"), Date("ORDOSIGN_DATE_DEBUT_IDBE"), dca, rbe,
            Texte("CHJCM_CODE_AFFAIRE"), jugeCommis.Count == 0 ? "" : "," + string.Join(",", jugeCommis) + ",")
        {
            AffairesTresor = tresor.Length == 0 ? null : "," + string.Join(",", tresor) + ",",
            DebutTresor = Date(signeParJc ? "ORDOSIGN_DATE_DEBUT_JC" : "ORDOSIGN_DATE_DEBUT_OP"),
        };
    }

    /// <summary>Les decisions de la liste (toutes, ou la seule <paramref name="id"/>), et leur nombre.</summary>
    internal static async Task<(List<Ordonnance> Lignes, int Total)> OrdonnancesAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire,
        Reglages reglages, DateTime aujourdhui, int plafond, int? id, CancellationToken ct, bool signees = false, string? role = null)
    {
        // Les ordonnances SIGNEES (la reedition, _ChargerInstanceDejaSigne, :813-818) : la date renseignee, quel que soit le jour, et
        // aucune borne de date d'enrolement (RIG v2 ne les applique pas a la reedition) -- les codes affaire rangent encore le groupe.
        if (signees)
            reglages = reglages with
            {
                DebutOp = Jadis, DebutIp = Jadis, DebutJc = Jadis, DebutPrv = Jadis, DebutIdca = Jadis, DebutIdbe = Jadis, DebutTresor = Jadis,
            };
        static object Valeur(object? v) => v ?? DBNull.Value;
        var parametres = new List<SqlParameter>
        {
            new("@plafond", plafond), new("@jour", aujourdhui.Date), new("@lendemain", aujourdhui.Date.AddDays(1)),
            new("@dOp", Valeur(reglages.DebutOp)), new("@dIp", Valeur(reglages.DebutIp)), new("@dJc", Valeur(reglages.DebutJc)),
            new("@dPrv", Valeur(reglages.DebutPrv)), new("@dIdca", Valeur(reglages.DebutIdca)), new("@dIdbe", Valeur(reglages.DebutIdbe)),
            new("@cDca", Valeur(reglages.AffaireDca)), new("@cRbe", Valeur(reglages.AffaireRbe)),
            new("@cChj", Valeur(reglages.AffaireChangementJuge)), new("@cJugeCommis", reglages.AffairesJugeCommis),
            new("@cTresor", Valeur(reglages.AffairesTresor)), new("@dTresor", Valeur(reglages.DebutTresor)), new("@signees", signees ? 1 : 0),
        };
        // Les types des parametres nuls : datetime et varchar, pour que « >= @d » et « = @c » se comparent comme les colonnes.
        foreach (var p in parametres.Where(p => p.Value is DBNull))
            p.SqlDbType = p.ParameterName.StartsWith("@d", StringComparison.Ordinal) ? System.Data.SqlDbType.DateTime : System.Data.SqlDbType.VarChar;
        bool europeenne;
        // Une base sans la colonne (un banc) n'a pas d'IP europeenne.
        await using (var colonne = await lire("SELECT COL_LENGTH('pcol.Instance', 'EstInjonctionEuropeenne')", []))
            europeenne = await colonne.ReadAsync(ct) && !colonne.IsDBNull(0);
        var sql = Liste.Replace("/*ipe*/", europeenne ? "i.EstInjonctionEuropeenne" : "NULL", StringComparison.Ordinal);
        if (signees)
        {
            sql = sql.Replace("WHERE (d.DateDecision IS NULL OR (d.DateDecision >= @jour AND d.DateDecision < @lendemain) OR d.Id IN (SELECT ID FROM signees)) /*id*/",
                              "WHERE d.DateDecision IS NOT NULL" + (role is null ? "" : " AND i.NumeroRole = @role") + " /*id*/", StringComparison.Ordinal);
            if (role is not null) parametres.Add(new SqlParameter("@role", role));
        }
        if (id is { } un)
        {
            sql = sql.Replace("/*id*/", "AND d.Id = @id", StringComparison.Ordinal);
            parametres.Add(new SqlParameter("@id", un));
        }
        var lignes = new List<Ordonnance>();
        var total = 0;
        await using var r = await lire(sql, [.. parametres]);
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
            lignes.Add(new Ordonnance(Convert.ToInt32(r["DCJDC_ID_DCJDC"], CultureInfo.InvariantCulture),
                Convert.ToInt32(r["INSTN_ID_INSTN"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "INSTN_NUM_ROLE"),
                FormeLigne.Texte(r, "INSTN_NOM_COURANT"), Groupes[Convert.ToInt32(r["Rang"], CultureInfo.InvariantCulture)],
                FormeLigne.DateDe(r, "DCJDC_DATE"), FormeLigne.DateDe(r, "DCJDC_DATE_PREVUE"), FormeLigne.Texte(r, "DCJDC_NUM_REPERTOIRE"),
                FormeLigne.Texte(r, "DCJDC_TYPE_DECISION"), FormeLigne.Texte(r, "R_TYPEDECISI_LIBELLE_ECRAN"),
                FormeLigne.Texte(r, "R_TYPEDECISI_NUM_REPERTOIRE"), FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE"),
                r["Verrou"] is DBNull ? null : FormeLigne.Texte(r, "Verrou"))
            {
                Numerisee = r["Numerisee"] is true, IpEuropeenne = r["IpEuropeenne"] is true, CodeAffaire = FormeLigne.Texte(r, "INSTN_CODE_AFFAIRE").Trim(),
            });
        }
        return (lignes, total);
    }
}
