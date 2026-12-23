using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.References;

/// <summary>
/// LA LECTURE DES LISTES DE REFERENCE, commune a tous les domaines (TRA-022, TRA-023, SED-019 ; lot 4 du plan-78e3a1ea). Les routes de
/// <see cref="ModuleReferences"/> l'appellent ; un ecrivain d'un domaine aussi, DANS sa transaction (<paramref name="tx"/> des methodes),
/// pour controler l'adresse ou l'identite qu'il enregistre (<see cref="ControlerAsync"/>) ou imprimer une valeur (<see cref="PourEditionAsync"/>),
/// au lieu de relire chacun la civilite, le pays ou la commune a sa facon.
/// SOURCES V2 : la saisie d'adresse commune, RCS\DLL\RigAdresse\frmSaisieAdresseRig.cs (sa liste postale : la procedure RigChargerCodePostal,
/// RigDatabase\dbo\Stored Procedures, sur le fichier des communes de La Poste) ; la saisie d'identite, RIG\DLL\Processus\PROC_BE\OPE_IDENTITE.cs
/// (DoVerifier, :69-95) ; les listes des tables de reference, PROC_GTABREF\Model\FactoryHelper.cs (TEXTE_REQUETE_VALEUR, :4-9).
/// LA BASE V3 (lot 40, 22/12/2026) : les listes communes et les communes au modele cible (ref.Civilite... ref.Commune, REF-002_modele-cible.sql,
/// remplies par l'import) ; les etats de PC et les types de depot AJMJ, sans table neuve, dans le schema v2 (<see cref="CatalogueReferences"/>).
/// </summary>
public static class ReferencesCommunes
{
    /// <summary>Les colonnes de la table <paramref name="source"/>, nommee avec son schema (vide : la table n'est pas dans la base du greffe).</summary>
    internal static async Task<HashSet<string>> ColonnesAsync(SqlConnection cn, SqlTransaction? tx, string source, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", cn, tx);
        cmd.Parameters.AddWithValue("@t", source);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return colonnes;
    }

