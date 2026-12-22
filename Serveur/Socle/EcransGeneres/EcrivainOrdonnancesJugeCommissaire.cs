using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurInstanceJudiciaire;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Ordonnances du juge-commissaire » (PROC_ORDOJC, ecran NEUF de la V3, lot 3 du plan-2e5c5f29, 21/12/2026) : rendre EN SERIE les ordonnances du
/// juge-commissaire sur les contestations de creance, que RIG v2 rend une a une par une MJUD (PROC_MJUD, « Modifier les données d'une affaire »).
/// La liste : LecteurOrdonnancesJugeCommissaire.cs ; le descripteur : Pont/EcransGeneres/OrdonnancesJugeCommissaire.cs ; mode d'emploi des
/// ecrivains : EcrivainEcran.cs.
///
/// CONSTATS, ETABLIS AVANT LE CODE (RIG_DEV en lecture seule : sqlcmd -S SQL-DEV\DEV -d RIG_DEV -E -C, le 21/12/2026 ; RIG v2 :
/// D:\RigApplication\Source). « m » designe partout les MJUD validees depuis 2025 sur une instance JRJC :
///   SELECT ... FROM DEMANDE d JOIN DOSSIER_DEMANDE j ON j.DSSDM_ID_DMND = d.DMND_ID_DMND AND j.DSSDM_CODE_SEQUENCEUR = '2J'
///   JOIN INSTANCE i ON i.INSTN_ID_INSTN = TRY_CAST(j.DSSDM_VALEUR_SEQUENCEUR AS int) JOIN CODE_AFFAIRE ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
///   WHERE d.DMND_CODE_PROSS = 'MJUD' AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_CREATION >= '20250101' AND ca.R_CODEAFFAIR_TYPE_NUM_ROLE = 'JRJC'
///
/// (a) COMMENT NAIT UNE INSTANCE JRJC « A RENDRE ».
///   - 6 830 des 6 850 MJUD JRJC sont sur le code affaire KCC7 (« discussion créance devant JC », type d'instance JC, nature CEC, acte QRE,
///     evenement de creation 2CONCEC) ; les 20 autres : JCAUTRELSE 6, JCREV 5, JCRFO 5, JCRPGELSOM 4 (GROUP BY i.INSTN_CODE_AFFAIRE sur m).
///   - KCC7 est le code de la CONTESTATION que l'integration des creances cree (reglage ETCREA_CODE_AFFAIRE_CONTEST = KCC7 de PARAMETRAGE ;
///     IntegrationCreances.GenereCreances, PROC_INTEGCREANCE\INTCREA\1 Integration des Creances Transitoires\IntegrationCreances.cs:191-323 ; V3 :
///     ContestationsCreancesV2.cs) : l'instance porte sa creance transitoire (INSTN_ID_CRTRA : 6 313 sur 6 313), sa PC (2P sur 6 830 demandes),
///     le creancier en demandeur et le debiteur en defendeur, les evenements survenus 2CONCECDEB et 2CONCEC (convocations), et UN appel au
///     cabinet du juge-commissaire (6 076 sur 6 313 : un seul appel ; AUDNC_TYPE_AUD_CAB « CJ », code cabinet CJDIV). Aucune decision, aucun chef.
///   - Le DEFAUT DE REPONSE a la declaration (ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE = JCCREANR) nait AVEC sa decision a l'integration
///     (IntegrationCreances.cs:326-413, types JCCRENRRJT / JCCRENRRJP) : jamais a rendre. Les « défaut de réponse » des ordonnances ci-dessous
///     (OJC.DR) sont autre chose : le creancier qui ne repond pas a la contestation du mandataire (code chef 30J0).
///   - CE QUI LA MET « A RENDRE » : aucune decision. Instances KCC7 enrolees depuis 2025 : 4 868 avec decision, 341 sans (toutes avec un appel
///     passe) ; sans decision, 0 chef de demande ; avec decision, 4 864 exactement un chef (requete : GROUP BY EXISTS(DECISION_JUDICIAIRE de
///     l'instance), (SELECT COUNT(*) FROM CHEF_DEMANDE WHERE CHFDM_ID_INSTN = i.INSTN_ID_INSTN)). Aucun evenement futur ni « decision prevue »
///     ne marque l'attente : c'est l'ABSENCE de decision apres le cabinet. La MJUD se fait apres le cabinet (4 597), le jour meme (1 026) ou
///     avant (697 : comparaison DMND_DATE_CREATION / MIN(AUDNC_DATE) des appels).
///   - Les autres instances JRJC sans decision enrolees depuis 2025 (JCREV 35, JCVTEM 22, JCRFO 18...) ne recoivent presque jamais leur
///     ordonnance par MJUD (20 en tout) : hors de cette liste, elles restent a « Modifier une instance ».
///
/// (b) CE QU'UNE MJUD JRJC ECRIT (references : D2606900627 « CCI TMF GRENOBLE # LE GASTELIER », OJC.DR, et D2606900589 « URSSAF RHONE ALPES #
///     BENIOUB Mohamed », JCCREACCP, toutes deux de RIGAPP23/melanie.santos le 10/03/2026, dans une serie de 12 ; lues ligne a ligne) :
///   - UNE DECISION NEUVE : 6 320 des 6 830 MJUD KCC7 ont un dossier 2W (la decision), une seule chacune ; 28 seulement visent une decision deja
///     dans une demande plus ancienne. Type (GROUP BY DCJDC_TYPE_DECISION sur m) : OJC.DR 2 800, JCCREACCP 1 300, OJC.DR PR 990, JCCREACCD 553,
///     JCCREREJP 294, JCCREREJD 245, OJCI.PR 63, JCINCOMP 50, puis OJCP.DR 8, OJC.ACCPOS 7... ; SENS GENERAL vide (6 290 sur 6 313 : NULL) ;
///     JUGE et GREFFIER poses (6 313 sur 6 313 ; le juge = celui de l'audience du cabinet pour 5 907) ; DATE PREVUE posee ; categorie « I »,
///     ressort du type (1 premier, 2 dernier), avant dire droit, contradictoire et execution provisoire « 0 », etats de validite, redaction,
///     stabilite et diffusion « 0 », redigee greffe, piece numerisee du type (nature ORDJC, deposant JUGE), copies facturees 0 (6 290 sur 6 313),
///     numero source GUID. Ecrites par l'etape ETP_DECISION_JUDICIAIRE (Rig_Etape_Instance\INSTANCE\Saisie\ETP_DECISION_JUDICIAIRE\
///     OPE_PREP_DECISION.cs : type obligatoire, Designer :225 ; juge et greffier :452-464 ; type :807-883 ; compteur de copies :301-302) et le
///     constructeur de DecisionJudiciaire (RigMetier\JUDICIAIRE\DecisionJudiciaire.cs:305-322) -- en V3 EtapesInstanceV2, section 3.
///     LA DATE DE LA DECISION ET LA MINUTE NE SONT PAS DE LA MJUD : EJC_USE_ORDOSIGN = 1 (PARAMETRAGE de RIG_DEV) -> pour une instance « JC »
///     la signature n'est pas manuelle (MAJVisibiltyDates, OPE_PREP_DECISION.cs:985-988), le champ Date est cache et la minute n'est pas generee
///     (EJC_GenererNumeroMinute, :1401-1410) : la signature des ordonnances les pose ensuite (PROC_ORDOSIGN ; V3 EcrivainOrdonnancesASigner.cs) --
///     d'ou DCJDC_DATE = DCJDC_DATE_PREVUE sur 6 188 des 6 313 decisions et la minute JGJC des types qui en ont une (JCCREACCP « 2606900010 »).
///     De meme DCJDC_ID_DEPOSANT_GED (le juge, 5 335 fois) : aucune ligne de PROC_MJUD ne l'ecrit (seule OPE_PREP_DECISION.cs:771 et :856 le
///     vident). Le banc compare donc ce que la MJUD ecrit, la date, la minute et le deposant restant vides jusqu'a la signature.
///   - UN CHEF DE DEMANDE, le motif de l'ordonnance (ETP_CHEF_DEMANDE ; OPE_CHEF_DEMANDE.cs:94-109) : 4 864 des 4 868 instances KCC7 decidees
///     depuis 2025 en ont un seul, numero d'ordre 1, monnaie EUR (DEFAULT de RIG_DEV), sans texte (le modele du code est vide). Code selon le type
///     (GROUP BY type, STRING_AGG(CHFDM_CODE_CHEF) de l'instance) : OJC.DR -> 30J0 (2 673) ou 30J1 (115) ; OJC.DR PR -> 30J0 (849) ou 30J1 (133) ;
///     JCCREACC* -> DAC (1 166), DEF2 (285), DEB (275), DEF1 (88) ; JCCREREJ* -> ABD (240), DEF0 (174), DBLE (85), REJ (18) ; JCINCOMP -> INCPOURV ;
///     OJCI.PR -> INST. (La mesure du lot 2, 55,9 %, est une borne basse : son horloge ne date pas toutes les lignes.)
///   - L'EDITION DE LA DECISION, une par decision (DoGenererLesDemandesEditions, OPE_PREP_DECISION.cs:468-495 ; DecisionJudiciaire.
///     CreateDemandeEdition) : 3801_ORDO_JC1_DR « Ordo JC adm. creance défaut rep » (parametre ORDO_JC1_DR des types OJC.DR, OJC.DR PR : 3 785
///     editions) ou 3801_ORDO_JC1 « ordonnance JC 1 » (ORDO_JC1 des autres : 2 494) ; source DECI_JUDICIAIRE = le numero source de la decision,
///     libelle source = le type, destinataire ENTITE « Document interne » seul, FUSION_RIG, processus EDIT_DJ, un exemplaire, NON IMPRIMEE
///     (6 225 des 6 270 editions d'un juge qui signe « JC » en dematerialise : OPE_PREP_DECISION.cs:483-487). D'autres destinataires ? Aucun :
///     les avis aux parties partent a la signature (EcrivainOrdonnancesASigner, ses editions par destinataire). Toutes les editions de RIG_DEV
///     sont deja generees (phase E, parametres reecrits) : le banc compare les colonnes que la MJUD pose.
///   - LA DEMANDE MJUD VALIDEE (PROC_MJUD.cs:125-133 ; SauvegardeInstanceV2, en-tete) : nom des parties (« creancier # debiteur »), indicatif = le
///     role, numeros « role repertoire », l'affaire de l'instance, non facturee (2 facturees sur 6 850), dossiers 2J, 2P, puis 2W = la decision
///     (DICO_CHEMIN de RIG_DEV : DECISION_JUDICIAIRE -> 2W ; aucun litteral « 2W » dans la source .NET -- la V3 suit la base,
///     EtapesInstanceV2.EditionsAsync) ; 113 seulement portent en plus un 2V (un evenement), 5,1 % des MJUD JRJC selon le lot 2.
///   - L'INSTANCE : Instance.Sauve (SauvegardeInstanceV2.SauverAsync : date de mise a jour Infogreffe, numero source).
///   - RIEN D'AUTRE dans la serie : ni evenement (JCNOTIFCCD, date du 12/03 sur 495626, vient de la notification apres la signature), ni facture.
///
/// (c) CE QUI VARIE D'UNE ORDONNANCE A L'AUTRE DANS UNE SERIE -- les 120 series de 10 MJUD KCC7 et plus d'un agent un jour depuis 2025 (6 186 MJUD,
///     51 en moyenne ; COUNT(DISTINCT ...) par DMND_ID_UTLST et jour) :
///   - COMMUNS : la date prevue (une seule dans 101 series, 1,23 en moyenne), le juge (106, 1,15), le greffier (118, 1,02) -- la serie du
///     10/03/2026 de D2606900589 : juge 3071, greffier 31, date du 10/03/2026 pour les 12 ;
///   - VARIABLES : le TYPE (un seul type dans 3 series, 5,3 en moyenne) et donc son motif ; la PC (6,1 PC par serie, une seule dans 22), les
///     instances d'une PC se suivant ; l'audience (2,5 par serie).
///   - LE RESSORT suit le montant declare (GROUP BY type, DCJDC_RESSORT, CRTRA_TOTAL_DECLARE <= 5000) : chaque type « dernier ressort »
///     (OJC.DR, JCCREACCD, JCCREREJD) sur une creance de 5 000 EUR au plus, chaque type « premier ressort » sur une creance de plus (art. R. 721-6
///     du code de commerce) -- d'ou les groupes de la liste.
///
/// LE GESTE « Valider les ordonnances » (constats (b) et (c)) : le type, le motif (chef de demande), la date prevue, le juge-commissaire et le
/// greffier saisis une fois ; pour CHAQUE instance cochee, ce qu'une MJUD seule ecrit, par les ecrivains de la MJUD : EtapesInstanceV2 (la
/// decision, son chef, l'edition de la decision et le dossier 2W de la demande), SauvegardeInstanceV2 (Instance.Sauve, la demande MJUD validee).
/// CONTROLES, avant toute ecriture : le type obligatoire (OPE_PREP_DECISION.Designer.cs:225) ; puis par instance -- introuvable, hors de la
/// regle « a rendre » (LecteurOrdonnancesJugeCommissaire, en-tete : pas JRJC, pas de transitoire, deja une decision), verrouillee par une autre
/// demande (VerrouDemandeV2, PROC_MJUD.cs:126-133), et les controles des etapes (EtapesInstanceV2.PreparerAsync : type du code affaire, juge et
/// greffier actifs, date lisible, code chef du code affaire). Une instance refusee passe SEULE en rouge (IssueGeste.Ligne), les autres sont
/// rendues dans la meme transaction, comme le retour d'audience et les actes rejetes ; une saisie refusee sur TOUTES les instances est un champ
/// a corriger : il passe en rouge et rien n'est ecrit. « Ouvrir l'instance » : la fiche « Modifier une instance » de l'instance cochee
/// (PROC_MJUD, sur son groupe), pour un cas particulier -- rien n'est ecrit hors du journal des gestes.
/// NON REPRIS (nomme) : la date de la decision, la minute et le deposant GED, poses a la signature (voir (b)) ; la piece numerisee (OPE_SCAN) et
/// l'edition code-barre d'une ordonnance sans parametre d'edition (aucune des ordonnances mesurees : toutes ont ORDO_JC1 ou ORDO_JC1_DR) --
/// elles se font dans « Modifier une instance ».
/// </summary>
internal sealed class EcrivainOrdonnancesJugeCommissaire : IEcrivainEcran
{
    /// <summary>Le code de l'ecran (un ecran neuf, sans fiche V2 : les ordonnances que PROC_MJUD rend une a une).</summary>
    internal const string Code = "PROC_ORDOJC";

