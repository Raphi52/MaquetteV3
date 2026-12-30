using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES KBIS XML, DE LA BASE AU FICHIER D'ENVOI (lot 26 du plan-9ec7f16d, 24/12/2026).
//
//   1. COMPOSER : un dossier dont une demande est validee refait son Kbis (KbisXml.cs) ; il n'est garde dans KBIS_XML que s'il differe du dernier (RigMetier : DossierRCS.MiseAjourKBisXml,
//      KbisXml.CreateKbisXmlAndSauve). RIG v2 le fait a chaque validation, par un programme a part ; la V3 le fait en une passe, juste avant l'envoi du soir.
//   2. EXTRAIRE : le dernier Kbis valide jamais transmis devient un flux (EdiKbisXmlEdiSortant) ; un non-inscrit dont une procedure a change aussi (EdiKbisXmlNiEdiSortant, KbisNonInscrit.cs).
//   3. CONSTRUIRE : par paquets de 998, un zip au nom Extelia : une piece par Kbis et la demande de centralisation qui les nomme (EdiKbisXmlDemande).
//
// CE QUI REMPLACE LE DECLENCHEUR : dans RIG v2, T_PROCEDURE_COLLECTIVE_TOP_EXPERIAN remet PRCLL_TOP_CENTRA_INFOG a 0 a chaque modification. La base V3 n'a pas de declencheur : une procedure
// modifiee apres son dernier envoi (PRCLL_DATE_MAJ, que chaque ecran de procedure pose) est a renvoyer.
// L'ECART avec le Kbis precedent (KBIS_XML_DIFF), que RIG v2 garde pour son registre des corrections internes, se calcule a l'edition du registre (KbisEcarts.cs, FluxCorrectionsInternes.cs).
// ============================================================
public static partial class TransmissionsInfogreffe
{
    /// <summary>EdiKbisXmlEdiSortant._KbisAExtraire.</summary>
    private const string KbisAEnvoyer = """
        SELECT k.KBIS_ID_KBIS FROM v2.KBIS_XML AS k JOIN rcs.Dossier AS d ON d.Id = k.KBIS_ID_DSRCS
        WHERE k.KBIS_DATE_TRANSMISSION IS NULL AND k.KBIS_IS_LAST = 1 AND k.KBIS_IS_VALID = 1 AND k.KBIS_HORS_REGISTRE = 0 ORDER BY k.KBIS_DATE_GENERATION, k.KBIS_ID_KBIS
        """;

    /// <summary>EdiKbisXmlNiEdiSortant._NonInscritsAExtraire ; depuis la version 2026.6.5 (fiche 2372, 15/12/2026), le non-inscrit qui n'est que « débiteur autre » de la procedure aussi.</summary>
    private const string NonInscritsAEnvoyer = """
        SELECT DISTINCT n.Id FROM pcol.ProcedureCollective AS p
            JOIN rcs.NonInscrit AS n ON n.IdDossier = p.IdDossier OR n.IdDossier IN (SELECT a.IdDossier FROM pcol.DebiteurEtendu AS a WHERE a.IdProcedure = p.Id)
        WHERE p.EstEnvoyeeInfogreffe = 0 OR p.ModifieeLe > p.EnvoyeeInfogreffeLe ORDER BY n.Id
        """;

    private static bool EstUnKbis(string codeEdi) => codeEdi is CodeKbis or CodeNonInscrits;

    /// <summary>Un non-inscrit dont un jugement est a venir reste « a envoyer » chaque jour : une fois par jour, pas a chaque passage.</summary>
    private static async Task<HashSet<int>> NonInscritsDuJourAsync(SqlConnection commune, string greffe, DateTime le, CancellationToken ct)
        => [.. await EntiersAsync(commune, "SELECT RigId FROM edi.FluxSortant WHERE CodeEdi = @edi AND CodeGreffe = @g AND CreeLe >= @jour AND Etat IN (1, 2)", ct, ("@edi", CodeNonInscrits), ("@g", greffe), ("@jour", le.Date))];

