using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Reprise d'un ancien dossier » (PROC_REPRIPM ; processus REPRIPM de RIG v2, puis REPRIPM2 et REPRIPP : voir LES AUTRES REPRISES) : « Valider la reprise » valide la demande REPRIPM d'un
/// dossier RCS existant, reçue (à valider, état Q) ou créée à la volée. Mode d'emploi : EcrivainEcran.cs ; lignes : LecteurReprisePm.cs.
/// Plan-0b5d53ce, lot 35 (07/12/2026 ; règles relues le 08/12/2026).
///
/// SOURCE (ancien RIG) : REPRIPM est une demande (rcs.Demande, DMND_CODE_PROSS = 'REPRIPM', MODELE_PROCESSUS 1321, « Reprendre un dossier
/// personne morale 1 », MDPRC_FACTURATION = 0 dans RIG_DEV). Sa reprise, Bin Ult Dot Net\ULT_CRIBAUD_NET\ULT_RBEHISTO.cs:19 (une seule fois,
/// pour REPRIPM) : le dossier est lu (29-32), puis les lignes RBE de la demande sont lues (41). Une ligne RBE porteuse d'anomalie arrête le
/// chargement (48-55) et le message dit pourquoi : dossier radié (isRadie), pas de type B1, C1 ou D1 (isPM1), bénéficiaires déjà saisis
/// (hasBenef), dépôt BEN postérieur (hasDasBen), demande en attente (hasQwin). Sans ligne RBE, la reprise ne charge aucun bénéficiaire.
/// MESURE DANS RIG_DEV (demandes REPRIPM validées depuis le 01/01/2025 : 3 238 ; lues le 08/12/2026, lecture seule) :
///   - DMND_DATE_MODIFICATION = DMND_DATE_VALIDATION : 3 238 sur 3 238 ;
///   - action au registre : RIG v2 n'en crée AUCUNE à la validation. 947 demandes n'ont pas de lien (DMND_ID_ACTRC vide), 2 288 pointent vers une
///     action du dossier antérieure à la demande, 3 vers une autre action ;
///   - compteur de mises à jour (DSSRC_COMPTEUR_MAJ) : aucune écriture dans la source ni dans les procédures et déclencheurs de RIG_DEV ; la
///     référence reste à 0 ;
///   - dates du dossier : DSSRC_DATE_MAJ, _INFOG et _INTERG valent le jour de la validation pour 2 110 reprises ; pour les 1 128 autres, une
///     au moins diffère (cause non mesurée : une mise à jour postérieure ?) ;
///   - FACTURE : 0 facture liée à une demande depuis 2025 (FACTURE.FACTU_NUM_DEMANDE ; 5 factures à 0 € datent de 2007-2008), 0 article utilisé
///     (ARTICLE_UTILISE), DMND_FACTURE = 0 sur les 3 250, MDPRC_FACTURATION = 0 : la reprise n'est pas facturée dans RIG v2 ;
///   - AUCUN BODACC (0) ; AUCUNE réclamation ni refus (0 état N ou O) : une anomalie de reprise demande de passer la demande à l'état
///     « Terminé » (ULT_RBEHISTO.cs:55) ;
///   - éditions « lot un » : KBISXML_2_PDF rang 1 et KBISXML_1_PDF rang 2, bac SB, recto verso, non différées, sceau « sceau-et-signature »
///     (3 237 sur 3 238 au rang 1) ; un exemplaire pour 2 357 KBISXML_1_PDF sur 3 238, de 2 à 5 pour les autres (choix de l'agent) ;
///   - lettre d'envoi EFORMA1_1_IMP (rang 1, un exemplaire, sceau « signature », bac NORMAL, recto verso) : 2 241 reprises sur 3 238. Son taux
///     varie selon l'agent qui valide (de 30 % à 100 %) : un choix par demande, pas une règle automatique ;
///   - KBIS_XML : une ligne par reprise, générée à la validation (référence : 16:00:19 pour une validation à 16:00:08), qui porte le XML du
///     dossier, bloc &lt;rbe&gt; compris : 3 039 reprises depuis 2025 ;
///   - radiation : 287 reprises validées portent un dossier RADIÉ ; RIG v2 ne la refuse pas dans cette procédure (la règle de radiation de
///     ULT_RBEHISTO ne s'applique qu'aux lignes RBE_DATA) : la V3 la valide aussi, avec un avertissement.
///
/// CE QU'« Valider la reprise » CONTRÔLE (avant toute écriture ; chaque refus met son champ en rouge, toutes les erreurs à la fois) :
///   1. la demande reçue, si elle est saisie : une demande REPRIPM (sinon refus), à valider (état Q, « qualifiée » : RIG v2 l'appelle en
///      attente de validation, l'alerte 223 « RBE reprise d'historique - REPRIPM à valider ») ; un dossier saisi doit être le sien ;
///   2. le dossier : son numéro de gestion (requis : ULT_RBEHISTO.cs:31-33 lit le dossier avant tout contrôle, et 3 238 reprises validées sur
///      3 238 en portent un), un dossier RCS du greffe, de type B1, C1 ou D1 (ULT_RBEHISTO.cs:51, « Le dossier n'est pas de type B1, C1 ou D1. »).
///      ÉCART : PLUS STRICT QUE RIG v2. RIG v2 ne contrôle le type que sur une ligne RBE de la demande (isPM1, ULT_RBEHISTO.cs:48-51, dans la
///      boucle des lignes RBE_DATA) : sans ligne RBE, il valide la reprise d'un dossier de tout type. La V3 refuse un dossier d'un autre type
///      dans tous les cas, ligne RBE ou non : le libellé du processus vise ces personnes morales (MODELE_PROCESSUS 1321, « Reprendre un dossier
///      personne morale 1 », le « 1 » de isPM1). Non mesuré dans RIG_DEV : le nombre de reprises validées sur un dossier d'un autre type ;
///   3. la radiation : signalée en avertissement, pas refusée (voir la mesure ci-dessus) ;
///   4. l'historique RBE de la demande reçue : une demande qui porte des lignes rcs.DeclarationRbe (RBE_DATA.idDmnd, la clé que lit
///      RbeData.GetRbeDatas, Outils\DLL\RigMetier\Beneficiaire_Effectif\RbeData.cs:16-19) est REFUSÉE, son champ en rouge : RIG v2 y charge
///      les bénéficiaires à valider (ULT_RBEHISTO.cs:41-96), la V3 ne le fait pas (voir NON REPRIS), et la valider ici les perdrait sans le dire.
///
/// CE QUE LA VALIDATION ÉCRIT (lu sur les reprises validées de RIG_DEV, et les écrivains existants) :
///   - la DEMANDE : reçue (état Q), elle passe à l'état V, avec sa date de validation et sa date de modification (les deux égales), son
///     dossier (DMND_ID_DSRCS), son numéro de gestion (DMND_NUM_INDICATIF). Sa ligne du rapport général se ferme à V si elle a été créée
///     ici (CreationV2.CloreSessionAsync), sinon une session V s'y ajoute (CreationV2.LigneRapportAsync). Elle garde son nom. Elle ne reçoit
///     pas d'action : son lien vers l'action du dossier n'est pas touché (RIG_DEV, D2608301388 : DMND_ID_ACTRC, non repris ici).
///     SANS numéro saisie, la demande est CRÉÉE À L'ÉTAT Q (« qualifiée, en cours »), numérotée DMD, avec son arrivée et sa ligne ouverte
///     (CreationV2.CreerDemandeAvecArriveeAsync), puis VALIDÉE dans le même geste, son nom étant la dénomination du dossier : c'est ce que fait
///     le moteur de RIG v2 pour un processus lancé sur un dossier (Demande.CreateDemandeAutomate, Demande.cs:648-660, état Q) ; RIG_DEV :
///     D2608301388 créée le 24/03/2026 à 15:59:29, validée à 16:00:08 ;
///   - le DOSSIER (rcs.Dossier = DOSSIER_RCS) : DSSRC_DATE_MAJ, DSSRC_DATE_MAJ_INFOG et DSSRC_DATE_MAJ_INTERG au jour de la validation
///     (la règle que suivent 2 110 reprises sur 3 238) ;
///   - les éditions « lot un » (v2.LIGNE_EDITION, LignesEditionV2.AjouterAsync) : la lettre EFORMA1_1_IMP (rang 1) d'abord, sauf case
///     « Sans lettre d'envoi » cochée à l'étape « Éditions » (la même case que l'immatriculation), puis KBISXML_2_PDF rang 1 et KBISXML_1_PDF
///     rang 2 ; un exemplaire, bac SB (la lettre : NORMAL), recto verso, sceau « sceau-et-signature » (la lettre : « signature »), non différées ;
///   - le Kbis XML : le message batch « Regeneration KBIS de &lt;dossier&gt; » part dans la file du greffe (MessagesBatchV2.EnfilerKbisAsync,
///     lot 18) que RIG v2 relit pour recomposer le Kbis XML du dossier, bloc &lt;rbe&gt; compris (RIG_DEV : généré 11 s après la validation).
///     La V3 ne compose pas ce XML : 3 039 reprises depuis 2025 en ont un ;
///   - la trace du journal : famille « dossier », « a créé », la demande et ses éditions.
///   - l'alerte 223 (demandes REPRIPM à valider, LectureAlertes) : la reprise validée n'y compte plus.
///
/// PAS DE FACTURE (décision du chef du plan, 08/12/2026) : RIG v2 ne facture pas la reprise (MDPRC_FACTURATION = 0 ; 0 facture et 0 article
/// pour les demandes depuis 2025) ; la V3 non plus. Pas de BODACC, de réclamation ni de refus non plus : RIG v2 n'en a aucun pour cette
/// procédure (0 depuis 2025). Un refus de la V3 ne crée rien et met son champ en rouge.
///
/// LES AUTRES REPRISES (lot 3 du plan-9ec7f16d, 22/12/2026) : REPRIPP « Reprendre un ancien dossier personne physique 1 » (MODELE_PROCESSUS 1325) et
/// REPRIPM2 « Reprendre un dossier personne morale 2 » (1322), non facturées elles non plus. Mesuré sur leurs 1 322 et 212 demandes validées depuis
/// 2025 : la même validation, au mot près (date de modification = date de validation et indicatif = numéro de gestion sur toutes ; aucune facture, aucune
/// mention, aucune annonce ; les trois dates du dossier au jour de la validation ou plus tard) ; le type du dossier : A1 (1 320) ou I1 (2) pour REPRIPP,
/// B2 (210), B1 et D2 (1 et 1) pour REPRIPM2 ; un seul extrait, KBISXML_1_PDF au rang 2 -- un exemplaire pour 1 286 et 134 d'entre elles --, avec la
/// lettre EFORMA1_1_IMP au choix de l'agent (778 sur 1 322, 169 sur 212). Le code de la reprise se déduit du type du dossier (<see cref="CodeDuType"/>) :
/// l'agent ne choisit pas entre trois écrans. ÉCART : plus strict que RIG v2 sur le type, comme REPRIPM.
/// Lot 11 du plan-30d57fd7 (30/12/2026) : REPRIAC, l'agent commercial (type AC, 13 demandes validées depuis 2025), et REPRIPP2, l'établissement secondaire d'une personne physique (type A2, une) :
/// la même validation, un seul extrait au rang 2 sur les 14, la lettre sur 2 d'entre elles, aucune facture.
///
/// NON REPRIS (nommés ; le refus du contrôle 4 le dit à l'agent quand sa demande est concernée) :
///   - le CHARGEMENT DES BÉNÉFICIAIRES RBE (ULT_RBEHISTO.cs:41-96) : RIG v2 recopie les lignes RBE_DATA de la demande dans l'étape des
///     bénéficiaires, que l'agent valide. RBE_DATA est alimentée par le flux entrant RBE_HISTO (Edi\DLL\EdiMetier\EdiRbeHisto\RBE_HISTOEdiEntrant.cs).
///     Hors du lot 35 (décision du chef du plan, 08/12/2026). RIG_DEV n'a aucune ligne RBE pour les demandes depuis 2025 (2 367 lignes rattachées
///     à 1 454 demandes d'avant 2025). Une demande qui en porte est refusée (contrôle 4), jamais validée sans ses bénéficiaires ;
///   - la CORRECTION DU DOSSIER pendant la reprise : dans RIG v2, les étapes 2RIPP_S ou 2RIPM_2, ETB_PCPECX, 2RMOBR2 et FINREPRI rouvrent l'identité,
///     les établissements, les observations et les notes du dossier, que l'agent peut corriger avant de valider. La V3 valide le dossier tel qu'il est.
///     72 % des REPRIPP (952 sur 1 322) sont validées en moins d'une minute, sans rien corriger ; pour les autres, la correction reste à
///     faire hors de la reprise ;
///   - les PDF des éditions : non produits ici ; les lignes restent à l'état « I » (à imprimer).
/// </summary>
internal sealed class EcrivainReprisePm : IEcrivainEcran
{
    public string Procedure => "PROC_REPRIPM";
    public string Ecran => "Reprise d'un ancien dossier";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    /// <summary>Le code processus de RIG v2 (MODELE_PROCESSUS 1321).</summary>
    internal const string CodeProcessus = "REPRIPM";

