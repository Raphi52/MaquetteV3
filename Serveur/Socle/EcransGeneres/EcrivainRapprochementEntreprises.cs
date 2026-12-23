using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Entreprises;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Rapprocher des entreprises » (PROC_RCS_RAPP ; TRA-015, lot 10 du plan-78e3a1ea) : les trois boutons de l'opération, chacun un processus
/// de RIG v2 sur le dossier coché -- « Rapprocher » (RCS_RAPP), « Dissocier » (RCS_DISS), « Corriger l'entreprise » (XENTREP). Mode
/// d'emploi : EcrivainEcran.cs ; les lignes : LecteurRapprochementEntreprises.cs.
///
/// LES REGLES sont celles des routes de TRA-015 (Serveur/Socle/Entreprises/GestesEntreprises.cs : refus de ULT_RAPP_VERIF.cls et
/// ULT_DISS_VERIF.cls au mot près, reports de ULT_1RAPPROCHE.cls, nouvelle entreprise de ULT_9DISS.cls, état VAX de ULT_XENTREP.cls),
/// jouées ICI dans la transaction du geste : le socle valide (journal des gestes, famille « entreprise ») ou annule (refus, « Vérifier »).
/// Aucune règle n'est recopiée.
/// CE QUE L'ECRAN AJOUTE :
///   1. LE DROIT DE CHAQUE BOUTON : l'écran s'ouvre avec l'une des trois fonctions (DroitsDesGestes.cs) ; chaque bouton exige la sienne,
///      comme chaque entrée du menu de RIG v2 (FormRigClientAccueil.cs:1925-1947) : « Vous n'êtes pas autorisé à exécuter le processus
///      '<code>'. » (EditionsEtatsV2.NonAutorise), rien d'écrit ;
///   2. UN SEUL DOSSIER coché, comme le processus de RIG v2 lancé sur un dossier ;
///   3. LA DESTINATION d'un rapprochement : le numéro de gestion saisi (« 2011B00932 » ou « 2011 B 00932 »), résolu en dossier ; vide,
///      « Une nouvelle entreprise doit être sélectionnée. » (ULT_RAPP_VERIF.cls), le champ en rouge ;
///   4. L'IDENTITE : les champs remplis de « Nouvelle identité » remplacent ceux de l'entreprise du dossier (un champ vide garde sa
///      valeur) ; « Dissocier » sans aucun champ rempli reprend l'identité de l'entreprise quittée (écart « à valider » de TRA-015).
/// </summary>
internal sealed class EcrivainRapprochementEntreprises : IEcrivainEcran
{
    public string Procedure => "PROC_RCS_RAPP";

