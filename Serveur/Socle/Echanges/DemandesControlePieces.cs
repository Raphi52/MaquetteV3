using System.Collections.Concurrent;
using System.Data;
using System.Globalization;
using System.Runtime.Serialization;
using System.Text;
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
/// LA DEMANDE DE CONTROLE D'UNE PIECE AU LECTEUR AUTOMATIQUE D'AMITEL (lot 31 du plan-9ec7f16d, 25/12/2026) : l'aller, dont <see cref="DematControlePieces"/> integre la reponse.
/// RIG v2 le fait a chaque formalite recue de l'INPI et a chaque regularisation (LiasseCfeEdiV2._ControlerPieces, DematCrefoPJ.controle.cs) : pour chaque statuts ou piece d'identite
/// de la formalite, une ligne DEMAT_PJ_CONTROLE « en cours », puis dans le dossier d'envoi la piece et un fichier JSON qui dit quoi y chercher et ce que la formalite declare (denomination,
/// forme, siege, capital... ou nom, prenoms, sexe et naissance de chaque personne). Une piece deja en cours de controle n'est pas redemandee.
/// Ici un passage du planificateur le fait pour les formalites recues depuis <see cref="CleDepuis"/>. ETEINT tant que <see cref="CleGreffes"/> est vide ; rien ne quitte le poste : les deux
/// fichiers sont deposes dans <see cref="CleDossierEnvoi"/>, que le lecteur d'Amitel vient lire.
/// </summary>
public sealed class DemandesControlePieces(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:DemandesControle:Greffes", NomTraitement = "echanges-demandes-controle", Charge = "demander";

    /// <summary>Le premier jour dont la V3 demande le controle (« 2027-01-04 ») : avant, RIG v2 l'a fait. Obligatoire.</summary>
    public const string CleDepuis = "Echanges:DemandesControle:Depuis";

    /// <summary>Le dossier « SEND » du partage du lecteur (\\GED2\Echange_Conformité_Dépôts$). Obligatoire.</summary>
    public const string CleDossierEnvoi = "Echanges:DemandesControle:DossierEnvoi";

    /// <summary>Les greffes qui ne controlent pas les pieces d'identite (RIG_PARAMETRE GREFFE_DEMAT_PJ_CONTROLE, version 1).</summary>
    public const string CleSansIdentite = "Echanges:DemandesControle:SansPiecesIdentite";

    // eEtatDematPjControle.EnCours ; eTypeDemat.DematLiasseCfe.
    private const string EnCours = "1", TypeLiasse = "1";

    /// <summary>eTypeDataToControl (DematPjControle.cs:29-47) : le type de la piece, et son nom dans le JSON.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    {
        ["ACTST-S1"] = "StatutsConstitutifs", ["ACS-STAJ"] = "StatutsConstitutifsMisAJourSTAJ", ["ACTST-S11"] = "StatutsConstitutifsMisAJourS11", ["ACTST-S20"] = "StatutsConstitutifsMisAJourS20",
        ["ACTST-S38"] = "StatutsConstitutifsMisAJourS38", [PieceIdentite] = "CarteIdentite"
    };

    private const string PieceIdentite = "PJ_11";

    private readonly ConcurrentDictionary<(string Greffe, int Piece, DateTime Recue), bool> refusees = new();

    public override string Nom => NomTraitement;

    private DateTime Depuis => DateTime.TryParseExact(Configuration[CleDepuis]?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
        : throw new InvalidOperationException($"{CleDepuis} doit dire à partir de quel jour (« aaaa-mm-jj ») la V3 demande le contrôle des pièces.");

    private bool SansIdentite(string greffe) => (Configuration[CleSansIdentite] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is var g && (g.Contains("*") || g.Contains(greffe));

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
        return (await ADemanderAsync(baseGreffe, Depuis, SansIdentite(greffe.Code), ct)).Exists(p => !refusees.ContainsKey((greffe.Code, p.Id, p.Recue))) ? [Charge] : [];
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != Charge) throw ChargeInconnue(charge);
        var (envoi, pieces) = (Dossier(CleDossierEnvoi)!, Dossier(DematReception.CleDossierPieces)!);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        var erreurs = new List<string>();
        foreach (var p in await ADemanderAsync(baseGreffe, Depuis, SansIdentite(greffe), ct))
        {
            ct.ThrowIfCancellationRequested();
            if (refusees.ContainsKey((greffe, p.Id, p.Recue))) continue;
            if (await DemanderAsync(baseGreffe, greffe, p, Path.Combine(pieces, greffe, InpiFormalites.Code, p.Liasse.ToString("D10", CultureInfo.InvariantCulture)), envoi, Maintenant(), ct) is not { } erreur) continue;
            refusees[(greffe, p.Id, p.Recue)] = true;   // dite une fois : elle ne changera qu'avec une regularisation
            erreurs.Add($"Pièce {p.Id} de la formalité {p.Liasse} : {erreur}");
        }
        return erreurs;
    }

    // ------------------------------------------------------------------------------------------------ CHOISIR

    internal sealed record PieceAControler(int Id, int Liasse, string Type, string Nom, DateTime Recue);

    /// <summary>
    /// Les pieces a controler des formalites recues, ou regularisees, depuis ce jour. Une piece l'a deja ete si son controle suit la derniere reception, ou s'il etait en cours a ce moment-la
    /// (DematPjControle.IsInProgress : RIG v2 passe alors son tour).
    /// </summary>
    internal static async Task<List<PieceAControler>> ADemanderAsync(SqlConnection greffe, DateTime depuis, bool sansIdentite, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT p.DMCOPJ_ID_DMCOPJ, l.DMTLCF_ID_DMTLCF, RTRIM(p.DMCOPJ_TYPE_PJ_CREFO), p.DMCOPJ_NOM_FICHIER, u.Recue
            FROM (SELECT DMTLCF_ID_DMTLCF AS Id FROM v2.DEMAT_LIASSE_CFE WHERE DMTLCF_ORIGINE = '{InpiFormalites.Code}' AND DMTLCF_DATE_CREATION >= @depuis
                  UNION SELECT MAJFO_ID_DMTLCF FROM v2.DEMAT_MAJFO WHERE MAJFO_SENS = 'E' AND MAJFO_DATE_CREATION >= @depuis AND MAJFO_ID_DMTLCF IS NOT NULL) d
            JOIN v2.DEMAT_LIASSE_CFE l ON l.DMTLCF_ID_DMTLCF = d.Id AND l.DMTLCF_ORIGINE = '{InpiFormalites.Code}' JOIN v2.DEMAT_CREFO_PJ p ON p.DMCOPJ_ID_DMTLCF = l.DMTLCF_ID_DMTLCF
            CROSS APPLY (SELECT ISNULL(MAX(m.MAJFO_DATE_CREATION), l.DMTLCF_DATE_CREATION) AS Recue FROM v2.DEMAT_MAJFO m WHERE m.MAJFO_ID_DMTLCF = l.DMTLCF_ID_DMTLCF AND m.MAJFO_SENS = 'E') u
            WHERE RTRIM(p.DMCOPJ_TYPE_PJ_CREFO) IN ({string.Join(", ", Types.Keys.Where(t => !sansIdentite || t != PieceIdentite).Select(t => $"'{t}'"))})
              AND NOT EXISTS (SELECT 1 FROM v2.DEMAT_PJ_CONTROLE c WHERE c.DMCTLPJ_ID_DMCOPJ = p.DMCOPJ_ID_DMCOPJ AND (c.DMCTLPJ_ETAT_TRAITEMENT = '{EnCours}' OR c.DMCTLPJ_DATE_CREATION >= u.Recue OR c.DMCTLPJ_DATE_TRAITEMENT >= u.Recue))
            ORDER BY l.DMTLCF_ID_DMTLCF, p.DMCOPJ_ID_DMCOPJ;
            """, greffe) { CommandTimeout = 300 };
        cmd.Parameters.Add(new SqlParameter("@depuis", SqlDbType.DateTime) { Value = depuis });
        var pieces = new List<PieceAControler>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) pieces.Add(new(r.GetInt32(0), r.GetInt32(1), r.GetString(2), r.IsDBNull(3) ? "" : r.GetString(3), r.GetDateTime(4)));
        return pieces;
    }

    // ------------------------------------------------------------------------------------------------ DEMANDER

    /// <summary>DematCrefoPJ.ControlerPiece : la ligne « en cours », la piece et son JSON. Rend le motif d'un refus, rien d'ecrit alors.</summary>
    internal static async Task<string?> DemanderAsync(SqlConnection greffe, string codeGreffe, PieceAControler piece, string dossierPieces, string envoi, DateTime le, CancellationToken ct)
    {
        var deposes = new List<string>();
        await using var tx = (SqlTransaction)await greffe.BeginTransactionAsync(ct);
        try
        {
            var g = Geste(greffe, tx, le);
            string xml, demande;
            // La formalite telle que recue en dernier : celle de la regularisation, sinon la premiere.
            await using (var r = await g.LireAsync("""
                SELECT ISNULL((SELECT TOP (1) m.MAJFO_XML_FONCTIONNEL FROM v2.DEMAT_MAJFO m WHERE m.MAJFO_ID_DMTLCF = l.DMTLCF_ID_DMTLCF AND m.MAJFO_SENS = 'E' ORDER BY m.MAJFO_DATE_CREATION DESC, m.MAJFO_ID_MAJFO DESC), l.DMTLCF_XML),
                    ISNULL(RTRIM(d.DMND_NUM_DEMANDE), '') FROM v2.DEMAT_LIASSE_CFE l LEFT JOIN v2.DEMANDE d ON d.DMND_ID_DMND = l.DMTLCF_ID_DMND WHERE l.DMTLCF_ID_DMTLCF = @l
                """, ct, new SqlParameter("@l", piece.Liasse)))
            {
                if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return "la formalité n'a pas de contenu.";
                (xml, demande) = (r.GetString(0), r.GetString(1));
            }
            var donnees = await DonneesAsync(g, xml, piece.Type, ct);
            if (donnees.Count == 0) return "aucune personne dans la formalité pour contrôler cette pièce d'identité.";
            var source = Path.Combine(dossierPieces, piece.Nom);
            if (piece.Nom.Length == 0 || !File.Exists(source)) return $"le fichier « {piece.Nom} » n'est pas dans le dossier des pièces.";

            int? agent = null;
            await using (var r = await g.LireAsync("SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @a ORDER BY Id", ct, new SqlParameter("@a", DematComptesAnnuels.AgentEdi)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) agent = r.GetInt32(0);
            var id = await g.InsererAsync("v2.DEMAT_PJ_CONTROLE", "DMCTLPJ_ID_DMCTLPJ", new Dictionary<string, object?>
            {
                ["DMCTLPJ_ID_DEMAT"] = piece.Liasse, ["DMCTLPJ_TYPE_DEMAT"] = TypeLiasse, ["DMCTLPJ_ID_DMCOPJ"] = piece.Id, ["DMCTLPJ_DATE_CREATION"] = le, ["DMCTLPJ_ETAT_TRAITEMENT"] = EnCours,
                ["DMCTLPJ_DATE_TRAITEMENT"] = le, ["DMCTLPJ_ID_UTLST"] = agent
            }, ct);
            Directory.CreateDirectory(envoi);
            var cible = Path.Combine(envoi, $"{codeGreffe}_{id}{(demande.Length == 0 ? "" : "_" + demande)}_{piece.Nom}");
            deposes.Add(cible);
            File.Copy(source, cible, overwrite: true);
            // Le JSON en dernier, et d'un coup : c'est lui que le lecteur guette, sa piece doit deja etre la.
            var json = Path.ChangeExtension(cible, ".json");
            deposes.Add(json);
            await File.WriteAllTextAsync(json + ".tmp", Demande(codeGreffe, id.ToString(CultureInfo.InvariantCulture), cible, Types[piece.Type], donnees), new UTF8Encoding(false), ct);
            File.Move(json + ".tmp", json, overwrite: true);
            await tx.CommitAsync(ct);
            return null;
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or SqlException or IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            foreach (var f in deposes) { File.Delete(f); File.Delete(f + ".tmp"); }
            return e is SqlException sql ? $"SQL {sql.Number}" : e.Message;
        }
    }

    internal static GesteEnCours Geste(SqlConnection greffe, SqlTransaction tx, DateTime le)
        => new(greffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), le, null!);

    // ------------------------------------------------------------------------------------------------ LE JSON

    // DematPjControle.SendControle (DematPjControle.json.cs:59-83) : l'ordre des champs est celui du contrat.
    [DataContract]
    internal sealed class Donnee
    {
        [DataMember(Order = 1)] public string donneeAExtraire { get; set; } = "";
        [DataMember(Order = 2)] public object? valeurAttendue { get; set; }
        [DataMember(Order = 3)] public int similitudeAttendue { get; set; }
    }

    [DataContract]
    internal sealed class DemandeControle
    {
        [DataMember(Order = 1)] public string greffe { get; set; } = "";
        [DataMember(Order = 2)] public string id { get; set; } = "";
        [DataMember(Order = 3)] public string fichier { get; set; } = "";
        [DataMember(Order = 4)] public string typePiece { get; set; } = "";
        [DataMember(Order = 5)] public List<List<Donnee>> donneesAExtraire { get; set; } = [];
    }

    internal static string Demande(string greffe, string id, string fichier, string typePiece, List<List<Donnee>> donnees)
        => DematControlePieces.FormatJson(InpiReponses.Json(new DemandeControle { greffe = greffe, id = id, fichier = fichier, typePiece = typePiece, donneesAExtraire = donnees }));

    // ------------------------------------------------------------------------------------------------ CE QUE LA FORMALITE DECLARE

    /// <summary>LiasseCfe2016.GetDataToControl puis DematPjControle.GetDataToExtract : une liste par societe (statuts) ou par personne (piece d'identite).</summary>
    internal static async Task<List<List<Donnee>>> DonneesAsync(GesteEnCours g, string xml, string typePiece, CancellationToken ct)
    {
        var liasse = XDocument.Parse(xml.TrimStart('\uFEFF')).Root?.Element("ServiceApplicatif")?.Element("Liasse") ?? throw new InvalidDataException("la formalité ne porte pas de liasse.");
        return typePiece == PieceIdentite ? Personnes(liasse) : [await StatutsAsync(g, liasse, ct)];
    }

    private static Donnee A(string nom, string? attendue) => new() { donneeAExtraire = nom, valeurAttendue = attendue, similitudeAttendue = 1 };

    private static async Task<List<Donnee>> StatutsAsync(GesteEnCours g, XElement liasse, CancellationToken ct)
    {
        var (morale, physique) = (liasse.Element("PersonneMorale"), liasse.Element("PersonnePhysique"));
        var (csm, siege) = (morale?.Element("CSM"), liasse.Element("Entreprise")?.Element("SIU")?.Element("U11"));
        var personne = physique?.Element("ICP")?.Element("P01");
        var denomination = morale is not null ? (morale.Element("ICM")?.Element("M01") ?? throw new InvalidDataException("la formalité n'a pas de dénomination.")).Element("M01.1")?.Value
            : personne is null ? "" : $"{personne.Element("P01.3")?.Value} {personne.Element("P01.2")?.Value}";
        var capital = csm?.Element("M24") is { } m24 ? (decimal.TryParse(m24.Element("M24.2")?.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var c) ? c / 100 : 0m).ToString(CultureInfo.GetCultureInfo("fr-FR")) : null;
        // ClotureStatutaire : « --12-31 » ou « 1231 » devient « 3112 ».
        var cloture = csm?.Element("M26")?.Value switch { { Length: 4 } m => m[2..4] + m[..2], { Length: 7 } m => m[5..7] + m[2..4], _ => "" };
        return
        [
            A("FormeJuridique", await FormeAsync(g, morale, ct)),
            A("Duree", csm?.Element("M25")?.Value.ToUpper(CultureInfo.GetCultureInfo("fr-FR")).Replace("ANS", "").Replace("AN", "").Trim()),
            A("Denomination", denomination), A("AdresseSiegeSocial", siege is null ? "" : await AdresseAsync(g, siege, ct)), A("MontantCapital", capital), A("DateClotureExercice", cloture)
        ];
    }

    private static List<List<Donnee>> Personnes(XElement liasse)
    {
        var personnes = new List<List<Donnee>>();
        void Ajouter(XElement? groupe, string nom, string naissance, bool titre)
        {
            if (groupe?.Element(nom) is not { } n) return;
            var prenoms = n.Elements(nom + ".3").Select(p => p.Value).ToList();
            if (prenoms.Count == 0) throw new InvalidDataException("une personne de la formalité n'a pas de prénom.");
            // AmiString.ToDateTime : une date que .NET ne lit pas vaut le 01/01/1800.
            var ne = groupe.Element(naissance)?.Element(naissance + ".1")?.Value is { } d ? (DateTime.TryParse(d, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var jour) ? jour : new DateTime(1800, 1, 1)).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : null;
            personnes.Add(
            [
                A("Nom", n.Element(nom + ".2")?.Value), A("Prenoms", string.Join("; ", prenoms)),
                A("Sexe", titre ? n.Element(nom + ".1")?.Value.Trim() switch { "1" => "M", "2" => "F", _ => "" } : ""), A("DateNaissance", ne),
                new() { donneeAExtraire = "Numero", valeurAttendue = "" }, new() { donneeAExtraire = "DateDelivrance" }
            ]);
        }
        Ajouter(liasse.Element("PersonnePhysique")?.Element("ICP"), "P01", "P03", true);        // la personne physique,
        Ajouter(liasse.Element("PersonnePhysique")?.Element("SMP"), "P25", "P41", false);       // son conjoint,
        foreach (var d in liasse.Element("Entreprise")?.Elements("PersonnePhysiqueDirigeante") ?? [])
        {
            Ajouter(d.Element("IPD"), "D01", "D03", true);                                      // chaque dirigeant,
            Ajouter(d.Element("ICD"), "D42", "D43", false);                                     // le conjoint collaborateur d'un dirigeant,
        }
        foreach (var d in liasse.Element("Entreprise")?.Elements("PersonneMoraleDirigeante") ?? [])
        {
            if (d.Element("ICR")?.Element("R04") is not null) Ajouter(d.Element("ICR"), "R04", "R06", false);   // le representant d'une societe dirigeante.
        }
        return personnes;
    }

    /// <summary>LiasseCfe2016.FormeJuridique : la forme du greffe qui porte ce code INSEE ; de deux, celle dont le capital, fixe ou variable, est celui de la liasse. Son libelle au Kbis.</summary>
    private static async Task<string> FormeAsync(GesteEnCours g, XElement? morale, CancellationToken ct)
    {
        if (morale?.Element("FJM")?.Element("M21")?.Element("M21.1")?.Value is not { Length: > 0 } code || code == ".") return "";
        var formes = new List<(string Libelle, bool Variable)>();
        await using (var r = await g.LireAsync("""
            SELECT ISNULL(LibelleDeveloppe, ''), ISNULL(EstCapitalVariable, 0) FROM ref.FormeJuridique WHERE CHARINDEX(@s + @code + @s, @s + CodeNfeaiReception + @s) > 0 ORDER BY Code
            """, ct, new SqlParameter("@s", ";"), new SqlParameter("@code", code)))
            while (await r.ReadAsync(ct)) formes.Add((r.GetString(0), r.GetBoolean(1)));
        if (formes.Count == 2 && formes[0].Variable != formes[1].Variable)
            formes.RemoveAll(f => f.Variable != (morale.Element("CSM")?.Element("M24")?.Element("M24.1")?.Value.Trim() == "2"));
        return formes.Count > 0 ? formes[0].Libelle : "";
    }

    /// <summary>
    /// LiasseCfe2016._CreateAdresse, AdresseBase.CreateAdresseBase (« Forcer ») et AdresseBase.GetAdresseComplete : l'adresse du siege sur une ligne, la ville et la voie a l'orthographe du
    /// fichier postal quand il les connait. Une adresse a l'etranger garde son texte.
    /// </summary>
    private static async Task<string> AdresseAsync(GesteEnCours g, XElement u11, CancellationToken ct)
    {
        string E(int n) => u11.Element("U11." + n.ToString(CultureInfo.InvariantCulture))?.Value ?? "";
        var (numero, boite, suite, voie, ville, cedex) = (E(5), E(7), E(10), E(12), E(13), E(9).Trim());
        if (int.TryParse(numero, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) numero = n.ToString(CultureInfo.InvariantCulture);
        if (boite.StartsWith("CS ", StringComparison.OrdinalIgnoreCase)) boite = "";
        boite = boite.ToUpperInvariant().Replace("BP", "").Trim();
        if (boite.Length > 7) boite = boite[..7];
        if (cedex.Length > 0)
        {
            if (cedex.IndexOf("CEDEX", StringComparison.OrdinalIgnoreCase) is >= 0 and var i)
                cedex = new string([.. cedex[(i + 5)..].SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit)]) is { Length: > 0 } chiffres ? chiffres : ".";
            else
            {
                static string Nu(string c) => c.ToUpperInvariant().Replace("-", " ").Replace("'", " ").Replace("ST ", "SAINT ").Replace("STE ", "SAINTE").Replace(" ", "");
                if (Nu(cedex) != Nu(ville)) suite = (suite + " " + cedex).Trim();
                cedex = "";
            }
            if (cedex.Length > 4) cedex = cedex[..4];
        }
        var (type, libelles) = ("", await AdresseCommandeInfogreffe.TypesDeVoie.LireAsync(g, ct));
        if (E(11) is { Length: > 0 } recu)
        {
            var repris = false;
            await using (var r = await g.LireAsync("SELECT Code, CodeNfeaiReception FROM ref.TypeVoie WHERE CodeNfeaiReception IS NOT NULL ORDER BY Code", ct))
                while (await r.ReadAsync(ct))
                {
                    repris = true;
                    if (type.Length == 0 && r.GetString(1).Split(';').Contains(recu, StringComparer.OrdinalIgnoreCase)) type = r.GetString(0).Trim();
                }
            if (!repris) throw new InvalidOperationException("les types de voie des liasses ne sont pas repris : relancer RigV3.Import --domaines ref.");
            if (type.Length == 0) voie = recu + " " + voie;
        }
        if (ville.Contains("ARRONDISSEMENT", StringComparison.Ordinal)) ville = ville.Split(' ')[0];
        foreach (var grande in new[] { "PARIS", "MARSEILLE", "LYON" })
            if (ville.StartsWith(grande + " ", StringComparison.Ordinal) && int.TryParse(ville[(grande.Length + 1)..], out var arrondissement) && arrondissement is >= 1 and <= 20) ville = grande;
        var codePostal = E(8);
        var france = !E(3).StartsWith("99", StringComparison.Ordinal) && E(14).Trim().ToUpperInvariant() is "" or "FRANCE" or "FR" or "FRA";
        if (france)
        {
            (ville, cedex, codePostal) = Ville(ville, cedex, codePostal);
            codePostal = new string([.. codePostal.TakeWhile(char.IsAsciiDigit)]);
        }
        // AdresseBase.DecoupageLigneAdresse : ni numero ni type, on les cherche dans la ligne.
        var complement = E(6);
        if (type.Length == 0 && numero.Length == 0) (numero, complement, type, voie) = Decouper(voie, libelles);
        if (france && (type.Length > 0 || voie.Length > 0))
        {
            var postal = await AdresseCommandeInfogreffe.FichierPostalAsync(g, codePostal, ville, false, type, voie, ct);
            if (postal.Ville is { } connue) (ville, voie) = (connue, postal.Voie);
        }
        if (voie.Length == 0 && type.Length > 0) (voie, type) = (libelles.Libelle(type) ?? "", "");
        // GetAdresseComplete, d'un seul tenant : la voie, la boite postale et la suite, la ville. Le pays n'y est jamais ecrit (la ligne 5 de RIG v2 est composee puis oubliee).
        static string Ligne(params string[] morceaux) => string.Join(" ", morceaux.Select(m => m.Trim()).Where(m => m.Length > 0));
        return Ligne(Ligne(numero, complement, type.Length > 0 ? libelles.Libelle(type) ?? "" : "", voie), Ligne(boite.Length > 0 ? "BP " + boite : "", suite),
            Ligne(codePostal, ville, cedex.Length > 0 ? "CEDEX" : "", cedex == "." ? "" : cedex));
    }

    /// <summary>AdresseBase.TraiterVille : « ST » en « SAINT », un CEDEX et un numero ecrits dans la ville.</summary>
    private static (string Ville, string Cedex, string CodePostal) Ville(string ville, string cedex, string codePostal)
    {
        foreach (var (court, plein) in new[] { ("ST ", "SAINT "), ("STE ", "SAINTE "), ("ST-", "SAINT-"), ("STE-", "SAINTE-") })
            if (ville.StartsWith(court, StringComparison.Ordinal)) ville = plein + ville[court.Length..];
        var (gardes, detecte, dernier) = (new List<string>(), false, 0);
        foreach (var mot in ville.Split(' '))
        {
            if (mot.ToUpperInvariant() is "CEDEX" or "CDX" or "CX") { detecte = true; dernier = 0; continue; }
            if (int.TryParse(mot, out dernier)) { if (gardes.Count > 0) cedex = mot; continue; }
            if (mot.Length is > 2 and <= 5 && mot.Contains("EME", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(mot[0])) continue;
            gardes.Add(mot);
        }
        if (detecte && dernier == 0) cedex = ".";
        ville = string.Join(" ", gardes).Trim();
        // « Paris 12 » : l'arrondissement donne le code postal.
        var (debut, dernierArrondissement) = ville.ToUpperInvariant() switch { "LYON" => ("69", 9), "PARIS" => ("75", 20), "MARSEILLE" => ("13", 16), _ => ("", 0) };
        if (!detecte && dernier > 0 && dernier <= dernierArrondissement) (codePostal, cedex) = ($"{debut}{dernier:D3}", "");
        return (ville, cedex, codePostal);
    }

    private static (string Numero, string Complement, string Type, string Voie) Decouper(string ligne, AdresseCommandeInfogreffe.TypesDeVoie types)
    {
        var mots = new Queue<string>(ligne.Split(' '));
        var (numero, complement, type) = ("", "", "");
        if (int.TryParse(mots.Peek(), out var n) && n > 0)
        {
            numero = n.ToString(CultureInfo.InvariantCulture);
            mots.Dequeue();
            if (mots.Count > 0) complement = mots.Peek().ToUpperInvariant() switch { "BIS" or "B" => "B", "TER" or "T" => "T", "QUATER" or "Q" => "Q", _ => "" };
            if (complement.Length > 0) mots.Dequeue();
        }
        // AdresseBase.VerifTypeVoie : les signes otes, « rue » vaut « R ».
        if (mots.Count > 0 && new string([.. mots.Peek().Where(c => !".-',;:_&".Contains(c))]) is { Length: > 0 } mot && types.Code(mot.Equals("RUE", StringComparison.OrdinalIgnoreCase) ? "R" : mot) is { } trouve)
        {
            type = trouve;
            mots.Dequeue();
        }
        return (numero, complement, type, string.Join(" ", mots));
    }
}
