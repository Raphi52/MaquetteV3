using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'INJONCTION DES SURVEILLANCES COMME RIG v2 : le moteur PROC_ISURV (D:\RigApplication\Source\RIG\DLL\Processus\SURVEILLANCES\
/// PROC_ISURV\PROC_ISURV.cs, « Injonctions des surveillances », menu ISURV visible dans RIG_DEV), partage par les ecrivains des
/// injonctions (comptes annuels et beneficiaires) : EcrivainInjonctionsComptesAnnuels (nature SDCA) et
/// EcrivainInjonctionsBeneficiaires (nature SDBE). Plan « RIG v3 100 % fonctionnel », lot 8, 26/11/2026.
///
/// LES SAISIES : l'etape obligatoire « Cabinet et decision » (ETP_CABINET_DECISION.cs:24-28, MetierObligatoire,
/// PROC_ISURV.cs:173) -- les Parametres du descripteur, que la liste a cocher envoie avec le geste (FormeFile.tsx) :
///   - le cabinet de liquidation d'astreinte (OPE_CABINET_INJONCTION, un CABINET a venir : MetierParametres « Type=FUTUR »,
///     AUDIENCE_CABINET.AUDNC_AUDIENCE = 0) : « Date du cabinet », et « Cabinet » (le code de sa chambre) quand plusieurs
///     cabinets tiennent ce jour-la -- la V3 n'a pas la fenetre de recherche des cabinets de RIG v2 ; « Heure d'appel »
///     (MetierShowHeureAppel, APPAF_HEURE_APPEL) ; « Type de classement » : a defaut, le seul type admis par le cabinet
///     (_RecopierTypeClassementDuCabinet, ETP_CABINET_DECISION.cs:91-103), sinon refus au message de RIG v2 (PROC_ISURV.cs:228-230) ;
///   - la decision d'injonction (OPE_DECISION_JUDICIAIRE, Designer :78-117) : « Juge » et « Greffier » (abreges, utilisables en
///     saisie) -- a defaut ceux du cabinet, que RIG v2 recopie au choix du cabinet (APPAF_ID_ADNC_AfterChangementValeur,
///     ETP_CABINET_DECISION.cs:45-62, :70-86) ; « Date prevue », obligatoire, au plus tot aujourd'hui (ultDateDJ_ChangementValeur,
///     OPE_DECISION_JUDICIAIRE.cs:36-43) ; « Date limite pour déposer », obligatoire quand le reglage DelaiInjonction du groupe vaut DTLIMIT
///     (DoInitZoneSaisie, :29-33 ; Designer :116), comme les deux groupes d'injonction de RIG_DEV (Président et Juge commis, lu le 23/12/2026) : a un
///     mois au moins et six au plus (DoVerifier, :58-65). Un groupe d'un autre reglage ne la montre pas : saisie ici, elle est ignoree.
///   Un cabinet a moins d'un mois n'est qu'un avertissement (OPE_CABINET_INJONCTION.cs:24-28) : il est repris dans le message.
///
/// LES REGLAGES : NATURE_DILIGENCE_PARAM de la nature, processus ISURV, sans numero, type CritereMetier (GetParametre(code,
/// CritereMetier), NatureDiligence.parametre.cs:423-434 -- dans RIG_DEV, ces codes n'existent pour SDCA et SDBE que sous ISURV, lu le
/// 26/11/2026). Code affaire, nature d'affaire, acte de saisine, type de decision, designation et civilite du demandeur sont
/// exiges : sans eux RIG v2 ecrit une instance sans code ou s'arrete ; la V3 refuse en nommant le reglage absent.
///
/// CE QUI S'ECRIT, par injonction (une par exercice pour SDCA, une par dossier sinon : _PreparationObjetsBeforeOperation,
/// PROC_ISURV.cs:205-242), comme _Traitement (:244-273), _GenererNumeros (:488-516), _Sauve (:577-655) et
/// GestionDiligeanceEtRelance (:656-722) :
///   - v2.AFFAIRE et rcs.Demande : la demande « OPE » de l'instance (InfosInstanceGeneree.cs:34-37 ; CreationV2.CreerDemandeAsync),
///     validee, du dossier, fille de la demande du lot, son nom, son indicatif (le role) et ses numeros (role et repertoire), et son
///     lien 2J a l'instance (:600-612) ;
///   - v2.INSTANCE (Instance.CreateInstance(code, nature, « 0 », « 1 »), Instance.cs:3372-3385 ; PrepaInstance, :274-282) : saisine,
///     enrolement et acte du jour, acte de saisine du reglage, type d'instance du code affaire, numero source neuf ; role de la serie
///     du code affaire, annee en cours, et repertoire general JGAFF (:493-500) ; nom courant « demandeur # defendeur » ;
///   - v2.PARTIE, trois parties (PrepaParties, :289-343) : le DEMANDEUR du reglage (DesignationDemandeur, CiviliteDemandeur,
///     qualifiant D) ; le DEFENDEUR, le dossier (Partie.CreatePartie(numOrdre, DossierRCS), Partie.cs:453-487 : presentation « A »,
///     designation, SIREN, civilite « PM » et forme juridique d'une personne morale, l'entreprise, le dossier, l'adresse du siege) ;
///     l'INTERVENANT, le premier dirigeant representant legal vivant (DossierRCS.GetDirigeantsRepresentantLegauxVivants,
///     DossierRCS.cs ; FONCTION_DIRIGEANT.R_FONCTIONDI_REP_LEGAL, non supprime, par numero d'ordre) : nom, civilite, SIREN,
///     naissance, adresse. Toutes « copie de la decision » ;
///   - v2.CHEF_DEMANDE si le reglage CodeChef est donne (PrepaChefDemande, :345-363) : texte libre = la date de cloture de
///     l'exercice, sinon le texte du code chef ;
///   - v2.APPEL_AFFAIRE : l'appel au cabinet, numero 1, type de classement, heure (PrepaAppelAffaire, :364-367 ; la fabrique
///     AppelAffaire.CreateAppelAffaire, celle d'EcrivainRetourAudience.InsererAppelAsync) ;
///   - v2.DECISION_JUDICIAIRE (PrepaDecisionjudiciaire, :368-388 ; l'ecriture d'EcrivainMiseAuPointChambres.CreerDecisionAsync,
///     puis ce que l'injonction y pose) : type du reglage, sens general ACCTT / REJTT selon R_TYPEDECISI_ACCEPTE, avec piece
///     numerisee, GED du type, date prevue, juge, greffier, ressort / contradictoire / avant dire droit « 0 », archivage « 0 » ;
///   - v2.EVENEMENT_PROCEDURE : ceux de creation du code affaire, survenus du jour (PrepaEveDeProcedureLieAuCodeAffaire, :426-431, _Sauve :591-596), puis la
///     date limite pour deposer, un evenement FUTUR a cette date (AddEvenementProcedureFuturOuExpire, :421-424 ; reglage SURV_CEP_DT_LIMITE_DEPOT, INJLIMITE
///     sinon). L'evenement du type de decision (DCAINJF) n'est PAS ecrit ici : RIG v2 le fabrique pour ses seuls articles (:419, :539) et ne le sauve pas --
///     c'est la signature qui l'ecrit (EcrivainOrdonnancesASigner). Mesure dans RIG_DEV le 23/12/2026 : aucun DCAINJF sur les 284 injonctions de mars
///     2026 pas encore signees, un sur chacune des 3 150 signees ; INJLIMITE sur toutes ;
///   - v2.DILIGENCE_RCS_PARAMETRE, v2.RELANCE_RCS, v2.DILIGENCE_RCS : la relance d'injonction sur la diligence (CreerRelanceInjonctionDCA,
///     Exercice.cs:350-369 ; CreerRelanceInjonctionDBE, DossierRCS.cs:1821-1838) : parametres de la diligence d'apres les reglages
///     (CreateDiligenceRcsParametreInjonction, DiligenceRcsParametre.cs:31-45), relance numero suivant, auteur « 4 », intervenant
///     « 1 », du jour, type IDCA / IDBE (NatureDiligence.CodeTypeRelance, NatureDiligence.cs:18-23), portant l'instance ; etat
///     relance = 2 x le nombre de relances ; pour SDCA, l'etat DCA de l'exercice = cet etat deux fois (« 44 ») ;
///   - v2.DEMANDE_EDITION : l'ordonnance, si le type de decision a un parametre d'edition present dans la base (_GenererEditions,
///     :405-447 ; RelancesRsurv.EditionAsync, entite DECI_JUDICIAIRE, numero source de la decision) ;
///   - la demande du lot « ISURV », « Injonctions du groupe <groupe> - n occurence(s) » (:651-652), validee.
/// Deux exercices d'une meme diligence : la V3 relit ses relances avant chaque injonction (numero et etat suivants).
///
///   - LA FACTURE de chaque injonction (_GenererFacture, :513-576 ; plan-0b5d53ce, lot 5) : une affaire que RIG v2 cree sans la rattacher
///     (:528), puis les articles de l'evenement du type de decision (EvenementProcedure.CreateArticles : CEP_ARTICLE de type « I », dans
///     RIG_DEV DCAINJF -> 16-TDCAINJF et sa composition), FACTURES si le reglage ModeFactu de la nature vaut « F » (RIG_DEV : SDCA), TARIFES
///     sinon (sans facture : ORDOSIGN ou le depot qui regularise la facturent ; RIG_DEV : SDBE ; PROC_ISURV.cs:567-571, lot 49) pour le
///     client des parties (Client.CreateClientInstance : le dossier defendeur a l'adresse de son siege) -- FacturationV2.FacturerInstanceAsync ;
///   - LES MOTS DIRECTEURS de l'instance (_AfterSauve, :725-731 : Instance.GenererMotDirecteur) -- MotsDirecteursV2.GenererAsync.
/// Le recapitulatif des injonctions est rendu au poste pour SDCA (EcrivainInjonctionsComptesAnnuels, lot 5) et pour SDBE (EcrivainInjonctionsBeneficiaires, lot 18).
///
/// AJOUTES PAR LE LOT 5 DU PLAN-0b5d53ce (03/12/2026, objections du controle) :
///   - LE DEFENDEUR comme Partie.CreatePartie(numOrdre, DossierRCS) (Partie.cs:453-487) et GenererNomPartie(dossier, greffe, false)
///     (:1196-1222) : une personne morale porte la denomination d'usage de l'inscrit PM (InscritPM.Designation = INSPM_DENOMINATION_USAGE)
///     avec sa forme juridique (CreationV2.NomAvecFormeJuridiqueAsync, Outils.RecupNomAvecFormeJuridique et le reglage PRT_LA_SOCIETE) ;
///     jamais une personne physique ni un dossier de type 2 : la recherche SDCA / SDBE ne retient que les personnes morales (inscrit PM) de
///     type B1, C1 ou D1 (PROC_DCA_INJ.gestes bloc 9) ; l'adresse de l'ETABLISSEMENT REFERENT (DossierRCS._LoadEtablissementReferent,
///     DossierRCS.cs:874-950 : le siege, sauf siege etranger -- InscritPM.IsSiegeEtranger -- : le premier etablissement du ressort ;
///     DestinataireDossierV2.AdresseReferentAsync, PROC_DCA_INJ.gestes blocs 8, 10 et 11) ; chaque partie a son numero source (le constructeur Partie(codeGreffe), Partie.cs:410) ;
///   - L'ORDONNANCE (_GenererEditions, :432-462) : la fabrique de l'edition d'une decision (EcrivainMiseAuPointChambres.EditionDecisionAsync :
///     reglage, libelle, source DECI_JUDICIAIRE), ecrite dans la file par EditionsEvenementV2.DeposerAsync COMME RIG_DEV LA MONTRE : sans
///     LISTE_ENTITE_DESTINATION, sans courriel ni LOT (le code de :440-459 les pose, mais aucune des 5 176 ordonnances d'injonction de
///     RIG_DEV depuis 2023 n'a de partie, de courriel ni de LOT : mesure du 03/12/2026, detail au site d'ecriture), libelle source de
///     l'entite DECI_JUDICIAIRE (« Décision judiciaire », DemandeEdition.LibelleSource) ;
///   - LES EDITIONS DES EVENEMENTS DU CODE AFFAIRE (:465-473 : evePro.CreateDemandeEdition) : EditionsEvenementV2.CalculerAsync sur chaque
///     evenement de creation ecrit, sans liste ni courriel (RIG_DEV, idem), deposees sur la demande de l'instance ; une maquette que ce calcul ne
///     reprend pas refuse le geste en la nommant (EditionsEvenementV2.cs, en tete), rien en silence. L'evenement a PIECE NUMERISEE (INJREQDBE
///     sur RIG_DEV) a d'abord l'edition du code-barre de sa piece (« Code barre si pièce numérisée et aucun dépôt », _GetEditionsCodeBarre,
///     EvenementProcedure.cs:2647-2648, :3177-3215 ; EditionsEvenementV2.Acteurs.CodeBarre) -- lot 49 du plan-0b5d53ce : le calcul sans elle
///     refusait toute injonction DBE de la copie de dev (« Le code-barre de la pièce numérisée de l'événement INJREQDBE n'est pas repris ») ;
///   - L'ARRIVEE, LA CATEGORIE ET LA LIGNE DU RAPPORT GENERAL de la demande de l'instance (Demande.CreateDemande, Demande.cs:476-517 ;
///     :614-622 : ligne close, etat de sortie « V ») et de la demande du lot (RelancesRsurv.DemandeAsync) : CreationV2.EnregistrerDemandeAsync ;
///   - LA CREATION DU CABINET depuis la recherche des cabinets (ParamCreationAudCab = true, OPE_CABINET_INJONCTION.cs:33 ; la creation
///     de PROC_CABINET, EcrivainCabinets.cs) : sans cabinet a la date choisie, « Type du cabinet à créer » le cree (AUDNC_AUDIENCE = 0,
///     type de TYPE_AUD_CAB, code « Cabinet » exige si le type le demande, date, heure = « Heure d'appel », obligatoire, juge et greffier
///     saisis), a la premiere injonction ecrite ; les suivantes du meme geste le retrouvent (meme code, date, heure et juge).
/// La relance RDBE d'un ancien dossier SRBE sans diligence (:682-707) est ecrite par EcrivainInjonctionsBeneficiaires (CreerRelanceAsync,
/// lot 7). Mesure le 26/11/2026 : RIG_DEV n'a AUCUN cabinet a venir (AUDNC_AUDIENCE 0, date >= aujourd'hui : 0), la copie de dev non plus
/// (ses cabinets s'arretent en 2004) : le cabinet s'y cree par « Type du cabinet à créer » ; le banc prouve les deux chemins
/// (PROC_DBE_INJ.gestes, PROC_DCA_INJ.gestes).
/// </summary>
internal static class InjonctionsIsurv
{
    // fix-ok: ajouts, pas un correctif a l'aveugle (lot 5, plan-0b5d53ce, 03/12/2026) -- cause mesuree : le controle a releve sept manques
    // nommes « NON REPRIS » dans l'en-tete de ce fichier (lignes 71-81 avant ce passage : editions du code affaire, destinataires et LOT de
    // l'ordonnance, nom du defendeur avec sa forme juridique, adresse du referent, ligne du rapport general, creation du cabinet), lus
    // dans PROC_ISURV.cs:287-473 et :577-655 ; chacun est ecrit ici depuis cette source, prouve au banc PROC_DCA_INJ.gestes. Les destinataires
    // et le LOT de l'ordonnance, ecrits d'apres le code au passage precedent, sont retires : RIG_DEV n'en porte aucun (mesure au site d'ecriture).
    // Les Parametres des descripteurs PROC_DCA_INJ et PROC_DBE_INJ (Pont/EcransGeneres/Surveiller.cs), au mot pres.
    internal const string ParametreDateCabinet = "Date du cabinet", ParametreCabinet = "Cabinet", ParametreHeure = "Heure d'appel",
                          ParametreClassement = "Type de classement", ParametreJuge = "Juge", ParametreGreffier = "Greffier",
                          ParametreDatePrevue = "Date prévue", ParametreDateLimite = "Date limite pour déposer", ParametreTypeCabinet = "Type du cabinet à créer";

