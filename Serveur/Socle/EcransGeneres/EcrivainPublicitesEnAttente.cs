using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Publicités en attente » (PROC_EPENATTENTE) : « Traiter les publicités » cochees. La liste : LecteurPublicitesEnAttente.cs. Mode d'emploi :
/// EcrivainEcran.cs. Lot 2 du plan-72560f4a (« Finir la V3 pour couper la base V2 »), 19/12/2026.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) : RIG\DLL\Processus\PROC_RETAUD\Operation\OPE_LIST_EVE_PRO_EN_ATTENTE.cs (le moteur du processus :
/// DoVerifier :1129-1186, DoPreparationObjetsBeforeOperation :1110-1123, DoGenererLesEditions :1196-1243, DoSauver :1246-1249, ValidationSauver
/// :1250-1256) et Outils\DLL\RigMetier\JUDICIAIRE\EvenementProcedureEnAttente.cs (Traiter :513-583, SauverApresTraitement :590-674,
/// CreateDemandeEdition :676-718) ; le processus : PROC_RETAUD\PROC_EPENATTENTE (code EPENATTENTE, sans facture ni affaire :
/// PROC_EPENATTENTE.Designer.cs:42-46 -- les articles des evenements ne sont donc jamais factures).
///
/// CONTROLES, sur chaque ligne cochee, avant toute ecriture (la ligne en rouge, IssueGeste.Ligne ; les autres sont traitees, comme RIG v2
/// decoche les instances bloquees et traite les autres, LockInstancesAndPC :1041-1108 -- toutes refusees : rien n'est ecrit) :
///   1. une publicite de la base, NON TRAITEE (la liste ne montre que EVNPA_DATE_TRAITEMENT is NULL, :444), sur une instance qui a une PC (la
///      requete joint PROCEDURE_COLLECTIVE, :441) ;
///   2. ni l'instance (2J) ni sa PC (2P) tenues par une autre demande (Instance.CreateAndLockDemandeWithPC, :1054 ; VerrouDemandeV2) ;
///   3. une publicite a creer (evenements pas encore crees) : l'appel du prononce a une audience datee (sinon Traiter ne cree rien, :516-523 ;
///      RIG v2 fait choisir le prononce, colRechercherPrononce :854-887, non repris) ; le code de l'evenement est dans la base ; la mention
///      d'office et l'annonce BODACC se preparent (MentionsOfficeV2.PreparerAsync, DepotsPcV2.AnnonceAsync : leurs controles de RIG v2).
///
/// CE QUI S'ECRIT (une demande EPENATTENTE par instance cochee, validee : CreateAndLockDemandeWithPC puis Cloturer(Validee), :1054-1060,
/// :1252-1254 -- indicatif = le role, numeros = « role repertoire », dossiers 2J et 2P : SauvegardeInstanceV2.DemandeInstanceAsync), puis par
/// publicite :
///   - SI SES EVENEMENTS NE SONT PAS CREES (Traiter, :513-575) : l'evenement SURVENU du code sur l'instance, date = l'audience du prononce, avec son
///     evenement futur lie (Instance.AddEvenementProcedureSurvenu : EvenementsProcedureV2.SurvenuAsync) ; le meme code SURVENU sur la PC, avec son
///     futur seulement si EVNPA_EP_FUTUR_PC_A_CREER (:540-546 : DepotsPcV2.EcrireSurvenuAsync), sa date PACT (EVNPA_DATE_PACT) et son lien a
///     l'evenement de l'instance (EVNPR_NUMERO_SOURCE_EP_LIE, :549-551) ; LA MENTION D'OFFICE : le texte narratif = EVNPA_TEXTE_MOF (:553-555), la
///     mention EDI_MOF, l'envoi Banque de France EDI_BDF ou l'edition PRCS_MSUP que le code commande (SauverApresTraitement :596-672 :
///     MentionsOfficeV2) ; L'ANNONCE BODACC si EVNPA_TEXTE_BODACC (:557-565) : texte = celui de la publicite, envoyee a la date de l'evenement,
///     type du code, tarif, etat et flux XML (MiseAJourBodacc et PreparerSauvegardeBodacc, :328-489 : DepotsPcV2.EcrireAnnonceEvenementAsync) ;
///     LA PUBLICITE JAL si EVNPA_NOM_JAL (:567-578) : numero d'ordre suivant, destinataire = le journal, envoi a la date de l'evenement, type de
///     publicite du code et ses drapeaux exterieurs, etat « 1 » (MiseAJourPublicite, :491-506) ; puis EVNPA_ID_EVNPR_INST et _PC (:616-628) ;
///   - LA PUBLICITE TRAITEE (Traiter, :577-581) : EVNPA_DATE_TRAITEMENT = maintenant, EVNPA_ID_UTLST_TRAITEMENT = l'agent (son identifiant V2) ;
///   - SES EDITIONS (CreateDemandeEdition, :676-718), sur la demande de l'instance : celles de l'evenement de l'instance (EditionsEvenement.
///     CreerAsync), puis celles de l'evenement de la PC (EditionsEvenement.CreerPcAsync), ses publicites JAL (PJAL) non imprimees (:691). Une
///     publicite dont les evenements etaient deja crees ne cree rien, mais ses editions sont posees (EpInstance et EpProcColl lus par leur id).
///   - L'IMPRESSION LEGALE DE SA DECISION (colonne « Impleg », :1458-1545 ; lot 4 du plan-e9308773, conv-2904, 20/12/2026) : la decision de la
///     publicite (GetDJForEveProEnAttente, :929-949 : celle de l'instance aux memes appels du delibere ET du prononce, sinon a l'un des deux, la
///     premiere) ; « Révisé à rendre » (3) : impression legale cochee d'office, « Rendu avant signature » (4) : sur demande, tout autre etat ou
///     aucune decision : jamais (_CheckImplegForDJ, :1491-1500 ; UpdateRow, :966-995). La case de chaque ligne de RIG v2 est ici la saisie de
///     l'action « Impression légale » (<see cref="ImpressionLegale"/>) : vide ou « Selon l'état de la décision » = les cases d'office de RIG v2 ;
///     « Aussi les décisions rendues avant signature » coche aussi les « sur demande » ; « Aucune » les decoche toutes. Pour chaque decision retenue,
///     ce que fait RIG v2 : LA MINUTE (TraiterImpression(ImpressionLegaleEnMasse) -> DocumentREDA._TraiterImpressionLégale, le meme code que
///     l'ecran « Impression légale » : Editions\MinutesAudience.DemandeMinuteAsync, gardee et imprimee selon les memes reglages), posee sur la
///     demande de l'instance, que « Visualiser » fait assembler par le Word du poste ; puis _ValidationSauverImpleg : l'expertise liee numerotee
///     JMEXP (son numero ajoute aux numeros de la demande de l'instance, :1525-1531) et la decision « Révisé à rendre » passee « Rendu avant
///     signature » (EcrivainImpressionLegale.RendreAvantSignatureAsync). Mesure (banc tests\EditionsCheck\Minutes.cs) : les minutes de RIG_DEV
///     posees par cet ecran pour l'audience du 24/03/2026 (dont 4431442) sont egales sur 14 colonnes a celles de la V3.
/// TRACE : famille « affaire », « a modifie », une par publicite ; la demande de chaque instance ; une par impression legale.
///
/// NON REPRIS (nommes ; le message du geste le dit quand il s'applique) : de l'impression legale (minute, lettres, grosses, copies et expeditions :
/// EditionsLegalesV2, lot 21 du plan-9ec7f16d), la minute a pieces numerisees (REDA_NUMERISATION :
/// la decision sans index VidiGED en rouge, :651-664, non reprise) et la creation d'une mesure absente (AddMesure) ; le choix de l'impression
/// legale ligne par ligne (une saisie de l'action pour les lignes cochees) ;
/// la modification a l'ecran du code, de la date PACT, des textes et du journal d'une ligne (:767-905 : la V3 traite les valeurs preparees au
/// retour d'audience) ; le choix de l'audience du prononce (:854-887) ; le controle de la decision numerisee absente de la GED (DoVerifier
/// :1131-1141, un avertissement) ; l'edition PRCS_MSUP d'une publicite dont les evenements etaient deja crees (:692-715). NUANCE : sans texte de
/// mention d'office prepare, RIG v2 ne pose aucun texte narratif ; la V3 pose le texte calcule du masque du code (MentionsOfficeV2, comme un depot).
/// </summary>
internal sealed class EcrivainPublicitesEnAttente : IEcrivainEcran
{
    public string Procedure => "PROC_EPENATTENTE";

