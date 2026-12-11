using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Balance des clients » (PROC_CLIBALANCE) : « Visualiser » pose la balance des clients en compte dans la FILE DES EDITIONS, pour l'un des cinq
/// types de frmBalanceClients. Mode d'emploi : EcrivainEcran.cs ; le calcul et ses regles : LecteurBalanceClients.cs (en tete) ; l'etat :
/// EditionsEtatsV2.cs. Lot 21 du plan-0b5d53ce (05/12/2026), Expresso 2/6. Modele : EcrivainEditionTarifs.cs.
///
/// SOURCE (ancien RIG) : frmBalanceClients.cmdImprimer_Click (Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmBalanceClients.frm:280-720) : le
/// bouton « Visualiser » lance FrmCrystal sur « Expresso_BalanceClient.rpt » (:710) avec le titre du type (:712-727) et
/// « du jj mmmm aaaa au jj mmmm aaaa » (:712-713). RIG v2 l'affiche a l'ecran ; RIG v3 ne genere pas d'etat Crystal (EditionsEtatsV2) : il le pose
/// dans la file des editions (EditionsEtatsV2.PoserAsync, type FUSION_CRYSTAL, processus CLIBALANCE).
///
/// CONTROLES, avant toute ecriture (un refus rougit son critere, IssueGeste.Refuser(ChampEnErreur)) :
///   1. les criteres lisibles : deux dates (jj/mm/aaaa), le type de balance (l'un des cinq) et cinq cases (Oui ou Non) -- LecteurBalanceClients.LireCriteres ;
///   2. la fin n'est pas avant le debut (cmdImprimer_Click :288-291, message de RIG v2 au mot pres) ;
///   3. au moins une ligne : sinon « Aucun élément trouvé » (EditionsEtatsV2.AucunElement : RigCrystalReport.NbLignes == 0, :216-218) ;
///   4. les lignes a l'ecran sont la balance ENTIERE (les identifiants des clients, sans la ligne « * Préc. * »).
/// LA REQUETE (REQUETE de l'etat) : la requete des lignes, avec les criteres ecrits en valeurs ; elle est RELUE dans la base du greffe avant la
/// pose (le comptage de la meme transaction), comme la requete de l'edition des tarifs.
/// NB_LIGNES : les lignes de la balance (la ligne « * Préc. * » des divers compte). TOTAL : la somme des TTC de la periode (le total de la colonne
/// « Total TTC »). Les autres totaux (TOTAL_PRIX_HT, TOTAL_TVA, TOTAL_SOLDE_FIN_DEBIT...) sont poses en plus : les colonnes de la balance, sommees. Le
/// rapport Crystal de RIG v2 n'est pas dans le depot : ces totaux sont ceux de la balance, a verifier au modele d'impression quand il existera.
/// TRACE : famille « demande », « a cree », l'edition posee (titre, etat, nombre de clients, total TTC).
/// NON REPRIS (nomme) : l'impression et l'envoi du rapport (le modele d'impression de la file, lot 18) ; le choix « Attente » ou « Sommeil » que la
/// VB6 ne compte qu'a la fusion (LecteurBalanceClients, en tete).
/// </summary>
internal sealed class EcrivainBalanceClients : IEcrivainEcran
{
    public string Procedure => "PROC_CLIBALANCE";
    public string Ecran => "Balance des clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser", Processus = "CLIBALANCE", NomRapport = "Expresso_BalanceClient.rpt";
    internal const string HorsBalance = "La liste à l'écran n'est pas la balance entière : effacez la recherche et les lignes masquées, puis relisez la liste.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la balance des clients : RIG v2 n'a que « {Visualiser} ».");
        // 1 et 2. Les criteres (et la fin avant le debut).
        var (criteres, refus) = LecteurBalanceClients.LireCriteres(c => DemandeClotureeV2.Saisi(geste, c), geste.Maintenant);
        if (criteres is null) return IssueGeste.Refuser(refus!.Message, [refus!]);
        // 3. Les lignes de la balance, leur nombre et leurs totaux, lus dans la transaction du geste.
        var core = LecteurBalanceClients.Core(criteres);
        int lignes, clients;
        decimal ttc;
        var autres = new Dictionary<string, decimal>(StringComparer.Ordinal);
        await using (var r = await LecteurArticles.Lire(geste.Base, geste.Transaction, LecteurBalanceClients.Totaux(core), ct))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);
            lignes = Convert.ToInt32(r["Nb"], CultureInfo.InvariantCulture);
            if (lignes == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);
            clients = Convert.ToInt32(r["Clients"], CultureInfo.InvariantCulture);
            ttc = CriteresConsultation.Decimal(r, "TTC") ?? 0m;
            foreach (var (cle, colonne) in new[]
                     {
                         ("TOTAL_PRIX_HT", "HT"), ("TOTAL_BODACC", "BODACC"), ("TOTAL_INPI", "INPI"), ("TOTAL_AUTRES", "AUTRE"), ("TOTAL_TVA", "TVA"),
                         ("TOTAL_PROV", "PROV"), ("TOTAL_PREC", "PREC"), ("TOTAL_SOLDE_DEBIT", "DEB"), ("TOTAL_SOLDE_CREDIT", "CRE"),
                         ("TOTAL_SOLDE_FIN_DEBIT", "FIN_DEB"), ("TOTAL_SOLDE_FIN_CREDIT", "FIN_CRE"),
                     })
                autres[cle] = CriteresConsultation.Decimal(r, colonne) ?? 0m;
        }
        // fix-ok: cause MESUREE (ParcoursCompletCheck, « PROC_CLIBALANCE [...] Etat -- geste : Agir « Visualiser » joue par le pont : démonstration ») :
        // sans Id, les lignes n'envoyaient aucun identifiant ; le pont refuse un geste Agir sans ligne de la base (Pont/EcranGenere.cs:212-215) et le front
        // ne l'envoie pas a la base (web/src/ecrans/formes/commun.tsx:323). Le Id est donne (LecteurBalanceClients.Ligne) ; ce controle d'ensemble est
        // le jumeau de l'edition des tarifs (EcrivainEditionTarifs : « chaque article affiche est au tarif »).
        // 4. Les lignes a l'ecran (le geste porte les lignes visibles, FormeEtat.tsx) doivent etre la balance ENTIERE : une recherche qui en retire
        // une ligne ne reduit pas l'edition, RIG v2 imprime le resultat entier des criteres (frmBalanceClients.cmdImprimer_Click, :710). La ligne
        // « * Préc. * » n'a pas de client : l'ecran ne la porte pas dans ses identifiants.
        var balance = new HashSet<string>(StringComparer.Ordinal);
        await using (var ids = await LecteurArticles.Lire(geste.Base, geste.Transaction, LecteurBalanceClients.Identifiants(core), ct))
            while (await ids.ReadAsync(ct)) balance.Add(Convert.ToString(ids["Id"], CultureInfo.InvariantCulture)!);
        var affichees = geste.Demande.Ids.Where(i => i != LecteurBalanceClients.LignePrecedente.ToString(CultureInfo.InvariantCulture)).ToHashSet(StringComparer.Ordinal);
        if (!balance.SetEquals(affichees)) return IssueGeste.Refuser(HorsBalance);
        var titre = $"{LecteurBalanceClients.Titre(criteres.Type)} du {criteres.Debut:dd/MM/yyyy} au {criteres.Fin:dd/MM/yyyy}";
        var requete = $"SELECT z.* FROM ({core}) z ORDER BY {LecteurBalanceClients.Ordre}";
        var etat = new EditionsEtatsV2.Etat(Processus, titre, NomRapport, requete, lignes, ttc, autres);
        var id = await EditionsEtatsV2.PoserAsync(geste, etat, ct);

        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var trace = new TraceGeste("demande", $"l'édition « {titre} »", idTexte, "a cree", null,
            new { Etat = NomRapport, Clients = clients, Total = ttc, File = "file des éditions" });
        // Le tableau des editions sous le message : « Visualiser » y ouvre l'etat (ApercuEtatV2, lot 47 du plan-0b5d53ce).
        return new IssueGeste.Fait($"{titre} : {clients} client{(clients > 1 ? "s" : "")}, {CriteresConsultation.Euros(ttc)} TTC, placé dans la file des éditions.",
            [trace], [idTexte]) { Editions = await EditionsPosees.LireAsync(geste, [id], ct) };
    }
}
