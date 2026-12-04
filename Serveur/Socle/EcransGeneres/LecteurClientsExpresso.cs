using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES LIGNES DES ECRANS « CLIENTS ET TIERS PAYEURS » DE L'EXPRESSO (plan-0b5d53ce, lot 21, « Expresso 2/6 », 04/12/2026).
// Source faisant foi : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso. Le geste des tiers payeurs :
// EcrivainTiersPayeursExpresso.cs. Le relevé de compte a son lecteur et son écrivain à part (LecteurRelevesClients.cs, EcrivainRelevesClients.cs).
// Mode d'emploi : LecteurEcran.cs.
//
// TIERS PAYEURS (PROC_GESTTIERSPAYEURS) -- LecteurTiersPayeurs :
//   - la liste : frmPayeurListe.frm:161 « SELECT * FROM PAYEUR WHERE PYEUR_IS_PRINCIPAL = 1 ORDER BY PYEUR_ABREGE » (ChargeList,
//     :156-184). Les payeurs d'une procédure collective ne sont pas principaux : ils ne s'y montrent pas ;
//   - la recherche : abrégé, désignation, ville (la liste VB6 n'a pas de recherche : la recherche s'AJOUTE à la liste, elle ne la remplace pas) ;
//   - la fiche : frmPayeurFiche.frm, Form_Activate (:386-422) : abrégé, nom, voie, complément, code postal, ville, courriel, et le
//     mandataire PC rattaché (MANDATAIRE_PC, cboPayeur :445). Les colonnes « Ventilations » et « Factures » sont lues pour la
//     suppression (frmPayeurListe.frm:218-261) : elles disent pourquoi un payeur ne se supprime pas ;
//   - PYEUR_IS_ACTIF : la fiche VB6 ne le lit ni ne l'écrit (la colonne vaut 1 par défaut, schéma de la base) : l'écran ne le montre pas.
// ETAT : libellé vide -> « Sans désignation » (AFaire) ; ni code postal ni ville -> « Adresse à compléter » (EnCours) ; sinon « Enregistré »
// (Validee). VALEURS : dans l'ordre des Colonnes du descripteur (Abrégé, Désignation, Mandataire PC, Adresse, Complément, Code postal,
// Ville, Courriel).
// ============================================================

