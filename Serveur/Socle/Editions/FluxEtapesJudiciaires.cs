using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES ETAPES COMMUNES DES PROCESSUS D'EDITION JUDICIAIRES DE RIG v2 (EDIT_EPI, EDIT_INS, EDIT_EP, EDIT_EPRI : lot 10 du plan-e9308773, 19/12/2026),
/// extraites de la base V3. RIG v2 les ecrit par son moteur C++ (MoteurCPP.GenererFichierDonneesLot2 : le processus rejoue en mode edition) ; chaque
/// etape, operation et ULT est definie dans M_ETAPE / M_OPERATION / M_ULT de la base du greffe (relues dans RIG_DEV le 19/12/2026, les memes pour
/// les quatre processus). Ce que ce fichier en refait, et comment :
///   - les entites : la tete de branche d'un code de sequenceur (GetTeteDeBranche « 2J » instance, « 2V » evenement, « 2P » procedure collective,
///     « 2R » prevention) est la premiere valeur de DOSSIER_DEMANDE pour ce code ; une operation portee par un sequenceur (ULT T4) est ecrite une
///     fois par ligne trouvee, et pas du tout sans ligne ; une operation chargee par script (ChargerStructure) est ecrite une fois, vide au besoin ;
///   - les ULT : A1 = la colonne (date « jj/mm/aaaa », booleen « 1 »/« 0 », texte tel quel, espaces compris) ; E4 = le libelle d'edition du code
///     dans sa table de reference (7CDD : R_*_DEVELOPPE_EDIT, 7CDA : R_*_ABREGE_EDIT, 7CDE : R_*_EXHAUSTIF_EDIT) ; EV = le script porte ligne a
///     ligne (ses requetes SQL reprises telles quelles sur le schema v2 de la base V3) ; FORMATADR = l'adresse au gabarit de l'ULT, une ligne ou
///     plusieurs separees par « ;cr;;lf; » ; une ULT que sa macro rend conditionnelle (« Gestion Affichage PP-PM ») n'est pas ecrite ;
///   - les ULT ecrites : celles que les modeles repris lisent (FluxModelesHtml.Repris), plus l'identifiant de chaque operation.
/// Une adresse est celle de la base V3 (rec.Adresse, memes identifiants que l'ADRESSE_BASE de RIG v2), une entreprise rec.Entreprise.
/// </summary>
internal sealed class ExtractionJudiciaire
{
    private readonly SqlConnection _cn;
    private readonly CancellationToken _ct;
    private readonly Dictionary<string, List<string>> _dossier;
    private readonly Dictionary<(string Table, string Prefixe, string Colonne, string Code), string> _references = [];
    private string? _codeGreffe;

    private ExtractionJudiciaire(SqlConnection cn, MoteurModelesHtml.Edition e, string libelle, DateTime maintenant, Dictionary<string, List<string>> dossier,
                                 string codeDestination, string valeurDestination, string modeEnvoi, CancellationToken ct)
    {
        _cn = cn;
        _ct = ct;
        _dossier = dossier;
        Edition = e;
        Maintenant = maintenant;
        CodeDestination = codeDestination;
        ValeurDestination = valeurDestination;
        ModeEnvoi = modeEnvoi;
        Flux = new FluxXml(libelle);
    }

    public MoteurModelesHtml.Edition Edition { get; }
    public FluxXml Flux { get; }

    /// <summary>Le XML extrait, comme le moteur C++ l'ecrit : un retour chariot d'une valeur devient « ;cr; », un saut de ligne « ;lf; » (une
    /// adresse du tribunal « Place Firmin Gautier;cr;;lf;CS 90150 » dans le XML de RIG v2, sur deux lignes dans PARAM_EDITIONS).</summary>
    public XmlDocument Document
    {
        get
        {
            foreach (XmlAttribute a in Flux.Document.SelectNodes("//ULT/@VALEUR")!.Cast<XmlAttribute>())
                if (a.Value.AsSpan().IndexOfAny('\r', '\n') >= 0) a.Value = a.Value.Replace("\r", ";cr;", StringComparison.Ordinal).Replace("\n", ";lf;", StringComparison.Ordinal);
            return Flux.Document;
        }
    }

    /// <summary>Le moment de l'extraction : la date du jour des ULT « Date en Clair » (DATECLAIR sans valeur).</summary>
    public DateTime Maintenant { get; }

    /// <summary>DMNED_CODE_ENTITE_DESTINATAIRE / DMNED_VALEUR_ID_DESTINATAIRE : GetParametreEdition("CODE_ENTITE_DESTINATION" / "VALEUR_...").</summary>
    public string CodeDestination { get; }
    public string ValeurDestination { get; }

    /// <summary>GetParametreEdition("MODE_ENVOI") : le parametre MODE_ENVOI de la demande d'edition.</summary>
    public string ModeEnvoi { get; }

    /// <summary>L'extraction de l'edition <paramref name="e"/> : sa demande d'edition relue dans la base V3 (destinataire, parametres).</summary>
    public static async Task<ExtractionJudiciaire> OuvrirAsync(SqlConnection cn, MoteurModelesHtml.Edition e, string libelle, DateTime maintenant, CancellationToken ct)
    {
        var dossier = await FluxModelesHtml.DossierDemandeAsync(cn, e.IdDemande, ct);
        var de = await FluxModelesHtml.LigneAsync(cn, """
            SELECT ISNULL(DMNED_CODE_ENTITE_DESTINATAIRE, '') AS Code, ISNULL(DMNED_VALEUR_ID_DESTINATAIRE, '') AS Valeur FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id
            """, ct, ("@id", e.Id));
        var liste = MoteurModelesHtml.ListeParametres(e.Liste);
        return new ExtractionJudiciaire(cn, e, libelle, maintenant, dossier, FluxModelesHtml.Texte(de?["Code"]).Trim(), FluxModelesHtml.Texte(de?["Valeur"]).Trim(),
                                        liste.GetValueOrDefault("MODE_ENVOI", "").Trim(), ct);
    }

    // ------------------------------------------------------------------------------------------------------------- ENTITES

    /// <summary>GetTeteDeBranche(code) : la premiere valeur de DOSSIER_DEMANDE pour ce code de sequenceur, en entier.</summary>
    public int? Tete(string code) => _dossier.TryGetValue(code, out var l) && int.TryParse(l[0], out var id) ? id : null;

    /// <summary>L'evenement de la demande : celui dont l'edition est la source (EVT_PROC, EVNPR_NUMERO_SOURCE), sinon la tete de branche 2V. Deux
    /// feuilles d'une meme demande ont chacune leur evenement en source ; DOSSIER_DEMANDE n'en garde qu'un (lot 1 : demande 7036610 de RIG_DEV, 2V = 1718563, l'edition 4435248 imprime l'evenement 1718564).</summary>
    public async Task<int?> EvenementAsync()
    {
        if (Edition.EntiteSource.Equals("EVT_PROC", StringComparison.OrdinalIgnoreCase) && Edition.IdSource.Length > 0
            && await Scalaire("SELECT EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_NUMERO_SOURCE = @s", ("@s", Edition.IdSource)) is int id)
            return id;
        return Tete("2V");
    }

    // ------------------------------------------------------------------------------------------------------------- OUTILS

    private async Task<object?> Scalaire(string sql, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, _cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        var v = await cmd.ExecuteScalarAsync(_ct);
        return v is DBNull ? null : v;
    }

    private Task<Dictionary<string, object?>?> Ligne(string sql, params (string Nom, object Valeur)[] p) => FluxModelesHtml.LigneAsync(_cn, sql, _ct, p);

