using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Parutions au BODACC » (PROC_BODCP ; BODCP et LBODCP de RIG v2, lot 24 du plan-9ec7f16d, 23/12/2026) : pour les ventes cochees, la liste des annonces parues (une demande LBODCP) et le certificat de chacune
/// avec sa lettre d'envoi (une demande BODCP par annonce). Dans RIG v2, le service EDI les pose au retour de la DILA, la liste d'abord (BodaccEdiEntrant._CreerDemandesEdition), et l'agent en refait un
/// au guichet (BODCP au menu). Les regles et les ecritures : EditionsALaDemande.cs.
/// </summary>
internal sealed class EcrivainParutionsBodacc : IEcrivainEcran
{
    public string Procedure => "PROC_BODCP";
    public string Ecran => "Parutions au BODACC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Tout = "Éditer les certificats et leur liste", Certificats = "Éditer les certificats", Liste = "Éditer la liste";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom is not (Tout or Certificats or Liste)) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        var annonces = new List<EditionsALaDemande.Annonce>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var texte in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
            if (CriteresConsultation.Entier(texte) is { } id && await EditionsALaDemande.AnnonceAsync(geste, id, ct) is { } a) annonces.Add(a);
            else erreurs.Add(IssueGeste.Ligne(texte, "Cette annonce n'est pas une vente parue au BODACC : pas de certificat."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (annonces.Count == 0) return IssueGeste.Refuser("Cochez au moins une annonce parue.");

        var (posees, traces) = (new List<EditionsALaDemande.Posee>(), new List<TraceGeste>());
        if (geste.Demande.Nom != Certificats)
        {
            var (liste, refus) = await EditionsALaDemande.ListeParutionsAsync(geste, annonces, ct);
            if (liste is null) return IssueGeste.Refuser(refus!);
            posees.Add(liste);
            traces.Add(EditionsALaDemande.Trace("la liste des certificats de parution au Bodacc", liste, annonces.Select(a => a.Indicatif).ToArray()));
        }
        if (geste.Demande.Nom != Liste)
            foreach (var a in annonces)
            {
                var (certificat, refus) = await EditionsALaDemande.CertificatAsync(geste, a, ct);
                if (certificat is null) return IssueGeste.Refuser(refus!);
                posees.Add(certificat);
                traces.Add(EditionsALaDemande.Trace($"le certificat de parution au Bodacc de {a.Indicatif}", certificat, new { Annonce = a.Id, Dossier = a.Indicatif, a.Designation }));
            }
        var certificats = annonces.Count == 1 ? "1 certificat de parution et sa lettre d'envoi" : $"{annonces.Count} certificats de parution et leurs lettres d'envoi";
        var quoi = geste.Demande.Nom switch { Liste => $"Liste de {annonces.Count} parution(s)", Certificats => certificats, _ => certificats + ", avec leur liste" };
        return await EditionsALaDemande.EcritAsync(geste, $"{quoi} : dans la file des éditions ({(posees.Count == 1 ? $"demande {posees[0].Numero}" : $"demandes {posees[0].Numero} à {posees[^1].Numero}")}).", posees, traces, ct);
    }
}
