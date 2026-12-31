using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Actes web non transmis » (PROC_ACTREJ_CMD_WEB) : « Annuler » la commande web de l'acte choisi, et « Afficher le détail de la
/// commande ». Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurActesWebNonTransmis.cs (Id = l'acte déposé). Plan « RIG v3 100 %
/// fonctionnel », lot 16, 27/11/2026 ; le détail : lot 6 du plan-0b5d53ce, 03/12/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_ACTREJ_CMD_WEB\PROC_ACTREJ_CMD_WEB\RESULTAT\OPE_RESULTATS.cs,
/// _tsmiAnnuler_Click (l. 84-117), l'entrée « Annuler » du menu de la ligne (OPE_RESULTATS.Designer.cs:154) :
///   1. le flux de la commande web (FluxEntrant, dans la base EDI du greffe : RigGreffe.CodeGreffeBaseEdi) passe à l'état Annulé (0), avec
///      le motif « Motif d'annulation : Annulé par <compte> le <date> » (l. 88-98) ;
///   2. l'acte quitte la commande : « update ACTE_DEPOSE SET ACTDP_CMDWEB_FLUX_ID = null » (l. 101-106), et la liste le perd (le lecteur
///      ne garde que les actes d'une commande web).
/// CE QUE LA V3 ÉCRIT : le 2, dans la base du greffe. Le 1, si c'est elle qui a reçu la commande (edi.FluxEntrant, base commune) : le flux
/// passe à Annulé et le refus est préparé pour Infogreffe (Release/2026.6.6, _isRefusInfogreffeActif = true ; AnnulationCommandeInfogreffe).
/// Une commande reçue par RIG v2 est dans sa base EDI, que la V3 n'atteint pas : seule la ligne du greffe change, et le message le dit.
/// « Afficher le détail de la commande... » (OPE_RESULTATS.Designer.cs:142 ; _tsmiDisplayInfoCommande_Click l. 118-121 et le double-clic
/// _dgvActs_CellDoubleClick l. 130-135, tous deux _DisplayInfosCommande l. 200-246) : LECTURE SEULE. Le XML du flux (FLUENT_FLUX lu par
/// FluxEntrant.GetXmlFonctionnel, Edi\DLL\EdiTools\FluxEntrant.cs:265-270 : UTF-8) est une commande « documentParIdentifiantCommande »
/// (EdiClassXSD\EdiCmdWeb\cowe_demande_commande_extention.cs:42-59, écrite par CmdWebEdiEntrant.cs:108-121) ; la V2 en montre la
/// référence de la commande web, l'identification du client, son e-mail et l'adresse de livraison (lignes 1 à 4, puis code postal,
/// bureau distributeur et pays). La V3 lit ce XML dans la base des échanges du serveur (réglage Recopie:BaseEchanges, celle de
/// l'historique : ModuleHistorique.cs), sans y écrire (intention ReadOnly, LectureV2), par l'identifiant du flux seul comme
/// FluxEntrant.GetFluxEntrant(idFlux) (FluxEntrant.cs:57-70), et rend ces quatre informations dans le message, aux libellés de la V2.
/// Le journal des gestes en garde la lecture (« a ouvert », comme « Vérifier » d'EcrivainsImpression.cs).
/// CONTRÔLES, avant toute écriture :
///   1. exactement UN acte coché : la V2 ne fait rien sans une seule ligne choisie (« if (_dgvActs.SelectedRows.Count != 1) return; »,
///      l. 85 ; son menu ne s'ouvre pas sur plusieurs lignes, _OpenContextMenu l. 57-58). Message sans source V2 (elle ne dit rien) ;
///   2. l'acte existe et attend encore sa commande web : flux posé, pas encore dans la GED (le filtre de la liste, _SqlBase de
///      PROC_ACTREJ_CMD_WEB.cs:36-48). Message sans source V2 : elle n'agit que sur les lignes de sa grille ;
///   3. (détail) la base des échanges est réglée, répond, porte le flux (« Le flux entrant {0} n'existe pas dans {1} », l. 94, le
///      message de la V2 pour le même flux absent) et son XML est une commande web ; la V2 ne montre rien d'un flux absent (l. 205) et
///      dit « Une erreur s'est produite » d'un XML illisible (l. 242) : la V3 nomme la cause.
/// « Envoyer au VGED » (_tsmiSendToVged_Click, l. 62-80 ; le menu de la ligne, OPE_RESULTATS.Designer.cs) : la V2 ouvre le processus VGED
/// sur le DÉPÔT de l'acte (DepotRcs.GetDepotRcs, clic dans la colonne du dépôt, l. 65-70) ou sur son DOSSIER (DossierRCS.GetDossierRCS,
/// ailleurs, l. 72-77), pour y ranger l'acte ; rien n'est écrit. La V3 ouvre l'onglet « Dossier RCS » (PROC_VDOSSIER, l'écran de la GED
/// du dossier : LecteurDossierRcs.cs, ses « Documents » -- les actes et bilans de chaque dépôt) sur la FICHE du dossier du dépôt (« D-<id> »),
/// lue sans recherche comme la V2 ouvre l'objet (ResultatGeste.Ouvrir, lot 19 du plan-0b5d53ce, 04/12/2026). Contrôles 1 et 2 comme
/// « Annuler » (la V2 : une seule ligne choisie, l. 63 ; une ligne de sa grille), et 3. le dépôt a son dossier : la grille de la V2 n'en
/// montre pas d'autre (_SqlBase, JOIN DOSSIER_RCS, comme le lecteur) ; sinon la ligne passe en rouge. « Copier » copie une cellule : un geste
/// de la liste, pas de l'écrivain.
/// Traces : famille « dossier », l'acte en mots, l'id du dossier ; « a modifie » et le flux de commande avant et après (Annuler),
/// « a ouvert » et la commande lue (détail), « a ouvert » et le dossier ouvert (Envoyer au VGED).
/// </summary>
// fix-ok: lot 19 (plan-0b5d53ce) -- 1re passe : le descripteur n'offrait pas « Envoyer au VGED » et le socle n'ouvrait aucun ecran apres un
// geste ; 2e passe (04/12/2026, cause mesuree par mon serveur sur la copie de dev) : l'ouverture CHERCHAIT le depot dans « Dossier RCS »,
// recherche rendue en 500 apres 120 s (delai SQL, erreur -2) quand la fiche « D-100 » se lit en 0,09 s : l'onglet montrait les exemples.
internal sealed class EcrivainActesWebNonTransmis : IEcrivainEcran, IEcrivainRegle
{
    public string Procedure => "PROC_ACTREJ_CMD_WEB";
    public string Ecran => "Actes web non transmis";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur, au mot près : le menu de la ligne (OPE_RESULTATS.Designer.cs:154 et :142, sans ses points).</summary>
    internal const string Annuler = "Annuler", Detail = "Afficher le détail de la commande", EnvoyerVged = "Envoyer au VGED";

