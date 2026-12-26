using System.Data;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Series;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Passage;

/// <summary>Les etapes du passage d'un greffe, dans l'ordre ou elles se jouent (SOC-024 CA02).</summary>
public static class EtapesPassage
{
    /// <summary>Lecture seule : le feu du greffe (<see cref="Feu"/>). Un manque ici ne touche rien.</summary>
    public const string ControlesAvant = "controles-avant";
    /// <summary>Les 7 chaines signees de la V3 ouvertes (SOC-018), avant toute reprise.</summary>
    public const string Chaines = "chaines";
    /// <summary>Les reglages du greffe (SOC-003), ses comptes et leurs droits (SOC-002) : l'import ne les porte pas.</summary>
    public const string Comptes = "comptes";
    /// <summary>L'import a sens unique dans le modele neuf (Serveur/Import/MoteurImport.cs).</summary>
    public const string Import = "import";
    /// <summary>Les compteurs legaux a leur derniere valeur (num.Reprendre, NUM-005).</summary>
    public const string Compteurs = "compteurs";
    /// <summary>La base commune de RIG v2 : parametres d'echange du greffe, bases VidiGED, tables des ecrans communs (REC-001, REC-016).</summary>
    public const string Echanges = "echanges";
    /// <summary>Les gabarits REDA (SOC-064) et les modeles d'edition en lot (EDI-106) du greffe.</summary>
    public const string Gabarits = "gabarits";
    /// <summary>Les pieces numerisees, de VidiGED a la GED de la V3 (Serveur/Import/ImportPiecesNumerisees.cs).</summary>
    public const string Pieces = "pieces";
    /// <summary>RIG v2 et la V3 comparees : valeurs importees, reglages, comptes, compteurs, pieces, chaines.</summary>
    public const string ControleEcarts = "controle-ecarts";
    /// <summary>La base RIG v2 mise en lecture seule, puis TOUT le controle rejoue sur elle : rien n'y a ete ecrit depuis.</summary>
    public const string Archive = "archive";
    /// <summary>Le catalogue, en une ecriture : le greffe est passe. Le point de non-retour, en dernier.</summary>
    public const string Ouverture = "ouverture";
    /// <summary>Apres un echec : la base RIG v2 rouverte en ecriture (SOC-024 CA03).</summary>
    public const string Reouverture = "reouverture";

    public static readonly IReadOnlyList<string> Ordre =
        [ControlesAvant, Chaines, Comptes, Import, Compteurs, Echanges, Gabarits, Pieces, ControleEcarts, Archive, Ouverture];
}

/// <summary>Ce que devient un greffe au bout de son passage.</summary>
public static class IssuesPassage
{
    /// <summary>Passe a la V3 (code 0).</summary>
    public const string Passe = "passe";
    /// <summary>Une etape a echoue ; le greffe travaille toujours dans RIG v2 (code 1). Relancer reprend.</summary>
    public const string ResteV2 = "reste-v2";
    /// <summary>Feu rouge, rien n'a ete touche (code 2).</summary>
    public const string Refuse = "refuse";
    /// <summary>Une etape a echoue ET la base RIG v2 n'a pas pu etre rouverte : intervention de l'exploitant (code 4).</summary>
    public const string RigV2Fermee = "rig-v2-fermee";

    public static int Code(string issue) => issue switch { Passe => 0, ResteV2 => 1, Refuse => 2, _ => 4 };
}

/// <summary>Une etape jouee : son nom, son debut (UTC), sa duree, son etat (faite, echec, non jouee) et ce qu'elle a constate.</summary>
public sealed record EtapeJouee(string Nom, DateTime DebutUtc, long DureeMs, string Etat, string Detail);

/// <summary>Un ecart trouve par un comparateur (donnees, reglages, comptes, numeros, pieces) : SOC-025 CA02.</summary>
public sealed record EcartPassage(string Comparateur, string Detail);