    /// <summary>Les deux autres reprises (MODELE_PROCESSUS 1325 et 1322) : voir LES AUTRES REPRISES.</summary>
    internal const string CodePersonnePhysique = "REPRIPP", CodeMoraleSecondaire = "REPRIPM2", CodeAgentCommercial = "REPRIAC", CodePhysiqueSecondaire = "REPRIPP2";

    private static bool EstReprise(string code) => code is CodeProcessus or CodePersonnePhysique or CodeMoraleSecondaire or CodeAgentCommercial or CodePhysiqueSecondaire;

    /// <summary>La reprise d'un dossier de type <paramref name="type"/> ; null pour un type que RIG v2 ne reprend pas ainsi.</summary>
    internal static string? CodeDuType(string type) => type.Trim() switch
    {
        "B1" or "C1" or "D1" => CodeProcessus,
        "B2" or "C2" or "D2" => CodeMoraleSecondaire,
        "A1" or "I1" => CodePersonnePhysique,
        "A2" or "I2" => CodePhysiqueSecondaire,
        "AC" => CodeAgentCommercial,
        _ => null,
    };
    internal const string SectionDemande = "Demande reçue", ChampDemande = "N° de la demande";
    internal const string SectionDossier = "Dossier RCS", ChampNumero = "Numéro de gestion";

