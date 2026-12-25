using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les EDITIONS d'un evenement de procedure SURVENU sur une instance, comme RIG v2 les cree a la validation (le courrier du titre
/// executoire, de la non-avenue, du certificat de non-opposition, de l'opposition...). Plan « RIG v3 100 % fonctionnel », lot 8,
/// 27/11/2026 : les injonctions de payer (EcrivainSurveillanceIp, OPE_TRAITEMENTS.cs:822-835 ; EcrivainInjonctionsDePayer), le suivi
/// des preventions (EcrivainSuiviIp, OPE_IPSUIVI.cs:1770 et suivantes) et la cloture (EcritureCloture) passent par ici.
///
/// LE CALCUL est celui d'EditionsEvenementV2 (lot 20 du plan-0b5d53ce, 04/12/2026 : un seul calcul, les deux fichiers reunis) --
/// EvenementProcedure.CreateDemandeEdition (JUDICIAIRE\EvenementProcedure.cs:2607-2696) avec TOUS les destinataires de l'instance :
/// les parties et leurs mandataires ET les destinataires institutionnels (RecupDestEditLot2FROMInstance, :1232-1519), les remplacants
/// que le geste pose (DicoEntitesRemplaçantes, :1217-1227 : l'huissier de la Cloture, OPE_SELECT_PC.cs:1926-1962), le code-barre de la
/// piece numerisee quand le geste le demande (GenerateCodeBarre, OPE_IPSUIVI.cs:1727-1731), les envois LS, LR, LRAR (et leurs imprimes
/// JLR, JLRAR), RMP, au coffre, par courriel, les files d'impression et les lots Amitel (voir EditionsEvenementV2.cs, en tete).
/// Ici : l'evenement et son instance lus en base (« SECURITE : un numero source est obligatoire », :2611-2612 : un GUID s'il manque),
/// puis le calcul en mode partiel -- une maquette que la V3 ne reprend pas n'est pas creee, les autres le sont, et le message du
/// geste la nomme (« Éditions non reprises par la V3 : ... ») -- puis l'ecriture COMME LE TABLEAU DES EDITIONS : une ligne
/// v2.DEMANDE_EDITION par destinataire (EditionsEvenementV2.Decouper ; mesure sur RIG_DEV le 27/11/2026 : la demande 7077894 porte une
/// ligne par destinataire et par document, DEMANDE_EDITION 4450095 a 4450104), une edition sans destinataire coche (le code-barre) au
/// document interne (RIG_DEV, DEMANDE_EDITION 4450091 : « Code barre : NGFWEB du 06/01/2022 », « Document interne ») ; les numeros
/// « role repertoire » (GenererLesNumeros, Edition\DemandeEdition.cs:1494) ; DMNED_PARAMETRE_GENERATION = HAS_OBSERVATION, MODE_ENVOI
/// et NUM_DEMANDE, comme les lignes de RIG_DEV (DEMANDE_EDITION 2869398 : « HAS_OBSERVATION="0" MODE_ENVOI="LS" NUM_DEMANDE="D2223701138" »).
/// Sans maquette pour le code, aucune edition (RIG v2 rend une liste vide).
///
/// L'ADRESSE d'un destinataire (DMNED_BLOC_ADRESSE_DESTINATAIRE) : <see cref="BlocAdresseAsync"/>, la fiche rcs.Adresse de la partie
/// (PRT_ID_ADRBS) ou de son mandataire (MNDTR_ID_ADRBS), comme RecupDestEditLot2FROMInstance (DestinatairesEditionsLot2.cs:1281-1398)
/// puis EntiteXML.cs:580-581.
///
/// NON REPRIS : ce que le calcul ne reprend pas (EditionsEvenementV2.cs, en tete : quelques conditions de maquette) est nomme dans le message du
/// geste ; DMNED_MODE_ENVOI : RIG v2 ne le pose que si MODE_ENVOI_LRAR_ACTIF (RigParametre, absent de la base du greffe : ni
/// PARAMETRAGE ni table PARAM_VALEUR_BOOL dans RIG_DEV) -- il reste vide, comme sur les lignes de RIG_DEV.
/// </summary>
// fix-ok: pas un correctif -- lot 20 du plan-0b5d53ce (04/12/2026) : le calcul propre a ce fichier (maquettes, conditions, rangement des
// destinataires, lots) est remplace par celui d'EditionsEvenementV2, qui fait aussi les institutionnels, le coffre, le courriel et les
// lots Amitel que ce fichier nommait NON REPRIS.
internal static class EditionsEvenement
{
    /// <summary>Les editions creees (« libelle -> destinataire ») et ce que la V3 n'a pas pu reprendre pour cet evenement.</summary>
    internal sealed record Bilan(IReadOnlyList<string> Editions, IReadOnlyList<string> NonRepris)
    {
        internal static readonly Bilan Vide = new([], []);
        /// <summary>Le destinataire de la NOTIFICATION de l'evenement (la derniere edition de TYPE_DOCUMENT « NOTIF », son 1er destinataire coche) :
        /// RIG v2 le donne au titre executoire de l'IP (OPE_TRAITEMENTS.cs:828-835 ; RIG_DEV, demande 5868175 : DEMANDE_EDITION 3108581 et
        /// 3108582, PART_AVD « La SA SAMSE »). Lot 20 du plan-0b5d53ce.</summary>
        internal EditionsEvenementV2.Destinataire? Notification { get; init; }
    }

