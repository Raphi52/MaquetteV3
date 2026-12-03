using System.Data;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB, web/src/ecrans/EcranCommandesWeb.tsx) : les commandes d'états d'endettement, de
/// certificats de non-faillite et de non-opposition reçues par le web, lues dans la base V3 du greffe (v2.COMMANDE_WEB
/// recopiée). LECTURE SEULE (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 20, 27/11/2026, marche du lot 17.
///
/// SOURCE : PAS D'ECRAN RIG v2. La V2 traitait ces commandes depuis les réquisitions (PROC_REQUI, fiche 275) ; l'écran et la
/// table COMMANDE_WEB sont ceux de NéoRIG (D:\RIG-V3, lu sans y toucher), dont la maquette recopie les règles
/// (Metier/TraitementCommandes.cs) :
///   - la liste : la recherche CommandesWebSearch (RIG.Application\Rcs\CommandesWeb\CommandesWebSearch.cs:22-24), triée par
///     DateCommande, sans autre critère à l'ouverture ; une famille hors de FamilleCommandeWeb (2, 5, 11, 12, 13 :
///     RIG.Domain\Rcs\CommandesWeb\FamilleCommandeWeb.cs:12-19) est écartée (CommandeWebRepository.cs:86) ;
///   - l'état (CMDWB_ETAT : A, T, V, R, S -- EtatCommandeWeb.cs:25-40) et l'origine (CMDWB_ORIGINE : SL, IG, MAN --
///     OrigineCommandeWeb.cs:16-28) sont rendus tels quels, le pont les traduit ;
///   - LE FLUX XML de la commande (CMDWB_FLUX, lot 19 du plan « RIG v3 complet », 28/11/2026) : lu comme NéoRIG
///     (<see cref="FluxCommandeWeb"/>, CommandeWebRepository.cs:121-177) -- la dénomination reçue en colonne, sinon celle du flux
///     (:151) ; les types d'inscription commandés traduits par le référentiel TYPE_INSCRIPTION, en UNE requête (TraduireAsync
///     :196-225 : le code reçu est R_TYPEINSCRI_PARIS, un code qui couvre deux types les montre ensemble, un code inconnu reste
///     visible tel quel) ; la livraison, la référence client, les numéros de gestion et d'affaire. Une base sans la colonne
///     CMDWB_FLUX (une table créée par un banc) se lit sans flux ; une base sans TYPE_INSCRIPTION montre les codes reçus.
/// NON LU : l'adresse e-mail du flux -- elle sert l'envoi des documents par courriel (IEnvoiEditionParMail de NéoRIG, un service
/// externe) que la V3 ne fait pas ; l'adresse du débiteur et le sous-type ; les lots d'envoi.
/// LA DEMANDE de la commande (CMDWB_ID_DMND, 1824-creer-commande-web.sql:27) : son numéro et le numéro de gestion qu'elle porte,
/// posé par « Valider » (EcritureCommandesWeb.cs, lot 7 du plan « RIG v3 complet ») -- le dossier auquel la commande validée est
/// rattachée -- et, pour une commande VALIDÉE, les éditions posées dans la file pour cette demande (DEMANDE_EDITION, lot 19 : « Ce
/// qui a été envoyé », comme le Tableau des éditions de RIG v2 les montre). Le rapprochement (chercher le débiteur) est la recherche
/// de « Réquisitions » (LectureEntreprisesRequi.cs), appelée par le pont.
/// </summary>
// fix-ok: pas un correctif a l'aveugle -- lot 19 (plan-f4fb097f), fichier ecrit en plusieurs passes. Cause mesuree : capture
// lot7\commandes-web-8 « Aucun type d'inscription n'a été reçu » alors que le flux CMDWB_FLUX de RIG_DEV en porte (commande 252,
// 60924-UCRID : 28 typePrivilege, lus le 28/11/2026) -- la lecture ne prenait pas la colonne ; une base de banc peut ne pas avoir
// CMDWB_FLUX ni toutes les colonnes de DEMANDE_EDITION (d'ou les sondes de colonnes).
public static class LectureCommandesWeb
{
    /// <summary>Au plus autant de commandes (le plafond des écrans faits main).</summary>
    public const int Plafond = RoutesEcransMain.Plafond;