    internal const string MessageRefus = "Reprise non validée : corrigez les champs en rouge. Rien n'est enregistré.";
    internal const string SansDossier = "Indiquez le numéro de gestion du dossier RCS : une reprise porte sur un dossier existant.";
    internal const string DossierInconnu = "Aucun dossier RCS ne porte ce numéro de gestion dans le greffe.";
    internal const string PasPm = "Le dossier n'est pas de type B1, C1 ou D1.";
    /// <summary>Le refus d'un dossier dont le type n'est pas celui de la reprise reçue (<paramref name="code"/>), ou qu'aucune reprise ne prend.</summary>
    internal static string MauvaisType(string? code, string type) => code switch
    {
        CodeProcessus => PasPm,
        CodeMoraleSecondaire => "Le dossier n'est pas de type B2, C2 ou D2.",
        CodePersonnePhysique => "Le dossier n'est pas de type A1 ou I1.",
        CodePhysiqueSecondaire => "Le dossier n'est pas de type A2 ou I2.",
        CodeAgentCommercial => "Le dossier n'est pas celui d'un agent commercial (AC).",
        _ => $"Un dossier de type {type.Trim()} ne se reprend pas : une reprise porte sur une personne morale (B1, C1, D1, B2, C2, D2), physique (A1, I1, A2, I2) ou un agent commercial (AC).",
    };
    internal const string PasREPRIPM = "Cette demande n'est pas la reprise d'un ancien dossier (REPRIPM, REPRIPM2, REPRIPP, REPRIPP2 ou REPRIAC).";
    internal const string SansDemande = "Aucune demande ne porte ce numéro.";
    /// <summary>Le refus d'une demande qui porte un historique RBE (contrôle 4) : RIG v2 en charge les bénéficiaires, la V3 pas encore.</summary>
    internal static string AvecHistoriqueRbe(int lignes) =>
        $"Cette demande porte {lignes} bénéficiaire(s) de l'historique RBE : leur chargement n'est pas encore repris par la V3, la valider ici les perdrait. "
        + "Validez-la dans RIG v2.";
    internal const string SansCodeGreffe ="Le code du greffe est introuvable dans la base du greffe : le Kbis XML ne peut pas être demandé à RIG v2. Rien n'est enregistré.";

