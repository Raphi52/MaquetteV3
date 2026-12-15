using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Édition des tarifs » (PROC_ARTEDITTARIF) : « Visualiser » pose l'etat du tarif des articles affiches dans la FILE DES EDITIONS. Mode
/// d'emploi : EcrivainEcran.cs ; les articles et le calcul : LecteurEditionTarifs.cs (en tete) ; l'etat : EditionsEtatsV2.cs. Lot 15 du
/// plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6.
///
/// SOURCE (ancien RIG) : frmEditionTarif.cmdImprimer_Click (Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmEditionTarif.frm:230-276) -- le
/// bouton « Visualiser » (:35) : l'etat Crystal et son titre selon le type d'etat (:241-256), puis FrmCrystal.LancerEditionCrystal
/// (recordset, titre, etat) ; RIG v2 l'affiche a l'ecran, RIG v3 ne genere pas d'etat Crystal (EditionsEtatsV2, en tete) : il le pose dans
/// la file des editions (EditionsEtatsV2.PoserAsync, type FUSION_CRYSTAL, processus ARTEDITTARIF) avec son titre, son etat et sa requete.
/// L'ETAT ET SON TITRE (:241-256, au mot pres ; la date comme dtpDateAppplication.Value, jj/mm/aaaa) :
///   - Nomenclature : « Edition du tarif en vigueur le jj/mm/aaaa », Expresso_EditionTarifParArtclTxbase.rpt si le greffe compte en taux
///     de base (GRPAR_USE_TX_BASE, Form_Load :287-291), Expresso_EditionTarifParArtcl.rpt sinon ;
///   - Processus - Articles : « Relations Processus - Articles au jj/mm/aaaa », Expresso_EditionTarifParProc.rpt ;
///   - Articles - Processus : « Relations Articles - Processus au jj/mm/aaaa », Expresso_EditionTarifArtProc.rpt.
/// LA REQUETE (REQUETE de l'etat) relit EXACTEMENT les lignes editees : celles de la table ##EDITION_TARIF de RIG v2 (prix, TVA et TTC
/// calcules : LecteurEditionTarifs.RequeteEtat) pour les deux premiers, la requete de m_PreparerRecordset2 (:613-652) pour le troisieme,
/// limitees aux articles affiches, ECRITE DANS LE SCHEMA v2. DE LA BASE V3 et en texte complet (les criteres en valeurs : PourEtat), puis
/// RELUE ici telle quelle avant la pose : une requete fausse leve avant toute pose, et l'apercu de la V3 (« Visualiser » du tableau des
/// editions, ApercuEtatV2.LignesAsync) execute EXACTEMENT celle-ci, comme les autres etats (EcrivainComptesPc.cs, « v2: true »).
/// fix-ok: cause mesuree (lot 54 du plan-0b5d53ce, 12/12/2026) -- la requete posee portait les noms de RIG v2 sans schema (« FROM ARTICLE »)
/// et l'apercu rendait 500 « Invalid object name 'ARTICLE' » (journal du serveur, edition 4454724, capture c03).
/// NB_LIGNES : les lignes qu'elle rend (celles de l'etat) ; TOTAL : la somme des TTC des articles ; TOTAL_HT et TOTAL_TVA en plus (des
/// montants, EditionsEtatsV2.ListeParametre ; le nombre d'articles est dans le message et la trace).
/// CONTROLES, avant toute ecriture (un refus rougit son critere) :
///   1. les criteres lisibles : une date, un type et un type d'etat de la liste de RIG v2 (LecteurEditionTarifs.LireCriteres) ;
///   2. au moins un article : sinon « Aucun élément trouvé » (EditionsEtatsV2.AucunElement : RigCrystalReport.NbLignes == 0) ;
///   3. chaque article affiche est au tarif de ces criteres (relu par le meme calcul) -- sinon refus, rien n'est pose ;
///   4. l'etat a au moins une ligne : un etat par processus dont aucun processus n'ajoute les articles (aucune ULT ADD_ART, :324-343 et
///      :631-639) est vide, refuse « Aucun élément trouvé » comme RIG v2 -- jumeau : un article qu'un processus ajoute.
/// Les deux etats par processus lisent les modeles de processus de la base du greffe (MODELE_PROCESSUS, ADAPTATEUR_ULT...), que toute base
/// de RIG v2 porte (le moteur des processus les lit) : comme RIG v2, aucun controle de leur presence.
/// TRACE : famille « demande », « a cree », l'etat pose (titre, etat Crystal, nombre d'articles, total TTC).
/// NON REPRIS (nomme) : la case « Date d'application » que l'agent decoche (CheckBox = True, :115) laisse la date du jour dans RIG v2
/// (m_dtpInitialiser la decoche, :690 ; la valeur reste lue) -- RIG v3 lit la date saisie, celle du jour par defaut, comme RIG v2.
/// </summary>
internal sealed class EcrivainEditionTarifs : IEcrivainEcran
{
    // fix-ok: fichier neuf du lot 15, ecrit en plusieurs fois ; causes mesurees des retouches -- GRPAR_USE_TX_BASE est un sql_variant
    // (soc.ParametreGreffe.Valeur, SOC-003_reglages.sql:34 et :57) lu en entier comme toute case (LecteurParametresGreffe.cs:108), et la
    // requete de l'etat n'etait executee par aucun code de RIG v3 : elle est relue ici pour qu'une erreur de SQL ne parte pas dans la file ;
    // un nombre d'articles parmi les totaux sortait « 2.00 » (banc, Apres/PROC_ARTEDITTARIF.gestes bloc 1) : les totaux sont des montants ;
    // le refus « modeles absents » ne se jouait que sur une base sans modeles de processus (le banc d'avant) : les deux etats par processus
    // n'avaient jamais pose d'edition (avis du juge, 04/12/2026) ; le banc porte desormais ces modeles (PROC_ARTEDITTARIF.sql), comme RIG v2.
    public string Procedure => "PROC_ARTEDITTARIF";
    public string Ecran => "Édition des tarifs";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser", Processus = "ARTEDITTARIF";
    internal const string HorsTarif = "Un article affiché n'est plus au tarif de ces critères (en sommeil, remplacé par une version plus récente ou hors du filtre) : relisez la liste.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de l'édition des tarifs : RIG v2 n'a que « {Visualiser} ».");
        // 1. Les criteres.
        var (criteres, refusCritere) = LecteurEditionTarifs.LireCriteres(c => DemandeClotureeV2.Saisi(geste, c), geste.Maintenant);
        if (criteres is null) return IssueGeste.Refuser(refusCritere!.Message, [refusCritere]);
        var parProcessus = criteres.EtatEdite != LecteurEditionTarifs.EtatNomenclature;
        // 2. Au moins un article.
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);
        if (EditionsEtatsV2.Entiers(geste.Demande.Ids) is not { } ids) return IssueGeste.Refuser(HorsTarif);
        // 3. Chaque article au tarif de ces criteres (le meme calcul que la liste).
        var articles = await LecteurEditionTarifs.ArticlesAsync(geste.Base, geste.Transaction, criteres, ids, ct);
        if (articles.Count != ids.Length) return IssueGeste.Refuser(HorsTarif);

        var jour = EditionsEtatsV2.Jour(criteres.Jour);
        string titre, nomRpt, requete;
        if (criteres.EtatEdite == LecteurEditionTarifs.EtatArticlesProcessus)
        {
            (titre, nomRpt) = ($"Relations Articles - Processus au {jour}", "Expresso_EditionTarifArtProc.rpt");
            string[] codes = [.. articles.Select(a => a.Code)];
            requete = LecteurEditionTarifs.RequeteArticlesProcessus("v2.", codes);
        }
        else
        {
            if (parProcessus) (titre, nomRpt) = ($"Relations Processus - Articles au {jour}", "Expresso_EditionTarifParProc.rpt");
            else
            {
                var tauxDeBase = await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_USE_TX_BASE", ct) is { } v
                                 && Convert.ToInt32(v, CultureInfo.InvariantCulture) != 0;
                (titre, nomRpt) = ($"Edition du tarif en vigueur le {jour}",
                                   tauxDeBase ? "Expresso_EditionTarifParArtclTxbase.rpt" : "Expresso_EditionTarifParArtcl.rpt");
            }
            var categories = await DemandeClotureeV2.TableAsync(geste, "v2.ARTICLE_CATEGORIE", ct)
                             && await DemandeClotureeV2.TableAsync(geste, "v2.ARTICLE_VENTIL_CATEGORIE", ct);
            requete = LecteurEditionTarifs.PourEtat(LecteurEditionTarifs.RequeteEtat("v2.", criteres, ids, parProcessus, categories), criteres);
        }
        // 4. Les lignes de l'etat : la requete posee, relue telle quelle dans la base du greffe (la table ##EDITION_TARIF de RIG v2).
        var lignes = 0;
        await using (var r = await LecteurArticles.Lire(geste.Base, geste.Transaction, requete, ct))
            while (await r.ReadAsync(ct)) lignes++;
        if (lignes == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);
        var total = articles.Sum(a => a.Ttc);
        var etat = new EditionsEtatsV2.Etat(Processus, titre, nomRpt, requete, lignes, total, new Dictionary<string, decimal>
        {
            ["TOTAL_HT"] = articles.Sum(a => a.Ht), ["TOTAL_TVA"] = articles.Sum(a => a.Tva),
        });
        var id = await EditionsEtatsV2.PoserAsync(geste, etat, ct);

        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var nombre = $"{articles.Count} article{(articles.Count > 1 ? "s" : "")}";
        var trace = new TraceGeste("demande", $"l'édition « {titre} »", idTexte, "a cree", null,
            new { Etat = nomRpt, Articles = articles.Count, Total = total, File = "file des éditions" });
        // Le tableau des editions sous le message : « Visualiser » y ouvre l'etat (ApercuEtatV2, lot 47 du plan-0b5d53ce).
        return new IssueGeste.Fait($"{titre} : {nombre}, {CriteresConsultation.Euros(total)} TTC, placé dans la file des éditions.", [trace], [idTexte])
            { Editions = await EditionsPosees.LireAsync(geste, [id], ct) };
    }
}
