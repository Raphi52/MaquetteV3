using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La section « Éléments actifs » de la fiche PROC_MPC (lot 30 du plan-0b5d53ce, 07/12/2026) : les éléments d'actif d'une PC, une ligne de
/// v2.ELEMENT_ACTIF par élément (ELMAC_ID_PRCLL = la PC), leur date limite de dépôt de l'offre (ELMAC_DATE_LIMITE).
///
/// SOURCE (ancien RIG) : PROC_MPC.cs:332-336 (la liste de la PC, un élément vide ajouté à la lecture), :396 (la prévention ne les
/// modifie pas : EtapePcElementsActifs.MetierNature = Entree) ; ETP_ELEMENTS_ACTIFS.cs (ajout, suppression, renumérotation
/// ChangementNumOrdre : le rang des éléments non supprimés, 1..n) ; OPE_ELEMENTS_ACTIFS.cs:23-30 (un seul champ, la date limite de l'offre) ;
/// ElementActif.cs:69 et ProcedureCollective.cs:1139-1180 (la liste, ajout, retrait) ; RigBaseGreffe/GREFFE/ELEMENT_ACTIF.cs (colonnes).
///
/// UNE LIGNE A LA FOIS, comme les notes (EcrivainProceduresCollectives.PreparerNote) : n° vide + une date = un élément ajouté à la suite ;
/// son n° + une date = sa date limite modifiée ; son n° + « Supprimer l'élément actif » = l'élément retiré, les suivants renumérotés.
/// Tout est contrôlé AVANT toute écriture (un refus n'écrit rien ; le champ fautif passe en rouge).
/// </summary>
internal static class ElementsActifsPcV2
{
    /// <summary>La section de la fiche, son tableau (une ligne par élément) et ses trois saisies.</summary>
    internal const string Section = "Éléments actifs", ChampTableau = "Éléments actifs", ChampNumero = "N° de l'élément actif",
                          ChampDate = "Date limite de l'offre", ChampSupprimer = "Supprimer l'élément actif";

    /// <summary>Les trois saisies de la section, comme clés « Section › Libellé » (GesteEcran.Cle).</summary>
    internal static readonly string[] Saisies = [GesteEcran.Cle(Section, ChampNumero), GesteEcran.Cle(Section, ChampDate), GesteEcran.Cle(Section, ChampSupprimer)];

    /// <summary>Un élément d'actif de la PC : son identifiant, son rang (ELMAC_NUM_ORDRE), sa date limite de l'offre (null si vide).</summary>
    internal sealed record Element(int Id, int Ordre, DateTime? DateLimite);

    /// <summary>Le geste prévu : l'élément ajouté (Cible null), modifié ou supprimé ; Rang = son n° dans la liste.</summary>
    internal sealed record ElementPrevu(Element? Cible, bool Supprimer, int Rang, DateTime? Date, int Nombre);

