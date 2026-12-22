using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Repetition;

// Banc du jeu propre a une copie de travail (Outils/Repetition/JeuDeCopie.cs ; conv-3057, 22/12/2026).
// La panne : une copie de travail a joue PCOL-002 sur la base de developpement partagee 1 h 30 avant que son code n'entre dans main. La table des
// audiences y a perdu une colonne que le serveur partage lisait encore : « Audiences du jour » repondait 500 chez tout le monde. Le texte de la
// migration a change ensuite : la base partagee refusait toutes les suivantes.
//
// Trois bases jetables tiennent lieu de jeu partage (la copie V2, la base V3, la base commune), avec les vraies migrations du depot ; deux
// migrations d'essai s'y ajoutent, comme dans une copie de travail.
//  1. Ce qui retire : DROP TABLE, DROP COLUMN, sp_rename, ALTER SCHEMA ; pas une table temporaire, ni un commentaire, ni un ajout.
//  2. Contre-epreuve : jouee sur le jeu partage, la migration qui retire casse la lecture du code en place.
//  3. Une migration qui ajoute se joue sur le jeu partage, comme avant : aucune base de plus.
//  4. Une migration qui retire donne a la copie SON jeu : la base partagee garde sa colonne et son journal, le catalogue du jeu propre nomme ses
//     bases, et la migration s'y joue.
//  5. Le meme jeu ressert ; un brouillon recrit en refait un neuf, au lieu d'etre refuse.
//  6. Une fois la migration jouee sur le jeu partage (par le dossier principal), la copie y revient et son jeu disparait.
//  7. Une base plus avancee que le code qui l'ouvre est dite.
//  8. Un brouillon deja joue sur la base partagee (BrouillonJoue.cs) : rien a jouer, rien ne bouge ; une migration a jouer et la meme structure,
//     l'empreinte est mise d'accord et la migration passe ; une autre structure, rien n'est ecrit et l'ecart est nomme.

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
var echecs = 0;
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs++;
}
string Chaine(string nom) => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = nom }.ConnectionString;
async Task Executer(string nom, string sql)
{
    await using var cn = new SqlConnection(Chaine(nom));
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
    await cmd.ExecuteNonQueryAsync();
}
async Task<string?> Lire(string nom, string sql)
{
    await using var cn = new SqlConnection(Chaine(nom));
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
    return Convert.ToString(await cmd.ExecuteScalarAsync());
}
// La lecture du code en place : elle demande la colonne LibelleEcran, comme LectureAudiences avant PCOL-002.
async Task<string> LectureDuCodeEnPlace(string nom)
{
    try { return await Lire(nom, "SELECT LibelleEcran FROM ess.Chambre WHERE Code = 'A'") ?? ""; }
    catch (SqlException e) { return "erreur : " + e.Message; }
}

// --- 1. Ce qui retire --------------------------------------------------------------------
foreach (var (sql, attendu) in new[]
{
    ("DROP TABLE pcol.Audience, pcol.Chambre;", true), ("ALTER TABLE soc.Compte DROP COLUMN Nom;", true), ("EXEC sp_rename 'soc.Compte.Nom', 'NomUsage', 'COLUMN';", true),
    ("ALTER SCHEMA arc TRANSFER soc.Compte;", true), ("drop\n  view soc.VueCompte;", true),
    ("CREATE TABLE soc.Neuve (Id int);", false), ("SELECT 1 AS N INTO #t; DROP TABLE #t;", false), ("DROP TABLE IF EXISTS #t;", false),
    ("-- DROP TABLE soc.Compte : jamais\nCREATE INDEX IX ON soc.Compte (Nom);", false), ("/* DROP TABLE\n soc.Compte */ SELECT 1;", false),
    ("ALTER TABLE soc.Compte DROP CONSTRAINT DF_Compte_Nom;", false),
})
    Exiger(JeuDeCopie.Retire(sql) == attendu, $"{(attendu ? "retire" : "ne retire rien")} : {sql.ReplaceLineEndings(" ")}");

