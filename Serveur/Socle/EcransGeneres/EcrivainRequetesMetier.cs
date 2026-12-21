using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Requêtes métier » (PROC_REQUETES, forme Etat) : le geste « Exécuter » joue LA requete choisie du catalogue (commun.REQUETE, lue par
/// LecteurRequetesMetier.cs) sur la base du greffe, en LECTURE SEULE, et rend son resultat. Mode d'emploi : EcrivainEcran.cs. Lot 4 du plan
/// « Copie de dev de RIG v3 enrichie », 29/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_REQUETES :
///   - OPE_RESULTAT.ExecuterRequete (OPE_RESULTAT.cs:196-224) : sans requete choisie, « Veuillez sélectionner une requête. » ; les criteres
///     (OPE_CRITERES) sont tous obligatoires (Processus.Verifier) ; chaque « @Nom » du texte prend la valeur saisie du critere Nom, typee par
///     REQCRIT_TYPE_DATA (_ApplyFiltresToRequeteSql, :140-185) ; puis RequetesHelper.CheckRequeteSql (le controle de securite repris ICI,
///     au mot pres : ControlerRequeteSql) ; puis la limite de lignes (_ApplyTopMaxToRequeteSql, :125-138 : « #TOP# » devient « TOP(n) »,
///     sans lui SET ROWCOUNT n) ; enfin le badge « Nombre de données extraites : N », « (résultat probablement tronqué : limite de n lignes
///     atteinte) » quand N atteint n (:213-219) ;
///   - la limite n : ultTopMax, 10 000 par defaut (_DEFAULT_TOP_MAX_CRITERES, OPE_CRITERES.cs:13), une valeur negative revient a 10 000
///     (:87-90) : le parametre « Lignes au plus » de l'ecran ;
///   - la valeur par defaut d'un critere (OPE_CRITERES.cs:118-232) : le texte de REQCRIT_DEFAULT_VALUE, ou, pour une date, une liste de
///     parametres « PatternDate=...;Precedent=...; » calculee a partir du jour (DefautDate, la V2 ligne a ligne -- y compris la semaine, que
///     la V2 fait commencer au PROCHAIN lundi quand le jour n'en est pas un : reprise telle quelle).
/// CE QUE FAIT LA V3 :
///   - les valeurs saisies arrivent dans le parametre « Critères » de l'ecran, « Libellé = valeur » separes par « ; » (le libelle du critere
///     ou son nom) : l'ecran Etat n'a pas de formulaire qui change avec la requete ; un critere absent prend sa valeur par defaut ;
///   - un « @Nom » devient un PARAMETRE SQL type (jamais du texte colle, comme la V2 colle ses DBString.ToSQL), borne au nom entier (la V2
///     remplace aussi « @Nom » dans « @NomSuite ») ; une date que ni le format du jour (jj/mm/aaaa) ni celui de l'ecran (aaaa-mm-jj) ne lit
///     est refusee (la V2 la colle telle quelle, et SQL Server echoue) ;
///   - la base de RIG v3 range les tables de RIG v2 dans le schema v2 : SchemaV2 (cs) qualifie leurs noms ;
///   - la requete s'execute par GesteEnCours.LireAsync, qui n'admet qu'un SELECT SEUL (LectureV2.ExigerLecture) : un texte que la V2 accepte
///     mais qui n'en est pas un (WITH, DECLARE, plusieurs instructions, table temporaire #) est refuse, nomme ; sans « #TOP# », la limite
///     s'applique a la lecture (les n premieres lignes rendues, ce que fait SET ROWCOUNT a l'instruction finale) ;
///   - LE RESULTAT : la V2 l'affiche dans une grille (OPE_RESULTAT, ultResultat) et l'exporte par « Exporter » (FORM_REQUETES.cs:66-70,
///     OPE_RESULTAT.Exporter, :227-262) ; l'ecran Etat de la V3 n'a pas de grille pour un resultat aux colonnes libres : il est rendu au poste
///     en classeur (ClasseurExcel.cs, celui de l'Export Excel), et l'execution est placee dans la FILE DES EDITIONS (decision du plan : un
///     geste de la V2 qui n'ecrit rien pose son edition), une demande REPORT_SQL (une requete mise en tableau) au nom de la requete, processus
///     REQUETES. Aucune ligne : refuse, le badge et le message d'« Exporter » de la V2 (« Il n'y a aucune donnée à exporter. », :235-238).
///   - REFUS DE LA V3 : plusieurs requetes visees (la V2 en execute UNE, celle de sa liste deroulante) ; une requete hors du catalogue que
///     le greffe voit ; un texte que SQL Server refuse (gravite 15 ou 16 : syntaxe, table ou colonne que la base de RIG v3 n'a pas).
/// LES FAVORIS (lot 16 du plan-0b5d53ce, 04/12/2026) : « Ajouter aux favoris » et « Retirer des favoris » (ultAddFavori, ultSuppFavoris,
/// OPE_REQUETE.cs:185-202, apres la question de RIG v2, posee par l'ecran) sur LA requete a l'ecran ; la liste les montre
/// (LecteurRequetesMetier, ILectureDeLAgent). Comme _DoChargerFavoris (:115-126) puis _SauveFavoris (:141-159) : les favoris de l'agent
/// (ref.ParametreUtilisateur de son compte RIG v2, soc.Compte.IdV2, « ProcRequetes_Fav_ » tries par nom) relus, sans ceux dont la requete
/// n'existe plus ; la requete ajoutee a la fin (« id;REQ_NOM ») ou retiree ; les parametres en TROP supprimes (les derniers par nom), puis
/// « ProcRequetes_Fav_01 » a « _NN » poses dans l'ordre (SetParametre, Utilisateur.cs:170-180 : la valeur d'un nom deja la est remplacee ;
/// CreateParametreUtilisateur, ParametreUtilisateur.cs:62-68 : nom et valeur tels quels). Refus de la V3, nommes : la requete deja favorite
/// (RIG v2 cache alors « Ajouter », _UpdateButtonsFavoris :168-177) ou pas favorite (il cache « Supprimer ») ; un agent sans compte RIG v2.
/// Trace : famille « compte » (Compte d'agent), « a modifie », les favoris avant et apres.
/// NON REPRIS (nommes dans le descripteur) : Ajouter, Modifier, Dupliquer, Supprimer une requete et « Voir la requête SQL » (reserves a un
/// agent d'Amitel, FORM_REQUETES.cs:44-55 : le catalogue est COMMUN a tous les greffes dans COMMUN_RIG, la V3 en tient une copie par base de
/// greffe -- l'ecrire ici ne le changerait que pour ce greffe).
/// Trace : famille « demande », l'execution placee dans la file des editions, « a cree ».
/// </summary>
internal sealed partial class EcrivainRequetesMetier : IEcrivainEcran
{
    public string Procedure => "PROC_REQUETES";
    public string Ecran => "Requêtes métier";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur (Configurer.cs), au mot pres.</summary>
    internal const string Executer = "Exécuter";

    /// <summary>Les parametres de l'ecran (Configurer.cs) qui portent les valeurs des criteres et la limite de lignes.</summary>
    internal const string ParametreCriteres = "Critères", ParametreLignes = "Lignes au plus";

    /// <summary>_DEFAULT_TOP_MAX_CRITERES (OPE_CRITERES.cs:13).</summary>
    internal const int LignesParDefaut = 10000;

    /// <summary>Le processus de RIG v2 et la source de la demande d'edition.</summary>
    internal const string Processus = "REQUETES", Source = "Requêtes métier";

    /// <summary>OPE_RESULTAT.ExecuterRequete (OPE_RESULTAT.cs:197-201), au mot pres.</summary>
    internal const string AucuneRequete = "Veuillez sélectionner une requête.";

    internal static string PlusieursRequetes(int n, string geste = Executer) =>
        $"Veuillez sélectionner une requête : {n} requêtes sont à l'écran, RIG v2 {(geste == Executer ? "en exécute" : "met dans vos favoris")} " +
        "une seule. Précisez le paramètre « Requête ».";

    /// <summary>Les boutons des favoris (ultAddFavori, ultSuppFavoris), au mot pres du descripteur (Configurer.cs).</summary>
    internal const string AjouterFavori = "Ajouter aux favoris", RetirerFavori = "Retirer des favoris";

    internal static string DejaFavorite(string nom) => $"La requête « {nom} » est déjà dans vos favoris.";

    internal static string PasFavorite(string nom) => $"La requête « {nom} » n'est pas dans vos favoris.";

    internal const string SansCompteV2 =
        "Votre compte n'a pas de compte RIG v2 (soc.Compte.IdV2) : vos favoris ne peuvent pas être gardés, rien n'est enregistré.";

    internal static string Introuvable(string id) => $"Requête introuvable ({id}) : relisez la liste.";

    internal static string CritereObligatoire(string libelle) => $"Le critère « {libelle} » est obligatoire.";

    internal static string PasUneDate(string libelle, string valeur) => $"Le critère « {libelle} » n'est pas une date : « {valeur} ».";

    internal static string PasUnSelectSeul(string nom) =>
        $"« {nom} » : RIG v3 n'exécute qu'un SELECT seul (sans WITH, DECLARE, « ; » ni table temporaire) : la requête n'est pas exécutée.";

    internal static string NonExecutable(string nom, string erreur) => $"« {nom} » : la requête ne s'exécute pas sur la base de RIG v3 : {erreur}";

    internal static string Badge(int lignes, int limite)
        => $"Nombre de données extraites : {lignes.ToString(CultureInfo.InvariantCulture)}"
           + (limite > 0 && lignes >= limite ? $" (résultat probablement tronqué : limite de {limite.ToString(CultureInfo.InvariantCulture)} lignes atteinte)" : "");

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nomGeste = geste.Demande.Nom;
        if (nomGeste is not (Executer or AjouterFavori or RetirerFavori))
            return IssueGeste.Refuser($"« {nomGeste} » : ce geste n'existe pas dans « Requêtes métier ».");
        var ids = geste.Demande.Ids.Where(i => !string.IsNullOrWhiteSpace(i)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser(AucuneRequete);
        if (ids.Length > 1) return IssueGeste.Refuser(PlusieursRequetes(ids.Length, nomGeste!));
        if (!int.TryParse(ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return IssueGeste.Refuser(Introuvable(ids[0]));

        // La requete, si l'agent la voit (le filtre du lecteur : LectureCommune.RequetesAsync, sans les desactivees, que la V2 ouvre
        // aussi par un domaine ; un agent d'Amitel voit celles de tous les greffes, OPE_REQUETE.cs:299-303). Le greffe : celui de la
        // reprise commune, lu dans la transaction du geste.
        string? greffe = null;
        if (!geste.Agent.EstAmitel)
            await using (var r = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct))
                greffe = await r.ReadAsync(ct) ? r.GetString(0) : null;
        string nom, texte;
        await using (var r = await geste.LireAsync("""
                         SELECT r.REQ_NOM, r.REQ_SQL FROM commun.REQUETE AS r
                         WHERE r.REQ_ID_REQ = @id
                           AND (@g IS NULL OR r.REQ_CODE_GREFFE IS NULL OR CHARINDEX(@g, r.REQ_CODE_GREFFE COLLATE Latin1_General_BIN2) > 0)
                         """, ct, new SqlParameter("@id", id), new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = (object?)greffe ?? DBNull.Value }))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(Introuvable(ids[0]));
            nom = FormeLigne.Texte(r, "REQ_NOM");
            texte = r["REQ_SQL"] as string ?? "";
        }
        if (nomGeste != Executer) return await FavoriAsync(geste, id, nom, nomGeste == AjouterFavori, ct);
        var criteres = new List<(string Nom, string Libelle, string Type, string? Defaut)>();
        await using (var r = await geste.LireAsync("""
                         SELECT c.REQCRIT_NOM, c.REQCRIT_LIBELLE, c.REQCRIT_TYPE_DATA, c.REQCRIT_DEFAULT_VALUE FROM commun.REQUETE_CRITERE AS c
                         WHERE c.REQCRIT_REQUETE_ID = @id ORDER BY c.REQCRIT_NUM_ORDRE, c.REQCRIT_ID_REQCRIT
                         """, ct, new SqlParameter("@id", id)))
            while (await r.ReadAsync(ct))
                criteres.Add((FormeLigne.Texte(r, "REQCRIT_NOM"), FormeLigne.Texte(r, "REQCRIT_LIBELLE"), FormeLigne.Texte(r, "REQCRIT_TYPE_DATA"),
                              r["REQCRIT_DEFAULT_VALUE"] as string));

        // Les criteres : la valeur saisie, sinon la valeur par defaut (en tete) ; chaque « @Nom » devient un parametre type.
        var saisies = Saisies(geste.Demande.Valeurs.GetValueOrDefault(ParametreCriteres));
        var parametres = new List<SqlParameter>();
        var valeursLues = new Dictionary<string, string>(StringComparer.Ordinal);
        var sql = texte;
        foreach (var (nomCritere, libelle, type, defaut) in criteres)
        {
            if (string.Equals(type.Trim(), "Separateur", StringComparison.OrdinalIgnoreCase)) continue;
            var valeur = saisies.GetValueOrDefault(libelle) ?? saisies.GetValueOrDefault(nomCritere) ?? Defaut(type, defaut, geste.Maintenant.Date);
            if (string.IsNullOrWhiteSpace(valeur)) return IssueGeste.Refuser(CritereObligatoire(libelle));
            var nomParametre = $"@critere{parametres.Count.ToString(CultureInfo.InvariantCulture)}";
            var parametre = Parametre(nomParametre, type, valeur.Trim());
            if (parametre is null) return IssueGeste.Refuser(PasUneDate(libelle, valeur.Trim()));
            parametres.Add(parametre);
            valeursLues[libelle] = valeur.Trim();
            sql = Regex.Replace(sql, "@" + Regex.Escape(nomCritere) + @"(?![\w@#$])", nomParametre.Replace("$", "$$", StringComparison.Ordinal),
                                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        if (!ControlerRequeteSql(sql, out var refus)) return IssueGeste.Refuser(refus);

        // La limite (_ApplyTopMaxToRequeteSql) : « #TOP# » devient TOP(n) ; sans lui, la lecture s'arrete a n lignes (SET ROWCOUNT n).
        var limite = Limite(geste.Demande.Valeurs.GetValueOrDefault(ParametreLignes));
        var avecTop = sql.Contains("#TOP#", StringComparison.Ordinal);
        if (avecTop) sql = sql.Replace("#TOP#", $" TOP({limite.ToString(CultureInfo.InvariantCulture)}) ", StringComparison.Ordinal);
        var lecture = avecTop || limite <= 0 ? int.MaxValue : limite;
        // Les tables des domaines passes au modele neuf (CIVILITE, CODE_GREFFE... en ref.*, lot 4 du plan-ed72ac5b ; DILIGENCE_RCS, RELANCE_RCS...
        // en rcs.*, lot 5) : la requete les lit par une table commune a leur nom V2 (ModeleNeuf.AvecTablesCommunes), les autres tables prennent « v2. ».
        var tablesV2 = await TablesV2Async(geste, ct);
        tablesV2.ExceptWith(ModeleNeuf.Tables.Select(t => t.V2));
        sql = ModeleNeuf.AvecTablesCommunes(SchemaV2(sql, tablesV2).Trim());
        try { LectureV2.ExigerLecture(sql); }
        catch (InvalidOperationException) { return IssueGeste.Refuser(PasUnSelectSeul(nom)); }

        string[] entetes;
        var lignes = new List<object?[]>();
        try
        {
            await using var r = await geste.LireAsync(sql, ct, [.. parametres]);
            entetes = [.. Enumerable.Range(0, r.FieldCount).Select(r.GetName)];
            while (lignes.Count < lecture && await r.ReadAsync(ct))
            {
                var valeurs = new object?[r.FieldCount];
                r.GetValues(valeurs!);
                lignes.Add(valeurs);
            }
        }
        catch (SqlException e) when (e.Class is 15 or 16)
        {
            // Le texte que SQL Server refuse : rien n'est ecrit, le socle annule la transaction ; la premiere erreur est nommee.
            return IssueGeste.Refuser(NonExecutable(nom, e.Errors[0].Message));
        }
        var badge = Badge(lignes.Count, limite);
        if (lignes.Count == 0) return IssueGeste.Refuser($"« {nom} » : {badge}. Il n'y a aucune donnée à exporter.");

        var classeur = ClasseurExcel.Ecrire(nom, entetes.Select((e, k) => e.Length > 0 ? e : $"Colonne {k + 1}").ToArray(), lignes);
        var edition = await EditionsV2.DemandeEditionAsync(geste, null, EditionsV2.SansParametre(nom, "REPORT_SQL"), nom, null, null, null, null, ct,
            new Dictionary<string, object?> { ["DMNED_CODE_PROCESSUS"] = Processus, ["DMNED_LIBELLE_SOURCE"] = Source });
        var fichier = Fichier(nom);
        return new IssueGeste.Fait($"« {nom} » : {badge}. Résultat enregistré sur le poste ({fichier}) ; l'exécution est aussi placée dans la file des éditions.",
            [new TraceGeste("demande", $"l'exécution de la requête « {Couper(nom, 80)} »", EditionsV2.Texte(edition), "a cree", null,
                new { Requete = id, Nom = nom, Criteres = valeursLues, Lignes = lignes.Count, Colonnes = entetes.Length, Fichier = fichier,
                      Generation = "REPORT_SQL", File = "file des éditions" })],
            [EditionsV2.Texte(edition)])
        { Fichier = new FichierGeste(fichier, Convert.ToBase64String(classeur)) { EnBase64 = true } };
    }

    /// <summary>
    /// « Ajouter aux favoris » / « Retirer des favoris » de la requete <paramref name="id"/> (_AddFavori/_RemoveFavori puis _SauveFavoris,
    /// OPE_REQUETE.cs:104-113, :141-159) : en-tete de la classe.
    /// fix-ok: extension, pas un correctif (lot 16, 04/12/2026) -- cause mesuree du manque : la liste ne connaissait pas l'agent
    /// (ModuleEcransGeneres.cs:32-53 sans appelant) ; RIG_DEV n'a aucun « ProcRequetes_Fav_ » (lu le 04/12/2026) : la forme ecrite est celle
    /// du code de RIG v2 et des favoris de l'accueil de la meme table (ConsoleAccueil_Fav_15 = « P;RELCLI;RELCLI », agent 272).
    /// </summary>
    private static async Task<IssueGeste> FavoriAsync(GesteEnCours geste, int id, string nom, bool ajouter, CancellationToken ct)
    {
        int? idV2;
        await using (var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct,
                                                   new SqlParameter("@c", geste.Agent.CompteWindows)))
            idV2 = await r.ReadAsync(ct) && r["IdV2"] is int v ? v : null;
        if (idV2 is null) return IssueGeste.Refuser(SansCompteV2);

        // Les parametres de l'agent, tries par nom (GetParametres, Utilisateur.cs:161-166), puis ses favoris, une requete existante
        // chacun (_DoChargerFavoris : Requete.GetRequete, la requete disparue n'est pas rechargee, donc pas reecrite).
        var enBase = new List<(int Id, string Nom, string Valeur)>();
        await using (var r = await geste.LireAsync("""
                         SELECT Id, Nom, Valeur FROM ref.ParametreUtilisateur
                         WHERE IdUtilisateurV2 = @u AND Nom LIKE N'ProcRequetes[_]Fav[_]%' ORDER BY Nom
                         """, ct, new SqlParameter("@u", idV2.Value)))
            while (await r.ReadAsync(ct))
                enBase.Add((Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Nom"), r["Valeur"] as string ?? ""));
        var existantes = new HashSet<int>();
        await using (var r = await geste.LireAsync("SELECT REQ_ID_REQ FROM commun.REQUETE", ct))
            while (await r.ReadAsync(ct)) existantes.Add(Convert.ToInt32(r[0], CultureInfo.InvariantCulture));
        var favoris = new List<(int Id, string Libelle)>();
        foreach (var (_, _, valeur) in enBase)
        {
            var parts = valeur.Split(';', 2);
            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var f) && existantes.Contains(f)
                && favoris.All(x => x.Id != f))
                favoris.Add((f, parts[1]));
        }
        var avant = favoris.Select(f => $"{f.Id};{f.Libelle}").ToArray();
        var present = favoris.Any(f => f.Id == id);
        if (ajouter && present) return IssueGeste.Refuser(DejaFavorite(nom));
        if (!ajouter && !present) return IssueGeste.Refuser(PasFavorite(nom));
        if (ajouter) favoris.Add((id, nom));
        else favoris.RemoveAll(f => f.Id == id);

        // _SauveFavoris : les parametres en trop (les derniers par nom) supprimes, puis _01 a _NN poses dans l'ordre.
        for (var i = favoris.Count; i < enBase.Count; i++)
            await geste.EcrireAsync("DELETE FROM ref.ParametreUtilisateur WHERE Id = @id", ct, new SqlParameter("@id", enBase[i].Id));
        var restants = enBase.Take(favoris.Count).ToList();
        for (var k = 0; k < favoris.Count; k++)
        {
            var nomParametre = LecteurRequetesMetier.PrefixeFavori + (k + 1).ToString("00", CultureInfo.InvariantCulture);
            var valeur = $"{favoris[k].Id.ToString(CultureInfo.InvariantCulture)};{favoris[k].Libelle}";
            var deja = restants.FindIndex(p => string.Equals(p.Nom, nomParametre, StringComparison.OrdinalIgnoreCase));
            if (deja < 0)
                await geste.InsererAsync("ref.ParametreUtilisateur", "Id", new Dictionary<string, object?>
                {
                    ["IdUtilisateurV2"] = idV2.Value, ["Nom"] = nomParametre, ["Valeur"] = valeur,
                }, ct);
            else if (restants[deja].Valeur != valeur)
                await geste.EcrireAsync("UPDATE ref.ParametreUtilisateur SET Valeur = @v WHERE Id = @id", ct,
                                        new SqlParameter("@v", valeur), new SqlParameter("@id", restants[deja].Id));
        }
        var apres = favoris.Select(f => $"{f.Id.ToString(CultureInfo.InvariantCulture)};{f.Libelle}").ToArray();
        return IssueGeste.Ecrit(ajouter ? $"« {nom} » est ajoutée à vos favoris ({favoris.Count} favori{(favoris.Count > 1 ? "s" : "")})."
                                        : $"« {nom} » est retirée de vos favoris ({favoris.Count} favori{(favoris.Count > 1 ? "s" : "")}).",
            [id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("compte", $"les favoris des requêtes de {geste.Agent.CompteWindows}", idV2.Value.ToString(CultureInfo.InvariantCulture),
                           "a modifie", new { Favoris = avant }, new { Favoris = apres }));
    }

    /// <summary>Les valeurs saisies dans le parametre « Critères » : « Libellé = valeur ; Nom = valeur » (cles sans casse).</summary>
    internal static Dictionary<string, string> Saisies(string? texte)
    {
        var saisies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var morceau in (texte ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var egal = morceau.IndexOf('=', StringComparison.Ordinal);
            if (egal <= 0) continue;
            var valeur = morceau[(egal + 1)..].Trim();
            if (valeur.Length > 0) saisies[morceau[..egal].Trim()] = valeur;
        }
        return saisies;
    }

    /// <summary>La limite de lignes saisie ; 10 000 sans saisie ou pour une valeur negative (OPE_CRITERES.cs:61, :87-90).</summary>
    internal static int Limite(string? saisie)
        => int.TryParse(saisie?.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) && n >= 0 ? n : LignesParDefaut;

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>
    /// Le parametre SQL d'une valeur saisie, au type du critere (eTypeData de RequeteCritere.cs, lu sans casse, Texte a defaut) : Texte ->
    /// varchar, Entier -> int (une saisie illisible vaut 0, comme ToInt32 de la V2), Booleen -> bit (« true », « 1 », « oui »), Date et
    /// DateTime -> le jour (la V2 n'en garde que la date courte, OPE_CRITERES.GetValeur :365-372). Null : une date illisible.
    /// </summary>
    internal static SqlParameter? Parametre(string nom, string type, string valeur)
    {
        switch (type.Trim().ToUpperInvariant())
        {
            case "INT":
                return new SqlParameter(nom, SqlDbType.Int) { Value = int.TryParse(valeur, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : 0 };
            case "BOOL":
                return new SqlParameter(nom, SqlDbType.Bit)
                    { Value = valeur.Equals("true", StringComparison.OrdinalIgnoreCase) || valeur == "1" || valeur.Equals("oui", StringComparison.OrdinalIgnoreCase) };
            case "DATE":
            case "DATETIME":
                return DateTime.TryParseExact(valeur, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso)
                       || DateTime.TryParse(valeur, Francais, DateTimeStyles.None, out iso)
                    ? new SqlParameter(nom, SqlDbType.DateTime) { Value = iso.Date }
                    : null;
            default:
                return new SqlParameter(nom, SqlDbType.VarChar, 8000) { Value = valeur };
        }
    }

    /// <summary>
    /// La valeur par defaut d'un critere (OPE_CRITERES.cs:118-232) : pour une date, une liste « PatternDate=<motif>;Precedent=<oui>; » se
    /// calcule a partir de <paramref name="jour"/> (la V2 : DateTime.Today) ; sinon le texte de REQCRIT_DEFAULT_VALUE. Null sans defaut.
    /// </summary>
    internal static string? Defaut(string type, string? defaut, DateTime jour)
    {
        if (string.IsNullOrEmpty(defaut)) return null;
        var t = type.Trim().ToUpperInvariant();
        if ((t != "DATE" && t != "DATETIME") || !defaut.Contains(';') || !defaut.Contains('=')) return defaut;
        var p = defaut.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(m => m.Split('=', 2)).Where(m => m.Length == 2)
            .ToDictionary(m => m[0].Trim(), m => m[1].Trim(), StringComparer.OrdinalIgnoreCase);
        return p.TryGetValue("PatternDate", out var motif) && DefautDate(motif, p.TryGetValue("Precedent", out var pr) && EstVrai(pr), jour) is { } d
            ? d.ToString("dd/MM/yyyy", Francais)
            : defaut;
    }

    private static bool EstVrai(string s) => s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1";

    /// <summary>Les motifs de date de la V2 (ePatternDate, RequetesHelper.cs ; calculs d'OPE_CRITERES.cs:128-226), ligne a ligne.</summary>
    internal static DateTime? DefautDate(string motif, bool precedent, DateTime today)
    {
        var an = today.Year - (precedent ? 1 : 0);
        switch (motif)
        {
            case "FirstDayOfFirstQuarter": return new DateTime(an, 1, 1);
            case "LastDayOfFirstQuarter": return new DateTime(an, 3, 31);
            case "FirstDayOfSecondQuarter": return new DateTime(an, 4, 1);
            case "LastDayOfSecondQuarter": return new DateTime(an, 6, 30);
            case "FirstDayOfLastQuarter": return new DateTime(an, 10, 1);
            case "LastDayOfLastQuarter": return new DateTime(an, 12, 31);
            case "FirstDayOfCurrentQuarter":
            case "LastDayOfCurrentQuarter":
            {
                var trimestre = (today.Month - 1) / 3 + 1;
                var annee = today.Year;
                if (precedent && --trimestre < 1) { trimestre = 4; annee--; }
                return motif == "FirstDayOfCurrentQuarter"
                    ? new DateTime(annee, (trimestre - 1) * 3 + 1, 1)
                    : new DateTime(annee, (trimestre - 1) * 3 + 3, DateTime.DaysInMonth(annee, (trimestre - 1) * 3 + 3));
            }
            case "FirstDayOfFirstSemester": return new DateTime(an, 1, 1);
            case "LastDayOfFirstSemester": return new DateTime(an, 6, 30);
            case "FirstDayOfLastSemester": return new DateTime(an, 7, 1);
            case "LastDayOfLastSemester": return new DateTime(an, 12, 31);
            case "FirstDayOfCurrentSemester":
            {
                var annee = today.Year;
                var mois = today.Month <= 6 ? 1 : 7;
                if (precedent) { if (mois == 1) { mois = 7; annee--; } else mois = 1; }
                return new DateTime(annee, mois, 1);
            }
            case "LastDayOfCurrentSemester":
            {
                var annee = today.Year;
                var mois = today.Month <= 6 ? 6 : 12;
                if (precedent) { if (mois == 6) { mois = 12; annee--; } else mois = 6; }
                return new DateTime(annee, mois, DateTime.DaysInMonth(annee, mois));
            }
            case "FirstDayOfCurrentYear": return new DateTime(an, 1, 1);
            case "LastDayOfCurrentYear": return new DateTime(an, 12, 31);
            case "FirstDayOfCurrentMonth":
            {
                var d = precedent ? today.AddMonths(-1) : today;
                return new DateTime(d.Year, d.Month, 1);
            }
            case "LastDayOfCurrentMonth":
            {
                var d = precedent ? today.AddMonths(-1) : today;
                return new DateTime(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));
            }
            case "FirstDayOfCurrentWeek":
            {
                // La V2 telle quelle (:209-214) : le lundi qui suit (aujourd'hui si c'est un lundi).
                var d = precedent ? today.AddDays(-7) : today;
                var delta = DayOfWeek.Monday - d.DayOfWeek;
                return d.AddDays(delta < 0 ? delta + 7 : delta);
            }
            case "LastDayOfCurrentWeek":
            {
                var d = precedent ? today.AddDays(-7) : today;
                var delta = DayOfWeek.Sunday - d.DayOfWeek;
                return d.AddDays(delta >= 0 ? delta : delta + 7);
            }
            case "CurrentDay": return precedent ? today.AddDays(-1) : today;
            default: return null;
        }
    }

    // ------------------------------------------------------------ le controle de RIG v2 (RequetesHelper.CheckRequeteSql, :97-157)

    /// <summary>RequetesHelper._FORBIDDEN_KEYWORDS (:84-91), dans l'ordre de la V2.</summary>
    private static readonly string[] MotsInterdits =
    [
        "INSERT", "UPDATE", "DELETE", "MERGE", "WRITETEXT", "UPDATETEXT",
        "DROP", "ALTER", "TRUNCATE", "CREATE",
        "EXEC", "EXECUTE",
        "GRANT", "REVOKE", "DENY", "SETUSER",
        "BACKUP", "RESTORE", "SHUTDOWN", "KILL", "DBCC", "RECONFIGURE",
        "OPENROWSET", "OPENDATASOURCE", "OPENQUERY", "BULK",
        "WAITFOR",
    ];

    /// <summary>RequetesHelper._ALLOWED_FIRST_KEYWORDS (:94-99).</summary>
    private static readonly HashSet<string> PremiersMotsPermis = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "WITH", "DECLARE", "SET", "IF", "ELSE", "BEGIN", "END", "WHILE", "BREAK", "CONTINUE", "PRINT", "OPEN", "FETCH", "CLOSE", "DEALLOCATE",
    };

    /// <summary>RequetesHelper.CheckRequeteSql : vrai si <paramref name="sql"/> n'est qu'une extraction de donnees ; sinon le message de la
    /// V2, au mot pres, dans <paramref name="message"/>.</summary>
    internal static bool ControlerRequeteSql(string sql, out string message)
    {
        message = "";
        if (string.IsNullOrWhiteSpace(sql)) { message = "La requête SQL ne peut pas être vide."; return false; }
        var nettoye = NettoyerPourAnalyse(sql);
        if (!Regex.IsMatch(nettoye, @"\bSELECT\b", RegexOptions.IgnoreCase))
        {
            message = "La requête SQL doit contenir au moins une instruction 'SELECT'.";
            return false;
        }
        foreach (var mot in MotsInterdits)
            if (Regex.IsMatch(nettoye, $@"\b{mot}\b", RegexOptions.IgnoreCase))
            {
                message = $"La requête SQL contient le mot-clé interdit : {mot}.";
                return false;
            }
        foreach (var instruction in nettoye.Split(';'))
        {
            var s = instruction.TrimStart(' ', '\t', '\r', '\n', '(');
            if (string.IsNullOrWhiteSpace(s)) continue;
            var premier = Regex.Match(s, "^[A-Za-z_]+");
            if (!premier.Success || !PremiersMotsPermis.Contains(premier.Value))
            {
                var nomme = premier.Success ? premier.Value.ToUpperInvariant() : s[..Math.Min(s.Length, 20)];
                message = "La requête SQL contient une instruction non autorisée : '" + nomme + "'.\r\n"
                          + "Seules les instructions de lecture sont permises (SELECT, WITH, DECLARE, SET, ...).";
                return false;
            }
        }
        if (Regex.IsMatch(nettoye, @"\b(?:sp|xp)_\w+", RegexOptions.IgnoreCase))
        {
            message = "La requête SQL ne doit pas faire référence à une procédure système (sp_... / xp_...).";
            return false;
        }
        if (Regex.IsMatch(nettoye, @"\bINTO\b(?!\s*\[?#)", RegexOptions.IgnoreCase))
        {
            message = "L'instruction 'INTO' n'est autorisée que vers une table temporaire (#...).";
            return false;
        }
        return true;
    }

    /// <summary>RequetesHelper._CleanSqlForAnalyse (:166-262) : commentaires retires, litteraux et identifiants neutralises (le « # » de tete
    /// d'une table temporaire garde).</summary>
    private static string NettoyerPourAnalyse(string sql)
    {
        var sb = new StringBuilder(sql.Length);
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                while (i < sql.Length && sql[i] != '\n') i++;
                sb.Append(' ');
                continue;
            }
            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                var profondeur = 1;
                i += 2;
                while (i < sql.Length && profondeur > 0)
                {
                    if (sql[i] == '/' && i + 1 < sql.Length && sql[i + 1] == '*') { profondeur++; i += 2; }
                    else if (sql[i] == '*' && i + 1 < sql.Length && sql[i + 1] == '/') { profondeur--; i += 2; }
                    else i++;
                }
                sb.Append(' ');
                continue;
            }
            if (c is '\'' or '[' or '"')
            {
                var fin = c == '[' ? ']' : c;
                i++;
                var temporaire = c != '\'' && i < sql.Length && sql[i] == '#';
                while (i < sql.Length)
                {
                    if (sql[i] == fin)
                    {
                        if (i + 1 < sql.Length && sql[i + 1] == fin) { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                sb.Append(c switch { '\'' => "''", '[' => temporaire ? "[#x]" : "[x]", _ => temporaire ? "\"#x\"" : "\"x\"" });
                continue;
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    private static string Couper(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    /// <summary>Le nom du fichier : le titre du classeur, sans les caracteres qu'un nom de fichier refuse.</summary>
    internal static string Fichier(string titre) =>
        string.Concat(titre.Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '-' : c)) + ".xlsx";

    /// <summary>Les tables et vues du schema v2 de la base du greffe : celles de RIG v2 qu'elle a reprises.</summary>
    internal static async Task<HashSet<string>> TablesV2Async(GesteEnCours geste, CancellationToken ct)
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await geste.LireAsync("SELECT o.name FROM sys.objects AS o WHERE o.schema_id = SCHEMA_ID(N'v2') AND o.type IN ('U', 'V')", ct);
        while (await r.ReadAsync(ct)) tables.Add(r.GetString(0));
        return tables;
    }

    /// <summary>
    /// Un texte SQL de RIG v2 sur la base de RIG v3, ou ses tables sont dans le schema v2 (REC-001_transfert.sql:6) : un nom de
    /// <paramref name="tables"/> -- ni apres un point, ni suivi d'un point ou d'une parenthese, ni apres AS (un alias) -- prend « v2. » ;
    /// « dbo.&lt;table de v2&gt; » devient « v2.&lt;table&gt; » (« dbo.APPEL_AFFAIRE.APPAF_ID_ADNC » aussi). Un nom suivi d'un point
    /// (« JUGE.JUG_NOM ») reste tel quel : il designe la table de la clause FROM, qui s'y nomme toujours ainsi. Litteraux, [noms], "noms" et
    /// commentaires ne changent pas ; un nom qui n'est pas une table de v2 non plus (une fonction dbo.* de la V2 reste introuvable : refus).
    /// </summary>
    internal static string SchemaV2(string sql, IReadOnlySet<string> tables)
    {
        var sb = new StringBuilder(sql.Length + 64);
        var motPrecedent = "";
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c is '\'' or '[' or '"')
            {
                var fin = c == '[' ? ']' : c;
                var j = i + 1;
                while (j < sql.Length)
                {
                    if (sql[j] != fin) { j++; continue; }
                    if (j + 1 < sql.Length && sql[j + 1] == fin) { j += 2; continue; }
                    break;
                }
                j = Math.Min(j + 1, sql.Length);
                sb.Append(sql, i, j - i);
                i = j;
                motPrecedent = "";
                continue;
            }
            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                var j = sql.IndexOf('\n', i);
                j = j < 0 ? sql.Length : j;
                sb.Append(sql, i, j - i);
                i = j;
                continue;
            }
            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                var j = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                j = j < 0 ? sql.Length : j + 2;
                sb.Append(sql, i, j - i);
                i = j;
                continue;
            }
            if (char.IsLetter(c) || c is '_' or '@' or '#')
            {
                var j = i + 1;
                while (j < sql.Length && (char.IsLetterOrDigit(sql[j]) || sql[j] is '_' or '@' or '#' or '$')) j++;
                var mot = sql[i..j];
                var apresPoint = DernierVisible(sb) == '.';
                var suivant = j < sql.Length ? sql[j] : '\0';
                var prochain = ProchainVisible(sql, j);
                if (!apresPoint && suivant == '.' && string.Equals(mot, "dbo", StringComparison.OrdinalIgnoreCase)
                    && tables.Contains(MotA(sql, j + 1)))
                    sb.Append("v2");
                else if (!apresPoint && c is not ('@' or '#') && prochain != '.' && suivant != '(' && tables.Contains(mot)
                         && !string.Equals(motPrecedent, "AS", StringComparison.OrdinalIgnoreCase))
                    sb.Append("v2.").Append(mot);
                else
                    sb.Append(mot);
                motPrecedent = mot;
                i = j;
                continue;
            }
            sb.Append(c);
            if (!char.IsWhiteSpace(c)) motPrecedent = "";
            i++;
        }
        return sb.ToString();
    }

    private static char DernierVisible(StringBuilder sb)
    {
        for (var k = sb.Length - 1; k >= 0; k--) if (!char.IsWhiteSpace(sb[k])) return sb[k];
        return '\0';
    }

    private static char ProchainVisible(string s, int depuis)
    {
        for (var k = depuis; k < s.Length; k++) if (!char.IsWhiteSpace(s[k])) return s[k];
        return '\0';
    }

    private static string MotA(string s, int depuis)
    {
        var j = depuis;
        while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_')) j++;
        return s[depuis..j];
    }
}
