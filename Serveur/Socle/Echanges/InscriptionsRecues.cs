using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES INSCRIPTIONS REÇUES PAR FICHIER (lot 6 du plan-30d57fd7, 25/12/2026). ÉTEINT PAR DÉFAUT.
//
// La V2 : Edi\DLL\EdiMetier\EdiInscription, deux échanges.
//   INS_M, les inscriptions en masse de Docapost (crédit-bail, location, réserve de propriété, sécurité sociale) :
//     1. TRAITER (EdiInscriptionInsMEdiEntrant.TraiterFichier) : un texte à colonnes fixes, page 1252. Une ligne « 10 » (créancier) fait un flux par greffe actif ;
//        une ligne « 50 » (inscription) fait un flux pour son greffe ;
//     2. INTÉGRER : le créancier s'il est neuf ou modifié ; le lot, l'inscription, son débiteur et la copie de ce qui a été reçu (EDI_IM_ORIGINE) ;
//     3. RÉPONDRE (EdiInscriptionInsMEdiSortant) : chaque lot facturé devient un flux, une ligne « 50 » de 2 560 caractères par inscription acceptée ou rejetée, et passe
//        « émis » ; les flux de tous les greffes font UN fichier INS_M_<numéro>.txt.
//     Entre les deux, l'agent contrôle, valide, facture et imprime les bordereaux : écran INS_M (EcrivainInscriptionsMasse.cs), qui écrit par le même écrivain
//     d'inscription que la saisie (EcrivainInscriptionsEndettement.cs).
//   INS_S, les mises sous surveillance d'Infogreffe (EdiInscriptionInsSEdiEntrant) : un dossier par débiteur (lignes 02, 42, 97) ; seul un mouvement « 00 » (en attente) entre,
//     un lot et un débiteur à traiter. Sa réponse : ReponseSurveillances.cs.
//
// ÉCARTS VOULUS : un même fichier reçu deux fois est refusé (RIG v2 le relisait sans rien écrire) ; la date de dernière réception s'écrit à l'intégration du greffe, pas au
// découpage ; les mouvements INS_S ignorés vont au journal technique au lieu d'un courriel.
// ============================================================

/// <summary>Un champ d'une ligne à colonnes fixes : <paramref name="SansZeros"/>, les zéros de tête sont ôtés (LigneInscription.cs, LigneRequerant.cs).</summary>
internal readonly record struct ChampFixe(string Nom, int Debut, int Longueur, bool SansZeros = false)
{
    public string Lire(string ligne)
    {
        var lu = ligne.Substring(Debut, Longueur);
        return (SansZeros ? lu.TrimStart('0') : lu).Trim();
    }
}

public static class InscriptionsRecues
{
    public const string CodeMasse = "INS_M", CodeSurveillance = "INS_S", ReglageDerniereReception = "IM_DATE_DERNIERE_RECEPTION";

    /// <summary>La longueur d'une ligne de la réponse (EdiInscriptionInsMEdiSortant._NB_CHAR_PAR_LIGNE).</summary>
    public const int LongueurLigne = 2560;

    internal static readonly ChampFixe[] ChampsInscription =
    [
        new("CodeEnregistrement", 0, 2, true), new("NumRequerant", 2, 8), new("NumLot", 10, 15, true), new("NumPublication", 25, 15, true), new("NumINSEE", 40, 9, true),
        new("CodeGreffe", 49, 4), new("NumDebiteur", 53, 8), new("RefContrat", 61, 32), new("StatutDebiteur", 93, 1), new("RaisonSoc1", 94, 64), new("RaisonSoc2", 158, 64),
        new("CptAdresse", 222, 38), new("NumVoie", 260, 8), new("TypeVoie", 268, 4), new("NomVoie", 272, 32), new("Localite", 304, 38), new("CodePostal", 342, 5),
        new("BureauDistributeur", 347, 32), new("Sigle", 379, 32), new("Activite", 411, 64), new("CodeFormeJuri", 475, 4), new("LibelleFormeJuri", 479, 92),
        new("TypeOperation", 571, 1), new("TypePublicite", 572, 2), new("Montant", 574, 12, true), new("Devise", 586, 3), new("DateFinContrat", 589, 8, true),
        new("DateInscription", 597, 8, true), new("NumInscription", 605, 20), new("DateRadiation", 625, 8, true), new("NumRadiation", 633, 20), new("TypeRadiation", 653, 1),
        new("MontantRadie", 654, 12, true), new("CodeRejet", 666, 3, true), new("DescriptionBien", 669, 1396), new("DateRelance", 2065, 8, true), new("ReferenceVirement", 2074, 30),
    ];

