using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE REGISTRE DES RÉQUISITIONS ET LES STATISTIQUES DE L'ENDETTEMENT (lot 8 du plan-502d009e, 30/12/2026) : une seule lecture, que l'écran et le document partagent.
/// SOURCES (ancien RIG) :
///   - RRME, « Éditer le registre des réquisitions en matière d'endettement » : processus VB6 1337, document ARRME_1_IMP. Une ligne par état édité (LIGNE_EDITION « ITREU_1_IMP »),
///     à sa date d'édition ; 7DEBITEUR, 7CLIENT, 7ARTICLE et 7NUMFACT.
///   - STATNANTI, « Statistique nantissement » : processus VB6 1562, document LOT1_ESTATNANTI. Le calcul : VB6\Bin Ult\ULT_JCORRADI_RCS\ULT_CALSTATEND.cls.
/// LES ÉTATS D'AUJOURD'HUI. Depuis le 03/01/2023, RIG v2 n'écrit plus d'ITREU : l'état est une demande d'édition ETAT_ENDETTEMENT (13 462 commandes au 30/12/2026). Ses deux requêtes, restées sur
/// ITREU, ne rendent plus rien. La V3 prend les deux : une commande compte une fois, à sa première édition ; une demande qui a aussi son ITREU, une seule fois.
/// ÉCARTS VOULUS AVEC LE CALCUL DE RIG v2, mesurés par le banc (tests/EditionsCheck/EtatsEndettement.cs) :
///   - le dernier jour choisi est compté en entier : RIG v2 compare l'heure de l'édition à minuit et perd les états de ce jour-là (17 au 31/12/2009) ;
///   - les totaux que RIG v2 n'arrive pas à écrire (voir <see cref="Document"/>) sont justes, et le total des états délivrés compte les types F et J, que son calcul oublie d'additionner.
/// </summary>
internal static class EtatsEndettement
{
    /// <summary>Un état délivré, une ligne du registre.</summary>
    internal sealed record Etat(string Cle, DateTime Le, int? IdDemande, string Demande, string Facture, string Client, string Debiteur, string Article, IReadOnlyList<string> Types)
    {
        /// <summary>L'article facturé ; à défaut, ce que l'état couvre.</summary>
        internal string Descriptif => Article.Length > 0 ? Article : Couvre;

        private string Couvre => Types.Count == 0 ? "" : EcritureDocumentsRequi.EstTout(Types) ? "Toutes les inscriptions" : string.Join(", ", Types.Select(Libelle).Distinct());
    }

    /// <summary>Les états de la période, ceux d'avant 2023 (ITREU) et les autres. {0} : la condition sur le modèle ITREU.</summary>
    private const string Etats = """
        SELECT N'L' + CONVERT(nvarchar(12), l.LGEDT_ID_LGEDT) AS Cle, l.LGEDT_DATE_EDT AS Le, l.LGEDT_ID_DMND AS IdDemande, l.LGEDT_ID_LGEDT AS Ligne, CONVERT(int, NULL) AS Commande,
               l.LGEDT_ID_INFDS AS Info, CONVERT(nvarchar(255), NULL) AS Destinataire, CONVERT(nvarchar(255), NULL) AS Nomme
        FROM v2.LIGNE_EDITION AS l WHERE l.LGEDT_CODE_MODELE_DOC {0} AND l.LGEDT_DATE_EDT >= @du AND l.LGEDT_DATE_EDT {1} @fin
        UNION ALL
        SELECT N'C' + e.Source, e.Le, e.IdDemande, NULL, TRY_CONVERT(int, e.Source), e.Info, e.Destinataire, e.Nomme
        FROM (SELECT DMNED_VALEUR_ID_SOURCE AS Source, DMNED_DATE_CREATION AS Le, DMNED_ID_DMND AS IdDemande, DMNED_ID_INFDS AS Info, DMNED_DESIGNATION_DESTINATAIRE AS Destinataire, DMNED_LIBELLE_SOURCE AS Nomme,
                     ROW_NUMBER() OVER (PARTITION BY DMNED_VALEUR_ID_SOURCE ORDER BY DMNED_DATE_CREATION, DMNED_ID_DMNED) AS Rang
              FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_PROCESSUS = 'ETAT_ENDETTEMENT' AND DMNED_CODE_ENTITE_SOURCE = 'CMD_ETAT_END') AS e
        WHERE e.Rang = 1 AND e.Le >= @du AND e.Le {1} @fin
          AND NOT EXISTS (SELECT 1 FROM v2.LIGNE_EDITION AS x WHERE x.LGEDT_ID_DMND = e.IdDemande AND x.LGEDT_CODE_MODELE_DOC {0} AND x.LGEDT_DATE_EDT IS NOT NULL)
        """;