    private const string Familles = "(2, 5, 11, 12, 13)";

    /// <summary>Ce que la base porte : la colonne du flux, le référentiel des types, l'agent de la demande, le journal des gestes (les
    /// passages de l'automate), le dossier retenu par la demande et sa fiche (son nom). Une base de banc peut n'avoir ni l'un ni
    /// l'autre.</summary>
    private const string Sonde = """
        SELECT COL_LENGTH('v2.COMMANDE_WEB', 'CMDWB_FLUX') AS Flux, OBJECT_ID('v2.TYPE_INSCRIPTION') AS Types,
               COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') AS Agent, OBJECT_ID('soc.Journal') AS Journal,
               CASE WHEN COL_LENGTH('v2.DEMANDE', 'DMND_ID_DSRCS') IS NOT NULL AND OBJECT_ID('rec.DossierRcs') IS NOT NULL
                         AND OBJECT_ID('rec.Entreprise') IS NOT NULL THEN 1 END AS Dossier
        """;

    /// <summary>Le nom du dossier retenu par la demande (DMND_ID_DSRCS, posé par « Valider ») : celui de la recherche du débiteur
    /// (LectureEntreprisesRequi.Nom, la dénomination ou le patronyme et le prénom).</summary>
    private const string JointureDossier = """
        LEFT JOIN rec.DossierRcs AS s ON s.Id = d.DMND_ID_DSRCS
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        """;

    private static string Requete(bool flux, bool agent, bool dossier) => $"""
        SELECT TOP (@plafond) c.CMDWB_ID_CMDWB, c.CMDWB_REFERENCE_COMMANDE, c.CMDWB_NUMERO_SUIVI, c.CMDWB_DATE_COMMANDE, c.CMDWB_FAMILLE,
               c.CMDWB_TYPE_PRODUIT, c.CMDWB_ORIGINE, c.CMDWB_SIREN, c.CMDWB_DENOMINATION, c.CMDWB_NOM_REQUERANT, c.CMDWB_ETAT,
               c.CMDWB_MOTIF, c.CMDWB_DATE_TRAITEMENT, d.DMND_NUM_DEMANDE AS NumeroDemande, d.DMND_NUM_INDICATIF AS DossierDemande,
               c.CMDWB_ID_DMND, {(flux ? "c.CMDWB_FLUX" : "CAST(NULL AS varbinary(max)) AS CMDWB_FLUX")},
               {(agent ? "d.DMND_NOM_UTILISATEUR" : "CAST(NULL AS varchar(255))")} AS ValideePar,
               {(dossier ? LectureEntreprisesRequi.Nom : "CAST(NULL AS varchar(255))")} AS NomDossier, COUNT(*) OVER () AS Total
        FROM v2.COMMANDE_WEB AS c
        LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = c.CMDWB_ID_DMND
        {(dossier ? JointureDossier : "")}
        WHERE c.CMDWB_FAMILLE IN {Familles} AND (@etat IS NULL OR c.CMDWB_ETAT = @etat)
        ORDER BY c.CMDWB_DATE_COMMANDE, c.CMDWB_ID_CMDWB
        """;

