using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE CALCUL UNIQUE des EDITIONS d'un evenement de procedure d'une INSTANCE, comme RIG v2 le fait a la validation, puis leur mise
/// dans la file des editions (v2.DEMANDE_EDITION). Plan « RIG v3 100 % fonctionnel », lot 7, 27/11/2026 ; REUNI au lot 20 du
/// plan-0b5d53ce (04/12/2026) avec EditionsEvenement.cs, qui calculait a part les editions des parties : un seul calcul ici, pour la
/// signature des ordonnances (EcrivainOrdonnancesASigner), les injonctions de payer et le suivi IP (EditionsEvenement.CreerAsync), et
/// les ecrans qui ne visent que les destinataires institutionnels (Convocations, Renvoyer, Mise au point des chambres, injonctions
/// ISURV : <see cref="Acteurs.Institutionnels"/>, sans parties -- decision du lot 5 pour ISURV, inchangee).
///
/// SOURCE (ancien RIG, Source\Outils\DLL\RigMetier\JUDICIAIRE) :
///   - EvenementProcedure.CreateDemandeEdition (:2607-2690), branche INSTANCE : le code-barre d'une piece numerisee sans depot
///     (_GetEditionsCodeBarre, :3172-3215, AVANT les maquettes), puis les maquettes CEP_EDITION du code, de type « I » ;
///   - GetAllEditions (:2801-3170), maquette par maquette : sa condition (AnalyseCondition, :3586-3960), son reglage PARAMETRE_EDITION
///     a liste non vide (:2811-2814), ses destinataires par mode (GetDestinatairesEditions, :3217-3402 : « TYPE[,MODE] » par ligne,
///     vide = DI ; modes LS, LR, LRAR, LSLR, LSLRAR, LRLRAR, LSLRLRAR, RMP, MAIL, CFEC ; plusieurs MAIL ou CFEC : la maquette est
///     decoupee ligne par ligne, :2817-2833), LES FILES D'IMPRESSION (:2835-2865 : un lot Amitel « AMI... » cede LOT au lot de
///     substitution PRMED_LOT_SUBSTITUTION et reste le lot Amitel de l'edition ; « USER » = le compte de l'agent en majuscules ;
///     CEPED_AUTRE_PARAMETRE surcharge, :2867-2893), la source (:2895-2918), puis, dans l'ordre de RIG v2 : la LR et son imprime JLR
///     (:2934-2981), la LRAR et son imprime JLRAR (:2983-3040), la lettre simple ou RMP (:3042-3065), le bordereau RMP (:3067-3083),
///     le coffre (:3085-3108), le courriel (:3110-3133) ;
///   - GenereDemandeEdition (:3406-3500) : le lot inactif vide (:3420-3424), le courriel du premier destinataire coche, le coffre et le
///     courriel, le libelle source « <code> - <date> (EP n° <ordre>) » (:3475), et LE DECOUPAGE DES LOTS AMITEL (:3477-3497) : un lot
///     Amitel actif va a l'edition entiere pour une LR ou une LRAR (forceLotAmitel) ou si aucun destinataire coche n'est une boite
///     interne du greffe ou sans adresse ; sinon l'edition est decoupee par destinataire (DecouperDemandeEditionParDestinataire) et
///     chaque destinataire adresse hors boite interne recoit le lot Amitel ;
///   - les destinataires d'une instance (DestinatairesEditionsLot2.RecupDestEditLot2FROMInstance, :1232-1519 : <see cref="ListeAsync"/>,
///     avec <see cref="Acteurs.Parties"/>) : la liste de la PROCEDURE COLLECTIVE liee (RecupDestEditLot2FROMProcedureCollective, :1526-1936 :
///     <see cref="ListePcAsync"/>) et de la PREVENTION liee (FROMPrevention, :1938-2173 : <see cref="ListePreventionAsync"/>), puis chaque
///     partie qui a un numero source (PART_q), son postulant (PART_POq), son plaidant (PART_PLq), le postulant sinon la partie (PART_AVq),
///     q = 1re lettre de sa qualite ; les juridictions exterieures des voies de recours (VREXT), le juge principal et le mediateur
///     (PRINC, MARD), les parties des instances jointes (PART_…J) ; enfin les institutionnels actifs dont la valeur n'est pas deja dans la
///     liste (:1515 ; INST_<type>, :2216-2235), puis les remplacants poses par le geste (DicoEntitesRemplaçantes, :1217-1227) ; un type
///     de maquette est cherche comme GetSpecifiquesActeursJudiciaires (:171-250 : <see cref="Specifiques"/>) ; les envois « MAIL(modele) »
///     et « CFEC(code) » (:3349-3392) posent le modele de courriel (DMNED_EMAIL_TYPE) et le code de depot du coffre (DMNED_CODE_CFECP) ;
///   - LES EVENEMENTS D'UNE PC OU D'UNE PREVENTION (branche PC et prevention, :2661-2688 : <see cref="CalculerPcAsync"/>) : maquettes « P »,
///     puis « B », « J », « C » par annonce BODACC, publicite et casier de l'evenement (sources BODACC, PUBLICITE, CJ), sur la liste de la PC
///     ou de la prevention, conditions de DepotsPcV2.Condition ;
///   - le decoupage par destinataire (Edition\DemandeEdition.DecouperDemandeEditionParDestinataire, :2725-2800) : <see cref="Decouper"/>.
///
/// CE QUE LE CALCUL NE REPREND PAS -- une maquette qui en a besoin n'est pas creee et est NOMMEE (Calcul.Manques) ; l'ecran qui refuse
/// tout le geste (signature, citation...) prend Calcul.NonRepris, EditionsEvenement le redit dans son message :
///   - les conditions qu'aucun appelant ne lit : sur une instance, autres que NA, NP, AS, AC et, quand l'appelant les a lus
///     (Instance.Exterieure, Instance.PcOuPrevention), IE et, sans PC ni prevention, PM, PP, RC, NI, RM, EX, LS, L9 ; sur une PC, IE
///     (DepotsPcV2.Condition) ;
///   - le groupe d'impression (ValiderNumGroupeParImprimante, a la validation du tableau) et les numeros de LRAR (NUMLRAR) que le
///     tableau des editions attribue ; la mise en page du document (moteur d'editions) : hors du plan.
/// Une maquette d'instance de source BODACC, PUBLICITE ou CJ (sans annonce, publicite ni casier) est refusee comme RIG v2 la refuse
/// (« La valeur Numero Source de l'Entite source n'est pas valide ! », :2913) : un parametrage a corriger, pas un manque de la V3.
/// </summary>
// fix-ok: pas un correctif -- lot 20 du plan-0b5d53ce (04/12/2026) : les deux calculs d'editions d'un evenement (celui-ci, lot 7, et
// EditionsEvenement.cs, lot 8) sont reunis en un seul ; cause de depart mesuree : chacun nommait NON REPRIS ce que l'autre faisait.
internal static class EditionsEvenementV2
{
    /// <summary>Un destinataire de la liste LISTE_ENTITE_DESTINATION (DestinatairesEditionsLot2.ENTITE, ses attributs XML).</summary>
    internal sealed class Destinataire
    {
        public string ParDefaut { get; set; } = "0";
        public string Code { get; init; } = "";
        public string Valeur { get; init; } = "";
        public string Libelle { get; init; } = "";
        public string Adresse { get; init; } = "";
        public string Email { get; init; } = "";
        public string NomCoffre { get; init; } = "";
        public string Cle { get; init; } = "";
        /// <summary>PAYS : « FRA » par defaut (le constructeur d'ENTITE, :308) ; ADRBS_PAYS de son adresse quand RIG v2 la lit (un
        /// mandataire, :1643, vide si la colonne l'est).</summary>
        public string Pays { get; init; } = "FRA";
        /// <summary>Hors de France, d'Andorre et de Monaco (IsPaysEtranger, DemandeEditionPourServices.cs:101-113).</summary>
        public bool Etranger => Pays is not ("FRA" or "AND" or "MDA" or "");
        /// <summary>LRAR_ETRANGER_AU_GREFFE_DESACTIVE : le greffe laisse a la file Amitel les recommandes vers l'etranger ; faux par defaut (:337-340).</summary>
        public bool EtrangerParAmitel { get; init; }
        /// <summary>REFERENCE_DESTINATAIRE (un mandataire : GRRPC_NUMERO_INTERNE, :1647, :2009) ; null : absent, comme le serialiseur de
        /// RIG v2 omet un attribut nul.</summary>
        public string? Reference { get; init; }
        /// <summary>IS_BOITE_INTERNE_GREFFE : l'adresse a un type special (toque, case, boite du greffe : ADRBS_TYPE_SPECIAL, :1286) ;
        /// le decoupage des lots Amitel le lit (GenereDemandeEdition, :3480). Hors de la liste XML.</summary>
        public bool BoiteInterne { get; init; }
        /// <summary>LIBENTITE : la fonction d'un dirigeant (DRGPC_FONCTION_DIRIGEANT, :1720, :1749), vide sinon.</summary>
        public string Libentite { get; init; } = "";
        /// <summary>MODELE_MAIL : le modele de courriel d'un envoi « MAIL(modele) » qui existe (EMAIL_MODEL, :3352-3363) ; il donne
        /// DMNED_EMAIL_TYPE a l'edition par courriel (:3454-3456). Null : absent de la liste.</summary>
        public string? ModeleMail { get; set; }
        /// <summary>CODE_DEPOT_COFFRE : le code de depot d'un envoi « CFEC(code) » (DEMAT_CFEC_PARAMETRAGE.CFECP_CODE, :3372-3385) ; il donne
        /// DMNED_CODE_CFECP a l'edition au coffre (:3446-3448). Null : absent de la liste.</summary>
        public string? CodeDepotCoffre { get; set; }
        /// <summary>Le coffre-fort est actif sans que la maquette le demande : un destinataire SANS mode d'envoi (« MDJ;LIQ ») qui a un coffre y recoit aussi l'edition, imprimee
        /// (ENTITE.ICoffreFortIsActif, DestinatairesEditionsLot2.cs:489-496) ; « MDJ,LS » l'exclut. RIG_DEV : 3801_JC_CONV_GAL et 3801_DEMANDAVISMJ (sans mode) au coffre
        /// a chaque fois (736 sur 736), 3801_CCREAN_CONV_MDJ (« LS ») jamais (416 sur 416). Lot 38 du plan-9ec7f16d.</summary>
        public bool CoffreOuvert { get; set; }

        /// <summary>Pour un courrier recommande, ce que l'agent garde a ce destinataire : <see cref="SansImprime"/> (la lettre sans l'imprime de La Poste), <see cref="ImprimeSeul"/>, ou les deux (vide).
        /// RIG v2 les coche separement (lot 38 du plan-9ec7f16d).</summary>
        public string Volet { get; set; } = "";
        internal const string SansImprime = "sans imprimé", ImprimeSeul = "imprimé seul";

        /// <summary>« Code barre » au document interne : le seul code barre a coller sur la piece, que l'agent coche meme pour un code qui n'en porte pas (RIG_DEV : CONVARA, VCONFP, NGFRJ, PVAUDPC...).</summary>
        internal const string CodeBarre = "code barre";

        /// <summary>Le document interne (CreateEntiteXMLDestinataireDocumentInterne, DestinatairesEditionsLot2.cs:136-153).</summary>
        public bool EstDocumentInterne => Code.Length == 0 && Valeur.Length == 0 && Libelle.Length == 0 && Adresse.Length == 0;

        public Destinataire Copie() => (Destinataire)MemberwiseClone();

        /// <summary>Le meme sous un autre code (les parties d'une instance jointe, « PART_D » devenu « PART_DJ », :1494).</summary>
        public Destinataire AvecCode(string code) => new()
        {
            ParDefaut = ParDefaut, Code = code, Valeur = Valeur, Libelle = Libelle, Adresse = Adresse, Email = Email, NomCoffre = NomCoffre, Cle = Cle,
            Pays = Pays, EtrangerParAmitel = EtrangerParAmitel, Reference = Reference, BoiteInterne = BoiteInterne, Libentite = Libentite, ModeleMail = ModeleMail, CodeDepotCoffre = CodeDepotCoffre, CoffreOuvert = CoffreOuvert,
        };
    }

    /// <summary>Une demande d'edition calculee, avant son ecriture : ses parametres (ListeParametre), ses destinataires, et les
    /// colonnes que le geste pose encore apres le calcul (<see cref="Colonnes"/>, ecrites en dernier).</summary>
    internal sealed class Edition
    {
        public SortedDictionary<string, string> Parametres { get; init; } = new(StringComparer.Ordinal);
        public List<Destinataire> Destinataires { get; init; } = [];
        public bool Impression { get; set; }
        public bool Coffre { get; set; }
        /// <summary>L'envoi par courriel (GenereDemandeEdition, EnvoiMail : DMNED_ENVOI_PAR_MAIL).</summary>
        public bool Courriels { get; set; }
        /// <summary>Le courriel du premier destinataire coche AU CALCUL (GenereDemandeEdition, :3433-3438).</summary>
        public string? Courriel { get; set; }
        public string? LibelleSource { get; set; }
        /// <summary>Le type de generation impose (CreateDemandeEdition(idDemande, eTypeGeneration...)) ; null : celui du parametre.</summary>
        public string? TypeGeneration { get; init; }
        /// <summary>Le libelle pose APRES les parametres (le KBIS de la citation) ; null : LIBELLE_DOCUMENT.</summary>
        public string? LibelleImpose { get; init; }
        /// <summary>Vrai : la demande n'a pas de liste LISTE_ENTITE_DESTINATION, comme une edition que RIG v2 cree sans destinataire
        /// (les listes BODACC de PROC_GESTBOD, OPE_LST_LISTE_REJ.cs:114-119 : EcrivainPublicationsBodacc) ; pose apres le calcul par les
        /// injonctions (InjonctionsIsurv.cs : l'ordonnance et les editions du code affaire n'en ont pas dans RIG_DEV).</summary>
        // fix-ok: cause mesuree dans RIG_DEV le 03/12/2026 (lot 5, plan-0b5d53ce) -- sur les 5 176 ordonnances et 569 editions d'evenement
        // des demandes OPE filles d'ISURV depuis 2023, 0 porte une partie (PART_) et 99 % n'ont pas de LISTE_ENTITE_DESTINATION : le
        // parametre « parties » de CalculerAsync, ajoute au passage precedent, est retire ; l'injonction pose ce drapeau apres le calcul.
        public bool SansListeDestinataires { get; set; }
        /// <summary>Le destinataire de l'edition une fois decoupee (DMNED_CODE_ENTITE_DESTINATAIRE et suivantes : <see cref="Decouper"/>,
        /// ou le decoupage des lots Amitel) ; null : une edition a liste, encore a decouper.</summary>
        public Destinataire? Cible { get; set; }
        /// <summary>DMNED_LOT de l'edition : null sans lot, « » pour un lot parametre qui n'est pas un lot actif (« Si le LOT parametre
        /// n'existe pas, le supprimer », GenereDemandeEdition :3420-3424), sinon le lot (Amitel compris).</summary>
        public string? Lot { get; set; }
        /// <summary>DMNED_NUM_ORDRE_GROUPE (l'ordre des editions de la signature, OPE_LISTE_ORDONNANCES.cs:2911-3060) ; null sinon.</summary>
        public int? OrdreGroupe { get; set; }
        public Dictionary<string, object?> Colonnes { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string Libelle => LibelleImpose ?? (Parametres.TryGetValue("LIBELLE_DOCUMENT", out var l) ? l : "");

        /// <summary>Le type de document (TYPE_DOCUMENT = PRMED_CODE_DOCUMENT, sinon CODE_DOCUMENT de la liste, que getParametreCs pose
        /// sur la meme colonne) ; null s'il n'y en a pas.</summary>
        public string? TypeDocument => Parametres.GetValueOrDefault("TYPE_DOCUMENT") is { Length: > 0 } t ? t
                                     : Parametres.GetValueOrDefault("CODE_DOCUMENT") is { Length: > 0 } c ? c : null;

        /// <summary>Une copie, ses parametres et ses destinataires copies (DemandeEdition.Copie).</summary>
        public Edition Copie()
        {
            var e = new Edition
            {
                Parametres = new SortedDictionary<string, string>(Parametres, StringComparer.Ordinal),
                Destinataires = [.. Destinataires.Select(d => d.Copie())], Impression = Impression, Coffre = Coffre, Courriels = Courriels,
                Courriel = Courriel, LibelleSource = LibelleSource, TypeGeneration = TypeGeneration, LibelleImpose = LibelleImpose,
                SansListeDestinataires = SansListeDestinataires, Cible = Cible?.Copie(), Lot = Lot, OrdreGroupe = OrdreGroupe,
            };
            foreach (var (k, v) in Colonnes) e.Colonnes[k] = v;
            return e;
        }
    }

    /// <summary>L'instance de l'evenement : ce que CreateDemandeEdition et AnalyseCondition en lisent. <see cref="Exterieure"/> et
    /// <see cref="PcOuPrevention"/> : lus par l'appelant (null : la condition qui en depend n'est pas reprise).</summary>
    internal sealed record Instance(int Id, string Role, string? NumeroSource, string? NatureAffaire, string? NatureParticuliere,
                                    string? ActeSaisine)
    {
        /// <summary>IsIPOppositionGreffeExterieur (condition IE) : EditionsEvenement.OppositionExterieureAsync.</summary>
        public bool? Exterieure { get; init; }
        /// <summary>L'instance est liee a une procedure collective ou a une prevention (INSTN_ID_PRCLL, INSTN_ID_PREVE).</summary>
        public bool? PcOuPrevention { get; init; }
    }

    /// <summary>L'evenement : son code, son numero source, sa date, son numero d'ordre (null : « EP sans n° ordre »), sa piece ;
    /// <see cref="Id"/> : son identifiant (ses depots, pour la source DEPOT_PC et le code-barre).</summary>
    internal sealed record Evenement(string Code, string NumeroSource, DateTime? Date, short? NumOrdre, bool AvecPieceNumerisee)
    {
        public int? Id { get; init; }
    }

    /// <summary>Ce que le calcul n'a pas repris : la phrase du refus d'un ecran (« Le destinataire « D » de l'édition X ») et celle du
    /// message d'EditionsEvenement (« le destinataire « D,LRAR » de l'édition X »).</summary>
    internal sealed record Manque(string Phrase, string Bilan)
    {
        /// <summary>Vrai : <see cref="Phrase"/> est le message entier d'un refus que RIG v2 opposerait aussi (une maquette mal parametree),
        /// et non une maquette que la V3 ne reprend pas.</summary>
        public bool Complet { get; init; }

        /// <summary>Le texte du refus d'un ecran qui refuse tout le geste (<paramref name="objet"/> : « la signature », « le renvoi »).</summary>
        public string Refus(string objet) => Complet ? Phrase : NonReprisTexte(Phrase, objet);
    }

    /// <summary>Le calcul : les editions, ou ce que la V3 ne reprend pas (le geste refuse avec ce texte).</summary>
    internal sealed record Calcul(IReadOnlyList<Edition> Editions, string? NonRepris)
    {
        /// <summary>Toutes les maquettes non reprises (le calcul partiel d'EditionsEvenement : les autres sont creees).</summary>
        public IReadOnlyList<Manque> Manques { get; init; } = [];
    }

    /// <summary>Les destinataires que le calcul met dans la liste (RecupDestEditLot2FROMInstance) : <see cref="Parties"/>, les acteurs
    /// de l'instance (parties et leurs mandataires) en plus des institutionnels ; <see cref="Remplacants"/>, ceux que le geste
    /// substitue a ceux de leur code ; <see cref="CodeBarre"/>, le code-barre de la piece numerisee (_GetEditionsCodeBarre).</summary>
    internal sealed record Acteurs(bool Parties, IReadOnlyList<EditionsEvenement.Remplacant>? Remplacants = null, bool CodeBarre = false)
    {
        /// <summary>Les seuls destinataires institutionnels (Convocations, Renvoyer, injonctions ISURV : leur comportement d'avant).</summary>
        internal static readonly Acteurs Institutionnels = new(false);
    }

    private const string LotsParametres = ";LOT;LOT_LR;LOT_ILR;LOT_LRAR;LOT_ILRAR;";

    // Les codes de partie que GetSpecifiquesActeursJudiciaires sait trouver (:173-197) ; ceux des instances jointes (…J) a part.
    private static readonly HashSet<string> CodesParties = new(StringComparer.Ordinal)
        { "D", "AVD", "POD", "PLD", "F", "AVF", "POF", "PLF", "I", "AVI", "POI", "PLI" };
    private static readonly HashSet<string> CodesJoints = new(StringComparer.Ordinal)
        { "DJ", "AVDJ", "PLIJ", "PODJ", "PLDJ", "FJ", "AVFJ", "POFJ", "PLFJ", "IJ", "AVIJ", "POIJ" };