    /// <summary>« Du » compris, « au » compris jusqu'à sa dernière heure ; <paramref name="borneV2"/> : « au » à minuit, comme RIG v2 (le banc).</summary>
    private static string Selection(string modele, bool borneV2) => string.Format(CultureInfo.InvariantCulture, Etats, modele, borneV2 ? "<=" : "<");

    private static (string, object?)[] Bornes(DateTime du, DateTime au, bool borneV2) => [("@du", du.Date), ("@fin", borneV2 ? au.Date : au.Date.AddDays(1))];

    // fix-ok: rcs.Identite.Denomination garde toute la désignation de RIG v2 (« DURAND Anne née MARTIN », ReglesPersonnes.cs), sans la civilité ; NomUsage y est presque toujours vide.
    /// <summary>Le nom d'une fiche comme 7DEBITEUR : la dénomination d'une société ; pour une personne, sa civilité puis sa désignation, ou à défaut son nom et son prénom.</summary>
    private static string Nom(string t) => $"""
        LTRIM(RTRIM(CASE WHEN ISNULL({t}.Patronyme, '') = '' THEN {t}.Denomination
            ELSE CONCAT(NULLIF({t}.Civilite, 'PM'), ' ', COALESCE(NULLIF(LTRIM(RTRIM({t}.Denomination)), ''), CONCAT({t}.Patronyme, ' ', {t}.Prenom))) END))
        """;