    /// <summary>La lettre d'envoi d'une reprise (RIG_DEV : rang 1, un exemplaire, bac NORMAL, recto verso ; sceau « signature » pour 2 240 sur 2 241).</summary>
    internal const string CodeLettre = "EFORMA1_1_IMP", SceauLettre = "signature";

    /// <summary>Le sceau des extraits Kbis (RIG_DEV : « sceau-et-signature » pour 3 237 sur 3 238 au rang 1).</summary>
    internal const string SceauKbis = "sceau-et-signature";

    /// <summary>Les extraits Kbis « lot un » d'une reprise validée (RIG_DEV, 3 238 sur 3 238) : code, rang. Un exemplaire, bac SB, recto verso.</summary>
    internal static readonly (string Code, short Rang)[] Editions = [("KBISXML_2_PDF", 1), ("KBISXML_1_PDF", 2)];

    /// <summary>L'extrait des deux autres reprises : KBISXML_1_PDF seul, au rang 2 (REPRIPP : 1 319 sur 1 322 ; REPRIPM2 : 209 sur 212).</summary>
    internal static readonly (string Code, short Rang)[] EditionsSeules = [("KBISXML_1_PDF", 2)];

    /// <summary>Une demande REPRIPM lue dans la base : son identifiant, son numéro, son état et le dossier qu'elle porte.</summary>
    internal sealed record DemandeReprise(int Id, string Numero, string Code, string Etat, string? NumeroGestion);

