using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Courriels;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>Un geste sur un modele de courrier refuse : le statut de la reponse et le motif montre a l'agent.</summary>
public sealed class RefusModeleCourrier(int statut, string motif) : Exception(motif)
{
    public int Statut { get; } = statut;
}

/// <summary>
/// LES MODELES DE COURRIERS MODIFIES DANS L'APPLICATION, sans Word (ecran « Modèles de courriers », conv-3072, 22/12/2026).
///
/// Le modele reste ce que RIG v2 en a fait : une page web ecrite par Word, avec ses champs « [ult] », ses balises « (VilleMin) » et ses passages
/// repetes « {~ etape ~ {¤ operation ¤ … ¤} ~} » (<see cref="MoteurModelesHtml"/>, qui la remplit). L'ecran modifie CE texte, sans le traduire dans un
/// autre format : ce que l'agent ne touche pas garde ses styles, ses tableaux et ses images, et les 897 modeles lisibles s'ouvrent tous.
///
/// CREER UN COURRIER : <see cref="CourriersNeufs"/>.
///
/// CE QUI S'ENREGISTRE : une version par enregistrement (edi.VersionModele, EDI-075), jamais modifiee ni supprimee ; la version 1 est le modele repris de
/// RIG v2, qui reste dans v2.GED_RIG. La V3 fabrique ses courriers avec la derniere (<see cref="MoteurModelesHtml.ModeleAsync"/>) ; RIG v2, pendant la
/// beta, garde le sien.
///
/// LES PASSAGES COMMUNS : un paragraphe qu'un autre modele porte au meme texte (<see cref="Cle"/> : balises et blancs a part). A l'enregistrement, l'agent
/// choisit de le changer partout : chaque modele touche recoit sa propre version, qu'on peut retablir seule. Tout tient dans une transaction.
/// </summary>
public sealed partial class ModelesCourriers
{
    /// <summary>La famille du journal des gestes (Base/migrations/EDI-075_versions-modeles.sql).</summary>
    public const string Famille = "modele-courrier";

    /// <summary>Le plus gros des 897 modeles de RIG_DEV fait 188 Ko, la mediane 37 Ko (22/12/2026) : au-dela de 2 Mo, ce n'est plus un courrier.</summary>
    private const int TailleMax = 2 * 1024 * 1024;

    /// <summary>Les dossiers proposes pour remplir la lettre et l'essayer.</summary>
    public const int DossiersMax = 10;

    // --- Le texte d'un modele ---------------------------------------------------------------------------------------

