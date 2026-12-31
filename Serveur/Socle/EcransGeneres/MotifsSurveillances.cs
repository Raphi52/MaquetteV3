using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES MOTIFS DE LA LISTE A COCHER QUE RIG v2 2026.6.6 A AJOUTES (lot 23 du plan-30d57fd7, 31/12/2026) ; ListeSurveillancesV2 porte les autres.
/// SOURCE : TreeViewDossiersRCS.LoadDossierRCS (Rig_Etape_Surveillance\Controls\TreeViewDossiersRCS\TreeViewDossiersRCS.cs) et DossierRCS.GetAvertissementsRadiation (_Dossier\DossierRCS.cs:3543-3696).
///   - radiation (MOFSURV) : un dossier qui n'est pas de type 1, ou qui a une immatriculation hors ressort vivante, est BLOQUE (il faut notifier un autre greffe : ecran « Radiation d'office », :731-737) ;
///   - une radiation deja levee (CodeMentionLeveeRadiation) se montre, decochee (:786-797) ;
///   - groupe Greffe, par nature (:907-941) : le dernier depot des comptes qui n'est pas anterieur a la derniere relance (effet regle par MotifDernierDepotComptes, AVERTISSEMENT sans lui) ;
///     divergence de beneficiaire : une formalite de beneficiaires posterieure a la divergence active ; S123-125 : un dossier deja charge et non coche, ou deja traite.
/// </summary>
internal static class MotifsSurveillances
{
    /// <summary>TreeViewDossiersRCS.cs:735, au mot pres.</summary>
    internal const string Notification = "La radiation de ce dossier provoque la génération d'une notification, et ne peut être traitée de manière automatique. Veuillez utiliser le processus ROF si vous souhaitez effectuer une radiation d'office.";

    /// <summary>Les motifs d'un dossier ; <see cref="Depot"/> : le depot des comptes, dont l'effet est regle par nature.</summary>
    internal sealed record Motifs(string Blocage, string Avertissement, string Depot, bool Levee);

