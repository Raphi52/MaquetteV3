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
///     OPE_DECISION_JUDICIAIRE.cs:36-43). La « Date limite pour deposer » n'est montree que si le reglage DelaiInjonction du groupe
///     vaut DTLIMIT (DoInitZoneSaisie, :29-33) ; il vaut CLASSI dans RIG_DEV : non offerte.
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
///   - v2.AFFAIRE et v2.DEMANDE : la demande « OPE » de l'instance (InfosInstanceGeneree.cs:34-37 ; CreationV2.CreerDemandeAsync),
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
///   - v2.EVENEMENT_PROCEDURE : l'evenement du type de decision, survenu a la date prevue, et ceux de creation du code affaire,
///     survenus du jour (PrepaEveDeProcedureLieALaDecision / ...AuCodeAffaire, :389-404 ; EvenementsProcedureV2.SurvenuAsync, sans futur) ;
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
///     RIG_DEV DCAINJF -> 16-TDCAINJF et sa composition), TARIFES (sans facture : ORDOSIGN ou le depot qui regularise la facturent) pour le
///     client des parties (Client.CreateClientInstance : le dossier defendeur a l'adresse de son siege) -- FacturationV2.FacturerInstanceAsync ;
///   - LES MOTS DIRECTEURS de l'instance (_AfterSauve, :725-731 : Instance.GenererMotDirecteur) -- MotsDirecteursV2.GenererAsync.
/// Le recapitulatif des injonctions est rendu au poste pour SDCA (EcrivainInjonctionsComptesAnnuels, lot 5) et pour SDBE
/// (EcrivainInjonctionsBeneficiaires, lot 18 du plan-0b5d53ce) : le meme RTF, cinq colonnes pour SDBE (sans la date de cloture).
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
///     reprend pas refuse le geste en la nommant (EditionsEvenementV2.cs, en tete), rien en silence ;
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
    // nommes comme manques dans l'en-tete de ce fichier (lignes 71-81 avant ce passage : editions du code affaire, destinataires et LOT de
    // l'ordonnance, nom du defendeur avec sa forme juridique, adresse du referent, ligne du rapport general, creation du cabinet), lus
    // dans PROC_ISURV.cs:287-473 et :577-655 ; chacun est ecrit ici depuis cette source, prouve au banc PROC_DCA_INJ.gestes. Les destinataires
    // et le LOT de l'ordonnance, ecrits d'apres le code au passage precedent, sont retires : RIG_DEV n'en porte aucun (mesure au site d'ecriture).
    // Les Parametres des descripteurs PROC_DCA_INJ et PROC_DBE_INJ (Pont/EcransGeneres/Surveiller.cs), au mot pres.
    internal const string ParametreDateCabinet = "Date du cabinet", ParametreCabinet = "Cabinet", ParametreHeure = "Heure d'appel",
                          ParametreClassement = "Type de classement", ParametreJuge = "Juge", ParametreGreffier = "Greffier",
                          ParametreDatePrevue = "Date prévue", ParametreTypeCabinet = "Type du cabinet à créer";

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
                                  DateTime DatePrevue, string? Avertissement, CabinetACreer? Creation = null);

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
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.NATURE_DILIGENCE_PARAM')", ct) is DBNull or null)
            return (null, IssueGeste.Refuser("Les réglages des injonctions (table NATURE_DILIGENCE_PARAM) sont absents de la base du greffe : rien n'est enjoint."));
        var valeurs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await geste.LireAsync("""
            SELECT NADIP_CODE_PARAM, NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM
            WHERE NADIP_NATURE_DILIGENCE = @nature AND NADIP_CODE_PROCESSUS = 'ISURV' AND NADIP_NUM_ORDRE IS NULL AND NADIP_TYPE_PARAM = 'CritereMetier'
            ORDER BY NADIP_ID_NADIP
            """, ct, new SqlParameter("@nature", nature)))
            while (await r.ReadAsync(ct)) valeurs.TryAdd(FormeLigne.Texte(r, "NADIP_CODE_PARAM"), FormeLigne.Texte(r, "NADIP_VALEUR_PARAM"));
        var reglages = new Reglages(valeurs);
        var manquants = new[] { "CodeAffaire", "NatureAffaire", "ActeSaisine", "TypeDecision", "DesignationDemandeur", "CiviliteDemandeur" }
            .Where(c => reglages[c] is null).ToArray();
        if (manquants.Length > 0)
            return (null, IssueGeste.Refuser($"Réglage{(manquants.Length > 1 ? "s" : "")} des injonctions {nature} absent{(manquants.Length > 1 ? "s" : "")} de la base du greffe " +
                          $"({string.Join(", ", manquants)}, processus ISURV) : rien n'est enjoint."));

        var (saisie, refusSaisie) = await SaisieAsync(geste, ct);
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
    private static async Task<(Saisie? Saisie, ChampEnErreur[]? Refus)> SaisieAsync(GesteEnCours geste, CancellationToken ct)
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
        await using (var r = await geste.LireAsync("SELECT AUDNC_ID_JUG, AUDNC_ID_GRASS, AUDNC_TYPE_CLASSEMENT_ADMIS FROM v2.AUDIENCE_CABINET WHERE AUDNC_ID_ADNC = @id",
                         ct, new SqlParameter("@id", idCabinet)))
            if (await r.ReadAsync(ct))
            {
                jugeCabinet = r["AUDNC_ID_JUG"] is DBNull ? null : Convert.ToInt32(r["AUDNC_ID_JUG"], CultureInfo.InvariantCulture);
                greffierCabinet = r["AUDNC_ID_GRASS"] is DBNull ? null : Convert.ToInt32(r["AUDNC_ID_GRASS"], CultureInfo.InvariantCulture);
                admis = FormeLigne.Texte(r, "AUDNC_TYPE_CLASSEMENT_ADMIS");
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
            greffier = await PersonneAsync(geste, "v2.GREFFIER_ASSERMENTE", "GRASS_ID_GRASS", "GRASS_ABREGE", "GRASS_ACTIF", abregeGreffier, ct);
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

        var avertissement = dateCabinet < jour.AddMonths(1) ? "Attention, vous avez choisit un cabinet à moins de 1 mois de la date du jour" : null;
        if (idCabinet != 0) return (new Saisie(idCabinet, libelle, heure, classement, juge.Value, greffier.Value, datePrevue, avertissement), null);

        // Le cabinet a creer : les controles de la creation de PROC_CABINET (EcrivainCabinets.cs, en tete), rien n'est ecrit ici.
        bool? codeExige;
        await using (var r = await geste.LireAsync("SELECT R_TYPEAUDCAB_PARAMETRAGE_CABINET FROM v2.TYPE_AUD_CAB WHERE R_TYPEAUDCAB_VALEUR = @t", ct,
                         new SqlParameter("@t", typeACreer!)))
            codeExige = await r.ReadAsync(ct) ? !r.IsDBNull(0) && r.GetBoolean(0) : null;
        if (codeExige is null) return Rouge($"« {ParametreTypeCabinet} » : « {typeACreer} » n'est pas un type de cabinet de la liste.", ParametreTypeCabinet);
        if (codeExige == true && chambre is null)
            return Rouge($"« {ParametreCabinet} » est obligatoire pour créer un cabinet de type {typeACreer} (RIG v2 l'exige pour ce type).", ParametreCabinet);
        if (chambre is not null)
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.CODE_CABINET WHERE R_CODECABINE_VALEUR = @c", ct, new SqlParameter("@c", chambre)))
                if (await r.ReadAsync(ct) && r.GetInt32(0) == 0)
                    return Rouge($"« {ParametreCabinet} » : « {chambre} » n'est pas un code cabinet de la liste.", ParametreCabinet);
        if (heure is null) return Rouge(CreationV2.Obligatoire(ParametreHeure) + " C'est l'heure du cabinet à créer.", ParametreHeure);
        if (!System.Text.RegularExpressions.Regex.IsMatch(heure, @"^([01]\d|2[0-3]):[0-5]\d$"))
            return Rouge($"« {ParametreHeure} » : une heure HH:MM ({heure}).", ParametreHeure);
        return (new Saisie(0, $"cabinet {typeACreer} du {FormeLigne.Date(dateCabinet)} à {heure} (créé)", heure, classement, juge.Value, greffier.Value,
                           datePrevue, avertissement, new CabinetACreer(typeACreer!, chambre, dateCabinet, heure, juge.Value, greffier.Value)), null);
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
            SELECT TOP (1) AUDNC_ID_ADNC FROM v2.AUDIENCE_CABINET
            WHERE AUDNC_AUDIENCE = 0 AND ISNULL(AUDNC_CODE_CABINET, '') = @code AND AUDNC_DATE = @date AND AUDNC_HEURE = @heure AND AUDNC_ID_JUG = @juge
            ORDER BY AUDNC_ID_ADNC
            """, ct, new SqlParameter("@code", cr.Code ?? ""), new SqlParameter("@date", cr.Date), new SqlParameter("@heure", cr.Heure),
            new SqlParameter("@juge", cr.Juge)))
            if (await r.ReadAsync(ct)) id = r.GetInt32(0);
        TraceGeste? trace = null;
        if (id is null)
        {
            id = await geste.InsererAsync("v2.AUDIENCE_CABINET", "AUDNC_ID_ADNC", new Dictionary<string, object?>
            {
                ["AUDNC_AUDIENCE"] = false, ["AUDNC_TYPE_AUD_CAB"] = cr.Type, ["AUDNC_CODE_CABINET"] = cr.Code, ["AUDNC_DATE"] = cr.Date,
                ["AUDNC_HEURE"] = cr.Heure, ["AUDNC_ID_JUG"] = cr.Juge, ["AUDNC_ID_GRASS"] = cr.Greffier, ["AUDNC_NOMBRE_APPELS"] = (short)0,
                ["AUDNC_NUM_APPEL_ATTRIB"] = false, ["AUDNC_PUBLIQUE"] = true, ["AUDNC_ETAT_AUDIENCE"] = "1", ["AUDNC_ETAT_CABINET"] = "1",
                ["AUDNC_TOP_DIFFUSION"] = false, ["AUDNC_NON_DISPONIBLE_WEB"] = false,
            }, ct);
            var texte = id.Value.ToString(CultureInfo.InvariantCulture);
            trace = new TraceGeste("reglage", $"le cabinet du {FormeLigne.Date(cr.Date)} à {cr.Heure}", texte, "a cree", null, cr);
        }
        string libelle;
        await using (var r = await geste.LireAsync($$"""
            SELECT {{AudiencesV2.Libelle}} AS Libelle FROM v2.AUDIENCE_CABINET AS a {{AudiencesV2.Jointures}} WHERE a.AUDNC_ID_ADNC = @id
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
    internal static async Task<(Dossier? Dossier, string? Refus)> DossierAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        Dossier? d = null;
        await using (var r = await geste.LireAsync("""
            SELECT s.Id, s.NumeroGestion, s.Siren, s.TypeRcs, s.IdEntreprise, e.Civilite, e.Denomination, e.Patronyme, e.Prenom, e.NomUsage,
                   e.FormeJuridique, e.DateNaissance
            FROM rec.DossierRcs AS s LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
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
                    r["IdEntreprise"] is DBNull ? null : Convert.ToInt32(r["IdEntreprise"], CultureInfo.InvariantCulture), null, null);
            }
        if (d is null) return (null, $"Dossier introuvable dans la base du greffe ({idDossier}).");

        // Partie.CreatePartie(numOrdre, DossierRCS) (Partie.cs:453-487) et GenererNomPartie (:1196-1222) : l'inscrit PM (denomination d'usage,
        // forme juridique), s'il est dans la base. Pas d'inscrit PP : la recherche SDCA / SDBE ne retient que des personnes morales de type 1
        // (inscrit PM, B1 / C1 / D1 : LecteurRelancesComptesAnnuels.ExerciceRechercheSql, LecteurRelancesBeneficiaires), PROC_DCA_INJ.gestes bloc 9.
        if (d.PersonneMorale)
        {
            var col = await RelancesRsurv.ColonnesAsync(geste, "v2.INSCRIT_PM", ct);
            string C(string c) => col.Contains(c) ? c : $"CAST(NULL AS varchar(10)) AS {c}";
            if (col.Contains("INSPM_ID_DSRCS"))
                await using (var r = await geste.LireAsync($"""
                    SELECT TOP (1) {C("INSPM_DENOMINATION_USAGE")}, {C("INSPM_FORME_JURIDIQUE_UTI")} FROM v2.INSCRIT_PM WHERE INSPM_ID_DSRCS = @id
                    ORDER BY {(col.Contains("INSPM_ID_INSPM") ? "INSPM_ID_INSPM" : "INSPM_ID_DSRCS")}
                    """, ct, new SqlParameter("@id", idDossier)))
                    if (await r.ReadAsync(ct))
                        d = d with
                        {
                            NomPartie = FormeLigne.Texte(r, "INSPM_DENOMINATION_USAGE") is { Length: > 0 } den ? den : null,
                            FormeJuridique = FormeLigne.Texte(r, "INSPM_FORME_JURIDIQUE_UTI") is { Length: > 0 } f ? f : d.FormeJuridique,
                        };
            d = d with { NomPartie = await CreationV2.NomAvecFormeJuridiqueAsync(geste, d.NomPartie ?? d.Designation, d.FormeJuridique, majuscule: false, ct) };
        }
        // L'adresse : celle de l'etablissement referent, pour tout dossier (DossierRCS.cs:874-950).
        d = d with { IdAdresse = await DestinataireDossierV2.AdresseReferentAsync(geste, idDossier, ct) };

        Intervenant? intervenant = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) dg.DRGNT_NUM_SIREN, dg.DRGNT_ID_ADRBS, pp.DRGPP_ID_DRGPP, pp.DRGPP_CIVILITE, pp.DRGPP_NOM_USAGE, pp.DRGPP_PATRONYME,
                   pp.DRGPP_PRENOM_USAGE, pp.DRGPP_PRENOMS_ETAT_CIVIL, pp.DRGPP_DATE_NAISSANCE, pp.DRGPP_LIEU_NAISSANCE, pp.DRGPP_DEPARTEMENT_NAISS,
                   pp.DRGPP_ARROND_NAISSANCE, pp.DRGPP_PAYS, pm.DRGPM_DENOMINATION_USAGE, pm.DRGPM_DENOMINATION_STATUT
            FROM v2.DIRIGEANT AS dg
            JOIN v2.FONCTION_DIRIGEANT AS f ON f.R_FONCTIONDI_VALEUR = dg.DRGNT_FONCTION_DIRIGEANT AND f.R_FONCTIONDI_REP_LEGAL = 1
            LEFT JOIN v2.DIRIGEANT_PP AS pp ON pp.DRGPP_ID_DRGNT = dg.DRGNT_ID_DRGNT
            LEFT JOIN v2.DIRIGEANT_PM AS pm ON pm.DRGPM_ID_DRGNT = dg.DRGNT_ID_DRGNT
            WHERE dg.DRGNT_ID_DSRCS = @id AND dg.DRGNT_SUPPRIME = 0
            ORDER BY dg.DRGNT_NUM_ORDRE, dg.DRGNT_ID_DRGNT
            """, ct, new SqlParameter("@id", idDossier)))
            if (await r.ReadAsync(ct))
            {
                string? Opt(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
                var pp = r["DRGPP_ID_DRGPP"] is not DBNull;
                // DesignationShortSansCivilite (Dirigeant.cs:159) : nom d'usage (sinon patronyme) et prenom d'usage (sinon prenoms) d'une
                // personne physique ; la denomination d'une personne morale (DRGPM_DENOMINATION_USAGE, sinon celle des statuts).
                var nom = pp ? $"{Opt("DRGPP_NOM_USAGE") ?? Opt("DRGPP_PATRONYME")} {Opt("DRGPP_PRENOM_USAGE") ?? Opt("DRGPP_PRENOMS_ETAT_CIVIL")}".Trim()
                             : Opt("DRGPM_DENOMINATION_USAGE") ?? Opt("DRGPM_DENOMINATION_STATUT") ?? "";
                intervenant = new Intervenant(nom, pp ? Opt("DRGPP_CIVILITE") ?? "" : "PM", Opt("DRGNT_NUM_SIREN"),
                    pp ? FormeLigne.DateDe(r, "DRGPP_DATE_NAISSANCE") : null, pp ? Opt("DRGPP_LIEU_NAISSANCE") : null,
                    pp ? Opt("DRGPP_DEPARTEMENT_NAISS") : null, pp ? Opt("DRGPP_ARROND_NAISSANCE") : null, pp ? Opt("DRGPP_PAYS") : null,
                    r["DRGNT_ID_ADRBS"] is DBNull ? null : Convert.ToInt32(r["DRGNT_ID_ADRBS"], CultureInfo.InvariantCulture));
            }
        if (intervenant is null)
            return (null, $"{d.Nom} : aucun dirigeant représentant légal en fonction ; RIG v2 ne peut pas créer l'intervenant de l'injonction (rien n'est enjoint).");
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
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_DSRCS = @dossier, DMND_ID_DMND_MERE = @lot, DMND_DATE_VALIDATION = @maintenant WHERE DMND_ID_DMND = @id", ct,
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
        var parties = new (string Qualif, Dictionary<string, object?> Valeurs)[]
        {
            ("D", new() { ["PRT_DESIGNATION"] = demandeur, ["PRT_NOM"] = demandeur, ["PRT_CIVILITE"] = Couper(reglages["CiviliteDemandeur"], 7) }),
            ("F", new()
            {
                ["PRT_MODE_PRESENTATION"] = "A", ["PRT_DESIGNATION"] = d.Defendeur, ["PRT_NOM"] = d.Defendeur, ["PRT_SIREN"] = d.Siren,
                ["PRT_CIVILITE"] = Couper(d.Civilite, 7), ["PRT_FORME_JURIDIQUE_UTI"] = d.FormeJuridique, ["PRT_DATE_NAISSANCE"] = d.DateNaissance,
                ["PRT_ID_DSRCS"] = d.Id, ["PRT_ID_RPRTR"] = d.IdEntreprise, ["PRT_ID_ADRBS"] = d.IdAdresse,
            }),
            ("I", new()
            {
                ["PRT_DESIGNATION"] = d.Intervenant!.Nom, ["PRT_NOM"] = d.Intervenant.Nom, ["PRT_CIVILITE"] = Couper(d.Intervenant.Civilite, 7),
                ["PRT_SIREN"] = d.Intervenant.Siren, ["PRT_DATE_NAISSANCE"] = d.Intervenant.DateNaissance,
                ["PRT_LIEU_NAISSANCE"] = Couper(d.Intervenant.Lieu, 50), ["PRT_DEPARTEMENT_NAISS"] = Couper(d.Intervenant.Departement, 3),
                ["PRT_ARROND_NAISSANCE"] = Couper(d.Intervenant.Arrondissement, 2), ["PRT_PAYS"] = Couper(d.Intervenant.Pays, 3),
                ["PRT_ID_ADRBS"] = d.Intervenant.IdAdresse,
            }),
        };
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

        // Le chef de demande.
        if (reglages["CodeChef"] is { } codeChef)
        {
            var texte = cloture is { } dc ? FormeLigne.Date(dc)
                : await RelancesRsurv.Scalaire(geste, "SELECT R_CODECHEF_TEXTE_DEMANDE FROM v2.CODE_CHEF WHERE R_CODECHEF_VALEUR = @c", ct,
                                               new SqlParameter("@c", codeChef)) as string;
            await geste.InsererAsync("v2.CHEF_DEMANDE", "CHFDM_ID_CHFDM", new Dictionary<string, object?>
            {
                ["CHFDM_ID_INSTN"] = idInstance, ["CHFDM_NUM_ORDRE"] = (short)1, ["CHFDM_CODE_CHEF"] = codeChef, ["CHFDM_TEXTE_LIBRE"] = texte,
            }, ct);
        }

        // Le cabinet (cree a la premiere injonction s'il est a creer), l'appel au cabinet, puis son heure.
        var (idCabinet, libelleCabinet, traceCabinet) = await CabinetAsync(geste, c.Saisie, ct);
        var appel = await EcrivainRetourAudience.InsererAppelAsync(geste, idInstance, role, 1, idCabinet, null, c.Saisie.TypeClassement,
                                                                   libelleCabinet, ct);
        if (c.Saisie.Heure is { } heure)
            await geste.EcrireAsync("UPDATE v2.APPEL_AFFAIRE SET APPAF_HEURE_APPEL = @h WHERE APPAF_ID_APPAF = @id", ct,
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

        // Les evenements : celui de la decision (date prevue), ceux de creation du code affaire (du jour) qui existent dans CODE_EVE_PRO.
        var evenements = new List<string>();
        if (c.Type.CodeEvePro is { } eveDecision)
        {
            await EvenementsProcedureV2.SurvenuAsync(geste, idInstance, eveDecision, c.Saisie.DatePrevue, avecFutur: false, ct);
            evenements.Add(eveDecision);
        }
        var evenementsCodeAffaire = new List<EditionsEvenementV2.Evenement>();
        foreach (var eve in (c.EvenementsCreation ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct, new SqlParameter("@c", eve)) is int n && n > 0)
            {
                evenementsCodeAffaire.Add((await EvenementsProcedureV2.SurvenuAsync(geste, idInstance, eve, jour, avecFutur: false, ct)).Evenements[0]);
                evenements.Add(eve);
            }

        // La relance d'injonction sur la diligence, et ses parametres.
        var idParametre = await geste.InsererAsync("v2.DILIGENCE_RCS_PARAMETRE", "DLGPA_ID_DLGPA", new Dictionary<string, object?>
        {
            ["DLGPA_EDITIONS_DIFFEREES"] = reglages["ForcerDiffere"] == "1", ["DLGPA_NON_DISTRIBUE"] = reglages["ApresAvise"],
            ["DLGPA_ASTREINTE"] = reglages["Astreinte"] == "1", ["DLGPA_TAUX_ASTREINTE"] = 0d, ["DLGPA_NPAI"] = reglages["TraitementNpai"],
            ["DLGPA_RETRAIT_ROLE"] = reglages["ModaliteRetraitRole"], ["DLGPA_RETRAIT_ROLE_MENTION_NPAI"] = reglages["RetraitRoleMentionNPAI"],
            ["DLGPA_RETRAIT_ROLE_MENTION_DEPOT"] = reglages["RetraitRoleMentionDepot"], ["DLGPA_RETRAIT_ROLE_ORDO_NPAI"] = reglages["RetraitRoleOrdoNPAI"],
            ["DLGPA_RETRAIT_ROLE_ORDO_DEPOT"] = reglages["RetraitRoleOrdoDepot"], ["DLGPA_TARIFER"] = reglages["ModeFactu"] == "T",
        }, ct);
        var relances = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.RELANCE_RCS WHERE RLCRC_ID_DLGRC = @g", ct,
                                                                     new SqlParameter("@g", idDiligence)), CultureInfo.InvariantCulture) + 1;
        var typeRelance = c.Nature switch { "SDBE" => "IDBE", "SDCA" => "IDCA", _ => "I" + c.Nature };
        await geste.InsererAsync("v2.RELANCE_RCS", "RLCRC_ID_RLCRC", new Dictionary<string, object?>
        {
            ["RLCRC_ID_DLGRC"] = idDiligence, ["RLCRC_NUM_ORDRE"] = (short)relances, ["RLCRC_AUTEUR"] = "4", ["RLCRC_INTERVENANT"] = "1",
            ["RLCRC_DATE_RELANCE"] = jour, ["RLCRC_TYPE_RELANCE"] = typeRelance, ["RLCRC_ID_INSTN"] = idInstance,
        }, ct);
        var etatRelance = (relances * 2).ToString(CultureInfo.InvariantCulture);
        await geste.EcrireAsync("UPDATE v2.DILIGENCE_RCS SET DLGRC_ID_DLGPA = @p, DLGRC_ETAT_RELANCE = @etat WHERE DLGRC_ID_DLGRC = @g", ct,
            new SqlParameter("@p", idParametre), new SqlParameter("@etat", etatRelance), new SqlParameter("@g", idDiligence));
        if (idExercice is { } x)
            await geste.EcrireAsync("UPDATE v2.EXERCICE SET EXRCC_ETAT_DCA = @etat WHERE EXRCC_ID_EXRCC = @x", ct,
                new SqlParameter("@etat", etatRelance + etatRelance), new SqlParameter("@x", x));

        // La demande : son nom (le nom courant de l'instance), son indicatif, ses numeros, son lien a l'instance.
        await CreationV2.RattacherAsync(geste, demande, nomCourant, role, $"{role} {repertoire}".Trim(), VerrouDemandeV2.SequenceurInstance,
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
                edition.LibelleSource = await RelancesRsurv.Scalaire(geste, "SELECT ENTT_LIBELLE FROM v2.ENTITE WHERE ENTT_CODE_ENTITE = 'DECI_JUDICIAIRE'", ct)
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
                var calcul = await EditionsEvenementV2.CalculerAsync(geste, inst, eve, "l'injonction", ct);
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
        // celle de la saisine, au tarif) ; le client des parties (Client.CreateClientInstance, :531-533) ; TARIFEE (premier argument « true »,
        // :546). Le commentaire du premier article : le role puis le nom courant, SANS espace (Instance.CommentaireFacturation, Instance.cs:
        // 380-388, l'instance pas encore sauvee : INSTN_NUM_ROLE + GetNomCourantInstance ; mesure dans RIG_DEV, demande D2534301518 :
        // « 2025OP08051Le PRESIDENT DU TRIBUNAL DE COMMERCE DE GRENOBLE # ... »).
        await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        var numeroFacture = "";
        string? compteRendu = null;
        var tracesFacture = new List<TraceGeste>();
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
                    var (facture, idClientCree, motif) = await FacturationV2.FacturerInstanceAsync(geste, true, demande.IdAffaire,
                        new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), articles, client, jour, role, role + nomCourant, ct);
                    if (facture is null) (numeroFacture, compteRendu) = (" : Erreur Facturation", $"facture non créée : {motif}");
                    else
                    {
                        (numeroFacture, compteRendu) = ("Tarifé", facture.Message());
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
                   saisie.Avertissement)
               + ".";
    }

    // fix-ok: correctif mesure (lot 18 du plan-0b5d53ce, 04/12/2026) -- cause : le banc (PROC_DBE_INJ.gestes, bloc 14, sortie rouge du 04/12/2026)
    // lisait « le fichier rendu aucun » ; Message annoncait pour SDBE que le récapitulatif n'etait pas rendu (avant ce passage).
    /// <summary>Les colonnes du recapitulatif des injonctions SDCA (PROC_ISURV.cs:853-870) : « Numéro d'instance », « Numéro de gestion »,
    /// « Numéro de Siren », « Désignation », la date de cloture des exercices, « Numéro facture ».</summary>
    internal static readonly string[] ColonnesRecapitulatifSdca =
        ["Numéro d'instance", "Numéro de gestion", "Numéro de Siren", "Désignation", "Date clôture exercice(s)", "Numéro facture"];

    /// <summary>Les colonnes du recapitulatif des injonctions SDBE : celles de SDCA sans la date de cloture (PROC_ISURV.cs:862-866, « hasSdca »).</summary>
    internal static readonly string[] ColonnesRecapitulatifSdbe =
        ["Numéro d'instance", "Numéro de gestion", "Numéro de Siren", "Désignation", "Numéro facture"];

    /// <summary>Le recapitulatif des injonctions du <paramref name="jour"/> en RTF, le document que RIG v2 range dans le repertoire commun du greffe
    /// (PROC_ISURV.cs:837-908) : page en paysage, titre gras souligne centre en-tete, puis le tableau (en-tete gras centre, une ligne par
    /// injonction). <paramref name="colonnes"/> : celles de SDCA ou de SDBE ; les colonnes se partagent la largeur d'une page (15 600 twips).</summary>
    internal static string Recapitulatif(DateTime jour, IReadOnlyList<string> colonnes, IReadOnlyList<string[]> lignes)
    {
        static string Rtf(string texte)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var c in texte)
                sb.Append(c switch
                {
                    '\\' => @"\\", '{' => @"\{", '}' => @"\}",
                    _ when c > 126 => $@"\u{(short)c}?",
                    _ => c.ToString(),
                });
            return sb.ToString();
        }
        var largeur = 15600 / colonnes.Count;
        string Ligne(IEnumerable<string> cellules, bool entete)
        {
            var sb = new System.Text.StringBuilder(@"\trowd\trgaph70");
            for (var i = 1; i <= colonnes.Count; i++)
                sb.Append($@"\clbrdrt\brdrs\clbrdrl\brdrs\clbrdrb\brdrs\clbrdrr\brdrs\cellx{i * largeur}");
            foreach (var cellule in cellules)
                sb.Append(entete ? $@"\pard\intbl\qc\b {Rtf(cellule)}\b0\cell" : $@"\pard\intbl {Rtf(cellule)}\cell");
            return sb.Append(@"\row").ToString();
        }
        var rtf = new System.Text.StringBuilder(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}}\paperw16838\paperh11906\landscape\margl720\margr720\fs20");
        rtf.Append($@"{{\header\pard\qc\b\ul {Rtf($"RECAPITULATIF DES INJONCTIONS DU {FormeLigne.Date(jour)}")}\ul0\b0\par}}");
        rtf.Append(@"\pard\par\par\par");
        rtf.Append(Ligne(colonnes, entete: true));
        foreach (var l in lignes) rtf.Append(Ligne(l, entete: false));
        return rtf.Append(@"\pard\par}").ToString();
    }
}