    // ================================================================================================= 1. COMPOSER

    /// <summary>Les dossiers a refaire : une demande validee depuis le dernier Kbis du greffe (un jour de marge, une panne ne perd rien), et pas de Kbis plus recent qu'elle.
    /// Les demandes qui ne touchent pas au registre sont laissees : 38 833 validees de ces dix types dans RIG_DEV du 01/01/2025 au 23/03/2026, aucun Kbis (lu le 24/12/2026).</summary>
    private const string DossiersARefaire = """
        SELECT v.Dossier, MAX(v.Demande) FROM (
            SELECT ISNULL(a.IdDossier, m.IdDossier) AS Dossier, m.Id AS Demande, m.ValideeLe AS Le
            FROM rcs.DemandeLiee AS m LEFT JOIN rcs.Action AS a ON a.Id = m.IdAction
            WHERE m.Etat = 'V' AND ISNULL(m.CodeFonction, '') NOT IN ('CMD_WEB', 'REQUI', 'RSURV', 'OPE', 'LRAR', 'RETOURLRAR', 'COURRIER', 'BODCP', 'BOAP', 'S123-130')
              AND m.ValideeLe >= ISNULL((SELECT DATEADD(day, -1, MAX(k.KBIS_DATE_GENERATION)) FROM v2.KBIS_XML AS k), DATEADD(day, -1, @le))) AS v
        JOIN rcs.Dossier AS d ON d.Id = v.Dossier AND d.Genre = N'Rcs'
        WHERE NOT EXISTS (SELECT 1 FROM v2.KBIS_XML AS k WHERE k.KBIS_ID_DSRCS = v.Dossier AND k.KBIS_IS_LAST = 1 AND k.KBIS_DATE_GENERATION >= v.Le)
        GROUP BY v.Dossier ORDER BY v.Dossier
        """;

    /// <summary>Combien ont ete examines, gardes comme nouveaux, trouves inchanges, refuses par le schema d'Infogreffe ; et ce qui est a dire.</summary>
    public sealed record BilanKbisComposes(int Examines, int Nouveaux, int Inchanges, int Invalides, IReadOnlyList<string> Erreurs);

    public static async Task<IReadOnlyList<(int Dossier, int Demande)>> KbisAComposerAsync(SqlConnection baseGreffe, DateTime le, CancellationToken ct)
    {
        var lus = new List<(int, int)>();
        await using var cmd = Commande(baseGreffe, null, DossiersARefaire, [("@le", le)]);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lus.Add((r.GetInt32(0), r.GetInt32(1)));
        return lus;
    }