    [GeneratedRegex(@"<body\b(?:[^>""']|""[^""]*""|'[^']*')*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Ouverture();
    [GeneratedRegex(@"<style\b[^>]*>(.*?)</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)] private static partial Regex Style();
    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant)] private static partial Regex Commentaire();
    [GeneratedRegex(@"<p(?=[\s>])(?:[^>""']|""[^""]*""|'[^']*')*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex OuvreParagraphe();
    [GeneratedRegex(@"<(?:[^>""']|""[^""]*""|'[^']*')*>", RegexOptions.CultureInvariant)] private static partial Regex Balise();
    [GeneratedRegex(@"<br\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex RetourLigne();
    [GeneratedRegex(@"^<(/?)(?:span|font)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex DeStyle();
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)] private static partial Regex Blancs();
    [GeneratedRegex(@"\{~[^~]*~|\{¤[^¤]*¤|~\}|¤\}|\[[^\]<>]+\]|%%\w+%%", RegexOptions.CultureInvariant)] private static partial Regex Champ();
    [GeneratedRegex(@"\{~|~\}|\{¤|¤\}", RegexOptions.CultureInvariant)] private static partial Regex Repere();
    [GeneratedRegex(@"\{#\s*(\d{1,3})\s*,([^#<>]*)#\}", RegexOptions.CultureInvariant)] private static partial Regex CodeCarre();

    /// <summary>Un modele coupe autour du contenu de sa balise body.</summary>
    public sealed record Coupe(string Avant, string Corps, string Apres);

    public static Coupe Couper(string texte)
    {
        var o = Ouverture().Match(texte);
        if (!o.Success) return new Coupe("", texte, "");
        var debut = o.Index + o.Length;
        var fin = texte.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        if (fin < debut) fin = texte.Length;
        return new Coupe(texte[..debut], texte[debut..fin], texte[fin..]);
    }

    /// <summary>Les styles d'un modele (ses balises style), sans les commentaires HTML qui les entourent.</summary>
    public static string Styles(string texte)
        => string.Join("\n", Style().Matches(Couper(texte).Avant).Select(m => m.Groups[1].Value.Replace("<!--", "", StringComparison.Ordinal).Replace("-->", "", StringComparison.Ordinal)));

    /// <summary>Un paragraphe du corps : la place de son CONTENU (entre sa balise ouvrante et sa fermante).</summary>
    public readonly record struct Paragraphe(int Debut, int Fin);

    /// <summary>Les paragraphes d'un corps, dans l'ordre ou le navigateur les lit (l'ecran les numerote de meme : querySelectorAll('p')) ; ceux des
    /// commentaires (le dessin VML d'une zone de texte) n'en sont pas.</summary>
    public static List<Paragraphe> Paragraphes(string corps)
    {
        var lu = Commentaire().Replace(corps, m => new string(' ', m.Length));
        var liste = new List<Paragraphe>();
        for (var m = OuvreParagraphe().Match(lu); m.Success; m = m.NextMatch())
        {
            var debut = m.Index + m.Length;
            var fin = lu.IndexOf("</p>", debut, StringComparison.OrdinalIgnoreCase);
            var suivant = OuvreParagraphe().Match(lu, debut);
            if (fin < 0 || (suivant.Success && suivant.Index < fin)) fin = suivant.Success ? suivant.Index : lu.Length;
            liste.Add(new Paragraphe(debut, fin));
        }
        return liste;
    }

    /// <summary>Le texte d'un morceau de modele, tel qu'on le compare : sans balises ni commentaires, entites decodees, blancs reduits a un.</summary>
    public static string Texte(string html)
    {
        var s = Commentaire().Replace(html, "");
        s = RetourLigne().Replace(s, " ");
        // « &#151; » : le navigateur lit les codes 128 a 159 comme l'encodage des modeles (un tiret long) ; HtmlDecode en fait un caractere de controle.
        s = string.Concat(WebUtility.HtmlDecode(Balise().Replace(s, "")).Select(x => x is >= '\u0080' and <= '\u009F' ? MoteurModelesHtml.Ansi.GetString([(byte)x]) : x.ToString()));
        return Blancs().Replace(s, " ").Trim();
    }

    /// <summary>La cle d'un paragraphe commun : son texte sans aucun blanc et aux apostrophes droites (« développée ] ¤} » et « développée]¤} » sont le meme
    /// passage), s'il en dit assez (au moins 24 lettres hors des champs) ; null sinon (« Madame, Monsieur, », une ligne vide, un champ seul se repetent sans
    /// etre un passage a tenir en commun).</summary>
    public static string? Cle(string html)
    {
        var texte = Texte(html);
        return Champ().Replace(texte, "").Count(char.IsLetter) >= 24 ? texte.Replace(" ", "", StringComparison.Ordinal).Replace('’', '\'') : null;
    }

    /// <summary>Un paragraphe commun change dans une autre lettre y garde la police et le corps de CETTE lettre : les balises de style (span, font) du nouveau
    /// contenu tombent, celles qui ouvrent le premier texte du paragraphe remplace l'entourent ; gras, italique, souligne, retours, champs et tabulations
    /// restent ceux que l'agent a ecrits.</summary>
    public static string Habiller(string remplace, string neuf)
    {
        var ouvertes = new List<string>();
        var position = 0;
        foreach (Match b in Balise().Matches(Commentaire().Replace(remplace, m => new string(' ', m.Length))))
        {
            var texte = Champ().Replace(WebUtility.HtmlDecode(remplace[position..b.Index]), "");
            if (texte.Any(char.IsLetter)) break;
            position = b.Index + b.Length;
            if (DeStyle().Match(b.Value) is not { Success: true } m2) continue;
            if (m2.Groups[1].Length == 0) ouvertes.Add(b.Value);
            else if (ouvertes.Count > 0) ouvertes.RemoveAt(ouvertes.Count - 1);
        }
        // Les balises de style du nouveau contenu : ouvrante et fermante ensemble ; une tabulation de Word (mso-tab-count) garde les siennes.
        var gardees = new Stack<bool>();
        var nu = Balise().Replace(neuf, b =>
        {
            if (DeStyle().Match(b.Value) is not { Success: true } m2) return b.Value;
            if (m2.Groups[1].Length > 0) return gardees.Count > 0 && gardees.Pop() ? b.Value : "";
            var garder = b.Value.Contains("mso-tab-count", StringComparison.OrdinalIgnoreCase);
            gardees.Push(garder);
            return garder ? b.Value : "";
        });
        return string.Concat(ouvertes) + nu + string.Concat(ouvertes.AsEnumerable().Reverse().Select(o => o.StartsWith("<font", StringComparison.OrdinalIgnoreCase) ? "</font>" : "</span>"));
    }

    /// <summary>Les passages repetes sont-ils entiers et bien emboites ? « {~ … ~} » autour de « {¤ … ¤} », comme la fusion les coupe
    /// (FusionRig.fusionner : une etape ou une operation ouverte sans sa fin avale la suite de la lettre).</summary>
    public static bool ReperesEntiers(string corps)
    {
        bool etape = false, operation = false;
        foreach (Match m in Repere().Matches(Balise().Replace(Commentaire().Replace(corps, ""), "")))
        {
            switch (m.Value)
            {
                case "{~" when !etape: etape = true; break;
                case "~}" when etape && !operation: etape = false; break;
                case "{¤" when etape && !operation: operation = true; break;
                case "¤}" when operation: operation = false; break;
                default: return false;
            }
        }
        return !etape && !operation;
    }

    /// <summary>Le texte dans l'encodage des modeles (windows-1252) : un caractere hors de cette page devient son entite (« → » : &amp;#8594;), que Word et
    /// l'ecran lisent pareil ; ecrit tel quel, il deviendrait « ? » a la fabrication.</summary>
    public static string EnAnsi(string texte)
    {
        if (texte.All(c => c < 128)) return texte;
        var sb = new StringBuilder(texte.Length + 64);
        foreach (var r in texte.EnumerateRunes())
        {
            if (r.Value < 128 || (r.IsBmp && EstAnsi((char)r.Value))) sb.Append(r.ToString());
            else sb.Append("&#").Append(r.Value.ToString(CultureInfo.InvariantCulture)).Append(';');
        }
        return sb.ToString();
    }

    private static readonly ConcurrentDictionary<char, bool> Connus = new();
    private static bool EstAnsi(char c) => Connus.GetOrAdd(c, x => MoteurModelesHtml.Ansi.GetString(MoteurModelesHtml.Ansi.GetBytes([x])) == x.ToString());

    // --- La lecture -------------------------------------------------------------------------------------------------

    public static async Task<ModeleCourrierResume[]> ListerAsync(SqlConnection cn, CancellationToken ct)
    {
        var versions = new Dictionary<string, (int Numero, DateTime Le)>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT CodeMaquette, MAX(Numero), MAX(EnregistreLe) FROM edi.VersionModele GROUP BY CodeMaquette", cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) versions[r.GetString(0)] = (r.GetInt32(1), r.GetDateTime(2));
        var editions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT DMNED_CODE_MAQUETTE, COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_PROCESSUS = @p GROUP BY DMNED_CODE_MAQUETTE", cn))
        {
            cmd.Parameters.Add("@p", SqlDbType.VarChar, 40).Value = CourriersNeufs.Processus;
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) if (!r.IsDBNull(0)) editions[r.GetString(0).Trim()] = r.GetInt32(1);
        }
        // Ceux que le greffe a crees d'abord : il vient les ecrire, et les 896 autres se cherchent.
        return [.. (await CourriersNeufs.ListerAsync(cn, null, null, ct)).OrderBy(n => n.Retire)
                       .Select(n => new ModeleCourrierResume(n.Code, n.Libelle, editions.GetValueOrDefault(n.Code), versions.TryGetValue(n.Code, out var v) ? v.Numero : MoteurModelesHtml.Origine,
                                                             versions.TryGetValue(n.Code, out var w) ? w.Le : n.CreeLe, n.Entite, n.Retire)),
                .. (await MoteurModelesHtml.ListerAsync(cn, ct)).Select(m => versions.TryGetValue(m.Code, out var v)
                       ? new ModeleCourrierResume(m.Code, m.Libelle, m.Editions, v.Numero, v.Le)
                       : new ModeleCourrierResume(m.Code, m.Libelle, m.Editions, MoteurModelesHtml.Origine, null))];
    }

    /// <summary>Un modele ouvert, a sa version <paramref name="version"/> (null : la derniere) ; null s'il est inconnu.</summary>
    public static async Task<ModeleDeCourrier?> OuvrirAsync(SqlConnection cn, string code, int? version, bool peutModifier, CancellationToken ct)
    {
        code = code.Trim();
        if (await MoteurModelesHtml.ModeleAsync(cn, code, ct, version) is not { } m) return null;
        var neuf = await CourriersNeufs.LireAsync(cn, code, ct);
        var versions = await VersionsAsync(cn, code, neuf, ct);
        var libelle = (await MoteurModelesHtml.LibelleAsync(cn, code, ct)) ?? code;
        var elements = await MoteurModelesHtml.ElementsAsync(cn, ct);
        var coupe = Couper(m.Corps);
        return new ModeleDeCourrier(code, libelle, Styles(m.Corps), ReglesCourriels.Assainir(coupe.Corps), version ?? versions[^1].Numero, versions[^1].Numero, [.. versions],
            Images(m, [m.Corps, m.Entete ?? ""]), [.. elements.Values.Where(e => EstImage(e.NomFichier)).Select(e => new ImageCourrier(e.Reference, Adresse(e.NomFichier, e.Octets)))],
            [.. await DossiersAsync(cn, code, neuf, ct)], peutModifier, neuf?.Entite, neuf?.Retire ?? false);
    }

    private static async Task<List<VersionModeleCourrier>> VersionsAsync(SqlConnection cn, string code, CourriersNeufs.Neuf? neuf, CancellationToken ct)
    {
        var versions = new List<VersionModeleCourrier>
        {
            neuf is null ? new(MoteurModelesHtml.Origine, "Modèle d'origine", null, "le texte de départ, repris tel quel")
                         : new(MoteurModelesHtml.Origine, neuf.Auteur, neuf.CreeLe, neuf.CodeOrigine is { } o ? $"courrier créé en copiant « {o} »" : "courrier créé depuis une page blanche"),
        };
        await using var cmd = new SqlCommand("""
            SELECT v.Numero, LTRIM(RTRIM(ISNULL(c.Prenom, N'') + N' ' + ISNULL(c.Nom, N''))), v.EnregistreLe, v.Resume
            FROM edi.VersionModele AS v JOIN soc.Compte AS c ON c.Id = v.IdCompte WHERE v.CodeMaquette = @c ORDER BY v.Numero
            """, cn);
        cmd.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = code;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) versions.Add(new VersionModeleCourrier(r.GetInt32(0), r.GetString(1), r.GetDateTime(2), r.GetString(3)));
        return versions;
    }

    /// <summary>De vraies editions du modele, dont les donnees se lisent (gardees en GED par RIG v2, sinon extraites par la V3 : celles-ci sont essayees,
    /// une affaire absente de la base n'en rend pas). Un courrier cree dans l'application se remplit aussi avec les derniers dossiers de son genre.</summary>
    private static async Task<List<DossierCourrier>> DossiersAsync(SqlConnection cn, string code, CourriersNeufs.Neuf? neuf, CancellationToken ct)
    {
        var dossiers = new List<DossierCourrier>();
        foreach (var (id, destinataire, demande, le, garde) in await MoteurModelesHtml.EditionsDuModeleAsync(cn, code, DossiersMax * 3, ct))
        {
            if (dossiers.Count == DossiersMax) break;
            if (!garde && (await MoteurModelesHtml.EditionAsync(cn, id, ct) is not { } e || await MoteurModelesHtml.DonneesAsync(cn, e, ct) is null)) continue;
            var nom = destinataire.Split(['\r', '\n', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            dossiers.Add(new DossierCourrier(DossierCourrier.PrefixeEdition + id.ToString(CultureInfo.InvariantCulture), nom ?? "sans destinataire", demande, le));
        }
        if (neuf is not null && dossiers.Count < DossiersMax) dossiers.AddRange(await CourriersNeufs.ProposerAsync(cn, neuf.Entite, null, DossiersMax - dossiers.Count, ct));
        return dossiers;
    }

    // --- Le remplissage ---------------------------------------------------------------------------------------------

    /// <summary>Le modele, avec le corps que l'agent est en train d'ecrire, rempli avec chaque dossier demande ; sans dossier : une lettre dont les
    /// champs gardent leur nom, a l'heure du greffe (<paramref name="maintenant"/>). Le corps recu n'est enregistre nulle part.</summary>
    public static async Task<LettreRemplie[]> RemplirAsync(SqlConnection cn, DemandeRemplissage d, DateTime maintenant, CancellationToken ct)
    {
        var code = d.Code.Trim();
        if (await MoteurModelesHtml.ModeleAsync(cn, code, ct) is not { } m)
            throw new RefusModeleCourrier(StatusCodes.Status404NotFound, $"Le modèle « {code} » n'est pas dans la base du greffe.");
        if (d.Corps is { } corps)
        {
            if (corps.Length > TailleMax) throw TropGros();
            var c = Couper(m.Corps);
            m = m with { Corps = c.Avant + ReglesCourriels.Assainir(corps) + c.Apres };
        }
        if (d.Dossiers.Length == 0)
        {
            var greffe = new MoteurModelesHtml.Contexte(await MoteurModelesHtml.GreffeAsync(cn, ct),
                new Dictionary<string, string> { ["ADRESSE_POSTALE_DESTINATAIRE"] = "[adresse du destinataire]", ["DESIGNATION_DESTINATAIRE"] = "[destinataire]" },
                await MoteurModelesHtml.ElementsAsync(cn, ct), null, false, maintenant);
            return [Lettre("", m, MoteurModelesHtml.SansDossier(m, greffe), [])];
        }
        var lettres = new List<LettreRemplie>();
        MoteurModelesHtml.Contexte? commun = null;
        var neuf = await CourriersNeufs.LireAsync(cn, code, ct);
        foreach (var cle in d.Dossiers.Distinct(StringComparer.Ordinal).Take(DossiersMax))
        {
            if (await EditionAsync(cn, cle, neuf, maintenant, ct) is not { } e || !string.Equals(e.Maquette, code, StringComparison.OrdinalIgnoreCase))
            {
                lettres.Add(new LettreRemplie(cle, "Ce dossier n'a pas de courrier de ce modèle.", "", null, [], []));
                continue;
            }
            if (await MoteurModelesHtml.DonneesAsync(cn, e, ct) is not { } flux)
            {
                lettres.Add(new LettreRemplie(cle, "Les données de ce dossier ne sont plus dans la base.", "", null, [], []));
                continue;
            }
            // A la date du courrier, comme RIG v2 l'a ecrit : « (Date) » d'un vrai dossier n'est pas celle d'aujourd'hui.
            commun = await MoteurModelesHtml.ContexteAsync(cn, e, MoteurModelesHtml.DateDuCourrier(e), ct, commun);
            lettres.Add(Lettre(cle, m, MoteurModelesHtml.Remplir(m, flux, commun), Champs(flux)));
        }
        return [.. lettres];
    }

    /// <summary>L'edition que designe une cle : un courrier deja demande, ou celui qu'on ecrirait depuis ce dossier (un courrier cree dans l'application).</summary>
    private static async Task<MoteurModelesHtml.Edition?> EditionAsync(SqlConnection cn, string cle, CourriersNeufs.Neuf? neuf, DateTime maintenant, CancellationToken ct)
    {
        if (cle.Length < 2 || !int.TryParse(cle.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
        return cle[..1] switch
        {
            DossierCourrier.PrefixeEdition => await MoteurModelesHtml.EditionAsync(cn, id, ct),
            DossierCourrier.PrefixeDossier when neuf is not null => await CourriersNeufs.EditionDuDossierAsync(cn, neuf, id, maintenant, ct),
            _ => null,
        };
    }

    private static LettreRemplie Lettre(string dossier, MoteurModelesHtml.Modele m, (string Corps, string? Entete, List<MoteurModelesHtml.Fichier> Fichiers) f, ChampDossier[] champs)
    {
        // Les images du modele suivent l'ouverture (ModeleDeCourrier.Images) ; ici, celles que la fusion a posees (logo, sceau).
        var duModele = m.Fichiers.Select(x => x.Nom).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new LettreRemplie(dossier, null, CodesCarres(ReglesCourriels.Assainir(Couper(f.Corps).Corps)),
            f.Entete is null ? null : CodesCarres(ReglesCourriels.Assainir(Couper(f.Entete).Corps)),
            [.. f.Fichiers.Where(x => !duModele.Contains(x.Nom) && EstImage(x.Nom)).Select(x => new ImageCourrier(x.Nom, Adresse(x.Nom, x.Octets)))], champs);
    }

    /// <summary>Les codes « {# hauteur, texte #} » dessines (DataMatrix, FusionPartage.FusionDataMatrix de RIG v2 : la hauteur est en pixels, le code a sa
    /// marge blanche). Un code sans texte pour ce dossier ne laisse rien.</summary>
    private static string CodesCarres(string html) => CodeCarre().Replace(html, m =>
    {
        var texte = m.Groups[2].Value.Trim();
        return texte.Length == 0 ? " " : $"<img border=\"0\" height=\"{m.Groups[1].Value}\" width=\"{m.Groups[1].Value}\" alt=\"{WebUtility.HtmlEncode(texte)}\" " +
            $"src=\"data:image/png;base64,{Convert.ToBase64String(DataMatrix.Png(WebUtility.HtmlDecode(texte)))}\">";
    });

    /// <summary>Les donnees d'un dossier que l'agent peut poser dans la lettre : une par (etape, operation, ult), sa premiere valeur.</summary>
    private static ChampDossier[] Champs(XmlDocument flux)
    {
        static string L(XmlNode n) => (n.Attributes?["LIBELLE"]?.Value ?? "").Trim();
        var vus = new HashSet<(string, string, string)>();
        var champs = new List<ChampDossier>();
        foreach (XmlNode etape in flux.DocumentElement?.ChildNodes.Cast<XmlNode>() ?? [])
            foreach (XmlNode operation in etape.ChildNodes)
                foreach (XmlNode ult in operation.ChildNodes)
                    if (L(ult).Length > 0 && vus.Add((L(etape), L(operation), L(ult))) && champs.Count < 600)
                        champs.Add(new ChampDossier(L(etape), L(operation), L(ult), ult.Attributes?["VALEUR"]?.Value ?? ""));
        return [.. champs];
    }

    /// <summary>Les images du modele que ses textes citent.</summary>
    private static ImageCourrier[] Images(MoteurModelesHtml.Modele m, string[] textes)
        => [.. m.Fichiers.Where(f => EstImage(f.Nom) && textes.Any(t => t.Contains(f.Nom, StringComparison.OrdinalIgnoreCase)))
                         .Select(f => new ImageCourrier(f.Nom, Adresse(f.Nom, f.Octets)))];

    private static bool EstImage(string nom) => Path.GetExtension(nom).ToLowerInvariant() is ".gif" or ".png" or ".jpg" or ".jpeg" or ".bmp";

    private static string Adresse(string nom, byte[] octets) => $"data:{MoteurModelesHtml.TypeMime(nom)};base64,{Convert.ToBase64String(octets)}";

    // --- Les passages communs ---------------------------------------------------------------------------------------

    /// <summary>Les passages d'une base : les cles des paragraphes de chaque modele (<c>ParModele</c>), et les modeles de chaque cle qu'au moins deux portent
    /// (<c>Modeles</c>). <c>Nombre</c> et <c>Derniere</c> : le nombre de modeles et la derniere version enregistree quand il a ete lu.</summary>
    private sealed record Index(int Nombre, int Derniere, IReadOnlyDictionary<string, string[]> ParModele, IReadOnlyDictionary<string, string[]> Modeles);

    private readonly ConcurrentDictionary<string, Index> _index = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _lecture = new(1, 1);

    /// <summary>L'index des passages d'une base. Tous les modeles sont lus une fois (4 s pour 896, 22/12/2026) ; ensuite, seuls ceux qui ont recu une version
    /// depuis.</summary>
    private async Task<Index> IndexAsync(SqlConnection cn, CancellationToken ct)
    {
        var bdd = cn.DataSource + "/" + cn.Database;
        await _lecture.WaitAsync(ct);
        try
        {
            var nombre = await MoteurModelesHtml.NombreAsync(cn, ct);
            await using var cmd = new SqlCommand("SELECT ISNULL(MAX(Id), 0) FROM edi.VersionModele", cn);
            var derniere = (int)(await cmd.ExecuteScalarAsync(ct))!;
            _index.TryGetValue(bdd, out var garde);
            if (garde is not null && garde.Nombre == nombre && garde.Derniere == derniere) return garde;
            var parModele = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            if (garde is not null && garde.Nombre == nombre && garde.Derniere < derniere)
            {
                foreach (var (code, cles) in garde.ParModele) parModele[code] = cles;
                foreach (var code in await ChangesDepuisAsync(cn, garde.Derniere, ct))
                    if (await MoteurModelesHtml.ModeleAsync(cn, code, ct) is { } m) parModele[code] = Cles(m.Corps);
            }
            else
                await foreach (var (code, texte) in MoteurModelesHtml.CorpsDesModelesAsync(cn, ct)) parModele[code] = Cles(texte);
            var modeles = parModele.SelectMany(m => m.Value.Select(cle => (Cle: cle, Code: m.Key))).GroupBy(x => x.Cle, x => x.Code, StringComparer.Ordinal)
                .Select(g => (g.Key, Codes: g.ToArray())).Where(g => g.Codes.Length > 1).ToDictionary(g => g.Key, g => g.Codes, StringComparer.Ordinal);
            return _index[bdd] = new Index(nombre, derniere, parModele, modeles);
        }
        finally { _lecture.Release(); }
    }

    private static string[] Cles(string texte)
    {
        var corps = Couper(texte).Corps;
        return [.. Paragraphes(corps).Select(p => Cle(corps[p.Debut..p.Fin])).OfType<string>().Distinct(StringComparer.Ordinal)];
    }

    private static async Task<List<string>> ChangesDepuisAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT DISTINCT CodeMaquette FROM edi.VersionModele WHERE Id > @id", cn);
        cmd.Parameters.Add("@id", SqlDbType.Int).Value = id;
        var codes = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) codes.Add(r.GetString(0));
        return codes;
    }

    /// <summary>Les paragraphes du modele <paramref name="code"/> que d'autres modeles portent aussi.</summary>
    public async Task<PassageCommun[]> PassagesAsync(SqlConnection cn, string code, CancellationToken ct)
    {
        code = code.Trim();
        if (await MoteurModelesHtml.ModeleAsync(cn, code, ct) is not { } m) return [];
        var index = await IndexAsync(cn, ct);
        var corps = Couper(m.Corps).Corps;
        return [.. Paragraphes(corps).Select((p, i) => new PassageCommun(i, Cle(corps[p.Debut..p.Fin]) is { } cle && index.Modeles.TryGetValue(cle, out var l)
                ? l.Count(x => !string.Equals(x, code, StringComparison.OrdinalIgnoreCase)) : 0))
            .Where(p => p.Modeles > 0)];
    }

    // --- L'enregistrement -------------------------------------------------------------------------------------------

    /// <summary>Enregistre une version du modele, et, si l'agent l'a choisi, change ses paragraphes communs dans les autres modeles qui les portent : une
    /// version neuve chacun, tout ou rien.</summary>
    public async Task<VersionEnregistree> EnregistrerAsync(SqlConnection cn, Appelant moi, SaisieVersionModele s, DateTime maintenant, CancellationToken ct)
    {
        var code = (s.Code ?? "").Trim();
        if (await MoteurModelesHtml.ModeleAsync(cn, code, ct, s.Base) is not { } depart)
            throw new RefusModeleCourrier(StatusCodes.Status404NotFound, $"Le modèle « {code} » (version {s.Base}) n'est pas dans la base du greffe.");
        var coupe = Couper(depart.Corps);
        var corps = Controler(s.Corps, coupe.Corps);
        var texte = coupe.Avant + corps + coupe.Apres;
        if (texte == depart.Corps) throw new RefusModeleCourrier(StatusCodes.Status400BadRequest, "Rien n'a changé dans ce courrier : aucune version n'est enregistrée.");
        var resume = (s.Resume ?? "").Trim();
        if (resume.Length == 0) resume = "courrier modifié";
        if (resume.Length > 380) resume = resume[..380];

        // Les autres modeles : lus avant la transaction, leur version de depart revue dedans (Inserer).
        var autres = new List<(string Code, int Version, string Texte)>();
        var remplacements = Remplacements(coupe.Corps, s.Communs ?? []);
        if (remplacements.Count > 0)
        {
            var index = await IndexAsync(cn, ct);
            var codes = remplacements.Keys.SelectMany(k => index.Modeles.GetValueOrDefault(k, []))
                .Where(c => !string.Equals(c, code, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var autre in codes.Order(StringComparer.OrdinalIgnoreCase))
            {
                var version = await DerniereAsync(cn, null, autre, ct);
                if (await MoteurModelesHtml.ModeleAsync(cn, autre, ct, version) is not { } m) continue;
                if (Remplacer(m.Corps, remplacements) is { } neuf) autres.Add((autre, version, neuf));
            }
        }

        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var numero = await InsererAsync(cn, tx, moi, s.Ecran, code, s.Base, texte, resume, maintenant, ct);
        foreach (var (autre, version, neuf) in autres)
            await InsererAsync(cn, tx, moi, s.Ecran, autre, version, neuf, $"passage commun changé depuis « {code} »", maintenant, ct);
        await tx.CommitAsync(ct);
        return new VersionEnregistree(numero, [.. autres.Select(a => a.Code)]);
    }

    /// <summary>Le corps saisi, controle : sans contenu actif, dans l'encodage des modeles, ses passages repetes entiers (sauf un modele deja boiteux dans RIG
    /// v2, qui garde alors les siens).</summary>
    private static string Controler(string? saisi, string depart)
    {
        if (string.IsNullOrWhiteSpace(saisi)) throw new RefusModeleCourrier(StatusCodes.Status400BadRequest, "Le courrier est vide : il n'est pas enregistré.");
        if (saisi.Length > TailleMax) throw TropGros();
        var corps = EnAnsi(ReglesCourriels.Assainir(saisi));
        if (!ReperesEntiers(corps) && ReperesEntiers(depart))
            throw new RefusModeleCourrier(StatusCodes.Status400BadRequest,
                "Un passage rempli par le dossier a perdu son début ou sa fin : annulez la dernière suppression, puis enregistrez.");
        return corps;
    }

    private static RefusModeleCourrier TropGros() => new(StatusCodes.Status400BadRequest, "Le courrier est trop gros pour être enregistré (plus de 2 Mo).");

    /// <summary>Par cle de paragraphe commun (dans la version de depart), son nouveau contenu.</summary>
    private static Dictionary<string, string> Remplacements(string depart, PassageChange[] communs)
    {
        var paragraphes = Paragraphes(depart);
        var r = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in communs)
        {
            if (c.Paragraphe < 0 || c.Paragraphe >= paragraphes.Count) continue;
            var p = paragraphes[c.Paragraphe];
            var html = EnAnsi(ReglesCourriels.Assainir(c.Html));
            if (OuvreParagraphe().IsMatch(html) || !ReperesEntiers(html))
                throw new RefusModeleCourrier(StatusCodes.Status400BadRequest, "Un passage commun ne se change ailleurs que s'il tient en un seul paragraphe entier.");
            if (Cle(depart[p.Debut..p.Fin]) is { } cle) r[cle] = html;
        }
        return r;
    }

    /// <summary>Le modele dont chaque paragraphe commun a pris son nouveau contenu, dans son propre habit ; null s'il n'en porte aucun.</summary>
    private static string? Remplacer(string texte, Dictionary<string, string> remplacements)
    {
        var coupe = Couper(texte);
        var sb = new StringBuilder(coupe.Avant);
        var fait = 0;
        var position = 0;
        foreach (var p in Paragraphes(coupe.Corps))
        {
            var ancien = coupe.Corps[p.Debut..p.Fin];
            if (Cle(ancien) is not { } cle || !remplacements.TryGetValue(cle, out var html)) continue;
            sb.Append(coupe.Corps, position, p.Debut - position).Append(Habiller(ancien, html));
            position = p.Fin;
            fait++;
        }
        return fait == 0 ? null : sb.Append(coupe.Corps, position, coupe.Corps.Length - position).Append(coupe.Apres).ToString();
    }

    private static async Task<int> DerniereAsync(SqlConnection cn, SqlTransaction? tx, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"SELECT ISNULL(MAX(Numero), 1) FROM edi.VersionModele {(tx is null ? "" : "WITH (UPDLOCK, HOLDLOCK) ")}WHERE CodeMaquette = @c", cn, tx);
        cmd.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = code;
        return (int)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task<int> InsererAsync(SqlConnection cn, SqlTransaction tx, Appelant moi, string? ecran, string code, int depart, string texte, string resume,
                                                DateTime maintenant, CancellationToken ct)
    {
        var derniere = await DerniereAsync(cn, tx, code, ct);
        if (derniere != depart)
            throw new RefusModeleCourrier(StatusCodes.Status409Conflict,
                $"Le modèle « {code} » a été enregistré par quelqu'un d'autre entre-temps (version {derniere}) : rouvrez-le avant de le modifier.");
        var numero = derniere + 1;
        await using (var cmd = new SqlCommand("INSERT INTO edi.VersionModele (CodeMaquette, Numero, Corps, Resume, IdCompte, EnregistreLe) VALUES (@c, @n, @t, @r, @a, @d)", cn, tx))
        {
            cmd.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = code;
            cmd.Parameters.Add("@n", SqlDbType.Int).Value = numero;
            cmd.Parameters.Add("@t", SqlDbType.NVarChar, -1).Value = texte;
            cmd.Parameters.Add("@r", SqlDbType.NVarChar, 400).Value = resume;
            cmd.Parameters.Add("@a", SqlDbType.Int).Value = moi.Id;
            cmd.Parameters.Add("@d", SqlDbType.DateTime2).Value = maintenant;
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await JournalGestes.EcrireAsync(cn, tx, moi, ecran, Famille, $"le modèle de courrier {code}", code, "a modifie",
            new { version = depart }, new { version = numero, resume }, ct);
        return numero;
    }
}
