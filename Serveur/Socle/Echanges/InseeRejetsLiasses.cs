using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES LIASSES DU GREFFE QUE L'INSEE A REJETEES (EDI « INSEE_REJET_LIASSE », lot 30 du plan-9ec7f16d, 25/12/2026).
//
// SOURCE (RIG v2, origin/Development) : Edi\DLL\EdiMetier\EdiInseeRejetLiasse\InseeRejetLiasseEdiEntrant.cs, AmiFile.ReadLinesFromCsv, CfeLiasseXmlFile.GetCfeLiasseXmlFileByNumeroLiaison.
// L'INSEE envoie par courriel, chaque semaine, la liste nationale cumulative ; elle est posee a la main dans le dossier de reception. VIVANT : 72 fichiers et 2 486 messages de
// 09/2024 au 17/02/2026, 38 greffes (EDI_GREFFE_2025).
//   1. RECEVOIR : la premiere ligne est controlee, puis chaque greffe actif recoit les rejets de ses deux codes INSEE (« G3802 », et le meme + 50 : « G3852 » ; + 5 outre-mer) ;
//   2. INTEGRER : du message, les rejets du filtre du greffe (« Problème relatif au NIC/SIRET ») dont la liasse n'est PAS corrigee depuis : numero disparu, liasse a renvoyer, ou
//      renvoyee apres le rejet. Il en reste une liste CSV, gardee avec le message et envoyee au greffe par courriel ; aucune : aucun courriel.
// UNE ERREUR DE RECHERCHE garde la liasse dans la liste et se dit au journal, comme le courriel d'erreur de RIG v2.
// ============================================================

[XmlRoot("FichierRejetsLiasse")]
public sealed class FichierRejetsLiasse
{
    public string? Name;
    public RejetLiasse? Entete;
    [XmlElement("RejetsLiasse")] public List<RejetLiasse> RejetsLiasse = [];

    private static readonly XmlSerializer Serialiseur = new(typeof(FichierRejetsLiasse));