    /// <summary>Les éléments d'actif de la PC, dans leur ordre (ELMAC_NUM_ORDRE puis Id) : la liste de la fiche et la cible par son n°.
    /// Une prévention n'en a pas (la liste reste vide).</summary>
    internal static async Task<IReadOnlyList<Element>> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var elements = new List<Element>();
        if (!p.Pc) return elements;
        const string sql = """
            SELECT ELMAC_ID_ELMAC, ELMAC_NUM_ORDRE, ELMAC_DATE_LIMITE FROM v2.ELEMENT_ACTIF
            WHERE ELMAC_ID_PRCLL = @id ORDER BY ELMAC_NUM_ORDRE, ELMAC_ID_ELMAC
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            elements.Add(new(r.GetInt32(0), Convert.ToInt32(r["ELMAC_NUM_ORDRE"], CultureInfo.InvariantCulture), FormeLigne.DateDe(r, "ELMAC_DATE_LIMITE")));
        return elements;
    }

    /// <summary>Un refus qui met en rouge le champ « Section › Libellé » et son message.</summary>
    private static IssueGeste Rouge(string libelle, string message)
        => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, libelle, message)]);

    /// <summary>
    /// Les éléments saisis, contrôlés AVANT toute écriture. Null (sans refus) si rien ne change. Une date absente de la saisie ne change pas
    /// la date d'un élément modifié ; une date vide l'efface (RIG v2 : ELMAC_DATE_LIMITE est NULL). Une prévention ne les modifie pas.
    /// </summary>
    internal static (ElementPrevu? Prevu, IssueGeste? Refus) Preparer(GesteEnCours geste, ProcedureLue p, IReadOnlyList<Element> elements)
    {
        var numero = (geste.Valeur(Section, ChampNumero) ?? "").Trim();
        var supprimer = geste.Valeur(Section, ChampSupprimer) == FormeLigne.Case(true);
        var dateSaisie = geste.Valeur(Section, ChampDate);
        var texteDate = (dateSaisie ?? "").Trim();
        var saisi = numero.Length > 0 || supprimer || texteDate.Length > 0;
        if (!saisi) return (null, null);
        if (!p.Pc)
            return (null, Rouge(ChampNumero, $"Les éléments actifs ne se modifient que sur une procédure collective : {p.EnMots} n'en a pas " +
                                             "(RIG v2 : PROC_MPC.cs:396, EtapePcElementsActifs en lecture pour une prévention)."));

        DateTime? date = null;
        if (texteDate.Length > 0)
        {
            if (!DateTime.TryParseExact(texteDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue))
                return (null, Rouge(ChampDate, $"« {ChampDate} » : date illisible ({texteDate})."));
            date = lue;
        }

        if (numero.Length == 0)
        {
            if (supprimer) return (null, Rouge(ChampNumero, $"« {ChampNumero} » : indiquez l'élément à supprimer."));
            // Un élément ajouté : son n° est la suite de la liste (ETP_ELEMENTS_ACTIFS, AddElementActif).
            if (texteDate.Length == 0) return (null, Rouge(ChampDate, $"« {ChampDate} » : saisissez la date limite du nouvel élément, ou son n°."));
            return (new(null, false, elements.Count + 1, date, elements.Count), null);
        }

        if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > elements.Count)
            return (null, Rouge(ChampNumero, $"« {ChampNumero} » : {p.EnMots} n'a pas d'élément actif n° {numero}."));
        var cible = elements[k - 1];
        if (supprimer) return (new(cible, true, k, cible.DateLimite, elements.Count), null);

        // Sans saisie de date, la date de l'élément reste celle qu'il a (le champ n'est pas envoyé).
        if (dateSaisie is null) date = cible.DateLimite;
        if (date == cible.DateLimite) return (null, null);
        return (new(cible, false, k, date, elements.Count), null);
    }

    /// <summary>
    /// Écrit l'élément prévu (dans la transaction du geste) et rend ses traces : ajout (INSERT, comme AddElementActif), modification de la date,
    /// suppression puis renumérotation 1..n (ChangementNumOrdre, ETP_ELEMENTS_ACTIFS.cs). Rend aussi le message court de la liste.
    /// </summary>
    internal static async Task<(List<TraceGeste> Traces, string Message)> EcrireAsync(GesteEnCours geste, ProcedureLue p, ElementPrevu prevu,
        IReadOnlyList<Element> elements, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var objet = $"l'élément actif n° {prevu.Rang} de {p.EnMots}";
        var dateAvant = FormeLigne.DateFiche(prevu.Cible?.DateLimite);
        var dateApres = FormeLigne.DateFiche(prevu.Date);
        if (prevu.Cible is null)
        {
            var id = await geste.InsererAsync("v2.ELEMENT_ACTIF", "ELMAC_ID_ELMAC", new Dictionary<string, object?>
            {
                ["ELMAC_ID_PRCLL"] = p.Id, ["ELMAC_NUM_ORDRE"] = (short)prevu.Rang, ["ELMAC_DATE_LIMITE"] = prevu.Date,
                ["ELMAC_AREPRENDRE"] = false, ["ELMAC_CEDE"] = false, ["ELMAC_MONNAIE"] = "EUR",
            }, ct);
            traces.Add(new TraceGeste("affaire", objet, id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new Dictionary<string, string>(StringComparer.Ordinal) { [ChampDate] = dateApres }));
            return (traces, $"élément actif n° {prevu.Rang} ajouté");
        }
        if (prevu.Supprimer)
        {
            await geste.EcrireAsync("DELETE FROM v2.ELEMENT_ACTIF WHERE ELMAC_ID_ELMAC = @id", ct, new SqlParameter("@id", prevu.Cible.Id));
            // Les suivants reprennent 1..n (ETP_ELEMENTS_ACTIFS.cs, ChangementNumOrdre : le rang des éléments non supprimés).
            var restants = elements.Where(x => x.Id != prevu.Cible.Id).ToList();
            for (var i = 0; i < restants.Count; i++)
                await geste.EcrireAsync("UPDATE v2.ELEMENT_ACTIF SET ELMAC_NUM_ORDRE = @o WHERE ELMAC_ID_ELMAC = @id AND ELMAC_NUM_ORDRE <> @o", ct,
                    new SqlParameter("@o", (short)(i + 1)), new SqlParameter("@id", restants[i].Id));
            traces.Add(new TraceGeste("affaire", objet, prevu.Cible.Id.ToString(CultureInfo.InvariantCulture), "a supprime", null,
                new Dictionary<string, string>(StringComparer.Ordinal) { [ChampDate] = dateAvant }));
            return (traces, $"élément actif n° {prevu.Rang} supprimé");
        }
        await geste.EcrireAsync("UPDATE v2.ELEMENT_ACTIF SET ELMAC_DATE_LIMITE = @d WHERE ELMAC_ID_ELMAC = @id", ct,
            new SqlParameter("@d", (object?)prevu.Date ?? DBNull.Value), new SqlParameter("@id", prevu.Cible.Id));
        traces.Add(new TraceGeste("affaire", objet, prevu.Cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
            new Dictionary<string, string>(StringComparer.Ordinal) { [ChampDate] = dateAvant },
            new Dictionary<string, string>(StringComparer.Ordinal) { [ChampDate] = dateApres }));
        return (traces, $"élément actif n° {prevu.Rang} modifié");
    }

    /// <summary>Les lignes du tableau de la fiche : n° (rang), date limite.</summary>
    internal static string[][] Lignes(IReadOnlyList<Element> elements)
        => [.. elements.Select((x, k) => new[] { (k + 1).ToString(CultureInfo.InvariantCulture), FormeLigne.Date(x.DateLimite) })];
}
