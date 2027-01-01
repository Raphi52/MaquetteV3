using RigV3.Serveur.Socle.EcransGeneres;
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
/// Une adresse est celle de la base V3 (rcs.Adresse, memes identifiants que l'ADRESSE_BASE de RIG v2), une entreprise rcs.Identite.
/// </summary>
internal sealed partial class ExtractionJudiciaire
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

    /// <summary>L'extraction de l'edition <paramref name="e"/> : sa demande d'edition relue dans la base V3 (destinataire, parametres).
    /// <paramref name="tetes"/> : les entites par code de sequenceur quand la demande n'en porte pas (un courrier ecrit depuis un dossier, <see cref="CourriersNeufs"/>).</summary>
    public static async Task<ExtractionJudiciaire> OuvrirAsync(SqlConnection cn, MoteurModelesHtml.Edition e, string libelle, DateTime maintenant, CancellationToken ct,
                                                               Dictionary<string, List<string>>? tetes = null)
    {
        var dossier = tetes ?? await FluxModelesHtml.DossierDemandeAsync(cn, e.IdDemande, ct);
        var de = await FluxModelesHtml.LigneAsync(cn, """
            SELECT ISNULL(DMNED_CODE_ENTITE_DESTINATAIRE, '') AS Code, ISNULL(DMNED_VALEUR_ID_DESTINATAIRE, '') AS Valeur FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id
            """, ct, ("@id", e.Id));
        var liste = MoteurModelesHtml.ListeParametres(e.Liste);
        var destination = tetes is null ? FluxModelesHtml.Texte(de?["Code"]).Trim() : CourriersNeufs.DestinataireLibre;
        return new ExtractionJudiciaire(cn, e, libelle, maintenant, dossier, destination, FluxModelesHtml.Texte(de?["Valeur"]).Trim(),
                                        liste.GetValueOrDefault("MODE_ENVOI", "").Trim(), ct);
    }

    // ------------------------------------------------------------------------------------------------------------- ENTITES

    /// <summary>GetTeteDeBranche : le premier objet de cette sorte que la demande concerne (<see cref="DemandesRcs"/>). Une sorte inconnue, un code de RIG v2 par exemple, est une erreur : elle rendrait
    /// sinon un document vide sans rien dire.</summary>
    public int? Tete(string nature)
    {
        _ = DemandesRcs.ColonneDe(nature);
        return _dossier.TryGetValue(nature, out var l) && int.TryParse(l[0], out var id) ? id : null;
    }

    /// <summary>L'evenement de la demande : celui dont l'edition est la source (EVT_PROC, EVNPR_NUMERO_SOURCE), sinon la tete de branche 2V. Deux
    /// feuilles d'une meme demande ont chacune leur evenement en source ; DOSSIER_DEMANDE n'en garde qu'un (lot 1 : demande 7036610 de RIG_DEV, 2V = 1718563, l'edition 4435248 imprime l'evenement 1718564).</summary>
    public async Task<int?> EvenementAsync()
    {
        if (Edition.EntiteSource.Equals("EVT_PROC", StringComparison.OrdinalIgnoreCase) && Edition.IdSource.Length > 0
            && await Scalaire("SELECT Id AS EVNPR_ID_EVNPR FROM pcol.Evenement WHERE NumeroSource = @s", ("@s", Edition.IdSource)) is int id)
            return id;
        return Tete(DemandesRcs.Evenement);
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

    /// <summary>L'ULT FORMATADR sur plusieurs lignes, separees par « ;cr;;lf; » (<see cref="FluxModelesHtml.AdresseAsync"/>). <paramref name="espaceApresVoie"/> : le gabarit
    /// « cartouche » d'un dirigeant ou d'une partie de compte d'expertise, qui porte une espace apres le nom de voie.</summary>
    public async Task<string> AdresseLignes(object? idAdresse, bool espaceApresVoie = false)
        => idAdresse is int id ? (await FluxModelesHtml.AdresseAsync(_cn, id, espaceApresVoie ? FluxModelesHtml.AdresseCartouche : FluxModelesHtml.AdresseLignes, _ct))
            .Replace("\r\n", ";cr;;lf;", StringComparison.Ordinal) : "";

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
        var demande = Edition.IdDemande is { } d ? await Ligne("""
            SELECT d.NumeroDemande AS DMND_NUM_DEMANDE, u.Nom, u.Prenom, COALESCE(NULLIF(u.Initiales, ''), UPPER(LEFT(u.Prenom, 1) + LEFT(u.Nom, 1))) AS Initiales FROM rcs.Demande AS d LEFT JOIN soc.Compte AS u ON u.Id = d.IdCompte WHERE d.Id = @d
            """, ("@d", d)) : null;
        op.Ult("Numero Demande", T(demande, "DMND_NUM_DEMANDE")).Ult("Nom Utilisateur", T(demande, "Nom")).Ult("Prenom Utilisateur", T(demande, "Prenom"))
          .Ult("Initiales Utilisateur", T(demande, "Initiales"));
        op.Ult("Date en Clair", DateClaire(Maintenant)).Ult("Date hier", DateClaire(Maintenant.AddDays(-1)));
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
            SELECT g.SuiteAdresse, g.NumeroVoie, g.ComplementNumero, g.TypeVoie, g.NomVoie,
                   g.BoitePostale, g.CodePostal, g.LocalitePostale, g.Cedex,
                   g.PiedPageLigne1, g.PiedPageLigne2,
                   g.PiedPageLigne3, g.Ville,
                   t.NomGreffeMinuscule, t.NomGreffeMajuscule, t.NomTribunalMinuscule, t.NomTribunalMajuscule
            FROM ref.Greffe AS g LEFT JOIN ref.TypeGreffe AS t ON t.Code = g.TypeGreffe
            WHERE g.Code = @c
            """, ("@c", code));
        static string Min(string s) => s.ToLower(FluxModelesHtml.Fr).Replace("economique", "économique", StringComparison.Ordinal);
        op.Ult("GTMC majuscule", T(g, "NomGreffeMajuscule")).Ult("GTMC minuscule sauf premiere lettre", T(g, "NomGreffeMinuscule"))
          .Ult("GTMC minuscule", Min(T(g, "NomGreffeMinuscule"))).Ult("TMC majuscule", T(g, "NomTribunalMajuscule"))
          .Ult("TMC minuscule sauf premiere lettre", T(g, "NomTribunalMinuscule")).Ult("TMC minuscule", Min(T(g, "NomTribunalMinuscule")));

        // « Adresse Greffe » : les champs de l'adresse mis bout a bout, leurs espaces gardees ; le type de voie en clair, « BP » et « Cedex » s'ils sont saisis.
        op.Ult("Adresse Greffe", string.Join(" ", T(g, "NumeroVoie"), T(g, "ComplementNumero"), FluxModelesHtml.Texte(await Scalaire("SELECT Libelle FROM ref.TypeVoie WHERE Code = @t", ("@t", T(g, "TypeVoie")))),
            T(g, "NomVoie"), T(g, "SuiteAdresse"), T(g, "CodePostal"), T(g, "LocalitePostale")) + (T(g, "BoitePostale").Length > 0 ? " BP " + T(g, "BoitePostale") : "")
            + (T(g, "Cedex").Length > 0 ? " Cedex " + T(g, "Cedex") : ""));

        // ULT_ADREXPPLI : l'adresse d'expediteur de la plieuse, « suite|numero complement type voie BP n|code postal localite Cedex n ».
        string Champ(string c, string avant = "", string apres = " ") => g is null || g.GetValueOrDefault(c) is null ? "" : avant + T(g, c) + apres;
        var expediteur = g is null ? "" : Champ("SuiteAdresse", "", "|") + Champ("NumeroVoie") + Champ("ComplementNumero")
            + Champ("TypeVoie") + Champ("NomVoie") + Champ("BoitePostale", "BP ", "") + "|"
            + Champ("CodePostal", "", "") + " " + Champ("LocalitePostale", "", "") + " " + Champ("Cedex", "Cedex ", "");
        op.Ult("Adresse expediteur plieuse", expediteur.Trim());

        // ULT_PIEDPAGJUD : les trois lignes de pied de page du greffe separees par « | », sinon l'en-tete 2 de PARAM_EDITIONS.
        var pied = string.Join("|", new[] { "PiedPageLigne1", "PiedPageLigne2",
                                            "PiedPageLigne3" }.Select(c => T(g, c)).Where(x => x.Length > 0));
        if (g is not null && pied.Trim().Length == 0) pied = T(p, "PRMED_ADRESSE_ENTETE2");
        op.Ult("Pied de page", g is null ? "" : pied.Trim());

        // ULT_NOTIFPCEXT : pour un etablissement exterieur destinataire, la mention de la notification par voie electronique si son greffe la recoit.
        var notification = "";
        if (CodeDestination == "ETSEXT" && ValeurDestination.Length > 0
            && await Scalaire("SELECT ANotificationEdiPc FROM ref.Greffe WHERE Code = @c", ("@c", ValeurDestination)) is true)
            notification = "ATTENTION : cette notification a été transmise par voie électronique.";
        op.Ult("Texte notification HR papier ou EDI", notification);
    }

    // ------------------------------------------------------------------------------------------------------------- INSTANCE

    /// <summary>Etape « Instance » (INS2), operation « Instance » : l'instance de la tete de branche 2J ; rien sans elle.</summary>
    public async Task InstanceAsync(int? idInstance, bool ecriteSansInstance = false, string? dateAudience = null)
    {
        var etape = Flux.Etape("Instance");
        if (idInstance is not int id)
        {
            // EDIT_EP, EDIT_PC, EDIT_BODAC : l'operation « Instance » (ID_INSTN, chargee par script) est ecrite sans instance ; « Date Decision » y prend alors la
            // derniere date prevue des decisions des instances de la PC (script « Date Decision », branche GetTeteDeBranche(DemandesRcs.Procedure)).
            if (ecriteSansInstance)
                etape.Operation("Instance").Ult("ID_INSTN : ID instance", "").Ult("n° de rôle", "").Ult("Num role", "").Ult("nom courant du dossier", "").Ult("audience future", "").Ult("Dev Edition Contradictoire", "").Ult("Developpe Code Acte Proc", "")
                    .Ult("Date Decision", Tete(DemandesRcs.Procedure) is int pc ? FluxModelesHtml.Texte(await Scalaire("""
                        SELECT MAX(d.DatePrevue) FROM pcol.Decision AS d INNER JOIN pcol.Instance AS i ON d.IdInstance = i.Id WHERE i.IdProcedure = @p
                        """, ("@p", pc))) : "").Ult("Date Audience", dateAudience ?? await DateAudienceDeLaPcAsync());
            return;
        }
        var i = await Ligne("""
            SELECT Id AS INSTN_ID_INSTN, NumeroRole AS INSTN_NUM_ROLE, NomCourant AS INSTN_NOM_COURANT, NatureAffaire AS INSTN_NATURE_AFFAIRE, TypeActeProcedure AS INSTN_CODE_ACTE_PROCE, IdProcedure AS INSTN_ID_PRCLL, IdPrevention AS INSTN_ID_PREVE, DatePremiereAudience AS INSTN_PREMIERE_AUDIENCE,
                   TypeAffaire AS INSTN_CODE_AFFAIRE, TexteActe AS INSTN_TEXTE_ACTE, DateSaisine AS INSTN_DATE_SAISINE_GREFFE, DateActe AS INSTN_DATE_ACTE, DateEnrolement AS INSTN_DATE_ENROLEMENT, NumeroRepertoire AS INSTN_NUM_REP_GENERAL, IdAffaire AS INSTN_ID_AFFRE,
                   IdInstancePrincipale AS INSTN_ID_INSTN_INSTANCE_PRINCIPA, NoteAudience AS INSTN_NOTE_AUDIENCE, DateDebutCalendrier AS INSTN_DATE_DEBUT_CAL
            FROM pcol.Instance WHERE Id = @id
            """, ("@id", id));
        if (i is null) return;
        var op = etape.Operation("Instance");
        op.Ult("2J - INSTANCE", id.ToString(CultureInfo.InvariantCulture)).Ult("n° de rôle", T(i, "INSTN_NUM_ROLE")).Ult("Num role", T(i, "INSTN_NUM_ROLE"))
          .Ult("nom courant du dossier", T(i, "INSTN_NOM_COURANT"))
          .Ult("nature affaire dev", await Reference("NATURE_AFFAIRE", "NATUREAFFA", T(i, "INSTN_NATURE_AFFAIRE")))
          .Ult("code acte introductif dev", await Reference("CODE_ACTE_PROCE", "CODEACTEPR", T(i, "INSTN_CODE_ACTE_PROCE")))
          .Ult("date première audience", T(i, "INSTN_PREMIERE_AUDIENCE")).Ult("date saisine tribunal", T(i, "INSTN_DATE_SAISINE_GREFFE"))
          .Ult("date acte introductif", T(i, "INSTN_DATE_ACTE")).Ult("date enrôlement", T(i, "INSTN_DATE_ENROLEMENT")).Ult("n° de répertoire", T(i, "INSTN_NUM_REP_GENERAL"));
        await InstanceCalculeeAsync(op, i);
        await InstanceRareAsync(op, id, i);
        op.Ult("ModeEnvoi", FluxModelesHtml.Texte(await Scalaire("SELECT R_MODEENVOI_DEVELOPPE_EDIT FROM v2.MODE_ENVOI WHERE R_MODEENVOI_VALEUR = @m",
                                                                  ("@m", ModeEnvoi.Length > 0 ? ModeEnvoi : "LS"))));

        // Les audiences de l'instance (scripts « audience future », « audience future sans le jour », « audience future jour mois », « 1re audience »).
        const string jours = """
            CASE DATENAME(WEEKDAY, CONVERT(datetime, DateAudience, 103)) WHEN 'Sunday' THEN 'Dimanche' WHEN 'Monday' THEN 'Lundi' WHEN 'Tuesday' THEN 'Mardi'
                 WHEN 'Wednesday' THEN 'Mercredi' WHEN 'Thursday' THEN 'Jeudi' WHEN 'Friday' THEN 'Vendredi' WHEN 'Saturday' THEN 'Samedi' END
            """;
        const string heure = "CASE WHEN p.HeureAppel IS NULL OR p.HeureAppel = '' THEN REPLACE(a.Heure, ':', 'h') ELSE REPLACE(p.HeureAppel, ':', 'h') END";
        const string derniere = """
             FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id LEFT OUTER JOIN pcol.Chambre AS c ON a.Chambre = c.Code
             LEFT OUTER JOIN pcol.Juge ON a.IdJuge = Juge.Id WHERE p.IdInstance = @i ORDER BY a.DateAudience DESC, a.Heure DESC
            """;
        op.Ult("audience future", FluxModelesHtml.Texte(await Scalaire($"""
            SELECT TOP 1 CASE EstAudience
                WHEN 1 THEN 'à l''audience du ' + {jours} + ' ' + CONVERT(varchar(10), DateAudience, 103) + ' à ' + {heure} + ', ' + LibelleDeveloppe
                ELSE 'au cabinet de ' + ISNULL(Juge.Civilite, ' ') + ' ' + ISNULL(Juge.Patronyme, ' ') + ', le ' + {jours} + ' ' + CONVERT(varchar(10), DateAudience, 103) + ' à ' + {heure}
            END {derniere}
            """, ("@i", id))));
        op.Ult("audience future sans le jour", FluxModelesHtml.Texte(await Scalaire($"""
            SELECT TOP 1 CASE EstAudience
                WHEN 1 THEN 'à l''audience du ' + CONVERT(varchar(10), DateAudience, 103) + ' à ' + {heure} + ', ' + LibelleDeveloppe
                ELSE 'au cabinet de ' + ISNULL(Juge.Civilite, ' ') + ' ' + ISNULL(Juge.Patronyme, ' ') + ', le ' + CONVERT(varchar(10), DateAudience, 103) + ' à ' + {heure}
            END {derniere}
            """, ("@i", id))));
        op.Ult("audience future jour mois", FluxModelesHtml.Texte(await Scalaire($"""
            SELECT TOP 1 LOWER({jours}) + ' ' + DATENAME(DAY, CONVERT(datetime, DateAudience, 103)) + ' '
                + CASE DATENAME(MONTH, CONVERT(datetime, DateAudience, 103)) WHEN 'January' THEN 'janvier' WHEN 'February' THEN 'février' WHEN 'March' THEN 'mars'
                       WHEN 'April' THEN 'avril' WHEN 'May' THEN 'mai' WHEN 'June' THEN 'juin' WHEN 'July' THEN 'juillet' WHEN 'August' THEN 'août'
                       WHEN 'September' THEN 'septembre' WHEN 'October' THEN 'octobre' WHEN 'November' THEN 'novembre' WHEN 'December' THEN 'décembre' END
                + ' ' + DATENAME(YEAR, CONVERT(datetime, DateAudience, 103)) + ' à ' + {heure} {derniere}
            """, ("@i", id))));
        op.Ult("1re audience", FluxModelesHtml.Texte(await Scalaire("""
            SELECT TOP 1 CONVERT(varchar(10), a.DateAudience, 103) + ', ' + c.Libelle
            FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id
            LEFT OUTER JOIN pcol.Chambre AS c ON a.Chambre = c.Code
            WHERE a.EstAudience = 1 AND p.IdInstance = @i ORDER BY a.DateAudience, a.Heure
            """, ("@i", id))));
        op.Ult("Date Audience", dateAudience ?? await DateAudienceDeLaPcAsync());
        op.Ult("num PC", FluxModelesHtml.Texte(await Scalaire("""
            SELECT p.NumeroProcedure AS PRCLL_NUM_PC FROM pcol.Instance AS i INNER JOIN pcol.ProcedureCollective AS p ON i.IdProcedure = p.Id WHERE i.Id = @i
            """, ("@i", id))));
        op.Ult("num PRV", FluxModelesHtml.Texte(await Scalaire("""
            SELECT p.NumeroPrevention AS PREVE_NUM_PRV FROM pcol.Instance AS i INNER JOIN pcol.Prevention AS p ON i.IdPrevention = p.Id WHERE i.Id = @i
            """, ("@i", id))));
        op.Ult("Date Decision", FluxModelesHtml.Texte(await Scalaire("SELECT MAX(DatePrevue) FROM pcol.Decision WHERE IdInstance = @i", ("@i", id))));
        op.Ult("juge du cabinet futur", FluxModelesHtml.Texte(await Scalaire("""
            SELECT TOP 1 ISNULL(Juge.Civilite + ' ', '') + Juge.Patronyme FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id
            INNER JOIN pcol.Juge ON a.IdJuge = Juge.Id WHERE p.IdInstance = @i ORDER BY a.DateAudience DESC, a.Heure DESC
            """, ("@i", id))));
        op.Ult("date 1er appel", FluxModelesHtml.Texte(await Scalaire("""
            SELECT TOP 1 CONVERT(varchar(10), a.DateAudience, 103) FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id
            WHERE p.IdInstance = @i ORDER BY a.DateAudience, a.Heure
            """, ("@i", id))));
        op.Ult("code affaire dev", await Reference("CODE_AFFAIRE", "CODEAFFAIR", T(i, "INSTN_CODE_AFFAIRE"))).Ult("texte acte introductif", T(i, "INSTN_TEXTE_ACTE"));
        await JugesDeLInstanceAsync(etape, id, "Juge en charge", "PRINC", "Juge en Charge");
        await JugesDeLInstanceAsync(etape, id, "Juge MARD de l'instance", "MARD", "Juge MARD");
    }

    /// <summary>« Date Audience » : la derniere audience de l'instance « F » (la procedure elle-meme) la plus recente de la PC (2P) ; vide sans PC.</summary>
    private async Task<string> DateAudienceDeLaPcAsync() => Tete(DemandesRcs.Procedure) is int pc ? FluxModelesHtml.Texte(await Scalaire("""
        SELECT MAX(a.DateAudience) FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id
        WHERE p.IdInstance = (SELECT TOP (1) Id FROM pcol.Instance WHERE NumeroRole LIKE '%f%' AND IdProcedure = @p ORDER BY DateEnrolement DESC)
        """, ("@p", pc))) : "";

    // ------------------------------------------------------------------------------------------------------------- PARTIES

    /// <summary>Etapes « Partie demandeur » (D), « Partie défendeur » (F), « Partie intervenant » (I) : une etape par partie de l'instance dont le
    /// qualifiant commence par <paramref name="qualifiant"/> (filtre « [QUALIF_PARTIE]=D* » pose par « changer filtre »), avec ses mandataires
    /// postulant (2J15) et plaidant (2J16) ; sans partie, l'etape et ses seules proprietes.</summary>
    public async Task PartiesAsync(string libelle, string qualifiant, int? idInstance, int? numOrdre = null)
    {
        var parties = idInstance is int id
            ? await Lignes("""
                SELECT Id AS PRT_ID_PRT, Ordre AS PRT_NUM_ORDRE, Civilite AS PRT_CIVILITE, Denomination AS PRT_DESIGNATION, QualitePartie AS PRT_QUALIF_PARTIE, ReferencesPartie AS PRT_REFERENCES, ModePresentation AS PRT_MODE_PRESENTATION, Siren AS PRT_SIREN,
                       FormeJuridique AS PRT_FORME_JURIDIQUE_UTI, IdAdresse AS PRT_ID_ADRBS, IdPostulant AS PRT_ID_MNDTR_POS, IdPlaidant AS PRT_ID_MNDTR_PLAI, Abrege AS PRT_ABREGE, IdDossierRcs AS PRT_ID_DSRCS, CodeGreffe AS PRT_CODE_GREFFE
                FROM pcol.PartieNommee WHERE IdInstance = @i AND QualitePartie LIKE @q AND (@n = 0 OR Ordre = @n) ORDER BY Ordre, Id
                """, ("@i", id), ("@q", qualifiant + "%"), ("@n", numOrdre ?? 0))
            : [];
        if (parties.Count == 0) { Proprietes(Flux.Etape(libelle), qualifiant); return; }
        var rang = 0;
        foreach (var p in parties)
        {
            rang++;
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
                .Ult("Adresse", await AdresseLignes(p["PRT_ID_ADRBS"])).Ult("Adresse Ligne", await AdresseLigne(p["PRT_ID_ADRBS"]))
                .Ult("RCS greffe ou identifiée et siren", await RcsOuIdentifieeAsync(p, siren))
                // L'enumeration des parties : « A, B et C ».
                .Ult("Rajouter \", \" ou \" et \" ou rien", rang == parties.Count ? "" : rang == parties.Count - 1 ? " et " : ", ");
            await MandataireAsync(etape, "mandataire postulant", "2J15 mandataire postulant", p["PRT_ID_MNDTR_POS"]);
            await MandataireAsync(etape, "mandataire plaidant", "2J16 mandataire plaidant", p["PRT_ID_MNDTR_PLAI"]);
        }
    }

    /// <summary>ULT_PRT_RCSNI (Bin Ult Dot Net\ULT_STHEVENON_NET) : « RCS ville siren » pour une partie rattachee a un dossier RCS ou a un greffe, « identifié(e) sous le
    /// numéro siren » sinon ; vide sans dossier ni SIREN.</summary>
    private async Task<string> RcsOuIdentifieeAsync(Dictionary<string, object?> partie, string siren)
    {
        var greffe = T(partie, "PRT_CODE_GREFFE").Trim();
        if (partie["PRT_ID_DSRCS"] is null && (siren.Length == 0 || greffe.Length == 0)) return siren.Length == 0 ? "" : " identifié(e) sous le numéro " + Siren(siren);
        var ville = FluxModelesHtml.Texte(await Scalaire("SELECT Ville FROM ref.Greffe WHERE Code = @c", ("@c", greffe.Length > 0 ? greffe : await CodeGreffeAsync())));
        return " RCS " + ville + (siren.Length > 0 ? " " + Siren(siren) : "");
    }

    private static void Proprietes(FluxXml.Noeud etape, string qualifiant)
        => etape.Operation("Propriétés de l'étape partie").Ult("Extraire propriété étape", "").Ult("Propriété qualifiant partie", qualifiant)
               .Ult("Propriété num ordre", "").Ult("changer filtre", "");

    private async Task MandataireAsync(FluxXml.Noeud etape, string operation, string sequenceur, object? id)
    {
        if (id is not int idM) return;
        var m = await Ligne("SELECT Abrege AS MNDTR_ABREGE, Civilite AS MNDTR_CIVILITE, Denomination AS MNDTR_NOM, IdAdresse AS MNDTR_ID_ADRBS FROM pcol.AvocatNomme WHERE Id = @id", ("@id", idM));
        if (m is null) return;
        var c = T(m, "MNDTR_CIVILITE");
        etape.Operation(operation).Ult(sequenceur, idM.ToString(CultureInfo.InvariantCulture)).Ult("ID_MNDTR : ID mandataire", idM.ToString(CultureInfo.InvariantCulture))
            .Ult("abrégé", T(m, "MNDTR_ABREGE")).Ult("civilité", CiviliteSansPm(c)).Ult("civilité dev", await Reference("CIVILITE", "CIVILITE", c))
            .Ult("nom", T(m, "MNDTR_NOM"));
        if (operation == "mandataire postulant")
            etape.Dernier.Ult("Adresse postulant", await AdresseLignes(m["MNDTR_ID_ADRBS"])).Ult("Adresse Ligne postulant", await AdresseLigne(m["MNDTR_ID_ADRBS"])).Ult("représenté par", "représenté par");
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
        var info = await Ligne("SELECT TOP (1) NomCompletCourAppel, AdresseCourAppel FROM ref.InformationGreffe");
        etape.Operation("cour appel").Ult("nom complet cour appel", T(info, "NomCompletCourAppel")).Ult("adresse cour appel", T(info, "AdresseCourAppel"));
    }

    private bool Est(string codes) => codes.Contains(';' + CodeDestination + ';', StringComparison.Ordinal);

    /// <summary>Le script de « civilité abrégé » : le code de civilite du destinataire, et la civilite developpee ou la formule de politesse qu'il
    /// pose lui-meme pour un juge, un mandataire de la PC ou un destinataire institutionnel.</summary>
    private async Task<(string Civilite, string Developpee, string Politesse)> CiviliteDestinataireAsync()
    {
        var v = ValeurDestination;
        async Task<string> Lire(string sql) => FluxModelesHtml.Texte(await Scalaire(sql, ("@v", v)));
        if (Est(";PART_D;PART_F;PART_I;PART_DJ;PART_FJ;PART_IJ;")) return (await Lire("SELECT Civilite AS PRT_CIVILITE FROM pcol.PartieNommee WHERE NumeroSource = @v"), "", "");
        if (Est(";PART_AVD;PART_AVF;PART_AVI;PART_AVDJ;PART_AVFJ;PART_AVIJ;"))
            return (v.Contains('-', StringComparison.Ordinal) ? await Lire("SELECT Civilite AS PRT_CIVILITE FROM pcol.PartieNommee WHERE NumeroSource = @v")
                                                              : await Lire("SELECT Civilite AS MNDTR_CIVILITE FROM pcol.AvocatNomme WHERE CONVERT(varchar(20), Id) = @v"), "", "");
        if (Est(";PARTIE_D;PARTIE_F;PARTIE_I;")) return (await Lire("SELECT Civilite AS PRT_CIVILITE FROM pcol.PartieNommee WHERE CONVERT(varchar(20), Id) = @v"), "", "");
        if (Est(";PART_POD;PART_PODJ;PART_POF;PART_POFJ;PART_POI;PART_POIJ;PART_PLD;PART_PLDJ;PART_PLF;PART_PLFJ;PART_PLI;PART_PLIJ;"))
            return (await Lire("SELECT Civilite AS MNDTR_CIVILITE FROM pcol.AvocatNomme WHERE CONVERT(varchar(20), Id) = @v"), "", "");
        if (Est(";JCT;JCS;JCP;") || Est(";JC;"))
        {
            var c = await Lire("SELECT Civilite AS JUG_CIVILITE FROM pcol.Juge WHERE CONVERT(varchar(20), Id) = @v");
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
        // Un courrier cree dans l'application : son destinataire est saisi librement, sans fiche dont lire la civilite.
        if (Est($";{CourriersNeufs.DestinataireLibre};")) return ("", "Madame, Monsieur", "Je vous prie d'agréer, Madame, Monsieur, mes salutations distinguées.");
        if (Est(";DELP;RSAL;E;EPRV;")) return (await Lire("SELECT Civilite FROM pcol.EntourageProcedure WHERE NumeroSource = @v"), "", "");
        if (Est(";IPC;COMP;HUI;CTRL;EXPPC;")) return (await Lire("SELECT Civilite FROM pcol.IntervenantProcedure WHERE NumeroSource = @v"), "", "");
        if (Est(";DIR;PDIR;")) return (await Lire("SELECT Civilite FROM pcol.DirigeantProcedure WHERE NumeroSource = @v"), "", "");
        if (Est(";CREAN;")) return (await Lire("SELECT Civilite FROM pcol.CreanceNommee WHERE CONVERT(varchar(20), Id) = @v"), "", "");
        if (Est(";PC;"))
            return (await Lire("SELECT e.Civilite FROM pcol.ProcedureCollective AS p INNER JOIN rcs.Identite AS e ON e.Id = p.IdIdentite WHERE p.NumeroSource = @v"), "", "");
        if (Est(";PRV;"))
            return (await Lire("SELECT e.Civilite FROM pcol.Prevention AS p INNER JOIN rcs.Identite AS e ON e.Id = p.IdIdentite WHERE p.NumeroSource = @v"), "", "");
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
        var instance = Tete(DemandesRcs.Instance)?.ToString(CultureInfo.InvariantCulture) ?? "";
        async Task<string> Lire(string sql) => FluxModelesHtml.Texte(await Scalaire(sql, ("@v", v), ("@i", instance)));
        if (Est(";PART_D;PART_F;PART_I;PART_DJ;PART_FJ;PART_IJ;")) return await Lire("SELECT ReferencesPartie AS PRT_REFERENCES FROM pcol.Partie WHERE NumeroSource = @v");
        const string parPostulant = "SELECT ReferencesPartie AS PRT_REFERENCES FROM pcol.PartieNommee WHERE CONVERT(varchar(20), IdInstance) = @i AND CONVERT(varchar(20), IdPostulant) = @v";
        if (Est(";PART_POD;PART_POF;PART_POI;")) return await Lire(parPostulant);
        if (Est(";PART_PLD;PART_PLF;PART_PLI;"))
            return await Lire("SELECT ReferencesPartie AS PRT_REFERENCES FROM pcol.PartieNommee WHERE CONVERT(varchar(20), IdInstance) = @i AND CONVERT(varchar(20), IdPlaidant) = @v");
        if (Est(";PART_AVD;PART_AVF;PART_AVI;"))
            return v.Contains('-', StringComparison.Ordinal) ? await Lire("SELECT ReferencesPartie AS PRT_REFERENCES FROM pcol.Partie WHERE NumeroSource = @v") : await Lire(parPostulant);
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
            SELECT Id AS EVNPR_ID_EVNPR, TypeEvenement AS EVNPR_CODE_EVE_PRO, DateEvenement AS EVNPR_DATE, Texte AS EVNPR_TEXTE, TexteConvocation AS EVNPR_TEXTE_CONVOC, APieceNumerisee AS EVNPR_AVEC_PIECE_NUMERISE, Auteur AS EVNPR_AUTEUR,
                   NaturePiece AS EVNPR_NATURE_DOC_GED, TypeDeposant AS EVNPR_TYPE_DEPOSANT_GED, IdDeposant AS EVNPR_ID_DEPOSANT_GED, NomDeposant AS EVNPR_NOM_DEPOSANT_GED
            FROM pcol.Evenement WHERE Id = @id
            """, ("@id", id)) : null;
        var code = T(e, "EVNPR_CODE_EVE_PRO");
        var typeDeposant = T(e, "EVNPR_TYPE_DEPOSANT_GED");
        var idDeposant = T(e, "EVNPR_ID_DEPOSANT_GED");
        var nomDeposant = await NomDeposantAsync(typeDeposant, idDeposant, T(e, "EVNPR_NOM_DEPOSANT_GED"));
        var avecPiece = T(e, "EVNPR_AVEC_PIECE_NUMERISE");
        if (e is null) return;
        etape.Operation("EP source instance").Ult("2V evenement_procedure", T(e, "EVNPR_ID_EVNPR"))
            .Ult("code eve pro dev", await Reference("CODE_EVE_PRO", "CODEEVEPRO", code))
            .Ult("code eve pro exhaustif edition", await Reference("CODE_EVE_PRO", "CODEEVEPRO", code, "EXHAUSTIF_EDIT"))
            .Ult("date", T(e, "EVNPR_DATE")).Ult("texte", T(e, "EVNPR_TEXTE")).Ult("texte convoc", T(e, "EVNPR_TEXTE_CONVOC"))
            .Ult("avec pièce numérisée", avecPiece).Ult("Auteur", T(e, "EVNPR_AUTEUR")).Ult("nature doc", T(e, "EVNPR_NATURE_DOC_GED"))
            .Ult("lib nature doc", await LibelleGedAsync("NATURE_DOC", T(e, "EVNPR_NATURE_DOC_GED"))).Ult("lib type deposant", await LibelleGedAsync("DEPOSANT", typeDeposant))
            .Ult("type deposant", typeDeposant).Ult("id deposant GED", idDeposant).Ult("nom deposant", nomDeposant)
            .Ult("code barre", avecPiece == "1" ? "*JUDJ" + T(e, "EVNPR_ID_EVNPR").PadLeft(9, '0') + "*" : "");
    }

    /// <summary>Etape « Affichage EP » (EDIT_EP, EDIT_INS), operation « Infos EP » : l'evenement de la tete de branche 2V.</summary>
    public async Task AffichageEpAsync(int? idEvenement)
    {
        var etape = Flux.Etape("Affichage EP");
        if (idEvenement is not int id) return;
        var e = await Ligne("""
            SELECT Id AS EVNPR_ID_EVNPR, TypeEvenement AS EVNPR_CODE_EVE_PRO, DateEvenement AS EVNPR_DATE, Texte AS EVNPR_TEXTE, TexteNarratif AS EVNPR_TEXTE_NARRATIF, DatePact AS EVNPR_DATE_PACT, APieceNumerisee AS EVNPR_AVEC_PIECE_NUMERISE, NaturePiece AS EVNPR_NATURE_DOC_GED,
                   TypeDeposant AS EVNPR_TYPE_DEPOSANT_GED, IdDeposant AS EVNPR_ID_DEPOSANT_GED, NomDeposant AS EVNPR_NOM_DEPOSANT_GED
            FROM pcol.Evenement WHERE Id = @id
            """, ("@id", id));
        if (e is null) return;
        var dev = await Reference("CODE_EVE_PRO", "CODEEVEPRO", T(e, "EVNPR_CODE_EVE_PRO"));
        var op = etape.Operation("Infos EP").Ult("2V - evenement_procedure", T(e, "EVNPR_ID_EVNPR")).Ult("Code Eve Pro", T(e, "EVNPR_CODE_EVE_PRO"))
            .Ult("texte de la mention", T(e, "EVNPR_TEXTE_NARRATIF")).Ult("Texte", T(e, "EVNPR_TEXTE")).Ult("Date", T(e, "EVNPR_DATE"))
            .Ult("Date PA", T(e, "EVNPR_DATE_PACT")).Ult("Lib Dev Edition", dev).Ult("MAJ Lib Dev Edition", dev.ToUpper(FluxModelesHtml.Fr))
            .Ult("nature doc", T(e, "EVNPR_NATURE_DOC_GED")).Ult("lib nature doc", await LibelleGedAsync("NATURE_DOC", T(e, "EVNPR_NATURE_DOC_GED"))).Ult("type deposant", T(e, "EVNPR_TYPE_DEPOSANT_GED"))
            .Ult("lib type deposant", await LibelleGedAsync("DEPOSANT", T(e, "EVNPR_TYPE_DEPOSANT_GED")))
            .Ult("nom deposant", await NomDeposantAsync(T(e, "EVNPR_TYPE_DEPOSANT_GED"), T(e, "EVNPR_ID_DEPOSANT_GED"), T(e, "EVNPR_NOM_DEPOSANT_GED")))
            .Ult("code barre", T(e, "EVNPR_AVEC_PIECE_NUMERISE") == "1" ? "*JUDJ" + T(e, "EVNPR_ID_EVNPR").PadLeft(9, '0') + "*" : "");
        // « Poursuite Activite » : conditionnelle (non ecrite) sans date de poursuite d'activite.
        if (T(e, "EVNPR_DATE_PACT").Length > 0) op.Ult("Poursuite Activite", " autorisée jusqu'au " + T(e, "EVNPR_DATE_PACT"));
    }

    // ------------------------------------------------------------------------------------------------------------- DECISIONS, CHEFS, APPELS

    /// <summary>Etape « décision judiciaire » (DJ2) : la derniere decision de l'instance (NUM_ORDRE decroissant), chargee par script, ecrite meme
    /// vide ; et « Premiere Decision » (DJ2_1ERDJ) : la premiere decision de l'instance (sequenceur 2J5, une operation au plus). Celle-ci n'est une etape que d'EDIT_EPI et
    /// d'EDIT_DJ : ecrite dans EDIT_INS, elle ajoutait une date a G38DBEexeORDASTR1000 (edition 4447961).</summary>
    public async Task DecisionsAsync(int? idInstance, bool coutIp = false, bool premiere = false)
    {
        var decisions = idInstance is int id ? await Lignes(ColonnesDecision + " WHERE d.IdInstance = @i ORDER BY d.NumeroOrdre, d.Id", ("@i", id)) : [];
        if (premiere) await PremiereDecisionAsync(decisions);
        var derniere = decisions.Count == 0 ? null : decisions[^1];
        var etape = Flux.Etape("décision judiciaire");
        await DecisionAsync(etape.Operation("décision judiciaire").Ult("EV : charger dernière DJ", T(derniere, "DCJDC_ID_DCJDC")), derniere);
        if (derniere is null) return;
        if (coutIp) etape.Dernier.Ult("Cout IP", await CoutIpAsync(derniere));
        // « voie de recours IP » : l'opposition portee devant un autre greffe (I1408), la premiere ; l'operation n'est pas ecrite sans elle.
        if (await Ligne("""
                SELECT TOP 1 r.TypeRecours AS VRCRS_TYPE_RECOURS, r.Juridiction AS VRCRS_JURIDICTION_EXTERIEURE, x.NomTribunal AS R_JURIDICTIO_NOM_TRIBUNAL FROM pcol.VoieRecours AS r LEFT JOIN ref.Juridiction AS x ON x.Code = r.Juridiction
                WHERE r.IdDecision = @d AND r.TypeRecours = 'I1408' ORDER BY r.NumeroOrdre
                """, ("@d", derniere["DCJDC_ID_DCJDC"]!)) is { } recours && T(recours, "VRCRS_JURIDICTION_EXTERIEURE").Length > 0)
            etape.Operation("voie de recours IP").Ult("type recours", T(recours, "VRCRS_TYPE_RECOURS")).Ult("code juridiction extérieure", T(recours, "VRCRS_JURIDICTION_EXTERIEURE"))
                .Ult("libellé juridiction extérieure", T(recours, "R_JURIDICTIO_NOM_TRIBUNAL"));
    }

    /// <summary>« Premiere Decision » seule (EDIT_DJ, dont « décision judiciaire » est la decision de l'edition).</summary>
    public async Task PremiereDecisionAsync(int? idInstance)
        => await PremiereDecisionAsync(idInstance is int id ? await Lignes(ColonnesDecision + " WHERE d.IdInstance = @i ORDER BY d.NumeroOrdre, d.Id", ("@i", id)) : []);

    private async Task PremiereDecisionAsync(List<Dictionary<string, object?>> decisions)
    {
        var premiere = Flux.Etape("Premiere Decision");
        foreach (var d in decisions.Take(1)) await DecisionAsync(premiere.Operation("Premiere Decision").Ult("ID_DCJDC : ID décision judiciaire", T(d, "DCJDC_ID_DCJDC")), d);
    }

    /// <summary>Etape « chef demande décision » (0 a n) : une etape par chef de demande de l'instance (2J2), et ses chefs de decision (2J21).</summary>
    public async Task ChefsDeDemandeAsync(int? idInstance)
    {
        if (idInstance is not int id) return;
        foreach (var c in await Lignes("""
                SELECT Id AS CHFDM_ID_CHFDM, Precisions AS CHFDM_TEXTE_LIBRE, TexteDemande AS CHFDM_TEXTE_DEMANDE, DateDebut AS CHFDM_DATE_1, DateFin AS CHFDM_DATE_2 FROM pcol.ChefDemande WHERE IdInstance = @i ORDER BY NumeroOrdre, Id
                """, ("@i", id)))
        {
            var etape = Flux.Etape("chef demande décision");
            etape.Operation("chef de demande").Ult("2J2 chef_demande", T(c, "CHFDM_ID_CHFDM")).Ult("texte libre", T(c, "CHFDM_TEXTE_LIBRE"))
                .Ult("texte demande", T(c, "CHFDM_TEXTE_DEMANDE")).Ult("date 1", T(c, "CHFDM_DATE_1")).Ult("date 2", T(c, "CHFDM_DATE_2"));
            foreach (var d in await Lignes("""
                    SELECT Id AS CHDCS_ID_CHFDC, Precisions AS CHDCS_TEXTE_LIBRE, TexteMotif AS CHDCS_TEXTE_MOTIF, TexteDispositif AS CHDCS_TEXTE_DISPOSITIF, DateDebut AS CHDCS_DATE_1, DateFin AS CHDCS_DATE_2 FROM pcol.ChefDecision WHERE IdChefDemande = @c ORDER BY Id
                    """, ("@c", c["CHFDM_ID_CHFDM"]!)))
                etape.Operation("chef de décision").Ult("2J21 chef_decision", T(d, "CHDCS_ID_CHFDC")).Ult("texte libre", T(d, "CHDCS_TEXTE_LIBRE")).Ult("texte motif", T(d, "CHDCS_TEXTE_MOTIF"))
                    .Ult("texte dispositif", T(d, "CHDCS_TEXTE_DISPOSITIF")).Ult("date 1", T(d, "CHDCS_DATE_1")).Ult("date 2", T(d, "CHDCS_DATE_2"));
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
                SELECT TOP 1 p.Id AS IdAppel, a.Id AS IdAudience, a.DateAudience, a.Heure, a.EstAudience, j.Civilite AS JUG_CIVILITE, j.Patronyme AS JUG_NOM, j.Prenom AS JUG_PRENOM,
                       CASE WHEN p.HeureAppel IS NULL OR p.HeureAppel = '' THEN REPLACE(a.Heure, ':', 'h') ELSE REPLACE(p.HeureAppel, ':', 'h') END AS HEURE_APPEL
                FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id LEFT JOIN pcol.Juge AS j ON j.Id = a.IdJuge
                WHERE p.IdInstance = @i ORDER BY a.DateAudience DESC
                """, ("@i", id));
            derniere = await Scalaire("""
                SELECT MAX(a.DateAudience) FROM pcol.AppelAffaire AS p INNER JOIN pcol.Audience AS a ON p.IdAudience = a.Id WHERE p.IdInstance = @i
                """, ("@i", id));
        }
        var (president, greffier) = await CompositionAsync(a?.GetValueOrDefault("IdAppel"));
        etape.Operation("Infos AA").Ult("2J9 appel_affaire", T(a, "IdAppel")).Ult("Président audience", president).Ult("Greffier audience", greffier);
        var date = a?.GetValueOrDefault("DateAudience") as DateTime?;
        etape.Operation("Infos AC").Ult("2J91 audience_cabinet", T(a, "IdAudience"))
            .Ult("libellé", a is null ? "" : T(a, "EstAudience") == "1" ? "audience" : "cabinet")
            .Ult("date", T(a, "DateAudience")).Ult("Date dernier AA", FluxModelesHtml.Texte(derniere))
            .Ult("Date dernier AA Claire", DateClaire(date ?? Maintenant)).Ult("heure", T(a, "Heure")).Ult("Heure dernier AA", T(a, "HEURE_APPEL"))
            .Ult("civilité", T(a, "JUG_CIVILITE")).Ult("civilite abrege edit", await Reference("CIVILITE", "CIVILITE", T(a, "JUG_CIVILITE"), "ABREGE_EDIT")).Ult("nom", T(a, "JUG_NOM"))
            .Ult("prénom", T(a, "JUG_PRENOM"));
    }

    // ------------------------------------------------------------------------------------------------------------- PROCEDURE COLLECTIVE

    /// <summary>Etape « Affichage PC » : « Infos PC » (la PC de la tete de branche 2P, rien sans elle) et « Entreprise de la PC » (2PF, ecrite meme
    /// vide).</summary>
    public async Task AffichagePcAsync(int? idPc)
    {
        var etape = Flux.Etape("Affichage PC");
        var pc = idPc is int id ? await Ligne($"""
            SELECT Id AS PRCLL_ID_PRCLL, NumeroProcedure AS PRCLL_NUM_PC, NomAffaire AS PRCLL_NOM_AFFAIRE, IdAdresse AS PRCLL_ID_ADRBS, DateOuverture AS PRCLL_DATE_OUVERTURE, DateSolution AS PRCLL_DATE_SOLUTION, DateSauvegarde AS PRCLL_DATE_SAUVEGARDE,
                   CategorieJuridique AS PRCLL_CATEGORIE_JURIDIQUE, Solution AS PRCLL_CODE_SOLUTION, DateCessationPaiements AS PRCLL_DATE_CESS_PAIEMENT, TypeProcedure AS PRCLL_TYPE_PC, TypeActeProcedure AS PRCLL_CODE_ACTE_PROCE, RegimeProcedure AS PRCLL_REGIME_PC, IdIdentite AS PRCLL_ID_RPRTR,
                   DateCloture AS PRCLL_DATE_CLOTURE, DateActe AS PRCLL_DATE_ACTE, JuridictionExterieure AS PRCLL_JURIDICTION_EXTERIEURE, IdProcedureJointe AS PRCLL_ID_PRCLL_PC_JOINTE, NumeroMetiers AS PRCLL_NUM_RM,
                   {DebiteurPc.Dossier("pcol.ProcedureCollective")} AS PRCLL_ID_DSRCS, {DebiteurPc.NonInscrit("pcol.ProcedureCollective")} AS PRCLL_ID_NINSC,
                   EstInscriteMetiers AS PRCLL_INSCRIT_REGISTRE_METIER, IdClient AS PRCLL_ID_CLIEN, MotifCloture AS PRCLL_CODE_CLOTURE, SecondeSolution AS PRCLL_CODE_SOLUTION_2, DateSecondeSolution AS PRCLL_DATE_SOLUTION_2, Etat AS PRCLL_ETAT_PC, DateRetablissementProfessionnel AS PRCLL_DATE_RETABL_PROF
            FROM pcol.ProcedureCollective WHERE Id = @id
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
            var phrase = "Jugement du " + FluxModelesHtml.Texte(await Scalaire("SELECT NomTribunal FROM ref.Greffe WHERE Code = @c",
                                                                                ("@c", await CodeGreffeAsync())));
            if (T(pc, "PRCLL_JURIDICTION_EXTERIEURE").Length > 0
                && await Ligne("SELECT Libelle AS R_JURIDICTIO_LIBELLE_ECRAN, NomTribunal AS R_JURIDICTIO_NOM_TRIBUNAL FROM ref.Juridiction WHERE Code = @j",
                               ("@j", T(pc, "PRCLL_JURIDICTION_EXTERIEURE"))) is { } j)
            {
                numPc += " (" + T(j, "R_JURIDICTIO_LIBELLE_ECRAN") + ")";
                nomGreffe = T(j, "R_JURIDICTIO_LIBELLE_ECRAN");
                nomTribunal = T(j, "R_JURIDICTIO_NOM_TRIBUNAL");
                jugement = "Par jugement du " + nomTribunal;
                phrase = "Jugement du " + nomTribunal;
            }
            var nomJointe = pc["PRCLL_ID_PRCLL_PC_JOINTE"] is int jointe
                ? FluxModelesHtml.Texte(await Scalaire("SELECT NomAffaire AS PRCLL_NOM_AFFAIRE FROM pcol.ProcedureCollective WHERE Id = @j", ("@j", jointe))) : "";
            etape.Operation("Infos PC").Ult("ID procedure_collective", T(pc, "PRCLL_ID_PRCLL")).Ult("Num PC", numPc)
                .Ult("NomGreffeExterieur", nomGreffe).Ult("JugementGreffeExterieur", jugement).Ult("PhraseJgt", phrase)
                .Ult("NomTribunalGreffeExterieur", nomTribunal).Ult("Nom PC jointe", nomJointe)
                .Ult("AbregeClient", pc["PRCLL_ID_CLIEN"] is int client
                    ? FluxModelesHtml.Texte(await Scalaire("SELECT Abrege FROM fac.ClientNomme WHERE Id = @c", ("@c", client))) : "")
                .Ult("Nom Affaire", T(pc, "PRCLL_NOM_AFFAIRE")).Ult("Adresse", await AdresseLignes(pc["PRCLL_ID_ADRBS"]))
                .Ult("Adresse Ligne", await AdresseLigne(pc["PRCLL_ID_ADRBS"])).Ult("Date Ouverture", ouverture).Ult("Date Solution", solution)
                .Ult("Date Sauvegarde", sauvegarde).Ult("Date Cloture", T(pc, "PRCLL_DATE_CLOTURE")).Ult("Date Acte", T(pc, "PRCLL_DATE_ACTE"))
                .Ult("Date Cess Paiement", T(pc, "PRCLL_DATE_CESS_PAIEMENT")).Ult("Date Cess Paiement pour FPC", T(pc, "PRCLL_DATE_CESS_PAIEMENT"))
                .Ult("Lib Categorie Juridique", await Reference("CATEGORIE_JURIDIQUE", "CATEGORIEJ", T(pc, "PRCLL_CATEGORIE_JURIDIQUE")))
                .Ult("Lib Liquidation Redressement", liquidation).Ult("Lib Liquidation RJ Sauv", LiquidationRedressementSauvegarde(sauvegarde, ouverture, codeSolution, T(pc, "PRCLL_CODE_SOLUTION_2")))
                .Ult("Etat PC", await Reference("ETAT_PC", "ETATPC", T(pc, "PRCLL_ETAT_PC"))).Ult("Num RM", T(pc, "PRCLL_NUM_RM")).Ult("Date Rétablissement professionnel", T(pc, "PRCLL_DATE_RETABL_PROF"))
                .Ult("Lib Type PC", await Reference("TYPE_PC", "TYPEPC", T(pc, "PRCLL_TYPE_PC")))
                .Ult("Mode saisine", await Reference("CODE_ACTE_PROCE", "CODEACTEPR", T(pc, "PRCLL_CODE_ACTE_PROCE")))
                .Ult("Lib Regime", await Reference("REGIME_PC", "REGIMEPC", T(pc, "PRCLL_REGIME_PC")))
                .Ult("Lib Code Solution", await Reference("CODE_SOLUTION", "CODESOLUTI", codeSolution))
                .Ult("Lib Code Solution Origine", await Reference("CODE_SOLUTION", "CODESOLUTI", T(pc, "PRCLL_CODE_SOLUTION_2"))).Ult("DateSolutionOrigine", T(pc, "PRCLL_DATE_SOLUTION_2"))
                .Ult("Date Sauv ou Date Ouv", sauvegarde.Length == 0 ? ouverture : sauvegarde)
                .Ult("Date Sol ou Date Ouv", solution.Length == 0 ? ouverture : solution)
                .Ult("Lib Code Cloture", await Reference("CODE_CLOTURE", "CODECLOTUR", T(pc, "PRCLL_CODE_CLOTURE")))
                // « Gestion du type de solution » : la date de la solution est celle du plan (continuation, cession) ou de la liquidation.
                .Ult("Date du plan", codeSolution.StartsWith("CT", StringComparison.Ordinal) || codeSolution.StartsWith("CS", StringComparison.Ordinal) ? solution : "")
                .Ult("Date de la liquidation", codeSolution.StartsWith("LIJI", StringComparison.Ordinal) ? solution : "")
                .Ult("Dernière NP", FluxModelesHtml.Texte(await Scalaire("SELECT TOP (1) Texte FROM pcol.Note WHERE IdProcedure = @p ORDER BY NumeroOrdre DESC", ("@p", pc["PRCLL_ID_PRCLL"]!))));
        }
        var siren = await EntrepriseAsync(etape.Operation("Entreprise de la PC"), pc?.GetValueOrDefault("PRCLL_ID_RPRTR"));
        await DossierRcsAsync(etape.Operation("Infos Dossier RCS"), pc, siren);
        await InscritPmAsync(etape, pc?.GetValueOrDefault("PRCLL_ID_DSRCS"));
    }

    /// <summary>« Lib Liquidation RJ Sauv » : la procedure en toutes lettres ; la solution d'origine compte aussi, a la difference de « Lib Liquidation Redressement ».</summary>
    private static string LiquidationRedressementSauvegarde(string sauvegarde, string ouverture, string solution, string origine)
    {
        static bool Liquide(string code) => code.StartsWith("LIJI", StringComparison.Ordinal) || code.StartsWith("LJ", StringComparison.Ordinal);
        return Liquide(solution) || Liquide(origine) ? "liquidation judiciaire" : ouverture.Length > 0 ? "redressement judiciaire" : sauvegarde.Length > 0 ? "sauvegarde" : "";
    }

    /// <summary>« Infos Dossier RCS » (2PD, ecrite meme vide) : le dossier RCS de la PC (rcs.Dossier, l'ancien DOSSIER_RCS) ; « RCS2 » : le
    /// SIREN de l'entreprise de la PC (« 421 654 377 », tel quel s'il a 8 chiffres ou moins) suivi de « RCS » et de la ville du greffe, ou « non
    /// inscrit au RCS » (precede d'une espace pour un SIREN court) ; « RM2 » : le numero RM de la PC, sinon le SIREN du non-inscrit, sinon celui de
    /// l'entreprise, suivi de « RM » et des deux premiers chiffres du code greffe (scripts « RCS », « RCS2 », « RM2 » de M_ULT).</summary>
    private async Task DossierRcsAsync(FluxXml.Noeud op, Dictionary<string, object?>? pc, string siren, string prefixe = "PRCLL")
    {
        var dossier = pc?.GetValueOrDefault(prefixe + "_ID_DSRCS") is int idD
            ? await Ligne("SELECT Id, NumeroGestion FROM rcs.Dossier WHERE Id = @id", ("@id", idD)) : null;
        var code = await CodeGreffeAsync();
        var ville = FluxModelesHtml.Texte(await Scalaire("SELECT Ville FROM ref.Greffe WHERE Code = @c", ("@c", code)));
        var gestion = T(dossier, "NumeroGestion");
        var formate = siren.Length > 8 ? Siren(siren) : siren;
        string rcs, rcs2;
        if (dossier is not null) rcs = rcs2 = formate + " RCS " + ville;
        else
        {
            rcs = "non inscrit au RCS " + ville;
            rcs2 = (siren.Length > 8 ? "" : " ") + "non inscrit au RCS " + ville;
        }
        var numRm = T(pc, prefixe + "_NUM_RM");
        var rm = numRm;
        if (rm.Length == 0)
        {
            var ni = pc?.GetValueOrDefault(prefixe + "_ID_NINSC") is int idN
                ? await Ligne("SELECT Civilite, Siren FROM rcs.NonInscrit WHERE Id = @id", ("@id", idN)) : null;
            var sirenNi = T(ni, "Siren");
            rm = Siren(sirenNi.Length > 0 ? sirenNi : siren);
        }
        op.Ult("ID_DSRCS : ID dossier RCS", T(dossier, "Id")).Ult("NumGestion", gestion).Ult("n° gestion", gestion.Length > 0 ? "N° de Gestion : " + gestion : "")
          .Ult("RCS", rcs).Ult("RCS2", rcs2).Ult("RCSRM Siren", (dossier is not null ? "RCS " : "RM ") + (siren.Length > 8 ? Siren(siren) : siren));
        // « RM » et « RM2 » ne sont ecrites que pour une PC inscrite au registre des metiers (macro « Afficher/Masquer Lib RM », ULT InscritRM =
        // PRCLL_INSCRIT_REGISTRE_METIER) ; le SIREN y est celui de l'entreprise deja mis en forme (« 507 756 021 RM 99 », PC 19608 de RIG_DEV).
        if (T(pc, prefixe + "_INSCRIT_REGISTRE_METIER") == "1") op.Ult("RM", rm + " RM " + ville).Ult("RM2", rm + " RM " + Mid(code, 1, 2));
    }

    /// <summary>Etape « Affichage établissement » : le « Premier établissement » (ETABLISSEMENT_PC de NUM_ORDRE 1 de la PC ou de la prevention, 2P5), les suivants (tous, puis ceux du
    /// ressort et ceux d'un autre greffe a part) et « ETB2_Titre », qui n'annonce que les genres presents.</summary>
    public async Task EtablissementsAsync(int? idEntite, string colonne = "IdProcedure")
    {
        var etape = Flux.Etape("Affichage établissement");
        var tous = idEntite is int id ? await Lignes($"""
            SELECT e.Id, e.Ordre, e.Activite, e.Enseigne, e.Sigle, e.NomCommercial, e.IdAdresse, e.NombreSalaries,
                   e.TypeAdresse, e.CodeGreffe, e.NumeroGestion, g.LibelleEdition AS Greffe
            FROM pcol.EtablissementProcedure AS e LEFT JOIN ref.Greffe AS g ON g.Code = e.CodeGreffe
            WHERE e.{colonne} = @p AND e.Ordre >= 1 ORDER BY e.Ordre, e.Id
            """, ("@p", id)) : [];
        if (tous.FirstOrDefault(e => T(e, "Ordre") == "1") is { } premier) await EtablissementAsync(etape.Operation("Premier établissement"), premier);
        var suivants = tous.Where(e => T(e, "Ordre") != "1").ToList();
        foreach (var e in suivants) await EtablissementAsync(etape.Operation("Etablissement suivant"), e);
        var duRessort = suivants.Where(e => T(e, "CodeGreffe").Length == 0).ToList();
        var horsRessort = suivants.Except(duRessort).ToList();
        var titre = etape.Operation("ETB2_Titre");
        if (duRessort.Count > 0) titre.Ult("Annoncer Ets DR", "Etablissement dans le ressort :");
        if (horsRessort.Count > 0) titre.Ult("Annoncer Ets HR", "Etablissement hors ressort :");
        foreach (var e in duRessort) await EtablissementAsync(etape.Operation("Ets suivant dans le ressort"), e);
        foreach (var e in horsRessort)
            etape.Operation("Etablissement suivant hors ressort").Ult("ID_ETBPC : ID Etablissement PC", T(e, "Id"))
                .Ult("Adresse Ligne", e["IdAdresse"] is int adresse ? await FluxModelesHtml.AdresseAsync(_cn, adresse, FluxModelesHtml.AdresseHorsRessort, _ct) : "").Ult("Lib code greffe", T(e, "Greffe")).Ult("Num gestion HR", T(e, "NumeroGestion"))
                .Ult("Ets HR", "RCS " + T(e, "Greffe") + " " + T(e, "NumeroGestion"));
    }

    private async Task EtablissementAsync(FluxXml.Noeud op, Dictionary<string, object?> e)
    {
        static string Intitule(string titre, string valeur) => valeur.Length > 0 ? titre + " : " + valeur : "";
        var (enseigne, sigle, nom) = (T(e, "Enseigne"), T(e, "Sigle"), T(e, "NomCommercial"));
        op.Ult("ID_ETBPC : ID Etablissement PC", T(e, "Id")).Ult("Activité", T(e, "Activite"))
          .Ult("Enseigne", enseigne).Ult("Enseigne avec texte fixe", Intitule("Enseigne", enseigne)).Ult("Sigle", sigle).Ult("Sigle avec texte fixe", Intitule("Sigle", sigle))
          .Ult("Nom commercial", nom).Ult("Nom commercial avec texte fixe", Intitule("Nom commercial", nom)).Ult("Nombre salaries", T(e, "NombreSalaries"))
          .Ult("Lib Type Adresse", await Reference("TYPE_ADRESSE", "TYPEADRESS", T(e, "TypeAdresse")))
          .Ult("Adresse", await AdresseLignes(e["IdAdresse"])).Ult("Adresse Ligne", await AdresseLigne(e["IdAdresse"])).Ult("Num gestion HR", T(e, "NumeroGestion"));
    }

    /// <summary>Etape « Evenements de procedure », « Fin période observation futur » (ecrite une fois) : la fin de periode d'observation non
    /// survenue et non expiree de la PC (EVNPR_CODE_EVE_PRO 1rjfinpo) ; « Bodacc » : sa premiere parution.</summary>
    public async Task EvenementsPcAsync(int? idPc, bool tous = false, int? instance = null)
    {
        var etape = Flux.Etape("Evenements de procedure");
        etape.Operation("Fin période observation futur").Ult("Date Eve", idPc is int id ? FluxModelesHtml.Texte(await Scalaire("""
            SELECT MAX(COALESCE(DateMaximale, DateMinimale, DateFixe)) FROM pcol.Evenement
            WHERE TypeEvenement = '1rjfinpo' AND EstSurvenu = 0 AND EstDelaiExpire = 0 AND IdProcedure = @p
            """, ("@p", id))) : "");
        // « Fin PO » : la fin de la periode d'observation, survenue ou non ; rien sans un tel evenement.
        if (idPc is int p && await Ligne("""
                SELECT TOP (1) Id AS EVNPR_ID_EVNPR, DateEvenement AS EVNPR_DATE, DateFixe AS EVNPR_DATE_FIXE, DateMinimale AS EVNPR_DATE_MINI, DateMaximale AS EVNPR_DATE_MAXI,
                       MAX(COALESCE(DateEvenement, DateFixe, DateMinimale, DateMaximale)) OVER () AS Fin
                FROM pcol.Evenement WHERE TypeEvenement = '1rjfinpo' AND IdProcedure = @p ORDER BY Id
                """, ("@p", p)) is { } fin)
            etape.Operation("Fin PO").Ult("ID_EVNPR : ID évènement procédure", T(fin, "EVNPR_ID_EVNPR")).Ult("Date", T(fin, "EVNPR_DATE")).Ult("Date Fixe", T(fin, "EVNPR_DATE_FIXE"))
                .Ult("Date Mini", T(fin, "EVNPR_DATE_MINI")).Ult("Date Maxi", T(fin, "EVNPR_DATE_MAXI")).Ult("Date Eve", T(fin, "Fin"));
        // « Bodacc » : la plus ancienne parution de la PC, celle d'un evenement « 4bod » ou celle d'une annonce.
        var parution = idPc is int pc ? FluxModelesHtml.Texte(await Scalaire("""
            SELECT MIN(x.Le) FROM (SELECT DateEvenement AS Le FROM pcol.Evenement WHERE IdProcedure = @p AND TypeEvenement = '4bod'
                                   UNION ALL SELECT b.DatePublication FROM pcol.Evenement AS e JOIN edi.Annonce AS b ON b.IdEvenement = e.Id AND b.Support = N'Bodacc'
                                   WHERE e.IdProcedure = @p) AS x
            """, ("@p", pc))) : "";
        etape.Operation("Bodacc").Ult("Date parution bodacc", parution).Ult("Date Eve", parution);
        await EvenementsRaresAsync(etape, idPc, tous);
        // « Signif IP » (2J7, filtre « CODE_EVE_PRO = IPSIGNIF ou ISIGNI, SURVENU = 1 ») : les significations de l'INSTANCE, pas de la PC ; aucune operation sans elle.
        if (instance is not int i) return;
        foreach (var s in await Lignes("""
                SELECT Id, DateEvenement, EstSignifieAPersonne FROM pcol.Evenement WHERE IdInstance = @i AND TypeEvenement IN ('IPSIGNIF', 'ISIGNI') AND EstSurvenu = 1 ORDER BY DateEvenement, Id
                """, ("@i", i)))
            etape.Operation("Signif IP").Ult("ID_EVNPR : ID évènement procédure", T(s, "Id")).Ult("Date", T(s, "DateEvenement")).Ult("A Personne", T(s, "EstSignifieAPersonne"))
                .Ult("Texte A personne", T(s, "EstSignifieAPersonne") == "1" ? "à personne" : "non à personne");
    }

    /// <summary>« Entreprise de la PC » / « Entreprise de la Prevention » : la macro « Gestion Affichage PP-PM » n'ecrit que la designation pour une
    /// civilite PM ou ND, sinon la civilite, le nom et le prenom ; « Siren » mis en forme « 421 654 377 » (deux espaces sans SIREN).</summary>
    private async Task<string> EntrepriseAsync(FluxXml.Noeud op, object? idEntreprise)
    {
        var e = idEntreprise is int id ? await Ligne("SELECT Id, Civilite, Denomination, Patronyme, Prenom, SirenDeclare AS Siren, FormeJuridique FROM rcs.Identite WHERE Id = @id", ("@id", id)) : null;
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
        // Le script « CacherADJsiLIQ » de « liquidateur judiciaire » : le greffe (reglage MPROCESS_EDITION_MASQUER_ADJ_SI_LIQ) tait l'administrateur des qu'un liquidateur est en mission.
        var liquidateur = await Scalaire("SELECT TOP (1) 1 FROM pcol.MandataireDesigne WHERE IdProcedure = @p AND FonctionOrgane IN ('LQJ', 'LIQ') AND ISNULL(EstMissionTerminee, 0) = 0", ("@p", id)) is not null;
        if (!liquidateur || await GreffeEditions.ReglageAsync(_cn, "MPROCESS_EDITION_MASQUER_ADJ_SI_LIQ", _ct) != "1") await MandatairesPcAsync(etape, "Administrateur judiciaire", id, "'ADJ'");
        await MandatairesPcAsync(etape, "commissaire a l execution du plan", id, "'CEP'");
        await MandatairesPcAsync(etape, "representant des creanciers", id, "'RDC', 'LQJ', 'MDJ', 'LIQ', 'MJ'");
        await MandatairesPcAsync(etape, "liquidateur judiciaire", id, "'LQJ', 'LIQ'");
        foreach (var e in await Lignes("""
                SELECT Id, Civilite, Patronyme, Prenoms, NomUsage, IdAdresse
                FROM pcol.EntourageProcedure WHERE IdProcedure = @p AND RoleEntourage = 'RSAL' ORDER BY Ordre, Id
                """, ("@p", id)))
            etape.Operation("representant des salaries").Ult("Id entourage", T(e, "Id"))
                .Ult("Civilite", await Reference("CIVILITE", "CIVILITE", T(e, "Civilite")))
                .Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(e, "Civilite"), "ABREGE_EDIT"))
                .Ult("Patronyme", T(e, "Patronyme")).Ult("Prenoms", T(e, "Prenoms")).Ult("Nom usage", T(e, "NomUsage"))
                .Ult("Adresse", await AdresseLigne(e["IdAdresse"]));
        foreach (var c in await Lignes("""
                SELECT Id, FonctionOrgane, Civilite, Denomination, ComplementDenomination, DateDebut, DateFin, IdAdresse
                FROM pcol.IntervenantProcedure WHERE IdProcedure = @p AND FonctionOrgane = 'CTRL' ORDER BY Ordre, Id
                """, ("@p", id)))
            etape.Operation("controleur").Ult("Id intervenant PC", T(c, "Id")).Ult("fonction PC", await Reference("FONCTION_PC", "FONCTIONPC", T(c, "FonctionOrgane")))
                .Ult("civilité", await Reference("CIVILITE", "CIVILITE", T(c, "Civilite"))).Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(c, "Civilite"), "ABREGE_EDIT"))
                .Ult("nom", T(c, "Denomination")).Ult("complement nom", T(c, "ComplementDenomination")).Ult("date de debut", T(c, "DateDebut")).Ult("date de fin", T(c, "DateFin"))
                .Ult("Adresse", await AdresseLigne(c["IdAdresse"])).Ult("AdresseMultiLigne", await AdresseLignes(c["IdAdresse"]));
        await EntourageAsync("Entourage PC", id);
        await JugesAsync(fin, "Dernier juge titulaire remplace", id, "'JCT', 'JC'", true, true);
        await JugesAsync(fin, "Dernier juge suppleant remplace", id, "'JCS'", true, true);
    }

    /// <summary>Etape « Entourage PC » (2P8) : les representants des salaries, les delegues du personnel et les autres proches de la procedure, chacun sous son operation ;
    /// une ligne sans role n'entre dans aucune (le filtre « ROLE_ENTOURAGE different de » de RIG v2 ne retient pas une valeur vide).</summary>
    private async Task EntourageAsync(string libelle, int idPc)
    {
        var etape = Flux.Etape(libelle);
        foreach (var e in await Lignes("""
                SELECT Id, RoleEntourage, Civilite, Patronyme, Prenoms, NomUsage, Denomination, IdAdresse
                FROM pcol.EntourageProcedure WHERE IdProcedure = @p AND RoleEntourage <> '' ORDER BY CASE RoleEntourage WHEN 'RSAL' THEN 0 WHEN 'DELP' THEN 1 ELSE 2 END, Ordre, Id
                """, ("@p", idPc)))
            etape.Operation(T(e, "RoleEntourage") switch { "RSAL" => "representant des salaries", "DELP" => "délégué du personnel", _ => "autre entourage" }).Ult("Id entourage", T(e, "Id"))
                .Ult("Civilite", await Reference("CIVILITE", "CIVILITE", T(e, "Civilite"))).Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(e, "Civilite"), "ABREGE_EDIT"))
                .Ult("Nom usage", T(e, "NomUsage")).Ult("Prenoms", T(e, "Prenoms")).Ult("Patronyme", T(e, "Patronyme")).Ult("Dénomination", T(e, "Denomination"))
                .Ult("Lib Role Entourage", await Reference("ROLE_ENTOURAGE", "ROLEENTOUR", T(e, "RoleEntourage")))
                .Ult("Adresse", await AdresseLigne(e["IdAdresse"])).Ult("AdresseCadre", await AdresseLignes(e["IdAdresse"], espaceApresVoie: true));
    }

    private async Task JugesAsync(FluxXml.Noeud etape, string operation, int idPc, string fonctions, bool finMission, bool dernier, string colonne = "IdProcedure")
    {
        var juges = await Lignes($"""
            SELECT e.Id AS ETJCM_ID_ETJCM, j.Id AS JUG_ID_JUG, j.Civilite AS JUG_CIVILITE, j.Patronyme AS JUG_NOM, j.Prenom AS JUG_PRENOM, j.Statut AS JUG_STATUT
            FROM pcol.JugeDesigne AS e INNER JOIN pcol.Juge AS j ON j.Id = e.IdMagistrat
            WHERE e.{colonne} = @p AND e.FonctionOrgane IN ({fonctions}) AND ISNULL(e.EstMissionTerminee, 0) = @f
            ORDER BY {(dernier ? "" : "e.DateDebut, ")}e.Ordre, e.Id
            """, ("@p", idPc), ("@f", finMission));
        // « Dernier … remplace » : une operation au plus (cardinalite 0..1), la premiere ligne du sequenceur (NUM_ORDRE) -- PC 24602 de RIG_DEV :
        // DEYMONNAZ (NUM_ORDRE 2) et non DENU (3).
        if (dernier && juges.Count > 1) juges = [juges[0]];
        foreach (var j in juges)
            etape.Operation(operation).Ult("Id etre juge comm", T(j, "ETJCM_ID_ETJCM")).Ult("id juge", T(j, "JUG_ID_JUG"))
                .Ult("civilité", await Reference("CIVILITE", "CIVILITE", T(j, "JUG_CIVILITE")))
                .Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", T(j, "JUG_CIVILITE"), "ABREGE_EDIT"))
                .Ult("nom", T(j, "JUG_NOM")).Ult("prenom", T(j, "JUG_PRENOM")).Ult("libelle statut juge", await Reference("STATUT", "STATUT", T(j, "JUG_STATUT")));
    }

    private async Task MandatairesPcAsync(FluxXml.Noeud etape, string operation, int idPc, string fonctions, string colonne = "IdProcedure")
    {
        foreach (var m in await Lignes($"""
                SELECT g.Id AS GRRPC_ID_GRRPC, g.FonctionOrgane AS GRRPC_FONCTION_PC, g.TypeMission AS GRRPC_CODE_MISSION, m.Id AS MNDPC_ID_MNDPC, m.Civilite AS MNDPC_CIVILITE, m.Denomination AS MNDPC_NOM, m.ComplementDenomination AS MNDPC_COMPLEMENT_NOM, m.IdAdresse AS MNDPC_ID_ADRBS
                FROM pcol.MandataireDesigne AS g INNER JOIN pcol.MandataireNomme AS m ON m.Id = g.IdMandataireJudiciaire
                WHERE g.{colonne} = @p AND g.FonctionOrgane IN ({fonctions}) AND ISNULL(g.EstMissionTerminee, 0) = 0
                ORDER BY g.DateDebut, g.Ordre, g.Id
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
                SELECT Id, Ordre, Civilite, NomUsage, Patronyme, Prenoms, Denomination, FonctionDirigeant,
                       IdAdresse
                FROM pcol.DirigeantProcedure WHERE {colonne} = @e ORDER BY Ordre, Id
                """, ("@e", id)))
        {
            var op = etape.Operation(T(d, "Ordre") == "1" ? "Premier Dirigeant" : "Dirigeant Suivant")
                .Ult("ID_DRGPC : ID Dirigeant", T(d, "Id"));
            var civilite = T(d, "Civilite");
            var pm = civilite == "PM";
            // Un dirigeant personne morale : sa civilite, ses noms et ses prenoms sont ecrits vides, sa denomination seule est remplie (PC 30675 de RIG_DEV).
            op.Ult("Civilite", pm ? "" : await Reference("CIVILITE", "CIVILITE", civilite)).Ult("Nom Usage", pm ? "" : T(d, "NomUsage"))
              .Ult("Patronyme", pm ? "" : T(d, "Patronyme")).Ult("Prenoms", pm ? "" : T(d, "Prenoms"));
            if (pm || civilite.Length == 0) op.Ult("Denomination", T(d, "Denomination"));
            // Le premier dirigeant ecrit « Adresse cartouche », les suivants « Adresse Cartouche ».
            op.Ult(T(d, "Ordre") == "1" ? "Adresse cartouche" : "Adresse Cartouche", await AdresseLignes(d["IdAdresse"], espaceApresVoie: true));
            op.Ult("abrégé civilité", await Reference("CIVILITE", "CIVILITE", civilite, "ABREGE_EDIT"))
              .Ult("Fonction Dirigeant", await Reference("FONCTION_DIRIGEANT", "FONCTIONDI", T(d, "FonctionDirigeant")))
              .Ult("Adresse", await AdresseLigne(d["IdAdresse"]));
        }
    }

    // ------------------------------------------------------------------------------------------------------------- PREVENTION

    /// <summary>Etape « Affichage Prevention » : « Infos Prevention » (la prevention de la tete de branche 2R, rien sans elle), « Entreprise de la Prevention » (2R8) et
    /// « Infos Dossier RCS » (2R9), ecrites meme vides ; « Organes de la prévention » : le juge de la prevention, les mandataires ad hoc et conciliateurs en mission.</summary>
    public async Task PreventionAsync(int? idPrevention)
    {
        var etape = Flux.Etape("Affichage Prevention");
        var p = idPrevention is int id ? await Ligne($"""
            SELECT p.Id AS PREVE_ID_PREVE, p.NumeroPrevention AS PREVE_NUM_PRV, p.NomAffaire AS PREVE_NOM_AFFAIRE, p.TypePrevention AS PREVE_TYPE_PRV,
                   p.IdAdresse AS PREVE_ID_ADRBS, p.IdIdentite AS PREVE_ID_RPRTR, {DebiteurPc.Dossier("p")} AS PREVE_ID_DSRCS,
                   {DebiteurPc.NonInscrit("p")} AS PREVE_ID_NINSC, p.IdClient AS PREVE_ID_CLIEN, p.TypeActeProcedure AS PREVE_CODE_ACTE_PROCE,
                   p.CategorieJuridique AS PREVE_CATEGORIE_JURIDIQUE, p.Solution AS PREVE_CODE_SOLUTION, p.MotifCloture AS PREVE_CODE_CLOTURE,
                   p.DateActe AS PREVE_DATE_ACTE, p.DateCessationPaiements AS PREVE_DATE_CESS_PAIEMENT, CAST(NULL AS date) AS PREVE_DATE_CREATION,
                   p.DateOuverture AS PREVE_DATE_OUVERTURE, p.DateSolution AS PREVE_DATE_SOLUTION, p.DateCloture AS PREVE_DATE_CLOTURE, p.NumeroMetiers AS PREVE_NUM_RM,
                   p.EstInscriteMetiers AS PREVE_INSCRIT_REGISTRE_METIER, p.NombreEtablissements AS PREVE_NOMBRE_ETABLISSEMENT
            FROM pcol.Prevention AS p WHERE p.Id = @id
            """, ("@id", id)) : null;
        if (p is not null)
        {
            var (ouverture, solution, code) = (T(p, "PREVE_DATE_OUVERTURE"), T(p, "PREVE_DATE_SOLUTION"), T(p, "PREVE_CODE_SOLUTION"));
            etape.Operation("Infos Prevention").Ult("ID prevention", T(p, "PREVE_ID_PREVE")).Ult("Num Prevention", T(p, "PREVE_NUM_PRV"))
                .Ult("PhraseJgt", "Jugement du " + FluxModelesHtml.Texte(await Scalaire("SELECT NomTribunal FROM ref.Greffe WHERE Code = @c", ("@c", await CodeGreffeAsync()))))
                .Ult("Date Acte", T(p, "PREVE_DATE_ACTE")).Ult("Date Cess Paiement", T(p, "PREVE_DATE_CESS_PAIEMENT")).Ult("Date Création", T(p, "PREVE_DATE_CREATION"))
                .Ult("Date Cloture", T(p, "PREVE_DATE_CLOTURE")).Ult("Date Ouverture", ouverture).Ult("Date Solution", solution)
                .Ult("Date Solution Clair", p["PREVE_DATE_SOLUTION"] is DateTime le ? DateClaire(le) : "").Ult("Date Sol ou Date Ouv", solution.Length == 0 ? ouverture : solution)
                .Ult("Nom Affaire", T(p, "PREVE_NOM_AFFAIRE")).Ult("Mode saisine", await Reference("CODE_ACTE_PROCE", "CODEACTEPR", T(p, "PREVE_CODE_ACTE_PROCE")))
                .Ult("Lib Categorie Juridique", await Reference("CATEGORIE_JURIDIQUE", "CATEGORIEJ", T(p, "PREVE_CATEGORIE_JURIDIQUE")))
                .Ult("Lib Code Cloture", await Reference("CODE_CLOTURE", "CODECLOTUR", T(p, "PREVE_CODE_CLOTURE")))
                .Ult("Lib Type Prevention", await Reference("TYPE_PRV", "TYPEPRV", T(p, "PREVE_TYPE_PRV"))).Ult("Adresse", await AdresseLignes(p["PREVE_ID_ADRBS"]))
                .Ult("Adresse Ligne", await AdresseLigne(p["PREVE_ID_ADRBS"])).Ult("Lib Code Solution", await Reference("CODE_SOLUTION", "CODESOLUTI", code)).Ult("CodeSolution", code)
                .Ult("Num RM", T(p, "PREVE_NUM_RM")).Ult("Nombre etablissements", T(p, "PREVE_NOMBRE_ETABLISSEMENT"))
                .Ult("Dernière NP", FluxModelesHtml.Texte(await Scalaire("SELECT TOP (1) Texte FROM pcol.Note WHERE IdPrevention = @p ORDER BY NumeroOrdre DESC", ("@p", p["PREVE_ID_PREVE"]!))))
                .Ult("Lib Liquidation Redressement", code.StartsWith("LIJI", StringComparison.Ordinal) || code.StartsWith("LJ", StringComparison.Ordinal) ? "liquidation" : "redressement")
                .Ult("AbregeClient", p["PREVE_ID_CLIEN"] is int client ? FluxModelesHtml.Texte(await Scalaire("SELECT Abrege FROM fac.ClientNomme WHERE Id = @c", ("@c", client))) : "");
        }
        var siren = await EntrepriseAsync(etape.Operation("Entreprise de la Prevention"), p?.GetValueOrDefault("PREVE_ID_RPRTR"));
        await DossierRcsAsync(etape.Operation("Infos Dossier RCS"), p, siren, "PREVE");
        await InscritPmAsync(etape, p?.GetValueOrDefault("PREVE_ID_DSRCS"));
        var organes = Flux.Etape("Organes de la prévention");
        if (p is null) return;
        await JugesAsync(organes, "juge de la prévention", (int)p["PREVE_ID_PREVE"]!, "'JCP'", false, true, "IdPrevention");
        await MandatairesPcAsync(organes, "Mandataire adhoc ou conciliateur", (int)p["PREVE_ID_PREVE"]!, "'MAH', 'CON'", "IdPrevention");
    }
}
