using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>
/// LES CAS TIRES AU SORT (lot 7 du plan-9ec7f16d, 23/12/2026) : « couvert » se prouve sur des demandes que personne n'a choisies. L'ordre est l'empreinte MD5 de
/// l'identifiant : au hasard quant au contenu, le meme a chaque appel. La base V2 est lue seulement (SELECT).
/// Et LA DEFINITION D'UN PROCESSUS DU MOTEUR VB6 (type PROCVB6) : ses etapes, operations et zones ne sont pas dans les sources mais dans la base
/// (M_ETAPE, M_OPERATION, M_ULT : Source\CPP\Moteur\Automate.cpp). Sans elle, un ecran « absent » ne peut etre ni compare, ni construit.
/// </summary>
internal static class Tirage
{
    /// <summary>Les demandes validees de ces processus, <paramref name="nombre"/> par code, saisies depuis un poste dont le nom commence par <paramref name="poste"/>.
    /// RIGAPP : les serveurs du greffe. RIG_DEV porte aussi les essais des developpeurs depuis leur PC (« 1 Rue FICTIVE DE TEST », 10 des 20 premiers avoirs tires
    /// le 23/12/2026) : ils ne disent rien de l'usage du greffe. Vide : toutes les demandes. <paramref name="avant"/> : RIG_DEV est une restauration du 24/03/2026,
    /// les demandes nees ensuite sont des essais, et reprennent des numeros deja servis. <paramref name="graine"/> change le tirage ; <paramref name="dejaCitees"/>
    /// (les numeros lus dans l'inventaire) n'y entrent pas : une demande sur laquelle l'ecran a ete mis au point ne le prouve plus. <paramref name="sansMere"/> : celles qu'un agent a saisies,
    /// pas celles qu'une autre demande a creees (une ordonnance nee d'une injonction en masse). <paramref name="horsAffaire"/> : un code affaire qui nait d'un autre ecran (IPCADSO).
    /// <paramref name="nom"/> : celles dont le nom commence ainsi (les contestations d'INTCREA). <paramref name="gesteConnu"/> (lot 38 du plan-9ec7f16d, 25/12/2026) : celles qui disent ce que
    /// l'agent a change, LA REGLE : la demande nomme une decision (2W), un evenement (2V) ou un depot (2D), ou porte un article. Les autres (8 des 20 MJUD du lot 33) ne laissent rejouer qu'une
    /// valeur neutre : elles prouvent la demande creee, pas le geste.</summary>
    internal static async Task DemandesAsync(string source, IReadOnlyCollection<string> codes, int nombre, DateTime depuis, string poste, TextWriter sortie,
                                             DateTime? avant = null, string graine = "", IReadOnlyCollection<int>? dejaCitees = null, bool sansMere = false, string? horsAffaire = null, string nom = "", bool gesteConnu = false)
    {
        await using var cn = new SqlConnection(source);
        await cn.OpenAsync();
        var filtre = "DMND_CODE_PROSS = @c AND DMND_DATE_CREATION >= @d AND DMND_DATE_CREATION < @a AND DMND_NOM_UTILISATEUR LIKE @u" + (sansMere ? " AND ISNULL(DMND_ID_DMND_MERE, 0) = 0" : "")
            + (horsAffaire is null ? "" : " AND NOT EXISTS (SELECT 1 FROM dbo.INSTANCE WHERE INSTN_NUM_ROLE = DMND_NUM_INDICATIF AND INSTN_CODE_AFFAIRE = @h)") + (nom.Length > 0 ? " AND DMND_NOM LIKE @nom" : "")
            + (gesteConnu ? " AND (EXISTS (SELECT 1 FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = DMND_ID_DMND AND DSSDM_CODE_SEQUENCEUR IN ('2W', '2V', '2D')) OR EXISTS (SELECT 1 FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = DMND_NUM_DEMANDE))" : "");
        foreach (var code in codes)
        {
            (string, object?)[] p = [("@c", code), ("@d", depuis), ("@a", avant ?? new DateTime(9999, 1, 1)), ("@u", poste + "%"), ("@nom", nom + "%"), .. horsAffaire is null ? Array.Empty<(string, object?)>() : [("@h", horsAffaire)]];
            var etats = await RejouerFormalite.LireAsync(cn, $"SELECT DMND_ETAT_DEMANDE AS e, COUNT(*) AS n FROM dbo.DEMANDE WHERE {filtre} GROUP BY DMND_ETAT_DEMANDE", p);
            sortie.WriteLine($"{code} depuis le {depuis:dd/MM/yyyy} : {string.Join(", ", etats.Select(e => $"{e["n"]} a l'etat « {e["e"]} »"))}");
            var tirees = await RejouerFormalite.LireAsync(cn, $"""
                SELECT TOP (@n) DMND_ID_DMND FROM dbo.DEMANDE
                WHERE {filtre} AND DMND_ETAT_DEMANDE = 'V' AND DMND_ID_DMND NOT IN ({string.Join(", ", (dejaCitees ?? []).Append(0))})
                ORDER BY HASHBYTES('MD5', CONCAT(CONVERT(varchar(40), @graine), CONVERT(varchar(12), DMND_ID_DMND)))
                """, [.. p, ("@n", nombre), ("@graine", graine)]);
            sortie.WriteLine($"  {string.Join(",", tirees.Select(t => t["DMND_ID_DMND"]))}");
        }
    }

    /// <summary>Les etapes, operations et zones d'un processus du moteur VB6, dans l'ordre de l'ecran, et ses editions.</summary>
    internal static async Task ModeleAsync(string source, IReadOnlyCollection<string> codes, TextWriter sortie)
    {
        await using var cn = new SqlConnection(source);
        await cn.OpenAsync();
        foreach (var code in codes)
        {
            foreach (var p in await RejouerFormalite.LireAsync(cn, """
                SELECT MDPRC_ID_MDPRC, MDPRC_TYPE_MODELE, MDPRC_LIBELLE, MDPRC_ETAT, MDPRC_VERSION, MDPRC_FACTURATION, MDPRC_RECHERCHE
                FROM dbo.MODELE_PROCESSUS WHERE MDPRC_CODE_PROSS = @c ORDER BY MDPRC_ID_MDPRC
                """, ("@c", code)))
            {
                sortie.WriteLine($"PROCESSUS {code} {Ligne(p)}");
                foreach (var t in await RejouerFormalite.LireAsync(cn, """
                    SELECT t.MDTBL_CODE, l.MDLED_CODE, l.MDLED_MODELE_EDITION, l.MDLED_FORME_DERIVEE, l.MDLED_TRANSMISSION, l.MDLED_LIBELLE_ECRAN, l.MDLED_ARTICLE_AJOUT, a.ADLGE_NUM_ORDRE,
                           a.ADLGE_CONDITION, a.ADLGE_NOMBRE, a.ADLGE_DIFFERE, a.ADLGE_IMP_LOGIQUE, a.ADLGE_REGLE_DESTINATAIRE, a.ADLGE_WORD_VISIBLE
                    FROM dbo.MODELISER_TABLEAU AS m JOIN dbo.MODELE_TABLEAU AS t ON t.MDTBL_ID_MDTBL = m.X_MDTBL_ID_MDTBL JOIN dbo.ADAPTAT_LIGNE_EDIT AS a ON a.ADLGE_ID_MDTBL = t.MDTBL_ID_MDTBL
                    JOIN dbo.MODELE_LI_EDITION AS l ON l.MDLED_ID_MDLED = a.ADLGE_ID_MDLED WHERE m.X_MDTBL_ID_MDPRC = @p ORDER BY t.MDTBL_CODE, a.ADLGE_NUM_ORDRE
                    """, ("@p", p["MDPRC_ID_MDPRC"])))
                    sortie.WriteLine($"  EDITION {Ligne(t)}");
                foreach (var e in await RejouerFormalite.LireAsync(cn, """
                    SELECT ETP_ID_ETP, ETP_CODE, ETP_LIBELLE_ECRAN, ETP_NATURE, ETP_NUM_ORDRE, ETP_OBLIGATOIRE, ETP_CARDINA_MINI, ETP_CARDINA_MAXI, ETP_ACTIVATION, ETP_TEXTE_PARAMETRE
                    FROM dbo.M_ETAPE WHERE ETP_IDPROC = @p ORDER BY LEN(ETP_NUM_ORDRE), ETP_NUM_ORDRE, ETP_NUM_OCCURENCE
                    """, ("@p", p["MDPRC_ID_MDPRC"])))
                {
                    sortie.WriteLine($"  ETAPE {Ligne(e)}");
                    foreach (var o in await RejouerFormalite.LireAsync(cn, """
                        SELECT OPRTN_ID_OPRTN, OPRTN_CODE, OPRTN_LIBELLE_ECRAN, OPRTN_NUM_ORDRE, OPRTN_OBLIGATOIRE, OPRTN_CARDINA_MINI, OPRTN_CARDINA_MAXI, OPRTN_ACTIVATION, OPRTN_TEXTE_PARAMETRE
                        FROM dbo.M_OPERATION WHERE OPRTN_IDPROC = @p AND OPRTN_ID_ETP = @e ORDER BY OPRTN_NUM_ORDRE, OPRTN_NUM_OCCURENCE
                        """, ("@p", p["MDPRC_ID_MDPRC"]!.ToString()), ("@e", e["ETP_ID_ETP"])))
                    {
                        sortie.WriteLine($"    OPERATION {Ligne(o)}");
                        foreach (var u in await RejouerFormalite.LireAsync(cn, """
                            SELECT ULT_CODE, ULT_TYPE, ULT_LIBELLE_ECRAN, ULT_OBLIGATOIRE, ULT_ACTIVATION, ULT_LECTURE_SEULE, ULT_TAILLE_MAXI, ULT_VALEUR_INITIALE, ULT_TABLE, ULT_ATTRIBUT, ULT_TYPE_DONNEES,
                                   ULT_TABLE_REFE_APPEL, ULT_TABLE_REFE_CHERCHEE, ULT_MESSAGE_NON_OK, ULT_EFFET_VERIF, ULT_SEQUENCEUR, ULT_TEXTE_PARAMETRE, ULT_PARAMETRE_MODELE, ULT_FILTRE, ULT_REQUETE_SQL
                            FROM dbo.M_ULT WHERE ULT_IDPROC = @p AND ULT_ID_OPRTN = @o ORDER BY ULT_NUM_ORDRE, ULT_NUM_OCCURENCE
                            """, ("@p", p["MDPRC_ID_MDPRC"]), ("@o", o["OPRTN_ID_OPRTN"])))
                            sortie.WriteLine($"      {Ligne(u)}");
                    }
                }
            }
        }
    }

    /// <summary>Tout ce que RIG v2 a ecrit pour ces demandes : ce qu'un ecran de la V3 doit ecrire a son tour.</summary>
    internal static async Task LignesAsync(string source, IReadOnlyCollection<int> demandes, TextWriter sortie)
    {
        await using var cn = new SqlConnection(source);
        await cn.OpenAsync();
        (string Table, string Requete)[] tables =
        [
            ("DEMANDE", "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d"),
            ("ARRIVEE", "SELECT a.* FROM dbo.ARRIVEE AS a JOIN dbo.DEMANDE ON DMND_ID_ARRV = ARRV_ID_ARRV WHERE DMND_ID_DMND = @d"),
            ("DOSSIER_DEMANDE", "SELECT DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d"),
            ("EXPRIMER", "SELECT * FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND = @d"),
            ("LETTRE_RECOMMANDEE", "SELECT l.* FROM dbo.LETTRE_RECOMMANDEE AS l JOIN dbo.DEMANDE ON LTREC_NUM_RECOMMANDE = DMND_LES_NUMEROS WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'LRAR'"),
            ("LRAR_INFOS", "SELECT l.* FROM dbo.LRAR_INFOS AS l JOIN dbo.DEMANDE ON LRARI_NUM_LRAR = DMND_LES_NUMEROS WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'LRAR'"),
            ("LISTE_PARAPHES", "SELECT * FROM dbo.LISTE_PARAPHES WHERE LSTPR_ID_DMND = @d"),
            ("PARAPHE", "SELECT * FROM dbo.PARAPHE WHERE PRPH_ID_DMND = @d ORDER BY PRPH_ID_PRPH"),
            ("ADRESSE_BASE", "SELECT a.* FROM dbo.ADRESSE_BASE AS a WHERE ADRBS_ID_ADRBS IN (SELECT PRPH_ID_ADRBS FROM dbo.PARAPHE WHERE PRPH_ID_DMND = @d) OR ADRBS_ID_ADRBS IN " +
                "(SELECT LTREC_ID_ADRBS FROM dbo.LETTRE_RECOMMANDEE JOIN dbo.DEMANDE ON LTREC_NUM_RECOMMANDE = DMND_LES_NUMEROS WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'LRAR')"),
            ("DEMAT_CFEC_AJMJ", "SELECT * FROM dbo.DEMAT_CFEC_AJMJ WHERE CFECAJ_ID_DMND = @d"),
            ("DEPOT_PC", "SELECT p.* FROM dbo.DEPOT_PC AS p JOIN dbo.DOSSIER_DEMANDE ON DSSDM_CODE_SEQUENCEUR = '2D' AND DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(20), DPTPC_ID_DPTPC) WHERE DSSDM_ID_DMND = @d"),
            ("FACTURE", "SELECT f.* FROM dbo.FACTURE AS f JOIN dbo.DEMANDE ON FACTU_NUM_DEMANDE = DMND_NUM_DEMANDE WHERE DMND_ID_DMND = @d"),
            ("ARTICLE_UTILISE", "SELECT a.* FROM dbo.ARTICLE_UTILISE AS a JOIN dbo.DEMANDE ON ARTUT_NUM_DEMANDE = DMND_NUM_DEMANDE WHERE DMND_ID_DMND = @d"),
            ("LIGNE_EDITION", "SELECT * FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d ORDER BY LGEDT_NUM_ORDRE"),
            ("INFO_DESTINATAIRE", "SELECT i.* FROM dbo.INFO_DESTINATAIRE AS i JOIN dbo.LIGNE_EDITION ON LGEDT_ID_INFDS = INFDS_ID_INFDS WHERE LGEDT_ID_DMND = @d"),
            ("DEMANDE_EDITION", "SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d"),
        ];
        foreach (var id in demandes)
        {
            sortie.WriteLine($"DEMANDE {id}");
            foreach (var (table, requete) in tables)
                foreach (var l in await RejouerFormalite.LireAsync(cn, requete, ("@d", id))) sortie.WriteLine($"  {table} : {Ligne(l)}");
        }
    }

    /// <summary>Les colonnes remplies d'une ligne, sans leur prefixe de table.</summary>
    private static string Ligne(Dictionary<string, object?> l)
        => string.Join(" | ", l.Where(c => c.Value is not null && c.Value.ToString()!.Trim() is { Length: > 0 } and not "False")
                               .Select(c => $"{c.Key[(c.Key.IndexOf('_', StringComparison.Ordinal) + 1)..]}={c.Value!.ToString()!.Trim().ReplaceLineEndings(" ")}"));
}
