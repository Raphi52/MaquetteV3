using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

// fix-ok: pas un correctif -- lot 11 du plan-f4fb097f, refus du chef du 28/11/2026 (mesuré : la sonde ne jouait que le courrier, mode 5,
// secondaire) : ajout du geste principal, l'enrôlement sur saisine d'office (EnrolerAsync) ; retouches d'un même ajout (ids, message, en-tête).
// fix-ok: pas un correctif -- lot 22 du plan-f4fb097f (28/11/2026) : écart mesuré, l'en-tête « NON REPRIS » d'EnrolerAsync (une audience pour
// toutes les PC, PC sans huissier refusée, pas de récapitulatif CLOT_RECAP) ; ajout de la grille par liquidateur, de l'huissier et du
// récapitulatif de RIG v2 (OPE_SELECT_PC.cs:1689-1726, :1841, :1926-1962, :2323-2349) ; retouches d'un même ajout.
// fix-ok: pas un correctif -- lot 25 (plan-0b5d53ce, 04/12/2026) : AJOUT du mode 4 (ListePreparatoireAsync, OPE_SELECT_PC.cs:2099-2170) et de
// l'aide PcSelectionneesAsync, EXTRAITE de JouerAsync sans changer sa lecture des PC ni son verrou (courrier : banc inchangé) ; aucun défaut corrigé.
// fix-ok: cause mesurée (lot 25, 04/12/2026, avant ce passage) : EnrolerAsync REFUSAIT une PC à d'autres débiteurs (DEBITEUR_AUTRE) et ne lisait que
// le premier huissier de la PC ; RIG v2 pose une partie défenderesse par débiteur (Instance.cs:1465-1489) et ne remplace les « HUI » que par un
// huissier répertorié (OPE_SELECT_PC.cs:1951-1984). Corrigé dans EnrolerAsync : parties des autres débiteurs, huissier résolu comme RIG v2.