    internal static readonly ChampFixe[] ChampsRequerant =
    [
        new("CodeEnregistrement", 0, 2), new("IdentifiantRequerant", 2, 8), new("RaisonSoc1", 10, 64), new("RaisonSoc2", 74, 64), new("CptAdresse", 138, 38), new("NumVoie", 176, 8),
        new("TypeVoie", 184, 4), new("NomVoie", 188, 32), new("Localite", 220, 38), new("CodePostal", 258, 5), new("BureauDistributeur", 263, 32), new("Siren", 295, 9, true),
        new("GroupeAppartenance", 304, 100), new("DateDerniereModification", 404, 8),
    ];

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    private static DateTime Jour(string aaaammjj) => DateTime.TryParseExact(aaaammjj, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : throw new FormatException($"date illisible (« {aaaammjj} »)");

    private static string Fr10(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static DateTime Fr10(string d) => DateTime.ParseExact(d, "dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string? Vide(string? t) => string.IsNullOrEmpty(t) ? null : t;
    private static string V(XElement x, string nom) => x.Element(nom)?.Value ?? "";
    private static string Nom(XElement x) => (V(x, "RaisonSoc1") + " " + V(x, "RaisonSoc2")).Trim();
    private static byte[] Octets(XElement x) => new UTF8Encoding(false).GetBytes(new XDocument(x).ToString());

    // ------------------------------------------------------------------------------------------------ 1. LE FICHIER REÇU

    private sealed record FluxLu(string Greffe, string Reference, XElement Contenu);

    /// <summary>TraiterFichier : le fichier inscrit, puis un flux « extrait » par objet reçu. Une ligne illisible refuse tout le fichier, comme la V2. Rend les erreurs.</summary>
    /// <param name="greffes">Les greffes actifs : le créancier d'un fichier INS_M va à chacun.</param>
    public static async Task<(bool Pris, IReadOnlyList<string> Messages)> RecevoirAsync(SqlConnection commune, string codeEdi, string nom, byte[] contenu, string? origine, IReadOnlyCollection<string> greffes,
                                                                                        DateTime le, CancellationToken ct)
    {
        var messages = new List<string>();
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("""
            SELECT TOP (1) Id FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND Etat = @traite AND HASHBYTES('SHA2_256', Contenu) = @h;
            """, commune, tx))
        {
            deja.Parameters.AddWithValue("@edi", codeEdi);
            deja.Parameters.AddWithValue("@traite", EtatsFichierEntrant.Traite);
            deja.Parameters.AddWithValue("@h", SHA256.HashData(contenu));
            if (await deja.ExecuteScalarAsync(ct) is int id) return (false, [$"{codeEdi} : le fichier {nom} a déjà été reçu (fichier {id}), il n'est pas repris"]);
        }
        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, codeEdi, nom, "TXT", contenu, EtatsFichierEntrant.Recu, le, origine, null, null, ct);
        List<FluxLu> flux = [];
        string? erreur = null;
        try
        {
            var lignes = FluxSortants.Ansi.GetString(contenu).Split('\n').Select(l => l.TrimEnd('\r'));
            // Une demande de surveillance garde sa place dans le fichier : un caractère interdit en XML y devient une espace (DemandeSurveillance._ReplaceCaracteresInterdits, #2432).
            if (codeEdi != CodeMasse) lignes = lignes.Select(l => string.Concat(l.Select(c => XmlConvert.IsXmlChar(c) ? c : ' ')));
            flux = codeEdi == CodeMasse ? LireMasse(lignes, greffes) : LireSurveillances(lignes, nom, messages);
            // Le contenu doit pouvoir s'écrire en XML : un caractère interdit se refuse ici, avec le fichier.
            foreach (var f in flux) _ = Octets(f.Contenu);
            if (flux.Count == 0 && messages.Count == 0) erreur = $"Aucune donnée à traiter dans le fichier {nom}";
        }
        catch (Exception e) when (e is ArgumentException or FormatException or XmlException)
        {
            (flux, erreur) = ([], $"Erreur durant le traitement du fichier {nom} : {e.Message}");
        }
        foreach (var f in flux) await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, codeEdi, f.Greffe, "XML", Octets(f.Contenu), null, f.Reference, le, ct);
        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, le, null, null, ct);
        await tx.CommitAsync(ct);
        if (erreur is not null) messages.Add($"{codeEdi} : {erreur}");
        return (erreur is null, messages);
    }

    private static List<FluxLu> LireMasse(IEnumerable<string> lignes, IReadOnlyCollection<string> greffes)
    {
        var (arrivee, requerants, inscriptions) = (DateTime.MinValue, new List<string>(), new List<string>());
        foreach (var l in lignes.Where(l => l.Length >= 2))
            switch (l[..2])
            {
                case "01": arrivee = Jour(l.Substring(27, 8)); break;
                case "10": requerants.Add(l); break;
                case "50": inscriptions.Add(l); break;
            }
        XElement Contenu(string racine, ChampFixe[] champs, string ligne) => new(racine, champs.Select(c => new XElement(c.Nom, c.Lire(ligne))), new XElement("DateArrivee", Fr10(arrivee)));
        var flux = new List<FluxLu>();
        foreach (var x in requerants.Select(l => Contenu("LigneRequerant", ChampsRequerant, l)))
        {
            var reference = $"REQUERANT / {V(x, "IdentifiantRequerant")} / {Nom(x)} / {Fr10(Jour(V(x, "DateDerniereModification")))}";
            flux.AddRange(greffes.Select(g => new FluxLu(g, reference, x)));
        }
        flux.AddRange(inscriptions.Select(l => Contenu("LigneInscription", ChampsInscription, l)).Select(x =>
            new FluxLu(V(x, "CodeGreffe"), $"INSCRIPTION / E{V(x, "NumLot")} / {V(x, "NumPublication")} / {V(x, "NumRequerant")} / {Nom(x)}", x)));
        return flux;
    }

    /// <summary>Les dossiers d'un fichier INS_S (DemandeSurveillance.cs), un par débiteur. Un mouvement autre que « 00 » n'entre pas ; hors « 01 » (accusé), il est dit.</summary>
    private static List<FluxLu> LireSurveillances(IEnumerable<string> lignes, string nom, List<string> messages)
    {
        var (transmission, dossier, flux) = (DateTime.MinValue, new List<string>(), new List<FluxLu>());
        foreach (var l in lignes.Where(l => l.Length >= 4))
            switch (l.Substring(2, 2))
            {
                case "00": transmission = Jour(l.Substring(4, 8)); break;
                case "02": dossier = [l]; break;
                case "42": dossier.Add(l); break;
                case "97":
                    var x = Surveillance([.. dossier, l], transmission);
                    dossier = [];
                    var (client, adresse) = (x.Element("infosClient")!, x.Element("adresse")!);
                    var reference = $"{V(x, "TypeFichier")} / {V(x, "NumLot")} / {V(x, "NumSurveillance")} / {V(client, "DenominationRequis")} / {V(client, "Siren")} / {V(adresse, "NomClient")}";
                    var mouvement = V(client, "TypeMouvement");
                    if (mouvement == "00") flux.Add(new FluxLu(V(x, "CodeGreffe"), reference, x));
                    else if (mouvement != "01") messages.Add($"{CodeSurveillance} : fichier {nom}, surveillance non reprise, type de mouvement {mouvement} : {reference}");
                    break;
            }
        return flux;
    }

    private static XElement Surveillance(IReadOnlyList<string> lignes, DateTime transmission)
    {
        var lu = new Dictionary<string, string>(StringComparer.Ordinal);
        void Champ(string l, string nom, int debut, int longueur) => lu[nom] = l.Substring(debut, longueur).Trim();
        foreach (var l in lignes)
            switch (l.Substring(2, 2) == "42" ? l.Substring(4, 3) : l.Substring(2, 2))
            {
                case "02": Champ(l, "CodeGreffe", 14, 4); Champ(l, "TypeFichier", 18, 3); Champ(l, "NumLot", 21, 8); Champ(l, "NumSurveillance", 29, 10); break;
                case "001":
                    Champ(l, "CodeClient", 7, 8); Champ(l, "DateDemande", 15, 8); Champ(l, "CodeCatalogueIp", 23, 2); Champ(l, "RefClient", 25, 15); Champ(l, "Siren", 40, 10);
                    Champ(l, "TypeMouvement", 58, 2); Champ(l, "NumGestion", 60, 8); Champ(l, "NumDebiteur", 68, 8);
                    lu["DateDemande"] = Fr10(Jour(lu["DateDemande"]));
                    break;
                case "010": lu["DenominationRequis"] = string.Join(' ', l.Substring(7, 64).Split(' ', StringSplitOptions.RemoveEmptyEntries)); break;
                case "011": Champ(l, "AdresseRequis", 7, 64); break;
                case "012": Champ(l, "NumVoie", 7, 8); Champ(l, "TypeVoie", 15, 4); Champ(l, "LibelleVoie", 19, 20); Champ(l, "AdresseComplementaire", 39, 32); break;
                case "013": Champ(l, "CodePostal", 7, 5); Champ(l, "BureauDistributeur", 12, 26); Champ(l, "NomClient", 38, 42); break;
            }
        IEnumerable<XElement> X(params string[] noms) => noms.Select(n => new XElement(n, lu.GetValueOrDefault(n, "")));
        return new XElement("DEMANDE_SURVEILLANCE_INSCRIPTION", X("CodeGreffe"), new XElement("DateArrivee", Fr10(transmission)), X("NumLot", "NumSurveillance", "TypeFichier"),
            new XElement("infosClient", X("CodeClient", "DenominationRequis", "AdresseRequis", "DateDemande", "CodeCatalogueIp", "RefClient", "Siren", "TypeMouvement", "NumGestion", "NumDebiteur")),
            new XElement("adresse", X("NumVoie", "TypeVoie", "LibelleVoie", "AdresseComplementaire", "CodePostal", "BureauDistributeur", "NomClient")));
    }

    // ------------------------------------------------------------------------------------------------ 2. L'INTÉGRATION AU GREFFE

    /// <summary>IntegrerRig(greffe) : chaque flux dans son point de reprise, le greffe d'abord, puis l'état des flux. Une coupure entre les deux rejoue sans rien doubler.</summary>
    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string codeEdi, string greffe, DistributeurNumeros numeros,
                                                                  Func<DateTime> maintenant, CancellationToken ct)
    {
        var flux = await FluxEntrants.AIntegrerAsync(commune, codeEdi, greffe, ct);
        if (flux.Count == 0) return [];
        var (erreurs, issues) = (new List<string>(), new List<(FluxEntrantAIntegrer Flux, int? RigId, string Reference, string? Erreur)>());
        await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
        {
            var geste = Geste(baseGreffe, tx, maintenant(), numeros);
            var codes = await Codes.LireAsync(geste, ct);
            DateTime? arrivee = null;
            foreach (var f in flux)
            {
                ct.ThrowIfCancellationRequested();
                await tx.SaveAsync("flux", ct);
                try
                {
                    var x = XDocument.Parse(Encoding.UTF8.GetString(f.Flux ?? [])).Root!;
                    var (fait, detail, rigId) = x.Name.LocalName switch
                    {
                        "LigneRequerant" => await CreancierAsync(geste, codes, x, ct),
                        "LigneInscription" => await InscriptionAsync(geste, codes, x, f.Id, ct),
                        "DEMANDE_SURVEILLANCE_INSCRIPTION" => await SurveillanceAsync(geste, codes, x, f.Id, ct),
                        var autre => throw new InvalidDataException($"contenu inconnu « {autre} »"),
                    };
                    if (codeEdi == CodeMasse) arrivee = Fr10(V(x, "DateArrivee"));
                    issues.Add((f, rigId, $"{f.Reference} ({(fait || codeEdi != CodeMasse ? detail : "rien à faire car " + detail)})", null));
                }
                catch (Exception e) when (e is SqlException or InvalidDataException or XmlException or FormatException or ArgumentException or OverflowException)
                {
                    await tx.RollbackAsync("flux", ct);
                    issues.Add((f, null, f.Reference ?? "", $"Erreur d'intégration du flux entrant d'id {f.Id} sur le greffe {greffe} : {e.Message}"));
                }
            }
            if (arrivee is { } jour)
                await using (var cmd = new SqlCommand("UPDATE soc.Reglage SET Valeur = @v, AuteurModif = @a, DateModif = @le WHERE Code = @c AND ISNULL(Valeur, '') <> @v", baseGreffe, tx))
                {
                    cmd.Parameters.AddWithValue("@v", Fr10(jour));
                    cmd.Parameters.AddWithValue("@c", ReglageDerniereReception);
                    cmd.Parameters.AddWithValue("@a", DematComptesAnnuels.AgentEdi);
                    cmd.Parameters.AddWithValue("@le", geste.Maintenant);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
            await tx.CommitAsync(ct);
        }
        foreach (var (f, rigId, reference, erreur) in issues)
        {
            await FluxEntrants.FinirFluxAsync(commune, f.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, rigId, reference, erreur, maintenant(), ct);
            if (erreur is not null) erreurs.Add($"{codeEdi} : {erreur}");
        }
        return erreurs;
    }

    private static GesteEnCours Geste(SqlConnection baseGreffe, SqlTransaction tx, DateTime maintenant, DistributeurNumeros numeros)
        => new(baseGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
               new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), maintenant, numeros);

    private static async Task<int?> IdAsync(GesteEnCours geste, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        await using var r = await geste.LireAsync(sql, ct, p);
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    private static SqlParameter P(string nom, string valeur) => new(nom, SqlDbType.VarChar, 128) { Value = valeur };

    /// <summary>« REQUERANT » : un créancier de même numéro et de même date de modification est déjà là ; sinon il s'ajoute (l'ancien reste, pour ses lots).</summary>
    private static async Task<(bool Fait, string Detail, int? RigId)> CreancierAsync(GesteEnCours geste, Codes codes, XElement x, CancellationToken ct)
    {
        var (numero, modifieLe) = (V(x, "IdentifiantRequerant"), Jour(V(x, "DateDerniereModification")));
        if (await IdAsync(geste, "SELECT TOP (1) IMCRN_ID_IMCRN FROM v2.EDI_IM_CREANCIER WITH (UPDLOCK, HOLDLOCK) WHERE IMCRN_NUMERO_EDI = @n AND IMCRN_DATE_DERNIERE_MODIFICATION = @d ORDER BY IMCRN_ID_IMCRN DESC",
                ct, P("@n", numero), new SqlParameter("@d", modifieLe)) is not null)
            return (false, "créancier déjà existant", null);
        var adresse = await codes.AdresseAsync(geste, V(x, "NumVoie"), V(x, "TypeVoie"), V(x, "NomVoie"), V(x, "CodePostal"), V(x, "BureauDistributeur"), "", V(x, "CptAdresse"), V(x, "Localite"), ct);
        var id = await geste.InsererAsync("v2.EDI_IM_CREANCIER", "IMCRN_ID_IMCRN", new Dictionary<string, object?>
        {
            ["IMCRN_ID_ADRBS"] = adresse, ["IMCRN_NUMERO_EDI"] = numero, ["IMCRN_CIVILITE"] = "PM", ["IMCRN_NOM"] = Nom(x), ["IMCRN_ABREGE"] = Vide(FluxEntrants.Couper(V(x, "RaisonSoc1"), 16)),
            ["IMCRN_GROUPE_APPARTENANCE"] = V(x, "GroupeAppartenance"), ["IMCRN_DATE_DERNIERE_MODIFICATION"] = modifieLe,
            ["IMCRN_SUITE_ADRESSE"] = Vide((V(x, "CptAdresse") + " " + V(x, "Localite")).Trim()),
        }, ct);
        return (true, $"nouveau créancier d'id. {id}", null);
    }

    /// <summary>« INSCRIPTION » : le lot (« E » + son numéro) s'il est neuf, l'inscription si son numéro n'est pas déjà reçu, son débiteur et la copie d'origine.</summary>
    private static async Task<(bool Fait, string Detail, int? RigId)> InscriptionAsync(GesteEnCours geste, Codes codes, XElement x, int idFlux, CancellationToken ct)
    {
        var numeroLot = "E" + V(x, "NumLot");
        var lot = await IdAsync(geste, "SELECT IMLOT_ID_IMLOT FROM v2.EDI_IM_LOT WITH (UPDLOCK, HOLDLOCK) WHERE IMLOT_NUMERO_EDI = @n ORDER BY IMLOT_ID_IMLOT", ct, P("@n", numeroLot));
        var (fait, detail) = (lot is null, lot is null ? "nouveau" : "lot existant d'id. " + lot);
        if (lot is null)
        {
            var creancier = await IdAsync(geste, "SELECT TOP (1) IMCRN_ID_IMCRN FROM v2.EDI_IM_CREANCIER WHERE IMCRN_NUMERO_EDI = @n ORDER BY IMCRN_ID_IMCRN DESC", ct, P("@n", V(x, "NumRequerant")))
                            ?? throw new InvalidDataException($"Le créancier {V(x, "NumRequerant")} de l'inscription {numeroLot} est introuvable.");
            lot = await geste.InsererAsync("v2.EDI_IM_LOT", "IMLOT_ID_IMLOT", new Dictionary<string, object?>
            {
                ["IMLOT_NUMERO_EDI"] = numeroLot, ["IMLOT_ID_IMCRN"] = creancier, ["IMLOT_ETAT_TRAITEMENT"] = "A", ["IMLOT_DATE_ARRIVEE"] = Fr10(V(x, "DateArrivee")), ["IMLOT_ID_TRANSMISSION_ARRIVE"] = idFlux,
            }, ct);
            detail = "nouveau lot d'id. " + lot;
        }
        var publication = V(x, "NumPublication");
        if (await IdAsync(geste, "SELECT IMINS_ID_IMINS FROM v2.EDI_IM_INSCRIPTION WITH (UPDLOCK, HOLDLOCK) WHERE IMINS_NUMERO_EDI = @n ORDER BY IMINS_ID_IMINS", ct, P("@n", publication)) is { } deja)
            return (fait, $"{detail} / inscription existante d'id. {deja}", null);

        var type = codes.Type(V(x, "TypePublicite"));
        // Un type sans réglage cache la description (GetAffichageIsVisible(null) ?? false) ; un type inconnu la garde.
        var visible = type.Length == 0 || await EcrivainInscriptionsEndettement.ParametreAsync(geste, type, "EtatBienConDescription", geste.Maintenant, ct) is { Length: > 0 } affichage && affichage != "0";
        DateTime? expiration = V(x, "DateFinContrat") is { Length: > 0 } fin ? Jour(fin.Trim() is { Length: 6 } court ? "20" + court : fin.Trim()) : null; // le siècle manque parfois (WI 1760)
        // En centimes ; un seul chiffre fait échouer la V2 (Substring), donc la ligne.
        decimal? montant = V(x, "Montant") is { Length: > 0 } m ? m.Length < 2 ? throw new FormatException($"montant illisible (« {m} »)") : decimal.Parse(m, NumberStyles.None, CultureInfo.InvariantCulture) / 100 : null;
        var (description, monnaie) = (V(x, "DescriptionBien"), V(x, "Devise") is { Length: > 0 } devise ? devise : "EUR");
        var inscription = await geste.InsererAsync("v2.EDI_IM_INSCRIPTION", "IMINS_ID_IMINS", new Dictionary<string, object?>
        {
            ["IMINS_ID_IMLOT"] = lot, ["IMINS_NUMERO_EDI"] = publication, ["IMINS_ETAT_TRAITEMENT"] = "A", ["IMINS_TYPE_INSCRIPTION"] = Vide(type), ["IMINS_DATE_EXPIRATION"] = expiration,
            ["IMINS_DESCRIPTION_BIEN"] = visible ? Vide(description) : null, ["IMINS_MONTANT_TOTAL"] = montant, ["IMINS_MONNAIE"] = monnaie, ["IMINS_REFERENCE_CONTRAT"] = Vide(V(x, "RefContrat")),
            // La sécurité sociale : la description reçue devient le commentaire publiable.
            ["IMINS_TEXTE_COMMENTAIRE"] = type == "S" ? Vide(description) : null, ["IMINS_COMMENTAIRE_PUBLIABLE"] = type == "S",
        }, ct);

        var adresse = await codes.AdresseAsync(geste, V(x, "NumVoie"), V(x, "TypeVoie"), V(x, "NomVoie"), V(x, "CodePostal"), V(x, "BureauDistributeur"), "", V(x, "CptAdresse"), V(x, "Localite"), ct);
        var (siren, physique) = (Vide(V(x, "NumINSEE")), V(x, "StatutDebiteur") == "A");
        if (siren == "000000000") siren = null;
        var civilite = !physique ? "PM" : V(x, "LibelleFormeJuri") switch { "Monsieur" => "MR", "Madame" => "MME", "Mademoiselle" => "MLLE", "Maître" or "Maitre" => "ME", _ => "ND" };
        // La personne reçue, telle quelle dans le débiteur et dans sa copie d'origine.
        Dictionary<string, object?> Personne(string prefixe) => new()
        {
            [prefixe + "ID_IMINS"] = inscription, [prefixe + "ID_ADRBS"] = adresse, [prefixe + "CIVILITE"] = civilite, [prefixe + "DESIGNATION"] = physique ? Vide(Nom(x)) : null,
            [prefixe + "PATRONYME"] = physique ? Vide(V(x, "RaisonSoc1")) : null, [prefixe + "PRENOMS"] = physique ? Vide(V(x, "RaisonSoc2")) : null,
            [prefixe + "DENOMINATION"] = physique ? null : Vide(Nom(x)), [prefixe + "NUM_SIREN"] = siren,
        };
        await geste.InsererAsync("v2.EDI_IM_ORIGINE", "IMORI_ID_IMORI", new Dictionary<string, object?>(Personne("IMORI_"))
        {
            ["IMORI_DATE_EXPIRATION"] = expiration, ["IMORI_DESCRIPTION_BIEN"] = Vide(description), ["IMORI_MONTANT_TOTAL"] = montant ?? 0m, ["IMORI_MONNAIE"] = monnaie,
        }, ct);
        var debiteur = await geste.InsererAsync("v2.EDI_IM_DEBITEUR", "IMDEB_ID_IMDEB", new Dictionary<string, object?>(Personne("IMDEB_"))
        {
            ["IMDEB_NUM_ORDRE"] = (short)1, ["IMDEB_NUMERO_EDI"] = Vide(V(x, "NumDebiteur")), ["IMDEB_FORME_JURIDIQUE_UTI"] = codes.Forme(V(x, "CodeFormeJuri")),
            ["IMDEB_LIBELLE_FORME_JURI"] = Vide(V(x, "LibelleFormeJuri")), ["IMDEB_ACTIVITE"] = Vide(V(x, "Activite")),
        }, ct);
        return (true, $"{detail} / nouvelle inscription d'id. {inscription} / nouveau débiteur d'id. {debiteur} ({(physique ? "PP" : "PM / " + siren)})", null);
    }

    /// <summary>« INS_S » : rien si la même surveillance du même lot attend ou est acceptée (une rejetée revient) ; sinon le lot en attente de ce jour, et son débiteur.</summary>
    private static async Task<(bool Fait, string Detail, int? RigId)> SurveillanceAsync(GesteEnCours geste, Codes codes, XElement x, int idFlux, CancellationToken ct)
    {
        var (numeroLot, surveillance, arrivee) = (V(x, "NumLot"), V(x, "NumSurveillance"), Fr10(V(x, "DateArrivee")));
        var (client, a) = (x.Element("infosClient")!, x.Element("adresse")!);
        if (await IdAsync(geste, """
                SELECT TOP (1) d.ISDEB_ID_ISDEB FROM v2.EDI_IS_DEBITEUR AS d WITH (UPDLOCK, HOLDLOCK) JOIN v2.EDI_IS_LOT AS l ON l.ISLOT_ID_ISLOT = d.ISDEB_ID_ISLOT
                WHERE d.ISDEB_NUM_SURVEILLANCE = @s AND l.ISLOT_NUMERO_EDI = @l AND d.ISDEB_ETAT_TRAITEMENT IN ('A', 'V')
                """, ct, P("@s", surveillance), P("@l", numeroLot)) is not null)
            return (false, "rien à faire car débiteur(s) déjà existant(s) dans une demande identique en attente ou acceptée", null);
        var lot = await IdAsync(geste, "SELECT ISLOT_ID_ISLOT FROM v2.EDI_IS_LOT WITH (UPDLOCK, HOLDLOCK) WHERE ISLOT_NUMERO_EDI = @n AND ISLOT_DATE_ARRIVEE = @d AND ISLOT_ETAT_TRAITEMENT = 'A' ORDER BY ISLOT_ID_ISLOT",
                                ct, P("@n", numeroLot), new SqlParameter("@d", arrivee));
        var detail = $"{(lot is null ? "nouveau lot" : "lot existant")} d'id. ";
        lot ??= await geste.InsererAsync("v2.EDI_IS_LOT", "ISLOT_ID_ISLOT", new Dictionary<string, object?>
        {
            ["ISLOT_NUMERO_EDI"] = numeroLot, ["ISLOT_ETAT_TRAITEMENT"] = "A", ["ISLOT_DATE_ARRIVEE"] = arrivee, ["ISLOT_CODE_CLIENT"] = Vide(V(client, "CodeClient")),
            ["ISLOT_NOM_CLIENT"] = Vide(V(a, "NomClient")), ["ISLOT_ID_TRANSMISSION_ARRIVEE"] = idFlux,
        }, ct);
        var adresse = await codes.AdresseAsync(geste, V(a, "NumVoie"), V(a, "TypeVoie"), V(a, "LibelleVoie"), V(a, "CodePostal"), V(a, "BureauDistributeur"), V(client, "AdresseRequis"),
                                               V(a, "AdresseComplementaire"), "", ct);
        var debiteur = await geste.InsererAsync("v2.EDI_IS_DEBITEUR", "ISDEB_ID_ISDEB", new Dictionary<string, object?>
        {
            ["ISDEB_ID_ISLOT"] = lot, ["ISDEB_ID_ADRBS"] = adresse, ["ISDEB_ETAT_TRAITEMENT"] = "A", ["ISDEB_NUM_SURVEILLANCE"] = Vide(surveillance), ["ISDEB_REF_CLIENT"] = Vide(V(client, "RefClient")),
            ["ISDEB_DATE_DEMANDE"] = Fr10(V(client, "DateDemande")), ["ISDEB_CODE_CATALOGUE_IP"] = Vide(V(client, "CodeCatalogueIp")), ["ISDEB_TYPE_MOUVEMENT"] = Vide(V(client, "TypeMouvement")),
            ["ISDEB_SIREN"] = Vide(V(client, "Siren")), ["ISDEB_DENOMINATION"] = Vide(V(client, "DenominationRequis")),
        }, ct);
        return (true, $"{detail}{lot} / nouveau débiteur d'id. {debiteur}", debiteur);
    }

    // ------------------------------------------------------------------------------------------------ LES CODES DU FICHIER ET L'ADRESSE

    /// <summary>Les listes du greffe que le fichier désigne par ses propres codes : types d'inscription, de voie, formes juridiques. Lues une fois par passage.</summary>
    private sealed class Codes(IReadOnlyList<(string Code, string Libelle)> voies, IReadOnlyList<(string Liste, string Greffe, string Recu)> recus, IReadOnlyList<(string Type, string Recu)> types)
    {
        internal static async Task<Codes> LireAsync(GesteEnCours geste, CancellationToken ct)
        {
            var (voies, recus, types) = (new List<(string, string)>(), new List<(string, string, string)>(), new List<(string, string)>());
            await using (var r = await geste.LireAsync("SELECT Code, ISNULL(Libelle, '') FROM ref.TypeVoie ORDER BY 2, 1", ct))
                while (await r.ReadAsync(ct)) voies.Add((r.GetString(0).Trim(), r.GetString(1).Trim()));
            await using (var r = await geste.LireAsync("SELECT Liste, CodeGreffe, CodePartenaire FROM edi.EquivalenceCode WHERE Partenaire = @p ORDER BY Liste, CodeGreffe", ct,
                             new SqlParameter("@p", ReglesEquivalences.Inscriptions)))
                while (await r.ReadAsync(ct)) recus.Add((r.GetString(0), r.GetString(1).Trim(), r.GetString(2).Trim()));
            await using (var r = await geste.LireAsync("SELECT Code, CodeCommandeWeb FROM rcs.TypeSurete WHERE CodeCommandeWeb <> '' ORDER BY Code", ct))
                while (await r.ReadAsync(ct)) types.Add((r.GetString(0).Trim(), r.GetString(1).Trim()));
            if (recus.Count == 0)
                throw new InvalidOperationException("Les codes des fichiers d'inscriptions (edi.EquivalenceCode, « InscriptionsRecues ») sont absents de la base du greffe : réimportez-la avant d'intégrer.");
            return new Codes(voies, recus, types);
        }

        private static bool Egal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        internal string Type(string recu) => recu.Length == 0 ? "" : types.FirstOrDefault(t => Egal(t.Recu, recu)).Type ?? "";

        private string? Recu(string liste, string recu) => recu.Length == 0 ? null : recus.FirstOrDefault(c => c.Liste == liste && c.Recu.Split(';').Any(p => Egal(p, recu))).Greffe;

        internal string? Forme(string recu) => Recu("ref.FormeJuridique", recu);

        /// <summary>GetTYPE_VOIE, GetTypeVoieByTypeVoieInsMInsS, GetTypeVoieByLibelleEcran : le code du greffe, celui du fichier, le début d'un libellé.</summary>
        private string? Voie(string recue)
        {
            var type = Egal(recue, "RUE") ? "R" : recue;
            if (type.Length == 0) return null;
            return voies.FirstOrDefault(t => Egal(t.Code, type)).Code ?? Recu("ref.TypeVoie", recue)
                   ?? (Egal(recue.Trim(), "LE") ? null : voies.FirstOrDefault(t => t.Libelle.StartsWith(recue, StringComparison.OrdinalIgnoreCase)).Code);
        }

        /// <summary>VerifTypeVoie : le même type, ponctuation ôtée ; « le » n'en est pas un.</summary>
        private string VoieVerifiee(string recue)
        {
            var mot = string.Concat(recue.Where(c => !".-',;:_&".Contains(c)));
            return Egal(mot.Trim(), "LE") ? "" : Voie(mot) ?? "";
        }

        /// <summary>DecoupageLigneAdresse : « 528 AVENUE DE SAVOIE » reçu en une ligne -- le numéro, son complément, le type, puis la voie.</summary>
        private (string Numero, string Complement, string Type, string Voie) Decouper(string ligne)
        {
            var mots = new Queue<string>(ligne.Split(' '));
            var (numero, complement, type) = ("", "", "");
            if (int.TryParse(mots.Peek(), out var n) && n > 0)
            {
                numero = n.ToString(CultureInfo.InvariantCulture);
                mots.Dequeue();
                if (mots.TryPeek(out var suivant))
                {
                    complement = suivant.ToUpperInvariant() switch { "BIS" or "B" => "B", "TER" or "T" => "T", "QUATER" or "Q" => "Q", _ => "" };
                    if (complement.Length > 0) mots.Dequeue();
                }
            }
            if (mots.TryPeek(out var mot) && (type = VoieVerifiee(mot)).Length > 0) mots.Dequeue();
            return (numero, complement, type, string.Join(' ', mots).TrimStart());
        }

        /// <summary>
        /// EdiInscription.CreateAdresseBase puis AdresseBase.CreateAdresseBase « forcée » : l'adresse reçue, rapprochée du fichier postal (<see cref="AdresseCommandeInfogreffe"/>), reprise si
        /// le greffe l'a déjà. Une commune inconnue ne la refuse pas : elle garde ce qui a été reçu.
        /// </summary>
        internal async Task<int> AdresseAsync(GesteEnCours geste, string numero, string typeRecu, string libelle, string codePostal, string bureau, string complete, string complement, string localite,
                                              CancellationToken ct)
        {
            var nom = libelle.Length == 0 && complete.Length > 0 ? complete : libelle;
            var suite = libelle.Length > 0 && complete.Length > 0 ? (complement + " " + complete).Trim() : complement;
            if (localite.Length > 0 && localite != bureau) suite = (suite + " " + localite).Trim();
            var (type, indice) = (Voie(typeRecu) ?? typeRecu, "");
            (var ville, var postal, var cedex) = AnomaliesEnrolement.TraiterVille(bureau, codePostal);
            postal = string.Concat((postal ?? "").TakeWhile(char.IsDigit));
            if (type.Length > 0 || numero.Length > 0)
            {
                var verifie = VoieVerifiee(type);
                if (verifie.Length == 0) nom = type + " " + nom;
                type = verifie;
            }
            else (numero, indice, type, nom) = Decouper(nom);
            var poste = await AdresseCommandeInfogreffe.FichierPostalAsync(geste, postal, ville, false, type, nom, ct);
            var insee = "";
            if (poste.Ville is not null) (ville, insee, nom) = (poste.Ville, poste.Insee, poste.Voie);
            // « Grande Rue » : un type de voie seul en devient le nom.
            if (nom.Trim().Length == 0 && type.Length > 0) (nom, type) = (voies.FirstOrDefault(t => Egal(t.Code, type)).Libelle ?? type, "");
            return await AdresseCommandeInfogreffe.ReprendreOuCreerAsync(geste, new AdresseCommandeInfogreffe.Adresse(numero, indice, type, nom, postal, ville, "FRA", "", suite, insee, cedex), ct);
        }
    }

    // ------------------------------------------------------------------------------------------------ 3. LA RÉPONSE DES INSCRIPTIONS EN MASSE

    /// <summary>EdiInscription.FormatAlphanumerique : sans blancs autour, coupé ou complété.</summary>
    private static string A(string? texte, int longueur) => FluxSortants.Alphanumerique((texte ?? "").Trim(), longueur);
    private static string N(string? nombre, int longueur) => FluxSortants.Numerique(nombre ?? "", longueur);
    private static string Centimes(decimal montant) => montant.ToString("0.00", CultureInfo.InvariantCulture).Replace(".", "", StringComparison.Ordinal);

    /// <summary>Un lot facturé attend-il sa réponse ?</summary>
    public static async Task<bool> ReponsesDuesAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM v2.EDI_IM_LOT WHERE IMLOT_ETAT_TRAITEMENT = 'F'", baseGreffe);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>
    /// ExtraireRig : un flux par lot facturé (« F »), dans l'ordre de son numéro, puis le lot « émis » (« E »). Le flux d'abord, le lot ensuite : une coupure entre les deux reprend le même flux
    /// (<see cref="FluxSortants.EcrireAsync"/>) ou, s'il est déjà dans un fichier, ne le refait pas (<see cref="FluxSortants.DejaPrepareAsync"/>).
    /// </summary>
    public static async Task<IReadOnlyList<string>> ExtraireAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (lots, erreurs) = (new List<(int Id, string Numero, string Creancier, string Facture)>(), new List<string>());
        await using (var r = await LectureV2.LireAsync(baseGreffe, null, $"""
            SELECT l.IMLOT_ID_IMLOT, l.IMLOT_NUMERO_EDI, ISNULL(c.IMCRN_NUMERO_EDI, ''), {InscriptionsMasseV2.FactureDuLot}
            FROM v2.EDI_IM_LOT AS l LEFT JOIN v2.EDI_IM_CREANCIER AS c ON c.IMCRN_ID_IMCRN = l.IMLOT_ID_IMCRN WHERE l.IMLOT_ETAT_TRAITEMENT = 'F' ORDER BY l.IMLOT_NUMERO_EDI
            """, ct))
            while (await r.ReadAsync(ct)) lots.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetString(3).Trim()));
        foreach (var lot in lots)
        {
            ct.ThrowIfCancellationRequested();
            var lignes = await LignesDeReponseAsync(baseGreffe, greffe, lot.Id, lot.Numero, lot.Creancier, lot.Facture, ct);
            var fausses = lignes.Select((l, i) => (l.Length, Rang: i + 1)).Where(l => l.Length != LongueurLigne).Select(l => $"La taille de la ligne n°{l.Rang} ne fait pas {LongueurLigne} caractères.").ToList();
            var erreur = fausses.Count > 0 ? string.Join("\r\n", fausses) : null;
            var flux = FluxSortants.Ansi.GetBytes(string.Join("\r\n", lignes));
            await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
            {
                if (!await FluxSortants.DejaPrepareAsync(commune, tx, CodeMasse, greffe, lot.Id, flux, ct))
                    await FluxSortants.EcrireAsync(commune, tx, CodeMasse, greffe, lot.Id, erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction, flux, "TXT",
                                                   $"{lot.Numero} / {lot.Facture}", erreur, maintenant(), ct);
                await tx.CommitAsync(ct);
            }
            if (erreur is not null) erreurs.Add($"{CodeMasse} : réponse du lot {lot.Numero} (greffe {greffe}) : {erreur}");
            await using var emis = new SqlCommand("UPDATE v2.EDI_IM_LOT SET IMLOT_ETAT_TRAITEMENT = 'E' WHERE IMLOT_ID_IMLOT = @id AND IMLOT_ETAT_TRAITEMENT = 'F'", baseGreffe);
            emis.Parameters.AddWithValue("@id", lot.Id);
            await emis.ExecuteNonQueryAsync(ct);
        }
        return erreurs;
    }

    /// <summary>Les lignes « 50 » d'un lot : les acceptées, puis les rejetées (ORDER BY IMINS_ETAT_TRAITEMENT DESC). Une acceptée dit ce qui a été inscrit, une rejetée ce qui avait été reçu.</summary>
    internal static async Task<List<string>> LignesDeReponseAsync(SqlConnection baseGreffe, string greffe, int idLot, string numeroLot, string creancier, string facture, CancellationToken ct)
    {
        var lignes = new List<string>();
        await using var r = await LectureV2.LireAsync(baseGreffe, null, """
            SELECT i.IMINS_NUMERO_EDI, i.IMINS_ETAT_TRAITEMENT AS Etat, i.IMINS_REFERENCE_CONTRAT, i.IMINS_MOTIF_REJET, t.CodeCommandeWeb,
                d.IMDEB_NUMERO_EDI, d.IMDEB_ACTIVITE, d.IMDEB_LIBELLE_FORME_JURI, f.CodePartenaire AS Forme,
                CASE WHEN a.Oui = 1 THEN e.Siren ELSE d.IMDEB_NUM_SIREN END AS Siren, CASE WHEN a.Oui = 1 THEN e.Civilite ELSE d.IMDEB_CIVILITE END AS Civilite,
                CASE WHEN a.Oui = 1 THEN COALESCE(NULLIF(e.Denomination, ''), e.Patronyme) ELSE COALESCE(NULLIF(d.IMDEB_DENOMINATION, ''), d.IMDEB_PATRONYME) END AS Nom,
                CASE WHEN a.Oui = 1 THEN e.Prenoms ELSE d.IMDEB_PRENOMS END AS Prenoms,
                CASE WHEN a.Oui = 1 THEN n.NumeroInscription ELSE i.IMINS_NUM_INSCRIPTION END AS Numero, CASE WHEN a.Oui = 1 THEN n.DateInscription ELSE i.IMINS_DATE_INSCRIPTION END AS DateInscription,
                CASE WHEN a.Oui = 1 THEN b.Description ELSE i.IMINS_DESCRIPTION_BIEN END AS Description,
                CASE WHEN a.Oui = 1 THEN n.MontantTotal ELSE i.IMINS_MONTANT_TOTAL END AS Montant, CASE WHEN a.Oui = 1 THEN n.Monnaie ELSE i.IMINS_MONNAIE END AS Monnaie,
                CASE WHEN a.Oui = 1 THEN n.DateExpiration ELSE i.IMINS_DATE_EXPIRATION END AS Expiration,
                x.PreAdresse, x.SuiteAdresse, x.NumeroVoie, x.ComplementNumero, COALESCE(x.TypeVoie, '') AS TypeVoie, x.NomVoie, x.CodePostal, x.Localite
            FROM v2.EDI_IM_INSCRIPTION AS i
            CROSS APPLY (SELECT CASE WHEN i.IMINS_ETAT_TRAITEMENT = 'V' THEN 1 ELSE 0 END AS Oui) AS a
            LEFT JOIN rcs.TypeSurete AS t ON t.Code = i.IMINS_TYPE_INSCRIPTION
            OUTER APPLY (SELECT TOP (1) * FROM v2.EDI_IM_DEBITEUR WHERE IMDEB_ID_IMINS = i.IMINS_ID_IMINS ORDER BY IMDEB_ID_IMDEB) AS d
            OUTER APPLY (SELECT TOP (1) * FROM rcs.PartieSureteNommee WHERE a.Oui = 1 AND Qualite = N'Debiteur' AND IdSurete = i.IMINS_ID_INSCR ORDER BY Id) AS e
            OUTER APPLY (SELECT TOP (1) Description FROM rcs.BienGreve WHERE a.Oui = 1 AND IdSurete = i.IMINS_ID_INSCR ORDER BY Ordre, Id) AS b
            LEFT JOIN rcs.Surete AS n ON n.Id = i.IMINS_ID_INSCR
            LEFT JOIN edi.EquivalenceCode AS f ON f.Partenaire = @p AND f.Liste = 'ref.FormeJuridique' AND f.CodeGreffe = NULLIF(d.IMDEB_FORME_JURIDIQUE_UTI, '')
            LEFT JOIN rcs.Adresse AS x ON x.Id = CASE WHEN a.Oui = 1 THEN e.IdAdresse ELSE d.IMDEB_ID_ADRBS END
            WHERE i.IMINS_ID_IMLOT = @lot AND i.IMINS_ETAT_TRAITEMENT IN ('V', 'N') ORDER BY i.IMINS_ETAT_TRAITEMENT DESC, i.IMINS_ID_IMINS
            """, ct, new SqlParameter("@lot", idLot), new SqlParameter("@p", ReglesEquivalences.Inscriptions));
        while (await r.ReadAsync(ct))
        {
            string T(string colonne) => FormeLigne.Texte(r, colonne);
            string D(string colonne) => FormeLigne.DateDe(r, colonne) is { } d ? d.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : "0";
            var (rejet, montant) = (T("IMINS_MOTIF_REJET"), r["Montant"] is DBNull ? (decimal?)null : Convert.ToDecimal(r["Montant"], CultureInfo.InvariantCulture));
            var voie = T("NumeroVoie").Trim();
            var type = T("TypeVoie").Trim().ToUpperInvariant();
            lignes.Add(string.Concat("50", A(creancier, 8), N(numeroLot[1..], 15), N(T("IMINS_NUMERO_EDI"), 15), N(T("Siren") is { Length: > 0 } s ? s : "0", 9), N(greffe, 4), A(T("IMDEB_NUMERO_EDI"), 8),
                A(T("IMINS_REFERENCE_CONTRAT"), 32), T("Civilite") == "PM" ? "B" : "A", A(T("Nom"), 64), A(T("Prenoms"), 64), A(T("PreAdresse") + " " + T("SuiteAdresse"), 38),
                A(voie.Length > 0 ? voie + T("ComplementNumero") : "", 8), A(type == "R" ? "RUE" : type, 4), A(T("NomVoie"), 32), A("", 38), N(r["CodePostal"] is DBNull ? "" : T("CodePostal"), 5), A(T("Localite"), 32),
                A("", 32), A(T("IMDEB_ACTIVITE"), 64), A(T("Forme"), 4), A(T("IMDEB_LIBELLE_FORME_JURI"), 92), "I", N(T("CodeCommandeWeb") is { Length: > 0 } p ? p : "0", 2),
                N(montant is { } m ? Centimes(m) : "0", 12), A(montant is null ? "" : T("Monnaie"), 3), N(D("Expiration"), 8), N(rejet.Length > 0 && T("Etat") == "V" ? "0" : D("DateInscription"), 8), A(T("Numero"), 20),
                N("0", 8), A("", 20), A("", 1), N("0", 12), N(rejet.Length > 0 ? rejet : "0", 3), A(T("Description"), 1396), N("0", 8), A(facture, 30), A("", 457)));
        }
        return lignes;
    }

    /// <summary>ConstruireFichier : UN fichier pour tous les greffes actifs, entête « 01 », les lignes, fin « 99 » avec leur nombre ; chaque lot note le fichier qui l'emporte. Rend son nom, ou null.</summary>
    /// <param name="ouvrir">Ouvre la base V3 d'un greffe.</param>
    public static async Task<string?> ConstruireAsync(SqlConnection commune, IReadOnlyCollection<string> greffes, Func<string, CancellationToken, Task<SqlConnection>> ouvrir, string? idfCft, string? dossier,
                                                      Func<DateTime> maintenant, CancellationToken ct)
    {
        IReadOnlyList<FluxAReunir> flux;
        string nom;
        int id;
        await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
        {
            flux = await FluxSortants.AReunirAsync(commune, tx, CodeMasse, greffes, ct);
            if (flux.Count == 0) return null;
            var le = maintenant();
            id = await FluxSortants.InscrireFichierAsync(commune, tx, CodeMasse, "TXT", idfCft, le, ct);
            nom = $"{CodeMasse}_{id.ToString(CultureInfo.InvariantCulture)}.txt";
            // Un lot sans inscription ne donne aucune ligne (StreamReader.ReadLine sur un flux vide).
            List<string> lignes = [.. flux.Select(f => FluxSortants.Ansi.GetString(f.Flux)).Where(t => t.Length > 0).SelectMany(t => t.Split("\r\n"))];
            var contenu = FluxSortants.Ansi.GetBytes(string.Join("\r\n",
                [A("01" + A("RETOURS DE PUBLICITES", 25) + le.ToString("yyyyMMdd", CultureInfo.InvariantCulture), LongueurLigne), .. lignes,
                 A("99" + A("FIN DE FICHIER", 25) + N((lignes.Count + 2).ToString(CultureInfo.InvariantCulture), 8), LongueurLigne)]));
            await FluxSortants.FinirFichierAsync(commune, tx, id, nom, contenu, dossier is null ? null : Path.Combine(dossier, nom), [.. flux.Select(f => f.Id)], le, ct);
            if (dossier is not null)
            {
                Directory.CreateDirectory(dossier);
                await File.WriteAllBytesAsync(Path.Combine(dossier, nom), contenu, ct);
            }
            await tx.CommitAsync(ct);
        }
        foreach (var g in flux.Where(f => f.RigId is not null).GroupBy(f => f.CodeGreffe))
        {
            await using var cn = await ouvrir(g.Key, ct);
            await using var cmd = new SqlCommand("UPDATE v2.EDI_IM_LOT SET IMLOT_ID_TRANSMISSION_DEPART = @f WHERE IMLOT_ID_IMLOT IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@lots, ','))", cn);
            cmd.Parameters.AddWithValue("@f", id);
            cmd.Parameters.AddWithValue("@lots", string.Join(',', g.Select(f => f.RigId)));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return nom;
    }
}

