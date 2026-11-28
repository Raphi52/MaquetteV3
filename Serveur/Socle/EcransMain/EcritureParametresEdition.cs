using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Edition des maquettes » (PROC_EDIT_MAQUETTE, écran fait main web/src/ecrans/EcranMaquettesEdition.tsx) : les gestes sur UN
/// paramètre d'édition, ENREGISTRER ses champs changés et le SUPPRIMER, comme les boutons Valider et Supprimer d'OPE_PARAM_EDT_MAJ de
/// RIG v2. Joués par la route POST RoutesMaquettesEdition.Parametre (ModuleEcransMain) dans la transaction et le journal des gestes
/// du socle (EcrivainsEcrans.JouerAsync, sa version pour un écran fait main) : mêmes gardes d'écriture (v2.* seulement). Plan « RIG v3
/// 100 % fonctionnel », lot 15, 27/11/2026 ; les champs à listes, la requête et les autres paramètres : plan « RIG v3 complet », lot 20,
/// 28/11/2026. Les lignes et les listes : LectureMaquettesEdition.cs.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_EDIT_MAQUETTE\PARAMETRE_EDITION\OPE_PARAM_EDT_MAJ.cs) :
///   SUPPRIMER (Supprimer, :529-541) : bouton ouvert au seul agent d'Amitel (enableSupp, :111) ; CanSupp (:259-307) refuse un code
///     encore employé, dans cet ordre et au premier trouvé : un code événement (CEP_EDITION.CEPED_CODE_EDITION, CepEdition.cs:32-34),
///     un ULT de processus (ADAPTATEUR_ULT « ADPUL_CODE = 'EDITPARAM' AND ADPUL_VALEUR_DEFAUT LIKE code », AdaptateurUlt.cs:117-121),
///     le paramétrage Vidiged (VIDIGED_PARAMETRAGE.VGPRM_PARAMETRE_EDITION_CFEC sans casse, VidigedParametrage.cs:86-88), un type de
///     décision (TYPE_DECISION.R_TYPEDECISI_PARAMETRE_EDITION, TYPE_DECISION.cs:167-172), un courrier judiciaire
///     (COURRIER_JUDICIAIRE.COUJU_CODE_PRMED, CourrierJudiciaire.cs:30-32), chacun à son message ; sinon, après « Etes-vous sûr…
///     (:535, la confirmation de l'écran), ParametreEdition.Delete = « DELETE FROM PARAMETRE_EDITION WHERE PRMED_CODE = … »
///     (SqlBase.RequeteDelete, RigTools\SQL\SqlBase.cs:498-500).
///   ENREGISTRER (Valider, :494-527) : les contrôles de DoVerifier (:309-327) -- EDIT_LDEC sans DECISION_JUD, nombre d'exemplaires
///     au moins 1, à 1 si le lot ou le lot LRAR est une file d'Amitel (Lot.IsFileAmitel : LOT_NOM commence par « AMI »,
///     RigMetier\Edition\Lot.cs:40-44, le lot lu dans LOT comme la liste ComboBoxLot) -- et les champs obligatoires du formulaire
///     (MetierObligatoire, OPE_PARAM_EDT_MAJ.Designer.cs:226-236 : « Libellé paramètre édition », 100 caractères au plus, et
///     « Nb exemplaires » ; :391, :401 : « Code entité source » et « Code processus », sauf pour une maquette CRYSTAL, ASPOSE ou EXCEL,
///     où LinkDonnees les VIDE et les met en lecture, :126-138) ; un formulaire en lecture seule pour une maquette REDA ou inconnue
///     (:210) ; la case « Garder edition lot 1 » montrée au seul agent d'Amitel, pour une génération FUSION_RIG (:140-141).
///   LES CHAMPS À LISTES (lot 20) : Imprimante, Type papier, Lot, Lot LRAR, Lot ILRAR, « Lot si boite interne greffe et impr. Amitel »,
///     Nature de l'édition, Code processus, Code entité source (Designer :303-422, leurs listes : LectureMaquettesEdition.ListesAsync).
///     Une valeur hors de sa liste n'est pas bloquée par RIG v2 : toutes ces listes ont MetierValeurInexistanteErreur = false, d'où un
///     simple avertissement « Valeur inexistante » (RigAutomate\ULT\Ult_ComboBox.cs:343-353) : le geste l'écrit et le dit dans son
///     message. Leurs règles : changer d'imprimante recharge les papiers de cette imprimante, et un papier qui n'y est plus est vidé
///     avec l'avertissement « Le type papier selectionné (…) auparavant n'est pas disponible avec cette imprimante » (:411-420) ;
///     changer de lot rend le lot de substitution saisissable pour une file d'Amitel hors EDIT_DJ et EDIT_DJPR, sinon le VIDE et le
///     met en lecture (:422-430 ; lecture au départ, Designer :333) ; changer de code processus pose son code entité source (:433-478) ;
///     un code processus changé sur une maquette qui a plusieurs paramètres est recopié, avec son entité source, sur les autres
///     (Valider :505-507, Maquette.SetCodeProcessus, RigMetier\Maquette\Maquette.cs:226-233), avec le message d'information de RIG v2 ;
///     la question « Un autre paramètre édition de la maquette dispose d'un code processus différent… Voulez-vous continuer ? »
///     (:508-513) est posée par l'écran avant l'envoi (Non : rien n'est envoyé). La « Requête SQL » ne se montre que pour une
///     génération REPORT_SQL (:146). Les « Autres paramètres » ne se saisissent que pour un agent d'Amitel (:208) : chaque ligne
///     « CLE=valeur » à un seul « = » pose sa clé dans le XML, aucune n'est retirée (SaveAutresParametres, :343-354) ; une clé d'un
///     champ du formulaire (:181-201) ou d'une colonne (ParametreEdition.cs:270-300) est réécrite depuis sa colonne par la sauvegarde
///     de RIG v2 (UpdateListeParametre, :435-469) : elle n'est pas enregistrée, et le message la nomme.
///   L'ÉCRITURE : ParametreEdition.Sauve -- RequeteSauve (RigMetier\Edition\ParametreEdition.cs:473-479) écrit les COLONNES et, avant
///     elles, leur copie dans le XML PRMED_LISTE (UpdateListeParametre, :435-469 : une case en « 1 » / « 0 », un nombre ou un texte en
///     texte, une colonne vide retire sa clé). Ce XML compte : au chargement, RIG v2 recopie chacune de ses clés connues PAR-DESSUS la
///     colonne (_PostLoadDr -> _UpdateChampsFromXml, :21-24, :312-421). Une colonne changée sans son attribut serait donc défaite par la
///     V2 à sa prochaine lecture : la V3 change les deux. LIBELLE, que la V2 lit dans le XML mais ne réécrit jamais (:443, « on le gere
///     en lecture »), en est retiré quand le libellé change, comme le fait une sauvegarde V2 ; GARDER_EDITION_LOT1, LOT_SUBSTITUTION,
///     NATURE_EDITION et REQUETE_SQL, hors de la liste des clés (:270-300), restent des colonnes seules.
/// NON REPRIS (nommés) : AJOUTER et DUPLIQUER (un code neuf, LinkDonnees :111-131, Dupliquer :482-492 : le code d'un paramètre
/// existant est caché, :122, il ne se change donc pas), EXPORT (fichier SQL ou XML sur le poste, :378-404, agent d'Amitel), les champs
/// Maquette, Libellé document, Type de document, Type de document (coffre-fort / Tribunal Digital), Lot LR et Lot ILR, que l'écran de
/// la V3 ne montre pas. La sauvegarde V2 réécrit aussi tout le XML (ménage des clés lues, CODE_DOCUMENT corrigé…) : la V3 n'y touche
/// qu'aux clés changées. TRACE : famille « reglage », « a modifie » / « a supprime ».
/// fix-ok: pas un correctif à l'aveugle -- le lot 20 AJOUTE les champs que le lot 14 refusait (« Imprimante » ne s'enregistre pas
/// encore, banc EcransMain Lot15.cs, mesuré le 28/11/2026) ; les retouches suivantes rangent cet ajout (listes lues à la demande,
/// nom de clé vérifié avant l'écriture du XML, message des clés réécrites).
/// </summary>
public static class EcritureParametresEdition
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Edition des maquettes";

    // Les champs, sous le titre de leur contrôle dans RIG v2 (MetierTitre, OPE_PARAM_EDT_MAJ.Designer.cs) : les clés des Valeurs du geste.
    public const string ChampLibelle = "Libellé paramètre édition";
    public const string ChampExemplaires = "Nb exemplaires";
    public const string ChampRectoVerso = "Recto/Verso";
    public const string ChampAgrafage = "Agrafage";
    public const string ChampAffichage = "Affichage avant impression";
    public const string ChampNonModifiable = "Doc non modifiable";
    public const string ChampImpression = "Impression";
    public const string ChampGarderLot1 = "Garder edition lot 1";
    public const string ChampImprimante = "Imprimante";
    public const string ChampTypePapier = "Type papier";
    public const string ChampLot = "Lot";
    public const string ChampLotLrar = "Lot LRAR";
    public const string ChampLotIlrar = "Lot ILRAR";
    public const string ChampLotSubstitution = "Lot si boite interne greffe et impr. Amitel";
    public const string ChampNature = "Nature de l'édition";
    public const string ChampProcessus = "Code processus";
    public const string ChampEntiteSource = "Code entité source";
    public const string ChampRequeteSql = "Requête SQL";
    public const string ChampAutresParametres = "Autres paramètres (1 paramètre maximum par ligne)";

    /// <summary>Une case du formulaire : son titre, sa colonne et sa clé du XML PRMED_LISTE (null : colonne seule).</summary>
    private sealed record Case(string Champ, string Colonne, string? CleXml);

    private static readonly Case[] Cases =
    [
        new(ChampRectoVerso, "PRMED_RECTO_VERSO", "RECTO_VERSO"),
        new(ChampAgrafage, "PRMED_AGRAFAGE", "AGRAFAGE"),
        new(ChampAffichage, "PRMED_AFFICHER_AVANT_IMPRESSION", "AFFICHER_AVANT_IMPRESSION"),
        new(ChampNonModifiable, "PRMED_READ_ONLY", "READ_ONLY"),
        new(ChampImpression, "PRMED_IMPRESSION", "IMPRESSION"),
        new(ChampGarderLot1, "PRMED_GARDER_EDITION_LOT1", null),
    ];

    /// <summary>Un champ texte ou à liste : titre, colonne, clé du XML (null : colonne seule), taille de la colonne dans RIG_DEV (-1 : max).</summary>
    private sealed record Texte(string Champ, string Colonne, string? CleXml, int Taille);

    private static readonly Texte[] Textes =
    [
        new(ChampImprimante, "PRMED_IMPRIMANTE", "IMPRIMANTE", 50),
        new(ChampTypePapier, "PRMED_TYPE_PAPIER", "TYPE_PAPIER", 30),
        new(ChampLot, "PRMED_LOT", "LOT", 30),
        new(ChampLotLrar, "PRMED_LOT_LRAR", "LOT_LRAR", 30),
        new(ChampLotIlrar, "PRMED_LOT_ILRAR", "LOT_ILRAR", 30),
        new(ChampLotSubstitution, "PRMED_LOT_SUBSTITUTION", null, 30),
        new(ChampNature, "PRMED_NATURE_EDITION", null, 32),
        new(ChampProcessus, "PRMED_CODE_PROCESSUS", "CODE_PROCESSUS", 40),
        new(ChampEntiteSource, "PRMED_CODE_ENTITE_SOURCE", "CODE_ENTITE_SOURCE", 16),
        new(ChampRequeteSql, "PRMED_REQUETE_SQL", null, -1),
    ];

    /// <summary>Les clés du XML que la sauvegarde de RIG v2 réécrit depuis leur colonne (__TabAllParamCommun, ParametreEdition.cs:270-300).</summary>
    private static readonly HashSet<string> ClesDesColonnes = new(
        ["LIBELLE", "CODE_ENTITE_SOURCE", "CODE_PROCESSUS", "CODE_MAQUETTE", "IMPRIMANTE", "RECTO_VERSO", "TYPE_GENERATION", "NOMBRE_EXEMPLAIRES",
         "IMPRESSION", "AFFICHER_AVANT_IMPRESSION", "LIBELLE_DOCUMENT", "READ_ONLY", "AGRAFAGE", "TYPE_PAPIER", "LOT", "LOT_LR", "LOT_ILR", "LOT_ILRAR",
         "LOT_LRAR", "SQL", "NE_PAS_GENERER", "GROUPAGE_AUTOMATIQUE", "NON_SUPPRESSIBLE", "NUM_GROUPE_IMPRESSION", "TYPE_LR", "CODE_CFECP",
         "HAS_OBSERVATION", "TRIBUNAL_DIGITAL_NATURE_DOC"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Les maquettes dont le code processus et l'entité source sont vidés et en lecture (LinkDonnees, :126-132).</summary>
    private static readonly string[] SansProcessus = ["CRYSTAL", "ASPOSE", "EXCEL"];

    /// <summary>ComboBoxCodeProcess_ChangementValeur (:433-478) : l'entité source que pose un code processus.</summary>
    private static readonly Dictionary<string, string> EntiteDuProcessus = new(StringComparer.Ordinal)
    {
        ["EDIT_CAL"] = "EVT_PROC", ["EDIT_MESUR"] = "EVT_PROC", ["EDIT_EP"] = "EVT_PROC", ["EDIT_SURIP"] = "EVT_PROC", ["EDIT_EPIT"] = "EVT_PROC",
        ["EDIT_EPI"] = "EVT_PROC", ["EDIT_EPR"] = "EVT_PROC", ["EDIT_EPRI"] = "EVT_PROC", ["EDIT_PC"] = "PROC_COLL", ["EDIT_INS"] = "INSTANCE",
        ["EDIT_INSPR"] = "INSTANCE", ["EDIT_BODAC"] = "BODACC", ["EDIT_BODPR"] = "BODACC", ["EDIT_DEPOT"] = "DEPOT_PC", ["EDIT_DPTPR"] = "DEPOT_PC",
        ["EDIT_PUB"] = "PUBLICITE", ["EDIT_PUBPR"] = "PUBLICITE", ["EDIT_CJ"] = "CJ", ["EDIT_PRV"] = "PREVENTION", ["EDIT_CDIV"] = "DOSSIER_RCS",
        ["EDIT_DJ"] = "DECI_JUDICIAIRE", ["EDIT_DJPR"] = "DECI_JUDICIAIRE",
    };

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Enregistrer, TypeGeste.Supprimer];

    /// <summary>Joue le geste sur le paramètre Ids[0], pour un agent <paramref name="agentAmitel"/> ou du greffe.</summary>
    public static Task<IssueGeste> JouerAsync(GesteEnCours geste, bool agentAmitel, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Enregistrer => EnregistrerAsync(geste, agentAmitel, ct),
        TypeGeste.Supprimer => SupprimerAsync(geste, agentAmitel, ct),
        _ => throw new InvalidOperationException($"{Ecran} n'écrit pas le geste {geste.Demande.Type} (la route le refuse avant)."),
    };

    /// <summary>Ce que le geste lit du paramètre avant d'écrire.</summary>
    private sealed record Lu(string Code, string Libelle, int Exemplaires, string Maquette, string TypeGeneration, string TypeMaquette, string Liste,
                             Dictionary<string, bool> Cases, Dictionary<string, string> Textes);

    private static async Task<Lu?> LireAsync(GesteEnCours geste, bool agentAmitel, CancellationToken ct)
    {
        var code = geste.Demande.Ids.FirstOrDefault()?.Trim() ?? "";
        if (code.Length == 0) return null;
        // Les maquettes que l'agent voit (OPE_MAQUETTE.cs:81-84, les mêmes types que la lecture) : un paramètre hors d'elles n'est pas à
        // son écran. Les types sont des constantes, jamais une saisie.
        var types = string.Join(", ", (agentAmitel ? LectureMaquettesEdition.TypesAmitel : LectureMaquettesEdition.TypesGreffe).Select(t => $"'{t}'"));
        await using var r = await geste.LireAsync($"""
            SELECT p.PRMED_CODE, p.PRMED_LIBELLE, p.PRMED_NOMBRE_EXEMPLAIRES, p.PRMED_CODE_MAQUETTE, p.PRMED_TYPE_GENERATION, p.PRMED_LISTE,
                   q.MQTT_TYPE_MAQUETTE, {string.Join(", ", Cases.Select(c => "p." + c.Colonne).Concat(Textes.Select(t => "p." + t.Colonne)))}
            FROM v2.PARAMETRE_EDITION AS p WITH (UPDLOCK)
            INNER JOIN v2.MAQUETTE AS q ON q.MQTT_CODE_MAQUETTE = p.PRMED_CODE_MAQUETTE
            WHERE p.PRMED_CODE = @code AND q.MQTT_TYPE_MAQUETTE IN ({types})
            """, ct, new SqlParameter("@code", code));
        if (!await r.ReadAsync(ct)) return null;
        return new Lu(FormeLigne.Texte(r, "PRMED_CODE").Trim(), FormeLigne.Texte(r, "PRMED_LIBELLE"),
            r["PRMED_NOMBRE_EXEMPLAIRES"] is int n ? n : 0, FormeLigne.Texte(r, "PRMED_CODE_MAQUETTE").Trim(),
            FormeLigne.Texte(r, "PRMED_TYPE_GENERATION").Trim(), FormeLigne.Texte(r, "MQTT_TYPE_MAQUETTE").Trim(), FormeLigne.Texte(r, "PRMED_LISTE"),
            Cases.ToDictionary(c => c.Champ, c => r[c.Colonne] is true),
            Textes.ToDictionary(t => t.Champ, t => t.Champ == ChampRequeteSql ? FormeLigne.Texte(r, t.Colonne) : FormeLigne.Texte(r, t.Colonne).Trim()));
    }

    private static string Introuvable(GesteEnCours geste)
        => $"Paramètre d'édition introuvable dans la base du greffe ({geste.Demande.Ids.FirstOrDefault()}).";

    // ============================================================ SUPPRIMER (OPE_PARAM_EDT_MAJ.Supprimer, :529-541)

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, bool agentAmitel, CancellationToken ct)
    {
        // Le bouton n'est ouvert qu'à Amitel (:111) : la V2 n'a pas de message, le bouton est grisé. Ce refus le dit.
        if (!agentAmitel) return IssueGeste.Refuser("Seul un agent d'Amitel supprime un paramètre d'édition (RIG v2 : bouton Supprimer grisé pour le greffe).");
        if (await LireAsync(geste, agentAmitel, ct) is not { } p) return IssueGeste.Refuser(Introuvable(geste));
        if (await EmploiAsync(geste, p.Code, ct) is { } refus) return IssueGeste.Refuser(refus);
        await geste.EcrireAsync("DELETE FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @code", ct, new SqlParameter("@code", p.Code));
        return IssueGeste.Ecrit($"Paramètre d'édition {p.Code} supprimé.", [p.Code],
            new TraceGeste("reglage", $"le paramètre d'édition {p.Code}", p.Code, "a supprime",
                new Dictionary<string, string> { ["Libellé"] = p.Libelle, ["Type de maquette"] = p.TypeMaquette }, null));
    }

    /// <summary>CanSupp (:259-307) : le message du premier emploi trouvé, dans l'ordre de la V2 ; null si le code n'est employé nulle part.</summary>
    private static async Task<string?> EmploiAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var evenements = new List<string>();
        await using (var r = await geste.LireAsync("SELECT CEPED_CODE_EVE_PRO FROM v2.CEP_EDITION WHERE CEPED_CODE_EDITION = @code ORDER BY CEPED_ID_CEPED", ct,
                         new SqlParameter("@code", code)))
            while (await r.ReadAsync(ct)) evenements.Add(FormeLigne.Texte(r, "CEPED_CODE_EVE_PRO"));
        if (evenements.Count > 0)
        {
            // « (A - B - » privé de ses deux derniers caractères, puis « ) » : « (A - B ) », au caractère près (:268-274).
            var liste = "(" + string.Concat(evenements.Select(e => e + " - "));
            liste = liste.Remove(liste.Length - 2) + ")";
            return $"Le code param {code} est lié aux évènements suivants : {liste}.{Environment.NewLine}" +
                   "Vous devez supprimer le ou les liens dans la table CODE_EVE_PRO de l'outil des tables de référence.";
        }
        if (await ExisteAsync(geste, "SELECT 1 FROM v2.ADAPTATEUR_ULT WHERE ADPUL_CODE = 'EDITPARAM' AND ADPUL_VALEUR_DEFAUT LIKE @code", code, ct))
            return $"Le code param {code} est utilisé dans les processus.{Environment.NewLine}Vous ne pouvez pas le supprimer.";
        if (await ExisteAsync(geste, "SELECT 1 FROM v2.VIDIGED_PARAMETRAGE WHERE UPPER(VGPRM_PARAMETRE_EDITION_CFEC) = UPPER(@code)", code, ct))
            return $"Le code param {code} est utilisé dans le paramétrage de vidiged.{Environment.NewLine}Vous ne pouvez pas le supprimer.";
        if (await ExisteAsync(geste, "SELECT 1 FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_PARAMETRE_EDITION = @code", code, ct))
            return $"Le code param {code} est utilisé dans les types decisions.{Environment.NewLine}Vous ne pouvez pas le supprimer.";
        if (await ExisteAsync(geste, "SELECT 1 FROM v2.COURRIER_JUDICIAIRE WHERE COUJU_CODE_PRMED = @code", code, ct))
            return $"Le code param {code} est utilisé dans les courriers judiciaires.{Environment.NewLine}Vous ne pouvez pas le supprimer.";
        return null;
    }

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string sql, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@code", code));
        return await r.ReadAsync(ct);
    }

    // ============================================================ ENREGISTRER (OPE_PARAM_EDT_MAJ.Valider, :494-527)

    private static async Task<IssueGeste> EnregistrerAsync(GesteEnCours geste, bool agentAmitel, CancellationToken ct)
    {
        if (await LireAsync(geste, agentAmitel, ct) is not { } p) return IssueGeste.Refuser(Introuvable(geste));
        string? Saisi(string champ) => geste.Demande.Valeurs.TryGetValue(champ, out var v) ? v : null;

        // Un champ que la V3 n'écrit pas n'est pas avalé en silence : le geste le refuse en le nommant.
        var connus = new HashSet<string>([ChampLibelle, ChampExemplaires, ChampAutresParametres, .. Cases.Select(c => c.Champ), .. Textes.Select(t => t.Champ)],
            StringComparer.Ordinal);
        if (geste.Demande.Valeurs.Keys.FirstOrDefault(k => !connus.Contains(k)) is { } inconnu)
            return IssueGeste.Refuser($"« {inconnu} » ne s'enregistre pas encore dans RIG v3 : rien n'est enregistré.");
        // :210 -- le formulaire d'une maquette REDA (ou de type inconnu, que LireAsync n'ouvre pas) est en lecture seule ; la V2 n'a pas
        // de message, rien ne s'y saisit.
        if (p.TypeMaquette == "REDA")
            return IssueGeste.Refuser("Les paramètres d'une maquette REDA se lisent sans se modifier (RIG v2 : formulaire en lecture seule).");

        var libelle = Saisi(ChampLibelle) is { } l ? l.Trim() : p.Libelle;
        if (libelle.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ChampLibelle));
        if (libelle.Length > 100) return IssueGeste.Refuser($"« {ChampLibelle} » : 100 caractères au plus.");

        var exemplaires = p.Exemplaires;
        if (Saisi(ChampExemplaires) is { } e)
        {
            // MetierRegExSaisie « [0-9] » (Designer :237) : des chiffres seuls ; vide = obligatoire.
            if (e.Trim().Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ChampExemplaires));
            if (!e.Trim().All(char.IsAsciiDigit) || !int.TryParse(e.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out exemplaires))
                return IssueGeste.Refuser($"« {ChampExemplaires} » : des chiffres seuls ({e.Trim()}).");
        }
        var cases = new Dictionary<string, bool>(p.Cases, StringComparer.Ordinal);
        foreach (var c in Cases)
            if (Saisi(c.Champ) is { } v) cases[c.Champ] = Coche(v);
        // :140-141 -- la case n'est montrée qu'à Amitel, pour une fusion RIG : ailleurs elle ne change pas.
        if (cases[ChampGarderLot1] != p.Cases[ChampGarderLot1] && !(agentAmitel && p.TypeGeneration == "FUSION_RIG"))
            return IssueGeste.Refuser($"« {ChampGarderLot1} » ne se montre qu'à un agent d'Amitel, pour une génération FUSION_RIG (RIG v2) : rien n'est enregistré.");

        // ---- Les champs texte et à listes (lot 20), dans l'ordre où l'agent de RIG v2 les remplit.
        var textes = new Dictionary<string, string>(p.Textes, StringComparer.Ordinal);
        foreach (var t in Textes)
        {
            if (Saisi(t.Champ) is not { } v) continue;
            var valeur = t.Champ == ChampRequeteSql ? v : v.Trim();
            if (t.Taille > 0 && valeur.Length > t.Taille) return IssueGeste.Refuser($"« {t.Champ} » : {t.Taille} caractères au plus.");
            textes[t.Champ] = valeur;
        }
        bool Change(string champ) => textes[champ] != p.Textes[champ];
        var avertissements = new List<string>();

        // :146 -- la requête ne se montre que pour une génération REPORT_SQL.
        if (Change(ChampRequeteSql) && p.TypeGeneration != "REPORT_SQL")
            return IssueGeste.Refuser($"« {ChampRequeteSql} » ne se montre que pour une génération REPORT_SQL (RIG v2) : rien n'est enregistré.");

        // :126-138 -- maquette CRYSTAL, ASPOSE ou EXCEL : code processus et entité source vidés, en lecture ; ailleurs, ils sont obligatoires
        // et un code processus changé pose son entité source (:433-478), que l'agent peut ensuite changer.
        var sansProcessus = SansProcessus.Contains(p.TypeMaquette, StringComparer.Ordinal);
        if (sansProcessus)
        {
            foreach (var champ in new[] { ChampProcessus, ChampEntiteSource })
                if (Change(champ) && textes[champ].Length > 0)
                    return IssueGeste.Refuser($"« {champ} » se vide et se lit sans se saisir pour une maquette {p.TypeMaquette} (RIG v2) : rien n'est enregistré.");
            (textes[ChampProcessus], textes[ChampEntiteSource]) = ("", "");
        }
        else
        {
            if (Change(ChampProcessus) && Saisi(ChampEntiteSource) is null && EntiteDuProcessus.TryGetValue(textes[ChampProcessus], out var entite))
                textes[ChampEntiteSource] = entite;
            if (textes[ChampProcessus].Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ChampProcessus));
            if (textes[ChampEntiteSource].Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(ChampEntiteSource));
        }

        // Les listes ne se lisent que si un champ à liste change (un libellé ou une case n'en a pas besoin).
        var listes = Textes.Any(t => t.Champ != ChampRequeteSql && Change(t.Champ))
            ? await LectureMaquettesEdition.ListesAsync((sql, t, prm) => geste.LireAsync(sql, t, prm), agentAmitel, ct)
            : ListesParametreEdition.Aucune;
        string[] Papiers(string imprimante) => imprimante.Length == 0
            ? [.. listes.PapiersSansImprimante.Select(c => c.Valeur)]
            : [.. listes.PapiersParImprimante.Where(x => x.Imprimante == imprimante).Select(x => x.Papier)];
        // :411-420 -- une autre imprimante : un papier gardé qui n'est pas dans ses bacs est vidé, avec l'avertissement de RIG v2.
        if (Change(ChampImprimante) && Saisi(ChampTypePapier) is null && textes[ChampTypePapier].Length > 0
            && !Papiers(textes[ChampImprimante]).Contains(textes[ChampTypePapier], StringComparer.Ordinal))
        {
            avertissements.Add($"Le type papier selectionné ({textes[ChampTypePapier]}) auparavant n'est pas disponible avec cette imprimante");
            textes[ChampTypePapier] = "";
        }

        // :422-430 -- le lot de substitution ne se saisit que derrière une file d'Amitel, hors EDIT_DJ et EDIT_DJPR ; un autre lot le vide.
        var substitutionSaisissable = await FileAmitelAsync(geste, textes[ChampLot], ct) && textes[ChampProcessus] is not ("EDIT_DJ" or "EDIT_DJPR");
        if (!substitutionSaisissable)
        {
            if (Saisi(ChampLotSubstitution) is not null && Change(ChampLotSubstitution) && textes[ChampLotSubstitution].Length > 0)
                return IssueGeste.Refuser($"« {ChampLotSubstitution} » ne se saisit que pour un lot de file d'Amitel, hors EDIT_DJ et EDIT_DJPR " +
                                          "(RIG v2) : rien n'est enregistré.");
            if (Change(ChampLot)) textes[ChampLotSubstitution] = "";
        }

        // Ult_ComboBox.cs:343-353 -- une valeur hors de sa liste : « Valeur inexistante », un avertissement (MetierValeurInexistanteErreur = false).
        // Le lot gardé reste dans sa liste (_AjouterFileAMICombobox, :64-76) : une valeur CHANGÉE en diffère, elle se cherche dans la liste seule.
        var hors = new List<string>();
        void Verifier(string champ, IEnumerable<string> liste)
        {
            if (Change(champ) && textes[champ].Length > 0 && !liste.Contains(textes[champ], StringComparer.Ordinal)) hors.Add($"{champ} ({textes[champ]})");
        }
        Verifier(ChampImprimante, listes.Imprimantes.Select(c => c.Valeur));
        Verifier(ChampTypePapier, Papiers(textes[ChampImprimante]));
        Verifier(ChampLot, listes.Lots.Select(c => c.Valeur));
        Verifier(ChampLotLrar, listes.Lots.Select(c => c.Valeur));
        Verifier(ChampLotIlrar, listes.Lots.Select(c => c.Valeur));
        Verifier(ChampLotSubstitution, listes.LotsSubstitution.Select(c => c.Valeur));
        Verifier(ChampNature, listes.Natures.Select(c => c.Valeur));
        Verifier(ChampProcessus, listes.Processus.Select(c => c.Valeur));
        Verifier(ChampEntiteSource, listes.Entites.Select(c => c.Valeur));
        if (hors.Count > 0) avertissements.Add($"Valeur inexistante : {string.Join(", ", hors)}");

        // DoVerifier (:309-327), sur les valeurs que la V2 aurait à l'écran.
        if (textes[ChampProcessus] == "EDIT_LDEC" && textes[ChampEntiteSource] != "DECISION_JUD")
            return IssueGeste.Refuser("Si vous saisissez EDIT_LDEC en code processus vous devez saisir DECISION_JUD en code entité source.");
        if (exemplaires < 1) return IssueGeste.Refuser("Le nombre d'exemplaires est obligatoire.");
        if (exemplaires != 1 && (await FileAmitelAsync(geste, textes[ChampLot], ct) || await FileAmitelAsync(geste, textes[ChampLotLrar], ct)))
            return IssueGeste.Refuser("Le nombre d'exemplaires doit être à 1 si on veut imprimer à AMITEL. Pensez à prévenir le greffe.");

        // :516, :343-354 -- les autres paramètres, pour Amitel (:208) : une ligne « CLE=valeur » à un seul « = » pose sa clé ; une clé d'un champ
        // ou d'une colonne est réécrite depuis sa colonne par la sauvegarde de RIG v2 (:435-469) : elle n'est pas enregistrée.
        var xml = new Dictionary<string, string?>(StringComparer.Ordinal);
        var autresAvant = LectureMaquettesEdition.AutresParametres(p.Liste).ToDictionary(a => a.Cle, a => a.Valeur, StringComparer.OrdinalIgnoreCase);
        var autresPoses = new List<string>();
        var autresIgnores = new List<string>();
        if (Saisi(ChampAutresParametres) is { } autres)
        {
            foreach (var ligne in autres.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries).Where(x => x.Count(ch => ch == '=') == 1))
            {
                var cle = ligne[..ligne.IndexOf('=')].Trim();
                var valeur = ligne[(ligne.IndexOf('=') + 1)..].Trim();
                if (cle.Length == 0) continue;
                if (LectureMaquettesEdition.ClesDuFormulaire.Contains(cle) || ClesDesColonnes.Contains(cle)) { autresIgnores.Add(cle); continue; }
                // Une clé devient un attribut du XML : un nom qui n'en est pas un (une espace…) rendrait PRMED_LISTE illisible.
                try { XmlConvert.VerifyName(cle); }
                catch (XmlException) { return IssueGeste.Refuser($"« {ChampAutresParametres} » : « {cle} » n'est pas un nom de clé : rien n'est enregistré."); }
                if (autresAvant.TryGetValue(cle, out var avant) && avant == valeur) continue;
                xml[cle] = valeur;
                autresPoses.Add($"{cle}={valeur}");
            }
            if (autresPoses.Count > 0 && !agentAmitel)
                return IssueGeste.Refuser($"« {ChampAutresParametres} » se lisent sans se saisir pour un agent du greffe (RIG v2 : saisie réservée à Amitel) : " +
                                          "rien n'est enregistré.");
        }

        // Ce qui change, colonne et clé du XML.
        var avantTrace = new Dictionary<string, string>(StringComparer.Ordinal);
        var apresTrace = new Dictionary<string, string>(StringComparer.Ordinal);
        var colonnes = new List<(string Colonne, object Valeur)>();
        if (libelle != p.Libelle)
        {
            (avantTrace[ChampLibelle], apresTrace[ChampLibelle]) = (p.Libelle, libelle);
            colonnes.Add(("PRMED_LIBELLE", libelle));
            xml["LIBELLE"] = null;   // lue par la V2 par-dessus la colonne, jamais réécrite (:443) : retirée, comme une sauvegarde V2
        }
        if (exemplaires != p.Exemplaires)
        {
            (avantTrace[ChampExemplaires], apresTrace[ChampExemplaires]) = (p.Exemplaires.ToString(CultureInfo.InvariantCulture), exemplaires.ToString(CultureInfo.InvariantCulture));
            colonnes.Add(("PRMED_NOMBRE_EXEMPLAIRES", exemplaires));
            xml["NOMBRE_EXEMPLAIRES"] = exemplaires.ToString(CultureInfo.InvariantCulture);
        }
        foreach (var c in Cases.Where(c => cases[c.Champ] != p.Cases[c.Champ]))
        {
            (avantTrace[c.Champ], apresTrace[c.Champ]) = (p.Cases[c.Champ] ? "Oui" : "Non", cases[c.Champ] ? "Oui" : "Non");
            colonnes.Add((c.Colonne, cases[c.Champ]));
            if (c.CleXml is { } cle) xml[cle] = cases[c.Champ] ? "1" : "0";
        }
        foreach (var t in Textes.Where(t => Change(t.Champ)))
        {
            (avantTrace[t.Champ], apresTrace[t.Champ]) = (p.Textes[t.Champ], textes[t.Champ]);
            // Une liste vidée : la colonne à NULL et sa clé retirée du XML (UpdateListeParametre, :460-461).
            colonnes.Add((t.Colonne, textes[t.Champ].Length == 0 ? DBNull.Value : textes[t.Champ]));
            if (t.CleXml is { } cle) xml[cle] = textes[t.Champ].Length == 0 ? null : textes[t.Champ];
        }
        if (autresPoses.Count > 0)
            (avantTrace[ChampAutresParametres], apresTrace[ChampAutresParametres]) =
                (string.Join(" ; ", autresAvant.Select(a => $"{a.Key}={a.Value}")), string.Join(" ; ", autresPoses));
        if (colonnes.Count == 0 && autresPoses.Count == 0)
            return IssueGeste.Refuser($"Paramètre d'édition {p.Code} : aucun champ n'a changé, rien n'est enregistré." +
                                      (autresIgnores.Count > 0 ? $" {Ignores(autresIgnores)}" : ""));

        await MettreAJourAsync(geste, p.Code, p.Liste, colonnes, xml, ct);

        // Valider (:505-507) : un code processus changé sur une maquette qui a plusieurs paramètres est recopié, avec l'entité source, sur les autres.
        var message = $"Paramètre d'édition {p.Code} enregistré.";
        var recopies = new List<string>();
        if (Change(ChampProcessus))
        {
            var autresParametres = new List<(string Code, string Liste)>();
            await using (var r = await geste.LireAsync("""
                SELECT PRMED_CODE, PRMED_LISTE FROM v2.PARAMETRE_EDITION WITH (UPDLOCK)
                WHERE PRMED_CODE_MAQUETTE = @maquette AND PRMED_CODE <> @code ORDER BY PRMED_CODE
                """, ct, new SqlParameter("@maquette", p.Maquette), new SqlParameter("@code", p.Code)))
                while (await r.ReadAsync(ct)) autresParametres.Add((FormeLigne.Texte(r, "PRMED_CODE").Trim(), FormeLigne.Texte(r, "PRMED_LISTE")));
            foreach (var (code, liste) in autresParametres)
            {
                await MettreAJourAsync(geste, code, liste,
                    [("PRMED_CODE_PROCESSUS", Nul(textes[ChampProcessus])), ("PRMED_CODE_ENTITE_SOURCE", Nul(textes[ChampEntiteSource]))],
                    new Dictionary<string, string?>(StringComparer.Ordinal)
                    {
                        ["CODE_PROCESSUS"] = textes[ChampProcessus].Length == 0 ? null : textes[ChampProcessus],
                        ["CODE_ENTITE_SOURCE"] = textes[ChampEntiteSource].Length == 0 ? null : textes[ChampEntiteSource],
                    }, ct);
                recopies.Add(code);
            }
            if (recopies.Count > 0)
            {
                message += " Vous avez modifié le code processus, l'ensemble des paramètres éditions liés à cette maquette seront impactés de la même manière.";
                apresTrace["Paramètres de la maquette recopiés"] = string.Join(", ", recopies);
            }
        }
        foreach (var a in avertissements) message += $" {a}.";
        if (autresIgnores.Count > 0) message += $" {Ignores(autresIgnores)}";
        return IssueGeste.Ecrit(message, [p.Code, .. recopies],
            new TraceGeste("reglage", $"le paramètre d'édition {p.Code}", p.Code, "a modifie", avantTrace, apresTrace));
    }

    private static object Nul(string valeur) => valeur.Length == 0 ? DBNull.Value : valeur;

    private static string Ignores(List<string> cles) => cles.Count == 1
        ? $"Autres paramètres : {cles[0]} se réécrit depuis son champ dans RIG v2, elle n'est pas enregistrée."
        : $"Autres paramètres : {string.Join(", ", cles)} se réécrivent depuis leur champ dans RIG v2, elles ne sont pas enregistrées.";

    /// <summary>Les colonnes changées d'un paramètre et, s'il change, son XML PRMED_LISTE (<see cref="AvecCles"/>).</summary>
    private static async Task MettreAJourAsync(GesteEnCours geste, string code, string listeLue, List<(string Colonne, object Valeur)> colonnes,
                                               IReadOnlyDictionary<string, string?> xml, CancellationToken ct)
    {
        var liste = AvecCles(listeLue, xml);
        var parametres = colonnes.Select((c, i) => new SqlParameter($"@v{i}", c.Valeur)).ToList();
        parametres.Add(new SqlParameter("@code", code));
        var miseAJour = colonnes.Select((c, i) => $"{c.Colonne} = @v{i}").ToList();
        if (liste != listeLue)
        {
            miseAJour.Add("PRMED_LISTE = @liste");
            parametres.Add(new SqlParameter("@liste", System.Data.SqlDbType.VarChar, 4000) { Value = liste });
        }
        if (miseAJour.Count == 0) return;
        await geste.EcrireAsync($"UPDATE v2.PARAMETRE_EDITION SET {string.Join(", ", miseAJour)} WHERE PRMED_CODE = @code", ct, [.. parametres]);
    }

    private static bool Coche(string valeur) => valeur.Trim().ToLowerInvariant() is "oui" or "true" or "1";

    /// <summary>Lot.IsFileAmitel (Lot.cs:40-44) du lot <paramref name="nom"/> lu dans LOT, comme la liste ComboBoxLot : faux sans lot.</summary>
    private static async Task<bool> FileAmitelAsync(GesteEnCours geste, string nom, CancellationToken ct)
    {
        if (nom.Length == 0) return false;
        await using var r = await geste.LireAsync("SELECT LOT_NOM FROM v2.LOT WHERE LOT_NOM = @nom", ct, new SqlParameter("@nom", nom));
        return await r.ReadAsync(ct) && LectureMaquettesEdition.EstFileAmitel(FormeLigne.Texte(r, "LOT_NOM"));
    }

    /// <summary>
    /// Le XML PRMED_LISTE (« &lt;PARAMETRES CLE="valeur" … /&gt; », AmiSystem.ListeParametre.GetXmlParametre, ListeParametre.cs:310-330)
    /// avec <paramref name="cles"/> posées (null : retirée) : un attribut existant garde sa place, un nouveau va à la fin ; les autres ne
    /// bougent pas. Un XML vide ou illisible (la V2 l'ignore alors, SetXmlParametre :373-391) repart de « &lt;PARAMETRES /&gt; ».
    /// </summary>
    internal static string AvecCles(string liste, IReadOnlyDictionary<string, string?> cles)
    {
        XElement racine;
        try { racine = string.IsNullOrWhiteSpace(liste) ? new XElement("PARAMETRES") : XElement.Parse(liste); }
        catch (XmlException) { racine = new XElement("PARAMETRES"); }
        var avant = racine.ToString(SaveOptions.DisableFormatting);
        foreach (var (cle, valeur) in cles)
        {
            // Une cle de la V2 se compare sans casse (ListeParametre._ClefUpperKey) : l'attribut existant garde son nom.
            var attribut = racine.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, cle, StringComparison.OrdinalIgnoreCase));
            if (valeur is null) attribut?.Remove();
            else if (attribut is null) racine.Add(new XAttribute(cle, valeur));
            else attribut.Value = valeur;
        }
        var apres = racine.ToString(SaveOptions.DisableFormatting);
        // Rien de change : le texte d'origine reste tel quel (aucune reecriture de forme).
        if (apres == avant) return liste;
        return racine.HasAttributes || racine.HasElements ? apres : "";
    }
}
