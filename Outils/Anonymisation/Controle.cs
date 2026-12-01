using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using RigV3.Base;

namespace RigV3.Outils.Anonymisation;

/// <summary>Le resultat d'un controle de copie. Aucune valeur des bases : des noms et des nombres.</summary>
public sealed class ResultatControle
{
    /// <summary>Colonnes personnelles controlees (designees par le catalogue dans le schema de la source).</summary>
    public int ColonnesControlees { get; set; }
    /// <summary>Valeurs reelles tirees de la source (empreintes) : valeurs entieres et mots, XML compris.</summary>
    public int EchantillonValeurs { get; set; }
    public int EchantillonMots { get; set; }
    /// <summary>Ou une valeur reelle est restee a sa place dans la copie (CA06) : « table.colonne (n) ».</summary>
    public List<string> Fuites { get; } = [];
    /// <summary>Tables a colonnes personnelles sans cle primaire d'une colonne : non tirees (au rapport).</summary>
    public List<string> TablesSansCle { get; } = [];
    /// <summary>Tables dont le nombre de lignes differe (CA03).</summary>
    public List<string> VolumesDifferents { get; } = [];
    public int TablesComparees { get; set; }
    /// <summary>Lignes tirees au hasard dont une colonne GARDEE a change (CA03).</summary>
    public List<string> NumerosChanges { get; } = [];
    public int LignesComparees { get; set; }
    /// <summary>Colonnes a vider qui ne le sont pas (CA04).</summary>
    public List<string> NonVidees { get; } = [];
    public bool Marquee { get; set; }
    public bool ChainesInvalidees { get; set; }
    /// <summary>Ce qui est sorti de la source : des nombres, des cles primaires, des noms d'attributs, des
    /// empreintes de 32 octets et des signatures de documents (format et taille) -- jamais une valeur.</summary>
    public HashSet<string> GenresLusSource { get; } = [];
    /// <summary>Les colonnes GARDEES dont le nom a un segment personnel, tirees dans la source (CA06) : une regle fausse s'y voit.</summary>
    public List<MesureGardee> Gardees { get; } = [];
    /// <summary>Le lexique de prenoms de la base (empreintes) et le nombre de colonnes de prenoms qui l'ont donne.</summary>
    public int LexiquePrenoms { get; set; }
    public int ColonnesLexique { get; set; }
    /// <summary>Des colonnes gardees a segment personnel ont des valeurs, mais la base n'a donne aucun prenom pour les juger.</summary>
    public bool GardeesNonJugees => LexiquePrenoms == 0 && Gardees.Any(g => g.Valeurs > 0);

    /// <summary>Colonnes « document » (binaires remplaces) controlees, et documents tires dans la source (empreintes).</summary>
    public int ColonnesDocuments { get; set; }
    public int DocumentsTires { get; set; }
    /// <summary>Un document de la source retrouve dans la copie par son empreinte, a sa place ou ailleurs dans la colonne :
    /// « table.colonne (n sur m) ». Une colonne « document » restee identique y est.</summary>
    public List<string> DocumentsRetrouves { get; } = [];
    /// <summary>A sa place, le document de la copie n'a pas le format ou la taille de celui de la source (CA01, CA03).</summary>
    public List<string> DocumentsAutreForme { get; } = [];
    /// <summary>Documents tires que la copie n'a pas (copie reduite) : ni retrouves ni compares a leur place.</summary>
    public int DocumentsAbsents { get; set; }
    /// <summary>Documents de la source identiques, octet pour octet, au document fictif de leur signature (un document
    /// degenere : vide de sens) -- retrouves, mais pas une fuite.</summary>
    public int DocumentsCoincidences { get; set; }
    /// <summary>Les binaires que les regles GARDENT, tires dans la source : un document parmi eux = la regle est fausse.</summary>
    public List<MesureBinaireGarde> BinairesGardes { get; } = [];

    /// <summary>Les colonnes GARDEES d'une table de personnes, mesurees contre chaque nom TRAITE de la meme ligne : une colonne qui
    /// le recopie (JUGE.JUG_ABREGE = JUG_NOM) le laisse en clair (<see cref="ControleCopie.MesurerNomsGardesAsync"/>).</summary>
    public List<MesureRecopie> Recopies { get; } = [];
    /// <summary>Les colonnes de texte GARDEES des tables de reference, mesurees dans la source : une valeur qui cite une personne
    /// apres un titre (« cloture Me DUPONT ») la laisse en clair (<see cref="ControleCopie.MesurerNomsGardesAsync"/>).</summary>
    public List<MesureLibelle> LibellesGardes { get; } = [];
    /// <summary>Libelles traites (<see cref="Traitement.Libelle"/>) tires dans la source parce qu'ils citent un nom, compares a leur
    /// place : un libelle reste identique y laisse le nom (compte dans <see cref="Fuites"/>).</summary>
    public int LibellesTires { get; set; }

    /// <summary>Aucune valeur personnelle en clair : ni a sa place, ni recopiee dans une colonne gardee, ni citee par un libelle
    /// garde ; colonnes a vider vides ; marque presente ; aucune colonne gardee a prenoms. Ce que juge aussi une copie REDUITE
    /// (Repetition.JugerControle), ou volumes et lignes gardees different par construction.</summary>
    public bool SansNomEnClair => Fuites.Count == 0 && NonVidees.Count == 0 && Marquee && !Gardees.Any(g => g.Prenoms) && !GardeesNonJugees
                                  && !Recopies.Any(x => x.Fuite) && !LibellesGardes.Any(x => x.Fuite);

    public bool Vert => SansNomEnClair && VolumesDifferents.Count == 0 && NumerosChanges.Count == 0
                        && DocumentsRetrouves.Count == 0 && DocumentsAutreForme.Count == 0 && !BinairesGardes.Any(b => b.Documents > 0);
}

/// <summary>
/// Une colonne GARDEE <paramref name="Colonne"/> d'une table de personnes, mesuree dans la source contre la colonne de nom TRAITEE
/// <paramref name="Recopiee"/> de la meme ligne : sur <paramref name="Lignes"/> lignes lues ou elle porte des lettres,
/// <paramref name="Recopies"/> la recopient (meme valeur, ou son debut quand elle a 4 caracteres et plus : un abrege tronque), avec
/// <paramref name="Distinctes"/> valeurs differentes. <paramref name="Toutes"/> : la table entiere (sinon des pages au hasard).
/// <paramref name="Raison"/> : pourquoi elle est gardee.
/// </summary>
public sealed record MesureRecopie(string Colonne, string Recopiee, string Raison, int Lignes, int Recopies, int Distinctes, bool Toutes)
{
    public double Part => Lignes == 0 ? 0 : (double)Recopies / Lignes;
    /// <summary>Elle recopie des noms DIFFERENTS assez souvent pour que ce soit sa nature, pas une coincidence ni un code repete : la
    /// regle qui la garde est fausse.</summary>
    public bool Fuite => Distinctes >= ControleCopie.RecopiesMin && Part >= ControleCopie.PartRecopiesMax;
}

/// <summary>Une colonne de texte GARDEE d'une table de reference : <paramref name="Valeurs"/> valeurs remplies lues, dont
/// <paramref name="AvecNom"/> citent une personne apres un titre (« Me », « SCP »… suivis d'une majuscule).</summary>
public sealed record MesureLibelle(string Colonne, string Raison, int Valeurs, int AvecNom, bool Toutes)
{
    public bool Fuite => AvecNom > 0;
}

/// <summary>Le resultat de <see cref="ControleCopie.MesurerNomsGardesAsync"/> et <see cref="ControleCopie.MesurerNomsGardesAsync"/> :
/// des noms et des nombres.</summary>
public sealed class MesureNomsGardes
{
    public List<MesureRecopie> Recopies { get; } = [];
    public List<MesureLibelle> Libelles { get; } = [];
    public HashSet<string> GenresLus { get; } = [];
}

/// <summary>
/// Un binaire GARDE, tire dans la source : <paramref name="Valeurs"/> valeurs, dont <paramref name="Documents"/> ressemblent a
/// un document (signature d'un format de document, ou plus de <see cref="ControleCopie.BinaireTechniqueMax"/> octets) ;
/// <paramref name="Formats"/> : les formats vus. <paramref name="Toutes"/> : relu sur toute la table (pages trop maigres).
/// </summary>
public sealed record MesureBinaireGarde(string Colonne, string Raison, int Valeurs, int Documents, string Formats, bool Toutes);