    /// <summary>Les éditions de la demande des commandes validées, dans l'ordre où elles ont été posées. Une colonne que la table
    /// d'un banc n'a pas se lit vide (<paramref name="colonnes"/> : celles de la base).</summary>
    private static string RequeteEditions(IReadOnlySet<string> colonnes, bool mails, bool pseudo)
    {
        string C(string nom) => colonnes.Contains(nom) ? $"e.{nom}" : $"NULL AS {nom}";
        // « AUTRES INSCRIPTIONS » : la pseudo-variable est celle de la DEMANDE (EcritureCommandesWeb), seule l'édition de l'état
        // (source CMD_ETAT_END) l'imprime -- la lettre de la même demande ne la porte pas.
        // fix-ok: la lecture des éditions ne relisait pas PSEUDO_VARIABLE (banc CommandesWebCheck rouge, « lecture LOT2_ETAT_END_RSM= » sur ALPHA).
        var autres = pseudo && colonnes.Contains("DMNED_CODE_ENTITE_SOURCE")
            ? "CASE WHEN e.DMNED_CODE_ENTITE_SOURCE = 'CMD_ETAT_END' THEN (SELECT TOP (1) p.PSDVR_VALEUR_VARIABLE FROM v2.PSEUDO_VARIABLE AS p "
              + $"WHERE p.PSDVR_ID_DEMANDE = e.DMNED_ID_DMND AND p.PSDVR_NOM_VARIABLE = '{EnvoisCommandesWeb.AutresInscriptions}') END"
            : "NULL";
        return $"""
            SELECT e.DMNED_ID_DMND, {C("DMNED_LIBELLE_DOCUMENT")}, {C("DMNED_CODE_MAQUETTE")}, {C("DMNED_TYPE_PAPIER")},
                   {C("DMNED_NOMBRE_EXEMPLAIRE")}, {C("DMNED_PHASE_TRAITEMENT")}, {C("DMNED_IMPRIMANTE")}, {C("DMNED_EMAIL_TYPE")},
                   {C("DMNED_ADRESSE_MAIL_DESTINATAIRE")}, {autres} AS AutresInscriptions,
                   {(mails ? "(SELECT COUNT(*) FROM v2.DEMANDE_EDITION_EMAIL AS m WHERE m.DMEEE_ID_DMNED = e.DMNED_ID_DMNED)" : "0")} AS Mails
            FROM v2.DEMANDE_EDITION AS e
            WHERE e.DMNED_ID_DMND IN (SELECT c.CMDWB_ID_DMND FROM v2.COMMANDE_WEB AS c WHERE c.CMDWB_ETAT = 'V' AND c.CMDWB_FAMILLE IN {Familles})
            ORDER BY e.DMNED_ID_DMND, e.DMNED_ID_DMNED
            """;
    }

    /// <summary>Les commandes reçues, au plus <paramref name="plafond"/> ; <paramref name="etat"/> : celles de cet état seulement (l'automate
    /// lit toutes les commandes à traiter, « A », quel que soit l'historique du greffe). Avec elles, le dernier passage de l'automate sur
    /// chacune (AutomateCommandesWeb.LirePassagesAsync), aucun sans journal des gestes.</summary>
    public static async Task<CommandesWebLues> LireAsync(SqlConnection baseGreffe, CancellationToken ct, int plafond = Plafond, string? etat = null)
    {
        bool avecFlux, avecTypes, avecAgent, avecJournal, avecDossier;
        await using (var s = await LectureV2.LireAsync(baseGreffe, Sonde, ct))
        {
            await s.ReadAsync(ct);
            (avecFlux, avecTypes, avecAgent, avecJournal, avecDossier) = (s["Flux"] is not DBNull, s["Types"] is not DBNull,
                                                                          s["Agent"] is not DBNull, s["Journal"] is not DBNull,
                                                                          s["Dossier"] is not DBNull);
        }

        var lues = new List<(CommandeWebLue Ligne, FluxCommandeWeb Flux, int? Demande)>();
        var total = 0;
        await using (var r = await LectureV2.LireAsync(baseGreffe, Requete(avecFlux, avecAgent, avecDossier), ct,
                         new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond },
                         new SqlParameter("@etat", SqlDbType.Char, 1) { Value = (object?)etat ?? DBNull.Value }))
        {
            while (await r.ReadAsync(ct))
            {
                total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
                string T(string c) => FormeLigne.Texte(r, c).Trim();
                var flux = FluxCommandeWeb.Lire(r["CMDWB_FLUX"] as byte[]);
                var denomination = T("CMDWB_DENOMINATION") is { Length: > 0 } recue ? recue : flux.Denomination ?? "";
                lues.Add((new CommandeWebLue(Convert.ToInt32(r["CMDWB_ID_CMDWB"], CultureInfo.InvariantCulture), T("CMDWB_REFERENCE_COMMANDE"),
                    T("CMDWB_NUMERO_SUIVI"), FormeLigne.DateDe(r, "CMDWB_DATE_COMMANDE"), Convert.ToInt32(r["CMDWB_FAMILLE"], CultureInfo.InvariantCulture),
                    T("CMDWB_TYPE_PRODUIT"), T("CMDWB_ORIGINE"), T("CMDWB_SIREN"), denomination, T("CMDWB_NOM_REQUERANT"),
                    T("CMDWB_ETAT"), T("CMDWB_MOTIF"), FormeLigne.DateDe(r, "CMDWB_DATE_TRAITEMENT"), T("NumeroDemande"), T("DossierDemande"),
                    Livraison: [.. flux.Livraison], ReferenceClient: flux.ReferenceClient ?? "", NumeroGestion: flux.NumeroGestion ?? "",
                    NumeroAffaire: flux.NumeroAffaire ?? "", FluxIllisible: flux.Illisible, Email: flux.EmailLivraison ?? "",
                    ValideePar: T("ValideePar"), NomDossier: T("NomDossier")),
                    flux, r["CMDWB_ID_DMND"] is DBNull ? null : Convert.ToInt32(r["CMDWB_ID_DMND"], CultureInfo.InvariantCulture)));
            }
        }