    /// <summary>« Aucun élément selectionné » : le refus de Verifier sans ligne cochee (PROC_ISURV.cs:221-223), au mot pres.</summary>
    internal const string AucunElement = "Aucun élément selectionné";

    /// <summary>Les reglages ISURV d'une nature (NATURE_DILIGENCE_PARAM, CritereMetier, sans numero).</summary>
    internal sealed class Reglages(IReadOnlyDictionary<string, string> valeurs)
    {
        internal string? this[string code] => valeurs.TryGetValue(code, out var v) && v.Trim().Length > 0 ? v.Trim() : null;
    }

    /// <summary>Le type de decision du reglage TypeDecision (v2.TYPE_DECISION).</summary>
    internal sealed record TypeDecision(string Valeur, bool? Accepte, string? NatureDoc, string? TypeDeposant, string? NomDeposant, string? CodeEvePro,
                                        string? ParametreEdition);

    /// <summary>Ce que l'etape « Cabinet et decision » donne ; <see cref="Creation"/> : le cabinet a creer (IdCabinet 0), cree a la
    /// premiere injonction ecrite (<see cref="CabinetAsync"/>).</summary>
    internal sealed record Saisie(int IdCabinet, string LibelleCabinet, string? Heure, string TypeClassement, int IdJuge, int IdGreffier,
                                  DateTime DatePrevue, DateTime? DateLimite, string? Avertissement, CabinetACreer? Creation = null);

