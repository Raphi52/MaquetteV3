using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA MENTION D'OFFICE AU RCS ET L'ENVOI BANQUE DE FRANCE D'UN EVENEMENT SURVENU DE PC, COMME RIG v2 (lot 8 du plan-0b5d53ce, 03/12/2026) :
/// ce que l'etape « Evenement » de RIG v2 fait a l'enregistrement d'un evenement de PC NEUF -- la « Création » d'une PC (PROC_NPC) et le
/// dépôt d'un evenement (PROC_DEP) le partagent. Les depots PC en masse (PROC_DEPPCM) ne le font PAS dans RIG v2 : la recopie du texte
/// narratif y est en commentaire (OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:284-286).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - LE TEXTE NARRATIF (ValoriserTexteMOF, OPE_EVENEMENT.cs:2530-2532 = EvenementProcedure.TexteMOF, RigMetier\JUDICIAIRE\
///     EvenementProcedure.cs:4007-4084) : le masque narratif du code (celui du code « …PP » quand le code finit par « NI » et que le « …PP »
///     existe, :4016-4027), chaque balise &lt;…&gt; remplacee par sa valeur (GetValeurTagMOF, :4092-4624) ; une balise sans valeur est retiree
///     et nommee en tete : « VEUILLEZ COMPLETER LES INFORMATIONS SUIVANTES ET REVALORISER : a et b » (:4044-4052, :4076-4080) ; les sauts de
///     ligne doubles fondus (:4073). Il est pose sur l'evenement (EVNPR_TEXTE_NARRATIF) pour tout code qui a un masque, mention ou non.
///   - L'AGENT LE CORRIGE (ultTBTexteMOF_BDF lie a EVNPR_TEXTE_NARRATIF, :255) : le champ <see cref="ChampTexte"/> remplace le texte calcule.
///   - LES CONTROLES (DoVerifier, OPE_EVENEMENT.cs:1800-1820) : un texte qui contient « VEUILLEZ COMPLETER » ou « * » est refuse ; une PC sans
///     date d'ouverture, de sauvegarde, de retablissement professionnel ni de traitement de sortie de crise est refusee quand l'evenement doit
///     faire une mention, un envoi BDF ou une notification (messages de RIG v2 au mot pres), le champ du texte en rouge.
///   - QUAND (RefreshAffichageMOF_BDF, :2185-2420) : type de mention C, CR ou R -- envoi BDF ; mention d'office si la PC a un dossier RCS
///     (ou un autre debiteur qui en a un), sauf PC NON DIFFUSABLE (PRCLL_NON_DIFFUSABLE, ProcedureCollective.DiffusableInitiale :105-115) ou
///     dossier radie sans autre debiteur vivant quand le reglage MOF_SI_RADIE n'est pas « 1 » ; type S : envoi BDF et, a la place de la
///     mention, l'edition « PRCS_MSUP » de suppression des mentions (:1753-1777) ; tout autre type : ni mention ni BDF.
///   - CE QUI S'ECRIT (ValidationSauver, :1871-1955), si la PC a un numero et le texte n'est pas vide :
///     la MENTION (EvenementProcedure.CreateEdiMOF, :4881-4920) : une ligne EDI_MOF par dossier RCS (celui de la PC s'il n'est pas radie ou
///     si MOF_SI_RADIE = « 1 », puis ceux des autres debiteurs, DEBITEUR_AUTRE) -- n° de PC, n° de gestion, evenement, code, date d'effet =
///     date de l'evenement, type de mention (C pour un R sur dossier deja radie), texte, XML non genere ; date du jugement et duree pour une
///     mention avec duree (hors R) ;
///     l'ENVOI BDF (CreateEdiBDF, :4984-5216) : PC NON extérieure, code BDF du code (CODE_JGT_BDF ni vide ni « 000 ») -- une ligne EDI_BDF
///     pour le dossier RCS (sinon le non-inscrit) et une par autre debiteur : n° de PC, date d'effet, code BDF, narratif = texte +
///     « Dénomination de l'entreprise : … » (inscrit PM, sinon PP : civilite, nom d'usage, « né(e) » patronyme, prenoms ; non-inscrit : sa
///     denomination ou son nom), date de cessation, n° de gestion, type d'entite (M, P ou F), SIREN (entreprise, sinon dossier, sinon
///     non-inscrit, sinon le n° RM de 9 caracteres), code evenement, action « C » (C, M, S) / « C » (CR, R) / M.
///
/// NON REPRIS (nommes ; le message de l'ecrivain le dit) : les balises que la V3 ne calcule pas encore (<see cref="NonCalculees"/> : RIG v2
/// les remplit depuis l'entreprise, l'adresse, l'activite, les PC jointes) -- elles sont retirees et nommees en tete, comme une balise sans
/// valeur, et l'agent complete le texte ; la notification des greffes exterieurs (NotifEtbExterieur, RefreshAffichageNotifPC :2429-2528) ;
/// le courriel a la hotline des erreurs de parametrage (_listeErreurParam : RIG v2 l'envoie directement, Outils.SendMailJudHL).
/// Ces trois manques vont au LOT 25 du plan-0b5d53ce (decision du chef du 03/12/2026, msg-82ce9425 et msg-707bfd8e : « mention d'office
/// et envoi BDF → lot 25 ») ; le lot 8 ne les fait pas.
/// </summary>
internal static partial class MentionsOfficeV2
{
    /// <summary>Le champ du texte de la mention (ultTBTexteMOF_BDF), dans l'etape de l'evenement de chaque ecran.</summary>
    internal const string ChampTexte = "Texte de la mention d'office";

    /// <summary>EvenementProcedure.cs:4046, au mot pres.</summary>
    internal const string Completer = "VEUILLEZ COMPLETER LES INFORMATIONS SUIVANTES ET REVALORISER : ";

    private const string Manque = "INFOASAISIR_";

    /// <summary>Le reglage « mention d'office sur dossier radie » (OPE_EVENEMENT.cs:359-366 ; « 1 » sur RIG_DEV, lu le 03/12/2026).</summary>
    internal const string ReglageRadie = "MOF_SI_RADIE";

    /// <summary>Le parametre d'edition de la suppression des mentions (type S, OPE_EVENEMENT.cs:1758-1763).</summary>
    internal const string ParametreSuppression = "PRCS_MSUP";

    /// <summary>Les balises de GetValeurTagMOF que la V3 ne calcule pas encore (non repris, voir l'en-tete).</summary>
    internal static readonly IReadOnlySet<string> NonCalculees = new HashSet<string>(StringComparer.Ordinal)
    {
        "<REGIMEPC>", "<NOMPCJOINTE>", "<LIENPCJOINTE>", "<RM>", "<RCS>", "<DEVCATJUR>", "<DIRIGEANTPC>", "<ADRESSEPC>", "<ADRESSELIGNEPC>",
        "<ACTIVITEPC>", "<NOMGREFFE>", "<NOMDEBETENDU>", "<NOMDEBETENDUAVECTYPEJONC>", "<PATRIMOINEEI>", "<,PATRIMOINEEI,>",
    };

    /// <summary>Un mandataire de la PC, mis en forme (MandatairePC.MandataireToStringForMOF, MandatairePC.cs:631-653), sa mission (developpe).</summary>
    internal sealed record OrganeMof(string Fonction, string Texte, string? Mission);

    /// <summary>Un juge de la PC, mis en forme (Juge.JugeToStringForMOF, Juge.cs:590-610).</summary>
    internal sealed record JugeMof(string Fonction, string Texte);