    private async Task<List<Dictionary<string, object?>>> Lignes(string sql, params (string Nom, object Valeur)[] p)
    {
        var lignes = new List<Dictionary<string, object?>>();
        await using var cmd = new SqlCommand(sql, _cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await using var r = await cmd.ExecuteReaderAsync(_ct);
        while (await r.ReadAsync(_ct))
        {
            var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            lignes.Add(ligne);
        }
        return lignes;
    }

    private static string T(Dictionary<string, object?>? ligne, string colonne) => ligne is null ? "" : FluxModelesHtml.Texte(ligne.GetValueOrDefault(colonne));

    /// <summary>Une ULT E4 : le libelle d'edition du code <paramref name="code"/> dans sa table de reference (7CDD developpe, 7CDA abrege, 7CDE
    /// exhaustif) ; vide si le code est vide ou inconnu.</summary>
    public async Task<string> Reference(string table, string prefixe, string code, string colonne = "DEVELOPPE_EDIT")
    {
        code = code.Trim();
        if (code.Length == 0) return "";
        if (_references.TryGetValue((table, prefixe, colonne, code), out var v)) return v;
        return _references[(table, prefixe, colonne, code)] = await FluxModelesHtml.DeveloppeAsync(_cn, table, prefixe, code, _ct, colonne);
    }

    /// <summary>L'ULT DATECLAIR (« D MMMM YYYY ») : la date en toutes lettres, « 22 novembre 2026 ».</summary>
    public static string DateClaire(DateTime d) => d.ToString("d MMMM yyyy", FluxModelesHtml.Fr);

    /// <summary>« 421654377 » → « 421 654 377 » (Mid(s,1,3) &amp; " " &amp; Mid(s,4,3) &amp; " " &amp; Mid(s,7,3) des scripts de RIG v2).</summary>
    public static string Siren(string s) => Mid(s, 1, 3) + " " + Mid(s, 4, 3) + " " + Mid(s, 7, 3);

    private static string Mid(string s, int debut, int longueur) => debut - 1 >= s.Length ? "" : s.Substring(debut - 1, Math.Min(longueur, s.Length - debut + 1));

    /// <summary>L'ULT FORMATADR sur plusieurs lignes (gabarit « [PRE_ADRESSE] / [NUM_VOIE] [COMPLEMENT_NO] [TYPE_VOIE] [NOM_VOIE] / [SUITE_ADRESSE] /
    /// [BOITE_POSTALE] / [CODE_POSTAL] [LOCALITE_POSTALE] [CEDEX] [DIVISION_TERRIT] / [PAYS] ») : les lignes non vides separees par « ;cr;;lf; ».</summary>
    public async Task<string> AdresseLignes(object? idAdresse)
    {
        if (idAdresse is not int id) return "";
        var a = await Ligne("""
            SELECT PreAdresse, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, SuiteAdresse, BoitePostale, CodePostal, Localite, Cedex,
                   DivisionTerritoriale, Pays
            FROM rec.Adresse WHERE Id = @id
            """, ("@id", id));
        if (a is null) return "";
        static string Joindre(params string[] p) => string.Join(" ", p.Select(x => x.Trim()).Where(x => x.Length > 0));
        var pays = T(a, "Pays").Trim();
        string[] lignes =
        [
            Joindre(T(a, "PreAdresse")),
            Joindre(T(a, "NumeroVoie"), T(a, "ComplementNumero"), await Reference("TYPE_VOIE", "TYPEVOIE", T(a, "TypeVoie")), T(a, "NomVoie")),
            Joindre(T(a, "SuiteAdresse")),
            Joindre(T(a, "BoitePostale")),
            Joindre(T(a, "CodePostal"), T(a, "Localite"), T(a, "Cedex"), T(a, "DivisionTerritoriale")),
            pays is "" or "FRA" ? "" : await Reference("PAYS", "PAYS", pays),
        ];
        return string.Join(";cr;;lf;", lignes.Where(l => l.Length > 0));
    }

    /// <summary>L'ULT FORMATADR sur une ligne (« Adresse Ligne »).</summary>
    public Task<string> AdresseLigne(object? idAdresse) => idAdresse is int id ? FluxModelesHtml.AdresseLigneAsync(_cn, id, _ct) : Task.FromResult("");

    /// <summary>« civilité » d'une partie ou d'un mandataire : le code, vide pour ND et PM.</summary>
    private static string CiviliteSansPm(string c) => c is "ND" or "PM" ? "" : c;

    private async Task<string> CodeGreffeAsync() => _codeGreffe ??= await GreffeEditions.CodeGreffeAsync(_cn, _ct);

    // ------------------------------------------------------------------------------------------------------------- INFO GENERAL SUR LA DEMANDE

    /// <summary>Etape « Info general sur la demande » (GLOBAL2) : la demande, le greffe (PARAM_EDITIONS, CODE_GREFFE, TYPE_GREFFE).</summary>
    public async Task InfoGeneraleAsync()
    {
        var op = Flux.Etape("Info general sur la demande").Operation("Info general sur la demande");
        var demande = Edition.IdDemande is { } d ? await Ligne("SELECT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", d)) : null;
        op.Ult("Numero Demande", T(demande, "DMND_NUM_DEMANDE"));
        op.Ult("Date en Clair", DateClaire(Maintenant));
        var p = await Ligne("""
            SELECT TOP (1) PRMED_ADRESSE_ENTETE1, PRMED_ADRESSE_ENTETE2, PRMED_TELEPHONE, PRMED_TELECOPIE, PRMED_ADRESSE_TRIBUNAL, PRMED_ADRESSE_MIN
            FROM v2.PARAM_EDITIONS
            """);
        op.Ult("Adresse1", T(p, "PRMED_ADRESSE_ENTETE1")).Ult("Adresse2", T(p, "PRMED_ADRESSE_ENTETE2")).Ult("Telephone", T(p, "PRMED_TELEPHONE"))
          .Ult("Telecopie", T(p, "PRMED_TELECOPIE")).Ult("Adresse Tribunal", T(p, "PRMED_ADRESSE_TRIBUNAL"))
          .Ult("Nom et adresse greffe multiligne", T(p, "PRMED_ADRESSE_MIN"));

        // ULT_TMC_GTMC (Bin Ult Dot Net\ULT_STHEVENON_NET) : le type du greffe ou du tribunal (TYPE_GREFFE du greffe), en majuscules, tel quel
        // (« MinusculeSaufP ») ou en minuscules avec « economique » accentue.
        var code = await CodeGreffeAsync();
        var g = await Ligne("""
            SELECT g.R_CODEGREFFE_SUITE_ADRESSE, g.R_CODEGREFFE_NUM_VOIE, g.R_CODEGREFFE_COMPLEMENT_NO, g.R_CODEGREFFE_TYPE_VOIE, g.R_CODEGREFFE_NOM_VOIE,
                   g.R_CODEGREFFE_BOITE_POSTALE, g.R_CODEGREFFE_CODE_POSTAL, g.R_CODEGREFFE_LOCALITE_POSTALE, g.R_CODEGREFFE_CEDEX,
                   g.R_CODEGREFFE_LIGNE1_PIED_PAGE_DENOMINATION, g.R_CODEGREFFE_LIGNE2_PIED_PAGE_NOM_RCS_NUM_SIREN,
                   g.R_CODEGREFFE_LIGNE3_PIED_PAGE_TELEPHONE_SITE_INFOGREFFE, g.R_CODEGREFFE_VILLE,
                   t.R_TYPEGREFFE_NOM_GREFFE_MIN, t.R_TYPEGREFFE_NOM_GREFFE_MAJ, t.R_TYPEGREFFE_NOM_TRIBUNAL_MIN, t.R_TYPEGREFFE_NOM_TRIBUNAL_MAJ
            FROM v2.CODE_GREFFE AS g LEFT JOIN v2.TYPE_GREFFE AS t ON t.R_TYPEGREFFE_VALEUR = g.R_CODEGREFFE_TYPE_GREFFE
            WHERE g.R_CODEGREFFE_VALEUR = @c
            """, ("@c", code));
        static string Min(string s) => s.ToLower(FluxModelesHtml.Fr).Replace("economique", "économique", StringComparison.Ordinal);
        op.Ult("GTMC majuscule", T(g, "R_TYPEGREFFE_NOM_GREFFE_MAJ")).Ult("GTMC minuscule sauf premiere lettre", T(g, "R_TYPEGREFFE_NOM_GREFFE_MIN"))
          .Ult("GTMC minuscule", Min(T(g, "R_TYPEGREFFE_NOM_GREFFE_MIN"))).Ult("TMC majuscule", T(g, "R_TYPEGREFFE_NOM_TRIBUNAL_MAJ"))
          .Ult("TMC minuscule sauf premiere lettre", T(g, "R_TYPEGREFFE_NOM_TRIBUNAL_MIN")).Ult("TMC minuscule", Min(T(g, "R_TYPEGREFFE_NOM_TRIBUNAL_MIN")));

        // ULT_ADREXPPLI : l'adresse d'expediteur de la plieuse, « suite|numero complement type voie BP n|code postal localite Cedex n ».
        string Champ(string c, string avant = "", string apres = " ") => g is null || g.GetValueOrDefault(c) is null ? "" : avant + T(g, c) + apres;
        var expediteur = g is null ? "" : Champ("R_CODEGREFFE_SUITE_ADRESSE", "", "|") + Champ("R_CODEGREFFE_NUM_VOIE") + Champ("R_CODEGREFFE_COMPLEMENT_NO")
            + Champ("R_CODEGREFFE_TYPE_VOIE") + Champ("R_CODEGREFFE_NOM_VOIE") + Champ("R_CODEGREFFE_BOITE_POSTALE", "BP ", "") + "|"
            + Champ("R_CODEGREFFE_CODE_POSTAL", "", "") + " " + Champ("R_CODEGREFFE_LOCALITE_POSTALE", "", "") + " " + Champ("R_CODEGREFFE_CEDEX", "Cedex ", "");
        op.Ult("Adresse expediteur plieuse", expediteur.Trim());

        // ULT_PIEDPAGJUD : les trois lignes de pied de page du greffe separees par « | », sinon l'en-tete 2 de PARAM_EDITIONS.
        var pied = string.Join("|", new[] { "R_CODEGREFFE_LIGNE1_PIED_PAGE_DENOMINATION", "R_CODEGREFFE_LIGNE2_PIED_PAGE_NOM_RCS_NUM_SIREN",
                                            "R_CODEGREFFE_LIGNE3_PIED_PAGE_TELEPHONE_SITE_INFOGREFFE" }.Select(c => T(g, c)).Where(x => x.Length > 0));
        if (g is not null && pied.Trim().Length == 0) pied = T(p, "PRMED_ADRESSE_ENTETE2");
        op.Ult("Pied de page", g is null ? "" : pied.Trim());

        // ULT_NOTIFPCEXT : pour un etablissement exterieur destinataire, la mention de la notification par voie electronique si son greffe la recoit.
        var notification = "";
        if (CodeDestination == "ETSEXT" && ValeurDestination.Length > 0
            && await Scalaire("SELECT R_CODEGREFFE_EDI_NOTIF_PC FROM v2.CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = @c", ("@c", ValeurDestination)) is true)
            notification = "ATTENTION : cette notification a été transmise par voie électronique.";
        op.Ult("Texte notification HR papier ou EDI", notification);
    }

    // ------------------------------------------------------------------------------------------------------------- INSTANCE