    internal static async Task<Dictionary<int, Motifs>> LireAsync(RechercheSurveillancesV2.Lecture lire, RechercheSurveillancesV2.Nature nature, string processus, bool greffe, string ids, CancellationToken ct)
    {
        var trouves = new Dictionary<int, Motifs>();
        var codes = await RechercheSurveillancesV2.CodesLeveeRadiationAsync(lire, ct);
        var parametres = codes.Select((c, i) => new SqlParameter($"@levee{i}", c)).Append(new SqlParameter("@nature", nature.Code)).ToArray();
        var radiation = processus == RechercheSurveillancesV2.Radiation;
        await using var r = await lire($"""
            SELECT s.Id, {(radiation ? "CASE WHEN s.TypeRcs = 'AC' OR SUBSTRING(s.TypeRcs, 2, 1) = '1' THEN CASE WHEN EXISTS (SELECT 1 FROM rcs.ImmatriculationExterieure AS h WHERE h.IdDossier = s.Id AND h.EstSupprimee = 0) THEN 1 ELSE 0 END ELSE 1 END" : "0")} AS Notifier,
                   lv.DateMention, lv.TypeMention,
                   {(greffe ? "db.NumeroDepot, db.DateDepot, db.DateCloture, rl.Le AS Relance" : "NULL AS NumeroDepot, NULL AS DateDepot, NULL AS DateCloture, NULL AS Relance")},
                   {(greffe && nature.DivergenceBe ? "be.Divergence, be.Formalite" : "NULL AS Divergence, NULL AS Formalite")},
                   {(greffe && nature.Code == "S123-125" ? "tr.Decochee, tr.Traitee, tr.Regularisee, tr.Relancee, tr.Mentionnee" : "NULL AS Decochee, NULL AS Traitee, NULL AS Regularisee, NULL AS Relancee, NULL AS Mentionnee")}
            FROM rcs.Dossier AS s
            {(codes.Count == 0 ? "OUTER APPLY (SELECT CONVERT(datetime2(0), NULL) AS DateMention, CONVERT(varchar(10), NULL) AS TypeMention) AS lv" : $"""
            OUTER APPLY (SELECT TOP (1) m.DateMention, m.TypeMention FROM rcs.Mention AS m WHERE m.IdDossier = s.Id AND m.DateMention IS NOT NULL AND (m.EstDiffusable = 1 OR m.EstDiffusableHistorique = 1)
                         AND m.TypeMention IN ({string.Join(", ", codes.Select((_, i) => $"@levee{i}"))}) ORDER BY m.DateMention DESC, m.Ordre) AS lv
            """)}
            {(greffe ? """
            OUTER APPLY (SELECT TOP (1) p.NumeroDepot, p.DateDepot, x.DateCloture FROM rcs.Action AS a JOIN rcs.Depot AS p ON p.Id = a.IdDepot JOIN rcs.Exercice AS x ON x.Id = p.IdExercice
                         WHERE a.IdDossier = s.Id AND EXISTS (SELECT 1 FROM rcs.EvenementRegistre AS e WHERE e.IdAction = a.Id AND e.TypeEvenement = 'DCA') ORDER BY x.DateCloture DESC, p.Id) AS db
            OUTER APPLY (SELECT MAX(CONVERT(date, l.DateRelance)) AS Le FROM rcs.Action AS a JOIN rcs.Diligence AS g ON g.IdActionRcs = a.Id AND g.NatureDiligence = @nature AND g.EtatDiligence = '1'
                         JOIN rcs.Relance AS l ON l.IdDiligence = g.Id WHERE a.IdDossier = s.Id) AS rl
            """ : "")}
            {(greffe && nature.DivergenceBe ? """
            OUTER APPLY (SELECT (SELECT MIN(v.CreeLe) FROM rcs.Divergence AS v JOIN rcs.Action AS a ON a.Id = v.IdAction WHERE a.IdDossier = s.Id AND v.Statut = 0) AS Divergence,
                                (SELECT MAX(e.DateEffet) FROM rcs.Action AS a JOIN rcs.EvenementRegistre AS e ON e.IdAction = a.Id JOIN rcs.TypeEvenementRegistre AS t ON t.Code = e.TypeEvenement AND t.EstBeneficiaire = 1
                                 WHERE a.IdDossier = s.Id AND a.IdInscriptionRegistre IS NOT NULL) AS Formalite) AS be
            """ : "")}
            {(greffe && nature.Code == "S123-125" ? """
            OUTER APPLY (SELECT (SELECT MAX(1) FROM rcs.Action AS a JOIN rcs.Diligence AS g ON g.IdActionRcs = a.Id WHERE a.IdDossier = s.Id AND g.NatureDiligence = 'S123-125' AND g.EtatDiligence = '8') AS Decochee,
                                d.Id AS Traitee, d.DateRegularisation AS Regularisee,
                                (SELECT MIN(l.DateRelance) FROM rcs.Relance AS l WHERE l.IdDiligence = d.Id AND ISNULL(l.TypeRelance, '') <> 'ROF') AS Relancee,
                                (SELECT MIN(l.DateRelance) FROM rcs.Relance AS l WHERE l.IdDiligence = d.Id AND l.TypeRelance = 'ROF') AS Mentionnee
                         FROM (SELECT 1 AS n) AS u OUTER APPLY (SELECT TOP (1) g.Id, g.DateRegularisation FROM rcs.Action AS a JOIN rcs.Diligence AS g ON g.IdActionRcs = a.Id
                              WHERE a.IdDossier = s.Id AND g.NatureDiligence = 'S123-125' AND g.EtatDiligence = '9' ORDER BY g.DateRegularisation DESC, g.Id) AS d) AS tr
            """ : "")}
            WHERE s.Id IN ({ids})
            """, ct, parametres);
        while (await r.ReadAsync(ct))
        {
            var avertissement = "";
            if (FormeLigne.DateDe(r, "DateMention") is { } levee) avertissement = $"Radiation levée le {FormeLigne.Date(levee)} ({FormeLigne.Texte(r, "TypeMention")})";
            if (FormeLigne.DateDe(r, "Divergence") is { } divergence && FormeLigne.DateDe(r, "Formalite") is { } formalite && formalite > divergence)
                avertissement = ListeSurveillancesV2.Ajouter(avertissement, $"Une formalité BE ({FormeLigne.Date(formalite)}) a été validée après la divergence active ({FormeLigne.Date(divergence)})");
            if (r["Decochee"] is not DBNull) avertissement = ListeSurveillancesV2.Ajouter(avertissement, "Vous avez déjà chargé mais non coché ce dossier précédemment en S123_125");
            if (r["Traitee"] is not DBNull)
            {
                // _GetTexteDejaTraiteS123_125 (DossierRCS.cs) : la relance, la mention d'office et la regularisation du fichier precedent.
                var suites = new[] { ("relancé le", "Relancee"), ("mention d'office le", "Mentionnee"), ("régularisé le", "Regularisee") }
                    .Where(x => FormeLigne.DateDe(r, x.Item2) is not null).Select(x => $"{x.Item1} {FormeLigne.Date(FormeLigne.DateDe(r, x.Item2)!.Value)}").ToList();
                avertissement = ListeSurveillancesV2.Ajouter(avertissement, $"Déjà traité en S123-125 (fichier précédent){(suites.Count > 0 ? $" : {string.Join(", ", suites)}" : "")}");
            }
            var depot = "";
            // Sans relance, RIG v2 garde le depot (dateRelance vaut alors la date minimale, DossierRCS.cs:3600).
            if (FormeLigne.DateDe(r, "DateDepot") is { } depose && !(FormeLigne.DateDe(r, "Relance") is { } relance && depose < relance))
                depot = $"Dernier dépôt des comptes : n°{FormeLigne.Texte(r, "NumeroDepot")} déposé le {FormeLigne.Date(depose)}"
                        + (FormeLigne.DateDe(r, "DateCloture") is { } cloture ? $" - date clôture : {FormeLigne.Date(cloture)}" : "");
            var notifier = Convert.ToInt32(r["Notifier"], CultureInfo.InvariantCulture) == 1;
            if (notifier || avertissement.Length > 0 || depot.Length > 0) trouves[r.GetInt32(0)] = new Motifs(notifier ? Notification : "", avertissement, depot, r["DateMention"] is not DBNull);
        }
        return trouves;
    }
}