    /// <summary>
    /// La liste est-elle reprise dans la base du greffe ? Une liste de codes de ref (sa table, creee par REF-002, est dans toute base V3) : si
    /// l'import y a mis ses valeurs. Une table du schema v2 (recopiee telle quelle) : si elle est dans la base.
    /// </summary>
    internal static async Task<bool> RepriseAsync(SqlConnection cn, SqlTransaction? tx, ListeRef l, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(l.EstRef ? $"SELECT CASE WHEN EXISTS (SELECT 1 FROM {l.Source}) THEN 1 ELSE 0 END"
                                                      : "SELECT CASE WHEN OBJECT_ID(@t, N'U') IS NULL THEN 0 ELSE 1 END", cn, tx);
        cmd.Parameters.AddWithValue("@t", l.Source);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>Un texte sans casse ni accents, pour comparer une saisie a une liste.</summary>
    internal static string Plat(string? texte)
    {
        var decompose = (texte ?? "").Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decompose.Length);
        foreach (var c in decompose)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private static string? Texte(SqlDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } t ? t : null;

    // ================================================================== TRA-022 / SED-019 : une liste

    /// <summary>
    /// Les valeurs de <paramref name="l"/>. En saisie (<paramref name="avecNonSaisissables"/> faux) : les seules utilisables en saisie,
    /// par libelle (RigChargerPays, RigChargerTypeVoie : « WHERE ..._UTILISABLE_SAISIE = 1 ORDER BY libelle »). Pour tenir la liste : toutes,
    /// par code, l'affichage precede de « (! Non saisissable) » hors saisie (TEXTE_REQUETE_VALEUR). <paramref name="texte"/> garde celles
    /// dont le code ou le libelle le porte (la colonne RECHERCHE de RIG v2 : code + ' ' + libelle). Chaque valeur porte ses formes
    /// d'edition et, un etat de PC, son regime pour les statistiques (SED-019).
    /// </summary>
    public static async Task<ListeReference> ListeAsync(SqlConnection cn, SqlTransaction? tx, string liste, string? texte, bool avecNonSaisissables,
                                                        CancellationToken ct, string? code = null)
    {
        if (CatalogueReferences.Trouver(liste) is not { } l) return new ListeReference(liste, "", [], CatalogueReferences.Inconnue(liste));
        // Une table du schema v2 a les colonnes de la base de son greffe ; une liste de ref, toutes celles que le catalogue nomme (REF-002).
        var colonnes = l.EstRef ? null : await ColonnesAsync(cn, tx, l.Source, ct);
        if (colonnes is { Count: 0 }) return new ListeReference(l.Nom, l.Libelle, [], CatalogueReferences.NonReprise(l));
        string Ou(string? c) => c is not null && (colonnes is null || colonnes.Contains(c)) ? c : "NULL";
        var statistiques = l.Nom == ListesReference.EtatsPc ? Ou("R_PCETAT_REGIME_PC_STATS") : "NULL";
        var filtre = new List<string>();
        if (!avecNonSaisissables) filtre.Add($"{l.Saisie} = 1");
        if (code is not null) filtre.Add($"{l.Valeur} = @code");
        var sql = $"""
            SELECT {l.Valeur}, ISNULL({l.LibelleEcran}, ''), CONVERT(bit, ISNULL({l.Saisie}, 0)), {Ou(l.Abrege)}, {Ou(l.Simplifie)}, {Ou(l.Developpe)},
                   {Ou(l.Majuscule)}, {statistiques}
            FROM {l.Source} {(filtre.Count > 0 ? "WHERE " + string.Join(" AND ", filtre) : "")}
            ORDER BY {(avecNonSaisissables ? l.Valeur : l.LibelleEcran)}
            """;
        var valeurs = new List<ValeurReference>();
        await using (var cmd = new SqlCommand(sql, cn, tx))
        {
            if (code is not null) cmd.Parameters.AddWithValue("@code", code);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var (valeur, libelle, saisie) = (r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetBoolean(2));
                var edition = new FormesEdition(Texte(r, 3), Texte(r, 4), Texte(r, 5), Texte(r, 6));
                valeurs.Add(new ValeurReference(valeur, libelle, saisie, (saisie ? "" : RoutesReferences.NonSaisissable) + libelle)
                {
                    Edition = edition is { Abrege: null, Simplifie: null, Developpe: null, Majuscule: null } ? null : edition,
                    RegimeStatistiques = Texte(r, 7),
                });
            }
        }
        // Rien de lu dans une liste de ref : vide, l'import ne l'a pas reprise ; sinon, aucune valeur ne repond (saisie seule, code absent).
        if (valeurs.Count == 0 && l.EstRef && !await RepriseAsync(cn, tx, l, ct))
            return new ListeReference(l.Nom, l.Libelle, [], CatalogueReferences.NonReprise(l));
        if (!string.IsNullOrWhiteSpace(texte))
        {
            var cherche = Plat(texte);
            valeurs = [.. valeurs.Where(v => Plat($"{v.Code} {v.Libelle}").Contains(cherche, StringComparison.Ordinal))];
        }
        return new ListeReference(l.Nom, l.Libelle, [.. valeurs], null);
    }

    /// <summary>
    /// SED-019 : une valeur telle que les editions et les statistiques la lisent -- ses formes d'edition (abrege, simplifie, developpe,
    /// majuscule : les colonnes *_EDIT des tables de RIG v2) et, un etat de procedure collective, son regime pour les statistiques. Null si
    /// la liste ou le code n'existe pas. Une edition l'appelle dans sa transaction, au lieu de relire la table de RIG v2 elle-meme.
    /// </summary>
    public static async Task<ValeurReference?> PourEditionAsync(SqlConnection cn, SqlTransaction? tx, string liste, string code, CancellationToken ct)
        => (await ListeAsync(cn, tx, liste, null, avecNonSaisissables: true, ct, code: code.Trim())).Valeurs.FirstOrDefault();

    /// <summary>SED-019 : chaque liste du catalogue, sa table, si elle est reprise dans la base du greffe, et ses valeurs.</summary>
    public static async Task<CatalogueReferentiels> CatalogueAsync(SqlConnection cn, CancellationToken ct)
    {
        var listes = new List<ReferentielRepris>();
        foreach (var l in CatalogueReferences.Listes)
        {
            var (repris, valeurs, saisissables) = (await RepriseAsync(cn, null, l, ct), 0, 0);
            if (repris)
            {
                await using var cmd = new SqlCommand($"SELECT COUNT(*), ISNULL(SUM(CASE WHEN {l.Saisie} = 1 THEN 1 ELSE 0 END), 0) FROM {l.Source}", cn);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                await r.ReadAsync(ct);
                (valeurs, saisissables) = (r.GetInt32(0), r.GetInt32(1));
            }
            listes.Add(new ReferentielRepris(l.Nom, l.Libelle, l.Table, repris, valeurs, saisissables, l.TexteTenue));
        }
        return new CatalogueReferentiels([.. listes]);
    }

    // ================================================================== TRA-023 : la liste postale

