using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// « ÉTIQUETTES CLIENT » (PROC_CLIETIQUETTE) : IMPRIMER (Visualiser) les étiquettes des clients cochés (plan-0b5d53ce, lot 21, 04/12/2026).
// Lecteur : LecteurEtiquettesClients.cs. Descripteur : Pont/EcransGeneres/ExpressoClients.cs.
//
// SOURCE FAISANT FOI : frmClientEtiquettes.frm, cmdImprimer_Click (:268-376) : une table temporaire de deux étiquettes par ligne (gauche,
// droite ; :294-321), puis l'état Expresso_ClientEtiquette.rpt (:350-351). Le nom (civilité, nom, prénom) et l'adresse par défaut de chaque client.
// RIG v2 n'écrit RIEN dans la base pour ce document : l'état est posé dans la file des éditions (EditionsEtatsV2.PoserAsync), comme la balance.
// ECART NOMME (lecteur) : l'adresse par défaut est celle du client (ParDefaut = 1), pas l'indice 1 de VB6 (LecteurEtiquettesClients.cs).
//
// CONTROLES (avant toute écriture) : un identifiant qui n'est pas un client en compte listé : en rouge sur sa ligne (IssueGeste.Ligne) ;
// aucun client coché : « Aucun élément trouvé » (RigCrystalReport.NbLignes == 0). Rien n'est posé si une ligne est refusée.
// TRACE : famille « demande », « a cree » (la demande d'édition posée).
// ============================================================

/// <summary>L'écrivain des étiquettes : Visualiser, qui pose l'état des clients cochés dans la file des éditions.</summary>
internal sealed class EcrivainEtiquettesClients : IEcrivainEcran
{
    public string Procedure => "PROC_CLIETIQUETTE";
    public string Ecran => "Étiquettes clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste de la liste : le bouton « Visualiser » du descripteur.</summary>
    internal const string Visualiser = "Visualiser";

    /// <summary>Le processus de la file : le code de menu VB6 (CLIETIQUETTE).</summary>
    internal const string Processus = "CLIETIQUETTE";

    /// <summary>Le fichier Crystal de RIG v2 (frmClientEtiquettes.frm:350).</summary>
    internal const string NomRpt = "Expresso_ClientEtiquette.rpt";

    /// <summary>Le titre de l'état, comme la fenêtre VB6 le nomme (frmClientEtiquettes.frm:351).</summary>
    internal const string Titre = "Etiquettes client";

    /// <summary>Un client de la liste : son identifiant, son nom et son adresse par défaut (vides si elle manque).</summary>
    private sealed record Etiquette(string Nom, string Ligne, string Suite, string CodePostal, string Localite);

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom == Visualiser
        ? VisualiserAsync(geste, ct)
        : Task.FromResult(IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des étiquettes : RIG v2 n'a que « {Visualiser} »."));

    private static async Task<IssueGeste> VisualiserAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = geste.Demande.Ids;
        if (ids.Length == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);

        // Les contrôles de TOUTES les lignes d'abord : une ligne refusée et rien n'est posé.
        var refus = new List<ChampEnErreur>();
        var etiquettes = new List<Etiquette>();
        foreach (var id in ids)
        {
            if (CriteresConsultation.Entier(id) is not { } n || await LireAsync(geste, n, ct) is not { } e)
                refus.Add(IssueGeste.Ligne(id, "Ce client ne figure pas parmi les clients en compte : il ne s'imprime pas d'étiquette."));
            else etiquettes.Add(e);
        }
        if (refus.Count > 0) return IssueGeste.Refuser("Impression refusée : rien n'est posé. Les lignes en rouge disent pourquoi.", refus);
        etiquettes = etiquettes.OrderBy(e => e.Nom, StringComparer.Ordinal).ToList();

        // frmClientEtiquettes.frm:294-321 : deux étiquettes par ligne ; une dernière ligne incomplète reçoit une étiquette vide à droite.
        var lignes = (etiquettes.Count + 1) / 2;
        var requete = RequeteEtat(etiquettes);
        var idDemande = await EditionsEtatsV2.PoserAsync(geste, new EditionsEtatsV2.Etat(Processus, Titre, NomRpt, requete, lignes, 0m), ct);
        return IssueGeste.Ecrit($"{Titre} : {etiquettes.Count} étiquette(s) posée(s) dans la file des éditions.", [],
            new TraceGeste("demande", "les étiquettes des clients", idDemande.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = NomRpt, Etiquettes = etiquettes.Count }));
    }

    private static async Task<Etiquette?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT c.Civilite, c.Nom, c.Prenom, ad.LigneAdresse, ad.SuiteAdresse, ad.CodePostal, ad.Localite
            FROM rec.Client AS c LEFT JOIN rec.ClientAdresse AS ad ON ad.IdClient = c.Id AND ad.ParDefaut = 1
            WHERE c.Id = @id AND c.Type = 'C' AND c.Statut = 'A' AND c.EstComptePc = 0
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Etiquette(LecteurEtiquettesClients.Nom(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom")),
            FormeLigne.Texte(r, "LigneAdresse"), FormeLigne.Texte(r, "SuiteAdresse"), FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Localite"));
    }

    /// <summary>La requête que l'état relit (REQUETE) : une ligne par paire d'étiquettes, les valeurs écrites en dur (les lignes posées).</summary>
    private static string RequeteEtat(IReadOnlyList<Etiquette> etiquettes)
    {
        var lignes = new List<string>();
        for (var i = 0; i < etiquettes.Count; i += 2)
        {
            var gauche = etiquettes[i];
            var droite = i + 1 < etiquettes.Count ? etiquettes[i + 1] : new Etiquette("", "", "", "", "");
            lignes.Add($"({Texte(gauche.Nom)}, {Texte(gauche.Ligne)}, {Texte(gauche.Suite)}, {Texte(gauche.CodePostal)}, {Texte(gauche.Localite)}, "
                       + $"{Texte(droite.Nom)}, {Texte(droite.Ligne)}, {Texte(droite.Suite)}, {Texte(droite.CodePostal)}, {Texte(droite.Localite)})");
        }
        return "SELECT e.Nom1, e.LigneAdr1, e.SuiteAdr1, e.CP1, e.Ville1, e.Nom2, e.LigneAdr2, e.SuiteAdr2, e.CP2, e.Ville2 FROM (VALUES "
               + string.Join(", ", lignes) + ") AS e(Nom1, LigneAdr1, SuiteAdr1, CP1, Ville1, Nom2, LigneAdr2, SuiteAdr2, CP2, Ville2)";
    }

    /// <summary>Un texte de SQL (N'...', apostrophes doublées).</summary>
    private static string Texte(string s) => "N'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";
}
