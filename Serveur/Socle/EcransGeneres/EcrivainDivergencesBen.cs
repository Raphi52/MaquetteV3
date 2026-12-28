using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Divergences BEN » (PROC_DBEN_ALERT) : « Terminer le signalement » des divergences ouvertes cochees (Id = la divergence), avec le
/// motif et le commentaire saisis. Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurDivergencesBen.cs. Lot 7 du plan-0b5d53ce
/// (03/12/2026).
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_DBEN. Le tableau de bord PROC_DBEN_ALERT est en lecture seule
/// (FORM_DBEN_ALERT.cs:12-14) : « Visualiser le signalement » ouvre la divergence dans PROC_DBEN, qui la traite. La version « Rabillon »
/// de PROC_DBEN (Traiter / Supprimer, PROC_DBEN._DoSauverRabillon, PROC_DBEN.cs:526-660) est COUPEE (DbenHelper.SkipVersionRabillon =
/// true, DbenHelper.cs:3 ; PROC_DBEN.cs:118, ETP_DIVERGENCES.cs:39-46) : RIG v2 traite aujourd'hui un signalement par PROC_SIGNALEMENT
/// (onglet Signalements, OPE_SIGNALEMENTS.cs:755-792), dont la V3 reprend le geste qui vaut pour une divergence ouverte :
///   « Terminer » (ETP_TERMINER._DoSauve, PROC_SIGNALEMENT\Terminer\ETP_TERMINER.cs:62-69 ; OPE_STATUS.cs:96-108 pour le motif) :
///   DIVER_STATUS = 2 (Termine, RigMetier Divergence\Divergence.cs:17-29), DIVER_DATE_MODIFICATION du moment, DIVER_CODE_MOTIF selon la
///   case cochee -- « Terminé » vide, « Absence déjà portée » DPABSBE, « Doublon » DPDOUBLON (OPE_STATUS._GetCodeMotifTermine, :104-109) --,
///   DIVER_COMMENTAIRES_MOTIF le commentaire (OPE_TERMINER.cs:41) ; puis la demande du signalement, TERMINEE (ETP_TERMINER.cs:71-75) :
///   une demande DBEN « Divergence sur le dossier <numero> déclarer par <demandeur> » (le nom de PROC_DBEN.cs:705, au mot pres), sur le
///   dossier, etat T. La divergence quitte la liste (le lecteur ne lit que DIVER_STATUS = 0).
/// CONTROLES, dans l'ordre, avant toute ecriture (la ligne fautive passe en rouge, rien n'est ecrit pour elle ; les autres lignes cochees
/// sont terminees dans la meme transaction -- RIG v2 termine un signalement a la fois, la V3 en fait un lot, resultat ligne par ligne :
/// lot 49 du plan-0b5d53ce) :
///   1. au moins une ligne cochee ; le motif est l'un des trois (a defaut, « Terminé ») ;
///   2. chaque divergence existe et est OUVERTE (statut 0) -- une divergence traitee ou terminee n'est pas « terminable »
///      (_AllowTerminer, OPE_SIGNALEMENTS.cs:769-775) ;
///   3. une divergence DEMATERIALISEE ne se termine pas ici : RIG v2 ne le permet pas (_AllowTerminer) -- elle se clot par sa reponse au
///      portail. RIG v2 la reconnait a son message recu (Divergence.IsDemat, Divergence.cs:198-201), la V3 a son origine « Signalement » :
///      seule la reception du message l'ecrit, dans la meme transaction (BeDivergenceEdiEntrant.cs:741 et 1056 ; 288 pour 288 dans RIG_DEV).
/// Les signalements RECUS DU PORTAIL s'acceptent, se refusent, se rattachent a un beneficiaire et se remettent en vigueur : DecisionsSignalementV2.cs (lot 32 du plan-9ec7f16d, 25/12/2026).
/// Traces : famille « dossier », « a modifie », le statut avant et apres ; la demande, famille « demande ».
/// </summary>
internal sealed class EcrivainDivergencesBen : IEcrivainEcran
{
    public string Procedure => "PROC_DBEN_ALERT";
    public string Ecran => "Divergences BEN";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste et les saisies du descripteur (Surveiller.cs), au mot pres.</summary>
    internal const string Terminer = "Terminer le signalement", ChampMotif = "Motif", ChampCommentaire = "Commentaire";

