using System.Globalization;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Dépôts d'événement PC » (PROC_DEP) : ENREGISTRER le depot d'un evenement survenu sur une procedure collective (processus
/// DEPPC). Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurDepotsEvenementPc.cs ; le commun : DepotsPcV2.cs. Plan « RIG v3
/// 100 % fonctionnel », lot 5, 26/11/2026 ; la facture, le certificat et l'evenement a venir : plan-0b5d53ce, lot 8, 03/12/2026.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) : RIG\DLL\Processus\PROC_DEP\PROC_DEPPC\PROC_DEPPC.cs ; l'etape de l'evenement
/// RIG\DLL\EtapeJudiciaire\Rig_Etape_Instance\ENTITE_JUDICIAIRE (ALL)\Saisie\ETP_EVENEMENT\OPE_EVENEMENT.cs et OPE_DEPOT.cs.
///
/// CONTROLES DE RIG v2, avant toute ecriture (un refus n'ecrit rien ; le champ fautif passe en rouge) :
///   0. une saisie que l'ecrivain ne lit pas refuse le geste, le champ en rouge : un depot valide qui ignorerait ce que l'agent a saisi ;
///   1. la procedure est obligatoire (l'etape de recherche ; sans elle, pas de saisie, PROC_DEPPC.cs:41-58) et designe une PC de
///      la base ; une PC tenue par une autre demande reste en lecture seule (procedureCollective.Lock, PROC_DEPPC.cs:45-53) :
///      refus au message de RIG v2 (VerrouDemandeV2) ;
///   2. le code de l'evenement et sa date sont obligatoires (OPE_EVENEMENT) ; le code est un de ceux que la liste propose :
///      avec depot PC (ULT_COMBO_CODE_EVE_PRO.cs:79, le depot etant obligatoire : PROC_DEPPC.cs:33-36) ; la CATEGORIE du depot est celle
///      du code, imposee ; un code sans categorie la fait choisir a l'agent (« Catégorie de dépôt », OPE_DEPOT.cs:174-183 :
///      DepotsPcV2.CategorieAsync) ;
///   3. la facture (DepotsPcV2.PreparerFactureAsync) : une PC au forfait ne se facture pas (MetierFacture = !PRCLL_FORFAIT_FACTURE,
///      PROC_DEPPC.cs:87-88), ni un depot « Sans facture » (le bouton FACTURATION relache) ; sinon les articles CEP_ARTICLE « P » de
///      l'evenement (OPE_EVENEMENT.cs:1780-1793, EvenementProcedure.CreateArticles), au client propose : le compte PC de la procedure
///      (PROC_DEPPC.cs:96-97) ; un evenement sans article ne fait pas de facture ; les controles de FacturationV2 (client, articles saisis,
///      encaissement) ;
///   4. le certificat (DepotsPcV2.CertificatPrevuAsync, OPE_DEPOT.cs:180-203, :343) : coche d'office selon la categorie du depot, impose
///      par une piece numerisee ; son parametre d'edition DEPOT_PC existe ;
///   5. l'annonce BODACC (DepotsPcV2.AnnonceAsync, OPE_EVENEMENT.cs:579-589) : un code « avec BODACC » sur une PC non exterieure en pose
///      une ; le code doit alors avoir un type BODACC (sinon le code passe en rouge : RIG v2 ne redige pas l'annonce sans type) ;
///   6. la numerotation donne le numero de depot (serie de la categorie du code) : sinon refus, rien d'ecrit.
///
/// CE QUI S'ECRIT : (DepotsPcV2.EcrireAsync) la demande DEPPC validee sur la PC (2P), l'evenement survenu et son texte calcule (« Le
/// jj/mm/aaaa, » + developpe du code, EvenementProcedure.ConstructionTexte, :1332-1347), l'evenement A VENIR que son code porte et son texte
/// (« Au plus tard le ... ») (R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR et ses delais PC, EvenementProcedure.cs:1788-1795), la renumerotation des evenements
/// de la PC, le depot numerote ; puis la facture (FacturationV2.EcrireAsync : articles, facture au compte PC et son tiers payeur,
/// EcritureFactures.TiersPayeurPcAsync ; encaissement saisi) ; puis le certificat « Certificat de dépôt PC - n° » dans la file des
/// editions (OPE_DEPOT.cs:258-276) ; puis l'annonce BODACC « a envoyer » sur l'evenement (DepotsPcV2.EcrireAnnonceAsync : type, texte du
/// jugement, tarif, flux XML, identifiant client), que le flux BODACC de RIG v2 reprend ; puis LE TEXTE NARRATIF, LA MENTION D'OFFICE AU
/// RCS ET L'ENVOI BANQUE DE FRANCE que le code declenche (OPE_EVENEMENT, RefreshAffichageMOF_BDF :2185-2420 et ValidationSauver
/// :1871-1955 : MentionsOfficeV2 -- EVNPR_TEXTE_NARRATIF, EDI_MOF ou l'edition PRCS_MSUP, EDI_BDF ; le texte calcule, ou celui que l'agent
/// saisit dans « Texte de la mention d'office », refuse en rouge s'il reste a completer ou si la PC n'est pas ouverte) ; enfin LES MOTS
/// DIRECTEURS de la PC ou de la prevention (RIG_MOTS_DIRECTEUR_PCINST, MotsDirecteursPcV2.cs) : l'etape PC du depot, en lecture seule mais
/// chargee (PROC_DEPPC.Designer.cs:29, PROC_DEPPC.cs:107 ; Etape.Moteur.cs:572-583), les regenere a la validation
/// (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246 ; prevention : PROC_DEPPRV.Designer.cs:28, OPE_PREVENTION.cs:523-529), juges ajoutes compris.
/// Trace : famille « affaire », « a cree » ; la facture, l'edition, l'annonce, la mention, l'envoi BDF et les mots directeurs s'ils changent.
///
/// LES EVENEMENTS A VENIR SAISIS A LA MAIN (EtapeEvenementFuturPc, PROC_DEPPC.cs:88-89) : « code jj/mm/aaaa » par ligne, la date au plus tard
/// (DepotsPcV2.LigneEvenementAsync, EcrireAVenirAsync) ; une ligne illisible ou un code inconnu passe le champ en rouge.
/// LE DEPOT SUR UNE PREVENTION (PROC_DEPPRV, processus DEPPR ; mesure sur RIG_DEV le 03/12/2026 : 195 demandes DEPPR, 175 facturees, depots
/// de categorie PRV « PVR2026/00093 », articles 21-37 et 21-902 sans condition) : le numero saisi designe une PC, sinon une prevention
/// (DepotsPcV2.TrouverPreventionAsync), verrouillee (sequenceur 2R) ; la demande DEPPR sur la prevention (2R), l'evenement et le depot sur
/// EVNPR_ID_PREVE ; la facture des articles « P » au compte prevention (jamais au forfait : HF vrai, EvenementProcedure.cs:3989 ; une autre
/// condition passe « Articles » en rouge), tarif a la date de reference de la prevention (Prevention.DateReferenceFacturation, :252-260) ;
/// le certificat DEPOT_PRV « Certificat de dépôt Prévention - n° » (OPE_DEPOT.cs:254-256). Ni mention d'office ni envoi BDF (RIG v2 : PC
/// seulement, OPE_EVENEMENT.cs:1876) : un texte saisi est refuse en rouge ; un code « avec BODACC » sur une prevention est refuse en rouge
/// (aucun code de depot sur prevention de RIG_DEV n'en porte : 0 sur 8).
/// LE DESTINATAIRE DU CERTIFICAT (DepotsPcV2.EcrireCertificatAsync), comme RIG v2 l'enregistre : le document interne, coche par defaut ; ou,
/// pour une piece numerisee, l'ORGANE DEPOSANT que l'agent saisit dans « Déposant de la pièce numérisée » (« LIQ », « LIQ ABREGE » : un mandataire
/// en mission ; OPE_DEPOT.cs:268-276 ; DepotsPcV2.DeposantAsync), pose aussi sur l'evenement (EVNPR_ID_DEPOSANT_GED). Refus en rouge : code
/// sans piece numerisee, fonction de juge, organe absent ou ambigu, certificat decoche.
/// LA GRILLE DES ORGANES (EtapeOrganesPc / EtapeOrganesPrv, PROC_DEPPC.cs:75-76, PROC_DEPPRV.cs:74-75 ; DepotsPcV2.OrganesAsync et
/// EcrireOrganesAsync) : « Organes ajoutés » (GERER_PC ou ETRE_JUGE_COMM, numerotes apres leur fonction, en mission depuis la date de
/// l'evenement) et « Fins de mission » (un organe en mission, sa fin a cette date) ; fonction de FONCTION_PC, mandataire ou juge actif, mission
/// d'un administrateur : sinon le champ en rouge. Le texte de la mention d'office lit la PC avec ces changements (MentionsOfficeV2.PcAsync).
///
/// LES AUTRES DESTINATAIRES DU CERTIFICAT (lot 20 du plan-0b5d53ce, decision du chef « Restes PC ») : ceux que l'agent coche au tableau des
/// editions de RIG v2 dans la liste de la PC ou de la prevention (OPE_DEPOT.cs:265, RecupDestEditLot2FROMProcedureCollective,
/// DestinatairesEditionsLot2.cs:1526-1937), saisis dans « Autres destinataires du certificat » (« PC », « DIR », « CREAN/12 »…,
/// DepotsPcV2.AutresDestinatairesAsync) : un certificat par destinataire, son adresse, son courriel, son coffre ; un code absent ou ambigu
/// passe le champ en rouge. LES EDITIONS DE L'EVENEMENT DEPOSE (OPE_EVENEMENT, DoGenererLesEditions :1721-1735) : le calcul unique
/// (EditionsEvenement.CreerPcAsync) -- maquettes « P » du code, « B » de son annonce BODACC, une ligne par destinataire.
///
/// LA PUBLICITE JAL DE L'EVENEMENT (lot 37 du plan-0b5d53ce, 08/12/2026, OPE_PUBLICITE) : le journal et le texte, controles avant toute
/// ecriture (DepotsPcV2.PubliciteJalAsync) puis la ligne v2.PUBLICITE sur l'evenement (DepotsPcV2.EcrirePubliciteJalAsync) ; le texte de
/// l'annonce BODACC lit le journal et la date d'envoi de cette publicite (NOMJAL, DATEENVJAL).
/// LES DIRIGEANTS DE LA PC OU DE LA PREVENTION (lot 37 du plan-0b5d53ce, 08/12/2026 ; l'etape ETP_DIRIGEANTS_PC, PROC_DEPPC.Designer.cs:31,
/// PROC_DEPPRV.Designer.cs:30 ; OPE_DIRIGEANTS_PC.cs) : « Dirigeants » ajoutes, « Dirigeants retirés » (PDIR, DIR2…), controles avant toute
/// ecriture (DepotsPcV2.DirigeantsAsync, le champ en rouge), ecrits apres le depot et renumerotes comme ProcedureCollective.Sauve
/// (DepotsPcV2.EcrireDirigeantsAsync) ; la balise &lt;DIRIGEANTPC&gt; de la mention d'office lit le premier dirigeant avec ces changements.
/// </summary>
internal sealed class EcrivainDepotsEvenementPc : IEcrivainEcran
{
    internal const string NomEcran = "Dépôts d'événement PC";

    /// <summary>Les etapes et champs du descripteur PROC_DEP (Ouvrir.cs), au mot pres.</summary>
    internal const string EtapeProcedure = "Procédure", EtapeEvenement = "Événement survenu", EtapeAVenir = "Événement à venir",
                          EtapeOrganes = "Organes et dirigeants";

    internal const string ChampNumero = "Numéro de procédure", ChampCode = "Code de l'événement", ChampDate = "Date", ChampAVenir = "Événement à venir",
                          ChampOrganesAjoutes = "Organes ajoutés", ChampFinsMission = "Fins de mission";

    /// <summary>Les seules saisies que « Enregistrer le dépôt » lit ; toute autre saisie remplie refuse le geste (controle 0).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        GesteEcran.Cle(EtapeProcedure, ChampNumero), GesteEcran.Cle(EtapeEvenement, ChampCode), GesteEcran.Cle(EtapeEvenement, ChampDate),
        GesteEcran.Cle(EtapeEvenement, DepotsPcV2.ChampSansCertificat), GesteEcran.Cle(FacturationV2.Etape, DepotsPcV2.ChampSansFacture),
        GesteEcran.Cle(EtapeEvenement, DepotsPcV2.ChampCategorie), GesteEcran.Cle(EtapeEvenement, MentionsOfficeV2.ChampTexte), GesteEcran.Cle(EtapeEvenement, DepotsPcV2.ChampDeposant), GesteEcran.Cle(EtapeEvenement, DepotsPcV2.ChampAutresDestinataires), GesteEcran.Cle(EtapeAVenir, ChampAVenir), GesteEcran.Cle(EtapeOrganes, ChampOrganesAjoutes), GesteEcran.Cle(EtapeOrganes, ChampFinsMission),
        GesteEcran.Cle(EtapeOrganes, DepotsPcV2.ChampDirigeants), GesteEcran.Cle(EtapeOrganes, DepotsPcV2.ChampDirigeantsRetires),
        GesteEcran.Cle(EtapeEvenement, DepotsPcV2.ChampJournal), GesteEcran.Cle(EtapeEvenement, DepotsPcV2.ChampTexteJal),
        .. FacturationV2.Saisies,
    ];

    public string Procedure => "PROC_DEP";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => DeposerAsync(geste, null, ct);

    /// <summary>Le dépôt, sur une demande neuve ou sur la demande d'un document <paramref name="recu"/> au coffre-fort (processus DCOFFRE, EcrivainDepotsCoffre.cs) : les mêmes étapes de RIG v2
    /// (PROC_DCOFFRE_GED reprend celles de PROC_DEPPC et PROC_DEPPRV).</summary>
    internal static async Task<IssueGeste> DeposerAsync(GesteEnCours geste, DepotsPcV2.DocumentRecu? recu, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        static IssueGeste Rouge(string etape, string champ, string motif) => IssueGeste.Refuser(motif, [IssueGeste.Champ(etape, champ, motif)]);
        // 0. Ce que l'ecrivain ne lit pas.
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key) && !(recu is not null && v.Key.StartsWith(DepotsPcV2.EtapeDocument + " › ", StringComparison.Ordinal)) && v.Value is not ("false" or "0"))
                is { Key: { } nonLue })
        {
            // Le champ fautif passe en rouge (exigence 3 du plan) : la cle est « etape › champ » (GesteEcran.Cle).
            var motif = $"« {nonLue} » n'est pas lu par « Enregistrer le dépôt » de la V3 : le dépôt l'ignorerait, rien n'est enregistré.";
            return nonLue.Split(" › ", 2) is [var etapeNonLue, var champNonLue] ? Rouge(etapeNonLue, champNonLue, motif) : IssueGeste.Refuser(motif);
        }
        // 1-2. Les saisies obligatoires, la PC, son verrou, le code.
        foreach (var (etape, champ) in new[] { (EtapeProcedure, ChampNumero), (EtapeEvenement, ChampCode), (EtapeEvenement, ChampDate) })
            if (S(etape, champ).Length == 0) return Rouge(etape, champ, Obligatoire($"{etape} › {champ}"));
        if (Date(S(EtapeEvenement, ChampDate)) is not { } date)
            return Rouge(EtapeEvenement, ChampDate, $"« {EtapeEvenement} › {ChampDate} » : date illisible ({S(EtapeEvenement, ChampDate)}).");

        var numero = S(EtapeProcedure, ChampNumero).Replace(" ", "", StringComparison.Ordinal);
        // Une PC (PROC_DEPPC), sinon une PREVENTION (PROC_DEPPRV, DEPPR) : la recherche de l'ecran porte les deux (« Rechercher une procédure
        // collective ou une prévention »), RIG v2 les depose par le meme ETP_EVENEMENT (MetierDepotPcObligatoire, PROC_DEPPRV.cs:38-42).
        var pcTrouvee = await DepotsPcV2.TrouverAsync(geste, numero, ct);
        var prevention = pcTrouvee is null ? await DepotsPcV2.TrouverPreventionAsync(geste, numero, ct) : null;
        if ((pcTrouvee ?? prevention) is not { } pc)
            return Rouge(EtapeProcedure, ChampNumero, $"Aucune procédure collective ni prévention ne porte le numéro « {numero} » dans la base du greffe.");
        var surPrevention = prevention is not null;
        var (processus, porteur) = surPrevention ? ("DEPPR", DepotsPcV2.PorteurPrevention) : ("DEPPC", DepotsPcV2.PorteurPc);
        if (recu is not null) processus = DepotsPcV2.CodeCoffre;
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, surPrevention ? "Prévention" : "Procédure collective",
                surPrevention ? CreationPcV2.SequenceurPrevention : DepotsPcV2.SequenceurPc, pc.Id.ToString(CultureInfo.InvariantCulture), ct) is { } verrou)
            return Rouge(EtapeProcedure, ChampNumero, verrou);
        var codeSaisi = S(EtapeEvenement, ChampCode);
        if (await DepotsPcV2.CodeAsync(geste, codeSaisi, ct) is not { } codeLu)
            return Rouge(EtapeEvenement, ChampCode, DepotsPcV2.CodeNonPropose(codeSaisi));
        // La categorie du depot : celle du code, sinon celle que l'agent choisit (OPE_DEPOT.cs:174-183).
        var (code, refusCategorie) = await DepotsPcV2.CategorieAsync(geste, codeLu, S(EtapeEvenement, DepotsPcV2.ChampCategorie), ct);
        if (code is null) return Rouge(EtapeEvenement, DepotsPcV2.ChampCategorie, refusCategorie!);
        // Un document recu au coffre-fort est la piece numerisee de l'evenement, meme quand le code n'en prevoit pas ; son deposant est un organe de la procedure.
        if (recu is not null) code = code with { PieceNumerisee = true, NatureDocGed = recu.Nature.Length > 0 ? recu.Nature : code.NatureDocGed, TypeDeposantGed = "MANDATAIRE_PC" };
        // 3-4. La facture et le certificat, prepares avant toute ecriture.
        var (facture, refusFacture) = await DepotsPcV2.PreparerFactureAsync(geste, pc, code.Code, processus, ct, surPrevention);
        if (facture is null) return refusFacture!;
        var (certificat, refusCertificat) = await DepotsPcV2.CertificatPrevuAsync(geste, EtapeEvenement, code, ct,
            surPrevention ? DepotsPcV2.ParametreCertificatPrevention : DepotsPcV2.ParametreCertificat);
        if (refusCertificat is not null) return refusCertificat;
        // 5 bis. La publicite JAL de l'evenement (OPE_PUBLICITE, lot 37 du plan-0b5d53ce) : la PC comme la prevention, controlee avant toute ecriture.
        // fix-ok: ordre (lot 37) -- la publicite JAL passe AVANT l'annonce BODACC : le texte BODACC lit le journal et la date d'envoi de la
        // publicite de l'evenement (NOMJAL, DATEENVJAL : IPubliciteJudiciaire.cs:412-433) ; cause lue dans le code RIG v2 le 08/12/2026.
        var (jal, refusJal) = await DepotsPcV2.PubliciteJalAsync(geste, pc, code, surPrevention, date, EtapeEvenement,
            S(EtapeEvenement, DepotsPcV2.ChampJournal), S(EtapeEvenement, DepotsPcV2.ChampTexteJal), ct);
        if (refusJal is not null) return refusJal;
        // L'annonce BODACC d'un evenement de prevention (MetierBODACCVisible, OPE_EVENEMENT.cs:579-589) : aucun code de depot sur prevention de
        // RIG_DEV n'en porte (0 sur 8, mesure le 03/12/2026) ; la V3 ne la redige pas -- un tel code passe en rouge, rien d'ecrit.
        DepotsPcV2.AnnoncePc? annonce = null;
        if (surPrevention && code.AvecBodacc)
            return Rouge(EtapeEvenement, ChampCode, $"Le code {code.Code} demande une annonce BODACC sur la prévention {pc.Numero} : la V3 ne rédige pas l'annonce " +
                                                    "d'un événement de prévention, rien n'est enregistré. Faites ce dépôt dans RIG v2.");
        if (!surPrevention)
        {
            var (a, refusAnnonce) = await DepotsPcV2.AnnonceAsync(geste, pc, code, EtapeEvenement, ChampCode, ct, jal?.Libelle, jal?.DateEnvoi);
            if (refusAnnonce is not null) return refusAnnonce;
            annonce = a;
        }
        // Les evenements a venir saisis a la main (l'etape EtapeEvenementFuturPc, PROC_DEPPC.cs:88-89) : « code jj/mm/aaaa » par ligne, la date au
        // plus tard ; une ligne illisible ou un code inconnu passe le champ en rouge.
        var aVenir = new List<(DepotsPcV2.CodeAvecDepot Code, DateTime Maxi)>();
        foreach (var ligne in DepotsPcV2.Lignes(S(EtapeAVenir, ChampAVenir)))
        {
            var (codeAVenir, maxi, refusAVenir) = await DepotsPcV2.LigneEvenementAsync(geste, ligne, ct);
            if (refusAVenir is not null) return Rouge(EtapeAVenir, ChampAVenir, refusAVenir);
            aVenir.Add((codeAVenir!, maxi!.Value));
        }
        // Les organes de la grille (EtapeOrganesPc / EtapeOrganesPrv) : ajouts et fins de mission, controles avant toute ecriture.
        var (organes, refusOrganes, champOrganes) = await DepotsPcV2.OrganesAsync(geste, surPrevention ? "PREVE" : "PRCLL", pc.Id,
            S(EtapeOrganes, ChampOrganesAjoutes), S(EtapeOrganes, ChampFinsMission), ChampOrganesAjoutes, ChampFinsMission, ct);
        if (organes is null) return Rouge(EtapeOrganes, champOrganes!, refusOrganes!);
        // Les dirigeants de l'etape « Dirigeants » (ETP_DIRIGEANTS_PC) : ajouts et retraits, controles avant toute ecriture.
        var (dirigeants, refusDirigeants, champDirigeants) = await DepotsPcV2.DirigeantsAsync(geste, surPrevention ? "PREVE" : "PRCLL", pc.Id,
            S(EtapeOrganes, DepotsPcV2.ChampDirigeants), S(EtapeOrganes, DepotsPcV2.ChampDirigeantsRetires), DepotsPcV2.ChampDirigeants,
            DepotsPcV2.ChampDirigeantsRetires, ct);
        if (dirigeants is null) return Rouge(EtapeOrganes, champDirigeants!, refusDirigeants!);
        // Le deposant de la piece numerisee, a qui le certificat est adresse (OPE_DEPOT.cs:268-276) ; vide : le document interne.
        DepotsPcV2.Deposant? deposant = null;
        if (S(EtapeEvenement, DepotsPcV2.ChampDeposant) is { Length: > 0 } saisieDeposant)
        {
            var (d, refusDeposant) = await DepotsPcV2.DeposantAsync(geste, surPrevention ? "PREVE" : "PRCLL", pc.Id, code, saisieDeposant, organes, ct);
            if (d is null) return Rouge(EtapeEvenement, DepotsPcV2.ChampDeposant, refusDeposant!);
            if (certificat is null)
                return Rouge(EtapeEvenement, DepotsPcV2.ChampSansCertificat, $"Le déposant {d.Fonction} {d.Abrege} reçoit le certificat de dépôt : décochez « {DepotsPcV2.ChampSansCertificat} ».");
            deposant = d;
        }
        // Les autres destinataires du certificat, coches au tableau des editions de RIG v2 (la liste de la PC ou de la prevention) : lus avant
        // toute ecriture ; une ligne absente de la liste ou ambigue passe le champ en rouge.
        var autres = new List<EditionsEvenementV2.Destinataire>();
        if (S(EtapeEvenement, DepotsPcV2.ChampAutresDestinataires) is { Length: > 0 } saisieAutres)
        {
            if (certificat is null)
                return Rouge(EtapeEvenement, DepotsPcV2.ChampSansCertificat, $"« {DepotsPcV2.ChampAutresDestinataires} » est saisi : ils reçoivent le certificat de dépôt, décochez « {DepotsPcV2.ChampSansCertificat} ».");
            var (lus, refusAutres) = await DepotsPcV2.AutresDestinatairesAsync(geste, surPrevention ? "PREVE" : "PRCLL", pc.Id, saisieAutres, ct);
            if (lus is null) return Rouge(EtapeEvenement, DepotsPcV2.ChampAutresDestinataires, refusAutres!);
            autres = lus;
        }
        // 5. Le texte narratif, la mention d'office et l'envoi BDF (MentionsOfficeV2), controles avant toute ecriture -- sur une PC seulement : RIG v2
        // ne les pose que pour « Evenement.procedureCollective != null » (OPE_EVENEMENT.cs:1876, :1921) ; un texte saisi sur une prevention est refuse.
        MentionsOfficeV2.PcMof? pcMof = null;
        MentionsOfficeV2.Prevue? mention = null;
        if (surPrevention)
        {
            if (S(EtapeEvenement, MentionsOfficeV2.ChampTexte).Length > 0)
                return Rouge(EtapeEvenement, MentionsOfficeV2.ChampTexte, $"Une prévention n'a pas de mention d'office (RIG v2 ne la pose que sur une procédure " +
                                                                           $"collective) : videz « {MentionsOfficeV2.ChampTexte} ».");
        }
        else
        {
            pcMof = (await MentionsOfficeV2.PcAsync(geste, pc.Id, ct, organes.Vide ? null : organes, dirigeants.Vide ? null : dirigeants))!;
            var (m, refusMention) = await MentionsOfficeV2.PreparerAsync(geste, pcMof, code.Code, date, S(EtapeEvenement, MentionsOfficeV2.ChampTexte),
                EtapeEvenement, ct);
            if (refusMention is not null) return refusMention;
            mention = m;
        }

        // L'ecriture : le depot, la facture, le certificat.
        var (depot, refus) = await DepotsPcV2.EcrireAsync(geste, processus, pc, code, date, mere: null, ct, porteur, recu);
        if (depot is null) return IssueGeste.Refuser(refus!);
        if (deposant is not null) await DepotsPcV2.EcrireDeposantAsync(geste, depot.IdEvenement, deposant, ct);
        // La publicite JAL, sur l'evenement qui vient d'etre ecrit (OPE_PUBLICITE l'enregistre avec lui).
        int? idJal = jal is null ? null : await DepotsPcV2.EcrirePubliciteJalAsync(geste, jal, pc, depot, ct);
        var tracesOrganes = organes.Vide ? []
            : await DepotsPcV2.EcrireOrganesAsync(geste, surPrevention ? "PREVE" : "PRCLL", pc.Id, pc.Numero, organes, date, ct);
        var tracesDirigeants = dirigeants.Vide ? []
            : await DepotsPcV2.EcrireDirigeantsAsync(geste, surPrevention ? "PREVE" : "PRCLL", pc.Id, pc.Numero, dirigeants, ct);
        var aVenirEcrits = new List<(int Id, string Code, DateTime Maxi)>();
        foreach (var (codeAVenir, maxi) in aVenir) aVenirEcrits.Add((await DepotsPcV2.EcrireAVenirAsync(geste, pc.Id, codeAVenir, maxi, ct, porteur), codeAVenir.Code, maxi));
        FacturationV2.Facturation? facturation = null;
        int? idClientCree = null;
        if (facture.Preparation is { } preparation)
        {
            var (f, cree, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
                new FacturationV2.DemandeAFacturer(depot.IdDemande, depot.NumeroDemande, depot.IdAffaire), ct);
            if (f is null) return IssueGeste.Refuser(refusEcriture!);
            (facturation, idClientCree) = (f, cree);
        }
        int? idCertificat = certificat is null ? null : await DepotsPcV2.EcrireCertificatAsync(geste, certificat, depot, ct, surPrevention, deposant);
        var idAutres = new List<(int Id, EditionsEvenementV2.Destinataire Destinataire)>();
        foreach (var autre in autres)
            idAutres.Add((await DepotsPcV2.EcrireCertificatAsync(geste, certificat!, depot, ct, surPrevention, autre: autre), autre));
        if (recu is not null) await DepotsPcV2.TraiterDocumentAsync(geste, recu, code, depot, deposant, idCertificat, ct);
        if (facturation is not null) await DepotsPcV2.EditionFactureAsync(geste, pc, surPrevention, depot, facturation.Facture.Client, ct);
        int? idAnnonce = annonce is null ? null : await DepotsPcV2.EcrireAnnonceAsync(geste, annonce, pc, depot, date, masse: false, ct);
        var mof = mention is null ? null
            : await MentionsOfficeV2.EcrireAsync(geste, mention, pcMof!, pc.Id, pc.Numero, depot.IdEvenement, depot.NumeroSourceEvenement, date, depot.IdDemande, ct);
        // LES EDITIONS DE L'EVENEMENT DEPOSE (OPE_EVENEMENT, DoGenererLesEditions :1721-1735 ; le calcul unique, lot 20 du plan-0b5d53ce) : ses
        // maquettes « P », puis « B » par son annonce BODACC (« Duplicata BODACC » → INST_BOD dans RIG_DEV), sur la liste de la PC ou de la
        // prevention, apres l'ecriture des organes, de l'annonce et de la mention que leurs destinataires et leurs conditions lisent.
        var contexte = surPrevention ? await DepotsPcV2.ContextePreventionAsync(geste, pc, ct) : await DepotsPcV2.ContexteAsync(geste, pc, ct);
        var bilan = await EditionsEvenement.CreerPcAsync(geste, depot.IdDemande, depot.NumeroDemande, pc.Id, surPrevention, contexte, depot.IdEvenement, ct);
        if (recu is not null) await DepotsPcV2.ClasserEditionsAsync(geste, depot, idCertificat, ct);
        // LES MOTS DIRECTEURS, en dernier : l'etape PC du depot (ETP_PROCEDURE_COLLECTIVE, PROC_DEPPC.Designer.cs:29), ou prevention (ETP_PREVENTION,
        // PROC_DEPPRV.Designer.cs:28), est en lecture seule (PROC_DEPPC.cs:107) mais chargee : le moteur lui passe la validation sans regarder la
        // lecture seule (Etape.Moteur.cs:572-583), et elle les regenere (OPE_PROCEDURE_COLLECTIVE.cs:1240-1246, OPE_PREVENTION.cs:523-529), avec
        // les organes que ce depot vient d'ajouter (les juges). Silencieux comme dans RIG v2 : la trace seule le dit.
        // fix-ok: ajout (lot 8, msg-bd8ea140 du chef) -- cause lue le 04/12/2026 : le depot PC n'appelait pas GenererPcAsync, alors que l'etape PC
        // chargee de PROC_DEPPC les refait (sources ci-dessus) ; banc : PROC_DEP.gestes, bloc 20 (juge ajoute -> mot JU).
        var mots = surPrevention ? await MotsDirecteursV2.GenererPreventionAsync(geste, pc.Id, ct) : await MotsDirecteursV2.GenererPcAsync(geste, pc.Id, ct);

        var libelleCertificat = surPrevention ? "certificat de dépôt Prévention" : "certificat de dépôt PC";
        var message = $"Dépôt {depot.NumeroDepot} enregistré dans la base du greffe sur la {(surPrevention ? "prévention" : "procédure")} {pc.Numero} ({code.Code} du " +
                      $"{date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})";
        if (depot.CodeFutur is not null) message += $", événement à venir {depot.CodeFutur} créé";
        if (aVenirEcrits.Count > 0)
            message += $", {aVenirEcrits.Count} événement{(aVenirEcrits.Count > 1 ? "s" : "")} à venir saisi{(aVenirEcrits.Count > 1 ? "s" : "")} (" +
                       string.Join(", ", aVenirEcrits.Select(a => $"{a.Code} au plus tard le {a.Maxi.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}")) + ")";
        if (!organes.Vide) message += " ; " + DepotsPcV2.MessageOrganes(organes);
        if (!dirigeants.Vide) message += " ; " + DepotsPcV2.MessageDirigeants(dirigeants);
        message += " ; " + (facturation?.Message() ?? facture.SansFacture);
        message += certificat is null ? " ; sans certificat de dépôt." : $" ; {libelleCertificat} - {depot.NumeroDepot} dans la file des éditions, " +
                   (deposant is null ? "document interne" : $"adressé au déposant {deposant.Fonction} {deposant.Designation}") +
                   string.Concat(autres.Select(a => $", et à {a.Code} {a.Libelle}")) + ".";
        if (annonce is not null) message += $" Annonce BODACC {annonce.Type} à envoyer.";
        if (jal is not null)
            message += $" Publicité JAL{(jal.TypeJal is null ? "" : " " + jal.TypeJal)}{(jal.Edi ? " à envoyer" : " enregistrée, sans envoi EDI")}" +
                       $" ({jal.Journal ?? "journal non précisé"}, envoi le {jal.DateEnvoi.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}).";
        if (mof?.Message() is { Length: > 0 } posees) message += $" Texte de la mention enregistré ; {posees}.";
        else if (mention is not null) message += " Texte de la mention enregistré" + (mention.SansMention is { } sans ? $" ; {sans}." : ".");
        message += EditionsEvenement.Message([bilan]);
        List<TraceGeste> traces = [DepotsPcV2.Trace(surPrevention ? "dépôt sur prévention" : "dépôt d'événement PC", depot, pc, code, date)];
        traces.AddRange(tracesOrganes);
        traces.AddRange(tracesDirigeants);
        traces.AddRange(aVenirEcrits.Select(a => new TraceGeste("affaire", $"l'événement à venir {a.Code} de la procédure {pc.Numero}",
            a.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Pc = pc.Numero, Code = a.Code, DateMaxi = a.Maxi.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) })));
        if (facturation is not null) traces.AddRange(facturation.Traces(idClientCree));
        if (idCertificat is { } ed)
            traces.Add(new TraceGeste("demande", $"le {libelleCertificat} - {depot.NumeroDepot}", ed.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Edition = certificat!.Code, Depot = depot.NumeroDepot, Demande = depot.NumeroDemande,
                      Destinataire = deposant is null ? "Document interne" : $"{deposant.Fonction} {deposant.IdMandataire} {deposant.Designation}" }));
        traces.AddRange(idAutres.Select(a => new TraceGeste("demande", $"le {libelleCertificat} - {depot.NumeroDepot}", a.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Edition = certificat!.Code, Depot = depot.NumeroDepot, Demande = depot.NumeroDemande, Destinataire = $"{a.Destinataire.Code} {a.Destinataire.Valeur} {a.Destinataire.Libelle}" })));
        if (idAnnonce is { } bod) traces.Add(DepotsPcV2.TraceAnnonce(bod, annonce!, depot));
        if (idJal is { } pubJal) traces.Add(DepotsPcV2.TraceJal(pubJal, jal!, depot));
        if (mof is not null) traces.AddRange(MentionsOfficeV2.Traces(mof, pc.Numero, code.Code));
        if (mots.Avant != mots.Apres)
            traces.Add(new TraceGeste("affaire", $"les mots directeurs de la {(surPrevention ? "prévention" : "procédure")} {pc.Numero}",
                mots.Id.ToString(CultureInfo.InvariantCulture), mots.Avant is null ? "a cree" : "a modifie",
                mots.Avant is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { ["Mots directeurs"] = mots.Avant },
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Mots directeurs"] = mots.Apres }));
        // Le tableau des editions apres la validation (ResultatGeste.Editions, EditionsV2.DuGesteAsync ; modele : EcrivainComptesAnnuels).
        return new IssueGeste.Fait(message, [.. traces], [depot.IdDemande.ToString(CultureInfo.InvariantCulture)])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [depot.IdDemande], ct),
        };
    }
}
