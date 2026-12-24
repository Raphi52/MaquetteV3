using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// LA FICHE D'UN JUGE (écran « Acteurs ») : lire tous ses champs, CRÉER, MODIFIER et SUPPRIMER un juge. Lot 25 du plan-9ec7f16d, 24/12/2026. Les autres types d'acteurs gardent le
/// geste « Enregistrer les coordonnées » (EcritureActeurs.cs).
///
/// SOURCE : OPE_EDITION_GJUGE.cs (RIG\DLL\Processus\PROC_ACTEUR_JUD\Edition) et Juge.cs (RigMetier\JUDICIAIRE) :
///   - LES CONTRÔLES (DoVerifier :89-119) : civilité et nom obligatoires, l'abrégé aussi quand le juge est actif (:47-49) ; ni abrégé ni prénom ; abrégé unique quand il change ;
///     sans abrégé, civilité + nom + prénom uniques ; un rôle ne passe pas à « non » quand le juge le tient déjà dans une procédure (ETRE_JUGE_COMM : JC ou JCT, JCS, JCP) ;
///     date de début après la date de fin ; téléphone, fax et courriels ;
///   - VALIDER (:125-172) : JUG_TOP_EXPERIAN à 0, les types d'instance signés accolés dans l'ordre des cases (« IP;RP;JC;09;08;07;RC;PR; »), la demande GJUGE « Création du juge : … »
///     ou « Modification du juge : … », suivie de l'abrégé ;
///   - CRÉER (:259-281) : actif, les douze rôles « 9 - Indéterminé » ;
///   - SUPPRIMER (:174-198) : refusé quand le juge est lié à une audience, une instance, une décision, une procédure, une mesure, un événement ou un document
///     (Juge.HaveLiaisonEntite :496-511) ; sinon la demande « Suppression du juge : … », sa trace dans ACTEUR_SUPP (:222-230), puis la ligne.
/// ÉCARTS : une valeur trop longue est refusée avec la longueur de la colonne (RIG v2 la coupe en silence) ; le remplacement d'un juge lié, que RIG v2 ouvre alors
/// (PROC_SUPP_ACTEUR_JUD), est un autre écran : le refus dit par quoi le juge est tenu.
/// </summary>
internal static class FichesJuge
{
    internal const string Ecran = "Acteurs", Procedure = "GJUGE";
    internal static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Creer, TypeGeste.Modifier, TypeGeste.Supprimer];

    private const string Texte = "texte", Date = "date", Case = "case", Choix = "choix";
    private const string Abrege = "Abrégé", Actif = "Actif", Civilite = "Civilité", Nom = "Nom", Prenom = "Prénom", Mail = "Adresse mail", Telephone = "Téléphone", Fax = "Fax",
                         Debut = "Date de prise en fonction", Fin = "Date de fin de fonction", Statut = "Statut du juge", Chambre = "Chambre", Section = "Section",
                         Commissaire = "Juge commis ou commissaire", Suppleant = "Juge commissaire suppléant", Prevention = "Juge de prévention", TypeVoie = "Type de voie";
    private const string Identite = "Identité", Adresse = "Adresse", Fonctions = "Fonction", Roles = "Rôles", Signature = "Signature dématérialisée";

    private sealed record Champ(string Titre, string Section, string Nature, string? Colonne, int? Taille = null, bool Obligatoire = false);

    /// <summary>Les champs de la fiche, dans l'ordre de RIG v2 (_LinkDonnees :241-298) ; tailles des colonnes de RIG_DEV.</summary>
    private static readonly Champ[] Colonnes =
    [
        new(Civilite, Identite, Choix, "JUG_CIVILITE", 7, true), new(Nom, Identite, Texte, "JUG_NOM", 35, true), new(Prenom, Identite, Texte, "JUG_PRENOM", 20),
        new(Abrege, Identite, Texte, "JUG_ABREGE", 16), new(Actif, Identite, Case, "JUG_ACTIF"), new(Telephone, Identite, Texte, "JUG_TELEPHONE", 15), new(Fax, Identite, Texte, "JUG_FAX", 15),
        new(Mail, Identite, Texte, "JUG_ADRESSE_MAIL", 70),
        new(Statut, Fonctions, Choix, "JUG_STATUT", 3), new(Chambre, Fonctions, Choix, "JUG_CHAMBRE", 5), new(Section, Fonctions, Choix, "JUG_SECTION", 10),
        new(Debut, Fonctions, Date, "JUG_DATE_DEBUT"), new(Fin, Fonctions, Date, "JUG_DATE_FIN"), new("Bureau", Fonctions, Texte, "JUG_BUREAU", 100), new("Texte lié", Fonctions, Texte, "JUG_TEXTE_LIE", 128),
        .. new[]
        {
            (Prevention, "JUG_JUGE_PREVENTION"), (Suppleant, "JUG_JUGE_COMMISS_SUPPLEANT"), (Commissaire, "JUG_JUGE_COMMISSAIRE"), ("Juge chargé du RCS civil", "JUG_JUGE_RCS_CIVIL"),
            ("Juge chargé du RCS commercial", "JUG_JUGE_RCS_COMMERCE"), ("Juge rapporteur", "JUG_JUGE_RAPPORTEUR"), ("Juge des expertises", "JUG_JUGE_EXPERTISES"),
            ("Juge des injonctions de payer", "JUG_JUGE_IP"), ("Juge des ordonnances présidentielles", "JUG_JUGE_ORDO"), ("Présidence des référés", "JUG_PRESIDENCE_REFERE"),
            ("Présidence d'audience", "JUG_PRESIDENCE_AUDIENCE"), ("Présidence de la juridiction", "JUG_PRESIDENCE_JURIDICTION"),
        }.Select(r => new Champ(r.Item1, Roles, Choix, r.Item2, 1, true)),
    ];

    /// <summary>L'adresse (Ult_Adresse, JUG_ID_ADRBS -> rcs.Adresse), champ par champ.</summary>
    private static readonly (string Titre, string Colonne, int Taille)[] ChampsAdresse =
    [
        ("Numéro de voie", "NumeroVoie", 15), ("Complément de numéro", "ComplementNumero", 7), (TypeVoie, "TypeVoie", 4), ("Voie", "NomVoie", 70), ("Suite d'adresse", "SuiteAdresse", 255),
        ("Boîte postale", "BoitePostale", 7), ("Code postal", "CodePostal", 10), ("Localité", "Localite", 70),
    ];

    /// <summary>Les types d'instance signés, dans l'ordre où « Valider » les accole (:135-143) ; leur code, sans « ; ».</summary>
    private static readonly (string Titre, string Code)[] Signatures =
        [("IP", "IP"), ("OP", "RP"), ("JC", "JC"), ("Référé", "09"), ("PC", "08"), ("Contentieux", "07"), ("RC", "RC"), ("Prévention", "PR")];

    /// <summary>Les statuts d'un juge (ULT_COMBO_STATUT, parametre « JUGE » : R_STATUT_JUGE = 1) ; ref.Statut porte aussi ceux des greffiers et du parquet, sans dire lesquels.
    /// Relus dans RIG_DEV le 24/12/2026.</summary>
    private static readonly string[] StatutsJuge = ["JC", "JCS", "JIP", "JRC", "JUC", "JUG", "PCH", "PDT", "PTC", "VPR"];

    private const string Indetermine = "9";
    private static readonly ChoixJuge[] OuiNon = [new("0", "0 - Non"), new("1", "1 - Oui"), new(Indetermine, "9 - Indéterminé")];

    // ================================================================ LECTURE

    /// <summary>La fiche du juge <paramref name="id"/>, ou une fiche vierge (0) ; null si le juge n'existe pas.</summary>
    internal static async Task<FicheJugeLue?> LireAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        var valeurs = await ValeursAsync((sql, p) => LectureV2.LireAsync(cn, sql, ct, p), id, ct);
        if (valeurs is null) return null;
        async Task<ChoixJuge[]> Liste(string sql, string titre)
        {
            var choix = new List<ChoixJuge>();
            await using (var r = await LectureV2.LireAsync(cn, sql, ct))
                while (await r.ReadAsync(ct)) choix.Add(new(FormeLigne.Texte(r, "Code").Trim(), FormeLigne.Texte(r, "Libelle").Trim()));
            // Un code que la liste ne propose plus reste montre sur la fiche qui le porte.
            if (valeurs[titre] is { Length: > 0 } v && !choix.Exists(c => c.Code == v)) choix.Add(new(v, v));
            return [.. choix];
        }
        var listes = new Dictionary<string, ChoixJuge[]>
        {
            [Civilite] = await Liste("SELECT Code, Libelle FROM ref.Civilite WHERE EstActif = 1 ORDER BY Libelle", Civilite),
            [Statut] = await Liste($"SELECT Code, Libelle FROM ref.Statut WHERE Code IN ({string.Join(", ", StatutsJuge.Select(s => $"'{s}'"))}) ORDER BY Libelle", Statut),
            [Chambre] = await Liste("SELECT Code, Libelle FROM pcol.Chambre WHERE EstActif = 1 ORDER BY Libelle", Chambre),
            [TypeVoie] = await Liste("SELECT Code, Libelle FROM ref.TypeVoie ORDER BY Libelle", TypeVoie),
            [Section] = await Liste("SELECT Code, Libelle FROM pcol.Section WHERE EstActif = 1 ORDER BY Libelle", Section),
        };
        return new FicheJugeLue(id,
        [
            .. Colonnes.Where(c => c.Section == Identite).Select(Vu),
            .. ChampsAdresse.Select(a => new ChampFicheJuge(a.Titre, Adresse, a.Titre == TypeVoie ? Choix : Texte, a.Taille, false, valeurs[a.Titre], listes.GetValueOrDefault(a.Titre) ?? [])),
            .. Colonnes.Where(c => c.Section != Identite).Select(Vu),
            .. Signatures.Select(s => new ChampFicheJuge(CleSignature(s.Titre), Signature, Case, null, false, valeurs[CleSignature(s.Titre)], [])),
        ]);
        ChampFicheJuge Vu(Champ c) => new(c.Titre, c.Section, c.Nature, c.Taille, c.Obligatoire, valeurs[c.Titre], c.Section == Roles ? OuiNon : listes.GetValueOrDefault(c.Titre) ?? []);
    }

    private static string CleSignature(string titre) => $"Signature {titre}";

    /// <summary>Les valeurs de la fiche par titre de champ (cases « oui » ou vides, dates aaaa-mm-jj) ; celles d'un juge neuf pour 0.</summary>
    private static async Task<Dictionary<string, string>?> ValeursAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, int id, CancellationToken ct)
    {
        var v = Colonnes.ToDictionary(c => c.Titre, c => c.Section == Roles ? Indetermine : c.Titre == Actif ? "oui" : "", StringComparer.Ordinal);
        foreach (var a in ChampsAdresse) v[a.Titre] = "";
        foreach (var s in Signatures) v[CleSignature(s.Titre)] = "";
        if (id == 0) return v;
        int? adresse;
        string signees;
        await using (var r = await lire($"SELECT {string.Join(", ", Colonnes.Select(c => c.Colonne))}, JUG_ID_ADRBS, JUG_SIGNATURE_DEMAT_TYPE_INSTANCES FROM v2.JUGE WHERE JUG_ID_JUG = @id", [new SqlParameter("@id", id)]))
        {
            if (!await r.ReadAsync(ct)) return null;
            foreach (var c in Colonnes)
                v[c.Titre] = r[c.Colonne!] switch
                {
                    DBNull => "",
                    bool b => b ? "oui" : "",
                    DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    var x => Convert.ToString(x, CultureInfo.InvariantCulture)!.Trim(),
                };
            adresse = r["JUG_ID_ADRBS"] as int?;
            signees = FormeLigne.Texte(r, "JUG_SIGNATURE_DEMAT_TYPE_INSTANCES");
        }
        foreach (var s in Signatures) v[CleSignature(s.Titre)] = signees.Contains(s.Code, StringComparison.Ordinal) ? "oui" : "";
        if (adresse is { } a2)
            await using (var r = await lire($"SELECT {string.Join(", ", ChampsAdresse.Select(a => a.Colonne))} FROM rcs.Adresse WHERE Id = @id", [new SqlParameter("@id", a2)]))
                if (await r.ReadAsync(ct))
                    foreach (var a in ChampsAdresse) v[a.Titre] = FormeLigne.Texte(r, a.Colonne).Trim();
        return v;
    }

    // ================================================================ ECRITURE

    internal static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, RoutesFicheJuge.Fonction, ct)) return IssueGeste.Refuser(EditionsEtatsV2.NonAutorise(RoutesFicheJuge.Fonction));
        var creation = geste.Demande.Type == TypeGeste.Creer;
        var id = 0;
        if (!creation && !int.TryParse(geste.Demande.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out id)) return IssueGeste.Refuser("Choisissez un juge.");
        if (!creation)
            await using (var r = await geste.LireAsync("SELECT JUG_ID_JUG FROM v2.JUGE WITH (UPDLOCK) WHERE JUG_ID_JUG = @id", ct, new SqlParameter("@id", id)))
                if (id == 0 || !await r.ReadAsync(ct)) return IssueGeste.Refuser($"Juge introuvable dans la base du greffe ({geste.Demande.Ids.FirstOrDefault()}).");
        var avant = (await ValeursAsync((sql, p) => geste.LireAsync(sql, ct, p), id, ct))!;
        if (geste.Demande.Type == TypeGeste.Supprimer) return await SupprimerAsync(geste, id, avant, ct);

        var apres = new Dictionary<string, string>(avant, StringComparer.Ordinal);
        foreach (var (titre, valeur) in geste.Demande.Valeurs)
        {
            if (!apres.ContainsKey(titre)) return IssueGeste.Refuser($"« {titre} » n'est pas un champ de la fiche d'un juge.");
            apres[titre] = valeur?.Trim() ?? "";
        }
        apres[Mail] = string.Join(";", apres[Mail].Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));       // ULT_TEXT_MULTIMAIL
        foreach (var r in Colonnes.Where(c => c.Section == Roles)) if (apres[r.Titre].Length == 0) apres[r.Titre] = Indetermine;                       // ULT_COMBO_TITULAIRE.cs:10-12
        if (!creation && apres.All(x => avant[x.Key] == x.Value)) return IssueGeste.Refuser("Rien à enregistrer : aucune valeur ne change.");
        if (await ControlerAsync(geste, id, avant, apres, ct) is { } refus) return refus;

        // L'adresse : la meme, une autre (reprise si elle existe deja, comme RIG v2), ou aucune.
        var ligne = Colonnes.ToDictionary(c => c.Colonne!, c => Valeur(c, apres[c.Titre]));
        if (ChampsAdresse.Any(a => apres[a.Titre] != avant[a.Titre]))
        {
            string A(string colonne) => apres[ChampsAdresse.First(a => a.Colonne == colonne).Titre];
            int? adresse = null;
            if (ChampsAdresse.Any(a => apres[a.Titre].Length > 0)
                && (adresse = await EcrivainNotificationsLc.AdresseBaseAsync(geste, A("NumeroVoie"), A("ComplementNumero"), A("TypeVoie"), A("NomVoie"), A("CodePostal"), A("Localite"), A("SuiteAdresse"), A("BoitePostale"), ct)) is null)
                return IssueGeste.Refuser(IssueGeste.Champ(Adresse, "Code postal", "Adresse incomplète : il faut le code postal et la localité, et une voie avec un numéro."));
            ligne["JUG_ID_ADRBS"] = adresse;
        }
        ligne["JUG_SIGNATURE_DEMAT_TYPE_INSTANCES"] = string.Concat(Signatures.Where(s => apres[CleSignature(s.Titre)] == "oui").Select(s => s.Code + ";"));
        ligne["JUG_TOP_EXPERIAN"] = false;
        if (creation) id = await CreationV2.InsererAsync(geste, "v2.JUGE", "JUG_ID_JUG", ligne, ct);
        else
            await geste.EcrireAsync($"UPDATE v2.JUGE SET {string.Join(", ", ligne.Keys.Select((c, i) => $"{c} = @p{i}"))} WHERE JUG_ID_JUG = @id", ct,
                [.. ligne.Values.Select((x, i) => new SqlParameter($"@p{i}", x ?? DBNull.Value)), new SqlParameter("@id", id)]);

        var qui = apres[Abrege].Length > 0 ? apres[Abrege] : apres[Nom];
        var (_, _, refusDemande) = await EditionsV2.DemandeProcessusValideeAsync(geste, Procedure, $"{(creation ? "Création" : "Modification")} du juge : {apres[Abrege]}".TrimEnd(), ct);
        if (refusDemande is not null) return IssueGeste.Refuser(refusDemande);
        var changes = apres.Where(x => creation ? x.Value.Length > 0 : avant[x.Key] != x.Value).Select(x => x.Key).ToList();
        return IssueGeste.Ecrit(creation ? $"Juge {qui} créé." : $"Juge {qui} enregistré.", [id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("reglage", $"le juge {qui}", $"Juge-{id}", creation ? "a cree" : "a modifie", creation ? null : changes.ToDictionary(c => c, c => avant[c]), changes.ToDictionary(c => c, c => apres[c])));
    }

    /// <summary>Une valeur saisie dans le type de sa colonne ; vide : NULL (un role vide a deja sa valeur « 9 »).</summary>
    private static object? Valeur(Champ c, string v) => c.Nature switch
    {
        Case => v == "oui",
        Date => v.Length == 0 ? null : DateTime.ParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => v.Length == 0 ? null : v,
    };

    private static async Task<IssueGeste?> ControlerAsync(GesteEnCours geste, int id, Dictionary<string, string> avant, Dictionary<string, string> apres, CancellationToken ct)
    {
        IssueGeste Refus(string titre, string message) => IssueGeste.Refuser(IssueGeste.Champ(Colonnes.FirstOrDefault(c => c.Titre == titre)?.Section ?? Adresse, titre, message));
        foreach (var c in Colonnes)
        {
            if ((c.Obligatoire || c.Titre == Abrege && apres[Actif] == "oui") && apres[c.Titre].Length == 0) return Refus(c.Titre, $"{ControlesSaisieV2.ChampObligatoire} : {c.Titre}.");
            if (c.Taille is { } taille && apres[c.Titre].Length > taille) return Refus(c.Titre, $"« {c.Titre} » : {apres[c.Titre].Length} caractères, la colonne en porte {taille}.");
            if (c.Nature == Date && apres[c.Titre].Length > 0 && !DateTime.TryParseExact(apres[c.Titre], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                return Refus(c.Titre, $"« {c.Titre} » : une date (jj/mm/aaaa) ({apres[c.Titre]}).");
            if (c.Section == Roles && !Array.Exists(OuiNon, o => o.Code == apres[c.Titre])) return Refus(c.Titre, $"« {c.Titre} » : oui, non ou indéterminé.");
        }
        foreach (var a in ChampsAdresse)
            if (apres[a.Titre].Length > a.Taille) return Refus(a.Titre, $"« {a.Titre} » : {apres[a.Titre].Length} caractères, la colonne en porte {a.Taille}.");
        foreach (var (titre, table, colonne) in new[] { (Civilite, "ref.Civilite", "Code"), (Statut, "ref.Statut", "Code"), (Chambre, "pcol.Chambre", "Code"), (Section, "pcol.Section", "Code"), (TypeVoie, "ref.TypeVoie", "Code") })
            if (apres[titre].Length > 0 && apres[titre] != avant[titre])
                await using (var r = await geste.LireAsync($"SELECT 1 FROM {table} WHERE {colonne} = @c", ct, new SqlParameter("@c", apres[titre])))
                    if (!await r.ReadAsync(ct)) return Refus(titre, $"« {titre} » : {apres[titre]} n'est pas dans la liste du greffe.");

        if (apres[Abrege].Length == 0 && apres[Prenom].Length == 0) return Refus(Prenom, "Saisir le prénom du juge : Quand l'abrégé n'est pas renseigné, le prénom est obligatoire.");
        if (apres[Abrege].Length > 0)
        {
            if (apres[Abrege] != avant[Abrege])
                await using (var r = await geste.LireAsync("SELECT 1 FROM v2.JUGE WHERE JUG_ABREGE = @a AND JUG_ID_JUG <> @id", ct, new SqlParameter("@a", apres[Abrege]), new SqlParameter("@id", id)))
                    if (await r.ReadAsync(ct)) return Refus(Abrege, "Saisir un abrégé différent : L'abrégé d'un juge doit être unique.");
        }
        else if (new[] { Civilite, Nom, Prenom }.Any(t => apres[t] != avant[t]))
            await using (var r = await geste.LireAsync("SELECT 1 FROM v2.JUGE WHERE JUG_CIVILITE = @c AND JUG_NOM = @n AND JUG_PRENOM = @p AND JUG_ID_JUG <> @id", ct, new SqlParameter("@c", apres[Civilite]),
                             new SqlParameter("@n", apres[Nom]), new SqlParameter("@p", apres[Prenom]), new SqlParameter("@id", id)))
                if (await r.ReadAsync(ct)) return Refus(Civilite, "Saisir une combinaison civilité, nom et prénom différente : La combinaison civilité, nom et prénom d'un juge doit être unique.");
        foreach (var (titre, fonctions, tenu) in new[] { (Commissaire, "'JC', 'JCT'", "juge commis ou commissaire titulaire"), (Suppleant, "'JCS'", "juge commissaire suppléant"),
                     (Prevention, "'JCP'", "juge commissaire de la prévention") })
            if (apres[titre] == "0" && id > 0)
                await using (var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM v2.ETRE_JUGE_COMM WHERE ETJCM_ID_JUG = @id AND ETJCM_FONCTION_PC IN ({fonctions})", ct, new SqlParameter("@id", id)))
                    if (await r.ReadAsync(ct)) return Refus(titre, $"Propriété incorrecte : Le Juge est déjà {tenu}. Impossible de mettre la propriété à non.");
        if (apres[Debut].Length > 0 && apres[Fin].Length > 0 && string.CompareOrdinal(apres[Debut], apres[Fin]) > 0)
            return Refus(Debut, "Date : La date de début ne peut pas être inférieure à la date de fin.");
        foreach (var titre in new[] { Telephone, Fax })
            if (apres[titre].Length > 0 && !ControlesSaisieV2.Telephone.IsMatch(apres[titre])) return Refus(titre, $"« {titre} » : {ControlesSaisieV2.TelephoneInvalide}.");
        return apres[Mail].Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(m => !ControlesSaisieV2.Courriel.IsMatch(m)) is { } faux
            ? Refus(Mail, $"« {Mail} » : Courriel ({faux}) invalide.") : null;
    }

    /// <summary>Ce qui tient un juge (Juge.HaveLiaisonEntite :496-511), dans l'ordre de RIG v2 : la table, sa condition, son nom.</summary>
    private static readonly (string Table, string Condition, string Quoi)[] Liens =
    [
        ("v2.SIEGER", "SGR_ID_JUG = @id", "une composition d'audience"), ("v2.AUDIENCE_CABINET", "AUDNC_ID_JUG = @id", "une audience"), ("pcol.Audience", "IdJuge = @id", "une audience"),
        ("v2.INSTANCE", "INSTN_ID_JUG = @id", "une instance"), ("v2.DECISION_JUDICIAIRE", "DCJDC_ID_JUG = @id OR DCJDC_TYPE_DEPOSANT_GED = 'JUGE' AND DCJDC_ID_DEPOSANT_GED = @id", "une décision"),
        ("v2.ETRE_JUGE_COMM", "ETJCM_ID_JUG = @id", "une procédure collective ou une prévention"), ("v2.MESURE", "MSINS_ID_JUG = @id", "une mesure"), ("v2.INSTANCE_JUGE", "JUGIN_ID_JUG = @id", "une instance"),
        ("v2.EVENEMENT_PROCEDURE", "EVNPR_TYPE_DEPOSANT_GED = 'JUGE' AND EVNPR_ID_DEPOSANT_GED = @id", "un événement de procédure"),
        ("v2.VIDIGED_INDEX", "VGIDX_TYPE_DEPOSANT = 'JUGE' AND VGIDX_ID_DEPOSANT = @id", "un document numérisé"), ("v2.DOCUMENT_DOSSIER", "DCMDS_ID_JUG = @id", "un document de dossier"),
        ("v2.DEMAT_CFEC_AJMJ_VIDIGED", "CFECAJV_TYPE_DEPOSANT = 'JUGE' AND CFECAJV_ID_DEPOSANT = @id", "un échange dématérialisé"),
    ];

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, int id, Dictionary<string, string> fiche, CancellationToken ct)
    {
        foreach (var (table, condition, quoi) in Liens)
        {
            await using (var existe = await geste.LireAsync("SELECT OBJECT_ID(@t)", ct, new SqlParameter("@t", table)))
                if (!await existe.ReadAsync(ct) || existe.IsDBNull(0)) continue;
            await using var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {table} WHERE {condition}", ct, new SqlParameter("@id", id));
            if (await r.ReadAsync(ct)) return IssueGeste.Refuser($"Ce juge ne se supprime pas : il est lié à {quoi}. RIG v2 demande alors de le remplacer par un autre juge.");
        }
        var civilite = "";
        await using (var r = await geste.LireAsync("SELECT LibelleAbrege FROM ref.Civilite WHERE Code = @c", ct, new SqlParameter("@c", fiche[Civilite])))
            if (await r.ReadAsync(ct)) civilite = FormeLigne.Texte(r, "LibelleAbrege").Trim();
        var nom = $"{(fiche[Civilite] is "PM" or "ND" ? "" : civilite)} {fiche[Nom]} {fiche[Prenom]}".Trim();                                             // Outils.FormerNomComplet
        var (_, _, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, Procedure, $"Suppression du juge : {nom}", ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        static string Couper(string s, int n) => s.Length <= n ? s : s[..n];
        await geste.InsererAsync("v2.ACTEUR_SUPP", "ACTSUP_ID_ACTSUP", new Dictionary<string, object?>
        {
            ["ACTSUP_TABLE_SUPP"] = "JUGE", ["ACTSUP_ID_SUPP"] = id, ["ACTSUP_REQUETE"] = "Aucune mise à jour à faire", ["ACTSUP_DATE_CREATION"] = geste.Maintenant,
            ["ACTSUP_AUTEUR"] = Couper($"{geste.Agent.NomAffiche} ({geste.Agent.CompteWindows})", 128),
            ["ACTSUP_SUPP_DESIGNATION"] = $"{nom} {(fiche[Abrege].Length > 0 ? $"({fiche[Abrege]})" : "")}", ["ACTSUP_REMPL_DESIGNATION"] = "",
        }, ct);
        await geste.EcrireAsync("DELETE FROM v2.JUGE WHERE JUG_ID_JUG = @id", ct, new SqlParameter("@id", id));
        return IssueGeste.Ecrit($"Juge {nom} supprimé.", [id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("reglage", $"le juge {nom}", $"Juge-{id}", "a supprime", fiche.Where(x => x.Value.Length > 0).ToDictionary(x => x.Key, x => x.Value), null));
    }
}
