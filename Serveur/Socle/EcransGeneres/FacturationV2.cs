using System.Globalization;
using System.Text.RegularExpressions;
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
///     n'est pas facturée ; un TITRE (TI) est suivi de sa composition (ArticleData.TraiterCodeTitre, vrai par défaut : ArticleData.cs:
///     36-47 ; Article.LitComposition, Article.cs:136-149) -- chaque article composant, à la version en vigueur, en quantité × celle du
///     titre, lié au titre ;
///   - LE TARIF (ArticleUtilise.CreateArticleUtilise, RigMetier\Facture\ArticleUtilise.cs:119-144) : la version en vigueur de l'article
///     (Article.GetArticle), son libellé, son prix HT, son taux de TVA (Article.BaseRetournerTauxTVA), ses charges BODACC, INPI et
///     autres débours (Article.ConstruitRequete) multipliées par la quantité, le TTC arrondi au centime (au pair, Math.Round) plus les
///     charges ; ces calculs sont lus par ArticlesTarifaires.cs (ArticleAsync, ChargeAsync, TauxTvaAsync),
///     réutilisés ; puis Facture.SaveArticleUtilise (:858-900) : chaque article qui suit un titre (TI) lui est lié (ARTUT_ID_TITRE_LIE) ;
///   - LE CLIENT (OPE_FACTU_RCS.cs:73-155, 179-233, 262-330) : celui que l'agent choisit (son abrégé) ; sinon le premier de la liste de
///     RIG v2 -- le client de la facture du dernier dépôt validé du même processus pour ce dossier, s'il est actif et n'est pas
///     l'entreprise elle-même (FDDA 14250), avec son client d'expédition ; sinon le SIÈGE, client divers créé avec l'adresse de
///     l'entreprise (type D, abrégé TEMPO puis « DI » + identifiant sur 8 chiffres, compte 41100100, chèque, assujetti à la TVA :
///     Client.Sauve, Client.cs:480-560 -- un client divers de mêmes civilité, nom, prénom et adresse est repris au lieu d'être recréé,
///     GetClientTypeClientAutreQueC, Client.cs:228-249, hors clients en compte et hors compte d'attente 99999999 ; à défaut, le repli
///     de RIG v2 sur le nom et l'adresse comparés sans casse, accents, espaces, tirets, points ni virgules, GetClientDiversNormalise,
///     Client.cs:252-298, quand le nom et l'adresse ne sont pas vides ; le client repris en sommeil est remis en activité, Client.cs:
///     505-506) ; le client d'expédition différent du client est noté sur la demande (DMND_ID_CLIENT_EXPEDITION, OPE_FACTU_RCS.cs:113-119) ;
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
///   - LES FRAIS DE RÉCLAMATION ET DE REFUS (FacturationDca.GetArticlesReclamEtRefusNonFactures, RigMetier\DCA\FacturationDca.cs:444-477) :
///     « Ajout frais refus » coché, les REFUS NON FACTURÉS du dossier et les réclamations faites sur eux (RECLAMATION_REFUS_A_FACTURER :
///     DossierRCS.RefusNonFactures, RigMetier\_Dossier\DossierRCS.cs:1760-1763 ; leurs articles, ReclamationRefusAFacturer.cs:152-207), sinon
///     les frais d'UN refus que calcule le processus (le DCA : GetArticlesRefus, FacturationDca.cs:367-382) ; « Ajout frais réclamation »
///     coché, les RÉCLAMATIONS NON FACTURÉES DE LA DEMANDE (ReclamationsNonFacturees, DossierRCS.cs:1754-1756), sinon -- hors INPI -- les
///     frais d'UNE réclamation (GetArticlesReclamation, :403-415). RIG v2 coche ces cases d'office quand il a des frais à reprendre
///     (OPE_ACTES.cs:184-201) : « Vérifier » les propose cochées. DÈS QUE LA FACTURE EXISTE, ces refus et réclamations portent son numéro,
///     case cochée OU NON (ETP_EXERCICES.cs:684-699 : « l'utilisateur a voulu ignorer les précédents frais [...] il ne faut plus les
///     reproposer »).
/// LES ARTICLES SONT MONTRÉS ET MODIFIABLES COMME DANS LE TABLEAU DE FACTURATION DE RIG v2 : « Vérifier » (contrôles passés) les pose dans
/// « Facturation › Articles », un par ligne -- « code [x quantité] · libellé · prix HT · TVA · TTC [· commentaire : texte] », la
/// composition d'un titre en lignes « ↳ » -- avec le client proposé et le total (GesteEnCours.Proposer et Calculer, ResultatGeste.
/// Propositions) ; l'agent les change (quantité, commentaire, ligne retirée ou ajoutée : « code » ou « code x quantité ») et « Créer »
/// facture CE champ, qui remplace alors tous les articles calculés, frais des refus compris : de chaque ligne sont lus le code et la
/// quantité (avant le premier « · » ; le « x » de la quantité est entouré de blancs, un X du code n'en est pas un) et le commentaire
/// (après « · commentaire : ») ; seules les fins de ligne séparent les articles ; les lignes « ↳ » sont refaites d'après leur titre.
/// Une ligne « = code x quantité » sous un titre corrige sa composition (lot 38 du plan-9ec7f16d : ArticleDemande.Composition).
/// Vide, ce sont les articles calculés. Le message du geste les nomme.
/// LE CLIENT PROPOSÉ est le premier de la liste de RIG v2 (RefreshListeClient, OPE_FACTU_RCS.cs:128-154) : le client du dernier dépôt
/// facturé (DernierClientAsync, avec son client d'expédition -- celui de la demande, sinon le destinataire de sa première édition,
/// :199-217), le siège (SiegeAsync), le premier dirigeant (PremierDirigeantAsync, :309-330).
/// LES RÉFÉRENCES CLIENT, « À L'ATTENTION DE » ET LE COURRIEL (Interlocuteur, InterlocuteurAsync) : sur la facture, le client et la lettre
/// d'envoi ; LE MODE « TARIFER » (TarifierAsync : une tarification sans facture), offert par la mesure provisoire (lot 16) et le DCA (lot 47).
/// L'ENCAISSEMENT porte l'arrivée de la demande (ENCMT_ID_ARRV : OPE_FACTU_ENCAISS.cs:470, OPE_FACTU_RCS.cs:500).
/// LES FRAIS D'UN REFUS ET D'UNE RÉCLAMATION sans refus ni réclamation non facturés sont calculés par le processus (fraisUnRefus,
/// fraisUneReclamation : le DCA) ou ici (le dépôt d'actes, les bénéficiaires effectifs) ; RIG v2 ne les facture que pour le DCA, le dépôt
/// d'actes et les bénéficiaires effectifs (seuls PROC_DCA, PROC_DAS et PROC_DASBEN lisent FacturerRefus et FacturerReclamation, et seuls eux
/// écrivent RECLAMATION_REFUS_A_FACTURER : ETP_EXERCICES.cs:437,473 ; PROC_DAS\ETP_DEPOT.cs:380-398 ; PROC_DASBEN\ETP_DEPOT.cs:60-70). Les
/// bénéficiaires effectifs (lot 47, 11/12/2026) : les codes des réglages DASBEN_TARIFS_REFUS et DASBEN_TARIFS_RECLAM (ArticlesDasbenAsync,
/// PROC_DASBEN.cs:856-915), et pour leurs refus et réclamations non facturés ces mêmes codes, en lettre simple ou en recommandé, un article
/// par mode d'envoi au nombre de lignes (ArticlesDASBEN, ReclamationRefusAFacturer.cs:209-237) ; un DBE DÉMATÉRIALISÉ ajoute à ses refus
/// non facturés, même sans refus, le 902 (PROC_DASBEN.cs:292) : « Ajout frais refus » se coche d'office et facture ce second 902 (lot 47,
/// 11/12/2026 : écrit d'après le code de RIG v2 ; aucune demande DASBEN dans les copies locales de RIG_DEV, confirmation demandée au chef).
/// NON REPRIS : le flux XML de la facture et sa signature NF525 (EcritureFactures.cs, lot 23 du
/// plan-0b5d53ce : la chaîne FAC signée de la V3 ne s'ouvre qu'au passage du greffe, docs/reconstruction/socle-chaines.md:147) ; la table
/// EXPRIMER (Exprimer.CreateExprimer, OPE_FACTU_RCS.cs:234-260) : 31 DCA de la copie de RIG_DEV du 04/12 la portent, le dernier du 22/10/2001.
/// L'ÉDITION DE LA FACTURE est celle que l'écrivain du dépôt pose dans la file (le DCA : DCA_FACTURE_DCA, EcrivainComptesAnnuels.Editions),
/// produite en PDF par le service d'édition de RIG v2 et ouverte dans l'appli (route DocumentEdition, lot 5) ; RIG v2 refait le flux XML
/// qui la nourrit quand il manque (FluxFacture.GenererFlux, RigMoteurCPP\ProcessusEdition\FluxFacture.cs:100-126).
/// LE REÇU DE L'ENCAISSEMENT (lot 19 du plan-0b5d53ce, 04/12/2026) : « Éditer un reçu » (OPE_FACTU_ENCAISS, chkRecu « Editer un reçu »,
/// OPE_FACTU_ENCAISS.Designer.cs:129) -- contrôlé avant toute écriture : un encaissement saisi, une adresse (« Adresse du reçu vide »,
/// DoVerifier :311-314), le paramètre recu_prov du greffe -- écrit l'adresse du reçu sur l'encaissement et sa demande d'édition
/// « Reçu de provision » (PROC_FACTURE.cs:534-545 : EcrireRecuAsync).
/// UN DÉPÔT SUR UNE PROCÉDURE COLLECTIVE (DEPPC, DEPPCM : lot 8) n'a pas d'entité RCS : le client proposé est le compte PC de la procédure
/// (clientParDefaut), sans réclamation ni refus ; sa facture reçoit son tiers payeur (EcritureFactures.TiersPayeurPcAsync).
/// </summary>
// fix-ok: ajout du lot 19 (plan-0b5d53ce), pas un correctif a l'aveugle -- cause lue le 04/12/2026 : l'en-tete nommait NON REPRIS « le recu de
// l'encaissement » (PROC_FACTURE.cs:534-545 l'ecrit en recu_prov) ; constantes, preparation, ecriture et message ajoutes en quatre passes.
internal static class FacturationV2
{
    /// <summary>L'étape et ses champs, au mot près du descripteur (FonctionsRetrouvees.cs, PROC_DCA).</summary>
    internal const string Etape = "Facturation";

    internal const string ChampClient = "Client à facturer", ChampExpedition = "Client d'expédition", ChampArticles = "Articles",
                          ChampMode = "Mode de paiement", ChampMontant = "Montant encaissé", ChampTitre = "N° de titre", ChampBanque = "Banque",
                          ChampPayeur = "Payeur", ChampFraisReclamation = "Ajout frais réclamation", ChampFraisRefus = "Ajout frais refus",
                          ChampRecu = "Éditer un reçu", ChampReferences = "Références client", ChampAttention = "À l'attention de",
                          ChampCourriel = "Courriel du client";

    /// <summary>Le mode du tableau de facturation (ULTGroupRadioModeFactu, OPE_FACTU_GESTCOM.Designer.cs:157 : « Facturer », « Tarifer » ;
    /// titre de son erreur « Mode de Facturation », OPE_FACTU_GESTCOM.cs:950), pour un écran qui l'offre (PROC_MESIN, lot 16).</summary>
    internal const string ChampModeFacturation = "Mode de facturation", ModeFacturer = "Facturer", ModeTarifer = "Tarifer", ModeRien = "Rien à facturer";

    /// <summary>L'impression de la facture, que l'agent coche ou decoche au tableau des editions de RIG v2 (RIG_DEV, factures MJUD des ordonnances depuis 2025 : 896 non imprimees, 762 imprimees).
    /// Vide : la regle de RIG v2 (OPE_FACTU_JUD.cs:478-499).</summary>
    internal const string ChampImpressionFacture = "Impression de la facture", ImprimerFacture = "Imprimer", NePasImprimerFacture = "Ne pas imprimer";

    /// <summary>« Rien à facturer » : la modification d'une procedure hors forfait sans aucun article (1 675 des 2 481 demandes MPC de RIG_DEV depuis 2025).</summary>
    internal const string ChampRienAFacturer = "Rien à facturer";

    /// <summary>Le paramètre d'édition du reçu de l'encaissement et son libellé (PROC_FACTURE.cs:313, CreateDemandeEditionByParametreGeneration
    /// (…, "recu_prov", "Reçu de provision", "ENCAISSEMENT", ENCMT_GUID)).</summary>
    internal const string ParametreRecu = "recu_prov", LibelleRecu = "Reçu de provision";

    /// <summary>Les saisies de l'étape, que l'écrivain du dépôt lit en plus des siennes.</summary>
    internal static readonly string[] Saisies =
        [.. new[] { ChampClient, ChampExpedition, ChampArticles, ChampMode, ChampMontant, ChampTitre, ChampBanque, ChampPayeur,
                    ChampFraisReclamation, ChampFraisRefus, ChampRecu, ChampReferences, ChampAttention, ChampCourriel }.Select(c => GesteEcran.Cle(Etape, c))];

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
        /// Les articles saisis le gardent vrai : leurs lignes « ↳ » ne sont pas relues, la composition est refaite d'apres le titre (en-tete).</summary>
        public bool TraiterCodeTitre { get; init; } = true;

        /// <summary>La composition du titre corrigee par l'agent (« = code x quantité » sous le titre) : la quantite de chaque article compose, 0 pour le retirer, un code de plus pour l'ajouter.
        /// RIG v2 laisse modifier ces lignes au tableau de facturation : le nombre de notifications d'une ordonnance (902) y est mis a la main. Lot 38 du plan-9ec7f16d.</summary>
        public IReadOnlyList<(string Code, int Quantite)> Composition { get; init; } = [];

        /// <summary>Le montant libre d'un debours, que l'agent tape au tableau (colonne « Autre », OPE_FACTURE_ARTICLES.cs:204-206) : l'huissier (HUISCIT), l'annonce au journal (PCJAL), dont l'article
        /// vaut 0. Pour toute la ligne, quantite comprise. Null : la charge de l'article. Lot 38 du plan-9ec7f16d.</summary>
        public decimal? Debours { get; init; }

        /// <summary>Vrai : une TAXE que le moteur VB6 de RIG v2 facture sans prix HT, ses seules charges au TTC -- la taxe BODACC 833 d'une
        /// modification RCS (lot 32 du plan-0b5d53ce) : 33 948 lignes 833 sur 33 948 de RIG_DEV depuis 2020 à 0 HT (116 TTC, sa charge B630),
        /// alors que l'article porte 25,62 HT dans ARTICLE ; la règle VB6 n'est pas localisée dans D:\RigApplication\Source, elle est mesurée.
        /// Faux par défaut : le prix de l'article (ArticleUtilise.CreateArticleUtilise, ArticleUtilise.cs:220).</summary>
        public bool SansPrix { get; init; }

        /// <summary>Vrai : l'article sans prix garde le taux de TVA de son article -- la facturation d'une modification RCS (RCSMOPMP22), hors du tableau
        /// .NET qui l'enregistre à 0 : 833 à 20 % (23 sur 23) et 822 (5 sur 5) des MB1 et MD1 de la copie de RIG_DEV (23/12/2026) ; de même
        /// une immatriculation (832, 833 et 834 des A1_T, B2, B1_T et D1_T de 2025-2026 : 15 sur 15).</summary>
        public bool TauxGarde { get; init; }