    /// <summary>
    /// La liste postale de RigChargerCodePostal : les communes dont le code postal COMMENCE par celui saisi (deux caracteres au moins :
    /// frmSaisieAdresseRig.cs:143), en France seulement (:131, :143), sans les communes perimees (« HXCOM_ACTUAL &lt;&gt; 2 et 3 » : ici
    /// ref.Commune.EstPerime, R_COMMUNE_CODE_PERIME de RIG v2), sans doublon, par nom (en majuscules), affichees « NOM (CODE POSTAL) » ; au
    /// ressort du greffe seul sur demande (@codeGreffeRessort : ref.Commune.CodeGreffe).
    /// </summary>
    public static async Task<CommunesTrouvees> CommunesAsync(SqlConnection cn, SqlTransaction? tx, CommunesDemandees q, string codeGreffe, CancellationToken ct)
    {
        var pays = string.IsNullOrWhiteSpace(q.Pays) ? RoutesReferences.France : q.Pays.Trim().ToUpperInvariant();
        if (pays != RoutesReferences.France) return new CommunesTrouvees([], "La liste postale ne couvre que la France : saisissez la commune.");
        var cp = (q.CodePostal ?? "").Trim();
        if (cp.Length < 2) return new CommunesTrouvees([], "Saisissez au moins les deux premiers chiffres du code postal.");
        var sql = $"""
            SELECT DISTINCT ISNULL(NULLIF(RTRIM(NomMajuscule), N''), UPPER(RTRIM(Nom))), RTRIM(CodePostal), ISNULL(RTRIM(CodeInsee), N''),
                   ISNULL(RTRIM(Departement), N'')
            FROM ref.Commune
            WHERE CodePostal LIKE @cp + N'%' AND EstPerime = 0 {(q.RessortSeulement ? "AND CodeGreffe = @g" : "")}
            ORDER BY 1, 2
            """;
        var communes = new List<CommuneReference>();
        await using (var cmd = new SqlCommand(sql, cn, tx))
        {
            cmd.Parameters.AddWithValue("@cp", cp);
            cmd.Parameters.AddWithValue("@g", codeGreffe);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var (n, c) = (r.GetString(0), r.GetString(1));
                communes.Add(new CommuneReference(n, c, r.GetString(2), r.GetString(3), $"{n} ({c})"));
            }
        }
        if (communes.Count == 0 && !await CommunesRepriseAsync(cn, tx, ct))
            return new CommunesTrouvees([], "La liste des communes (COMMUNE) n'est pas reprise dans la base de ce greffe.");
        return new CommunesTrouvees([.. communes], communes.Count == 0
            ? $"Aucune commune {(q.RessortSeulement ? "du ressort du greffe " : "")}pour le code postal {cp}." : null);
    }

    /// <summary>La liste des communes est reprise quand l'import a rempli ref.Commune (REF-002 la cree dans toute base V3).</summary>
    private static async Task<bool> CommunesRepriseAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT CASE WHEN EXISTS (SELECT 1 FROM ref.Commune) THEN 1 ELSE 0 END", cn, tx);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    // ================================================================== TRA-023 : le controle d'une adresse et d'une identite

    /// <summary>Le message d'un champ obligatoire, celui des ecrans generes (web/src/ecrans/formes/commun.tsx, obligatoire).</summary>
    public static string Obligatoire(string libelle) => $"« {libelle} » est obligatoire.";

    // OPE_IDENTITE.DoVerifier (PROC_BE, :69-95), au mot pres.
    public const string DepartementObligatoire = "La saisie du département est obligatoire quand le pays de naissance est France";
    public const string DepartementInterdit = "Le département ne doit pas être renseigné quand le pays de naissance n'est pas France";
    public static string DepartementIncompatible(string departement, string commune) => $"Le département {departement} n'est pas compatible avec la commune {commune}";

    public const string CodePostalFrance = "Le code postal d'une adresse en France compte cinq chiffres.";
    public const string NumeroSansVoie = "Un numéro de voie sans voie : saisissez la voie.";

    public static string HorsListePostale(string commune, string cp)
        => $"« {commune} » n'est pas une commune du code postal {cp} : choisissez-la dans la liste postale.";

    public static string HorsRessort(string commune, string cp) => $"La commune {commune} ({cp}) n'est pas du ressort du greffe.";

    internal static string HorsListe(ListeRef l, string valeur) => $"« {valeur} » n'est pas dans la liste « {l.Libelle} » utilisable en saisie.";

    /// <summary>
    /// Controle <paramref name="q"/> comme la saisie d'adresse et la saisie d'identite de RIG v2, et rend l'adresse mise en forme et ses
    /// lignes. ADRESSE (frmSaisieAdresseRig) : un pays vide est la France (:665-669) ; en France, code postal et commune sont exiges (le
    /// bouton Valider de RIG v2 reste grise sans eux, :219) et la commune se CHOISIT dans la liste postale du code postal (_bloqué en
    /// saisie controlee, :535-536) -- au ressort du greffe seul si demande ; a l'etranger la commune est libre ; un numero de voie (ou son
    /// complement) sans voie est refuse (:221-223) ; le type de voie et le pays sont pris dans leurs listes ; la commune est mise en
    /// majuscules (:463-473). IDENTITE (OPE_IDENTITE de PROC_BE) : nom exige, civilite et nationalite dans leurs listes, pays de naissance
    /// la France par defaut (:62-63), departement exige et compatible avec la commune de naissance en France, interdit ailleurs (:69-95).
    /// </summary>
    public static async Task<AdresseControlee> ControlerAsync(SqlConnection cn, SqlTransaction? tx, SaisieAdresseIdentite q, string codeGreffe,
                                                             CancellationToken ct)
    {
        var erreurs = new List<ErreurSaisieReference>();
        void Erreur(string champ, string message) => erreurs.Add(new ErreurSaisieReference(champ, message));
        // Une valeur saisie (code ou libelle) retrouvee dans la liste utilisable en saisie ; null si absente.
        async Task<ValeurReference?> Dans(string liste, string saisie)
        {
            var valeurs = (await ListeAsync(cn, tx, liste, null, avecNonSaisissables: false, ct)).Valeurs;
            var plat = Plat(saisie);
            return valeurs.FirstOrDefault(v => Plat(v.Code) == plat) ?? valeurs.FirstOrDefault(v => Plat(v.Libelle) == plat);
        }
        ListeRef L(string nom) => CatalogueReferences.Trouver(nom)!;

        AdresseSaisie? adresse = null;
        string? insee = null;
        var lignes = new List<string>();
        if (q.Adresse is { } a)
        {
            var paysSaisi = (a.Pays ?? "").Trim();
            var pays = paysSaisi.Length == 0 ? null : await Dans(ListesReference.Pays, paysSaisi);
            var codePays = paysSaisi.Length == 0 ? RoutesReferences.France : pays?.Code ?? paysSaisi;
            if (paysSaisi.Length > 0 && pays is null) Erreur("Pays", HorsListe(L(ListesReference.Pays), paysSaisi));
            var france = codePays == RoutesReferences.France;
            var cp = (a.CodePostal ?? "").Trim();
            var commune = (a.Commune ?? "").Trim().ToUpperInvariant();
            if (france)
            {
                if (cp.Length == 0) Erreur("CodePostal", Obligatoire("Code postal"));
                else if (cp.Length != 5 || !cp.All(char.IsAsciiDigit)) Erreur("CodePostal", CodePostalFrance);
            }
            if (commune.Length == 0) Erreur("Commune", Obligatoire("Commune"));
            else if (france && cp.Length == 5 && cp.All(char.IsAsciiDigit))
            {
                var trouvees = await CommunesAsync(cn, tx, new CommunesDemandees(cp), codeGreffe, ct);
                var choisie = trouvees.Communes.FirstOrDefault(c => c.CodePostal == cp && Plat(c.Nom) == Plat(commune));
                if (choisie is null) Erreur("Commune", HorsListePostale(commune, cp));
                else if (q.RessortSeulement
                         && !(await CommunesAsync(cn, tx, new CommunesDemandees(cp, RessortSeulement: true), codeGreffe, ct)).Communes
                             .Any(c => c.CodePostal == cp && c.Nom == choisie.Nom))
                    Erreur("Commune", HorsRessort(choisie.Nom, cp));
                else (commune, insee) = (choisie.Nom, choisie.Insee);
            }
            var voie = (a.Voie ?? "").Trim();
            if (voie.Length == 0 && ((a.Numero ?? "").Trim().Length > 0 || (a.ComplementNumero ?? "").Trim().Length > 0)) Erreur("Voie", NumeroSansVoie);
            var typeSaisi = (a.TypeVoie ?? "").Trim();
            var type = typeSaisi.Length == 0 ? null : await Dans(ListesReference.TypesVoie, typeSaisi);
            if (typeSaisi.Length > 0 && type is null) Erreur("TypeVoie", HorsListe(L(ListesReference.TypesVoie), typeSaisi));

            string? Net(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            adresse = new AdresseSaisie(codePays, Net(a.Numero), Net(a.ComplementNumero), type?.Code ?? Net(a.TypeVoie), Net(voie), Net(a.Complement),
                                        Net(a.BoitePostale), Net(cp), Net(commune), Net(a.Cedex));
            // Les lignes de l'adresse (frmSaisieAdresseRig.Adresse, :166-225), sans la ligne de type special (toque, boite, case).
            static string Ligne(params string?[] parties) => string.Join(' ', parties.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
            if (Ligne(adresse.Numero, adresse.ComplementNumero, type?.Libelle ?? adresse.TypeVoie, adresse.Voie) is { Length: > 0 } l1) lignes.Add(l1);
            if (adresse.BoitePostale is { } bp) lignes.Add(Ligne("BP", bp, adresse.Complement));
            else if (adresse.Complement is { } suite) lignes.Add(suite);
            if (Ligne(adresse.CodePostal, adresse.Commune, adresse.Cedex is { } cedex ? $"CEDEX {cedex}" : null) is { Length: > 0 } l3) lignes.Add(l3);
            if (!france) lignes.Add(pays?.Libelle ?? codePays);
        }

        if (q.Identite is { } i)
        {
            if (string.IsNullOrWhiteSpace(i.Nom)) Erreur("Nom", Obligatoire("Nom"));
            if (!string.IsNullOrWhiteSpace(i.Civilite) && await Dans(ListesReference.Civilites, i.Civilite) is null)
                Erreur("Civilite", HorsListe(L(ListesReference.Civilites), i.Civilite.Trim()));
            if (!string.IsNullOrWhiteSpace(i.Nationalite) && await Dans(ListesReference.Nationalites, i.Nationalite) is null)
                Erreur("Nationalite", HorsListe(L(ListesReference.Nationalites), i.Nationalite.Trim()));
            if (!string.IsNullOrWhiteSpace(i.DateNaissance)
                && !DateOnly.TryParseExact(i.DateNaissance.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                Erreur("DateNaissance", "« Date de naissance » : date invalide.");
            var paysSaisi = (i.PaysNaissance ?? "").Trim();
            var pays = paysSaisi.Length == 0 ? null : await Dans(ListesReference.Pays, paysSaisi);
            if (paysSaisi.Length > 0 && pays is null) Erreur("PaysNaissance", HorsListe(L(ListesReference.Pays), paysSaisi));
            var departement = (i.DepartementNaissance ?? "").Trim();
            var commune = (i.CommuneNaissance ?? "").Trim();
            if (paysSaisi.Length == 0 || pays?.Code == RoutesReferences.France)
            {
                if (departement.Length == 0) Erreur("DepartementNaissance", DepartementObligatoire);
                else if (await Dans(ListesReference.Departements, departement) is null)
                    Erreur("DepartementNaissance", HorsListe(L(ListesReference.Departements), departement));
                if (commune.Length == 0) Erreur("CommuneNaissance", Obligatoire("Commune de naissance"));
                else
                {
                    var lus = await DepartementsDeAsync(cn, tx, commune, ct);
                    if (lus.Count == 0) Erreur("CommuneNaissance", $"La commune de naissance « {commune} » est introuvable dans la liste des communes.");
                    else if (departement.Length > 0 && !lus.Contains(departement, StringComparer.OrdinalIgnoreCase))
                        Erreur("DepartementNaissance", DepartementIncompatible(departement, commune.ToUpperInvariant()));
                }
            }
            else
            {
                if (departement.Length > 0) Erreur("DepartementNaissance", DepartementInterdit);
                if (commune.Length == 0) Erreur("CommuneNaissance", Obligatoire("Lieu de naissance"));
            }
        }
        return new AdresseControlee(erreurs.Count == 0, [.. erreurs], adresse, [.. lignes], insee);
    }

    /// <summary>Les departements des communes nommees <paramref name="commune"/> (homonymes compris : le departement saisi les departage,
    /// comme ULT_COMBO_COMMUNE_NAISSANCE._GetIdValeurFind, :67-73).</summary>
    private static async Task<List<string>> DepartementsDeAsync(SqlConnection cn, SqlTransaction? tx, string commune, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT DISTINCT RTRIM(Departement) FROM ref.Commune WHERE UPPER(RTRIM(Nom)) = UPPER(@n) OR UPPER(RTRIM(NomMajuscule)) = UPPER(@n)
            """, cn, tx);
        cmd.Parameters.AddWithValue("@n", commune.Trim());
        var departements = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) if (!r.IsDBNull(0)) departements.Add(r.GetString(0));
        return departements;
    }
}
