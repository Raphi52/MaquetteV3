using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

// fix-ok: cause mesurée (RIG_DEV, SELECT seul, 07/12/2026) : aucun article d'évènement pour NGFREQ ni CONVEXCLOT (CEP_ARTICLE vide), donc la facture
// de la requête ne sort d'aucun article : elle se saisit par ligne (« Articles »), comme le tableau de facturation de RIG v2 (OPE_ENROLEMENT_REQUETE.cs:776-790).
// fix-ok: cause mesurée (RIG_DEV, SELECT seul, 08/12/2026, évènement NGFREQ 1718574 de la référence : AUTRE + le demandeur) : le déposant de la pièce
// numérisée gardait celui du code (MANDATAIRE) à un acte qui a un lien ; corrigé par DeposantPieceDemandeurAsync (OPE_ENROLEMENT_REQUETE.cs:591-601), banc 8g.
// fix-ok: cause mesurée (RIG_DEV, SELECT seul, 08/12/2026 : PARTIE D de 498349 = PRT_ID_DSRCS 152771, PRT_ID_RPRTR 176119, PRT_ID_ADRBS 367080) : le demandeur
// saisi en texte libre ne liait aucune entité ; corrigé par DemandeurAsync (dossier RCS de son numéro de gestion), banc 8h-8i.

/// <summary>
/// L'ENRÔLEMENT SUR REQUÊTE des PC <c>Ids</c> du geste : le mode 2 de RIG v2 (eModeCloture.ENROLEMENT_SUR_REQUETE ; SOURCE
/// 2-3 Enrolement Requete\OPE_ENROLEMENT_REQUETE.cs : PC choisie par la recherche (:129-232), ValidationUnitaire (:540-882),
/// ValidationUnitaireSuite (:1021-1080), EditionsGlobales (:1150) ; PROC_CLOT.cs:94-107, :171-178 ; sMemoryTraitementsUNIQUEClotPC,
/// PROC_CLOT.cs:516-523 : la demande « Enrôl sur requête » du processus CLOT).
/// PAR PC : une requête saisie par PC, comme l'écran de RIG v2. PAR LOT : chaque PC cochée a SA ligne (date de saisine, acte, demandeur,
/// audience, classement, heure d'appel), et le résultat se lit ligne par ligne : une ligne fautive est rouge sur son champ, rien n'est écrit.
/// CONTRÔLES, avant toute écriture :
///   - le code affaire : CLOT_CODE_AFFAIRE, ou CLOT_CODE_AFFAIRE_AV2006 pour une PC ouverte avant le 1er janvier 2006 (PROC_CLOT.cs:94-107) ;
///     sa nature n'est PAS exigée en mode 2 (RIG v2 ne la contrôle qu'en mode 1, OPE_SELECT_PC.cs:1671) : elle est posée sur l'instance si le code
///     en a une (OPE_ENROLEMENT_REQUETE.cs:170) ; la convocation CLOT_EVE_PRO_CONV (PROC_CLOT.cs:171-178), exigée pour une requête du débiteur ;
///   - la PC : dans la sélection de la clôture (LectureCloture.AExaminer) ; verrouillée = décochée (OPE_SELECT_PC.Verifier, :1667-1683) ;
///   - la date de saisine de la requête (INSTN_DATE_SAISINE_GREFFE, obligatoire) ; l'acte de saisine (celui de la ligne, à défaut celui
///     du code affaire ; dans la base) ; le demandeur (obligatoire) ;
///   - l'audience d'appel, FACULTATIVE (OPE_APP_AFFAIRE sans obligation) : une date, avec son heure si elle est saisie ; une audience
///     trouvée une seule fois (AudienceDuJourAsync) ; le classement (défaut CLOT_SO_TYPECLA) ; l'heure d'appel (cinq caractères au plus) ;
///   - LA FACTURE (FACTURATION cochée, PC hors forfait) : PRÉPARÉE avant toute écriture, au compte de la PC, avec les articles de type I des
///     évènements de l'instance ET les articles saisis dans « Articles » (une ligne par article ; RIG v2 ouvre son tableau de facturation
///     quand aucun article ne vient des évènements, OPE_ENROLEMENT_REQUETE.cs:776-790) ; chaque article saisi doit se tarifer, sinon sa ligne
///     est rouge (FacturationV2.RefusArticleAsync) ; sans aucun article, un refus (PreparerFactureEnrolementAsync).
/// CE QUI S'ÉCRIT, par PC (OPE_ENROLEMENT_REQUETE.cs:760-882 ; EcrireInstanceEnrolementAsync) : l'affaire, l'instance (code affaire, nature,
/// acte, saisine = la date de la ligne, enrôlement = aujourd'hui, n° de rôle du type du code, répertoire JGAFF), ses parties (demandeur D, la
/// PC F et ses autres débiteurs F) ; la demande « CLOT » validée, liée à l'instance (2J) et à la PC (2P) ; l'appel à l'audience de la ligne ;
/// les évènements de création du code affaire, survenus le jour de l'enrôlement, et leurs éditions ; la CONVOCATION survenue (et ses éditions)
/// pour une requête du débiteur (PC ou DIR, LIEN_CODEACTEPROCE_ENTITEPC : RequeteDuDebiteurAsync, OPE_RESULTATS.cs:676-681), liée à la demande
/// (2V) ; le 4CLO de la PC survenu ; la facture ; puis le récapitulatif des enrôlements (CLOT_RECAP), comme RIG v2 (EditionsGlobales).
/// FAIT (lot 36) : un nombre d'articles qui compte les PARTIES se calcule sur les parties prévues (<see cref="PartieRequete"/>), comme la base
/// après écriture (banc EcransMainBaseCheck, Lot25 8e : « F » = 2, article 212 x2, une facture au compte de la PC).
/// FAIT (lot 36, 08/12/2026) : LA FACTURE SANS ARTICLE. RIG_DEV n'a AUCUN article pour NGFREQ ni CONVEXCLOT (CEP_ARTICLE vide, lu le 07/12/2026) : la
/// facture se saisit par ligne, dans « Articles » (le tableau de facturation de RIG v2, OPE_ENROLEMENT_REQUETE.cs:776-790). Écart gardé : la V3
/// AJOUTE ces articles à ceux de l'évènement, elle ne retire pas un article de l'évènement comme le tableau ouvert de RIG v2 le permet.
/// CE QUI RESTE NON REPRIS (lot 36, 08/12/2026) -- comparé à la référence 2026F00688 de RIG_DEV (SELECT seul, 07 et 08/12/2026) :
///   - LE DEMANDEUR, REPRIS pour un acte SANS liste d'entités (Q, QAD) : le numéro de gestion de son DOSSIER RCS (rec.DossierRcs, unique) est résolu
///     par DemandeurAsync en PARTIE D : désignation, civilité (PM pour une entreprise), adresse de l'établissement référent, dossier et entreprise de la base
///     (InjonctionsIsurv.DossierAsync). La référence : dossier 152771 (2017B00581), entreprise 176119, adresse 367080, civilité PM. RIG v2 lie de même
///     l'entité saisie à la main (ActeSaisine_ChangementValeur, OPE_ENROLEMENT_REQUETE.cs:309-353). NON REPRIS : (a) un acte À LISTE (QLI : LIQ;LQJ;MDJ;RDC;MJ),
///     où RIG v2 n'accepte que les entités de la PC (GetPartiesPossiblesFromPC, Instance.cs:1430) : la V3 accepte tout dossier de la base (écart) ;
///     (b) une entité sans dossier RCS (non-inscrit, personne physique) : la V3 la refuse en rouge, faute de lecture.
///   - LA PIÈCE NUMÉRISÉE : son DÉPOSANT est repris (DeposantPieceDemandeurAsync, banc 8g) : à un acte qui a un lien d'entité, le déposant de l'évènement
///     de création avec pièce est « AUTRE » et son nom est celui du demandeur (OPE_ENROLEMENT_REQUETE.cs:591-601). NON REPRIS : le DOCUMENT numérisé lui-même
///     (DocOcChoisi, OPE_ENROLEMENT_REQUETE.cs:610-617 et :651-660) : RIG v2 ne l'édite que si l'agent a numérisé la requête ; la numérisation (scanner, OCR)
///     et la GED (VIDIGED_INDEX) sont un service externe que la V3 n'appelle pas ;
///   - L'ÉDITION « FICHE INSTANCE » (3801_FICHE_INSTANCE, EDIT_INS, sur l'instance) : LE MÉCANISME EST REPRIS (les éditions de l'évènement de création, comme
///     RIG v2 : EvenementProcedure.CreateDemandeEdition, CEP_EDITION de type I ; NGFREQ 1637 dans RIG_DEV), prouvé au BANC (cas 8j : une DEMANDE_EDITION
///     3801_FICHE_INSTANCE par instance). NON CONSTATÉ SUR LA COPIE DE DEV : son enrôlement du 08/12 n'annonce aucune édition d'évènement (message « en file »
///     absent). Hypothèse non vérifiée : la copie n'a pas les lignes CEP_EDITION / PARAMETRE_EDITION de RIG_DEV (la recopie V3 ne les reprend pas, Serveur/Recopie).
/// TRACE : famille « affaire », « a cree » par instance (et l'appel) ; famille « demande », le récapitulatif ; famille « facture », la facture.
/// </summary>
public static partial class EcritureCloture
{
    /// <summary>La donnée d'une PC lue pour son instance : sa date d'ouverture (le code affaire, PROC_CLOT.cs:94-107), la désignation du débiteur
    /// principal (PRCLL_NOM_DEBITEUR_PRINCIPAL), son adresse, son dossier RCS, son non-inscrit et son répertoire (Instance.cs:1437-1463).</summary>
    private sealed record DonneesPc(DateTime? Ouverture, string? DebiteurPrincipal, int? Adresse, int? Dossier, int? NonInscrit, int? Repertoire);