/// <summary>
/// Une colonne gardee a segment personnel, mesuree dans la source : <paramref name="Valeurs"/> valeurs distinctes tirees,
/// dont <paramref name="AvecPrenom"/> portent un prenom frequent de la base. <paramref name="Raison"/> : pourquoi elle est gardee.
/// <paramref name="Toutes"/> : ce sont TOUTES les valeurs distinctes de la colonne (mesure exacte, sans hasard).
/// </summary>
public sealed record MesureGardee(string Colonne, string Raison, int Valeurs, int AvecPrenom, bool Toutes)
{
    public double Part => Valeurs == 0 ? 0 : (double)AvecPrenom / Valeurs;
    /// <summary>Gardee en clair alors qu'elle porte des prenoms : la regle qui la garde est fausse.</summary>
    public bool Prenoms => AvecPrenom > 0 && Part >= ControleCopie.PartPrenomsMax;
}

/// <summary>Le resultat de <see cref="ControleCopie.MesurerGardeesAsync"/> : des noms et des nombres.</summary>
public sealed class MesureGardees
{
    public List<MesureGardee> Colonnes { get; } = [];
    public int MotsLexique { get; set; }
    public int ColonnesLexique { get; set; }
    public HashSet<string> GenresLus { get; } = [];
}

/// <summary>
/// LE CONTROLE AUTOMATIQUE D'UNE COPIE (SOC-021 T04, CA06).
///
/// Il tire au hasard des lignes de la SOURCE qui portent des donnees personnelles, et cherche leurs valeurs
/// reelles A LEUR PLACE dans la copie (meme cle primaire, meme colonne ; dans un XML, meme attribut) :
/// valeur entiere, puis chaque mot de 5 caracteres et plus. Une valeur restee en clair y est forcement ;
/// une coincidence ne peut pas y tomber (aucun mot n'est sa propre image). Chercher « partout » ne vaut
/// rien : mesure du 2026-11-21 sur RIG_DEV, une fausse date de naissance tombe sur la vraie d'un autre, et un
/// mot de banque ou de commune GARDE exprès partage un mot avec un nom de client -- 6 faux positifs.
///
/// La comparaison se fait sur EMPREINTES SALEES calculees PAR CHAQUE SERVEUR avec la meme expression :
/// la source rend HASHBYTES('SHA2_256', sel + valeur), jamais la valeur ; le sel est tire au hasard puis
/// oublie. Les colonnes personnelles sont celles que le CATALOGUE designe dans le schema de la source, pas
/// la liste que la copie tient d'elle-meme : une colonne oubliee par la copie est controlee quand meme.
///
/// UNE REGLE FAUSSE SE VOIT AUSSI (refus du chef, 2026-11-21). Les colonnes ci-dessus sont celles que les regles
/// traitent : si une regle garde a tort une colonne de prenoms (« ETAT » pris pour technique dans
/// CSRJD_PRENOMS_ETAT_CIVIL : 173 812 prenoms de RIG_DEV en clair), le controle, qui suit les memes regles, ne la tire
/// pas. Il tire donc AUSSI chaque colonne GARDEE dont le nom a un segment personnel (segment technique, decision du
/// catalogue ou remplacement) et mesure la part de ses valeurs qui portent un prenom frequent de la base : au-dela de
/// <see cref="PartPrenomsMax"/>, la regle est fausse et le controle est rouge (voir <see cref="MesurerGardeesAsync"/>).
///
/// LES DOCUMENTS (regle des binaires, lot 18). Un echantillon de documents de chaque colonne « document » de la source n'est
/// retrouve dans la copie par AUCUNE empreinte -- ni a sa place, ni ailleurs dans la colonne -- et, a sa place, le document de
/// la copie a le meme format et la meme taille. L'empreinte se calcule sur chaque serveur (HASHBYTES, meme sel) : de la source
/// ne sortent qu'elle, la cle et la signature (format et taille). Et comme pour les textes, une regle fausse se voit : chaque
/// binaire que les regles GARDENT est tire, et un seul document parmi ses valeurs le rend rouge.
///
/// Il verifie aussi : memes volumes par table, colonnes gardees identiques sur des lignes tirees au hasard,
/// colonnes « a vider » vides, marque presente.
/// </summary>
public static class ControleCopie
{
    /// <summary>Une colonne de grande table dont les pages au hasard rendent moins de documents est relue sur toute la table
    /// (une colonne peu remplie : KBIS_XML.KBIS_PDF de RIG_DEV a 298 documents sur 1 335 544 lignes).</summary>
    public const int DocumentsMin = 20;
    /// <summary>Au-dela, une valeur d'un binaire GARDE est un document : une empreinte, une cle ou une signature de chaine
    /// tient en quelques centaines d'octets (RSA 4096 : 512) ; un certificat, plus long, porte un nom.</summary>
    public const int BinaireTechniqueMax = 1024;

    /// <summary>
    /// Part des valeurs a prenom au-dela de laquelle une colonne gardee porte des prenoms. Mesure du 2026-11-21 apres la
    /// relecture des colonnes maigres (8 passages sur RIG_DEV entier, 5 sur l'extrait du banc), lexique de deux tables :
    /// sur RIG_DEV entier (2 487 a 2 501 prenoms), les 69 colonnes que les regles gardent montent a 15 % au plus
    /// (LGEDT_TEXTE_PARAMETRE) et les prenoms d'etat civil gardes par l'ancienne regle sont a 80-96 % ; sur l'extrait du
    /// banc (321 prenoms), ces memes colonnes a 52-100 %. Le seuil passe entre les deux (20 points au-dessus, 17 au-dessous).
    /// Chaque colonne est jugee sur 200 valeurs tirees parmi ses distinctes (6 points au plus d'un passage a l'autre,
    /// mesure) ou sur TOUTES ses valeurs distinctes si elle en a moins (mesure exacte) : voir <see cref="MesurerGardeesAsync"/>.
    /// Une colonne gardee au-dela se TRAITE (--regles TABLE.COLONNE=Mots) : on prefere abimer un libelle.
    /// </summary>
    public const double PartPrenomsMax = 0.35;

    /// <summary>
    /// Part des lignes remplies au-dela de laquelle une colonne gardee qui recopie un nom traite de sa ligne le porte par nature
    /// (<see cref="MesurerNomsGardesAsync"/>) ; et au moins <see cref="RecopiesMin"/> noms differents (une coincidence isolee, ou un
    /// code repete, n'en est pas un). Mesure sur RIG_DEV entier le 2026-12-01 : les abreges de personnes recopient leur nom a 26-100 %
    /// (juges 85 %, parquetiers 91 %, experts 52 %, mandataires 41 %, repertoire 26 %) ; les sigles de societes 4 a 16 %.
    /// </summary>
    public const double PartRecopiesMax = 0.25;
    public const int RecopiesMin = 3;

    /// <summary>Un mot du lexique doit etre frequent (<see cref="FrequenceLexique"/> fois et plus) dans les colonnes de
    /// prenoms d'au moins <see cref="TablesLexique"/> tables, la table mesuree exclue : un mot saisi a tort dans une seule
    /// table (« SUPPLEANT », 80 fois dans DRGPP_PRENOMS_ETAT_CIVIL de RIG_DEV, absent de CASIER_JUDICIAIRE) n'est pas un prenom.</summary>
    public const int FrequenceLexique = 3, TablesLexique = 2, LongueurPrenom = 4, LignesLexique = 30_000;
    /// <summary>Les mots plus courts peuvent etre l'image d'un autre mot de la meme valeur : on cherche les
    /// valeurs entieres (toutes) et les mots de 5 caracteres et plus.</summary>
    public const int MotMin = 5;
    private static readonly char[] Separateurs = [' ', '-', '\'', '.', '@', ',', ';', '/', '(', ')', '"', ':', '<', '>', '_', '\\', '\t', '\r', '\n', '&', '+', '!', '?', '*', '='];

    /// <summary>Au-dela, le tirage lit des PAGES au hasard (TABLESAMPLE) au lieu de trier toute la table.</summary>
    public const long GrandeTable = 50_000;

    /// <summary>Une valeur ou un mot sans lettre ni chiffre (« - », « ##### ») reste tel quel par construction :
    /// il n'entre pas dans l'echantillon, sinon il passerait pour une valeur restee en clair.</summary>
    private const string AlphaNum = "k.v LIKE N'%[0-9A-Za-z]%'";