/// <summary>
/// Le rapport du passage d'un greffe : la ligne du tableau de bord du jour J (SOC-024 CA06) et la ligne d'une
/// repetition generale (SOC-025 CA02). Ecrit en JSON apres chaque etape quand un fichier est donne.
/// </summary>
public sealed class RapportPassage
{
    public string Greffe { get; set; } = "";
    public string Nom { get; set; } = "";
    public bool EstOutreMer { get; set; }
    public string? Fuseau { get; set; }
    public string? Serveur { get; set; }
    public string? BaseV2 { get; set; }
    public string? BaseV3 { get; set; }
    /// <summary>L'heure de passage, heure LOCALE du greffe, et la meme en UTC.</summary>
    public DateTime? PassageLocal { get; set; }
    public DateTime? PassageUtc { get; set; }
    public DateTime DebutUtc { get; set; }
    public DateTime? FinUtc { get; set; }
    public long DureeMs { get; set; }
    public string Issue { get; set; } = "";
    public string? Motif { get; set; }
    public List<EtapeJouee> Etapes { get; set; } = [];
    public List<EcartPassage> Ecarts { get; set; } = [];
    public List<string> Erreurs { get; set; } = [];
    /// <summary>Ce qui reste a savoir bien que rien n'empeche le passage (un modele absent, une piece que RIG v2 n'ouvre pas non plus).</summary>
    public List<string> Reserves { get; set; } = [];
    /// <summary>Le dernier import (imp.Import de la base V3) et ses lignes ecrites.</summary>
    public int? IdImport { get; set; }
    public long? LignesImportees { get; set; }

    /// <summary>La derniere etape faite : ce que montre le tableau de bord du jour J.</summary>
    public string? DerniereEtapeFaite => Etapes.LastOrDefault(e => e.Etat == EtatsEtape.Faite && e.Nom != EtapesPassage.Reouverture)?.Nom;

    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public string EnJson() => JsonSerializer.Serialize(this, Json);
    public static RapportPassage Lire(string fichier) => JsonSerializer.Deserialize<RapportPassage>(File.ReadAllText(fichier), Json)
        ?? throw new InvalidDataException($"{fichier} : rapport de passage vide.");
}

public static class EtatsEtape
{
    public const string Faite = "faite";
    public const string Echec = "echec";
    public const string NonJouee = "non jouee";
}

/// <summary>Une etape a echoue : son motif, en clair.</summary>
public sealed class EchecEtape(string message) : Exception(message);

/// <param name="Commune">La base commune du site (catalogue des greffes, SOC-007) : c'est la qu'on trouve les deux
/// bases du greffe, leur instance et son fuseau.</param>
/// <param name="CodeGreffe">Le greffe qui passe.</param>
public sealed record OptionsPassage(string Commune, string CodeGreffe)
{
    /// <summary>Comment s'authentifier aupres de l'instance du greffe (Greffes:Authentification de la partie serveur).</summary>
    public string Authentification { get; init; } = CatalogueGreffes.AuthentificationParDefaut;
    /// <summary>La cle de signature des chaines du greffe (SOC-018) : celle du compte de service de la partie serveur.</summary>
    public required ICoffreCles Coffre { get; init; }
    /// <summary>L'heure de passage, heure LOCALE du greffe ; null = celle du catalogue, sinon maintenant (a la minute).</summary>
    public DateTime? PassageLocal { get; init; }
    public string Auteur { get; init; } = $@"{Environment.UserDomainName}\{Environment.UserName}";
    /// <summary>Sans lui, le catalogue, l'instance du greffe et la base commune de RIG v2 doivent etre sur CE poste : un agent qui lance l'outil d'ici
    /// n'ecrit jamais sur SQL-DEV, SQL-PROD ni un serveur de greffe.</summary>
    public bool Exploitation { get; init; }
    /// <summary>Un essai sur des copies : les tables de RIG v2 que rien n'importe encore deviennent une reserve au lieu d'un refus. Refuse avec <see cref="Exploitation"/>.</summary>
    public bool Essai { get; init; }

