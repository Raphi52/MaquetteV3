using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Edition des maquettes » (PROC_EDIT_MAQUETTE, web/src/ecrans/EcranMaquettesEdition.tsx) : les maquettes du greffe, leurs
/// paramètres d'édition et les tables liées à chacun, lus dans la base V3 (v2.MAQUETTE, v2.PARAMETRE_EDITION, v2.CEP_EDITION,
/// v2.CODE_EVE_PRO, v2.TYPE_DECISION, v2.VIDIGED_PARAMETRAGE, v2.ADAPTATEUR_ULT, v2.COURRIER_JUDICIAIRE recopiées). LECTURE SEULE
/// (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 15, 27/11/2026, sur la marche du lot 17.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL\Processus\PROC_EDIT_MAQUETTE ; Détail OPE de proc_edit_maquette.md, qui fait foi) :
///   - les maquettes : OPE_MAQUETTE._LoadDataMaquette (MAQUETTE\OPE_MAQUETTE.cs:80-85) charge les types RIG, CRYSTAL, ASPOSE pour un
///     agent du greffe, et en plus EXCEL, REDA, REDA_ENTETE_FIN pour un agent Amitel (Maquette.GetMaquettesFromTypes, RigMetier
///     Maquette\Maquette.cs:80-92 : « WHERE MQTT_TYPE_MAQUETTE IN (…) », sans tri -- ici l'ordre du code, la clé de MAQUETTE) ;
///     colonnes de la liste : code, libellé, type (OPE_MAQUETTE.cs:692-694) ;
///   - ses paramètres d'édition : Maquette.LstParametreEdition = PARAMETRE_EDITION dont PRMED_CODE_MAQUETTE vaut son code
///     (ParametreEdition.GetListeParametreEditionByParam, Edition\ParametreEdition.cs:139-152 ; l'« autocorrection » des lignes VB6
///     qui l'y précède ÉCRIT la colonne depuis PRMED_LISTE : non reprise, une lecture n'écrit pas) ; leurs champs : ceux
///     d'OPE_PARAM_EDT_MAJ (proc_edit_maquette.md:104-112, :296-316) ;
///   - les tables liées d'un paramètre : TableLiee.GetTableLiee (Classe\TableLiee.cs:94-111) -- CEP_EDITION.CEPED_CODE_EDITION
///     (CepEdition.cs:32-34, libellé R_CODEEVEPRO_DEVELOPPE_EDIT du code événement, :47-52), TYPE_DECISION.R_TYPEDECISI_PARAMETRE_EDITION
///     (TYPE_DECISION.cs:172), VIDIGED_PARAMETRAGE.VGPRM_PARAMETRE_EDITION_CFEC sans casse (VidigedParametrage.cs:86-88),
///     ADAPTATEUR_ULT « ADPUL_CODE = 'EDITPARAM' AND ADPUL_VALEUR_DEFAUT LIKE code » (AdaptateurUlt.cs:117-121),
///     COURRIER_JUDICIAIRE.COUJU_CODE_PRMED (CourrierJudiciaire.cs:30-32) ; dédoublonnées par code et libellé
///     (OPE_PARAM_EDT_TABLE_LIEE.cs:45-48) ;
///   - les LISTES du formulaire d'un paramètre (<see cref="ListesAsync"/>, plan « RIG v3 complet », lot 20, 28/11/2026), les requêtes des
///     listes de RIG v2 (Rig_Ult_Metier\COMBO\EDITION) : imprimantes (ULT_COMBO_IMPRIMANTE.cs:15-23), types de papier d'une imprimante,
///     ou sans imprimante NORMAL, SECURISE, LRAR et les autres bacs en lecture (ULT_COMBO_TYPE_PAPIER.cs:14-58), lots actifs hors lot direct,
///     CommandeWeb et Borne Accueil, files d'Amitel (« AMI… ») pour un agent d'Amitel seul et jamais en lot de substitution, un lot
///     « X_&lt;login&gt; » montré « X_USER » (ULT_COMBO_LOT.cs:27-58, Lot.GetListeLotActif Lot.cs:84-96, Designer :330), natures
///     (l'énumération ParametreEdition.eNatureEdition, ParametreEdition.cs:15, que ComboNatureEdition.cs:17-24 met en liste : pas de table),
///     codes processus des modèles DOC en moteur 2 ou 3, un modèle à l'état 3 en lecture (ULT_COMBO_PROCESSUS.cs:16-25), codes entité
///     source têtes de branche hors DECISION_JUD (ULT_COMBO_ENTITE.cs:15-24) ; et, par paramètre, son code entité source et ses
///     « Autres paramètres » (OPE_PARAM_EDT_MAJ.cs:180-207 : les clés de PRMED_LISTE hors des champs du formulaire, « CLE=valeur »).
///     fix-ok: pas un correctif à l'aveugle -- le lot 20 AJOUTE en trois endroits (en-tête, colonnes lues, listes) ce que le lot 14
///     nommait « listes de RIG v2 non reprises » (EcranMaquettesEdition.tsx:397, mesuré le 28/11/2026).
/// LES GESTES : ceux d'un PARAMÈTRE d'édition, Enregistrer et Supprimer, s'écrivent en base (EcritureParametresEdition.cs). Ceux d'une
/// MAQUETTE (Modifier, Dupliquer, Supprimer, Valider) ouvrent ou recopient son document Word en GED (OPE_MAQUETTE.cs:160-246,
/// PROC_MAJ_MAQ) ou reportent ses demandes d'édition (:379-458) ; ils restent à brancher avec la GED (compte rendu du lot 15).
/// </summary>
public static class LectureMaquettesEdition
{
    /// <summary>Au plus autant de maquettes (le plafond des écrans faits main).</summary>
    public const int Plafond = 500;

