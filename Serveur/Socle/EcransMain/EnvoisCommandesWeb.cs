using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB) : CE QUI ACCOMPAGNE L'ÉDITION DE LA VALIDATION (EcritureCommandesWeb.ValiderAsync). Lot 2 du
/// plan « Commandes web : parité complète avec NéoRIG à jour » (plan-d8defb72, 03/12/2026). Repris de NéoRIG (origin/dev de D:\RIG-V3,
/// lu sans y toucher) :
///   - L'ENVOI PAR MAIL DE CHAQUE DOCUMENT (#2573) : la voie de NéoRIG, décidée par le chef du plan (msg-e8b61e68) -- le modèle et
///     l'adresse de SON document sur sa demande d'édition (DMNED_EMAIL_TYPE, DMNED_ADRESSE_MAIL_DESTINATAIRE :
///     EditionEtatEndettementRequi.cs:173-174 et :214-215, EditionCertificatsRequi.cs:586-587), puis une ligne DEMANDE_EDITION_EMAIL par
///     document qui en porte un (EnvoiEditionParMailV2.cs:26-93) : objet, corps, expéditeur, copie et HTML du modèle du greffe, l'adresse
///     de la ligne ; RIG v2 (EditionLot2EmettreMails) l'envoie une fois le PDF généré, document en pièce jointe. AUCUN courriel du socle :
///     un mail sans le document ne servirait à rien. Le modèle vient des modèles de mail du greffe tenus par « Gestion des courriels »
///     (soc.ModeleMessage, la reprise d'EMAIL_MODEL : SOC-006_courriels.sql). L'adresse : la sienne, sinon celle de la commande
///     (DocumentsValidation.AvecAdresse :169-185), contrôlée AVANT toute écriture (EnvoiEditionParMailErrors.Normaliser :53-67, Resoudre
///     :73-91 ; TraiterCommandeWebService.ValiderAsync :159-162). Tout ou rien : un modèle absent du greffe n'écrit aucune ligne
///     (EnvoiEditionParMailV2.cs:50-55). Un échec ne défait ni la validation ni l'édition, et se dit (:179-186, NonEnvoye, EchecTechnique) ;
///   - LES MODÈLES PROPOSÉS (ModelesMailRepository.cs:19-46) : ceux du lot 1 utilisables en saisie, par type ; le modèle que le greffe
///     pose par maquette du REQUI (PARAMETRE_LIGNE_EDITION.PLGEDT_EMAIL_TYPE, la première ligne l'emporte) ; envoyés d'office
///     seulement en production (ReglagesEnvoiMail, ici Courriels:Production, OptionsCourriels.cs) ;
///   - L'IMPRIMANTE ET LA FILE (FileEdition.cs:45-178) : l'imprimante choisie à l'écran, déclarée dans IMPRIMANTE_PS (ImprimantesRequi.cs:29-31,
///     sinon l'édition n'est pas faite), sinon REQUI_PRINTER_DEFAULT, sinon celle de la file, sinon « Production » ; la file selon
///     REQUI_EDITION (0 : émission immédiate ; 1, 2 : REQUI_FILE_AMITEL ; 3 : REQUI_FILE_GREFFE ; sinon AMIDCA), qui doit exister (LOT) ;
///     le groupe d'impression ouvert le plus récent de la file, sinon un groupe neuf ; chaque demande d'édition porte file, groupe,
///     imprimante et « à imprimer » (Ranger :169-178) ; la liste des imprimantes : les actives, sans « proximité » (ImprimantesRequi.cs:19-27) ;
///   - « GARDER PAR DÉFAUT » (EnregistrerImprimanteParDefautService, SortieEditionRequi.cs:30-41) : une imprimante déclarée devient
///     REQUI_PRINTER_DEFAULT, par la seule porte d'un geste vers les réglages (GesteEnCours.ModifierReglageAsync) ; NON REPRIS (nommé) :
///     la CRÉATION du réglage quand le greffe ne l'a pas (DefinirValeurAsync de NéoRIG) -- RIG v3 ne crée pas de réglage, et le dit ;
///   - « AUTRES INSCRIPTIONS » (EditionEtatEndettementRequi.cs:93-119, :185-205) : les inscriptions en vigueur du débiteur, celles de
///     l'adresse retenue donnent le débiteur et l'adresse de la commande d'état et le nom de la source ; une inscription d'un type commandé
///     à une AUTRE adresse pose la pseudo-variable. L'adresse retenue est celle du SIÈGE de l'entreprise (rcs.Identite.IdAdresse), la
///     seule que le rapprochement de la V3 montre (LectureEntreprisesRequi.cs:41-48, l'adresse du REQUI) ; les inscriptions sont celles
///     de la V3 (rec.Inscription), leurs débiteurs et radiations ceux de RIG v2 (v2.DEBITEUR_END, v2.RADIATION_TOTALE).
/// </summary>
// fix-ok: fichier neuf (lot 2 du plan-d8defb72) ; les retouches successives suivent le banc CommandesWebCheck, section 7 (BaseDocuments.cs).
public static class EnvoisCommandesWeb
{
    // Les messages de NéoRIG, au mot près (IEnvoiEditionParMail.cs:28-49, ISortieEditionRepository.cs:40-42, Libelles.resx Mail_Demande
    // et Edition_ImprimanteEnregistree).
    public static string AdresseInvalide(string adresse) => $"L'adresse « {adresse} » n'est pas une adresse de courrier valide.";
    public static string AdresseRequise(string document) => $"Une adresse de courrier valide est exigée pour envoyer « {document} » par mail.";
    public static string NonEnvoye(string motif) => $"La commande est validée et ses documents imprimés, mais ils ne seront pas envoyés par mail : {motif}.";
    public const string EchecTechniqueMail = "La commande est validée et ses documents imprimés, mais l'envoi par mail n'a pas pu être demandé. "
                                             + "Envoyez-les depuis RIG V2.";
    public static string MailDemande(string succes, string adresses) => $"{succes} Les documents partiront aussi par mail à {adresses}.";
    public static string ImprimanteNonDeclaree(string imprimante) => $"L'imprimante « {imprimante} » n'est pas déclarée pour ce greffe : choisissez-en une dans la liste.";
    public static string ImprimanteEnregistree(string imprimante) => $"« {imprimante} » est désormais l'imprimante par défaut de ce greffe.";

