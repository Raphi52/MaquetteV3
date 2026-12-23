using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

public sealed partial class SessionCommandesWeb
{
    private AdresseCommandeLue? adresseLue;
    private LocaliteCommande[] localites = [];
    private VoieCommande[] voies = [];
    private string? insee, erreurAdresse;
    private int revisionAdresse;
    private bool saisieAdresse;
    private EnveloppeCommandeLue? pli;
    private int? commandeDuPli;

    private AdresseLivraison SaisieAdresse() => new(Adresse["Complement"], Adresse["Voie"], Adresse["LieuDit"],
        Adresse["BoitePostale"], Adresse["CodePostal"], Adresse["Localite"], Adresse["Pays"]);

    private static Task<LectureEcranMain<R>> LireLivraison<T,R>(ClientServeur serveur, string greffe, string route, T demande)
        where R : class => LectureEcransMain.LireAsync(serveur, greffe, "les coordonnées et l'enveloppe",
            (s,g) => s.EnvoyerAsync<T,R>(RoutesEcransMain.Pour(route,g), demande));

    // NéoRIG 75b5223b3, CoordonneesDestinataireDialogue.cs:84-94,153-209.
    // Les gestes sont sérialisés par AgirAsync. La révision écarte aussi un clic sur une liste périmée.
    private async Task ProposerAdresseAsync(ClientServeur serveur, string greffe, string champ)
    {
        voies = [];
        if (champ is "CodePostal" or "Pays" or "Ouverture")
        {
            localites = [];
            insee = null;
            var cp = Adresse["CodePostal"].Trim();
            if (Adresse["Pays"] != "FRA" || cp.Length != 5 || !cp.All(char.IsAsciiDigit)) return;
            var villes = await LireLivraison<RechercheLocalitesCommande, LocaliteCommande[]>(serveur, greffe,
                RoutesCommandesWeb.Localites, new(cp, Adresse["Pays"]));
            localites = villes.Valeur ?? [];
            erreurAdresse = villes.Message;
            var memes = Correspondances();
            var unique = localites.Length == 1 ? localites[0] : memes.Length == 1 ? memes[0] : null;
            if (unique is not null)
            {
                insee = unique.CodeInsee;
                if (champ != "Ouverture" && Adresse["Localite"] != unique.Localite) saisieAdresse = true;
                Adresse["Localite"] = unique.Localite;
            }
        }
        if (insee is null || string.IsNullOrWhiteSpace(Adresse["Voie"])) return;
        var rues = await LireLivraison<RechercheVoiesCommande, VoieCommande[]>(serveur, greffe, RoutesCommandesWeb.Voies,
            new(Adresse["CodePostal"], insee, Adresse["Voie"], Adresse["Pays"]));
        voies = rues.Valeur ?? [];
        erreurAdresse = rues.Message;
    }

    private LocaliteCommande[] Correspondances() => [.. localites.Where(l =>
        l.Localite.Equals(Adresse["Localite"].Trim(), StringComparison.OrdinalIgnoreCase))];

    private async Task OuvrirAdresseAsync(ClientServeur serveur, string greffe, int id)
    {
        FermerCoordonnees();
        var lu = await LireLivraison<int, AdresseCommandeLue>(serveur, greffe, RoutesCommandesWeb.Adresse, id);
        if (lu.Valeur is not { } fiche || fiche.IdCommande != id)
        {
            Message = (lu.Message ?? "Coordonnées indisponibles.", "avertissement");
            return;
        }
        adresseLue = fiche;
        var a = fiche.Adresse;
        Adresse["Nom"] = fiche.Nom ?? "";
        Adresse["Complement"] = a.Complement ?? "";
        Adresse["Voie"] = a.Voie ?? "";
        Adresse["LieuDit"] = a.LieuDit ?? "";
        Adresse["BoitePostale"] = a.BoitePostale ?? "";
        Adresse["CodePostal"] = a.CodePostal ?? "";
        Adresse["Localite"] = a.Localite ?? "";
        Adresse["Pays"] = a.Pays ?? "";
        CoordonneesOuvertes = true;
        if (fiche.Modifiable) await ProposerAdresseAsync(serveur, greffe, "Ouverture");
        AdresseLue = new(Adresse);
    }

    private CoordonneesCw VueAdresse(AdresseCommandeLue fiche, ChampAdresseCw[] champs)
    {
        var pays = fiche.Pays.FirstOrDefault(p => p.Code == Adresse["Pays"]);
        var destinataire = fiche.Destinataire;
        var lignes = saisieAdresse ? SaisieAdresse().SousLeNom(destinataire.Nom, pays?.Iso2, destinataire.Email).Livraison
                                   : destinataire.Livraison;
        var alertes = TraitementCommandes.ControlerAdresse(lignes, "");
        if (pays is { MembreUnionEuropeenne: false })
            alertes.Add($"Destination hors de l'Union européenne ({pays.Libelle}) : vérifiez que l'envoi est attendu.");
        if (pays is { Code: not "FRA" }) alertes.Add("L'édition ne prend pas en charge une adresse à l'étranger.");
        return new(!fiche.Modifiable || Selection?.EstTraitee == true, champs, lignes, [.. alertes], fiche.Corrigee,
            fiche.IdCommande, revisionAdresse, fiche.Pays, localites, voies, erreurAdresse);
    }