    /// <summary>La requête d'une PC, une ligne du lot : la PC, son compte (DepotsPcV2.Pc), son code affaire, son acte, sa date de saisine, son demandeur,
    /// son audience (null : aucun appel), son classement, son heure d'appel, ses données, et si c'est une requête du débiteur (sa convocation), et les
    /// articles saisis de sa facture (« Articles », vides si la facture n'est pas demandée).</summary>
    private sealed record RequetePc(Pc Pc, DepotsPcV2.Pc Depot, CodeAffaireSo Code, string Acte, DateTime Saisine, DemandeurRequete Demandeur,
                                    AudienceChoisie? Audience, string Classement, string? HeureAppel, bool DuDebiteur, DonneesPc Donnees,
                                    IReadOnlyList<FacturationV2.ArticleDemande> Articles);

    /// <summary>Le demandeur d'une requête : le dossier RCS de son numéro de gestion (rec.DossierRcs), lu dans la base comme une entité (RIG v2 lie la partie
    /// D à l'entité saisie, OPE_ENROLEMENT_REQUETE.cs:309-353) : sa désignation, sa civilité (PM pour une entreprise), son adresse (établissement référent),
    /// son dossier et son entreprise. <see cref="Partie"/> est la partie D qui s'écrit (PARTIE, ordre 1).</summary>
    private sealed record DemandeurRequete(string Designation, string Civilite, int Dossier, int? Entreprise, int? Adresse)
    {
        public PartieRequete Partie => new(Civilite, Designation, "D", 1, Adresse, Dossier, null, Entreprise);
    }

    /// <summary>Un refus de la facture d'une PC : le champ qui le porte (« Facturation », ou « Articles » pour un article saisi) et le motif.</summary>
    private sealed record RefusFacture(string Champ, string Motif);

    /// <summary>Une partie de l'instance d'une requête, telle qu'elle s'écrit (PARTIE) : le demandeur (D, ordre 1), le défendeur PC (F, ordre 1), un
    /// défendeur par autre débiteur (F, ordre 2, 3...). La facture la compte AVANT l'écriture (<see cref="PartiesDe"/>) : une seule liste pour les deux.</summary>
    private sealed record PartieRequete(string Civilite, string Designation, string Qualif, short Ordre, int? Adresse, int? Dossier, int? NonInscrit, int? Repertoire);

    /// <summary>La civilité posée sur les défendeurs de la requête (la PC et ses autres débiteurs) : « PM ». Le demandeur prend celle de son dossier.</summary>
    private const string CiviliteRequete = "PM";

    /// <summary>Le réglage de la convocation d'une requête (PROC_CLOT.cs:171-178 ; le même que l'étape « Convocations à imprimer »).</summary>
    public const string ReglageConvocationRequete = "CLOT_EVE_PRO_CONV";

    /// <summary>Le réglage du type de classement par défaut de l'appel (CLOT_SO_TYPECLA, OPE_SELECT_PC.cs:826-828).</summary>
    public const string ReglageClassement = "CLOT_SO_TYPECLA";