    /// <summary>Les types d'un agent du greffe, puis ceux d'un agent Amitel (OPE_MAQUETTE.cs:81-84).</summary>
    internal static readonly string[] TypesGreffe = ["RIG", "CRYSTAL", "ASPOSE"];
    internal static readonly string[] TypesAmitel = ["RIG", "CRYSTAL", "ASPOSE", "EXCEL", "REDA", "REDA_ENTETE_FIN"];

    private const string RequeteMaquettes = """
        SELECT TOP (@plafond) q.MQTT_CODE_MAQUETTE, q.MQTT_LIBELLE, q.MQTT_TYPE_MAQUETTE, q.MQTT_EXTENSION, q.MQTT_ENTETE_FORMAT_PLIEUSE,
               COUNT(*) OVER () AS Total
        FROM v2.MAQUETTE AS q
        WHERE q.MQTT_TYPE_MAQUETTE IN (/*types*/)
        ORDER BY q.MQTT_CODE_MAQUETTE
        """;

    // Les paramètres des maquettes lues (le même filtre que la première requête, sans plafond : un paramètre d'une maquette hors du
    // plafond est écarté au rangement).
    private const string RequeteParametres = """
        SELECT p.PRMED_CODE, p.PRMED_LIBELLE, p.PRMED_CODE_MAQUETTE, p.PRMED_CODE_PROCESSUS, p.PRMED_NATURE_EDITION, p.PRMED_IMPRIMANTE,
               p.PRMED_TYPE_PAPIER, p.PRMED_LOT, p.PRMED_LOT_LRAR, p.PRMED_LOT_ILRAR, p.PRMED_LOT_SUBSTITUTION, p.PRMED_NOMBRE_EXEMPLAIRES,
               p.PRMED_RECTO_VERSO, p.PRMED_AGRAFAGE, p.PRMED_AFFICHER_AVANT_IMPRESSION, p.PRMED_READ_ONLY, p.PRMED_IMPRESSION,
               p.PRMED_GARDER_EDITION_LOT1, p.PRMED_TYPE_GENERATION, p.PRMED_REQUETE_SQL, p.PRMED_CODE_ENTITE_SOURCE, p.PRMED_LISTE
        FROM v2.PARAMETRE_EDITION AS p
        INNER JOIN v2.MAQUETTE AS q ON q.MQTT_CODE_MAQUETTE = p.PRMED_CODE_MAQUETTE
        WHERE q.MQTT_TYPE_MAQUETTE IN (/*types*/)
        ORDER BY p.PRMED_CODE
        """;