    // Les entrees qui ne sont pas dans la base du greffe : chacune par un reglage.
    /// <summary>La base commune de RIG v2 (COMMUN_RIG), celle de l'impression et du wiki : reglages RepriseCommune:CommunV2, ImpressionV2, WikiV2.</summary>
    public SourcesCommunes Sources { get; init; } = new(null, null, null);
    /// <summary>Les fichiers VidiGED vus d'ailleurs que du serveur de RIG v2 (une copie) ; null : les chemins ecrits dans VidiGED.</summary>
    public ImportPiecesNumerisees.Supports? Supports { get; init; }
    /// <summary>Combien de pieces au support perdu l'exploitant accepte : un partage de fichiers coupe les rendrait toutes illisibles, il faut donc un nombre.</summary>
    public int PiecesIllisibles { get; init; }
    /// <summary>Le dossier des gabarits REDA du greffe ; null : celui de RIG v2.</summary>
    public string? GabaritsReda { get; init; }
    /// <summary>Le dossier des modeles d'edition en lot du greffe, et celui des greffes qui n'ont pas le leur ; null : ceux de RIG v2.</summary>
    public string? ModelesLotUn { get; init; }
    public string? ModelesCommuns { get; init; }

    /// <summary>Repetition generale seulement (SOC-024 T06) : l'etape qui echoue expres, pour prouver que le greffe reste dans RIG v2.</summary>
    public string? EchecSimule { get; init; }
    /// <summary>Ce qui se passe dans RIG v2 pendant le passage (un agent qui travaille encore), joue apres chaque etape faite : le banc s'en sert.</summary>
    public Func<string, CancellationToken, Task>? ApresEtape { get; init; }
    public Action<string>? Suivre { get; init; }
    /// <summary>Ecrit le rapport JSON apres chaque etape (tableau de bord du jour J, SOC-024 CA06).</summary>
    public string? FichierRapport { get; init; }
    public int TailleLot { get; init; } = 10_000;

    public CatalogueGreffes Catalogue() => new(new BaseRig(Commune), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        [CatalogueGreffes.CleAuthentification] = Authentification,
    }).Build());
}