    /// <summary>Un destinataire remplacant (DicoEntitesRemplaçantes) : son code, sa valeur, sa designation et l'adresse (rcs.Adresse) de son
    /// bloc adresse.</summary>
    internal sealed record Remplacant(string Code, string Valeur, string Designation, int? IdAdresse);

    /// <summary>Les editions de l'evenement <paramref name="idEvenement"/> (survenu, sur une instance), rattachees a la demande
    /// <paramref name="idDemande"/> (son numero <paramref name="numeroDemande"/> va dans les parametres de generation) ;
    /// <paramref name="remplacants"/> : les destinataires que le geste substitue a ceux de leur code ; <paramref name="codeBarre"/> :
    /// le code-barre de sa piece numerisee (GenerateCodeBarre).</summary>
    /// <remarks><paramref name="retenu"/> : les destinataires que l'agent garde, par leur code (PART_AVF, DIR...), ou un a un (<paramref name="choisis"/>, <see cref="Choisir"/>) ; null : tous, comme le tableau des editions de RIG v2 les propose.</remarks>
    internal static async Task<Bilan> CreerAsync(GesteEnCours geste, int idDemande, string? numeroDemande, int idEvenement, CancellationToken ct,
                                                 IReadOnlyList<Remplacant>? remplacants = null, bool codeBarre = false, Func<string?, bool>? retenu = null,
                                                 IReadOnlyList<EditionsEvenementV2.Destinataire>? choisis = null)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CEP_EDITION')", ct) is DBNull or null
            || await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.PARAMETRE_EDITION')", ct) is DBNull or null
            || await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.DEMANDE_EDITION')", ct) is DBNull or null)
            return new Bilan([], ["les éditions de l'événement (tables CEP_EDITION, PARAMETRE_EDITION ou DEMANDE_EDITION absentes de la base du greffe)"]);

        var colEve = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        var colIns = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        string C(HashSet<string> cols, string alias, string col, string type) => cols.Contains(col) ? $"{alias}.{col}" : $"CAST(NULL AS {type})";

