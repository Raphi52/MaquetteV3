using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La section « Intervenant de la PC » de la fiche PROC_MPC (lot 30 du plan-0b5d53ce, 07/12/2026) : les intervenants d'une procédure collective
/// (INTERVENANT_PC), ajoutés depuis le répertoire (INTERVENANT_PC_REPER, par son abrégé) avec leur fonction (FONCTION_PC). La fonction se modifie,
/// l'intervenant se supprime.
///
/// SOURCE (ancien RIG) : ETP_INTERVENANT_PC / OPE_INTERVENANT_PC.cs. Un intervenant du répertoire se choisit par son abrégé (cboAbregeRepertorie,
/// :569-606) : son identité (civilité, nom, complément), son adresse, son courriel, son téléphone, sa fax et son coffre sont COPIÉS du répertoire, et
/// ses champs de détail se verrouillent ensuite (:625-656, dates comprises) ; sa fonction reste modifiable (cboFonctionPC, :658). Son rang : le nombre
/// d'intervenants + 1 à l'ajout (ProcedureCollective.cs:918), 1..n après une suppression (ProcedureCollective.cs:3059-3062).
///
/// CE QUI N'EST PAS REPRIS ICI : un intervenant HORS répertoire (RIG v2 le cherche par SIREN, chez Infogreffe, un service externe que la V3 n'appelle
/// pas ; sa saisie manuelle d'identité et d'adresse, car la V3 ne crée pas d'adresse). Une prévention n'a pas d'intervenant : la table INTERVENANT_PC
/// n'a pas de rattachement à la prévention (INTERVENANT_PC.cs, colonnes INTRP_ID_PRCLL seules).
///
/// LA LISTE DES FONCTIONS : la fonction se contrôle contre FONCTION_PC (toute la table). La liste que RIG v2 propose dans cboFonctionPC n'a pas été relue.
/// </summary>
internal static class IntervenantsPcV2
{
    /// <summary>La section de la fiche, son tableau et ses saisies (lot 30, 07/12/2026).</summary>
    internal const string Section = "Intervenant de la PC", ChampIntervenants = "Intervenants de la procédure", ChampAjouter = "Ajouter un intervenant",
                          ChampFonction = "Fonction de l'intervenant", ChampNumero = "N° de l'intervenant à modifier ou supprimer",
                          ChampNouvelleFonction = "Nouvelle fonction de l'intervenant", ChampSupprimer = "Supprimer l'intervenant";

    /// <summary>Les saisies de la section, comme clés « Section › Libellé » (GesteEcran.Cle).</summary>
    internal static readonly string[] Saisies =
    [
        GesteEcran.Cle(Section, ChampAjouter), GesteEcran.Cle(Section, ChampFonction), GesteEcran.Cle(Section, ChampNumero),
        GesteEcran.Cle(Section, ChampNouvelleFonction), GesteEcran.Cle(Section, ChampSupprimer),
    ];

    /// <summary>Un intervenant de la PC : son identifiant (INTRP_ID_INTRP), sa fonction, son rang, son abrégé du répertoire (vide hors répertoire), son identité
    /// et ses dates.</summary>
    internal sealed record Intervenant(int Id, string Fonction, short? Ordre, int? IdRepertoire, string Abrege, string Civilite, string Nom,
                                       DateTime? DateDebut, DateTime? DateFin);

    /// <summary>Un ajout : un intervenant du répertoire (son identité et ses coordonnées, copiées comme RIG v2) avec sa fonction.</summary>
    internal sealed record Ajout(int IdRepertoire, string Abrege, string Fonction, string Civilite, string Nom, string? Complement, int? IdAdresse,
                                 string? Mail, string? Telephone, string? Fax);

    /// <summary>Une modification d'un intervenant déjà saisi : sa nouvelle fonction, ou sa suppression. Rang = son n° dans le tableau.</summary>
    internal sealed record Modification(Intervenant Cible, int Rang, bool Supprimer, string? NouvelleFonction);

