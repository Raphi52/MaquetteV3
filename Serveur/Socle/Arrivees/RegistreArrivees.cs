using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using static RigV3.Serveur.Socle.Editions.DonneesEdition;

namespace RigV3.Serveur.Socle.Arrivees;

/// <summary>
/// ÉDITER LE REGISTRE DES ARRIVÉES (TRA-005, lot 6 du plan-78e3a1ea, 20/12/2026) : les arrivées que la recherche de l'écran trouve
/// (LectureArrivees, mêmes filtres, même ordre, même plafond), en PDF, par le SEUL moteur des documents (MoteurEditions, lot 1 :
/// ProduireUneAsync dans ce geste). Le geste pose une édition « Registre des arrivées » (v2.DEMANDE_EDITION, document interne, sans
/// demande : la trace est le journal des gestes, comme les registres judiciaires), son flux de données dans la GED (EditionsV2.FluxAsync :
/// une étape « Registre », puis une étape « Arrivee » par ligne) et sa maquette Word si le greffe ne l'a pas (MaquetteRegistre) ; le moteur
/// fusionne, met en page, range le PDF dans GED_RIG et passe l'édition « émise » (E). Le document s'ouvre ensuite par la route commune
/// des documents produits (RoutesEcransGeneres.DocumentEdition), « Visualiser » dans l'écran.
/// RIG v2 n'a pas d'état « registre des arrivées » (MaquetteRegistre) : ses colonnes sont celles de la liste de l'écran.
/// </summary>
internal static class RegistreArrivees
{
    /// <summary>Le libellé du document (DMNED_LIBELLE_DOCUMENT) et son destinataire (« document interne » : ni nom ni adresse au document).</summary>
    internal const string Libelle = "Registre des arrivées", Destinataire = "Document interne";

