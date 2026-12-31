namespace RigV3.Contrats.EcransMain;

// « Factures » (PROC_FACTURE, web/src/ecrans/EcranFactures.tsx), écran fait main lu dans la base du greffe (plan « RIG v3 100 %
// fonctionnel », lot 12, 27/11/2026 ; marche du lot 17). Le lecteur : Serveur/Socle/EcransMain/LectureFactures.cs.

/// <summary>L'adresse de la lecture : GET, la demande d'un dossier que sa facture reprend (<see cref="DemandeDuDossierLue"/>).</summary>
public static class RoutesFactures
{
    public const string Demande = "/ecrans-main/{greffe}/factures/{dossier}";

    /// <summary>
    /// POST un geste (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Type = Creer, Ids vide) : « Valider » la facture que RIG v2 ouvre
    /// sur la demande tarifée <see cref="ChampDemande"/> (CreateFactureFromTarification puis Facture.Sauve). Rend un <c>ResultatGeste</c>
    /// dont Ids = [le numéro de la facture] (422 : le refus de RIG v2). Plan « RIG v3 complet, mesuré par le banc du parcours complet »,
    /// lot 12 ; l'écriture : EcritureFactures.cs.
    /// </summary>
    public const string Facturer = "/ecrans-main/{greffe}/factures";

    /// <summary>Le numéro de la demande à facturer (DMND_NUM_DEMANDE, celui de <see cref="DemandeDuDossier"/>).</summary>
    public const string ChampDemande = "Demande";

    /// <summary>Sans <see cref="ChampDemande"/> : la facture d'une affaire neuve (l'écran ouvert depuis l'accueil). L'abrégé du client, ses articles (un
    /// code par ligne, « 801 x 2 ») et « Oui » pour ne pas l'imprimer. Ids = [le numéro de la facture, l'affaire].</summary>
    public const string ChampClient = "Client à facturer", ChampArticles = "Articles", ChampSansImpression = "Garder la facture sans l'imprimer";

    /// <summary>« Références client » et « À l'attention de » de la facture (OPE_FACTURE_INFOS.cs:54-57 : FACTU_REFERENCES_CLIENT, FACTU_ALATTENTION,
    /// 100 caractères), pour les deux gestes. Vides : rien d'écrit.</summary>
    public const string ChampReferences = "Références client", ChampAttention = "À l'attention de";
}

/// <summary>
/// La demande d'un dossier, ce que sa facture reprend : le numéro de la demande, et le client de sa facture s'il en a une (code abrégé,
/// nom, adresse par défaut fac.AdresseDeClient, solde Client.SoldeClient -- vide et null sans client) ; le numéro de sa facture (vide si
/// elle n'est que tarifée ou sans facture) et ses articles, ceux que la grille de RIG v2 charge (OPE_FACTURE_ARTICLES). Avec un client,
/// la synthèse de l'affaire que RIG v2 ouvre sur une facture émise (Facture.GetSynthesisTab(false), OPE_ENCAISSEMENT_SYNTHESE) :
/// <paramref name="Encaisse"/>, le crédit -- les ventilations de l'affaire pour ce client ou le client d'attente (« Total
/// encaissements », OPE_ENCAISS_GLOBAL.RefreshMontantEncaissement) ; <paramref name="AutresFactures"/>, le TTC de ses AUTRES factures
/// sur l'affaire, au débit avec celle-ci (Facture.cs:1129-1148). 0 sans client.
/// </summary>
public sealed record DemandeDuDossier(string Numero, string Abrege, string Nom, string Adresse, decimal? Solde,
                                      string Facture = "", ArticleDeFacture[]? Articles = null, decimal Encaisse = 0m, decimal AutresFactures = 0m);

/// <summary>
/// Un article de la facture, une ligne de v2.ARTICLE_UTILISE telle que la grille de RIG v2 la montre (colonnes colCodeArtut à colTTC,
/// FormFacture/ArticlesDataGridView.cs:1041) : le prix UHT est celui d'UNE unité, les débours (BODACC, INPI, Autre) et le TTC ceux de
/// la LIGNE -- TTC = PUHT × (1 + TVA) × quantité + débours (RecalculTTCLigne, ArticlesDataGridView.cs:597-622). Montants exacts (money).
/// </summary>
public sealed record ArticleDeFacture(int Id, string Code, string Libelle, int Quantite, decimal PrixUht, decimal TauxTva,
                                      decimal Bodacc, decimal Inpi, decimal Autre, decimal Ttc, string Commentaire);

/// <summary>La réponse de la route : la demande du dossier, null s'il n'en porte aucune (un corps vide ne se lit pas côté pont).</summary>
public sealed record DemandeDuDossierLue(DemandeDuDossier? Demande);
