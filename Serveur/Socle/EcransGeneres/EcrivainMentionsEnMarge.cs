using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurMentionsEnMarge;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Mentions en marge » (PROC_MMA) : ENREGISTRER la decision d'une demande MMA -- « Valider » ecrit la mention en marge de
/// l'inscription et valide la demande, dans la base du greffe. Mode d'emploi : EcrivainEcran.cs ; la liste et la fiche :
/// LecteurMentionsEnMarge.cs. Plan « RIG v3 complet, mesure par le banc du parcours complet », lot 6, 28/11/2026.
///
/// SOURCE (ancien RIG) : RIG\DLL\Processus\Inscriptions\PROC_MMA (PROC_MMA.cs, proc_mma.md), sa mere PROC_INSCRIPTION_GENERIQUE
/// (EtapeRCS\Rig_Etape_Endettement\Generique), l'operation de la mention OPE_MENTION_MARGINALE et OPEGS_MENTION_MARGINALE
/// (ETP_INSCRIPTION\OPEGS_MENTION_MARGINALE), les entites RigMetier\Inscription\Inscription.cs et MentionMarginale.cs.
///
/// CONTROLES, avant toute ecriture, dans l'ordre (un refus n'ecrit rien) :
///   1. la demande est une demande MMA rattachee a son inscription (PROC_MMA.cs:56-58) ;
///   2. elle n'est pas close : validee, terminee ou refusee, RIG v2 la rouvre en consultation (rien ne s'y enregistre) ;
///   3. une decision est choisie (les boutons Valider, Réclamer, Refuser, Attendre de la V2, etpReclamRefus, PROC_MMA.cs:25-27) ;
///   4. Réclamer, Refuser, Mettre en attente (lot 12 du plan-0b5d53ce, 04/12/2026 ; ETP_RECLAM_REFUS de PROC_INSCRIPTION_GENERIQUE) :
///      le motif de l'evenement attendu est obligatoire (OPE_MOTIF_EVT, ETP_RECLAM_REFUS.cs:443 ; ReclamationRefusV2.MotifAsync, les motifs
///      du greffe ouverts aux inscriptions R_CODEMOTIF_INS, ULT_COMBO_CODE_MOTIF.cs:21) ; l'envoi en recommande ne part qu'avec un refus
///      (chkLRAR, OPE_MOTIF_EVT.cs:33-38) ; un refus se facture : son client est obligatoire ; une reclamation ou une attente ne se facture
///      pas (aucune facture sur les 2 MMA reclamees de RIG_DEV), son client recoit la lettre ;
///   4 bis. la DATE DE RECEPTION (OPE_EVT_ATTENDU_DETAIL.cs:72-79) : obligatoire quand la demande a deja un detail d'evenement attendu (une
///      reclamation, une attente) et qu'elle est validee ou reclamee de nouveau ; sans detail, elle est refusee (elle ne sert qu'a la
///      reponse) ; jamais apres le jour ;
///   5. Valider : la mention est obligatoire (SetMetierObligatoireOpeMentionMarginale(true), PROC_MMA.cs:37 ; proc_mma.md « on ne
///      peut pas valider un MMA sans saisir une mention ») -- son type et son texte (ultTypeMention et ultTexte MetierObligatoire,
///      OPE_MENTION_MARGINALE.Designer.cs:85, :97) ; le type est un code de TYPE_MMA (la combo, TYPE_MMA.GetTYPE_MMA,
///      OPE_MENTION_MARGINALE.cs:118) ; la date, si elle est saisie, est une date ;
///      CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : les controles 3 a 5 refusent CHAMP PAR CHAMP (IssueGeste.Champ) et tous a
///      la fois -- une decision et une mention vides mettent « Décision », « Type de mention » et « Mention marginale » en rouge ensemble.
///      La mention est exigee quelle que soit la decision : RIG v2 la rend obligatoire des la phase de saisie (PROC_MMA.cs:34-40) ;
///   6. Valider seulement : une inscription MARITIME (un bateau) est refusee : sa validation suit l'etat de transmission blockchain des hypotheques
///      maritimes (Inscription.IsInscriptionBlockchain, Inscription.cs:876-879 ; PROC_MMA.cs:122-131), que la V3 ne reprend pas.
///
/// CE QUI S'ECRIT (Valider, DoSauveAfterEtape PROC_MMA.cs:114-139 et Inscription.Sauve, Inscription.cs:1829-1846) :
///   - la MENTION (v2.MENTION_MARGINALE) : l'inscription, le type, le texte, la date saisie ou, vide, la date de travail des
///     inscriptions « WINS » (Inscription.cs:1838-1839 ; le jour si la base n'en a pas), le numero de registre de la serie « EAR » de
///     son annee (Numerotation.Generer, :1841-1842 -- num.Attribuer dans la transaction du geste), « ne pas editer dans le
///     certificat » decoche (MNMRG_ETAT_EDIT_C, defaut de RIG_DEV) ;
///   - sa FORMALITE (v2.FORMALITE_ENDETTEMENT), une par mention neuve (OPEGS_MENTION_MARGINALE.cs:163-168) : la date de travail, la
///     mention et son numero de registre (MentionMarginale.Sauve, MentionMarginale.cs:232-240) ;
///   - la DEMANDE (v2.DEMANDE) validee : etat V, plus en cours, date de validation ; son nom suivi de « - » et des debiteurs
///     (DesignationDebiteursSansCivilite : denomination ou designation, et « (SIREN) », separes par « / », Inscription.cs:571-578) ;
///     ses numeros = le SIREN du premier debiteur ; DMND_ID_FMEDT = la formalite de la derniere mention (PROC_MMA.cs:118-119, :134-138) ;
///     son affaire, creee si elle n'en a pas (DepotsRcsV2.ReprendreDemandeAsync) : la facture la porte ;
///   - la FACTURE (FacturationV2, lot 3 ; lot 12 du plan-0b5d53ce, reprise du 04/12/2026) des articles de DoGetArticles (PROC_MMA.cs:229-276),
///     a la date de travail des inscriptions : l'ARTICLE DE LA MENTION, commentaire « |N° <inscription> : <debiteurs sur 20 caracteres> »
///     (_SIZE_DEBITEURS_FACT, PROC_CINSM.cs:20), titre suivi de sa composition (26-PNFCMMC : 802 et 26-101) ; puis, pour les types V, N, G,
///     O, K et NP (FT 18092, :258-266), le certificat « 21-98 » a sa version de la date de travail (Article.GetArticleCorrespondance).
///     L'ARTICLE DE LA MENTION : RIG v2 le lit dans la table commune RIG_PARAMETRE (INSCRIPTION_CODE_ARTICLE, cle « TypeInscr=<type>;
///     TypeForma=<formalite> » et palier, Inscription.parametre.cs:1499-1530 ; la formalite suit le type de mention : MM, sauf RP, SUB, CO,
///     REN selon les cases de TYPE_MMA, OPE_MENTION_MARGINALE.cs:14-39), que la V3 ne reprend pas (Serveur/Recopie/RepriseCommune.cs ne la
///     copie pas, RIG_DEV ne l'a pas). La V3 prend l'article que RIG v2 a facture a la DERNIERE mention validee du greffe sur une inscription
///     du meme type et une mention de meme formalite (le premier article de sa facture qui ne suit pas un titre), a sa version de la date de
///     travail ; aucune : « Facturation › Articles » en rouge tant que l'agent ne l'a pas saisi. Mesure dans RIG_DEV le 04/12/2026 : les
///     191 MMA validees depuis 2025 ont chacune leur facture (N : 26-PNFCMMC, 802, 26-101, 26-98 ; G : 26-PNGDMMC ; NP et Y : 26-PNSCMMC) ;
///     ecart nomme : les 3 Y de RIG_DEV portent aussi le 98, que la source exclut (la V3 suit la source) ;
///   - le CLIENT (PROC_MMA.cs:90-97) : l'abrege saisi, sinon le PREMIER CREANCIER (numero d'ordre 1) en client divers de son nom et de son
///     adresse -- celui qui existe deja est repris (GetPseudoClientWithNameAndAdresse), sinon cree a l'ecriture (AddPseudoClient ;
///     FacturationV2.ClientDiversAsync). Le meme client recoit la lettre d'une reclamation, d'une attente ou d'un refus ;
///   - les EDITIONS, immediates, au client facture, dans l'ordre de DoGenererLesDemandesEditions (PROC_MMA.cs:172-196), source l'INSCRIPTION
///     (son id, son numero en libelle -- RIG_DEV, D2633000148 : 245789 « 2024G000001 ») : la lettre d'envoi LETTRE_ENVOI_ENDETTE, la facture
///     LOT2_FACTURE (FACT_3_IMP, sans source, « Inscriptions »), le certificat de mention en marge LOT2_CMMA_1_IMP, le bordereau de
///     numerisation LOT1_BORDACTE_1_IMP (document interne, destinataire ENTITE, sans reglage : PROC_MMA l'ajoute toujours, :192-195) -- les
///     quatre sur chaque MMA validee de RIG_DEV ; une case « Sans … » de la section « Éditions » retire chacune (EditionsRcsV2.Retenues).
/// TRACE : famille « dossier », « a modifie », la demande et la mention ecrite ; la facture et une ligne par edition.
///
/// UNE RECLAMATION, UNE MISE EN ATTENTE, UN REFUS (PROC_INSCRIPTION_GENERIQUE et PROC_MMA.DoGenererLesDemandesEditions, PROC_MMA.cs:197-226) ;
/// mesure dans RIG_DEV le 04/12/2026 sur les 22 MMA reclamees ou refusees (refus D2632400112, refus en recommande D2602800410 apres sa
/// reclamation, reclamation D2606500543) :
///   - la DEMANDE MMA : etat N (reclamee), W (en attente : Demande.eEtatDemande.EnAttente) ou O (refusee), plus en cours, son affaire ; son
///     nom et son numero indicatif (le numero d'inscription, ChargerDonnees PROC_MMA.cs:56-58) inchanges, SANS date de validation (vide sur
///     les 22) -- DepotsRcsV2.ReprendreDemandeAsync ;
///   - l'EVENEMENT ATTENDU « EIMQPIE » (TypeEvenementDefault, PROC_MMA.cs:25), son detail N, W ou O et le motif (ReclamationRefusV2.EcrireAsync,
///     la date de reception sur le detail precedent) ; un refus a aussi son evenement « RETOURNER » (ReclamationRefusV2.RetournerAsync) ;
///   - un REFUS est facture (18 refus sur 18) : en recommande, l'article 24-PNRET « |N° <inscription> : <debiteurs> » et sa composition
///     (DoGetArticlesRefus, PROC_INSCRIPTION_GENERIQUE.cs:841-865 ; facture 26-013638 de D2602800410), sinon les frais que l'agent saisit
///     (26-1 « test » de D2632400112) ; date de reference : la date de travail (:866-875) ;
///   - les LETTRES, immediates, source l'INSCRIPTION (son id, son numero en libelle : 257522 « 2025L000456 ») : de reclamation
///     LOT2_RECLAM_INS, de refus LOT2_REFUS_INS, de mise en attente LOT2_ATTENTE_INS (PROC_INSCRIPTION_GENERIQUE.cs:632-651) ; au refus en
///     recommande l'imprime LRAR_RCS (source la demande) et sa LETTRE_RECOMMANDEE (references : le numero d'inscription, l'agent ou ses
///     initiales, la demande ; avec accuse de reception, taux R1) ; au refus la facture LOT2_FACTURE (FACT_3_IMP, sans source).
/// LA REPONSE : une demande reclamee ou en attente se valide (ses motifs passent survenus, ReclamationRefusV2.ReceptionAsync), se reclame
/// de nouveau ou se refuse (D2602800410 : N puis O), avec la date de reception de la reponse.
///
/// PAR LOT (exigence 2 du plan) : la forme Fiche coche plusieurs demandes et joue la meme decision sur chacune, seule, dans sa transaction
/// (web/src/ecrans/formes/FicheParLot.tsx) ; cet ecrivain ne lit que SON geste.
///
/// NON REPRIS (nommes ; le message le dit) : la date de peremption d'un nantissement judiciaire (mention NJD, PROC_MMA.cs:148-160) ; le verrou
/// d'une demande en cours de saisie sur un autre poste (la V3 ne sait pas qui la tient) ; les frais postaux de la case « Facturer les frais
/// postaux » de l'agent (FacturerFraisPostaux, l'article « C ») : l'article de la mention est celui que RIG v2 a facture (en-tete).
/// </summary>
internal sealed class EcrivainMentionsEnMarge : IEcrivainEcran
{
    public string Procedure => "PROC_MMA";
    public string Ecran => "Mentions en marge";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Les decisions du descripteur (ModifierAffaire.cs), au mot pres : celles du socle des reclamations et refus.</summary>
    internal const string Valider = "Valider", Reclamer = ReclamationRefusV2.Reclamer, Refuser = ReclamationRefusV2.Refuser,
                          Attendre = ReclamationRefusV2.Attendre;