    public string Ecran => "Rapprocher des entreprises";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Confirmer];

    /// <summary>Les boutons du descripteur, au mot près.</summary>
    internal const string Rapprocher = "Rapprocher", Dissocier = "Dissocier", Corriger = "Corriger l'entreprise";

    /// <summary>Les sections et champs du descripteur, au mot près.</summary>
    internal const string SectionRapprochement = "Rapprochement", Destination = "Numéro de gestion de destination", SectionIdentite = "Nouvelle identité";

    internal const string UnSeulDossier = "Cochez un seul dossier : le processus de RIG v2 se lance sur un dossier à la fois.";
    internal const string MemeIdentite = "L'identité saisie est déjà celle de l'entreprise : rien n'est modifié.";

    internal static string DestinationInconnue(string numero) => $"Aucun dossier du registre ne porte le numéro de gestion « {numero} ».";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (nom, fonction) = geste.Demande.Nom switch
        {
            Dissocier => (Dissocier, RoutesEntreprises.FonctionDissocier),
            Corriger => (Corriger, RoutesEntreprises.FonctionCorriger),
            _ => (Rapprocher, RoutesEntreprises.FonctionRapprocher),
        };
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, fonction, ct)) return IssueGeste.Refuser(EditionsEtatsV2.NonAutorise(fonction));
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var dossier))
            return IssueGeste.Refuser(UnSeulDossier);
        if (await LectureEntreprises.DossierAsync(geste.Base, geste.Transaction, dossier, ct) is not { } lu)
            return IssueGeste.Refuser(GestesEntreprises.MessageDossierIntrouvable(dossier));

        var issue = nom switch
        {
            Dissocier => await DissocierAsync(geste, dossier, lu.IdEntreprise, ct),
            Corriger => await CorrigerAsync(geste, lu.IdEntreprise, ct),
            _ => await RapprocherAsync(geste, dossier, ct),
        };
        if (issue.Refus is { } refus) return refus;
        var e = issue.Entreprise!;
        if (!e.Fait) return IssueGeste.Refuser(e.Message!);
        if (e.Verbe is null) return IssueGeste.Refuser(MemeIdentite);   // rien n'a changé : rien n'est écrit

        var relue = await LectureEntreprises.FicheAsync(geste.Base, geste.Transaction, e.IdEntreprise!.Value, ct);
        var numero = FormeLigne.NumeroGestion(lu.Dossier.NumeroGestion);
        var message = nom switch
        {
            Dissocier => $"Dossier {numero} dissocié : il porte la nouvelle entreprise {relue?.Denomination} (n° {e.IdEntreprise}).",
            Corriger => $"Entreprise corrigée : {relue?.Denomination}.",
            _ => $"Rapprochement fait : le dossier {numero} et son entreprise sont rapprochés de {relue?.Denomination} ({string.Join(", ", relue?.Dossiers.Select(x => FormeLigne.NumeroGestion(x.NumeroGestion)) ?? [])}) ; l'entreprise rapprochée est supprimée.",
        };
        var avertissements = e.Avertissements ?? [];
        if (avertissements.Length > 0) message += " " + string.Join(" ", avertissements);
        return new IssueGeste.Fait(message, [new TraceGeste("entreprise", e.Objet!, e.IdObjet, e.Verbe, e.Avant, e.Apres)], [id])
        {
            Avertissement = avertissements.Length > 0,
        };
    }

    /// <summary>Ce qu'un bouton rend : un refus de l'écran (droit, saisie), ou l'issue du geste de TRA-015.</summary>
    private sealed record Issue(IssueGeste? Refus, IssueEntreprise? Entreprise);

    private static async Task<Issue> RapprocherAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        var saisi = (geste.Valeur(SectionRapprochement, Destination) ?? "").Replace(" ", "", StringComparison.Ordinal).Trim();
        if (saisi.Length == 0)
            return new(IssueGeste.Refuser(IssueGeste.Champ(SectionRapprochement, Destination, GestesEntreprises.MessageDestination)), null);
        int? destination = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.Dossier WHERE Genre = 'Rcs' AND REPLACE(NumeroGestion, ' ', '') = @numero ORDER BY Id", ct,
                         new SqlParameter("@numero", saisi)))
            if (await r.ReadAsync(ct)) destination = r.GetInt32(0);
        if (destination is null)
            return new(IssueGeste.Refuser(IssueGeste.Champ(SectionRapprochement, Destination, DestinationInconnue(saisi))), null);
        return new(null, await GestesEntreprises.RapprocherAsync(geste.Base, geste.Transaction,
            new DemandeRapprochement(dossier, destination, null), ct));
    }

    private static async Task<Issue> DissocierAsync(GesteEnCours geste, int dossier, int? idEntreprise, CancellationToken ct)
    {
        IdentiteEntreprise? identite = null;
        if (Saisies(geste).Count > 0 && idEntreprise is { } e && await LectureEntreprises.FicheAsync(geste.Base, geste.Transaction, e, ct) is { } f)
            identite = Fusionner(GestesEntreprises.IdentiteDe(f), Saisies(geste));
        return new(null, await GestesEntreprises.DissocierAsync(geste.Base, geste.Transaction, new DemandeDissociation(dossier, identite, null), geste.Maintenant, ct));
    }

    private static async Task<Issue> CorrigerAsync(GesteEnCours geste, int? idEntreprise, CancellationToken ct)
    {
        if (idEntreprise is not { } e || await LectureEntreprises.FicheAsync(geste.Base, geste.Transaction, e, ct) is not { } f)
            return new(IssueGeste.Refuser(GestesEntreprises.MessageSansEntreprise), null);
        var identite = Fusionner(GestesEntreprises.IdentiteDe(f), Saisies(geste));
        return new(null, await GestesEntreprises.CorrigerAsync(geste.Base, geste.Transaction, new CorrectionEntreprise(e, identite, null), geste.Maintenant, ct));
    }

    /// <summary>Les champs remplis de « Nouvelle identité », par libellé du descripteur.</summary>
    private static Dictionary<string, string> Saisies(GesteEnCours geste)
        => Champs.Select(c => (c, v: geste.Valeur(SectionIdentite, c)?.Trim()))
                 .Where(x => !string.IsNullOrEmpty(x.v)).ToDictionary(x => x.c, x => x.v!, StringComparer.Ordinal);

    private static readonly string[] Champs = ["Civilité", "Dénomination", "Nom", "Prénom", "Nom d'usage", "Sigle", "SIREN", "Forme juridique", "Code NAF"];

    /// <summary>L'identité <paramref name="actuelle"/>, chaque champ saisi remplaçant le sien.</summary>
    private static IdentiteEntreprise Fusionner(IdentiteEntreprise actuelle, IReadOnlyDictionary<string, string> s)
    {
        string? V(string libelle, string? avant) => s.TryGetValue(libelle, out var v) ? v : avant;
        return new IdentiteEntreprise(V("Civilité", actuelle.Civilite), V("Dénomination", actuelle.Denomination), V("Nom", actuelle.Patronyme),
            V("Prénom", actuelle.Prenom), V("Nom d'usage", actuelle.NomUsage), V("Sigle", actuelle.Sigle), V("SIREN", actuelle.Siren),
            V("Forme juridique", actuelle.FormeJuridique), V("Code NAF", actuelle.CodeNaf));
    }
}