    /// <summary>Le nom de l'ecran au journal des gestes (le titre du descripteur).</summary>
    internal const string NomEcran = "Ordonnances du juge-commissaire";

    public string Procedure => Code;
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur, au mot pres.</summary>
    internal const string Valider = "Valider les ordonnances", OuvrirInstance = "Ouvrir l'instance";

    /// <summary>Les saisies de l'action (les Parametres du descripteur), au mot pres.</summary>
    internal const string ChampType = "Type d'ordonnance", ChampMotif = "Motif de l'ordonnance", ChampDatePrevue = "Date prévue",
                          ChampJuge = "Juge-commissaire", ChampGreffier = "Greffier";

    /// <summary>Le processus de la demande ecrite : la MJUD (constat (b)).</summary>
    private const string CodeProcessus = "MJUD";

    /// <summary>Chaque saisie de l'action, le champ de l'etape de la MJUD qu'elle remplit (EtapesInstanceV2).</summary>
    private static readonly (string Saisie, string Section, string Champ)[] Etapes =
    [
        (ChampType, EtapesInstanceV2.SectionDecision, EtapesInstanceV2.ChampTypeDecision),
        (ChampDatePrevue, EtapesInstanceV2.SectionDecision, EtapesInstanceV2.ChampDatePrevue),
        (ChampJuge, EtapesInstanceV2.SectionDecision, EtapesInstanceV2.ChampJuge),
        (ChampGreffier, EtapesInstanceV2.SectionDecision, EtapesInstanceV2.ChampGreffier),
        (ChampMotif, EtapesInstanceV2.SectionChef, EtapesInstanceV2.ChampCodeChef),
    ];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (geste.Demande.Nom == OuvrirInstance) return await OuvrirAsync(geste, ids, ct);
        if (geste.Demande.Nom != Valider) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune instance cochée : aucune ordonnance n'est rendue.");

