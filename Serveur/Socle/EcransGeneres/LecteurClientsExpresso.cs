using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Clients en compte » (PROC_GCLIENT) : la liste des clients en compte (CLIEN_TYPE = 'C') et la fiche d'un client. Lot 21 du
/// plan-0b5d53ce (05/12/2026). Ajouter et modifier : EcrivainClientsExpresso.cs, qui délègue à EcritureClients.
/// SOURCE (RIG v2 / Expresso) : frmListeClients.frm (la liste, cmdRechercheClt, optStd / optPC) ; frmClient.frm (la fiche, ChargeIdentification,
/// ChargeParametres) ; l'ancien PROC_GCLIENT (OPE_CRITERES.cs:42-123, la requête ; DgvRow.cs:21-37, le type du client).
/// LA LISTE : les mêmes clients que LectureClients.LireAsync (EcransMain), avec les critères de recherche en plus. La colonne Groupe montre
/// le CODE du groupe, celui que la fiche écrit ; le libellé de CLIENT_GROUPE_REF n'est pas encore affiché (écart à noter au compte rendu).
/// GROUPES : « Standard » et « Compte PC » (EstComptePc), comme les deux options de la liste (optStd / optPC).
/// ETAT : sans nom -> AFaire « Sans nom » ; statut A -> Validee « Actif » ; B ou S -> EnCours « Compte bloqué ou en sommeil ».
/// LA FICHE : les champs hors colonnes, par section (Identité, Adresse, Toque, Boîte greffe, Procédure, Communication, Paramétrage, Informations) ;
/// les colonnes (abrégé, nom, compte, groupe, état) sont dans la ligne. Procédure : le compte PC et le numéro de sa procédure ou prévention reliée.
/// Adresse : la PAR DÉFAUT (rec.ClientAdresse, ParDefaut = 1 ; lot 21). Toque et boîte greffe : les types T et B (ParDefaut = 0). Contacts : rec.ClientContact,
/// une liste éditable (section Contacts), lue ici en JSON comme EcritureClients l'attend (lot 21, 07/12/2026).
/// </summary>
internal sealed class LecteurClientsExpresso : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_GCLIENT";

    internal const string Standard = "Standard", ComptePc = "Compte PC";

    public IReadOnlyCollection<string> Criteres { get; } = [RoutesClients.ChampAbrege, RoutesClients.ChampNom, RoutesClients.ChampCompte];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(c.Abrege LIKE @texte OR c.Nom LIKE @texte OR c.NumeroCompte LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(RoutesClients.ChampAbrege) is { } abrege) f.Ajouter("c.Abrege LIKE @abrege", ("@abrege", FormeLigne.Contient(abrege)));
        if (recherche.Critere(RoutesClients.ChampNom) is { } nom) f.Ajouter("c.Nom LIKE @nom", ("@nom", FormeLigne.Contient(nom)));
        if (recherche.Critere(RoutesClients.ChampCompte) is { } compte) f.Ajouter("c.NumeroCompte LIKE @compte", ("@compte", FormeLigne.Contient(compte)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) c.Id, c.NumeroCompte, c.Abrege, c.Nom, c.Prenom, c.Groupe, c.Statut, c.EstCompteWeb, c.EstComptePc, c.CodeGreffe,
                   COUNT(*) OVER () AS Total
            FROM rec.Client AS c
            WHERE c.Type = 'C' {f.EnSuite}
            ORDER BY c.Abrege, c.Id
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var abrege = FormeLigne.Texte(r, "Abrege");
        var nom = FormeLigne.Texte(r, "Nom");
        var prenom = FormeLigne.Texte(r, "Prenom");
        var compte = FormeLigne.Texte(r, "NumeroCompte");
        var groupe = FormeLigne.Texte(r, "Groupe");
        var statut = FormeLigne.Texte(r, "Statut");
        var pc = r["EstComptePc"] is true;
        var type = LectureClients.TypeClient(r["EstCompteWeb"] is true, pc, FormeLigne.Texte(r, "CodeGreffe"), groupe);
        var etat = nom.Length == 0 ? "AFaire" : statut == "A" ? "Validee" : "EnCours";
        var affiche = $"{nom} {prenom}".Trim();
        var precisions = FormeLigne.Joindre($"compte {compte}", $"abrégé {abrege}", type.Length > 0 ? type : null,
            statut switch { "A" => "actif", "B" => "bloqué", "S" => "en sommeil", _ => null });
        return new LigneLue(affiche.Length > 0 ? affiche : abrege, precisions, pc ? ComptePc : Standard, etat, [])
        {
            Id = FormeLigne.Texte(r, "Id"),
            // Dans l'ordre des Colonnes du descripteur : abrégé, nom, compte, groupe (code), état.
            Valeurs = [abrege, nom, compte, groupe, statut],
        };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (CriteresConsultation.Entier(id) is not { } n) return null;
        // fix-ok: cause MESUREE (fiche client) : la toque (type T) et la boîte greffe (type B) de rec.ClientAdresse n'étaient pas lues. Lues AVANT la
        // fiche : une connexion n'ouvre qu'un lecteur à la fois.
        var secondaires = await LireSecondairesAsync(baseGreffe, n, ct);
        var contacts = await LireContactsAsync(baseGreffe, n, ct);
        // Les deux numéros sont la procédure (PC) et la prévention (groupe PR) reliées au client : « *NA* » si elle n'a pas de numéro, NULL si
        // aucune n'est reliée (frmClient.frm:5517-5528). Le commentaire reste hors de la requête : LectureV2 n'accepte qu'un SELECT pur.
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT c.Abrege, c.Nom, c.Prenom, c.Siren, c.Email, c.Telephone, c.TelephonePortable, c.ModePaiement, c.SeuilCompte, c.ReleveFacture,
                   c.BlocNotes, c.EstComptePc, c.Groupe,
                   (SELECT TOP (1) ISNULL(NULLIF(LTRIM(RTRIM(p.PRCLL_NUM_PC)), ''), '*NA*') FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_CLIEN = c.Id) AS NumeroProcedure,
                   (SELECT TOP (1) ISNULL(NULLIF(LTRIM(RTRIM(v.PREVE_NUM_PRV)), ''), '*NA*') FROM v2.PREVENTION AS v WHERE v.PREVE_ID_CLIEN = c.Id) AS NumeroPrevention,
                   (SELECT TOP (1) a.LigneAdresse FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1 ORDER BY a.Id) AS AdresseLigne,
                   (SELECT TOP (1) a.SuiteAdresse FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1 ORDER BY a.Id) AS AdresseSuite,
                   (SELECT TOP (1) a.CodePostal FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1 ORDER BY a.Id) AS AdresseCodePostal,
                   (SELECT TOP (1) a.Localite FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1 ORDER BY a.Id) AS AdresseLocalite
            FROM rec.Client AS c
            WHERE c.Id = @id AND c.Type = 'C'
            """, ct, new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        static ChampFiche M(string libelle, string valeur) => new(libelle, valeur) { Modifiable = true };
        static ChampFiche Coche(string libelle) => new(libelle, FormeLigne.Case(false)) { Modifiable = true };
        var nom = FormeLigne.Texte(r, "Nom");
        var prenom = FormeLigne.Texte(r, "Prenom");
        var abrege = FormeLigne.Texte(r, "Abrege");
        var provision = r["SeuilCompte"] is decimal p ? p.ToString("0.00", CultureInfo.GetCultureInfo("fr-FR")) : "";
        // Le type et le numéro de PC : la procédure de la prévention (groupe PR) n'est pas celle d'une procédure collective (frmClient.frm:5517-5528).
        var numeroPc = FormeLigne.Texte(r, FormeLigne.Texte(r, "Groupe") == EcritureClients.GroupePrevention ? "NumeroPrevention" : "NumeroProcedure");
        var toque = secondaires.GetValueOrDefault("T");
        var boite = secondaires.GetValueOrDefault("B");
        return new FicheEcran(Procedure, id, $"{nom} {prenom}".Trim() is { Length: > 0 } titre ? titre : abrege,
        [
            new("Identité", [M(RoutesClients.ChampPrenom, prenom), M(RoutesClients.ChampSiren, FormeLigne.Texte(r, "Siren"))]),
            // fix-ok: cause MESUREE (lecture de LireFicheAsync avant ce lot : la fiche n'avait aucune section Adresse et sa requête ne lisait pas
            // rec.ClientAdresse) : l'adresse PAR DÉFAUT (ParDefaut = 1) est lue ici, comme EcritureClients l'écrit.
            new("Adresse", [M(RoutesClients.ChampLigneAdresse, FormeLigne.Texte(r, "AdresseLigne")), M(RoutesClients.ChampComplementAdresse, FormeLigne.Texte(r, "AdresseSuite")),
                            M(RoutesClients.ChampCodePostal, FormeLigne.Texte(r, "AdresseCodePostal")), M(RoutesClients.ChampVille, FormeLigne.Texte(r, "AdresseLocalite"))]),
            new("Toque", [M(RoutesClients.ChampLigneToque, toque?.Ligne ?? ""), M(RoutesClients.ChampComplementToque, toque?.Complement ?? ""),
                          M(RoutesClients.ChampCodePostalToque, toque?.CodePostal ?? ""), M(RoutesClients.ChampVilleToque, toque?.Ville ?? ""),
                          Coche(RoutesClients.ChampSupprimerToque)]),
            new("Boîte greffe", [M(RoutesClients.ChampLigneBoite, boite?.Ligne ?? ""), M(RoutesClients.ChampComplementBoite, boite?.Complement ?? ""),
                                 M(RoutesClients.ChampCodePostalBoite, boite?.CodePostal ?? ""), M(RoutesClients.ChampVilleBoite, boite?.Ville ?? ""),
                                 Coche(RoutesClients.ChampSupprimerBoite)]),
            new("Procédure", [M(RoutesClients.ChampComptePc, FormeLigne.Case(r["EstComptePc"] is true)), M(RoutesClients.ChampNumeroPc, numeroPc)]),
            new("Communication", [M(RoutesClients.ChampMail, FormeLigne.Texte(r, "Email")), M(RoutesClients.ChampTelephone, FormeLigne.Texte(r, "Telephone")),
                                  M(RoutesClients.ChampPortable, FormeLigne.Texte(r, "TelephonePortable"))]),
            // Les contacts (frmClient.frm, « Informations Contacts ») : une liste éditable, lue en JSON (LireContactsAsync).
            new("Contacts", [M(RoutesClients.ChampContacts, contacts)]),
            new("Paramétrage", [M(RoutesClients.ChampModePaiement, FormeLigne.Texte(r, "ModePaiement")), M(RoutesClients.ChampProvision, provision),
                                M(RoutesClients.ChampReleveFacture, FormeLigne.Case(r["ReleveFacture"] is true))]),
            // fix-ok: cause MESURÉE au banc EcransGeneresBaseCheck (section 4, « fiche ... fautifs : Informations > Dernière modification » sur les
            // fiches 2606625, 1516201, 2606627) : le contrôle exige que chaque champ de la fiche figure au descripteur, et la date de dernière
            // modification (sans écrivain) n'y figure pas. Retirée de la fiche, pas du descripteur (un champ affiché sans saisie y serait faux).
            new("Informations", [M(RoutesClients.ChampNotes, FormeLigne.Texte(r, "BlocNotes"))]),
        ]);
    }

    /// <summary>
    /// Les contacts du client (rec.ClientContact) en JSON, la forme que lit EcritureClients (LireContactsSaisisAsync) : une ligne par contact, une
    /// clé par titre de colonne (RoutesClients.ColonnesContacts, même ordre que les colonnes SQL ci-dessous) et « id » pour la ligne enregistrée.
    /// Lue AVANT la fiche : une connexion n'ouvre qu'un lecteur à la fois.
    /// </summary>
    private static async Task<string> LireContactsAsync(SqlConnection baseGreffe, int id, CancellationToken ct)
    {
        var lignes = new List<Dictionary<string, string>>();
        await using (var r = await LectureV2.LireAsync(baseGreffe,
            "SELECT Id, Nom, Prenom, Fonction, Service, Telephone, Fax, Email, Portable FROM rec.ClientContact WHERE IdClient = @id ORDER BY Id",
            ct, new SqlParameter("@id", id)))
        {
            string[] colonnesSql = ["Nom", "Prenom", "Fonction", "Service", "Telephone", "Fax", "Email", "Portable"];
            while (await r.ReadAsync(ct))
            {
                var ligne = new Dictionary<string, string> { ["id"] = r.GetInt32(0).ToString(CultureInfo.InvariantCulture) };
                for (var i = 0; i < colonnesSql.Length; i++) ligne[RoutesClients.ColonnesContacts[i]] = FormeLigne.Texte(r, colonnesSql[i]);
                lignes.Add(ligne);
            }
        }
        return JsonSerializer.Serialize(lignes, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    /// <summary>Une adresse secondaire lue : la ligne, le complément, le code postal et la ville de rec.ClientAdresse.</summary>
    private sealed record Lue(string Ligne, string Complement, string CodePostal, string Ville);

    /// <summary>La toque (« T ») et la boîte greffe (« B ») du client : la première ligne de chaque type (rec.ClientAdresse, ParDefaut = 0 ;
    /// frmClient.frm, lvwAdresse). Une seule par type, comme la VB6 : une seconde ligne du même type n'est pas lue.</summary>
    private static async Task<Dictionary<string, Lue>> LireSecondairesAsync(SqlConnection baseGreffe, int id, CancellationToken ct)
    {
        var lues = new Dictionary<string, Lue>(StringComparer.Ordinal);
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT a.TypeAdresse, a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite
            FROM rec.ClientAdresse AS a WHERE a.IdClient = @id AND a.ParDefaut = 0 AND a.TypeAdresse IN ('T', 'B') ORDER BY a.Id
            """, ct, new SqlParameter("@id", id));
        while (await r.ReadAsync(ct))
        {
            var type = FormeLigne.Texte(r, "TypeAdresse");
            if (!lues.ContainsKey(type))
                lues[type] = new Lue(FormeLigne.Texte(r, "LigneAdresse"), FormeLigne.Texte(r, "SuiteAdresse"), FormeLigne.Texte(r, "CodePostal"),
                    FormeLigne.Texte(r, "Localite"));
        }
        return lues;
    }
}

