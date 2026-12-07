using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Fiche client » (PROC_FCLIENT, Pont/EcranFicheClientBase.cs). Ses DONNÉES visent un client (FicheAsync(id)) : le banc n'en devine aucun
/// (« Client 0 introuvable », 28/11/2026) -- la sonde ouvre la fiche du client de son Jeu et la compare à la base. Son GESTE : « Valider »
/// la fiche modifiée (PROC_FCLIENT.DoSauveBeforeEtape de RIG v2 ; écriture : Serveur/Socle/EcransMain/EcritureClients.cs), joué par le
/// pont (EnregistrerAsync) puis relu par le pont (FicheAsync) : le nouveau nom, le téléphone, la provision ; comparé à un SELECT de
/// rec.Client et à la demande close « Modification du client … » ; le jumeau refusé : changer le numéro de compte d'un client enregistré
/// (OPE_IDENTIFICATION.cs:95, un champ figé).
///
/// CRÉATION (ajoutée le 04/12/2026, lot 21 « Expresso 2/6 ») : « Nouveau » de la liste (EcranClients.CreerAsync : la fiche ouverte vide,
/// puis « Valider », FORM_GCLIENT.cs:24-28 de RIG v2) crée un client en compte (EcritureClients.cs, branche sans identifiant). La sonde crée
/// S12NEUF, absent du jeu, le modifie, puis le relit : son nom, un solde à zéro, deux demandes (« Création » et « Modification du client S12NEUF »).
///
/// LE JEU : la structure comptable commune (JeuComptable) et le client en compte 4200002 (S12FICHE), son adresse, deux soldes validés.
/// Lot 12 du plan « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026).
/// </summary>
public sealed class SondeFicheClient : ISondeEcran
{
    private const int Id = 4200002;

    /// <summary>Le client que la sonde crée (« Nouveau ») : son abrégé et son nom sont absents du jeu.</summary>
    private const string AbregeCree = "S12NEUF", NomCree = "CABINET CREE PAR LA SONDE", NomModifie = "CABINET CREE ET MODIFIE PAR LA SONDE";

    public string Code => "PROC_FCLIENT";

    public string? Jeu => JeuSonde.EnDeuxTemps(JeuComptable.Structure, JeuComptable.Donnees + $"""
        SET IDENTITY_INSERT rec.Client ON;
        INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, Groupe, ModePaiement, SeuilCompte, ReleveFacture, Email,
                                Telephone, Siren, DateDerniereModification, EstComptePc, EstCompteWeb, BlocNotes)
        VALUES ({Id}, 'S12FICHE', '41142002', 'CABINET DE LA FICHE', 'Sonde', 'C', 'PM', 'A', 'CL', 'VI', 150.00, 1, 'fiche12@greffe.example',
                '0322000002', '412000002', '20260101', 0, 0, 'Client de la sonde du lot 12');
        SET IDENTITY_INSERT rec.Client OFF;
        INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, Pays)
        VALUES ({Id}, '3 place du Greffe', NULL, '80000', 'AMIENS', 1, 'FRA');
        INSERT INTO v2.CLIENT_SOLDE (CLISO_DATE_SOLDE, CLISO_MONTANT, CLISO_ID_CLIEN, CLISO_ID_UTLST)
        VALUES ('20260101', 0, {Id}, 4200001), ('20260201', -42.50, {Id}, 4200001);
        """);

    public Task<PreuveSonde>? DonneesAsync(ContexteSonde c) => DonneesFicheAsync(c);

    private static async Task<PreuveSonde> DonneesFicheAsync(ContexteSonde c)
    {
        var vue = await EcranFicheClient.FicheAsync(c.ClientDe(JeuComptable.Agent), c.Greffe, Id);
        var nom = await c.Valeur($"SELECT CONCAT(Nom, ' ', Prenom) FROM rec.Client WHERE Id = {Id}");
        var soldes = await c.Valeur($"SELECT COUNT(*) FROM v2.CLIENT_SOLDE WHERE CLISO_ID_CLIEN = {Id}");
        return vue is { Mode: "serveur", Fiche: { Abrege: "S12FICHE" } f } && f.Nom == nom && f.Compte == "41142002" && f.Provision == 15000
               && vue.Mouvements.Length.ToString() == soldes && vue.Mouvements[^1].Solde == -4250
            ? new(true, true, $"base (pont EcranFicheClient.FicheAsync, client {Id} : {f.Abrege}, {f.Nom}, {vue.Mouvements.Length} solde(s), dernier {vue.Mouvements[^1].Solde} centimes)")
            : new(false, false, $"la fiche du client {Id} ne se relit pas comme la base ({vue.Mode} « {vue.Message} » ; {vue.Fiche?.Abrege} {vue.Fiche?.Nom} ; SELECT : {nom}, {soldes} solde(s))");
    }

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(JeuComptable.Agent);
        var r = await EcranFicheClient.EnregistrerAsync(client, c.Greffe, Id,
            new ClientSaisi(Nom: "CABINET RENOMME PAR LA SONDE", TelPrincipal: "0322999912", Provision: 25000));
        if (!r.Fait) return new(false, false, $"Valider la fiche du client {Id} : refusé « {r.Message} »");
        var jumeau = await EcranFicheClient.EnregistrerAsync(client, c.Greffe, Id, new ClientSaisi(Compte: "41199999"));