    // Les tables liées de ces paramètres, une ligne par lien (Parametre, Code, Libelle, Type), dans l'ordre de TableLiee.GetTableLiee.
    private const string RequeteTablesLiees = """
        SELECT t.Parametre, t.Code, t.Libelle, t.Type FROM (
            SELECT c.CEPED_CODE_EDITION AS Parametre, c.CEPED_CODE_EVE_PRO AS Code, ISNULL(e.R_CODEEVEPRO_DEVELOPPE_EDIT, '') AS Libelle,
                   'CODE EVE PRO' AS Type, 1 AS Rang
            FROM v2.CEP_EDITION AS c LEFT JOIN v2.CODE_EVE_PRO AS e ON e.R_CODEEVEPRO_VALEUR = c.CEPED_CODE_EVE_PRO
            UNION ALL
            SELECT d.R_TYPEDECISI_PARAMETRE_EDITION, d.R_TYPEDECISI_VALEUR, ISNULL(d.R_TYPEDECISI_LIBELLE_ECRAN, ''), 'TYPE DECISION', 2
            FROM v2.TYPE_DECISION AS d
            UNION ALL
            SELECT v.VGPRM_PARAMETRE_EDITION_CFEC, v.VGPRM_CODE, ISNULL(v.VGPRM_LIBELLE, ''), 'VIDIGED PARAMETRAGE', 3
            FROM v2.VIDIGED_PARAMETRAGE AS v
            UNION ALL
            SELECT a.ADPUL_VALEUR_DEFAUT, a.ADPUL_CODE, ISNULL(a.ADPUL_LIBELLE, ''), 'ULT DE PROCESSUS', 4
            FROM v2.ADAPTATEUR_ULT AS a WHERE a.ADPUL_CODE = 'EDITPARAM'
            UNION ALL
            SELECT j.COUJU_CODE_PRMED, j.COUJU_CODE, ISNULL(j.COUJU_LIBELLE, ''), 'COURRIER JUDICIAIRE', 5
            FROM v2.COURRIER_JUDICIAIRE AS j
        ) AS t
        INNER JOIN v2.PARAMETRE_EDITION AS p ON (t.Rang = 4 AND t.Parametre LIKE p.PRMED_CODE)
                                             OR (t.Rang = 3 AND UPPER(t.Parametre) = UPPER(p.PRMED_CODE))
                                             OR (t.Rang IN (1, 2, 5) AND t.Parametre = p.PRMED_CODE)
        INNER JOIN v2.MAQUETTE AS q ON q.MQTT_CODE_MAQUETTE = p.PRMED_CODE_MAQUETTE
        WHERE q.MQTT_TYPE_MAQUETTE IN (/*types*/)
        ORDER BY t.Rang, t.Code
        """;

    /// <summary>Les maquettes que voit l'agent (<paramref name="agentAmitel"/> : les types avancés en plus), au plus <paramref name="plafond"/>.</summary>
    public static async Task<MaquettesLues> LireAsync(SqlConnection baseGreffe, bool agentAmitel, CancellationToken ct, int plafond = Plafond)
    {
        var types = agentAmitel ? TypesAmitel : TypesGreffe;
        // Les types sont des constantes de ce fichier, jamais une saisie : ils s'écrivent en littéraux (LectureV2 n'accepte pas de liste).
        var dansTypes = string.Join(", ", types.Select(t => $"'{t}'"));

        var maquettes = new List<(string Code, string Libelle, string Type, string Extension, bool Plieuse)>();
        var total = 0;
        await using (var r = await LectureV2.LireAsync(baseGreffe, RequeteMaquettes.Replace("/*types*/", dansTypes, StringComparison.Ordinal), ct,
                         new SqlParameter("@plafond", plafond)))
        {
            while (await r.ReadAsync(ct))
            {
                total = Convert.ToInt32(r["Total"], System.Globalization.CultureInfo.InvariantCulture);
                maquettes.Add((FormeLigne.Texte(r, "MQTT_CODE_MAQUETTE").Trim(), FormeLigne.Texte(r, "MQTT_LIBELLE").Trim(),
                    FormeLigne.Texte(r, "MQTT_TYPE_MAQUETTE").Trim(), FormeLigne.Texte(r, "MQTT_EXTENSION").Trim(), r["MQTT_ENTETE_FORMAT_PLIEUSE"] is true));
            }
        }

        // Les tables liées, par paramètre (sans casse : VidigedParametrage compare sans casse, SQL Server aussi par sa collation).
        var tables = new Dictionary<string, List<TableLieeLue>>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await LectureV2.LireAsync(baseGreffe, RequeteTablesLiees.Replace("/*types*/", dansTypes, StringComparison.Ordinal), ct))
        {
            while (await r.ReadAsync(ct))
            {
                var parametre = FormeLigne.Texte(r, "Parametre").Trim();
                var lien = new TableLieeLue(FormeLigne.Texte(r, "Code").Trim(), FormeLigne.Texte(r, "Libelle").Trim(), FormeLigne.Texte(r, "Type"));
                if (!tables.TryGetValue(parametre, out var liste)) tables[parametre] = liste = [];
                // Dédoublonnées par code et libellé (OPE_PARAM_EDT_TABLE_LIEE.cs:45-48 : GroupBy(CODE, LIBELLE).First()).
                if (!liste.Any(t => t.Code == lien.Code && t.Libelle == lien.Libelle)) liste.Add(lien);
            }
        }

