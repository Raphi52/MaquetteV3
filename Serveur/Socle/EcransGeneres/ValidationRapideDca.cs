using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « VALIDATION RAPIDE » d'une regularisation de DCA dematerialise (RIG v2, Release/2026.6.6 : FORM_DCA.cs:55-66 et :275-300,
/// PROC_DCA.PreparerValidationRegularisation, PROC_DCA.cs:2141). Le bouton n'existe que si le reglage DCADEMAT_VALIDATION_RAPIDE du greffe
/// vaut 1 (absent : 0) et pour une demande DCADEMAT reclamee (_IsRegularisationDcaDemat, PROC_DCA.cs:288-297). Il valide le depot en un
/// geste : dates de reception du jour quand elles manquent, reportees sur la date d'arrivee, elements reclames recus, facture sans passer par
/// son tableau ; un motif saisi l'interdit. Puis la regularisation suivante de l'alerte 59 (« Régularisations de DCA démat ») s'ouvre.
/// ECART VOULU : RIG v2 reserve la suivante (DMND_EN_COURS) ; la saisie de la V3 ne reserve aucune demande -- une demande qu'un agent traite
/// deja (EstEnCours) est sautee, et deux agents sur la meme ligne : le second est refuse, elle n'est plus en reclamation.
/// </summary>
internal static class ValidationRapideDca
{
    internal const string Champ = "Validation rapide", Reglage = "DCADEMAT_VALIDATION_RAPIDE";

    /// <summary>L'alerte de l'accueil « Régularisations de DCA démat » (LectureAlertes.Requetes).</summary>
    private const int Alerte = 59;

    // Les messages de RIG v2, au mot pres.
    internal const string NouveauMotif = "Validation rapide impossible : un nouveau motif de réclamation a été saisi.";
    internal const string AucuneAutre = "Aucune autre demande de l'alerte « Régularisations de DCA démat » n'est à traiter.";
    // RIG v2 n'a pas ces deux messages : il n'affiche pas le bouton.
    internal const string NonOuverte = "La validation rapide n'est pas ouverte dans ce greffe (paramètre " + Reglage + ").";
    internal const string PasUneRegularisation = "La validation rapide ne sert qu'à la régularisation d'un dépôt dématérialisé en réclamation : validez ce dépôt normalement.";

    internal static bool Demandee(GesteEnCours geste) => Brute(geste, EcrivainComptesAnnuels.EtapeReclamation, Champ).Length > 0;

    private static string Brute(GesteEnCours geste, string etape, string champ) => geste.Valeur(etape, champ)?.Trim() ?? "";

    /// <summary>
    /// Le champ saisi ; en validation rapide, une date de reception vide vaut aujourd'hui et devient la date d'arrivee, comme une saisie de
    /// l'agent (OnDateReceptionChanged, PROC_DCA.cs:2159) -- meme par-dessus la date que l'ecran a proposee a l'ouverture, celle de la
    /// reclamation : a plus de trois mois elle faisait refuser le geste (« semble erronée », vu a l'ecran le 31/12/2026).
    /// </summary>
    internal static string Saisi(GesteEnCours geste, string etape, string champ)
    {
        var saisi = Brute(geste, etape, champ);
        if (!Demandee(geste)) return saisi;
        var reporte = etape == EcrivainComptesAnnuels.EtapeExercices && champ == EcrivainComptesAnnuels.ChampArrivee
                      && Brute(geste, EcrivainComptesAnnuels.EtapeReclamation, ReclamationRefusV2.ChampDateReception).Length == 0;
        if (saisi.Length > 0 && !reporte) return saisi;
        return (etape, champ) switch
        {
            (EcrivainComptesAnnuels.EtapeReclamation, ReclamationRefusV2.ChampDateReception) => geste.Maintenant.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            (EcrivainComptesAnnuels.EtapeExercices, EcrivainComptesAnnuels.ChampArrivee) => Saisi(geste, EcrivainComptesAnnuels.EtapeReclamation, ReclamationRefusV2.ChampDateReception),
            _ => saisi,
        };
    }