    /// <summary>Les editions de l'evenement <paramref name="eve"/> de l'instance <paramref name="inst"/>, aux seuls destinataires
    /// institutionnels (le comportement des ecrans du lot 7 : une piece numerisee refuse) ; <paramref name="objet"/> nomme le geste
    /// dans le refus (« la citation », « le renvoi ») : a faire dans RIG v2.</summary>
    internal static Task<Calcul> CalculerAsync(GesteEnCours geste, Instance inst, Evenement eve, string objet, CancellationToken ct)
        => eve.AvecPieceNumerisee
            ? Task.FromResult(new Calcul([], NonReprisTexte($"Le code-barre de la pièce numérisée de l'événement {eve.Code}", objet)))
            : CalculerAsync(geste, inst, eve, objet, ct, Acteurs.Institutionnels);

    private static string NonReprisTexte(string quoi, string objet) => $"{quoi} n'est pas repris par RIG v3 : rien n'est enregistré, faire {objet} dans RIG v2.";

    /// <summary>Les editions de l'evenement (voir l'en-tete), avec les destinataires <paramref name="acteurs"/>.
    /// <paramref name="toutOuRien"/> : la premiere maquette non reprise arrete le calcul (Calcul.NonRepris, aucune edition) ; sinon
    /// elle est seulement nommee (Calcul.Manques) et les autres sont calculees.</summary>
    internal static async Task<Calcul> CalculerAsync(GesteEnCours geste, Instance inst, Evenement eve, string objet, CancellationToken ct,
                                                     Acteurs acteurs, bool toutOuRien = true)
    {
        var destinataires = await ListeAsync(geste, inst, acteurs, ct);
        // Les acteurs de la liste (AnalyseCondition « AC », :2632-2636) : ses codes hors institutionnels, quand la liste est complete.
        var codes = acteurs.Parties ? destinataires.Select(e => e.Code).Where(c => !c.StartsWith("INST_", StringComparison.Ordinal)).ToHashSet() : null;
        var contexte = new Contexte(geste, eve, acteurs, destinataires, await TypesInstitutionnelsAsync(geste, ct), await LotsActifsAsync(geste, ct),
                                    geste.Agent.CompteWindows.ToUpperInvariant(), inst.Role, inst.NumeroSource ?? "",
                                    c => (Condition(c, inst, out var terme, codes), terme));
        var editions = new List<Edition>();
        await CodeBarreAsync(contexte, editions, ct);
        var manques = new List<Manque>();
        if (await GroupeAsync(contexte, "I", editions, manques, toutOuRien, ct) is { } nr)
            return new Calcul([], nr.Refus(objet)) { Manques = [nr] };
        return new Calcul(editions, null) { Manques = manques };
    }

    /// <summary>La procedure collective ou la prevention qui porte un evenement (branche PROCEDURE_COLLECTIVE / PREVENTION de
    /// CreateDemandeEdition, :2661-2688) : son id, son numero (NumeroRole : PRCLL_NUM_PC, PREVE_NUM_PRV), son numero source, et ce que ses
    /// conditions lisent (DepotsPcV2.ContexteAsync / ContextePreventionAsync).</summary>
    internal sealed record Procedure(int Id, bool Prevention, string Numero, string NumeroSource, DepotsPcV2.ContextePc Contexte);

    /// <summary>
    /// LES EDITIONS D'UN EVENEMENT DE PROCEDURE COLLECTIVE OU DE PREVENTION (CreateDemandeEdition, branche PC et prevention, :2661-2688) :
    /// le code-barre de sa piece numerisee sans depot, puis les maquettes de type « P » ; pour chacune de ses annonces BODACC (v2.BODACC,
    /// BDCCR_ID_EVNPR), les maquettes « B », source BODACC ; pour chacune de ses publicites (v2.PUBLICITE, PBLCT_ID_EVNPR), les maquettes
    /// « J », source PUBLICITE, le journal (INST_JAL) restreint a celui de la publicite (GetSpecifiquesActeursJudiciaires, strDestJAL,
    /// :226-235) ; pour chacun de ses casiers (v2.CASIER_JUDICIAIRE, CSRJD_ID_EVNPR), les maquettes « C », source CJ. Les destinataires : la
    /// liste de la PC (<see cref="ListePcAsync"/>) ou de la prevention (<see cref="ListePreventionAsync"/>) ; les conditions :
    /// DepotsPcV2.Condition. Une maquette que la V3 ne lit pas est nommee (Calcul.Manques), les autres sont calculees.
    /// </summary>
    internal static async Task<Calcul> CalculerPcAsync(GesteEnCours geste, Procedure pc, Evenement eve, CancellationToken ct)
    {
        var destinataires = pc.Prevention ? await ListePreventionAsync(geste, pc.Id, ct) : await ListePcAsync(geste, pc.Id, ct);
        var x = new Contexte(geste, eve, new Acteurs(Parties: true, CodeBarre: eve.AvecPieceNumerisee), destinataires, await TypesInstitutionnelsAsync(geste, ct),
                             await LotsActifsAsync(geste, ct), geste.Agent.CompteWindows.ToUpperInvariant(), pc.Numero, pc.NumeroSource,
                             c => (DepotsPcV2.Condition(c, pc.Contexte), c.Trim()));
        var editions = new List<Edition>();
        var manques = new List<Manque>();
        await CodeBarreAsync(x, editions, ct);
        await GroupeAsync(x, "P", editions, manques, toutOuRien: false, ct);
        if (eve.Id is { } idEve)
            // fix-ok: cle (lot 37, 08/12/2026) -- la cle de v2.BODACC est BDCCR_ID_BDCRC (colonne identite de RIG_DEV, comme BodaccV2.cs:340),
            // pas « BDCCR_ID_BDCCR » : trier par « {colonne}_ID_{colonne} » rendait l'erreur SQL 207 a tout depot PC dont le code pose une annonce
            // BODACC (mesure sur la copie de dev : 4PROJREP, POST PROC_DEP en 500) ; le banc ne la voyait pas, son v2.BODACC porte une cle
            // BDCCR_ID_BDCCR qui n'existe pas dans RIG v2 (Jeux/PROC_DCA.sql:238).
            foreach (var (type, table, colonne, cle, source, destJal) in new[]
                     {
                         ("B", "v2.BODACC", "BDCCR", "BDCCR_ID_BDCRC", "BDCCR_NUMERO_SOURCE", (string?)null),
                         ("J", "v2.PUBLICITE", "PBLCT", "PBLCT_ID_PBLCT", "PBLCT_NUMERO_SOURCE", "PBLCT_DESTINATAIRE"),
                         ("C", "v2.CASIER_JUDICIAIRE", "CSRJD", "CSRJD_ID_CSRJD", "CSRJD_NUMERO_SOURCE", null),
                     })
            {
                var col = await RelancesRsurv.ColonnesAsync(geste, table, ct);
                if (!Toutes(col, colonne + "_ID_EVNPR", source, cle)) continue;
                var lignes = new List<(string Source, string Jal)>();
                await using (var r = await geste.LireAsync($"""
                    SELECT {source}, {(destJal is not null && col.Contains(destJal) ? destJal : "CAST(NULL AS varchar(20))")}
                    FROM {table} WHERE {colonne}_ID_EVNPR = @e ORDER BY {cle}
                    """, ct, new SqlParameter("@e", idEve)))
                    while (await r.ReadAsync(ct)) lignes.Add((FormeLigne.Texte(r, source), r.IsDBNull(1) ? "" : FormeLigne.Texte(r, destJal!)));
                foreach (var (valeur, jal) in lignes)
                    await GroupeAsync(x with { SourceAnnexe = valeur, DestJal = jal }, type, editions, manques, toutOuRien: false, ct);
            }
        return new Calcul(editions, null) { Manques = manques };
    }

    /// <summary>_GetEditionsCodeBarre (:3172-3215), AVANT les maquettes (:2643) : sur demande de l'appelant, pour un evenement sans depot.</summary>
    private static async Task CodeBarreAsync(Contexte x, List<Edition> editions, CancellationToken ct)
    {
        var eve = x.Eve;
        if (!x.Acteurs.CodeBarre || (eve.Id is { } idEve && await DeposeAsync(x.Geste, idEve, ct))
            || await ReglageAsync(x.Geste, "CODE_BARRE", ct) is not { } codeBarre)
            return;
        var p = new SortedDictionary<string, string>(codeBarre.Parametres, StringComparer.Ordinal)
        {
            ["VALEUR_ENTITE_SOURCE"] = eve.NumeroSource,
            ["ENTITE_SOURCE"] = EntiteSource(x.Role, codeBarre.Parametres.GetValueOrDefault("LIBELLE_DOCUMENT", "")),
            ["LIBELLE_DOCUMENT"] = $"Code barre : {eve.Code} du {(eve.Date is { } j ? j.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "")}",
        };
        var calculees = Generer(x, p, Liste([], x.Parents), codeBarre.Impression, coffre: false, courriel: false, lotAmitel: null, forceLotAmitel: false);
        foreach (var e in calculees) e.Colonnes["DMNED_CODE_CFECP"] = codeBarre.CodeCfecp;
        editions.AddRange(calculees);
    }

    /// <summary>GetAllEditions (:2801-3170) sur les maquettes CEP_EDITION du code de l'evenement de type <paramref name="typeEp"/>, la cle
    /// repartant de 1 (:2806) ; la premiere maquette non reprise est rendue si <paramref name="toutOuRien"/>, sinon nommee dans
    /// <paramref name="manques"/>.</summary>
    private static async Task<Manque?> GroupeAsync(Contexte x, string typeEp, List<Edition> editions, List<Manque> manques, bool toutOuRien,
                                                   CancellationToken ct)
    {
        var maquettes = new List<(string CodeEdition, string Desti, string Condition, string Autres)>();
        var colCep = await RelancesRsurv.ColonnesAsync(x.Geste, "v2.CEP_EDITION", ct);
        string C(string col) => colCep.Contains(col) ? col : $"CAST(NULL AS varchar(max)) AS {col}";
        await using (var r = await x.Geste.LireAsync($"""
            SELECT CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, {C("CEPED_CONDITION")}, {C("CEPED_AUTRE_PARAMETRE")}
            FROM v2.CEP_EDITION WHERE CEPED_CODE_EVE_PRO = @c AND CEPED_TYPE_EP = @t ORDER BY CEPED_ID_CEPED
            """, ct, new SqlParameter("@c", x.Eve.Code), new SqlParameter("@t", typeEp)))
            while (await r.ReadAsync(ct))
                // Le meme reglage saisi deux fois (2ETAT, « Duplicata BODACC » : lignes 660 et 890 de RIG_DEV) ne fait qu'une edition : aucune demande de RIG_DEV n'en a deux (lot 38 du plan-9ec7f16d).
                if ((FormeLigne.Texte(r, "CEPED_CODE_EDITION").Trim(), FormeLigne.Texte(r, "CEPED_DESTI_MODE_ENVOI"), FormeLigne.Texte(r, "CEPED_CONDITION"), FormeLigne.Texte(r, "CEPED_AUTRE_PARAMETRE")) is var reglage
                    && !maquettes.Contains(reglage)) maquettes.Add(reglage);
        var cle = new Compteur();
        foreach (var m in maquettes)
        {
            var calculees = new List<Edition>();
            var manque = await MaquetteAsync(x, m.CodeEdition, m.Desti, m.Condition, m.Autres, calculees, cle, ct);
            if (manque is null) { editions.AddRange(calculees); continue; }
            if (toutOuRien) return manque;
            manques.Add(manque);
        }
        return null;
    }

    /// <summary>Le compteur « cle » de GetAllEditions (:2806), de 1 en 1 sur toutes les maquettes d'un groupe.</summary>
    private sealed class Compteur
    {
        public int Valeur { get; private set; } = 1;
        public int Suivant() => Valeur++;
    }

    /// <summary>Ce que le calcul d'une maquette lit une fois pour toutes : l'entite parente (son numero de role <see cref="Role"/>, son
    /// numero source <see cref="SourceParent"/>, sa condition <see cref="Cond"/> : remplie ou non, null si la V3 ne la lit pas, et le terme
    /// en cause), sa liste de destinataires, et pour une annonce, une publicite ou un casier (<see cref="SourceAnnexe"/>, ValeurEntiteNumSource
    /// de GetAllEditions) le journal de la publicite (<see cref="DestJal"/>, strDestJAL).</summary>
    private sealed record Contexte(GesteEnCours Geste, Evenement Eve, Acteurs Acteurs, IReadOnlyList<Destinataire> Parents,
                                   IReadOnlySet<string> Types, HashSet<string>? LotsActifs, string Compte, string Role, string SourceParent,
                                   Func<string, (bool? Remplie, string Terme)> Cond)
    {
        public string? SourceAnnexe { get; init; }
        public string DestJal { get; init; } = "";
        public string LibelleSource => $"{Eve.Code}{(Eve.Date is { } d ? " - " + d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "")}"
                                     + (Eve.NumOrdre is { } n ? $" (EP n° {n})" : " (EP sans n° ordre)");
    }

    /// <summary>Une maquette (GetAllEditions, :2808-3133) ; ce qui n'est pas repris, null sinon.</summary>
    private static async Task<Manque?> MaquetteAsync(Contexte x, string codeEdition, string desti, string condition, string autres,
        List<Edition> editions, Compteur cle, CancellationToken ct)
    {
        var eve = x.Eve;
        var (remplieOuNon, terme) = x.Cond(condition);
        if (remplieOuNon is not { } remplie)
            return new($"La condition « {condition.Trim()} » de l'édition {codeEdition}",
                       $"l'édition {codeEdition} de l'événement {eve.Code} (condition « {terme} » non reprise)");
        if (!remplie) return null;
        if (await ReglageAsync(x.Geste, codeEdition, ct) is not { } reglage) return null;        // :2813
        if (reglage.Parametres.Count == 0) return null;                                          // :2814

        // GetDestinatairesEditions (:3217-3402).
        var lignes = (desti.Length == 0 ? "DI" : desti.Replace("\r\n", ";", StringComparison.Ordinal)).Split(';');
        var dico = new Dictionary<string, List<Destinataire>>
            { ["SIMPLE"] = [], ["LR"] = [], ["LRAR"] = [], ["RMP"] = [], ["COFFRE"] = [], ["EMAIL"] = [] };
        int courriels = 0, coffres = 0;
        foreach (var ligne in lignes)
        {
            var morceaux = ligne.Split(',');
            var type = morceaux[0].Trim();
            var mode = morceaux.Length == 2 ? morceaux[1].Trim() : "LS";
            if (type.Length == 0) continue;
            if (type == "DI")
            {
                // Le document interne coche dans la liste du mode (SetDocumentInterneVisibility(true), :3247-3291).
                foreach (var liste in ListesDocumentInterne(mode)) Cocher(dico[liste]);
                continue;
            }
            if (Specifiques(x, type) is not { } specifiques)
                return new($"Le destinataire « {type} » de l'édition {codeEdition}", $"le destinataire « {ligne.Trim()} » de l'édition {codeEdition}");
            if (morceaux.Length == 1) foreach (var e in specifiques) e.CoffreOuvert = e.NomCoffre.Length > 0;
            foreach (var envoi in mode.Split('-'))
            {
                switch (envoi)
                {
                    case "LS": Ajouter(dico["SIMPLE"], specifiques); break;
                    case "LR": Ajouter(dico["LR"], specifiques); break;
                    case "LRAR": Ajouter(dico["LRAR"], specifiques); break;
                    case "LSLR": Ajouter(dico["SIMPLE"], specifiques); Ajouter(dico["LR"], specifiques); break;
                    case "LSLRAR": Ajouter(dico["SIMPLE"], specifiques); Ajouter(dico["LRAR"], specifiques); break;
                    case "LRLRAR": Ajouter(dico["LR"], specifiques); Ajouter(dico["LRAR"], specifiques); break;
                    case "LSLRLRAR": Ajouter(dico["SIMPLE"], specifiques); Ajouter(dico["LR"], specifiques); Ajouter(dico["LRAR"], specifiques); break;
                    case "RMP": Ajouter(dico["SIMPLE"], specifiques); Ajouter(dico["RMP"], specifiques); break;
                    case "MAIL":
                        Ajouter(dico["SIMPLE"], specifiques.Where(e => e.Email.Length == 0));
                        Ajouter(dico["EMAIL"], specifiques.Where(e => e.Email.Length > 0));
                        courriels++;
                        break;
                    case "CFEC":
                        Ajouter(dico["SIMPLE"], specifiques.Where(e => e.NomCoffre.Length == 0));
                        Ajouter(dico["COFFRE"], specifiques.Where(e => e.NomCoffre.Length > 0));
                        coffres++;
                        break;
                    default:
                        // « MAIL(modele) » (:3349-3369) : comme MAIL, le modele pose sur les destinataires a courriel s'il existe (EMAIL_MODEL) ;
                        // « CFEC(code) » (:3370-3392) : comme CFEC, le code de depot (DEMAT_CFEC_PARAMETRAGE) pose sur ceux qui ont un coffre.
                        if (envoi.StartsWith("MAIL(", StringComparison.Ordinal))
                        {
                            if (Parentheses(envoi) is { } modele && await ExisteAsync(x.Geste, "v2.EMAIL_MODEL", "EMAILMOD_TYPE", modele, ct) is not null)
                                foreach (var e in specifiques.Where(e => e.Email.Length > 0)) e.ModeleMail = modele;
                            Ajouter(dico["SIMPLE"], specifiques.Where(e => e.Email.Length == 0));
                            Ajouter(dico["EMAIL"], specifiques.Where(e => e.Email.Length > 0));
                            courriels++;
                        }
                        else if (envoi.StartsWith("CFEC(", StringComparison.Ordinal))
                        {
                            Ajouter(dico["SIMPLE"], specifiques.Where(e => e.NomCoffre.Length == 0));
                            Ajouter(dico["COFFRE"], specifiques.Where(e => e.NomCoffre.Length > 0));
                            if (Parentheses(envoi) is { } depot && await ExisteAsync(x.Geste, "v2.DEMAT_CFEC_PARAMETRAGE", "CFECP_CODE", depot, ct) is { } cfecp)
                                foreach (var e in specifiques.Where(e => e.NomCoffre.Length > 0)) e.CodeDepotCoffre = cfecp;
                            coffres++;
                        }
                        break;                                                                   // un autre mode : rien (le switch de RIG v2)
                }
            }
        }
        // Decoupage (:2817-2833) : plusieurs MAIL ou CFEC, une maquette par ligne.
        if (courriels > 1 || coffres > 1)
        {
            foreach (var ligne in lignes)
                if (await MaquetteAsync(x, codeEdition, ligne, condition, autres, editions, cle, ct) is { } nr) return nr;
            return null;
        }

        // Les lots (:2835-2865) : un lot Amitel est garde a part ; LOT prend alors le lot de substitution ; « USER » = le compte.
        var p = new SortedDictionary<string, string>(reglage.Parametres, StringComparer.Ordinal);
        var amitel = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var nom in LotsParametres.Trim(';').Split(';'))
            if (p.GetValueOrDefault(nom, "").StartsWith("AMI", StringComparison.Ordinal))
            {
                amitel[nom] = p[nom];
                if (nom == "LOT") p["LOT"] = reglage.LotSubstitution;
            }
        foreach (var nom in LotsParametres.Trim(';').Split(';'))
            if (p.ContainsKey(nom)) p[nom] = p[nom].Replace("USER", x.Compte, StringComparison.Ordinal);
        // CEPED_AUTRE_PARAMETRE (:2867-2893).
        foreach (var autre in autres.Split(';'))
        {
            var paire = autre.Split('=');
            if (paire.Length != 2) continue;
            if (LotsParametres.Contains(";" + paire[0] + ";", StringComparison.Ordinal))
            {
                if (paire[1].StartsWith("AMI", StringComparison.Ordinal)) amitel[paire[0]] = paire[1];
                else
                {
                    p[paire[0]] = paire[1].Replace("USER", x.Compte, StringComparison.Ordinal);
                    amitel.Remove(paire[0]);
                }
            }
            else p[paire[0]] = paire[1];
        }
        // La source (:2895-2918).
        var source = p.GetValueOrDefault("CODE_ENTITE_SOURCE", "");
        switch (source)
        {
            case "EVT_PROC": p["VALEUR_ENTITE_SOURCE"] = eve.NumeroSource; break;
            case "DEPOT_PC":
                if (eve.Id is { } idEve && await DepotUniqueAsync(x.Geste, idEve, ct) is { } depot) p["VALEUR_ENTITE_SOURCE"] = depot;
                break;
            case "INSTANCE" or "PROC_COLL" or "PREVENTION" or "MESURE": p["VALEUR_ENTITE_SOURCE"] = x.SourceParent; break;
            case "BODACC" or "PUBLICITE" or "CJ":
                // ValeurEntiteNumSource (:2911-2917) : l'annonce, la publicite ou le casier dont la maquette est l'edition ; sans eux, RIG v2
                // leve « La valeur Numero Source de l'Entite source n'est pas valide ! » : une maquette mal parametree, que la V3 nomme.
                if (x.SourceAnnexe is not { Length: > 0 } annexe)
                    return new($"L'édition {codeEdition} de l'événement {eve.Code} a la source « {source} » sans annonce BODACC, publicité ni casier : " +
                               "RIG v2 la refuse aussi (« La valeur Numero Source de l'Entite source n'est pas valide ! », EvenementProcedure.cs:2913). " +
                               "Faites corriger le paramétrage de l'édition (CEP_EDITION) ; rien n'est enregistré.",
                               $"l'édition {codeEdition} (source « {source} » sans annonce, publicité ni casier : RIG v2 la refuse aussi)") { Complet = true };
                p["VALEUR_ENTITE_SOURCE"] = annexe;
                break;
        }
        // L'entite source, au mot pres et sans echappement, comme RIG v2 la concatene (:2921).
        p["ENTITE_SOURCE"] = EntiteSource(x.Role, p.GetValueOrDefault("LIBELLE_DOCUMENT", ""));
        var force = p.GetValueOrDefault("MODE_ENVOI", "") is "LR" or "LRAR";                      // ModeEnvoiFORCE (:2924-2929)
        if (!force) p["MODE_ENVOI"] = "EMISSION_SIMPLE";