    /// <summary>Etape « Instance » (INS2), operation « Instance » : l'instance de la tete de branche 2J ; rien sans elle.</summary>
    public async Task InstanceAsync(int? idInstance, bool ecriteSansInstance = false)
    {
        var etape = Flux.Etape("Instance");
        if (idInstance is not int id)
        {
            // EDIT_EP : l'operation « Instance » (ID_INSTN, chargee par script) est ecrite sans instance ; « Date Decision » y prend alors la
            // derniere date prevue des decisions des instances de la PC (script « Date Decision », branche GetTeteDeBranche("2P")).
            if (ecriteSansInstance)
                etape.Operation("Instance").Ult("ID_INSTN : ID instance", "").Ult("n° de rôle", "").Ult("Num role", "").Ult("nom courant du dossier", "")
                    .Ult("Date Decision", Tete("2P") is int pc ? FluxModelesHtml.Texte(await Scalaire("""
                        SELECT MAX(d.DCJDC_DATE_PREVUE) FROM v2.DECISION_JUDICIAIRE AS d INNER JOIN v2.INSTANCE AS i ON d.DCJDC_ID_INSTN = i.INSTN_ID_INSTN WHERE i.INSTN_ID_PRCLL = @p
                        """, ("@p", pc))) : "");
            return;
        }
        var i = await Ligne("""
            SELECT INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_NATURE_AFFAIRE, INSTN_CODE_ACTE_PROCE, INSTN_ID_PRCLL, INSTN_ID_PREVE, INSTN_PREMIERE_AUDIENCE,
                   INSTN_CODE_AFFAIRE, INSTN_TEXTE_ACTE
            FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id
            """, ("@id", id));
        if (i is null) return;
        var op = etape.Operation("Instance");
        op.Ult("2J - INSTANCE", id.ToString(CultureInfo.InvariantCulture)).Ult("n° de rôle", T(i, "INSTN_NUM_ROLE")).Ult("Num role", T(i, "INSTN_NUM_ROLE"))
          .Ult("nom courant du dossier", T(i, "INSTN_NOM_COURANT"))
          .Ult("nature affaire dev", await Reference("NATURE_AFFAIRE", "NATUREAFFA", T(i, "INSTN_NATURE_AFFAIRE")))
          .Ult("code acte introductif dev", await Reference("CODE_ACTE_PROCE", "CODEACTEPR", T(i, "INSTN_CODE_ACTE_PROCE")))
          .Ult("date première audience", T(i, "INSTN_PREMIERE_AUDIENCE"));
        op.Ult("ModeEnvoi", FluxModelesHtml.Texte(await Scalaire("SELECT R_MODEENVOI_DEVELOPPE_EDIT FROM v2.MODE_ENVOI WHERE R_MODEENVOI_VALEUR = @m",
                                                                  ("@m", ModeEnvoi.Length > 0 ? ModeEnvoi : "LS"))));

        // Les audiences de l'instance (scripts « audience future », « audience future sans le jour », « audience future jour mois », « 1re audience »).
        const string jours = """
            CASE DATENAME(WEEKDAY, CONVERT(datetime, AUDNC_DATE, 103)) WHEN 'Sunday' THEN 'Dimanche' WHEN 'Monday' THEN 'Lundi' WHEN 'Tuesday' THEN 'Mardi'
                 WHEN 'Wednesday' THEN 'Mercredi' WHEN 'Thursday' THEN 'Jeudi' WHEN 'Friday' THEN 'Vendredi' WHEN 'Saturday' THEN 'Samedi' END
            """;
        const string heure = "CASE WHEN APPAF_HEURE_APPEL IS NULL OR APPAF_HEURE_APPEL = '' THEN REPLACE(AUDNC_HEURE, ':', 'h') ELSE REPLACE(APPAF_HEURE_APPEL, ':', 'h') END";
        const string derniere = """
             FROM v2.APPEL_AFFAIRE INNER JOIN v2.AUDIENCE_CABINET ON APPAF_ID_ADNC = AUDNC_ID_ADNC LEFT OUTER JOIN v2.CHAMBRE ON AUDNC_CHAMBRE = R_CHAMBRE_VALEUR
             LEFT OUTER JOIN v2.JUGE ON AUDNC_ID_JUG = JUG_ID_JUG WHERE APPAF_ID_INSTN = @i ORDER BY AUDNC_DATE DESC, AUDNC_HEURE DESC
            """;
        op.Ult("audience future", FluxModelesHtml.Texte(await Scalaire($"""
            SELECT TOP 1 CASE AUDNC_AUDIENCE
                WHEN 1 THEN 'à l''audience du ' + {jours} + ' ' + CONVERT(varchar(10), AUDNC_DATE, 103) + ' à ' + {heure} + ', ' + R_CHAMBRE_DEVELOPPE_EDIT
                ELSE 'au cabinet de ' + ISNULL(JUG_CIVILITE, ' ') + ' ' + ISNULL(JUG_NOM, ' ') + ', le ' + {jours} + ' ' + CONVERT(varchar(10), AUDNC_DATE, 103) + ' à ' + {heure}
            END {derniere}
            """, ("@i", id))));
        op.Ult("audience future sans le jour", FluxModelesHtml.Texte(await Scalaire($"""
            SELECT TOP 1 CASE AUDNC_AUDIENCE
                WHEN 1 THEN 'à l''audience du ' + CONVERT(varchar(10), AUDNC_DATE, 103) + ' à ' + {heure} + ', ' + R_CHAMBRE_DEVELOPPE_EDIT
                ELSE 'au cabinet de ' + ISNULL(JUG_CIVILITE, ' ') + ' ' + ISNULL(JUG_NOM, ' ') + ', le ' + CONVERT(varchar(10), AUDNC_DATE, 103) + ' à ' + {heure}
            END {derniere}
            """, ("@i", id))));
        op.Ult("audience future jour mois", FluxModelesHtml.Texte(await Scalaire($"""
            SELECT TOP 1 LOWER({jours}) + ' ' + DATENAME(DAY, CONVERT(datetime, AUDNC_DATE, 103)) + ' '
                + CASE DATENAME(MONTH, CONVERT(datetime, AUDNC_DATE, 103)) WHEN 'January' THEN 'janvier' WHEN 'February' THEN 'février' WHEN 'March' THEN 'mars'
                       WHEN 'April' THEN 'avril' WHEN 'May' THEN 'mai' WHEN 'June' THEN 'juin' WHEN 'July' THEN 'juillet' WHEN 'August' THEN 'août'
                       WHEN 'September' THEN 'septembre' WHEN 'October' THEN 'octobre' WHEN 'November' THEN 'novembre' WHEN 'December' THEN 'décembre' END
                + ' ' + DATENAME(YEAR, CONVERT(datetime, AUDNC_DATE, 103)) + ' à ' + {heure} {derniere}
            """, ("@i", id))));
        op.Ult("1re audience", FluxModelesHtml.Texte(await Scalaire("""
            SELECT TOP 1 CONVERT(varchar(10), a.AUDNC_DATE, 103) + ', ' + c.R_CHAMBRE_LIBELLE_ECRAN
            FROM v2.APPEL_AFFAIRE AS p INNER JOIN v2.AUDIENCE_CABINET AS a ON p.APPAF_ID_ADNC = a.AUDNC_ID_ADNC
            LEFT OUTER JOIN v2.CHAMBRE AS c ON a.AUDNC_CHAMBRE = c.R_CHAMBRE_VALEUR
            WHERE a.AUDNC_AUDIENCE = 1 AND p.APPAF_ID_INSTN = @i ORDER BY a.AUDNC_DATE, a.AUDNC_HEURE
            """, ("@i", id))));
        op.Ult("num PC", FluxModelesHtml.Texte(await Scalaire("""
            SELECT p.PRCLL_NUM_PC FROM v2.INSTANCE AS i INNER JOIN v2.PROCEDURE_COLLECTIVE AS p ON i.INSTN_ID_PRCLL = p.PRCLL_ID_PRCLL WHERE i.INSTN_ID_INSTN = @i
            """, ("@i", id))));
        op.Ult("num PRV", FluxModelesHtml.Texte(await Scalaire("""
            SELECT p.PREVE_NUM_PRV FROM v2.INSTANCE AS i INNER JOIN v2.PREVENTION AS p ON i.INSTN_ID_PREVE = p.PREVE_ID_PREVE WHERE i.INSTN_ID_INSTN = @i
            """, ("@i", id))));
        op.Ult("Date Decision", FluxModelesHtml.Texte(await Scalaire("SELECT MAX(DCJDC_DATE_PREVUE) FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i", ("@i", id))));
        op.Ult("juge du cabinet futur", FluxModelesHtml.Texte(await Scalaire("""
            SELECT TOP 1 ISNULL(JUG_CIVILITE + ' ', '') + JUG_NOM FROM v2.APPEL_AFFAIRE INNER JOIN v2.AUDIENCE_CABINET ON APPAF_ID_ADNC = AUDNC_ID_ADNC
            INNER JOIN v2.JUGE ON AUDNC_ID_JUG = JUG_ID_JUG WHERE APPAF_ID_INSTN = @i ORDER BY AUDNC_DATE DESC, AUDNC_HEURE DESC
            """, ("@i", id))));
        op.Ult("date 1er appel", FluxModelesHtml.Texte(await Scalaire("""
            SELECT TOP 1 CONVERT(varchar(10), a.AUDNC_DATE, 103) FROM v2.APPEL_AFFAIRE AS p INNER JOIN v2.AUDIENCE_CABINET AS a ON p.APPAF_ID_ADNC = a.AUDNC_ID_ADNC
            WHERE p.APPAF_ID_INSTN = @i ORDER BY a.AUDNC_DATE, a.AUDNC_HEURE
            """, ("@i", id))));
        op.Ult("code affaire dev", await Reference("CODE_AFFAIRE", "CODEAFFAIR", T(i, "INSTN_CODE_AFFAIRE"))).Ult("texte acte introductif", T(i, "INSTN_TEXTE_ACTE"));
    }

    // ------------------------------------------------------------------------------------------------------------- PARTIES