    /// <summary>Ce qui interdit la validation rapide avant toute lecture du depot ; null : elle n'est pas demandee, ou elle est permise.</summary>
    internal static async Task<IssueGeste?> RefusAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!Demandee(geste)) return null;
        if (await FacturationV2.ReglageAsync(geste, Reglage, ct) != "1") return IssueGeste.Refuser(NonOuverte);
        string[] motifs = [ReclamationRefusV2.ChampDecision, ReclamationRefusV2.ChampCodeMotif, ReclamationRefusV2.ChampMotif, ReclamationRefusV2.ChampAutresMotifs];
        return motifs.FirstOrDefault(m => Brute(geste, EcrivainComptesAnnuels.EtapeReclamation, m).Length > 0) is { } saisi
            ? IssueGeste.Refuser(NouveauMotif, [IssueGeste.Champ(EcrivainComptesAnnuels.EtapeReclamation, saisi, NouveauMotif)])
            : null;
    }

    /// <summary>Le depot valide, et la regularisation suivante ; sans suivante, le message de RIG v2.</summary>
    internal static async Task<IssueGeste> AvecLaSuivanteAsync(GesteEnCours geste, IssueGeste.Fait fait, CancellationToken ct)
        => fait.Ids.FirstOrDefault() is { } id && await SuivanteAsync(geste, int.Parse(id, CultureInfo.InvariantCulture), ct) is { } suivante
            ? fait with { Suivante = suivante, Message = $"{fait.Message} Suivante : {suivante.Nom}." }
            : fait with { Message = $"{fait.Message} {AucuneAutre}" };

    /// <summary>La demande suivante de l'alerte 59, DCADEMAT reclamees seulement (celles que ce bouton valide), par numero decroissant : d'abord
    /// celles d'un numero plus petit que la demande validee, puis celles d'un numero plus grand.</summary>
    private static async Task<SaisieSuivante?> SuivanteAsync(GesteEnCours geste, int idValidee, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "edi.MessageComptes", ct)) return null;
        var alerte = LectureAlertes.Requetes.Single(r => r.Code == Alerte).Depuis;
        await using var r = await geste.LireAsync($"""
            WITH alerte AS (SELECT d.Id {alerte})
            SELECT TOP (1) s.NumeroGestion, x.DateCloture, q.NumeroDemande
            FROM alerte JOIN rcs.DemandeLiee AS q ON q.Id = alerte.Id
            JOIN rcs.Dossier AS s ON s.Id = q.IdDossier
            CROSS JOIN (SELECT NumeroDemande FROM rcs.Demande WHERE Id = @validee) AS v
            OUTER APPLY (SELECT TOP (1) DateCloture FROM rcs.Exercice WHERE IdDemandeReclamation = q.Id ORDER BY Id DESC) AS x
            WHERE q.Id <> @validee AND q.CodeFonction = 'DCADEMAT' AND q.Etat = 'N' AND ISNULL(q.EstEnCours, 0) = 0
            ORDER BY CASE WHEN q.NumeroDemande < v.NumeroDemande THEN 0 ELSE 1 END, q.NumeroDemande DESC
            """, ct, new SqlParameter("@validee", idValidee));
        if (!await r.ReadAsync(ct)) return null;
        return new SaisieSuivante($"demande {r.GetString(2).Trim()}", Saisies(r.GetString(0), r.IsDBNull(1) ? null : r.GetDateTime(1)));
    }

    /// <summary>Ce qu'une regularisation apporte a la saisie : son dossier, son origine et la cloture de l'exercice reclame.</summary>
    internal static Dictionary<string, string> Saisies(string numeroGestion, DateTime? cloture)
    {
        var saisies = new Dictionary<string, string>
        {
            [GesteEcran.Cle(EcrivainComptesAnnuels.EtapeDossier, EcrivainComptesAnnuels.ChampOrigine)] = EcrivainComptesAnnuels.OrigineDemat,
            [GesteEcran.Cle(EcrivainComptesAnnuels.EtapeDossier, EcrivainComptesAnnuels.ChampNumero)] = numeroGestion.Replace(" ", "", StringComparison.Ordinal),
        };
        if (cloture is { } c) saisies[GesteEcran.Cle(EcrivainComptesAnnuels.EtapeExercices, EcrivainComptesAnnuels.ChampCloture)] = c.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return saisies;
    }
}
