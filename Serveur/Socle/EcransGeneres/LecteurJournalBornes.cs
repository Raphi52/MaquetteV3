using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Recopie;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Bornes d'accueil » (PROC_BORNE, forme Operation) : le JOURNAL des appels au service des bornes, lu dans BORNE_LOG et
/// BORNE_LOG_PARAMETRE de COMMUN_RIG reprises au schema commun de la base du greffe (Base\migrations\REC-001_base-commune.sql, lot 3 du plan
/// « Copie de dev de RIG v3 enrichie »). Mode d'emploi : LecteurEcran.cs. Lot 4 du meme plan, 29/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_BORNE\OPE_BORNE_LOG.cs (:18-48), l'onglet « journal » : les 2 000
/// premieres lignes de BORNE_LOG_PARAMETRE (ult_top, :18), par essai decroissant puis parametre croissant, ou, case « erreurs » cochee
/// (ult_chkErreurs, :26-29), les seuls essais dont une valeur contient « erreur » ou « impossible » ; chaque essai est un bloc de texte, une
/// ligne par parametre « essai - date : nom valeur » (_GetResultat, :50-57). La lecture : LectureCommune.JournalBornesAsync (Serveur\Recopie\
/// LectureCommune.cs), SANS filtre de greffe, comme la V2 (le journal est COMMUN_RIG entier ; le service ecrit d'ailleurs « COMMO » dans
/// BRNLG_CODE_GREFFE, BorneLog.CreateLog(..., "COMMON"), RIG_FactExterne\FactService.cs:39 -- le greffe vise est un parametre de l'essai).
/// LA V3 : une ligne par ESSAI (un bloc de la V2), ses parametres dans la precision et dans sa fiche ; la limite de 2 000 porte, comme en V2,
/// sur les lignes de parametres lues.
/// GROUPES : la fonction du service qui a ecrit l'essai (BRNLG_FONCTION, les appels de FactService.cs), rangee sous l'onglet de la V2 qui la
/// declenche : prix (OPE_BORNE, « Calculer un prix ») -> « Calcul de prix » ; recherches d'entreprise, de dossier, de bilans et de client en
/// compte (OPE_BORNE_AUTRE) -> « Recherches » ; demande, Kbis, acte, commande (OPE_BORNE_CMD) -> « Commandes » ; une autre fonction ->
/// « Autres appels ».
/// ETAT : un essai dont une valeur contient « erreur » ou « impossible » (le filtre de la V2) -> AFaire « En erreur » ; sinon Validee
/// « Sans erreur ». En cours n'existe pas : le journal ne garde que des appels finis.
/// RECHERCHE : la case de la V2 « Erreurs seulement » (dans la base, par la lecture commune) ; le texte, sur les essais lus (fonction,
/// noms et valeurs de leurs parametres).
/// LES GESTES NE SONT PAS BRANCHES (nomme dans le descripteur) : « Calculer un prix », les recherches et la commande de test appellent le
/// service SOAP des bornes (ServiceKbisSoapClient : OPE_BORNE.cs:36, OPE_BORNE_AUTRE.cs:30, OPE_BORNE_CMD.cs:41), qui calcule par le moteur
/// de facturation (FactService.PrixMultiArticleSansBatch, :154) et ecrit lui-meme ce journal ; la V2 refuse d'ailleurs ses commandes hors
/// des greffes de developpement 9995 et 9999 (« Interdit hors environnements de dev », OPE_BORNE_CMD.cs:36-39). RIG v3 n'appelle aucun
/// service externe : rien n'est ecrit.
/// </summary>
internal sealed class LecteurJournalBornes : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_BORNE";

    internal const string CalculDePrix = "Calcul de prix", Recherches = "Recherches", Commandes = "Commandes", AutresAppels = "Autres appels";
    internal const string CritereErreurs = "Erreurs seulement";
    internal const string SectionJournal = "Journal";

    /// <summary>ult_top d'OPE_BORNE_LOG (:18).</summary>
    internal const int LignesDuJournal = 2000;

    public IReadOnlyCollection<string> Criteres { get; } = [CritereErreurs];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, false, null, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, Coche(recherche.Critere(CritereErreurs)), string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte.Trim(), plafond, ct);

    private static bool Coche(string? valeur) => valeur is not null && (valeur.Equals("oui", StringComparison.OrdinalIgnoreCase) || valeur == "true" || valeur == "1");

    /// <summary>La fonction du service, rangee sous l'onglet de la V2 qui l'appelle (en tete).</summary>
    internal static string Groupe(string? fonction) => (fonction ?? "").Replace("FactService.", "", StringComparison.Ordinal).Trim() switch
    {
        "PrixKbis" or "PrixArticleLyon" or "PrixBilanActe" => CalculDePrix,
        "getRechercheEntreprise" or "getDetailsDossier" or "getBilansEtActes" or "getClientCompte" or "getClientCompte2" => Recherches,
        "Commande" or "CommandeBilanEtActes" or "NouvelleDemandeBorne" or "AjouterKbis" or "AjouterActeBilan" or "AnnulerDemandeBorne"
            or "ValiderCommandeBorne" => Commandes,
        _ => AutresAppels,
    };

    /// <summary>Le filtre « erreurs » de la V2 (OPE_BORNE_LOG.cs:27-28) sur une valeur.</summary>
    internal static bool EnErreur(string? valeur)
        => valeur is not null && (valeur.Contains("erreur", StringComparison.OrdinalIgnoreCase) || valeur.Contains("impossible", StringComparison.OrdinalIgnoreCase));

    private static async Task<LignesLues> Lire(SqlConnection baseGreffe, bool erreursSeules, string? texte, int plafond, CancellationToken ct)
    {
        var essais = Essais(await LectureCommune.JournalBornesAsync(baseGreffe, null, erreursSeules, LignesDuJournal, ct))
            .Where(e => texte is null || e.Fonction.Contains(texte, StringComparison.CurrentCultureIgnoreCase)
                        || e.Parametres.Any(p => (p.Nom + " " + p.Valeur).Contains(texte, StringComparison.CurrentCultureIgnoreCase)))
            .ToList();
        return new LignesLues([.. essais.Take(plafond).Select(Ligne)], essais.Count);
    }

    private sealed record Parametre(string Nom, string Valeur, DateTime? Le);

    private sealed record Essai(int Id, string Fonction, IReadOnlyList<Parametre> Parametres);

    /// <summary>Les lignes de parametres lues, rangees par essai dans l'ordre de la V2 (essai decroissant, parametre croissant).</summary>
    private static IEnumerable<Essai> Essais(IReadOnlyList<LigneCommune> lues)
        => lues.GroupBy(l => l.Entier("BRNLP_BORNE_LOG_ID")!.Value)
               .Select(g => new Essai(g.Key, g.First().Texte("BRNLG_FONCTION")?.Trim() ?? "",
                   [.. g.Select(l => new Parametre(l.Texte("BRNLP_NOM_PARAMETRE")?.Trim() ?? "", l.Texte("BRNLP_VALEUR_PARAMETRE")?.Trim() ?? "",
                                                   l.Date("BRNLP_DATE_CREATION")))]));

    private static LigneLue Ligne(Essai e)
    {
        var erreur = e.Parametres.Any(p => EnErreur(p.Valeur));
        var precisions = FormeLigne.Joindre(
            e.Parametres.FirstOrDefault()?.Le is { } le ? $"le {le.ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("fr-FR"))}" : null,
            string.Join(" · ", e.Parametres.Select(p => $"{p.Nom} {p.Valeur}".Trim())));
        return new LigneLue($"Essai {e.Id.ToString(CultureInfo.InvariantCulture)} · {(e.Fonction.Length > 0 ? e.Fonction : "fonction non renseignée")}",
            precisions, Groupe(e.Fonction), erreur ? "AFaire" : "Validee", [])
        {
            Id = e.Id.ToString(CultureInfo.InvariantCulture),
        };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var numero)) return null;
        var essai = Essais(await LectureCommune.JournalBornesAsync(baseGreffe, null, false, LignesDuJournal, ct)).FirstOrDefault(e => e.Id == numero);
        if (essai is null) return null;
        // Le bloc de la V2 (_GetResultat, :50-57) : une ligne par parametre, sa date, son nom et sa valeur.
        return new FicheEcran(Procedure, id, $"Essai {id} · {essai.Fonction}",
        [
            new(SectionJournal,
            [
                new ChampFiche("Essai", id),
                new ChampFiche("Fonction", essai.Fonction),
                new ChampFiche("Paramètres", $"{essai.Parametres.Count} paramètre(s)")
                {
                    Colonnes = ["Date", "Nom", "Valeur"],
                    Lignes = [.. essai.Parametres.Select(p => new[]
                        { p.Le?.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.GetCultureInfo("fr-FR")) ?? "", p.Nom, p.Valeur })],
                },
            ]),
        ]);
    }
}