        /// <summary>Vrai : l'article vient du tableau de PROC_FACTURE. Sans prix, il y garde le taux de son article (ArticlesDataGridView.cs:603), sauf un titre (:601) et une taxe BODACC ou INPI,
        /// à 0 -- RIG_DEV, demandes FACT depuis le 01/06/2025 : ER00001 17 sur 17 à 20 %, HUISCIT 589 sur 599, PCJAL 993 sur 1 300 ; 830, 821, 835 et 833 à 0 401 fois sur 411.</summary>
        public bool TableauFacture { get; init; }
    }

    /// <summary>Le client retenu : existant (Id), ou le siège à créer en client divers (IdAdresse du siège). <paramref name="Reactiver"/> :
    /// le client divers du siège repris est en sommeil, RIG v2 le remet en activité (Client.cs:505-506).</summary>
    internal sealed record ClientChoisi(int? Id, string Abrege, string Type, string Civilite, string Nom, string? Prenom, int? IdAdresseSiege,
                                        bool ComptePc = false, bool Reactiver = false)
    {
        /// <summary>Le client divers à créer dont l'adresse est SAISIE dans ce geste, pas encore en base (le créancier d'une inscription, ETP_FACTU_INS.
        /// _SetClientCreancier, ETP_FACTU_INS.cs:105-120) : écrite avec le client (<see cref="ClientAsync"/>), sauf si l'écrivain a déjà écrit la sienne et
        /// la passe dans IdAdresseSiege (une seule ADRESSE_BASE, comme RIG v2). Null : l'adresse est IdAdresseSiege.</summary>
        // fix-ok: extension du socle (lot 38 du plan-0b5d53ce, 09/12/2026) -- cause mesurée : EcrivainInscriptionsEndettement écrivait l'adresse du créancier
        // AVANT PreparerAsync (ClientDiversAsync n'acceptait qu'une adresse en base) ; « Vérifier » s'arrêtant à la 1re écriture, les articles n'étaient jamais proposés.
        public AdresseSaisie? Adresse { get; init; }

        /// <summary>D'où vient l'adresse d'un client divers à créer, pour le message de « Vérifier » : null, le siège ; « premier dirigeant »
        /// (PremierDirigeantAsync).</summary>
        public string? Origine { get; init; }

        /// <summary>Le client tel que l'agent le nomme : « SOGELEASE FRANCE », « MME DURAND Anne » ; son abrégé seulement s'il n'a pas de nom.</summary>
        public string EnClair => NomEnClair($"{Civilite} {Nom} {Prenom}") is { Length: > 0 } nom ? nom : Abrege;
    }

    /// <summary>« Civilité Nom Prénom » sans le « PM » d'une personne morale, qui n'est qu'un code.</summary>
    private static string NomEnClair(string designation)
    {
        var nom = designation.Trim();
        return nom == "PM" ? "" : nom.StartsWith("PM ", StringComparison.Ordinal) ? nom[3..].Trim() : nom;
    }

    /// <summary>Le client <paramref name="id"/> en clair, pour un message.</summary>
    internal static async Task<string> NomClientAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT CONCAT(RTRIM(Civilite), ' ', RTRIM(Nom), ' ', RTRIM(Prenom)), ISNULL(RTRIM(Abrege), '') FROM fac.ClientNomme WHERE Id = @id", ct,
            new SqlParameter("@id", id));
        return !await r.ReadAsync(ct) ? $"n° {id}" : NomEnClair(r.GetString(0)) is { Length: > 0 } nom ? nom : r.GetString(1);
    }

    /// <summary>Une adresse saisie, pas encore en base (rcs.Adresse : sa voie, son code postal, sa localité en majuscules, son pays).</summary>
    internal sealed record AdresseSaisie(string NomVoie, string CodePostal, string Localite, string Pays = "FRA", string? Suite = null)
    {
        /// <summary>Le numéro, son complément et le type de la voie quand la source les sépare (le payeur d'un dépôt dématérialisé : FluxDepotDcaV2) ; null sinon.</summary>
        public string? NumeroVoie { get; init; }
        public string? ComplementNumero { get; init; }
        public string? TypeVoie { get; init; }
    }

    /// <summary>L'encaissement saisi (OPE_FACTU_ENCAISS) ; montant null : le TTC de la facture.</summary>
    internal sealed record EncaissementSaisi(string Mode, decimal? Montant, string? Titre, string? Banque, string? Payeur);

    /// <summary>Un article tarifé (ArticleUtilise.CreateArticleUtilise), prêt à écrire : son code après correspondance, son type (PR, TI),
    /// son libellé, son prix HT, son taux de TVA, ses charges BODACC, INPI et autres (multipliées par la quantité), son TTC.</summary>
    internal sealed record LigneTarifee(string Code, int Quantite, string? Commentaire, string? NumDemande, string Type, string Libelle,
                                        decimal PrixUht, double Taux, decimal Bodacc, decimal Inpi, decimal Autre, decimal Ttc)
    {
        /// <summary>Un article de la composition du titre qui le précède (ArticleData.TraiterCodeTitre).</summary>
        public bool Composant { get; init; }

        /// <summary>Le debours a ete tape par l'agent (<see cref="ArticleDemande.Debours"/>) : la ligne proposee le rend.</summary>
        public bool DeboursLibre { get; init; }
    }

    /// <summary>Ce que les contrôles ont retenu, AVANT toute écriture : le client, le client d'expédition, les articles tarifés (et ceux
    /// que les tarifs du greffe n'ont pas), les réclamations et refus non facturés du dossier -- qui recevront le numéro de la facture, que
    /// leurs frais soient facturés ou non (ETP_EXERCICES.cs:684-697) --, l'encaissement et le TTC de la facture.</summary>
    internal sealed record Preparation(ClientChoisi Client, ClientChoisi? Expedition, IReadOnlyList<LigneTarifee> Lignes, IReadOnlyList<string> Ignores,
                                       IReadOnlyList<int> FraisFactures, EncaissementSaisi? Encaissement, decimal Ttc)
    {
        /// <summary>Le reçu de l'encaissement que l'agent fait éditer (« Éditer un reçu ») : son adresse et le paramètre recu_prov lu avant
        /// toute écriture ; null : aucun reçu.</summary>
        public RecuPrevu? Recu { get; init; }

        /// <summary>Les références du client, « à l'attention de » et le courriel saisis (OPE_FACTU_GESTCOM.cs:1234-1236) ; null : rien.</summary>
        public Interlocuteur? Interlocuteur { get; init; }
    }

    /// <summary>
    /// Les zones « Références client », « À l'attention de » et « Courriel » du tableau de facturation (ultReferencesClient, ultAttentionDe,
    /// ultEmailClient, OPE_FACTU_GESTCOM.cs:406-443 ; DoPreparationObjetsAfterOperation, OPE_FACTU_RCS.cs:89-96) : la facture les porte
    /// (FACTU_REFERENCES_CLIENT, FACTU_ALATTENTION : le moteur de facturation, RigMoteurCPP\Facturation\Facturation.cs:316 et
    /// FonctionsMoteur.cs:531), le courriel devient celui du client (CLIEN_EMAIL), et la lettre d'envoi porte les références
    /// (AjouterAdresse(cnx, clientexpe, refCli), PROC_DCA.cs:1044-1050 : INFDS_REFERENCES_CLIENT).
    /// </summary>
    internal sealed record Interlocuteur(string? References, string? Attention, string? Courriel);

    /// <summary>Le reçu d'un encaissement, contrôlé avant toute écriture : l'adresse de base du siège pour un client divers que la facture va
    /// créer (null : un client existant, dont l'adresse se relit à l'écriture) et le paramètre d'édition recu_prov (EditionsRcsV2.ParametresAsync).</summary>
    internal sealed record RecuPrevu(int? IdAdresseSiege, IReadOnlyDictionary<string, EditionsRcsV2.ParametreLu> Parametres);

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
            if (Recu) texte += ", son reçu dans la file des éditions";
            if (Ignores.Count > 0) texte += $" ; non facturés (absents ou en sommeil dans les tarifs du greffe) : {string.Join(", ", Ignores)}";
            return texte;
        }

        /// <summary>Le même compte rendu, pour l'agent devant l'écran : le client par son nom, sans abrégé ni codes d'articles
        /// (ils se lisent sur la facture). Partie endettement (31/12/2026, conv-3353).</summary>
        public string Clair()
        {
            var nom = NomEnClair(ClientNom);
            var texte = $"facture n° {Facture.Numero} de {CriteresConsultation.Euros(Facture.Ttc)} TTC (dont TVA {CriteresConsultation.Euros(Facture.Tva)})" +
                        (nom.Length == 0 ? "" : ClientCree is null ? $" pour {nom}" : $" pour le nouveau client divers {nom}");
            if (Encaissement is not null) texte += $", encaissement de {CriteresConsultation.Euros(MontantEncaisse ?? 0)} ({Mode})";
            if (Recu) texte += ", son reçu dans la file des éditions";
            if (Ignores.Count > 0) texte += $" ; non facturés (absents ou en sommeil dans les tarifs du greffe) : {string.Join(", ", Ignores)}";
            return texte;
        }

        /// <summary>Le client divers repris en sommeil et remis en activité (Client.cs:505-506) ; null sinon.</summary>
        public (int Id, string Abrege)? Reactive { get; init; }
        /// <summary>Vrai : le reçu de l'encaissement est mis dans la file des éditions (« Éditer un reçu », EcrireRecuAsync).</summary>
        public bool Recu { get; init; }

        /// <summary>Les lignes du journal des gestes : la facture, le client créé ou remis en activité, l'encaissement.</summary>
        public IEnumerable<TraceGeste> Traces(int? idClientCree)
        {
            yield return EcritureFactures.Trace(Facture);
            if (Reactive is { } r)
                yield return new TraceGeste("client", $"le client {r.Abrege}", r.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Statut = "S" }, new { Statut = "A", Demande = Facture.Demande });
            if (ClientCree is not null && idClientCree is { } id)
                yield return new TraceGeste("client", $"le client {ClientCree}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Abrege = ClientCree, Type = "D", Demande = Facture.Demande });
            if (Encaissement is { } e)
                yield return new TraceGeste("encaissement", $"l'encaissement n°{e}", e.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Montant = MontantEncaisse, Mode, Facture = Facture.Numero, Client = Facture.Abrege });
        }
    }

    /// <summary>Ce que la tarification a écrit (<see cref="TarifierAsync"/>) : les articles de la demande sans facture, leur TTC, le client,
    /// l'encaissement.</summary>
    internal sealed record Tarification(string Demande, IReadOnlyList<ArticleEcrit> Articles, decimal Ttc, int? Encaissement, decimal? MontantEncaisse,
                                        string? Mode, string? ClientCree, string ClientAbrege, string ClientNom, IReadOnlyList<string> Ignores)
    {
        /// <summary>Le compte rendu du message du geste : les frais tarifés, leurs articles, l'encaissement.</summary>
        public string Message()
        {
            var texte = $"frais tarifés de {CriteresConsultation.Euros(Ttc)} TTC, facturés plus tard, " +
                        (ClientCree is null ? $"pour le client {ClientAbrege}" : $"pour le nouveau client divers {ClientNom}") + ", articles " +
                        string.Join(", ", Articles.Select(a => a.Quantite == 1 ? a.Code : $"{a.Code} x {a.Quantite}"));
            if (Encaissement is not null) texte += $", encaissement de {CriteresConsultation.Euros(MontantEncaisse ?? 0)} ({Mode})";
            if (Recu) texte += ", son reçu dans la file des éditions";
            if (Ignores.Count > 0) texte += $" ; non tarifés (absents ou en sommeil dans les tarifs du greffe) : {string.Join(", ", Ignores)}";
            return texte;
        }

        /// <summary>Le même compte rendu, pour l'agent devant l'écran, comme <see cref="Facturation.Clair"/>. Un lot n'a pas d'encaissement.</summary>
        public string Clair()
            => $"{CriteresConsultation.Euros(Ttc)} TTC, facturés plus tard à {(NomEnClair(ClientNom) is { Length: > 0 } nom ? nom : ClientAbrege)}" +
               (Ignores.Count > 0 ? $" ; non tarifés (absents ou en sommeil dans les tarifs du greffe) : {string.Join(", ", Ignores)}" : "");

        /// <summary>Le client divers repris en sommeil et remis en activité (Client.cs:505-506) ; null sinon.</summary>
        public (int Id, string Abrege)? Reactive { get; init; }
        /// <summary>Vrai : le reçu de l'encaissement est mis dans la file des éditions.</summary>
        public bool Recu { get; init; }

        /// <summary>Les lignes du journal des gestes : les frais tarifés, le client créé ou remis en activité, l'encaissement.</summary>
        public IEnumerable<TraceGeste> Traces(int? idClientCree)
        {
            yield return new TraceGeste("facture", $"les frais tarifés de la demande {Demande}", Demande, "a cree", null,
                new { Demande, Articles = string.Join(", ", Articles.Select(a => $"{a.Code} x {a.Quantite}")), Ttc, Client = ClientCree ?? ClientAbrege });
            if (Reactive is { } r)
                yield return new TraceGeste("client", $"le client {r.Abrege}", r.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Statut = "S" }, new { Statut = "A", Demande });
            if (ClientCree is not null && idClientCree is { } id)
                yield return new TraceGeste("client", $"le client {ClientCree}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Abrege = ClientCree, Type = "D", Demande });
            if (Encaissement is { } e)
                yield return new TraceGeste("encaissement", $"l'encaissement n°{e}", e.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Montant = MontantEncaisse, Mode, Demande, Client = ClientCree ?? ClientAbrege });
        }
    }

    private static bool Coche(string? valeur) => valeur is "true" or "1" or "oui" or "Oui";

    private static string Saisi(GesteEnCours geste, string champ) => (geste.Valeur(Etape, champ) ?? "").Trim();

    // ------------------------------------------------------------ 1. LES CONTRÔLES (avant toute écriture)

    /// <summary>Les frais de reclamation envoyes a l'INPI pour la demande (PROC_DAS._MontantTotalReclamationsNonFacturees, PROC_DAS.cs:827-841) : la somme des details.</summary>
    private static async Task<decimal> FraisEnvoyesAsync(GesteEnCours geste, int? idDemande, CancellationToken ct)
    {
        if (idDemande is not { } id) return 0;
        await using var r = await geste.LireAsync("SELECT SUM(d.FraisReclamation) FROM rcs.ReclamationSuite AS d JOIN rcs.Reclamation AS e ON e.Id = d.IdReclamation WHERE e.IdDemande = @d AND e.TypeReclamation <> 'RETOURNER'", ct, new SqlParameter("@d", id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetDecimal(0) : 0;
    }

    /// <summary>
    /// Les contrôles de l'étape « Facturation » (DoVerifier de RIG v2) et la TARIFICATION, AVANT toute écriture (« Vérifier » s'arrête à la
    /// première écriture, décision du lot 1 du plan-0b5d53ce) : les articles saisis, le client et le client d'expédition, les articles
    /// tarifés à la date de référence (<paramref name="calcules"/> : ceux du processus ; les saisis les remplacent), l'encaissement.
    /// Rend ce qui est retenu, ou l'erreur du champ (rien n'est écrit). <paramref name="inpi"/> : la demande vient de l'INPI.
    /// <paramref name="fraisUnRefus"/> et <paramref name="fraisUneReclamation"/> : les frais d'UN refus et d'UNE réclamation que le processus
    /// calcule (le DCA : FacturationDca.GetArticlesRefus et GetArticlesReclamation), facturés case cochée quand le dossier n'a pas de refus non
    /// facturé ou la demande <paramref name="idDemandeEnCours"/> pas de réclamation non facturée ; null : la case est refusée dans ce cas.
    /// <paramref name="casesInpi"/> : une demande de l'INPI dont RIG v2 masque les deux cases (PROC_DCA.cs:428-434).
    /// <paramref name="demat"/> : la demande est dématérialisée (Demande.IsDemat) -- le client d'expédition du dernier dépôt n'est pas repris
    /// (FT 15336, OPE_FACTU_RCS.cs:216-219) ; une demande de l'INPI (<paramref name="inpi"/>) l'est toujours.
    /// </summary>
    // fix-ok: ajout, pas un correctif (lot 9, plan-0b5d53ce, 03/12/2026) -- la requête et le suivi d'une IP passent par l'étape Facturation
    // (articles visibles et modifiables, comme un dépôt) : une IP n'a pas d'entité RCS (entite null) ; son client proposé est celui du
    // processus (clientPropose : PositionnerCombo « DOIP » de RIG v2), lu par ClientsAsync. La facture d'une instance sans étape (ISURV) reste
    // FacturerInstanceAsync (section 4, lot 5).
    // fix-ok: ajout, pas un correctif (lot 8, plan-0b5d53ce, 03/12/2026) -- la facture d'un dépôt sur une procédure collective : sans entité
    // RCS, le client proposé est le compte PC de la procédure (clientParDefaut), et son tiers payeur est posé par EcritureFactures.
    // fix-ok: reprise Opus du lot 3 (lot 47 du plan-0b5d53ce, 11/12/2026) -- cause lue dans RIG v2 : FacturationDca.GetArticlesReclamEtRefusNonFactures
    // (RigMetier\DCA\FacturationDca.cs:444-477) facture, case cochee SANS refus non facture, les frais d'UN refus (GetArticlesRefus, :367-382) et,
    // sans reclamation non facturee de la demande, ceux d'UNE reclamation (GetArticlesReclamation, :403-415) ; la V3 refusait ces deux cas, et
    // ajoutait a tort un article de depot (26-50) APRES les refus non factures (avecFraisRefus), que RIG v2 ne met que dans les frais d'UN refus.
    internal static async Task<(Preparation? Preparation, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs? entite,
        string codeProcessus, IReadOnlyList<ArticleDemande> calcules, DateTime dateReference, bool inpi, CancellationToken ct,
        IReadOnlyList<ArticleDemande>? fraisUnRefus = null, ClientChoisi? clientPropose = null, int? clientParDefaut = null,
        IReadOnlyList<ArticleDemande>? fraisUneReclamation = null, int? idDemandeEnCours = null, bool casesInpi = false,
        IReadOnlyList<ArticleDemande>? apresFrais = null, bool demat = false, bool demandeReclamee = false, ClientChoisi? clientDeLAffaire = null, bool edi = false,
        Func<IReadOnlyList<ArticleDemande>, int?, Task<List<ArticleDemande>>>? tarifDeLAnnee = null)
    {
        // Les articles du tableau de facturation, tels que l'agent les voit (proposés par « Vérifier », modifiés ou tapés) : une ligne par
        // article, seules les fins de ligne séparent (un libellé de RIG_DEV contient « ; » : 26-REF4 « Prov; sur ordonnance... »).
        List<ArticleDemande>? saisis = null;
        if (Saisi(geste, ChampArticles) is { Length: > 0 } texte)
        {
            (saisis, var illisible) = ArticlesSaisis(texte);
            if (saisis is null) return (null, Erreur(ChampArticles, illisible!));
        }

        // Le client et le client d'expédition.
        var (client, expedition, refusClient) = await ClientsAsync(geste, entite, codeProcessus, ct, clientPropose, clientParDefaut, demat || inpi, clientDeLAffaire);
        if (client is null) return (null, refusClient);
        // OPE_FACTU_GESTCOM.cs:333-338 : une demande venue de l'INPI ne se facture pas à un client en compte. Un compte PC reçoit son tiers
        // payeur à l'écriture de la facture (EcritureFactures.TiersPayeurPcAsync, Facture.Sauve).
        if (inpi && client.Type == "C")
            return (null, Erreur(ChampClient, "Cette demande vient de l'INPI : vous ne pouvez pas facturer un client en compte. Vous devez sélectionner un client divers."));
        // L'editeur de facture (MillesimeArticles, lot 24 du plan-30d57fd7) : les codes tapes prennent le tarif de l'annee une fois le client connu, puis ne
        // passent plus par la correspondance du jour.
        if (tarifDeLAnnee is not null && saisis is not null) saisis = await tarifDeLAnnee(saisis, client.Id);
        var (interlocuteur, refusInterlocuteur) = await InterlocuteurAsync(geste, client, ct);
        if (refusInterlocuteur is not null) return (null, refusInterlocuteur);

        // Les articles : ceux du tableau, sinon les calculés plus les refus non facturés cochés, TARIFÉS (Facture.ConvertArticleDataToArticleUtilise).
        var fraisReclamation = Coche(geste.Valeur(Etape, ChampFraisReclamation));
        var fraisRefus = Coche(geste.Valeur(Etape, ChampFraisRefus));
        // Une demande de l'INPI (PROC_DCA.cs:428-434, <paramref name="casesInpi"/>) : RIG v2 MASQUE les deux cases, facture toujours les
        // réclamations de la demande et jamais les refus non facturés du dossier.
        if (casesInpi && fraisRefus)
            return (null, Erreur(ChampFraisRefus, "Cette demande vient de l'INPI : RIG v2 masque « Ajout frais refus » et n'y facture pas les refus non " +
                                                  "facturés du dossier ; décochez la case."));
        if (casesInpi) fraisReclamation = true;
        // Les refus non facturés du dossier, et les réclamations non facturées de la demande en cours (ReclamationsNonFacturees,
        // DossierRCS.cs:1754-1756), sont lus CASE COCHÉE OU NON : la facture leur donnera son numéro (ETP_EXERCICES.cs:684-699) ; leurs
        // frais ne sont facturés que case cochée.
        // Une entité judiciaire (entite null : une IP, une procédure collective) n'a ni refus ni réclamation RCS.
        // Les bénéficiaires effectifs prennent leurs frais à la correspondance de la DATE DE DÉPÔT (_dateDepot, PROC_DASBEN.cs:135-145 : le
        // jour quand elle manque), le commentaire « numéro désignation » (_commentaireArticle, :125-134).
        var dasben = codeProcessus == EcrivainDepotsBeneficiaires.CodeProcessus;
        var depotDasben = dasben
            ? CriteresConsultation.Date(geste.Valeur(EcrivainDepotsBeneficiaires.EtapeActes, EcrivainDepotsBeneficiaires.ChampDateDepot)) ?? geste.Maintenant.Date
            : dateReference;
        var (fraisDesRefus, fraisFactures) = entite is null ? ([], []) : await RefusNonFacturesAsync(geste, entite, codeProcessus, ct, depotDasben);
        var (fraisDesReclamations, reclamationsFacturees) = entite is null || idDemandeEnCours is not { } enCours
            ? ([], []) : await ReclamationsNonFactureesAsync(geste, entite, enCours, ct, depotDasben);
        fraisFactures = [.. reclamationsFacturees, .. fraisFactures];
        // PROC_DASBEN.ArticlesRefusNonFactures (:284-296) : un DBE DÉMATÉRIALISÉ (IsDASBENDEMAT, la demande d'un flux, :642-646 ; ici
        // « Pièces › Demande dématérialisée », que l'écrivain du DBE contrôle avant la facture) ajoute à ses refus non facturés, MÊME SANS
        // REFUS, le 902 à la correspondance de la date de dépôt (:292). Leur montant n'est donc jamais nul (902 tarifé) : « Ajout frais
        // refus » se coche d'office (OPE_ACTES.cs:96-101) et, cochée, facture ce 902 -- à la place des frais d'UN refus (:1321) -- en plus
        // de celui du dépôt dématérialisé (:1330, EcrivainDepotsBeneficiaires.ArticlesAsync). Aucune ligne de RECLAMATION_REFUS_A_FACTURER
        // ne lui répond : les lignes qui recevront le numéro de la facture (fraisFactures) ne changent pas.
        // fix-ok: extension, pas un correctif (lot 47 du plan-0b5d53ce, 11/12/2026) -- cause lue dans RIG v2 : PROC_DASBEN.cs:292 ajoute ce 902
        // aux refus non factures d'un DBE dematerialise ; la V3 le nommait NON REPRIS (objection du controle final du lot 47).
        if (dasben && entite is not null
            && !string.IsNullOrWhiteSpace(geste.Valeur(EcrivainDepotsBeneficiaires.EtapePieces, EcrivainDepotsBeneficiaires.ChampDemat)))
            fraisDesRefus.Add(new ArticleDemande(await CorrespondanceAsync(geste, "902", depotDasben, ct) ?? "902", 1));
        // RIG v2 coche d'office les cases quand il y a des frais à reprendre (OPE_ACTES.TestFacturerRefus et TestFacturerReclamation,
        // ETP_EXERCICES\OPE_ACTES.cs:184-201 : un montant non nul, sans refus en dématérialisé ; une demande réclamée, FT 15369,
        // PROC_DCA.cs:709-712) : « Vérifier » propose la case cochée, que l'agent décoche s'il ne veut pas de ces frais. Non touchée, elle VAUT
        // cochée, au « Vérifier » comme au « Créer » : la case cochée d'office recalcule aussitôt les articles dans RIG v2 (FacturerRefus et
        // FacturerReclamation, lus par GetArticlesReclamEtRefusNonFactures) ; seul « non » saisi par l'agent l'écarte.
        // fix-ok: mesure du lot 47 (11/12/2026, copie de dev) -- « Vérifier » le dépôt de CPM après son refus D2634500016 proposait la case cochée
        // mais facturait 7 articles sans 26-RCDCARET ni 804 : la case proposée n'était pas lue comme cochée.
        // Le critère de RIG v2 est le MONTANT TTC de ces frais (MontantTTC des articles, PROC_DCA.cs:1450-1452 ; de même PROC_DAS.cs:927-928
        // et PROC_DASBEN OPE_ACTES.cs:92-100) ; le refus d'un DCA dématérialisé ne se coche pas d'office (OPE_ACTES.cs:199, « !IsDemat »).
        // L'agent retire l'affranchissement au tableau de facturation quand la facture part par courriel : dans RIG v2 il efface la ligne 80x, ici il coche « Sans frais postaux »
        // (la composition d'un titre ne se relit pas ligne à ligne). Le même client, le même jour, avec et sans : 6721892 et 6722474.
        var boiteAuGreffe = Coche(geste.Valeur(Etape, EcrivainMentionsEnMarge.SansFraisPostaux) ?? "") || await BoiteAuGreffeAsync(geste, expedition?.Id ?? client.Id, client.IdAdresseSiege, ct);
        async Task<decimal> MontantTtcAsync(IReadOnlyList<ArticleDemande> articles)
            => articles.Count == 0 ? 0 : (await TarifierLignesAsync(geste, articles, dateReference, boiteAuGreffe, ct)).Lignes.Sum(l => l.Ttc);
        if (entite is not null && !casesInpi)
        {
            var dcaDemat = codeProcessus == "DCADEMAT" || (codeProcessus == "DCA" && demat);
            if (!dcaDemat && Saisi(geste, ChampFraisRefus).Length == 0 && await MontantTtcAsync(fraisDesRefus) > 0)
            {
                geste.Proposer(Etape, ChampFraisRefus, "oui");
                fraisRefus = true;
            }
            // La reponse a une reclamation (<paramref name="demandeReclamee"/>) coche la case quel que soit le montant (FT 15369,
            // PROC_DCA.cs:709-712 : « if (OpeFactuDca.FacturerReclamation == false) OpeFactuDca.FacturerReclamation = true »).
            if (Saisi(geste, ChampFraisReclamation).Length == 0 && (demandeReclamee || (codeProcessus == "DAS" && inpi ? await FraisEnvoyesAsync(geste, idDemandeEnCours, ct) : await MontantTtcAsync(fraisDesReclamations)) > 0))
            {
                geste.Proposer(Etape, ChampFraisReclamation, "oui");
                fraisReclamation = true;
            }
        }
        // L'ordre de RIG v2 (GetArticlesReclamEtRefusNonFactures, FacturationDca.cs:448-466) : les refus d'abord -- les refus non facturés
        // du dossier, sinon les frais d'UN refus calculés par le processus (<paramref name="fraisUnRefus"/>) --, puis les réclamations --
        // celles de la demande, sinon (hors INPI, « l'événement attendu détail s'en occupe ») les frais d'UNE réclamation
        // (<paramref name="fraisUneReclamation"/>).
        List<ArticleDemande> frais = [];
        // fix-ok: extension, pas un correctif (lot 6 du plan-0b5d53ce, 03/12/2026) -- mesure sur RIG_DEV (refus DAS D2607700078, facture
        // 26-018282) : les frais d'un depot d'actes sont 21-RCDASREJ et 21-RCDASRET, pas ceux du DCA. Le depot d'actes
        // (PROC_DAS._GetArticlesReclamEtRefusNonFactures, PROC_DAS.cs:964-994) : case cochee sans refus non facture du dossier, RIG v2 facture
        // les frais d'UN refus ; case « réclamation » cochee, les reclamations non facturees de la demande, sinon ceux d'UNE reclamation --
        // 21-RCDASRET ou 21-RCDASREJ au nom du dossier, et la
        // lettre (ToolsRcs.GetArticlesPostaux, ToolsRcs.cs:157-163 : 806 en recommande -- DAS_REFUS_LRAR, DAS_RECLAM_LRAR --, sinon 801).
        var das = codeProcessus == "DAS";
        if (das)
        {
            if (fraisRefus) frais.AddRange(fraisDesRefus);
            if (fraisRefus && fraisDesRefus.Count == 0)
                frais.AddRange([new ArticleDemande("21-RCDASRET", 1, entite?.Designation),
                                new ArticleDemande(await ReglageAsync(geste, "DAS_REFUS_LRAR", ct) == "1" ? "806" : "801", 1)]);
            // fix-ok: lot 49 du plan-0b5d53ce (12/12/2026) -- mesure sur la copie de dev : le refus de la demande reclamee D2634600063 etait
            // facture sans sa reclamation ; RIG_DEV la facture (refus D2607700078, facture 26-018282 : 26-RCDASREJ « le 18/03/2026 » puis
            // 26-RCDASRET). PROC_DAS.cs:988-1001 : les reclamations non facturees de la demande (ReclamationsNonFacturees), sinon UNE reclamation.
            // Un flux dont la reclamation part sans courrier n'en paie pas l'affranchissement (fiche 18051, PROC_DAS.cs:989-1000) : RIG v2 retire TOUS les 801 des frais, refus compris.
            var sansCourrier = demat && edi && await ReglageAsync(geste, "DEMAT_EDITER_COURRIER_RECLAMATION", ct) == "0";
            if (fraisReclamation && fraisDesReclamations.Count > 0)
            {
                frais.AddRange(fraisDesReclamations);
                if (sansCourrier) frais.RemoveAll(a => a.Code == "801");
            }
            else if (fraisReclamation)
            {
                frais.Add(new ArticleDemande("21-RCDASREJ", 1, entite?.Designation));
                if (!(demat && edi)) frais.Add(new ArticleDemande(await ReglageAsync(geste, "DAS_RECLAM_LRAR", ct) == "1" ? "806" : "801", 1));
            }
        }
        else
        {
            if (fraisRefus)
            {
                if (fraisDesRefus.Count > 0) frais.AddRange(fraisDesRefus);
                else if (fraisUnRefus is not null) frais.AddRange(fraisUnRefus);
                else if (dasben)
                {
                    // PROC_DASBEN._GetArticlesReclamEtRefusNonFactures (:1320-1323) : sans refus non facturé, LstArticlesRefus.
                    var (unRefus, motif) = await ArticlesDasbenAsync(geste, refus: true, lrar: false, $"{entite?.Numero} {entite?.Designation}", depotDasben, ct);
                    if (motif is not null) return (null, Erreur(ChampFraisRefus, motif));
                    frais.AddRange(unRefus);
                }
                else
                    return (null, Erreur(ChampFraisRefus, "aucun refus non facturé n'est enregistré pour ce dossier, et ce dépôt ne calcule pas les frais " +
                                                          "d'un refus dans la V3 ; décochez la case et saisissez ces articles dans « Articles »."));
            }
            if (fraisReclamation)
            {
                if (fraisDesReclamations.Count > 0) frais.AddRange(fraisDesReclamations);
                else if (inpi) { } // FacturationDca.cs:460-462 : une demande de l'INPI, rien (son événement attendu porte ces frais).
                else if (fraisUneReclamation is not null) frais.AddRange(fraisUneReclamation);
                else if (dasben)
                {
                    // PROC_DASBEN._GetArticlesReclamEtRefusNonFactures (:1325-1328) : sans réclamation non facturée, LstArticlesReclam.
                    var (uneReclamation, motif) = await ArticlesDasbenAsync(geste, refus: false, lrar: false, $"{entite?.Numero} {entite?.Designation}", depotDasben, ct);
                    if (motif is not null) return (null, Erreur(ChampFraisReclamation, motif));
                    frais.AddRange(uneReclamation);
                }
                else
                    return (null, Erreur(ChampFraisReclamation, "aucune réclamation non facturée n'est rattachée à cette demande, et ce dépôt ne calcule pas " +
                                                                "les frais d'une réclamation dans la V3 ; décochez la case et saisissez ces articles dans « Articles »."));
            }
        }
        // Les articles que le processus met APRÈS les frais des cases (<paramref name="apresFrais"/> : le refus facturé du DCA, dont
        // PROC_DCA.DoGenererLesArticles ajoute les frais après GetArticlesTous, PROC_DCA.cs:1785-1796).
        if (apresFrais is not null) frais.AddRange(apresFrais);
        // Le tableau tel que l'agent l'a laissé REMPLACE les articles calculés, frais des refus compris : « Vérifier » les y a posés, les
        // rajouter les facturerait deux fois. Vide : les articles calculés, puis les frais des refus (GetArticlesTous, PROC_DCA.cs:1962-1966).
        // Une taxe que le processus facture sans prix (ArticleDemande.SansPrix) le reste quand l'agent renvoie le tableau que « Vérifier » a
        // posé : le code saisi d'un article calculé sans prix garde la règle (lot 32 du plan-0b5d53ce).
        var sansPrix = calcules.Where(c => c.SansPrix).Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
        if (saisis is not null && sansPrix.Count > 0) saisis = [.. saisis.Select(s => sansPrix.Contains(s.Code) ? s with { SansPrix = true } : s)];
        var tauxGardes = calcules.Where(c => c.TauxGarde).Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
        // Le 822 d'une modification du registre garde son taux, même ajouté par l'agent (263 lignes sur 277 depuis le 01/06/2025).
        if (codeProcessus is "MA1" or "MAC" or "MB1" or "MC1" or "MD1") tauxGardes.Add("822");
        if (saisis is not null && tauxGardes.Count > 0) saisis = [.. saisis.Select(s => tauxGardes.Contains(s.Code) ? s with { TauxGarde = true } : s)];
        if (codeProcessus == "FACT" && saisis is not null) saisis = [.. saisis.Select(s => s with { TableauFacture = true })];
        var (lignes, ignores, nonPrTi) = await TarifierLignesAsync(geste, saisis ?? calcules.Concat(frais), dateReference, boiteAuGreffe, ct, codesFixes: tarifDeLAnnee is not null);
        if (nonPrTi is not null) return (null, Erreur(ChampArticles, nonPrTi));
        if (lignes.Count == 0)
            return (null, Erreur(ChampArticles, "Aucun article à facturer : les articles de la demande sont absents ou en sommeil dans les tarifs du greffe " +
                                                $"({string.Join(", ", ignores)})."));
        var (tva, ttc) = EcritureFactures.Montants(lignes.Select(l => (l.PrixUht, (decimal)l.Taux, l.Quantite, l.Bodacc, l.Inpi, l.Autre)));
        // « Vérifier » : ce que le tableau de facturation de RIG v2 montre avant l'émission -- les articles tarifés, modifiables, le client
        // proposé, le total (rendus seulement si les contrôles passent, GesteEnCours.Proposer).
        geste.Proposer(Etape, ChampArticles, string.Join("\n", lignes.Select(Proposee)));
        if (client.Id is not null && Saisi(geste, ChampClient).Length == 0) geste.Proposer(Etape, ChampClient, client.Abrege);
        if (expedition?.Id is not null && Saisi(geste, ChampExpedition).Length == 0) geste.Proposer(Etape, ChampExpedition, expedition.Abrege);
        geste.Calculer($"Facture prévue : {lignes.Count} article{(lignes.Count > 1 ? "s" : "")}, {CriteresConsultation.Euros(ttc)} TTC dont " +
                       $"{CriteresConsultation.Euros(tva)} de TVA, pour " +
                       (client.Id is null ? $"le nouveau client divers {client.EnClair} (créé à l'enregistrement, adresse du {client.Origine ?? "siège"})" : client.EnClair) +
                       (client.Reactiver ? " (en sommeil, remis en activité à l'enregistrement)" : "") +
                       (ignores.Count > 0 ? $" ; non facturés (absents ou en sommeil dans les tarifs du greffe) : {string.Join(", ", ignores)}" : "") +
                       " ; les articles sont dans « Facturation › Articles », modifiables avant d'enregistrer.");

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

        // Le reçu de l'encaissement (OPE_FACTU_ENCAISS : « Editer un reçu » et son adresse, DoVerifier :311-314 ; PROC_FACTURE.cs:534-545).
        RecuPrevu? recu = null;
        if (Coche(Saisi(geste, ChampRecu)))
        {
            if (encaissement is null)
                return (null, Erreur(ChampRecu, "Un reçu se rattache à un encaissement : saisissez son mode de paiement, ou décochez « Éditer un reçu »."));
            // L'adresse : celle du client facturé (AdresseClientAsync), ou le siège du client divers que la facture va créer.
            var adresse = client.Id is { } idClient ? await AdresseClientAsync(geste, idClient, ct) : null;
            if (client.Id is not null ? adresse is null : client.IdAdresseSiege is null && client.Adresse is null)
                return (null, Erreur(ChampRecu, "Adresse du reçu vide : le client facturé n'a pas d'adresse."));
            var (parametres, _) = await EditionsRcsV2.ParametresAsync(geste,
                [new EditionsRcsV2.EditionPrevue(ChampRecu, ParametreRecu, 0, EditionsRcsV2.TypeEdition.Immediat, null, null)], ct);
            if (parametres is null)
                return (null, Erreur(ChampRecu, $"Le paramètre d'édition « {ParametreRecu} » ({LibelleRecu}) n'existe pas dans ce greffe : décochez « Éditer un reçu »."));
            recu = new RecuPrevu(client.Id is null ? client.IdAdresseSiege : null, parametres);
        }
        return (new Preparation(client, expedition, lignes, ignores, fraisFactures, encaissement, ttc) { Recu = recu, Interlocuteur = interlocuteur }, null);
    }

    /// <summary>Le préfixe d'une ligne proposée de la composition d'un titre : elle suit son titre, elle n'est pas relue.</summary>
    internal const string Compose = "↳";

    /// <summary>Ce qui précède le commentaire d'une ligne de « Articles » (ArticleData.Commentaire, la colonne « Commentaire » du tableau de
    /// facturation de RIG v2 : « désignation - clôture » du titre du DCA, « le &lt;date&gt; » d'une relance ou d'un refus) : la fin de la ligne.</summary>
    internal const string SeparateurCommentaire = " · commentaire : ";

    /// <summary>Le code et la quantité d'une ligne de « Articles » (ce qui précède son premier « · ») : « code », « code x quantité » (le « x »
    /// entre deux blancs) ou « code×quantité ». Un X DANS le code n'est pas un séparateur : RIG_DEV a 61 codes actifs qui en portent un
    /// (26-REFX, 26-OPTAXE, 26-GREFEX...).</summary>
    internal const char Corrige = '=';

    /// <summary>Le montant libre d'un debours sur une ligne d'« Articles » : « HUISCIT · débours : 45,20 ».</summary>
    private static readonly Regex MontantDebours = new(@" · débours : (?<montant>\d+(?:[.,]\d{1,2})?)(?= · |\s*€|\s*$)", RegexOptions.CultureInvariant);

    private static readonly Regex CodeQuantite = new(@"^(?<code>[^\s×·]+)(?:(?:\s+[xX]\s+|\s*×\s*)(?<quantite>[+-]?\d+))?$", RegexOptions.CultureInvariant);

    /// <summary>Les articles tapés dans un champ « Articles » (le tableau de facturation tel que l'agent le voit) : une ligne par article,
    /// seules les fins de ligne séparent (un libellé de RIG_DEV contient « ; » : 26-REF4 « Prov; sur ordonnance... ») ; la composition d'un
    /// titre (« ↳ ») suit son titre, elle n'est pas relue ; sinon le code et la quantité (ce qui précède le premier « · ») et le commentaire
    /// (ce qui suit « · commentaire : »). Rend la ligne illisible au lieu des articles. Partagé par l'étape « Facturation »
    /// (<see cref="PreparerAsync"/>) et la facture des ordonnances du président en série (OrdonnancesPresidentV2).</summary>
    internal static (List<ArticleDemande>? Articles, string? Illisible) ArticlesSaisis(string texte)
    {
        var saisis = new List<ArticleDemande>();
        foreach (var ligne in texte.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (ligne.StartsWith(Compose, StringComparison.Ordinal)) continue;
            var corrige = ligne[0] == Corrige;
            if (corrige && saisis.Count == 0) return (null, $"la ligne « {ligne} » corrige la composition d'un titre : écrivez d'abord le titre, au-dessus.");
            var m = CodeQuantite.Match(ligne.TrimStart(Corrige).Split(" · ", 2)[0].Trim());
            var quantite = 1;
            if (!m.Success || (m.Groups["quantite"].Success
                               && !int.TryParse(m.Groups["quantite"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out quantite)))
                return (null, $"la ligne « {ligne} » est illisible : un code article par ligne, suivi s'il le faut de « x » et de la quantité (« 801 x 2 »).");
            if (corrige)
            {
                saisis[^1] = saisis[^1] with { Composition = [.. saisis[^1].Composition, (m.Groups["code"].Value, quantite)] };
                continue;
            }
            var i = ligne.IndexOf(SeparateurCommentaire, StringComparison.Ordinal);
            var commentaire = i < 0 ? "" : ligne[(i + SeparateurCommentaire.Length)..].Trim();
            var libre = MontantDebours.Match(i < 0 ? ligne : ligne[..i]);
            if (!libre.Success && ligne.Contains(" · débours :", StringComparison.Ordinal)) return (null, $"la ligne « {ligne} » : le montant du débours est illisible (« code · débours : 45,20 »).");
            saisis.Add(new ArticleDemande(m.Groups["code"].Value, quantite, commentaire.Length > 0 ? commentaire : null)
            {
                Debours = libre.Success ? decimal.Parse(libre.Groups["montant"].Value.Replace(',', '.'), CultureInfo.InvariantCulture) : null,
            });
        }
        return (saisis, null);
    }

    /// <summary>Une ligne de « Facturation › Articles » proposée par « Vérifier » : « code [x quantité] · libellé · prix HT · TVA · TTC
    /// [· commentaire : texte] » -- relue telle quelle par « Créer » (code, quantité, commentaire).</summary>
    internal static string Proposee(LigneTarifee l)
    {
        return $"{(l.Composant ? Compose + " " : "")}{l.Code}{(l.Quantite == 1 ? "" : $" x {l.Quantite}")} · {l.Libelle} · {CriteresConsultation.Euros(l.PrixUht)} HT · " +
               $"TVA {l.Taux.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR"))} % · {CriteresConsultation.Euros(l.Ttc)} TTC" +
               (l.DeboursLibre ? $" · débours : {l.Autre.ToString("0.00", CultureInfo.GetCultureInfo("fr-FR"))}" : "") + (l.Commentaire is { Length: > 0 } commentaire ? SeparateurCommentaire + commentaire : "");
    }

    /// <summary>Facture.GererFraisPostaux (:1835-1849) : un frais postal (80x), sauf 806 à 809, qu'une boîte au greffe ne paie pas.</summary>
    private static bool FraisPostal(string code) => code.StartsWith("80", StringComparison.Ordinal) && code is not ("806" or "807" or "808" or "809");

    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- la facture d'une instance (section 4) tarife ses articles
    // comme celle d'un depot (Facture.ConvertArticleDataToArticleUtilise, la meme fonction dans RIG v2) : la boucle de PreparerAsync en est
    // extraite telle quelle (TarifierLignesAsync) ; sa regle ne change pas (banc PROC_DCA vert).
    /// <summary>
    /// Facture.ConvertArticleDataToArticleUtilise (Facture.cs:680-738) : chaque article non nul passe par sa correspondance a
    /// <paramref name="dateReference"/>, est saute s'il est absent ou en sommeil (nomme dans les ignores), refuse s'il n'est ni PR ni TI
    /// (« Tentative d'ajout d'un article non PR ou TI », rendu en refus) ; pas de frais postaux pour une boite au greffe
    /// (Facture.GererFraisPostaux) ; un titre calcule emporte sa composition (Facture.cs:718-728).
    /// </summary>
    /// <summary>Le TTC d'une liste d'articles, comme ArticleDataExtend.MontantTTC (RigMetier Facture\ArticleData.cs:131-180) : les HT se somment par taux de TVA, la TVA s'arrondit
    /// sur la somme -- 1,08 + 1,18 à 20 % font 2,71, pas 2,72 -- et les charges s'ajoutent.</summary>
    internal static async Task<decimal> MontantTtcAsync(GesteEnCours geste, IReadOnlyList<ArticleDemande> articles, DateTime dateReference, CancellationToken ct)
    {
        var lignes = (await TarifierLignesAsync(geste, articles, dateReference, false, ct)).Lignes;
        var tva = lignes.GroupBy(l => l.Taux).Sum(g => g.Sum(l => l.PrixUht * l.Quantite) * (decimal)g.Key / 100);
        return lignes.Sum(l => l.PrixUht * l.Quantite + l.Bodacc + l.Inpi + l.Autre) + Math.Round(tva, 2, MidpointRounding.AwayFromZero);
    }

    private static async Task<(List<LigneTarifee> Lignes, List<string> Ignores, string? NonPrTi)> TarifierLignesAsync(GesteEnCours geste,
        IEnumerable<ArticleDemande> articles, DateTime dateReference, bool boiteAuGreffe, CancellationToken ct, bool codesFixes = false)
    {
        var lignes = new List<LigneTarifee>();
        var ignores = new List<string>();
        foreach (var a in articles.Where(a => a.Quantite != 0))
        {
            var code = codesFixes ? a.Code : await CorrespondanceAsync(geste, a.Code, dateReference, ct);
            if (code is null || await ArticlesTarifaires.ArticleAsync(geste, code, ct) is not { } article) { ignores.Add(code ?? a.Code); continue; }
            if (article.Type is not ("PR" or "TI")) return (lignes, ignores, $"Tentative d'ajout d'un article non PR ou TI : {code}");
            // Facture.GererFraisPostaux : pas de frais postaux pour une boîte au greffe.
            if (!(boiteAuGreffe && FraisPostal(code))) lignes.Add(await TarifierAsync(geste, a, code, article, ct));
            // ArticleData.TraiterCodeTitre (vrai par défaut) : le titre est suivi de sa composition, chaque composant à sa version en
            // vigueur, en quantité × celle du titre (Facture.cs:721-731 ; Article.LitComposition, Article.cs:136-149).
            if (article.Type == "TI" && a.TraiterCodeTitre)
            {
                // Les corrections de l'agent, au code de la periode : elles remplacent la quantite calculee (0 : retire), puis s'ajoutent.
                var corriges = new List<(string Code, int Quantite)>();
                foreach (var (c, q) in a.Composition) corriges.Add((codesFixes ? c : await CorrespondanceAsync(geste, c, dateReference, ct) ?? c, q));
                var composition = (await CompositionAsync(geste, article.Id, ct)).Select(c => (Code: c.Item1, Quantite: a.Quantite * c.Item2)).ToList();
                var finale = new List<(string Code, int Quantite)>();
                foreach (var c in composition)
                    if (corriges.FindIndex(x => x.Code == c.Code) is >= 0 and var k) { finale.Add(corriges[k]); corriges.RemoveAt(k); } else finale.Add(c);
                // Le reste s'ajoute : un article hors de la composition, ou le meme une seconde fois (RIG_DEV, facture de la demande 6674752 : deux notifications sous un titre).
                finale.AddRange(corriges);
                finale.RemoveAll(c => c.Quantite == 0);
                foreach (var (codeComposant, quantite) in finale)
                    if (await ArticlesTarifaires.ArticleAsync(geste, codeComposant, ct) is { } composant && !(boiteAuGreffe && FraisPostal(codeComposant)))
                        lignes.Add(await TarifierAsync(geste, new ArticleDemande(codeComposant, quantite, null, a.NumDemande) { TableauFacture = a.TableauFacture }, codeComposant,
                                                       composant, ct) with { Composant = true });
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
    /// Sur une PROCEDURE COLLECTIVE (<paramref name="entite"/> null, lot 8 du plan-0b5d53ce) : le client propose est son compte PC
    /// <paramref name="clientParDefaut"/> (PROC_DEPPC.SetPhase, PROC_DEPPC.cs:96-97 : ChargerClientCompte = false puis
    /// ListeClient.Add(procedureCollective.client)).
    internal static async Task<(ClientChoisi? Client, ClientChoisi? Expedition, IssueGeste? Refus)> ClientsAsync(GesteEnCours geste,
        DepotsRcsV2.EntiteRcs? entite, string codeProcessus, CancellationToken ct, ClientChoisi? clientPropose = null, int? clientParDefaut = null,
        bool demat = false, ClientChoisi? clientDeLAffaire = null)
    {
        ClientChoisi? client, expedition = null;
        if (Saisi(geste, ChampClient) is { Length: > 0 } abrege)
        {
            var (lu, refus) = await ClientSaisiAsync(geste, ChampClient, abrege, ct);
            if (lu is null) return (null, null, refus);
            client = lu;
        }
        else if (clientParDefaut is { } idParDefaut)
        {
            client = await ClientActifAsync(geste, idParDefaut, ct);
            if (client is null)
                return (null, null, Erreur(ChampClient, "Le client de la procédure (son compte PC) est en sommeil ou absent de la base du greffe : saisir l'abrégé du client à facturer."));
        }
        else if (entite is null)
        {
            // Une IP (lot 9) : le client que le processus propose (OPE_FACTU_GESTCOM.PositionnerCombo, Rig_Etape_Facture\OPE_FACTU_GESTCOM.cs:
            // 626-770), existant ou client divers à créer de sa désignation et de son adresse (Client.CreateClientInstance, :1209-1213) ; sans
            // adresse, l'erreur de RIG v2 (OPE_FACTU_GESTCOM.cs:980-984).
            if (clientPropose is null) return (null, null, Erreur(ChampClient, "Aucun client n'est proposé : saisir l'abrégé du client à facturer."));
            if (clientPropose.Id is null && clientPropose.IdAdresseSiege is null && clientPropose.Adresse is null)
                return (null, null, Erreur(ChampClient, $"Le client à facturer ({clientPropose.Nom}) n'a pas d'adresse."));
            client = clientPropose;
        }
        else
        {
            // La liste de RIG v2 (RefreshListeClient, OPE_FACTU_RCS.cs:128-154) : le client du dernier dépôt, le siège, le premier dirigeant ;
            // le premier de la liste est proposé.
            // Un dépôt dématérialisé propose d'abord son PAYEUR (OPE_FACTU_RCS.cs:140-147 : _CreateClientFromInfosDemat, sans client d'expédition, FT 15336).
            var (dernier, expeDernier) = clientPropose is not null ? (null, null) : await DernierClientAsync(geste, entite, codeProcessus, demat, ct);
            // clientDeLAffaire (ClientInjonctionDca.cs) ne remplace qu'un client a creer, jamais un client enregistre.
            client = clientPropose is { Id: not null } ? clientPropose : dernier ?? clientDeLAffaire ?? clientPropose ?? await SiegeAsync(geste, entite, ct) ?? await PremierDirigeantAsync(geste, entite, ct);
            expedition = expeDernier;
            if (client is null)
                return (null, null, Erreur(ChampClient, "Le mode de facturation doit être sélectionné dans l'étape 'Facturation -> Gestion Commerciale' ou la facturation " +
                                                        "doit être décochée dans la barre d'outils pour valider le processus. Aucun client n'est proposé : ni le siège ni " +
                                                        "le premier dirigeant n'ont d'adresse et aucun dépôt précédent n'est facturé ; saisir l'abrégé du client à facturer."));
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
        var idClient = await ClientsFac.CreerAsync(geste, new Dictionary<string, object?>
        {
            ["Abrege"] = Client.AbregeTempo, ["NumeroCompte"] = "41100100", ["Nom"] = nom, ["Prenom"] = client.Prenom, ["Type"] = "D",
            // ReleveFacture : le defaut de RIG v2 (DF_CLIENT_CLIEN_RELEVE_FACTURE DEFAULT ('1'), RigDatabase\dbo\Tables\CLIENT.sql:16 ;
            // Client.Sauve ne le pose pas) -- 11 547 clients divers « DI » de la copie de RIG_DEV du 04/12 a 1 depuis 2025, 23 a 0 (lot 45,
            // mesure du 11/12/2026 ; la V3 les creait a 0).
            ["Civilite"] = client.Civilite, ["Statut"] = "A", ["ModePaiement"] = "CH", ["AssujettiTva"] = true, ["ReleveFacture"] = true,
            ["EstComptePc"] = false, ["EstCompteWeb"] = false, ["DateDerniereModification"] = geste.Maintenant,
        }, ct);
        var cree = "DI" + idClient.ToString("D8", CultureInfo.InvariantCulture);
        await geste.EcrireAsync("UPDATE fac.Client SET Abrege = @a WHERE Id = @id", ct, new SqlParameter("@a", cree), new SqlParameter("@id", idClient));
        var idAdresse = client.IdAdresseSiege ?? await InsererAdresseAsync(geste, client.Adresse!, ct);
        await CreationPcV2.AjouterAdresseClientAsync(geste, idClient, idAdresse, ct);
        return (idClient, cree);
    }

    /// <summary>L'adresse saisie <paramref name="a"/> écrite dans rcs.Adresse (ADRESSE_BASE de RIG v2) : sa voie, son code postal, sa localité en
    /// majuscules, son pays, son complément. Rend son identifiant.</summary>
    internal static Task<int> InsererAdresseAsync(GesteEnCours geste, AdresseSaisie a, CancellationToken ct)
        => geste.InsererAsync("rcs.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NumeroVoie"] = a.NumeroVoie, ["ComplementNumero"] = a.ComplementNumero, ["TypeVoie"] = a.TypeVoie,
            ["NomVoie"] = a.NomVoie, ["CodePostal"] = a.CodePostal, ["Localite"] = a.Localite.ToUpperInvariant(), ["Pays"] = a.Pays, ["SuiteAdresse"] = a.Suite,
        }.Where(v => v.Value is not null || v.Key is "NomVoie" or "CodePostal" or "Localite" or "Pays" or "SuiteAdresse").ToDictionary(v => v.Key, v => v.Value), ct);

    /// <summary>Article.LitComposition (Article.cs:136-149) : les articles qui composent le titre <paramref name="idTitre"/> (leur code) et
    /// leur quantité, dans l'ordre de classement.</summary>
    internal static async Task<List<(string Code, int Quantite)>> CompositionAsync(GesteEnCours geste, int idTitre, CancellationToken ct)
    {
        var composition = new List<(string, int)>();
        var classement = await DemandeClotureeV2.ColonneAsync(geste, "fac.ArticleComposant", "Ordre", ct);
        await using var r = await geste.LireAsync($"""
            SELECT f.CodeArticle AS CodeArticle, ISNULL(c.Quantite, 1) FROM fac.ArticleComposant AS c
            JOIN fac.Article AS f ON f.Id = c.IdArticleCompris
            WHERE c.IdArticle = @t ORDER BY {(classement ? "c.Ordre, " : "")}c.IdArticleCompris
            """, ct, new SqlParameter("@t", idTitre));
        while (await r.ReadAsync(ct))
            if (!r.IsDBNull(0)) composition.Add((r.GetString(0).Trim(), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture)));
        return composition;
    }

    /// <summary>Un client saisi par son abrégé : existant, actif, avec une adresse. Aussi le client d'un renvoi facturé
    /// (EcrivainRetourAudience, lot 16 du plan-0b5d53ce), qui reporte l'erreur sur son propre champ.</summary>
    internal static async Task<(ClientChoisi? Client, IssueGeste? Refus)> ClientSaisiAsync(GesteEnCours geste, string champ, string abrege, CancellationToken ct)
    {
        ClientChoisi client;
        string statut;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.Id, RTRIM(c.Abrege), RTRIM(c.Type), ISNULL(RTRIM(c.Civilite), ''), RTRIM(c.Nom), RTRIM(c.Prenom), ISNULL(c.Statut, 'A'),
                   CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM fac.AdresseDeClient AS a WHERE a.IdClient = c.Id) THEN 1 ELSE 0 END), c.EstComptePc
            FROM fac.ClientNomme AS c WHERE c.Abrege = @a ORDER BY c.Id
            """, ct, new SqlParameter("@a", abrege)))
        {
            if (!await r.ReadAsync(ct)) return (null, Erreur(champ, $"Aucun client n'a l'abrégé « {abrege} » dans la base du greffe."));
            client = new ClientChoisi(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5), null,
                                      r.GetBoolean(8));
            statut = r.GetString(6);
            if (!r.GetBoolean(7)) return (null, Erreur(champ, $"Le client à facturer ({client.Abrege}) n'a pas d'adresse."));
        }
        if (statut == "S") return (null, Erreur(champ, $"Le client {client.Abrege} est en sommeil : choisissez-en un autre."));
        return (client, null);
    }

    /// <summary>
    /// OPE_FACTU_RCS._GetClientLastDemande (:179-233) : le client de la facture du dernier dépôt validé du même processus pour ce
    /// dossier, actif et autre que l'entreprise elle-même (FDDA 14250), et son client d'expédition, actif : celui de la demande
    /// (IdClientExpedition), sinon le client de la PREMIÈRE ÉDITION de ce dépôt qui a un destinataire, s'il n'est pas le client de la
    /// facture (:205-217 : ses demandes d'édition, DEMANDE_EDITION -> INFO_DESTINATAIRE ; à défaut ses lignes d'édition d'un processus VB6,
    /// LIGNE_EDITION). Une demande dématérialisée (<paramref name="demat"/>) ne reprend pas ce client d'expédition (FT 15336, :216-219).
    /// </summary>
    // fix-ok: reprise Opus du lot 3 (lot 47 du plan-0b5d53ce, 11/12/2026) -- l'en-tete nommait NON REPRIS « le client d'expedition repris des
    // demandes d'edition du dernier depot (LigneEdition, DemandeEdition : OPE_FACTU_RCS.cs:199-211) » : il est lu ici.
    private static async Task<(ClientChoisi? Client, ClientChoisi? Expedition)> DernierClientAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite,
        string codeProcessus, bool demat, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.FACTURE", ct)) return (null, null);
        int idClient, idDemande;
        int? idExpedition;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) f.FACTU_ID_CLIEN, d.IdClientExpedition, d.Id
            FROM rcs.DemandeLiee AS d JOIN v2.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.NumeroDemande
            WHERE d.{(entite.EstDossier ? "IdDossier" : "IdNonInscrit")} = @e AND d.CodeFonction = @p AND d.Etat = 'V' AND f.FACTU_ID_CLIEN IS NOT NULL
            ORDER BY d.Id DESC
            """, ct, new SqlParameter("@e", (object?)(entite.EstDossier ? entite.Id : entite.IdDossier) ?? DBNull.Value), new SqlParameter("@p", codeProcessus)))
        {
            if (!await r.ReadAsync(ct)) return (null, null);
            idClient = r.GetInt32(0);
            idExpedition = r.IsDBNull(1) ? null : r.GetInt32(1);
            idDemande = r.GetInt32(2);
        }
        var client = await ClientActifAsync(geste, idClient, ct);
        if (client is null) return (null, null);
        if (idExpedition is null) idExpedition = await ClientDesEditionsAsync(geste, idDemande, idClient, ct);
        var expedition = !demat && idExpedition is { } e && e != idClient ? await ClientActifAsync(geste, e, ct) : null;
        // FDDA 14250 : pas le client de DCA si c'est l'entreprise elle-même (Entreprise.NomEntreprise == Client.GetDesignation()).
        var designation = string.Join(" ", new[] { client.Nom, client.Prenom ?? "" }.Where(s => s.Length > 0));
        return string.Equals(designation, entite.Designation.Trim(), StringComparison.OrdinalIgnoreCase) ? (null, expedition) : (client, expedition);
    }

    /// <summary>Le client destinataire de la PREMIÈRE édition qui a un destinataire de la demande <paramref name="idDemande"/>, s'il n'est pas
    /// <paramref name="idClientFacture"/> (OPE_FACTU_RCS.cs:205-217) : ses demandes d'édition dans l'ordre de Demande.DemandesEdition
    /// (DMNED_IMPRIMANTE, DMNED_NUM_ORDRE_GROUPE, DMNED_ID_DMNED, Demande.cs:1894-1897) ; sans aucune, ses lignes d'édition (LIGNE_EDITION).
    /// Null sinon.</summary>
    private static async Task<int?> ClientDesEditionsAsync(GesteEnCours geste, int idDemande, int idClientFacture, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.INFO_DESTINATAIRE", ct)).Contains("INFDS_ID_CLIEN")) return null;
        var colonnesEdition = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var colonnesLigne = await EditionsV2.ColonnesAsync(geste, "v2.LIGNE_EDITION", ct);
        var avecEditions = colonnesEdition.Contains("DMNED_ID_DMND") && colonnesEdition.Contains("DMNED_ID_INFDS");
        var avecLignes = new[] { "LGEDT_ID_DMND", "LGEDT_ID_INFDS", "LGEDT_ID_LGEDT" }.All(colonnesLigne.Contains);
        if (!avecEditions && !avecLignes) return null;
        // L'ordre de Demande.DemandesEdition, sur les colonnes que la base porte (une base de banc peut ne pas avoir l'imprimante).
        var ordre = string.Join(", ", new[] { "DMNED_IMPRIMANTE", "DMNED_NUM_ORDRE_GROUPE", "DMNED_ID_DMNED" }.Where(colonnesEdition.Contains).Select(c => "e." + c));
        var editions = avecEditions ? $"""
            SELECT TOP (1) i.INFDS_ID_CLIEN FROM v2.DEMANDE_EDITION AS e JOIN v2.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = e.DMNED_ID_INFDS
            WHERE e.DMNED_ID_DMND = @d ORDER BY {ordre}
            """ : "SELECT CAST(NULL AS int) WHERE 1 = 0";
        var lignes = avecLignes ? """
            SELECT TOP (1) i.INFDS_ID_CLIEN FROM v2.LIGNE_EDITION AS l JOIN v2.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS
            WHERE l.LGEDT_ID_DMND = @d ORDER BY l.LGEDT_ID_LGEDT
            """ : "SELECT CAST(NULL AS int) WHERE 1 = 0";
        var aDesEditions = avecEditions ? "EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS x WHERE x.DMNED_ID_DMND = @d)" : "1 = 0";
        await using var r = await geste.LireAsync($"""
            SELECT CASE WHEN {aDesEditions} THEN ({editions}) ELSE ({lignes}) END
            """, ct, new SqlParameter("@d", idDemande));
        if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return null;
        var id = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
        return id == idClientFacture ? null : id;
    }

    /// <summary>
    /// Le PREMIER DIRIGEANT (AddClientSiegeEtPremierDirigeant, OPE_FACTU_RCS.cs:309-330) : le premier dirigeant non supprimé du dossier
    /// (Dossier.Dirigeants, ORDER BY DRGNT_NUM_ORDRE, Dirigeant\Dirigeant.cs:48), s'il a une adresse -- une personne physique : civilité, nom
    /// d'usage sinon patronyme, prénom d'usage sinon prénoms (NomUsageOuNomPatro, PrenomUsageOuPrenoms, Divers\Metier.cs:329-334) ; une
    /// personne morale : sa dénomination d'usage (DirigeantPM.Designation, Dirigeant\DirigeantPM.cs:42). Proposé quand ni le dernier dépôt
    /// ni le siège ne donnent de client (le premier de la liste de RIG v2, OPE_FACTU_RCS.cs:150-152) ; un client divers, repris ou à créer
    /// comme le siège (ClientDiversAsync). Null sans dirigeant, ou sans adresse au premier.
    /// </summary>
    // fix-ok: reprise Opus du lot 3 (lot 47 du plan-0b5d53ce, 11/12/2026) -- l'en-tete nommait NON REPRIS « le premier dirigeant propose quand le
    // siege n'a pas d'adresse (OPE_FACTU_RCS.cs:309-330 : l'agent saisit l'abrege) » : il est propose ici.
    private static async Task<ClientChoisi?> PremierDirigeantAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, CancellationToken ct)
    {
        string civilite, nom;
        string? prenom;
        int idAdresse;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) g.IdAdresse, g.EstPhysique, ISNULL(RTRIM(g.Civilite), '') AS Civilite, RTRIM(ISNULL(g.NomUsage, g.Patronyme)) AS Nom, RTRIM(ISNULL(g.Prenom, g.Prenoms)) AS Prenom,
                   RTRIM(g.Denomination) AS Denomination
            FROM rcs.DirigeantNomme AS g WHERE g.IdDossier = @e AND g.EstSupprime = 0 ORDER BY g.Ordre, g.Id
            """, ct, new SqlParameter("@e", entite.IdDossier)))
        {
            if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return null;
            idAdresse = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
            var estPp = r.GetBoolean(1);
            civilite = estPp ? r.GetString(2) : "";
            nom = (estPp ? r["Nom"] : r["Denomination"]) is string n ? n : "";
            prenom = estPp && r["Prenom"] is string p ? p : null;
        }
        return await ClientDiversAsync(geste, civilite, nom, prenom, idAdresse, ct) with { Origine = "premier dirigeant" };
    }

    /// <summary>RIG.TOOLS.RegEx.Email (RigTools\TOOLS\RegEx.cs:19-21) : une adresse simple, ou nommée « Nom &lt;adresse&gt; ».</summary>
    private static readonly Regex Courriel = new(@"^([a-zA-Z0-9_+\-]+(\.[a-zA-Z0-9_+\-]+)*)@(([a-zA-Z0-9]+[\.\-_])+[a-zA-Z]+)$|^[^;<]*<([a-zA-Z0-9_+\-]+(\.[a-zA-Z0-9_+\-]+)*)@(([a-zA-Z0-9]+[\.\-_])+[a-zA-Z]+)>$",
                                                 RegexOptions.CultureInvariant);

    /// <summary>
    /// Les zones « Références client », « À l'attention de » et « Courriel du client » (Interlocuteur), CONTRÔLÉES avant toute écriture :
    /// références et « à l'attention de » de 100 caractères au plus (FACTU_REFERENCES_CLIENT, FACTU_ALATTENTION) ; le courriel, une ou
    /// plusieurs adresses séparées par « ; », chacune au format de RIG v2 (MetierRegExValidation = RegEx.Email, splitter « ; »,
    /// OPE_FACTU_GESTCOM.cs:543-545 : « Adresse courriel invalide »), 255 caractères au plus ; il est EN LECTURE SEULE pour un client en
    /// compte (:421-423) : un autre courriel que le sien est refusé. Vide, « Vérifier » propose celui du client (:419-426).
    /// </summary>
    // fix-ok: reprise Opus du lot 3 (lot 47 du plan-0b5d53ce, 11/12/2026) -- l'en-tete nommait NON REPRIS « les references client,
    // l'« a l'attention de » et le courriel (Exprimer, OPE_FACTU_RCS.cs:234-260) » : la facture, le client et la lettre d'envoi les portent.
    private static async Task<(Interlocuteur? Interlocuteur, IssueGeste? Refus)> InterlocuteurAsync(GesteEnCours geste, ClientChoisi client, CancellationToken ct)
    {
        var references = Saisi(geste, ChampReferences);
        var attention = Saisi(geste, ChampAttention);
        var courriel = Saisi(geste, ChampCourriel);
        if (references.Length > 100)
            return (null, Erreur(ChampReferences, $"{references.Length} caractères : la facture n'en garde que 100 (références du client)."));
        if (attention.Length > 100)
            return (null, Erreur(ChampAttention, $"{attention.Length} caractères : la facture n'en garde que 100 (« à l'attention de »)."));
        string? actuel = null;
        if (client.Id is { } id)
            await using (var r = await geste.LireAsync("SELECT RTRIM(Email) FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", id)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) actuel = r.GetString(0);
        if (courriel.Length == 0)
        {
            if (!string.IsNullOrWhiteSpace(actuel)) geste.Proposer(Etape, ChampCourriel, actuel);
        }
        else
        {
            if (courriel.Length > 255)
                return (null, Erreur(ChampCourriel, $"{courriel.Length} caractères : le courriel du client en garde 255 au plus."));
            if (courriel.Split(';', StringSplitOptions.TrimEntries).FirstOrDefault(c => !Courriel.IsMatch(c)) is { } invalide)
                return (null, Erreur(ChampCourriel, $"Adresse courriel invalide : « {invalide} »."));
            if (client.Type == "C" && !string.Equals(courriel, actuel?.Trim(), StringComparison.OrdinalIgnoreCase))
                return (null, Erreur(ChampCourriel, $"Le client {client.Abrege} est un client en compte : son courriel ({(string.IsNullOrWhiteSpace(actuel) ? "aucun" : actuel)}) " +
                                                    "ne se change pas ici ; videz le champ, ou changez-le sur la fiche du client."));
        }
        return (references.Length == 0 && attention.Length == 0 && courriel.Length == 0 ? null
            : new Interlocuteur(references.Length == 0 ? null : references, attention.Length == 0 ? null : attention,
                                courriel.Length == 0 || string.Equals(courriel, actuel?.Trim(), StringComparison.OrdinalIgnoreCase) ? null : courriel), null);
    }

    internal static async Task<ClientChoisi?> ClientActifAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT RTRIM(Abrege), RTRIM(Type), ISNULL(RTRIM(Civilite), ''), RTRIM(Nom), RTRIM(Prenom), EstComptePc FROM fac.ClientNomme
            WHERE Id = @id AND ISNULL(Statut, 'A') = 'A'
            """, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct)
            ? new ClientChoisi(id, r.IsDBNull(0) ? "" : r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), null,
                               r.GetBoolean(5))
            : null;
    }

    /// <summary>
    /// Le SIÈGE (AddClientSiegeEtPremierDirigeant, OPE_FACTU_RCS.cs:262-308) : l'entreprise du dossier avec l'adresse de son établissement
    /// (rcs.Identite.IdAdresse) -- civilité, nom (dénomination d'une personne morale, patronyme et prénom d'une personne physique). Sans
    /// adresse, pas de siège. Un client divers de mêmes civilité, nom, prénom et adresse est repris (Client.Sauve, GetClientTypeClientAutreQueC,
    /// Client.cs:488-512 et :228-249 : ni client en compte, ni compte d'attente) ; à défaut, celui de mêmes nom et adresse NORMALISÉS
    /// (GetClientDiversNormalise, :252-298 et :494-502) ; repris en sommeil, il sera remis en activité ; sinon il sera créé à l'écriture.
    /// </summary>
    private static async Task<ClientChoisi?> SiegeAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, CancellationToken ct)
    {
        string civilite, nom;
        string? prenom;
        int idAdresse;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) ISNULL(RTRIM(e.Civilite), ''), RTRIM(e.Denomination), RTRIM(e.Patronyme), RTRIM(e.Prenom), e.IdAdresse
            FROM rcs.Identite AS e
            WHERE e.Id = {(entite.EstDossier ? "(SELECT d.IdIdentite FROM rcs.Dossier AS d WHERE d.Id = @e)" : "(SELECT n.IdIdentite FROM rcs.NonInscrit AS n WHERE n.Id = @e)")}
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
    /// civilite vide devient « PM », un nom vide « . ». Le siege d'un depot (SiegeAsync), le client d'une instance (ClientInstanceAsync) et le
    /// premier creancier d'une mention en marge (EcrivainMentionsEnMarge, PROC_MMA.cs:90-97 ; lot 12 du plan-0b5d53ce).</summary>
    internal static async Task<ClientChoisi> ClientDiversAsync(GesteEnCours geste, string civilite, string nom, string? prenom, int idAdresse,
        CancellationToken ct)
    {
        if (civilite.Length == 0) civilite = "PM";
        if (nom.Length == 0) nom = ".";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.Id, RTRIM(c.Abrege), ISNULL(c.Statut, 'A') FROM fac.ClientNomme AS c
            WHERE c.Type <> 'C' AND ISNULL(c.NumeroCompte, '') <> @attente
                  AND ISNULL(RTRIM(c.Civilite), '') = @civ AND RTRIM(c.Nom) = @nom AND ISNULL(RTRIM(c.Prenom), '') = @prenom
                  AND EXISTS (SELECT 1 FROM fac.AdresseDeClient AS a WHERE a.IdClient = c.Id AND a.IdAdresse = @adresse)
            ORDER BY c.Id
            """, ct, new SqlParameter("@attente", Client.CompteAttente), new SqlParameter("@civ", civilite), new SqlParameter("@nom", nom),
            new SqlParameter("@prenom", prenom ?? ""), new SqlParameter("@adresse", idAdresse)))
            if (await r.ReadAsync(ct))
                return new ClientChoisi(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1), "D", civilite, nom, prenom, null, Reactiver: r.GetString(2) == "S");

        var adresse = await CreationPcV2.AdresseClientAsync(geste, idAdresse, ct);
        string A(string colonne) => Convert.ToString(adresse[colonne], CultureInfo.InvariantCulture) ?? "";
        return await ClientDiversNormaliseAsync(geste, civilite, nom, prenom, A("LigneAdresse"), A("SuiteAdresse"), A("Localite"), A("Pays"), A("CodePostal"), ct)
               ?? new ClientChoisi(null, Client.AbregeTempo, "D", civilite, nom, prenom, idAdresse);
    }

    /// <summary>Le client divers de ces civilité, nom et prénom à l'adresse SAISIE <paramref name="adresse"/>, pas encore en base (le créancier
    /// d'une inscription, ETP_FACTU_INS._SetClientCreancier, ETP_FACTU_INS.cs:105-120 ; AddPseudoClient, ETP_FACTU_RCS.cs:54-66) : le client
    /// divers de mêmes nom et adresse normalisés est repris (Client.cs:494-502) ; sinon il sera créé à l'écriture avec son adresse
    /// (<see cref="ClientChoisi.Adresse"/>). Rien n'est écrit ici : « Vérifier » propose ses articles.</summary>
    internal static async Task<ClientChoisi> ClientDiversAsync(GesteEnCours geste, string civilite, string nom, string? prenom, AdresseSaisie adresse,
        CancellationToken ct)
    {
        if (civilite.Length == 0) civilite = "PM";
        if (nom.Length == 0) nom = ".";
        // La ligne d'une adresse de client faite de la seule voie saisie (CreationPcV2.AdresseClientAsync : « . » si vide).
        var ligne = adresse.NomVoie.Trim().Length > 0 ? adresse.NomVoie.Trim() : ".";
        return await ClientDiversNormaliseAsync(geste, civilite, nom, prenom, ligne, "", adresse.Localite.Trim().ToUpperInvariant(), adresse.Pays,
                                                adresse.CodePostal.Trim(), ct)
               ?? new ClientChoisi(null, Client.AbregeTempo, "D", civilite, nom, prenom, null) { Adresse = adresse };
    }

    /// <summary>Le client divers proposé SANS adresse (AddPseudoClient d'un créancier ou d'un débiteur sans adresse, ETP_FACTU_RCS.cs:54-66) : ClientsAsync le
    /// refuse « n'a pas d'adresse », comme RIG v2 à la validation (OPE_FACTU_GESTCOM.cs:980-984) ; un abrégé saisi le remplace.</summary>
    internal static ClientChoisi ClientDiversSansAdresse(string civilite, string nom)
        => new(null, Client.AbregeTempo, "D", civilite.Length == 0 ? "PM" : civilite, nom.Length == 0 ? "." : nom, null, null);

    /// <summary>Le repli de RIG v2 (Client.cs:494-502, GetClientDiversNormalise :252-298) : le client divers de mêmes civilité, nom, prénom et lignes
    /// d'adresse une fois retirés les blancs de bord, tirets, espaces, points et virgules, sans casse ni accents (collation CI_AI) -- seulement si
    /// le nom et l'adresse (ligne, localité ou code postal) ne sont pas vides ainsi normalisés. Null : aucun.</summary>
    private static async Task<ClientChoisi?> ClientDiversNormaliseAsync(GesteEnCours geste, string civilite, string nom, string? prenom, string ligne,
        string suite, string localite, string pays, string codePostal, CancellationToken ct)
    {
        if (Normalise(nom).Length == 0 || (Normalise(ligne).Length == 0 && Normalise(localite).Length == 0 && Normalise(codePostal).Length == 0)) return null;
        static string N(string colonne) =>
            $"REPLACE(REPLACE(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL({colonne}, ''))) COLLATE SQL_Latin1_General_CP1_CI_AI, '-', ''), ' ', ''), '.', ''), ',', '')";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) c.Id, RTRIM(c.Abrege), ISNULL(c.Statut, 'A') FROM fac.ClientNomme AS c JOIN fac.AdresseDeClient AS a ON a.IdClient = c.Id
            WHERE {N("c.Nom")} = @nom AND {N("c.Prenom")} = @prenom AND {N("c.Civilite")} = @civ
                  AND {N("a.LigneAdresse")} = @ligne AND {N("a.SuiteAdresse")} = @suite AND {N("a.Localite")} = @localite
                  AND {N("a.Pays")} = @pays AND {N("a.CodePostal")} = @cp
                  AND c.Type <> 'C' AND ISNULL(c.NumeroCompte, '') <> @attente
            ORDER BY c.Id
            """, ct, new SqlParameter("@nom", Normalise(nom)), new SqlParameter("@prenom", Normalise(prenom)), new SqlParameter("@civ", Normalise(civilite)),
            new SqlParameter("@ligne", Normalise(ligne)), new SqlParameter("@suite", Normalise(suite)),
            new SqlParameter("@localite", Normalise(localite)), new SqlParameter("@pays", Normalise(pays)),
            new SqlParameter("@cp", Normalise(codePostal)), new SqlParameter("@attente", Client.CompteAttente));
        return await r.ReadAsync(ct)
            ? new ClientChoisi(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1), "D", civilite, nom, prenom, null, Reactiver: r.GetString(2) == "S")
            : null;
    }

    /// <summary>Client.valeurNormalisee (Client.cs:257-263) : sans blancs de bord, tirets, espaces, points ni virgules (la casse et les
    /// accents, la collation SQL les neutralise).</summary>
    private static string Normalise(string? valeur)
        => (valeur ?? "").Trim().Replace("-", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal)
                         .Replace(".", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal);

    private static class Client
    {
        /// <summary>Client.ABREGE_TEMPO (Client.cs:26) : l'abrégé d'un client divers pas encore enregistré.</summary>
        internal const string AbregeTempo = "TEMPO";

        /// <summary>Client.NUM_COMPTE_CLIENT_ATTENTE (Client.cs:22) : le compte du client d'attente, jamais repris comme client divers.</summary>
        internal const string CompteAttente = "99999999";
    }

    // ------------------------------------------------------------ 2. LES ARTICLES DU PROCESSUS : CORRESPONDANCE, RÉCLAMATIONS ET REFUS

    /// <summary>
    /// Article.GetArticleCorrespondanceV2 (Article.cs:278-321) : le code de l'article de la période tarifaire de <paramref name="date"/>,
    /// dans le regroupement de correspondances du code (ArticleCorresp.GetArticleCorrespByCodeArticle, ArticleCorresp.cs:27-32). Sans
    /// correspondance, le code lui-même ; null quand la correspondance de la période n'a pas de code (RIG v2 saute alors l'article).
    /// </summary>
    internal static Task<string?> CorrespondanceAsync(GesteEnCours geste, string code, DateTime date, CancellationToken ct)
        => CorrespondanceAsync(geste.Base, geste.Transaction, code, date, ct);

    /// <summary>La même correspondance lue hors d'un geste (<paramref name="tx"/> null) : la liste des lettres-chèques des notifications
    /// (LecteurNotificationsLc, lot 24 du plan-0b5d53ce) chiffre chaque notification comme RIG v2 (RetournerMontantNotif).</summary>
    internal static async Task<string?> CorrespondanceAsync(SqlConnection cnx, SqlTransaction? tx, string code, DateTime date, CancellationToken ct)
    {
        if (!await LecteurArticles.TableAsync(cnx, tx, "fac.CorrespondanceArticle", ct) || !await LecteurArticles.TableAsync(cnx, tx, "fac.PeriodeTarif", ct))
            return code;
        var lignes = new List<(string? Base, string? Corresp, int Periode, DateTime? DebutPeriode)>();
        await using (var r = await LecteurArticles.Lire(cnx, tx, """
            SELECT ac.CodeArticleRemplace AS CodeArticleRemplace, ac.CodeArticle AS CodeArticle, ac.IdPeriodeTarif AS IdPeriodeTarif, p.DateDebut
            FROM fac.CorrespondanceArticle AS ac LEFT JOIN fac.PeriodeTarif AS p ON p.Id = ac.IdPeriodeTarif
            WHERE ac.Regroupement = (SELECT TOP (1) x.Regroupement FROM fac.CorrespondanceArticle AS x
                                           WHERE x.CodeArticle = @c OR x.CodeArticleRemplace = @c)
            ORDER BY ac.Id
            """, ct, new SqlParameter("@c", code)))
            while (await r.ReadAsync(ct))
                lignes.Add((r.IsDBNull(0) ? null : r.GetString(0).Trim(), r.IsDBNull(1) ? null : r.GetString(1).Trim(),
                            r.IsDBNull(2) ? 0 : Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture), r.IsDBNull(3) ? null : r.GetDateTime(3)));
        if (lignes.Count == 0) return code;

        // La période à appliquer : celle qui couvre la date (début nul : depuis toujours ; fin nulle : à ce jour), la première par début.
        int periode;
        DateTime? debut, fin;
        await using (var r = await LecteurArticles.Lire(cnx, tx, """
            SELECT TOP (1) Id, DateDebut, DateFin AS DateFin FROM fac.PeriodeTarif
            WHERE (DateDebut IS NULL OR DateDebut <= @d) AND (DateFin IS NULL OR DateFin > @d)
            ORDER BY DateDebut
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
    /// Les refus non facturés du dossier, facturés quand l'agent coche « Ajout frais refus » et marqués du numéro de la facture dans tous
    /// les cas (ETP_EXERCICES.cs:684-697) (DossierRCS.RefusNonFactures, DossierRCS.cs:1755-1758,
    /// sur RECLAMATION_REFUS_A_FACTURER du dossier, :1727-1740) : les refus (état « O ») du même processus sans numéro de facture, ET les
    /// réclamations (état « N ») faites sur une demande qui a un tel refus -- RIG v2 ne regarde ni le processus ni le numéro de facture de
    /// la réclamation, la V3 non plus. Leurs articles (ReclamationRefusAFacturerExtended.Articles, ReclamationRefusAFacturer.cs:145-196),
    /// les réclamations d'abord : 21-RCDCAREC de sa date (« le <date> »), plus en dématérialisé 902 -- ou, si la demande réclamée vient de
    /// l'INPI (Demande.IsInpi), 801 seulement quand DEMAT_EDITER_COURRIER_RECLAMATION vaut 1 -- et en lettre simple 801 ; puis les refus :
    /// 21-RCDCARET de sa date (« le <date> »), plus 804 en lettre simple ou 809 en recommandé. Le dépôt d'actes a les siens
    /// (ReclamationRefusAFacturerExtended.ArticlesDAS, ReclamationRefusAFacturer.cs:231-281 ; PROC_DAS.cs:806-817, lot 6) : 21-RCDASREJ de sa
    /// date, plus 806 en recommandé, 801 en lettre simple ou en dématérialisé (FDNC 17198) ; 21-RCDASRET de sa date, plus 806 en recommandé,
    /// 801 en lettre simple, 902 en dématérialisé. Rend les articles et les lignes qui recevront le numéro de la facture. Lu AVANT toute écriture.
    /// </summary>
    /// <param name="dateDepot">La date de dépôt d'un DBE, à laquelle ses codes prennent leur correspondance (ArticlesDasbenAsync) ; le jour sinon.</param>
    internal static async Task<(List<ArticleDemande> Articles, List<int> Lignes)> RefusNonFacturesAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite,
        string codeProcessus, CancellationToken ct, DateTime? dateDepot = null)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.RECLAMATION_REFUS_A_FACTURER", ct)) return ([], []);
        var colonne = entite.EstDossier ? "RRAFA_ID_DSRCS" : "RRAFA_ID_NINSC";
        var lues = new List<(int Id, string Etat, DateTime Date, string Mode, int Demande)>();
        await using (var r = await geste.LireAsync($"""
            SELECT x.RRAFA_ID_RRAFA, x.RRAFA_CODE_ETAT, x.RRAFA_DATE_CREATION, ISNULL(RTRIM(x.RRAFA_MODE_ENVOI), ''), x.RRAFA_ID_DMND
            FROM v2.RECLAMATION_REFUS_A_FACTURER AS x
            WHERE x.{colonne} = @e
                  AND ((x.RRAFA_CODE_ETAT = 'O' AND NULLIF(x.RRAFA_NUMERO_FACTURE, '') IS NULL AND x.RRAFA_CODE_PROSS = @p)
                       OR (x.RRAFA_CODE_ETAT = 'N' AND EXISTS (SELECT 1 FROM v2.RECLAMATION_REFUS_A_FACTURER AS y
                                                               WHERE y.{colonne} = @e AND y.RRAFA_CODE_ETAT = 'O' AND NULLIF(y.RRAFA_NUMERO_FACTURE, '') IS NULL
                                                                     AND y.RRAFA_ID_DMND = x.RRAFA_ID_DMND)))
            ORDER BY x.RRAFA_ID_RRAFA
            """, ct, new SqlParameter("@e", entite.Id), new SqlParameter("@p", codeProcessus)))
            while (await r.ReadAsync(ct))
                lues.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetDateTime(2), r.GetString(3), r.GetInt32(4)));
        var articles = codeProcessus == EcrivainDepotsBeneficiaires.CodeProcessus
            ? await ArticlesDasbenNonFacturesAsync(geste, lues, refus: true, dateDepot ?? geste.Maintenant.Date, ct)
            : await ArticlesReclamRefusAsync(geste, lues, codeProcessus == "DAS", ct);
        return (articles, [.. lues.OrderBy(l => l.Etat == "N" ? 0 : 1).Select(l => l.Id)]);
    }

    /// <summary>
    /// Les réclamations non facturées de la DEMANDE EN COURS (DossierRCS.ReclamationsNonFacturees, RigMetier\_Dossier\DossierRCS.cs:1754-1756) :
    /// les lignes de RECLAMATION_REFUS_A_FACTURER du dossier en état « N » de cette demande et de son code processus -- RIG v2 ne regarde pas
    /// leur numéro de facture, la V3 non plus. « Ajout frais réclamation » les facture (FacturationDca.GetArticlesReclamEtRefusNonFactures,
    /// RigMetier\DCA\FacturationDca.cs:456-458 ; leurs articles : ReclamationRefusAFacturerExtended.Articles, comme les réclamations des refus
    /// non facturés) ; case cochée ou non, la facture leur donne son numéro (ETP_EXERCICES.cs:693-697). Lu AVANT toute écriture.
    /// </summary>
    internal static async Task<(List<ArticleDemande> Articles, List<int> Lignes)> ReclamationsNonFactureesAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite,
        int idDemande, CancellationToken ct, DateTime? dateDepot = null)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.RECLAMATION_REFUS_A_FACTURER", ct)) return ([], []);
        var colonne = entite.EstDossier ? "RRAFA_ID_DSRCS" : "RRAFA_ID_NINSC";
        var lues = new List<(int Id, string Etat, DateTime Date, string Mode, int Demande)>();
        string code = "";
        await using (var r = await geste.LireAsync($"""
            SELECT x.RRAFA_ID_RRAFA, x.RRAFA_CODE_ETAT, x.RRAFA_DATE_CREATION, ISNULL(RTRIM(x.RRAFA_MODE_ENVOI), ''), x.RRAFA_ID_DMND, RTRIM(d.CodeFonction)
            FROM v2.RECLAMATION_REFUS_A_FACTURER AS x JOIN rcs.Demande AS d ON d.Id = x.RRAFA_ID_DMND
            WHERE x.{colonne} = @e AND x.RRAFA_CODE_ETAT = 'N' AND x.RRAFA_ID_DMND = @d AND x.RRAFA_CODE_PROSS = d.CodeFonction
            ORDER BY x.RRAFA_ID_RRAFA
            """, ct, new SqlParameter("@e", entite.Id), new SqlParameter("@d", idDemande)))
            while (await r.ReadAsync(ct))
            {
                lues.Add((r.GetInt32(0), r.GetString(1).Trim(), r.GetDateTime(2), r.GetString(3), r.GetInt32(4)));
                code = r.GetString(5);
            }
        var articles = code == EcrivainDepotsBeneficiaires.CodeProcessus
            ? await ArticlesDasbenNonFacturesAsync(geste, lues, refus: false, dateDepot ?? geste.Maintenant.Date, ct)
            : await ArticlesReclamRefusAsync(geste, lues, code == "DAS", ct);
        return (articles, [.. lues.Select(l => l.Id)]);
    }

    // fix-ok: extension, pas un correctif (lot 47 du plan-0b5d53ce, 11/12/2026) -- les frais d'un refus ou d'une reclamation des beneficiaires
    // effectifs etaient refuses au champ (« ce dépôt ne calcule pas les frais d'un refus ») et leurs refus non factures recevaient les
    // articles du DCA (21-RCDCARET, 804) au lieu de ceux du reglage DASBEN_TARIFS_REFUS.
    /// <summary>
    /// PROC_DASBEN._GetArticlesWithParametrage (RIG\DLL\Processus\PROC_DASBEN\PROC_DASBEN.cs:887-915) : les articles d'UN refus
    /// (LstArticlesRefus, réglage DASBEN_TARIFS_REFUS) ou d'UNE réclamation (LstArticlesReclam, DASBEN_TARIFS_RECLAM) des bénéficiaires
    /// effectifs -- les codes du réglage séparés par « ; » ; en recommandé, un titre (TI) prend sa variante « -LRAR » quand elle existe ; un
    /// code que la composition d'un autre contient est retiré (une fois) ; chacun à sa correspondance à la date de dépôt, quantité 1,
    /// <paramref name="commentaire"/> (« numéro désignation », _commentaireArticle). RIG_DEV (la copie de dev, lue le 11/12/2026) : 18-DASBENRET
    /// et 18-DASBENREC, que la correspondance NE MÈNE PAS au code 26 : la première ligne de fac.CorrespondanceArticle qui les nomme (5021, 5030) n'a
    /// pas de regroupement, et aucune ne mène 18-DASBENRET à 21-DASBENRET ; ils sont donc facturés tels quels, avec leur composition de 2018
    /// (18-1 et 18-9) -- comme la requête de RIG v2 (ArticleCorresp.GetArticleCorrespByCodeArticle), à confirmer sur RIG_DEV (demandé au
    /// chef). RIG v2 ne facture rien quand le réglage
    /// manque, et s'arrête sur une exception quand il est vide ou nomme un article absent (Article.GetArticle null) : la V3 le dit sur la case
    /// (<c>Motif</c>), que l'agent décoche pour saisir ses articles.
    /// </summary>
    internal static async Task<(List<ArticleDemande> Articles, string? Motif)> ArticlesDasbenAsync(GesteEnCours geste, bool refus, bool lrar,
        string? commentaire, DateTime dateDepot, CancellationToken ct)
    {
        var reglage = refus ? "DASBEN_TARIFS_REFUS" : "DASBEN_TARIFS_RECLAM";
        var quoi = refus ? "d'un refus" : "d'une réclamation";
        if (await ReglageAsync(geste, reglage, ct) is not { Length: > 0 } valeur)
            return ([], $"le greffe n'a pas les tarifs {quoi} des bénéficiaires effectifs (réglage {reglage} vide ou absent) ; décochez la case et saisissez ces articles dans « Articles ».");
        var lus = valeur.Split(';');
        var codes = lus.ToList();
        foreach (var lu in lus)
        {
            if (await ArticleParCodeAsync(geste, lu, ct) is not { } article)
                return ([], $"le réglage {reglage} nomme « {lu} », qui n'est pas un article de la base du greffe ; décochez la case et saisissez ces articles dans « Articles ».");
            var id = article.Id;
            if (article.Type == "TI" && lrar && await ArticleParCodeAsync(geste, lu + "-LRAR", ct) is { } variante)
            {
                codes[codes.FindIndex(c => c == lu)] = lu + "-LRAR";
                id = variante.Id;
            }
            foreach (var (fils, _) in await CompositionAsync(geste, id, ct))
                codes.Remove(fils);
        }
        var articles = new List<ArticleDemande>();
        foreach (var c in codes) articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, c, dateDepot, ct) ?? c, 1, commentaire));
        return (articles, null);
    }

    /// <summary>
    /// ReclamationRefusAFacturerExtended.ArticlesDASBEN (Outils\DLL\RigMetier\ActionRcs\ReclamationRefusAFacturer.cs:209-237) : les articles
    /// des réclamations puis des refus non facturés d'un DBE -- pour chaque groupe, les articles en lettre simple (ArticlesDasbenAsync) au
    /// nombre de ses lignes « LS », puis ceux en recommandé au nombre de ses lignes « LRAR », commentaire « le &lt;date&gt;, le &lt;date&gt; »
    /// (dates distinctes) ; une quantité 0 n'est pas facturée (Facture.cs:1004). Les refus non facturés prennent les tarifs d'un refus, les
    /// réclamations de la demande ceux d'une réclamation (PROC_DASBEN.cs:271-290). Un réglage manquant : aucun article, comme RIG v2.
    /// </summary>
    private static async Task<List<ArticleDemande>> ArticlesDasbenNonFacturesAsync(GesteEnCours geste,
        IReadOnlyList<(int Id, string Etat, DateTime Date, string Mode, int Demande)> lues, bool refus, DateTime dateDepot, CancellationToken ct)
    {
        var articles = new List<ArticleDemande>();
        if (lues.Count == 0) return articles;
        var (simple, _) = await ArticlesDasbenAsync(geste, refus, lrar: false, null, dateDepot, ct);
        var (recommande, _) = await ArticlesDasbenAsync(geste, refus, lrar: true, null, dateDepot, ct);
        foreach (var etat in new[] { "N", "O" })
        {
            var groupe = lues.Where(l => l.Etat == etat).ToList();
            if (groupe.Count == 0) continue;
            var commentaire = string.Join(", ", groupe.Select(l => $"le {l.Date:dd/MM/yyyy}").Distinct());
            var (ls, lr) = (groupe.Count(l => l.Mode == "LS"), groupe.Count(l => l.Mode == "LRAR"));
            if (ls > 0) articles.AddRange(simple.Select(a => a with { Quantite = ls, Commentaire = commentaire }));
            if (lr > 0) articles.AddRange(recommande.Select(a => a with { Quantite = lr, Commentaire = commentaire }));
        }
        return articles;
    }

    /// <summary>Article.GetArticle : l'article de code RIG <paramref name="code"/>, son id et son type ; null s'il n'existe pas.</summary>
    private static async Task<(int Id, string Type)?> ArticleParCodeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) Id AS Id, ISNULL(RTRIM(TypeArticle), '') FROM fac.Article WHERE CodeArticle = @c ORDER BY Id
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.GetString(1)) : null;
    }

    /// <summary>
    /// Les articles des réclamations et refus à facturer (ReclamationRefusAFacturerExtended.Articles, RigMetier\ActionRcs\ReclamationRefusAFacturer.cs:
    /// 152-207), les réclamations d'abord : 21-RCDCAREC de sa date (« le &lt;date&gt; »), plus en dématérialisé 902 -- ou, si la demande réclamée
    /// vient de l'INPI, 801 seulement quand DEMAT_EDITER_COURRIER_RECLAMATION vaut 1 -- et en lettre simple 801 ; puis les refus : 21-RCDCARET
    /// de sa date, plus 804 en lettre simple ou 809 en recommandé, SAUF si le greffe ne reporte pas les frais d'envoi d'un refus non facturé
    /// (DCA_REFUS_NON_FACTURE_SANS_FRAIS_ENVOI = 1, fiche 2694 : FacturationDca.GetArticlesRefusNonFactures, FacturationDca.cs:424-431). Le
    /// dépôt d'actes a les siens (ArticlesDAS, :238-287, lot 6).
    /// Le 26-1 que les factures DCA de RIG_DEV portent sous 26-RCDCAREC, 26-RCDCARET et 26-RCSDCA1 (26-015985, 26-018187, 26-019326,
    /// 26-019327, lues par le chef du lot 47 le 12/12/2026) : aucune ligne de RIG v2 ne le nomme ici (ni ReclamationRefusAFacturer.cs:152-207,
    /// ni FacturationDca.cs:325-415, ni PROC_DCA.cs avant juillet 2026) ; un article non nommé sous un titre ne vient que de sa composition
    /// (Facture.cs:1031-1041, que la V3 suit : ArticleDemande.TraiterCodeTitre). Or ARTICLE_COMPOSITION de RIG_DEV n'en a aucune pour ces
    /// titres, et ces mêmes factures portent le 801 à 1,30 HT quand ARTICLE n'en a aucune version au-dessus de 1,05 (copie du 04/12/2026) :
    /// elles ont été tarifées sur des tables d'articles que RIG_DEV n'a pas. La V3 ne l'ajoute donc pas en dur ; une composition saisie
    /// au tableau des articles le ferait apparaître, comme dans RIG v2.
    /// </summary>
    private static async Task<List<ArticleDemande>> ArticlesReclamRefusAsync(GesteEnCours geste,
        IReadOnlyList<(int Id, string Etat, DateTime Date, string Mode, int Demande)> lues, bool das, CancellationToken ct)
    {
        var articles = new List<ArticleDemande>();
        var reporterFraisEnvoi = das || await ReglageAsync(geste, "DCA_REFUS_NON_FACTURE_SANS_FRAIS_ENVOI", ct) != "1";
        foreach (var l in lues.Where(l => l.Etat == "N"))
        {
            var titre = das ? "21-RCDASREJ" : "21-RCDCAREC";
            articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, titre, l.Date, ct) ?? titre, 1, $"le {l.Date:dd/MM/yyyy}"));
            if (das) { if (l.Mode == "LRAR") articles.Add(new ArticleDemande("806", 1)); else if (l.Mode is "LS" or "D") articles.Add(new ArticleDemande("801", 1)); }
            else if (l.Mode == "D")
            {
                if (!await DemandeInpiAsync(geste, l.Demande, ct))
                    articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, "902", l.Date, ct) ?? "902", 1));
                else if (await ReglageAsync(geste, "DEMAT_EDITER_COURRIER_RECLAMATION", ct) == "1")
                    articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, "801", l.Date, ct) ?? "801", 1));
            }
            else if (l.Mode == "LS") articles.Add(new ArticleDemande("801", 1));
        }
        foreach (var l in lues.Where(l => l.Etat == "O"))
        {
            var titre = das ? "21-RCDASRET" : "21-RCDCARET";
            articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, titre, l.Date, ct) ?? titre, 1, $"le {l.Date:dd/MM/yyyy}"));
            if (das) { if (l.Mode == "LRAR") articles.Add(new ArticleDemande("806", 1)); else if (l.Mode == "LS") articles.Add(new ArticleDemande("801", 1)); else if (l.Mode == "D") articles.Add(new ArticleDemande("902", 1)); }
            else if (reporterFraisEnvoi && l.Mode == "LS") articles.Add(new ArticleDemande("804", 1));
            else if (reporterFraisEnvoi && l.Mode == "LRAR") articles.Add(new ArticleDemande("809", 1));
        }
        return articles;
    }

    /// <summary>Demande.IsInpi (Demande.cs:2854-2858) : la démat de la demande vient de l'INPI -- pour un DCA, sa ligne DEMAT_DCA dont
    /// l'émetteur est l'INPI (DematDCA.IsInpi, DematDCA.cs:318-324 ; 43 002 des 88 148 démat DCA de RIG_DEV le 03/12/2026). Les démat d'un
    /// DAS et d'une liasse (Demande.GetDemat, :2834-2843 : DEMAT_DAS, DEMAT_LIASSE_CFE) : au lot qui branche ces dépôts sur ce module.</summary>
    private static async Task<bool> DemandeInpiAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMAT_DCA", "DMTDCA_DEPOT_EMETTEUR", ct)) return false;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) RTRIM(DMTDCA_DEPOT_EMETTEUR) FROM v2.DEMAT_DCA WHERE DMTDCA_ID_DMND = @d ORDER BY DMTDCA_ID_DMTDCA DESC
            """, ct, new SqlParameter("@d", idDemande));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0) == "INPI";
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
    /// <param name="payeurFacture">Le tiers payeur CHOISI pour la facture (lot 30, plan-0b5d53ce) : un identifiant, 0 pour le débiteur (pas de
    /// payeur), absent pour celui de la PC (EcritureFactures.TiersPayeurPcAsync). Ne sert qu'à un client en compte.</param>
    internal static async Task<(Facturation? Facturation, int? IdClientCree, string? Refus)> EcrireAsync(GesteEnCours geste, Preparation p,
        DemandeAFacturer d, CancellationToken ct, IReadOnlyCollection<int>? tarifesRattaches = null, int? payeurFacture = null)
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
        var (facture, refus) = await EcritureFactures.FacturerDemandeAsync(geste, d.Numero, ct, payeurFacture, rangerFlux: false);
        if (facture is null) return (null, null, refus);

        // Les réclamations non facturées de la demande et les refus non facturés du dossier (RRAFA_NUMERO_FACTURE), cases cochées ou non
        // (ETP_EXERCICES.DoAfterSauveBeforeOperation, ETP_EXERCICES.cs:684-699 : ReclamationsNonFacturees puis RefusNonFactures).
        foreach (var ligne in p.FraisFactures)
            await geste.EcrireAsync("UPDATE v2.RECLAMATION_REFUS_A_FACTURER SET RRAFA_NUMERO_FACTURE = @f WHERE RRAFA_ID_RRAFA = @id", ct,
                new SqlParameter("@f", facture.Numero), new SqlParameter("@id", ligne));
        await EcrireInterlocuteurAsync(geste, p.Interlocuteur, facture.Numero, idClient, ct);
        await EcritureFactures.RangerFluxAsync(geste, facture.Numero, ct);

        var (reactive, encaissement, montant) = await ClientEtEncaissementAsync(geste, p, d, idClient, facture.Client, facture.Ttc, ct);
        return (new Facturation(facture, ecrits, encaissement, montant, p.Encaissement?.Mode, clientCree,
                                string.Join(" ", new[] { p.Client.Civilite, p.Client.Nom, p.Client.Prenom ?? "" }.Where(x => x.Length > 0)), p.Ignores)
                { Reactive = reactive, Recu = p.Recu is not null && encaissement is not null }, idClientCree, null);
    }

    /// <summary>Les références et « à l'attention de » sur la facture (FACTU_REFERENCES_CLIENT, FACTU_ALATTENTION : le moteur de facturation,
    /// RigMoteurCPP\Facturation\Facturation.cs:316), le courriel saisi sur le client (CLIEN_EMAIL, OPE_FACTU_GESTCOM.cs:1234 : « si
    /// l'adresse n'est pas vide »). Les colonnes absentes d'une base de banc sont sautées.</summary>
    private static async Task EcrireInterlocuteurAsync(GesteEnCours geste, Interlocuteur? i, string numeroFacture, int idClient, CancellationToken ct)
    {
        if (i is null) return;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.FACTURE", ct);
        if (i.References is { } references && colonnes.Contains("FACTU_REFERENCES_CLIENT"))
            await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_REFERENCES_CLIENT = @r WHERE FACTU_NUMERO_FACTURE = @f", ct,
                new SqlParameter("@r", references), new SqlParameter("@f", numeroFacture));
        if (i.Attention is { } attention && colonnes.Contains("FACTU_ALATTENTION"))
            await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_ALATTENTION = @a WHERE FACTU_NUMERO_FACTURE = @f", ct,
                new SqlParameter("@a", attention), new SqlParameter("@f", numeroFacture));
        if (i.Courriel is { } courriel)
            await geste.EcrireAsync("UPDATE fac.Client SET Courriel = @m, ModifieLe = @le WHERE Id = @c", ct,
                new SqlParameter("@m", courriel), new SqlParameter("@le", geste.Maintenant), new SqlParameter("@c", idClient));
    }

    // fix-ok: extension, pas un correctif (lot 16 du plan-0b5d53ce, 04/12/2026, objection du juge) -- le mode « Tarifer » que la mesure
    // provisoire offre (PROC_MESIN.cs:143) ; la fin d'EcrireAsync (client remis en activite, expedition, encaissement) en est extraite
    // telle quelle pour servir aux deux (ClientEtEncaissementAsync).
    /// <summary>
    /// Le mode « Tarifer » du tableau de facturation (ULTGroupRadioModeFactu « T » : Facture.isTarife, PROC_FACTURE.cs:120) : les articles
    /// préparés par <see cref="PreparerAsync"/> sont écrits dans l'affaire de la demande, au nom du client, SANS numéro de facture et sans
    /// ligne FACTURE (Facture.Sauve, Facture.cs:772-799 et :861-883 ; RIG_DEV le 04/12/2026 : D2605601076, renvoi MJUDS validé, 2 articles
    /// tarifés, aucune facture, DMND_FACTURE = 1) ; le client divers créé ou remis en activité, le client d'expédition sur la demande, et l'encaissement saisi, ventilé sur
    /// l'affaire et ce client comme pour une facture (PROC_FACTURE.cs:133-143, sans condition sur la tarification), avec son reçu.
    /// La demande est marquée facturée, tarifée comme facturée (Demande.SetFacture : <see cref="EcritureFactures.MarquerFactureeAsync"/>) ;
    /// un dépôt suivant ou le tableau de facturation reprend ces articles, qui n'ont pas de numéro de facture (Facture.cs:1198-1215).
    /// </summary>
    internal static async Task<(Tarification Tarification, int? IdClientCree)> TarifierAsync(GesteEnCours geste, Preparation p, DemandeAFacturer d,
                                                                                             CancellationToken ct)
    {
        var (idClient, clientCree) = await ClientAsync(geste, p.Client, ct);
        var ecrits = await EcrireLignesAsync(geste, p.Lignes, d.IdAffaire, d.Numero, idClient, ct);
        // Le courriel saisi devient celui du client, quel que soit le mode (OPE_FACTU_GESTCOM.cs:1234) ; sans facture, ni references ni
        // « a l'attention de » ne s'ecrivent.
        if (p.Interlocuteur is { Courriel: { } courriel })
            await geste.EcrireAsync("UPDATE fac.Client SET Courriel = @m, ModifieLe = @le WHERE Id = @c", ct,
                new SqlParameter("@m", courriel), new SqlParameter("@le", geste.Maintenant), new SqlParameter("@c", idClient));
        await EcritureFactures.MarquerFactureeAsync(geste, d.IdDemande, ct);
        var (reactive, encaissement, montant) = await ClientEtEncaissementAsync(geste, p, d, idClient, idClient, p.Ttc, ct);
        return (new Tarification(d.Numero, ecrits, p.Ttc, encaissement, montant, p.Encaissement?.Mode, clientCree, p.Client.Abrege,
                                 string.Join(" ", new[] { p.Client.Civilite, p.Client.Nom, p.Client.Prenom ?? "" }.Where(x => x.Length > 0)), p.Ignores)
                { Reactive = reactive, Recu = p.Recu is not null && encaissement is not null }, clientCree is null ? null : idClient);
    }

    /// <summary>Ce que facture et tarification écrivent de même après les articles : le client divers du siège repris en sommeil, remis en
    /// activité (Client.Sauve, Client.cs:505-506) ; le client d'expédition sur la demande ; l'encaissement, ventilé sur l'affaire et
    /// <paramref name="clientVentile"/> (le client de la facture), de <paramref name="ttc"/> si son montant est vide (son mode et son signe
    /// contrôlés avant toute écriture), et son reçu.</summary>
    private static async Task<((int Id, string Abrege)? Reactive, int? Encaissement, decimal? Montant)> ClientEtEncaissementAsync(GesteEnCours geste,
        Preparation p, DemandeAFacturer d, int idClient, int clientVentile, decimal ttc, CancellationToken ct)
    {
        (int Id, string Abrege)? reactive = null;
        if (p.Client.Reactiver && p.Client.Id is { } enSommeil)
        {
            await geste.EcrireAsync("UPDATE fac.Client SET Statut = 'A', ModifieLe = @m WHERE Id = @id", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", enSommeil));
            reactive = (enSommeil, p.Client.Abrege);
        }
        if (p.Expedition?.Id is { } expe)
            await geste.EcrireAsync("UPDATE rcs.Demande SET IdClientExpedition = @c WHERE Id = @id", ct,
                new SqlParameter("@c", expe), new SqlParameter("@id", d.IdDemande));
        if (p.Encaissement is not { } e) return (reactive, null, null);
        var montant = e.Montant ?? ttc;
        var payeur = e.Payeur is { Length: > 0 } saisi ? saisi
            : string.Join(" ", new[] { p.Client.Civilite is "PM" or "" ? "" : p.Client.Civilite, p.Client.Nom, p.Client.Prenom ?? "" }.Where(x => x.Length > 0));
        var encaissement = await EcritureEncaissements.EcrireAsync(geste, montant, geste.Maintenant.Date, payeur, e.Titre, e.Mode, e.Banque, null,
            [(d.IdAffaire, clientVentile, montant)], ct);
        // fix-ok: reprise Opus du lot 3 (lot 47 du plan-0b5d53ce, 11/12/2026) -- l'en-tete nommait NON REPRIS « l'arrivee de l'encaissement » :
        // RIG v2 cree l'encaissement du tableau de facturation avec l'arrivee de la demande (Encaissement.CreateEncaissementWithVentilation(...,
        // Processus.demande.Arrivee.ARRV_ID_ARRV_ARRIVEE, ...) : OPE_FACTU_ENCAISS.cs:470, OPE_FACTU_RCS.cs:500 ; ENCMT_ID_ARRV, Encaissement.cs:205-207).
        int? arrivee = null;
        await using (var r = await geste.LireAsync("SELECT IdArrivee AS DMND_ID_ARRV FROM rcs.Demande WHERE Id = @d", ct, new SqlParameter("@d", d.IdDemande)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) arrivee = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
        if (arrivee is { } idArrivee)
            await geste.EcrireAsync("UPDATE v2.ENCAISSEMENT SET ENCMT_ID_ARRV = @a WHERE ENCMT_ID_ENCMT = @e", ct,
                new SqlParameter("@a", idArrivee), new SqlParameter("@e", encaissement));
        if (p.Recu is { } recu) await EcrireRecuAsync(geste, recu, encaissement, idClient, payeur, d.IdDemande, ct);
        return (reactive, encaissement, montant);
    }

    /// <summary>L'adresse d'un client comme la facture la prend (EcritureFactures.cs:136 : son adresse par défaut, sinon sa première --
    /// Client.GetPremiereAdresseParDefaut) : son adresse de base quand la ligne la porte (IdAdresse, CLIAD_ID_ADRBS), et son bloc
    /// « ligne|suite|code postal localité|pays » ; null s'il n'en a aucune. Un client écrit par la V3 recopie ses lignes sans adresse de base
    /// (CreationPcV2.AjouterAdresseClientAsync).</summary>
    internal static async Task<(int? IdAdresse, string Bloc)?> AdresseClientAsync(GesteEnCours geste, int idClient, CancellationToken ct)
    {
        int? idAdresse;
        string bloc;
        await using (var r = await geste.LireAsync(RequeteAdresseClient, ct, new SqlParameter("@c", idClient)))
        {
            if (!await r.ReadAsync(ct)) return null;
            idAdresse = r.IsDBNull(0) ? null : r.GetInt32(0);
            bloc = BlocAdresseClient(r);
        }
        if (idAdresse is { } id && await EditionsEvenement.BlocAdresseAsync(geste, id, ct) is { Length: > 0 } deBase) bloc = deBase;
        return (idAdresse, bloc);
    }

    internal const string RequeteAdresseClient = """
        SELECT TOP (1) ca.IdAdresse, ca.LigneAdresse, ca.SuiteAdresse, ca.CodePostal, ca.Localite, ca.Pays
        FROM fac.AdresseDeClient AS ca WHERE ca.IdClient = @c ORDER BY ca.ParDefaut DESC, ca.Id
        """;

    internal static string BlocAdresseClient(SqlDataReader r)
    {
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        var pays = T("Pays");
        return string.Join("|", new[] { T("LigneAdresse"), T("SuiteAdresse"), $"{T("CodePostal")} {T("Localite")}".Trim(), pays is "" or "FRA" ? "" : pays }
            .Where(l => l.Length > 0));
    }

    /// <summary>
    /// Le REÇU de l'encaissement <paramref name="idEncaissement"/>, comme RIG v2 (PROC_FACTURE.cs:534-545, le tableau de facturation que le moteur
    /// ouvre à la validation ; OPE_FACTU_ENCAISS.cs:233) : l'adresse du reçu sur l'encaissement (ENCMT_RECU_ID_ADRBS), puis sa demande
    /// d'édition recu_prov « Reçu de provision » -- source ENCAISSEMENT et le GUID de l'encaissement, destinataire le payeur
    /// (ENCMT_DESIGNATION_PAYEUR) à cette adresse -- dans la file des éditions, que le service d'édition de RIG v2 produit. L'adresse retenue est
    /// celle du client facturé, relue ici (un client divers n'existe qu'après la facture) ; ENCMT_RECU_ID_ADRBS reste vide quand ni sa ligne
    /// d'adresse ni le siège n'ont d'adresse de base (un client recopié par la V3 sans elle) : le bloc de la demande d'édition porte l'adresse.
    /// NON REPRIS : le paramètre ADRESSE_POSTALE_DESTINATAIRE (DMNED_PARAMETRE_GENERATION, que le service fabrique s'il manque, EditionsRcsV2).
    /// </summary>
    private static async Task EcrireRecuAsync(GesteEnCours geste, RecuPrevu recu, int idEncaissement, int idClient, string payeur, int idDemande,
                                              CancellationToken ct)
    {
        var adresse = await AdresseClientAsync(geste, idClient, ct);
        var idAdresse = adresse?.IdAdresse ?? recu.IdAdresseSiege;
        var bloc = adresse?.Bloc ?? (idAdresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "");
        if (idAdresse is { } adrbs && await DemandeClotureeV2.ColonneAsync(geste, "v2.ENCAISSEMENT", "ENCMT_RECU_ID_ADRBS", ct))
            await geste.EcrireAsync("UPDATE v2.ENCAISSEMENT SET ENCMT_RECU_ID_ADRBS = @a WHERE ENCMT_ID_ENCMT = @id", ct,
                new SqlParameter("@a", adrbs), new SqlParameter("@id", idEncaissement));
        string? guid;
        await using (var r = await geste.LireAsync("SELECT ENCMT_GUID FROM v2.ENCAISSEMENT WHERE ENCMT_ID_ENCMT = @id", ct, new SqlParameter("@id", idEncaissement)))
            guid = await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToString(r[0], CultureInfo.InvariantCulture) : null;
        var destinataire = new EditionsRcsV2.Destinataire(idClient, payeur, null, idAdresse, bloc, false);
        await EditionsRcsV2.EcrireAsync(geste, null,
            [new EditionsRcsV2.EditionPrevue(ChampRecu, ParametreRecu, idDemande, EditionsRcsV2.TypeEdition.Immediat, null, destinataire)
             { LibelleDocument = LibelleRecu, Source = new EditionsRcsV2.SourceEdition("ENCAISSEMENT", guid) }],
            recu.Parametres, "", ct);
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
    private static async Task<LigneTarifee> TarifierAsync(GesteEnCours geste, ArticleDemande a, string code, ArticlesTarifaires.ArticleLu article,
        CancellationToken ct)
    {
        // Le taux : celui de l'article (Article.Taux_TVA) ; un article sans prix HT (titre, taxes INPI et BODACC) est enregistré à 0 par le
        // tableau de facturation (ArticlesDataGridView.cs:513-517 et :725, la cellule « Tx TVA » relue) -- mesuré dans RIG_DEV le
        // 03/12/2026 : 35 575 des 36 073 articles à prix nul des DCA, DAS et DBE depuis 2025 portent 0 (facture 26-022773 : 26-DCA, 821, 835).
        // fix-ok: mesuré au banc (PROC_DCA.gestes bloc 12, chaîne des articles de 26-022773) -- sans cette règle, 26-DCA, 821 et 835 sortaient
        // à 20 % ; et le message nomme le client divers CRÉÉ par son nom, pas par son abrégé (« DI » + identifiant de la base, qui varie).
        // Une taxe facturée sans prix (ArticleDemande.SansPrix) : son prix HT et son taux à 0, ses charges seules au TTC.
        var prix = a.SansPrix ? 0 : article.PrixUnitaire;
        var bodacc = (decimal)await ArticlesTarifaires.ChargeAsync(geste, article.Id, "BO", ct) * a.Quantite;
        var inpi = (decimal)await ArticlesTarifaires.ChargeAsync(geste, article.Id, "IN", ct) * a.Quantite;
        var autre = a.Debours ?? (decimal)await ArticlesTarifaires.ChargeAsync(geste, article.Id, "DE", ct) * a.Quantite;
        // Une facture faite a la main garde le taux d'un article a prix nul sans charge ni debours. Avec des debours, 0 : 556 lignes sur 556 dans RIG_DEV depuis 2025 (01/01/2027) ;
        // les 20 % sont ceux des factures groupees du compte.
        var garde = a.TauxGarde || (a.TableauFacture && article.Type != "TI" && bodacc == 0 && inpi == 0 && autre == 0);
        var taux = prix == 0 && !garde ? 0 : await ArticlesTarifaires.TauxTvaAsync(geste, article.Id, ct);
        var ttc = decimal.Round(prix * a.Quantite * (decimal)(1 + taux / 100), 2, MidpointRounding.ToEven) + bodacc + inpi + autre;
        return new LigneTarifee(code, a.Quantite, a.Commentaire, a.NumDemande, article.Type, await LibelleAsync(geste, article.Id, ct),
                                prix, taux, bodacc, inpi, autre, ttc) { DeboursLibre = a.Debours is not null };
    }

    /// <summary>AdresseBase.Toque (AdresseBase.cs:885-908) de l'adresse par défaut du client : une boîte au greffe, une case, une toque ou
    /// une boîte ordre (type spécial B, C, T, O), ou une valeur spéciale.</summary>
    private static async Task<bool> BoiteAuGreffeAsync(GesteEnCours geste, int? idClient, int? idAdresseSiege, CancellationToken ct)
    {
        const string boite = "CONVERT(bit, CASE WHEN ISNULL(a.TypeSpecial, '') IN ('B', 'C', 'T', 'O') OR LEN(ISNULL(a.ValeurSpecial, '')) > 0 THEN 1 ELSE 0 END)";
        await using var r = idClient is { } c
            ? await geste.LireAsync($"""
                SELECT TOP (1) {boite} FROM fac.AdresseDeClient AS ca JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse
                WHERE ca.IdClient = @c ORDER BY ca.ParDefaut DESC, ca.Id
                """, ct, new SqlParameter("@c", c))
            : await geste.LireAsync($"SELECT {boite} FROM rcs.Adresse AS a WHERE a.Id = @a", ct, new SqlParameter("@a", idAdresseSiege ?? 0));
        return await r.ReadAsync(ct) && r.GetBoolean(0);
    }

    private static async Task<string> LibelleAsync(GesteEnCours geste, int idArticle, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(Libelle, '') FROM fac.Article WHERE Id = @id", ct, new SqlParameter("@id", idArticle));
        return await r.ReadAsync(ct) ? r.GetString(0) : "";
    }

    /// <summary>Les colonnes facultatives d'ARTICLE_UTILISE que la base porte (toutes dans RIG_DEV ; les tables des bancs en ont moins).</summary>
    private static Task<HashSet<string>> ColonnesAsync(GesteEnCours geste, CancellationToken ct) => geste.ColonnesAsync("v2.ARTICLE_UTILISE", ct);

    // ------------------------------------------------------------ 4. LA FACTURE D'UNE INSTANCE (plan-0b5d53ce, lot 5, 03/12/2026)
    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- la facture d'une injonction et celle du depot qui la
    // regularise etaient refusees ou non ecrites (le message qu'InjonctionsIsurv.Message posait avant ce lot ; EcrivainComptesAnnuels, controle 5) :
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
            SELECT NumeroRole AS INSTN_NUM_ROLE, NumeroSource AS INSTN_NUMERO_SOURCE, NatureAffaire AS INSTN_NATURE_AFFAIRE, NatureParticuliere AS INSTN_NAT_AFF_PART, TypeActeProcedure AS INSTN_CODE_ACTE_PROCE FROM pcol.Instance WHERE Id = @i
            """, ct, new SqlParameter("@i", idInstance)))
            if (await r.ReadAsync(ct))
            {
                string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
                inst = new EditionsEvenementV2.Instance(idInstance, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), Texte("INSTN_NUMERO_SOURCE"),
                    Texte("INSTN_NATURE_AFFAIRE"), Texte("INSTN_NAT_AFF_PART"), Texte("INSTN_CODE_ACTE_PROCE"));
            }
        if (inst is null) return (null, $"L'instance {idInstance} n'existe pas dans la base du greffe.");
        return await ArticlesEvenementAsync(geste, inst, codeEve, dateApplication, commentaire, ct, () => FaitsInstanceAsync(geste, idInstance, ct), n => NombreArticlesAsync(geste, idInstance, n, ct));
    }

    /// <summary>Les memes articles pour une instance PAS ENCORE ECRITE (l'enrolement recu d'un avocat, « Verifier » : AcceptationEnrolement) : sans procedure collective ni
    /// calendrier, ses parties donnees par leur qualite et leur designation.</summary>
    internal static Task<(List<ArticleDemande>? Articles, string? Refus)> ArticlesEvenementPrevuAsync(GesteEnCours geste, EditionsEvenementV2.Instance inst, IReadOnlyCollection<(string Qualite, string Designation)> parties,
        string codeEve, string? commentaire, CancellationToken ct)
        => ArticlesEvenementAsync(geste, inst, codeEve, null, commentaire, ct, () => Task.FromResult(new FaitsInstance(false, false, parties.Count > 2)), n => Task.FromResult(NombreArticles(n, q => parties.Where(p => p.Qualite == q).Distinct().Count())));

    private static async Task<(List<ArticleDemande>? Articles, string? Refus)> ArticlesEvenementAsync(GesteEnCours geste, EditionsEvenementV2.Instance inst, string codeEve, DateTime? dateApplication, string? commentaire,
        CancellationToken ct, Func<Task<FaitsInstance>> lireFaits, Func<string, Task<(int? Nombre, string? Refus)>> compter)
    {
        var ceps = new List<(string Article, string Nombre, string Condition)>();
        await using (var r = await geste.LireAsync("""
            SELECT CodeArticle AS CodeArticle, ISNULL(Nombre, '1') AS Nombre, ISNULL(Condition, '') AS Condition
            FROM fac.ArticleParEvenement WHERE TypeEvenement = @c AND Famille = 'I' ORDER BY Ordre, Id
            """, ct, new SqlParameter("@c", codeEve)))
            while (await r.ReadAsync(ct)) ceps.Add((FormeLigne.Texte(r, "CodeArticle"), FormeLigne.Texte(r, "Nombre"), FormeLigne.Texte(r, "Condition")));
        var articles = new List<ArticleDemande>();
        FaitsInstance? faits = null;
        foreach (var (codeArticle, nombre, condition) in ceps)
        {
            // HF, CP et 2P (AnalyseCondition, EvenementProcedure.cs:3844-3854) se lisent sur l'instance ; le reste, par EditionsEvenementV2.
            var (propres, reste) = TermesInstance(condition);
            if (propres.Count > 0) faits ??= await lireFaits();
            if (EditionsEvenementV2.Condition(reste, inst) is not { } remplie)
                return (null, $"La condition « {condition.Trim()} » de l'article {codeArticle} de l'événement {codeEve} n'est pas lue par la V3 : rien n'est enregistré.");
            if (!remplie || !propres.All(t => (t.Signe == '+') == faits!.Vrai(t.Code))) continue;
            var code = dateApplication is { } date ? await CorrespondanceAsync(geste, codeArticle, date, ct) : codeArticle;
            if (code is null || await ArticlesTarifaires.ArticleAsync(geste, code, ct) is null) continue;
            var (quantite, refusNombre) = await compter(nombre);
            if (quantite is null)
                return (null, $"Le nombre « {nombre} » de l'article {codeArticle} de l'événement {codeEve} {refusNombre} : rien n'est enregistré.");
            articles.Add(new ArticleDemande(code, quantite.Value));
        }
        if (articles.Count > 0 && commentaire is not null) articles[0] = articles[0] with { Commentaire = commentaire };
        return (articles, null);
    }

    // fix-ok: extension, pas un correctif (lot 60 du plan-0b5d53ce, 14/12/2026) -- cause lue dans RIG v2 : AnalyseCondition lit HF, CP et 2P
    // (EvenementProcedure.cs:3844-3854) ; EditionsEvenementV2.Condition ne les lit pas, et un evenement ajoute a une instance (NGF, NGR, RINT,
    // 4CADM... de CEP_ARTICLE « I ») etait refuse « condition non lue ».
    /// <summary>Les termes HF, CP et 2P d'une condition d'article (AnalyseCondition, EvenementProcedure.cs:3844-3854), et le reste de la
    /// condition, a lire par EditionsEvenementV2.Condition. Le decoupage est celui de RIG v2 (« + » et « - » deviennent « ;+ » et « ;- »).</summary>
    private static (List<(char Signe, string Code)> Propres, string Reste) TermesInstance(string condition)
    {
        var propres = new List<(char, string)>();
        var reste = new System.Text.StringBuilder();
        foreach (var morceau in condition.Replace("+", ";+", StringComparison.Ordinal).Replace("-", ";-", StringComparison.Ordinal)
                                         .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (morceau.Length == 3 && morceau[0] is '+' or '-' && morceau[1..].ToUpperInvariant() is "HF" or "CP" or "2P")
                propres.Add((morceau[0], morceau[1..].ToUpperInvariant()));
            else reste.Append(morceau);
        }
        return (propres, reste.ToString());
    }

    /// <summary>Ce que HF, CP et 2P lisent d'une instance : HF, sa procedure collective n'est pas au forfait (HF(), :4006-4012) ; CP, son
    /// calendrier de procedure existe (instance.calendrier, Instance.cs:2638-2646) ; 2P, elle a plus de deux parties (is2P, :4013-4019).</summary>
    private sealed record FaitsInstance(bool HorsForfait, bool Calendrier, bool PlusDeDeuxParties)
    {
        public bool Vrai(string code) => code switch { "HF" => HorsForfait, "CP" => Calendrier, _ => PlusDeDeuxParties };
    }

    private static async Task<FaitsInstance> FaitsInstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var col = await EditionsV2.ColonnesAsync(geste, "pcol.Instance", ct);
        var horsForfait = col.Contains("IdProcedure") && await RelancesRsurv.Scalaire(geste, """
            SELECT COUNT(*) FROM pcol.Instance AS i JOIN pcol.ProcedureCollective AS p ON p.Id = i.IdProcedure
            WHERE i.Id = @i AND ISNULL(p.EstAuForfait, 0) = 0
            """, ct, new SqlParameter("@i", idInstance)) is int h && h > 0;
        var calendrier = col.Contains("Calendrier") && await DemandeClotureeV2.TableAsync(geste, "ref.Calendrier", ct)
            && await RelancesRsurv.Scalaire(geste, """
            SELECT COUNT(*) FROM pcol.Instance AS i JOIN ref.Calendrier AS c ON c.Code = i.Calendrier WHERE i.Id = @i
            """, ct, new SqlParameter("@i", idInstance)) is int k && k > 0;
        var parties = await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM pcol.Partie WHERE IdInstance = @i", ct, new SqlParameter("@i", idInstance)) is int n ? n : 0;
        return new FaitsInstance(horsForfait, calendrier, parties > 2);
    }

    /// <summary>GetNombreArticles (EvenementProcedure.cs:2496-2580) : « + » et « - » deviennent « ;+ » et « ;- », chaque morceau est un nombre
    /// signe, ou une qualite de partie (D, F, I : les destinataires PART_x, une partie par nom et adresse) ; jamais moins de zero.</summary>
    private static async Task<(int? Nombre, string? Refus)> NombreArticlesAsync(GesteEnCours geste, int idInstance, string nombre, CancellationToken ct)
    {
        var parQualite = new Dictionary<string, int>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync("""
            SELECT QualitePartie, COUNT(*) FROM (SELECT DISTINCT QualitePartie, ISNULL(Denomination, '') AS D, ISNULL(IdAdresse, 0) AS A FROM pcol.PartieNommee
                                                     WHERE IdInstance = @i AND QualitePartie IN ('D', 'F', 'I')) AS x GROUP BY QualitePartie
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct)) parQualite[r.GetString(0).Trim()] = r.GetInt32(1);
        var creances = nombre.Contains("CR25", StringComparison.Ordinal) ? await NombreCreancesAsync(geste, idInstance, ct) : 0;
        return NombreArticles(nombre, q => parQualite.GetValueOrDefault(q), creances);
    }

    /// <summary>Les creances de la procedure collective liee a l'instance (EvenementProcedure._GetNombreCreances, #2301, RIG v2 2026.6 :
    /// CHFPC_NB_CREANCES) ; 0 sans procedure ou sans chiffres.</summary>
    internal static async Task<int> NombreCreancesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) ISNULL(c.NombreCreances, 0) FROM pcol.Instance AS i JOIN pcol.ChiffresProcedure AS c ON c.IdProcedure = i.IdProcedure WHERE i.Id = @i
            """, ct, new SqlParameter("@i", idInstance)) is int n ? n : 0;

    /// <summary>Ce que « CR25 » ajoute au nombre d'un article : les creances au-dela de 25, dix au plus ; le signe du terme est ignore.</summary>
    internal static int ArticlesCr25(int creances) => creances <= 25 ? 0 : Math.Min(creances - 25, 10);

    private static (int? Nombre, string? Refus) NombreArticles(string nombre, Func<string, int> parties, int creances = 0)
    {
        var total = 0;
        foreach (var morceau in nombre.Replace("+", ";+", StringComparison.Ordinal).Replace("-", ";-", StringComparison.Ordinal)
                                      .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var signe = morceau[0] == '-' ? -1 : 1;
            var valeur = morceau[0] is '+' or '-' ? morceau[1..] : morceau;
            if (int.TryParse(valeur, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) { total += signe * n; continue; }
            if (valeur == "CR25") { total += ArticlesCr25(creances); continue; }
            if (valeur is not ("D" or "F" or "I")) return (null, $"nomme « {valeur} », un destinataire que la V3 ne compte pas pour une instance");
            total += signe * parties(valeur);
        }
        return (Math.Max(0, total), null);
    }

    /// <summary>
    /// Client.CreateClientInstance (RigMetier Facture\Client.cs:806-900) : les parties DEMANDERESSES, puis DEFENDERESSES, puis INTERVENANTES,
    /// par numero d'ordre, qui ont un nom : leur avocat postulant puis plaidant s'il a une adresse (son client, sinon un client divers a son
    /// nom), sinon la partie si elle a une adresse -- son client (ses courriel, telephone, SIREN et naissance recopies, :856-863), sinon un
    /// client divers au nom de son dossier, de son non-inscrit ou de son entreprise (la designation sans civilite ; « la société » ote,
    /// :888-890), a son adresse. Rend le client et « cree » (clientCreated : un client divers a creer ou repris par Client.Sauve), null sans
    /// partie qui convienne. Avec <paramref name="recopier"/> faux, rien n'est ecrit (un controle avant la premiere ecriture du geste) :
    /// l'appelant la rappelle apres, pour recopier la partie dans son client comme RIG v2 (lot 16 du plan-0b5d53ce, 04/12/2026).
    /// </summary>
    internal static async Task<(ClientChoisi? Client, bool Cree)> ClientInstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct,
                                                                                      bool recopier = true)
    {
        var parties = new List<(int Id, string Qualif, int? Postulant, int? Plaidant, int? Adresse, int? Client, int? Dossier, int? NonInscrit, int? Entreprise,
                                string Civilite, string Designation, string? Courriel, string? Telephone, string? Siren, DateTime? Naissance)>();
        await using (var r = await geste.LireAsync("""
            SELECT Id, ISNULL(QualitePartie, '') AS Q, IdPostulant, IdPlaidant, IdAdresse, IdClient, IdDossierRcs,
                   NumeroNonInscrit, IdEntreprise, ISNULL(Civilite, '') AS Civ, ISNULL(Denomination, '') AS Designation, Courriel,
                   Telephone, Siren, DateNaissance
            FROM pcol.PartieNommee WHERE IdInstance = @i ORDER BY Ordre, Id
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct))
            {
                int? Id(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
                parties.Add((r.GetInt32(0), FormeLigne.Texte(r, "Q"), Id("IdPostulant"), Id("IdPlaidant"), Id("IdAdresse"), Id("IdClient"),
                             Id("IdDossierRcs"), Id("NumeroNonInscrit"), Id("IdEntreprise"), FormeLigne.Texte(r, "Civ"), FormeLigne.Texte(r, "Designation"),
                             Texte("Courriel"), Texte("Telephone"), Texte("Siren"), FormeLigne.DateDe(r, "DateNaissance")));
            }
        foreach (var qualite in new[] { "D", "F", "I" })
            foreach (var partie in parties.Where(x => x.Qualif.StartsWith(qualite, StringComparison.Ordinal) && x.Designation.Length > 0))
            {
                foreach (var mandataire in new[] { partie.Postulant, partie.Plaidant })
                    if (mandataire is { } m && await MandataireAsync(geste, m, ct) is { } avocat) return avocat;
                if (partie.Adresse is not { } adresse) continue;
                if (partie.Client is { } existant)
                {
                    // fix-ok: objection du juge (lot 16 du plan-0b5d53ce, 04/12/2026), mesuree -- cette recopie est une ecriture : appelee
                    // par les controles du renvoi facture, elle arretait un « Vérifier » avant le controle des tarifs (PROC_RETAUD.gestes,
                    // blocs 34c et 34d rouges avant le changement). D'ou « recopier », et le controle des tarifs partage avec la facture
                    // (MotifFactureInstanceAsync, LignesInstanceAsync : les lignes de FacturerInstanceAsync, extraites telles quelles).
                    if (recopier)
                        await ClientsFac.ChangerAsync(geste, existant, new Dictionary<string, object?>
                        {
                            ["Email"] = partie.Courriel, ["Telephone"] = partie.Telephone, ["Siren"] = partie.Siren, ["DateNaissance"] = partie.Naissance, ["DateDerniereModification"] = geste.Maintenant,
                        }, ct);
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
    internal static async Task<(ClientChoisi Client, bool Cree)?> MandataireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        int? adresse, client;
        string civilite, nom;
        await using (var r = await geste.LireAsync("""
            SELECT IdAdresse, IdClient, ISNULL(Civilite, '') AS Civ, ISNULL(Denomination, '') AS Nom FROM pcol.AvocatNomme WHERE Id = @id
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

    /// <summary>L'avocat au nom de qui la facture de son client est editee.</summary>
    internal sealed record AvocatFacture(string Nom, string? NumeroSource, int? IdAdresse, string? Courriel);

    /// <summary>Le mandataire <paramref name="id"/> si <paramref name="client"/> est le sien (son compte, ou le client divers a son nom) ; null sinon : l'agent a choisi un autre
    /// client, et l'edition va a ce client (OPE_FACTU_GESTCOM.cs:1448-1500 ; mesure RIG_DEV sur les 105 factures d'enrolement depuis 2025 : 100 a l'avocat, 5 au client).</summary>
    internal static async Task<AvocatFacture?> AvocatFactureAsync(GesteEnCours geste, int id, ClientChoisi client, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(Denomination, '') AS Nom, NumeroSource, IdAdresse, IdClient, RTRIM(Courriel) AS Courriel FROM pcol.AvocatNomme WHERE Id = @id", ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        int? Entier(int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);
        var nom = FormeLigne.Texte(r, "Nom").Trim();
        var leSien = client.Id is { } c && Entier(3) == c || client.Type != "C" && nom.Equals(client.Nom.Trim(), StringComparison.OrdinalIgnoreCase);
        return leSien ? new AvocatFacture(nom, r.IsDBNull(1) || FormeLigne.Texte(r, "NumeroSource").Length == 0 ? null : FormeLigne.Texte(r, "NumeroSource"), Entier(2), FormeLigne.Texte(r, "Courriel")) : null;
    }

    /// <summary>La civilite et la designation sans civilite du dossier, du non-inscrit ou de l'entreprise d'une partie (DossierRCS.
    /// DesignationSansCivilite, NonInscrit, Entreprise.NomEntreprise) : la denomination d'une personne morale, le nom d'usage (sinon le
    /// patronyme) et le prenom d'une personne physique ; null sans aucun des trois.</summary>
    internal static async Task<(string Civilite, string Nom)?> NomEntrepriseAsync(GesteEnCours geste, int? dossier, int? nonInscrit, int? entreprise,
        CancellationToken ct)
    {
        var condition = dossier is not null ? "e.Id = (SELECT d.IdIdentite FROM rcs.Dossier AS d WHERE d.Id = @x)"
            : nonInscrit is not null ? "e.Id = (SELECT n.IdIdentite FROM rcs.NonInscrit AS n WHERE n.Id = @x)"
            : entreprise is not null ? "e.Id = @x" : null;
        if (condition is null) return null;
        await using var r = await geste.LireAsync($"""
            SELECT ISNULL(RTRIM(e.Civilite), '') AS Civ, RTRIM(e.Denomination) AS Denomination, RTRIM(e.Patronyme) AS Patronyme, RTRIM(e.NomUsage) AS NomUsage,
                   RTRIM(e.Prenom) AS Prenom
            FROM rcs.Identite AS e WHERE {condition}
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
        var (lignes, ignores, motif) = await LignesInstanceAsync(geste, articles, client, dateReference, ct);
        if (motif is not null) return (null, null, motif);
        var (idClient, clientCree) = await ClientAsync(geste, client, ct);
        await geste.EcrireAsync("UPDATE rcs.Demande SET IdAffaire = @a WHERE Id = @id", ct,
            new SqlParameter("@a", idAffaire), new SqlParameter("@id", d.IdDemande));
        var ecrits = await EcrireLignesAsync(geste, lignes, idAffaire, d.Numero, idClient, ct);
        EcritureFactures.FactureEcrite? facture = null;
        if (!tarifer)
        {
            var (ecrite, refus) = await EcritureFactures.FacturerDemandeAsync(geste, d.Numero, ct);
            if (ecrite is null) return (null, null, refus);
            facture = ecrite;
            // FACTU_REFERENCES_CLIENT (100), FACTU_COMMENTAIRE (255), FACTU_ALATTENTION (100) de RIG_DEV ; une base de banc peut ne pas les porter.
            // Une valeur vide s'ecrit NULL, jamais '' : mesure RIG_DEV (22/12/2026, lecture seule), factures des demandes validees depuis 2025
            // (DCADEMAT 22 122, DCA 9 227, OPE 3 795, MJUD 2 305, GCONV 484, MJUDS 7) : AUCUNE chaine vide dans les trois colonnes ;
            // « a l'attention de » NULL partout, commentaire NULL partout sauf GCONV (rempli), references NULL quand absentes (DCA 9 227,
            // DCADEMAT 7 655, MJUD 23, MJUDS 3, OPE 3). Vaut pour les 7 appelants (lot 6 du plan-2e5c5f29).
            static object Valeur(string s, int n) => s.Length == 0 ? DBNull.Value : s.Length <= n ? s : s[..n];
            foreach (var (colonne, valeur) in new[] { ("FACTU_REFERENCES_CLIENT", Valeur(referencesClient, 100)), ("FACTU_COMMENTAIRE", Valeur(commentaire, 255)),
                                                      ("FACTU_ALATTENTION", DBNull.Value) })
                if (await DemandeClotureeV2.ColonneAsync(geste, "v2.FACTURE", colonne, ct))
                    await geste.EcrireAsync($"UPDATE v2.FACTURE SET {colonne} = @v WHERE FACTU_NUMERO_FACTURE = @n", ct,
                        new SqlParameter("@v", valeur), new SqlParameter("@n", ecrite.Numero));
        }
        // demande.SetFacture(fact) (Facture.cs:190) : tarifée aussi (la facture numérotée l'a fait, FacturerDemandeAsync).
        else await EcritureFactures.MarquerFactureeAsync(geste, d.IdDemande, ct);
        var nomClient = string.Join(" ", new[] { client.Civilite is "PM" or "" ? "" : client.Civilite, client.Nom, client.Prenom ?? "" }.Where(x => x.Length > 0));
        return (new FactureInstance(ecrits, facture, clientCree, clientCree is null && client.Abrege.Length > 0 ? $"le client {client.Abrege}" : nomClient, ignores),
                clientCree is null ? null : idClient, null);
    }

    /// <summary>Le commentaire de facturation d'une instance (Instance.CommentaireFacturation, Instance.cs:380-387) : « role nom courant », ou le
    /// role colle au nom courant vide de RIG v2 quand l'instance n'a pas de partie.</summary>
    internal static string CommentaireInstance(string role, string nomCourant)
        => nomCourant.Trim().Length == 0 || nomCourant.Contains("Aucune partie saisie", StringComparison.Ordinal)
            ? role + SauvegardeInstanceV2.NomCourantVide : $"{role} {nomCourant}".Trim();

    /// <summary>Le reglage de l'edition de la facture d'une demande facturee hors depot (GenererEditionFacture).</summary>
    internal const string ReglageFactureDemande = "LOT2_FACTURE";

    /// <summary>
    /// L'edition « Facture » de la facture d'une demande sur une instance (GenererEditionFacture, Rig_Etape_Facture\OPE_FACTU_GESTCOM.cs:1555-1577,
    /// appelee :1546-1548 en mode « Facturer ») : le reglage <see cref="ReglageFactureDemande"/>, RIG_LOT_UN, « Facture », source INSTANCE (son
    /// numero source), libelle source = le nom de la demande, imprimee, destinataire le client facture (ENTITE : son id, ses nom et prenom, son
    /// adresse), numeros « role repertoire ». Mesure RIG_DEV (22/12/2026) sur les MJUD facturees depuis 2025 : FACT_3_IMP sur 24 des 24 factures
    /// hors JROP (JRREF 11, JRPC 7, JRCT 3, JRJC 2, JRIP 1), sur 650 des 681 JROP depuis 12/2025 (OrdonnancesPresidentV2, constat (b)). Sert au
    /// geste par lot des ordonnances (OrdonnancesPresidentV2) et a la fiche « Modifier une instance » (EcrivainInstanceJudiciaire). Rend son
    /// compte rendu ; sans le reglage dans la base du greffe, aucune edition, comme RIG v2. Toujours groupable (2 251 editions sur 2 251 depuis 2025, quel que soit le
    /// reglage). <paramref name="nomSource"/> : le nom courant de l'instance, quand la demande porte un autre nom (l'enrolement recu d'un avocat, lot 29 du plan-9ec7f16d) ;
    /// <paramref name="avocat"/> : l'avocat de qui le client est facture, a qui l'edition est alors adressee (meme lot).
    /// </summary>
    internal static async Task<string> EditionFactureInstanceAsync(GesteEnCours geste, int idInstance, int idDemande, string numeroDemande,
        string numeroFacture, int? idClient, ClientChoisi client, CancellationToken ct, string? nomSource = null, bool imprimer = true, bool aUnePartie = false,
        AvocatFacture? avocat = null)
    {
        if (await EditionsEvenementV2.ReglageEditionAsync(geste, ReglageFactureDemande, ct) is not { } reglage || idClient is not { } id)
            return $"sans édition de la facture (réglage {ReglageFactureDemande} absent de la base du greffe, comme RIG v2 qui n'en crée pas)";
        // « role repertoire », meme quand la demande porte en plus le numero de la procedure (MPC ; RIG_DEV, demandes 6817694 et 6815233).
        string nomDemande = "", numeros = await RelancesRsurv.Scalaire(geste, "SELECT NumeroRole AS INSTN_NUM_ROLE FROM pcol.Instance WHERE Id = @i", ct, new SqlParameter("@i", idInstance)) is string role
            ? await EditionsEvenement.RoleEtRepertoireAsync(geste, idInstance, role.Trim(), ct) : "";
        string? numeroSource = null;
        await using (var r = await geste.LireAsync("""
            SELECT d.Nom AS DMND_NOM, (SELECT i.NumeroSource FROM pcol.Instance AS i WHERE i.Id = @i) AS NumeroSource
            FROM rcs.Demande AS d WHERE d.Id = @d
            """, ct, new SqlParameter("@d", idDemande), new SqlParameter("@i", idInstance)))
            if (await r.ReadAsync(ct))
                (nomDemande, numeroSource) = (FormeLigne.Texte(r, "DMND_NOM"), FormeLigne.Texte(r, "NumeroSource") is { Length: > 0 } s ? s : null);
        var designation = avocat?.Nom ?? string.Join(" ", new[] { client.Nom, client.Prenom ?? "" }.Select(x => x.Trim()).Where(x => x.Length > 0));
        var adresse = avocat is null ? (await AdresseClientAsync(geste, id, ct))?.Bloc : avocat.IdAdresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : null;
        // Le client divers d'une partie : l'edition va a la PARTIE de la liste de l'instance, son code et son numero (OPE_FACTU_JUD.cs:466-477, « Vérifier si une entite identique n'est pas déjà
        // présente ») -- en MPC, ou l'agent choisit la partie : 126 factures sur 160 dans RIG_DEV depuis 2025 ; en MJUD il choisit son client, 1 586 sur 1 588.
        var partie = aUnePartie && client.Type != "C"
            ? (await EditionsEvenementV2.ListeAsync(geste, new EditionsEvenementV2.Instance(idInstance, "", null, null, null, null), new EditionsEvenementV2.Acteurs(true), ct))
                .FirstOrDefault(d => d.Code.StartsWith("PART_", StringComparison.Ordinal) && d.Libelle.Trim().Equals(designation, StringComparison.OrdinalIgnoreCase)) : null;
        // Son courriel : celui de l'avocat (OPE_FACTU_GESTCOM.cs, MNDTR_ADRESSE_MAIL), de la partie, sinon celui du client (ClientAFacturer.EMAIL, OPE_FACTU_JUD.cs:426-441 ; RIG_DEV : 240 factures d'instance).
        var courriel = avocat is not null ? avocat.Courriel : partie is not null ? partie.Email : (await EditionsV2.ColonnesAsync(geste, "fac.ClientNomme", ct)).Contains("Email")
            ? await RelancesRsurv.Scalaire(geste, "SELECT RTRIM(Email) FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", id)) as string : null;
        var e = new EditionsEvenementV2.Edition
        {
            Parametres = new SortedDictionary<string, string>(reglage.Parametres, StringComparer.Ordinal), TypeGeneration = "RIG_LOT_UN",
            LibelleImpose = "Facture", Impression = imprimer, SansListeDestinataires = true, LibelleSource = nomSource ?? nomDemande,
        };
        e.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;
        e.Colonnes["DMNED_CODE_ENTITE_SOURCE"] = "INSTANCE";
        e.Colonnes["DMNED_VALEUR_ID_SOURCE"] = numeroSource;
        e.Colonnes["DMNED_IMPRESSION"] = imprimer;
        e.Colonnes["DMNED_TYPE_DESTINATAIRE"] = "ENTITE";
        e.Colonnes["DMNED_CODE_ENTITE_DESTINATAIRE"] = partie?.Code;
        e.Colonnes["DMNED_VALEUR_ID_DESTINATAIRE"] = avocat is not null ? avocat.NumeroSource : partie?.Valeur ?? id.ToString(CultureInfo.InvariantCulture);
        e.Colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = designation;
        e.Colonnes["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = adresse is { Length: > 0 } bloc ? bloc : null;
        e.Colonnes["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = courriel is { Length: > 0 } ? courriel : null;
        e.Colonnes["DMNED_LES_NUMEROS"] = numeros.Length > 0 ? numeros : null;
        e.Colonnes["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string>
        {
            ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(geste, ReglageFactureDemande, ct), ["NUM_DEMANDE"] = numeroDemande,
        });
        await EditionsEvenementV2.DeposerAsync(geste, idDemande, e, ct);
        return $"édition « Facture » de la facture n°{numeroFacture} à {designation} dans la file des éditions";
    }

    /// <summary>
    /// Le controle de <see cref="FacturerInstanceAsync"/>, joue AVANT la premiere ecriture du geste (rien n'est ecrit) : les memes articles
    /// tarifes de la meme facon pour le meme client. Rend le motif d'une facture que RIG v2 n'aurait pas pu creer (« Tentative d'ajout d'un
    /// article non PR ou TI », aucun article dans les tarifs), null si elle se cree -- ou s'il n'y a rien a facturer. Le renvoi facture du
    /// retour d'audience s'en sert (lot 16 du plan-0b5d53ce, 04/12/2026 : il le controlait apres avoir ecrit).
    /// </summary>
    internal static async Task<string?> MotifFactureInstanceAsync(GesteEnCours geste, IReadOnlyList<ArticleDemande> articles, ClientChoisi client,
        DateTime dateReference, CancellationToken ct)
        => articles.Count == 0 ? null : (await LignesInstanceAsync(geste, articles, client, dateReference, ct)).Motif;

    /// <summary>Les lignes tarifees de la facture d'une instance (Facture.ConvertArticleDataToArticleUtilise, sans frais postaux pour une
    /// boite au greffe) et le motif qui l'empeche : un article ni PR ni TI, ou aucune ligne. Lecture seule.</summary>
    internal static async Task<(List<LigneTarifee> Lignes, List<string> Ignores, string? Motif)> LignesInstanceAsync(GesteEnCours geste,
        IReadOnlyList<ArticleDemande> articles, ClientChoisi client, DateTime dateReference, CancellationToken ct)
    {
        var boiteAuGreffe = await BoiteAuGreffeAsync(geste, client.Id, client.IdAdresseSiege, ct);
        var (lignes, ignores, nonPrTi) = await TarifierLignesAsync(geste, articles, dateReference, boiteAuGreffe, ct);
        if (nonPrTi is not null) return (lignes, ignores, nonPrTi);
        if (lignes.Count == 0) return (lignes, ignores, $"aucun article à facturer, absents ou en sommeil dans les tarifs du greffe ({string.Join(", ", ignores)})");
        return (lignes, ignores, null);
    }
}
