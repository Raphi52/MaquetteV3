using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Dépôts bénéficiaires » (PROC_DASBEN) : « Enregistrer le dépôt » VALIDE du document relatif au beneficiaire effectif, sur un dossier
/// RCS ou un non-inscrit, avec sa facture et ses editions, au guichet ou en reprise d'un depot dematerialise. Mode d'emploi :
/// EcrivainEcran.cs ; la liste : LecteurDepotsBeneficiaires.cs ; le commun : DepotsRcsV2.cs ; la facture : FacturationV2.cs (lot 3 du
/// plan-0b5d53ce) ; les editions : EditionsRcsV2.cs (lot 4). Plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026 ; complet au lot 7 du
/// plan-0b5d53ce (03/12/2026), sur le modele du DCA (EcrivainComptesAnnuels.cs).
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_DASBEN (chemins relatifs a ce dossier).
///   SAISIES : « Entreprise › Entreprise » (numero de gestion ou de non-inscrit, ETP_RECHERCHE_ENTREPRISE) ; « Actes › Date d'arrivée »,
///   « Date de dépôt », « Code événement » (OPE_ACTES) ; « Acte déposé › Acte », « Date de l'acte » (OPE_ACTE_DEPOSE) ; « Pièces ›
///   Demande dématérialisée » (le numero de la demande qu'un flux ACIS a posee : son DEMAT_DAS, PROC_DASBEN.cs:607-612, :642-646) et
///   « Pièces › Numérisation manuelle » (la case de OPE_DEMAT, OPE_DEMAT.cs:5) ; l'etape « Facturation » (FacturationV2.Saisies : le
///   client, le client d'expedition, les articles, l'encaissement, « Ajout frais réclamation » et « Ajout frais refus », dont les
///   MONTANTS sont ceux que OPE_ACTES affiche en lecture seule, « Précédents refus » et « Précédentes réclamations », OPE_ACTES.cs:17-18 et
///   OPE_ACTES.Designer.cs:98-105, et que la facture reprend) ; l'etape « Éditions » (une case « Sans ... » par edition du tableau).
///   CONTROLES, avant toute ecriture (un refus n'ecrit rien ; chaque refus nomme SON champ, qui passe en rouge -- lot 1 du plan) :
///     0. toute saisie remplie hors de celles-ci refuse (jamais un depot qui ignore ce que l'agent a saisi, comme le DCA) ;
///     1. obligatoires (MetierObligatoire) : Date de depot, Date d'arrivee, Code evenement (OPE_ACTES.Designer.cs:80, :91, :135), Acte et
///        Date de l'acte (OPE_ACTE_DEPOSE.Designer.cs:69, :78) ; en reprise dematerialisee, la date d'arrivee vide prend celle du flux
///        (DMTDAS_DATE_CREATION, PROC_DASBEN.cs:681) ; OPE_ACTES.DoVerifier (OPE_ACTES.cs:150-171), au mot pres : la date d'arrivee et la date
///        de depot au plus le jour du geste, la date de depot d'un an au plus ; une date d'arrivee de plus de six mois AVERTIT (non bloquant) ;
///     2. l'entreprise : un dossier RCS ou un non-inscrit de la base (ModeDASBEN DossierRCS / NonInscrit) ;
///     3. le code evenement est un de ceux que la liste propose (OPE_ACTES.cs:33-55) : un BEN, BENH ou BENM deja depose -> BENM seul ;
///        sinon, pour un dossier immatricule avant le 01/08/2017 -> BENH ou BENM, apres -> BEN ou BENM (DossierRCS.GetCodeEvenementDASBEN,
///        RigMetier _Dossier\DossierRCS.cs:2500-2510) ; pour un non-inscrit, les codes « 1099 » (R_CODEEVENEM_AMITEL) ; l'acte est un abrege
///        de piece (v2.ABREGE_PIECE) ;
///     4. la reprise dematerialisee : la demande nommee est une demande DASBEN qualifiee (Q) portant un DEMAT_DAS non traite (etat <> 10),
///        sur CETTE entreprise (« seuls les dossiers en DEMAT doivent être traités », PROC_DASBEN.cs:644-645) ;
///     5. la facturation (FacturationV2.PreparerAsync) : client, articles du code (PROC_DASBEN._GetArticlesDepotsEtRelances, :1263-1311 :
///        BEN -> 18-BENIMM ; BENH -> 18-BENHISTO et 822 ; BENM -> 18-BENMOD et 822 -- le 822 n'est pas ajoute quand l'article du code le
///        contient deja dans sa composition ; commentaire « numero designation sans civilite », :124-133), 902 en dematerialise (:176-178),
///        tarifes a la date d'arrivee (facture.dateReference, :1344), encaissement ;
///     6. les editions (EditionsRcsV2.ParametresAsync) : le parametre de chaque edition retenue existe ;
///     7. numerotation (RA1, RDB, facture) : un numero refuse, rien d'ecrit.
///   CE QUI S'ECRIT (PROC_DASBEN.cs:1034-1077, ETP_DEPOT.cs:74-121) : l'action du registre « DASBEN » (etat info 2 saisie reprise, etat 2) ;
///   le depot RDB de l'annee du depot, categorie N, non numerise, saisie simplifiee, sans envoi INPI, etat info 1, etat VAX 0101, gratuit
///   pour le code BEN (ticket 7402), etat de transmission M, DATES DE MISE A JOUR INTERGREFFE ET INFOGREFFE du jour et date du drapeau de
///   transmission (:1075-1079), sans BODACC, diffusabilite confidentielle, sans dispense d'annexe ni resultat confidentiel (:1080-1083) ;
///   l'evenement RCS au texte « Dépôt modificatif ou complémentaire relatif au bénéficiaire effectif », objet du depot ; l'acte depose
///   date, decrit « <nom de la piece> du <date> » (:1094-1099) ; la demande DASBEN validee (nom, indicatif, numeros, action ; DMND_FOCUS
///   pour un non-inscrit) -- en reprise dematerialisee, LA demande du flux, que le service MAJFO de RIG v2 reprend ensuite pour repondre
///   au portail (DEMAT_DAS lie a une demande V et a son depot : MajfoDasEdiSortant.cs:41-55 ; la V3 n'appelle aucun service) ;
///   - LA FACTURE (FacturationV2.EcrireAsync) : articles, facture, encaissement, reclamations et refus factures ;
///   - LES EDITIONS (PROC_DASBEN._DoGenererLesEditions, :1443-1520) dans la file des editions de RIG v2 : la lettre d'envoi
///     LOT1_EFORMA2_1_IMP (differee, client d'expedition) ; la facture LOT2_FACTURE_DCA (differee, client facture) ; le certificat
///     LOT1_CDAS_3_IMP (dossier) ou LOT1_CDASNI_1_IMP (non-inscrit), « Certificat bénéficiaire effectif », imprime ; le bordereau de
///     numerisation LOT1_CDAS_2_IMP (immediat, imprime) si le reglage DASBEN_IMP_BNUM vaut 1 -- en dematerialise, si « Numérisation
///     manuelle » est cochee (:1586-1593) ; le KBis LOT1_KBISXML_1_PDF d'un dossier (sans impression) ; libelle source vide (« »), le
///     numero pour le KBis (:1371, :1512) ; file differee du reglage DASBEN_EDITION (:95-110) ; editions immediates quand l'encaissement
///     REMBOURSE un client divers au-dela du rompu sans lettre-cheque (DASBEN_REMBOURSEMENT_IMPR_LOCAL, _imprLocalSiRemboursement :151-159) ;
///     en dematerialise, ni file ni affichage avant impression (:1381-1385).
///   LA REPRISE DE LA SAISIE POUR UN AUTRE DEPOT (le recapitulatif puis la saisie suivante, DoAfterSauveAfterEtape :1626-1634 ; la
///   « validation en masse » qui garde le client d'expedition, :1722-1730) : l'ecran Saisie de la V3 repart vide apres « Enregistrer le
///   dépôt », et le mode PAR LOT (lot 2 du plan) enregistre plusieurs depots d'un coup avec leurs saisies communes (le client
///   d'expedition), une transaction par ligne.
/// Traces : famille « dossier » (le depot), puis la facture et ses editions.
/// RELU CONTRE RIG v2 (reprise Opus, lot 49 du plan-0b5d53ce, 12/12/2026) -- corrige : le commentaire des articles est la designation SANS
/// civilite (_commentaireArticle, PROC_DASBEN.cs:125-133) ; la composition d'un titre se lit a sa correspondance a la DATE DE DEPOT (_dateDepot,
/// :1268-1283), la tarification restant a la date d'arrivee (:1344) ; ajoute : le mode « Tarifer » (:1469, :1495), LA RECLAMATION ET LE REFUS
/// (RefuserOuReclamerAsync, en-tete de la methode) que l'ecran n'offrait pas. Le KBIS XML : RIG v2 le recompose par l'edition LOT1_KBISXML_1_PDF
/// que le depot pose (processusEditionKBISXML.Executer, Outils\DLL\PROC_ProcessusEdition\KBIS\processusEditionKBISXML.cs:19-20 :
/// MiseAjourKBisXml(demande)) -- la V3 pose cette edition, et pas de message batch (MessagesBatchV2), que RIG v2 ne pose pas pour un depot.
/// RIG_DEV (la copie du 04/12/2026) : DASBEN_ACTIF 0, aucune demande DASBEN -- les depots BEN y passent par le DAS (D1918400463...).
/// </summary>
// fix-ok: reprise Opus du lot 7 (lot 49 du plan-0b5d53ce, 12/12/2026) -- cause mesuree en relisant PROC_DASBEN.cs : la reclamation, le refus et
// « Tarifer » manquaient, le commentaire gardait la civilite, le 822 se cherchait a la correspondance de la date d'arrivee.
// fix-ok: extension, pas un correctif (lot 7 du plan-0b5d53ce, 03/12/2026) -- le depot s'enregistrait sans facture, editions, reprise
// dematerialisee ni dates de mise a jour (manque mesure au banc : PROC_DASBEN.gestes blocs 4 et 5, message « ne sont pas reprises ») ;
// chaque refus nomme desormais son champ (lot 1).
internal sealed class EcrivainDepotsBeneficiaires : IEcrivainEcran
{
    internal const string NomEcran = "Dépôts bénéficiaires";

