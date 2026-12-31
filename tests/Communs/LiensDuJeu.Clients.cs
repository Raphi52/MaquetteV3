namespace RigV3.Bancs;

/// <summary>
/// UN CLIENT, SON ADRESSE, UN PAYEUR, DANS UN JEU (lot 23 du plan-ed72ac5b, 31/12/2026 ; FAC-005) : jeu.Client, jeu.ClientAdresse et jeu.Payeur, aux colonnes des vues fac.ClientNomme,
/// fac.AdresseDeClient et fac.PayeurNomme, s'ecrivent et se corrigent d'un coup (sans SET IDENTITY_INSERT). Le nom va dans une identite et sa personne, le texte de l'adresse dans rcs.Adresse,
/// tous a un numero negatif ; un code que sa liste n'a pas y entre inactif. Une adresse partagee (IdAdresse) deja posee est gardee ; sinon le client a la sienne.
/// Les contacts et les soldes, eux, s'ecrivent dans leur table (fac.ClientContact, fac.SoldeClient). Le code du serveur passe par ClientsFac.
/// </summary>
internal static partial class LiensDuJeu
{
    private const string ColonnesClient = "Civilite, Nom, Prenom, Siren, DateNaissance";

    private static readonly string[] LesClients =
    [
        Vue("Client", "ClientNomme", "v.Abrege, v.IdIdentite, v.Civilite, v.Nom, v.Prenom, v.Siren, v.DateNaissance, v.NumeroCompte, v.CompteCollectif, v.Type, v.Statut, v.Groupe, v.ModePaiement, v.SeuilCompte, " +
            "v.MontantReport, v.DateReport, v.AssujettiTva, v.ReleveFacture, v.EstComptePc, v.EstCompteWeb, v.Email, v.Telephone, v.TelephonePortable, v.Fax, v.Siret, v.TvaIntracommunautaire, v.CodeGreffe, " +
            "v.EtatEdi, v.NumeroEdi, v.DateEdi, v.BlocNotes, v.DateDerniereModification, v.IdCompteRattachement"),
        Vue("ClientAdresse", "AdresseDeClient", "v.IdClient, v.LigneAdresse, v.SuiteAdresse, v.CodePostal, v.Localite, v.Pays, v.ParDefaut, v.TypeAdresse, v.IdAdresse"),
        Vue("Payeur", "PayeurNomme", "v.IdClient, v.Abrege, v.Libelle, v.LigneAdresse, v.SuiteAdresse, v.CodePostal, v.Localite, v.IdAdresse, v.IdMandataireJudiciaire, v.Courriel, v.EstPrincipal, v.EstActif, v.CreeLe, v.IdIdentite"),

        Poser("Client", $"""
            {Numeroter("Client", "Client")}
            {CodesDe("Civilite", "ref.Civilite")} {CodesDe("Groupe", "fac.GroupeClient")} {CodesDe("ModePaiement", "fac.ModePaiement")}
            UPDATE l SET IdIdentite = t.IdIdentite FROM #jClient AS l LEFT JOIN fac.Client AS t ON t.Id = l.Id;
            {Nommer("Client", "Nom", ColonnesClient, "CASE WHEN Civilite IN ('MR', 'MME', 'MLLE', 'ME') THEN N'Physique' ELSE N'Morale' END")}
            UPDATE t SET Abrege = l.Abrege, NumeroCompte = ISNULL(l.NumeroCompte, l.Id), CompteCollectif = l.CompteCollectif, TypeClient = ISNULL(NULLIF(l.Type, ''), N'D'), Statut = NULLIF(l.Statut, ''), GroupeClient = l.Groupe,
                ModePaiement = l.ModePaiement, SeuilCompte = l.SeuilCompte, MontantReport = l.MontantReport, DateReport = l.DateReport, EstAssujettiTva = ISNULL(l.AssujettiTva, 1), AvecReleveFacture = ISNULL(l.ReleveFacture, 0),
                EstComptePc = ISNULL(l.EstComptePc, 0), EstCompteWeb = ISNULL(l.EstCompteWeb, 0), Courriel = l.Email, Telephone = l.Telephone, TelephonePortable = l.TelephonePortable, Fax = l.Fax, Siret = l.Siret,
                TvaIntracommunautaire = l.TvaIntracommunautaire, CodeGreffe = l.CodeGreffe, EtatEdi = l.EtatEdi, NumeroEdi = l.NumeroEdi, DateEdi = l.DateEdi, BlocNotes = l.BlocNotes, ModifieLe = l.DateDerniereModification,
                IdCompte = l.IdCompteRattachement
            FROM fac.Client AS t JOIN #jClient AS l ON l.Id = t.Id;
            SET IDENTITY_INSERT fac.Client ON;
            INSERT INTO fac.Client (Id, Abrege, IdIdentite, NumeroCompte, CompteCollectif, TypeClient, Statut, GroupeClient, ModePaiement, SeuilCompte, MontantReport, DateReport, EstAssujettiTva, AvecReleveFacture, EstComptePc,
                EstCompteWeb, Courriel, Telephone, TelephonePortable, Fax, Siret, TvaIntracommunautaire, CodeGreffe, EtatEdi, NumeroEdi, DateEdi, BlocNotes, ModifieLe, IdCompte, EstDoublon)
            SELECT l.Id, l.Abrege, l.IdIdentite, ISNULL(l.NumeroCompte, l.Id), l.CompteCollectif, ISNULL(NULLIF(l.Type, ''), N'D'), NULLIF(l.Statut, ''), l.Groupe, l.ModePaiement, l.SeuilCompte, l.MontantReport, l.DateReport,
                ISNULL(l.AssujettiTva, 1), ISNULL(l.ReleveFacture, 0), ISNULL(l.EstComptePc, 0), ISNULL(l.EstCompteWeb, 0), l.Email, l.Telephone, l.TelephonePortable, l.Fax, l.Siret, l.TvaIntracommunautaire, l.CodeGreffe,
                l.EtatEdi, l.NumeroEdi, l.DateEdi, l.BlocNotes, l.DateDerniereModification, l.IdCompteRattachement,
                CASE WHEN EXISTS (SELECT 1 FROM fac.Client AS d WHERE d.Abrege = l.Abrege) OR EXISTS (SELECT 1 FROM #jClient AS d WHERE d.Abrege = l.Abrege AND d.Id < l.Id) THEN 1 ELSE 0 END
            FROM #jClient AS l WHERE NOT EXISTS (SELECT 1 FROM fac.Client AS t WHERE t.Id = l.Id);
            SET IDENTITY_INSERT fac.Client OFF;
            """),

        Poser("ClientAdresse", $"""
            {Numeroter("ClientAdresse", "ClientAdresse")}
            {CodesDe("Pays", "ref.Pays", "ClientAdresse")}
            {Adresser("ClientAdresse", "Pays")}
            UPDATE t SET IdClient = l.IdClient, IdAdresse = l.IdAdresse, TypeAdresse = l.TypeAdresse, EstParDefaut = ISNULL(l.ParDefaut, 0) FROM fac.ClientAdresse AS t JOIN #jClientAdresse AS l ON l.Id = t.Id;
            SET IDENTITY_INSERT fac.ClientAdresse ON;
            INSERT INTO fac.ClientAdresse (Id, IdClient, IdAdresse, TypeAdresse, EstParDefaut) SELECT l.Id, l.IdClient, l.IdAdresse, l.TypeAdresse, ISNULL(l.ParDefaut, 0)
            FROM #jClientAdresse AS l WHERE NOT EXISTS (SELECT 1 FROM fac.ClientAdresse AS t WHERE t.Id = l.Id);
            SET IDENTITY_INSERT fac.ClientAdresse OFF;
            """),

        Poser("Payeur", $"""
            {Numeroter("Payeur", "Payeur")}
            UPDATE l SET IdIdentite = t.IdIdentite FROM #jPayeur AS l LEFT JOIN fac.Payeur AS t ON t.Id = l.Id;
            {Nommer("Payeur", "Libelle", "Libelle", "N'Morale'")}
            {Adresser("Payeur", "NULL")}
            UPDATE t SET IdClient = l.IdClient, Abrege = ISNULL(l.Abrege, ''), IdAdresse = l.IdAdresse, IdMandataireJudiciaire = l.IdMandataireJudiciaire, Courriel = l.Courriel, EstPrincipal = ISNULL(l.EstPrincipal, 0),
                EstActif = ISNULL(l.EstActif, 1), CreeLe = ISNULL(l.CreeLe, '20000101') FROM fac.Payeur AS t JOIN #jPayeur AS l ON l.Id = t.Id;
            SET IDENTITY_INSERT fac.Payeur ON;
            INSERT INTO fac.Payeur (Id, IdClient, Abrege, IdIdentite, IdAdresse, IdMandataireJudiciaire, Courriel, EstPrincipal, EstActif, CreeLe)
            SELECT l.Id, l.IdClient, ISNULL(l.Abrege, ''), l.IdIdentite, l.IdAdresse, l.IdMandataireJudiciaire, l.Courriel, ISNULL(l.EstPrincipal, 0), ISNULL(l.EstActif, 1), ISNULL(l.CreeLe, '20000101')
            FROM #jPayeur AS l WHERE NOT EXISTS (SELECT 1 FROM fac.Payeur AS t WHERE t.Id = l.Id);
            SET IDENTITY_INSERT fac.Payeur OFF;
            """),
    ];