    public string Ecran => "Publicités en attente";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste du descripteur (Pont/EcransGeneres/Surveiller.cs), au mot pres.</summary>
    internal const string Traiter = "Traiter les publicités";

    /// <summary>Le code du processus (PROC_EPENATTENTE.Designer.cs:42), celui de ses demandes.</summary>
    internal const string CodeProcessus = "EPENATTENTE";

    /// <summary>La saisie de l'action qui tient la colonne « Impleg » de RIG v2 (Pont/EcransGeneres/Surveiller.cs), et ses valeurs.</summary>
    internal const string ImpressionLegale = "Impression légale";
    internal const string SelonDecision = "Selon l'état de la décision";
    internal const string AussiRendues = "Aussi les décisions rendues avant signature";
    internal const string Aucune = "Aucune";

    /// <summary>Une publicite cochee, lue dans la transaction.</summary>
    private sealed record Publicite(int Id, int IdInstance, string Role, int IdPc, string NumPc, string Code, DateTime? DateEp, DateTime? DatePact,
                                    string? TexteMof, string? TexteBodacc, string? NomJal, bool FuturPc, int? IdEveInstance, int? IdEvePc)
    {
        public bool Creee => IdEveInstance is not null || IdEvePc is not null;
        public string Cle => Id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Ce qu'une publicite a creer prepare avant toute ecriture.</summary>
    private sealed record Preparee(DepotsPcV2.CodeAvecDepot CodePc, DepotsPcV2.Pc Pc, MentionsOfficeV2.PcMof? PcMof, MentionsOfficeV2.Prevue? Mof,
                                   DepotsPcV2.AnnoncePc? Annonce, (string Type, bool GreffeExterieur, bool PubliciteExterieure)? Jal);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Traiter)
            return IssueGeste.Refuser($"« {geste.Demande.Nom} » n'est pas un geste de cet écran : seul « {Traiter} » s'enregistre.");
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Cochez au moins une publicité en attente.");
        var choixImpleg = geste.Demande.Valeurs.GetValueOrDefault(ImpressionLegale)?.Trim() is { Length: > 0 } c ? c : SelonDecision;
        if (choixImpleg is not (SelonDecision or AussiRendues or Aucune))
        {
            var motifChoix = $"« {choixImpleg} » n'est pas un choix d'impression légale : « {SelonDecision} », « {AussiRendues} » ou « {Aucune} ».";
            return IssueGeste.Refuser(motifChoix, [new ChampEnErreur(ImpressionLegale, motifChoix)]);
        }