    /// <summary>Le cabinet que la recherche des cabinets de RIG v2 cree (ParamCreationAudCab : la saisie de PROC_CABINET -- type, code,
    /// date, heure, juge, greffier ; EcrivainCabinets.cs).</summary>
    internal sealed record CabinetACreer(string Type, string? Code, DateTime Date, string Heure, int Juge, int Greffier);

    /// <summary>Tout ce qu'une injonction lit avant d'ecrire : la nature, ses reglages, la saisie, le code affaire et le type de decision.</summary>
    internal sealed record Contexte(string Nature, Reglages Reglages, Saisie Saisie, CreationV2.CodeAffaire Code, string? EvenementsCreation,
                                    TypeDecision Type);

    /// <summary>Le premier dirigeant representant legal vivant : l'intervenant de l'injonction.</summary>
    internal sealed record Intervenant(string Nom, string Civilite, string? Siren, DateTime? DateNaissance, string? Lieu, string? Departement,
                                       string? Arrondissement, string? Pays, int? IdAdresse);

    /// <summary>Le dossier enjoint : le defendeur et son intervenant.</summary>
    internal sealed record Dossier(int Id, string NumeroGestion, string Nom, string Designation, string? Siren, bool PersonneMorale, string Civilite,
                                   string? FormeJuridique, DateTime? DateNaissance, int? IdEntreprise, int? IdAdresse, Intervenant? Intervenant,
                                   string? NomPartie = null)
    {
        /// <summary>Le nom du DEFENDEUR (Partie.GenererNomPartie : la PM avec sa forme juridique) ; la
        /// <see cref="Designation"/> reste celle du dossier (DesignationShortAvecCivilite, le nom d'une demande RDBE, PROC_ISURV.cs:680).</summary>
        public string Defendeur => NomPartie ?? Designation;
    }

    /// <summary>Une injonction ecrite : son instance, ses numeros, son ordonnance, ses traces, le « numéro de facture » du recapitulatif
    /// (EditionInjonction.NumFacture : « Tarifé », « Pas de facture générée », vide sans article ; PROC_ISURV.cs:551-561) et le compte
    /// rendu de sa facture.</summary>
    internal sealed record Enjointe(int IdInstance, string Role, string? Repertoire, string? Ordonnance, IReadOnlyList<TraceGeste> Traces,
                                    string NumeroFacture, string? Facture)
    {
        /// <summary>La trace de l'instance (la premiere).</summary>
        public TraceGeste Trace => Traces[0];
    }

    // ------------------------------------------------------------------ CE QUE L'INJONCTION LIT AVANT D'ECRIRE