        // L'evenement et son instance.
        string code, role;
        string? source, repertoire, sourceInstance, nature, naturePart, acte;
        short? ordre;
        int idInstance;
        DateTime? date;
        bool avecPcOuPrevention;
        await using (var r = await geste.LireAsync($"""
            SELECT e.EVNPR_CODE_EVE_PRO, {C(colEve, "e", "EVNPR_NUMERO_SOURCE", "varchar(40)")} AS Source, e.EVNPR_NUM_ORDRE, e.EVNPR_DATE, e.EVNPR_ID_INSTN,
                   i.INSTN_NUM_ROLE, {C(colIns, "i", "INSTN_NUM_REP_GENERAL", "varchar(20)")} AS Repertoire,
                   {C(colIns, "i", "INSTN_NUMERO_SOURCE", "varchar(40)")} AS SourceInstance,
                   {C(colIns, "i", "INSTN_NATURE_AFFAIRE", "varchar(10)")} AS Nature, {C(colIns, "i", "INSTN_NAT_AFF_PART", "varchar(10)")} AS NaturePart,
                   {C(colIns, "i", "INSTN_CODE_ACTE_PROCE", "varchar(10)")} AS Acte,
                   CAST(CASE WHEN {C(colIns, "i", "INSTN_ID_PRCLL", "int")} IS NOT NULL OR {C(colIns, "i", "INSTN_ID_PREVE", "int")} IS NOT NULL THEN 1 ELSE 0 END AS bit) AS PcPrev
            FROM v2.EVENEMENT_PROCEDURE AS e JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = e.EVNPR_ID_INSTN
            WHERE e.EVNPR_ID_EVNPR = @id
            """, ct, new SqlParameter("@id", idEvenement)))
        {
            if (!await r.ReadAsync(ct)) return Bilan.Vide;
            code = FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO").Trim();
            source = FormeLigne.Texte(r, "Source") is { Length: > 0 } s ? s : null;
            ordre = r["EVNPR_NUM_ORDRE"] is DBNull ? null : Convert.ToInt16(r["EVNPR_NUM_ORDRE"], CultureInfo.InvariantCulture);
            date = FormeLigne.DateDe(r, "EVNPR_DATE");
            idInstance = Convert.ToInt32(r["EVNPR_ID_INSTN"], CultureInfo.InvariantCulture);
            role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
            repertoire = FormeLigne.Texte(r, "Repertoire") is { Length: > 0 } rg ? rg : null;
            sourceInstance = FormeLigne.Texte(r, "SourceInstance") is { Length: > 0 } si ? si : null;
            nature = FormeLigne.Texte(r, "Nature");
            naturePart = FormeLigne.Texte(r, "NaturePart");
            acte = FormeLigne.Texte(r, "Acte");
            avecPcOuPrevention = r["PcPrev"] is true;
        }
        // « SECURITE : un numero source est obligatoire » (CreateDemandeEdition, :2611-2612).
        if (source is null && colEve.Contains("EVNPR_NUMERO_SOURCE"))
        {
            source = Guid.NewGuid().ToString().ToUpperInvariant();
            await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_NUMERO_SOURCE = @s WHERE EVNPR_ID_EVNPR = @id", ct,
                new SqlParameter("@s", source), new SqlParameter("@id", idEvenement));
        }

        var instance = new EditionsEvenementV2.Instance(idInstance, role, sourceInstance, nature, naturePart, acte)
        {
            Exterieure = await OppositionExterieureAsync(geste, idInstance, ct), PcOuPrevention = avecPcOuPrevention,
        };
        var evenement = new EditionsEvenementV2.Evenement(code, source ?? "", date, ordre, AvecPieceNumerisee: false) { Id = idEvenement };
        var calcul = await EditionsEvenementV2.CalculerAsync(geste, instance, evenement, "", ct,
            new EditionsEvenementV2.Acteurs(Parties: true, remplacants, codeBarre || choisis?.Any(c => c.Volet == EditionsEvenementV2.Destinataire.CodeBarre) == true), toutOuRien: false);
        // Le tableau des editions met au document interne une edition sans destinataire coche (le code-barre ; RIG_DEV, en tete).
        foreach (var e in calcul.Editions.Where(e => e.Cible is null && !e.Destinataires.Any(d => d.ParDefaut == "1")))
            if (e.Destinataires.FirstOrDefault(d => d.EstDocumentInterne) is { } di) di.ParDefaut = "1";
            else e.Destinataires.Add(new EditionsEvenementV2.Destinataire { ParDefaut = "1" });

        var (choisies, sansEdition) = Choisir(calcul.Editions, choisis);
        // GenererLesNumeros (DemandeEdition.cs:1494-1530) : « role repertoire » pour une source INSTANCE ; pour l'evenement, le numero de sa PC et de sa prevention entre les
        // deux (RIG_DEV : « 2025F01629 2025RJ0280 2025013051 » sur les MJUDS, EPENATTENTE et ORDOSIGN d'une instance de procedure).
        var numeros = repertoire is null ? role : $"{role} {repertoire}";
        var procedure = avecPcOuPrevention ? await NumeroProcedureAsync(geste, idInstance, ct) : "";
        var numerosEvenement = procedure.Length == 0 ? numeros : string.Join(" ", new[] { role, procedure, repertoire }.Where(n => !string.IsNullOrEmpty(n)));
        var editions = new List<string>();
        foreach (var e in EditionsEvenementV2.Decouper(choisies).Where(e => e.Cible?.Code != Ecarte && !EditionsEvenementV2.ImprimeInutile(e) && (retenu is null || retenu(e.Cible?.Code))))
        {
            // Le tableau des editions les enregistre toutes groupables, quel que soit le reglage (GROUPAGE_AUTOMATIQUE="0" sur 780 des 946 reglages ; RIG_DEV, editions
            // d'origine de 2025-2026 : 1 sur les 51 des MJUDS, 76 des EPENATTENTE, 31 des OPE, 29 des MJUD).
            e.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;
            EditionsEvenementV2.OuvrirCoffre(e);
            await EditionsEvenementV2.EcrireParDestinataireAsync(geste, idDemande, numeroDemande,
                e.Parametres.GetValueOrDefault("CODE_ENTITE_SOURCE") == "INSTANCE" ? numeros : numerosEvenement, e, ct);
            editions.Add($"« {e.Libelle} » → {(e.Cible!.EstDocumentInterne ? EditionsEvenementV2.DocumentInterne : e.Cible.Libelle)}");
        }
        var notification = calcul.Editions.LastOrDefault(e => e.TypeDocument == "NOTIF")?.Destinataires.FirstOrDefault(d => d.ParDefaut == "1");
        return editions.Count == 0 && calcul.Manques.Count == 0 && sansEdition.Count == 0 && notification is null ? Bilan.Vide
            : new Bilan(editions, [.. calcul.Manques.Select(m => m.Bilan), .. sansEdition]) { Notification = notification };
    }

    /// <summary>
    /// LES EDITIONS D'UN EVENEMENT SURVENU D'UNE PROCEDURE COLLECTIVE OU D'UNE PREVENTION (CreateDemandeEdition, branche PC et prevention,
    /// EvenementProcedure.cs:2661-2688 ; OPE_EVENEMENT, DoGenererLesEditions :1721-1735 : un evenement survenu nouveau) : le calcul unique
    /// (EditionsEvenementV2.CalculerPcAsync : maquettes « P », puis « B » par annonce BODACC, « J » par publicite, « C » par casier ; la
    /// liste de la PC ou de la prevention), decoupe par destinataire et ecrit comme le tableau des editions de RIG v2 l'enregistre
    /// (RIG_DEV, demande NPC 7021106 : DEMANDE_EDITION 4423355 « Publicité RCS (ouverture) » → INST_RCS « Registre du Commerce et des
    /// Sociétés », source EVT_PROC, LES_NUMEROS = le numero de la PC, « <PARAMETRES HAS_OBSERVATION="0" MODE_ENVOI="LS" NUM_DEMANDE=… /> »).
    /// <paramref name="porteur"/> : l'id de la PC (<paramref name="prevention"/> faux) ou de la prevention ; <paramref name="contexte"/> : ce
    /// que ses conditions lisent (DepotsPcV2.ContexteAsync / ContextePreventionAsync), lu apres l'ecriture de ses organes et evenements.
    /// </summary>
    internal static Task<Bilan> CreerPcAsync(GesteEnCours geste, int idDemande, string? numeroDemande, int porteur, bool prevention,
        DepotsPcV2.ContextePc contexte, int idEvenement, CancellationToken ct)
        => CreerPcAsync(geste, () => Task.FromResult<(int Id, string? Numero)?>((idDemande, numeroDemande)), porteur, prevention, contexte, idEvenement, ct);

    /// <summary>
    /// La meme ecriture quand la demande n'existe pas encore : <paramref name="demande"/> n'est appelee que s'il y a une edition a poser (la modification
    /// d'une PC, PROC_MPC, lot 30 du 09/12/2026 : sa demande ne se cree que pour une facture ou une edition, decision du chef). Elle rend null quand
    /// la demande est refusee : rien n'est ecrit, le bilan est vide et l'appelant rend le refus.
    /// </summary>
    internal static async Task<Bilan> CreerPcAsync(GesteEnCours geste, Func<Task<(int Id, string? Numero)?>> demande, int porteur, bool prevention,
        DepotsPcV2.ContextePc contexte, int idEvenement, CancellationToken ct, IReadOnlyList<EditionsEvenementV2.Destinataire>? choisis = null)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CEP_EDITION')", ct) is DBNull or null
            || await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.PARAMETRE_EDITION')", ct) is DBNull or null)
            return Bilan.Vide;
        var (table, prefixe) = prevention ? ("v2.PREVENTION", "PREVE") : ("v2.PROCEDURE_COLLECTIVE", "PRCLL");
        var colP = await RelancesRsurv.ColonnesAsync(geste, table, ct);
        var colEve = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        string C(HashSet<string> cols, string alias, string col, string type) => cols.Contains(col) ? $"{alias}.{col}" : $"CAST(NULL AS {type})";
        var numero = prevention ? "PREVE_NUM_PRV" : "PRCLL_NUM_PC";
        EditionsEvenementV2.Evenement? evenement = null;
        string role = "", source = "";
        await using (var r = await geste.LireAsync($"""
            SELECT e.EVNPR_CODE_EVE_PRO, {C(colEve, "e", "EVNPR_NUMERO_SOURCE", "varchar(40)")} AS Source, e.EVNPR_NUM_ORDRE, e.EVNPR_DATE,
                   CAST(ISNULL({C(colEve, "e", "EVNPR_AVEC_PIECE_NUMERISE", "bit")}, 0) AS bit) AS Piece,
                   {C(colP, "p", numero, "varchar(20)")} AS Numero, {C(colP, "p", prefixe + "_NUMERO_SOURCE", "varchar(40)")} AS SourcePorteur
            FROM v2.EVENEMENT_PROCEDURE AS e CROSS JOIN {table} AS p
            WHERE e.EVNPR_ID_EVNPR = @e AND p.{prefixe}_ID_{prefixe} = @p
            """, ct, new SqlParameter("@e", idEvenement), new SqlParameter("@p", porteur)))
            if (await r.ReadAsync(ct))
            {
                evenement = new EditionsEvenementV2.Evenement(FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO").Trim(), FormeLigne.Texte(r, "Source"),
                    FormeLigne.DateDe(r, "EVNPR_DATE"), r["EVNPR_NUM_ORDRE"] is DBNull ? null : Convert.ToInt16(r["EVNPR_NUM_ORDRE"], CultureInfo.InvariantCulture),
                    r["Piece"] is true) { Id = idEvenement };
                (role, source) = (FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "SourcePorteur"));
            }
        if (evenement is null) return Bilan.Vide;
        var calcul = await EditionsEvenementV2.CalculerPcAsync(geste, new EditionsEvenementV2.Procedure(porteur, prevention, role, source, contexte), evenement, ct);
        // Le tableau des editions met au document interne une edition sans destinataire coche (le code-barre ; voir CreerAsync).
        foreach (var e in calcul.Editions.Where(e => e.Cible is null && !e.Destinataires.Any(d => d.ParDefaut == "1")))
            if (e.Destinataires.FirstOrDefault(d => d.EstDocumentInterne) is { } di) di.ParDefaut = "1";
            else e.Destinataires.Add(new EditionsEvenementV2.Destinataire { ParDefaut = "1" });
        var (choisies, sansEdition) = Choisir(calcul.Editions, choisis);
        var editions = new List<string>();
        var decoupees = EditionsEvenementV2.Decouper(choisies).Where(e => e.Cible?.Code != Ecarte && !EditionsEvenementV2.ImprimeInutile(e)).ToList();
        if (decoupees.Count > 0)
        {
            if (await demande() is not { } d) return Bilan.Vide;
            foreach (var e in decoupees)
            {
                e.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;                                    // comme CreerAsync : le tableau des editions les groupe toutes
                EditionsEvenementV2.OuvrirCoffre(e);
                await EditionsEvenementV2.EcrireParDestinataireAsync(geste, d.Id, d.Numero, role, e, ct);
                editions.Add($"« {e.Libelle} » → {(e.Cible!.EstDocumentInterne ? EditionsEvenementV2.DocumentInterne : e.Cible.Libelle)}");
            }
        }
        return editions.Count == 0 && calcul.Manques.Count == 0 && sansEdition.Count == 0 ? Bilan.Vide : new Bilan(editions, [.. calcul.Manques.Select(m => m.Bilan), .. sansEdition]);
    }

    /// <summary>
    /// CE QUE L'AGENT COCHE AU TABLEAU DES EDITIONS (lot 38 du plan-9ec7f16d) : chaque edition ne garde que ses destinataires choisis ; un destinataire choisi que le reglage ne cochait nulle part l'est sur
    /// le seul courrier que l'evenement adresse a quelqu'un : la demande de provision (PROVPC, reglee au debiteur) part ainsi a son avocat ou au liquidateur, 170 fois
    /// dans RIG_DEV depuis 2025. A plusieurs editions, laquelle ne se devine pas : le destinataire est nomme dans le message. Null : le reglage tel quel.
    /// </summary>
    private static (IReadOnlyList<EditionsEvenementV2.Edition> Editions, List<string> SansEdition) Choisir(IReadOnlyList<EditionsEvenementV2.Edition> calculees, IReadOnlyList<EditionsEvenementV2.Destinataire>? choisis)
    {
        if (choisis is null) return (calculees, []);
        // La lettre et son imprime de La Poste partagent la meme liste : chacun la sienne.
        var editions = calculees.Select(e => e.Copie()).ToList();
        static bool Meme(EditionsEvenementV2.Destinataire a, EditionsEvenementV2.Destinataire b) => a.EstDocumentInterne ? b.EstDocumentInterne : a.Code == b.Code && a.Valeur == b.Valeur;
        bool Coche(EditionsEvenementV2.Destinataire c) => editions.Any(e => e.Cible is { } cible ? Meme(cible, c) : e.Destinataires.Any(d => d.ParDefaut == "1" && Meme(d, c)));
        var ajoutes = choisis.Where(c => !Coche(c)).ToList();
        var adressees = editions.Select(e => e.Cible is { EstDocumentInterne: false } || e.Destinataires.Any(d => d.ParDefaut == "1" && !d.EstDocumentInterne)).ToList();
        foreach (var e in editions)
        {
            var ecarte = EditionsEvenementV2.ImprimePoste(e.Parametres.GetValueOrDefault("CODE_MAQUETTE", "")) ? EditionsEvenementV2.Destinataire.SansImprime : EditionsEvenementV2.Destinataire.ImprimeSeul;
            var estCodeBarre = e.Parametres.GetValueOrDefault("CODE_MAQUETTE", "").EndsWith("CODE_BARRE", StringComparison.OrdinalIgnoreCase);
            bool Garde(EditionsEvenementV2.Destinataire d) => choisis.Any(c => Meme(d, c) && c.Volet != ecarte && (estCodeBarre || c.Volet != EditionsEvenementV2.Destinataire.CodeBarre));
            foreach (var d in e.Destinataires.Where(d => d.ParDefaut == "1" && !Garde(d))) d.ParDefaut = "0";
            if (e.Cible is { } cible && !Garde(cible)) e.Cible = new() { ParDefaut = "0", Code = Ecarte };
        }
        if (ajoutes.Count == 0) return (editions, []);
        // Ou l'ajouter : le seul courrier que le reglage adresse a quelqu'un (la convocation, pas le placet au document interne), a defaut la seule edition ordinaire.
        static string Maquette(EditionsEvenementV2.Edition e) => e.Parametres.GetValueOrDefault("CODE_MAQUETTE", "");
        static bool Annexe(EditionsEvenementV2.Edition e) => EditionsEvenementV2.ImprimePoste(Maquette(e)) || Maquette(e).EndsWith("CODE_BARRE", StringComparison.OrdinalIgnoreCase);
        var ordinaires = editions.Where((e, k) => adressees[k] && !Annexe(e)).ToList();
        if (ordinaires.DistinctBy(Maquette).Count() != 1) ordinaires = ordinaires.Where(e => e.Cible is null && !e.Coffre && !e.Courriels && e.Parametres.GetValueOrDefault("MODE_ENVOI", "") is "" or "LS").ToList();
        if (ordinaires.Count == 0) ordinaires = editions.Where((e, k) => !adressees[k] && !Annexe(e) && e.Cible is null && !e.Coffre && !e.Courriels).ToList();
        if (ordinaires.DistinctBy(Maquette).Count() != 1 && ajoutes.Count > 0) return (editions, [.. ajoutes.Select(a => $"le destinataire « {(a.EstDocumentInterne ? "DI" : a.Code)} », qu'aucune édition de l'événement ne propose")]);
        var courrier = ordinaires.Find(e => !e.Coffre && !e.Courriels) ?? ordinaires[0];
        var imprime = courrier.Parametres.GetValueOrDefault("MODE_ENVOI", "") is "LRAR" or "LR" ? editions.Find(e => EditionsEvenementV2.ImprimePoste(Maquette(e))) : null;
        foreach (var a in ajoutes)
            foreach (var e in new[] { a.Volet == EditionsEvenementV2.Destinataire.ImprimeSeul ? null : courrier, a.Volet == EditionsEvenementV2.Destinataire.SansImprime ? null : imprime }.OfType<EditionsEvenementV2.Edition>())
                if (e.Destinataires.FirstOrDefault(d => Meme(d, a)) is { } present) (present.ParDefaut, present.CoffreOuvert) = ("1", a.NomCoffre.Length > 0 && e.Parametres.GetValueOrDefault("MODE_ENVOI", "") is not ("LRAR" or "LR"));
                else { var copie = a.Copie(); (copie.ParDefaut, copie.CoffreOuvert) = ("1", a.NomCoffre.Length > 0 && e.Parametres.GetValueOrDefault("MODE_ENVOI", "") is not ("LRAR" or "LR")); e.Destinataires.Insert(0, copie); }
        return (editions, []);
    }

    /// <summary>Le code d'une edition deja adressee que l'agent a retiree : jamais ecrite.</summary>
    private const string Ecarte = "\u0000";

    /// <summary>Le message du geste : « N éditions en file : … » et ce que la V3 n'a pas repris ; vide sans maquette.</summary>
    internal static string Message(IReadOnlyCollection<Bilan> bilans)
    {
        var editions = bilans.SelectMany(b => b.Editions).ToList();
        var nonRepris = bilans.SelectMany(b => b.NonRepris).Distinct().ToList();
        var texte = new StringBuilder();
        if (editions.Count > 0)
            texte.Append($" {editions.Count} édition{(editions.Count > 1 ? "s" : "")} en file : {string.Join(" ; ", editions)}.");
        if (nonRepris.Count > 0)
            texte.Append($" Éditions non reprises par la V3 : {string.Join(" ; ", nonRepris)}.");
        return texte.ToString();
    }

    /// <summary>Le numero de la procedure collective puis de la prevention de l'instance, « » sans elles (ou dans une base de banc qui n'a pas leurs numeros).</summary>
    /// <summary>Les numeros d'une edition nee d'un evenement de l'instance : « role procedure repertoire » (voir CreerAsync).</summary>
    internal static async Task<string> NumerosAsync(GesteEnCours geste, int idInstance, string role, CancellationToken ct)
    {
        var repertoire = (await RoleEtRepertoireAsync(geste, idInstance, role, ct))[role.Length..].Trim();
        return string.Join(" ", new[] { role, await NumeroProcedureAsync(geste, idInstance, ct), repertoire }.Where(n => n.Length > 0));
    }

    /// <summary>« role repertoire » : les numeros d'une edition de l'instance elle-meme (sa facture, une de ses pieces).</summary>
    internal static async Task<string> RoleEtRepertoireAsync(GesteEnCours geste, int idInstance, string role, CancellationToken ct)
        => (await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct)).Contains("INSTN_NUM_REP_GENERAL")
           && await RelancesRsurv.Scalaire(geste, "SELECT INSTN_NUM_REP_GENERAL FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", idInstance)) is string { Length: > 0 } repertoire
            ? $"{role} {repertoire.Trim()}" : role;

    internal static async Task<string> NumeroProcedureAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var numeros = new List<string>();
        foreach (var (lien, table, cle, numero) in new[] { ("INSTN_ID_PRCLL", "v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_NUM_PC"), ("INSTN_ID_PREVE", "v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_NUM_PRV") })
            if ((await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct)).Contains(lien) && (await RelancesRsurv.ColonnesAsync(geste, table, ct)).Contains(numero)
                && await RelancesRsurv.Scalaire(geste, $"SELECT p.{numero} FROM v2.INSTANCE AS i JOIN {table} AS p ON p.{cle} = i.{lien} WHERE i.INSTN_ID_INSTN = @i", ct,
                    new SqlParameter("@i", idInstance)) is string { Length: > 0 } n) numeros.Add(n.Trim());
        return string.Join(" ", numeros);
    }

    // ------------------------------------------------------------------ L'OPPOSITION EXTERIEURE (condition IE)

    /// <summary>IsIPOppositionGreffeExterieur (Instance.cs:5644-5656) : la 1re decision a une voie de recours I1408 (VoieRecoursIPE,
    /// DecisionJudiciaire.cs:15) devant une juridiction exterieure renseignee. RIG v2 l'exige aussi differente du code du greffe
    /// (Common.CodeGreffeRig) : la base V3 du greffe ne porte pas ce code, la comparaison n'est pas faite (une voie de recours vers
    /// son propre greffe n'a pas de sens metier). Sans table VOIE_RECOURS : faux.</summary>
    internal static async Task<bool> OppositionExterieureAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.VOIE_RECOURS", ct);
        if (!col.Contains("VRCRS_ID_DCJDC") || !col.Contains("VRCRS_JURIDICTION_EXTERIEURE")) return false;
        return await RelancesRsurv.Scalaire(geste, SqlExterieure, ct, new SqlParameter("@i", idInstance)) is not (null or DBNull);
    }

    /// <summary>La requete d'<see cref="OppositionExterieureAsync"/> (@i = l'instance), partagee avec la fiche du suivi des preventions
    /// (ult_Juridiction_Exterieure, OPE_IPSUIVI.cs:862-864, la meme regle) ; a ne lancer que si v2.VOIE_RECOURS porte ses colonnes.</summary>
    internal const string SqlExterieure = """
        SELECT TOP (1) 1 FROM v2.VOIE_RECOURS AS v
        WHERE v.VRCRS_ID_DCJDC = (SELECT TOP (1) d.DCJDC_ID_DCJDC FROM v2.DECISION_JUDICIAIRE AS d WHERE d.DCJDC_ID_INSTN = @i
                                  ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC)
          AND UPPER(v.VRCRS_TYPE_RECOURS) = 'I1408' AND ISNULL(v.VRCRS_JURIDICTION_EXTERIEURE, '') <> ''
        """;

    // ------------------------------------------------------------------ LE BLOC ADRESSE

    /// <summary>
    /// Le bloc adresse d'une edition : AdresseBase.ReturnAdresseCompleteMinouMaj(0, false) (ADRESSE\AdresseBase.cs:928-986), lignes
    /// separees par « | » (AdresseMultiLignesPourEdition, :1087-1092 ; la forme des lignes de RIG_DEV, en tete). Lue dans rcs.Adresse ;
    /// le type de voie par son libelle ecran (ref.TypeVoie, _loadTypeVoie), le pays par le sien (ref.Pays, _loadPays) s'il n'est pas
    /// FRA. Vide si la base n'a pas la fiche, ou si l'adresse est introuvable.
    /// </summary>
    internal static async Task<string> BlocAdresseAsync(GesteEnCours geste, int idAdresse, CancellationToken ct)
        => geste.AdressesEnBloc.TryGetValue(idAdresse, out var connue) ? connue
         : geste.AdressesEnBloc[idAdresse] = await LignesAdresseAsync(geste, idAdresse, ct) is { } lignes ? Compacte(string.Join("|", lignes)) : "";

    // fix-ok: pas un correctif -- lot 18 (plan-0b5d53ce, 05/12/2026) : AJOUT. Cause mesurée : la liste préparatoire écrit AdresseComplete de RIG v2
    // (ADRESSE\AdresseBase.cs:918-925 = ReturnAdresseCompleteMinouMaj(1, false), séparateur espace, :948-950) ; le socle n'avait que le bloc multi-lignes.
    /// <summary>
    /// L'adresse sur UNE ligne, AdresseBase.AdresseComplete (ADRESSE\AdresseBase.cs:918-925) = ReturnAdresseCompleteMinouMaj(1, false) : les
    /// mêmes lignes que le bloc, séparées par un espace (CaractereDeSuite, :948-950), doubles espaces réduits. Null si la base n'a pas la fiche
    /// de l'adresse : AdresseComplete n'existe alors pas, et l'appelant écrit ce que RIG v2 écrit sans adresse (ListePreparatoireXmlV2).
    /// </summary>
    internal static async Task<string?> AdresseSurUneLigneAsync(GesteEnCours geste, int idAdresse, CancellationToken ct)
        => await LignesAdresseAsync(geste, idAdresse, ct) is { } lignes ? Compacte(string.Join(" ", lignes)) : null;

    /// <summary>Les lignes d'une adresse (voie, BP, code postal et localité, pays s'il n'est pas FRA), ou null si la base n'a pas la fiche.</summary>
    private static async Task<List<string>?> LignesAdresseAsync(GesteEnCours geste, int idAdresse, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "rcs.Adresse", ct);
        if (!col.Contains("Id") || !col.Contains("NomVoie")) return null;
        var colVoie = await RelancesRsurv.ColonnesAsync(geste, "ref.TypeVoie", ct);
        var colPays = await RelancesRsurv.ColonnesAsync(geste, "ref.Pays", ct);
        string A(string c) => col.Contains(c) ? $"a.{c}" : "CAST(NULL AS nvarchar(100))";
        var typeVoie = colVoie.Contains("Libelle") && col.Contains("TypeVoie")
            ? "ISNULL((SELECT TOP (1) tv.Libelle FROM ref.TypeVoie AS tv WHERE tv.Code = a.TypeVoie), a.TypeVoie)" : "CAST(NULL AS nvarchar(100))";
        var pays = colPays.Contains("Libelle") && col.Contains("Pays")
            ? "(SELECT TOP (1) py.Libelle FROM ref.Pays AS py WHERE py.Code = a.Pays)" : "CAST(NULL AS nvarchar(100))";
        await using var r = await geste.LireAsync($"""
            SELECT {A("TypeSpecial")} AS TypeSpecial, {A("ValeurSpecial")} AS ValeurSpecial, {A("PreAdresse")} AS PreAdresse,
                   {A("NumeroVoie")} AS NumeroVoie, {A("ComplementNumero")} AS ComplementNumero, {typeVoie} AS TypeVoie, a.NomVoie,
                   {A("BoitePostale")} AS BoitePostale, {A("SuiteAdresse")} AS SuiteAdresse, {A("CodePostal")} AS CodePostal,
                   {A("Localite")} AS Localite, {A("Cedex")} AS Cedex, {A("Pays")} AS Pays, {pays} AS LibellePays
            FROM rcs.Adresse AS a WHERE a.Id = @id
            """, ct, new SqlParameter("@id", idAdresse));
        if (!await r.ReadAsync(ct)) return null;
        string T(string c) => FormeLigne.Texte(r, c);
        var lignes = new List<string>();
        void Ligne(string texte) { if (texte.Trim().Length > 0) lignes.Add(texte.Trim()); }
        var special = T("TypeSpecial").Trim() switch { "T" => "Toque", "C" => "Case", "B" => "Boîte Greffe", "O" => "Boîte Ordre", _ => "" };
        if (special.Length > 0) Ligne(T("ValeurSpecial").Length > 0 ? $"{special} n° {T("ValeurSpecial")}" : special);
        if (T("PreAdresse").Length > 0) lignes.Add(T("PreAdresse"));
        Ligne($"{T("NumeroVoie")} {T("ComplementNumero")} {T("TypeVoie")} {T("NomVoie")}");
        Ligne((T("BoitePostale").Length > 0 ? $"BP {T("BoitePostale")} " : "") + T("SuiteAdresse"));
        var cedex = T("Cedex");
        Ligne($"{T("CodePostal")} {T("Localite")} {(cedex.Length > 0 ? "CEDEX " : "")}{(cedex != "." ? cedex : "")}");
        var codePays = T("Pays").Trim();
        if (codePays.Length > 0 && codePays != "FRA" && T("LibellePays").Length > 0) lignes.Add(T("LibellePays"));
        return lignes;
    }

    /// <summary>Le texte d'une adresse sans bord ni double espace (la compaction de RIG v2, ReturnAdresseCompleteMinouMaj :976-978).</summary>
    private static string Compacte(string texte)
    {
        var bloc = texte.Trim();
        while (bloc.Contains("  ", StringComparison.Ordinal)) bloc = bloc.Replace("  ", " ", StringComparison.Ordinal);
        return bloc;
    }
}
