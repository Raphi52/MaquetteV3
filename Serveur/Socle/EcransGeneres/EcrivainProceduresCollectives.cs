using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Procédure collective » (PROC_MPC) : ENREGISTRER, dans sa fiche, la modification d'une PC ou d'une prevention que RIG v2 fait
/// (modes MPC et MODPR). Mode d'emploi : EcrivainEcran.cs ; la fiche : LecteurProceduresCollectives.cs. Plan « RIG v3 100 %
/// fonctionnel », lot 3, 26/11/2026 ; la modification FACTUREE ou TARIFEE d'une PC (sa demande, sa facture ou sa tarification au
/// compte de la PC, son edition Facture) : lot 30 du plan-0b5d53ce, 07/12/2026.
///
/// SOURCE (ancien RIG) : PROC_MPC (modes MPC et MODPR). La PC se modifie dans OPE_PROCEDURE_COLLECTIVE
/// (Rig_Etape_Instance\PROCEDURE_COLLECTIVE\Saisie\ETP_PROCEDURE_COLLECTIVE), sauvee par ProcedureCollective.Sauve ; la
/// prevention dans OPE_PREVENTION (Rig_Etape_Instance\PREVENTION\Saisie), sauvee par Prevention.Sauve.
///
/// CE QUI SE MODIFIE ICI, ET POURQUOI CELA SEUL :
///   - PC : la date de cessation des paiements (ultDateCessationPaiement, OPE_PROCEDURE_COLLECTIVE.cs:202) ; LA DATE D'OUVERTURE ET LE FORFAIT
///     (lot 30, 07/12/2026) : la date d'ouverture relance le calcul du forfait (abonnement OPE_PROCEDURE_COLLECTIVE.cs:141-165, MAJForfait :693-733),
///     qui peut decocher « PC facturee au forfait », la recocher d'office, ou avertir (CalculerForfait) ; la case se lit et s'ecrit ici ;
///   - prevention : la date d'ouverture (ultDateOuverture, OPE_PREVENTION.cs:86) ; la date de cessation n'est pas un champ
///     d'OPE_PREVENTION (seulement d'OPE_PREVENTION_READONLY.cs:122) ;
///   - PC FACTUREE OU TARIFEE (hors forfait, reglage MPC_TYPE_FACTURATION_CLIENT_EN_COMPTE ou _DIVERS « F » ou « T ») : l'etape
///     Facturation de RIG v2 (ETP_FACTU_GESTCOM, PROC_MPC.cs:382-386, :474-503) : ses articles, son client (le compte de la PC),
///     et sa facture (mode « Facturer », reglage « F ») ou sa tarification sans facture (mode « Tarifer », reglage « T »).
///     Le mode est celui du reglage (OPE_FACTU_GESTCOM.cs:887-897), que l'agent peut changer dans « Mode de facturation ».
///
/// CONTROLES DE RIG v2, dans l'ordre, avant toute ecriture (un refus n'ecrit rien ; le champ fautif passe en rouge, IssueGeste.Champ) :
///   1. la PC ou la prevention existe (sinon « Procédure collective introuvable ») ;
///   2. elle n'est pas tenue par une autre demande : RIG v2 pose le verrou a la selection et n'entre pas en saisie sinon
///      (PROC_MPC.cs:141-151) ; le message est celui de RIG v2 (VerrouDemandeV2) ;
///   3. les saisies : la date, et l'etape Facturation pour une PC FACTUREE ou TARIFEE seulement. Une saisie que l'ecrivain ne lit pas
///      refuse le geste, son champ en rouge ; une facturation saisie sur une PC qui n'est pas facturee (au forfait, reglage « N »,
///      prevention : PROC_MPC.cs:482-503) refuse le geste au champ « Facturation » (ProcedureLue.PourquoiPasFacturee) ; un mode
///      autre que « Facturer » ou « Tarifer » refuse le geste au champ « Mode de facturation » ;
///   4. seul le champ ci-dessus se modifie sans facture recalculee (ProcedureLue.ChampModifiable), date lisible ou vide (le champ
///      n'est pas obligatoire) ;
///   5. DoVerifier de l'operation (erreurs bloquantes ; les avertissements de RIG v2 ne bloquent pas,
///      FrmRapportVerification.cs:117) : PC sans adresse -> « L'adresse de la PC n'est pas renseignée. Veuillez saisir au moins
///      un établissement avec une adresse. », sinon PC sans entreprise reconnue -> « L'entreprise de la PC n'a pas été reconnue. Veuillez
///      vérifier la saisie de l'entreprise ou veuillez contacter AMITEL. » (OPE_PROCEDURE_COLLECTIVE.cs:867-872) ;
///      prevention sans adresse, ou sans dossier RCS ni non-inscrit -> « L'adresse de la prévention n'est pas renseignée. Veuillez
///      saisir au moins un établissement avec une adresse. » (OPE_PREVENTION.cs:410-417) ;
///   6. une modification facturee ou tarifee sans article : « Aucun article facturé » (OPE_FACTURE_ARTICLES.cs:110), au champ
///      « Articles » ; sa facture ou sa tarification est preparee AVANT toute ecriture (FacturationV2.PreparerAsync, comme
///      DepotsPcV2.PreparerFactureAsync) : le client propose est le compte de la PC (PROC_MPC.cs:474-478), la date de reference
///      celle de la PC (DateReferenceFacturation) ; les parametres de son edition Facture (LOT2_FACTURE) sont lus avant toute ecriture.
///
/// CE QUI S'ECRIT :
///   - PC : la date ; et comme DoPreparerSauvegarde (OPE_PROCEDURE_COLLECTIVE.cs:1063-1070) puis
///     ProcedureCollective.Sauve (ProcedureCollective.cs:2959-2981) : registre des metiers vide si la PC n'y est pas inscrite,
///     juridiction exterieure vide si la PC n'est pas exterieure, etat PC recalcule (recupEtatPC, :3189-3229), type PC
///     recalcule (recupTypePC, :3236-3266), acte de saisine copie de la premiere instance de PC (type 08) s'il est vide
///     (MAJActeSaisine, :2915-2920), compteur de mises a jour + 1, date de mise a jour, etat info ramene a 1 ou 2 ;
///   - PC FACTUREE (mode « Facturer ») : la demande de code MPC validee sur la PC (DMND_CODE_PROSS « MPC », DOSSIER_DEMANDE sur le
///     sequenceur 2P, CreationV2.CreerDemandeAsync et RattacherAsync, comme DepotsPcV2.EcrireAsync), puis sa facture au compte de la PC
///     (FacturationV2.EcrireAsync : articles, facture, tiers payeur EcritureFactures.TiersPayeurPcAsync, encaissement, reçu s'il est
///     demandé), puis son edition Facture (EditionsRcsV2.EcrireAsync : LOT2_FACTURE, generee maintenant, au client facture, source PROC_COLL et PRCLL_NUMERO_SOURCE ;
///     OPE_FACTU_GESTCOM.cs:1441 et :1555-1575), imprimee d'office, ou selon GRPAR_EDIT_FACT_COMPTE_PC au compte d'un client en compte (:1537-1548,
///     ImpressionFactureAsync) ; le tableau des editions de la demande (EditionsV2.DuGesteAsync) ;
///     LES EDITIONS QUE RIG v2 POSE POUR UNE MODIFICATION FACTUREE (lu le 07/12/2026) : la facture (LOT2_FACTURE, ci-dessus) et le reçu de provision
///     (« recu_prov », source ENCAISSEMENT) de chaque encaissement dont « Éditer un reçu » est coché (OPE_FACTU_GESTCOM.cs:1413-1433 ; ici : FacturationV2,
///     section 3j de tests/EcransGeneresBaseCheck/Program.cs). Aucune autre : aucun CreateDemandeEdition dans Processus\PROC_MPC, et la facturation de RIG v2 ne
///     propose les frais de refus et de réclamation qu'au DCA (OPE_FACTU_GESTCOM.cs:338-342). Une modification TARIFEE n'a ni facture ni édition
///     (OPE_FACTU_GESTCOM.cs:1441). Les éditions de l'étape Courrier de réclamation et de l'étape Coffre-fort restent NON REPRIS (ci-dessous).
///   - PC TARIFEE (mode « Tarifer ») : la demande MPC validee, puis les articles tarifés sans numéro de facture
///     (FacturationV2.TarifierAsync, comme RIG v2 : Facture.isTarife, OPE_FACTURE_MODE.cs). Aucune facture, aucune édition
///     Facture : RIG v2 n'en génère qu'en mode Facturer (OPE_FACTU_GESTCOM.cs:1441) ;
///   - une modification non facturee ni tarifee n'a pas de demande : sa trace est au journal des gestes (decision du chef) ;
///   - prevention (v2.PREVENTION) : la date ; et comme Prevention.Sauve (Prevention.cs:2393-2402) : acte de procedure copie de
///     la premiere instance s'il est vide, compteur + 1, date de mise a jour ;
///   - LES MOTS DIRECTEURS de la PC ou de la prevention, que RIG v2 regenere a la validation de l'etape (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246,
///     ProcedureCollective.GenererMotDirecteur :5626-5768 ; OPE_PREVENTION.cs:523-529, Prevention.GenererMotDirecteur :2536-2694) :
///     MotsDirecteursPcV2.cs (la chaine completee, les dates reecrites -- une date vide s'ecrit NULL, comme sur RIG_DEV --, les dates
///     d'audience supprimees ; un enregistrement absent est cree). Lot 8 du plan-0b5d53ce, 04/12/2026.
///   - L'EVENEMENT SURVENU (EVENEMENT_PROCEDURE, son code et sa date, EcrireSurvenuAsync : son texte, l'evenement a venir que son code porte,
///     la renumerotation), son ANNONCE BODACC (BODACC, BDCCR_ID_EVNPR = l'evenement : EcrireAnnonceEvenementAsync), et ses EVENEMENTS A VENIR
///     (EcrireAVenirAsync), lot 30 du plan-0b5d53ce, 07/12/2026 ; sans demande, sans facture (un evenement n'a pas d'article ici) ;
///   - les NOTES (NOTE_PROCEDURE, NTPRC_ID_PRCLL ou NTPRC_ID_PREVE) : ajoutee au numero suivant, non diffusable ; modifiee ou supprimee par son n°
///     (PreparerNote, RenumeroterNotesAsync), lot 30 (NoteProcedure.Sauve, OPE_NOTE.cs) ;
///   - LES CHIFFRES ECONOMIQUES (ETP_CHIFFRES_PC, lot 30, 07/12/2026) : les chiffres de l'etape (20 chiffres et la devise) (libelles et types : OPE_CHIFFRES_PC.Designer.cs:114-298),
///     saisis dans la section « Chiffres économiques » de la fiche, ecrits dans v2.CHIFFRES_PC (CHFPC_ID_PRCLL, ou CHFPC_ID_PREVE pour une prevention) :
///     seules les colonnes qui changent s'ecrivent ; une ligne se CREE a la premiere saisie (la devise du greffe, les cases non saisies a faux), comme RIG v2
///     (ProcedureCollective.cs:3156 : chiffres enregistres seulement s'ils sont modifies). Un montant « 1250 » ou « 1250,5 » ; un entier « 12 » ;
///     une case « oui » ou vide. Un refus (entier ou montant illisible, hors limites) passe en rouge au champ et n'ecrit rien ;
///   - LES ORGANES (lot 30, 07/12/2026) : la grille « Organes » de ETP_ORGANES_PC, une ligne par organe (« FONCTION ABREGE », un ajout avec la mission
///     d'un administrateur, « ADJ ABREGE ASS »), une date « AAAA-MM-JJ » facultative en fin de ligne ; controlee par DepotsPcV2.OrganesAsync (comme
///     le depot), puis ecrite ligne par ligne (EcrireOrganeAsync) : FIN_MISSION = 1 et DATE_FIN pour une fin, une ligne en mission et DATE_DEBUT
///     pour un ajout (GERER_PC pour un mandataire, ETRE_JUGE_COMM pour un juge) ;
///   Trace : famille « affaire », « a modifie », avant et apres de la date (et de l'etat ou du type PC, et des mots directeurs, s'ils changent) ;
///   la demande et la facture (ou la tarification) s'ajoutent a la trace pour une PC facturee ou tarifee ; l'evenement et sa note ont leur trace « a cree ».
///
///   - PC : le NOMBRE D'ETABLISSEMENTS, recompte a la sauvegarde parce que l'etape « Etablissements de la procédure » de PROC_MPC
///     charge leur liste (PROC_MPC.cs:326-327 ; ProcedureCollective.cs:2971, ListeEtablissementsPC :945-951 : ceux qui ont un type
///     d'adresse) -- lot 8 du plan-0b5d53ce, 03/12/2026.
///
/// CE QUE RIG v2 N'ECRIT PAS PAR CETTE FICHE (lu dans la source, lot 8 du plan-0b5d53ce) : l'historique d'etat PC (PC_ETAT_HISTO,
/// ProcedureCollective.cs:2984-2998) n'est pose que si NouveauPCEtat l'est, ce que seul PROC_MPCS fait (OPE_PC_LIVAUD.cs, le suivi
/// d'audience) ; les mentions EDI et BDF d'OPE_PREVENTION (:530-568) suivent la suppression d'un evenement, que cette fiche ne fait pas.
/// LA MODIFICATION DATE ELLE-MEME ne pose aucune annonce BODACC (lu le 07/12/2026 : aucune occurrence de « BODACC » dans PROC_MPC, ni dans
/// ETP_FACTU_GESTCOM, ni dans OPE_PROCEDURE_COLLECTIVE.cs ni OPE_PREVENTION.cs). L'annonce se rattache a un evenement SURVENU dont le code
/// est « avec BODACC » (R_CODEEVEPRO_AVEC_BODACC, OPE_EVENEMENT.cs:579-589) : l'AJOUT d'un tel evenement, ici (CONTROLES 4 bis, ECRITURE, lot 30 du
/// 07/12/2026), pose l'annonce comme DepotsPcV2.AnnonceAsync et EcrireAnnonceEvenementAsync (PC non exterieure seulement). La colonne « BODACC »
/// de l'onglet des articles (ARTUT_MONTANT_BODACC, OPE_FACTURE_ARTICLES.cs:82-91, :200-202) est un debours lu sur l'article : elle reste vide ici.
///
/// NON REPRIS AU 07/12/2026 (nommes ; la modification complete d'une PC reste confiee au LOT 30 par le chef du plan-0b5d53ce, msg-bd8ea140 du
/// 04/12/2026 : CE LOT N'EST PAS FINI tant que cette liste n'est pas vide) :
///   - LES AUTRES CHAMPS DE L'ETAPE PC (ETP_PROCEDURE_COLLECTIVE en saisie, PROC_MPC.Designer.cs:58, PROC_MPC.cs:320) : solutions, cloture, juridiction,
///     registre des metiers, dates de sauvegarde, de retablissement et de sortie de crise, acte de saisine... ; NON REPRIS (famille a suivre) ;
///     la prevention : ETP_PREVENTION, :57, seule la date d'ouverture (reprise) ;
///   - LES ETABLISSEMENTS (ETP_ETABLISSEMENT_PC, PROC_MPC.Designer.cs:54), LES DIRIGEANTS (ETP_DIRIGEANTS_PC, :55) et LES ELEMENTS D'ACTIF
///     (ETP_ELEMENTS_ACTIFS, :52) : ni lus par la fiche ni modifiables ici (seul le nombre d'etablissements est recompte, PROC_MPC.cs:326-327) ;
///   - LA NOTIFICATION DEMATERIALISEE (ETP_NOTIF_JUD_INFO, :72, PROC_MPC.cs:375-380), LE COFFRE-FORT (ETP_COFFRE_FORT, :43) et LE COURRIER DE
///     RECLAMATION (ETP_COURRIER_RECLAMATION, :42) : non repris ;
///   - LES ORGANES (ETP_ORGANES_PC, PROC_MPC.Designer.cs:56) : REPRIS en partie (lot 30) : l'AJOUT d'un organe en mission (juge, mandataire,
///     administrateur avec sa mission) et la FIN DE MISSION, une date facultative par ligne (OPE_MANDATAIRE_PC.cs:212-218). NON REPRIS : la
///     CORRECTION d'un organe deja saisi (sa date de debut, sa mission, son mandataire) ;
///   - LES EVENEMENTS (EtapePcEvenementSurvenu/Futur, :48-49 ; prevention, :46-47) : REPRIS en partie (lot 30) : l'AJOUT d'un evenement SURVENU (son
///     code, sa date, son annonce BODACC si le code en porte une) et d'evenements A VENIR ; la fiche les liste. NON REPRIS : la MODIFICATION et la
///     SUPPRESSION d'un evenement, son depot (OPE_DEPOT.cs), sa publicite JAL (Mentions\OPE_PUBLICITE.cs), son casier judiciaire
///     (Mentions\OPE_CASIER_JUDICIAIRE.cs), et l'annonce d'un evenement de PREVENTION (la V3 ne la redige pas) ;
///   - LES NOTES de la PC ou de la prevention (ETP_NOTE_PC, :44) : REPRIS (lot 30, 07/12/2026) : l'AJOUT, la MODIFICATION et la SUPPRESSION par
///     leur n° (une note a la fois, comme l'instance ; les suivantes se renumerotent, OPE_NOTE.cs:108-150) et la liste des notes ;
///   - LA MODIFICATION D'UNE INSTANCE DE LA PC (PROC_MPC.cs:194-290) : instance (:68), demandeur, defendeur, intervenant (:65-67),
///     appels d'affaire (:62-64), decision (:61), evenements et note de l'instance (:45, :50-51) ;
///   - LA TARIFICATION EXISTANTE DU CLIENT : RIG v2 propose de reprendre les articles tarifes non factures du client (OPE_FACTU_GESTCOM.cs:1010-1024,
///     boite « Voulez-vous recuperer la tarification existante ») ; la V3 ne le propose pas ;
///   - LA LISTE « AUTRE CHIFFRE » des chiffres economiques (OPE_AUTRE_CHIFFRE, table AUTRE_CHIFFRE, colonnes ACHFF_ ; OPE_CHIFFRES_PC.cs:61-71) : NON REPRIS ;
///   - LA DEVISE (ComboDevise, CHFPC_MONNAIE) : REPRISE (lot 30, 07/12/2026) : saisie dans « Chiffres économiques », validee contre le referentiel
///     MONNAIE (ULT_COMBO_MONNAIE : SAISIE = R_MONNAIE_UTILISABLE_SAISIE) ; a la creation d'une ligne, la devise du greffe (v2.CODE_GREFFE.R_CODEGREFFE_MONNAIE,
///     ChiffresPc.Sauve, Outils\DLL\RigMetier\JUDICIAIRE\ChiffresPc.cs:235-238), sinon vide comme RIG v2 ;
///   - la demande MPC / MODPR non facturee elle-meme : une trace remplacee par le journal des gestes (decision du chef).
/// </summary>
internal sealed class EcrivainProceduresCollectives : IEcrivainEcran
{
    /// <summary>Le nom de l'ecran au journal des gestes (le titre du descripteur) : le lecteur le relit pour l'etat.</summary>
    internal const string NomEcran = "Procedure collective";