    /// <summary>Les reglages, la saisie, le code affaire et le type de decision ; un refus nomme ce qui manque, rien n'est ecrit.</summary>
    internal static async Task<(Contexte? Contexte, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, string nature, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'rcs.ReglageDiligence')", ct) is DBNull or null)
            return (null, IssueGeste.Refuser("Les réglages des injonctions (table NATURE_DILIGENCE_PARAM) sont absents de la base du greffe : rien n'est enjoint."));
        var codeRelance = RechercheSurveillancesV2.CodeTypeRelance(nature);
        if (await RelancesRsurv.Scalaire(geste, "SELECT 1 FROM rcs.TypeRelance WHERE Code = @t", ct, new SqlParameter("@t", codeRelance)) is null)
            return (null, IssueGeste.Refuser($"Le type de relance « {codeRelance} » des injonctions {nature} n'est pas dans la liste des types de relance du greffe : rien n'est enjoint."));
        var valeurs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await geste.LireAsync("""
            SELECT Nom, Valeur FROM rcs.ReglageDiligence
            WHERE Niveau = 'Nature' AND NatureDiligence = @nature AND CodeProcessus = 'ISURV' AND Ordre IS NULL AND TypeParametre = 'CritereMetier'
            ORDER BY Id
            """, ct, new SqlParameter("@nature", nature)))
            while (await r.ReadAsync(ct)) valeurs.TryAdd(FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Valeur"));
        var reglages = new Reglages(valeurs);
        var manquants = new[] { "CodeAffaire", "NatureAffaire", "ActeSaisine", "TypeDecision", "DesignationDemandeur", "CiviliteDemandeur" }
            .Where(c => reglages[c] is null).ToArray();
        if (manquants.Length > 0)
            return (null, IssueGeste.Refuser($"Réglage{(manquants.Length > 1 ? "s" : "")} des injonctions {nature} absent{(manquants.Length > 1 ? "s" : "")} de la base du greffe " +
                          $"({string.Join(", ", manquants)}, processus ISURV) : rien n'est enjoint."));

        var (saisie, refusSaisie) = await SaisieAsync(geste, nature, ct);
        if (saisie is null) return (null, IssueGeste.Refuser(refusSaisie![0].Message, refusSaisie));   // un message, ses champs en rouge

        var code = await CreationV2.CodeAffaireAsync(geste, reglages["CodeAffaire"]!, reglages["ActeSaisine"]!, ct);
        if (code is null) return (null, IssueGeste.Refuser($"Code affaire « {reglages["CodeAffaire"]} » des injonctions {nature} inconnu dans la base du greffe : rien n'est enjoint."));
        var creation = await RelancesRsurv.Scalaire(geste, "SELECT R_CODEAFFAIR_CODE_EVE_PRO_CREA FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", ct,
                                                    new SqlParameter("@c", code.Valeur)) as string;
        TypeDecision? type = null;
        await using (var r = await geste.LireAsync("""
            SELECT R_TYPEDECISI_VALEUR, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_TYPE_DEPOSANT_GED, R_TYPEDECISI_NOM_DEPOSANT_GED,
                   R_TYPEDECISI_CODE_EVE_PRO, R_TYPEDECISI_PARAMETRE_EDITION
            FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t
            """, ct, new SqlParameter("@t", reglages["TypeDecision"]!)))
            if (await r.ReadAsync(ct))
            {
                string? Opt(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
                type = new TypeDecision(FormeLigne.Texte(r, "R_TYPEDECISI_VALEUR"), r["R_TYPEDECISI_ACCEPTE"] is bool b ? b : null,
                    Opt("R_TYPEDECISI_NATURE_DOC_GED"), Opt("R_TYPEDECISI_TYPE_DEPOSANT_GED"), Opt("R_TYPEDECISI_NOM_DEPOSANT_GED"),
                    Opt("R_TYPEDECISI_CODE_EVE_PRO"), Opt("R_TYPEDECISI_PARAMETRE_EDITION"));
            }
        if (type is null) return (null, IssueGeste.Refuser($"Type de décision « {reglages["TypeDecision"]} » des injonctions {nature} inconnu dans la base du greffe : rien n'est enjoint."));
        return (new Contexte(nature, reglages, saisie, code, creation, type), null);
    }

    /// <summary>L'etape « Cabinet et decision » (en tete du fichier) : ses controles, aux messages de RIG v2 quand il en a un ; un refus
    /// met en rouge la saisie a corriger (exigence 3 du plan-0b5d53ce : FormeFile.tsx colore le Parametre nomme, IssueGeste.Champ).</summary>
    private static async Task<(Saisie? Saisie, ChampEnErreur[]? Refus)> SaisieAsync(GesteEnCours geste, string nature, CancellationToken ct)
    {
        string S(string libelle) => geste.Demande.Valeurs.TryGetValue(libelle, out var v) ? v.Trim() : "";
        static (Saisie?, ChampEnErreur[]?) Rouge(string message, params string[] champs) => (null, [.. champs.Select(c => new ChampEnErreur(c, message))]);
        var jour = geste.Maintenant.Date;

        // Le cabinet de liquidation d'astreinte, a venir (« Type=FUTUR »).
        if (S(ParametreDateCabinet).Length == 0) return Rouge(CreationV2.Obligatoire(ParametreDateCabinet), ParametreDateCabinet);
        if (AudiencesV2.Date(S(ParametreDateCabinet)) is not { } dateCabinet)
            return Rouge($"« {ParametreDateCabinet} » : date illisible ({S(ParametreDateCabinet)}).", ParametreDateCabinet);
        if (dateCabinet < jour)
            return Rouge($"Le cabinet de liquidation d'astreinte doit être à venir : RIG v2 ne propose que les cabinets futurs ({FormeLigne.Date(dateCabinet)}).",
                         ParametreDateCabinet);
        var chambre = S(ParametreCabinet) is { Length: > 0 } c ? c : null;
        var cabinets = await EcrivainRetourAudience.AudiencesDuJourAsync(geste, dateCabinet, false, chambre, ct);
        var typeACreer = S(ParametreTypeCabinet) is { Length: > 0 } tc ? tc : null;
        if (cabinets.Count == 0 && typeACreer is null)
            return Rouge($"Aucun cabinet le {FormeLigne.Date(dateCabinet)}{(chambre is null ? "" : $" pour la chambre « {chambre} »")} dans la base du greffe : " +
                         $"choisissez une autre date, ou donnez « {ParametreTypeCabinet} » pour le créer (RIG v2 le crée depuis la recherche des cabinets).",
                         ParametreDateCabinet, ParametreTypeCabinet);
        if (cabinets.Count > 1)
            return Rouge($"{cabinets.Count} cabinets le {FormeLigne.Date(dateCabinet)} : précisez « {ParametreCabinet} » (le code de sa chambre).", ParametreCabinet);
        var (idCabinet, libelle) = cabinets.Count == 1 ? cabinets[0] : (0, "");
        int? jugeCabinet = null, greffierCabinet = null;
        var admis = "";
        await using (var r = await geste.LireAsync("""
                         SELECT IdJuge, IdGreffierAssermente, TypesClassementAdmis FROM pcol.Audience WHERE Id = @id
                         """, ct, new SqlParameter("@id", idCabinet)))
            if (await r.ReadAsync(ct))
            {
                jugeCabinet = r["IdJuge"] is DBNull ? null : Convert.ToInt32(r["IdJuge"], CultureInfo.InvariantCulture);
                greffierCabinet = r["IdGreffierAssermente"] is DBNull ? null : Convert.ToInt32(r["IdGreffierAssermente"], CultureInfo.InvariantCulture);
                admis = FormeLigne.Texte(r, "TypesClassementAdmis");
            }
        var heure = S(ParametreHeure) is { Length: > 0 } h ? h : null;
        if (heure is { Length: > 5 }) return Rouge($"« {ParametreHeure} » : cinq caractères au plus (« 09:30 »).", ParametreHeure);

        // Le type de classement : saisi, sinon le seul que le cabinet admet.
        var classement = S(ParametreClassement);
        if (classement.Length == 0)
        {
            var types = admis.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (types.Length == 1) classement = types[0];
        }
        if (classement.Length == 0) return Rouge("Le type classement du cabinet est obligatoire", ParametreClassement);
        if (classement.Length > 5) return Rouge($"« {ParametreClassement} » : cinq caractères au plus.", ParametreClassement);

        // Le juge et le greffier : saisis par leur abrege, sinon ceux du cabinet.
        var juge = jugeCabinet;
        if (S(ParametreJuge) is { Length: > 0 } abregeJuge)
        {
            juge = await PersonneAsync(geste, "v2.JUGE", "JUG_ID_JUG", "JUG_ABREGE", "JUG_ACTIF", abregeJuge, ct);
            if (juge is null)
                return Rouge($"Le juge « {abregeJuge} » n'est pas utilisable en saisie dans la base du greffe (abrégé inconnu, en double ou inactif).", ParametreJuge);
        }
        if (juge is null) return Rouge(CreationV2.Obligatoire(ParametreJuge) + " Le cabinet choisi n'a pas de juge.", ParametreJuge);
        var greffier = greffierCabinet;
        if (S(ParametreGreffier) is { Length: > 0 } abregeGreffier)
        {
            greffier = await PersonneAsync(geste, "ref.GreffierAssermente", "Id", "Abrege", "EstActif", abregeGreffier, ct);
            if (greffier is null)
                return Rouge($"Le greffier « {abregeGreffier} » n'est pas utilisable en saisie dans la base du greffe (abrégé inconnu, en double ou inactif).",
                             ParametreGreffier);
        }
        if (greffier is null) return Rouge(CreationV2.Obligatoire(ParametreGreffier) + " Le cabinet choisi n'a pas de greffier.", ParametreGreffier);

        // La date prevue de la decision.
        if (S(ParametreDatePrevue).Length == 0) return Rouge(CreationV2.Obligatoire(ParametreDatePrevue), ParametreDatePrevue);
        if (AudiencesV2.Date(S(ParametreDatePrevue)) is not { } datePrevue)
            return Rouge($"« {ParametreDatePrevue} » : date illisible ({S(ParametreDatePrevue)}).", ParametreDatePrevue);
        if (datePrevue < jour) return Rouge("La date de décision doit être supérieur ou égale à la date du jour", ParametreDatePrevue);

        // La date limite pour deposer, quand le groupe de la surveillance la demande.
        DateTime? dateLimite = null;
        if (await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) p.Valeur FROM rcs.ReglageDiligence AS p JOIN rcs.NatureDiligence AS n ON n.GroupeDiligence = p.GroupeDiligence
                WHERE p.Niveau = 'Groupe' AND p.Nom = 'DelaiInjonction' AND n.Code = @n ORDER BY p.Id
                """, ct, new SqlParameter("@n", nature)) is "DTLIMIT")
        {
            if (S(ParametreDateLimite).Length == 0) return Rouge(CreationV2.Obligatoire(ParametreDateLimite), ParametreDateLimite);
            if (AudiencesV2.Date(S(ParametreDateLimite)) is not { } limite)
                return Rouge($"« {ParametreDateLimite} » : date illisible ({S(ParametreDateLimite)}).", ParametreDateLimite);
            if (limite < jour.AddMonths(1) || limite > jour.AddMonths(6))
                return Rouge("La date limite pour déposer doit être au moins supérieur à 1 mois et inférieur à 6 mois", ParametreDateLimite);
            dateLimite = limite;
        }

        var avertissement = dateCabinet < jour.AddMonths(1) ? "Attention, vous avez choisit un cabinet à moins de 1 mois de la date du jour" : null;
        if (idCabinet != 0) return (new Saisie(idCabinet, libelle, heure, classement, juge.Value, greffier.Value, datePrevue, dateLimite, avertissement), null);

        // Le cabinet a creer : les controles de la creation de PROC_CABINET (EcrivainCabinets.cs, en tete), rien n'est ecrit ici.
        bool? codeExige;
        await using (var r = await geste.LireAsync("SELECT AParametrageCabinet FROM pcol.TypeAudience WHERE Code = @t", ct,
                         new SqlParameter("@t", typeACreer!)))
            codeExige = await r.ReadAsync(ct) ? !r.IsDBNull(0) && r.GetBoolean(0) : null;
        if (codeExige is null) return Rouge($"« {ParametreTypeCabinet} » : « {typeACreer} » n'est pas un type de cabinet de la liste.", ParametreTypeCabinet);
        if (codeExige == true && chambre is null)
            return Rouge($"« {ParametreCabinet} » est obligatoire pour créer un cabinet de type {typeACreer} (RIG v2 l'exige pour ce type).", ParametreCabinet);
        if (chambre is not null)
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM pcol.Cabinet WHERE Code = @c", ct, new SqlParameter("@c", chambre)))
                if (await r.ReadAsync(ct) && r.GetInt32(0) == 0)
                    return Rouge($"« {ParametreCabinet} » : « {chambre} » n'est pas un code cabinet de la liste.", ParametreCabinet);
        if (heure is null) return Rouge(CreationV2.Obligatoire(ParametreHeure) + " C'est l'heure du cabinet à créer.", ParametreHeure);
        if (!System.Text.RegularExpressions.Regex.IsMatch(heure, @"^([01]\d|2[0-3]):[0-5]\d$"))
            return Rouge($"« {ParametreHeure} » : une heure HH:MM ({heure}).", ParametreHeure);
        return (new Saisie(0, $"cabinet {typeACreer} du {FormeLigne.Date(dateCabinet)} à {heure} (créé)", heure, classement, juge.Value, greffier.Value,
                           datePrevue, dateLimite, avertissement, new CabinetACreer(typeACreer!, chambre, dateCabinet, heure, juge.Value, greffier.Value)), null);
    }

    /// <summary>
    /// Le cabinet de l'injonction : celui choisi, ou celui a creer (<see cref="Saisie.Creation"/>), cree par la PREMIERE injonction du geste
    /// comme PROC_CABINET le cree (AudienceCabinet.CreateCabinet, AUDNC_AUDIENCE = 0, les valeurs d'EcrivainCabinets.cs) et retrouve par les
    /// suivantes (meme code, date, heure et juge : la regle du doublon d'EcrivainCabinets) ; rend son id, son libelle et sa trace s'il
    /// vient d'etre cree.
    /// </summary>
    internal static async Task<(int Id, string Libelle, TraceGeste? Trace)> CabinetAsync(GesteEnCours geste, Saisie saisie, CancellationToken ct)
    {
        if (saisie.Creation is not { } cr) return (saisie.IdCabinet, saisie.LibelleCabinet, null);
        int? id = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM pcol.Audience
            WHERE EstAudience = 0 AND ISNULL(Cabinet, '') = @code AND DateAudience = @date AND Heure = @heure AND IdJuge = @juge
            ORDER BY Id
            """, ct, new SqlParameter("@code", cr.Code ?? ""), new SqlParameter("@date", cr.Date), new SqlParameter("@heure", cr.Heure),
            new SqlParameter("@juge", cr.Juge)))
            if (await r.ReadAsync(ct)) id = r.GetInt32(0);
        TraceGeste? trace = null;
        if (id is null)
        {
            id = await geste.InsererAsync("pcol.Audience", "Id", new Dictionary<string, object?>
            {
                ["EstAudience"] = false, ["TypeAudience"] = cr.Type, ["Cabinet"] = cr.Code, ["DateAudience"] = cr.Date,
                ["Heure"] = cr.Heure, ["IdJuge"] = cr.Juge, ["IdGreffierAssermente"] = cr.Greffier, ["NombreAppels"] = (short)0,
                ["ANumerosAppelAttribues"] = false, ["EstPublique"] = true, ["EtatAudience"] = "1", ["EtatCabinet"] = "1",
                ["EstDiffusee"] = false, ["EstNonDisponibleWeb"] = false,
            }, ct);
            var texte = id.Value.ToString(CultureInfo.InvariantCulture);
            trace = new TraceGeste("reglage", $"le cabinet du {FormeLigne.Date(cr.Date)} à {cr.Heure}", texte, "a cree", null, cr);
        }
        string libelle;
        await using (var r = await geste.LireAsync($$"""
            SELECT {{AudiencesV2.Libelle}} AS Libelle FROM pcol.Audience AS a {{AudiencesV2.Jointures}} WHERE a.Id = @id
            """, ct, new SqlParameter("@id", id.Value)))
            libelle = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "Libelle") : saisie.LibelleCabinet;
        return (id.Value, libelle, trace);
    }

    // La meme lecture qu'EcrivainComposition.PersonneAsync (privee, dans le fichier du lot 7 encore en cours dans un autre fil le
    // 26/11/2026) : abrege non vide, utilisable en saisie, porte par une seule personne. A reunir quand le lot 7 est integre.
    internal static async Task<int?> PersonneAsync(GesteEnCours geste, string table, string colonneId, string colonneAbrege, string colonneActif,
                                                 string abrege, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(
            $"SELECT TOP (2) {colonneId} AS Id FROM {table} WHERE {colonneAbrege} = @a AND {colonneActif} = 1 ORDER BY {colonneId}",
            ct, new SqlParameter("@a", abrege));
        if (!await r.ReadAsync(ct)) return null;
        var id = Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture);
        return await r.ReadAsync(ct) ? null : id;
    }

    /// <summary>
    /// Le dossier <paramref name="idDossier"/> en defendeur et son intervenant ; un refus si RIG v2 ne pourrait pas creer l'intervenant
    /// (PrepaParties prend le premier dirigeant par .First(), PROC_ISURV.cs:305 et :327 : sans dirigeant, il s'arrete).
    /// </summary>
    /// <paramref name="avecIntervenant"/> faux : une surveillance du juge commis, dont l'instance n'a pas d'intervenant (PrepaParties, branche JugeCommis).
    internal static async Task<(Dossier? Dossier, string? Refus)> DossierAsync(GesteEnCours geste, int idDossier, CancellationToken ct, bool avecIntervenant = true)
    {
        Dossier? d = null;
        await using (var r = await geste.LireAsync("""
            SELECT s.Id, s.NumeroGestion, s.Siren, s.TypeRcs, s.IdIdentite, e.Civilite, e.Denomination, e.Patronyme, e.Prenom, e.NomUsage,
                   e.FormeJuridique, e.DateNaissance
            FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            WHERE s.Id = @id
            """, ct, new SqlParameter("@id", idDossier)))
            if (await r.ReadAsync(ct))
            {
                string? Opt(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
                // Personne morale : une entreprise sans patronyme. La designation de la fiche, que l'inscrit remplace ci-dessous.
                var pm = Opt("Patronyme") is null;
                var designation = pm ? FormeLigne.Texte(r, "Denomination")
                    : string.Join(' ', new[] { Opt("NomUsage") ?? Opt("Patronyme"), Opt("Prenom") }.Where(x => x is not null));
                d = new Dossier(idDossier, FormeLigne.Texte(r, "NumeroGestion"), FormeRelance.NomDossier(r), designation, Opt("Siren"), pm,
                    pm ? "PM" : Opt("Civilite") ?? "", pm ? Opt("FormeJuridique") : null, pm ? null : FormeLigne.DateDe(r, "DateNaissance"),
                    r["IdIdentite"] is DBNull ? null : Convert.ToInt32(r["IdIdentite"], CultureInfo.InvariantCulture), null, null);
            }
        if (d is null) return (null, $"Dossier introuvable dans la base du greffe ({idDossier}).");

        // Partie.CreatePartie(numOrdre, DossierRCS) (Partie.cs:453-487) et GenererNomPartie (:1196-1222) : l'inscrit PM (denomination d'usage,
        // forme juridique), s'il est dans la base. Pas d'inscrit PP : la recherche SDCA / SDBE ne retient que des personnes morales de type 1
        // (inscrit PM, B1 / C1 / D1 : LecteurRelancesComptesAnnuels.ExerciceRechercheSql, LecteurRelancesBeneficiaires), PROC_DCA_INJ.gestes bloc 9.
        if (d.PersonneMorale)
        {
            await using (var r = await geste.LireAsync("SELECT Denomination, FormeJuridique FROM rcs.InscritMoral WHERE IdDossier = @id", ct, new SqlParameter("@id", idDossier)))
                if (await r.ReadAsync(ct))
                    d = d with
                    {
                        NomPartie = FormeLigne.Texte(r, "Denomination") is { Length: > 0 } den ? den : null,
                        FormeJuridique = FormeLigne.Texte(r, "FormeJuridique") is { Length: > 0 } f ? f : d.FormeJuridique,
                    };
            d = d with { NomPartie = await CreationV2.NomAvecFormeJuridiqueAsync(geste, d.NomPartie ?? d.Designation, d.FormeJuridique, majuscule: false, ct) };
        }
        // L'adresse : celle de l'etablissement referent, pour tout dossier (DossierRCS.cs:874-950).
        d = d with { IdAdresse = await DestinataireDossierV2.AdresseReferentAsync(geste, idDossier, ct) };

        if (!avecIntervenant) return (d, null);
        Intervenant? intervenant = null;
        string? formeDirigeant = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) dg.EstPhysique, dg.Siren, dg.IdAdresse, dg.Civilite, dg.NomUsage, dg.Patronyme, dg.Prenom, dg.Prenoms, dg.DateNaissance, dg.LieuNaissance,
                   dg.DepartementNaissance, dg.ArrondissementNaissance, dg.PaysNaissance, dg.Denomination, dg.DenominationStatuts, dg.FormeJuridique
            FROM rcs.DirigeantNomme AS dg JOIN rcs.FonctionDirigeant AS f ON f.Code = dg.Fonction AND f.EstRepresentantLegal = 1
            WHERE dg.IdDossier = @id AND dg.EstSupprime = 0
            ORDER BY dg.Ordre, dg.Id
            """, ct, new SqlParameter("@id", idDossier)))
            if (await r.ReadAsync(ct))
            {
                string? Opt(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
                var pp = r["EstPhysique"] is true;
                // PROC_ISURV._GenererNomIntervenant (RIG v2 du 02/12/2026, PROC_ISURV.cs:317, :346, :377-382 ; Metier.cs:329, :335) : nom d'usage (sinon
                // patronyme) et TOUS les prenoms d'etat civil (sinon le prenom d'usage) d'une personne physique -- avant le 02/12, le prenom
                // d'usage d'abord (GenererNomPartie) ; la denomination d'une personne morale (celle d'usage, sinon celle des statuts), sa forme juridique plus bas.
                var nom = pp ? $"{Opt("NomUsage") ?? Opt("Patronyme")} {Opt("Prenoms") ?? Opt("Prenom")}".Trim()
                             : Opt("Denomination") ?? Opt("DenominationStatuts") ?? "";
                formeDirigeant = pp ? null : Opt("FormeJuridique");
                intervenant = new Intervenant(nom, pp ? Opt("Civilite") ?? "" : "PM", Opt("Siren"),
                    pp ? FormeLigne.DateDe(r, "DateNaissance") : null, pp ? Opt("LieuNaissance") : null,
                    pp ? Opt("DepartementNaissance") : null, pp ? Opt("ArrondissementNaissance") : null, pp ? Opt("PaysNaissance") : null,
                    r["IdAdresse"] is int adresse ? adresse : null);
            }
        if (intervenant is null)
            return (null, $"{d.Nom} : aucun dirigeant représentant légal en fonction ; RIG v2 ne peut pas créer l'intervenant de l'injonction (rien n'est enjoint).");
        // Une personne morale : sa designation AVEC sa forme juridique (« la SAS ECT », Partie.GenererNomPartie(dirigeant, greffe, false)), comme la societe defenderesse. Mesure sur les injonctions tirees au sort, lot 10 du plan-9ec7f16d.
        if (intervenant.Civilite == "PM")
            intervenant = intervenant with { Nom = await CreationV2.NomAvecFormeJuridiqueAsync(geste, intervenant.Nom, formeDirigeant, majuscule: false, ct) };
        return (d with { Intervenant = intervenant }, null);
    }

    // ------------------------------------------------------------------ CE QUE L'INJONCTION ECRIT

    /// <summary>La demande du lot (PROC_ISURV.cs:651-652), validee : « Injonctions du groupe <groupe> - n occurence(s) ».</summary>
    internal static async Task<(int? Id, string? Refus)> LotAsync(GesteEnCours geste, string nature, int injonctions, CancellationToken ct)
    {
        var lot = await RelancesRsurv.DemandeAsync(geste, null, $"Injonctions du groupe {await RelancesRsurv.GroupeAsync(geste, nature, ct)} - {injonctions} occurence(s)",
                                                   null, null, null, null, ct, "ISURV");
        return (lot.Id, lot.Refus);
    }

    /// <summary>
    /// UNE injonction du dossier <paramref name="d"/> sur sa diligence <paramref name="idDiligence"/> (et l'exercice <paramref name="idExercice"/>
    /// cloture le <paramref name="cloture"/> pour SDCA) : tout ce que l'en-tete du fichier nomme, dans la transaction du geste.
    /// </summary>
    internal static async Task<(Enjointe? Enjointe, string? Refus)> EnjoindreAsync(GesteEnCours geste, Contexte c, Dossier d, int idDiligence,
        int? idExercice, DateTime? cloture, int idLot, CancellationToken ct)
    {
        var jour = geste.Maintenant.Date;
        var annee = geste.Maintenant.Year;
        var reglages = c.Reglages;

        // Les numeros (_GenererNumeros, PROC_ISURV.cs:493-500) : le role du code affaire et le repertoire general, annee en cours.
        var (role, refusRole) = await CreationV2.NumeroAsync(geste, c.Code.TypeNumRole, annee, ct);
        if (role is null) return (null, refusRole);
        var (repertoire, refusRep) = await CreationV2.NumeroAsync(geste, "JGAFF", annee, ct);
        if (repertoire is null) return (null, refusRep);

        // La demande OPE de l'instance et son affaire.
        var (demande, refusDemande) = await CreationV2.CreerDemandeAsync(geste, "OPE", "V", ct);
        if (demande is null) return (null, refusDemande);
        await geste.EcrireAsync("UPDATE rcs.Demande SET ValideeLe = @maintenant WHERE Id = @id;" + DemandesRcs.Lier("IdDossier", "@dossier", "@id") + DemandesRcs.Lier("IdDemandeMere", "@lot", "@id"), ct,
            new SqlParameter("@dossier", d.Id), new SqlParameter("@lot", idLot), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
        // L'arrivee, la categorie et la ligne du rapport general de Demande.CreateDemande (InfosInstanceGeneree.cs:34 ; close « V », :614-622).
        var (arrivee, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, demande.Id, "OPE", "V", ct);
        if (refusArrivee is not null) return (null, refusArrivee);

        // L'instance.
        var demandeur = reglages["DesignationDemandeur"]!;
        var nomCourant = CreationV2.NomCourant(demandeur, d.Defendeur);
        var idInstance = await CreationV2.InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN", new Dictionary<string, object?>
        {
            ["INSTN_ID_AFFRE"] = demande.IdAffaire, ["INSTN_CODE_AFFAIRE"] = c.Code.Valeur, ["INSTN_NATURE_AFFAIRE"] = reglages["NatureAffaire"],
            ["INSTN_ETAT_INSTANCE"] = "0", ["INSTN_ETAT_INFO"] = "1", ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            ["INSTN_DATE_SAISINE_GREFFE"] = jour, ["INSTN_DATE_ENROLEMENT"] = jour, ["INSTN_CODE_ACTE_PROCE"] = reglages["ActeSaisine"],
            ["INSTN_DATE_ACTE"] = jour, ["INSTN_TYPE_INSTANCE"] = c.Code.TypeInstance, ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire,
            ["INSTN_NOM_COURANT"] = nomCourant,
        }, ct);

        // Les trois parties.
        static string? Couper(string? s, int n) => s is null ? null : s.Length <= n ? s : s[..n];   // Instance.TronquageAuto (PROC_ISURV.cs:579)
        var parties = new List<(string Qualif, Dictionary<string, object?> Valeurs)>
        {
            ("D", new() { ["PRT_DESIGNATION"] = demandeur, ["PRT_NOM"] = demandeur, ["PRT_CIVILITE"] = Couper(reglages["CiviliteDemandeur"], 7) }),
            ("F", new()
            {
                ["PRT_DESIGNATION"] = d.Defendeur, ["PRT_NOM"] = d.Defendeur, ["PRT_SIREN"] = d.Siren,
                ["PRT_CIVILITE"] = Couper(d.Civilite, 7), ["PRT_FORME_JURIDIQUE_UTI"] = d.FormeJuridique, ["PRT_DATE_NAISSANCE"] = d.DateNaissance,
                ["PRT_ID_DSRCS"] = d.Id, ["PRT_ID_RPRTR"] = d.IdEntreprise, ["PRT_ID_ADRBS"] = d.IdAdresse,
            }),
        };
        if (d.Intervenant is { } intervenant)
            parties.Add(("I", new()
            {
                ["PRT_DESIGNATION"] = intervenant.Nom, ["PRT_NOM"] = intervenant.Nom, ["PRT_CIVILITE"] = Couper(intervenant.Civilite, 7),
                ["PRT_SIREN"] = intervenant.Siren, ["PRT_DATE_NAISSANCE"] = intervenant.DateNaissance,
                ["PRT_LIEU_NAISSANCE"] = Couper(intervenant.Lieu, 50), ["PRT_DEPARTEMENT_NAISS"] = Couper(intervenant.Departement, 3),
                ["PRT_ARROND_NAISSANCE"] = Couper(intervenant.Arrondissement, 2), ["PRT_PAYS"] = Couper(intervenant.Pays, 3),
                ["PRT_ID_ADRBS"] = intervenant.IdAdresse,
            }));
        // Le numero source de chaque partie (le constructeur Partie(codeGreffe), Partie.cs:410) : les colonnes que la table du greffe porte
        // (une base de banc n'en a qu'une partie).
        var colPartie = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        foreach (var (qualif, valeurs) in parties)
        {
            if (colPartie.Contains("PRT_NUMERO_SOURCE")) valeurs["PRT_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant();
            valeurs["PRT_ID_INSTN"] = idInstance;
            valeurs["PRT_NUM_ORDRE"] = (short)1;
            valeurs["PRT_QUALIF_PARTIE"] = qualif;
            valeurs["PRT_COPIE_DECISION"] = true;
            valeurs["PRT_EDITION_JUGEMENT"] = "D";
            valeurs["PRT_MANDATAIRE_EDITION_JUGEMENT"] = "D";
            valeurs["PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT"] = "D";
            await CreationV2.InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", valeurs.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value), ct);
        }

        // fix-ok: trois manques mesures en rejouant 40 vraies injonctions tirees au sort (lot 10 du plan-9ec7f16d, 23/12/2026) -- le texte de l'acte de saisine, la presentation du
        // demandeur et de l'intervenant, le texte et la monnaie du chef de demande n'etaient pas ecrits.
        // Le texte de l'acte de saisine (Instance.ConstruireTexteActeSaisine, Instance.cs:3862-3881 : « saisine d'office du 20/03/2026 ») et la presentation « A » de chaque partie (Partie.cs:408).
        await EcrivainChangementJuge.CompleterInstanceAsync(geste, idInstance, reglages["ActeSaisine"]!, jour, ct);

        // Le chef de demande.
        if (reglages["CodeChef"] is { } codeChef)
        {
            var texte = cloture is { } dc ? FormeLigne.Date(dc)
                : await RelancesRsurv.Scalaire(geste, "SELECT R_CODECHEF_TEXTE_DEMANDE FROM v2.CODE_CHEF WHERE R_CODECHEF_VALEUR = @c", ct,
                                               new SqlParameter("@c", codeChef)) as string;
            var chef = new Dictionary<string, object?> { ["CHFDM_ID_INSTN"] = idInstance, ["CHFDM_NUM_ORDRE"] = (short)1, ["CHFDM_CODE_CHEF"] = codeChef, ["CHFDM_TEXTE_LIBRE"] = texte };
            // Le texte de la demande (ChefDemande.ConstruireTexteDemande a la sauvegarde, ChefDemande.cs:368-395) : le modele du code chef, « [Libre] » = le texte libre, les autres balises
            // vides ; la monnaie est celle par defaut de la table V2.
            var colChef = await RelancesRsurv.ColonnesAsync(geste, "v2.CHEF_DEMANDE", ct);
            if (colChef.Contains("CHFDM_TEXTE_DEMANDE")
                && await RelancesRsurv.Scalaire(geste, "SELECT R_CODECHEF_TEXTE_DEMANDE FROM v2.CODE_CHEF WHERE R_CODECHEF_VALEUR = @c", ct, new SqlParameter("@c", codeChef)) is string modele)
                chef["CHFDM_TEXTE_DEMANDE"] = new[] { "[Somme]", "[Somme1]", "[Date1]", "[Date2]", "[TauxInteret]", "[TypeInteret]" }.Aggregate(modele, (t, balise) => t.Replace(balise, "", StringComparison.Ordinal))
                    .Replace("[Libre]", texte, StringComparison.Ordinal);
            if (colChef.Contains("CHFDM_MONNAIE")) chef["CHFDM_MONNAIE"] = "EUR";
            await geste.InsererAsync("v2.CHEF_DEMANDE", "CHFDM_ID_CHFDM", chef, ct);
        }

        // Le cabinet (cree a la premiere injonction s'il est a creer), l'appel au cabinet, puis son heure.
        var (idCabinet, libelleCabinet, traceCabinet) = await CabinetAsync(geste, c.Saisie, ct);
        var appel = await EcrivainRetourAudience.InsererAppelAsync(geste, idInstance, role, 1, idCabinet, null, c.Saisie.TypeClassement,
                                                                   libelleCabinet, ct);
        if (c.Saisie.Heure is { } heure)
            await geste.EcrireAsync("UPDATE pcol.AppelAffaire SET HeureAppel = @h WHERE Id = @id", ct,
                new SqlParameter("@h", heure), new SqlParameter("@id", int.Parse(appel.IdObjet!, CultureInfo.InvariantCulture)));

        // La decision d'injonction.
        var decision = (await EcrivainMiseAuPointChambres.CreerDecisionAsync(geste, idInstance, role, c.Type.Valeur, c.Saisie.DatePrevue, null, ct)).Traces[0];
        var idDecision = int.Parse(decision.IdObjet!, CultureInfo.InvariantCulture);
        await geste.EcrireAsync("""
            UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ID_JUG = @juge, DCJDC_ID_GRASS = @greffier, DCJDC_SENS_GENERAL = @sens, DCJDC_AVEC_PIECE_NUMERISE = 1,
                   DCJDC_NATURE_DOC_GED = @nature, DCJDC_TYPE_DEPOSANT_GED = @typeDeposant, DCJDC_NOM_DEPOSANT_GED = @nomDeposant,
                   DCJDC_ETAT_ARCHIVAGE = '0', DCJDC_MODE_ARCHIVAGE = '0'
            WHERE DCJDC_ID_DCJDC = @id
            """, ct, new SqlParameter("@juge", c.Saisie.IdJuge), new SqlParameter("@greffier", c.Saisie.IdGreffier),
            new SqlParameter("@sens", c.Type.Accepte is { } a ? a ? "ACCTT" : "REJTT" : DBNull.Value),
            new SqlParameter("@nature", (object?)c.Type.NatureDoc ?? DBNull.Value), new SqlParameter("@typeDeposant", (object?)c.Type.TypeDeposant ?? DBNull.Value),
            new SqlParameter("@nomDeposant", (object?)c.Type.NomDeposant ?? DBNull.Value), new SqlParameter("@id", idDecision));

        // Les evenements : ceux de creation du code affaire (du jour) qui existent dans CODE_EVE_PRO, puis la date limite pour deposer ; celui de la decision s'ecrit a sa signature.
        var evenements = new List<string>();
        var evenementsCodeAffaire = new List<EditionsEvenementV2.Evenement>();
        foreach (var eve in (c.EvenementsCreation ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct, new SqlParameter("@c", eve)) is int n && n > 0)
            {
                evenementsCodeAffaire.Add((await EvenementsProcedureV2.SurvenuAsync(geste, idInstance, eve, jour, avecFutur: false, ct)).Evenements[0]);
                evenements.Add(eve);
            }
        if (c.Saisie.DateLimite is { } limiteDepot)
        {
            var codeLimite = await FacturationV2.ReglageAsync(geste, "SURV_CEP_DT_LIMITE_DEPOT", ct) is { Length: > 0 } cl0 ? cl0 : "INJLIMITE";
            await EvenementsProcedureV2.FuturAsync(geste, idInstance, codeLimite, null, limiteDepot, ct);
            evenements.Add(codeLimite);
        }

        // La relance d'injonction sur la diligence, et ses parametres.
        var idParametre = await geste.InsererAsync("rcs.ParametreDiligence", "Id", new Dictionary<string, object?>
        {
            ["AEditionsDifferees"] = reglages["ForcerDiffere"] == "1", ["NonDistribue"] = reglages["ApresAvise"],
            ["AAstreinte"] = reglages["Astreinte"] == "1", ["TauxAstreinte"] = 0d, ["Npai"] = reglages["TraitementNpai"],
            ["RetraitRole"] = reglages["ModaliteRetraitRole"], ["RetraitRoleMentionNpai"] = reglages["RetraitRoleMentionNPAI"],
            ["RetraitRoleMentionDepot"] = reglages["RetraitRoleMentionDepot"], ["RetraitRoleOrdonnanceNpai"] = reglages["RetraitRoleOrdoNPAI"],
            ["RetraitRoleOrdonnanceDepot"] = reglages["RetraitRoleOrdoDepot"], ["EstTarifee"] = reglages["ModeFactu"] == "T",
        }, ct);
        var relances = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM rcs.Relance WHERE IdDiligence = @g", ct,
                                                                     new SqlParameter("@g", idDiligence)), CultureInfo.InvariantCulture) + 1;
        var typeRelance = RechercheSurveillancesV2.CodeTypeRelance(c.Nature);
        // fix-ok: mesure du lot 47 (plan-0b5d53ce, 11/12/2026, copie de dev) -- l'injonction du dossier 214724 tombait en erreur 515 : la relance
        // d'injonction s'ecrivait sans RLCRC_FACTURE, colonne NOT NULL de RIG_DEV ; RIG v2 la pose a faux (DBBool par defaut false,
        // RigBaseGreffe\GREFFE\RELANCE_RCS.cs:104-109 ; RelanceRcs.CreateRelanceRcs appele par Exercice.CreerRelanceInjonctionDCA, Exercice.cs:355).
        await geste.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
        {
            ["IdDiligence"] = idDiligence, ["NumeroOrdre"] = (short)relances, ["Auteur"] = "4", ["Intervenant"] = "1",
            ["DateRelance"] = jour, ["TypeRelance"] = typeRelance, ["IdInstance"] = idInstance, ["EstFacturee"] = false,
        }, ct);
        var etatRelance = (relances * 2).ToString(CultureInfo.InvariantCulture);
        await geste.EcrireAsync("UPDATE rcs.Diligence SET IdParametreDiligence = @p, EtatRelance = @etat WHERE Id = @g", ct,
            new SqlParameter("@p", idParametre), new SqlParameter("@etat", etatRelance), new SqlParameter("@g", idDiligence));
        if (idExercice is { } x)
            await geste.EcrireAsync("UPDATE rcs.Exercice SET EtatDca = @etat WHERE Id = @x", ct,
                new SqlParameter("@etat", etatRelance + etatRelance), new SqlParameter("@x", x));

        // La demande : son nom (le nom courant de l'instance), son indicatif, ses numeros, son lien a l'instance.
        await CreationV2.RattacherAsync(geste, demande, nomCourant, role, $"{role} {repertoire}".Trim(), DemandesRcs.Instance,
                                        idInstance.ToString(CultureInfo.InvariantCulture), ct);

        // LES EDITIONS (_GenererEditions, PROC_ISURV.cs:432-473), sur la demande de l'instance, ECRITES COMME RIG_DEV LES MONTRE (mesure du
        // 03/12/2026, demandes OPE filles d'ISURV depuis 2023) : le code de :440-459 pose la liste de l'instance, son courriel et LOT, mais
        // sur 5 176 ordonnances (4 706 « Ord. injonction DCA V2 », dont 2026OP00174 / D2602001281, DMNED 4352396 ; 470 DBE) et 569
        // editions d'evenement du code affaire, AUCUNE ne porte de partie (PART_), 99 % n'ont pas de LISTE_ENTITE_DESTINATION (le reste :
        // une liste vide), aucune n'a de courriel ni de LOT (DMNED_LOT et parametre LOT vides, ForcerDiffere SDBE = 1 compris) ; leur
        // libelle source est celui de l'entite source (DemandeEdition.LibelleSource -> GetLibelleSource, DemandeEdition.cs:3350-3395 :
        // ENTT_LIBELLE, « Décision judiciaire » pour DECI_JUDICIAIRE).
        // L'ordonnance (:436-462) : le reglage d'edition du type de decision, source DECI_JUDICIAIRE, sans liste, sans courriel, sans LOT.
        string? ordonnance = null;
        var editionsDeposees = 0;
        if (c.Type.ParametreEdition is not null)
        {
            var numeroSource = await RelancesRsurv.Scalaire(geste, "SELECT DCJDC_NUMERO_SOURCE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @id", ct,
                                                            new SqlParameter("@id", idDecision)) as string ?? "";
            if (await EcrivainMiseAuPointChambres.EditionDecisionAsync(geste, c.Type.Valeur, numeroSource, ct) is { } edition)
            {
                edition.SansListeDestinataires = true;
                edition.Courriel = null;
                edition.LibelleSource = await RelancesRsurv.Scalaire(geste, "SELECT Libelle FROM ref.Entite WHERE Code = 'DECI_JUDICIAIRE'", ct)
                                        as string ?? "Aucune source";                            // GetLibelleSource, DemandeEdition.cs:3394
                await EditionsEvenementV2.DeposerAsync(geste, demande.Id, edition, ct);
                ordonnance = edition.Libelle;
                editionsDeposees++;
            }
        }
        // Les editions des evenements de creation du code affaire (:465-473 : evePro.CreateDemandeEdition), sans liste (RIG_DEV, ci-dessus).
        if (evenementsCodeAffaire.Count > 0)
        {
            EditionsEvenementV2.Instance inst;
            await using (var r = await geste.LireAsync("""
                SELECT INSTN_NUMERO_SOURCE, INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_CODE_ACTE_PROCE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
                """, ct, new SqlParameter("@i", idInstance)))
            {
                await r.ReadAsync(ct);
                string? Opt(string col) => FormeLigne.Texte(r, col) is { Length: > 0 } s ? s : null;
                inst = new EditionsEvenementV2.Instance(idInstance, role, Opt("INSTN_NUMERO_SOURCE"), Opt("INSTN_NATURE_AFFAIRE"), Opt("INSTN_NAT_AFF_PART"),
                                                        Opt("INSTN_CODE_ACTE_PROCE"));
            }
            foreach (var eve in evenementsCodeAffaire)
            {
                // Les destinataires institutionnels (sans liste), et le code-barre de la piece numerisee de l'evenement (EvenementProcedure.cs:2647-2648).
                var calcul = await EditionsEvenementV2.CalculerAsync(geste, inst, eve, "l'injonction", ct,
                    new EditionsEvenementV2.Acteurs(Parties: false, CodeBarre: eve.AvecPieceNumerisee));
                if (calcul.NonRepris is { } nonRepris) return (null, nonRepris);
                foreach (var e in calcul.Editions)
                {
                    (e.SansListeDestinataires, e.Courriel) = (true, null);
                    await EditionsEvenementV2.DeposerAsync(geste, demande.Id, e, ct);
                    editionsDeposees++;
                }
            }
        }

        // LA FACTURE (_GenererFacture, PROC_ISURV.cs:513-576 ; FacturationV2.FacturerInstanceAsync), que RIG v2 cree avant de sauver
        // l'instance : d'abord une affaire qu'il ne rattache a rien (Affaire.CreateAffaire, :528 -- son client, pose ensuite, n'est pas
        // sauve) ; les articles de l'evenement de la decision (EveProDecisionJudiciaire.CreateArticles(), sans date : la correspondance est
        // celle de la saisine, au tarif) ; le client des parties (Client.CreateClientInstance, :531-533) ; FACTUREE si le reglage ModeFactu
        // de la nature vaut « F », TARIFEE sinon (RIG v2 du 02/12/2026, PROC_ISURV.cs:567-571 : « seul un mode de facturation explicitement
        // paramétré à "Facturer" génère une facture » ; NatureDiligence.parametre.cs:304-330 ; RIG_DEV : SDCA F, SDBE T ; lot 49 du
        // plan-0b5d53ce -- la V3 tarifait toujours) ; « numéro de facture » du recapitulatif : « Tarifé » ou le numero (Facture.cs:440-443).
        // Le commentaire du premier article : le role puis le nom courant, SANS espace (Instance.CommentaireFacturation, Instance.cs:
        // 380-388, l'instance pas encore sauvee : INSTN_NUM_ROLE + GetNomCourantInstance ; mesure dans RIG_DEV, demande D2534301518 :
        // « 2025OP08051Le PRESIDENT DU TRIBUNAL DE COMMERCE DE GRENOBLE # ... »).
        await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        var numeroFacture = "";
        string? compteRendu = null;
        var tracesFacture = new List<TraceGeste>();
        var tarifer = c.Reglages["ModeFactu"] != "F";
        if (c.Type.CodeEvePro is { } eveFacture)
        {
            var (articles, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, idInstance, eveFacture, null, role + nomCourant, ct);
            if (articles is null) return (null, refusArticles);
            if (articles.Count > 0)
            {
                var (client, _) = await FacturationV2.ClientInstanceAsync(geste, idInstance, ct);
                if (client is null) (numeroFacture, compteRendu) = ("Pas de facture générée", "pas de facture : aucune partie n'a d'adresse");
                else
                {
                    var (facture, idClientCree, motif) = await FacturationV2.FacturerInstanceAsync(geste, tarifer, demande.IdAffaire,
                        new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), articles, client, jour, role, role + nomCourant, ct);
                    if (facture is null) (numeroFacture, compteRendu) = (" : Erreur Facturation", $"facture non créée : {motif}");
                    else
                    {
                        (numeroFacture, compteRendu) = (facture.Facture?.Numero ?? "Tarifé", facture.Message());
                        tracesFacture.AddRange(facture.Traces(idClientCree, demande.Numero));
                    }
                }
            }
        }

        // LES MOTS DIRECTEURS de l'instance (_AfterSauve, PROC_ISURV.cs:725-731 : Instance.GenererMotDirecteur ; MotsDirecteursV2.cs).
        var mots = await MotsDirecteursV2.GenererAsync(geste, idInstance, ct);

        var trace = new TraceGeste("affaire", $"l'injonction {role} du dossier {d.NumeroGestion}", idInstance.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new Dictionary<string, string?>
            {
                ["Role"] = role, ["Repertoire"] = repertoire, ["Demande"] = demande.Numero, ["Nature"] = c.Nature, ["Dossier"] = d.NumeroGestion,
                ["Exercice"] = cloture is { } cl ? FormeLigne.Date(cl) : null, ["Cabinet"] = libelleCabinet, ["TypeClassement"] = c.Saisie.TypeClassement,
                ["Decision"] = c.Type.Valeur, ["DatePrevue"] = FormeLigne.Date(c.Saisie.DatePrevue), ["Evenements"] = string.Join(", ", evenements),
                ["Relance"] = $"{typeRelance} n° {relances} (diligence {idDiligence}, état relance {etatRelance})",
                ["Ordonnance"] = ordonnance ?? "aucune : pas de paramètre d'édition", ["Editions"] = editionsDeposees.ToString(CultureInfo.InvariantCulture), ["Arrivee"] = arrivee,
                ["Facture"] = compteRendu ?? "aucun article pour l'événement de la décision", ["MotsDirecteurs"] = mots,
            });
        return (new Enjointe(idInstance, role, repertoire, ordonnance, [trace, .. tracesFacture, .. (traceCabinet is null ? Array.Empty<TraceGeste>() : [traceCabinet])], numeroFacture, compteRendu), null);
    }

    /// <summary>Le message de l'ecran : « Traitements effectues » (PROC_ISURV.cs:675), les roles, l'ordonnance, la facture de chaque
    /// injonction, l'avertissement du cabinet.</summary>
    /// <summary>Le message du geste d'injonction (les deux natures) : ce qui est fait, ordonnance, facture. Le recapitulatif, rendu au poste par
    /// l'ecrivain (EcrivainInjonctionsComptesAnnuels.FichierRecapitulatif, EcrivainInjonctionsBeneficiaires), s'ajoute dans son message.</summary>
    // fix-ok: lot 18 (04/12/2026), cause mesuree : ce message ajoutait a tout geste SDBE une mention de recapitulatif non rendu (l'ancien
    // parametre recapitulatif=false, EcrivainInjonctionsBeneficiaires.cs) ; le recapitulatif, que RIG v2 edite pour les
    // deux natures (PROC_ISURV.cs:837-893, _EditionRecapitulativeInjonction), n'etait rendu que pour SDCA. Le parametre est retire.
    internal static string Message(IReadOnlyCollection<Enjointe> faites, int dossiers, Saisie saisie)
    {
        var ordonnances = faites.Where(f => f.Ordonnance is not null).Select(f => f.Ordonnance!).Distinct().ToArray();
        var n = faites.Count;
        return FormeLigne.Joindre(
                   $"Traitements effectués : {n} injonction{(n > 1 ? "s" : "")} pour {dossiers} dossier{(dossiers > 1 ? "s" : "")}, " +
                   $"rôle{(n > 1 ? "s" : "")} {string.Join(", ", faites.Select(f => f.Role))}",
                   saisie.LibelleCabinet,
                   ordonnances.Length == 0 ? "aucune ordonnance, pas de paramètre d'édition pour ce type de décision dans la base du greffe"
                                           : $"ordonnance « {string.Join(" », « ", ordonnances)} » en file d'édition",
                   faites.Any(f => f.Facture is not null) ? "facture : " + string.Join(" ; ", faites.Where(f => f.Facture is not null).Select(f => $"{f.Role} {f.Facture}")) : null,
                   saisie.Avertissement) + ".";
    }
}