// ============================================================
// LES ÉDITIONS DES CLIENTS EN COMPTE (lot 40 du plan-0b5d53ce, « Expresso 2b », 09/12/2026) : la liste des clients (PROC_CLILISTE,
// menu Expresso CLILISTE), les étiquettes (PROC_CLIETIQUETTE, menu CLIETIQUETTE) et l'évolution du CA (PROC_CLIEVOLSOLDE, menu
// CLIEVOLSOLDEW). Écrivains : EcrivainClientsExpresso.cs (en fin de fichier) ; descripteurs : Pont/EcransGeneres/ExpressoClients.cs.
// RIG v2 n'écrit RIEN en base pour ces trois éditions : il ouvre un état Crystal à l'écran (FrmCrystal.LancerEditionCrystal). La V3 pose
// l'état dans la file des éditions (EditionsEtatsV2.PoserAsync), comme la balance des clients (EcrivainBalanceClients.cs).
// ============================================================

/// <summary>
/// Les critères de la liste des clients (frmEditionListeClient.frm, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) et ses requêtes.
/// LES CRITÈRES (le designer et Form_Load :563-634) : les groupes cochés (tous à l'ouverture, cmdSelectAll_Click :619) ; « Actif » coché
/// (:620) ; « Standard » coché (designer, chkCltStd Value = 1), PC et WEB décochés ; tri par compte (:621) ; « Avec adresse » coché (:622).
/// La V3 les tient en listes : un choix vide vaut celui de la fenêtre à l'ouverture. Les groupes : leurs CODES (R_CLIENTGROU_VALEUR), séparés
/// par des virgules ; vide = tous les groupes, comme la fenêtre à l'ouverture.
/// LES FILTRES (m_PreparerCritere :737-821) : CLIEN_TYPE = 'C' ; « Actif » seul : CLIEN_STATUT &lt;&gt; 'S' (un statut vide n'en est pas, comme le
/// SQL de RIG v2) ; « En sommeil » seul : = 'S' ; les deux : aucun ; le type (les sept combinaisons des trois cases, :759-783) ; les groupes
/// (CLIEN_GROUPE IN, :803-816) ; le tri (:786-800 : compte, abrégé, nom, ou groupe puis abrégé ; la V3 départage les égalités par l'identifiant).
/// SANS ADRESSE (m_PreparerRecordset :698-735) : CLIENT_GROUPE_REF INNER JOIN CLIENT -- un client dont le groupe n'est pas au référentiel ne
/// sort pas. AVEC ADRESSE (m_RemplirCrystal :825-994) : une ligne PAR ADRESSE du client (CLIENT_ADRESSE, jointure interne : un client sans
/// adresse ne sort pas), avec son statut, son groupe, son téléphone, son fax et son courriel (la table ##LISTE_CLIENT_COMPTE, :852-870).
/// LE TITRE (m_ConstruitTitreEtat :996-1059), AU CARACTÈRE PRÈS : « Liste des clients en compte- Actif - Triée par Numéro de compte client »
/// (les espaces de RIG v2 compris : « tout type » et « en compte et PC » finissent par une espace, les autres non).
/// ÉCART NOMMÉ : la ligne d'adresse est celle de rec.ClientAdresse (CLIAD_LIGNE_ADRESSE) ; RIG v2 la recompose d'ADRESSE_BASE
/// (ConstruireLigneAdresse) et n'en garde que les adresses reliées à ADRESSE_BASE (INNER JOIN, :889).
/// </summary>
internal sealed record CriteresListeClients(IReadOnlyList<string> Groupes, bool Actifs, bool EnSommeil, bool Standard, bool Pc, bool Web,
                                            string Tri, bool AvecAdresse)
{
    internal const string CritereGroupes = "Groupes de clients", CritereStatut = "Statut", CritereType = "Type de clients",
        CritereTri = "Tri", CritereEdition = "Type d'édition";

    /// <summary>Les choix de chaque liste ; le premier est celui de la fenêtre VB6 à l'ouverture.</summary>
    internal static readonly string[] Statuts = ["Actif", "En sommeil", "Actif et en sommeil"],
        Types = ["Standard", "PC", "WEB", "Standard et PC", "Standard et WEB", "PC et WEB", "Standard, PC et WEB"],
        Tris = ["Compte", "Abrégé", "Nom", "Groupe"],
        Editions = ["Avec adresse", "Sans adresse"];

    internal static readonly string[] Libelles = [CritereGroupes, CritereStatut, CritereType, CritereTri, CritereEdition];

    /// <summary>Les critères saisis ; un choix hors de sa liste est refusé, rouge sur son champ.</summary>
    internal static (CriteresListeClients? Criteres, ChampEnErreur? Refus) Lire(Func<string, string?> saisie)
    {
        var refus = (ChampEnErreur?)null;
        string Choix(string libelle, string[] choix)
        {
            var lu = (saisie(libelle) ?? "").Trim();
            if (lu.Length == 0) return choix[0];
            if (choix.Contains(lu, StringComparer.Ordinal)) return lu;
            refus ??= new ChampEnErreur(libelle, $"« {libelle} » : « {lu} » n'est pas un choix de la liste ({string.Join(", ", choix)}).");
            return choix[0];
        }
        var statut = Choix(CritereStatut, Statuts);
        var type = Choix(CritereType, Types);
        var tri = Choix(CritereTri, Tris);
        var edition = Choix(CritereEdition, Editions);
        if (refus is not null) return (null, refus);
        var groupes = (saisie(CritereGroupes) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return (new CriteresListeClients(groupes, statut != "En sommeil", statut != "Actif",
            type.Contains("Standard", StringComparison.Ordinal), type.Contains("PC", StringComparison.Ordinal), type.Contains("WEB", StringComparison.Ordinal),
            tri, edition == "Avec adresse"), null);
    }

    /// <summary>Le titre de l'état, m_ConstruitTitreEtat (:996-1059) au caractère près.</summary>
    internal string Titre
    {
        get
        {
            var type = (Standard, Pc, Web) switch
            {
                (true, true, true) => "Liste des clients tout type ",
                (true, true, false) => "Liste des clients en compte et PC ",
                (true, false, true) => "Liste des clients en compte et WEB",
                (true, false, false) => "Liste des clients en compte",
                (false, true, true) => "Liste des clients PC et WEB",
                (false, true, false) => "Liste des clients PC",
                _ => "Liste des clients WEB",
            };
            var statut = Actifs && EnSommeil ? "- Tous Statuts - " : Actifs ? "- Actif - " : "- En sommeil - ";
            var tri = Tri switch
            {
                "Abrégé" => "Triée par Abrégé client",
                "Nom" => "Triée par Nom client",
                "Groupe" => "Triée par Groupe client",
                _ => "Triée par Numéro de compte client",
            };
            return type + statut + tri;
        }
    }

    /// <summary>Les filtres de m_PreparerCritere (:737-821), en SQL de la V3 (rec.Client AS c), valeurs écrites en clair : la requête de
    /// l'état (REQUETE) se relit seule, comme celle de RIG v2.</summary>
    private string Filtres()
    {
        var filtres = new List<string> { "c.Type = 'C'" };
        if (Actifs != EnSommeil) filtres.Add(Actifs ? "c.Statut <> 'S'" : "c.Statut = 'S'");
        var type = (Standard, Pc, Web) switch
        {
            (true, true, true) => null,
            (true, true, false) => "c.EstCompteWeb = 0",
            (true, false, true) => "c.EstComptePc = 0",
            (true, false, false) => "c.EstComptePc = 0 AND c.EstCompteWeb = 0",
            (false, true, true) => "(c.EstComptePc = 1 OR c.EstCompteWeb = 1)",
            (false, true, false) => "c.EstComptePc = 1 AND c.EstCompteWeb = 0",
            _ => "c.EstComptePc = 0 AND c.EstCompteWeb = 1",
        };
        if (type is not null) filtres.Add(type);
        if (Groupes.Count > 0) filtres.Add($"c.Groupe IN ({string.Join(", ", Groupes.Select(g => "'" + g.Replace("'", "''", StringComparison.Ordinal) + "'"))})");
        return string.Join(" AND ", filtres);
    }

    /// <summary>Les lignes de l'état (une par client, ou une par adresse avec adresses), colonnes de la V3 ; Cle : l'identifiant de la ligne.</summary>
    internal string Core() => AvecAdresse
        ? $"""
            SELECT CONCAT(c.Id, '-', a.Id) AS Cle, c.Id AS IdClient, a.Id AS IdAdresse, c.NumeroCompte, c.Abrege, c.Nom, c.Statut, c.Groupe,
                   g.R_CLIENTGROU_LIBELLE_ECRAN AS LibelleGroupe, c.EstComptePc, c.EstCompteWeb, a.LigneAdresse, a.SuiteAdresse, a.CodePostal,
                   a.Localite, a.ParDefaut, a.Pays, c.Telephone, c.Fax, c.Email
            FROM rec.Client AS c
            INNER JOIN v2.CLIENT_GROUPE_REF AS g ON g.R_CLIENTGROU_VALEUR = c.Groupe
            INNER JOIN rec.ClientAdresse AS a ON a.IdClient = c.Id
            WHERE {Filtres()}
            """
        : $"""
            SELECT CAST(c.Id AS varchar(20)) AS Cle, c.Id AS IdClient, 0 AS IdAdresse, c.NumeroCompte, c.Abrege, c.Nom, c.Statut, c.Groupe,
                   g.R_CLIENTGROU_LIBELLE_ECRAN AS LibelleGroupe, c.EstComptePc, c.EstCompteWeb, CAST(NULL AS varchar(255)) AS LigneAdresse,
                   CAST(NULL AS varchar(255)) AS SuiteAdresse, CAST(NULL AS varchar(32)) AS CodePostal, CAST(NULL AS varchar(255)) AS Localite,
                   CAST(NULL AS bit) AS ParDefaut, CAST(NULL AS varchar(32)) AS Pays, c.Telephone, c.Fax, c.Email
            FROM v2.CLIENT_GROUPE_REF AS g
            INNER JOIN rec.Client AS c ON g.R_CLIENTGROU_VALEUR = c.Groupe
            WHERE {Filtres()}
            """;

    /// <summary>L'ordre de m_PreparerCritere (:786-800) sur les lignes z de <see cref="Core"/>, départagé par le client puis l'adresse.</summary>
    internal string Ordre => Tri switch
    {
        "Abrégé" => "z.Abrege, z.IdClient, z.IdAdresse",
        "Nom" => "z.Nom, z.IdClient, z.IdAdresse",
        "Groupe" => "z.Groupe, z.Abrege, z.IdClient, z.IdAdresse",
        _ => "z.NumeroCompte, z.IdClient, z.IdAdresse",
    };

    /// <summary>La requête de l'état (REQUETE), aux colonnes de RIG v2 : celles du recordset sans adresse (m_PreparerRecordset :723-725), ou celles
    /// de la table ##LISTE_CLIENT_COMPTE avec adresses (:852-870, lue :954-957).</summary>
    internal string RequeteEtat() => AvecAdresse
        ? $"""
            SELECT z.NumeroCompte AS CLIEN_NUMERO_COMPTE, z.Abrege AS CLIEN_ABREGE, z.Nom AS CLIEN_NOM, z.Statut AS CLIEN_STATUT,
                   z.Groupe AS R_CLIENTGROU_VALEUR, z.LibelleGroupe AS R_CLIENTGROU_LIBELLE_ECRAN, z.LigneAdresse AS CLIAD_LIGNE_ADRESSE,
                   z.SuiteAdresse AS CLIAD_SUITE_ADRESSE, z.CodePostal AS CLIAD_CODE_POSTAL, z.Localite AS CLIAD_LOCALITE_POSTALE,
                   z.ParDefaut AS CLIAD_ADRESSE_PAR_DEFAUT, z.Pays AS CLIAD_PAYS, z.Telephone AS CLIEN_TELEPHONE, z.Fax AS CLIEN_FAX, z.Email AS CLIEN_EMAIL
            FROM ({Core()}) z ORDER BY {Ordre}
            """
        : $"""
            SELECT z.NumeroCompte AS CLIEN_NUMERO_COMPTE, z.Abrege AS CLIEN_ABREGE, z.Nom AS CLIEN_NOM, z.LibelleGroupe AS R_CLIENTGROU_LIBELLE_ECRAN
            FROM ({Core()}) z ORDER BY {Ordre}
            """;
}

/// <summary>
/// « Liste des clients » (PROC_CLILISTE) : les lignes de l'état que « Visualiser » pose (EcrivainListeClientsExpresso). Comme RIG v2
/// (frmEditionListeClient n'a pas de liste, seulement ses critères), rien n'est lu à l'ouverture : la recherche montre les lignes des critères.
/// </summary>
internal sealed class LecteurListeClientsExpresso : IRechercheEcran
{
    public string Procedure => "PROC_CLILISTE";

    internal const string Standard = "Standard", ComptePc = "Compte PC", CompteWeb = "Compte WEB";

    public IReadOnlyCollection<string> Criteres { get; } = CriteresListeClients.Libelles;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (criteres, _) = CriteresListeClients.Lire(recherche.Critere);
        if (criteres is null) return Task.FromResult(new LignesLues([], 0));
        // Le texte de la recherche réduit la liste à l'écran (abrégé, nom, compte) ; « Visualiser » refuse alors une liste réduite
        // (EditionsPosees.HorsListe) : RIG v2 imprime tout le résultat de ses critères.
        var texte = string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte.Trim();
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP ({Math.Max(1, plafond)}) z.*, COUNT(*) OVER () AS Total FROM ({criteres.Core()}) z
            {(texte is null ? "" : "WHERE z.Abrege LIKE @texte OR z.Nom LIKE @texte OR z.NumeroCompte LIKE @texte")}
            ORDER BY {criteres.Ordre}
            """, Ligne, ct, texte is null ? [] : [new SqlParameter("@texte", FormeLigne.Contient(texte))]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var nom = FormeLigne.Texte(r, "Nom");
        var abrege = FormeLigne.Texte(r, "Abrege");
        var compte = FormeLigne.Texte(r, "NumeroCompte");
        var statut = FormeLigne.Texte(r, "Statut");
        var ligne = FormeLigne.Texte(r, "LigneAdresse");
        var cp = FormeLigne.Texte(r, "CodePostal");
        var localite = FormeLigne.Texte(r, "Localite");
        var groupe = r["EstComptePc"] is true ? ComptePc : r["EstCompteWeb"] is true ? CompteWeb : Standard;
        var etat = nom.Length == 0 ? "AFaire" : statut == "S" ? "EnCours" : "Validee";
        var precisions = FormeLigne.Joindre($"compte {compte}", $"abrégé {abrege}", FormeLigne.Texte(r, "LibelleGroupe"),
            statut == "S" ? "en sommeil" : null, ligne.Length > 0 ? Adresse(ligne, cp, localite) : null);
        // Dans l'ordre des Colonnes du descripteur : compte, abrégé, nom, groupe (libellé), adresse, code postal, localité.
        return new LigneLue(nom.Length > 0 ? nom : abrege, precisions, groupe, etat, [])
        {
            Id = FormeLigne.Texte(r, "Cle"),
            Valeurs = [compte, abrege, nom, FormeLigne.Texte(r, "LibelleGroupe"), ligne, cp, localite],
        };
    }

    /// <summary>« ligne code postal ville » : un morceau vide est sauté (une adresse sans code postal ne garde pas deux espaces).</summary>
    internal static string Adresse(params string[] morceaux) => string.Join(" ", morceaux.Where(m => m.Length > 0));
}

/// <summary>
/// « Étiquettes des clients » (PROC_CLIETIQUETTE) : la liste de frmClientEtiquettes.frm, ChargeList (:164-254) -- les clients en compte ACTIFS
/// hors comptes PC (ChargementSQL « CLIEN_TYPE='C' AND CLIEN_STATUT = 'A' AND CLIEN_IS_COMPTE_PC = 0 », :177), triés par abrégé (SortKey 1,
/// :236-238), à cocher. « Visualiser » (EcrivainEtiquettesClients) pose les étiquettes des clients cochés dans la file des éditions.
/// L'ÉTAT DE LA LIGNE dit ce que l'étiquette portera : l'adresse PAR DÉFAUT du client (Validee), une adresse par défaut sans code postal ou sans
/// ville (EnCours « Adresse à compléter »), aucune adresse par défaut (AFaire « Sans adresse » : l'étiquette n'a que le nom, :465).
/// </summary>
internal sealed class LecteurEtiquettesClients : IRechercheEcran
{
    public string Procedure => "PROC_CLIETIQUETTE";

    internal const string Groupe = "Clients en compte";

    /// <summary>Les colonnes de la liste VB6 (ChargeList :203-206 : compte, abrégé, nom), en critères : elles réduisent la liste à l'écran ; seuls les
    /// clients COCHÉS reçoivent une étiquette, comme dans RIG v2.</summary>
    public IReadOnlyCollection<string> Criteres { get; } = [RoutesClients.ChampAbrege, RoutesClients.ChampNom, RoutesClients.ChampCompte];

    /// <summary>La population de ChargeList (:177) ; l'adresse par défaut : la première (rec.ClientAdresse, ParDefaut = 1, plus petit identifiant).</summary>
    internal const string Clients = """
        SELECT c.Id, c.NumeroCompte, c.Abrege, c.Nom, c.Prenom, c.Civilite, ad.LigneAdresse, ad.SuiteAdresse, ad.CodePostal, ad.Localite
        FROM rec.Client AS c
        OUTER APPLY (SELECT TOP (1) a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite FROM rec.ClientAdresse AS a
                     WHERE a.IdClient = c.Id AND a.ParDefaut = 1 ORDER BY a.Id) AS ad
        WHERE c.Type = 'C' AND c.Statut = 'A' AND c.EstComptePc = 0
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(z.Abrege LIKE @texte OR z.Nom LIKE @texte OR z.NumeroCompte LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(RoutesClients.ChampAbrege) is { } abrege) f.Ajouter("z.Abrege LIKE @abrege", ("@abrege", FormeLigne.Contient(abrege)));
        if (recherche.Critere(RoutesClients.ChampNom) is { } nom) f.Ajouter("z.Nom LIKE @nom", ("@nom", FormeLigne.Contient(nom)));
        if (recherche.Critere(RoutesClients.ChampCompte) is { } compte) f.Ajouter("z.NumeroCompte LIKE @compte", ("@compte", FormeLigne.Contient(compte)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) z.*, COUNT(*) OVER () AS Total FROM ({Clients}) z
            WHERE 1 = 1 {f.EnSuite}
            ORDER BY z.Abrege, z.Id
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", Math.Max(1, plafond))));

    /// <summary>Le nom de l'étiquette : Trim(civilité nom prénom), m_insereClient (:452).</summary>
    internal static string NomEtiquette(string civilite, string nom, string prenom) => $"{civilite} {nom} {prenom}".Trim();

    private static LigneLue Ligne(SqlDataReader r)
    {
        var ligne = FormeLigne.Texte(r, "LigneAdresse");
        var cp = FormeLigne.Texte(r, "CodePostal");
        var ville = FormeLigne.Texte(r, "Localite");
        var etat = r["LigneAdresse"] is DBNull ? "AFaire" : cp.Length == 0 || ville.Length == 0 ? "EnCours" : "Validee";
        var nom = NomEtiquette(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom"));
        var precisions = FormeLigne.Joindre($"compte {FormeLigne.Texte(r, "NumeroCompte")}", $"abrégé {FormeLigne.Texte(r, "Abrege")}",
            etat == "AFaire" ? "sans adresse par défaut" : LecteurListeClientsExpresso.Adresse(ligne, cp, ville));
        return new LigneLue(nom, precisions, Groupe, etat, []) { Id = FormeLigne.Texte(r, "Id") };
    }
}

/// <summary>
/// Les critères et la requête de l'évolution du CA (frmClientEvolSolde.frm, cmdImprimer_Click :171-249). LES CRITÈRES : la période (Form_Load
/// :322-329 : du 1er janvier de l'année au dernier jour du mois courant ; DtpDebut_Validate :314-316 ramène le début au 1er de son mois) et le type
/// de comptes (optStd, optPC, optWEB ; le menu CLIEVOLSOLDEW, seul à ouvrir la fenêtre, coche WEB : frmLeft.frm:1006-1011). LE REFUS : la fin
/// avant le 1er du mois du début (:178-181), le message de RIG v2. LA REQUÊTE (:191-205) : les articles utilisés (ARTICLE_UTILISE) de la période,
/// du 1er du mois du début (CDSup) au dernier jour du mois de la fin (CDInf), par client et par mois : SUM(ARTUT_MONTANT_TTC), groupés comme RIG v2
/// (abrégé, nom, prénom, civilité, année, mois, compte WEB) et triés par année, mois, abrégé. Aucun filtre sur CLIEN_TYPE : un client divers
/// compte, comme dans RIG v2. Standard : CLIEN_IS_COMPTE_PC = 0 et ARTUT_CODE_ARTICLE &lt;&gt; 'WEB' ; PC : CLIEN_IS_COMPTE_PC = 1 ; WEB :
/// ARTUT_CODE_ARTICLE = 'WEB'. LE TITRE (:219-229) : « Evolution du CA des clients en compte », « ... des comptes WEB », « ... des comptes PC »,
/// puis une fin de ligne et « du 01 janvier 2026 au 31 décembre 2026 » (Format « dd mmmm yyyy »).
/// </summary>
internal sealed record CriteresEvolutionCa(DateTime Debut, DateTime Fin, string Type)
{
    internal const string CritereDebut = "Date de début", CritereFin = "Date de fin", CritereType = "Type de comptes";
    internal const string Web = "Comptes WEB", Standard = "Comptes standard", Pc = "Comptes PC";
    internal static readonly string[] Types = [Web, Standard, Pc];
    internal static readonly string[] Libelles = [CritereDebut, CritereFin, CritereType];

    /// <summary>Le message de RIG v2 (:179), ses deux parties jointes.</summary>
    internal const string FinAvantDebut = "La date de fin ne peut pas être inférieure à la date de début. Veuillez vérifier la période saisie.";

    internal static (CriteresEvolutionCa? Criteres, ChampEnErreur? Refus) Lire(Func<string, string?> saisie, DateTime aujourdhui)
    {
        var debut = new DateTime(aujourdhui.Year, 1, 1);
        var fin = new DateTime(aujourdhui.Year, aujourdhui.Month, DateTime.DaysInMonth(aujourdhui.Year, aujourdhui.Month));
        if (saisie(CritereDebut) is { Length: > 0 } d)
        {
            if (CriteresConsultation.Date(d) is not { } lu)
                return (null, new ChampEnErreur(CritereDebut, $"« {CritereDebut} » : une date (jj/mm/aaaa), « {d} » saisi."));
            debut = lu;
        }
        if (saisie(CritereFin) is { Length: > 0 } f)
        {
            if (CriteresConsultation.Date(f) is not { } lu)
                return (null, new ChampEnErreur(CritereFin, $"« {CritereFin} » : une date (jj/mm/aaaa), « {f} » saisi."));
            fin = lu;
        }
        debut = new DateTime(debut.Year, debut.Month, 1);
        if (fin.Date < debut) return (null, new ChampEnErreur(CritereFin, FinAvantDebut));
        var type = (saisie(CritereType) ?? "").Trim();
        if (type.Length == 0) type = Web;
        if (!Types.Contains(type, StringComparer.Ordinal))
            return (null, new ChampEnErreur(CritereType, $"« {CritereType} » : « {type} » n'est pas un choix de la liste ({string.Join(", ", Types)})."));
        return (new CriteresEvolutionCa(debut, fin.Date, type), null);
    }

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Le titre de l'état (:219-229), fin de ligne comprise (Chr(10)).</summary>
    internal string Titre => Type switch
    {
        Web => "Evolution du CA des comptes WEB",
        Pc => "Evolution du CA des comptes PC",
        _ => "Evolution du CA des clients en compte",
    } + "\n" + $"du {Debut.ToString("dd MMMM yyyy", Francais)} au {Fin.ToString("dd MMMM yyyy", Francais)}";

    /// <summary>Le dernier jour du mois de la fin (m_RenvoyerDernierJourDuMois), borne CDInf (23:59:59).</summary>
    private DateTime FinDuMois => new(Fin.Year, Fin.Month, DateTime.DaysInMonth(Fin.Year, Fin.Month));

    private string Population => Type switch
    {
        Pc => "c.EstComptePc = 1",
        Web => "a.ARTUT_CODE_ARTICLE = 'WEB'",
        _ => "c.EstComptePc = 0 AND a.ARTUT_CODE_ARTICLE <> 'WEB'",
    };

    /// <summary>La requête de RIG v2 (:191-205), ses colonnes et son tri, bornes écrites en clair ; Rang : le rang de la ligne dans ce tri (l'identifiant
    /// de la ligne à l'écran).</summary>
    internal string Requete() => $"""
        SELECT ROW_NUMBER() OVER (ORDER BY q.annee, q.Mois, q.CLIEN_ABREGE, q.CLIEN_NOM, q.CLIEN_PRENOM, q.CLIEN_CIVILITE, q.CLIEN_IS_COMPTE_WEB) AS Rang, q.*
        FROM (SELECT c.Abrege AS CLIEN_ABREGE, c.Nom AS CLIEN_NOM, c.Prenom AS CLIEN_PRENOM, c.Civilite AS CLIEN_CIVILITE,
                     YEAR(a.ARTUT_DATE_CREATION) AS annee, MONTH(a.ARTUT_DATE_CREATION) AS Mois, SUM(a.ARTUT_MONTANT_TTC) AS SommeMensuelle,
                     c.EstCompteWeb AS CLIEN_IS_COMPTE_WEB
              FROM rec.Client AS c INNER JOIN v2.ARTICLE_UTILISE AS a ON c.Id = a.ARTUT_ID_CLIEN
              WHERE {Population} AND a.ARTUT_DATE_CREATION >= CAST('{Debut:yyyy-MM-dd}T00:00:00' AS datetime)
                AND a.ARTUT_DATE_CREATION <= CAST('{FinDuMois:yyyy-MM-dd}T23:59:59' AS datetime)
              GROUP BY c.Abrege, c.Nom, c.Prenom, c.Civilite, YEAR(a.ARTUT_DATE_CREATION), MONTH(a.ARTUT_DATE_CREATION), c.EstCompteWeb) AS q
        """;
}

/// <summary>
/// « Évolution du CA » (PROC_CLIEVOLSOLDE) : les lignes de l'état que « Visualiser » pose (EcrivainEvolutionCaClients), une par client et par mois.
/// Rien n'est lu à l'ouverture (frmClientEvolSolde n'a pas de liste) : la recherche montre les lignes des critères.
/// </summary>
internal sealed class LecteurEvolutionCaClients : IRechercheEcran
{
    public string Procedure => "PROC_CLIEVOLSOLDE";

    public IReadOnlyCollection<string> Criteres { get; } = CriteresEvolutionCa.Libelles;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (criteres, _) = CriteresEvolutionCa.Lire(recherche.Critere, aujourdhui);
        if (criteres is null) return Task.FromResult(new LignesLues([], 0));
        // Le texte de la recherche réduit la liste à l'écran à un client (abrégé ou nom) : son évolution mois par mois. « Visualiser » refuse
        // une liste réduite (EditionsPosees.HorsListe) : RIG v2 imprime l'évolution de tous les comptes du type.
        var texte = string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte.Trim();
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP ({Math.Max(1, plafond)}) z.*, COUNT(*) OVER () AS Total FROM ({criteres.Requete()}) z
            {(texte is null ? "" : "WHERE z.CLIEN_ABREGE LIKE @texte OR z.CLIEN_NOM LIKE @texte")}
            ORDER BY z.Rang
            """, r => Ligne(r, criteres.Type), ct, texte is null ? [] : [new SqlParameter("@texte", FormeLigne.Contient(texte))]);
    }

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    private static LigneLue Ligne(SqlDataReader r, string type)
    {
        var abrege = FormeLigne.Texte(r, "CLIEN_ABREGE");
        var nom = $"{FormeLigne.Texte(r, "CLIEN_NOM")} {FormeLigne.Texte(r, "CLIEN_PRENOM")}".Trim();
        var annee = Convert.ToInt32(r["annee"], CultureInfo.InvariantCulture);
        var mois = Convert.ToInt32(r["Mois"], CultureInfo.InvariantCulture);
        var montant = CriteresConsultation.Decimal(r, "SommeMensuelle") ?? 0m;
        var etat = montant < 0 ? "AFaire" : montant == 0 ? "EnCours" : "Validee";
        var precisions = FormeLigne.Joindre(new DateTime(annee, mois, 1).ToString("MMMM yyyy", Francais), nom, CriteresConsultation.Euros(montant));
        // Dans l'ordre des Colonnes du descripteur : année, mois, abrégé, nom, CA du mois.
        return new LigneLue(abrege, precisions, type, etat, [])
        {
            Id = Convert.ToString(r["Rang"], CultureInfo.InvariantCulture),
            Valeurs = [annee.ToString(CultureInfo.InvariantCulture), mois.ToString("00", CultureInfo.InvariantCulture), abrege, nom,
                       montant.ToString("0.00", CultureInfo.InvariantCulture)],
        };
    }
}
