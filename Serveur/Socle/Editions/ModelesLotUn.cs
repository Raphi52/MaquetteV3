using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES EDITIONS « LOT 1 » DE RIG v2 (DMNED_TYPE_GENERATION = RIG_LOT_UN) que la V3 fabrique seule (lot 6 du plan-9ec7f16d, 23/12/2026) : les lettres de
/// reclamation des comptes annuels (ARECLAREJ_6_IMP, ARECLAREJ_7_IMP : 11 344 depuis 2025), leur lettre de retour (ARECLARET_8_IMP : 1 065) et le
/// bordereau d'une inscription (BORDACTE_1_IMP : 2 824). Ni Crystal ni service Word : le greffon RIG_LOT_UN du service d'edition
/// (RigEditionLot2\Generation\PlugIn_G_RIG_LOT_UN.cs) lance genererFichierDoc.exe, qui
///   1. fait rejouer le processus en lecture seule au moteur C++ (RigMoteurCPP\MoteurCPP.cs, GenererFichierDonneesMoteur) : ses valeurs vont dans un
///      fichier « .mot » (etape, operation, champ), jamais garde en GED ; la V3 les extrait de sa base (FluxReclamations.cs) ;
///   2. fusionne le modele du greffe (RigMetier\Edition\LigneEdition.cs, FusionnerDocument) : son .docx s'il existe (RigFusionLot1\ASPOSE\FusionDocx.cs),
///      sinon son .ht2 (RigFusionLot1\ProcessusEdition.cs, GenererDocumentLot1), dont la syntaxe « {~ etape ~ {¤ operation ¤ [champ] ¤} ~} » est celle
///      des modeles RIG .html : la V3 passe par <see cref="MoteurModelesHtml"/> et <see cref="FusionDocx"/>. Le modele est repris dans edi.ModeleLotUn
///      (EDI-106) : ces fichiers ne sont dans aucune base de RIG v2.
/// Ce que cette fusion a de propre : (Personnalisation) est l'observation de la demande d'edition (DMNED_OBSERVATION), (Sceau) l'image que designe
/// Demande.AddLigneEdition (reglages MAQUETTES_SIGNATURE_SEULE et MAQUETTES_SCEAU_ET_SIGNATURE, sinon celle du domaine de la demande).
/// Les images (logo, sceau, signature) sont celles d'ELEMENT_FUSION, deja dans la base : RIG v2 prend les fichiers du dossier d'edition du greffe.
/// </summary>
public static class ModelesLotUn
{
    public const string TypeGeneration = "RIG_LOT_UN";

