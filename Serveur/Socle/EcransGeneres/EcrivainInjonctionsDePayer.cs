using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Injonction de payer » (PROC_IPE) : ENREGISTRER une requête en injonction de payer COMME RIG v2 la valide -- son instance
/// NUMÉROTÉE, ses demandeurs et son défendeur, la DÉCISION PRÉPARÉE, ses chefs de demande, sa FACTURE, l'édition du KBis ou du
/// certificat de non-inscription du défendeur, et sa demande VALIDÉE. Mode d'emploi : EcrivainEcran.cs ; la liste :
/// LecteurInjonctionsDePayer.cs ; le commun : CreationV2.cs ; la facture : FacturationV2.cs. Plan « RIG v3 100 % fonctionnel », lot 5
/// (26/11/2026) ; complété au lot 9 du plan « RIG V3 : tout ce que les greffes faisaient dans leurs procs » (plan-0b5d53ce, 03/12/2026).
/// Les IP arrivent par paquets : la Saisie se fait PAR LOT (lot 2 du plan, rien à ajouter ici) -- une ligne par défendeur et ses
/// chefs de demande (Pont/EcransGeneres/Ouvrir.cs, ChampsParLigne), le reste saisi une fois ; « IP à dupliquer » reprend la
/// précédente.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - PROC_IPE.DoInitObject (RIG\DLL\Processus\PROC_IPE\PROC_IPE.cs:127-190) : l'instance (Instance.CreateInstance), enrôlée
///     maintenant (:155), UN demandeur et UN défendeur (qualifiants DemandeurIP / DéfendeurIP = DOIP / FOIP, Partie.cs:827-829) ;
///     la DÉCISION PRÉPARÉE (etP_PREP_DECISION1, MetierObligatoire, PROC_IPE.Designer.cs:77-83 : DecisionJudiciaire.CreateDecisionJudiciaire)
///     et le CHEF DE DEMANDE (etP_CHEF_DEMANDE, étape unique, :63-72) ;
///   - LA DUPLICATION EN MASSE (« validation en masse », PROC_IPE.cs:63-80 et :127-149) : l'IP précédente est dupliquée
///     (Instance.DupliquerInstance, JUDICIAIRE\Instance.cs:2939-2990 : nature, acte, date de l'acte...) avec SES demandeurs
///     (Partie.DupliquerPartie, Partie.cs:1357-1395 -- EcrivainSurveillanceIp.ColonnesPartie) ; seul le défendeur est neuf ;
///   - LA DÉCISION PRÉPARÉE (Rig_Etape_Instance\INSTANCE\Saisie\ETP_DECISION_JUDICIAIRE\OPE_PREP_DECISION.cs ; obligatoires du Designer
///     :203-261 : type de décision, avant dire droit, ressort, contradictoire, exécution provisoire) : le type est un de ceux que le code
///     affaire permet (CODE_AFFAIRE.GetLstCodesTypesDecisionsPossible, TableRef\CODE_AFFAIRE.cs:159-185, LecteurChangementJuge.
///     TypesDecision) ; ressort et avant dire droit pris du type quand il les donne (:870-880) ; sens général ACCTT / REJTT selon
///     R_TYPEDECISI_ACCEPTE d'une instance IP (:576-583) ; pièce numérisée, nature, type et nom du déposant GED pris du type (:843-853) ;
///     la ligne de RIG_DEV (IPE validée 7032256 : DCJDC 450327, lue le 03/12/2026) : catégorie I, états 0, rédigée au greffe, copie
///     exécutoire au demandeur ;
///   - LES CHEFS DE DEMANDE (JUDICIAIRE\ChefDemande.cs:368-383, ConstruireTexteDemande) : CHEF_DEMANDE par code (CODE_CHEF utilisable en
///     saisie), sa somme en euros et son texte R_CODECHEF_TEXTE_DEMANDE où « [Somme] » est la somme (« 1 500 », « 1 686,96 » : séparateur
///     de milliers insécable, lu dans RIG_DEV) ;
///   - LA FACTURE (DoGenererLesArticles, PROC_IPE.cs:261-299) : IPREQ commenté du nom courant, puis IPREQSUP par partie facturée au-delà
///     de la première (demandeurs + défendeurs avec copie de la décision - 1), préfixés « 16- » ou « 18- » selon la saisine
///     (PrefixFacturationChangement2016, :36-49) ; une requête Tribunal digital REFUSÉE : IPREQREFUS (:265-273, :291-298). Le client
///     proposé : le demandeur (searchType « DOIP », Rig_Etape_Facture\OPE_FACTU_GESTCOM.cs:650-653, puis :723-728) -- son client s'il en a
///     un, sinon un client divers créé de son adresse ; FacturationV2.cs tarife, écrit les articles, la facture et l'encaissement ;
///   - LES ÉDITIONS (DoGenererLesDemandesEditions, PROC_IPE.cs:212-255) : un défendeur lié à un dossier RCS -> le KBis
///     (LOT1_KBISXML_1_PDF, « KBis », entité INSTANCE) et le dossier sur la demande (DMND_ID_DSRCS) ; lié à un non-inscrit -> le
///     certificat de non-inscription (CERTIF_NINSC) ; EditionsV2.DemandeEditionAsync les pose dans la file, que le service d'édition de
///     RIG v2 relit. Le défendeur est lié par son SIREN (contrôlé à la place de l'agent, qui le cherchait dans RIG v2) : un seul dossier
///     RCS de ce SIREN, sinon un seul non-inscrit ;
///   - LE TRIBUNAL DIGITAL (« ModeTriDig », PROC_IPE.cs:82-89 ; ETP_TRIBUNAL_DIGITAL\OPE_TRIBUNAL_DIGITAL.cs:78-96) : la requête reçue par
///     le flux (demande IPE_TRIDIG et sa DEMAT_TRIBUNAL_DIGITAL_CREFO) est REPRISE : la demande reçoit l'instance et est validée, la
///     formalité reçoit l'état démat « 2 », la date et l'état de traitement (A accepté, R refusé avec son type et son motif de rejet)
///     et l'instance ; l'instance a l'origine démat TRIDIG (DEMAT_ORIGINE.DEMOR_TRIDIG). La V3 n'appelle pas le tribunal digital :
///     le flux EDI TRID de RIG v2 relit la formalité traitée et répond ;
///   - DoSauveAfterEtape (PROC_IPE.cs:302-309) : numéro indicatif, numéros et nom de la demande.
///
/// CONTRÔLES DE RIG v2, avant toute écriture (un refus n'écrit rien ; chaque champ fautif passe en ROUGE avec son message) :
///   1. les champs obligatoires (MetierObligatoire) : Code affaire, Nature affaire, Nature particulière de l'affaire, Acte de saisine,
///      Saisine tribunal, Date de l'acte (sauf assignation, ISO 01 : OPE_INSTANCE.cs:1326-1329), Civilité et Désignation de chaque partie
///      (OPE_PARTIE.Designer.cs) -- repris de l'IP dupliquée quand ils ne sont pas saisis --, le type de décision ;
///   2. l'IP à dupliquer existe (une instance de type IP) ; la demande Tribunal digital est une IPE_TRIDIG non traitée ;
///   3. le code affaire est de type IP (OPE_INSTANCE.cs:1663-1664) ; VerifierDates (OPE_INSTANCE.cs:1325-1350) ;
///   4. la décision : type connu et permis par le code affaire, juge et greffier utilisables en saisie, date prévue lisible, cases
///      « Oui » ou « Non » ; les chefs de demande : code utilisable en saisie et somme lisible ;
///   5. la facture (FacturationV2.PreparerAsync : client, articles, encaissement -- son champ en rouge) ;
///   6. la numérotation donne ses numéros (num.Attribuer : type inconnu ou série pleine = refus, rien d'écrit).
///
/// CE QUI S'ÉCRIT : v2.AFFAIRE et v2.DEMANDE IPE VALIDÉE (ou la demande IPE_TRIDIG reprise), son DOSSIER_DEMANDE 2J ; v2.INSTANCE (rôle
/// de la série du code affaire, répertoire JGAFF) ; v2.PARTIE (demandeurs DOIP avec copie de la décision, défendeur FOIP lié à son
/// dossier) ; v2.DECISION_JUDICIAIRE préparée ; v2.CHEF_DEMANDE ; la facture (articles, facture, encaissement) ; v2.DEMANDE_EDITION du
/// KBis ou du certificat ; la formalité Tribunal digital traitée. Trace : famille « affaire », « a cree », puis la facture.
/// Et (lot 9 du plan-0b5d53ce, 03/12/2026) : LES ÉVÉNEMENTS -- ceux de création du code affaire (R_CODEAFFAIR_CODE_EVE_PRO_CREA,
/// OPE_INSTANCE.cs:414-430 : « NIP;IPPIECES » pour PDIP), survenus du jour, et ceux que l'agent ajoute à l'étape « Événements »
/// (ETP_EVENEMENT_INSTANCE_SURVENU : un code utilisable en saisie, sa date, son futur lié) -- et LEURS ÉDITIONS (EditionsEvenement.cs) :
/// le code-barre de chaque événement avec pièce numérisée (_GetEditionsCodeBarre) puis ses maquettes ; L'ORDONNANCE de la décision
/// préparée (DecisionJudiciaire.CreateDemandeEdition, :1656-1680), non imprimée pour un juge qui signe en démat ; LES FRAIS DE REJET
/// JRECLAM d'une requête du tribunal digital refusée, un par réclamation de sa demande (PROC_IPE.cs:293-297). Comparé à la demande
/// 7032256 de RIG_DEV (lue le 03/12/2026) : NIP et IPPIECES survenus avec pièce, « Code barre : NIP », placet, « Code barre :
/// IPPIECES », KBis, ordonnance, facture, dans cet ordre.
///
/// SANS OBJET dans un geste d'agent : la reprise des encaissements IPDEMAT (DoSauveAfterEtape, :311-325). Elle ne vaut que pour une
/// IP créée par l'automate IP_DEMAT, qui appelle PROC_IPE sans écran (:381-383) ; RIG_DEV n'a plus d'IP d'origine IPDEMAT depuis le
/// 08/02/2022 (357 IP, de 2007 à 2022 ; le tribunal digital, TRIDIG, les a remplacées : lu le 03/12/2026).
/// </summary>
internal sealed class EcrivainInjonctionsDePayer : IEcrivainEcran
{
    internal const string NomEcran = "Injonction de payer";