    /// <summary>L'écran de la GED d'un dossier dans la V3 (Pont/EcransGeneres/Trouver.cs, LecteurDossierRcs.cs).</summary>
    internal const string EcranGed = "PROC_VDOSSIER";

    internal const string UneSeule = "« Annuler » ne vise qu'une commande à la fois : cochez un seul acte, comme RIG v2 (une seule ligne choisie).";

    internal const string UnSeulVged = "« Envoyer au VGED » n'ouvre la GED que d'un acte à la fois : cochez un seul acte, comme RIG v2 (une seule ligne choisie).";

    internal const string UnSeulDetail =
        "« Afficher le détail de la commande » ne vise qu'une commande à la fois : cochez un seul acte, comme RIG v2 (une seule ligne choisie).";

    internal const string SansBaseEchanges =
        "Détail de la commande non lu : la base des échanges n'est pas réglée sur ce serveur (Recopie:BaseEchanges).";

    /// <summary>La chaîne de la base des échanges (ModuleHistorique.ReglageEchanges), donnée au démarrage ; null : non réglée.</summary>
    private string? _baseEchanges;

    /// <summary>La base commune (edi.FluxEntrant : les commandes que la V3 reçoit) et les réglages d'Infogreffe ; null : non réglés.</summary>
    private BaseRig? _commune;
    private Func<ReglagesInfogreffe>? _reglages;