    /// <summary>Le code processus de la demande d'une modification facturee ou tarifee (DMND_CODE_PROSS ; la liste reconnait MPC et MODPR).</summary>
    internal const string CodeProcessus = "MPC";

    /// <summary>Les saisies de l'etape Facturation que la fiche porte : le mode, les clients, les articles, l'encaissement et le recu. Les
    /// autres saisies de RIG v2 de cette etape (« N° de titre », les frais de refus et de reclamation : ceux d'un dossier RCS ou d'un depot
    /// d'actes) passent en rouge (controle 3), jamais en silence.</summary>
    private static readonly string[] SaisiesFacturation =
    [
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampModeFacturation),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampClient), GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampExpedition),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampArticles), GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampMode),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampMontant), GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampBanque),
        GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampPayeur), GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampRecu),
    ];

    /// <summary>Les champs que RIG v2 ne modifie pas depuis la fiche : le numero de la PC, son instance liee, son mode. Un refus de l'un d'eux dit
    /// « ne se modifie pas » ; tout autre champ non repris dit qu'il reste à faire dans RIG v2 (une fausse interdiction serait un mensonge).</summary>
    private static readonly HashSet<string> ClesNonModifiables = new(StringComparer.Ordinal)
    {
        GesteEcran.Cle(SectionEntite, ChampNumero), GesteEcran.Cle(SectionEntite, ChampInstance), GesteEcran.Cle(SectionProcedure, ChampMode),
    };

    private static readonly string ClefModeFacturation = GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampModeFacturation);
    private static readonly string ClefArticles = GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampArticles);

    /// <summary>Les saisies de la section « Événements » (lot 30) : un évènement survenu (son code, sa date) et les évènements à venir.</summary>
    private static readonly string ClefCodeSurvenu = GesteEcran.Cle(SectionEvenements, ChampEvenementSurvenu);
    private static readonly string ClefDateSurvenu = GesteEcran.Cle(SectionEvenements, ChampDateEvenement);
    private static readonly string ClefAVenir = GesteEcran.Cle(SectionEvenements, ChampEvenementsAVenir);
    private static readonly string[] SaisiesEvenements = [ClefCodeSurvenu, ClefDateSurvenu, ClefAVenir];

    /// <summary>Les saisies de la section « Notes » (lot 30) : une note de la PC ou de la prevention, ajoutee a la suite de ses notes, ou
    /// modifiee / supprimee par son n° (une note a la fois, comme l'instance).</summary>
    private static readonly string ClefNumNote = GesteEcran.Cle(SectionNotes, ChampNumNote);
    private static readonly string ClefDateNote = GesteEcran.Cle(SectionNotes, ChampDateNote);
    private static readonly string ClefOrigineNote = GesteEcran.Cle(SectionNotes, ChampOrigineNote);
    private static readonly string ClefTexteNote = GesteEcran.Cle(SectionNotes, ChampTexteNote);
    private static readonly string ClefSupprimerNote = GesteEcran.Cle(SectionNotes, ChampSupprimerNote);
    private static readonly string[] SaisiesNotes = [ClefNumNote, ClefDateNote, ClefOrigineNote, ClefTexteNote, ClefSupprimerNote];

    /// <summary>Les saisies de la grille « Organes » (lot 30) : les organes ajoutés, et les fins de mission (une ligne par organe, sa date facultative).</summary>
    private static readonly string ClefOrganesAjoutes = GesteEcran.Cle(SectionOrganes, ChampOrganesAjoutes);
    private static readonly string ClefFinsMission = GesteEcran.Cle(SectionOrganes, ChampFinsMission);
    private static readonly string[] SaisiesOrganes = [ClefOrganesAjoutes, ClefFinsMission];

    /// <summary>La cellule « Établissement » de la section « Établissement et chiffres » : là où l'agent corrige l'adresse.</summary>
    private static readonly string ClefEtablissement = GesteEcran.Cle("Établissement et chiffres", "Établissement");

    /// <summary>Les saisies de la section « Chiffres économiques » (lot 30) : chacun des chiffres de l'étape ETP_CHIFFRES_PC, écrit dans v2.CHIFFRES_PC.</summary>
    private static readonly string[] SaisiesChiffres = [.. Chiffres.Select(c => GesteEcran.Cle(SectionChiffres, c.Libelle))];

    /// <summary>Le plus grand montant qu'une colonne money de SQL Server accepte (922 337 203 685 477,5807).</summary>
    private const decimal MontantMaximum = 922337203685477.5807m;

    public string Procedure => "PROC_MPC";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>Un refus qui met en rouge le champ « Section › Libelle » (GesteEcran.Cle) et son message.</summary>
    private static IssueGeste Rouge(string cle, string message)
        => cle.Split(" › ", 2) is [var section, var libelle]
            ? IssueGeste.Refuser(message, [IssueGeste.Champ(section, libelle, message)])
            : IssueGeste.Refuser(message);

    /// <summary>
    /// L'edition « Facture » de RIG v2 (OPE_FACTU_GESTCOM.cs:1441 : seulement en mode Facturer ; :1555-1575, GenererEditionFacture) :
    /// LOT2_FACTURE, generee maintenant (RIG_LOT_UN, d'ou « Immédiat »), au client facture, libelle source = le nom de la PC.
    /// Son impression : ImpressionFactureAsync (:1537-1548), lue sur le client facture et non sur le compte de la PC.
    /// </summary>
    private static EditionsRcsV2.EditionPrevue EditionFacture(int idDemande, ProcedureLue p, EditionsRcsV2.Destinataire? client, bool imprimer)
        => new("", "LOT2_FACTURE", idDemande, EditionsRcsV2.TypeEdition.Immediat, p.Nom, client)
        {
            // Sa source (GenererEditionFacture, OPE_FACTU_GESTCOM.cs:1555-1575) : l'entite PROC_COLL de la PC (ProcedureCollective.cs:228),
            // son numero source (PRCLL_NUMERO_SOURCE, ProcedureCollective.cs:230) et son libelle (PRCLL_NOM_AFFAIRE, NomDemande :539-544).
            // fix-ok: cause mesuree au banc du 07/12/2026 -- la source etait vide (SourceEdition(null, null)) : le controle source-PC de
            // Apres/PROC_MPC.gestes (bloc 16) tombait en ECHEC ; corrige a la source de RIG v2.
            Source = new EditionsRcsV2.SourceEdition("PROC_COLL", p.NumeroSource),
            Imprimer = imprimer,
        };

    /// <summary>L'impression d'office de l'edition Facture (OPE_FACTU_GESTCOM.cs:1537-1548), lue sur le client FACTURE (RIG v2 :
    /// PseudoClientSelected.ClientEnCompte, CLIEN_TYPE « C ») : un client divers est imprime d'office (:1548) ; au compte d'un client en
    /// compte, le parametre du greffe GRPAR_EDIT_FACT_COMPTE_PC decide, et absent il vaut faux (GreffeParametre null, :1537-1546).
    /// Le parametre se lit comme EcrivainOrdonnancesASigner (la reedition de facture, :2828-2849).</summary>
    private static async Task<bool> ImpressionFactureAsync(GesteEnCours geste, FacturationV2.ClientChoisi client, CancellationToken ct)
    {
        if (client.Type != "C") return true;
        return await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) CONVERT(nvarchar(20), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_EDIT_FACT_COMPTE_PC'", ct)
            is string v && v.Trim() is "1" or "True" or "true";
    }

    /// <summary>La note a ecrire : ajoutee (Cible null), modifiee (Cible), ou supprimee (Supprimer). Numero = son rang dans la liste.</summary>
    private sealed record NotePrevue(NoteProcedureLue? Cible, bool Supprimer, int Numero, DateTime? Date, string Origine, string Texte,
                                     IReadOnlyList<NoteProcedureLue> Toutes);

    /// <summary>La note saisie, controlee AVANT toute ecriture (un refus n'ecrit rien). Sans n°, une note s'ajoute a la suite (NoteProcedure.Sauve,
    /// NOTE_PROCEDURE.cs:120). Avec son n°, elle se modifie (seuls les champs saisis changent) ou se supprime (« Supprimer la note », OPE_NOTE.cs:138-150).
    /// Rien a ecrire : (null, null). Un n° inconnu, une date illisible ou une note vide passent en rouge.</summary>
    private static (NotePrevue? Prevue, IssueGeste? Refus) PreparerNote(GesteEnCours geste, ProcedureLue p, IReadOnlyList<NoteProcedureLue> notes)
    {
        var numero = (geste.Valeur(SectionNotes, ChampNumNote) ?? "").Trim();
        var supprimer = geste.Valeur(SectionNotes, ChampSupprimerNote) == FormeLigne.Case(true);
        NoteProcedureLue? cible = null;
        var rang = notes.Count + 1;
        if (numero.Length > 0)
        {
            if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > notes.Count)
                return (null, Rouge(ClefNumNote, $"« {ChampNumNote} » : {p.EnMots} n'a pas de note n° {numero}."));
            cible = notes[k - 1];
            rang = k;
        }
        else if (supprimer)
            return (null, Rouge(ClefNumNote, $"« {ChampNumNote} » : indiquez la note à supprimer."));
        if (supprimer) return (new(cible, true, rang, cible!.Date, cible.Origine, cible.Texte, notes), null);

        // La date saisie (vide : sans date) ; absente de la saisie, celle de la note modifiee. Illisible : en rouge.
        DateTime? date = cible?.Date;
        if (geste.Valeur(SectionNotes, ChampDateNote) is { } dateSaisie)
        {
            date = null;
            if (dateSaisie.Trim() is { Length: > 0 } t)
            {
                if (!DateTime.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue))
                    return (null, Rouge(ClefDateNote, $"« {ChampDateNote} » : date illisible ({t})."));
                date = lue;
            }
        }
        var origine = geste.Valeur(SectionNotes, ChampOrigineNote) is { } o ? o.Trim() : cible?.Origine ?? "";
        var texte = geste.Valeur(SectionNotes, ChampTexteNote) is { } x ? x.Trim() : cible?.Texte ?? "";
        if (date is null && origine.Length == 0 && texte.Length == 0)
        {
            if (cible is null) return (null, null);   // une note vide ne s'ajoute pas
            return (null, Rouge(ClefTexteNote, $"« {ChampTexteNote} » : une note vide ne s'enregistre pas (pour en effacer une, cochez « {ChampSupprimerNote} »)."));
        }
        if (cible is not null && date == cible.Date && origine == cible.Origine && texte == cible.Texte) return (null, null);
        return (new(cible, false, rang, date, origine, texte, notes), null);
    }

    /// <summary>Les notes restantes reprennent 1..n dans leur ordre (OPE_NOTE.cs:121-130, ChangementNumOrdre), apres une suppression.</summary>
    private static async Task RenumeroterNotesAsync(GesteEnCours geste, IEnumerable<NoteProcedureLue> notes, CancellationToken ct)
    {
        foreach (var (note, k) in notes.Select((x, k) => (x, k)))
            await geste.EcrireAsync("""
                UPDATE v2.NOTE_PROCEDURE SET NTPRC_NUM_ORDRE = @o WHERE NTPRC_ID_NTPRC = @id AND (NTPRC_NUM_ORDRE IS NULL OR NTPRC_NUM_ORDRE <> @o)
                """, ct, new SqlParameter("@o", (short)(k + 1)), new SqlParameter("@id", note.Id));
    }

    /// <summary>Les valeurs d'une note, pour la trace du journal (date au format fiche, origine, texte).</summary>
    private static Dictionary<string, string> ValeursNote(DateTime? date, string origine, string texte) => new(StringComparer.Ordinal)
    {
        ["Date"] = date is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "", ["Origine"] = origine, ["Texte"] = texte,
    };

    /// <summary>Les chiffres a ecrire : les seules colonnes qui CHANGENT (<see cref="Nouveaux"/>), et la ligne existante (<see cref="Cible"/> ; null : a creer).</summary>
    private sealed record ChiffresPrevus(ChiffresLus? Cible, IReadOnlyDictionary<string, object?> Nouveaux, IReadOnlyList<ChiffreChamp> Modifies);

    /// <summary>
    /// Les chiffres saisis, controles AVANT toute ecriture (un refus n'ecrit rien). Un entier se lit comme RIG v2 (Ult_Int) ; un montant, « 1250 » ou
    /// « 1250,5 » (une colonne money). Une case : « oui » ou vide. Une devise : un code du référentiel MONNAIE saisissable (sinon en rouge). Une saisie absente ne change rien ; une saisie vide efface le chiffre. Null si aucun
    /// chiffre ne change : RIG v2 n'enregistre les chiffres que modifies (ProcedureCollective.cs:3156).
    /// </summary>
    private static async Task<(ChiffresPrevus? Prevus, IssueGeste? Refus)> PreparerChiffresAsync(GesteEnCours geste, ChiffresLus? actuels, CancellationToken ct)
    {
        var nouveaux = new Dictionary<string, object?>(StringComparer.Ordinal);
        var modifies = new List<ChiffreChamp>();
        foreach (var c in Chiffres)
        {
            var cle = GesteEcran.Cle(SectionChiffres, c.Libelle);
            if (!geste.Demande.Valeurs.TryGetValue(cle, out var saisie)) continue;
            var texte = saisie.Trim();
            object? valeur;
            if (c.Type == TypeChiffre.Case)
            {
                if (texte.Length > 0 && texte != FormeLigne.Case(true))
                    return (null, Rouge(cle, $"« {c.Libelle} » : cochez la case, ou laissez-la vide ({texte})."));
                valeur = texte.Length > 0;
            }
            else if (c.Type == TypeChiffre.Devise)
            {
                // La devise de RIG v2 (ComboDevise) : un code a 3 lettres du referentiel MONNAIE, saisissable ; vide = sans devise.
                var code = texte.ToUpperInvariant();
                if (code.Length > 0 && !(Regex.IsMatch(code, "^[A-Z]{3}$") && await DeviseSaisissableAsync(geste, code, ct)))
                    return (null, Rouge(cle, $"« {c.Libelle} » : « {texte} » n'est pas une devise saisissable du greffe (un code à 3 lettres du référentiel MONNAIE)."));
                valeur = code.Length > 0 ? code : null;
            }
            else if (texte.Length == 0) valeur = null;
            else if (c.Type == TypeChiffre.Entier)
            {
                if (!int.TryParse(texte, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n))
                    return (null, Rouge(cle, $"« {c.Libelle} » : un nombre entier est attendu ({texte})."));
                // L'âge est un smallint (BASE CHIFFRES_PC.cs:153) : hors de ses bornes, SQL refuserait l'écriture.
                if (c.Colonne == "CHFPC_AGE_ENTREPRISE" && n is < short.MinValue or > short.MaxValue)
                    return (null, Rouge(cle, $"« {c.Libelle} » : {texte} est hors limites (de {short.MinValue} à {short.MaxValue})."));
                valeur = n;
            }
            else
            {
                if (!decimal.TryParse(texte.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var m))
                    return (null, Rouge(cle, $"« {c.Libelle} » : un montant est attendu ({texte})."));
                if (Math.Abs(m) > MontantMaximum)
                    return (null, Rouge(cle, $"« {c.Libelle} » : {texte} est hors limites."));
                valeur = m;
            }
            if (!MemeValeur(c, valeur, actuels?.Valeurs.GetValueOrDefault(c.Colonne)))
            {
                nouveaux[c.Colonne] = valeur;
                modifies.Add(c);
            }
        }
        return modifies.Count == 0 ? (null, null) : (new ChiffresPrevus(actuels, nouveaux, modifies), null);
    }

    /// <summary>La valeur saisie est celle qui est lue : une case compare vrai et faux (vide = faux), un nombre compare sa valeur, vide compare vide.</summary>
    private static bool MemeValeur(ChiffreChamp c, object? nouvelle, object? actuelle)
    {
        if (c.Type == TypeChiffre.Devise) return (nouvelle as string ?? "") == (Convert.ToString(actuelle, CultureInfo.InvariantCulture) ?? "").Trim();
        if (c.Type == TypeChiffre.Case) return (nouvelle is true) == (actuelle is true);
        if (nouvelle is null || actuelle is null) return nouvelle is null && actuelle is null;
        return Convert.ToDecimal(nouvelle, CultureInfo.InvariantCulture) == Convert.ToDecimal(actuelle, CultureInfo.InvariantCulture);
    }

    /// <summary>Les valeurs d'un ensemble de chiffres, pour la trace du journal (le libellé de la fiche, la valeur lue).</summary>
    private static Dictionary<string, string> ValeursChiffres(IEnumerable<ChiffreChamp> champs, IReadOnlyDictionary<string, object?> valeurs)
        => champs.ToDictionary(c => c.Libelle, c => ChiffreAffiche(c, valeurs.GetValueOrDefault(c.Colonne)), StringComparer.Ordinal);

    /// <summary>La devise saisie est un code du referentiel MONNAIE que le greffe saisit (ULT_COMBO_MONNAIE : SAISIE = R_MONNAIE_UTILISABLE_SAISIE).</summary>
    private static async Task<bool> DeviseSaisissableAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.MONNAIE WHERE R_MONNAIE_VALEUR = @m AND R_MONNAIE_UTILISABLE_SAISIE = 1", ct,
            new SqlParameter("@m", code));
        return await r.ReadAsync(ct);
    }

    /// <summary>La devise du greffe (v2.CODE_GREFFE.R_CODEGREFFE_MONNAIE, pour le code de la reprise : BodaccV2.CodeGreffeAsync), posee a la creation d'une
    /// ligne de chiffres comme RIG v2 (ChiffresPc.Sauve, Outils\DLL\RigMetier\JUDICIAIRE\ChiffresPc.cs:235-238) ; null si le greffe ne la porte pas.</summary>
    private static async Task<string?> DeviseGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (await BodaccV2.CodeGreffeAsync(geste, ct) is not { } greffe) return null;
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.CODE_GREFFE", ct)).Contains("R_CODEGREFFE_MONNAIE")) return null;
        await using var r = await geste.LireAsync("SELECT TOP (1) R_CODEGREFFE_MONNAIE FROM v2.CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = @g", ct,
            new SqlParameter("@g", greffe));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : null;
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // 1. La PC ou la prevention, verrouillee en ecriture jusqu'a la fin de la transaction.
        if (geste.Demande.Ids is not [var id] || await LireProcedureAsync(geste.Base, geste.Transaction, id, ct) is not { } p)
            return IssueGeste.Refuser($"Procédure collective introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");

        // 2. Le verrou de RIG v2, relu dans la transaction.
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, p.Pc ? "Procédure collective" : "Prévention",
                p.Pc ? SequenceurPc : SequenceurPrevention, p.Id.ToString(CultureInfo.InvariantCulture), ct) is { } verrou)
            return IssueGeste.Refuser(verrou);

        // 3. Les saisies : la date (le seul champ que RIG v2 laisse modifier sans facture recalculee) et l'etape Facturation (PC facturee ou
        //    tarifee seulement). Une saisie vide ne compte pas ; une saisie que l'ecrivain ne lit pas passe en rouge.
        var cleModifiable = GesteEcran.Cle(SectionProcedure, p.ChampModifiable);
        var saisies = geste.Demande.Valeurs.Where(v => v.Value.Trim().Length > 0).Select(v => v.Key).ToList();
        var cleOuverture = GesteEcran.Cle(SectionProcedure, ChampOuverture);
        var cleForfait = GesteEcran.Cle(SectionProcedure, ChampForfait);
        if (saisies.FirstOrDefault(c => c != cleModifiable && c != cleOuverture && c != cleForfait && !SaisiesFacturation.Contains(c) && !SaisiesEvenements.Contains(c)
                                        && !SaisiesNotes.Contains(c) && !SaisiesChiffres.Contains(c) && !SaisiesOrganes.Contains(c)) is { } nonLue)
            return Rouge(nonLue, nonLue == cleForfait
                ? $"« {ChampForfait} » ne concerne que les procédures collectives : {p.EnMots} n'a pas de forfait."
                : ClesNonModifiables.Contains(nonLue) || (!p.Pc && nonLue == GesteEcran.Cle(SectionProcedure, ChampCessation))
                    ? $"« {nonLue} » ne se modifie pas sur {p.EnMots} dans RIG v2 depuis cette fiche."
                    // Les autres champs de la fiche (NON REPRIS : établissements, dirigeants, notification...) ne sont pas encore repris par la V3 :
                    // le message ne dit pas que RIG v2 les refuse, puisqu'elle les modifie.
                    : $"« {nonLue} » n'est pas encore repris par la V3 pour {p.EnMots} : cette modification se fait dans RIG v2.");
        // 3 bis. L'ouverture et le forfait d'une PC (lot 30, famille « autres champs de la PC ») : RIG v2 recalcule le forfait a chaque changement de la
        //    date d'ouverture ou du forfait (ForRefreshForfait, OPE_PROCEDURE_COLLECTIVE.cs:667 ; MAJForfait :693-733). Tout est calcule AVANT toute ecriture ;
        //    la PC qui suit est la copie a l'etat resultant : la facturation, la tarification et l'ecriture en tiennent compte. Une prevention n'a ni forfait
        //    ni recalcul : sa date d'ouverture reste la date modifiable (ChampModifiable).
        var pAvant = p;
        var ouvertureChange = false;
        var forfaitChange = false;
        var messagesForfait = new List<string>();
        if (p.Pc)
        {
            DateTime? ouvertureNouvelle = p.Ouverture;
            if (geste.Demande.Valeurs.TryGetValue(cleOuverture, out var ouvertureSaisie))
            {
                ouvertureNouvelle = null;
                if (ouvertureSaisie.Trim() is { Length: > 0 } ouvertureTexte)
                {
                    if (!DateTime.TryParseExact(ouvertureTexte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ouvertureLue))
                        return Rouge(cleOuverture, $"« {ChampOuverture} » : date illisible ({ouvertureTexte}).");
                    ouvertureNouvelle = ouvertureLue;
                }
            }
            var forfaitNouveau = p.AuForfait;
            if (geste.Demande.Valeurs.TryGetValue(cleForfait, out var forfaitTexte))
            {
                var ft = forfaitTexte.Trim();
                if (ft.Length > 0 && ft != FormeLigne.Case(true))
                    return Rouge(cleForfait, $"« {ChampForfait} » : cochez la case, ou laissez-la vide ({ft}).");
                forfaitNouveau = ft.Length > 0;
            }
            // Les parametres du forfait (FORFAIT_PC_LJ_NB_MOIS, FORFAIT_PC_LJ_NB_JOURS) : absents, 0 (int.TryParse rate, recupForfaitPC).
            var nbMois = int.TryParse(await CreationPcV2.ParametreAsync(geste, "FORFAIT_PC_LJ_NB_MOIS", ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mois) ? mois : 0;
            var nbJours = int.TryParse(await CreationPcV2.ParametreAsync(geste, "FORFAIT_PC_LJ_NB_JOURS", ct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var jours) ? jours : 0;
            ouvertureChange = ouvertureNouvelle != p.Ouverture;
            // RIG v2 ne recalcule le forfait qu'à un changement de la date d'ouverture ou du forfait (ForRefreshForfait, OPE_PROCEDURE_COLLECTIVE.cs:667) :
            // une sauvegarde qui ne les touche pas ne produit ni décochage, ni recochage, ni avertissement.
            if (ouvertureChange || forfaitNouveau != p.AuForfait)
            {
                var calcul = CalculerForfait(p with { Ouverture = ouvertureNouvelle }, forfaitNouveau, nbMois, nbJours);
                if (calcul.Decochee) messagesForfait.Add($"Vu les informations de la procédure, elle ne devrait pas être facturée au forfait : « {ChampForfait} » est décochée.");
                if (calcul.CocheOffice) messagesForfait.Add($"« {ChampForfait} » est cochée d'office : la procédure y est au forfait (solution LIJI ou rétablissement) et elle n'a pas de clôture.");
                if (calcul.Avertir) messagesForfait.Add("Vu les informations de la procédure, elle ne devrait pas être facturée au forfait : vérifiez votre saisie, ou décochez « " + ChampForfait + " ».");
                forfaitNouveau = calcul.Forfait;
            }
            forfaitChange = forfaitNouveau != p.AuForfait;
            p = p with { Ouverture = ouvertureNouvelle, AuForfait = forfaitNouveau };
        }
        var facturees = saisies.Where(c => SaisiesFacturation.Contains(c)).ToList();
        if (facturees.Count > 0 && !p.Facturable)
            return Rouge(facturees[0], $"Cette modification n'est pas facturée : {p.PourquoiPasFacturee}. Videz l'étape Facturation.");

        // Le mode de facturation : celui que l'agent choisit, sinon celui du reglage (OPE_FACTU_GESTCOM.cs:887-897 : « F » = Facturer,
        // « T » = Tarifer), que l'etape propose et que l'agent peut changer.
        var modeSaisi = (geste.Valeur(FacturationV2.Etape, FacturationV2.ChampModeFacturation) ?? "").Trim();
        if (modeSaisi.Length > 0 && modeSaisi != FacturationV2.ModeFacturer && modeSaisi != FacturationV2.ModeTarifer)
            return Rouge(ClefModeFacturation, $"« {modeSaisi} » n'est pas un mode de facturation : « {FacturationV2.ModeFacturer} » ou « {FacturationV2.ModeTarifer} ».");
        var tarifer = modeSaisi.Length > 0 ? modeSaisi == FacturationV2.ModeTarifer : p.Tarifee;

        var avantDate = p.Pc ? p.Cessation : p.Ouverture;
        DateTime? date = avantDate;
        if (geste.Demande.Valeurs.TryGetValue(cleModifiable, out var saisie))
        {
            date = null;
            if (saisie.Trim() is { Length: > 0 } texte)
            {
                if (!DateTime.TryParseExact(texte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    return Rouge(cleModifiable, $"« {p.ChampModifiable} » : date illisible ({texte}).");
                date = d;
            }
        }

        // 4. DoVerifier de l'operation (erreurs bloquantes).
        if (p.Pc && !p.AvecAdresse)
            return Rouge(ClefEtablissement, "L'adresse de la PC n'est pas renseignée. Veuillez saisir au moins un établissement avec une adresse.");
        if (p.Pc && !p.AvecEntreprise)
            return Rouge(GesteEcran.Cle(SectionEntite, ChampNumero), "L'entreprise de la PC n'a pas été reconnue. Veuillez vérifier la saisie de l'entreprise ou veuillez contacter AMITEL.");
        if (!p.Pc && (!p.AvecAdresse || !p.AvecEntreprise))
            return Rouge(ClefEtablissement, "L'adresse de la prévention n'est pas renseignée. Veuillez saisir au moins un établissement avec une adresse.");

        // 4 bis. Les evenements saisis (lot 30) : un evenement SURVENU (son code, sa date) et les evenements A VENIR (une ligne par evenement),
        //    comme RIG v2 les pose (OPE_EVENEMENT). Tout est controle AVANT toute ecriture : le code existe (CODE_EVE_PRO), la date se lit ; une
        //    annonce BODACC se prepare (DepotsPcV2.AnnonceAsync : PC non exterieure, type BODACC du code, OPE_EVENEMENT.cs:579-589) ; une
        //    prevention n'en recoit pas (la V3 ne la redige pas, comme le depot d'evenement, EcrivainDepotsEvenementPc.cs).
        var codeSurvenuSaisi = (geste.Valeur(SectionEvenements, ChampEvenementSurvenu) ?? "").Trim();
        var dateSurvenuSaisie = (geste.Valeur(SectionEvenements, ChampDateEvenement) ?? "").Trim();
        DepotsPcV2.CodeAvecDepot? codeSurvenu = null;
        DateTime? dateSurvenu = null;
        DepotsPcV2.AnnoncePc? annonceSurvenu = null;
        if (codeSurvenuSaisi.Length > 0 || dateSurvenuSaisie.Length > 0)
        {
            if (codeSurvenuSaisi.Length == 0)
                return Rouge(ClefCodeSurvenu, "Le code de l'évènement survenu manque : saisissez-le, ou videz sa date.");
            if (dateSurvenuSaisie.Length == 0)
                return Rouge(ClefDateSurvenu, "La date de l'évènement survenu manque : saisissez-la, ou videz son code.");
            if (!DateTime.TryParseExact(dateSurvenuSaisie, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateLue))
                return Rouge(ClefDateSurvenu, $"« {ChampDateEvenement} » : date illisible ({dateSurvenuSaisie}).");
            if (await DepotsPcV2.CodeAsync(geste, codeSurvenuSaisi, ct, avecDepot: false) is not { } codeLu)
                return Rouge(ClefCodeSurvenu, DepotsPcV2.CodeNonPropose(codeSurvenuSaisi));
            if (!p.Pc && codeLu.AvecBodacc)
                return Rouge(ClefCodeSurvenu, $"Le code {codeLu.Code} demande une annonce BODACC sur la prévention {p.Numero} : la V3 ne rédige pas " +
                                              "l'annonce d'un événement de prévention, rien n'est enregistré. Faites cet évènement dans RIG v2.");
            if (p.Pc)
            {
                var (annonce, refusAnnonce) = await DepotsPcV2.AnnonceAsync(geste, new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient),
                    codeLu, SectionEvenements, ChampEvenementSurvenu, ct);
                if (refusAnnonce is not null) return refusAnnonce;
                annonceSurvenu = annonce;
            }
            codeSurvenu = codeLu;
            dateSurvenu = dateLue;
        }
        var aVenir = new List<(DepotsPcV2.CodeAvecDepot Code, DateTime Maxi)>();
        foreach (var ligne in DepotsPcV2.Lignes(geste.Valeur(SectionEvenements, ChampEvenementsAVenir) ?? ""))
        {
            var (codeAVenir, maxi, refusAVenir) = await DepotsPcV2.LigneEvenementAsync(geste, ligne, ct);
            if (refusAVenir is not null) return Rouge(ClefAVenir, refusAVenir);
            aVenir.Add((codeAVenir!, maxi!.Value));
        }

        // 4 ter. La note (lot 30), une a la fois, comme l'instance : sans n°, elle s'ajoute a la suite (NoteProcedure.Sauve, NOTE_PROCEDURE.cs:120) ;
        //    avec son n°, elle se modifie ou se supprime (OPE_NOTE.cs:108-150). Controlee ici, avant toute ecriture (PreparerNote).
        var notesExistantes = await NotesProcedureAsync(geste.Base, geste.Transaction, p, ct);
        var (notePrevue, refusNote) = PreparerNote(geste, p, notesExistantes);
        if (refusNote is not null) return refusNote;

        // 4 quater. Les chiffres economiques (lot 30, ETP_CHIFFRES_PC) : controles ici, avant toute ecriture ; seules les colonnes qui changent partent.
        var (chiffresPrevus, refusChiffres) = await PreparerChiffresAsync(geste, await ChiffresAsync(geste.Base, geste.Transaction, p, ct), ct);
        if (refusChiffres is not null) return refusChiffres;

        // 4 quinquies. Les organes (lot 30) : la grille « Organes » (ETP_ORGANES_PC) et les fins de mission, une ligne par organe, controlee ici
        //    (DepotsPcV2.OrganesAsync : fonction d'organe, juge ou mandataire actif, organe en mission), sa date facultative en fin de ligne.
        var (organesPrevus, refusOrganes) = await PreparerOrganesAsync(geste, p, ct);
        if (refusOrganes is not null) return refusOrganes;

        if (avantDate == date && facturees.Count == 0 && codeSurvenu is null && aVenir.Count == 0 && notePrevue is null && chiffresPrevus is null
            && organesPrevus.Count == 0 && !ouvertureChange && !forfaitChange)
            return IssueGeste.Refuser($"Aucun champ n'est modifié : {p.EnMots} garde ses valeurs.");

        // 5. Une modification facturee ou tarifee porte ses articles : RIG v2 refuse une facture sans article (OPE_FACTURE_ARTICLES.cs:110).
        if (p.Facturable && (geste.Valeur(FacturationV2.Etape, FacturationV2.ChampArticles) ?? "").Trim().Length == 0)
            return Rouge(ClefArticles, "Aucun article facturé : cette modification passe au compte de la PC. Saisissez ses articles, " +
                                       "un par ligne (« 26-42 » ou « 801 x 2 »).");

        // 6. La facture (ou la tarification) preparee AVANT toute ecriture (comme DepotsPcV2.PreparerFactureAsync) : le client propose
        //    est le compte de la PC (PROC_MPC.cs:474-478), la date de reference celle de la PC (DateReferenceFacturation). Les articles sont
        //    ceux que l'agent saisit : RIG v2 n'en calcule pas pour une modification (PROC_MPC.cs:550, DoGenererLesArticles, sans effet).
        FacturationV2.Preparation? preparation = null;
        if (p.Facturable)
        {
            var contexte = await DepotsPcV2.ContexteAsync(geste, new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient), ct);
            var (prepare, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, [], contexte.DateReference, inpi: false, ct,
                clientParDefaut: p.IdClient);
            if (prepare is null) return refusFacture!;
            preparation = prepare;
        }

        // L'edition « Facture » : ses parametres (LOT2_FACTURE) lus AVANT toute ecriture, comme le DCA (EditionsRcsV2.ParametresAsync).
        IReadOnlyDictionary<string, EditionsRcsV2.ParametreLu>? parametresFacture = null;
        if (preparation is not null && !tarifer)
        {
            var (lus, refusEdition) = await EditionsRcsV2.ParametresAsync(geste, EditionsRcsV2.Retenues(geste, [EditionFacture(0, p, null, true)]), ct);
            if (lus is null) return refusEdition!;
            parametresFacture = lus;
        }

        var parametres = new List<SqlParameter>
        {
            new("@id", p.Id), new("@maintenant", geste.Maintenant), new("@date", (object?)date ?? DBNull.Value),
        };
        var avant = new Dictionary<string, string>(StringComparer.Ordinal) { [p.ChampModifiable] = FormeLigne.DateFiche(avantDate) };
        var apres = new Dictionary<string, string>(StringComparer.Ordinal) { [p.ChampModifiable] = FormeLigne.DateFiche(date) };
        if (ouvertureChange) { avant[ChampOuverture] = FormeLigne.DateFiche(pAvant.Ouverture); apres[ChampOuverture] = FormeLigne.DateFiche(p.Ouverture); }
        if (forfaitChange) { avant[ChampForfait] = FormeLigne.Case(pAvant.AuForfait); apres[ChampForfait] = FormeLigne.Case(p.AuForfait); }
        void TracerMots(MotsDirecteursV2.MotsEcrits m)
        {
            if (m.Avant == m.Apres) return;
            avant["Mots directeurs"] = m.Avant ?? "";
            apres["Mots directeurs"] = m.Apres;
        }
        CreationV2.DemandeCreee? demande = null;
        string? messageFacture = null;
        var tracesFacture = new List<TraceGeste>();
        if (p.Pc)
        {
            // La cessation des paiements n'entre ni dans l'etat ni dans le type : les recalculer suit RIG v2, qui les corrige a
            // chaque sauvegarde.
            var etat = EtatPc(p);
            var type = TypePc(p);
            if (etat != (p.EtatPc ?? "")) { avant["État PC"] = p.EtatPc ?? ""; apres["État PC"] = etat; }
            if (type != (p.TypePc ?? "")) { avant["Type PC"] = p.TypePc ?? ""; apres["Type PC"] = type; }
            parametres.Add(new SqlParameter("@etat", etat));
            parametres.Add(new SqlParameter("@type", type));
            parametres.Add(new SqlParameter("@ouvChange", ouvertureChange ? 1 : 0));
            parametres.Add(new SqlParameter("@ouv", (object?)p.Ouverture ?? DBNull.Value));
            parametres.Add(new SqlParameter("@forfChange", forfaitChange ? 1 : 0));
            parametres.Add(new SqlParameter("@forf", p.AuForfait));
            var touchees = await geste.EcrireAsync("""
                UPDATE v2.PROCEDURE_COLLECTIVE SET
                    PRCLL_DATE_CESS_PAIEMENT = @date,
                    PRCLL_DATE_OUVERTURE = CASE WHEN @ouvChange = 1 THEN @ouv ELSE PRCLL_DATE_OUVERTURE END,
                    PRCLL_FORFAIT_FACTURE = CASE WHEN @forfChange = 1 THEN @forf ELSE PRCLL_FORFAIT_FACTURE END,
                    PRCLL_DEPARTEMENT_RM = CASE WHEN PRCLL_INSCRIT_REGISTRE_METIER = 1 THEN PRCLL_DEPARTEMENT_RM END,
                    PRCLL_NUM_RM = CASE WHEN PRCLL_INSCRIT_REGISTRE_METIER = 1 THEN PRCLL_NUM_RM END,
                    PRCLL_RM_DEPENDANT = CASE WHEN PRCLL_INSCRIT_REGISTRE_METIER = 1 THEN PRCLL_RM_DEPENDANT END,
                    PRCLL_JURIDICTION_EXTERIEURE = CASE WHEN PRCLL_EXTERIEUR = 1 THEN PRCLL_JURIDICTION_EXTERIEURE END,
                    PRCLL_ETAT_PC = @etat, PRCLL_TYPE_PC = @type,
                    PRCLL_COMPTEUR_MAJ = ISNULL(PRCLL_COMPTEUR_MAJ, 0) + 1, PRCLL_DATE_MAJ = @maintenant,
                    PRCLL_ETAT_INFO = CASE WHEN PRCLL_ETAT_INFO IN ('1', '2') THEN PRCLL_ETAT_INFO
                                           WHEN PRCLL_ETAT_INFO IN ('3', '4', '5', '6') THEN '2' ELSE '1' END
                WHERE PRCLL_ID_PRCLL = @id
                """, ct, [.. parametres]);
            if (touchees != 1) throw new InvalidOperationException($"PC {p.Id} : {touchees} ligne(s) mise(s) a jour au lieu d'une.");
            // ProcedureCollective.Sauve (:2971) : l'etape « Etablissements de la procédure » de PROC_MPC (PROC_MPC.cs:326-327) charge leur liste,
            // que la sauvegarde recompte (ListeEtablissementsPC, :945-951 : ceux qui ont un type d'adresse). Lot 8 du plan-0b5d53ce.
            // fix-ok: cause lue le 03/12/2026 -- un type d'adresse '' est « vide » pour la V2 (DBString : chaine vide = isNull, DBObject.cs:158-166) ;
            // le recomptage par IS NOT NULL le comptait. Banc : PROC_MPC.sql pose un etablissement sans type (bloc 10 de PROC_MPC.gestes).
            if ((await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT_PC", ct)).Contains("ETBPC_TYPE_ADRESSE")
                && (await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct)).Contains("PRCLL_NOMBRE_ETABLISSEMENT"))
            {
                int? avantNombre = null, nombre = 0;
                await using (var r = await geste.LireAsync("""
                    SELECT p.PRCLL_NOMBRE_ETABLISSEMENT, (SELECT COUNT(*) FROM v2.ETABLISSEMENT_PC AS e WHERE e.ETBPC_ID_PRCLL = p.PRCLL_ID_PRCLL AND ISNULL(e.ETBPC_TYPE_ADRESSE, '') <> '')
                    FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id
                    """, ct, new SqlParameter("@id", p.Id)))
                    if (await r.ReadAsync(ct)) { avantNombre = r.IsDBNull(0) ? null : Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture); nombre = r.GetInt32(1); }
                await geste.EcrireAsync("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NOMBRE_ETABLISSEMENT = @n WHERE PRCLL_ID_PRCLL = @id", ct,
                    new SqlParameter("@n", (short)nombre!.Value), new SqlParameter("@id", p.Id));
                if (avantNombre != nombre)
                {
                    avant["Nombre d'établissements"] = avantNombre?.ToString(CultureInfo.InvariantCulture) ?? "";
                    apres["Nombre d'établissements"] = nombre.Value.ToString(CultureInfo.InvariantCulture);
                }
            }
            await ActeSaisineAsync(geste, p.Id, ct);
            // Les mots directeurs de la PC, regeneres a la validation de l'etape (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246) : MotsDirecteursPcV2.cs.
            TracerMots(await MotsDirecteursV2.GenererPcAsync(geste, p.Id, ct));
            // La modification facturee ou tarifee : sa demande MPC validee, rattachee a la PC (DOSSIER_DEMANDE 2P, comme DepotsPcV2.EcrireAsync),
            // puis sa facture au compte de la PC avec son encaissement et son recu (FacturationV2.EcrireAsync) et son edition Facture, ou sa
            // tarification sans facture (FacturationV2.TarifierAsync).
            if (preparation is not null)
            {
                var (cree, refusDemande) = await CreationV2.CreerDemandeAsync(geste, CodeProcessus, "V", ct);
                if (cree is null) return IssueGeste.Refuser(refusDemande!);
                await CreationV2.RattacherAsync(geste, cree, p.Nom, p.Numero, p.Numero, SequenceurPc, p.Id.ToString(CultureInfo.InvariantCulture), ct);
                demande = cree;
                var aFacturer = new FacturationV2.DemandeAFacturer(cree.Id, cree.Numero, cree.IdAffaire);
                if (tarifer)
                {
                    var (tarification, idClientTarife) = await FacturationV2.TarifierAsync(geste, preparation, aFacturer, ct);
                    messageFacture = tarification.Message();
                    tracesFacture.AddRange(tarification.Traces(idClientTarife));
                }
                else
                {
                    var (facturation, idClientCree, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation, aFacturer, ct);
                    if (facturation is null) return IssueGeste.Refuser(refusEcriture!);
                    messageFacture = facturation.Message();
                    tracesFacture.AddRange(facturation.Traces(idClientCree));
                    // L'edition Facture (LOT2_FACTURE), au client facture (OPE_FACTU_GESTCOM.cs:1441, :1555-1575).
                    var destinataire = await EditionsRcsV2.DestinataireAsync(geste, facturation.Facture.Client, null, ct);
                    // fix-ok: cause mesuree au banc du 07/12/2026 (Apres/PROC_MPC bloc 19, client en compte MPCCPT) : l'impression suivait le compte
                    // de la PC et non le client facture, et sans GRPAR_EDIT_FACT_COMPTE_PC ; defaut reinjecte : 1|1|Facture au lieu de 1|0|Facture.
                    var imprimer = await ImpressionFactureAsync(geste, preparation.Client, ct);
                    await EditionsRcsV2.EcrireAsync(geste, null, [EditionFacture(cree.Id, p, destinataire, imprimer)], parametresFacture!, "", ct);
                    messageFacture += ", son édition Facture dans la liste des éditions";
                }
            }
        }
        else
        {
            var touchees = await geste.EcrireAsync("""
                UPDATE v2.PREVENTION SET
                    PREVE_DATE_OUVERTURE = @date,
                    PREVE_COMPTEUR_MAJ = ISNULL(PREVE_COMPTEUR_MAJ, 0) + 1, PREVE_DATE_MAJ = @maintenant
                WHERE PREVE_ID_PREVE = @id
                """, ct, [.. parametres]);
            if (touchees != 1) throw new InvalidOperationException($"Prévention {p.Id} : {touchees} ligne(s) mise(s) a jour au lieu d'une.");
            // Prevention.Sauve (Prevention.cs:2394-2397) : la premiere instance de la prevention, par date de saisine.
            await geste.EcrireAsync("""
                UPDATE v2.PREVENTION SET
                    PREVE_CODE_ACTE_PROCE = (SELECT TOP (1) i.INSTN_CODE_ACTE_PROCE FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PREVE = @id
                                             ORDER BY i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_ID_INSTN),
                    PREVE_DATE_ACTE = (SELECT TOP (1) i.INSTN_DATE_ACTE FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PREVE = @id
                                       ORDER BY i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_ID_INSTN)
                WHERE PREVE_ID_PREVE = @id AND PREVE_CODE_ACTE_PROCE IS NULL
                  AND EXISTS (SELECT 1 FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PREVE = @id)
                """, ct, new SqlParameter("@id", p.Id));
            // Les mots directeurs de la prevention, regeneres a la validation de l'etape (OPE_PREVENTION.cs:523-529) : MotsDirecteursPcV2.cs.
            TracerMots(await MotsDirecteursV2.GenererPreventionAsync(geste, p.Id, ct));
        }

        // Les evenements saisis (lot 30), ecrits comme RIG v2 les pose (OPE_EVENEMENT) : le survenu (EcrireSurvenuAsync : l'evenement, son texte,
        // l'evenement a venir que son code porte, la renumerotation), son annonce BODACC (BDCCR_ID_EVNPR = l'evenement, EcrireAnnonceEvenementAsync),
        // puis les a venir saisis (EcrireAVenirAsync). Le porteur : la PC (EVNPR_ID_PRCLL) ou la prevention (EVNPR_ID_PREVE).
        var porteur = p.Pc ? DepotsPcV2.PorteurPc : DepotsPcV2.PorteurPrevention;
        var tracesAjouts = new List<TraceGeste>();
        var messagesAjouts = new List<string>();
        // Les organes (lot 30), ecrits ligne par ligne comme la grille de RIG v2 : une fin de mission (FIN_MISSION, DATE_FIN) ou un ajout (DATE_DEBUT),
        // chacun a sa date facultative. Trace « a modifie » pour une fin, « a cree » pour un ajout ; le message nomme chaque organe.
        var libellesOrganes = new List<string>();
        foreach (var organe in organesPrevus)
        {
            var (traceOrgane, libelleOrgane) = await EcrireOrganeAsync(geste, p.Pc ? "PRCLL" : "PREVE", p.Id, p.Numero, organe, ct);
            tracesAjouts.Add(traceOrgane);
            libellesOrganes.Add(libelleOrgane);
        }
        if (libellesOrganes.Count > 0) messagesAjouts.Add(string.Join(", ", libellesOrganes));
        if (codeSurvenu is not null && dateSurvenu is { } dateEvenement)
        {
            var survenu = await DepotsPcV2.EcrireSurvenuAsync(geste, p.Id, codeSurvenu, dateEvenement, ct, porteur);
            tracesAjouts.Add(new TraceGeste("affaire", $"l'évènement {codeSurvenu.Code} de {p.EnMots}", survenu.Id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                { ["Code"] = codeSurvenu.Code, ["Date"] = dateEvenement.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }));
            var libelleSurvenu = $"l'évènement {codeSurvenu.Code} du {dateEvenement:dd/MM/yyyy}";
            if (annonceSurvenu is not null)
            {
                var idAnnonce = await DepotsPcV2.EcrireAnnonceEvenementAsync(geste, annonceSurvenu,
                    new DepotsPcV2.Pc(p.Id, p.Numero, p.Nom, p.AuForfait, p.IdClient), survenu.Id, dateEvenement, masse: false, ct);
                tracesAjouts.Add(new TraceGeste("demande", $"l'annonce BODACC {annonceSurvenu.Type} de l'évènement {codeSurvenu.Code}",
                    idAnnonce.ToString(CultureInfo.InvariantCulture), "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                    { ["Type"] = annonceSurvenu.Type, ["Tarif"] = annonceSurvenu.Tarif }));
                libelleSurvenu += $", son annonce BODACC {annonceSurvenu.Type}";
            }
            messagesAjouts.Add(libelleSurvenu);
        }
        foreach (var (codeAVenir, maxi) in aVenir)
        {
            var idAVenir = await DepotsPcV2.EcrireAVenirAsync(geste, p.Id, codeAVenir, maxi, ct, porteur);
            tracesAjouts.Add(new TraceGeste("affaire", $"l'évènement à venir {codeAVenir.Code} de {p.EnMots}", idAVenir.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                { ["Code"] = codeAVenir.Code, ["Au plus tard le"] = maxi.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }));
        }
        if (aVenir.Count > 0) messagesAjouts.Add($"{aVenir.Count} évènement{(aVenir.Count > 1 ? "s" : "")} à venir");

        // La note (lot 30), comme l'instance (EcrivainInstanceJudiciaire.EcrireNoteAsync) : ajoutee a la suite (NoteProcedure.Sauve, son numero =
        // le suivant, non diffusable), modifiee, ou supprimee avec renumerotation des suivantes (OPE_NOTE.cs:108-150). Le porteur : la PC ou la prevention.
        if (notePrevue is { } np)
        {
            var porteurNote = p.Pc ? "NTPRC_ID_PRCLL" : "NTPRC_ID_PREVE";
            var objetNote = $"la note n° {np.Numero} de {p.EnMots}";
            if (np.Supprimer)
            {
                await geste.EcrireAsync("DELETE FROM v2.NOTE_PROCEDURE WHERE NTPRC_ID_NTPRC = @id", ct, new SqlParameter("@id", np.Cible!.Id));
                // fix-ok: cause mesuree au banc du 07/12/2026 (Apres/PROC_MPC bloc 21 : la note n° 2 devait prendre le n° 1) : sans cette renumerotation
                // (OPE_NOTE.cs:121-130), la note restante gardait NTPRC_NUM_ORDRE = 2 ; defaut reinjecte : blocs 21, 23 et 24 en ECHEC (exit 1).
                await RenumeroterNotesAsync(geste, np.Toutes.Where(x => x.Id != np.Cible.Id), ct);
                tracesAjouts.Add(new TraceGeste("affaire", objetNote, np.Cible.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    ValeursNote(np.Cible.Date, np.Cible.Origine, np.Cible.Texte), null));
                messagesAjouts.Add($"note n° {np.Numero} supprimée");
            }
            else if (np.Cible is { } cibleNote)
            {
                await geste.EcrireAsync("""
                    UPDATE v2.NOTE_PROCEDURE SET NTPRC_DATE = @d, NTPRC_ORIGINE_NOTE = @o, NTPRC_TEXTE_NOTE = @t WHERE NTPRC_ID_NTPRC = @id
                    """, ct, new SqlParameter("@d", (object?)np.Date?.Date ?? DBNull.Value), new SqlParameter("@o", np.Origine.Length == 0 ? DBNull.Value : np.Origine),
                    new SqlParameter("@t", np.Texte.Length == 0 ? DBNull.Value : np.Texte), new SqlParameter("@id", cibleNote.Id));
                tracesAjouts.Add(new TraceGeste("affaire", objetNote, cibleNote.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    ValeursNote(cibleNote.Date, cibleNote.Origine, cibleNote.Texte), ValeursNote(np.Date, np.Origine, np.Texte)));
                messagesAjouts.Add($"note n° {np.Numero} modifiée");
            }
            else
            {
                var idNote = await geste.InsererAsync("v2.NOTE_PROCEDURE", "NTPRC_ID_NTPRC", new Dictionary<string, object?>
                {
                    [porteurNote] = p.Id, ["NTPRC_NUM_ORDRE"] = (short)np.Numero, ["NTPRC_DATE"] = np.Date?.Date,
                    ["NTPRC_ORIGINE_NOTE"] = np.Origine.Length == 0 ? null : np.Origine, ["NTPRC_TEXTE_NOTE"] = np.Texte.Length == 0 ? null : np.Texte,
                    ["NTPRC_DIFFUSABLE"] = false,
                }, ct);
                tracesAjouts.Add(new TraceGeste("affaire", objetNote, idNote.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    ValeursNote(np.Date, np.Origine, np.Texte)));
                messagesAjouts.Add($"note n° {np.Numero} ajoutée");
            }
        }

        // Les chiffres (lot 30) : la ligne de v2.CHIFFRES_PC est mise a jour (seules ses colonnes qui changent), ou creee a la premiere saisie.
        // Une case est NOT NULL dans RIG_DEV (BASE CHIFFRES_PC.cs:160-181, defaut faux) : non saisie a la creation, elle vaut faux. La devise : celle de la saisie,
        // sinon celle du greffe (DeviseGreffeAsync), comme RIG v2 a l'enregistrement (ChiffresPc.Sauve, Outils\DLL\RigMetier\JUDICIAIRE\ChiffresPc.cs:235-238).
        if (chiffresPrevus is { } cp)
        {
            var porteurChiffres = p.Pc ? "CHFPC_ID_PRCLL" : "CHFPC_ID_PREVE";
            var objetChiffres = $"les chiffres économiques de {p.EnMots}";
            var nombre = cp.Modifies.Count;
            if (cp.Cible is { } lus)
            {
                var pares = cp.Nouveaux.ToList();
                await geste.EcrireAsync($"UPDATE v2.CHIFFRES_PC SET {string.Join(", ", pares.Select((kv, i) => $"{kv.Key} = @v{i}"))} WHERE CHFPC_ID_CHFFP = @id",
                    ct, [.. pares.Select((kv, i) => new SqlParameter($"@v{i}", kv.Value ?? DBNull.Value)), new SqlParameter("@id", lus.Id)]);
                tracesAjouts.Add(new TraceGeste("affaire", objetChiffres, lus.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    ValeursChiffres(cp.Modifies, lus.Valeurs), ValeursChiffres(cp.Modifies, cp.Nouveaux)));
            }
            else
            {
                var valeurs = new Dictionary<string, object?> { [porteurChiffres] = p.Id, ["CHFPC_MONNAIE"] = await DeviseGreffeAsync(geste, ct) };
                foreach (var c in Chiffres.Where(x => x.Type == TypeChiffre.Case)) valeurs[c.Colonne] = false;
                foreach (var (colonne, valeur) in cp.Nouveaux) valeurs[colonne] = valeur;
                var idChiffres = await geste.InsererAsync("v2.CHIFFRES_PC", "CHFPC_ID_CHFFP", valeurs, ct);
                tracesAjouts.Add(new TraceGeste("affaire", objetChiffres, idChiffres.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    ValeursChiffres(cp.Modifies, cp.Nouveaux)));
            }
            messagesAjouts.Add($"chiffres économiques : {nombre} enregistré{(nombre > 1 ? "s" : "")}");
        }

        var idEcran = $"{(p.Pc ? 'P' : 'R')}-{p.Id.ToString(CultureInfo.InvariantCulture)}";
        // Les champs ecrits : la date modifiable, sauf quand seuls l'ouverture ou le forfait d'une PC changent (sa date de cessation n'est pas saisie).
        var champs = new List<string>();
        if (!(p.Pc && (ouvertureChange || forfaitChange) && !geste.Demande.Valeurs.ContainsKey(cleModifiable))) champs.Add(p.ChampModifiable);
        if (ouvertureChange) champs.Add(ChampOuverture);
        if (forfaitChange) champs.Add(ChampForfait);
        var message = $"{(p.Pc ? "PC" : "Prévention")} {p.Numero} enregistrée dans la base du greffe : {string.Join(" et ", champs.Select(c => $"« {c} »"))}";
        if (messagesForfait.Count > 0) message += " ; " + string.Join(" ", messagesForfait);
        var trace = new TraceGeste("affaire", p.EnMots, idEcran, "a modifie", avant, apres);
        if (messagesAjouts.Count == 0)
        {
            if (demande is null || messageFacture is null)
                return IssueGeste.Ecrit(message + ".", [idEcran], trace);
            List<TraceGeste> traces = [trace, new TraceGeste("demande", $"la modification de {p.EnMots} - {demande.Numero}",
                demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                { ["Procédure"] = p.Numero, ["Code processus"] = CodeProcessus })];
            traces.AddRange(tracesFacture);
            return new IssueGeste.Fait($"{message} ; {messageFacture}.", [.. traces], [idEcran])
            {
                Editions = await EditionsV2.DuGesteAsync(geste, [demande.Id], ct),
            };
        }
        // Avec un evenement : la trace « a modifie » ne sert que si la date ou la facturation ont changé ; sinon la PC n'a que des evenements.
        var dateChangee = avantDate != date;
        var textePc = dateChangee || demande is not null ? message : $"{(p.Pc ? "PC" : "Prévention")} {p.Numero} enregistrée dans la base du greffe";
        var texteResultat = textePc + (messageFacture is null ? "" : $" ; {messageFacture}") + $" ; {string.Join(", ", messagesAjouts)}.";
        List<TraceGeste> toutes = [];
        if (dateChangee || demande is not null) toutes.Add(trace);
        toutes.AddRange(tracesAjouts);
        if (demande is not null)
        {
            toutes.Add(new TraceGeste("demande", $"la modification de {p.EnMots} - {demande.Numero}",
                demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, new Dictionary<string, string>(StringComparer.Ordinal)
                { ["Procédure"] = p.Numero, ["Code processus"] = CodeProcessus }));
            toutes.AddRange(tracesFacture);
        }
        if (demande is null)
            return new IssueGeste.Fait(texteResultat, [.. toutes], [idEcran]);
        return new IssueGeste.Fait(texteResultat, [.. toutes], [idEcran])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [demande.Id], ct),
        };
    }

    /// <summary>Un organe de la grille, controle : sa ligne lue (DepotsPcV2.OrganesDuDepot : un seul ajout OU une seule fin), sa date facultative, et
    /// s'il s'agit d'une fin de mission (Fin) ou d'un ajout.</summary>
    private sealed record OrganePrevu(DepotsPcV2.OrganesDuDepot Organes, DateTime? Date, bool Fin);

    /// <summary>
    /// La grille « Organes » de l'etape ETP_ORGANES_PC, lue et controlee AVANT toute ecriture (lot 30) : une ligne par organe, « FONCTION ABREGE »
    /// (un ajout accepte la mission d'un administrateur : « ADJ ABREGE ASS »), suivie de sa date facultative « AAAA-MM-JJ » : la date de debut
    /// d'un ajout, celle de fin d'une fin de mission (OPE_MANDATAIRE_PC.cs:212-218). Chaque ligne passe par DepotsPcV2.OrganesAsync, comme la grille
    /// du depot ; un refus met la grille en rouge, et rien n'est ecrit.
    /// </summary>
    private static async Task<(List<OrganePrevu> Prevus, IssueGeste? Refus)> PreparerOrganesAsync(GesteEnCours geste, ProcedureLue p, CancellationToken ct)
    {
        var porteur = p.Pc ? "PRCLL" : "PREVE";
        var prevus = new List<OrganePrevu>();
        foreach (var (clef, fin) in new[] { (ClefOrganesAjoutes, false), (ClefFinsMission, true) })
            foreach (var ligne in DepotsPcV2.Lignes(geste.Valeur(SectionOrganes, fin ? ChampFinsMission : ChampOrganesAjoutes) ?? ""))
            {
                var (corps, date, dateIllisible) = SeparerDate(ligne);
                if (dateIllisible is not null) return (prevus, Rouge(clef, dateIllisible));
                var (lu, refus, champ) = fin
                    ? await DepotsPcV2.OrganesAsync(geste, porteur, p.Id, "", corps, "", clef, ct)
                    : await DepotsPcV2.OrganesAsync(geste, porteur, p.Id, corps, "", clef, "", ct);
                if (lu is null) return (prevus, Rouge(champ ?? clef, refus ?? $"« {ligne} » est illisible."));
                prevus.Add(new OrganePrevu(lu, date, fin));
            }
        return (prevus, null);
    }

    /// <summary>
    /// Une ligne de la grille « Organes » : « corps AAAA-MM-JJ ». La date n'est lue qu'en fin de ligne, au format AAAA-MM-JJ (un nom avec un tiret
    /// reste dans le corps) ; une date au bon format mais impossible (« 2026-02-30 ») est refusee, rien n'est ecrit.
    /// </summary>
    private static (string Corps, DateTime? Date, string? Refus) SeparerDate(string ligne)
    {
        var morceaux = ligne.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (morceaux.Length < 2 || !Regex.IsMatch(morceaux[^1], @"^\d{4}-\d{2}-\d{2}$")) return (ligne.Trim(), null, null);
        var corps = string.Join(' ', morceaux[..^1]);
        return DateTime.TryParseExact(morceaux[^1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? (corps, d, null)
            : (corps, null, $"« {morceaux[^1]} » n'est pas une date du calendrier (AAAA-MM-JJ) : « {ligne} ».");
    }

    /// <summary>
    /// Ecrit un organe de la grille comme RIG v2 le pose (ETP_ORGANES_PC, OPE_MANDATAIRE_PC.cs:212-218) : une FIN DE MISSION (FIN_MISSION = 1 et
    /// DATE_FIN, facultative) sur la ligne GERER_PC ou ETRE_JUGE_COMM en mission ; ou un AJOUT (une ligne en mission, numerotee apres les organes de
    /// sa fonction, DATE_DEBUT facultative). Rend la trace et le libelle du message. Les colonnes de date ne s'ecrivent que si la base les porte.
    /// </summary>
    private static async Task<(TraceGeste Trace, string Libelle)> EcrireOrganeAsync(GesteEnCours geste, string porteur, int idPorteur, string numero,
        OrganePrevu o, CancellationToken ct)
    {
        var gerer = await EditionsV2.ColonnesAsync(geste, "v2.GERER_PC", ct);
        var etre = await EditionsV2.ColonnesAsync(geste, "v2.ETRE_JUGE_COMM", ct);
        var dateSql = (object?)o.Date?.Date ?? DBNull.Value;
        if (o.Fin)
        {
            var (organe, ligne) = o.Organes.Fins[0];
            var (table, cle, prefixe, colonnes) = organe.Juge ? ("v2.ETRE_JUGE_COMM", "ETJCM_ID_ETJCM", "ETJCM", etre) : ("v2.GERER_PC", "GRRPC_ID_GRRPC", "GRRPC", gerer);
            var dateFin = colonnes.Contains(prefixe + "_DATE_FIN") ? $", {prefixe}_DATE_FIN = @d" : "";
            await geste.EcrireAsync($"UPDATE {table} SET {prefixe}_FIN_MISSION = 1{dateFin} WHERE {cle} = @id", ct,
                new SqlParameter("@d", dateSql), new SqlParameter("@id", ligne));
            var quand = o.Date is { } fin ? $" le {fin:dd/MM/yyyy}" : "";
            return (new TraceGeste("affaire", $"la mission de {organe.Fonction} {organe.Abrege} sur {numero}", ligne.ToString(CultureInfo.InvariantCulture),
                "a modifie", new Dictionary<string, string>(StringComparer.Ordinal) { ["Fin de mission"] = "non" },
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Fin de mission"] = $"oui{quand}" }),
                $"fin de mission de {organe.Fonction} {organe.Abrege}{quand}");
        }
        var ajout = o.Organes.Ajouts[0];
        var (tableAjout, cleAjout, prefixeAjout, colonnesAjout) = ajout.Juge
            ? ("v2.ETRE_JUGE_COMM", "ETJCM_ID_ETJCM", "ETJCM", etre) : ("v2.GERER_PC", "GRRPC_ID_GRRPC", "GRRPC", gerer);
        short ordre;
        await using (var r = await geste.LireAsync($"""
            SELECT ISNULL(MAX({prefixeAjout}_NUM_ORDRE), 0) + 1 FROM {tableAjout} WITH (UPDLOCK, HOLDLOCK)
            WHERE {prefixeAjout}_ID_{porteur} = @p AND {prefixeAjout}_FONCTION_PC = @f
            """, ct, new SqlParameter("@p", idPorteur), new SqlParameter("@f", ajout.Fonction)))
        {
            await r.ReadAsync(ct);
            ordre = Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture);
        }
        var valeurs = new Dictionary<string, object?>
        {
            [$"{prefixeAjout}_ID_{porteur}"] = idPorteur, [$"{prefixeAjout}_NUM_ORDRE"] = ordre, [$"{prefixeAjout}_FONCTION_PC"] = ajout.Fonction,
            [$"{prefixeAjout}_FIN_MISSION"] = false, [ajout.Juge ? "ETJCM_ID_JUG" : "GRRPC_ID_MNDPC"] = ajout.Id,
        };
        if (!ajout.Juge) valeurs["GRRPC_CODE_MISSION"] = ajout.Mission;
        if (colonnesAjout.Contains(prefixeAjout + "_DATE_DEBUT")) valeurs[prefixeAjout + "_DATE_DEBUT"] = dateSql;
        var idOrgane = await geste.InsererAsync(tableAjout, cleAjout, valeurs, ct);
        var depuis = o.Date is { } debut ? $" depuis le {debut:dd/MM/yyyy}" : "";
        return (new TraceGeste("affaire", $"{ajout.Fonction} {ajout.Abrege} sur {numero}", idOrgane.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Fonction"] = ajout.Fonction, ["Abrégé"] = ajout.Abrege, ["Mission"] = ajout.Mission ?? "", ["Ordre"] = ordre.ToString(CultureInfo.InvariantCulture),
                ["Date de début"] = o.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            }),
            $"{ajout.Fonction} {ajout.Abrege}{(ajout.Mission is null ? "" : " " + ajout.Mission)} ajouté{depuis}");
    }

    /// <summary>Le resultat du recalcul du forfait : le forfait resultant, et ce que RIG v2 dit a l'agent (une case decochee, une case recochee d'office,
    /// un avertissement non bloquant).</summary>
    internal sealed record ForfaitCalcule(bool Forfait, bool Decochee, bool CocheOffice, bool Avertir);

    /// <summary>
    /// Le forfait d'une PC, recalcule comme RIG v2 le fait a chaque changement de sa date d'ouverture ou de son forfait : MAJForfait
    /// (OPE_PROCEDURE_COLLECTIVE.cs:693-733) et recupForfaitPC (ProcedureCollective.cs:3310-3352). Une PC en retablissement, ou dont une solution LIJI
    /// date d'apres 2006, est au forfait. Une liquidation (solution LJ, ouverture d'apres 2006) tombant dans les mois et jours du parametrage
    /// (FORFAIT_PC_LJ_NB_MOIS, FORFAIT_PC_LJ_NB_JOURS, 0 si absent) est au forfait ; au-dela de quatre mois, elle n'y est plus (decochee si elle y
    /// etait). Une PC sans cloture ni sauvegarde, que la regle met au forfait, est recochee d'office. Sans regle, le forfait reste celui de l'agent.
    /// </summary>
    internal static ForfaitCalcule CalculerForfait(ProcedureLue p, bool forfaitSaisi, int nbMois, int nbJours)
    {
        var debut2006 = new DateTime(2006, 1, 1);
        var isForfait = false;
        var isForfaitPossible = false;
        if (p.RetablissementProfessionnel is not null) isForfait = true;
        else if (p.CodeSolution?.StartsWith("LIJI", StringComparison.Ordinal) == true && p.Solution is { } s1 && s1 >= debut2006) isForfait = true;
        else if (p.CodeSolution2?.StartsWith("LIJI", StringComparison.Ordinal) == true && p.Solution2 is { } s2 && s2 >= debut2006) isForfait = true;

        var decochee = false;
        // recupForfaitPC (ProcedureCollective.cs:3312) : une PC sauvegardee n'est pas recalculee ; une solution LJ se lit seule (sinon la seconde).
        if (p.Sauvegarde is null && p.Ouverture is { } ouverture && ouverture >= debut2006)
        {
            var solution = p.CodeSolution?.StartsWith("LJ", StringComparison.Ordinal) == true ? p.Solution
                : p.CodeSolution2?.StartsWith("LJ", StringComparison.Ordinal) == true ? p.Solution2 : null;
            var liquidee = p.CodeSolution?.StartsWith("LJ", StringComparison.Ordinal) == true || p.CodeSolution2?.StartsWith("LJ", StringComparison.Ordinal) == true;
            if (liquidee && solution is { } date)
            {
                // Au-dela de quatre mois : hors forfait, et « PC facturée au forfait » se decoche (ProcedureCollective.cs:3327-3333).
                if (date >= ouverture.AddMonths(4)) { isForfait = false; isForfaitPossible = false; decochee = forfaitSaisi; }
                else if (date <= ouverture.AddDays(nbJours).AddMonths(nbMois)) isForfait = true;
                else isForfaitPossible = true;
            }
        }

        // MAJForfait (OPE_PROCEDURE_COLLECTIVE.cs:715-733) : une case decochee par la regle, une case recochee d'office, un avertissement.
        var forfait = forfaitSaisi;
        var cocheOffice = false;
        if (decochee) forfait = false;
        else if (isForfait && !forfait && p.CodeCloture is null) { forfait = true; cocheOffice = true; }
        var avertir = !isForfaitPossible && !isForfait && forfait;
        return new ForfaitCalcule(forfait, decochee, cocheOffice, avertir);
    }

    /// <summary>MAJActeSaisine (ProcedureCollective.cs:2915-2920) : l'acte de saisine vide de la PC = celui de sa premiere instance de type 08,
    /// par date de saisine.</summary>
    private static async Task ActeSaisineAsync(GesteEnCours geste, int idPc, CancellationToken ct)
        => await geste.EcrireAsync("""
            UPDATE v2.PROCEDURE_COLLECTIVE SET
                PRCLL_CODE_ACTE_PROCE = (SELECT TOP (1) i.INSTN_CODE_ACTE_PROCE FROM v2.INSTANCE AS i
                                         WHERE i.INSTN_ID_PRCLL = @id AND i.INSTN_TYPE_INSTANCE = '08'
                                         ORDER BY i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_ID_INSTN),
                PRCLL_DATE_ACTE = (SELECT TOP (1) i.INSTN_DATE_ACTE FROM v2.INSTANCE AS i
                                   WHERE i.INSTN_ID_PRCLL = @id AND i.INSTN_TYPE_INSTANCE = '08'
                                   ORDER BY i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_ID_INSTN)
            WHERE PRCLL_ID_PRCLL = @id AND PRCLL_CODE_ACTE_PROCE IS NULL
              AND EXISTS (SELECT 1 FROM v2.INSTANCE AS i WHERE i.INSTN_ID_PRCLL = @id AND i.INSTN_TYPE_INSTANCE = '08')
            """, ct, new SqlParameter("@id", idPc));

    /// <summary>
    /// Ce que ProcedureCollective.Sauve (:2959-2965) recalcule a chaque sauvegarde d'une PC, hors fiche : son etat (recupEtatPC), son type
    /// (recupTypePC) et son acte de saisine (MAJActeSaisine). Pour une sauvegarde faite par un autre geste (l'integration d'une creance,
    /// CreancesPcV2) ; la fiche, elle, les ecrit avec sa propre mise a jour pour les tracer. Une prevention n'a ni etat ni type.
    /// </summary>
    internal static async Task RecalculerAsync(GesteEnCours geste, ProcedureLue p, CancellationToken ct)
    {
        if (!p.Pc) return;
        await geste.EcrireAsync("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ETAT_PC = @etat, PRCLL_TYPE_PC = @type WHERE PRCLL_ID_PRCLL = @id", ct,
            new SqlParameter("@etat", EtatPc(p)), new SqlParameter("@type", TypePc(p)), new SqlParameter("@id", p.Id));
        await ActeSaisineAsync(geste, p.Id, ct);
    }

    /// <summary>recupEtatPC (ProcedureCollective.cs:3189-3229), sur la PC lue : null = colonne NULL (isNull de RIG v2).</summary>
    internal static string EtatPc(ProcedureLue p)
    {
        var cloture = p.CodeCloture ?? "";
        var solution = p.CodeSolution ?? "";
        if (cloture is "CEP" or "FRJDB" or "FSADB") return "5";
        if (p.CodeCloture is not null && p.Cloture is not null && p.Ouverture is null && p.RetablissementProfessionnel is null
            && p.Sauvegarde is null && p.SortieDeCrise is null) return "N";
        if (p.CodeCloture is not null) return cloture == "PCINF" ? "7" : "3";
        if (solution.StartsWith("LIJ", StringComparison.Ordinal) || solution.StartsWith("LJ", StringComparison.Ordinal)
            || solution.StartsWith("ELJ", StringComparison.Ordinal) || solution.StartsWith("CS", StringComparison.Ordinal)) return "2";
        if (p.CodeSolution is not null) return "4";
        if (p.Ouverture is not null) return "1";
        if (p.SortieDeCrise is not null) return "15";
        if (p.Sauvegarde is not null) return "10";
        if (p.RetablissementProfessionnel is not null) return "14";
        // « Si tout est null, PC non ouverte » : le code solution est forcement NULL ici (les branches au-dessus l'ont pris).
        return "N";
    }

    /// <summary>recupTypePC (ProcedureCollective.cs:3236-3266), sur la PC lue.</summary>
    internal static string TypePc(ProcedureLue p)
    {
        var type = "0";
        if (p.Ouverture is { } ouverture)
            type = ouverture < new DateTime(1967, 7, 14) ? "9" : ouverture < new DateTime(1986, 1, 1) ? "6" : "1";
        else if (p.SortieDeCrise is not null) type = "15";
        else if (p.Sauvegarde is not null) type = "10";
        else if (p.RetablissementProfessionnel is not null) type = "14";
        string s1 = p.CodeSolution ?? "", s2 = p.CodeSolution2 ?? "";
        if (s1 is "LIJI" or "LIJIS" || s2 is "LIJI" or "LIJIS" or "ELJ") type = "3";
        else if (s1 is "LJ" or "LJCS" || s2 is "LJ" or "LJCS") type = "2";
        else if (s1 == "LIJIR" || s2 == "LIJIR") type = "5";
        else if (s1 is "LB" or "LBRC") type = "7";
        return type;
    }
}