    /// <summary>La case de la section « Décision » qui envoie le refus en recommande (chkLRAR, OPE_MOTIF_EVT.cs:33-38).</summary>
    internal const string ChampRecommande = EcrivainInscriptionsEndettement.ChampRecommande;

    /// <summary>La date de travail des inscriptions (DateTravail.GetDateTravailByCodeDateTravail(« WINS »), Inscription.cs:1839).</summary>
    internal const string DateTravailInscriptions = "WINS";

    /// <summary>La serie du numero de registre d'une mention (Numerotation.Generer(« EAR »), Inscription.cs:1842).</summary>
    internal const string SerieRegistre = "EAR";

    /// <summary>La case de la section « Éditions » qui retire le certificat de mention en marge (LOT2_CMMA_1_IMP, PROC_MMA.cs:183-186).</summary>
    internal const string SansCertificat = "Sans certificat de mention en marge";

    /// <summary>Les types d'inscription dont la validation facture aussi le certificat « 21-98 » (FT 18092, PROC_MMA.cs:258-266).</summary>
    private static readonly string[] TypesAvecCertificat = ["V", "N", "G", "O", "K", "NP"];

    /// <summary>La longueur des debiteurs dans le commentaire de l'article (_SIZE_DEBITEURS_FACT, PROC_CINSM.cs:20).</summary>
    private const int TailleDebiteursFacture = 20;

