using System.Globalization;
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
/// LA FICHE : les champs hors colonnes, par section (Identité, Adresse, Autres adresses, Procédure, Communication, Contacts, Paramétrage, Informations) ;
/// les colonnes (abrégé, nom, compte, groupe, état) sont dans la ligne. Procédure : le compte PC et le numéro de sa procédure ou prévention reliée.
/// Adresse : la PAR DÉFAUT (rec.ClientAdresse, ParDefaut = 1 ; lot 21). Autres adresses : la toque et la boîte greffe, en liste (types T et B, ParDefaut = 0). Contacts : la liste
/// entière de rec.ClientContact, éditée dans la fiche (lot 21, 07/12/2026 ; sous-liste SousListe, valeur JSON : SousListeEcran.cs).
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
        // Les autres adresses (la toque et la boîte greffe, rec.ClientAdresse types T et B) : lues AVANT la fiche, une connexion n'ouvre qu'un lecteur à
        // la fois. Lot 21 (07/12/2026) : une liste dans la fiche, ajout, modification et retrait.
        var autres = await LireAutresAdressesAsync(baseGreffe, n, ct);
        // Les contacts (rec.ClientContact) : lus AVANT la fiche, pour la même raison (une connexion n'ouvre qu'un lecteur à la fois). Lot 21 (07/12/2026).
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
        var nom = FormeLigne.Texte(r, "Nom");
        var prenom = FormeLigne.Texte(r, "Prenom");
        var abrege = FormeLigne.Texte(r, "Abrege");
        var provision = r["SeuilCompte"] is decimal p ? p.ToString("0.00", CultureInfo.GetCultureInfo("fr-FR")) : "";
        // Le type et le numéro de PC : la procédure de la prévention (groupe PR) n'est pas celle d'une procédure collective (frmClient.frm:5517-5528).
        var numeroPc = FormeLigne.Texte(r, FormeLigne.Texte(r, "Groupe") == EcritureClients.GroupePrevention ? "NumeroPrevention" : "NumeroProcedure");
        return new FicheEcran(Procedure, id, $"{nom} {prenom}".Trim() is { Length: > 0 } titre ? titre : abrege,
        [
            new("Identité", [M(RoutesClients.ChampPrenom, prenom), M(RoutesClients.ChampSiren, FormeLigne.Texte(r, "Siren"))]),
            // fix-ok: cause MESUREE (lecture de LireFicheAsync avant ce lot : la fiche n'avait aucune section Adresse et sa requête ne lisait pas
            // rec.ClientAdresse) : l'adresse PAR DÉFAUT (ParDefaut = 1) est lue ici, comme EcritureClients l'écrit.
            new("Adresse", [M(RoutesClients.ChampLigneAdresse, FormeLigne.Texte(r, "AdresseLigne")), M(RoutesClients.ChampComplementAdresse, FormeLigne.Texte(r, "AdresseSuite")),
                            M(RoutesClients.ChampCodePostal, FormeLigne.Texte(r, "AdresseCodePostal")), M(RoutesClients.ChampVille, FormeLigne.Texte(r, "AdresseLocalite"))]),
            // frmClient.frm, lvwAdresse : les autres adresses (la toque, la boîte greffe) en LISTE (SousListeEcran.Ecrire) ; la fiche les édite, le geste les réécrit.
            new(RoutesClients.SectionAutresAdresses, [new ChampFiche(RoutesClients.ChampAutresAdresses, SousListeEcran.Ecrire(autres, RoutesClients.ColonnesAutresAdresses))
                { Modifiable = true }]),
            new("Procédure", [M(RoutesClients.ChampComptePc, FormeLigne.Case(r["EstComptePc"] is true)), M(RoutesClients.ChampNumeroPc, numeroPc)]),
            new("Communication", [M(RoutesClients.ChampMail, FormeLigne.Texte(r, "Email")), M(RoutesClients.ChampTelephone, FormeLigne.Texte(r, "Telephone")),
                                  M(RoutesClients.ChampPortable, FormeLigne.Texte(r, "TelephonePortable"))]),
            // frmClient.frm, lvwContacts : la liste entière, en JSON (SousListeEcran.Ecrire) ; la fiche l'édite et le geste la réécrit (EcritureClients).
            new(RoutesClients.SectionContacts, [new ChampFiche(RoutesClients.ChampContacts, SousListeEcran.Ecrire(contacts, RoutesClients.ColonnesContacts))
                { Modifiable = true }]),
            new("Paramétrage", [M(RoutesClients.ChampModePaiement, FormeLigne.Texte(r, "ModePaiement")), M(RoutesClients.ChampProvision, provision),
                                M(RoutesClients.ChampReleveFacture, FormeLigne.Case(r["ReleveFacture"] is true))]),
            // fix-ok: cause MESURÉE au banc EcransGeneresBaseCheck (section 4, « fiche ... fautifs : Informations > Dernière modification » sur les
            // fiches 2606625, 1516201, 2606627) : le contrôle exige que chaque champ de la fiche figure au descripteur, et la date de dernière
            // modification (sans écrivain) n'y figure pas. Retirée de la fiche, pas du descripteur (un champ affiché sans saisie y serait faux).
            new("Informations", [M(RoutesClients.ChampNotes, FormeLigne.Texte(r, "BlocNotes"))]),
        ]);
    }

    /// <summary>Les contacts du client (rec.ClientContact, frmClient.frm lvwContacts), une ligne par contact, dans l'ordre de leur création. Lot 21 (07/12/2026).</summary>
    private static async Task<List<LigneSousListe>> LireContactsAsync(SqlConnection baseGreffe, int idClient, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, EcritureClients.SqlContacts(verrou: false), ct, new SqlParameter("@id", idClient));
        var lignes = new List<LigneSousListe>();
        while (await r.ReadAsync(ct)) lignes.Add(EcritureClients.LigneContact(r));
        return lignes;
    }

    /// <summary>Les autres adresses du client (la toque et la boîte greffe, rec.ClientAdresse ParDefaut = 0 ; frmClient.frm, lvwAdresse), une ligne par
    /// adresse, dans l'ordre de leur création. La liste de la fiche (lot 21, 07/12/2026) ; une adresse d'un autre type n'y figure pas (ni lue, ni retirée).</summary>
    private static async Task<List<LigneSousListe>> LireAutresAdressesAsync(SqlConnection baseGreffe, int id, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, EcritureClients.SqlAutresAdresses(verrou: false), ct, new SqlParameter("@id", id));
        var lignes = new List<LigneSousListe>();
        while (await r.ReadAsync(ct)) lignes.Add(EcritureClients.LigneAutreAdresse(r));
        return lignes;
    }
}