    /// <summary>Etapes « Partie demandeur » (D), « Partie défendeur » (F), « Partie intervenant » (I) : une etape par partie de l'instance dont le
    /// qualifiant commence par <paramref name="qualifiant"/> (filtre « [QUALIF_PARTIE]=D* » pose par « changer filtre »), avec ses mandataires
    /// postulant (2J15) et plaidant (2J16) ; sans partie, l'etape et ses seules proprietes.</summary>
    public async Task PartiesAsync(string libelle, string qualifiant, int? idInstance, int? numOrdre = null)
    {
        var parties = idInstance is int id
            ? await Lignes("""
                SELECT PRT_ID_PRT, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_REFERENCES, PRT_MODE_PRESENTATION, PRT_SIREN,
                       PRT_FORME_JURIDIQUE_UTI, PRT_ID_ADRBS, PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI, PRT_ABREGE
                FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE LIKE @q AND (@n = 0 OR PRT_NUM_ORDRE = @n) ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
                """, ("@i", id), ("@q", qualifiant + "%"), ("@n", numOrdre ?? 0))
            : [];
        if (parties.Count == 0) { Proprietes(Flux.Etape(libelle), qualifiant); return; }
        foreach (var p in parties)
        {
            var etape = Flux.Etape(libelle);
            Proprietes(etape, qualifiant);
            var civilite = T(p, "PRT_CIVILITE");
            var siren = T(p, "PRT_SIREN");
            etape.Operation("Partie").Ult("2J1 partie", T(p, "PRT_ID_PRT")).Ult("n° ordre", T(p, "PRT_NUM_ORDRE")).Ult("abrégé", T(p, "PRT_ABREGE"))
                .Ult("civilité", CiviliteSansPm(civilite)).Ult("civilité dev", await Reference("CIVILITE", "CIVILITE", civilite))
                .Ult("désignation", T(p, "PRT_DESIGNATION"))
                .Ult("forme juridique", await Reference("FORME_JURIDIQUE_UTI", "FORMEJURID", T(p, "PRT_FORME_JURIDIQUE_UTI")))
                .Ult("qualifiant partie", await Reference("QUALIF_PARTIE", "QUALIFPART", T(p, "PRT_QUALIF_PARTIE")))
                .Ult("Références", T(p, "PRT_REFERENCES"))
                .Ult("mode présentation", await Reference("MODE_PRESENTATION", "MODEPRESEN", T(p, "PRT_MODE_PRESENTATION")))
                .Ult("N° SIREN", siren.Length > 0 ? Siren(siren) : "")
                .Ult("Adresse", await AdresseLignes(p["PRT_ID_ADRBS"])).Ult("Adresse Ligne", await AdresseLigne(p["PRT_ID_ADRBS"]));
            await MandataireAsync(etape, "mandataire postulant", "2J15 mandataire postulant", p["PRT_ID_MNDTR_POS"]);
            await MandataireAsync(etape, "mandataire plaidant", "2J16 mandataire plaidant", p["PRT_ID_MNDTR_PLAI"]);
        }
    }

    private static void Proprietes(FluxXml.Noeud etape, string qualifiant)
        => etape.Operation("Propriétés de l'étape partie").Ult("Extraire propriété étape", "").Ult("Propriété qualifiant partie", qualifiant)
               .Ult("Propriété num ordre", "").Ult("changer filtre", "");

    private async Task MandataireAsync(FluxXml.Noeud etape, string operation, string sequenceur, object? id)
    {
        if (id is not int idM) return;
        var m = await Ligne("SELECT MNDTR_ABREGE, MNDTR_CIVILITE, MNDTR_NOM FROM v2.MANDATAIRE WHERE MNDTR_ID_MNDTR = @id", ("@id", idM));
        if (m is null) return;
        var c = T(m, "MNDTR_CIVILITE");
        etape.Operation(operation).Ult(sequenceur, idM.ToString(CultureInfo.InvariantCulture)).Ult("ID_MNDTR : ID mandataire", idM.ToString(CultureInfo.InvariantCulture))
            .Ult("abrégé", T(m, "MNDTR_ABREGE")).Ult("civilité", CiviliteSansPm(c)).Ult("civilité dev", await Reference("CIVILITE", "CIVILITE", c))
            .Ult("nom", T(m, "MNDTR_NOM"));
    }

    // ------------------------------------------------------------------------------------------------------------- ENTITE DESTINATAIRE

    /// <summary>Etape « Entité destinataire » (ENT_DEST) : la civilite du destinataire de l'edition et ses formules, ses references, la cour
    /// d'appel (INFO_GREFFE).</summary>
    public async Task DestinataireAsync()
    {
        var etape = Flux.Etape("Entité destinataire");
        var (civilite, developpee, politesse) = await CiviliteDestinataireAsync();
        // « civilité développée », « civilité Mon cher Maître », « Votre bien dévoué » : selon le code de civilite ; sinon la valeur que le script de
        // « civilité abrégé » a posee (juge, mandataire de la PC, destinataire institutionnel), sinon vide.
        (string Developpee, string Cher, string Politesse)? formules = civilite switch
        {
            "ME" => ("Maître", "Mon cher Maître", "Votre bien dévoué."),
            "MR" => ("Monsieur", "Monsieur", "Je vous prie d'agréer, Monsieur, mes salutations distinguées."),
            "MME" => ("Madame", "Madame", "Je vous prie d'agréer, Madame, mes salutations distinguées."),
            "MLLE" => ("Mademoiselle", "Mademoiselle", "Je vous prie d'agréer, Mademoiselle, mes salutations distinguées."),
            "ND" or "PM" => ("Madame, Monsieur", "Madame, Monsieur", "Je vous prie d'agréer, Madame, Monsieur, mes salutations distinguées."),
            _ => null,
        };
        var parties = ";PART_D;PART_F;PART_I;PART_DJ;PART_FJ;PART_IJ;";
        var lrar = "";
        if (parties.Contains(';' + CodeDestination + ';', StringComparison.Ordinal)) lrar = "Lettre recommandée avec accusé de réception";
        else if (";PART_AVD;PART_AVF;PART_AVI;PART_AVDJ;PART_AVFJ;PART_AVIJ;".Contains(';' + CodeDestination + ';', StringComparison.Ordinal)
                 && ValeurDestination.Contains('-', StringComparison.Ordinal)) lrar = "Lettre recommandée avec accusé de réception";
        etape.Operation("Infos destinataires").Ult("civilité abrégé", civilite)
            .Ult("civilité développée", formules?.Developpee ?? developpee).Ult("civilité Mon cher Maître", formules?.Cher ?? "")
            .Ult("Votre bien dévoué", formules?.Politesse ?? politesse).Ult("Lettre recommandée avec AR", lrar).Ult("références", await ReferencesDestinataireAsync());
        var info = await Ligne("SELECT TOP (1) NOM_COMPLET_COUR_APPEL, ADRESSE_COUR_APPEL FROM v2.INFO_GREFFE");
        etape.Operation("cour appel").Ult("nom complet cour appel", T(info, "NOM_COMPLET_COUR_APPEL")).Ult("adresse cour appel", T(info, "ADRESSE_COUR_APPEL"));
    }

    private bool Est(string codes) => codes.Contains(';' + CodeDestination + ';', StringComparison.Ordinal);

    /// <summary>Le script de « civilité abrégé » : le code de civilite du destinataire, et la civilite developpee ou la formule de politesse qu'il
    /// pose lui-meme pour un juge, un mandataire de la PC ou un destinataire institutionnel.</summary>
    private async Task<(string Civilite, string Developpee, string Politesse)> CiviliteDestinataireAsync()
    {
        var v = ValeurDestination;
        async Task<string> Lire(string sql) => FluxModelesHtml.Texte(await Scalaire(sql, ("@v", v)));
        if (Est(";PART_D;PART_F;PART_I;PART_DJ;PART_FJ;PART_IJ;")) return (await Lire("SELECT PRT_CIVILITE FROM v2.PARTIE WHERE PRT_NUMERO_SOURCE = @v"), "", "");
        if (Est(";PART_AVD;PART_AVF;PART_AVI;PART_AVDJ;PART_AVFJ;PART_AVIJ;"))
            return (v.Contains('-', StringComparison.Ordinal) ? await Lire("SELECT PRT_CIVILITE FROM v2.PARTIE WHERE PRT_NUMERO_SOURCE = @v")
                                                              : await Lire("SELECT MNDTR_CIVILITE FROM v2.MANDATAIRE WHERE CONVERT(varchar(20), MNDTR_ID_MNDTR) = @v"), "", "");
        if (Est(";PARTIE_D;PARTIE_F;PARTIE_I;")) return (await Lire("SELECT PRT_CIVILITE FROM v2.PARTIE WHERE CONVERT(varchar(20), PRT_ID_PRT) = @v"), "", "");
        if (Est(";PART_POD;PART_PODJ;PART_POF;PART_POFJ;PART_POI;PART_POIJ;PART_PLD;PART_PLDJ;PART_PLF;PART_PLFJ;PART_PLI;PART_PLIJ;"))
            return (await Lire("SELECT MNDTR_CIVILITE FROM v2.MANDATAIRE WHERE CONVERT(varchar(20), MNDTR_ID_MNDTR) = @v"), "", "");
        if (Est(";JCT;JCS;JCP;") || Est(";JC;"))
        {
            var c = await Lire("SELECT JUG_CIVILITE FROM v2.JUGE WHERE CONVERT(varchar(20), JUG_ID_JUG) = @v");
            var titre = Est(";JC;") ? "le juge commis" : "le juge commissaire";
            return c switch
            {
                "MR" => ("", "Monsieur " + titre, ""),
                "MME" => ("", "Madame " + titre, ""),
                "MLLE" => ("", "Mademoiselle " + titre, ""),
                _ => (c, "", ""),
            };
        }
        if (Est(";ADJ;CEP;CON;COP;LIQ;LQJ;MAH;MDJ;RDC;")) return ("", "Maître", "");
        if (Est(";DELP;RSAL;E;EPRV;")) return (await Lire("SELECT ERGPC_CIVILITE FROM v2.ENTOURAGE_PC WHERE ERGPC_NUMERO_SOURCE = @v"), "", "");
        if (Est(";IPC;COMP;HUI;CTRL;EXPPC;")) return (await Lire("SELECT INTRP_CIVILITE FROM v2.INTERVENANT_PC WHERE INTRP_NUMERO_SOURCE = @v"), "", "");
        if (Est(";DIR;PDIR;")) return (await Lire("SELECT DRGPC_CIVILITE FROM v2.DIRIGEANT_PC WHERE DRGPC_NUMERO_SOURCE = @v"), "", "");
        if (Est(";CREAN;")) return (await Lire("SELECT CREPC_CIVILITE FROM v2.CREANCIER_PC WHERE CONVERT(varchar(20), CREPC_ID_CREPC) = @v"), "", "");
        if (Est(";PC;"))
            return (await Lire("SELECT e.Civilite FROM v2.PROCEDURE_COLLECTIVE AS p INNER JOIN rec.Entreprise AS e ON e.Id = p.PRCLL_ID_RPRTR WHERE p.PRCLL_NUMERO_SOURCE = @v"), "", "");
        if (Est(";PRV;"))
            return (await Lire("SELECT e.Civilite FROM v2.PREVENTION AS p INNER JOIN rec.Entreprise AS e ON e.Id = p.PREVE_ID_RPRTR WHERE p.PREVE_NUMERO_SOURCE = @v"), "", "");
        if (CodeDestination.StartsWith("INST_", StringComparison.Ordinal) || CodeDestination == "RMPC")
        {
            var d = await Ligne("SELECT DTINS_CIVILITE_DEVELOPPEE, DTINS_FORMULE_POLITESSE FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_CODE = @v", ("@v", v));
            return ("", T(d, "DTINS_CIVILITE_DEVELOPPEE"), T(d, "DTINS_FORMULE_POLITESSE"));
        }
        return ("", "", "");
    }