    public static async Task<ResultatControle> ControlerAsync(string chaineSource, string chaineCopie, string? accord,
        int echantillon = 200, CancellationToken ct = default, TextWriter? journal = null,
        IEnumerable<KeyValuePair<string, Traitement>>? remplacements = null)
    {
        BaseJetable.ExigerServeurLocal(chaineCopie);
        journal ??= TextWriter.Null;
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        void Etape(string quoi) => journal.WriteLine($"  [{chrono.Elapsed.TotalSeconds,6:0.0} s] {quoi}");
        var r = new ResultatControle();
        await using var src = await PorteSource.OuvrirAsync(chaineSource, accord, ct);
        await using var copie = new SqlConnection(chaineCopie);
        await copie.OpenAsync(ct);

        // ---- la marque
        r.Marquee = Convert.ToInt32(await Scalaire(copie, $"SELECT COUNT(*) FROM sys.tables WHERE name = 'Copie' AND SCHEMA_NAME(schema_id) = '{CopieAnonymisee.SchemaMarque}'", ct)) == 1;
        if (!r.Marquee) return r;
        r.ChainesInvalidees = Convert.ToBoolean(await Scalaire(copie, $"SELECT ChainesInvalidees FROM {CopieAnonymisee.SchemaMarque}.Copie", ct));

        var tablesCopie = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand($"SELECT SCHEMA_NAME(schema_id) + '.' + name FROM sys.tables WHERE is_ms_shipped = 0 AND SCHEMA_NAME(schema_id) <> '{CopieAnonymisee.SchemaMarque}'", copie))
        await using (var l = await cmd.ExecuteReaderAsync(ct))
            while (await l.ReadAsync(ct)) tablesCopie.Add(l.GetString(0));

        // ---- les colonnes personnelles : le catalogue sur le schema de la SOURCE (voir l'en-tete)
        var schema = await SchemaSource.LireAsync(src, ct);
        var catalogue = new CatalogueRegles(remplacements);
        catalogue.AlignerSurLesCles(schema);
        var tables = schema.Tables.Where(t => tablesCopie.Contains(t.Libelle)).ToList();
        var regles = tables.ToDictionary(t => t, t => t.Colonnes.Where(c => !c.Calculee)
            .Select(c => (Colonne: c, Regle: catalogue.Pour(t.Nom, c.Nom, c.Type, c.Longueur))).Where(x => x.Regle.Anonymise).ToList());
        r.ColonnesControlees = regles.Values.Sum(v => v.Count);