        var parametres = new Dictionary<string, List<ParametreEditionLu>>(StringComparer.Ordinal);
        await using (var r = await LectureV2.LireAsync(baseGreffe, RequeteParametres.Replace("/*types*/", dansTypes, StringComparison.Ordinal), ct))
        {
            while (await r.ReadAsync(ct))
            {
                var code = FormeLigne.Texte(r, "PRMED_CODE").Trim();
                var maquette = FormeLigne.Texte(r, "PRMED_CODE_MAQUETTE").Trim();
                if (!parametres.TryGetValue(maquette, out var liste)) parametres[maquette] = liste = [];
                liste.Add(new ParametreEditionLu(code, FormeLigne.Texte(r, "PRMED_LIBELLE").Trim(), FormeLigne.Texte(r, "PRMED_CODE_PROCESSUS").Trim(),
                    FormeLigne.Texte(r, "PRMED_NATURE_EDITION").Trim(), FormeLigne.Texte(r, "PRMED_IMPRIMANTE").Trim(),
                    FormeLigne.Texte(r, "PRMED_TYPE_PAPIER").Trim(), FormeLigne.Texte(r, "PRMED_LOT").Trim(), FormeLigne.Texte(r, "PRMED_LOT_LRAR").Trim(),
                    FormeLigne.Texte(r, "PRMED_LOT_ILRAR").Trim(), FormeLigne.Texte(r, "PRMED_LOT_SUBSTITUTION").Trim(),
                    r["PRMED_NOMBRE_EXEMPLAIRES"] is int n ? n : null, r["PRMED_RECTO_VERSO"] is true, r["PRMED_AGRAFAGE"] is true,
                    r["PRMED_AFFICHER_AVANT_IMPRESSION"] is true, r["PRMED_READ_ONLY"] is true, r["PRMED_IMPRESSION"] is true,
                    r["PRMED_GARDER_EDITION_LOT1"] is true, FormeLigne.Texte(r, "PRMED_TYPE_GENERATION").Trim(),
                    FormeLigne.Texte(r, "PRMED_REQUETE_SQL").Trim(), tables.TryGetValue(code, out var liees) ? [.. liees] : [])
                {
                    CodeEntiteSource = FormeLigne.Texte(r, "PRMED_CODE_ENTITE_SOURCE").Trim(),
                    AutresParametres = string.Join("\n", AutresParametres(FormeLigne.Texte(r, "PRMED_LISTE")).Select(a => $"{a.Cle}={a.Valeur}")),
                });
            }
        }