        // 1. Les publicites cochees, et ce qui les ecarte (voir l'en-tete, CONTROLES).
        var refus = new List<ChampEnErreur>();
        var publicites = new List<Publicite>();
        foreach (var id in geste.Demande.Ids.Distinct())
        {
            if (!int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idLu) || await LireAsync(geste, idLu, ct) is not { } p)
            {
                refus.Add(IssueGeste.Ligne(id, $"La publicité « {id} » n'est pas dans la base du greffe."));
                continue;
            }
            if (p.Traitee is { } le)
            {
                refus.Add(IssueGeste.Ligne(id, $"La publicité du rôle {p.Publicite?.Role} est déjà traitée (le {FormeLigne.Date(le)})."));
                continue;
            }
            if (p.Publicite is not { } pub)
            {
                refus.Add(IssueGeste.Ligne(id, "Cette publicité n'est pas rattachée à une procédure collective : RIG v2 ne la liste pas."));
                continue;
            }
            publicites.Add(pub);
        }

        // 2. Les verrous des instances et de leurs PC (CreateAndLockDemandeWithPC).
        var bloquees = new HashSet<int>();
        foreach (var g in publicites.GroupBy(p => p.IdInstance))
        {
            var motif = await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Instance", VerrouDemandeV2.SequenceurInstance,
                            g.Key.ToString(CultureInfo.InvariantCulture), ct)
                        ?? await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Procédure collective", DepotsPcV2.SequenceurPc,
                            g.First().IdPc.ToString(CultureInfo.InvariantCulture), ct);
            if (motif is null) continue;
            bloquees.Add(g.Key);
            refus.AddRange(g.Select(p => IssueGeste.Ligne(p.Cle, $"L'instance {p.Role} est bloquée par un autre utilisateur : {motif}")));
        }
        publicites.RemoveAll(p => bloquees.Contains(p.IdInstance));

        // 3. Ce que chaque publicite a creer preparera, controle AVANT la premiere ecriture.
        var preparees = new Dictionary<int, Preparee>();
        foreach (var p in publicites.Where(p => !p.Creee).ToList())
        {
            var (prep, motif) = await PreparerAsync(geste, p, ct);
            if (prep is null)
            {
                refus.Add(IssueGeste.Ligne(p.Cle, motif!));
                publicites.Remove(p);
            }
            else preparees[p.Id] = prep;
        }
        if (publicites.Count == 0)
            return IssueGeste.Refuser(refus.Count == 1 ? refus[0].Message : "Aucune publicité cochée ne peut être traitée : rien n'est enregistré.", refus);

        // 4. La demande EPENATTENTE de chaque instance (la premiere ecriture), validee.
        var traces = new List<TraceGeste>();
        var demandes = new Dictionary<int, SauvegardeInstanceV2.DemandeValidee>();
        foreach (var p in publicites.Where(p => !demandes.ContainsKey(p.IdInstance)))
        {
            var (demande, refusDemande) = await SauvegardeInstanceV2.DemandeInstanceAsync(geste, CodeProcessus, p.IdInstance, numerosAvecProcedure: false,
                SauvegardeInstanceV2.NomDemande.NomCourant, ct);
            if (demande is null) return IssueGeste.Refuser(refusDemande!);
            demandes[p.IdInstance] = demande;
            traces.Add(new TraceGeste("affaire", $"la demande {demande.Numero} du rôle {p.Role}", demande.Id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Demande = demande.Numero, Processus = CodeProcessus }));
        }

        // 5. Chaque publicite : ses evenements (s'ils sont a creer), son traitement, ses editions.
        var idAgent = await IdV2Async(geste, ct);
        var editions = 0;
        var nonRepris = new List<string>();
        var comptes = new List<string>();
        var impressions = new List<string>();
        var legales = new EditionsLegalesV2.Bilan(0, 0, 0);
        foreach (var p in publicites)
        {
            var demande = demandes[p.IdInstance];
            var (idInst, idPc, ecrit) = p.Creee ? (p.IdEveInstance, p.IdEvePc, "événements déjà créés")
                                               : await CreerEvenementsAsync(geste, p, preparees[p.Id], demande.Id, ct);
            await geste.EcrireAsync("""
                UPDATE v2.EVENEMENT_PROCEDURE_EN_ATTENTE SET EVNPA_ID_EVNPR_INST = @inst, EVNPA_ID_EVNPR_PC = @pc, EVNPA_DATE_TRAITEMENT = @le,
                       EVNPA_ID_UTLST_TRAITEMENT = @agent
                WHERE EVNPA_ID_EVNPA = @id
                """, ct, new SqlParameter("@inst", (object?)idInst ?? DBNull.Value), new SqlParameter("@pc", (object?)idPc ?? DBNull.Value),
                new SqlParameter("@le", geste.Maintenant), new SqlParameter("@agent", (object?)idAgent ?? DBNull.Value), new SqlParameter("@id", p.Id));

            // Les editions (CreateDemandeEdition, :676-718) : l'evenement de l'instance, puis celui de la PC, ses PJAL non imprimees.
            var posees = new List<string>();
            // Le dossier 2V : l'evenement de la PC (comme 7029612, 7029569, 7029556, 7029549 et 7029538 de RIG_DEV), sinon celui de l'instance.
            if ((idPc ?? idInst) is { } evenementLie)
                await DossierAsync(geste, demande.Id, EcransMain.EcritureCloture.SequenceurEvenement, evenementLie, ct);
            if (idInst is { } ei)
            {
                // Avec le code-barre de sa piece numerisee (RIG_DEV, 4431441 « Code barre : 4PPO du 24/03/2026 », premiere edition de 7029612).
                var piece = await RelancesRsurv.Scalaire(geste, "SELECT EVNPR_AVEC_PIECE_NUMERISE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @e", ct,
                                                         new SqlParameter("@e", ei)) is true;
                var bilan = await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, ei, ct, codeBarre: piece);
                posees.AddRange(bilan.Editions);
                // Une maquette mal parametree que RIG v2 refuse aussi (PJAL_GEN posee sur l'instance) n'est pas un manque de la V3.
                nonRepris.AddRange(bilan.NonRepris.Where(n => !n.Contains("RIG v2 la refuse aussi", StringComparison.Ordinal)));
            }
            if (idPc is { } ep)
            {
                var pc = new DepotsPcV2.Pc(p.IdPc, p.NumPc, "", false);
                var bilan = await EditionsEvenement.CreerPcAsync(geste, demande.Id, demande.Numero, p.IdPc, prevention: false,
                    await DepotsPcV2.ContexteAsync(geste, pc, ct), ep, ct);
                posees.AddRange(bilan.Editions);
                nonRepris.AddRange(bilan.NonRepris);
                if ((await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct)) is var colEd && colEd.Contains("DMNED_TYPE_DOCUMENT") && colEd.Contains("DMNED_IMPRESSION"))
                    await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_IMPRESSION = 0 WHERE DMNED_ID_DMND = @d AND DMNED_TYPE_DOCUMENT = 'PJAL'", ct,
                        new SqlParameter("@d", demande.Id));
            }
            editions += posees.Count;
            traces.Add(new TraceGeste("affaire", $"la publicité en attente {p.Code} du rôle {p.Role}", p.Cle, "a modifie",
                new { Traitee = (string?)null, EvenementInstance = p.IdEveInstance, EvenementPc = p.IdEvePc },
                new { Traitee = geste.Maintenant.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), EvenementInstance = idInst, EvenementPc = idPc,
                      Demande = demande.Numero, Editions = posees }));
            comptes.Add($"{p.Role} ({ecrit})");

            // 6. L'impression legale de sa decision (colonne « Impleg », voir l'en-tete).
            var (decision, etat) = await DecisionDeLaPubliciteAsync(geste, p.Id, ct);
            var cochee = choixImpleg != Aucune && (etat == "3" || (etat == "4" && choixImpleg == AussiRendues));
            if (!cochee || decision is null || await EcrivainImpressionLegale.DecisionAsync(geste, decision.Value, ct) is not { } dj) continue;
            var poseesLegales = await EditionsLegalesV2.PoserAsync(geste, demande.Id, demande.Numero, dj.Id, avecEvenements: true, ct);
            legales += poseesLegales;
            var (numero, expertise, refusExpertise) = await EcrivainImpressionLegale.RendreAvantSignatureAsync(geste, dj, ct);
            if (refusExpertise is not null) return refusExpertise;
            if (expertise is not null)
                await geste.EcrireAsync("""
                    UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = LTRIM(CONCAT(DMND_LES_NUMEROS, ' ', @num))
                    WHERE DMND_ID_DMND = @d AND CHARINDEX(@num, ISNULL(DMND_LES_NUMEROS, '')) = 0
                    """, ct, new SqlParameter("@num", numero), new SqlParameter("@d", demande.Id));
            impressions.Add(expertise is null ? p.Role : $"{p.Role} (expertise {numero})");
            traces.Add(new TraceGeste("affaire", $"l'impression légale de la décision du rôle {dj.Role}", EditionsV2.Texte(dj.Id), "a modifie",
                new { EtatRedaction = LecteurImpressionLegale.LibelleEtat(dj.Etat, ""), Expertise = dj.NumeroMesure },
                new { EtatRedaction = LecteurImpressionLegale.LibelleEtat("4", ""), Expertise = numero, Editions = poseesLegales.Posees }));
        }

        var n = publicites.Count;
        var message = $"{n} publicité{(n > 1 ? "s" : "")} traitée{(n > 1 ? "s" : "")} : {string.Join(", ", comptes)}"
                      + (editions == 0 ? " ; aucune édition" : editions == 1 ? " ; 1 édition placée dans la file des éditions" : $" ; {editions} éditions placées dans la file des éditions")
                      + (nonRepris.Count == 0 ? "" : " ; éditions non reprises par la V3 : " + string.Join(" ; ", nonRepris.Distinct()))
                      + (refus.Count == 0 ? "" : $" ; {refus.Count} ligne{(refus.Count > 1 ? "s" : "")} non traitée{(refus.Count > 1 ? "s" : "")} (en rouge)")
                      + (impressions.Count == 0 ? " ; aucune impression légale"
                         : $" ; impression légale de {string.Join(", ", impressions)} : {legales.Phrase}"
                           + " (aucune imprimante n'est appelée : « Visualiser » fait assembler chacune par le Word du poste)")
                      + ".";
        // Le tableau des editions apres la validation (DoGenererLesEditions : ParametreEdition.ListeDemandesEdition), celles des demandes des
        // instances : une minute y porte « Visualiser » (MaquettesV3).
        return new IssueGeste.Fait(message, [.. traces], [.. publicites.Select(p => p.Cle)])
        {
            Erreurs = [.. refus],
            Editions = await EditionsV2.DuGesteAsync(geste, [.. demandes.Values.Select(d => d.Id)], ct),
        };
    }

    /// <summary>La decision de la publicite <paramref name="id"/> et son etat de redaction (GetDJForEveProEnAttente, :929-949) : celle de
    /// l'instance de la publicite aux memes appels du delibere ET du prononce, sinon a l'un des deux, la premiere ; aucune si la publicite n'a pas
    /// ses deux appels.</summary>
    private static async Task<(int? Id, string Etat)> DecisionDeLaPubliciteAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) dj.DCJDC_ID_DCJDC, dj.DCJDC_ETAT_REDACTION
            FROM v2.EVENEMENT_PROCEDURE_EN_ATTENTE AS p
            JOIN pcol.AppelAffaire AS ad ON ad.Id = p.EVNPA_ID_APPAF_DELIBERER
            JOIN v2.DECISION_JUDICIAIRE AS dj ON dj.DCJDC_ID_INSTN = ad.IdInstance
                 AND (dj.DCJDC_ID_APPAF_DELIBERER = p.EVNPA_ID_APPAF_DELIBERER OR dj.DCJDC_ID_APPAF_PRONONCER = p.EVNPA_ID_APPAF_PRONONCER)
            WHERE p.EVNPA_ID_EVNPA = @id AND p.EVNPA_ID_APPAF_PRONONCER IS NOT NULL
            ORDER BY CASE WHEN dj.DCJDC_ID_APPAF_DELIBERER = p.EVNPA_ID_APPAF_DELIBERER AND dj.DCJDC_ID_APPAF_PRONONCER = p.EVNPA_ID_APPAF_PRONONCER THEN 0 ELSE 1 END,
                     dj.DCJDC_ID_DCJDC
            """, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? (Convert.ToInt32(r["DCJDC_ID_DCJDC"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION").Trim()) : (null, "");
    }

    /// <summary>La publicite <paramref name="id"/> : null si la base ne la porte pas ; sa date de traitement si elle l'est deja ; Publicite null si
    /// son instance n'a pas de PC.</summary>
    private static async Task<(Publicite? Publicite, DateTime? Traitee)?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT p.EVNPA_ID_EVNPA, p.EVNPA_CODE_EVE_PRO, p.EVNPA_TEXTE_MOF, p.EVNPA_TEXTE_BODACC, p.EVNPA_NOM_JAL, p.EVNPA_DATE_TRAITEMENT,
                   p.EVNPA_EP_FUTUR_PC_A_CREER, p.EVNPA_DATE_PACT, p.EVNPA_ID_EVNPR_INST, p.EVNPA_ID_EVNPR_PC,
                   i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, pc.PRCLL_ID_PRCLL, pc.PRCLL_NUM_PC, ap.DateAudience AS DateEp
            FROM v2.EVENEMENT_PROCEDURE_EN_ATTENTE AS p WITH (UPDLOCK)
            JOIN pcol.AppelAffaire AS ad ON ad.Id = p.EVNPA_ID_APPAF_DELIBERER
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = ad.IdInstance
            LEFT JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
            LEFT JOIN pcol.AppelAffaire AS apr ON apr.Id = p.EVNPA_ID_APPAF_PRONONCER
            LEFT JOIN pcol.Audience AS ap ON ap.Id = apr.IdAudience
            WHERE p.EVNPA_ID_EVNPA = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string? Texte(string c) => r[c] is string s && s.Trim().Length > 0 ? s : null;
        int? Id(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
        var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
        var traitee = FormeLigne.DateDe(r, "EVNPA_DATE_TRAITEMENT");
        if (Id("PRCLL_ID_PRCLL") is not { } idPc)
            return (traitee is null ? null : new Publicite(id, 0, role, 0, "", "", null, null, null, null, null, false, null, null), traitee);
        return (new Publicite(id, Convert.ToInt32(r["INSTN_ID_INSTN"], CultureInfo.InvariantCulture), role, idPc, FormeLigne.Texte(r, "PRCLL_NUM_PC"),
            FormeLigne.Texte(r, "EVNPA_CODE_EVE_PRO").Trim(), FormeLigne.DateDe(r, "DateEp"), FormeLigne.DateDe(r, "EVNPA_DATE_PACT"),
            Texte("EVNPA_TEXTE_MOF"), Texte("EVNPA_TEXTE_BODACC"), Texte("EVNPA_NOM_JAL"), r["EVNPA_EP_FUTUR_PC_A_CREER"] is true,
            Id("EVNPA_ID_EVNPR_INST"), Id("EVNPA_ID_EVNPR_PC")), traitee);
    }

    /// <summary>Les controles d'une publicite a creer (voir l'en-tete, CONTROLES 3) ; rien n'est ecrit. Null et le motif : la ligne est refusee.</summary>
    private static async Task<(Preparee? Preparee, string? Motif)> PreparerAsync(GesteEnCours geste, Publicite p, CancellationToken ct)
    {
        if (p.DateEp is not { } date) return (null, LecteurPublicitesEnAttente.SansPrononce);
        if (await DepotsPcV2.CodeAsync(geste, p.Code, ct, avecDepot: false) is not { } code)
            return (null, $"Le code d'événement « {p.Code} » de la publicité n'est pas dans la base du greffe : rien n'est créé.");
        var pc = new DepotsPcV2.Pc(p.IdPc, p.NumPc, "", false);
        // La mention d'office (SauverApresTraitement, :596-672) : ses controles de RIG v2, le texte de la publicite -- pour un code qui a un
        // masque narratif (MentionsOfficeV2 refuse un texte saisi sans masque) ; sans masque, le texte de la publicite est pose tel quel
        // (Traiter, :553-555 : CreerEvenementsAsync).
        MentionsOfficeV2.PcMof? pcMof = null;
        MentionsOfficeV2.Prevue? mof = null;
        if (await MentionsOfficeV2.CodeAsync(geste, p.Code, ct) is not null && (pcMof = await MentionsOfficeV2.PcAsync(geste, p.IdPc, ct)) is not null)
        {
            var (prevue, refusMof) = await MentionsOfficeV2.PreparerAsync(geste, pcMof, p.Code, date, p.TexteMof ?? "", "Publicité", ct);
            if (refusMof is IssueGeste.Refus rm) return (null, rm.Motif);
            mof = prevue;
        }
        // L'annonce BODACC (MiseAJourBodacc, :328-406) : le texte de la publicite remplace celui du masque ; une PC exterieure n'en a pas.
        DepotsPcV2.AnnoncePc? annonce = null;
        if (p.TexteBodacc is { } texteBodacc)
        {
            var (a, refusBodacc) = await DepotsPcV2.AnnonceAsync(geste, pc, code with { AvecBodacc = true }, "Publicité", "Code de l'événement", ct,
                p.NomJal, date);
            if (refusBodacc is IssueGeste.Refus rb) return (null, rb.Motif);
            annonce = a is null ? null : a with { Texte = texteBodacc };
        }
        // La publicite JAL (MiseAJourPublicite, :491-506) : le type de publicite du code et ses drapeaux exterieurs.
        (string, bool, bool)? jal = null;
        if (p.NomJal is not null && code.TypePub is { } type)
        {
            var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.TYPE_PUBLICITE", ct);
            bool greffe = false, exterieure = false;
            if (colonnes.Contains("R_TYPEPUBLIC_GREFFE_EXTERIEUR") && colonnes.Contains("R_TYPEPUBLIC_PUBLICITE_EXTERIEUR"))
                await using (var r = await geste.LireAsync("""
                    SELECT CONVERT(bit, ISNULL(R_TYPEPUBLIC_GREFFE_EXTERIEUR, 0)) AS G, CONVERT(bit, ISNULL(R_TYPEPUBLIC_PUBLICITE_EXTERIEUR, 0)) AS P
                    FROM v2.TYPE_PUBLICITE WHERE R_TYPEPUBLIC_VALEUR = @t
                    """, ct, new SqlParameter("@t", type)))
                    if (await r.ReadAsync(ct)) (greffe, exterieure) = (r["G"] is true, r["P"] is true);
            jal = (type, greffe, exterieure);
        }
        else if (p.NomJal is not null) jal = ("", false, false);
        return (new Preparee(code, pc, pcMof, mof, annonce, jal), null);
    }

    /// <summary>Traiter et SauverApresTraitement (:513-674) d'une publicite a creer : ses deux evenements, la mention, l'annonce, la publicite JAL.
    /// Rend les ids des evenements et ce que le message en dit.</summary>
    private static async Task<(int? IdInstance, int? IdPc, string Ecrit)> CreerEvenementsAsync(GesteEnCours geste, Publicite p, Preparee prep,
        int idDemande, CancellationToken ct)
    {
        var date = p.DateEp!.Value;
        var surInstance = await EvenementsProcedureV2.SurvenuAsync(geste, p.IdInstance, p.Code, date, avecFutur: true, ct);
        var surPc = await DepotsPcV2.EcrireSurvenuAsync(geste, p.IdPc, prep.CodePc, date, ct, DepotsPcV2.PorteurPc, avecFutur: p.FuturPc);
        var colEve = await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        var champs = new List<string>();
        var parametres = new List<SqlParameter> { new("@e", surPc.Id) };
        if (colEve.Contains("EVNPR_DATE_PACT"))
        {
            champs.Add("EVNPR_DATE_PACT = @pact");
            parametres.Add(new SqlParameter("@pact", (object?)p.DatePact ?? DBNull.Value));
        }
        if (colEve.Contains("EVNPR_NUMERO_SOURCE_EP_LIE"))
        {
            champs.Add("EVNPR_NUMERO_SOURCE_EP_LIE = @lie");
            parametres.Add(new SqlParameter("@lie", surInstance.NumeroSource));
        }
        // Le texte narratif sans masque au code (MentionsOfficeV2 ne le pose que pour un code qui en a un) : celui de la publicite (:553-555).
        if (prep.Mof is null && p.TexteMof is { } texteMof && colEve.Contains("EVNPR_TEXTE_NARRATIF"))
        {
            champs.Add("EVNPR_TEXTE_NARRATIF = @mof");
            parametres.Add(new SqlParameter("@mof", texteMof));
        }
        if (champs.Count > 0)
            await geste.EcrireAsync($"UPDATE v2.EVENEMENT_PROCEDURE SET {string.Join(", ", champs)} WHERE EVNPR_ID_EVNPR = @e", ct, [.. parametres]);

        var morceaux = new List<string> { $"{p.Code} créé sur l'instance et sur la PC {p.NumPc}" };
        if (prep.Mof is { } mof && prep.PcMof is { } pcMof)
        {
            var ecrite = await MentionsOfficeV2.EcrireAsync(geste, mof, pcMof, p.IdPc, p.NumPc, surPc.Id, surPc.NumeroSource, date, idDemande, ct);
            if (ecrite.Message() is { Length: > 0 } m) morceaux.Add(m);
        }
        if (prep.Annonce is { } annonce)
        {
            var idBodacc = await DepotsPcV2.EcrireAnnonceEvenementAsync(geste, annonce, prep.Pc, surPc.Id, date, masse: false, ct);
            // RIG v2 l'envoie a la date de l'evenement (BDCCR_DATE_ENVOI = dateEP, :562), passee ou non.
            await geste.EcrireAsync("UPDATE v2.BODACC SET BDCCR_DATE_ENVOI = @d WHERE BDCCR_ID_BDCRC = @b", ct,
                new SqlParameter("@d", date.Date), new SqlParameter("@b", idBodacc));
            await DossierAsync(geste, idDemande, "2C", idBodacc, ct);
            morceaux.Add("annonce BODACC");
        }
        if (prep.Jal is { } jal)
        {
            var colPub = await EditionsV2.ColonnesAsync(geste, "v2.PUBLICITE", ct);
            var idPublicite = await geste.InsererAsync("v2.PUBLICITE", "PBLCT_ID_PBLCT", new Dictionary<string, object?>
            {
                // Un evenement neuf n'a pas encore de publicite : numero d'ordre 1 (:569-572).
                ["PBLCT_ID_EVNPR"] = surPc.Id, ["PBLCT_NUM_ORDRE"] = 1, ["PBLCT_DESTINATAIRE"] = p.NomJal, ["PBLCT_DATE_ENVOI"] = date.Date,
                ["PBLCT_TYPE_PUBLICITE"] = jal.Type.Length == 0 ? null : jal.Type,
                ["PBLCT_GREFFE_EXTERIEUR"] = jal.GreffeExterieur, ["PBLCT_PUBLICITE_EXTERIEURE"] = jal.PubliciteExterieure,
                ["PBLCT_ETAT_PUBLICITE"] = jal.Type.Length == 0 ? null : "1", ["PBLCT_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            }.Where(v => colPub.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            await DossierAsync(geste, idDemande, "2U", idPublicite, ct);
            morceaux.Add($"publicité JAL {p.NomJal}");
        }
        return (surInstance.IdSurvenu, surPc.Id, string.Join(", ", morceaux));
    }

    /// <summary>Un dossier de la demande : l'evenement (2V), l'annonce BODACC (2C), la publicite JAL (2U) qu'elle a crees (RIG_DEV, 7029549 et 7029530).</summary>
    private static Task DossierAsync(GesteEnCours geste, int idDemande, string sequenceur, int id, CancellationToken ct)
        => geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
        {
            ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = sequenceur, ["DSSDM_VALEUR_SEQUENCEUR"] = id.ToString(CultureInfo.InvariantCulture),
        }, ct);

    /// <summary>L'identifiant V2 de l'agent (soc.Compte.IdV2), celui que RIG v2 pose (Utilisateur.GetUtilisateurCourant, :579) ; null sans lui.</summary>
    private static async Task<int?> IdV2Async(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct,
            new SqlParameter("@c", geste.Agent.CompteWindows));
        return await r.ReadAsync(ct) && r["IdV2"] is int v ? v : null;
    }
}