    /// <summary>Le script de « références » : celles de la partie destinataire, ou de la partie que represente le postulant ou le plaidant.</summary>
    private async Task<string> ReferencesDestinataireAsync()
    {
        var v = ValeurDestination;
        var instance = Tete("2J")?.ToString(CultureInfo.InvariantCulture) ?? "";
        async Task<string> Lire(string sql) => FluxModelesHtml.Texte(await Scalaire(sql, ("@v", v), ("@i", instance)));
        if (Est(";PART_D;PART_F;PART_I;PART_DJ;PART_FJ;PART_IJ;")) return await Lire("SELECT PRT_REFERENCES FROM v2.PARTIE WHERE PRT_NUMERO_SOURCE = @v");
        const string parPostulant = "SELECT PRT_REFERENCES FROM v2.PARTIE WHERE CONVERT(varchar(20), PRT_ID_INSTN) = @i AND CONVERT(varchar(20), PRT_ID_MNDTR_POS) = @v";
        if (Est(";PART_POD;PART_POF;PART_POI;")) return await Lire(parPostulant);
        if (Est(";PART_PLD;PART_PLF;PART_PLI;"))
            return await Lire("SELECT PRT_REFERENCES FROM v2.PARTIE WHERE CONVERT(varchar(20), PRT_ID_INSTN) = @i AND CONVERT(varchar(20), PRT_ID_MNDTR_PLAI) = @v");
        if (Est(";PART_AVD;PART_AVF;PART_AVI;"))
            return v.Contains('-', StringComparison.Ordinal) ? await Lire("SELECT PRT_REFERENCES FROM v2.PARTIE WHERE PRT_NUMERO_SOURCE = @v") : await Lire(parPostulant);
        return "";
    }

    // ------------------------------------------------------------------------------------------------------------- EVENEMENTS

    /// <summary>Etape « EP source instance » (EPI2) : l'evenement de la demande (sans lui, l'etape seule), les colonnes et les libelles que les
    /// modeles lisent. « nom
    /// deposant » (script EV) : selon le type de deposant, le juge (JUGE), le mandataire (MANDATAIRE), le mandataire ou l'administrateur de la PC
    /// (MANDATAIRE_PC) d'identifiant EVNPR_ID_DEPOSANT_GED en dbo.GetCiviliteNomPrenom, ou EVNPR_NOM_DEPOSANT_GED pour « AUTRE » ; « code barre »
    /// (script EV) : « *JUDJ » + l'identifiant de l'evenement sur 9 chiffres + « * » quand la piece est numerisee, vide sinon (lot 1).</summary>
    public async Task EvenementSourceAsync(int? idEvenement)
    {
        var etape = Flux.Etape("EP source instance");
        var e = idEvenement is int id ? await Ligne("""
            SELECT EVNPR_ID_EVNPR, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_TEXTE, EVNPR_TEXTE_CONVOC, EVNPR_AVEC_PIECE_NUMERISE, EVNPR_AUTEUR,
                   EVNPR_NATURE_DOC_GED, EVNPR_TYPE_DEPOSANT_GED, EVNPR_ID_DEPOSANT_GED, EVNPR_NOM_DEPOSANT_GED
            FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id
            """, ("@id", id)) : null;
        var code = T(e, "EVNPR_CODE_EVE_PRO");
        var typeDeposant = T(e, "EVNPR_TYPE_DEPOSANT_GED");
        var idDeposant = T(e, "EVNPR_ID_DEPOSANT_GED");
        var nomDeposant = "";
        if (int.TryParse(idDeposant, out var idD))
        {
            var requete = typeDeposant switch
            {
                "JUGE" => "SELECT JUG_CIVILITE, JUG_NOM, JUG_PRENOM FROM v2.JUGE WHERE JUG_ID_JUG = @id",
                "MANDATAIRE" => "SELECT MNDTR_CIVILITE, MNDTR_NOM, '' FROM v2.MANDATAIRE WHERE MNDTR_ID_MNDTR = @id",
                "MANDATAIRE_PC" or "ADMINISTRATEUR" => "SELECT MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM FROM v2.MANDATAIRE_PC WHERE MNDPC_ID_MNDPC = @id",
                _ => null,
            };
            if (requete is not null && await Ligne(requete.Replace("SELECT ", "SELECT TOP (1) ", StringComparison.Ordinal), ("@id", idD)) is { } d)
            {
                var v = d.Values.ToArray();
                nomDeposant = FluxModelesHtml.CiviliteNomPrenom(v[0] as string, v[1] as string, v[2] as string);
            }
        }
        if (typeDeposant == "AUTRE") nomDeposant = T(e, "EVNPR_NOM_DEPOSANT_GED");
        var avecPiece = T(e, "EVNPR_AVEC_PIECE_NUMERISE");
        if (e is null) return;
        etape.Operation("EP source instance").Ult("2V evenement_procedure", T(e, "EVNPR_ID_EVNPR"))
            .Ult("code eve pro dev", await Reference("CODE_EVE_PRO", "CODEEVEPRO", code))
            .Ult("code eve pro exhaustif edition", await Reference("CODE_EVE_PRO", "CODEEVEPRO", code, "EXHAUSTIF_EDIT"))
            .Ult("date", T(e, "EVNPR_DATE")).Ult("texte", T(e, "EVNPR_TEXTE")).Ult("texte convoc", T(e, "EVNPR_TEXTE_CONVOC"))
            .Ult("avec pièce numérisée", avecPiece).Ult("Auteur", T(e, "EVNPR_AUTEUR")).Ult("nature doc", T(e, "EVNPR_NATURE_DOC_GED"))
            .Ult("type deposant", typeDeposant).Ult("id deposant GED", idDeposant).Ult("nom deposant", nomDeposant)
            .Ult("code barre", avecPiece == "1" ? "*JUDJ" + T(e, "EVNPR_ID_EVNPR").PadLeft(9, '0') + "*" : "");
    }