    /// <summary>Le code processus de la demande (MetierCodeProcessus), et celui du tribunal digital (+ « _TRIDIG », PROC_IPE.cs:85).</summary>
    internal const string CodeProcessus = "IPE", CodeTribunalDigital = "IPE_TRIDIG";

    /// <summary>Les étapes et champs du descripteur PROC_IPE (Pont/EcransGeneres/Ouvrir.cs) propres à l'IP, au mot près.</summary>
    internal const string ChampIpADupliquer = "IP à dupliquer", ChampDemandeTribunalDigital = "Demande Tribunal digital",
                          ChampCopieDecision = "Copie de la décision";

    internal const string EtapeDecision = "Décision";

    internal const string ChampTypeDecision = "Type de décision", ChampJuge = "Juge", ChampGreffier = "Greffier", ChampDatePrevue = "Date prévue",
                          ChampAvantDireDroit = "Avant dire droit", ChampRessort = "Ressort", ChampContradictoire = "Contradictoire",
                          ChampExecutionProvisoire = "Exécution provisoire", ChampCopieExecutoire = "Copie exécutoire au demandeur";

    internal const string EtapeChef = "Chef de demande", ChampChefs = "Chefs de demande";

    internal const string EtapeTribunalDigital = "Tribunal digital";

    internal const string ChampReponse = "Réponse", ChampTypeRejet = "Type de rejet", ChampMotifRejet = "Motif du rejet";

    /// <summary>Les réponses au tribunal digital (ULT_COMBO_ACCEPTE_REFUSE : A / R, DematTriDigCREFO.cs:15-17).</summary>
    internal const string Accepter = "Accepter", Refuser = "Refuser";

    /// <summary>Le seul type de rejet de RIG v2, sa valeur par défaut (ULT_TRIDIG_TYPE_REJET.cs:15-20).</summary>
    internal const string TypeRejetGreffe = "REFUS_GREFFE";

    /// <summary>L'étape des événements survenus (ETP_EVENEMENT_INSTANCE_SURVENU) : ceux que l'agent ajoute, et la pièce numérisée.</summary>
    internal const string EtapeEvenements = "Événements", ChampEvenements = "Événements survenus", ChampPieceNumerisee = "Pièce numérisée";

    /// <summary>Les paramètres d'édition du défendeur (PROC_IPE.cs:219, :234).</summary>
    internal const string EditionKbis = "LOT1_KBISXML_1_PDF", EditionCertificat = "CERTIF_NINSC";

    public string Procedure => "PROC_IPE";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private sealed record IpPrecedente(int Id, string Role, string? CodeAffaire, string? Nature, string? NatureParticuliere, string? Acte,
                                       DateTime? DateActe, DateTime? Saisine, int? IdJuge);

    private sealed record TypeDecisionLu(string Valeur, bool? Accepte, string? Ressort, string? AvantDireDroit, string? Contradictoire,
                                         bool AvecPiece, string? NatureDoc, string? TypeDeposant, string? NomDeposant);

    private sealed record ChefSaisi(string Code, decimal Somme, string Texte);

    internal sealed record LienDefendeur(int? IdDossier, int? IdNonInscrit, int? IdEntreprise, int? IdAdresse);

