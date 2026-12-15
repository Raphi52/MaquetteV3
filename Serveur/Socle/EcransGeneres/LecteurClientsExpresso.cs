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
                   c.BlocNotes, c.EstComptePc, c.EstCompteWeb, c.Groupe, c.Statut,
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
            // Les colonnes de la ligne que la fiche de RIG v2 laisse changer (frmClient.frm : txtNomAbregeClt, txtIntituleClt, cboGroupeClient, cboStatut ;
            // EcritureClients : l'abrégé refusé une fois transmis à Infogreffe, OPE_IDENTIFICATION.cs:92) : modifiables, la forme en fait des cases
            // de la ligne (FormeReferentiel.champDeColonne). Le numéro de compte ne change plus une fois le client créé (:95) : absent, donc lu.
            // fix-ok: cause mesurée (lot 54 du plan-0b5d53ce, capture d10 du 12/12/2026) -- la ligne d'un client ouvert ne se saisissait pas : la
            // fiche ne déclarait aucune de ses colonnes, et le nom, le groupe et l'état d'un client en compte ne se modifiaient pas.
            new("Identité", [M(RoutesClients.ChampAbrege, abrege), M(RoutesClients.ChampNom, nom), M(RoutesClients.ChampGroupe, FormeLigne.Texte(r, "Groupe")),
                             M(RoutesClients.ChampEtat, FormeLigne.Texte(r, "Statut")),
                             M(RoutesClients.ChampPrenom, prenom), M(RoutesClients.ChampSiren, FormeLigne.Texte(r, "Siren"))]),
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
            new("Procédure", [M(RoutesClients.ChampComptePc, FormeLigne.Case(r["EstComptePc"] is true)), M(RoutesClients.ChampCompteWeb, FormeLigne.Case(r["EstCompteWeb"] is true)),
                              M(RoutesClients.ChampNumeroPc, numeroPc)]),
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

// ============================================================
// LOT 45 du plan-0b5d53ce (« Expresso 2c », 11/12/2026) : les lecteurs des fenêtres clients que le lot 21 a laissées. Descripteurs :
// Pont/EcransGeneres/ExpressoClients.cs ; gestes : EcrivainClientsExpresso.cs (fin du fichier). SOURCE FAISANT FOI : le programme VB6 Expresso,
// D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso. Dans la base V3, CLIENT est rec.Client (Id = CLIEN_ID_CLIEN), CLIENT_ADRESSE
// rec.ClientAdresse, PARAMETRAGE soc.Reglage, GREFFE_PARAMETRE soc.ParametreGreffe et UTILISATEUR soc.Compte (IdV2 = UTLST_ID_UTLST).
// ============================================================