        var relue = await EcranFicheClient.FicheAsync(client, c.Greffe, Id);
        var nom = await c.Valeur($"SELECT Nom FROM rec.Client WHERE Id = {Id}");
        var seuil = await c.Valeur($"SELECT CAST(SeuilCompte * 100 AS bigint) FROM rec.Client WHERE Id = {Id}");
        var compte = await c.Valeur($"SELECT NumeroCompte FROM rec.Client WHERE Id = {Id}");
        var demande = await c.Valeur("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'GCLIENT' AND DMND_ETAT_DEMANDE = 'V' AND DMND_NOM = 'Modification du client S12FICHE'");
        var preuve = $"fiche relue par le pont : « {relue.Fiche?.Nom} », tél. {relue.Fiche?.TelPrincipal}, provision {relue.Fiche?.Provision} centimes ; SELECT : nom « {nom} », " +
                     $"provision {seuil} centimes, compte {compte}, {demande} demande « Modification du client S12FICHE » ; changer le compte refusé « {jumeau.Message} »";
        var modification = relue is { Mode: "serveur", Fiche: { Nom: "CABINET RENOMME PAR LA SONDE Sonde", TelPrincipal: "0322999912", Provision: 25000, Compte: "41142002" } }
               && nom == "CABINET RENOMME PAR LA SONDE" && seuil == "25000" && compte == "41142002" && demande == "1" && !jumeau.Fait;
        var creation = await CreerEtModifierAsync(c, client);
        return modification && creation.Relu
            ? new(true, true, $"Valider la fiche client fait (« {r.Message} ») : {preuve} ; créée puis modifiée : {creation.Preuve}")
            : new(true, false, $"Valider la fiche client rendu fait, mais relu faux : {preuve} ; créée puis modifiée : {creation.Preuve}");
    }

    /// <summary>« Nouveau » (la fiche vide, « Valider ») crée le client ; « Valider » le modifie. Prouvé : un solde à zéro et deux demandes
    /// s'écrivent, et le nom modifié se relit par le pont et par un SELECT.</summary>
    private static async Task<(bool Relu, string Preuve)> CreerEtModifierAsync(ContexteSonde c, ClientServeur client)
    {
        // Les refus de la création (frmClient.frm ValideNumCompte, :5118-5218) : chaque numéro de compte refusé avec son message, et rien d'écrit ;
        // le jumeau valide (8 caractères, libre) passe plus bas. fix-ok: preuve ajoutée des refus, cause lue dans la VB6 (la V3 les acceptait).
        foreach (var (compte, attendu) in new[] { ("4114277", "8 caractères"), ("81234567", "commençant par '8'"), ("41100000", "41100000"), ("41142001", "existe déjà") })
        {
            var refuse = await EcranClients.CreerAsync(client, c.Greffe, new ClientSaisi(Abrege: "S12REFUS", Nom: NomCree, Compte: compte, EtatCompte: "A", Groupe: "CL"));
            if (refuse.Fait || !refuse.Message.Contains(attendu, StringComparison.Ordinal))
                return (false, $"le compte « {compte} » aurait dû être refusé (« {attendu} ») : « {refuse.Message} »");
        }
        if (await c.Valeur("SELECT COUNT(*) FROM rec.Client WHERE Abrege = 'S12REFUS'") != "0") return (false, "un refus de compte a tout de même écrit une ligne");

        var neuf = await EcranClients.CreerAsync(client, c.Greffe, new ClientSaisi(Abrege: AbregeCree, Nom: NomCree, Compte: "41142777", EtatCompte: "A", Groupe: "CL"));
        if (!neuf.Fait) return (false, $"« Nouveau » refusé : « {neuf.Message} »");
        if (!int.TryParse(await c.Valeur($"SELECT CAST(Id AS varchar(12)) FROM rec.Client WHERE Abrege = '{AbregeCree}'"), out var idCree))
            return (false, $"« Nouveau » rendu fait ({neuf.Message}), mais aucun client {AbregeCree} en base");

        var modifie = await EcranFicheClient.EnregistrerAsync(client, c.Greffe, idCree, new ClientSaisi(Nom: NomModifie));
        if (!modifie.Fait) return (false, $"Valider la fiche du client créé {idCree} : refusé « {modifie.Message} »");
        var relue = await EcranFicheClient.FicheAsync(client, c.Greffe, idCree);
        var nom = await c.Valeur($"SELECT Nom FROM rec.Client WHERE Id = {idCree}");
        var soldes = await c.Valeur($"SELECT COUNT(*) FROM v2.CLIENT_SOLDE WHERE CLISO_ID_CLIEN = {idCree}");
        var demandes = await c.Valeur("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'GCLIENT' AND DMND_ETAT_DEMANDE = 'V' " +
                                      $"AND DMND_NOM IN ('Création de client {AbregeCree}', 'Modification du client {AbregeCree}')");
        var preuve = $"« Nouveau » : {neuf.Message} ; « Valider » : {modifie.Message} ; relu par le pont « {relue.Fiche?.Nom} » ; " +
                     $"SELECT : nom « {nom} », {soldes} solde(s), {demandes} demande(s) (création et modification)";
        var relu = relue is { Mode: "serveur", Fiche: { Nom: NomModifie } } && nom == NomModifie && soldes == "1" && demandes == "2";
        return (relu, preuve);
    }
}