/// <summary>Le payeur principal de l'Expresso : lecture de la liste, recherche et fiche (PROC_GESTTIERSPAYEURS).</summary>
internal sealed class LecteurTiersPayeurs : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_GESTTIERSPAYEURS";

    /// <summary>Le groupe unique de la liste : les payeurs principaux (le descripteur n'en nomme qu'un).</summary>
    internal const string Groupe = "Tiers payeurs";

    // Les libellés des colonnes (et des champs de la fiche) : ce que le descripteur nomme, au mot près.
    internal const string ColAbrege = "Abrégé", ColDesignation = "Désignation", ColMandataire = "Mandataire PC", ColAdresse = "Adresse",
                          ColComplement = "Complément", ColCodePostal = "Code postal", ColVille = "Ville", ColCourriel = "Courriel";

    public IReadOnlyCollection<string> Criteres { get; } = [ColAbrege, ColDesignation, ColVille];

    private const string Requete = """
        SELECT TOP (@plafond) p.PYEUR_ID_PYEUR, p.PYEUR_ABREGE, p.PYEUR_LIBELLE, p.PYEUR_LIGNE_ADRESSE, p.PYEUR_SUITE_ADRESSE,
               p.PYEUR_CODE_POSTAL, p.PYEUR_LOCALITE_POSTALE, p.PYEUR_EMAIL, m.MNDPC_ABREGE, COUNT(*) OVER () AS Total
        FROM v2.PAYEUR AS p
        LEFT JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = p.PYEUR_ID_MNDPC
        WHERE p.PYEUR_IS_PRINCIPAL = 1 /*filtres*/
        ORDER BY p.PYEUR_ABREGE, p.PYEUR_ID_PYEUR
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(p.PYEUR_ABREGE LIKE @texte OR p.PYEUR_LIBELLE LIKE @texte OR p.PYEUR_LOCALITE_POSTALE LIKE @texte)",
                ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(ColAbrege) is { } abrege) f.Ajouter("p.PYEUR_ABREGE LIKE @abrege", ("@abrege", FormeLigne.Contient(abrege)));
        if (recherche.Critere(ColDesignation) is { } libelle) f.Ajouter("p.PYEUR_LIBELLE LIKE @libelle", ("@libelle", FormeLigne.Contient(libelle)));
        if (recherche.Critere(ColVille) is { } ville) f.Ajouter("p.PYEUR_LOCALITE_POSTALE LIKE @ville", ("@ville", FormeLigne.Contient(ville)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var abrege = FormeLigne.Texte(r, "PYEUR_ABREGE");
        var libelle = FormeLigne.Texte(r, "PYEUR_LIBELLE");
        var cp = FormeLigne.Texte(r, "PYEUR_CODE_POSTAL");
        var ville = FormeLigne.Texte(r, "PYEUR_LOCALITE_POSTALE");
        var etat = libelle.Length == 0 ? "AFaire" : cp.Length == 0 && ville.Length == 0 ? "EnCours" : "Validee";
        var lieu = $"{cp} {ville}".Trim();
        var precisions = FormeLigne.Joindre($"abrégé {abrege}", lieu.Length > 0 ? lieu : "adresse à compléter", FormeLigne.Texte(r, "PYEUR_EMAIL"));
        return new LigneLue(libelle.Length > 0 ? libelle : abrege, precisions, Groupe, etat, [])
        {
            Id = FormeLigne.Texte(r, "PYEUR_ID_PYEUR"),
            Valeurs = [abrege, libelle, FormeLigne.Texte(r, "MNDPC_ABREGE"), FormeLigne.Texte(r, "PYEUR_LIGNE_ADRESSE"),
                       FormeLigne.Texte(r, "PYEUR_SUITE_ADRESSE"), cp, ville, FormeLigne.Texte(r, "PYEUR_EMAIL")],
        };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (CriteresConsultation.Entier(id) is not { } n) return null;
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT p.PYEUR_ABREGE, p.PYEUR_LIBELLE, p.PYEUR_LIGNE_ADRESSE, p.PYEUR_SUITE_ADRESSE, p.PYEUR_CODE_POSTAL, p.PYEUR_LOCALITE_POSTALE,
                   p.PYEUR_EMAIL, m.MNDPC_ABREGE AS Mandataire,
                   (SELECT COUNT(*) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_PYEUR = p.PYEUR_ID_PYEUR) AS Ventilations,
                   (SELECT COUNT(*) FROM v2.FACTURE AS f WHERE f.FACTU_ID_PYEUR = p.PYEUR_ID_PYEUR) AS Factures
            FROM v2.PAYEUR AS p LEFT JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = p.PYEUR_ID_MNDPC
            WHERE p.PYEUR_ID_PYEUR = @id AND p.PYEUR_IS_PRINCIPAL = 1
            """, ct, new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        static ChampFiche Modifiable(string libelle, string valeur) => new(libelle, valeur) { Modifiable = true };
        var abrege = FormeLigne.Texte(r, "PYEUR_ABREGE");
        var libelle = FormeLigne.Texte(r, "PYEUR_LIBELLE");
        return new FicheEcran(Procedure, id, libelle.Length > 0 ? libelle : abrege,
        [
            new SectionFiche("Identité", [Modifiable(ColAbrege, abrege), Modifiable(ColDesignation, libelle),
                                          Modifiable(ColMandataire, FormeLigne.Texte(r, "Mandataire"))]),
            new SectionFiche("Adresse", [Modifiable(ColAdresse, FormeLigne.Texte(r, "PYEUR_LIGNE_ADRESSE")),
                                         Modifiable(ColComplement, FormeLigne.Texte(r, "PYEUR_SUITE_ADRESSE")),
                                         Modifiable(ColCodePostal, FormeLigne.Texte(r, "PYEUR_CODE_POSTAL")),
                                         Modifiable(ColVille, FormeLigne.Texte(r, "PYEUR_LOCALITE_POSTALE")),
                                         Modifiable(ColCourriel, FormeLigne.Texte(r, "PYEUR_EMAIL"))]),
            new SectionFiche("Utilisations", [new ChampFiche("Ventilations", FormeLigne.Texte(r, "Ventilations")),
                                              new ChampFiche("Factures", FormeLigne.Texte(r, "Factures"))]),
        ]);
    }
}

// ============================================================
// LA LISTE DES CLIENTS EN COMPTE (PROC_GCLIENT, lot 21) : LecteurClientsEnCompte. Source VB6 : frmListeClients.frm.
//   - « Charger » (CmdCharger_Click :300-302) lit la liste : rien n'est lu à l'ouverture, la liste s'ouvre vide.
//   - ChargeList (:842-930) : CLIEN_TYPE = 'C' ; statut (cboChoixClts, défaut « Actif » :784-788 ; « Tous statuts » ne filtre pas) ;
//     type de compte (optStd, Value = True :103-109, défaut « Std » ; optPC, optPrev, optWEB :885-894) ; critère de recherche
//     (cboCritereRechClt, défaut « Abrégé » :779, LIKE %texte% :900-910) : le texte porte sur l'abrégé, Compte et Intitulé se joignent.
//   - ligne (lvwListeClients :944-954) : l'intitulé, puis le compte, l'abrégé et le type de compte (LectureClients.TypeClient, comme
//     DgvRow.GetTypeClient). La suppression des lignes cochées : EcrivainClientsExpresso.cs (cmdSupprimer_Click :566-699).
//     Tri par abrégé (:970-972).
//     encaissements (cmdSupprimer_Click :598-620). Tri par abrégé (:970-972).
// Etats : Actif -> Validee, En sommeil -> EnCours, Bloqué -> AFaire. Une valeur de statut ou de type hors liste ne trouve aucune ligne.
// fix-ok: cause mesurée le 04/12/2026 : la fiche lue (LireFicheAsync, TableAsync, LibelleStatut) n'avait plus d'écran une fois la liste
// passée en File (une File n'ouvre pas de fiche par ligne) ; code retiré, aucun défaut de lecture corrigé. Le using EcransMain sert
// LectureClients.TypeClient.
// ============================================================