/// <summary>
/// « Clients divers » (PROC_CLIDIVERS) : frmGestClienDivers.frm (menu CLIDIVERS, frmLeft.frm:684-688).
/// LA FENÊTRE S'OUVRE VIDE (Form_Load :2762-2808 ne lance pas la recherche) ; cmdRecherche_Click (:2011-2154) :
///   - un texte de plus de 2 caractères : « prénom nom » ou « nom prénom » COMMENÇANT par le texte, le nom CONTENANT le texte, ou l'abrégé
///     commençant par le texte ; avec « Contenant » coché (optContenant), les trois « commençant » deviennent « contenant » (:2056-2060) ;
///   - un texte de 1 ou 2 caractères : le nom ÉGAL au texte (:2063-2064) ;
///   - sans texte : modifiés du « Du » au « Au » (DtpDebut, DtpFin : aujourd'hui à l'ouverture, :2776-2777) ;
///   - toujours CLIEN_TYPE = 'D' (:2079) et le statut (cboStatut : « Tous » à l'ouverture ; « Actif » = A, « En sommeil » = S, :2080-2085) ;
///   - l'ordre : nom, abrégé (:2087).
/// ÉCART NOMMÉ : RIG v2 joint CLIENT_ADRESSE sans filtre (une ligne par adresse du client) ; la V3 rend UNE ligne par client, son adresse par
/// défaut (sinon la première). Le critère « utilisateur » de RIG v2 (txtUtilisateur, rempli par un double-clic sur la liste des créateurs de
/// l'onglet « Statistiques », lvwCreateursClients_DblClick :2992) n'a pas de saisie ici.
/// REGLE D'ETAT : sans adresse -> AFaire « Sans adresse » ; statut S -> EnCours « En sommeil » ; sinon Validee « Actif ».
/// LA FICHE (lvwListeClients_ItemClick :3033-3123) : l'adresse, le courriel, le SIREN, la date de naissance, le client spécial (groupe DS ET relevé
/// de factures, :2128-2132), la fusion (vide) et l'utilisation (AfficherUtilisation :3125-3210 : factures, encaissements, demandes tarifées,
/// clients d'expédition).
/// </summary>
internal sealed class LecteurClientsDivers : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_CLIDIVERS";

    internal const string Groupe = "Clients divers";
    internal const string CritereContenant = "Contenant", CritereStatut = "Statut", CritereDu = "Du", CritereAu = "Au";
    internal const string SectionAdresse = "Adresse", SectionIdentification = "Identification", SectionParametrage = "Paramétrage",
                          SectionFusion = "Fusion", SectionUtilisation = "Utilisation";
    internal const string ChampCivilite = "Civilité", ChampNom = "Nom", ChampPrenom = "Prénom", ChampStatut = "Statut",
                          ChampAdresse = "Adresse", ChampComplement = "Complément", ChampCodePostal = "Code postal", ChampVille = "Ville",
                          ChampMail = "E-mail", ChampSiren = "SIREN", ChampNaissance = "Date de naissance", ChampSpecial = "Client spécial",
                          ChampMaitre = "Client maître", ChampMalgre = "Fusionner malgré des noms très différents";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereContenant, CritereStatut, CritereDu, CritereAu];

    private static readonly LignesLues Vide = new([], 0);

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(Vide);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        var texte = recherche.Texte?.Trim() ?? "";
        if (texte.Length > 2)
        {
            // La concaténation garde la règle SQL de RIG v2 : un prénom NULL rend « prénom nom » NULL, qui ne répond pas.
            var avant = recherche.Critere(CritereContenant) is { } c && Oui(c) ? "%" : "";
            f.Ajouter("c.Prenom + ' ' + c.Nom LIKE @debut OR c.Nom + ' ' + c.Prenom LIKE @debut OR c.Nom LIKE @dedans OR c.Abrege LIKE @debut",
                ("@debut", avant + texte + "%"), ("@dedans", "%" + texte + "%"));
        }
        else if (texte.Length > 0) f.Ajouter("c.Nom = @nom", ("@nom", texte));
        else
        {
            DateTime? du = aujourdhui.Date, au = aujourdhui.Date;
            if (recherche.Critere(CritereDu) is { } d && (du = CriteresConsultation.Date(d)) is null) return Task.FromResult(Vide);
            if (recherche.Critere(CritereAu) is { } a && (au = CriteresConsultation.Date(a)) is null) return Task.FromResult(Vide);
            f.Ajouter("c.DateDerniereModification >= @du AND c.DateDerniereModification < @auExclu", ("@du", du!.Value.Date), ("@auExclu", au!.Value.Date.AddDays(1)));
        }
        switch (recherche.Critere(CritereStatut)?.ToLowerInvariant())
        {
            case null or "tous": break;
            case "actif": f.Ajouter("c.Statut = 'A'"); break;
            case "en sommeil": f.Ajouter("c.Statut = 'S'"); break;
            default: return Task.FromResult(Vide);
        }
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) c.Id, c.Abrege, c.Civilite, c.Nom, c.Prenom, c.Statut, ad.LigneAdresse, ad.SuiteAdresse, ad.CodePostal, ad.Localite,
                   COUNT(*) OVER () AS Total
            FROM rec.Client AS c
            OUTER APPLY (SELECT TOP (1) a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite FROM rec.ClientAdresse AS a
                         WHERE a.IdClient = c.Id ORDER BY a.ParDefaut DESC, a.Id) AS ad
            WHERE c.Type = 'D' {f.EnSuite}
            ORDER BY c.Nom, c.Abrege, c.Id
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    internal static bool Oui(string? valeur) => valeur?.Trim().ToLowerInvariant() is "oui" or "1" or "true" or "vrai" or "x";

    /// <summary>« civilité nom prénom » sans les morceaux vides (Items.SubItems(1), :2097).</summary>
    internal static string Designation(string civilite, string nom, string prenom)
        => string.Join(" ", new[] { civilite, nom, prenom }.Where(x => x.Length > 0));

    internal static string Adresse(string ligne, string suite, string codePostal, string ville)
        => string.Join(" ", new[] { ligne, suite, codePostal, ville }.Where(x => x.Length > 0));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var (abrege, civilite, nom, prenom, statut) = (FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"),
            FormeLigne.Texte(r, "Prenom"), FormeLigne.Texte(r, "Statut"));
        var ligne = FormeLigne.Texte(r, "LigneAdresse");
        var adresse = Adresse(ligne, FormeLigne.Texte(r, "SuiteAdresse"), FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Localite"));
        var etat = ligne.Length == 0 ? "AFaire" : statut == "S" ? "EnCours" : "Validee";
        var affiche = Designation(civilite, nom, prenom);
        return new LigneLue(affiche.Length > 0 ? affiche : abrege,
            FormeLigne.Joindre($"abrégé {abrege}", adresse.Length > 0 ? adresse : "sans adresse", statut == "S" ? "en sommeil" : null), Groupe, etat, [])
        {
            Id = FormeLigne.Texte(r, "Id"),
            // Dans l'ordre des Colonnes du descripteur : civilité, nom, prénom, statut.
            Valeurs = [civilite, nom, prenom, statut],
        };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (CriteresConsultation.Entier(id) is not { } n) return null;
        // AfficherUtilisation (:3125-3210), lu AVANT la fiche (une connexion n'ouvre qu'un lecteur à la fois) : les factures, les encaissements,
        // les demandes tarifées non facturées et les clients d'expédition. ÉCART NOMMÉ : les lignes d'édition (INFO_DESTINATAIRE), les demandes
        // en cours (ULT) et les clients par défaut (EXPRIMER) que RIG v2 ajoute au libellé ne sont pas montrés.
        int[] usages;
        await using (var u = await LectureV2.LireAsync(baseGreffe, """
            SELECT (SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = @id),
                   (SELECT COUNT(*) FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = @id),
                   (SELECT COUNT(DISTINCT ARTUT_NUM_DEMANDE) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE IS NULL AND ARTUT_ID_CLIEN = @id),
                   (SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_ID_CLIENT_EXPEDITION = @id)
            """, ct, new SqlParameter("@id", n)))
            usages = await u.ReadAsync(ct) ? [u.GetInt32(0), u.GetInt32(1), u.GetInt32(2), u.GetInt32(3)] : [0, 0, 0, 0];
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT c.Abrege, c.Civilite, c.Nom, c.Prenom, c.Email, c.Siren, c.DateNaissance, c.Groupe, c.ReleveFacture,
                   ad.LigneAdresse, ad.SuiteAdresse, ad.CodePostal, ad.Localite
            FROM rec.Client AS c
            OUTER APPLY (SELECT TOP (1) a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite FROM rec.ClientAdresse AS a
                         WHERE a.IdClient = c.Id ORDER BY a.ParDefaut DESC, a.Id) AS ad
            WHERE c.Id = @id AND c.Type = 'D'
            """, ct, new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        static ChampFiche M(string libelle, string valeur) => new(libelle, valeur) { Modifiable = true };
        static ChampFiche L(string libelle, int valeur) => new(libelle, valeur.ToString(CultureInfo.InvariantCulture));
        var nom = Designation(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom"));
        var special = FormeLigne.Texte(r, "Groupe") == "DS" && r["ReleveFacture"] is true;
        return new FicheEcran(Procedure, id, nom.Length > 0 ? nom : FormeLigne.Texte(r, "Abrege"),
        [
            new(SectionAdresse, [M(ChampAdresse, FormeLigne.Texte(r, "LigneAdresse")), M(ChampComplement, FormeLigne.Texte(r, "SuiteAdresse")),
                                 M(ChampCodePostal, FormeLigne.Texte(r, "CodePostal")), M(ChampVille, FormeLigne.Texte(r, "Localite"))]),
            new(SectionIdentification, [M(ChampMail, FormeLigne.Texte(r, "Email")), M(ChampSiren, FormeLigne.Texte(r, "Siren")),
                                        M(ChampNaissance, FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateNaissance")))]),
            new(SectionParametrage, [M(ChampSpecial, FormeLigne.Case(special))]),
            new(SectionFusion, [M(ChampMaitre, ""), M(ChampMalgre, "")]),
            new(SectionUtilisation, [L("Factures", usages[0]), L("Encaissements", usages[1]), L("Demandes tarifées", usages[2]), L("Clients d'expédition", usages[3])]),
        ]);
    }
}

/// <summary>
/// « Provisionner un compte » (PROC_CLIPROVI) : FrmAddProviCliCmpte.frm (menus CLIPROVI, CLIPROVILR, CLIPROVIW, frmLeft.frm:578-583, :1029-1032).
/// RIG v2 n'a pas de liste : la fenêtre saisit un client, puis la provision. Les lignes sont donc les provisions DÉJÀ saisies, telles que
/// AjoutProvision (:234-405) les écrit : une demande FACT nommée « VENTILATION du Cmpt N° &lt;id client&gt; » (:322), reliée au client par EXPRIMER
/// (:334), et l'encaissement ventilé sur son affaire. La plus récente d'abord.
/// REGLE D'ETAT : la demande et son encaissement -> Validee « Provision enregistrée » (marches 0 et 1) ; la demande sans encaissement (la saisie
/// de l'encaissement annulée : RIG v2 garde la demande, :383-389) -> EnCours « Provision annulée » (marche 0). GROUPES : compte PC ou standard.
/// </summary>
internal sealed class LecteurProvisionsClients : IRechercheEcran
{
    public string Procedure => "PROC_CLIPROVI";

    /// <summary>Le nom de la demande (ObjDemande.Nom, :322), suivi de l'identifiant du client.</summary>
    internal const string PrefixeDemande = "VENTILATION du Cmpt N° ";
    internal const string CritereClient = "Client", CritereDu = "Du", CritereAu = "Au";
    internal const string GroupeStandard = "Comptes standard", GroupePc = "Comptes PC";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereClient, CritereDu, CritereAu];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("c.Abrege LIKE @texte OR c.Nom LIKE @texte OR e.ENCMT_NUMERO_TITRE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereClient) is { } client) f.Ajouter("c.Abrege LIKE @client", ("@client", FormeLigne.Contient(client)));
        if (recherche.Critere(CritereDu) is { } du)
        {
            if (CriteresConsultation.Date(du) is not { } d) return Task.FromResult(new LignesLues([], 0));
            f.Ajouter("d.DMND_DATE_CREATION >= @du", ("@du", d.Date));
        }
        if (recherche.Critere(CritereAu) is { } au)
        {
            if (CriteresConsultation.Date(au) is not { } a) return Task.FromResult(new LignesLues([], 0));
            f.Ajouter("d.DMND_DATE_CREATION < @auExclu", ("@auExclu", a.Date.AddDays(1)));
        }
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_DATE_CREATION, c.Abrege, c.NumeroCompte, c.EstComptePc,
                   e.ENCMT_MONTANT, e.ENCMT_MODE_PAIEMENT, e.ENCMT_NUMERO_TITRE, e.ENCMT_DATE_ENCAISSEMENT, COUNT(*) OVER () AS Total
            FROM v2.DEMANDE AS d
            INNER JOIN v2.EXPRIMER AS x ON x.X_EXPRM_ID_DMND = d.DMND_ID_DMND
            INNER JOIN rec.Client AS c ON c.Id = x.X_EXPRM_ID_CLIEN
            OUTER APPLY (SELECT TOP (1) en.ENCMT_MONTANT, en.ENCMT_MODE_PAIEMENT, en.ENCMT_NUMERO_TITRE, en.ENCMT_DATE_ENCAISSEMENT
                         FROM v2.VENTILATION AS v INNER JOIN v2.ENCAISSEMENT AS en ON en.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
                         WHERE v.VENTI_ID_AFFRE = d.DMND_ID_AFFRE AND v.VENTI_ID_CLIEN = c.Id ORDER BY v.VENTI_ID_VENTI) AS e
            WHERE d.DMND_CODE_PROSS = 'FACT' AND d.DMND_NOM LIKE @prefixe {f.EnSuite}
            ORDER BY d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@prefixe", PrefixeDemande + "%")));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var abrege = FormeLigne.Texte(r, "Abrege");
        var pc = r["EstComptePc"] is true;
        var montant = CriteresConsultation.Decimal(r, "ENCMT_MONTANT");
        var titre = FormeLigne.Texte(r, "ENCMT_NUMERO_TITRE");
        var compte = pc ? "compte PC" : $"compte {FormeLigne.Texte(r, "NumeroCompte")}";
        var precisions = montant is null
            ? FormeLigne.Joindre(compte, "saisie annulée", $"le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}")
            : FormeLigne.Joindre(compte, CriteresConsultation.Euros(montant), FormeLigne.Texte(r, "ENCMT_MODE_PAIEMENT") + (titre.Length > 0 ? $" n° {titre}" : ""),
                $"le {FormeLigne.Date(FormeLigne.DateDe(r, "ENCMT_DATE_ENCAISSEMENT"))}");
        return new LigneLue($"Provision de {abrege}", precisions, pc ? GroupePc : GroupeStandard, montant is null ? "EnCours" : "Validee",
            montant is null ? [0] : [0, 1]) { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }
}

/// <summary>
/// « Trop-perçus » (PROC_TROPPERCU) : frmGestTropPercus.frm (menu TROPPERCU, frmLeft.frm:754-757). La fenêtre s'ouvre vide (Form_Load
/// :2442-2456) ; « Charger » (CmdCharger_Click :789-834) :
///   - les affaires ciblées (CalculerAffairesRemb :859-869) : des numéros de facture (« 650 » devient 26-000650, m_AutoCreeNumFactu), sinon, hors
///     « Toute la base » (chkGlobal), les affaires VENTILÉES du « Du » au « Au » (hier par défaut, m_dtpInitialiser :2661-2678) et, avec
///     « Recherche étendue » (chkRechEtendue), celles FACTURÉES dans la période ;
///   - par affaire et client NON en compte (CLIEN_TYPE &lt;&gt; 'C') : la somme ventilée moins les factures TTC du client sur l'affaire, au moins égale
///     au rompu (txtRompu : EXPRESSO_REMBOURSEMENT, sinon GRPAR_ROMPU ; 0 ou vide -> 0,01, :2720-2734), UNION les affaires facturées sans
///     ventilation du client (dans la période, ou de ces numéros) dont MOINS le facturé atteint le rompu (:907-924) ;
///   - « Rompu maximum » (txtRompuMax) : le trop-perçu STRICTEMENT en dessous (:960-963) ;
///   - TraiterAffaire (:996-1119) : l'affaire terminée (VerifFinAffaire, ModGeneral.bas:2448-2487) et, si tous les services ne sont pas choisis,
///     d'un service choisi (m_VerifService :1121-1165, ADM, ENDETT, LEGAL, JUDIC, PROCOLL, RCS) ; le bénéficiaire, son adresse par défaut ;
///   - l'utilisateur (CboUtilisateur, « * TOUS * » par défaut) : l'auteur de la dernière facture de l'affaire, sinon son créateur (:1179-1202),
///     désigné par son login (soc.Compte.CompteWindows, IdV2).
/// Ordre : affaire, client. Id = « affaire:client ». REGLE D'ETAT : bénéficiaire nommé -> AFaire « À rembourser » ; sans nom -> EnCours
/// « Bénéficiaire à compléter » (l'avertissement « Nom client vide », :822-825). Une affaire remboursée sort de la liste.
/// </summary>
internal sealed class LecteurTropPercus : IRechercheEcran
{
    public string Procedure => "PROC_TROPPERCU";

    internal const string CritereDu = "Du", CritereAu = "Au", CritereGlobal = "Toute la base", CritereEtendue = "Recherche étendue",
                          CritereFactures = "Numéros de facture", CritereRompu = "Rompu", CritereRompuMax = "Rompu maximum", CritereServices = "Services",
                          CritereUtilisateur = "Utilisateur";
    internal const string Groupe = "Trop-perçus";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereDu, CritereAu, CritereGlobal, CritereEtendue, CritereFactures, CritereRompu, CritereRompuMax, CritereServices, CritereUtilisateur];

    /// <summary>Les critères de « Charger », lus et complétés comme la fenêtre.</summary>
    internal sealed record CriteresCharges(DateTime Du, DateTime Au, bool Global, bool Etendue, string[] Factures, decimal Rompu, decimal? RompuMax,
        List<string> Services, int? Utilisateur);

    /// <summary>Une affaire à rembourser (m_RemplirLigneLsv :1167-1264).</summary>
    internal sealed record AffaireTropPercu(int Affaire, int Client, DateTime? Creation, decimal Encaisse, decimal Facture, string Beneficiaire,
        string LigneAdresse, string SuiteAdresse, string CodePostal, string Ville, string Factures, decimal SoldeClient, string Utilisateur)
    {
        public decimal ARembourser => Encaisse - Facture;
        public string Id => $"{Affaire.ToString(CultureInfo.InvariantCulture)}:{Client.ToString(CultureInfo.InvariantCulture)}";
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (await LireCriteresAsync(baseGreffe, null, recherche.Critere, aujourdhui, ct) is not { } c) return new LignesLues([], 0);
        var lues = await AffairesAsync(baseGreffe, null, c, null, ct);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            var t = recherche.Texte.Trim();
            lues = [.. lues.Where(a => a.Beneficiaire.Contains(t, StringComparison.OrdinalIgnoreCase) || a.Factures.Contains(t, StringComparison.OrdinalIgnoreCase)
                                       || a.Affaire.ToString(CultureInfo.InvariantCulture) == t)];
        }
        return new LignesLues([.. lues.Take(plafond).Select(Ligne)], lues.Count);
    }

    /// <summary>Les critères saisis, ou null si l'un ne se lit pas (rien ne se charge, comme les contrôles de saisie de la fenêtre).</summary>
    internal static async Task<CriteresCharges?> LireCriteresAsync(SqlConnection cnx, SqlTransaction? tx, Func<string, string?> critere, DateTime aujourdhui,
        CancellationToken ct)
    {
        var hier = aujourdhui.Date.AddDays(-1);
        DateTime du = hier, au = hier;
        if (critere(CritereDu) is { } d) { if (CriteresConsultation.Date(d) is { } x) du = x.Date; else return null; }
        if (critere(CritereAu) is { } a) { if (CriteresConsultation.Date(a) is { } x) au = x.Date; else return null; }
        var numeros = critere(CritereFactures) is { } n
            ? CompletionNumeroFacture.Completer(n.Trim(), aujourdhui.Year).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];
        decimal rompu;
        if (critere(CritereRompu) is { } r) { if (CriteresConsultation.Montant(r) is { } m) rompu = m; else return null; }
        else rompu = await LecteurLettresChequesGroupees.RompuAsync(cnx, tx, ct) ?? 0m;
        if (rompu == 0m) rompu = 0.01m;   // txtRompu_Validate (:2729-2733)
        decimal? max = null;
        if (critere(CritereRompuMax) is { } rm) { if (CriteresConsultation.Montant(rm) is { } m) max = m; else return null; }
        var services = LecteurLettresChequesGroupees.ServicesChoisis(critere(CritereServices));
        if (services is null || services.Count == 0) return null;   // « Aucun service n'est sélectionné ! » (:792-797)
        int? utilisateur = null;
        if (critere(CritereUtilisateur) is { } login && login != "* TOUS *")
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @login AND IdV2 IS NOT NULL", cnx, tx);
            cmd.Parameters.AddWithValue("@login", login);
            var id = await cmd.ExecuteScalarAsync(ct);
            if (id is null or DBNull) return null;
            utilisateur = Convert.ToInt32(id, CultureInfo.InvariantCulture);
        }
        return new CriteresCharges(du, au, LecteurClientsDivers.Oui(critere(CritereGlobal)), LecteurClientsDivers.Oui(critere(CritereEtendue)), numeros,
            rompu, max, services, utilisateur);
    }

    /// <summary>
    /// Les affaires à rembourser (CalculerAffairesRemb puis TraiterAffaire). <paramref name="cochees"/> non null : ces affaires seules (l'écrivain
    /// relit les lignes cochées dans sa transaction <paramref name="tx"/>), sans période.
    /// </summary>
    internal static async Task<List<AffaireTropPercu>> AffairesAsync(SqlConnection cnx, SqlTransaction? tx, CriteresCharges c, IReadOnlyCollection<int>? cochees,
        CancellationToken ct)
    {
        var parametres = new List<SqlParameter> { new("@rompu", c.Rompu), new("@du", c.Du), new("@auExclu", c.Au.AddDays(1)) };
        string? cible;
        if (cochees is not null)
            cible = cochees.Count == 0 ? "SELECT 0" : $"SELECT {string.Join(" UNION SELECT ", cochees.Select(a => a.ToString(CultureInfo.InvariantCulture)))}";
        else if (c.Factures.Length > 0)
            cible = "SELECT d.DMND_ID_AFFRE FROM v2.DEMANDE AS d INNER JOIN v2.FACTURE AS fa ON fa.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE " +
                    $"WHERE fa.FACTU_NUMERO_FACTURE IN ({Marques(c.Factures, "@nf", parametres)})";
        else if (!c.Global)
            cible = "SELECT vp.VENTI_ID_AFFRE FROM v2.VENTILATION AS vp WHERE vp.VENTI_DATE_VENTILATION >= @du AND vp.VENTI_DATE_VENTILATION < @auExclu"
                  + (c.Etendue ? " UNION SELECT dp.DMND_ID_AFFRE FROM v2.DEMANDE AS dp INNER JOIN v2.FACTURE AS fp ON fp.FACTU_NUM_DEMANDE = dp.DMND_NUM_DEMANDE " +
                                 "WHERE fp.FACTU_DATE_CREATION >= @du AND fp.FACTU_DATE_CREATION < @auExclu" : "");
        else cible = null;
        // La seconde branche (:907-924) : les affaires facturées sans ventilation du client -- facturées dans la période, ou portant ces numéros
        // (« Toute la base » ne l'élargit pas : RIG v2 y garde la période).
        var facturees = cochees is not null || c.Factures.Length > 0 ? cible!
            : "SELECT dq.DMND_ID_AFFRE FROM v2.DEMANDE AS dq INNER JOIN v2.FACTURE AS fq ON fq.FACTU_NUM_DEMANDE = dq.DMND_NUM_DEMANDE " +
              "WHERE fq.FACTU_DATE_CREATION >= @du AND fq.FACTU_DATE_CREATION < @auExclu";
        var articles = await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.ARTICLE_UTILISE", ct);
        var finAffaire = articles
            ? "NOT EXISTS (SELECT 1 FROM v2.DEMANDE AS dd LEFT JOIN v2.ARTICLE_UTILISE AS au2 ON au2.ARTUT_ID_AFFRE = dd.DMND_ID_AFFRE " +
              "WHERE dd.DMND_ID_AFFRE = s.Affaire AND (ISNULL(dd.DMND_ETAT_DEMANDE, '') NOT IN ('V', 'T', 'R', 'O', 'X') " +
              "OR (au2.ARTUT_NUMERO_FACTURE IS NULL AND au2.ARTUT_ID_CLIEN = s.Client)))"
            : "NOT EXISTS (SELECT 1 FROM v2.DEMANDE AS dd WHERE dd.DMND_ID_AFFRE = s.Affaire AND ISNULL(dd.DMND_ETAT_DEMANDE, '') NOT IN ('V', 'T', 'R', 'O', 'X'))";
        var service = "";
        if (c.Services.Count < LecteurLettresChequesGroupees.Services.Length && await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.CATEGORIE", ct))
            service = " AND EXISTS (SELECT 1 FROM v2.DEMANDE AS ds INNER JOIN v2.CATEGORIE AS ca ON ca.CTGR_REFERENCE = ds.DMND_CODE_PROSS " +
                      "INNER JOIN v2.CATEGORIE AS cb ON ca.CTGR_ID_CTGR_DOMAINE = cb.CTGR_ID_CTGR WHERE ds.DMND_ID_AFFRE = s.Affaire " +
                      $"AND cb.CTGR_REFERENCE IN ({string.Join(", ", c.Services.Select(x => "'" + x + "'"))}))";
        var maximum = "";
        if (c.RompuMax is { } max) { maximum = " AND s.Encaisse - s.Facture < @max"; parametres.Add(new SqlParameter("@max", max)); }
        var utilisateur = "";
        if (c.Utilisateur is { } u) { utilisateur = " AND ISNULL(dern.Utlst, a2.AFFRE_ID_UTLST_CREATION) = @utlst"; parametres.Add(new SqlParameter("@utlst", u)); }
        var sql = $"""
            WITH s AS (
                SELECT v.VENTI_ID_AFFRE AS Affaire, v.VENTI_ID_CLIEN AS Client, a.AFFRE_DATE_CREATION AS Creation, SUM(v.VENTI_MONTANT) AS Encaisse,
                       MAX(ISNULL(ft.SommeFact, 0)) AS Facture
                FROM v2.VENTILATION AS v
                INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
                INNER JOIN v2.AFFAIRE AS a ON a.AFFRE_ID_AFFRE = v.VENTI_ID_AFFRE
                LEFT JOIN (SELECT d.DMND_ID_AFFRE, fa.FACTU_ID_CLIEN, SUM(fa.FACTU_MONTANT_TTC) AS SommeFact FROM v2.FACTURE AS fa
                           INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = fa.FACTU_NUM_DEMANDE GROUP BY d.DMND_ID_AFFRE, fa.FACTU_ID_CLIEN) AS ft
                       ON ft.DMND_ID_AFFRE = v.VENTI_ID_AFFRE AND ft.FACTU_ID_CLIEN = v.VENTI_ID_CLIEN
                WHERE c.Type <> 'C' {(cible is null ? "" : $"AND v.VENTI_ID_AFFRE IN ({cible})")}
                GROUP BY v.VENTI_ID_AFFRE, v.VENTI_ID_CLIEN, a.AFFRE_DATE_CREATION
                HAVING SUM(v.VENTI_MONTANT) - MAX(ISNULL(ft.SommeFact, 0)) >= @rompu
                UNION
                SELECT d.DMND_ID_AFFRE, fa.FACTU_ID_CLIEN, a.AFFRE_DATE_CREATION, 0, ISNULL(SUM(fa.FACTU_MONTANT_TTC), 0)
                FROM v2.DEMANDE AS d INNER JOIN v2.FACTURE AS fa ON fa.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE
                INNER JOIN v2.AFFAIRE AS a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE
                INNER JOIN rec.Client AS c ON c.Id = fa.FACTU_ID_CLIEN
                WHERE NOT EXISTS (SELECT 1 FROM v2.VENTILATION AS vx WHERE vx.VENTI_ID_AFFRE = d.DMND_ID_AFFRE AND vx.VENTI_ID_CLIEN = c.Id)
                      AND d.DMND_ID_AFFRE IN ({facturees}) AND c.Type <> 'C'
                GROUP BY d.DMND_ID_AFFRE, fa.FACTU_ID_CLIEN, a.AFFRE_DATE_CREATION
                HAVING ISNULL(SUM(fa.FACTU_MONTANT_TTC), 0) * -1 >= @rompu)
            SELECT s.Affaire, s.Client, s.Creation, s.Encaisse, s.Facture,
                   LTRIM(RTRIM(CONCAT(CASE WHEN LTRIM(RTRIM(ISNULL(c.Civilite, ''))) IN ('', 'PM') THEN '' ELSE c.Civilite + ' ' END, c.Nom, ' ', c.Prenom))) AS Beneficiaire,
                   ISNULL(ad.LigneAdresse, '') AS LigneAdresse, ISNULL(ad.SuiteAdresse, '') AS SuiteAdresse, ISNULL(ad.CodePostal, '') AS CodePostal,
                   ISNULL(ad.Localite, '') AS Ville,
                   ISNULL(STUFF((SELECT '; ' + f.FACTU_NUMERO_FACTURE FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                                 WHERE d.DMND_ID_AFFRE = s.Affaire AND f.FACTU_ID_CLIEN = s.Client ORDER BY f.FACTU_NUMERO_FACTURE FOR XML PATH('')), 1, 2, ''), '') AS Factures,
                   ISNULL((SELECT SUM(VENTI_MONTANT) FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = s.Client), 0)
                     - ISNULL((SELECT SUM(FACTU_MONTANT_TTC) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = s.Client), 0) AS SoldeClient,
                   ISNULL((SELECT TOP (1) sc.CompteWindows FROM soc.Compte AS sc WHERE sc.IdV2 = ISNULL(dern.Utlst, a2.AFFRE_ID_UTLST_CREATION)), '') AS Utilisateur
            FROM s
            INNER JOIN rec.Client AS c ON c.Id = s.Client
            INNER JOIN v2.AFFAIRE AS a2 ON a2.AFFRE_ID_AFFRE = s.Affaire
            OUTER APPLY (SELECT TOP (1) ca.LigneAdresse, ca.SuiteAdresse, ca.CodePostal, ca.Localite FROM rec.ClientAdresse AS ca
                         WHERE ca.IdClient = c.Id AND ca.ParDefaut = 1 ORDER BY ca.Id) AS ad
            OUTER APPLY (SELECT TOP (1) f.FACTU_ID_UTLST AS Utlst FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                         WHERE d.DMND_ID_AFFRE = s.Affaire ORDER BY f.FACTU_DATE_CREATION DESC) AS dern
            WHERE {finAffaire}{service}{maximum}{utilisateur}
            ORDER BY s.Affaire, s.Client
            """;
        await using var cmd = new SqlCommand(sql, cnx, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddRange([.. parametres]);
        var lues = new List<AffaireTropPercu>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lues.Add(new AffaireTropPercu(r.GetInt32(0), r.GetInt32(1), FormeLigne.DateDe(r, "Creation"), CriteresConsultation.Decimal(r, "Encaisse") ?? 0m,
                CriteresConsultation.Decimal(r, "Facture") ?? 0m, FormeLigne.Texte(r, "Beneficiaire"), FormeLigne.Texte(r, "LigneAdresse"),
                FormeLigne.Texte(r, "SuiteAdresse"), FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Ville"), FormeLigne.Texte(r, "Factures"),
                CriteresConsultation.Decimal(r, "SoldeClient") ?? 0m, FormeLigne.Texte(r, "Utilisateur")));
        return lues;
    }

    private static string Marques(string[] valeurs, string prefixe, List<SqlParameter> parametres)
    {
        var marques = new List<string>();
        for (var i = 0; i < valeurs.Length; i++)
        {
            var m = prefixe + i.ToString(CultureInfo.InvariantCulture);
            parametres.Add(new SqlParameter(m, valeurs[i]));
            marques.Add(m);
        }
        return string.Join(", ", marques);
    }

    private static LigneLue Ligne(AffaireTropPercu a)
    {
        var precisions = FormeLigne.Joindre(a.Creation is { } c ? $"du {FormeLigne.Date(c)}" : null, $"encaissé {CriteresConsultation.Euros(a.Encaisse)}",
            $"facturé {CriteresConsultation.Euros(a.Facture)}", $"à rembourser {CriteresConsultation.Euros(a.ARembourser)}",
            a.Beneficiaire.Length > 0 ? a.Beneficiaire : "sans nom", a.Factures.Length > 0 ? $"factures {a.Factures}" : null,
            $"solde du client {CriteresConsultation.Euros(a.SoldeClient)}", a.Utilisateur.Length > 0 ? a.Utilisateur : null);
        return new LigneLue($"Affaire {a.Affaire.ToString(CultureInfo.InvariantCulture)}", precisions, Groupe, a.Beneficiaire.Length > 0 ? "AFaire" : "EnCours", [])
        {
            Id = a.Id,
        };
    }
}

/// <summary>
/// « Comptes des mandataires » (PROC_CPTEMANDATAIRE) : frmCpteMandataires.frm (menu CPTEMANDATAIRE, frmLeft.frm:806-809). La fenêtre s'ouvre vide
/// (Form_Load :1071-1086) ; « Charger » (m_RemplirLsv :1088-1225) : les payeurs PRINCIPAUX (PYEUR_IS_PRINCIPAL = 1), par abrégé, et pour
/// chacun, jusqu'à l'arrêté (DtpFin : le dernier jour du mois précédent) et sur les clients COMPTE PC non en sommeil reliés à une procédure
/// collective (ce qui écarte les préventions), avec le filtre de clôture (cboFiltreCloture : « Que les PC clôturées » / « Que les PC ouvertes ») :
/// le nombre de comptes PC (:1131-1137), le facturé, la TVA et les débours (BODACC + INPI + autre) de leurs factures à ce payeur (:1140-1158),
/// l'encaissé de leurs ventilations à ce payeur (:1164-1172), le solde (encaissé - facturé), les émoluments HT (facturé - TVA - débours).
/// REGLE D'ETAT : solde négatif -> AFaire « Débiteur » ; nul -> EnCours « Soldé » ; positif -> Validee « Créditeur ». Id = PYEUR_ID_PYEUR.
/// Les jointures à PROCEDURE_COLLECTIVE sont celles de RIG v2 (un client relié à deux PC compte deux fois ses montants, comme dans la V2).
/// </summary>
internal sealed class LecteurComptesMandataires : IRechercheEcran
{
    public string Procedure => "PROC_CPTEMANDATAIRE";

    internal const string CritereArrete = "Arrêté au", CritereCloture = "Clôture des PC", Groupe = "Tiers payeurs";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereArrete, CritereCloture];

    /// <summary>Un payeur et ses comptes (les colonnes de lsvPayeur).</summary>
    internal sealed record Mandataire(int Id, string Abrege, string Libelle, int ComptesPc, decimal Facture, decimal Tva, decimal Debours, decimal Encaisse)
    {
        public decimal Solde => Encaisse - Facture;
        public decimal EmolumentsHt => Facture - Tva - Debours;
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (LireCriteres(recherche.Critere, aujourdhui) is not { } c) return new LignesLues([], 0);
        var lus = await MandatairesAsync(baseGreffe, null, c.Arrete, c.Cloture, null, ct);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            var t = recherche.Texte.Trim();
            lus = [.. lus.Where(m => m.Abrege.Contains(t, StringComparison.OrdinalIgnoreCase) || m.Libelle.Contains(t, StringComparison.OrdinalIgnoreCase))];
        }
        return new LignesLues([.. lus.Take(plafond).Select(Ligne)], lus.Count);
    }

    /// <summary>L'arrêté (dernier jour du mois précédent par défaut) et la clôture (« clôturées », « ouvertes », vide = toutes) ; null : illisible.</summary>
    internal static (DateTime Arrete, string? Cloture)? LireCriteres(Func<string, string?> critere, DateTime aujourdhui)
    {
        var arrete = new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddDays(-1);
        if (critere(CritereArrete) is { } a) { if (CriteresConsultation.Date(a) is { } d) arrete = d.Date; else return null; }
        var cloture = critere(CritereCloture)?.Trim().ToLowerInvariant() switch
        {
            null or "" or "- aucun filtrage -" => "",
            "clôturées" or "cloturees" or "que les pc clôturées" => "clôturées",
            "ouvertes" or "que les pc ouvertes" => "ouvertes",
            _ => null,
        };
        return cloture is null ? null : (arrete, cloture.Length == 0 ? null : cloture);
    }

    /// <summary>Le filtre de clôture sur la procédure <paramref name="alias"/> (strCritereMetier :1100-1106).</summary>
    internal static string FiltreCloture(string? cloture, string alias)
        => cloture switch { "clôturées" => $" AND {alias}.PRCLL_DATE_CLOTURE IS NOT NULL", "ouvertes" => $" AND {alias}.PRCLL_DATE_CLOTURE IS NULL", _ => "" };

    internal static async Task<List<Mandataire>> MandatairesAsync(SqlConnection cnx, SqlTransaction? tx, DateTime arrete, string? cloture,
        IReadOnlyCollection<int>? ids, CancellationToken ct)
    {
        var filtre = FiltreCloture(cloture, "pc");
        var cibles = ids is null ? "" : ids.Count == 0 ? " AND 1 = 0" : $" AND p.PYEUR_ID_PYEUR IN ({string.Join(", ", ids)})";
        var sql = $"""
            SELECT p.PYEUR_ID_PYEUR, ISNULL(p.PYEUR_ABREGE, '') AS Abrege, ISNULL(p.PYEUR_LIBELLE, '') AS Libelle,
                   (SELECT COUNT(DISTINCT c.Id) FROM rec.Client AS c INNER JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_CLIEN = c.Id
                    WHERE c.EstComptePc = 1 AND c.Statut <> 'S'{filtre}
                      AND (EXISTS (SELECT 1 FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = c.Id AND f.FACTU_ID_PYEUR = p.PYEUR_ID_PYEUR AND f.FACTU_DATE_CREATION < @finExclu)
                           OR EXISTS (SELECT 1 FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = c.Id AND v.VENTI_ID_PYEUR = p.PYEUR_ID_PYEUR AND v.VENTI_DATE_VENTILATION < @finExclu))) AS ComptesPc,
                   (SELECT ISNULL(SUM(f.FACTU_MONTANT_TTC), 0) FROM v2.FACTURE AS f INNER JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN
                    INNER JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_CLIEN = c.Id
                    WHERE f.FACTU_ID_PYEUR = p.PYEUR_ID_PYEUR AND c.Statut <> 'S' AND c.EstComptePc = 1 AND f.FACTU_DATE_CREATION < @finExclu{filtre}) AS Facture,
                   (SELECT ISNULL(SUM(f.FACTU_MONTANT_TVA), 0) FROM v2.FACTURE AS f INNER JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN
                    INNER JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_CLIEN = c.Id
                    WHERE f.FACTU_ID_PYEUR = p.PYEUR_ID_PYEUR AND c.Statut <> 'S' AND c.EstComptePc = 1 AND f.FACTU_DATE_CREATION < @finExclu{filtre}) AS Tva,
                   (SELECT ISNULL(SUM(au.ARTUT_MONTANT_BODACC + au.ARTUT_MONTANT_INPI + au.ARTUT_MONTANT_AUTRE), 0) FROM v2.ARTICLE_UTILISE AS au
                    INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE INNER JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN
                    INNER JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_CLIEN = c.Id
                    WHERE f.FACTU_ID_PYEUR = p.PYEUR_ID_PYEUR AND c.Statut <> 'S' AND c.EstComptePc = 1 AND f.FACTU_DATE_CREATION < @finExclu{filtre}) AS Debours,
                   (SELECT ISNULL(SUM(v.VENTI_MONTANT), 0) FROM v2.VENTILATION AS v INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
                    INNER JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_CLIEN = c.Id
                    WHERE v.VENTI_ID_PYEUR = p.PYEUR_ID_PYEUR AND c.Statut <> 'S' AND c.EstComptePc = 1 AND v.VENTI_DATE_VENTILATION < @finExclu{filtre}) AS Encaisse
            FROM v2.PAYEUR AS p
            WHERE p.PYEUR_IS_PRINCIPAL = 1{cibles}
            ORDER BY p.PYEUR_ABREGE, p.PYEUR_ID_PYEUR
            """;
        await using var cmd = new SqlCommand(sql, cnx, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@finExclu", arrete.Date.AddDays(1));
        var lus = new List<Mandataire>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lus.Add(new Mandataire(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Libelle"),
                Convert.ToInt32(r["ComptesPc"], CultureInfo.InvariantCulture), CriteresConsultation.Decimal(r, "Facture") ?? 0m,
                CriteresConsultation.Decimal(r, "Tva") ?? 0m, CriteresConsultation.Decimal(r, "Debours") ?? 0m, CriteresConsultation.Decimal(r, "Encaisse") ?? 0m));
        return lus;
    }

    private static LigneLue Ligne(Mandataire m)
    {
        var precisions = FormeLigne.Joindre(m.Libelle, $"{m.ComptesPc} compte{(m.ComptesPc > 1 ? "s" : "")} PC", $"facturé {CriteresConsultation.Euros(m.Facture)}",
            $"encaissé {CriteresConsultation.Euros(m.Encaisse)}", $"solde {CriteresConsultation.Euros(m.Solde)}",
            $"émoluments HT {CriteresConsultation.Euros(m.EmolumentsHt)}", $"débours {CriteresConsultation.Euros(m.Debours)}");
        return new LigneLue(m.Abrege, precisions, Groupe, m.Solde < 0 ? "AFaire" : m.Solde == 0 ? "EnCours" : "Validee", [])
        {
            Id = m.Id.ToString(CultureInfo.InvariantCulture),
        };
    }
}

/// <summary>
/// « Centralisation des avocats » (PROC_CENTRAVOC) : FrmCentralisationCOmpteAvocat.frm (menu CENTRAVOC, frmLeft.frm:948-951).
/// LE PARAMÉTRAGE (Form_Activate :905-993) : GRPAR_CENTRALISATION et le compte central GRPAR_CENTRALISATION_COMPTE (soc.ParametreGreffe), son client
/// (CLIEN_NUMERO_COMPTE) ; la période proposée : la date du dernier solde validé du compte central (le 1er du mois qui suit le mois validé), sinon
/// aujourd'hui ; les avocats : les clients du groupe AV hors compte central, par abrégé (« * TOUS * » en tête).
/// LES LIGNES (la requête de cmdImprimer_Click :402-414, et les encaissements de m_Remplir_Crystal :531-552) : les factures du mois des clients du
/// groupe AV (une ligne par facture : ses articles additionnés), et les encaissements du mois des avocats (hors compte central). Le critère
/// « Avocat » (son abrégé) réduit les deux. Ordre : abrégé, facture, puis date.
/// REGLE D'ETAT : un encaissement -> AFaire « Encaissement » ; une facture d'un mois validé (un CLIENT_SOLDE du compte central au 1er du mois
/// suivant, PeriodeValidée :1004-1017) -> Validee « Période validée » ; sinon EnCours « Période ouverte ».
/// </summary>
internal sealed class LecteurCentralisationAvocats : IRechercheEcran
{
    public string Procedure => "PROC_CENTRAVOC";

    internal const string CriterePeriode = "Période", CritereAvocat = "Avocat", Groupe = "Avocats";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePeriode, CritereAvocat];

    /// <summary>Le paramétrage de la centralisation : actif, le compte central, l'id de son client (null s'il est introuvable), son dernier solde.</summary>
    internal sealed record Parametrage(bool Active, string Compte, int? IdClient, DateTime? DernierSolde);

    internal static async Task<Parametrage> ParametrageAsync(SqlConnection cnx, SqlTransaction? tx, CancellationToken ct)
    {
        string active = "", compte = "";
        await using (var cmd = new SqlCommand("""
            SELECT (SELECT TOP (1) CONVERT(varchar(50), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_CENTRALISATION'),
                   (SELECT TOP (1) CONVERT(varchar(50), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_CENTRALISATION_COMPTE')
            """, cnx, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct)) { active = r.IsDBNull(0) ? "" : r.GetString(0).Trim(); compte = r.IsDBNull(1) ? "" : r.GetString(1).Trim(); }
        int? id = null;
        DateTime? dernier = null;
        if (compte.Length > 0)
        {
            await using var c2 = new SqlCommand("""
                SELECT TOP (1) c.Id, (SELECT TOP (1) s.CLISO_DATE_SOLDE FROM v2.CLIENT_SOLDE AS s WHERE s.CLISO_ID_CLIEN = c.Id ORDER BY s.CLISO_DATE_SOLDE DESC)
                FROM rec.Client AS c WHERE c.NumeroCompte = @compte ORDER BY c.Id
                """, cnx, tx);
            c2.Parameters.AddWithValue("@compte", compte);
            await using var r = await c2.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { id = r.GetInt32(0); dernier = r.IsDBNull(1) ? null : r.GetDateTime(1); }
        }
        return new Parametrage(active is "1" or "True" or "true", compte, id, dernier);
    }

    /// <summary>Le 1er du mois saisi (« mm/aaaa » ou une date) ; vide : le mois du dernier solde validé (DtpPeriode = CLISO_DATE_SOLDE, :942-946),
    /// sinon ce mois-ci. Null : illisible.</summary>
    internal static DateTime? Mois(string? saisie, Parametrage p, DateTime aujourdhui)
    {
        if (string.IsNullOrWhiteSpace(saisie))
        {
            var d = p.DernierSolde ?? aujourdhui;
            return new DateTime(d.Year, d.Month, 1);
        }
        var t = saisie.Trim();
        if (DateTime.TryParseExact(t, new[] { "MM/yyyy", "M/yyyy", "MM-yyyy", "yyyy-MM" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var m))
            return new DateTime(m.Year, m.Month, 1);
        return CriteresConsultation.Date(t) is { } x ? new DateTime(x.Year, x.Month, 1) : null;
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var p = await ParametrageAsync(baseGreffe, null, ct);
        if (Mois(recherche.Critere(CriterePeriode), p, aujourdhui) is not { } mois) return new LignesLues([], 0);
        var lignes = await MouvementsAsync(baseGreffe, null, p, mois, mois.AddMonths(1), recherche.Critere(CritereAvocat), ct);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            var t = recherche.Texte.Trim();
            lignes = [.. lignes.Where(l => l.Abrege.Contains(t, StringComparison.OrdinalIgnoreCase) || l.Numero.Contains(t, StringComparison.OrdinalIgnoreCase)
                                           || l.Nom.Contains(t, StringComparison.OrdinalIgnoreCase))];
        }
        var valide = p.IdClient is { } central && await PeriodeValideeAsync(baseGreffe, null, central, mois.AddMonths(1), ct);
        return new LignesLues([.. lignes.Take(plafond).Select(l => Ligne(l, valide))], lignes.Count);
    }

    /// <summary>PeriodeValidée (:1004-1017) : un solde du compte central daté du 1er de <paramref name="premier"/>.</summary>
    internal static async Task<bool> PeriodeValideeAsync(SqlConnection cnx, SqlTransaction? tx, int central, DateTime premier, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM v2.CLIENT_SOLDE WHERE CLISO_ID_CLIEN = @c AND CLISO_DATE_SOLDE = @d", cnx, tx);
        cmd.Parameters.AddWithValue("@c", central);
        cmd.Parameters.AddWithValue("@d", premier.Date);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>Un mouvement : une facture (ses articles additionnés) ou un encaissement d'avocat.</summary>
    internal sealed record Mouvement(bool Encaissement, DateTime? Date, string Abrege, string Nom, string Compte, string Numero, string Libelle,
        decimal FraisGreffe, decimal Tva, decimal Inpi, decimal Bodacc, decimal Debours, decimal Ttc, decimal Credit);

    internal static async Task<List<Mouvement>> MouvementsAsync(SqlConnection cnx, SqlTransaction? tx, Parametrage p, DateTime du, DateTime auExclu,
        string? avocat, CancellationToken ct)
    {
        var filtre = string.IsNullOrWhiteSpace(avocat) || avocat.Trim() == "* TOUS *" ? "" : " AND c.Abrege = @avocat";
        await using var cmd = new SqlCommand($"""
            SELECT 0 AS Enc, f.FACTU_DATE_CREATION AS DateMvt, c.Abrege, LTRIM(RTRIM(CONCAT(c.Civilite, ' ', c.Prenom, ' ', c.Nom))) AS Nom, c.NumeroCompte,
                   f.FACTU_NUMERO_FACTURE AS Numero,
                   ISNULL(STUFF((SELECT ' / ' + ISNULL(a2.ARTUT_LIBELLE, '') FROM v2.ARTICLE_UTILISE AS a2 WHERE a2.ARTUT_NUMERO_FACTURE = f.FACTU_NUMERO_FACTURE
                                 AND a2.ARTUT_ID_CLIEN = c.Id ORDER BY a2.ARTUT_ID_ARTUT FOR XML PATH('')), 1, 3, ''), '') AS Libelle,
                   SUM(ISNULL(au.ARTUT_PRIX_UHT, 0) * ISNULL(au.ARTUT_QUANTITE, 0)) AS FraisGreffe, MAX(ISNULL(f.FACTU_MONTANT_TVA, 0)) AS Tva,
                   SUM(ISNULL(au.ARTUT_MONTANT_INPI, 0)) AS Inpi, SUM(ISNULL(au.ARTUT_MONTANT_BODACC, 0)) AS Bodacc, SUM(ISNULL(au.ARTUT_MONTANT_AUTRE, 0)) AS Debours,
                   MAX(ISNULL(f.FACTU_MONTANT_TTC, 0)) AS Ttc, 0 AS Credit
            FROM v2.ARTICLE_UTILISE AS au INNER JOIN rec.Client AS c ON c.Id = au.ARTUT_ID_CLIEN
            INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE
            WHERE c.Groupe = 'AV' AND f.FACTU_DATE_CREATION >= @du AND f.FACTU_DATE_CREATION < @auExclu{filtre}
            GROUP BY f.FACTU_DATE_CREATION, c.Abrege, c.Civilite, c.Prenom, c.Nom, c.NumeroCompte, f.FACTU_NUMERO_FACTURE, c.Id
            UNION ALL
            SELECT 1, v.VENTI_DATE_VENTILATION, c.Abrege, LTRIM(RTRIM(CONCAT(c.Civilite, ' ', c.Prenom, ' ', c.Nom))), c.NumeroCompte, '',
                   'Encaissement ' + ISNULL(e.ENCMT_MODE_PAIEMENT, '') + CASE WHEN ISNULL(e.ENCMT_NUMERO_TITRE, '') <> '' THEN ' n°' + e.ENCMT_NUMERO_TITRE ELSE '' END,
                   0, 0, 0, 0, 0, 0, v.VENTI_MONTANT
            FROM v2.VENTILATION AS v INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
            WHERE c.Groupe = 'AV' AND c.NumeroCompte <> @central AND v.VENTI_DATE_VENTILATION >= @du AND v.VENTI_DATE_VENTILATION < @auExclu{filtre}
            ORDER BY 3, 6, 2
            """, cnx, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@du", du.Date);
        cmd.Parameters.AddWithValue("@auExclu", auExclu.Date);
        cmd.Parameters.AddWithValue("@central", p.Compte);
        if (filtre.Length > 0) cmd.Parameters.AddWithValue("@avocat", avocat!.Trim());
        var lus = new List<Mouvement>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lus.Add(new Mouvement(Convert.ToInt32(r["Enc"], CultureInfo.InvariantCulture) == 1, FormeLigne.DateDe(r, "DateMvt"), FormeLigne.Texte(r, "Abrege"),
                FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "NumeroCompte"), FormeLigne.Texte(r, "Numero"), FormeLigne.Texte(r, "Libelle"),
                CriteresConsultation.Decimal(r, "FraisGreffe") ?? 0m, CriteresConsultation.Decimal(r, "Tva") ?? 0m, CriteresConsultation.Decimal(r, "Inpi") ?? 0m,
                CriteresConsultation.Decimal(r, "Bodacc") ?? 0m, CriteresConsultation.Decimal(r, "Debours") ?? 0m, CriteresConsultation.Decimal(r, "Ttc") ?? 0m,
                CriteresConsultation.Decimal(r, "Credit") ?? 0m));
        return lus;
    }

    private static LigneLue Ligne(Mouvement m, bool valide)
    {
        static string D(decimal x) => x.ToString("0.00", CultureInfo.InvariantCulture);
        var date = FormeLigne.Date(m.Date);
        var nom = m.Encaissement ? $"Encaissement de {m.Abrege}" : $"Facture {m.Numero}";
        var precisions = FormeLigne.Joindre($"le {date}", m.Abrege, m.Nom,
            m.Encaissement ? $"{m.Libelle} · {CriteresConsultation.Euros(m.Credit)}" : $"{CriteresConsultation.Euros(m.Ttc)} TTC");
        return new LigneLue(nom, precisions, Groupe, m.Encaissement ? "AFaire" : valide ? "Validee" : "EnCours", [])
        {
            Id = m.Encaissement ? null : m.Numero,
            // Dans l'ordre des Colonnes du descripteur : date, avocat, facture, libellé, frais de greffe, TVA, débours, total TTC.
            Valeurs = [date, m.Abrege, m.Numero, m.Libelle, D(m.FraisGreffe), D(m.Tva), D(m.Inpi + m.Bodacc + m.Debours), D(m.Encaissement ? m.Credit : m.Ttc)],
        };
    }
}

/// <summary>
/// « Statistiques des clients divers » (PROC_CLIDIVSTATS) : les onglets « Stats globales » et « Stats de création » de frmGestClienDivers.frm
/// (SSTab1, onglets 1 et 2), et la liste de l'onglet « Gestion détaillée » pour son « Export excel » (cmdExporter_Click :1504-1578). Lot 45 du
/// plan-0b5d53ce (11/12/2026), à la demande du contrôle final : l'onglet « Statistiques » et les exports étaient nommés sans être faits.
/// RIEN N'EST LU AVANT « RECHERCHER » (cmdRechStats et CmdCharger ne partent qu'au clic). Le critère « Liste » choisit l'option de RIG v2 :
///   - « Clients divers » (vide : celle-ci) : la recherche de l'onglet « Gestion détaillée » (cmdRecherche_Click :2011-2154), celle de
///     LecteurClientsDivers, mêmes critères (Contenant, Statut, Du, Au) ; ses lignes s'exportent (« Export excel ») ;
///   - « Doublons » (optDuplique, cmdRechStats_Click :2207-2297) : les clients divers et intéressés (TYPE D ou I) de même civilité, nom et
///     prénom, et de même adresse de base (numéro, complément, type et nom de voie, code postal, localité, pré-adresse, suite, boîte postale,
///     cedex, boîte spéciale), comparés sans casse, sans accents, sans tiret, blanc, point ni virgule ; une ligne par groupe d'au moins deux,
///     le plus dupliqué d'abord, « n exemplaires » ; ses identifiants (STRING_AGG, SubItems(14)), joints par « + », font l'Id de la ligne ;
///   - « Inutilisés » (optInutile, :2163-2205) : les clients divers et intéressés qu'aucune ligne ne cite (EXPRIMER, ARTICLE_UTILISE,
///     VENTILATION, ENCAISSEMENT_EMIS_RATES, INFO_DESTINATAIRE, DEMANDE d'expédition, AFFAIRE, ULT « ... EN COURS »), hors « Client Divers
///     Special ANNULATION », par date de dernière modification ;
///   - « Sans mouvement » (optArchive, :2299-2394) : les clients divers ACTIFS, modifiés il y a plus de deux ans, sans facture ni encaissement
///     (hors mode de type REG et hors PV) depuis deux ans, soldés (factures TTC = ventilations), sans ULT « ... EN COURS » ;
///   - « Créateurs » (CmdCharger_Click :1417-1447, onglet « Stats de création ») : par agent, le nombre de clients divers (avec une adresse de
///     base) modifiés du « Du » au « Au » (aujourd'hui par défaut, Form_Load :2778-2779), le plus grand nombre d'abord, et le total.
/// LE TEXTE de la recherche (la V3 en a un sur toute liste) : le nom ou l'abrégé du client ; pour « Créateurs », le nom ou le login de l'agent.
/// ÉCARTS NOMMÉS : RIG v2 joint CLIENT_ADRESSE sans filtre (« Inutilisés », « Sans mouvement » : une ligne par adresse) -- la V3, une par client,
/// son adresse par défaut ; sans colonne R_MODEPAIEME_TYPE dans v2.MODE_PAIEMENT (un banc), seul le PV est écarté des encaissements.
/// REGLE D'ETAT : client en sommeil -> EnCours « En sommeil » ; les autres lignes de client, de doublon -> AFaire « À traiter » ; un créateur
///   -> Validee « Lu seulement » (aucun geste ne le vise). Gestes : EcrivainStatistiquesClientsDivers (EcrivainClientsExpresso.cs).
/// </summary>
internal sealed class LecteurStatistiquesClientsDivers : IRechercheEcran
{
    public string Procedure => "PROC_CLIDIVSTATS";

    internal const string CritereListe = "Liste";
    internal const string ListeClients = "Clients divers", ListeDoublons = "Doublons", ListeInutilises = "Inutilisés",
                          ListeSansMouvement = "Sans mouvement", ListeCreateurs = "Créateurs";
    /// <summary>Le préfixe de l'Id d'une ligne, par liste : le geste sait ainsi ce que la ligne désigne.</summary>
    internal const string IdClient = "C-", IdDoublon = "D-", IdInutilise = "I-", IdSansMouvement = "S-", IdCreateur = "U-";
    internal const string Annulation = "Client Divers Special ANNULATION";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereListe, LecteurClientsDivers.CritereContenant, LecteurClientsDivers.CritereStatut, LecteurClientsDivers.CritereDu, LecteurClientsDivers.CritereAu];

    private static readonly LignesLues Vide = new([], 0);

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(Vide);

    /// <summary>La liste demandée (sans accents ni casse) ; null : inconnue.</summary>
    internal static string? Liste(string? saisie)
    {
        var s = Sans(saisie?.Trim() ?? "");
        return s switch
        {
            "" or "clients divers" or "clients" => ListeClients,
            "doublons" or "dupliques" => ListeDoublons,
            "inutilises" => ListeInutilises,
            "sans mouvement" or "sans mouvements" => ListeSansMouvement,
            "createurs" => ListeCreateurs,
            _ => null,
        };
    }

    private static string Sans(string texte)
    {
        var d = texte.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        return new string(d.Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray());
    }

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var texte = recherche.Texte?.Trim() ?? "";
        switch (Liste(recherche.Critere(CritereListe)))
        {
            case ListeClients:
                var lues = await new LecteurClientsDivers().ChercherAsync(baseGreffe, recherche, aujourdhui, plafond, ct);
                return lues with
                {
                    Lignes = [.. lues.Lignes.Select(l => l with { Id = IdClient + l.Id, Etat = l.Etat == "EnCours" ? "EnCours" : "AFaire", Valeurs = [] })],
                };
            case ListeDoublons: return await DoublonsAsync(baseGreffe, texte, plafond, ct);
            case ListeInutilises: return await InutilisesAsync(baseGreffe, texte, plafond, ct);
            case ListeSansMouvement: return await SansMouvementAsync(baseGreffe, texte, aujourdhui, plafond, ct);
            case ListeCreateurs: return await CreateursAsync(baseGreffe, recherche, texte, aujourdhui, plafond, ct);
            default: return Vide;
        }
    }

    /// <summary>La colonne <paramref name="colonne"/> de <paramref name="table"/> existe dans la base du greffe (un banc n'a pas toutes les
    /// tables v2.* ni toutes leurs colonnes).</summary>
    internal static async Task<bool> ColonneAsync(SqlConnection cn, string table, string colonne, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(cn, "SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND name = @c", ct,
            new SqlParameter("@t", table), new SqlParameter("@c", colonne));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    /// <summary>Les tables dont une ligne « utilise » un client (cmdRechStats_Click :2182-2189).</summary>
    internal static readonly (string Table, string Colonne)[] Utilisations =
    [
        ("v2.EXPRIMER", "X_EXPRM_ID_CLIEN"), ("v2.ARTICLE_UTILISE", "ARTUT_ID_CLIEN"), ("v2.VENTILATION", "VENTI_ID_CLIEN"),
        ("v2.ENCAISSEMENT_EMIS_RATES", "ENCER_ID_CLIENT"), ("v2.INFO_DESTINATAIRE", "INFDS_ID_CLIEN"), ("v2.DEMANDE", "DMND_ID_CLIENT_EXPEDITION"),
        ("v2.AFFAIRE", "AFFRE_ID_CLIEN"),
    ];

    /// <summary>Le client c n'est cité par aucune ligne (:2182-2190) : les clauses des tables présentes dans la base.</summary>
    internal static async Task<string> ClausesInutiliseAsync(Func<string, string, Task<bool>> colonne)
    {
        var clauses = new System.Text.StringBuilder();
        foreach (var (table, col) in Utilisations)
            if (await colonne(table, col)) clauses.Append($" AND NOT EXISTS (SELECT 1 FROM {table} AS u WHERE u.{col} = c.Id)");
        return clauses.Append(await ClauseUltAsync(colonne)).ToString();
    }

    /// <summary>Aucune ULT « ID CLIENT DIVERS EN COURS » / « ID CLIENT INTERESSE EN COURS » ne désigne le client c (:2190, :2318-2319).</summary>
    internal static async Task<string> ClauseUltAsync(Func<string, string, Task<bool>> colonne)
        => await colonne("v2.ULT", "ULT_VALEUR") && await colonne("v2.ULT", "ULT_LIBELLE")
            ? " AND NOT EXISTS (SELECT 1 FROM v2.ULT AS u WHERE u.ULT_LIBELLE IN ('ID CLIENT DIVERS EN COURS', 'ID CLIENT INTERESSE EN COURS') " +
              "AND u.ULT_VALEUR = CAST(c.Id AS varchar(10)))"
            : "";

    private const string AdresseParDefaut = """
        OUTER APPLY (SELECT TOP (1) a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite FROM rec.ClientAdresse AS a
                     WHERE a.IdClient = c.Id ORDER BY a.ParDefaut DESC, a.Id) AS ad
        """;

    private static void FiltreTexte(FiltresRecherche f, string texte)
    {
        if (texte.Length > 0) f.Ajouter("c.Nom LIKE @texte OR c.Abrege LIKE @texte", ("@texte", FormeLigne.Contient(texte)));
    }

    private static async Task<LignesLues> DoublonsAsync(SqlConnection cn, string texte, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        FiltreTexte(f, texte);
        // FormateAdresse (:2471-2512) écrit le libellé du type de voie (TYPE_VOIE) : celui de v2.TYPE_VOIE quand la base la porte, sinon le code.
        // fix-ok: cause MESUREE (EcransGeneresBaseCheck, jeu PROC_CLIDIVSTATS, 11/12/2026 : SqlException 130 « Cannot perform an aggregate function
        // on an expression containing an aggregate or a subquery ») : le libellé était une sous-requête DANS MIN(...). Il vient d'une jointure.
        var avecTypeVoie = await ColonneAsync(cn, "v2.TYPE_VOIE", "R_TYPEVOIE_LIBELLE_ECRAN", ct);
        var typeVoie = avecTypeVoie ? "tv.Libelle" : "a.TypeVoie";
        var jointureVoie = avecTypeVoie
            ? "OUTER APPLY (SELECT TOP (1) t.R_TYPEVOIE_LIBELLE_ECRAN AS Libelle FROM v2.TYPE_VOIE AS t WHERE t.R_TYPEVOIE_VALEUR = a.TypeVoie) AS tv" : "";
        static string N(string x) => $"REPLACE(REPLACE(REPLACE(REPLACE(LTRIM(RTRIM(ISNULL({x}, ''))) COLLATE SQL_Latin1_General_CP1_CI_AI, '-', ''), ' ', ''), '.', ''), ',', '')";
        return await LectureEcran.LireAsync(cn, $"""
            SELECT TOP (@plafond) COUNT(*) AS Nb, MIN(c.Nom) AS Nom, MIN(ISNULL(c.Prenom, '')) AS Prenom, MIN(ISNULL(c.Civilite, '')) AS Civilite,
                   a.NumeroVoie, a.ComplementNumero, MIN({typeVoie}) AS LibelleVoie, MIN(a.NomVoie) AS NomVoie, a.CodePostal, MIN(a.Localite) AS Localite,
                   MIN(a.PreAdresse) AS PreAdresse, MIN(a.SuiteAdresse) AS SuiteAdresse, a.BoitePostale, a.Cedex, a.TypeSpecial, a.ValeurSpecial,
                   STRING_AGG(CONVERT(varchar(12), c.Id), '+') WITHIN GROUP (ORDER BY c.Id) AS Ids, MIN(c.Id) AS Premier, COUNT(*) OVER () AS Total
            FROM rec.Client AS c
            INNER JOIN rec.ClientAdresse AS ca ON ca.IdClient = c.Id
            LEFT JOIN rec.Adresse AS a ON a.Id = ca.IdAdresse
            {jointureVoie}
            WHERE c.Nom <> ' ' AND c.Nom <> '' AND c.Type IN ('D', 'I') AND ca.IdAdresse IS NOT NULL {f.EnSuite}
            GROUP BY {N("c.Nom")}, {N("c.Prenom")}, {N("c.Civilite")}, a.NumeroVoie, a.ComplementNumero, a.TypeVoie, {N("a.NomVoie")}, a.CodePostal,
                     {N("a.Localite")}, {N("a.PreAdresse")}, {N("a.SuiteAdresse")}, a.BoitePostale, a.Cedex, a.TypeSpecial, a.ValeurSpecial
            HAVING COUNT(*) > 1
            ORDER BY Nb DESC, Premier
            """, r =>
        {
            var nb = r.GetInt32(r.GetOrdinal("Nb"));
            return new LigneLue(LecteurClientsDivers.Designation(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom")),
                FormeLigne.Joindre(AdresseDeBase(r), $"{nb} exemplaires"), ListeDoublons, "AFaire", []) { Id = IdDoublon + FormeLigne.Texte(r, "Ids") };
        }, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    /// <summary>FormateAdresse (:2471-2512) sur une ligne : la boîte spéciale, la pré-adresse, la voie, la boîte postale ou la suite, le code
    /// postal, la localité et le cedex, séparés par un blanc (Items.SubItems(1), :2242 : les fins de ligne remplacées).</summary>
    private static string AdresseDeBase(SqlDataReader r)
    {
        string T(string c) => FormeLigne.Texte(r, c);
        var morceaux = new List<string>();
        var special = T("TypeSpecial") switch { "T" => "Toque", "B" => "Boîte Greffe", "C" => "Case", "O" => "Boîte Ordre", _ => "" };
        if (T("TypeSpecial").Length > 0) morceaux.Add(special + (T("ValeurSpecial").Length > 0 ? " n° " + T("ValeurSpecial") : ""));
        morceaux.Add(T("PreAdresse"));
        morceaux.Add(string.Join(" ", new[] { T("NumeroVoie"), T("ComplementNumero"), T("LibelleVoie"), T("NomVoie") }.Where(x => x.Length > 0)));
        morceaux.Add(T("BoitePostale").Length > 0 ? $"BP {T("BoitePostale")} {T("SuiteAdresse")}" : T("SuiteAdresse"));
        var cedex = T("Cedex") switch { "" => "", "." => " CEDEX", var c => " CEDEX " + c };
        morceaux.Add($"{T("CodePostal")} {T("Localite")}{cedex}");
        return string.Join(" ", morceaux.Select(m => m.Trim()).Where(m => m.Length > 0));
    }

    private static LigneLue LigneClient(SqlDataReader r, string groupe, string prefixe, string? precision)
    {
        var (abrege, statut) = (FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Statut"));
        var nom = LecteurClientsDivers.Designation(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom"));
        var adresse = LecteurClientsDivers.Adresse(FormeLigne.Texte(r, "LigneAdresse"), FormeLigne.Texte(r, "SuiteAdresse"), FormeLigne.Texte(r, "CodePostal"),
            FormeLigne.Texte(r, "Localite"));
        return new LigneLue(nom.Length > 0 ? nom : abrege,
            FormeLigne.Joindre($"abrégé {abrege}", adresse.Length > 0 ? adresse : "sans adresse",
                $"modifié le {FormeLigne.Date(FormeLigne.DateDe(r, "DateDerniereModification"))}", precision, statut == "S" ? "en sommeil" : null),
            groupe, statut == "S" ? "EnCours" : "AFaire", []) { Id = prefixe + FormeLigne.Texte(r, "Id") };
    }

    private static async Task<LignesLues> InutilisesAsync(SqlConnection cn, string texte, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        FiltreTexte(f, texte);
        var inutilise = await ClausesInutiliseAsync((t, c) => ColonneAsync(cn, t, c, ct));
        return await LectureEcran.LireAsync(cn, $"""
            SELECT TOP (@plafond) c.Id, c.Abrege, c.Civilite, c.Nom, c.Prenom, c.Statut, c.DateDerniereModification,
                   ad.LigneAdresse, ad.SuiteAdresse, ad.CodePostal, ad.Localite, COUNT(*) OVER () AS Total
            FROM rec.Client AS c
            {AdresseParDefaut}
            WHERE c.Type IN ('D', 'I') AND LTRIM(RTRIM(c.Nom)) <> @annulation {inutilise} {f.EnSuite}
            ORDER BY c.DateDerniereModification, c.Id
            """, r => LigneClient(r, ListeInutilises, IdInutilise, null), ct,
            f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@annulation", Annulation)));
    }

    private static async Task<LignesLues> SansMouvementAsync(SqlConnection cn, string texte, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        FiltreTexte(f, texte);
        var ult = await ClauseUltAsync((t, c) => ColonneAsync(cn, t, c, ct));
        // Les encaissements qui comptent (:2306-2308) : hors mode de type REG (une régularisation) et hors PV.
        var mode = await ColonneAsync(cn, "v2.MODE_PAIEMENT", "R_MODEPAIEME_TYPE", ct)
            ? "INNER JOIN v2.MODE_PAIEMENT AS mp ON mp.R_MODEPAIEME_VALEUR = e.ENCMT_MODE_PAIEMENT AND mp.R_MODEPAIEME_TYPE <> 'REG'" : "";
        return await LectureEcran.LireAsync(cn, $"""
            SELECT TOP (@plafond) c.Id, c.Abrege, c.Civilite, c.Nom, c.Prenom, c.Statut, c.DateDerniereModification,
                   ad.LigneAdresse, ad.SuiteAdresse, ad.CodePostal, ad.Localite, m.DerniereFacture, m.DernierEncaissement, COUNT(*) OVER () AS Total
            FROM rec.Client AS c
            {AdresseParDefaut}
            CROSS APPLY (SELECT (SELECT MAX(fa.FACTU_DATE_CREATION) FROM v2.FACTURE AS fa WHERE fa.FACTU_ID_CLIEN = c.Id) AS DerniereFacture,
                                (SELECT MAX(v.VENTI_DATE_VENTILATION) FROM v2.VENTILATION AS v
                                 INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT {mode}
                                 WHERE v.VENTI_ID_CLIEN = c.Id AND e.ENCMT_MODE_PAIEMENT <> 'PV') AS DernierEncaissement,
                                ISNULL((SELECT SUM(fa.FACTU_MONTANT_TTC) FROM v2.FACTURE AS fa WHERE fa.FACTU_ID_CLIEN = c.Id), 0) AS Facture,
                                ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = c.Id), 0) AS Ventile) AS m
            WHERE c.Type = 'D' AND c.Statut = 'A' AND c.DateDerniereModification < @limite AND LTRIM(RTRIM(c.Nom)) <> @annulation
              AND ISNULL(m.DerniereFacture, '2000-01-01') < @limite AND ISNULL(m.DernierEncaissement, '2000-01-01') < @limite AND m.Facture = m.Ventile
              {ult} {f.EnSuite}
            ORDER BY c.DateDerniereModification, c.Id
            """, r =>
        {
            // La dernière activité (:2381-2385) : l'encaissement s'il suit la facture, sinon la facture.
            var (fa, en) = (FormeLigne.DateDe(r, "DerniereFacture"), FormeLigne.DateDe(r, "DernierEncaissement"));
            var derniere = en is { } e && (fa is null || e > fa) ? en : fa;
            return LigneClient(r, ListeSansMouvement, IdSansMouvement, derniere is { } d ? $"dernier mouvement le {FormeLigne.Date(d)}" : "aucun mouvement");
        }, ct, f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@limite", aujourdhui.AddYears(-2)),
            new SqlParameter("@annulation", Annulation)));
    }

    private static Task<LignesLues> CreateursAsync(SqlConnection cn, RechercheEcran recherche, string texte, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        DateTime? du = aujourdhui.Date, au = aujourdhui.Date;
        if (recherche.Critere(LecteurClientsDivers.CritereDu) is { } d && (du = CriteresConsultation.Date(d)) is null) return Task.FromResult(Vide);
        if (recherche.Critere(LecteurClientsDivers.CritereAu) is { } a && (au = CriteresConsultation.Date(a)) is null) return Task.FromResult(Vide);
        var f = new FiltresRecherche();
        if (texte.Length > 0) f.Ajouter("u.Nom LIKE @texte OR u.CompteWindows LIKE @texte", ("@texte", FormeLigne.Contient(texte)));
        return LectureEcran.LireAsync(cn, $"""
            SELECT TOP (@plafond) u.Id, u.CompteWindows, u.Civilite, u.Nom, u.Prenom, COUNT(*) AS Nb, SUM(COUNT(*)) OVER () AS Somme, COUNT(*) OVER () AS Total
            FROM rec.Client AS c
            INNER JOIN soc.Compte AS u ON u.Id = c.IdCompteRattachement
            INNER JOIN rec.ClientAdresse AS ca ON ca.IdClient = c.Id
            WHERE c.DateDerniereModification >= @du AND c.DateDerniereModification < @auExclu AND c.Type = 'D' AND ca.IdAdresse IS NOT NULL {f.EnSuite}
            GROUP BY u.Id, u.CompteWindows, u.Civilite, u.Nom, u.Prenom
            ORDER BY Nb DESC, u.Id
            """, r =>
        {
            var (nb, somme) = (r.GetInt32(r.GetOrdinal("Nb")), r.GetInt32(r.GetOrdinal("Somme")));
            return new LigneLue(LecteurClientsDivers.Designation(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom")),
                FormeLigne.Joindre($"{nb} client{(nb > 1 ? "s" : "")} divers", $"total de la période : {somme}", FormeLigne.Texte(r, "CompteWindows")),
                ListeCreateurs, "Validee", []) { Id = IdCreateur + FormeLigne.Texte(r, "Id") };
        }, ct, f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@du", du!.Value.Date), new SqlParameter("@auExclu", au!.Value.Date.AddDays(1))));
    }
}