    /// <summary>Le réglage absent : NéoRIG le crée, RIG v3 ne crée pas de réglage (GesteEnCours.ModifierReglageAsync).</summary>
    public const string ReglageImprimanteAbsent = "Le réglage REQUI_PRINTER_DEFAULT n'existe pas dans la base du greffe, et RIG v3 ne crée pas de "
                                                  + "réglage : rien n'est enregistré. Créez-le depuis le paramétrage de RIG V2.";

    /// <summary>Le nom du geste « Garder par défaut ».</summary>
    public const string GesteGarder = "GarderImprimante";

    internal const string ParametreImprimante = "REQUI_PRINTER_DEFAULT";
    private const string ParametreMode = "REQUI_EDITION", ParametreFileAmitel = "REQUI_FILE_AMITEL", ParametreFileGreffe = "REQUI_FILE_GREFFE";

    /// <summary>FileEdition.FileParDefaut et ImprimanteParDefaut (FileEdition.cs:31-34).</summary>
    private const string FileParDefaut = "AMIDCA", ImprimanteParDefaut = "Production";

    /// <summary>L'imprimante du client à toque de la V2, jamais proposée (ImprimantesRequi.cs:16).</summary>
    private const string Proximite = "proximité";

    /// <summary>EditionEtatEndettementRequi.AutresInscriptions et sa valeur (:22, :191).</summary>
    internal const string AutresInscriptions = "AUTRES INSCRIPTIONS";
    internal const string ValeurAutresInscriptions = "il existe des inscriptions sur d'autres adresses.";

    /// <summary>Une lecture (SELECT seul) sur la base du greffe : par la route de lecture ou dans la transaction d'un geste.</summary>
    private delegate Task<SqlDataReader> Lecteur(string sql, params SqlParameter[] parametres);

    // ------------------------------------------------------------------------------------------ la lecture des réglages d'envoi