    /// <summary>
    /// L'enrôlement sur requête des PC <c>Ids</c> du geste (le mode 2 de RIG v2, voir la doc de la classe). Valeurs : par PC, la clé
    /// <c>GesteEcran.Cle(id de la PC, champ)</c> (<see cref="RoutesCloture.ChampDateSaisine"/>, <see cref="RoutesCloture.ChampActeSaisine"/>, <see cref="RoutesCloture.ChampDemandeur"/>,
    /// <see cref="RoutesCloture.ChampDateAudience"/>, <see cref="RoutesCloture.ChampHeureAudience"/>, <see cref="RoutesCloture.ChampClassement"/>,
    /// <see cref="RoutesCloture.ChampHeureAppel"/>) et <see cref="RoutesCloture.ChampFacturer"/>, seul. Rend les instances créées (Ids).
    /// </summary>
    public static async Task<IssueGeste> EnrolerRequeteAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = new List<int>();
        foreach (var texte in geste.Demande.Ids)
        {
            if (!int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser($"« {texte} » n'est pas l'identifiant d'une procédure collective.");
            if (!ids.Contains(id)) ids.Add(id);
        }
        if (ids.Count == 0) return IssueGeste.Refuser(AucuneSelection);
        string Saisi(int pc, string champ) => geste.Demande.Valeurs.GetValueOrDefault(GesteEcran.Cle(pc.ToString(CultureInfo.InvariantCulture), champ))?.Trim() ?? "";
        const string Paramjud = "Veuillez vous rendre en PARAMJUD afin de finaliser les paramétrages du CLOT.";
        var facturer = string.Equals(geste.Demande.Valeurs.GetValueOrDefault(RoutesCloture.ChampFacturer)?.Trim(), "oui", StringComparison.OrdinalIgnoreCase);

        // Les paramétrages : le code affaire (après 2006, ou avant pour une PC ouverte plus tôt), la convocation, le classement par défaut.
        var codeApres2006 = await CodeAffaireAsync(geste, await ReglageAsync(geste, LectureCloture.CodeAffaire.Code, ct), ct);
        var codeAvant2006 = await CodeAffaireAsync(geste, await ReglageAsync(geste, LectureCloture.CodeAffaireAv2006.Code, ct), ct);
        var codeConvocation = await ReglageAsync(geste, ReglageConvocationRequete, ct);
        var avecDepotConvocation = codeConvocation.Length > 0 ? await AvecDepotAsync(geste, codeConvocation, ct) : null;
        var classementDefaut = await ReglageAsync(geste, ReglageClassement, ct);

        // Les PC cochées, de la sélection et non verrouillées (PcSelectionneesAsync : OPE_SELECT_PC.Verifier, :1667-1683).
        var (aTraiter, decochees, refusPcs) = await PcSelectionneesAsync(geste, ids, ct);
        if (refusPcs is not null) return IssueGeste.Refuser(refusPcs);

        // LA LIGNE DE CHAQUE PC : sa requête, contrôlée toute avant la première écriture (chaque champ fautif en rouge).
        var requetes = new List<RequetePc>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var pc in aTraiter)
        {
            var section = pc.Id.ToString(CultureInfo.InvariantCulture);
            var donnees = await DonneesPcAsync(geste, pc.Id, ct);
            var code = donnees.Ouverture is { } ouverte && ouverte < new DateTime(2006, 1, 1) ? codeAvant2006 : codeApres2006;
            if (code is null) return IssueGeste.Refuser($"Le code affaire de la requête n'a pas été paramétré. {Paramjud}");
            if (await DepotsPcV2.TrouverAsync(geste, pc.Numero, ct) is not { } depot || depot.Id != pc.Id)
                return IssueGeste.Refuser($"La PC n°{pc.Numero} : son numéro désigne plusieurs procédures collectives, la facture ne peut pas la retrouver. Rien n'est enregistré.");

            // La date de saisine : la date de la requête (INSTN_DATE_SAISINE_GREFFE), obligatoire.
            var saisie = Saisi(pc.Id, RoutesCloture.ChampDateSaisine);
            var saisine = saisie.Length == 0 ? null : AudiencesV2.Date(saisie);
            if (saisine is null)
                erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampDateSaisine, saisie.Length == 0
                    ? $"Saisissez la date de saisine de la requête de la PC n°{pc.Numero}."
                    : $"« {RoutesCloture.ChampDateSaisine} » de la PC n°{pc.Numero} : date illisible ({saisie})."));

            // L'acte de saisine : celui de la ligne, à défaut celui du code affaire (ComboCodeAffaire_ChangementValeur, OPE_INSTANCE).
            var acte = Saisi(pc.Id, RoutesCloture.ChampActeSaisine) is { Length: > 0 } saisiActe ? saisiActe : code.Acte;
            if (string.IsNullOrWhiteSpace(acte))
                erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampActeSaisine, $"Saisissez l'acte de saisine de la requête de la PC n°{pc.Numero} : le code affaire n'en a pas."));
            else if (await RelancesRsurv.Scalaire(geste, "SELECT R_CODEACTEPR_VALEUR FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_VALEUR = @a", ct,
                                                  new SqlParameter("@a", acte)) is null or DBNull)
                erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampActeSaisine, $"L'acte de saisine « {acte} » n'est pas dans la base du greffe."));

            // Le demandeur de la requête (obligatoire) : le numéro de gestion de son dossier RCS, lu dans la base (une entité, comme RIG v2).
            var (demandeur, refusDemandeur) = await DemandeurAsync(geste, Saisi(pc.Id, RoutesCloture.ChampDemandeur), $"de la PC n°{pc.Numero}", ct);
            if (refusDemandeur is not null)
                erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampDemandeur, refusDemandeur));

            // L'audience d'appel, facultative : une date, avec son heure si elle est saisie.
            var dateAudience = Saisi(pc.Id, RoutesCloture.ChampDateAudience);
            var heureAudience = Saisi(pc.Id, RoutesCloture.ChampHeureAudience);
            AudienceChoisie? audience = null;
            if (dateAudience.Length == 0 && heureAudience.Length > 0)
                erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampDateAudience,
                    $"Saisissez la date d'audience de la PC n°{pc.Numero} : l'heure seule ne suffit pas."));
            else if (dateAudience.Length > 0)
            {
                var (trouvee, erreur) = await AudienceDuJourAsync(geste, dateAudience, heureAudience.Length > 0 ? heureAudience : null,
                                                                  $"de la PC n°{pc.Numero}", ct);
                if (erreur is { } e) erreurs.Add(IssueGeste.Champ(section, e.Champ, e.Message));
                audience = trouvee;
            }
            var classement = Saisi(pc.Id, RoutesCloture.ChampClassement) is { Length: > 0 } saisiClassement ? saisiClassement : classementDefaut;
            if (audience is not null)
            {
                if (classement.Length == 0)
                    erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampClassement,
                        $"Saisissez le type de classement de l'audience de la PC n°{pc.Numero} (aucun défaut CLOT_SO_TYPECLA)."));
                else if (await RelancesRsurv.Scalaire(geste, "SELECT R_TYPECLASSE_VALEUR FROM v2.TYPE_CLASSEMENT WHERE R_TYPECLASSE_VALEUR = @t", ct,
                                                      new SqlParameter("@t", classement)) is null or DBNull)
                    erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampClassement, $"Le type de classement « {classement} » n'est pas dans la base du greffe."));
            }
            var heureAppel = Saisi(pc.Id, RoutesCloture.ChampHeureAppel);
            if (heureAppel.Length > 0 && audience is null)
                erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampHeureAppel, $"L'heure d'appel suppose une audience : la PC n°{pc.Numero} n'en a pas."));
            else if (heureAppel.Length > 5)
                erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampHeureAppel, $"« {RoutesCloture.ChampHeureAppel} » : cinq caractères au plus (« 09:30 »)."));

            // Les articles de la facture, une ligne par article (« code » ou « code x quantité », comme l'étape Facturation), lus case FACTURATION
            // cochée seulement. Une PC au forfait n'est jamais facturée (PRCLL_FORFAIT_FACTURE) : des articles saisis pour elle seraient perdus, donc refusés.
            var articles = new List<FacturationV2.ArticleDemande>();
            if (facturer)
            {
                foreach (var ligne in Saisi(pc.Id, RoutesCloture.ChampArticles).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (FacturationV2.LireLigneArticle(ligne) is not { } article)
                        erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampArticles,
                            $"« {ligne} » est illisible : un code article par ligne, suivi s'il le faut de « x » et de la quantité (« 801 x 2 »)."));
                    else if (article.Quantite < 1)
                        erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampArticles, $"« {ligne} » : la quantité doit être au moins 1."));
                    else
                        articles.Add(article);
                }
                if (pc.AuForfait && articles.Count > 0)
                    erreurs.Add(IssueGeste.Champ(section, RoutesCloture.ChampArticles,
                        $"La PC n°{pc.Numero} est au forfait : elle n'est jamais facturée, effacez ses articles."));
            }

            // La requête du débiteur (PC ou DIR) porte la convocation : son réglage et son évènement doivent exister, sans dépôt.
            var duDebiteur = await RequeteDuDebiteurAsync(geste, acte ?? "", ct);
            if (duDebiteur && codeConvocation.Length == 0)
                return IssueGeste.Refuser($"La requête de la PC n°{pc.Numero} est celle du débiteur : sa convocation suppose le réglage CLOT_EVE_PRO_CONV, absent. {Paramjud}");
            if (duDebiteur && avecDepotConvocation is null)
                return IssueGeste.Refuser($"L'évènement de convocation {codeConvocation} n'a pas été paramétré dans la base du greffe. {Paramjud}");
            if (duDebiteur && avecDepotConvocation == true)
                return IssueGeste.Refuser($"Le dépôt de l'évènement {codeConvocation} (R_CODEEVEPRO_AVEC_DEPOT, OPE_SELECT_PC.cs:1873-1878) n'est pas repris par RIG v3 : " +
                                          "rien n'est enregistré, faire la convocation dans RIG v2.");

            if (string.IsNullOrWhiteSpace(acte) || saisine is null || demandeur is null) continue;
            requetes.Add(new RequetePc(pc, depot, code, acte, saisine.Value, demandeur, audience, classement,
                                       heureAppel.Length == 0 ? null : heureAppel, duDebiteur, donnees, articles));
        }
        if (erreurs.Count > 0)
            return IssueGeste.Refuser($"{string.Join(" ", erreurs.Select(e => e.Message))} Rien n'est enregistré.", erreurs);

        // LES PARTIES de chaque requête, lues avant toute écriture : la facture les compte, l'écriture les pose telles quelles (une seule liste).
        var jour = geste.Maintenant.Date;
        var autres = await DebiteursAutresAsync(geste, requetes.Select(r => r.Pc.Id), ct);
        var civilites = await CivilitesAsync(geste, ct);
        var parties = requetes.ToDictionary(r => r.Pc.Id, r => PartiesDe(r.Demandeur.Partie, r.Pc.Nom, r.Donnees,
                                                                         autres.GetValueOrDefault(r.Pc.Id) ?? [], civilites));

        // LA FACTURE, préparée pour chaque PC hors forfait AVANT toute écriture (au compte de la PC). Chaque refus est rouge sur son champ, toutes PC.
        var prevues = new Dictionary<int, FacturationV2.Preparation>();
        var refusFactures = new List<ChampEnErreur>();
        if (facturer)
            foreach (var r in requetes.Where(x => !x.Pc.AuForfait))
            {
                var evenements = await EvenementsEnrolementAsync(geste, r.Code, codeConvocation, ct);
                var (preparation, refus) = await PreparerFactureEnrolementAsync(geste, r.Depot, r.Code, r.Acte, evenements, CodeProcessus, parties[r.Pc.Id],
                                                                                r.Articles, ct);
                if (refus is not null)
                {
                    refusFactures.Add(IssueGeste.Champ(r.Pc.Id.ToString(CultureInfo.InvariantCulture), refus.Champ, $"La PC n°{r.Pc.Numero}, facture : {refus.Motif}"));
                    continue;
                }
                prevues[r.Pc.Id] = preparation!;
            }
        if (refusFactures.Count > 0)
            return IssueGeste.Refuser($"{string.Join(" ", refusFactures.Select(e => e.Message))} Rien n'est enregistré.", refusFactures);

        // L'ÉCRITURE, ligne par ligne (une transaction du geste : un refus en cours de route annule tout).
        var traces = new List<TraceGeste>();
        var bilans = new List<EditionsEvenement.Bilan>();
        var faites = new List<string>();
        var instances = new List<string>();
        var facturesFaites = new List<string>();
        foreach (var r in requetes)
        {
            var (role, refusRole) = await CreationV2.NumeroAsync(geste, r.Code.TypeNumRole, geste.Maintenant.Year, ct);
            if (role is null) return IssueGeste.Refuser($"{refusRole} Rien n'est enregistré.");
            var (repertoire, refusRep) = await CreationV2.NumeroAsync(geste, "JGAFF", geste.Maintenant.Year, ct);
            if (repertoire is null) return IssueGeste.Refuser($"{refusRep} Rien n'est enregistré.");
            var ecrite = await EcrireInstanceEnrolementAsync(geste, jour, r.Saisine, r.Code, r.Acte, r.Pc.Id, parties[r.Pc.Id], role, repertoire, ct);
            var instance = ecrite.Instance;
            var idInstance = instance.ToString(CultureInfo.InvariantCulture);
            var (idDemande, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessus,
                new EditionsV2.ObjetDemande(ecrite.Affaire, ecrite.Nom, role, $"{role} {repertoire}", VerrouDemandeV2.SequenceurInstance, idInstance), ct);
            if (refus is not null) return IssueGeste.Refuser($"{refus} Rien n'est enregistré.");
            await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
            {
                ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = LecteurProceduresCollectives.SequenceurPc,
                ["DSSDM_VALEUR_SEQUENCEUR"] = EditionsV2.Texte(r.Pc.Id),
            }, ct);

            // L'appel à l'audience de la ligne (AddAppelAffaire, :1856-1861) et son heure d'appel.
            if (r.Audience is { } audienceChoisie)
            {
                traces.Add(await EcrivainRetourAudience.InsererAppelAsync(geste, instance, role, 1, audienceChoisie.Id,
                                                                         audienceChoisie.Compositions == 1 ? audienceChoisie.Composition : null,
                                                                         r.Classement, audienceChoisie.Libelle, ct));
                if (r.HeureAppel is not null)
                    await geste.EcrireAsync("UPDATE v2.APPEL_AFFAIRE SET APPAF_HEURE_APPEL = @h WHERE APPAF_ID_INSTN = @i AND APPAF_NUM_ORDRE = 1", ct,
                        new SqlParameter("@h", r.HeureAppel), new SqlParameter("@i", instance));
            }

            // Les évènements de création du code affaire, survenus le jour de l'enrôlement (OPE_INSTANCE, :518-530), et leurs éditions. La pièce numérisée
            // de l'un d'eux porte son déposant (DeposantPieceDemandeurAsync), à un acte qui a un lien d'entité (OPE_ENROLEMENT_REQUETE.cs:588-601).
            var lienActe = await LienEntiteActeAsync(geste, r.Acte, ct);
            foreach (var codeEve in await EcrivainInjonctionsDePayer.CodesCreationAsync(geste, r.Code.Valeur, ct))
            {
                var ecrit = await EvenementsProcedureV2.SurvenuAsync(geste, instance, codeEve, jour, avecFutur: false, ct);
                if (lienActe is not null) await DeposantPieceDemandeurAsync(geste, ecrit.IdSurvenu, r.Demandeur.Designation, ct);
                bilans.Add(await EditionsEvenement.CreerAsync(geste, idDemande, numero, ecrit.IdSurvenu, ct));
            }

            // La convocation survenue, pour une requête du débiteur seulement (editionConvocs, :610-630 ; sans pièce numérisée, les autres attendent la convocation).
            if (r.DuDebiteur)
            {
                var convocation = await EvenementsProcedureV2.SurvenuAsync(geste, instance, codeConvocation, jour, avecFutur: true, ct);
                await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
                {
                    ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = SequenceurEvenement,
                    ["DSSDM_VALEUR_SEQUENCEUR"] = convocation.IdSurvenu.ToString(CultureInfo.InvariantCulture),
                }, ct);
                bilans.Add(await EditionsEvenement.CreerAsync(geste, idDemande, numero, convocation.IdSurvenu, ct));
            }

            var examen = await QuatreClotureSurvenuAsync(geste, r.Pc.Id, jour, ct);

            // La facture préparée plus haut, écrite après la demande (FacturationV2.EcrireAsync, comme la clôture au compte PC).
            string? facture = null;
            if (prevues.TryGetValue(r.Pc.Id, out var prevue))
            {
                var (facturee, clientCree, refusEcriture) = await FacturationV2.EcrireAsync(geste, prevue,
                    new FacturationV2.DemandeAFacturer(idDemande, numero!, ecrite.Affaire), ct);
                if (facturee is null) return IssueGeste.Refuser($"La PC n°{r.Pc.Numero}, facture : {refusEcriture} Rien n'est enregistré.");
                facture = facturee.Message();
                traces.AddRange(facturee.Traces(clientCree));
                facturesFaites.Add($"PC {r.Pc.Numero} : {facture}");
            }

            faites.Add($"{role} (PC {r.Pc.Numero}) : saisine du {r.Saisine:dd/MM/yyyy}, demandeur {r.Demandeur.Designation} (dossier {r.Demandeur.Dossier})" +
                       $"{(r.Audience is null ? "" : $", appelée à l'{r.Audience.Libelle} (classement {r.Classement}" + $"{(r.HeureAppel is null ? "" : $", appel à {r.HeureAppel}")})")}");
            instances.Add(idInstance);
            traces.Add(new TraceGeste("affaire", $"l'instance {role}", idInstance, "a cree", null, new
            {
                NumeroRole = role, Repertoire = repertoire, Pc = r.Pc.Numero, NomCourant = ecrite.Nom, CodeAffaire = r.Code.Valeur, Demande = numero,
                Acte = r.Acte, Saisine = r.Saisine.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Audience = r.Audience?.Libelle,
                TypeClassement = r.Audience is null ? null : r.Classement, HeureAppel = r.HeureAppel,
                Convocation = r.DuDebiteur ? codeConvocation : null, Examen4Clo = examen, Facture = facture,
            }));
        }

        // LE RÉCAPITULATIF DES ENRÔLEMENTS (EditionsGlobales, :1150 : RecapitulatifSaisine), comme à l'enrôlement sur SO.
        var recapitulatif = await RecapitulatifEnrolementsAsync(geste, faites.Count, traces, "le récapitulatif des enrôlements sur requête", ct);
        if (recapitulatif.Refus is not null) return IssueGeste.Refuser($"{recapitulatif.Refus} Rien n'est enregistré.");

        var message = $"Enrôlement sur requête : {faites.Count} instance(s) de clôture créée(s) : {string.Join(" ; ", faites)}. " +
                      $"Examen de clôture (4CLO) survenu.{EditionsEvenement.Message(bilans)}{recapitulatif.Texte}";
        if (facturesFaites.Count > 0) message += $" {string.Join(" ; ", facturesFaites)}.";
        if (decochees.Count > 0) message += " " + string.Join(" ", decochees);
        return IssueGeste.Ecrit(message, [.. instances], [.. traces]);
    }

    /// <summary>
    /// Les évènements dont une facture d'enrôlement prend les articles (ValidationUnitaire, :658-672 et :760-786) : ceux de création du code affaire,
    /// puis la convocation, même non écrite (RIG v2 facture un évènement de convocation fictif pour ne pas la refaire ensuite).
    /// </summary>
    private static async Task<List<string>> EvenementsEnrolementAsync(GesteEnCours geste, CodeAffaireSo code, string codeConvocation, CancellationToken ct)
    {
        var evenements = await EcrivainInjonctionsDePayer.CodesCreationAsync(geste, code.Valeur, ct);
        if (codeConvocation.Length > 0 && !evenements.Contains(codeConvocation, StringComparer.Ordinal)) evenements.Add(codeConvocation);
        return evenements;
    }

    /// <summary>
    /// LE DÉPOSANT DE LA PIÈCE NUMÉRISÉE d'un évènement de création (OPE_ENROLEMENT_REQUETE.cs:588-601) : à un acte qui a un lien d'entité, un demandeur
    /// sans lien d'entité (celui qu'on saisit en texte libre) est déposant « AUTRE », et son nom est celui du demandeur (RIG v2 : PRT_DESIGNATION). Pour un
    /// acte sans lien, le déposant reste celui du code. Ne touche que l'évènement qui porte une pièce numérisée. Le nom n'est posé que si la base le porte.
    /// </summary>
    private static async Task DeposantPieceDemandeurAsync(GesteEnCours geste, int idEvenement, string demandeur, CancellationToken ct)
    {
        var sets = new List<string> { "EVNPR_TYPE_DEPOSANT_GED = 'AUTRE'" };
        if ((await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct)).Contains("EVNPR_NOM_DEPOSANT_GED")) sets.Add("EVNPR_NOM_DEPOSANT_GED = @nom");
        await geste.EcrireAsync($"UPDATE v2.EVENEMENT_PROCEDURE SET {string.Join(", ", sets)} WHERE EVNPR_ID_EVNPR = @e AND EVNPR_AVEC_PIECE_NUMERISE = 1", ct,
            new SqlParameter("@nom", demandeur), new SqlParameter("@e", idEvenement));
    }

    /// <summary>
    /// LA FACTURE DE L'ENRÔLEMENT (ValidationUnitaire, OPE_ENROLEMENT_REQUETE.cs:760-789 ; GenererFacture, OPE_SELECT_PC.cs:2352-2412), PRÉPARÉE avant
    /// toute écriture, au compte de la PC (client, référence = son n°, date de référence : DepotsPcV2.ContexteAsync). Ses articles : ceux de TYPE I
    /// (CEP_ARTICLE) des évènements <paramref name="evenements"/> de l'instance, PUIS ceux que l'agent saisit (<paramref name="saisis"/>, « Articles » de
    /// la ligne ; RIG v2 ouvre son tableau de facturation quand aucun article ne vient des évènements). Chaque article saisi doit se tarifer, sinon le
    /// refus est rouge sur « Articles ». Rend la préparation, ou le refus et son champ (rien n'est écrit).
    /// L'instance n'existe pas encore : ses articles se calculent sur une instance « vide » (son code affaire et son acte). Un nombre qui compte les
    /// PARTIES se calcule sur <paramref name="parties"/>, les parties que l'écriture posera (<see cref="PartieRequete"/>) ; sans elles (l'enrôlement sur
    /// saisine d'office, qui n'écrit pas ses parties avant la facture), la V3 le refuse ici, plutôt que de facturer zéro.
    /// </summary>
    private static async Task<(FacturationV2.Preparation? Preparation, RefusFacture? Refus)> PreparerFactureEnrolementAsync(GesteEnCours geste,
        DepotsPcV2.Pc pc, CodeAffaireSo code, string acte, IReadOnlyList<string> evenements, string codeProcessus,
        IReadOnlyList<PartieRequete>? parties, IReadOnlyList<FacturationV2.ArticleDemande> saisis, CancellationToken ct)
    {
        var instance = new EditionsEvenementV2.Instance(0, "", null, code.Nature, code.NatAffPart, acte);
        var partiesPrevues = parties?.Select(p => new FacturationV2.PartiePrevue(p.Qualif, p.Designation, p.Adresse)).ToList();
        var articles = new List<FacturationV2.ArticleDemande>();
        foreach (var codeEve in evenements.Distinct(StringComparer.Ordinal))
        {
            var (ceux, refus) = await FacturationV2.ArticlesEvenementDeAsync(geste, instance, codeEve, null, null, ct, partiesPrevues);
            if (refus is not null) return (null, new RefusFacture(RoutesCloture.ChampFacturer, refus));
            articles.AddRange(ceux ?? []);
        }
        var dateReference = (await DepotsPcV2.ContexteAsync(geste, pc, ct)).DateReference;
        var motifs = new List<string>();
        foreach (var saisi in saisis)
            if (await FacturationV2.RefusArticleAsync(geste, saisi.Code, dateReference, ct) is { } motif) motifs.Add(motif);
        if (motifs.Count > 0) return (null, new RefusFacture(RoutesCloture.ChampArticles, string.Join(" ", motifs)));
        articles.AddRange(saisis);
        if (articles.Count == 0)
            return (null, new RefusFacture(RoutesCloture.ChampFacturer,
                $"aucun article à facturer pour l'enrôlement (évènements {string.Join(", ", evenements)}) : saisissez les articles de la facture dans " +
                $"« {RoutesCloture.ChampArticles} » (une ligne par article, « 801 x 2 »), ou relâchez FACTURATION."));
        if (pc.IdClient is null)
            return (null, new RefusFacture(RoutesCloture.ChampFacturer, "la procédure n'a pas de client (compte PC) : renseignez son compte PC ou relâchez FACTURATION."));
        articles[0] = articles[0] with { Commentaire = (pc.Numero + " " + pc.Nom).Trim() };
        var (preparation, refusPreparation) = await FacturationV2.PreparerAsync(geste, null, codeProcessus, articles, dateReference, false, ct,
                                                                                clientParDefaut: pc.IdClient);
        if (preparation is not null) return (preparation, null);
        return (null, new RefusFacture(RoutesCloture.ChampFacturer, (refusPreparation as IssueGeste.Refus)?.Motif ?? "la facture ne se prépare pas."));
    }

    /// <summary>Le code affaire de clôture lu (CODE_AFFAIRE, R_CODEAFFAIR_*) ; null si le réglage est vide ou si le code n'existe pas.</summary>
    private static async Task<CodeAffaireSo?> CodeAffaireAsync(GesteEnCours geste, string valeurCode, CancellationToken ct)
    {
        if (valeurCode.Length == 0) return null;
        await using (var r = await geste.LireAsync("""
            SELECT R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_CODE_ACTE_PRO,
                   R_CODEAFFAIR_NAT_AFF_PART FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c
            """, ct, new SqlParameter("@c", valeurCode)))
        {
            if (!await r.ReadAsync(ct)) return null;
            string? T(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } s ? s : null;
            return new CodeAffaireSo(T("R_CODEAFFAIR_VALEUR")!, T("R_CODEAFFAIR_TYPE_NUM_ROLE") ?? "", T("R_CODEAFFAIR_TYPE_INSTANCE") ?? "",
                                     T("R_CODEAFFAIR_NATURE_AFF"), T("R_CODEAFFAIR_CODE_ACTE_PRO"), T("R_CODEAFFAIR_NAT_AFF_PART") ?? "0A");
        }
    }

    /// <summary>Le code d'évènement porte-t-il un dépôt (R_CODEEVEPRO_AVEC_DEPOT avec sa catégorie : OPE_SELECT_PC.cs:1873-1878) ? Null : le code n'existe pas.</summary>
    private static async Task<bool?> AvecDepotAsync(GesteEnCours geste, string codeEve, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT CONVERT(bit, CASE WHEN ISNULL(R_CODEEVEPRO_AVEC_DEPOT, 0) = 1 AND R_CODEEVEPRO_CATEGORIE_DEPOT_INS IS NOT NULL THEN 1 ELSE 0 END) AS Depot
            FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", codeEve)))
            return await r.ReadAsync(ct) ? r["Depot"] is true : null;
    }

    /// <summary>
    /// Les données d'une PC pour son instance (lues dans la transaction du geste) : sa date d'ouverture, son débiteur principal, son adresse, son
    /// dossier RCS, son non-inscrit et son répertoire ; une colonne absente d'une base ne compte pas (null).
    /// </summary>
    private static async Task<DonneesPc> DonneesPcAsync(GesteEnCours geste, int idPc, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT PRCLL_DATE_OUVERTURE, PRCLL_NOM_DEBITEUR_PRINCIPAL, PRCLL_ID_ADRBS, PRCLL_ID_DSRCS, PRCLL_ID_NINSC, PRCLL_ID_RPRTR
            FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL = @pc
            """, ct, new SqlParameter("@pc", idPc)))
            if (await r.ReadAsync(ct))
                return new DonneesPc(FormeLigne.DateDe(r, "PRCLL_DATE_OUVERTURE"),
                                     FormeLigne.Texte(r, "PRCLL_NOM_DEBITEUR_PRINCIPAL").Trim() is { Length: > 0 } d ? d : null,
                                     EntierOuNul(r, "PRCLL_ID_ADRBS"), EntierOuNul(r, "PRCLL_ID_DSRCS"), EntierOuNul(r, "PRCLL_ID_NINSC"),
                                     EntierOuNul(r, "PRCLL_ID_RPRTR"));
        return new DonneesPc(null, null, null, null, null, null);
    }

    /// <summary>
    /// Les autres débiteurs de chaque PC (DEBITEUR_AUTRE, Instance.cs:1465-1489) : une partie défenderesse par débiteur, dans leur ordre (DBTAT_NUM_ORDRE
    /// si la base le porte, puis DBTAT_ID_DBTAT). Une base sans la table : aucun autre débiteur. (La table s'appelle DEBITEUR_AUTRE dans RIG_DEV : lot 8.)
    /// </summary>
    private static async Task<Dictionary<int, List<DebiteurAutre>>> DebiteursAutresAsync(GesteEnCours geste, IEnumerable<int> idsPc, CancellationToken ct)
    {
        var debiteursAutres = new Dictionary<int, List<DebiteurAutre>>();
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.DEBITEUR_AUTRE')", ct) is not int) return debiteursAutres;
        var ordre = (await RelancesRsurv.ColonnesAsync(geste, "v2.DEBITEUR_AUTRE", ct)).Contains("DBTAT_NUM_ORDRE") ? "d.DBTAT_NUM_ORDRE, " : "";
        foreach (var idPc in idsPc)
        {
            var liste = new List<DebiteurAutre>();
            await using (var r = await geste.LireAsync($"""
                SELECT d.DBTAT_NOM_DEBITEUR, d.DBTAT_ID_ADRBS, d.DBTAT_ID_DSRCS, d.DBTAT_ID_NINSC, d.DBTAT_ID_RPRTR
                FROM v2.DEBITEUR_AUTRE AS d WHERE d.DBTAT_ID_PRCLL = @pc ORDER BY {ordre}d.DBTAT_ID_DBTAT
                """, ct, new SqlParameter("@pc", idPc)))
                while (await r.ReadAsync(ct))
                    liste.Add(new DebiteurAutre(FormeLigne.Texte(r, "DBTAT_NOM_DEBITEUR").Trim(), EntierOuNul(r, "DBTAT_ID_ADRBS"),
                                                EntierOuNul(r, "DBTAT_ID_DSRCS"), EntierOuNul(r, "DBTAT_ID_NINSC"), EntierOuNul(r, "DBTAT_ID_RPRTR")));
            debiteursAutres[idPc] = liste;
        }
        return debiteursAutres;
    }

    /// <summary>Les civilités à ôter du début d'une désignation (Instance.cs:1451-1457) : le développé et le simplifié de CIVILITE ; aucune sans la table.</summary>
    private static async Task<List<string>> CivilitesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var civilites = new List<string>();
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CIVILITE')", ct) is not int) return civilites;
        await using (var r = await geste.LireAsync("SELECT R_CIVILITE_DEVELOPPE_EDIT, R_CIVILITE_SIMPLIFIE_EDIT FROM v2.CIVILITE ORDER BY R_CIVILITE_VALEUR", ct))
            while (await r.ReadAsync(ct))
                foreach (var c in new[] { FormeLigne.Texte(r, "R_CIVILITE_DEVELOPPE_EDIT"), FormeLigne.Texte(r, "R_CIVILITE_SIMPLIFIE_EDIT") })
                    if (c.Length > 0) civilites.Add(c);
        return civilites;
    }

    /// <summary>
    /// L'audience d'appel d'un jour (la date et, si elle est saisie, l'heure) : l'audience de première instance (AUDNC_AUDIENCE = 1) ; une seule
    /// (OPE_SELECT_PC.cs:1353 : « N audiences correspondent au(x) critère(s) » ; aucune : la création d'audience, PROC_AUDIENCE, que la V3 ne reprend pas).
    /// <paramref name="qui"/> désigne la ligne (« du liquidateur X », « de la PC n°… »). Rend l'audience, ou le champ et le message du refus.
    /// </summary>
    private static async Task<(AudienceChoisie? Audience, (string Champ, string Message)? Erreur)> AudienceDuJourAsync(GesteEnCours geste, string dateSaisie,
        string? heureSaisie, string qui, CancellationToken ct)
    {
        if (AudiencesV2.Date(dateSaisie) is not { } dateAudience)
            return (null, (RoutesCloture.ChampDateAudience, $"« {RoutesCloture.ChampDateAudience} » {qui} : date illisible ({dateSaisie})."));
        var audiences = new List<(int Id, string Libelle, int Compositions, int? Composition)>();
        await using (var r = await geste.LireAsync($"""
            SELECT a.AUDNC_ID_ADNC, {AudiencesV2.Libelle} AS Libelle,
                   (SELECT COUNT(*) FROM v2.COMPOSITION AS c WHERE c.CMPST_ID_ADNC = a.AUDNC_ID_ADNC) AS Compositions,
                   (SELECT MIN(c.CMPST_ID_CMAUD) FROM v2.COMPOSITION AS c WHERE c.CMPST_ID_ADNC = a.AUDNC_ID_ADNC) AS Composition
            FROM v2.AUDIENCE_CABINET AS a {AudiencesV2.Jointures}
            WHERE a.AUDNC_DATE >= @jour AND a.AUDNC_DATE < DATEADD(day, 1, @jour) AND a.AUDNC_AUDIENCE = 1 AND (@heure IS NULL OR a.AUDNC_HEURE = @heure)
            ORDER BY a.AUDNC_HEURE, a.AUDNC_ID_ADNC
            """, ct, new SqlParameter("@jour", dateAudience), new SqlParameter("@heure", (object?)heureSaisie ?? DBNull.Value)))
            while (await r.ReadAsync(ct))
                audiences.Add((Convert.ToInt32(r["AUDNC_ID_ADNC"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Libelle"),
                               Convert.ToInt32(r["Compositions"], CultureInfo.InvariantCulture),
                               r["Composition"] is DBNull ? null : Convert.ToInt32(r["Composition"], CultureInfo.InvariantCulture)));
        var criteres = $"le {dateAudience:dd/MM/yyyy}{(heureSaisie is null ? "" : $" à {heureSaisie}")}";
        if (audiences.Count == 0)
            return (null, (RoutesCloture.ChampDateAudience, $"Aucune audience {criteres} dans la base du greffe ({qui}) : RIG v2 ouvre alors la création " +
                                                            "d'audience (PROC_AUDIENCE, OPE_SELECT_PC.cs:1317-1344), un autre écran que la V3 ne reprend pas ici."));
        if (audiences.Count > 1)
            return (null, (RoutesCloture.ChampHeureAudience, $"{audiences.Count} audiences correspondent au(x) critère(s), veuillez lancer la recherche. " +
                                                              $"Précisez « {RoutesCloture.ChampHeureAudience} » {qui} ({criteres})."));
        var (id, libelle, compositions, composition) = audiences[0];
        return (new AudienceChoisie(id, libelle, compositions, composition), null);
    }

    /// <summary>
    /// LE DEMANDEUR d'une requête, une entité de la base (RIG v2 : la partie D liée à l'entité saisie, OPE_ENROLEMENT_REQUETE.cs:309-353) : le dossier RCS
    /// dont le numéro de gestion est saisi (rec.DossierRcs, NumeroGestion). Un numéro vide, inconnu ou qui désigne plusieurs dossiers est refusé (rouge sur
    /// « Demandeur ») : la requête ne peut pas se lier à une seule entité. Sa désignation (une personne morale : sa dénomination, ou celle d'usage de son inscrit
    /// PM, avec sa forme juridique ; une personne physique : son nom d'usage et son prénom), sa civilité (PM), son adresse (établissement référent, comme la partie
    /// d'un dossier), son dossier et son entreprise viennent de la base. Le dirigeant n'est pas lu : le demandeur n'en a pas besoin (l'injonction, elle, l'exige,
    /// InjonctionsIsurv.DossierAsync). Rend le demandeur, ou le motif du refus.
    /// </summary>
    private static async Task<(DemandeurRequete? Demandeur, string? Refus)> DemandeurAsync(GesteEnCours geste, string numero, string qui, CancellationToken ct)
    {
        if (numero.Length == 0) return (null, $"Saisissez le numéro de gestion du dossier RCS du demandeur de la requête {qui}.");
        var dossiers = new List<int>();
        await using (var r = await geste.LireAsync("SELECT TOP (2) s.Id FROM rec.DossierRcs AS s WHERE s.NumeroGestion = @n ORDER BY s.Id", ct,
                                                   new SqlParameter("@n", numero)))
            while (await r.ReadAsync(ct)) dossiers.Add(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture));
        if (dossiers.Count == 0)
            return (null, $"Le numéro de gestion « {numero} » du demandeur {qui} ne désigne aucun dossier RCS de la base du greffe.");
        if (dossiers.Count > 1)
            return (null, $"Le numéro de gestion « {numero} » du demandeur {qui} désigne plusieurs dossiers RCS : la requête ne peut pas la lier à une seule entité.");
        var id = dossiers[0];
        static string? Opt(SqlDataReader r, string colonne) => FormeLigne.Texte(r, colonne) is { Length: > 0 } s ? s : null;

        int? entreprise;
        string designation, civilite, nomPartie;
        bool pm;
        string? formeJuridique;
        await using (var r = await geste.LireAsync("""
            SELECT s.IdEntreprise, e.Denomination, e.Patronyme, e.Prenom, e.NomUsage, e.Civilite, e.FormeJuridique
            FROM rec.DossierRcs AS s LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise WHERE s.Id = @d
            """, ct, new SqlParameter("@d", id)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Le dossier RCS du demandeur {qui} est illisible dans la base du greffe.");
            entreprise = r["IdEntreprise"] is DBNull ? null : Convert.ToInt32(r["IdEntreprise"], CultureInfo.InvariantCulture);
            // Personne morale : une entreprise sans patronyme (DossierAsync des injonctions, InjonctionsIsurv.cs:370-374).
            pm = Opt(r, "Patronyme") is null;
            formeJuridique = Opt(r, "FormeJuridique");
            designation = pm ? Opt(r, "Denomination") ?? ""
                : string.Join(' ', new[] { Opt(r, "NomUsage") ?? Opt(r, "Patronyme"), Opt(r, "Prenom") }.Where(x => x is not null));
            civilite = pm ? "PM" : Opt(r, "Civilite") ?? "";
        }

        // La dénomination d'usage de l'inscrit PM, s'il est dans la base, puis la forme juridique et la désignation (Partie.cs:453-487, GenererNomPartie,
        // :1196-1222) : la même règle que l'injonction (InjonctionsIsurv.cs:375-388), sans le dirigeant. Une personne physique garde sa désignation.
        nomPartie = designation;
        if (pm)
        {
            var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.INSCRIT_PM", ct);
            if (colonnes.Contains("INSPM_ID_DSRCS"))
            {
                string C(string c) => colonnes.Contains(c) ? c : $"CAST(NULL AS varchar(10)) AS {c}";
                await using (var r = await geste.LireAsync($"""
                    SELECT TOP (1) {C("INSPM_DENOMINATION_USAGE")}, {C("INSPM_FORME_JURIDIQUE_UTI")} FROM v2.INSCRIT_PM WHERE INSPM_ID_DSRCS = @id
                    ORDER BY {(colonnes.Contains("INSPM_ID_INSPM") ? "INSPM_ID_INSPM" : "INSPM_ID_DSRCS")}
                    """, ct, new SqlParameter("@id", id)))
                    if (await r.ReadAsync(ct))
                    {
                        nomPartie = Opt(r, "INSPM_DENOMINATION_USAGE") ?? nomPartie;
                        formeJuridique = Opt(r, "INSPM_FORME_JURIDIQUE_UTI") ?? formeJuridique;
                    }
            }
            // fix-ok: cause mesurée (RIG_DEV, SELECT seul, 08/12/2026 : PARTIE D 1055315 de 498349 = « La SAS SEB AUTO », article en majuscule) : la saisie
            // interactive de RIG v2 garde la majuscule (GenererNomPartie, Partie.cs:1200) ; les injonctions la passent à false (PROC_ISURV.cs:306), pas la requête.
            nomPartie = await CreationV2.NomAvecFormeJuridiqueAsync(geste, nomPartie, formeJuridique, majuscule: true, ct);
        }

        // L'adresse : celle de l'établissement référent du dossier (DestinataireDossierV2.AdresseReferentAsync, gardée sur la présence de ses tables).
        var adresse = await DestinataireDossierV2.AdresseReferentAsync(geste, id, ct);
        return (new DemandeurRequete(nomPartie, civilite, id, entreprise, adresse), null);
    }

    /// <summary>
    /// LES PARTIES d'une requête (PARTIE, OPE_ENROLEMENT_REQUETE.cs:760-882) : le demandeur (D, ordre 1, <paramref name="demandeur"/> : le dossier de la base
    /// qu'on lui a lié), le défendeur PC (F, ordre 1, sans sa civilité en tête), un défendeur par autre débiteur (F, ordre 2, 3...), avec leur adresse, dossier,
    /// non-inscrit et répertoire. Lues AVANT toute écriture : la facture les compte, l'instance les écrit (même liste).
    /// </summary>
    /// <remarks>Partagée par la requête (le demandeur du dossier RCS saisi) et la saisine d'office (le demandeur du paramétrage CLOT, <see cref="EcritureCloture"/>) :
    /// le défendeur PC et ses autres débiteurs s'écrivent de la même façon.</remarks>
    private static List<PartieRequete> PartiesDe(PartieRequete demandeur, string nomPc, DonneesPc donnees,
                                                  IReadOnlyList<DebiteurAutre> autres, IReadOnlyList<string> civilites)
    {
        // La désignation du défendeur PC (Instance.cs:1437-1463) : le nom du débiteur principal s'il y a d'autres débiteurs, sinon le nom de l'affaire.
        var defendeur = autres.Count > 0 ? donnees.DebiteurPrincipal ?? nomPc : nomPc;
        foreach (var c in civilites)
            if (defendeur.StartsWith(c, StringComparison.Ordinal)) defendeur = defendeur[c.Length..].Trim();
        var parties = new List<PartieRequete>
        {
            demandeur,
            new(CiviliteRequete, defendeur, "F", 1, donnees.Adresse, donnees.Dossier, donnees.NonInscrit, donnees.Repertoire),
        };
        for (var i = 0; i < autres.Count; i++)
        {
            var nomAutre = autres[i].Nom;
            foreach (var civ in civilites)
                if (nomAutre.StartsWith(civ, StringComparison.Ordinal)) nomAutre = nomAutre[civ.Length..].Trim();
            parties.Add(new(CiviliteRequete, nomAutre, "F", (short)(i + 2), autres[i].Adresse, autres[i].Dossier, autres[i].NonInscrit, autres[i].Repertoire));
        }
        return parties;
    }

    /// <summary>
    /// L'INSTANCE de clôture enrôlée d'une PC (CE QUI S'ÉCRIT, OPE_SELECT_PC.cs:1787-1826 et :2466 ; OPE_ENROLEMENT_REQUETE.cs) : son affaire, son
    /// instance (code affaire, nature, acte, date de l'acte et de saisine = <paramref name="saisine"/>, enrôlement = le jour, type, n° de rôle et répertoire,
    /// nom courant), ses parties : le demandeur (D, ordre 1), le défendeur PC (F, ordre 1, sans sa civilité en tête), un défendeur par autre débiteur
    /// (F, ordre 2, 3...), avec leur adresse, dossier, non-inscrit et répertoire. Rend l'affaire, l'instance et le nom courant.
    /// </summary>
    private static async Task<(int Affaire, int Instance, string Nom)> EcrireInstanceEnrolementAsync(GesteEnCours geste, DateTime jour, DateTime saisine,
        CodeAffaireSo code, string acte, int idPc, IReadOnlyList<PartieRequete> parties, string role, string repertoire, CancellationToken ct)
    {
        var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        // Le nom courant : « demandeur # défendeur PC » (parties[0] = le demandeur, parties[1] = le défendeur PC, sans sa civilité en tête).
        var nom = CreationV2.NomCourant(parties[0].Designation, parties[1].Designation);
        var instance = await CreationV2.InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN", new Dictionary<string, object?>
        {
            ["INSTN_ID_AFFRE"] = affaire, ["INSTN_ID_PRCLL"] = idPc, ["INSTN_CODE_AFFAIRE"] = code.Valeur, ["INSTN_NATURE_AFFAIRE"] = code.Nature ?? "", // vide sans nature : RIG v2 ne la pose pas (OPE_ENROLEMENT_REQUETE.cs:170) et la colonne est NOT NULL
            ["INSTN_NAT_AFF_PART"] = code.NatAffPart, ["INSTN_CODE_ACTE_PROCE"] = acte, ["INSTN_DATE_ACTE"] = saisine, ["INSTN_DATE_SAISINE_GREFFE"] = saisine,
            ["INSTN_DATE_ENROLEMENT"] = jour, ["INSTN_TYPE_INSTANCE"] = code.TypeInstance, ["INSTN_ETAT_INSTANCE"] = "0", ["INSTN_ETAT_INFO"] = "1",
            ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire, ["INSTN_NOM_COURANT"] = nom,
            ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
        }, ct);
        foreach (var p in parties)
            await CreationV2.InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", new Dictionary<string, object?>
            {
                ["PRT_ID_INSTN"] = instance, ["PRT_NUM_ORDRE"] = p.Ordre, ["PRT_CIVILITE"] = p.Civilite, ["PRT_DESIGNATION"] = p.Designation,
                ["PRT_NOM"] = p.Designation, ["PRT_QUALIF_PARTIE"] = p.Qualif, ["PRT_EDITION_JUGEMENT"] = "D", ["PRT_MANDATAIRE_EDITION_JUGEMENT"] = "D",
                ["PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT"] = "D", ["PRT_ID_ADRBS"] = p.Adresse, ["PRT_ID_DSRCS"] = p.Dossier,
                ["PRT_ID_NINSC"] = p.NonInscrit, ["PRT_ID_RPRTR"] = p.Repertoire,
            }, ct);
        return (affaire, instance, nom);
    }

    /// <summary>
    /// Les évènements de création d'une instance ont leurs éditions (EditionsEvenement) ; le 4CLO de la PC survenu : le premier évènement 4CLO futur
    /// seul, daté du jour (OPE_SELECT_PC.cs:1881-1886). Rend son identifiant, ou null sans 4CLO futur.
    /// </summary>
    private static async Task<int?> QuatreClotureSurvenuAsync(GesteEnCours geste, int idPc, DateTime jour, CancellationToken ct)
    {
        var examen = await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE
            WHERE EVNPR_ID_PRCLL = @pc AND EVNPR_CODE_EVE_PRO LIKE '4CLO%' AND EVNPR_SURVENU = 0 AND EVNPR_DELAI_EXPIRE = 0
            ORDER BY EVNPR_NUM_ORDRE, EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@pc", idPc)) as int?;
        if (examen is { } idExamen)
            await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_DATE = @d, EVNPR_SURVENU = 1 WHERE EVNPR_ID_EVNPR = @e", ct,
                new SqlParameter("@d", jour), new SqlParameter("@e", idExamen));
        return examen;
    }

    /// <summary>
    /// LE RÉCAPITULATIF DES ENRÔLEMENTS (RecapitulatifSaisine, OPE_SELECT_PC.cs:2323-2349) : un document Word du paramètre CLOT_RECAP sur la demande du
    /// processus (Processus.demande), dans la file des éditions. Sans paramètre, RIG v2 avertit et enrôle quand même (:2345-2347) ; un paramètre sans
    /// maquette le fait lever. Rend le texte à ajouter au message, ou le refus.
    /// </summary>
    private static async Task<(string Texte, string? Refus)> RecapitulatifEnrolementsAsync(GesteEnCours geste, int nombre, List<TraceGeste> traces,
        string libelleTrace, CancellationToken ct)
    {
        var (idProcessus, numeroProcessus, refusProcessus) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus, null, ct);
        if (refusProcessus is not null) return ("", refusProcessus);
        if (await EditionsV2.ParametreAsync(geste, ParametreRecapitulatif, ct) is null)
            return (" Attention ! Impossible de générer le récapitulatif des enrôlements car aucun paramètre d'édition n'y est rattaché. " +
                    $"Veuillez contacter Amitel. Code : {ParametreRecapitulatif}", null);
        var (idRecapitulatif, refusRecapitulatif) = await EditionsV2.DemandeEditionWordAsync(geste, idProcessus, ParametreRecapitulatif, ct);
        if (refusRecapitulatif is not null) return ("", refusRecapitulatif);
        traces.Add(new TraceGeste("demande", libelleTrace, EditionsV2.Texte(idRecapitulatif), "a cree", null,
            new { Parametre = ParametreRecapitulatif, Demande = numeroProcessus, Enrolements = nombre }));
        return ($" Récapitulatif des {nombre} enrôlement(s) ({ParametreRecapitulatif}) dans la file des éditions, demande {numeroProcessus}.", null);
    }
}