    /// <summary>La vue d'un role, ses colonnes toutes facultatives : ce que le jeu ne dit pas est NULL dans « inserted ».</summary>
    private static string Vue(string jeu, string vue, string colonnes)
        => $"IF OBJECT_ID(N'fac.{vue}') IS NOT NULL AND OBJECT_ID(N'jeu.{jeu}') IS NULL EXEC (N'CREATE VIEW jeu.{jeu} AS SELECT v.Id + 0 AS Id, {colonnes} FROM (SELECT 1 AS u) AS u LEFT JOIN fac.{vue} AS v ON 1 = 1 WHERE v.Id IS NOT NULL');";

    /// <summary>Le declencheur d'une de ces vues : « inserted » dans #j&lt;vue&gt;, puis <paramref name="corps"/>.</summary>
    private static string Poser(string jeu, string corps) => Declencheur("Poser" + jeu, jeu, "INSERT, UPDATE", $"SELECT * INTO #j{jeu} FROM inserted; {corps}");

    private static string Numeroter(string jeu, string table)
        => $"DECLARE @n int = (SELECT ISNULL(MAX(Id), 0) FROM fac.{table}); UPDATE #j{jeu} SET @n = Id = @n + 1 WHERE Id IS NULL;";

    private static string CodesDe(string colonne, string liste, string jeu = "Client") => $"""
        UPDATE #j{jeu} SET {colonne} = NULL WHERE {colonne} = '';
        INSERT INTO {liste} (Code, EstActif) SELECT DISTINCT l.{colonne}, 0 FROM #j{jeu} AS l WHERE l.{colonne} IS NOT NULL AND NOT EXISTS (SELECT 1 FROM {liste} AS c WHERE c.Code = l.{colonne});
        """;

