using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Runtime.Serialization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES HYPOTHÈQUES MARITIMES AU PORTAIL DES SÛRETÉS MOBILIÈRES (lot 19 du plan-30d57fd7, 30/12/2026). RIG v2 : Edi\DLL\EdiMetier\EdiHypothequesMaritimes et RigServiceWeb, HypothequesMaritimes.*.cs.
///
/// 1. PRÉPARER : chaque inscription que l'agent a saisie, modifiée ou radiée (<see cref="EtatMaritimeV2"/>) devient un flux et un fichier, aux octets de RIG v2 : création, modification, puis radiation.
/// 2. ENVOYER : second interrupteur (<see cref="CleEnvoyer"/>). Le numéro que le portail donne à la création reste sur l'inscription : sans lui, ni modification ni radiation.
///    Après une réponse perdue, une création est cherchée au portail avant tout nouvel envoi ; les deux autres se redisent sans effet double.
///
/// ÉTEINT tant que <see cref="CleGreffes"/> est vide. Un envoi impossible (pas de navire, pas de numéro du portail) va au journal une fois par jour et reste à préparer.
/// NON REPRIS : la suppression (HypothequesMaritimesSupprEdiSortant.cs) : RIG v2 n'a jamais écrit la requête qui choisit les inscriptions, rien n'est donc jamais parti ; et la reprise d'un greffe
/// (HypothequesMaritimesMig*), un outil joué une fois par greffe et déjà passé.
/// </summary>
public sealed class HypothequesMaritimes(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    private const string Racine = "Echanges:HypothequesMaritimes:";

    public const string NomTraitement = "echanges-hypotheques-maritimes", ChargePreparer = "preparer", ChargeEnvoyer = "envoyer", CleGreffes = Racine + "Greffes", CleEnvoyer = Racine + "Envoyer",
        CleAdresse = Racine + "Adresse", CleConnexion = Racine + "CheminConnexion", CleHypotheque = Racine + "CheminHypotheque", CleModification = Racine + "CheminModification", CleRadiation = Racine + "CheminRadiation",
        CleMinutes = Racine + "Minutes", CleAttente = Racine + "AttenteSecondes";

    /// <summary>Les codes de RIG v2.</summary>
    public const string CodeCreation = "HYPOTHEQUE_MARITIME", CodeModification = "HYPO_MARITIME_MODIF", CodeRadiation = "HYPO_MARITIME_RADIE";

    /// <summary>L'identifiant et le mot de passe du greffe : des SECRETS, dans le coffre de configuration.</summary>
    public static string CleIdentifiant(string greffe) => $"{Racine}{greffe}:Identifiant";
    public static string CleMotDePasse(string greffe) => $"{Racine}{greffe}:MotDePasse";

    private readonly bool envoie = Verifier(configuration);
    private readonly TimeSpan intervalle = TimeSpan.FromMinutes(int.TryParse(configuration[CleMinutes], NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m > 0 ? m : 30);
    private readonly ConcurrentDictionary<string, DateTime> dernier = new();
    private readonly ConcurrentDictionary<(string Greffe, DateOnly Jour), ConcurrentDictionary<int, bool>> refusees = new();

    // Le serveur refuse de démarrer si on lui demande d'appeler le portail sans dire où.
    private static bool Verifier(IConfiguration c)
    {
        if (string.IsNullOrWhiteSpace(c[CleGreffes]) || !string.Equals(c[CleEnvoyer]?.Trim(), "oui", StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var cle in new[] { CleAdresse, CleConnexion, CleHypotheque, CleModification, CleRadiation })
            if (string.IsNullOrWhiteSpace(c[cle])) throw new InvalidOperationException($"{CleGreffes} = « {c[CleGreffes]} » : {cle} doit être renseigné.");
        return true;
    }

    public override string Nom => NomTraitement;

    private ConcurrentDictionary<int, bool> RefuseesDuJour(string greffe)
    {
        var jour = DateOnly.FromDateTime(Maintenant());
        foreach (var ancien in refusees.Keys.Where(k => k.Jour != jour).ToList()) refusees.TryRemove(ancien, out _);
        return refusees.GetOrAdd((greffe, jour), _ => new());
    }

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var dues = new List<string>();
        var deja = RefuseesDuJour(greffe.Code);
        await using (var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct))
            if ((await APreparerAsync(baseGreffe, [EtatMaritimeV2.Nouveau, EtatMaritimeV2.Modifie, EtatMaritimeV2.ModifieEtRadie, EtatMaritimeV2.Radie], ct)).Exists(id => !deja.ContainsKey(id))) dues.Add(ChargePreparer);
        var maintenant = Maintenant();
        if (envoie && (!dernier.TryGetValue(greffe.Code, out var le) || maintenant - le >= intervalle))
        {
            dernier[greffe.Code] = maintenant;
            if ((await AEnvoyerAsync(cn, greffe.Code, ct)).Count > 0) dues.Add(ChargeEnvoyer);
        }
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge is not (ChargePreparer or ChargeEnvoyer)) throw ChargeInconnue(charge);
        if (charge == ChargeEnvoyer && !envoie) return [];
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        return charge == ChargePreparer ? await PreparerAsync(baseGreffe, cn, greffe, Maintenant, RefuseesDuJour(greffe), ct)
            : await EnvoyerAsync(baseGreffe, cn, Portail.Ouvrir(Configuration, greffe), greffe, Maintenant, ct);
    }

    // ------------------------------------------------------------------------------------------------ PRÉPARER

    /// <summary>_HypothequesMaritimesAExtraire, _HypothequesMaritimesModifAExtraire et _HypothequesMaritimesRadieAExtraire.</summary>
    internal static async Task<List<int>> APreparerAsync(SqlConnection baseGreffe, IReadOnlyList<string> etats, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT i.Id FROM rcs.Surete i JOIN {EtatMaritimeV2.Table} e ON e.IdSurete = i.Id
            WHERE i.TypeSurete = '{EtatMaritimeV2.Type}' AND e.Etat IN ({string.Join(", ", etats.Select((_, n) => $"@e{n}"))}) ORDER BY i.Id
            """, baseGreffe);
        for (var n = 0; n < etats.Count; n++) cmd.Parameters.AddWithValue($"@e{n}", etats[n]);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<int>();
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    internal static async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection baseGreffe, SqlConnection cn, string greffe, Func<DateTime> maintenant, ConcurrentDictionary<int, bool>? refusees, CancellationToken ct)
    {
        var erreurs = new List<string>();
        // La radiation en dernier : une inscription modifiée puis radiée donne d'abord sa modification.
        foreach (var (code, etats) in new (string, string[])[] { (CodeCreation, [EtatMaritimeV2.Nouveau]), (CodeModification, [EtatMaritimeV2.Modifie, EtatMaritimeV2.ModifieEtRadie]), (CodeRadiation, [EtatMaritimeV2.Radie]) })
            foreach (var id in (await APreparerAsync(baseGreffe, etats, ct)).Where(id => refusees?.ContainsKey(id) != true))
            {
                ct.ThrowIfCancellationRequested();
                try { await UneAsync(baseGreffe, cn, greffe, code, id, maintenant(), ct); }
                catch (Exception e) when (e is InvalidDataException or SqlException)
                {
                    if (refusees is not null) refusees[id] = true;
                    erreurs.Add($"Hypothèque maritime {id} du greffe {greffe}, envoi au portail impossible ({code}) : {(e is SqlException sql ? $"SQL {sql.Number}" : e.Message)}");
                }
            }
        return erreurs;
    }

    /// <summary>ExtraireRig puis ConstruireFichier. Le fichier est validé d'abord : après une coupure, le même contenu déjà préparé, et non refusé, n'est pas préparé une seconde fois.</summary>
    private static async Task UneAsync(SqlConnection baseGreffe, SqlConnection cn, string greffe, string code, int id, DateTime le, CancellationToken ct)
    {
        await using var txGreffe = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        var g = new GesteEnCours(baseGreffe, txGreffe, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), new Appelant(0, NomTraitement, NomTraitement, false, false, false), le, null!);
        // Prise d'abord : l'agent a pu changer l'inscription depuis la lecture de la liste. Une modification suivie d'une radiation laisse la radiation à préparer.
        var attendus = code == CodeCreation ? $"'{EtatMaritimeV2.Nouveau}'" : code == CodeRadiation ? $"'{EtatMaritimeV2.Radie}'" : $"'{EtatMaritimeV2.Modifie}', '{EtatMaritimeV2.ModifieEtRadie}'";
        if (await g.EcrireAsync($"""
            UPDATE {EtatMaritimeV2.Table} SET Etat = CASE Etat WHEN '{EtatMaritimeV2.ModifieEtRadie}' THEN '{EtatMaritimeV2.Radie}' ELSE '{EtatMaritimeV2.Envoye}' END, TraiteLe = @le WHERE IdSurete = @i AND Etat IN ({attendus})
            """, ct, new SqlParameter("@le", le), new SqlParameter("@i", id)) == 0) return;
        var (flux, fichier, reference) = await ComposerAsync(g, greffe, code, id, ct);
        await using (var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct))
        {
            if (!await FluxSortants.DejaPrepareAsync(cn, tx, code, greffe, id, flux, ct))
            {
                var ligne = await FluxSortants.EcrireAsync(cn, tx, code, greffe, id, EtatsFluxSortant.Extrait, flux, code == CodeRadiation ? "XML" : "TXT", FluxEntrants.Couper(reference, FluxEntrants.LongueurReference), null, le, ct);
                var inscrit = await FluxSortants.InscrireFichierAsync(cn, tx, code, "TXT", null, le, ct);
                await FluxSortants.FinirFichierAsync(cn, tx, inscrit, NomFichier(greffe, code, id), fichier, null, [ligne], le, ct);
            }
            await tx.CommitAsync(ct);
        }
        await txGreffe.CommitAsync(ct);
    }

    internal static string NomFichier(string greffe, string code, int id) => $"{greffe}_HYPOTHEQUE_MARITIME_{(code == CodeModification ? "MODIF_" : code == CodeRadiation ? "RADIE_" : "")}{id}";

    /// <summary>Le flux, le fichier et la référence d'un envoi, aux octets de RIG v2. <see cref="InvalidDataException"/> : pourquoi il ne part pas, à ses mots.</summary>
    internal static async Task<(byte[] Flux, byte[] Fichier, string Reference)> ComposerAsync(GesteEnCours g, string greffe, string code, int id, CancellationToken ct)
    {
        var tete = (await LireAsync(g, $"""
            SELECT i.NumeroInscription, n.Nom, n.Port, n.NumeroEnregistrement, e.Uuid, (SELECT TOP (1) f.DateEffet FROM rcs.FormaliteSurete f WHERE f.IdSurete = i.Id AND f.Nature = 'Radiation' ORDER BY f.Id) Radiation
            FROM rcs.Surete i JOIN {EtatMaritimeV2.Table} e ON e.IdSurete = i.Id LEFT JOIN rcs.Navire n ON n.Id = i.IdNavire WHERE i.Id = @i
            """, id, ct)).SingleOrDefault() ?? throw new InvalidDataException("l'inscription est introuvable.");
        var (numero, uuid, radiation) = (T(tete, "NumeroInscription"), T(tete, "Uuid"), tete["Radiation"] as DateTime?);
        var reference = new ParametresV2().Fixer("NumInscription", numero).Fixer("Navire", T(tete, "Nom")).Fixer("Port", T(tete, "Port")).Fixer("NumEnregistrement", T(tete, "NumeroEnregistrement"));
        if (code == CodeRadiation) reference.Fixer("DateRadiation", radiation is { } d ? Jour(d) : "Annule");
        if (code != CodeCreation)
        {
            reference.Fixer("hypothequeUuid", uuid);
            if (uuid.Length == 0) throw new InvalidDataException($"Greffe {greffe} - UUID absent : aucun uuid n'a été trouvé pour L'hypothèque maritime {numero}. Vérifier si elle a bien été déposé sur la blockchain.");
        }
        if (code == CodeRadiation) return (FluxRadiation(uuid, radiation), FichierRadiation(radiation), reference.ToString());
        var json = await JsonAsync(g, greffe, id, ct);
        if (code == CodeCreation && uuid.Length > 0) throw new InvalidDataException($"Impossible d'ajouter sur la blockchain l'hypotheque maritime d'id {id} car elle est déjà associé à un uuid BC et ayant pour valeur {uuid}");
        return (Octets(InpiReponses.Formater(json)), Octets(json), reference.ToString());
    }

    // File.WriteAllText(…, Encoding.UTF8) : la marque d'ordre en tête.
    private static byte[] Octets(string json) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(json)];

    /// <summary>RadiationFluxData, sérialisé en XML ; sans date, la radiation est annulée.</summary>
    internal static byte[] FluxRadiation(string uuid, DateTime? date) => Encoding.UTF8.GetBytes(string.Join("\r\n",
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>", "<RadiationFluxData xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">", $"  {new XElement("Uuid", uuid)}",
        date is { } d ? $"  <DateRadiation>{d.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)}</DateRadiation>" : "  <DateRadiation xsi:nil=\"true\" />", "</RadiationFluxData>"));

    /// <summary>GetJsonRadie et GetJsonAnnuleRadie.</summary>
    internal static byte[] FichierRadiation(DateTime? date) => Octets(InpiReponses.Formater(InpiReponses.Json(new RadiationData { dateRadiation = date is { } d ? Jour(d) : "" })));

    private static string Jour(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    private static async Task<List<Dictionary<string, object?>>> LireAsync(GesteEnCours g, string sql, int id, CancellationToken ct)
    {
        await using var r = await g.LireAsync(sql, ct, new SqlParameter("@i", id));
        var lus = new List<Dictionary<string, object?>>();
        while (await r.ReadAsync(ct)) lus.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, n => r.IsDBNull(n) ? null : r.GetValue(n)));
        return lus;
    }

    private static string T(Dictionary<string, object?> l, string c) => Convert.ToString(l[c], CultureInfo.InvariantCulture) ?? "";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    // La V2 lit un nombre en double, puis l'écrit dans la langue du poste : « 125244,14 », « 150000 ».
    private static string Nombre(object? n) => n is null ? "" : Convert.ToDecimal(n, CultureInfo.InvariantCulture).ToString("0.######", Francais);

    /// <summary>HypothequesMaritimesEdi.CreateJsonHypothequeMaritime. Le prénom d'un créancier est son nom, comme RIG v2 l'écrit (:126).</summary>
    private static async Task<string> JsonAsync(GesteEnCours g, string greffe, int id, CancellationToken ct)
    {
        var i = (await LireAsync(g, $"""
            SELECT i.*, n.Id Navire, n.Nom, n.NumeroEnregistrement, n.Port, q.Libelle Quartier, n.Registre, n.DomaineCommerce, n.Jauge, n.Nationalite, n.NomGardien, p.NumeroInscription Precedente
            FROM rcs.Surete i LEFT JOIN rcs.Navire n ON n.Id = i.IdNavire LEFT JOIN {ListeDeCodes.Fermees[ListeDeCodes.QuartierMaritime]} q ON q.Code = n.Port LEFT JOIN rcs.Surete p ON p.Id = i.IdSuretePrecedente WHERE i.Id = @i
            """, id, ct)).Single();
        InvalidDataException Impossible(string motif) => new($"Erreur lors de la création du Json à transmettre pour l'hypotheque maritime d'id {id} : {motif}");
        if (i["Navire"] is null) throw Impossible("Absence de navire");
        if (string.IsNullOrWhiteSpace(T(i, "NumeroEnregistrement"))) throw Impossible($"Le navire '{T(i, "Nom")}' d'id {T(i, "Navire")} n'a pas de numéro d'enregistrement");
        if (i["Quartier"] is null) throw Impossible($"Le quartier maritime associé au code {T(i, "Port")} n'a pas pu être déterminé.");
        var acte = (await LireAsync(g, "SELECT TOP (1) a.TypeActe, t.Libelle, a.DateActe FROM rcs.ActeSurete a LEFT JOIN rcs.TypeActeSurete t ON t.Code = a.TypeActe WHERE a.IdSurete = @i ORDER BY a.Id", id, ct)).SingleOrDefault();
        var vertu = acte is null || T(acte, "TypeActe") is "IND" or "" ? "" : T(acte, "Libelle");
        if (!string.IsNullOrWhiteSpace(vertu) && acte!["DateActe"] is DateTime signe) vertu += " en date du " + signe.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var mentions = await LireAsync(g, "SELECT DateEffet, Texte FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = 'Mention' ORDER BY Id", id, ct);
        var parties = await LireAsync(g, """
            SELECT p.*, ISNULL(x.IdV2, x.Id) Numero, v.Ville, c.Part FROM rcs.PartieSureteNommee p JOIN rcs.PartieSurete x ON x.Id = p.Id LEFT JOIN ref.Greffe v ON v.Code = p.CodeGreffe
            LEFT JOIN rcs.CoproprieteNavire c ON c.Id = p.IdCoproprieteNavire WHERE p.IdSurete = @i AND p.Qualite IN ('Creancier', 'Debiteur') ORDER BY CASE p.Qualite WHEN 'Creancier' THEN p.Ordre END, p.Id
            """, id, ct);
        var (creanciers, debiteurs) = (parties.Where(p => T(p, "Qualite") == "Creancier").ToList(), parties.Where(p => T(p, "Qualite") == "Debiteur").ToList());
        if (creanciers.Count == 0) throw Impossible("Absence de créancier(s)");
        if (debiteurs.Count == 0) throw Impossible("Absence de débiteur(s)");
        async Task<string> Adresse(Dictionary<string, object?> p, string colonne) => p[colonne] is int a ? await EditionsEvenement.AdresseSurUneLigneAsync(g, a, ct) ?? "" : "";

        var tout = new MaritimeMortgageData
        {
            donneesGenerales = new()
            {
                dateInscription = Jour(i["DateInscription"] as DateTime?), dateEffet = Jour(i["DateEffet"] as DateTime?), datePeremption = Jour(i["DatePeremption"] as DateTime?),
                inscriptionRif = T(i, "Registre").Equals("RIF", StringComparison.OrdinalIgnoreCase),
            },
            infoHypotheque = new()
            {
                numEnregistrementNavire = T(i, "NumeroEnregistrement"), nomPortAttache = $"{T(i, "Port")} - {T(i, "Quartier")}", codeGreffe = "G" + greffe, numInscription = T(i, "NumeroInscription"), nomNavire = T(i, "Nom"),
                typeNavire = T(i, "DomaineCommerce"), jauge = Nombre(i["Jauge"]), nationaliteNavire = T(i, "Nationalite"), nomGardien = T(i, "NomGardien"), vertu = vertu, montantCreance = Nombre(i["MontantTotal"] ?? 0m),
                deviseCreance = T(i, "Monnaie"), dateExigibiliteCreance = Jour(i["DateExpiration"] as DateTime?), txInteret = i["TauxInteret"] is null ? "" : T(i, "TauxInteret") + "%",
                isDispositionParticuliereArticle244 = i["AvecArticle244"] is true,
                mentions = [.. mentions.Select(m => new Mention { date = Jour(m["DateEffet"] as DateTime? ?? DateTime.MinValue), texte = T(m, "Texte") })],
                autresDispositionsContractuellesParticulieres = i["AvecDispositionsParticulieres"] is true, numInscriptionAncienneInscription = T(i, "Precedente"),
            },
            observations = [.. (await LireAsync(g, "SELECT Texte FROM rcs.Note WHERE IdSurete = @i AND EstDiffusable = 1 ORDER BY Id", id, ct)).Select(n => T(n, "Texte"))],
        };
        foreach (var c in creanciers)
        {
            var (morale, nom, adresse) = (T(c, "Civilite") == "PM", T(c, "Denomination") is { Length: > 0 } d ? d : T(c, "Patronyme"), await Adresse(c, "IdAdresse"));
            tout.creancier.Add(new()
            {
                isMoraleCreancier = morale, nomCreancier = morale ? "" : nom, prenomCreancier = morale ? "" : nom, domicileCreancier = morale ? "" : adresse, formeJuridiqueCreancier = morale ? T(c, "FormeJuridique") : "",
                denominationPersonneMoraleCreancier = morale ? nom : "", adresseSiegeSocialCreancier = morale ? adresse : "", sirenCreancier = T(c, "Siren"), ressortCreancier = T(c, "CodeGreffe"), nomUsage = nom,
                idCreancier = T(c, "Numero"), villeRCS = T(c, "CodeGreffe"), domiciliationElu = await Adresse(c, "IdAdresseDomicileElu"),
            });
        }
        foreach (var p in debiteurs)
        {
            var (morale, adresse) = (T(p, "Civilite") == "PM", await Adresse(p, "IdAdresse"));
            tout.debiteur.Add(new()
            {
                isMoraleDebiteur = morale, nomDebiteur = morale ? "" : T(p, "Patronyme"), prenomDebiteur = morale ? "" : T(p, "Prenoms"), domicileDebiteur = morale ? "" : adresse,
                formeJuridiqueDebiteur = morale ? T(p, "FormeJuridique") : "", denominationPersonneMoraleDebiteur = morale ? T(p, "Denomination") : "", adresseSiegeSocialDebiteur = morale ? adresse : "",
                sirenDebiteur = T(p, "Siren"), ressortDebiteur = T(p, "CodeGreffe"), nomUsage = T(p, "Patronyme"), idDebiteur = T(p, "Numero"), villeRCS = T(p, "Ville"), partDetentionNavire = Nombre(p["Part"]),
            });
        }
        return InpiReponses.Json(new MaritimeMortgage { maritimeMortgage = tout }).Replace(":null", ":\"\"", StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ ENVOYER

    /// <summary>L'adresse du portail pour un greffe, et ses chemins.</summary>
    internal sealed record Portail(InpiApi Api, string Hypotheque, string Modification, string Radiation)
    {
        public static Portail Ouvrir(IConfiguration c, string greffe)
        {
            string Exiger(string cle) => c[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : throw new InvalidOperationException($"{cle} doit être renseigné pour appeler le portail des sûretés mobilières.");
            string Chemin(string cle) => "/" + Exiger(cle).Trim('/');
            var attente = int.TryParse(c[CleAttente], NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : 5;
            return new(RecuperationInpi.AUtilisateur("Le portail des sûretés mobilières", CleAdresse, c[CleAdresse], Chemin(CleConnexion), Exiger(CleIdentifiant(greffe)), Exiger(CleMotDePasse(greffe)), TimeSpan.FromSeconds(attente)),
                Chemin(CleHypotheque), Chemin(CleModification), Chemin(CleRadiation));
        }
    }

    private sealed record Attente(int Fichier, string Code, int Inscription, ParametresV2 Reference, bool Tente);

    private static async Task<List<Attente>> AEnvoyerAsync(SqlConnection cn, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT f.Id, f.CodeEdi, x.RigId, x.Reference, CASE WHEN t.IdFichier IS NULL THEN 0 ELSE 1 END FROM edi.FichierSortant f JOIN edi.FluxSortant x ON x.IdFichier = f.Id LEFT JOIN edi.Transport t ON t.IdFichier = f.Id
            WHERE f.CodeEdi IN (@c, @m, @r) AND f.Etat = @construit AND x.CodeGreffe = @g ORDER BY f.Id
            """, cn);
        foreach (var (nom, valeur) in new (string, object)[] { ("@c", CodeCreation), ("@m", CodeModification), ("@r", CodeRadiation), ("@construit", EtatsFichierSortant.Construit), ("@g", greffe) }) cmd.Parameters.AddWithValue(nom, valeur);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lus = new List<Attente>();
        while (await r.ReadAsync(ct)) lus.Add(new(r.GetInt32(0), r.GetString(1), r.GetInt32(2), new(r.GetString(3)), r.GetInt32(4) == 1));
        return lus;
    }

    internal static async Task<IReadOnlyList<string>> EnvoyerAsync(SqlConnection baseGreffe, SqlConnection cn, Portail portail, string greffe, Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        // Les envois d'une même inscription se suivent : le premier en suspens retient les autres.
        var retenues = new HashSet<int>();
        foreach (var f in await AEnvoyerAsync(cn, greffe, ct))
        {
            if (retenues.Contains(f.Inscription)) continue;
            try
            {
                var (uuid, reponse) = (f.Reference.Lire("hypothequeUuid") ?? "", "");
                if (f.Code == CodeCreation)
                {
                    var connue = await ChercherAsync(portail, greffe, f.Reference.Lire("NumInscription") ?? "", ct);
                    if (connue is not null && !f.Tente) throw new InvalidDataException($"Une hypothèque maritime a été trouvé pour le couple code greffe / numInscription : G{greffe} / {f.Reference.Lire("NumInscription")} (hypothequeUuid : {connue})");
                    if (connue is not null) uuid = connue;   // la réponse s'était perdue
                    else
                    {
                        if (await InpiReponses.ReserverAsync(cn, f.Fichier, f.Tente, portail.Hypotheque, maintenant(), ct) is not { } contenu) continue;   // un autre serveur s'en charge
                        reponse = await portail.Api.RepondreAsync(HttpMethod.Post, portail.Hypotheque, contenu, ct);
                        uuid = Champ(reponse, "hypothequeUuid") ?? Champ(reponse, "id") ?? throw new InvalidDataException("le portail n'a pas rendu le numéro de l'hypothèque.");
                    }
                    await using var cmd = new SqlCommand($"UPDATE {EtatMaritimeV2.Table} SET Uuid = @u WHERE IdSurete = @i", baseGreffe);
                    cmd.Parameters.AddWithValue("@u", uuid);
                    cmd.Parameters.AddWithValue("@i", f.Inscription);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                else
                {
                    var chemin = f.Code == CodeModification ? portail.Modification : portail.Radiation;
                    if (await InpiReponses.ReserverAsync(cn, f.Fichier, f.Tente, chemin, maintenant(), ct) is not { } contenu) continue;
                    reponse = await portail.Api.RepondreAsync(HttpMethod.Put, $"{chemin}?hypothequeUuid={Uri.EscapeDataString(uuid)}", contenu, ct);
                }
                await GarderReponseAsync(cn, f, uuid, Champ(reponse, "message"), ct);
                await InpiReponses.FinirAsync(cn, f.Fichier, null, maintenant(), ct);
            }
            catch (Exception e) when (e is InvalidDataException or InpiInjoignable { Code: >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError and not (HttpStatusCode.TooManyRequests or HttpStatusCode.Unauthorized or HttpStatusCode.RequestTimeout) })
            {
                var motif = e is InpiInjoignable i ? $"refusé par le portail ({(int)i.Code!}) : {i.Reponse}" : e.Message;
                await InpiReponses.FinirAsync(cn, f.Fichier, $"Echec d'envoi de l'hypothèque maritime d'id inscription {f.Inscription} : {motif}", maintenant(), ct);
                erreurs.Add($"Hypothèque maritime {f.Inscription} du greffe {greffe} : envoi en échec, motif sur le fichier {f.Fichier}.");
                retenues.Add(f.Inscription);
            }
            catch (Exception e) when (e is InpiInjoignable or JsonException)
            {
                erreurs.Add($"Hypothèque maritime {f.Inscription} du greffe {greffe} : envoi en suspens, {e.Message}");
                retenues.Add(f.Inscription);
            }
        }
        return erreurs;
    }

    /// <summary>_GetHypothequeMaritimeByNumInscription : le numéro de l'hypothèque du greffe que le portail connaît déjà sous ce numéro d'inscription, supprimées exclues.</summary>
    private static async Task<string?> ChercherAsync(Portail portail, string greffe, string numero, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await portail.Api.TexteAsync($"{portail.Hypotheque}?numInscription={Uri.EscapeDataString(numero)}", ct));
        if (!doc.RootElement.TryGetProperty("maritimeMortgage", out var liste) || liste.ValueKind != JsonValueKind.Array) return null;
        static string Texte(JsonElement e, string partie, string champ) => e.TryGetProperty(partie, out var p) && p.ValueKind == JsonValueKind.Object && p.TryGetProperty(champ, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        var trouvees = liste.EnumerateArray().Where(e => Texte(e, "infoHypotheque", "codeGreffe") == "G" + greffe && string.IsNullOrWhiteSpace(Texte(e, "donneesGenerales", "dateSuppression")))
            .Select(e => Texte(e, "donneesGenerales", "hypothequeUuid")).ToList();
        return trouvees.Count > 1 ? throw new InvalidDataException($"Plusieurs hypothèques maritimes ont été trouvé pour le couple code greffe / numInscription : G{greffe} / {numero} ({string.Join(", ", trouvees)})") : trouvees.FirstOrDefault();
    }

    private static string? Champ(string json, string champ)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(champ, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } t ? t : null;
    }

    /// <summary>La réponse du portail, au fichier XML que RIG v2 garde avec l'envoi (FICSOR_FICHIER_XMLT).</summary>
    private static async Task GarderReponseAsync(SqlConnection cn, Attente f, string uuid, string? message, CancellationToken ct)
    {
        var (racine, nom) = f.Code == CodeCreation ? ("ReponseCreateMaritimeMortgage", "Réponse suite à l'envoi d'une hypothèque maritime.xml")
            : ("ReponseUpdateMaritimeMortgage", f.Code == CodeModification ? "Réponse suite à l'envoi de la modification d'une hypothèque maritime.xml" : "Réponse suite à l'envoi des données de radiation d'une hypothèque maritime.xml");
        await using var cmd = new SqlCommand("UPDATE edi.FichierSortant SET Xmlt = @x, NomXmlt = @n WHERE Id = @f", cn);
        cmd.Parameters.AddWithValue("@x", Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n{new XElement(racine, new XElement("hypothequeUuid", uuid), message is null ? null : new XElement("message", message))}"));
        cmd.Parameters.AddWithValue("@n", nom);
        cmd.Parameters.AddWithValue("@f", f.Fichier);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ------------------------------------------------------------------------------------------------ LE MESSAGE (HypothequesMaritimes.Json.cs)

#pragma warning disable IDE1006   // les noms sont ceux du portail
    [DataContract] internal sealed class RadiationData { [DataMember(Order = 1)] public string dateRadiation { get; set; } = ""; }
    [DataContract] internal sealed class MaritimeMortgage { [DataMember(Order = 1)] public MaritimeMortgageData maritimeMortgage { get; set; } = null!; }

    [DataContract]
    internal sealed class MaritimeMortgageData
    {
        [DataMember(Order = 1)] public DonneesGenerales donneesGenerales { get; set; } = null!;
        [DataMember(Order = 2)] public InfoHypotheque infoHypotheque { get; set; } = null!;
        [DataMember(Order = 3)] public List<Creancier> creancier { get; set; } = [];
        [DataMember(Order = 4)] public List<Debiteur> debiteur { get; set; } = [];
        [DataMember(Order = 5)] public List<string> observations { get; set; } = [];
    }

    [DataContract]
    internal sealed class DonneesGenerales
    {
        [DataMember(Order = 1)] public string dateInscription { get; set; } = "";
        [DataMember(Order = 2)] public string dateEffet { get; set; } = "";
        [DataMember(Order = 4)] public string datePeremption { get; set; } = "";
        [DataMember(Order = 6)] public bool inscriptionRif { get; set; }
    }

    [DataContract]
    internal sealed class Mention
    {
        [DataMember(Order = 1)] public string date { get; set; } = "";
        [DataMember(Order = 2)] public string texte { get; set; } = "";
    }

    [DataContract]
    internal sealed class InfoHypotheque
    {
        [DataMember(Order = 1)] public string numEnregistrementNavire { get; set; } = "";
        [DataMember(Order = 2)] public string nomPortAttache { get; set; } = "";
        [DataMember(Order = 3)] public string codeGreffe { get; set; } = "";
        [DataMember(Order = 4)] public string numInscription { get; set; } = "";
        [DataMember(Order = 5)] public string nomNavire { get; set; } = "";
        [DataMember(Order = 6)] public string typeNavire { get; set; } = "";
        [DataMember(Order = 7)] public string jauge { get; set; } = "";
        [DataMember(Order = 8)] public string nationaliteNavire { get; set; } = "";
        [DataMember(Order = 9)] public string nomGardien { get; set; } = "";
        [DataMember(Order = 10)] public string vertu { get; set; } = "";
        [DataMember(Order = 11)] public string montantCreance { get; set; } = "";
        [DataMember(Order = 12)] public string deviseCreance { get; set; } = "";
        [DataMember(Order = 13)] public string dateExigibiliteCreance { get; set; } = "";
        [DataMember(Order = 14)] public string txInteret { get; set; } = "";
        [DataMember(Order = 15)] public bool isDispositionParticuliereArticle244 { get; set; }
        [DataMember(Order = 16)] public List<Mention> mentions { get; set; } = [];
        [DataMember(Order = 17)] public bool autresDispositionsContractuellesParticulieres { get; set; }
        [DataMember(Order = 18)] public string numInscriptionAncienneInscription { get; set; } = "";
    }

    [DataContract]
    internal sealed class Creancier
    {
        [DataMember(Order = 1)] public bool isMoraleCreancier { get; set; }
        [DataMember(Order = 2)] public string nomCreancier { get; set; } = "";
        [DataMember(Order = 3)] public string prenomCreancier { get; set; } = "";
        [DataMember(Order = 4)] public string domicileCreancier { get; set; } = "";
        [DataMember(Order = 5)] public string formeJuridiqueCreancier { get; set; } = "";
        [DataMember(Order = 6)] public string denominationPersonneMoraleCreancier { get; set; } = "";
        [DataMember(Order = 7)] public string adresseSiegeSocialCreancier { get; set; } = "";
        [DataMember(Order = 8)] public string sirenCreancier { get; set; } = "";
        [DataMember(Order = 9)] public string ressortCreancier { get; set; } = "";
        [DataMember(Order = 10)] public string nomUsage { get; set; } = "";
        [DataMember(Order = 11)] public string idCreancier { get; set; } = "";
        [DataMember(Order = 12)] public string villeRCS { get; set; } = "";
        [DataMember(Order = 13)] public string domiciliationElu { get; set; } = "";
    }

    [DataContract]
    internal sealed class Debiteur
    {
        [DataMember(Order = 1)] public bool isMoraleDebiteur { get; set; }
        [DataMember(Order = 2)] public string nomDebiteur { get; set; } = "";
        [DataMember(Order = 3)] public string prenomDebiteur { get; set; } = "";
        [DataMember(Order = 4)] public string domicileDebiteur { get; set; } = "";
        [DataMember(Order = 5)] public string formeJuridiqueDebiteur { get; set; } = "";
        [DataMember(Order = 6)] public string denominationPersonneMoraleDebiteur { get; set; } = "";
        [DataMember(Order = 7)] public string adresseSiegeSocialDebiteur { get; set; } = "";
        [DataMember(Order = 8)] public string sirenDebiteur { get; set; } = "";
        [DataMember(Order = 9)] public string ressortDebiteur { get; set; } = "";
        [DataMember(Order = 10)] public string nomUsage { get; set; } = "";
        [DataMember(Order = 11)] public string idDebiteur { get; set; } = "";
        [DataMember(Order = 12)] public string villeRCS { get; set; } = "";
        [DataMember(Order = 13)] public string partDetentionNavire { get; set; } = "";
    }
#pragma warning restore IDE1006
}