/// <summary>
/// LE PASSAGE D'UN GREFFE A LA V3, A SENS UNIQUE (SOC-024 T02 ; refait le 25/12/2026, lot 8 du plan-30d57fd7, sur la decision du 21/12/2026 : ni recopie, ni beta, ni
/// retour vers RIG v2). Il se joue greffe par greffe, RIG v2 ferme aux agents (la nuit) : <see cref="EtapesPassage"/> dit les etapes, dans l'ordre.
///
/// LE GREFFE RESTE SUR RIG v2 JUSQU'A LA DERNIERE ETAPE. La base RIG v2 n'est jamais ecrite : elle est lue, puis mise en lecture seule. Un echec la rouvre, et rien
/// d'autre n'a change pour les agents : le catalogue n'est ecrit qu'a la fin, en une fois (<see cref="CatalogueGreffes.OuvrirAuxAgentsAsync"/>).
///
/// UNE ETAPE COUPEE SE RELANCE PAR LA MEME COMMANDE, dans la meme base V3. Chaque etape regarde d'abord ce qui est deja la : les chaines ouvertes le restent, l'import
/// n'ajoute que ses tables manquantes puis se compare, les compteurs ne se reprennent que si RIG v2 a numerote depuis, une piece deja copiee n'est pas relue. Ce que
/// chaque etape a lu de RIG v2 est garde en empreinte (soc.PassageEtape, SOC-208).
///
/// RIEN NE SE PERD ENTRE L'IMPORT ET LA COUPURE. L'import lit un instantane : ce qu'un agent ecrirait apres n'y serait pas. Le controle des ecarts est donc rejoue en
/// entier APRES la mise en lecture seule ; un seul ecart rouvre RIG v2 et arrete le passage.
///
/// La base V3 gardee d'un passage manque n'est jamais ouverte aux agents : elle sert a la relance, ou se recree (RigV3.Migrations --creer).
/// </summary>
public static class MoteurPassage
{
    public static async Task<RapportPassage> PasserAsync(OptionsPassage o, CancellationToken ct = default)
    {
        var chrono = Stopwatch.StartNew();
        var r = new RapportPassage { Greffe = o.CodeGreffe, DebutUtc = DateTime.UtcNow };
        await using var e = new Etapes(o, r);

        async Task Etape(string nom, Func<Task<string>> action)
        {
            var debut = DateTime.UtcNow;
            var sw = Stopwatch.StartNew();
            o.Suivre?.Invoke($"{debut:HH:mm:ss} {nom} ...");
            try
            {
                ct.ThrowIfCancellationRequested();
                if (string.Equals(o.EchecSimule, nom, StringComparison.OrdinalIgnoreCase))
                    throw new EchecEtape($"echec simule a l'etape « {nom} » (repetition generale, SOC-024 T06)");
                var detail = await action();
                r.Etapes.Add(new EtapeJouee(nom, debut, sw.ElapsedMilliseconds, EtatsEtape.Faite, detail));
                o.Suivre?.Invoke($"{DateTime.UtcNow:HH:mm:ss} {nom} : faite — {detail}");
                // Ce qui se passe dans RIG v2 pendant le passage : s'il echoue, le passage s'arrete, comme pour une etape.
                if (o.ApresEtape is not null) await o.ApresEtape(nom, ct);
            }
            // Une annulation aussi laisse le greffe sur RIG v2, sa base rouverte : elle se traite comme un echec, et se dit.
            catch (Exception x)
            {
                var motif = x is OperationCanceledException ? "arret demande" : x.Message;
                r.Etapes.RemoveAll(j => j.Nom == nom);
                r.Etapes.Add(new EtapeJouee(nom, debut, sw.ElapsedMilliseconds, EtatsEtape.Echec, motif));
                o.Suivre?.Invoke($"{DateTime.UtcNow:HH:mm:ss} {nom} : ECHEC — {motif}");
                throw new EchecEtape($"{nom} : {motif}");
            }
            finally { Ecrire(o, r); }
        }

        try
        {
            await Etape(EtapesPassage.ControlesAvant, () => e.ControlerAvantAsync(ct));
        }
        catch (EchecEtape x)
        {
            // Un passage coupe a pu laisser RIG v2 en lecture seule : meme refuse, le greffe doit pouvoir y travailler.
            return Finir(r, chrono, await e.RouvrirAsync() ? IssuesPassage.Refuse : IssuesPassage.RigV2Fermee, x.Message, o);
        }

        try
        {
            await Etape(EtapesPassage.Chaines, () => e.OuvrirChainesAsync(ct));
            await Etape(EtapesPassage.Comptes, () => e.ReprendreComptesAsync(ct));
            await Etape(EtapesPassage.Import, () => e.ImporterAsync(ct));
            await Etape(EtapesPassage.Compteurs, () => e.ReprendreCompteursAsync(ct));
            await Etape(EtapesPassage.Echanges, () => e.ReprendreEchangesAsync(ct));
            await Etape(EtapesPassage.Gabarits, () => e.ReprendreGabaritsAsync(ct));
            await Etape(EtapesPassage.Pieces, () => e.ReprendrePiecesAsync(ct));
            await Etape(EtapesPassage.ControleEcarts, () => e.ControlerEcartsAsync(ct));
            await Etape(EtapesPassage.Archive, () => e.ArchiverAsync(ct));
            await Etape(EtapesPassage.Ouverture, () => e.OuvrirAuxAgentsAsync(ct));
            return Finir(r, chrono, IssuesPassage.Passe, null, o);
        }
        catch (EchecEtape x)
        {
            foreach (var reste in EtapesPassage.Ordre.Where(n => r.Etapes.All(j => j.Nom != n)))
                r.Etapes.Add(new EtapeJouee(reste, DateTime.UtcNow, 0, EtatsEtape.NonJouee, ""));
            r.Erreurs.Add(x.Message);
            return Finir(r, chrono, await e.RouvrirAsync() ? IssuesPassage.ResteV2 : IssuesPassage.RigV2Fermee, x.Message, o);
        }
    }

