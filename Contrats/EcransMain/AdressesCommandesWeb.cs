namespace RigV3.Contrats.EcransMain;

// NéoRIG 75b5223b3, CoordonneesDestinataire.cs:5-32, LivraisonEffective.cs:44-51.
// Nom et courrier électronique viennent du flux. Une correction n'accepte ni l'un ni l'autre.
public sealed record AdresseLivraison(string? Complement, string? Voie, string? LieuDit, string? BoitePostale,
    string? CodePostal, string? Localite, string? Pays)
{
    // NéoRIG 75b5223b3, LivraisonEffective.cs:39-51. Même bloc pour l'aperçu, la commande et l'édition.
    public DestinataireCommande SousLeNom(string? nom, string? codePays, string? email)
    {
        var suite = string.Join(" ", new[] { LieuDit?.Trim(), string.IsNullOrWhiteSpace(BoitePostale) ? null : "BP " + BoitePostale.Trim() }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        return new(nom, [.. new[] { nom, Complement, Voie, suite }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim())],
            CodePostal?.Trim(), Localite?.Trim(), codePays, email);
    }
}
public sealed record PaysLivraison(string Code, string Libelle, bool MembreUnionEuropeenne, string? Iso2);
public sealed record DestinataireCommande(string? Nom, string[] Lignes, string? CodePostal, string? Localite,
    string? CodePays, string? Email)
{
    public string[] Livraison => string.Join(" ", new[] { CodePostal, Localite }.Where(x => !string.IsNullOrWhiteSpace(x)))
        is { Length: > 0 } ville ? [.. Lignes, ville] : Lignes;
}
public sealed record AdresseCommandeLue(int IdCommande, string? Nom, AdresseLivraison Adresse,
    int? IdCorrection, bool Modifiable, DestinataireCommande Destinataire, PaysLivraison[] Pays)
{
    public bool Corrigee => IdCorrection.HasValue;
}

// Adresse nulle = revenir au flux reçu. IdCorrection est celui de la dernière lecture.
public sealed record CorrectionCommande(int IdCommande, int? IdCorrection, AdresseLivraison? Adresse);
public sealed record RechercheLocalitesCommande(string CodePostal, string? Pays = null);
public sealed record LocaliteCommande(string CodePostal, string Localite, string CodeInsee);
public sealed record RechercheVoiesCommande(string CodePostal, string CodeInsee, string Saisie, string? Pays = null);
public sealed record VoieCommande(string Libelle, string Saisie);

// Une commande identifie le pli. La liste des pièces et des destinataires ne traverse pas cette frontière.
public sealed record EnvoiEnveloppeCommande(int IdCommande);
public sealed record EnveloppeCommandeLue(int Nombre, int RestentATraiter, int Pretes, int SansPieces, bool PeutEnvoyer,
    int EditionsEnFile, int[] Membres);
