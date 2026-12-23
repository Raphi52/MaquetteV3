using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>Une pièce commandée, prête à afficher : son rang dans la commande, son format quand c'est un bilan (BC, BM, BS).</summary>
public sealed record PieceCommandeeVue(int Rang, string Libelle, int Quantite, string? Format);

/// <summary>Un acte du dossier que l'agent peut commander ; <paramref name="Refus"/> : pourquoi il ne se commande pas.</summary>
public sealed record PieceProposeeVue(int Rang, string Depot, string Libelle, string? Refus);

/// <summary>« Commande d'actes et de bilans » (frmCmdDAS.cs) : les actes puis les bilans du dossier, et les dates d'un certificat de non-dépôt.</summary>
public sealed record ChoixPiecesVue(PieceProposeeVue[] Pieces, string? Message, string Cloture, string Courrier);

/// <summary>Une décision ou un navire à commander ; <paramref name="Refus"/> : pourquoi il ne se choisit pas.</summary>
public sealed record LigneHorsDossier(int Rang, string Titre, string Detail, string? Refus);

/// <summary>Le volet « Décisions » ou « Navires » : le texte cherché (un n° de rôle ; un nom ou un n° d'enregistrement) et ce que la base rend.</summary>
public sealed record HorsDossierVue(string Genre, string Texte, string? Message, LigneHorsDossier[] Lignes);

/// <summary>
/// Les réquisitions qui ne sont pas des documents du dossier (lot 22 du plan-9ec7f16d, 23/12/2026) : ses actes déposés, ses certificats de dépôt,
/// les décisions d'une affaire et les navires. Les listes viennent de Serveur/Socle/EcransMain/PiecesRequi.cs, qui dit ses sources ; ce que l'agent
/// choisit est une ligne de la commande, gardée avec le panier. Une décision est une société d'identifiant « J123 », un navire « B&lt;n°&gt; ».
/// </summary>
public sealed partial class SessionRequisitions
{
    private const string Decisions = "decisions", Navires = "navires";

    private PieceRequiLue[] PiecesLues = [];
    private string? PiecesDe, MessagePieces;
    private string Cloture = "", Courrier = "";

    private string? TexteHorsDossier, MessageHorsDossier;
    private EntrepriseRequi[] HorsDossier = [];
    private Dictionary<string, string> RefusHorsDossier = [];

    private static bool EstDecision(EntrepriseRequi e) => e.Id.StartsWith('J');
    private static bool EstNavire(EntrepriseRequi e) => e.Id.StartsWith('B');

    /// <summary>Les gestes qui lisent la base ; faux pour tout autre.</summary>
    internal async Task<bool> PiecesAsync(ClientServeur? serveur, string? greffe, string geste, JsonElement valeur)
    {
        switch (geste)
        {
            case "OuvrirPieces": await LirePiecesAsync(serveur, greffe); return true;
            case "ChercherHorsDossier": await ChercherHorsDossierAsync(serveur, greffe); return true;
            default: return false;
        }
    }

