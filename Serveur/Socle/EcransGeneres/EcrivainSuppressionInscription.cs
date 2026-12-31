using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Supprimer une inscription » (PROC_XXINS) : une inscription saisie par erreur quitte le registre avec tout ce qu'elle porte. Plan-502d009e, lot 5, 30/12/2026.
///
/// SOURCE : RIG\DLL\Processus\Inscriptions\PROC_XXINS\PROC_XXINS.cs ; Inscription.IsSupprimable (Inscription.cs:2049-2091) ; Inscription.Delete (:1485-1680).
///   - refusée si elle vient des inscriptions en masse, au message de RIG v2 (:2052-2055) ; une demande en cours sur elle la refuse aussi (OPE_NUM_INSCRIPTION.cs:149-186) ;
///   - radiée ou périmée, elle se supprime : IsSupprimable ne le regarde pas ;
///   - les demandes restent, sans l'inscription ; l'inscription qui la renouvelait perd son lien ; tout le reste est effacé, après copie (RIG v2 l'historise, V3 : soc.LigneSupprimee) ;
///   - case « Libérer le numéro » : Numerotation.Restituer, à la série du type et à l'année écrite en tête du numéro (OPE_OPTIONS_SUPPR._GetAnneeNumeroInscription, RIG v2 2026.6.6, #2430), sinon celle de l'inscription ; un refus annule toute la suppression ;
///   - la trace : une demande XXINS validée, « Suppression de l'inscription N - Avec (ou Sans) libération du numéro N », numéro indicatif N, sans inscription ; ni facture ni édition.
///   - une hypothèque maritime attend la fin de son envoi au portail des sûretés mobilières (:2056-2085, EtatMaritimeV2) ; RIG v2 ne dit pas la suppression au portail : la requête n'en est pas écrite ;
///   - toute autre inscription sur bateau se supprime comme les autres ; son bateau garde sa fiche.
/// </summary>
internal sealed class EcrivainSuppressionInscription : IEcrivainEcran
{
    public string Procedure => "PROC_XXINS";
    public string Ecran => "Supprimer une inscription";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Confirmer];

    internal const string Processus = "XXINS", Section = "Suppression", ChampLiberer = "Libérer le numéro d'inscription";

    /// <summary>Le motif du numéro rendu, au mot près de RIG v2 (PROC_XXINS.cs).</summary>
    private const string MotifLiberation = "Suppression Inscription avec libération du numéro";

    internal const string RefusEnMasse = "Cette inscription vient d'un lot validé dans « Inscriptions en masse » : elle ne se supprime pas.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var liberer = DemandeInscriptionV2.Coche(geste.Valeur(Section, ChampLiberer));
        var (cible, refus) = await DemandeInscriptionV2.CibleAsync(geste, Processus, "la suppression",
            (i, _) => $"Suppression de l'inscription {i.Numero} - {(liberer ? "Avec" : "Sans")} libération du numéro {i.Numero}", ct);
        if (cible is null) return refus!;
        var (inscription, demande) = cible;
        if (demande.Id != 0) return IssueGeste.Refuser("Choisissez une seule inscription dans la liste.");
        if (await EnMasseAsync(geste, inscription.Id, ct)) return IssueGeste.Refuser(RefusEnMasse);
        if (await DemandeInscriptionV2.RefusEntreeAsync(geste, cible, false, false, ct) is { } enCours) return IssueGeste.Refuser(enCours);
        var serie = liberer ? await EcrivainInscriptionsEndettement.ParametreAsync(geste, inscription.Type, "TypeNumeroMetier", inscription.Date, ct) : null;
        if (liberer && string.IsNullOrWhiteSpace(serie))
            return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampLiberer, "La série de numéros de ce type d'inscription n'est pas réglée pour ce greffe : le numéro ne peut pas être libéré. Décochez la case."));
        var (disparait, _) = await ConsequencesAsync((sql, p) => geste.LireAsync(sql, ct, p), inscription.Id, inscription.Numero, ct);
        geste.Calculer($"L'inscription {inscription.Numero} sera supprimée, son numéro {(liberer ? "libéré" : "gardé")}.{(liberer ? " Si ce numéro ne peut pas être libéré, rien ne sera supprimé." : "")}");
        var annee = liberer ? await AnneeDuNumeroAsync(geste, serie!, inscription.Numero, ct) ?? inscription.Date.Year : inscription.Date.Year;
        if (annee != inscription.Date.Year)
            geste.Calculer($"Le numéro {inscription.Numero} a été attribué en {annee}, alors que la date d'inscription est en {inscription.Date.Year}. Il sera libéré dans les numéros de {annee}.");

        var (creee, refusDemande) = await DemandeInscriptionV2.ValiderAsync(geste, demande, demande.Nom, inscription.Id, inscription.Numero, null, null, ct);
        if (creee is null) return IssueGeste.Refuser(refusDemande!);
        await SuretesRcs.SupprimerAsync(geste, inscription.Id, ct);
        var numero = "numéro gardé";
        if (liberer)
        {
            var rendu = await geste.RestituerNumeroAsync(new DemandeRestitution(serie!, inscription.Numero, MotifLiberation, annee), ct);
            if (rendu.Code != 0) return IssueGeste.Refuser(IssueGeste.Champ(Section, ChampLiberer, $"Le numéro {inscription.Numero} n'a pas pu être libéré, l'inscription n'est donc pas supprimée : {(rendu.Issue == IssuesRestitution.JamaisDonne ? "la numérotation du greffe ne l'a pas donné" : "la numérotation du greffe ne le reconnaît pas")}. Décochez la case pour supprimer l'inscription en gardant son numéro."));
            numero = rendu.Issue switch { IssuesRestitution.Rendu => "numéro libéré", IssuesRestitution.DejaRendu => "numéro déjà libéré", _ => "numéro perdu : ce greffe ne redonne pas ceux de cette série" };
        }
        return IssueGeste.Ecrit($"Inscription {inscription.Numero} supprimée, {numero} ; demande {creee.Numero} validée.", [creee.Id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("dossier", $"l'inscription {inscription.Numero}", inscription.Id.ToString(CultureInfo.InvariantCulture), "a supprime",
                new { inscription.Numero, inscription.Type, Date = FormeLigne.Date(inscription.Date), Contenu = string.Join(", ", disparait.Select(l => $"{l[0]} : {l[1]}")) },
                new { NumeroLibere = liberer, Demande = creee.Numero }));
    }

    /// <summary>L'année écrite en tête du numéro, quand la série la met en tête sur 4 chiffres ; null si la série ne le fait pas ou si l'année n'est pas
    /// plausible (OPE_OPTIONS_SUPPR.cs:76-98).</summary>
    private static async Task<int?> AnneeDuNumeroAsync(GesteEnCours geste, string serie, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) c.Structure, c.CodageAnnee FROM num.Compteur AS s JOIN num.Compteur AS c ON c.Type = ISNULL(NULLIF(RTRIM(s.Redirection), ''), s.Type)
            WHERE s.Type = @serie ORDER BY c.Annee DESC
            """, ct, new SqlParameter("@serie", serie));
        if (!await r.ReadAsync(ct) || !FormeLigne.Texte(r, "Structure").StartsWith('A') || Convert.ToInt32(r["CodageAnnee"], CultureInfo.InvariantCulture) != 4) return null;
        return numero.Length > 4 && int.TryParse(numero[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var annee) && annee is >= 1900 and <= 2100 ? annee : null;
    }

    /// <summary>L'inscription vient d'un lot reçu par fichier (Inscription.IsFromInscriptionEnMasse, Inscription.cs:836).</summary>
    private static async Task<bool> EnMasseAsync(GesteEnCours geste, int inscription, CancellationToken ct)
    {
        if (!(await geste.ColonnesAsync("v2.EDI_IM_INSCRIPTION", ct)).Contains("IMINS_ID_INSCR")) return false;
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.EDI_IM_INSCRIPTION WHERE IMINS_ID_INSCR = @i", ct, new SqlParameter("@i", inscription));
        return await r.ReadAsync(ct);
    }

    /// <summary>Ce que la suppression emporte (élément, nombre) et ce qui reste (élément, ce qu'il devient) : la fiche le montre avant la confirmation, le journal le garde.</summary>
    internal static async Task<(List<string[]> Disparait, List<string[]> Reste)> ConsequencesAsync(Func<string, SqlParameter[], Task<SqlDataReader>> lire, int inscription, string numero, CancellationToken ct)
    {
        SqlParameter[] Id() => [new("@i", inscription)];
        var (disparait, reste) = (new List<string[]> { new[] { $"L'inscription {numero}", "1" } }, new List<string[]>());
        await using (var r = await lire($"""
            SELECT e.Rang, e.Element, COUNT(*) AS Nombre FROM (
                SELECT CASE Qualite WHEN N'Debiteur' THEN 1 WHEN N'Creancier' THEN 2 ELSE 3 END AS Rang, CASE Qualite WHEN N'Debiteur' THEN N'Débiteurs' WHEN N'Creancier' THEN N'Créanciers' ELSE N'Autres personnes citées' END AS Element
                FROM rcs.PartieSurete WHERE IdSurete = @i
                UNION ALL SELECT 4, N'Biens concernés' FROM rcs.BienGreve WHERE IdSurete = @i
                UNION ALL SELECT 5, N'Parts nanties' FROM rcs.PartsNanties AS p JOIN rcs.BienGreve AS b ON b.Id = p.IdBienGreve WHERE b.IdSurete = @i
                UNION ALL SELECT 6, N'Actes' FROM rcs.ActeSurete WHERE IdSurete = @i OR IdFormalite IN (SELECT Id FROM rcs.FormaliteSurete WHERE IdSurete = @i)
                UNION ALL SELECT CASE Nature WHEN N'Mention' THEN 7 ELSE 8 END, CASE Nature WHEN N'Mention' THEN N'Mentions marginales' ELSE N'Radiation' END FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature <> N'Inscription'
                UNION ALL SELECT 9, N'Commentaires' FROM rcs.Note WHERE IdSurete = @i
                UNION ALL SELECT 10, N'Commandes d''état d''endettement' FROM rcs.CommandeEtatSurete WHERE IdSurete = @i OR IdPartieSurete IN (SELECT Id FROM rcs.PartieSurete WHERE IdSurete = @i)
            ) AS e GROUP BY e.Rang, e.Element ORDER BY e.Rang
            """, Id()))
            while (await r.ReadAsync(ct)) disparait.Add([r.GetString(1), r.GetInt32(2).ToString(CultureInfo.InvariantCulture)]);
        await using (var r = await lire("""
            SELECT DISTINCT d.Id, d.NumeroDemande, d.Nom FROM rcs.DemandeObjet AS o JOIN rcs.Demande AS d ON d.Id = o.IdDemande
            WHERE o.IdSurete = @i OR o.IdFormaliteSurete IN (SELECT Id FROM rcs.FormaliteSurete WHERE IdSurete = @i) ORDER BY d.Id
            """, Id()))
            while (await r.ReadAsync(ct)) reste.Add([$"Demande {FormeLigne.Texte(r, "NumeroDemande")} · {TypesInscription.NomDeDemande(FormeLigne.Texte(r, "Nom"))}", "Gardée, sans lien avec l'inscription"]);
        await using (var r = await lire("SELECT NumeroInscription FROM rcs.Surete WHERE IdSuretePrecedente = @i ORDER BY Id", Id()))
            while (await r.ReadAsync(ct)) reste.Add([$"Inscription {FormeLigne.Texte(r, "NumeroInscription")}, qui la renouvelle", "Gardée, sans inscription précédente"]);
        await using (var r = await lire("SELECT a.NumeroInscription FROM rcs.Surete AS i JOIN rcs.Surete AS a ON a.Id = i.IdSuretePrecedente WHERE i.Id = @i", Id()))
            while (await r.ReadAsync(ct)) reste.Add([$"Inscription {FormeLigne.Texte(r, "NumeroInscription")}, qu'elle renouvelait", "Inchangée : elle reste radiée et non renouvelable"]);
        return (disparait, reste);
    }
}
