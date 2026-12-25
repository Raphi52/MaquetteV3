using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Schema;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES MESSAGES DE LA PLATEFORME EXTELIA, communs aux echanges judiciaires (lot 17 du plan-9ec7f16d, 23/12/2026) : le nom des fichiers
/// (Edi\DLL\EdiTools\Extelia\ExteliaFichier.cs), l'archive et son XML technique (ExteliaZip.cs), l'ecriture et la validation d'un XML
/// (EdiXmlDocument.cs, ExteliaXmlDocument.cs). Les octets ecrits sont ceux de RIG v2 : meme API (XmlDocument, XmlWriter indente, UTF-8 sans BOM).
/// </summary>
public static class MessagesExtelia
{
    /// <summary>Un nom de fichier Extelia decode (ExteliaFichier.cs:92) : le numero de transmission est avant la date ou apres.</summary>
    public sealed record NomDecode(string Client, string Abonne, string Transmission, DateTime Le, string Type, string Sequence, string Plateforme, string Extension);

    private static readonly Regex Motif = new(@"C(\d{4})A(\d{4})L?(\d{6})?D(\d{8})H(\d{6})L?(\d*)?T?([a-zA-Z]{5})?S?(\d{3})?P?([a-zA-Z0-9]{3,4})?\.(.*)", RegexOptions.CultureInvariant);

    /// <summary>Decode un nom ; null s'il n'est pas de la plateforme.</summary>
    public static NomDecode? Decoder(string? nom)
    {
        if (Motif.Match(nom ?? "") is not { Success: true } m
            || !DateTime.TryParseExact(m.Groups[4].Value + m.Groups[5].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var le)) return null;
        return new NomDecode(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value != "" ? m.Groups[3].Value : m.Groups[6].Value, le, m.Groups[7].Value,
            m.Groups[8].Value, m.Groups[9].Value, m.Groups[10].Value);
    }

    /// <summary>Le greffe de ces codes Extelia (CodesGreffes.GetGreffe), null si aucun greffe declare ne les a.</summary>
    public static string? Greffe(NomDecode nom, IReadOnlyDictionary<string, GreffeInfogreffe> greffes)
        => greffes.FirstOrDefault(g => g.Value.CodeClient == nom.Client && g.Value.CodeAbonne == nom.Abonne).Key;

    // ------------------------------------------------------------------ L'ARCHIVE

    /// <summary>Le XML technique d'une archive : l'entree de sequence « 001 » (ExteliaZip.cs, SequenceXmlTechnique) ; null s'il n'y en a pas.</summary>
    public static ZipArchiveEntry? XmlTechnique(ZipArchive zip) => zip.Entries.FirstOrDefault(e => Decoder(e.Name)?.Sequence == "001");