    /// <summary>Ce que le texte et les ecritures lisent de la PC.</summary>
    internal sealed record PcMof(string Numero, string Nom, bool Exterieure, string Tribunal, int? IdDossier, int? IdNonInscrit, int? IdEntreprise,
        DateTime? Cessation, DateTime? Solution, DateTime? Cloture, string CodeSolution, bool NonDiffusable, bool Ouverte, string NomDebiteurPrincipal,
        bool AutresDebiteurs, string NumeroGestion, string NumeroRm, IReadOnlyList<OrganeMof> Organes, IReadOnlyList<JugeMof> Juges, DateTime? FinPo);

    /// <summary>Le code tel que la mention le lit : le code de l'evenement (son developpe) et le code « PP » utilise (masque, type, BDF).</summary>
    internal sealed record CodeMof(string Code, string Developpe, string CodeUtilise, string TypeMention, string Masque, string? CodeBdf, bool AvecDuree,
        string? Duree);

    /// <summary>Ce que l'evenement fera : son texte, la mention (EDI_MOF ou l'edition PRCS_MSUP) et l'envoi BDF.</summary>
    internal sealed record Prevue(CodeMof Code, string Texte, bool Mention, bool Bdf, EditionsV2.ParametreEdition? Suppression, string? SansMention);

    /// <summary>Ce qui a ete ecrit : les lignes EDI_MOF (n° de gestion), EDI_BDF, l'edition de suppression, et le texte pose.</summary>
    internal sealed record Ecrite(IReadOnlyList<(int Id, string Gestion)> Mentions, IReadOnlyList<int> Bdf, int? Suppression, string Texte)
    {
        /// <summary>Ce que le message de l'ecrivain en dit (vide : rien).</summary>
        public string Message()
        {
            var morceaux = new List<string>();
            if (Mentions.Count > 0) morceaux.Add($"mention d'office au RCS posée sur {string.Join(", ", Mentions.Select(m => m.Gestion))}");
            if (Suppression is not null) morceaux.Add("document de suppression des mentions dans la file des éditions");
            if (Bdf.Count > 0) morceaux.Add($"envoi Banque de France posé ({Bdf.Count} ligne{(Bdf.Count > 1 ? "s" : "")})");
            return string.Join(" ; ", morceaux);
        }
    }

    // ------------------------------------------------------------ LA PC

