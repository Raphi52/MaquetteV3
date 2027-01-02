using System.Globalization;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Éditer la liste » de « Échéances des procédures collectives » (SURVPC de RIG v2, lot 32 du plan-30d57fd7) : la demande du processus, validée et sans nom (les 40 de RIG_DEV depuis 2025), et la
/// liste entière de la recherche dans un document Word, rangé et placé dans la file des éditions. RIG v2 imprime son état (EDIT_SURVPC, REGISTRE_PC) sans en garder l'édition.
/// </summary>
internal sealed class EcrivainSurveillancePc : IEcrivainEcran
{
    public string Procedure => "PROC_SURVPC";
    public string Ecran => "Échéances des procédures collectives";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Editer = "Éditer la liste";
    private static readonly string[] Entetes = ["Numéro", "Affaire", "Évènement attendu", "Échéance", "Dernière instance", "Audience"];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Editer) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        string? Critere(string nom) => geste.Demande.Valeurs.GetValueOrDefault(nom) is { } v && !string.IsNullOrWhiteSpace(v) ? v : null;
        var (sql, parametres, refus) = LecteurSurveillancePc.Requete(Critere, null, geste.Maintenant, int.MaxValue);
        if (refus is not null) return IssueGeste.Refuser(new ChampEnErreur(LecteurSurveillancePc.CriterePeriode, refus));

        var lignes = new List<string[]>();
        await using (var r = await geste.LireAsync(sql, ct, parametres))
            while (await r.ReadAsync(ct)) lignes.Add(LecteurSurveillancePc.Cellules(r, FormeLigne.Date));
        if (lignes.Count == 0) return IssueGeste.Refuser("Aucune échéance dans cette période : rien à éditer.");

        var (du, au, _) = LecteurSurveillancePc.Periode(Critere(LecteurSurveillancePc.CriterePeriode), geste.Maintenant);
        var evenement = Critere(LecteurSurveillancePc.CritereAutre) ?? Critere(LecteurSurveillancePc.CritereEvenement) ?? LecteurSurveillancePc.FinPeriode;
        var titre = $"Échéances des procédures collectives du {FormeLigne.Date(du)} au {FormeLigne.Date(au)} - {evenement}";
        var enTete = new List<string> { titre };
        if (string.Join(" ", new[] { Critere(LecteurSurveillancePc.CritereFonction), Critere(LecteurSurveillancePc.CritereMandataire) }.Where(x => x is not null)) is { Length: > 0 } organe)
            enTete.Add($"Mandataire : {organe}");

        var (demande, numero, refusDemande) = await EditionsV2.DemandeProcessusValideeAsync(geste, "SURVPC", null, ct);
        if (refusDemande is not null) return IssueGeste.Refuser(refusDemande);
        var document = await EcrivainListeDeliberes.RangerAsync(geste, DocumentWord.Paysage(enTete, $"Total : {lignes.Count}", Entetes, lignes), FormattableString.Invariant($"Echeances-PC-{du:yyyyMMdd}-{au:yyyyMMdd}.docx"), ct);
        var edition = await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(titre, "FUSION_ASPOSE"), titre, null, null, null, null, ct,
            new Dictionary<string, object?> { ["LibelleSource"] = Ecran, ["Etat"] = "E", ["NumeroDocument"] = document, ["EstImprimee"] = false });
        return new IssueGeste.Fait($"Liste de {lignes.Count} échéance{(lignes.Count > 1 ? "s" : "")} éditée, demande {numero}.",
            [new TraceGeste("demande", "la liste des échéances des procédures collectives", demande.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Demande = numero, Du = du, Au = au, Evenement = evenement, Lignes = lignes.Count })],
            [demande.ToString(CultureInfo.InvariantCulture)])
        { Editions = [new EditionGeste(titre, "", "", EditionsV2.Phase("E")) { IdEdition = edition, Produite = true }] };
    }
}