/// <summary>
/// « Clôture » (PROC_CLOT, écran fait main web/src/ecrans/EcranCloture.tsx) : les gestes de l'« Examen des clôtures » de RIG v2 sur les
/// procédures collectives cochées de la grille « Sélection PC », joués par les routes de ModuleCloture.cs dans la transaction et le journal
/// des gestes du socle (GesteFaitMain) :
///   - le PRINCIPAL, l'ENRÔLEMENT SUR SAISINE D'OFFICE (mode 1, <see cref="EnrolerAsync"/>, route RoutesCloture.EnrolementSo) ;
///   - le second, le COURRIER AUX DÉBITEURS (mode 5, <see cref="JouerAsync"/>, route RoutesCloture.CourrierDebiteurs), décrit ci-dessous.
/// Lot 11 du plan « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026) ; la lecture : LectureCloture.cs.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_CLOT\PROC_CLOT) :
///   - le code de l'évènement : ParamCLOT_CodeEvePro du mode 5 = le réglage CLOT_EVE_PRO_INCITR (PROC_CLOT.cs:229-235 ; CLOTINCITR
///     « incitation requête en clôture » sur RIG_DEV, lu le 28/11/2026). Sans lui, RIG v2 valide sans RIEN écrire
///     (« if (codeEP != null) », 1-4-5 Selection PC\OPE_SELECT_PC.cs:1763-1764) : la V3 le refuse et le dit, plutôt qu'un faux « fait » ;
///   - les contrôles (OPE_SELECT_PC.Verifier, :1633-1736) : une PC verrouillée est DÉCOCHÉE avec l'avertissement « La PC n°… a été
///     décochée car verrouillée : … » (:1667-1683 ; VerifierLOCK, :877-905, ProcColl.GetLock : « Procédure collective bloquée … ») et les
///     autres sont traitées ; aucune PC à traiter : « Aucune procédure collective n'a été selectionnée pour les traitements
///     demandés. » (:1731-1735). Une PC cochée est une PC de la grille (LoadDGVProcedures, :441-454 : celles de LectureCloture) ;
///   - pour chaque PC (Traitements, :1761-1775) : sa demande « Courriers aux Débiteurs : » + son nom, indicatif le n° de PC, ses numéros,
///     processus « CLOT » (sMemoryTraitementsMASSEClotPC, PROC_CLOT.cs:726-730) ; RIG_DEV en garde deux, validées, sur une affaire, liées
///     à la PC (DOSSIER_DEMANDE 2P) et à leur évènement (2V) -- lues le 28/11/2026 et le 03/12/2026 ; l'évènement SURVENU du code à la date du jour
///     (EvenementProcedure.CreateEvenementProcedure(PC, code, true, false, aujourd'hui) : le type du code, un numéro source GUID ;
///     AddEvenementProcedure renumérote les évènements de la PC, comme DepotsPcV2) ; la facture (GenererFacture, :2352-2365) ;
///   - les éditions (Editions, :1979-1990) : evePro.CreateDemandeEdition(demande) -- celles du code pour une PC (CEP_EDITION,
///     CEPED_TYPE_EP « P » : INCIT_RDEB_CLOT_PC sur RIG_DEV), dans la file des éditions (EditionsV2.DemandeEditionAsync) : entité source
///     EVT_PROC = le numéro source de l'évènement, la maquette du paramètre, processus EDIT_EP (les éditions de RIG_DEV, lues le 28/11/2026).
/// LA FACTURE (GenererFacture, :2352-2398 ; plan-0b5d53ce, lot 8) : bouton FACTURATION enfoncé (<see cref="RoutesCloture.ChampFacturer"/>
/// « oui »), chaque PC hors forfait est facturée sur SA demande : les articles de l'évènement (evePro.CreateArticles : CEP_ARTICLE type P et
/// leurs conditions sur la PC), au client de la PC (son compte PC), référence le n° de PC, à la date de référence de la PC, et son tiers
/// payeur -- DepotsPcV2.PreparerFactureAsync, le calcul du dépôt d'évènement PC, préparé pour TOUTES les PC avant toute écriture ; sans
/// article, pas de facture (« ListeArticles.Count > 0 »). Relâché, RIG v2 ne facture pas (« if (!EtapeSelectionPC.MetierFacture) return; »).
/// NON REPRIS (nommés, chacun placé par le chef du plan-0b5d53ce) : une édition à condition (CEPED_CONDITION) est refusée, et les
/// destinataires de l'édition (LISTE_ENTITE_DESTINATION, les dirigeants « DIR » de CEP_EDITION) que le tableau des éditions de RIG v2 pose
/// -- les éditions des évènements PC vont au lot 20 (msg-707bfd8e, 03/12/2026).
/// FAIT (lot 25) : le mode 3 « Convocations à imprimer » (<see cref="ConvoquerRequetesAsync"/>, OPE_RESULTATS.cs:546-700, banc
/// EcransMainBaseCheck/Lot25.cs) et le mode 4 « Liste préparatoire » (<see cref="ListePreparatoireAsync"/>, OPE_SELECT_PC.cs:2099-2170, banc
/// Lot25.cs section 7), contenu compris (ListePreparatoireXmlV2).
/// FAIT (lot 36) : le mode 2 « Enrôlement sur requête », PAR LOT, une ligne par PC (<see cref="EnrolerRequetesAsync"/>, RIG v2
/// 2-3 Enrolement Requete\OPE_ENROLEMENT_REQUETE.cs), sa facture au compte PC (FacturationV2 : PreparerAsync avant l'écriture, EcrireAsync après
/// la demande) et ses refus en champs rouges par PC ; sa convocation se fait à part (mode 3), comme sur RIG_DEV.
/// NON REPRIS : le courriel au liquidateur (envoi vers l'extérieur, décision de l'utilisateur).
/// FAIT dans l'enrôlement (lot 25, parcours PROC_CLOT, étapes 2 bis, 5 et 6 de Sondes/Cloture.cs) : les AUTRES DÉBITEURS de la PC (DEBITEUR_AUTRE :
/// une partie défenderesse par débiteur, Instance.cs:1465-1489, au lieu du refus) et une PC à DEUX HUISSIERS hors répertoire (la convocation va à
/// chacun, OPE_SELECT_PC.cs:1951-1984 : un huissier répertorié seul remplace les « HUI » ; un « NON_REPERTORIE » ne remplace rien).
/// Reste NON REPRIS (lot 36, à faire) : la facture de l'enrôlement SAISINE D'OFFICE (mode 1, EnrolerAsync : la facture au compte PC, comme le
/// mode 2) ; JAL et dirigeants au dépôt PC (lot 37).
/// TRACE : famille « affaire », « a cree », une par PC.
/// </summary>
public static class EcritureCloture
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Clôture";

    /// <summary>Le code processus des demandes du courrier (PROC_CLOT.cs:728).</summary>
    public const string CodeProcessus = "CLOT";

    /// <summary>Le réglage du code de l'évènement du courrier aux débiteurs (PROC_CLOT.cs:229-235).</summary>
    public const string ReglageEvenement = "CLOT_EVE_PRO_INCITR";

    /// <summary>OPE_SELECT_PC.cs:1732-1733, au mot près.</summary>
    public const string AucuneSelection = "Aucune procédure collective n'a été selectionnée pour les traitements demandés.";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Agir];

    private sealed record Pc(int Id, string Numero, string Nom, bool AuForfait);

    /// <summary>Le courrier aux débiteurs sur les PC <c>Ids</c> du geste.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = new List<int>();
        foreach (var texte in geste.Demande.Ids)
        {
            if (!int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser($"« {texte} » n'est pas l'identifiant d'une procédure collective.");
            if (!ids.Contains(id)) ids.Add(id);
        }
        if (ids.Count == 0) return IssueGeste.Refuser(AucuneSelection);

        var code = await ReglageAsync(geste, ReglageEvenement, ct);
        if (code.Length == 0)
            return IssueGeste.Refuser($"Le courrier aux débiteurs n'est pas paramétré (réglage {ReglageEvenement}) : RIG v2 n'écrit alors rien. " +
                                      "Rien n'est enregistré.");
        string typeEvenement;
        await using (var r = await geste.LireAsync("SELECT R_CODEEVEPRO_TYPE_EVE_PRO FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct,
                         new SqlParameter("@c", code)))
        {
            if (!await r.ReadAsync(ct))
                return IssueGeste.Refuser($"Le code d'évènement « {code} » du réglage {ReglageEvenement} n'existe pas dans la base du greffe : rien n'est enregistré.");
            typeEvenement = FormeLigne.Texte(r, "R_CODEEVEPRO_TYPE_EVE_PRO").Trim();
        }

        // Les éditions de l'évènement pour une PC (CEP_EDITION, type « P ») ; une condition n'est pas reprise.
        var editions = new List<string>();
        await using (var r = await geste.LireAsync("""
            SELECT CEPED_CODE_EDITION, ISNULL(CEPED_CONDITION, '') AS Condition FROM v2.CEP_EDITION
            WHERE CEPED_CODE_EVE_PRO = @c AND CEPED_TYPE_EP = 'P' ORDER BY CEPED_ID_CEPED
            """, ct, new SqlParameter("@c", code)))
            while (await r.ReadAsync(ct))
            {
                var condition = FormeLigne.Texte(r, "Condition").Trim();
                if (condition.Length > 0)
                    return IssueGeste.Refuser($"La condition « {condition} » de l'édition {FormeLigne.Texte(r, "CEPED_CODE_EDITION").Trim()} de l'évènement {code} " +
                                              "n'est pas reprise par RIG v3 : rien n'est enregistré, faire le courrier aux débiteurs dans RIG v2.");
                editions.Add(FormeLigne.Texte(r, "CEPED_CODE_EDITION").Trim());
            }

        // Les PC cochées de la sélection, puis leur verrou (une PC verrouillée est décochée) : PcSelectionneesAsync.
        var (aTraiter, decochees, refusPcs) = await PcSelectionneesAsync(geste, ids, ct);
        if (refusPcs is not null) return IssueGeste.Refuser(refusPcs);

        // La facture (GenererFacture, :2352-2398) : bouton FACTURATION enfoncé, chaque PC hors forfait, préparée AVANT toute écriture.
        var factures = new Dictionary<int, DepotsPcV2.FacturePrevue>();
        if (string.Equals(geste.Demande.Valeurs.GetValueOrDefault(RoutesCloture.ChampFacturer)?.Trim(), "oui", StringComparison.OrdinalIgnoreCase))
            foreach (var pc in aTraiter.Where(p => !p.AuForfait))
            {
                if (await DepotsPcV2.TrouverAsync(geste, pc.Numero, ct) is not { } aFacturer || aFacturer.Id != pc.Id)
                    return IssueGeste.Refuser($"La PC n°{pc.Numero} : son numéro désigne plusieurs procédures collectives, la facture ne peut pas la retrouver. Rien n'est enregistré.");
                var (prevue, refusFacture) = await DepotsPcV2.PreparerFactureAsync(geste, aFacturer, code, CodeProcessus, ct);
                if (prevue is null)
                    return IssueGeste.Refuser(aFacturer.IdClient is null
                        // L'écran de la clôture n'a pas de champ client : RIG v2 facture au client de la PC (facture.client = PCTraite.client, :2371).
                        ? $"La PC n°{pc.Numero}, facture : la procédure n'a pas de client (compte PC) ; renseignez son compte PC ou relâchez FACTURATION. Rien n'est enregistré."
                        : $"La PC n°{pc.Numero}, facture : {(refusFacture as IssueGeste.Refus)?.Motif} Rien n'est enregistré.");
                factures[pc.Id] = prevue;
            }

        var jour = geste.Maintenant.Date;
        var traces = new List<TraceGeste>();
        var demandes = new List<string>();
        var facturesFaites = new List<string>();
        var editees = 0;
        foreach (var pc in aTraiter)
        {
            var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE",
                new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
            var (idDemande, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessus,
                new EditionsV2.ObjetDemande(affaire, $"Courriers aux Débiteurs : {pc.Nom}", pc.Numero, pc.Numero,
                                            LecteurProceduresCollectives.SequenceurPc, EditionsV2.Texte(pc.Id)), ct);
            if (refus is not null) return IssueGeste.Refuser($"{refus} Rien n'est enregistré.");

            var numeroSource = Guid.NewGuid().ToString().ToUpperInvariant();
            var evenement = await CreationV2.InsererAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", new Dictionary<string, object?>
            {
                ["EVNPR_ID_PRCLL"] = pc.Id, ["EVNPR_CODE_EVE_PRO"] = code, ["EVNPR_DATE"] = jour, ["EVNPR_SURVENU"] = true,
                ["EVNPR_DELAI_EXPIRE"] = false, ["EVNPR_NUMERO_SOURCE"] = numeroSource,
                ["EVNPR_TYPE_EVE_PRO"] = typeEvenement.Length > 0 ? typeEvenement[..1] : null,
            }, ct);
            // Le second lien de la demande, a son evenement (DOSSIER_DEMANDE « 2V ») : RIG_DEV le garde a cote du 2P sur chaque courrier
            // (demandes 4201573 et 4201574 : 2V 1206398 et 1206399 = leurs evenements CLOTINCITR, lu le 03/12/2026), comme l'enrolement (:558).
            await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
            {
                ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = SequenceurEvenement,
                ["DSSDM_VALEUR_SEQUENCEUR"] = evenement.ToString(CultureInfo.InvariantCulture),
            }, ct);
            await geste.EcrireAsync("""
                UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_NUM_ORDRE = n.Ordre
                FROM (SELECT EVNPR_ID_EVNPR, CONVERT(smallint, ROW_NUMBER() OVER (ORDER BY ISNULL(EVNPR_SURVENU, 0), EVNPR_DATE,
                             COALESCE(EVNPR_DATE_MAXI, EVNPR_DATE_MINI, EVNPR_DATE_FIXE), EVNPR_ID_EVNPR)) AS Ordre
                      FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_PRCLL = @pc AND EVNPR_CODE_EVE_PRO IS NOT NULL) AS n
                WHERE n.EVNPR_ID_EVNPR = v2.EVENEMENT_PROCEDURE.EVNPR_ID_EVNPR
                """, ct, new SqlParameter("@pc", pc.Id));

            string? facture = null;
            if (factures.TryGetValue(pc.Id, out var prevueFacture) && prevueFacture.Preparation is { } preparation)
            {
                var (f, clientCree, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
                    new FacturationV2.DemandeAFacturer(idDemande, numero!, affaire), ct);
                if (f is null) return IssueGeste.Refuser($"La PC n°{pc.Numero}, facture : {refusEcriture} Rien n'est enregistré.");
                facture = f.Message();
                traces.AddRange(f.Traces(clientCree));
            }
            else if (prevueFacture is not null) facture = prevueFacture.SansFacture;

            var lesEditions = new List<string>();
            foreach (var edition in editions)
            {
                // CreateDemandeEditionByParametreGeneration rend null sans parametre (DemandeEdition.cs:2580-2584) : aucune édition.
                if (await EditionsV2.ParametreAsync(geste, edition, ct) is not { } parametre) continue;
                var maquette = await MaquetteAsync(geste, edition, ct);
                await EditionsV2.DemandeEditionAsync(geste, idDemande, parametre, null, "EVT_PROC", numeroSource, null, null, ct,
                    new Dictionary<string, object?> { ["DMNED_CODE_MAQUETTE"] = maquette, ["DMNED_CODE_PROCESSUS"] = "EDIT_EP" });
                lesEditions.Add(parametre.Libelle);
                editees++;
            }
            demandes.Add(EditionsV2.Texte(idDemande));
            traces.Add(new TraceGeste("affaire", $"la PC {pc.Numero}", EditionsV2.Texte(pc.Id), "a cree", null, new
            {
                Pc = pc.Numero, Evenement = code, Date = jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), IdEvenement = evenement,
                Demande = numero, Editions = lesEditions,
            }));
            if (facture is not null) facturesFaites.Add($"PC {pc.Numero} : {facture}");
        }

        var faites = string.Join(", ", aTraiter.Select(p => p.Numero));
        var message = $"Courrier aux débiteurs : {aTraiter.Count} procédure(s) collective(s) traitée(s) ({faites}), évènement {code} du " +
                      $"{jour:dd/MM/yyyy}, {editees} courrier(s) dans la file des éditions.";
        if (facturesFaites.Count > 0) message += $" {string.Join(" ; ", facturesFaites)}.";
        if (decochees.Count > 0) message += " " + string.Join(" ", decochees);
        return IssueGeste.Ecrit(message, [.. aTraiter.Select(p => EditionsV2.Texte(p.Id))], [.. traces]);
    }

    /// <summary>
    /// Les PC cochées de la sélection de la clôture (<see cref="LectureCloture.AExaminer"/>), puis leur verrou : une PC verrouillée est DÉCOCHÉE
    /// avec son avertissement (OPE_SELECT_PC.Verifier, :1667-1683), les autres sont traitées. <c>Refus</c> : une PC hors de la sélection, ou
    /// aucune PC qui reste. Partagé par le courrier aux débiteurs et la liste préparatoire.
    /// </summary>
    private static async Task<(List<Pc> Traitees, List<string> Decochees, string? Refus)> PcSelectionneesAsync(GesteEnCours geste,
        IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var codes = new List<SqlParameter>();
        foreach (var (nom, reglage) in new[] { ("@code1", LectureCloture.CodeAffaireSo), ("@code2", LectureCloture.CodeAffaire),
                                              ("@code3", LectureCloture.CodeAffaireAv2006) })
            codes.Add(new SqlParameter(nom, System.Data.SqlDbType.VarChar, 40)
            {
                Value = await ReglageAsync(geste, reglage.Code, ct) is { Length: > 0 } c ? c : DBNull.Value,
            });
        var traitees = new List<Pc>();
        var decochees = new List<string>();
        foreach (var id in ids)
        {
            Pc? pc = null;
            await using (var r = await geste.LireAsync($"""
                SELECT p.PRCLL_ID_PRCLL, p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, p.PRCLL_FORFAIT_FACTURE FROM v2.PROCEDURE_COLLECTIVE AS p
                WHERE p.PRCLL_ID_PRCLL = @id AND {LectureCloture.AExaminer}
                """, ct, [new SqlParameter("@id", id), .. codes.Select(p => new SqlParameter(p.ParameterName, p.SqlDbType, p.Size) { Value = p.Value })]))
                if (await r.ReadAsync(ct))
                    pc = new Pc(id, FormeLigne.Texte(r, "PRCLL_NUM_PC").Trim(), FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE").Trim(), r["PRCLL_FORFAIT_FACTURE"] is true);
            if (pc is null)
                return (new List<Pc>(), decochees, $"La procédure collective {id} n'est pas dans la sélection de la clôture (PC du greffe, non clôturée, " +
                                                   "avec un examen de clôture à venir, sans instance de clôture) : rien n'est enregistré.");
            if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Procédure collective", LecteurProceduresCollectives.SequenceurPc,
                                                 EditionsV2.Texte(id), ct) is { } verrou)
                decochees.Add($"La PC n°{pc.Numero} a été décochée car verrouillée : {verrou}");
            else traitees.Add(pc);
        }
        if (traitees.Count == 0) return (new List<Pc>(), decochees, string.Join(" ", decochees.Append(AucuneSelection)));
        return (traitees, decochees, null);
    }

    // ================================================================ LA LISTE PRÉPARATOIRE À L'ENRÔLEMENT (mode 4)

    /// <summary>Le paramètre d'édition de la liste préparatoire (OPE_SELECT_PC.cs:2105, ParametreEdition.GetParametreEdition("CLOT_LIST_PREP")).</summary>
    public const string ParametreListePreparatoire = "CLOT_LIST_PREP";

    /// <summary>Le type de courriel de la liste (OPE_SELECT_PC.cs:2156, DMNED_EMAIL_TYPE = CLOT_LISTE_PREPARATOIRE).</summary>
    public const string TypeCourrielListePreparatoire = "CLOT_LISTE_PREPARATOIRE";

    // fix-ok: pas un correctif -- lot 18 (plan-0b5d53ce, 05/12/2026) : AJOUT du fichier de données de la fusion. Cause mesurée : l'appel
    // DemandeEditionWordAsync ne passait aucun xmlFlux, donc la demande partait sans contenu (OPE_SELECT_PC.cs:2111-2119 écrit la page et une ligne par PC).
    /// <summary>
    /// LA LISTE PRÉPARATOIRE À L'ENRÔLEMENT (mode 4 de RIG v2, LISTE_PREP_ENROLEMENT, OPE_SELECT_PC.cs:2099-2170) : pour chaque liquidateur en
    /// mission des PC cochées, une édition « CLOT_LIST_PREP » dans la file des éditions, à IMPRIMER, adressée au liquidateur (sa désignation).
    /// Les PC de sa liste sont triées par numéro puis par date limite (le 4CLO futur le plus tardif, :2105-2117) ; une PC à deux liquidateurs
    /// figure dans la liste de chacun (ListeMandatairesPC_PCFiltre("LIQ")). Une demande CLOT est posée pour le geste ; aucune procédure, aucun
    /// évènement ni instance n'est écrit.
    /// LE CONTENU : la page et une ligne par PC (le fichier de données de la fusion, ListePreparatoireXmlV2.XmlAsync, OPE_SELECT_PC.cs:2111-2119).
    /// NON REPRIS (nommé) : le courriel au liquidateur -- RIG v2 l'envoie quand le liquidateur a une adresse, avec sa règle d'adresse des bancs :
    /// un envoi vers l'extérieur, décision de l'utilisateur. L'édition part à l'impression.
    /// </summary>
    public static async Task<IssueGeste> ListePreparatoireAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = new List<int>();
        foreach (var texte in geste.Demande.Ids)
        {
            if (!int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser($"« {texte} » n'est pas l'identifiant d'une procédure collective.");
            if (!ids.Contains(id)) ids.Add(id);
        }
        if (ids.Count == 0) return IssueGeste.Refuser(AucuneSelection);

        var (traitees, decochees, refus) = await PcSelectionneesAsync(geste, ids, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);

        // Les liquidateurs en mission de chaque PC, et sa date limite (le 4CLO futur le plus tardif, comme la colonne « Limite » de la sélection).
        var liste = string.Join(",", traitees.Select(p => p.Id.ToString(CultureInfo.InvariantCulture)));
        var liquidateurs = new Dictionary<int, List<string>>();
        await using (var r = await geste.LireAsync($"""
            SELECT g.GRRPC_ID_PRCLL AS IdPc, mp.MNDPC_CIVILITE, mp.MNDPC_NOM, mp.MNDPC_COMPLEMENT_NOM,
                   {ListePreparatoireXmlV2.AbregeCivilite("mp.MNDPC_CIVILITE")} AS Abrege
            FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS mp ON mp.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
            WHERE g.GRRPC_ID_PRCLL IN ({liste}) AND g.GRRPC_FONCTION_PC = 'LIQ' AND g.GRRPC_FIN_MISSION = 0
            ORDER BY g.GRRPC_ID_GRRPC
            """, ct))
            while (await r.ReadAsync(ct))
            {
                var idPc = Convert.ToInt32(r["IdPc"], CultureInfo.InvariantCulture);
                if (!liquidateurs.TryGetValue(idPc, out var noms)) liquidateurs[idPc] = noms = new List<string>();
                // Le NomComplet du liquidateur (MandatairePC.NomComplet, avec l'abrégé de sa civilité) : la désignation et la page de sa liste.
                noms.Add(ListePreparatoireXmlV2.NomComplet(r["MNDPC_CIVILITE"] as string, r["Abrege"] as string,
                                                           r["MNDPC_NOM"] as string, r["MNDPC_COMPLEMENT_NOM"] as string));
            }
        var limites = new Dictionary<int, DateTime?>();
        await using (var r = await geste.LireAsync($"""
            SELECT p.PRCLL_ID_PRCLL AS IdPc, lim.Limite FROM v2.PROCEDURE_COLLECTIVE AS p
            CROSS APPLY (SELECT TOP (1) {LectureCloture.Limite} AS Limite FROM v2.EVENEMENT_PROCEDURE AS e
                         WHERE {LectureCloture.Evenement4Clo} ORDER BY e.EVNPR_DATE DESC, e.EVNPR_ID_EVNPR DESC) AS lim
            WHERE p.PRCLL_ID_PRCLL IN ({liste})
            """, ct))
            while (await r.ReadAsync(ct))
                limites[Convert.ToInt32(r["IdPc"], CultureInfo.InvariantCulture)] = FormeLigne.DateDe(r, "Limite");

        // Une liste par liquidateur, ses PC triées par numéro puis par date limite (la PC sans date vient en dernier).
        var parLiquidateur = new SortedDictionary<string, List<Pc>>(StringComparer.Ordinal);
        foreach (var pc in traitees.OrderBy(p => p.Numero, StringComparer.Ordinal).ThenBy(p => limites.GetValueOrDefault(p.Id) ?? DateTime.MaxValue))
        {
            if (!liquidateurs.TryGetValue(pc.Id, out var noms)) continue;
            foreach (var nom in noms)
            {
                if (!parLiquidateur.TryGetValue(nom, out var pcs)) parLiquidateur[nom] = pcs = new List<Pc>();
                pcs.Add(pc);
            }
        }
        if (parLiquidateur.Count == 0)
            return IssueGeste.Refuser(string.Join(" ", decochees.Append("Aucune procédure collective cochée n'a de liquidateur en mission : " +
                                                                        "pas de liste à imprimer. Rien n'est enregistré.")));

        var (idDemande, numero, refusDemande) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus,
            "Liste préparatoire à l'enrôlement", ct);
        if (refusDemande is not null) return IssueGeste.Refuser($"{refusDemande} Rien n'est enregistré.");

        var traces = new List<TraceGeste>();
        foreach (var (liquidateur, pcs) in parLiquidateur)
        {
            // Le fichier de données de la fusion : la page du liquidateur et une ligne par PC de sa liste (lecture seule, avant toute écriture).
            var xml = await ListePreparatoireXmlV2.XmlAsync(geste, liquidateur, pcs.Select(p => p.Id).ToArray(), ct);
            var (idEdition, refusEdition) = await EditionsV2.DemandeEditionWordAsync(geste, idDemande, ParametreListePreparatoire, ct,
                new Dictionary<string, object?>
                {
                    ["DMNED_DESIGNATION_DESTINATAIRE"] = liquidateur, ["DMNED_EMAIL_TYPE"] = TypeCourrielListePreparatoire,
                    ["DMNED_IMPRESSION"] = true, ["DMNED_ENVOI_PAR_MAIL"] = false,
                }, xml);
            if (refusEdition is not null) return IssueGeste.Refuser($"{refusEdition} Rien n'est enregistré.");
            traces.Add(new TraceGeste("demande", $"la liste préparatoire de {liquidateur}", EditionsV2.Texte(idEdition), "a cree", null,
                new { PC = pcs.Count }));
        }

        var message = $"Liste préparatoire à l'enrôlement (demande {numero}) : {parLiquidateur.Count} liste(s) de liquidateur à imprimer : " +
                      string.Join(" ; ", parLiquidateur.Select(x => $"{x.Key} ({x.Value.Count} PC)")) + ". Aucune procédure n'est modifiée.";
        if (decochees.Count > 0) message += " " + string.Join(" ", decochees);
        return IssueGeste.Ecrit(message, [.. traitees.Select(p => EditionsV2.Texte(p.Id))], [.. traces]);
    }

    // ================================================================ L'ENRÔLEMENT SUR SAISINE D'OFFICE (mode 1) : LE GESTE PRINCIPAL

    /// <summary>Le code processus des demandes d'enrôlement (Demande.CreateDemande(.., "EF", ..), OPE_SELECT_PC.cs:1832 ; les demandes
    /// 7028286 et 7028301 de RIG_DEV, lues le 28/11/2026, sont « EF » et validées).</summary>
    public const string CodeProcessusEnrolement = "EF";

    /// <summary>Le lien de la demande d'enrôlement à son évènement de convocation (DOSSIER_DEMANDE « 2V » des demandes EF de RIG_DEV :
    /// 2V 1717516 = l'évènement ED_CLOTLJ de l'instance 497988, lu le 28/11/2026), à côté de 2J (l'instance) et 2P (la PC).</summary>
    public const string SequenceurEvenement = "2V";

    /// <summary>Les gestes de l'enrôlement : une création (les instances) ; tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> GestesEnrolement = [TypeGeste.Creer];

    /// <summary>« Pas d'audience selectionnée » (OPE_SELECT_PC.cs:1693-1694), au mot près, sans le nom du liquidateur.</summary>
    public const string SansAudience = "En enrôlement sur SO, vous devez selectionner une audience pour le liquidateur ";

    private sealed record CodeAffaireSo(string Valeur, string TypeNumRole, string TypeInstance, string? Nature, string? Acte, string NatAffPart);

    /// <summary>Une PC cochée : <paramref name="Liquidateur"/>, son liquidateur tel que la grille le nomme (la clé de sa ligne d'enrôlement) ;
    /// son premier huissier (<paramref name="Huissier"/>, son nom de destinataire, null sans huissier), l'huissier du répertoire auquel il
    /// renvoie (INTRP_ID_INTRPR), son numéro source et son adresse.</summary>
    private sealed record PcAEnroler(int Id, string Numero, string Nom, bool AuForfait, string? DebiteurPrincipal, int? Adresse, int? Dossier,
                                     int? NonInscrit, int? Repertoire, string Liquidateur, int Liquidateurs, string? Huissier,
                                     int? HuissierRepertorie, string? SourceHuissier, int? AdresseHuissier);

    /// <summary>Un autre débiteur de la PC (DEBITEUR_AUTRE) : son nom, son adresse, son dossier RCS, son non-inscrit et son répertoire.</summary>
    private sealed record DebiteurAutre(string Nom, int? Adresse, int? Dossier, int? NonInscrit, int? Repertoire);

    /// <summary>Une colonne entière lue, ou null quand elle est vide.</summary>
    private static int? EntierOuNul(SqlDataReader r, string colonne) => r[colonne] is DBNull ? null : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);

    /// <summary>
    /// L'ENRÔLEMENT SUR SAISINE D'OFFICE des PC <c>Ids</c> du geste : le mode 1 de RIG v2, celui qu'il présélectionne quand l'examen
    /// des clôtures s'ouvre depuis l'alerte (OPE_EXAMEN_CLOT.cs:57-59). SOURCE : 1-4-5 Selection PC\OPE_SELECT_PC.cs.
    /// CONTRÔLES (Verifier, :1633-1736), dans l'ordre de RIG v2, un refus n'écrit rien :
    ///   - les paramétrages (:1640-1663) : le code affaire CLOT_CODE_AFFAIRE_SO (ParamCLOT_CodeAffaire, PROC_CLOT.cs:84-93) et sa nature
    ///     (R_CODEAFFAIR_NATURE_AFF, :120-128) ; l'évènement de convocation, CLOT_EVE_PRO_CONVSO_LRAR ou CLOT_EVE_PRO_CONVSO_HUI selon
    ///     CLOT_MODE_SO (absent ou « …LRAR… » = LRAR, sinon huissier : :152-163, :219-230) ; le demandeur ne manque jamais
    ///     (DEMANDEUR_SO_CIVILITE, défaut PM ; DEMANDEUR_SO_DESIGNATION, défaut « Saisine d'office » : Partie.cs:1552-1575) ;
    ///   - chaque PC cochée est une PC de la grille (LectureCloture.AExaminer) avec UN liquidateur en mission (une PC sans liquidateur est
    ///     bloquée, :534 ; avec plusieurs, sa ligne porte « [n] nom » et ne rejoint aucune ligne d'enrôlement, :624-627 et :1841 : RIG v2
    ///     lui crée une instance SANS appel -- la V3 refuse plutôt) ; une PC verrouillée est décochée (:1667-1683) ;
    ///   - LA GRILLE D'ENRÔLEMENT, une ligne par liquidateur des PC cochées (ultDGVEnrolement, :311-409 ; LoadDGVEnrolement, :760-858 ;
    ///     Valeurs « liquidateur › champ », RoutesCloture.EnrolementSo) -- chaque PC est appelée à l'audience de la ligne de SON liquidateur
    ///     (:1841) ; « Verif Tableau Enrolement » (:1689-1705) : l'audience de chaque ligne, choisie par sa date et son heure comme la grille
    ///     (UltColDateAudience / UltColHeureAudience, :1180-1300 ; AudienceCabinet.GetListAudienceCabinetParDate : AUDNC_DATE du jour,
    ///     AUDNC_AUDIENCE = 1, l'heure si elle est saisie) -- une seule est prise ; plusieurs : « N audiences correspondent au(x) critère(s),
    ///     veuillez lancer la recherche. » (:1353) ; aucune : RIG v2 ouvre la création d'audience (:1317-1344, un autre écran, PROC_AUDIENCE,
    ///     que la V3 ne reprend pas ici : refusé) ; le type de classement (défaut CLOT_SO_TYPECLA, :826-828) ;
    ///   - « Verif Huissier » en mode huissier (:1711-1726) : une ligne dont le « Huissier si vide dans la liste du haut » est vide refuse dès
    ///     qu'une de ses PC n'a pas d'huissier (INTERVENANT_PC « HUI », :641-664) ; l'huissier de la ligne est un huissier du répertoire
    ///     (INTERVENANT_PC_REPER « HUI », :407 ; sinon le message de RIG v2, :1960). Les erreurs de ces deux vérifications sont rendues
    ///     ensemble, comme la liste d'erreurs de RIG v2 ;
    ///   - la facture (GenererFacture, :2352-2365) : FACTURATION enfoncé sur une PC hors forfait dont l'évènement porte un article est
    ///     REFUSÉ (la V3 n'a pas de moteur de facturation).
    /// CE QUI S'ÉCRIT, par PC (Traitements, :1776-1892 ; Sauvegarde, :2435-2482) :
    ///   - l'INSTANCE (Instance.CreateInstance(code, nature, "0", "1"), :1787-1811) : saisine, enrôlement et acte du jour, l'acte de saisine
    ///     du code affaire (sinon le premier acte de saisine d'office, ISO 20 : CODE_ACTE_PROCE.SaisineOffice), un numéro source GUID, le type
    ///     d'instance du code, la PC ; le n° de rôle de la série du code et le répertoire JGAFF, de l'année (:1805-1811) ; l'affaire de la
    ///     demande (:2466) ; son nom courant « demandeur # défendeur » (MAJNomInstance, :1826) ;
    ///   - les PARTIES (:1816-1824) : le demandeur du réglage (« D », ordre 1) ; le défendeur « F » = la PC (Instance.GetPartiesPossiblesFromPC,
    ///     Instance.cs:1437-1463) -- la désignation PRCLL_NOM_AFFAIRE (PRCLL_NOM_DEBITEUR_PRINCIPAL s'il y a d'autres débiteurs) sans sa
    ///     civilité en tête, l'adresse, le dossier, le non-inscrit et le répertoire de la PC, puis un « F » par autre débiteur (DEBITEUR_AUTRE,
    ///     Instance.cs:1465-1489, ordre 2, 3...) avec ses propres adresse, dossier, non-inscrit et répertoire ;
    ///   - la DEMANDE validée « EF » : créée « Enrôl sur SO : … » (:1832) puis, à la sauvegarde, nommée du nom de l'instance, indicatif le rôle,
    ///     numéros « rôle répertoire » (:2471-2477 ; RIG_DEV, demande 7028286 : « SERRANO # La SAS SOMANE », « 2026F00671 2026003953 ») ;
    ///     ses liens 2J (instance), 2P (PC), 2V (convocation) ;
    ///   - l'APPEL n° 1 de l'instance à l'audience choisie (AddAppelAffaire, :1856-1861) : le type de classement, l'heure d'appel saisie, la
    ///     composition quand l'audience n'en a qu'une, état de retour « A » (EcrivainRetourAudience.InsererAppelAsync ; RIG_DEV, appel de
    ///     l'instance 497988 : « A », préparation « 0 ») ;
    ///   - l'évènement de CONVOCATION survenu du jour sur l'instance (AddEvenementProcedureSurvenu, :1871-1872 : EvenementsProcedureV2) et
    ///     ses éditions dans la file (Editions, :1918-1972 : EditionsEvenement, ce qu'elles ne reprennent pas est dit) ; en mode huissier, le
    ///     destinataire « HUI » de ces éditions est REMPLACÉ (:1924-1962, DicoEntitesRemplaçantes) : l'huissier de la PC (sa fiche du
    ///     répertoire, ou lui-même s'il n'y est pas : « NON_REPERTORIE »), sinon celui de la ligne de son liquidateur ;
    ///   - le 4CLO de la PC SURVENU : le premier évènement 4CLO futur seul passe survenu, daté du jour (:1881-1886) ;
    /// puis, une fois pour le geste, le RÉCAPITULATIF des enrôlements (RecapitulatifSaisine, :2323-2349) dans la file des éditions.
    /// NON REPRIS (nommés) : la création d'audience (un autre écran, PROC_AUDIENCE : refusé, l'audience doit exister) ; le dépôt d'un
    /// évènement « avec dépôt » (:1873-1878 : refusé) ; la civilité et le SIREN de l'entreprise de la PC (ENTREPRISE, que la base V3 ne lit
    /// pas : civilité PM, la valeur de RIG v2 sans entreprise, :1443-1445) ; le courriel de l'huissier dans les destinataires
    /// (newHuissier.EMAIL, :1952 : la V3 n'envoie pas de courriel) ; le fichier de données du
    /// récapitulatif (son en-tête « Résumé des N enrôlements… » et son pied, :2328-2331 : EditionsV2.DemandeEditionWordAsync ne l'écrit
    /// pas) ; la facture de l'enrôlement (les articles d'INSTANCE, CEP_ARTICLE type I, au client des parties : la facture JUDICIAIRE, déjà
    /// dans le socle FacturationV2 par le lot 5 -- msg-8caca654 -- et que le lot 25 branche ici avec les manques de l'enrôlement,
    /// msg-707bfd8e : refusée bouton enfoncé d'ici là) : NON REPRIS, le refus est posé AVANT la boucle d'écriture (lecture du code), donc rien
    /// n'est écrit. Piste lue : RIG v2 facture au COMPTE PC (GenererFacture, OPE_SELECT_PC.cs:2379-2412 : client de la PC, référence = son n°),
    /// pas au client des parties ; le modèle V3 est le dépôt PC (DepotsPcV2.PreparerFactureAsync, lot 8). Non encore écrit ni prouvé.
    /// TRACE : famille « affaire », « a cree » l'instance, et l'appel (InsererAppelAsync) ; famille « demande », le récapitulatif.
    /// </summary>
    public static async Task<IssueGeste> EnrolerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = new List<int>();
        foreach (var texte in geste.Demande.Ids)
        {
            if (!int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser($"« {texte} » n'est pas l'identifiant d'une procédure collective.");
            if (!ids.Contains(id)) ids.Add(id);
        }
        if (ids.Count == 0) return IssueGeste.Refuser(AucuneSelection);
        string Saisi(string champ) => geste.Demande.Valeurs.GetValueOrDefault(champ)?.Trim() ?? "";
        const string Paramjud = "Veuillez vous rendre en PARAMJUD afin de finaliser les paramétrages du CLOT.";

        // Les paramétrages (:1640-1663).
        var valeurCode = await ReglageAsync(geste, LectureCloture.CodeAffaireSo.Code, ct);
        CodeAffaireSo? code = null;
        if (valeurCode.Length > 0)
            await using (var r = await geste.LireAsync("""
                SELECT R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_CODE_ACTE_PRO,
                       R_CODEAFFAIR_NAT_AFF_PART FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c
                """, ct, new SqlParameter("@c", valeurCode)))
                if (await r.ReadAsync(ct))
                {
                    string? T(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } s ? s : null;
                    code = new CodeAffaireSo(T("R_CODEAFFAIR_VALEUR")!, T("R_CODEAFFAIR_TYPE_NUM_ROLE") ?? "", T("R_CODEAFFAIR_TYPE_INSTANCE") ?? "",
                                             T("R_CODEAFFAIR_NATURE_AFF"), T("R_CODEAFFAIR_CODE_ACTE_PRO"), T("R_CODEAFFAIR_NAT_AFF_PART") ?? "0A");
                }
        if (code is null) return IssueGeste.Refuser($"Le code affaire n'a pas été paramétré. {Paramjud}");
        if (code.Nature is null)
            return IssueGeste.Refuser($"La nature d'affaire n'a pas été paramétrée - ni dans les paramétrages CLOT, ni dans le Code Affaire '{code.Valeur}'. {Paramjud}");
        var mode = await ReglageAsync(geste, "CLOT_MODE_SO", ct);
        var parHuissier = mode.Length > 0 && !mode.Contains("LRAR", StringComparison.Ordinal);
        var codeEve = await ReglageAsync(geste, parHuissier ? "CLOT_EVE_PRO_CONVSO_HUI" : "CLOT_EVE_PRO_CONVSO_LRAR", ct);
        bool? avecDepot = null;
        if (codeEve.Length > 0)
            await using (var r = await geste.LireAsync("""
                SELECT CONVERT(bit, CASE WHEN ISNULL(R_CODEEVEPRO_AVEC_DEPOT, 0) = 1 AND R_CODEEVEPRO_CATEGORIE_DEPOT_INS IS NOT NULL THEN 1 ELSE 0 END) AS Depot
                FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
                """, ct, new SqlParameter("@c", codeEve)))
                if (await r.ReadAsync(ct)) avecDepot = r["Depot"] is true;
        if (avecDepot is null) return IssueGeste.Refuser($"L'évènement de procédure n'a pas été paramétré. {Paramjud}");
        if (avecDepot == true)
            return IssueGeste.Refuser($"Le dépôt de l'évènement {codeEve} (R_CODEEVEPRO_AVEC_DEPOT, OPE_SELECT_PC.cs:1873-1878) n'est pas repris par RIG v3 : " +
                                      "rien n'est enregistré, faire l'enrôlement sur saisine d'office dans RIG v2.");
        var civiliteDemandeur = await ReglageAsync(geste, "DEMANDEUR_SO_CIVILITE", ct) is { Length: > 0 } cd ? cd : "PM";
        var demandeur = await ReglageAsync(geste, "DEMANDEUR_SO_DESIGNATION", ct) is { Length: > 0 } dd ? dd : "Saisine d'office";
        var acte = code.Acte ?? await RelancesRsurv.Scalaire(geste,
            "SELECT TOP (1) R_CODEACTEPR_VALEUR FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_ISO = '20' ORDER BY R_CODEACTEPR_VALEUR", ct) as string;
        if (string.IsNullOrWhiteSpace(acte))
            return IssueGeste.Refuser($"Aucun acte de saisine d'office (ISO 20) dans la base du greffe ni sur le code affaire {code.Valeur} : rien n'est enregistré.");

        // Les PC cochées : de la grille, un liquidateur, pas verrouillées (:1667-1683), et leur premier huissier (colHuissier, :641-664).
        var codes = new List<(string Nom, object Valeur)>();
        foreach (var (nom, reglage) in new[] { ("@code1", LectureCloture.CodeAffaireSo), ("@code2", LectureCloture.CodeAffaire),
                                              ("@code3", LectureCloture.CodeAffaireAv2006) })
            codes.Add((nom, await ReglageAsync(geste, reglage.Code, ct) is { Length: > 0 } c ? c : DBNull.Value));
        // fix-ok: mesure le 03/12/2026 (lot 8 du plan-0b5d53ce) -- la table des autres debiteurs s'appelle DEBITEUR_AUTRE dans RIG_DEV (et
        // EcrivainChangementJuge, EcrivainDebiteursMultiples) ; « v2.DEBITEUR_PC_AUTRE » n'existait nulle part : le refus ne partait jamais
        // (sonde Cloture, jumelle 2 bis : enrolement fait malgre l'autre debiteur, rouge ; vert avec ce nom).
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in new[] { "v2.INTERVENANT_PC", "v2.INTERVENANT_PC_REPER", "v2.CIVILITE" })
            foreach (var colonne in await RelancesRsurv.ColonnesAsync(geste, table, ct)) colonnes.Add($"{table}.{colonne}");
        string ColHui(string colonne) => LectureCloture.Colonne(colonnes, "v2.INTERVENANT_PC", "h", colonne);
        var aEnroler = new List<PcAEnroler>();
        var decochees = new List<string>();
        foreach (var id in ids)
        {
            PcAEnroler? pc = null;
            await using (var r = await geste.LireAsync($"""
                SELECT p.PRCLL_ID_PRCLL, p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, p.PRCLL_FORFAIT_FACTURE, p.PRCLL_NOM_DEBITEUR_PRINCIPAL, p.PRCLL_ID_ADRBS,
                       p.PRCLL_ID_DSRCS, p.PRCLL_ID_NINSC, p.PRCLL_ID_RPRTR,
                       (SELECT COUNT(*) FROM v2.GERER_PC AS g
                        WHERE g.GRRPC_ID_PRCLL = p.PRCLL_ID_PRCLL AND g.GRRPC_FONCTION_PC = 'LIQ' AND g.GRRPC_FIN_MISSION = 0) AS Liquidateurs,
                       {OrganesPc.MandatairesEnFonction("p", "'LIQ'")} AS Liquidateur,
                       hui.Nom AS Huissier, hui.Repertorie AS HuissierRepertorie, hui.Source AS SourceHuissier, hui.Adresse AS AdresseHuissier
                FROM v2.PROCEDURE_COLLECTIVE AS p
                OUTER APPLY (SELECT TOP (1)
                                    {LectureCloture.NomDestinataire(colonnes, "h.INTRP_CIVILITE", "h.INTRP_NOM", ColHui("INTRP_COMPLEMENT_NOM"))} AS Nom,
                                    {ColHui("INTRP_ID_INTRPR")} AS Repertorie, {ColHui("INTRP_NUMERO_SOURCE")} AS Source, {ColHui("INTRP_ID_ADRBS")} AS Adresse
                             FROM v2.INTERVENANT_PC AS h WHERE h.INTRP_ID_PRCLL = p.PRCLL_ID_PRCLL AND h.INTRP_FONCTION_PC = 'HUI'
                             ORDER BY {LectureCloture.OrdreHuissiers(colonnes)}) AS hui
                WHERE p.PRCLL_ID_PRCLL = @id AND {LectureCloture.AExaminer}
                """, ct, [new SqlParameter("@id", id), .. codes.Select(c => new SqlParameter(c.Nom, System.Data.SqlDbType.VarChar, 40) { Value = c.Valeur })]))
                if (await r.ReadAsync(ct))
                {
                    int? Id(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                    string? Texte(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } t ? t : null;
                    pc = new PcAEnroler(id, FormeLigne.Texte(r, "PRCLL_NUM_PC").Trim(), FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE").Trim(),
                        r["PRCLL_FORFAIT_FACTURE"] is true, Texte("PRCLL_NOM_DEBITEUR_PRINCIPAL"),
                        Id("PRCLL_ID_ADRBS"), Id("PRCLL_ID_DSRCS"), Id("PRCLL_ID_NINSC"), Id("PRCLL_ID_RPRTR"), FormeLigne.Texte(r, "Liquidateur").Trim(),
                        Convert.ToInt32(r["Liquidateurs"], CultureInfo.InvariantCulture), Texte("Huissier"), Id("HuissierRepertorie"),
                        Texte("SourceHuissier"), Id("AdresseHuissier"));
                }
            if (pc is null)
                return IssueGeste.Refuser($"La procédure collective {id} n'est pas dans la sélection de la clôture (PC du greffe, non clôturée, " +
                                          "avec un examen de clôture à venir, sans instance de clôture) : rien n'est enregistré.");
            if (pc.Liquidateurs == 0) return IssueGeste.Refuser($"La PC n°{pc.Numero} : {EcranClotureSansLiquidateur} Rien n'est enregistré.");
            if (pc.Liquidateurs > 1)
                return IssueGeste.Refuser($"La PC n°{pc.Numero} a {pc.Liquidateurs} liquidateurs : RIG v2 l'enrôle sans appel à l'audience (sa ligne « [{pc.Liquidateurs}] " +
                                          $"{pc.Liquidateur.Split('/')[0]} » ne rejoint aucun liquidateur de la grille d'enrôlement, OPE_SELECT_PC.cs:1841). Non repris par " +
                                          "RIG v3 : rien n'est enregistré, faire cet enrôlement dans RIG v2.");
            if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Procédure collective", LecteurProceduresCollectives.SequenceurPc,
                                                 EditionsV2.Texte(id), ct) is { } verrou)
                decochees.Add($"La PC n°{pc.Numero} a été décochée car verrouillée : {verrou}");
            else aEnroler.Add(pc);
        }
        if (aEnroler.Count == 0) return IssueGeste.Refuser(string.Join(" ", [.. decochees, AucuneSelection]));
        // LES AUTRES DÉBITEURS DE CHAQUE PC (DEBITEUR_AUTRE, Instance.cs:1465-1489) : une partie défenderesse par débiteur, dans leur ordre
        // (DBTAT_NUM_ORDRE si la base le porte, puis DBTAT_ID_DBTAT, comme ListePcAsync). Une base sans la table : aucun autre débiteur.
        var debiteursAutres = await DebiteursAutresAsync(geste, aEnroler.Select(p => p.Id), ct);
        // Le répertoire des huissiers (la liste de colHuissier, :407 : INTERVENANT_PC_REPER de profession « HUI »), en mode huissier.
        var repertoireHuissiers = new Dictionary<int, (string Nom, int? Adresse)>();
        if (parHuissier && LectureCloture.RepertoireLisible(colonnes))
            await using (var r = await geste.LireAsync($"""
                SELECT h.INTRPR_ID_INTRPR,
                       {LectureCloture.NomDestinataire(colonnes, "h.INTRPR_CIVILITE", "h.INTRPR_NOM", LectureCloture.Colonne(colonnes, "v2.INTERVENANT_PC_REPER", "h", "INTRPR_COMPLEMENT_NOM"))} AS Nom,
                       {LectureCloture.Colonne(colonnes, "v2.INTERVENANT_PC_REPER", "h", "INTRPR_ID_ADRBS")} AS Adresse
                FROM v2.INTERVENANT_PC_REPER AS h WHERE h.INTRPR_QUALIF_PROFESSION = 'HUI'
                """, ct))
                while (await r.ReadAsync(ct))
                    repertoireHuissiers[Convert.ToInt32(r["INTRPR_ID_INTRPR"], CultureInfo.InvariantCulture)] =
                        (FormeLigne.Texte(r, "Nom"), r["Adresse"] is DBNull ? null : Convert.ToInt32(r["Adresse"], CultureInfo.InvariantCulture));

        // LA GRILLE D'ENRÔLEMENT (ultDGVEnrolement, :311-409 ; LoadDGVEnrolement, :760-858) : une ligne par liquidateur des PC cochées, par
        // nom ; sa date et son heure d'audience (l'audience lue comme la grille, :1180-1369), son type de classement (défaut CLOT_SO_TYPECLA,
        // :826-828), son heure d'appel et, en mode huissier, son « Huissier si vide dans la liste du haut ». Les erreurs de « Verif Tableau
        // Enrolement » puis de « Verif Huissier » (:1689-1726) sont rendues ensemble, comme la liste d'erreurs de RIG v2.
        var classementDefaut = await ReglageAsync(geste, "CLOT_SO_TYPECLA", ct);
        var grille = new Dictionary<string, LigneGrille>(StringComparer.Ordinal);
        var erreurs = new List<string>();
        foreach (var liquidateur in aEnroler.Select(p => p.Liquidateur).Distinct().Order(StringComparer.Ordinal))
        {
            string Champ(string champ) => Saisi(GesteEcran.Cle(liquidateur, champ));
            (int Id, string Libelle, int Compositions, int? Composition)? audience = null;
            if (Champ(RoutesCloture.ChampDateAudience).Length == 0) erreurs.Add(SansAudience + liquidateur);
            else
            {
                if (AudiencesV2.Date(Champ(RoutesCloture.ChampDateAudience)) is not { } dateAudience)
                    return IssueGeste.Refuser($"« {RoutesCloture.ChampDateAudience} » du liquidateur {liquidateur} : date illisible ({Champ(RoutesCloture.ChampDateAudience)}).");
                var heureAudience = Champ(RoutesCloture.ChampHeureAudience) is { Length: > 0 } ha ? ha : null;
                var audiences = await AudiencesDuJourAsync(geste, dateAudience, heureAudience, ct);
                var criteres = $"le {dateAudience:dd/MM/yyyy}{(heureAudience is null ? "" : $" à {heureAudience}")}";
                if (audiences.Count == 0)
                    return IssueGeste.Refuser($"Aucune audience {criteres} dans la base du greffe (liquidateur {liquidateur}) : RIG v2 ouvre alors la création " +
                                              "d'audience (PROC_AUDIENCE, OPE_SELECT_PC.cs:1317-1344), un autre écran que la V3 ne reprend pas ici. Rien n'est enregistré.");
                if (audiences.Count > 1)
                    return IssueGeste.Refuser($"{audiences.Count} audiences correspondent au(x) critère(s), veuillez lancer la recherche. " +
                                              $"Précisez « {RoutesCloture.ChampHeureAudience} » du liquidateur {liquidateur} ({criteres}).");
                audience = audiences[0];
            }
            var classement = Champ(RoutesCloture.ChampClassement) is { Length: > 0 } tc ? tc : classementDefaut;
            if (classement.Length == 0)
                erreurs.Add("En enrôlement sur SO, vous devez spécifier un type de classement pour les audiences selectionnées pour le liquidateur " + liquidateur);
            else if (await RelancesRsurv.Scalaire(geste, "SELECT R_TYPECLASSE_VALEUR FROM v2.TYPE_CLASSEMENT WHERE R_TYPECLASSE_VALEUR = @t", ct,
                                                  new SqlParameter("@t", classement)) is null or DBNull)
                return IssueGeste.Refuser($"Le type de classement « {classement} » du liquidateur {liquidateur} n'est pas dans la base du greffe.");
            var heureAppel = Champ(RoutesCloture.ChampHeureAppel) is { Length: > 0 } hp ? hp : null;
            if (heureAppel is { Length: > 5 })
                return IssueGeste.Refuser($"« {RoutesCloture.ChampHeureAppel} » du liquidateur {liquidateur} : cinq caractères au plus (« 09:30 »).");
            // L'huissier de la ligne : un huissier du répertoire ; RIG v2 lève sinon (:1959-1960).
            int? huissier = null;
            if (parHuissier && Champ(RoutesCloture.ChampHuissier) is { Length: > 0 } saisi)
            {
                if (!int.TryParse(saisi, NumberStyles.None, CultureInfo.InvariantCulture, out var idHuissier) || !repertoireHuissiers.ContainsKey(idHuissier))
                    return IssueGeste.Refuser("L'huissier n'a pas été trouvé bien que renseigné dans la combobox. Veuillez contacter AMITEL. " +
                                              $"(« {saisi} », liquidateur {liquidateur} : pas un huissier du répertoire du greffe.) Rien n'est enregistré.");
                huissier = idHuissier;
            }
            grille[liquidateur] = new LigneGrille(liquidateur, audience is { } a ? new AudienceChoisie(a.Id, a.Libelle, a.Compositions, a.Composition) : null,
                                                  classement, heureAppel, huissier);
        }
        // « Verif Huissier » (:1711-1726) : une ligne sans huissier dont une PC cochée n'en a pas.
        if (parHuissier)
            foreach (var ligne in grille.Values.Where(l => l.Huissier is null && aEnroler.Any(p => p.Liquidateur == l.Liquidateur && p.Huissier is null)))
                erreurs.Add($"Certaines affaires du liquidateur {ligne.Liquidateur} n'ont pas d'huissier renseigné. Vous devez renseigner le champ " +
                            $"'{RoutesCloture.ChampHuissier}' pour le liquidateur {ligne.Liquidateur}.");
        if (erreurs.Count > 0) return IssueGeste.Refuser($"{string.Join(" ", erreurs)} Rien n'est enregistré.");
        if (string.Equals(Saisi(RoutesCloture.ChampFacturer), "oui", StringComparison.OrdinalIgnoreCase) && aEnroler.Any(p => !p.AuForfait)
            && await EvenementsProcedureV2.FactureNonRepriseAsync(geste, new EditionsEvenementV2.Instance(0, "", null, code.Nature, code.NatAffPart, acte),
                                                                   codeEve, "l'enrôlement sur saisine d'office", ct) is { } facture)
            return IssueGeste.Refuser(facture);

        // Les civilités, ôtées du début de la désignation du défendeur (Instance.cs:1451-1457).
        var civilites = new List<string>();
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CIVILITE')", ct) is int)
            await using (var r = await geste.LireAsync("SELECT R_CIVILITE_DEVELOPPE_EDIT, R_CIVILITE_SIMPLIFIE_EDIT FROM v2.CIVILITE ORDER BY R_CIVILITE_VALEUR", ct))
                while (await r.ReadAsync(ct))
                    foreach (var c in new[] { FormeLigne.Texte(r, "R_CIVILITE_DEVELOPPE_EDIT"), FormeLigne.Texte(r, "R_CIVILITE_SIMPLIFIE_EDIT") })
                        if (c.Length > 0) civilites.Add(c);

        var jour = geste.Maintenant.Date;
        var traces = new List<TraceGeste>();
        var bilans = new List<EditionsEvenement.Bilan>();
        var faites = new List<string>();
        var instances = new List<string>();
        foreach (var pc in aEnroler)
        {
            var (role, refusRole) = await CreationV2.NumeroAsync(geste, code.TypeNumRole, geste.Maintenant.Year, ct);
            if (role is null) return IssueGeste.Refuser($"{refusRole} Rien n'est enregistré.");
            var (repertoire, refusRep) = await CreationV2.NumeroAsync(geste, "JGAFF", geste.Maintenant.Year, ct);
            if (repertoire is null) return IssueGeste.Refuser($"{refusRep} Rien n'est enregistré.");
            // La désignation du défendeur PC (Instance.cs:1437-1463) : le nom du débiteur principal s'il y a d'autres débiteurs, sinon le nom de l'affaire.
            var autres = debiteursAutres.GetValueOrDefault(pc.Id) ?? [];
            var defendeur = autres.Count > 0 ? pc.DebiteurPrincipal ?? pc.Nom : pc.Nom;
            foreach (var c in civilites)
                if (defendeur.StartsWith(c, StringComparison.Ordinal)) defendeur = defendeur[c.Length..].Trim();
            var nom = CreationV2.NomCourant(demandeur, defendeur);

            var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
            var instance = await CreationV2.InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN", new Dictionary<string, object?>
            {
                ["INSTN_ID_AFFRE"] = affaire, ["INSTN_ID_PRCLL"] = pc.Id, ["INSTN_CODE_AFFAIRE"] = code.Valeur, ["INSTN_NATURE_AFFAIRE"] = code.Nature,
                ["INSTN_NAT_AFF_PART"] = code.NatAffPart, ["INSTN_CODE_ACTE_PROCE"] = acte, ["INSTN_DATE_ACTE"] = jour, ["INSTN_DATE_SAISINE_GREFFE"] = jour,
                ["INSTN_DATE_ENROLEMENT"] = jour, ["INSTN_TYPE_INSTANCE"] = code.TypeInstance, ["INSTN_ETAT_INSTANCE"] = "0", ["INSTN_ETAT_INFO"] = "1",
                ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire, ["INSTN_NOM_COURANT"] = nom,
                ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            }, ct);
            // Les parties (Instance.cs:1437-1489) : le demandeur ; le défendeur PC (ordre 1) ; un défendeur par autre débiteur (ordre 2, 3...),
            // avec son adresse, son dossier, son non-inscrit et son répertoire (RIG v2 : une partie par débiteur, LiaisonEntiteOrigine = le débiteur).
            var parties = new List<(string Civilite, string Designation, string Qualif, short Ordre, int? Adresse, int? Dossier, int? NonInscrit, int? Repertoire)>
            {
                (civiliteDemandeur, demandeur, "D", 1, null, null, null, null),
                ("PM", defendeur, "F", 1, pc.Adresse, pc.Dossier, pc.NonInscrit, pc.Repertoire),
            };
            for (var i = 0; i < autres.Count; i++)
            {
                var nomAutre = autres[i].Nom;
                foreach (var civ in civilites)
                    if (nomAutre.StartsWith(civ, StringComparison.Ordinal)) nomAutre = nomAutre[civ.Length..].Trim();
                parties.Add(("PM", nomAutre, "F", (short)(i + 2), autres[i].Adresse, autres[i].Dossier, autres[i].NonInscrit, autres[i].Repertoire));
            }
            foreach (var (civilite, designation, qualif, ordre, adresseP, dossierP, nonInscritP, repertoireP) in parties)
                await CreationV2.InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", new Dictionary<string, object?>
                {
                    ["PRT_ID_INSTN"] = instance, ["PRT_NUM_ORDRE"] = ordre, ["PRT_CIVILITE"] = civilite, ["PRT_DESIGNATION"] = designation,
                    ["PRT_NOM"] = designation, ["PRT_QUALIF_PARTIE"] = qualif, ["PRT_EDITION_JUGEMENT"] = "D", ["PRT_MANDATAIRE_EDITION_JUGEMENT"] = "D",
                    ["PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT"] = "D", ["PRT_ID_ADRBS"] = adresseP, ["PRT_ID_DSRCS"] = dossierP,
                    ["PRT_ID_NINSC"] = nonInscritP, ["PRT_ID_RPRTR"] = repertoireP,
                }, ct);

            var idInstance = instance.ToString(CultureInfo.InvariantCulture);
            var (idDemande, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessusEnrolement,
                new EditionsV2.ObjetDemande(affaire, nom, role, $"{role} {repertoire}", VerrouDemandeV2.SequenceurInstance, idInstance), ct);
            if (refus is not null) return IssueGeste.Refuser($"{refus} Rien n'est enregistré.");
            // L'appel à l'audience de la ligne de SON liquidateur (« enrolRow.Cells["colLiquidateur"] == PCrow.rowTraite… », :1841-1866).
            var ligne = grille[pc.Liquidateur];
            var audience = ligne.Audience!;
            traces.Add(await EcrivainRetourAudience.InsererAppelAsync(geste, instance, role, 1, audience.Id,
                                                                     audience.Compositions == 1 ? audience.Composition : null, ligne.Classement, audience.Libelle, ct));
            if (ligne.HeureAppel is not null)
                await geste.EcrireAsync("UPDATE v2.APPEL_AFFAIRE SET APPAF_HEURE_APPEL = @h WHERE APPAF_ID_INSTN = @i AND APPAF_NUM_ORDRE = 1", ct,
                    new SqlParameter("@h", ligne.HeureAppel), new SqlParameter("@i", instance));
            var convocation = await EvenementsProcedureV2.SurvenuAsync(geste, instance, codeEve, jour, avecFutur: true, ct);
            foreach (var (sequenceur, valeur) in new[] { (LecteurProceduresCollectives.SequenceurPc, EditionsV2.Texte(pc.Id)),
                                                         (SequenceurEvenement, convocation.IdSurvenu.ToString(CultureInfo.InvariantCulture)) })
                await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
                {
                    ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = sequenceur, ["DSSDM_VALEUR_SEQUENCEUR"] = valeur,
                }, ct);
            // « Remplaçement de l'Huissier dans les destinataires » (OPE_SELECT_PC.cs:1951-1984), en mode huissier. L'huissier de la PC, répertorié,
            // REMPLACE tous les « HUI » de sa liste (sa fiche ; DestinatairesEditionsLot2.cs:1244-1250 : RemoveAll par code puis ajout). Un huissier
            // NON répertorié ne remplace rien (OPE_SELECT_PC.cs:1955, « NON_REPERTORIE ») : la convocation va alors à CHAQUE « HUI » de la PC
            // (ListePcAsync). Une PC sans huissier prend celui de la ligne de son liquidateur (:1930-1934, grille).
            EditionsEvenement.Remplacant? huissier = !parHuissier ? null
                : pc.HuissierRepertorie is { } idPc && repertoireHuissiers.TryGetValue(idPc, out var fiche) ? new("HUI", "", fiche.Nom, fiche.Adresse)
                : pc.Huissier is not null ? null
                : ligne.Huissier is { } idLigne ? new("HUI", "", repertoireHuissiers[idLigne].Nom, repertoireHuissiers[idLigne].Adresse)
                : null;
            bilans.Add(await EditionsEvenement.CreerAsync(geste, idDemande, numero, convocation.IdSurvenu, ct, huissier is null ? null : [huissier]));

            // Le 4CLO de la PC survenu (:1881-1886) : le premier évènement 4CLO futur seul.
            var examen = await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE
                WHERE EVNPR_ID_PRCLL = @pc AND EVNPR_CODE_EVE_PRO LIKE '4CLO%' AND EVNPR_SURVENU = 0 AND EVNPR_DELAI_EXPIRE = 0
                ORDER BY EVNPR_NUM_ORDRE, EVNPR_ID_EVNPR
                """, ct, new SqlParameter("@pc", pc.Id)) as int?;
            if (examen is { } idExamen)
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_DATE = @d, EVNPR_SURVENU = 1 WHERE EVNPR_ID_EVNPR = @e", ct,
                    new SqlParameter("@d", jour), new SqlParameter("@e", idExamen));

            faites.Add($"{role} (PC {pc.Numero}, {pc.Liquidateur}) appelée à l'{audience.Libelle} (classement {ligne.Classement}" +
                       $"{(ligne.HeureAppel is null ? "" : $", appel à {ligne.HeureAppel}")}){(huissier is null ? "" : $", huissier {huissier.Designation}")}");
            instances.Add(idInstance);
            traces.Add(new TraceGeste("affaire", $"l'instance {role}", idInstance, "a cree", null, new
            {
                NumeroRole = role, Repertoire = repertoire, Pc = pc.Numero, NomCourant = nom, CodeAffaire = code.Valeur, Demande = numero,
                Liquidateur = pc.Liquidateur, Audience = audience.Libelle, TypeClassement = ligne.Classement, HeureAppel = ligne.HeureAppel,
                Convocation = codeEve, IdConvocation = convocation.IdSurvenu, Huissier = huissier?.Designation, Examen4Clo = examen,
            }));
        }

        // LE RÉCAPITULATIF DES ENRÔLEMENTS (RecapitulatifSaisine, :2323-2349, appelé en tête des éditions, :1919) : un document Word du
        // paramètre CLOT_RECAP sur la demande du processus (Processus.demande : une demande « CLOT » validée, comme les récapitulatifs de
        // RIG_DEV, demandes 7036654 et 5362814, lues le 28/11/2026), dans la file des éditions (EditionsV2.DemandeEditionWordAsync, décision du
        // lot 1). Sans paramètre, RIG v2 avertit et enrôle quand même (:2345-2347) ; un paramètre sans maquette le fait lever (refus).
        var (idProcessus, numeroProcessus, refusProcessus) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus, null, ct);
        if (refusProcessus is not null) return IssueGeste.Refuser($"{refusProcessus} Rien n'est enregistré.");
        string recapitulatif;
        if (await EditionsV2.ParametreAsync(geste, ParametreRecapitulatif, ct) is null)
            recapitulatif = " Attention ! Impossible de générer le récapitulatif des enrôlements car aucun paramètre d'édition n'y est rattaché. " +
                            $"Veuillez contacter Amitel. Code : {ParametreRecapitulatif}";
        else
        {
            var (idRecapitulatif, refusRecapitulatif) = await EditionsV2.DemandeEditionWordAsync(geste, idProcessus, ParametreRecapitulatif, ct);
            if (refusRecapitulatif is not null) return IssueGeste.Refuser($"{refusRecapitulatif} Rien n'est enregistré.");
            recapitulatif = $" Récapitulatif des {faites.Count} enrôlement(s) ({ParametreRecapitulatif}) dans la file des éditions, demande {numeroProcessus}.";
            traces.Add(new TraceGeste("demande", "le récapitulatif des enrôlements sur saisine d'office", EditionsV2.Texte(idRecapitulatif), "a cree", null,
                new { Parametre = ParametreRecapitulatif, Demande = numeroProcessus, Enrolements = faites.Count }));
        }

        var message = $"Enrôlement sur saisine d'office : {faites.Count} instance(s) de clôture créée(s) : {string.Join(" ; ", faites)}. Convocation " +
                      $"{codeEve} du {jour:dd/MM/yyyy}, examen de clôture (4CLO) survenu.{EditionsEvenement.Message(bilans)}{recapitulatif}";
        if (decochees.Count > 0) message += " " + string.Join(" ", decochees);
        return IssueGeste.Ecrit(message, [.. instances], [.. traces]);
    }

    /// <summary>Le code affaire d'un enrôlement sur requête (CLOT_CODE_AFFAIRE, FCLOT sur RIG_DEV) : son type de rôle, son type d'instance, sa nature
    /// et son acte (null : la ligne les saisit), ses évènements créés (R_CODEAFFAIR_CODE_EVE_PRO_CREA, séparés par « ; »).</summary>
    private sealed record CodeRequete(string Valeur, string TypeNumRole, string TypeInstance, string? Nature, string? Acte, string NatAffPart,
                                      IReadOnlyList<string> Evenements);

    /// <summary>Une PC cochée de l'enrôlement sur requête : la PC (son compte, son forfait), sa désignation de défendeur et son adresse, son dossier,
    /// son non-inscrit et son répertoire (la partie F de RIG v2), et sa date de référence de facturation.</summary>
    private sealed record PcRequete(DepotsPcV2.Pc Pc, string? DebiteurPrincipal, int? Adresse, int? Dossier, int? NonInscrit, int? Repertoire,
                                    DateTime DateReference);

    /// <summary>La ligne validée d'une PC : son requérant, son acte et sa nature (saisis ou du code), son audience, son classement, son heure
    /// d'appel, et si la PC est facturée à l'enrôlement.</summary>
    private sealed record LigneRequete(string Requerant, string Acte, string Nature, (int Id, string Libelle, int Compositions, int? Composition) Audience,
                                       string Classement, string? HeureAppel, bool Facturer);

    /// <summary>
    /// L'ENRÔLEMENT SUR REQUÊTE, PAR LOT (une ligne par PC cochée) : le mode 2 de RIG v2 (eModeCloture.ENROLEMENT_SUR_REQUETE, OPE_EXAMEN_CLOT.cs:76-80).
    /// SOURCE : 2-3 Enrolement Requete\OPE_ENROLEMENT_REQUETE.cs (ValidationUnitaire, :540-880 ; l'instance de la requête, :150-172 : code affaire
    /// CLOT_CODE_AFFAIRE, nature du code si elle y est, sinon celle que l'agent choisit : OPE_INSTANCE.cs:594-596). MODÈLE : RIG_DEV, instance
    /// 498349 (FCLOT, nature EXAMCLOT, acte QAD, type 08), sa demande EF 7036657 sur les séquenceurs 2J et 2P (sans 2V), l'évènement NGFREQ survenu
    /// (EVENEMENT_PROCEDURE, pièce numérisée), une partie D (requérant) et une F (la PC), un appel à l'audience (APPEL_AFFAIRE). Lu le 07/12/2026.
    /// CONTRÔLES, AVANT toute écriture, PAR LIGNE : une erreur est un champ rouge sur sa PC (IssueGeste.Champ, section = n° interne de la PC) ou une
    /// ligne rouge (IssueGeste.Ligne) ; rien n'est enregistré tant qu'une ligne échoue :
    ///   - le code affaire CLOT_CODE_AFFAIRE est paramétré, ses évènements de création existent dans CODE_EVE_PRO ;
    ///   - chaque PC cochée est une PC de la grille (LectureCloture.AExaminer) ; une PC verrouillée est décochée (comme le mode 1) ;
    ///   - le REQUÉRANT est saisi (la partie « D » : RIG v2 ouvre le choix des parties, :412-433) ; l'ACTE de saisine et la NATURE, s'ils ne sont pas
    ///     portés par le code affaire, sont saisis et doivent exister dans la base du greffe ;
    ///   - l'AUDIENCE de la ligne : une date, et une seule audience du jour (la même règle que le mode 1, AudiencesDuJourAsync) ; le type de
    ///     classement (défaut CLOT_SO_TYPECLA), l'heure d'appel (cinq caractères au plus) ;
    ///   - FACTURATION « oui » sur une PC hors forfait : la PC a un compte client (compte PC) ; ses articles se calculent et se tarifent (la
    ///     facture est préparée AVANT l'écriture de la demande, EcrireAsync après : le modèle EcrivainComptesAnnuels).
    /// ÉCRIT, PAR PC (dans la transaction du geste) : l'affaire et l'INSTANCE (rôle de la série du code, répertoire JGAFF, « requérant # défendeur ») ;
    /// les PARTIES ; la DEMANDE « EF » validée sur 2J (instance) et 2P (PC) ; l'APPEL n° 1 à l'audience (et son heure d'appel) ; l'évènement de création
    /// du code (NGFREQ) survenu du jour ; le 4CLO de la PC survenu ; la FACTURE au compte PC (date de référence de la PC, n° de PC en référence).
    /// NON REPRIS (nommés) : la fiche d'instance et l'émission de la pièce numérisée de la requête (RIG_DEV : DEMANDE_EDITION de la demande 7036657)
    /// et la numérisation de la pièce (opE_SCAN1) ; le requérant pris par son nom, sans le répertoire (ultDemandeur) ; la convocation : elle se fait
    /// à part, dans le mode « Convocations à imprimer » (ConvoquerRequetesAsync), comme sur RIG_DEV.
    /// TRACE : famille « affaire », « a cree » une par instance ; famille « facture » quand une facture est écrite.
    /// </summary>
    public static async Task<IssueGeste> EnrolerRequetesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = new List<int>();
        foreach (var texte in geste.Demande.Ids)
        {
            if (!int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser($"« {texte} » n'est pas l'identifiant d'une procédure collective.");
            if (!ids.Contains(id)) ids.Add(id);
        }
        if (ids.Count == 0) return IssueGeste.Refuser(AucuneSelection);
        string Saisi(string champ) => geste.Demande.Valeurs.GetValueOrDefault(champ)?.Trim() ?? "";
        string Ligne(int idPc, string champ) => Saisi(GesteEcran.Cle(idPc.ToString(CultureInfo.InvariantCulture), champ));
        const string Paramjud = "Veuillez vous rendre en PARAMJUD afin de finaliser les paramétrages du CLOT.";

        // Le code affaire de la requête (CLOT_CODE_AFFAIRE) et ses évènements de création.
        var valeurCode = await ReglageAsync(geste, LectureCloture.CodeAffaire.Code, ct);
        CodeRequete? code = null;
        if (valeurCode.Length > 0)
            await using (var r = await geste.LireAsync("""
                SELECT R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_CODE_ACTE_PRO,
                       R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c
                """, ct, new SqlParameter("@c", valeurCode)))
                if (await r.ReadAsync(ct))
                {
                    string? T(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } s ? s : null;
                    var evenements = (T("R_CODEAFFAIR_CODE_EVE_PRO_CREA") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    code = new CodeRequete(T("R_CODEAFFAIR_VALEUR")!, T("R_CODEAFFAIR_TYPE_NUM_ROLE") ?? "", T("R_CODEAFFAIR_TYPE_INSTANCE") ?? "",
                                           T("R_CODEAFFAIR_NATURE_AFF"), T("R_CODEAFFAIR_CODE_ACTE_PRO"), T("R_CODEAFFAIR_NAT_AFF_PART") ?? "0A", evenements);
                }
        if (code is null) return IssueGeste.Refuser($"Le code affaire n'a pas été paramétré. {Paramjud}");
        if (code.TypeInstance.Length == 0 || code.TypeNumRole.Length == 0)
            return IssueGeste.Refuser($"Le code affaire {code.Valeur} n'a pas de type d'instance ou de série de rôle paramétré. {Paramjud}");
        if (code.Evenements.Count == 0)
            return IssueGeste.Refuser($"Le code affaire {code.Valeur} n'a pas d'évènement de création (R_CODEAFFAIR_CODE_EVE_PRO_CREA) : " +
                                      "RIG v2 n'écrit alors aucune requête. Rien n'est enregistré.");
        foreach (var codeEve in code.Evenements)
            if (await RelancesRsurv.Scalaire(geste, "SELECT R_CODEEVEPRO_VALEUR FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct,
                                             new SqlParameter("@c", codeEve)) is null or DBNull)
                return IssueGeste.Refuser($"L'évènement de création « {codeEve} » du code affaire {code.Valeur} n'est pas dans la base du greffe. Rien n'est enregistré.");

        // Les PC cochées : de la grille, non verrouillées (:1667-1683), avec leur désignation et leur adresse de défendeur.
        var aEnroler = new List<PcRequete>();
        var decochees = new List<string>();
        var idsPc = new List<int>();
        var erreurs = new List<ChampEnErreur>();
        var civilites = new List<string>();
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CIVILITE')", ct) is int)
            await using (var r = await geste.LireAsync("SELECT R_CIVILITE_DEVELOPPE_EDIT, R_CIVILITE_SIMPLIFIE_EDIT FROM v2.CIVILITE ORDER BY R_CIVILITE_VALEUR", ct))
                while (await r.ReadAsync(ct))
                    foreach (var c in new[] { FormeLigne.Texte(r, "R_CIVILITE_DEVELOPPE_EDIT"), FormeLigne.Texte(r, "R_CIVILITE_SIMPLIFIE_EDIT") })
                        if (c.Length > 0) civilites.Add(c);
        foreach (var id in ids)
        {
            string? numero = null, debiteurPrincipal = null;
            int? adresse = null, dossier = null, nonInscrit = null, repertoire = null;
            await using (var r = await geste.LireAsync($"""
                SELECT p.PRCLL_NUM_PC, p.PRCLL_NOM_DEBITEUR_PRINCIPAL, p.PRCLL_ID_ADRBS, p.PRCLL_ID_DSRCS, p.PRCLL_ID_NINSC, p.PRCLL_ID_RPRTR
                FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @id AND {LectureCloture.AExaminer}
                """, ct, new SqlParameter("@id", id)))
                if (await r.ReadAsync(ct))
                {
                    numero = FormeLigne.Texte(r, "PRCLL_NUM_PC").Trim();
                    debiteurPrincipal = FormeLigne.Texte(r, "PRCLL_NOM_DEBITEUR_PRINCIPAL").Trim() is { Length: > 0 } d ? d : null;
                    adresse = EntierOuNul(r, "PRCLL_ID_ADRBS"); dossier = EntierOuNul(r, "PRCLL_ID_DSRCS");
                    nonInscrit = EntierOuNul(r, "PRCLL_ID_NINSC"); repertoire = EntierOuNul(r, "PRCLL_ID_RPRTR");
                }
            if (numero is null || await DepotsPcV2.TrouverAsync(geste, numero, ct) is not { } pc)
                return IssueGeste.Refuser($"La procédure collective {id} n'est pas dans la sélection de la clôture (PC du greffe, non clôturée, " +
                                          "avec un examen de clôture à venir, sans instance de clôture) : rien n'est enregistré.");
            if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Procédure collective", LecteurProceduresCollectives.SequenceurPc,
                                                 EditionsV2.Texte(id), ct) is { } verrou)
            {
                decochees.Add($"La PC n°{pc.Numero} a été décochée car verrouillée : {verrou}");
                continue;
            }
            var dateReference = (await DepotsPcV2.ContexteAsync(geste, pc, ct)).DateReference;
            aEnroler.Add(new PcRequete(pc, debiteurPrincipal, adresse, dossier, nonInscrit, repertoire, dateReference));
            idsPc.Add(id);
        }
        if (aEnroler.Count == 0) return IssueGeste.Refuser(string.Join(" ", [.. decochees, AucuneSelection]));

        // Les lignes : une par PC, contrôlées champ par champ (aucune écriture avant la fin des contrôles).
        var debiteursAutres = await DebiteursAutresAsync(geste, idsPc, ct);
        var classementDefaut = await ReglageAsync(geste, "CLOT_SO_TYPECLA", ct);
        var lignes = new Dictionary<int, LigneRequete>();
        var facturation = Saisi(RoutesCloture.ChampFacturer).Equals("oui", StringComparison.OrdinalIgnoreCase);
        foreach (var pc in aEnroler)
        {
            var cle = pc.Pc.Id.ToString(CultureInfo.InvariantCulture);
            void Champ(string libelle, string message) => erreurs.Add(IssueGeste.Champ(cle, libelle, message));
            var requerant = Ligne(pc.Pc.Id, RoutesCloture.ChampRequerant);
            if (requerant.Length == 0) Champ(RoutesCloture.ChampRequerant, $"Saisissez le requérant de la requête de la PC {pc.Pc.Numero}.");
            var acte = code.Acte ?? Ligne(pc.Pc.Id, RoutesCloture.ChampActe);
            if (acte.Length == 0) Champ(RoutesCloture.ChampActe, "Saisissez l'acte de saisine de la requête (le code affaire n'en porte pas).");
            else if (await RelancesRsurv.Scalaire(geste, "SELECT R_CODEACTEPR_VALEUR FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_VALEUR = @a", ct,
                                                  new SqlParameter("@a", acte)) is null or DBNull)
                Champ(RoutesCloture.ChampActe, $"L'acte de saisine « {acte} » n'est pas dans la base du greffe.");
            var nature = code.Nature ?? Ligne(pc.Pc.Id, RoutesCloture.ChampNature);
            if (nature.Length == 0) Champ(RoutesCloture.ChampNature, "Choisissez la nature d'affaire de la requête (le code affaire n'en porte pas).");
            else if (await RelancesRsurv.Scalaire(geste, "SELECT R_NATUREAFFA_VALEUR FROM v2.NATURE_AFFAIRE WHERE R_NATUREAFFA_VALEUR = @n", ct,
                                                  new SqlParameter("@n", nature)) is null or DBNull)
                Champ(RoutesCloture.ChampNature, $"La nature d'affaire « {nature} » n'est pas dans la base du greffe.");

            (int Id, string Libelle, int Compositions, int? Composition)? audience = null;
            var dateTexte = Ligne(pc.Pc.Id, RoutesCloture.ChampDateAudience);
            var heureAudience = Ligne(pc.Pc.Id, RoutesCloture.ChampHeureAudience) is { Length: > 0 } ha ? ha : null;
            if (dateTexte.Length == 0) Champ(RoutesCloture.ChampDateAudience, "Saisissez la date de l'audience de la requête.");
            else if (AudiencesV2.Date(dateTexte) is not { } dateAudience) Champ(RoutesCloture.ChampDateAudience, $"Date illisible : « {dateTexte} ».");
            else
            {
                var trouvees = await AudiencesDuJourAsync(geste, dateAudience, heureAudience, ct);
                var criteres = $"le {dateAudience:dd/MM/yyyy}{(heureAudience is null ? "" : $" à {heureAudience}")}";
                if (trouvees.Count == 0)
                    Champ(RoutesCloture.ChampDateAudience, $"Aucune audience {criteres} dans la base du greffe : RIG v2 ouvre alors la création d'audience (un autre écran).");
                else if (trouvees.Count > 1)
                    Champ(RoutesCloture.ChampHeureAudience, $"{trouvees.Count} audiences correspondent {criteres} : précisez « {RoutesCloture.ChampHeureAudience} ».");
                else audience = trouvees[0];
            }
            var classement = Ligne(pc.Pc.Id, RoutesCloture.ChampClassement) is { Length: > 0 } tc ? tc : classementDefaut;
            if (classement.Length == 0) Champ(RoutesCloture.ChampClassement, "Saisissez le type de classement de l'audience.");
            else if (await RelancesRsurv.Scalaire(geste, "SELECT R_TYPECLASSE_VALEUR FROM v2.TYPE_CLASSEMENT WHERE R_TYPECLASSE_VALEUR = @t", ct,
                                                  new SqlParameter("@t", classement)) is null or DBNull)
                Champ(RoutesCloture.ChampClassement, $"Le type de classement « {classement} » n'est pas dans la base du greffe.");
            var heureAppel = Ligne(pc.Pc.Id, RoutesCloture.ChampHeureAppel) is { Length: > 0 } hp ? hp : null;
            if (heureAppel is { Length: > 5 }) Champ(RoutesCloture.ChampHeureAppel, "Cinq caractères au plus (« 09:30 »).");

            var facturer = facturation && !pc.Pc.Forfait;
            if (facturer && pc.Pc.IdClient is null)
                erreurs.Add(IssueGeste.Ligne(cle, $"La procédure {pc.Pc.Numero} n'a pas de compte client (compte PC) : sa facture d'enrôlement ne peut pas être écrite."));

            if (audience is { } a && requerant.Length > 0 && acte.Length > 0 && nature.Length > 0 && classement.Length > 0)
                lignes[pc.Pc.Id] = new LigneRequete(requerant, acte, nature, a, classement, heureAppel, facturer);
        }
        if (erreurs.Count > 0)
            return IssueGeste.Refuser($"{erreurs.Count} point(s) à corriger sur {aEnroler.Count} PC : rien n'est enregistré.", erreurs);

        // L'ÉCRITURE, PC par PC, dans la transaction du geste.
        var jour = geste.Maintenant.Date;
        var traces = new List<TraceGeste>();
        var faites = new List<string>();
        var instances = new List<string>();
        foreach (var pc in aEnroler)
        {
            var ligne = lignes[pc.Pc.Id];
            var cle = pc.Pc.Id.ToString(CultureInfo.InvariantCulture);
            var (role, refusRole) = await CreationV2.NumeroAsync(geste, code.TypeNumRole, geste.Maintenant.Year, ct);
            if (role is null) return IssueGeste.Refuser($"{refusRole} Rien n'est enregistré.");
            var (repertoire, refusRep) = await CreationV2.NumeroAsync(geste, "JGAFF", geste.Maintenant.Year, ct);
            if (repertoire is null) return IssueGeste.Refuser($"{refusRep} Rien n'est enregistré.");
            // La désignation du défendeur PC (Instance.cs:1437-1463), sans sa civilité en tête.
            var autres = debiteursAutres.GetValueOrDefault(pc.Pc.Id) ?? [];
            var defendeur = autres.Count > 0 ? pc.DebiteurPrincipal ?? pc.Pc.Nom : pc.Pc.Nom;
            foreach (var c in civilites)
                if (defendeur.StartsWith(c, StringComparison.Ordinal)) defendeur = defendeur[c.Length..].Trim();
            var nom = CreationV2.NomCourant(ligne.Requerant, defendeur);

            var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
            var instance = await CreationV2.InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN", new Dictionary<string, object?>
            {
                ["INSTN_ID_AFFRE"] = affaire, ["INSTN_ID_PRCLL"] = pc.Pc.Id, ["INSTN_CODE_AFFAIRE"] = code.Valeur, ["INSTN_NATURE_AFFAIRE"] = ligne.Nature,
                ["INSTN_NAT_AFF_PART"] = code.NatAffPart, ["INSTN_CODE_ACTE_PROCE"] = ligne.Acte, ["INSTN_DATE_ACTE"] = jour, ["INSTN_DATE_SAISINE_GREFFE"] = jour,
                ["INSTN_DATE_ENROLEMENT"] = jour, ["INSTN_TYPE_INSTANCE"] = code.TypeInstance, ["INSTN_ETAT_INSTANCE"] = "0", ["INSTN_ETAT_INFO"] = "1",
                ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire, ["INSTN_NOM_COURANT"] = nom,
                ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            }, ct);
            // Les parties : le requérant (D, ordre 1, personne morale : RIG_DEV, PRT_CIVILITE « PM ») ; le défendeur PC (F, ordre 1) ; un F par autre débiteur.
            var parties = new List<(string Civilite, string Designation, string Qualif, short Ordre, int? Adresse, int? Dossier, int? NonInscrit, int? Repertoire)>
            {
                ("PM", ligne.Requerant, "D", 1, null, null, null, null),
                ("PM", defendeur, "F", 1, pc.Adresse, pc.Dossier, pc.NonInscrit, pc.Repertoire),
            };
            for (var i = 0; i < autres.Count; i++)
            {
                var nomAutre = autres[i].Nom;
                foreach (var civ in civilites)
                    if (nomAutre.StartsWith(civ, StringComparison.Ordinal)) nomAutre = nomAutre[civ.Length..].Trim();
                parties.Add(("PM", nomAutre, "F", (short)(i + 2), autres[i].Adresse, autres[i].Dossier, autres[i].NonInscrit, autres[i].Repertoire));
            }
            foreach (var (civilite, designation, qualif, ordre, adresseP, dossierP, nonInscritP, repertoireP) in parties)
                await CreationV2.InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", new Dictionary<string, object?>
                {
                    ["PRT_ID_INSTN"] = instance, ["PRT_NUM_ORDRE"] = ordre, ["PRT_CIVILITE"] = civilite, ["PRT_DESIGNATION"] = designation,
                    ["PRT_NOM"] = designation, ["PRT_QUALIF_PARTIE"] = qualif, ["PRT_EDITION_JUGEMENT"] = "D", ["PRT_MANDATAIRE_EDITION_JUGEMENT"] = "D",
                    ["PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT"] = "D", ["PRT_ID_ADRBS"] = adresseP, ["PRT_ID_DSRCS"] = dossierP,
                    ["PRT_ID_NINSC"] = nonInscritP, ["PRT_ID_RPRTR"] = repertoireP,
                }, ct);

            // La facture au compte PC (FacturationV2.PreparerAsync, avant l'écriture de la demande ; EcrireAsync après), articles de chaque évènement créé.
            FacturationV2.Preparation? preparation = null;
            if (ligne.Facturer)
            {
                var articles = new List<FacturationV2.ArticleDemande>();
                for (var i = 0; i < code.Evenements.Count; i++)
                {
                    var (calcules, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, instance, code.Evenements[i], null,
                        i == 0 ? $"{pc.Pc.Numero} {pc.Pc.Nom}".Trim() : null, ct);
                    if (calcules is null) return IssueGeste.Refuser(refusArticles!, [IssueGeste.Ligne(cle, refusArticles!)]);
                    articles.AddRange(calcules);
                }
                if (articles.Count > 0)
                {
                    var (prep, refusFacture) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, pc.DateReference, inpi: false, ct,
                                                                                 clientParDefaut: pc.Pc.IdClient);
                    if (prep is null)
                    {
                        var motif = (refusFacture as IssueGeste.Refus)?.Motif ?? "la facture de l'enrôlement ne peut pas être préparée.";
                        return IssueGeste.Refuser($"PC {pc.Pc.Numero} : {motif} Rien n'est enregistré.", [IssueGeste.Ligne(cle, motif)]);
                    }
                    preparation = prep;
                }
            }

            var idInstance = instance.ToString(CultureInfo.InvariantCulture);
            var (idDemande, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessusEnrolement,
                new EditionsV2.ObjetDemande(affaire, nom, role, $"{role} {repertoire}", VerrouDemandeV2.SequenceurInstance, idInstance), ct);
            if (refus is not null) return IssueGeste.Refuser($"{refus} Rien n'est enregistré.");
            await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
            {
                ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = LecteurProceduresCollectives.SequenceurPc,
                ["DSSDM_VALEUR_SEQUENCEUR"] = EditionsV2.Texte(pc.Pc.Id),
            }, ct);

            // L'appel n° 1 à l'audience de la ligne (AddAppelAffaire, comme le mode 1, OPE_SELECT_PC.cs:1856-1861) et son heure d'appel.
            traces.Add(await EcrivainRetourAudience.InsererAppelAsync(geste, instance, role, 1, ligne.Audience.Id,
                                                                     ligne.Audience.Compositions == 1 ? ligne.Audience.Composition : null, ligne.Classement,
                                                                     ligne.Audience.Libelle, ct));
            if (ligne.HeureAppel is not null)
                await geste.EcrireAsync("UPDATE v2.APPEL_AFFAIRE SET APPAF_HEURE_APPEL = @h WHERE APPAF_ID_INSTN = @i AND APPAF_NUM_ORDRE = 1", ct,
                    new SqlParameter("@h", ligne.HeureAppel), new SqlParameter("@i", instance));

            // Les évènements de création du code (NGFREQ) survenus le jour, puis le 4CLO de la PC survenu (:1881-1886, comme le mode 1).
            foreach (var codeEve in code.Evenements)
                await EvenementsProcedureV2.SurvenuAsync(geste, instance, codeEve, jour, avecFutur: false, ct);
            var examen = await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE
                WHERE EVNPR_ID_PRCLL = @pc AND EVNPR_CODE_EVE_PRO LIKE '4CLO%' AND EVNPR_SURVENU = 0 AND EVNPR_DELAI_EXPIRE = 0
                ORDER BY EVNPR_NUM_ORDRE, EVNPR_ID_EVNPR
                """, ct, new SqlParameter("@pc", pc.Pc.Id)) as int?;
            if (examen is { } idExamen)
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_DATE = @d, EVNPR_SURVENU = 1 WHERE EVNPR_ID_EVNPR = @e", ct,
                    new SqlParameter("@d", jour), new SqlParameter("@e", idExamen));

            // La facture écrite, après la demande (EcrireAsync, FacturationV2 : son numéro, ses articles, le compte PC).
            string? facture = null;
            if (preparation is not null)
            {
                var (ecrite, _, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
                    new FacturationV2.DemandeAFacturer(idDemande, numero ?? "", affaire), ct);
                if (refusEcriture is not null) return IssueGeste.Refuser($"{refusEcriture} Rien n'est enregistré.", [IssueGeste.Ligne(cle, refusEcriture)]);
                if (ecrite?.Facture is { } f)
                {
                    facture = $"n°{f.Numero}";
                    traces.Add(EcritureFactures.Trace(f));
                }
            }

            faites.Add($"{role} (PC {pc.Pc.Numero}, requérant {ligne.Requerant}) appelée à l'{ligne.Audience.Libelle} (classement {ligne.Classement}" +
                       $"{(ligne.HeureAppel is null ? "" : $", appel à {ligne.HeureAppel}")})" +
                       $"{(facture is null ? "" : $", facture {facture}")}");
            instances.Add(idInstance);
            traces.Add(new TraceGeste("affaire", $"l'instance {role}", idInstance, "a cree", null, new
            {
                NumeroRole = role, Repertoire = repertoire, Pc = pc.Pc.Numero, NomCourant = nom, CodeAffaire = code.Valeur, Demande = numero,
                Requerant = ligne.Requerant, Acte = ligne.Acte, Nature = ligne.Nature, Audience = ligne.Audience.Libelle,
                TypeClassement = ligne.Classement, HeureAppel = ligne.HeureAppel, Evenements = string.Join(", ", code.Evenements),
                Examen4Clo = examen, Facture = facture,
            }));
        }

        var message = $"Enrôlement sur requête : {faites.Count} instance(s) de clôture créée(s) : {string.Join(" ; ", faites)}. " +
                      $"Évènement(s) {string.Join(", ", code.Evenements)} du {jour:dd/MM/yyyy}, examen de clôture (4CLO) survenu. " +
                      "Les convocations se font à part, dans « Convocations à imprimer ».";
        if (decochees.Count > 0) message += " " + string.Join(" ", decochees);
        return IssueGeste.Ecrit(message, [.. instances], [.. traces]);
    }

    /// <summary>L'audience d'un jour (AUDNC_AUDIENCE = 1, et l'heure si elle est saisie) : le choix de « Verif Tableau Enrolement » de RIG v2
    /// (OPE_SELECT_PC.cs:1180-1369, AudienceCabinet.GetListAudienceCabinetParDate) ; lue par le mode 1 et le mode 2.</summary>
    private static async Task<List<(int Id, string Libelle, int Compositions, int? Composition)>> AudiencesDuJourAsync(GesteEnCours geste, DateTime jour,
                                                                                                                    string? heure, CancellationToken ct)
    {
        var audiences = new List<(int Id, string Libelle, int Compositions, int? Composition)>();
        await using (var r = await geste.LireAsync($"""
            SELECT a.AUDNC_ID_ADNC, {AudiencesV2.Libelle} AS Libelle,
                   (SELECT COUNT(*) FROM v2.COMPOSITION AS c WHERE c.CMPST_ID_ADNC = a.AUDNC_ID_ADNC) AS Compositions,
                   (SELECT MIN(c.CMPST_ID_CMAUD) FROM v2.COMPOSITION AS c WHERE c.CMPST_ID_ADNC = a.AUDNC_ID_ADNC) AS Composition
            FROM v2.AUDIENCE_CABINET AS a {AudiencesV2.Jointures}
            WHERE a.AUDNC_DATE >= @jour AND a.AUDNC_DATE < DATEADD(day, 1, @jour) AND a.AUDNC_AUDIENCE = 1 AND (@heure IS NULL OR a.AUDNC_HEURE = @heure)
            ORDER BY a.AUDNC_HEURE, a.AUDNC_ID_ADNC
            """, ct, new SqlParameter("@jour", jour), new SqlParameter("@heure", (object?)heure ?? DBNull.Value)))
            while (await r.ReadAsync(ct))
                audiences.Add((Convert.ToInt32(r["AUDNC_ID_ADNC"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Libelle"),
                               Convert.ToInt32(r["Compositions"], CultureInfo.InvariantCulture),
                               r["Composition"] is DBNull ? null : Convert.ToInt32(r["Composition"], CultureInfo.InvariantCulture)));
        return audiences;
    }

    /// <summary>Les autres débiteurs de chaque PC (DEBITEUR_AUTRE, Instance.cs:1465-1489), dans leur ordre (DBTAT_NUM_ORDRE si la base le porte, puis
    /// DBTAT_ID_DBTAT, comme ListePcAsync). Une base sans la table : aucun autre débiteur. Lus par le mode 1 et le mode 2.</summary>
    private static async Task<Dictionary<int, List<DebiteurAutre>>> DebiteursAutresAsync(GesteEnCours geste, IEnumerable<int> idsPc, CancellationToken ct)
    {
        var debiteursAutres = new Dictionary<int, List<DebiteurAutre>>();
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.DEBITEUR_AUTRE')", ct) is not int) return debiteursAutres;
        var ordre = (await RelancesRsurv.ColonnesAsync(geste, "v2.DEBITEUR_AUTRE", ct)).Contains("DBTAT_NUM_ORDRE") ? "d.DBTAT_NUM_ORDRE, " : "";
        foreach (var idPc in idsPc)
        {
            var liste = new List<DebiteurAutre>();
            await using (var r = await geste.LireAsync($"""
                SELECT d.DBTAT_NOM_DEBITEUR, d.DBTAT_ID_ADRBS, d.DBTAT_ID_DSRCS, d.DBTAT_ID_NINSC, d.DBTAT_ID_RPRTR
                FROM v2.DEBITEUR_AUTRE AS d WHERE d.DBTAT_ID_PRCLL = @pc ORDER BY {ordre}d.DBTAT_ID_DBTAT
                """, ct, new SqlParameter("@pc", idPc)))
                while (await r.ReadAsync(ct))
                    liste.Add(new DebiteurAutre(FormeLigne.Texte(r, "DBTAT_NOM_DEBITEUR").Trim(), EntierOuNul(r, "DBTAT_ID_ADRBS"),
                                                EntierOuNul(r, "DBTAT_ID_DSRCS"), EntierOuNul(r, "DBTAT_ID_NINSC"), EntierOuNul(r, "DBTAT_ID_RPRTR")));
            debiteursAutres[idPc] = liste;
        }
        return debiteursAutres;
    }

    /// <summary>Le paramètre d'édition du récapitulatif des enrôlements (RecapitulatifSaisine, OPE_SELECT_PC.cs:2324 ; RIG_DEV :
    /// « CLOT : Récapitulatif », maquette LOT2_CLOT_RECAP, lu le 28/11/2026).</summary>
    public const string ParametreRecapitulatif = "CLOT_RECAP";

    /// <summary>L'audience trouvée pour une ligne de la grille d'enrôlement : son id, son libellé, ses compositions (la seule, s'il n'y en a
    /// qu'une, va sur l'appel).</summary>
    private sealed record AudienceChoisie(int Id, string Libelle, int Compositions, int? Composition);

    /// <summary>Une ligne de la grille d'enrôlement (ultDGVEnrolement) : le liquidateur, son audience (null : non choisie, refusée),
    /// son type de classement, son heure d'appel, l'huissier du répertoire pris pour ses PC sans huissier.</summary>
    private sealed record LigneGrille(string Liquidateur, AudienceChoisie? Audience, string Classement, string? HeureAppel, int? Huissier);

    /// <summary>La phrase de RIG v2 pour une PC sans liquidateur (OPE_SELECT_PC.cs:534), celle de la grille (Pont/EcranClotureBase.cs).</summary>
    private const string EcranClotureSansLiquidateur = "Pas de liquidateur présent dans la procédure collective.";

    // ================================================================ LES CONVOCATIONS À IMPRIMER (mode 3 de RIG v2 ; lot 25 du plan-0b5d53ce)
    // fix-ok: ajout, pas un correctif -- lot 25 (plan-0b5d53ce, 04/12/2026) : le mode 3 « Convocations à imprimer » n'existait pas
    // (mesuré par grep : aucune route ni écrivain de convocation des requêtes ; les modes 2 et 4 restent au lot 25, voir l'en-tête de cette classe).
    // fix-ok: cause mesurée sur HEAD (git grep -i convoc, Serveur/Socle/EcransMain et Contrats/EcransMain) : aucun écrivain ni route de convocation des requêtes ; seules la lecture de l'instance et des commentaires.

    /// <summary>Le refus d'un geste sans instance cochée dans la liste « Convocations à imprimer ».</summary>
    public const string AucuneInstanceConvocation = "Aucune instance n'a été sélectionnée pour l'impression des convocations.";

    /// <summary>Une instance à convoquer, relue dans la transaction du geste.</summary>
    private sealed record Convoquee(int Id, int IdPc, string NumeroPc, int? IdAffaire, string Role, string Repertoire, string Nom, DateTime DateEnrolement,
                                    string CodeAffaire, string CodeActe);

    /// <summary>
    /// LE MODE « CONVOCATIONS À IMPRIMER » (eModeCloture.CONVOCATIONS_TO_PRINT, OPE_RESULTATS.cs:600-700) : pour chaque instance cochée de la liste
    /// (<see cref="LectureCloture.ConvocationsAImprimerAsync"/>) : une demande « Impr. Convocs : &lt;nom&gt; » (processus CLOT, numéros de l'instance),
    /// l'évènement de convocation CLOT_EVE_PRO_CONV survenu à la DATE D'ENRÔLEMENT de l'instance, avec son futur lié (AddEvenementProcedureSurvenu,
    /// OPE_RESULTATS.cs:652-656), les liens 2P (la PC) et 2V (l'évènement) de la demande, puis ses éditions dans la file (EditionsEvenement.CreerAsync).
    /// L'instance est relue AVEC LA MÊME CONDITION que la liste (<see cref="LectureCloture.FiltreConvocations"/>) : une instance que la liste ne porte pas
    /// (pas sur requête, enrôlée avant la livraison, déjà convoquée, ou ayant une décision) est refusée, et rien n'est enregistré (la transaction du geste).
    /// LA REQUÊTE NUMÉRISÉE de l'instance est éditée avec sa convocation (<see cref="EcrireRequetesNumeriseesAsync"/>, OPE_RESULTATS.cs:676-716).
    /// Ce geste n'a plus de NON REPRIS propre ; ceux du moteur d'éditions d'un évènement (lot 20) restent tracés dans <c>bilan.NonRepris</c>.
    /// </summary>
    public static async Task<IssueGeste> ConvoquerRequetesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = new List<int>();
        foreach (var texte in geste.Demande.Ids)
        {
            if (!int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser($"« {texte} » n'est pas l'identifiant d'une instance de clôture.");
            if (!ids.Contains(id)) ids.Add(id);
        }
        if (ids.Count == 0) return IssueGeste.Refuser(AucuneInstanceConvocation);

        var codeConvocation = await ReglageAsync(geste, LectureCloture.ConvocationRequete.Code, ct);
        if (codeConvocation.Length == 0)
            return IssueGeste.Refuser($"L'évènement de convocation des requêtes n'est pas paramétré (réglage {LectureCloture.ConvocationRequete.Code}) : " +
                                      "RIG v2 n'écrit alors rien. Rien n'est enregistré.");
        await using (var lu = await geste.LireAsync("SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct, new SqlParameter("@c", codeConvocation)))
            if (!await lu.ReadAsync(ct))
                return IssueGeste.Refuser($"Le code d'évènement « {codeConvocation} » du réglage {LectureCloture.ConvocationRequete.Code} n'existe pas " +
                                          "dans la base du greffe : rien n'est enregistré.");
        var (livraison, erreurLivraison) = LectureCloture.Livraison(await ReglageAsync(geste, LectureCloture.DateLivraison.Code, ct));
        if (erreurLivraison is not null) return IssueGeste.Refuser($"{erreurLivraison} Rien n'est enregistré.");
        var codeRequete = await ReglageAsync(geste, LectureCloture.CodeAffaire.Code, ct);
        var codeRequeteAv2006 = await ReglageAsync(geste, LectureCloture.CodeAffaireAv2006.Code, ct);
        static object Valeur(string s) => s.Length == 0 ? DBNull.Value : s;

        // Chaque instance : relue avec LA CONDITION de la liste (LectureCloture.FiltreConvocations), dans la transaction du geste.
        var instances = new List<Convoquee>();
        foreach (var id in ids)
        {
            await using var r = await geste.LireAsync($"""
                SELECT i.INSTN_ID_INSTN, i.INSTN_ID_PRCLL, p.PRCLL_NUM_PC, i.INSTN_ID_AFFRE, i.INSTN_NUM_ROLE, i.INSTN_NUM_REP_GENERAL,
                       i.INSTN_NOM_COURANT, i.INSTN_DATE_ENROLEMENT, i.INSTN_CODE_AFFAIRE, i.INSTN_CODE_ACTE_PROCE
                FROM v2.INSTANCE AS i JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
                WHERE i.INSTN_ID_INSTN = @id {LectureCloture.FiltreConvocations}
                """, ct,
                new SqlParameter("@id", id), new SqlParameter("@code2", System.Data.SqlDbType.VarChar, 40) { Value = Valeur(codeRequete) },
                new SqlParameter("@code3", System.Data.SqlDbType.VarChar, 40) { Value = Valeur(codeRequeteAv2006) },
                new SqlParameter("@liv", System.Data.SqlDbType.DateTime) { Value = livraison },
                new SqlParameter("@conv1", System.Data.SqlDbType.VarChar, 40) { Value = codeConvocation });
            if (!await r.ReadAsync(ct))
                return IssueGeste.Refuser($"L'instance {id} n'est pas à imprimer en convocation : seules les instances sur requête, enrôlées depuis la " +
                                          "date de livraison, sans convocation ni décision, sont listées. Rien n'est enregistré.");
            if (r["INSTN_DATE_ENROLEMENT"] is not DateTime enrolement)
                return IssueGeste.Refuser($"L'instance {id} n'a pas de date d'enrôlement : sa convocation ne peut pas être datée. Rien n'est enregistré.");
            instances.Add(new Convoquee(Convert.ToInt32(r["INSTN_ID_INSTN"], CultureInfo.InvariantCulture),
                Convert.ToInt32(r["INSTN_ID_PRCLL"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "PRCLL_NUM_PC"),
                r["INSTN_ID_AFFRE"] is int a ? a : null, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "INSTN_NUM_REP_GENERAL"),
                FormeLigne.Texte(r, "INSTN_NOM_COURANT"), enrolement, FormeLigne.Texte(r, "INSTN_CODE_AFFAIRE"),
                FormeLigne.Texte(r, "INSTN_CODE_ACTE_PROCE")));
        }

        var traces = new List<TraceGeste>();
        var faites = new List<string>();
        var editions = 0;
        var requetes = 0;
        foreach (var c in instances)
        {
            var (idDemande, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessus,
                new EditionsV2.ObjetDemande(c.IdAffaire, "Impr. Convocs : " + c.Nom, c.Role, $"{c.Role} {c.Repertoire}",
                                            VerrouDemandeV2.SequenceurInstance, c.Id.ToString(CultureInfo.InvariantCulture)), ct);
            if (refus is not null) return IssueGeste.Refuser($"{refus} Rien n'est enregistré.");
            var convocation = await EvenementsProcedureV2.SurvenuAsync(geste, c.Id, codeConvocation, c.DateEnrolement, avecFutur: true, ct);
            foreach (var (sequenceur, valeur) in new[] { (LecteurProceduresCollectives.SequenceurPc, EditionsV2.Texte(c.IdPc)),
                                                         (SequenceurEvenement, convocation.IdSurvenu.ToString(CultureInfo.InvariantCulture)) })
                await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
                {
                    ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = sequenceur, ["DSSDM_VALEUR_SEQUENCEUR"] = valeur,
                }, ct);
            var bilan = await EditionsEvenement.CreerAsync(geste, idDemande, numero, convocation.IdSurvenu, ct);
            editions += bilan.Editions.Count;
            var (nombreRequetes, refusRequete) = await EcrireRequetesNumeriseesAsync(geste, c, idDemande, ct);
            if (refusRequete is not null) return IssueGeste.Refuser($"{refusRequete} Rien n'est enregistré.");
            requetes += nombreRequetes;
            faites.Add($"{c.Role} (PC {c.NumeroPc})");
            traces.Add(new TraceGeste("affaire", $"l'instance {c.Role}", EditionsV2.Texte(c.Id), "a cree", null, new
            {
                NumeroRole = c.Role, Pc = c.NumeroPc, Convocation = codeConvocation, IdConvocation = convocation.IdSurvenu,
                DateConvocation = c.DateEnrolement.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Demande = numero,
                Editions = bilan.Editions, NonRepris = bilan.NonRepris, RequetesNumerisees = nombreRequetes,
            }));
        }

        var message = $"Convocations à imprimer : {instances.Count} instance(s) sur requête ({string.Join(", ", faites)}), évènement {codeConvocation} " +
                      $"survenu à la date d'enrôlement, {editions} convocation(s) et {requetes} requête(s) numérisée(s) dans la file des éditions.";
        return IssueGeste.Ecrit(message, [.. instances.Select(c => EditionsV2.Texte(c.Id))], [.. traces]);
    }

    /// <summary>Une pièce numérisée (v2.VIDIGED_INDEX) : son identifiant, son libellé, son GUID VidiGED (le GUID vide 00000000-… = aucun GUID).</summary>
    private sealed record PieceNumerisee(int Id, string Libelle, string Guid);

    /// <summary>Une ligne de destinataire d'une convocation de la demande : les colonnes de DEMANDE_EDITION que la requête recopie.</summary>
    private sealed record DestinataireConvocation(string? LesNumeros, string? Code, string? Valeur, string? Type, string? Designation,
                                                  string? Adresse, string? Courriel, string? Coffre);

    /// <summary>
    /// LA REQUÊTE NUMÉRISÉE DE L'INSTANCE (RIG v2 OPE_RESULTATS.cs:676-716) : pour chaque code d'évènement de création du code affaire
    /// (<see cref="EcrivainInjonctionsDePayer.CodesCreationAsync"/>) que l'instance porte, la pièce numérisée de son premier évènement
    /// (v2.VIDIGED_INDEX, VGIDX_ID_EVNPR) est rangée en GED (v2.GED_RIG : le GUID VidiGED, base judiciaire, comme
    /// <c>EcrivainOrdonnancesASigner.Piece</c>), puis éditée dans la demande « Impr. Convocs », une ligne par destinataire de la convocation.
    /// La ligne a la forme de celles de RIG_DEV (87 éditions VIDIGED : EMISSION_SIMPLE, phase E, papier NORMAL, sans processus).
    /// Pas de requête pour le débiteur : code d'acte dont le lien d'entité est PC ou DIR (<see cref="RequeteDuDebiteurAsync"/>).
    /// Une pièce sans GUID VidiGED est REFUSÉE : le geste n'enregistre rien. Écart assumé : RIG v2 ne recopie les destinataires que sur sa
    /// dernière requête (quirk de la boucle, OPE_RESULTATS.cs:690-716) ; la V3 les recopie sur chacune.
    /// </summary>
    private static async Task<(int Nombre, string? Refus)> EcrireRequetesNumeriseesAsync(GesteEnCours geste, Convoquee c, int idDemande,
                                                                                       CancellationToken ct)
    {
        if (await RequeteDuDebiteurAsync(geste, c.CodeActe, ct)) return (0, null);
        var destinataires = await DestinatairesConvocationAsync(geste, idDemande, ct);
        if (destinataires.Count == 0) return (0, null);
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var nombre = 0;
        foreach (var code in await EcrivainInjonctionsDePayer.CodesCreationAsync(geste, c.CodeAffaire, ct))
        {
            if (await RelancesRsurv.Scalaire(geste,
                    "SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c ORDER BY EVNPR_ID_EVNPR",
                    ct, new SqlParameter("@i", c.Id), new SqlParameter("@c", code)) is not int evenement) continue;
            if (await PieceNumeriseeAsync(geste, evenement, ct) is not { } piece) continue;
            if (!Guid.TryParse(piece.Guid, out var guid) || guid == Guid.Empty)
                return (0, $"La requête numérisée de l'instance {c.Role} (pièce VIDIGED_INDEX {piece.Id}) n'a pas de GUID VidiGED : " +
                           "elle ne peut pas être rangée en GED.");
            var numeroGed = Guid.NewGuid().ToString("D").ToUpperInvariant();
            var login = geste.Agent.CompteWindows;
            await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
            {
                ["GDRG_NUM_DOCUMENT"] = numeroGed, ["GDRG_GUID_VIDIGED"] = piece.Guid, ["GDRG_BASE_VIDIGED"] = TitreExecutoireV2.BaseJudiciaire,
                ["GDRG_EXTENSION"] = "PDF", ["GDRG_REFERENCE"] = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION",
                ["GDRG_LOGIN_NT_ARCHIVAGE"] = login.Length > 35 ? login[..35] : login, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
            }, ct);
            foreach (var d in destinataires)
            {
                var ligne = RelancesRsurv.ValeursEdition(geste, idDemande);
                ligne["DMNED_LIBELLE_DOCUMENT"] = piece.Libelle.Length == 0 ? null : piece.Libelle;
                ligne["DMNED_CODE_ENTITE_SOURCE"] = "VIDIGED_INDEX";
                ligne["DMNED_VALEUR_ID_SOURCE"] = piece.Id.ToString(CultureInfo.InvariantCulture);
                ligne["DMNED_NUM_DOCUMENT_EDITION"] = numeroGed;
                ligne["DMNED_TYPE_GENERATION"] = "EMISSION_SIMPLE";
                ligne["DMNED_PHASE_TRAITEMENT"] = "E";
                ligne["DMNED_RECTO_VERSO"] = true;
                ligne["DMNED_ENVOI_PAR_MAIL"] = false;
                ligne["DMNED_LES_NUMEROS"] = d.LesNumeros;
                ligne["DMNED_CODE_ENTITE_DESTINATAIRE"] = d.Code;
                ligne["DMNED_VALEUR_ID_DESTINATAIRE"] = d.Valeur;
                ligne["DMNED_TYPE_DESTINATAIRE"] = d.Type;
                ligne["DMNED_DESIGNATION_DESTINATAIRE"] = d.Designation;
                ligne["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = d.Adresse;
                ligne["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = d.Courriel;
                ligne["DMNED_NOM_COFFRE_FORT"] = d.Coffre;
                await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
                    ligne.Where(x => colonnes.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value), ct);
            }
            nombre++;
        }
        return (nombre, null);
    }

    /// <summary>La pièce numérisée rangée à l'évènement (la première, comme VidigedIndexLie de RIG v2) ; null sans pièce ni table.</summary>
    private static async Task<PieceNumerisee?> PieceNumeriseeAsync(GesteEnCours geste, int idEvenement, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.VIDIGED_INDEX", ct)) return null;
        // Le GUID est un uniqueidentifier (VGIDX_GUID_DOCUMENT NOT NULL) : lu en texte, il n'est pas une chaîne pour le lecteur ; le GUID vide = aucun.
        await using var r = await geste.LireAsync("SELECT TOP (1) VGIDX_ID_VGIDX, VGIDX_LIBELLE, CONVERT(varchar(36), VGIDX_GUID_DOCUMENT) AS VGIDX_GUID_DOCUMENT " +
                                                  "FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_EVNPR = @e ORDER BY VGIDX_ID_VGIDX", ct,
                                                  new SqlParameter("@e", idEvenement));
        return await r.ReadAsync(ct)
            ? new PieceNumerisee(Convert.ToInt32(r["VGIDX_ID_VGIDX"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "VGIDX_LIBELLE"),
                                 FormeLigne.Texte(r, "VGIDX_GUID_DOCUMENT"))
            : null;
    }

    /// <summary>
    /// Les destinataires des convocations de la demande, une ligne par destinataire (dédoublonnée). La demande « Impr. Convocs » ne porte que
    /// les convocations de son instance (une demande par instance) : toutes ses lignes en sont.
    /// </summary>
    private static async Task<List<DestinataireConvocation>> DestinatairesConvocationAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var lignes = new List<DestinataireConvocation>();
        var vus = new HashSet<string>(StringComparer.Ordinal);
        await using var r = await geste.LireAsync("SELECT * FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d ORDER BY DMNED_ID_DMNED", ct,
                                                  new SqlParameter("@d", idDemande));
        string? T(string nom) => colonnes.Contains(nom) && FormeLigne.Texte(r, nom) is { Length: > 0 } texte ? texte : null;
        while (await r.ReadAsync(ct))
        {
            var d = new DestinataireConvocation(T("DMNED_LES_NUMEROS"), T("DMNED_CODE_ENTITE_DESTINATAIRE"), T("DMNED_VALEUR_ID_DESTINATAIRE"),
                T("DMNED_TYPE_DESTINATAIRE"), T("DMNED_DESIGNATION_DESTINATAIRE"), T("DMNED_BLOC_ADRESSE_DESTINATAIRE"),
                T("DMNED_ADRESSE_MAIL_DESTINATAIRE"), T("DMNED_NOM_COFFRE_FORT"));
            if (vus.Add($"{d.Code}|{d.Valeur}|{d.Designation}")) lignes.Add(d);
        }
        return lignes;
    }

    /// <summary>
    /// La requête du débiteur (RIG v2 OPE_RESULTATS.cs:676-681) : le code d'acte de l'instance dont le lien d'entité
    /// (LIEN_CODEACTEPROCE_ENTITEPC, pris sur CODE_ACTE_PROCE.R_CODEACTEPR_ENTITEPC_DEMANDEUR) est PC ou DIR n'édite que sa convocation.
    /// </summary>
    private static async Task<bool> RequeteDuDebiteurAsync(GesteEnCours geste, string acte, CancellationToken ct)
    {
        if (acte.Length == 0) return false;
        if (!(await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_ACTE_PROCE", ct)).Contains("R_CODEACTEPR_ENTITEPC_DEMANDEUR")) return false;
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.LIEN_CODEACTEPROCE_ENTITEPC", ct)) return false;
        var entite = await RelancesRsurv.Scalaire(geste,
            "SELECT l.LCAPE_CODE FROM v2.CODE_ACTE_PROCE AS ap JOIN v2.LIEN_CODEACTEPROCE_ENTITEPC AS l " +
            "ON l.LCAPE_CODE = ap.R_CODEACTEPR_ENTITEPC_DEMANDEUR WHERE ap.R_CODEACTEPR_VALEUR = @a", ct, new SqlParameter("@a", acte));
        return entite is string e && (e.Trim() is "PC" or "DIR");
    }

    /// <summary>Le texte d'un réglage (soc.Reglage, reprise de PARAMETRAGE), lu dans la transaction du geste ; vide s'il manque.</summary>
    internal static async Task<string> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && r["Valeur"] is string v ? v.Trim() : "";
    }

    /// <summary>La maquette du paramètre d'édition <paramref name="code"/> (PRMED_CODE_MAQUETTE) ; null si la base ne la porte pas.</summary>
    internal static async Task<string?> MaquetteAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct)).Contains("PRMED_CODE_MAQUETTE")) return null;
        await using var r = await geste.LireAsync("SELECT PRMED_CODE_MAQUETTE FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && r["PRMED_CODE_MAQUETTE"] is string m ? m.Trim() : null;
    }
}