    /// <summary>Le code processus des demandes de cet ecran.</summary>
    private const string CodeProcessus = "MMA";

    /// <summary>
    /// Le geste nomme du descripteur (ModifierAffaire.cs) : OUVRIR PROC_MMA sur l'inscription de la ligne, comme depuis le menu de RIG v2 (MMA y est
    /// visible : PROCF_VISIBLE_DANS_MENU 1, RIG_DEV lu le 04/12/2026). PROC_MMA est un processus AVEC DEMANDE (base(param, true), PROC_MMA.cs:18) :
    /// sa demande nait a l'ouverture, nommee « MMA sur l'inscription &lt;numero&gt; », rattachee a l'inscription (DMND_ID_INSCR), a l'indicatif son
    /// numero (ChargerDonnees, PROC_MMA.cs:55-58), avec son arrivee, sa categorie et sa ligne du rapport (CreationV2.EnregistrerDemandeAsync).
    /// Elle est gardee « arrivee saisie » (DMND_ARRIVEE_SAISIE) et laissee « Arrivée » : elle se valide, se reclame, se met en attente ou se refuse
    /// ensuite, sur sa ligne. Une inscription maritime est refusee comme sa validation (controle 6).
    /// </summary>
    internal const string NouvelleMention = "Nouvelle mention sur l'inscription";

    private sealed record Demande(int Id, string Numero, string Nom, string Etat, string LibelleEtat, int IdInscription, string NumeroInscription, bool Maritime);