    public byte[] Octets()
    {
        using var ms = new MemoryStream();
        using (var w = XmlWriter.Create(ms, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", NewLineHandling = NewLineHandling.None, Encoding = new UTF8Encoding(false) }))
        {
            var espaces = new XmlSerializerNamespaces([new("xsd", "http://www.w3.org/2001/XMLSchema"), new("xsi", "http://www.w3.org/2001/XMLSchema-instance")]);
            Serialiseur.Serialize(w, this, espaces);
        }
        return ms.ToArray();
    }

    public static FichierRejetsLiasse Lire(byte[] xml)
    {
        using var r = new XmlTextReader(new MemoryStream(xml)) { DtdProcessing = DtdProcessing.Prohibit, Normalization = false, WhitespaceHandling = WhitespaceHandling.Significant };
        return (FichierRejetsLiasse)Serialiseur.Deserialize(r)!;
    }
}

public sealed class RejetLiasse
{
    public string? CodeGreffeInsee, NumLiasse, Siren, DateReception, MotifRejet, TypologieRejet;
}

public static class RejetsLiassesInsee
{
    public const string Code = "INSEE_REJET_LIASSE";

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    private const string Entete = "\"Numéro de formalité\";\"SIREN\";\"Greffe\";\"Date de réception\";\"Motif de rejet\";\"Typologie du rejet\"";

    /// <summary>Les filtres de RIG v2 (EDI_ENTRANT_PARAMETRE, « Crit… ») et les typologies de l'INSEE qu'ils retiennent.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Filtres = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["CritActivite"] = ["Problème relatif à l'activité"], ["CritAutre"] = ["Autre difficulté"], ["CritEvtNonDecla"] = ["Evénement non déclaratif"],
        ["CritGeo"] = ["Géographie (code géographique, libellé de commune, adresse)"], ["CritInfoManqAncEtab"] = ["Information manquante sur l'ancien établissement"],
        ["CritInfoManqImmatPri"] = ["Information manquante sur les immatriculations principales de l'entreprise"], ["CritNicSiret"] = ["Problème relatif au NIC/SIRET"],
        ["CritNicSiretOuSiren"] = ["Problème relatif au NIC/SIRET", "Problème relatif au SIREN"], ["CritRedondante"] = ["Formalité redondante"], ["CritSiren"] = ["Problème relatif au SIREN"],
    };

    /// <summary>_GetCodesGreffeInseeWithGToTest : le code du greffe a l'INSEE, et celui de ses liasses correctives (+ 50 ; + 5 outre-mer).</summary>
    internal static string[] Codes(string greffe, string codeInsee)
        => ["G" + codeInsee, "G" + codeInsee[..2] + (int.Parse(codeInsee[2..], C) + (greffe is "9711" or "9712" or "9741" or "9761" ? 5 : 50)).ToString(C)];

    /// <summary>AmiFile.ReadLinesFromCsv : une ligne court jusqu'a un nombre pair de guillemets ; une ligne vide finit le fichier.</summary>
    private static List<string> LignesCsv(byte[] contenu)
    {
        using var lecteur = new StreamReader(new MemoryStream(contenu));
        var lignes = new List<string>();
        while (true)
        {
            var ligne = new StringBuilder(lecteur.ReadLine());
            var impair = ligne.ToString().Count(c => c == '"') % 2 != 0;
            while (impair && lecteur.ReadLine() is { } suite)
            {
                ligne.Append("\r\n").Append(suite);
                impair ^= suite.Count(c => c == '"') % 2 != 0;
            }
            if (string.IsNullOrWhiteSpace(ligne.ToString())) return lignes;
            lignes.Add(ligne.ToString());
        }
    }

    private static List<string> Blocs(string ligne, char separateur)
    {
        var (blocs, dedans, debut) = (new List<string>(), false, 0);
        for (var i = 0; i < ligne.Length; i++)
            if (ligne[i] == '"') dedans = !dedans;
            else if (ligne[i] == separateur && !dedans) { blocs.Add(ligne[debut..i]); debut = i + 1; }
        blocs.Add(ligne[debut..]);
        return blocs;
    }

    /// <summary>_CleanString : sans guillemets ni caracteres de commande interdits en XML.</summary>
    private static string Propre(string bloc)
        => new([.. bloc.Replace("\"", "", StringComparison.Ordinal).Replace("&#x1;", "", StringComparison.Ordinal).Replace("&#xC;", "", StringComparison.Ordinal).Replace("&#x1b;", "", StringComparison.Ordinal)
            .Replace("&#x1f;", "", StringComparison.Ordinal).Replace("&#x15;", "", StringComparison.Ordinal).Where(c => c is not ('\0' or '\x01' or '\x0C' or '\x1b' or '\x1f' or '\x15'))]);

    /// <summary>L'en-tete puis les rejets du fichier ; leve <see cref="InvalidDataException"/> si ce n'est pas la liste attendue.</summary>
    internal static List<RejetLiasse> Lire(byte[] contenu)
    {
        var lignes = LignesCsv(contenu);
        var attendues = new[] { Entete, Entete.Replace("\"", ""), Entete.Replace(';', ','), Entete.Replace("\"", "").Replace(';', ',') };
        if (lignes.Count == 0 || !attendues.Contains(lignes[0])) throw new InvalidDataException("la première ligne n'est pas celle de la liste des liasses rejetées de l'INSEE");
        var separateur = Blocs(lignes[0], ';').Count > 1 ? ';' : ',';
        var rejets = new List<RejetLiasse>(lignes.Count);
        for (var i = 0; i < lignes.Count; i++)
        {
            var b = Blocs(lignes[i], separateur);
            if (b.Count != 6) throw new InvalidDataException($"ligne {i.ToString(C)} : {b.Count.ToString(C)} colonnes au lieu de 6");
            rejets.Add(new RejetLiasse { NumLiasse = Propre(b[0]), Siren = Propre(b[1]), CodeGreffeInsee = Propre(b[2]), DateReception = Propre(b[3]), MotifRejet = Propre(b[4]), TypologieRejet = Propre(b[5]) });
        }
        return rejets;
    }

    /// <summary>TraiterFichier : un message par greffe qui a des rejets. <paramref name="codesInsee"/> : le code INSEE de chaque greffe actif.</summary>
    public static async Task<(bool Pris, IReadOnlyList<string> Messages)> RecevoirAsync(SqlConnection commune, string nom, byte[] contenu, string? origine, IReadOnlyDictionary<string, string> codesInsee, DateTime le, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("SELECT TOP (1) Id FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND Etat = @traite AND HASHBYTES('SHA2_256', Contenu) = @h;", commune, tx))
        {
            deja.Parameters.AddWithValue("@edi", Code);
            deja.Parameters.AddWithValue("@traite", EtatsFichierEntrant.Traite);
            deja.Parameters.AddWithValue("@h", SHA256.HashData(contenu));
            if (await deja.ExecuteScalarAsync(ct) is int id) return (false, [$"{Code} : le fichier {nom} a déjà été reçu (fichier {id.ToString(C)}), il n'est pas repris"]);
        }
        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, Code, nom, "CSV", contenu, EtatsFichierEntrant.Recu, le, origine, null, null, ct);
        string? erreur = null;
        try
        {
            var rejets = Lire(contenu);
            foreach (var (greffe, insee) in codesInsee.OrderBy(c => c.Key, StringComparer.Ordinal))
            {
                var codes = Codes(greffe, insee);
                var siens = rejets.Where(r => codes.Contains(r.CodeGreffeInsee)).ToList();
                if (siens.Count == 0) continue;
                await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, Code, greffe, "XML", new FichierRejetsLiasse { Name = nom, Entete = rejets[0], RejetsLiasse = siens }.Octets(), null,
                    new ParametresV2().Fixer("NbRejets", siens.Count.ToString(C)).Fixer("NomFichierReçu", nom).ToString(), le, ct);
            }
        }
        catch (InvalidDataException e) { erreur = $"Impossible de charger le fichier {nom} : {e.Message}"; }
        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, le, null, null, ct);
        await tx.CommitAsync(ct);
        return (erreur is null, erreur is null ? [] : [$"{Code} : {erreur}"]);
    }

    /// <summary>La liste d'un filtre : ses rejets retenus, ceux qui restent a corriger, et son fichier.</summary>
    public sealed record ListeARendre(string Filtre, string Nom, int Selectionnes, int Exportes, byte[] Contenu)
    {
        public string Reference => $"{(Filtre.Length == 0 ? "AucunCrit" : Filtre)}_Sel_{Selectionnes.ToString(C)}_Exp_{Exportes.ToString(C)}";
    }

    /// <summary>_CreateFileToSend pour chaque filtre (aucun : tous les rejets). <paramref name="avertissements"/> : les liasses gardees faute de pouvoir les retrouver.</summary>
    internal static async Task<List<ListeARendre>> ListesAsync(SqlConnection baseGreffe, string greffe, FichierRejetsLiasse fichier, IReadOnlyList<string> filtres, List<string> avertissements, CancellationToken ct)
    {
        static string Cellules(RejetLiasse r, string q) => $"\"{r.NumLiasse}\";{q}{r.Siren}{q};\"{r.CodeGreffeInsee}\";{q}{r.DateReception}{q};\"{r.MotifRejet}\";\"{r.TypologieRejet}\"";
        var listes = new List<ListeARendre>();
        foreach (var filtre in filtres.Count == 0 ? [""] : filtres)
        {
            var retenus = filtre.Length == 0 ? fichier.RejetsLiasse : [.. fichier.RejetsLiasse.Where(r => Filtres[filtre].Contains(r.TypologieRejet))];
            var restants = new List<RejetLiasse>();
            foreach (var r in retenus)
            {
                var (corrigee, erreur) = await CorrigeeAsync(baseGreffe, r, ct);
                if (corrigee) continue;
                restants.Add(r);
                if (erreur is not null) avertissements.Add($"{Code} : la liasse {r.NumLiasse} du greffe {greffe} reste dans la liste à corriger : {erreur}");
            }
            var texte = string.Join("\r\n", restants.Select(r => Cellules(r, "")).Prepend(Cellules(fichier.Entete!, "\"")));
            listes.Add(new ListeARendre(filtre, $"{greffe}_{(filtre.Length == 0 ? "" : filtre + "_")}{fichier.Name}", retenus.Count, restants.Count, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(texte)]));
        }
        return listes;
    }

    /// <summary>_IsLiasseDejaCorrige : la liasse a disparu, attend son nouvel envoi, n'est pas pour l'INSEE, ou a ete renvoyee apres le rejet.</summary>
    internal static async Task<(bool Corrigee, string? Erreur)> CorrigeeAsync(SqlConnection baseGreffe, RejetLiasse rejet, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @passages int = (SELECT COUNT(*) FROM rcs.PassageCfe WHERE NumeroLiaison = @n), @action int, @liasse int, @corrections int = 0, @avecLiasse int = 0;
            IF @passages = 1
            BEGIN
                SELECT TOP (1) @action = a.Id FROM rcs.PassageCfe AS p JOIN rcs.Action AS a ON a.IdPassageCfe = p.Id WHERE p.NumeroLiaison = @n ORDER BY a.Id;
                SELECT TOP (1) @liasse = f.LIAFILE_ID_LIAFILE FROM v2.CFE_LIASSE_XML_FILE AS f WHERE f.LIAFILE_ID_ACTRC = @action
                    AND NOT EXISTS (SELECT 1 FROM v2.PASSAGE_CFE_COR AS c WHERE c.PSFCO_ID_LIAFILE = f.LIAFILE_ID_LIAFILE) ORDER BY f.LIAFILE_DATE_CREATION DESC, f.LIAFILE_ID_LIAFILE DESC;
            END
            ELSE IF @passages = 0
            BEGIN
                SELECT @corrections = COUNT(*), @avecLiasse = COUNT(PSFCO_ID_LIAFILE), @liasse = MAX(PSFCO_ID_LIAFILE) FROM v2.PASSAGE_CFE_COR WHERE PSFCO_NUM_LIAISON = @n;
                IF NOT EXISTS (SELECT 1 FROM v2.CFE_LIASSE_XML_FILE WHERE LIAFILE_ID_LIAFILE = @liasse) SET @liasse = NULL;
            END;
            SELECT @passages, @action, @liasse, @corrections, @avecLiasse, i.Trouve, i.LIAXML_ETAT, i.LIAXML_DATE_ENVOI
            FROM (SELECT 1 AS Un) AS u LEFT JOIN (SELECT TOP (1) 1 AS Trouve, LIAXML_ETAT, LIAXML_DATE_ENVOI FROM v2.CFE_LIASSE_XML WHERE LIAXML_ID_LIAFILE = @liasse AND LIAXML_DESTINATAIRE LIKE 'D%' ORDER BY LIAXML_ID_LIAXML) AS i ON 1 = 1;
            """, baseGreffe);
        cmd.Parameters.AddWithValue("@n", rejet.NumLiasse ?? "");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        var (passages, corrections, avecLiasse) = (r.GetInt32(0), r.GetInt32(3), r.GetInt32(4));
        if (passages > 1) return (false, "plusieurs passages au centre de formalités portent ce numéro");
        if (r.IsDBNull(2))
        {
            if (passages == 1) return (false, r.IsDBNull(1) ? "le passage au centre de formalités n'a pas d'action" : "l'action de cette formalité n'a pas de liasse");
            return avecLiasse == 1 ? (false, "la liasse de la correction est introuvable") : avecLiasse > 1 ? (false, "plusieurs corrections portent ce numéro") : (true, null);
        }
        if (passages == 0 && corrections > 1 && avecLiasse > 1) return (false, "plusieurs corrections portent ce numéro");
        if (r.IsDBNull(5) || !r.IsDBNull(6) && r.GetString(6) == "AEnvoyer") return (true, null);
        if (!DateTime.TryParseExact(rejet.DateReception, "yyyy-MM-dd", C, DateTimeStyles.None, out var recue)) return (false, $"date de réception illisible ({rejet.DateReception})");
        return (!r.IsDBNull(7) && recue < r.GetDateTime(7), null);
    }

    /// <summary>IntegrerRig : les listes a corriger de chaque message, gardees avec lui, et le courriel du greffe s'il en reste.</summary>
    internal static async Task<(IReadOnlyList<string> Erreurs, IReadOnlyList<CourrielEchange> Courriels)> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, IReadOnlyList<string> filtres, Func<DateTime> horloge, CancellationToken ct)
    {
        var (erreurs, courriels) = (new List<string>(), new List<CourrielEchange>());
        if (filtres.FirstOrDefault(f => !Filtres.ContainsKey(f)) is { } inconnu) throw new InvalidOperationException($"« {inconnu} » n'est pas un filtre des rejets de l'INSEE ({string.Join(", ", Filtres.Keys)}).");
        foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, Code, greffe, ct))
        {
            try
            {
                var listes = await ListesAsync(baseGreffe, greffe, FichierRejetsLiasse.Lire(flux.Flux ?? []), filtres, erreurs, ct);
                var le = horloge();
                var pleines = listes.Where(l => l.Exportes > 0).ToList();
                await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
                {
                    foreach (var l in pleines) await FluxEntrants.AjouterPieceAsync(commune, tx, flux.Id, l.Nom, "CSV", l.Reference, l.Contenu, le, ct);
                    await tx.CommitAsync(ct);
                }
                await FluxEntrants.FinirFluxAsync(commune, flux.Id, EtatsFluxEntrant.Integre, null,
                    new ParametresV2(flux.Reference).Fixer("Export_" + le.ToString("yyyyMMddHHmmss", C), string.Join("|", listes.Select(l => l.Reference))).ToString(), null, le, ct);
                if (pleines.Count > 0) courriels.Add(Courriel(greffe, flux.Id, pleines));
            }
            catch (Exception e) when (e is InvalidOperationException or XmlException)
            {
                await FluxEntrants.FinirFluxAsync(commune, flux.Id, EtatsFluxEntrant.ErreurIntegration, null, flux.Reference, e.Message, horloge(), ct);
                erreurs.Add($"{Code} : message {flux.Id.ToString(C)} du greffe {greffe} : {e.Message}");
            }
        }
        return (erreurs, courriels);
    }

    /// <summary>_SendMail, mots de RIG v2.</summary>
    internal static CourrielEchange Courriel(string greffe, int flux, IReadOnlyList<ListeARendre> listes)
    {
        var criteres = string.Join("\r\n", listes.Where(l => l.Filtre.Length > 0).Select(l => $"- {l.Filtre} : {string.Join(" ou ", Filtres[l.Filtre])}"));
        return new(DestinataireEchange.Greffe, $"Rejets INSEE des liasses - Greffe {greffe} - Id de traitement Amitel : {flux.ToString(C)}",
            $"Bonjour,\r\n\r\nVous trouverez ci-joint à ce message, {(listes.Count > 1 ? "les listes" : "la liste")} des liasses rejetées par l'INSEE{(criteres.Length == 0 ? "." : " au(x) motif(s) suivant(s) :\r\n" + criteres)}\r\n\r\n"
            + "Vous souhaitant bonne réception, veuillez agréer, l’expression de notre respectueuse considération.\r\n\r\nLe service support Amitel.") { Pieces = [.. listes.Select(l => new PieceCourriel(l.Nom, l.Contenu))] };
    }
}

/// <summary>
/// LES FICHIERS DE L'INSEE, poses a la main dans leurs dossiers (l'INSEE les envoie par courriel) : les liasses rejetees et la liste annuelle des micro-entrepreneurs sortis du dispositif
/// (InseeListeAnnuelle.cs). Éteint tant que « Echanges:Insee:Greffes » est vide. Par greffe : « Echanges:Insee:&lt;greffe&gt;:CodeInsee » et, pour le courriel,
/// « Echanges:Insee:CourrielExpediteur » et « Echanges:Insee:&lt;greffe&gt;:CourrielInfo ». « Echanges:Insee:Filtres » : CritNicSiret par défaut, celui de RIG v2.
/// </summary>
public sealed class EchangeInsee(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, ServiceCourriels? courriels = null, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string Section = "Echanges:Insee", CleGreffes = Section + ":Greffes", CleRejets = Section + ":DossierRejets", CleListes = Section + ":DossierListesAnnuelles", CleFiltres = Section + ":Filtres",
        NomTraitement = "echanges-insee", ChargeRecevoir = "recevoir-rejets", ChargeIntegrer = "integrer-rejets", ChargeListe = "liste-annuelle";

    public override string Nom => NomTraitement;

    private static List<string> EnAttente(string? dossier) => dossier is not null && Directory.Exists(dossier)
        ? [.. Directory.EnumerateFiles(dossier).Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)] : [];

    private string CodeInsee(string greffe) => Configuration[$"{Section}:{greffe}:CodeInsee"] is { Length: 4 } c && c.All(char.IsAsciiLetterOrDigit) ? c
        : throw new InvalidOperationException($"{Section}:{greffe}:CodeInsee doit donner les quatre caractères du code du greffe à l'INSEE (CODE_GREFFE.CodeGreffeInsee de la base EDI de RIG v2).");

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var dues = new List<string>();
        if (greffe.Code == (await ActifsAsync(ct)).FirstOrDefault())
        {
            if (EnAttente(Dossier(CleRejets)).Count > 0) dues.Add(ChargeRecevoir);
            if (EnAttente(Dossier(CleListes)).Count > 0) dues.Add(ChargeListe);
        }
        if (await FluxEntrants.FluxAIntegrerAsync(cn, RejetsLiassesInsee.Code, greffe.Code, ct)) dues.Add(ChargeIntegrer);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge == ChargeIntegrer)
        {
            await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
            var filtres = (Configuration[CleFiltres] ?? "CritNicSiret").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var (messages, envois) = await RejetsLiassesInsee.IntegrerAsync(cn, baseGreffe, greffe, filtres, Maintenant, ct);
            var adresses = new AdressesEchange(Configuration[$"{Section}:CourrielExpediteur"], Configuration[$"{Section}:{greffe}:CourrielInfo"], null, null, null);
            return [.. messages, .. await CourrielsEchanges.EnvoyerAsync(courriels, greffe, "INSEE", adresses, envois, ct)];
        }
        if (charge is not (ChargeRecevoir or ChargeListe)) throw ChargeInconnue(charge);
        var (erreurs, actifs) = (new List<string>(), await ActifsAsync(ct));
        foreach (var fichier in EnAttente(Dossier(charge == ChargeRecevoir ? CleRejets : CleListes)))
        {
            byte[] contenu;
            try { contenu = await File.ReadAllBytesAsync(fichier, ct); }
            catch (IOException) { continue; }   // encore en cours d'écriture : au passage suivant
            var nom = Path.GetFileName(fichier);
            var (pris, messages) = charge == ChargeRecevoir
                ? await RejetsLiassesInsee.RecevoirAsync(cn, nom, contenu, fichier, actifs.ToDictionary(a => a, CodeInsee), Maintenant(), ct)
                : await ListeAnnuelleInsee.RecevoirAsync(cn, Catalogue, nom, contenu, fichier, actifs, Maintenant(), ct);
            erreurs.AddRange(messages);
            var rangement = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(fichier)!, pris ? TransportFichiers.DossierTraites : TransportFichiers.DossierRejetes)).FullName;
            File.Move(fichier, Path.Combine(rangement, nom), overwrite: true);
        }
        return erreurs;
    }
}
