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
///   - les destinataires d'une instance (DestinatairesEditionsLot2.RecupDestEditLot2FROMInstance, :1232-1519) : avec les acteurs de
///     l'instance (<see cref="Acteurs.Parties"/>) -- chaque partie qui a un numero source (PART_q), son postulant (PART_POq), son
///     plaidant (PART_PLq), le postulant sinon la partie (PART_AVq), q = 1re lettre de sa qualite -- puis les destinataires
///     institutionnels actifs dont la valeur n'est pas deja dans la liste (:1515 ; INST_<type>, :2216-2235) ; enfin les remplacants
///     poses par le geste (DicoEntitesRemplaçantes, :1217-1227) ; un type de maquette est cherche comme GetSpecifiquesActeursJudiciaires
///     (:171-250) : une partie, sinon un type institutionnel, sinon le code tel quel ;
///   - le decoupage par destinataire (Edition\DemandeEdition.DecouperDemandeEditionParDestinataire, :2725-2800) : <see cref="Decouper"/>.
///
/// CE QUE LE CALCUL NE REPREND PAS -- une maquette qui en a besoin n'est pas creee et est NOMMEE (Calcul.Manques) ; l'ecran qui refuse
/// tout le geste (signature, citation...) prend Calcul.NonRepris, EditionsEvenement le redit dans son message :
///   - les acteurs de la procedure collective ou de la prevention liee a l'instance (RecupDestEditLot2FROMProcedureCollective, :1526-
///     1937, et FROMPrevention, :1938-2174 : debiteur, dirigeants DIR/PDIR, mandataires, juges-commissaires, controleurs, CSE/DELP...) :
///     sur une instance liee, un type de maquette qui n'est ni une partie, ni un type institutionnel, ni un remplacant ; sur une instance
///     sans PC ni prevention, ces types ne designent personne dans RIG v2 non plus (la liste est vide) ;
///   - les parties des instances jointes (PART_...J, :1484-1508), les juges de l'instance (PRINC, MARD, :1465-1482) et la juridiction
///     exterieure d'une voie de recours (VREXT, :1420-1463) ;
///   - le modele de courriel « MAIL(<modele>) » et le code de depot « CFEC(<code>) » (EmailModel, DematCFECParametrage) ;
///   - les sources BODACC, PUBLICITE et CJ (une valeur que l'appelant de RIG v2 fournit, :2911-2917) ;
///   - les conditions autres que NA, NP, AS, et, quand l'appelant les a lus (Instance.Exterieure, Instance.PcOuPrevention), IE et,
///     sur une instance sans PC ni prevention, PM, PP, RC, NI, RM, EX, LS, L9 ;
///   - le groupe d'impression (ValiderNumGroupeParImprimante, a la validation du tableau) et les numeros de LRAR (NUMLRAR) que le
///     tableau des editions attribue ; la mise en page du document (moteur d'editions) : hors du plan.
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
        /// <summary>REFERENCE_DESTINATAIRE (un mandataire : GRRPC_NUMERO_INTERNE, :1647, :2009) ; null : absent, comme le serialiseur de
        /// RIG v2 omet un attribut nul.</summary>
        public string? Reference { get; init; }
        /// <summary>IS_BOITE_INTERNE_GREFFE : l'adresse a un type special (toque, case, boite du greffe : ADRBS_TYPE_SPECIAL, :1286) ;
        /// le decoupage des lots Amitel le lit (GenereDemandeEdition, :3480). Hors de la liste XML.</summary>
        public bool BoiteInterne { get; init; }

        /// <summary>Le document interne (CreateEntiteXMLDestinataireDocumentInterne, DestinatairesEditionsLot2.cs:136-153).</summary>
        public bool EstDocumentInterne => Code.Length == 0 && Valeur.Length == 0 && Libelle.Length == 0 && Adresse.Length == 0;

        public Destinataire Copie() => (Destinataire)MemberwiseClone();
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
    internal sealed record Manque(string Phrase, string Bilan);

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
        var types = await TypesInstitutionnelsAsync(geste, ct);
        var contexte = new Contexte(geste, inst, eve, acteurs, destinataires, types, await LotsActifsAsync(geste, ct),
                                    geste.Agent.CompteWindows.ToUpperInvariant());
        var editions = new List<Edition>();
        var manques = new List<Manque>();

        // _GetEditionsCodeBarre (:3172-3215), AVANT les maquettes (:2643) : sur demande de l'appelant, pour un evenement sans depot.
        if (acteurs.CodeBarre && (eve.Id is not { } idEve || !await DeposeAsync(geste, idEve, ct))
            && await ReglageAsync(geste, "CODE_BARRE", ct) is { } codeBarre)
        {
            var p = new SortedDictionary<string, string>(codeBarre.Parametres, StringComparer.Ordinal)
            {
                ["VALEUR_ENTITE_SOURCE"] = eve.NumeroSource,
                ["ENTITE_SOURCE"] = EntiteSource(inst.Role, codeBarre.Parametres.GetValueOrDefault("LIBELLE_DOCUMENT", "")),
                ["LIBELLE_DOCUMENT"] = $"Code barre : {eve.Code} du {(eve.Date is { } j ? j.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "")}",
            };
            var liste = Liste([], destinataires);
            editions.AddRange(Generer(contexte, p, liste, codeBarre.Impression, coffre: false, courriel: false, lotAmitel: null, forceLotAmitel: false));
            foreach (var e in editions) e.Colonnes["DMNED_CODE_CFECP"] = codeBarre.CodeCfecp;
        }

        var maquettes = new List<(string CodeEdition, string Desti, string Condition, string Autres)>();
        var colCep = await RelancesRsurv.ColonnesAsync(geste, "v2.CEP_EDITION", ct);
        string C(string col) => colCep.Contains(col) ? col : $"CAST(NULL AS varchar(max)) AS {col}";
        await using (var r = await geste.LireAsync($"""
            SELECT CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, {C("CEPED_CONDITION")}, {C("CEPED_AUTRE_PARAMETRE")}
            FROM v2.CEP_EDITION WHERE CEPED_CODE_EVE_PRO = @c AND CEPED_TYPE_EP = 'I' ORDER BY CEPED_ID_CEPED
            """, ct, new SqlParameter("@c", eve.Code)))
            while (await r.ReadAsync(ct))
                maquettes.Add((FormeLigne.Texte(r, "CEPED_CODE_EDITION").Trim(), FormeLigne.Texte(r, "CEPED_DESTI_MODE_ENVOI"),
                               FormeLigne.Texte(r, "CEPED_CONDITION"), FormeLigne.Texte(r, "CEPED_AUTRE_PARAMETRE")));

        var cle = new Compteur();
        foreach (var m in maquettes)
        {
            var calculees = new List<Edition>();
            var manque = await MaquetteAsync(contexte, m.CodeEdition, m.Desti, m.Condition, m.Autres, calculees, cle, ct);
            if (manque is null) { editions.AddRange(calculees); continue; }
            if (toutOuRien) return new Calcul([], NonReprisTexte(manque.Phrase, objet)) { Manques = [manque] };
            manques.Add(manque);
        }
        return new Calcul(editions, null) { Manques = manques };
    }

    /// <summary>Le compteur « cle » de GetAllEditions (:2806), de 1 en 1 sur toutes les maquettes de l'evenement.</summary>
    private sealed class Compteur
    {
        public int Valeur { get; private set; } = 1;
        public int Suivant() => Valeur++;
    }

    /// <summary>Ce que le calcul d'une maquette lit une fois pour toutes.</summary>
    private sealed record Contexte(GesteEnCours Geste, Instance Inst, Evenement Eve, Acteurs Acteurs, IReadOnlyList<Destinataire> Parents,
                                   IReadOnlySet<string> Types, HashSet<string>? LotsActifs, string Compte)
    {
        public string LibelleSource => $"{Eve.Code}{(Eve.Date is { } d ? " - " + d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "")}"
                                     + (Eve.NumOrdre is { } n ? $" (EP n° {n})" : " (EP sans n° ordre)");
    }

    /// <summary>Une maquette (GetAllEditions, :2808-3133) ; ce qui n'est pas repris, null sinon.</summary>
    private static async Task<Manque?> MaquetteAsync(Contexte x, string codeEdition, string desti, string condition, string autres,
        List<Edition> editions, Compteur cle, CancellationToken ct)
    {
        var (inst, eve) = (x.Inst, x.Eve);
        if (Condition(condition, inst, out var terme) is not { } remplie)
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
                        if (envoi.StartsWith("MAIL(", StringComparison.Ordinal) || envoi.StartsWith("CFEC(", StringComparison.Ordinal))
                            return new($"L'envoi « {envoi} » de l'édition {codeEdition}", $"l'envoi « {envoi} » de l'édition {codeEdition}");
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
            case "INSTANCE" or "PROC_COLL" or "PREVENTION" or "MESURE": p["VALEUR_ENTITE_SOURCE"] = inst.NumeroSource ?? ""; break;
            case "BODACC" or "PUBLICITE" or "CJ":
                return new($"La source « {source} » de l'édition {codeEdition}", $"la source « {source} » de l'édition {codeEdition}");
        }
        // L'entite source, au mot pres et sans echappement, comme RIG v2 la concatene (:2921).
        p["ENTITE_SOURCE"] = EntiteSource(inst.Role, p.GetValueOrDefault("LIBELLE_DOCUMENT", ""));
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
                    case "INSTANCE" or "PROC_COLL" or "PREVENTION" or "MESURE": j["VALEUR_ENTITE_SOURCE"] = inst.NumeroSource ?? ""; break;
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

    /// <summary>GetSpecifiquesActeursJudiciaires (:171-250) : les destinataires d'un type de maquette, coches ; null : un type que la
    /// V3 ne sait pas trouver (voir l'en-tete), la maquette n'est pas reprise.</summary>
    private static List<Destinataire>? Specifiques(Contexte x, string type)
    {
        List<Destinataire> Coches(string code) => [.. x.Parents.Where(e => e.Code == code).Select(e => { var c = e.Copie(); c.ParDefaut = "1"; return c; })];
        if (!x.Acteurs.Parties) return x.Types.Contains(type) ? Coches("INST_" + type) : null;  // les seuls institutionnels (lot 7)
        if (CodesParties.Contains(type)) return Coches("PART_" + type);
        if (CodesJoints.Contains(type)) return null;                                             // les parties des instances jointes
        if (x.Types.Contains(type)) return Coches("INST_" + type);
        if (x.Parents.Any(e => e.Code == type)) return Coches(type);                              // un remplacant, cherche tel quel
        if (type is "PRINC" or "MARD" or "VREXT") return null;                                   // juges de l'instance, juridiction exterieure
        // Les acteurs de la PC ou de la prevention liee (DIR, mandataires...) : non lus ; sans PC ni prevention, RIG v2 n'en trouve aucun.
        return x.Inst.PcOuPrevention == false ? [] : null;
    }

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
                   {C("PRMED_LIBELLE", "varchar(255)")}, {C("PRMED_LOT_SUBSTITUTION", "varchar(50)")}, {C("PRMED_CODE_CFECP", "varchar(50)")}
            FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @c
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        return new Reglage(Parametres(FormeLigne.Texte(r, "PRMED_LISTE")), FormeLigne.Texte(r, "PRMED_CODE_DOCUMENT"), r["PRMED_IMPRESSION"] is true,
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

    /// <summary>La liste des destinataires de l'instance (RecupDestEditLot2FROMInstance, voir l'en-tete) : ses acteurs si
    /// <paramref name="acteurs"/> le demande, les institutionnels dont la valeur n'y est pas deja, puis les remplacants.</summary>
    internal static async Task<List<Destinataire>> ListeAsync(GesteEnCours geste, Instance inst, Acteurs acteurs, CancellationToken ct)
    {
        var liste = acteurs.Parties ? await PartiesAsync(geste, inst.Id, ct) : [];
        var valeurs = liste.Select(e => e.Valeur).ToHashSet(StringComparer.Ordinal);
        liste.AddRange((await DestinatairesInstanceAsync(geste, ct)).Where(e => !valeurs.Contains(e.Valeur)));
        foreach (var r in acteurs.Remplacants ?? [])
        {
            liste.RemoveAll(e => e.Code == r.Code);
            liste.Add(new Destinataire
            {
                Code = r.Code, Valeur = r.Valeur, Libelle = r.Designation, Cle = r.Valeur,
                Adresse = r.IdAdresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "",
            });
        }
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
                Libelle = FormeLigne.Texte(r, "DTINS_LIBELLE"), Adresse = FormeLigne.Texte(r, "DTINS_BLOC_ADRESSE"),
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
    /// q = la 1re lettre de sa qualite. Leur adresse : le bloc de rec.Adresse (EditionsEvenement.BlocAdresseAsync), boite interne si
    /// elle a un type special (:1286) ; le courriel de la partie (PRT_ADRESSE_MAIL, :1288) ou du mandataire (MNDTR_ADRESSE_MAIL).</summary>
    private static async Task<List<Destinataire>> PartiesAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var liste = new List<(string Code, string Valeur, string Nom, string Email, int? Adresse)>();
        var colPrt = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        if (colPrt.Count == 0) return [];
        var avecMandataires = await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.MANDATAIRE')", ct) is not (null or DBNull);
        var avecCivilites = await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CIVILITE')", ct) is not (null or DBNull);
        var colMnd = avecMandataires ? await RelancesRsurv.ColonnesAsync(geste, "v2.MANDATAIRE", ct) : [];
        string Col(string col, string type = "varchar(128)") => colPrt.Contains(col) ? $"p.{col}" : $"CAST(NULL AS {type})";
        string Abrege(string civilite) => avecCivilites
            ? $"(SELECT TOP (1) c.R_CIVILITE_ABREGE_EDIT FROM v2.CIVILITE AS c WHERE c.R_CIVILITE_VALEUR = {civilite})"
            : "CAST(NULL AS varchar(5))";
        string Jointure(string colonne, string alias) => avecMandataires && colPrt.Contains(colonne) && colMnd.Contains("MNDTR_CIVILITE")
            ? $"LEFT JOIN v2.MANDATAIRE AS {alias} ON {alias}.MNDTR_ID_MNDTR = p.{colonne}" : "";
        var pos = Jointure("PRT_ID_MNDTR_POS", "mpo");
        var pla = Jointure("PRT_ID_MNDTR_PLAI", "mpl");
        string M(string alias, string col, bool present) => present && (col == "MNDTR_ID_MNDTR" || colMnd.Contains(col)) ? $"{alias}.{col}" : "CAST(NULL AS varchar(128))";
        string MI(string alias, string col, bool present) => present && colMnd.Contains(col) ? $"{alias}.{col}" : "CAST(NULL AS int)";
        await using (var r = await geste.LireAsync($"""
            SELECT p.PRT_QUALIF_PARTIE, {Col("PRT_NUMERO_SOURCE")} AS Source, p.PRT_CIVILITE, p.PRT_DESIGNATION, {Abrege("p.PRT_CIVILITE")} AS AbregeP,
                   {Col("PRT_ID_ADRBS", "int")} AS AdrP, {Col("PRT_ADRESSE_MAIL")} AS MailP,
                   {M("mpo", "MNDTR_ID_MNDTR", pos.Length > 0)} AS IdPo, {M("mpo", "MNDTR_CIVILITE", pos.Length > 0)} AS CivPo, {M("mpo", "MNDTR_NOM", pos.Length > 0)} AS NomPo,
                   {(pos.Length > 0 ? Abrege("mpo.MNDTR_CIVILITE") : "CAST(NULL AS varchar(5))")} AS AbregePo, {MI("mpo", "MNDTR_ID_ADRBS", pos.Length > 0)} AS AdrPo,
                   {M("mpo", "MNDTR_ADRESSE_MAIL", pos.Length > 0)} AS MailPo,
                   {M("mpl", "MNDTR_ID_MNDTR", pla.Length > 0)} AS IdPl, {M("mpl", "MNDTR_CIVILITE", pla.Length > 0)} AS CivPl, {M("mpl", "MNDTR_NOM", pla.Length > 0)} AS NomPl,
                   {(pla.Length > 0 ? Abrege("mpl.MNDTR_CIVILITE") : "CAST(NULL AS varchar(5))")} AS AbregePl, {MI("mpl", "MNDTR_ID_ADRBS", pla.Length > 0)} AS AdrPl,
                   {M("mpl", "MNDTR_ADRESSE_MAIL", pla.Length > 0)} AS MailPl
            FROM v2.PARTIE AS p {pos} {pla}
            WHERE p.PRT_ID_INSTN = @i ORDER BY p.PRT_NUM_ORDRE, p.PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance)))
        while (await r.ReadAsync(ct))
        {
            int? Adr(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
            string T(string c) => FormeLigne.Texte(r, c);
            var q = T("PRT_QUALIF_PARTIE") is { Length: > 0 } qualif ? qualif[..1] : "";
            var sourcePartie = T("Source");
            // Partie.NomComplet (Partie.cs:329-336) : l'abrege d'edition de la civilite, sauf « », PM et ND.
            var civilite = T("PRT_CIVILITE").Trim();
            var nomPartie = (civilite is not ("" or "PM" or "ND") && T("AbregeP").Length > 0 ? $"{T("AbregeP")} {T("PRT_DESIGNATION")}" : T("PRT_DESIGNATION")).Trim();
            // Outils.FormerNomComplet (Fonctions diverses\Outils.cs:663-669) : l'abrege, sauf PM et ND.
            static string NomMandataire(string civ, string abr, string nom) => (civ.Trim() is "PM" or "ND" ? nom : $"{abr} {nom}").Trim();
            var (idPo, idPl) = (T("IdPo"), T("IdPl"));
            var nomPo = NomMandataire(T("CivPo"), T("AbregePo"), T("NomPo"));
            if (sourcePartie.Length > 0) liste.Add(($"PART_{q}", sourcePartie, nomPartie, T("MailP"), Adr("AdrP")));
            if (idPo.Length > 0) liste.Add(($"PART_PO{q}", idPo, nomPo, T("MailPo"), Adr("AdrPo")));
            if (idPl.Length > 0) liste.Add(($"PART_PL{q}", idPl, NomMandataire(T("CivPl"), T("AbregePl"), T("NomPl")), T("MailPl"), Adr("AdrPl")));
            if (idPo.Length > 0) liste.Add(($"PART_AV{q}", idPo, nomPo, T("MailPo"), Adr("AdrPo")));
            else if (sourcePartie.Length > 0) liste.Add(($"PART_AV{q}", sourcePartie, nomPartie, T("MailP"), Adr("AdrP")));
        }
        var resultat = new List<Destinataire>();
        foreach (var (code, valeur, nom, email, adresse) in liste)
            resultat.Add(new Destinataire
            {
                Code = code, Valeur = valeur, Libelle = nom, Email = email, Cle = valeur,
                Adresse = adresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "",
                BoiteInterne = adresse is { } b && await BoiteInterneAsync(geste, b, ct),
            });
        return resultat;
    }

    /// <summary>IS_BOITE_INTERNE_GREFFE (:1286) : l'adresse a un type special (rec.Adresse.TypeSpecial). Faux sans la colonne.</summary>
    private static async Task<bool> BoiteInterneAsync(GesteEnCours geste, int idAdresse, CancellationToken ct)
        => (await RelancesRsurv.ColonnesAsync(geste, "rec.Adresse", ct)).Contains("TypeSpecial")
           && await RelancesRsurv.Scalaire(geste, "SELECT TypeSpecial FROM rec.Adresse WHERE Id = @a", ct, new SqlParameter("@a", idAdresse))
                  is string s && s.Trim().Length > 0;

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
        }
        valeurs["DMNED_MODE_ENVOI"] = null;                                                      // :3462 (ni LR ni LRAR)
        if (e.LibelleSource is { } source) valeurs["DMNED_LIBELLE_SOURCE"] = source;
        valeurs["DMNED_PARAMETRE_GENERATION"] = new XElement("PARAMETRES", reste.Select(kv => new XAttribute(kv.Key, kv.Value)))
            .ToString(SaveOptions.DisableFormatting);
        foreach (var (colonne, valeur) in e.Colonnes) valeurs[colonne] = valeur;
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
                new XAttribute("LIBENTITE", ""), new XAttribute("LIBELLE", e.Libelle), new XAttribute("ADRESSE", e.Adresse),
                new XAttribute("PAYS", e.Pays), new XAttribute("TYPE", "ENTITE"), new XAttribute("EMAIL", e.Email),
                e.Reference is null ? null : new XAttribute("REFERENCE_DESTINATAIRE", e.Reference),
                new XAttribute("NOM_COFFRE", e.NomCoffre), new XAttribute("KEY_DESTINATAIRE", e.Cle))))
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
        ligne["DMNED_ENVOI_AU_COFFRE"] = e.Coffre;
        ligne["DMNED_ENVOI_PAR_MAIL"] = e.Courriels;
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
        if (e.OrdreGroupe is { } ordre) ligne["DMNED_NUM_ORDRE_GROUPE"] = ordre;
        var mode = e.Parametres.TryGetValue("MODE_ENVOI", out var m) && m.Length > 0 && m != "EMISSION_SIMPLE" ? m : null;
        ligne["DMNED_PARAMETRE_GENERATION"] =
            $"<PARAMETRES HAS_OBSERVATION=\"{(L("HAS_OBSERVATION") is { Length: > 0 } ho ? ho : "0")}\"{(mode is null ? "" : $" MODE_ENVOI=\"{mode}\"")}"
            + $"{(numeroDemande is { Length: > 0 } nd ? $" NUM_DEMANDE=\"{nd}\"" : "")} />";
        foreach (var (colonne, valeur) in e.Colonnes) ligne[colonne] = valeur;
        return await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
            ligne.Where(c => colonnes.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value), ct);
    }

    /// <summary>EntiteXML.DOCUMENT_INTERNE : la designation d'une edition au document interne.</summary>
    internal const string DocumentInterne = "Document interne";
}
