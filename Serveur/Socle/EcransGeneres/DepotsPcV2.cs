using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// DEPOSER SUR UNE PROCEDURE COLLECTIVE COMME RIG v2 : ce que « Dépôts d'événement PC » (PROC_DEP, processus DEPPC) et
/// « Dépôts PC en masse » (PROC_DEPPCM) partagent (plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026) -- la PC par son
/// numero, le code d'evenement avec depot, et l'ecriture d'un evenement SURVENU et de son depot numerote. Lecteurs :
/// LecteurDepotsEvenementPc.cs, LecteurDepotsPcEnMasse.cs ; ecrivains : EcrivainDepotsEvenementPc.cs,
/// EcrivainDepotsPcEnMasse.cs.
///
/// SOURCE (ancien RIG) :
///   - la PC se designe par son numero (PRCLL_NUM_PC ; OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:121-123) ; une PC tenue par une
///     autre demande n'entre pas en saisie (procedureCollective.Lock, PROC_DEPPC.cs:45-53 ; sequenceur 2P,
///     ProcedureCollective.cs:812) ;
///   - les codes proposes : ceux qui portent un depot PC (R_CODEEVEPRO_AVEC_DEPOT_PC = 1, ULT_COMBO_CODE_EVE_PRO.cs:79 ; le
///     depot est obligatoire : MetierDepotPcObligatoire, PROC_DEPPC.cs:33-36, ETP_DEPPCM.cs:49) ;
///   - l'evenement : CreateEvenementProcedure(pc, code, survenu) (EvenementProcedure.cs) -- survenu, delai non expire, numero
///     source GUID, type d'evenement du code, piece numerisee si le code le demande pour une PC
///     (R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, nature et deposant GED du code) ; ajoute a la PC puis TOUS les evenements de la
///     PC renumerotes : survenu, puis date, puis date maxi / mini / fixe (ProcedureCollective.cs:567-575,
///     EvenementProcedure.DateMaxiMiniouFixe) ;
///   - le depot : categorie du code (R_CODEEVEPRO_CATEGORIE_DEPOT, OPE_DEPOT.cs:180-181), date = date de travail
///     (OPE_DEPOT.cs:192), numero dans la serie de la categorie (CATEGORIE_DEPOT.R_CATEGORIED_TYPE_NUM_DEPOT, annee du depot,
///     OPE_DEPOT.cs:219-223), numero source GUID (DepotPC.cs:24), etat info 1 (DepotPC.cs:257) ;
///   - la demande, sur la PC : nom = nom de l'affaire, indicatif et numeros = numero de PC, sequenceur 2P
///     (ProcedureCollective.CreateDemande, ProcedureCollective.cs:811-814), validee.
/// </summary>
internal static partial class DepotsPcV2
{
    /// <summary>Le sequenceur d'une procedure collective dans DOSSIER_DEMANDE (ProcedureCollective.cs:812).</summary>
    internal const string SequenceurPc = "2P";

    /// <summary>La PC qui recoit le depot ; son client (le compte PC, PRCLL_ID_CLIEN) quand la base le porte.</summary>
    internal sealed record Pc(int Id, string Numero, string Nom, bool Forfait, int? IdClient = null);