    /// <summary>
    /// Produit le registre des <paramref name="lues"/> (trouvées par <paramref name="recherche"/>) du greffe <paramref name="codeGreffe"/> dans
    /// la transaction de <paramref name="geste"/> : l'édition produite, ou le motif du moteur (le geste est alors annulé en entier).
    /// </summary>
    internal static async Task<IssueGeste> JouerAsync(GesteEnCours geste, string codeGreffe, RechercheArrivees recherche, ArriveesLues lues,
                                                      CancellationToken ct)
    {
        if (lues.Lignes.Length == 0) return IssueGeste.Refuser(AucuneArrivee);
        var maquetteDeposee = await MaquetteAsync(geste, ct);
        var flux = Flux(lues, recherche, geste.Agent.NomAffiche, geste.Maintenant);
        var numeroFlux = await EditionsV2.FluxAsync(geste, Texte(flux), ct);
        var id = await EditionsV2.DemandeEditionAsync(geste, null, EditionsV2.SansParametre(Libelle, MoteurEditions.TypesProduits[0]), Libelle, null, null,
            null, null, ct, new Dictionary<string, object?>
            {
                ["DMNED_CODE_MAQUETTE"] = MaquetteRegistre.Code, ["DMNED_NUM_DOCUMENT_FLUX"] = numeroFlux, ["DMNED_PHASE_TRAITEMENT"] = "I",
                ["DMNED_IMPRESSION"] = false, ["DMNED_AFF_AVANT_IMPRESSION"] = false, ["DMNED_DESIGNATION_DESTINATAIRE"] = Destinataire,
                ["DMNED_CODE_PROCESSUS"] = PlisArrivee.ProcessusArrivee, ["DMNED_LIBELLE_SOURCE"] = "Arrivée",
            });
        var production = await MoteurEditions.ProduireUneAsync(geste, codeGreffe, id, ct);
        if (production.Edition is null || production.Trace is null)
            return IssueGeste.Refuser(production.Motif ?? "Le registre des arrivées n'est pas produit.");
        var traces = new List<TraceGeste>
        {
            new("demande", $"l'édition « {Libelle} »", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Arrivees = lues.Lignes.Length, Total = lues.Total, Periode = Periode(recherche), Filtres = Filtres(recherche), Maquette = MaquetteRegistre.Code }),
            production.Trace,
        };
        if (maquetteDeposee)
            traces.Insert(0, new TraceGeste("demande", $"la maquette « {MaquetteRegistre.Libelle} »", MaquetteRegistre.Code, "a cree", null,
                                            new { Code = MaquetteRegistre.Code, Origine = "RIG v3" }));
        var pages = production.Pages > 1 ? $"{production.Pages} pages" : "1 page";
        return new IssueGeste.Fait($"Registre des arrivées produit : {Nombre(lues)}, {pages}.", [.. traces], [id.ToString(CultureInfo.InvariantCulture)])
        {
            Editions = [production.Edition],
        };
    }

    /// <summary>Le refus quand la recherche ne trouve rien : aucun registre vide n'est produit.</summary>
    internal const string AucuneArrivee = "Aucune arrivée ne répond à ces filtres : aucun registre n'est produit.";

    /// <summary>
    /// Le FLUX du registre (DOCUMENT/ETAPE/OPERATION/ULT, comme ceux de RIG v2) : l'étape « Registre » (opération « Criteres » : Periode,
    /// Filtres, Nombre, EditeLe, Par), puis une étape « Arrivee » par arrivée, dans l'ordre de la recherche (la plus récente en tête),
    /// opération « Arrivee » aux colonnes de la maquette.
    /// </summary>
    internal static XElement Flux(ArriveesLues lues, RechercheArrivees recherche, string agent, DateTime maintenant)
    {
        var flux = Document("REGISTRE_ARRIVEES");
        flux.Add(Etape("Registre", Operation("Criteres", ("Periode", Periode(recherche)), ("Filtres", Filtres(recherche)), ("Nombre", Nombre(lues)),
            ("EditeLe", maintenant.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)), ("Par", agent))));
        foreach (var a in lues.Lignes)
            flux.Add(Etape("Arrivee", Operation("Arrivee",
                ("Numero", a.Numero), ("Date", a.Instant?.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) ?? ""), ("Mode", a.ModeLibelle),
                // Le nom : celui de la demande (la saisie de RIG v2 n'écrit pas l'expéditeur, ArriveeLue.NomDemande), sinon l'expéditeur.
                ("Demande", a.NumDemande), ("Type", a.TypeDemande), ("Nom", a.NomDemande.Length > 0 ? a.NomDemande : a.Nom.Length > 0 ? a.Nom : a.References),
                ("Numerisation", a.Numerise ? "faite" : "à faire"))));
        return flux;
    }

    /// <summary>« du 01/12/2026 au 20/12/2026 », « depuis le … », « jusqu'au … », « toutes dates ».</summary>
    internal static string Periode(RechercheArrivees r) => (r.Du, r.Au) switch
    {
        ({ } du, { } au) => $"du {du:dd/MM/yyyy} au {au:dd/MM/yyyy}",
        ({ } du, null) => $"depuis le {du:dd/MM/yyyy}",
        (null, { } au) => $"jusqu'au {au:dd/MM/yyyy}",
        _ => "toutes dates",
    };

    /// <summary>Les autres filtres de la recherche, en clair ; « aucun » sans filtre.</summary>
    internal static string Filtres(RechercheArrivees r)
    {
        var f = new List<string>();
        if (!string.IsNullOrWhiteSpace(r.Numero)) f.Add($"n° « {r.Numero.Trim()} »");
        if (!string.IsNullOrWhiteSpace(r.Mode)) f.Add($"mode {r.Mode.Trim()}");
        if (!string.IsNullOrWhiteSpace(r.Nom)) f.Add($"expéditeur « {r.Nom.Trim()} »");
        if (!string.IsNullOrWhiteSpace(r.References)) f.Add($"références « {r.References.Trim()} »");
        if (!string.IsNullOrWhiteSpace(r.Case)) f.Add($"case « {r.Case.Trim()} »");
        if (r.PaiementJoint) f.Add("paiement joint");
        if (r.NonNumerise) f.Add("reste à numériser");
        return f.Count == 0 ? "aucun" : string.Join(", ", f);
    }

    /// <summary>« 3 arrivées », et le total quand le plafond de la recherche en laisse de côté.</summary>
    private static string Nombre(ArriveesLues lues)
    {
        var n = lues.Lignes.Length;
        var texte = n == 1 ? "1 arrivée" : $"{n} arrivées";
        return lues.Total > n ? $"{texte} (sur {lues.Total} : nombre maxi. atteint)" : texte;
    }

    /// <summary>
    /// La maquette du registre dans la base du greffe : déjà là (celle du greffe, ou celle posée par un registre précédent), rien ; sinon la
    /// V3 la dépose -- son .docx dans GED_RIG (une archive ZIP du fichier « &lt;guid&gt;.docx », comme RIG v2 range ses documents) et sa ligne
    /// v2.MAQUETTE. Rend vrai si elle vient d'être déposée.
    /// </summary>
    internal static async Task<bool> MaquetteAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT 1 FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE = @c", ct, new SqlParameter("@c", MaquetteRegistre.Code)))
            if (await r.ReadAsync(ct)) return false;
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        var nom = $"{numero}.docx";
        byte[] archive;
        using (var memoire = new MemoryStream())
        {
            using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
            using (var entree = zip.CreateEntry(nom, CompressionLevel.Optimal).Open())
                entree.Write(MaquetteRegistre.Docx());
            archive = memoire.ToArray();
        }
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numero, ["GDRG_EXTENSION"] = "docx", ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = nom,
            ["GDRG_REFERENCE"] = "MAQUETTE.MQTT_NUM_DOCUMENT_DOCX",
            ["GDRG_LOGIN_NT_ARCHIVAGE"] = geste.Agent.CompteWindows, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        // fix-ok: cause mesurée (lot 6, 20/12/2026) -- la v2.MAQUETTE de la copie de RIG_DEV a quatre bit obligatoires sans défaut
        // (MQTT_ENTETE_FORMAT_PLIEUSE, MQTT_USE_DOCX, MQTT_IS_ENVOI_MAIL_FORMAT_ORIGINE, MQTT_AFFICHER_VDOSSIER) que le schéma du dépôt V2 n'a
        // pas : l'insertion à trois colonnes levait « Cannot insert the value NULL » (500 à l'écran, reproduit par le banc).
        // Les valeurs : celles des maquettes Word publiées de RIG_DEV (0603_AVIS_CR_ENQUETE... : type RIG, USE_DOCX 1, les trois autres à 0).
        var valeurs = new Dictionary<string, object>
        {
            ["MQTT_CODE_MAQUETTE"] = MaquetteRegistre.Code, ["MQTT_LIBELLE"] = MaquetteRegistre.Libelle, ["MQTT_NUM_DOCUMENT_DOCX"] = numero,
            ["MQTT_EXTENSION"] = "docx", ["MQTT_TYPE_MAQUETTE"] = "RIG", ["MQTT_CODE_PROCESSUS_COMPATIBLE"] = PlisArrivee.ProcessusArrivee,
            ["MQTT_USE_DOCX"] = true, ["MQTT_ENTETE_FORMAT_PLIEUSE"] = false, ["MQTT_IS_ENVOI_MAIL_FORMAT_ORIGINE"] = false, ["MQTT_AFFICHER_VDOSSIER"] = false,
            ["MQTT_INFO_ERREUR_CONVERSION"] = "Maquette fournie par RIG v3 (registre des arrivées, TRA-005) : RIG v2 n'en a pas.",
        };
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.MAQUETTE", ct);
        var colonnes = valeurs.Keys.Where(presentes.Contains).ToList();
        await geste.EcrireAsync($"INSERT INTO v2.MAQUETTE ({string.Join(", ", colonnes)}) VALUES ({string.Join(", ", colonnes.Select(c => "@" + c))})", ct,
            [.. colonnes.Select(c => new SqlParameter("@" + c, valeurs[c]))]);
        return true;
    }
}
