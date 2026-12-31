namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>Les mentions d'office rapportées : MORCA la cessation, MORAP, MORCE, MORDI, MORBE, MORBD, MORBI et MORNR une radiation, MOSNR la mention « dossier non régularisé », MOSDI la dissolution.</summary>
internal sealed partial class EcrivainModificationRcs
{
    /// <summary>Celles que RIG v2 a créées ou complétées en 2026 (#1895) : elles rouvrent le dossier comme les autres.</summary>
    private static readonly string[] RapportsOfficeRecents = ["MORNR", "MORBI", "MOSNR", "MORDI", "MORBE", "MORBD"];

    private static bool EstRapportOffice(string code) => code is "MORCA" or "MORAP" or "MORCE" or "MOSDI" || RapportsOfficeRecents.Contains(code);

    /// <summary>Leurs articles, après le titre (ULT_ART_MOF.cs, RIG v2 2026.6.6 ; tarif de juillet 2026) : 44 deux fois, une seule après deux ans de cessation (MORCE) ou une dissolution (MORDI) ; un bénéficiaire
    /// régularisé (MORBE, MORBD, MORBI) : 44, l'acte 1 et la lettre 806. La taxe INPI 822, sauf reçue du guichet unique, où l'INPI l'a perçue. Avant juillet, 806 et 1 s'ajoutaient partout.</summary>
    private static IEnumerable<FacturationV2.ArticleDemande> ArticlesRapportOffice(string[] codes, bool inpi)
    {
        // Le dernier évènement décide, comme la boucle de RIG v2.
        var code = codes.Last(EstRapportOffice);
        var regularise = code is "MORBE" or "MORBD" or "MORBI";
        yield return new("21-44", (short)(regularise || code is "MORCE" or "MORDI" ? 1 : 2));
        if (regularise) { yield return new("21-1", 1); yield return new("806", 1); }
        if (!inpi) yield return new("822", 1) { TauxGarde = true };
    }
}