    /// <summary>Etape « Affichage EP » (EDIT_EP, EDIT_INS), operation « Infos EP » : l'evenement de la tete de branche 2V.</summary>
    public async Task AffichageEpAsync(int? idEvenement)
    {
        var etape = Flux.Etape("Affichage EP");
        if (idEvenement is not int id) return;
        var e = await Ligne("""
            SELECT EVNPR_ID_EVNPR, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_TEXTE, EVNPR_TEXTE_NARRATIF, EVNPR_DATE_PACT FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id
            """, ("@id", id));
        if (e is null) return;
        var dev = await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(e, "EVNPR_CODE_EVE_PRO"));
        var op = etape.Operation("Infos EP").Ult("2V - evenement_procedure", T(e, "EVNPR_ID_EVNPR")).Ult("Code Eve Pro", T(e, "EVNPR_CODE_EVE_PRO"))
            .Ult("texte de la mention", T(e, "EVNPR_TEXTE_NARRATIF")).Ult("Texte", T(e, "EVNPR_TEXTE")).Ult("Date", T(e, "EVNPR_DATE"))
            .Ult("Date PA", T(e, "EVNPR_DATE_PACT")).Ult("Lib Dev Edition", dev).Ult("MAJ Lib Dev Edition", dev.ToUpper(FluxModelesHtml.Fr));
        // « Poursuite Activite » : conditionnelle (non ecrite) sans date de poursuite d'activite.
        if (T(e, "EVNPR_DATE_PACT").Length > 0) op.Ult("Poursuite Activite", " autorisée jusqu'au " + T(e, "EVNPR_DATE_PACT"));
    }

    // ------------------------------------------------------------------------------------------------------------- DECISIONS, CHEFS, APPELS

    /// <summary>Etape « décision judiciaire » (DJ2) : la derniere decision de l'instance (NUM_ORDRE decroissant), chargee par script, ecrite meme
    /// vide ; et « Premiere Decision » (DJ2_1ERDJ) : la premiere decision de l'instance (sequenceur 2J5, une operation au plus).</summary>
    public async Task DecisionsAsync(int? idInstance)
    {
        var colonnes = """
            SELECT d.DCJDC_ID_DCJDC, d.DCJDC_DATE, d.DCJDC_DATE_PREVUE, d.DCJDC_TYPE_DECISION, j.JUG_NOM, j.JUG_PRENOM, g.GRASS_NOM, g.GRASS_PRENOM
            FROM v2.DECISION_JUDICIAIRE AS d LEFT JOIN v2.JUGE AS j ON j.JUG_ID_JUG = d.DCJDC_ID_JUG LEFT JOIN v2.GREFFIER_ASSERMENTE AS g ON g.GRASS_ID_GRASS = d.DCJDC_ID_GRASS
            WHERE d.DCJDC_ID_INSTN = @i
            """;
        var decisions = idInstance is int id ? await Lignes(colonnes + " ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC", ("@i", id)) : [];
        var premiere = Flux.Etape("Premiere Decision");
        foreach (var d in decisions.Take(1))
            premiere.Operation("Premiere Decision").Ult("ID_DCJDC : ID décision judiciaire", T(d, "DCJDC_ID_DCJDC")).Ult("date décision", T(d, "DCJDC_DATE"))
                .Ult("date prévue", T(d, "DCJDC_DATE_PREVUE"));
        var derniere = decisions.Count == 0 ? null : decisions[^1];
        var date = T(derniere, "DCJDC_DATE");
        Flux.Etape("décision judiciaire").Operation("décision judiciaire").Ult("EV : charger dernière DJ", T(derniere, "DCJDC_ID_DCJDC"))
            .Ult("date décision", date).Ult("date prévue", T(derniere, "DCJDC_DATE_PREVUE"))
            .Ult("date ou date prévue", date.Length > 0 ? date : T(derniere, "DCJDC_DATE_PREVUE"))
            .Ult("type décision exhaustif edition", await Reference("TYPE_DECISION", "TYPEDECISI", T(derniere, "DCJDC_TYPE_DECISION"), "EXHAUSTIF_EDIT"))
            .Ult("NomJuge", T(derniere, "JUG_NOM")).Ult("PrenomJuge", T(derniere, "JUG_PRENOM"))
            .Ult("NomGreffier", T(derniere, "GRASS_NOM")).Ult("PrenomGreffier", T(derniere, "GRASS_PRENOM"));
    }

    /// <summary>Etape « chef demande décision » (0 a n) : une etape par chef de demande de l'instance (2J2), et ses chefs de decision (2J21).</summary>
    public async Task ChefsDeDemandeAsync(int? idInstance)
    {
        if (idInstance is not int id) return;
        foreach (var c in await Lignes("""
                SELECT CHFDM_ID_CHFDM, CHFDM_TEXTE_LIBRE, CHFDM_TEXTE_DEMANDE FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @i ORDER BY CHFDM_NUM_ORDRE, CHFDM_ID_CHFDM
                """, ("@i", id)))
        {
            var etape = Flux.Etape("chef demande décision");
            etape.Operation("chef de demande").Ult("2J2 chef_demande", T(c, "CHFDM_ID_CHFDM")).Ult("texte libre", T(c, "CHFDM_TEXTE_LIBRE"))
                .Ult("texte demande", T(c, "CHFDM_TEXTE_DEMANDE"));
            foreach (var d in await Lignes("SELECT CHDCS_ID_CHFDC FROM v2.CHEF_DECISION WHERE CHDCS_ID_CHFDM = @c ORDER BY CHDCS_ID_CHFDC", ("@c", c["CHFDM_ID_CHFDM"]!)))
                etape.Operation("chef de décision").Ult("2J21 chef_decision", T(d, "CHDCS_ID_CHFDC"));
        }
    }

    /// <summary>Etape « appel affaire futur » : le dernier appel de l'instance (date d'audience decroissante), charge par script, ecrit meme vide.</summary>
    public async Task AppelAffaireFuturAsync(int? idInstance)
    {
        var etape = Flux.Etape("appel affaire futur");
        Dictionary<string, object?>? a = null;
        object? derniere = null;
        if (idInstance is int id)
        {
            a = await Ligne("""
                SELECT TOP 1 p.APPAF_ID_APPAF, a.AUDNC_ID_ADNC, a.AUDNC_DATE, a.AUDNC_HEURE, a.AUDNC_AUDIENCE,
                       CASE WHEN p.APPAF_HEURE_APPEL IS NULL OR p.APPAF_HEURE_APPEL = '' THEN REPLACE(a.AUDNC_HEURE, ':', 'h') ELSE REPLACE(p.APPAF_HEURE_APPEL, ':', 'h') END AS HEURE_APPEL
                FROM v2.APPEL_AFFAIRE AS p INNER JOIN v2.AUDIENCE_CABINET AS a ON p.APPAF_ID_ADNC = a.AUDNC_ID_ADNC
                WHERE p.APPAF_ID_INSTN = @i ORDER BY a.AUDNC_DATE DESC
                """, ("@i", id));
            derniere = await Scalaire("""
                SELECT MAX(a.AUDNC_DATE) FROM v2.APPEL_AFFAIRE AS p INNER JOIN v2.AUDIENCE_CABINET AS a ON p.APPAF_ID_ADNC = a.AUDNC_ID_ADNC WHERE p.APPAF_ID_INSTN = @i
                """, ("@i", id));
        }
        etape.Operation("Infos AA").Ult("2J9 appel_affaire", T(a, "APPAF_ID_APPAF"));
        var date = a?.GetValueOrDefault("AUDNC_DATE") as DateTime?;
        etape.Operation("Infos AC").Ult("2J91 audience_cabinet", T(a, "AUDNC_ID_ADNC"))
            .Ult("libellé", a is null ? "" : T(a, "AUDNC_AUDIENCE") == "1" ? "audience" : "cabinet")
            .Ult("date", T(a, "AUDNC_DATE")).Ult("Date dernier AA", FluxModelesHtml.Texte(derniere))
            .Ult("Date dernier AA Claire", DateClaire(date ?? Maintenant)).Ult("heure", T(a, "AUDNC_HEURE")).Ult("Heure dernier AA", T(a, "HEURE_APPEL"));
    }

    // ------------------------------------------------------------------------------------------------------------- PROCEDURE COLLECTIVE

    /// <summary>Etape « Affichage PC » : « Infos PC » (la PC de la tete de branche 2P, rien sans elle) et « Entreprise de la PC » (2PF, ecrite meme
    /// vide).</summary>
    public async Task AffichagePcAsync(int? idPc)
    {
        var etape = Flux.Etape("Affichage PC");
        var pc = idPc is int id ? await Ligne("""
            SELECT PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_ID_ADRBS, PRCLL_DATE_OUVERTURE, PRCLL_DATE_SOLUTION, PRCLL_DATE_SAUVEGARDE,
                   PRCLL_CATEGORIE_JURIDIQUE, PRCLL_CODE_SOLUTION, PRCLL_DATE_CESS_PAIEMENT, PRCLL_TYPE_PC, PRCLL_CODE_ACTE_PROCE, PRCLL_REGIME_PC, PRCLL_ID_RPRTR,
                   PRCLL_DATE_CLOTURE, PRCLL_DATE_ACTE, PRCLL_JURIDICTION_EXTERIEURE, PRCLL_ID_PRCLL_PC_JOINTE, PRCLL_NUM_RM, PRCLL_ID_DSRCS, PRCLL_ID_NINSC,
                   PRCLL_INSCRIT_REGISTRE_METIER, PRCLL_ID_CLIEN
            FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @id
            """, ("@id", id)) : null;
        if (pc is not null)
        {
            var ouverture = T(pc, "PRCLL_DATE_OUVERTURE");
            var solution = T(pc, "PRCLL_DATE_SOLUTION");
            var sauvegarde = T(pc, "PRCLL_DATE_SAUVEGARDE");
            var codeSolution = T(pc, "PRCLL_CODE_SOLUTION");
            var liquidation = "";
            if (sauvegarde.Length > 0) liquidation = "sauvegarde";
            if (ouverture.Length > 0) liquidation = "redressement";
            if (codeSolution.StartsWith("LIJI", StringComparison.Ordinal) || codeSolution.StartsWith("LJ", StringComparison.Ordinal)) liquidation = "liquidation";
            // « Gestion juridiction exterieur » : une PC d'une juridiction exterieure porte son nom apres le numero, et le jugement de son tribunal.
            var numPc = T(pc, "PRCLL_NUM_PC");
            string jugement = "", nomGreffe = "", nomTribunal = "";
            var phrase = "Jugement du " + FluxModelesHtml.Texte(await Scalaire("SELECT R_CODEGREFFE_NOM_TRIBUNAL FROM v2.CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = @c",
                                                                                ("@c", await CodeGreffeAsync())));
            if (T(pc, "PRCLL_JURIDICTION_EXTERIEURE").Length > 0
                && await Ligne("SELECT R_JURIDICTIO_LIBELLE_ECRAN, R_JURIDICTIO_NOM_TRIBUNAL FROM v2.JURIDICTION_EXTERIEURE WHERE R_JURIDICTIO_VALEUR = @j",
                               ("@j", T(pc, "PRCLL_JURIDICTION_EXTERIEURE"))) is { } j)
            {
                numPc += " (" + T(j, "R_JURIDICTIO_LIBELLE_ECRAN") + ")";
                nomGreffe = T(j, "R_JURIDICTIO_LIBELLE_ECRAN");
                nomTribunal = T(j, "R_JURIDICTIO_NOM_TRIBUNAL");
                jugement = "Par jugement du " + nomTribunal;
                phrase = "Jugement du " + nomTribunal;
            }
            var nomJointe = pc["PRCLL_ID_PRCLL_PC_JOINTE"] is int jointe
                ? FluxModelesHtml.Texte(await Scalaire("SELECT PRCLL_NOM_AFFAIRE FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @j", ("@j", jointe))) : "";
            etape.Operation("Infos PC").Ult("ID procedure_collective", T(pc, "PRCLL_ID_PRCLL")).Ult("Num PC", numPc)
                .Ult("NomGreffeExterieur", nomGreffe).Ult("JugementGreffeExterieur", jugement).Ult("PhraseJgt", phrase)
                .Ult("NomTribunalGreffeExterieur", nomTribunal).Ult("Nom PC jointe", nomJointe)
                .Ult("AbregeClient", pc["PRCLL_ID_CLIEN"] is int client
                    ? FluxModelesHtml.Texte(await Scalaire("SELECT Abrege FROM rec.Client WHERE Id = @c", ("@c", client))) : "")
                .Ult("Nom Affaire", T(pc, "PRCLL_NOM_AFFAIRE")).Ult("Adresse", await AdresseLignes(pc["PRCLL_ID_ADRBS"]))
                .Ult("Adresse Ligne", await AdresseLigne(pc["PRCLL_ID_ADRBS"])).Ult("Date Ouverture", ouverture).Ult("Date Solution", solution)
                .Ult("Date Sauvegarde", sauvegarde).Ult("Date Cloture", T(pc, "PRCLL_DATE_CLOTURE")).Ult("Date Acte", T(pc, "PRCLL_DATE_ACTE"))
                .Ult("Date Cess Paiement", T(pc, "PRCLL_DATE_CESS_PAIEMENT")).Ult("Date Cess Paiement pour FPC", T(pc, "PRCLL_DATE_CESS_PAIEMENT"))
                .Ult("Lib Categorie Juridique", await Reference("CATEGORIE_JURIDIQUE", "CATEGORIEJ", T(pc, "PRCLL_CATEGORIE_JURIDIQUE")))
                .Ult("Lib Liquidation Redressement", liquidation)
                .Ult("Lib Type PC", await Reference("TYPE_PC", "TYPEPC", T(pc, "PRCLL_TYPE_PC")))
                .Ult("Mode saisine", await Reference("CODE_ACTE_PROCE", "CODEACTEPR", T(pc, "PRCLL_CODE_ACTE_PROCE")))
                .Ult("Lib Regime", await Reference("REGIME_PC", "REGIMEPC", T(pc, "PRCLL_REGIME_PC")))
                .Ult("Lib Code Solution", await Reference("CODE_SOLUTION", "CODESOLUTI", codeSolution))
                .Ult("Date Sauv ou Date Ouv", sauvegarde.Length == 0 ? ouverture : sauvegarde)
                .Ult("Date Sol ou Date Ouv", solution.Length == 0 ? ouverture : solution);
        }
        var siren = await EntrepriseAsync(etape.Operation("Entreprise de la PC"), pc?.GetValueOrDefault("PRCLL_ID_RPRTR"));
        await DossierRcsAsync(etape.Operation("Infos Dossier RCS"), pc, siren);
    }

    /// <summary>« Infos Dossier RCS » (2PD, ecrite meme vide) : le dossier RCS de la PC (rec.DossierRcs, l'ancien DOSSIER_RCS) ; « RCS2 » : le
    /// SIREN de l'entreprise de la PC (« 421 654 377 », tel quel s'il a 8 chiffres ou moins) suivi de « RCS » et de la ville du greffe, ou « non
    /// inscrit au RCS » (precede d'une espace pour un SIREN court) ; « RM2 » : le numero RM de la PC, sinon le SIREN du non-inscrit, sinon celui de
    /// l'entreprise, suivi de « RM » et des deux premiers chiffres du code greffe (scripts « RCS », « RCS2 », « RM2 » de M_ULT).</summary>
    private async Task DossierRcsAsync(FluxXml.Noeud op, Dictionary<string, object?>? pc, string siren)
    {
        var dossier = pc?.GetValueOrDefault("PRCLL_ID_DSRCS") is int idD
            ? await Ligne("SELECT Id, NumeroGestion FROM rec.DossierRcs WHERE Id = @id", ("@id", idD)) : null;
        var code = await CodeGreffeAsync();
        var ville = FluxModelesHtml.Texte(await Scalaire("SELECT R_CODEGREFFE_VILLE FROM v2.CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = @c", ("@c", code)));
        var gestion = T(dossier, "NumeroGestion");
        var formate = siren.Length > 8 ? Siren(siren) : siren;
        string rcs, rcs2;
        if (dossier is not null) rcs = rcs2 = formate + " RCS " + ville;
        else
        {
            rcs = "non inscrit au RCS " + ville;
            rcs2 = (siren.Length > 8 ? "" : " ") + "non inscrit au RCS " + ville;
        }
        var numRm = T(pc, "PRCLL_NUM_RM");
        var rm = numRm;
        if (rm.Length == 0)
        {
            var ni = pc?.GetValueOrDefault("PRCLL_ID_NINSC") is int idN
                ? await Ligne("SELECT NINSC_CIVILITE, NINSC_NUM_SIREN FROM v2.NON_INSCRIT WHERE NINSC_ID_NINSC = @id", ("@id", idN)) : null;
            var sirenNi = T(ni, "NINSC_NUM_SIREN");
            rm = Siren(sirenNi.Length > 0 ? sirenNi : siren);
        }
        op.Ult("ID_DSRCS : ID dossier RCS", T(dossier, "Id")).Ult("NumGestion", gestion).Ult("n° gestion", gestion.Length > 0 ? "N° de Gestion : " + gestion : "")
          .Ult("RCS", rcs).Ult("RCS2", rcs2);
        // « RM » et « RM2 » ne sont ecrites que pour une PC inscrite au registre des metiers (macro « Afficher/Masquer Lib RM », ULT InscritRM =
        // PRCLL_INSCRIT_REGISTRE_METIER) ; le SIREN y est celui de l'entreprise deja mis en forme (« 507 756 021 RM 99 », PC 19608 de RIG_DEV).
        if (T(pc, "PRCLL_INSCRIT_REGISTRE_METIER") == "1") op.Ult("RM", rm + " RM " + ville).Ult("RM2", rm + " RM " + Mid(code, 1, 2));
    }

    /// <summary>Etape « Affichage établissement » : « Premier établissement » (ETABLISSEMENT_PC de NUM_ORDRE 1 de la PC, 2P5) et « ETB2_Titre ».</summary>
    public async Task EtablissementsAsync(int? idPc)
    {
        var etape = Flux.Etape("Affichage établissement");
        if (idPc is int id && await Ligne("""
                SELECT TOP 1 ETBPC_ID_ETBPC, ETBPC_ACTIVITE, ETBPC_ENSEIGNE, ETBPC_SIGLE, ETBPC_NOM_COMMERCIAL, ETBPC_ID_ADRBS
                FROM v2.ETABLISSEMENT_PC WHERE ETBPC_ID_PRCLL = @p AND ETBPC_NUM_ORDRE = 1 ORDER BY ETBPC_ID_ETBPC
                """, ("@p", id)) is { } e)
        {
            var enseigne = T(e, "ETBPC_ENSEIGNE");
            etape.Operation("Premier établissement").Ult("ID_ETBPC : ID Etablissement PC", T(e, "ETBPC_ID_ETBPC")).Ult("Activité", T(e, "ETBPC_ACTIVITE"))
                .Ult("Enseigne", enseigne).Ult("Enseigne avec texte fixe", enseigne.Length > 0 ? "Enseigne : " + enseigne : "")
                .Ult("Sigle", T(e, "ETBPC_SIGLE")).Ult("Nom commercial", T(e, "ETBPC_NOM_COMMERCIAL"))
                .Ult("Adresse", await AdresseLignes(e["ETBPC_ID_ADRBS"])).Ult("Adresse Ligne", await AdresseLigne(e["ETBPC_ID_ADRBS"]));
        }
        etape.Operation("ETB2_Titre");
    }

    /// <summary>Etape « Evenements de procedure », « Fin période observation futur » (ecrite une fois) : la fin de periode d'observation non
    /// survenue et non expiree de la PC (EVNPR_CODE_EVE_PRO 1rjfinpo).</summary>
    public async Task EvenementsPcAsync(int? idPc)
    {
        var etape = Flux.Etape("Evenements de procedure");
        etape.Operation("Fin période observation futur").Ult("Date Eve", idPc is int id ? FluxModelesHtml.Texte(await Scalaire("""
            SELECT MAX(COALESCE(EVNPR_DATE_MAXI, EVNPR_DATE_MINI, EVNPR_DATE_FIXE)) FROM v2.EVENEMENT_PROCEDURE
            WHERE EVNPR_CODE_EVE_PRO = '1rjfinpo' AND EVNPR_SURVENU = 0 AND EVNPR_DELAI_EXPIRE = 0 AND EVNPR_ID_PRCLL = @p
            """, ("@p", id))) : "");
    }

    /// <summary>« Entreprise de la PC » / « Entreprise de la Prevention » : la macro « Gestion Affichage PP-PM » n'ecrit que la designation pour une
    /// civilite PM ou ND, sinon la civilite, le nom et le prenom ; « Siren » mis en forme « 421 654 377 » (deux espaces sans SIREN).</summary>
    private async Task<string> EntrepriseAsync(FluxXml.Noeud op, object? idEntreprise)
    {
        var e = idEntreprise is int id ? await Ligne("SELECT Id, Civilite, Denomination, Patronyme, Prenom, Siren, FormeJuridique FROM rec.Entreprise WHERE Id = @id", ("@id", id)) : null;
        var civilite = T(e, "Civilite");
        op.Ult("Id entreprise", T(e, "Id"));
        if (civilite is "PM" or "ND") op.Ult("Designation Entreprise", T(e, "Denomination"));
        else op.Ult("Civilite entreprise", civilite).Ult("Nom", T(e, "Patronyme")).Ult("Prénom", T(e, "Prenom"));
        op.Ult("Forme juridique", await Reference("FORME_JURIDIQUE_UTI", "FORMEJURID", T(e, "FormeJuridique"))).Ult("Siren", Siren(T(e, "Siren")));
        return T(e, "Siren");
    }

    /// <summary>Etape « Organes de la PC » : juges commissaires (ETRE_JUGE_COMM, 2P2) et mandataires (GERER_PC, 2P1) en mission, une operation par
    /// organe, aucune sans organe ; « Organes fin de mission » : le dernier juge titulaire et suppleant remplaces.</summary>
    public async Task OrganesPcAsync(int? idPc)
    {
        var etape = Flux.Etape("Organes de la PC");
        var fin = Flux.Etape("Organes fin de mission");
        if (idPc is not int id) return;
        await JugesAsync(etape, "juge commissaire titulaire", id, "'JCT', 'JC'", false, false);
        await JugesAsync(etape, "juge commissaire suppleant", id, "'JCS'", false, false);
        await MandatairesPcAsync(etape, "Administrateur judiciaire", id, "'ADJ'");
        await MandatairesPcAsync(etape, "commissaire a l execution du plan", id, "'CEP'");
        await MandatairesPcAsync(etape, "representant des creanciers", id, "'RDC', 'LQJ', 'MDJ', 'LIQ', 'MJ'");
        await MandatairesPcAsync(etape, "liquidateur judiciaire", id, "'LQJ', 'LIQ'");
        foreach (var e in await Lignes("""
                SELECT ERGPC_ID_ERGPC, ERGPC_CIVILITE, ERGPC_PATRONYME, ERGPC_PRENOMS, ERGPC_NOM_USAGE, ERGPC_ID_ADRBS
                FROM v2.ENTOURAGE_PC WHERE ERGPC_ID_PRCLL = @p AND ERGPC_ROLE_ENTOURAGE = 'RSAL' ORDER BY ERGPC_NUM_ORDRE, ERGPC_ID_ERGPC
                """, ("@p", id)))
            etape.Operation("representant des salaries").Ult("Id entourage", T(e, "ERGPC_ID_ERGPC"))
                .Ult("Civilite", await Reference("CIVILITE", "CIVILITE", T(e, "ERGPC_CIVILITE")))
                .Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(e, "ERGPC_CIVILITE"), "ABREGE_EDIT"))
                .Ult("Patronyme", T(e, "ERGPC_PATRONYME")).Ult("Prenoms", T(e, "ERGPC_PRENOMS")).Ult("Nom usage", T(e, "ERGPC_NOM_USAGE"))
                .Ult("Adresse", await AdresseLigne(e["ERGPC_ID_ADRBS"]));
        await JugesAsync(fin, "Dernier juge titulaire remplace", id, "'JCT', 'JC'", true, true);
        await JugesAsync(fin, "Dernier juge suppleant remplace", id, "'JCS'", true, true);
    }

    private async Task JugesAsync(FluxXml.Noeud etape, string operation, int idPc, string fonctions, bool finMission, bool dernier)
    {
        var juges = await Lignes($"""
            SELECT e.ETJCM_ID_ETJCM, j.JUG_ID_JUG, j.JUG_CIVILITE, j.JUG_NOM, j.JUG_PRENOM
            FROM v2.ETRE_JUGE_COMM AS e INNER JOIN v2.JUGE AS j ON j.JUG_ID_JUG = e.ETJCM_ID_JUG
            WHERE e.ETJCM_ID_PRCLL = @p AND e.ETJCM_FONCTION_PC IN ({fonctions}) AND ISNULL(e.ETJCM_FIN_MISSION, 0) = @f
            ORDER BY e.ETJCM_NUM_ORDRE, e.ETJCM_ID_ETJCM
            """, ("@p", idPc), ("@f", finMission));
        // « Dernier … remplace » : une operation au plus (cardinalite 0..1), la premiere ligne du sequenceur (NUM_ORDRE) -- PC 24602 de RIG_DEV :
        // DEYMONNAZ (NUM_ORDRE 2) et non DENU (3).
        if (dernier && juges.Count > 1) juges = [juges[0]];
        foreach (var j in juges)
            etape.Operation(operation).Ult("Id etre juge comm", T(j, "ETJCM_ID_ETJCM")).Ult("id juge", T(j, "JUG_ID_JUG"))
                .Ult("civilité", await Reference("CIVILITE", "CIVILITE", T(j, "JUG_CIVILITE")))
                .Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(j, "JUG_CIVILITE"), "ABREGE_EDIT"))
                .Ult("nom", T(j, "JUG_NOM")).Ult("prenom", T(j, "JUG_PRENOM"));
    }

    private async Task MandatairesPcAsync(FluxXml.Noeud etape, string operation, int idPc, string fonctions, string colonne = "GRRPC_ID_PRCLL")
    {
        foreach (var m in await Lignes($"""
                SELECT g.GRRPC_ID_GRRPC, g.GRRPC_FONCTION_PC, g.GRRPC_CODE_MISSION, m.MNDPC_ID_MNDPC, m.MNDPC_CIVILITE, m.MNDPC_NOM, m.MNDPC_COMPLEMENT_NOM, m.MNDPC_ID_ADRBS
                FROM v2.GERER_PC AS g INNER JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
                WHERE g.{colonne} = @p AND g.GRRPC_FONCTION_PC IN ({fonctions}) AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0
                ORDER BY g.GRRPC_NUM_ORDRE, g.GRRPC_ID_GRRPC
                """, ("@p", idPc)))
            etape.Operation(operation).Ult("Id gérer PC", T(m, "GRRPC_ID_GRRPC")).Ult("id mandataire PC", T(m, "MNDPC_ID_MNDPC"))
                .Ult("fonction PC", await Reference("FONCTION_PC", "FONCTIONPC", T(m, "GRRPC_FONCTION_PC")))
                .Ult("code mission", await Reference("CODE_MISSION", "CODEMISSIO", T(m, "GRRPC_CODE_MISSION")))
                .Ult("civilité", await Reference("CIVILITE", "CIVILITE", T(m, "MNDPC_CIVILITE")))
                .Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(m, "MNDPC_CIVILITE"), "ABREGE_EDIT"))
                .Ult("nom", T(m, "MNDPC_NOM")).Ult("complement nom", T(m, "MNDPC_COMPLEMENT_NOM")).Ult("Adresse", await AdresseLigne(m["MNDPC_ID_ADRBS"]));
    }

    /// <summary>Etape « Affichage Dirigeant PC » (ou « Affichage Dirigeant PRV ») : le premier dirigeant (NUM_ORDRE 1) et les suivants ; la macro
    /// « gestion PM PP » n'ecrit que la denomination d'un dirigeant PM, sinon sa civilite et ses noms.</summary>
    public async Task DirigeantsAsync(string libelle, string colonne, int? idEntite)
    {
        var etape = Flux.Etape(libelle);
        if (idEntite is not int id) return;
        foreach (var d in await Lignes($"""
                SELECT DRGPC_ID_DRGPC, DRGPC_NUM_ORDRE, DRGPC_CIVILITE, DRGPC_NOM_USAGE, DRGPC_PATRONYME, DRGPC_PRENOMS, DRGPC_DENOMINATION, DRGPC_FONCTION_DIRIGEANT,
                       DRGPC_ID_ADRBS
                FROM v2.DIRIGEANT_PC WHERE {colonne} = @e ORDER BY DRGPC_NUM_ORDRE, DRGPC_ID_DRGPC
                """, ("@e", id)))
        {
            var op = etape.Operation(T(d, "DRGPC_NUM_ORDRE") == "1" ? "Premier Dirigeant" : "Dirigeant Suivant")
                .Ult("ID_DRGPC : ID Dirigeant", T(d, "DRGPC_ID_DRGPC"));
            var civilite = T(d, "DRGPC_CIVILITE");
            if (civilite == "PM") op.Ult("Denomination", T(d, "DRGPC_DENOMINATION"));
            else
            {
                op.Ult("Civilite", await Reference("CIVILITE", "CIVILITE", civilite)).Ult("Nom Usage", T(d, "DRGPC_NOM_USAGE"))
                  .Ult("Patronyme", T(d, "DRGPC_PATRONYME")).Ult("Prenoms", T(d, "DRGPC_PRENOMS"));
                if (civilite.Length == 0) op.Ult("Denomination", T(d, "DRGPC_DENOMINATION"));
            }
            op.Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", civilite, "ABREGE_EDIT"))
              .Ult("Fonction Dirigeant", await Reference("FONCTION_DIRIGEANT", "FONCTIONDI", T(d, "DRGPC_FONCTION_DIRIGEANT")))
              .Ult("Adresse", await AdresseLigne(d["DRGPC_ID_ADRBS"]));
        }
    }

    // ------------------------------------------------------------------------------------------------------------- PREVENTION

    /// <summary>Etape « Affichage Prevention » : « Infos Prevention » (la prevention de la tete de branche 2R, rien sans elle) et « Entreprise de
    /// la Prevention » (2R8, ecrite meme vide) ; « Organes de la prévention » : les mandataires ad hoc et conciliateurs en mission.</summary>
    public async Task PreventionAsync(int? idPrevention)
    {
        var etape = Flux.Etape("Affichage Prevention");
        var p = idPrevention is int id ? await Ligne("""
            SELECT PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE, PREVE_TYPE_PRV, PREVE_ID_ADRBS, PREVE_ID_RPRTR FROM v2.PREVENTION WHERE PREVE_ID_PREVE = @id
            """, ("@id", id)) : null;
        if (p is not null)
            etape.Operation("Infos Prevention").Ult("ID prevention", T(p, "PREVE_ID_PREVE")).Ult("Num Prevention", T(p, "PREVE_NUM_PRV"))
                .Ult("Nom Affaire", T(p, "PREVE_NOM_AFFAIRE")).Ult("Lib Type Prevention", await Reference("TYPE_PRV", "TYPEPRV", T(p, "PREVE_TYPE_PRV")))
                .Ult("Adresse Ligne", await AdresseLigne(p["PREVE_ID_ADRBS"]));
        await EntrepriseAsync(etape.Operation("Entreprise de la Prevention"), p?.GetValueOrDefault("PREVE_ID_RPRTR"));
        var organes = Flux.Etape("Organes de la prévention");
        if (p is not null) await MandatairesPcAsync(organes, "Mandataire adhoc ou conciliateur", (int)p["PREVE_ID_PREVE"]!, "'MAH', 'CON'", "GRRPC_ID_PREVE");
    }
}