        // La LR et son imprime JLR (:2934-2981).
        if (dico["LR"].Count > 0)
        {
            var lotAmitel = amitel.GetValueOrDefault("LOT_LR");
            var l = new SortedDictionary<string, string>(p, StringComparer.Ordinal)
            {
                ["TYPE_DOCUMENT"] = reglage.CodeDocument, ["LOT"] = p.GetValueOrDefault("LOT_LR", "").ToUpperInvariant(), ["MODE_ENVOI"] = "LR",
                ["LIBELLE_DOCUMENT"] = p.GetValueOrDefault("LIBELLE_DOCUMENT", "") + " - LR",
                ["CODE_MAQUETTE"] = await MaquetteAsync(x.Geste, p.GetValueOrDefault("CODE_MAQUETTE", ""), "_LR", ct),
                ["CLE"] = cle.Suivant().ToString(CultureInfo.InvariantCulture),
            };
            p["MODE_ENVOI"] = "LR";
            var liste = Liste(dico["LR"], x.Parents);
            editions.AddRange(Generer(x, l, liste, reglage.Impression, false, false, lotAmitel, true));
            if (await ReglageAsync(x.Geste, "JLR", ct) is { } jlr)
            {
                if (string.IsNullOrEmpty(lotAmitel)) lotAmitel = amitel.GetValueOrDefault("LOT_ILR");
                var j = new SortedDictionary<string, string>(jlr.Parametres, StringComparer.Ordinal);
                j["LOT"] = j.GetValueOrDefault("LOT", "").Replace("USER", x.Compte, StringComparison.Ordinal).ToUpperInvariant();
                if (l.GetValueOrDefault("LOT_ILR", "") is { Length: > 0 } ilr) j["LOT"] = ilr.Replace("USER", x.Compte, StringComparison.Ordinal);
                j["VALEUR_ENTITE_SOURCE"] = p.GetValueOrDefault("VALEUR_ENTITE_SOURCE", "");
                j["ENTITE_SOURCE"] = p["ENTITE_SOURCE"];
                j["LIBELLE_DOCUMENT"] = p.GetValueOrDefault("LIBELLE_DOCUMENT", "") + " - Imprimé LR La Poste";
                j["CLE"] = cle.Suivant().ToString(CultureInfo.InvariantCulture);
                editions.AddRange(Generer(x, j, liste, jlr.Impression, false, false, lotAmitel, true));
            }
        }
        // La LRAR et son imprime JLRAR (:2983-3040).
        if (dico["LRAR"].Count > 0)
        {
            var lotAmitel = amitel.GetValueOrDefault("LOT_LRAR");
            var l = new SortedDictionary<string, string>(p, StringComparer.Ordinal)
            {
                ["TYPE_DOCUMENT"] = reglage.CodeDocument, ["LOT"] = p.GetValueOrDefault("LOT_LRAR", "").ToUpperInvariant(), ["MODE_ENVOI"] = "LRAR",
                ["LIBELLE_DOCUMENT"] = p.GetValueOrDefault("LIBELLE_DOCUMENT", "") + " - LRAR",
                ["CODE_MAQUETTE"] = await MaquetteAsync(x.Geste, p.GetValueOrDefault("CODE_MAQUETTE", ""), "_LRAR", ct),
                ["CLE"] = cle.Suivant().ToString(CultureInfo.InvariantCulture),
            };
            p["MODE_ENVOI"] = "LRAR";
            var liste = Liste(dico["LRAR"], x.Parents);
            editions.AddRange(Generer(x, l, liste, reglage.Impression, false, false, lotAmitel, true));
            if (await ReglageAsync(x.Geste, "JLRAR", ct) is { } jlrar)
            {
                if (string.IsNullOrEmpty(lotAmitel)) lotAmitel = amitel.GetValueOrDefault("LOT_ILRAR");
                var j = new SortedDictionary<string, string>(jlrar.Parametres, StringComparer.Ordinal);
                j["LOT"] = j.GetValueOrDefault("LOT", "").Replace("USER", x.Compte, StringComparison.Ordinal);
                if (l.GetValueOrDefault("LOT_ILRAR", "") is { Length: > 0 } ilrar) j["LOT"] = ilrar.Replace("USER", x.Compte, StringComparison.Ordinal);
                switch (jlrar.Parametres.GetValueOrDefault("CODE_ENTITE_SOURCE", ""))
                {
                    case "EVT_PROC": j["VALEUR_ENTITE_SOURCE"] = eve.NumeroSource; break;
                    case "INSTANCE" or "PROC_COLL" or "PREVENTION" or "MESURE": j["VALEUR_ENTITE_SOURCE"] = x.SourceParent; break;
                }
                j["ENTITE_SOURCE"] = jlrar.Parametres.GetValueOrDefault("ENTITE_SOURCE", "");
                j["LIBELLE_DOCUMENT"] = (jlrar.Parametres.GetValueOrDefault("LIBELLE_DOCUMENT") is { Length: > 0 } lj ? lj : jlrar.Libelle)
                                       + " - Imprimé LR La Poste";
                j["CLE"] = cle.Suivant().ToString(CultureInfo.InvariantCulture);
                editions.AddRange(Generer(x, j, liste, jlrar.Impression, false, false, lotAmitel, true));
            }
        }
        // La lettre simple ou RMP (:3042-3065).
        if (dico["SIMPLE"].Count > 0 || dico["RMP"].Count > 0)
        {
            var lotAmitel = amitel.GetValueOrDefault("LOT");
            p["TYPE_DOCUMENT"] = reglage.CodeDocument;
            p["CLE"] = cle.Suivant().ToString(CultureInfo.InvariantCulture);
            if (!force)
            {
                if (dico["RMP"].Count > 0)
                {
                    p["MODE_ENVOI"] = "RMP";
                    p["LIBELLE_DOCUMENT"] = p.GetValueOrDefault("LIBELLE_DOCUMENT", "") + " - RMP";
                    lotAmitel = null;
                }
                else p["MODE_ENVOI"] = "LS";
            }
            editions.AddRange(Generer(x, p, Liste(dico["SIMPLE"], x.Parents), reglage.Impression, false, false, lotAmitel, false));
        }
        // Le bordereau de remise en mains propres (:3067-3083).
        if (dico["RMP"].Count > 0)
        {
            if (await ReglageAsync(x.Geste, "BORDEREAU_RMP", ct) is not { } rmp)
                return new($"Le bordereau de remise en mains propres (BORDEREAU_RMP) de l'édition {codeEdition}",
                           $"le bordereau de remise en mains propres (BORDEREAU_RMP) de l'édition {codeEdition}");
            var b = new SortedDictionary<string, string>(rmp.Parametres, StringComparer.Ordinal)
            {
                ["TYPE_DOCUMENT"] = rmp.CodeDocument, ["LIBELLE_DOCUMENT"] = "Bordereau de remise en mains propres",
                ["CLE"] = cle.Valeur.ToString(CultureInfo.InvariantCulture),                    // sans cle++ (:3081)
                ["CODE_ENTITE_SOURCE"] = p.GetValueOrDefault("CODE_ENTITE_SOURCE", ""), ["VALEUR_ID_SOURCE"] = p.GetValueOrDefault("VALEUR_ID_SOURCE", ""),
                ["VALEUR_ENTITE_SOURCE"] = p.GetValueOrDefault("VALEUR_ENTITE_SOURCE", ""), ["MODE_ENVOI"] = "RMP",
                ["LOT"] = p.GetValueOrDefault("LOT", "").Replace("USER", x.Compte, StringComparison.Ordinal),
            };
            editions.AddRange(Generer(x, b, [.. dico["RMP"]], reglage.Impression, false, false, null, false));
        }
        // Le coffre (:3085-3108) : une copie des parametres, mode COFFRE, libelle « - Coffre ».
        if (dico["COFFRE"].Count > 0)
        {
            var copie = new SortedDictionary<string, string>(p, StringComparer.Ordinal)
            {
                ["TYPE_DOCUMENT"] = reglage.CodeDocument, ["MODE_ENVOI"] = "COFFRE",
                ["LIBELLE_DOCUMENT"] = p.GetValueOrDefault("LIBELLE_DOCUMENT", "") + " - Coffre",
                ["CLE"] = cle.Suivant().ToString(CultureInfo.InvariantCulture),
            };
            editions.AddRange(Generer(x, copie, Liste(dico["COFFRE"], x.Parents), reglage.Impression, true, false, amitel.GetValueOrDefault("LOT"), false));
        }
        // Le courriel (:3110-3133) : mode CE, libelle « - Email ».
        if (dico["EMAIL"].Count > 0)
        {
            var copie = new SortedDictionary<string, string>(p, StringComparer.Ordinal)
            {
                ["TYPE_DOCUMENT"] = reglage.CodeDocument, ["MODE_ENVOI"] = "CE",
                ["LIBELLE_DOCUMENT"] = p.GetValueOrDefault("LIBELLE_DOCUMENT", "") + " - Email",
                ["CLE"] = cle.Suivant().ToString(CultureInfo.InvariantCulture),
            };
            editions.AddRange(Generer(x, copie, Liste(dico["EMAIL"], x.Parents), reglage.Impression, false, true, amitel.GetValueOrDefault("LOT"), false));
        }
        return null;
    }

    /// <summary>Les listes ou le document interne se coche, selon son mode (GetDestinatairesEditions, :3245-3292).</summary>
    private static string[] ListesDocumentInterne(string mode) => mode switch
    {
        "LS" => ["SIMPLE"], "LR" => ["LR"], "LRAR" => ["LRAR"], "LSLR" => ["SIMPLE", "LR"], "LSLRAR" => ["SIMPLE", "LRAR"],
        "LRLRAR" => ["LR", "LRAR"], "LSLRLRAR" => ["SIMPLE", "LR", "LRAR"], "RMP" => ["SIMPLE", "RMP"], "MAIL" => ["EMAIL"], "CFEC" => ["COFFRE"],
        _ when mode.StartsWith("MAIL(", StringComparison.Ordinal) => ["EMAIL"],
        _ when mode.StartsWith("COFFRE(", StringComparison.Ordinal) => ["COFFRE"],
        _ => [],
    };

    private static void Cocher(List<Destinataire> liste)
    {
        if (liste.FirstOrDefault(e => e.EstDocumentInterne) is { } di) di.ParDefaut = "1";
        else liste.Add(new Destinataire { ParDefaut = "1" });
    }

    /// <summary>GetSpecifiquesActeursJudiciaires (:171-250) : les destinataires d'un type de maquette, coches. Liste complete : une partie
    /// (« D », « AVD »… et ceux des instances jointes « DJ »… : PART_&lt;type&gt;), « DIR » et « PDIR » tels quels, un type institutionnel
    /// (INST_&lt;type&gt;), sinon le code tel quel (un acteur de la PC, un remplacant...) ; « CSE » cherche les « DELP » s'il n'y en a pas, et
    /// inversement (:207-219) ; le journal d'une publicite seul pour INST_JAL (strDestJAL, :226-235). Un type qui ne designe personne rend une
    /// liste vide, comme RIG v2. Seuls institutionnels (<see cref="Acteurs.Institutionnels"/>) : un autre type rend null, la maquette n'est
    /// pas reprise (le comportement des ecrans du lot 7, inchange).</summary>
    private static List<Destinataire>? Specifiques(Contexte x, string type)
    {
        List<Destinataire> Coches(string code, string? valeur = null)
            => [.. x.Parents.Where(e => e.Code == code && (valeur is null || e.Valeur == valeur)).Select(e => { var c = e.Copie(); c.ParDefaut = "1"; return c; })];
        if (!x.Acteurs.Parties) return x.Types.Contains(type) ? Coches("INST_" + type) : null;
        var tag = CodesParties.Contains(type) || CodesJoints.Contains(type) ? "PART_" + type
                : type is "DIR" or "PDIR" ? type
                : x.Types.Contains(type) ? "INST_" + type : type;
        if (tag == "CSE" && !x.Parents.Any(e => e.Code == "CSE")) tag = "DELP";
        else if (tag == "DELP" && !x.Parents.Any(e => e.Code == "DELP")) tag = "CSE";
        return tag == "INST_JAL" && x.DestJal.Length > 0 ? Coches(tag, x.DestJal) : Coches(tag);
    }

    /// <summary>Le texte entre parentheses d'un envoi « MAIL(x) » ou « CFEC(x) » (:3351-3353, :3376-3378) ; null sans parentheses.</summary>
    private static string? Parentheses(string envoi)
    {
        var (o, f) = (envoi.IndexOf('(', StringComparison.Ordinal), envoi.IndexOf(')', StringComparison.Ordinal));
        return o >= 0 && f > o ? envoi[(o + 1)..f] : null;
    }

    /// <summary>La valeur de <paramref name="colonne"/> de la ligne de <paramref name="table"/> qui la porte (EmailModel.GetEmailModel,
    /// DematCFECParametrage.GetDematCFECParametrage) ; null si la table ou la ligne n'existe pas.</summary>
    private static async Task<string?> ExisteAsync(GesteEnCours geste, string table, string colonne, string valeur, CancellationToken ct)
        => (await RelancesRsurv.ColonnesAsync(geste, table, ct)).Contains(colonne)
           && await RelancesRsurv.Scalaire(geste, $"SELECT TOP (1) {colonne} FROM {table} WHERE {colonne} = @v", ct, new SqlParameter("@v", valeur)) is string s
            ? s.Trim() : null;

    /// <summary>
    /// GenereDemandeEdition (:3406-3500) : une edition, son impression, le courriel du premier destinataire coche, le coffre et le
    /// courriel, le lot (inactif : « »), le libelle source ; puis le lot Amitel <paramref name="lotAmitel"/> actif, a l'edition
    /// entiere (<paramref name="forceLotAmitel"/>, ou aucun destinataire coche en boite interne ou sans adresse), sinon une edition par
    /// destinataire, chacun adresse hors boite interne recevant le lot Amitel.
    /// </summary>
    private static List<Edition> Generer(Contexte x, SortedDictionary<string, string> p, List<Destinataire> liste, bool impression,
                                         bool coffre, bool courriel, string? lotAmitel, bool forceLotAmitel)
    {
        var lot = p.GetValueOrDefault("LOT", "");
        var edition = new Edition
        {
            Parametres = new SortedDictionary<string, string>(p, StringComparer.Ordinal), Destinataires = liste,
            Impression = p.TryGetValue("IMPRESSION", out var imp) ? imp == "1" : p.TryGetValue("EMETTRE", out var em) ? em == "1" : impression,
            Coffre = coffre, Courriels = courriel, LibelleSource = x.LibelleSource,
            Courriel = liste.FirstOrDefault(e => e.ParDefaut == "1")?.Email,
            Lot = lot.Length == 0 ? null : x.LotsActifs is null || x.LotsActifs.Contains(lot) ? lot : "",
        };
        edition.Parametres["LOT"] = edition.Lot ?? "";
        // Le code de depot du coffre et le modele de courriel du premier destinataire qui en porte (:3446-3456).
        if (coffre && liste.FirstOrDefault(e => !string.IsNullOrEmpty(e.CodeDepotCoffre)) is { } depot) edition.Colonnes["DMNED_CODE_CFECP"] = depot.CodeDepotCoffre;
        if (courriel && liste.FirstOrDefault(e => !string.IsNullOrEmpty(e.ModeleMail)) is { } modele) edition.Colonnes["DMNED_EMAIL_TYPE"] = modele.ModeleMail;
        if (string.IsNullOrEmpty(lotAmitel) || x.LotsActifs is null || !x.LotsActifs.Contains(lotAmitel)) return [edition];
        bool SansAdresseOuInterne(Destinataire d) => d.BoiteInterne || d.Adresse.Length == 0;
        var coches = liste.Where(e => e.ParDefaut == "1").ToList();
        if (forceLotAmitel || !coches.Any(SansAdresseOuInterne))
        {
            edition.Lot = lotAmitel;
            edition.Parametres["LOT"] = lotAmitel;
            return [edition];
        }
        if (!coches.Any(e => !e.BoiteInterne)) return [edition];
        var parDestinataire = Decouper([edition]).DistinctBy(e => (e.Cible!.Code, e.Cible.Valeur)).ToList();
        foreach (var e in parDestinataire.Where(e => !SansAdresseOuInterne(e.Cible!)))
        {
            e.Lot = lotAmitel;
            e.Parametres["LOT"] = lotAmitel;
        }
        return parDestinataire;
    }

