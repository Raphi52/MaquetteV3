using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La section « Diffusion et débiteur » de la fiche PROC_MPC (lot 30 du plan-0b5d53ce, 07/12/2026) : les trois informations de diffusion d'une PC,
/// dans v2.PROCEDURE_COLLECTIVE (PRCLL_NON_DIFFUSABLE, PRCLL_DIFFUSION_MINITEL, PRCLL_NOM_DEBITEUR_PRINCIPAL).
///
/// SOURCE (ancien RIG) : ETP_PROCEDURE_COLLECTIVE, OPE_PROCEDURE_COLLECTIVE.cs:179-205 (ultTBNomDebiteurPrincipal « Nom débiteur principal » ;
/// ultTBInformations « Informations complémentaires », liée à PRCLL_DIFFUSION_MINITEL ; ultChBNonDiffusable « Non diffusable ») ; longueurs :
/// RigBaseGreffe/GREFFE/PROCEDURE_COLLECTIVE.cs:395-403 (la diffusion Minitel, varchar(max)) et :631 (le nom du débiteur, 250 caractères).
/// Ce sont des saisies libres : aucune règle de forfait ni de liste ne les touche (contrairement à la date d'ouverture, MAJForfait).
///
/// UNE PRÉVENTION NE LES PORTE PAS (OPE_PREVENTION) : une saisie sur une prévention refuse le geste, au champ fautif.
/// </summary>
internal static class DiffusionPcV2
{
    /// <summary>La section de la fiche et ses trois saisies, aux libellés de RIG v2 (« Informations complémentaires » porte la diffusion Minitel).</summary>
    internal const string Section = "Diffusion et débiteur", ChampNonDiffusable = "Non diffusable", ChampMinitel = "Informations complémentaires",
                          ChampNomDebiteur = "Nom débiteur principal";

    /// <summary>Les trois saisies, comme clés « Section › Libellé » (GesteEcran.Cle).</summary>
    internal static readonly string[] Saisies =
        [GesteEcran.Cle(Section, ChampNonDiffusable), GesteEcran.Cle(Section, ChampMinitel), GesteEcran.Cle(Section, ChampNomDebiteur)];

    /// <summary>Le nombre de caractères du nom du débiteur principal (PRCLL_NOM_DEBITEUR_PRINCIPAL_LENGTH, RigBaseGreffe/GREFFE/PROCEDURE_COLLECTIVE.cs:631).</summary>
    private const int LongueurNomDebiteur = 250;

    /// <summary>Ce qui change : les valeurs nouvelles, et l'avant et l'après de chaque information qui change (pour la trace du journal).</summary>
    internal sealed record Prevue(bool NonDiffusable, string Minitel, string NomDebiteur, Dictionary<string, string> Avant, Dictionary<string, string> Apres);

    /// <summary>Un refus qui met en rouge le champ « Diffusion et débiteur › Libellé » et son message.</summary>
    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, libelle, message)]);

    /// <summary>
    /// Les informations saisies, contrôlées AVANT toute écriture (un refus n'écrit rien). Une saisie absente ne change rien ; « Non diffusable » se coche
    /// par « oui » et se décoche par une saisie vide. Null (sans refus) si rien ne change.
    /// </summary>
    internal static (Prevue? Prevue, IssueGeste? Refus) Preparer(GesteEnCours geste, ProcedureLue p)
    {
        var nonDiffusable = geste.Valeur(Section, ChampNonDiffusable);
        var minitel = geste.Valeur(Section, ChampMinitel);
        var nom = geste.Valeur(Section, ChampNomDebiteur);
        if (!p.Pc)
        {
            foreach (var (libelle, saisie) in new[] { (ChampNonDiffusable, nonDiffusable), (ChampMinitel, minitel), (ChampNomDebiteur, nom) })
                if (saisie is { } texte && texte.Trim().Length > 0)
                    return (null, Rouge(libelle, $"« {libelle} » : les informations de diffusion ne se modifient que sur une procédure collective, " +
                                                 $"pas sur {p.EnMots}."));
            return (null, null);
        }
        var nouveauNonDiffusable = nonDiffusable is null ? p.NonDiffusable : nonDiffusable.Trim() == FormeLigne.Case(true);
        var nouveauMinitel = minitel is null ? p.InfoMinitel : minitel.Trim();
        var nouveauNom = nom is null ? p.NomDebiteurPrincipal : nom.Trim();
        if (nouveauNom.Length > LongueurNomDebiteur)
            return (null, Rouge(ChampNomDebiteur, $"« {ChampNomDebiteur} » : {LongueurNomDebiteur} caractères au plus ({nouveauNom.Length})."));

        var avant = new Dictionary<string, string>(StringComparer.Ordinal);
        var apres = new Dictionary<string, string>(StringComparer.Ordinal);
        if (nouveauNonDiffusable != p.NonDiffusable)
        {
            avant[ChampNonDiffusable] = FormeLigne.Case(p.NonDiffusable);
            apres[ChampNonDiffusable] = FormeLigne.Case(nouveauNonDiffusable);
        }
        if (nouveauMinitel != p.InfoMinitel)
        {
            avant[ChampMinitel] = p.InfoMinitel;
            apres[ChampMinitel] = nouveauMinitel;
        }
        if (nouveauNom != p.NomDebiteurPrincipal)
        {
            avant[ChampNomDebiteur] = p.NomDebiteurPrincipal;
            apres[ChampNomDebiteur] = nouveauNom;
        }
        if (avant.Count == 0) return (null, null);
        return (new(nouveauNonDiffusable, nouveauMinitel, nouveauNom, avant, apres), null);
    }

    /// <summary>
    /// Écrit les seules informations qui changent (dans la transaction du geste) : une chaîne vide s'écrit NULL, comme la colonne vide de RIG v2.
    /// </summary>
    internal static async Task EcrireAsync(GesteEnCours geste, ProcedureLue p, Prevue prevue, CancellationToken ct)
    {
        var sets = new List<string>();
        var parametres = new List<SqlParameter> { new("@id", p.Id) };
        if (prevue.Avant.ContainsKey(ChampNonDiffusable))
        {
            sets.Add("PRCLL_NON_DIFFUSABLE = @nonDiffusable");
            parametres.Add(new SqlParameter("@nonDiffusable", prevue.NonDiffusable));
        }
        if (prevue.Avant.ContainsKey(ChampMinitel))
        {
            sets.Add("PRCLL_DIFFUSION_MINITEL = @minitel");
            parametres.Add(new SqlParameter("@minitel", (object?)(prevue.Minitel.Length == 0 ? null : prevue.Minitel) ?? DBNull.Value));
        }
        if (prevue.Avant.ContainsKey(ChampNomDebiteur))
        {
            sets.Add("PRCLL_NOM_DEBITEUR_PRINCIPAL = @nomDebiteur");
            parametres.Add(new SqlParameter("@nomDebiteur", (object?)(prevue.NomDebiteur.Length == 0 ? null : prevue.NomDebiteur) ?? DBNull.Value));
        }
        await geste.EcrireAsync($"UPDATE v2.PROCEDURE_COLLECTIVE SET {string.Join(", ", sets)} WHERE PRCLL_ID_PRCLL = @id", ct, [.. parametres]);
    }
}