var dossier = Path.Combine(Path.GetTempPath(), "rigv3-banc-jeu-" + Guid.NewGuid().ToString("N")[..8]);
var fichier = Path.Combine(dossier, "donnees-dev-copie.json");
var (enPlace, copieDeTravail) = (Path.Combine(dossier, "main"), Path.Combine(dossier, "copie"));
void Migration(string ou, string nom, string sql) => File.WriteAllText(Path.Combine(ou, nom + ".sql"), sql);
DonneesDev? propre = null;
try
{
    foreach (var d in new[] { enPlace, copieDeTravail })
    {
        Directory.CreateDirectory(d);
        foreach (var f in Directory.GetFiles(Path.Combine(racine, "Base", "migrations"), "*.sql")) File.Copy(f, Path.Combine(d, Path.GetFileName(f)));
        Migration(d, "ESS-001_chambres", "CREATE TABLE ess.Chambre (Code varchar(5) NOT NULL CONSTRAINT PK_Chambre PRIMARY KEY, LibelleEcran nvarchar(50) NOT NULL);\nINSERT ess.Chambre VALUES ('A', N'Chambre A');");
    }
    await using var copie = await BaseJetable.CreerAsync("JeuPartageV2");
    await using var v3 = await BaseJetable.CreerAsync("JeuPartageV3");
    await using var commune = await BaseJetable.CreerAsync("JeuPartageCommune");
    await Migrateur.AppliquerAsync(v3.Connexion, enPlace);
    await Migrateur.AppliquerAsync(commune.Connexion, enPlace);
    await Executer(commune.Nom, $"INSERT soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe) " +
                                $"VALUES ('9999', 'BANC', '.', '{copie.Nom}', '{v3.Nom}', SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());");
    await Executer(v3.Nom, $"INSERT imp.Import (Mode, BaseV2, ServeurV2, Domaines, Lanceur, Etat) VALUES (N'Import', N'{copie.Nom}', N'.', N'', N'banc', N'Fini');");
    var partage = new DonneesDev(new SqlConnectionStringBuilder(v3.Connexion).DataSource, copie.Nom, v3.Nom, commune.Nom, "9999", "BANC", "agent.banc", "Agent Banc", "banc", null, DateTime.Now, null);
    var notes = new List<string>();
    async Task<DonneesDev?> Choisir()
    {
        notes.Clear();
        return await JeuDeCopie.ChoisirAsync(partage, copieDeTravail, fichier, notes.Add, default);
    }
    async Task<IReadOnlyList<string>> Journal(string nom) => await Migrateur.JoueesAsync(Chaine(nom));

    // --- 3. Une migration qui ajoute ---------------------------------------------------------
    Migration(copieDeTravail, "ESS-002_horaires", "-- apres: ESS-001\nCREATE TABLE ess.Horaire (Id int NOT NULL CONSTRAINT PK_Horaire PRIMARY KEY);");
    Exiger(await Choisir() is null && !File.Exists(fichier) && notes.Count == 0, "une migration qui ajoute : le jeu partage sert, aucune base de plus");

    // --- 4. Une migration qui retire ---------------------------------------------------------
    const string Renomme = "-- apres: ESS-002\nSELECT * INTO #EssChambre FROM ess.Chambre;\nDROP TABLE ess.Chambre;\nCREATE TABLE ess.Chambre (Code varchar(5) NOT NULL CONSTRAINT PK_Chambre PRIMARY KEY, Libelle nvarchar(50) NOT NULL);\n" +
                           "INSERT ess.Chambre SELECT Code, LibelleEcran FROM #EssChambre;";
    Migration(copieDeTravail, "ESS-003_modele-cible", Renomme);
    var chrono = System.Diagnostics.Stopwatch.StartNew();
    propre = await Choisir();
    chrono.Stop();
    Exiger(propre is not null && File.Exists(fichier) && PreparationDonneesDev.Lire(fichier) == propre && new[] { propre!.Copie, propre.BaseV3, propre.Commune }.Intersect([copie.Nom, v3.Nom, commune.Nom]).Count() == 0
           && notes.Any(n => n.Contains("ESS-003_modele-cible", StringComparison.Ordinal)),
        $"une migration qui retire : la copie recoit son jeu en {chrono.Elapsed.TotalSeconds:0} s, et c'est dit ({string.Join(" ; ", notes)})");
    if (propre is not null)
    {
        var catalogue = await Lire(propre.Commune, "SELECT BaseV2 + ' ' + BaseV3 FROM soc.Greffe WHERE CodeGreffe = '9999'");
        var import = await Lire(propre.BaseV3, "SELECT TOP (1) BaseV2 FROM imp.Import");
        Exiger(catalogue == $"{propre.Copie} {propre.BaseV3}" && import == propre.Copie, $"son catalogue et son journal d'import nomment ses bases, pas les partagees ({catalogue} ; {import})");
        await PreparationDonneesDev.MettreAJourAsync(Chaine(propre.Copie), Chaine(propre.BaseV3), Chaine(propre.Commune), copieDeTravail, notes.Add, default);
        Exiger((await Journal(propre.BaseV3)).Contains("ESS-003_modele-cible") && await Lire(propre.BaseV3, "SELECT Libelle FROM ess.Chambre") == "Chambre A", "la migration se joue sur le jeu de la copie, avec ses lignes");
        Exiger(!(await Journal(v3.Nom)).Contains("ESS-003_modele-cible") && await LectureDuCodeEnPlace(v3.Nom) == "Chambre A", $"la base partagee n'a pas bouge : le code en place y lit toujours « {await LectureDuCodeEnPlace(v3.Nom)} »");

        // --- 5. Le meme jeu, puis un brouillon recrit --------------------------------------------
        Exiger(await Choisir() == propre, "un second appel reprend le meme jeu");
        Migration(copieDeTravail, "ESS-003_modele-cible", Renomme + "\nALTER TABLE ess.Chambre ADD Ordre int NULL;");
        var avant = propre;
        propre = await Choisir();
        Exiger(propre is not null && propre.BaseV3 != avant.BaseV3 && !await BaseJetable.ExisteAsync(avant.BaseV3) && !await BaseJetable.ExisteAsync(avant.Copie) && !await BaseJetable.ExisteAsync(avant.Commune),
            $"un brouillon recrit apres avoir ete joue : un jeu neuf, l'ancien supprime ({string.Join(" ; ", notes)})");
    }

    // --- 2. Contre-epreuve et 6. retour au jeu partage ---------------------------------------
    notes.Clear();
    await PreparationDonneesDev.MettreAJourAsync(copie.Connexion, v3.Connexion, commune.Connexion, copieDeTravail, notes.Add, default);
    var panne = await LectureDuCodeEnPlace(v3.Nom);
    Exiger(panne.Contains("LibelleEcran", StringComparison.Ordinal) && panne.StartsWith("erreur", StringComparison.Ordinal), $"contre-epreuve : jouee sur la base partagee, elle casse le code en place ({panne})");
    var parti = propre;
    propre = await Choisir();
    Exiger(propre is null && !File.Exists(fichier) && (parti is null || !await BaseJetable.ExisteAsync(parti.BaseV3)), "la base partagee l'a recue du dossier principal : la copie y revient, son jeu est supprime");

    // --- 7. La base est en avance sur le code ------------------------------------------------
    notes.Clear();
    await PreparationDonneesDev.MettreAJourAsync(copie.Connexion, v3.Connexion, commune.Connexion, enPlace, notes.Add, default);
    Exiger(notes.Any(n => n.StartsWith("ATTENTION", StringComparison.Ordinal) && n.Contains("ESS-003_modele-cible", StringComparison.Ordinal) && n.Contains("en avance", StringComparison.Ordinal)),
        $"un code plus ancien que la base est dit ({string.Join(" ; ", notes)})");

    // --- 8. Un brouillon deja joue sur la base partagee --------------------------------------
    async Task<string?> Raccorder()
    {
        notes.Clear();
        await BrouillonJoue.RaccorderAsync(v3.Connexion, copieDeTravail, notes.Add, default);
        return await Lire(v3.Nom, "SELECT Empreinte FROM rigv3.Migration WHERE Id = 'ESS-003_modele-cible'");
    }
    var brouillon = (await Migrateur.EmpreintesAsync(v3.Connexion))["ESS-003_modele-cible"];
    Migration(copieDeTravail, "ESS-003_modele-cible", "-- la meme, mieux dite\n" + Renomme + "\nALTER TABLE ess.Chambre ADD Ordre int NULL;");
    Exiger(await Raccorder() == brouillon && notes.Count == 0, "un brouillon joue, rien a jouer : le journal ne bouge pas");
    Migration(copieDeTravail, "ESS-004_suite", "-- apres: ESS-003\nCREATE TABLE ess.Suite (Id int NOT NULL CONSTRAINT PK_Suite PRIMARY KEY);");
    string refus;
    try { await Migrateur.AppliquerAsync(v3.Connexion, copieDeTravail); refus = ""; } catch (ErreurMigration e) { refus = e.Message; }
    var accordee = await Raccorder();
    IReadOnlyList<string> suite;
    try { suite = (await Migrateur.AppliquerAsync(v3.Connexion, copieDeTravail)).Jouees; } catch (ErreurMigration) { suite = []; }
    Exiger(refus.Contains("a change depuis", StringComparison.Ordinal) && accordee != brouillon && suite is ["ESS-004_suite"], $"une migration a jouer, refusee avant ; la meme structure : empreinte d'accord, elle passe ({string.Join(" ; ", notes)})");
    Migration(copieDeTravail, "ESS-003_modele-cible", Renomme + "\nALTER TABLE ess.Chambre ADD Rang int NULL;");
    Migration(copieDeTravail, "ESS-005_encore", "-- apres: ESS-004\nCREATE TABLE ess.Encore (Id int NOT NULL CONSTRAINT PK_Encore PRIMARY KEY);");
    Exiger(await Raccorder() == accordee && notes is [var ecart] && ecart.StartsWith("ATTENTION", StringComparison.Ordinal) && ecart.Contains("ess.Chambre.Rang", StringComparison.Ordinal) && ecart.Contains("ess.Chambre.Ordre", StringComparison.Ordinal),
        $"une autre structure : rien n'est ecrit, l'ecart est nomme ({string.Join(" ; ", notes)})");
}
finally
{
    if (propre is not null) await JeuDeCopie.SupprimerAsync(propre, fichier);
    try { Directory.Delete(dossier, recursive: true); } catch (IOException) { }
}
Console.WriteLine(echecs == 0 ? "JeuDeCopieCheck : VERT" : $"JeuDeCopieCheck : ROUGE ({echecs} echec(s))");
return echecs == 0 ? 0 : 1;