    /// <summary>Un dossier RCS lu dans la base : son identifiant, son numéro, son type, sa radiation et la dénomination de l'entreprise.</summary>
    internal sealed record DossierReprise(int Id, string NumeroGestion, string Type, DateTime? Radie, string? Denomination);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var numeroSaisi = CriteresConsultation.Numero(CreationV2.Saisi(geste, SectionDossier, ChampNumero));
        var numeroDemande = CreationV2.Saisi(geste, SectionDemande, ChampDemande);

        // 1. La demande reçue : une REPRIPM à valider, et le dossier qu'elle porte (le dossier saisi doit être le sien).
        DemandeReprise? recue = null;
        if (numeroDemande.Length > 0)
        {
            recue = await LireDemandeAsync(geste, numeroDemande, ct);
            if (recue is null) erreurs.Add(IssueGeste.Champ(SectionDemande, ChampDemande, SansDemande));
            else if (!EstReprise(recue.Code)) erreurs.Add(IssueGeste.Champ(SectionDemande, ChampDemande, PasREPRIPM));
            else if (recue.Etat != "Q") erreurs.Add(IssueGeste.Champ(SectionDemande, ChampDemande, $"Cette reprise n'est pas à valider : elle est {LibelleEtat(recue.Etat)}."));
            else if (numeroSaisi.Length > 0 && recue.NumeroGestion is { } portee && portee != numeroSaisi)
                erreurs.Add(IssueGeste.Champ(SectionDossier, ChampNumero, $"Ce n'est pas le dossier de cette demande ({portee})."));
            // 4. Son historique RBE : RIG v2 en charge les bénéficiaires (ULT_RBEHISTO.cs:41), la V3 pas encore : refusée, jamais validée sans eux.
            if (recue is { Code: CodeProcessus, Etat: "Q" } && await LignesRbeAsync(geste, recue.Id, ct) is > 0 and var rbe)
                erreurs.Add(IssueGeste.Champ(SectionDemande, ChampDemande, AvecHistoriqueRbe(rbe)));
        }

        // 2. Le dossier : son numéro (saisi, sinon celui de la demande), un dossier RCS du greffe, de type B1, C1 ou D1.
        var numero = numeroSaisi.Length > 0 ? numeroSaisi : recue?.NumeroGestion ?? "";
        DossierReprise? dossier = null;
        if (numero.Length == 0) erreurs.Add(IssueGeste.Champ(SectionDossier, ChampNumero, SansDossier));
        else if ((dossier = await LireDossierAsync(geste, numero, ct)) is null) erreurs.Add(IssueGeste.Champ(SectionDossier, ChampNumero, DossierInconnu));
        else if (CodeDuType(dossier.Type) is not { } duType || (recue is not null && EstReprise(recue.Code) && recue.Code != duType))
            erreurs.Add(IssueGeste.Champ(SectionDossier, ChampNumero, MauvaisType(recue?.Code, dossier.Type)));
        if (erreurs.Count > 0 || dossier is null) return IssueGeste.Refuser(MessageRefus, erreurs);