        return new MaquettesLues([.. maquettes.Select(m => new MaquetteLue(m.Code, m.Libelle, m.Type, m.Extension, m.Plieuse,
            parametres.TryGetValue(m.Code, out var p) ? [.. p] : []))], total)
        {
            AgentAmitel = agentAmitel,
            Listes = await ListesAsync((sql, t, prm) => LectureV2.LireAsync(baseGreffe, sql, t, prm), agentAmitel, ct),
        };
    }

    // ============================================================ LES LISTES DU FORMULAIRE D'UN PARAMÈTRE (lot 20)

    /// <summary>Une lecture : LectureV2.LireAsync pour l'écran, GesteEnCours.LireAsync dans la transaction d'un geste.</summary>
    internal delegate Task<SqlDataReader> Lecteur(string sql, CancellationToken ct, params SqlParameter[] parametres);

    /// <summary>Les natures d'édition : l'énumération ParametreEdition.eNatureEdition (ParametreEdition.cs:15), dans son ordre.</summary>
    internal static readonly string[] Natures = ["RECLAMATION", "REFUS", "BORDEREAU", "FACTURE"];

    /// <summary>Les papiers saisissables sans imprimante (ULT_COMBO_TYPE_PAPIER.SELECT_EN_DUR, :14-16).</summary>
    internal static readonly string[] PapiersEnDur = ["NORMAL", "SECURISE", "LRAR"];

    /// <summary>
    /// Les clés du XML PRMED_LISTE que le formulaire montre dans ses propres champs, hors des « Autres paramètres » (le tableau
    /// <c>without</c>, OPE_PARAM_EDT_MAJ.cs:181-201).
    /// </summary>
    internal static readonly HashSet<string> ClesDuFormulaire = new(
        ["CODE", "LIBELLE", "TYPE_GENERATION", "LIBELLE_DOCUMENT", "AFFICHER_AVANT_IMPRESSION", "AGRAFAGE", "READ_ONLY", "IMPRESSION", "RECTO_VERSO",
         "NOMBRE_EXEMPLAIRES", "CODE_MAQUETTE", "CODE_PROCESSUS", "CODE_ENTITE_SOURCE", "LOT", "TYPE_PAPIER", "IMPRIMANTE", "LOT_ILRAR", "LOT_LRAR",
         "CODE_DOCUMENT", "CODE_CFECP"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Les « Autres paramètres » d'un XML PRMED_LISTE : ses attributs hors <see cref="ClesDuFormulaire"/>, dans leur ordre ;
    /// aucun si le XML est vide ou illisible (la V2 l'ignore alors, ListeParametre.SetXmlParametre :373-391).</summary>
    internal static IEnumerable<(string Cle, string Valeur)> AutresParametres(string liste)
    {
        if (string.IsNullOrWhiteSpace(liste)) return [];
        try
        {
            return [.. System.Xml.Linq.XElement.Parse(liste).Attributes()
                .Where(a => !ClesDuFormulaire.Contains(a.Name.LocalName)).Select(a => (a.Name.LocalName, a.Value))];
        }
        catch (System.Xml.XmlException) { return []; }
    }

    /// <summary>
    /// Les listes du formulaire, lues comme RIG v2 (voir l'en-tête) ; <paramref name="agentAmitel"/> : les files d'Amitel en plus dans les
    /// listes de lot (ULT_COMBO_LOT.cs:36).
    /// </summary>
    internal static async Task<ListesParametreEdition> ListesAsync(Lecteur lire, bool agentAmitel, CancellationToken ct)
    {
        async Task<List<T>> Lignes<T>(string sql, Func<SqlDataReader, T> ligne)
        {
            var liste = new List<T>();
            await using var r = await lire(sql, ct);
            while (await r.ReadAsync(ct)) liste.Add(ligne(r));
            return liste;
        }

        // ULT_COMBO_IMPRIMANTE.cs:17-23 : le nom logique, et le nom physique entre parenthèses s'il diffère.
        var imprimantes = await Lignes("""
            SELECT IMPED_NOM_LOGIQUE AS Valeur,
                   CASE WHEN IMPED_NOM_LOGIQUE <> IMPED_NOM_PHYSIQUE THEN RTRIM(IMPED_NOM_LOGIQUE + ' (' + IMPED_NOM_PHYSIQUE + ')') ELSE IMPED_NOM_LOGIQUE END AS Libelle
            FROM v2.IMPRIMANTE_EDITION ORDER BY IMPED_NOM_LOGIQUE
            """, r => new ChoixListe(FormeLigne.Texte(r, "Valeur"), FormeLigne.Texte(r, "Libelle")));
        // GetTypePapierByImprimante (:44-52) : les bacs « BAC_… » de l'imprimante, sans leur préfixe (LIKE 'BAC_%' comme la V2).
        var parImprimante = await Lignes("""
            SELECT TAGPS_NOM_IMPRIMANTE AS Imprimante, REPLACE(RTRIM(TAGPS_NOM_TAG), 'BAC_', '') AS Papier
            FROM v2.TAG_POSTSCRIPT WHERE TAGPS_NOM_TAG LIKE 'BAC_%' ORDER BY TAGPS_NOM_IMPRIMANTE, TAGPS_NOM_TAG
            """, r => new PapierImprimante(FormeLigne.Texte(r, "Imprimante"), FormeLigne.Texte(r, "Papier")));
        // SELECT_EN_DUR + UNION (:14-25) : sans imprimante, NORMAL, SECURISE, LRAR se choisissent ; les autres bacs se lisent (SAISIE = 0).
        var autresBacs = await Lignes("""
            SELECT DISTINCT SUBSTRING(TAGPS_NOM_TAG, 5, 10) AS Papier FROM v2.TAG_POSTSCRIPT
            WHERE TAGPS_NOM_TAG LIKE 'bac%' AND TAGPS_NOM_TAG NOT IN ('BAC_NORMAL', 'BAC_LRAR', 'BAC_SECURISE')
            """, r => FormeLigne.Texte(r, "Papier"));
        var sansImprimante = PapiersEnDur.Select(p => new ChoixListe(p, p))
            .Concat(autresBacs.Where(b => !PapiersEnDur.Contains(b, StringComparer.Ordinal)).Order(StringComparer.Ordinal)
                .Select(b => new ChoixListe(b, b, Saisissable: false)));

        // ULT_COMBO_LOT.GetLots (:27-58) : les comptes des agents (Utilisateur.GetAllUtilisateur : UTLST_LOGIN, soc.Compte.CompteWindows en V3).
        var logins = new HashSet<string>(await Lignes("SELECT CompteWindows FROM soc.Compte", r => FormeLigne.Texte(r, "CompteWindows").ToUpperInvariant()),
            StringComparer.Ordinal);
        var actifs = await Lignes("SELECT LOT_NOM, LOT_DIRECT FROM v2.LOT WHERE LOT_ACTIF = 1 ORDER BY LOT_NOM",
            r => (Nom: FormeLigne.Texte(r, "LOT_NOM"), Direct: r["LOT_DIRECT"] is true));
        List<ChoixListe> Lots(bool fileAmitel)
        {
            var resultat = new List<ChoixListe>();
            foreach (var (nom, direct) in actifs.Where(l => !l.Direct && l.Nom != "CommandeWeb" && l.Nom != "Borne Accueil"))
            {
                if (EstFileAmitel(nom) && !fileAmitel) continue;
                var dernier = nom.Split('_').Last();
                // Un lot propre à un agent (« LRAR_<login> ») se montre une fois, « LRAR_USER » (:41-50).
                var montre = logins.Contains(dernier.ToUpperInvariant()) ? nom.Replace(dernier, "USER", StringComparison.Ordinal) : nom;
                if (!resultat.Any(c => c.Valeur == montre)) resultat.Add(new ChoixListe(montre, montre));
            }
            return resultat;
        }

        // ULT_COMBO_PROCESSUS.cs:17-25 : un code peut avoir plusieurs versions ; il se choisit si l'une n'est pas à l'état 3.
        var processus = (await Lignes("""
                SELECT MDPRC_CODE_PROSS AS Valeur, ISNULL(MDPRC_LIBELLE, '') AS Libelle, CASE WHEN MDPRC_ETAT = '3' THEN 0 ELSE 1 END AS Saisie
                FROM v2.MODELE_PROCESSUS WHERE MDPRC_TYPE_MODELE = 'DOC' AND (MDPRC_VERSION_MOTEUR = 2 OR MDPRC_VERSION_MOTEUR = 3)
                ORDER BY MDPRC_CODE_PROSS
                """, r => new ChoixListe(FormeLigne.Texte(r, "Valeur").Trim(), FormeLigne.Texte(r, "Libelle").Trim(), r["Saisie"] is 1)))
            .GroupBy(c => c.Valeur, StringComparer.Ordinal)
            .Select(g => g.First() with { Saisissable = g.Any(c => c.Saisissable) });
        var entites = await Lignes("""
            SELECT ENTT_CODE_ENTITE AS Valeur, ENTT_LIBELLE AS Libelle FROM v2.ENTITE
            WHERE ENTT_TETE_DE_BRANCHE IS NOT NULL AND ENTT_CODE_ENTITE <> 'DECISION_JUD' ORDER BY ENTT_CODE_ENTITE
            """, r => new ChoixListe(FormeLigne.Texte(r, "Valeur").Trim(), FormeLigne.Texte(r, "Libelle").Trim()));

        return new ListesParametreEdition([.. imprimantes], [.. parImprimante], [.. sansImprimante], [.. Lots(agentAmitel)], [.. Lots(fileAmitel: false)],
            [.. Natures.Select(n => new ChoixListe(n, n))], [.. processus], [.. entites]);
    }

    /// <summary>Lot.IsFileAmitel (Lot.cs:40-44) : le nom du lot commence par « AMI », sans casse.</summary>
    internal static bool EstFileAmitel(string nom) => nom.ToUpperInvariant().StartsWith("AMI", StringComparison.Ordinal);
}