    /// <summary>Le registre des réquisitions de la période, au plus ancien d'abord.</summary>
    internal static async Task<List<Etat>> RegistreAsync(SqlConnection cn, DateTime du, DateTime au, CancellationToken ct, bool borneV2 = false)
    {
        var lues = await FluxEditionsRcs.LignesAsync(cn, $"""
            SELECT s.*, d.NumeroDemande, d.IdAffaire, c.TypesSurete,
                   (SELECT STRING_AGG(CONVERT(nvarchar(max), RTRIM(p.X_SLCTN_TYPE)), ',') FROM v2.PRECISER_SELECTION AS p WHERE p.X_SLCTN_ID_LGEDT = s.Ligne AND p.X_SLCTN_TYPE <> 'ADRESSE') AS Selection,
                   -- Le nom écrit sur l'état le jour de sa délivrance, d'abord : le débiteur a pu en changer depuis.
                   COALESCE(NULLIF(LTRIM(RTRIM(s.Nomme)), ''), NULLIF(LTRIM(RTRIM(b.Denomination)), ''), NULLIF({Nom("i")}, ''), NULLIF(LTRIM(RTRIM(b.Designation)), ''), n.Navire) AS Debiteur,
                   COALESCE(NULLIF(LTRIM(RTRIM(cl.Nom)), ''), NULLIF(LTRIM(RTRIM(f.INFDS_NOM_DESTINATAIRE)), ''), s.Destinataire) AS Client,
                   (SELECT STRING_AGG(CONVERT(nvarchar(max), RTRIM(a.ARTUT_LIBELLE)), '|') WITHIN GROUP (ORDER BY a.ARTUT_ID_ARTUT) FROM v2.ARTICLE_UTILISE AS a WHERE a.ARTUT_NUM_DEMANDE = d.NumeroDemande) AS Article,
                   COALESCE((SELECT TOP (1) t.FACTU_NUMERO_FACTURE FROM v2.FACTURE AS t WHERE t.FACTU_NUM_DEMANDE = d.NumeroDemande ORDER BY t.FACTU_NUMERO_FACTURE),
                            (SELECT TOP (1) t.FACTU_NUMERO_FACTURE FROM rcs.Demande AS o JOIN v2.FACTURE AS t ON t.FACTU_NUM_DEMANDE = o.NumeroDemande
                             WHERE o.IdAffaire = NULLIF(d.IdAffaire, 0) ORDER BY t.FACTU_NUMERO_FACTURE)) AS Facture
            FROM ({Selection("= 'ITREU_1_IMP'", borneV2)}) AS s
            LEFT JOIN rcs.DemandeLiee AS d ON d.Id = s.IdDemande
            LEFT JOIN rcs.CommandeEtatSurete AS c ON c.Id = s.Commande
            LEFT JOIN rcs.PartieSureteNommee AS b ON b.Id = c.IdPartieSurete AND c.IdIdentite IS NULL
            LEFT JOIN rcs.Identite AS i ON i.Id = COALESCE(c.IdIdentite, d.IdEntreprise)
            OUTER APPLY (SELECT TOP (1) CONCAT(N'Bateau ', RTRIM(v.Nom), CASE WHEN v.Abrege <> '' THEN CONCAT(N' (', RTRIM(v.Abrege), N')') END) AS Navire FROM rcs.Navire AS v
                         WHERE v.NumeroEnregistrement = c.NumeroNavire AND c.NumeroNavire <> '' ORDER BY v.Id DESC) AS n
            LEFT JOIN fac.ClientNomme AS cl ON cl.Id = d.IdClient
            LEFT JOIN v2.INFO_DESTINATAIRE AS f ON f.INFDS_ID_INFDS = s.Info
            ORDER BY s.Le, s.Cle
            """, ct, Bornes(du, au, borneV2));
        return [.. lues.Select(l =>
        {
            string V(string c) => FluxModelesHtml.Texte(l[c]).Trim();
            var client = V("Client").Replace('|', ' ').Trim();
            return new Etat(V("Cle"), (DateTime)l["Le"]!, l["IdDemande"] as int?, V("NumeroDemande"), V("Facture"), client is "interne" or "<document interne>" ? "Document interne" : client, V("Debiteur"), V("Article"),
                EcritureDocumentsRequi.Ordonner((V("Selection") + "," + V("TypesSurete")).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        })];
    }

    /// <summary>Le type en mots de greffier (« Crédit-bail », et non « C ») ; un type que l'application ne connaît pas garde son code.</summary>
    internal static string Libelle(string type) => TypesInscription.Libelle(type) ?? type;

    // ------------------------------------------------------------------------------------------------------------- LES STATISTIQUES

    /// <summary>Les colonnes d'actes de RIG v2 ; tout autre acte est « DIV ».</summary>
    internal static readonly string[] Actes = ["SSP", "ANT", "JGT", "ORD", "ARR", "DIV"];

    /// <summary>L'état complet, délivré pour toutes les inscriptions : compté une fois, et non sous chaque type.</summary>
    internal const string Complet = "COMPLET";

    /// <summary>Les types que le document imprime, dans l'ordre de RIG v2 ; les autres n'y sont que dans les totaux.</summary>
    internal static readonly string[] DuDocument = ["A", "C", "D", "E", "F", "H", "I", "J", "L", "N", "O", "P", "R", "S", "M", "T", "V", "W", "X", "Y", "G", "K"];

    /// <summary>Un compte par type d'inscription, et son total.</summary>
    internal sealed class Compte() : Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        internal int De(string type) => TryGetValue(type, out var n) ? n : 0;
        internal int Total => Values.Sum();
        internal void Ajouter(string type, int n = 1) => this[type] = De(type) + n;
    }

    internal sealed record Statistiques(DateTime Du, DateTime Au, Compte Inscriptions, Compte UnAnAvant, Compte Mentions, Compte Radiations, Compte RadiationsUnAnAvant,
                                        IReadOnlyDictionary<string, Compte> RadiationsParActe, Compte EtatsDelivres)
    {
        /// <summary>Les types de l'écran : ceux du document, et tout autre qui a un chiffre.</summary>
        internal IEnumerable<string> Types => DuDocument.Concat(new[] { Inscriptions, UnAnAvant, Mentions, Radiations, RadiationsUnAnAvant, EtatsDelivres }.SelectMany(c => c.Keys))
            .Where(t => t != Complet).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>L'évolution de RIG v2 : CInt((n - avant) / avant * 100), arrondi bancaire ; vide s'il manque l'un des deux.</summary>
    internal static string Evolution(int n, int avant) => n == 0 || avant == 0 ? "" : ((int)Math.Round((n - avant) / (double)avant * 100, MidpointRounding.ToEven)).ToString(CultureInfo.InvariantCulture) + "%";

    internal static async Task<Statistiques> StatistiquesAsync(SqlConnection cn, DateTime du, DateTime au, CancellationToken ct, bool borneV2 = false)
    {
        async Task<Compte> Compter(string depuis, string date, DateTime d, DateTime f)
        {
            var c = new Compte();
            foreach (var l in await FluxEditionsRcs.LignesAsync(cn, $"SELECT RTRIM(s.TypeSurete) AS Type, COUNT(*) AS Nb FROM {depuis} WHERE {date} >= @du AND {date} <= @au GROUP BY RTRIM(s.TypeSurete)", ct, ("@du", d.Date), ("@au", f.Date)))
                c.Ajouter(FluxModelesHtml.Texte(l["Type"]), (int)l["Nb"]!);
            return c;
        }
        const string radiees = "rcs.Surete AS s JOIN rcs.FormaliteSurete AS r ON r.IdSurete = s.Id AND r.Nature = N'Radiation'";
        var (avantDu, avantAu) = (du.AddYears(-1), au.AddYears(-1));
        var inscriptions = await Compter("rcs.Surete AS s", "s.DateInscription", du, au);
        var avant = await Compter("rcs.Surete AS s", "s.DateInscription", avantDu, avantAu);
        // Les mentions des inscriptions de la période, quelle que soit la date de la mention (CalculerMentionMarginale).
        var mentions = await Compter("rcs.Surete AS s JOIN rcs.FormaliteSurete AS m ON m.IdSurete = s.Id AND m.Nature = N'Mention'", "s.DateInscription", du, au);
        // Une radiation sur deux actes compte deux fois (CalculerRadiation) ; un an avant, une fois par acte de l'inscription (CalculerEvolutionRadiation).
        var radiations = await Compter($"{radiees} LEFT JOIN rcs.ActeSurete AS a ON a.IdFormalite = r.Id", "r.DateEffet", du, au);
        var radiationsAvant = await Compter($"{radiees} LEFT JOIN rcs.ActeSurete AS a ON a.IdSurete = s.Id", "r.DateEffet", avantDu, avantAu);
        var parActe = Actes.ToDictionary(a => a, _ => new Compte());
        foreach (var l in await FluxEditionsRcs.LignesAsync(cn, $"""
            SELECT RTRIM(s.TypeSurete) AS Type, RTRIM(a.TypeActe) AS Acte, COUNT(*) AS Nb FROM {radiees} JOIN rcs.ActeSurete AS a ON a.IdFormalite = r.Id
            WHERE r.DateEffet >= @du AND r.DateEffet <= @au GROUP BY RTRIM(s.TypeSurete), RTRIM(a.TypeActe)
            """, ct, ("@du", du.Date), ("@au", au.Date)))
            parActe[Actes[..^1].FirstOrDefault(a => a == FluxModelesHtml.Texte(l["Acte"])) ?? "DIV"].Ajouter(FluxModelesHtml.Texte(l["Type"]), (int)l["Nb"]!);

        var etats = new Compte();
        foreach (var l in await FluxEditionsRcs.LignesAsync(cn, $"""
            SELECT s.Cle, s.Ligne, COALESCE(c.TypesSurete, (SELECT STRING_AGG(CONVERT(nvarchar(max), RTRIM(p.X_SLCTN_TYPE)), ',') FROM v2.PRECISER_SELECTION AS p
                                                            WHERE p.X_SLCTN_ID_LGEDT = s.Ligne AND p.X_SLCTN_TYPE <> 'ADRESSE')) AS Types
            FROM ({Selection("LIKE 'ITREU[_]%[_]___'", borneV2)}) AS s LEFT JOIN rcs.CommandeEtatSurete AS c ON c.Id = s.Commande
            """, ct, Bornes(du, au, borneV2)))
        {
            var types = FluxModelesHtml.Texte(l["Types"]).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            // Un ITREU est complet à 14 types hors Y et H (CalculerEtatDelivre), Y et H toujours comptés ; une commande l'est quand elle a toutes les cases.
            var itreu = l["Ligne"] is int;
            var complet = itreu ? types.Count(t => t is not ("Y" or "H")) == 14 : EcritureDocumentsRequi.EstTout(types);
            if (complet) etats.Ajouter(Complet);
            foreach (var t in types.Where(t => !complet || itreu && t is "Y" or "H")) etats.Ajouter(t);
        }
        return new Statistiques(du.Date, au.Date, inscriptions, avant, mentions, radiations, radiationsAvant, parActe, etats);
    }

    // ------------------------------------------------------------------------------------------------------------- LE DOCUMENT DES STATISTIQUES

    internal const string ProcessusStatistiques = "ESTATNANTI", ModeleStatistiques = "LOT1_ESTATNANTI", ParamDebut = "DATEMINNANTI", ParamFin = "DATEMAXNANTI";

    internal static async Task<XmlDocument?> DocumentStatistiquesAsync(SqlConnection cn, MoteurModelesHtml.Edition e, CancellationToken ct)
    {
        static DateTime? Jour(string? s) => DateTime.TryParseExact(s, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        return Jour(e.Parametres.GetValueOrDefault(ParamDebut)) is { } du && Jour(e.Parametres.GetValueOrDefault(ParamFin)) is { } au ? Document(await StatistiquesAsync(cn, du, au, ct), e.IdDemande) : null;
    }

    /// <summary>Les types dont RIG v2 imprime l'évolution des radiations : ni F, ni G, ni K.</summary>
    private static readonly string[] EvolutionDesRadiations = [.. DuDocument.Except(["F", "G", "K"])];

    /// <summary>Le XML d'ESTATNANTI, ses champs dans l'ordre de RIG v2 (demandes d'édition 4450641 et 4450640 de RIG_DEV).
    /// ÉCRIT EN PLUS, où RIG v2 laisse 0 ou vide faute de finir son calcul : l'année d'avant du type J (il l'écrit sous I), le total de l'année d'avant et son évolution (un type que le document
    /// n'imprime pas, Z, l'arrête), le total des états délivrés (au-delà de 32 767, il déborde).</summary>
    internal static XmlDocument Document(Statistiques s, int? demande = null)
    {
        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        static string Date(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var flux = new FluxXml(ProcessusStatistiques);
        var etape = flux.Etape("éditions stats nantissements");
        etape.Operation("Calcul statistiques nantissements").Ult("Séquenceur T", demande is { } d ? N(d) : "").Ult("éditer date min", Date(s.Du)).Ult("éditer date max", Date(s.Au))
            .Ult("Recup ParamEdition", "").Ult("Calcul statistiques nantissements", "");
        var r = etape.Operation("résultat stat nantissements");
        void Radiees(string t, Func<Compte, int> n)
        {
            r.Ult($"Radiation {t}", N(n(s.Radiations)));
            foreach (var acte in Actes[..3]) r.Ult($"{acte} {t}", N(n(s.RadiationsParActe[acte])));
        }
        void AutresActes(string t, Func<Compte, int> n)
        {
            foreach (var acte in Actes[3..]) r.Ult($"{acte} {t}", N(n(s.RadiationsParActe[acte])));
        }
        foreach (var t in DuDocument)
        {
            // G et K, ajoutés après les autres, sont laissés vides quand ils n'ont rien l'année d'avant ; les autres ont 0.
            r.Ult($"Nombre {t}", N(s.Inscriptions.De(t))).Ult($"Evolution {t}", Evolution(s.Inscriptions.De(t), s.UnAnAvant.De(t))).Ult($"Reference {t}", t is "G" or "K" && s.UnAnAvant.De(t) == 0 ? "" : N(s.UnAnAvant.De(t)))
                .Ult($"Mention {t}", N(s.Mentions.De(t)));
            Radiees(t, c => c.De(t));
            r.Ult($"Etat {t}", N(s.EtatsDelivres.De(t)));
            AutresActes(t, c => c.De(t));
        }
        r.Ult("Nombre totale", N(s.Inscriptions.Total)).Ult("Evolution totale", Evolution(s.Inscriptions.Total, s.UnAnAvant.Total)).Ult("Reference totale", N(s.UnAnAvant.Total)).Ult("Mention totale", N(s.Mentions.Total));
        Radiees("totale", c => c.Total);
        AutresActes("totale", c => c.Total);
        r.Ult("Etat complet", N(s.EtatsDelivres.De(Complet))).Ult("Etat totale", N(s.EtatsDelivres.Total));
        foreach (var t in EvolutionDesRadiations) r.Ult($"Evolution RAD {t}", Evolution(s.Radiations.De(t), s.RadiationsUnAnAvant.De(t)));
        r.Ult("Evolution radiation totale", Evolution(s.Radiations.Total, s.RadiationsUnAnAvant.Total));
        return flux.Document;
    }
}

internal static partial class FluxEditionsRcs
{
    /// <summary>ARRME : le registre des réquisitions en matière d'endettement (« RRME » de RIG v2).</summary>
    private static async Task<bool> RegistreRequisitionsAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        if (Date(p, ParamDu) is not { } du || Date(p, ParamAu) is not { } au) return false;
        var etape = flux.Etape("réquisitions endettement", false);
        foreach (var e in await EtatsEndettement.RegistreAsync(cn, du, au, ct))
        {
            var article = e.Descriptif;
            etape.Operation("réquisition").Ult("N° de demande", e.Demande).Ult("numéro de la facture", e.Facture.Length > 0 ? $"Facture n° : {e.Facture}" : "").Ult("date à l'édition", Jour(e.Le))
                .Ult("client", e.Client).Ult("débiteur", e.Debiteur).Ult("article", article.Length == 0 ? "" : string.Join("|", article.Split('|').Select(a => $"- {a}")));
        }
        return true;
    }
}