    /// <summary>Une file de la mise sous pli Amitel (DemandeEdition.IsFileAMI, DemandeEdition.cs:2979).</summary>
    internal static bool FileAmitel(string? lot) => lot?.StartsWith("AMI", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// L'imprime de La Poste (LRAR ou LR) d'une lettre que la mise sous pli envoie elle-meme : le tableau des editions de RIG v2 ne l'enregistre
    /// pas (OPE_TABLOT2.cs:422 ; IsImprimeLRAR et IsImprimeLR, DemandeEdition.cs:1875-1884). RIG_DEV depuis 2024 : 23 060 imprimes, aucun dans une
    /// file « AMI ». Enregistre, il resterait non pret et bloquerait le pli de la lettre (LrarEnvoi : toutes les editions de la file attendues).
    /// </summary>
    internal static bool ImprimeInutile(Edition e)
    {
        var maquette = e.Parametres.GetValueOrDefault("CODE_MAQUETTE", "");
        return ImprimePoste(maquette) && (FileAmitel(e.Lot) || e.Cible?.Etranger == true);
    }

    /// <summary>
    /// LE RECOMMANDE VERS L'ETRANGER PART DU GREFFE (ForcerImpressionGreffeAMIEtranger, DemandeEditionPourServices.cs:336-353, puis _ForcerImpressionGreffeLrarAmi, DemandeEdition.cs:1214-1226 ; le tableau
    /// des editions l'appelle a l'ouverture, TreeViewDestinataire.cs:1448) : une lettre recommandee ou suivie d'une file « AMI » dont le destinataire est a l'etranger quitte cette file. Son imprime de La Poste
    /// n'est pas enregistre (:1455-1457, <see cref="ImprimeInutile"/>). RIG_DEV, convocations de creanciers de juillet 2025 a mars 2026 : 100 vers l'etranger, aucune dans une file, aucun imprime sauf un.
    /// </summary>
    private static void RendreAuGreffe(Edition e)
    {
        if (e.Cible is not { Etranger: true, EtrangerParAmitel: false } || !FileAmitel(e.Lot) || e.Parametres.GetValueOrDefault("MODE_ENVOI") is not ("LRAR" or "LR")) return;
        e.Lot = null;
        e.Parametres["LOT"] = "";
    }

    internal static bool ImprimePoste(string maquette)
        => maquette.EndsWith("_JLRAR", StringComparison.OrdinalIgnoreCase) || maquette.StartsWith("LRAR_RCS", StringComparison.OrdinalIgnoreCase)
           || maquette.EndsWith("_JLR", StringComparison.OrdinalIgnoreCase) || maquette.StartsWith("LR_RCS", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// DecouperDemandeEditionParDestinataire (Edition\DemandeEdition.cs:2725-2800) : une edition par destinataire COCHE de sa liste
    /// (le document interne compris, « Document interne »), ses autres valeurs copiees ; sa liste devient celle de tous les destinataires
    /// decoches (document interne visible pour une edition au document interne), seulement pour la premiere edition d'une meme source et
    /// d'un meme libelle (GetKeyCacheLED, :2786-2788), vide pour les suivantes. Une edition deja decoupee (<see cref="Edition.Cible"/>)
    /// passe telle quelle.
    /// </summary>
    internal static List<Edition> Decouper(IEnumerable<Edition> editions)
    {
        var resultat = new List<Edition>();
        var cache = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in editions)
        {
            if (e.Cible is not null) { resultat.Add(e); continue; }
            foreach (var d in e.Destinataires.Where(d => d.ParDefaut == "1").ToList())
            {
                var une = e.Copie();
                une.Cible = d.Copie();
                var autres = e.Destinataires.Where(a => a.Code.Length > 0).Select(a => { var c = a.Copie(); c.ParDefaut = "0"; return c; }).ToList();
                autres.Add(new Destinataire { ParDefaut = d.EstDocumentInterne ? "1" : "0" });          // SetDocumentInterneVisibility : en dernier
                var cle = $"{e.Parametres.GetValueOrDefault("CODE_ENTITE_SOURCE", "")}-{e.Libelle}";
                une.Destinataires.Clear();
                if (cache.Add(cle)) une.Destinataires.AddRange(autres);
                else une.SansListeDestinataires = true;
                une.Courriel = d.Email.Length > 0 ? d.Email : null;
                RendreAuGreffe(une);
                resultat.Add(une);
            }
        }
        return resultat;
    }

    /// <summary>La liste d'un mode : ses destinataires (coches), puis ceux de l'instance tels quels (AddRange(listeEntitesParent),
    /// :3257, :3301), qui commencent par le document interne masque (SetDocumentInterneVisibility(false), :2628).</summary>
    private static List<Destinataire> Liste(List<Destinataire> mode, IReadOnlyList<Destinataire> parents)
    {
        var liste = new List<Destinataire>(mode) { new() { ParDefaut = "0" } };
        liste.AddRange(parents.Select(e => e.Copie()));
        return liste;
    }

    /// <summary>La nature du depot au coffre quand ni la maquette ni le reglage n'en donnent (« COURRIER » : OPE_DESTINATAIRE.cs:274 ; RIG_DEV, tous les courriers d'evenement au coffre).</summary>
    internal const string NatureCoffreParDefaut = "COURRIER";

    /// <summary>L'edition decoupee va-t-elle au coffre de son destinataire : par sa maquette (« CFEC »), ou d'office (<see cref="Destinataire.CoffreOuvert"/>). Pose alors sa nature si elle manque.
    /// Rien ne part : c'est l'edition, comme le tableau des editions de RIG v2 l'enregistre.</summary>
    internal static void OuvrirCoffre(Edition e)
    {
        if (e.Cible is not { NomCoffre.Length: > 0 } cible || !(e.Coffre || cible.CoffreOuvert)) return;
        e.Coffre = true;
        if (e.Colonnes.GetValueOrDefault("DMNED_CODE_CFECP") is not string { Length: > 0 }) e.Colonnes["DMNED_CODE_CFECP"] = NatureCoffreParDefaut;
    }

    private static void Ajouter(List<Destinataire> dans, IEnumerable<Destinataire> quoi)
    {
        foreach (var e in quoi)
            if (!dans.Any(x => x.Code == e.Code && x.Valeur == e.Valeur)) dans.Add(e);
    }

    private static string EntiteSource(string role, string libelle)
        => "<ENTITE PAR_DEFAUT=\"0\" CODE=\"\" VALEUR=\"\" LIBELLE=\"" + role + " - " + libelle + "\" ADRESSE=\"\" TYPE=\"\" LIBENTITE=\"\"/>";

    /// <summary>
    /// AnalyseCondition (:3586-3960) pour une instance : vide = remplie ; « +NA&lt;x&gt; » exige la nature d'affaire x (une des « + »),
    /// « -NA&lt;x&gt; » l'exclut ; de meme NP (nature particuliere) et AS (acte de saisine) ; IE (opposition devant une juridiction
    /// exterieure) et, sans PC ni prevention, PM, RC, RM, EX, LS, L9 (faux) et PP, NI (vrai) quand l'appelant a lu ces faits
    /// (Instance.Exterieure, Instance.PcOuPrevention ; isPM, isRCS... :3962-4010). null : une condition que la V3 ne lit pas,
    /// <paramref name="terme"/> le terme en cause. Le decoupage est celui de RIG v2 : « + » et « - » deviennent « ;+ » et « ;- », le
    /// premier caractere saute (:3599-3600).
    /// </summary>
    internal static bool? Condition(string condition, Instance inst) => Condition(condition, inst, out _);

    /// <summary>La meme, avec les ACTEURS de la liste des destinataires (<paramref name="acteurs"/> : les codes de la liste qui sont des
    /// entites de tete, Entite.GetTousLesCodesPourArticles, Edition\Entite.cs:107-119 ; CreateArticles, EvenementProcedure.cs:2454-2463) :
    /// « +AC&lt;x&gt; » exige un des acteurs x, « -AC&lt;x&gt; » l'exclut, LIQ valant aussi LQJ, MDJ aussi RDC, CSE et DELP l'un pour l'autre
    /// (:3670-3684, :3886-3920). Lot 20 du plan-0b5d53ce (les articles du certificat IPCERTNOPP, EcrivainSuiviIp).</summary>
    internal static bool? Condition(string condition, Instance inst, IReadOnlyCollection<string> acteurs)
        => Condition(condition, inst, out _, acteurs);

    private static bool? Condition(string condition, Instance inst, out string terme, IReadOnlyCollection<string>? acteurs = null)
    {
        terme = "";
        // fix-ok: avertissements CS8604 mesures (dotnet msbuild -t:Compile, EditionsEvenementV2.cs:634-636) -- le « ! » ne portait que sur le
        // premier operande ; une variable locale non nulle les leve, meme comportement.
        bool Present(string a)
        {
            var liste = acteurs!;                                                                // appele seulement avec la liste (AC)
            return a switch
            {
                "LIQ" => liste.Contains("LIQ") || liste.Contains("LQJ"),
                "MDJ" => liste.Contains("MDJ") || liste.Contains("RDC"),
                "CSE" or "DELP" => liste.Contains("DELP") || liste.Contains("CSE"),
                _ => liste.Contains(a),
            };
        }
        var acteursExiges = new List<string>();
        if (string.IsNullOrWhiteSpace(condition)) return true;
        var c = condition.Replace("+", ";+", StringComparison.Ordinal).Replace("-", ";-", StringComparison.Ordinal).Replace("\r\n", "", StringComparison.Ordinal);
        var plus = new Dictionary<string, List<string>> { ["NA"] = [], ["NP"] = [], ["AS"] = [] };
        var exclue = false;
        foreach (var morceau in c[1..].Split(';').Where(s => s.Length > 0))
        {
            terme = morceau;
            if (morceau.Length < 3) return null;
            var signe = morceau[0];
            var code = morceau.Substring(1, 2).ToUpperInvariant();
            var valeur = morceau[3..];
            switch (code)
            {
                case "NA" or "NP" or "AS":
                    var champ = code switch { "NA" => inst.NatureAffaire, "NP" => inst.NatureParticuliere, _ => inst.ActeSaisine };
                    if (signe == '+') plus[code].Add(valeur);
                    else if (champ == valeur) exclue = true;
                    break;
                case "IE" when inst.Exterieure is { } exterieure:
                    if ((signe == '+') != exterieure) exclue = true;
                    break;
                case "PM" or "RC" or "RM" or "EX" or "LS" or "L9" when inst.PcOuPrevention == false:
                    if (signe == '+') exclue = true;
                    break;
                case "PP" or "NI" when inst.PcOuPrevention == false:
                    if (signe != '+') exclue = true;
                    break;
                case "AC" when acteurs is not null:
                    if (signe == '+') acteursExiges.Add(valeur);
                    else if (Present(valeur)) exclue = true;
                    break;
                default:
                    return null;
            }
        }
        terme = "";
        if (exclue) return false;
        if (acteursExiges.Count > 0 && !acteursExiges.Any(Present)) return false;
        return (plus["NA"].Count == 0 || plus["NA"].Contains(inst.NatureAffaire ?? ""))
            && (plus["NP"].Count == 0 || plus["NP"].Contains(inst.NatureParticuliere ?? ""))
            && (plus["AS"].Count == 0 || plus["AS"].Contains(inst.ActeSaisine ?? ""));
    }

    private sealed record Reglage(SortedDictionary<string, string> Parametres, string CodeDocument, bool Impression, string Libelle,
                                  string LotSubstitution, string? CodeCfecp);

    /// <summary>Le reglage d'edition (ParametreEdition.GetParametreEdition) : la liste PRMED_LISTE (« PARAMETRES » et ses
    /// attributs), le code document, l'impression ; null s'il n'existe pas.</summary>
    internal static async Task<(SortedDictionary<string, string> Parametres, string CodeDocument, bool Impression)?> ReglageEditionAsync(
        GesteEnCours geste, string code, CancellationToken ct)
        => await ReglageAsync(geste, code, ct) is { } r ? (r.Parametres, r.CodeDocument, r.Impression) : null;

    /// <summary>Le reglage <paramref name="code"/> ; une colonne que la base du greffe n'a pas (base de banc partielle) vaut vide.</summary>
    private static async Task<Reglage?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct);
        if (!col.Contains("PRMED_LISTE")) return null;
        string C(string nom, string type) => col.Contains(nom) ? nom : $"CAST(NULL AS {type}) AS {nom}";
        await using var r = await geste.LireAsync($"""
            SELECT CAST(PRMED_LISTE AS nvarchar(max)) AS PRMED_LISTE, {C("PRMED_CODE_DOCUMENT", "varchar(20)")}, {C("PRMED_IMPRESSION", "bit")},
                   {C("PRMED_LIBELLE", "varchar(255)")}, {C("PRMED_LOT_SUBSTITUTION", "varchar(50)")}, {C("PRMED_CODE_CFECP", "varchar(50)")},
                   {C("PRMED_TRIBUNAL_DIGITAL_NATURE_DOC", "varchar(50)")}
            FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @c
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        var liste = Parametres(FormeLigne.Texte(r, "PRMED_LISTE"));
        // La nature Tribunal digital du reglage (DemandeEdition.cs:714, :2598) quand sa liste n'en a pas : « AR » de JLRAR.
        if (liste.Count > 0 && liste.GetValueOrDefault("TRIBUNAL_DIGITAL_NATURE_DOC", "").Length == 0 && FormeLigne.Texte(r, "PRMED_TRIBUNAL_DIGITAL_NATURE_DOC") is { Length: > 0 } nature)
            liste["TRIBUNAL_DIGITAL_NATURE_DOC"] = nature;
        return new Reglage(liste, FormeLigne.Texte(r, "PRMED_CODE_DOCUMENT"), r["PRMED_IMPRESSION"] is true,
                           FormeLigne.Texte(r, "PRMED_LIBELLE"), FormeLigne.Texte(r, "PRMED_LOT_SUBSTITUTION"),
                           FormeLigne.Texte(r, "PRMED_CODE_CFECP") is { Length: > 0 } cfecp ? cfecp : null);
    }

    private static readonly Regex Attribut = new("([A-Za-z_0-9]+)=\"([^\"]*)\"", RegexOptions.Compiled);

    /// <summary>Une ListeParametre de RIG v2 (« &lt;PARAMETRES A="x" B="y" /&gt; ») ; ses attributs lus un a un si le XML ne se lit
    /// pas entier ; vide sans attribut.</summary>
    internal static SortedDictionary<string, string> Parametres(string xml)
    {
        var p = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(xml)) return p;
        try
        {
            foreach (var a in XElement.Parse(xml).Attributes()) p[a.Name.LocalName] = a.Value;
        }
        catch (System.Xml.XmlException)
        {
            foreach (Match m in Attribut.Matches(xml)) p[m.Groups[1].Value] = System.Net.WebUtility.HtmlDecode(m.Groups[2].Value);
        }
        return p;
    }

    /// <summary>Lot.GetListeLotActif (Edition\Lot.cs:84-86, « LOT_ACTIF = 1 ») ; null si la base n'a pas la table.</summary>
    private static async Task<HashSet<string>?> LotsActifsAsync(GesteEnCours geste, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.LOT", ct);
        if (!col.Contains("LOT_NOM")) return null;
        var lots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await geste.LireAsync(col.Contains("LOT_ACTIF") ? "SELECT LOT_NOM FROM v2.LOT WHERE LOT_ACTIF = 1" : "SELECT LOT_NOM FROM v2.LOT", ct);
        while (await r.ReadAsync(ct)) lots.Add(FormeLigne.Texte(r, "LOT_NOM"));
        return lots;
    }

    /// <summary>La maquette « _LR » / « _LRAR » si elle existe (Maquette.GetMaquette, Maquette\Maquette.cs:118), sinon la maquette
    /// de base ; la base de base si la table des maquettes n'est pas dans la base du greffe.</summary>
    private static async Task<string> MaquetteAsync(GesteEnCours geste, string maquette, string suffixe, CancellationToken ct)
    {
        if (maquette.Length == 0) return "";
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.MAQUETTE", ct);
        if (!col.Contains("MQTT_CODE_MAQUETTE")) return maquette;
        return await RelancesRsurv.Scalaire(geste, "SELECT MQTT_CODE_MAQUETTE FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE = @m", ct,
                                            new SqlParameter("@m", maquette + suffixe)) is string m ? m.Trim() : maquette;
    }

    /// <summary>ListDepots d'un evenement (EvenementProcedure.cs:1018-1024) non vide : un DEPOT_PC date le porte. Faux sans la table.</summary>
    private static async Task<bool> DeposeAsync(GesteEnCours geste, int idEvenement, CancellationToken ct)
        => (await RelancesRsurv.ColonnesAsync(geste, "v2.DEPOT_PC", ct)).Contains("DPTPC_ID_EVNPR")
           && Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.DEPOT_PC WHERE DPTPC_ID_EVNPR = @e AND DPTPC_DATE IS NOT NULL", ct,
                                                           new SqlParameter("@e", idEvenement)), CultureInfo.InvariantCulture) > 0;

    /// <summary>Le numero source de l'UNIQUE depot de l'evenement (source DEPOT_PC, « if (ListDepots.Count == 1) », :2899-2903) ; null
    /// sinon.</summary>
    private static async Task<string?> DepotUniqueAsync(GesteEnCours geste, int idEvenement, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.DEPOT_PC", ct);
        if (!col.Contains("DPTPC_ID_EVNPR") || !col.Contains("DPTPC_NUMERO_SOURCE")) return null;
        var depots = new List<string>();
        await using var r = await geste.LireAsync("SELECT DPTPC_NUMERO_SOURCE FROM v2.DEPOT_PC WHERE DPTPC_ID_EVNPR = @e AND DPTPC_DATE IS NOT NULL", ct,
                                                  new SqlParameter("@e", idEvenement));
        while (await r.ReadAsync(ct)) depots.Add(FormeLigne.Texte(r, "DPTPC_NUMERO_SOURCE"));
        return depots.Count == 1 ? depots[0] : null;
    }

    // ------------------------------------------------------------------------------------------------ LES DESTINATAIRES

    /// <summary>
    /// La liste des destinataires de l'instance (RecupDestEditLot2FROMInstance, DestinatairesEditionsLot2.cs:1232-1523) : sans
    /// <see cref="Acteurs.Parties"/>, les seuls institutionnels (Convocations, Renvoyer, injonctions ISURV) ; avec, la liste COMPLETE de
    /// RIG v2 (<see cref="ActeursInstanceAsync"/>) puis les institutionnels dont la valeur n'y est pas deja (:1520) ; enfin les
    /// remplacants que le geste pose (DicoEntitesRemplaçantes, :1217-1227).
    /// </summary>
    internal static async Task<List<Destinataire>> ListeAsync(GesteEnCours geste, Instance inst, Acteurs acteurs, CancellationToken ct)
    {
        var liste = acteurs.Parties ? await ActeursInstanceAsync(geste, inst.Id, ct) : [];
        var valeurs = liste.Select(e => e.Valeur).ToHashSet(StringComparer.Ordinal);
        liste.AddRange((await DestinatairesInstanceAsync(geste, ct)).Where(e => !valeurs.Contains(e.Valeur)));
        await RemplacerAsync(geste, liste, acteurs.Remplacants, ct);
        return liste;
    }

    private static async Task RemplacerAsync(GesteEnCours geste, List<Destinataire> liste, IReadOnlyList<EditionsEvenement.Remplacant>? remplacants,
                                             CancellationToken ct)
    {
        foreach (var r in remplacants ?? [])
        {
            liste.RemoveAll(e => e.Code == r.Code);
            liste.Add(new Destinataire
            {
                Code = r.Code, Valeur = r.Valeur, Libelle = r.Designation, Cle = r.Valeur,
                Adresse = r.IdAdresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "",
            });
        }
    }

    /// <summary>
    /// Les acteurs de l'instance <paramref name="idInstance"/>, dans l'ordre de RecupDestEditLot2FROMInstance (:1232-1515), sans ses
    /// institutionnels : d'abord la liste de la PROCEDURE COLLECTIVE liee (INSTN_ID_PRCLL, :1240-1252 : <see cref="ListePcAsync"/>) et
    /// celle de la PREVENTION liee (INSTN_ID_PREVE, :1254-1264 : <see cref="ListePreventionAsync"/>) ; ses parties
    /// (<see cref="PartiesAsync"/>) ; les juridictions exterieures de ses voies de recours (VREXT, :1414-1463) ; son juge principal et
    /// son mediateur (PRINC, MARD, :1465-1482) ; enfin les parties des INSTANCES JOINTES, leur code suivi de « J » (:1484-1508 : les
    /// instances filles, INSTN_ID_INSTN_INSTANCE_PRINCIPA = l'instance, sinon l'instance principale ; leur liste sans famille, dont RIG v2
    /// ne garde que les codes « PART »). Sert aussi la liste d'ajout des destinataires d'une redaction (EcrivainDestinatairesRedaction).
    /// </summary>
    internal static async Task<List<Destinataire>> ActeursInstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var colInst = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        string I(string c) => colInst.Contains(c) ? $"i.{c}" : "CAST(NULL AS int)";
        int? pc = null, pv = null, principale = null;
        await using (var r = await geste.LireAsync($"""
            SELECT {I("INSTN_ID_PRCLL")} AS Pc, {I("INSTN_ID_PREVE")} AS Pv, {I("INSTN_ID_INSTN_INSTANCE_PRINCIPA")} AS Principale
            FROM v2.INSTANCE AS i WHERE i.INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", idInstance)))
            if (await r.ReadAsync(ct))
            {
                int? N(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                (pc, pv, principale) = (N("Pc"), N("Pv"), N("Principale"));
            }
        var liste = new List<Destinataire>();
        if (pc is { } idPc) liste.AddRange(await ListePcAsync(geste, idPc, ct));
        if (pv is { } idPv) liste.AddRange(await ListePreventionAsync(geste, idPv, ct));
        liste.AddRange(await PartiesAsync(geste, idInstance, ct));
        liste.AddRange(await RecoursAsync(geste, idInstance, ct));
        liste.AddRange(await JugesInstanceAsync(geste, idInstance, ct));
        var jointes = new List<int>();
        if (colInst.Contains("INSTN_ID_INSTN_INSTANCE_PRINCIPA"))
            await using (var r = await geste.LireAsync("SELECT INSTN_ID_INSTN FROM v2.INSTANCE WHERE INSTN_ID_INSTN_INSTANCE_PRINCIPA = @i ORDER BY INSTN_ID_INSTN",
                             ct, new SqlParameter("@i", idInstance)))
                while (await r.ReadAsync(ct)) jointes.Add(r.GetInt32(0));
        if (jointes.Count == 0 && principale is { } p) jointes.Add(p);
        foreach (var j in jointes)
            liste.AddRange((await PartiesAsync(geste, j, ct)).Select(e => e.AvecCode(e.Code + "J")));
        return liste;
    }

    /// <summary>La facon dont RIG v2 compose le libelle d'une personne a partir des colonnes P1, P2, P3 lues : Outils.FormerNomComplet
    /// (Outils.cs:663-669 : civilite abregee, nom, complement ; sans civilite pour PM et ND) pour juges, mandataires, intervenants et
    /// creanciers ; EntouragePC.NomDestinataire (EntouragePC.cs:30-45) ; DirigeantPC.NomDestinataire (DirigeantPC.cs:29-44).</summary>
    private enum Nom { Texte, Complet, Entourage, Dirigeant }

    /// <summary>Les colonnes qu'une source de destinataires rend (<see cref="SourceAsync"/>) : Code, Code2 (le meme sous un 2e code :
    /// « PDIR » avant, « &lt;fonction&gt;SC » apres), Valeur, Civ, Abr, P1-P3, IdAdr (rcs.Adresse) ou Adresse (un texte compose), Email,
    /// Coffre, Reference, Libentite, Pays, Cle.</summary>
    private static readonly string[] ChampsSource =
        ["Code", "Code2", "Valeur", "Civ", "Abr", "P1", "P2", "P3", "IdAdr", "Adresse", "Email", "Coffre", "Reference", "Libentite", "Pays", "Cle"];

    /// <summary>Une source de destinataires : la requete <c>SELECT &lt;expressions&gt; &lt;suite&gt;</c>, une colonne absente valant
    /// NULL ; chaque ligne donne son destinataire (et son « PDIR » ou son « SC »), dans l'ordre de la requete. <paramref name="dedoublonner"/> :
    /// une ligne dont le code, le libelle et l'adresse sont deja dans la liste n'est pas ajoutee (les creanciers, :1834-1860).</summary>
    private static async Task SourceAsync(GesteEnCours geste, List<Destinataire> liste, Nom nom, IReadOnlyDictionary<string, string> expressions,
        string suite, CancellationToken ct, IEnumerable<SqlParameter> parametres, bool dedoublonner = false)
    {
        var select = string.Join(", ", ChampsSource.Select(c => (expressions.TryGetValue(c, out var e) ? e : c == "IdAdr" ? "CAST(NULL AS int)" : "CAST(NULL AS nvarchar(400))") + " AS " + c));
        var lus = new List<(Dictionary<string, string> T, int? IdAdr)>();
        await using (var r = await geste.LireAsync($"SELECT {select} {suite}", ct, [.. parametres]))
            while (await r.ReadAsync(ct))
                lus.Add((ChampsSource.Where(c => c != "IdAdr").ToDictionary(c => c, c => c == "Adresse" ? Bloc(r, c) : FormeLigne.Texte(r, c)),
                         r["IdAdr"] is DBNull ? null : Convert.ToInt32(r["IdAdr"], CultureInfo.InvariantCulture)));
        foreach (var (t, idAdr) in lus)
        {
            var (civ, p1, p2, p3) = (t["Civ"].Trim(), t["P1"].Trim(), t["P2"].Trim(), t["P3"].Trim());
            var abr = t["Abr"].Trim().Length > 0 ? t["Abr"].Trim() : civ;
            var pm = civ is "PM" or "ND";
            var np = $"{p1} {p2}".Trim();
            var libelle = nom switch
            {
                Nom.Complet => pm ? np : $"{abr} {np}".Trim(),
                Nom.Entourage => pm ? $"{p3} {np}".Trim() : $"{abr} {np}".Trim(),
                Nom.Dirigeant => pm ? (p3 + (np != p3 && np.Length > 0 ? " " + np : "")).Trim() : $"{abr} {np}".Trim(),
                _ => p1,
            };
            var adresse = idAdr is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : t["Adresse"];
            var boite = idAdr is { } b && await BoiteInterneAsync(geste, b, ct);
            var pays = t["Pays"].Trim() is { Length: > 0 } py ? py : await PaysAsync(geste, idAdr, ct);
            var parAmitel = await EtrangerParAmitelAsync(geste, pays, ct);
            if (dedoublonner && liste.Any(e => e.Code == t["Code"] && e.Libelle == libelle && e.Adresse == adresse)) continue;
            Destinataire Un(string code, string cle) => new()
            {
                Code = code, Valeur = t["Valeur"], Libelle = libelle, Adresse = adresse, BoiteInterne = boite, Email = t["Email"].Trim(),
                NomCoffre = t["Coffre"].Trim(), Reference = t["Reference"].Trim() is { Length: > 0 } rf ? rf : null, Libentite = t["Libentite"].Trim(),
                Pays = pays, EtrangerParAmitel = parAmitel, Cle = cle,
            };
            if (t["Code2"] == "PDIR") liste.Add(Un("PDIR", "PDIR_" + t["Cle"]));
            if (t["Code"].Length > 0) liste.Add(Un(t["Code"], t["Cle"]));
            if (t["Code2"] is { Length: > 0 } code2 && code2 != "PDIR") liste.Add(Un(code2, t["Cle"]));   // « SC » : un organe sans coffre (:1655-1676)
        }
    }

    /// <summary>Un bloc adresse a la forme d'une edition : ses lignes separees par « | » (TransfoTexteEnXml ; RIG_DEV, 7029612 : « Tribunal judiciaire|Grenoble »), comme
    /// BlocAdresseAsync. FormeLigne.Texte les separait par « / » : l'enveloppe portait l'adresse sur une seule ligne.</summary>
    private static string Bloc(SqlDataReader r, string colonne) => (r[colonne] as string ?? "").Trim().ReplaceLineEndings("|");

    private static string Ou(HashSet<string> col, string colonne, string alias, string type = "nvarchar(400)")
        => col.Contains(colonne) ? $"{alias}.{colonne}" : $"CAST(NULL AS {type})";

    private static bool Toutes(HashSet<string> col, params string[] colonnes) => colonnes.All(col.Contains);

    private static async Task<string> AbregeAsync(GesteEnCours geste, string civilite, CancellationToken ct)
        => (await RelancesRsurv.ColonnesAsync(geste, "ref.Civilite", ct)).Contains("LibelleAbrege")
            ? $"(SELECT TOP (1) cv.LibelleAbrege FROM ref.Civilite AS cv WHERE cv.Code = {civilite})" : "CAST(NULL AS varchar(40))";

    /// <summary>
    /// La liste des destinataires d'une PROCEDURE COLLECTIVE (RecupDestEditLot2FROMProcedureCollective, DestinatairesEditionsLot2.cs:1526-1936),
    /// dans son ordre : la PC elle-meme « PC » (le nom du debiteur principal s'il y a des extensions, sinon PRCLL_NOM_AFFAIRE ; son adresse,
    /// :1532-1567) ; ses debiteurs d'extension « PC » (DEBITEUR_AUTRE, :1569-1604) ; ses juges en mission, code = leur fonction
    /// (ETRE_JUGE_COMM, :1607-1626) ; ses mandataires en mission, code = leur fonction, numero interne, coffre-fort, et sous « fonction + SC »
    /// ceux sans coffre (GERER_PC, :1628-1677) ; son entourage « RSAL », « CAC », « DELP », « CSE » ou « E », trie par role (:1680-1709) ;
    /// ses dirigeants « DIR », le premier aussi « PDIR » avant lui, LIBENTITE = sa fonction (:1711-1767) ; ses intervenants « HUI », « COMP »,
    /// « EXPPC », « CTRL », « CI » puis les autres « IPC », tries par fonction, leur coffre celui de leur repertoire quand leur fonction a un
    /// type de coffre (IntervenantPC.NomCoffre, :138-151 ; :1769-1812) ; ses etablissements dans un autre greffe « ETSEXT » (:1814-1830) ;
    /// ses creanciers « CREAN » et leur mandataire « CREAN_MDJ », chacun une fois par libelle et adresse (:1832-1878) ; le registre dont
    /// elle depend « RMPC » (PRCLL_RM_DEPENDANT actif), sinon tous les RM actifs (:1880-1910) ; enfin les institutionnels de la PC, hors RM
    /// tries par type, puis les RM en « INST_RM » (RecupDestEditLot2DestinataireInstitutionnelForPc, :2241-2274). L'instance de travail de la
    /// PC (PC.instanceDeTravail, :1912-1925) n'y est pas : un champ que les processus de RIG v2 posent en memoire, nul pour une PC lue.
    /// </summary>
    internal static async Task<List<Destinataire>> ListePcAsync(GesteEnCours geste, int idPc, CancellationToken ct)
    {
        if (geste.ActeursDePc is not { } gardes) return await LirePcAsync(geste, idPc, ct);
        if (!gardes.TryGetValue(idPc, out var lus)) gardes[idPc] = lus = await LirePcAsync(geste, idPc, ct);
        return [.. lus.Select(d => d.Copie())];
    }

    private static async Task<List<Destinataire>> LirePcAsync(GesteEnCours geste, int idPc, CancellationToken ct)
    {
        var liste = new List<Destinataire>();
        SqlParameter[] Id() => [new("@id", idPc)];
        var colPc = await RelancesRsurv.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct);
        if (!colPc.Contains("PRCLL_ID_PRCLL")) return liste;
        var colExt = await RelancesRsurv.ColonnesAsync(geste, "v2.DEBITEUR_AUTRE", ct);
        var avecExt = Toutes(colExt, "DBTAT_ID_PRCLL", "DBTAT_ID_DBTAT", "DBTAT_NOM_DEBITEUR");
        var nomPc = avecExt && colPc.Contains("PRCLL_NOM_DEBITEUR_PRINCIPAL")
            ? "CASE WHEN EXISTS (SELECT 1 FROM v2.DEBITEUR_AUTRE AS x WHERE x.DBTAT_ID_PRCLL = p.PRCLL_ID_PRCLL) THEN p.PRCLL_NOM_DEBITEUR_PRINCIPAL ELSE p.PRCLL_NOM_AFFAIRE END"
            : Ou(colPc, "PRCLL_NOM_AFFAIRE", "p");
        await SourceAsync(geste, liste, Nom.Texte, new Dictionary<string, string>
        {
            ["Code"] = "'PC'", ["Valeur"] = Ou(colPc, "PRCLL_NUMERO_SOURCE", "p"), ["P1"] = nomPc, ["IdAdr"] = Ou(colPc, "PRCLL_ID_ADRBS", "p", "int"),
            ["Cle"] = Ou(colPc, "PRCLL_NUMERO_SOURCE", "p"),
        }, "FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id", ct, Id());
        if (avecExt)
            await SourceAsync(geste, liste, Nom.Texte, new Dictionary<string, string>
            {
                ["Code"] = "'PC'", ["Valeur"] = "CONVERT(varchar(40), d.DBTAT_ID_DBTAT)", ["P1"] = "d.DBTAT_NOM_DEBITEUR", ["IdAdr"] = Ou(colExt, "DBTAT_ID_ADRBS", "d", "int"),
                ["Cle"] = colExt.Contains("DBTAT_ID_DSRCS") && colExt.Contains("DBTAT_ID_NINSC")
                    ? "CASE WHEN d.DBTAT_ID_DSRCS IS NOT NULL THEN 'DEBITEUR_AUTRE_DOSSIER_RCS_' + CONVERT(varchar(20), d.DBTAT_ID_DSRCS) WHEN d.DBTAT_ID_NINSC IS NOT NULL THEN 'DEBITEUR_AUTRE_NON_INSCRIT_' + CONVERT(varchar(20), d.DBTAT_ID_NINSC) ELSE '' END"
                    : "''",
            }, $"FROM v2.DEBITEUR_AUTRE AS d WHERE d.DBTAT_ID_PRCLL = @id ORDER BY {(colExt.Contains("DBTAT_NUM_ORDRE") ? "d.DBTAT_NUM_ORDRE, " : "")}d.DBTAT_ID_DBTAT", ct, Id());
        await OrganesAsync(geste, liste, "PRCLL", idPc, estPc: true, ct);

        // Les intervenants (:1769-1812) : HUI, COMP, EXP (« EXPPC »), CTRL, CI d'abord, puis les autres « IPC », chacun trie par fonction.
        var colInt = await RelancesRsurv.ColonnesAsync(geste, "v2.INTERVENANT_PC", ct);
        if (Toutes(colInt, "INTRP_ID_PRCLL", "INTRP_ID_INTRP", "INTRP_FONCTION_PC", "INTRP_CIVILITE", "INTRP_NOM"))
        {
            var (colRep, colFct) = (await RelancesRsurv.ColonnesAsync(geste, "v2.INTERVENANT_PC_REPER", ct), await RelancesRsurv.ColonnesAsync(geste, "v2.FONCTION_PC", ct));
            var coffre = colInt.Contains("INTRP_ID_INTRPR") && Toutes(colRep, "INTRPR_ID_INTRPR", "INTRPR_NOM_COFFRE") && colFct.Contains("R_FONCTIONPC_TYPE_COFFRE_EXPERIAN")
                ? $"""
                  (SELECT TOP (1) CASE WHEN {Ou(colRep, "INTRPR_DATE_DEMARRAGE_COFFRE", "rp", "date")} > @auj THEN NULL ELSE rp.INTRPR_NOM_COFFRE END
                   FROM v2.INTERVENANT_PC_REPER AS rp JOIN v2.FONCTION_PC AS f ON f.R_FONCTIONPC_VALEUR = i.INTRP_FONCTION_PC
                   WHERE rp.INTRPR_ID_INTRPR = i.INTRP_ID_INTRPR AND f.R_FONCTIONPC_TYPE_COFFRE_EXPERIAN IS NOT NULL)
                  """
                : "CAST(NULL AS nvarchar(100))";
            await SourceAsync(geste, liste, Nom.Complet, new Dictionary<string, string>
            {
                ["Code"] = "CASE i.INTRP_FONCTION_PC WHEN 'EXP' THEN 'EXPPC' WHEN 'HUI' THEN 'HUI' WHEN 'COMP' THEN 'COMP' WHEN 'CTRL' THEN 'CTRL' WHEN 'CI' THEN 'CI' ELSE 'IPC' END",
                ["Valeur"] = $"CONVERT(varchar(40), {Ou(colInt, "INTRP_NUMERO_SOURCE", "i")})", ["Civ"] = "i.INTRP_CIVILITE", ["Abr"] = await AbregeAsync(geste, "i.INTRP_CIVILITE", ct),
                ["P1"] = "i.INTRP_NOM", ["P2"] = Ou(colInt, "INTRP_COMPLEMENT_NOM", "i"), ["IdAdr"] = Ou(colInt, "INTRP_ID_ADRBS", "i", "int"),
                ["Email"] = Ou(colInt, "INTRP_ADRESSE_MAIL", "i"), ["Coffre"] = coffre, ["Cle"] = $"CONVERT(varchar(40), {Ou(colInt, "INTRP_NUMERO_SOURCE", "i")})",
            }, """
               FROM v2.INTERVENANT_PC AS i WHERE i.INTRP_ID_PRCLL = @id
               ORDER BY CASE WHEN i.INTRP_FONCTION_PC IN ('HUI', 'COMP', 'EXP', 'CTRL', 'CI') THEN 0 ELSE 1 END, i.INTRP_FONCTION_PC, i.INTRP_ID_INTRP
               """, ct, [new("@id", idPc), new("@auj", geste.Maintenant.Date)]);
        }
        await EtablissementsExterieursAsync(geste, liste, "PRCLL", idPc, ct);

        // Les creanciers (:1832-1878) : par creance, son creancier « CREAN » puis le mandataire du creancier « CREAN_MDJ », chacun une seule
        // fois par libelle et adresse ; une creance sans creancier n'ajoute un « CREAN » vide que s'il n'y en a aucun.
        var (colCrn, colCre, colMdt) = (await RelancesRsurv.ColonnesAsync(geste, "v2.CREANCE_PC", ct), await RelancesRsurv.ColonnesAsync(geste, "v2.CREANCIER_PC", ct),
                                        await RelancesRsurv.ColonnesAsync(geste, "v2.MANDATAIRE", ct));
        if (Toutes(colCrn, "CRNPC_ID_PRCLL", "CRNPC_ID_CRNPC", "CRNPC_ID_CREPC") && Toutes(colCre, "CREPC_ID_CREPC", "CREPC_CIVILITE", "CREPC_NOM"))
        {
            var creances = new List<(int Creance, int? Creancier, int? Mandataire)>();
            var mdt = colCre.Contains("CREPC_ID_MNDTR") && Toutes(colMdt, "MNDTR_ID_MNDTR", "MNDTR_NOM") ? "cr.CREPC_ID_MNDTR" : "CAST(NULL AS int)";
            await using (var r = await geste.LireAsync($"""
                SELECT c.CRNPC_ID_CRNPC, cr.CREPC_ID_CREPC, {mdt} FROM v2.CREANCE_PC AS c LEFT JOIN v2.CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC
                WHERE c.CRNPC_ID_PRCLL = @id ORDER BY {(colCrn.Contains("CRNPC_NUM_ORDRE") ? "c.CRNPC_NUM_ORDRE, " : "")}c.CRNPC_ID_CRNPC
                """, ct, new SqlParameter("@id", idPc)))
                while (await r.ReadAsync(ct))
                    creances.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture)));
            foreach (var (creance, creancier, mandataire) in creances)
            {
                if (creancier is not { } idCre)
                {
                    if (!liste.Any(e => e.Code == "CREAN"))
                        liste.Add(new Destinataire { Code = "CREAN", Valeur = creance.ToString(CultureInfo.InvariantCulture), Cle = "CREANCE_PC_SANS_CREANCIER" });
                    continue;
                }
                await SourceAsync(geste, liste, Nom.Complet, new Dictionary<string, string>
                {
                    ["Code"] = "'CREAN'", ["Valeur"] = "CONVERT(varchar(40), cr.CREPC_ID_CREPC)", ["Civ"] = "cr.CREPC_CIVILITE", ["Abr"] = await AbregeAsync(geste, "cr.CREPC_CIVILITE", ct),
                    ["P1"] = "cr.CREPC_NOM", ["IdAdr"] = Ou(colCre, "CREPC_ID_ADRBS", "cr", "int"),
                    ["Cle"] = $"'CREANCIER_PC_' + ISNULL(cr.CREPC_NOM, '') + '_' + ISNULL(CONVERT(varchar(20), {Ou(colCre, "CREPC_ID_ADRBS", "cr", "int")}), '')",
                }, "FROM v2.CREANCIER_PC AS cr WHERE cr.CREPC_ID_CREPC = @c", ct, [new("@c", idCre)], dedoublonner: true);
                if (mandataire is { } idMdt)
                    await SourceAsync(geste, liste, Nom.Complet, new Dictionary<string, string>
                    {
                        ["Code"] = "'CREAN_MDJ'", ["Valeur"] = "CONVERT(varchar(40), m.MNDTR_ID_MNDTR)", ["Civ"] = Ou(colMdt, "MNDTR_CIVILITE", "m"),
                        ["Abr"] = colMdt.Contains("MNDTR_CIVILITE") ? await AbregeAsync(geste, "m.MNDTR_CIVILITE", ct) : "CAST(NULL AS varchar(40))",
                        ["P1"] = "m.MNDTR_NOM", ["IdAdr"] = Ou(colMdt, "MNDTR_ID_ADRBS", "m", "int"), ["Email"] = Ou(colMdt, "MNDTR_ADRESSE_MAIL", "m"),
                        ["Cle"] = "'CREAN_MDJ_' + CONVERT(varchar(20), m.MNDTR_ID_MNDTR)",
                    }, "FROM v2.MANDATAIRE AS m WHERE m.MNDTR_ID_MNDTR = @m", ct, [new("@m", idMdt)], dedoublonner: true);
            }
        }
        await RegistreDependantAsync(geste, liste, "v2.PROCEDURE_COLLECTIVE", "PRCLL", idPc, coffreSiDependant: true, ct);
        liste.AddRange(await InstitutionnelsPcAsync(geste, ct));
        return liste;
    }

    /// <summary>
    /// La liste des destinataires d'une PREVENTION (RecupDestEditLot2FROMPrevention, :1938-2173) : « PRV » (PREVE_NOM_AFFAIRE, son adresse),
    /// ses juges, ses mandataires (sans « SC »), son entourage (« EPRV » hors RSAL, CAC, DELP, CSE ; non trie), ses dirigeants, ses
    /// etablissements exterieurs, le registre dont elle depend « RMPC » (PREVE_RM_DEPENDANT, sans coffre), sinon tous les RM, puis les
    /// institutionnels (RecupDestEditLot2DestinataireInstitutionnelForPrv, :2279-2319).
    /// </summary>
    internal static async Task<List<Destinataire>> ListePreventionAsync(GesteEnCours geste, int idPv, CancellationToken ct)
    {
        var liste = new List<Destinataire>();
        var colPv = await RelancesRsurv.ColonnesAsync(geste, "v2.PREVENTION", ct);
        if (!colPv.Contains("PREVE_ID_PREVE")) return liste;
        await SourceAsync(geste, liste, Nom.Texte, new Dictionary<string, string>
        {
            ["Code"] = "'PRV'", ["Valeur"] = Ou(colPv, "PREVE_NUMERO_SOURCE", "p"), ["P1"] = Ou(colPv, "PREVE_NOM_AFFAIRE", "p"),
            ["IdAdr"] = Ou(colPv, "PREVE_ID_ADRBS", "p", "int"), ["Cle"] = Ou(colPv, "PREVE_NUMERO_SOURCE", "p"),
        }, "FROM v2.PREVENTION AS p WHERE p.PREVE_ID_PREVE = @id", ct, [new("@id", idPv)]);
        await OrganesAsync(geste, liste, "PREVE", idPv, estPc: false, ct);
        await EtablissementsExterieursAsync(geste, liste, "PREVE", idPv, ct);
        await RegistreDependantAsync(geste, liste, "v2.PREVENTION", "PREVE", idPv, coffreSiDependant: false, ct);
        liste.AddRange(await InstitutionnelsPcAsync(geste, ct));
        return liste;
    }

    /// <summary>Les juges, mandataires, entourage et dirigeants d'une PC (…_ID_PRCLL) ou d'une prevention (…_ID_PREVE) : memes tables
    /// (:1607-1767 ; :1968-2097). Un juge d'une PC a pour valeur ETJCM_ID_JUG, d'une prevention JUG_ID_JUG : le meme nombre.</summary>
    private static async Task OrganesAsync(GesteEnCours geste, List<Destinataire> liste, string lien, int id, bool estPc, CancellationToken ct)
    {
        SqlParameter[] Id() => [new("@id", id), new("@auj", geste.Maintenant.Date)];
        var (colEj, colJug, colGer, colMnd, colEnt, colDir) =
            (await RelancesRsurv.ColonnesAsync(geste, "v2.ETRE_JUGE_COMM", ct), await RelancesRsurv.ColonnesAsync(geste, "v2.JUGE", ct),
             await RelancesRsurv.ColonnesAsync(geste, "v2.GERER_PC", ct), await RelancesRsurv.ColonnesAsync(geste, "v2.MANDATAIRE_PC", ct),
             await RelancesRsurv.ColonnesAsync(geste, "v2.ENTOURAGE_PC", ct), await RelancesRsurv.ColonnesAsync(geste, "v2.DIRIGEANT_PC", ct));
        if (Toutes(colEj, "ETJCM_ID_" + lien, "ETJCM_ID_ETJCM", "ETJCM_FONCTION_PC") && Toutes(colJug, "JUG_ID_JUG", "JUG_CIVILITE", "JUG_NOM"))
            await SourceAsync(geste, liste, Nom.Complet, new Dictionary<string, string>
            {
                ["Code"] = "ej.ETJCM_FONCTION_PC", ["Valeur"] = "CONVERT(varchar(40), j.JUG_ID_JUG)", ["Civ"] = "j.JUG_CIVILITE", ["Abr"] = await AbregeAsync(geste, "j.JUG_CIVILITE", ct),
                ["P1"] = "j.JUG_NOM", ["P2"] = Ou(colJug, "JUG_PRENOM", "j"), ["IdAdr"] = Ou(colJug, "JUG_ID_ADRBS", "j", "int"), ["Email"] = Ou(colJug, "JUG_ADRESSE_MAIL", "j"),
                ["Cle"] = "'ETRE_JUGE_COMM_' + CONVERT(varchar(20), j.JUG_ID_JUG)",
            }, $"""
               FROM v2.ETRE_JUGE_COMM AS ej JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
               WHERE ej.ETJCM_ID_{lien} = @id{(colEj.Contains("ETJCM_FIN_MISSION") ? " AND ISNULL(ej.ETJCM_FIN_MISSION, 0) = 0" : "")} ORDER BY ej.ETJCM_ID_ETJCM
               """, ct, Id());
        if (Toutes(colGer, "GRRPC_ID_" + lien, "GRRPC_ID_GRRPC", "GRRPC_FONCTION_PC", "GRRPC_ID_MNDPC") && Toutes(colMnd, "MNDPC_ID_MNDPC", "MNDPC_NOM"))
        {
            // MandatairePC.NomCoffre (MandatairePC.cs:86-93) : vide avant la date de demarrage du coffre.
            var coffre = colMnd.Contains("MNDPC_NOM_COFFRE")
                ? $"CASE WHEN {Ou(colMnd, "MNDPC_DATE_DEMARRAGE_COFFRE", "m", "date")} > @auj THEN '' ELSE ISNULL(m.MNDPC_NOM_COFFRE, '') END" : "''";
            await SourceAsync(geste, liste, Nom.Complet, new Dictionary<string, string>
            {
                ["Code"] = "g.GRRPC_FONCTION_PC", ["Code2"] = estPc ? $"CASE WHEN {coffre} = '' THEN RTRIM(g.GRRPC_FONCTION_PC) + 'SC' ELSE '' END" : "''",
                ["Valeur"] = "CONVERT(varchar(40), g.GRRPC_ID_MNDPC)", ["Civ"] = Ou(colMnd, "MNDPC_CIVILITE", "m"),
                ["Abr"] = colMnd.Contains("MNDPC_CIVILITE") ? await AbregeAsync(geste, "m.MNDPC_CIVILITE", ct) : "CAST(NULL AS varchar(40))",
                ["P1"] = "m.MNDPC_NOM", ["P2"] = Ou(colMnd, "MNDPC_COMPLEMENT_NOM", "m"), ["IdAdr"] = Ou(colMnd, "MNDPC_ID_ADRBS", "m", "int"),
                ["Email"] = Ou(colMnd, "MNDPC_ADRESSE_MAIL", "m"), ["Coffre"] = coffre, ["Reference"] = Ou(colGer, "GRRPC_NUMERO_INTERNE", "g"),
                ["Cle"] = "'GERER_PC_' + RTRIM(g.GRRPC_FONCTION_PC) + '_' + CONVERT(varchar(20), g.GRRPC_ID_MNDPC)",
            }, $"""
               FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
               WHERE g.GRRPC_ID_{lien} = @id{(colGer.Contains("GRRPC_FIN_MISSION") ? " AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0" : "")} ORDER BY g.GRRPC_ID_GRRPC
               """, ct, Id());
        }
        if (Toutes(colEnt, "ERGPC_ID_" + lien, "ERGPC_ID_ERGPC", "ERGPC_ROLE_ENTOURAGE", "ERGPC_CIVILITE"))
            await SourceAsync(geste, liste, Nom.Entourage, new Dictionary<string, string>
            {
                ["Code"] = $"CASE WHEN e.ERGPC_ROLE_ENTOURAGE IN ('RSAL', 'CAC', 'DELP', 'CSE') THEN e.ERGPC_ROLE_ENTOURAGE ELSE '{(estPc ? "E" : "EPRV")}' END",
                ["Valeur"] = $"CONVERT(varchar(40), {Ou(colEnt, "ERGPC_NUMERO_SOURCE", "e")})", ["Civ"] = "e.ERGPC_CIVILITE", ["Abr"] = await AbregeAsync(geste, "e.ERGPC_CIVILITE", ct),
                ["P1"] = Ou(colEnt, "ERGPC_NOM_USAGE", "e"), ["P2"] = Ou(colEnt, "ERGPC_PRENOMS", "e"), ["P3"] = Ou(colEnt, "ERGPC_DENOMINATION", "e"),
                ["IdAdr"] = Ou(colEnt, "ERGPC_ID_ADRBS", "e", "int"), ["Email"] = Ou(colEnt, "ERGPC_ADRESSE_MAIL", "e"),
                ["Cle"] = $"CONVERT(varchar(40), {Ou(colEnt, "ERGPC_NUMERO_SOURCE", "e")})",
            }, $"FROM v2.ENTOURAGE_PC AS e WHERE e.ERGPC_ID_{lien} = @id ORDER BY {(estPc ? "e.ERGPC_ROLE_ENTOURAGE, " : "")}e.ERGPC_ID_ERGPC", ct, Id());
        if (Toutes(colDir, "DRGPC_ID_" + lien, "DRGPC_ID_DRGPC", "DRGPC_CIVILITE"))
            await SourceAsync(geste, liste, Nom.Dirigeant, new Dictionary<string, string>
            {
                ["Code"] = "'DIR'", ["Code2"] = colDir.Contains("DRGPC_NUM_ORDRE") ? "CASE WHEN d.DRGPC_NUM_ORDRE = 1 THEN 'PDIR' ELSE '' END" : "''",
                ["Valeur"] = $"CONVERT(varchar(40), {Ou(colDir, "DRGPC_NUMERO_SOURCE", "d")})", ["Civ"] = "d.DRGPC_CIVILITE", ["Abr"] = await AbregeAsync(geste, "d.DRGPC_CIVILITE", ct),
                ["P1"] = Ou(colDir, "DRGPC_NOM_USAGE", "d"), ["P2"] = Ou(colDir, "DRGPC_PRENOMS", "d"), ["P3"] = Ou(colDir, "DRGPC_DENOMINATION", "d"),
                ["IdAdr"] = Ou(colDir, "DRGPC_ID_ADRBS", "d", "int"), ["Email"] = Ou(colDir, "DRGPC_ADRESSE_MAIL", "d"), ["Libentite"] = Ou(colDir, "DRGPC_FONCTION_DIRIGEANT", "d"),
                ["Cle"] = $"CONVERT(varchar(40), {Ou(colDir, "DRGPC_NUMERO_SOURCE", "d")})",
            }, $"FROM v2.DIRIGEANT_PC AS d WHERE d.DRGPC_ID_{lien} = @id ORDER BY {(colDir.Contains("DRGPC_NUM_ORDRE") ? "d.DRGPC_NUM_ORDRE, " : "")}d.DRGPC_ID_DRGPC", ct, Id());
    }

    /// <summary>Les etablissements dans un autre greffe « ETSEXT » (ListeEtablissementsPCExterieurs, ProcedureCollective.cs:945-959 : type
    /// d'adresse pose, greffe renseigne et different de celui du greffe, tries par ordre ; :1814-1830) : le nom, l'adresse (CODE_GREFFE.GetAdresse,
    /// CODE_GREFFE.cs:273-291) et le pays du greffe.</summary>
    private static async Task EtablissementsExterieursAsync(GesteEnCours geste, List<Destinataire> liste, string lien, int id, CancellationToken ct)
    {
        var (colEtb, colCg, colTv) = (await RelancesRsurv.ColonnesAsync(geste, "v2.ETABLISSEMENT_PC", ct), await RelancesRsurv.ColonnesAsync(geste, "ref.Greffe", ct),
                                      await RelancesRsurv.ColonnesAsync(geste, "ref.TypeVoie", ct));
        if (!Toutes(colEtb, "ETBPC_ID_" + lien, "ETBPC_ID_ETBPC", "ETBPC_CODE_GREFFE")
            || !Toutes(colCg, "Code", "NomGreffe", "NomVoie", "CodePostal", "LocalitePostale"))
            return;
        string Cg(string c) => $"ISNULL({Ou(colCg, c, "cg")}, '')";
        var typeVoie = colTv.Contains("LibelleEdition") && colCg.Contains("TypeVoie")
            ? "ISNULL((SELECT TOP (1) tv.LibelleEdition FROM ref.TypeVoie AS tv WHERE tv.Code = cg.TypeVoie), ISNULL(cg.TypeVoie, ''))"
            : Cg("TypeVoie");
        await SourceAsync(geste, liste, Nom.Texte, new Dictionary<string, string>
        {
            ["Code"] = "'ETSEXT'", ["Valeur"] = "e.ETBPC_CODE_GREFFE", ["P1"] = "cg.NomGreffe", ["Pays"] = Ou(colCg, "Pays", "cg"),
            ["Adresse"] = $"LTRIM(RTRIM({Cg("NumeroVoie")} + ' ' + {Cg("ComplementNumero")} + ' ' + {typeVoie} + ' ' + {Cg("NomVoie")})) + CHAR(13) + CHAR(10) + LTRIM(RTRIM({Cg("CodePostal")} + ' ' + {Cg("LocalitePostale")}))",
            ["Cle"] = $"'ETABLISSEMENT_PC_' + e.ETBPC_CODE_GREFFE + '_' + ISNULL(CONVERT(varchar(20), {Ou(colEtb, "ETBPC_ID_ADRBS", "e", "int")}), '')",
        }, $"""
           FROM v2.ETABLISSEMENT_PC AS e JOIN ref.Greffe AS cg ON cg.Code = e.ETBPC_CODE_GREFFE
           WHERE e.ETBPC_ID_{lien} = @id AND ISNULL(e.ETBPC_CODE_GREFFE, '') NOT IN ('', @greffe){(colEtb.Contains("ETBPC_TYPE_ADRESSE") ? " AND e.ETBPC_TYPE_ADRESSE IS NOT NULL" : "")}
           ORDER BY {(colEtb.Contains("ETBPC_NUM_ORDRE") ? "e.ETBPC_NUM_ORDRE, " : "")}e.ETBPC_ID_ETBPC
           """, ct, [new("@id", id), new("@greffe", await BodaccV2.CodeGreffeAsync(geste, ct) ?? "")]);
    }

    /// <summary>« RMPC » : le registre dont la PC ou la prevention depend (…_RM_DEPENDANT, GetDestinataireInstitutionnel) s'il est actif, sinon
    /// tous les RM actifs (:1880-1910 ; :2142-2168) ; le coffre du registre dependant seulement pour une PC (:1888), celui de chaque RM sinon.</summary>
    private static async Task RegistreDependantAsync(GesteEnCours geste, List<Destinataire> liste, string table, string prefixe, int id, bool coffreSiDependant,
                                                     CancellationToken ct)
    {
        var colDi = await RelancesRsurv.ColonnesAsync(geste, "v2.DESTINATAIRE_INSTITUTIONNEL", ct);
        if (!Toutes(colDi, "DTINS_TYPE", "DTINS_CODE", "DTINS_LIBELLE", "DTINS_ACTIF")) return;
        var colP = await RelancesRsurv.ColonnesAsync(geste, table, ct);
        var rm = colP.Contains(prefixe + "_RM_DEPENDANT") ? $"p.{prefixe}_RM_DEPENDANT" : "CAST(NULL AS varchar(20))";
        var coffre = Coffre(colDi);
        await SourceAsync(geste, liste, Nom.Texte, new Dictionary<string, string>
        {
            ["Code"] = "'RMPC'", ["Valeur"] = "di.DTINS_CODE", ["P1"] = "di.DTINS_LIBELLE", ["Adresse"] = Ou(colDi, "DTINS_BLOC_ADRESSE", "di"),
            ["Email"] = Ou(colDi, "DTINS_ADRESSE_MAIL", "di"), ["Cle"] = "'DESTINATAIRE_INSTITUTIONNEL_' + di.DTINS_CODE",
            ["Coffre"] = coffreSiDependant ? coffre : $"CASE WHEN di.DTINS_CODE = rm.Rm THEN NULL ELSE {coffre} END",
        }, $"""
           FROM v2.DESTINATAIRE_INSTITUTIONNEL AS di
           CROSS APPLY (SELECT {rm} AS Rm FROM {table} AS p WHERE p.{prefixe}_ID_{prefixe} = @id) AS rm
           WHERE di.DTINS_ACTIF = 1
             AND (di.DTINS_CODE = rm.Rm OR (di.DTINS_TYPE = 'RM' AND NOT EXISTS (SELECT 1 FROM v2.DESTINATAIRE_INSTITUTIONNEL AS d2 WHERE d2.DTINS_CODE = rm.Rm AND d2.DTINS_ACTIF = 1)))
           ORDER BY di.DTINS_TYPE, di.DTINS_CODE
           """, ct, [new("@id", id), new("@auj", geste.Maintenant.Date)]);
    }

    /// <summary>DestinataireInstitutionnel.NomCoffre : vide avant la date de demarrage du coffre (le calcul des institutionnels).</summary>
    private static string Coffre(HashSet<string> colDi) => colDi.Contains("DTINS_NOM_COFFRE")
        ? $"CASE WHEN {Ou(colDi, "DTINS_DATE_DEMARRAGE_COFFRE", "di", "date")} > @auj THEN '' ELSE di.DTINS_NOM_COFFRE END" : "CAST(NULL AS nvarchar(100))";

    /// <summary>Les institutionnels d'une PC ou d'une prevention (RecupDestEditLot2DestinataireInstitutionnelForPc, :2241-2274, et ForPrv,
    /// :2279-2319) : les actifs hors RM tries par type, puis les RM actifs sous « INST_RM ».</summary>
    private static async Task<List<Destinataire>> InstitutionnelsPcAsync(GesteEnCours geste, CancellationToken ct)
    {
        var tous = await DestinatairesInstanceAsync(geste, ct);
        return [.. tous.Where(e => e.Code != "INST_RM"), .. tous.Where(e => e.Code == "INST_RM")];
    }

    /// <summary>« VREXT » : la juridiction exterieure de chaque voie de recours des decisions de l'instance, si elle n'est pas le greffe
    /// (:1414-1463) ; libelle et adresse de JURIDICTION_EXTERIEURE composes comme RIG v2 (:1430-1455).</summary>
    private static async Task<List<Destinataire>> RecoursAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var liste = new List<Destinataire>();
        var (colVr, colJe, colDj) = (await RelancesRsurv.ColonnesAsync(geste, "v2.VOIE_RECOURS", ct), await RelancesRsurv.ColonnesAsync(geste, "v2.JURIDICTION_EXTERIEURE", ct),
                                     await RelancesRsurv.ColonnesAsync(geste, "v2.DECISION_JUDICIAIRE", ct));
        if (!Toutes(colVr, "VRCRS_JURIDICTION_EXTERIEURE", "VRCRS_ID_DCJDC", "VRCRS_ID_VRCRS") || !Toutes(colDj, "DCJDC_ID_DCJDC", "DCJDC_ID_INSTN")) return liste;
        var colTv = await RelancesRsurv.ColonnesAsync(geste, "ref.TypeVoie", ct);
        var avecJe = colJe.Contains("R_JURIDICTIO_VALEUR");
        string J(string c) => avecJe ? Ou(colJe, "R_JURIDICTIO_" + c, "je") : "CAST(NULL AS nvarchar(400))";
        var typeVoie = avecJe && colTv.Contains("Libelle") && colJe.Contains("R_JURIDICTIO_TYPE_VOIE")
            ? $"ISNULL((SELECT TOP (1) tv.Libelle FROM ref.TypeVoie AS tv WHERE tv.Code = je.R_JURIDICTIO_TYPE_VOIE), je.R_JURIDICTIO_TYPE_VOIE)"
            : J("TYPE_VOIE");
        var lus = new List<(string Valeur, string Cle, string Libelle, string[] P)>();
        await using (var r = await geste.LireAsync($"""
            SELECT v.VRCRS_JURIDICTION_EXTERIEURE AS Valeur, {Ou(colVr, "VRCRS_NUMERO_SOURCE_VR", "v")} AS Cle, {J("LIBELLE_ECRAN")} AS Libelle, {J("NUM_VOIE")} AS NumVoie,
                   {J("COMPLEMENT_NO")} AS Complement, {typeVoie} AS TypeVoie, {J("NOM_VOIE")} AS NomVoie, {J("SUITE_ADRESSE")} AS Suite,
                   {J("BOITE_POSTALE")} AS Bp, {J("CODE_POSTAL")} AS Cp, {J("LOCALITE_POSTALE")} AS Localite, {J("CEDEX")} AS Cedex
            FROM v2.VOIE_RECOURS AS v JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_ID_DCJDC = v.VRCRS_ID_DCJDC
            {(avecJe ? "LEFT JOIN v2.JURIDICTION_EXTERIEURE AS je ON je.R_JURIDICTIO_VALEUR = v.VRCRS_JURIDICTION_EXTERIEURE" : "")}
            WHERE d.DCJDC_ID_INSTN = @i AND ISNULL(v.VRCRS_JURIDICTION_EXTERIEURE, '') NOT IN ('', @greffe)
            ORDER BY {(colDj.Contains("DCJDC_NUM_ORDRE") ? "d.DCJDC_NUM_ORDRE, " : "")}d.DCJDC_ID_DCJDC, {(colVr.Contains("VRCRS_NUM_ORDRE") ? "v.VRCRS_NUM_ORDRE, " : "")}v.VRCRS_ID_VRCRS
            """, ct, new SqlParameter("@i", idInstance), new SqlParameter("@greffe", await BodaccV2.CodeGreffeAsync(geste, ct) ?? "")))
            while (await r.ReadAsync(ct))
                lus.Add((FormeLigne.Texte(r, "Valeur"), FormeLigne.Texte(r, "Cle"), FormeLigne.Texte(r, "Libelle"),
                         new[] { "NumVoie", "Complement", "TypeVoie", "NomVoie", "Suite", "Bp", "Cp", "Localite", "Cedex" }.Select(c => r[c] is DBNull ? "\0" : FormeLigne.Texte(r, c)).ToArray()));
        foreach (var (valeur, cle, libelle, p) in lus)
            liste.Add(new Destinataire { Code = "VREXT", Valeur = valeur, Libelle = libelle, Adresse = AdresseJuridiction(p), Cle = cle });
        return liste;
    }

    /// <summary>L'adresse d'une juridiction exterieure telle que RIG v2 la compose (DestinatairesEditionsLot2.cs:1438-1455) ; les parties
    /// <paramref name="p"/> : n° de voie, complement, type de voie (libelle), nom de voie, suite, boite postale, code postal, localite, cedex
    /// (« \0 » : colonne nulle, que RIG v2 saute pour la boite postale, le code postal et le cedex).</summary>
    private static string AdresseJuridiction(string[] p)
    {
        string V(int i) => p[i] == "\0" ? "" : p[i];
        const string Rl = "\r\n";
        var a = $"{V(0)} {V(1)} {V(2)} {V(3)}".Trim();
        if (a != "") a += Rl;
        a = (a + V(4)).Trim();
        if (a != "") a += Rl;
        if (p[5] != "\0") a = (a + "BP " + V(5)).Trim();
        if (a != "") a += Rl;
        if (p[6] != "\0") a = (a + " " + V(6)).Trim();
        a = (a + " " + V(7)).Trim();
        if (a != "") a += Rl;
        if (p[8] != "\0") a = (a + "CEDEX " + V(8)).Trim();
        return a.Replace("  ", " ", StringComparison.Ordinal).Replace(Rl + Rl, Rl, StringComparison.Ordinal);
    }

    /// <summary>« PRINC », « MARD » : le juge principal et le mediateur de l'instance (ListeJugesInstance, :1465-1482), leur nom complet,
    /// leur adresse et leur courriel.</summary>
    private static async Task<List<Destinataire>> JugesInstanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var liste = new List<Destinataire>();
        var (colJi, colJug) = (await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE_JUGE", ct), await RelancesRsurv.ColonnesAsync(geste, "v2.JUGE", ct));
        if (!Toutes(colJi, "JUGIN_QUALIF_JUGE", "JUGIN_ID_JUG", "JUGIN_ID_INSTN", "JUGIN_ID_JUGIN") || !Toutes(colJug, "JUG_ID_JUG", "JUG_CIVILITE", "JUG_NOM")) return liste;
        await SourceAsync(geste, liste, Nom.Complet, new Dictionary<string, string>
        {
            ["Code"] = "ji.JUGIN_QUALIF_JUGE", ["Valeur"] = "CONVERT(varchar(40), j.JUG_ID_JUG)", ["Civ"] = "j.JUG_CIVILITE", ["Abr"] = await AbregeAsync(geste, "j.JUG_CIVILITE", ct),
            ["P1"] = "j.JUG_NOM", ["P2"] = Ou(colJug, "JUG_PRENOM", "j"), ["IdAdr"] = Ou(colJug, "JUG_ID_ADRBS", "j", "int"), ["Email"] = Ou(colJug, "JUG_ADRESSE_MAIL", "j"),
            ["Cle"] = "'INSTANCE_JUGE_' + CONVERT(varchar(20), j.JUG_ID_JUG) + '_' + ji.JUGIN_QUALIF_JUGE",
        }, """
           FROM v2.INSTANCE_JUGE AS ji JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ji.JUGIN_ID_JUG
           WHERE ji.JUGIN_ID_INSTN = @i AND ji.JUGIN_QUALIF_JUGE IN ('PRINC', 'MARD') ORDER BY ji.JUGIN_ID_JUGIN
           """, ct, [new("@i", idInstance)]);
        return liste;
    }

    /// <summary>Les destinataires institutionnels actifs, par type (RecupDestEditLot2DestinataireInstitutionnelForInstanceOrMesure) ;
    /// aussi la liste de l'edition d'une decision (EcrivainMiseAuPointChambres.EditionDecisionAsync).</summary>
    internal static async Task<List<Destinataire>> DestinatairesInstanceAsync(GesteEnCours geste, CancellationToken ct)
    {
        var liste = new List<Destinataire>();
        await using var r = await geste.LireAsync("""
            SELECT DTINS_CODE, DTINS_TYPE, DTINS_LIBELLE, DTINS_BLOC_ADRESSE, DTINS_ADRESSE_MAIL,
                   CASE WHEN DTINS_DATE_DEMARRAGE_COFFRE > CAST(GETDATE() AS date) THEN '' ELSE DTINS_NOM_COFFRE END AS NomCoffre
            FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_ACTIF = 1 ORDER BY DTINS_TYPE, DTINS_CODE
            """, ct);
        while (await r.ReadAsync(ct))
            liste.Add(new Destinataire
            {
                Code = "INST_" + FormeLigne.Texte(r, "DTINS_TYPE"), Valeur = FormeLigne.Texte(r, "DTINS_CODE"),
                Libelle = FormeLigne.Texte(r, "DTINS_LIBELLE"), Adresse = Bloc(r, "DTINS_BLOC_ADRESSE"),
                Email = FormeLigne.Texte(r, "DTINS_ADRESSE_MAIL"), NomCoffre = FormeLigne.Texte(r, "NomCoffre"),
                Cle = "DESTINATAIRE_INSTITUTIONNEL_" + FormeLigne.Texte(r, "DTINS_CODE"),
            });
        return liste;
    }

    /// <summary>Les types de destinataire institutionnel (GetListeTypesDestinataireInstitutionnel : SELECT distinct DTINS_TYPE).</summary>
    internal static async Task<HashSet<string>> TypesInstitutionnelsAsync(GesteEnCours geste, CancellationToken ct)
    {
        var types = new HashSet<string>(StringComparer.Ordinal);
        if (!(await RelancesRsurv.ColonnesAsync(geste, "v2.DESTINATAIRE_INSTITUTIONNEL", ct)).Contains("DTINS_TYPE")) return types;
        await using var r = await geste.LireAsync("SELECT DISTINCT DTINS_TYPE FROM v2.DESTINATAIRE_INSTITUTIONNEL", ct);
        while (await r.ReadAsync(ct)) types.Add(FormeLigne.Texte(r, "DTINS_TYPE"));
        return types;
    }

    /// <summary>Les acteurs de l'instance (RecupDestEditLot2FROMInstance, DestinatairesEditionsLot2.cs:1268-1400) : la partie (PART_q,
    /// si elle a un numero source), son postulant (PART_POq), son plaidant (PART_PLq), le postulant sinon la partie (PART_AVq) ;
    /// q = la 1re lettre de sa qualite ; demandeurs, defendeurs, intervenants, chacun dans son ordre (Partie.cs:797). Leur adresse : le bloc de rcs.Adresse (EditionsEvenement.BlocAdresseAsync), boite interne si
    /// elle a un type special (:1286) ; le courriel de la partie (PRT_ADRESSE_MAIL, :1287) ou du mandataire (MNDTR_ADRESSE_MAIL) ; la reference de
    /// la partie (PRT_REFERENCES : « 24585 CG/257 »), la meme pour elle et ses mandataires (:1288, :1318, :1346, :1374, :1399).</summary>
    private static async Task<List<Destinataire>> PartiesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var liste = new List<(string Code, string Valeur, string Nom, string Email, int? Adresse, string Reference)>();
        var colPrt = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        if (colPrt.Count == 0) return [];
        var avecMandataires = await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.MANDATAIRE')", ct) is not (null or DBNull);
        var avecCivilites = await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'ref.Civilite')", ct) is not (null or DBNull);
        var colMnd = avecMandataires ? await RelancesRsurv.ColonnesAsync(geste, "v2.MANDATAIRE", ct) : [];
        string Col(string col, string type = "varchar(128)") => colPrt.Contains(col) ? $"p.{col}" : $"CAST(NULL AS {type})";
        string Abrege(string civilite) => avecCivilites
            ? $"(SELECT TOP (1) c.LibelleAbrege FROM ref.Civilite AS c WHERE c.Code = {civilite})"
            : "CAST(NULL AS varchar(5))";
        string Jointure(string colonne, string alias) => avecMandataires && colPrt.Contains(colonne) && colMnd.Contains("MNDTR_CIVILITE")
            ? $"LEFT JOIN v2.MANDATAIRE AS {alias} ON {alias}.MNDTR_ID_MNDTR = p.{colonne}" : "";
        var pos = Jointure("PRT_ID_MNDTR_POS", "mpo");
        var pla = Jointure("PRT_ID_MNDTR_PLAI", "mpl");
        string M(string alias, string col, bool present) => present && (col == "MNDTR_ID_MNDTR" || colMnd.Contains(col)) ? $"{alias}.{col}" : "CAST(NULL AS varchar(128))";
        string MI(string alias, string col, bool present) => present && colMnd.Contains(col) ? $"{alias}.{col}" : "CAST(NULL AS int)";
        await using (var r = await geste.LireAsync($"""
            SELECT p.PRT_QUALIF_PARTIE, {Col("PRT_NUMERO_SOURCE")} AS Source, p.PRT_CIVILITE, p.PRT_DESIGNATION, {Abrege("p.PRT_CIVILITE")} AS AbregeP,
                   {Col("PRT_ID_ADRBS", "int")} AS AdrP, {Col("PRT_ADRESSE_MAIL")} AS MailP, {Col("PRT_REFERENCES")} AS Reference,
                   {M("mpo", "MNDTR_ID_MNDTR", pos.Length > 0)} AS IdPo, {M("mpo", "MNDTR_CIVILITE", pos.Length > 0)} AS CivPo, {M("mpo", "MNDTR_NOM", pos.Length > 0)} AS NomPo,
                   {(pos.Length > 0 ? Abrege("mpo.MNDTR_CIVILITE") : "CAST(NULL AS varchar(5))")} AS AbregePo, {MI("mpo", "MNDTR_ID_ADRBS", pos.Length > 0)} AS AdrPo,
                   {M("mpo", "MNDTR_ADRESSE_MAIL", pos.Length > 0)} AS MailPo,
                   {M("mpl", "MNDTR_ID_MNDTR", pla.Length > 0)} AS IdPl, {M("mpl", "MNDTR_CIVILITE", pla.Length > 0)} AS CivPl, {M("mpl", "MNDTR_NOM", pla.Length > 0)} AS NomPl,
                   {(pla.Length > 0 ? Abrege("mpl.MNDTR_CIVILITE") : "CAST(NULL AS varchar(5))")} AS AbregePl, {MI("mpl", "MNDTR_ID_ADRBS", pla.Length > 0)} AS AdrPl,
                   {M("mpl", "MNDTR_ADRESSE_MAIL", pla.Length > 0)} AS MailPl
            FROM v2.PARTIE AS p {pos} {pla}
            WHERE p.PRT_ID_INSTN = @i ORDER BY SUBSTRING(p.PRT_QUALIF_PARTIE, 1, 1), p.PRT_NUM_ORDRE, p.PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance)))
        while (await r.ReadAsync(ct))
        {
            int? Adr(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
            string T(string c) => FormeLigne.Texte(r, c);
            var q = T("PRT_QUALIF_PARTIE") is { Length: > 0 } qualif ? qualif[..1] : "";
            var sourcePartie = T("Source");
            var reference = T("Reference").Trim();
            // Partie.NomComplet (Partie.cs:329-336) : l'abrege d'edition de la civilite, sauf « », PM et ND.
            var civilite = T("PRT_CIVILITE").Trim();
            var nomPartie = (civilite is not ("" or "PM" or "ND") && T("AbregeP").Length > 0 ? $"{T("AbregeP")} {T("PRT_DESIGNATION")}" : T("PRT_DESIGNATION")).Trim();
            // Outils.FormerNomComplet (Fonctions diverses\Outils.cs:663-669) : l'abrege, sauf PM et ND.
            static string NomMandataire(string civ, string abr, string nom) => (civ.Trim() is "PM" or "ND" ? nom : $"{abr} {nom}").Trim();
            var (idPo, idPl) = (T("IdPo"), T("IdPl"));
            var nomPo = NomMandataire(T("CivPo"), T("AbregePo"), T("NomPo"));
            if (sourcePartie.Length > 0) liste.Add(($"PART_{q}", sourcePartie, nomPartie, T("MailP"), Adr("AdrP"), reference));
            if (idPo.Length > 0) liste.Add(($"PART_PO{q}", idPo, nomPo, T("MailPo"), Adr("AdrPo"), reference));
            if (idPl.Length > 0) liste.Add(($"PART_PL{q}", idPl, NomMandataire(T("CivPl"), T("AbregePl"), T("NomPl")), T("MailPl"), Adr("AdrPl"), reference));
            if (idPo.Length > 0) liste.Add(($"PART_AV{q}", idPo, nomPo, T("MailPo"), Adr("AdrPo"), reference));
            else if (sourcePartie.Length > 0) liste.Add(($"PART_AV{q}", sourcePartie, nomPartie, T("MailP"), Adr("AdrP"), reference));
        }
        var resultat = new List<Destinataire>();
        foreach (var (code, valeur, nom, email, adresse, reference) in liste)
        {
            var pays = await PaysAsync(geste, adresse, ct);
            resultat.Add(new Destinataire
            {
                Pays = pays, EtrangerParAmitel = await EtrangerParAmitelAsync(geste, pays, ct),
                Code = code, Valeur = valeur, Libelle = nom, Email = email, Cle = valeur, Reference = reference.Length > 0 ? reference : null,
                Adresse = adresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "",
                BoiteInterne = adresse is { } b && await BoiteInterneAsync(geste, b, ct),
            });
        }
        return resultat;
    }

    /// <summary>IS_BOITE_INTERNE_GREFFE (:1286) : l'adresse a un type special (rcs.Adresse.TypeSpecial). Faux sans la colonne.</summary>
    private static async Task<bool> BoiteInterneAsync(GesteEnCours geste, int idAdresse, CancellationToken ct)
        => geste.BoitesInternes.TryGetValue(idAdresse, out var connue) ? connue : geste.BoitesInternes[idAdresse] = (await RelancesRsurv.ColonnesAsync(geste, "rcs.Adresse", ct)).Contains("TypeSpecial")
           && await RelancesRsurv.Scalaire(geste, "SELECT TypeSpecial FROM rcs.Adresse WHERE Id = @a", ct, new SqlParameter("@a", idAdresse))
                  is string s && s.Trim().Length > 0;

    /// <summary>PAYS d'un destinataire : celui de son adresse (ADRBS_PAYS, DestinatairesEditionsLot2.cs:1284 et suivantes) ; « FRA », le defaut d'ENTITE (:308), sans adresse ni pays.</summary>
    private static async Task<string> PaysAsync(GesteEnCours geste, int? idAdresse, CancellationToken ct)
    {
        if (idAdresse is not { } id) return "FRA";
        if (geste.PaysDesAdresses.TryGetValue(id, out var connu)) return connu;
        return geste.PaysDesAdresses[id] = (await RelancesRsurv.ColonnesAsync(geste, "rcs.Adresse", ct)).Contains("Pays")
            && await RelancesRsurv.Scalaire(geste, "SELECT Pays FROM rcs.Adresse WHERE Id = @a", ct, new SqlParameter("@a", id)) is string s && s.Trim().Length > 0 ? s.Trim() : "FRA";
    }

    /// <summary>LRAR_ETRANGER_AU_GREFFE_DESACTIVE, lu seulement pour un destinataire a l'etranger.</summary>
    private static async Task<bool> EtrangerParAmitelAsync(GesteEnCours geste, string pays, CancellationToken ct)
        => pays is not ("FRA" or "AND" or "MDA") && (await CreationPcV2.ParametreAsync(geste, "LRAR_ETRANGER_AU_GREFFE_DESACTIVE", ct))?.Trim().ToUpperInvariant() is "1" or "TRUE";

    // ------------------------------------------------------------------------------------------------ L'ECRITURE

    /// <summary>Les champs de DEMANDE_EDITION de RIG v2 (DemandeEdition.ListeChamps) : les colonnes de la table dans RIG_DEV
    /// (sys.columns de SQL-DEV\DEV, lu le 27/11/2026). Un parametre dont le nom (getParametreCs) est l'un d'eux va sur sa colonne
    /// (SetChamp) ; les autres restent dans DMNED_PARAMETRE_GENERATION.</summary>
    private static readonly HashSet<string> ChampsV2 = new(StringComparer.OrdinalIgnoreCase)
    {
        "ID_DMNED", "CODE_ENTITE_SOURCE", "VALEUR_ID_SOURCE", "CODE_ENTITE_DESTINATAIRE", "VALEUR_ID_DESTINATAIRE", "NUM_DOCUMENT_EDITION",
        "NUM_DOCUMENT_FLUX", "ID_DMND", "ID_DMNED_REEDITEE", "IMPRIMANTE", "TYPE_DESTINATAIRE", "MEDIA", "LOT", "ETAT_EMISSION", "TYPE_DOCUMENT",
        "PHASE_TRAITEMENT", "NUM_GROUPE", "NUM_ORDRE_GROUPE", "UTILISATEUR", "DATE_PRE_EMISSION", "DATE_PRE_GENERATION", "NOMBRE_EXEMPLAIRE",
        "DESIGNATION_DESTINATAIRE", "BLOC_ADRESSE_DESTINATAIRE", "ADRESSE_MAIL_DESTINATAIRE", "IMPRESSION", "PAPIER_TRAME", "TYPE_PAPIER",
        "AGRAFAGE", "RECTO_VERSO", "TYPE_GENERATION", "PARAMETRE_GENERATION", "TRI_EDITION", "AFF_AVANT_IMPRESSION", "INTERLOCUTEUR",
        "LIBELLE_DOCUMENT", "LIBELLE_ERREUR", "NB_TENTATIVES", "GROUPAGE_AUTOMATIQUE", "DATE_CREATION", "RESUME", "NUM_LRAR", "READ_ONLY",
        "LES_NUMEROS", "PARAMETRAGE_COPIE_CONFORME", "CODE_MAQUETTE", "CODE_PROCESSUS", "BATCH_POST_EDITION", "ENVOI_PAR_MAIL", "EMAIL_TYPE",
        "EMAIL_SUJET", "EMAIL_CORPS", "ID_EMAIL_ENVOYE", "ID_DSRCS", "HAS_NUMLRAR", "IS_NON_SUPPRESSIBLE", "HAS_NUMLR", "REFERENCE_DESTINATAIRE",
        "LIBELLE_SOURCE", "MASQUER_COFFRE_FORT", "MAIL_ENVOYE_VALIDATION", "ENVOI_AU_COFFRE", "NOM_COFFRE_FORT", "CODE_CFECP", "OBSERVATION",
        "ID_INFDS", "ID_LGEDT", "ID_DETD_X", "TRIBUNAL_DIGITAL_NATURE_DOC", "PLIEUSE_DATE_IMPRESSION", "PLIEUSE_DATE_AFFRANCHISSEMENT",
        "PLIEUSE_DATE_REMISE", "NATURE_EDITION", "MODE_ENVOI",
    };

    /// <summary>Les noms de parametre que RIG v2 renomme avant de les poser (getParametreCs, EvenementProcedure.cs:3546-3580).</summary>
    private static string NomCs(string parametre) => parametre switch
    {
        "DATE_GENERATION" => "DATE_PRE_GENERATION", "DATE_EMISSION" => "DATE_PRE_EMISSION", "NOMBRE_EXEMPLAIRES" => "NOMBRE_EXEMPLAIRE",
        "NUM_GROUPE_IMPRESSION" => "NUM_GROUPE", "NUM_ORDRE_GROUPE_IMPRESSION" => "NUM_ORDRE_GROUPE", "CODE_DESTINATAIRE" => "TYPE_DESTINATAIRE",
        "TYPE_MEDIA" => "MEDIA", "CODE_DOCUMENT" => "TYPE_DOCUMENT", "ADRESSE_POSTALE" => "BLOC_ADRESSE_DESTINATAIRE",
        "DESIGNATION" => "DESIGNATION_DESTINATAIRE", "EMETTRE" => "IMPRESSION", "ADRESSE_EMAIL" => "ADRESSE_MAIL_DESTINATAIRE",
        "ID_DEMANDE_EDITION" => "ID_DMNED_DEMANDE_EDITION", "ID_DEMANDE_REEDITION_SOURCE" => "ID_DMNED_REEDITEE", "ID_DEMANDE" => "ID_DMND",
        "VALEUR_ENTITE_SOURCE" => "VALEUR_ID_SOURCE", "AFFICHER_AVANT_IMPRESSION" => "AFF_AVANT_IMPRESSION", "NUM_FLUX_XML" => "NUM_DOCUMENT_FLUX",
        "NUM_DOCUMENT" => "NUM_DOCUMENT_EDITION", "PROCESSUS_EDITION" => "CODE_PROCESSUS", "CODE_ENTITE_DESTINATION" => "CODE_ENTITE_DESTINATAIRE",
        "VALEUR_ENTITE_DESTINATION" => "VALEUR_ID_DESTINATAIRE", _ => parametre,
    };

    /// <summary>
    /// Ecrit <paramref name="e"/> dans la file (v2.DEMANDE_EDITION), rattachee a la demande <paramref name="idDemande"/> ; rend son id.
    /// L'ordre de RIG v2 : les valeurs de CreateDemandeEdition (DemandeEdition.cs:536-565), l'impression du reglage (:3420), chaque
    /// parametre sur sa colonne ou dans DMNED_PARAMETRE_GENERATION (:3422-3429), le courriel, le coffre, le libelle source
    /// (:3433-3475), puis ce que le geste pose apres (<see cref="Edition.Colonnes"/>). Les colonnes NOT NULL sans defaut dans la base
    /// V3 (HAS_NUMLRAR...) sont posees a leur defaut de RIG_DEV, comme EcrivainRegistresJudiciaires ; une colonne que la base du greffe
    /// n'a pas n'est pas ecrite (base de banc partielle), comme EcrivainRelancesComptesAnnuels.
    /// </summary>
    internal static async Task<Depot> DeposerAsync(GesteEnCours geste, int idDemande, Edition e, CancellationToken ct)
    {
        var compte = geste.Agent.CompteWindows.Length > 32 ? geste.Agent.CompteWindows[..32] : geste.Agent.CompteWindows;
        var p = new SortedDictionary<string, string>(e.Parametres, StringComparer.Ordinal);
        if (!e.SansListeDestinataires) p["LISTE_ENTITE_DESTINATION"] = ListeXml(e.Destinataires);
        else if (e.Cible is not null) p["LISTE_ENTITE_DESTINATION"] = "";                       // decoupee, pas la 1re de sa source (:2768-2770)
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["DMNED_DATE_CREATION"] = geste.Maintenant, ["DMNED_TYPE_PAPIER"] = "NORMAL", ["DMNED_MEDIA"] = "IMPR", ["DMNED_ETAT_EMISSION"] = "N",
            ["DMNED_PHASE_TRAITEMENT"] = "C", ["DMNED_UTILISATEUR"] = compte, ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)1, ["DMNED_IMPRESSION"] = true,
            ["DMNED_PAPIER_TRAME"] = false, ["DMNED_AGRAFAGE"] = false, ["DMNED_RECTO_VERSO"] = false,
            ["DMNED_TYPE_GENERATION"] = e.TypeGeneration ?? RelancesRsurv.TypeGeneration(p.GetValueOrDefault("TYPE_GENERATION", ""), ""),
            ["DMNED_AFF_AVANT_IMPRESSION"] = false, ["DMNED_INTERLOCUTEUR"] = compte, ["DMNED_LIBELLE_DOCUMENT"] = e.Libelle,
            ["DMNED_GROUPAGE_AUTOMATIQUE"] = true, ["DMNED_RESUME"] = false, ["DMNED_READ_ONLY"] = false, ["DMNED_ID_DMND"] = idDemande,
            ["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = Vide(p.GetValueOrDefault("TRIBUNAL_DIGITAL_NATURE_DOC", "")),
            ["DMNED_ENVOI_PAR_MAIL"] = false, ["DMNED_HAS_NUMLRAR"] = false, ["DMNED_IS_NON_SUPPRESSIBLE"] = false, ["DMNED_HAS_NUMLR"] = false,
            ["DMNED_MASQUER_COFFRE_FORT"] = false, ["DMNED_ENVOI_AU_COFFRE"] = false,
        };
        valeurs["DMNED_IMPRESSION"] = e.Impression;
        var types = await TypesColonnesAsync(geste, ct);
        var reste = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (nom, valeur) in p)
        {
            if (nom is "PARAMETRE_GENERATION" or "ID_DMNED") continue;                          // la liste elle-meme, la cle (CorrigeParametre)
            var cs = NomCs(nom);
            if (!ChampsV2.Contains(cs) || Champ(types.GetValueOrDefault("DMNED_" + cs), valeur) is not { } champ) { reste[cs] = valeur; continue; }
            valeurs["DMNED_" + cs] = champ.Valeur;
        }
        if (e.LibelleImpose is { } libelle) valeurs["DMNED_LIBELLE_DOCUMENT"] = libelle;
        if (valeurs.GetValueOrDefault("DMNED_ADRESSE_MAIL_DESTINATAIRE") is null && !string.IsNullOrEmpty(e.Courriel))
            valeurs["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = e.Courriel;
        if (e.Coffre) valeurs["DMNED_ENVOI_AU_COFFRE"] = true;
        if (e.Courriels) valeurs["DMNED_ENVOI_PAR_MAIL"] = true;
        // Une edition decoupee par le lot Amitel (GenereDemandeEdition, :3484-3492) : son destinataire (DecouperDemandeEditionParDestinataire,
        // DemandeEdition.cs:2747-2760).
        if (e.Cible is { } cible)
        {
            valeurs["DMNED_CODE_ENTITE_DESTINATAIRE"] = Vide(cible.Code);
            valeurs["DMNED_VALEUR_ID_DESTINATAIRE"] = Vide(cible.Valeur);
            valeurs["DMNED_DESIGNATION_DESTINATAIRE"] = cible.EstDocumentInterne ? DocumentInterne : cible.Libelle;
            valeurs["DMNED_TYPE_DESTINATAIRE"] = "ENTITE";
            valeurs["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = Vide(cible.Adresse);
            valeurs["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = Vide(cible.Email);
            valeurs["DMNED_NOM_COFFRE_FORT"] = Vide(cible.NomCoffre);
            valeurs["DMNED_REFERENCE_DESTINATAIRE"] = cible.Reference;                          // DemandeEdition.cs:3300
        }
        valeurs["DMNED_MODE_ENVOI"] = await ModeEnvoiAsync(geste, e.Impression, p.GetValueOrDefault("MODE_ENVOI"), e.Coffre, e.Courriels, ct);
        if (e.LibelleSource is { } source) valeurs["DMNED_LIBELLE_SOURCE"] = source;
        valeurs["DMNED_PARAMETRE_GENERATION"] = new XElement("PARAMETRES", reste.Select(kv => new XAttribute(kv.Key, kv.Value)))
            .ToString(SaveOptions.DisableFormatting);
        foreach (var (colonne, valeur) in e.Colonnes) valeurs[colonne] = valeur;
        EditionsV2.VerrouillerFacture(valeurs);
        var id = await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
            valeurs.Where(v => types.ContainsKey(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        return new Depot(id, valeurs["DMNED_ENVOI_AU_COFFRE"] is true, valeurs["DMNED_IMPRESSION"] is true,
                         valeurs.GetValueOrDefault("DMNED_CODE_CFECP"));
    }

    /// <summary>La demande ecrite : son id, et les valeurs finales que la citation recopie sur le KBIS (OPE_CITATIONS.cs:448-452).</summary>
    internal sealed record Depot(int Id, bool Coffre, bool Impression, object? CodeCfecp);

    private static object? Vide(string s) => s.Length == 0 ? null : s;

    private sealed record ValeurChamp(object? Valeur);

    /// <summary>SetChamp (DemandeEditionPourServices.cs:478-508) selon le type de la colonne ; null : la valeur ne se pose pas, le
    /// parametre reste dans DMNED_PARAMETRE_GENERATION. Un texte vide s'ecrit NULL (DBString vide).</summary>
    private static ValeurChamp? Champ(string? type, string valeur)
    {
        switch (type)
        {
            case null: return null;
            case "bit":
                if (valeur.Length == 0) return new(false);
                if (bool.TryParse(valeur, out var b)) return new(b);
                return int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? new(i == 1) : null;
            case "int" or "smallint" or "tinyint" or "bigint":
                if (valeur.Length == 0) return new(type == "smallint" ? (short)0 : 0);
                if (!int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return null;
                return new(type == "smallint" ? (short)n : n);
            case "datetime" or "date" or "datetime2" or "smalldatetime":
                return DateTime.TryParse(valeur, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var d) ? new(d) : null;
            case "varchar" or "nvarchar" or "char" or "nchar" or "text" or "ntext" or "xml":
                return new(Vide(valeur));
            default: return null;
        }
    }

    /// <summary>Les colonnes de v2.DEMANDE_EDITION dans la base du greffe, avec leur type SQL.</summary>
    private static async Task<Dictionary<string, string>> TypesColonnesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await geste.LireAsync("""
            SELECT c.name, t.name AS Type FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(N'v2.DEMANDE_EDITION')
            """, ct);
        while (await r.ReadAsync(ct)) types[r.GetString(0)] = r.GetString(1);
        return types;
    }

    /// <summary>La liste des destinataires au format de RIG v2 (LISTE_ENTITES serialisee : un element ENTITE par destinataire, les
    /// attributs de DestinatairesEditionsLot2.ENTITE, TYPE « ENTITE » et PAYS « FRA » par defaut, :312-317).
    /// fix-ok: mesure par le controle final du lot 11 (27/11/2026) -- PAYS etait toujours « FRA » et REFERENCE_DESTINATAIRE jamais
    /// ecrit, alors que RIG v2 les pose pour un mandataire (DestinatairesEditionsLot2.cs:1643, :1647) : Pays et Reference du
    /// destinataire, defauts inchanges pour les autres ecrans.</summary>
    internal static string ListeXml(IEnumerable<Destinataire> liste)
        => new XElement("LISTE_ENTITES", liste.Select(e => new XElement("ENTITE",
                new XAttribute("PAR_DEFAUT", e.ParDefaut), new XAttribute("CODE", e.Code), new XAttribute("VALEUR", e.Valeur),
                new XAttribute("LIBENTITE", e.Libentite), new XAttribute("LIBELLE", e.Libelle), new XAttribute("ADRESSE", e.Adresse),
                new XAttribute("PAYS", e.Pays), new XAttribute("TYPE", "ENTITE"), new XAttribute("EMAIL", e.Email),
                e.ModeleMail is null ? null : new XAttribute("MODELE_MAIL", e.ModeleMail),
                e.Reference is null ? null : new XAttribute("REFERENCE_DESTINATAIRE", e.Reference),
                new XAttribute("NOM_COFFRE", e.NomCoffre), e.CodeDepotCoffre is null ? null : new XAttribute("CODE_DEPOT_COFFRE", e.CodeDepotCoffre),
                new XAttribute("KEY_DESTINATAIRE", e.Cle))))
            .ToString(SaveOptions.DisableFormatting);
    /// <summary>
    /// Ecrit une edition DECOUPEE (<see cref="Edition.Cible"/> : une ligne v2.DEMANDE_EDITION par destinataire, comme RIG_DEV la montre
    /// pour la signature d'une ordonnance -- DEMANDE_EDITION 4436486 a 4436493, demande D2627700031 -- et pour les injonctions de payer --
    /// 4450095 a 4450104, demande 7077894), rattachee a la demande <paramref name="idDemande"/> ; rend son id. Les colonnes : celles de
    /// DecouperDemandeEditionParDestinataire (Edition\DemandeEdition.cs:2747-2760 : destinataire, designation, « Document interne » pour
    /// le document interne, bloc adresse, courriel, coffre), le lot de l'edition (lot inactif : « »), le reglage (papier, generation,
    /// maquette, processus, type de document, exemplaires, recto verso, impression, affichage, groupage, lecture seule, non supprimable),
    /// le libelle source, <paramref name="lesNumeros"/> (« role repertoire », GenererLesNumeros :1494), l'ordre du groupe
    /// (<see cref="Edition.OrdreGroupe"/>), DMNED_PARAMETRE_GENERATION comme les lignes de RIG_DEV (« HAS_OBSERVATION="0"
    /// MODE_ENVOI="LRAR" NUM_DEMANDE="D2627700031" » ; sans MODE_ENVOI pour un imprime JLRAR ou un code-barre, dont la liste n'en a pas),
    /// puis <see cref="Edition.Colonnes"/>. Une colonne que la base du greffe n'a pas n'est pas ecrite (base de banc partielle).
    /// </summary>
    internal static async Task<int> EcrireParDestinataireAsync(GesteEnCours geste, int idDemande, string? numeroDemande, string lesNumeros,
                                                               Edition e, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var d = e.Cible ?? new Destinataire { ParDefaut = "1" };
        string L(string nom) => e.Parametres.GetValueOrDefault(nom, "");
        static string? Nul(string s) => s.Length == 0 ? null : s;
        var ligne = RelancesRsurv.ValeursEdition(geste, idDemande);
        ligne["DMNED_LIBELLE_DOCUMENT"] = e.Libelle;
        ligne["DMNED_CODE_ENTITE_SOURCE"] = Nul(L("CODE_ENTITE_SOURCE"));
        ligne["DMNED_VALEUR_ID_SOURCE"] = Nul(L("VALEUR_ENTITE_SOURCE"));
        ligne["DMNED_CODE_ENTITE_DESTINATAIRE"] = Nul(d.Code);
        ligne["DMNED_VALEUR_ID_DESTINATAIRE"] = Nul(d.Valeur);
        ligne["DMNED_TYPE_DESTINATAIRE"] = "ENTITE";
        ligne["DMNED_DESIGNATION_DESTINATAIRE"] = d.EstDocumentInterne ? DocumentInterne : d.Libelle;
        ligne["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = Nul(d.Adresse);
        ligne["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = Nul(d.Email);
        ligne["DMNED_NOM_COFFRE_FORT"] = Nul(d.NomCoffre);
        ligne["DMNED_REFERENCE_DESTINATAIRE"] = d.Reference;                                      // DemandeEdition.cs:3300
        ligne["DMNED_ENVOI_AU_COFFRE"] = e.Coffre;
        ligne["DMNED_ENVOI_PAR_MAIL"] = e.Courriels;
        // Le sujet et le corps du modele du greffe, comme le tableau des editions les pose (TreeviewDestinataire.ModeleEmail) ; rien ne part ici. Lot 38 du plan-9ec7f16d.
        if (e.Courriels && e.Colonnes.GetValueOrDefault("DMNED_EMAIL_TYPE") is string { Length: > 0 } typeModele && (await EditionsV2.ColonnesAsync(geste, "v2.EMAIL_MODEL", ct)) is var modeles && modeles.Contains("EMAILMOD_SUJET") && modeles.Contains("EMAILMOD_CORPS"))
            await using (var r = await geste.LireAsync("SELECT TOP (1) EMAILMOD_SUJET, CONVERT(varchar(max), EMAILMOD_CORPS) AS Corps FROM v2.EMAIL_MODEL WHERE EMAILMOD_TYPE = @t", ct, new SqlParameter("@t", typeModele)))
                if (await r.ReadAsync(ct)) (ligne["DMNED_EMAIL_SUJET"], ligne["DMNED_EMAIL_CORPS"]) = (Nul(FormeLigne.Texte(r, "EMAILMOD_SUJET")), Nul(FormeLigne.Texte(r, "Corps")));
        ligne["DMNED_LOT"] = e.Lot;
        ligne["DMNED_TYPE_PAPIER"] = L("TYPE_PAPIER") is { Length: > 0 } tp ? tp : "NORMAL";
        ligne["DMNED_TYPE_GENERATION"] = e.TypeGeneration ?? RelancesRsurv.TypeGeneration(L("TYPE_GENERATION"), "");
        ligne["DMNED_CODE_MAQUETTE"] = Nul(L("CODE_MAQUETTE"));
        ligne["DMNED_CODE_PROCESSUS"] = Nul(L("CODE_PROCESSUS"));
        ligne["DMNED_TYPE_DOCUMENT"] = e.TypeDocument;
        ligne["DMNED_NOMBRE_EXEMPLAIRE"] = int.TryParse(L("NOMBRE_EXEMPLAIRES"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 1;
        ligne["DMNED_RECTO_VERSO"] = L("RECTO_VERSO") == "1";
        ligne["DMNED_IMPRESSION"] = e.Impression;
        ligne["DMNED_AFF_AVANT_IMPRESSION"] = L("AFFICHER_AVANT_IMPRESSION") == "1";
        ligne["DMNED_GROUPAGE_AUTOMATIQUE"] = L("GROUPAGE_AUTOMATIQUE") == "1";
        ligne["DMNED_READ_ONLY"] = L("READ_ONLY") == "1";
        ligne["DMNED_IS_NON_SUPPRESSIBLE"] = L("NON_SUPPRESSIBLE") == "1";
        ligne["DMNED_LIBELLE_SOURCE"] = e.LibelleSource;
        ligne["DMNED_LES_NUMEROS"] = lesNumeros;
        ligne["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = Nul(L("TRIBUNAL_DIGITAL_NATURE_DOC"));       // « AR » de l'imprime JLRAR (RIG_DEV 4428233)
        if (e.OrdreGroupe is { } ordre) ligne["DMNED_NUM_ORDRE_GROUPE"] = ordre;
        var mode = e.Parametres.TryGetValue("MODE_ENVOI", out var m) && m.Length > 0 && m != "EMISSION_SIMPLE" ? m : null;
        ligne["DMNED_PARAMETRE_GENERATION"] =
            $"<PARAMETRES HAS_OBSERVATION=\"{(L("HAS_OBSERVATION") is { Length: > 0 } ho ? ho : "0")}\"{(mode is null ? "" : $" MODE_ENVOI=\"{mode}\"")}"
            + $"{(numeroDemande is { Length: > 0 } nd ? $" NUM_DEMANDE=\"{nd}\"" : "")} />";
        if (await ModeEnvoiAsync(geste, e.Impression, mode, e.Coffre, e.Courriels, ct) is { } masque) ligne["DMNED_MODE_ENVOI"] = masque;
        foreach (var (colonne, valeur) in e.Colonnes) ligne[colonne] = valeur;
        EditionsV2.VerrouillerFacture(ligne);
        return await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
            ligne.Where(c => colonnes.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value), ct);
    }

    /// <summary>
    /// DMNED_MODE_ENVOI a l'enregistrement d'une edition (DemandeEdition._MAJModeEnvoi, DemandeEdition.cs:1235-1290), quand le parametre MODE_ENVOI_LRAR_ACTIF du greffe
    /// est actif ; null sinon (RIG v2 ne touche pas la colonne). Imprimee : 64 un recommande, 1024 une lettre suivie, 8 une lettre simple (l'imprime JLRAR aussi) ; non
    /// imprimee : 0 ; plus 128 au coffre, 512 par courriel. RIG_DEV, editions d'origine depuis 2024 : 8 sur les lettres, 64 sur les LRAR, 0 sur les decochees.
    /// Sans ce masque, l'envoi des recommandes (Echanges/LrarEnvoi.cs) ne trouvait pas ces lettres.
    /// </summary>
    internal static async Task<int?> ModeEnvoiAsync(GesteEnCours geste, bool impression, string? mode, bool coffre, bool courriel, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'commun.RIG_PARAMETRE')", ct) is DBNull or null
            || await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) PARAM_VALEUR_BOOL FROM commun.RIG_PARAMETRE WHERE PARAM_NOM = 'MODE_ENVOI_LRAR_ACTIF'
                  AND (PARAM_CODE_GREFFE IS NULL OR PARAM_CODE_GREFFE = (SELECT TOP (1) CodeGreffe FROM ref.InformationGreffe)) ORDER BY PARAM_CODE_GREFFE DESC, PARAM_ID DESC
                """, ct) is not true) return null;
        return (impression ? mode switch { "LRAR" => 64, "LR" => 1024, _ => 8 } : 0) + (coffre ? 128 : 0) + (courriel ? 512 : 0);
    }

    /// <summary>EntiteXML.DOCUMENT_INTERNE : la designation d'une edition au document interne.</summary>
    internal const string DocumentInterne = "Document interne";
}
