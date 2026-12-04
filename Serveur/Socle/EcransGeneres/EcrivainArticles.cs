using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurArticles;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Articles tarifaires » (PROC_ARTICLE) : AJOUTER un article (principal ou titre et sa composition), MODIFIER toute sa fenetre (versions
/// par periode comprises) et SUPPRIMER un article jamais facture. Mode d'emploi : EcrivainEcran.cs ; les lignes et la fiche :
/// LecteurArticles.cs. Plan « RIG v3 100 % fonctionnel », lot 13, 27/11/2026 ; la fenetre entiere : lot 15 du plan-0b5d53ce (04/12/2026,
/// conv-2364). Les cellules arrivent par libelle de colonne (« Libellé », « Prix HT »...), les champs des sections par « Section › Libelle ».
///
/// SOURCE (ancien RIG) : PROC_ARTICLE (D:\RigApplication\Source\RIG\DLL\Processus\PROC_ARTICLE), la sauvegarde DoSauveAfterEtape
/// (PROC_ARTICLE.cs:322-430) : liens de periode d'abord (:341-357), puis chaque article sauve, l'agent et la date reecrits (« ARTCL_ID_UTLST =
/// utilisateur courant, ARTCL_DATE_CREATION = DateTime.Now », :361-362), sa ventilation de categorie effacee si sa categorie change (:360,
/// :364-366), puis compositions et charges, supprimees et reinserees (:378-416). CHAQUE ecriture trace sa DEMANDE close du processus ARTICLE
/// (Demande.CreateDemande(...).Cloturer, :344-353, :359, :384, :401 ; DMND_CODE_PROSS = 'ARTICLE' dans RIG_DEV : 1 097 demandes « Création de
/// l'article … », « Modification de la composition de l'article … (id …) » lues le 04/12/2026) : DemandeClotureeV2.EcrireAsync.
///
/// MODIFIER (une version, Ids = [son ARTCL_ID_ARTCL]) -- tous les controles d'abord, EN ROUGE sur leur champ, puis les ecritures :
///   colonnes : « Libellé » (« Le libellé principal d'un article ne doit pas être vide », OPE_DONNEES_SPECIFIQUES.cs:94-96), « Prix HT » (un
///     titre n'en a pas, proc_article.md:167), « Période de validité » = la date d'application de la version (_ultDateApplication, :57 ; libre
///     hors creation), « Charges liées » (ci-dessous) ; le code et le type ne changent pas hors creation (:78, IDENTIFICATION.cs:50) ;
///   « Identification » : libelle complementaire (255), nomenclature (18, un principal seul : SetTypeChosenPrincipal :266) ;
///   « Statut et propagation » : « Actif » (ARTCL_STATUT A/S, :178-191) et « Propager à toutes les versions », qui porte le libelle, le
///     complement et le statut changes sur toutes les versions chargees (les trois questions de la V2, :181, :196, :213) ;
///   « Catégorie et paramètres divers » : la categorie, posee sur TOUTE la lignee (_ultComboCategorieArticle_ChangementValeur,
///     CATEGORIES.cs:70-79), une categorie du greffe (ARTICLE_CATEGORIE) ou « Aucune catégorie » ; les cinq parametres divers, de meme sur
///     toute la lignee (ADDITIONNELLES.cs:83-95), une valeur DEJA portee par un article du greffe (la liste de la combo, :41-45) ou vide ;
///     « Copier les réglages de l'article » reprend les cinq de la derniere version du code source (:53-67), les saisies du geste passant
///     apres ;
///   « Taux de base » : les nombres de taux de base de l'article (ARTCL_NB_TX_BASE, ARTCL_NB_TX_BASE_FRAIS, float), en chiffres, un principal
///     seul (frmArticle.frm:3297-3298 d'Expresso) ;
///   « Versions et périodes › Groupe de TVA » : le groupe de la VERSION (ARTCL_ID_ARTGR, « .ID_ARTGR = intIdGroupe », frmArticle.frm:3179, :3333
///     d'Expresso), un groupe d'articles principaux (la grille grdGroupe, :3886-3893) nomme comme « Groupes d'articles » ; vide :
///     « La selection d'un groupe de produit est obligatoire. » (LitGroupe, :6318-6322), en rouge ;
///   « Charges liées » (un principal) : posees sur TOUTE la lignee (ChargesAppliquees_CollectionChanged, PROC_ARTICLE.cs:445-470 : « foreach
///     (Article article in Articles) ») ; chacune la derniere version ACTIVE de son code BO, IN ou D* (ChargesDispo, :159), quantite 1, rang
///     suivant ; une charge inconnue ou en sommeil est refusee ;
///   « Composition du titre » (un titre) : « Composants » = « 2 x CODE, 1 x CODE » ; chacun un article principal du greffe (la combo
///     ULT_COMBO_ARTICLE_PERIOD : ARTCL_TYPE_ARTICLE = 'PR', ses lignes de la periode du titre ou hors lignee, :63-73), quantite entiere
///     d'au moins 1 ; la composition de la version est remplacee (:381-397). Un composant en sommeil n'est PAS refuse : la V2 avertit
///     seulement (« La composition du Titre contient des article en sommeil. » / « Cet article ne sera pas facturable. », DoVerifier :249-256),
///     le message du geste le dit ;
///   « Versions et périodes » : « Période tarifaire » d'un article NON versionne (la combo de periode, visible tant qu'aucun lien n'existe,
///     OPE_HISTORISATION_ARTICLE.cs:64-65, :116-131) : son code prend le prefixe de la periode (DoAppendCorrectPrefix, PROC_ARTICLE.cs:1066-1069) ;
///     refuse si ce code existe deja, ou si le code actuel est deja facture (le code d'un article utilise est en lecture seule,
///     OPE_DONNEES_SPECIFIQUES.cs:404) ;
///   « Historisation » : « Ajouter les versions » (les periodes a cloner, separees par des virgules : « Tarif 2026 ») -- AppendCloneArticle
///     (:704-834) : la version voisine (la premiere pour une periode anterieure, la derniere sinon) recopiee, son code = prefixe de la
///     periode + code sans prefixe (GetArticleCodeWithoudPrefix, ProcArticleExtensions.cs:33-43) ou « Code de la nouvelle version » (qui
///     doit commencer par le prefixe, GetUniqueCodeArticle :943-945), date d'application et de creation du jour, l'agent ; le lien
///     ARTICLE_CORRESP (BASE -> CORRESP dans l'ordre des periodes, ARTCO_DATE_DEBUT = debut de la periode, ARTCO_ID_ARCOP = la periode, + 1
///     pour une periode anterieure, :739-744) ; les composants d'un titre a leur version de la periode (GetCorrectVersion, Article.cs:886-908 ;
///     un composant sans version est ignore et le message le dit, :801-805), les charges de l'article ouvert (:806-819) et sa ventilation de
///     categorie (:820-826). Les periodes doivent prolonger la lignee sans trou (_IsDemandedSeriesContinuous, :298-310). Un code deja pris :
///     refuse (« Le code suggéré, "…", existe déjà dans la base de donnée. ») ; s'il est une version active compatible (meme type, meme
///     categorie, memes composants : :954-969), la case « Rattacher l'article existant » le rattache a la lignee (le « Oui » de la V2,
///     :983-988) ; un code qui n'existe qu'en sommeil ou a venir est refuse (:1002-1014). « Supprimer les versions » : les versions jamais
///     facturees (DoCountUsage, OPE_DONNEES_SPECIFIQUES.cs:406-409), la lignee restant continue ; la ligne de la version, ses compositions,
///     charges et ventilations, ses liens (RemoveArticleVariant, :840-858 ; Suppression, :327-337). Toutes : « Supprimer » (ci-dessous).
///   ECART VOULU : le regroupement d'une lignee NEUVE (premier clone d'un article non versionne) vaut « R-<code sans prefixe> », la forme que
///   la V2 pose quand le code change (OPE_DONNEES_SPECIFIQUES.cs:165) et en cas de doute (:751-753). La V2 y pose une chaine vide (:747-749),
///   enregistree NULL (63 liens de RIG_DEV, 04/12/2026), et un regroupement NULL rend la lignee introuvable a la V2 elle-meme
///   (« ARTCO_REGROUPEMENT = (SELECT TOP 1 …) », ArticleCorresp.cs:23-25) et a la facture (FacturationV2.CorrespondanceAsync).
/// AJOUTER (le mode creation, PROC_ARTICLE.cs:109-118) : un article principal ou un titre ; les valeurs de creation de la V2 : prix 0 et date
///   d'application du jour par defaut (:111-112), date de creation et agent (:113-114), groupe de TVA = le « Groupe de TVA » saisi (Expresso),
///   a defaut le plus recent des groupes des articles principaux (« select top 1 ARTGR_ID_ARTGR from ARTICLE_GROUPE inner join ARTICLE_TVA …
///   where ARTGR_TYPE_ARTICLE = 'PR' order by ARTTV_DATE_APPLICATION desc », :115-117, pour les deux types) ; le code greffe est le code saisi (OPE_DONNEES_SPECIFIQUES.cs:149) ;
///   statut A (un article se cree actif : la fenetre d'Expresso grise la case, frmListeArticles.frm:549-553), sans frais d'huissier ni
///   regroupement. Controles : le type ; « Le code article ne doit pas être vide » (:98-100) ; un code deja porte (DoVerifyUniqueness,
///   ProcArticleExtensions.cs:15-21) ; avec une « Période tarifaire », le code commence par son prefixe (GetUniqueCodeArticle :943-945) ;
///   le libelle ; « Interdit de saisir une valeur d'application passée » (:91-92) ; les champs des sections comme pour Modifier.
///   « Statut et propagation › Appliquer le statut aux articles » : d'autres codes (separes par des virgules) qui prennent le statut de
///   l'article ouvert, actif ou en sommeil -- « Désactiver / Activer les articles sélectionnés » de la liste des articles d'Expresso
///   (cmdActifMultiples_Click, frmListeArticles.frm:382-407 -> ARTICLE.ChangeStatut, Bin Client Serveur Local\RIG_CliSerL_FactMet\
///   ARTICLE.cls:1125-1180 : « UPDATE ARTICLE SET ARTCL_STATUT = … WHERE ARTCL_CODE_ARTICLE_RIG = … » sur toutes les lignes du code, puis la
///   date et l'agent de la version) ; un code inconnu est refuse en rouge, un code deja a ce statut n'est pas reecrit ; Expresso n'ecrit
///   aucune demande pour ce geste.
/// DUPLIQUER (« Dupliquer » de la liste des articles d'Expresso, cmdDupliquer_Click -> initialiserArticle(True), frmListeArticles.frm:619-622,
///   :1164-1250) : un AJOUTER dont Ids = [la version copiee] et dont la grille a recopie les cellules et les sections ; comme RemplirGeneralData
///   en duplication (frmArticle.frm:5368-5375) : le code copie devient « <code>_1 », la date d'application copiee devient le jour, et la
///   nomenclature d'un principal devient le code copie (« cboCodeNomenclature.Text = txtReferenceArticle ») ; ce que l'agent change passe devant.
/// SUPPRIMER (toutes les versions, SetAllForDeletion, PROC_ARTICLE.cs:1106-1120, apres la confirmation de OPE_HISTORISATION_ARTICLE.cs:208-
///   229) : chaque version chargee de la lignee doit n'avoir jamais ete facturee, et aucune ne compose un titre (la V2 echouerait sur la cle
///   etrangere de la composition) ; sinon la ligne est refusee en rouge.
/// L'AGENT : son identifiant RIG v2 (soc.Compte.IdV2). Une base ou ARTCL_ID_UTLST est obligatoire refuse un agent sans identifiant V2.
/// NON REPRIS (nommes) : les SYNONYMES de FrmArticleDupliquer (createArticleCorrespondance, frmArticle.frm:3426-3428, :7370-7381 ;
///   FrmArticleDupliquer.frm:189-370) que la duplication d'un article versionne cree pour chaque periode : la copie V3 est un article seul, dont
///   « Ajouter les versions » cree ensuite les versions par periode et leurs liens ; RecycleArticleVariante (:618-694), qui « recycle » une version supprimee puis recreee AVANT d'enregistrer la session :
///   un geste V3 s'enregistre aussitot, il n'y a pas de session a rattraper ; l'avertissement « bases d'article incohérentes entre millésimes »
///   (DetectIncoherenceBaseFamille, :258-315, consultatif) et la justification d'incoherence (ArticleCorrespIncoherenceJustif, :419-427).
/// TRACE : famille « reglage », « a cree », « a modifie » ou « a supprime », avant et apres.
/// </summary>
internal sealed class EcrivainArticles : IEcrivainEcran
{
    public string Procedure => "PROC_ARTICLE";
    public string Ecran => "Articles tarifaires";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    /// <summary>Le code du processus des demandes de la V2 (MetierCodeProcessus de PROC_ARTICLE : DMND_CODE_PROSS de RIG_DEV).</summary>
    internal const string CodeProcessus = "ARTICLE";

    internal const string LibelleVide = "Le libellé principal d'un article ne doit pas être vide";
    internal const string CodeVide = "Le code article ne doit pas être vide";
    internal const string DatePassee = "Interdit de saisir une valeur d'application passée";
    internal const string TitreSansPrix = "Un titre composé n'a pas de prix propre : son prix est la somme de ses composants.";
    internal const string GroupeObligatoire = "La selection d'un groupe de produit est obligatoire.";
    internal const string AvertissementSommeil = "La composition du Titre contient des article en sommeil. Cet article ne sera pas facturable.";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => AjouterAsync(geste, ct),
        TypeGeste.Supprimer => SupprimerAsync(geste, ct),
        _ => ModifierAsync(geste, ct),
    };

    private static string? Cellule(GesteEnCours geste, string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v : null;

    /// <summary>Une charge disponible (PROC_ARTICLE.cs:159) : la derniere version active d'un code BO, IN ou D*.</summary>
    private sealed record ChargeLiee(int Id, string Code);

    /// <summary>Ce que les sections communes a l'ajout et a la modification font changer (null : le champ ne change pas).</summary>
    private sealed class Reglages
    {
        public string? LibelleCompl, Nomenclature;
        public bool CategorieChange;
        public int? Categorie;
        public Dictionary<string, string?> Divers { get; } = new(StringComparer.Ordinal);
        public bool NbTxChange, NbTxFraisChange;
        public double? NbTx, NbTxFrais;
        public int? Groupe;
        public List<(ArticleLu Article, int Quantite)>? Composants;
        public bool ComposantEnSommeil;
    }

    // ================================================================================================================ MODIFIER

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(id) is not { } n || await ArticleAsync(geste.Base, geste.Transaction, n, ct) is not { } a)
            return IssueGeste.Refuser($"Article introuvable dans la base du greffe ({id}).");
        var titre = a.Type == "TI";
        var lignee = await LigneeAsync(geste.Base, geste.Transaction, a.Code, ct);
        var versions = await VersionsChargeesAsync(geste.Base, geste.Transaction, a, lignee, geste.Maintenant, ct);
        var erreurs = new List<ChampEnErreur>();

        // --- Les colonnes
        if (Cellule(geste, ColCode) is { } code && code.Trim() != a.Code)
            erreurs.Add(new(ColCode, $"Le code d'un article existant ne se modifie pas : « {a.Code} » est en lecture seule hors création (RIG v2)."));
        if (Cellule(geste, ColType) is { } type && CodeType(type) != a.Type)
            erreurs.Add(new(ColType, "On ne change pas le type d'un article existant (RIG v2 : le type est en lecture seule hors création)."));
        var application = a.Application;
        if (Cellule(geste, ColPeriode) is { } periode && periode.Trim() != Periode(a.Application))
        {
            if (DateSaisie(periode) is { } lue) application = lue;
            else erreurs.Add(new(ColPeriode, $"« {ColPeriode} » : date d'application illisible ({periode})."));
        }
        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? a.Libelle;
        if (libelle.Length == 0) erreurs.Add(new(ColLibelle, LibelleVide));
        var prix = a.Prix;
        if (Cellule(geste, ColPrix) is { } saisie && saisie.Trim() != CriteresConsultation.MontantFiche(await PrixAsync(geste.Base, geste.Transaction, a, ct)))
        {
            if (titre) erreurs.Add(new(ColPrix, TitreSansPrix));
            else if (CriteresConsultation.Montant(saisie) is not { } lu) erreurs.Add(new(ColPrix, $"« {ColPrix} » : montant illisible ({saisie})."));
            else prix = decimal.Round(lu, 2);
        }
        ChargeLiee[]? charges = null;
        if (Cellule(geste, ColCharges) is { } saisieCharges)
        {
            if (titre && saisieCharges.Trim().Length > 0) erreurs.Add(new(ColCharges, "Un titre composé n'a pas de charges liées : elles sont portées par ses articles principaux (RIG v2)."));
            else if (!titre) charges = await ChargesAsync(geste, saisieCharges, erreurs, ct);
        }

        // --- Statut et propagation, sections communes
        var statut = a.Statut == "S" ? "S" : "A";
        if (geste.Valeur(SecStatut, ChActif) is { } actif)
        {
            if (CriteresConsultation.OuiNon(actif.Length == 0 ? "non" : actif) is { } coche) statut = coche ? "A" : "S";
            else erreurs.Add(IssueGeste.Champ(SecStatut, ChActif, $"« {ChActif} » est une case : « oui » ou vide, pas « {actif} »."));
        }
        var propager = CriteresConsultation.OuiNon(geste.Valeur(SecStatut, ChPropager)) == true;
        var (autresAChanger, autresDeja) = await AutresArticlesAsync(geste, a, lignee, statut, erreurs, ct);
        var reglages = await ReglagesAsync(geste, a.Type, a, lignee.PeriodeDe(a.Code), erreurs, ct);

        // --- La periode tarifaire d'un article non versionne
        PeriodeTarifaire? maPeriode = lignee.PeriodeDe(a.Code);
        string? renomme = null;
        if (geste.Valeur(SecVersions, ChPeriodeTarifaire) is { } saisiePeriode && saisiePeriode.Trim() != (maPeriode?.Libelle ?? HorsPeriode))
        {
            if (lignee.Liens.Count > 0)
                erreurs.Add(IssueGeste.Champ(SecVersions, ChPeriodeTarifaire, "La période d'une version liée ne change pas : ses liens la fixent (RIG v2 grise la période dès qu'une version est liée, OPE_HISTORISATION_ARTICLE.cs:64-65)."));
            else if (saisiePeriode.Trim().Length == 0 || saisiePeriode.Trim().Equals(HorsPeriode, StringComparison.OrdinalIgnoreCase)) maPeriode = null;
            else if (TrouverPeriode(lignee.Periodes, saisiePeriode) is not { } choisie)
                erreurs.Add(IssueGeste.Champ(SecVersions, ChPeriodeTarifaire, PeriodeInconnue(saisiePeriode, lignee.Periodes)));
            else
            {
                maPeriode = choisie;
                var nouveau = choisie.Prefixe + SansPrefixe(a.Code);
                if (nouveau != a.Code)
                {
                    if (await UtilisationsAsync(geste.Base, geste.Transaction, a.Code, ct) is var usages and > 0)
                        erreurs.Add(IssueGeste.Champ(SecVersions, ChPeriodeTarifaire, $"Le code {a.Code} est déjà facturé ({usages} ligne{(usages > 1 ? "s" : "")}) : il ne prend pas le préfixe « {choisie.Prefixe} » (RIG v2 garde en lecture seule le code d'un article utilisé)."));
                    else if (await CodeExisteAsync(geste, nouveau, ct))
                        erreurs.Add(IssueGeste.Champ(SecVersions, ChPeriodeTarifaire, $"Le code suggéré, \"{nouveau}\", existe déjà dans la base de donnée."));
                    else renomme = nouveau;
                }
            }
        }

        // --- L'historisation : versions a ajouter et a supprimer
        List<(string Code, PeriodeTarifaire? Periode, ArticleLu? Article)> variantes = lignee.Liens.Count == 0
            ? [(renomme ?? a.Code, maPeriode, a)]
            : [.. lignee.Codes.Select(c => (c.Code, c.Periode, (ArticleLu?)versions.FirstOrDefault(v => v.Code == c.Code)))];
        var aSupprimer = await VersionsASupprimerAsync(geste, lignee, variantes, erreurs, ct);
        var aAjouter = await VersionsAAjouterAsync(geste, a, lignee, variantes, aSupprimer, maPeriode, renomme, erreurs, ct);

        // « Rien à enregistrer » (la meme composition, dans le meme ordre, ne se reecrit pas)
        if (reglages.Composants is { } comp && comp.Select(c => (c.Item1.Id, c.Item2)).SequenceEqual(
                (await CompositionAsync(geste.Base, geste.Transaction, a.Id, ct)).Select(c => (c.IdFils, c.Quantite))))
            reglages.Composants = null;
        var avantCharges = await ChargesLieesAsync(geste.Base, geste.Transaction, a.Id, ct);
        var chargesChangent = charges is not null && !charges.Select(c => c.Code).SequenceEqual(avantCharges, StringComparer.Ordinal);
        var change = libelle != a.Libelle || prix != a.Prix || application != a.Application || statut != (a.Statut == "S" ? "S" : "A") || chargesChangent
                     || (reglages.LibelleCompl is { } lc && lc != a.LibelleCompl) || (reglages.Nomenclature is { } nm && nm != a.Nomenclature)
                     || (reglages.CategorieChange && reglages.Categorie != a.IdCategorie) || reglages.Divers.Any(d => d.Value != a.Divers.GetValueOrDefault(d.Key))
                     || (reglages.NbTxChange && reglages.NbTx != a.NbTxBase) || (reglages.NbTxFraisChange && reglages.NbTxFrais != a.NbTxBaseFrais)
                     || (reglages.Groupe is { } gr && gr != a.IdGroupe)
                     || reglages.Composants is not null || renomme is not null || aAjouter.Count > 0 || aSupprimer.Count > 0 || autresAChanger.Count > 0;
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
        if (!change) return IssueGeste.Refuser("Rien à enregistrer : la fenêtre de l'article garde les valeurs de la base.");

        // ------------------------------------------------------------------ LES ECRITURES (aucun controle apres celle-ci)
        var agent = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        // Les demandes closes, dans l'ordre de DoSauveAfterEtape : liens (:341-357), articles (:358-368), compositions et charges (:378-416).
        var demandesLiens = new List<string>();
        var demandes = new List<string>();
        var demandesLiaisons = new List<string>();
        var faits = new List<string>();
        if (renomme is not null)
        {
            await geste.EcrireAsync("UPDATE v2.ARTICLE SET ARTCL_CODE_ARTICLE_RIG = @c, ARTCL_CODE_ARTICLE_GREFFE = @c WHERE ARTCL_ID_ARTCL = @id", ct,
                new SqlParameter("@c", renomme), new SqlParameter("@id", a.Id));
            faits.Add($"code {renomme} (période « {maPeriode!.Libelle} »)");
        }
        var codeOuvert = renomme ?? a.Code;

        // Chaque version sauvee : ce qui la change, puis l'agent et l'heure (DoSauveAfterEtape :358-368).
        foreach (var v in versions)
        {
            var ouverte = v.Id == a.Id;
            var porte = ouverte || propager;
            var nouveauLibelle = porte && libelle != a.Libelle ? libelle : v.Libelle;
            var nouveauCompl = porte && reglages.LibelleCompl is { } c2 && c2 != a.LibelleCompl ? c2 : v.LibelleCompl;
            var nouveauStatut = porte && statut != (a.Statut == "S" ? "S" : "A") ? statut : v.Statut;
            var categorieChange = reglages.CategorieChange && reglages.Categorie != v.IdCategorie;
            var diversChanges = reglages.Divers.Where(d => d.Value != v.Divers.GetValueOrDefault(d.Key)).ToList();
            var propre = ouverte && (prix != a.Prix || application != a.Application || (reglages.Nomenclature is { } nm2 && nm2 != a.Nomenclature)
                                      || (reglages.NbTxChange && reglages.NbTx != a.NbTxBase) || (reglages.NbTxFraisChange && reglages.NbTxFrais != a.NbTxBaseFrais)
                                      || (reglages.Groupe is { } gr2 && gr2 != a.IdGroupe));
            if (nouveauLibelle == v.Libelle && nouveauCompl == v.LibelleCompl && nouveauStatut == v.Statut && !categorieChange && diversChanges.Count == 0 && !propre
                && !(ouverte && renomme is not null)) continue;
            var sets = new List<string> { "ARTCL_LIBELLE = @libelle", "ARTCL_DATE_CREATION = @maintenant", "ARTCL_ID_UTLST = ISNULL(@agent, ARTCL_ID_UTLST)" };
            var p = new List<SqlParameter>
            {
                new("@libelle", nouveauLibelle), new("@maintenant", geste.Maintenant), new("@agent", (object?)agent ?? DBNull.Value), new("@id", v.Id),
            };
            if (nouveauCompl != v.LibelleCompl) { sets.Add("ARTCL_LIBELLE_COMPL = @compl"); p.Add(new("@compl", nouveauCompl.Length > 0 ? nouveauCompl : DBNull.Value)); }
            if (nouveauStatut != v.Statut) { sets.Add("ARTCL_STATUT = @statut"); p.Add(new("@statut", nouveauStatut)); }
            if (categorieChange) { sets.Add("ARTCL_ID_ARTCA = @categorie"); p.Add(new("@categorie", (object?)reglages.Categorie ?? DBNull.Value)); }
            foreach (var (colonne, valeur) in diversChanges) { sets.Add($"{colonne} = @{colonne}"); p.Add(new($"@{colonne}", (object?)valeur ?? DBNull.Value)); }
            if (ouverte)
            {
                sets.AddRange(["ARTCL_PRIX_UHT = @prix", "ARTCL_DATE_APPLICATION = @application"]);
                p.AddRange([new("@prix", prix), new("@application", application)]);
                if (reglages.Nomenclature is { } nm3) { sets.Add("ARTCL_NOMENCLATURE = @nomenclature"); p.Add(new("@nomenclature", nm3.Length > 0 ? nm3 : DBNull.Value)); }
                if (reglages.NbTxChange) { sets.Add("ARTCL_NB_TX_BASE = @nbtx"); p.Add(new("@nbtx", (object?)reglages.NbTx ?? DBNull.Value)); }
                if (reglages.NbTxFraisChange) { sets.Add("ARTCL_NB_TX_BASE_FRAIS = @nbtxf"); p.Add(new("@nbtxf", (object?)reglages.NbTxFrais ?? DBNull.Value)); }
                if (reglages.Groupe is { } gr3 && gr3 != a.IdGroupe) { sets.Add("ARTCL_ID_ARTGR = @groupe"); p.Add(new("@groupe", gr3)); }
            }
            await geste.EcrireAsync($"UPDATE v2.ARTICLE SET {string.Join(", ", sets)} WHERE ARTCL_ID_ARTCL = @id", ct, [.. p]);
            if (categorieChange) await EffacerVentilationAsync(geste, v.Id, ct);
            demandes.Add($"Modification de l'article {(ouverte ? codeOuvert : v.Code)}");
        }

        // Les charges, sur toute la lignee (:398-410) ; puis la composition de la version (:381-397).
        if (chargesChangent)
            foreach (var v in versions)
                if (!(await ChargesLieesAsync(geste.Base, geste.Transaction, v.Id, ct)).SequenceEqual(charges!.Select(c => c.Code), StringComparer.Ordinal))
                {
                    await LierChargesAsync(geste, v.Id, charges!.Select(c => (c.Id, 1)).ToArray(), remplacer: true, ct);
                    await AuteurAsync(geste, v.Id, agent, ct);
                    demandesLiaisons.Add($"Modification des charges sur l'article {(v.Id == a.Id ? codeOuvert : v.Code)} (id {v.Id})");
                }
        if (reglages.Composants is { } composants)
        {
            await ComposerAsync(geste, a.Id, composants.Select(c => (c.Article.Id, c.Quantite)).ToArray(), remplacer: true, ct);
            await AuteurAsync(geste, a.Id, agent, ct);
            demandesLiaisons.Add($"Modification de la composition de l'article {codeOuvert} (id {a.Id})");
            faits.Add($"composition : {string.Join(", ", composants.Select(c => $"{c.Quantite} x {c.Article.Code}"))}");
        }

        // Les versions supprimees : leurs liens d'abord (:341-357), puis l'article et ce qu'il porte (:327-337).
        foreach (var (v, per) in aSupprimer)
        {
            foreach (var lien in lignee.Liens.Where(l => l.Base == v.Code || l.Corresp == v.Code))
            {
                await geste.EcrireAsync("DELETE FROM v2.ARTICLE_CORRESP WHERE ARTCO_ID_ARTCO = @id", ct, new SqlParameter("@id", lien.Id));
                demandesLiens.Add($"Suppression du lien entre articles {lien.Base} -> {lien.Corresp}");
            }
            await SupprimerVersionAsync(geste, v.Id, ct);
            demandes.Add($"Suppression de l'article {v.Code}");
        }
        if (aSupprimer.Count > 0) faits.Add($"versions supprimées : {string.Join(", ", aSupprimer.Select(s => $"{s.Article.Code} ({s.Periode?.Libelle ?? HorsPeriode})"))}");

        // Les versions ajoutees, de proche en proche (AppendCloneArticle :704-834).
        var restantes = variantes.Where(x => x.Article is { } art && aSupprimer.All(s => s.Article.Id != art.Id)).ToList();
        var regroupement = lignee.Regroupement ?? "R-" + SansPrefixe(codeOuvert);
        var avertissements = new List<string>();
        foreach (var ajout in aAjouter)
        {
            var avant = ajout.Periode.Id < (restantes.First().Periode?.Id ?? int.MaxValue);
            var voisine = avant ? restantes.First() : restantes.Last();
            int nouvelId;
            if (ajout.Orphelin is { } orphelin) nouvelId = orphelin.Id;
            else
            {
                nouvelId = await CloneAsync(geste, voisine.Article!.Id, ajout.Code, agent, ct);
                demandes.Add($"Création de l'article {ajout.Code}");
            }
            var (baseLien, corresp) = avant ? (ajout.Code, voisine.Code) : (voisine.Code, ajout.Code);
            await geste.InsererAsync("v2.ARTICLE_CORRESP", "ARTCO_ID_ARTCO", new Dictionary<string, object?>
            {
                ["ARTCO_CODE_ARTICLE_BASE"] = baseLien, ["ARTCO_CODE_ARTICLE_CORRESP"] = corresp,
                ["ARTCO_DATE_DEBUT"] = (ajout.Periode.Debut ?? ajout.Periode.Fin)!.Value.Date, ["ARTCO_DATE_FIN"] = null,
                ["ARTCO_REGROUPEMENT"] = regroupement, ["ARTCO_ID_ARCOP"] = ajout.Periode.Id + (avant ? 1 : 0),
            }, ct);
            demandesLiens.Add($"Création du lien entre articles {baseLien} -> {corresp}");
            if (ajout.Orphelin is null)
            {
                // Les composants d'un titre, a leur version de la periode ; les charges et la ventilation de l'article ouvert.
                var composantsVoisine = await CompositionAsync(geste.Base, geste.Transaction, voisine.Article!.Id, ct);
                var retenus = new List<(int, int)>();
                var ignores = new List<string>();
                foreach (var c in composantsVoisine)
                    if (await VersionPourPeriodeAsync(geste, c.Code, ajout.Periode, lignee.Periodes, ct) is { } version) retenus.Add((version.Id, c.Quantite));
                    else ignores.Add(c.Code);
                if (retenus.Count > 0)
                {
                    await ComposerAsync(geste, nouvelId, [.. retenus], remplacer: false, ct);
                    demandesLiaisons.Add($"Modification de la composition de l'article {ajout.Code} (id {nouvelId})");
                }
                if (ignores.Count > 0) avertissements.Add($"{ignores.Count} composant(s) non disponibles pour cette période ont été ignorés : {string.Join(", ", ignores)}");
                var chargesOuvert = await ChargesDeLaVersionAsync(geste, a.Id, ct);
                if (chargesOuvert.Length > 0)
                {
                    await LierChargesAsync(geste, nouvelId, chargesOuvert, remplacer: false, ct);
                    demandesLiaisons.Add($"Modification des charges sur l'article {ajout.Code} (id {nouvelId})");
                }
                if (!reglages.CategorieChange) await CopierVentilationAsync(geste, a.Id, nouvelId, ct);
            }
            var nouvelle = (Code: ajout.Code, Periode: (PeriodeTarifaire?)ajout.Periode, Article: (ArticleLu?)await ArticleAsync(geste.Base, geste.Transaction, nouvelId, ct));
            if (avant) restantes.Insert(0, nouvelle); else restantes.Add(nouvelle);
        }
        if (aAjouter.Count > 0)
            faits.Add($"versions ajoutées : {string.Join(", ", aAjouter.Select(x => $"{x.Code} ({x.Periode.Libelle}{(x.Orphelin is not null ? ", rattaché" : "")})"))}");

        // Les autres articles (ARTICLE.ChangeStatut) : toutes les lignes du code, puis la date et l'agent de la version.
        foreach (var v in autresAChanger)
        {
            await geste.EcrireAsync("UPDATE v2.ARTICLE SET ARTCL_STATUT = @s WHERE ARTCL_CODE_ARTICLE_RIG = @c", ct, new SqlParameter("@s", statut), new SqlParameter("@c", v.Code));
            await geste.EcrireAsync("UPDATE v2.ARTICLE SET ARTCL_DATE_CREATION = @m, ARTCL_ID_UTLST = ISNULL(@agent, ARTCL_ID_UTLST) WHERE ARTCL_ID_ARTCL = @id", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@agent", (object?)agent ?? DBNull.Value), new SqlParameter("@id", v.Id));
        }
        if (autresAChanger.Count > 0) faits.Add($"{(statut == "S" ? "mis en sommeil" : "réactivés")} aussi : {string.Join(", ", autresAChanger.Select(v => v.Code))}");
        if (autresDeja.Count > 0) faits.Add($"déjà {(statut == "S" ? "en sommeil" : "actifs")} : {string.Join(", ", autresDeja)}");

        demandes = [.. demandesLiens, .. demandes, .. demandesLiaisons];
        foreach (var nom in demandes)
            if ((await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, nom, null, ct)).Refus is { } refus) return IssueGeste.Refuser(refus);

        // DoVerifier (:249) : l'avertissement ne vaut que pour un titre actif.
        if (reglages.ComposantEnSommeil && statut == "A") avertissements.Add(AvertissementSommeil);
        var apresCharges = chargesChangent ? charges!.Select(c => c.Code).ToArray() : avantCharges;
        var trace = new TraceGeste("reglage", $"l'article tarifaire {codeOuvert}", id, "a modifie",
            new { Code = a.Code, Libelle = a.Libelle, PrixHt = CriteresConsultation.MontantFiche(a.Prix), Application = FormeLigne.Date(a.Application), Statut = a.Statut,
                  Charges = string.Join(", ", avantCharges), Versions = string.Join(", ", variantes.Select(x => x.Code)) },
            new { Code = codeOuvert, Libelle = libelle, PrixHt = CriteresConsultation.MontantFiche(prix), Application = FormeLigne.Date(application), Statut = statut,
                  Charges = string.Join(", ", apresCharges), Versions = string.Join(", ", restantes.Select(x => x.Code)), Demandes = demandes.Count });
        var prixAffiche = titre ? await PrixAsync(geste.Base, geste.Transaction, a, ct) : prix;
        return IssueGeste.Ecrit($"Article {codeOuvert} enregistré : {libelle}, {CriteresConsultation.Euros(prixAffiche)} HT"
            + (chargesChangent ? $", charges liées : {(apresCharges.Length > 0 ? string.Join(", ", apresCharges) : "aucune")}" : "")
            + (faits.Count > 0 ? " ; " + string.Join(" ; ", faits) : "") + "."
            + (avertissements.Count > 0 ? " Attention : " + string.Join(" ; ", avertissements.Select(x => x.TrimEnd('.'))) + "." : ""), [id], trace);
    }

    /// <summary>« Appliquer le statut aux articles » : les autres codes, hors la lignee de l'article ouvert (« Propager » la porte), chacun un
    /// article principal ou un titre du greffe (sa derniere version) ; ceux dont le statut change, et ceux qui l'ont deja.</summary>
    private static async Task<(List<ArticleLu> AChanger, List<string> Deja)> AutresArticlesAsync(GesteEnCours geste, ArticleLu a, Lignee lignee, string statut,
                                                                                                   List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var aChanger = new List<ArticleLu>();
        var deja = new List<string>();
        if (geste.Valeur(SecStatut, ChAutresArticles) is not { } saisie) return (aChanger, deja);
        foreach (var c in saisie.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal))
        {
            if (c == a.Code || lignee.Codes.Any(x => x.Code == c))
                erreurs.Add(IssueGeste.Champ(SecStatut, ChAutresArticles, $"« {c} » est une version de cet article : cochez « {ChPropager} » pour lui porter le statut."));
            else if (await DerniereVersionAsync(geste.Base, geste.Transaction, c, ct) is not { Type: "PR" or "TI" } v)
                erreurs.Add(IssueGeste.Champ(SecStatut, ChAutresArticles, $"Aucun article de code « {c} » dans la base du greffe : son statut ne change pas."));
            else if ((v.Statut == "S" ? "S" : "A") == statut) deja.Add(c);
            else aChanger.Add(v);
        }
        return (aChanger, deja);
    }

    /// <summary>Une version a creer pour une periode : son code et, s'il existe deja et que l'agent le rattache, la version existante.</summary>
    private sealed record VersionAjoutee(PeriodeTarifaire Periode, string Code, ArticleLu? Orphelin);

    /// <summary>« Supprimer les versions » : les versions des periodes saisies, chacune jamais facturee et ne composant aucun titre, la lignee
    /// restant continue et non vide.</summary>
    private static async Task<List<(ArticleLu Article, PeriodeTarifaire? Periode)>> VersionsASupprimerAsync(GesteEnCours geste, Lignee lignee,
        List<(string Code, PeriodeTarifaire? Periode, ArticleLu? Article)> variantes, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var retenues = new List<(ArticleLu, PeriodeTarifaire?)>();
        if (geste.Valeur(SecHistorisation, ChSupprimer) is not { Length: > 0 } saisie || saisie.Trim().Length == 0) return retenues;
        ChampEnErreur Rouge(string message) => IssueGeste.Champ(SecHistorisation, ChSupprimer, message);
        foreach (var morceau in Morceaux(saisie))
        {
            if (TrouverPeriode(lignee.Periodes, morceau) is not { } p) { erreurs.Add(Rouge(PeriodeInconnue(morceau, lignee.Periodes))); continue; }
            var v = variantes.FirstOrDefault(x => x.Periode?.Id == p.Id);
            if (v.Code is null) { erreurs.Add(Rouge($"L'article n'a pas de version pour « {p.Libelle} » : rien à supprimer.")); continue; }
            if (v.Article is not { } art) { erreurs.Add(Rouge($"La version {v.Code} (« {p.Libelle} ») est en sommeil ou à venir : RIG v2 ne la charge pas avec l'article (PROC_ARTICLE.cs:131-137).")); continue; }
            if (await UtilisationsAsync(geste.Base, geste.Transaction, art.Code, ct) is var usages and > 0)
                erreurs.Add(Rouge($"La version {art.Code} est facturée ({usages} ligne{(usages > 1 ? "s" : "")}) : RIG v2 ne propose de supprimer que les versions jamais facturées (OPE_DONNEES_SPECIFIQUES.cs:406-409)."));
            else if (await TitreDeAsync(geste, art.Id, ct) is { } t)
                erreurs.Add(Rouge($"La version {art.Code} compose le titre {t} : retirez-la de sa composition avant de la supprimer."));
            else if (retenues.All(r => r.Item1.Id != art.Id)) retenues.Add((art, p));
        }
        if (retenues.Count > 0 && retenues.Count >= variantes.Count)
            erreurs.Add(Rouge("Toutes les versions sont choisies : supprimez l'article par « Supprimer » (RIG v2 demande alors confirmation, OPE_HISTORISATION_ARTICLE.cs:208-229)."));
        else if (retenues.Count > 0 && !Continues(lignee.Periodes, variantes.Where(x => retenues.All(r => r.Item1.Code != x.Code)).Select(x => x.Periode)))
            erreurs.Add(Rouge("Les versions qui restent doivent se suivre sans trou : supprimez les versions par les bouts de la lignée (RIG v2, _IsDemandedSeriesContinuous)."));
        return retenues;
    }

    /// <summary>« Ajouter les versions » : les periodes absentes de la lignee, qui la prolongent sans trou, chacune avec son code libre ou
    /// rattache.</summary>
    private static async Task<List<VersionAjoutee>> VersionsAAjouterAsync(GesteEnCours geste, ArticleLu a, Lignee lignee,
        List<(string Code, PeriodeTarifaire? Periode, ArticleLu? Article)> variantes, List<(ArticleLu Article, PeriodeTarifaire? Periode)> aSupprimer,
        PeriodeTarifaire? maPeriode, string? renomme, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var retenues = new List<VersionAjoutee>();
        var codeSaisi = geste.Valeur(SecHistorisation, ChCodeNouvelle)?.Trim() ?? "";
        if (geste.Valeur(SecHistorisation, ChAjouter) is not { } saisie || saisie.Trim().Length == 0)
        {
            if (codeSaisi.Length > 0) erreurs.Add(IssueGeste.Champ(SecHistorisation, ChCodeNouvelle, $"« {ChCodeNouvelle} » sert à une version ajoutée : choisissez sa période dans « {ChAjouter} »."));
            return retenues;
        }
        ChampEnErreur Rouge(string message) => IssueGeste.Champ(SecHistorisation, ChAjouter, message);
        if (lignee.Liens.Count == 0 && maPeriode is null)
        {
            erreurs.Add(IssueGeste.Champ(SecVersions, ChPeriodeTarifaire, "Choisissez d'abord la période tarifaire de l'article : RIG v2 ne clone qu'un article placé dans une période (OPE_HISTORISATION_ARTICLE.cs:268)."));
            return retenues;
        }
        var periodes = new List<PeriodeTarifaire>();
        foreach (var morceau in Morceaux(saisie))
        {
            if (TrouverPeriode(lignee.Periodes, morceau) is not { } p) { erreurs.Add(Rouge(PeriodeInconnue(morceau, lignee.Periodes))); continue; }
            if (variantes.FirstOrDefault(x => x.Periode?.Id == p.Id).Code is { } existant) { erreurs.Add(Rouge($"La version de « {p.Libelle} » existe déjà : {existant}.")); continue; }
            if (aSupprimer.Any(s => s.Periode?.Id == p.Id)) { erreurs.Add(Rouge($"« {p.Libelle} » est à la fois à ajouter et à supprimer.")); continue; }
            if (periodes.All(x => x.Id != p.Id)) periodes.Add(p);
        }
        if (periodes.Count == 0) return retenues;
        var presentes = variantes.Select(x => x.Periode).ToList();
        if (!Continues(lignee.Periodes, presentes.Concat(periodes)))
        {
            erreurs.Add(Rouge("Les versions doivent prolonger la lignée sans trou : choisissez des périodes qui se suivent (RIG v2 n'active « Cloner » que pour une suite continue, OPE_HISTORISATION_ARTICLE.cs:104-110)."));
            return retenues;
        }
        if (codeSaisi.Length > 0 && periodes.Count > 1)
        {
            erreurs.Add(IssueGeste.Champ(SecHistorisation, ChCodeNouvelle, "Un seul code se saisit pour une seule version ajoutée : videz ce champ, chaque version prendra le préfixe de sa période."));
            return retenues;
        }
        var premiere = presentes.Min(p => p?.Id ?? 0);
        var ordre = periodes.Where(p => p.Id > premiere).OrderBy(p => p.Id).Concat(periodes.Where(p => p.Id < premiere).OrderByDescending(p => p.Id));
        var rattacher = CriteresConsultation.OuiNon(geste.Valeur(SecHistorisation, ChRattacher)) == true;
        var composantsOuvert = (await CompositionAsync(geste.Base, geste.Transaction, a.Id, ct)).Select(c => c.Code).ToList();
        foreach (var p in ordre)
        {
            var code = codeSaisi.Length > 0 ? codeSaisi : p.Prefixe + SansPrefixe(renomme ?? a.Code);
            if (codeSaisi.Length > 0 && !code.StartsWith(p.Prefixe, StringComparison.Ordinal))
            {
                erreurs.Add(IssueGeste.Champ(SecHistorisation, ChCodeNouvelle, $"Le code proposé, \"{code}\", doit obligatoirement commencer par le préfixe \"{p.Prefixe}\"."));
                continue;
            }
            if (code.Length > 18) { erreurs.Add(IssueGeste.Champ(SecHistorisation, ChCodeNouvelle, $"« {code} » : 18 caractères au plus (ARTCL_CODE_ARTICLE_RIG).")); continue; }
            if (!await CodeExisteAsync(geste, code, ct)) { retenues.Add(new(p, code, null)); continue; }
            // Le code existe : la recuperation d'un orphelin (GetUniqueCodeArticle :946-1019).
            var actif = await VersionActiveAsync(geste, code, ct);
            var champ = codeSaisi.Length > 0 ? ChCodeNouvelle : ChAjouter;
            if (actif is null)
                erreurs.Add(IssueGeste.Champ(SecHistorisation, champ, $"Le code \"{code}\" existe déjà en base sous une version en sommeil ou à venir. Impossible de créer une nouvelle version tant que cette version existe."));
            else if (!await CompatibleAsync(geste, a, actif, composantsOuvert, ct))
                erreurs.Add(IssueGeste.Champ(SecHistorisation, champ, $"Le code suggéré, \"{code}\", existe déjà dans la base de donnée. Ce code est déjà utilisé par un autre article."));
            else if (!rattacher)
                erreurs.Add(IssueGeste.Champ(SecHistorisation, champ, $"Le code suggéré, \"{code}\", existe déjà dans la base de donnée. Cochez « {ChRattacher} » pour rattacher l'article correspondant à la famille en cours (« {SansPrefixe(a.Code)} »), ou saisissez un autre code."));
            else retenues.Add(new(p, code, actif));
        }
        return retenues;
    }

    // ================================================================================================================ AJOUTER

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var type = CodeType(Cellule(geste, ColType));
        if (type is null) erreurs.Add(new(ColType, $"« {ColType} » est obligatoire : {Principal} (PR) ou {Titre} (TI)."));
        var titre = type == "TI";
        var code = Cellule(geste, ColCode)?.Trim() ?? "";
        // DUPLIQUER (RemplirGeneralData en duplication, frmArticle.frm:5368-5375) : la version copiee ; son code recopie devient « <code>_1 ».
        var copiee = geste.Demande.Ids.FirstOrDefault() is { } idCopie && CriteresConsultation.Entier(idCopie) is { } nCopie
            ? await ArticleAsync(geste.Base, geste.Transaction, nCopie, ct) : null;
        if (copiee is not null && code == copiee.Code) code += "_1";
        var lignee = await LigneeAsync(geste.Base, geste.Transaction, code.Length > 0 ? code : "\u0000", ct);
        PeriodeTarifaire? periode = null;
        if (geste.Valeur(SecVersions, ChPeriodeTarifaire) is { } saisiePeriode && saisiePeriode.Trim().Length > 0
            && !saisiePeriode.Trim().Equals(HorsPeriode, StringComparison.OrdinalIgnoreCase))
        {
            periode = TrouverPeriode(lignee.Periodes, saisiePeriode);
            if (periode is null) erreurs.Add(IssueGeste.Champ(SecVersions, ChPeriodeTarifaire, PeriodeInconnue(saisiePeriode, lignee.Periodes)));
        }
        if (code.Length == 0 || code == periode?.Prefixe) erreurs.Add(new(ColCode, CodeVide));
        else if (code.Length > 18) erreurs.Add(new(ColCode, $"« {ColCode} » : 18 caractères au plus ({code})."));
        else if (periode is not null && !code.StartsWith(periode.Prefixe, StringComparison.Ordinal))
            erreurs.Add(new(ColCode, $"Le code proposé, \"{code}\", doit obligatoirement commencer par le préfixe \"{periode.Prefixe}\"."));
        else if (await CodeExisteAsync(geste, code, ct)) erreurs.Add(new(ColCode, $"Le code article {code} existe déjà : RIG v2 le refuse (un code est unique)."));
        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? "";
        if (libelle.Length == 0) erreurs.Add(new(ColLibelle, LibelleVide));
        var application = geste.Maintenant.Date;
        if (Cellule(geste, ColPeriode) is { Length: > 0 } saisieDate)
        {
            if (DateSaisie(saisieDate) is not { } lue) erreurs.Add(new(ColPeriode, $"« {ColPeriode} » : date d'application illisible ({saisieDate})."));
            else if (copiee is not null && lue == copiee.Application.Date) { } // la date copiee : « dtDateAppli = Now » (:5374)
            else if (lue < geste.Maintenant.Date) erreurs.Add(new(ColPeriode, DatePassee));
            else application = lue;
        }
        var prix = 0m;
        if (Cellule(geste, ColPrix) is { Length: > 0 } saisie && !(titre && saisie.Trim() is "0" or "0.00" or "0,00"))
        {
            if (titre) erreurs.Add(new(ColPrix, TitreSansPrix));
            else if (CriteresConsultation.Montant(saisie) is not { } lu) erreurs.Add(new(ColPrix, $"« {ColPrix} » : montant illisible ({saisie})."));
            else prix = decimal.Round(lu, 2);
        }
        var charges = Array.Empty<ChargeLiee>();
        if (Cellule(geste, ColCharges) is { } saisieCharges)
        {
            if (titre && saisieCharges.Trim().Length > 0) erreurs.Add(new(ColCharges, "Un titre composé n'a pas de charges liées : elles sont portées par ses articles principaux (RIG v2)."));
            else if (!titre) charges = await ChargesAsync(geste, saisieCharges, erreurs, ct);
        }
        var reglages = await ReglagesAsync(geste, type ?? "PR", null, periode, erreurs, ct);
        // La nomenclature d'un principal duplique : le code copie (« cboCodeNomenclature.Text = txtReferenceArticle », :5371), sauf saisie.
        if (copiee is not null && !titre && (reglages.Nomenclature ?? "") == copiee.Nomenclature) reglages.Nomenclature = copiee.Code;

        // Le groupe saisi (Expresso), a defaut le groupe PR du taux le plus recent (PROC_ARTICLE.cs:115-117).
        var groupe = reglages.Groupe;
        if (groupe is null)
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) g.ARTGR_ID_ARTGR FROM v2.ARTICLE_GROUPE AS g INNER JOIN v2.ARTICLE_TVA AS t ON g.ARTGR_ID_ARTTV = t.ARTTV_ID_ARTTV
                WHERE g.ARTGR_TYPE_ARTICLE = 'PR' ORDER BY t.ARTTV_DATE_APPLICATION DESC
                """, ct);
            if (await r.ReadAsync(ct)) groupe = r.GetInt32(0);
        }
        if (groupe is null && erreurs.Count == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(SecVersions, ChGroupe, "Aucun groupe de TVA des articles principaux (ARTICLE_GROUPE) : RIG v2 ne peut pas rattacher l'article à sa TVA. Créez-en un dans « Groupes d'articles » (type PR)."));
        var agent = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        if (agent is null && erreurs.Count == 0 && await AuteurObligatoireAsync(geste, ct))
            return IssueGeste.Refuser("Votre compte n'a pas d'utilisateur RIG v2 : l'article ne peut pas porter son auteur (ARTCL_ID_UTLST).");
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());

        var valeurs = new Dictionary<string, object?>
        {
            ["ARTCL_CODE_ARTICLE_RIG"] = code, ["ARTCL_CODE_ARTICLE_GREFFE"] = code, ["ARTCL_LIBELLE"] = libelle, ["ARTCL_PRIX_UHT"] = prix,
            ["ARTCL_TYPE_ARTICLE"] = type, ["ARTCL_DATE_APPLICATION"] = application, ["ARTCL_STATUT"] = "A",
            ["ARTCL_DATE_CREATION"] = geste.Maintenant, ["ARTCL_ID_UTLST"] = agent, ["ARTCL_ID_ARTGR"] = groupe,
            ["ARTCL_HUISSIER"] = false, ["ARTCL_REGROUPE_FACTURE"] = false,
        };
        if (reglages.LibelleCompl is { Length: > 0 } compl) valeurs["ARTCL_LIBELLE_COMPL"] = compl;
        if (reglages.Nomenclature is { Length: > 0 } nomenclature) valeurs["ARTCL_NOMENCLATURE"] = nomenclature;
        if (reglages.CategorieChange) valeurs["ARTCL_ID_ARTCA"] = reglages.Categorie;
        foreach (var (colonne, valeur) in reglages.Divers) valeurs[colonne] = valeur;
        if (reglages.NbTxChange) valeurs["ARTCL_NB_TX_BASE"] = reglages.NbTx;
        if (reglages.NbTxFraisChange) valeurs["ARTCL_NB_TX_BASE_FRAIS"] = reglages.NbTxFrais;
        var nouveau = await geste.InsererAsync("v2.ARTICLE", "ARTCL_ID_ARTCL", valeurs, ct);
        if (charges.Length > 0) await LierChargesAsync(geste, nouveau, charges.Select(c => (c.Id, 1)).ToArray(), remplacer: false, ct);
        if (reglages.Composants is { Count: > 0 } composants) await ComposerAsync(geste, nouveau, composants.Select(c => (c.Article.Id, c.Quantite)).ToArray(), remplacer: false, ct);
        // Une seule demande en creation : la composition et les charges d'un article neuf n'en ecrivent pas (« if (!ModeCreation) », :382, :399).
        if ((await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, $"Création de l'article {code}", null, ct)).Refus is { } refus) return IssueGeste.Refuser(refus);

        var id = nouveau.ToString(CultureInfo.InvariantCulture);
        var codes = charges.Select(c => c.Code).ToArray();
        var prixAffiche = titre ? reglages.Composants?.Sum(c => c.Quantite * c.Article.Prix) ?? 0m : prix;
        var trace = new TraceGeste("reglage", $"l'article tarifaire {code}", id, "a cree", null,
            new { Code = code, Type = type, Libelle = libelle, PrixHt = CriteresConsultation.MontantFiche(prixAffiche), Application = FormeLigne.Date(application), Charges = string.Join(", ", codes),
                  Composants = string.Join(", ", reglages.Composants?.Select(c => $"{c.Quantite} x {c.Article.Code}") ?? []) });
        return IssueGeste.Ecrit($"Article {code} créé{(copiee is not null ? $" (copie de {copiee.Code})" : "")} : {libelle}, {CriteresConsultation.Euros(prixAffiche)} HT, applicable {Periode(application)}"
            + (codes.Length > 0 ? $", charges liées : {string.Join(", ", codes)}" : "")
            + (reglages.Composants is { Count: > 0 } cps ? $", composé de {string.Join(", ", cps.Select(c => $"{c.Quantite} x {c.Article.Code}"))}" : "") + "."
            + (reglages.ComposantEnSommeil ? $" Attention : {AvertissementSommeil}" : ""), [id], trace);
    }

    // ================================================================================================================ SUPPRIMER

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(id) is not { } n || await ArticleAsync(geste.Base, geste.Transaction, n, ct) is not { } a)
            return IssueGeste.Refuser($"Article introuvable dans la base du greffe ({id}).");
        var lignee = await LigneeAsync(geste.Base, geste.Transaction, a.Code, ct);
        var versions = await VersionsChargeesAsync(geste.Base, geste.Transaction, a, lignee, geste.Maintenant, ct);
        var motifs = new List<string>();
        foreach (var v in versions)
        {
            if (await UtilisationsAsync(geste.Base, geste.Transaction, v.Code, ct) is var usages and > 0)
                motifs.Add($"{v.Code} est facturé ({usages} ligne{(usages > 1 ? "s" : "")})");
            else if (await TitreDeAsync(geste, v.Id, ct) is { } t) motifs.Add($"{v.Code} compose le titre {t}");
        }
        if (motifs.Count > 0)
            return IssueGeste.Refuser(IssueGeste.Ligne(id, $"L'article ne se supprime pas : {string.Join(" ; ", motifs)}. RIG v2 ne supprime que des versions jamais facturées (OPE_DONNEES_SPECIFIQUES.cs:406-409)."));

        var demandes = new List<string>();
        foreach (var lien in lignee.Liens)
        {
            await geste.EcrireAsync("DELETE FROM v2.ARTICLE_CORRESP WHERE ARTCO_ID_ARTCO = @id", ct, new SqlParameter("@id", lien.Id));
            demandes.Add($"Suppression du lien entre articles {lien.Base} -> {lien.Corresp}");
        }
        foreach (var v in versions)
        {
            await SupprimerVersionAsync(geste, v.Id, ct);
            demandes.Add($"Suppression de l'article {v.Code}");
        }
        foreach (var nom in demandes)
            if ((await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus, nom, null, ct)).Refus is { } refus) return IssueGeste.Refuser(refus);
        var trace = new TraceGeste("reglage", $"l'article tarifaire {a.Code}", id, "a supprime",
            new { Versions = string.Join(", ", versions.Select(v => v.Code)), a.Libelle }, null);
        return IssueGeste.Ecrit($"Article {a.Code} supprimé : {versions.Count} version{(versions.Count > 1 ? "s" : "")} ({string.Join(", ", versions.Select(v => v.Code))}).", [id], trace);
    }

    // ================================================================================================================ LES SECTIONS COMMUNES

    /// <summary>Les champs que l'ajout et la modification controlent de la meme facon : identification, categorie et parametres divers,
    /// taux de base, composition d'un titre. <paramref name="a"/> : la version modifiee (null en creation).</summary>
    private static async Task<Reglages> ReglagesAsync(GesteEnCours geste, string type, ArticleLu? a, PeriodeTarifaire? periode, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var titre = type == "TI";
        var r = new Reglages();
        if (geste.Valeur(SecIdentification, ChLibelleCompl) is { } compl)
        {
            if (compl.Trim().Length > 255) erreurs.Add(IssueGeste.Champ(SecIdentification, ChLibelleCompl, $"« {ChLibelleCompl} » : 255 caractères au plus (la saisie en a {compl.Trim().Length})."));
            else r.LibelleCompl = compl.Trim();
        }
        if (geste.Valeur(SecIdentification, ChNomenclature) is { } nomenclature && nomenclature.Trim() != (a?.Nomenclature ?? ""))
        {
            if (titre && nomenclature.Trim().Length > 0) erreurs.Add(IssueGeste.Champ(SecIdentification, ChNomenclature, "Un titre composé n'a pas de nomenclature : RIG v2 ne la montre que pour un article principal."));
            else if (nomenclature.Trim().Length > 18) erreurs.Add(IssueGeste.Champ(SecIdentification, ChNomenclature, $"« {ChNomenclature} » : 18 caractères au plus (ARTCL_NOMENCLATURE)."));
            else r.Nomenclature = nomenclature.Trim();
        }

        // La categorie et les parametres divers.
        if (geste.Valeur(SecDivers, ChCategorie) is { } categorie)
        {
            var (trouvee, refus) = await CategorieAsync(geste, categorie, ct);
            if (refus is not null) erreurs.Add(IssueGeste.Champ(SecDivers, ChCategorie, refus));
            else { r.CategorieChange = true; r.Categorie = trouvee; }
        }
        if (geste.Valeur(SecDivers, ChCopier) is { } source && source.Trim().Length > 0)
        {
            if (await DerniereVersionAsync(geste.Base, geste.Transaction, source.Trim(), ct) is not { } modele)
                erreurs.Add(IssueGeste.Champ(SecDivers, ChCopier, $"Aucun article de code « {source.Trim()} » dans la base du greffe : ses réglages ne se copient pas."));
            else foreach (var (_, colonne) in Divers) r.Divers[colonne] = modele.Divers.GetValueOrDefault(colonne);
        }
        foreach (var (libelle, colonne) in Divers)
        {
            if (geste.Valeur(SecDivers, libelle) is not { } saisie) continue;
            var v = saisie.Trim();
            if (v == (a?.Divers.GetValueOrDefault(colonne) ?? "") && !r.Divers.ContainsKey(colonne)) continue;
            if (v.Length == 0) { r.Divers[colonne] = null; continue; }
            var connues = await ValeursConnuesAsync(geste, colonne, ct);
            if (connues.FirstOrDefault(c => c.Equals(v, StringComparison.OrdinalIgnoreCase)) is { } connue) r.Divers[colonne] = connue;
            else erreurs.Add(IssueGeste.Champ(SecDivers, libelle, $"« {v} » n'est pas une valeur de « {libelle} » du greffe (RIG v2 propose celles que ses articles portent : {(connues.Count > 0 ? string.Join(", ", connues.Take(12)) + (connues.Count > 12 ? "…" : "") : "aucune")}) ; videz le champ pour n'en mettre aucune."));
        }

        // Les nombres de taux de base (un principal).
        (bool, double?) Nombre(string libelle, double? actuel)
        {
            if (geste.Valeur(SecTauxBase, libelle) is not { } s || s.Trim() == (actuel is { } x ? x.ToString("0.##", CultureInfo.InvariantCulture) : "")) return (false, null);
            if (titre && s.Trim().Length > 0) { erreurs.Add(IssueGeste.Champ(SecTauxBase, libelle, "Un titre composé n'a pas de taux de base propre : ce sont ceux de ses composants.")); return (false, null); }
            if (s.Trim().Length == 0) return (true, null);
            if (CriteresConsultation.Montant(s) is { } m && m >= 0) return (true, (double)m);
            erreurs.Add(IssueGeste.Champ(SecTauxBase, libelle, $"« {libelle} » se saisit en chiffres (« 1,5 ») : « {s.Trim()} »."));
            return (false, null);
        }
        // Le groupe de TVA de la version (frmArticle.frm d'Expresso : grdGroupe, LitGroupe).
        if (geste.Valeur(SecVersions, ChGroupe) is { } saisieGroupe)
        {
            var groupes = await GroupesPrincipauxAsync(geste.Base, geste.Transaction, ct);
            var v = saisieGroupe.Trim();
            var actuel = groupes.FirstOrDefault(g => g.Id == a?.IdGroupe).Nom;
            if (v.Length == 0) erreurs.Add(IssueGeste.Champ(SecVersions, ChGroupe, GroupeObligatoire));
            else if (actuel is not null && v.Equals(actuel, StringComparison.OrdinalIgnoreCase)) { }
            else if (groupes.Where(g => g.Nom.Equals(v, StringComparison.OrdinalIgnoreCase)).ToList() is [var choisi]) r.Groupe = choisi.Id;
            else erreurs.Add(IssueGeste.Champ(SecVersions, ChGroupe, $"« {v} » n'est pas un groupe d'articles principaux du greffe{(groupes.Count(g => g.Nom.Equals(v, StringComparison.OrdinalIgnoreCase)) > 1 ? " (plusieurs groupes portent ce nom : renommez-les dans « Groupes d'articles »)" : "")} : {(groupes.Count > 0 ? string.Join(", ", groupes.Select(g => $"{g.Nom} ({g.Tva})")) : "aucun")}."));
        }
        (r.NbTxChange, r.NbTx) = Nombre(ChNbTxBase, a?.NbTxBase);
        (r.NbTxFraisChange, r.NbTxFrais) = Nombre(ChNbTxBaseFrais, a?.NbTxBaseFrais);

        // La composition d'un titre.
        if (geste.Valeur(SecComposition, ChComposants) is { } saisieComposants)
        {
            if (!titre)
            {
                if (saisieComposants.Trim().Length > 0) erreurs.Add(IssueGeste.Champ(SecComposition, ChComposants, "Un article principal n'a pas de composition : seul un titre composé se compose d'articles."));
            }
            else r.Composants = await ComposantsAsync(geste, saisieComposants, periode, r, erreurs, ct);
        }
        return r;
    }

    /// <summary>« 2 x 26-1, 26-9 » : chaque composant un article principal du greffe (sa derniere version), quantite entiere d'au moins 1,
    /// de la periode du titre ou hors lignee (ULT_COMBO_ARTICLE_PERIOD.cs:63-73) ; en rouge sinon.</summary>
    private static async Task<List<(ArticleLu, int)>> ComposantsAsync(GesteEnCours geste, string saisie, PeriodeTarifaire? periode, Reglages r,
                                                                     List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var lus = new List<(ArticleLu, int)>();
        var refus = new List<string>();
        foreach (var morceau in Morceaux(saisie))
        {
            // « 2 x CODE » (la quantite d'abord : un code peut contenir un x, « 26-REFX »), ou « CODE » seul pour une quantite de 1.
            var m = System.Text.RegularExpressions.Regex.Match(morceau, @"^(\d+)\s*[xX×*]\s*(\S.*)$");
            var (quantite, code) = m.Success ? (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value.Trim()) : (1, morceau);
            if (quantite < 1) { refus.Add($"{code} : quantité {quantite} (1 au moins)"); continue; }
            if (await DerniereVersionAsync(geste.Base, geste.Transaction, code, ct) is not { Type: "PR" } composant)
            {
                refus.Add($"{code} n'est pas un article principal du greffe");
                continue;
            }
            if (periode is not null && await LigneeAsync(geste.Base, geste.Transaction, composant.Code, ct) is { Liens.Count: > 0 } lc && lc.PeriodeDe(composant.Code)?.Id != periode.Id)
            {
                refus.Add($"{code} est un article de « {lc.PeriodeDe(composant.Code)?.Libelle ?? HorsPeriode} », pas de « {periode.Libelle} » comme le titre");
                continue;
            }
            if (composant.Statut == "S") r.ComposantEnSommeil = true;
            var deja = lus.FindIndex(x => x.Item1.Id == composant.Id);
            if (deja >= 0) lus[deja] = (composant, lus[deja].Item2 + quantite); else lus.Add((composant, quantite));
        }
        if (refus.Count > 0)
            erreurs.Add(IssueGeste.Champ(SecComposition, ChComposants, $"{string.Join(" ; ", refus)} (saisissez « 2 x CODE, CODE » : un article principal par code, quantité entière)."));
        return lus;
    }

    /// <summary>La categorie saisie (son libelle ou son numero, ARTICLE_CATEGORIE) ; « Aucune catégorie » ou vide : NULL.</summary>
    private static async Task<(int? Id, string? Refus)> CategorieAsync(GesteEnCours geste, string saisie, CancellationToken ct)
    {
        var v = saisie.Trim();
        if (v.Length == 0 || v.Equals(AucuneCategorie, StringComparison.OrdinalIgnoreCase)) return (null, null);
        if (!await TableAsync(geste.Base, geste.Transaction, "v2.ARTICLE_CATEGORIE", ct)) return (null, "La base du greffe n'a pas de catégories d'articles (ARTICLE_CATEGORIE).");
        var toutes = new List<(int Id, string Libelle)>();
        await using (var r = await geste.LireAsync("SELECT ARTCA_ID_ARTCA, ISNULL(ARTCA_LIBELLE, '') FROM v2.ARTICLE_CATEGORIE ORDER BY ARTCA_ID_ARTCA", ct))
            while (await r.ReadAsync(ct)) toutes.Add((r.GetInt32(0), r.GetString(1).Trim()));
        var t = toutes.FirstOrDefault(c => c.Libelle.Equals(v, StringComparison.OrdinalIgnoreCase) || c.Id.ToString(CultureInfo.InvariantCulture) == v);
        if (t.Libelle is not null) return (t.Id, null);
        return (null, $"« {v} » n'est pas une catégorie du greffe : {string.Join(", ", toutes.Select(c => c.Libelle))}, ou « {AucuneCategorie} ».");
    }

    /// <summary>Les valeurs que les articles du greffe portent dans <paramref name="colonne"/> (« select distinct … where … is not null »,
    /// OPE_DONNEES_ADDITIONNELLES.cs:42).</summary>
    private static async Task<List<string>> ValeursConnuesAsync(GesteEnCours geste, string colonne, CancellationToken ct)
    {
        if (Divers.All(d => d.Colonne != colonne)) throw new ArgumentException($"Colonne inconnue : {colonne}.", nameof(colonne));
        var valeurs = new List<string>();
        await using var r = await geste.LireAsync($"SELECT DISTINCT RTRIM({colonne}) FROM v2.ARTICLE WHERE {colonne} IS NOT NULL AND RTRIM({colonne}) <> '' ORDER BY 1", ct);
        while (await r.ReadAsync(ct)) valeurs.Add(r.GetString(0));
        return valeurs;
    }

    // ================================================================================================================ LES CHARGES

    /// <summary>Les charges saisies (« 840, 801 ») : chacune la derniere version ACTIVE de son code BO, IN ou D* (ChargesDispo,
    /// PROC_ARTICLE.cs:159), une seule fois ; un code inconnu, en sommeil ou qui n'est pas une charge est refuse en rouge.</summary>
    private static async Task<ChargeLiee[]> ChargesAsync(GesteEnCours geste, string? saisie, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var lues = new List<ChargeLiee>();
        var inconnues = new List<string>();
        foreach (var code in Morceaux(saisie ?? "").Distinct(StringComparer.Ordinal))
        {
            if (await ChargeDisponibleAsync(geste, code, ct) is { } idCharge) lues.Add(new ChargeLiee(idCharge, code));
            else inconnues.Add(code);
        }
        if (inconnues.Count > 0)
            erreurs.Add(new(ColCharges, $"{string.Join(", ", inconnues)} : {(inconnues.Count > 1 ? "ces codes ne sont pas des charges actives" : "ce code n'est pas une charge active")} du greffe (BODACC, INPI ou débours, « Charges »)."));
        return [.. lues.OrderBy(c => c.Code, StringComparer.Ordinal)];
    }

    private static async Task<int?> ChargeDisponibleAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ARTCL_ID_ARTCL FROM v2.ARTICLE
            WHERE ARTCL_CODE_ARTICLE_RIG = @code AND (ARTCL_TYPE_ARTICLE IN ('BO', 'IN') OR ARTCL_TYPE_ARTICLE LIKE 'D%') AND ARTCL_STATUT = 'A'
            ORDER BY ARTCL_DATE_APPLICATION DESC, ARTCL_ID_ARTCL DESC
            """, ct, new SqlParameter("@code", code));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>Les charges de la version <paramref name="id"/> pour une version clonee (:806-819) : une par code (la plus recente,
    /// DedupChargesParCode), a la derniere version active de son code quand elle existe, sa quantite gardee.</summary>
    private static async Task<(int Id, int Quantite)[]> ChargesDeLaVersionAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        var liens = new List<(int Fils, int Quantite, string Code)>();
        await using (var r = await geste.LireAsync("""
            SELECT c.X_ARTCP_ID_ARTCL_FILS, c.X_ARTCP_QUANTITE, f.ARTCL_CODE_ARTICLE_RIG FROM v2.ARTICLE_COMPOSITION AS c JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id AND f.ARTCL_TYPE_ARTICLE NOT IN ('PR', 'TI') ORDER BY f.ARTCL_DATE_APPLICATION DESC, ISNULL(c.X_ARTCP_CLASSEMENT, 0)
            """, ct, new SqlParameter("@id", id)))
            while (await r.ReadAsync(ct)) liens.Add((r.GetInt32(0), r.IsDBNull(1) ? 1 : r.GetInt32(1), r.GetString(2).Trim()));
        var retenues = new List<(int, int)>();
        foreach (var g in liens.GroupBy(l => l.Code, StringComparer.Ordinal))
            retenues.Add((await ChargeDisponibleAsync(geste, g.Key, ct) ?? g.First().Fils, g.First().Quantite));
        return [.. retenues];
    }

    /// <summary>DoSauveAfterEtape (PROC_ARTICLE.cs:398-408) : les liens vers des charges supprimes (en modification), puis les liens choisis
    /// inseres, rang dans l'ordre (ChargesAppliquees_CollectionChanged, :445-470).</summary>
    private static async Task LierChargesAsync(GesteEnCours geste, int idArticle, (int Id, int Quantite)[] charges, bool remplacer, CancellationToken ct)
    {
        if (remplacer)
            await geste.EcrireAsync("""
                DELETE FROM v2.ARTICLE_COMPOSITION WHERE X_ARTCP_ID_ARTCL_PERE = @id
                    AND X_ARTCP_ID_ARTCL_FILS IN (SELECT ARTCL_ID_ARTCL FROM v2.ARTICLE WHERE ARTCL_TYPE_ARTICLE NOT IN ('PR', 'TI'))
                """, ct, new SqlParameter("@id", idArticle));
        var rang = 0;
        foreach (var (fils, quantite) in charges)
            await geste.EcrireAsync("""
                INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE, X_ARTCP_CLASSEMENT) VALUES (@pere, @fils, @q, @rang)
                """, ct, new SqlParameter("@pere", idArticle), new SqlParameter("@fils", fils), new SqlParameter("@q", quantite), new SqlParameter("@rang", ++rang));
    }

    /// <summary>La composition d'un titre (:381-397) : les liens vers des articles principaux ou titres supprimes (en modification), puis les
    /// composants inseres, quantite et rang dans l'ordre saisi (AddNewComponentArticle, :866-882).</summary>
    private static async Task ComposerAsync(GesteEnCours geste, int idTitre, (int Id, int Quantite)[] composants, bool remplacer, CancellationToken ct)
    {
        if (remplacer)
            await geste.EcrireAsync("""
                DELETE FROM v2.ARTICLE_COMPOSITION WHERE X_ARTCP_ID_ARTCL_PERE = @id
                    AND X_ARTCP_ID_ARTCL_FILS IN (SELECT ARTCL_ID_ARTCL FROM v2.ARTICLE WHERE ARTCL_TYPE_ARTICLE IN ('PR', 'TI'))
                """, ct, new SqlParameter("@id", idTitre));
        var rang = 0;
        foreach (var (fils, quantite) in composants)
            await geste.EcrireAsync("""
                INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE, X_ARTCP_CLASSEMENT) VALUES (@pere, @fils, @q, @rang)
                """, ct, new SqlParameter("@pere", idTitre), new SqlParameter("@fils", fils), new SqlParameter("@q", quantite), new SqlParameter("@rang", ++rang));
    }

    // ================================================================================================================ LES VERSIONS

    /// <summary>La version clonee (AppendCloneArticle :720-738) : toutes les colonnes de la voisine (Article.Copie), son code, la date
    /// d'application et de creation du jour, l'agent.</summary>
    private static async Task<int> CloneAsync(GesteEnCours geste, int idVoisine, string code, int? agent, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, object?>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync("SELECT * FROM v2.ARTICLE WHERE ARTCL_ID_ARTCL = @id", ct, new SqlParameter("@id", idVoisine)))
        {
            await r.ReadAsync(ct);
            for (var i = 0; i < r.FieldCount; i++)
                if (r.GetName(i) != "ARTCL_ID_ARTCL") valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        }
        valeurs["ARTCL_CODE_ARTICLE_RIG"] = code;
        valeurs["ARTCL_CODE_ARTICLE_GREFFE"] = code;
        valeurs["ARTCL_DATE_APPLICATION"] = geste.Maintenant.Date;
        valeurs["ARTCL_DATE_CREATION"] = geste.Maintenant;
        if (agent is not null) valeurs["ARTCL_ID_UTLST"] = agent;
        return await geste.InsererAsync("v2.ARTICLE", "ARTCL_ID_ARTCL", valeurs, ct);
    }

    /// <summary>La version d'un composant pour la periode <paramref name="p"/> (Article.GetCorrectVersion, Article.cs:886-908) : hors lignee, sa
    /// derniere version applicable ; sinon le code de la lignee pour la periode (la BASE du premier lien pour la premiere periode, le CORRESP du
    /// lien de la periode sinon), a sa derniere version applicable et active ; null : le composant est ignore.</summary>
    private static async Task<ArticleLu?> VersionPourPeriodeAsync(GesteEnCours geste, string code, PeriodeTarifaire p, IReadOnlyList<PeriodeTarifaire> periodes, CancellationToken ct)
    {
        var lignee = await LigneeAsync(geste.Base, geste.Transaction, code, ct);
        string? cible = code;
        if (lignee.Liens.Count > 0)
            cible = p.Id == periodes.Min(x => x.Id) ? lignee.Liens[0].Base
                : lignee.Liens.Where(l => l.Periode == p.Id).ToList() is [var seul] ? seul.Corresp : null;
        return cible is null ? null : await VersionActiveAsync(geste, cible, ct);
    }

    /// <summary>La derniere version applicable et active d'un code (Article.GetArticle(code, DateTime.Now) : date d'application passee, statut A).</summary>
    private static async Task<ArticleLu?> VersionActiveAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        int? id = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ARTCL_ID_ARTCL FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @c AND ARTCL_DATE_APPLICATION <= @m AND ARTCL_STATUT = 'A'
            ORDER BY ARTCL_DATE_APPLICATION DESC, ARTCL_ID_ARTCL DESC
            """, ct, new SqlParameter("@c", code), new SqlParameter("@m", geste.Maintenant)))
            if (await r.ReadAsync(ct)) id = r.GetInt32(0);
        return id is { } v ? await ArticleAsync(geste.Base, geste.Transaction, v, ct) : null;
    }

    /// <summary>Un article existant rattachable a la lignee (GetUniqueCodeArticle :955-969) : meme type, meme categorie, et chacun des
    /// composants de l'article ouvert retrouve parmi les siens (au code pres, toutes versions confondues).</summary>
    private static async Task<bool> CompatibleAsync(GesteEnCours geste, ArticleLu ouvert, ArticleLu existant, List<string> composantsOuvert, CancellationToken ct)
    {
        if (existant.Type != ouvert.Type || existant.IdCategorie != ouvert.IdCategorie) return false;
        if (composantsOuvert.Count == 0) return true;
        var siens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in await CompositionAsync(geste.Base, geste.Transaction, existant.Id, ct))
        {
            var lc = await LigneeAsync(geste.Base, geste.Transaction, c.Code, ct);
            foreach (var (code, _) in lc.Codes) siens.Add(code);
        }
        foreach (var code in composantsOuvert)
        {
            var lc = await LigneeAsync(geste.Base, geste.Transaction, code, ct);
            if (!lc.Codes.Any(x => siens.Contains(x.Code))) return false;
        }
        return true;
    }

    /// <summary>Une version supprimee (:327-337) : ses compositions et charges, sa ventilation de categorie, puis sa ligne.</summary>
    private static async Task SupprimerVersionAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await geste.EcrireAsync("DELETE FROM v2.ARTICLE_COMPOSITION WHERE X_ARTCP_ID_ARTCL_PERE = @id", ct, new SqlParameter("@id", id));
        await EffacerVentilationAsync(geste, id, ct);
        await geste.EcrireAsync("DELETE FROM v2.ARTICLE WHERE ARTCL_ID_ARTCL = @id", ct, new SqlParameter("@id", id));
    }

    private static async Task EffacerVentilationAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        if (await TableAsync(geste.Base, geste.Transaction, "v2.ARTICLE_VENTIL_CATEGORIE", ct))
            await geste.EcrireAsync("DELETE FROM v2.ARTICLE_VENTIL_CATEGORIE WHERE X_ARTVC_ID_ARTCL = @id", ct, new SqlParameter("@id", id));
    }

    private static async Task CopierVentilationAsync(GesteEnCours geste, int source, int cible, CancellationToken ct)
    {
        if (await TableAsync(geste.Base, geste.Transaction, "v2.ARTICLE_VENTIL_CATEGORIE", ct))
            await geste.EcrireAsync("""
                INSERT INTO v2.ARTICLE_VENTIL_CATEGORIE (X_ARTVC_ID_ARTCL, X_ARTVC_ID_ARTCA, X_ARTVC_TAUX_IMPUTATION)
                SELECT @cible, X_ARTVC_ID_ARTCA, X_ARTVC_TAUX_IMPUTATION FROM v2.ARTICLE_VENTIL_CATEGORIE WHERE X_ARTVC_ID_ARTCL = @source
                """, ct, new SqlParameter("@cible", cible), new SqlParameter("@source", source));
    }

    /// <summary>L'agent et l'heure d'un article dont les liens changent (« if (hasModifiedLinks) », :411-415).</summary>
    private static Task AuteurAsync(GesteEnCours geste, int id, int? agent, CancellationToken ct)
        => geste.EcrireAsync("UPDATE v2.ARTICLE SET ARTCL_DATE_CREATION = @m, ARTCL_ID_UTLST = ISNULL(@agent, ARTCL_ID_UTLST) WHERE ARTCL_ID_ARTCL = @id", ct,
            new SqlParameter("@m", geste.Maintenant), new SqlParameter("@agent", (object?)agent ?? DBNull.Value), new SqlParameter("@id", id));

    /// <summary>Le premier titre dont la version <paramref name="id"/> est un composant ; null s'il n'y en a pas.</summary>
    private static async Task<string?> TitreDeAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) p.ARTCL_CODE_ARTICLE_RIG FROM v2.ARTICLE_COMPOSITION AS c JOIN v2.ARTICLE AS p ON p.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_PERE
            WHERE c.X_ARTCP_ID_ARTCL_FILS = @id ORDER BY p.ARTCL_CODE_ARTICLE_RIG
            """, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : null;
    }

    private static async Task<bool> CodeExisteAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @code", ct, new SqlParameter("@code", code));
        await r.ReadAsync(ct);
        return r.GetInt32(0) > 0;
    }

    private static async Task<bool> AuteurObligatoireAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COLUMNPROPERTY(OBJECT_ID('v2.ARTICLE'), 'ARTCL_ID_UTLST', 'AllowsNull')", ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetInt32(0) == 0;
    }

    // ================================================================================================================ LES PERIODES

    /// <summary>Le code sans son prefixe de millesime (« 26-121-1 » -> « 121-1 » ; seul le segment de tete de deux chiffres, GetArticleCodeWithoudPrefix,
    /// ProcArticleExtensions.cs:33-43).</summary>
    internal static string SansPrefixe(string code)
    {
        var parts = code.Split('-').ToList();
        if (parts.Count > 1 && parts[0].Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out _)) parts.RemoveAt(0);
        return string.Join("-", parts);
    }

    /// <summary>La periode saisie : son libelle (« Tarif 2026 »), son annee (« 2026 ») ou « origine ».</summary>
    private static PeriodeTarifaire? TrouverPeriode(IReadOnlyList<PeriodeTarifaire> periodes, string saisie)
    {
        var v = saisie.Trim();
        return periodes.FirstOrDefault(p => p.Libelle.Equals(v, StringComparison.OrdinalIgnoreCase))
            ?? (v.Length == 4 && v.All(char.IsAsciiDigit) ? periodes.FirstOrDefault(p => p.Libelle.Contains(v, StringComparison.Ordinal)) : null)
            ?? (v.Equals("origine", StringComparison.OrdinalIgnoreCase) ? periodes.FirstOrDefault(p => p.Debut is null) : null);
    }

    private static string PeriodeInconnue(string saisie, IReadOnlyList<PeriodeTarifaire> periodes)
        => periodes.Count == 0
            ? "La base du greffe n'a pas de périodes tarifaires (ARTICLE_CORRESP_PERIODE)."
            : $"« {saisie.Trim()} » n'est pas une période tarifaire du greffe : {string.Join(", ", periodes.Select(p => p.Libelle))}.";

    /// <summary>Vrai si les periodes (« Hors-période » comprise, en tete) se suivent sans trou dans l'ordre chronologique
    /// (_IsDemandedSeriesContinuous, OPE_HISTORISATION_ARTICLE.cs:298-310).</summary>
    private static bool Continues(IReadOnlyList<PeriodeTarifaire> toutes, IEnumerable<PeriodeTarifaire?> choisies)
    {
        var chrono = toutes.OrderBy(p => p.Debut is null ? 0 : 1).ThenBy(p => p.Debut).Select(p => p.Id).ToList();
        var rangs = choisies.Select(p => p is null ? -1 : chrono.IndexOf(p.Id)).Distinct().Order().ToList();
        for (var i = 0; i < rangs.Count - 1; i++) if (rangs[i] + 1 != rangs[i + 1]) return false;
        return true;
    }

    /// <summary>« depuis le 01/01/2025 », « 2025-01-01 » ou « 01/01/2025 » : la date d'application saisie.</summary>
    private static DateTime? DateSaisie(string saisie)
        => CriteresConsultation.Date(saisie.Trim().Replace("depuis le ", "", StringComparison.Ordinal)) is { } d ? d.Date : null;

    private static IEnumerable<string> Morceaux(string saisie)
        => saisie.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