    /// <summary>Les modèles proposés, les imprimantes et la sortie du greffe (GET RoutesEnvoisCommandesWeb.Reglages).</summary>
    public static async Task<EnvoisCommandesWebLus> LireAsync(SqlConnection baseGreffe, bool production, CancellationToken ct)
    {
        Task<SqlDataReader> lire(string sql, params SqlParameter[] p) => LectureV2.LireAsync(baseGreffe, sql, ct, p);
        var tables = await TablesAsync(lire, ct);
        var modeles = new List<ModeleMailLu>();
        await using (var r = await lire("""
            SELECT Type, ISNULL(LibelleEcran, '') AS LibelleEcran, Sujet FROM soc.ModeleMessage
            WHERE Lot1 = 1 AND UtilisableEnSaisie = 1 ORDER BY Type
            """))
            while (await r.ReadAsync(ct))
                modeles.Add(new(FormeLigne.Texte(r, "Type").Trim(), FormeLigne.Texte(r, "LibelleEcran").Trim(), FormeLigne.Texte(r, "Sujet").Trim()));
        var parMaquette = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (tables.Contains("PARAMETRE_LIGNE_EDITION"))
            await using (var r = await lire("""
                SELECT PLGEDT_CODE_MODELE_DOC, PLGEDT_EMAIL_TYPE FROM v2.PARAMETRE_LIGNE_EDITION
                WHERE PLGEDT_CODE_PROC = 'REQUI' AND PLGEDT_EMAIL_TYPE IS NOT NULL ORDER BY PLGEDT_ID_PLGEDT
                """))
                while (await r.ReadAsync(ct))
                    if (FormeLigne.Texte(r, "PLGEDT_EMAIL_TYPE").Trim() is { Length: > 0 } type)
                        parMaquette.TryAdd(FormeLigne.Texte(r, "PLGEDT_CODE_MODELE_DOC").Trim(), type);
        var imprimantes = new List<string>();
        if (tables.Contains("IMPRIMANTE_PS"))
            await using (var r = await lire("SELECT R_IMPRIMANTE_VALEUR FROM v2.IMPRIMANTE_PS WHERE R_IMPRIMANTE_ACTIVATION = 1 ORDER BY R_IMPRIMANTE_VALEUR"))
                while (await r.ReadAsync(ct))
                    if (FormeLigne.Texte(r, "R_IMPRIMANTE_VALEUR") is var nom && !string.Equals(nom, Proximite, StringComparison.OrdinalIgnoreCase))
                        imprimantes.Add(nom);
        var (file, imprimante, panne) = await SortieAsync(lire, tables, null, ct);
        return new EnvoisCommandesWebLus([.. modeles], parMaquette, [.. imprimantes], panne is null ? imprimante : null, panne is null ? file : null,
                                         production, panne);
    }

    /// <summary>Les tables de RIG v2 que ces règles lisent, présentes dans la base du greffe (une base de banc n'en a qu'une partie).</summary>
    private static async Task<HashSet<string>> TablesAsync(Lecteur lire, CancellationToken ct)
    {
        var presentes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await lire("""
            SELECT o.name FROM sys.objects AS o WHERE o.schema_id = SCHEMA_ID('v2') AND o.type IN ('U', 'V', 'SN')
              AND o.name IN ('PARAMETRE_LIGNE_EDITION', 'IMPRIMANTE_PS', 'LOT', 'GROUPE_IMPRESSION', 'DEMANDE_EDITION_EMAIL', 'DEBITEUR_END',
                             'RADIATION_TOTALE')
            """);
        while (await r.ReadAsync(ct)) presentes.Add(r.GetString(0));
        return presentes;
    }

    // ------------------------------------------------------------------------------------------ l'imprimante et la file (FileEdition)