    /// <summary>LES PIECES NUMERISEES, D'AVANCE : la meme etape que le passage, jouee seule les jours d'avant, RIG v2 ouvert. RIG_DEV pointe 6,7 millions de pieces :
    /// elles ne tiennent pas dans une nuit. Le passage ne copie ensuite que les nouvelles.</summary>
    public static async Task<RapportPassage> CopierPiecesAsync(OptionsPassage o, CancellationToken ct = default)
    {
        var chrono = Stopwatch.StartNew();
        var r = new RapportPassage { Greffe = o.CodeGreffe, DebutUtc = DateTime.UtcNow };
        await using var e = new Etapes(o, r);
        foreach (var (nom, action) in new (string, Func<Task<string>>)[]
                 { (EtapesPassage.ControlesAvant, () => e.ControlerAvantAsync(ct, piecesSeules: true)), (EtapesPassage.Echanges, () => e.ReprendreEchangesAsync(ct)), (EtapesPassage.Pieces, () => e.ReprendrePiecesAsync(ct)) })
        {
            var debut = DateTime.UtcNow;
            var sw = Stopwatch.StartNew();
            try { r.Etapes.Add(new EtapeJouee(nom, debut, sw.ElapsedMilliseconds, EtatsEtape.Faite, await action())); }
            catch (Exception x) when (x is SqlException or EchecEtape or InvalidOperationException or IOException)
            {
                r.Etapes.Add(new EtapeJouee(nom, debut, sw.ElapsedMilliseconds, EtatsEtape.Echec, x.Message));
                r.Erreurs.Add(x.Message);
                return Finir(r, chrono, nom == EtapesPassage.ControlesAvant ? IssuesPassage.Refuse : IssuesPassage.ResteV2, x.Message, o);
            }
        }
        return Finir(r, chrono, IssuesPassage.ResteV2, null, o);
    }

    /// <summary>Un passage coupe net (poste eteint) pendant la mise en archive a laisse la base RIG v2 en lecture seule, et on ne relance pas ce soir : la rouvrir. Un greffe
    /// passe est refuse : son archive ne se rouvre pas.</summary>
    public static async Task<RapportPassage> RouvrirAsync(OptionsPassage o, CancellationToken ct = default)
    {
        var chrono = Stopwatch.StartNew();
        var r = new RapportPassage { Greffe = o.CodeGreffe, DebutUtc = DateTime.UtcNow };
        await using var e = new Etapes(o, r);
        try { await e.PreparerReouvertureAsync(ct); }
        catch (EchecEtape x) { return Finir(r, chrono, IssuesPassage.Refuse, x.Message, o); }
        return Finir(r, chrono, await e.RouvrirAsync() ? IssuesPassage.ResteV2 : IssuesPassage.RigV2Fermee, null, o);
    }

    private static RapportPassage Finir(RapportPassage r, Stopwatch chrono, string issue, string? motif, OptionsPassage o)
    {
        r.Issue = issue;
        r.Motif = motif;
        r.FinUtc = DateTime.UtcNow;
        r.DureeMs = chrono.ElapsedMilliseconds;
        Ecrire(o, r);
        return r;
    }

    private static void Ecrire(OptionsPassage o, RapportPassage r)
    {
        if (o.FichierRapport is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(o.FichierRapport))!);
        File.WriteAllText(o.FichierRapport, r.EnJson());
    }
}