/// <summary>
/// L'échange, éteint tant que <see cref="CleGreffes"/> est vide. Au fil de la journée, les fichiers déposés dans <see cref="CleDossier"/>, un sous-dossier par échange (INS_M, INS_S), sont lus une fois
/// (par le premier greffe actif) puis intégrés dans chaque greffe ; le soir (<see cref="CleHeure"/>, 22 h comme la V2), la réponse des lots facturés est construite dans le dossier de sortie. L'envoi
/// reste à TransportFichiers.cs, éteint lui aussi.
/// </summary>
public sealed class EchangeInscriptions(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                        TimeProvider? horloge = null) : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string Section = "Echanges:Inscriptions", CleGreffes = Section + ":Greffes", CleDossier = Section + ":DossierReception", CleHeure = Section + ":HeureReponse", CleIdf = Section + ":IdfCft",
        NomTraitement = "echanges-inscriptions", ChargeRecevoir = "recevoir", ChargeIntegrer = "integrer", ChargeExtraire = "extraire", ChargeConstruire = "construire";

    /// <summary>L'identifiant CFT des réponses (EDI_SORTANT.EDISOR_CFT_IDF, EDI_GREFFE_2025).</summary>
    public const string IdfParDefaut = "GPOREAMI";

    private static readonly string[] Echanges = [InscriptionsRecues.CodeMasse, InscriptionsRecues.CodeSurveillance];

    public override string Nom => NomTraitement;

    private List<string> EnAttente(string code)
        => Configuration[CleDossier]?.Trim() is { Length: > 0 } racine && Directory.Exists(Path.Combine(racine, code))
            ? [.. Directory.EnumerateFiles(Path.Combine(racine, code), "*.*", SearchOption.TopDirectoryOnly).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".rcv" or ".txt").Order(StringComparer.OrdinalIgnoreCase)] : [];

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var charges = new List<string>();
        var premier = greffe.Code == (await ActifsAsync(ct)).FirstOrDefault();
        if (premier && Echanges.Any(c => EnAttente(c).Count > 0)) charges.Add(ChargeRecevoir);
        foreach (var code in Echanges)
            if (await FluxEntrants.FluxAIntegrerAsync(cn, code, greffe.Code, ct)) { charges.Add(ChargeIntegrer); break; }
        // Les greffes extraient, puis UN fichier les réunit : un lot facturé après 22 h part le lendemain, comme avec les tâches de la V2.
        var (heure, cinq) = (Heure(CleHeure, new TimeSpan(22, 0, 0)), TimeSpan.FromMinutes(5));
        var t = local.TimeOfDay;
        if (Dans(t, heure, heure + cinq))
        {
            await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
            if (await InscriptionsRecues.ReponsesDuesAsync(baseGreffe, ct)) charges.Add(ChargeExtraire);
        }
        else if (premier && Dans(t, heure + cinq, heure + TimeSpan.FromMinutes(60)) && (await FluxSortants.AReunirAsync(cn, null, InscriptionsRecues.CodeMasse, await ActifsAsync(ct), ct)).Count > 0)
            charges.Add(ChargeConstruire);
        return charges;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        var erreurs = new List<string>();
        switch (charge)
        {
            case ChargeRecevoir:
                var actifs = await ActifsAsync(ct);
                foreach (var code in Echanges)
                    foreach (var fichier in EnAttente(code))
                    {
                        byte[] contenu;
                        try { contenu = await File.ReadAllBytesAsync(fichier, ct); }
                        catch (IOException) { continue; }   // encore en cours d'écriture : au passage suivant
                        var (pris, messages) = await InscriptionsRecues.RecevoirAsync(cn, code, Path.GetFileName(fichier), contenu, fichier, actifs, Maintenant(), ct);
                        erreurs.AddRange(messages);
                        var rangement = Path.Combine(Path.GetDirectoryName(fichier)!, pris ? TransportFichiers.DossierTraites : TransportFichiers.DossierRejetes);
                        Directory.CreateDirectory(rangement);
                        File.Move(fichier, Path.Combine(rangement, Path.GetFileName(fichier)), overwrite: true);
                    }
                return erreurs;
            case ChargeIntegrer or ChargeExtraire:
                await using (var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct))
                {
                    if (charge == ChargeExtraire) return await InscriptionsRecues.ExtraireAsync(cn, baseGreffe, greffe, Maintenant, ct);
                    foreach (var code in Echanges) erreurs.AddRange(await InscriptionsRecues.IntegrerAsync(cn, baseGreffe, code, greffe, numeros, Maintenant, ct));
                    return erreurs;
                }
            case ChargeConstruire:
                await InscriptionsRecues.ConstruireAsync(cn, await ActifsAsync(ct), Catalogue.OuvrirBaseV3Async, Configuration[CleIdf] ?? IdfParDefaut, Dossier(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie), Maintenant, ct);
                return [];
            default: throw ChargeInconnue(charge);
        }
    }
}