    /// <summary>
    /// FileEdition.SortieAsync (FileEdition.cs:100-127) : la file (nulle en émission immédiate) et l'imprimante -- celle choisie, déclarée,
    /// sinon le paramétrage, sinon celle de la file, sinon « Production » ; ou le motif qui empêche l'édition. Aucune écriture.
    /// </summary>
    private static async Task<(string? File, string Imprimante, string? Refus)> SortieAsync(Lecteur lire, HashSet<string> tables, string? imprimanteChoisie,
                                                                                         CancellationToken ct)
    {
        var choisie = Vide(imprimanteChoisie);
        if (choisie is not null && !await DeclareeAsync(lire, tables, choisie, ct))
            return (null, ImprimanteParDefaut, $"l'imprimante {choisie} n'est pas déclarée pour ce greffe");
        var parametres = new Dictionary<string, string?>(StringComparer.Ordinal);
        await using (var r = await lire("SELECT Code, Valeur FROM soc.Reglage WHERE Code IN (@m, @a, @g, @i)",
                         new SqlParameter("@m", ParametreMode), new SqlParameter("@a", ParametreFileAmitel), new SqlParameter("@g", ParametreFileGreffe),
                         new SqlParameter("@i", ParametreImprimante)))
            while (await r.ReadAsync(ct)) parametres[FormeLigne.Texte(r, "Code").Trim()] = r["Valeur"] as string;
        string? Valeur(string code) => parametres.TryGetValue(code, out var v) ? Vide(v) : null;

        // FileEdition.Fichier (:137-161) : une valeur illisible retombe sur le défaut.
        string? file;
        var mode = Valeur(ParametreMode);
        if (mode is null || !int.TryParse(mode, NumberStyles.Integer, CultureInfo.InvariantCulture, out var valeur)) file = FileParDefaut;
        else if (valeur == 0) file = null;
        else if (valeur is 1 or 2) file = Valeur(ParametreFileAmitel) ?? FileParDefaut;
        else if (valeur == 3)
        {
            file = Valeur(ParametreFileGreffe);
            if (file is null) return (null, ImprimanteParDefaut, $"{ParametreMode} demande la file du greffe, mais {ParametreFileGreffe} n'est pas renseigné");
        }
        else file = FileParDefaut;

        var voulue = choisie ?? Valeur(ParametreImprimante);
        if (file is null) return (null, voulue ?? ImprimanteParDefaut, null);
        string? imprimanteDeLaFile = null;
        var existe = false;
        if (tables.Contains("LOT"))
            await using (var r = await lire("SELECT LOT_NOM_IMPRIMANTE FROM v2.LOT WHERE LOT_NOM = @nom", new SqlParameter("@nom", file)))
                if (existe = await r.ReadAsync(ct)) imprimanteDeLaFile = Vide(r["LOT_NOM_IMPRIMANTE"] as string);
        return existe ? (file, voulue ?? imprimanteDeLaFile ?? ImprimanteParDefaut, null)
                      : (null, ImprimanteParDefaut, $"la file d'édition {file} n'existe pas dans ce greffe");
    }

    /// <summary>ImprimantesRequi.DeclareeAsync : le greffe déclare l'imprimante, active ou non.</summary>
    private static async Task<bool> DeclareeAsync(Lecteur lire, HashSet<string> tables, string imprimante, CancellationToken ct)
    {
        if (!tables.Contains("IMPRIMANTE_PS")) return false;
        await using var r = await lire("SELECT TOP (1) 1 FROM v2.IMPRIMANTE_PS WHERE R_IMPRIMANTE_VALEUR = @i", new SqlParameter("@i", imprimante));
        return await r.ReadAsync(ct);
    }

    private static string? Vide(string? valeur) => string.IsNullOrWhiteSpace(valeur) ? null : valeur.Trim();

    /// <summary>La sortie des éditions d'une validation : la file, son groupe (posé à la première édition), l'imprimante.</summary>
    internal sealed class Sortie(string? file, string imprimante)
    {
        public string? File { get; } = file;
        public string Imprimante { get; } = imprimante;
        public string? Groupe { get; private set; }