    /// <summary>Refait le Kbis de chaque dossier : un dossier en echec est dit et repris au passage suivant, il n'arrete pas les autres.</summary>
    public static async Task<BilanKbisComposes> ComposerKbisAsync(SqlConnection baseGreffe, string greffe, ReglagesKbis reglages, string schemas, Func<DateTime> horloge, CancellationToken ct, IRechercheEuid? euid = null)
    {
        var dossiers = await KbisAComposerAsync(baseGreffe, horloge(), ct);
        var (nouveaux, inchanges, invalides, erreurs) = (0, 0, 0, new List<string>());
        if (dossiers.Count == 0) return new BilanKbisComposes(0, 0, 0, 0, erreurs);
        var (listes, schema) = (await ListesKbis.LireAsync(baseGreffe, ct), SchemaKbis(reglages, schemas));
        foreach (var (dossier, demande) in dossiers)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
                {
                    await DossierKbis.NumeroterAsync(baseGreffe, tx, dossier, ct);
                    await tx.CommitAsync(ct);
                }
                if (await DossierKbis.LireAsync(baseGreffe, dossier, ct) is not { } tables) continue;
                if (euid is not null) tables = await EuidDuSiege.PoserAsync(baseGreffe, tables, listes, greffe, reglages, euid, ct);
                var texte = ComposeurKbisXml.TexteDeBase(ComposeurKbisXml.Composer(tables, listes, greffe, reglages));
                var refus = DepotsInpi.Valider(Encoding.UTF8.GetBytes(PourInfogreffe(texte)), schema);
                if (!await GarderAsync(baseGreffe, dossier, demande, texte, refus is null ? null : $"{greffe} - {tables.Dossier.T("NumeroGestion")} - le KBiX ne vérifie pas le schéma : \r\n{refus}", horloge(), ct)) inchanges++;
                else if (refus is null) nouveaux++;
                else
                {
                    invalides++;
                    erreurs.Add($"Kbis du dossier {tables.Dossier.T("NumeroGestion")} refusé par le schéma d'Infogreffe, il ne partira pas : {refus}");
                }
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException or FormatException or ArgumentException or KeyNotFoundException)
            {
                erreurs.Add($"Kbis du dossier {dossier.ToString(C)} : {e.Message}");
            }
        }
        return new BilanKbisComposes(dossiers.Count, nouveaux, inchanges, invalides, erreurs);
    }

    /// <summary>KbisXml.CreateKbisXmlAndSauve : le Kbis identique au dernier n'en cree pas un second ; un nouveau remplace le dernier. Rend vrai s'il est nouveau.</summary>
    private static async Task<bool> GarderAsync(SqlConnection baseGreffe, int dossier, int demande, string texte, string? erreur, DateTime le, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        string? dernier;
        await using (var cmd = Commande(baseGreffe, tx, "SELECT TOP (1) KBIS_XML FROM v2.KBIS_XML WITH (UPDLOCK, HOLDLOCK) WHERE KBIS_ID_DSRCS = @id AND KBIS_IS_LAST = 1 ORDER BY KBIS_ID_KBIS DESC", [("@id", dossier)]))
            dernier = await cmd.ExecuteScalarAsync(ct) as string;
        var identique = dernier is not null && Corps(dernier) == Corps(texte);
        await ExecuterAsync(baseGreffe, tx, identique
            ? "UPDATE v2.KBIS_XML SET KBIS_PDF = NULL, KBIS_XML_PREFORM = NULL, KBIS_ID_DMND = ISNULL(KBIS_ID_DMND, @demande) WHERE KBIS_ID_DSRCS = @id AND KBIS_IS_LAST = 1;"
            : """
            UPDATE v2.KBIS_XML SET KBIS_IS_LAST = 0, KBIS_PDF = NULL, KBIS_XML_PREFORM = NULL WHERE KBIS_ID_DSRCS = @id AND KBIS_IS_LAST = 1;
            INSERT INTO v2.KBIS_XML (KBIS_XML, KBIS_ID_DSRCS, KBIS_IS_LAST, KBIS_DATE_GENERATION, KBIS_IS_VALID, KBIS_LIBELLE_ERREUR, KBIS_CATEGORIE_ERREUR, KBIS_ID_DMND, KBIS_HORS_REGISTRE)
            VALUES (@xml, @id, 1, @le, CASE WHEN @erreur IS NULL THEN 1 ELSE 0 END, @erreur, CASE WHEN @erreur IS NULL THEN NULL ELSE 'B' END, @demande, 0);
            """, ct, ("@id", dossier), ("@demande", demande), ("@xml", texte), ("@le", le), ("@erreur", erreur));
        await tx.CommitAsync(ct);
        return !identique;
    }

    /// <summary>KbisXml.EgalXml : tout le Kbis, sans sa racine ni la version de schema annoncee.</summary>
    internal static string Corps(string kbis) => kbis[Math.Max(0, kbis.IndexOf("</VersionSchema>", StringComparison.Ordinal))..].TrimEnd();

    // ================================================================================================= 2. EXTRAIRE

    /// <summary>KbisXml.corrigeXmlPourInfogreffe : le prefixe « infogreffe » sur chaque element.</summary>
    internal static string PourInfogreffe(string xml)
        => xml.Replace("xmlns=", "xmlns:infogreffe=", StringComparison.Ordinal).Replace("<", "<infogreffe:", StringComparison.Ordinal).Replace("<infogreffe:?", "<?", StringComparison.Ordinal)
            .Replace("<infogreffe:/", "</infogreffe:", StringComparison.Ordinal);

    /// <summary>Le Kbis de la base, comme RIG v2 l'envoie : sans blancs entre les elements, au numero de l'envoi.</summary>
    internal static byte[] FluxDuKbis(string texte, int numeroEnvoi)
    {
        var document = new XmlDocument { XmlResolver = null };
        document.LoadXml(texte);
        (document.DocumentElement!.SelectSingleNode("Identifiant/NumeroEnvoi") ?? throw new InvalidOperationException("le Kbis n'a pas de numéro d'envoi")).InnerText = numeroEnvoi.ToString(C);
        return Encoding.UTF8.GetBytes(PourInfogreffe(document.InnerXml));
    }

    /// <summary>L'extrait d'un non-inscrit n'est pas garde en base : il part comme il est compose, sur une ligne.</summary>
    internal static byte[] FluxDuNonInscrit(XElement extrait)
    {
        var texte = new StringBuilder();
        using (var x = XmlWriter.Create(texte, new XmlWriterSettings { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.None })) extrait.WriteTo(x);
        return Encoding.UTF8.GetBytes(PourInfogreffe("<?xml version=\"1.0\" encoding=\"utf-8\"?><Dossier xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns=\""
            + ComposeurKbisXml.Espace + "\">" + texte.ToString()["<Dossier>".Length..]));
    }

    /// <summary>Cinq greffes migres d'un autre logiciel : leur numero d'envoi devait depasser le dernier qu'Infogreffe connaissait d'eux (EdiKbisXmlNiEdiSortant, FDDA 17552).</summary>
    private static int NumeroEnvoiNonInscrit(string greffe, int flux) => flux + greffe switch { "2002" or "0601" => 20_000_000, "1801" or "5802" => 10_000_000, "1304" => 12_000_000, _ => 0 };

    /// <summary>EdiKbisXmlEdiSortant.ExtraireRig et EdiKbisXmlNiEdiSortant.ExtraireRig : le flux dans la base commune, puis la marque « transmis » dans celle du greffe.</summary>
    private static async Task<string?> ExtraireKbisAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, string codeEdi, int id, ReglagesKbis reglages, ListesKbis? listes, DateTime le, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var flux = await FluxSortants.EcrireAsync(commune, tx, codeEdi, greffe, id, EtatsFluxSortant.Extrait, null, "XML", null, null, le, ct);
        byte[] octets;
        string reference, marque;
        if (codeEdi == CodeKbis)
        {
            var k = await LigneAsync(baseGreffe, """
                SELECT k.KBIS_XML, d.NumeroGestion, d.Siren, m.Denomination, p.Patronyme, p.NomUsage, p.Prenom, p.Prenoms, p.Civilite FROM v2.KBIS_XML AS k JOIN rcs.Dossier AS d ON d.Id = k.KBIS_ID_DSRCS
                LEFT JOIN rcs.InscritMoral AS m ON m.IdDossier = d.Id LEFT JOIN rcs.InscritPhysique AS p ON p.IdDossier = d.Id WHERE k.KBIS_ID_KBIS = @id
                """, id, ct) ?? throw new InvalidOperationException("le Kbis est introuvable");
            if (k.Vide("KBIS_XML")) throw new InvalidOperationException("le texte du Kbis n'est plus dans la base du greffe");
            octets = FluxDuKbis(k.Texte("KBIS_XML"), id);
            var nom = k.Vide("Denomination") ? await NomAsync(baseGreffe, k, ct) : k.Texte("Denomination");
            reference = $"NumeroEnvoi={id.ToString(C)};NumGestion={k.Texte("NumeroGestion")};Siren={(k.Texte("Siren") is { Length: > 0 } s ? s : "???")};Denomination={(nom.Length > 0 ? nom : "???")}";
            marque = "UPDATE v2.KBIS_XML SET KBIS_DATE_TRANSMISSION = @le WHERE KBIS_ID_KBIS = @id;";
        }
        else
        {
            var tables = await DossierKbis.LireNonInscritAsync(baseGreffe, id, ct) ?? throw new InvalidOperationException("le non-inscrit est introuvable");
            var (extrait, aVenir) = ComposeurKbisXml.ComposerNonInscrit(tables, listes!, greffe, reglages, le);
            var numero = NumeroEnvoiNonInscrit(greffe, flux).ToString(C);
            extrait.Element("Identifiant")!.Element("NumeroEnvoi")!.Value = numero;
            octets = FluxDuNonInscrit(extrait);
            var n = tables.Dossier;
            var nom = n.B("EstMorale") ? n.T("Denomination") : $"{(n.T("NomUsage").Length > 0 ? n.T("NomUsage") : n.T("Patronyme"))} {n.T("Prenoms")}".Trim();
            reference = $"NumeroEnvoi={numero};NumNonInscrit={n.T("NumeroGestion")};NumSiren={n.T("Siren")};Denomination={nom}";
            // Un jugement a venir : la procedure reste « a envoyer », l'extrait repart demain.
            marque = aVenir ? "" : """
                UPDATE pcol.ProcedureCollective SET pcol.ProcedureCollective.EstEnvoyeeInfogreffe = 1, pcol.ProcedureCollective.EnvoyeeInfogreffeLe = @le
                WHERE IdDossier = (SELECT IdDossier FROM rcs.NonInscrit WHERE Id = @id) OR pcol.ProcedureCollective.Id IN (SELECT a.IdProcedure FROM pcol.DebiteurEtendu AS a WHERE a.IdDossier = (SELECT IdDossier FROM rcs.NonInscrit WHERE Id = @id));
                """;
        }
        await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Flux = @x, Reference = @ref WHERE Id = @id;", ct, ("@x", octets), ("@id", flux), ("@ref", FluxEntrants.Couper(reference, FluxEntrants.LongueurReference)));
        // La marque ne se pose que si le flux est garde ; l'inverse (flux garde, marque perdue) reprend le meme flux au passage suivant.
        await using var txGreffe = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        if (marque.Length > 0) await ExecuterAsync(baseGreffe, txGreffe, marque, ct, ("@id", id), ("@le", le));
        await tx.CommitAsync(ct);
        await txGreffe.CommitAsync(ct);
        return null;
    }

    /// <summary>IPersonnePhysique.DesignationSansCivilite : « TRABAUD Aline née FRIBOURD ».</summary>
    private static async Task<string> NomAsync(SqlConnection baseGreffe, Ligne p, CancellationToken ct)
    {
        var (patronyme, usage, prenom) = (p.Texte("Patronyme"), p.Texte("NomUsage"), p.Texte("Prenom").Length > 0 ? p.Texte("Prenom") : p.Texte("Prenoms"));
        if (usage.Length == 0 || usage == patronyme || patronyme.Length == 0) return $"{(usage.Length > 0 ? usage : patronyme)} {prenom}".Trim();
        var feminin = await LigneAsync(baseGreffe, "SELECT EstSexeFeminin FROM ref.Civilite WHERE Code = @c", 0, ct, ("@c", p.Texte("Civilite"))) is { } c && c.Oui("EstSexeFeminin");
        return $"{usage} {prenom} {(feminin ? "née" : "né")} {patronyme}".Trim();
    }

    // ================================================================================================= 3. CONSTRUIRE

    private const string RacineKbis = "CDGF_DEMANDE_CENTRALISATION_DONNEES_GREFFES", TypePieceKbis = "PIJTX", TypeDocumentKbis = "XMLTC";

    /// <summary>EdiKbisXmlNiEdiSortant.ConstruireFichier : les Kbis, un fichier chacun, puis la demande qui les nomme. Rend aussi le refus du schema d'Infogreffe, s'il y en a un.</summary>
    internal static (byte[] Zip, string? Erreur) ZipDesKbis(string nom, GreffeInfogreffe codes, DateTime le, IReadOnlyList<FluxAReunir> flux, string schemas)
    {
        return ZipDeDemande(nom, codes, le, [.. flux.Select((f, i) => (DepotsInpi.Sequence(nom, i + 1, TypePieceKbis, "xml"), f.Flux, f.Id))], "DOSS_RCS", schemas);
    }

    /// <summary>Les pieces d'un envoi et la demande de centralisation qui les nomme, dans un zip.</summary>
    private static (byte[] Zip, string? Erreur) ZipDeDemande(string nom, GreffeInfogreffe codes, DateTime le, IReadOnlyList<(string Nom, byte[] Flux, int Id)> pieces, string typePiece, string schemas)
    {
        var (emetteur, date) = (codes.CodeClient + codes.CodeAbonne, le.ToString("s", C));
        var demande = new XElement(RacineKbis, new XAttribute(XNamespace.Xmlns + "xsd", "http://www.w3.org/2001/XMLSchema"), new XAttribute(XNamespace.Xmlns + "xsi", "http://www.w3.org/2001/XMLSchema-instance"),
            new XElement("version", "V2011.01"), new XElement("emetteur", emetteur), new XElement("destinataire", DestinataireKbis), new XElement("dateHeureGenerationXml", date), new XElement("commentaire"),
            new XElement("codeGreffeEdiEmetteur", "G" + codes.CodeGreffeExtelia),
            pieces.Select(p => new XElement("demandeCentralisation", new XElement("referenceCentralisation", new XElement("emetteurCentralisation", emetteur), new XElement(NoeudNumero, p.Id.ToString(C))),
                new XElement("dateHeureDemande", date), new XElement("pieceJointeXml", new XElement("codeTypePieceJointeXml", typePiece), new XElement("fichierPieceJointeXml", p.Nom)), new XElement("commentaire"))));
        byte[] octets = [.. "<?xml version=\"1.0\"?>\r\n"u8, .. Octets(demande)];
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (fichier, contenu) in pieces.Select(p => (p.Nom, p.Flux)).Append((DepotsInpi.Sequence(nom, 1, TypeDocumentKbis, "xml"), octets)))
            {
                using var entree = zip.CreateEntry(fichier).Open();
                entree.Write(contenu);
            }
        return (ms.ToArray(), Valider(octets, schemas, Path.Combine("KBisXml", "EDI", "cdgf_demande_centralisation_donnees_greffes.xsd")) is { } e ? "Erreur de parsing du doc technique xml : " + e : null);
    }

    /// <summary>RigSystem.GetXsdOrXsl : le schema porte par le reglage, cherche sous « KBisXml » (un dossier par version). Lu une fois par passage : il est long a charger.</summary>
    internal static XmlSchemaSet SchemaKbis(ReglagesKbis reglages, string schemas)
    {
        var dossier = Path.Combine(schemas, "KBisXml");
        var trouve = Directory.Exists(dossier) ? Directory.EnumerateFiles(dossier, reglages.Schema, SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault() : null;
        return DepotsInpi.Schemas(trouve ?? throw new InvalidOperationException($"Le schéma {reglages.Schema} est introuvable dans {dossier} : aucun Kbis n'est composé sans pouvoir être contrôlé."));
    }
}
