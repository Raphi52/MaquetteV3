using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.EnvoiDocuments;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES RELANCES PAR COURRIEL (PROC_FIMP de RIG v2 2026.6.6, Editions/ProducteurLettresEdition.cs : LireModeleCourriel, PartParCourriel, PreparerLenvoi ; lot 25 du
// plan-30d57fd7, 01/01/2027). RIG_DEV : 985 relances sur 1 243 sont parties par courriel. Le patron est celui des releves (EcrivainRelevesClients.cs) : chaque
// edition de la relance (lettre, facture, frais) porte le courriel, n'est pas a imprimer, et a sa ligne dans soc.CourrielEnvoye. RIEN N'EST ENVOYE ICI :
// le geste remplit la file ; le service d'envoi de la V3 la traite quand il est allume, et ne remet rien hors production (OptionsCourriels).
//   - reglages : FIMP_ENVOI_COURRIEL (« O »), FIMP_MODEL_EMAIL_DEFAUT (RELFACT ; « AUCUN » : pas de modele) ; expediteur et copie du modele, a defaut
//     EXPRESSO_RELEVE_MAIL_ENVOI et EXPRESSO_RELEVE_MAIL_COPIE ; sans modele RELFACT, le courriel du VB6 ;
//   - hors production, seule une adresse d'Amitel est servie : le client d'un essai recoit sa lettre sur papier ;
//   - les frais d'une relance par courriel laissent les articles lies au courrier (FIMP_ARTICLES_FRAIS_COURRIER, « 801;806 »).
// ============================================================
internal static partial class CampagneRelancesFactures
{
    internal const string SansModele = "L'envoi par courriel est coché, mais aucun modèle de courriel n'est choisi.";
    internal const string SansExpediteur = "L'envoi par courriel est coché, mais aucune adresse d'expéditeur n'est paramétrée (modèle de courriel, ou EXPRESSO_RELEVE_MAIL_ENVOI).";
    private const string ModeleRelance = "RELFACT", TagFacture = "$$demande.facture.factu_numero_facture";

    /// <summary>Le courriel des relances. <paramref name="Type"/> : vide pour le courriel du VB6, que RIG v2 n'inscrit pas sur l'edition.</summary>
    internal sealed record ModeleCourriel(string Type, string Sujet, string Corps, string De, string CopieA, bool Html);

    /// <summary>Le courriel d'UNE relance : son adresse, son sujet et son corps, au numero de la facture.</summary>
    internal sealed record Courriel(ModeleCourriel Modele, string Adresse, string Sujet, string Corps);

    /// <summary>Le modele des relances ; null sans refus : l'envoi par courriel n'est pas coche.</summary>
    internal static async Task<(ModeleCourriel? Modele, string? Refus)> ModeleCourrielAsync(GesteEnCours geste, CancellationToken ct)
    {
        async Task<string> Reglage(string code, string defaut) => (await FacturationV2.ReglageAsync(geste, code, ct))?.Trim() is { Length: > 0 } v ? v : defaut;
        if (!string.Equals(await Reglage("FIMP_ENVOI_COURRIEL", "N"), "O", StringComparison.OrdinalIgnoreCase)) return (null, null);
        var type = await Reglage("FIMP_MODEL_EMAIL_DEFAUT", ModeleRelance);
        if (string.Equals(type, "AUCUN", StringComparison.OrdinalIgnoreCase)) return (null, SansModele);
        ModeleCourriel? modele = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) EMAILMOD_SUJET, EMAILMOD_CORPS, EMAILMOD_FROM, EMAILMOD_COPY_TO, EMAILMOD_CORPS_HTML FROM v2.EMAIL_MODEL WHERE EMAILMOD_TYPE = @t
            """, ct, new SqlParameter("@t", type)))
            if (await r.ReadAsync(ct))
            {
                string T(int colonne) => r.IsDBNull(colonne) ? "" : r.GetString(colonne);
                modele = new ModeleCourriel(type, T(0).Trim(), T(1), T(2).Trim(), T(3), !r.IsDBNull(4) && Convert.ToBoolean(r.GetValue(4), Inv));
            }
        if (modele is null && !string.Equals(type, ModeleRelance, StringComparison.OrdinalIgnoreCase)) return (null, SansModele);
        var greffe = (await GreffeEditions.PiedExpressoAsync(geste.Base, ct, geste.Transaction)).Nom;
        modele ??= new ModeleCourriel("", "Relance : Facture", $"<u>{greffe.ToUpperInvariant()}</u><br><br>Veuillez trouver en pièce jointe notre relance pour votre facture {TagFacture}"
            + " qui, sauf erreur ou omission de notre part, reste impayée à ce jour.<br><br>Veuillez agréer l'expression de nos sentiments dévoués,<br><br>Le Greffier", "", "", true);
        if (modele.De.Length == 0 && string.Concat((await Reglage("EXPRESSO_RELEVE_MAIL_ENVOI", "")).Split('\r', '\n')).Trim() is { Length: > 0 } envoi)
            modele = modele with { De = $"{greffe}<{envoi}>" };
        if (modele.De.Length == 0) return (null, SansExpediteur);
        if (modele.CopieA.Trim().Length == 0)
            modele = modele with { CopieA = string.Join(";", (await Reglage("EXPRESSO_RELEVE_MAIL_COPIE", "")).Split([';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) };
        return (modele, null);
    }

    /// <summary>Le courriel de la relance, ou null si elle part sur papier : le client n'a pas d'adresse, ou, hors production, pas une adresse d'Amitel.</summary>
    internal static async Task<Courriel?> CourrielAsync(GesteEnCours geste, ModeleCourriel? modele, int idClient, string facture, bool production, CancellationToken ct)
    {
        if (modele is null) return null;
        string adresse;
        await using (var r = await geste.LireAsync("SELECT ISNULL(Email, '') FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", idClient)))
            adresse = await r.ReadAsync(ct) ? r.GetString(0).Trim() : "";
        if (adresse.Length == 0 || !production && !ToutesAmitel(adresse)) return null;
        var corps = modele.Corps.Replace(TagFacture, facture, StringComparison.Ordinal);
        // fix-ok: un modele HTML saisi en texte simple perdrait ses retours a la ligne ; « <br /> » PUIS le retour, comme les 3 842 courriels de relance de RIG_DEV (01/01/2027).
        if (modele.Html && !SautHtml().IsMatch(corps)) corps = corps.Replace("\r\n", "\n").Replace("\n", "<br />\r\n");
        return new Courriel(modele, adresse, $"{modele.Sujet} {facture}", corps);
    }

    /// <summary>CHAQUE adresse de la liste est chez Amitel : une seule ailleurs, et un essai ecrirait a un client.</summary>
    private static bool ToutesAmitel(string adresses)
        => adresses.Split([';', ','], StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } liste && liste.All(a => a.Trim().EndsWith("@amitel.fr", StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"<\s*(br|p|div)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SautHtml();

    /// <summary>Le titre des frais d'une relance PAR COURRIEL : sa composition sans les articles lies au courrier. Null : il n'en reste rien, aucun frais (ArticlesResolus.AFacturer).</summary>
    private static async Task<FacturationV2.ArticleDemande?> SansCourrierAsync(GesteEnCours geste, FacturationV2.ArticleDemande titre, CancellationToken ct)
    {
        var courrier = (await FacturationV2.ReglageAsync(geste, "FIMP_ARTICLES_FRAIS_COURRIER", ct) is { Length: > 0 } regle ? regle : "801;806")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool AuCourrier(string code) => courrier.Contains(code, StringComparer.OrdinalIgnoreCase) || courrier.Contains(code[(code.IndexOf('-', StringComparison.Ordinal) + 1)..], StringComparer.OrdinalIgnoreCase);
        var composition = await ArticlesTarifaires.ArticleAsync(geste, titre.Code, ct) is { } article ? await FacturationV2.CompositionAsync(geste, article.Id, ct) : [];
        if (composition.Count == 0) return AuCourrier(titre.Code) ? null : titre;
        var exclus = composition.Where(c => AuCourrier(c.Code)).ToList();
        return exclus.Count == composition.Count ? null : titre with { Composition = [.. exclus.Select(c => (c.Code, 0))] };
    }

    /// <summary>Une edition de la campagne qui part par courriel (PreparerLenvoi) : ni destinataire de pli, ni impression ; sa ligne dans la file des courriels.</summary>
    internal static async Task<int> DeposerCourrielAsync(GesteEnCours geste, int idDemande, string libelle, string lesNumeros, byte[] pdf, Courriel c, CancellationToken ct)
    {
        var type = c.Modele.Type.Length > 0 ? c.Modele.Type : null;
        var edition = await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle, null, null, null, Imprimante, ct,
            new Dictionary<string, object?>
            {
                ["Etat"] = "G", ["NumeroGroupe"] = Groupe, ["Numeros"] = lesNumeros,
                ["NumeroDocument"] = await EditionsV2.RangerPdfAsync(geste, pdf, ct), ["EstImprimee"] = false,
                ["TypeCourriel"] = type, ["SujetCourriel"] = c.Sujet, ["CorpsCourriel"] = c.Corps, ["CourrielDestinataire"] = c.Adresse,
            });
        await FileCourriels.PreparerAsync(geste.Base, geste.Transaction,
            new CourrielAPreparer(edition, type, c.Sujet, c.Corps, c.Modele.De, c.Modele.CopieA, c.Modele.Html, c.Adresse), geste.Maintenant, ct);
        return edition;
    }
}
