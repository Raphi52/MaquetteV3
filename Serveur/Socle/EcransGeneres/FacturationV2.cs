using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA FACTURE D'UN DÉPÔT, COMME RIG v2 (plan « RIG V3 : tout ce que les greffes faisaient dans leurs procs », lot 3, 03/12/2026) : ce que
/// l'étape « Facturation » des dépôts (etpFactuGestcom, ETP_FACTU_RCS / OPE_FACTU_RCS) et le tableau de facturation que le moteur ouvre à
/// la validation (PROC_FACTURE appelé « par le moteur ») écrivent, partagé par les écrivains des dépôts (DCA, DAS, DBE, DEPPC, DEPPCM,
/// NPC, IPE) : chacun donne SES articles (son DoGenererLesArticles), ce module les tarife, choisit le client, écrit les articles, la
/// facture et l'encaissement, dans la transaction du geste. Branché sur EcrivainComptesAnnuels.cs (DCA) ; les autres dépôts le branchent
/// dans leurs lots.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source ; RigMetier = Outils\DLL\RigMetier, Automate = RIG\DLL\RigAutomate) :
///   - LES ARTICLES (Processus.moteur.cs:455-463, GenererLesArticles) : la liste d'ArticleData du processus (pour le DCA :
///     PROC_DCA.DoGenererLesArticles, PROC_DCA.cs:1968-1980), puis Facture.ConvertArticleDataToArticleUtilise (RigMetier\Facture\
///     Facture.cs:680-738) : chaque code passe par sa CORRESPONDANCE de la période tarifaire de la date de référence (la date d'arrivée :
///     PROC_DCA.cs:1972 ; Article.GetArticleCorrespondanceV2, Article.cs:278-321) ; un article absent ou en sommeil est sauté (RIG v2
///     l'écrit à compta@amitel.fr, la V3 le nomme dans le message) ; un article qui n'est ni PR ni TI refuse la validation (« Tentative
///     d'ajout d'un article non PR ou TI ») ; les frais postaux (80x sauf 806 à 809) ne sont pas facturés au client d'expédition qui a
///     une boîte au greffe (Facture.GererFraisPostaux, :1835-1849 ; AdresseBase.Toque, AdresseBase.cs:885-908) ; une quantité nulle
///     n'est pas facturée ;
///   - LE TARIF (ArticleUtilise.CreateArticleUtilise, RigMetier\Facture\ArticleUtilise.cs:119-144) : la version en vigueur de l'article
///     (Article.GetArticle), son libellé, son prix HT, son taux de TVA (Article.BaseRetournerTauxTVA), ses charges BODACC, INPI et
///     autres débours (Article.ConstruitRequete) multipliées par la quantité, le TTC arrondi au centime (au pair, Math.Round) plus les
///     charges ; ces calculs sont ceux du calcul de prix des bornes (EcrivainBornes.cs : ArticleAsync, ChargeAsync, TauxTvaAsync),
///     réutilisés ; puis Facture.SaveArticleUtilise (:858-900) : chaque article qui suit un titre (TI) lui est lié (ARTUT_ID_TITRE_LIE) ;
///   - LE CLIENT (OPE_FACTU_RCS.cs:73-155, 179-233, 262-330) : celui que l'agent choisit (son abrégé) ; sinon le premier de la liste de
///     RIG v2 -- le client de la facture du dernier dépôt validé du même processus pour ce dossier, s'il est actif et n'est pas
///     l'entreprise elle-même (FDDA 14250), avec son client d'expédition ; sinon le SIÈGE, client divers créé avec l'adresse de
///     l'entreprise (type D, abrégé TEMPO puis « DI » + identifiant sur 8 chiffres, compte 41100100, chèque, assujetti à la TVA :
///     Client.Sauve, Client.cs:480-560 -- un client divers de mêmes civilité, nom, prénom et adresse est repris au lieu d'être recréé,
///     GetClientTypeClientAutreQueC) ; le client d'expédition différent du client est noté sur la demande (DMND_ID_CLIENT_EXPEDITION,
///     OPE_FACTU_RCS.cs:113-119) ;
///   - LES CONTRÔLES (ErreurValidation de RIG v2 : le champ et son message ; ici « « Facturation › <champ> » : <message> ») : un client
///     sans adresse (« Le client à facturer (...) n'a pas d'adresse. », Rig_Etape_Facture\OPE_FACTU_GESTCOM.cs:980-984) ; une demande
///     venue de l'INPI ne se facture pas à un client en compte (Automate\OPERATION\Facture\OPE_FACTU_GESTCOM.cs:333-338) ; l'encaissement
///     à montant nul ou de signe contraire au mode (OPE_FACTU_ENCAISS.cs:204-217) et le mode hors de la liste (EcritureEncaissements.
///     ModeAsync, réutilisé) ; aucun client possible : le mode de facturation exigé (OPE_FACTU_GESTCOM.cs:322-331) ;
///   - LA FACTURE : PROC_FACTURE par le moteur (Processus.TableauFacture.cs:14-29, Processus.moteur.cs:509) -- les règles
///     d'EcritureFactures.FacturerDemandeAsync (Facture.Sauve : numéro, TVA, TTC, adresse, articles rattachés, demande facturée),
///     réutilisées, pas recopiées ;
///   - L'ENCAISSEMENT (OPE_FACTU_ENCAISS : espèces, chèque... -- la liste MODE_PAIEMENT utilisable en saisie) : un encaissement du jour,
///     du montant saisi (par défaut le TTC de la facture), ventilé sur l'affaire et le client de la facture (EcritureEncaissements.
///     EcrireAsync, réutilisé). Sans mode, rien n'est encaissé : la facture reste due sur le COMPTE du client (un client en compte la
///     règle sur son relevé) ;
///   - LES RÉCLAMATIONS ET REFUS NON FACTURÉS du dossier (RECLAMATION_REFUS_A_FACTURER : DossierRCS.ReclamationsNonFacturees et
///     RefusNonFactures, DossierRCS.cs:1749-1758 ; leurs articles, ReclamationRefusAFacturer.cs:145-196), ajoutés quand l'agent coche
///     « Ajout frais réclamation » ou « Ajout frais refus » (PROC_DCA.cs:1914-1950).
/// LES ARTICLES SONT MODIFIABLES COMME DANS LE TABLEAU DE FACTURATION DE RIG v2 : « Facturation › Articles » saisi (un article par ligne,
/// « code » ou « code x quantité ») remplace les articles calculés ; vide, ce sont eux. Le message du geste les nomme un par un.
/// NON REPRIS (nommés) : la composition d'un titre ajouté à la main (ArticleData.TraiterCodeTitre du tableau de facturation : la V3
/// facture le titre seul, comme le DCA) ; le client d'expédition repris des demandes d'édition du dernier dépôt (LigneEdition,
/// DemandeEdition : OPE_FACTU_RCS.cs:199-211) ; le premier dirigeant proposé quand le siège n'a pas d'adresse (OPE_FACTU_RCS.cs:309-330 :
/// l'agent saisit l'abrégé) ; le mode « Tarifer » (une tarification sans facture) ; les références client, l'« à l'attention de » et le
/// courriel (Exprimer, OPE_FACTU_RCS.cs:234-260) ; l'arrivée et le reçu de l'encaissement ; le tiers payeur d'un compte PC (refusé par
/// EcritureFactures) ; le flux XML de la facture, son édition et sa signature NF525 (EcritureFactures.cs, NON REPRIS).
/// </summary>
internal static class FacturationV2
{
    /// <summary>L'étape et ses champs, au mot près du descripteur (FonctionsRetrouvees.cs, PROC_DCA).</summary>
    internal const string Etape = "Facturation";

    internal const string ChampClient = "Client à facturer", ChampExpedition = "Client d'expédition", ChampArticles = "Articles",
                          ChampMode = "Mode de paiement", ChampMontant = "Montant encaissé", ChampTitre = "N° de titre", ChampBanque = "Banque",
                          ChampPayeur = "Payeur", ChampFraisReclamation = "Ajout frais réclamation", ChampFraisRefus = "Ajout frais refus";

    /// <summary>Les saisies de l'étape, que l'écrivain du dépôt lit en plus des siennes.</summary>
    internal static readonly string[] Saisies =
        [.. new[] { ChampClient, ChampExpedition, ChampArticles, ChampMode, ChampMontant, ChampTitre, ChampBanque, ChampPayeur,
                    ChampFraisReclamation, ChampFraisRefus }.Select(c => GesteEcran.Cle(Etape, c))];

    /// <summary>L'erreur d'un champ de l'étape (ErreurValidation de RIG v2 : le champ, puis son message) : le champ passe en rouge avec son
    /// message (IssueGeste.Champ, lot 1 du plan-0b5d53ce), le motif le nomme.</summary>
    internal static IssueGeste Erreur(string champ, string message)
        => IssueGeste.Refuser($"« {GesteEcran.Cle(Etape, champ)} » : {message}", [IssueGeste.Champ(Etape, champ, message)]);

    /// <summary>Un ArticleData de RIG v2 : le code (avant correspondance), la quantité, le commentaire, la demande facturée (null : celle
    /// du dépôt).</summary>
    internal sealed record ArticleDemande(string Code, int Quantite, string? Commentaire = null, string? NumDemande = null)
    {
        /// <summary>ArticleData.TraiterCodeTitre (RigMetier Facture\ArticleData.cs:17, vrai par defaut, :46-70) : un TITRE (TI) calcule par la
        /// procedure est facture AVEC sa composition (Facture.ConvertArticleDataToArticleUtilise, Facture.cs:718-728 : chaque article de la
        /// composition, quantite x quantite de composition, sans commentaire) -- le DASBEN : 18-BENMOD = 18-84-2 + 801 (lot 7 du plan-0b5d53ce).
        /// Faux pour les articles saisis a la main (leur composition n'est pas reprise : en-tete, NON REPRIS).</summary>
        public bool TraiterCodeTitre { get; init; } = true;
    }