        // ---- volumes (CA03)
        var volumes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tables)
        {
            var nSource = Convert.ToInt64(await src.ValeurAsync($"SELECT COUNT_BIG(*) FROM {t.Complet} WITH (NOLOCK)", ct));
            r.GenresLusSource.Add("nombre");
            volumes[t.Libelle] = nSource;
            var nCopie = Convert.ToInt64(await Scalaire(copie, $"SELECT COUNT_BIG(*) FROM {t.Complet}", ct));
            r.TablesComparees++;
            if (nSource != nCopie) r.VolumesDifferents.Add($"{t.Libelle} ({nSource} dans la source, {nCopie} dans la copie)");
        }
        Etape($"volumes : {r.TablesComparees} tables");

        // ---- colonnes a vider (CA04)
        foreach (var (t, cols) in regles)
            foreach (var (c, _) in cols.Where(x => x.Regle.Traitement == Traitement.Vider))
            {
                var n = Convert.ToInt64(await Scalaire(copie, $"SELECT COUNT_BIG(*) FROM {t.Complet} WHERE {Ddl.Q(c.Nom)} IS NOT NULL AND DATALENGTH({Ddl.Q(c.Nom)}) > 0", ct));
                if (n > 0) r.NonVidees.Add($"{t.Libelle}.{c.Nom} ({n})");
            }

        // La source d'un tirage : toute la table si elle est petite, sinon des pages au hasard (~50 n lignes).
        // fix-ok: mesure du 2026-11-21 sur RIG_DEV -- trier chaque grosse table (ORDER BY NEWID()) et calculer
        // l'empreinte de chaque ligne AVANT le tirage : plus de 10 min ; ici 203 s pour les 860 tables.
        string Tirage(TableSql t)
        {
            if (!volumes.TryGetValue(t.Libelle, out var n) || n <= GrandeTable) return $"{t.Complet} WITH (NOLOCK)";
            var pourcent = Math.Min(100.0, Math.Max(0.001, 100.0 * 50 * echantillon / n));
            return $"{t.Complet} TABLESAMPLE SYSTEM ({pourcent.ToString("0.###", CultureInfo.InvariantCulture)} PERCENT) WITH (NOLOCK)";
        }
        var sel = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        SqlParameter PSel() => new("@sel", System.Data.SqlDbType.NVarChar, 64) { Value = sel };
        SqlParameter PN() => new("@n", System.Data.SqlDbType.Int) { Value = echantillon };
        SqlParameter PCles(IEnumerable<string> cles) => new("@cles", System.Data.SqlDbType.NVarChar, -1) { Value = string.Join('\u001f', cles) };
        var mots = $"CROSS APPLY (SELECT 1 AS g, u.v AS v UNION ALL SELECT 2, m.value FROM STRING_SPLIT(u.d, N' ') m WHERE LEN(m.value) >= {MotMin}) k";

        // ---- valeurs reelles restees a leur place (CA06) ; les documents ont leur controle (plus bas)
        foreach (var (t, toutes) in regles.Where(x => x.Value.Any(c => c.Regle.Traitement is not (Traitement.Vider or Traitement.Document))))
        {
            var cols = toutes.Where(c => c.Regle.Traitement != Traitement.Document).ToList();
            var cle = schema.Index.FirstOrDefault(i => i.Table == t.Id && i.Primaire)?.Colonnes.Where(c => !c.Inclus).ToList();
            if (cle is not { Count: 1 } || cols.Any(c => c.Colonne.Nom == cle[0].Colonne))
            {
                r.TablesSansCle.Add(t.Libelle);
                continue;
            }
            var k = Ddl.Q(cle[0].Colonne);
            var fuites = new Dictionary<string, int>();

            // Colonnes (hors XML et libelles) : valeur entiere normalisee comme la base la compare, et ses mots.
            var simples = cols.Where(c => c.Regle.Traitement is not (Traitement.Vider or Traitement.Xml or Traitement.Libelle)).ToList();
            if (simples.Count > 0)
            {
                var exprs = simples.Select(c => CatalogueRegles.EstDate(c.Colonne.Type)
                    ? ($"CONVERT(nvarchar(30), {Ddl.Q(c.Colonne.Nom)}, 126)", "CONVERT(nvarchar(4000), NULL)")
                    : ($"UPPER(LTRIM(RTRIM(CONVERT(nvarchar(4000), {Ddl.Q(c.Colonne.Nom)}))))", Decoupe($"UPPER(CONVERT(nvarchar(4000), {Ddl.Q(c.Colonne.Nom)}))"))).ToList();
                var champs = string.Join(", ", exprs.Select((e, i) => $"{e.Item1} AS v{i}, {e.Item2} AS d{i}"));
                var valeurs = string.Join(", ", exprs.Select((_, i) => $"({i}, e.v{i}, e.d{i})"));
                var remplie = string.Join(" OR ", simples.Select(c => $"{Ddl.Q(c.Colonne.Nom)} IS NOT NULL"));
                var suite = $") e CROSS APPLY (VALUES {valeurs}) AS u(c, v, d) {mots} WHERE u.v IS NOT NULL AND {AlphaNum}";
                var source = await EmpreintesSource(src, r,
                    $"SELECT CONVERT(nvarchar(400), e.k), CONVERT(nvarchar(128), u.c), k.g, HASHBYTES('SHA2_256', @sel + k.v) FROM (SELECT TOP (@n) {k} AS k, {champs} FROM {Tirage(t)} WHERE {remplie} ORDER BY NEWID(){suite}",
                    ct, PSel(), PN());
                var dansCopie = await EmpreintesCopie(copie,
                    $"SELECT CONVERT(nvarchar(400), e.k), CONVERT(nvarchar(128), u.c), k.g, HASHBYTES('SHA2_256', @sel + k.v) FROM (SELECT {k} AS k, {champs} FROM {t.Complet} " +
                    $"WHERE CONVERT(nvarchar(400), {k}) IN (SELECT value FROM STRING_SPLIT(@cles, NCHAR(31))){suite}",
                    ct, PSel(), PCles(source.Select(s => s.Cle).Distinct()));
                Compter(source, dansCopie, (rang, _) => $"{t.Libelle}.{simples[int.Parse(rang, CultureInfo.InvariantCulture)].Colonne.Nom}", r, fuites);
            }

            // Libelles (Traitement.Libelle) : seuls ceux qui citent un nom dans la source sont tires (genre 3) ; a leur place, le libelle
            // de la copie ne doit plus etre le meme -- sinon le nom y est reste. Un libelle sans nom reste identique par construction.
            var libelles = cols.Where(c => c.Regle.Traitement == Traitement.Libelle).ToList();
            if (libelles.Count > 0)
            {
                string Valeur(ColonneSql c) => $"UPPER(LTRIM(RTRIM(CONVERT(nvarchar(4000), {Ddl.Q(c.Nom)}))))";
                var cite = libelles.Select(c => CiteUnNom($"CONVERT(nvarchar(max), {Ddl.Q(c.Colonne.Nom)})")).ToList();
                var source = await EmpreintesSource(src, r,
                    $"SELECT CONVERT(nvarchar(400), e.k), CONVERT(nvarchar(128), u.c), 3, HASHBYTES('SHA2_256', @sel + u.v) FROM (SELECT TOP (@n) {k} AS k, " +
                    string.Join(", ", libelles.Select((c, i) => $"{Valeur(c.Colonne)} AS v{i}, CASE WHEN {cite[i]} THEN 1 ELSE 0 END AS n{i}")) +
                    $" FROM {Tirage(t)} WHERE {string.Join(" OR ", cite)} ORDER BY NEWID()) e " +
                    $"CROSS APPLY (VALUES {string.Join(", ", libelles.Select((_, i) => $"({i}, e.v{i}, e.n{i})"))}) u(c, v, cite) WHERE u.cite = 1",
                    ct, PSel(), PN());
                r.LibellesTires += source.Count;
                var dansCopie = await EmpreintesCopie(copie,
                    $"SELECT CONVERT(nvarchar(400), e.k), CONVERT(nvarchar(128), u.c), 3, HASHBYTES('SHA2_256', @sel + u.v) FROM (SELECT {k} AS k, " +
                    string.Join(", ", libelles.Select((c, i) => $"{Valeur(c.Colonne)} AS v{i}")) +
                    $" FROM {t.Complet} WHERE CONVERT(nvarchar(400), {k}) IN (SELECT value FROM STRING_SPLIT(@cles, NCHAR(31)))) e " +
                    $"CROSS APPLY (VALUES {string.Join(", ", libelles.Select((_, i) => $"({i}, e.v{i})"))}) u(c, v) WHERE u.v IS NOT NULL",
                    ct, PSel(), PCles(source.Select(s => s.Cle).Distinct()));
                Compter(source, dansCopie, (rang, _) => $"{t.Libelle}.{libelles[int.Parse(rang, CultureInfo.InvariantCulture)].Colonne.Nom}", r, fuites);
            }

            // XML : chaque attribut et chaque texte, avec son nom ; seuls comptent ceux que la regle de leur
            // colonne (dans la table que nomme la ligne, AUDIT_TABLE) declare personnels.
            foreach (var (c, regle) in cols.Where(c => c.Regle.Traitement == Traitement.Xml && c.Colonne.Type == "xml"))
            {
                var table = regle.ColonneTable is null ? "CONVERT(nvarchar(128), NULL)" : $"CONVERT(nvarchar(128), {Ddl.Q(regle.ColonneTable)})";
                var suite = ") e CROSS APPLY (SELECT z.a.value('local-name(.)', 'nvarchar(128)') AS n, z.a.value('.', 'nvarchar(4000)') AS v0 FROM e.x.nodes('//@*') z(a) " +
                            "UNION ALL SELECT z.t.value('local-name(..)', 'nvarchar(128)'), z.t.value('.', 'nvarchar(4000)') FROM e.x.nodes('//text()') z(t)) a " +
                            $"CROSS APPLY (SELECT UPPER(LTRIM(RTRIM(a.v0))) AS v, {Decoupe("UPPER(a.v0)")} AS d) u {mots} WHERE {AlphaNum}";
                var source = await EmpreintesSource(src, r,
                    $"SELECT CONVERT(nvarchar(400), e.k), ISNULL(e.t, N'') + N'|' + a.n, k.g, HASHBYTES('SHA2_256', @sel + k.v) FROM (SELECT TOP (@n) {k} AS k, {table} AS t, {Ddl.Q(c.Nom)} AS x " +
                    $"FROM {Tirage(t)} WHERE {Ddl.Q(c.Nom)} IS NOT NULL ORDER BY NEWID(){suite}",
                    ct, PSel(), PN());
                var dansCopie = await EmpreintesCopie(copie,
                    $"SELECT CONVERT(nvarchar(400), e.k), ISNULL(e.t, N'') + N'|' + a.n, k.g, HASHBYTES('SHA2_256', @sel + k.v) FROM (SELECT {k} AS k, {table} AS t, {Ddl.Q(c.Nom)} AS x " +
                    $"FROM {t.Complet} WHERE CONVERT(nvarchar(400), {k}) IN (SELECT value FROM STRING_SPLIT(@cles, NCHAR(31))){suite}",
                    ct, PSel(), PCles(source.Select(s => s.Cle).Distinct()));
                Compter(source, dansCopie, (rang, _) =>
                {
                    var barre = rang.IndexOf('|');
                    var tableXml = barre > 0 ? rang[..barre].Trim() : null;
                    return catalogue.PourXml(tableXml, rang[(barre + 1)..]).Anonymise ? $"{t.Libelle}.{c.Nom}" : null;
                }, r, fuites);
            }
            foreach (var (ou, n) in fuites) r.Fuites.Add($"{ou} ({n})");
            Etape($"{t.Libelle} : {cols.Count} colonne(s) personnelle(s) tirees");
        }

        // ---- documents (CA06, CA01, CA03) : aucun document de la source retrouve dans la copie, meme format, meme taille
        var selBinaire = System.Text.Encoding.Unicode.GetBytes(sel);   // CONVERT(varbinary(max), @sel) : l'UTF-16 du sel
        string Empreinte(string col) => $"HASHBYTES('SHA2_256', CONVERT(varbinary(max), @sel) + CONVERT(varbinary(max), {col}))";
        bool Grande(TableSql t) => volumes.GetValueOrDefault(t.Libelle) > GrandeTable;
        foreach (var (t, cols) in regles)
            foreach (var (c, _) in cols.Where(x => x.Regle.Traitement == Traitement.Document))
            {
                r.ColonnesDocuments++;
                var col = Ddl.Q(c.Nom);
                var cle = schema.Index.FirstOrDefault(i => i.Table == t.Id && i.Primaire)?.Colonnes.Where(x => !x.Inclus).ToList();
                var k = cle is { Count: 1 } ? Ddl.Q(cle[0].Colonne) : null;
                var remplis = $"{col} IS NOT NULL AND DATALENGTH({col}) > 0";   // un document vide reste vide : rien a chercher
                // Les documents tires, par leur cle : d'abord la cle (sans le document), puis l'empreinte de ceux-la seulement.
                string Lecture(string depuis) => k is null
                    ? $"SELECT CONVERT(nvarchar(400), NULL), x.s, x.h FROM (SELECT TOP (@n) {DocumentsFictifs.ExpressionSignature(col)} AS s, {Empreinte(col)} AS h " +
                      $"FROM {depuis} WHERE {remplis} ORDER BY NEWID()) x"
                    : $"SELECT CONVERT(nvarchar(400), x.{k}), {DocumentsFictifs.ExpressionSignature("x." + col)}, {Empreinte("x." + col)} FROM {t.Complet} x WITH (NOLOCK) " +
                      $"WHERE x.{k} IN (SELECT TOP (@n) {k} FROM {depuis} WHERE {remplis} ORDER BY NEWID())";
                var source = await DocumentsSource(src, r, Lecture(Tirage(t)), ct, PSel(), PN());
                if (Grande(t) && source.Count < DocumentsMin) source = await DocumentsSource(src, r, Lecture($"{t.Complet} WITH (NOLOCK)"), ct, PSel(), PN());
                r.DocumentsTires += source.Count;
                if (source.Count == 0) continue;

                // A sa place : meme format, meme taille, autre empreinte.
                var aSaPlace = new Dictionary<string, (string Signature, UInt128 Empreinte)>();
                if (k is not null)
                {
                    await using var cmd = new SqlCommand(
                        $"SELECT CONVERT(nvarchar(400), {k}), {DocumentsFictifs.ExpressionSignature(col)}, {Empreinte(col)} FROM {t.Complet} " +
                        $"WHERE CONVERT(nvarchar(400), {k}) IN (SELECT value FROM STRING_SPLIT(@cles, NCHAR(31)))", copie) { CommandTimeout = 0 };
                    cmd.Parameters.AddRange([PSel(), PCles(source.Select(s => s.Cle!))]);
                    await using var l = await cmd.ExecuteReaderAsync(ct);
                    while (await l.ReadAsync(ct))
                        aSaPlace[l.GetString(0)] = (l.IsDBNull(1) ? "NULL" : l.GetString(1), l.IsDBNull(2) ? default : Cle((byte[])l[2]));
                }
                // Ailleurs dans la colonne : toute valeur de la copie de la meme taille (la seule qui puisse etre egale).
                var dansLaColonne = new HashSet<UInt128>();
                await using (var cmd = new SqlCommand(
                    $"SELECT {Empreinte(col)} FROM {t.Complet} WHERE DATALENGTH({col}) IN (SELECT CONVERT(bigint, value) FROM STRING_SPLIT(@tailles, N','))", copie) { CommandTimeout = 0 })
                {
                    cmd.Parameters.AddRange([PSel(), new SqlParameter("@tailles", System.Data.SqlDbType.NVarChar, -1)
                        { Value = string.Join(',', source.Select(s => s.Signature.Taille).Distinct()) }]);
                    await using var l = await cmd.ExecuteReaderAsync(ct);
                    while (await l.ReadAsync(ct)) if (!l.IsDBNull(0)) dansLaColonne.Add(Cle((byte[])l[0]));
                }
                int retrouves = 0, autreForme = 0;
                foreach (var d in source)
                {
                    var place = d.Cle is not null && aSaPlace.TryGetValue(d.Cle, out var p) ? p : ((string Signature, UInt128 Empreinte)?)null;
                    if (d.Cle is not null && place is null) { r.DocumentsAbsents++; continue; }
                    if (place is { } q && q.Signature != d.Signature.Etiquette) autreForme++;
                    if (place is { } e && e.Empreinte == d.Empreinte || dansLaColonne.Contains(d.Empreinte))
                    {
                        // Le document de la source EST le document fictif de sa signature (degenere) : retrouve, pas une fuite.
                        if (EmpreinteLocale(selBinaire, DocumentsFictifs.Fabriquer(d.Signature)) == d.Empreinte)
                            r.DocumentsCoincidences++;
                        else retrouves++;
                    }
                }
                if (retrouves > 0) r.DocumentsRetrouves.Add($"{t.Libelle}.{c.Nom} ({retrouves} sur {source.Count})");
                if (autreForme > 0) r.DocumentsAutreForme.Add($"{t.Libelle}.{c.Nom} ({autreForme} sur {source.Count})");
                Etape($"{t.Libelle}.{c.Nom} : {source.Count} documents tires, {retrouves} retrouves, {autreForme} d'une autre forme");
            }

        // ---- les binaires GARDES : un document parmi leurs valeurs = la regle qui les garde est fausse (comme les textes)
        foreach (var t in tables)
            foreach (var c in t.Colonnes.Where(c => !c.Calculee && CatalogueRegles.EstBinaire(c.Type)))
            {
                var regle = catalogue.Pour(t.Nom, c.Nom, c.Type, c.Longueur);
                if (regle.Anonymise) continue;
                var col = Ddl.Q(c.Nom);
                string Lecture(string depuis) =>
                    $"SELECT x.s FROM (SELECT TOP (@n) {DocumentsFictifs.ExpressionSignature(col)} AS s FROM {depuis} WHERE {col} IS NOT NULL ORDER BY NEWID()) x";
                var lues = await Signatures(Lecture(Tirage(t)));
                var toutes = !Grande(t);
                if (Grande(t) && lues.Count < DocumentsMin) { lues = await Signatures(Lecture($"{t.Complet} WITH (NOLOCK)")); toutes = true; }
                var documents = lues.Count(s => DocumentsFictifs.SignaturesFortes.Contains(s.Format) || s.Taille > BinaireTechniqueMax);
                r.BinairesGardes.Add(new MesureBinaireGarde($"{t.Libelle}.{c.Nom}", regle.Origine, lues.Count, documents,
                    string.Join(", ", lues.GroupBy(s => s.Format).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")), toutes));

                async Task<List<SignatureDocument>> Signatures(string sql)
                {
                    var liste = new List<SignatureDocument>();
                    await using var l = await src.LireAsync(sql, ct, PN());
                    while (await l.ReadAsync(ct))
                    {
                        if (l.IsDBNull(0)) continue;
                        if (!SignatureDocument.TryLire(l.GetValue(0) as string, out var s)) { r.GenresLusSource.Add("AUTRE"); continue; }
                        r.GenresLusSource.Add("format et taille");
                        liste.Add(s);
                    }
                    return liste;
                }
            }
        Etape($"documents : {r.ColonnesDocuments} colonnes, {r.DocumentsTires} tires ; binaires gardes : {r.BinairesGardes.Count}, " +
              $"dont {r.BinairesGardes.Count(b => b.Documents > 0)} avec des documents");

        // ---- colonnes GARDEES a segment personnel : une regle fausse s'y voit (CA06, voir l'en-tete)
        var mesure = await MesurerGardeesAsync(src, schema, catalogue, tables, echantillon, ct);
        r.Gardees.AddRange(mesure.Colonnes);
        r.LexiquePrenoms = mesure.MotsLexique;
        r.ColonnesLexique = mesure.ColonnesLexique;
        r.GenresLusSource.UnionWith(mesure.GenresLus);
        Etape($"colonnes gardees a segment personnel : {mesure.Colonnes.Count} tirees, {mesure.Colonnes.Count(g => g.Prenoms)} avec des prenoms");

        // ---- noms laisses en clair dans une colonne gardee : recopie d'un nom traite, libelle qui cite une personne (voir plus bas)
        var noms = await MesurerNomsGardesAsync(src, schema, catalogue, tables, echantillon, ct);
        r.Recopies.AddRange(noms.Recopies);
        r.LibellesGardes.AddRange(noms.Libelles);
        r.GenresLusSource.UnionWith(noms.GenresLus);
        Etape($"noms gardes : {noms.Recopies.Count} colonnes mesurees contre un nom de leur ligne, {noms.Recopies.Count(x => x.Fuite)} le recopient ; " +
              $"{noms.Libelles.Count} libelles de reference lus, {noms.Libelles.Count(x => x.Fuite)} citent une personne ; {r.LibellesTires} libelles traites tires");

        // ---- colonnes gardees identiques, sur des lignes tirees au hasard (CA03)
        foreach (var t in tables)
        {
            var cle = schema.Index.FirstOrDefault(i => i.Table == t.Id && i.Primaire)?.Colonnes.Where(c => !c.Inclus).ToList();
            if (cle is not { Count: 1 }) continue;
            var personnelles = regles[t].Select(x => x.Colonne.Nom).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (personnelles.Contains(cle[0].Colonne)) continue;
            var gardees = t.Colonnes.Where(c => !c.Calculee && !personnelles.Contains(c.Nom)
                                                && c.Type is not ("xml" or "text" or "ntext" or "image" or "sql_variant" or "geography" or "geometry" or "hierarchyid" or "timestamp" or "rowversion")).ToList();
            if (gardees.Count == 0) continue;
            var k = Ddl.Q(cle[0].Colonne);
            var ligne = "CONCAT(" + string.Join(", NCHAR(31), ", gardees.Select(g => $"ISNULL({Texte(g.Nom, g.Type)}, NCHAR(30))")) + ", N'')";
            var source = await EmpreintesSource(src, r,
                $"SELECT CONVERT(nvarchar(400), x.{k}), N'', 0, HASHBYTES('SHA2_256', @sel + {ligne}) FROM {t.Complet} x WITH (NOLOCK) " +
                $"WHERE x.{k} IN (SELECT TOP (@n) {k} FROM {Tirage(t)} ORDER BY NEWID())", ct, PSel(), PN());
            if (source.Count == 0) continue;
            var dansCopie = await EmpreintesCopie(copie,
                $"SELECT CONVERT(nvarchar(400), {k}), N'', 0, HASHBYTES('SHA2_256', @sel + {ligne}) FROM {t.Complet} " +
                $"WHERE CONVERT(nvarchar(400), {k}) IN (SELECT value FROM STRING_SPLIT(@cles, NCHAR(31)))", ct, PSel(), PCles(source.Select(s => s.Cle)));
            var differentes = source.Count(s => !dansCopie.Contains(s));
            r.LignesComparees += source.Count;
            if (differentes > 0) r.NumerosChanges.Add($"{t.Libelle} ({differentes} lignes sur {source.Count})");
        }
        Etape($"colonnes gardees : {r.LignesComparees} lignes comparees");
        return r;
    }

    /// <summary>
    /// LES COLONNES GARDEES A SEGMENT PERSONNEL, MESUREES DANS LA SOURCE (CA06). Pour chaque colonne de texte que
    /// <paramref name="catalogue"/> GARDE et dont le nom a un segment personnel (CatalogueRegles.Marqueur), jusqu'a
    /// <paramref name="echantillon"/> valeurs distinctes tirees au hasard : combien portent un prenom frequent de la base.
    /// Une colonne qui a moins de <paramref name="echantillon"/> valeurs distinctes est lue EN ENTIER (MesureGardee.Toutes) :
    /// les pages au hasard d'une grande table ne suffisent pas a la juger (voir plus bas).
    /// Le lexique vient des colonnes de texte dont le nom porte PRENOM ou PRENOMS, QUELLE QUE SOIT leur regle (une regle
    /// fausse ne le vide pas) ; un mot n'y compte que s'il est frequent dans <see cref="TablesLexique"/> autres tables.
    /// Ne sortent de la source que des empreintes salees (sel tire puis oublie), des rangs de tirage et des nombres de lignes.
    /// fix-ok: refus du chef (2026-11-21) -- CA06 ne tirait que les colonnes que les regles traitent, donc jamais celle
    /// qu'une regle fausse garde ; mesure RIG_DEV : les prenoms d'etat civil gardes portent 80-96 % de prenoms frequents.
    /// </summary>
    public static async Task<MesureGardees> MesurerGardeesAsync(PorteSource src, SchemaSource schema, CatalogueRegles catalogue,
        IReadOnlyCollection<TableSql> tables, int echantillon, CancellationToken ct)
    {
        var m = new MesureGardees();
        var sel = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        SqlParameter PSel() => new("@sel", System.Data.SqlDbType.NVarChar, 64) { Value = sel };

        // Le lexique : empreinte du mot -> tables ou il est frequent dans une colonne de prenoms.
        var lexique = new Dictionary<UInt128, HashSet<int>>();
        foreach (var t in schema.Tables)
            foreach (var c in t.Colonnes.Where(c => !c.Calculee && CatalogueRegles.EstTexte(c.Type)
                                                    && CatalogueRegles.Segments(c.Nom).Any(s => s is "PRENOM" or "PRENOMS")))
            {
                var col = Ddl.Q(c.Nom);
                var lus = 0;
                await using (var l = await src.LireAsync(
                    $"SELECT HASHBYTES('SHA2_256', @sel + y.w) FROM (SELECT LTRIM(RTRIM(s.value)) AS w FROM (SELECT TOP ({LignesLexique}) {col} AS v " +
                    $"FROM {t.Complet} WITH (NOLOCK) WHERE {col} LIKE N'%[A-Za-z]%') x CROSS APPLY STRING_SPLIT({Decoupe("UPPER(CONVERT(nvarchar(4000), x.v))")}, N' ') s " +
                    $"WHERE LEN(s.value) >= {LongueurPrenom}) y GROUP BY y.w HAVING COUNT(*) >= {FrequenceLexique}", ct, PSel()))
                    while (await l.ReadAsync(ct))
                    {
                        if (l.GetValue(0) is not byte[] { Length: 32 } h) { m.GenresLus.Add("AUTRE"); continue; }
                        m.GenresLus.Add("empreinte");
                        var k = Cle(h);
                        if (!lexique.TryGetValue(k, out var ou)) lexique[k] = ou = [];
                        ou.Add(t.Id);
                        lus++;
                    }
                if (lus > 0) m.ColonnesLexique++;
            }
        m.MotsLexique = lexique.Count(x => x.Value.Count >= TablesLexique);

        // Les volumes (metadonnees) : une grande table se tire par pages, comme le reste du controle.
        var volumes = new Dictionary<int, long>();
        foreach (var l in await src.LignesAsync("SELECT p.object_id, SUM(p.rows) FROM sys.partitions p WHERE p.index_id IN (0, 1) GROUP BY p.object_id", ct))
            volumes[Convert.ToInt32(l[0])] = Convert.ToInt64(l[1]);
        m.GenresLus.Add("nombre");

        foreach (var t in tables)
            foreach (var c in t.Colonnes.Where(c => !c.Calculee && CatalogueRegles.EstTexte(c.Type) && CatalogueRegles.Marqueur(c.Nom) is not null))
            {
                var regle = catalogue.Pour(t.Nom, c.Nom, c.Type);
                if (regle.Anonymise) continue;
                var col = Ddl.Q(c.Nom);
                var n = volumes.GetValueOrDefault(t.Id); // TableSql.Id = object_id (Schema.cs)
                var parPages = $"{t.Complet} TABLESAMPLE SYSTEM ({Math.Min(100.0, Math.Max(0.001, 100.0 * 50 * echantillon / n)).ToString("0.###", CultureInfo.InvariantCulture)} PERCENT) WITH (NOLOCK)";
                var entiere = $"{t.Complet} WITH (NOLOCK)";
                // fix-ok: objection du juge (2026-11-21) -- des pages au hasard d'une grande table ne rendent que les valeurs
                // FREQUENTES d'une colonne qui en a peu : 4 a 9 des 82 valeurs de DEMANDE_EDITION.DMNED_CODE_ENTITE_DESTINATAIRE
                // (4 300 504 lignes), et un seul mot a prenom y faisait 12 a 50 % (rouge au hasard). Moins de @n valeurs par pages :
                // la colonne est relue sur TOUTE la table (6 s au plus par colonne sur RIG_DEV), et la mesure devient exacte.
                var valeurs = await ValeursAsync(n <= GrandeTable ? entiere : parPages);
                if (n > GrandeTable && valeurs.Count < echantillon) valeurs = await ValeursAsync(entiere);
                m.Colonnes.Add(new MesureGardee($"{t.Libelle}.{c.Nom}", regle.Origine, valeurs.Count, valeurs.Values.Count(v => v), valeurs.Count < echantillon));

                // Jusqu'a @n valeurs distinctes tirees au hasard dans « source » : rang de tirage -> porte un prenom frequent.
                async Task<Dictionary<string, bool>> ValeursAsync(string source)
                {
                    var lues = new Dictionary<string, bool>();
                    await using var l = await src.LireAsync(
                        $"SELECT CONVERT(nvarchar(20), x.i), HASHBYTES('SHA2_256', @sel + LTRIM(RTRIM(s.value))) FROM (SELECT TOP (@n) ROW_NUMBER() OVER (ORDER BY NEWID()) AS i, d.v " +
                        $"FROM (SELECT DISTINCT CONVERT(nvarchar(4000), {col}) AS v FROM {source} WHERE {col} LIKE N'%[A-Za-z]%') d ORDER BY i) x " +
                        $"OUTER APPLY (SELECT value FROM STRING_SPLIT({Decoupe("UPPER(x.v)")}, N' ') WHERE LEN(value) >= {LongueurPrenom}) s", ct,
                        PSel(), new SqlParameter("@n", System.Data.SqlDbType.Int) { Value = echantillon });
                    while (await l.ReadAsync(ct))
                    {
                        m.GenresLus.Add("nombre");
                        var rang = l.GetString(0);
                        var prenom = false;
                        if (l.GetValue(1) is byte[] { Length: 32 } h)
                        {
                            m.GenresLus.Add("empreinte");
                            prenom = lexique.TryGetValue(Cle(h), out var ou) && ou.Count(x => x != t.Id) >= TablesLexique;
                        }
                        else if (!l.IsDBNull(1)) m.GenresLus.Add("AUTRE"); // NULL : valeur sans mot de 4 lettres
                        lues[rang] = lues.GetValueOrDefault(rang) || prenom;
                    }
                    return lues;
                }
            }
        return m;
    }

    /// <summary>
    /// LES NOMS QUE LES REGLES LAISSENT EN CLAIR DANS UNE COLONNE GARDEE (CA06 ; lot 10 du plan « copie de dev enrichie »,
    /// 2026-12-01). Le controle des valeurs ne tire que les colonnes que les regles traitent, et <see cref="MesurerGardeesAsync"/> les
    /// colonnes gardees a segment personnel : JUGE.JUG_ABREGE, sans segment personnel, recopiait JUG_NOM (816 juges sur 1 014 de
    /// RIG_DEV) et des libelles de TYPE_CLASSEMENT citaient des mandataires (« cloture Me … ») -- ni l'un ni l'autre n'etait tire, la
    /// copie de dev les montrait en clair. Deux mesures dans la SOURCE, qui n'en rendent que des nombres :
    ///  1. RECOPIES. Dans une table de personnes (une colonne traitee y porte une coordonnee ou une identite :
    ///     CatalogueRegles.DecritUnePersonne), chaque colonne de texte GARDEE -- hors cle, hors code (segment technique) -- contre
    ///     chaque colonne de NOM traitee de la meme ligne (CatalogueRegles.NommeUnePersonne) : la part des lignes tirees ou elle le
    ///     recopie, valeur egale ou debut de 4 caracteres et plus (un abrege tronque : MANDATAIRE.MNDTR_ABREGE). Au-dela de
    ///     <see cref="PartRecopiesMax"/>, la regle qui la garde est fausse. Une table de categories, de communes ou de modeles (un
    ///     « NOM » seul, sans coordonnee) n'en est pas une : son libelle recopie son nom sans nommer personne.
    ///  2. LIBELLES. Dans une table de reference (colonnes R_, copiee en entier dans la copie de dev), chaque colonne de texte GARDEE
    ///     hors cle, lue en entier : le nombre de valeurs qui citent une personne apres un titre (CatalogueRegles.TitresDeNom). Une
    ///     seule suffit : un libelle cite un mandataire, il se traite (<see cref="Traitement.Libelle"/>).
    /// Une table de plus de <see cref="GrandeTable"/> lignes est lue par pages au hasard, puis en entier si les pages rendent moins de
    /// <paramref name="echantillon"/> lignes remplies (comme <see cref="MesurerGardeesAsync"/>).
    /// fix-ok: sonde RIG_DEV du 2026-12-01 -- le controle ne tirait que les colonnes traitees (a leur place) et les gardees a segment
    /// personnel : JUG_ABREGE (aucun segment) et les libelles R_TYPECLASSE_* (segment technique ECRAN/EDIT ou aucun) n'etaient jamais lus.
    /// </summary>
    public static async Task<MesureNomsGardes> MesurerNomsGardesAsync(PorteSource src, SchemaSource schema, CatalogueRegles catalogue,
        IReadOnlyCollection<TableSql> tables, int echantillon, CancellationToken ct)
    {
        var m = new MesureNomsGardes();
        var volumes = new Dictionary<int, long>();
        foreach (var l in await src.LignesAsync("SELECT p.object_id, SUM(p.rows) FROM sys.partitions p WHERE p.index_id IN (0, 1) GROUP BY p.object_id", ct))
            volumes[Convert.ToInt32(l[0])] = Convert.ToInt64(l[1]);
        m.GenresLus.Add("nombre");
        // Les colonnes de cle (primaire, unique, etrangere, des deux cotes) : des identifiants, jamais un nom recopie.
        var cles = schema.Index.Where(i => i.Primaire || i.Unique).SelectMany(i => i.Colonnes.Where(c => !c.Inclus).Select(c => (i.Table, c.Colonne)))
            .Concat(schema.Cles.SelectMany(k => k.Colonnes.Select(c => (k.Table, c.Colonne)).Concat(k.Colonnes.Select(c => (Table: k.Reference, Colonne: c.Referencee)))))
            .ToHashSet();
        static string Norme(ColonneSql c) => $"UPPER(LTRIM(RTRIM(CONVERT(nvarchar(4000), {Ddl.Q(c.Nom)}))))";

        foreach (var t in tables)
        {
            var textes = t.Colonnes.Where(c => !c.Calculee && CatalogueRegles.EstTexte(c.Type) && !cles.Contains((t.Id, c.Nom)))
                .Select(c => (Colonne: c, Regle: catalogue.Pour(t.Nom, c.Nom, c.Type, c.Longueur))).ToList();
            var gardees = textes.Where(x => !x.Regle.Anonymise).ToList();
            if (gardees.Count == 0) continue;

            if (CopieAnonymisee.EstReference(t))
            {
                // 2. Les libelles d'une table de reference (petite : lue en entier).
                var valeurs = string.Join(", ", gardees.Select((x, i) => $"({i}, CONVERT(nvarchar(max), {Ddl.Q(x.Colonne.Nom)}))"));
                await using var l = await src.LireAsync(
                    $"SELECT p.i, SUM(CASE WHEN p.v LIKE N'%[A-Za-z]%' THEN 1 ELSE 0 END), SUM(CASE WHEN {CiteUnNom("p.v")} THEN 1 ELSE 0 END) " +
                    $"FROM {t.Complet} WITH (NOLOCK) CROSS APPLY (VALUES {valeurs}) p(i, v) GROUP BY p.i", ct);
                while (await l.ReadAsync(ct))
                {
                    var x = gardees[l.GetInt32(0)];
                    m.Libelles.Add(new MesureLibelle($"{t.Libelle}.{x.Colonne.Nom}", x.Regle.Origine, l.GetInt32(1), l.GetInt32(2), true));
                }
                continue;
            }

            // 1. Les recopies, dans une table de personnes.
            var noms = textes.Where(x => x.Regle.Anonymise && x.Regle.Traitement != Traitement.Vider && CatalogueRegles.NommeUnePersonne(x.Colonne.Nom)).ToList();
            var candidates = gardees.Where(x => !CatalogueRegles.EstUnCode(x.Colonne.Nom)).ToList();
            if (noms.Count == 0 || candidates.Count == 0 || !textes.Any(x => x.Regle.Anonymise && CatalogueRegles.DecritUnePersonne(x.Colonne.Nom))) continue;
            var paires = candidates.SelectMany((k, i) => noms.Select((a, j) => (i, j))).ToList();
            var champs = string.Join(", ", candidates.Select((x, i) => $"{Norme(x.Colonne)} AS k{i}").Concat(noms.Select((x, j) => $"{Norme(x.Colonne)} AS a{j}")));
            var remplie = string.Join(" OR ", candidates.Select(x => $"{Ddl.Q(x.Colonne.Nom)} LIKE N'%[A-Za-z]%'"));
            var lignes = string.Join(", ", paires.Select((p, n) => $"({n}, e.k{p.i}, e.a{p.j})").Prepend("(-1, NULL, NULL)"));
            var n = volumes.GetValueOrDefault(t.Id);
            var parPages = $"{t.Complet} TABLESAMPLE SYSTEM ({Math.Min(100.0, Math.Max(0.001, 100.0 * 50 * echantillon / Math.Max(1, n))).ToString("0.###", CultureInfo.InvariantCulture)} PERCENT) WITH (NOLOCK)";
            var entiere = $"{t.Complet} WITH (NOLOCK)";
            // fix-ok: sonde RIG_DEV du 2026-12-01 -- 200 lignes au hasard donnaient des parts instables sur les colonnes peu remplies
            // (NTXDSS_SIGLE 1 sur 7 = 14 %, BDCRCX_SIGLE 2 sur 20) : la table est lue EN ENTIER (par pages au-dela de GrandeTable),
            // et une valeur recopiee compte une fois (VGIDS_ORIGINE recopie 1 991 fois le meme nom de traitement, pas une personne).
            var (lues, mesures) = await RecopiesAsync(n <= GrandeTable ? entiere : parPages);
            var toutes = n <= GrandeTable;
            if (!toutes && lues < echantillon) { (lues, mesures) = await RecopiesAsync(entiere); toutes = true; }
            // Par colonne gardee, le nom qu'elle recopie le plus.
            foreach (var g in mesures.GroupBy(x => paires[x.Paire].i))
            {
                var (paire, remplies, recopies, distinctes) = g.OrderByDescending(x => x.Remplies == 0 ? 0 : (double)x.Recopies / x.Remplies).ThenByDescending(x => x.Distinctes).First();
                var (k, a) = (candidates[paires[paire].i], noms[paires[paire].j]);
                m.Recopies.Add(new MesureRecopie($"{t.Libelle}.{k.Colonne.Nom}", a.Colonne.Nom, k.Regle.Origine, remplies, recopies, distinctes, toutes));
            }

            // Les lignes remplies de « source » : (lignes lues, puis par paire : lignes ou la colonne gardee a des lettres, lignes ou
            // elle recopie le nom, valeurs distinctes recopiees).
            async Task<(int Lues, List<(int Paire, int Remplies, int Recopies, int Distinctes)> Mesures)> RecopiesAsync(string source)
            {
                const string Recopie = "p.k LIKE N'%[A-Za-z]%' AND (p.k = p.a OR (LEN(p.k) >= 4 AND LEFT(p.a, LEN(p.k)) = p.k))";
                var liste = new List<(int, int, int, int)>();
                var total = 0;
                await using var l = await src.LireAsync(
                    $"SELECT p.n, COUNT(*), SUM(CASE WHEN p.k LIKE N'%[A-Za-z]%' THEN 1 ELSE 0 END), SUM(CASE WHEN {Recopie} THEN 1 ELSE 0 END), " +
                    $"COUNT(DISTINCT CASE WHEN {Recopie} THEN p.k END) " +
                    $"FROM (SELECT {champs} FROM {source} WHERE {remplie}) e CROSS APPLY (VALUES {lignes}) p(n, k, a) GROUP BY p.n", ct);
                while (await l.ReadAsync(ct))
                {
                    if (l.GetInt32(0) < 0) { total = l.GetInt32(1); continue; }
                    liste.Add((l.GetInt32(0), l.GetInt32(2), l.GetInt32(3), l.GetInt32(4)));
                }
                return (total, liste);
            }
        }
        return m;
    }

    /// <summary>L'expression SQL vraie quand <paramref name="expr"/> (texte) cite une personne apres un titre
    /// (CatalogueRegles.TitresDeNom suivi d'une ou deux espaces et d'une majuscule) : la regle de CatalogueRegles.NomsCites, en SQL.</summary>
    internal static string CiteUnNom(string expr)
    {
        var majuscule = "[" + CatalogueRegles.MajusculesDeNom + "]";
        var v = $"(N' ' + {expr}) COLLATE Latin1_General_BIN2";
        return "(" + string.Join(" OR ", CatalogueRegles.TitresDeNom.SelectMany(t => new[]
        {
            $"{v} LIKE N'%[^A-Za-z0-9]{t} {majuscule}%'", $"{v} LIKE N'%[^A-Za-z0-9]{t}  {majuscule}%'",
        })) + ")";
    }

    private static string Decoupe(string expr) => Separateurs.Aggregate(expr, (e, c) => $"REPLACE({e}, NCHAR({(int)c}), N' ')");

    /// <summary>(cle primaire, rang de la colonne ou nom de l'attribut, genre, empreinte).</summary>
    private readonly record struct Empreinte(string Cle, string Rang, int Genre, UInt128 Valeur);

    /// <summary>Les empreintes rendues par la source : elle ne rend QUE des cles, des rangs ou noms
    /// d'attributs et des empreintes de 32 octets -- tout autre contenu est compte « AUTRE » et ecarte.</summary>
    private static async Task<List<Empreinte>> EmpreintesSource(PorteSource src, ResultatControle r, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var liste = new List<Empreinte>();
        await using var l = await src.LireAsync(sql, ct, p);
        while (await l.ReadAsync(ct))
        {
            if (l.IsDBNull(3)) continue;
            if (l.GetValue(3) is not byte[] { Length: 32 } h || l.GetValue(2) is not int g)
            {
                r.GenresLusSource.Add("AUTRE");
                continue;
            }
            r.GenresLusSource.Add("cle primaire");
            r.GenresLusSource.Add("empreinte");
            if (g == 1) r.EchantillonValeurs++;
            if (g == 2) r.EchantillonMots++;
            liste.Add(new Empreinte(l.GetString(0), l.GetString(1), g, Cle(h)));
        }
        return liste;
    }

    /// <summary>Un document tire dans la source : sa cle (null : table sans cle primaire d'une colonne), sa signature, son empreinte.</summary>
    private readonly record struct DocumentTire(string? Cle, SignatureDocument Signature, UInt128 Empreinte);

    /// <summary>Les documents rendus par la source : une cle, une signature (format et taille) et une empreinte de 32 octets --
    /// tout autre contenu est compte « AUTRE » et ecarte.</summary>
    private static async Task<List<DocumentTire>> DocumentsSource(PorteSource src, ResultatControle r, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var liste = new List<DocumentTire>();
        await using var l = await src.LireAsync(sql, ct, p);
        while (await l.ReadAsync(ct))
        {
            if (l.GetValue(2) is not byte[] { Length: 32 } h || !SignatureDocument.TryLire(l.GetValue(1) as string, out var s))
            {
                r.GenresLusSource.Add("AUTRE");
                continue;
            }
            if (!l.IsDBNull(0)) r.GenresLusSource.Add("cle primaire");
            r.GenresLusSource.Add("format et taille");
            r.GenresLusSource.Add("empreinte");
            liste.Add(new DocumentTire(l.IsDBNull(0) ? null : l.GetString(0), s, Cle(h)));
        }
        return liste;
    }

    /// <summary>L'empreinte que calculerait HASHBYTES('SHA2_256', CONVERT(varbinary(max), @sel) + document), ici, sur un document
    /// fabrique sur ce poste.</summary>
    private static UInt128 EmpreinteLocale(byte[] sel, byte[] document)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(sel);
        h.AppendData(document);
        return Cle(h.GetHashAndReset());
    }

    private static async Task<HashSet<Empreinte>> EmpreintesCopie(SqlConnection copie, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var ensemble = new HashSet<Empreinte>();
        await using var cmd = new SqlCommand(sql, copie) { CommandTimeout = 0 };
        cmd.Parameters.AddRange(p);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            if (!l.IsDBNull(3)) ensemble.Add(new Empreinte(l.GetString(0), l.GetString(1), l.GetInt32(2), Cle((byte[])l[3])));
        return ensemble;
    }

    /// <summary>Une empreinte de la source retrouvee A LA MEME PLACE dans la copie = une valeur restee en clair.
    /// <paramref name="ou"/> nomme la colonne (null : valeur gardee exprès, ne compte pas).</summary>
    private static void Compter(List<Empreinte> source, HashSet<Empreinte> copie, Func<string, int, string?> ou, ResultatControle r, Dictionary<string, int> fuites)
    {
        foreach (var e in source.Where(copie.Contains))
            if (ou(e.Rang, e.Genre) is { } nom) fuites[nom] = fuites.GetValueOrDefault(nom) + 1;
    }

    private static UInt128 Cle(byte[] h) => new(BitConverter.ToUInt64(h, 0), BitConverter.ToUInt64(h, 8));

    private static async Task<object?> Scalaire(SqlConnection cn, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        var v = await cmd.ExecuteScalarAsync(ct);
        return v is DBNull ? null : v;
    }

    /// <summary>Une colonne en texte, de la meme facon des deux cotes (dates au format ODBC, binaires en hexadecimal).</summary>
    private static string Texte(string colonne, string type) => type switch
    {
        "datetime" or "datetime2" or "smalldatetime" or "date" or "time" or "datetimeoffset" => $"CONVERT(nvarchar(40), {Ddl.Q(colonne)}, 121)",
        "binary" or "varbinary" => $"CONVERT(nvarchar(max), {Ddl.Q(colonne)}, 2)",
        "float" or "real" => $"CONVERT(nvarchar(60), {Ddl.Q(colonne)}, 3)",
        "money" or "smallmoney" => $"CONVERT(nvarchar(40), {Ddl.Q(colonne)}, 2)",
        _ => $"CONVERT(nvarchar(max), {Ddl.Q(colonne)})",
    };
}