    internal sealed record Formalite(int IdDemande, string Numero, int? IdAffaire, int IdFormalite);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        var erreurs = new List<ChampEnErreur>();
        void Erreur(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));

        // 2a. L'IP à dupliquer (validation en masse) : ses valeurs pré-remplissent ce qui n'est pas saisi.
        IpPrecedente? prec = null;
        if (S(EtapeInstance, ChampIpADupliquer) is { Length: > 0 } rolePrec)
        {
            prec = await IpPrecedenteAsync(geste, rolePrec, ct);
            if (prec is null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampIpADupliquer,
                    $"Aucune injonction de payer ne porte le numéro de rôle « {rolePrec} » dans la base du greffe."));
        }
        string I(string champ) => S(EtapeInstance, champ) is { Length: > 0 } v ? v : champ switch
        {
            ChampCodeAffaire => prec?.CodeAffaire ?? "",
            ChampNature => prec?.Nature ?? "",
            ChampNatureParticuliere => prec?.NatureParticuliere ?? "",
            ChampActe => prec?.Acte ?? "",
            ChampDateActe => prec?.DateActe is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
            ChampSaisine => prec?.Saisine is { } s ? s.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
            _ => "",
        };
        // Les demandeurs de l'IP dupliquée sont repris quand aucun demandeur n'est saisi (PROC_IPE.cs:137-141).
        var demandeursRepris = prec is not null && S(EtapeDemandeur, ChampCivilite).Length == 0 && S(EtapeDemandeur, ChampDesignation).Length == 0;

        // 1. Les champs obligatoires, tous ensemble (les ErreurValidation de DoVerifier).
        foreach (var champ in new[] { ChampCodeAffaire, ChampNature, ChampNatureParticuliere, ChampActe, ChampSaisine })
            if (I(champ).Length == 0) Erreur(EtapeInstance, champ, Obligatoire($"{EtapeInstance} › {champ}"));
        if (!demandeursRepris)
            foreach (var champ in new[] { ChampCivilite, ChampDesignation })
                if (S(EtapeDemandeur, champ).Length == 0) Erreur(EtapeDemandeur, champ, Obligatoire($"{EtapeDemandeur} › {champ}"));
        foreach (var champ in new[] { ChampCivilite, ChampDesignation })
            if (S(EtapeDefendeur, champ).Length == 0) Erreur(EtapeDefendeur, champ, Obligatoire($"{EtapeDefendeur} › {champ}"));
        if (S(EtapeDecision, ChampTypeDecision).Length == 0) Erreur(EtapeDecision, ChampTypeDecision, Obligatoire($"{EtapeDecision} › {ChampTypeDecision}"));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // 3. L'instance : dates, code affaire de type IP, VerifierDates.
        if (Date(I(ChampSaisine)) is not { } saisine)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampSaisine, $"« {EtapeInstance} › {ChampSaisine} » : date illisible ({I(ChampSaisine)})."));
        var dateActeSaisie = I(ChampDateActe);
        var dateActe = Date(dateActeSaisie);
        if (dateActeSaisie.Length > 0 && dateActe is null)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampDateActe, $"« {EtapeInstance} › {ChampDateActe} » : date illisible ({dateActeSaisie})."));
        var codeSaisi = I(ChampCodeAffaire);
        var code = await CodeAffaireAsync(geste, codeSaisi, I(ChampActe), ct);
        if (code is null)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampCodeAffaire, $"Code affaire inconnu dans la base du greffe : « {codeSaisi} »."));
        if (code.TypeInstance != "IP")
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampCodeAffaire,
                $"Le code affaire « {codeSaisi} » n'est pas proposé pour une injonction de payer (type d'instance IP)."));
        if (dateActe is null && code.IsoActe != "01")
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampDateActe,
                $"« {EtapeInstance} › {ChampDateActe} » est obligatoire pour cet acte de saisine (seule une assignation s'en passe)."));
        var instance = new InstanceSaisie(code.Valeur, I(ChampNature), I(ChampNatureParticuliere), I(ChampActe), dateActe, saisine, geste.Maintenant,
            S(EtapeInstance, ChampNote));
        if (VerifierDates(instance) is { } dates) return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampSaisine, dates));

        // Les parties : le demandeur saisi ou ceux de l'IP dupliquée ; le défendeur, sa copie de la décision et son lien RCS.
        var demandeur = new PartieSaisie(S(EtapeDemandeur, ChampCivilite), S(EtapeDemandeur, ChampDesignation), S(EtapeDemandeur, ChampSiren));
        var demandeursPrec = demandeursRepris ? await PartiesAsync(geste, prec!.Id, ct) : [];
        if (demandeursRepris && demandeursPrec.Count == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampIpADupliquer, $"L'injonction de payer {prec!.Role} n'a pas de demandeur à reprendre : saisir le demandeur."));
        if (demandeursRepris)
        {
            var premier = demandeursPrec[0];
            demandeur = new PartieSaisie(Texte(premier, "PRT_CIVILITE"), Texte(premier, "PRT_DESIGNATION"), Texte(premier, "PRT_SIREN"));
        }
        var defendeur = new PartieSaisie(S(EtapeDefendeur, ChampCivilite), S(EtapeDefendeur, ChampDesignation), S(EtapeDefendeur, ChampSiren));
        var (copieDefendeur, refusCopie) = OuiNon(S(EtapeDefendeur, ChampCopieDecision), false);
        if (refusCopie) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDefendeur, ChampCopieDecision, "« Oui » ou « Non » attendu."));
        var lien = await LienDefendeurAsync(geste, defendeur.Siren, ct);

        // 2b. La requête reçue du tribunal digital, et la réponse.
        Formalite? formalite = null;
        if (S(EtapeInstance, ChampDemandeTribunalDigital) is { Length: > 0 } numeroTri)
        {
            formalite = await FormaliteAsync(geste, numeroTri, ct);
            if (formalite is null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampDemandeTribunalDigital,
                    $"Aucune requête du tribunal digital en attente ne porte le numéro de demande « {numeroTri} » (demande IPE_TRIDIG et sa formalité non traitée)."));
            var reponse = S(EtapeTribunalDigital, ChampReponse);
            if (reponse.Length > 0 && reponse != Accepter && reponse != Refuser)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeTribunalDigital, ChampReponse, $"« {Accepter} » ou « {Refuser} » attendu."));
            // Le type de rejet : la liste de RIG v2 n'a qu'une valeur, posee d'office au refus (ULT_TRIDIG_COMBO_TYPE_REJET, ULT_TRIDIG_TYPE_REJET.cs:
            // 15-20 ; OPE_TRIBUNAL_DIGITAL.cs:442-443 ; les 92 refus de RIG_DEV la portent, lu le 03/12/2026) ; une autre valeur est refusee.
            if (reponse == Refuser)
            {
                var typeRejet = S(EtapeTribunalDigital, ChampTypeRejet) is { Length: > 0 } t ? t : TypeRejetGreffe;
                if (typeRejet != TypeRejetGreffe)
                    return IssueGeste.Refuser(IssueGeste.Champ(EtapeTribunalDigital, ChampTypeRejet,
                        $"« {typeRejet} » n'est pas un type de rejet de RIG v2 : sa liste n'a que « {TypeRejetGreffe} » (Refusé par le greffe.), posé d'office."));
                return await RefuserRequeteAsync(geste, formalite, typeRejet, saisine, demandeur, defendeur, ct);
            }
        }
        else if (S(EtapeTribunalDigital, ChampReponse).Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeTribunalDigital, ChampReponse,
                $"La réponse au tribunal digital se donne pour une requête reçue du tribunal digital : saisir « {EtapeInstance} › {ChampDemandeTribunalDigital} »."));

        // 4. La décision préparée.
        var typeSaisi = S(EtapeDecision, ChampTypeDecision);
        var type = await TypeDecisionAsync(geste, typeSaisi, ct);
        if (type is null)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeDecision, ChampTypeDecision, $"Type de décision inconnu ou inutilisable en saisie dans la base du greffe : « {typeSaisi} »."));
        if (!await TypePermisAsync(geste, code.Valeur, type.Valeur, ct))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeDecision, ChampTypeDecision,
                $"Le type de décision « {type.Valeur} » n'est pas proposé pour le code affaire « {code.Valeur} »."));
        int? idJuge = prec?.IdJuge;
        if (S(EtapeDecision, ChampJuge) is { Length: > 0 } abregeJuge)
        {
            idJuge = await InjonctionsIsurv.PersonneAsync(geste, "v2.JUGE", "JUG_ID_JUG", "JUG_ABREGE", "JUG_ACTIF", abregeJuge, ct);
            if (idJuge is null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeDecision, ChampJuge, $"Le juge « {abregeJuge} » n'est pas utilisable en saisie dans la base du greffe (abrégé inconnu, en double ou inactif)."));
        }
        int? idGreffier = null;
        if (S(EtapeDecision, ChampGreffier) is { Length: > 0 } abregeGreffier)
        {
            idGreffier = await InjonctionsIsurv.PersonneAsync(geste, "ref.GreffierAssermente", "Id", "Abrege", "EstActif", abregeGreffier, ct);
            if (idGreffier is null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeDecision, ChampGreffier, $"Le greffier « {abregeGreffier} » n'est pas utilisable en saisie dans la base du greffe (abrégé inconnu, en double ou inactif)."));
        }
        var datePrevue = geste.Maintenant.Date;
        if (S(EtapeDecision, ChampDatePrevue) is { Length: > 0 } dp)
        {
            if (Date(dp) is not { } d)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeDecision, ChampDatePrevue, $"« {EtapeDecision} › {ChampDatePrevue} » : date illisible ({dp})."));
            datePrevue = d;
        }
        var cases = new Dictionary<string, string>();
        foreach (var (champ, duType) in new[]
                 {
                     (ChampAvantDireDroit, type.AvantDireDroit), (ChampRessort, type.Ressort), (ChampContradictoire, type.Contradictoire),
                     (ChampExecutionProvisoire, (string?)null), (ChampCopieExecutoire, "1"),
                 })
        {
            var (oui, illisible) = OuiNon(S(EtapeDecision, champ), duType == "1");
            if (illisible) erreurs.Add(IssueGeste.Champ(EtapeDecision, champ, "« Oui » ou « Non » attendu."));
            cases[champ] = oui ? "1" : "0";
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // Les chefs de demande : « code = somme », un par ligne.
        var (chefs, refusChef) = await ChefsAsync(geste, S(EtapeChef, ChampChefs), ct);
        if (chefs is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeChef, ChampChefs, refusChef!));

        // Les événements : ceux de création du code affaire, puis ceux que l'agent ajoute (« CODE » ou « CODE = date », un par ligne).
        var (ajoutes, refusEvenements) = await EvenementsSaisisAsync(geste, S(EtapeEvenements, ChampEvenements), geste.Maintenant.Date, ct);
        if (ajoutes is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeEvenements, ChampEvenements, refusEvenements!));
        var (avecPieces, refusPiece) = OuiNon(S(EtapeEvenements, ChampPieceNumerisee), true);
        if (refusPiece) return IssueGeste.Refuser(IssueGeste.Champ(EtapeEvenements, ChampPieceNumerisee, "« Oui » ou « Non » attendu."));
        var creation = await CodesCreationAsync(geste, code.Valeur, ct);

        // 5. La facture (DoGenererLesArticles), préparée et contrôlée AVANT toute écriture.
        var nom = NomCourant(demandeur.Designation, defendeur.Designation);
        var prefixe = saisine < new DateTime(2016, 5, 1) ? "" : saisine < new DateTime(2018, 5, 1) ? "16-" : "18-";
        var nbDemandeurs = demandeursRepris ? demandeursPrec.Count : 1;
        var articles = new List<FacturationV2.ArticleDemande>();
        articles.Add(new FacturationV2.ArticleDemande(prefixe + "IPREQ", 1, nom));
        var supplementaires = nbDemandeurs + (copieDefendeur ? 1 : 0) - 1;
        if (supplementaires > 0) articles.Add(new FacturationV2.ArticleDemande(prefixe + "IPREQSUP", supplementaires));
        var clientPropose = await ClientProposeAsync(geste, demandeur.Civilite, demandeur.Designation, demandeursRepris ? demandeursPrec[0] : null, ct);
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, saisine, inpi: false, ct,
                                                                                clientPropose: clientPropose);
        if (facturation is null) return refusFacturation!;

        // Les éditions du défendeur : leur paramètre, lu avant d'écrire.
        var parametreEdition = lien.IdDossier is not null ? await EditionsV2.ParametreAsync(geste, EditionKbis, ct)
                             : lien.IdNonInscrit is not null ? await EditionsV2.ParametreAsync(geste, EditionCertificat, ct) : null;
        // L'ordonnance de la décision préparée : le paramètre d'édition de son type (R_TYPEDECISI_PARAMETRE_EDITION), lu avant d'écrire.
        var parametreOrdonnance = (await RelancesRsurv.ColonnesAsync(geste, "v2.TYPE_DECISION", ct)).Contains("R_TYPEDECISI_PARAMETRE_EDITION")
            && await RelancesRsurv.Scalaire(geste, "SELECT R_TYPEDECISI_PARAMETRE_EDITION FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t", ct,
                                            new SqlParameter("@t", type.Valeur)) is string { Length: > 0 } codeOrdonnance
            ? await EditionsV2.ParametreAsync(geste, codeOrdonnance.Trim(), ct) : null;

        // ÉCRITURES. 6. La demande (neuve validée, ou celle du tribunal digital reprise), l'instance et ses parties (numérotées).
        DemandeCreee demande;
        if (formalite is null)
        {
            var (creee, refusDemande) = await CreerDemandeAvecArriveeAsync(geste, CodeProcessus, "V", ct); // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la demande d'injonction creee ici n'avait ni arrivee ni ligne du rapport (CreationV2.cs:386)
            if (creee is null) return IssueGeste.Refuser(refusDemande!);
            demande = creee;
        }
        else
        {
            var idAffaire = formalite.IdAffaire ?? await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE",
                new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
            demande = new DemandeCreee(formalite.IdDemande, formalite.Numero, idAffaire);
        }
        var (creeeInstance, refus) = await CreerInstanceAsync(geste, code, instance, demande.IdAffaire, demandeur, "DOIP", defendeur, "FOIP", ct);
        if (creeeInstance is null) return IssueGeste.Refuser(refus!);
        var idInstance = creeeInstance.Id;
        var id = idInstance.ToString(CultureInfo.InvariantCulture);
        await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_ID_JUG = @juge WHERE INSTN_ID_INSTN = @i AND @juge IS NOT NULL", ct,
            new SqlParameter("@juge", (object?)idJuge ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int }, new SqlParameter("@i", idInstance));
        // La copie de la décision (DOIP oui, FOIP non dans RIG_DEV : 2 088 / 2 048 parties d'IP depuis 2025) ; le lien RCS du défendeur.
        await geste.EcrireAsync("""
            UPDATE v2.PARTIE SET PRT_COPIE_DECISION = CASE WHEN PRT_QUALIF_PARTIE = 'DOIP' THEN 1 ELSE @copie END,
                   PRT_ID_DSRCS = CASE WHEN PRT_QUALIF_PARTIE = 'FOIP' THEN @dossier ELSE PRT_ID_DSRCS END,
                   PRT_ID_NINSC = CASE WHEN PRT_QUALIF_PARTIE = 'FOIP' THEN @ninsc ELSE PRT_ID_NINSC END,
                   PRT_ID_RPRTR = CASE WHEN PRT_QUALIF_PARTIE = 'FOIP' THEN @rprtr ELSE PRT_ID_RPRTR END,
                   PRT_ID_ADRBS = CASE WHEN PRT_QUALIF_PARTIE = 'FOIP' THEN @adresse ELSE PRT_ID_ADRBS END
            WHERE PRT_ID_INSTN = @i
            """, ct, new SqlParameter("@copie", copieDefendeur), new SqlParameter("@i", idInstance),
            Nul("@dossier", lien.IdDossier), Nul("@ninsc", lien.IdNonInscrit), Nul("@rprtr", lien.IdEntreprise), Nul("@adresse", lien.IdAdresse));
        if (demandeursRepris)
        {
            // Partie.DupliquerPartie : les demandeurs de l'IP précédente remplacent le demandeur écrit par CreerInstanceAsync.
            await geste.EcrireAsync("DELETE FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = 'DOIP'", ct, new SqlParameter("@i", idInstance));
            foreach (var p in demandeursPrec)
            {
                var valeurs = p.Where(v => v.Value is not null && v.Key != "PRT_QUALIF_PARTIE").ToDictionary(v => v.Key, v => v.Value);
                valeurs["PRT_ID_INSTN"] = idInstance;
                valeurs["PRT_QUALIF_PARTIE"] = p["PRT_QUALIF_PARTIE"];
                valeurs["PRT_COPIE_DECISION"] = true;
                await InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", valeurs, ct);
            }
        }

        // La décision préparée.
        var decision = await EcrivainMiseAuPointChambres.CreerDecisionAsync(geste, idInstance, creeeInstance.NumRole, type.Valeur, datePrevue, null, ct);
        await geste.EcrireAsync("""
            UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ID_JUG = @juge, DCJDC_ID_GRASS = @greffier, DCJDC_SENS_GENERAL = @sens,
                   DCJDC_AVANT_DIRE_DROIT = @add, DCJDC_RESSORT = @ressort, DCJDC_CONTRADICTOIRE = @contradictoire,
                   DCJDC_EXECUTION_PROVISOIRE = @execution, DCJDC_COPIE_EXECUTOIRE_DEMANDEUR = @copie, DCJDC_AVEC_PIECE_NUMERISE = @piece,
                   DCJDC_NATURE_DOC_GED = @nature, DCJDC_TYPE_DEPOSANT_GED = @typeDeposant, DCJDC_NOM_DEPOSANT_GED = @nomDeposant,
                   DCJDC_NB_COPIE_FACT_INTERV = 0
            WHERE DCJDC_ID_DCJDC = @id
            """, ct, Nul("@juge", idJuge), Nul("@greffier", idGreffier),
            new SqlParameter("@sens", type.Accepte is { } a ? a ? "ACCTT" : "REJTT" : DBNull.Value),
            new SqlParameter("@add", cases[ChampAvantDireDroit]), new SqlParameter("@ressort", cases[ChampRessort]),
            new SqlParameter("@contradictoire", cases[ChampContradictoire]), new SqlParameter("@execution", cases[ChampExecutionProvisoire]),
            new SqlParameter("@copie", cases[ChampCopieExecutoire] == "1"), new SqlParameter("@piece", type.AvecPiece),
            new SqlParameter("@nature", type.AvecPiece ? (object?)type.NatureDoc ?? DBNull.Value : DBNull.Value),
            new SqlParameter("@typeDeposant", type.AvecPiece ? (object?)type.TypeDeposant ?? DBNull.Value : DBNull.Value),
            new SqlParameter("@nomDeposant", type.AvecPiece ? (object?)type.NomDeposant ?? DBNull.Value : DBNull.Value),
            new SqlParameter("@id", decision.Id));

        // Les chefs de demande.
        var ordre = 0;
        foreach (var chef in chefs)
            await geste.InsererAsync("v2.CHEF_DEMANDE", "CHFDM_ID_CHFDM", new Dictionary<string, object?>
            {
                ["CHFDM_ID_INSTN"] = idInstance, ["CHFDM_NUM_ORDRE"] = (short)++ordre, ["CHFDM_CODE_CHEF"] = chef.Code, ["CHFDM_SOMME"] = chef.Somme,
                ["CHFDM_MONNAIE"] = "EUR", ["CHFDM_TEXTE_DEMANDE"] = chef.Texte,
            }, ct);

        // DoSauveAfterEtape : le nom, l'indicatif et les numéros de la demande, son lien 2J ; le dossier RCS du défendeur (PROC_IPE.cs:218).
        await RattacherAsync(geste, demande, creeeInstance.NomCourant, creeeInstance.NumRole,
            $"{creeeInstance.NumRole} {creeeInstance.NumRepGeneral}".Trim(), VerrouDemandeV2.SequenceurInstance, id, ct);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V', DMND_EN_COURS = 0, DMND_DATE_VALIDATION = @maintenant, DMND_ID_AFFRE = @affaire,
                   DMND_ID_DSRCS = ISNULL(@dossier, DMND_ID_DSRCS)
            WHERE DMND_ID_DMND = @d
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@affaire", demande.IdAffaire), Nul("@dossier", lien.IdDossier),
            new SqlParameter("@d", demande.Id));

        // Le tribunal digital : la formalité traitée (OPE_TRIBUNAL_DIGITAL.cs:86-96), l'origine démat de l'instance.
        if (formalite is not null) await EcrivainOrdonnancePresident.TraiterFormaliteAsync(geste, formalite, idInstance, null, null, ct);

        // Les événements (OPE_INSTANCE.cs:414-430, ETP_EVENEMENT_INSTANCE_SURVENU) : ceux de création du code affaire
        // (R_CODEAFFAIR_CODE_EVE_PRO_CREA, « NIP;IPPIECES » pour PDIP dans RIG_DEV), survenus du jour, puis ceux que l'agent ajoute, avec
        // leur événement futur lié. Leurs éditions (OPE_INSTANCE.DoGenererLesDemandesEditions, :448-455 ; EditionsEvenement.cs) : le
        // code-barre d'un événement avec pièce numérisée, puis ses maquettes -- la demande 7032256 de RIG_DEV : « Code barre : NIP »,
        // le placet, « Code barre : IPPIECES ». « Pièce numérisée » à Non : ni pièce ni code-barre (la case d'OPE_GESTION_DOC_GED).
        var bilans = new List<EditionsEvenement.Bilan>();
        var evenements = new List<string>();
        foreach (var (codeEve, dateEve, ajoute) in creation.Select(c => (c, geste.Maintenant.Date, false)).Concat(ajoutes.Select(a => (a.Code, a.Date, true))))
        {
            var ecrit = await EvenementsProcedureV2.SurvenuAsync(geste, idInstance, codeEve, dateEve, avecFutur: ajoute, ct);
            var piece = ecrit.Evenements[0].AvecPieceNumerisee && avecPieces;
            if (ecrit.Evenements[0].AvecPieceNumerisee && !avecPieces)
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_AVEC_PIECE_NUMERISE = 0 WHERE EVNPR_ID_EVNPR = @e", ct,
                    new SqlParameter("@e", ecrit.IdSurvenu));
            bilans.Add(await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, ecrit.IdSurvenu, ct, codeBarre: piece));
            evenements.Add($"{codeEve} du {FormeLigne.Date(dateEve)}{(ecrit.CodeFutur is { } futur ? $" ({futur} attendu)" : "")}");
        }

        // L'édition du défendeur (DoGenererLesDemandesEditions) : KBis ou certificat de non-inscription.
        string? edition = null;
        if (parametreEdition is not null)
        {
            var numeroSource = await RelancesRsurv.Scalaire(geste, "SELECT INSTN_NUMERO_SOURCE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct,
                                                            new SqlParameter("@i", idInstance)) as string;
            edition = lien.IdDossier is not null ? "KBis" : "Certificat de Non-Inscription";
            await EditionsV2.DemandeEditionAsync(geste, demande.Id, parametreEdition, edition, "INSTANCE", numeroSource, null, null, ct);
        }

        // L'ordonnance de la décision préparée (OPE_PREP_DECISION.DoGenererLesDemandesEditions, :468-490 ; DecisionJudiciaire.
        // CreateDemandeEdition, :1656-1680) : le paramètre du type, son libellé, source DECI_JUDICIAIRE, libellé source = le type de
        // décision (RIG_DEV 4432565 : « Ordonnance IP acceptation totale », « IPAP », numéros = le rôle) ; non imprimée quand le juge
        // signe en démat les instances de ce type (:483-485, JUG_SIGNATURE_DEMAT_TYPE_INSTANCES.Contains).
        string? ordonnance = null;
        if (parametreOrdonnance is not null)
        {
            var sourceDecision = await RelancesRsurv.Scalaire(geste, "SELECT DCJDC_NUMERO_SOURCE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @d", ct,
                                                              new SqlParameter("@d", decision.Id)) as string;
            var demat = idJuge is { } j && (await RelancesRsurv.ColonnesAsync(geste, "v2.JUGE", ct)).Contains("JUG_SIGNATURE_DEMAT_TYPE_INSTANCES")
                        && (await RelancesRsurv.Scalaire(geste, "SELECT JUG_SIGNATURE_DEMAT_TYPE_INSTANCES FROM v2.JUGE WHERE JUG_ID_JUG = @j", ct,
                                                         new SqlParameter("@j", j)) as string ?? "").Contains(code.TypeInstance, StringComparison.Ordinal);
            await EditionsV2.DemandeEditionAsync(geste, demande.Id, parametreOrdonnance, null, "DECI_JUDICIAIRE", sourceDecision, null, null, ct,
                new Dictionary<string, object?>
                {
                    ["DMNED_LIBELLE_SOURCE"] = type.Valeur, ["DMNED_LES_NUMEROS"] = creeeInstance.NumRole,
                    ["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne", ["DMNED_IMPRESSION"] = !demat,
                });
            ordonnance = parametreOrdonnance.Libelle + (demat ? " (non imprimée : le juge signe en démat)" : "");
        }

        // La facture de la demande (FacturationV2.EcrireAsync).
        var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
            new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusFacture!);

        var precisions = new List<string>
        {
            $"décision préparée {type.Valeur} (prévue le {FormeLigne.Date(datePrevue)})",
            chefs.Count == 0 ? "sans chef de demande" : $"chefs de demande {string.Join(", ", chefs.Select(c => $"{c.Code} {CriteresConsultation.Euros(c.Somme)}"))}",
            facture.Message(),
        };
        if (prec is not null) precisions.Insert(0, $"dupliquée de {prec.Role}{(demandeursRepris ? $" ({demandeursPrec.Count} demandeur{(demandeursPrec.Count > 1 ? "s" : "")} repris)" : "")}");
        if (formalite is not null) precisions.Insert(0, $"requête du tribunal digital {formalite.Numero} acceptée");
        if (evenements.Count > 0)
            precisions.Insert(precisions.FindIndex(p => p.StartsWith("décision préparée", StringComparison.Ordinal)) + 1,
                $"événement{(evenements.Count > 1 ? "s" : "")} survenu{(evenements.Count > 1 ? "s" : "")} {string.Join(", ", evenements)}");
        if (edition is not null) precisions.Add($"{edition} du défendeur en file d'édition");
        else if (lien.IdDossier is not null || lien.IdNonInscrit is not null)
            precisions.Add($"le paramètre d'édition {(lien.IdDossier is not null ? EditionKbis : EditionCertificat)} est absent de la base du greffe : pas d'édition du défendeur (RIG v2 n'en crée pas non plus)");
        if (ordonnance is not null) precisions.Add($"ordonnance « {ordonnance} » en file d'édition");
        // fix-ok: mesure le 26/11/2026 -- la serie DMD a la structure « LAQC » (num.Compteur de la copie de dev) : son numero porte le
        // quantieme du jour ; il va au journal des gestes, pas dans le message, que le banc compare au mot pres.
        return IssueGeste.Ecrit(
            $"Injonction de payer {creeeInstance.NumRole} enregistrée dans la base du greffe (répertoire général {creeeInstance.NumRepGeneral ?? "—"}) : " +
            string.Join(" ; ", precisions) + "." + EditionsEvenement.Message(bilans),
            [demande.Id.ToString(CultureInfo.InvariantCulture)],
            [new TraceGeste("affaire", $"injonction de payer {creeeInstance.NumRole}", id, "a cree", null,
                new
                {
                    NumeroRole = creeeInstance.NumRole, Repertoire = creeeInstance.NumRepGeneral, creeeInstance.NomCourant, Demande = demande.Numero,
                    CodeAffaire = code.Valeur, TypeDecision = type.Valeur, Chefs = chefs.Count, Duplication = prec?.Role,
                    TribunalDigital = formalite is null ? null : "A",
                }),
             .. decision.Traces, .. facture.Traces(idClientCree)]);
    }

    /// <summary>
    /// Une requête du tribunal digital REFUSÉE : RIG v2 n'enrôle rien. Les 8 refus d'IPE_TRIDIG de la copie de RIG_DEV (4905425 à 5451640, lus le 23/12/2026)
    /// gardent leur demande à « O », sans instance ni numéro de rôle, la formalité « R » REFUS_GREFFE et son motif ; les 119 acceptées sont à « V ». L'article des
    /// refus (DoGenererLesArticlesRefusee, PROC_IPE.cs:290-298) : IPREQREFUS au nom des parties, puis JRECLAM, un par réclamation de la demande reprise.
    /// </summary>
    // fix-ok: défaut signalé par le lot 2 du plan-9ec7f16d -- la V3 lisait « l'état futur est quand même Validé » (PROC_IPE.cs:267-272) et créait l'instance, ses parties,
    // sa décision et son numéro de rôle pour une requête refusée. Même règle que l'ordonnance refusée (EcrivainOrdonnancePresident.RefuserAsync).
    private static async Task<IssueGeste> RefuserRequeteAsync(GesteEnCours geste, Formalite formalite, string typeRejet, DateTime saisine, PartieSaisie demandeur,
                                                              PartieSaisie defendeur, CancellationToken ct)
    {
        var motif = Saisi(geste, EtapeTribunalDigital, ChampMotifRejet);
        if (motif.Length == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeTribunalDigital, ChampMotifRejet, Obligatoire($"{EtapeTribunalDigital} › {ChampMotifRejet}")));
        var prefixe = saisine < new DateTime(2016, 5, 1) ? "" : saisine < new DateTime(2018, 5, 1) ? "16-" : "18-";
        var articles = new List<FacturationV2.ArticleDemande> { new(prefixe + "IPREQREFUS", 1, NomCourant(demandeur.Designation, defendeur.Designation)) };
        if (await ReclamationsAsync(geste, formalite.IdDemande, ct) is var reclamations and > 0) articles.Add(new(prefixe + "JRECLAM", reclamations));
        var client = await ClientProposeAsync(geste, demandeur.Civilite, demandeur.Designation, null, ct);
        var (facturation, refus) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, saisine, inpi: false, ct, clientPropose: client);
        if (facturation is null) return refus!;
        await EcrivainOrdonnancePresident.TraiterFormaliteAsync(geste, formalite, null, typeRejet, motif, ct);
        var idAffaire = formalite.IdAffaire ?? await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE",
            new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'O', DMND_EN_COURS = 0, DMND_DATE_VALIDATION = @maintenant, DMND_ID_AFFRE = @affaire WHERE DMND_ID_DMND = @d
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@affaire", idAffaire), new SqlParameter("@d", formalite.IdDemande));
        await LigneRapportAsync(geste, formalite.IdDemande, "O", ct);
        var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(formalite.IdDemande, formalite.Numero, idAffaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusFacture!);
        return IssueGeste.Ecrit($"Requête du tribunal digital {formalite.Numero} refusée dans la base du greffe, sans injonction de payer ni numéro de rôle ; {facture.Message()}.",
            [formalite.IdDemande.ToString(CultureInfo.InvariantCulture)],
            [new TraceGeste("demande", $"la requête du tribunal digital {formalite.Numero}", formalite.IdDemande.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                new { formalite.Numero, TypeRejet = typeRejet, Motif = motif }), .. facture.Traces(idClientCree)]);
    }

    private static SqlParameter Nul(string nom, int? valeur)
        => new(nom, System.Data.SqlDbType.Int) { Value = (object?)valeur ?? DBNull.Value };

    /// <summary>Les événements de création du code affaire (R_CODEAFFAIR_CODE_EVE_PRO_CREA, codes séparés par « ; ») ; aucun sans la colonne.</summary>
    internal static async Task<List<string>> CodesCreationAsync(GesteEnCours geste, string codeAffaire, CancellationToken ct)
        => (await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_AFFAIRE", ct)).Contains("R_CODEAFFAIR_CODE_EVE_PRO_CREA")
           && await RelancesRsurv.Scalaire(geste, "SELECT R_CODEAFFAIR_CODE_EVE_PRO_CREA FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", ct,
                                           new SqlParameter("@c", codeAffaire)) is string codes
            ? [.. codes.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
            : [];

    /// <summary>Les événements que l'agent ajoute (l'étape ETP_EVENEMENT_INSTANCE_SURVENU) : « CODE » ou « CODE = date », un par ligne
    /// ou séparés par « ; » ; sans date, <paramref name="jour"/>. Le code existe et est utilisable en saisie
    /// (R_CODEEVEPRO_UTILISABLE_SAISIE, la liste des codes que RIG v2 propose).</summary>
    internal static async Task<(List<(string Code, DateTime Date)>? Evenements, string? Refus)> EvenementsSaisisAsync(GesteEnCours geste, string texte,
        DateTime jour, CancellationToken ct)
    {
        var evenements = new List<(string, DateTime)>();
        var utilisable = (await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct)).Contains("R_CODEEVEPRO_UTILISABLE_SAISIE");
        foreach (var ligne in texte.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var morceaux = ligne.Split('=', 2, StringSplitOptions.TrimEntries);
            var codeEve = morceaux[0].ToUpperInvariant();
            var date = jour;
            if (morceaux.Length == 2 && morceaux[1].Length > 0)
            {
                // fix-ok: le message propose « IPPIECES = 04/06/2026 », que la lecture au seul format des champs date refusait (rejeu de 7026477, 23/12/2026).
                if (AudiencesV2.Date(morceaux[1]) is not { } d) return (null, $"la date de la ligne « {ligne} » est illisible : un événement par ligne, son code puis « = » et sa date (« IPPIECES = 04/06/2026 »).");
                date = d;
            }
            var connu = await RelancesRsurv.Scalaire(geste, utilisable
                    ? "SELECT R_CODEEVEPRO_VALEUR FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c AND R_CODEEVEPRO_UTILISABLE_SAISIE = 1"
                    : "SELECT R_CODEEVEPRO_VALEUR FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct, new SqlParameter("@c", codeEve));
            if (connu is null or DBNull) return (null, $"le code d'événement « {codeEve} » est inconnu ou inutilisable en saisie dans la base du greffe.");
            evenements.Add((codeEve, date));
        }
        return (evenements, null);
    }

    /// <summary>Les réclamations de la demande (demande.EvenementAttendu.EvenementsAttenduDetail.Count, PROC_IPE.cs:294-295) : les détails
    /// de son événement attendu ; 0 sans les tables.</summary>
    internal static async Task<int> ReclamationsAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
        => (await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_ATTENDU_DETAIL", ct)).Contains("EVATDT_ID_EVNAT")
           && (await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_ATTENDU", ct)).Contains("EVNAT_ID_DMND")
            ? Convert.ToInt32(await RelancesRsurv.Scalaire(geste, """
                SELECT COUNT(*) FROM v2.EVENEMENT_ATTENDU_DETAIL AS d
                WHERE d.EVATDT_ID_EVNAT = (SELECT TOP (1) a.EVNAT_ID_EVNAT FROM v2.EVENEMENT_ATTENDU AS a
                                           WHERE a.EVNAT_ID_DMND = @d AND ISNULL(a.EVNAT_TYPE_EVENEMENT, '') <> 'RETOURNER' ORDER BY a.EVNAT_ID_EVNAT)
                """, ct, new SqlParameter("@d", idDemande)), CultureInfo.InvariantCulture)
            : 0;

    private static string Texte(IReadOnlyDictionary<string, object?> partie, string colonne)
        => partie.TryGetValue(colonne, out var v) && v is not null ? Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() : "";

    /// <summary>Une case « Oui » / « Non » ; vide : <paramref name="parDefaut"/> ; autre chose : illisible.</summary>
    internal static (bool Oui, bool Illisible) OuiNon(string valeur, bool parDefaut) => valeur.ToLowerInvariant() switch
    {
        "" => (parDefaut, false),
        "oui" or "true" or "1" => (true, false),
        "non" or "false" or "0" => (false, false),
        _ => (parDefaut, true),
    };

    /// <summary>L'IP de rôle <paramref name="role"/> (une instance de type IP) et ce que DupliquerInstance en reprend.</summary>
    private static async Task<IpPrecedente?> IpPrecedenteAsync(GesteEnCours geste, string role, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (2) INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_CODE_AFFAIRE, INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_CODE_ACTE_PROCE,
                   INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_ID_JUG
            FROM v2.INSTANCE WHERE INSTN_NUM_ROLE = @r AND INSTN_TYPE_INSTANCE = 'IP' ORDER BY INSTN_ID_INSTN DESC
            """, ct, new SqlParameter("@r", role.Trim()));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => r[c] is string s && s.Trim().Length > 0 ? s.Trim() : null;
        return new IpPrecedente(r.GetInt32(0), FormeLigne.Texte(r, "INSTN_NUM_ROLE"), T("INSTN_CODE_AFFAIRE"), T("INSTN_NATURE_AFFAIRE"),
            T("INSTN_NAT_AFF_PART"), T("INSTN_CODE_ACTE_PROCE"), r["INSTN_DATE_ACTE"] as DateTime?, r["INSTN_DATE_SAISINE_GREFFE"] as DateTime?,
            r["INSTN_ID_JUG"] is DBNull ? null : Convert.ToInt32(r["INSTN_ID_JUG"], CultureInfo.InvariantCulture));
    }

    /// <summary>Les demandeurs (DOIP) de l'instance <paramref name="idInstance"/>, colonnes de Partie.DupliquerPartie, dans leur ordre.</summary>
    private static async Task<List<Dictionary<string, object?>>> PartiesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var presentes = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        var copiees = EcrivainSurveillanceIp.ColonnesPartie.Where(presentes.Contains).ToArray();
        var parties = new List<Dictionary<string, object?>>();
        await using var r = await geste.LireAsync($"""
            SELECT PRT_QUALIF_PARTIE, {string.Join(", ", copiees)} FROM v2.PARTIE
            WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = 'DOIP' ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance));
        while (await r.ReadAsync(ct))
        {
            var v = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["PRT_QUALIF_PARTIE"] = "DOIP" };
            foreach (var c in copiees) v[c] = r[c] is DBNull ? null : r[c];
            parties.Add(v);
        }
        return parties;
    }

    /// <summary>Le défendeur lié par son SIREN : un seul dossier RCS de ce SIREN (son entreprise et son adresse), sinon un seul
    /// non-inscrit ; sans SIREN ou sans correspondance unique, aucun lien (RIG v2 : la recherche de l'agent).</summary>
    internal static async Task<LienDefendeur> LienDefendeurAsync(GesteEnCours geste, string siren, CancellationToken ct)
    {
        var s = siren.Replace(" ", "", StringComparison.Ordinal);
        if (s.Length == 0) return new LienDefendeur(null, null, null, null);
        var dossiers = new List<(int Dossier, int? Entreprise, int? Adresse)>();
        await using (var r = await geste.LireAsync("""
            SELECT TOP (2) d.Id, e.Id AS IdEntreprise, e.IdAdresse FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            WHERE REPLACE(ISNULL(d.Siren, e.SirenDeclare), ' ', '') = @s ORDER BY CASE WHEN d.DateRadiation IS NULL THEN 0 ELSE 1 END, d.Id DESC
            """, ct, new SqlParameter("@s", s)))
            while (await r.ReadAsync(ct))
                dossiers.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetInt32(2)));
        if (dossiers.Count >= 1) return new LienDefendeur(dossiers[0].Dossier, null, dossiers[0].Entreprise, dossiers[0].Adresse);
        if (!(await RelancesRsurv.ColonnesAsync(geste, "v2.NON_INSCRIT", ct)).Contains("NINSC_NUM_SIREN")) return new LienDefendeur(null, null, null, null);
        var nonInscrits = new List<int>();
        await using (var r = await geste.LireAsync("SELECT TOP (2) NINSC_ID_NINSC FROM v2.NON_INSCRIT WHERE REPLACE(NINSC_NUM_SIREN, ' ', '') = @s", ct,
                         new SqlParameter("@s", s)))
            while (await r.ReadAsync(ct)) nonInscrits.Add(r.GetInt32(0));
        return nonInscrits.Count == 1 ? new LienDefendeur(null, nonInscrits[0], null, null) : new LienDefendeur(null, null, null, null);
    }

    /// <summary>La requête du tribunal digital de numéro de demande <paramref name="numero"/> : une demande <paramref name="codeProcessus"/> (IPE_TRIDIG, ou OPE_TRIDIG pour une ordonnance) en attente, en
    /// cours ou interrompue, et sa formalité pas encore traitée (DTDCREFO_ETAT_TRAITEMENT_RIG vide).</summary>
    internal static async Task<Formalite?> FormaliteAsync(GesteEnCours geste, string numero, CancellationToken ct, string codeProcessus = CodeTribunalDigital)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_ID_AFFRE, f.DTDCREFO_ID_DTDCREFO
            FROM v2.DEMANDE AS d JOIN v2.DEMAT_TRIBUNAL_DIGITAL_CREFO AS f ON f.DTDCREFO_ID_DMND = d.DMND_ID_DMND
            WHERE d.DMND_NUM_DEMANDE = @n AND d.DMND_CODE_PROSS = @code AND d.DMND_ETAT_DEMANDE IN ('W', 'I', 'C')
                  AND NULLIF(LTRIM(RTRIM(f.DTDCREFO_ETAT_TRAITEMENT_RIG)), '') IS NULL
            ORDER BY f.DTDCREFO_ID_DTDCREFO DESC
            """, ct, new SqlParameter("@code", codeProcessus), new SqlParameter("@n", numero.Trim()));
        if (!await r.ReadAsync(ct)) return null;
        return new Formalite(r.GetInt32(0), FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), r.IsDBNull(2) ? null : r.GetInt32(2), r.GetInt32(3));
    }

    /// <summary>Le type de décision <paramref name="valeur"/> utilisable en saisie, et ce qu'il donne à la décision préparée.</summary>
    private static async Task<TypeDecisionLu?> TypeDecisionAsync(GesteEnCours geste, string valeur, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.TYPE_DECISION", ct);
        string C(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        await using var r = await geste.LireAsync($"""
            SELECT R_TYPEDECISI_VALEUR, {C("R_TYPEDECISI_ACCEPTE")}, {C("R_TYPEDECISI_RESSORT")}, {C("R_TYPEDECISI_AVANT_DIRE_DROIT")},
                   {C("R_TYPEDECISI_CONTRADICTOIRE")}, {C("R_TYPEDECISI_AVEC_PIECE_NUMERISE")}, {C("R_TYPEDECISI_NATURE_DOC_GED")},
                   {C("R_TYPEDECISI_TYPE_DEPOSANT_GED")}, {C("R_TYPEDECISI_NOM_DEPOSANT_GED")}, {C("R_TYPEDECISI_UTILISABLE_SAISIE")}
            FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t
            """, ct, new SqlParameter("@t", valeur));
        if (!await r.ReadAsync(ct)) return null;
        if (r["R_TYPEDECISI_UTILISABLE_SAISIE"] is bool utilisable && !utilisable) return null;
        string? T(string c) => r[c] is DBNull ? null : Convert.ToString(r[c], CultureInfo.InvariantCulture)!.Trim() switch
        {
            "True" => "1", "False" => "0", var x => x.Length == 0 ? null : x,
        };
        return new TypeDecisionLu(FormeLigne.Texte(r, "R_TYPEDECISI_VALEUR"), r["R_TYPEDECISI_ACCEPTE"] is bool b ? b : null, T("R_TYPEDECISI_RESSORT"),
            T("R_TYPEDECISI_AVANT_DIRE_DROIT"), T("R_TYPEDECISI_CONTRADICTOIRE"), r["R_TYPEDECISI_AVEC_PIECE_NUMERISE"] is true,
            T("R_TYPEDECISI_NATURE_DOC_GED"), T("R_TYPEDECISI_TYPE_DEPOSANT_GED"), T("R_TYPEDECISI_NOM_DEPOSANT_GED"));
    }

    /// <summary>CODE_AFFAIRE.GetLstCodesTypesDecisionsPossible : le type est dans R_CODEAFFAIR_TYPE_DECISION_OUI (s'il est donné) et hors de
    /// R_CODEAFFAIR_TYPE_DECISION_NON (s'il est donné).</summary>
    private static async Task<bool> TypePermisAsync(GesteEnCours geste, string code, string type, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_AFFAIRE", ct);
        if (!colonnes.Contains("R_CODEAFFAIR_TYPE_DECISION_OUI") || !colonnes.Contains("R_CODEAFFAIR_TYPE_DECISION_NON")) return true;
        string oui, non;
        await using (var r = await geste.LireAsync(
            "SELECT R_CODEAFFAIR_TYPE_DECISION_OUI, R_CODEAFFAIR_TYPE_DECISION_NON FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", ct,
            new SqlParameter("@c", code)))
        {
            if (!await r.ReadAsync(ct)) return true;
            oui = FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_DECISION_OUI");
            non = FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_DECISION_NON");
        }
        var possible = TypesDecision(oui);
        var impossible = TypesDecision(non);
        return (possible is null || possible.IsMatch(type)) && (impossible is null || !impossible.IsMatch(type));
    }

    /// <summary>ConstructionRegEx (TableRef\CODE_AFFAIRE.cs:220-241), au caractere pres : les valeurs separees par « ; », chacune
    /// exacte, ou a « * » (remplace par « . » puis suivi de « *$ ») ; sans casse ; null pour une liste vide. Sert aussi les natures et actes
    /// de saisine permis par un code affaire (EcrivainNouvelleInstance, lot 16 du plan-0b5d53ce) : la meme fonction de RIG v2.</summary>
    internal static System.Text.RegularExpressions.Regex? TypesDecision(string liste)
    {
        var motif = string.Join("|", liste.Split(';').Where(s => s.Trim().Length > 0)
            .Select(s => s.Contains('*', StringComparison.Ordinal) ? "(^" + s.Replace('*', '.') + "*$)" : "(^" + s + "$)"));
        return motif.Length == 0 ? null : new System.Text.RegularExpressions.Regex(motif, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }

    /// <summary>Les chefs de demande saisis (« code = somme », un par ligne ou séparés par « ; »), leur code utilisable en saisie et leur
    /// texte (ChefDemande.GetTexteDemandeInitial : « [Somme] » = la somme, milliers séparés par une espace insécable).</summary>
    private static async Task<(List<ChefSaisi>? Chefs, string? Refus)> ChefsAsync(GesteEnCours geste, string texte, CancellationToken ct)
    {
        var chefs = new List<ChefSaisi>();
        foreach (var ligne in texte.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var morceaux = ligne.Split(['=', ':'], 2, StringSplitOptions.TrimEntries);
            if (morceaux.Length != 2 || morceaux[0].Length == 0)
                return (null, $"la ligne « {ligne} » est illisible : un chef par ligne, son code puis « = » et la somme (« IPPRIN = 1500 »).");
            var montant = morceaux[1].Replace("€", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal)
                                     .Replace("\u00A0", "", StringComparison.Ordinal).Replace(',', '.');
            if (!decimal.TryParse(montant, NumberStyles.Number, CultureInfo.InvariantCulture, out var somme) || somme < 0)
                return (null, $"« {morceaux[1]} » n'est pas une somme (chef {morceaux[0]}).");
            string? modele;
            bool utilisable;
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) R_CODECHEF_TEXTE_DEMANDE, CONVERT(bit, ISNULL(R_CODECHEF_UTILISABLE_SAISIE, 1)) FROM v2.CODE_CHEF WHERE R_CODECHEF_VALEUR = @c
                """, ct, new SqlParameter("@c", morceaux[0])))
            {
                if (!await r.ReadAsync(ct)) return (null, $"Code chef inconnu dans la base du greffe : « {morceaux[0]} ».");
                modele = r.IsDBNull(0) ? null : r.GetString(0);
                utilisable = r.GetBoolean(1);
            }
            if (!utilisable) return (null, $"Le code chef « {morceaux[0]} » n'est pas utilisable en saisie.");
            chefs.Add(new ChefSaisi(morceaux[0].ToUpperInvariant(), decimal.Round(somme, 2), TexteChef(modele ?? "", somme)));
        }
        return (chefs, null);
    }

    /// <summary>ChefDemande.GetTexteDemandeInitial (ChefDemande.cs:373-383) pour la somme : « [Somme] » = « 1 500 » ou « 1 686,96 ».</summary>
    internal static string TexteChef(string modele, decimal somme)
    {
        var format = new NumberFormatInfo { NumberGroupSeparator = "\u00A0", NumberDecimalSeparator = ",", NumberGroupSizes = [3] };
        var texteSomme = somme.ToString(decimal.Truncate(somme) == somme ? "#,##0" : "#,##0.00", format);
        return modele.Replace("[Somme]", texteSomme, StringComparison.Ordinal).Replace("[Somme1]", "", StringComparison.Ordinal)
                     .Replace("[Date1]", "", StringComparison.Ordinal).Replace("[Date2]", "", StringComparison.Ordinal)
                     .Replace("[TauxInteret]", "", StringComparison.Ordinal).Replace("[TypeInteret]", "", StringComparison.Ordinal)
                     .Replace("[Libre]", "", StringComparison.Ordinal);
    }

    /// <summary>
    /// Le client proposé d'une IP (PositionnerCombo, searchType « DOIP », OPE_FACTU_GESTCOM.cs:650-653 et :723-728) : le premier demandeur
    /// -- son client (PRT_ID_CLIEN) s'il en a un, sinon un client divers à créer de sa désignation et de son adresse (Client.
    /// CreateClientInstance, :1209-1213). Sans adresse, FacturationV2 le refuse au champ « Client à facturer » comme RIG v2. Sert aussi la
    /// facture de l'opposition et du certificat du suivi des IP (EcrivainSuiviIp, PositionnerCombo « DOIP »).
    /// </summary>
    internal static async Task<FacturationV2.ClientChoisi> ClientProposeAsync(GesteEnCours geste, string civiliteSaisie, string designation,
        IReadOnlyDictionary<string, object?>? partie, CancellationToken ct)
    {
        if (partie is not null && partie.TryGetValue("PRT_ID_CLIEN", out var c) && c is not null)
        {
            var idClient = Convert.ToInt32(c, CultureInfo.InvariantCulture);
            await using var r = await geste.LireAsync("""
                SELECT RTRIM(Abrege), RTRIM(Type), ISNULL(RTRIM(Civilite), ''), RTRIM(Nom), RTRIM(Prenom) FROM rec.Client WHERE Id = @id AND ISNULL(Statut, 'A') = 'A'
                """, ct, new SqlParameter("@id", idClient));
            if (await r.ReadAsync(ct))
                return new FacturationV2.ClientChoisi(idClient, r.IsDBNull(0) ? "" : r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                                                      r.IsDBNull(4) ? null : r.GetString(4), null);
        }
        int? adresse = partie is not null && partie.TryGetValue("PRT_ID_ADRBS", out var a) && a is not null ? Convert.ToInt32(a, CultureInfo.InvariantCulture) : null;
        var civilite = civiliteSaisie.Length > 0 ? civiliteSaisie : "PM";
        return new FacturationV2.ClientChoisi(null, "TEMPO", "D", civilite, designation.Length > 0 ? designation : ".", null, adresse);
    }
}
