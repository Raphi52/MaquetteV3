using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Fiche client » (PROC_FCLIENT, Pont/EcranFicheClientBase.cs). Ses DONNÉES visent un client (FicheAsync(id)) : le banc n'en devine aucun
/// (« Client 0 introuvable », 28/11/2026) -- la sonde ouvre la fiche du client de son Jeu et la compare à la base. Son GESTE : « Valider »
/// la fiche modifiée (PROC_FCLIENT.DoSauveBeforeEtape de RIG v2 ; écriture : Serveur/Socle/EcransMain/EcritureClients.cs), joué par le
/// pont (EnregistrerAsync) puis relu par la fiche et la liste : nom, prénom, téléphone, provision et courriel ; comparé à un SELECT de
/// rec.Client et à la demande close à Q « Modification du client … » ; le jumeau refusé : changer le numéro de compte d'un client enregistré
/// (OPE_IDENTIFICATION.cs:95, un champ figé).
///
/// LE JEU : un nom composé avec prénom (S12FICHE), deux soldes validés, un particulier sans prénom et une personne morale.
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
        VALUES ({Id}, 'S12FICHE', '41142002', 'DE LA ROCHE', 'Anne Marie', 'C', 'Mme', 'A', 'CL', 'VI', 150.00, 1, 'fiche12@greffe.example',
                '0322000002', '412000002', '20260101', 0, 0, 'Client de la sonde du lot 12'),
               ({Id + 1}, 'S12PM', '41142003', 'SAS LES DEUX RIVES', NULL, 'C', 'PM', 'A', 'CL', 'VI', 150.00, 1, NULL,
                '0322000002', '412000003', '20260101', 0, 0, NULL),
               ({Id + 2}, 'S12SANS', '41142004', 'DU VAL', NULL, 'C', 'M', 'A', 'CL', 'VI', 150.00, 1, NULL,
                '0322000002', NULL, '20260101', 0, 0, NULL);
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
        return vue is { Mode: "serveur", Fiche: { Abrege: "S12FICHE", NomBrut: "DE LA ROCHE", Prenom: "Anne Marie" } f }
               && f.Nom == nom && f.Compte == "41142002" && f.Provision == 15000
               && vue.Mouvements.Length.ToString() == soldes && vue.Mouvements[^1].Solde == -4250
            ? new(true, true, $"base (pont EcranFicheClient.FicheAsync, client {Id} : {f.Abrege}, {f.Nom}, {vue.Mouvements.Length} solde(s), dernier {vue.Mouvements[^1].Solde} centimes)")
            : new(false, false, $"la fiche du client {Id} ne se relit pas comme la base ({vue.Mode} « {vue.Message} » ; {vue.Fiche?.Abrege} {vue.Fiche?.Nom} ; SELECT : {nom}, {soldes} solde(s))");
    }

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(JeuComptable.Agent);
        var preuves = new List<string>();
        var numeros = new HashSet<string>();
        foreach (var (id, abrege, nom, prenom, compte) in new[]
        {
            (Id, "S12FICHE", "DE LA ROCHE", "Anne Marie", "41142002"),
            (Id + 1, "S12PM", "SAS LES DEUX RIVES", "", "41142003"),
            (Id + 2, "S12SANS", "DU VAL", "", "41142004"),
        })
        {
            var vue = await EcranFicheClient.FicheAsync(client, c.Greffe, id);
            if (vue is not { Mode: "serveur", Fiche: { } fiche } || fiche.NomBrut != nom || fiche.Prenom != prenom)
                return new(false, false, $"Identité initiale incorrecte pour {abrege} : {vue.Message} ({vue.Fiche?.NomBrut}, {vue.Fiche?.Prenom})");

            var prenomSql = prenom.Length == 0 ? "(nul)" : prenom;
            var demandes = 0;
            foreach (var (suffixe, attendu) in new[] { (" A", nom + " A"), (" B", nom + " A B"), ("", nom + " A B") })
            {
                // Deux fois, prolonger le nom qui vient d'être relu. Puis modifier uniquement le courriel.
                var saisie = suffixe switch
                {
                    " A" => new ClientSaisi(Nom: fiche.NomBrut + suffixe, TelPrincipal: "0322999912", Provision: 25000),
                    " B" => new ClientSaisi(Nom: fiche.NomBrut + suffixe),
                    _ => new ClientSaisi(Mail: "modifie@example.org"),
                };
                var r = await EcranFicheClient.EnregistrerAsync(client, c.Greffe, id, saisie);
                if (!r.Fait) return new(false, false, $"Valider la fiche {abrege} : refusé « {r.Message} »");
                demandes++;
                var nombre = await c.Valeur($"""
                    SELECT COUNT(*) FROM v2.DEMANDE
                    WHERE DMND_CODE_PROSS = 'GCLIENT' AND DMND_NOM = 'Modification du client {abrege}'
                    """);
                if (nombre != demandes.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    return new(true, false, $"{abrege} : {nombre} demandes pour {demandes} modifications avant le refus");
                var jumeau = await EcranFicheClient.EnregistrerAsync(client, c.Greffe, id, new ClientSaisi(Compte: "41199999"));
                if (jumeau.Fait || !jumeau.Message.Contains("numéro du compte", StringComparison.Ordinal))
                    return new(true, false, $"Changement du compte de {abrege} : refus attendu, reçu « {jumeau.Message} »");

                var relue = await EcranFicheClient.FicheAsync(client, c.Greffe, id);
                var liste = await EcranClients.ClientsAsync(client, c.Greffe);
                var libelle = liste.Clients.SingleOrDefault(x => x.Id == id)?.Nom;
                var complet = (attendu + " " + prenom).Trim();
                var colonnes = await c.Valeur($"""
                    SELECT CONCAT(Nom, '|', COALESCE(Prenom, '(nul)'), '|', Telephone, '|', CAST(SeuilCompte * 100 AS bigint), '|', NumeroCompte, '|', Email)
                    FROM rec.Client WHERE Id = {id}
                    """);
                var mail = saisie.Mail ?? fiche.Mail;
                if (relue is not { Mode: "serveur", Fiche: { TelPrincipal: "0322999912", Provision: 25000 } f }
                    || f.NomBrut != attendu || f.Prenom != prenom || f.Nom != complet || f.Compte != compte || f.Mail != mail
                    || liste.Mode != "serveur" || libelle != complet
                    || colonnes != $"{attendu}|{prenomSql}|0322999912|25000|{compte}|{mail}")
                    return new(true, false, $"{abrege} : fiche « {relue.Fiche?.Nom} », liste « {libelle} », colonnes « {colonnes} » ({relue.Message})");
                fiche = f;

                // PROC_GCLIENT.gestes:65-66. Compter aussi les états incorrects et les éventuelles demandes du refus.
                var etat = await c.Valeur($"""
                    SELECT TOP (1) CONCAT(d.DMND_NUM_DEMANDE, '|', COUNT(*) OVER (), '|', d.DMND_ETAT_DEMANDE, '|', CAST(d.DMND_EN_COURS AS int), '|',
                        CASE WHEN d.DMND_DATE_VALIDATION IS NULL THEN 'sans validation' ELSE 'validee' END, '|',
                        l.LRPGN_ETAT_DEMANDE_SORTIE, '|', CASE WHEN l.LRPGN_HEURE_FIN IS NULL THEN 'ouverte' ELSE 'close' END)
                    FROM v2.DEMANDE d LEFT JOIN v2.LIGNE_RAPP_GENE l ON l.LRPGN_ID_DMND = d.DMND_ID_DMND
                    WHERE d.DMND_CODE_PROSS = 'GCLIENT' AND d.DMND_NOM = 'Modification du client {abrege}'
                    ORDER BY d.DMND_ID_DMND DESC
                    """);
                var numero = etat.Split('|', 2)[0];
                if (numero.Length == 0 || !numeros.Add(numero) || r.Message != $"Client {abrege} modifié (demande n°{numero})."
                    || r.Ids is not [var idEcrit] || idEcrit != id.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    || etat != $"{numero}|{demandes}|Q|0|sans validation|Q|close")
                    return new(true, false, $"{r.Message} Dernière demande, nombre et état : {etat}");
            }
            preuves.Add($"{abrege} « {fiche.NomBrut} » / « {fiche.Prenom} » ({demandes} modifications)");
        }
        await JeuComptable.PauseCaptureAsync(c, "RIGV3_SONDE_FCLIENT_PAUSE", $"client={Id}");
        return new(true, true, $"Fiches, liste et colonnes relues, compte refusé, {numeros.Count} demandes distinctes Q|0|sans validation|Q|close (une par modification) : {string.Join(", ", preuves)}");
    }
}
