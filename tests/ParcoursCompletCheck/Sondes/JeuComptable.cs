using System.IO;

namespace ParcoursCompletCheck;

/// <summary>
/// La STRUCTURE commune des sondes comptables du lot 12 (Factures, Encaissements, Comptabilisation, Clients, Fiche client, Banques) :
/// chaque sonde la joue en tête de son Jeu (tout y est « créé si absent », « ajouté si manquant » : la jouer plusieurs fois ne change
/// rien), puis ses propres données (jeu.Facture, jeu.LigneFacture, jeu.Encaissement... : LiensDuJeu). Identifiants à partir de 4 200 000 (lot 12).
/// Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12 (28/11/2026).
/// </summary>
internal static class JeuComptable
{
    /// <summary>L'agent des gestes comptables : un identifiant RIG v2 (soc.Compte.IdV2 -- le premier solde d'un client neuf porte son
    /// utilisateur, EcritureClients.cs) et le rôle du lecteur du banc (toutes les fonctions du greffe : les droits comptables).</summary>
    internal const string Agent = "sonde.compta12";

    /// <summary>Le client en compte des factures et encaissements des sondes, et son abrégé.</summary>
    internal const int Client = 4200001;
    internal const string AbregeClient = "S12COMPTA";

    /// <summary>Le mode de paiement des encaissements des sondes (type CH, utilisable en saisie).</summary>
    internal const string Mode = "S12CH";

    /// <summary>
    /// PREUVE EN IMAGE (comme Sondes/Cloture.cs, lot 11) : avec la variable <paramref name="variable"/> = un chemin de fichier, la sonde y
    /// écrit le greffe, la base du banc et <paramref name="quoi"/>, puis ATTEND que le fichier disparaisse (45 min au plus) : un serveur
    /// lancé à part sur la base commune du banc (le fichier rigv3-parcours-*.txt du banc la nomme) sert alors ses données à l'application,
    /// où le geste se joue depuis le bouton de l'écran. Sans la variable : rien ne change. Réception du lot 12 (29/11/2026) : « captures
    /// d'un geste joué depuis le bouton puis relu, par écran ».
    /// </summary>
    internal static async Task PauseCaptureAsync(ContexteSonde c, string variable, string quoi)
    {
        if (Environment.GetEnvironmentVariable(variable) is not { Length: > 0 } fichier) return;
        await File.WriteAllTextAsync(fichier, $"greffe={c.Greffe}\nbase={await c.Valeur("SELECT DB_NAME()")}\n{quoi}\n");
        Console.WriteLine($"Sonde en pause pour une preuve à l'écran ({quoi}) : supprimer {fichier} pour reprendre.");
        var fin = DateTime.Now.AddMinutes(45);
        while (File.Exists(fichier) && DateTime.Now < fin) await Task.Delay(1000);
    }

    internal const string Structure = $"""
        IF NOT EXISTS (SELECT 1 FROM soc.Compte WHERE CompteWindows = '{Agent}')
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
            SELECT TOP 1 4200001, '{Agent}', 'COMPTA', 'Sonde', 'SCOMPTA12', 'Mme', CodeGreffe, Id, 0 FROM soc.Service ORDER BY Id;
        IF NOT EXISTS (SELECT 1 FROM soc.CompteRole AS r JOIN soc.Compte AS c ON c.Id = r.IdCompte WHERE c.CompteWindows = '{Agent}')
            INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'PARCOURS' FROM soc.Compte WHERE CompteWindows = '{Agent}';
        {JeuSonde.Demandes}
        IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'FACV3')
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, CodeGreffe, Debut,
                                      Chrono, GestionRendus, Redirection, TableCible, ColonneCible)
            VALUES ('FACV3', YEAR(@aujourdhui), 0, 'Factures de la V3 (NUM-020)', 'LA-C', 2, 'V3-', NULL, 6, NULL, 1, NULL, 0, NULL, 'FACTURE', 'NUMERO_FACTURE');
        """;

    /// <summary>Le client en compte des sondes comptables (fac.ClientNomme : IDENTITY, l'id est posé) et son adresse par défaut ; le mode de
    /// paiement des sondes. À jouer par sp_executesql (JeuSonde.EnDeuxTemps), après la structure.</summary>
    internal static readonly string Donnees = $"""
        IF NOT EXISTS (SELECT 1 FROM fac.ClientNomme WHERE Id = {Client})
        BEGIN
            INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, Groupe, ModePaiement, SeuilCompte, ReleveFacture,
                                    DateDerniereModification, EstComptePc, EstCompteWeb)
            VALUES ({Client}, '{AbregeClient}', '41142001', 'CLIENT SONDE COMPTA', NULL, 'C', 'PM', 'A', 'CL', 'CH', 0, 0, @aujourdhui, 0, 0);
            INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, Pays)
            VALUES ({Client}, '12 rue du Bilan', 'Bâtiment S', '80000', 'AMIENS', 1, 'FRA');
        END;
        IF NOT EXISTS (SELECT 1 FROM fac.ModePaiement WHERE Code = '{Mode}')
            INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode)
            VALUES ('{Mode}', 'Chèque sonde 12', 1, 'CH');
        """;
}
