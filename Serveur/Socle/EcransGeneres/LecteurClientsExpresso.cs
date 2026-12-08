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
