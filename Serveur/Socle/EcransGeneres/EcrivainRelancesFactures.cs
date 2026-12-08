using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// ABAISSER LE NIVEAU DE RELANCE DES FACTURES COCHEES (PROC_FIMP, plan-0b5d53ce, lot 21, 04/12/2026). Lecteur : LecteurRelancesFactures.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, frmRelFacImp.frm, DecrementerNiveau (m_DecrementerNiveau, :1262-1325) : chaque facture
// cochée passe au niveau inférieur (1 -> 0, 2 -> 1, 3 -> 2, au-delà -> 3), puis l'UPDATE du niveau part par lot (m_MajNiveauLot,
// :1326-1331 : « update FACTURE set FACTU_NIVEAU_RELANCE = n where ... »). Le bouton « Abaisser le niveau de relance des factures
// sélectionnées » est le geste ; RIG v2 n'abaisse que depuis un niveau supérieur à 0 (menu contextuel, proc_fimp.md, « Abaisser le niveau »).
//
// ÉCRITURES : v2.FACTURE.FACTU_NIVEAU_RELANCE, seule colonne que le VB6 écrit pour cet écran. Dans la transaction du geste (EcrivainEcran.cs,
// JouerAsync) ; une trace au journal des gestes par facture (famille « facture », verbe « a modifie »).
//
// TOUT OU RIEN, LIGNE PAR LIGNE : toutes les factures cochées sont contrôlées AVANT la première écriture. Une ligne refusée et rien n'est
// écrit : chaque refus est en rouge sur sa ligne (IssueGeste.Ligne). Refus : facture introuvable ; niveau déjà 0 (rien à abaisser).
// La lecture se fait sous verrou (UPDLOCK) : le niveau abaissé est celui de la transaction.
//
// LIGNES (LecteurRelancesFactures, Ligne) : « numéro|affaire|rang », une ligne par rattachement de la facture à une affaire. Une facture cochée
// sur plusieurs lignes ne s'abaisse qu'une fois (VB6 écrit par numéro : UPDATE ... WHERE numéro IN (...), m_MajNiveauLot). Une ligne refusée
// (niveau 0, facture disparue) est refusée en rouge, chacune de ses lignes.
//
// ÉCART ASSUMÉ AU VB6 : le VB6 abaisse à partir du niveau affiché dans la liste ; la V3 le relit dans la transaction. Une facture relancée
// par un autre poste entre la lecture et le geste est abaissée depuis son niveau actuel (RIG v2, lui, écarte la ligne périmée : non porté).
//
// NON REPRIS (nommés) : « Relancer » (lettres de relance et passage au niveau suivant : lot 40, les lettres sont des éditions Crystal, sans
// service de rendu dans la V3, et le VB6 n'incrémente que si les lettres partent) ; le passage en perte (lot 22, un encaissement par facture,
// frmRelFacImp.frm:2071) ; le courriel (services externes, à poser au chef).
// Vérifié : le programme VB6 RIG_Factu_Expresso n'écrit nulle part dans FIMP_RELANCE (aucune occurrence dans ses .frm, .bas, .cls) : l'historique
// des relances et l'avoir des frais de relance ne sont donc pas des écritures de l'abaissement, rien à reprendre ici.
// ============================================================

/// <summary>L'écrivain de la liste des factures impayées : ABAISSER le niveau de relance des factures cochées (Agir).</summary>
internal sealed class EcrivainRelancesFactures : IEcrivainEcran
{
    public string Procedure => "PROC_FIMP";
    public string Ecran => "Relance des factures impayées";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste de la liste : le bouton « Valider » de son descripteur (Pont/EcransGeneres/ExpressoClients.cs).</summary>
    internal const string Abaisser = "Abaisser le niveau de relance des factures cochées";

    /// <summary>Rien n'est coché : le VB6 ne fait rien (« Aucune facture n'est sélectionnée. »), la V3 le dit.</summary>
    internal const string SelectionVide = "Sélection vide : aucune facture n'est cochée. Cochez au moins une facture.";