        // 1. Les saisies de la serie, vers les champs des etapes de la MJUD. Le type est obligatoire (OPE_PREP_DECISION.Designer.cs:225).
        string Saisi(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";
        if (Saisi(ChampType).Length == 0) return IssueGeste.Refuser(new ChampEnErreur(ChampType, CreationV2.Obligatoire(ChampType)));
        var saisies = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (saisie, section, champ) in Etapes.Where(e => Saisi(e.Saisie).Length > 0))
        {
            if (!saisies.TryGetValue(section, out var champs)) saisies[section] = champs = new(StringComparer.Ordinal);
            champs[champ] = Saisi(saisie);
        }
        var saisieDe = Etapes.ToDictionary(e => GesteEcran.Cle(e.Section, e.Champ), e => e.Saisie, StringComparer.Ordinal);

        // 2. Chaque instance, controlee AVANT toute ecriture : la regle « a rendre », le verrou, les controles des etapes.
        var retenues = new List<(InstanceLue Instance, EtapesInstanceV2.Cible Cible, EtapesInstanceV2.Plan Plan)>();
        var refus = new List<ChampEnErreur>();
        var controlees = 0;
        var fautesParSaisie = new Dictionary<string, (int Fois, string Message)>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                || await LireInstanceAsync(geste.Base, geste.Transaction, n, ct) is not { } i)
            {
                refus.Add(IssueGeste.Ligne(id, $"Instance introuvable dans la base du greffe ({id})."));
                continue;
            }
            if (await HorsDeLaRegleAsync(geste, i, ct) is { } pourquoi)
            {
                refus.Add(IssueGeste.Ligne(id, $"Instance {i.Role} : {pourquoi}"));
                continue;
            }
            if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Instance", VerrouDemandeV2.SequenceurInstance, id, ct) is { } verrou)
            {
                refus.Add(IssueGeste.Ligne(id, verrou));
                continue;
            }
            var cible = new EtapesInstanceV2.Cible(n, i.Role, i.TypeInstance, i.CodeAffaireBrut, Xaff: false);
            var erreurs = new List<ChampEnErreur>();
            var plan = await EtapesInstanceV2.PreparerAsync(geste, cible, saisies, erreurs, ct);
            controlees++;
            if (erreurs.Count == 0) { retenues.Add((i, cible, plan)); continue; }
            foreach (var e in erreurs.Where(e => saisieDe.ContainsKey(e.Champ)))
            {
                var deja = fautesParSaisie.GetValueOrDefault(saisieDe[e.Champ]);
                fautesParSaisie[saisieDe[e.Champ]] = (deja.Fois + 1, e.Message);
            }
            refus.Add(IssueGeste.Ligne(id, $"Instance {i.Role} : {string.Join(" ; ", erreurs.Select(e => e.Message.TrimEnd('.')))}."));
        }
        // Une saisie refusee sur TOUTES les instances controlees : le champ est a corriger, en rouge ; rien n'est ecrit.
        var communes = fautesParSaisie.Where(f => f.Value.Fois == controlees && controlees > 0)
            .Select(f => new ChampEnErreur(f.Key, f.Value.Message)).ToArray();
        if (communes.Length > 0) return IssueGeste.Refuser(communes);
        if (retenues.Count == 0) return IssueGeste.Refuser([.. refus]);

        // 3. Pour chaque instance retenue, ce qu'une MJUD seule ecrit (EcrivainInstanceJudiciaire.JouerAsync, dans le meme ordre) : les etapes
        //    (la decision, son chef), Instance.Sauve, la demande MJUD validee, puis l'edition de la decision et son dossier 2W sur la demande.
        var traces = new List<TraceGeste>();
        var parInstance = new List<string>();
        foreach (var (i, cible, plan) in retenues)
        {
            var ecrits = await EtapesInstanceV2.EcrireAsync(geste, cible, plan, ct);
            var sauvegarde = await SauvegardeInstanceV2.SauverAsync(geste, cible.Id, [], [], ct);
            var (demande, refusDemande) = await SauvegardeInstanceV2.DemandeInstanceAsync(geste, CodeProcessus, cible.Id, numerosAvecProcedure: false,
                SauvegardeInstanceV2.NomDemande.Parties, ct); // MJUD : le nom des parties (ETP_INFO_DEMANDE.cs:42, :61)
            if (demande is null) return IssueGeste.Refuser(refusDemande!); // la numerotation : le socle annule toute la serie
            var editions = await EtapesInstanceV2.EditionsAsync(geste, ecrits, demande.Id, demande.Numero, ct);
            traces.AddRange(ecrits.Traces);
            traces.Add(new("demande", $"la demande {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Numero = demande.Numero, Processus = CodeProcessus, Etat = "V", Instance = i.Role }));
            var precisions = new List<string> { $"demande {demande.Numero} validée" };
            precisions.AddRange(editions);
            if (sauvegarde.NomCourantRefait is { } nom) precisions.Add($"nom courant refait des parties : « {nom} »");
            parInstance.Add($"{i.Role} ({string.Join(", ", precisions)})");
        }
        var type = saisies[EtapesInstanceV2.SectionDecision][EtapesInstanceV2.ChampTypeDecision].Split(" · ", 2)[0].Trim();
        var motif = saisies.TryGetValue(EtapesInstanceV2.SectionChef, out var chef) ? $", motif {chef[EtapesInstanceV2.ChampCodeChef].Split(" · ", 2)[0].Trim()}" : "";
        var rendues = retenues.Count;
        var message = $"{rendues} ordonnance{(rendues > 1 ? "s" : "")} {type}{motif} rendue{(rendues > 1 ? "s" : "")} dans la base du greffe : " +
                      $"{string.Join(" ; ", parInstance)}.";
        if (refus.Count > 0)
            message += refus.Count > 1 ? $" {refus.Count} instances refusées en rouge : rien n'est écrit pour elles." : " 1 instance refusée en rouge : rien n'est écrit pour elle.";
        return new IssueGeste.Fait(message, [.. traces], [.. retenues.Select(r => r.Cible.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. refus] };
    }

    /// <summary>
    /// Pourquoi l'instance n'est pas une ordonnance a rendre ici (la regle de LecteurOrdonnancesJugeCommissaire, constat (a)), relue dans la
    /// transaction ; null : elle l'est.
    /// </summary>
    private static async Task<string?> HorsDeLaRegleAsync(GesteEnCours geste, InstanceLue i, CancellationToken ct)
    {
        if (i.TypeRole != "JRJC")
            return $"ce n'est pas une instance du juge-commissaire (type de rôle {i.TypeRole}) : elle se corrige dans « Modifier une instance ».";
        if (await RelancesRsurv.Scalaire(geste, "SELECT INSTN_ID_CRTRA FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", i.Id))
            is null or DBNull)
            return "ce n'est pas une contestation de créance née de l'intégration des créances : son ordonnance se rend dans « Modifier une instance ».";
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) DCJDC_TYPE_DECISION, DCJDC_DATE_PREVUE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i ORDER BY DCJDC_NUM_ORDRE, DCJDC_ID_DCJDC
            """, ct, new SqlParameter("@i", i.Id));
        if (!await r.ReadAsync(ct)) return null;
        var prevue = FormeLigne.DateDe(r, "DCJDC_DATE_PREVUE");
        return $"elle a déjà sa décision ({FormeLigne.Texte(r, "DCJDC_TYPE_DECISION")}{(prevue is null ? "" : $" prévue le {FormeLigne.Date(prevue)}")}) : " +
               "son ordonnance est rendue ; un cas particulier se reprend dans « Modifier une instance ».";
    }

    /// <summary>« Ouvrir l'instance » : sa fiche « Modifier une instance » (PROC_MJUD, sur le groupe de son type de role), comme le fait la PC
    /// pour une instance liee (EcrivainProceduresCollectives) ; rien n'est ecrit hors du journal des gestes.</summary>
    private static async Task<IssueGeste> OuvrirAsync(GesteEnCours geste, string[] ids, CancellationToken ct)
    {
        if (ids.Length != 1) return IssueGeste.Refuser("« Ouvrir l'instance » ouvre une instance à la fois : cochez-en une seule.");
        var id = ids[0];
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            || await LireInstanceAsync(geste.Base, geste.Transaction, n, ct) is not { } i)
            return IssueGeste.Refuser(IssueGeste.Ligne(id, $"Instance introuvable dans la base du greffe ({id})."));
        var nom = i.NomCourant.Length > 0 ? i.NomCourant : $"Instance n° {i.Role}";
        return IssueGeste.OuvrirEcran($"Instance {i.Role} ({nom}) ouverte dans l'onglet « Modifier une instance » : sa décision, son chef de demande, " +
                                      "ses parties, ses appels et ses événements s'y modifient.", [id],
            new OuvertureEcran("PROC_MJUD", GroupeDe(i.TypeRole), id, nom),
            new TraceGeste("affaire", $"l'instance {i.Role}", id, "a ouvert", null,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Écran ouvert"] = "Modifier une instance", ["Instance"] = i.Role }));
    }
}