    public void Regler(IConfiguration configuration)
    {
        _baseEchanges = configuration[ModuleHistorique.ReglageEchanges];
        _commune = new BaseRig(configuration.GetConnectionString(BaseRig.NomConnexion));
        _reglages = () => ReceptionCommandesInfogreffe.ReglagesDe(configuration);
    }

    private sealed record Acte(int Id, int Flux, string Depot, string Numero, int? IdDossier)
    {
        public string Objet => $"l'acte déposé {Id} du dépôt {Depot}{(Numero.Length > 0 ? $" ({FormeLigne.NumeroGestion(Numero)})" : "")}";
        public string IdTrace => (IdDossier ?? Id).ToString(CultureInfo.InvariantCulture);
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (Annuler or Detail or EnvoyerVged)) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        // 1. Une seule ligne.
        if (ids.Length != 1) return IssueGeste.Refuser(nom switch { Annuler => UneSeule, EnvoyerVged => UnSeulVged, _ => UnSeulDetail });
        // 2. L'acte, encore en attente de sa commande web (verrouillé pour l'annuler, lu seulement pour son détail ou sa GED).
        if (!int.TryParse(ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || await LireAsync(geste, n, nom == Annuler, ct) is not { } a)
            return IssueGeste.Refuser($"L'acte {ids[0]} n'attend plus de commande web : il est déjà rangé dans la GED, ou sa commande est annulée.");
        if (nom == Detail) return await DetailAsync(a, ct);
        if (nom == EnvoyerVged) return Vged(a);

        // _tsmiAnnuler_Click : l'acte quitte la commande, puis le flux et le refus -- la base commune n'est validee que si l'acte a pu l'etre.
        await geste.EcrireAsync("UPDATE rcs.ActeDepose SET IdFluxCommandeWeb = NULL WHERE Id = @id", ct, new SqlParameter("@id", a.Id));
        var flux = a.Flux.ToString(CultureInfo.InvariantCulture);
        var annule = await AnnulerFluxAsync(geste, a, ct);
        if (annule.Erreur is { } erreur) return IssueGeste.Refuser($"Commande non annulée : {erreur}");
        if (annule.Trouve)
            return IssueGeste.Ecrit(
                $"Commande web de l'acte du dépôt {a.Depot} annulée : l'acte quitte la liste. " + (annule.Refus ? "Le refus est prêt à partir à Infogreffe." : "Aucun refus à envoyer : cette commande n'attend pas de réponse."),
                [a.Id.ToString(CultureInfo.InvariantCulture)],
                new TraceGeste("dossier", a.Objet, a.IdTrace, "a modifie", new Dictionary<string, string> { ["Commande web (flux)"] = flux },
                    new Dictionary<string, string> { ["Commande web (flux)"] = annule.Refus ? "(aucune : commande annulée, refus préparé pour Infogreffe)" : "(aucune : commande annulée, sans réponse attendue)" }));
        return IssueGeste.Ecrit(
            $"Commande web de l'acte du dépôt {a.Depot} annulée : l'acte quitte la liste. Le flux EDI n° {a.Flux.ToString(CultureInfo.InvariantCulture)} " +
            "(base EDI du greffe, hors de la V3) n'est pas annulé d'ici, ni le refus de la commande envoyé à Infogreffe.",
            [a.Id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("dossier", a.Objet, a.IdTrace, "a modifie",
                new Dictionary<string, string> { ["Commande web (flux)"] = a.Flux.ToString(CultureInfo.InvariantCulture) },
                new Dictionary<string, string> { ["Commande web (flux)"] = "(aucune : commande annulée ; flux EDI non annulé, hors V3)" }));
    }

    /// <summary>AnnulerCommande de RIG v2, sur le flux que la V3 a reçu ; une commande reçue par RIG v2 n'est pas dans la base commune.</summary>
    private async Task<BilanAnnulationInfogreffe> AnnulerFluxAsync(GesteEnCours geste, Acte a, CancellationToken ct)
    {
        if (_commune?.Connexion is null || _reglages is null || geste.Demande.Verifier || await BodaccV2.CodeGreffeAsync(geste, ct) is not { Length: > 0 } greffe)
            return new BilanAnnulationInfogreffe(false, false);
        await using var commune = await _commune.OuvrirAsync(ct);
        return await AnnulationCommandeInfogreffe.AnnulerAsync(commune, greffe, a.Flux, _reglages,
            $"Motif d'annulation : Annulé par {geste.Agent.CompteWindows} le {geste.Maintenant.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}", geste.Maintenant, ct);
    }

    /// <summary>_tsmiSendToVged_Click (OPE_RESULTATS.cs:62-80) : la GED du dépôt de <paramref name="a"/> s'ouvre dans l'onglet « Dossier RCS »,
    /// sur la fiche de son dossier (contrôle 3 de l'en-tête) ; rien n'est écrit hors du journal des gestes.</summary>
    private static IssueGeste Vged(Acte a)
    {
        var id = a.Id.ToString(CultureInfo.InvariantCulture);
        if (a.IdDossier is not { } idDossier)
            return IssueGeste.Refuser(IssueGeste.Ligne(id,
                $"Le dépôt {a.Depot} de l'acte {id} n'est rattaché à aucun dossier RCS : RIG v2 ne le montre pas dans cette liste, aucune GED n'est ouverte."));
        var dossier = FormeLigne.NumeroGestion(a.Numero);
        return IssueGeste.OuvrirEcran($"GED du dépôt {a.Depot} ouverte dans l'onglet « Dossier RCS », sur le dossier {dossier} : rangez-y l'acte.", [id],
            new OuvertureEcran(EcranGed, LecteurDossierRcs.GroupeDossier, $"D-{idDossier.ToString(CultureInfo.InvariantCulture)}", $"Dossier {dossier}"),
            new TraceGeste("dossier", $"la GED de {a.Objet}", a.IdTrace, "a ouvert", null,
                new Dictionary<string, string> { ["Écran ouvert"] = "Dossier RCS", ["Dossier"] = dossier }));
    }

    /// <summary>_DisplayInfosCommande (OPE_RESULTATS.cs:200-246) : le XML du flux de <paramref name="a"/>, lu dans la base des échanges
    /// (contrôle 3 de l'en-tête), rendu aux libellés de la V2 ; rien n'est écrit hors du journal des gestes.</summary>
    private async Task<IssueGeste> DetailAsync(Acte a, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_baseEchanges)) return IssueGeste.Refuser(SansBaseEchanges);
        var flux = a.Flux.ToString(CultureInfo.InvariantCulture);
        byte[]? xml;
        try
        {
            await using var cn = new SqlConnection(new SqlConnectionStringBuilder(_baseEchanges) { ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString);
            await cn.OpenAsync(ct);
            await using var r = await LectureV2.LireAsync(cn, "SELECT f.FLUENT_FLUX FROM dbo.FLUX_ENTRANT AS f WHERE f.FLUENT_ID_FLUENT = @id", ct,
                new SqlParameter("@id", a.Flux));
            if (!await r.ReadAsync(ct))
                return IssueGeste.Refuser($"Le flux entrant {flux} n'existe pas dans la base des échanges : la commande de l'acte du dépôt {a.Depot} ne se lit pas.");
            xml = r.IsDBNull(0) ? null : (byte[])r[0];
        }
        catch (SqlException e)
        {
            return IssueGeste.Refuser($"Détail de la commande non lu : la base des échanges ne répond pas ({e.Number.ToString(CultureInfo.InvariantCulture)}).");
        }
        CommandeWeb? c;
        try { c = CommandeWeb.Lire(xml); }
        catch (XmlException e) { return IssueGeste.Refuser($"La commande du flux entrant {flux} ne se lit pas : son XML est illisible ({e.Message})."); }
        if (c is null)
            return IssueGeste.Refuser($"La commande du flux entrant {flux} ne se lit pas : son XML n'est pas une commande web (documentParIdentifiantCommande).");
        return IssueGeste.Ecrit($"Détails de la commande (flux n° {flux}) — {c.Texte}",
            [a.Id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("dossier", $"la commande web de {a.Objet}", a.IdTrace, "a ouvert", null,
                new Dictionary<string, string> { ["Commande web (flux)"] = flux, ["Référence commande web"] = c.Reference }));
    }

    /// <summary>L'acte <paramref name="id"/> s'il attend encore sa commande web (le filtre du lecteur) ; verrouillé pour un geste qui
    /// l'écrit (<paramref name="verrou"/>).</summary>
    private static async Task<Acte?> LireAsync(GesteEnCours geste, int id, bool verrou, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT ad.Id AS ACTDP_ID_ACDPS, ad.IdFluxCommandeWeb AS ACTDP_CMDWEB_FLUX_ID, p.NumeroDepot AS DPTRC_NUM_DEPOT, s.NumeroGestion, s.Id AS IdDossier
            FROM rcs.ActeDepose AS ad{(verrou ? " WITH (UPDLOCK)" : "")}
            JOIN rcs.Depot AS p ON p.Id = ad.IdDepot
            OUTER APPLY (SELECT TOP (1) d.Id, d.NumeroGestion FROM rcs.Action AS a JOIN rcs.Dossier AS d ON d.Id = a.IdDossier
                         WHERE a.IdDepot = p.Id ORDER BY a.Id) AS s
            WHERE ad.Id = @id AND ad.IdFluxCommandeWeb IS NOT NULL AND ad.GuidDocument IS NULL
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Acte(id, Convert.ToInt32(r["ACTDP_CMDWEB_FLUX_ID"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "DPTRC_NUM_DEPOT"),
            FormeLigne.Texte(r, "NumeroGestion"), r["IdDossier"] is int d ? d : null);
    }

    /// <summary>
    /// Ce que _DisplayInfosCommande montre d'une commande web « documentParIdentifiantCommande » (cowe_demande_commande.cs : racine sans
    /// espace de noms, identifiantCommande/referenceCommande, identificationClient, coordonneesLivraison/adresseLigne1-4, codePostal,
    /// bureauDistributeur, codePays, adresseEmail). Une balise absente se lit vide (la V2 la désérialise à null).
    /// </summary>
    internal sealed record CommandeWeb(string Reference, string Client, string Courriel, IReadOnlyList<string> Adresse)
    {
        /// <summary>« Référence commande web : … ; Identification client : … ; E-mail : … ; Adresse livraison : … », les libellés de la V2
        /// (l. 235-238), sur une ligne : l'adresse ligne par ligne, séparée par des virgules, le code postal, la ville et le pays ensemble.</summary>
        public string Texte => $"Référence commande web : {Reference} ; Identification client : {Client} ; E-mail : {Courriel} ; " +
                               $"Adresse livraison : {string.Join(", ", Adresse)}.";

        /// <summary>La commande du XML <paramref name="xml"/> (UTF-8, GetXmlFonctionnel) ; null si ce n'en est pas une. Lève XmlException si
        /// le XML est illisible. Aucune DTD ni ressource externe n'est suivie.</summary>
        public static CommandeWeb? Lire(byte[]? xml)
        {
            if (xml is null || xml.Length == 0) return null;
            using var lecteur = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var racine = XDocument.Load(lecteur).Root;
            if (racine?.Name.LocalName != "documentParIdentifiantCommande") return null;
            var livraison = Enfant(racine, "coordonneesLivraison");
            var adresse = new[] { "adresseLigne1", "adresseLigne2", "adresseLigne3", "adresseLigne4" }.Select(l => Valeur(livraison, l)).Where(l => l.Length > 0).ToList();
            // Code postal / ville (l. 222-234) : code postal, bureau distributeur et pays, séparés d'un blanc.
            var cpVille = string.Join(" ", new[] { "codePostal", "bureauDistributeur", "codePays" }.Select(l => Valeur(livraison, l)).Where(l => l.Length > 0));
            if (cpVille.Length > 0) adresse.Add(cpVille);
            return new CommandeWeb(Valeur(Enfant(racine, "identifiantCommande"), "referenceCommande"), Valeur(racine, "identificationClient"),
                                   Valeur(livraison, "adresseEmail"), adresse);
        }

        private static XElement? Enfant(XElement? parent, string nom) => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == nom);

        private static string Valeur(XElement? parent, string nom) => Enfant(parent, nom)?.Value.Trim() ?? "";
    }
}