    private static bool Coche(string? valeur) => valeur?.Trim() is "true" or "1" or "oui" or "Oui";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // 1. La demande MMA et son inscription, verrouillees jusqu'a la fin de la transaction.
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            || await LireDemandeAsync(geste, n, ct) is not { } d)
            return IssueGeste.Refuser($"Demande de mention en marge introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");

        // 1 bis. « Nouvelle mention sur l'inscription » (lot 12 du plan-0b5d53ce, 04/12/2026) : une autre mention de l'inscription de la ligne.
        if (geste.Demande.Nom == NouvelleMention) return await NouvelleMentionAsync(geste, d, ct);
        if (geste.Demande.Nom is { Length: > 0 } autreGeste) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {autreGeste}.");

        // 2. Close : RIG v2 la rouvre en consultation.
        if (d.Etat is "V" or "T" or "O")
            return IssueGeste.Refuser($"La demande {d.Numero} est close (« {d.LibelleEtat} ») : RIG v2 la rouvre en consultation, rien ne s'y enregistre.");

        // fix-ok: pas un correctif -- lot 1 du plan-0b5d53ce (03/12/2026), lu avant : chaque controle rendait IssueGeste.Refuser(phrase) au
        // premier champ vide, aucun champ ne pouvait passer en rouge ; ils rendent maintenant leurs champs, tous a la fois (PROC_MMA.gestes).
        // 3. La decision : Valider, Réclamer, Refuser, Mettre en attente (lot 12 : les trois dernieres ne sont plus refusees).
        var erreurs = new List<ChampEnErreur>();
        var decision = geste.Valeur(SectionDecision, ChampDecision)?.Trim() ?? "";
        var decide = decision is Reclamer or Refuser or Attendre;
        if (decision.Length == 0) erreurs.Add(IssueGeste.Champ(SectionDecision, ChampDecision, CreationV2.Obligatoire(ChampDecision)));
        else if (decision != Valider && !decide)
            erreurs.Add(IssueGeste.Champ(SectionDecision, ChampDecision,
                $"« {ChampDecision} » : {decision} n'est pas une décision de l'écran ({Valider}, {Reclamer}, {Refuser}, {Attendre})."));
        // 4. Le motif d'une reclamation, d'une attente ou d'un refus (OPE_MOTIF_EVT) ; le recommande, au refus seulement.
        ReclamationRefusV2.MotifSaisi? motif = null;
        if (decide)
        {
            var (lu, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, EcrivainInscriptionsEndettement.ColonneMotif,
                EcrivainInscriptionsEndettement.ColonneMotif, ct, attenteAdmise: true, etape: SectionDecision);
            erreurs.AddRange(erreursMotif);
            motif = lu;
        }
        var recommande = Coche(geste.Valeur(SectionDecision, ChampRecommande));
        if (recommande && decision != Refuser)
            erreurs.Add(IssueGeste.Champ(SectionDecision, ChampRecommande,
                $"Le recommandé ne part qu'avec un refus (chkLRAR d'OPE_MOTIF_EVT) : choisissez « {Refuser} » ou décochez la case."));
        // 4 bis. La date de reception de la reponse (OPE_EVT_ATTENDU_DETAIL.cs:72-79) : la demande a-t-elle deja un detail d'evenement attendu ?
        var evenement = await ReclamationRefusV2.EvenementAsync(geste, d.Id, EcrivainInscriptionsEndettement.TypeEvenement, ct);
        var avecDetail = evenement is { } ev && await DetailAsync(geste, ev, ct);
        var texteReception = geste.Valeur(SectionDecision, ReclamationRefusV2.ChampDateReception)?.Trim() ?? "";
        DateTime? reception = null;
        if (texteReception.Length > 0)
        {
            if (CreationV2.Date(texteReception) is { } lue && lue.Date <= geste.Maintenant.Date) reception = lue.Date;
            else erreurs.Add(IssueGeste.Champ(SectionDecision, ReclamationRefusV2.ChampDateReception,
                $"« {texteReception} » n'est pas une date de réception antérieure ou égale à la date du jour."));
            if (!avecDetail)
                erreurs.Add(IssueGeste.Champ(SectionDecision, ReclamationRefusV2.ChampDateReception,
                    $"La demande {d.Numero} n'est ni réclamée ni en attente : la date de réception ne sert qu'à la réponse à une réclamation."));
        }
        else if (avecDetail && decision is Valider or Reclamer)
            erreurs.Add(IssueGeste.Champ(SectionDecision, ReclamationRefusV2.ChampDateReception,
                $"La demande {d.Numero} est {(d.Etat == "W" ? "en attente" : "réclamée")} : la date de réception de la réponse est obligatoire pour la " +
                $"{(decision == Valider ? "valider" : "réclamer de nouveau")} (OPE_EVT_ATTENDU_DETAIL.cs:76-79)."));

        // 5. La mention, obligatoire : type et texte ; le type est un code de TYPE_MMA ; la date saisie est une date. Tous ensemble.
        var type = geste.Valeur(SectionMention, ChampType)?.Trim() ?? "";
        var texte = geste.Valeur(SectionMention, ChampMention)?.Trim() ?? "";
        if (type.Length == 0) erreurs.Add(IssueGeste.Champ(SectionMention, ChampType, CreationV2.Obligatoire(ChampType)));
        if (texte.Length == 0) erreurs.Add(IssueGeste.Champ(SectionMention, ChampMention, CreationV2.Obligatoire(ChampMention)));
        string? libelleType = null;
        if (type.Length > 0)
        {
            await using (var r = await geste.LireAsync("SELECT R_TYPEMMA_LIBELLE_ECRAN FROM v2.TYPE_MMA WHERE R_TYPEMMA_VALEUR = @t", ct, new SqlParameter("@t", type)))
                if (await r.ReadAsync(ct)) libelleType = FormeLigne.Texte(r, "R_TYPEMMA_LIBELLE_ECRAN");
            if (libelleType is null)
                erreurs.Add(IssueGeste.Champ(SectionMention, ChampType, $"« {ChampType} » : {type} n'est pas un type de mention de la base du greffe (TYPE_MMA)."));
        }
        var dateSaisie = geste.Valeur(SectionMention, ChampDate)?.Trim() ?? "";
        DateTime? date = null;
        if (dateSaisie.Length > 0)
        {
            date = CreationV2.Date(dateSaisie);
            if (date is null) erreurs.Add(IssueGeste.Champ(SectionMention, ChampDate, $"« {ChampDate} » : date illisible ({dateSaisie})."));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (decide) return await DeciderAsync(geste, d, decision, motif!, recommande, reception, ct);

        // 6. Une hypotheque maritime suit la blockchain des inscriptions maritimes.
        if (d.Maritime)
            return IssueGeste.Refuser($"L'inscription {d.NumeroInscription} est maritime : sa mention suit l'état de transmission blockchain des hypothèques " +
                                      "maritimes, que la V3 ne reprend pas. Valider cette demande dans RIG v2.");

        // fix-ok: ajout mesure, pas un correctif a l'aveugle (lot 12 du plan-0b5d53ce, reprise du 04/12/2026) -- la validation ne facturait ni
        // n'editait rien et renvoyait l'agent vers RIG v2 ; mesure dans RIG_DEV : chaque MMA validee depuis 2025 a sa facture et ses quatre
        // editions (en-tete). 7. La facture et les editions de la validation, lues AVANT toute ecriture.
        var travail = await DateTravailAsync(geste, ct);
        var (debiteurs, siren) = await DebiteursAsync(geste, d.IdInscription, ct);
        var (articles, refusArticles) = await ArticlesValidationAsync(geste, d, type, debiteurs, travail, ct);
        if (articles is null) return refusArticles!;
        var (facturation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, travail, false, ct,
            clientPropose: await CreancierAsync(geste, d.IdInscription, ct));
        if (facturation is null) return refusFacture!;
        var source = new EditionsRcsV2.SourceEdition("INSCRIPTION", d.IdInscription.ToString(CultureInfo.InvariantCulture));
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, EditionsRcsV2.Destinataire? client)
        {
            const EditionsRcsV2.TypeEdition immediat = EditionsRcsV2.TypeEdition.Immediat;
            yield return new(EcrivainInscriptionsEndettement.SansLettreEnvoi, "LETTRE_ENVOI_ENDETTE", idDemande, immediat, d.NumeroInscription, client) { Source = source };
            yield return new(EcrivainInscriptionsEndettement.SansFacture, "LOT2_FACTURE", idDemande, immediat, EcrivainInscriptionsEndettement.Inscriptions, client)
                { Source = EcrivainInscriptionsEndettement.AucuneSource };
            yield return new(SansCertificat, "LOT2_CMMA_1_IMP", idDemande, immediat, d.NumeroInscription, client) { Source = source };
            yield return new(EcrivainInscriptionsEndettement.SansBordereau, "LOT1_BORDACTE_1_IMP", idDemande, immediat, d.NumeroInscription, null)
                { Source = source, TypeDestinataire = "ENTITE" };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Ecritures (aucun controle apres) : la mention, sa formalite, la
        // demande validee, sa facture, ses editions.
        var dateMention = date ?? travail;
        var (registre, refusNumero) = await CreationV2.NumeroAsync(geste, SerieRegistre, dateMention.Year, ct);
        if (registre is null) return IssueGeste.Refuser(refusNumero!);
        var idMention = await geste.InsererAsync("v2.MENTION_MARGINALE", "MNMRG_ID_MNMRG", new Dictionary<string, object?>
        {
            ["MNMRG_ID_INSCR"] = d.IdInscription, ["MNMRG_DATE"] = dateMention, ["MNMRG_TYPE_MMA"] = type, ["MNMRG_TEXTE_MENTION"] = texte,
            ["MNMRG_NUM_REGISTRE"] = registre, ["MNMRG_ETAT_EDIT_C"] = false,
        }, ct);
        var idFormalite = await geste.InsererAsync("v2.FORMALITE_ENDETTEMENT", "FMEDT_ID_FMEDT", new Dictionary<string, object?>
        {
            ["FMEDT_ID_MNMRG"] = idMention, ["FMEDT_DATE_FORMALITE"] = travail, ["FMEDT_NUM_REGISTRE"] = registre,
            ["FMEDT_TRAITEMENT_SURV"] = false, ["FMEDT_IS_DEMAT"] = false, ["FMEDT_VIDI_ARCHIVAGE_ETAT"] = "0",
        }, ct);
        // La reponse a une reclamation ou a une attente : la date de reception sur le dernier detail, les motifs survenus.
        if (reception is { } recue && evenement is { } evenementRecu) await ReclamationRefusV2.ReceptionAsync(geste, evenementRecu, recue, true, ct);
        var nom = (d.Nom.Length > 0 ? d.Nom : $"MMA sur l'inscription {d.NumeroInscription}") + " - " + debiteurs;
        if (nom.Length > 255) nom = nom[..255];
        var (demande, refusDemande) = await DepotsRcsV2.ReprendreDemandeAsync(geste, d.Id, "V", ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_DATE_VALIDATION = @maintenant, DMND_NOM = @nom, DMND_LES_NUMEROS = @siren, DMND_ID_FMEDT = @formalite
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", nom),
            new SqlParameter("@siren", (object?)siren ?? DBNull.Value), new SqlParameter("@formalite", idFormalite), new SqlParameter("@id", d.Id));
        var (facture, idClientCree, refusEcriture) = await FacturationV2.EcrireAsync(geste, facturation,
            new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusEcriture!);
        var editions = await EditionsRcsV2.EcrireAsync(geste, null,
            [.. EditionsRcsV2.Retenues(geste, Prevues(d.Id, await EcrivainInscriptionsEndettement.DestinataireAsync(geste, facture.Facture.Client, ct)))],
            parametres, "", ct);

        var idTexte = d.Id.ToString(CultureInfo.InvariantCulture);
        return await EcrivainInscriptionsEndettement.AvecEditionsAsync(geste, d.Id, ct, new IssueGeste.Fait(
            $"Mention en marge « {libelleType} » enregistrée sur l'inscription {d.NumeroInscription} (registre {registre}, du {FormeLigne.Date(dateMention)}) ; " +
            $"demande {d.Numero} validée{(reception is { } recueLe ? $" (réponse reçue le {FormeLigne.Date(recueLe)})" : "")} ; {facture.Message()} ; " +
            $"{EditionsRcsV2.Message(editions)}.",
            [new TraceGeste("dossier", $"la demande MMA {d.Numero} (inscription {d.NumeroInscription})", idTexte, "a modifie",
                new { Etat = d.LibelleEtat, Nom = d.Nom },
                new { Etat = "Validée", Nom = nom, Mention = new { Type = type, Texte = texte, Date = FormeLigne.Date(dateMention), Registre = registre }, Formalite = idFormalite }),
             .. facture.Traces(idClientCree),
             .. EditionsRcsV2.Traces(editions)],
            [idTexte]));
    }

    /// <summary>
    /// Les articles de la validation (DoGetArticles, PROC_MMA.cs:229-276 ; en-tete) : l'article de la mention que RIG v2 a facture a la derniere
    /// mention validee du greffe sur une inscription du meme type et une mention de meme formalite, a sa version de la date de travail, puis le
    /// certificat 21-98 pour les types V, N, G, O, K, NP. Sans article de mention et sans articles saisis : « Facturation › Articles » en rouge.
    /// </summary>
    private static async Task<(List<FacturationV2.ArticleDemande>? Articles, IssueGeste? Refus)> ArticlesValidationAsync(GesteEnCours geste, Demande d,
        string typeMention, string debiteurs, DateTime travail, CancellationToken ct)
    {
        // La formalite du type de mention (OPE_MENTION_MARGINALE.TypeFormalite, :14-39 : MM, puis RP, SUB, CO, REN, le dernier coche gagnant).
        const string Formalite = """
            CASE WHEN t.R_TYPEMMA_RENOUVELLEMENT = 1 THEN 'REN' WHEN t.R_TYPEMMA_CONTESTATION = 1 THEN 'CO' WHEN t.R_TYPEMMA_SUBROGATION = 1 THEN 'SUB'
                 WHEN t.R_TYPEMMA_RAD_PARTIEL = 1 THEN 'RP' ELSE 'MM' END
            """;
        string typeInscription = "", formalite = "MM";
        await using (var r = await geste.LireAsync($"""
            SELECT ISNULL(RTRIM(i.TypeInscription), '') AS TypeInscription,
                   (SELECT {Formalite} FROM v2.TYPE_MMA AS t WHERE t.R_TYPEMMA_VALEUR = @mention) AS Formalite
            FROM rec.Inscription AS i WHERE i.Id = @i
            """, ct, new SqlParameter("@i", d.IdInscription), new SqlParameter("@mention", typeMention)))
            if (await r.ReadAsync(ct))
            {
                typeInscription = FormeLigne.Texte(r, "TypeInscription");
                if (FormeLigne.Texte(r, "Formalite") is { Length: > 0 } f) formalite = f;
            }
        string? code = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) a.ARTUT_CODE_ARTICLE
            FROM v2.DEMANDE AS dm
            JOIN rec.Inscription AS i ON i.Id = dm.DMND_ID_INSCR
            JOIN v2.FORMALITE_ENDETTEMENT AS fe ON fe.FMEDT_ID_FMEDT = dm.DMND_ID_FMEDT
            JOIN v2.MENTION_MARGINALE AS m ON m.MNMRG_ID_MNMRG = fe.FMEDT_ID_MNMRG
            LEFT JOIN v2.TYPE_MMA AS t ON t.R_TYPEMMA_VALEUR = m.MNMRG_TYPE_MMA
            JOIN v2.ARTICLE_UTILISE AS a ON a.ARTUT_NUM_DEMANDE = dm.DMND_NUM_DEMANDE AND a.ARTUT_NUMERO_FACTURE IS NOT NULL AND a.ARTUT_ID_TITRE_LIE IS NULL
            WHERE dm.DMND_CODE_PROSS = 'MMA' AND dm.DMND_ETAT_DEMANDE = 'V' AND dm.DMND_ID_DMND <> @id AND RTRIM(i.TypeInscription) = @type
                  AND {Formalite} = @formalite
            ORDER BY dm.DMND_DATE_VALIDATION DESC, dm.DMND_ID_DMND DESC, a.ARTUT_ID_ARTUT
            """, ct, new SqlParameter("@id", d.Id), new SqlParameter("@type", typeInscription), new SqlParameter("@formalite", formalite)))
            if (await r.ReadAsync(ct)) code = FormeLigne.Texte(r, "ARTUT_CODE_ARTICLE");

        var commentaire = $"|N° {d.NumeroInscription} : {(debiteurs.Length > TailleDebiteursFacture ? debiteurs[..TailleDebiteursFacture] : debiteurs)}";
        List<FacturationV2.ArticleDemande> articles = [];
        if (code is { Length: > 0 }) articles.Add(new(await FacturationV2.CorrespondanceAsync(geste, code, travail, ct) ?? code, 1, commentaire));
        else if (CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampArticles).Length == 0)
            return (null, IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampArticles,
                $"L'article d'une mention {formalite} sur une inscription de type {typeInscription} est lu par RIG v2 dans sa table commune RIG_PARAMETRE " +
                "(INSCRIPTION_CODE_ARTICLE), que la V3 ne reprend pas, et aucune mention de ce type n'a encore été facturée par le greffe : saisissez " +
                "l'article de la mention (« code » ou « code x quantité »), puis le certificat 21-98 s'il est dû.")));
        if (TypesAvecCertificat.Contains(typeInscription))
            articles.Add(new(await FacturationV2.CorrespondanceAsync(geste, "21-98", travail, ct) ?? "21-98", 1));
        return (articles, null);
    }

    /// <summary>Le PREMIER CREANCIER de l'inscription (numero d'ordre 1) en client divers de son nom et de son adresse (PROC_MMA.cs:90-97) ;
    /// null sans creancier ou sans adresse.</summary>
    private static async Task<FacturationV2.ClientChoisi?> CreancierAsync(GesteEnCours geste, int idInscription, CancellationToken ct)
    {
        string civilite, nom;
        int adresse;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(RTRIM(CREND_CIVILITE), '') AS Civ, ISNULL(RTRIM(CREND_NOM), '') AS Nom, CREND_ID_ADRBS
            FROM v2.CREANCIER WHERE CREND_ID_INSCR = @i AND CREND_NUM_ORDRE = 1 AND CREND_ID_ADRBS IS NOT NULL ORDER BY CREND_ID_CREND
            """, ct, new SqlParameter("@i", idInscription)))
        {
            if (!await r.ReadAsync(ct)) return null;
            (civilite, nom, adresse) = (FormeLigne.Texte(r, "Civ"), FormeLigne.Texte(r, "Nom"), Convert.ToInt32(r["CREND_ID_ADRBS"], CultureInfo.InvariantCulture));
        }
        return await FacturationV2.ClientDiversAsync(geste, civilite, nom, null, adresse, ct);
    }

    /// <summary>LA RECLAMATION, LA MISE EN ATTENTE, LE REFUS (en-tete) : les controles sont passes ; ce qui se lit encore (facture, client,
    /// parametres d'edition) se lit avant toute ecriture.</summary>
    private static async Task<IssueGeste> DeciderAsync(GesteEnCours geste, Demande d, string decision, ReclamationRefusV2.MotifSaisi motif,
        bool recommande, DateTime? reception, CancellationToken ct)
    {
        var refus = decision == Refuser;
        var etat = refus ? "O" : decision == Attendre ? "W" : "N";
        var dateTravail = await DateTravailAsync(geste, ct);
        var (debiteurs, _) = await DebiteursAsync(geste, d.IdInscription, ct);

        // Un refus est facture (24-PNRET en recommande, sinon les frais saisis) ; une reclamation ou une attente ne l'est pas.
        // Le client propose : le premier creancier (PROC_MMA.cs:90-97, ChargerDonnees, quelle que soit la decision).
        var creancier = await CreancierAsync(geste, d.IdInscription, ct);
        FacturationV2.Preparation? facturation = null;
        FacturationV2.ClientChoisi? client = null;
        if (refus)
        {
            List<FacturationV2.ArticleDemande> articles = recommande ? [new("24-PNRET", 1, $"|N° {d.NumeroInscription} : {debiteurs}")] : [];
            var (preparee, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, dateTravail, false, ct, clientPropose: creancier);
            if (preparee is null) return refusFacture!;
            facturation = preparee;
        }
        else
        {
            if (EcrivainInscriptionsEndettement.SaisiesFacture.FirstOrDefault(c => CreationV2.Saisi(geste, FacturationV2.Etape, c).Length > 0) is { } champFacture)
                return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, champFacture,
                    $"{(decision == Attendre ? "Une mise en attente" : "Une réclamation")} de mention en marge n'est pas facturée (RIG v2 : aucune facture sur ses " +
                    "réclamations) : seul le client à facturer sert, sa lettre lui est adressée."));
            var (lu, _, refusClient) = await FacturationV2.ClientsAsync(geste, null, CodeProcessus, ct, creancier);
            if (lu is null) return refusClient!;
            client = lu;
        }

        // Les editions et leurs parametres, lus avant toute ecriture.
        if (recommande && !await DemandeClotureeV2.TableAsync(geste, "v2.LETTRE_RECOMMANDEE", ct))
            return IssueGeste.Refuser(IssueGeste.Champ(SectionDecision, ChampRecommande,
                "La base du greffe n'a pas la table des lettres recommandées (LETTRE_RECOMMANDEE) : décochez la case pour refuser sans recommandé."));
        var initiales = await FacturationV2.ReglageAsync(geste, "INITIALES_LRAR_INSCRIPTIONS", ct) == "1";
        var source = new EditionsRcsV2.SourceEdition("INSCRIPTION", d.IdInscription.ToString(CultureInfo.InvariantCulture));
        IEnumerable<EditionsRcsV2.EditionPrevue> Prevues(int idDemande, EditionsRcsV2.Destinataire? destinataire)
        {
            const EditionsRcsV2.TypeEdition immediat = EditionsRcsV2.TypeEdition.Immediat;
            var lettre = refus ? "LOT2_REFUS_INS" : decision == Attendre ? "LOT2_ATTENTE_INS" : "LOT2_RECLAM_INS";
            yield return new(EcrivainInscriptionsEndettement.SansLettreDecision, lettre, idDemande, immediat, d.NumeroInscription, destinataire) { Source = source };
            if (refus && recommande)
            {
                var deno = destinataire?.Designation is { } x ? (x.Length > 70 ? x[..70] : x) : "";
                yield return new(EcrivainInscriptionsEndettement.SansLettreRecommandee, "LRAR_RCS", idDemande, immediat, deno, destinataire)
                {
                    SourceDemande = true,
                    LettreRecommandee = new Dictionary<string, object?>
                    {
                        ["LTREC_DATE"] = geste.Maintenant.Date, ["LTREC_DENOMINATION"] = deno, ["LTREC_REFERENCES_1"] = d.NumeroInscription,
                        ["LTREC_REFERENCES_2"] = EcrivainInscriptionsEndettement.ReferenceAgent(geste, initiales),
                        ["LTREC_REFERENCES_3"] = d.Numero.Length > 15 ? d.Numero[..15] : d.Numero,
                        ["LTREC_AVEC_ACCUSE_RECEPTION"] = true, ["LTREC_TAUX_RECOMMANDATION"] = "R1", ["LTREC_LETTRE"] = true,
                    },
                };
            }
            if (refus)
                yield return new(EcrivainInscriptionsEndettement.SansFacture, "LOT2_FACTURE", idDemande, immediat, EcrivainInscriptionsEndettement.Inscriptions,
                    destinataire) { Source = EcrivainInscriptionsEndettement.AucuneSource };
        }
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, Prevues(0, null)), ct);
        if (parametres is null) return refusEdition!;

        // ---------------------------------------------------------------- Ecritures (aucun controle apres).
        var (demande, refusDemande) = await DepotsRcsV2.ReprendreDemandeAsync(geste, d.Id, etat, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_NUM_INDICATIF = LEFT(@numero, 14) WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@numero", d.NumeroInscription), new SqlParameter("@id", d.Id));
        var ecrite = await ReclamationRefusV2.EcrireAsync(geste, d.Id, EcrivainInscriptionsEndettement.TypeEvenement, etat, motif, reception, ct);
        var retourner = refus ? await ReclamationRefusV2.RetournerAsync(geste, d.Id, dateTravail, ct) : null;

        FacturationV2.Facturation? facture = null;
        int? idClientCree = null;
        int idClient;
        if (facturation is not null)
        {
            var (ecrite2, cree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
            if (ecrite2 is null) return IssueGeste.Refuser(refusFacture!);
            (facture, idClientCree, idClient) = (ecrite2, cree, ecrite2.Facture.Client);
        }
        else
        {
            (idClient, var abregeCree) = await FacturationV2.ClientAsync(geste, client!, ct);
            if (abregeCree is not null) idClientCree = idClient;
        }
        var editions = await EditionsRcsV2.EcrireAsync(geste, null,
            [.. EditionsRcsV2.Retenues(geste, Prevues(d.Id, await EcrivainInscriptionsEndettement.DestinataireAsync(geste, idClient, ct)))], parametres, "", ct);

        var quoi = refus ? "Refus" : decision == Attendre ? "Mise en attente" : "Réclamation";
        var idTexte = d.Id.ToString(CultureInfo.InvariantCulture);
        var message = $"{quoi} de la mention en marge sur l'inscription {d.NumeroInscription} {(refus ? "enregistré" : "enregistrée")}, demande {d.Numero}, " +
                      $"motif {motif.Code} : {motif.Texte}" + (reception is null ? "" : $" ; réponse reçue le {FormeLigne.Date(reception.Value)}") +
                      (facture is null ? " ; non facturée" : $" ; {facture.Message()}") + $" ; {EditionsRcsV2.Message(editions)}.";
        return await EcrivainInscriptionsEndettement.AvecEditionsAsync(geste, d.Id, ct, new IssueGeste.Fait(message,
            [new TraceGeste("dossier", $"la demande MMA {d.Numero} (inscription {d.NumeroInscription})", idTexte, "a modifie",
                new { Etat = d.LibelleEtat },
                new { Etat = refus ? "Refusée" : decision == Attendre ? "En attente" : "Réclamée", Motif = $"{motif.Code} : {motif.Texte}",
                      Evenement = EcrivainInscriptionsEndettement.TypeEvenement, Detail = ecrite.IdDetail, Retourner = retourner,
                      Recommande = recommande ? "oui" : "non" }),
             .. (facture?.Traces(idClientCree) ?? []),
             .. EditionsRcsV2.Traces(editions)],
            [idTexte]));
    }

    /// <summary>L'evenement attendu <paramref name="evenement"/> a-t-il deja un detail (une reclamation ou une attente precedente) ?</summary>
    private static async Task<bool> DetailAsync(GesteEnCours geste, int evenement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e", ct,
            new SqlParameter("@e", evenement));
        return await r.ReadAsync(ct);
    }

    /// <summary>« Nouvelle mention sur l'inscription » (voir <see cref="NouvelleMention"/>) : la demande MMA neuve de l'inscription de <paramref name="d"/>.</summary>
    private static async Task<IssueGeste> NouvelleMentionAsync(GesteEnCours geste, Demande d, CancellationToken ct)
    {
        if (d.Maritime)
            return IssueGeste.Refuser($"L'inscription {d.NumeroInscription} est maritime : sa mention suit l'état de transmission blockchain des hypothèques maritimes, que la V3 ne reprend pas.");
        var (creee, refus) = await CreationV2.CreerDemandeAsync(geste, CodeProcessus, "A", ct);
        if (creee is null) return IssueGeste.Refuser(refus!);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct);
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_ID_INSCR = @inscription, DMND_NUM_INDICATIF = LEFT(@numero, 14), DMND_EN_COURS = 0
                   {(colonnes.Contains("DMND_ARRIVEE_SAISIE") ? ", DMND_ARRIVEE_SAISIE = 1" : "")}
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", $"MMA sur l'inscription {d.NumeroInscription}"), new SqlParameter("@inscription", d.IdInscription),
            new SqlParameter("@numero", d.NumeroInscription), new SqlParameter("@id", creee.Id));
        var (_, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, creee.Id, CodeProcessus, "A", ct);
        if (refusArrivee is not null) return IssueGeste.Refuser(refusArrivee);
        return IssueGeste.Ecrit($"Demande {creee.Numero} « MMA sur l'inscription {d.NumeroInscription} » créée dans la base du greffe : ouvrez-la pour valider, réclamer, mettre en attente ou refuser la mention.",
            [creee.Id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("dossier", $"la demande de mention en marge de l'inscription {d.NumeroInscription}", creee.Id.ToString(CultureInfo.InvariantCulture), "a cree",
                null, new { Demande = creee.Numero, Inscription = d.NumeroInscription, Processus = CodeProcessus }));
    }

    private static async Task<Demande?> LireDemandeAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_ETAT_DEMANDE, e.R_ETATDEMAND_LIBELLE_ECRAN, i.Id AS IdInscription,
                   i.NumeroInscription, i.IdBateau
            FROM v2.DEMANDE AS d WITH (UPDLOCK, HOLDLOCK)
            JOIN rec.Inscription AS i WITH (UPDLOCK) ON i.Id = d.DMND_ID_INSCR
            LEFT JOIN v2.ETAT_DEMANDE AS e ON e.R_ETATDEMAND_VALEUR = d.DMND_ETAT_DEMANDE
            WHERE d.DMND_ID_DMND = @id AND d.DMND_CODE_PROSS = 'MMA'
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Demande(id, FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), FormeLigne.Texte(r, "DMND_NOM"), FormeLigne.Texte(r, "DMND_ETAT_DEMANDE"),
            FormeLigne.Texte(r, "R_ETATDEMAND_LIBELLE_ECRAN"), Convert.ToInt32(r["IdInscription"], CultureInfo.InvariantCulture),
            FormeLigne.Texte(r, "NumeroInscription"), r["IdBateau"] is not DBNull);
    }

    /// <summary>La date de travail des inscriptions (WINS, active) ; le jour du geste si la base n'en a pas.</summary>
    internal static async Task<DateTime> DateTravailAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using (var t = await geste.LireAsync("SELECT OBJECT_ID(N'v2.DATE_TRAVAIL')", ct))
            if (!await t.ReadAsync(ct) || t.IsDBNull(0)) return geste.Maintenant.Date;
        await using var r = await geste.LireAsync(
            "SELECT DTTRV_DATE_TRAVAIL FROM v2.DATE_TRAVAIL WHERE DTTRV_CODE_DATE_TRAVAIL = @code AND DTTRV_ACTIF = 1", ct,
            new SqlParameter("@code", DateTravailInscriptions));
        return await r.ReadAsync(ct) && r[0] is DateTime d ? d.Date : geste.Maintenant.Date;
    }

    /// <summary>DesignationDebiteursSansCivilite (Inscription.cs:571-578) et le SIREN du PREMIER debiteur, vide s'il n'en a pas
    /// (DebiteursEnd.FirstOrDefault()?.DBEND_NUM_SIREN, PROC_MMA.cs:120). La V2 lit les debiteurs sans ORDER BY (Inscription.cs:521) :
    /// l'ordre de la cle, DBEND_ID_DBEND.</summary>
    private static async Task<(string Designation, string? Siren)> DebiteursAsync(GesteEnCours geste, int idInscription, CancellationToken ct)
    {
        var morceaux = new List<string>();
        string? siren = null;
        await using var r = await geste.LireAsync("""
            SELECT DBEND_DENOMINATION, DBEND_DESIGNATION, DBEND_NUM_SIREN FROM v2.DEBITEUR_END WHERE DBEND_ID_INSCR = @i ORDER BY DBEND_ID_DBEND
            """, ct, new SqlParameter("@i", idInscription));
        while (await r.ReadAsync(ct))
        {
            var denomination = FormeLigne.Texte(r, "DBEND_DENOMINATION");
            var numero = FormeLigne.Texte(r, "DBEND_NUM_SIREN");
            if (morceaux.Count == 0) siren = numero.Length > 0 ? numero : null;
            morceaux.Add((denomination.Length > 0 ? denomination : FormeLigne.Texte(r, "DBEND_DESIGNATION")) + (numero.Length > 0 ? $" ({numero})" : ""));
        }
        return (string.Join(" / ", morceaux), siren);
    }
}