    /// <summary>Le client retenu : existant (Id), ou le siège à créer en client divers (IdAdresse du siège).</summary>
    internal sealed record ClientChoisi(int? Id, string Abrege, string Type, string Civilite, string Nom, string? Prenom, int? IdAdresseSiege,
                                        bool ComptePc = false);

    /// <summary>L'encaissement saisi (OPE_FACTU_ENCAISS) ; montant null : le TTC de la facture.</summary>
    internal sealed record EncaissementSaisi(string Mode, decimal? Montant, string? Titre, string? Banque, string? Payeur);

    /// <summary>Un article tarifé (ArticleUtilise.CreateArticleUtilise), prêt à écrire : son code après correspondance, son type (PR, TI),
    /// son libellé, son prix HT, son taux de TVA, ses charges BODACC, INPI et autres (multipliées par la quantité), son TTC.</summary>
    internal sealed record LigneTarifee(string Code, int Quantite, string? Commentaire, string? NumDemande, string Type, string Libelle,
                                        decimal PrixUht, double Taux, decimal Bodacc, decimal Inpi, decimal Autre, decimal Ttc);

    /// <summary>Ce que les contrôles ont retenu, AVANT toute écriture : le client, le client d'expédition, les articles tarifés (et ceux
    /// que les tarifs du greffe n'ont pas), les réclamations et refus à marquer facturés, l'encaissement et le TTC de la facture.</summary>
    internal sealed record Preparation(ClientChoisi Client, ClientChoisi? Expedition, IReadOnlyList<LigneTarifee> Lignes, IReadOnlyList<string> Ignores,
                                       IReadOnlyList<int> FraisFactures, EncaissementSaisi? Encaissement, decimal Ttc);

    /// <summary>La demande du dépôt, écrite par l'écrivain : son identifiant, son numéro, son affaire.</summary>
    internal sealed record DemandeAFacturer(int IdDemande, string Numero, int IdAffaire);

    /// <summary>Un article écrit : son code (après correspondance), sa quantité, son TTC.</summary>
    internal sealed record ArticleEcrit(int Id, string Code, int Quantite, decimal Ttc);

    /// <summary>Ce que la facturation a écrit.</summary>
    internal sealed record Facturation(EcritureFactures.FactureEcrite Facture, IReadOnlyList<ArticleEcrit> Articles, int? Encaissement,
                                       decimal? MontantEncaisse, string? Mode, string? ClientCree, string ClientNom, IReadOnlyList<string> Ignores)
    {
        /// <summary>Le compte rendu du message du geste : la facture, ses articles, l'encaissement.</summary>
        public string Message()
        {
            var texte = $"facture n°{Facture.Numero} de {CriteresConsultation.Euros(Facture.Ttc)} TTC (dont TVA {CriteresConsultation.Euros(Facture.Tva)}) " +
                        (ClientCree is null ? $"pour le client {Facture.Abrege}" : $"pour le nouveau client divers {ClientNom}") + ", articles " +
                        string.Join(", ", Articles.Select(a => a.Quantite == 1 ? a.Code : $"{a.Code} x {a.Quantite}"));
            if (Encaissement is not null) texte += $", encaissement de {CriteresConsultation.Euros(MontantEncaisse ?? 0)} ({Mode})";
            if (Ignores.Count > 0) texte += $" ; non facturés (absents ou en sommeil dans les tarifs du greffe) : {string.Join(", ", Ignores)}";
            return texte;
        }

        /// <summary>Les lignes du journal des gestes : la facture, le client créé, l'encaissement.</summary>
        public IEnumerable<TraceGeste> Traces(int? idClientCree)
        {
            yield return EcritureFactures.Trace(Facture);
            if (ClientCree is not null && idClientCree is { } id)
                yield return new TraceGeste("client", $"le client {ClientCree}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Abrege = ClientCree, Type = "D", Demande = Facture.Demande });
            if (Encaissement is { } e)
                yield return new TraceGeste("encaissement", $"l'encaissement n°{e}", e.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Montant = MontantEncaisse, Mode, Facture = Facture.Numero, Client = Facture.Abrege });
        }
    }

    private static bool Coche(string? valeur) => valeur is "true" or "1" or "oui" or "Oui";

    private static string Saisi(GesteEnCours geste, string champ) => (geste.Valeur(Etape, champ) ?? "").Trim();

    // ------------------------------------------------------------ 1. LES CONTRÔLES (avant toute écriture)