/// <summary>La liste des clients en compte (PROC_GCLIENT), lue comme « Charger » de RIG v2 : statut, type de compte et critères.</summary>
internal sealed class LecteurClientsEnCompte : IRechercheEcran
{
    public string Procedure => "PROC_GCLIENT";

    /// <summary>Le groupe unique de la liste (le descripteur n'en nomme qu'un).</summary>
    internal const string Groupe = "Clients en compte";

    // Les critères, au mot près du descripteur (Pont/EcransGeneres/ExpressoClients.cs).
    internal const string CritereCompte = "Compte", CritereIntitule = "Intitulé", CritereStatut = "Statut", CritereType = "Type de compte";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereCompte, CritereIntitule, CritereStatut, CritereType];

    private const string Requete = """
        SELECT TOP (@plafond) c.Id, c.NumeroCompte, c.Abrege, c.Nom, c.Statut, c.Groupe, c.EstComptePc, c.EstCompteWeb, c.CodeGreffe,
               COUNT(*) OVER () AS Total
        FROM rec.Client AS c
        WHERE c.Type = 'C' /*filtres*/
        ORDER BY c.Abrege, c.Id
        """;

    /// <summary>frmListeClients.frm : rien n'est chargé à l'ouverture (« Charger » lance la liste, :300-302).</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        f.Ajouter("1 = 0");
        return Lire(baseGreffe, f, plafond, ct);
    }

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte)) f.Ajouter("c.Abrege LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereCompte) is { } compte) f.Ajouter("c.NumeroCompte LIKE @compte", ("@compte", FormeLigne.Contient(compte)));
        if (recherche.Critere(CritereIntitule) is { } intitule) f.Ajouter("c.Nom LIKE @intitule", ("@intitule", FormeLigne.Contient(intitule)));
        // cboChoixClts : « Actif » par défaut ; « Tous statuts » ne filtre pas le statut (frmListeClients.frm:784-788, :875-884).
        var statut = recherche.Critere(CritereStatut) ?? "Actif";
        if (statut != "Tous statuts") f.Ajouter(ClauseStatut(statut));
        // optStd par défaut (frmListeClients.frm:103-109) : ni PC ni web.
        f.Ajouter(ClauseType(recherche.Critere(CritereType) ?? "Standard"));
        return Lire(baseGreffe, f, plafond, ct);
    }

    /// <summary>Une valeur hors liste ne trouve rien : un domaine fermé, pas une erreur.</summary>
    private static string ClauseStatut(string statut) => statut switch
    {
        "Actif" => "c.Statut = 'A'",
        "Bloqué" => "c.Statut = 'B'",
        "En sommeil" => "c.Statut = 'S'",
        _ => "1 = 0",
    };

    /// <summary>Les quatre options de la fenêtre VB6 (ChargeList :885-894), dans son ordre de priorité.</summary>
    private static string ClauseType(string type) => type switch
    {
        "Standard" => "c.EstComptePc = 0 AND c.EstCompteWeb = 0",
        "PC" => "c.EstComptePc = 1 AND c.Groupe <> 'PR'",
        "Prévention" => "c.EstComptePc = 1 AND c.Groupe = 'PR'",
        "Web" => "c.EstCompteWeb = 1",
        _ => "1 = 0",
    };

    private static async Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
    {
        var sql = Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal);
        return await LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var statut = FormeLigne.Texte(r, "Statut");
        var compte = FormeLigne.Texte(r, "NumeroCompte");
        var abrege = FormeLigne.Texte(r, "Abrege");
        var intitule = FormeLigne.Texte(r, "Nom");
        var type = LectureClients.TypeClient(r["EstCompteWeb"] is true, r["EstComptePc"] is true, FormeLigne.Texte(r, "CodeGreffe"), FormeLigne.Texte(r, "Groupe"));
        var etat = statut switch { "B" => "AFaire", "S" => "EnCours", _ => "Validee" };
        return new LigneLue(intitule.Length > 0 ? intitule : abrege, FormeLigne.Joindre($"compte {compte}", $"abrégé {abrege}", type), Groupe, etat, [])
        {
            Id = FormeLigne.Texte(r, "Id"),
        };
    }
}
