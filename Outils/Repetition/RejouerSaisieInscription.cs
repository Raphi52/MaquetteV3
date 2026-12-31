using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>
/// LA SAISIE D'UNE INSCRIPTION (CINS), rejouee par <see cref="InscriptionsAsync"/> (lot 23 du plan-30d57fd7, 31/12/2026) : l'inscription de RIG v2 retapee champ par champ dans « Saisir une inscription »
/// -- le debiteur, le creancier (repertorie s'il l'etait), la creance, le bien, l'acte -- puis la demande, l'inscription neuve et sa facture comparees aux siennes. Une demande fille d'une saisie en masse
/// (CINSM) se rejoue comme une ligne de lot encore ouvert : RIG v2 facture la mere, pas elle. L'inscription de RIG v2 reste dans le jeu : rien n'interdit deux inscriptions pareilles.
/// </summary>
internal static partial class RejouerFormalite
{
    private static async Task<DateTime> SaisieInscriptionAsync(SqlConnection v2, SqlConnection v3, int inscription, Dictionary<string, string> s)
    {
        async Task<List<Dictionary<string, object?>>> Lues(string sql) => await LireAsync(v2, sql, ("@i", inscription));
        void Saisir(string cle, object? valeur)
        {
            var t = valeur switch
            {
                null => "", bool b => b ? "true" : "", DateTime d => Iso(d), decimal m => m.ToString("0.############", CultureInfo.GetCultureInfo("fr-FR")),
                _ => Convert.ToString(valeur, CultureInfo.InvariantCulture)!.Trim(),
            };
            if (t.Length > 0) s[cle] = t;
        }
        async Task AdresseAsync(object? id, string section, string adresse, string code, string ville)
        {
            if (id is null || (await LireAsync(v2, "SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = @a", ("@a", id))).SingleOrDefault() is not { } a) return;
            Saisir($"{section} › {adresse}", string.Join(' ', new[] { Avant(a), NumeroVoie(a), T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_NOM_VOIE"), Complement(a) }.Where(p => p.Length > 0)));
            Saisir($"{section} › {code}", T(a, "ADRBS_CODE_POSTAL"));
            Saisir($"{section} › {ville}", CommuneDe(a));
        }

        var n = (await Lues("SELECT * FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR = @i")).Single();
        Saisir("Inscription › Type d'inscription", n["INEDT_TYPE_INSCRIPTION"]);
        Saisir("Inscription › Date d'inscription", n["INEDT_DATE_INSCRIPTION"]);
        Saisir("Inscription › Date d'effet", n["INEDT_DATE_EFFET"]);

        var debiteurs = await Lues("SELECT b.*, (SELECT TOP (1) DSSRC_NUM_GESTION FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_RPRTR = DBEND_ID_RPRTR ORDER BY DSSRC_ID_DSRCS DESC) AS GESTION FROM dbo.DEBITEUR_END AS b WHERE DBEND_ID_INSCR = @i ORDER BY DBEND_NUM_ORDRE");
        var d = debiteurs[0];
        var gestion = T(d, "DBEND_NUM_GESTION") is { Length: > 0 } sien ? sien : T(d, "GESTION");
        if (gestion.Length > 0) Saisir("Débiteur › Numéro de gestion", gestion);
        else
        {
            Saisir("Débiteur › Débiteur hors RCS", true);
            Saisir("Débiteur › Dénomination du débiteur", T(d, "DBEND_PATRONYME") is { Length: > 0 } nom ? nom : d["DBEND_DENOMINATION"] ?? d["DBEND_DESIGNATION"]);
            Saisir("Débiteur › Forme juridique du débiteur", d["DBEND_FORME_JURIDIQUE_UTI"]);
            Saisir("Débiteur › SIREN", d["DBEND_NUM_SIREN"]);
            Saisir("Débiteur › Civilité du débiteur", d["DBEND_CIVILITE"]);
            Saisir("Débiteur › Prénoms du débiteur", d["DBEND_PRENOMS"]);
            Saisir("Débiteur › Date de naissance du débiteur", d["DBEND_DATE_NAISSANCE"]);
            Saisir("Débiteur › Lieu de naissance du débiteur", d["DBEND_LIEU_NAISSANCE"]);
            await AdresseAsync(d["DBEND_ID_ADRBS"], "Débiteur", "Adresse du débiteur", "Code postal du débiteur", "Ville du débiteur");
        }
        Saisir("Débiteur › Matricule employeur", d["DBEND_NUM_MATRICULE_EMPLOYEUR"]);

        var c = (await Lues("SELECT * FROM dbo.CREANCIER WHERE CREND_ID_INSCR = @i ORDER BY CREND_NUM_ORDRE"))[0];
        if (c["CREND_ID_CRRPR"] is { } repertorie)
            Saisir("Créancier › Créancier répertorié", (await LireAsync(v3, "SELECT Abrege FROM rcs.Repertoire WHERE Id = @r AND Usage = N'Creancier' AND EstActif = 1", ("@r", repertorie))).SingleOrDefault()?["Abrege"]);
        Saisir("Créancier › Nom du créancier", c["CREND_NOM"]);
        Saisir("Créancier › Civilité du créancier", c["CREND_CIVILITE"]);
        Saisir("Créancier › Prénoms du créancier", c["CREND_PRENOMS"]);
        Saisir("Créancier › Nom d'usage du créancier", c["CREND_NOM_USAGE"]);
        Saisir("Créancier › Forme juridique", c["CREND_FORME_JURIDIQUE_UTI"]);
        Saisir("Créancier › SIREN du créancier", c["CREND_NUM_SIREN"]);
        Saisir("Créancier › Ville du RCS", c["CREND_RCS_VILLE"]);
        await AdresseAsync(c["CREND_ID_ADRBS"], "Créancier", "Adresse du créancier", "Code postal", "Ville");
        if (c["CREND_ID_DMCEL"] is { } domicile && (await LireAsync(v2, "SELECT * FROM dbo.DOMICILE_ELU WHERE DMCEL_ID_DMCEL = @x", ("@x", domicile))).SingleOrDefault() is { } elu)
        {
            Saisir("Créancier › Domicile élu", elu["DMCEL_TEXTE"]);
            await AdresseAsync(elu["DMCEL_ID_ADRBS"], "Créancier", "Adresse du domicile élu", "Code postal du domicile élu", "Ville du domicile élu");
        }

        if ((await Lues("SELECT k.* FROM dbo.CREANCE_END AS k JOIN dbo.INSCRIPTION ON INEDT_ID_CNEND = CNEND_ID_CNEND WHERE INEDT_ID_INSCR = @i")).SingleOrDefault() is { } k)
            foreach (var (champ, colonne) in new[]
            {
                ("Montant total", "MONTANT_TOTAL"), ("Monnaie", "MONNAIE"), ("Date d'expiration", "DATE_EXPIRATION"), ("Date d'échéance", "DATE_ECHEANCE"), ("Taux d'intérêt", "TAUX_INTERET"), ("Créances futures", "CREANCES_FUTURES"),
                ("Sauf mémoire", "SAUF_MEMOIRE"), ("Dispositions particulières", "DISPOSITIONS_PARTICULIERES"), ("Convention particulière (article 244 du code des douanes)", "ARTICLE_244"),
                ("Faculté d'aliéner les choses fongibles", "ALIENABLE_CHOSES_FONGIBLES"), ("Faculté de déplacer les choses fongibles", "DEPLACABLE_CHOSES_FONGIBLES"), ("Faculté d'aliéner les parts sociales", "ALIENABLE_PARTS_SOCIALES"),
                ("Action résolutoire", "ACTION_RESOLUTOIRE"), ("Pacte commissoire", "PACTE_COMMISSOIRE"), ("Marque, brevet, dessin ou modèle", "MARQUE_BREVET_DESSIN_MODELE"),
            }) if (k.TryGetValue("CNEND_" + colonne, out var lu)) Saisir($"Créance › {champ}", lu);   // CNEND_DEPLACABLE_CHOSES_FONGIBLES manque aux copies d'avant decembre 2026 (REC-014)

        var biens = await Lues("SELECT * FROM dbo.BIEN_CONCERNE WHERE BNCNC_ID_INSCR = @i ORDER BY BNCNC_NUM_ORDRE, BNCNC_ID_BNCNC");
        var parts = await Lues("SELECT p.* FROM dbo.PARTS_NANTIES AS p JOIN dbo.BIEN_CONCERNE ON BNCNC_ID_BNCNC = PRTNA_ID_BNCNC WHERE BNCNC_ID_INSCR = @i ORDER BY PRTNA_ID_PRTNA");
        // Des parts nanties : une ligne par societe, chacune donne son bien.
        if (parts.Count > 0)
            s["Parts nanties › Sociétés dont les parts sont nanties"] = JsonSerializer.Serialize(parts.Select(p => new Dictionary<string, string>
            {
                ["SIREN"] = T(p, "PRTNA_SIREN"), ["Dénomination"] = T(p, "PRTNA_DENOMINATION"), ["Forme juridique"] = T(p, "PRTNA_FORME_JURIDIQUE_UTI"), ["Code greffe"] = T(p, "PRTNA_CODE_GREFFE"), ["Nombre de parts"] = T(p, "PRTNA_NOMBRE"),
                ["Valeur nominale"] = p["PRTNA_VALEUR_NOMINALE"] is decimal v ? v.ToString("0.############", CultureInfo.GetCultureInfo("fr-FR")) : T(p, "PRTNA_VALEUR_NOMINALE"), ["Monnaie"] = T(p, "PRTNA_MONNAIE"),
                ["Numéros des parts"] = T(p, "PRTNA_NUM_PARTS"), ["Créancier agréé"] = Vrai(p["PRTNA_CREANCIER_AGREE"]) ? "oui" : "non",
            }));
        else if (biens.Count > 0)
        {
            foreach (var (champ, colonne) in new[]
            {
                ("Désignation du bien", "DESCRIPTION"), ("Type de bien", "TYPE_BIEN"), ("Catégorie du bien", "TYPE_CATEGORIE_BIEN"), ("Désignation du contrat", "DESIGNATION_CONTRAT"), ("Immatriculation", "NUM_IMMAT"), ("Quantité", "NOMBRE"),
                ("Qualité", "QUALITE"), ("Marque", "MARQUE"), ("Numéro de série", "NUMERO_SERIE"), ("Gardien", "GARDIEN"), ("Valeur", "VALEUR"), ("Prix du matériel", "PRIX_MATERIEL"), ("Prix des marchandises", "PRIX_MARCHANDISE"),
                ("Prix des éléments incorporels", "PRIX_ELEMENT_INCORPOREL"), ("Matériel susceptible d'être déplacé", "DEPLACEMENT"), ("Facture annexée au bordereau", "FACT_ANNEXEE"), ("Autres éléments", "AUTRES_ELEMENTS"),
            }) Saisir($"Bien concerné › {champ}", biens[0]["BNCNC_" + colonne]);
            await AdresseAsync(biens[0]["BNCNC_ID_ADRBS"], "Bien concerné", "Adresse du bien", "Code postal du bien", "Ville du bien");
        }

        foreach (var a in (await Lues("SELECT * FROM dbo.ACTE_ENDETTEMENT WHERE ACEND_ID_INSCR = @i ORDER BY ACEND_ID_ACEND")).Take(1))
        {
            Saisir("Acte d'endettement › Code de l'acte", a["ACEND_CODE_ACTE_END"]);
            Saisir("Acte d'endettement › Date de l'acte", a["ACEND_DATE_ACTE"]);
            Saisir("Acte d'endettement › Auteur de l'acte", a["ACEND_AUTEUR"]);
        }
        return ((DateTime)n["INEDT_DATE_INSCRIPTION"]!).Date;
    }
}