        /// <summary>
        /// FileEdition.ResoudreAsync (:59-76) et Ranger (:169-178) : le groupe ouvert le plus récent de la file, sinon un groupe neuf à
        /// l'imprimante de l'édition, créé une fois ; rend les colonnes que chaque demande d'édition porte.
        /// </summary>
        public async Task<Dictionary<string, object?>> RangerAsync(GesteEnCours geste, CancellationToken ct)
        {
            if (File is not null && Groupe is null)
            {
                await using (var r = await geste.LireAsync("""
                    SELECT TOP (1) GPIMP_NUM_GROUPE FROM v2.GROUPE_IMPRESSION
                    WHERE GPIMP_NOM_LOT = @nom AND GPIMP_PHASE_TRAITEMENT = 'I' AND GPIMP_DATE_FIN IS NULL ORDER BY GPIMP_DATE_DEBUT DESC
                    """, ct, new SqlParameter("@nom", File)))
                    if (await r.ReadAsync(ct)) Groupe = FormeLigne.Texte(r, "GPIMP_NUM_GROUPE");
                if (Groupe is null)
                {
                    var neuf = Guid.NewGuid().ToString("D").ToUpperInvariant();
                    await geste.EcrireAsync("""
                        INSERT INTO v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE, GPIMP_NOM_LOT, GPIMP_NOM_IMPRIMANTE, GPIMP_DATE_DEBUT, GPIMP_PHASE_TRAITEMENT)
                        VALUES (@groupe, @nom, @imprimante, @maintenant, 'I')
                        """, ct, new SqlParameter("@groupe", neuf), new SqlParameter("@nom", File), new SqlParameter("@imprimante", Imprimante),
                        new SqlParameter("@maintenant", geste.Maintenant));
                    Groupe = neuf;
                }
            }
            return new(StringComparer.OrdinalIgnoreCase)
            {
                ["DMNED_LOT"] = File, ["DMNED_NUM_GROUPE"] = Groupe, ["DMNED_IMPRIMANTE"] = Imprimante, ["DMNED_IMPRESSION"] = true,
            };
        }
    }

    /// <summary>La sortie des éditions de la validation : la file et l'imprimante, ou le motif qui empêche l'édition (rien d'écrit).</summary>
    internal static async Task<(Sortie? Sortie, string? Refus)> ResoudreAsync(GesteEnCours geste, CancellationToken ct)
    {
        Task<SqlDataReader> lire(string sql, params SqlParameter[] p) => geste.LireAsync(sql, ct, p);
        var choisie = geste.Demande.Valeurs.GetValueOrDefault(RoutesEnvoisCommandesWeb.ChampImprimante);
        var (file, imprimante, refus) = await SortieAsync(lire, await TablesAsync(lire, ct), choisie, ct);
        return refus is null ? (new Sortie(file, imprimante), null) : (null, refus);
    }

    // ------------------------------------------------------------------------------------------ l'envoi par mail

    /// <summary>Le mail d'un document : son modèle et son adresse normalisée, écrits sur SA demande d'édition.</summary>
    internal sealed record Mail(string Modele, string Adresse);