    /// <summary>Les cases de OPE_STATUS (ultStatusTermine, ultStatusAbsDejaPortee, ultStatusDoublon) et leur code (:104-109).</summary>
    internal static readonly IReadOnlyDictionary<string, string> Motifs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Terminé"] = "", ["Absence déjà portée"] = "DPABSBE", ["Doublon"] = "DPDOUBLON",
    };

    private sealed record Lue(int Id, int IdDossier, string NumeroGestion, string Demandeur, int Statut, bool Demat);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (DecisionsSignalementV2.Gestes.Contains(geste.Demande.Nom)) return await DecisionsSignalementV2.JouerAsync(geste, ct);
        if (geste.Demande.Nom != Terminer) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune divergence n'est selectionnée.");
        var texteMotif = (geste.Demande.Valeurs.GetValueOrDefault(ChampMotif) ?? "").Trim();
        if (texteMotif.Length == 0) texteMotif = "Terminé";
        if (!Motifs.TryGetValue(texteMotif, out var codeMotif))
            return IssueGeste.Refuser(new ChampEnErreur(ChampMotif, $"« {texteMotif} » n'est pas un motif de RIG v2 : {string.Join(", ", Motifs.Keys)}."));
        var commentaire = (geste.Demande.Valeurs.GetValueOrDefault(ChampCommentaire) ?? "").Trim();

        var lues = new List<Lue>();
        var refus = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || await LireAsync(geste, n, ct) is not { } d)
            {
                refus.Add(IssueGeste.Ligne(id, $"La divergence {id} n'est plus dans la base du greffe : relisez la liste."));
                continue;
            }
            if (d.Statut != 0) refus.Add(IssueGeste.Ligne(id, $"La divergence du dossier {FormeLigne.NumeroGestion(d.NumeroGestion)} n'est plus ouverte : elle est déjà {(d.Statut == 1 ? "traitée" : "terminée")}."));
            else if (d.Demat) refus.Add(IssueGeste.Ligne(id, $"La divergence du dossier {FormeLigne.NumeroGestion(d.NumeroGestion)} est un signalement dématérialisé : RIG v2 ne le termine pas ici, il se clôt par sa réponse au portail."));
            else lues.Add(d);
        }
        if (lues.Count == 0) return IssueGeste.Refuser([.. refus]);

        var traces = new List<TraceGeste>();
        foreach (var d in lues)
        {
            await geste.EcrireAsync("""
                UPDATE rcs.Divergence SET Statut = 2, ModifieLe = @maintenant, MotifDivergence = NULLIF(@motif, ''), CommentaireMotif = ISNULL(NULLIF(@commentaire, ''), CommentaireMotif)
                WHERE Id = @id AND Statut = 0
                """, ct,
                new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@motif", codeMotif), new SqlParameter("@commentaire", commentaire),
                new SqlParameter("@id", d.Id));
            // La demande du signalement, terminee (ETP_TERMINER.cs:71-75), au nom de PROC_DBEN.cs:705.
            var (demande, refusDemande) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, "DBEN", "T", ct); // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : le signalement DBEN termine n'avait ni arrivee ni ligne du rapport (CreationV2.cs:386)
            if (demande is null) return IssueGeste.Refuser(refusDemande!);
            await geste.EcrireAsync($"""
                UPDATE rcs.Demande SET Nom = LEFT(@nom, 255), NumeroIndicatif = LEFT(@numero, 14) WHERE Id = @id;{DemandesRcs.Lier("IdDossier", "@dossier", "@id")}
                """, ct, new SqlParameter("@nom", $"Divergence sur le dossier {d.NumeroGestion} déclarer par {d.Demandeur}"),
                new SqlParameter("@numero", d.NumeroGestion), new SqlParameter("@dossier", d.IdDossier), new SqlParameter("@id", demande.Id));
            var texte = d.Id.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("dossier", $"la divergence {texte} du dossier {FormeLigne.NumeroGestion(d.NumeroGestion)}", texte, "a modifie",
                new Dictionary<string, string> { ["Statut"] = "en attente de la société" },
                new Dictionary<string, string> { ["Statut"] = "terminé", ["Motif"] = texteMotif, ["Demande"] = demande.Numero }));
        }
        var nb = lues.Count;
        var message = $"{(nb > 1 ? $"{nb} signalements de divergence terminés" : "Signalement de divergence terminé")} ({texteMotif}) : " +
                      $"{(nb > 1 ? "ils quittent" : "il quitte")} la liste des divergences ouvertes.";
        if (refus.Count > 0) message += refus.Count > 1 ? $" {refus.Count} lignes refusées en rouge : rien n'est écrit pour elles." : " 1 ligne refusée en rouge : rien n'est écrit pour elle.";
        return new IssueGeste.Fait(message, [.. traces], [.. lues.Select(d => d.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. refus] };
    }

    /// <summary>La divergence <paramref name="id"/>, verrouillee pour le geste : son dossier, son demandeur, son statut, et si elle est
    /// dematerialisee ; null si elle n'existe pas.</summary>
    private static async Task<Lue?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT d.IdDossier, s.NumeroGestion, d.Demandeur, d.Statut, CASE WHEN d.Origine = N'Signalement' THEN 1 ELSE 0 END AS Demat
            FROM rcs.Divergence AS d WITH (UPDLOCK) JOIN rcs.Dossier AS s ON s.Id = d.IdDossier
            WHERE d.Id = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Lue(id, Convert.ToInt32(r["IdDossier"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "NumeroGestion"),
            FormeLigne.Texte(r, "Demandeur"), Convert.ToInt32(r["Statut"], CultureInfo.InvariantCulture),
            Convert.ToInt32(r["Demat"], CultureInfo.InvariantCulture) == 1);
    }
}