    /// <summary>Le code processus de la demande et de l'action (ACTRC_CODE_PROSS = "DASBEN", PROC_DASBEN.cs:1044).</summary>
    internal const string CodeProcessus = "DASBEN";

    /// <summary>Les etapes et champs du descripteur PROC_DASBEN (Ouvrir.cs), au mot pres.</summary>
    internal const string EtapeEntreprise = "Entreprise", EtapeActes = "Actes", EtapeActe = "Acte déposé", EtapePieces = "Pièces";

    internal const string ChampEntreprise = "Entreprise", ChampDateArrivee = "Date d'arrivée", ChampDateDepot = "Date de dépôt",
                          ChampCode = "Code événement", ChampActe = "Acte", ChampDateActe = "Date de l'acte",
                          ChampDemat = "Demande dématérialisée", ChampNumerisation = "Numérisation manuelle";

    /// <summary>Les cases de l'etape « Éditions » (le tableau des editions de RIG v2).</summary>
    internal const string SansLettreEnvoi = "Sans lettre d'envoi", SansFacture = "Sans facture", SansCertificat = "Sans certificat",
                          SansBordereau = "Sans bordereau de numérisation", SansKbis = "Sans Kbis", SansLettreRefus = "Sans lettre de refus",
                          SansLettreReclamation = "Sans lettre de réclamation";

    internal static readonly string[] CasesEditions = [SansLettreEnvoi, SansFacture, SansCertificat, SansBordereau, SansKbis, SansLettreRefus, SansLettreReclamation];