    /// <summary>Son nom : l'identite du role deja pose est corrigee, un role neuf gagne la sienne et sa personne.</summary>
    private static string Nommer(string jeu, string nom, string colonnes, string nature)
    {
        var lues = colonnes.Split(", ");
        string EnTable(string c) => c == nom ? "Denomination" : c == "Siren" ? "SirenDeclare" : c;
        string Lue(string c) => c == nom ? $"ISNULL({c}, '')" : c;
        return $"""
            UPDATE i SET {string.Join(", ", lues.Select(c => $"{EnTable(c)} = {Lue(c).Replace(c, "l." + c, StringComparison.Ordinal)}"))} FROM rcs.Identite AS i JOIN #j{jeu} AS l ON l.IdIdentite = i.Id;
            DECLARE @q int = (SELECT MIN(v.Id) FROM (SELECT MIN(Id) AS Id FROM rcs.Personne UNION ALL SELECT MIN(Id) FROM rcs.Identite UNION ALL SELECT -1000000) AS v), @avant int;
            SET @avant = @q;
            UPDATE #j{jeu} SET @q = IdIdentite = @q - 1 WHERE IdIdentite IS NULL;
            SET IDENTITY_INSERT rcs.Personne ON;
            INSERT INTO rcs.Personne (Id, Nature, EstEntreprise) SELECT IdIdentite, {nature}, 0 FROM #j{jeu} WHERE IdIdentite < @avant;
            SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON;
            INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, {string.Join(", ", lues.Select(EnTable))}) SELECT IdIdentite, IdIdentite, 1, {string.Join(", ", lues.Select(Lue))} FROM #j{jeu} WHERE IdIdentite < @avant;
            SET IDENTITY_INSERT rcs.Identite OFF;
            """;
    }

    /// <summary>Son adresse : la partagee, si elle est posee ; sinon une ligne a son texte. Une ligne corrigee sans changer de texte garde la sienne.</summary>
    private static string Adresser(string jeu, string pays)
    {
        var (vue, texte) = jeu == "Payeur" ? ("PayeurNomme", "") : ("AdresseDeClient", " AND ISNULL(v.Pays, '') = ISNULL(l.Pays, '')");
        return $"""
            UPDATE l SET IdAdresse = NULL FROM #j{jeu} AS l WHERE NOT EXISTS (SELECT 1 FROM rcs.Adresse AS a WHERE a.Id = l.IdAdresse) OR EXISTS (SELECT 1 FROM fac.{vue} AS v WHERE v.Id = l.Id AND v.IdAdresse = l.IdAdresse
                AND NOT (ISNULL(v.LigneAdresse, '') = ISNULL(l.LigneAdresse, '') AND ISNULL(v.SuiteAdresse, '') = ISNULL(l.SuiteAdresse, '') AND ISNULL(v.CodePostal, '') = ISNULL(l.CodePostal, '') AND ISNULL(v.Localite, '') = ISNULL(l.Localite, ''){texte}));
            DECLARE @a int = (SELECT ISNULL(MIN(Id), 0) FROM rcs.Adresse); SET @a = IIF(@a > -1000000, -1000000, @a); DECLARE @premiere int = @a;
            UPDATE #j{jeu} SET @a = IdAdresse = @a - 1 WHERE IdAdresse IS NULL{(jeu == "Payeur" ? " AND CONCAT(LigneAdresse, SuiteAdresse, CodePostal, Localite) <> ''" : "")};
            SET IDENTITY_INSERT rcs.Adresse ON;
            INSERT INTO rcs.Adresse (Id, NomVoie, SuiteAdresse, CodePostal, Localite, Pays) SELECT IdAdresse, NULLIF(NULLIF(LigneAdresse, ''), '.'), SuiteAdresse, CodePostal, Localite, {pays} FROM #j{jeu} WHERE IdAdresse < @premiere;
            SET IDENTITY_INSERT rcs.Adresse OFF;
            """;
    }
}