        // Le Kbis XML se demande à RIG v2 avec le code du greffe (commun.Reprise, BodaccV2.CodeGreffeAsync) : sans lui, rien n'est écrit.
        if (string.IsNullOrWhiteSpace(await BodaccV2.CodeGreffeAsync(geste, ct))) return IssueGeste.Refuser(SansCodeGreffe);

        var codeReprise = CodeDuType(dossier.Type)!;
        // Première écriture : la demande, puis le dossier et les éditions. Aucun contrôle après (EcrivainEcran.cs). Une demande reçue (Q) est
        // validée telle quelle ; sans numéro, la demande est créée à l'état Q, comme le moteur de RIG v2 (Demande.CreateDemandeAutomate), puis
        // validée dans le même geste : sa ligne du rapport, ouverte à la création, se ferme à V (une seule ligne, comme dans RIG_DEV).
        int idDemande;
        string numeroEcrit;
        if (recue is not null)
        {
            idDemande = recue.Id;
            numeroEcrit = recue.Numero;
        }
        else
        {
            var (creee, refusCreation) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, codeReprise, CreationV2.EtatQualifiee, ct);
            if (creee is not { } demande) return IssueGeste.Refuser(refusCreation ?? MessageRefus);
            idDemande = demande.Id;
            numeroEcrit = demande.Numero;
        }
        await ValiderDemandeAsync(geste, idDemande, dossier, creeeIci: recue is null, ct);

        // Le dossier : les trois dates de mise à jour au jour de la validation (RIG_DEV, 2 110 reprises sur 3 238 les portent toutes les trois).
        await geste.EcrireAsync("UPDATE rcs.Dossier SET ModifieLe = @jour, DateMajInfogreffe = @jour, DateMajIntergreffe = @jour WHERE Id = @dossier",
            ct, new SqlParameter("@jour", geste.Maintenant.Date), new SqlParameter("@dossier", dossier.Id));

        // Les éditions « lot un » : la lettre d'envoi d'abord (RIG_DEV : son identifiant précède celui des extraits), sauf « Sans lettre
        // d'envoi » ; puis les deux extraits Kbis.
        var sansLettre = EditionsRcsV2.Coche(CreationV2.Saisi(geste, EditionsRcsV2.Etape, EcrivainImmatriculation.SansLettre));
        var noms = new List<string>();
        if (!sansLettre)
        {
            await LignesEditionV2.AjouterAsync(geste, idDemande, CodeLettre, 1, null, SceauLettre, ct, 1, "NORMAL", true);
            noms.Add(CodeLettre);
        }
        foreach (var (code, rang) in codeReprise == CodeProcessus ? Editions : EditionsSeules)
        {
            await LignesEditionV2.AjouterAsync(geste, idDemande, code, rang, null, SceauKbis, ct, 1, "SB", true);
            noms.Add(code);
        }

        // Le Kbis XML du dossier : RIG v2 le recompose sur ce message batch (la file du greffe, lot 18). Le code du greffe a été vérifié avant
        // la première écriture : aucun refus n'est possible ici (EcrivainEcran.cs : pas de contrôle après l'écriture).
        var (idKbis, refusKbis) = await MessagesBatchV2.EnfilerKbisAsync(geste, dossier.Id, ct);
        if (idKbis is not { } numeroKbis) throw new InvalidOperationException(refusKbis ?? "Message Kbis sans numéro.");

        var trace = new TraceGeste("dossier", $"la reprise du dossier {dossier.NumeroGestion}", dossier.Id.ToString(), "a cree", null,
            new { Demande = numeroEcrit, Processus = codeReprise, Dossier = dossier.NumeroGestion, Editions = noms.ToArray(), Kbis = numeroKbis });
        var message = $"Reprise du dossier {dossier.NumeroGestion} validée : demande {numeroEcrit} ; {EcrivainBeneficiairesDossier.KbisDemande(numeroKbis)}. "
            + $"Éditions : {string.Join(", ", noms)}.";
        var ids = new[] { idDemande.ToString() };
        if (dossier.Radie is { } radie)
            return new IssueGeste.Fait(message + $" Attention : ce dossier est radié depuis le {radie:dd/MM/yyyy}. La reprise est validée comme dans l'ancien RIG, qui ne la refuse pas pour un dossier radié : à vérifier.", [trace], ids)
            {
                Avertissement = true,
            };
        return IssueGeste.Ecrit(message, ids, trace);
    }

    /// <summary>Le numéro d'indicatif d'une demande : le numéro de gestion, tronqué comme la colonne (14 caractères).</summary>
    internal static string Indicatif(string numeroGestion) => numeroGestion.Length > 14 ? numeroGestion[..14] : numeroGestion;

    /// <summary>Le libellé d'un état de demande, pour le message de refus (la lettre de DMND_ETAT_DEMANDE, Demande.cs eEtatDemande).</summary>
    internal static string LibelleEtat(string etat) => etat switch
    {
        "V" => "validée",
        "T" => "terminée",
        "X" => "supprimée",
        "O" => "refusée",
        "N" => "en réclamation",
        "W" => "en attente",
        "I" => "interrompue",
        "R" => "réservée",
        "A" => "arrivée",
        _ => $"dans l'état {etat}",
    };

    /// <summary>
    /// La validation de la demande de la reprise : état V, date de validation et date de modification (les deux au geste), dossier,
    /// indicatif. Sa ligne du rapport général : celle de la demande créée ici (ouverte à la création) se ferme à V ; celle d'une demande
    /// reçue garde sa ligne et y ajoute la session V. Le nom (la dénomination du dossier) n'est posé que sur une demande créée ici.
    /// </summary>
    private static async Task ValiderDemandeAsync(GesteEnCours geste, int idDemande, DossierReprise dossier, bool creeeIci, CancellationToken ct)
    {
        var nom = creeeIci ? dossier.Denomination : null;
        var nomEcrit = nom is { Length: > 255 } trop ? trop[..255] : nom;
        await geste.EcrireAsync($"""
            UPDATE rcs.Demande SET Etat = 'V', ValideeLe = @maintenant, ModifieeLe = @maintenant, EstEnCours = 0, NumeroIndicatif = @indicatif, Nom = COALESCE(@nom, Nom) WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier", "@id")}
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@dossier", dossier.Id),
            new SqlParameter("@indicatif", Indicatif(dossier.NumeroGestion)), new SqlParameter("@nom", (object?)nomEcrit ?? DBNull.Value),
            new SqlParameter("@id", idDemande));
        if (creeeIci) await CreationV2.CloreSessionAsync(geste, idDemande, "V", ct);
        else await CreationV2.LigneRapportAsync(geste, idDemande, "V", ct);
    }

    /// <summary>
    /// Les réponses du registre des bénéficiaires reçues pour une demande (rcs.DeclarationRbe) et rattachées à un dossier, comme la vue
    /// ViewRbeData que lit RIG v2 (BaseDeDonnées\RigDatabase\dbo\Views\ViewRbeData.sql, « WHERE idDsrcs is not null »).
    /// </summary>
    private static async Task<int> LignesRbeAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        return Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM rcs.DeclarationRbe WHERE IdDemande = @demande AND IdDossier IS NOT NULL",
            ct, new SqlParameter("@demande", idDemande)), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<DemandeReprise?> LireDemandeAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS, d.Etat AS DMND_ETAT_DEMANDE, s.NumeroGestion
            FROM rcs.DemandeLiee AS d
            LEFT JOIN rcs.Dossier AS s ON s.Id = d.IdDossier
            WHERE d.NumeroDemande = @numero
            """, ct, new SqlParameter("@numero", numero));
        if (!await r.ReadAsync(ct)) return null;
        var gestion = FormeLigne.Texte(r, "NumeroGestion");
        return new DemandeReprise(Convert.ToInt32(r["DMND_ID_DMND"]), FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), FormeLigne.Texte(r, "DMND_CODE_PROSS"),
            FormeLigne.Texte(r, "DMND_ETAT_DEMANDE"), gestion.Length > 0 ? gestion : null);
    }

    private static async Task<DossierReprise?> LireDossierAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT s.Id, s.NumeroGestion, s.TypeRcs, s.DateRadiation, e.Denomination
            FROM rcs.Dossier AS s
            LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            WHERE s.Genre = 'Rcs' AND s.NumeroGestion = @numero
            """, ct, new SqlParameter("@numero", numero));
        if (!await r.ReadAsync(ct)) return null;
        var denomination = FormeLigne.Texte(r, "Denomination");
        return new DossierReprise(Convert.ToInt32(r["Id"]), FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.Texte(r, "TypeRcs"),
            r["DateRadiation"] is DateTime radie ? radie : null, denomination.Length > 0 ? denomination : null);
    }
}