    /// <summary>La PC de numero <paramref name="numero"/> ; null si la base ne la porte pas.</summary>
    internal static async Task<Pc?> TrouverAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        var client = (await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct)).Contains("PRCLL_ID_CLIEN") ? "p.PRCLL_ID_CLIEN" : "CAST(NULL AS int)";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) p.PRCLL_ID_PRCLL, p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, CONVERT(bit, ISNULL(p.PRCLL_FORFAIT_FACTURE, 0)) AS Forfait,
                   {client} AS IdClient
            FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_NUM_PC = @n ORDER BY p.PRCLL_ID_PRCLL
            """, ct, new SqlParameter("@n", numero));
        return await r.ReadAsync(ct)
            ? new Pc(Convert.ToInt32(r["PRCLL_ID_PRCLL"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "PRCLL_NUM_PC"),
                     FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE"), r["Forfait"] is true, r["IdClient"] is int c ? c : null)
            : null;
    }

    /// <summary>LE DEPOT SUR UNE PREVENTION (PROC_DEPPRV, processus DEPPR) : la prevention de numero <paramref name="numero"/> (PREVE_NUM_PRV),
    /// sous la forme d'une <see cref="Pc"/> -- jamais au forfait (EvenementProcedure.HF, :3989 : « if (prevention != null) return true »),
    /// son client (le compte prevention, PREVE_ID_CLIEN : opeFacturation.ListeClient.Add(prevention.client), PROC_DEPPRV.cs:100-101) ; null si
    /// la base ne la porte pas.</summary>
    internal static async Task<Pc?> TrouverPreventionAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PREVENTION", ct);
        if (!colonnes.Contains("PREVE_NUM_PRV")) return null;
        var client = colonnes.Contains("PREVE_ID_CLIEN") ? "p.PREVE_ID_CLIEN" : "CAST(NULL AS int)";
        var nom = colonnes.Contains("PREVE_NOM_AFFAIRE") ? "p.PREVE_NOM_AFFAIRE" : "CAST(NULL AS varchar(1))";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) p.PREVE_ID_PREVE, p.PREVE_NUM_PRV, {nom} AS Nom, {client} AS IdClient
            FROM v2.PREVENTION AS p WHERE p.PREVE_NUM_PRV = @n ORDER BY p.PREVE_ID_PREVE
            """, ct, new SqlParameter("@n", numero));
        return await r.ReadAsync(ct)
            ? new Pc(Convert.ToInt32(r["PREVE_ID_PREVE"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "PREVE_NUM_PRV"), FormeLigne.Texte(r, "Nom"),
                     false, r["IdClient"] is int c ? c : null)
            : null;
    }

    /// <summary>Le code d'evenement avec depot PC : son type, sa categorie et la serie de son numero de depot, sa piece numerisee ; son
    /// developpe pour edition (le texte de l'evenement, EvenementProcedure.ConstructionTexte) et son annonce BODACC (AVEC_BODACC, TYPE_BODACC) ;
    /// sa publicite JAL (AVEC_PUB_RESSORT, TYPE_PUB_RESSORT, TYPE_JAL : OPE_PUBLICITE, lot 37 du plan-0b5d53ce).</summary>
    internal sealed record CodeAvecDepot(string Code, string TypeEvePro, string Categorie, string? SerieDepot, bool PieceNumerisee,
                                         string? NatureDocGed, string? TypeDeposantGed, string Developpe = "", bool AvecBodacc = false,
                                         string? TypeBodacc = null, bool AvecDepot = true, bool AvecPub = false, string? TypePub = null,
                                         string? TypeJal = null);

    /// <summary>Le code <paramref name="code"/> s'il est propose (AVEC_DEPOT_PC = 1) ; null sinon. Une colonne absente (un banc) : vide.</summary>
    // fix-ok: ajout, pas un correctif (lot 8, plan-0b5d53ce, 03/12/2026) -- le developpe et le BODACC du code, lus pour le texte de
    // l'evenement et l'annonce que l'en-tete NON REPRIS des deux ecrivains de depot PC nommait.
    // fix-ok: ajout, pas un correctif (lot 8, plan-0b5d53ce, 03/12/2026) -- avecDepot = false : tout code d'evenement PC (les evenements
    // saisis a la creation d'une PC, PROC_NPC), son depot seulement s'il en a un (AvecDepot).
    internal static async Task<CodeAvecDepot?> CodeAsync(GesteEnCours geste, string code, CancellationToken ct, bool avecDepot = true)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        string C(string nom, string vide) => colonnes.Contains(nom) ? $"c.{nom}" : $"{vide} AS {nom}";
        await using var r = await geste.LireAsync($"""
            SELECT c.R_CODEEVEPRO_VALEUR, c.R_CODEEVEPRO_TYPE_EVE_PRO, c.R_CODEEVEPRO_CATEGORIE_DEPOT, cd.TypeNumeroDepot AS R_CATEGORIED_TYPE_NUM_DEPOT,
                   CONVERT(bit, ISNULL(c.R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, 0)) AS PieceNumerisee,
                   c.R_CODEEVEPRO_NATURE_DOC_GED, c.R_CODEEVEPRO_TYPE_DEPOSANT_GED, {C("R_CODEEVEPRO_DEVELOPPE_EDIT", "CAST(NULL AS varchar(1))")},
                   {C("R_CODEEVEPRO_AVEC_BODACC", "CAST(0 AS bit)")}, {C("R_CODEEVEPRO_TYPE_BODACC", "CAST(NULL AS varchar(1))")},
                   CONVERT(bit, ISNULL(c.R_CODEEVEPRO_AVEC_DEPOT_PC, 0)) AS AvecDepot,
                   {C("R_CODEEVEPRO_AVEC_PUB_RESSORT", "CAST(NULL AS varchar(1))")}, {C("R_CODEEVEPRO_TYPE_PUB_RESSORT", "CAST(NULL AS varchar(5))")},
                   {C("R_CODEEVEPRO_TYPE_JAL", "CAST(NULL AS varchar(5))")}
            FROM v2.CODE_EVE_PRO AS c LEFT JOIN rcs.CategorieDepot AS cd ON cd.Code = c.R_CODEEVEPRO_CATEGORIE_DEPOT
            WHERE c.R_CODEEVEPRO_VALEUR = @c{(avecDepot ? " AND c.R_CODEEVEPRO_AVEC_DEPOT_PC = 1" : "")}
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        string? Opt(string colonne) => r[colonne] is string s && s.Trim().Length > 0 ? s.Trim() : null;
        return new CodeAvecDepot(FormeLigne.Texte(r, "R_CODEEVEPRO_VALEUR"), FormeLigne.Texte(r, "R_CODEEVEPRO_TYPE_EVE_PRO"),
            FormeLigne.Texte(r, "R_CODEEVEPRO_CATEGORIE_DEPOT"), Opt("R_CATEGORIED_TYPE_NUM_DEPOT"), r["PieceNumerisee"] is true,
            Opt("R_CODEEVEPRO_NATURE_DOC_GED"), Opt("R_CODEEVEPRO_TYPE_DEPOSANT_GED"), r["R_CODEEVEPRO_DEVELOPPE_EDIT"] as string ?? "",
            r["R_CODEEVEPRO_AVEC_BODACC"] is true, Opt("R_CODEEVEPRO_TYPE_BODACC"), r["AvecDepot"] is true,
            // AVEC_PUB_RESSORT est un varchar(1) : « 1 » quand le code porte une publicite (OPE_EVENEMENT.cs:592-603, MetierPubliciteVisible).
            Opt("R_CODEEVEPRO_AVEC_PUB_RESSORT") == "1", Opt("R_CODEEVEPRO_TYPE_PUB_RESSORT"), Opt("R_CODEEVEPRO_TYPE_JAL"));
    }

    /// <summary>Le champ « Catégorie de dépôt » d'un depot (ULTCBCategorieDepot d'OPE_DEPOT).</summary>
    internal const string ChampCategorie = "Catégorie de dépôt";

    /// <summary>
    /// LA CATEGORIE DU DEPOT (OPE_DEPOT.EvenementCodeOrDate_AfterChangementValeur, :174-183) : celle du code d'evenement est IMPOSEE (la liste
    /// passe en lecture seule) ; un code sans categorie laisse l'agent la CHOISIR dans CATEGORIE_DEPOT (RIG_DEV, lu le 03/12/2026 : EXTGRF
    /// « dépôt pièces greffe extérieur », sans categorie, depose en DIV, DIV2026/00688 de la PC 2026EX0008). Rend le code avec la categorie et
    /// la serie de son numero de depot, ou le refus (le champ a mettre en rouge). Un code sans depot est rendu tel quel.
    /// </summary>
    internal static async Task<(CodeAvecDepot? Code, string? Refus)> CategorieAsync(GesteEnCours geste, CodeAvecDepot code, string? saisie, CancellationToken ct)
    {
        var choisie = (saisie ?? "").Trim();
        if (!code.AvecDepot) return (code, null);
        if (code.Categorie.Trim().Length > 0)
            return choisie.Length == 0 || string.Equals(choisie, code.Categorie.Trim(), StringComparison.OrdinalIgnoreCase)
                ? (code, null)
                : (null, $"Le code « {code.Code} » impose la catégorie de dépôt « {code.Categorie.Trim()} » (RIG v2 la fixe) : « {choisie} » n'est pas permise.");
        if (choisie.Length == 0)
            return (null, $"Le code « {code.Code} » ne porte pas de catégorie de dépôt : choisissez-la (« {ChampCategorie} »), comme dans RIG v2.");
        await using var r = await geste.LireAsync("SELECT Code AS R_CATEGORIED_VALEUR, TypeNumeroDepot AS R_CATEGORIED_TYPE_NUM_DEPOT FROM rcs.CategorieDepot WHERE Code = @c",
            ct, new SqlParameter("@c", choisie));
        if (!await r.ReadAsync(ct)) return (null, $"La catégorie de dépôt « {choisie} » n'existe pas dans la base du greffe (CATEGORIE_DEPOT).");
        var serie = r["R_CATEGORIED_TYPE_NUM_DEPOT"] is string s && s.Trim().Length > 0 ? s.Trim() : null;
        return (code with { Categorie = FormeLigne.Texte(r, "R_CATEGORIED_VALEUR").Trim(), SerieDepot = serie }, null);
    }

    /// <summary>Le refus d'un code qui n'est pas dans la liste de l'etape (codes avec depot PC).</summary>
    internal static string CodeNonPropose(string code)
        => $"Le code « {code} » n'est pas un événement avec dépôt PC dans la base du greffe (seuls ces codes sont proposés, le dépôt étant obligatoire).";

    /// <summary>Le depot ecrit : ses numeros, sa demande et son affaire, son numero source (l'entite source du certificat),
    /// l'evenement a venir lie que son code a cree (null sinon) et le numero source de l'evenement survenu (MentionsOfficeV2).</summary>
    internal sealed record DepotEcrit(int IdEvenement, int IdDepot, string NumeroDepot, int IdDemande, string NumeroDemande, int IdAffaire,
                                      string NumeroSourceDepot, int? IdFutur, string? CodeFutur, string NumeroSourceEvenement = "");

    /// <summary>
    /// ECRIT, sur la PC <paramref name="pc"/>, la demande validee de code <paramref name="codeProcessus"/> (fille de
    /// <paramref name="mere"/> si donnee), l'evenement survenu <paramref name="code"/> du <paramref name="date"/>, la renumerotation
    /// des evenements de la PC, et le depot numerote. Un numero refuse : rien d'ecrit (la transaction du geste annule tout).
    /// </summary>
    internal static async Task<(DepotEcrit? Depot, string? Refus)> EcrireAsync(GesteEnCours geste, string codeProcessus, Pc pc,
        CodeAvecDepot code, DateTime date, int? mere, CancellationToken ct, string porteur = PorteurPc, DocumentRecu? recu = null)
    {
        var dateDepot = recu?.DateDepot ?? geste.Maintenant.Date;
        if (code.SerieDepot is null)
            return (null, $"La catégorie de dépôt « {code.Categorie} » du code « {code.Code} » n'a pas de série de numéros dans la base du greffe.");
        var (numero, refus) = await NumeroAsync(geste, code.SerieDepot, dateDepot.Year, ct);
        if (numero is null) return (null, refus);

        // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : le depot PC creait sa demande sans arrivee ni ligne du rapport
        // (CreerDemandeAsync seul, CreationV2.cs:386) ; CreerDemandeAvecArriveeAsync les pose dans le meme geste (Demande.cs:476-517).
        // Un document recu au coffre-fort a deja sa demande et son arrivee : elle est validee, et garde son nom derriere celui de l'affaire (OPE_DCOFFRE.cs, ValidationSauver).
        var (demande, refusDemande) = recu is null ? await CreerDemandeAvecArriveeAsync(geste, codeProcessus, "V", ct) : (await ReprendreAsync(geste, recu, ct), null);
        if (demande is null) return (null, refusDemande);
        await RattacherAsync(geste, demande, recu is null ? pc.Nom : $"{pc.Nom} : {recu.Nom}", pc.Numero, pc.Numero, porteur == PorteurPrevention ? CreationPcV2.SequenceurPrevention : SequenceurPc,
            pc.Id.ToString(CultureInfo.InvariantCulture), ct);
        if (mere is { } idMere)
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_DMND_MERE = @mere WHERE DMND_ID_DMND = @id", ct,
                new SqlParameter("@mere", idMere), new SqlParameter("@id", demande.Id));

        var survenu = await EcrireSurvenuAsync(geste, pc.Id, code, date, ct, porteur);
        var (depot, sourceDepot) = await EcrireDepotPcAsync(geste, survenu.Id, numero, code.Categorie, dateDepot, ct);
        if (recu is not null)
            await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
                { ["DSSDM_ID_DMND"] = demande.Id, ["DSSDM_CODE_SEQUENCEUR"] = "2D", ["DSSDM_VALEUR_SEQUENCEUR"] = depot.ToString(CultureInfo.InvariantCulture) }, ct);
        return (new DepotEcrit(survenu.Id, depot, numero, demande.Id, demande.Numero, demande.IdAffaire, sourceDepot, survenu.IdFutur, survenu.CodeFutur,
            survenu.NumeroSource), null);
    }

    /// <summary>« code jj/mm/aaaa » : le code d'evenement de la base et sa date, ou le refus de la ligne.</summary>
    // fix-ok: mesure sur le banc EcransGeneresBase (bloc 11 de PROC_NPC.gestes, 03/12/2026) -- « La ligne « D15SANS 01/12/2026 » est illisible » :
    // CreationV2.Date ne lit que « aaaa-mm-jj » (le format des champs date), la ligne saisie porte « jj/mm/aaaa » ; et une valeur du banc n'a
    // pas de retour a la ligne : les lignes se separent aussi par « ; ».
    internal static async Task<(CodeAvecDepot? Code, DateTime? Date, string? Refus)> LigneEvenementAsync(GesteEnCours geste, string ligne, CancellationToken ct)
    {
        // « code date [catégorie de dépôt] » : la categorie, pour un code avec depot qui n'en porte pas (OPE_DEPOT.cs:174-183).
        var morceaux = ligne.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (morceaux.Length is < 2 or > 3 || (Date(morceaux[1]) ?? (DateTime.TryParseExact(morceaux[1], "dd/MM/yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var fr) ? fr : null)) is not { } d)
            return (null, null, $"La ligne « {ligne} » est illisible : un événement par ligne, son code, sa date, puis la catégorie de dépôt si le code " +
                                "n'en porte pas (« 1RJ 11/03/2026 », « EXTGRF 18/03/2026 DIV »).");
        if (await CodeAsync(geste, morceaux[0], ct, avecDepot: false) is not { } lu)
            return (null, null, $"Le code d'événement « {morceaux[0]} » n'existe pas dans la base du greffe (CODE_EVE_PRO).");
        var (code, refus) = await CategorieAsync(geste, lu, morceaux.Length == 3 ? morceaux[2] : null, ct);
        return code is null ? (null, null, refus) : (code, d, null);
    }

    /// <summary>Les lignes d'une zone de saisie : une par ligne, ou separees par « ; » (une valeur du banc n'a pas de retour a la ligne).</summary>
    internal static IEnumerable<string> Lignes(string texte)
        => texte.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>L'evenement survenu ecrit : son id, son numero source, et l'evenement a venir que son code a cree (null sinon).</summary>
    internal sealed record SurvenuEcrit(int Id, string NumeroSource, int? IdFutur, string? CodeFutur);

    /// <summary>La colonne qui porte un evenement : la PC (EVNPR_ID_PRCLL) ou la prevention (EVNPR_ID_PREVE). RIG v2 traite les deux de la
    /// meme facon (EvenementProcedure.creationEvenementFutur, branche PREVENTION / PROCEDURE_COLLECTIVE, EvenementProcedure.cs:1789-1797 ;
    /// Prevention.Sauve, Prevention.cs:2475-2483 : EVNPR_ID_PREVE).</summary>
    internal const string PorteurPc = "EVNPR_ID_PRCLL", PorteurPrevention = "EVNPR_ID_PREVE";

    /// <summary>
    /// ECRIT sur la PC <paramref name="idPc"/> l'evenement SURVENU <paramref name="code"/> du <paramref name="date"/> et son texte, l'evenement
    /// A VENIR que son code porte, puis renumerote les evenements de la PC (le depot d'un evenement PC, la creation d'une PC : PROC_NPC).
    /// <paramref name="avecFutur"/> faux : sans l'evenement a venir (AddEvenementProcedureSurvenuSansCreationAutoEveFutur : une publicite en attente
    /// dont EVNPA_EP_FUTUR_PC_A_CREER est faux, EvenementProcedureEnAttente.Traiter, RigMetier\JUDICIAIRE\EvenementProcedureEnAttente.cs:540-546).
    /// </summary>
    internal static async Task<SurvenuEcrit> EcrireSurvenuAsync(GesteEnCours geste, int idPc, CodeAvecDepot code, DateTime date, CancellationToken ct,
                                                               string porteur = PorteurPc, bool avecFutur = true)
    {
        var numeroSource = Guid.NewGuid().ToString().ToUpperInvariant();
        var texte = (await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct)).Contains("EVNPR_TEXTE");
        var valeurs = new Dictionary<string, object?>
        {
            [porteur] = idPc, ["EVNPR_CODE_EVE_PRO"] = code.Code, ["EVNPR_DATE"] = date.Date, ["EVNPR_SURVENU"] = true,
            ["EVNPR_DELAI_EXPIRE"] = false, ["EVNPR_NUMERO_SOURCE"] = numeroSource,
            ["EVNPR_TYPE_EVE_PRO"] = code.TypeEvePro.Length > 0 ? code.TypeEvePro[..1] : null, ["EVNPR_AVEC_PIECE_NUMERISE"] = code.PieceNumerisee,
            ["EVNPR_NATURE_DOC_GED"] = code.PieceNumerisee ? code.NatureDocGed : null,
            ["EVNPR_TYPE_DEPOSANT_GED"] = code.PieceNumerisee ? code.TypeDeposantGed : null,
        };
        if (texte) valeurs["EVNPR_TEXTE"] = TexteSurvenu(date, code.Developpe);
        var evenement = await InsererAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", valeurs, ct);
        // L'evenement A VENIR que le code du survenu porte (« Création d'évenement futur sur survenu », OPE_EVENEMENT.cs:1587-1608),
        // ajoute a la PC AVANT la renumerotation, comme AddEvenementProcedureFuturOuExpire.
        var futur = avecFutur ? await FuturLieAsync(geste, idPc, code.Code, date.Date, numeroSource, texte, ct, porteur) : null;
        await RenumeroterAsync(geste, idPc, ct, porteur);
        return new SurvenuEcrit(evenement, numeroSource, futur?.Id, futur?.Code);
    }

    /// <summary>LE TEXTE DE LA CONVOCATION d'un evenement de procedure SAISI a l'ecran (OPE_EVENEMENT.ULTTBTexteConvocEvePro_VisibleChanged, :1443-1451) : celui du code, qu'il porte la convocation ou non --
    /// RIG_DEV : 4COL et 8TAX saisis en MPC l'ont, les 1 093 8TAX nes d'un traitement ne l'ont pas. Lot 38 du plan-9ec7f16d.</summary>
    internal static async Task PoserConvocationAsync(GesteEnCours geste, int idEvenement, string code, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct)).Contains("R_CODEEVEPRO_TEXTE_CONVOC") || !(await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct)).Contains("EVNPR_TEXTE_CONVOC")) return;
        if (await RelancesRsurv.Scalaire(geste, "SELECT CONVERT(varchar(max), R_CODEEVEPRO_TEXTE_CONVOC) FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct, new SqlParameter("@c", code)) is string { Length: > 0 } texte)
            await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_TEXTE_CONVOC = @t WHERE EVNPR_ID_EVNPR = @e", ct, new SqlParameter("@t", texte), new SqlParameter("@e", idEvenement));
    }

    /// <summary>LE DEPOT PC de l'evenement <paramref name="idEvenement"/> : numero <paramref name="numero"/>, date du jour, categorie du code.
    /// Rend son id et son numero source (l'entite source du certificat).</summary>
    internal static async Task<(int Id, string NumeroSource)> EcrireDepotPcAsync(GesteEnCours geste, int idEvenement, string numero, string categorie,
        DateTime dateDepot, CancellationToken ct)
    {
        var sourceDepot = Guid.NewGuid().ToString().ToUpperInvariant();
        var depot = await InsererAsync(geste, "v2.DEPOT_PC", "DPTPC_ID_DPTPC", new Dictionary<string, object?>
        {
            ["DPTPC_ID_EVNPR"] = idEvenement, ["DPTPC_NUM_DEPOT"] = numero, ["DPTPC_DATE"] = dateDepot, ["DPTPC_CATEGORIE_DEPOT"] = categorie,
            ["DPTPC_ETAT_INFO"] = "1", ["DPTPC_NUMERO_SOURCE"] = sourceDepot, ["DPTPC_TOP_EXPERIAN"] = false,
        }, ct);
        return (depot, sourceDepot);
    }

    /// <summary>
    /// UN EVENEMENT A VENIR SAISI (EtapePCEvenementFutur, PROC_NPC.cs:72-74 ; OPE_EVENEMENT) : le code, non survenu, non expire, « au plus tard
    /// le » <paramref name="maxi"/> (la date que la grille des evenements a venir saisit), son type et sa piece numerisee PC, son texte (« Au plus
    /// tard le jj/mm/aaaa, » + developpe) ; puis la renumerotation. Rend son id.
    /// </summary>
    internal static async Task<int> EcrireAVenirAsync(GesteEnCours geste, int idPc, CodeAvecDepot code, DateTime maxi, CancellationToken ct,
                                                      string porteur = PorteurPc)
    {
        var valeurs = new Dictionary<string, object?>
        {
            [porteur] = idPc, ["EVNPR_CODE_EVE_PRO"] = code.Code, ["EVNPR_SURVENU"] = false, ["EVNPR_DELAI_EXPIRE"] = false,
            ["EVNPR_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            ["EVNPR_TYPE_EVE_PRO"] = code.TypeEvePro.Length > 0 ? code.TypeEvePro[..1] : null, ["EVNPR_AVEC_PIECE_NUMERISE"] = code.PieceNumerisee,
            ["EVNPR_NATURE_DOC_GED"] = code.PieceNumerisee ? code.NatureDocGed : null,
            ["EVNPR_TYPE_DEPOSANT_GED"] = code.PieceNumerisee ? code.TypeDeposantGed : null, ["EVNPR_DATE_MAXI"] = maxi.Date,
        };
        if ((await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct)).Contains("EVNPR_TEXTE"))
            valeurs["EVNPR_TEXTE"] = TexteAVenir(null, maxi.Date, null, code.Developpe);
        var id = await InsererAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", valeurs, ct);
        await RenumeroterAsync(geste, idPc, ct, porteur);
        return id;
    }

    /// <summary>La renumerotation des evenements de la PC (ou de la prevention : <paramref name="porteur"/>) (EVNPR_NUM_ORDRE) : les a venir
    /// d'abord, puis par date.</summary>
    internal static Task RenumeroterAsync(GesteEnCours geste, int idPc, CancellationToken ct, string porteur = PorteurPc) =>
        // fix-ok: mesure le 26/11/2026 (banc EcransGeneresBase, 500 « ecrit : e ») -- le garde d'ecriture du socle lit la table
        // qui suit UPDATE : la cible s'ecrit par son nom v2.*, jamais par un alias.
        geste.EcrireAsync($"""
            UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_NUM_ORDRE = n.Ordre
            FROM (SELECT EVNPR_ID_EVNPR, CONVERT(smallint, ROW_NUMBER() OVER (ORDER BY ISNULL(EVNPR_SURVENU, 0), EVNPR_DATE,
                         COALESCE(EVNPR_DATE_MAXI, EVNPR_DATE_MINI, EVNPR_DATE_FIXE), EVNPR_ID_EVNPR)) AS Ordre
                  FROM v2.EVENEMENT_PROCEDURE WHERE {(porteur == PorteurPrevention ? PorteurPrevention : PorteurPc)} = @pc AND EVNPR_CODE_EVE_PRO IS NOT NULL) AS n
            WHERE n.EVNPR_ID_EVNPR = v2.EVENEMENT_PROCEDURE.EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@pc", idPc));


    // ------------------------------------------------------------ L'EVENEMENT A VENIR LIE (lot 8, plan-0b5d53ce, 03/12/2026)
    // fix-ok: ajout, pas un correctif (lot 8, plan-0b5d53ce) -- l'en-tete NON REPRIS de EcrivainDepotsEvenementPc / EcrivainDepotsPcEnMasse
    // nommait la facture, le certificat et les evenements a venir ; ils s'ecrivent ici, partages par les deux ecrivains (PC, client, futur,
    // articles, certificat : plusieurs editions d'un meme ajout).

    /// <summary>
    /// EvenementProcedure.creationEvenementFutur, branche PROCEDURE_COLLECTIVE (Outils\DLL\RigMetier\JUDICIAIRE\EvenementProcedure.cs:
    /// 1788-1795) : le code futur PC du survenu (R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR) et ses trois dates, calculees depuis la date du survenu
    /// avec les delais PC du code SURVENU (Outils.CalculDate{Fixe,Maxi,Mini}EveProSurvenuProcedurePrevention, Fonctions diverses\Outils.cs:
    /// 419-490 : les mois, sinon les jours, sinon les semaines x 7). Puis AddEvenementProcedureFuturOuExpire (IEntiteJudiciaire.cs:159-197) :
    /// aucune date -> rien ; plusieurs -> la fixe, sinon la maxi, sinon la mini ; un evenement au code futur, non survenu, non expire, sans
    /// date, au type et a la piece numerisee PC de SON code (CreateEvenementProcedure), lie au numero source du survenu (:1800). Une base
    /// sans ces colonnes (un banc) ne cree rien.
    /// </summary>
    internal static async Task<(int Id, string Code)?> FuturLieAsync(GesteEnCours geste, int idPc, string codeSurvenu, DateTime depuis,
                                                                   string numeroSource, bool texte, CancellationToken ct, string porteur)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        if (!colonnes.Contains("R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR")) return null;
        string[] delais = [.. new[] { "FIXE", "MAXI", "MINI" }.SelectMany(t => new[] { $"MOIS_DATE_{t}_PC", $"JOURS_DATE_{t}_PC", $"SEMAINES_DATE_{t}_PC" })];
        string Colonne(string nom) => colonnes.Contains("R_CODEEVEPRO_" + nom) ? "R_CODEEVEPRO_" + nom : $"CAST(NULL AS int) AS R_CODEEVEPRO_{nom}";
        string? codeFutur;
        var n = new Dictionary<string, int?>();
        await using (var r = await geste.LireAsync($"""
            SELECT R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR, {string.Join(", ", delais.Select(Colonne))}
            FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", codeSurvenu)))
        {
            if (!await r.ReadAsync(ct)) return null;
            codeFutur = FormeLigne.Texte(r, "R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR") is { Length: > 0 } f ? f : null;
            foreach (var d in delais)
                n[d] = r["R_CODEEVEPRO_" + d] is DBNull ? null : Convert.ToInt32(r["R_CODEEVEPRO_" + d], CultureInfo.InvariantCulture);
        }
        if (codeFutur is null) return null;
        DateTime? Delai(string t) => EvenementsProcedureV2.Delai(depuis, n[$"MOIS_DATE_{t}_PC"], n[$"JOURS_DATE_{t}_PC"], n[$"SEMAINES_DATE_{t}_PC"]);
        var (fixe, maxi, mini) = (Delai("FIXE"), Delai("MAXI"), Delai("MINI"));
        if (fixe is null && maxi is null && mini is null) return null;
        if (fixe is not null) (maxi, mini) = (null, null);
        else if (maxi is not null) mini = null;

        // CreateEvenementProcedure(PC, codeFutur, false...) : le type et la piece numerisee PC du code futur.
        string? type = null, nature = null, deposant = null;
        var piece = false;
        var developpe = "";
        var avecDeveloppe = colonnes.Contains("R_CODEEVEPRO_DEVELOPPE_EDIT");
        await using (var r = await geste.LireAsync($"""
            SELECT R_CODEEVEPRO_TYPE_EVE_PRO, CONVERT(bit, ISNULL(R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, 0)) AS Piece, R_CODEEVEPRO_NATURE_DOC_GED,
                   R_CODEEVEPRO_TYPE_DEPOSANT_GED, {(avecDeveloppe ? "R_CODEEVEPRO_DEVELOPPE_EDIT" : "CAST(NULL AS varchar(1)) AS R_CODEEVEPRO_DEVELOPPE_EDIT")}
            FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", codeFutur)))
            if (await r.ReadAsync(ct))
            {
                type = FormeLigne.Texte(r, "R_CODEEVEPRO_TYPE_EVE_PRO") is { Length: > 0 } t ? t[..1] : null;
                piece = r["Piece"] is true;
                nature = piece && FormeLigne.Texte(r, "R_CODEEVEPRO_NATURE_DOC_GED") is { Length: > 0 } na ? na : null;
                deposant = piece && FormeLigne.Texte(r, "R_CODEEVEPRO_TYPE_DEPOSANT_GED") is { Length: > 0 } de ? de : null;
                developpe = r["R_CODEEVEPRO_DEVELOPPE_EDIT"] as string ?? "";
            }
        var valeurs = new Dictionary<string, object?>
        {
            [porteur] = idPc, ["EVNPR_CODE_EVE_PRO"] = codeFutur, ["EVNPR_SURVENU"] = false, ["EVNPR_DELAI_EXPIRE"] = false,
            ["EVNPR_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(), ["EVNPR_TYPE_EVE_PRO"] = type, ["EVNPR_AVEC_PIECE_NUMERISE"] = piece,
            ["EVNPR_NATURE_DOC_GED"] = nature, ["EVNPR_TYPE_DEPOSANT_GED"] = deposant,
            ["EVNPR_DATE_FIXE"] = fixe, ["EVNPR_DATE_MAXI"] = maxi, ["EVNPR_DATE_MINI"] = mini, ["EVNPR_NUMERO_SOURCE_EP_LIE"] = numeroSource,
        };
        if (texte) valeurs["EVNPR_TEXTE"] = TexteAVenir(mini, maxi, fixe, developpe);
        var id = await InsererAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", valeurs, ct);
        return (id, codeFutur);
    }

    // ------------------------------------------------------------ LE TEXTE DE L'EVENEMENT ET L'ANNONCE BODACC (lot 8, plan-0b5d53ce, 03/12/2026)

    /// <summary>
    /// EvenementProcedure.ConstructionTexte d'un SURVENU (Outils\DLL\RigMetier\JUDICIAIRE\EvenementProcedure.cs:1332-1347) : « Le jj/mm/aaaa, »
    /// suivi du developpe pour edition du code, puis ConstructionTexteAPersonneIPSignification qui rend le texte sans blanc final (:1373-1398 ;
    /// la signification a personne ne vise que les evenements d'injonction de payer). Pose a la validation quand le texte est vide
    /// (OPE_EVENEMENT.PrevaliderEvenement, :1650-1658). Lu dans RIG_DEV le 03/12/2026 : « Le 03/11/2026, Enrôlement de l'assignation en
    /// liquidation judiciaire » (NGFLJ).
    /// </summary>
    internal static string TexteSurvenu(DateTime date, string developpe) => ($"Le {DateFr(date)}, " + developpe).TrimEnd();

    /// <summary>ConstructionTexte d'un evenement A VENIR (EvenementProcedure.cs:1348-1360) : « Au plus tôt le » (date mini), sinon « Au plus
    /// tard le » (maxi), sinon « Pour le » (fixe), puis le developpe. Lu dans RIG_DEV : « Au plus tard le 15/09/2026, date fin de période
    /// d'observation » (1RJFINPO).</summary>
    internal static string TexteAVenir(DateTime? mini, DateTime? maxi, DateTime? fixe, string developpe)
        => ((mini is { } a ? $"Au plus tôt le {DateFr(a)}, " : maxi is { } b ? $"Au plus tard le {DateFr(b)}, " : fixe is { } c ? $"Pour le {DateFr(c)}, " : "")
            + developpe).TrimEnd();

    private static string DateFr(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>L'annonce BODACC judiciaire du depot, preparee avant toute ecriture : type, texte du jugement, tarif, famille et nature EDI.</summary>
    internal sealed record AnnoncePc(string Type, string Texte, double Cout, string Monnaie, string Tarif, string Famille, string Nature, string? CodeGreffe);

    /// <summary>
    /// L'ANNONCE BODACC D'UN DEPOT PC, ses controles AVANT toute ecriture. RIG v2 l'ajoute a l'evenement quand MetierBODACCVisible
    /// (OPE_EVENEMENT.cs:579-589 : evenement survenu date, PC NON exterieure, code R_CODEEVEPRO_AVEC_BODACC ; GestionMentions, :1097-1104) ;
    /// OPE_BODACC.MiseAJourBodacc (Mentions\OPE_BODACC.cs:214-300) lui donne le type BODACC du code, l'annonce « C », l'etat « 1 » et l'etat
    /// XML « 1 », et le texte du jugement (IPubliciteJudiciaire.TexteJugement, Interfaces Internes\IPubliciteJudiciaire.cs:39-98 : le masque
    /// R_TYPEBODACC_TEXTE_JUGEMENT dont chaque balise &lt;...&gt; est remplacee, une balise sans valeur retiree et nommee dans la phrase
    /// « VEUILLEZ COMPLETER LES INFORMATIONS SUIVANTES ET REVALORISER : » mise en tete) ; a la sauvegarde (PreparerSauvegarde, :688-753) le
    /// tarif en cours du type (CODE_TARIF_BODACC ; 14,98 EUR tarif 5 a defaut) et le flux XML (BodaccJud.GetFluxXML, BodaccJud.cs:118-160 :
    /// famille et nature EDI du type, CODE_EDI_BODACC_JUDICIAIRE). Rend null sans annonce ; un code a annonce sans type BODACC est refuse (RIG
    /// v2 ne genere ni texte ni flux sans type, _GenererXMLBodacc :85-99).
    /// <paramref name="prevention"/> : <paramref name="pc"/> est une PREVENTION (lot 30, 09/12/2026). MetierBODACCVisible la retient toujours
    /// (« Evenement.EntiteParente is Prevention », OPE_EVENEMENT.cs:582 : une prevention n'est jamais exterieure) ; elle n'a pas de date de
    /// cessation (OPE_PREVENTION sans ce champ) : la balise &lt;DATECP&gt; est retiree et nommee, comme RIG v2 quand la valeur manque.
    /// </summary>
    internal static async Task<(AnnoncePc? Annonce, IssueGeste? Refus)> AnnonceAsync(GesteEnCours geste, Pc pc, CodeAvecDepot code, string etape,
        string champCode, CancellationToken ct, string? nomJal = null, DateTime? envoiJal = null, bool prevention = false)
    {
        if (!code.AvecBodacc) return (null, null);
        var colonnesPc = await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct);
        DateTime? cessation = null;
        if (!prevention)
        {
            await using var r = await geste.LireAsync($"""
                SELECT {(colonnesPc.Contains("PRCLL_EXTERIEUR") ? "CONVERT(bit, ISNULL(p.PRCLL_EXTERIEUR, 0))" : "CAST(0 AS bit)")} AS Exterieure,
                       {(colonnesPc.Contains("PRCLL_DATE_CESS_PAIEMENT") ? "p.PRCLL_DATE_CESS_PAIEMENT" : "CAST(NULL AS datetime)")} AS Cessation
                FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @pc
                """, ct, new SqlParameter("@pc", pc.Id));
            if (!await r.ReadAsync(ct) || r["Exterieure"] is true) return (null, null);
            cessation = r["Cessation"] as DateTime?;
        }
        if (code.TypeBodacc is null)
        {
            var motif = $"Le code {code.Code} demande une annonce BODACC mais n'a pas de type BODACC dans la base du greffe : RIG v2 ne peut ni rédiger ni envoyer l'annonce. Faites compléter le code (tables de référence).";
            return (null, IssueGeste.Refuser(motif, [IssueGeste.Champ(etape, champCode, motif)]));
        }

        var types = await EditionsV2.ColonnesAsync(geste, "v2.TYPE_BODACC", ct);
        var tarifs = await EditionsV2.ColonnesAsync(geste, "v2.CODE_TARIF_BODACC", ct);
        var edi = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EDI_BODACC_JUDICIAIRE", ct);
        string T(string nom) => types.Contains(nom) ? $"t.{nom}" : $"CAST(NULL AS varchar(1)) AS {nom}";
        var avecTarif = types.Contains("R_TYPEBODACC_TARIF_EN_COURS") && tarifs.Contains("R_CODETARIFB_MONTANT");
        var avecEdi = edi.Contains("CEBJU_LIBELLE");
        string masque = "", famille = "", nature = "";
        (double Cout, string Monnaie, string Tarif)? tarif = null;
        await using (var r = await geste.LireAsync($"""
            SELECT {T("R_TYPEBODACC_TEXTE_JUGEMENT")},
                   {(avecTarif ? "ct.R_CODETARIFB_VALEUR, CONVERT(float, ct.R_CODETARIFB_MONTANT) AS Montant" : "CAST(NULL AS varchar(1)) AS R_CODETARIFB_VALEUR, CAST(NULL AS float) AS Montant")},
                   {(avecTarif && tarifs.Contains("R_CODETARIFB_MONNAIE") ? "ct.R_CODETARIFB_MONNAIE" : "CAST(NULL AS varchar(3)) AS R_CODETARIFB_MONNAIE")},
                   {(avecEdi && types.Contains("R_TYPEBODACC_FAMILLE_JUGEMENT") ? "(SELECT TOP (1) e.CEBJU_LIBELLE FROM v2.CODE_EDI_BODACC_JUDICIAIRE AS e WHERE e.CEBJU_CODE = t.R_TYPEBODACC_FAMILLE_JUGEMENT)" : "CAST(NULL AS varchar(1))")} AS Famille,
                   {(avecEdi && types.Contains("R_TYPEBODACC_NATURE_JUGEMENT") ? "(SELECT TOP (1) e.CEBJU_LIBELLE FROM v2.CODE_EDI_BODACC_JUDICIAIRE AS e WHERE e.CEBJU_CODE = t.R_TYPEBODACC_NATURE_JUGEMENT)" : "CAST(NULL AS varchar(1))")} AS Nature
            FROM v2.TYPE_BODACC AS t
            {(avecTarif ? "LEFT JOIN v2.CODE_TARIF_BODACC AS ct ON ct.R_CODETARIFB_VALEUR = t.R_TYPEBODACC_TARIF_EN_COURS" : "")}
            WHERE t.R_TYPEBODACC_VALEUR = @t
            """, ct, new SqlParameter("@t", code.TypeBodacc)))
            if (await r.ReadAsync(ct))
            {
                masque = r["R_TYPEBODACC_TEXTE_JUGEMENT"] as string ?? "";
                famille = r["Famille"] as string ?? "";
                nature = r["Nature"] as string ?? "";
                if (r["Montant"] is double montant && r["R_CODETARIFB_VALEUR"] is string valeur)
                    tarif = (montant, r["R_CODETARIFB_MONNAIE"] as string ?? "", valeur);
            }
        var (cout, monnaie, valeurTarif) = tarif ?? (14.98, "EUR", "5");
        // Le journal et la date d'envoi de la publicite JAL de l'evenement, s'il en a une (la meme depose dans ce depot) : NOMJAL, DATEENVJAL.
        return (new AnnoncePc(code.TypeBodacc, TexteJugement(masque, cessation, nomJal, envoiJal, await NomTgiAsync(geste, ct)),
            cout, monnaie, valeurTarif,
            famille.Length > 0 ? famille : "Type BODACC du CodeEvePro ne définit pas de FamilleJugement",
            nature.Length > 0 ? nature : "Type BODACC du CodeEvePro ne définit pas de NatureJugement", await BodaccV2.CodeGreffeAsync(geste, ct)), null);
    }

    /// <summary>Le nom du tribunal judiciaire du greffe (InfoGreffe.NOM_TGI, IPubliciteJudiciaire.GetInfoGreffe) ; null si la base n'a pas la
    /// colonne ou la valeur (la balise &lt;DENOMTGI&gt; est alors nommee dans la phrase de tete, comme RIG v2).</summary>
    internal static async Task<string?> NomTgiAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) ISNULL(RTRIM(NomTgi), N'') FROM ref.InformationGreffe", ct);
        return await r.ReadAsync(ct) && r.GetString(0) is { Length: > 0 } nom ? nom : null;
    }

    /// <summary>
    /// IPubliciteJudiciaire.TexteJugement (IPubliciteJudiciaire.cs:39-98, GetValeurTagBOD :106-560) sur le masque du type BODACC ou du type JAL.
    /// Les balises que la V3 calcule : &lt;DATECP&gt; (date de cessation des paiements de la PC, « d MMMM yyyy », :112-121) ; &lt;NOMJAL&gt; et
    /// &lt;DATEENVJAL&gt; (le journal et la date d'envoi de la publicite JAL de l'evenement, :412-433 : lus quand le depot en porte une, lot 37 ;
    /// <paramref name="nomJal"/>, <paramref name="envoiJal"/>) ; &lt;DENOMTGI&gt; (INFO_GREFFE.NOM_TGI, « de Grenoble », « d'Annecy », :340-353 ;
    /// <paramref name="nomTgi"/>, <see cref="NomTgiAsync"/>, lot 37). Sans valeur, une balise est retiree et nommee dans la phrase de tete,
    /// comme RIG v2 : &lt;DATEPUBJAL&gt; (la parution, jamais connue a la creation). Les autres balises de GetValeurTagBOD (P00xxDATECP,
    /// P00xxADJ(M), MANDJUDI, LQJLIQ, COMEP, DUREEIGFP, NOMPERSONNE, TYPETRIBUNAL, DENOMCA, DATEEP, TYPEPC, DATEOUVPC, INFOPCPRINCIPALE, DATELIBRE,
    /// TEXTELIBRE) ne sont portees par aucun type BODACC ni JAL d'un code avec depot PC (lu le 09/12/2026 sur la copie de dev de RIG_DEV : seul
    /// P0025, code 4COL, a une balise, &lt;DENOMTGI&gt;) : ce sont celles des jugements, saisis hors depot ; un masque qui en porterait une la voit
    /// nommee (« la balise &lt;X&gt; ») et l'agent complete le texte (« Texte de la publicité JAL », ou « Gestion des BODACC » avant l'envoi).
    /// </summary>
    internal static string TexteJugement(string masque, DateTime? cessation, string? nomJal = null, DateTime? envoiJal = null, string? nomTgi = null)
    {
        if (string.IsNullOrWhiteSpace(masque)) return masque;
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        string? manquant = null;
        var debut = masque.IndexOf('<');
        while (debut != -1)
        {
            var fin = masque.IndexOf('>', debut);
            if (fin == -1) break;
            var balise = masque.Substring(debut, fin - debut + 1);
            var valeur = balise.ToUpperInvariant() switch
            {
                "<DATECP>" => cessation is { } d ? d.ToString("d MMMM yyyy", fr) : null,
                // fix-ok: ajout, pas un correctif (lot 37, plan-0b5d53ce, 08/12/2026) -- les deux balises du JAL que le depot peut remplir : le
                // journal et la date d'envoi de sa publicite (IPubliciteJudiciaire.cs:412-433) ; sans publicite, elles restent manquantes.
                "<NOMJAL>" => nomJal,
                "<DATEENVJAL>" => envoiJal is { } e ? e.ToString("d MMMM yyyy", fr) : null,
                // INFO_GREFFE.NOM_TGI, ses mots a majuscule, precede de « d' » devant A, E, I, O, U, Y, sinon de « de » (:340-353).
                "<DENOMTGI>" => nomTgi is { Length: > 0 } tgi && MentionsOfficeV2.MajusculePremiereLettreMots(tgi, false) is { Length: > 0 } t
                    ? (new[] { 'A', 'E', 'I', 'O', 'U', 'Y' }.Contains(t[0]) ? "d'" : "de ") + t : null,
                _ => null,
            };
            string? libelleManquant = valeur is not null ? null : balise.ToUpperInvariant() switch
            {
                "<DATECP>" => "Date de cessation des paiements",
                "<DENOMTGI>" => "Nom du TGI",
                "<NOMJAL>" => "Nom du JAL",
                "<DATEPUBJAL>" => "Date de publication au JAL",
                "<DATEENVJAL>" => "Date d'envoi au JAL",
                _ => $"la balise {balise}",
            };
            if (libelleManquant is not null) manquant = manquant is null ? libelleManquant : manquant + " et " + libelleManquant;
            var avant = masque[..debut] + (valeur ?? "");
            masque = avant + masque[(fin + 1)..];
            debut = masque.IndexOf('<', avant.Length);
        }
        masque = System.Text.RegularExpressions.Regex.Replace(masque, "(\r\n)+", "\r\n");
        return manquant is null ? masque : "VEUILLEZ COMPLETER LES INFORMATIONS SUIVANTES ET REVALORISER : " + manquant + "\r\n" + masque;
    }

    /// <summary>
    /// ECRIT l'annonce preparee sur l'evenement du depot <paramref name="d"/> : la ligne v2.BODACC « a envoyer » que le flux BODACC de RIG v2
    /// reprend (bordereau, envoi ; la V3 n'appelle aucun service). Date d'envoi : la date de l'evenement si elle est a venir, sinon le jour
    /// (OPE_BODACC.cs:176-182) ; en masse (DEPPCM), le jour (:186-190). Identifiant client = code greffe + numero de PC + numero source
    /// (PreparerSauvegarde, :688-694). Lu dans RIG_DEV le 03/12/2026 (annonce 743443, 2ETAT de 2025RJ0478) : P0009, texte du masque, envoi le jour,
    /// 16 EUR tarif 5, etat 1, XML 1, annonce C, « 38012025RJ0478 » + source, flux &lt;jugement&gt;&lt;famille&gt;Avis de dépôt&lt;/famille&gt;...
    /// Rend l'id de l'annonce.
    /// </summary>
    internal static Task<int> EcrireAnnonceAsync(GesteEnCours geste, AnnoncePc a, Pc pc, DepotEcrit d, DateTime date, bool masse, CancellationToken ct)
        => EcrireAnnonceEvenementAsync(geste, a, pc, d.IdEvenement, date, masse, ct);

    /// <summary>
    /// L'annonce BODACC liee a l'evenement <paramref name="idEvenement"/> (BDCCR_ID_EVNPR). Le depot (EcrireAnnonceAsync) s'en sert ; une PC
    /// modifiee sans depot (PROC_MPC, l'ajout d'un evenement survenu) aussi : RIG v2 ajoute l'annonce a l'evenement (OPE_EVENEMENT.cs:579-589,
    /// GestionMentions :1101-1104), sans depot. Lot 30 du plan-0b5d53ce, 07/12/2026.
    /// </summary>
    internal static async Task<int> EcrireAnnonceEvenementAsync(GesteEnCours geste, AnnoncePc a, Pc pc, int idEvenement, DateTime date, bool masse, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.BODACC", ct);
        var source = Guid.NewGuid().ToString().ToUpperInvariant();
        var jour = geste.Maintenant.Date;
        var xml = new System.Xml.XmlDocument();
        var racine = xml.AppendChild(xml.CreateElement("jugement"))!;
        foreach (var (nom, texte) in new[] { ("famille", a.Famille), ("nature", a.Nature), ("date", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                                             ("complementJugement", a.Texte) })
            racine.AppendChild(xml.CreateElement(nom))!.InnerText = texte;
        return await geste.InsererAsync("v2.BODACC", "BDCCR_ID_BDCRC", new Dictionary<string, object?>
        {
            ["BDCCR_ID_EVNPR"] = idEvenement, ["BDCCR_TYPE_BODACC"] = a.Type, ["BDCCR_TEXTE_BODACC"] = a.Texte,
            ["BDCCR_DATE_ENVOI"] = !masse && date.Date > jour ? date.Date : jour, ["BDCCR_COUT_BODACC"] = a.Cout, ["BDCCR_MONNAIE"] = a.Monnaie,
            ["BDCCR_TARIF_BO_APPLIQUE"] = a.Tarif, ["BDCCR_ETAT_BODACC"] = BodaccV2.AEnvoyer, ["BDCCR_ETAT_XML"] = "1", ["BDCCR_TYPE_ANNONCE"] = "C",
            ["BDCCR_NUMERO_SOURCE"] = source, ["BDCCR_IDENTIFIANT_CLIENT"] = a.CodeGreffe is null ? null : a.CodeGreffe + pc.Numero + source,
            ["BDCCR_FLUX_XML"] = xml.InnerXml, ["BDCCR_DATE_CREA_XML"] = geste.Maintenant, ["BDCCR_BODACC_PREALABLE"] = false, ["BDCCR_ETAT_ELECT"] = false,
            ["BDCCR_AP_SUR_NI"] = false, ["BDCCR_CONTROLE_QUALITE_VERIFIE"] = false,
        }.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    /// <summary>La trace de l'annonce ecrite (famille « demande », comme le certificat).</summary>
    internal static TraceGeste TraceAnnonce(int id, AnnoncePc a, DepotEcrit d) =>
        new("demande", $"l'annonce BODACC {a.Type} du dépôt {d.NumeroDepot}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Type = a.Type, a.Texte, a.Cout, a.Tarif, Depot = d.NumeroDepot, Demande = d.NumeroDemande });

    /// <summary>La trace du depot ecrit (famille « affaire » du journal des gestes : celle des affaires judiciaires).</summary>
    internal static TraceGeste Trace(string objet, DepotEcrit d, Pc pc, CodeAvecDepot code, DateTime date) =>
        new("affaire", $"{objet} {d.NumeroDepot}", d.IdDepot.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Depot = d.NumeroDepot, Pc = pc.Numero, pc.Nom, CodeEvenement = code.Code, Date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Demande = d.NumeroDemande });

    // ------------------------------------------------------------ LA PUBLICITE JAL DU DEPOT (lot 37, plan-0b5d53ce, 08/12/2026)

    /// <summary>Le champ « Journal d'annonces légales » de l'etape Événement survenu : le journal de la publicite (ultCBDestinataire d'OPE_PUBLICITE,
    /// MetierParametres « JAL », OPE_PUBLICITE.Designer.cs:300).</summary>
    internal const string ChampJournal = "Journal d'annonces légales";

    /// <summary>Le champ « Texte de la publicité JAL » : le texte calcule (le masque du type JAL) remplace par celui que l'agent saisit
    /// (ultTBTexteJAL, lie a PBLCT_TEXTE_JAL, OPE_PUBLICITE.cs:154).</summary>
    internal const string ChampTexteJal = "Texte de la publicité JAL";

    /// <summary>Le type JAL du code, lu dans la table des types : son masque de texte et ses codes EDI (famille, nature).</summary>
    internal sealed record TypeJalLu(string Masque, string Famille, string Nature);

    /// <summary>La publicite JAL d'un depot, preparee et controlee avant toute ecriture : son type de publicite, son type JAL, son journal (code et
    /// nom au texte, NOMJAL), sa date d'envoi, son texte et son flux XML (sans type JAL : ni texte ni flux, comme RIG v2). Edi : le greffe envoie
    /// par EDI (reglage « 1 ») ; sans envoi EDI, la publicite est enregistree et ne part pas.</summary>
    internal sealed record PubliciteJal(string TypePublicite, string? TypeJal, string? Journal, string? Libelle, DateTime DateEnvoi, string Texte,
                                        string? FluxXml, string? CodeGreffe, bool Edi);

    /// <summary>
    /// LA PUBLICITE JAL D'UN EVENEMENT SURVENU (PC OU PREVENTION), ses controles AVANT toute ecriture. RIG v2 la pose sur l'evenement quand
    /// MetierPubliciteVisible (OPE_EVENEMENT.cs:592-603 : evenement survenu date, code a publicite R_CODEEVEPRO_AVEC_PUB_RESSORT = « 1 », PC ou
    /// prevention). OPE_PUBLICITE la cree : type de publicite du code (« JAL » a defaut, PreparerSauvegarde), type JAL du code (MiseAJourJAL),
    /// annonce « C », etat « 1 », etat XML « 1 » (:323-365), date d'envoi (la date de l'evenement si elle est a venir, sinon le jour, ChargerPublicite),
    /// journal (celui de l'agent ; le seul journal JAL actif ; plusieurs sans choix : refuse, Verifier, OPE_PUBLICITE.cs:731-737), texte (le masque
    /// du type JAL, IPubliciteJudiciaire.TexteJugement, corrigeable dans « Texte de la publicité JAL »). Avec le mode EDI du greffe
    /// (JAL_ENVOIE_EDI = « 1 », CreationPcV2.ParametreAsync), le type JAL doit avoir ses codes EDI, le texte ne doit plus avoir de balise manquante
    /// ni de « * », et le type JAL doit etre « P00.. » (Verifier, OPE_PUBLICITE.cs:739-786) : sinon le champ passe en rouge, rien n'est ecrit.
    /// Reglage « 0 » (mode restreint) : ni type JAL, ni texte, ni flux, ni etat XML (retour anticipe de MiseAJourJAL, OPE_PUBLICITE.cs:260-276).
    /// Une prevention a aussi sa publicite (MetierPubliciteVisible admet EntiteParente Prevention) : pas de date de cessation, pas de BODACC.
    /// </summary>
    internal static async Task<(PubliciteJal? Publicite, IssueGeste? Refus)> PubliciteJalAsync(GesteEnCours geste, Pc pc, CodeAvecDepot code,
        bool surPrevention, DateTime date, string etape, string saisieJournal, string saisieTexte, CancellationToken ct)
    {
        if (!code.AvecPub) return (null, null);
        static (PubliciteJal?, IssueGeste?) Rouge(string etape, string champ, string motif) =>
            (null, IssueGeste.Refuser(motif, [IssueGeste.Champ(etape, champ, motif)]));

        // Les journaux JAL actifs (la liste de la combo d'OPE_PUBLICITE) ; une base sans la table : aucun.
        var journaux = new List<(string Code, string Libelle)>();
        if ((await EditionsV2.ColonnesAsync(geste, "v2.DESTINATAIRE_INSTITUTIONNEL", ct)).Count > 0)
        {
            await using var r = await geste.LireAsync("""
                SELECT di.DTINS_CODE, di.DTINS_LIBELLE FROM v2.DESTINATAIRE_INSTITUTIONNEL AS di
                WHERE di.DTINS_TYPE = 'JAL' AND di.DTINS_ACTIF = 1 ORDER BY di.DTINS_CODE
                """, ct);
            while (await r.ReadAsync(ct)) journaux.Add((FormeLigne.Texte(r, "DTINS_CODE").Trim(), FormeLigne.Texte(r, "DTINS_LIBELLE").Trim()));
        }
        var liste = string.Join(", ", journaux.Select(j => j.Libelle.Length > 0 ? $"{j.Code} ({j.Libelle})" : j.Code));
        (string Code, string Libelle)? journal = null;
        if (saisieJournal.Length > 0)
        {
            var trouve = journaux.Cast<(string Code, string Libelle)?>().FirstOrDefault(j => string.Equals(j!.Value.Code, saisieJournal, StringComparison.OrdinalIgnoreCase));
            if (trouve is null)
                return Rouge(etape, ChampJournal, $"« {saisieJournal} » n'est pas un journal d'annonces légales actif dans la base du greffe" +
                                                  (liste.Length > 0 ? $" (journaux JAL : {liste})." : " : aucun journal JAL n'est actif."));
            journal = trouve;
        }
        else if (journaux.Count == 1) journal = journaux[0];
        else if (journaux.Count > 1)
            return Rouge(etape, ChampJournal, $"Veuillez saisir un destinataire pour la publicité : plusieurs journaux d'annonces légales sont actifs ({liste}).");

        // Le type de publicite : celui du code, « JAL » a defaut (PreparerSauvegarde, OPE_PUBLICITE.cs:813-815).
        var typePublicite = code.TypePub ?? "JAL";
        // Le mode EDI du greffe (JAL_ENVOIE_EDI, lu comme OPE_PUBLICITE.cs:60). « 0 » : mode restreint, MiseAJourJAL sort tot (OPE_PUBLICITE.cs:260-276) :
        // ni type JAL, ni texte, ni flux, ni etat XML ; la publicite est enregistree sans envoi. « 1 » : EDI, avec les controles (Verifier). Absent : ni
        // retour anticipe ni controle (ParamModeEDI null) : le type, le texte et le flux sont poses comme RIG v2.
        // fix-ok: mode restreint (lot 37, 08/12/2026) -- cause lue dans OPE_PUBLICITE.cs:260-276 : la V3 posait le type, le texte et le flux sous le reglage « 0 ».
        var reglageEdi = await CreationPcV2.ParametreAsync(geste, "JAL_ENVOIE_EDI", ct);
        var restreint = reglageEdi == "0";
        var edi = reglageEdi == "1";
        // Le type JAL du code : son masque et ses codes EDI. Sans type JAL : ni texte ni flux (MiseAJourJAL, qui ne genere rien sans PBLCT_TYPE_JAL).
        TypeJalLu? typeJal = null;
        if (!restreint && code.TypeJal is { } typeCode)
        {
            typeJal = await TypeJalAsync(geste, typeCode, ct);
            if (typeJal is null && edi)
                return Rouge(etape, ChampCodeJal, $"Le type JAL « {typeCode} » du code {code.Code} n'existe pas dans la base du greffe : la publicité ne peut ni être rédigée ni envoyée.");
        }

        // La date d'envoi : celle de l'evenement si elle est a venir, sinon le jour (ChargerPublicite).
        var jour = geste.Maintenant.Date;
        var dateEnvoi = date.Date > jour ? date.Date : jour;
        var libelleJournal = journal is { } j && j.Libelle.Length > 0 ? MentionsOfficeV2.MajusculePremiereLettreMots(j.Libelle, false) : null;
        var cessation = surPrevention ? null : await CessationAsync(geste, pc, ct);
        var calcule = typeJal is null ? "" : TexteJugement(typeJal.Masque, cessation, libelleJournal, dateEnvoi, await NomTgiAsync(geste, ct));
        // En mode restreint, RIG v2 cache le champ du texte (OPE_PUBLICITE.cs:260-276) : un texte saisi ici passe en rouge, au lieu d'être perdu sans rien dire.
        if (restreint && saisieTexte.Length > 0)
            return Rouge(etape, ChampTexteJal, "Ce greffe n'envoie pas ses JAL par EDI (réglage « JAL_ENVOIE_EDI » à 0) : le texte de la publicité n'est pas repris, effacez-le.");
        var texte = restreint ? "" : (saisieTexte.Length > 0 ? saisieTexte : calcule);

        // Le controle EDI (Verifier d'OPE_PUBLICITE) : un type JAL sans codes EDI, un texte vide, incomplet ou a « * », un type qui n'est pas une publication.
        // ECART NOMME avec RIG v2 : sans ligne EDI pour le type JAL, RIG v2 ne refuse pas (son Verifier prend le libellé de repli « PROBLEME SAISIE GREFFE »,
        // non vide : OPE_PUBLICITE.cs:748-758, contrôle :762-764) et son flux part avec « Type JAL du CodeEvePro ne définit pas de FamilleJugement »
        // (Publicite.cs:403-409) ; la V3 refuse en rouge. A confirmer par le chef.
        if (edi && typeJal is not null)
        {
            if (typeJal.Famille.Length == 0 || typeJal.Nature.Length == 0)
                return Rouge(etape, ChampCodeJal, $"Informations manquantes pour le JAL du code {code.Code} : le type JAL « {code.TypeJal} » n'a pas de famille ou de nature EDI. Faites compléter le type JAL (tables de référence).");
            if (texte.Length == 0) return Rouge(etape, ChampTexteJal, "Le texte du JAL ne peut pas être vide (OPE_PUBLICITE.cs:775) : saisissez-le dans « " + ChampTexteJal + " ».");
            if (texte.Contains("VEUILLEZ COMPLETER", StringComparison.Ordinal))
                return Rouge(etape, ChampTexteJal, "Vous devez saisir les informations manquantes dans le texte du JAL (« " + ChampTexteJal + " »).");
            if (texte.Contains('*', StringComparison.Ordinal))
                return Rouge(etape, ChampTexteJal, "Vous devez remplacer les * dans le texte du JAL par leurs valeurs.");
            if (code.TypeJal == "P0000" || !(code.TypeJal ?? "").StartsWith("P00", StringComparison.Ordinal))
                return Rouge(etape, ChampCodeJal, $"Le type JAL « {code.TypeJal} » du code {code.Code} n'est pas un type de publication (P00..) : la publicité ne pourra pas être validée.");
        }

        var flux = typeJal is null ? null : FluxJal(typeJal, date, texte);
        return (new PubliciteJal(typePublicite, restreint ? null : code.TypeJal, journal?.Code, libelleJournal, dateEnvoi, texte, flux,
            await BodaccV2.CodeGreffeAsync(geste, ct), edi), null);
    }

    /// <summary>Le champ du code de l'evenement qui porte le type JAL refuse (le code passe en rouge, comme le Verifier d'OPE_PUBLICITE sur ultCBTypeJAL).</summary>
    internal const string ChampCodeJal = "Code de l'événement";

    /// <summary>Le type JAL <paramref name="type"/> (v2.TYPE_JAL) : son masque du texte et ses codes EDI (v2.CODE_EDI_JAL_JUDICIAIRE, CEJJU_LIBELLE) ; null si absent.</summary>
    private static async Task<TypeJalLu?> TypeJalAsync(GesteEnCours geste, string type, CancellationToken ct)
    {
        if ((await EditionsV2.ColonnesAsync(geste, "v2.TYPE_JAL", ct)).Count == 0) return null;
        var avecEdi = (await EditionsV2.ColonnesAsync(geste, "v2.CODE_EDI_JAL_JUDICIAIRE", ct)).Contains("CEJJU_LIBELLE");
        await using var r = await geste.LireAsync($"""
            SELECT t.R_TYPEJAL_TEXTE_JUGEMENT,
                   {(avecEdi ? "(SELECT TOP (1) e.CEJJU_LIBELLE FROM v2.CODE_EDI_JAL_JUDICIAIRE AS e WHERE e.CEJJU_CODE = t.R_TYPEJAL_FAMILLE_JUGEMENT)" : "CAST(NULL AS varchar(1))")} AS Famille,
                   {(avecEdi ? "(SELECT TOP (1) e.CEJJU_LIBELLE FROM v2.CODE_EDI_JAL_JUDICIAIRE AS e WHERE e.CEJJU_CODE = t.R_TYPEJAL_NATURE_JUGEMENT)" : "CAST(NULL AS varchar(1))")} AS Nature
            FROM v2.TYPE_JAL AS t WHERE t.R_TYPEJAL_VALEUR = @t
            """, ct, new SqlParameter("@t", type));
        if (!await r.ReadAsync(ct)) return null;
        return new TypeJalLu(FormeLigne.Texte(r, "R_TYPEJAL_TEXTE_JUGEMENT"), FormeLigne.Texte(r, "Famille").Trim(), FormeLigne.Texte(r, "Nature").Trim());
    }

    /// <summary>La date de cessation des paiements de la PC (la balise DATECP du texte JAL comme du BODACC) ; null sans la colonne ou la ligne.</summary>
    private static async Task<DateTime?> CessationAsync(GesteEnCours geste, Pc pc, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct)).Contains("PRCLL_DATE_CESS_PAIEMENT")) return null;
        await using var r = await geste.LireAsync("SELECT p.PRCLL_DATE_CESS_PAIEMENT FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @pc", ct,
            new SqlParameter("@pc", pc.Id));
        return await r.ReadAsync(ct) ? r[0] as DateTime? : null;
    }

    /// <summary>Le flux XML de la publicite JAL, comme Publicite.GetFluxXML (Publicite.cs:396-447) : famille, nature, date de l'evenement, texte.</summary>
    private static string FluxJal(TypeJalLu typeJal, DateTime date, string texte)
    {
        var xml = new System.Xml.XmlDocument();
        var racine = xml.AppendChild(xml.CreateElement("jugement"))!;
        foreach (var (nom, valeur) in new[]
                 {
                     ("famille", typeJal.Famille.Length > 0 ? typeJal.Famille : "Type JAL du CodeEvePro ne définit pas de FamilleJugement"),
                     ("nature", typeJal.Nature.Length > 0 ? typeJal.Nature : "Type JAL du CodeEvePro ne définit pas de NatureJugement"),
                     ("date", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("complementJugement", texte),
                 })
            racine.AppendChild(xml.CreateElement(nom))!.InnerText = valeur;
        return xml.InnerXml;
    }

    /// <summary>ECRIT la publicite JAL preparee sur l'evenement du depot <paramref name="d"/> : la ligne v2.PUBLICITE (PBLCT_ID_EVNPR), comme
    /// OPE_PUBLICITE l'enregistre (PreparerSauvegarde, :800-895) : etat « 1 », etat XML « 1 », identifiant client = code greffe + numero de PC
    /// + source (:824), le flux XML, la date d'envoi. Rend l'id de la publicite.</summary>
    internal static async Task<int> EcrirePubliciteJalAsync(GesteEnCours geste, PubliciteJal p, Pc pc, DepotEcrit d, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PUBLICITE", ct);
        var source = Guid.NewGuid().ToString().ToUpperInvariant();
        return await geste.InsererAsync("v2.PUBLICITE", "PBLCT_ID_PBLCT", new Dictionary<string, object?>
        {
            ["PBLCT_ID_EVNPR"] = d.IdEvenement, ["PBLCT_TYPE_PUBLICITE"] = p.TypePublicite, ["PBLCT_TYPE_JAL"] = p.TypeJal,
            ["PBLCT_TYPE_ANNONCE"] = "C", ["PBLCT_DESTINATAIRE"] = p.Journal, ["PBLCT_DATE_ENVOI"] = p.DateEnvoi,
            ["PBLCT_ETAT_PUBLICITE"] = "1", ["PBLCT_ETAT_XML"] = p.FluxXml is null ? null : "1", ["PBLCT_TEXTE_JAL"] = string.IsNullOrEmpty(p.Texte) ? null : p.Texte,
            ["PBLCT_NUMERO_SOURCE"] = source, ["PBLCT_IDENTIFIANT_CLIENT"] = p.CodeGreffe is null ? null : p.CodeGreffe + pc.Numero + source,
            ["PBLCT_FLUX_XML"] = p.FluxXml, ["PBLCT_DATE_CREA_XML"] = p.FluxXml is null ? null : geste.Maintenant,
            // PBLCT_CODE_GREFFE reste vide : RIG_DEV le laisse NULL sur ses publicites (Q4 du 08/12/2026, lu par le chef).
            ["PBLCT_PUBLICITE_EXTERIEURE"] = false, ["PBLCT_GREFFE_EXTERIEUR"] = false, ["PBLCT_NUM_ORDRE"] = 1,
        }.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    /// <summary>La trace de la publicite JAL ecrite (famille « demande », comme l'annonce BODACC).</summary>
    internal static TraceGeste TraceJal(int id, PubliciteJal p, DepotEcrit d) =>
        new("demande", $"la publicité JAL du dépôt {d.NumeroDepot}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Type = p.TypePublicite, TypeJal = p.TypeJal, Journal = p.Journal, p.Texte, Envoi = p.DateEnvoi.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                  Depot = d.NumeroDepot, Demande = d.NumeroDemande });

    // ------------------------------------------------------------ LA FACTURE ET LE CERTIFICAT (lot 8, plan-0b5d53ce, 03/12/2026)

    /// <summary>Le champ « Sans facture » de l'etape Facturation : le bouton FACTURATION de la barre d'outils de RIG v2 relache (MetierFacture,
    /// PROC_DEPPC.cs:88) ou la case « Facturer » decochee (OPE_FACTU_MASSE.ultChckboxFacturer).</summary>
    internal const string ChampSansFacture = "Sans facture";

    /// <summary>Le champ « Sans certificat de dépôt » de l'etape de l'evenement : la case ULTCBEditionCertificatDepot decochee (OPE_DEPOT.cs).</summary>
    internal const string ChampSansCertificat = "Sans certificat de dépôt";

    /// <summary>Le parametre d'edition du certificat de depot d'une PC (OPE_DEPOT.cs:239-241).</summary>
    internal const string ParametreCertificat = "DEPOT_PC";

    /// <summary>Le parametre d'edition du certificat d'un depot sur une prevention (OPE_DEPOT.cs:254-256).</summary>
    internal const string ParametreCertificatPrevention = "DEPOT_PRV";

    /// <summary>Ce que les conditions et les nombres d'articles lisent de la PC (EvenementProcedure.cs:3929-3992) et les codes de ses
    /// destinataires (DestinatairesEditionsLot2.RecupDestEditLot2FROMProcedureCollective, :1526-1760), chacun avec la cle qui le distingue
    /// (le libelle et l'adresse de RIG v2 : ici la ligne de la table) ; sa date de reference de facturation et son commentaire.</summary>
    internal sealed record ContextePc(bool Forfait, bool Exterieure, bool Rcs, bool Rm, bool Radie, bool Pm, bool Ei, string ActeProce,
        string TypePatrimoine, int Salaries, decimal ChiffreAffaire, int NbCreances, DateTime? DateLse, bool Xpf, DateTime DateReference,
        string Commentaire, IReadOnlyList<(string Code, string Cle)> Entites)
    {
        /// <summary>Vrai : le contexte d'une prevention (<see cref="ContextePreventionAsync"/>), ou seules « HF » et un nombre fixe se lisent.</summary>
        public bool Prevention { get; init; }
    }

    /// <summary>Le contexte de la PC <paramref name="pc"/> (voir <see cref="ContextePc"/>). Une table absente (un banc) ne donne rien.</summary>
    internal static async Task<ContextePc> ContexteAsync(GesteEnCours geste, Pc pc, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct);
        string C(string nom) => colonnes.Contains(nom) ? $"p.{nom}" : $"NULL AS {nom}";
        bool exterieure = false, rcs = false, rm = false, radie = false, pm = true;
        string acte = "", patrimoine = "";
        DateTime? retabl = null, sauvegarde = null, crise = null, ouverture = null;
        int? idDossier = null, idNonInscrit = null;
        await using (var r = await geste.LireAsync($"""
            SELECT {C("PRCLL_EXTERIEUR")}, {C("PRCLL_ID_DSRCS")}, {C("PRCLL_ID_NINSC")}, {C("PRCLL_INSCRIT_REGISTRE_METIER")}, {C("PRCLL_CODE_ACTE_PROCE")},
                   {C("PRCLL_TYPE_PATRIMOINE_EI")}, {C("PRCLL_DATE_RETABL_PROF")}, {C("PRCLL_DATE_SAUVEGARDE")}, {C("PRCLL_DATE_TRAITEMENT_SORTIE_CRISE")},
                   {C("PRCLL_DATE_OUVERTURE")}
            FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @pc
            """, ct, new SqlParameter("@pc", pc.Id)))
            if (await r.ReadAsync(ct))
            {
                exterieure = r["PRCLL_EXTERIEUR"] is true;
                rm = r["PRCLL_INSCRIT_REGISTRE_METIER"] is true;
                acte = FormeLigne.Texte(r, "PRCLL_CODE_ACTE_PROCE");
                patrimoine = FormeLigne.Texte(r, "PRCLL_TYPE_PATRIMOINE_EI");
                (retabl, sauvegarde, crise, ouverture) = (FormeLigne.DateDe(r, "PRCLL_DATE_RETABL_PROF"), FormeLigne.DateDe(r, "PRCLL_DATE_SAUVEGARDE"),
                    FormeLigne.DateDe(r, "PRCLL_DATE_TRAITEMENT_SORTIE_CRISE"), FormeLigne.DateDe(r, "PRCLL_DATE_OUVERTURE"));
                (idDossier, idNonInscrit) = (r["PRCLL_ID_DSRCS"] is int d ? d : null, r["PRCLL_ID_NINSC"] is int n ? n : null);
            }
        // IsRCS (ProcedureCollective.cs:1354-1362), IsRAD (:1406-1413), Entreprise.IsPM / IsEI (:1461-1466) : le dossier RCS, sinon le
        // non-inscrit ; une personne physique a un patronyme (DepotsRcsV2.TrouverAsync), un non-inscrit PM a NINSC_PM. Lus APRES la lecture de
        // la PC refermee : la connexion du geste ne tient qu'un lecteur a la fois (mesure sur la copie de dev le 03/12/2026, PC 2023RJ0021).
        if (idDossier is { } dossier)
        {
            rcs = true;
            await using var d = await geste.LireAsync("""
                SELECT d.DateRadiation, ISNULL(RTRIM(e.Patronyme), '') AS Patronyme
                FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @d
                """, ct, new SqlParameter("@d", dossier));
            if (await d.ReadAsync(ct)) { radie = FormeLigne.DateDe(d, "DateRadiation") is not null; pm = FormeLigne.Texte(d, "Patronyme").Length == 0; }
        }
        else if (idNonInscrit is { } nonInscrit)
        {
            await using var n = await geste.LireAsync("SELECT CONVERT(bit, ISNULL(EstMorale, 0)) FROM rcs.NonInscrit WHERE Id = @n", ct,
                new SqlParameter("@n", nonInscrit));
            if (await n.ReadAsync(ct)) pm = n.GetBoolean(0);
        }

        // ChiffresPc : une PC sans chiffres en a un objet vide (0 salarie, 0 de chiffre d'affaires, 0 creance).
        int salaries = 0, creances = 0;
        decimal ca = 0;
        var chiffres = await EditionsV2.ColonnesAsync(geste, "v2.CHIFFRES_PC", ct);
        string Ch(string nom) => chiffres.Contains(nom) ? $"ISNULL({nom}, 0)" : "0";
        if (chiffres.Contains("CHFPC_ID_PRCLL"))
            await using (var r = await geste.LireAsync($"""
                SELECT TOP (1) {Ch("CHFPC_SALARIES_OUVERTURE")}, {Ch("CHFPC_CHIFFRE_AFFAIRE")}, {Ch("CHFPC_NB_CREANCES")}
                FROM v2.CHIFFRES_PC WHERE CHFPC_ID_PRCLL = @pc ORDER BY 1
                """, ct, new SqlParameter("@pc", pc.Id)))
                if (await r.ReadAsync(ct))
                {
                    salaries = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
                    ca = Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture);
                    creances = Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture);
                }

        // La monnaie du greffe (CODE_GREFFE.Monnaie, AnalyseCondition :3594) : le greffe de la reprise.
        var xpf = false;
        string? greffe = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) greffe = r.GetString(0).Trim();
        if (greffe is not null && (await EditionsV2.ColonnesAsync(geste, "ref.Greffe", ct)).Contains("Monnaie"))
            await using (var r = await geste.LireAsync("SELECT Monnaie FROM ref.Greffe WHERE Code = @g", ct,
                             new SqlParameter("@g", greffe)))
                xpf = await r.ReadAsync(ct) && FormeLigne.Texte(r, "Monnaie") == "XPF";

        // DateReferenceFacturation (ProcedureCollective.cs:500-514) : la premiere saisine de ses instances, sinon ses dates.
        DateTime? saisine = null;
        if ((await EditionsV2.ColonnesAsync(geste, "v2.INSTANCE", ct)) is var ci && ci.Contains("INSTN_ID_PRCLL") && ci.Contains("INSTN_DATE_SAISINE_GREFFE"))
            await using (var r = await geste.LireAsync("SELECT MIN(INSTN_DATE_SAISINE_GREFFE) FROM v2.INSTANCE WHERE INSTN_ID_PRCLL = @pc", ct,
                             new SqlParameter("@pc", pc.Id)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) saisine = r.GetDateTime(0);
        var reference = saisine ?? retabl ?? sauvegarde ?? crise ?? ouverture ?? geste.Maintenant;

        // Les destinataires de la PC, par leur code (RecupDestEditLot2FROMProcedureCollective).
        var entites = new List<(string Code, string Cle)> { ("PC", "PC") };
        // Une table que la base ne porte pas, ou sans les colonnes lues (un banc), ne donne aucun destinataire.
        async Task AjouterAsync(string table, string sql, Func<SqlDataReader, IEnumerable<(string, string)>> lire)
        {
            var presentes = await EditionsV2.ColonnesAsync(geste, table, ct);
            if (presentes.Count == 0) return;
            // Les colonnes de CETTE table que la requete lit (toutes les colonnes d'une table v2 ont le meme prefixe : GRRPC_, ERGPC_...).
            var prefixe = presentes.First()[..6];
            if (System.Text.RegularExpressions.Regex.Matches(sql, @"\b[A-Z]{5}_[A-Z0-9_]+\b").Select(m => m.Value)
                    .Any(c => c.StartsWith(prefixe, StringComparison.Ordinal) && !presentes.Contains(c))) return;
            await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@pc", pc.Id), new SqlParameter("@greffe", (object?)greffe ?? ""));
            while (await r.ReadAsync(ct)) entites.AddRange(lire(r));
        }
        // Les juges de la PC hors fin de mission (:1608-1626), leur fonction.
        await AjouterAsync("v2.ETRE_JUGE_COMM", """
            SELECT ETJCM_ID_ETJCM, RTRIM(ETJCM_FONCTION_PC) FROM v2.ETRE_JUGE_COMM WHERE ETJCM_ID_PRCLL = @pc AND ISNULL(ETJCM_FIN_MISSION, 0) = 0
            """, r => [(r.IsDBNull(1) ? "" : r.GetString(1), "JUG" + r.GetInt32(0))]);
        // Les mandataires hors fin de mission (:1630-1680), leur fonction ; sans coffre-fort, aussi la fonction + « SC ».
        var coffre = (await EditionsV2.ColonnesAsync(geste, "v2.MANDATAIRE_PC", ct)).Contains("MNDPC_NOM_COFFRE")
            ? "(SELECT ISNULL(RTRIM(m.MNDPC_NOM_COFFRE), '') FROM v2.MANDATAIRE_PC AS m WHERE m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC)" : "''";
        await AjouterAsync("v2.GERER_PC", $"""
            SELECT ISNULL(g.GRRPC_ID_MNDPC, -g.GRRPC_ID_GRRPC), RTRIM(g.GRRPC_FONCTION_PC), {coffre} FROM v2.GERER_PC AS g WHERE g.GRRPC_ID_PRCLL = @pc AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0
            """, r =>
            {
                var fonction = r.IsDBNull(1) ? "" : r.GetString(1);
                var cle = "MND" + r.GetInt32(0);
                return r.IsDBNull(2) || r.GetString(2).Length == 0 ? [(fonction, cle), (fonction + "SC", cle)] : [(fonction, cle)];
            });
        // L'entourage (:1683-1708) : RSAL, CAC, DELP, CSE sous leur role, les autres « E ».
        await AjouterAsync("v2.ENTOURAGE_PC", """
            SELECT ERGPC_ID_ERGPC, ISNULL(RTRIM(ERGPC_ROLE_ENTOURAGE), '') FROM v2.ENTOURAGE_PC WHERE ERGPC_ID_PRCLL = @pc ORDER BY ERGPC_ROLE_ENTOURAGE
            """, r => [(r.GetString(1) is "RSAL" or "CAC" or "DELP" or "CSE" ? r.GetString(1) : "E", "ERG" + r.GetInt32(0))]);
        // Les dirigeants (:1712-1760) : le premier « PDIR », chacun « DIR ».
        await AjouterAsync("v2.DIRIGEANT_PC", """
            SELECT DRGPC_ID_DRGPC, ISNULL(DRGPC_NUM_ORDRE, 0) FROM v2.DIRIGEANT_PC WHERE DRGPC_ID_PRCLL = @pc
            """, r => Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture) == 1
                    ? [("PDIR", "DRG" + r.GetInt32(0)), ("DIR", "DRG" + r.GetInt32(0))] : [("DIR", "DRG" + r.GetInt32(0))]);
        // Les intervenants (:1768-1815) : HUI, COMP, CTRL, CI sous leur fonction, EXP en « EXPPC », les autres « IPC ».
        await AjouterAsync("v2.INTERVENANT_PC", """
            SELECT INTRP_ID_INTRP, ISNULL(RTRIM(INTRP_FONCTION_PC), '') FROM v2.INTERVENANT_PC WHERE INTRP_ID_PRCLL = @pc
            """, r => [(r.GetString(1) switch { "HUI" or "COMP" or "CTRL" or "CI" => r.GetString(1), "EXP" => "EXPPC", _ => "IPC" }, "INT" + r.GetInt32(0))]);
        // Les etablissements exterieurs (ListeEtablissementsPCExterieurs, ProcedureCollective.cs:956-960 ; :1817-1834).
        await AjouterAsync("v2.ETABLISSEMENT_PC", """
            SELECT ETBPC_ID_ETBPC FROM v2.ETABLISSEMENT_PC WHERE ETBPC_ID_PRCLL = @pc AND ETBPC_TYPE_ADRESSE IS NOT NULL
              AND ISNULL(ETBPC_CODE_GREFFE, '') NOT IN ('', @greffe)
            """, r => [("ETSEXT", "ETB" + r.GetInt32(0))]);
        // Les creanciers, un par creancier (:1836-1860).
        await AjouterAsync("v2.CREANCE_PC", """
            SELECT DISTINCT CRNPC_ID_CREPC FROM v2.CREANCE_PC WHERE CRNPC_ID_PRCLL = @pc AND CRNPC_ID_CREPC IS NOT NULL
            """, r => [("CREAN", "CRE" + r.GetInt32(0))]);

        // IsLSE (ProcedureCollective.cs:1414-1432) : la premiere date posee parmi sortie de crise, retablissement, sauvegarde, ouverture.
        var commentaire = $"{pc.Numero} {pc.Nom}".Trim();
        return new ContextePc(pc.Forfait, exterieure, rcs, rm, radie, pm, !pm, acte, patrimoine, salaries, ca, creances,
            crise ?? retabl ?? sauvegarde ?? ouverture, xpf, reference.Date, commentaire.Length > 8000 ? commentaire[..8000] : commentaire, entites);
    }

    /// <summary>Les codes de destinataire que <see cref="ContexteAsync"/> calcule ; un nombre d'articles sur un autre code (RMPC, MEA,
    /// institutionnels...) n'est pas compte par la V3 et le dit.</summary>
    private static readonly HashSet<string> CodesCalcules = ["PC", "PDIR", "DIR", "RSAL", "CAC", "DELP", "CSE", "E", "HUI", "COMP", "CTRL", "CI",
        "EXPPC", "IPC", "ETSEXT", "CREAN", "JCT", "JCS", "JC", "JCP", "ADJSC", "ADJ", "RDCSC", "RDC", "LQJSC", "LQJ", "LIQSC", "LIQ", "MDJSC", "MDJ",
        "MJSC", "MJ", "MAH", "CON", "CEPSC", "CEP", "COPSC", "COP"];

    /// <summary>
    /// EvenementProcedure.AnalyseCondition (EvenementProcedure.cs:3586-3927), pour un evenement de PC (ni instance, ni mesure, ni
    /// prevention). Rend vrai si la condition est remplie, faux sinon, null si la V3 ne sait pas la lire (IE : RIG v2 lit l'instance, qu'un
    /// evenement de PC n'a pas). Un code inconnu est ignore, comme le switch de RIG v2.
    /// </summary>
    internal static bool? Condition(string condition, ContextePc p)
    {
        var texte = condition.Replace("\r\n", "", StringComparison.Ordinal).Trim();
        if (texte.Length == 0) return true;
        texte = texte.Replace("+", ";+", StringComparison.Ordinal).Replace("-", ";-", StringComparison.Ordinal);
        var naPlus = false;
        var actes = new List<string>();
        var acteurs = new List<string>();
        var tf = false;
        bool A(string code) => p.Entites.Any(e => e.Code == code);
        bool Hf() => !p.Forfait;
        foreach (var c in texte[1..].Split(';').Where(s => s.Length > 0))
        {
            var plus = c[0] == '+';
            if (c[1..].StartsWith("SALOUV", StringComparison.Ordinal))
            {
                if (int.TryParse(c[7..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var nb) && ((plus && p.Salaries < nb) || (!plus && p.Salaries >= nb)))
                    return false;
                continue;
            }
            if (c.Length < 3) continue;
            var code = c.Substring(1, 2).ToUpperInvariant();
            var valeur = c[3..];
            switch (code)
            {
                case "NA" or "NP": if (plus) naPlus = true; break;
                case "AS": if (plus) actes.Add(valeur); else if (p.ActeProce == valeur) return false; break;
                case "PM": if (plus != p.Pm) return false; break;
                case "PP": if (plus == p.Pm) return false; break;
                case "RC": if (plus != p.Rcs) return false; break;
                case "NI": if (plus == p.Rcs) return false; break;
                case "RM": if (plus != p.Rm) return false; break;
                case "EX": if (plus != p.Exterieure) return false; break;
                case "EE": if (plus != A("ETSEXT")) return false; break;
                case "DR": if (plus != p.Radie) return false; break;
                case "AC":
                    if (plus) acteurs.Add(valeur);
                    else if (valeur == "LIQ" ? A("LIQ") || A("LQJ") : valeur == "MDJ" ? A("MDJ") || A("RDC")
                             : valeur is "DELP" or "CSE" ? A("DELP") || A("CSE") : A(valeur)) return false;
                    break;
                case "TF":
                    var dans = Tranche(valeur, p.Salaries, p.ChiffreAffaire, p.Xpf) && !Hf();
                    if (plus) { tf = true; if (dans) return true; }
                    // RIG v2 (:3793-3796) : en XPF, « -TF709 » rend VRAI dans la tranche ; ailleurs, la tranche refuse.
                    else if (dans) return p.Xpf && valeur == "709";
                    break;
                case "LS": if (plus != (p.DateLse is { } l && l >= new DateTime(2006, 1, 1))) return false; break;
                case "L9": if (plus != (p.DateLse is { } l9 && l9 >= new DateTime(2009, 2, 15))) return false; break;
                case "HF": if (plus != Hf()) return false; break;
                case "CP": return false;
                case "2P": if (plus) return false; break;
                case "IE": return null;
                case "PA":
                    if (!p.Ei) return false;
                    if (plus != (p.TypePatrimoine == valeur)) return false;
                    break;
            }
        }
        // Une nature d'affaire exigee : RIG v2 la cherche sur l'instance ou la mesure, qu'un evenement de PC n'a pas (:3866-3875).
        if (naPlus) return false;
        if (actes.Count > 0 && !actes.Contains(p.ActeProce)) return false;
        if (acteurs.Count > 0 && !acteurs.Any(a => a == "LIQ" ? A("LIQ") || A("LQJ") : a == "MDJ" ? A("MDJ") || A("RDC")
                                                  : a is "CSE" ? A("CSE") || A("DELP") : a is "DELP" ? A("DELP") || A("CSE") : A(a)))
            return false;
        return !tf;
    }

    /// <summary>Les tranches TF701 a TF709 (salaries, chiffre d'affaires en milliers ; en XPF, les seuils en francs CFP / 1000), :3609-3790.</summary>
    private static bool Tranche(string code, int s, decimal ca, bool xpf)
    {
        decimal Seuil(decimal euros, decimal cfp) => xpf ? cfp / 1000m : euros;
        return code switch
        {
            "701" => s <= 0,
            "702" => s is >= 1 and <= 5,
            "703" => s is >= 6 and <= 19 && ca < Seuil(750, 89498805),
            "704" => s is >= 6 and <= 19 && ca >= Seuil(750, 89498805),
            "705" => s is >= 20 and <= 150 && ca < Seuil(3000, 357995225),
            "706" => s is >= 20 and <= 150 && ca >= Seuil(3000, 357995225),
            "707" => s > 150 && ca < Seuil(20000, 2386634845),
            "708" => s > 150 && ca >= Seuil(20000, 2386634845) && ca < Seuil(50000, 5966587110),
            "709" => s > 150 && ca >= Seuil(50000, 5966587110),
            _ => false,
        };
    }

    /// <summary>
    /// EvenementProcedure.GetNombreArticles (EvenementProcedure.cs:2497-2585) : la somme signee des termes de CEPAR_NOMBRE -- un nombre,
    /// ou un code de destinataire compte une fois par entite (CSE a defaut de DELP et inversement, DIR avec PDIR) ; « CR25 » : les creances
    /// au-dela de 25, dix au plus ; une partie (D, F, I... : PART_*) n'existe pas sur une PC. Jamais negatif. Null : un code que la V3 ne
    /// compte pas (voir <see cref="CodesCalcules"/>).
    /// </summary>
    internal static int? Nombre(string nombre, ContextePc p)
    {
        string[] parties = ["D", "AVD", "POD", "PLD", "F", "AVF", "POF", "PLF", "I", "AVI", "POI", "PLI", "DJ", "AVDJ", "PODJ", "PLDJ", "FJ", "AVFJ",
                            "POFJ", "PLFJ", "IJ", "AVIJ", "POIJ", "PLIJ"];
        var total = 0;
        // EntitesAjoutées (:2501) : une entite ne compte qu'une fois pour tout l'article, quel que soit le terme qui la nomme.
        var ajoutees = new HashSet<string>();
        foreach (var terme in nombre.Replace("+", ";+", StringComparison.Ordinal).Replace("-", ";-", StringComparison.Ordinal).Split(';')
                                    .Select(t => t.Trim()).Where(t => t.Length > 0))
        {
            var signe = terme[0] == '-' ? -1 : 1;
            var valeur = terme[0] is '+' or '-' ? terme[1..] : terme;
            if (int.TryParse(valeur, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) { total += signe * n; continue; }
            if (parties.Contains(valeur)) continue;
            if (valeur == "CR25")
            {
                total += p.NbCreances is > 25 and <= 35 ? p.NbCreances - 25 : p.NbCreances > 35 ? 10 : 0;
                continue;
            }
            if (!CodesCalcules.Contains(valeur)) return null;
            var type = valeur switch
            {
                "CSE" when !p.Entites.Any(e => e.Code == "CSE") => "DELP",
                "DELP" when !p.Entites.Any(e => e.Code == "DELP") => "CSE",
                _ => valeur,
            };
            total += signe * p.Entites.Where(e => (e.Code == type || (valeur == "DIR" && e.Code == "PDIR")) && ajoutees.Add(e.Cle)).Count();
        }
        return Math.Max(total, 0);
    }

    /// <summary>
    /// EvenementProcedure.CreateArticles (EvenementProcedure.cs:2451-2493), branche PC : les articles CEP_ARTICLE de type « P » du code
    /// (listTypeEP d'une PC), dans l'ordre CEPAR_NUM_ORDRE (CepArticle.cs:40-46), dont la condition est remplie, chacun au nombre de
    /// GetNombreArticles ; le premier porte le commentaire de facturation de la PC (CommentaireFacturation, ProcedureCollective.cs:493-498 :
    /// « numero nom de l'affaire »). Rend les articles, ou ce que la V3 ne sait pas calculer (le refus du champ Articles).
    /// </summary>
    internal static async Task<(List<FacturationV2.ArticleDemande>? Articles, string? Refus)> ArticlesAsync(GesteEnCours geste, string codeEve,
        ContextePc p, CancellationToken ct)
    {
        var lignes = new List<(string Article, string Nombre, string Condition)>();
        if (await DemandeClotureeV2.TableAsync(geste, "v2.CEP_ARTICLE", ct))
            await using (var r = await geste.LireAsync("""
                SELECT RTRIM(CEPAR_CODE_ARTICLE), ISNULL(RTRIM(CEPAR_NOMBRE), ''), ISNULL(CEPAR_CONDITION, '') FROM v2.CEP_ARTICLE
                WHERE CEPAR_CODE_EVE_PRO = @c AND CEPAR_TYPE_EP = 'P' ORDER BY CEPAR_NUM_ORDRE, CEPAR_ID_CEPAR
                """, ct, new SqlParameter("@c", codeEve)))
                while (await r.ReadAsync(ct)) lignes.Add((r.GetString(0), r.GetString(1), r.GetString(2)));
        var articles = new List<FacturationV2.ArticleDemande>();
        foreach (var (article, nombre, condition) in lignes)
        {
            if (p.Prevention && (condition.Replace("+", " ", StringComparison.Ordinal).Replace("-", " ", StringComparison.Ordinal)
                                          .Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(c => c.Trim() != "HF")
                                 || !int.TryParse(nombre.Length == 0 ? "1" : nombre, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
                return (null, $"la condition « {condition.Trim()} » ou le nombre « {nombre} » de l'article {article} de l'événement {codeEve} lit ce qu'une " +
                              "prévention n'a pas (seule « HF » s'y calcule) : saisissez les articles, comme au tableau de facturation de RIG v2.");
            if (Condition(condition, p) is not { } remplie)
                return (null, $"la condition « {condition.Trim()} » de l'article {article} de l'événement {codeEve} lit une instance, qu'un événement de " +
                              "procédure collective n'a pas : la V3 ne la calcule pas ; saisissez les articles, comme au tableau de facturation de RIG v2.");
            if (!remplie) continue;
            if (Nombre(nombre, p) is not { } quantite)
                return (null, $"le nombre « {nombre} » de l'article {article} de l'événement {codeEve} compte des destinataires que la V3 ne calcule pas ; " +
                              "saisissez les articles, comme au tableau de facturation de RIG v2.");
            articles.Add(new FacturationV2.ArticleDemande(article, quantite, articles.Count == 0 ? p.Commentaire : null));
        }
        return (articles, null);
    }

    /// <summary>
    /// Le contexte des conditions d'article d'une PREVENTION (EvenementProcedure.AnalyseCondition, :3780-3990) : seule la condition « HF » s'y
    /// lit (une prevention est toujours hors forfait, HF :3989) -- le Forfait faux du contexte la rend vraie ; les autres (salaries, chiffre
    /// d'affaires, organes, RCS...) lisent la PC ou l'instance, qu'une prevention n'a pas : <see cref="ArticlesAsync"/> les refuse
    /// (<see cref="ContextePc.Prevention"/>). La date de reference du tarif : la saisine de sa premiere instance, sinon son ouverture,
    /// sinon maintenant (Prevention.DateReferenceFacturation, Prevention.cs:252-260) ; le commentaire « n° nom » (CommentaireFacturation, :235-239).
    /// </summary>
    internal static async Task<ContextePc> ContextePreventionAsync(GesteEnCours geste, Pc prv, CancellationToken ct)
    {
        DateTime? reference = null;
        if ((await EditionsV2.ColonnesAsync(geste, "v2.INSTANCE", ct)) is var ci && ci.Contains("INSTN_ID_PREVE") && ci.Contains("INSTN_DATE_SAISINE_GREFFE"))
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) INSTN_DATE_SAISINE_GREFFE FROM v2.INSTANCE WHERE INSTN_ID_PREVE = @p AND INSTN_DATE_SAISINE_GREFFE IS NOT NULL ORDER BY INSTN_ID_INSTN
                """, ct, new SqlParameter("@p", prv.Id)))
                if (await r.ReadAsync(ct)) reference = r.GetDateTime(0);
        if (reference is null && (await EditionsV2.ColonnesAsync(geste, "v2.PREVENTION", ct)).Contains("PREVE_DATE_OUVERTURE"))
            await using (var r = await geste.LireAsync("SELECT PREVE_DATE_OUVERTURE FROM v2.PREVENTION WHERE PREVE_ID_PREVE = @p", ct, new SqlParameter("@p", prv.Id)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) reference = r.GetDateTime(0);
        var commentaire = (prv.Numero + " " + prv.Nom).Trim();
        return new ContextePc(false, false, false, false, false, true, false, "", "", 0, 0m, 0, null, false, (reference ?? geste.Maintenant).Date,
            commentaire.Length > 8000 ? commentaire[..8000] : commentaire, []) { Prevention = true };
    }

    /// <summary>La facture d'un depot sur la PC, preparee AVANT toute ecriture : ce qui sera facture, ou pourquoi rien ne l'est.</summary>
    internal sealed record FacturePrevue(FacturationV2.Preparation? Preparation, string? SansFacture);

    /// <summary>
    /// LA FACTURE D'UN DEPOT SUR UNE PC, ses controles AVANT toute ecriture : une PC au forfait n'est pas facturee (MetierFacture =
    /// !PRCLL_FORFAIT_FACTURE, PROC_DEPPC.cs:87-88 ; OPE_FACTU_MASSE.ChangeValue, :112-118), ni un depot « Sans facture » ; sinon les articles
    /// de l'evenement (<see cref="ArticlesAsync"/>, OPE_EVENEMENT.DoGenererLesArticles, :1780-1793) -- aucun : pas de facture --, tarifes a la
    /// date de reference de la PC (OPE_FACTU_GESTCOM.cs:1042), au client propose de RIG v2 : le compte PC de la procedure
    /// (FacturationV2.PreparerAsync, clientParDefaut). Rend la preparation, ou l'erreur du champ (rien n'est ecrit).
    /// </summary>
    /// UNE PREVENTION (<paramref name="prevention"/>, PROC_DEPPRV) : jamais au forfait ; le contexte des conditions est
    /// <see cref="ContextePreventionAsync"/> ; son client est le compte prevention.
    internal static async Task<(FacturePrevue? Prevue, IssueGeste? Refus)> PreparerFactureAsync(GesteEnCours geste, Pc pc, string codeEve,
        string codeProcessus, CancellationToken ct, bool prevention = false)
    {
        if (pc.Forfait) return (new FacturePrevue(null, "procédure au forfait, sans facture"), null);
        if (geste.Valeur(FacturationV2.Etape, ChampSansFacture) is "true" or "1" or "oui" or "Oui")
            return (new FacturePrevue(null, "sans facture (« Sans facture » coché)"), null);
        var p = prevention ? await ContextePreventionAsync(geste, pc, ct) : await ContexteAsync(geste, pc, ct);
        List<FacturationV2.ArticleDemande> articles = [];
        var saisis = (geste.Valeur(FacturationV2.Etape, FacturationV2.ChampArticles) ?? "").Trim().Length > 0;
        if (!saisis)
        {
            var (calcules, refus) = await ArticlesAsync(geste, codeEve, p, ct);
            if (calcules is null) return (null, FacturationV2.Erreur(FacturationV2.ChampArticles, refus!));
            if (calcules.Count == 0) return (new FacturePrevue(null, $"sans facture (l'événement {codeEve} n'a pas d'article à facturer)"), null);
            articles = calcules;
        }
        if (pc.IdClient is null && (geste.Valeur(FacturationV2.Etape, FacturationV2.ChampClient) ?? "").Trim().Length == 0)
            return (null, FacturationV2.Erreur(FacturationV2.ChampClient, prevention
                ? $"La prévention {pc.Numero} n'a pas de client (compte prévention) : saisir l'abrégé du client à facturer."
                : $"La procédure {pc.Numero} n'a pas de client (compte PC) : saisir l'abrégé du client à facturer."));
        var (preparation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, codeProcessus, articles, p.DateReference, inpi: false, ct, clientParDefaut: pc.IdClient);
        // Les references du client, vides, sont le numero de la procedure : 19 factures de depot sur 19 tirees au sort dans RIG_DEV (23/12/2026).
        if (preparation is not null && preparation.Interlocuteur?.References is null)
            preparation = preparation with { Interlocuteur = (preparation.Interlocuteur ?? new FacturationV2.Interlocuteur(null, null, null)) with { References = pc.Numero } };
        return preparation is null ? (null, refusFacture) : (new FacturePrevue(preparation, null), null);
    }

    /// <summary>
    /// LE CERTIFICAT DE DEPOT, ses controles AVANT toute ecriture (OPE_DEPOT.cs:180-203, :234-276) : la case est cochee d'office selon la
    /// categorie du depot (R_CATEGORIED_AVEC_CERTIFICAT_DEPOT, :343) et cochee et verrouillee quand l'evenement a une piece numerisee
    /// (:184-186) -- « Sans certificat de dépôt » coche alors est refuse ; le parametre d'edition DEPOT_PC doit exister (sans lui,
    /// CreateDemandeEditionByParametreGeneration rend null et RIG v2 tombe, :258-276). Rend le parametre (null : pas de certificat), ou le refus.
    /// </summary>
    internal static async Task<(EditionsV2.ParametreEdition? Parametre, IssueGeste? Refus)> CertificatPrevuAsync(GesteEnCours geste, string etape,
        CodeAvecDepot code, CancellationToken ct, string codeParametre = ParametreCertificat, bool demande = false)
    {
        var sans = geste.Valeur(etape, ChampSansCertificat) is "true" or "1" or "oui" or "Oui";
        if (sans && code.PieceNumerisee)
            return (null, IssueGeste.Refuser($"« {etape} › {ChampSansCertificat} » : l'événement {code.Code} a une pièce numérisée, son certificat de dépôt est obligatoire.",
                [IssueGeste.Champ(etape, ChampSansCertificat, $"L'événement {code.Code} a une pièce numérisée : le certificat de dépôt est obligatoire (RIG v2 coche la case et la verrouille).")]));
        var avec = code.PieceNumerisee || (demande && !sans); // des destinataires choisis : l'agent coche « Édition du certificat de dépôt » (lot 38 du plan-9ec7f16d)
        if (!avec && !sans && (await EditionsV2.ColonnesAsync(geste, "rcs.CategorieDepot", ct)).Contains("AvecCertificatDepot"))
            await using (var r = await geste.LireAsync("""
                SELECT CONVERT(bit, ISNULL(AvecCertificatDepot, 0)) FROM rcs.CategorieDepot WHERE Code = @c
                """, ct, new SqlParameter("@c", code.Categorie)))
                avec = await r.ReadAsync(ct) && r.GetBoolean(0);
        if (!avec) return (null, null);
        if (await EditionsV2.ParametreAsync(geste, codeParametre, ct) is { } parametre) return (parametre, null);
        var message = $"Le paramètre d'édition {codeParametre} (certificat de dépôt {(codeParametre == ParametreCertificatPrevention ? "Prévention" : "PC")}) n'existe pas dans la base du greffe : RIG v2 ne peut pas poser le certificat." +
                      (code.PieceNumerisee ? " Faites créer ce paramètre dans RIG v2 (l'événement a une pièce numérisée)." : " Cochez « Sans certificat de dépôt » ou faites créer ce paramètre.");
        return (null, IssueGeste.Refuser($"« {etape} › {ChampSansCertificat} » : {message}", [IssueGeste.Champ(etape, ChampSansCertificat, message)]));
    }

    /// <summary>La demande d'edition du certificat (OPE_DEPOT.cs:258-276) : « Certificat de dépôt PC - n° du dépôt », entite source DEPOT_PC
    /// = le numero source du depot, sur la demande du depot. Rend son id.
    /// SON DESTINATAIRE, comme RIG v2 l'enregistre une fois son tableau des editions valide (une demande par destinataire coche ; RIG_DEV n'en a
    /// qu'un par certificat) : le document interne, coche par defaut (CreateEntiteXMLDestinataireDocumentInterne, DestinatairesEditionsLot2.cs:130-146),
    /// ou l'organe DEPOSANT d'une piece numerisee, que RIG v2 coche a sa place (OPE_DEPOT.cs:268-276, <paramref name="deposant"/>, DeposantAsync).
    /// Mesure sur RIG_DEV le 03/12/2026, certificats PC depuis 2025 : DEPPC 10 sur 10 au document interne ; DEPPCM 5 591 a l'organe deposant,
    /// 85 au document interne. SES PARAMETRES DE GENERATION : HAS_OBSERVATION du parametre DEPOT_PC et NUM_DEMANDE (la demande du depot).
    /// Sur une PREVENTION (<paramref name="prevention"/>) : le parametre DEPOT_PRV et le libelle « Certificat de dépôt Prévention - n° »
    /// (OPE_DEPOT.cs:254-256), comme les 3801_DEPOT_PRV de RIG_DEV.</summary>
    internal static async Task<int> EcrireCertificatAsync(GesteEnCours geste, EditionsV2.ParametreEdition parametre, DepotEcrit depot, CancellationToken ct,
        bool prevention = false, Deposant? deposant = null, EditionsEvenementV2.Destinataire? autre = null, string? titre = null, string? numeros = null)
    {
        // Les parametres que la demande garde une fois son destinataire pose par le tableau des editions : HAS_OBSERVATION et NUM_DEMANDE
        // (mesure sur RIG_DEV le 03/12/2026 : 12 831 certificats PC depuis 2025, aucun ne garde LISTE_ENTITE_DESTINATION).
        var generation = Generation(new Dictionary<string, string>
        {
            ["HAS_OBSERVATION"] = await ObservationAsync(geste, parametre.Code, ct), ["NUM_DEMANDE"] = depot.NumeroDemande,
        });
        var colonnes = new Dictionary<string, object?> { ["DMNED_PARAMETRE_GENERATION"] = generation, ["DMNED_TYPE_DESTINATAIRE"] = "ENTITE" };
        // Ce que l'edition garde du parametre et de la procedure, sur les 24 certificats de RIG_DEV tires au sort le 23/12/2026 (DEPPC et DCOFFRE) : maquette, processus, recto verso, libelle de la source, numeros.
        if (await EditionsEvenementV2.ReglageEditionAsync(geste, parametre.Code, ct) is { } reglage)
        {
            string P(string cle) => reglage.Parametres.GetValueOrDefault(cle, "").Trim();
            if (P("CODE_MAQUETTE").Length > 0) colonnes["DMNED_CODE_MAQUETTE"] = P("CODE_MAQUETTE");
            if (P("CODE_PROCESSUS").Length > 0) colonnes["DMNED_CODE_PROCESSUS"] = P("CODE_PROCESSUS");
            if (P("RECTO_VERSO") is "1" or "True" or "true") colonnes["DMNED_RECTO_VERSO"] = true;
        }
        if (!prevention) colonnes["DMNED_LIBELLE_SOURCE"] = "Dépôt PC";
        colonnes["DMNED_LES_NUMEROS"] = numeros ?? await RelancesRsurv.Scalaire(geste, "SELECT DMND_LES_NUMEROS FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@d", depot.IdDemande)) as string;
        if (autre is not null)
        {
            // Un autre destinataire de la PC ou de la prevention, coche par l'agent au tableau des editions de RIG v2 (une demande par
            // destinataire coche, DecouperDemandeEditionParDestinataire, DemandeEdition.cs:2747-2760) : le meme que le deposant, depuis la liste.
            colonnes["DMNED_CODE_ENTITE_DESTINATAIRE"] = autre.Code;
            colonnes["DMNED_VALEUR_ID_DESTINATAIRE"] = autre.Valeur.Length == 0 ? null : autre.Valeur;
            colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = autre.Libelle;
            colonnes["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = autre.Adresse.Length == 0 ? null : autre.Adresse;
            colonnes["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = autre.Email.Length == 0 ? null : autre.Email;
            colonnes["DMNED_REFERENCE_DESTINATAIRE"] = autre.Reference;
            colonnes["DMNED_NOM_COFFRE_FORT"] = autre.NomCoffre.Length == 0 ? null : autre.NomCoffre;
            colonnes["DMNED_ENVOI_AU_COFFRE"] = autre.NomCoffre.Length > 0;
            colonnes["DMNED_CODE_CFECP"] = autre.NomCoffre.Length == 0 ? null : parametre.Cfecp ?? EditionsEvenementV2.NatureCoffreParDefaut;
        }
        else if (deposant is null)
        {
            // Le document interne (DemandeEdition.SauveIEdition, RigMetier\Edition\DemandeEdition.cs:3903-3912) : sa designation, ni adresse,
            // ni courriel, ni coffre-fort -- les 3 212 certificats PC « interne » de RIG_DEV depuis 2025.
            colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne";
            colonnes["DMNED_ENVOI_AU_COFFRE"] = false;
            colonnes["DMNED_CODE_CFECP"] = null; // sans coffre, la nature s'efface (DemandeEdition.Sauve, DemandeEdition.cs:3933-3937 ; RIG_DEV : vide sur les 4 032 certificats internes de MPC depuis 2025)
        }
        else
        {
            // L'organe deposant, coche par RIG v2 (OPE_DEPOT.cs:268-276) : l'ENTITE de RecupDestEditLot2FROMProcedureCollective
            // (DestinatairesEditionsLot2.cs:1630-1651) -- code = sa fonction, valeur = MANDATAIRE_PC, son nom complet, son adresse, son courriel,
            // son numero interne, son coffre-fort (IEditionIsEnvoiAuCoffre : un nom de coffre, DemandeEdition.cs:3594-3608). Comme le certificat
            // 4448423 de RIG_DEV : LIQ, 665, « SELARL BERTHELOT & Associés ... », « 16 Rue Général Mangin|38100 GRENOBLE ».
            colonnes["DMNED_CODE_ENTITE_DESTINATAIRE"] = deposant.Fonction;
            colonnes["DMNED_VALEUR_ID_DESTINATAIRE"] = deposant.IdMandataire.ToString(CultureInfo.InvariantCulture);
            colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = deposant.Designation;
            colonnes["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = deposant.Adresse;
            colonnes["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = deposant.Mail;
            colonnes["DMNED_REFERENCE_DESTINATAIRE"] = deposant.Reference;
            colonnes["DMNED_NOM_COFFRE_FORT"] = deposant.Coffre;
            colonnes["DMNED_ENVOI_AU_COFFRE"] = deposant.Coffre is { Length: > 0 };
            if (deposant.Coffre is not { Length: > 0 }) colonnes["DMNED_CODE_CFECP"] = null;
        }
        return await EditionsV2.DemandeEditionAsync(geste, depot.IdDemande, parametre,
            $"{titre ?? (prevention ? "Certificat de dépôt Prévention" : "Certificat de dépôt PC")} - {depot.NumeroDepot}", ParametreCertificat,
            depot.NumeroSourceDepot, null, null, ct, colonnes);
    }

    /// <summary>Des parametres de generation comme ListeParametre.GetXmlParametre (Outils\AmiDLL\AmiSystem\ListeParametre.cs:310-331) : un
    /// element PARAMETRES, un attribut par cle, cles triees (OrderBy de la culture).</summary>
    internal static string Generation(IReadOnlyDictionary<string, string> parametres)
        => new XElement("PARAMETRES", parametres.OrderBy(p => p.Key, StringComparer.InvariantCulture).Select(p => new XAttribute(p.Key, p.Value)))
            .ToString(SaveOptions.DisableFormatting);

    /// <summary>HAS_OBSERVATION d'une edition (ParametreEdition.cs:298 : PRMED_HAS_OBSERVATION du parametre), « 1 » ou « 0 ».</summary>
    internal static async Task<string> ObservationAsync(GesteEnCours geste, string codeParametre, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct)).Contains("PRMED_HAS_OBSERVATION")) return "0";
        await using var r = await geste.LireAsync("SELECT TOP (1) CONVERT(int, ISNULL(PRMED_HAS_OBSERVATION, 0)) FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @c",
            ct, new SqlParameter("@c", codeParametre));
        return await r.ReadAsync(ct) && r.GetInt32(0) == 1 ? "1" : "0";
    }

    /// <summary>Le nom du greffe des editions, RigGreffe.ParametresEdition.TypeEtNomGreffeMin (RigTools\TOOLS\RigGreffe.cs:1585) :
    /// TYPE_GREFFE.NomGreffeMinuscule du CODE_GREFFE du greffe (INFO_GREFFE), une espace, PARAM_EDITIONS.PRMED_DE_NOM_MIN (« | »
    /// devenus « &lt;BR&gt; », :1542) ; « Greffe du Tribunal de Commerce de Grenoble » dans RIG_DEV. Vide si la base n'a pas ces tables.</summary>
    internal static async Task<string> GreffeNomAsync(GesteEnCours geste, CancellationToken ct)
    {
        var deNom = (await EditionsV2.ColonnesAsync(geste, "v2.PARAM_EDITIONS", ct)).Contains("PRMED_DE_NOM_MIN")
            ? "ISNULL((SELECT TOP (1) REPLACE(pe.PRMED_DE_NOM_MIN, '|', '<BR>') FROM v2.PARAM_EDITIONS AS pe), '')" : "''";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) ISNULL(tg.NomGreffeMinuscule, '') + ' ' + {deNom}
            FROM ref.InformationGreffe AS ig
            JOIN ref.Greffe AS cg ON cg.Code = ig.CodeGreffe
            JOIN ref.TypeGreffe AS tg ON tg.Code = cg.TypeGreffe
            """, ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : "";
    }

    // ------------------------------------------------------------ LE DEPOSANT DE LA PIECE NUMERISEE (lot 8, plan-0b5d53ce, 03/12/2026)

    /// <summary>Le champ du deposant de la piece numerisee (EVNPR_ID_DEPOSANT_GED de l'evenement, OPE_EVENEMENT).</summary>
    internal const string ChampDeposant = "Déposant de la pièce numérisée";

    /// <summary>L'organe qui a depose la piece numerisee : sa fonction sur la procedure, le mandataire (MANDATAIRE_PC) et ce que le certificat
    /// porte de lui (EcrireCertificatAsync).</summary>
    internal sealed record Deposant(string Fonction, int IdMandataire, string Abrege, string Designation, string? Adresse, string? Mail,
                                    string? Coffre, string? Reference);

    /// <summary>
    /// LE DEPOSANT D'UNE PIECE NUMERISEE, a qui RIG v2 adresse le certificat de depot (OPE_DEPOT.cs:268-276 ; DEPPCM :
    /// OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:359-365) : un evenement avec piece numerisee dont le deposant n'est pas « AUTRE ». Mesure sur RIG_DEV
    /// le 03/12/2026 : 5 591 des 5 676 certificats des depots en masse depuis 2025 vont a l'organe deposant (5 423 evenements MANDATAIRE_PC).
    /// Saisie : « FONCTION » ou « FONCTION ABREGE » (« LIQ », « LIQ ABREGE »), un MANDATAIRE en mission sur la procedure (GERER_PC, ou ajoute
    /// par ce depot, moins ceux dont il termine la mission). Refus (le champ en rouge) : code sans piece numerisee ou au deposant « AUTRE »,
    /// fonction inconnue ou de juge, aucun organe ou plusieurs sans abrege.
    /// </summary>
    internal static async Task<(Deposant? Deposant, string? Refus)> DeposantAsync(GesteEnCours geste, string porteur, int idPorteur, CodeAvecDepot code,
        string saisie, OrganesDuDepot organes, CancellationToken ct)
    {
        var morceaux = saisie.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (morceaux.Length is < 1 or > 2)
            return (null, $"« {saisie} » est illisible : la fonction de l'organe déposant, puis son abrégé s'il y en a plusieurs (« LIQ », « LIQ ABREGE »).");
        if (!code.PieceNumerisee)
            return (null, $"Le code {code.Code} n'a pas de pièce numérisée (CODE_EVE_PRO) : RIG v2 n'adresse le certificat à un déposant que pour une " +
                          "pièce numérisée. Videz ce champ.");
        if (code.TypeDeposantGed == "AUTRE")
            return (null, $"Le code {code.Code} prévoit un déposant « AUTRE » : RIG v2 adresse alors le certificat au document interne. Videz ce champ.");
        var fonction = morceaux[0].ToUpperInvariant();
        var (juge, refusFonction) = await FonctionOrganeAsync(geste, fonction, ct);
        if (refusFonction is not null) return (null, refusFonction);
        if (juge) return (null, $"« {fonction} » est une fonction de juge : le déposant d'une pièce numérisée est un mandataire de la procédure (MANDATAIRE_PC).");

        var gerer = await EditionsV2.ColonnesAsync(geste, "v2.GERER_PC", ct);
        var reference = gerer.Contains("GRRPC_NUMERO_INTERNE") ? "g.GRRPC_NUMERO_INTERNE" : "CAST(NULL AS varchar(40))";
        var candidats = new List<(int Id, string Abrege, string? Reference)>();
        await using (var r = await geste.LireAsync($"""
            SELECT g.GRRPC_ID_MNDPC, ISNULL(RTRIM(m.MNDPC_ABREGE), '') AS Abrege, {reference} AS Reference
            FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
            WHERE g.GRRPC_ID_{porteur} = @p AND g.GRRPC_FONCTION_PC = @f AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0
            ORDER BY g.GRRPC_NUM_ORDRE
            """, ct, new SqlParameter("@p", idPorteur), new SqlParameter("@f", fonction)))
            while (await r.ReadAsync(ct))
                candidats.Add((r.GetInt32(0), FormeLigne.Texte(r, "Abrege"), r["Reference"] is string s && s.Trim().Length > 0 ? s.Trim() : null));
        candidats.RemoveAll(c => organes.Fins.Any(f => !f.Organe.Juge && f.Organe.Fonction == fonction && f.Organe.Id == c.Id));
        candidats.AddRange(organes.Ajouts.Where(a => !a.Juge && a.Fonction == fonction).Select(a => (a.Id, a.Abrege, (string?)null)));
        if (morceaux.Length == 2) candidats.RemoveAll(c => !string.Equals(c.Abrege, morceaux[1], StringComparison.OrdinalIgnoreCase));
        if (candidats.Count == 0)
            return (null, $"Aucun organe « {saisie} » n'est en mission sur cette procédure : le déposant est un de ses mandataires (« LIQ », « LIQ ABREGE »).");
        if (candidats.Select(c => c.Id).Distinct().Count() > 1)
            return (null, $"Plusieurs organes {fonction} sont en mission sur cette procédure ({string.Join(", ", candidats.Select(c => c.Abrege).Distinct())}) : " +
                          $"saisissez « {fonction} ABREGE ».");
        var (id, abrege, numeroInterne) = candidats[0];
        return (await OrganeAsync(geste, fonction, id, abrege, numeroInterne, ct), null);
    }

    /// <summary>Le champ des autres destinataires du certificat (le tableau des editions de RIG v2, ou l'agent coche d'autres lignes de la liste).</summary>
    internal const string ChampAutresDestinataires = "Autres destinataires du certificat";

    /// <summary>
    /// LES AUTRES DESTINATAIRES DU CERTIFICAT DE DEPOT que l'agent cocherait au tableau des editions de RIG v2 : la liste du certificat est celle
    /// de la PC ou de la prevention (OPE_DEPOT.cs:265 : Evenement.EntiteParente.destinataireEditionLot2.listeEntites -- RecupDestEditLot2FROM-
    /// ProcedureCollective / FROMPrevention, EditionsEvenementV2.ListePcAsync / ListePreventionAsync), et chaque ligne cochee recoit sa demande
    /// d'edition (DecouperDemandeEditionParDestinataire). Saisie : une ligne par destinataire, « CODE » (« PC », « DIR », « CREAN », « LIQ »…, ou
    /// le code d'un destinataire institutionnel), « CODE/valeur » quand plusieurs portent ce code. Rend les destinataires dans l'ordre de la liste,
    /// ou le refus d'une ligne (le champ en rouge) : un code absent de la liste, ou ambigu (avec les « CODE/valeur » possibles). La liste est lue
    /// avant l'ecriture du depot : un organe que ce depot ajoute n'y est pas encore.
    /// </summary>
    internal static async Task<(List<EditionsEvenementV2.Destinataire>? Destinataires, string? Refus)> AutresDestinatairesAsync(GesteEnCours geste,
        string porteur, int id, string saisie, CancellationToken ct)
    {
        var liste = porteur == "PREVE" ? await EditionsEvenementV2.ListePreventionAsync(geste, id, ct) : await EditionsEvenementV2.ListePcAsync(geste, id, ct);
        var retenus = new List<EditionsEvenementV2.Destinataire>();
        foreach (var ligne in Lignes(saisie))
        {
            var barre = ligne.IndexOf('/', StringComparison.Ordinal);
            var code = (barre < 0 ? ligne : ligne[..barre]).Trim();
            var valeur = barre < 0 ? null : ligne[(barre + 1)..].Trim();
            var trouves = liste.Where(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase) && (valeur is null || e.Valeur.Equals(valeur, StringComparison.OrdinalIgnoreCase))).ToList();
            if (trouves.Count == 0 && valeur is null)
                trouves = liste.Where(e => e.Code.StartsWith("INST_", StringComparison.Ordinal) && e.Valeur.Equals(code, StringComparison.OrdinalIgnoreCase)).ToList();
            if (trouves.Count > 1)
                return (null, $"Plusieurs destinataires « {code.ToUpperInvariant()} » dans la liste de la procédure : précisez lequel -- " +
                              string.Join(", ", trouves.Select(e => $"{e.Code}/{e.Valeur} ({e.Libelle})")) + ".");
            if (trouves.Count == 0)
                return (null, $"Aucun destinataire « {ligne} » dans la liste de la procédure (ses destinataires : " +
                              string.Join(", ", liste.Select(e => e.Code).Distinct()) + ").");
            if (!retenus.Any(e => e.Code == trouves[0].Code && e.Valeur == trouves[0].Valeur)) retenus.Add(trouves[0]);
        }
        return ([.. retenus.OrderBy(e => liste.FindIndex(l => l.Code == e.Code && l.Valeur == e.Valeur))], null);
    }

    /// <summary>Ce qu'une edition adressee a l'organe MANDATAIRE_PC <paramref name="id"/> porte de lui (l'ENTITE de
    /// RecupDestEditLot2FROMProcedureCollective, DestinatairesEditionsLot2.cs:1630-1651) : sa fonction, son nom complet, son adresse, son courriel,
    /// son coffre-fort, son numero interne. Sert au certificat de depot (DeposantAsync) et aux avis d'admission (CreancesPcV2.AvisAsync).</summary>
    internal static async Task<Deposant> OrganeAsync(GesteEnCours geste, string fonction, int id, string abrege, string? numeroInterne,
        CancellationToken ct)
    {
        // MandatairePC : NomComplet (Outils.FormerNomComplet, Outils.cs:663-669 : l'abrege d'edition de la civilite sauf PM et ND), Adresse,
        // MNDPC_ADRESSE_MAIL, NomCoffre (vide avant MNDPC_DATE_DEMARRAGE_COFFRE, MandatairePC.cs:86-93).
        var mnd = await EditionsV2.ColonnesAsync(geste, "v2.MANDATAIRE_PC", ct);
        string M(string c) => mnd.Contains(c) ? $"m.{c}" : $"CAST(NULL AS nvarchar(255)) AS {c}";
        var civilites = (await EditionsV2.ColonnesAsync(geste, "ref.Civilite", ct)).Contains("LibelleAbrege") && mnd.Contains("MNDPC_CIVILITE")
            ? "(SELECT TOP (1) c.LibelleAbrege FROM ref.Civilite AS c WHERE c.Code = m.MNDPC_CIVILITE)" : "CAST(NULL AS varchar(10))";
        var coffre = mnd.Contains("MNDPC_NOM_COFFRE")
            ? (mnd.Contains("MNDPC_DATE_DEMARRAGE_COFFRE")
                ? "CASE WHEN m.MNDPC_DATE_DEMARRAGE_COFFRE > CAST(@aujourdhui AS date) THEN '' ELSE m.MNDPC_NOM_COFFRE END" : "m.MNDPC_NOM_COFFRE")
            : "CAST(NULL AS varchar(100))";
        string civ = "", abregeCiv = "", nom = "", complement = "";
        string? mail = null, nomCoffre = null;
        int? idAdresse = null;
        await using (var r = await geste.LireAsync($"""
            SELECT {M("MNDPC_CIVILITE")}, {civilites} AS AbregeCiv, {M("MNDPC_NOM")}, {M("MNDPC_COMPLEMENT_NOM")}, {M("MNDPC_ADRESSE_MAIL")},
                   {coffre} AS Coffre, {(mnd.Contains("MNDPC_ID_ADRBS") ? "m.MNDPC_ID_ADRBS" : "CAST(NULL AS int)")} AS Adresse
            FROM v2.MANDATAIRE_PC AS m WHERE m.MNDPC_ID_MNDPC = @id
            """, ct, new SqlParameter("@id", id), new SqlParameter("@aujourdhui", geste.Maintenant.Date)))
            if (await r.ReadAsync(ct))
            {
                (civ, abregeCiv, nom, complement) = (FormeLigne.Texte(r, "MNDPC_CIVILITE").Trim(), FormeLigne.Texte(r, "AbregeCiv").Trim(),
                    FormeLigne.Texte(r, "MNDPC_NOM").Trim(), FormeLigne.Texte(r, "MNDPC_COMPLEMENT_NOM").Trim());
                mail = r["MNDPC_ADRESSE_MAIL"] is string m && m.Trim().Length > 0 ? m.Trim() : null;
                nomCoffre = r["Coffre"] is string c && c.Trim().Length > 0 ? c.Trim() : null;
                idAdresse = r["Adresse"] is int a ? a : null;
            }
        var designation = (civ is "PM" or "ND" ? $"{nom} {complement}" : $"{abregeCiv} {nom} {complement}").Trim();
        var bloc = idAdresse is { } adr && await EditionsEvenement.BlocAdresseAsync(geste, adr, ct) is { Length: > 0 } b ? b : null;
        return new Deposant(fonction, id, abrege, designation, bloc, mail, nomCoffre, numeroInterne);
    }

    /// <summary>Le deposant sur l'evenement survenu (OPE_EVENEMENT : EVNPR_AVEC_PIECE_NUMERISE, EVNPR_TYPE_DEPOSANT_GED « MANDATAIRE_PC »,
    /// EVNPR_ID_DEPOSANT_GED = le MANDATAIRE_PC), comme les evenements des depots en masse de RIG_DEV. Une colonne absente (un banc) n'est pas ecrite.</summary>
    /// <summary>Le type du deposant pour la GED (VIDIGED_PARAMETRAGE, DEPOSANT) : un administrateur judiciaire, sinon un mandataire.</summary>
    private static string TypeDeposant(Deposant deposant) => deposant.Fonction == "ADJ" ? "ADMINISTRATEUR" : "MANDATAIRE_PC";

    internal static async Task EcrireDeposantAsync(GesteEnCours geste, int idEvenement, Deposant deposant, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        var sets = new List<string> { "EVNPR_AVEC_PIECE_NUMERISE = 1" };
        if (colonnes.Contains("EVNPR_TYPE_DEPOSANT_GED")) sets.Add($"EVNPR_TYPE_DEPOSANT_GED = '{TypeDeposant(deposant)}'");
        if (colonnes.Contains("EVNPR_ID_DEPOSANT_GED")) sets.Add("EVNPR_ID_DEPOSANT_GED = @d");
        await geste.EcrireAsync($"UPDATE v2.EVENEMENT_PROCEDURE SET {string.Join(", ", sets)} WHERE EVNPR_ID_EVNPR = @e", ct,
            new SqlParameter("@d", deposant.IdMandataire), new SqlParameter("@e", idEvenement));
    }

    // ------------------------------------------------------------ LES ORGANES SAISIS AU DEPOT (lot 8, plan-0b5d53ce, 03/12/2026)

    /// <summary>Un organe saisi : sa fonction (FONCTION_PC), juge (ETRE_JUGE_COMM) ou mandataire (GERER_PC), l'id du juge ou du mandataire, son
    /// abrege, la mission d'un administrateur.</summary>
    internal sealed record OrganeSaisi(string Fonction, bool Juge, int Id, string Abrege, string? Mission);

    /// <summary>Les organes que le depot ajoute et ceux dont il termine la mission (avec la ligne GERER_PC ou ETRE_JUGE_COMM en mission).</summary>
    internal sealed record OrganesDuDepot(List<OrganeSaisi> Ajouts, List<(OrganeSaisi Organe, int IdLigne)> Fins)
    {
        public bool Vide => Ajouts.Count == 0 && Fins.Count == 0;
    }

    /// <summary>Les fonctions de juge quand la base n'a pas FONCTION_PC (un banc) : celles que la V3 ecrit dans ETRE_JUGE_COMM.</summary>
    private static readonly string[] FonctionsJuge = ["JCT", "JCS", "JCP", "JC"];

    /// <summary>
    /// LA GRILLE DES ORGANES DE L'ETAPE « Organes » (EtapeOrganesPc / EtapeOrganesPrv : PROC_DEPPC.cs:75-76, PROC_DEPPRV.cs:74-75), ses controles
    /// AVANT toute ecriture. Une ligne par organe, « FONCTION ABREGE » (« ADJ ABREGE MISSION » pour un administrateur) :
    ///   - la fonction est une fonction d'organe de FONCTION_PC (R_FONCTIONPC_EST_ORGANE_PC) ; ses types 1 et 3 (juge commissaire, juge de la
    ///     prevention : R_FONCTIONPC_TYPE_FONCTION, lus sur RIG_DEV le 03/12/2026) sont des JUGES (ETRE_JUGE_COMM), les autres des MANDATAIRES
    ///     (GERER_PC) ;
    ///   - le juge est actif et a la qualite de sa fonction (JCT : JUG_JUGE_COMMISSAIRE, JCS : JUG_JUGE_COMMISS_SUPPLEANT, JCP :
    ///     JUG_JUGE_PREVENTION) ; le mandataire est actif au repertoire (MANDATAIRE_PC) ;
    ///   - la mission (GRRPC_CODE_MISSION) ne se saisit que pour un administrateur, parmi celles de RIG_DEV ;
    ///   - une FIN DE MISSION vise un organe EN mission sur la procedure (la case « fin de mission » de la grille).
    /// Rend les changements, ou le refus de la ligne et le champ a mettre en rouge.
    /// </summary>
    internal static async Task<(OrganesDuDepot? Organes, string? Refus, string? Champ)> OrganesAsync(GesteEnCours geste, string porteur, int idPorteur,
        string ajouts, string fins, string champAjouts, string champFins, CancellationToken ct)
    {
        var o = new OrganesDuDepot([], []);
        foreach (var (texte, champ, fin) in new[] { (ajouts, champAjouts, false), (fins, champFins, true) })
            foreach (var ligne in Lignes(texte))
            {
                var morceaux = ligne.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (morceaux.Length < 2 || morceaux.Length > (fin ? 2 : 3))
                    return (null, $"La ligne « {ligne} » est illisible : un organe par ligne, sa fonction puis l'abrégé du mandataire ou du juge" +
                                  (fin ? " (« LIQ ABREGE »)." : ", puis la mission d'un administrateur (« LIQ ABREGE », « ADJ ABREGE ASS »)."), champ);
                var fonction = morceaux[0].ToUpperInvariant();
                var (juge, refusFonction) = await FonctionOrganeAsync(geste, fonction, ct);
                if (refusFonction is not null) return (null, refusFonction, champ);
                var abrege = morceaux[1];
                int? id = juge ? await JugeActifAsync(geste, abrege, fonction, ct) : await MandataireActifAsync(geste, abrege, ct);
                if (id is null)
                    return (null, juge ? $"Aucun juge actif n'a l'abrégé « {abrege} » avec la qualité de {fonction} (JUGE)."
                                       : $"Aucun mandataire actif n'a l'abrégé « {abrege} » dans le répertoire du greffe (MANDATAIRE_PC).", champ);
                string? mission = morceaux.Length == 3 ? morceaux[2].ToUpperInvariant() : null;
                if (mission is not null && fonction != "ADJ")
                    return (null, $"Une mission ne se saisit que pour un administrateur judiciaire (ADJ) : « {ligne} ».", champ);
                if (mission is not null && !EcrivainNouvellesProcedures.Missions.Contains(mission))
                    return (null, $"« {mission} » n'est pas une mission d'administrateur ({string.Join(", ", EcrivainNouvellesProcedures.Missions)}).", champ);
                var organe = new OrganeSaisi(fonction, juge, id.Value, abrege, mission);
                if (!fin) { o.Ajouts.Add(organe); continue; }
                var sql = juge
                    ? $"SELECT TOP (1) ETJCM_ID_ETJCM FROM v2.ETRE_JUGE_COMM WHERE ETJCM_ID_{porteur} = @p AND ETJCM_FONCTION_PC = @f AND ETJCM_ID_JUG = @i AND ISNULL(ETJCM_FIN_MISSION, 0) = 0 ORDER BY ETJCM_NUM_ORDRE"
                    : $"SELECT TOP (1) GRRPC_ID_GRRPC FROM v2.GERER_PC WHERE GRRPC_ID_{porteur} = @p AND GRRPC_FONCTION_PC = @f AND GRRPC_ID_MNDPC = @i AND ISNULL(GRRPC_FIN_MISSION, 0) = 0 ORDER BY GRRPC_NUM_ORDRE";
                await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@p", idPorteur), new SqlParameter("@f", fonction), new SqlParameter("@i", id.Value));
                if (!await r.ReadAsync(ct))
                    return (null, $"« {fonction} {abrege} » n'est pas en mission sur cette procédure : sa mission ne peut pas prendre fin.", champ);
                o.Fins.Add((organe, Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture)));
            }
        return (o, null, null);
    }

    /// <summary>La fonction <paramref name="fonction"/> est-elle une fonction de juge (types 1 et 3 de FONCTION_PC) ? Le refus si elle n'est pas
    /// une fonction d'organe. Sans FONCTION_PC (un banc) : les fonctions de juge de la V3, toute autre est un mandataire.</summary>
    private static async Task<(bool Juge, string? Refus)> FonctionOrganeAsync(GesteEnCours geste, string fonction, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.FONCTION_PC", ct);
        if (!colonnes.Contains("R_FONCTIONPC_TYPE_FONCTION")) return (FonctionsJuge.Contains(fonction), null);
        var organe = colonnes.Contains("R_FONCTIONPC_EST_ORGANE_PC") ? "CONVERT(int, ISNULL(R_FONCTIONPC_EST_ORGANE_PC, 0))" : "1";
        await using var r = await geste.LireAsync($"SELECT {organe}, ISNULL(R_FONCTIONPC_TYPE_FONCTION, 0) FROM v2.FONCTION_PC WHERE R_FONCTIONPC_VALEUR = @f", ct,
            new SqlParameter("@f", fonction));
        if (!await r.ReadAsync(ct) || r.GetInt32(0) != 1) return (false, $"« {fonction} » n'est pas une fonction d'organe de procédure collective (FONCTION_PC).");
        return (Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture) is 1 or 3, null);
    }

    /// <summary>Le mandataire actif d'abrege <paramref name="abrege"/> du repertoire (MANDATAIRE_PC) ; null sinon.</summary>
    internal static async Task<int?> MandataireActifAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) MNDPC_ID_MNDPC FROM v2.MANDATAIRE_PC WHERE MNDPC_ABREGE = @a AND ISNULL(MNDPC_ACTIF, 0) = 1 ORDER BY MNDPC_ID_MNDPC
            """, ct, new SqlParameter("@a", abrege));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Le juge actif d'abrege <paramref name="abrege"/> qui a la qualite de <paramref name="fonction"/> (JUGE) ; null sinon.</summary>
    internal static async Task<int?> JugeActifAsync(GesteEnCours geste, string abrege, string fonction, CancellationToken ct)
    {
        var qualite = fonction switch { "JCT" => "JUG_JUGE_COMMISSAIRE", "JCS" => "JUG_JUGE_COMMISS_SUPPLEANT", "JCP" => "JUG_JUGE_PREVENTION", _ => null };
        if (qualite is not null && !(await EditionsV2.ColonnesAsync(geste, "v2.JUGE", ct)).Contains(qualite)) qualite = null;
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) JUG_ID_JUG FROM v2.JUGE WHERE JUG_ABREGE = @a AND ISNULL(JUG_ACTIF, 0) = 1{(qualite is null ? "" : $" AND ISNULL({qualite}, 0) = 1")}
            ORDER BY JUG_ID_JUG
            """, ct, new SqlParameter("@a", abrege));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// ECRIT les changements d'organes de la grille : la fin de mission (GRRPC_FIN_MISSION / ETJCM_FIN_MISSION, et la date de fin), puis chaque
    /// organe ajoute, numerote apres ceux de sa fonction sur la procedure, en mission, sa mission d'administrateur. La date de debut ou de fin est
    /// celle de l'evenement depose : RIG v2 la fait saisir dans la grille, et la PC 27768 de RIG_DEV (conversion au 01/08/2025) porte la fin du MDJ
    /// et le debut du LIQ a la date du jugement. Rend les traces.
    /// </summary>
    internal static async Task<List<TraceGeste>> EcrireOrganesAsync(GesteEnCours geste, string porteur, int idPorteur, string numero, OrganesDuDepot o,
        DateTime date, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var gerer = await EditionsV2.ColonnesAsync(geste, "v2.GERER_PC", ct);
        var etre = await EditionsV2.ColonnesAsync(geste, "v2.ETRE_JUGE_COMM", ct);
        foreach (var (organe, ligne) in o.Fins)
        {
            var (table, cle, prefixe, colonnes) = organe.Juge ? ("v2.ETRE_JUGE_COMM", "ETJCM_ID_ETJCM", "ETJCM", etre) : ("v2.GERER_PC", "GRRPC_ID_GRRPC", "GRRPC", gerer);
            var dateFin = colonnes.Contains(prefixe + "_DATE_FIN") ? $", {prefixe}_DATE_FIN = @d" : "";
            await geste.EcrireAsync($"UPDATE {table} SET {prefixe}_FIN_MISSION = 1{dateFin} WHERE {cle} = @id", ct,
                new SqlParameter("@d", date.Date), new SqlParameter("@id", ligne));
            traces.Add(new TraceGeste("affaire", $"la mission de {organe.Fonction} {organe.Abrege} sur {numero}", ligne.ToString(CultureInfo.InvariantCulture),
                "a modifie", new { FinMission = false }, new { FinMission = true, DateFin = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }));
        }
        foreach (var organe in o.Ajouts)
        {
            var (table, cle, prefixe, colonnes) = organe.Juge ? ("v2.ETRE_JUGE_COMM", "ETJCM_ID_ETJCM", "ETJCM", etre) : ("v2.GERER_PC", "GRRPC_ID_GRRPC", "GRRPC", gerer);
            short ordre;
            await using (var r = await geste.LireAsync($"""
                SELECT ISNULL(MAX({prefixe}_NUM_ORDRE), 0) + 1 FROM {table} WITH (UPDLOCK, HOLDLOCK) WHERE {prefixe}_ID_{porteur} = @p AND {prefixe}_FONCTION_PC = @f
                """, ct, new SqlParameter("@p", idPorteur), new SqlParameter("@f", organe.Fonction)))
            {
                await r.ReadAsync(ct);
                ordre = Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture);
            }
            var valeurs = new Dictionary<string, object?>
            {
                [$"{prefixe}_ID_{porteur}"] = idPorteur, [$"{prefixe}_NUM_ORDRE"] = ordre, [$"{prefixe}_FONCTION_PC"] = organe.Fonction,
                [$"{prefixe}_FIN_MISSION"] = false, [organe.Juge ? "ETJCM_ID_JUG" : "GRRPC_ID_MNDPC"] = organe.Id,
            };
            if (!organe.Juge) valeurs["GRRPC_CODE_MISSION"] = organe.Mission;
            if (colonnes.Contains(prefixe + "_DATE_DEBUT")) valeurs[prefixe + "_DATE_DEBUT"] = date.Date;
            var id = await InsererAsync(geste, table, cle, valeurs, ct);
            traces.Add(new TraceGeste("affaire", $"{organe.Fonction} {organe.Abrege} sur {numero}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Fonction = organe.Fonction, Abrege = organe.Abrege, Ordre = ordre, organe.Mission, DateDebut = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }));
        }
        return traces;
    }

    /// <summary>Les changements d'organes, en mots, pour le message du geste.</summary>
    internal static string MessageOrganes(OrganesDuDepot o)
        => string.Join(" ; ", new[]
        {
            o.Ajouts.Count == 0 ? null : "organes ajoutés : " + string.Join(", ", o.Ajouts.Select(a => $"{a.Fonction} {a.Abrege}" + (a.Mission is null ? "" : $" ({a.Mission})"))),
            o.Fins.Count == 0 ? null : "fins de mission : " + string.Join(", ", o.Fins.Select(f => $"{f.Organe.Fonction} {f.Organe.Abrege}")),
        }.Where(m => m is not null));

    // ------------------------------------------------------------ LES DIRIGEANTS SAISIS AU DEPOT (lot 37, plan-0b5d53ce, 08/12/2026)

    /// <summary>Les champs des dirigeants de l'etape « Organes et dirigeants » (ETP_DIRIGEANTS_PC, PROC_DEPPC.Designer.cs:31).</summary>
    internal const string ChampDirigeants = "Dirigeants", ChampDirigeantsRetires = "Dirigeants retirés";

    /// <summary>Une adresse saisie « voie, code postal commune ».</summary>
    internal sealed record AdresseSaisie(string Voie, string CodePostal, string Localite);

    /// <summary>Un dirigeant saisi : les champs de OPE_DIRIGEANTS_PC (DoInitZoneSaisie, :115-150), tels que DirigeantPC.Sauve (:372) les ecrit.</summary>
    internal sealed record DirigeantSaisi(string Fonction, string Civilite, string? Patronyme, string? Prenoms, string? NomUsage, string? Denomination,
        string? Sigle, DateTime? Naissance, string? Lieu, string? Departement, string? Arrondissement, string? Pays, string? Nationalite,
        AdresseSaisie? Adresse, string? Telephone, string? Mail, string? Precision = null, string? Representant = null)
    {
        /// <summary>Personne morale : civilite PM ou ND (ComboCivilite_ChangementValeur, :159).</summary>
        public bool PersonneMorale => Civilite is "PM" or "ND";
        public string Nom => PersonneMorale ? Denomination ?? "" : $"{Patronyme} {Prenoms}".Trim();
    }

    /// <summary>Un dirigeant de la procedure que le depot retire (DoDelete) : sa ligne, son code de la liste (PDIR, DIR2…), son nom.</summary>
    internal sealed record DirigeantRetire(int Id, string Code, string Nom);

    /// <summary>Les dirigeants que le depot ajoute et ceux qu'il retire.</summary>
    internal sealed record DirigeantsDuDepot(List<DirigeantSaisi> Ajouts, List<DirigeantRetire> Retraits)
    {
        public bool Vide => Ajouts.Count == 0 && Retraits.Count == 0;
    }

    /// <summary>Les cles des renseignements facultatifs d'une ligne de dirigeant, sans accent.</summary>
    private static readonly string[] ClesDirigeant = ["naissance", "lieu", "departement", "arrondissement", "pays", "nationalite", "usage", "adresse", "telephone", "courriel", "precision", "representant"];

    /// <summary>
    /// LA SAISIE DES DIRIGEANTS DE L'ETAPE « Dirigeants » DU DEPOT (ETP_DIRIGEANTS_PC, PROC_DEPPC.Designer.cs:31 ; OPE_DIRIGEANTS_PC.cs), ses
    /// controles AVANT toute ecriture. Reprise par la modification d'une PC (lot 30) : <paramref name="porteur"/> PRCLL ou PREVE.
    /// « Dirigeants » : un dirigeant par ligne, « FONCTION ; CIVILITÉ ; NOM ; PRÉNOMS » (une personne morale : « FONCTION ; PM ; DÉNOMINATION ;
    /// SIGLE »), puis ses autres renseignements en « clé=valeur » : naissance=jj/mm/aaaa, lieu=, département=, arrondissement=, pays=,
    /// nationalité=, usage= (nom d'usage), adresse=« voie, code postal commune », téléphone=, courriel=, précision= (la fonction en clair,
    /// DRGPC_FONCTION_CLAIR, MultiLineDescrFonction :121), représentant= (le texte du représentant d'une personne morale, DRGPC_TEXTE_REPPM,
    /// ultTBTextePM :128, cache pour une personne physique :185-189).
    /// « Dirigeants retirés » : un par ligne, son code de la liste de la procedure (PDIR le premier, DIR2, DIR3… : DirigeantPC.CboSynonyme, :397).
    /// Les controles de RIG v2, au mot pres quand il en a un :
    ///   - la fonction est une valeur de FONCTION_DIRIGEANT (ComboFonction, :120), la civilite une de CIVILITE (ComboCivilite) ;
    ///   - la date de naissance n'est pas apres le jour (VerifierDateNaissance, :426-433) ;
    ///   - un departement fait naitre en France (IntDepNaissance_ChangementValeur, :435-443 : le pays passe a FRA, en lecture seule) ; ne en France :
    ///     le departement est obligatoire, 97 et 98 ont trois chiffres, la commune et le departement s'accordent (VerifierDepartementNaissance,
    ///     :406-424) ; un lieu sans departement ni pays prend le departement de sa commune s'il est unique, sinon le departement passe en rouge
    ///     (TextLieuNaissance_ChangementValeur, :350-385 ; sans CastNomCommune : le nom saisi tel quel) ;
    ///   - l'arrondissement : Paris 1-20, Lyon 1-9, Marseille 1-16, aucune autre ville (VerifierArrondissementNaissance, :390-404 ; la zone est
    ///     cachee ailleurs, _MajVisibiliteArrondissement :333-344) ;
    ///   - une personne morale n'a ni naissance, ni lieu, ni pays, ni nationalite (zones cachees, ComboCivilite_ChangementValeur :158-170 ; DirigeantPC.Sauve, :372) ;
    ///   - le pays et la nationalite sont des valeurs de PAYS et NATIONALITE.
    /// Controles de la V3 (une saisie que l'ecrivain ignorerait) : le nom (patronyme ou denomination) est exige, une cle inconnue, une adresse
    /// illisible, un dirigeant retire absent de la procedure passent le champ en rouge. L'adresse vide reste un avertissement dans RIG v2
    /// (DoVerifier, :94-100) : acceptee.
    /// </summary>
    internal static async Task<(DirigeantsDuDepot? Dirigeants, string? Refus, string? Champ)> DirigeantsAsync(GesteEnCours geste, string porteur, int idPorteur,
        string ajouts, string retraits, string champAjouts, string champRetraits, CancellationToken ct)
    {
        var d = new DirigeantsDuDepot([], []);
        // Un dirigeant par LIGNE : le « ; » separe ses champs, il ne coupe pas la saisie comme Lignes le fait pour les organes (mesure le 08/12/2026
        // sur la copie de dev : « GERAN ; MME ; DURAND ; Marie » etait lu comme quatre lignes, « GERAN » refuse comme illisible).
        foreach (var ligne in ajouts.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (dirigeant, refus) = await DirigeantAsync(geste, ligne, ct);
            if (dirigeant is null) return (null, refus, champAjouts);
            d.Ajouts.Add(dirigeant);
        }
        if (Lignes(retraits).Any())
        {
            var existants = await DirigeantsDeLaProcedureAsync(geste, porteur, idPorteur, ct);
            foreach (var ligne in Lignes(retraits))
            {
                var code = ligne.Trim().ToUpperInvariant();
                if (existants.FirstOrDefault(e => e.Code == code) is not { } existant)
                    return (null, $"Aucun dirigeant « {ligne.Trim()} » sur cette procédure (" +
                                  (existants.Count == 0 ? "elle n'en a aucun)." : $"ses dirigeants : {string.Join(", ", existants.Select(e => $"{e.Code} {e.Nom}"))}).")
                                  , champRetraits);
                if (d.Retraits.Any(r => r.Id == existant.Id)) return (null, $"Le dirigeant {existant.Code} est retiré deux fois.", champRetraits);
                d.Retraits.Add(existant);
            }
        }
        return (d, null, null);
    }

    /// <summary>Les dirigeants de la procedure (ListeDirigeantsPC : civilite renseignee, ProcedureCollective.cs:1035), par ordre, avec leur code
    /// de la liste (PDIR, puis DIR + ordre : DirigeantPC.CboSynonyme, :397).</summary>
    internal static async Task<List<DirigeantRetire>> DirigeantsDeLaProcedureAsync(GesteEnCours geste, string porteur, int idPorteur, CancellationToken ct)
    {
        var liste = new List<DirigeantRetire>();
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PC", ct)).Contains("DRGPC_ID_" + porteur)) return liste;
        await using var r = await geste.LireAsync($"""
            SELECT DRGPC_ID_DRGPC, ISNULL(DRGPC_NUM_ORDRE, 0) AS Ordre, ISNULL(DRGPC_CIVILITE, '') AS Civilite, ISNULL(DRGPC_PATRONYME, '') AS Patronyme,
                   ISNULL(DRGPC_PRENOMS, '') AS Prenoms, ISNULL(DRGPC_DENOMINATION, '') AS Denomination
            FROM v2.DIRIGEANT_PC WHERE DRGPC_ID_{porteur} = @p AND ISNULL(DRGPC_CIVILITE, '') <> '' ORDER BY DRGPC_NUM_ORDRE, DRGPC_ID_DRGPC
            """, ct, new SqlParameter("@p", idPorteur));
        while (await r.ReadAsync(ct))
        {
            var ordre = Convert.ToInt32(r["Ordre"], CultureInfo.InvariantCulture);
            var pm = FormeLigne.Texte(r, "Civilite").Trim() is "PM" or "ND";
            var nom = pm ? FormeLigne.Texte(r, "Denomination").Trim() : $"{FormeLigne.Texte(r, "Patronyme").Trim()} {FormeLigne.Texte(r, "Prenoms").Trim()}".Trim();
            liste.Add(new DirigeantRetire(Convert.ToInt32(r["DRGPC_ID_DRGPC"], CultureInfo.InvariantCulture), ordre == 1 ? "PDIR" : "DIR" + ordre, nom));
        }
        return liste;
    }

    /// <summary>Une ligne de dirigeant lue et controlee ; le refus sinon.</summary>
    private static async Task<(DirigeantSaisi? Dirigeant, string? Refus)> DirigeantAsync(GesteEnCours geste, string ligne, CancellationToken ct)
    {
        var morceaux = ligne.Split(';', StringSplitOptions.TrimEntries).ToList();
        var tete = morceaux.TakeWhile(m => !m.Contains('=', StringComparison.Ordinal)).ToList();
        var cles = new Dictionary<string, string>(StringComparer.Ordinal);
        string Illisible() => $"La ligne « {ligne} » est illisible : un dirigeant par ligne, « FONCTION ; CIVILITÉ ; NOM ; PRÉNOMS » (une personne morale : " +
                              "« FONCTION ; PM ; DÉNOMINATION ; SIGLE »), puis ses autres renseignements en « clé=valeur » (naissance, lieu, département, " +
                              "arrondissement, pays, nationalité, usage, adresse, téléphone, courriel, précision, représentant).";
        if (tete.Count is < 3 or > 4) return (null, Illisible());
        foreach (var m in morceaux.Skip(tete.Count))
        {
            if (m.Length == 0) continue;
            var egal = m.IndexOf('=', StringComparison.Ordinal);
            var cle = SansAccent(m[..Math.Max(egal, 0)].Trim()).ToLowerInvariant();
            if (egal < 1 || !ClesDirigeant.Contains(cle)) return (null, Illisible());
            if (!cles.TryAdd(cle, m[(egal + 1)..].Trim())) return (null, $"« {cle} » est saisi deux fois sur la ligne « {ligne} ».");
        }
        string? Cle(string c) => cles.TryGetValue(c, out var v) && v.Length > 0 ? v : null;
        var fonction = tete[0].ToUpperInvariant();
        var civilite = tete[1].ToUpperInvariant();
        var nom = tete[2];
        var suite = tete.Count == 4 && tete[3].Length > 0 ? tete[3] : null;

        // La fonction et la civilite : des valeurs de leur table (les listes de OPE_DIRIGEANTS_PC).
        if (fonction.Length == 0 || await ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("FONCTION_DIRIGEANT"), fonction, ct))
            return (null, $"« {tete[0]} » n'est pas une fonction de dirigeant de la base du greffe (FONCTION_DIRIGEANT) : « {ligne} ».");
        if (civilite.Length == 0 || await ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("CIVILITE"), civilite, ct))
            return (null, $"« {tete[1]} » n'est pas une civilité de la base du greffe (CIVILITE : MR, MME, MLLE, PM…) : « {ligne} ».");
        var pm = civilite is "PM" or "ND";
        if (nom.Length == 0)
            return (null, pm ? $"La dénomination du dirigeant personne morale manque : « {ligne} »." : $"Le nom du dirigeant manque : « {ligne} ».");
        if (pm && new[] { "naissance", "lieu", "departement", "arrondissement", "pays", "nationalite", "usage" }.FirstOrDefault(c => Cle(c) is not null) is { } cachee)
            return (null, $"Un dirigeant personne morale n'a pas de « {cachee} » (RIG v2 ne le saisit que pour une personne physique) : « {ligne} ».");
        if (!pm && Cle("representant") is not null)
            return (null, $"Un dirigeant personne physique n'a pas de « représentant » (RIG v2 ne le saisit que pour une personne morale) : « {ligne} ».");
        // La fonction en clair : DRGPC_FONCTION_CLAIR est un varchar(128) (RIG v2 tronque, TronquageAuto) ; la V3 le dit au lieu de couper.
        if (Cle("precision") is { Length: > 128 } precisionLongue)
            return (null, $"La précision de la fonction a {precisionLongue.Length} caractères, 128 au plus : « {ligne} ».");

        // La naissance (VerifierDateNaissance, VerifierDepartementNaissance, VerifierArrondissementNaissance).
        DateTime? naissance = null;
        if (Cle("naissance") is { } textNaissance)
        {
            if ((DateTime.TryParseExact(textNaissance, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue) ? lue : Date(textNaissance))
                    is not { } n)
                return (null, $"La date de naissance « {textNaissance} » est illisible (jj/mm/aaaa) : « {ligne} ».");
            if (n.Date > geste.Maintenant.Date) return (null, "La date de naissance ne peut pas être supérieure à la date du jour.");
            naissance = n.Date;
        }
        var lieu = Cle("lieu")?.ToUpperInvariant();
        var departement = Cle("departement");
        var pays = Cle("pays")?.ToUpperInvariant();
        if (departement is not null)
        {
            if (pays is not null && pays != "FRA")
                return (null, $"Un département de naissance fait naître en France : RIG v2 passe le pays à FRA (pays saisi : {pays}) : « {ligne} ».");
            pays = "FRA";
        }
        else if (lieu is not null && pays is null && await DepartementsCommuneAsync(geste, lieu, ct) is { } departements)
        {
            // TextLieuNaissance_ChangementValeur : la commune trouvee fait naitre en France ; son departement s'il est unique.
            if (departements.Count == 1) (departement, pays) = (departements[0], "FRA");
            else if (departements.Count > 1)
                return (null, $"La commune « {lieu} » existe dans plusieurs départements ({string.Join(", ", departements)}) : saisissez « département= » : « {ligne} ».");
        }
        if (pays is not null && await ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("PAYS"), pays, ct))
            return (null, $"« {pays} » n'est pas un pays de la base du greffe (PAYS) : « {ligne} ».");
        if (pays == "FRA" && !pm)
        {
            if (departement is null) return (null, "Le département de naissance est obligatoire pour les personnes nées en France.");
            if (departement is "97" or "98") return (null, departement + " n'est pas un n° de département valide, compléter le n° avec un 3ème chiffre.");
            if (lieu is not null && await DepartementsCommuneAsync(geste, lieu, ct) is { } communes && !communes.Contains(departement))
                return (null, "Lieu de naissance et département incompatibles.");
        }
        var arrondissement = Cle("arrondissement");
        if (arrondissement is not null)
        {
            var maxi = lieu switch { "PARIS" => 20, "LYON" => 9, "MARSEILLE" => 16, _ => 0 };
            if (maxi == 0) return (null, $"Seules Paris, Lyon et Marseille ont des arrondissements (lieu de naissance : {lieu ?? "vide"}) : « {ligne} ».");
            if (!int.TryParse(arrondissement, NumberStyles.Integer, CultureInfo.InvariantCulture, out var a)) return (null, "L'arrondissement doit être un nombre.");
            if (a < 1 || a > maxi) return (null, $"Arrondissement incohérent pour la ville de {lieu} (attendu entre 1 et {maxi}).");
        }
        var nationalite = Cle("nationalite")?.ToUpperInvariant();
        if (nationalite is not null && await ValeurInconnueAsync(geste, ListeDeCodes.Referentiel("NATIONALITE"), nationalite, ct))
            return (null, $"« {nationalite} » n'est pas une nationalité de la base du greffe (NATIONALITE) : « {ligne} ».");

        // L'adresse « voie, code postal commune ».
        AdresseSaisie? adresse = null;
        if (Cle("adresse") is { } textAdresse)
        {
            var virgule = textAdresse.LastIndexOf(',');
            var ville = virgule < 0 ? "" : textAdresse[(virgule + 1)..].Trim();
            var cp = new string([.. ville.TakeWhile(char.IsDigit)]);
            if (virgule < 1 || cp.Length != 5 || ville[cp.Length..].Trim().Length == 0)
                return (null, $"L'adresse « {textAdresse} » est illisible : « voie, code postal commune » (« 12 rue de la Paix, 38000 GRENOBLE »).");
            adresse = new AdresseSaisie(textAdresse[..virgule].Trim(), cp, ville[cp.Length..].Trim().ToUpperInvariant());
        }
        if (Cle("courriel") is { } mail && (!mail.Contains('@', StringComparison.Ordinal) || mail.Contains(' ', StringComparison.Ordinal)))
            return (null, $"Le courriel « {mail} » est illisible : « {ligne} ».");

        // GestionNom (:213-219) : un MR ou une MLLE sans nom d'usage prend son patronyme.
        var usage = Cle("usage");
        if (!pm && usage is null && civilite is "MR" or "MLLE") usage = nom;
        return (new DirigeantSaisi(fonction, civilite, pm ? null : nom, pm ? null : suite, pm ? null : usage, pm ? nom : null, pm ? suite : null,
            naissance, lieu, departement, arrondissement, pays, nationalite, adresse, Cle("telephone"), Cle("courriel"), Cle("precision"),
            pm ? Cle("representant") : null), null);
    }

    /// <summary>La valeur <paramref name="valeur"/> manque-t-elle a la table de reference <paramref name="table"/> ? Une base sans la table (un banc
    /// qui ne la porte pas) ne refuse rien.</summary>
    internal static async Task<bool> ValeurInconnueAsync(GesteEnCours geste, ListeDeCodes liste, string valeur, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, liste.Table, ct)).Contains(liste.Code)) return false;
        return await RelancesRsurv.Scalaire(geste, $"SELECT COUNT(*) FROM {liste.Table} WHERE {liste.Code} = @v", ct, new SqlParameter("@v", valeur)) is not int n || n == 0;
    }

    /// <summary>Les departements des communes de nom <paramref name="lieu"/> (COMMUNE, Departement) ; null si la base n'a pas COMMUNE.</summary>
    internal static async Task<List<string>?> DepartementsCommuneAsync(GesteEnCours geste, string lieu, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "ref.Commune", ct);
        if (!colonnes.Contains("Departement") || !colonnes.Contains("Nom")) return null;
        var liste = new List<string>();
        await using var r = await geste.LireAsync("""
            SELECT DISTINCT RTRIM(Departement) FROM ref.Commune
            WHERE UPPER(Nom) = @l AND ISNULL(Departement, '') <> '' ORDER BY 1
            """, ct, new SqlParameter("@l", lieu));
        while (await r.ReadAsync(ct)) liste.Add(r.GetString(0));
        return liste;
    }

    private static string SansAccent(string texte) =>
        new([.. texte.Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);

    /// <summary>
    /// ECRIT les dirigeants du depot comme ProcedureCollective.Sauve (:3077-3086) et DirigeantPC.Sauve (:372-389) : les dirigeants retires sont
    /// supprimes (DoDelete) ; les autres, puis les ajoutes, renumerotes de 1 a n dans leur ordre ; chaque ajoute : sa fonction, sa civilite, son
    /// nom (ou sa denomination et son sigle), sa naissance, son adresse (rcs.Adresse = ADRESSE_BASE, reprise si elle existe :
    /// ImportFichierCreances.AdresseAsync), son telephone et son courriel, etat info « 1 » (:228), numero source neuf, consentement a la
    /// transmission electronique decoche. Rend les traces.
    /// </summary>
    internal static async Task<List<TraceGeste>> EcrireDirigeantsAsync(GesteEnCours geste, string porteur, int idPorteur, string numero, DirigeantsDuDepot d,
        CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PC", ct);
        foreach (var r in d.Retraits)
        {
            await geste.EcrireAsync("DELETE FROM v2.DIRIGEANT_PC WHERE DRGPC_ID_DRGPC = @id", ct, new SqlParameter("@id", r.Id));
            traces.Add(new TraceGeste("affaire", $"le dirigeant {r.Code} {r.Nom} de {numero}", r.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                new { r.Code, r.Nom }, null));
        }
        var ordre = 0;
        foreach (var e in await DirigeantsDeLaProcedureAsync(geste, porteur, idPorteur, ct))
            await geste.EcrireAsync("UPDATE v2.DIRIGEANT_PC SET DRGPC_NUM_ORDRE = @o WHERE DRGPC_ID_DRGPC = @id", ct,
                new SqlParameter("@o", (short)++ordre), new SqlParameter("@id", e.Id));
        foreach (var a in d.Ajouts)
        {
            int? idAdresse = a.Adresse is { } adr ? await ImportFichierCreances.AdresseAsync(geste, adr.Voie, adr.CodePostal, adr.Localite, "FRA", "", ct) : null;
            var ligne = new Dictionary<string, object?>
            {
                ["DRGPC_ID_" + porteur] = idPorteur, ["DRGPC_NUM_ORDRE"] = (short)++ordre, ["DRGPC_FONCTION_DIRIGEANT"] = a.Fonction, ["DRGPC_CIVILITE"] = a.Civilite,
                ["DRGPC_PATRONYME"] = a.Patronyme, ["DRGPC_PRENOMS"] = a.Prenoms, ["DRGPC_NOM_USAGE"] = a.NomUsage, ["DRGPC_DENOMINATION"] = a.Denomination,
                ["DRGPC_SIGLE"] = a.Sigle, ["DRGPC_DATE_NAISSANCE"] = a.Naissance, ["DRGPC_LIEU_NAISSANCE"] = a.Lieu, ["DRGPC_DEPARTEMENT_NAISS"] = a.Departement,
                ["DRGPC_ARROND_NAISSANCE"] = a.Arrondissement, ["DRGPC_PAYS"] = a.Pays, ["DRGPC_NATIONALITE"] = a.Nationalite, ["DRGPC_ID_ADRBS"] = idAdresse,
                ["DRGPC_TELEPHONE"] = a.Telephone, ["DRGPC_ADRESSE_MAIL"] = a.Mail, ["DRGPC_FONCTION_CLAIR"] = a.Precision, ["DRGPC_TEXTE_REPPM"] = a.Representant, ["DRGPC_CONSENT_TRANSMISS_ELECT"] = false, ["DRGPC_ETAT_INFO"] = "1",
                ["DRGPC_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            };
            var id = await CreationPcV2.InsererPresentesAsync(geste, "v2.DIRIGEANT_PC", "DRGPC_ID_DRGPC", colonnes, ligne, ct);
            traces.Add(new TraceGeste("affaire", $"le dirigeant {a.Fonction} {a.Nom} de {numero}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { a.Fonction, a.Civilite, Nom = a.Nom, Ordre = ordre, Naissance = a.Naissance?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), a.Lieu,
                      a.Departement, a.Pays, a.Nationalite, Adresse = idAdresse }));
        }
        return traces;
    }

    /// <summary>Les changements de dirigeants, en mots, pour le message du geste.</summary>
    internal static string MessageDirigeants(DirigeantsDuDepot d)
        => string.Join(" ; ", new[]
        {
            d.Ajouts.Count == 0 ? null : $"dirigeant{(d.Ajouts.Count > 1 ? "s" : "")} ajouté{(d.Ajouts.Count > 1 ? "s" : "")} : " +
                                        string.Join(", ", d.Ajouts.Select(a => $"{a.Fonction} {a.Nom}")),
            d.Retraits.Count == 0 ? null : $"dirigeant{(d.Retraits.Count > 1 ? "s" : "")} retiré{(d.Retraits.Count > 1 ? "s" : "")} : " +
                                          string.Join(", ", d.Retraits.Select(r => $"{r.Code} {r.Nom}")),
        }.Where(m => m is not null));

    // ------------------------------------------------------------ LA LISTE DES SAISIES

    /// <summary>
    /// Les saisies de depot des codes processus <paramref name="codes"/> : les demandes, la plus recente d'abord, avec leur PC
    /// (DOSSIER_DEMANDE 2P) ou leur prevention (2R). Ecartees : supprimees (X) et terminees (T, le chemin d'echec d'une facture
    /// sans depot, OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:421-427). <paramref name="filles"/> : les seules demandes portees par une PC
    /// ou une prevention (les dossiers du lot de DEPPCM, pas la demande du lot elle-meme).
    /// </summary>
    internal static string Requete(string codes, bool filles) => $"""
        SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_CODE_PROSS, d.DMND_ETAT_DEMANDE,
               CONVERT(bit, ISNULL(d.DMND_EN_COURS, 0)) AS EnCours, d.DMND_NOM, d.DMND_NUM_INDICATIF, o.DSSDM_CODE_SEQUENCEUR AS Sequenceur,
               COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        OUTER APPLY (SELECT TOP (1) dd.DSSDM_CODE_SEQUENCEUR FROM v2.DOSSIER_DEMANDE AS dd
                     WHERE dd.DSSDM_ID_DMND = d.DMND_ID_DMND AND dd.DSSDM_CODE_SEQUENCEUR IN ('2P', '2R') ORDER BY dd.DSSDM_ID_DSSDM) AS o
        WHERE d.DMND_CODE_PROSS IN ({codes}) AND d.DMND_ETAT_DEMANDE NOT IN ('X', 'T'){(filles ? " AND o.DSSDM_CODE_SEQUENCEUR IS NOT NULL" : "")}
        ORDER BY d.DMND_ID_DMND DESC
        """;
}