    /// <summary>Le message de tout refus : une ligne refusée arrête le geste entier, les lignes rouges disent pourquoi.</summary>
    internal const string RienAbaisse = "Abaissement refusé : rien n'est modifié. Les lignes en rouge disent pourquoi.";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom == Abaisser
        ? AbaisserAsync(geste, ct)
        : Task.FromResult(IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la liste des factures impayées."));

    /// <summary>VB6 m_DecrementerNiveau (frmRelFacImp.frm:1283-1291) : 1 -> 0, 2 -> 1, 3 -> 2, au-delà -> 3. Le niveau 0 est refusé avant.</summary>
    internal static int NiveauAbaisse(int niveau) => niveau switch
    {
        1 => 0,
        2 => 1,
        3 => 2,
        _ => 3,
    };

    private static async Task<IssueGeste> AbaisserAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lignes = geste.Demande.Ids;
        if (lignes.Length == 0) return IssueGeste.Refuser(SelectionVide);

        // Une ligne = « numéro|affaire|rang » (LecteurRelancesFactures, Ligne). Une facture cochée sur plusieurs lignes ne s'abaisse qu'une
        // fois : VB6 écrit par numéro (UPDATE ... WHERE numéro IN (...), m_MajNiveauLot), et une seconde écriture échouerait sous verrou.
        var numeros = lignes.Select(NumeroDeLigne).Distinct().ToList();
        var niveaux = new Dictionary<string, int?>();
        foreach (var numero in numeros) niveaux[numero] = await NiveauAsync(geste, numero, ct);

        // Les contrôles de TOUTES les lignes d'abord : rien n'est écrit tant qu'une ligne est refusée. Chaque ligne refusée est en rouge.
        var refus = new List<ChampEnErreur>();
        foreach (var ligne in lignes)
        {
            var niveau = niveaux[NumeroDeLigne(ligne)];
            if (niveau is null)
                refus.Add(IssueGeste.Ligne(ligne, "Cette facture n'existe plus : elle ne peut pas être relancée."));
            else if (niveau == 0)
                refus.Add(IssueGeste.Ligne(ligne, "Cette facture n'a pas été relancée : son niveau de relance est déjà 0, il n'y a rien à abaisser."));
        }
        if (refus.Count > 0) return IssueGeste.Refuser(RienAbaisse, refus);

        var traces = new List<TraceGeste>();
        foreach (var numero in numeros)
        {
            var avant = niveaux[numero]!.Value;
            var apres = NiveauAbaisse(avant);
            var ecrites = await geste.EcrireAsync(
                "UPDATE v2.FACTURE SET FACTU_NIVEAU_RELANCE = @apres WHERE FACTU_NUMERO_FACTURE = @n AND ISNULL(FACTU_NIVEAU_RELANCE, 0) = @avant",
                ct, new SqlParameter("@apres", apres), new SqlParameter("@n", numero), new SqlParameter("@avant", avant));
            // Sous verrou, la ligne est toujours là au niveau lu : une autre valeur annule le geste (rien n'est gardé à moitié).
            if (ecrites != 1)
                throw new InvalidOperationException($"Facture {numero} : niveau de relance modifié pendant l'abaissement ({ecrites} ligne(s) touchée(s)).");
            traces.Add(new TraceGeste("facture", $"la facture {numero}", numero, "a modifie", new { NiveauRelance = avant }, new { NiveauRelance = apres }));
        }

        var message = numeros.Count == 1
            ? $"Niveau de relance abaissé pour la facture {numeros[0]}."
            : $"Niveau de relance abaissé pour {numeros.Count} factures.";
        return IssueGeste.Ecrit(message, lignes, traces.ToArray());
    }

    /// <summary>Le numéro de facture d'une ligne : « numéro|affaire|rang » (un identifiant sans « | » est le numéro lui-même).</summary>
    internal static string NumeroDeLigne(string ligne) => ligne.Split('|')[0];

    /// <summary>Le niveau de relance, lu sous verrou (UPDLOCK) ; null si la facture n'existe plus.</summary>
    private static async Task<int?> NiveauAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(FACTU_NIVEAU_RELANCE, 0) FROM v2.FACTURE WITH (UPDLOCK) WHERE FACTU_NUMERO_FACTURE = @n",
            ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return null;
        return Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Le geste « Visualiser » de l'état des créances « clients divers » (PROC_CREANCESCLI, frmRelFacImp en mode Creances) : le bouton imprime
/// les listes de frmRelFacImp (cmdImprimer, éditions Crystal), non portées dans la V3 (lot 40). Il ne lit ni n'écrit rien : il le dit.
/// </summary>
internal sealed class EcrivainCreancesClientsDivers : IEcrivainEcran
{
    public string Procedure => "PROC_CREANCESCLI";
    public string Ecran => "Créances clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le message de ce refus : l'édition n'existe pas dans la V3 ; rien n'est écrit.</summary>
    internal const string EditionNonPortee = "L'édition de la liste (« Visualiser », frmRelFacImp cmdImprimer) n'est pas encore portée dans la V3 "
                                           + "(lot 40). Rien n'est écrit.";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => Task.FromResult(IssueGeste.Refuser(EditionNonPortee));
}
