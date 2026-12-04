using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LA LISTE DES CLIENTS À IMPRIMER (PROC_CLILISTE, lot 21 « Expresso 2/6 », 04/12/2026). Menu VB6 : CLILISTE (frmLeft.frm, Case « CLILISTE »,
// qui ouvre frmEditionListeClient). Lecteur : ce fichier (recherche). « Visualiser » : EcrivainListeClients.cs. Descripteur : Pont/EcransGeneres/ExpressoClients.cs.
//
// SOURCE FAISANT FOI : frmEditionListeClient.frm (RIG_Factu_Expresso) :
//   - à l'ouverture (Form_Load :563-634) : statut Actif, adresses cochées, tri par compte, tous les groupes (cmdSelectAll_Click :619) ;
//     les types Standard et PC cochés (chkCltStd, chkCltPC), WEB décoché (sans Value à la conception) ;
//   - les critères (m_PreparerCritere :737-821) : CLIEN_TYPE = 'C' ; statut (CLIEN_STATUT <> 'S' pour « Actif », = 'S' pour « En sommeil ») ;
//     type (les sept combinaisons des cases, :759-783) ; groupes (CLIEN_GROUPE IN, :798-816) ; tri (:786-800) ;
//   - la liste (m_PreparerRecordset :698-735) : CLIENT INNER JOIN CLIENT_GROUPE_REF : un client dont le groupe n'est pas dans la table n'est pas listé ;
//   - avec adresses (m_RemplirCrystal :825-994) : une ligne PAR ADRESSE, et seulement pour un client qui en a une (INNER JOIN ADRESSE_BASE, :886-892) ;
//   - le titre (m_ConstruitTitreEtat, :996) et l'état : Expresso_ListeClients.rpt sans adresse (:400, :675), Expresso_ListeClientsAdresse.rpt avec (:972).
//
// ÉCARTS NOMMÉS :
//   - groupes : la fenêtre coche les groupes d'une liste lue en base (CLIENT_GROUPE_REF). La V3 n'a pas de case lue en base : le champ
//     « Groupes de clients » reçoit les codes séparés par des virgules. Vide = tous les groupes (l'état de la fenêtre au chargement). VB6 refuse
//     « aucun groupe coché » (:463-476) : la V3 ne peut pas l'exprimer et lit un champ vide comme « tous ». Un code inconnu est refusé en rouge.
//   - l'aperçu à l'écran : une ligne par client (la fenêtre n'a pas d'aperçu) ; l'état posé, lui, suit VB6 (une ligne par adresse, avec adresses).
//
// ÉCRITURES : aucune. L'état est posé dans la file des éditions (EditionsEtatsV2.PoserAsync), comme la balance et les étiquettes.
// ============================================================

/// <summary>Les critères de la liste imprimée, tels que la fenêtre VB6 les pose (valeurs par défaut comprises : le premier choix de chaque liste).</summary>
internal sealed record CriteresListe(IReadOnlyList<string> Groupes, bool Actifs, bool EnSommeil, bool Standard, bool Pc, bool Web, string Tri, bool AvecAdresses)
{
    /// <summary>Les libellés des critères : ceux du descripteur (Pont/EcransGeneres/ExpressoClients.cs), au mot près.</summary>
    internal const string LibelleGroupes = "Groupes de clients", Statut = "Statut", TypeCompte = "Type de compte", LibelleTri = "Tri", Adresses = "Adresses";

    /// <summary>Les choix des listes.</summary>
    internal const string StatutEnSommeil = "En sommeil", StatutTous = "Actifs et en sommeil", SansAdresse = "Sans adresse";

    /// <summary>Le titre de l'état (m_ConstruitTitreEtat, :996) : le type de compte, le statut, le tri.</summary>
    internal string Titre => $"{TitreType()} - {TitreStatut()} - Triée par {TitreTri()}";

    private string TitreType() => (Standard, Pc, Web) switch
    {
        (true, true, true) => "Liste des clients tout type",
        (true, true, false) => "Liste des clients en compte et PC",
        (true, false, true) => "Liste des clients en compte et WEB",
        (true, false, false) => "Liste des clients en compte",
        (false, true, true) => "Liste des clients PC et WEB",
        (false, true, false) => "Liste des clients PC",
        (false, false, true) => "Liste des clients WEB",
        _ => "Liste des clients",
    };

    private string TitreStatut() => Actifs && EnSommeil ? "Tous Statuts" : Actifs ? "Actif" : "En sommeil";

    private string TitreTri() => Tri switch
    {
        "Abrégé" => "Abrégé client",
        "Nom" => "Nom client",
        "Groupe" => "Groupe client",
        _ => "Numéro de compte client",
    };

    /// <summary>Les critères lus dans les valeurs du geste ou de la recherche. Une valeur absente prend le premier choix de la fenêtre VB6.</summary>
    internal static CriteresListe Lire(Func<string, string?> valeur)
    {
        var groupes = (valeur(LibelleGroupes) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var (actifs, sommeil) = valeur(Statut) switch
        {
            StatutEnSommeil => (false, true),
            StatutTous => (true, true),
            _ => (true, false),
        };
        var (std, pc, web) = valeur(TypeCompte) switch
        {
            "Standard" => (true, false, false),
            "PC" => (false, true, false),
            "WEB" => (false, false, true),
            "Standard et WEB" => (true, false, true),
            "PC et WEB" => (false, true, true),
            "Tous les types" => (true, true, true),
            _ => (true, true, false),
        };
        var tri = valeur(LibelleTri) switch
        {
            "Abrégé" => "Abrégé",
            "Nom" => "Nom",
            "Groupe" => "Groupe",
            _ => "Numéro de compte",
        };
        return new CriteresListe(groupes, actifs, sommeil, std, pc, web, tri, valeur(Adresses) != SansAdresse);
    }
}

/// <summary>Les requêtes de la liste : l'aperçu à l'écran (une ligne par client) et l'état posé (une ligne par adresse, avec adresses).</summary>
internal static class ListeClients
{
    /// <summary>Les filtres de m_PreparerCritere : le client en compte, son statut, son type de compte, ses groupes.</summary>
    internal static string Filtres(CriteresListe c)
    {
        var filtres = new List<string> { "c.Type = 'C'" };
        // Actif : CLIEN_STATUT <> 'S' (:751-752) ; En sommeil : = 'S' (:754) ; les deux : aucun filtre (:748-749).
        if (c.Actifs != c.EnSommeil) filtres.Add(c.Actifs ? "c.Statut <> 'S'" : "c.Statut = 'S'");
        if (FiltreType(c.Standard, c.Pc, c.Web) is { } type) filtres.Add(type);
        if (c.Groupes.Count > 0) filtres.Add($"c.Groupe IN ({string.Join(", ", c.Groupes.Select(Texte))})");
        return string.Join(" AND ", filtres);
    }

    /// <summary>Le filtre des types de compte : les sept combinaisons de frmEditionListeClient.frm:759-783 ; null : les trois types.</summary>
    internal static string? FiltreType(bool std, bool pc, bool web) => (std, pc, web) switch
    {
        (true, true, true) => null,
        (true, true, false) => "c.EstCompteWeb = 0",
        (true, false, true) => "c.EstComptePc = 0",
        (true, false, false) => "c.EstComptePc = 0 AND c.EstCompteWeb = 0",
        (false, true, true) => "(c.EstComptePc = 1 OR c.EstCompteWeb = 1)",
        (false, true, false) => "c.EstComptePc = 1 AND c.EstCompteWeb = 0",
        (false, false, true) => "c.EstComptePc = 0 AND c.EstCompteWeb = 1",
        _ => "1 = 0",
    };

    /// <summary>L'ordre de frmEditionListeClient.frm:786-800 ; l'identifiant départage les égalités. Préfixe : « q. » (aperçu) ou « c. » (état).</summary>
    internal static string Tri(CriteresListe c, string prefixe) => c.Tri switch
    {
        "Abrégé" => $"{prefixe}Abrege ASC, {prefixe}Id ASC",
        "Nom" => $"{prefixe}Nom ASC, {prefixe}Id ASC",
        "Groupe" => $"{prefixe}Groupe ASC, {prefixe}Abrege ASC, {prefixe}Id ASC",
        _ => $"{prefixe}NumeroCompte ASC, {prefixe}Id ASC",
    };

    /// <summary>Avec adresses : seul un client qui a une adresse figure (INNER JOIN ADRESSE_BASE, frmEditionListeClient.frm:886-892).</summary>
    private static string Adresse(CriteresListe c) => c.AvecAdresses ? " AND EXISTS (SELECT 1 FROM rec.ClientAdresse AS x WHERE x.IdClient = c.Id)" : "";

    /// <summary>L'aperçu à l'écran : une ligne par client, avec son adresse par défaut (ou la première). Le filtre texte porte sur l'abrégé.</summary>
    internal static string Lignes(CriteresListe c) => $"""
        SELECT TOP (@plafond) q.*, COUNT(*) OVER () AS Total
        FROM (
            SELECT c.Id, c.NumeroCompte, c.Abrege, c.Nom, c.Statut, c.Groupe, g.R_CLIENTGROU_LIBELLE_ECRAN AS LibelleGroupe,
                   ad.LigneAdresse, ad.CodePostal, ad.Localite
            FROM rec.Client AS c
            INNER JOIN v2.CLIENT_GROUPE_REF AS g ON g.R_CLIENTGROU_VALEUR = c.Groupe
            OUTER APPLY (SELECT TOP (1) a.LigneAdresse, a.CodePostal, a.Localite FROM rec.ClientAdresse AS a
                         WHERE a.IdClient = c.Id ORDER BY a.ParDefaut DESC) AS ad
            WHERE {Filtres(c)}{Adresse(c)}
        ) AS q
        WHERE (@texte IS NULL OR q.Abrege LIKE @texte)
        ORDER BY {Tri(c, "q.")}
        """;

    /// <summary>Les clients de la sélection (leurs identifiants à l'écran) : un identifiant absent ne sort pas.</summary>
    internal static string Retenus(IReadOnlyCollection<int> ids) => ids.Count > 0 ? $"c.Id IN ({string.Join(",", ids)})" : "1 = 0";

    /// <summary>Le corps de l'état (FROM ... WHERE) : une ligne par client, ou par adresse avec adresses, comme frmEditionListeClient.frm:886-892.</summary>
    internal static string Corps(CriteresListe c, IReadOnlyCollection<int> ids) => $"""
        FROM rec.Client AS c
        INNER JOIN v2.CLIENT_GROUPE_REF AS g ON g.R_CLIENTGROU_VALEUR = c.Groupe
        {(c.AvecAdresses ? "INNER JOIN rec.ClientAdresse AS a ON a.IdClient = c.Id" : "")}
        WHERE {Filtres(c)} AND {Retenus(ids)}
        """;

    /// <summary>La requête que l'état relit (REQUETE, EditionsEtatsV2.Etat) : les lignes retenues, dans l'ordre de la fenêtre VB6.</summary>
    internal static string Etat(CriteresListe c, IReadOnlyCollection<int> ids) => c.AvecAdresses
        ? $"SELECT c.NumeroCompte, c.Abrege, c.Nom, g.R_CLIENTGROU_LIBELLE_ECRAN AS LibelleGroupe, c.Statut, c.Email, c.Telephone, c.Fax, "
          + $"a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite, a.Pays, a.ParDefaut {Corps(c, ids)} ORDER BY {Tri(c, "c.")}, a.ParDefaut DESC"
        : $"SELECT c.NumeroCompte, c.Abrege, c.Nom, g.R_CLIENTGROU_LIBELLE_ECRAN AS LibelleGroupe {Corps(c, ids)} ORDER BY {Tri(c, "c.")}";

    /// <summary>Le nombre de lignes que l'état imprimera : zéro, « Aucun élément trouvé ».</summary>
    internal static string Nombre(CriteresListe c, IReadOnlyCollection<int> ids) => $"SELECT COUNT(*) {Corps(c, ids)}";

    /// <summary>Un texte de SQL (N'...', apostrophes doublées). Les codes de groupe sont vérifiés dans leur table avant.</summary>
    internal static string Texte(string s) => "N'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";
}

/// <summary>Le lecteur de la liste à imprimer (PROC_CLILISTE) : rien à l'ouverture (la fenêtre ne calcule qu'à la demande), la liste à la recherche.</summary>
internal sealed class LecteurListeClients : IRechercheEcran
{
    public string Procedure => "PROC_CLILISTE";

    /// <summary>Le groupe unique de la liste (le descripteur n'en nomme qu'un).</summary>
    internal const string Groupe = "Clients en compte";

    /// <summary>Les critères du descripteur (Pont/EcransGeneres/ExpressoClients.cs), dans son ordre.</summary>
    public IReadOnlyCollection<string> Criteres { get; } =
        [CriteresListe.LibelleGroupes, CriteresListe.Statut, CriteresListe.TypeCompte, CriteresListe.LibelleTri, CriteresListe.Adresses];

    /// <summary>frmEditionListeClient : rien n'est calculé à l'ouverture ; la liste se lit à la recherche, avec ses critères.</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var criteres = CriteresListe.Lire(recherche.Critere);
        var texte = string.IsNullOrWhiteSpace(recherche.Texte) ? null : FormeLigne.Contient(recherche.Texte);
        return LectureEcran.LireAsync(baseGreffe, ListeClients.Lignes(criteres), Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@texte", (object?)texte ?? DBNull.Value));
    }

    /// <summary>Une ligne de la liste : le compte, le nom, le groupe, le statut et l'adresse par défaut.</summary>
    private static LigneLue Ligne(SqlDataReader r)
    {
        var abrege = FormeLigne.Texte(r, "Abrege");
        var compte = FormeLigne.Texte(r, "NumeroCompte");
        var statut = Libelle(FormeLigne.Texte(r, "Statut"));
        var adresse = string.Join(" ", new[] { FormeLigne.Texte(r, "LigneAdresse"), FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Localite") }
            .Where(s => s.Length > 0));
        // Un client sans adresse le dit à l'écran (comme « sans adresse par défaut » dans les étiquettes), au lieu d'une case vide.
        if (adresse.Length == 0) adresse = "sans adresse";
        return new LigneLue(abrege, FormeLigne.Joindre($"compte {compte}", statut), Groupe, "AFaire", [])
        {
            Id = FormeLigne.Texte(r, "Id"),
            Valeurs = [compte, abrege, FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "LibelleGroupe"), statut, adresse],
        };
    }

    /// <summary>Le libellé du statut, comme l'écran l'affiche (EtatsEcran : Actif, En sommeil, Bloqué).</summary>
    internal static string Libelle(string code) => code switch
    {
        "S" => "En sommeil",
        "B" => "Bloqué",
        _ => "Actif",
    };
}