    private async Task LirePiecesAsync(ClientServeur? serveur, string? greffe)
    {
        if (CommandeEnCours is not { } c || IdEnBase(c.Societe) is not { } id) return;
        (PiecesDe, PiecesLues, MessagePieces) = (c.Societe.Id, [], null);
        Courrier = EnDate(c.Jour);
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les actes déposés", (s, g) =>
            s.EnvoyerAsync<PiecesRequiDemandees, PiecesRequiLues>(RoutesEcransMain.Pour(RoutesPiecesRequi.Pieces, g), new PiecesRequiDemandees(c.Societe.NonInscrit, id)));
        PiecesLues = lu.Valeur?.Pieces ?? [];
        MessagePieces = lu.Mode == LectureEcransMain.Demo ? "Les actes déposés se lisent dans la base du greffe." : lu.Valeur is null ? lu.Message
            : PiecesLues.Length == 0 ? "Aucun acte ni bilan déposé pour ce dossier." : null;
    }

    private async Task ChercherHorsDossierAsync(ClientServeur? serveur, string? greffe)
    {
        var texte = (TexteHorsDossier ?? "").Trim();
        (HorsDossier, RefusHorsDossier) = ([], []);
        MessageHorsDossier = texte.Length > 0 ? null : Volet == Decisions ? "Saisissez le n° de rôle de l'affaire." : "Saisissez le nom ou le n° d'enregistrement du navire.";
        if (texte.Length == 0) return;
        if (Volet == Decisions)
        {
            var (affaire, message) = await LireDecisionsAsync(serveur, greffe, texte);
            HorsDossier = [.. (affaire?.Decisions ?? []).Select(d => Decision(affaire!, d))];
            RefusHorsDossier = (affaire?.Decisions ?? []).Where(d => d.Refus is not null).ToDictionary(d => "J" + Nombre(d.Id), d => d.Refus!);
            MessageHorsDossier = message ?? (affaire!.NumeroRole.Length == 0 ? "N° d'instance introuvable." : HorsDossier.Length == 0 ? $"L'affaire {affaire.NumeroRole} n'a pas de décision." : null);
        }
        else
        {
            (HorsDossier, MessageHorsDossier) = await LireNaviresAsync(serveur, greffe, texte);
            if (MessageHorsDossier is null && HorsDossier.Length == 0) MessageHorsDossier = "Aucun navire ne correspond.";
        }
    }

    private static string Nombre(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static async Task<(DecisionsRequiLues? Affaire, string? Message)> LireDecisionsAsync(ClientServeur? serveur, string? greffe, string role)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les décisions", (s, g) =>
            s.EnvoyerAsync<DecisionsRequiDemandees, DecisionsRequiLues>(RoutesEcransMain.Pour(RoutesPiecesRequi.Decisions, g), new DecisionsRequiDemandees(role)));
        return (lu.Valeur, lu.Valeur is null ? lu.Message ?? "Les décisions se lisent dans la base du greffe." : null);
    }

    private static async Task<(EntrepriseRequi[] Navires, string? Message)> LireNaviresAsync(ClientServeur? serveur, string? greffe, string texte)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les navires", (s, g) =>
            s.EnvoyerAsync<NaviresRequiDemandes, NaviresRequiLus>(RoutesEcransMain.Pour(RoutesPiecesRequi.Navires, g), new NaviresRequiDemandes(texte)));
        return ([.. (lu.Valeur?.Navires ?? []).Select(n => HorsRegistre("B" + n.Numero, n.Numero, n.Nom, "N° d'enregistrement " + n.Numero, "Navire"))],
                lu.Valeur is null ? lu.Message ?? "Les navires se lisent dans la base du greffe." : null);
    }

    private static EntrepriseRequi Decision(DecisionsRequiLues affaire, DecisionRequiLue d)
        => HorsRegistre("J" + Nombre(d.Id), affaire.NumeroRole, affaire.Nom, $"{d.Type} du {d.Date}" + (d.Repertoire.Length > 0 ? $" - répertoire {d.Repertoire}" : ""), "Décision");

    /// <summary>« Non inscrit » interdit le Kbis ; une décision et un navire n'en ont pas.</summary>
    private static EntrepriseRequi HorsRegistre(string id, string gestion, string nom, string detail, string type)
        => new(id, "", gestion, nom, type, detail, type, NonInscrit: true, 0, Radie: false, ProcedureCollective: false, "", "", "", "");

    /// <summary>La décision ou le navire d'une commande gardée, relu ; null s'il n'est plus dans la base ou ne se commande plus.</summary>
    private static async Task<(EntrepriseRequi? Societe, string? Panne)> RetrouverHorsDossierAsync(ClientServeur serveur, string greffe, CommandeGardeeRequi garde)
    {
        if (garde.Id.StartsWith('B'))
        {
            var (navires, panne) = await LireNaviresAsync(serveur, greffe, garde.Id[1..]);
            return (navires.FirstOrDefault(n => n.Id == garde.Id), panne);
        }
        var (affaire, motif) = await LireDecisionsAsync(serveur, greffe, garde.Gestion ?? "");
        return (affaire?.Decisions.FirstOrDefault(d => "J" + Nombre(d.Id) == garde.Id && d.Refus is null) is { } d ? Decision(affaire, d) : null, motif);
    }

    /// <summary>Les gestes sans lecture ; faux pour tout autre.</summary>
    private bool AgirSurLesPieces(string geste, JsonElement valeur)
    {
        switch (geste)
        {
            case "OuvrirHorsDossier":
                Volet = Texte(valeur) == Navires ? Navires : Decisions;
                (TexteHorsDossier, MessageHorsDossier, HorsDossier, RefusHorsDossier) = ("", null, [], []);
                return true;
            case "TexteHorsDossier": TexteHorsDossier = Texte(valeur); return true;
            case "AjouterHorsDossier":
                var choisi = HorsDossier[valeur.GetInt32()];
                if (RefusHorsDossier.TryGetValue(choisi.Id, out var refus)) { MessageHorsDossier = refus; return true; }
                // Une décision, un navire : sa propre commande, un exemplaire (AjouterCommandeDJ, frmRechLET.cs:3738 ; AjouterCommandeNavire, :4953).
                ForcerNouvelleCommande = true;
                AjouterAuPanier(choisi);
                if (EstDecision(choisi)) CommandeEnCours!.NbDjCopie = 1;
                else CommandeEnCours!.NbNavire = 1;
                return true;
            case "FermerPieces": PiecesDe = null; return true;
            case "AjouterPiece": AjouterPiece(PiecesLues[valeur.GetInt32()]); return true;
            // « Derniers comptes » et « Derniers statuts » (btnLastDCA_Click, btnLastStatut_Click).
            case "DerniersComptes":
                if (PiecesLues.FirstOrDefault(p => p.Bilan) is { } dernier)
                    foreach (var p in PiecesLues.Where(p => p.Bilan && p.Depot == dernier.Depot && p.Refus is null)) AjouterPiece(p);
                return true;
            case "DerniersStatuts":
                if (PiecesLues.FirstOrDefault(p => !p.Bilan && p.Refus is null && p.Libelle.Contains("statut", StringComparison.OrdinalIgnoreCase)) is { } statuts) AjouterPiece(statuts);
                else MessagePieces = "Aucun statut à copier dans ce dossier.";
                return true;
            case "RetirerPiece": CommandeEnCours?.Pieces.RemoveAt(valeur.GetInt32()); return true;
            case "QuantitePiece":
                if (CommandeEnCours is { } c && int.TryParse(Texte(valeur, "valeur"), out var quantite) && quantite > 0) c.Pieces[valeur.GetProperty("rang").GetInt32()].Quantite = quantite;
                return true;
            case "FormatPiece": if (CommandeEnCours is { } b) b.Pieces[valeur.GetProperty("rang").GetInt32()].Format = Texte(valeur, "valeur"); return true;
            case "DateNonDepot": if (Texte(valeur, "champ") == "Courrier") Courrier = Texte(valeur, "valeur"); else Cloture = Texte(valeur, "valeur"); return true;
            case "AjouterNonDepot": AjouterNonDepot(); return true;
            default: return false;
        }
    }

    private void AjouterPiece(PieceRequiLue p)
    {
        MessagePieces = p.Refus;
        if (p.Refus is not null || CommandeEnCours is not { } c) return;
        if (c.Pieces.FirstOrDefault(x => x.Type == p.Type && x.Acte == p.Id) is { } deja) deja.Quantite++;
        else c.Pieces.Add(new PieceRequi { Type = p.Type, Acte = p.Id, Libelle = $"{p.Libelle} ({p.Depot})", Bilan = p.Bilan });
    }

    /// <summary>frmCmdDAS.cs, btnNonDCA_Click : une seconde clôture s'ajoute au certificat déjà commandé.</summary>
    private void AjouterNonDepot()
    {
        if (CommandeEnCours is not { } c) return;
        if (!DateTime.TryParseExact(Cloture, FormatDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var cloture)
            || !DateTime.TryParseExact(Courrier, FormatDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var courrier))
        {
            MessagePieces = "Saisissez la date de clôture et la date du courrier.";
            return;
        }
        var date = cloture.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        if (c.Pieces.FirstOrDefault(p => p.Type == "NONDCA") is not { } certificat)
            c.Pieces.Add(certificat = new PieceRequi { Type = "NONDCA", Courrier = courrier.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) });
        if (!certificat.Cloture.Split(';').Contains(date)) certificat.Cloture = certificat.Cloture.Length == 0 ? date : certificat.Cloture + ";" + date;
        certificat.Libelle = "Certificat de non-dépôt des comptes au " + certificat.Cloture.Replace(";", ", ", StringComparison.Ordinal);
        (Cloture, MessagePieces) = ("", null);
    }

    private static PieceCommandee Commandee(PieceRequi p) => new(p.Type, p.Quantite, p.Acte, p.Format, p.Cloture, p.Courrier);

    private ChoixPiecesVue? VueDesPieces(CommandeRequi c)
        => PiecesDe != c.Societe.Id ? null : new([.. PiecesLues.Select((p, i) => new PieceProposeeVue(i, p.Depot, p.Libelle, p.Refus))], MessagePieces, Cloture, Courrier);

    private HorsDossierVue? VueHorsDossier()
        => Volet is not (Decisions or Navires) ? null : new(Volet, TexteHorsDossier ?? "", MessageHorsDossier,
            [.. HorsDossier.Select((e, i) => new LigneHorsDossier(i, $"{e.Gestion} - {e.Designation}", e.Adresse, RefusHorsDossier.GetValueOrDefault(e.Id)))]);
}