    /// <summary>
    /// Les documents qui partent aussi par mail, par maquette, avec leur adresse normalisée : la leur, sinon celle de la commande
    /// (TraiterCommandeWebService.ValiderAsync :159-162 : NormaliserMail, puis Resoudre). Rend le refus de NéoRIG, avant toute écriture.
    /// </summary>
    internal static (Dictionary<string, Mail> Mails, string? Refus) Resoudre(IReadOnlyDictionary<string, string> valeurs)
    {
        var mails = new Dictionary<string, Mail>(StringComparer.Ordinal);
        if (!valeurs.TryGetValue(RoutesEnvoisCommandesWeb.ChampEnvois, out var texte) || string.IsNullOrWhiteSpace(texte)) return (mails, null);
        var envois = JsonSerializer.Deserialize<EnvoiDocument[]>(texte, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        // L'envoi se demande dès qu'un document porte un modèle (:164) ; l'adresse de la commande ne compte qu'alors (AdresseMailRetenue).
        envois = [.. envois.Where(e => !string.IsNullOrWhiteSpace(e.Modele))];
        if (envois.Length == 0) return (mails, null);
        string? commande = null;
        if (valeurs.GetValueOrDefault(RoutesEnvoisCommandesWeb.ChampAdresseMail) is { } saisie && !string.IsNullOrWhiteSpace(saisie))
        {
            var (normalisee, invalide) = Normaliser(saisie);
            if (normalisee is null) return (mails, AdresseInvalide(invalide));
            commande = normalisee;
        }
        foreach (var envoi in envois)
        {
            var (adresse, _) = Normaliser(string.IsNullOrWhiteSpace(envoi.Adresse) ? commande : envoi.Adresse);
            if (adresse is null) return (mails, AdresseRequise(envoi.Document));
            mails[envoi.Maquette] = new Mail(envoi.Modele.Trim(), adresse);
        }
        return (mails, null);
    }

    /// <summary>
    /// EnvoiEditionParMailErrors.Normaliser (:53-67) : plusieurs adresses séparées par « ; » ou « , », chacune nue avec un domaine pointé ;
    /// rend l'adresse normalisée (jointe par « ; »), ou l'adresse fautive.
    /// </summary>
    internal static (string? Normalisee, string Invalide) Normaliser(string? adresse)
    {
        var adresses = (adresse ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (adresses.Length == 0) return (null, adresse ?? "");
        foreach (var a in adresses)
            if (!MailAddress.TryCreate(a, out var lue) || lue.Address != a || !lue.Host.Contains('.', StringComparison.Ordinal)) return (null, a);
        return (string.Join(';', adresses), "");
    }

    /// <summary>Les colonnes du mail d'une demande d'édition (vides : le document reste au courrier).</summary>
    internal static Dictionary<string, object?> Colonnes(Mail? mail) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["DMNED_EMAIL_TYPE"] = mail?.Modele, ["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = mail?.Adresse,
    };

    /// <summary>
    /// EnvoiEditionParMailV2.DemanderAsync (:26-93) : une ligne DEMANDE_EDITION_EMAIL par demande d'édition de <paramref name="idDemande"/>
    /// qui porte un modèle, au modèle du greffe (soc.ModeleMessage), à l'adresse de la ligne. Tout ou rien, derrière un point de
    /// sauvegarde : rend le message d'échec de NéoRIG (la validation et l'édition restent écrites), ou null.
    /// </summary>
    internal static async Task<string?> DemanderAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        const string Point = "MailCommandeWeb";
        await geste.Transaction.SaveAsync(Point, ct);
        try
        {
            var editions = new List<(int Id, string Type, string Adresse, string Document)>();
            await using (var r = await geste.LireAsync("""
                SELECT DMNED_ID_DMNED, DMNED_EMAIL_TYPE, DMNED_ADRESSE_MAIL_DESTINATAIRE, DMNED_LIBELLE_DOCUMENT FROM v2.DEMANDE_EDITION
                WHERE DMNED_ID_DMND = @d AND DMNED_EMAIL_TYPE IS NOT NULL ORDER BY DMNED_ID_DMNED
                """, ct, new SqlParameter("@d", idDemande)))
                while (await r.ReadAsync(ct))
                    editions.Add((Convert.ToInt32(r["DMNED_ID_DMNED"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "DMNED_EMAIL_TYPE").Trim(),
                                  FormeLigne.Texte(r, "DMNED_ADRESSE_MAIL_DESTINATAIRE"), FormeLigne.Texte(r, "DMNED_LIBELLE_DOCUMENT").Trim()));
            if (editions.Count == 0) return NonEnvoye("aucun document de la demande ne porte de modèle de mail");
            var destinataires = new List<string>();
            foreach (var e in editions)
                if (Normaliser(e.Adresse).Normalisee is { } a) destinataires.Add(a);
                else return AdresseRequise(e.Document);

            var types = editions.Select(e => e.Type).Distinct(StringComparer.Ordinal).ToArray();
            var modeles = new Dictionary<string, (string Sujet, string Corps, string? De, string? Copie, bool Html)>(StringComparer.OrdinalIgnoreCase);
            var parametres = types.Select((t, i) => new SqlParameter($"@t{i}", t)).ToArray();
            await using (var r = await geste.LireAsync($"""
                SELECT Type, Sujet, Corps, Expediteur, Copie, CorpsHtml FROM soc.ModeleMessage WHERE Type IN ({string.Join(", ", parametres.Select(p => p.ParameterName))})
                """, ct, parametres))
                while (await r.ReadAsync(ct))
                    modeles[FormeLigne.Texte(r, "Type").Trim()] = (FormeLigne.Texte(r, "Sujet"), FormeLigne.Texte(r, "Corps"), r["Expediteur"] as string,
                                                                   r["Copie"] as string, r["CorpsHtml"] is true);
            if (types.FirstOrDefault(t => !modeles.ContainsKey(t)) is { } absent)
                return NonEnvoye($"le modèle de mail « {absent} » n'est pas paramétré pour ce greffe");

            // DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE : NOT NULL, DEFAULT ((0)) dans RIG_DEV, que la base V3 ne recopie pas (mesuré au bureau caché
            // le 03/12/2026 : « Cannot insert the value NULL ») ; NéoRIG le laisse à ce défaut. Écrit si la table le porte.
            var formatOrigine = (await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION_EMAIL", ct)).Contains("DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE");
            for (var i = 0; i < editions.Count; i++)
            {
                var m = modeles[editions[i].Type];
                var ligne = new Dictionary<string, object?>
                {
                    ["DMEEE_ID_DMNED"] = editions[i].Id, ["DMEEE_TYPE"] = editions[i].Type, ["DMEEE_SUJET"] = m.Sujet, ["DMEEE_CORPS"] = m.Corps,
                    ["DMEEE_FROM"] = m.De, ["DMEEE_COPY_TO"] = m.Copie, ["DMEEE_CORPS_HTML"] = m.Html, ["DMEEE_TO"] = destinataires[i],
                    ["DMEEE_DATE_CREATION"] = geste.Maintenant,
                };
                if (formatOrigine) ligne["DMEEE_IS_ENVOI_MAIL_FORMAT_ORIGINE"] = false;
                await geste.InsererAsync("v2.DEMANDE_EDITION_EMAIL", "DMEEE_ID_DMEEE", ligne, ct);
            }
            return null;
        }
        catch (SqlException e)
        {
            // Le mail est un ajout au courrier : son échec ne défait rien d'autre (TraiterCommandeWebService.EnvoyerParMailAsync :226-241).
            // NéoRIG journalise la cause ; la V3 la rend avec le message, comme EcritureCommandesWeb.EchecTechnique pour l'édition.
            await geste.Transaction.RollbackAsync(Point, ct);
            return $"{EchecTechniqueMail} ({e.Message})";
        }
    }

    /// <summary>Le message de la validation, et ce que dit le mail (Libelles.Mail_Demande, CommandesWebViewModel.cs:2416-2432, AdressesDuMail
    /// :2637-2641 : les adresses distinctes, jointes par « , »).</summary>
    internal static string Dire(string succes, IReadOnlyDictionary<string, Mail> mails, string? echecMail)
        => echecMail is not null ? $"{succes} {echecMail}"
           : mails.Count == 0 ? succes
           : MailDemande(succes, string.Join(", ", mails.Values.Select(m => m.Adresse).Distinct(StringComparer.OrdinalIgnoreCase)));

    // ------------------------------------------------------------------------------------------ « AUTRES INSCRIPTIONS »

    /// <summary>Le débiteur à l'adresse retenue, cette adresse, son nom, et s'il a des inscriptions commandées ailleurs.</summary>
    internal sealed record Debiteur(int? Id, int? Adresse, string? Nom, bool AutresInscriptions);

    /// <summary>
    /// RIG_RECH_LET.RecupListeInscriptions (EditionEtatEndettementRequi.cs:93-119) : les inscriptions en vigueur aujourd'hui de
    /// l'entreprise ; celles de l'adresse retenue (le siège) donnent le débiteur ; une d'un type commandé à une autre adresse, et pas déjà à
    /// l'adresse retenue, pose AUTRES INSCRIPTIONS.
    /// </summary>
    internal static async Task<Debiteur> DebiteurAsync(GesteEnCours geste, int entreprise, IReadOnlyList<string> types, CancellationToken ct,
                                                         int? adresseCommandee = null)
    {
        Task<SqlDataReader> lire(string sql, params SqlParameter[] p) => geste.LireAsync(sql, ct, p);
        var tables = await TablesAsync(lire, ct);
        int? adresse;
        await using (var r = await lire("SELECT IdAdresse FROM rcs.Identite WHERE Id = @e", new SqlParameter("@e", entreprise)))
            adresse = adresseCommandee ?? (await r.ReadAsync(ct) && r["IdAdresse"] is int a ? a : null);
        if (!tables.Contains("DEBITEUR_END")) return new(null, adresse, null, false);
        var radiation = tables.Contains("RADIATION_TOTALE")
            ? "AND NOT EXISTS (SELECT 1 FROM v2.RADIATION_TOTALE AS x WHERE x.RDTTL_ID_INSCR = i.Id AND x.RDTTL_DATE_RADIATION <= @maintenant)" : "";
        var enVigueur = new List<(int Debiteur, int? Adresse, string? Denomination, string? Designation, string Numero, string Type)>();
        await using (var r = await lire($"""
            SELECT b.DBEND_ID_DBEND, b.DBEND_ID_ADRBS, b.DBEND_DENOMINATION, b.DBEND_DESIGNATION, i.NumeroInscription, i.TypeInscription
            FROM v2.DEBITEUR_END AS b JOIN rec.Inscription AS i ON i.Id = b.DBEND_ID_INSCR
            WHERE {PersonnesRcs.MemePersonne("b.DBEND_ID_RPRTR", "@e")} AND i.DateDiffusion <= @maintenant AND (i.DatePeremption IS NULL OR i.DatePeremption >= @maintenant)
              {radiation}
            ORDER BY i.NumeroInscription, b.DBEND_ID_DBEND
            """, new SqlParameter("@e", entreprise), new SqlParameter("@maintenant", geste.Maintenant)))
            while (await r.ReadAsync(ct))
                enVigueur.Add((Convert.ToInt32(r["DBEND_ID_DBEND"], CultureInfo.InvariantCulture), r["DBEND_ID_ADRBS"] as int?,
                               r["DBEND_DENOMINATION"] as string, r["DBEND_DESIGNATION"] as string, FormeLigne.Texte(r, "NumeroInscription"),
                               FormeLigne.Texte(r, "TypeInscription").Trim()));
        var aLAdresse = enVigueur.Where(i => adresse is { } a && i.Adresse == a).ToList();
        var numeros = aLAdresse.Select(i => i.Numero).ToHashSet(StringComparer.Ordinal);
        var ailleurs = enVigueur.Any(i => i.Adresse != adresse && !numeros.Contains(i.Numero) && types.Contains(i.Type, StringComparer.OrdinalIgnoreCase));
        var premier = aLAdresse.FirstOrDefault();
        // DebiteurEnd.DenoOuDesi : la dénomination prime sur la désignation.
        var nom = aLAdresse.Count == 0 ? null : !string.IsNullOrEmpty(premier.Denomination) ? premier.Denomination : premier.Designation;
        return new(aLAdresse.Count == 0 ? null : premier.Debiteur, adresse, nom, ailleurs);
    }

    // ------------------------------------------------------------------------------------------ « Garder par défaut »

    /// <summary>Le geste « Garder par défaut » (POST RoutesEnvoisCommandesWeb.GarderImprimante).</summary>
    public static async Task<IssueGeste> GarderAsync(GesteEnCours geste, CancellationToken ct)
    {
        var imprimante = geste.Demande.Valeurs.GetValueOrDefault(RoutesEnvoisCommandesWeb.ChampImprimante) ?? "";
        Task<SqlDataReader> lire(string sql, params SqlParameter[] p) => geste.LireAsync(sql, ct, p);
        if (string.IsNullOrWhiteSpace(imprimante) || !await DeclareeAsync(lire, await TablesAsync(lire, ct), imprimante, ct))
            return IssueGeste.Refuser(ImprimanteNonDeclaree(imprimante));
        return await geste.ModifierReglageAsync(ParametreImprimante, imprimante, ct) switch
        {
            ReglageEcrit.Modifie m => IssueGeste.Ecrit(ImprimanteEnregistree(imprimante), [ParametreImprimante], m.Trace),
            ReglageEcrit.TropLong t => IssueGeste.Refuser(t.Motif),
            _ => IssueGeste.Refuser(ReglageImprimanteAbsent),
        };
    }
}