    /// <summary>Les modeles que la V3 fabrique, et le processus de RIG v2 qui en extrait les donnees.</summary>
    public static readonly IReadOnlyDictionary<string, string> Processus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ARECLAREJ_6_IMP"] = "ARECLAREJ",
        ["ARECLAREJ_7_IMP"] = "ARECLAREJ",
        ["ARECLARET_8_IMP"] = "ARECLARET",
        ["BORDACTE_1_IMP"] = "BORDACTE",
        // Les documents d'une requisition (DocumentsRequisition.cs, lot 12 du plan-9ec7f16d).
        ["ACNF_1_IMP"] = "ACNF",
        ["EFORMA1_3_IMP"] = "EFORMA1",
        ["LDAS_1_IMP"] = "LDAS",
        ["CDAS_1_IMP"] = "CDAS",
        ["DASL_1_IMP"] = "DASL",
        ["7CNO_2_IMP"] = "7CNO",
        ["7CNO_3_IMP"] = "7CNO",
        ["7CNO_4_IMP"] = "7CNO",
        ["7CNO_5_IMP"] = "7CNO",
        ["CNIRC_1_IMP"] = "CNIRC",
    };

    /// <summary>Les modeles des editions a la demande (lot 24 du plan-9ec7f16d) et leur libelle dans RIG v2 (MODELE_LI_EDITION, MODELE_DOCUMENT) ; leurs donnees : FluxEditionsALaDemande.cs.
    /// RIG v2 les porte par une ligne d'edition (LIGNE_EDITION) seule ; la V3 pose en plus la demande d'edition qui la designe, pour « Visualiser » (EditionsALaDemande.PoserAsync).</summary>
    public static readonly IReadOnlyDictionary<string, string> ALaDemande = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["LCHRORC_1_IMP"] = "Registre chronologique",
        ["LCHRORC_3_IMP"] = "Registre des formalités certifié",
        ["CORRINT_1_IMP"] = "Registre des corrections internes",
        ["PDAS_1_IMP"] = "Registre des dépôts d'actes",
        ["PDCA_1_IMP"] = "Registre des dépôts de comptes",
        ["LRDADF_1_IMP"] = "Registre des arrivées des formalités",
        ["ABODCP_1_IMP"] = "Certificat de parution au Bodacc",
        ["EFORMA1_1_IMP"] = "Lettre d'envoi",
        ["LBODCP_1_IMP"] = "Liste des certificats de parution au Bodacc",
        ["ACJNREPONS_1_IMP"] = "Réponses du casier judiciaire",
        ["ACJNREJET_1_IMP"] = "Demandes de casier rejetées",
        ["ACSCJN_1_IMP"] = "Agents commerciaux sans casier judiciaire",
        ["ECOURRIER_1_IMP"] = "Courrier vide",
    };

    /// <summary>Un registre a une ligne par formalite, 269 dans celui du 14/10 au 31/12/2020 : la fusion « lot 1 » de RIG v2 (ProcEtapOcc.fusion) les ecrit toutes, celle des modeles RIG .html s'arrete a 100.</summary>
    private const int ToutesLesLignes = 100_000;

    private static bool Fabrique(string maquette) => Processus.ContainsKey(maquette) || ALaDemande.ContainsKey(maquette);

    // ------------------------------------------------------------------------------------------------------------- LA REPRISE DES MODELES

    /// <summary>Le dossier des modeles d'un greffe dans RIG v2 (GRF_PATH_MAQUETTE_LOT1) ; « Commun » : ceux des greffes qui n'ont pas le leur.</summary>
    public static string DossierParDefaut(string greffe) => $@"\\ged2\PartageEdition$\{greffe}\maquettes";

    /// <summary>Ce que la reprise a fait : modeles lus, versions ajoutees, modeles deja repris tels quels, et ceux que ni le greffe ni le dossier commun n'ont.</summary>
    public sealed record Bilan(int Lus, int Ajoutes, int Inchanges, IReadOnlyList<string> Absents);

    /// <summary>Reprend dans <paramref name="baseV3"/> les modeles de <paramref name="dossier"/>, a defaut de <paramref name="commun"/>, comme RIG v2 les cherche :
    /// le .docx, du greffe puis commun ; sinon le .ht2, du greffe puis commun. Un modele change ajoute une version, l'ancienne reste.</summary>
    public static async Task<Bilan> ReprendreAsync(SqlConnection baseV3, string dossier, string? commun, CancellationToken ct)
    {
        int lus = 0, ajoutes = 0, inchanges = 0;
        var absents = new List<string>();
        foreach (var code in Processus.Keys.Concat(ALaDemande.Keys))
        {
            if (Chemin(dossier, commun, code) is not { } chemin) { absents.Add(code); continue; }
            var fichiers = await FichiersAsync(chemin, code, ct);
            var empreinte = Empreinte(fichiers);
            lus++;
            await using var tx = (SqlTransaction)await baseV3.BeginTransactionAsync(ct);
            var version = 0;
            byte[]? derniere = null;
            await using (var lire = new SqlCommand("""
                SELECT TOP (1) Version, Empreinte FROM edi.ModeleLotUn WITH (UPDLOCK, HOLDLOCK) WHERE Code = @c ORDER BY Version DESC
                """, baseV3, tx))
            {
                lire.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = code;
                await using var r = await lire.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct)) (version, derniere) = (r.GetInt32(0), (byte[])r[1]);
            }
            if (derniere is not null && derniere.AsSpan().SequenceEqual(empreinte)) { inchanges++; await tx.CommitAsync(ct); continue; }
            await using var ecrire = new SqlCommand("""
                INSERT INTO edi.ModeleLotUn (Code, Version, Fichier, Contenu, Empreinte, Origine) VALUES (@c, @v, @f, @o, @e, @p)
                """, baseV3, tx);
            ecrire.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = code;
            ecrire.Parameters.Add("@v", SqlDbType.Int).Value = version + 1;
            ecrire.Parameters.Add("@f", SqlDbType.NVarChar, 260).Value = fichiers[0].Nom;
            ecrire.Parameters.Add("@o", SqlDbType.VarBinary, -1).Value = fichiers[0].Nom.EndsWith(".docx", StringComparison.Ordinal) ? fichiers[0].Octets : Archive(fichiers);
            ecrire.Parameters.Add("@e", SqlDbType.Binary, 32).Value = empreinte;
            ecrire.Parameters.Add("@p", SqlDbType.NVarChar, 400).Value = chemin;
            await ecrire.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            ajoutes++;
        }
        return new Bilan(lus, ajoutes, inchanges, absents);
    }

    private static string? Chemin(string dossier, string? commun, string code, DateTime? avant = null)
        => new[] { ".docx", ".ht2" }.SelectMany(ext => new[] { dossier, commun }.OfType<string>().Select(d => Path.Combine(d, code + ext)))
            .FirstOrDefault(f => File.Exists(f) && (avant is null || File.GetLastWriteTime(f) < avant) && !(f.EndsWith(".docx", StringComparison.Ordinal) && EstEssaiDocx(File.ReadAllBytes(f))));

    /// <summary>Les maquettes Word que l'equipe de RIG v2 essaie depuis novembre 2026 sur le seul greffe de developpement (9995), avec des noms de champs composes
    /// (« Identité-référencesdossier-N°SIREN », « --VilleMin ») que sa nouvelle fusion seule comprend : le .ht2, celui des greffes en service, est pris a leur place.</summary>
    private static bool EstEssaiDocx(byte[] docx) => FusionDocx.Champs(docx).Any(c => c.StartsWith("--", StringComparison.Ordinal) || c.Contains("|-|", StringComparison.Ordinal) || Regex.IsMatch(c, @"^[^ \-]+-[^ \-]+-[^ ]+$", RegexOptions.CultureInvariant));

    /// <summary>Le modele <paramref name="code"/> lu dans <paramref name="dossier"/>, a defaut dans <paramref name="commun"/>, sans passer par la base (le banc : un document de RIG v2
    /// se compare avec le modele du greffe qui l'a fait) ; <paramref name="avant"/> : celui qui y etait deja ce jour-la.</summary>
    public static async Task<Modele?> LireAsync(string dossier, string? commun, string code, CancellationToken ct, DateTime? avant = null)
    {
        if (Chemin(dossier, commun, code, avant) is not { } chemin) return null;
        var fichiers = await FichiersAsync(chemin, code, ct);
        return DeFichier(code, fichiers[0].Nom, fichiers[0].Nom.EndsWith(".docx", StringComparison.Ordinal) ? fichiers[0].Octets : Archive(fichiers));
    }

    /// <summary>Le modele et ses fichiers annexes, renommes au code (« ARECLAREJ_7_imp.ht2 » ou « ARECLAREJ_7_IMP.ht2 » selon les greffes).</summary>
    private static async Task<List<MoteurModelesHtml.Fichier>> FichiersAsync(string chemin, string code, CancellationToken ct)
    {
        var fichiers = new List<MoteurModelesHtml.Fichier> { new(code + Path.GetExtension(chemin).ToLowerInvariant(), await File.ReadAllBytesAsync(chemin, ct)) };
        var annexes = Path.Combine(Path.GetDirectoryName(chemin)!, Path.GetFileNameWithoutExtension(chemin) + "_fichiers");
        if (fichiers[0].Nom.EndsWith(".ht2", StringComparison.Ordinal) && Directory.Exists(annexes))
            foreach (var f in Directory.EnumerateFiles(annexes).Order(StringComparer.OrdinalIgnoreCase))
                fichiers.Add(new($"{code}_fichiers/{Path.GetFileName(f)}", await File.ReadAllBytesAsync(f, ct)));
        return fichiers;
    }

    private static byte[] Empreinte(IEnumerable<MoteurModelesHtml.Fichier> fichiers)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var f in fichiers)
        {
            h.AppendData(Encoding.UTF8.GetBytes($"{f.Nom}\n{f.Octets.Length.ToString(CultureInfo.InvariantCulture)}\n"));
            h.AppendData(f.Octets);
        }
        return h.GetHashAndReset();
    }

    private static byte[] Archive(IEnumerable<MoteurModelesHtml.Fichier> fichiers)
    {
        using var m = new MemoryStream();
        using (var zip = new ZipArchive(m, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var f in fichiers)
            {
                using var s = zip.CreateEntry(f.Nom, CompressionLevel.Optimal).Open();
                s.Write(f.Octets);
            }
        return m.ToArray();
    }

    // ------------------------------------------------------------------------------------------------------------- LE MODELE ET L'EDITION

    /// <summary>La derniere version reprise d'un modele : le .docx, ou le modele HTML ; null s'il n'est pas dans la base.</summary>
    public sealed record Modele(string Code, byte[]? Docx, MoteurModelesHtml.Modele? Html);

    public static async Task<Modele?> ModeleAsync(SqlConnection cn, string code, CancellationToken ct, SqlTransaction? tx = null)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) Fichier, Contenu FROM edi.ModeleLotUn WHERE Code = @c ORDER BY Version DESC", cn, tx);
        cmd.Parameters.Add("@c", SqlDbType.NVarChar, 40).Value = code;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return DeFichier(code, r.GetString(0), (byte[])r[1]);
    }

    private static Modele? DeFichier(string code, string fichier, byte[] contenu)
    {
        if (fichier.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)) return new Modele(code, contenu, null);
        return MoteurModelesHtml.Lire(code, fichier, contenu) is { } m ? new Modele(code, null, m with { Corps = Noms(m.Corps), Entete = m.Entete is null ? null : Noms(m.Entete) }) : null;
    }

    /// <summary>ProcessusEdition.GenererDocumentLot1 et ProcEtapOcc.fusion decodent le nom HTML d'une etape et d'une operation avant de le chercher (« N&amp;deg; »,
    /// espaces insecables) ; ProcOpeOcc._fusion change les espaces insecables d'un champ. Les noms sont mis au net une fois, ici.</summary>
    private static string Noms(string ht2)
    {
        static string Net(string s) => Regex.Replace(WebUtility.HtmlDecode(s), @"\s+", " ");
        // (« il peut avoir des tags d'etape dans le titre », GenererDocumentLot1 ; LDAS_1_IMP y porte une etape jamais fermee.) Le titre du fichier Word porte le debut du modele (« @@{~ réponses du CJN ~… ») : hors de la page, il ne se fusionne pas.
        ht2 = Regex.Replace(ht2, "<title>.*?</title>", "<title></title>", RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // « @@ » devant une marque : le bloc est la LIGNE du tableau qui la porte. Les modeles des greffes ont deja leurs marques autour du <tr> (3801) ; ceux du greffe d'essai (9995, « Commun »)
        // les ont encore dans la premiere et la derniere cellule, et RIG v2 en imprime un tableau d'une seule ligne (183 pages pour les 75 formalites de l'edition 6514231).
        ht2 = Regex.Replace(ht2, @"<tr\b(?:(?!<tr\b).)*?</tr>", m => m.Value.Contains("@@{", StringComparison.Ordinal) ? Ligne(m.Value) : m.Value, RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static string Ligne(string ligne)
        {
            var ouvrent = string.Concat(Regex.Matches(ligne, @"@@(\{~[^~]*~|\{¤[^¤]*¤)", RegexOptions.CultureInvariant).Select(m => m.Groups[1].Value));
            var ferment = string.Concat(Regex.Matches(ligne, @"¤\}|~\}", RegexOptions.CultureInvariant).Select(m => m.Value));
            return ouvrent + Regex.Replace(ligne, @"@@(?:\{~[^~]*~|\{¤[^¤]*¤)|¤\}|~\}", "", RegexOptions.CultureInvariant) + ferment;
        }
        ht2 = Regex.Replace(ht2, @"\{~([^~]*)~", m => "{~" + Net(m.Groups[1].Value) + "~", RegexOptions.CultureInvariant);
        ht2 = Regex.Replace(ht2, @"\{¤([^¤]*)¤", m => "{¤" + Net(m.Groups[1].Value) + "¤", RegexOptions.CultureInvariant);
        return Regex.Replace(ht2, @"\[([^\]<>]+)\]", m => "[" + Net(m.Groups[1].Value).Trim() + "]", RegexOptions.CultureInvariant);
    }

    /// <summary>Une demande d'edition RIG_LOT_UN de la base V3 ; <paramref name="schema"/> « dbo » : la meme ligne dans RIG_DEV (le banc).</summary>
    public static async Task<Edition?> EditionAsync(SqlConnection cn, int id, CancellationToken ct, string schema = "v2")
    {
        if (schema is not ("v2" or "dbo")) throw new ArgumentException("schema v2 ou dbo", nameof(schema));
        if (await FluxModelesHtml.LigneAsync(cn, $"""
                SELECT DMNED_ID_DMND, DMNED_CODE_MAQUETTE, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
                       CONVERT(nvarchar(max), DMNED_BLOC_ADRESSE_DESTINATAIRE) AS Bloc,
                       ISNULL(DMNED_ID_INFDS, (SELECT l.LGEDT_ID_INFDS FROM {schema}.LIGNE_EDITION AS l WHERE l.LGEDT_ID_LGEDT = DMNED_ID_LGEDT)) AS Destinataire, CONVERT(nvarchar(max), DMNED_OBSERVATION) AS Observation,
                       CONVERT(varchar(64), DMNED_NUM_DOCUMENT_EDITION) AS Document, CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) AS Parametres
                FROM {schema}.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id AND DMNED_TYPE_GENERATION = '{TypeGeneration}'
                """, ct, ("@id", id)) is not { } e) return null;
        string V(string c) => FluxModelesHtml.Texte(e[c]).Trim();
        // La demande : DMNED_ID_DMND, a defaut celle du parametre NUM_DEMANDE (PlugIn_G_RIG_LOT_UN.Generer).
        var demande = e["DMNED_ID_DMND"] as int?;
        if (demande is null && MoteurModelesHtml.ListeParametres(V("Parametres")).GetValueOrDefault("NUM_DEMANDE") is { Length: > 0 } numero)
            demande = (await FluxModelesHtml.LigneAsync(cn, schema == "dbo" ? "SELECT DMND_ID_DMND AS Id FROM dbo.DEMANDE WHERE DMND_NUM_DEMANDE = @n" : "SELECT Id FROM rcs.Demande WHERE NumeroDemande = @n", ct, ("@n", numero)))?["Id"] as int?;
        return demande is not { } d ? null
            : new Edition(id, d, V("DMNED_CODE_MAQUETTE"), V("DMNED_LIBELLE_DOCUMENT"), V("DMNED_DESIGNATION_DESTINATAIRE"), V("Bloc"), e["Destinataire"] as int?,
                          V("Observation"), V("Document") is { Length: > 0 } n ? n : null);
    }

    /// <summary>Ce que l'extraction et la fusion prennent d'une demande d'edition.</summary>
    public sealed record Edition(int Id, int IdDemande, string Maquette, string Libelle, string Designation, string BlocAdresse, int? IdDestinataire,
                                 string Observation, string? NumeroDocument);

    // ------------------------------------------------------------------------------------------------------------- LA FABRICATION

    /// <summary>Les donnees de l'edition, extraites de la base V3 (FluxReclamations.cs) ; null si une de ses entites manque.</summary>
    public static Task<XmlDocument?> FluxAsync(SqlConnection cn, Edition e, DateTime maintenant, CancellationToken ct) 
        => ALaDemande.ContainsKey(e.Maquette) ? FluxEditionsRcs.ALaDemandeAsync(cn, e, ct) : FluxEditionsRcs.LotUnAsync(cn, e, maintenant, ct);

    /// <summary>« Visualiser » d'une de ces editions que RIG v2 n'a pas produite (MaquettesV3.DocumentEditionAsync) ; null : la V3 ne la fabrique pas.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int id, DateTime maintenant, CancellationToken ct)
    {
        if (await EditionAsync(cn, id, ct) is not { } e || !Fabrique(e.Maquette) || await ModeleAsync(cn, e.Maquette, ct) is not { } m
            || await FluxAsync(cn, e, maintenant, ct) is not { } flux) return null;
        var (octets, extension) = await FabriquerAsync(cn, m, e, flux, maintenant, ct);
        return new DocumentEdition(Path.ChangeExtension(MoteurModelesHtml.NomFichier(e.Libelle.Length > 0 ? e.Libelle : e.Maquette), extension), null, octets);
    }

    /// <summary>Parmi <paramref name="ids"/>, les editions non produites dont la V3 fabrique le document.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS d
            WHERE d.DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND d.DMNED_NUM_DOCUMENT_EDITION IS NULL AND d.DMNED_TYPE_GENERATION = '{TypeGeneration}'
              AND EXISTS (SELECT 1 FROM edi.ModeleLotUn AS m WHERE m.Code = d.DMNED_CODE_MAQUETTE)
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }

    /// <summary>Le document de l'edition : le modele fusionne avec <paramref name="flux"/>, date de <paramref name="date"/> ; un .docx, ou l'archive web « .doc »
    /// des modeles HTML.</summary>
    public static async Task<(byte[] Octets, string Extension)> FabriquerAsync(SqlConnection cn, Modele modele, Edition e, XmlDocument flux, DateTime date, CancellationToken ct)
    {
        var greffe = await MoteurModelesHtml.GreffeAsync(cn, ct);
        var images = await MoteurModelesHtml.ElementsAsync(cn, ct);
        var sceau = await SceauAsync(cn, e, ct) is { } nom && images.TryGetValue(nom, out var s) ? s : null;
        // Le sceau dans une valeur (ECOURRIER_1 : l'agent le choisit), et non dans le modele.
        foreach (var u in flux.SelectNodes("//ULT[@VALEUR='(Sceau)']")!.OfType<XmlElement>()) u.SetAttribute("VALEUR", sceau is null || modele.Docx is not null ? "" : "%%SCEAU_LOT_UN%%");
        if (modele.Docx is { } docx) return (FusionDocx.Fusionner(docx, Donnees(flux, greffe, e, sceau, date)), ".docx");
        var m = modele.Html!;
        // Les balises propres au lot 1 : l'observation de l'edition ; le logo du greffe, que l'en-tete va chercher dans son dossier (« ../../../logo/Logo.png »).
        string Balises(string texte) => texte.Replace("(Personnalisation)", WebUtility.HtmlEncode(e.Observation), StringComparison.OrdinalIgnoreCase)
            .Replace("(Sceau)", sceau is null ? "" : "%%SCEAU_LOT_UN%%", StringComparison.OrdinalIgnoreCase);
        m = m with { Corps = Balises(m.Corps), Entete = m.Entete is null ? null : Balises(m.Entete) };
        if (images.TryGetValue("LOGO", out var logo) && m.Entete is not null)
            m = m with
            {
                Entete = Regex.Replace(m.Entete, @"src=""[^""]*/logo/logo\.png""", $"src=\"{logo.NomFichier}\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                Fichiers = [.. m.Fichiers, new MoteurModelesHtml.Fichier(logo.NomFichier, logo.Octets)],
            };
        var elements = new Dictionary<string, MoteurModelesHtml.ElementFusion>(images, StringComparer.Ordinal);
        if (sceau is not null) elements["SCEAU_LOT_UN"] = sceau with { Reference = "SCEAU_LOT_UN", ParDefaut = true };
        var c = new MoteurModelesHtml.Contexte(greffe, new Dictionary<string, string>(), elements, null, false, date, ALaDemande.ContainsKey(modele.Code) ? ToutesLesLignes : 100);
        return (MoteurModelesHtml.Fabriquer(m, flux, c).Octets, ".doc");
    }

    /// <summary>L'image d'ELEMENT_FUSION qui tient lieu du sceau de l'edition. Demande.GetSceauFromCodeModeleDoc : la signature seule, ou le sceau et la signature, si un
    /// reglage nomme le modele ; sinon Demande.GetSceau : la famille puis le domaine de la categorie de la demande (CTGR_FAMILLE_DOSSIER : « sceau »).</summary>
    private static async Task<string?> SceauAsync(SqlConnection cn, Edition e, CancellationToken ct)
    {
        if ((await GreffeEditions.ReglageAsync(cn, "MAQUETTES_SCEAU_ET_SIGNATURE", ct) ?? "").Contains(e.Maquette, StringComparison.Ordinal)) return "SCEAU";
        if ((await GreffeEditions.ReglageAsync(cn, "MAQUETTES_SIGNATURE_SEULE", ct) ?? "").Contains(e.Maquette, StringComparison.Ordinal)) return "SIGNATURE";
        // La categorie : DMND_ID_CTGR est le numero de RIG v2 ; son type de demande V3 par rec.Correspondance, a defaut le numero lui-meme (FluxEditionsRcs).
        var nom = FluxModelesHtml.Texte((await FluxModelesHtml.LigneAsync(cn, """
            SELECT TOP (1) ISNULL(NULLIF(f.FamilleDossier, ''), d.FamilleDossier) AS Sceau
            FROM rcs.Demande AS dm JOIN rec.TypeDemande AS t ON t.Id = ISNULL((SELECT TOP (1) TRY_CONVERT(int, k.IdV3) FROM rec.Correspondance AS k
                 WHERE k.TableV2 = N'CATEGORIE' AND k.TableV3 = N'rec.TypeDemande' AND k.IdV2 = CONVERT(nvarchar(20), dm.IdTypeDemande)), dm.IdTypeDemande)
            JOIN rec.TypeDemande AS f ON f.Id = t.IdFamille LEFT JOIN rec.TypeDemande AS d ON d.Id = f.IdDomaine
            WHERE dm.Id = @d
            """, ct, ("@d", e.IdDemande)))?["Sceau"]).Trim().ToUpperInvariant();
        return nom switch { "" or "AUCUN" => null, "SCEAU-ET-SIGNATURE" => "SCEAU", "SIGNATURE" => "SIGNATURE", _ => "SCEAU_SEUL" };
    }

    /// <summary>
    /// Les donnees d'un modele Word : une zone par etape, une zone par operation, ses champs ; et ceux du greffe (PreparerDonneesGreffe). « | » passe a la ligne.
    /// Comme RIG v2 (ProcEtapeOccMailMergeDataSource.GetChildDataSource), une operation dont le nom porte un point (« à l'att. de, vocatif et politesse ») n'est
    /// JAMAIS trouvee : il coupe le nom au point et n'en cherche que la fin. La civilite et la formule de politesse ne sortent donc pas d'un .docx, chez
    /// lui comme ici (edition 4448823) ; les greffes en service ont des .ht2, ou elles sortent.
    /// </summary>
    private static FusionDocx.Donnees Donnees(XmlDocument flux, IReadOnlyDictionary<string, string> greffe, Edition e, MoteurModelesHtml.ElementFusion? sceau, DateTime date)
    {
        static string Libelle(XmlNode n) => n.Attributes?["LIBELLE"]?.Value.Trim() ?? "";
        static string Valeur(string v) => v.Replace("<BR>", "\n", StringComparison.OrdinalIgnoreCase).Replace("| ", "\n", StringComparison.Ordinal).Replace('|', '\n').Trim();
        var d = new FusionDocx.Donnees();
        foreach (var (cle, valeur) in greffe) d.Avec(cle.StartsWith("De", StringComparison.Ordinal) ? "De " + cle[2..] : cle, Valeur(valeur));
        d.Avec("Date", date.ToString("dd/MM/yyyy", FluxModelesHtml.Fr)).Avec("Heure", date.ToString("HH:mm", FluxModelesHtml.Fr)).Avec("Personnalisation", e.Observation);
        d.Avec("Sceau", sceau is null ? null : FusionDocx.Image.De(sceau.Octets) is { } i ? i with { LargeurPx = i.LargeurPx * MoteurModelesHtml.HauteurImage / i.HauteurPx, HauteurPx = MoteurModelesHtml.HauteurImage } : null);
        foreach (var etapes in flux.DocumentElement!.ChildNodes.Cast<XmlNode>().GroupBy(Libelle))
            d.Zone(etapes.Key, etapes.Select(etape =>
            {
                var enregistrement = new FusionDocx.Donnees();
                foreach (var operations in etape.ChildNodes.Cast<XmlNode>().Where(o => !Libelle(o).Contains('.', StringComparison.Ordinal)).GroupBy(Libelle))
                    enregistrement.Zone(operations.Key, operations.Select(o =>
                    {
                        var champs = new FusionDocx.Donnees();
                        foreach (XmlNode u in o.ChildNodes) champs.Avec(Libelle(u), Valeur(u.Attributes?["VALEUR"]?.Value ?? ""));
                        return champs;
                    }));
                return enregistrement;
            }));
        return d;
    }
}
