using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES ETIQUETTES DES CLIENTS EN COMPTE (PROC_CLIETIQUETTE, lot 21 « Expresso 2/6 », 04/12/2026). Menu VB6 : CLIETIQUETTE.
// SOURCE FAISANT FOI : frmClientEtiquettes.frm : ChargeList (:164) : les clients en compte actifs, hors compte PC
// (CLIEN_TYPE = 'C', CLIEN_STATUT = 'A', CLIEN_IS_COMPTE_PC = 0) ; cmdImprimer_Click (:268-376) : deux étiquettes par ligne (gauche, droite),
// le nom (civilité, nom, prénom) et l'adresse PAR DEFAUT du client (m_insereClient :446-470), l'état Expresso_ClientEtiquette.rpt.
// La liste ne se coche pas en lot ailleurs : Sélectionner tout, Désélectionner tout (cmdSelect_Click :378, cmdDeselect_Click :256) ; Visualiser
// prend les clients cochés. Ecriture : aucune ; l'état est posé dans la file des éditions (EcrivainEtiquettesClients.cs).
// ECART NOMME : m_insereClient lit l'adresse par défaut à l'indice 1 (objClient.ColClientAdresse.item(1), :459-461) au lieu de l'indice i de sa
// boucle : une fiche dont l'adresse par défaut n'est pas la première imprime la première adresse. La V3 imprime l'adresse PAR DEFAUT.
// Un client sans adresse par défaut : étiquette vide à ces champs (:465), comme VB6.
// ============================================================

// fix-ok: cause mesurée le 04/12/2026 par tests/EcransGeneresCheck : « PROC_CLIETIQUETTE : aucune colonne : la grille n'affiche aucun critere »
// (le descripteur n'avait aucun critere). Ajout du filtre « Abrégé » (AJOUT V3, non VB6) ; la liste à l'ouverture reste complète.
/// <summary>La liste des clients en compte pour les étiquettes (PROC_CLIETIQUETTE) : toute la population, un filtre d'affichage sur l'abrégé.</summary>
internal sealed class LecteurEtiquettesClients : IRechercheEcran
{
    public string Procedure => "PROC_CLIETIQUETTE";

    /// <summary>Le groupe unique de la liste (le descripteur n'en nomme qu'un).</summary>
    internal const string Groupe = "Clients en compte";

    /// <summary>Le filtre d'affichage « Abrégé » (AJOUT V3, non VB6 : la liste de la fenêtre n'a pas de critère).</summary>
    internal const string CritereAbrege = "Abrégé";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereAbrege];

    private const string Requete = """
        SELECT TOP (@plafond) c.Id, c.Abrege, c.Nom, c.Prenom, c.Civilite, c.NumeroCompte,
               ad.LigneAdresse, ad.CodePostal, ad.Localite, COUNT(*) OVER () AS Total
        FROM rec.Client AS c
        LEFT JOIN rec.ClientAdresse AS ad ON ad.IdClient = c.Id AND ad.ParDefaut = 1
        WHERE c.Type = 'C' AND c.Statut = 'A' AND c.EstComptePc = 0 /*filtres*/
        ORDER BY c.Abrege, c.Id
        """;

    /// <summary>frmClientEtiquettes.frm:386-389 : la liste se charge à l'ouverture (Form_Load, ChargeList) : toute la population.</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte)) f.Ajouter("c.Abrege LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereAbrege) is { } abrege) f.Ajouter("c.Abrege LIKE @abrege", ("@abrege", FormeLigne.Contient(abrege)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var abrege = FormeLigne.Texte(r, "Abrege");
        var nom = Nom(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom"));
        var adresse = FormeLigne.Texte(r, "LigneAdresse");
        return new LigneLue(nom.Length > 0 ? nom : abrege, FormeLigne.Joindre($"compte {FormeLigne.Texte(r, "NumeroCompte")}", $"abrégé {abrege}",
                adresse.Length > 0 ? "adresse par défaut" : "sans adresse par défaut"), Groupe, adresse.Length > 0 ? "Validee" : "AFaire", [])
        {
            Id = FormeLigne.Texte(r, "Id"),
        };
    }

    /// <summary>Civilité, nom et prénom, séparés par un blanc (m_insereClient :450 : Trim(civilité & " " & nom & " " & prénom)).</summary>
    internal static string Nom(string civilite, string nom, string prenom) => string.Join(" ", new[] { civilite, nom, prenom }
        .Where(s => s.Length > 0)).Trim();
}