    /// <summary>
    /// Les contrôles de l'étape « Facturation » (DoVerifier de RIG v2) et la TARIFICATION, AVANT toute écriture (« Vérifier » s'arrête à la
    /// première écriture, décision du lot 1 du plan-0b5d53ce) : les articles saisis, le client et le client d'expédition, les articles
    /// tarifés à la date de référence (<paramref name="calcules"/> : ceux du processus ; les saisis les remplacent), l'encaissement.
    /// Rend ce qui est retenu, ou l'erreur du champ (rien n'est écrit). <paramref name="inpi"/> : la demande vient de l'INPI.
    /// </summary>
    internal static async Task<(Preparation? Preparation, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite,
        string codeProcessus, IReadOnlyList<ArticleDemande> calcules, DateTime dateReference, bool inpi, CancellationToken ct)
    {
        // Les articles modifiés à la main (le tableau de facturation).
        List<ArticleDemande>? saisis = null;
        if (Saisi(geste, ChampArticles) is { Length: > 0 } texte)
        {
            saisis = [];
            foreach (var ligne in texte.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var morceaux = ligne.Split(['x', 'X', '×'], 2, StringSplitOptions.TrimEntries);
                var quantite = 1;
                if (morceaux[0].Length == 0 || morceaux[0].Contains(' ')
                    || (morceaux.Length == 2 && !int.TryParse(morceaux[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out quantite)))
                    return (null, Erreur(ChampArticles, $"la ligne « {ligne} » est illisible : un code article par ligne, suivi s'il le faut de « x » et de la quantité (« 801 x 2 »)."));
                saisis.Add(new ArticleDemande(morceaux[0], quantite) { TraiterCodeTitre = false });
            }
        }

        // Le client et le client d'expédition.
        var (client, expedition, refusClient) = await ClientsAsync(geste, entite, codeProcessus, ct);
        if (client is null) return (null, refusClient);
        // OPE_FACTU_GESTCOM.cs:333-338 : une demande venue de l'INPI ne se facture pas à un client en compte ; un compte PC a un tiers
        // payeur, que la V3 ne reprend pas (EcritureFactures.FacturerDemandeAsync le refuse aussi).
        if (inpi && client.Type == "C")
            return (null, Erreur(ChampClient, "Cette demande vient de l'INPI : vous ne pouvez pas facturer un client en compte. Vous devez sélectionner un client divers."));
        if (client.ComptePc)
            return (null, Erreur(ChampClient, $"Le client {client.Abrege} est un compte de procédure collective : son tiers payeur (Facture.Sauve, " +
                                              "SauveTiersPayeur) n'est pas repris par la V3. Rien n'est facturé."));

        // Les articles : calculés ou saisis, plus les réclamations et refus cochés, TARIFÉS (Facture.ConvertArticleDataToArticleUtilise).
        var fraisReclamation = Coche(geste.Valeur(Etape, ChampFraisReclamation));
        var fraisRefus = Coche(geste.Valeur(Etape, ChampFraisRefus));
        var (frais, fraisFactures) = await ReclamationsRefusAsync(geste, fraisReclamation, fraisRefus, entite, codeProcessus, ct);
        // PROC_DCA.cs:1918-1950 : case cochée SANS réclamation (de cette demande) ni refus non facturés enregistrés, RIG v2 facture les frais
        // d'UNE réclamation ou d'UN refus du processus (_ArticlesReclamation, _ArticlesRefus, PROC_DCA.cs:334-412) ; la V3 ne les calcule pas
        // et le dit au champ, jamais en silence : l'agent les saisit dans « Articles », comme au tableau de facturation.
        if (fraisReclamation && !frais.Any(a => a.Code.EndsWith("RCDCAREC", StringComparison.Ordinal)))
            return (null, Erreur(ChampFraisReclamation, "aucune réclamation non facturée n'est enregistrée pour cette demande : les frais d'une réclamation " +
                                                        "(21-RCDCAREC et sa lettre), que RIG v2 ajoute alors, ne sont pas calculés par la V3 ; décochez la case et " +
                                                        "saisissez ces articles dans « Articles »."));
        if (fraisRefus && !frais.Any(a => a.Code.EndsWith("RCDCARET", StringComparison.Ordinal)))
            return (null, Erreur(ChampFraisRefus, "aucun refus non facturé n'est enregistré pour ce dossier : les frais d'un refus (21-RCDCARET, le " +
                                                  "dépôt refusé et sa lettre), que RIG v2 ajoute alors, ne sont pas calculés par la V3 ; décochez la case et " +
                                                  "saisissez ces articles dans « Articles »."));
        var boiteAuGreffe = await BoiteAuGreffeAsync(geste, expedition?.Id ?? client.Id, client.IdAdresseSiege, ct);
        var (lignes, ignores, nonPrTi) = await TarifierLignesAsync(geste, (saisis ?? calcules).Concat(frais), dateReference, boiteAuGreffe, ct);
        if (nonPrTi is not null) return (null, Erreur(ChampArticles, nonPrTi));
        if (lignes.Count == 0)
            return (null, Erreur(ChampArticles, "Aucun article à facturer : les articles de la demande sont absents ou en sommeil dans les tarifs du greffe " +
                                                $"({string.Join(", ", ignores)})."));
        var (_, ttc) = EcritureFactures.Montants(lignes.Select(l => (l.PrixUht, (decimal)l.Taux, l.Quantite, l.Bodacc, l.Inpi, l.Autre)));

        // L'encaissement (OPE_FACTU_ENCAISS.DoVerifier, :196-235).
        EncaissementSaisi? encaissement = null;
        var mode = Saisi(geste, ChampMode).ToUpperInvariant();
        var texteMontant = Saisi(geste, ChampMontant);
        if (mode.Length == 0 && (texteMontant.Length > 0 || Saisi(geste, ChampTitre).Length > 0 || Saisi(geste, ChampBanque).Length > 0))
            return (null, Erreur(ChampMode, "Mode de règlement manquant : un encaissement saisi a son mode de paiement (espèces, chèque...)."));
        if (mode.Length > 0)
        {
            decimal? montant = null;
            if (texteMontant.Length > 0)
            {
                if (!decimal.TryParse(texteMontant.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m))
                    return (null, Erreur(ChampMontant, $"« {texteMontant} » n'est pas un montant."));
                if (m == 0) return (null, Erreur(ChampMontant, "Le montant ne peut pas être égal à zéro"));
                montant = decimal.Round(m, 2);
            }
            var (type, refusMode) = await EcritureEncaissements.ModeAsync(geste, mode, montant ?? ttc, ct);
            if (type is null) return (null, Erreur(refusMode!.Contains("montant", StringComparison.Ordinal) ? ChampMontant : ChampMode, refusMode));
            encaissement = new EncaissementSaisi(mode, montant, Saisi(geste, ChampTitre), Saisi(geste, ChampBanque), Saisi(geste, ChampPayeur));
        }
        return (new Preparation(client, expedition, lignes, ignores, fraisFactures, encaissement, ttc), null);
    }

    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- la facture d'une instance (section 4) tarife ses articles
    // comme celle d'un depot (Facture.ConvertArticleDataToArticleUtilise, la meme fonction dans RIG v2) : la boucle de PreparerAsync en est
    // extraite telle quelle (TarifierLignesAsync) ; sa regle ne change pas (banc PROC_DCA vert).
    /// <summary>
    /// Facture.ConvertArticleDataToArticleUtilise (Facture.cs:680-738) : chaque article non nul passe par sa correspondance a
    /// <paramref name="dateReference"/>, est saute s'il est absent ou en sommeil (nomme dans les ignores), refuse s'il n'est ni PR ni TI
    /// (« Tentative d'ajout d'un article non PR ou TI », rendu en refus) ; pas de frais postaux pour une boite au greffe
    /// (Facture.GererFraisPostaux) ; un titre calcule emporte sa composition (Facture.cs:718-728).
    /// </summary>
    private static async Task<(List<LigneTarifee> Lignes, List<string> Ignores, string? NonPrTi)> TarifierLignesAsync(GesteEnCours geste,
        IEnumerable<ArticleDemande> articles, DateTime dateReference, bool boiteAuGreffe, CancellationToken ct)
    {
        var lignes = new List<LigneTarifee>();
        var ignores = new List<string>();
        foreach (var a in articles.Where(a => a.Quantite != 0))
        {
            var code = await CorrespondanceAsync(geste, a.Code, dateReference, ct);
            if (code is null || await EcrivainBornes.ArticleAsync(geste, code, ct) is not { } article) { ignores.Add(code ?? a.Code); continue; }
            if (article.Type is not ("PR" or "TI")) return (lignes, ignores, $"Tentative d'ajout d'un article non PR ou TI : {code}");
            // Facture.GererFraisPostaux : pas de frais postaux pour une boîte au greffe.
            if (boiteAuGreffe && code.StartsWith("80", StringComparison.Ordinal) && code is not ("806" or "807" or "808" or "809")) continue;
            lignes.Add(await TarifierAsync(geste, a, code, article, ct));
            // Le titre calcule et sa composition (Facture.cs:718-728) ; les frais postaux d'une boite au greffe sautes de meme.
            if (article.Type == "TI" && a.TraiterCodeTitre)
                foreach (var (fils, quantite) in await CompositionAsync(geste, article.Id, ct))
                {
                    if (await EcrivainBornes.ArticleAsync(geste, fils, ct) is not { } compose) { ignores.Add(fils); continue; }
                    if (boiteAuGreffe && fils.StartsWith("80", StringComparison.Ordinal) && fils is not ("806" or "807" or "808" or "809")) continue;
                    lignes.Add(await TarifierAsync(geste, new ArticleDemande(fils, a.Quantite * quantite, null, a.NumDemande), fils, compose, ct));
                }
        }
        return (lignes, ignores, null);
    }

    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- le refus non facturé d'un DCA adresse sa lettre au client
    // d'expédition de la facture (PROC_DCA.cs:966) sans émettre de facture : le choix du client et la création du client divers, jusque-là
    // dans PreparerAsync et EcrireAsync, en sont extraits tels quels (ClientsAsync, ClientAsync) ; leur règle ne change pas (banc PROC_DCA vert).
    /// <summary>
    /// Le client et le client d'expédition de l'étape « Facturation » (OPE_FACTU_GESTCOM : l'abrégé saisi, sinon le client du dernier dépôt
    /// facturé du processus et son client d'expédition, sinon le siège à créer en client divers) ; le client d'expédition égal au client est
    /// retiré. Lu AVANT toute écriture ; sans client, l'erreur du champ. Sert aussi la lettre d'une réclamation ou d'un refus NON facturé :
    /// RIG v2 l'adresse au client d'expédition de la facture même quand la facture n'est pas émise (this.facture.clientexpe, PROC_DCA.cs:966 ;
    /// plan-0b5d53ce, lot 5, 03/12/2026 -- extrait de PreparerAsync sans changer sa règle).
    /// </summary>
    internal static async Task<(ClientChoisi? Client, ClientChoisi? Expedition, IssueGeste? Refus)> ClientsAsync(GesteEnCours geste,
        DepotsRcsV2.EntiteRcs entite, string codeProcessus, CancellationToken ct)
    {
        ClientChoisi? client, expedition = null;
        if (Saisi(geste, ChampClient) is { Length: > 0 } abrege)
        {
            var (lu, refus) = await ClientSaisiAsync(geste, ChampClient, abrege, ct);
            if (lu is null) return (null, null, refus);
            client = lu;
        }
        else
        {
            var (dernier, expeDernier) = await DernierClientAsync(geste, entite, codeProcessus, ct);
            client = dernier ?? await SiegeAsync(geste, entite, ct);
            expedition = expeDernier;
            if (client is null)
                return (null, null, Erreur(ChampClient, "Le mode de facturation doit être sélectionné dans l'étape 'Facturation -> Gestion Commerciale' ou la facturation " +
                                                        "doit être décochée dans la barre d'outils pour valider le processus. Aucun client n'est proposé : le siège n'a pas " +
                                                        "d'adresse et aucun dépôt précédent n'est facturé ; saisir l'abrégé du client à facturer."));
        }
        if (Saisi(geste, ChampExpedition) is { Length: > 0 } abregeExpedition)
        {
            var (lu, refus) = await ClientSaisiAsync(geste, ChampExpedition, abregeExpedition, ct);
            if (lu is null) return (null, null, refus);
            expedition = lu;
        }
        if (expedition is not null && client.Id is { } idClient && expedition.Id == idClient) expedition = null;
        return (client, expedition, null);
    }

    /// <summary>
    /// L'identifiant du client <paramref name="client"/> : existant, ou le client divers du siège créé (Client.Sauve : abrégé TEMPO, puis
    /// « DI » + identifiant sur 8 chiffres, l'adresse du siège). Rend aussi l'abrégé créé (null pour un client existant).
    /// </summary>
    internal static async Task<(int Id, string? Cree)> ClientAsync(GesteEnCours geste, ClientChoisi client, CancellationToken ct)
    {
        if (client.Id is { } existant) return (existant, null);
        var nom = client.Nom.Length > 255 ? client.Nom[..255] : client.Nom;
        var idClient = await geste.InsererAsync("rec.Client", "Id", new Dictionary<string, object?>
        {
            ["Abrege"] = Client.AbregeTempo, ["NumeroCompte"] = "41100100", ["Nom"] = nom, ["Prenom"] = client.Prenom, ["Type"] = "D",
            ["Civilite"] = client.Civilite, ["Statut"] = "A", ["ModePaiement"] = "CH", ["AssujettiTva"] = true, ["ReleveFacture"] = false,
            ["EstComptePc"] = false, ["EstCompteWeb"] = false, ["DateDerniereModification"] = geste.Maintenant,
        }, ct);
        var cree = "DI" + idClient.ToString("D8", CultureInfo.InvariantCulture);
        await geste.EcrireAsync("UPDATE rec.Client SET Abrege = @a WHERE Id = @id", ct, new SqlParameter("@a", cree), new SqlParameter("@id", idClient));
        await CreationPcV2.AjouterAdresseClientAsync(geste, idClient, client.IdAdresseSiege!.Value, ct);
        return (idClient, cree);
    }

    /// <summary>La composition de l'article <paramref name="idArticle"/> (Article.LitComposition) : le code de chaque article et sa quantite.</summary>
    private static async Task<List<(string Code, int Quantite)>> CompositionAsync(GesteEnCours geste, int idArticle, CancellationToken ct)
    {
        var composition = new List<(string, int)>();
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.ARTICLE_COMPOSITION", ct)) return composition;
        await using var r = await geste.LireAsync("""
            SELECT RTRIM(f.ARTCL_CODE_ARTICLE_RIG), ISNULL(c.X_ARTCP_QUANTITE, 1)
            FROM v2.ARTICLE_COMPOSITION AS c JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE c.X_ARTCP_ID_ARTCL_PERE = @id ORDER BY f.ARTCL_ID_ARTCL
            """, ct, new SqlParameter("@id", idArticle));
        while (await r.ReadAsync(ct)) composition.Add((r.GetString(0), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture)));
        return composition;
    }

