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
/// LE JEU : la structure comptable commune (JeuComptable) et le client en compte 4200002 (S12FICHE), son adresse, deux soldes validés.
/// Lot 12 du plan « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026).
/// </summary>
public sealed class SondeFicheClient : ISondeEcran
{
    private const int Id = 4200002;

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
        // La demande GCLIENT finit QUALIFIEE (Q), comme dans RIG v2 (Demande.cs:499 ; RIG_DEV 9 sur 9) : l'ecrivain le fait depuis le
        // lot 54 du plan-0b5d53ce (Serveur/Socle/EcransMain/EcritureClients.cs:342-346, 15/12/2026) ; la sonde attendait encore « V ».
        // Lot 19 du plan-78e3a1ea.
        var demande = await c.Valeur("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'GCLIENT' AND DMND_ETAT_DEMANDE = 'Q' AND DMND_NOM = 'Modification du client S12FICHE'");
        var preuve = $"fiche relue par le pont : « {relue.Fiche?.Nom} », tél. {relue.Fiche?.TelPrincipal}, provision {relue.Fiche?.Provision} centimes ; SELECT : nom « {nom} », " +
                     $"provision {seuil} centimes, compte {compte}, {demande} demande « Modification du client S12FICHE » ; changer le compte refusé « {jumeau.Message} »";
        return relue is { Mode: "serveur", Fiche: { Nom: "CABINET RENOMME PAR LA SONDE Sonde", TelPrincipal: "0322999912", Provision: 25000, Compte: "41142002" } }
               && nom == "CABINET RENOMME PAR LA SONDE" && seuil == "25000" && compte == "41142002" && demande == "1" && !jumeau.Fait
            ? new(true, true, $"Valider la fiche client fait (« {r.Message} ») : {preuve}")
            : new(true, false, $"Valider la fiche client rendu fait, mais relu faux : {preuve}");
    }
}