    /// <summary>La PC <paramref name="idPc"/> telle que la mention la lit (la base du greffe : ses organes en mission, ses juges, son tribunal) ;
    /// avec les <paramref name="changements"/> d'organes que le depot saisit (la grille des organes precede l'evenement dans RIG v2 : le texte
    /// lit la PC telle que l'agent l'a modifiee).</summary>
    internal static async Task<PcMof?> PcAsync(GesteEnCours geste, int idPc, CancellationToken ct, DepotsPcV2.OrganesDuDepot? changements = null)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct);
        string C(string nom) => colonnes.Contains(nom) ? $"p.{nom}" : $"NULL AS {nom}";
        string numero, nom, codeSolution, nomPrincipal, rm, juridiction;
        bool exterieure, nonDiffusable, ouverte;
        int? dossier, nonInscrit, entreprise;
        DateTime? cessation, solution, cloture;
        await using (var r = await geste.LireAsync($"""
            SELECT {C("PRCLL_NUM_PC")}, {C("PRCLL_NOM_AFFAIRE")}, {C("PRCLL_EXTERIEUR")}, {C("PRCLL_JURIDICTION_EXTERIEURE")}, {C("PRCLL_ID_DSRCS")},
                   {C("PRCLL_ID_NINSC")}, {C("PRCLL_ID_RPRTR")}, {C("PRCLL_DATE_CESS_PAIEMENT")}, {C("PRCLL_DATE_SOLUTION")}, {C("PRCLL_DATE_CLOTURE")},
                   {C("PRCLL_CODE_SOLUTION")}, {C("PRCLL_NON_DIFFUSABLE")}, {C("PRCLL_NOM_DEBITEUR_PRINCIPAL")}, {C("PRCLL_NUM_RM")},
                   {C("PRCLL_DATE_OUVERTURE")}, {C("PRCLL_DATE_SAUVEGARDE")}, {C("PRCLL_DATE_RETABL_PROF")}, {C("PRCLL_DATE_TRAITEMENT_SORTIE_CRISE")}
            FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL = @pc
            """, ct, new SqlParameter("@pc", idPc)))
        {
            if (!await r.ReadAsync(ct)) return null;
            static int? Id(SqlDataReader r, string c) => r[c] is int i ? i : null;
            (numero, nom, juridiction) = (FormeLigne.Texte(r, "PRCLL_NUM_PC").Trim(), FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE").Trim(),
                FormeLigne.Texte(r, "PRCLL_JURIDICTION_EXTERIEURE").Trim());
            exterieure = r["PRCLL_EXTERIEUR"] is true;
            (dossier, nonInscrit, entreprise) = (Id(r, "PRCLL_ID_DSRCS"), Id(r, "PRCLL_ID_NINSC"), Id(r, "PRCLL_ID_RPRTR"));
            (cessation, solution, cloture) = (FormeLigne.DateDe(r, "PRCLL_DATE_CESS_PAIEMENT"), FormeLigne.DateDe(r, "PRCLL_DATE_SOLUTION"),
                FormeLigne.DateDe(r, "PRCLL_DATE_CLOTURE"));
            codeSolution = FormeLigne.Texte(r, "PRCLL_CODE_SOLUTION").Trim();
            nonDiffusable = r["PRCLL_NON_DIFFUSABLE"] is true;
            nomPrincipal = FormeLigne.Texte(r, "PRCLL_NOM_DEBITEUR_PRINCIPAL").Trim();
            rm = FormeLigne.Texte(r, "PRCLL_NUM_RM").Trim();
            ouverte = new[] { "PRCLL_DATE_OUVERTURE", "PRCLL_DATE_SAUVEGARDE", "PRCLL_DATE_RETABL_PROF", "PRCLL_DATE_TRAITEMENT_SORTIE_CRISE" }
                .Any(c => FormeLigne.DateDe(r, c) is not null);
        }

        // Les organes en mission (ListeMandatairesPC_PCFiltre(f, false), ProcedureCollective.cs:2499-2514), par date de debut puis ordre
        // (ListMandatairePCForMOF, EvenementProcedure.cs:4700-4704) ; les juges en mission (ListeJuges_PCFiltre, :2227-2230), par ordre.
        var gerer = await EditionsV2.ColonnesAsync(geste, "v2.GERER_PC", ct);
        var organes = new List<(string Fonction, int Id, string? Mission)>();
        if (gerer.Contains("GRRPC_ID_PRCLL"))
        {
            var debut = gerer.Contains("GRRPC_DATE_DEBUT") ? "g.GRRPC_DATE_DEBUT" : "NULL";
            var mission = gerer.Contains("GRRPC_CODE_MISSION") ? "g.GRRPC_CODE_MISSION" : "NULL";
            await using var r = await geste.LireAsync($"""
                SELECT g.GRRPC_FONCTION_PC, g.GRRPC_ID_MNDPC, {mission} AS Mission FROM v2.GERER_PC AS g
                WHERE g.GRRPC_ID_PRCLL = @pc AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0 ORDER BY {debut}, g.GRRPC_NUM_ORDRE, g.GRRPC_ID_GRRPC
                """, ct, new SqlParameter("@pc", idPc));
            while (await r.ReadAsync(ct))
                organes.Add((FormeLigne.Texte(r, "GRRPC_FONCTION_PC").Trim(), Convert.ToInt32(r["GRRPC_ID_MNDPC"], CultureInfo.InvariantCulture),
                    FormeLigne.Texte(r, "Mission").Trim() is { Length: > 0 } m ? m : null));
        }
        var juges = new List<(string Fonction, int Id)>();
        if ((await EditionsV2.ColonnesAsync(geste, "v2.ETRE_JUGE_COMM", ct)).Contains("ETJCM_ID_PRCLL"))
            await using (var r = await geste.LireAsync("""
                SELECT ETJCM_FONCTION_PC, ETJCM_ID_JUG FROM v2.ETRE_JUGE_COMM
                WHERE ETJCM_ID_PRCLL = @pc AND ISNULL(ETJCM_FIN_MISSION, 0) = 0 ORDER BY ETJCM_NUM_ORDRE, ETJCM_ID_ETJCM
                """, ct, new SqlParameter("@pc", idPc)))
                while (await r.ReadAsync(ct))
                    juges.Add((FormeLigne.Texte(r, "ETJCM_FONCTION_PC").Trim(), Convert.ToInt32(r["ETJCM_ID_JUG"], CultureInfo.InvariantCulture)));

        if (changements is not null)
        {
            organes.RemoveAll(o => changements.Fins.Any(f => !f.Organe.Juge && f.Organe.Fonction == o.Fonction && f.Organe.Id == o.Id));
            organes.AddRange(changements.Ajouts.Where(a => !a.Juge).Select(a => (a.Fonction, a.Id, a.Mission)));
            juges.RemoveAll(j => changements.Fins.Any(f => f.Organe.Juge && f.Organe.Fonction == j.Fonction && f.Organe.Id == j.Id));
            juges.AddRange(changements.Ajouts.Where(a => a.Juge).Select(a => (a.Fonction, a.Id)));
        }
        var autres = (await EditionsV2.ColonnesAsync(geste, "v2.DEBITEUR_AUTRE", ct)).Contains("DBTAT_ID_PRCLL")
                     && await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.DEBITEUR_AUTRE WHERE DBTAT_ID_PRCLL = @pc", ct,
                         new SqlParameter("@pc", idPc)) is int n && n > 0;
        return new PcMof(numero, nom, exterieure, await TribunalAsync(geste, exterieure, juridiction, ct), dossier, nonInscrit, entreprise, cessation,
            solution, cloture, codeSolution, nonDiffusable, ouverte, nomPrincipal, autres, await NumeroGestionAsync(geste, dossier, ct), rm,
            await OrganesAsync(geste, organes, ct), await JugesAsync(geste, juges, ct), FinPo: null);
    }

    /// <summary>Le n° de gestion du dossier RCS <paramref name="dossier"/> (rec.DossierRcs) ; vide sans dossier.</summary>
    internal static async Task<string> NumeroGestionAsync(GesteEnCours geste, int? dossier, CancellationToken ct)
    {
        if (dossier is not { } d) return "";
        await using var r = await geste.LireAsync("SELECT NumeroGestion FROM rec.DossierRcs WHERE Id = @d", ct, new SqlParameter("@d", d));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroGestion").Trim() : "";
    }

    /// <summary>&lt;NomTC&gt; (EvenementProcedure.cs:4359-4377) : une PC exterieure, le nom du tribunal de sa juridiction
    /// (JURIDICTION_EXTERIEURE.R_JURIDICTIO_NOM_TRIBUNAL) ; sinon le tribunal du greffe, RigGreffe.ParametresEdition.TypeEtNomTribunalMin
    /// (RigTools\TOOLS\RigGreffe.cs:1586) : TYPE_GREFFE.R_TYPEGREFFE_NOM_TRIBUNAL_MIN du CODE_GREFFE du greffe (INFO_GREFFE.CODE_GREFFE), une
    /// espace, PARAM_EDITIONS.PRMED_DE_NOM_MIN (« | » devenus « &lt;BR&gt; », :1541). Vide : la balise manque.</summary>
    internal static async Task<string> TribunalAsync(GesteEnCours geste, bool exterieure, string juridiction, CancellationToken ct)
    {
        if (exterieure)
        {
            if (juridiction.Length == 0 || !(await EditionsV2.ColonnesAsync(geste, "v2.JURIDICTION_EXTERIEURE", ct)).Contains("R_JURIDICTIO_NOM_TRIBUNAL")) return "";
            await using var j = await geste.LireAsync("SELECT TOP (1) R_JURIDICTIO_NOM_TRIBUNAL FROM v2.JURIDICTION_EXTERIEURE WHERE R_JURIDICTIO_VALEUR = @j", ct,
                new SqlParameter("@j", juridiction));
            return await j.ReadAsync(ct) ? FormeLigne.Texte(j, "R_JURIDICTIO_NOM_TRIBUNAL").Trim() : "";
        }
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.TYPE_GREFFE", ct)).Contains("R_TYPEGREFFE_NOM_TRIBUNAL_MIN")
            || (await EditionsV2.ColonnesAsync(geste, "v2.INFO_GREFFE", ct)).Count == 0 || (await EditionsV2.ColonnesAsync(geste, "v2.CODE_GREFFE", ct)).Count == 0)
            return "";
        var deNom = (await EditionsV2.ColonnesAsync(geste, "v2.PARAM_EDITIONS", ct)).Contains("PRMED_DE_NOM_MIN")
            ? "ISNULL((SELECT TOP (1) REPLACE(pe.PRMED_DE_NOM_MIN, '|', '<BR>') FROM v2.PARAM_EDITIONS AS pe), '')" : "''";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) ISNULL(tg.R_TYPEGREFFE_NOM_TRIBUNAL_MIN, '') + ' ' + {deNom}
            FROM v2.INFO_GREFFE AS ig
            JOIN v2.CODE_GREFFE AS cg ON cg.R_CODEGREFFE_VALEUR = ig.CODE_GREFFE
            JOIN v2.TYPE_GREFFE AS tg ON tg.R_TYPEGREFFE_VALEUR = cg.R_CODEGREFFE_TYPE_GREFFE
            """, ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : "";
    }

    /// <summary>Les mandataires (MANDATAIRE_PC) mis en forme pour la mention : civilite (developpe), nom, complement, adresse
    /// (AdresseBase.AdresseCompleteForBodacc) ; la mission (CODE_MISSION, developpe).</summary>
    internal static async Task<List<OrganeMof>> OrganesAsync(GesteEnCours geste, IEnumerable<(string Fonction, int Id, string? Mission)> organes, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.MANDATAIRE_PC", ct);
        string M(string nom) => colonnes.Contains(nom) ? $"m.{nom}" : $"NULL AS {nom}";
        var liste = new List<OrganeMof>();
        foreach (var (fonction, id, mission) in organes)
        {
            string civilite, nom, complement;
            int? adresse;
            await using (var r = await geste.LireAsync($"""
                SELECT {M("MNDPC_CIVILITE")}, {M("MNDPC_NOM")}, {M("MNDPC_COMPLEMENT_NOM")}, {M("MNDPC_ID_ADRBS")}
                FROM v2.MANDATAIRE_PC AS m WHERE m.MNDPC_ID_MNDPC = @m
                """, ct, new SqlParameter("@m", id)))
            {
                if (!await r.ReadAsync(ct)) continue;
                (civilite, nom, complement) = (FormeLigne.Texte(r, "MNDPC_CIVILITE").Trim(), FormeLigne.Texte(r, "MNDPC_NOM"), FormeLigne.Texte(r, "MNDPC_COMPLEMENT_NOM"));
                adresse = r["MNDPC_ID_ADRBS"] is int a ? a : null;
            }
            var tokens = new List<string>();
            if (await CiviliteAsync(geste, civilite, ct) is { Length: > 0 } c) tokens.Add(c);
            if (!string.IsNullOrWhiteSpace(nom)) tokens.Add(nom);
            if (!string.IsNullOrWhiteSpace(complement)) tokens.Add(complement);
            if (adresse is { } idA) tokens.Add(await AdresseAsync(geste, idA, ct));
            var texte = string.Join(" ", tokens.Select(t => t.Trim()));
            if (texte.Length > 0) liste.Add(new OrganeMof(fonction, texte, await MissionAsync(geste, mission, ct)));
        }
        return liste;
    }

    /// <summary>Les juges (JUGE) mis en forme pour la mention : civilite (developpe), nom, prenom.</summary>
    internal static async Task<List<JugeMof>> JugesAsync(GesteEnCours geste, IEnumerable<(string Fonction, int Id)> juges, CancellationToken ct)
    {
        var liste = new List<JugeMof>();
        foreach (var (fonction, id) in juges)
        {
            string civilite, nom, prenom;
            await using (var r = await geste.LireAsync("SELECT JUG_CIVILITE, JUG_NOM, JUG_PRENOM FROM v2.JUGE WHERE JUG_ID_JUG = @j", ct, new SqlParameter("@j", id)))
            {
                if (!await r.ReadAsync(ct)) continue;
                (civilite, nom, prenom) = (FormeLigne.Texte(r, "JUG_CIVILITE").Trim(), FormeLigne.Texte(r, "JUG_NOM"), FormeLigne.Texte(r, "JUG_PRENOM"));
            }
            var tokens = new List<string>();
            if (await CiviliteAsync(geste, civilite, ct) is { Length: > 0 } c) tokens.Add(c);
            if (!string.IsNullOrWhiteSpace(nom)) tokens.Add(nom);
            if (!string.IsNullOrWhiteSpace(prenom)) tokens.Add(prenom);
            if (tokens.Count > 0) liste.Add(new JugeMof(fonction, string.Join(" ", tokens.Select(t => t.Trim()))));
        }
        return liste;
    }

    private static async Task<string> CiviliteAsync(GesteEnCours geste, string civilite, CancellationToken ct)
    {
        if (civilite.Length == 0 || !(await EditionsV2.ColonnesAsync(geste, "v2.CIVILITE", ct)).Contains("R_CIVILITE_DEVELOPPE_EDIT")) return "";
        await using var r = await geste.LireAsync("SELECT R_CIVILITE_DEVELOPPE_EDIT FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = @c", ct, new SqlParameter("@c", civilite));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "R_CIVILITE_DEVELOPPE_EDIT").Trim() : "";
    }

    private static async Task<string?> MissionAsync(GesteEnCours geste, string? mission, CancellationToken ct)
    {
        if (mission is null || !(await EditionsV2.ColonnesAsync(geste, "v2.CODE_MISSION", ct)).Contains("R_CODEMISSIO_DEVELOPPE_EDIT")) return null;
        await using var r = await geste.LireAsync("SELECT R_CODEMISSIO_DEVELOPPE_EDIT FROM v2.CODE_MISSION WHERE R_CODEMISSIO_VALEUR = @m", ct,
            new SqlParameter("@m", mission));
        return await r.ReadAsync(ct) && FormeLigne.Texte(r, "R_CODEMISSIO_DEVELOPPE_EDIT").Trim() is { Length: > 0 } d ? d : null;
    }

    /// <summary>AdresseBase.AdresseCompleteForBodacc (RigMetier\ADRESSE\AdresseBase.cs) sur rec.Adresse : type special (Toque, Case, Boîte
    /// Greffe, Boîte Ordre) et sa valeur, pre-adresse, voie (numero, complement, type de voie developpe en minuscules, nom de voie a
    /// majuscules), suite et boite postale, code postal, commune (COMMUNE du code INSEE, sinon la localite), CEDEX, pays hors France.</summary>
    internal static async Task<string> AdresseAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        string T(SqlDataReader r, string c) => FormeLigne.Texte(r, c);
        string special, valeurSpecial, pre, numero, complement, typeVoie, nomVoie, suite, bp, cp, localite, cedex, pays, insee;
        await using (var r = await geste.LireAsync("""
            SELECT TypeSpecial, ValeurSpecial, PreAdresse, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, SuiteAdresse, BoitePostale, CodePostal,
                   Localite, Cedex, Pays, CodeInsee FROM rec.Adresse WHERE Id = @a
            """, ct, new SqlParameter("@a", id)))
        {
            if (!await r.ReadAsync(ct)) return "";
            (special, valeurSpecial, pre, numero, complement) = (T(r, "TypeSpecial"), T(r, "ValeurSpecial"), T(r, "PreAdresse"), T(r, "NumeroVoie"), T(r, "ComplementNumero"));
            (typeVoie, nomVoie, suite, bp, cp) = (T(r, "TypeVoie").Trim(), T(r, "NomVoie"), T(r, "SuiteAdresse"), T(r, "BoitePostale"), T(r, "CodePostal"));
            (localite, cedex, pays, insee) = (T(r, "Localite"), T(r, "Cedex"), T(r, "Pays").Trim(), T(r, "CodeInsee").Trim());
        }
        var developpeVoie = typeVoie.Length > 0 && (await EditionsV2.ColonnesAsync(geste, "v2.TYPE_VOIE", ct)).Contains("R_TYPEVOIE_DEVELOPPE_EDIT")
            ? await Valeur(geste, "SELECT R_TYPEVOIE_DEVELOPPE_EDIT FROM v2.TYPE_VOIE WHERE R_TYPEVOIE_VALEUR = @v", typeVoie, ct) : "";
        var commune = insee.Length > 0 && (await EditionsV2.ColonnesAsync(geste, "v2.COMMUNE", ct)).Contains("R_COMMUNE_COMMUNE_MIN")
            ? await Valeur(geste, "SELECT TOP (1) R_COMMUNE_COMMUNE_MIN FROM v2.COMMUNE WHERE R_COMMUNE_CODE_INSEE = @v", insee, ct) : "";
        var libellePays = pays.Length > 0 && pays != "FRA" && (await EditionsV2.ColonnesAsync(geste, "v2.PAYS", ct)).Contains("R_PAYS_LIBELLE_ECRAN")
            ? await Valeur(geste, "SELECT R_PAYS_LIBELLE_ECRAN FROM v2.PAYS WHERE R_PAYS_VALEUR = @v", pays, ct) : "";
        return AdresseBodacc(special, valeurSpecial, pre, numero, complement, developpeVoie, nomVoie, suite, bp, cp, commune, localite, cedex, libellePays);
    }

    private static async Task<string> Valeur(GesteEnCours geste, string sql, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture)!.Trim() : "";
    }

    /// <summary>La mise en forme d'AdresseCompleteForBodacc, ses valeurs lues.</summary>
    internal static string AdresseBodacc(string special, string valeurSpecial, string pre, string numero, string complement, string developpeVoie,
        string nomVoie, string suite, string bp, string cp, string commune, string localite, string cedex, string libellePays)
    {
        var tokens = new List<string>();
        var typeSpecial = special switch { "T" => "Toque", "C" => "Case", "B" => "Boîte Greffe", "O" => "Boîte Ordre", _ => null };
        var temp = "";
        if (typeSpecial is not null)
        {
            temp = typeSpecial;
            if (!string.IsNullOrWhiteSpace(valeurSpecial)) temp += " n° " + valeurSpecial.Trim().ToLowerInvariant();
        }
        if (!string.IsNullOrWhiteSpace(temp)) tokens.Add(temp);
        if (!string.IsNullOrWhiteSpace(pre)) tokens.Add(pre.ToLowerInvariant());
        temp = "";
        if (!string.IsNullOrWhiteSpace(numero)) temp += numero.Trim().ToLowerInvariant() + " ";
        if (!string.IsNullOrWhiteSpace(complement)) temp += complement.Trim().ToLowerInvariant() + " ";
        if (!string.IsNullOrWhiteSpace(developpeVoie)) temp += developpeVoie.Trim().ToLowerInvariant() + " ";
        if (!string.IsNullOrWhiteSpace(nomVoie)) temp += MajusculePremiereLettreMots(nomVoie, false);
        if (!string.IsNullOrWhiteSpace(temp)) tokens.Add(temp);
        temp = "";
        if (!string.IsNullOrWhiteSpace(suite)) temp += MajusculePremiereLettreMots(suite, false) + " ";
        if (!string.IsNullOrWhiteSpace(bp)) temp += "BP " + bp.Trim();
        if (!string.IsNullOrWhiteSpace(temp)) tokens.Add(temp);
        temp = "";
        if (!string.IsNullOrWhiteSpace(cp)) temp += cp.Trim() + " ";
        if (!string.IsNullOrWhiteSpace(commune)) temp += commune.Trim() + " ";
        else if (!string.IsNullOrWhiteSpace(localite)) temp += MajusculePremiereLettreMots(localite, false, true) + " ";
        if (!string.IsNullOrWhiteSpace(cedex)) temp += "CEDEX ";
        if (cedex != ".") temp += cedex.Trim();
        if (!string.IsNullOrWhiteSpace(temp)) tokens.Add(temp);
        if (!string.IsNullOrWhiteSpace(libellePays)) tokens.Add("- " + libellePays);
        return string.Join(" ", tokens.Select(t => t.Trim()));
    }

    private static readonly HashSet<string> Minuscules = ["en", "et", "sur", "de", "du", "des", "au", "aux", "le", "la", "les", "un", "une", "qui", "par", "née"];
    private static readonly HashSet<string> Majuscules = ["scp", "sarl", "sci", "rn", "zi", "za", "zac", "bp",
        "ii", "iii", "iv", "vi", "vii", "viii", "ix", "xi", "xii", "xiii", "xiv", "xv", "xvi", "xvii", "xviii", "xix", "xx", "xxi"];

    /// <summary>AmiString.MajusculePremiereLettreMots (AmiDLL\AmiSystem\AmiString.cs:540-627), au caractere pres.</summary>
    internal static string MajusculePremiereLettreMots(string texte, bool majMot1Lettre, bool majPremierMot = false)
    {
        if (string.IsNullOrEmpty(texte)) return texte;
        var retour = texte.Trim();
        if (retour.Length == 0) return retour;
        retour = retour.ToLower(CultureInfo.CurrentCulture).Replace("-", " - ", StringComparison.Ordinal).Replace("'", " ' ", StringComparison.Ordinal)
            .Replace(",", " , ", StringComparison.Ordinal).Replace(".", " . ", StringComparison.Ordinal).Replace("\"", " \" ", StringComparison.Ordinal);
        var mots = retour.Split(' ');
        for (var i = 0; i < mots.Length; i++)
        {
            var mot = mots[i];
            if (mot.Length == 0) continue;
            if (Majuscules.Contains(mot)) mots[i] = mot.ToUpper(CultureInfo.CurrentCulture);
            else if (i == 0 && majPremierMot) mots[i] = mot[..1].ToUpper(CultureInfo.CurrentCulture) + mot[1..];
            else if (!Minuscules.Contains(mot))
            {
                if (mot.Length > 1) mots[i] = mot[..1].ToUpper(CultureInfo.CurrentCulture) + mot[1..];
                else if (majMot1Lettre && (i == mots.Length - 1 || (mots[i + 1] != "'" && (i == 0 || mots[i - 1] != "'"))))
                    mots[i] = mot.ToUpper(CultureInfo.CurrentCulture);
            }
        }
        return string.Join(" ", mots).Replace(" - ", "-", StringComparison.Ordinal).Replace(" ' ", "'", StringComparison.Ordinal)
            .Replace(" , ", ",", StringComparison.Ordinal).Replace(" . ", ".", StringComparison.Ordinal).Replace(" \" ", "\"", StringComparison.Ordinal);
    }

    // ------------------------------------------------------------ LE CODE ET LE TEXTE

    /// <summary>Le code <paramref name="code"/> tel que la mention le lit ; null s'il n'a pas de masque narratif (rien a faire). Le code « PP »
    /// d'un code « NI » quand il existe (CodeEveProNiConvertiPpSiExistant ; TexteMOF :4016-4027 ; Get_CodeEveProUsed_EdiBDF :5036-5070).</summary>
    internal static async Task<CodeMof?> CodeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        if (!colonnes.Contains("R_CODEEVEPRO_MASQUE_NARRATIF")) return null;
        string C(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        async Task<(string Developpe, string Type, string Masque, string? Bdf, bool Duree, string? DureeMention)?> Lire(string valeur)
        {
            await using var r = await geste.LireAsync($"""
                SELECT {C("R_CODEEVEPRO_DEVELOPPE_EDIT")}, {C("R_CODEEVEPRO_TYPE_MENTION")}, R_CODEEVEPRO_MASQUE_NARRATIF, {C("R_CODEEVEPRO_CODE_JGT_BDF")},
                       {C("R_CODEEVEPRO_MENTION_AVEC_DUREE")}, {C("R_CODEEVEPRO_DUREE_MENTION")}
                FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
                """, ct, new SqlParameter("@c", valeur));
            if (!await r.ReadAsync(ct)) return null;
            return (FormeLigne.Texte(r, "R_CODEEVEPRO_DEVELOPPE_EDIT"), FormeLigne.Texte(r, "R_CODEEVEPRO_TYPE_MENTION").Trim(),
                FormeLigne.Texte(r, "R_CODEEVEPRO_MASQUE_NARRATIF"), r["R_CODEEVEPRO_CODE_JGT_BDF"] is string b ? b.Trim() : null,
                r["R_CODEEVEPRO_MENTION_AVEC_DUREE"] is true, r["R_CODEEVEPRO_DUREE_MENTION"] is DBNull ? null : Convert.ToString(r["R_CODEEVEPRO_DUREE_MENTION"], CultureInfo.InvariantCulture));
        }
        if (await Lire(code) is not { } propre) return null;
        var utilise = code;
        var lu = propre;
        if (code.EndsWith("NI", StringComparison.Ordinal) && await Lire(code[..^2] + "PP") is { } pp) (utilise, lu) = (code[..^2] + "PP", pp);
        if (string.IsNullOrWhiteSpace(lu.Masque)) return null;
        return new CodeMof(code, propre.Developpe, utilise, lu.Type, lu.Masque, lu.Bdf, lu.Duree, lu.DureeMention);
    }

    /// <summary>EvenementProcedure.TexteMOF (:4007-4084) : le masque du code, ses balises remplacees par leur valeur pour la PC
    /// <paramref name="pc"/> et l'evenement du <paramref name="date"/>.</summary>
    internal static string Texte(CodeMof code, PcMof pc, DateTime date)
    {
        var masque = code.Masque;
        string? manquant = null;
        var debut = masque.IndexOf('<', StringComparison.Ordinal);
        while (debut != -1)
        {
            var fin = masque.IndexOf('>', debut);
            if (fin == -1) break;
            var suivant = -1;
            var balise = masque.Substring(debut, fin - debut + 1);
            var valeur = ValeurBalise(balise, code, pc, date);
            var avant = masque[..debut];
            if (valeur.StartsWith(Manque, StringComparison.Ordinal))
            {
                manquant = manquant is null ? Completer + valeur[Manque.Length..] : manquant + " et " + valeur[Manque.Length..];
            }
            else avant += valeur;
            if (masque.Length > fin + 1)
            {
                suivant = avant.Length;
                avant += masque[(fin + 1)..];
            }
            masque = avant;
            debut = suivant == -1 ? -1 : masque.IndexOf('<', suivant);
        }
        masque = SautsDeLigne().Replace(masque, "\r\n");
        return manquant is null ? masque : manquant + "\r\n" + masque;
    }

    [GeneratedRegex("(\r\n)+")]
    private static partial Regex SautsDeLigne();

    private static string Date(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>GetValeurTagMOF (EvenementProcedure.cs:4092-4624) pour les balises que la V3 calcule ; les autres : <see cref="NonCalculees"/>.</summary>
    private static string ValeurBalise(string balise, CodeMof code, PcMof pc, DateTime date)
    {
        var tag = balise.ToUpperInvariant();
        string Organes(string libelle, params string[] fonctions)
        {
            var liste = pc.Organes.Where(o => fonctions.Contains(o.Fonction)).Select(o => o.Texte).ToList();
            return liste.Count > 0 ? libelle + " : " + string.Join(",\r\n", liste) : "";
        }
        string Juges(string fonction, string libelle) =>
            pc.Juges.Where(j => j.Fonction == fonction).Select(j => j.Texte).ToList() is { Count: > 0 } l ? libelle + " : " + string.Join(" ", l) : "";
        switch (tag)
        {
            case "<DATEEP>": return Date(date);
            case "<DATEPA>": return Manque + "Date de poursuite activité";
            case "<DUREEIGFP>":
                if (!int.TryParse(code.Duree, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mois)) return Manque + "Durée de la mention en Mois";
                return mois / 12 + " an" + (mois / 12 > 1 ? "s" : "");
            case "<DEVEP>": return code.Developpe;
            case "<MAJ_DEVEP>": return code.Developpe.ToUpper(CultureInfo.CurrentCulture);
            case "<NOMPC>": return pc.Nom;
            case "<NUMPC>": return pc.Numero;
            case "<NUMGESTION>": return pc.NumeroGestion;
            case "<DATEFINPO>": return pc.FinPo is { } finPo ? Date(finPo) : Manque + "Nouvelle date de fin de période d'observation";
            case "<DATECP>": return pc.Cessation is { } cp ? "Date de cessation des paiements : " + Date(cp) : "";
            case "<DATESOL>": return pc.Solution is { } sol ? Date(sol) : "";
            case "<DATECLOT>": return pc.Cloture is { } clo ? Date(clo) : "";
            case "<NOMTC>": return pc.Tribunal.Length > 0 ? pc.Tribunal : Manque + "Nom du tribunal" + (pc.Exterieure ? " de la juridiction extérieure" : "");
            case "<LQJ>": return Organes("Représentant des créanciers-liquidateur", "LQJ");
            case "<LIQ>": return Organes("Liquidateur judiciaire", "LIQ");
            case "<LIQLQJOBLI>":
                return Organes("Représentant des créanciers-liquidateur", "LQJ") is { Length: > 0 } lqj ? lqj
                    : Organes("Liquidateur judiciaire", "LIQ") is { Length: > 0 } liq ? liq : Manque + "Nom du liquidateur judiciaire";
            case "<REPCREAN>":
                return Organes("Représentant des créanciers", "RDC") is { Length: > 0 } rdc ? rdc : Organes("Mandataire judiciaire", "MDJ");
            case "<MANDJUDI>":
                return Organes("Mandataire judiciaire", "MDJ") is { Length: > 0 } mdj ? mdj : Organes("Mandataire de justice", "MJ");
            case "<COMEP>": return Organes("Commissaire à l'exécution du plan", "CEP");
            case "<COMEPOBLI>": return Organes("Commissaire à l'exécution du plan", "CEP") is { Length: > 0 } cep ? cep : Manque + "Nom du commissaire à l'execution du plan";
            case "<ADJ>" or "<ADJ_M>" or "<,ADJ>" or "<,ADJ_M>" or "<,|ADJ>" or "<,|ADJ_M>":
            {
                var avecMission = tag.EndsWith("_M>", StringComparison.Ordinal);
                var adj = pc.Organes.Where(o => o.Fonction == "ADJ")
                    .Select(o => avecMission && o.Mission is { Length: > 0 } m ? o.Texte + " mission : " + m : o.Texte).ToList();
                if (adj.Count == 0) return "";
                var v = "Administrateur judiciaire : " + string.Join("\r\n", adj);
                if (tag.Contains('|', StringComparison.Ordinal)) v = "\r\n" + v;
                if (tag.Contains(',', StringComparison.Ordinal)) v = ", " + v;
                return v;
            }
            case "<MISSIONADJ>":
                return string.Join("\r\n", pc.Organes.Where(o => o.Fonction == "ADJ" && o.Mission is { Length: > 0 }).Select(o => o.Mission));
            case "<JUGECT>": return Juges("JCT", "Juge commissaire");
            case "<JUGECTM>": return Juges("JCT", "Juge commissaire maintenu");
            case "<JUGECS>": return Juges("JCS", "Juge commissaire suppléant");
            case "<JUGECSM>": return Juges("JCS", "Juge commissaire suppléant maintenu");
            case "<JUGEC>": return Juges("JC", "Juge commis");
            case "<TYPEPC>":
                return pc.CodeSolution.StartsWith("LIJI", StringComparison.Ordinal) || pc.CodeSolution.StartsWith("LJ", StringComparison.Ordinal)
                    ? "liquidation judiciaire" : "redressement judiciaire";
            // Le dirigeant de la mention (civilite, nom, prenom de l'evenement, MENTION_AVEC_DIRIGEANT) : la V3 ne les saisit pas.
            case "<NOMPERSONNE>": return Manque + "Information sur le dirigeant";
            case "<NOMDEBPRINCIP>": return pc.AutresDebiteurs ? pc.NomDebiteurPrincipal : pc.Nom;
        }
        return NonCalculees.Contains(tag) ? Manque + $"{balise} (balise non calculée par RIG v3)" : Manque + "le tag " + balise + " est inconnu";
    }

    // ------------------------------------------------------------ AVANT TOUTE ECRITURE

    /// <summary>
    /// Ce que l'evenement <paramref name="codeEvenement"/> du <paramref name="date"/> fera sur la PC <paramref name="pc"/> : son texte (celui
    /// de <paramref name="texteSaisi"/> s'il est saisi, sinon le calcul), la mention et l'envoi BDF ; les controles de RIG v2, refuses avec
    /// le champ <paramref name="etape"/> › <see cref="ChampTexte"/> en rouge. Null : le code n'a pas de masque (rien a faire).
    /// </summary>
    internal static async Task<(Prevue? Prevue, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, PcMof pc, string codeEvenement, DateTime date,
        string texteSaisi, string etape, CancellationToken ct, string? champ = null)
    {
        champ ??= ChampTexte;
        IssueGeste Rouge(string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(etape, champ, message)]);
        if (await CodeAsync(geste, codeEvenement, ct) is not { } code)
            return texteSaisi.Length > 0
                ? (null, Rouge($"Le code {codeEvenement} n'a pas de masque narratif : RIG v2 n'y porte ni texte de mention, ni envoi Banque de France. Laissez « {champ} » vide."))
                : (null, null);
        var texte = texteSaisi.Length > 0 ? texteSaisi.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal) : Texte(code, pc, date);
        var type = code.TypeMention;
        var aMention = type is "C" or "CR" or "R" or "S";
        // Le dossier RCS (la mention) : la PC non diffusable n'en fait pas ; radie sans autre debiteur, seulement si MOF_SI_RADIE = 1.
        string? sans = null;
        var mention = false;
        if (aMention && (pc.IdDossier is not null || pc.AutresDebiteurs))
        {
            var radie = pc.IdDossier is { } d && await RadieAsync(geste, d, ct);
            var reglage = await CreationPcV2.ParametreAsync(geste, ReglageRadie, ct);
            if (pc.NonDiffusable) sans = "la procédure est non diffusable : RIG v2 ne fait pas la mention d'office prévue";
            else if (radie && !pc.AutresDebiteurs && reglage is null or "0")
                sans = type == "S" ? "le dossier RCS est radié : RIG v2 n'édite pas le document de suppression des anciennes mentions"
                                   : "le dossier RCS est radié : RIG v2 ne fait pas la mention d'office prévue";
            else mention = true;
        }
        var bdf = aMention;
        // DoVerifier (:1803-1816).
        if (texte.Contains("VEUILLEZ COMPLETER", StringComparison.Ordinal))
            return (null, Rouge($"Vous devez saisir les informations manquantes dans le texte de la mention d'office (texte calculé : « {texte.Replace("\r\n", " ¶ ", StringComparison.Ordinal)} ») : " +
                                $"saisissez le texte complet dans « {champ} »."));
        if (texte.Contains('*', StringComparison.Ordinal))
            return (null, Rouge("Vous devez remplacer les * dans le texte de la mention d'office par leurs valeurs."));
        if (texte.Length > 0 && (mention || bdf) && !pc.Ouverte)
            return (null, Rouge("La procédure collective n'est pas ouverte or l'évènement doit générer une MOF, un envoi BDF ou une notification PC par EDI ce qui " +
                                "nécessite une procédure ouverte. Veuillez saisir une date d'ouverture, de sauvegarde, de rétablissement professionnel ou de " +
                                "traitement de sortie de crise dans la PC ou supprimer l'évènement."));
        EditionsV2.ParametreEdition? suppression = null;
        if (mention && type == "S")
        {
            suppression = await EditionsV2.ParametreAsync(geste, ParametreSuppression, ct);
            if (suppression is null)
                return (null, Rouge($"Le paramètre d'édition {ParametreSuppression} (suppression des mentions au RCS) n'existe pas dans la base du greffe : RIG v2 ne peut " +
                                    "pas poser le document de suppression des mentions. Faites créer ce paramètre."));
        }
        if (mention && (await EditionsV2.ColonnesAsync(geste, "v2.EDI_MOF", ct)).Count == 0 && type != "S")
            return (null, Rouge("La table des mentions d'office (EDI_MOF) n'est pas dans la base du greffe : la mention ne peut pas être posée."));
        if (bdf && !pc.Exterieure && (await EditionsV2.ColonnesAsync(geste, "v2.EDI_BDF", ct)).Count == 0)
            return (null, Rouge("La table des envois Banque de France (EDI_BDF) n'est pas dans la base du greffe : l'envoi ne peut pas être posé."));
        return (new Prevue(code, texte, mention, bdf, suppression, sans), null);
    }

    private static async Task<bool> RadieAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT DateRadiation FROM rec.DossierRcs WHERE Id = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) && FormeLigne.DateDe(r, "DateRadiation") is not null;
    }

    // ------------------------------------------------------------ L'ECRITURE

    /// <summary>
    /// ECRIT, apres l'evenement <paramref name="idEvenement"/> (son numero source <paramref name="numeroSource"/>), sur la PC
    /// <paramref name="idPc"/> de numero <paramref name="numeroPc"/> : le texte narratif, la mention (EDI_MOF ou l'edition PRCS_MSUP sur la
    /// demande <paramref name="idDemande"/>) et l'envoi BDF (ValidationSauver, OPE_EVENEMENT.cs:1871-1955).
    /// </summary>
    internal static async Task<Ecrite> EcrireAsync(GesteEnCours geste, Prevue p, PcMof pc, int idPc, string numeroPc, int idEvenement, string numeroSource,
        DateTime date, int idDemande, CancellationToken ct)
    {
        if ((await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct)).Contains("EVNPR_TEXTE_NARRATIF"))
            await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_TEXTE_NARRATIF = @t WHERE EVNPR_ID_EVNPR = @e", ct,
                new SqlParameter("@t", p.Texte), new SqlParameter("@e", idEvenement));
        var mentions = new List<(int, string)>();
        var bdf = new List<int>();
        int? suppression = null;
        if (numeroPc.Length == 0 || p.Texte.Trim().Length == 0) return new Ecrite(mentions, bdf, suppression, p.Texte);

        // Les dossiers et non-inscrits : celui de la PC, puis ceux des autres debiteurs (DEBITEUR_AUTRE).
        var debiteurs = new List<(int? Dossier, int? NonInscrit, int? Entreprise)> { (pc.IdDossier, pc.IdNonInscrit, pc.IdEntreprise) };
        if (pc.AutresDebiteurs)
            await using (var r = await geste.LireAsync("SELECT DBTAT_ID_DSRCS, DBTAT_ID_NINSC, DBTAT_ID_RPRTR FROM v2.DEBITEUR_AUTRE WHERE DBTAT_ID_PRCLL = @pc ORDER BY DBTAT_ID_DBTAT",
                       ct, new SqlParameter("@pc", idPc)))
                while (await r.ReadAsync(ct))
                    debiteurs.Add((r["DBTAT_ID_DSRCS"] as int?, r["DBTAT_ID_NINSC"] as int?, r["DBTAT_ID_RPRTR"] as int?));
        var reglageRadie = await CreationPcV2.ParametreAsync(geste, ReglageRadie, ct);

        if (p.Mention && p.Code.TypeMention == "S" && p.Suppression is { } parametre)
            suppression = await EditionsV2.DemandeEditionAsync(geste, idDemande, parametre, "", "EVT_PROC", numeroSource, null, null, ct,
                new Dictionary<string, object?> { ["DMNED_IS_NON_SUPPRESSIBLE"] = true });
        else if (p.Mention)
        {
            var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.EDI_MOF", ct);
            for (var i = 0; i < debiteurs.Count; i++)
            {
                if (debiteurs[i].Dossier is not { } dossier) continue;
                var radie = await RadieAsync(geste, dossier, ct);
                // La PC : son dossier non radie, ou MOF_SI_RADIE = 1 ; un autre debiteur : non radie, ou le reglage absent ou « 1 » (:1894).
                if (radie && (i == 0 ? reglageRadie != "1" : reglageRadie is not (null or "1"))) continue;
                var gestion = await NumeroGestionAsync(geste, dossier, ct);
                var type = p.Code.TypeMention == "R" && radie ? "C" : p.Code.TypeMention;
                var avecDuree = p.Code.TypeMention != "R" && p.Code.AvecDuree;
                var ligne = new Dictionary<string, object?>
                {
                    ["EDIMOF_NUM_PC"] = numeroPc, ["EDIMOF_NUM_GESTION"] = gestion, ["EDIMOF_ID_EVEPRO"] = idEvenement, ["EDIMOF_CODE_EVE_PRO"] = p.Code.Code,
                    ["EDIMOF_DATE_EFFET"] = date.Date, ["EDIMOF_TYPE_MOF"] = type, ["EDIMOF_TEXTE_MOF"] = p.Texte, ["EDIMOF_XML_GENERE"] = false,
                    ["EDIMOF_DATE_JUGEMENT"] = avecDuree ? date.Date : null, ["EDIMOF_DUREE_MENTION"] = avecDuree ? p.Code.Duree : null,
                    ["EDIMOF_VERIF_MO"] = false, ["EDIMOF_EP_SUPPRIME"] = false,
                };
                mentions.Add((await CreationPcV2.InsererPresentesAsync(geste, "v2.EDI_MOF", "EDIMOF_ID_EDIMOF", colonnes, ligne, ct), gestion));
            }
        }

        // L'envoi BDF : jamais pour une PC exterieure (Verification_CanCreateEdiBDF, :5013-5016) ; le code BDF ni vide ni « 000 ».
        if (p.Bdf && !pc.Exterieure && p.Code.CodeBdf is { Length: > 0 } codeBdf && codeBdf != "000")
        {
            var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.EDI_BDF", ct);
            var action = p.Code.TypeMention is "S" or "CR" or "R" ? "C" : p.Code.TypeMention;
            for (var i = 0; i < debiteurs.Count; i++)
            {
                var (dossier, nonInscrit, entreprise) = debiteurs[i];
                if (dossier is null && nonInscrit is null) continue;
                var (denomination, gestion, typeEntite, siren) = await InformationsBdfAsync(geste, dossier, nonInscrit, entreprise, i == 0 ? pc.NumeroRm : "", ct);
                var ligne = new Dictionary<string, object?>
                {
                    ["EDIBDF_DATE_INSERTION_TABLE"] = geste.Maintenant, ["EDIBDF_NUM_PC"] = numeroPc, ["EDIBDF_DATE_EFFET_JGT"] = date.Date,
                    ["EDIBDF_CODE_JGT_BDF"] = codeBdf, ["EDIBDF_NARRATIF_JGT"] = p.Texte + denomination, ["EDIBDF_DATE_CESS_PAIEMENT"] = pc.Cessation,
                    ["EDIBDF_NUM_GESTION"] = gestion, ["EDIBDF_TYPE_ENTITE"] = typeEntite, ["EDIBDF_NUM_SIREN"] = siren,
                    ["EDIBDF_CODE_EVE_PRO_RIG"] = p.Code.Code, ["EDIBDF_CODE_ACTION"] = action,
                };
                bdf.Add(await CreationPcV2.InsererPresentesAsync(geste, "v2.EDI_BDF", "EDIBDF_ID_EDIBDF", colonnes, ligne, ct));
            }
        }
        return new Ecrite(mentions, bdf, suppression, p.Texte);
    }

    /// <summary>Get_Informations (EvenementProcedure.cs:5072-5149) : la denomination (precedee de « Dénomination de l'entreprise : »), le
    /// n° de gestion, le type d'entite (M, P, F) et le SIREN (l'entreprise, sinon le dossier ou le non-inscrit, sinon le n° RM de 9).</summary>
    private static async Task<(string Denomination, string Gestion, string Type, string Siren)> InformationsBdfAsync(GesteEnCours geste, int? dossier,
        int? nonInscrit, int? entreprise, string numeroRm, CancellationToken ct)
    {
        string denomination = "", gestion = "", type = "", siren = "";
        if (entreprise is { } e)
            await using (var r = await geste.LireAsync("SELECT Siren FROM rec.Entreprise WHERE Id = @e", ct, new SqlParameter("@e", e)))
                if (await r.ReadAsync(ct)) siren = FormeLigne.Texte(r, "Siren").Trim();
        if (dossier is { } d)
        {
            await using (var r = await geste.LireAsync("SELECT NumeroGestion, Siren FROM rec.DossierRcs WHERE Id = @d", ct, new SqlParameter("@d", d)))
                if (await r.ReadAsync(ct))
                {
                    gestion = FormeLigne.Texte(r, "NumeroGestion").Trim();
                    if (siren.Length == 0) siren = FormeLigne.Texte(r, "Siren").Trim();
                }
            if ((await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PM", ct)).Contains("INSPM_ID_DSRCS"))
                await using (var r = await geste.LireAsync("SELECT TOP (1) INSPM_DENOMINATION_USAGE FROM v2.INSCRIT_PM WHERE INSPM_ID_DSRCS = @d ORDER BY INSPM_ID_INSPM", ct,
                                 new SqlParameter("@d", d)))
                    if (await r.ReadAsync(ct)) (type, denomination) = ("M", FormeLigne.Texte(r, "INSPM_DENOMINATION_USAGE"));
            if (type.Length == 0 && (await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PP", ct)).Contains("INSPP_ID_DSRCS"))
                await using (var r = await geste.LireAsync("""
                    SELECT TOP (1) INSPP_CIVILITE, INSPP_NOM_USAGE, INSPP_PATRONYME, INSPP_PRENOMS_ETAT_CIVIL FROM v2.INSCRIT_PP WHERE INSPP_ID_DSRCS = @d ORDER BY INSPP_ID_INSPP
                    """, ct, new SqlParameter("@d", d)))
                    if (await r.ReadAsync(ct))
                    {
                        type = "P";
                        denomination = NomPersonne(FormeLigne.Texte(r, "INSPP_CIVILITE"), FormeLigne.Texte(r, "INSPP_NOM_USAGE"), FormeLigne.Texte(r, "INSPP_PATRONYME"),
                            FormeLigne.Texte(r, "INSPP_PRENOMS_ETAT_CIVIL"));
                    }
        }
        else if (nonInscrit is { } n)
        {
            type = "F";
            var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.NON_INSCRIT", ct);
            string N(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
            await using var r = await geste.LireAsync($"""
                SELECT {N("NINSC_NUM_SIREN")}, {N("NINSC_DENOMINATION")}, {N("NINSC_CIVILITE")}, {N("NINSC_NOM_USAGE")}, {N("NINSC_PATRONYME")}, {N("NINSC_PRENOMS")}
                FROM v2.NON_INSCRIT WHERE NINSC_ID_NINSC = @n
                """, ct, new SqlParameter("@n", n));
            if (await r.ReadAsync(ct))
            {
                if (siren.Length == 0) siren = FormeLigne.Texte(r, "NINSC_NUM_SIREN").Trim();
                denomination = FormeLigne.Texte(r, "NINSC_DENOMINATION") is { Length: > 0 } den ? den
                    : NomPersonne(FormeLigne.Texte(r, "NINSC_CIVILITE"), FormeLigne.Texte(r, "NINSC_NOM_USAGE"), FormeLigne.Texte(r, "NINSC_PATRONYME"), FormeLigne.Texte(r, "NINSC_PRENOMS"));
            }
        }
        if (denomination.Length > 0) denomination = "\r\nDénomination de l'entreprise : " + denomination;
        if (siren.Length == 0 && numeroRm.Length == 9) siren = numeroRm;
        return (denomination, gestion, type, siren);
    }

    /// <summary>La denomination d'une personne (Get_Informations, :5096-5110 et :5119-5131) : civilite, nom d'usage, « né(e) » patronyme s'il
    /// differe, prenoms ; sans nom d'usage : civilite, patronyme, prenoms.</summary>
    private static string NomPersonne(string civilite, string nomUsage, string patronyme, string prenoms)
    {
        if (nomUsage.Length == 0) return civilite + " " + patronyme + " " + prenoms;
        var d = civilite + " " + nomUsage;
        if (patronyme != nomUsage) d += " né(e) " + patronyme;
        return d + " " + prenoms;
    }

    /// <summary>La trace des ecritures (journal des gestes).</summary>
    internal static IEnumerable<TraceGeste> Traces(Ecrite e, string numeroPc, string code)
    {
        foreach (var (id, gestion) in e.Mentions)
            yield return new TraceGeste("affaire", $"la mention d'office {code} de la PC {numeroPc} sur {gestion}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Table = "EDI_MOF", Pc = numeroPc, Dossier = gestion, Code = code, e.Texte });
        foreach (var id in e.Bdf)
            yield return new TraceGeste("affaire", $"l'envoi Banque de France {code} de la PC {numeroPc}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Table = "EDI_BDF", Pc = numeroPc, Code = code, e.Texte });
        if (e.Suppression is { } ed)
            yield return new TraceGeste("demande", $"le document de suppression des mentions {code} de la PC {numeroPc}", ed.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Edition = ParametreSuppression, Pc = numeroPc });
    }
}