    /// <summary>Ce que le geste écrit : un ajout, ou une modification (jamais les deux dans un même geste).</summary>
    internal sealed record Prevu(Ajout? Ajout, Modification? Modification);

    /// <summary>Les intervenants de la PC, dans l'ordre de leur rang (une prévention n'en a pas).</summary>
    internal static async Task<IReadOnlyList<Intervenant>> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var liste = new List<Intervenant>();
        if (!p.Pc) return liste;
        const string sql = """
            SELECT i.INTRP_ID_INTRP AS Id, ISNULL(RTRIM(i.INTRP_FONCTION_PC), '') AS Fonction, i.INTRP_NUM_ORDRE AS Ordre,
                   i.INTRP_ID_INTRPR AS IdRep, ISNULL(RTRIM(r.INTRPR_ABREGE), '') AS Abrege, ISNULL(RTRIM(i.INTRP_CIVILITE), '') AS Civilite,
                   ISNULL(RTRIM(i.INTRP_NOM), '') AS Nom, i.INTRP_DATE_DEBUT AS DateDebut, i.INTRP_DATE_FIN AS DateFin
            FROM v2.INTERVENANT_PC AS i LEFT JOIN v2.INTERVENANT_PC_REPER AS r ON r.INTRPR_ID_INTRPR = i.INTRP_ID_INTRPR
            WHERE i.INTRP_ID_PRCLL = @id ORDER BY i.INTRP_NUM_ORDRE, i.INTRP_ID_INTRP
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            liste.Add(new(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Fonction"), r["Ordre"] is short o ? o : null,
                r["IdRep"] is int ir ? ir : null, FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"),
                FormeLigne.DateDe(r, "DateDebut"), FormeLigne.DateDe(r, "DateFin")));
        return liste;
    }

    /// <summary>Les lignes du tableau de la fiche : n°, fonction, abrégé du répertoire, nom, dates de début et de fin.</summary>
    internal static string[][] Lignes(IReadOnlyList<Intervenant> liste)
        => [.. liste.Select((i, k) => new[]
        {
            (k + 1).ToString(CultureInfo.InvariantCulture), i.Fonction, i.Abrege, i.Nom, FormeLigne.Date(i.DateDebut), FormeLigne.Date(i.DateFin),
        })];

    /// <summary>Un refus qui met en rouge le champ « Intervenant de la PC › Libellé » et son message.</summary>
    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, libelle, message)]);

    /// <summary>La fonction figure dans FONCTION_PC (sans cette table, aucune fonction n'est reconnue : refus).</summary>
    private static async Task<bool> FonctionAsync(GesteEnCours geste, string fonction, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.FONCTION_PC", ct)).Contains("R_FONCTIONPC_VALEUR")) return false;
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.FONCTION_PC WHERE R_FONCTIONPC_VALEUR = @f", ct, new SqlParameter("@f", fonction));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    /// <summary>Le répertoire d'un intervenant par son abrégé (INTERVENANT_PC_REPER), avec les coordonnées que RIG v2 copie ; null si l'abrégé n'existe pas.
    /// La fonction reste à renseigner par l'appelant.</summary>
    private static async Task<Ajout?> RepertoireAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) INTRPR_ID_INTRPR, INTRPR_CIVILITE, INTRPR_NOM, INTRPR_COMPLEMENT_NOM, INTRPR_ID_ADRBS, INTRPR_ADRESSE_MAIL, INTRPR_TELEPHONE, INTRPR_FAX
            FROM v2.INTERVENANT_PC_REPER WHERE INTRPR_ABREGE = @a ORDER BY INTRPR_ID_INTRPR
            """, ct, new SqlParameter("@a", abrege));
        if (!await r.ReadAsync(ct)) return null;
        return new(r.GetInt32(0), abrege, "", FormeLigne.Texte(r, "INTRPR_CIVILITE"), FormeLigne.Texte(r, "INTRPR_NOM"),
            Vide(FormeLigne.Texte(r, "INTRPR_COMPLEMENT_NOM")), r.IsDBNull(4) ? null : r.GetInt32(4), Vide(FormeLigne.Texte(r, "INTRPR_ADRESSE_MAIL")),
            Vide(FormeLigne.Texte(r, "INTRPR_TELEPHONE")), Vide(FormeLigne.Texte(r, "INTRPR_FAX")));
    }

    private static string? Vide(string? texte) => string.IsNullOrEmpty(texte) ? null : texte;

    /// <summary>
    /// Ce que le geste écrit, contrôlé AVANT toute écriture (un refus n'écrit rien ; le champ fautif passe en rouge). Null (sans refus) si rien n'est saisi.
    /// Un ajout : un abrégé du répertoire et une fonction de FONCTION_PC. Une modification : le n° (rang) de l'intervenant, puis sa nouvelle fonction ou sa
    /// suppression. Une prévention n'a pas d'intervenant.
    /// </summary>
    internal static async Task<(Prevu? Prevu, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p, IReadOnlyList<Intervenant> liste,
        CancellationToken ct)
    {
        var abregeSaisi = (geste.Valeur(Section, ChampAjouter) ?? "").Trim();
        var fonctionSaisie = (geste.Valeur(Section, ChampFonction) ?? "").Trim();
        var numero = (geste.Valeur(Section, ChampNumero) ?? "").Trim();
        var nouvelle = (geste.Valeur(Section, ChampNouvelleFonction) ?? "").Trim();
        var supprimer = geste.Valeur(Section, ChampSupprimer) == FormeLigne.Case(true);
        if (abregeSaisi.Length + fonctionSaisie.Length + numero.Length + nouvelle.Length == 0 && !supprimer) return (null, null);
        if (!p.Pc)
            return (null, Rouge(ChampAjouter, $"« {ChampAjouter} » : {p.EnMots} n'a pas d'intervenant (un intervenant ne se rattache qu'à une " +
                                              "procédure collective)."));

        if (abregeSaisi.Length > 0)
        {
            if (numero.Length > 0 || nouvelle.Length > 0 || supprimer)
                return (null, Rouge(ChampAjouter, "« Ajouter un intervenant » : ajoutez un intervenant, ou modifiez-en un, pas les deux dans un même geste."));
            if (fonctionSaisie.Length == 0)
                return (null, Rouge(ChampFonction, $"« {ChampFonction} » : saisissez la fonction de l'intervenant (FONCTION_PC)."));
            if (!await FonctionAsync(geste, fonctionSaisie, ct))
                return (null, Rouge(ChampFonction, $"« {fonctionSaisie} » n'est pas une fonction de la liste FONCTION_PC."));
            var rep = await RepertoireAsync(geste, abregeSaisi, ct);
            if (rep is null)
                return (null, Rouge(ChampAjouter, $"Aucun intervenant du répertoire n'a l'abrégé « {abregeSaisi} » (INTERVENANT_PC_REPER)."));
            return (new(rep with { Fonction = fonctionSaisie }, null), null);
        }

        if (fonctionSaisie.Length > 0)
            return (null, Rouge(ChampFonction, $"« {ChampFonction} » : pour modifier un intervenant, saisissez sa « {ChampNouvelleFonction} » ; " +
                                              $"pour en ajouter un, saisissez son abrégé dans « {ChampAjouter} »."));
        if (numero.Length == 0)
            return (null, Rouge(ChampNumero, $"« {ChampNumero} » : indiquez l'intervenant à modifier ou à supprimer."));
        if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > liste.Count)
            return (null, Rouge(ChampNumero, $"« {ChampNumero} » : {p.EnMots} n'a pas d'intervenant n° {numero}."));
        var cible = liste[k - 1];
        if (supprimer)
        {
            if (nouvelle.Length > 0)
                return (null, Rouge(ChampSupprimer, "« Supprimer l'intervenant » : supprimez cet intervenant, ou modifiez-le, pas les deux."));
            return (new(null, new(cible, k, true, null)), null);
        }
        if (nouvelle.Length == 0)
            return (null, Rouge(ChampNouvelleFonction, $"« {ChampNouvelleFonction} » : saisissez la nouvelle fonction, ou cochez « {ChampSupprimer} »."));
        if (nouvelle == cible.Fonction) return (null, null);
        if (!await FonctionAsync(geste, nouvelle, ct))
            return (null, Rouge(ChampNouvelleFonction, $"« {nouvelle} » n'est pas une fonction de la liste FONCTION_PC."));
        return (new(null, new(cible, k, false, nouvelle)), null);
    }

    /// <summary>
    /// Écrit le geste (dans la transaction) et rend ses traces et son message. Un ajout insère une ligne au rang « nombre + 1 » (RIG v2,
    /// ProcedureCollective.cs:918) ; une suppression renumérote les suivants 1..n (ProcedureCollective.cs:3059-3062) ; une modification change la fonction.
    /// </summary>
    internal static async Task<(List<TraceGeste> Traces, string Message)> EcrireAsync(GesteEnCours geste, ProcedureLue p, Prevu prevu,
        IReadOnlyList<Intervenant> liste, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        if (prevu.Ajout is { } a)
        {
            var valeurs = new Dictionary<string, object?>
            {
                ["INTRP_ID_PRCLL"] = p.Id, ["INTRP_NUM_ORDRE"] = (short)(liste.Count + 1), ["INTRP_FONCTION_PC"] = a.Fonction,
                ["INTRP_ID_INTRPR"] = a.IdRepertoire, ["INTRP_CIVILITE"] = a.Civilite, ["INTRP_NOM"] = a.Nom, ["INTRP_COMPLEMENT_NOM"] = a.Complement,
                ["INTRP_ID_ADRBS"] = a.IdAdresse, ["INTRP_ADRESSE_MAIL"] = a.Mail, ["INTRP_TELEPHONE"] = a.Telephone, ["INTRP_FAX"] = a.Fax,
            };
            var id = await CreationV2.InsererAsync(geste, "v2.INTERVENANT_PC", "INTRP_ID_INTRP", valeurs, ct);
            traces.Add(new TraceGeste("affaire", $"l'intervenant {a.Abrege} de {p.EnMots}", id.ToString(CultureInfo.InvariantCulture), "a cree",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Fonction"] = a.Fonction, ["Abrégé"] = a.Abrege }, null));
            return (traces, $"intervenant {a.Abrege} ({a.Fonction}) ajouté");
        }

        var m = prevu.Modification!;
        var objet = $"l'intervenant n° {m.Rang} de {p.EnMots}";
        var ligne = m.Cible.Id.ToString(CultureInfo.InvariantCulture);
        if (m.Supprimer)
        {
            await geste.EcrireAsync("DELETE FROM v2.INTERVENANT_PC WHERE INTRP_ID_INTRP = @id", ct, new SqlParameter("@id", m.Cible.Id));
            var restants = liste.Where(i => i.Id != m.Cible.Id).ToList();
            for (var i = 0; i < restants.Count; i++)
                await geste.EcrireAsync("UPDATE v2.INTERVENANT_PC SET INTRP_NUM_ORDRE = @o WHERE INTRP_ID_INTRP = @id AND ISNULL(INTRP_NUM_ORDRE, 0) <> @o",
                    ct, new SqlParameter("@o", (short)(i + 1)), new SqlParameter("@id", restants[i].Id));
            traces.Add(new TraceGeste("affaire", objet, ligne, "a supprime",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Fonction"] = m.Cible.Fonction, ["Abrégé"] = m.Cible.Abrege }, null));
            return (traces, $"intervenant n° {m.Rang} supprimé");
        }

        await geste.EcrireAsync("UPDATE v2.INTERVENANT_PC SET INTRP_FONCTION_PC = @f WHERE INTRP_ID_INTRP = @id", ct,
            new SqlParameter("@f", m.NouvelleFonction!), new SqlParameter("@id", m.Cible.Id));
        traces.Add(new TraceGeste("affaire", objet, ligne, "a modifie",
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Fonction"] = m.Cible.Fonction },
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Fonction"] = m.NouvelleFonction! }));
        return (traces, $"intervenant n° {m.Rang} modifié");
    }
}