    internal async Task<bool> LivraisonAsync(ClientServeur serveur, string greffe, string geste, JsonElement v)
    {
        if (!EnBase || greffe != GreffeConsultation || Selection is not { } c) return false;
        if (geste == "OuvrirCoordonnees")
        {
            await OuvrirAdresseAsync(serveur, greffe, c.Id);
            return true;
        }
        if (geste is not ("Adresse" or "EnregistrerAdresse" or "RevenirAdresseRecue" or "EnvoyerSansAttendre")) return false;
        bool envoi = geste == "EnvoyerSansAttendre";
        if (v.ValueKind != JsonValueKind.Object || !v.TryGetProperty("id", out var cible) || !cible.TryGetInt32(out int id)
            || id != c.Id || (envoi ? commandeDuPli != id || pli?.PeutEnvoyer != true
                : !CoordonneesOuvertes || adresseLue?.IdCommande != id || !adresseLue.Modifiable || c.EstTraitee))
        {
            Message = ("Commande indisponible ou déjà traitée. Relisez la commande.", "avertissement");
            return true;
        }
        if (geste == "Adresse")
        {
            var cle = Texte(v, "cle");
            if (cle == "Nom" || !Adresse.ContainsKey(cle)) return true;
            string valeur = Texte(v, "valeur");
            var code = Texte(v, "insee");
            if (code.Length > 0 && !localites.Any(l => l.CodeInsee == code && l.Localite == valeur)) return true;
            if (!v.TryGetProperty("revision", out var revision) || !revision.TryGetInt32(out int numero) || numero <= revisionAdresse) return true;
            revisionAdresse = numero;
            erreurAdresse = null;
            saisieAdresse = true;
            Adresse[cle] = valeur;
            if (cle == "Localite")
                insee = code.Length > 0 ? code : Correspondances() is [var seule] ? seule.CodeInsee : null;
            if (cle is "Localite" or "Voie" or "CodePostal" or "Pays")
                await ProposerAdresseAsync(serveur, greffe, cle);
            return true;
        }

        Dictionary<string,string> valeurs = [];
        if (!envoi)
        {
            var correction = new CorrectionCommande(id, adresseLue!.IdCorrection, geste == "RevenirAdresseRecue" ? null : SaisieAdresse());
            valeurs[nameof(CorrectionCommande)] = JsonSerializer.Serialize(correction);
        }
        var route = envoi ? RoutesCommandesWeb.Envoyer : RoutesCommandesWeb.Correction;
        ResultatGeste r;
        try
        {
            r = await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(route, greffe),
                new GesteEcran(TypeGeste.Decider, [id.ToString(CultureInfo.InvariantCulture)], valeurs), propagerPanne:true);
        }
        catch (Exception ex) when (ex is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            // Le serveur a pu valider avant la perte de la réponse. Relire le pli même dans ce cas.
            r = new(false, ex is ErreurServeur { CodeHttp: 401 or 403 } ? "Accès refusé pour ce greffe."
                : envoi ? "Mise en file non confirmée. Vérifiez l'état de l'enveloppe."
                         : "Enregistrement non confirmé. Rouvrez l'adresse pour la vérifier.");
        }
        if (!r.Fait && !envoi)
        {
            erreurAdresse = r.Message;
            return true;
        }
        FermerCoordonnees();
        var relue = await EcranCommandesWeb.LireAsync(serveur, greffe, Recherche());
        Recharger(relue.Valeur, relue.Message, fermerSiExclue:false);
        Message = relue.Valeur is null ? ($"{r.Message} {relue.Message}", "avertissement")
            : (r.Message, !r.Fait || r.Avertissement ? "avertissement" : "succes");
        commandeDuPli = null;
        return true;
    }

    private List<CommandeRecue> Membres(CommandeRecue c)
    {
        if (!EnBase) return TraitementCommandes.Enveloppe(Toutes, c);
        var origine = CommandesLues.FirstOrDefault(x => x.Id == c.Id)?.Origine;
        if (origine is null or "MAN" || c.Reference.Length == 0) return [];
        if (commandeDuPli == c.Id && pli is { } lu)
        {
            var membres = lu.Membres.ToHashSet();
            return [.. Toutes.Where(x => membres.Contains(x.Id)).OrderBy(x => x.Id)];
        }
        var ids = CommandesLues.Where(x => x.Reference == c.Reference && x.Origine == origine).Select(x => x.Id).ToHashSet();
        return [.. Toutes.Where(x => ids.Contains(x.Id)).OrderBy(x => x.Id)];
    }

    internal async Task ActualiserPliAsync(ClientServeur serveur, string greffe)
    {
        if (!EnBase || greffe != GreffeConsultation || Selection is not { } c || commandeDuPli == c.Id) return;
        commandeDuPli = c.Id;
        pli = null;
        if (Membres(c).Count <= 1 && !c.EnvoiGroupeEnAttente) return;
        var lu = await LireLivraison<int, EnveloppeCommandeLue>(serveur, greffe, RoutesCommandesWeb.Enveloppe, c.Id);
        pli = lu.Valeur;
    }

    private string EtatPli() => pli is not { } p ? "État indisponible. Relisez la commande."
        : $"{p.Nombre} commandes · {p.RestentATraiter} à traiter · {p.Pretes} en attente de mise en file"
          + (p.SansPieces > 0 ? $" · {p.SansPieces} sans pièces disponibles" : "")
          + (p.EditionsEnFile > 0 ? $" · {p.EditionsEnFile} en file, expédition non confirmée" : "");
}
