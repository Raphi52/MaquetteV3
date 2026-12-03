using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// Les contrôles de saisie de RIG v2 des fiches d'acteurs (« Acteurs ») : ceux des champs Ult de l'ancien RIG, cités. Plan « parcours
/// complet », lot 9, 28/11/2026. Sortis le 03/12/2026 (conv-2336) d'EcritureExperts.cs, supprimé avec l'écran « Experts » retiré de la V3.
/// </summary>
internal static class ControlesSaisieV2
{
    /// <summary>Le message d'un champ obligatoire vide (RigAutomate\ULT\Ult.moteur.cs:14).</summary>
    public const string ChampObligatoire = "Champ obligatoire";

    /// <summary>ULT_TEXT_TELEPHONE (Rig_Ult_Metier\TEXT\ULT_TEXT_TELEPHONE.cs) : son message.</summary>
    public const string TelephoneInvalide = "Numéro de téléphone invalide";

    /// <summary>RigTools\TOOLS\RegEx.cs:33 (TeléphoneFixeOuMobile).</summary>
    public static readonly Regex Telephone = new(@"^((\+|00)33[\s\.]?|0)[1-9]([\s\.]?\d{2}){4}$", RegexOptions.CultureInvariant);

    private const string EmailSimple = @"([a-zA-Z0-9]+(([\.\-_+][a-zA-Z0-9]+)+)?)@(([a-zA-Z0-9]+[\.\-_])+[a-zA-Z]+)";

    /// <summary>RigTools\TOOLS\RegEx.cs:17-19 (Email : simple ou « nom &lt;adresse&gt; »).</summary>
    public static readonly Regex Courriel = new("^" + EmailSimple + "$|^[^;<]*<" + EmailSimple + ">$", RegexOptions.CultureInvariant);

    /// <summary>Une valeur vide s'écrit NULL (DBString vide de RIG v2).</summary>
    public static SqlParameter OuNull(string nom, string valeur) => new(nom, valeur.Length == 0 ? DBNull.Value : valeur);
}