    public static byte[] Octets(ZipArchiveEntry entree)
    {
        using var flux = entree.Open();
        using var ms = new MemoryStream();
        flux.CopyTo(ms);
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ LE XML

    private static readonly XmlWriterSettings Encodage = new() { Encoding = new UTF8Encoding(false), Indent = true, NewLineChars = "\r\n" };

    public static XmlDocument Lire(byte[] octets)
    {
        var doc = new XmlDocument { XmlResolver = null };
        using var ms = new MemoryStream(octets);
        doc.Load(ms);
        return doc;
    }

    /// <summary>EdiXmlDocument.Save(stream, reglages, noeud) : un noeud seul, sans declaration XML -- la forme d'un flux recu.</summary>
    public static byte[] Ecrire(XmlNode noeud)
    {
        var reglages = Encodage.Clone();
        reglages.OmitXmlDeclaration = true;
        return Ecrire(noeud, reglages);
    }

    /// <summary>EdiXmlDocument.Save(stream) : le document entier.</summary>
    public static byte[] Ecrire(XmlDocument doc) => Ecrire(doc, Encodage);

    private static byte[] Ecrire(XmlNode noeud, XmlWriterSettings reglages)
    {
        using var ms = new MemoryStream();
        using (var xw = XmlWriter.Create(ms, reglages)) noeud.WriteTo(xw);
        return ms.ToArray();
    }

    /// <summary>ExteliaXmlDocument.CreateEnTete : la declaration, la racine et le nom de son schema.</summary>
    public static XmlDocument Creer(string racine, string nomSchema)
    {
        var doc = new XmlDocument { XmlResolver = null };
        doc.AppendChild(doc.CreateXmlDeclaration("1.0", "UTF-8", ""));
        var element = doc.CreateElement(racine);
        var attribut = doc.CreateAttribute("xsi", "noNamespaceSchemaLocation", "http://www.w3.org/2001/XMLSchema-instance");
        attribut.Value = nomSchema;
        element.SetAttributeNode(attribut);
        doc.AppendChild(element);
        return doc;
    }

    /// <summary>CreateElementVal : un noeud texte meme vide (« &lt;commentaire&gt;&lt;/commentaire&gt; », jamais « &lt;commentaire /&gt; »).</summary>
    public static XmlElement Ajouter(XmlNode parent, string nom, string? valeur)
    {
        var doc = parent.OwnerDocument ?? (XmlDocument)parent;
        var element = doc.CreateElement(nom);
        element.AppendChild(doc.CreateTextNode(valeur ?? ""));
        parent.AppendChild(element);
        return element;
    }

    public static XmlElement Ajouter(XmlNode parent, string nom, DateTime valeur) => Ajouter(parent, nom, valeur.ToString("s", CultureInfo.InvariantCulture));

    public static XmlElement Noeud(XmlNode parent, string nom)
    {
        var element = (parent.OwnerDocument ?? (XmlDocument)parent).CreateElement(nom);
        parent.AppendChild(element);
        return element;
    }

    /// <summary>GetValeurElement : le texte du chemin, « » s'il est absent.</summary>
    public static string Valeur(XmlNode? noeud, string chemin) => noeud?.SelectSingleNode(chemin)?.InnerText ?? "";

    /// <summary>« dateHeure... » : DateTime.TryParse de RIG v2 ; null si elle ne se lit pas (RIG v2 ecrirait 01/01/0001, que SQL Server refuse).</summary>
    public static DateTime? Date(XmlNode? noeud, string chemin)
        => DateTime.TryParse(Valeur(noeud, chemin), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>EdiXmlDocument.ValiderXML : null si le XML suit <paramref name="schema"/>, sinon ses erreurs. Un schema absent est une erreur, pas un accord.</summary>
    public static string? Valider(byte[] octets, string schema)
    {
        if (!File.Exists(schema)) return $"le fichier schéma validateur {schema} est inexistant ou inaccessible.";
        var erreurs = new StringBuilder();
        try
        {
            var schemas = new XmlSchemaSet { XmlResolver = new XmlUrlResolver() };
            schemas.Add(null, schema);
            var reglages = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = schemas };
            reglages.ValidationEventHandler += (_, e) => { if (e.Severity == XmlSeverityType.Error) erreurs.AppendLine(e.Message); };
            using var lecteur = XmlReader.Create(new MemoryStream(octets), reglages);
            while (lecteur.Read()) { }
        }
        catch (Exception e) when (e is XmlException or XmlSchemaException or IOException) { erreurs.AppendLine(e.Message); }
        return erreurs.Length == 0 ? null : erreurs.ToString().TrimEnd();
    }

    /// <summary>Le fichier deja recu, de meme contenu et deja traite : son identifiant (memes regles que CommandesInfogreffe.RecevoirAsync). Un verrou de la
    /// transaction empeche deux receptions du meme fichier en meme temps.</summary>
    internal static async Task<int?> DejaRecuAsync(SqlConnection commune, SqlTransaction tx, string codeEdi, byte[] contenu, CancellationToken ct)
    {
        await using (var verrou = new SqlCommand("""
            DECLARE @r int, @n nvarchar(255) = N'edi.' + @edi; EXEC @r = sp_getapplock @Resource = @n, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 60000;
            IF @r < 0 THROW 50000, 'Une autre réception de cet échange est en cours.', 1;
            """, commune, tx))
        {
            verrou.Parameters.AddWithValue("@edi", codeEdi);
            await verrou.ExecuteNonQueryAsync(ct);
        }
        await using var deja = new SqlCommand("""
            SELECT TOP (1) Id FROM edi.FichierEntrant WHERE CodeEdi = @edi AND Etat = @traite AND DATALENGTH(Contenu) = DATALENGTH(@c) AND Contenu = @c ORDER BY Id
            """, commune, tx);
        deja.Parameters.AddWithValue("@edi", codeEdi);
        deja.Parameters.AddWithValue("@traite", EtatsFichierEntrant.Traite);
        deja.Parameters.Add(new SqlParameter("@c", System.Data.SqlDbType.VarBinary, -1) { Value = contenu });
        return await deja.ExecuteScalarAsync(ct) as int?;
    }

    // ------------------------------------------------------------------ LA DEMANDE D'UN FLUX RECU

    /// <summary>L'agent des integrations judiciaires : amiservice, comme les autres echanges de la V3 (RIG v2 : le service « EDIService »).</summary>
    internal const string AgentEdi = "amiservice";

    internal static GesteEnCours Geste(SqlConnection baseGreffe, SqlTransaction tx, DateTime le, DistributeurNumeros numeros)
        => new(baseGreffe, tx, new Contrats.EcransGeneres.GesteEcran(Contrats.EcransGeneres.TypeGeste.Creer, [], new Dictionary<string, string>()),
            new Appelant(0, AgentEdi, AgentEdi, false, false, false), le, numeros);

    /// <summary>L'affaire, la demande qualifiee et son arrivee : Affaire.CreateAffaire(<paramref name="libelle"/>) puis Demande.CreateDemande et Cloturer(« Q »).
    /// La ligne du rapport est close, l'affaire deverrouillee, « arrivee saisie » (la demande n'est pas supprimee quand on la quitte).</summary>
    internal static async Task<CreationV2.DemandeCreee> DemandeAsync(GesteEnCours geste, string processus, string libelle, string nom, string modeArrivee, CancellationToken ct,
                                                                     string etat = CreationV2.EtatQualifiee)
    {
        var (cree, refus) = await CreationV2.CreerDemandeAsync(geste, processus, etat, ct);
        if (cree is null) throw new InvalidOperationException(refus ?? "la demande n'a pas pu être créée");
        var (_, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, cree.Id, processus, etat, ct, modeArrivee: modeArrivee);
        if (refusArrivee is not null) throw new InvalidOperationException(refusArrivee);
        await geste.EcrireAsync("""
            UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = LEFT(@libelle, 70), AFFRE_ID_UTLST_CREATION = @agent WHERE AFFRE_ID_AFFRE = @affaire;
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_ARRIVEE_SAISIE = 1, DMND_EN_COURS = 0, DMND_DATE_MODIFICATION = @le WHERE DMND_ID_DMND = @demande;
            """, ct, new SqlParameter("@libelle", libelle), new SqlParameter("@agent", (object?)await CreationV2.IdV2Async(geste, ct) ?? DBNull.Value),
            new SqlParameter("@affaire", cree.IdAffaire), new SqlParameter("@nom", nom), new SqlParameter("@le", geste.Maintenant), new SqlParameter("@demande", cree.Id));
        return cree;
    }

    /// <summary>L'encaissement d'un paiement par carte deja fait au portail (mode VICB) et sa ventilation au client d'attente (Client.ClientAttente : le compte 99999999).</summary>
    internal static async Task EncaisserAsync(GesteEnCours geste, CreationV2.DemandeCreee demande, decimal montant, string payeur, string commentaire, string source,
                                              string reference, DateTime? payeLe, CancellationToken ct)
    {
        int? client;
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.Client WHERE NumeroCompte = '99999999' ORDER BY Id", ct))
            client = await r.ReadAsync(ct) ? r.GetInt32(0) : null;
        if (client is null) throw new InvalidOperationException("le client d'attente (compte 99999999) manque dans la base du greffe : le paiement ne peut pas être enregistré");
        var id = await EcransMain.EcritureEncaissements.EcrireAsync(geste, montant, geste.Maintenant, payeur, null, "VICB", null, commentaire,
            [(demande.IdAffaire, client.Value, montant)], ct);
        await geste.EcrireAsync("""
            UPDATE v2.ENCAISSEMENT SET ENCMT_ID_ARRV = (SELECT DMND_ID_ARRV FROM v2.DEMANDE WHERE DMND_ID_DMND = @d), ENCMT_EXT_SOURCE = @source, ENCMT_EXT_ID = @ref,
                   ENCMT_EXT_DATE = @le, ENCMT_DATE_SAISIE = @saisie WHERE ENCMT_ID_ENCMT = @e
            """, ct, new SqlParameter("@d", demande.Id), new SqlParameter("@source", source), new SqlParameter("@ref", reference),
            new SqlParameter("@le", (object?)payeLe ?? DBNull.Value), new SqlParameter("@saisie", geste.Maintenant), new SqlParameter("@e", id));
    }
}

/// <summary>
/// LE SOCLE D'UN ECHANGE JUDICIAIRE PLANIFIE : son interrupteur (« Echanges:&lt;Section&gt;:Greffes », vide par defaut : rien n'est lu ni ecrit), le
/// dossier de reception et son rangement (« Traités », « Rejetés »), le journal technique. ETEINT PAR DEFAUT. Rien ne part : les fichiers construits
/// sont deposes dans le dossier de sortie commun (Echanges:DossierSortie). Tant que RIG v2 d'un greffe fait cet echange, la V3 ne doit pas le faire aussi.
/// </summary>
public abstract class EchangeJudiciaire(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision,
                                        IConfiguration configuration, ILogger log, Courriels.ServiceCourriels? courriels = null) : ITraitementDeFond, ITachePlanifiee
{
    public const string ChargeRecevoir = "recevoir", ChargeIntegrer = "integrer", ChargeEnvoyer = "preparer";

    /// <summary>La section de la configuration : « Echanges:&lt;Section&gt; ».</summary>
    protected abstract string Section { get; }

    public abstract string Nom { get; }

    string ITachePlanifiee.Traitement => Nom;

    protected CatalogueGreffes Catalogue => catalogue;
    protected BaseRig Commune => commune;
    protected DistributeurNumeros Numeros => numeros;
    protected ILogger Log => log;

    public string CleGreffes => $"Echanges:{Section}:Greffes";

    public bool EstActif(string code)
        => (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is var g
           && (g.Contains("*") || g.Contains(code, StringComparer.OrdinalIgnoreCase));

    protected string? Reglage(string cle) => configuration[$"Echanges:{Section}:{cle}"] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;

    /// <summary>Un reglage obligatoire des qu'un greffe est actif : absent, l'echange dit lequel au journal et ne fait rien.</summary>
    protected string Exige(string cle)
        => Reglage(cle) ?? throw new InvalidOperationException($"Echanges:{Section}:{cle} est vide alors que {CleGreffes} = « {configuration[CleGreffes]} » : sa valeur est dans la base EDI de RIG v2 (docs\\reconstruction\\couverture-v2\\traitements.md).");

    protected string DossierSortie
        => configuration[EnvoiAvisRcsBanqueDeFrance.CleDossierSortie] is { } d && !string.IsNullOrWhiteSpace(d) ? d.Trim()
           : throw new InvalidOperationException($"{EnvoiAvisRcsBanqueDeFrance.CleDossierSortie} est vide alors que {CleGreffes} = « {configuration[CleGreffes]} » : il dit où déposer les fichiers construits.");

    /// <summary>Les codes Extelia des greffes (« Echanges:&lt;Section&gt;:3801:CodeClient »...), table CODE_GREFFE de la base EDI de RIG v2.</summary>
    protected IReadOnlyDictionary<string, GreffeInfogreffe> CodesGreffes()
        => configuration.GetSection($"Echanges:{Section}").GetChildren().Where(s => s.Key.All(char.IsDigit))
            .ToDictionary(s => s.Key, s => new GreffeInfogreffe(s["CodeClient"] ?? "", s["CodeAbonne"] ?? "", s["CodeGreffeExtelia"] ?? s.Key), StringComparer.OrdinalIgnoreCase);

    /// <summary>Les fichiers du dossier de reception qui sont de ce greffe ou d'aucun greffe connu (alors refuses et dits).</summary>
    protected abstract bool EstDuGreffe(string nomFichier, string greffe);

    protected IReadOnlyList<string> EnAttente(string greffe)
        => Reglage("DossierReception") is { } d && Directory.Exists(d)
            ? [.. Directory.EnumerateFiles(d, "*", SearchOption.TopDirectoryOnly).Where(f => EstDuGreffe(Path.GetFileName(f), greffe)).Order(StringComparer.OrdinalIgnoreCase)] : [];

    /// <summary>Y a-t-il un flux recu a integrer, une reponse a preparer ?</summary>
    protected abstract Task<bool> AIntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct);
    protected abstract Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct);

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        var charges = new List<string>();
        if (EnAttente(greffe.Code).Count > 0) charges.Add(ChargeRecevoir);
        await using var cn = await commune.OuvrirAsync(ct);
        await using var g = await catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        if (charges.Count > 0 || await AIntegrerAsync(cn, g, greffe.Code, ct)) charges.Add(ChargeIntegrer);
        if (await APreparerAsync(cn, g, greffe.Code, ct) || await AccusesDusAsync(cn, greffe.Code, ct)) charges.Add(ChargeEnvoyer);
        return charges;
    }

    /// <summary>Les adresses des courriels d'information (« Echanges:&lt;Section&gt;: »). Sans CourrielExpediteur, rien ne part.</summary>
    protected AdressesEchange Adresses(string greffe)
        => new(Reglage("CourrielExpediteur"), Reglage($"{greffe}:CourrielInfo"), Reglage("CourrielAssistance"), Reglage($"{greffe}:CourrielPrestataire"), Reglage("CourrielJournauxForces"));

    /// <summary>Remet les courriels d'un passage deja ecrit ; rend ceux qui ne sont pas partis.</summary>
    protected Task<IReadOnlyList<string>> EcrireAuxGreffesAsync(string greffe, IEnumerable<CourrielEchange> aEnvoyer, CancellationToken ct)
        => CourrielsEchanges.EnvoyerAsync(courriels, greffe, Section, Adresses(greffe), aEnvoyer, ct);

    /// <summary>Les accuses que le greffe doit a la plateforme pour ce qu'il a recu, par EDI recu (ExteliaAREdiSortant, DocapostAREdiSortant) ; vide : aucun.</summary>
    protected virtual IReadOnlyDictionary<string, TypeFichierInfogreffe> Accuses => new Dictionary<string, TypeFichierInfogreffe>();

    private async Task<bool> AccusesDusAsync(SqlConnection commune, string greffe, CancellationToken ct)
        => Accuses.Count > 0 && CodesGreffes().TryGetValue(greffe, out var codes) && (await TransmissionsInfogreffe.SansAccuseAsync(commune, codes, ct, Accuses)).Count > 0;

    private async Task<IEnumerable<string>> AccuserAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        if (Accuses.Count == 0 || !CodesGreffes().TryGetValue(greffe, out var codes)) return [];
        var deposes = await TransmissionsInfogreffe.AccuserAsync(commune, Commune.OuvrirAsync, greffe, codes, Exige("DossierSchemas"), DossierSortie, () => DateTime.Now, ct, Accuses);
        return deposes.Where(d => d.Erreur is not null).Select(d => $"{d.Nom} : {d.Erreur}");
    }

    /// <summary>Le refus du fichier (null : pris, ou deja recu).</summary>
    protected abstract Task<string?> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string chemin, CancellationToken ct);
    protected abstract Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct);
    protected abstract Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct);

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            if (!EstActif(greffe)) return;
            await using var cn = await commune.OuvrirAsync(ct);
            var aDire = new List<string>();
            if (element.Charge == ChargeRecevoir) aDire.AddRange(await RecevoirTousAsync(cn, greffe, ct));
            else if (element.Charge is ChargeIntegrer or ChargeEnvoyer)
            {
                await using var g = await catalogue.OuvrirBaseV3Async(greffe, ct);
                aDire.AddRange(element.Charge == ChargeIntegrer ? await IntegrerAsync(cn, g, greffe, ct) : await PreparerAsync(cn, g, greffe, ct));
                if (element.Charge == ChargeEnvoyer) aDire.AddRange(await AccuserAsync(cn, greffe, ct));
            }
            else throw new InvalidOperationException($"Charge inconnue pour {Nom} : « {element.Charge} ».");
            foreach (var texte in aDire) await DireAsync(greffe, texte);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            await journal.EcrireAsync(ErreurAEcrire.Depuis(e, Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, element.CodeGreffe, null,
                supervision.Site, $"traitement {Nom}"), CancellationToken.None);
        }
    }

    /// <summary>Une ligne au journal technique.</summary>
    protected Task DireAsync(string greffe, string texte)
        => journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site, $"traitement {Nom}", null, texte, null, DateTime.UtcNow), CancellationToken.None);

    private async Task<IReadOnlyList<string>> RecevoirTousAsync(SqlConnection cn, string greffe, CancellationToken ct)
    {
        var aDire = new List<string>();
        foreach (var chemin in EnAttente(greffe))
        {
            ct.ThrowIfCancellationRequested();
            var nom = Path.GetFileName(chemin);
            var refus = await RecevoirAsync(cn, greffe, nom, await File.ReadAllBytesAsync(chemin, ct), chemin, ct);
            if (refus is not null) aDire.Add($"{nom} : {refus}");
            var rangement = Path.Combine(Path.GetDirectoryName(chemin)!, refus is null ? DematControlePieces.DossierTraites : DematControlePieces.DossierRejetes);
            Directory.CreateDirectory(rangement);
            var destination = Path.Combine(rangement, nom);
            File.Move(chemin, File.Exists(destination) ? destination + "." + Guid.NewGuid().ToString("N") : destination);
        }
        return aDire;
    }
}