        var referentiel = avecTypes && lues.Any(l => l.Flux.TypesPrivilege.Count > 0) ? await ReferentielAsync(baseGreffe, ct) : [];
        var editions = lues.Any(l => l.Ligne.Etat == "V" && l.Demande is not null)
            ? await EditionsAsync(baseGreffe, ct) : new Dictionary<int, List<EditionCommandeLue>>();
        var lus = lues.Select(l => l.Ligne.Id).ToHashSet();
        PassageAutomateLu[] passages = avecJournal
            ? [.. (await AutomateCommandesWeb.LirePassagesAsync(baseGreffe, ct)).Where(p => lus.Contains(p.Commande))
                  .Select(p => new PassageAutomateLu(p.Commande, p.InstantUtc, p.Reussi, p.Raison, p.Candidats))]
            : [];
        return new CommandesWebLues([.. lues.Select(l => l.Ligne with
        {
            Types = [.. l.Flux.TypesPrivilege.Select(code => Traduire(code, referentiel))],
            Editions = l.Ligne.Etat == "V" && l.Demande is { } d && editions.TryGetValue(d, out var e) ? [.. e] : [],
        })], total, passages);
    }

    /// <summary>Le référentiel TYPE_INSCRIPTION : (code reçu, code RIG, libellé d'écran), une requête.</summary>
    private static async Task<List<(string Paris, string Valeur, string Libelle)>> ReferentielAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        var lignes = new List<(string, string, string)>();
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT R_TYPEINSCRI_PARIS, R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN FROM v2.TYPE_INSCRIPTION WHERE R_TYPEINSCRI_PARIS IS NOT NULL
            """, ct);
        while (await r.ReadAsync(ct))
            lignes.Add((FormeLigne.Texte(r, "R_TYPEINSCRI_PARIS").Trim(), FormeLigne.Texte(r, "R_TYPEINSCRI_VALEUR").Trim(),
                        FormeLigne.Texte(r, "R_TYPEINSCRI_LIBELLE_ECRAN").Trim()));
        return lignes;
    }

    /// <summary>TraduireAsync (CommandeWebRepository.cs:196-225) : un code reçu, ses codes RIG (par valeur) et leur libellé joint
    /// par « / » ; sans équivalent, le code seul.</summary>
    internal static TypeInscriptionLu Traduire(string code, IReadOnlyList<(string Paris, string Valeur, string Libelle)> referentiel)
    {
        var correspondances = referentiel.Where(t => t.Paris == code).OrderBy(t => t.Valeur, StringComparer.Ordinal).ToList();
        return correspondances.Count == 0
            ? new TypeInscriptionLu(code, [], code)
            : new TypeInscriptionLu(code, [.. correspondances.Select(t => t.Valeur)],
                                    string.Join(" / ", correspondances.Select(t => t.Libelle.Length > 0 ? t.Libelle : t.Valeur)));
    }

    /// <summary>Les éditions des demandes des commandes validées, par demande ; aucune sans la file des éditions (une base de banc).</summary>
    private static async Task<Dictionary<int, List<EditionCommandeLue>>> EditionsAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        var parDemande = new Dictionary<int, List<EditionCommandeLue>>();
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var c = await LectureV2.LireAsync(baseGreffe, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('v2.DEMANDE_EDITION')", ct))
            while (await c.ReadAsync(ct)) colonnes.Add(c.GetString(0));
        if (!colonnes.Contains("DMNED_ID_DMND") || !colonnes.Contains("DMNED_ID_DMNED")) return parDemande;
        var mails = await LectureV2.ValeurAsync(baseGreffe, "SELECT CASE WHEN OBJECT_ID('v2.DEMANDE_EDITION_EMAIL') IS NULL THEN 0 ELSE 1 END", ct) is 1;
        var pseudo = await LectureV2.ValeurAsync(baseGreffe, "SELECT CASE WHEN OBJECT_ID('v2.PSEUDO_VARIABLE') IS NULL THEN 0 ELSE 1 END", ct) is 1;
        await using var r = await LectureV2.LireAsync(baseGreffe, RequeteEditions(colonnes, mails, pseudo), ct);
        while (await r.ReadAsync(ct))
        {
            var demande = Convert.ToInt32(r["DMNED_ID_DMND"], CultureInfo.InvariantCulture);
            if (!parDemande.TryGetValue(demande, out var liste)) parDemande[demande] = liste = [];
            liste.Add(new EditionCommandeLue(FormeLigne.Texte(r, "DMNED_LIBELLE_DOCUMENT").Trim(), FormeLigne.Texte(r, "DMNED_CODE_MAQUETTE").Trim(),
                FormeLigne.Texte(r, "DMNED_TYPE_PAPIER").Trim(),
                r["DMNED_NOMBRE_EXEMPLAIRE"] is DBNull ? 1 : Convert.ToInt32(r["DMNED_NOMBRE_EXEMPLAIRE"], CultureInfo.InvariantCulture),
                FormeLigne.Texte(r, "DMNED_PHASE_TRAITEMENT").Trim(), FormeLigne.Texte(r, "DMNED_IMPRIMANTE").Trim(),
                FormeLigne.Texte(r, "DMNED_EMAIL_TYPE").Trim(), FormeLigne.Texte(r, "DMNED_ADRESSE_MAIL_DESTINATAIRE").Trim(),
                Convert.ToInt32(r["Mails"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "AutresInscriptions").Trim()));
        }
        return parDemande;
    }
}

/// <summary>
/// Ce que la V3 lit dans le flux XML d'une commande web (<c>documentParIdentifiantCommande</c>, CMDWB_FLUX) : le FluxCommandeWeb
/// de l'écran de NéoRIG (src\RIG.Infrastructure\Persistence\Repositories\CommandeWebRepository.cs:236-330, ses tests
/// tests\RIG.Infrastructure.Tests\Persistence\FluxCommandeWebTests.cs) ; l'e-mail de la livraison, pour le mail de rejet. Lecture par NOM LOCAL des éléments (le flux
/// porte un espace de noms ou non selon son émetteur) ; un flux absent (saisie au guichet) ou mal formé rend un contenu vide --
/// <see cref="Illisible"/> dit le second, pour que l'écran ne montre pas des champs vides sans dire pourquoi. Pas de DTD.
/// </summary>
internal sealed record FluxCommandeWeb
{
    public string? ReferenceClient { get; init; }

    /// <summary>Les lignes 1 à 4 de la livraison non vides, puis « code postal ville ».</summary>
    public IReadOnlyList<string> Livraison { get; init; } = [];

    /// <summary>Les lignes 1 à 4 de la livraison non vides, sans la ville ; le code postal et la localité (bureauDistributeur) : le
    /// destinataire des éditions (DestinataireLivraison.Depuis de NéoRIG).</summary>
    public IReadOnlyList<string> LignesLivraison { get; init; } = [];
    public string? CodePostalLivraison { get; init; }
    public string? LocaliteLivraison { get; init; }

    public string? NumeroGestion { get; init; }
    public string? NumeroAffaire { get; init; }
    public string? Denomination { get; init; }

    /// <summary>Les codes typePrivilege reçus, sans blancs, sans doublon, dans l'ordre du flux.</summary>
    public IReadOnlyList<string> TypesPrivilege { get; init; } = [];

    // fix-ok: pas un correctif -- lot 1 du plan-d8defb72 ajoute ces quatre champs en trois retouches (proprietes, lecture, element) ;
    // cause de depart mesuree : le flux V3 ne lisait ni le produit, ni le SIREN commande, ni le requerant, ni son adresse electronique.
    // Ce que le mail de rejet à Infogreffe affiche, lu dans le flux comme NotificationRejetCommandeWebRebus.cs:40-51 de NéoRIG (lot 1 du
    // plan « Commandes web : parité complète avec NéoRIG à jour », RejetCommandesWeb.cs) : le produit commandé, le SIREN de l'objet
    // commandé, le requérant (ligne 1 de la livraison) et son adresse électronique (FluxCommandeWeb.cs:41-61 de NéoRIG).
    public string? TypeProduit { get; init; }
    public string? SirenDocument { get; init; }
    public string? NomRequerant { get; init; }
    public string? EmailLivraison { get; init; }

    public bool Illisible { get; init; }

    public static FluxCommandeWeb Lire(byte[]? flux)
    {
        if (flux is null || flux.Length == 0) return new FluxCommandeWeb();
        XDocument document;
        try
        {
            using var lecteur = XmlReader.Create(new MemoryStream(flux), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            document = XDocument.Load(lecteur);
        }
        catch (XmlException)
        {
            return new FluxCommandeWeb { Illisible = true };
        }

        var livraison = Premier(document, "coordonneesLivraison");
        var identifiant = Premier(document, "identifiantDocument");
        var (codePostal, localite) = (Texte(livraison, "codePostal"), Texte(livraison, "bureauDistributeur"));
        var derniere = string.Join(" ", new[] { codePostal, localite }.Where(m => !string.IsNullOrWhiteSpace(m)));
        string[] lignes =
        [
            .. new[] { Texte(livraison, "adresseLigne1"), Texte(livraison, "adresseLigne2"), Texte(livraison, "adresseLigne3"),
                       Texte(livraison, "adresseLigne4") }.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!),
        ];
        return new FluxCommandeWeb
        {
            ReferenceClient = Texte(document.Root, "referenceClient"),
            Livraison = derniere.Length > 0 ? [.. lignes, derniere] : lignes,
            LignesLivraison = lignes,
            CodePostalLivraison = codePostal,
            LocaliteLivraison = localite,
            NumeroGestion = Texte(document.Root, "numeroGestion"),
            NumeroAffaire = Texte(document.Root, "numeroAffaire"),
            Denomination = Texte(document.Root, "nomDenoRequisition"),
            TypeProduit = Texte(identifiant, "typeDeProduit"),
            SirenDocument = Texte(identifiant, "siren"),
            NomRequerant = Texte(livraison, "adresseLigne1"),
            EmailLivraison = Texte(livraison, "adresseEmail"),
            TypesPrivilege =
            [
                .. document.Descendants().Where(e => e.Name.LocalName == "typePrivilege").Select(e => e.Value.Trim())
                    .Where(v => v.Length > 0).Distinct(StringComparer.Ordinal),
            ],
        };
    }

    private static XElement? Premier(XContainer? parent, string nom) => parent?.Descendants().FirstOrDefault(e => e.Name.LocalName == nom);

    private static string? Texte(XContainer? parent, string nom)
    {
        var valeur = Premier(parent, nom)?.Value;
        return string.IsNullOrWhiteSpace(valeur) ? null : valeur.Trim();
    }
}
