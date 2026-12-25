using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
using static RigV3.Serveur.Socle.Echanges.NormeRegent;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Une liasse rédigée : son XML, son numéro de liaison, ses évènements et les organismes qui la reçoivent.</summary>
internal sealed record LiasseRegent(string Xml, string Numero, string NumeroGestion, IReadOnlyList<string> Evenements, IReadOnlyList<string> Destinataires);

/// <summary>
/// LA LIASSE DU CENTRE DE FORMALITÉS QUE LE GREFFE ÉMET (lot 15 du plan-9ec7f16d, 24/12/2026) : l'INSEE, l'URSSAF et le RSI apprennent par elle une mention, une radiation
/// d'office, une cessation ou une modification. RIG v2 : LiasseCfe.cs, Service.cs, PersonneMorale.cs, PersonnePhysique.cs, Entreprise.cs, Etablissement.cs et Modules.cs de
/// EdiCfe\NormesCfe\NormeCfeV2016-02, et les fonctions SQL CFE_*. La liasse part des DONNÉES du dossier (jamais d'un XML déjà rédigé).
///
/// REFUSÉ, et dit : un évènement hors de NormeRegent (création, transfert de siège, changement de dirigeants : 26 liasses sur 4 244 depuis le 01/07/2025), et trois modules
/// presque jamais remplis : le nom de domaine (NDE), la location-gérance (LGE, REE) et les personnes qui engagent l'établissement (IDE).
/// </summary>
internal static class LiassesRegent
{
    // ACTIVITE_ORIGINE_CFE.R_ACTIVITEOR_VALEUR_NFEAI_EMIS : ce que la formalité change à l'activité, liste fermée du modèle neuf (rcs.Activite.Modification). « X » n'a pas de code (« IMPO »).
    private static readonly Dictionary<string, string> Modifications = new()
        { ["A"] = "A", ["AD"] = "E", ["AR"] = "T", ["AU"] = "X", ["AV"] = "W", ["C"] = "C", ["D"] = "D", ["L"] = "L", ["M"] = "M", ["R"] = "R", ["U"] = "U", ["V"] = "V" };
    private static readonly string[] Sieges = ["SPM", "ASM"], Offices = ["MOF", "ROF", "EDI_MOF", "EDI_ROF"], ModificationsRue = ["RUE", "RUEN", "RUEPA", "RUETP", "RUETS"];

    private sealed class Ligne(Dictionary<string, object?> v)
    {
        public string? S(string c) => v[c] is null ? null : Convert.ToString(v[c], CultureInfo.InvariantCulture) is { } s && s.TrimEnd() is { Length: > 0 } t ? t : null;
        public int? N(string c) => v[c] is null ? null : Convert.ToInt32(v[c], CultureInfo.InvariantCulture);
        public bool? B(string c) => v[c] is null ? null : Convert.ToBoolean(v[c], CultureInfo.InvariantCulture);
        public DateTime? D(string c) => v[c] as DateTime?;
    }