    /// <summary>Un client saisi par son abrégé : existant, actif, avec une adresse.</summary>
    private static async Task<(ClientChoisi? Client, IssueGeste? Refus)> ClientSaisiAsync(GesteEnCours geste, string champ, string abrege, CancellationToken ct)
    {
        ClientChoisi client;
        string statut;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.Id, RTRIM(c.Abrege), RTRIM(c.Type), ISNULL(RTRIM(c.Civilite), ''), RTRIM(c.Nom), RTRIM(c.Prenom), ISNULL(c.Statut, 'A'),
                   CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id) THEN 1 ELSE 0 END), c.EstComptePc
            FROM rec.Client AS c WHERE c.Abrege = @a ORDER BY c.Id
            """, ct, new SqlParameter("@a", abrege)))
        {
            if (!await r.ReadAsync(ct)) return (null, Erreur(champ, $"Aucun client n'a l'abrégé « {abrege} » dans la base du greffe."));
            client = new ClientChoisi(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5), null,
                                      r.GetBoolean(8));
            statut = r.GetString(6);
            if (!r.GetBoolean(7)) return (null, Erreur(champ, $"Le client à facturer ({client.Abrege}) n'a pas d'adresse."));
        }
        if (statut == "S") return (null, Erreur(champ, $"Le client {client.Abrege} est en sommeil : RIG v2 ne le propose pas."));
        return (client, null);
    }

    /// <summary>
    /// OPE_FACTU_RCS._GetClientLastDemande (:179-233) : le client de la facture du dernier dépôt validé du même processus pour ce
    /// dossier, actif et autre que l'entreprise elle-même (FDDA 14250), et son client d'expédition (DMND_ID_CLIENT_EXPEDITION), actif.
    /// </summary>
    private static async Task<(ClientChoisi? Client, ClientChoisi? Expedition)> DernierClientAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite,
        string codeProcessus, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.FACTURE", ct)) return (null, null);
        var avecExpedition = await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_ID_CLIENT_EXPEDITION", ct);
        int idClient;
        int? idExpedition;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) f.FACTU_ID_CLIEN, {(avecExpedition ? "d.DMND_ID_CLIENT_EXPEDITION" : "CAST(NULL AS int)")}
            FROM v2.DEMANDE AS d JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE
            WHERE d.{(entite.EstDossier ? "DMND_ID_DSRCS" : "DMND_ID_AUTRE")} = @e AND d.DMND_CODE_PROSS = @p AND d.DMND_ETAT_DEMANDE = 'V'
                  AND f.FACTU_ID_CLIEN IS NOT NULL
            ORDER BY d.DMND_ID_DMND DESC
            """, ct, new SqlParameter("@e", entite.Id), new SqlParameter("@p", codeProcessus)))
        {
            if (!await r.ReadAsync(ct)) return (null, null);
            idClient = r.GetInt32(0);
            idExpedition = r.IsDBNull(1) ? null : r.GetInt32(1);
        }
        var client = await ClientActifAsync(geste, idClient, ct);
        if (client is null) return (null, null);
        var expedition = idExpedition is { } e && e != idClient ? await ClientActifAsync(geste, e, ct) : null;
        // FDDA 14250 : pas le client de DCA si c'est l'entreprise elle-même (Entreprise.NomEntreprise == Client.GetDesignation()).
        var designation = string.Join(" ", new[] { client.Nom, client.Prenom ?? "" }.Where(s => s.Length > 0));
        return string.Equals(designation, entite.Designation.Trim(), StringComparison.OrdinalIgnoreCase) ? (null, expedition) : (client, expedition);
    }

    private static async Task<ClientChoisi?> ClientActifAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT RTRIM(Abrege), RTRIM(Type), ISNULL(RTRIM(Civilite), ''), RTRIM(Nom), RTRIM(Prenom), EstComptePc FROM rec.Client
            WHERE Id = @id AND ISNULL(Statut, 'A') = 'A'
            """, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct)
            ? new ClientChoisi(id, r.IsDBNull(0) ? "" : r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), null,
                               r.GetBoolean(5))
            : null;
    }

    /// <summary>
    /// Le SIÈGE (AddClientSiegeEtPremierDirigeant, OPE_FACTU_RCS.cs:262-308) : l'entreprise du dossier avec l'adresse de son établissement
    /// (rec.Entreprise.IdAdresse) -- civilité, nom (dénomination d'une personne morale, patronyme et prénom d'une personne physique). Sans
    /// adresse, pas de siège. Un client divers de mêmes civilité, nom, prénom et adresse est repris (Client.Sauve, GetClientTypeClientAutreQueC,
    /// Client.cs:488-512) ; sinon il sera créé à l'écriture.
    /// </summary>
    private static async Task<ClientChoisi?> SiegeAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, CancellationToken ct)
    {
        string civilite, nom;
        string? prenom;
        int idAdresse;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) ISNULL(RTRIM(e.Civilite), ''), RTRIM(e.Denomination), RTRIM(e.Patronyme), RTRIM(e.Prenom), e.IdAdresse
            FROM rec.Entreprise AS e
            WHERE e.Id = {(entite.EstDossier ? "(SELECT d.IdEntreprise FROM rec.DossierRcs AS d WHERE d.Id = @e)" : "(SELECT n.NINSC_ID_RPRTR FROM v2.NON_INSCRIT AS n WHERE n.NINSC_ID_NINSC = @e)")}
            """, ct, new SqlParameter("@e", entite.Id)))
        {
            if (!await r.ReadAsync(ct) || r.IsDBNull(4)) return null;
            civilite = r.GetString(0);
            var patronyme = r.IsDBNull(2) ? "" : r.GetString(2);
            nom = entite.PersonnePhysique && patronyme.Length > 0 ? patronyme : r.IsDBNull(1) ? "" : r.GetString(1);
            prenom = entite.PersonnePhysique && !r.IsDBNull(3) ? r.GetString(3) : null;
            idAdresse = r.GetInt32(4);
        }
        return await ClientDiversAsync(geste, civilite, nom, prenom, idAdresse, ct);
    }

    /// <summary>Un client divers (type D) de ces civilite, nom, prenom et adresse : celui qui existe deja est repris (Client.Sauve,
    /// GetClientTypeClientAutreQueC, Client.cs:488-512), sinon il sera cree a l'ecriture (abrege TEMPO). Client.Sauve (:483-484) : une
    /// civilite vide devient « PM », un nom vide « . ». Le siege d'un depot (SiegeAsync) et le client d'une instance (ClientInstanceAsync).</summary>
    private static async Task<ClientChoisi> ClientDiversAsync(GesteEnCours geste, string civilite, string nom, string? prenom, int idAdresse,
        CancellationToken ct)
    {
        if (civilite.Length == 0) civilite = "PM";
        if (nom.Length == 0) nom = ".";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.Id, RTRIM(c.Abrege) FROM rec.Client AS c
            WHERE c.Type <> 'C' AND ISNULL(RTRIM(c.Civilite), '') = @civ AND RTRIM(c.Nom) = @nom AND ISNULL(RTRIM(c.Prenom), '') = @prenom
                  AND EXISTS (SELECT 1 FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.IdAdresse = @adresse)
            ORDER BY c.Id
            """, ct, new SqlParameter("@civ", civilite), new SqlParameter("@nom", nom), new SqlParameter("@prenom", prenom ?? ""),
            new SqlParameter("@adresse", idAdresse)))
            if (await r.ReadAsync(ct))
                return new ClientChoisi(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1), "D", civilite, nom, prenom, null);
        return new ClientChoisi(null, Client.AbregeTempo, "D", civilite, nom, prenom, idAdresse);
    }

    private static class Client
    {
        /// <summary>Client.ABREGE_TEMPO (Client.cs:26) : l'abrégé d'un client divers pas encore enregistré.</summary>
        internal const string AbregeTempo = "TEMPO";
    }

    // ------------------------------------------------------------ 2. LES ARTICLES DU PROCESSUS : CORRESPONDANCE, RÉCLAMATIONS ET REFUS

    /// <summary>
    /// Article.GetArticleCorrespondanceV2 (Article.cs:278-321) : le code de l'article de la période tarifaire de <paramref name="date"/>,
    /// dans le regroupement de correspondances du code (ArticleCorresp.GetArticleCorrespByCodeArticle, ArticleCorresp.cs:27-32). Sans
    /// correspondance, le code lui-même ; null quand la correspondance de la période n'a pas de code (RIG v2 saute alors l'article).
    /// </summary>
    internal static async Task<string?> CorrespondanceAsync(GesteEnCours geste, string code, DateTime date, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.ARTICLE_CORRESP", ct) || !await DemandeClotureeV2.TableAsync(geste, "v2.ARTICLE_CORRESP_PERIODE", ct))
            return code;
        var lignes = new List<(string? Base, string? Corresp, int Periode, DateTime? DebutPeriode)>();
        await using (var r = await geste.LireAsync("""
            SELECT ac.ARTCO_CODE_ARTICLE_BASE, ac.ARTCO_CODE_ARTICLE_CORRESP, ac.ARTCO_ID_ARCOP, p.ARCOP_DATE_DEBUT
            FROM v2.ARTICLE_CORRESP AS ac LEFT JOIN v2.ARTICLE_CORRESP_PERIODE AS p ON p.ARCOP_ID_ARCOP = ac.ARTCO_ID_ARCOP
            WHERE ac.ARTCO_REGROUPEMENT = (SELECT TOP (1) x.ARTCO_REGROUPEMENT FROM v2.ARTICLE_CORRESP AS x
                                           WHERE x.ARTCO_CODE_ARTICLE_CORRESP = @c OR x.ARTCO_CODE_ARTICLE_BASE = @c)
            ORDER BY ac.ARTCO_ID_ARTCO
            """, ct, new SqlParameter("@c", code)))
            while (await r.ReadAsync(ct))
                lignes.Add((r.IsDBNull(0) ? null : r.GetString(0).Trim(), r.IsDBNull(1) ? null : r.GetString(1).Trim(),
                            r.IsDBNull(2) ? 0 : Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture), r.IsDBNull(3) ? null : r.GetDateTime(3)));
        if (lignes.Count == 0) return code;

        // La période à appliquer : celle qui couvre la date (début nul : depuis toujours ; fin nulle : à ce jour), la première par début.
        int periode;
        DateTime? debut, fin;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ARCOP_ID_ARCOP, ARCOP_DATE_DEBUT, ARCOP_DATE_FIN FROM v2.ARTICLE_CORRESP_PERIODE
            WHERE (ARCOP_DATE_DEBUT IS NULL OR ARCOP_DATE_DEBUT <= @d) AND (ARCOP_DATE_FIN IS NULL OR ARCOP_DATE_FIN > @d)
            ORDER BY ARCOP_DATE_DEBUT
            """, ct, new SqlParameter("@d", date)))
        {
            if (!await r.ReadAsync(ct)) return code;
            periode = r.GetInt32(0);
            debut = r.IsDBNull(1) ? null : r.GetDateTime(1);
            fin = r.IsDBNull(2) ? null : r.GetDateTime(2);
        }
        if (debut is null)
            // La période d'origine : l'article de base de la correspondance de la période qui la suit.
            return lignes.FirstOrDefault(l => l.DebutPeriode is { } d && d == fin) is { Periode: > 0 } suivante ? suivante.Base : code;
        if (lignes.FirstOrDefault(l => l.Periode == periode) is { Periode: > 0 } dans) return dans.Corresp;
        if (lignes.FirstOrDefault(l => l.Periode == periode + 1) is { Periode: > 0 } apres) return apres.Base;
        for (var i = periode; i > 0; i--)
            if (lignes.FirstOrDefault(l => l.Periode == i) is { Periode: > 0 } avant) return avant.Corresp;
        return code;
    }

    /// <summary>Le réglage <paramref name="code"/> du greffe (PARAMETRAGE de RIG v2, repris dans soc.Reglage) ; null s'il n'existe pas.</summary>
    internal static async Task<string?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture)?.Trim() : null;
    }

    /// <summary>RigGreffe.IsPapeete (RigTools\TOOLS\RigGreffe.cs:59-65) : le nom de la base V2 du greffe contient « PAPEETE » -- lu dans la
    /// source de sa reprise (commun.Reprise.Source).</summary>
    internal static async Task<bool> PapeeteAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Source FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Contains("PAPEETE", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Les réclamations et refus non facturés du dossier (RECLAMATION_REFUS_A_FACTURER) quand l'agent coche leurs cases, et leurs articles
    /// (ReclamationRefusAFacturerExtended.Articles, ReclamationRefusAFacturer.cs:145-196) : une réclamation (état « N ») de CETTE demande
    /// (ReclamationsNonFacturees, DossierRCS.cs:1749-1751), 21-RCDCAREC de sa date, plus 902 en dématérialisé ou 801 en lettre simple ; un
    /// refus (état « O ») non facturé du même processus (RefusNonFactures, :1755-1758), 21-RCDCARET de sa date, plus 804 en lettre simple
    /// ou 809 en recommandé. Rend les articles et les lignes à marquer facturées. Lu AVANT toute écriture : la demande du dépôt validé est
    /// neuve dans la V3 (la reprise d'une demande réclamée n'est pas reprise), elle n'a donc pas encore de réclamation à elle -- seuls les
    /// refus non facturés du dossier entrent.
    /// </summary>
    internal static async Task<(List<ArticleDemande> Articles, List<int> Lignes)> ReclamationsRefusAsync(GesteEnCours geste, bool fraisReclamation,
        bool fraisRefus, DepotsRcsV2.EntiteRcs entite, string codeProcessus, CancellationToken ct)
    {
        var articles = new List<ArticleDemande>();
        var lignes = new List<int>();
        if ((!fraisReclamation && !fraisRefus) || !await DemandeClotureeV2.TableAsync(geste, "v2.RECLAMATION_REFUS_A_FACTURER", ct)) return (articles, lignes);
        var lues = new List<(int Id, string Etat, DateTime Date, string Mode)>();
        await using (var r = await geste.LireAsync($"""
            SELECT RRAFA_ID_RRAFA, RRAFA_CODE_ETAT, RRAFA_DATE_CREATION, ISNULL(RTRIM(RRAFA_MODE_ENVOI), '') FROM v2.RECLAMATION_REFUS_A_FACTURER
            WHERE RRAFA_{(entite.EstDossier ? "ID_DSRCS" : "ID_NINSC")} = @e AND RRAFA_CODE_PROSS = @p
                  AND RRAFA_CODE_ETAT = 'O' AND NULLIF(RRAFA_NUMERO_FACTURE, '') IS NULL
            ORDER BY RRAFA_CODE_ETAT, RRAFA_ID_RRAFA
            """, ct, new SqlParameter("@e", entite.Id), new SqlParameter("@p", codeProcessus)))
            while (await r.ReadAsync(ct))
                lues.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetDateTime(2), r.GetString(3)));
        foreach (var l in lues.Where(l => l.Etat == "N" && fraisReclamation))
        {
            articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, "21-RCDCAREC", l.Date, ct) ?? "21-RCDCAREC", 1, $"le {l.Date:dd/MM/yyyy}"));
            if (l.Mode == "D") articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, "902", l.Date, ct) ?? "902", 1));
            else if (l.Mode == "LS") articles.Add(new ArticleDemande("801", 1));
            lignes.Add(l.Id);
        }
        foreach (var l in lues.Where(l => l.Etat == "O" && fraisRefus))
        {
            articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, "21-RCDCARET", l.Date, ct) ?? "21-RCDCARET", 1, $"le {l.Date:dd/MM/yyyy}"));
            if (l.Mode == "LS") articles.Add(new ArticleDemande("804", 1));
            else if (l.Mode == "LRAR") articles.Add(new ArticleDemande("809", 1));
            lignes.Add(l.Id);
        }
        return (articles, lignes);
    }

    // ------------------------------------------------------------ 3. L'ÉCRITURE

    /// <summary>
    /// Écrit la facture du dépôt préparée par <see cref="PreparerAsync"/> (aucun contrôle ici : ils sont tous passés avant la première
    /// écriture) : le client divers du siège s'il est neuf, les articles tarifés de la demande, la facture (EcritureFactures.
    /// FacturerDemandeAsync), le client d'expédition sur la demande, les refus facturés, l'encaissement. Un refus de la facture (sa
    /// numérotation) : son motif, et le socle annule tout le geste.
    /// </summary>
    /// <param name="tarifesRattaches">Les articles TARIFES (sans facture) d'une injonction que ce depot regularise et que sa facture
    /// emporte (le reglage SURV_NO_FACT_BY_TYPE_DEC, FT 18040 : DoAvantTableauEdition, OPE_EXERCICES.cs:466-475, leur donne le client de la
    /// facture ; Facture.ConvertArticleDataToArticleUtilise, Facture.cs:688, les prend dans l'affaire). Lot 5 du plan-0b5d53ce.</param>
    internal static async Task<(Facturation? Facturation, int? IdClientCree, string? Refus)> EcrireAsync(GesteEnCours geste, Preparation p,
        DemandeAFacturer d, CancellationToken ct, IReadOnlyCollection<int>? tarifesRattaches = null)
    {
        // Le client divers du siège (Client.Sauve : abrégé TEMPO, puis « DI » + identifiant sur 8 chiffres).
        var (idClient, clientCree) = await ClientAsync(geste, p.Client, ct);
        int? idClientCree = clientCree is null ? null : idClient;

        // Les articles (ArticleUtilise.CreateArticleUtilise, Facture.SaveArticleUtilise).
        var ecrits = await EcrireLignesAsync(geste, p.Lignes, d.IdAffaire, d.Numero, idClient, ct);
        foreach (var tarife in tarifesRattaches ?? [])
            await geste.EcrireAsync("UPDATE v2.ARTICLE_UTILISE SET ARTUT_ID_CLIEN = @c WHERE ARTUT_ID_ARTUT = @id", ct,
                new SqlParameter("@c", idClient), new SqlParameter("@id", tarife));

        // La facture (PROC_FACTURE par le moteur : les règles de Facture.Sauve).
        var (facture, refus) = await EcritureFactures.FacturerDemandeAsync(geste, d.Numero, ct);
        if (facture is null) return (null, null, refus);

        // Le client d'expédition sur la demande ; les refus facturés (RRAFA_NUMERO_FACTURE).
        if (p.Expedition?.Id is { } expe && await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_ID_CLIENT_EXPEDITION", ct))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_CLIENT_EXPEDITION = @c WHERE DMND_ID_DMND = @id", ct,
                new SqlParameter("@c", expe), new SqlParameter("@id", d.IdDemande));
        foreach (var ligne in p.FraisFactures)
            await geste.EcrireAsync("UPDATE v2.RECLAMATION_REFUS_A_FACTURER SET RRAFA_NUMERO_FACTURE = @f WHERE RRAFA_ID_RRAFA = @id", ct,
                new SqlParameter("@f", facture.Numero), new SqlParameter("@id", ligne));

        // L'encaissement, ventilé sur l'affaire et le client de la facture (son mode et son signe contrôlés avant toute écriture).
        int? encaissement = null;
        decimal? montant = null;
        if (p.Encaissement is { } e)
        {
            montant = e.Montant ?? facture.Ttc;
            var payeur = e.Payeur is { Length: > 0 } saisi ? saisi
                : string.Join(" ", new[] { p.Client.Civilite is "PM" or "" ? "" : p.Client.Civilite, p.Client.Nom, p.Client.Prenom ?? "" }.Where(x => x.Length > 0));
            encaissement = await EcritureEncaissements.EcrireAsync(geste, montant.Value, geste.Maintenant.Date, payeur, e.Titre, e.Mode, e.Banque, null,
                [(d.IdAffaire, facture.Client, montant.Value)], ct);
        }
        return (new Facturation(facture, ecrits, encaissement, montant, p.Encaissement?.Mode, clientCree,
                                string.Join(" ", new[] { p.Client.Civilite, p.Client.Nom, p.Client.Prenom ?? "" }.Where(x => x.Length > 0)), p.Ignores), idClientCree, null);
    }

    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- la facture d'une instance (section 4) ecrit ses articles
    // comme celle d'un depot (Facture.SaveArticleUtilise) : la boucle d'EcrireAsync en est extraite telle quelle (banc PROC_DCA vert).
    /// <summary>Les articles tarifes de la demande <paramref name="numeroDemande"/> (ArticleUtilise.CreateArticleUtilise, Facture.
    /// SaveArticleUtilise, Facture.cs:858-900) : sans numero de facture ; le titre (TI) n'est lie a rien, tout article qui le suit lui est lie.</summary>
    private static async Task<List<ArticleEcrit>> EcrireLignesAsync(GesteEnCours geste, IReadOnlyList<LigneTarifee> lignes, int idAffaire,
        string numeroDemande, int idClient, CancellationToken ct)
    {
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var colonnes = await ColonnesAsync(geste, ct);
        var ecrits = new List<ArticleEcrit>();
        int? titre = null;
        foreach (var l in lignes)
        {
            var valeurs = new Dictionary<string, object?>
            {
                ["ARTUT_ID_AFFRE"] = idAffaire, ["ARTUT_NUM_DEMANDE"] = l.NumDemande ?? numeroDemande, ["ARTUT_CODE_ARTICLE"] = l.Code,
                ["ARTUT_DATE_CREATION"] = geste.Maintenant, ["ARTUT_ID_CLIEN"] = idClient, ["ARTUT_QUANTITE"] = (short)l.Quantite,
                ["ARTUT_PRIX_UHT"] = l.PrixUht, ["ARTUT_TAUX_TVA"] = (float)l.Taux, ["ARTUT_MONTANT_BODACC"] = l.Bodacc,
                ["ARTUT_MONTANT_INPI"] = l.Inpi, ["ARTUT_MONTANT_AUTRE"] = l.Autre, ["ARTUT_MONTANT_TTC"] = l.Ttc,
            };
            if (colonnes.Contains("ARTUT_LIBELLE")) valeurs["ARTUT_LIBELLE"] = l.Libelle;
            if (colonnes.Contains("ARTUT_COMMENTAIRE") && l.Commentaire is { Length: > 0 } commentaire) valeurs["ARTUT_COMMENTAIRE"] = commentaire;
            if (colonnes.Contains("ARTUT_ID_UTLST")) valeurs["ARTUT_ID_UTLST"] = utilisateur;
            // Facture.SaveArticleUtilise (:878-890) : le titre (TI) n'est lié à rien ; tout article qui le suit lui est lié.
            if (colonnes.Contains("ARTUT_ID_TITRE_LIE") && l.Type != "TI" && titre is { } lie) valeurs["ARTUT_ID_TITRE_LIE"] = lie;
            var id = await geste.InsererAsync("v2.ARTICLE_UTILISE", "ARTUT_ID_ARTUT", valeurs, ct);
            if (l.Type == "TI") titre = id;
            ecrits.Add(new ArticleEcrit(id, l.Code, l.Quantite, l.Ttc));
        }
        return ecrits;
    }

    /// <summary>ArticleUtilise.CreateArticleUtilise (ArticleUtilise.cs:119-144) : la version en vigueur de l'article, son libellé, son prix HT,
    /// son taux de TVA, ses charges BODACC, INPI et autres multipliées par la quantité, le TTC arrondi au centime plus les charges.</summary>
    private static async Task<LigneTarifee> TarifierAsync(GesteEnCours geste, ArticleDemande a, string code, EcrivainBornes.ArticleLu article,
        CancellationToken ct)
    {
        // Le taux : celui de l'article (Article.Taux_TVA) ; un article sans prix HT (titre, taxes INPI et BODACC) est enregistré à 0 par le
        // tableau de facturation (ArticlesDataGridView.cs:513-517 et :725, la cellule « Tx TVA » relue) -- mesuré dans RIG_DEV le
        // 03/12/2026 : 35 575 des 36 073 articles à prix nul des DCA, DAS et DBE depuis 2025 portent 0 (facture 26-022773 : 26-DCA, 821, 835).
        // fix-ok: mesuré au banc (PROC_DCA.gestes bloc 12, chaîne des articles de 26-022773) -- sans cette règle, 26-DCA, 821 et 835 sortaient
        // à 20 % ; et le message nomme le client divers CRÉÉ par son nom, pas par son abrégé (« DI » + identifiant de la base, qui varie).
        var taux = article.PrixUnitaire == 0 ? 0 : await EcrivainBornes.TauxTvaAsync(geste, article.Id, ct);
        var bodacc = (decimal)await EcrivainBornes.ChargeAsync(geste, article.Id, "BO", ct) * a.Quantite;
        var inpi = (decimal)await EcrivainBornes.ChargeAsync(geste, article.Id, "IN", ct) * a.Quantite;
        var autre = (decimal)await EcrivainBornes.ChargeAsync(geste, article.Id, "DE", ct) * a.Quantite;
        var ttc = decimal.Round(article.PrixUnitaire * a.Quantite * (decimal)(1 + taux / 100), 2, MidpointRounding.ToEven) + bodacc + inpi + autre;
        return new LigneTarifee(code, a.Quantite, a.Commentaire, a.NumDemande, article.Type, await LibelleAsync(geste, article.Id, ct),
                                article.PrixUnitaire, taux, bodacc, inpi, autre, ttc);
    }

    /// <summary>AdresseBase.Toque (AdresseBase.cs:885-908) de l'adresse par défaut du client : une boîte au greffe, une case, une toque ou
    /// une boîte ordre (type spécial B, C, T, O), ou une valeur spéciale.</summary>
    private static async Task<bool> BoiteAuGreffeAsync(GesteEnCours geste, int? idClient, int? idAdresseSiege, CancellationToken ct)
    {
        const string boite = "CONVERT(bit, CASE WHEN ISNULL(a.TypeSpecial, '') IN ('B', 'C', 'T', 'O') OR LEN(ISNULL(a.ValeurSpecial, '')) > 0 THEN 1 ELSE 0 END)";
        await using var r = idClient is { } c
            ? await geste.LireAsync($"""
                SELECT TOP (1) {boite} FROM rec.ClientAdresse AS ca JOIN rec.Adresse AS a ON a.Id = ca.IdAdresse
                WHERE ca.IdClient = @c ORDER BY ca.ParDefaut DESC, ca.Id
                """, ct, new SqlParameter("@c", c))
            : await geste.LireAsync($"SELECT {boite} FROM rec.Adresse AS a WHERE a.Id = @a", ct, new SqlParameter("@a", idAdresseSiege ?? 0));
        return await r.ReadAsync(ct) && r.GetBoolean(0);
    }

    private static async Task<string> LibelleAsync(GesteEnCours geste, int idArticle, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(ARTCL_LIBELLE, '') FROM v2.ARTICLE WHERE ARTCL_ID_ARTCL = @id", ct, new SqlParameter("@id", idArticle));
        return await r.ReadAsync(ct) ? r.GetString(0) : "";
    }

    /// <summary>Les colonnes facultatives d'ARTICLE_UTILISE que la base porte (toutes dans RIG_DEV ; les tables des bancs en ont moins).</summary>
    private static async Task<HashSet<string>> ColonnesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await geste.LireAsync("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(N'v2.ARTICLE_UTILISE')", ct);
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return colonnes;
    }

    // ------------------------------------------------------------ 4. LA FACTURE D'UNE INSTANCE (plan-0b5d53ce, lot 5, 03/12/2026)
    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- la facture d'une injonction et celle du depot qui la
    // regularise etaient refusees ou non ecrites (« Non repris : la facture », InjonctionsIsurv.Message ; EcrivainComptesAnnuels, controle 5) :
    // le manque du socle note au plan s'ajoute ici, dans le fichier de la facture.

    /// <summary>
    /// LA FACTURE JUDICIAIRE D'UNE INSTANCE, COMME RIG v2 : Facture.CreateFactureSimpleFactureOuTarife (RigMetier Facture\Facture.cs:162-206),
    /// appelee par l'injonction des surveillances (PROC_ISURV._GenererFacture, SURVEILLANCES\PROC_ISURV\PROC_ISURV.cs:513-576 : TARIFEE) et
    /// par le depot qui regularise une injonction (ETP_EXERCICES.GenererFacture, PROC_DCA\ETP_EXERCICES\ETP_EXERCICES.cs:645-675 ;
    /// Surveillances.GenererFactureRetraitDuRole, Surveillances.cs:465-490). Sans client ou sans article, rien (:169). L'affaire de
    /// l'instance porte la demande (:175-176) ; les articles (ConvertArticleDataToArticleUtilise, :188 : TarifierLignesAsync) sont ecrits
    /// sans facture si elle est TARIFEE (isTarife, Facture.cs:772-799 et 861-883 : ORDOSIGN ou le depot suivant la facture), sinon la
    /// facture les emporte (Facture.Sauve : EcritureFactures.FacturerDemandeAsync) avec ses references client (le role) et son
    /// commentaire (Instance.CommentaireFacturation). Une erreur de la facture ne bloque pas le geste dans RIG v2 (le try/catch des
    /// appelants envoie un courriel a la hotline et poursuit, PROC_ISURV.cs:557-563, ETP_EXERCICES.cs:676-681) : la V3 la rend en motif,
    /// que l'appelant dit dans son message, et ecrit le reste.
    /// </summary>
    internal sealed record FactureInstance(IReadOnlyList<ArticleEcrit> Articles, EcritureFactures.FactureEcrite? Facture, string? ClientCree,
                                           string ClientNom, IReadOnlyList<string> Ignores)
    {
        /// <summary>Le compte rendu du message du geste.</summary>
        public string Message() =>
            (Facture is { } f ? $"facture n°{f.Numero} de {CriteresConsultation.Euros(f.Ttc)} TTC" : "frais tarifés (facturés plus tard)") +
            (ClientCree is null ? $" pour {ClientNom}" : $" pour le nouveau client divers {ClientNom}") + ", articles " +
            string.Join(", ", Articles.Select(a => a.Quantite == 1 ? a.Code : $"{a.Code} x {a.Quantite}")) +
            (Ignores.Count > 0 ? $" ; non facturés (absents ou en sommeil dans les tarifs du greffe) : {string.Join(", ", Ignores)}" : "");

        /// <summary>Les lignes du journal des gestes : les articles tarifes ou la facture, le client cree.</summary>
        public IEnumerable<TraceGeste> Traces(int? idClientCree, string numeroDemande)
        {
            if (Facture is { } f) yield return EcritureFactures.Trace(f);
            else
                yield return new TraceGeste("facture", $"les frais tarifés de la demande {numeroDemande}", numeroDemande, "a cree", null,
                    new { Demande = numeroDemande, Articles = string.Join(", ", Articles.Select(a => $"{a.Code} x {a.Quantite}")), Client = ClientNom });
            if (ClientCree is not null && idClientCree is { } id)
                yield return new TraceGeste("client", $"le client {ClientCree}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Abrege = ClientCree, Type = "D", Demande = numeroDemande });
        }
    }

    /// <summary>
    /// EvenementProcedure.CreateArticles (RigMetier JUDICIAIRE\EvenementProcedure.cs:2443-2493) pour une instance : les articles CEP_ARTICLE
    /// de type « I » du code <paramref name="codeEve"/> (listTypeEP, :2392-2400) dont la condition est remplie (AnalyseCondition : la lecture
    /// d'EditionsEvenementV2.Condition), a leur correspondance de <paramref name="dateApplication"/> si elle est donnee (:2470-2472), qui
    /// existent dans les tarifs (Article.GetArticle) ; leur nombre (GetNombreArticles, :2496-2580 : un nombre signe, ou les parties de la
    /// qualite nommee, distinctes par nom et adresse) ; le premier article porte <paramref name="commentaire"/> (:2483-2485). Refus : une
    /// condition ou un nombre que la V3 ne lit pas (aucun pour les evenements des injonctions de RIG_DEV, lu le 03/12/2026).
    /// </summary>
    internal static async Task<(List<ArticleDemande>? Articles, string? Refus)> ArticlesEvenementAsync(GesteEnCours geste, int idInstance, string codeEve,
        DateTime? dateApplication, string? commentaire, CancellationToken ct)
    {
        EditionsEvenementV2.Instance? inst = null;
        await using (var r = await geste.LireAsync("""
            SELECT INSTN_NUM_ROLE, INSTN_NUMERO_SOURCE, INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_CODE_ACTE_PROCE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", idInstance)))
            if (await r.ReadAsync(ct))
            {
                string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
                inst = new EditionsEvenementV2.Instance(idInstance, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), Texte("INSTN_NUMERO_SOURCE"),
                    Texte("INSTN_NATURE_AFFAIRE"), Texte("INSTN_NAT_AFF_PART"), Texte("INSTN_CODE_ACTE_PROCE"));
            }
        if (inst is null) return (null, $"L'instance {idInstance} n'existe pas dans la base du greffe.");
        var ceps = new List<(string Article, string Nombre, string Condition)>();
        await using (var r = await geste.LireAsync("""
            SELECT CEPAR_CODE_ARTICLE, ISNULL(CEPAR_NOMBRE, '1') AS Nombre, ISNULL(CEPAR_CONDITION, '') AS Condition
            FROM v2.CEP_ARTICLE WHERE CEPAR_CODE_EVE_PRO = @c AND CEPAR_TYPE_EP = 'I' ORDER BY CEPAR_NUM_ORDRE, CEPAR_ID_CEPAR
            """, ct, new SqlParameter("@c", codeEve)))
            while (await r.ReadAsync(ct)) ceps.Add((FormeLigne.Texte(r, "CEPAR_CODE_ARTICLE"), FormeLigne.Texte(r, "Nombre"), FormeLigne.Texte(r, "Condition")));
        var articles = new List<ArticleDemande>();
        foreach (var (codeArticle, nombre, condition) in ceps)
        {
            if (EditionsEvenementV2.Condition(condition, inst) is not { } remplie)
                return (null, $"La condition « {condition.Trim()} » de l'article {codeArticle} de l'événement {codeEve} n'est pas lue par la V3 : rien n'est enregistré.");
            if (!remplie) continue;
            var code = dateApplication is { } date ? await CorrespondanceAsync(geste, codeArticle, date, ct) : codeArticle;
            if (code is null || await EcrivainBornes.ArticleAsync(geste, code, ct) is null) continue;
            var (quantite, refusNombre) = await NombreArticlesAsync(geste, idInstance, nombre, ct);
            if (quantite is null)
                return (null, $"Le nombre « {nombre} » de l'article {codeArticle} de l'événement {codeEve} {refusNombre} : rien n'est enregistré.");
            articles.Add(new ArticleDemande(code, quantite.Value));
        }
        if (articles.Count > 0 && commentaire is not null) articles[0] = articles[0] with { Commentaire = commentaire };
        return (articles, null);
    }

    /// <summary>GetNombreArticles (EvenementProcedure.cs:2496-2580) : « + » et « - » deviennent « ;+ » et « ;- », chaque morceau est un nombre
    /// signe, ou une qualite de partie (D, F, I : les destinataires PART_x, une partie par nom et adresse) ; jamais moins de zero.</summary>
    private static async Task<(int? Nombre, string? Refus)> NombreArticlesAsync(GesteEnCours geste, int idInstance, string nombre, CancellationToken ct)
    {
        var total = 0;
        foreach (var morceau in nombre.Replace("+", ";+", StringComparison.Ordinal).Replace("-", ";-", StringComparison.Ordinal)
                                      .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var signe = morceau[0] == '-' ? -1 : 1;
            var valeur = morceau[0] is '+' or '-' ? morceau[1..] : morceau;
            if (int.TryParse(valeur, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) { total += signe * n; continue; }
            if (valeur is not ("D" or "F" or "I")) return (null, $"nomme « {valeur} », un destinataire que la V3 ne compte pas pour une instance");
            await using var r = await geste.LireAsync("""
                SELECT COUNT(*) FROM (SELECT DISTINCT ISNULL(PRT_DESIGNATION, ''), ISNULL(PRT_ID_ADRBS, 0) AS A FROM v2.PARTIE
                                      WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = @q) AS x
                """, ct, new SqlParameter("@i", idInstance), new SqlParameter("@q", valeur));
            await r.ReadAsync(ct);
            total += signe * r.GetInt32(0);
        }
        return (Math.Max(0, total), null);
    }

    /// <summary>
    /// Client.CreateClientInstance (RigMetier Facture\Client.cs:806-900) : les parties DEMANDERESSES, puis DEFENDERESSES, puis INTERVENANTES,
    /// par numero d'ordre, qui ont un nom : leur avocat postulant puis plaidant s'il a une adresse (son client, sinon un client divers a son
    /// nom), sinon la partie si elle a une adresse -- son client (ses courriel, telephone, SIREN et naissance recopies, :856-863), sinon un
    /// client divers au nom de son dossier, de son non-inscrit ou de son entreprise (la designation sans civilite ; « la société » ote,
    /// :888-890), a son adresse. Rend le client et « cree » (clientCreated : un client divers a creer ou repris par Client.Sauve), null sans
    /// partie qui convienne.
    /// </summary>
    internal static async Task<(ClientChoisi? Client, bool Cree)> ClientInstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var parties = new List<(int Id, string Qualif, int? Postulant, int? Plaidant, int? Adresse, int? Client, int? Dossier, int? NonInscrit, int? Entreprise,
                                string Civilite, string Designation, string? Courriel, string? Telephone, string? Siren, DateTime? Naissance)>();
        await using (var r = await geste.LireAsync("""
            SELECT PRT_ID_PRT, ISNULL(PRT_QUALIF_PARTIE, '') AS Q, PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI, PRT_ID_ADRBS, PRT_ID_CLIEN, PRT_ID_DSRCS,
                   PRT_ID_NINSC, PRT_ID_RPRTR, ISNULL(PRT_CIVILITE, '') AS Civ, ISNULL(PRT_DESIGNATION, '') AS Designation, PRT_ADRESSE_MAIL,
                   PRT_TELEPHONE, PRT_SIREN, PRT_DATE_NAISSANCE
            FROM v2.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct))
            {
                int? Id(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
                parties.Add((r.GetInt32(0), FormeLigne.Texte(r, "Q"), Id("PRT_ID_MNDTR_POS"), Id("PRT_ID_MNDTR_PLAI"), Id("PRT_ID_ADRBS"), Id("PRT_ID_CLIEN"),
                             Id("PRT_ID_DSRCS"), Id("PRT_ID_NINSC"), Id("PRT_ID_RPRTR"), FormeLigne.Texte(r, "Civ"), FormeLigne.Texte(r, "Designation"),
                             Texte("PRT_ADRESSE_MAIL"), Texte("PRT_TELEPHONE"), Texte("PRT_SIREN"), FormeLigne.DateDe(r, "PRT_DATE_NAISSANCE")));
            }
        foreach (var qualite in new[] { "D", "F", "I" })
            foreach (var partie in parties.Where(x => x.Qualif.StartsWith(qualite, StringComparison.Ordinal) && x.Designation.Length > 0))
            {
                foreach (var mandataire in new[] { partie.Postulant, partie.Plaidant })
                    if (mandataire is { } m && await MandataireAsync(geste, m, ct) is { } avocat) return avocat;
                if (partie.Adresse is not { } adresse) continue;
                if (partie.Client is { } existant)
                {
                    await geste.EcrireAsync("""
                        UPDATE rec.Client SET Email = @mail, Telephone = @tel, Siren = @siren, DateNaissance = @naissance, DateDerniereModification = @m WHERE Id = @id
                        """, ct, new SqlParameter("@mail", (object?)partie.Courriel ?? DBNull.Value), new SqlParameter("@tel", (object?)partie.Telephone ?? DBNull.Value),
                        new SqlParameter("@siren", (object?)partie.Siren ?? DBNull.Value), new SqlParameter("@naissance", (object?)partie.Naissance ?? DBNull.Value),
                        new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", existant));
                    return (await ClientActifAsync(geste, existant, ct) ?? new ClientChoisi(existant, "", "", "", partie.Designation, null, null), false);
                }
                var (civilite, nom) = await NomEntrepriseAsync(geste, partie.Dossier, partie.NonInscrit, partie.Entreprise, ct) ?? (partie.Civilite, partie.Designation);
                if (nom.Length >= 11 && nom[..11].Equals("la société ", StringComparison.OrdinalIgnoreCase)) nom = nom[11..].Trim();
                return (await ClientDiversAsync(geste, civilite, nom, null, adresse, ct), true);
            }
        return (null, false);
    }

    /// <summary>Le mandataire <paramref name="id"/> s'il a une adresse : son client, sinon un client divers a ses civilite, nom et adresse
    /// (Client.cs:816-847) ; null sans adresse.</summary>
    private static async Task<(ClientChoisi Client, bool Cree)?> MandataireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        int? adresse, client;
        string civilite, nom;
        await using (var r = await geste.LireAsync("""
            SELECT MNDTR_ID_ADRBS, MNDTR_ID_CLIEN, ISNULL(MNDTR_CIVILITE, '') AS Civ, ISNULL(MNDTR_NOM, '') AS Nom FROM v2.MANDATAIRE WHERE MNDTR_ID_MNDTR = @id
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return null;
            adresse = r[0] is DBNull ? null : Convert.ToInt32(r[0], CultureInfo.InvariantCulture);
            client = r[1] is DBNull ? null : Convert.ToInt32(r[1], CultureInfo.InvariantCulture);
            civilite = FormeLigne.Texte(r, "Civ");
            nom = FormeLigne.Texte(r, "Nom");
        }
        if (adresse is not { } a) return null;
        if (client is { } c) return (await ClientActifAsync(geste, c, ct) ?? new ClientChoisi(c, "", "", civilite, nom, null, null), false);
        return (await ClientDiversAsync(geste, civilite, nom, null, a, ct), true);
    }

    /// <summary>La civilite et la designation sans civilite du dossier, du non-inscrit ou de l'entreprise d'une partie (DossierRCS.
    /// DesignationSansCivilite, NonInscrit, Entreprise.NomEntreprise) : la denomination d'une personne morale, le nom d'usage (sinon le
    /// patronyme) et le prenom d'une personne physique ; null sans aucun des trois.</summary>
    private static async Task<(string Civilite, string Nom)?> NomEntrepriseAsync(GesteEnCours geste, int? dossier, int? nonInscrit, int? entreprise,
        CancellationToken ct)
    {
        var condition = dossier is not null ? "e.Id = (SELECT d.IdEntreprise FROM rec.DossierRcs AS d WHERE d.Id = @x)"
            : nonInscrit is not null ? "e.Id = (SELECT n.NINSC_ID_RPRTR FROM v2.NON_INSCRIT AS n WHERE n.NINSC_ID_NINSC = @x)"
            : entreprise is not null ? "e.Id = @x" : null;
        if (condition is null) return null;
        await using var r = await geste.LireAsync($"""
            SELECT ISNULL(RTRIM(e.Civilite), '') AS Civ, RTRIM(e.Denomination) AS Denomination, RTRIM(e.Patronyme) AS Patronyme, RTRIM(e.NomUsage) AS NomUsage,
                   RTRIM(e.Prenom) AS Prenom
            FROM rec.Entreprise AS e WHERE {condition}
            """, ct, new SqlParameter("@x", dossier ?? nonInscrit ?? entreprise));
        if (!await r.ReadAsync(ct)) return null;
        string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        var nom = Texte("Patronyme") is null ? Texte("Denomination") ?? ""
            : string.Join(' ', new[] { Texte("NomUsage") ?? Texte("Patronyme"), Texte("Prenom") }.Where(x => x is not null));
        return (FormeLigne.Texte(r, "Civ"), nom);
    }

    /// <summary>
    /// Facture.CreateFactureSimpleFactureOuTarife (voir <see cref="FactureInstance"/>) : la demande <paramref name="d"/> passe dans l'affaire
    /// <paramref name="idAffaire"/> de l'instance, ses articles sont tarifes a <paramref name="dateReference"/> (Instance.DateReferenceFacturation :
    /// la saisine) pour le client, puis factures sauf si <paramref name="tarifer"/>. Rend ce qui est ecrit, ou le motif d'une facture que
    /// RIG v2 n'aurait pas pu creer (rien d'ecrit pour elle).
    /// </summary>
    internal static async Task<(FactureInstance? Facture, int? IdClientCree, string? Motif)> FacturerInstanceAsync(GesteEnCours geste, bool tarifer, int idAffaire,
        DemandeAFacturer d, IReadOnlyList<ArticleDemande> articles, ClientChoisi client, DateTime dateReference, string referencesClient, string commentaire,
        CancellationToken ct)
    {
        if (articles.Count == 0) return (null, null, null);
        var boiteAuGreffe = await BoiteAuGreffeAsync(geste, client.Id, client.IdAdresseSiege, ct);
        var (lignes, ignores, nonPrTi) = await TarifierLignesAsync(geste, articles, dateReference, boiteAuGreffe, ct);
        if (nonPrTi is not null) return (null, null, nonPrTi);
        if (lignes.Count == 0) return (null, null, $"aucun article à facturer, absents ou en sommeil dans les tarifs du greffe ({string.Join(", ", ignores)})");
        var (idClient, clientCree) = await ClientAsync(geste, client, ct);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_AFFRE = @a WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@a", idAffaire), new SqlParameter("@id", d.IdDemande));
        var ecrits = await EcrireLignesAsync(geste, lignes, idAffaire, d.Numero, idClient, ct);
        EcritureFactures.FactureEcrite? facture = null;
        if (!tarifer)
        {
            var (ecrite, refus) = await EcritureFactures.FacturerDemandeAsync(geste, d.Numero, ct);
            if (ecrite is null) return (null, null, refus);
            facture = ecrite;
            // FACTU_REFERENCES_CLIENT (100), FACTU_COMMENTAIRE (255), FACTU_ALATTENTION (100) de RIG_DEV ; une base de banc peut ne pas les porter.
            static string Couper(string s, int n) => s.Length <= n ? s : s[..n];
            foreach (var (colonne, valeur) in new[] { ("FACTU_REFERENCES_CLIENT", Couper(referencesClient, 100)), ("FACTU_COMMENTAIRE", Couper(commentaire, 255)),
                                                      ("FACTU_ALATTENTION", "") })
                if (await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", colonne, ct))
                    await geste.EcrireAsync($"UPDATE v2.FACTURE SET {colonne} = @v WHERE FACTU_NUMERO_FACTURE = @n", ct,
                        new SqlParameter("@v", valeur), new SqlParameter("@n", ecrite.Numero));
        }
        var nomClient = string.Join(" ", new[] { client.Civilite is "PM" or "" ? "" : client.Civilite, client.Nom, client.Prenom ?? "" }.Where(x => x.Length > 0));
        return (new FactureInstance(ecrits, facture, clientCree, clientCree is null && client.Abrege.Length > 0 ? $"le client {client.Abrege}" : nomClient, ignores),
                clientCree is null ? null : idClient, null);
    }
}