    // fix-ok: mesure le 26/11/2026 (lot 5) -- les numeros de ligne V2 cites venaient d'un extrait sans lignes vides ; relus par
    // grep -n dans PROC_DASBEN\ETP_DEPOT\ETP_DEPOT.cs (le texte est a la ligne 80, le non-inscrit de la demande aux lignes 92-95).
    /// <summary>Le texte de l'evenement RCS d'un depot de beneficiaires (PROC_DASBEN\ETP_DEPOT\ETP_DEPOT.cs:80).</summary>
    internal const string TexteEvenement = "Dépôt modificatif ou complémentaire relatif au bénéficiaire effectif";

    /// <summary>Les seules saisies lues ; toute autre remplie refuse (controle 0).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        GesteEcran.Cle(EtapeEntreprise, ChampEntreprise), GesteEcran.Cle(EtapeActes, ChampDateArrivee), GesteEcran.Cle(EtapeActes, ChampDateDepot),
        GesteEcran.Cle(EtapeActes, ChampCode), GesteEcran.Cle(EtapeActe, ChampActe), GesteEcran.Cle(EtapeActe, ChampDateActe),
        GesteEcran.Cle(EtapePieces, ChampDemat), GesteEcran.Cle(EtapePieces, ChampNumerisation), .. ReclamationRefusV2.Saisies,
        .. FacturationV2.Saisies, GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampModeFacturation), .. EditionsRcsV2.Saisies(CasesEditions),
    ];

    public string Procedure => "PROC_DASBEN";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";

    private static IssueGeste Rouge(string etape, string champ, string message) => IssueGeste.Refuser(IssueGeste.Champ(etape, champ, message));

    /// <summary>La demande d'un flux dematerialise reprise par l'agent : son id, sa date d'arrivee (le DEMAT_DAS), son entreprise.</summary>
    private sealed record DemandeDemat(int Id, DateTime? Arrivee, int? IdDossier, int? IdNonInscrit);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        // 0. Une saisie non lue.
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key)) is { Key: { } nonLue })
            return IssueGeste.Refuser(EcrivainComptesAnnuels.SaisieNonLue(nonLue).Replace("« Valider le dépôt »", "« Enregistrer le dépôt »", StringComparison.Ordinal));

        // 4 (lu d'abord : il pre-remplit la date d'arrivee). La demande d'un flux dematerialise.
        DemandeDemat? demat = null;
        if (S(EtapePieces, ChampDemat) is { Length: > 0 } numeroDemat)
        {
            demat = await DemandeDematAsync(geste, numeroDemat, ct);
            if (demat is null)
                return Rouge(EtapePieces, ChampDemat, $"Aucune demande DASBEN qualifiée venue d'un flux dématérialisé (ACIS) ne porte le numéro « {numeroDemat} » dans la base du greffe.");
        }
        else if (Coche(S(EtapePieces, ChampNumerisation)))
            return Rouge(EtapePieces, ChampNumerisation, "La numérisation manuelle ne vaut que pour un dépôt dématérialisé : saisissez sa demande, ou décochez la case.");
        // Le mode du tableau de facturation (ULTGroupRadioModeFactu ; PROC_DASBEN.cs:1469 et :1495 : « Tarifer » n'edite pas la facture).
        var modeFacturation = S(FacturationV2.Etape, FacturationV2.ChampModeFacturation);
        if (modeFacturation.Length > 0 && modeFacturation is not (FacturationV2.ModeFacturer or FacturationV2.ModeTarifer))
            return FacturationV2.Erreur(FacturationV2.ChampModeFacturation,
                $"« {modeFacturation} » n'est pas un mode de facturation : « {FacturationV2.ModeFacturer} » ou « {FacturationV2.ModeTarifer} ».");
        var tarifer = modeFacturation == FacturationV2.ModeTarifer;
        // La reclamation et le refus (etP_RECLAM_REFUS, PROC_DASBEN.cs:371-374 : evenement RINFO, motifs du depot d'actes).
        if (ReclamationRefusV2.Decision(geste) is { Length: > 0 } decision)
            return await RefuserOuReclamerAsync(geste, decision == ReclamationRefusV2.Refuser, demat, tarifer, ct);

        // 1. Obligatoires et dates (OPE_ACTES.DoVerifier).
        var texteArrivee = S(EtapeActes, ChampDateArrivee);
        if (texteArrivee.Length == 0 && demat?.Arrivee is { } arriveeFlux) texteArrivee = arriveeFlux.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var obligatoires = new List<ChampEnErreur>();
        foreach (var (etape, champ, valeur) in new[]
                 {
                     (EtapeEntreprise, ChampEntreprise, S(EtapeEntreprise, ChampEntreprise)), (EtapeActes, ChampDateArrivee, texteArrivee),
                     (EtapeActes, ChampDateDepot, S(EtapeActes, ChampDateDepot)), (EtapeActes, ChampCode, S(EtapeActes, ChampCode)),
                     (EtapeActe, ChampActe, S(EtapeActe, ChampActe)), (EtapeActe, ChampDateActe, S(EtapeActe, ChampDateActe)),
                 })
            if (valeur.Length == 0) obligatoires.Add(IssueGeste.Champ(etape, champ, Obligatoire($"{etape} › {champ}")));
            else if (champ.StartsWith("Date", StringComparison.Ordinal) && Date(valeur) is null)
                obligatoires.Add(IssueGeste.Champ(etape, champ, $"« {etape} › {champ} » : date illisible ({valeur})."));
        if (obligatoires.Count > 0) return IssueGeste.Refuser([.. obligatoires]);
        var arrivee = Date(texteArrivee)!.Value.Date;
        var dateDepot = Date(S(EtapeActes, ChampDateDepot))!.Value.Date;
        var dateActe = Date(S(EtapeActe, ChampDateActe))!.Value.Date;
        var jour = geste.Maintenant.Date;
        var dates = new List<ChampEnErreur>();
        if (arrivee > jour) dates.Add(IssueGeste.Champ(EtapeActes, ChampDateArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour."));
        if (dateDepot > jour) dates.Add(IssueGeste.Champ(EtapeActes, ChampDateDepot, "La date de dépôt doit être antérieure ou égale à la date du jour."));
        if (dateDepot < jour.AddYears(-1)) dates.Add(IssueGeste.Champ(EtapeActes, ChampDateDepot, "La date de dépôt ne doit pas dater de plus d'un an."));
        if (dates.Count > 0) return IssueGeste.Refuser([.. dates]);

        // 2. L'entreprise.
        var numero = S(EtapeEntreprise, ChampEntreprise).Replace(" ", "", StringComparison.Ordinal);
        if (await DepotsRcsV2.TrouverAsync(geste, numero, ct) is not { } entite)
            return Rouge(EtapeEntreprise, ChampEntreprise, DepotsRcsV2.Introuvable(numero));
        if (demat is not null && (demat.IdDossier is { } d && (!entite.EstDossier || entite.Id != d) || demat.IdNonInscrit is { } n && (entite.EstDossier || entite.Id != n)))
            return Rouge(EtapeEntreprise, ChampEntreprise, $"La demande dématérialisée {S(EtapePieces, ChampDemat)} porte sur une autre entreprise : en dépôt dématérialisé, seule l'entreprise du flux se traite.");
        // 3. Le code evenement et l'acte.
        var code = S(EtapeActes, ChampCode);
        var proposes = await CodesProposesAsync(geste, entite, ct);
        if (!proposes.Contains(code, StringComparer.Ordinal))
            return Rouge(EtapeActes, ChampCode, $"Le code événement « {code} » n'est pas proposé pour {entite.Designation} ({entite.Numero}) : " +
                                                $"{(proposes.Count == 0 ? "aucun code" : string.Join(", ", proposes))}.");
        var acte = S(EtapeActe, ChampActe);
        if (await NomPieceAsync(geste, acte, ct) is not { } nomPiece) return Rouge(EtapeActe, ChampActe, $"Acte inconnu dans la base du greffe : « {acte} ».");

        // 5. La facturation, tarifee a la date d'arrivee (facture.dateReference, PROC_DASBEN.cs:1344).
        var articles = await ArticlesAsync(geste, entite, code, demat is not null, dateDepot, ct);
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, CodeProcessus, articles, arrivee, inpi: false, ct);
        if (facturation is null) return refusFacturation!;

        // 6. Les editions, controlees avant toute ecriture.
        var reglageEdition = await FacturationV2.ReglageAsync(geste, "DASBEN_EDITION", ct);
        var bordereau = demat is not null ? Coche(S(EtapePieces, ChampNumerisation)) : await FacturationV2.ReglageAsync(geste, "DASBEN_IMP_BNUM", ct) == "1";
        var immediat = await RemboursementLocalAsync(geste, facturation, ct);
        if (tarifer) geste.Calculer($"Mode « {FacturationV2.ModeTarifer} » : ces articles seront tarifés sans facture ni édition de la facture, facturés plus tard.");
        IEnumerable<EditionsRcsV2.EditionPrevue> SelonMode(IEnumerable<EditionsRcsV2.EditionPrevue> prevues)
            => tarifer ? prevues.Where(p => p.Case != SansFacture) : prevues;
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste,
            EditionsRcsV2.Retenues(geste, SelonMode(Editions(0, entite, bordereau, immediat, demat is not null, null, null))), ct);
        if (parametres is null) return refusEdition!;

        // Le depot (PROC_DASBEN._CreateDepot, :1057-1104 ; ETP_DEPOT.cs:74-121).
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEPOT_RCS", ct);
        var enPlus = new Dictionary<string, object?>
        {
            ["DPTRC_DATE_MAJ_INTERG"] = jour, ["DPTRC_DATE_MAJ_INFOG"] = jour, ["DPTRC_ETAT_TRANSMISSION"] = "M",
            ["DPTRC_DATE_MODIF_FLAG_TRANS"] = geste.Maintenant, ["DPTRC_SANS_BODACC"] = false, ["DPTRC_DIFFUSABILITE_CONFIDENTIELLE"] = true,
            ["DPTRC_DISPENSE_ANNEXE"] = false, ["DPTRC_RESULTAT_CONFIDENTIEL"] = false,
        }.Where(c => colonnes.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value);
        var (depot, refus) = await DepotsRcsV2.EcrireAsync(geste, new DepotsRcsV2.DepotSaisi(CodeProcessus, entite, arrivee, dateDepot, "N", "RDB",
            EnvoiInpi: false, Gratuit: code == "BEN", SaisieSimplifiee: true, EtatVax: "0101", code, DateEffet: null, TexteEvenement, acte, dateActe,
            DescriptionActe: $"{nomPiece} du {dateActe:dd/MM/yyyy}")
        { DepotEnPlus = enPlus, IdDemandeExistante = demat?.Id, Focus = !entite.EstDossier }, ct);
        if (depot is null) return Rouge(EtapeActes, ChampDateDepot, refus!);

        // La facture.
        string numeroDemande;
        int idAffaire;
        await using (var r = await geste.LireAsync("SELECT DMND_NUM_DEMANDE, DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_ID_DMND = @id", ct,
                         new SqlParameter("@id", depot.IdDemande)))
        {
            await r.ReadAsync(ct);
            numeroDemande = r.GetString(0).Trim();
            idAffaire = r.GetInt32(1);
        }
        FacturationV2.Facturation? facture = null;
        FacturationV2.Tarification? tarification = null;
        int? idClientCree;
        int idClientFacture;
        if (tarifer)
        {
            (tarification, idClientCree) = await FacturationV2.TarifierAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(depot.IdDemande, numeroDemande, idAffaire), ct);
            idClientFacture = facturation.Client.Id ?? idClientCree!.Value;
        }
        else
        {
            (facture, idClientCree, var refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(depot.IdDemande, numeroDemande, idAffaire), ct);
            if (facture is null) return FacturationV2.Erreur(FacturationV2.ChampArticles, refusFacture!);
            idClientFacture = facture.Facture.Client;
        }

        // Les editions : la facture au client facture, le reste au client d'expedition (PROC_DASBEN.cs:1612 : DMND_ID_CLIENT_EXPEDITION).
        var clientFacture = await EditionsRcsV2.DestinataireAsync(geste, idClientFacture, null, ct);
        var expedition = facturation.Expedition?.Id is { } idExpedition && idExpedition != idClientFacture
            ? await EditionsRcsV2.DestinataireAsync(geste, idExpedition, null, ct) : clientFacture;
        if (expedition is not null && await DemandeClotureeV2.ColonneAsync(geste, "v2.DEMANDE", "DMND_ID_CLIENT_EXPEDITION", ct))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_CLIENT_EXPEDITION = @c WHERE DMND_ID_DMND = @id", ct,
                new SqlParameter("@c", expedition.IdClient), new SqlParameter("@id", depot.IdDemande));
        var editions = await EditionsRcsV2.EcrireAsync(geste, entite,
            [.. EditionsRcsV2.Retenues(geste, SelonMode(Editions(depot.IdDemande, entite, bordereau, immediat, demat is not null, clientFacture, expedition)))],
            parametres, demat is not null ? "" : EditionsRcsV2.FileDifferee(reglageEdition, expedition), ct);

        var message = $"Dépôt {depot.NumeroDepot} enregistré dans la base du greffe pour {entite.Designation} ({entite.Numero}), arrivée {depot.NumeroArrivee}" +
                      (demat is null ? "" : $", demande dématérialisée {numeroDemande} validée pour la réponse au portail (flux MAJFO de RIG v2)") +
                      $" ; {(facture is not null ? facture.Message() : tarification!.Message())} ; {EditionsRcsV2.Message(editions)}.";
        if (arrivee < jour.AddMonths(-6)) message += " Attention : La date d'arrivée ne doit pas dater de plus de 6 mois.";
        return IssueGeste.Ecrit(message, [depot.IdDemande.ToString(CultureInfo.InvariantCulture)],
        [
            DepotsRcsV2.Trace("dépôt bénéficiaires", depot, entite, code), .. facture is not null ? facture.Traces(idClientCree) : tarification!.Traces(idClientCree),
            .. EditionsRcsV2.Traces(editions),
        ]);
    }

    /// <summary>
    /// LA RECLAMATION ET LE REFUS du depot (etP_RECLAM_REFUS de PROC_DASBEN : evenement RINFO, motifs du depot d'actes, PROC_DASBEN.cs:371-374 ;
    /// ecritures du depot, ETP_DEPOT.cs:50-72 ; editions, PROC_DASBEN.cs:1455-1483). Controles avant toute ecriture : l'entreprise, la date
    /// d'arrivee (le jour si vide, celle du flux en reprise dematerialisee), le motif (ReclamationRefusV2.MotifAsync : obligatoire, ouvert a la
    /// reclamation ou au refus d'un depot d'actes, R_CODEMOTIF_DAS_RECL / _REF), la facture d'un refus facture et les editions. Ecrit : l'action
    /// « DASBEN » sans depot en etat 1 et la demande refusee (O) ou reclamee (N) -- la demande du flux en reprise (DepotsRcsV2.EcrireSansDepotAsync) ;
    /// l'evenement attendu RINFO, son detail et son motif, RETOURNER au refus (OPE_EVT_ATTENDU.cs:74-83) ; la ligne a facturer plus tard
    /// (AddReclamationRefus, ETP_DEPOT.cs:56-71 : toujours en reclamation, au refus si la demande n'est pas facturee, envoi « LS » -- le parametre
    /// par defaut, que le DASBEN ne change jamais) ; LE REFUS FACTURE si DASBEN_GENERE_FACTURE_REFUS vaut 1 (MetierFacture : les articles du reglage
    /// DASBEN_TARIFS_REFUS, commentaire « designation - demande », PROC_DASBEN.cs:1343-1348, les frais non factures des cases) ou tarife
    /// (« Tarifer ») ; la lettre de refus LOT1_ARECLARET_20_IMP et la facture LOT2_FACTURE, immediates, au client facture ; la lettre de
    /// reclamation LOT1_ARECLAREJ_8_IMP, immediate, au client d'expedition. NON REPRIS, nomme : l'envoi en recommande (DASBEN_REFUS_LRAR,
    /// DASBEN_RECLAM_LRAR : sa lettre recommandee a l'adresse de l'etablissement referent, PROC_DASBEN.cs:918-955 -- 0 dans RIG_DEV) refuse le
    /// geste en le disant ; l'encaissement d'une reclamation (DASBEN_ENCAISSEMENT_RECLAMATION, :1214-1240).
    /// </summary>
    private static async Task<IssueGeste> RefuserOuReclamerAsync(GesteEnCours geste, bool refus, DemandeDemat? demat, bool tarifer, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        var numero = S(EtapeEntreprise, ChampEntreprise).Replace(" ", "", StringComparison.Ordinal);
        if (numero.Length == 0) return Rouge(EtapeEntreprise, ChampEntreprise, Obligatoire($"{EtapeEntreprise} › {ChampEntreprise}"));
        if (await DepotsRcsV2.TrouverAsync(geste, numero, ct) is not { } entite) return Rouge(EtapeEntreprise, ChampEntreprise, DepotsRcsV2.Introuvable(numero));
        if (demat is not null && (demat.IdDossier is { } d && (!entite.EstDossier || entite.Id != d) || demat.IdNonInscrit is { } n && (entite.EstDossier || entite.Id != n)))
            return Rouge(EtapeEntreprise, ChampEntreprise, $"La demande dématérialisée {S(EtapePieces, ChampDemat)} porte sur une autre entreprise : en dépôt dématérialisé, seule l'entreprise du flux se traite.");
        var jour = geste.Maintenant.Date;
        var arrivee = demat?.Arrivee ?? jour;
        if (S(EtapeActes, ChampDateArrivee) is { Length: > 0 } texte)
        {
            if (Date(texte) is not { } lue) return Rouge(EtapeActes, ChampDateArrivee, $"« {EtapeActes} › {ChampDateArrivee} » : date illisible ({texte}).");
            if (lue.Date > jour) return Rouge(EtapeActes, ChampDateArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour.");
            arrivee = lue.Date;
        }
        var (motif, erreursMotif) = await ReclamationRefusV2.MotifAsync(geste, "R_CODEMOTIF_DAS_RECL", "R_CODEMOTIF_DAS_REF", ct);
        if (erreursMotif.Count > 0) return IssueGeste.Refuser([.. erreursMotif]);
        var lrar = refus ? "DASBEN_REFUS_LRAR" : "DASBEN_RECLAM_LRAR";
        if (await FacturationV2.ReglageAsync(geste, lrar, ct) == "1")
            return IssueGeste.Refuser(IssueGeste.Champ(ReclamationRefusV2.Etape, ReclamationRefusV2.ChampDecision,
                $"Le greffe envoie {(refus ? "les refus" : "les réclamations")} des bénéficiaires effectifs en recommandé ({lrar}) : la lettre recommandée à l'établissement référent n'est pas reprise dans la V3, rien n'est enregistré."));
        var facturer = refus && await FacturationV2.ReglageAsync(geste, "DASBEN_GENERE_FACTURE_REFUS", ct) == "1";
        if (tarifer && !facturer)
            return FacturationV2.Erreur(FacturationV2.ChampModeFacturation, refus
                ? "Le greffe ne facture pas les refus des bénéficiaires effectifs (DASBEN_GENERE_FACTURE_REFUS) : il n'y a rien à tarifer ; videz « Mode de facturation »."
                : "Une réclamation n'a pas de facturation : il n'y a rien à tarifer ; videz « Mode de facturation ».");

        // Le refus facture : les articles d'UN refus (LstArticlesRefus), commentaire « designation - demande » pose apres la numerotation.
        const string Marque = "\u0001demande";
        FacturationV2.Preparation? facturation = null;
        if (facturer)
        {
            var dateDepot = Date(S(EtapeActes, ChampDateDepot))?.Date ?? jour;
            var (articles, motifArticles) = await FacturationV2.ArticlesDasbenAsync(geste, refus: true, lrar: false, Marque, dateDepot, ct);
            if (motifArticles is not null) return FacturationV2.Erreur(FacturationV2.ChampArticles, motifArticles);
            var (prep, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, CodeProcessus, articles, arrivee, inpi: false, ct);
            if (prep is null) return refusFacturation!;
            facturation = prep;
        }
        var lettre = refus ? "LOT1_ARECLARET_20_IMP" : "LOT1_ARECLAREJ_8_IMP";
        var caseLettre = refus ? SansLettreRefus : SansLettreReclamation;
        var prevues = new List<EditionsRcsV2.EditionPrevue> { new(caseLettre, lettre, 0, EditionsRcsV2.TypeEdition.Immediat, " ", null) };
        if (facturer && !tarifer) prevues.Add(new(SansFacture, "LOT2_FACTURE", 0, EditionsRcsV2.TypeEdition.Immediat, " ", null));
        var (parametres, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, prevues), ct);
        if (parametres is null) return refusEdition!;

        var etat = refus ? "O" : "N";
        var (action, refusAction) = await DepotsRcsV2.EcrireSansDepotAsync(geste, CodeProcessus, entite, arrivee, etat, ct, demat?.Id);
        if (action is null) return IssueGeste.Refuser(refusAction!);
        await ReclamationRefusV2.EcrireAsync(geste, action.IdDemande, "RINFO", etat, motif!, null, ct);
        if (refus) await ReclamationRefusV2.RetournerAsync(geste, action.IdDemande, geste.Maintenant, ct);

        FacturationV2.Facturation? facture = null;
        FacturationV2.Tarification? tarification = null;
        int? idClientCree = null;
        if (facturation is not null)
        {
            var designation = $"{entite.Designation} - {action.NumeroDemande}";
            facturation = facturation with { Lignes = [.. facturation.Lignes.Select(l => l.Commentaire == Marque ? l with { Commentaire = designation } : l)] };
            var aFacturer = new FacturationV2.DemandeAFacturer(action.IdDemande, action.NumeroDemande, action.IdAffaire);
            if (tarifer) (tarification, idClientCree) = await FacturationV2.TarifierAsync(geste, facturation, aFacturer, ct);
            else
            {
                (facture, idClientCree, var refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, aFacturer, ct);
                if (facture is null) return IssueGeste.Refuser(refusFacture!);
                await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_FACTURE = 1 WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", action.IdDemande));
            }
        }
        if (facture is null) await ReclamationRefusV2.AFacturerAsync(geste, entite, action.IdDemande, null, CodeProcessus, etat, "LS", ct);

        // Les editions : la lettre de refus au client facture (_AjouteAdresse(cnx, …, facture.client), :1458), celle de reclamation au client
        // d'expedition (:1478) ; sans facture, les clients saisis dans « Facturation ».
        var clientFacture = facture is not null ? await EditionsRcsV2.DestinataireAsync(geste, facture.Facture.Client, null, ct)
            : facturation?.Client.Id is { } idClient ? await EditionsRcsV2.DestinataireAsync(geste, idClient, null, ct)
            : await EcrivainDepotsActes.ClientSaisiAsync(geste, FacturationV2.ChampClient, ct);
        var expedition = facturation?.Expedition?.Id is { } idExpedition ? await EditionsRcsV2.DestinataireAsync(geste, idExpedition, null, ct)
            : await EcrivainDepotsActes.ClientSaisiAsync(geste, FacturationV2.ChampExpedition, ct) ?? clientFacture;
        var aEcrire = new List<EditionsRcsV2.EditionPrevue> { new(caseLettre, lettre, action.IdDemande, EditionsRcsV2.TypeEdition.Immediat, " ", refus ? clientFacture : expedition) };
        if (facture is not null) aEcrire.Add(new(SansFacture, "LOT2_FACTURE", action.IdDemande, EditionsRcsV2.TypeEdition.Immediat, " ", clientFacture));
        var editions = await EditionsRcsV2.EcrireAsync(geste, entite, [.. EditionsRcsV2.Retenues(geste, aEcrire)], parametres, "", ct);

        var message = $"{(refus ? "Refus" : "Réclamation")} du dépôt de bénéficiaires enregistré dans la base du greffe pour {entite.Designation} ({entite.Numero})" +
                      (demat is null ? "" : $" (demande dématérialisée {action.NumeroDemande})") + $", arrivée {action.NumeroArrivee}, motif {motif!.Code} ; " +
                      (facture is not null ? facture.Message() : tarification is not null ? tarification.Message() : "frais à facturer au prochain dépôt (lettre simple)") +
                      $" ; {EditionsRcsV2.Message(editions)}.";
        var traces = new List<TraceGeste>
        {
            new("dossier", $"{(refus ? "le refus" : "la réclamation")} du dépôt de bénéficiaires de {entite.Numero}", action.IdAction.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string> { ["Arrivée"] = action.NumeroArrivee, ["État"] = etat, ["Motif"] = motif.Code, ["Demande"] = action.NumeroDemande }),
        };
        if (facture is not null) traces.AddRange(facture.Traces(idClientCree));
        if (tarification is not null) traces.AddRange(tarification.Traces(idClientCree));
        traces.AddRange(EditionsRcsV2.Traces(editions));
        return IssueGeste.Ecrit(message, [action.IdDemande.ToString(CultureInfo.InvariantCulture)], [.. traces]);
    }

    /// <summary>
    /// Les editions d'un DASBEN valide (PROC_DASBEN._DoGenererLesEditions, :1478-1520), dans l'ordre de RIG v2 : lettre d'envoi, facture,
    /// certificat, bordereau de numerisation, KBis d'un dossier. <paramref name="immediat"/> : le remboursement imprime au greffe (:1480-1500) ;
    /// <paramref name="demat"/> : ni affichage avant impression (:1381-1385). <paramref name="idDemande"/> 0 et destinataires nuls : la liste
    /// des parametres a controler avant toute ecriture.
    /// </summary>
    internal static IEnumerable<EditionsRcsV2.EditionPrevue> Editions(int idDemande, DepotsRcsV2.EntiteRcs entite, bool bordereau, bool immediat,
        bool demat, EditionsRcsV2.Destinataire? clientFacture, EditionsRcsV2.Destinataire? expedition)
    {
        const string Envoi = "envoi";
        var type = immediat ? EditionsRcsV2.TypeEdition.Immediat : EditionsRcsV2.TypeEdition.Differe;
        bool? avant = demat ? false : null;
        yield return new(SansLettreEnvoi, "LOT1_EFORMA2_1_IMP", idDemande, type, " ", expedition) { Partage = Envoi, AvantImpression = avant };
        yield return new(SansFacture, "LOT2_FACTURE_DCA", idDemande, type, " ", clientFacture) { AvantImpression = avant };
        yield return new(SansCertificat, entite.EstDossier ? "LOT1_CDAS_3_IMP" : "LOT1_CDASNI_1_IMP", idDemande, type, " ", expedition)
            { Partage = Envoi, LibelleDocument = "Certificat bénéficiaire effectif", Imprimer = true, AvantImpression = avant };
        if (bordereau)
            yield return new(SansBordereau, "LOT1_CDAS_2_IMP", idDemande, EditionsRcsV2.TypeEdition.Immediat, " ", expedition)
                { Partage = Envoi, LibelleDocument = "Bordereau de numérisation acte", Imprimer = true, AvantImpression = avant };
        if (entite.EstDossier)
            yield return new(SansKbis, "LOT1_KBISXML_1_PDF", idDemande, immediat ? EditionsRcsV2.TypeEdition.Immediat : EditionsRcsV2.TypeEdition.Aucune,
                null, null) { AvantImpression = avant };
    }

    /// <summary>
    /// Les articles du depot (PROC_DASBEN._GetArticlesDepotsEtRelances, :1263-1311) : le titre du code (BEN 18-BENIMM, BENH 18-BENHISTO,
    /// BENM 18-BENMOD), commentaire « numero designation sans civilite » (_commentaireArticle, :124-133) ; le 822 apres BENH et BENM si la
    /// composition de l'article, apres correspondance a la DATE DE DEPOT (_dateDepot, :1268-1283), ne le contient pas deja ; le 902 d'un depot
    /// dematerialise (:1330).
    /// </summary>
    private static async Task<List<FacturationV2.ArticleDemande>> ArticlesAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, string code,
        bool demat, DateTime dateDepot, CancellationToken ct)
    {
        var commentaire = $"{entite.Numero} {EcrivainDepotsActes.SansCivilite(entite.Designation)}";
        var titre = code switch { "BEN" => "18-BENIMM", "BENH" => "18-BENHISTO", "BENM" => "18-BENMOD", _ => null };
        var articles = new List<FacturationV2.ArticleDemande>();
        if (titre is not null)
        {
            articles.Add(new FacturationV2.ArticleDemande(titre, 1, commentaire));
            if (code != "BEN" && !await Contient822Async(geste, await FacturationV2.CorrespondanceAsync(geste, titre, dateDepot, ct) ?? titre, ct))
                articles.Add(new FacturationV2.ArticleDemande("822", 1));
        }
        if (demat) articles.Add(new FacturationV2.ArticleDemande("902", 1));
        return articles;
    }

    /// <summary>La composition de l'article <paramref name="code"/> (Article.LitComposition) contient-elle l'article 822 ?</summary>
    private static async Task<bool> Contient822Async(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.ARTICLE_COMPOSITION", ct)) return false;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) 1 FROM v2.ARTICLE AS p
            JOIN v2.ARTICLE_COMPOSITION AS c ON c.X_ARTCP_ID_ARTCL_PERE = p.ARTCL_ID_ARTCL
            JOIN v2.ARTICLE AS f ON f.ARTCL_ID_ARTCL = c.X_ARTCP_ID_ARTCL_FILS
            WHERE p.ARTCL_CODE_ARTICLE_RIG = @c AND f.ARTCL_CODE_ARTICLE_RIG = '822'
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct);
    }

    /// <summary>
    /// _imprLocalSiRemboursement (PROC_DASBEN.cs:151-159) : le reglage DASBEN_REMBOURSEMENT_IMPR_LOCAL vaut 1, le client facture est un client
    /// divers (D), l'encaissement est negatif et depasse le rompu du greffe (GRPAR_ROMPU), sans lettre-cheque des trop-percus
    /// (GRPAR_USE_LC_TROP_PERCU) -- soc.ParametreGreffe, la table GREFFE_PARAMETRE reprise. Le DAS a la meme regle (PROC_DAS._IsImpressionLocale
    /// SiRemboursement, PROC_DAS.cs:191-208), sur son reglage DAS_REMBOURSEMENT_IMPR_LOCAL et pour tout client autre qu'un client en compte (C) :
    /// <paramref name="reglage"/> et <paramref name="client"/> les donnent.
    /// </summary>
    internal static async Task<bool> RemboursementLocalAsync(GesteEnCours geste, FacturationV2.Preparation p, CancellationToken ct,
        string reglage = "DASBEN_REMBOURSEMENT_IMPR_LOCAL", Func<string?, bool>? client = null)
    {
        if (p.Encaissement?.Montant is not { } montant || montant >= 0 || !(client ?? (t => t == "D"))(p.Client.Type)) return false;
        if (await FacturationV2.ReglageAsync(geste, reglage, ct) != "1") return false;
        decimal rompu = 0;
        var lettreCheque = false;
        await using (var r = await geste.LireAsync("""
            SELECT Colonne, CONVERT(nvarchar(100), Valeur) FROM soc.ParametreGreffe WHERE Colonne IN ('GRPAR_ROMPU', 'GRPAR_USE_LC_TROP_PERCU')
            """, ct))
            while (await r.ReadAsync(ct))
            {
                var valeur = r.IsDBNull(1) ? "" : r.GetString(1).Trim();
                if (r.GetString(0) == "GRPAR_ROMPU") decimal.TryParse(valeur.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out rompu);
                else lettreCheque = valeur is "1" or "True" or "true";
            }
        return Math.Abs(montant) > rompu && !lettreCheque;
    }

    /// <summary>La demande DASBEN qualifiee d'un flux dematerialise (un DEMAT_DAS non traite, hors ARRIVEE et J0001 comme le service
    /// MAJFO) ; null sinon.</summary>
    private static async Task<DemandeDemat?> DemandeDematAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.DEMAT_DAS", ct)) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.DMND_ID_DMND, x.DMTDAS_DATE_CREATION, d.DMND_ID_DSRCS, d.DMND_ID_AUTRE
            FROM v2.DEMANDE AS d WITH (UPDLOCK) JOIN v2.DEMAT_DAS AS x ON x.DMTDAS_ID_DMND = d.DMND_ID_DMND
            WHERE d.DMND_NUM_DEMANDE = @n AND d.DMND_CODE_PROSS = 'DASBEN' AND d.DMND_ETAT_DEMANDE = 'Q'
                  AND ISNULL(x.DMTDAS_ETAT_TRAITEMENT, '') <> '10' AND ISNULL(x.DMTDAS_CODE_EMETTEUR, '') NOT IN ('ARRIVEE', 'J0001')
            """, ct, new SqlParameter("@n", numero.Trim()));
        if (!await r.ReadAsync(ct)) return null;
        int? Id(int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i), CultureInfo.InvariantCulture);
        return new DemandeDemat(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetDateTime(1).Date, Id(2), Id(3));
    }

    /// <summary>Le nom de la piece <paramref name="acte"/> (ABREGE_PIECE.R_ABREGEPIEC_NOM_PIECE, PROC_DASBEN.cs:1097-1098), sinon son
    /// abrege ; null si l'abrege n'existe pas.</summary>
    private static async Task<string?> NomPieceAsync(GesteEnCours geste, string acte, CancellationToken ct)
    {
        if (!await DepotsRcsV2.PieceExisteAsync(geste, acte, ct)) return null;
        if (!await DemandeClotureeV2.ColonneAsync(geste, "v2.ABREGE_PIECE", "R_ABREGEPIEC_NOM_PIECE", ct)) return acte;
        await using var r = await geste.LireAsync("SELECT R_ABREGEPIEC_NOM_PIECE FROM v2.ABREGE_PIECE WHERE R_ABREGEPIEC_VALEUR = @p", ct, new SqlParameter("@p", acte));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Trim() is { Length: > 0 } nom ? nom : acte;
    }

    /// <summary>Les codes que la liste de RIG v2 propose pour <paramref name="e"/> (OPE_ACTES.cs:33-55, DossierRCS.cs:2500-2510).</summary>
    private static async Task<IReadOnlyList<string>> CodesProposesAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs e, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) 1 FROM rec.ActionRegistre AS a JOIN v2.ACTE_DEPOSE AS ad ON ad.ACTDP_ID_DPTRC = a.IdDepot
            WHERE a.{(e.EstDossier ? "IdDossier" : "IdNonInscrit")} = @id AND ad.ACTDP_ABREGE_PIECE IN ('BEN', 'BENH', 'BENM')
            """, ct, new SqlParameter("@id", e.Id)))
            if (await r.ReadAsync(ct)) return ["BENM"];
        if (e.EstDossier) return e.Immatriculation < new DateTime(2017, 8, 1) ? ["BENH", "BENM"] : ["BEN", "BENM"];
        var codes = new List<string>();
        await using (var r = await geste.LireAsync("SELECT R_CODEEVENEM_VALEUR FROM v2.CODE_EVENEMENT_RCS WHERE R_CODEEVENEM_AMITEL = '1099' ORDER BY R_CODEEVENEM_VALEUR", ct))
            while (await r.ReadAsync(ct)) codes.Add(r.GetString(0).Trim());
        return codes;
    }
}