    private static async Task<List<Ligne>> LireAsync(GesteEnCours g, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var lignes = new List<Ligne>();
        await using var r = await g.LireAsync(sql, ct, p);
        while (await r.ReadAsync(ct))
            lignes.Add(new(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i), StringComparer.OrdinalIgnoreCase)));
        return lignes;
    }

    /// <summary>La liasse initiale d'un passage au registre ; null si aucun de ses évènements ne se transmet. <see cref="InvalidDataException"/> : la V3 ne sait pas la rédiger, et dit pourquoi.</summary>
    public static async Task<LiasseRegent?> RedigerAsync(GesteEnCours g, string codeGreffe, int action, DateTime emission, CancellationToken ct)
        => await new Redaction(g, codeGreffe, action, emission, ct).FaireAsync();

    // ------------------------------------------------------------------------------------------------ L'ENVELOPPE

    public const string ToutDestinataire = "GXXXX";

    /// <summary>L'enveloppe de RIG v2 (Message_Regent_V2016_02_Xml), attributs dans son ordre.</summary>
    public static string Enveloppe(string emetteur, string destinataire, DateTime emission, IEnumerable<XElement> liasses)
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?><REGENT-XML xsi:noNamespaceSchemaLocation=\"http://www.infogreffe.fr/immat/Message_Regent.xsd\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">");
        void Ajouter(XElement e) => sb.Append(e.ToString(SaveOptions.DisableFormatting));
        Ajouter(new("Emetteur", emetteur));
        Ajouter(new("Destinataire", destinataire));
        Ajouter(new("DateHeureEmission", emission.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)));
        Ajouter(new("VersionMessage", "V2016.02"));
        Ajouter(new("VersionNorme", "V2016.02"));
        Ajouter(new("ServiceApplicatif", new XElement("Specification", new XElement("NomService", "ReceptionLiasseCFE"), new XElement("VersionService", "V2016.02")), liasses));
        return sb.Append("</REGENT-XML>").ToString();
    }

    /// <summary>
    /// Les liasses d'un seul organisme, réunies (LiasseCfeEdiSortant.ConstruireFichier). NormeCfeV2016_02.CleanRegentXml retire ce que l'organisme ne reçoit pas : parmi ce que la
    /// V3 rédige, le seul rappel de la liasse antérieure (C11), réservé aux évènements 91, 92, 95 et 99.
    /// </summary>
    public static string Pour(string destinataire, DateTime emission, IReadOnlyList<string> xml)
    {
        var racines = xml.Select(x => XDocument.Parse(x).Root!).ToList();
        var liasses = racines.SelectMany(r => r.Element("ServiceApplicatif")!.Elements("Liasse")).ToList();
        foreach (var l in liasses) l.Element("Service")?.Element("EDF")?.Element("C11")?.Remove();
        return Enveloppe(racines[0].Element("Emetteur")!.Value, destinataire, emission, liasses);
    }

    // ------------------------------------------------------------------------------------------------ LA RÉDACTION

    private sealed class Redaction(GesteEnCours g, string codeGreffe, int action, DateTime emission, CancellationToken ct)
    {
        private Ligne f = null!;                  // le passage, sa formalité, son dossier et sa personne
        private List<Ligne> lieux = [];           // les établissements du dossier
        private string c05 = "", processus = "", type = "", codeAdresse = "";
        private bool physique;
        private List<string> evenements = [];
        private HashSet<string> modules = [], obligatoires = [];

        private bool A(string module) => modules.Contains(module);
        private bool Doit(string module) => obligatoires.Contains(module);
        private bool Un(params string[] codes) => evenements.Any(codes.Contains);
        private static InvalidDataException Refus(string message) => new(message);

        public async Task<LiasseRegent?> FaireAsync()
        {
            await OuvrirAsync();
            var numero = f.S("liaison") ?? "";
            if (!numero.StartsWith('G')) throw Refus("la liasse à transmettre doit avoir un numéro de liaison commençant par « G ».");
            var rubriques = await EvenementsAsync();
            if (evenements.Count == 0) return null;
            if (evenements.Where(e => !Connait(e)).ToList() is { Count: > 0 } inconnus)
                throw Refus($"évènement {string.Join(", ", inconnus)} : la V3 ne rédige pas encore cette liasse.");
            c05 = TypeLiasse();
            var destinataires = await DestinatairesAsync();
            (modules, obligatoires) = Modules(evenements, await EcartesAsync());

            var forme = Texte(f.S("forme"), 4) is { } code && code.Length == 4 && code.All(char.IsAsciiDigit) ? code : ".";
            var service = new XElement("Service",
                new XElement("IDF", E("C01", DateObligatoire(f.D("dateCfe"))), E("C02", Liasse(numero.Length > 12 ? numero[..12] : numero) ?? "Z00000000000"),
                    E("C03", f.B("incomplet") == true ? "1" : "0"), E("C04", Date(emission)), E("C05", c05), E("C07", f.N("demat") > 0 ? "O" : null)),
                new XElement("EDF", rubriques, E("C11", f.S("ancienneLiaison") is { } ancienne ? Liasse(ancienne) : null)),
                Bloc("DMF", true, destinataires.Select(d => new XElement("C20", d))),
                await CorrespondanceAsync(), await SignatureAsync(forme));
            var liasse = new XElement("Liasse", service, physique ? await PhysiqueAsync() : Morale(forme), await EntrepriseAsync(forme));
            var emetteur = f.S("emetteur") ?? throw Refus("le code d'émission du greffe est vide (edi.EquivalenceCode) : relancer l'import des référentiels.");
            return new(Enveloppe(emetteur, ToutDestinataire, emission, [liasse]), numero, f.S("gestion") ?? "", evenements, destinataires);
        }

        private async Task OuvrirAsync()
        {
            f = (await LireAsync(g, """
                SELECT a.IdDossier dossier, a.CodeProcessus processus, d.TypeRcs typeRcs, d.Siren siren, d.NumeroGestion gestion, d.EstAutoEntrepreneur micro,
                    p.NumeroLiaison liaison, p.AncienNumeroLiaison ancienneLiaison, p.DateCfe dateCfe, p.TypeLiasse typeLiasse, p.SirenDeclare identifiant, p.EstChambreMetiers metiers, p.EstChambreAgriculture agriculture,
                    CASE WHEN COALESCE(p.Signataire, p.Correspondant) IS NOT NULL THEN p.Id END info, p.EstIncomplet incomplet, p.Correspondant correspondance, p.IdAdresseCorrespondance adresseCorrespondance,
                    p.Telephone tel1, p.SecondTelephone tel2, p.Telecopie fax, p.Courriel courriel,
                    p.LieuSignature lieu, p.DateSignature dateSignature, p.Observations observation, p.EstNonDiffusable nonDiffusion, p.Signataire signataire,
                    p.QualiteSignataire qualite, p.EstSignataireTiers tiers, p.IdAdresseSignataire adresseSignataire,
                    m.IdDossier moral, m.Denomination denomination, m.StatutLegal statutLegal, m.EstEconomieSociale economieSociale, m.EstMission mission, m.FormeJuridique formeRig, m.EstRadieeAvecSalarie avecSalarie, m.EstRadieeSansSalarie sansSalarie,
                    fj.CodePartenaire forme, h.IdDossier physique, h.Patronyme patronyme, h.Prenoms prenoms, h.NomUsage nomUsage, h.Pseudonyme pseudonyme, h.PrenomPseudonyme prenomPseudonyme,
                    h.DateNaissance naissance, h.NaissanceNonControlee naissanceNc, h.LieuNaissance lieuNaissance, h.DepartementNaissance departementNaissance, h.ArrondissementNaissance arrondissementNaissance, h.PaysNaissance paysNaissance,
                    h.EstForain forain, h.EstCessationDeces deces, h.DateFinEmploi finEmploi, h.IdAdresseDomicile domicile, cv.CodePartenaire civilite, pn.CodeNfeaiEmission nomPays,
                    ISNULL((SELECT TOP (1) x.CodeGreffePourAdresse FROM ref.InformationGreffe x ORDER BY x.Id), @g) greffeAdresse,
                    (SELECT x.CodePartenaire FROM edi.EquivalenceCode x WHERE x.Partenaire = 'NfeaiEmission' AND x.Liste = 'ref.Greffe' AND x.CodeGreffe = @g) emetteur,
                    (SELECT COUNT(*) FROM v2.DEMANDE q JOIN v2.DEMAT_LIASSE_CFE l ON l.DMTLCF_ID_DMND = q.DMND_ID_DMND WHERE q.DMND_ID_ACTRC = a.Id AND q.DMND_CODE_PROSS = a.CodeProcessus) demat,
                    (SELECT TOP (1) t.ActiviteDeclaree FROM rcs.Activite t WHERE t.IdDossier = d.Id AND t.Niveau = 'Inscrit' ORDER BY t.Id) activite
                FROM rcs.Action a JOIN rcs.Dossier d ON d.Id = a.IdDossier JOIN rcs.PassageCfe p ON p.Id = a.IdPassageCfe
                LEFT JOIN rcs.InscritMoral m ON m.IdDossier = d.Id LEFT JOIN edi.EquivalenceCode fj ON fj.Partenaire = 'NfeaiEmission' AND fj.Liste = 'ref.FormeJuridique' AND fj.CodeGreffe = m.FormeJuridique
                LEFT JOIN rcs.InscritPhysique h ON h.IdDossier = d.Id LEFT JOIN edi.EquivalenceCode cv ON cv.Partenaire = 'NfeaiEmission' AND cv.Liste = 'ref.Civilite' AND cv.CodeGreffe = h.Civilite LEFT JOIN ref.Pays pn ON pn.Code = h.PaysNaissance
                WHERE a.Id = @a
                """, ct, new SqlParameter("@a", action), new SqlParameter("@g", codeGreffe))).FirstOrDefault() ?? throw Refus("la formalité n'a pas de passage au centre de formalités.");
            if (f.N("info") is null) throw Refus("le passage au centre de formalités n'a ni signataire ni correspondant.");
            physique = f.N("physique") is not null;
            if (!physique && f.N("moral") is null) throw Refus("le dossier n'a pas d'inscrit.");
            (processus, type, codeAdresse) = (f.S("processus") ?? "", f.S("typeRcs") ?? "", f.S("greffeAdresse")!);
            lieux = await LireAsync(g, """
                SELECT e.Id id, e.IdActionOuverture debut, e.IdActionFermeture fin, e.TypeAdresse genre, e.Etat etat, et.CodePartenaire etatNorme, e.EstSupprime supprime, e.Ordre ordre,
                    e.IdAdresse adresse, e.CodeGreffe greffe, e.Categorie categorieRig, e.EstCommercial commerciale, ca.CodePartenaire categorie, e.EstDejaConnu dejaConnu, e.Nic nic, e.Enseigne enseigne, e.NomCommercial commercial,
                    e.StatutLocal statutLocal, e.NumeroEtranger numeroEtranger, e.LieuEtranger lieuEtranger, e.OrigineFonds origineRig, og.CodePartenaire origine, o.LibelleDeveloppe origineLibelle,
                    de.CodePartenaire destination, e.AutreDestination destinationAutre, e.DateFinEmploi finEmploi, e.AvecSalarie salarieOui, e.SansSalarie salarieNon,
                    e.NombreSalaries salaries, e.NombreSalariesEntreprise salariesEntreprise, e.EstAmbulant ambulant,
                    (SELECT TOP (1) nd.Nom FROM rcs.NomDomaine nd WHERE nd.IdEtablissement = e.Id ORDER BY nd.Id) domaine, (SELECT TOP (1) nd.Etat FROM rcs.NomDomaine nd WHERE nd.IdEtablissement = e.Id ORDER BY nd.Id) etatDomaine,
                    j.R_JOURNALANN_DEVELOPPE_EDIT journal, mf.DateAnnonce dateJournal, a.Id activite, a.ActiviteDeclaree declaree, a.Resume resume, a.EstPermanente permanente, a.EstSaisonniere saisonniere,
                    a.EstAmbulante activiteAmbulante, na.CodePartenaire nature, a.AutreNature autreNature, a.Surface surface, a.Modification origineActivite, a.AutreModification origineActiviteAutre
                FROM rcs.Etablissement e LEFT JOIN rcs.Activite a ON a.IdEtablissement = e.Id AND a.Niveau <> 'Branche' LEFT JOIN rcs.TypeOrigineFonds o ON o.Code = e.OrigineFonds
                LEFT JOIN rcs.OrigineFonds mf ON mf.IdEtablissement = e.Id AND mf.Nature = 'Mutation' AND mf.IdActivite IS NULL LEFT JOIN v2.JOURNAL_ANNONCES j ON j.R_JOURNALANN_VALEUR = mf.JournalAnnonces
                LEFT JOIN edi.EquivalenceCode et ON et.Partenaire = 'NfeaiEmission' AND et.Liste = 'rcs.EtatEtablissement' AND et.CodeGreffe = e.Etat
                LEFT JOIN edi.EquivalenceCode ca ON ca.Partenaire = 'NfeaiEmission' AND ca.Liste = 'rcs.CategorieEtablissement' AND ca.CodeGreffe = e.Categorie
                LEFT JOIN edi.EquivalenceCode og ON og.Partenaire = 'NfeaiEmission' AND og.Liste = 'rcs.TypeOrigineFonds' AND og.CodeGreffe = e.OrigineFonds
                LEFT JOIN edi.EquivalenceCode de ON de.Partenaire = 'NfeaiEmission' AND de.Liste = 'rcs.DestinationEtablissement' AND de.CodeGreffe = e.Destination
                LEFT JOIN edi.EquivalenceCode na ON na.Partenaire = 'NfeaiEmission' AND na.Liste = 'rcs.NatureActivite' AND na.CodeGreffe = a.NatureActivite
                WHERE e.IdDossier = @d ORDER BY e.Id
                """, ct, new SqlParameter("@d", f.N("dossier")!.Value));
        }

        // -------------------------------------------------------------------------------------------- LES ÉVÈNEMENTS

        private List<string> codesRegistre = [], normesRegistre = [];

        /// <summary>LiasseCfe.GetSqlC10 : les évènements de la norme que déclenchent ceux du registre, chacun une fois, avec sa date et, pour une mention d'office, son libellé.</summary>
        private async Task<List<XElement>> EvenementsAsync()
        {
            var lettre = physique && (type == "AC" || type.StartsWith('A')) ? 'P' : 'M';
            var lus = await LireAsync(g, """
                SELECT e.TypeEvenement code, n.CodePartenaire norme, LEFT(t.LibelleDeveloppe, 105) libelle, e.DateEffet effet
                FROM rcs.EvenementRegistre e JOIN rcs.TypeEvenementRegistre t ON t.Code = e.TypeEvenement
                LEFT JOIN edi.EquivalenceCode n ON n.Partenaire = 'NfeaiEmission' AND n.Liste = 'rcs.TypeEvenementRegistre' AND n.CodeGreffe = e.TypeEvenement
                WHERE e.IdAction = @a ORDER BY e.Ordre, e.Id
                """, ct, new SqlParameter("@a", action));
            (codesRegistre, normesRegistre) = ([.. lus.Select(l => l.S("code") ?? "")], [.. lus.Select(l => l.S("norme") ?? "")]);
            var trouves = lus.SelectMany(l => Norme(l.S("norme") ?? "").Where(c => c.Length == 3 && c[2] == lettre && char.IsAsciiDigit(c[0]) && char.IsAsciiDigit(c[1])).Select(c => (Code: c, Libelle: l.S("libelle"), Effet: l.D("effet"))))
                .GroupBy(x => (x.Code, x.Libelle)).Select(x => (x.Key.Code, x.Key.Libelle, Effet: x.Max(y => y.Effet)))
                .OrderBy(x => x.Code, StringComparer.Ordinal).ThenBy(x => x.Effet?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparer.Ordinal).ThenBy(x => x.Libelle, StringComparer.CurrentCulture)
                .DistinctBy(x => x.Code).ToList();
            evenements = [.. trouves.Select(x => x.Code)];
            return [.. trouves.Take(20).Select(x => new XElement("C10", E("C10.1", x.Code), E("C10.2", DateObligatoire(x.Effet)), x.Code[..2] is "29" or "99" ? E("C10.3", Texte(x.Libelle, 105, true)) : null))];
        }

        /// <summary>La fonction SQL CFE_Jointure_Ex, pour les seuls codes qui changent un évènement que la V3 rédige.</summary>
        private string[] Norme(string codes)
        {
            var liasse = (f.S("typeLiasse") ?? "").ToUpperInvariant();
            if (codes == "RAC") codes = liasse is "P2PL" or "AC2" or "M2" ? "29P;29M" : "41P;42M";
            // Une personne physique qui sort du registre sans cesser toute activité.
            if (codes.Contains("41P") && !liasse.Contains('4')) codes = codes.Replace("41P", "27P;80P");
            if (codes.Contains("51M") && !lieux.Any(s => s.S("genre") == "SPM" && s.N("adresse") is { } a && lieux.Any(p => p.S("genre") == "EPM" && p.N("adresse") == a))) codes = codes.Replace("51M", "52M");
            return (codes.Contains("56P") || codes.Contains("56M") ? Transfert(codes) : codes.Contains("11M") || codes.Contains("11P") ? TransfertDeSiege(codes) : codes)
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        /// <summary>Les évènements <paramref name="numeros"/> à la place de <paramref name="ancien"/>, avec la lettre de la personne (« 56P;56M » → « 54P;80P;54M;80M »).</summary>
        private static string Remplacer(string codes, string ancien, params string[] numeros)
            => codes.Replace(ancien + "P", string.Join(";", numeros.Select(n => n + "P"))).Replace(ancien + "M", string.Join(";", numeros.Select(n => n + "M")));

        /// <summary>CFE_Jointure_Ex, « si transfert d'établissement » : ce que devient le lieu de départ et ce qu'était le lieu d'arrivée disent si le transfert (56) en est un, ou une ouverture (54), une fermeture (80), une modification (60).</summary>
        private string Transfert(string codes)
        {
            var neuf = lieux.Where(l => l.N("debut") == action && l.S("etat") is null).OrderBy(l => l.S("genre") != "SPM" ? 1 : 2).FirstOrDefault();
            var ancien = lieux.Where(l => l.N("fin") == action && l.S("etat") == "T").OrderBy(l => l.S("genre") != "ASM" ? 1 : 2).FirstOrDefault();
            if (neuf is null || ancien is null) return codes;
            var (connu, achete, avecSiege) = (neuf.B("dejaConnu"), Origine(neuf, "36"), normesRegistre.Any(n => n.Contains("11")));
            string[]? deviennent = Imposer(ancien.S("destination"), 1) switch
            {
                "3" => connu switch { false => ["54", "80"], true => ["60", "80"], _ => null },
                "7" or "A" => connu switch { false => ["54", "60"], true => ["60"], _ => null },
                "9" => connu switch { false => ["54"], true => ["60"], _ => null },
                "B" or "C" => connu == true ? ["60", "80"] : achete || connu == false && avecSiege ? ["54", "80"] : null,
                _ => null
            };
            return deviennent is null ? codes : Remplacer(codes, "56", deviennent);
        }

        /// <summary>CFE_Jointure_Ex, transfert du siège seul : s'il n'est pas venu à l'adresse du principal, le nouveau siège est un établissement qui s'ouvre, et l'ancien se modifie ou se ferme.</summary>
        private string TransfertDeSiege(string codes)
        {
            var siege = lieux.Where(l => l.N("debut") == action).OrderBy(l => l.S("genre") == "SPM" ? 1 : 2).FirstOrDefault();
            var ancien = lieux.Where(l => l.N("fin") == action).OrderBy(l => l.S("genre") == "ASM" ? 1 : 2).FirstOrDefault();
            if (!normesRegistre.Any(n => n.Contains("51M")) && siege?.S("categorieRig") is null or "SEP") return codes;
            var ouvre = siege?.N("adresse") is not { } a || !lieux.Any(l => l.S("genre") == "EC" && l.N("adresse") == a);
            var suite = ancien?.S("categorieRig") == "SEP" ? "60" : Imposer(ancien?.S("destination"), 1) is "B" or "C" ? "80" : null;
            return Remplacer(codes, "11", [.. new[] { "11", ouvre ? "54" : null, suite }.OfType<string>()]);
        }

        private string TypeLiasse()
        {
            // CFE_TypeLiasseCfe puis LiasseCfe._CFE_DeterminerTypeLiasse. TYPE_LIASSE_CFE.R_TYPELIASSE_C05, liste fermée : « O » (d'office), les agents commerciaux, le reste.
            var liasse = f.S("typeLiasse") ?? "";
            var code = processus is "MOF" or "ROF" or "MOF_PC" || liasse == "O" ? "D"
                : liasse is "AC0" or "AC2" or "AC4" or "P0pl" or "P2pl" or "P4pl" ? "R"
                : liasse is "G0" or "G3" ? "G"
                : liasse is "M3A" or "M3B" or "P0" or "P0Mic" or "P2" or "P4" or "RMic" ? "C"
                : liasse is "M0" or "M2" or "M3" or "M3RL" or "M4" or "BE" ? type == "AC" ? "R" : type.StartsWith('C') || type.StartsWith('D') ? "G" : "C"
                : throw Refus($"type de liasse « {liasse} » : aucune nature à transmettre.");
            return code != "C" ? code : f.B("agriculture") == true ? "A" : f.B("metiers") == true ? "M" : "C";
        }

        /// <summary>RequetesConditionnellesEvenements.cs : les modules qu'un évènement laisse de côté faute de donnée. Sans établissement à lire, rien n'est écarté.</summary>
        private async Task<Func<string, IReadOnlySet<string>>> EcartesAsync()
        {
            bool Debut(Ligne l) => l.N("debut") == action;
            var mention = lieux.Where(l => l.S("etat") is not ("C" or "S") && l.B("supprime") != true).OrderBy(l => Debut(l) ? 1 : 2).FirstOrDefault();
            var cible = Cible();
            var precedent = cible is not null && (await PrecedentsAsync(cible)).Count > 0;
            HashSet<string> Ecarter(params (string Module, bool Ecarte)[] m) => [.. m.Where(x => x.Ecarte).Select(x => x.Module)];
            return e =>
            {
                if (e is "29M" or "29P")
                {
                    if (mention is null) return Ecarter();
                    var (neuf, clos) = (Debut(mention), mention.N("fin") == action);
                    return Ecarter(("ICE", !neuf), ("ORE", !neuf), ("ACE", !neuf), ("CAE", !neuf), ("SAE", !neuf), ("IAE", !clos), ("DEE", !clos),
                        ("PEE", !neuf || !Origine(mention, e == "29M" ? "3469" : "369")), ("LGE", !neuf || !Origine(mention, "6")));
                }
                if (e is "51M" or "52M" or "61M")
                    return cible is null ? Ecarter() : Ecarter(("PEE", !precedent || !Origine(cible, e == "61M" ? "346789ABCDE" : "346D9")), ("LGE", !Origine(cible, "6F")), ("CAE", c05 == "A"));
                if (e[..2] is "54" or "56")
                    return cible is null ? Ecarter() : Ecarter(("PEE", !precedent || !Origine(cible, "346789ABCDE")), ("LGE", !Origine(cible, "6F")), ("CAE", c05 == "A"));
                if (e is "27P") return Ecarter(("CAE", c05 == "A"));
                return Ecarter(("IAE", e == "60M" && !codesRegistre.Any(ModificationsRue.Contains)));
            };
        }

        private static bool Origine(Ligne l, string codes) => l.S("origine") is { Length: 1 } o && codes.Contains(o);

        /// <summary>L'établissement que la formalité ouvre ou modifie ; le principal avant le siège.</summary>
        private Ligne? Cible() => lieux.Where(l => l.N("debut") == action && l.S("etat") != "C").OrderBy(l => l.S("genre") != "SPM" ? 1 : 2).FirstOrDefault();

        // -------------------------------------------------------------------------------------------- LES DESTINATAIRES

        /// <summary>
        /// LiasseCfe.CFE_GetDestinatairesFormalite : les organismes de la commune de l'établissement visé (CFE_IdAdresseFormalite, CFE_CodeDestinataire). La table CFE_DESTINATAIRE de
        /// RIG v2 bornait la liste aux organismes du ressort ; la V3 les tire des communes du ressort, qui portent les mêmes.
        /// </summary>
        private async Task<List<string>> DestinatairesAsync()
        {
            var formeRig = f.S("formeRig") ?? "";
            var (principal, etranger) = (type is "B1" or "C1" or "D1" or "AC", formeRig.StartsWith("DE", StringComparison.OrdinalIgnoreCase));
            var (unDebut, uneFin) = (lieux.Count(l => l.N("debut") == action) == 1, lieux.Count(l => l.N("fin") == action) == 1);
            int? Rang(Ligne l)
            {
                var genre = l.S("genre");
                if (l.N("debut") == action && l.S("greffe") == codeAdresse && unDebut) return 1;
                if (l.N("fin") == action && l.S("greffe") == codeAdresse && uneFin) return 2;
                if (principal && !etranger && genre == "SPM") return 3;
                if (type == "A1" && genre == "EPP") return 4;
                if (type == "AC" && f.N("moral") is null && genre == "APA" && l.S("greffe") == codeAdresse) return 5;
                if (principal && etranger && genre == "EPM") return 6;
                return type.Length == 2 && type[1] == '2' ? genre == "ESM" ? 7 : genre == "EC" ? 8 : null : null;
            }
            var vise = lieux.Select(l => (Lieu: l, Rang: Rang(l))).Where(x => x.Rang is not null).OrderBy(x => x.Rang).ThenBy(x => x.Lieu.N("ordre") ?? int.MinValue).Select(x => x.Lieu).FirstOrDefault();
            var adresse = vise is not null ? vise.N("adresse") : type == "AC" ? f.N("domicile") : null;
            if (adresse is null) throw Refus(vise is null ? "aucun établissement de la formalité ne dit à qui la transmettre." : "l'établissement de la formalité n'a pas d'adresse.");
            var a = await AdresseAsync(adresse.Value);
            var commune = a is null ? null : (await LireAsync(g, """
                SELECT TOP (1) o.ChambreMetiers m, o.Urssaf u, o.Insee d, o.ChambreAgriculture x, o.Rsi f FROM ref.Commune c LEFT JOIN ref.CommuneOrganisme o ON o.IdCommune = c.Id WHERE c.CodeInsee = @i ORDER BY c.EstPerime, c.Id
                """, ct, new SqlParameter("@i", a.S("insee") ?? ""))).FirstOrDefault();
            if (commune is null) throw Refus("le code postal et la localité de l'établissement ne désignent pas une commune.");
            var ressort = (await LireAsync(g, """
                SELECT DISTINCT v.Code code FROM ref.Commune c JOIN ref.CommuneOrganisme o ON o.IdCommune = c.Id CROSS APPLY (VALUES (o.ChambreMetiers), (o.Urssaf), (o.Insee), (o.ChambreAgriculture), (o.Rsi)) v(Code)
                WHERE c.CodeGreffe = @g AND v.Code IS NOT NULL
                """, ct, new SqlParameter("@g", codeAdresse))).Select(l => l.S("code")!).ToHashSet();
            if (ressort.Count == 0) throw Refus("les organismes destinataires manquent (ref.CommuneOrganisme) : relancer l'import des référentiels.");
            var office = Offices.Contains(processus);
            var liste = new[] { ("m", f.B("metiers") == true && !office), ("u", processus != "EDI_MOF"), ("d", true), ("x", f.B("agriculture") == true && !office), ("f", true) }
                .Where(x => x.Item2).Select(x => Centre(commune.S(x.Item1))).OfType<string>().Where(ressort.Contains).ToList();
            return liste.Count > 0 ? liste : throw Refus("aucun organisme du ressort ne reçoit la liasse de cette commune.");
        }

        // -------------------------------------------------------------------------------------------- LES ADRESSES

        private readonly Dictionary<int, Ligne?> adresses = [];

        /// <summary>L'adresse et le code INSEE de sa commune, tels que la procédure CFE_Adresse les rend.</summary>
        private async Task<Ligne?> AdresseAsync(int id)
        {
            if (adresses.TryGetValue(id, out var connue)) return connue;
            var a = (await LireAsync(g, """
                SELECT a.NumeroVoie numero, a.ComplementNumero indice, a.BoitePostale bp, a.CodePostal cp, a.Cedex cedex, a.PreAdresse pre, a.SuiteAdresse suite, a.NomVoie voie, a.Localite localite, a.Pays pays,
                    t.Code typeVoie, t.Libelle typeLibelle, tn.CodePartenaire typeNorme, p.CodeNfeaiEmission nomPays
                FROM rcs.Adresse a LEFT JOIN ref.TypeVoie t ON t.Code = a.TypeVoie LEFT JOIN ref.Pays p ON p.Code = a.Pays
                LEFT JOIN edi.EquivalenceCode tn ON tn.Partenaire = 'NfeaiEmission' AND tn.Liste = 'ref.TypeVoie' AND tn.CodeGreffe = a.TypeVoie
                WHERE a.Id = @a
                """, ct, new SqlParameter("@a", id))).FirstOrDefault();
            if (a is null) return adresses[id] = null;
            var cp = a.S("cp") ?? "";
            var insee = await InseeAsync(a.S("localite"), cp.Length > 3 ? cp[..3] : cp, cp.Length > 2 ? cp[^2..] : cp, a.S("pays"));
            return adresses[id] = new(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["insee"] = insee, ["numero"] = a.S("numero"), ["indice"] = a.S("indice"), ["bp"] = a.S("bp"), ["cp"] = a.S("cp"), ["cedex"] = a.S("cedex"), ["pre"] = a.S("pre"), ["suite"] = a.S("suite"), ["voie"] = a.S("voie"),
                ["localite"] = a.S("localite"), ["pays"] = a.S("pays"), ["typeVoie"] = a.S("typeVoie"), ["typeLibelle"] = a.S("typeLibelle"), ["typeNorme"] = a.S("typeNorme"), ["nomPays"] = a.S("nomPays")
            });
        }

        /// <summary>La fonction SQL CFE_CodeGeographique : le code INSEE d'une commune par son nom et son département, celui d'un pays étranger par sa liste.</summary>
        private async Task<string> InseeAsync(string? localite, string? departement, string? arrondissement, string? pays)
        {
            if (pays is not (null or "FRA"))
                return Imposer((await LireAsync(g, "SELECT CodePartenaire code FROM edi.EquivalenceCode WHERE Partenaire = 'NfeaiEmission' AND Liste = 'ref.Pays' AND CodeGreffe = @p", ct, new SqlParameter("@p", pays))).FirstOrDefault()?.S("code"), 5) ?? "";
            if (localite is null) return "";
            var commune = localite.Replace('-', ' ').Replace('\'', ' ').Trim();
            if (commune.StartsWith("ST ", StringComparison.OrdinalIgnoreCase)) commune = "SAINT " + commune[3..];
            if (commune.StartsWith("STE ", StringComparison.OrdinalIgnoreCase)) commune = "SAINTE " + commune[4..];
            foreach (var cedex in new[] { "cedex", "cédex", "cdx", " cx" })
                if (commune.IndexOf(cedex, StringComparison.OrdinalIgnoreCase) is >= 0 and var i) commune = commune[..i].TrimEnd();
            foreach (var ville in new[] { "paris", "lyon", "marseille" })
                if (commune.Length > ville.Length + 1 && commune.StartsWith(ville + " ", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(commune[ville.Length + 1])) (commune, arrondissement) = (ville, "");
            var arr = arrondissement ?? "";
            var plafond = commune.ToLowerInvariant() switch { "paris" => "20", "lyon" => "09", "marseille" => "16", _ => null };
            if (plafond is null) arr = "";
            else if (arr.Length == 1) arr = "0" + arr;
            if (plafond is not null && (arr == "00" || string.CompareOrdinal(arr, plafond) > 0)) arr = "01";
            var dep = (departement ?? "").Replace("2A", "20", StringComparison.OrdinalIgnoreCase).Replace("2B", "20", StringComparison.OrdinalIgnoreCase);
            var longueur = int.TryParse(dep.Length > 2 ? dep[..2] : dep, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 96 ? 3 : 2;
            if (dep.Length > longueur) dep = dep[..longueur];
            // La Réunion : un cedex est en 978, la commune n'a que son code postal en 974.
            if (dep == "978") dep = "974";
            return Imposer((await LireAsync(g, """
                SELECT TOP (1) c.CodeInsee code FROM ref.Commune c WHERE c.Nom = @c AND LEFT(c.CodePostal, LEN(@d)) = @d AND (@r = N'' OR RIGHT(c.CodePostal, 2) = @r) ORDER BY CASE WHEN c.EstPerime = 0 THEN 1 ELSE 2 END, c.Id
                """, ct, new SqlParameter("@c", commune), new SqlParameter("@d", dep), new SqlParameter("@r", arr))).FirstOrDefault()?.S("code"), 5) ?? "";
        }

        /// <summary>La fonction SQL CFE_Impo : « IMPO » veut dire « pas de code ».</summary>
        private static string? Imposer(string? valeur, int max) => valeur is null || valeur.Trim() == "IMPO" ? null : valeur.Length > max ? valeur[..max] : valeur;

        /// <summary>LiasseCfe.TraiterAdresse et Format.FiltrerAdresse : les rubriques 3 à 14. Une adresse absente mais obligatoire vaut trois points.</summary>
        private async Task<XElement?> AdresseAsync(string rubrique, int? id, bool obligatoire = true)
        {
            var a = id is { } i ? await AdresseAsync(i) : null;
            if (a is null) return obligatoire ? new XElement(rubrique, E(rubrique + ".3", "."), E(rubrique + ".8", "."), E(rubrique + ".13", ".")) : null;
            var numero = a.S("numero")?.Replace("/", "-").Replace(" et ", "-", StringComparison.OrdinalIgnoreCase).Trim();
            var indice = Code(Couper(a.S("indice"), 1)?.ToUpperInvariant(), @"[^\p{L}]", @"\p{L}", false);
            if (indice is null && numero?.ToUpperInvariant() is { } n)
                indice = n.Contains("QUATER") ? "Q" : n.Contains("TER") ? "T" : n.Contains("BIS") ? "B" : null;
            var imposee = a.S("typeNorme") == "IMPO";
            var voie = a.S("voie") is not { } v ? null : !imposee ? v : ((a.S("typeLibelle") + " " + v).Length > 32 ? a.S("typeVoie") : a.S("typeLibelle")?.ToUpper(CultureInfo.CurrentCulture)) + " " + v;
            var complement = ((a.S("pre") is { } pre ? pre + " " : "") + a.S("suite")).Trim();
            return new XElement(rubrique,
                E(rubrique + ".3", CodeInsee(a.S("insee"))),
                E(rubrique + ".5", Couper(Code(numero, @"[^\d\sAaà\-]", @"[\d\sAaà\-]*", false), 9)),
                E(rubrique + ".6", indice),
                E(rubrique + ".7", a.S("bp") is { } bp ? Texte("BP " + bp, 8) : null),
                E(rubrique + ".8", Texte(a.S("cp"), 9, true)),
                E(rubrique + ".9", a.S("cedex") is { } cedex ? Texte("Cedex" + (cedex == "." ? "" : " " + cedex), 32) : null),
                E(rubrique + ".10", Texte(complement, 38)),
                E(rubrique + ".11", imposee ? null : Texte(a.S("typeNorme"), 4)),
                E(rubrique + ".12", Texte(voie?.Trim(), 32)),
                E(rubrique + ".13", Texte(a.S("localite"), 32, true)),
                E(rubrique + ".14", a.S("pays") is null or "FRA" ? null : Texte(Imposer(a.S("nomPays"), 38), 38)));
        }

        // -------------------------------------------------------------------------------------------- LE SERVICE

        private async Task<XElement?> CorrespondanceAsync()
        {
            string? Plat(string c) => f.S(c)?.Replace("-", "").Replace(" ", "");
            var telephones = new[] { Plat("tel1"), Plat("tel2") }.Where(t => !string.IsNullOrEmpty(t)).Select(Telephone).OfType<string>().Select(t => new XElement("C39.1", t)).ToList();
            var adresse = f.N("adresseCorrespondance") is { } id && await AdresseAsync(id) is not null ? await AdresseAsync("C37", id) : null;
            return Bloc("ADF", true, E("C36", Texte(f.S("correspondance"), 100, true)), adresse,
                Bloc("C39", false, telephones, E("C39.2", Telephone(Plat("fax"))), E("C39.3", Courriel(f.S("courriel")))));
        }

        private async Task<XElement?> SignatureAsync(string forme)
        {
            // Ni le représentant légal ni le déclarant : la qualité et l'adresse du signataire s'écrivent.
            var tiers = f.B("tiers") == true;
            var signataire = new XElement("C40", E("C40.1", Texte(f.S("signataire"), 100, true)), E("C40.2", tiers ? Texte(f.S("qualite"), 20) : null),
                tiers && f.N("adresseSignataire") is { } id ? await AdresseAsync("C40.3", id) : null);
            var modification = evenements.Any(e => e[0] is not ('0' or '9'));
            return Bloc("SIF", true, signataire, E("C41", Lettres(f.S("lieu"), 32)), E("C42", Date(f.D("dateSignature"))), E("C43", Texte(f.S("observation"), 300)),
                forme.StartsWith('5') ? new XElement("C44", new XElement("C44.1", E("C44.1.1", "M3200"), E("C44.1.2", f.B("mission") == true ? "O" : "N"))) : null,
                type is "A1" or "I1" or "AC" && modification ? E("C45", f.B("nonDiffusion") == true ? "N" : "O") : null);
        }

        // -------------------------------------------------------------------------------------------- LA PERSONNE

        private XElement? Morale(string forme)
        {
            var solidaire = f.B("economieSociale") == true ? "O" : codesRegistre.Contains("SESS") ? "N" : null;
            return new XElement("PersonneMorale",
                A("ICM") ? new XElement("ICM", new XElement("M01", E("M01.1", Texte(f.S("denomination"), 120, true)))) : null,
                A("FJM") ? new XElement("FJM", new XElement("M21", E("M21.1", forme), E("M21.2", Texte(f.S("statutLegal"), 60))), forme.StartsWith('5') ? E("M22", solidaire) : null) : null);
        }

        private async Task<XElement?> PhysiqueAsync()
        {
            var nom = Nom(f.S("patronyme"), 100, true);
            var france = f.S("paysNaissance") == "FRA";
            var lieu = f.S("lieuNaissance")?.Replace('-', ' ').Replace('\'', ' ').Trim();
            if (lieu is not null && lieu.ToLowerInvariant() is "paris" or "lyon" or "marseille" && f.S("arrondissementNaissance") is { } arr) lieu += " " + arr;
            var annee = f.S("naissanceNc") is { Length: >= 4 } nc ? new[] { nc[..4], nc[^4..] }.FirstOrDefault(t => t.All(char.IsAsciiDigit)) : null;
            var insee = await InseeAsync(f.S("lieuNaissance"), f.S("departementNaissance"), f.S("arrondissementNaissance"), f.S("paysNaissance"));
            var icp = new XElement("ICP",
                new XElement("P01", E("P01.1", Imposer(f.S("civilite"), 1) is "0" or "1" or "2" ? f.S("civilite") : null), E("P01.2", nom), Prenoms(f.S("prenoms")).Select(p => E("P01.3", p))),
                Bloc("P02", false, E("P02.1", NomUsage(f.S("nomUsage"), nom)), E("P02.2", f.S("pseudonyme") is { } p ? Nom((p + (f.S("prenomPseudonyme") is { } q ? " " + q : "")) is var s && s.Length > 100 ? s[..100] : s, 100) : null)),
                new XElement("P03", E("P03.1", f.D("naissance") is { } le ? Date(le) : annee ?? "."), E("P03.2", CodeInsee(insee)), france ? null : E("P03.3", Texte(Imposer(f.S("nomPays"), 38), 38)), E("P03.4", Texte(lieu, 32))),
                Un("16P") ? await AdresseAsync("P04", f.N("domicile")) : null,
                E("P06", f.B("forain") == true ? "F" : null),
                c05 != "I" && !Un("41P") ? E("P07", f.B("micro") == true ? "O" : "N") : null);
            var cessation = A("CAP") && Un("41P") ? Bloc("CAP", false, E("P51", f.B("deces") == true ? "1" : null), f.D("finEmploi") is { } fin ? E("P63", Date(fin)) : null) : null;
            return new XElement("PersonnePhysique", icp, cessation, A("GCS") ? Social() : null);
        }

        /// <summary>
        /// GroupeModuleGCS : le numéro de sécurité sociale déclaré avec la formalité, et le régime micro-social. Le modèle neuf ne garde ni ce numéro (table TNS de RIG v2 : aucun depuis 2025, jamais sur une
        /// radiation), ni la périodicité des cotisations (aucune sur 36 244 passages depuis 2025) : les deux valent « absent », comme RIG v2 les écrit alors.
        /// </summary>
        private XElement Social()
        {
            var micro = f.B("micro") == true;
            return new XElement("GCS", new XElement("ISS", new XElement("A10", E("A10.1", new string('0', 13)), E("A10.2", "00"))), new XElement("MSS", new XElement("A31", E("A31.1", micro ? "O" : "N"), micro ? E("A31.2", ".") : null)));
        }

        // -------------------------------------------------------------------------------------------- L'ENTREPRISE

        private async Task<XElement?> EntrepriseAsync(string forme)
        {
            var siege = lieux.FirstOrDefault(l => l.S("genre") is "APA" or "EPP" or "SPM" or "HRM" or "HRP" && l.B("supprime") != true);
            var greffe = lieux.FirstOrDefault(l => l.S("genre") is "APA" or "EPP" or "SPM" && l.B("supprime") != true)?.S("greffe") ?? codeGreffe;
            var centre = type == "AC" ? null : Imposer((await LireAsync(g, "SELECT CodePartenaire code FROM edi.EquivalenceCode WHERE Partenaire = 'NfeaiEmission' AND Liste = 'ref.Greffe' AND CodeGreffe = @g", ct, new SqlParameter("@g", greffe))).FirstOrDefault()?.S("code"), 5);
            var ipu = new XElement("IPU", centre is null ? null : new XElement("U01", E("U01.1", Centre(centre) ?? ".")), E("U02", Numero(f.S("siren") ?? f.S("identifiant"), 9)));
            var siu = siege is null ? null : Bloc("SIU", Doit("SIU"),
                E("U16", siege.S("statutLocal") == (physique ? "R" : "P") ? "O" : null),
                siege.N("adresse") is { } id ? await AdresseAsync("U11", id) : null,
                siege.S("numeroEtranger") is null && siege.S("lieuEtranger") is null ? null : Bloc("U14", false, E("U14.2", Texte(siege.S("numeroEtranger"), 17)), E("U14.3", Texte(siege.S("lieuEtranger"), 35))));
            return new XElement("Entreprise", ipu, A("SIU") ? siu : null, A("CPU") ? Effectif(forme) : null, A("GFE") ? null : await EtablissementAsync(), A("GFE") ? await FermesAsync() : null);
        }

        private XElement? Effectif(string forme)
        {
            var cible = Cible();
            var groupement = A("FJM") && forme is "6210" or "6220";
            var salarie = Un("41P") && lieux.Any(l => l.N("fin") == action && l.D("finEmploi") is not null) ? "O" : null;
            return Bloc("CPU", false, Un("12M") ? E("U21", Texte(forme == "6210" ? null : f.S("activite"), 840, true)) : null, E("U22", Texte(cible?.S("salariesEntreprise"), 6)),
                groupement ? E("U24", Texte(f.S("activite"), 280, true)) : null, groupement ? E("U26", cible?.B("commerciale") == true ? "COMMERCIAL" : "CIVIL") : null, c05 == "A" ? null : E("U27", salarie));
        }

        private async Task<XElement?> EtablissementAsync()
        {
            var cible = Cible();
            if (A("LGE") && cible is not null && Origine(cible, "6F")) throw Refus("le fonds est en location-gérance : la V3 ne rédige pas encore ce module (LGE).");
            if (A("IDE") && await PouvoirsAsync()) throw Refus("une personne a le pouvoir d'engager l'établissement : la V3 ne rédige pas encore ce module (IDE).");
            var presents = new[] { "ICE", "NDE", "IAE", "ORE", "PEE", "DEE", "LGE", "ACE", "CAE", "SAE" }.Where(A).ToList();
            if (presents.Count == 0) return null;
            var clos = lieux.Where(l => l.N("fin") == action && l.S("etat") != "S").ToList();
            var ferme = clos.OrderBy(l => !Sieges.Contains(l.S("genre")) && l.S("greffe") == codeAdresse ? 1 : Sieges.Contains(l.S("genre")) ? 2 : 3).FirstOrDefault();
            var destination = clos.OrderBy(l => Sieges.Contains(l.S("genre")) ? 2 : 1).FirstOrDefault();
            return Bloc("Etablissement", presents.Any(Doit),
                A("ICE") ? await LieuAsync() : null, A("NDE") ? Domaine() : null, A("IAE") ? await AncienAsync(ferme) : null, A("ORE") ? OrigineDuFonds(cible) : null,
                A("PEE") && cible is not null ? await PrecedentAsync(cible) : null, A("DEE") ? Destination(destination, cible, Doit("DEE")) : null,
                A("ACE") ? Activite(cible) : null, A("CAE") ? Exercice(cible) : null, A("SAE") ? Salaries(cible) : null);
        }

        /// <summary>ModuleNDE : le nom de domaine de l'établissement ouvert, à défaut celui de l'établissement fermé.</summary>
        private XElement? Domaine()
        {
            static bool Etablissement(Ligne l) => l.S("genre") is not ("AHRM" or "ANDS" or "ASM" or "ASP" or "HRM" or "NDS" or "SPM" or "SPP" or "XPP" or "XDS");
            if (lieux.FirstOrDefault(l => l.N("debut") == action && Etablissement(l)) is not { } neuf) return null;
            var porteur = neuf.S("domaine") is null ? lieux.FirstOrDefault(l => l.N("fin") == action && Etablissement(l)) : neuf;
            var etat = porteur?.S("etatDomaine") switch { "Nouveau" => "1", "Remplace" => "2", "Supprime" => "3", _ => null };
            return porteur?.S("domaine") is { } nom && etat is not null ? new XElement("NDE", new XElement("E06", E("E06.1", Texte(nom, 120, true)), E("E06.2", etat))) : null;
        }

        private async Task<XElement?> LieuAsync()
        {
            var l = lieux.Where(x => x.N("debut") == action && x.S("etat") != "C" || evenements.Any(e => e.StartsWith("94", StringComparison.Ordinal)) && x.N("fin") == action).OrderBy(x => x.S("genre") != "SPM" ? 1 : 2).FirstOrDefault();
            if (l is null)
                return Doit("ICE") ? new XElement("ICE", E("E01", "."), await AdresseAsync("E02", null), E("E04", ".")) : null;
            var ancien = lieux.FirstOrDefault(x => x.N("fin") == action && x.S("etat") != "S");
            var situation = l.S("etat") is not null ? Imposer(l.S("etatNorme"), 1) : ancien?.S("etat") is { } avant && avant != "T" ? Imposer(ancien.S("etatNorme"), 1) : l.B("dejaConnu") == true ? "3" : "1";
            var nomme = Un("51M", "52M", "54M", "54P", "56M", "56P", "60M");
            // E08 (établissement secondaire permanent) : dit par 3 839 lieux sur 509 184, le dernier le 23/05/2025 ; le modèle neuf ne le garde pas, et RIG v2 n'écrit rien quand il n'est pas dit.
            return Bloc("ICE", Doit("ICE"), E("E01", Chiffre(situation, "1-4")), await AdresseAsync("E02", l.N("adresse")),
                Un("52M", "54M", "54P", "56M", "56P") ? null : new XElement("E03", E("E03.1", Numero(f.S("siren"), 9)), E("E03.2", Numero(l.S("nic"), 5))),
                E("E04", Chiffre(Imposer(l.S("categorie"), 1), "1-6")),
                nomme ? E("E05", Texte(l.S("enseigne"), 50)) : null, nomme ? E("E09", Texte(l.S("commercial"), 100)) : null);
        }

        private async Task<XElement?> AncienAsync(Ligne? l)
        {
            if (l is null) return new XElement("IAE", await AdresseAsync("E12", null), new XElement("E13", E("E13.1", "."), E("E13.2", ".")));
            return Bloc("IAE", true, await AdresseAsync("E12", l.N("adresse")), new XElement("E13", E("E13.1", Numero(f.S("siren"), 9)), E("E13.2", Numero(l.S("nic"), 5))),
                l.D("finEmploi") is { } fin ? E("E14", Date(fin)) : null, E("E17", Imposer(l.S("categorie"), 1)));
        }

        private static XElement? Destination(Ligne? ancien, Ligne? neuf, bool obligatoire)
        {
            var code = Imposer(ancien?.S("destination"), 1) ?? (neuf?.S("origineRig") == "GM" ? "K" : null);
            code = Chiffre(code, "3789A-K")!;
            return Bloc("DEE", obligatoire, new XElement("E41", E("E41.1", code), code is "9" or "E" ? E("E41.2", Texte(ancien?.S("destinationAutre"), 65, true)) : null));
        }

        /// <summary>Entreprise.GroupeModuleGFE : chaque établissement que la formalité ferme, sauf le principal quand il est au siège.</summary>
        private async Task<List<XElement>> FermesAsync()
        {
            var auSiege = lieux.Where(s => (s.N("debut") == action || s.N("fin") == action) && s.S("genre") is "ASM" or "SPM").Select(s => s.N("adresse")).ToList();
            var fermes = new List<XElement>();
            foreach (var l in lieux.Where(l => (l.N("debut") == action && l.S("etat") == "F" || l.N("fin") == action)
                         && (l.S("genre") is not ("AEPM" or "EPM" or "APA") || auSiege.Count == 0 || !auSiege.Contains(null) && l.N("adresse") is { } a && !auSiege.Contains(a)))
                         .OrderBy(l => l.N("ordre") ?? int.MinValue))
            {
                var code = l.N("fin") == action ? Imposer(l.S("destination"), 1) : l.S("origineRig") == "GM" ? "K" : null;
                if (code is "D" or "E" or "G" or "H" or "K") throw Refus("un établissement fermé passe en gérance : la V3 ne rédige pas encore son exploitant (REE).");
                fermes.Add(new XElement("EtablissementFerme", await AncienAsync(l), Destination(l, Cible(), false)));
            }
            return fermes;
        }

        private XElement? OrigineDuFonds(Ligne? l)
        {
            if (l is null) return Doit("ORE") ? new XElement("ORE", new XElement("E21", E("E21.1", "."))) : null;
            var code = Chiffre(Imposer(l.S("origine"), 1), "1346789A-F");
            var annonce = Origine(l, "3479") && c05 == "C"
                ? new XElement("E22", E("E22.1", Texte(l.S("journal"), 35, true)), E("E22.2", Date(l.D("dateJournal")))) : null;
            return Bloc("ORE", Doit("ORE"), new XElement("E21", E("E21.1", code), l.S("origine") == "9" ? E("E21.2", Texte(l.S("origineLibelle"), 50)) : null), annonce);
        }

        private async Task<List<Ligne>> PrecedentsAsync(Ligne l) => await LireAsync(g, """
            SELECT i.Civilite civilite, i.SirenDeclare siren, i.Patronyme nom, i.NomUsage usage, i.Prenoms prenoms, i.Denomination denomination
            FROM rcs.Entourage n JOIN rcs.Identite i ON i.Id = n.IdIdentite WHERE n.IdEtablissement = @e AND n.IdActivite IS NULL AND n.Role = 'PE' ORDER BY n.Id
            """, ct, new SqlParameter("@e", l.N("id")!.Value));

        private async Task<bool> PouvoirsAsync() => (await LireAsync(g, """
            SELECT TOP (1) 1 un FROM rcs.Etablissement e JOIN rcs.Entourage n ON n.IdEtablissement = e.Id AND n.IdActivite IS NULL AND n.Role NOT IN ('PE', 'LF')
            WHERE e.IdDossier = @d AND (e.TypeAdresse IN ('SPM', 'EPP') OR e.IdActionOuverture = @a AND ISNULL(e.Etat, '') <> 'C')
            """, ct, new SqlParameter("@d", f.N("dossier")!.Value), new SqlParameter("@a", action))).Count > 0;

        private async Task<XElement?> PrecedentAsync(Ligne l)
        {
            if ((await PrecedentsAsync(l)).FirstOrDefault() is not { } p) return null;
            var nom = Nom(p.S("nom"), 100, true);
            return Bloc("PEE", false, new XElement("E34", E("E34.1", Numero(p.S("siren"), 9)),
                p.S("civilite") == "PM" ? E("E34.7", Texte(p.S("denomination"), 120, true)) : new object?[] { E("E34.2", nom), E("E34.3", NomUsage(p.S("usage"), nom)), Prenoms(p.S("prenoms")).Select(x => E("E34.4", x)).ToList() }));
        }

        private XElement? Activite(Ligne? l)
        {
            // Sans établissement, RIG v2 n'écrit que les rubriques obligatoires d'office (GetDefaultObligatoireE70 : faux ; E71 : vrai).
            if (l is null) return Doit("ACE") ? new XElement("ACE", E("E71", ".")) : null;
            var agricole = c05 == "A" && physique;
            var dossier = l.S("genre") is "SPM" or "SPP" ? f.S("activite") : null;
            var declaree = l.S("declaree") ?? dossier;
            var resume = l.S("resume") ?? l.S("declaree") ?? dossier;
            // E78 (activité principale de l'entreprise) : 4 activités sur 449 248 la disent dans RIG_DEV, et le modèle neuf ne la garde pas (ReglesEtablissements.cs).
            XElement? origine = null;
            if (Un("61M"))
            {
                var code = Code(l.S("origineActivite") is { } change ? Modifications.GetValueOrDefault(change) : null, "[^AC-ELMRT-X]", "[AC-ELMRT-X]{1}", true);
                origine = new XElement("E79", E("E79.1", code), code is "U" or "X" ? E("E79.2", Texte(l.S("origineActiviteAutre"), 20)) : null);
            }
            return Bloc("ACE", Doit("ACE"), E("E70", Texte(declaree, 840, !agricole)), E("E71", Texte(resume, 140, true)), origine);
        }

        private XElement? Exercice(Ligne? l)
        {
            if (l?.N("activite") is null) return null;
            var nature = c05 is "L" or "R" or "I" or "A" ? null : Code(Imposer(l.S("nature"), 2), @"[^\d]", "0[49]|1[0467]|2[0-6]|99", true);
            return Bloc("CAE", Doit("CAE"),
                new XElement("E73", E("E73.1", l.B("permanente") == true ? "P" : l.B("saisonniere") == true ? "S" : "."),
                    E("E73.2", l.B("ambulant") == true ? "E" : l.B("activiteAmbulante") == true ? "A" : f.B("forain") == true ? "F" : null)),
                nature is null ? null : new XElement("E75", E("E75.1", nature), nature == "99" ? E("E75.2", Texte(l.S("autreNature"), 50, true)) : null,
                    nature == "10" ? E("E75.3", (l.S("surface") ?? "").PadLeft(5, '0')[..5]) : null));
        }

        private XElement? Salaries(Ligne? l)
        {
            if (l is null) return Doit("SAE") ? new XElement("SAE", E("E86", ".")) : null;
            var parti = l.D("finEmploi");
            // Le « premier salarié » (E83.1 = 1, puis E85.8) : 18 établissements sur 509 184 le disent dans RIG_DEV, et le modèle neuf ne le garde pas (ReglesEtablissements.cs).
            var emploi = l.B("salarieOui") != true ? null : parti is not null ? "2" : ".";
            var presence = OuiNon(l.B("salarieOui"), l.B("salarieNon")) ?? ".";
            var nombre = emploi == "2" ? null : presence == "N" ? "0" : Nombre(parti is null && l.B("salarieOui") == true ? l.S("salaries") : null, 6, true);
            return Bloc("SAE", Doit("SAE"),
                emploi is null ? null : Bloc("E83", false, E("E83.1", emploi), emploi == "2" ? E("E83.2", Date(parti)) : null), E("E84", presence == "N" ? "0" : nombre), E("E86", presence));
        }
    }
}
