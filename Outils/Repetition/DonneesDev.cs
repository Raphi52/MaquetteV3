using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Outils.Copie;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Repetition;

/// <summary>L'import a sens unique n'a pas rempli les tables neuves : un serveur de ce code y lirait du vide. Code de sortie 3 de la commande « donnees-dev » ;
/// donnees-dev.ps1 laisse alors en place le serveur qui tourne.</summary>
public sealed class ImportRefuse(string message) : Exception(message);

/// <summary>Ce que la preparation des donnees de developpement fait (commande « donnees-dev »).</summary>
public sealed record OptionsDonneesDev
{
    /// <summary>La base V2 lue (SELECT seul) : RIG_DEV sur SQL-DEV\DEV par defaut.</summary>
    public required string Source { get; init; }
    /// <summary>Une source hors de ce poste : son nom de base, l'accord donne pour CETTE base.</summary>
    public string? Accord { get; init; }
    /// <summary>Copie reduite et fermee sur ses cles (200 et l'elargissement : 24 min pour RIG_DEV le 29/11/2026 ; les tables du socle, elles, sont copiees en entier).</summary>
    public long? MaxLignes { get; init; } = 200;
    /// <summary>Le code du greffe inscrit au catalogue : 3801 (Grenoble) pour RIG_DEV, celui de ses agents.</summary>
    public string Greffe { get; init; } = "3801";
    public required string DossierRapport { get; init; }
    public required string DossierMigrations { get; init; }
    /// <summary>Le fichier qui dit quelles bases servent (relu par donnees-dev.ps1).</summary>
    public required string Fichier { get; init; }
    /// <summary>Le fichier du jeu a part de la copie de travail qui appelle (JeuDeCopie.cs) ; null : le dossier principal, qui migre le jeu partage.</summary>
    public string? FichierCopie { get; init; }
    /// <summary>Refaire les bases meme si celles du fichier sont la (les anciennes sont supprimees APRES la reussite).</summary>
    public bool Refaire { get; init; }
    /// <summary>Completer les bases en place meme si elles ont deja l'elargissement du jour ; un echec est alors une erreur, pas un avertissement.</summary>
    public bool Completer { get; init; }
    /// <summary>Jouer ce complement puis l'annuler (OptionsCompleter.Essai).</summary>
    public bool Essai { get; init; }
    /// <summary>Exiger les parametres LRAR et INPI de la copie commune (REC-016).</summary>
    public bool Echanges { get; init; }
    /// <summary>Le dossier des gabarits REDA que le transfert reprend (OptionsTransfert.DossierGabaritsReda) ; null : non repris.</summary>
    public string? DossierGabaritsReda { get; init; }
    public TextWriter? Sortie { get; init; }
}

/// <summary>Les bases de developpement pretes, et l'agent sous lequel l'app les ouvre. Ecrit dans
/// <see cref="OptionsDonneesDev.Fichier"/>, relu par donnees-dev.ps1 pour lancer le serveur et poser les variables de l'app.</summary>
/// <param name="Serveur">Le serveur SQL de ce poste (Docker), tel que le catalogue l'ecrit (Data Source).</param>
/// <param name="Commune">La base commune du serveur V3 (ConnectionStrings:RigV3) : le catalogue y porte le greffe.</param>
/// <param name="Compte">Le compte de l'agent, tel que RIG_DEV l'ecrit : RIGV3_COMPTE, ecoute par un serveur en Development seulement.</param>
public sealed record DonneesDev(
    string Serveur, string Copie, string BaseV3, string Commune, string Greffe, string NomGreffe,
    string Compte, string NomAgent, string Source, long? MaxLignes, DateTime PrepareesLe, string? Rapport)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
}

/// <summary>
/// LES DONNEES DE DEVELOPPEMENT : l'app branchee sur une copie de RIG_DEV TELLE QUELLE au lieu de Metier/JeuDemo.cs.
///  1. La repetition du transfert, gardee (<see cref="Repetition.RepeterAsync"/>) : copie de la source telle quelle sur ce poste
///     (la source est LUE ; vrais noms, vrais documents), puis le transfert dans une base V3 neuve (comptes, droits,
///     reglages, compteurs : les reprises de la phase 1) et le controle des deux bases.
///  2. La base commune du serveur, a jour des migrations, et le greffe inscrit a son catalogue (SOC-007) : serveur local,
///     base V2 = la copie, base V3 = la base transferee.
///  3. L'agent : un compte actif de la base V3, administrateur d'Amitel, avec un service et des roles (les quatre controles
///     de SOC-001), qui gere les droits si possible (ecran « Comptes des agents »). La session Windows du poste n'est pas
///     forcement un tel compte de RIG_DEV : l'app l'ouvre donc par RIGV3_COMPTE (serveur en Development).
///     Il est aussi inscrit dans la base commune, ou les routes communes (aiguillage, supervision) le jugent.
///  4. Le fichier <see cref="OptionsDonneesDev.Fichier"/>. Les bases d'une preparation precedente sont supprimees APRES la
///     reussite : un echec laisse l'ancien jeu en service.
///  5. Les modeles de courriel du greffe (<see cref="ReprendreCourrielsAsync"/>, plan « RIG v3 complet », lot 20, 28/11/2026) : ni le
///     transfert ni ses reprises ne les copient (RepriseCourriels n'etait appelee que par son banc, tests/SocleCourrielsCheck), la
///     messagerie de la copie n'en avait donc aucun. Ils sont repris de la copie, avec leurs listes de diffusion.
///  6. L'import a sens unique (<see cref="ImporterAsync"/>, lot 3 du plan-ed72ac5b), EN PLUS du transfert : les domaines du modele neuf que
///     la base V3 n'a pas encore recus y sont importes depuis la copie, au fil des lots qui les declarent ; jamais refaits. Les tables deja importees
///     recoivent les lignes que le complement a ajoutees a la copie. Un refus arrete la preparation (<see cref="ImportRefuse"/>).
/// Deja pretes (fichier lu, ses trois bases presentes) et sans <see cref="OptionsDonneesDev.Refaire"/> : rien n'est refait. La base V3 et la
/// base commune recoivent les migrations ecrites depuis (<see cref="MettreAJourAsync"/>) ; les modeles de courriel d'un jeu prepare avant
/// le lot 20 (sa base V3 n'a aucun modele de la V2) sont repris une fois. Et quand
/// <see cref="PreparationDonneesDev.Elargissement"/> a change depuis : les lignes qu'il demande en plus sont AJOUTEES aux deux bases en place
/// (CompleterCopie.cs), sans rien y modifier ; la source injoignable, le jeu en place sert tel quel, et c'est dit.
/// Tout s'ecrit sur le serveur des bancs de ce poste (<see cref="BaseJetable.ExigerServeurLocal"/>), jamais ailleurs.
/// </summary>
public static partial class PreparationDonneesDev
{
    /// <summary>Le fichier par defaut : %LOCALAPPDATA%\RigV3\donnees-dev.json (un reglage du poste, pas du depot).</summary>
    public static string FichierParDefaut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");

    /// <summary>Prefixe de la base commune : celui des bases de repetition, que « supprimer » accepte.</summary>
    public const string PrefixeCommune = "rigv3_rep_dev_commun_";

    public static async Task<DonneesDev> PreparerAsync(OptionsDonneesDev o, CancellationToken ct = default)
    {
        void Noter(string ligne) => o.Sortie?.WriteLine($"{DateTime.Now:HH:mm:ss} {ligne}");
        var serveur = BaseJetable.ServeurDesBancs();
        var chaine = (string nom) => new SqlConnectionStringBuilder(serveur) { InitialCatalog = nom }.ConnectionString;
        // Export de test facultatif, indépendant de la copie commune REC-016. Aucune lecture au démarrage sans export.
        async Task ReprendreDepotsAsync(string baseV3, string greffe)
        {
            var racine = Environment.GetEnvironmentVariable("RIGV3_PIECES_DEPOT");
            if (o.Essai || string.IsNullOrWhiteSpace(racine)) return;
            if (greffe != o.Greffe) throw new InvalidOperationException($"Le jeu appartient au greffe {greffe}, pas au greffe {o.Greffe}.");
            await using var v3 = new SqlConnection(chaine(baseV3));
            await v3.OpenAsync(ct);
            try
            {
                var bilan = await ReprisePiecesDepot.ReprendreAsync(v3, greffe, racine, ct);
                Noter($"DEPOT {greffe} : {bilan.Ajoutees} PDF ajoutés, {bilan.DejaPresentes} déjà en V3, {bilan.Absentes} absents.");
            }
            catch (Exception e) when (e is InvalidDataException or PdfSharp.Pdf.IO.PdfReaderException)
            {
                throw new InvalidOperationException($"Export DEPOT du greffe {greffe} refusé : {e.Message}", e);
            }
        }
        var precedentes = Lire(o.Fichier);
        if (precedentes is not null && !o.Refaire)
        {
            var manque = await BaseManquanteAsync(serveur, precedentes, ct);
            if (manque is null)
            {
                if (o.Echanges && precedentes.Greffe != o.Greffe)
                    throw new InvalidOperationException($"REC-016 : le jeu appartient au greffe {precedentes.Greffe}, pas au greffe {o.Greffe}.");
                Noter($"donnees de developpement deja pretes ({precedentes.PrepareesLe:dd/MM/yyyy HH:mm}) : {precedentes.BaseV3}, agent {precedentes.Compte} ; --refaire pour les refaire");
                // Une copie de travail dont une migration retire ou renomme : son jeu a part, le partage reste lisible par tous (JeuDeCopie.cs).
                if (!o.Essai && o.FichierCopie is { } aPart && await JeuDeCopie.ChoisirAsync(precedentes, o.DossierMigrations, aPart, Noter, ct) is { } propre) precedentes = propre;
                // Le dossier principal fait foi : un brouillon qu'une copie de travail a joue sur le jeu partage ne bloque pas les suivantes (BrouillonJoue.cs).
                if (!o.Essai && o.FichierCopie is null)
                    foreach (var nom in new[] { precedentes.Commune, precedentes.BaseV3 }) await BrouillonJoue.RaccorderAsync(chaine(nom), o.DossierMigrations, Noter, ct);
                if (!o.Essai) await MettreAJourAsync(chaine(precedentes.Copie), chaine(precedentes.BaseV3), chaine(precedentes.Commune), o.DossierMigrations, Noter, ct);
                if (!o.Essai) await ReprendreModelesLotUnAsync(chaine(precedentes.Copie), chaine(precedentes.BaseV3), Noter, ct);
                if (!o.Essai) await ReprendreFichierPostalAsync(o.Source, chaine(precedentes.BaseV3), Noter, ct);
                if (o.Echanges)
                {
                    await using var v3 = new SqlConnection(chaine(precedentes.BaseV3));
                    await v3.OpenAsync(ct);
                    if (!o.Essai)
                    {
                        var jeu = await RepriseCommune.PreparerEchangesAsync(o.Greffe, ct);
                        await RepriseCommune.ReprendreEchangesAsync(jeu, v3, "donnees-dev --echanges", ct);
                    }
                    var relues = await LectureCommune.ParametresEchangesAsync(v3, o.Greffe, ct);
                    Noter($"REC-016 : {relues.Rows.Count} parametres LRAR et INPI relus en V3 pour le greffe {o.Greffe}");
                }
                // La copie (la base V2 du greffe en dev) hors ligne : la V3 vit sans elle, le jeu en place sert. Les deux etapes qui suivent
                // la LISENT (modeles de courriel, complement) : sautees et dites. Mesure le 19/12/2026 (lot 7 du plan-72560f4a, repetition
                // du jour J sans la V2) : copie OFFLINE -> « Cannot open database ... Login failed », code 1, et verifier-copie.ps1 s'arretait.
                if (await InjoignableAsync(chaine(precedentes.Copie), ct) is { } motif)
                {
                    if (await MoteurImport.JamaisImporteesAsync(chaine(precedentes.BaseV3), ct) is { Count: > 0 } vides)
                        throw new ImportRefuse($"copie V2 {precedentes.Copie} injoignable ({motif}), et {vides.Count} table(s) neuve(s) n'en ont jamais ete remplies : {string.Join(", ", vides)}");
                    Noter($"ATTENTION : copie V2 {precedentes.Copie} injoignable ({motif}) : modeles de courriel et complement sautes ; le jeu en place sert tel quel");
                }
                else
                {
                    // 5. Un jeu prepare avant le lot 20 : ses modeles de courriel, une fois (jamais recopies ensuite).
                    if (await ReprendreCourrielsAsync(chaine(precedentes.Copie), chaine(precedentes.BaseV3), seulementSiAbsents: true, ct) is { } bilan)
                        Noter($"modeles de courriel repris de la copie : {Bilan(bilan)}");
                    await CompleterAsync(o, precedentes, chaine(precedentes.Copie), chaine(precedentes.BaseV3), Noter, ct);
                    // 6. Les domaines du modele neuf declares depuis la preparation : importes dans la base en place, sans la refaire.
                    if (!o.Essai) await ImporterAsync(chaine(precedentes.Copie), chaine(precedentes.BaseV3), Noter, ct);
                }
                // Le complément peut lui-même ajouter des actes. L'export reste exploitable si la V2 est hors ligne.
                await ReprendreDepotsAsync(precedentes.BaseV3, precedentes.Greffe);
                return precedentes;
            }
            Noter($"la base {manque} du jeu precedent n'existe plus : le jeu est refait");
        }

        var ancienJeu = precedentes is not null && await BaseManquanteAsync(serveur, precedentes, ct) is null;
        // 1. La repetition du transfert, gardee : la copie et la base V3 servent de donnees.
        var rep = await Repetition.RepeterAsync(new OptionsRepetition
        {
            Sources = [o.Source],
            GreffeEchanges = o.Echanges ? o.Greffe : null,
            DossierGabaritsReda = o.DossierGabaritsReda,
            Accord = o.Accord,
            DossierRapport = o.DossierRapport,
            DossierMigrations = o.DossierMigrations,
            MaxLignes = o.MaxLignes,
            // Les tables que les reprises de la phase 1 lisent (comptes, droits, reglages, compteurs, categories, anciens numeros : 21 au 24/11), EN
            // ENTIER : reduites a 200 lignes, un agent perdait ses roles (HABILIT_UTILISATEUR_ROLE_USER : 2 900 lignes dans
            // RIG_DEV) et les compteurs leurs valeurs (NUMERO_METIER : 26 561). Mesure du 2026-11-24.
            // Les tables des modeles de courriel aussi (etape 5) : une liste de diffusion sans son modele serait refusee.
            // Et les parametres d'edition : une edition V2 posee par un geste en lit le sien (EditionsV2.cs, PARAMETRE_EDITION).
            TablesEntieres = [.. TablesDuSocle(), .. TablesDesCourriels, .. TablesDesEditions, .. TablesDesTarifs],
            Elargir = o.MaxLignes is null ? null : Elargissement,
            Garder = true,
            Sortie = o.Sortie,
        }, ct);
        var b = rep.Bases.Single();
        if (b.Etat != "fini" || b.Copie is null || b.BaseV3 is null)
        {
            foreach (var nom in new[] { b.BaseV3, b.Copie }.OfType<string>()) await Repetition.SupprimerAsync(chaine(nom));
            throw new InvalidOperationException($"la repetition du transfert s'est arretee ({b.Etat}) : {b.Motif}");
        }
        var commune = $"{PrefixeCommune}{DateTime.UtcNow:yyyyMMdd_HHmmss}";
        try
        {
            // 2. La base commune et le catalogue.
            await using (var master = new SqlConnection(chaine("master")))
            {
                await master.OpenAsync(ct);
                await using var cmd = new SqlCommand($"CREATE DATABASE [{commune}] COLLATE {BaseJetable.Collation};", master);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            await Migrateur.AppliquerAsync(chaine(commune), o.DossierMigrations, ct: ct);

            // 3. L'agent, lu dans la base V3 transferee.
            var (compte, nomAgent, idCompte) = await ChoisirAgentAsync(chaine(b.BaseV3), ct);
            var nomGreffe = new SqlConnectionStringBuilder(o.Source).InitialCatalog;
            await InscrireDansLaCommuneAsync(chaine(commune), o.Greffe, nomGreffe, b.Copie, b.BaseV3, idCompte, ct);
            Noter($"base commune {commune} : greffe {o.Greffe} « {nomGreffe} » au catalogue (base V3 {b.BaseV3}, base V2 {b.Copie}) ; agent {compte} ({nomAgent})");

            // 5. Les modeles de courriel du greffe.
            var courriels = await ReprendreCourrielsAsync(chaine(b.Copie), chaine(b.BaseV3), seulementSiAbsents: false, ct);
            Noter($"modeles de courriel repris de la copie : {(courriels is null ? "aucun dans la copie" : Bilan(courriels))}");
            await ReprendreModelesLotUnAsync(chaine(b.Copie), chaine(b.BaseV3), Noter, ct);
            await ReprendreFichierPostalAsync(o.Source, chaine(b.BaseV3), Noter, ct);
            if (o.MaxLignes is not null) await CompleterCopie.NoterAsync(chaine(b.Copie), Elargissement, ct);

            // 6. L'import a sens unique des domaines du modele neuf, en plus du transfert. Refuse, l'ancien jeu reste ; sans ancien jeu, celui-ci est garde (24 min
            // de copie) : l'appel suivant ne reprendra que l'import.
            ImportRefuse? refus = null;
            try { await ImporterAsync(chaine(b.Copie), chaine(b.BaseV3), Noter, ct); }
            catch (ImportRefuse e) when (!ancienJeu) { refus = e; }
            await ReprendreDepotsAsync(b.BaseV3, o.Greffe);
            // 4. Le fichier, puis l'ancien jeu supprime.
            var pretes = new DonneesDev(new SqlConnectionStringBuilder(serveur).DataSource, b.Copie, b.BaseV3, commune, o.Greffe, nomGreffe,
                compte, nomAgent, $"{new SqlConnectionStringBuilder(o.Source).DataSource} / {new SqlConnectionStringBuilder(o.Source).InitialCatalog}",
                o.MaxLignes, DateTime.Now, Directory.EnumerateFiles(o.DossierRapport, "repetition-*.md").OrderBy(f => f).LastOrDefault());
            Directory.CreateDirectory(Path.GetDirectoryName(o.Fichier)!);
            await File.WriteAllTextAsync(o.Fichier, JsonSerializer.Serialize(pretes, DonneesDev.Json), ct);
            if (precedentes is not null)
                foreach (var nom in new[] { precedentes.Commune, precedentes.BaseV3, precedentes.Copie }.Where(EstBaseDeRepetition))
                {
                    await Repetition.SupprimerAsync(chaine(nom));
                    Noter($"ancien jeu : {nom} supprimee");
                }
            return refus is null ? pretes : throw refus;
        }
        catch (Exception e) when (e is not ImportRefuse || ancienJeu)
        {
            foreach (var nom in new[] { commune, b.BaseV3, b.Copie }) await Repetition.SupprimerAsync(chaine(nom));
            throw;
        }
    }

    /// <summary>
    /// Un jeu deja pret recoit les migrations ecrites depuis sa preparation, comme la base d'un greffe a une mise a jour, puis ce que leurs
    /// colonnes attendent de la copie : le domaine et la categorie des fonctions (SOC-024, SOC-025) ; et les index des lectures de l'accueil et
    /// de la page du dossier (IndexDesLectures.cs), qu'un jeu transfere avant eux n'a pas. Les lignes en place restent, preferences des agents comprises ; un
    /// second passage n'ecrit rien. Un echec est dit et n'empeche pas d'ouvrir le jeu en place : une migration jouee est entiere ou absente.
    /// fix-ok: cause mesuree le 17/12/2026 -- rien ne jouait une migration neuve sur un jeu en place : la base V3 de dev du 01/12 en avait 29
    /// sur 34 (REC-013 a REC-016 et SOC-023 manquaient), et -Refaire, le seul chemin, perd les preferences.
    /// </summary>
    public static async Task MettreAJourAsync(string copie, string baseV3, string? commune, string dossierMigrations, Action<string> noter, CancellationToken ct)
    {
        try
        {
            foreach (var connexion in new[] { commune, baseV3 }.OfType<string>())
            {
                BaseJetable.ExigerServeurLocal(connexion);
                var nom = new SqlConnectionStringBuilder(connexion).InitialCatalog;
                var r = await Migrateur.AppliquerAsync(connexion, dossierMigrations, ct: ct);
                if (r.Jouees.Count > 0) noter($"{nom} : {r.Jouees.Count} migration(s) nouvelle(s) jouee(s), sans rien refaire ({string.Join(", ", r.Jouees)})");
                if (r.Absentes.Count > 0) noter($"ATTENTION : {nom} est en avance sur ce code, qui n'a pas {string.Join(", ", r.Absentes)} : un ecran qui lit ce que ces migrations ont change repondra 500. Mettre ce dossier a jour de main");
            }
            var fonctions = await RepriseDroits.CompleterFonctionsAsync(copie, baseV3, ct);
            if (fonctions > 0) noter($"domaine et categorie de RIG v2 ecrits sur {fonctions} fonctions de la base V3 (soc.Fonction)");
            // Les index des lectures (lot 8 du plan-000b8029) : un jeu transfere avant eux les recoit ici, comme a la fin d'un transfert neuf.
            var index = await IndexDesLectures.PoserAsync(baseV3, ct);
            if (index.Crees.Count > 0) noter($"{new SqlConnectionStringBuilder(baseV3).InitialCatalog} : index des lectures, {index.Detail}");
        }
        catch (Exception e) when (e is ErreurMigration or SqlException)
        {
            noter($"ATTENTION : bases NON mises a jour ({e.Message}) ; le jeu en place sert tel quel, le prochain appel recommencera");
        }
    }

    /// <summary>Le fichier postal (REF-112, FichierPostal), lu dans la base MEDIA_POSTE du serveur de la source ; deja repris, il n'est pas relu.</summary>
    private static async Task ReprendreFichierPostalAsync(string source, string baseV3, Action<string> noter, CancellationToken ct)
    {
        try
        {
            await using var v3 = new SqlConnection(baseV3);
            await v3.OpenAsync(ct);
            await using (var cmd = new SqlCommand("SELECT CASE WHEN EXISTS (SELECT 1 FROM ref.CommunePostale) THEN 1 ELSE 0 END", v3))
                if ((int)(await cmd.ExecuteScalarAsync(ct))! == 1) return;
            await using var postal = new SqlConnection(new SqlConnectionStringBuilder(source) { InitialCatalog = "MEDIA_POSTE" }.ConnectionString);
            await postal.OpenAsync(ct);
            var b = await RigV3.Serveur.Import.FichierPostal.ReprendreAsync(postal, v3, ct);
            noter($"fichier postal repris (ref.CommunePostale, ref.VoiePostale) : {b.Communes} noms de commune, {b.Voies} voies, {b.Duree.TotalSeconds:F0} s");
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException)
        {
            noter($"ATTENTION : fichier postal non repris ({e.Message}) ; les adresses se cherchent dans ref.Commune, le prochain appel recommencera");
        }
    }

    /// <summary>Les modeles « lot 1 » (EDI-106, ModelesLotUn) du greffe de la copie : son code d'edition (INFO_GREFFE.CODE_GREFFE : 9995 pour RIG_DEV, pas le 3801
    /// du catalogue) designe son dossier du partage d'edition. Un modele deja repris n'est pas reecrit ; un partage injoignable est dit et n'arrete rien.</summary>
    private static async Task ReprendreModelesLotUnAsync(string copie, string baseV3, Action<string> noter, CancellationToken ct)
    {
        try
        {
            await using var v2 = new SqlConnection(copie);
            await v2.OpenAsync(ct);
            await using var cmd = new SqlCommand("SELECT TOP (1) CODE_GREFFE FROM dbo.INFO_GREFFE", v2);
            var dossier = ModelesLotUn.DossierParDefaut($"{await cmd.ExecuteScalarAsync(ct)}".Trim());
            if (!Directory.Exists(dossier)) { noter($"ATTENTION : modeles lot 1 non repris, {dossier} injoignable"); return; }
            await using var v3 = new SqlConnection(baseV3);
            await v3.OpenAsync(ct);
            var b = await ModelesLotUn.ReprendreAsync(v3, dossier, ModelesLotUn.DossierParDefaut("Commun"), ct);
            if (b.Ajoutes > 0 || b.Absents.Count > 0)
                noter($"modeles lot 1 repris de {dossier} (edi.ModeleLotUn) : {b.Ajoutes} ajoute(s), {b.Inchanges} deja la{(b.Absents.Count > 0 ? $" ; absents : {string.Join(", ", b.Absents)}" : "")}");
        }
        catch (Exception e) when (e is SqlException or IOException or UnauthorizedAccessException)
        {
            noter($"ATTENTION : modeles lot 1 non repris ({e.Message}) ; le jeu en place sert tel quel, le prochain appel recommencera");
        }
    }

    /// <summary>
    /// L'IMPORT A SENS UNIQUE (Serveur/Import/MoteurImport.cs, lot 3 du plan-ed72ac5b) dans la base V3 du jeu, EN PLUS du transfert : les
    /// domaines declares (IReglesImport) que cette base n'a pas encore recus y sont importes depuis la copie, tables neuves remplies puis
    /// controlees contre la copie. Un domaine deja importe n'est jamais refait : il recoit ses tables nouvelles, et les lignes que la copie a en plus depuis
    /// (CompleterCopie.cs) ; ce que les agents ont cree, change ou supprime dans la V3 reste. Sans rien de nouveau, rien n'est journalise. Un ecart ou un refus
    /// annule le domaine en entier (sa transaction) : il est dit avec ses ecarts, et leve.
    /// fix-ok: cause mesuree le 22/12/2026 a 23:05 -- un import refuse n'etait qu'un avertissement, la commande rendait 0, et donnees-dev.ps1 lancait le serveur
    /// du code neuf sur des tables vides : rcs.Dossier sans une ligne, chaque dossier repondait « dossier: null ».
    /// </summary>
    /// <exception cref="ImportRefuse">Des tables neuves restent vides ou incompletes.</exception>
    public static async Task ImporterAsync(string copie, string baseV3, Action<string> noter, CancellationToken ct)
    {
        BaseJetable.ExigerServeurLocal(copie);
        BaseJetable.ExigerServeurLocal(baseV3);
        RapportImport r;
        // Chaque etape est dite : sans elles, l'import d'un domaine nouveau laissait la console muette plusieurs minutes, et passait pour un blocage.
        try { r = await MoteurImport.ImporterAsync(new OptionsImport(copie, baseV3) { SeulementNouveaux = true, Suivre = m => noter("  import : " + m) }, ct); }
        catch (SqlException e) { throw new ImportRefuse($"import a sens unique interrompu : {e.Message}"); }
        if (r.IdImport is null && r.Etat == "Fini")
        {
            noter($"import a sens unique (Serveur/Import) : {r.Motif}");
            return;
        }
        // Une ligne par table en ecart et par cause de rejet, et non les premieres venues : 7 rejets d'une seule table en cachaient 111 d'une autre (lot 36 du plan-ed72ac5b).
        foreach (var e in r.Ecarts.GroupBy(e => e.TableV3)) noter($"  ecart : {e.First().Texte}{(e.Count() > 1 ? $" (et {e.Count() - 1} autre(s) de cette table)" : "")}");
        foreach (var x in r.Rejets.GroupBy(x => (x.TableV3, x.Motif.Split(" n'a l'IdV2 ")[0])))
            noter($"  rejet : {x.First().TableV3} IdV2 {x.First().IdV2} : {x.First().Motif}{(x.Count() > 1 ? $" (et {x.Count() - 1} autre(s) ligne(s) pour la meme cause)" : "")}");
        if (r.Etat != "Fini") throw new ImportRefuse($"import a sens unique {r.Etat} (imp.Import n° {r.IdImport}) : {r.Motif}");
        noter($"import a sens unique (Serveur/Import), imp.Import n° {r.IdImport} : {string.Join(", ", r.Domaines.Select(d => d.Domaine))} importe(s) et controle(s), " +
              $"{r.Tables.Sum(t => t.Ecrites)} lignes dans {r.Tables.Count} table(s) neuve(s)");
    }

    /// <summary>Un jeu deja pret recoit ce que l'elargissement du jour demande en plus (CompleterCopie.cs). Une copie entiere n'a rien a recevoir ;
    /// une copie faite d'une autre source ne se complete pas de celle-ci. Un echec (RIG_DEV injoignable) n'empeche pas d'ouvrir le jeu en place,
    /// sauf si le complement est demande expressement (<see cref="OptionsDonneesDev.Completer"/>).</summary>
    private static async Task CompleterAsync(OptionsDonneesDev o, DonneesDev d, string copie, string baseV3, Action<string> noter, CancellationToken ct)
    {
        var source = new SqlConnectionStringBuilder(o.Source);
        if (d.MaxLignes is null) return;
        var nonRecus = (await CompleterCopie.NonRecusAsync(copie, Elargissement, ct)).Count;
        if (nonRecus == 0 && !o.Completer) return;
        if (!string.Equals(d.Source, $"{source.DataSource} / {source.InitialCatalog}", StringComparison.OrdinalIgnoreCase))
        {
            noter($"jeu non complete : il vient de {d.Source}, pas de {source.DataSource} / {source.InitialCatalog}");
            return;
        }
        noter(o.Completer ? "tout l'elargissement est cherche de nouveau : ce qui manque aux bases en place va y etre ajoute, sans rien refaire"
                          : $"{nonRecus} element(s) de l'elargissement que les bases en place n'ont pas encore recus : leurs lignes vont y etre ajoutees, sans rien refaire (5 minutes au plus)");
        try
        {
            var b = await CompleterCopie.CompleterAsync(new OptionsCompleter
            {
                Source = o.Source, Accord = o.Accord, Copie = copie, BaseV3 = baseV3, Elargir = Elargissement, Forcer = o.Completer, Essai = o.Essai,
                Sortie = o.Sortie,
            }, ct);
            if (b is null) { noter("bases completees entre-temps par un autre appel"); return; }
            foreach (var t in b.Tables.Where(t => t.Copie + t.Refusees > 0))
                noter($"  {t.Table} : +{t.Copie} dans la copie, +{t.V3} dans la base V3{(t.Refusees == 0 ? "" : $", {t.Refusees} rejetee(s) de la base V3 (identifiant pris par l'application)")}");
            foreach (var n in b.Notes) noter($"  note : {n}");
            noter($"{(o.Essai ? "essai de complement (rien n'est garde)" : "bases completees")} en {b.DureeMs / 1000.0:0} s (ecriture : {b.DureeEcritureMs / 1000.0:0.0} s) : {b.Copie} lignes ajoutees a la copie, {b.V3} a la base V3, {b.Refusees} rejetees de la base V3");
        }
        catch (Exception e) when (!o.Completer && e is InvalidOperationException or SqlException or IOException or RefusCopie)
        {
            noter($"ATTENTION : bases NON completees, rien n'y a ete ecrit ({e.Message}) ; le jeu en place sert tel quel, le prochain appel recommencera");
        }
    }

    /// <summary>
    /// Le compte sous lequel l'app ouvre le greffe : il doit passer les quatre controles de la V2 (SOC-001 : connu, un role,
    /// actif, un service) ; parmi eux, un administrateur d'Amitel (il voit tout), qui gere les droits si possible.
    /// </summary>
    public static async Task<(string Compte, string Nom, int Id)> ChoisirAgentAsync(string baseV3, CancellationToken ct)
    {
        await using var cn = new SqlConnection(baseV3);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) c.CompteWindows, LTRIM(RTRIM(c.Prenom + ' ' + c.Nom)), c.Id
            FROM soc.Compte c
            WHERE c.Desactive = 0 AND c.IdService IS NOT NULL AND c.EstAmitel = 1 AND c.EstAdministrateur = 1
              AND EXISTS (SELECT 1 FROM soc.CompteRole r WHERE r.IdCompte = c.Id)
            ORDER BY CASE WHEN EXISTS (SELECT 1 FROM soc.CompteRole r WHERE r.IdCompte = c.Id AND r.Role = @gestion) THEN 0 ELSE 1 END, c.Id;
            """, cn);
        cmd.Parameters.AddWithValue("@gestion", RigV3.Contrats.Socle.RoutesDroits.RoleGestionDesDroits);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        if (!await l.ReadAsync(ct))
            throw new InvalidOperationException("aucun compte actif de la base V3 n'est administrateur d'Amitel avec un service et un role : " +
                                                "l'app ne pourrait s'ouvrir sous aucun agent qui voit tous les ecrans");
        return (l.GetString(0), l.GetString(1), l.GetInt32(2));
    }

    /// <summary>
    /// La base commune, dans une transaction : le greffe au catalogue (serveur = celui de la commune, base V2 = la copie,
    /// base V3 = <paramref name="baseV3"/>, sur le meme serveur), puis l'agent <paramref name="idCompte"/> de la base V3 avec
    /// son service et ses roles -- les routes communes (aiguillage, supervision) le jugent la. Un role que les migrations
    /// ont deja pose (GestionDesHabilitations, SOC-002) n'est pas recopie.
    /// </summary>
    public static async Task InscrireDansLaCommuneAsync(string commune, string greffe, string nomGreffe, string copie, string baseV3,
                                                       int idCompte, CancellationToken ct)
    {
        BaseJetable.ExigerServeurLocal(commune);
        if (!EstNomSimple(baseV3)) throw new InvalidOperationException($"nom de base V3 refuse : « {baseV3} »");
        var v3 = $"[{baseV3}]";
        await using var cn = new SqlConnection(commune);
        await cn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using var cmd = new SqlCommand($"""
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@greffe, @nomGreffe, @serveur, @copie, @v3, SYSDATETIME(), 0, 0, 'Romance Standard Time', @auteur, SYSDATETIME());

            DECLARE @service int;
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom)
            SELECT s.CodeGreffe, s.Abrege, s.Nom FROM {v3}.soc.Service s JOIN {v3}.soc.Compte c ON c.IdService = s.Id WHERE c.Id = @id;
            SET @service = SCOPE_IDENTITY();
            INSERT INTO soc.Role (Nom, Libelle, ReserveAmitel, ReserveAdministrateur)
            SELECT r.Nom, r.Libelle, r.ReserveAmitel, r.ReserveAdministrateur
            FROM {v3}.soc.Role r
            WHERE r.Nom IN (SELECT cr.Role FROM {v3}.soc.CompteRole cr WHERE cr.IdCompte = @id)
              AND NOT EXISTS (SELECT 1 FROM soc.Role x WHERE x.Nom = r.Nom);
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur, EstAssistance)
            SELECT c.CompteWindows, c.Nom, c.Prenom, c.Abrege, c.Civilite, c.CodeGreffe, @service, 0, c.EstAmitel, c.EstAdministrateur, c.EstAssistance
            FROM {v3}.soc.Compte c WHERE c.Id = @id;
            DECLARE @compte int = SCOPE_IDENTITY();
            INSERT INTO soc.CompteRole (IdCompte, Role)
            SELECT @compte, cr.Role FROM {v3}.soc.CompteRole cr WHERE cr.IdCompte = @id;
            """, cn, tx);
        cmd.Parameters.AddWithValue("@greffe", greffe);
        cmd.Parameters.AddWithValue("@nomGreffe", nomGreffe);
        cmd.Parameters.AddWithValue("@serveur", new SqlConnectionStringBuilder(commune).DataSource);
        cmd.Parameters.AddWithValue("@copie", copie);
        cmd.Parameters.AddWithValue("@v3", baseV3);
        cmd.Parameters.AddWithValue("@auteur", $@"{Environment.UserDomainName}\{Environment.UserName}");
        cmd.Parameters.AddWithValue("@id", idCompte);
        await cmd.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static bool EstNomSimple(string nom) => nom.Length > 0 && nom.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>Les tables V2 que lit la reprise des modeles de courriel (RepriseCourriels, SOC-006 T05).</summary>
    public static readonly string[] TablesDesCourriels = ["EMAIL_MODEL", "LISTE_DISTRIBUTION_MAIL", "EMAIL_MODEL_LISTE_DISTRIB_DEFAUT"];

    /// <summary>Les parametres d'edition du greffe, en entier (945 lignes, 0,8 Mo dans RIG_DEV le 29/11/2026) : coupee a 200 lignes, la
    /// copie n'avait pas LOT2_ETAT_END_RSM, et un etat d'endettement valide sur la copie de dev n'editait rien (« la maquette
    /// LOT2_ETAT_END_RSM n'est pas paramétrée », EcritureCommandesWeb.cs ; lot 8 du plan « copie de dev enrichie »).</summary>
    public static readonly string[] TablesDesEditions = ["PARAMETRE_EDITION"];

    /// <summary>Les TARIFS du greffe, en entier (ARTICLE 6 090 lignes, ARTICLE_COMPOSITION 10 138, ARTICLE_CORRESP 4 035, le reste moins de
    /// 200 dans RIG_DEV le 03/12/2026) : coupee a 200 lignes, la copie n'avait que 16 articles anciens, et un DCA valide sur la copie de
    /// dev etait refuse, « aucun article a facturer » (21-DCA, 801, 821... absents) -- la facture d'un depot tarife ses articles a la
    /// periode tarifaire de l'arrivee (FacturationV2.cs ; lot 3 du plan-0b5d53ce).</summary>
    public static readonly string[] TablesDesTarifs =
        ["ARTICLE", "ARTICLE_COMPOSITION", "ARTICLE_GROUPE", "ARTICLE_TVA", "ARTICLE_CORRESP", "ARTICLE_CORRESP_PERIODE", "TYPE_BODACC", "CODE_TARIF_BODACC"];

    /// <summary>Les procedures collectives que l'ecran de cloture propose a l'examen (LectureCloture.AExaminer, OPE_SELECT_PC.cs:441-454) :
    /// non exterieures, non cloturees, un evenement 4CLO futur, aucune instance de cloture (codes des reglages CLOT_CODE_AFFAIRE*).</summary>
    private const string PcAExaminer = """
        PRCLL_EXTERIEUR = 0 AND PRCLL_CODE_CLOTURE IS NULL
        AND EXISTS (SELECT 1 FROM dbo.EVENEMENT_PROCEDURE e WHERE e.EVNPR_ID_PRCLL = PRCLL_ID_PRCLL AND e.EVNPR_CODE_EVE_PRO LIKE '4CLO%'
                    AND e.EVNPR_SURVENU = 0 AND e.EVNPR_DELAI_EXPIRE = 0)
        AND NOT EXISTS (SELECT 1 FROM dbo.INSTANCE i WHERE i.INSTN_ID_PRCLL = PRCLL_ID_PRCLL AND i.INSTN_CODE_AFFAIRE IN
                        (SELECT p.PARAM_VALEUR FROM dbo.PARAMETRAGE p WHERE p.PARAM_CODE IN ('CLOT_CODE_AFFAIRE_SO', 'CLOT_CODE_AFFAIRE', 'CLOT_CODE_AFFAIRE_AV2006')))
        """;

    /// <summary>Les PC que « Changer le juge-commissaire » traite sans les refuser (LecteurChangementJuge.ErreursBloquantes,
    /// ChangementJugeCommissairePc.cs:195-221) : non exterieures, au forfait facture (aucun controle du client), un juge-commissaire
    /// titulaire en mission qui n'y est qu'une fois, aucun changement en attente d'ordonnance.</summary>
    private const string PcJugeNonBloquee = """
        PRCLL_EXTERIEUR = 0 AND PRCLL_FORFAIT_FACTURE = 1
        AND EXISTS (SELECT 1 FROM dbo.ETRE_JUGE_COMM ej JOIN dbo.JUGE j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
                    WHERE ej.ETJCM_ID_PRCLL = PRCLL_ID_PRCLL AND ej.ETJCM_FIN_MISSION = 0 AND ej.ETJCM_FONCTION_PC IN ('JCT', 'JC'))
        AND NOT EXISTS (SELECT 1 FROM dbo.ETRE_JUGE_COMM ej WHERE ej.ETJCM_ID_PRCLL = PRCLL_ID_PRCLL AND ej.ETJCM_FIN_MISSION = 0
                        GROUP BY ej.ETJCM_ID_JUG HAVING COUNT(*) > 1)
        AND NOT EXISTS (SELECT 1 FROM dbo.ETRE_JUGE_COMM_EN_ATTENTE a WHERE a.ETJCMA_ID_PRCLL = PRCLL_ID_PRCLL AND a.ETJCMA_DATE_ORDOSIGN IS NULL)
        """;

    /// <summary>Un depot d'evenement au coffre-fort, valide par le prestataire (etat 4 : re-transmissible), dont l'evenement a son document
    /// numerise (VIDIGED_INDEX hors audience et cabinet) : ce que « Re-transmettre » exige (EcritureCoffreFort.cs).</summary>
    // fix-ok: causes mesurees le 29/11/2026 sur la copie de dev (lot 8) puis sur RIG_DEV par ces memes filtres : Surveillance BODACC et Rappels
    // RBE a 0 ligne (2 et 15 311 dans RIG_DEV, hors des 200 premieres), « Document non numérisé » au coffre-fort (14 sur 14 numerises dans
    // RIG_DEV), maquette LOT2_ETAT_END_RSM absente (PARAMETRE_EDITION coupee a 200 de ses 945 lignes).
    private const string DepotEvenementNumerise =
        "CFEC_TYPE_ENTITE = 'EVENEMENT_PROCEDURE' AND CFEC_ETAT = '4' " +
        "AND EXISTS (SELECT 1 FROM dbo.VIDIGED_INDEX x WHERE x.VGIDX_ID_EVNPR = CFEC_ID_ENTITE AND x.VGIDX_TYPE_ENTITE NOT IN ('AUDIENCE', 'CABINET'))";

    /// <summary>Les commandes web que lit l'ecran des commandes (LectureCommandesWeb : familles 2, 5, 11, 12, 13), validees, avec leur flux XML.</summary>
    private const string CommandesWebValidees = "CMDWB_FLUX IS NOT NULL AND CMDWB_FAMILLE IN (2, 5, 11, 12, 13) AND CMDWB_ETAT = 'V'";

    /// <summary>Les 20 instances A CITER par huissier les plus recentes : ce que l'ecran « Convocations » met dans « Citations à envoyer »
    /// (LecteurConvocations.Ligne ; OPE_CITATIONS.cs) -- un appel a une audience de cabinet, une relance RCS, un evenement edite avec sa LRAR
    /// marquee pour la citation (LRARI_SLN_CITATION), ni recue ni NPAI, et pas encore d'evenement CITATION. RIG_DEV le 04/12/2026 : 1 457
    /// instances de cette chaine en 2026, dont 59 a citer (12 a l'audience du 09/04/2026, 15 au 26/03/2026) ; 0 dans la copie du 01/12.
    /// Lot 16 du plan-0b5d53ce.
    /// fix-ok: cause mesuree le 04/12/2026 -- la 1re version prenait les 20 instances les plus recentes de la chaine, toutes deja citees par
    /// RIG v2 (audience 29029 : GET .../PROC_GCONV/lignes sur la copie, 20 lignes « Citées ») : aucune n'etait a citer.</summary>
    private const string ConvocationsACiter = """
        SELECT TOP (20) i.INSTN_ID_INSTN FROM dbo.AUDIENCE_CABINET a
        JOIN dbo.APPEL_AFFAIRE aa ON aa.APPAF_ID_ADNC = a.AUDNC_ID_ADNC
        JOIN dbo.INSTANCE i ON i.INSTN_ID_INSTN = aa.APPAF_ID_INSTN
        WHERE EXISTS (SELECT 1 FROM dbo.RELANCE_RCS r WHERE r.RLCRC_ID_INSTN = i.INSTN_ID_INSTN)
          AND EXISTS (SELECT 1 FROM dbo.EVENEMENT_PROCEDURE e
                      JOIN dbo.DEMANDE_EDITION d ON d.DMNED_VALEUR_ID_SOURCE = e.EVNPR_NUMERO_SOURCE AND d.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'
                      JOIN dbo.LRAR_INFOS l ON l.LRARI_NUM_LRAR = d.DMNED_NUM_LRAR
                      WHERE e.EVNPR_ID_INSTN = i.INSTN_ID_INSTN AND l.LRARI_SLN_CITATION = 1 AND ISNULL(l.LRARI_TYPE_DATE, '') NOT IN ('RECEPTION', 'NPAI'))
          AND NOT EXISTS (SELECT 1 FROM dbo.EVENEMENT_PROCEDURE c WHERE c.EVNPR_ID_INSTN = i.INSTN_ID_INSTN AND c.EVNPR_CODE_EVE_PRO = 'CITATION')
        ORDER BY a.AUDNC_DATE DESC, i.INSTN_ID_INSTN
        """;

    /// <summary>Les 20 demandes TARIFEES les plus recentes : des articles non factures, dans l'affaire de la demande, avec un client -- ce
    /// que « Valider la facture » lit et ecrit (LectureFactures.cs, EcritureFactures.cs).</summary>
    private const string DemandesTarifees = """
        SELECT TOP (20) d.DMND_NUM_DEMANDE FROM dbo.DEMANDE d
        WHERE d.DMND_ID_AFFRE IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.ARTICLE_UTILISE t WHERE t.ARTUT_NUM_DEMANDE = d.DMND_NUM_DEMANDE
              AND t.ARTUT_ID_AFFRE = d.DMND_ID_AFFRE AND t.ARTUT_ID_CLIEN IS NOT NULL AND NULLIF(t.ARTUT_NUMERO_FACTURE, '') IS NULL)
        ORDER BY d.DMND_ID_DMND DESC
        """;

    /// <summary>La colonne <paramref name="colonne"/> des 20 demandes facturees les plus recentes dont une edition de facture a abouti
    /// (phase E, P, G ou GT) : la liste de la Refacturation (LecteurRefacturation.cs, OPE_REVIEW.cs:72-88).</summary>
    private static string DemandesFactureesEditees(string colonne) => $"""
        SELECT TOP (20) d.{colonne} FROM dbo.DEMANDE d
        WHERE EXISTS (SELECT 1 FROM dbo.FACTURE x WHERE x.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE)
          AND EXISTS (SELECT 1 FROM dbo.DEMANDE_EDITION de WHERE de.DMNED_ID_DMND = d.DMND_ID_DMND AND de.DMNED_CODE_PROCESSUS = 'FACT'
                      AND de.DMNED_PHASE_TRAITEMENT IN ('E', 'P', 'G', 'GT'))
        ORDER BY d.DMND_ID_DMND DESC
        """;

    /// <summary>Les 40 recommandes electroniques des surveillances revenus de La Poste et pas encore valides, les plus recents : ce que
    /// lit l'ecran « Retour de notification démat » (LecteurRetourNotificationDemat.PlisSql ; OPE_RETOURLRAR_DEMAT_SURVEILLANCES.cs:46-98).
    /// 589 dans RIG_DEV le 04/12/2026, 0 dans la copie du 01/12 (251 plis copies, aucun en mode SURV). Lot 14 du plan-0b5d53ce.</summary>
    private const string PlisSurveillancesDemat = """
        SELECT TOP (40) li.LRARI_NUM_LRAR FROM dbo.LRAR_INFOS li
        WHERE li.LRARI_TYPE = 'CIPREMIUM_LRAR' AND li.LRARI_MODE_TRAITEMENT = 'SURV' AND li.LRARI_DATE_VALIDATION_RIG IS NULL
          AND li.LRARI_DATE_RECEPTION IS NOT NULL AND li.LRARI_TYPE_DATE IS NOT NULL
          AND EXISTS (SELECT 1 FROM dbo.LRAR_DEMAT ld WHERE ld.LRDMT_NUM_LRAR = li.LRARI_NUM_LRAR)
        ORDER BY li.LRARI_DATE_RECEPTION DESC, li.LRARI_NUM_LRAR
        """;

    /// <summary>Les diligences de ces plis, par les trois chemins de la recherche de RIG v2 : la relance de l'instance de l'evenement edite
    /// (injonction), l'action de la demande editee, la diligence des parametres de la demande (« IdDiligenceRcs= », CHAR(59) pour « ; »).</summary>
    private const string DiligencesDesPlisDemat = $"""
        SELECT rr.RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS rr
        JOIN dbo.EVENEMENT_PROCEDURE ev ON ev.EVNPR_ID_INSTN = rr.RLCRC_ID_INSTN
        JOIN dbo.DEMANDE_EDITION de ON de.DMNED_VALEUR_ID_SOURCE = ev.EVNPR_NUMERO_SOURCE AND de.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'
        WHERE de.DMNED_NUM_LRAR IN ({PlisSurveillancesDemat})
        UNION SELECT g.DLGRC_ID_DLGRC FROM dbo.DILIGENCE_RCS g
        JOIN dbo.DEMANDE d ON d.DMND_ID_ACTRC = g.DLGRC_ID_ACTRC JOIN dbo.DEMANDE_EDITION de ON de.DMNED_ID_DMND = d.DMND_ID_DMND
        WHERE de.DMNED_NUM_LRAR IN ({PlisSurveillancesDemat})
        UNION SELECT TRY_CAST(SUBSTRING(d.DMND_TEXTE_PARAMETRE, CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE) + 15,
                     CHARINDEX(CHAR(59), d.DMND_TEXTE_PARAMETRE + CHAR(59), CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE))
                     - NULLIF(CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE), 0) - 15) AS int)
        FROM dbo.DEMANDE d JOIN dbo.DEMANDE_EDITION de ON de.DMNED_ID_DMND = d.DMND_ID_DMND
        WHERE CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE) > 0 AND de.DMNED_NUM_LRAR IN ({PlisSurveillancesDemat})
        """;

    // LES DOSSIERS DES DEMANDES QUI ATTENDENT (lot 2 du plan-000b8029, 17/12/2026). La page d'un dossier ouvert depuis « Mes tâches du jour » n'avait
    // rien a montrer : dans la base V3 de dev, aucun des huit dossiers des taches n'avait une ligne dans INSCRIT_PM, INSCRIT_PP, ETABLISSEMENT ni
    // DIRIGEANT ; dans RIG_DEV ils les ont tous (2014B01417 : 33 dirigeants, 4 etablissements, 43 actions, 69 actes, 62 editions). RIG_DEV a
    // 13 416 demandes qui attendent, sur 3 479 dossiers : ce sont les demandes DE LA COPIE qui disent lesquels (37 dossiers le 17/12/2026).

    /// <summary>Les dossiers a avoir en entier : ceux des demandes de la copie qui attendent un agent (memes etats et meme annee que « Mes tâches
    /// du jour », LectureTaches.cs), et celui du debiteur de <see cref="ProcedureTemoin"/>.</summary>
    private const string DossiersQuiAttendent = $"""
        SELECT d.DMND_ID_DSRCS FROM dbo.DEMANDE AS d
        WHERE d.DMND_DATE_CREATION >= DATEADD(DAY, -365, CONVERT(date, GETDATE())) AND (d.DMND_EN_COURS = 1 OR d.DMND_ETAT_DEMANDE IN ('A', 'Q', 'I', 'N'))
        UNION SELECT p.PRCLL_ID_DSRCS FROM dbo.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_NUM_PC = {ProcedureTemoin}
        """;

    /// <summary>Le dossier RCS de l'entreprise debitrice de <see cref="InscriptionTemoin"/> (DEBITEUR_END.DBEND_ID_RPRTR = DOSSIER_RCS.DSSRC_ID_RPRTR :
    /// 2021B01590 dans RIG_DEV, lu le 18/12/2026). Sans lui, la page de l'inscription n'a pas de dossier RCS (LectureDossierJudiciaire), aucun lien
    /// ne l'amenant dans la copie. Pas une racine de la grappe : celle-ci ne complete que les dossiers deja copies, et ses racines se relisent
    /// dans les tables telles quelles de la base V3 (CompleterCopie), ou DOSSIER_RCS est une fiche (rec.DossierRcs) ; des cas, lus dans RIG_DEV.</summary>
    private const string DossierDuDebiteur = $"""
        SELECT s.DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS AS s
        WHERE s.DSSRC_ID_RPRTR IN (SELECT b.DBEND_ID_RPRTR FROM dbo.DEBITEUR_END AS b JOIN dbo.INSCRIPTION AS i ON i.INEDT_ID_INSCR = b.DBEND_ID_INSCR
                                   WHERE i.INEDT_NUM_INSCRIPTION = {InscriptionTemoin})
        """;

    /// <summary>Le dossier de <see cref="DossierDuDebiteur"/> en entier : sa ligne, puis les cas de <see cref="DossierEntier"/> sur lui.</summary>
    private static CasCopie[] DossierDuDebiteurEntier()
        => EnEntier("dossier du debiteur de l'inscription temoin", DossierDuDebiteur);

    /// <summary>Le dossier de docs/reconstruction/modele-v3/dossier-rcs-a-juger.md (HYDROKARST, 1977B00240 ; lot 28 du plan-ed72ac5b, 25/12/2026), que l'utilisateur rouvre dans l'application :
    /// 8 dirigeants, 13 etablissements, 132 actions. Ses 158 inscriptions et ses etats d'endettement viennent d'<see cref="InscriptionsDeReference"/>, qui n'amenait que sa ligne et ses etablissements ;
    /// ici, les 162 formalites de ces inscriptions, qui portent leurs documents, et ses editions d'avant 2017 (LIGNE_EDITION, 1 000 lignes environ).</summary>
    private static CasCopie[] DossierAJuger()
    {
        const string inscriptions = "SELECT b.DBEND_ID_INSCR FROM dbo.DEBITEUR_END AS b WHERE b.DBEND_ID_RPRTR = (SELECT e.DSSRC_ID_RPRTR FROM dbo.DOSSIER_RCS AS e WHERE e.DSSRC_NUM_GESTION = '1977B00240')";
        return [.. EnEntier("dossier RCS a juger", "SELECT s.DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS AS s WHERE s.DSSRC_NUM_GESTION = '1977B00240'"),
            new("dossier RCS a juger : LIGNE_EDITION", "LIGNE_EDITION", "LGEDT_ID_DMND IN (SELECT d.DMND_ID_DMND FROM dbo.DEMANDE AS d WHERE d.DMND_ID_DSRCS = " +
                "(SELECT s.DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS AS s WHERE s.DSSRC_NUM_GESTION = '1977B00240'))", 2000),
            new("dossier RCS a juger : FORMALITE_ENDETTEMENT", "FORMALITE_ENDETTEMENT", $"FMEDT_ID_INSCR IN ({inscriptions}) " +
                $"OR FMEDT_ID_MNMRG IN (SELECT m.MNMRG_ID_MNMRG FROM dbo.MENTION_MARGINALE AS m WHERE m.MNMRG_ID_INSCR IN ({inscriptions})) " +
                $"OR FMEDT_ID_RDTTL IN (SELECT r.RDTTL_ID_RDTTL FROM dbo.RADIATION_TOTALE AS r WHERE r.RDTTL_ID_INSCR IN ({inscriptions}))", 500)];
    }

    private static CasCopie[] EnEntier(string nom, string dossiers)
        => [new(nom, "DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})", 5),
            .. DossierEntier().Select(c => c with
            {
                Nom = c.Nom.Replace("dossier des taches", nom, StringComparison.Ordinal),
                Filtre = c.Filtre.Replace(GrappeCopie.Marque, dossiers, StringComparison.Ordinal),
            })];

    /// <summary>La procedure collective des demandes INTCREA et DEPPC de la base de dev, et l'inscription de sa demande MMA.</summary>
    private const string ProcedureTemoin = "'2023RJ0021'", InscriptionTemoin = "'2024G000001'";

    /// <summary>Le dossier RCS en entier : les tables qu'ouvre « Informations du dossier » (Metier/InformationsDossier.cs, Sections ; colonnes
    /// relevees dans RIG_DEV), ses actions avec leurs evenements et leurs notes, ses editions. Suivent par leurs cles, sans cas : le depot et ses
    /// actes, l'annonce BODACC, le passage au CFE, l'observation, les offices, l'origine du fonds, les adresses, et le document d'une edition
    /// (GED_RIG : 1 740 pour ces dossiers, 8 Mo en tout, 141 Ko au plus, mesure du 17/12/2026). VIDIGED_INDEX n'a aucune ligne de dossier
    /// RCS (INSTANCE, PROCEDURE_COLLECTIVE, PREVENTION, MESURE, AUDIENCE seulement) : les actes y sont par leur GUID (ACTDP_GUID_VIDIGED).</summary>
    internal static CasCopie[] DossierEntier()
    {
        const string r = GrappeCopie.Marque;
        static string Cle(string colonne, string table, string ou) => $"SELECT {colonne} FROM dbo.{table} WHERE {ou}";
        var pm = Cle("INSPM_ID_INSPM", "INSCRIT_PM", $"INSPM_ID_DSRCS IN ({r})");
        var pp = Cle("INSPP_ID_INSPP", "INSCRIT_PP", $"INSPP_ID_DSRCS IN ({r})");
        var etablissements = Cle("ETBLS_ID_ETBLS", "ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({r})");
        var activites = Cle("ACTVT_ID_ACTVT", "ACTIVITE", $"ACTVT_ID_DSRCS IN ({r})");
        var branches = Cle("BRACT_ID_ANACT", "BRANCHE_ACTIVITE", $"BRACT_ID_ACTVT IN ({activites}) OR BRACT_ID_ETBLS IN ({etablissements})");
        var entourage = Cle("ENTRG_ID_ENTRG", "ENTOURAGE", $"ENTRG_ID_INSPM IN ({pm}) OR ENTRG_ID_ETBLS IN ({etablissements})");
        var dirigeants = Cle("DRGNT_ID_DRGNT", "DIRIGEANT", $"DRGNT_ID_DSRCS IN ({r})");
        var dirigeantsPp = Cle("DRGPP_ID_DRGPP", "DIRIGEANT_PP", $"DRGPP_ID_DRGNT IN ({dirigeants})");
        var dirigeantsPm = Cle("DRGPM_ID_DRGPM", "DIRIGEANT_PM", $"DRGPM_ID_DRGNT IN ({dirigeants})");
        var tns = $"TNS_ID_INSPP IN ({pp}) OR TNS_ID_DRGPP IN ({dirigeantsPp})";
        var actions = Cle("ACTRC_ID_ACTRC", "ACTION_RCS", $"ACTRC_ID_DSRCS IN ({r})");
        var beneficiaires = Cle("BENEF_ID_BENEF", "BENEFICIAIRE_EFFECTIF", $"BENEF_ID_DSRCS IN ({r})");
        (string Table, string Filtre)[] tables =
        [
            ("NOTE_DOSSIER_RCS", $"NDSRC_ID_DSRCS IN ({r})"),
            ("MENTION_OBSERVATION", $"MNTOB_ID_DSRCS IN ({r})"),
            ("MENTION_SPECIAL", $"MNTSP_ID_MNOBS IN ({Cle("MNTOB_ID_MNOBS", "MENTION_OBSERVATION", $"MNTOB_ID_DSRCS IN ({r})")})"),
            ("CONTRAT_APPUI", $"COAPP_ID_DSRCS IN ({r})"),
            // Et l'inscrit des AUTRES dossiers de la meme personne : l'index de mots, plus bas, entre par personne. Sans lui, RIG v2 les trouvait par leur nom de dirigeant
            // et la V3 non (dossier 111858, dirigeant « viglietti anne », CommandesWebCheck, 28/12/2026).
            ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({Cle("DSSRC_ID_DSRCS", "DOSSIER_RCS", $"DSSRC_ID_RPRTR IN ({Cle("DSSRC_ID_RPRTR", "DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({r})")})")})"),
            ("INSAISISSABILITE", $"INSAI_ID_INSPP IN ({pp})"),
            ("SITUATION_MATRIMO", $"MTRMN_ID_INSPP IN ({pp})"),
            ("TNS", tns),
            ("TNS_BENEFICIAIRE", $"TNSBE_ID_TNS IN ({Cle("TNS_ID_TNS", "TNS", tns)})"),
            ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({r})"),
            ("CAPITAL", $"CPTL_ID_INSPM IN ({pm})"),
            ("ENTOURAGE", $"ENTRG_ID_INSPM IN ({pm}) OR ENTRG_ID_ETBLS IN ({etablissements})"),
            ("EXERCICE", $"EXRCC_ID_DSRCS IN ({r})"),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({r})"),
            ("ACTIVITE", $"ACTVT_ID_DSRCS IN ({r})"),
            ("BRANCHE_ACTIVITE", $"BRACT_ID_ACTVT IN ({activites}) OR BRACT_ID_ETBLS IN ({etablissements})"),
            ("ACTIVITE_CONDITIONS_EXERCICE", $"ACTCE_ID_ETBLS IN ({etablissements}) OR ACTCE_ID_ANACT IN ({branches})"),
            ("LOI_1956", $"LOI56_ID_ENTRG IN ({entourage}) OR LOI56_ID_ANACT IN ({branches})"),
            ("MUTATION_FONDS", $"MTFND_ID_ENTRG IN ({entourage}) OR MTFND_ID_ANACT IN ({branches})"),
            ("AFFECTATION_PATRIMOINE", $"AFFPA_ID_DSRCS IN ({r})"),
            ("HORS_RESSORT", $"HRRSS_ID_DSRCS IN ({r})"),
            ("DIRIGEANT", $"DRGNT_ID_DSRCS IN ({r})"),
            ("DIRIGEANT_PP", $"DRGPP_ID_DRGNT IN ({dirigeants})"),
            ("DIRIGEANT_PM", $"DRGPM_ID_DRGNT IN ({dirigeants})"),
            ("REPRESENTANT_PM", $"RPPM_ID_DRGPM IN ({dirigeantsPm})"),
            ("BENEFICIAIRE_EFFECTIF", $"BENEF_ID_DSRCS IN ({r})"),
            ("BEN_EFFEC_MODAL_CTRL", $"BENMC_ID_BENEF IN ({beneficiaires})"),
            ("BENEFICIAIRE_EFFECTIF_HISTO", $"BENEFHI_ID_BENEF IN ({beneficiaires})"),
            ("BEN_EFFEC_MODAL_CTRL_HISTO", $"BENMCHI_ID_BENMC IN ({Cle("BENMC_ID_BENMC", "BEN_EFFEC_MODAL_CTRL", $"BENMC_ID_BENEF IN ({beneficiaires})")})"),
            ("RBE_DATA", $"idDsrcs IN ({r})"),
            // L'index de mots de la recherche des entreprises de RIG v2 (sans cle vers ENTREPRISE) : la recherche des requisitions s'y compare (CommandesWebCheck). Coupe a ses 200
            // premieres lignes, il ne couvrait que 17 entreprises, sans un seul nom de dirigeant (26/12/2026).
            ("RIG_MOTS_DIRECTEURS_ENTRP", $"MDENTRP_ID_RPRTR IN ({Cle("DSSRC_ID_RPRTR", "DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({r})")})"),
            ("ACTION_RCS", $"ACTRC_ID_DSRCS IN ({r})"),
            ("EVENEMENT_RCS", $"EVNRC_ID_ACTRC IN ({actions})"),
            ("NOTE_ACTION_RCS", $"NACRC_ID_ACTRC IN ({actions})"),
            // Par sa demande : DMNED_ID_DSRCS n'est rempli sur aucune des lignes de RIG_DEV (17/12/2026).
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({Cle("DMND_ID_DMND", "DEMANDE", $"DMND_ID_DSRCS IN ({r})")})"),
        ];
        return [.. tables.Select(t => new CasCopie($"dossier des taches : {t.Table}", t.Table, t.Filtre, 20_000))];
    }

    /// <summary>Les tables d'un dossier entier, sans ses demandes d'edition, pour les dossiers que rend le SELECT <paramref name="dossiers"/> (JeuDeSurveillances.cs).</summary>
    internal static IEnumerable<CasCopie> DossierEntierDe(string dossiers) =>
        DossierEntier().Where(c => c.Table != "DEMANDE_EDITION").Select(c => c with { Filtre = c.Filtre.Replace(GrappeCopie.Marque, dossiers, StringComparison.Ordinal) });

    /// <summary>Des demandes du registre en entier, pour les rejouer (JeuDeDemandes.cs) : la demande, son dossier, ses deux actions et ce qui en depend
    /// (annonce, casiers, courriers), sa facture, ses editions demandees, ses evenements attendus. Le depot, l'inscription, l'observation et les adresses
    /// suivent en parents. Sans les DEMANDE_EDITION du dossier : leurs documents (GED_RIG) ne servent pas a la comparaison.</summary>
    internal static CasCopie[] DemandesEntieres(IReadOnlyCollection<int> demandes)
    {
        var ids = string.Join(", ", demandes.Order());
        var dossiers = $"SELECT DMND_ID_DSRCS FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({ids}) AND DMND_ID_DSRCS IS NOT NULL";
        var numeros = $"SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({ids})";
        var actions = $"SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers})";
        var annonces = $"SELECT ACTRC_ID_BDCRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers}) AND ACTRC_ID_BDCRC IS NOT NULL";
        var mentions = $"SELECT m.EDIMOF_ID_EDIMOF FROM dbo.EDI_MOF AS m JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_NUM_GESTION = m.EDIMOF_NUM_GESTION JOIN dbo.DEMANDE AS d ON d.DMND_ID_DSRCS = s.DSSRC_ID_DSRCS WHERE d.DMND_CODE_PROSS IN ('EDI_MOF', 'EDI_ROF') AND d.DMND_ID_DMND IN ({ids})";
        (string Table, string Filtre)[] tables =
        [
            ("DEMANDE", $"DMND_ID_DMND IN ({ids})"), ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})"),
            ("NOMDOMAINE_PM", $"NODOMPM_ID_INSPM IN (SELECT INSPM_ID_INSPM FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({dossiers}))"),
            ("CASIER_JUDICIAIRE", $"CSRJD_ID_ACTRC IN ({actions})"), ("BODACC_RCS_XML", $"BDCRCX_ID_BDCRC IN ({annonces})"),
            ("BODACC_RCS_XML_DET", $"BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM dbo.BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC IN ({annonces}))"),
            ("NOTIFICATION_RCS", $"NTFRC_ID_ACTRC IN ({actions})"),
            // Les signalements de divergence des beneficiaires, leur diligence et ses relances : une declaration qui les regle les facture.
            ("DIVERGENCE", $"DIVER_ID_DSRCS IN ({dossiers})"), ("DILIGENCE_RCS", $"DLGRC_ID_ACTRC IN (SELECT DIVER_ID_ACTRC FROM dbo.DIVERGENCE WHERE DIVER_ID_DSRCS IN ({dossiers}))"),
            ("RELANCE_RCS", $"RLCRC_ID_DLGRC IN (SELECT DLGRC_ID_DLGRC FROM dbo.DILIGENCE_RCS WHERE DLGRC_ID_ACTRC IN (SELECT DIVER_ID_ACTRC FROM dbo.DIVERGENCE WHERE DIVER_ID_DSRCS IN ({dossiers})))"),
            // Un depot de comptes (DCA, DCADEMAT) facture les relances de la surveillance de son exercice (lot 33 du plan-9ec7f16d).
            ("DILIGENCE_RCS", $"DLGRC_ID_DLGRC IN (SELECT EXRCC_ID_DLGRC FROM dbo.EXERCICE WHERE EXRCC_ID_DLGRC IS NOT NULL AND EXRCC_ID_DSRCS IN ({dossiers}))"),
            ("RELANCE_RCS", $"RLCRC_ID_DLGRC IN (SELECT EXRCC_ID_DLGRC FROM dbo.EXERCICE WHERE EXRCC_ID_DLGRC IS NOT NULL AND EXRCC_ID_DSRCS IN ({dossiers}))"),
            ("RECLAMATION_REFUS_A_FACTURER", $"RRAFA_ID_DSRCS IN ({dossiers})"),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN ({numeros})"), ("ARTICLE_UTILISE", $"ARTUT_NUM_DEMANDE IN ({numeros})"), ("LIGNE_EDITION", $"LGEDT_ID_DMND IN ({ids})"),
            ("EVENEMENT_ATTENDU", $"EVNAT_ID_DMND IN ({ids})"),
            ("EVENEMENT_ATTENDU_DETAIL", $"EVATDT_ID_EVNAT IN (SELECT EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND IN ({ids}))"),
            ("MOTIF_EVENEMENT", $"MTFEV_ID_EVNAT IN (SELECT EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND IN ({ids}))"),
            ("DEMAT_LIASSE_CFE", $"DMTLCF_ID_DMND IN ({ids})"),
            ("DEMAT_NOTIF", $"DMTNTF_ID_DMND IN ({ids})"),
            // Le client de la demande, ses references, et le courriel de ses editions (lot 35 du plan-9ec7f16d : sans eux, le rejeu d'un DCA les disait absents des deux cotes).
            ("EXPRIMER", $"X_EXPRM_ID_DMND IN ({ids})"), ("DEMANDE_EDITION_EMAIL", $"DMEEE_ID_DMNED IN (SELECT DMNED_ID_DMNED FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({ids}))"),
            // Une mention d'office du tribunal (EDI_MOF, EDI_ROF) : la ligne que le robot de 16 h attend, et l'evenement de procedure qui la demande.
            ("EDI_MOF", $"EDIMOF_ID_EDIMOF IN ({mentions})"), ("EVENEMENT_PROCEDURE", $"EVNPR_ID_EVNPR IN (SELECT EDIMOF_ID_EVEPRO FROM dbo.EDI_MOF WHERE EDIMOF_ID_EDIMOF IN ({mentions}))"),
            // Une radiation d'office de la console des surveillances : l'avis URSSAF qui la motive (ROSS), et les reglages des natures (la copie partagee n'en garde que 200 lignes).
            ("AVISIR", $"AVSIR_SIREN IN (SELECT DSSRC_SIREN FROM dbo.DOSSIER_RCS WHERE DSSRC_SIREN IS NOT NULL AND DSSRC_ID_DSRCS IN ({dossiers}))"),
            .. new[] { "NATURE_DILIGENCE_PARAM", "NATURE_DILIGENCE_GROUPE_PARAM", "NATURE_DILIGENCE_INDICATEURS" }.Select(t => (t, "1 = 1")),
            // Les tarifs du greffe en entier : la facture rejouee lit l'article, sa composition et sa correspondance de periode (21-44 devient 26-44).
            .. new[] { "ARTICLE", "ARTICLE_COMPOSITION", "ARTICLE_CORRESP", "ARTICLE_CORRESP_PERIODE", "ARTICLE_TVA", "ARTICLE_GROUPE" }.Select(t => (t, "1 = 1")),
            .. DossierEntier().Where(c => c.Table != "DEMANDE_EDITION").Select(c => (c.Table, c.Filtre.Replace(GrappeCopie.Marque, dossiers, StringComparison.Ordinal))),
        ];
        return [.. tables.Select(t => new CasCopie($"demandes a rejouer : {t.Table}", t.Table, t.Filtre, 100_000))];
    }

    /// <summary>
    /// LES AFFAIRES DES EDITIONS V2 DE REFERENCE du banc tests\EditionsCheck (lot 4 du plan-72560f4a, 19/12/2026) : la V3 y fabrique trois
    /// editions de RIG v2 depuis sa base, comparees au document que RIG v2 a produit sur la meme affaire. Les documents V2 lisibles dans GED_RIG
    /// (les plus anciens sont passes dans VidiGED) sont recents ; aucune de leurs affaires n'etait dans la copie du 01/12 (mesure sur RIG_DEV,
    /// lecture seule) : les avis d'admission de la demande 7024783 (PC 2023RJ0279, 38 creances), le bordereau LRAR 4431521 et les 37 lettres de
    /// son groupe d'impression, le releve de compte PC 4438116 du client 518009 (KERIA, 220 factures, 7 ventilations). Les organes (GERER_PC),
    /// les articles des factures et les adresses suivent par les liens enfants ; creanciers, mandataires, payeurs et encaissements en parents.
    /// Le destinataire d'un avis est un parametre de son edition : le banc le lit sur l'edition V2, la copie n'a pas besoin de ses DEMANDE_EDITION.
    /// </summary>
    // fix-ok: causes mesurees le 19/12/2026 -- PARAM_EDITIONS (deja dans la copie) n'a pas de cle primaire : le complement l'a refuse (« une ligne
    // y serait copiee deux fois ») ; les DEMANDE_EDITION de la demande 7024783 et la PC du client 518009 ne servent pas au banc, retirees :
    // l'insertion de DEMANDE_EDITION demandait au SQL Docker sature (4 Go) ~285 Mo de memoire, qu'il n'accordait pas en 20 min
    // (sys.dm_exec_query_memory_grants ; cible du pool 212 a 242 Mo).
    private static CasCopie[] EditionsDeReference()
    {
        const string pc = "SELECT PRCLL_ID_PRCLL FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC = '2023RJ0279'";
        const string groupe = "'06AEFAFC-1784-644D-8A79-A8B6B9D71706'";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("PROCEDURE_COLLECTIVE", "PRCLL_NUM_PC = '2023RJ0279'", 1),
            ("CREANCE_PC", $"CRNPC_ID_PRCLL IN ({pc})", 200),
            ("DEMANDE_EDITION", $"DMNED_NUM_GROUPE = {groupe}", 100),
            ("LRAR_INFOS", $"LRARI_NUM_LRAR IN (SELECT de.DMNED_NUM_LRAR FROM dbo.DEMANDE_EDITION de WHERE de.DMNED_NUM_GROUPE = {groupe})", 100),
            ("GROUPE_IMPRESSION", $"GPIMP_NUM_GROUPE = {groupe}", 1),
            ("CLIENT", "CLIEN_ID_CLIEN = 518009", 1),
            ("FACTURE", "FACTU_ID_CLIEN = 518009", 400),
            ("VENTILATION", "VENTI_ID_CLIEN = 518009", 100),
        ];
        return [.. tables.Select(t => new CasCopie($"editions V2 de reference : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LES AFFAIRES DES MODELES « RIG .html » DE REFERENCE du banc tests\EditionsCheck (ModelesHtml.cs ; lot 1 du plan-e9308773, 19/12/2026) : la V3
    /// y extrait les donnees de quatre editions de RIG_DEV dont RIG v2 a produit le document. Mesure sur RIG_DEV et la copie du 01/12 (lecture seule) :
    ///   - la lettre d'envoi 4450383 et le certificat de depot des comptes 4450385 de la demande 7062753 (DCA dematerialise d'AATLANTIDE, dossier
    ///     21246, 27/11/2026) : la demande, ses quatre editions (les pieces jointes de la lettre), son action 1550681, son depot 1029899, son
    ///     exercice 633865, l'inscrit PM et les etablissements du dossier (le siege du certificat), la facture de la demande. Une demande plus
    ///     recente (7080016, 02/12/2026) ne convient pas : ses editions sont nees apres la copie du 01/12, que le complement ne prend pas ;
    ///   - la feuille code-barre 4435248 (demande 7036610, evenement 1718564) : manquaient la demande et son DOSSIER_DEMANDE ;
    ///   - le certificat de depot PC 4433365 (demande 7033704, depot 130022) : manquaient le depot, son evenement 1718186, sa PC 28513 (entreprise
    ///     212818, dossier 186418, instance 498158) et le premier etablissement de la PC. Les parents (adresses, codes) suivent.
    /// </summary>
    private static CasCopie[] ModelesHtmlDeReference()
    {
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("DEMANDE", "DMND_ID_DMND IN (7062753, 7036610, 7033704)", 3),
            ("DOSSIER_DEMANDE", "DSSDM_ID_DMND IN (7036610, 7033704)", 20),
            ("DEMANDE_EDITION", "DMNED_ID_DMND = 7062753", 20),
            ("ACTION_RCS", "ACTRC_ID_ACTRC = 1550681", 1),
            ("DOSSIER_RCS", "DSSRC_ID_DSRCS = 21246", 1),
            ("INSCRIT_PM", "INSPM_ID_DSRCS = 21246", 2),
            ("ETABLISSEMENT", "ETBLS_ID_DSRCS = 21246", 20),
            ("DEPOT_RCS", "DPTRC_ID_DPTRC = 1029899", 1),
            ("EXERCICE", "EXRCC_ID_EXRCC = 633865", 1),
            ("FACTURE", "FACTU_NUM_DEMANDE = 'D2631000251'", 5),
            ("DEPOT_PC", "DPTPC_ID_DPTPC = 130022", 1),
            ("EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR IN (1718186, 1718564)", 2),
            ("ENTREPRISE", "ENTRP_ID_RPRTR = 212818", 1),
            ("DOSSIER_RCS", "DSSRC_ID_DSRCS = 186418", 1),
            ("INSCRIT_PP", "INSPP_ID_DSRCS = 186418", 2),
            ("PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL = 28513", 1),
            ("INSTANCE", "INSTN_ID_INSTN = 498158", 1),
            ("ETABLISSEMENT_PC", "ETBPC_ID_PRCLL = 28513", 20),
        ];
        return [.. tables.Select(t => new CasCopie($"modeles RIG .html de reference : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LES RELANCES DE L'ECRAN « Modèles de courriers » (conv-3072, 22/12/2026) : la relance pour non-depot des comptes (G38DCARELANCE1, 7 669 editions depuis
    /// 2025) est le courrier que les greffes modifient le plus ; les 22 editions que la copie en avait sont trop anciennes, leurs donnees sont parties dans
    /// VidiGED (GED_RIG.GDRG_FICHIER vide, mesure sur RIG_DEV le 22/12/2026). Les douze dernieres dont le XML est encore en GED, avec leur demande : l'ecran
    /// remplit la lettre avec elles. Le XML et le document suivent par les cles de DEMANDE_EDITION.
    /// </summary>
    private static CasCopie[] RelancesDesComptes()
    {
        const string editions = "4448392, 4448391, 4448390, 4448389, 4431861, 4431860, 4431859, 4431858, 4431857, 4431856, 4426883, 4426882";
        return
        [
            new CasCopie("modeles de courriers : demandes des relances", "DEMANDE",
                $"DMND_ID_DMND IN (SELECT de.DMNED_ID_DMND FROM dbo.DEMANDE_EDITION AS de WHERE de.DMNED_ID_DMNED IN ({editions}))", 12),
            new CasCopie("modeles de courriers : relances", "DEMANDE_EDITION", $"DMNED_ID_DMNED IN ({editions})", 12),
        ];
    }

    /// <summary>
    /// LES COURRIERS LES PLUS UTILISES QUE LA V3 NE FABRIQUAIT PAS (conv-3072, 22/12/2026) : les dernieres editions de RIG_DEV des modeles RIG .html demandes au
    /// moins 60 fois depuis 2025 (quatre au-dela de 800 demandes, deux sinon), nees avant la copie et dont le XML se lit encore ; la liste sort de
    /// « tests\EditionsCheck --candidats ». Le banc « --donnees » y compare champ par champ les donnees que la V3 extrait : un modele se juge sur plusieurs
    /// dossiers, plus sur un seul qui a pu changer depuis. Meme fermeture que les editions des processus de reference, plus les depots de la demande (2D).
    /// </summary>
    private static CasCopie[] CourriersLesPlusUtilises()
    {
        const string editions = """
            3370635, 4048410, 4087648, 4184896, 4210997, 4211000, 4211001, 4309977, 4315941, 4324046, 4325877, 4334712, 4339042, 4339726, 4366695,
            4372540, 4374303, 4374305, 4376306, 4382461, 4390058, 4399162, 4399163, 4399166, 4400104, 4405414, 4406328, 4409120, 4409298, 4410692,
            4416791, 4417397, 4417684, 4417743, 4417889, 4418611, 4418728, 4419563, 4420586, 4421046, 4421172, 4424621, 4425156, 4425662, 4425774,
            4425802, 4425900, 4426947, 4427109, 4427125, 4427368, 4428888, 4429522, 4429523, 4429525, 4429619, 4429625, 4431045, 4432599, 4433047,
            4447158, 4447160, 4447161, 4447179, 4447184, 4447187, 4447190, 4447193, 4447194, 4447195, 4447196, 4447197, 4447198, 4447199, 4447200,
            4447203, 4447204, 4447205, 4447206, 4447207, 4447208, 4447209, 4447210, 4447211, 4447213, 4447214, 4447272, 4447277, 4447285, 4447290,
            4447292, 4447295, 4447297, 4447302, 4447303, 4447304, 4447305, 4447307, 4447308, 4447309, 4447310, 4447311, 4447312, 4447313, 4447314,
            4447315, 4447316, 4447317, 4447324, 4447325, 4447326, 4447327, 4447330, 4447333, 4447335, 4447336, 4447337, 4447339, 4447344, 4447346,
            4447347, 4447349, 4447391, 4447392, 4447395, 4447396, 4447400, 4447401, 4447402, 4447410, 4447415, 4447416, 4447435, 4447438, 4447439,
            4447440, 4447441, 4447442, 4447444, 4447457, 4447491, 4447517, 4447567, 4447590, 4447591, 4447592, 4447593, 4447594, 4447605, 4447606, 4447607,
            4447608, 4447609, 4447632, 4447633, 4447634, 4447635, 4447636, 4447638, 4447640, 4447642, 4447643, 4447649, 4447650, 4447651, 4447652,
            4447653, 4447655, 4447657, 4447682, 4447683, 4447685, 4447686, 4447688, 4447689, 4447695, 4447696, 4447697, 4447702, 4447703, 4447705,
            4447707, 4447708, 4447709, 4447710, 4447711, 4447712, 4447713, 4447714, 4447716, 4447717, 4447718, 4447720, 4447721, 4447723, 4447724,
            4447725, 4447726, 4447727, 4447730, 4447731, 4447735, 4447736, 4447737, 4447740, 4447741, 4447742, 4447743, 4447744, 4447750, 4447754,
            4447772, 4447790, 4447792, 4447798, 4447803, 4447806, 4447808, 4447809, 4447816, 4447820, 4447821, 4447824, 4447825, 4447826, 4447828,
            4447829, 4447832, 4447833, 4447834, 4447835, 4447836, 4447837, 4447838, 4447839, 4447843, 4447845, 4447847, 4447848, 4447849, 4447850,
            4447851, 4447852, 4447853, 4447855, 4447856, 4447857, 4447858, 4447859, 4447860, 4447861, 4447862, 4447864, 4447872, 4447873, 4447879,
            4447881, 4447882, 4447883, 4447884, 4447886, 4447889, 4447892, 4447893, 4447894, 4447895, 4447974, 4447980, 4447983, 4447984, 4447988,
            4447990, 4447993, 4447994, 4448004, 4448013, 4448043, 4448051, 4448052, 4448062, 4448072, 4448073, 4448074, 4448075, 4448082, 4448088,
            4448089, 4448093, 4448094, 4448095, 4448097, 4448098, 4448099, 4448100, 4448101, 4448110, 4448116, 4448117, 4448118, 4448121, 4448122,
            4448126, 4448127, 4448129, 4448130, 4448131, 4448132, 4448150, 4448151, 4448159, 4448160, 4448172, 4448173, 4448174, 4448175, 4448185,
            4448186, 4448192, 4448193, 4448200, 4448201, 4448204, 4448205, 4448210, 4448211, 4448222, 4448223, 4448225, 4448226, 4448237, 4448240,
            4448244, 4448245, 4448246, 4448247, 4448249, 4448250, 4448263, 4448267, 4448268, 4448269, 4448282, 4448284, 4448287, 4448289, 4448290,
            4448292, 4448293, 4448294, 4448296, 4448318, 4448319, 4448320, 4448321, 4448341, 4448342, 4448343, 4448344, 4448352, 4448367, 4448368,
            4448369, 4448370, 4448371, 4448372, 4448373, 4448374, 4448389, 4448390, 4448391, 4448392, 4448393, 4448394, 4448396, 4448407, 4448408,
            4448409, 4448410, 4448415, 4448418, 4448419, 4448420, 4448445, 4448446, 4448447, 4448448, 4448449, 4448450, 4448451, 4448452, 4448453,
            4448454, 4448455, 4448456, 4448457, 4448458, 4448459, 4448493, 4448494, 4448495, 4448507, 4448508, 4448509, 4448519, 4449128, 4449130,
            4449193, 4449195, 4449204, 4449206, 4449256, 4449258, 4449360, 4449378, 4449422, 4449425, 4449426, 4449430, 4449437, 4449438, 4449439,
            4449452, 4449456, 4449460, 4449463, 4449464, 4449468, 4449472, 4449474, 4449475, 4449513, 4449516, 4449517, 4450006, 4450015, 4450032,
            4450120, 4450121, 4450134, 4450136, 4450275, 4450281, 4450286, 4450394, 4450420, 4450449, 4450450, 4450458, 4450461, 4450536, 4450537,
            4450539, 4450553, 4450554, 4450577, 4450578, 4450580, 4450583, 4450591, 4450592, 4450594, 4450599, 4450603, 4450605, 4450606, 4450607
            """;
        var demandes = $"SELECT de.DMNED_ID_DMND FROM dbo.DEMANDE_EDITION AS de WHERE de.DMNED_ID_DMNED IN ({editions})";
        const string articlesImprimes = "ARTCL_CODE_ARTICLE_RIG LIKE '%-IPREQ' OR ARTCL_CODE_ARTICLE_RIG LIKE '%-IPOPP%' OR ARTCL_CODE_ARTICLE_RIG LIKE '2_-50' OR ARTCL_CODE_ARTICLE_RIG LIKE '2_-2' " +
                                        "OR ARTCL_CODE_ARTICLE_RIG LIKE '2_-141' OR ARTCL_CODE_ARTICLE_RIG IN ('801', '821', '835')";
        string DuRegistre(string colonne) => $"SELECT d.{colonne} FROM dbo.DEMANDE AS d JOIN dbo.DEMANDE_EDITION AS de ON de.DMNED_ID_DMND = d.DMND_ID_DMND " +
                                             $"WHERE de.DMNED_CODE_PROCESSUS IN ('SURV_DCA', 'SURVEILLANCES', 'CDAS_LOT2') AND de.DMNED_ID_DMNED IN ({editions})";
        var (dossiers, actions) = (DuRegistre("DMND_ID_DSRCS"), DuRegistre("DMND_ID_ACTRC"));
        var depots = $"SELECT a.ACTRC_ID_DPTRC FROM dbo.ACTION_RCS AS a WHERE a.ACTRC_ID_ACTRC IN ({actions})";
        var attestees = $"SELECT de.DMNED_REFERENCE_DESTINATAIRE FROM dbo.DEMANDE_EDITION AS de WHERE de.DMNED_CODE_PROCESSUS = 'ATTES_PROV_LOT_2' AND de.DMNED_ID_DMNED IN ({editions})";
        return
        [
            .. AffairesDesEditions("courriers les plus utilises", editions, 5),
            new CasCopie("courriers les plus utilises : DEPOT_PC", "DEPOT_PC", $"DPTPC_ID_DPTPC IN (SELECT TRY_CONVERT(int, dd.DSSDM_VALEUR_SEQUENCEUR) " +
                $"FROM dbo.DOSSIER_DEMANDE AS dd WHERE dd.DSSDM_CODE_SEQUENCEUR = '2D' AND dd.DSSDM_ID_DMND IN ({demandes})) OR DPTPC_NUMERO_SOURCE IN " +
                $"(SELECT de.DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION AS de WHERE de.DMNED_CODE_ENTITE_SOURCE = 'DEPOT_PC' AND de.DMNED_ID_DMNED IN ({editions}))", 200),
            // Le cout d'une injonction de payer, de son opposition et d'un depot de comptes, imprime sur l'ordonnance, la lettre d'opposition et la relance : les
            // articles, leur composition et leurs versions ; les pieces qu'une relance demande et le chef d'une demande de regularisation.
            new CasCopie("courriers les plus utilises : ARTICLE", "ARTICLE", articlesImprimes, 200),
            new CasCopie("courriers les plus utilises : ARTICLE_COMPOSITION", "ARTICLE_COMPOSITION", $"X_ARTCP_ID_ARTCL_PERE IN (SELECT ARTCL_ID_ARTCL FROM dbo.ARTICLE WHERE {articlesImprimes})", 500),
            new CasCopie("courriers les plus utilises : ARTICLE (composants)", "ARTICLE", "ARTCL_ID_ARTCL IN (SELECT c.X_ARTCP_ID_ARTCL_FILS FROM dbo.ARTICLE_COMPOSITION AS c " +
                $"WHERE c.X_ARTCP_ID_ARTCL_PERE IN (SELECT ARTCL_ID_ARTCL FROM dbo.ARTICLE WHERE {articlesImprimes}))", 500),
            new CasCopie("courriers les plus utilises : ARTICLE_CORRESP", "ARTICLE_CORRESP", "ARTCO_REGROUPEMENT IN (SELECT x.ARTCO_REGROUPEMENT FROM dbo.ARTICLE_CORRESP AS x " +
                "WHERE x.ARTCO_CODE_ARTICLE_CORRESP IN ('21-IPREQ', '21-50', '21-2', '21-141') OR x.ARTCO_CODE_ARTICLE_CORRESP LIKE '21-IPOPP%')", 200),
            new CasCopie("courriers les plus utilises : COMPATIBILITE_FJUR_PIECE", "COMPATIBILITE_FJUR_PIECE", "CPBFP_ID_CPBFP > 0", 2000),
            new CasCopie("courriers les plus utilises : NATURE_DILIGENCE_PARAM", "NATURE_DILIGENCE_PARAM", "NADIP_CODE_PARAM = 'CodeChef'", 200),
            // Le dossier d'une relance, d'une surveillance ou d'un depot d'actes : son inscrit, son commissaire aux comptes, son siege, ses exercices ; les
            // diligences, evenements et actes de sa formalite.
            new CasCopie("courriers les plus utilises : INSCRIT_PM", "INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})", 200),
            new CasCopie("courriers les plus utilises : INSCRIT_PP", "INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})", 200),
            new CasCopie("courriers les plus utilises : DIRIGEANT", "DIRIGEANT", $"DRGNT_ID_DSRCS IN ({dossiers}) AND DRGNT_FONCTION_DIRIGEANT IN ('CC', 'CCT', 'CCS')", 300),
            new CasCopie("courriers les plus utilises : EXERCICE", "EXERCICE", $"EXRCC_ID_DSRCS IN ({dossiers})", 600),
            new CasCopie("courriers les plus utilises : ETABLISSEMENT", "ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiers})", 300),
            new CasCopie("courriers les plus utilises : DILIGENCE_RCS", "DILIGENCE_RCS", $"DLGRC_ID_ACTRC IN ({actions})", 100),
            new CasCopie("courriers les plus utilises : EVENEMENT_RCS", "EVENEMENT_RCS", $"EVNRC_ID_ACTRC IN ({actions})", 200),
            new CasCopie("courriers les plus utilises : ACTE_DEPOSE", "ACTE_DEPOSE", $"ACTDP_ID_DPTRC IN ({depots})", 200),
            // L'attestation provisoire porte sur une AUTRE demande : celle dont le numero est la reference de son destinataire.
            new CasCopie("courriers les plus utilises : demandes attestees", "DEMANDE", $"DMND_NUM_DEMANDE IN ({attestees})", 50),
            new CasCopie("courriers les plus utilises : clients des demandes attestees", "EXPRIMER", $"X_EXPRM_ID_DMND IN (SELECT d.DMND_ID_DMND FROM dbo.DEMANDE AS d WHERE d.DMND_NUM_DEMANDE IN ({attestees}))", 50),
        ];
    }

    /// <summary>
    /// LES RECLAMATIONS ET LES RETOURS (lot 6 du plan-9ec7f16d, 23/12/2026) : les dernieres editions de RIG_DEV de leurs modeles dont le document (et, pour un modele
    /// RIG .html, le XML) se lit encore en GED, nees avant la copie. Pour les editions « lot 1 » (ARECLAREJ, ARECLARET, BORDACTE), celles d'avril a novembre
    /// 2026 seulement : les plus anciennes ont ete faites sous un autre code de greffe (3801, puis 9995), avec d'autres modeles. Le banc tests\EditionsCheck
    /// (Reclamations.cs) y compare les donnees et le document : la demande, son action, son dossier, ce que le greffe reclame (EVENEMENT_ATTENDU, ses motifs et
    /// ses suites), le destinataire, le depot dematerialise, la divergence et ses beneficiaires, l'inscription et sa formalite, et les articles du tarif.
    /// </summary>
    private static CasCopie[] ReclamationsDeReference()
    {
        const string editions = """
            3840362, 4206796, 4225976, 4330404, 4427496, 4427497, 4429195, 4429737, 4431589, 4431592, 4431827, 4431878, 4448237, 4448239, 4448240, 4448242,
            4448243, 4448244, 4448245, 4448246, 4448247, 4448249, 4448250, 4448393, 4448394, 4448395, 4448396, 4448439, 4448440, 4448441, 4448442, 4448443,
            4448444, 4448445, 4448446, 4448456, 4448457, 4448458, 4448459, 4450605, 4450606, 4450607,
            4431806, 4431879, 4432487, 4433050, 4433061, 4435049, 4435101, 4435102, 4435103, 4435104, 4448822, 4448823, 4448824, 4448825, 4448828, 4448829,
            4434884, 4435327, 4447154, 4448830, 4448831, 4450581
            """;
        string De(string colonne) => $"SELECT d.{colonne} FROM dbo.DEMANDE AS d JOIN dbo.DEMANDE_EDITION AS de ON de.DMNED_ID_DMND = d.DMND_ID_DMND WHERE de.DMNED_ID_DMNED IN ({editions})";
        var (demandes, actions, dossiers, inscriptions) = (De("DMND_ID_DMND"), De("DMND_ID_ACTRC"), De("DMND_ID_DSRCS"), De("DMND_ID_INSCR"));
        var attendus = $"SELECT e.EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU AS e WHERE e.EVNAT_ID_DMND IN ({demandes})";
        var formalites = De("DMND_ID_FMEDT");
        var divergences = $"SELECT v.DIVER_ID_DIVER FROM dbo.DIVERGENCE AS v WHERE v.DIVER_ID_ACTRC IN ({actions})";
        const string articles = "ARTCL_CODE_ARTICLE_RIG LIKE '__-1' OR ARTCL_CODE_ARTICLE_RIG LIKE '__-2' OR ARTCL_CODE_ARTICLE_RIG LIKE '__-50' OR ARTCL_CODE_ARTICLE_RIG LIKE '__-141' " +
                                "OR ARTCL_CODE_ARTICLE_RIG LIKE '__-84-1' OR ARTCL_CODE_ARTICLE_RIG LIKE '__-BEHISTO' OR ARTCL_CODE_ARTICLE_RIG IN ('801', '804', '809', '821', '835')";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("DEMANDE", $"DMND_ID_DMND IN ({demandes})", 100),
            ("DEMANDE_EDITION", $"DMNED_ID_DMNED IN ({editions})", 100),
            // Les autres editions de la demande : les pieces jointes d'une lettre (TexteLettre).
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({demandes})", 400),
            ("ACTION_RCS", $"ACTRC_ID_ACTRC IN ({actions})", 100),
            ("EVENEMENT_RCS", $"EVNRC_ID_ACTRC IN ({actions})", 200),
            ("CFE_LOT_ACTION", $"LOTAC_ID_ACTRC IN ({actions})", 100),
            ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})", 100),
            ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})", 100),
            ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})", 100),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiers})", 300),
            ("DIRIGEANT", $"DRGNT_ID_DSRCS IN ({dossiers})", 400),
            ("DIRIGEANT_PP", $"DRGPP_ID_DRGNT IN (SELECT g.DRGNT_ID_DRGNT FROM dbo.DIRIGEANT AS g WHERE g.DRGNT_ID_DSRCS IN ({dossiers}))", 400),
            ("DIRIGEANT_PM", $"DRGPM_ID_DRGNT IN (SELECT g.DRGNT_ID_DRGNT FROM dbo.DIRIGEANT AS g WHERE g.DRGNT_ID_DSRCS IN ({dossiers}))", 400),
            ("EVENEMENT_ATTENDU", $"EVNAT_ID_DMND IN ({demandes})", 200),
            ("EVENEMENT_ATTENDU_DETAIL", $"EVATDT_ID_EVNAT IN ({attendus})", 400),
            ("MOTIF_EVENEMENT", $"MTFEV_ID_EVNAT IN ({attendus})", 600),
            ("INFO_DESTINATAIRE", $"INFDS_ID_INFDS IN (SELECT de.DMNED_ID_INFDS FROM dbo.DEMANDE_EDITION AS de WHERE de.DMNED_ID_DMNED IN ({editions}))", 100),
            ("DEMAT_DCA", $"DMTDCA_ID_DMND IN ({demandes})", 100),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN ({De("DMND_NUM_DEMANDE")})", 100),
            ("ARTICLE_UTILISE", $"ARTUT_ID_AFFRE IN ({De("DMND_ID_AFFRE")})", 2000),
            ("VENTILATION", $"VENTI_ID_AFFRE IN ({De("DMND_ID_AFFRE")})", 400),
            ("EXPRIMER", $"X_EXPRM_ID_DMND IN ({demandes})", 100),
            ("LIGNE_RAPP_GENE", $"LRPGN_ID_DMND IN ({demandes})", 400),
            ("DIVERGENCE", $"DIVER_ID_ACTRC IN ({actions})", 50),
            ("DIVERGENCE_DETAIL", $"DIVDET_ID_DIVER IN ({divergences})", 200),
            ("BENEFICIAIRE_EFFECTIF", $"BENEF_ID_BENEF IN (SELECT t.DIVDET_ID_BENEF FROM dbo.DIVERGENCE_DETAIL AS t WHERE t.DIVDET_ID_DIVER IN ({divergences}))", 200),
            ("INSCRIPTION", $"INEDT_ID_INSCR IN ({inscriptions})", 50),
            ("DEBITEUR_END", $"DBEND_ID_INSCR IN ({inscriptions})", 100),
            ("BIEN_CONCERNE", $"BNCNC_ID_INSCR IN ({inscriptions})", 100),
            ("FORMALITE_ENDETTEMENT", $"FMEDT_ID_FMEDT IN ({formalites})", 50),
            ("ARTICLE", articles, 2000),
            ("ARTICLE_COMPOSITION", $"X_ARTCP_ID_ARTCL_PERE IN (SELECT ARTCL_ID_ARTCL FROM dbo.ARTICLE WHERE {articles})", 4000),
            ("ARTICLE", $"ARTCL_ID_ARTCL IN (SELECT c.X_ARTCP_ID_ARTCL_FILS FROM dbo.ARTICLE_COMPOSITION AS c WHERE c.X_ARTCP_ID_ARTCL_PERE IN " +
                $"(SELECT ARTCL_ID_ARTCL FROM dbo.ARTICLE WHERE {articles}))", 4000),
            ("ARTICLE_CORRESP", "ARTCO_REGROUPEMENT IN (SELECT x.ARTCO_REGROUPEMENT FROM dbo.ARTICLE_CORRESP AS x WHERE x.ARTCO_CODE_ARTICLE_CORRESP IN " +
                "('21-1', '21-2', '21-50', '21-141', '21-84-1', '21-BEHISTO'))", 200),
        ];
        return [.. tables.Select(t => new CasCopie($"reclamations et retours : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>Les signalements du portail des beneficiaires effectifs qui attendent la decision du greffe (39 dans RIG_DEV ; lot 32 du plan-9ec7f16d, 25/12/2026) : leur numero, ce qu'ils
    /// visent, l'avis du controle automatique, leurs pieces, et les beneficiaires declares au dossier, que « Divergences BEN » propose. La copie en avait 3, sans numero : l'ecran n'en montrait aucun.</summary>
    private static CasCopie[] SignalementsRecus()
    {
        const string recus = "SELECT v.DIVER_ID_DIVER FROM dbo.DIVERGENCE AS v WHERE v.DIVER_STATUS = -1";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("DIVERGENCE_DEMAT", $"DIVDMT_ID_DIVER IN ({recus})", 100),
            ("DIVERGENCE_DETAIL", $"DIVDET_ID_DIVER IN ({recus})", 200),
            ("DIVERGENCE_LIGNE_RAPPORT", $"DIVLRA_ID_DIVER IN ({recus})", 200),
            ("DIVERGENCE_PJ", $"DIVPJ_ID_DIVER IN ({recus})", 200),
            ("BENEFICIAIRE_EFFECTIF", "BENEF_ID_DSRCS IN (SELECT v.DIVER_ID_DSRCS FROM dbo.DIVERGENCE AS v WHERE v.DIVER_STATUS = -1)", 200),
        ];
        return [.. tables.Select(t => new CasCopie($"signalements recus du portail : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>Les editions de reference des modeles de prevention, d'expertise et du juge du registre (editions.md ; lot 5 du plan-30d57fd7, 24/12/2026), et les natures de document
    /// qu'un code barre d'expertise imprime en clair (VIDIGED_PARAMETRAGE, 3801_CODE_BARRE_MES).</summary>
    private static CasCopie[] DerniersModelesDemandes()
    {
        const string editions = """
            4432544, 4447353, 4447354, 4447359, 4447360, 4447365, 4447372, 4447374, 4447375, 4447384, 4447385, 4447403, 4447424, 4447431, 4447451,
            4447452, 4447760, 4448025, 4448027, 4448028, 4448029, 4448030, 4448031, 4448032, 4448033, 4448034, 4448035, 4448036, 4448037, 4448038,
            4448039, 4448040, 4448041, 4448042, 4448044, 4448045, 4448046, 4448047, 4448048, 4448054, 4448055, 4448057, 4448058, 4448059, 4448060,
            4448061, 4448065, 4448066, 4448070, 4448076, 4448078, 4448227, 4448345, 4448349
            """;
        return
        [
            new CasCopie("derniers modeles demandes : VIDIGED_PARAMETRAGE", "VIDIGED_PARAMETRAGE", "VGPRM_TYPE = 'NATURE_DOC'", 500),
            .. AffairesDesEditions("derniers modeles demandes", editions, 5),
        ];
    }

    /// <summary>
    /// LES AFFAIRES DES EDITIONS DES PROCESSUS EDIT_EPI, EDIT_INS, EDIT_EP, EDIT_EPRI, EDIT_PC ET ALL_INSCRIPTIONS_LOT2 du banc tests\EditionsCheck
    /// (ModelesHtmlProcessus.cs ; lot 10 du plan-e9308773, 19/12/2026) : la V3 y extrait le XML de donnees de chaque demande d'edition de la serie
    /// de editions.md (un modele RIG .html dont la fusion de la V3 sort identique a RIG v2), compare a celui que RIG v2 a pose en GED. Ces 188
    /// editions portent 147 demandes ; la copie du 01/12 n'en avait que 3, sans aucun DOSSIER_DEMANDE (mesure sur RIG_DEV et la copie, lecture
    /// seule). Les editions elles-memes y sont, comme la V3 en service lit les siennes (destinataire, parametres). Le moteur C++ de RIG v2
    /// trouve les entites d'une demande par DOSSIER_DEMANDE (2J instance, 2V evenement, 2P procedure collective,
    /// 2R prevention) : les entites qu'il nomme, leurs decisions, chefs de demande et de decision, appels (l'audience suit par sa cle), juges de
    /// l'instance, et de la PC ou de la prevention les dirigeants, l'entourage et les etablissements ; les parties, evenements, instances et
    /// organes suivent par les liens enfants, les mandataires, juges, adresses et entreprises par leurs cles.
    /// </summary>
    private static CasCopie[] ModelesHtmlProcessusDeReference()
    {
        const string editions = """
            4427122, 4435276,
            3948454, 4100386, 4250700, 4270802, 4270808, 4422847, 4423110, 4423124, 4423416, 4424629, 4426897, 4426899, 4426916, 4428215, 4428503,
            4428863, 4429448, 4429520, 4429626, 4429630, 4430358, 4430360, 4430806, 4431177, 4431190, 4431305, 4431353, 4431447, 4431463, 4431466,
            4431813, 4432107, 4432109, 4432554, 4432699, 4432702, 4432704, 4433018, 4433384, 4433503, 4433504, 4446290, 4447168, 4447173, 4447177,
            4447178, 4447180, 4447182, 4447224, 4447239, 4447240, 4447242, 4447244, 4447246, 4447247, 4447249, 4447250, 4447253, 4447254, 4447256,
            4447257, 4447258, 4447259, 4447260, 4447262, 4447263, 4447264, 4447265, 4447267, 4447273, 4447279, 4447280, 4447281, 4447282, 4447296,
            4447298, 4447343, 4447347, 4447352, 4447362, 4447363, 4447364, 4447370, 4447371, 4447377, 4447388, 4447390, 4447396, 4447404, 4447406,
            4447411, 4447412, 4447443, 4447455, 4447456, 4447457, 4447458, 4447461, 4447466, 4447469, 4447470, 4447473, 4447475, 4447502, 4447508,
            4447519, 4447520, 4447525, 4447529, 4447574, 4447577, 4447584, 4447617, 4447622, 4447627, 4447630, 4447644, 4447658, 4447674, 4447675,
            4447677, 4447752, 4447897, 4447898, 4447900, 4447901, 4447903, 4447904, 4447905, 4447906, 4447907, 4447913, 4447919, 4447930, 4447932,
            4447933, 4447934, 4447938, 4447939, 4447946, 4447948, 4447951, 4447954, 4447956, 4447958, 4447969, 4447970, 4447996, 4448010, 4448104,
            4448156, 4448158, 4448163, 4448189, 4448202, 4448226, 4448255, 4448258, 4448264, 4448275, 4448277, 4448279, 4448280, 4448403, 4448404,
            4448405, 4448509, 4448529, 4448552, 4448561, 4448563, 4448566, 4448567, 4448569, 4449440, 4449442, 4449460, 4450654, 4450874, 4451239,
            4451243, 4451510, 4451519, 4451618, 4451813, 4451866, 4453031, 4453076
            """;
        return
        [
            // Pli 4427122 : l'index de l'ordonnance, sans le PDF du courrier historique.
            new CasCopie("editions des processus de reference : VIDIGED_INDEX", "VIDIGED_INDEX", "VGIDX_ID_VGIDX = 278395", 1),
            .. AffairesDesEditions("editions des processus de reference", editions, 1),
        ];
    }

    /// <summary>Les editions <paramref name="editions"/> et les entites judiciaires de leurs demandes ; <paramref name="ampleur"/> multiplie les plafonds de lignes.</summary>
    internal static CasCopie[] AffairesDesEditions(string nom, string editions, int ampleur, string? demandesNommees = null)
    {
        // Des demandes nommees au lieu d'editions : une demande judiciaire n'en a pas toujours (IMPLEG par instance, lot 25 du plan-9ec7f16d).
        var demandes = demandesNommees ?? $"SELECT de.DMNED_ID_DMND FROM dbo.DEMANDE_EDITION AS de WHERE de.DMNED_ID_DMNED IN ({editions})";
        string Sequence(string code) => $"SELECT TRY_CONVERT(int, dd.DSSDM_VALEUR_SEQUENCEUR) FROM dbo.DOSSIER_DEMANDE AS dd " +
                                        $"WHERE dd.DSSDM_CODE_SEQUENCEUR = '{code}' AND dd.DSSDM_ID_DMND IN ({demandes})";
        var evenements = $"{Sequence("2V")} UNION SELECT TRY_CONVERT(int, e.EVNPR_ID_EVNPR) FROM dbo.EVENEMENT_PROCEDURE AS e JOIN dbo.DEMANDE_EDITION AS de " +
                         $"ON de.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC' AND de.DMNED_VALEUR_ID_SOURCE = e.EVNPR_NUMERO_SOURCE WHERE de.DMNED_ID_DMNED IN ({editions})";
        // L'acte source d'une edition : un code d'entite et son NUMERO_SOURCE (la decision d'EDIT_DJ, la publicite d'EDIT_PUB, l'annonce d'EDIT_BODAC).
        string Sources(string entites) => $"SELECT de.DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION AS de WHERE de.DMNED_CODE_ENTITE_SOURCE IN ({entites}) AND de.DMNED_ID_DMNED IN ({editions})";
        var instances = $"{Sequence("2J")} UNION SELECT e.EVNPR_ID_INSTN FROM dbo.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_EVNPR IN ({evenements}) "
                        // L'affaire de LA decision imprimee : une demande qui en rend plusieurs n'en nomme qu'une (2J).
                        + $"UNION SELECT j.DCJDC_ID_INSTN FROM dbo.DECISION_JUDICIAIRE AS j WHERE j.DCJDC_NUMERO_SOURCE IN ({Sources("'DECI_JUDICIAIRE', 'DECISION_JUD'")})";
        var principales = $"SELECT i.INSTN_ID_INSTN_INSTANCE_PRINCIPA FROM dbo.INSTANCE AS i WHERE i.INSTN_ID_INSTN IN ({instances})";
        var pcs = $"{Sequence("2P")} UNION SELECT i.INSTN_ID_PRCLL FROM dbo.INSTANCE AS i WHERE i.INSTN_ID_INSTN IN ({instances}) " +
                  $"UNION SELECT e.EVNPR_ID_PRCLL FROM dbo.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_EVNPR IN ({evenements})";
        var preventions = $"{Sequence("2R")} UNION SELECT i.INSTN_ID_PREVE FROM dbo.INSTANCE AS i WHERE i.INSTN_ID_INSTN IN ({instances}) " +
                          $"UNION SELECT e.EVNPR_ID_PREVE FROM dbo.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_EVNPR IN ({evenements})";
        // Le dossier d'une PC, d'une prevention, ou nomme par la demande : un cas par source. Reunies en un seul filtre, leurs 470 editions repetees a chaque niveau depassent ce que
        // SQL Server sait compiler (erreur 8623 sur INSCRIT_PM, deux fois sur deux le 24/12/2026) : le complement entier s'annulait.
        string[] dossiers =
        [
            $"SELECT p.PRCLL_ID_DSRCS FROM dbo.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_PRCLL IN ({pcs}) AND p.PRCLL_ID_DSRCS IS NOT NULL",
            $"SELECT p.PREVE_ID_DSRCS FROM dbo.PREVENTION AS p WHERE p.PREVE_ID_PREVE IN ({preventions}) AND p.PREVE_ID_DSRCS IS NOT NULL",
            Sequence("R"),
        ];
        var recues = $"{Sequence("3E")} UNION SELECT TRY_CONVERT(int, s.V) FROM ({Sources("'IM_INSCR'")}) AS s(V)";
        var compositions = $"SELECT a.APPAF_ID_CMAUD FROM dbo.APPEL_AFFAIRE AS a WHERE a.APPAF_ID_INSTN IN ({instances}) AND a.APPAF_ID_CMAUD IS NOT NULL";
        var mesures = $"{Sequence("2F")} UNION SELECT e.EVNPR_ID_MSINS FROM dbo.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_EVNPR IN ({evenements}) AND e.EVNPR_ID_MSINS IS NOT NULL";
        // Une table liee a la PC ou a la prevention : un cas par lien. Un seul filtre avec un OU a pris 139 s sur RIG_DEV (DIRIGEANT_PC ; plus de neuf minutes pour
        // BODACC), et l'union des deux y echoue (« the query processor ran out of internal resources », ENTOURAGE_PC), le 22/12/2026.
        (string, string, int)[] DePcOuPrevention(string table, string prefixe, int lignes) =>
            [(table, $"{prefixe}_ID_PRCLL IN ({pcs})", lignes), (table, $"{prefixe}_ID_PREVE IN ({preventions})", lignes)];
        var commandees = $"SELECT c.CMDEND_ID_ENTRP FROM dbo.COMMANDE_ETAT_ENDETTEMENT AS c WHERE c.CMDEND_ID_DMND IN ({demandes})";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("DEMANDE", $"DMND_ID_DMND IN ({demandes})", 200),
            ("DEMANDE_EDITION", $"DMNED_ID_DMNED IN ({editions})", 200),
            ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN ({demandes})", 2000),
            ("EVENEMENT_PROCEDURE", $"EVNPR_ID_EVNPR IN ({evenements})", 400),
            ("INSTANCE", $"INSTN_ID_INSTN IN ({instances})", 400),
            ("INSTANCE", $"INSTN_ID_INSTN IN ({principales})", 100),
            ("PROCEDURE_COLLECTIVE", $"PRCLL_ID_PRCLL IN ({pcs})", 300),
            ("PREVENTION", $"PREVE_ID_PREVE IN ({preventions})", 100),
            ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN ({instances} UNION {principales})", 3000),
            ("DECISION_JUDICIAIRE", $"DCJDC_NUMERO_SOURCE IN ({Sources("'DECI_JUDICIAIRE', 'DECISION_JUD'")})", 200),
            ("CHEF_DEMANDE", $"CHFDM_ID_INSTN IN ({instances})", 3000),
            ("CHEF_DECISION", $"CHDCS_ID_CHFDM IN (SELECT c.CHFDM_ID_CHFDM FROM dbo.CHEF_DEMANDE AS c WHERE c.CHFDM_ID_INSTN IN ({instances}))", 3000),
            ("APPEL_AFFAIRE", $"APPAF_ID_INSTN IN ({instances})", 3000),
            ("INSTANCE_JUGE", $"JUGIN_ID_INSTN IN ({instances})", 1000),
            // L'ordonnance d'une demande au Tresor et son montant ; les audiences des autres affaires de la procedure (« Date Audience » d'une fiche PC). Lot 21 du plan-30d57fd7.
            ("TPG_ORDONNANCE", $"TPGOR_ID_DCJDC IN (SELECT j.DCJDC_ID_DCJDC FROM dbo.DECISION_JUDICIAIRE AS j WHERE j.DCJDC_NUMERO_SOURCE IN ({Sources("'DECI_JUDICIAIRE', 'DECISION_JUD'")}))", 200),
            ("APPEL_AFFAIRE", $"APPAF_ID_INSTN IN (SELECT i.INSTN_ID_INSTN FROM dbo.INSTANCE AS i WHERE i.INSTN_ID_PRCLL IN ({pcs}) AND i.INSTN_NUM_ROLE LIKE '%F%')", 5000),
            ("GERER_PC", $"GRRPC_ID_PREVE IN ({preventions})", 500),
            .. DePcOuPrevention("DIRIGEANT_PC", "DRGPC", 2000),
            .. DePcOuPrevention("ENTOURAGE_PC", "ERGPC", 2000),
            // Les contrôleurs de la procédure (« Organes de la PC », lot 21 du plan-30d57fd7).
            ("INTERVENANT_PC", $"INTRP_ID_PRCLL IN ({pcs})", 2000),
            .. DePcOuPrevention("ETABLISSEMENT_PC", "ETBPC", 2000),
            // Ce que lisent les processus qui partent d'un acte (FluxActesJudiciaires.cs, conv-3072) : aucun ne suit par les liens d'une instance ou d'une PC.
            ("PUBLICITE", $"PBLCT_ID_PBLCT IN ({Sequence("2U")}) OR PBLCT_NUMERO_SOURCE IN ({Sources("'PUBLICITE'")})", 100),
            ("BODACC", $"BDCCR_ID_BDCRC IN ({Sequence("2C")})", 100),
            ("BODACC", $"BDCCR_NUMERO_SOURCE IN ({Sources("'BODACC'")})", 100),
            ("BODACC", $"BDCCR_ID_EVNPR IN (SELECT e.EVNPR_ID_EVNPR FROM dbo.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_PRCLL IN ({pcs}))", 400),
            ("ETAPE_CALENDRIER", $"ETPCA_ID_INSTN IN ({instances})", 200),
            ("ENCAISSEMENT", $"ENCMT_ID_ENCMT IN ({Sequence("5E")})", 50),
            ("CREANCE_TRANSITOIRE", $"CRTRA_ID_CRTRA IN (SELECT i.INSTN_ID_CRTRA FROM dbo.INSTANCE AS i WHERE i.INSTN_ID_INSTN IN ({instances}))", 100),
            ("ARTICLE_UTILISE", $"ARTUT_ID_AFFRE IN (SELECT i.INSTN_ID_AFFRE FROM dbo.INSTANCE AS i WHERE i.INSTN_ID_INSTN IN ({instances}))", 2000),
            .. DePcOuPrevention("CHIFFRES_PC", "CHFPC", 200),
            .. DePcOuPrevention("NOTE_PROCEDURE", "NTPRC", 1000),
            ("ETRE_JUGE_COMM", $"ETJCM_ID_PREVE IN ({preventions})", 200),
            // L'expertise d'un courrier EDIT_MESUR (sequenceur 2F, sinon la mesure de son evenement), ses experts, ses comptes et ses evenements ; le depot d'une prevention
            // (2D) ; les recours d'une ordonnance (lot 13 du plan-9ec7f16d).
            ("MESURE", $"MSINS_ID_MSINS IN ({mesures})", 100),
            ("PARTICIPANT", $"PRTCP_ID_MSINS IN ({mesures})", 200),
            ("COMPTE_MESURE", $"CPTME_ID_MSINS IN ({mesures})", 500),
            ("EVENEMENT_PROCEDURE", $"EVNPR_ID_MSINS IN ({mesures})", 1000),
            ("DEPOT_PC", $"DPTPC_ID_DPTPC IN ({Sequence("2D")})", 200),
            // La societe inscrite d'une procedure ou d'une prevention (« Inscrit PM »), son capital ; l'histoire entiere de l'instance et de la procedure ; ce qu'un courrier rare lit.
            .. dossiers.Select(d => ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({d})", 300)),
            .. dossiers.Select(d => ("CAPITAL", $"CPTL_ID_INSPM IN (SELECT i.INSPM_ID_INSPM FROM dbo.INSCRIT_PM AS i WHERE i.INSPM_ID_DSRCS IN ({d}))", 300)),
            .. dossiers.Select(d => ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({d})", 300)),
            ("ACTIVITE", $"ACTVT_ID_DSRCS IN ({Sequence("R")})", 300),
            ("EVENEMENT_PROCEDURE", $"EVNPR_ID_INSTN IN ({instances})", 5000),
            ("EVENEMENT_PROCEDURE", $"EVNPR_ID_PRCLL IN ({pcs})", 8000),
            ("ELEMENT_ACTIF", $"ELMAC_ID_PRCLL IN ({pcs})", 200),
            ("GERER_PC", $"GRRPC_ID_PRCLL IN ({pcs})", 1000),
            ("ETRE_JUGE_COMM", $"ETJCM_ID_PRCLL IN ({pcs})", 1000),
            // Aucune cle etrangere de GERER_PC ne tire son mandataire : un mandataire nouveau du greffe manquait a la copie.
            ("MANDATAIRE_PC", $"MNDPC_ID_MNDPC IN (SELECT g.GRRPC_ID_MNDPC FROM dbo.GERER_PC AS g WHERE g.GRRPC_ID_PRCLL IN ({pcs}))", 300),
            ("MANDATAIRE_PC", $"MNDPC_ID_MNDPC IN (SELECT g.GRRPC_ID_MNDPC FROM dbo.GERER_PC AS g WHERE g.GRRPC_ID_PREVE IN ({preventions}))", 300),
            ("CASIER_JUDICIAIRE", $"CSRJD_ID_CSRJD IN ({Sequence("J")})", 50),
            ("COMPOSITION", $"CMPST_ID_CMAUD IN ({compositions})", 500),
            ("SIEGER", $"SGR_ID_CMAUD IN ({compositions})", 1000),
            ("TRANSACTION_BANQUE", $"TRSCT_ID_ENCMT IN ({Sequence("5E")})", 50),
            ("EVENEMENT_ATTENDU", $"EVNAT_ID_DMND IN ({Sequence("T")} UNION {demandes})", 200),
            ("MOTIF_EVENEMENT", $"MTFEV_ID_EVNAT IN (SELECT a.EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU AS a WHERE a.EVNAT_ID_DMND IN ({Sequence("T")} UNION {demandes}))", 400),
            ("VOIE_RECOURS", $"VRCRS_ID_DCJDC IN (SELECT d.DCJDC_ID_DCJDC FROM dbo.DECISION_JUDICIAIRE AS d WHERE d.DCJDC_ID_INSTN IN ({instances}))", 500),
            // Les pieces numerisees que liste une fiche d'affaire, l'inscription recue en masse d'un bordereau (source IM_INSCR), le depot dematerialise d'une lettre d'envoi (lot 21 du plan-30d57fd7).
            ("VIDIGED_INDEX", $"VGIDX_TYPE_ENTITE = 'INSTANCE' AND VGIDX_ID_ENTITE IN ({instances})", 3000),
            ("VIDIGED_INDEX", $"VGIDX_TYPE_ENTITE = 'PROCEDURE_COLLECTIVE' AND VGIDX_ID_ENTITE IN ({pcs})", 6000),
            ("VIDIGED_PARAMETRAGE", "VGPRM_TYPE IN ('ETAT', 'NATURE_DOC', 'DEPOSANT')", 1000),
            ("EDI_IM_INSCRIPTION", $"IMINS_ID_IMINS IN ({recues})", 200),
            ("EDI_IM_ORIGINE", $"IMORI_ID_IMINS IN ({recues})", 200),
            ("EDI_IM_DEBITEUR", $"IMDEB_ID_IMINS IN ({recues})", 200),
            // La diligence d'une formalite surveillee (« info 123100 » : FluxSurveillancesRcs.SurveillanceAsync) ; le dossier et les etablissements de l'entreprise d'un etat
            // d'endettement commande (« AdresseSiege » : FluxInscriptions.EnteteEtatAsync). Lot 24 du plan-30d57fd7.
            ("DILIGENCE_RCS", $"DLGRC_ID_ACTRC IN (SELECT dm.DMND_ID_ACTRC FROM dbo.DEMANDE AS dm WHERE dm.DMND_ID_DMND IN ({demandes}))", 200),
            ("COMMANDE_ETAT_ENDETTEMENT", $"CMDEND_ID_DMND IN ({demandes})", 200),
            ("DOSSIER_RCS", $"DSSRC_ID_RPRTR IN ({commandees})", 200),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN (SELECT ds.DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS AS ds WHERE ds.DSSRC_ID_RPRTR IN ({commandees}))", 2000),
            ("DEMAT_DAS", $"DMTDAS_ID_DMND IN ({demandes})", 200),
        ];
        return [.. tables.Select(t => new CasCopie($"{nom} : {t.Table}", t.Table, t.Filtre, t.Lignes * ampleur))];
    }

    /// <summary>
    /// LES AFFAIRES DES DOCUMENTS D'INSCRIPTION ET D'ENDETTEMENT du banc tests\EditionsCheck (Inscriptions.cs ; lot 5 du plan-9ec7f16d, 22/12/2026) :
    /// la V3 y extrait le XML de donnees des processus ALL_INSCRIPTIONS_LOT2, ETAT_ENDETTEMENT et EDIT_INSCR, et rend les etats « RPT_ETAT_* » des
    /// commandes. Chaque edition a son XML et son document dans la GED de RIG_DEV et date d'avant la copie du 01/12/2026. Suivent : les demandes,
    /// leurs demandes meres et celles de leur affaire (la demande CINS principale et sa facture), les inscriptions qu'elles nomment et celles de
    /// l'entreprise d'un etat d'endettement commande, avec tout ce qu'une inscription porte (creance, creanciers, debiteurs, actes, biens, mentions,
    /// radiation, warrant, notes, acteurs), les evenements attendus et leurs motifs, les inscriptions en masse (EDI_IM_*), et le parametrage des
    /// types d'inscription en entier (662 lignes dans RIG_DEV, la copie en avait 200 : les titres et textes des etats y sont).
    /// </summary>
    private static CasCopie[] InscriptionsDeReference()
    {
        // Les identifiants en clair : filtres par sous-requete, SQL Server parcourait DEMANDE et DEMANDE_EDITION en entier (plus de 10 minutes).
        const string demandes = """
            5568975, 5577790, 5682696, 5773840, 5776615, 5906553, 5931084, 6058400, 6071671, 6071674, 6128893, 6467929, 6468662,
            6503448, 6812209, 6920047, 6971093, 6988773, 6990455, 7006344, 7023015, 7023917, 7024173, 7024183, 7024682, 7024688,
            7024706, 7028588, 7028607, 7028742, 7029062, 7029071, 7029073, 7029167, 7029220, 7029330, 7029421, 7029885, 7030085,
            7032840, 7032841, 7036137, 7036696, 7036697, 7040703, 7051741, 7053964, 7060446, 7060724, 7067192, 7067404, 7069689,
            7077947, 7078128, 7078166, 7078722, 7079434, 7079458, 7079522
            """;
        // Les precedentes, leurs demandes meres et celles de leur affaire.
        const string toutes = """
            5568972, 5568975, 5577789, 5577790, 5682678, 5682696, 5682701, 5773833, 5773840, 5776615, 5906553, 5931084, 6058400,
            6071662, 6071671, 6071673, 6071674, 6088771, 6100055, 6124603, 6128893, 6297870, 6467929, 6468662, 6469766, 6503448,
            6812209, 6920047, 6971093, 6988773, 6990455, 7006344, 7023015, 7023917, 7024173, 7024183, 7024682, 7024688, 7024706,
            7028588, 7028607, 7028742, 7029062, 7029071, 7029073, 7029167, 7029220, 7029329, 7029330, 7029421, 7029885, 7030085,
            7032840, 7032841, 7036137, 7036696, 7036697, 7040703, 7051741, 7053964, 7060446, 7060448, 7060724, 7067192, 7067404,
            7069689, 7077947, 7078128, 7078166, 7078722, 7078723, 7079434, 7079458, 7079521, 7079522
            """;
        // Les entreprises des etats commandes (CMDEND_ID_ENTRP), les inscriptions recues en masse (source IM_INSCR, sequenceur 3E).
        const string entreprises = "21615, 50167, 66778, 67058, 71982, 85486, 115120, 149068, 187493, 198438, 204230";
        const string enMasse = "89619, 89620, 90128, 90614, 90622, 90658, 90667, 90668";
        const string inscriptions = $"SELECT dm.DMND_ID_INSCR FROM dbo.DEMANDE AS dm WHERE dm.DMND_ID_DMND IN ({toutes}) " +
                                    $"UNION SELECT db.DBEND_ID_INSCR FROM dbo.DEBITEUR_END AS db WHERE db.DBEND_ID_RPRTR IN ({entreprises})";
        const string biens = $"SELECT b.BNCNC_ID_BNCNC FROM dbo.BIEN_CONCERNE AS b WHERE b.BNCNC_ID_INSCR IN ({inscriptions})";
        // Les adresses des creanciers et des domiciles elus n'ont pas de cle etrangere dans RIG_DEV (en clair aussi). Celles des demandes reclamees sans
        // inscription (seconde liste), et leurs entreprises, ne sont nommees que dans la saisie interrompue des demandes 7036697 et 7069689.
        const string adresses = """
            93359, 93449, 93670, 95384, 96546, 99899, 101926, 105049, 133453, 133869, 154870, 158621, 159875, 216029, 255408, 270155, 278052, 280969,
            291790, 315151, 319628, 320120, 321280, 322485, 322509, 362918, 433950, 446546, 455830, 470483, 499120, 501613, 656086, 721175, 752398,
            763785, 774678, 776333, 846779, 873682,
            95031, 131216, 362764, 945830, 952846
            """;
        const string entreprisesSaisies = "209700, 242209";
        const string attendus = $"SELECT ev.EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU AS ev WHERE ev.EVNAT_ID_DMND IN ({demandes})";
        const string dossiers = $"SELECT ds.DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS AS ds WHERE ds.DSSRC_ID_RPRTR IN ({entreprises}, {entreprisesSaisies})";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("INSCRIPTION_PARAMETRE", "1 = 1", 2000),
            ("DEMANDE", $"DMND_ID_DMND IN ({toutes})", 400),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({toutes})", 1500),
            ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN ({demandes})", 400),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN (SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({toutes}))", 200),
            ("EXPRIMER", $"X_EXPRM_ID_DMND IN ({toutes})", 400),
            ("INSCRIPTION", $"INEDT_ID_INSCR IN ({inscriptions})", 500),
            ("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN ({adresses})", 100),
            ("ENTREPRISE", $"ENTRP_ID_RPRTR IN ({entreprisesSaisies})", 10),
            ("CREANCIER_REPERTO", "CRRPR_ID_CRRPR IN (333, 697)", 2),
            ("CREANCIER", $"CREND_ID_INSCR IN ({inscriptions})", 1000),
            ("DEBITEUR_END", $"DBEND_ID_INSCR IN ({inscriptions})", 1000),
            ("ACTE_ENDETTEMENT", $"ACEND_ID_INSCR IN ({inscriptions})", 1000),
            ("BIEN_CONCERNE", $"BNCNC_ID_INSCR IN ({inscriptions})", 1000),
            ("PARTS_NANTIES", $"PRTNA_ID_BNCNC IN ({biens})", 200),
            ("MENTION_MARGINALE", $"MNMRG_ID_INSCR IN ({inscriptions})", 1000),
            ("RADIATION_TOTALE", $"RDTTL_ID_INSCR IN ({inscriptions})", 500),
            ("WARRANT", $"WARRAN_ID_INSCR IN ({inscriptions})", 100),
            ("ZONE_NOTE", $"ZNNT_ID_INSCR IN ({inscriptions})", 1000),
            ("ACTEUR_INSCRIPTION", $"ACTINS_ID_INSCR IN ({inscriptions})", 100),
            ("EVENEMENT_ATTENDU", $"EVNAT_ID_DMND IN ({demandes})", 200),
            ("EVENEMENT_ATTENDU_DETAIL", $"EVATDT_ID_EVNAT IN ({attendus})", 400),
            ("MOTIF_EVENEMENT", $"MTFEV_ID_EVNAT IN ({attendus})", 400),
            ("COMMANDE_ETAT_ENDETTEMENT", $"CMDEND_ID_DMND IN ({demandes})", 100),
            ("DOSSIER_RCS", $"DSSRC_ID_RPRTR IN ({entreprises}, {entreprisesSaisies})", 100),
            ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})", 100),
            ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})", 100),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiers})", 500),
            ("NON_INSCRIT", $"NINSC_ID_RPRTR IN ({entreprises}, {entreprisesSaisies})", 100),
            ("EDI_IM_INSCRIPTION", $"IMINS_ID_IMINS IN ({enMasse})", 100),
            ("EDI_IM_ORIGINE", $"IMORI_ID_IMINS IN ({enMasse})", 100),
            ("EDI_IM_DEBITEUR", $"IMDEB_ID_IMINS IN ({enMasse})", 100),
        ];
        return [.. tables.Select(t => new CasCopie($"documents d'inscription de reference : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LES FACTURES DE REFERENCE du banc tests\EditionsCheck (Factures.cs ; lot 2 du plan-e9308773, 19/12/2026) : la V3 y refait la facture
    /// FACT_3_IMP de treize editions de RIG_DEV dont RIG v2 a range le PDF, nees avant la copie du 01/12/2026 (une ligne nee apres n'entre pas) et
    /// dont l'affaire n'a pas bouge apres l'edition (mesure sur RIG_DEV, lecture seule). La facture imprime le resume de son AFFAIRE : les
    /// demandes de l'affaire, ses factures (leurs articles suivent par l'enfant d'une facture), ses ventilations (l'encaissement en parent, ses
    /// autres ventilations en enfants, l'affaire en parent) et leurs reversements INPI ; le client et l'adresse de la facture n'ont pas de cle
    /// etrangere dans RIG_DEV : cas a part (les adresses du client suivent par l'enfant d'un client). Et le tarif (ARTICLE : 467 des 6 090
    /// articles de RIG_DEV dans la copie du 01/12) de leurs codes d'article : le type d'un article (titre, prestation) et sa nomenclature.
    /// </summary>
    private static CasCopie[] FacturesDeReference()
    {
        const string factures = "'26-020384', '26-019471', '26-022319', '26-019489', '26-021602', '26-019473', '26-019474', '26-019423', '26-019412', " +
                                 "'26-019378', '26-019355', '26-011385', '25-090336', '26-018280'";
        const string affaires = "SELECT d.DMND_ID_AFFRE FROM dbo.DEMANDE AS d JOIN dbo.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE " +
                                $"WHERE f.FACTU_NUMERO_FACTURE IN ({factures})";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("DEMANDE", $"DMND_ID_AFFRE IN ({affaires})", 200),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN (SELECT d.DMND_NUM_DEMANDE FROM dbo.DEMANDE AS d WHERE d.DMND_ID_AFFRE IN ({affaires}))", 100),
            ("VENTILATION", $"VENTI_ID_AFFRE IN ({affaires})", 200),
            ("INPI_REVERSEMENTS", $"INPIRV_ID_ENCMT IN (SELECT v.VENTI_ID_ENCMT FROM dbo.VENTILATION AS v WHERE v.VENTI_ID_AFFRE IN ({affaires}))", 50),
            ("CLIENT", $"CLIEN_ID_CLIEN IN (SELECT FACTU_ID_CLIEN FROM dbo.FACTURE WHERE FACTU_NUMERO_FACTURE IN ({factures}))", 20),
            ("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN (SELECT FACTU_ID_ADRBS FROM dbo.FACTURE WHERE FACTU_NUMERO_FACTURE IN ({factures}))", 20),
            ("ARTICLE", "ARTCL_CODE_ARTICLE_RIG = 'LIBRE' OR ARTCL_CODE_ARTICLE_RIG IN (SELECT a.ARTUT_CODE_ARTICLE FROM dbo.ARTICLE_UTILISE AS a " +
                        $"JOIN dbo.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = a.ARTUT_NUMERO_FACTURE JOIN dbo.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE " +
                        $"WHERE d.DMND_ID_AFFRE IN ({affaires}))", 2000),
        ];
        return [.. tables.Select(t => new CasCopie($"factures de reference : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LES BORDEREAUX DE NUMERISATION DE REFERENCE du banc tests\EditionsCheck (DocumentsWord.cs ; lot 4 du plan-e9308773, 19/12/2026) : la V3 y
    /// refait le bordereau CDCA_2_IMP de six depots des comptes de RIG_DEV dont RIG v2 a range le document entre le 28/04 et le 23/11/2026 (avant,
    /// RIG_DEV editait sous le greffe 3801 et ses documents ne sont plus dans GED_RIG ; apres le 01/12, la copie ne les a pas) : un acte (7072426,
    /// 7036791, 7034159, 7038273), deux actes et publicite restreinte (7031976), dossier de type D1 (7029864). Mesure sur la copie du 01/12
    /// (lecture seule) : il manquait l'inscrit PM, les etablissements et les evenements RCS de plusieurs d'entre eux. La demande, son action RCS,
    /// le depot (et celui qu'il annule), ses actes, son exercice, ses evenements, le dossier et son inscrit, ses etablissements, le DEMAT_DCA ;
    /// adresses et entreprises suivent en parents.
    /// </summary>
    private static CasCopie[] BordereauxDeReference()
    {
        const string demandes = "7072426, 7036791, 7034159, 7038273, 7031976, 7029864";
        const string actions = $"SELECT DMND_ID_ACTRC FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes})";
        const string depots = $"SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions})";
        const string dossiers = $"SELECT DMND_ID_DSRCS FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes})";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("DEMANDE", $"DMND_ID_DMND IN ({demandes})", 6),
            ("ACTION_RCS", $"ACTRC_ID_ACTRC IN ({actions})", 6),
            ("DEPOT_RCS", $"DPTRC_ID_DPTRC IN ({depots}) OR DPTRC_NUM_DEPOT IN (SELECT r.DPTRC_NUM_DEPOT_ANNULE FROM dbo.DEPOT_RCS AS r WHERE r.DPTRC_ID_DPTRC IN ({depots}))", 12),
            ("ACTE_DEPOSE", $"ACTDP_ID_DPTRC IN ({depots})", 30),
            ("EXERCICE", $"EXRCC_ID_EXRCC IN (SELECT r.DPTRC_ID_EXRCC FROM dbo.DEPOT_RCS AS r WHERE r.DPTRC_ID_DPTRC IN ({depots}))", 6),
            ("EVENEMENT_RCS", $"EVNRC_ID_ACTRC IN ({actions})", 20),
            ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})", 6),
            ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})", 12),
            ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})", 12),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN ({dossiers})", 60),
            ("DEMAT_DCA", $"DMTDCA_ID_DMND IN ({demandes})", 6),
        ];
        return [.. tables.Select(t => new CasCopie($"bordereaux de numerisation de reference : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LES DOSSIERS DES KBIS DE REFERENCE du banc tests\EditionsCheck (Kbis.cs ; lot 3 du plan-e9308773, 19/12/2026) : la V3 y compose l'extrait Kbis
    /// depuis sa base, compare a celui que RIG v2 a imprime (edition KBISXML_1_PDF en GED, ou KBIS_XML.KBIS_PDF). Mesure sur la copie du 01/12
    /// (lecture seule) : AATLANTIDE (1994B01022) n'y avait que son inscrit et ses etablissements, les cinq autres rien. Le dossier en entier pour
    /// ce que l'extrait lit (<see cref="DossierEntier"/>, sans ses editions, notes et beneficiaires), et les noms de domaine de l'inscrit.
    /// </summary>
    private const string DossiersKbis = """
        SELECT s.DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS AS s
        WHERE s.DSSRC_NUM_GESTION IN ('1994B01022', '2015D00863', '2022A01620', '2020B00686', '2024B00566', '2011B00953')
        """;

    private static CasCopie[] KbisDeReference()
    {
        string[] horsExtrait = ["DEMANDE_EDITION", "NOTE_DOSSIER_RCS", "NOTE_ACTION_RCS", "BENEFICIAIRE_EFFECTIF", "BEN_EFFEC_MODAL_CTRL",
                                "BENEFICIAIRE_EFFECTIF_HISTO", "BEN_EFFEC_MODAL_CTRL_HISTO", "RBE_DATA", "TNS",
                                "TNS_BENEFICIAIRE", "CONTRAT_APPUI", "INSAISISSABILITE"];
        return [new("kbis de reference : DOSSIER_RCS", "DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({DossiersKbis})", 6),
            .. DossierEntier().Where(c => !horsExtrait.Contains(c.Table)).Select(c => c with
            {
                Nom = c.Nom.Replace("dossier des taches", "kbis de reference", StringComparison.Ordinal),
                Filtre = c.Filtre.Replace(GrappeCopie.Marque, DossiersKbis, StringComparison.Ordinal),
            }),
            new("kbis de reference : NOMDOMAINE_PM", "NOMDOMAINE_PM",
                $"NODOMPM_ID_INSPM IN (SELECT p.INSPM_ID_INSPM FROM dbo.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS IN ({DossiersKbis}))", 50)];
    }

    /// <summary>
    /// LES MINUTES DE REFERENCE du banc tests\EditionsCheck (Minutes.cs ; lot 4 du plan-e9308773, 19/12/2026) : les cinq decisions prononcees a
    /// l'audience 29028 du 24/03/2026 (449665, 449917, 449920, 449921, 449922), dont RIG v2 a range la minute (JGTM) le 20/03/2026 ; la copie du
    /// 01/12 n'en avait qu'une, sans son document REDA ni son jugement redige (mesure sur la copie, lecture seule). Et la decision 448842, dont la
    /// minute demandee le 25/05/2026 (edition 4432476) n'a jamais ete produite : « Visualiser » la fait fabriquer par la V3. Et les decisions 447081
    /// et 447085 de l'impression legale D2623800018 (26/08/2026), dont RIG v2 a garde les minutes 4435282 et 4435283. Les decisions, leur
    /// appel delibere et prononce, leur document REDA, le jugement redige de la GED, leurs annotations, l'edition 4432476 ; instances, audiences
    /// et compositions suivent en parents.
    /// </summary>
    private static CasCopie[] MinutesDeReference()
    {
        const string decisions = "449665, 449917, 449920, 449921, 449922, 448842, 447081, 447085";
        const string documents = $"SELECT DCMDS_NUM_DOCUMENT_1 FROM dbo.DOCUMENT_DOSSIER WHERE DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER IN ({decisions})";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("DECISION_JUDICIAIRE", $"DCJDC_ID_DCJDC IN ({decisions})", 8),
            ("APPEL_AFFAIRE", $"APPAF_ID_APPAF IN (SELECT DCJDC_ID_APPAF_PRONONCER FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({decisions})) " +
                              $"OR APPAF_ID_APPAF IN (SELECT DCJDC_ID_APPAF_DELIBERER FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC IN ({decisions}))", 16),
            ("DOCUMENT_DOSSIER", $"DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER IN ({decisions})", 8),
            ("GED_RIG", $"GDRG_NUM_DOCUMENT IN ({documents})", 8),
            ("ANNOTATION", $"ANNOT_ID_DCJDC IN ({decisions})", 40),
            ("DEMANDE", "DMND_ID_DMND IN (SELECT DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = 4432476)", 1),
            ("DEMANDE_EDITION", "DMNED_ID_DMNED = 4432476", 1),
        ];
        return [.. tables.Select(t => new CasCopie($"minutes de reference : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LA PUBLICITE EN ATTENTE DE REFERENCE de « Publicités en attente » et de son impression legale (EcrivainPublicitesEnAttente ; conv-2904,
    /// 20/12/2026) : la publicite 9926 de RIG_DEV (role 2026F00096, prononce du 31/03/2026), NON TRAITEE dans RIG_DEV, ses evenements deja crees,
    /// et sa decision 449462 « Révisé à rendre », type PLJ.SAUV (nature Tribunal digital JUGEMENT), jugement redige en GED : « Traiter les
    /// publicités » y pose sa minute, que « Visualiser » fait assembler par le Word du poste. Les publicites de l'audience du 24/03/2026 (minutes de
    /// reference) sont toutes traitees dans RIG_DEV (5 sur 5, mesure du 20/12/2026) : leur geste ne se rejoue pas sans changer les donnees.
    /// </summary>
    private static CasCopie[] PubliciteEnAttenteDeReference()
    {
        const string jugement = "SELECT DCMDS_NUM_DOCUMENT_1 FROM dbo.DOCUMENT_DOSSIER WHERE DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER = 449462";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL = 28277", 1),
            ("INSTANCE", "INSTN_ID_INSTN = 494314", 1),
            ("APPEL_AFFAIRE", "APPAF_ID_APPAF IN (436384, 439778)", 2),
            ("EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR IN (1715035, 1715038)", 2),
            ("EVENEMENT_PROCEDURE_EN_ATTENTE", "EVNPA_ID_EVNPA = 9926", 1),
            ("DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC = 449462", 1),
            ("DOCUMENT_DOSSIER", "DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER = 449462", 1),
            ("GED_RIG", $"GDRG_NUM_DOCUMENT IN ({jugement})", 1),
            ("ANNOTATION", "ANNOT_ID_DCJDC = 449462", 10),
        ];
        return [.. tables.Select(t => new CasCopie($"publicite en attente de reference : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LES PUBLICITES DE L'AUDIENCE DU 24/03/2026 (conv-2904, 20/12/2026 ; refus du controle final : « le geste d'impression produit les minutes de
    /// l'audience du 24/03/2026 ») : les publicites 9959, 9986, 9987, 9988 et 9989 de RIG_DEV, une par decision de <see cref="MinutesDeReference"/>
    /// (449665, 449917, 449920, 449921, 449922), traitees dans RIG_DEV le 24/03/2026 entre 13 h 57 et 14 h 16 par « Publicités en attente » (ses
    /// minutes : 4431085, 4431219, 4431259, 4431329, 4431442), avec leurs PC, leurs instances et leurs evenements deja crees. Elles entrent TRAITEES,
    /// comme dans RIG_DEV : la liste ne les montre pas. Pour rejouer le geste, une copie a soi les remet non traitees (mesure du 20/12/2026).
    /// </summary>
    private static CasCopie[] PublicitesDeLAudienceDu24Mars()
    {
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL IN (27547, 27949, 27950, 27951, 28026)", 5),
            ("INSTANCE", "INSTN_ID_INSTN IN (488571, 490036, 492595, 492612, 492622)", 5),
            ("EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR IN (1716277, 1716280, 1716856, 1716857, 1716860, 1716861, 1716864, 1716865, 1716871, 1716873)", 10),
            ("EVENEMENT_PROCEDURE_EN_ATTENTE", "EVNPA_ID_EVNPA IN (9959, 9986, 9987, 9988, 9989)", 5),
        ];
        return [.. tables.Select(t => new CasCopie($"publicites de l'audience du 24/03/2026 : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LA RECHERCHE PAR LE NOM D'UNE PROCEDURE COLLECTIVE (CommandesWebCheck, BaseRechercheRequi.cs ; 26/12/2026) : RIG v2 trouve une entreprise par un mot que seule sa procedure porte
    /// (son enseigne, son ancien nom). Cinq procedures de RIG_DEV sur les 3 000 dernieres : elles, leurs dossiers, et les mots de leurs entreprises. Avant, la copie n'avait que les
    /// 200 premieres lignes de l'index : la comparaison jouait zero recherche.
    /// </summary>
    private static CasCopie[] RechercheParNomDeProcedure()
    {
        const string procedures = "27598, 26966, 26946, 26656, 25881";
        const string entreprises = $"SELECT PRCLL_ID_RPRTR FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN ({procedures})";
        (string Table, string Filtre)[] tables =
        [
            ("PROCEDURE_COLLECTIVE", $"PRCLL_ID_PRCLL IN ({procedures})"),
            ("DOSSIER_RCS", $"DSSRC_ID_RPRTR IN ({entreprises})"),
            ("INSCRIT_PP", $"INSPP_ID_DSRCS IN (SELECT DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_RPRTR IN ({entreprises}))"),
            ("NON_INSCRIT", $"NINSC_ID_RPRTR IN ({entreprises})"),
            ("RIG_MOTS_DIRECTEURS_ENTRP", $"MDENTRP_ID_RPRTR IN ({entreprises})"),
        ];
        return [.. tables.Select(t => new CasCopie($"recherche par le nom d'une procedure : {t.Table}", t.Table, t.Filtre, 500))];
    }

    /// <summary>Les lignes liees de <see cref="ProcedureTemoin"/> (359 instances) et de <see cref="InscriptionTemoin"/>. Les instances, evenements,
    /// parties, juges et mandataires de la procedure suivent par les liens enfants de l'elargissement.</summary>
    private static CasCopie[] ProcedureEtInscription()
    {
        const string pc = $"SELECT PRCLL_ID_PRCLL FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC = {ProcedureTemoin}";
        const string instances = $"SELECT INSTN_ID_INSTN FROM dbo.INSTANCE WHERE INSTN_ID_PRCLL IN ({pc})";
        const string inscription = $"SELECT INEDT_ID_INSCR FROM dbo.INSCRIPTION WHERE INEDT_NUM_INSCRIPTION = {InscriptionTemoin}";
        (string Table, string Filtre)[] tables =
        [
            ("PROCEDURE_COLLECTIVE", $"PRCLL_NUM_PC = {ProcedureTemoin}"),
            ("CHIFFRES_PC", $"CHFPC_ID_PRCLL IN ({pc})"),
            ("CREANCE_PC", $"CRNPC_ID_PRCLL IN ({pc})"),
            ("DIRIGEANT_PC", $"DRGPC_ID_PRCLL IN ({pc})"),
            ("ELEMENT_ACTIF", $"ELMAC_ID_PRCLL IN ({pc})"),
            ("ENTOURAGE_PC", $"ERGPC_ID_PRCLL IN ({pc})"),
            ("ETABLISSEMENT_PC", $"ETBPC_ID_PRCLL IN ({pc})"),
            ("INTERVENANT_PC", $"INTRP_ID_PRCLL IN ({pc})"),
            ("NOTE_PROCEDURE", $"NTPRC_ID_PRCLL IN ({pc}) OR NTPRC_ID_INSTN IN ({instances})"),
            ("PC_ETAT_HISTO", $"PETHT_ID_PRCLL IN ({pc})"),
            ("APPEL_AFFAIRE", $"APPAF_ID_INSTN IN ({instances})"),
            ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN ({instances})"),
            ("CHEF_DEMANDE", $"CHFDM_ID_INSTN IN ({instances})"),
            // La piece numerisee d'une procedure ou d'une instance : son index, le document est dans VidiGED.
            ("VIDIGED_INDEX", $"(VGIDX_TYPE_ENTITE = 'PROCEDURE_COLLECTIVE' AND VGIDX_ID_ENTITE IN ({pc})) OR (VGIDX_TYPE_ENTITE = 'INSTANCE' AND VGIDX_ID_ENTITE IN ({instances}))"),
            ("INSCRIPTION", $"INEDT_NUM_INSCRIPTION = {InscriptionTemoin}"),
            ("ACTE_ENDETTEMENT", $"ACEND_ID_INSCR IN ({inscription})"),
            ("ACTEUR_INSCRIPTION", $"ACTINS_ID_INSCR IN ({inscription})"),
            ("BIEN_CONCERNE", $"BNCNC_ID_INSCR IN ({inscription})"),
            ("CREANCIER", $"CREND_ID_INSCR IN ({inscription})"),
            ("DEBITEUR_END", $"DBEND_ID_INSCR IN ({inscription})"),
            ("DOCUMENT_FIGE", $"DCMFG_ID_INSCR IN ({inscription})"),
            ("FORMALITE_ENDETTEMENT", $"FMEDT_ID_INSCR IN ({inscription})"),
            ("INSCRIPTION_GED_ANNEXES", $"INSGA_ID_INSCR IN ({inscription})"),
            ("MENTION_MARGINALE", $"MNMRG_ID_INSCR IN ({inscription})"),
            ("RADIATION_TOTALE", $"RDTTL_ID_INSCR IN ({inscription})"),
            ("WARRANT", $"WARRAN_ID_INSCR IN ({inscription})"),
            ("ZONE_NOTE", $"ZNNT_ID_INSCR IN ({inscription})"),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_INSCR IN ({inscription}))"),
        ];
        return [.. tables.Select(t => new CasCopie($"procedure et inscription des taches : {t.Table}", t.Table, t.Filtre, 5_000))];
    }

    /// <summary>
    /// ORDONNANCES PRESIDENTIELLES A FACTURER (lot 6 du plan-2e5c5f29, 22/12/2026) : la copie n'avait aucune ligne « Ordonnance à facturer »
    /// (OrdonnancesPresidentV2.AFacturerSql : 0 sur 50 261 instances, 57 relances IDCA), les ecrans « Injonctions comptes annuels » et
    /// « Injonctions bénéficiaires » montraient leurs exemples. Deux instances que cette regle trouve sur RIG_DEV (mesure du 22/12/2026, lecture
    /// seule ; 604 SDCA, 7 SDBE) : 487764 (2025OP06268, SAS HALIO INVEST, dossier 149270, ordonnance OPDCAASTRE « astreinte liquidee »,
    /// article 24-DCAINJF_ASTR) et 487548 (2025OP06209, SARL LA FERME DE THOUDIERE, dossier 41746, OPLIQDBE10, 24-DBEINJF_ASTR) -- leurs
    /// decisions (la derniere dit l'ordonnance), leur relance d'injonction (diligence, action et dossier suivent par leurs cles) et leurs
    /// appels ; parties et affaire suivent l'instance.
    /// Lot 7 du meme plan (22/12/2026, RIG_DEV en lecture seule) : 487548 est DEJA facturee -- MJUD D2534501988 du 11/12/2025, facture
    /// 25-087435 (24-DBEINJF_ASTR...), DMND_FACTURE reste a 0 comme pour 45 des 2 305 MJUD facturees depuis 2025 ; la regle, qui ne lisait que
    /// DMND_FACTURE, la proposait encore, comme 46 des 604 lignes SDCA. Sa demande, ses liens (2J, 2W) et sa facture entrent donc dans la
    /// copie : la regle corrigee ne la montre plus. La ligne DBE vraiment a facturer : 487557 (2025OP06218, GFA DU MAY, dossier 41087,
    /// retrait du role OPRETDBE, article 24-DBEINJF_DEPO), sans MJUD.
    /// </summary>
    private static CasCopie[] OrdonnancesPresidentAFacturer()
    {
        const string instances = "487764, 487548, 487557";
        const string factureeDe487548 = "D2534501988";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("INSTANCE", $"INSTN_ID_INSTN IN ({instances})", 3),
            ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN ({instances})", 15),
            ("RELANCE_RCS", $"RLCRC_ID_INSTN IN ({instances})", 15),
            ("APPEL_AFFAIRE", $"APPAF_ID_INSTN IN ({instances})", 15),
            ("DEMANDE", $"DMND_NUM_DEMANDE = '{factureeDe487548}'", 1),
            ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN (SELECT d.DMND_ID_DMND FROM dbo.DEMANDE d WHERE d.DMND_NUM_DEMANDE = '{factureeDe487548}')", 5),
            ("FACTURE", $"FACTU_NUM_DEMANDE = '{factureeDe487548}'", 1),
        ];
        return [.. tables.Select(t => new CasCopie($"ordonnances presidentielles a facturer : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// LES TEMOINS DE « NOUVELLE ORDONNANCE PRÉSIDENTIELLE » ET DE « SAISIR LE RÉSULTAT » (lot 2 du plan-9ec7f16d, 22/12/2026) : ce que RIG v2 a ecrit
    /// pour le meme geste, a comparer a la V3 -- une OPE saisie (D2607700698, OPRAG 2026OP01093) et une OPE_TRIDIG acceptee (7028591) ; trois
    /// MJUDS qui ne sont pas des renvois : un delibere D08 (D2608300602, 2026J00082), une astreinte rendue DCAASTREINTE (D2607801399) et une
    /// decision seule RETROLNPAI (D2608301498). Parties, evenements, appels et decisions suivent l'instance. Et les tarifs OPREQ de la
    /// facture d'une ordonnance (18-, 26-...), leur correspondance de periode et leurs composants, coupes a la copie du 01/12 ; ceux du changement de juge
    /// (CHGTJC) et les articles des evenements, en entier (CEP_ARTICLE : 200 des 704 lignes dans la copie, NJCCHJC absent -- pas de facture).
    /// </summary>
    private static CasCopie[] OrdonnancesEtResultatsDeReference()
    {
        const string instances = "497575, 498019, 497353, 488962, 492523", demandes = "7021723, 7028591, 7029169, 7023741, 7030030";
        const string tarifs = "SELECT a.ARTCL_ID_ARTCL FROM dbo.ARTICLE a WHERE a.ARTCL_CODE_ARTICLE_RIG LIKE '%OPREQ%' OR a.ARTCL_CODE_ARTICLE_RIG LIKE '%CHGTJC' OR a.ARTCL_CODE_ARTICLE_RIG IN ('822', '802')";
        const string composants = $"SELECT c.X_ARTCP_ID_ARTCL_FILS FROM dbo.ARTICLE_COMPOSITION c WHERE c.X_ARTCP_ID_ARTCL_PERE IN ({tarifs})";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("INSTANCE", $"INSTN_ID_INSTN IN ({instances})", 5),
            ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN ({instances})", 15),
            ("APPEL_AFFAIRE", $"APPAF_ID_INSTN IN ({instances})", 15),
            ("EVENEMENT_PROCEDURE", $"EVNPR_ID_INSTN IN ({instances})", 40),
            ("COMPOSITION", "CMPST_ID_ADNC IN (28396, 28625)", 10),
            ("DEMANDE", $"DMND_ID_DMND IN ({demandes})", 5),
            ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN ({demandes})", 20),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({demandes})", 30),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN (SELECT d.DMND_NUM_DEMANDE FROM dbo.DEMANDE d WHERE d.DMND_ID_DMND IN ({demandes}))", 5),
            ("ARTICLE", $"ARTCL_CODE_ARTICLE_RIG LIKE '%OPREQ%' OR ARTCL_CODE_ARTICLE_RIG LIKE '%CHGTJC' OR ARTCL_ID_ARTCL IN ({composants})", 200),
            ("ARTICLE_COMPOSITION", $"X_ARTCP_ID_ARTCL_PERE IN ({tarifs})", 300),
            ("ARTICLE_CORRESP", "ARTCO_REGROUPEMENT LIKE 'R-OPREQ%' OR ARTCO_REGROUPEMENT LIKE '%CHGTJC'", 60),
            ("CEP_ARTICLE", "1 = 1", 1500),
        ];
        return [.. tables.Select(t => new CasCopie($"ordonnances et resultats d'audience de reference : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// CONTESTATIONS DU JUGE-COMMISSAIRE A RENDRE, AVEC LEUR CABINET (lot 6 du plan-2e5c5f29, 22/12/2026) : les 15 contestations JRJC sans decision
    /// de la copie n'avaient aucun appel (10 de 2005, appels absents de la copie ; 5 creees dans la V3) -- « Ordonnances du juge-commissaire »
    /// les montrait toutes « sans cabinet », son filtre « Juge-commissaire du cabinet » vide. RIG_DEV (22/12/2026, lecture seule) : 495 des 538
    /// contestations sans decision ont un appel au cabinet et son juge (LecteurOrdonnancesJugeCommissaire, la meme regle). Les 5 plus recentes de
    /// chacun des 4 juges les plus charges (LECROQ 119, GONON 96, SIVERA 81, ROZAND 48 ; le juge de l'audience du dernier appel) : leurs appels
    /// (audience et juge suivent par leurs cles, l'instance aussi) et leur creance transitoire (sans cle etrangere dans RIG_DEV).
    /// </summary>
    private static CasCopie[] ContestationsJugeCommissaireACabinet()
    {
        const string contestations =
            "SELECT c.INSTN_ID_INSTN FROM (SELECT i.INSTN_ID_INSTN, ROW_NUMBER() OVER (PARTITION BY x.AUDNC_ID_JUG ORDER BY i.INSTN_ID_INSTN DESC) AS k " +
            "FROM dbo.INSTANCE i JOIN dbo.CODE_AFFAIRE ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE " +
            "CROSS APPLY (SELECT TOP (1) au.AUDNC_ID_JUG FROM dbo.APPEL_AFFAIRE ap JOIN dbo.AUDIENCE_CABINET au ON au.AUDNC_ID_ADNC = ap.APPAF_ID_ADNC " +
            "WHERE ap.APPAF_ID_INSTN = i.INSTN_ID_INSTN ORDER BY au.AUDNC_DATE DESC, au.AUDNC_HEURE DESC, au.AUDNC_ID_ADNC DESC) x " +
            "WHERE ca.R_CODEAFFAIR_TYPE_NUM_ROLE = 'JRJC' AND i.INSTN_ID_CRTRA IS NOT NULL AND x.AUDNC_ID_JUG IN (3041, 3009, 2938, 3026) " +
            "AND NOT EXISTS (SELECT 1 FROM dbo.DECISION_JUDICIAIRE d WHERE d.DCJDC_ID_INSTN = i.INSTN_ID_INSTN)) c WHERE c.k <= 5";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("APPEL_AFFAIRE", $"APPAF_ID_INSTN IN ({contestations})", 100),
            ("CREANCE_TRANSITOIRE", $"CRTRA_ID_CRTRA IN (SELECT i.INSTN_ID_CRTRA FROM dbo.INSTANCE i WHERE i.INSTN_ID_INSTN IN ({contestations}))", 20),
        ];
        return [.. tables.Select(t => new CasCopie($"contestations du juge-commissaire a rendre : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    /// <summary>
    /// L'ELARGISSEMENT DE LA COPIE (OptionsCopie.Elargir ; lot 2 du plan « copie de dev enrichie », 29/11/2026). La copie reduite ne
    /// garde que les 200 premieres lignes de chaque table et leurs parents ; une copie complete de RIG_DEV ne tient pas sur ce poste
    /// (mesure du 29/11/2026 : 860 tables, 129,7 millions de lignes, 63 Go ; la copie lit 26 000 lignes/s, soit 83 min pour
    /// les lignes seules, avant le transfert -- estime a 2 h 20 au moins, docs\reconstruction\recopie.md). Elle s'elargit :
    ///  - les tables de reference en entier (CODE_EVE_PRO avait 200 de ses 645 codes, dont 9 des 35 codes avec depot) ;
    ///  - les liens sans cle etrangere dans RIG_DEV, fermes vers le parent : la demande d'une facture (0 des 200 factures copiees ne
    ///    l'avait, 200 dans RIG_DEV), le courriel et la ligne d'edition d'une trace d'envoi ;
    ///  - les lignes ENFANTS des lignes copiees, pour les liens metier : les parties d'une instance (export Excel des instances), les
    ///    lignes d'une facture, les pieces d'un depot, la ventilation d'un encaissement, et d'une procedure collective ses instances,
    ///    evenements, juges-commissaires et mandataires ; les evenements d'une instance ;
    ///  - des lignes choisies pour chaque cas qu'un geste du parcours exige (<see cref="CasCopie"/>), mesures sur RIG_DEV le 29/11/2026 ;
    ///  - les dossiers entiers derriere les demandes qui attendent (<see cref="DossierEntier"/>), la procedure collective et l'inscription des
    ///    taches judiciaires (<see cref="ProcedureEtInscription"/>). Sans lien enfant sur DOSSIER_RCS : la copie a 11 355 dossiers.
    /// Le changer suffit : le prochain donnees-dev.ps1 ajoute ce qui manque aux bases en place (<see cref="CompleterCopie"/>).
    /// </summary>
    public static ElargissementCopie Elargissement { get; } = new()
    {
        ReferencesEntieres = true,
        LiensNonDeclares =
        [
            new("FACTURE", ["FACTU_NUM_DEMANDE"], "DEMANDE", ["DMND_NUM_DEMANDE"]),
            new("EMAIL_ENVOI_TRACE", ["EMTRC_ID_EMAILENV"], "EMAIL_ENVOYE", ["EMAILENV_ID_EMAILENV"]),
            new("EMAIL_ENVOI_TRACE", ["EMTRC_ID_LGEDT"], "LIGNE_EDITION", ["LGEDT_ID_LGEDT"]),
            // La demande d'un article (aucune cle etrangere dans RIG_DEV) : la facture d'une demande tarifee se lit et s'emet par elle.
            new("ARTICLE_UTILISE", ["ARTUT_NUM_DEMANDE"], "DEMANDE", ["DMND_NUM_DEMANDE"]),
            // L'adresse de base d'une adresse de client (CLIAD_ID_ADRBS, sans cle dans CLIENT_ADRESSE.sql) : avec l'enfant CLIENT_ADRESSE
            // ci-dessous.
            new("CLIENT_ADRESSE", ["CLIAD_ID_ADRBS"], "ADRESSE_BASE", ["ADRBS_ID_ADRBS"]),
            // L'adresse d'une immatriculation a l'etranger, sans cle elle aussi : l'import refuse la ligne dont l'adresse manque (rcs.ImmatriculationExterieure, lot 27 du plan-ed72ac5b).
            new("HORS_RESSORT", ["HRRSS_ID_ADRBS"], "ADRESSE_BASE", ["ADRBS_ID_ADRBS"]),
            // Le registre scelle d'une inscription, sans cle lui aussi : la V3 en a une (rcs.InscriptionRegistre.IdRegistreAuthentique, meme lot).
            new("INSCRIPTION_RCS", ["INSRC_ID_RGAUT"], "REGISTRE_AUTHENTIQUE", ["RGAUT_ID_RGAUT"]),
            // L'adresse d'un creancier et celle d'un creancier du repertoire, sans cle elles aussi : la V3 en a une (rcs.PartieSurete, rcs.Identite, lot 28).
            new("CREANCIER", ["CREND_ID_ADRBS"], "ADRESSE_BASE", ["ADRBS_ID_ADRBS"]),
            new("CREANCIER_REPERTO", ["CRRPR_ID_ADRBS"], "ADRESSE_BASE", ["ADRBS_ID_ADRBS"]),
            // Les adresses d'une creance recue d'un mandataire, sans cle elles aussi : la V3 en a une (pcol.CreanceRecue). Mesure le 01/01/2027 : 32 creances et
            // 12 contestations rejetees a l'import, le jeu entier refuse (lot 24 du plan-30d57fd7).
            new("CREANCE_TRANSITOIRE", ["CRTRA_ID_ADRBS_CR"], "ADRESSE_BASE", ["ADRBS_ID_ADRBS"]),
            new("CREANCE_TRANSITOIRE", ["CRTRA_ID_ADRBS_MAND"], "ADRESSE_BASE", ["ADRBS_ID_ADRBS"]),
            // La demande d'une saisie en cours, sans cle elle aussi (rcs.SaisieDemande, lot 29).
            new("ETAPE", ["ETP_IDDMD"], "DEMANDE", ["DMND_ID_DMND"]),
            // Le dossier et l'entreprise d'une prevention, sans cle eux aussi : la V3 en a une (pcol.Prevention, lot 22).
            new("PREVENTION", ["PREVE_ID_DSRCS"], "DOSSIER_RCS", ["DSSRC_ID_DSRCS"]),
            new("PREVENTION", ["PREVE_ID_RPRTR"], "ENTREPRISE", ["ENTRP_ID_RPRTR"]),
            // Le client d'une facture et la facture d'une lettre de reclamation, sans cle eux aussi : la V3 en a une (fac.Facture, fac.FraisAFacturer, lot 7). 0 orphelin dans RIG_DEV ; la
            // copie reduite avait 11 factures sans leur client et 160 lettres sans leur facture (31/12/2026).
            new("FACTURE", ["FACTU_ID_CLIEN"], "CLIENT", ["CLIEN_ID_CLIEN"]),
            new("RECLAMATION_REFUS_A_FACTURER", ["RRAFA_NUMERO_FACTURE"], "FACTURE", ["FACTU_NUMERO_FACTURE"]),
            // La demande qui a fait envoyer un Kbis, sans cle elle aussi : la V3 en a une (edi.KbisTransmis, lot 24) ; 129 Kbis sur 200 avaient perdu la leur dans la copie reduite (01/01/2027).
            new("KBIS_XML", ["KBIS_ID_DMND"], "DEMANDE", ["DMND_ID_DMND"]),
            // Le bordereau d'une annonce de journal, l'adresse du cedant d'une annonce, l'acte ou l'inscription d'un envoi a l'INPI, sans cle eux aussi (edi.Annonce, edi.AnnonceContenu, edi.Transmission,
            // meme lot). Mesure le 01/01/2027 : 330 annonces, 2 textes et 199 envois sans leur parent dans la copie reduite ; dans RIG_DEV, 0, 0, et 178 envois sur 874 917.
            new("PUBLICITE", ["PBLCT_ID_BRDRJ"], "BORDEREAU_JAL", ["BRDRJ_ID_BRDRJ"]),
            new("BODACC_RCS_XML", ["BDCRCX_ID_ADRBS_EC"], "ADRESSE_BASE", ["ADRBS_ID_ADRBS"]),
            new("INPI_TRANS_DEPOT_IMR", ["ITDI_ID_ACDPS"], "ACTE_DEPOSE", ["ACTDP_ID_ACDPS"]),
            new("INPI_TRANS_DEPOT_IMR", ["ITDI_ID_INSRC"], "INSCRIPTION_RCS", ["INSRC_ID_INSRC"]),
            // La demande, le dossier, l'instance et l'audience d'un depot dematerialise, sans cle eux aussi : la V3 en a une (edi.DepotDemat, edi.DemandeRenvoi, edi.EchangeDepot, edi.StructureAvocat,
            // lot 33). Mesure le 01/01/2027 : 433 depots, 83 renvois, 8 suites et 81 avocats sans leur parent dans la copie reduite ; ces parents existent dans RIG_DEV.
            new("DEMAT_DAS", ["DMTDAS_ID_DMND_PJ"], "DEMANDE", ["DMND_ID_DMND"]),
            new("DEMAT_LIASSE_CFE", ["DMTLCF_ID_DSRCS"], "DOSSIER_RCS", ["DSSRC_ID_DSRCS"]),
            new("DEMAT_RSM", ["DMTRSM_ID_DMND"], "DEMANDE", ["DMND_ID_DMND"]),
            new("DEMAT_RAPTURE", ["RAPTU_ID_AUDNC"], "AUDIENCE_CABINET", ["AUDNC_ID_ADNC"]),
            new("DEMAT_RAPTURE", ["RAPTU_ID_INSTN"], "INSTANCE", ["INSTN_ID_INSTN"]),
            new("WEB_DEMANDE", ["WDMND_ID_INSTN"], "INSTANCE", ["INSTN_ID_INSTN"]),
            new("DEMAT_RPJC_REN", ["RPJCR_ID_AUDIENCE_CHOISIE"], "AUDIENCE_CABINET", ["AUDNC_ID_ADNC"]),
            new("DEMAT_RPJC_REN_HISTO", ["RPJCRH_ID_RPJCR"], "DEMAT_RPJC_REN", ["RPJCR_ID_RPJCR"]),
            new("CNBF_CORRESP_STRUCTURE", ["CNBFC_ID_RPJCI"], "DEMAT_RPJC_INS", ["RPJCI_ID_RPJCI"]),
            // La demande d'un envoi d'ordonnances au Tresor, le juge et le greffier d'un memoire, la decision de sa ligne, sans cle eux aussi : la V3 en a une (fac.DemandeTresor). 0 orphelin dans RIG_DEV ; une copie
            // reduite perdait 24 envois sur 30 et les 6 memoires, et l'import entier etait refuse (02/01/2027).
            new("TPG_DEMANDE_TRESOR", ["TPGDT_ID_DMND_MERE"], "DEMANDE", ["DMND_ID_DMND"]),
            new("OTIJ_MEMOIRE", ["OTJME_ID_JUG"], "JUGE", ["JUG_ID_JUG"]),
            new("OTIJ_MEMOIRE", ["OTJME_ID_GRASS"], "GREFFIER_ASSERMENTE", ["GRASS_ID_GRASS"]),
            new("OTIJ_LIGNE", ["OTJLI_ID_DCJDC"], "DECISION_JUDICIAIRE", ["DCJDC_ID_DCJDC"]),
        ],
        Enfants =
        [
            new("PARTIE", ["PRT_ID_INSTN"], "INSTANCE", ["INSTN_ID_INSTN"]),
            new("EVENEMENT_PROCEDURE", ["EVNPR_ID_INSTN"], "INSTANCE", ["INSTN_ID_INSTN"]),
            new("ARTICLE_UTILISE", ["ARTUT_NUMERO_FACTURE"], "FACTURE", ["FACTU_NUMERO_FACTURE"]),
            new("ACTE_DEPOSE", ["ACTDP_ID_DPTRC"], "DEPOT_RCS", ["DPTRC_ID_DPTRC"]),
            new("VENTILATION", ["VENTI_ID_ENCMT"], "ENCAISSEMENT", ["ENCMT_ID_ENCMT"]),
            new("INSTANCE", ["INSTN_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            new("EVENEMENT_PROCEDURE", ["EVNPR_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            new("ETRE_JUGE_COMM", ["ETJCM_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            new("ETRE_JUGE_COMM_EN_ATTENTE", ["ETJCMA_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            new("GERER_PC", ["GRRPC_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            // Le dossier d'une annonce BODACC (rec.ActionRegistre.IdAnnonceBodacc) : sans lui, « Modifier l'annonce » de la Surveillance
            // BODACC est refuse (« Sans dossier RCS »).
            new("ACTION_RCS", ["ACTRC_ID_BDCRC"], "BODACC", ["BDCCR_ID_BDCRC"]),
            // Les adresses d'un client copie (une facture, une ventilation l'amenent comme parent, sans elles) : sans elles, la facture d'un
            // depot ne reconnait pas le client divers du siege et en cree un second (FacturationV2.SiegeAsync, Client.Sauve de RIG v2 :
            // GetClientTypeClientAutreQueC lit CLIENT_ADRESSE) -- mesure le 03/12/2026, lot 3 du plan-0b5d53ce : DI00571350 (NVO RH)
            // copie sans son adresse 864223, un DCA valide sur la copie a cree DI00578736.
            // fix-ok: cause mesuree par l'ecran Factures (GET /ecrans-main/3801/factures/2023B01379, qui lit fac.AdresseDeClient) : copie du
            // 03/12 06:37 sans cette regle, DI00571350 « adresse: "" » ; copie du 03/12 11:10 avec elle, « 10 Rue du Louvasset 38500 VOIRON »,
            // et le DCA de NVO RH y facture DI00571350, le client de la facture RIG v2 26-022773.
            new("CLIENT_ADRESSE", ["CLIAD_ID_CLIEN"], "CLIENT", ["CLIEN_ID_CLIEN"]),
            // Les parties d'une inscription, et la commande d'une demande d'etat. fix-ok: cause mesuree le 30/12/2026 (lot 10 du plan-502d009e) -- la copie avait
            // INSCRIPTION sans ses parties : 1 007 inscriptions sur 1 376 sans debiteur (260863, 260862, 260021... en ont un dans RIG_DEV), et 126 etats
            // d'endettement sans leur commande : « État demandé » vide au registre des requisitions.
            new("DEBITEUR_END", ["DBEND_ID_INSCR"], "INSCRIPTION", ["INEDT_ID_INSCR"]),
            new("CREANCIER", ["CREND_ID_INSCR"], "INSCRIPTION", ["INEDT_ID_INSCR"]),
            new("COMMANDE_ETAT_ENDETTEMENT", ["CMDEND_ID_DMND"], "DEMANDE", ["DMND_ID_DMND"]),
            // Le depot qui porte une demande de renvoi du Tribunal Digital : la V3 n'a pas de renvoi sans depot (edi.DemandeRenvoi, lot 33 du plan-ed72ac5b).
            new("DEMAT_TRIBUNAL_DIGITAL_CREFO", ["DTDCREFO_ID_DTDREN"], "DEMAT_TRIBUNAL_DIGITAL_REN", ["DTDREN_ID_DTDREN"]),
        ],
        Cas =
        [
            // Comptabilisation : des factures a comptabiliser, reliees a leur demande et a son affaire (3 438 dans RIG_DEV).
            new("factures a comptabiliser reliees a leur demande", "FACTURE",
                "FACTU_DATE_COMPTABILISATION IS NULL AND FACTU_NUM_DEMANDE IN (SELECT d.DMND_NUM_DEMANDE FROM dbo.DEMANDE d " +
                "JOIN dbo.AFFAIRE a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE)", 40),
            // Les actes qu'un type d'inscription admet (PROC_CINS) : 877 lignes dans RIG_DEV, sans colonne R_, donc coupees a 200 -- les types A a F seuls,
            // et la « Nature de l'acte » d'un nantissement de fonds (N) n'avait aucun choix (plan-502d009e, lot 2, 30/12/2026).
            new("actes admis par type d'inscription", "COMPATIBILITE_TYPEINS_ACTEEND", "1 = 1", 2000),
            new("procedures collectives a examiner pour la cloture", "PROCEDURE_COLLECTIVE", PcAExaminer, 30),   // 603 dans RIG_DEV
            new("procedures collectives avec juge-commissaire non bloquees", "PROCEDURE_COLLECTIVE", PcJugeNonBloquee, 30),   // 9 830
            // Convocations (PROC_GCONV), lot 16 du plan-0b5d53ce (04/12/2026) : la chaine que l'ecran lit n'etait pas dans la copie du 01/12
            // (aucune instance relancee avec appel au cabinet et LRAR). Les appels au cabinet de 20 instances a citer, leurs relances, les
            // editions de leurs evenements (la LRAR suit par sa cle) et les exercices de leurs diligences ; audiences, instances,
            // diligences, actions et dossiers suivent par leurs cles, les evenements et les parties par les enfants d'une instance.
            new("convocations a citer : appels au cabinet", "APPEL_AFFAIRE",
                $"APPAF_ID_INSTN IN ({ConvocationsACiter}) AND APPAF_ID_ADNC IS NOT NULL", 60),
            new("convocations a citer : relances RCS", "RELANCE_RCS", $"RLCRC_ID_INSTN IN ({ConvocationsACiter})", 60),
            new("convocations a citer : editions des evenements", "DEMANDE_EDITION",
                $"DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC' AND DMNED_VALEUR_ID_SOURCE IN (SELECT e.EVNPR_NUMERO_SOURCE FROM dbo.EVENEMENT_PROCEDURE e " +
                $"WHERE e.EVNPR_ID_INSTN IN ({ConvocationsACiter}))", 400),
            new("convocations a citer : exercices des diligences", "EXERCICE",
                $"EXRCC_ID_DLGRC IN (SELECT r.RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS r WHERE r.RLCRC_ID_INSTN IN ({ConvocationsACiter}))", 60),
            // Le PARAMETRAGE DES EDITIONS en entier (meme lot) : la citation lit les editions de son code d'evenement (CEP_EDITION), leurs
            // parametres et maquettes, l'huissier institutionnel (DESTINATAIRE_INSTITUTIONNEL, H_LAPORTE dans RIG_DEV) et les lots. Coupes
            // a 200 lignes, la citation etait refusee « Il faut paramétrer un destinataire de type H sur la maquette du code événement
            // CITATION » (copie du 04/12/2026, 02:56). Moins d'1 Mo dans RIG_DEV : 1 454, 943, 1 092, 26 et 61 lignes, chacune a sa cle.
            new("parametrage des editions : editions des codes d'evenement", "CEP_EDITION", "1 = 1", 5000),
            new("parametrage des editions : parametres", "PARAMETRE_EDITION", "1 = 1", 5000),
            new("parametrage des editions : maquettes", "MAQUETTE", "1 = 1", 5000),
            new("parametrage des editions : destinataires institutionnels", "DESTINATAIRE_INSTITUTIONNEL", "1 = 1", 500),
            new("parametrage des editions : lots", "LOT", "1 = 1", 500),
            // Courriels envoyes : toutes les etapes des envois partis (27 envois, 263 traces dans RIG_DEV).
            new("courriels envoyes", "EMAIL_ENVOI_TRACE",
                "EMTRC_CORRELATION_ID IN (SELECT t.EMTRC_CORRELATION_ID FROM dbo.EMAIL_ENVOI_TRACE t WHERE t.EMTRC_ETAPE = 'EMAIL_ENVOYE')", 500),
            new("commandes web validees avec leur flux", "COMMANDE_WEB", CommandesWebValidees, 50),   // 44
            new("editions des commandes web validees", "DEMANDE_EDITION",
                $"DMNED_ID_DMND IN (SELECT c.CMDWB_ID_DMND FROM dbo.COMMANDE_WEB c WHERE {CommandesWebValidees.Replace("CMDWB_", "c.CMDWB_")})", 200),   // 69
            // Voir un PDF : les archives PDF les plus recentes, de 2 Mo au plus (16 285 PDF archives dans RIG_DEV, aucun parmi les 200 premiers).
            // Cherchees parmi les 100 000 dernieres entrees : sur toute la table (6,8 millions de lignes, 8 Go), ce cas prenait 236 s (17/12/2026).
            new("archives GED en PDF", "GED_RIG",
                "GDRG_ID_GED_RIG > (SELECT MAX(g.GDRG_ID_GED_RIG) - 100000 FROM dbo.GED_RIG g) AND LOWER(LTRIM(RTRIM(GDRG_EXTENSION))) = 'pdf' AND GDRG_FICHIER IS NOT NULL AND DATALENGTH(GDRG_FICHIER) <= 2000000", 20,
                "GDRG_DATE_ARCHIVAGE DESC"),
            // Lot 8 du meme plan (29/11/2026), mesures sur RIG_DEV ; sur la copie d'avant, ces trois ecrans montraient 0 ligne ou refusaient.
            // Surveillance BODACC : les annonces a corriger au controle qualite (LecteurRejetsBodacc.cs ; 2 dans RIG_DEV, ids 715481 et
            // 735977, la copie s'arretait a l'id 200).
            new("annonces BODACC a corriger au controle qualite", "BODACC",
                "BDCCR_CONTROLE_QUALITE IS NOT NULL AND BDCCR_CONTROLE_QUALITE_VERIFIE = 0 AND BDCCR_DATE_PUBLICITE >= '20080101' " +
                "AND BDCCR_TYPE_BODACC IN (SELECT t.R_TYPEBODACC_VALEUR FROM dbo.TYPE_BODACC t WHERE t.R_TYPEBODACC_BORDEREAU IN ('AP', 'ANU', 'AU', 'B', 'BR', 'C'))", 20),
            // Rappels RBE : les demandes de rappel et de relance du registre des beneficiaires (LecteurRappelsRbe.cs ; 15 311 dans RIG_DEV,
            // la premiere a l'id 4 670 554).
            new("demandes de rappel du registre des beneficiaires", "DEMANDE",
                "DMND_CODE_PROSS IN ('SRBE', 'SRBE_RAPPEL', 'SRBE_OLD') AND DMND_ETAT_DEMANDE <> 'X' AND DMND_ID_DSRCS IS NOT NULL", 30),
            // Coffre-fort, « Re-transmettre » : des depots d'evenement valides, et le document numerise de leur evenement (EcritureCoffreFort.cs,
            // VIDIGED_INDEX) ; les 14 depots d'evenement de la copie avaient le leur dans RIG_DEV, pas dans la copie : « Document non numérisé ».
            new("depots d'evenement au coffre-fort, au document numerise", "DEMAT_CFEC", DepotEvenementNumerise, 20),
            new("documents numerises des depots d'evenement", "VIDIGED_INDEX",
                $"VGIDX_TYPE_ENTITE NOT IN ('AUDIENCE', 'CABINET') AND VGIDX_ID_EVNPR IN (SELECT TOP (20) c.CFEC_ID_ENTITE FROM dbo.DEMAT_CFEC c " +
                $"WHERE {DepotEvenementNumerise.Replace("CFEC_", "c.CFEC_")} ORDER BY c.CFEC_ID_CFEC DESC)", 40),
            // Lot 7 du meme plan (29/11/2026), mesures sur RIG_DEV par ces filtres (lecture seule) : la copie n'avait aucun article tarife
            // non facture (RIG_DEV : 8 069 sur 2 499 demandes) ni aucune edition de facture aboutie (RIG_DEV : 320 330 factures
            // reeditables) -- « Valider la facture » et la Refacturation n'y etaient pas jouables. Les articles non factures des 20
            // demandes tarifees (95 dans RIG_DEV) ; les factures des 20 demandes facturees et editees (20) et leurs editions FACT (20).
            new("articles des demandes tarifees non facturees", "ARTICLE_UTILISE",
                $"NULLIF(ARTUT_NUMERO_FACTURE, '') IS NULL AND ARTUT_NUM_DEMANDE IN ({DemandesTarifees})", 200),
            new("factures dont une edition a abouti", "FACTURE", $"FACTU_NUM_DEMANDE IN ({DemandesFactureesEditees("DMND_NUM_DEMANDE")})", 100),
            new("editions de facture de ces factures", "DEMANDE_EDITION",
                $"DMNED_CODE_PROCESSUS = 'FACT' AND DMNED_ID_DMND IN ({DemandesFactureesEditees("DMND_ID_DMND")})", 100),
            // Lot 14 du plan-0b5d53ce (04/12/2026) : « Retour de notification démat » montrait 0 pli sur la copie (aucun LRAR_INFOS en mode
            // SURV parmi les 251 copies). Les plis, leur suivi demat, leurs editions et l'evenement edite, puis les relances et les
            // exercices de leurs diligences (sans exercice, un pli SDCA est rouge « Aucun exercice trouvé ») ; les parents suivent. Mesure
            // sur RIG_DEV par ces filtres : 40 plis, 328 lignes de suivi, 114 editions, 37 evenements, 77 relances, 37 exercices.
            // fix-ok: cause mesuree le 04/12/2026 -- la copie du 01/12 a 0 LRAR_INFOS en mode SURV (251 plis copies, les 200 premiers et
            // leurs parents), RIG_DEV en a 589 a valider : aucun cas ne les amenait ; le plafond du suivi passe a 400 (328 mesures).
            new("recommandes demat des surveillances a valider", "LRAR_INFOS", $"LRARI_NUM_LRAR IN ({PlisSurveillancesDemat})", 40),
            new("suivi demat de ces recommandes", "LRAR_DEMAT", $"LRDMT_NUM_LRAR IN ({PlisSurveillancesDemat})", 400),
            new("editions de ces recommandes", "DEMANDE_EDITION", $"DMNED_NUM_LRAR IN ({PlisSurveillancesDemat})", 120),
            new("evenements edites par ces recommandes", "EVENEMENT_PROCEDURE",
                $"EVNPR_NUMERO_SOURCE IN (SELECT de.DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION de WHERE de.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC' " +
                $"AND de.DMNED_NUM_LRAR IN ({PlisSurveillancesDemat}))", 80),
            new("relances des diligences de ces recommandes", "RELANCE_RCS", $"RLCRC_ID_DLGRC IN ({DiligencesDesPlisDemat})", 200),
            new("exercices des diligences de ces recommandes", "EXERCICE", $"EXRCC_ID_DLGRC IN ({DiligencesDesPlisDemat})", 200),
            // La recherche des requisitions face au moteur de RIG v2 (tests\CommandesWebCheck\BaseRechercheRequi.cs), qui lit son index de mots : ses 200 premieres
            // lignes n'ont aucun mot de dirigeant (type 6), rien n'y etait donc compare (24/12/2026, conv-3132). L'index entier des dossiers des 200 premiers
            // dirigeants, que toute copie reduite contient : 106 dossiers, 4 178 mots dont 1 142 de dirigeants dans RIG_DEV. Et tous leurs dirigeants : la copie n'en
            // avait que ces 200-la, un mot de l'index y passait pour perime.
            new("index de mots des premiers dirigeants", "RIG_MOTS_DIRECTEURS_ENTRP", "MDENTRP_ID_RPRTR IN (SELECT d.DSSRC_ID_RPRTR FROM dbo.DOSSIER_RCS AS d " +
                "WHERE d.DSSRC_ID_DSRCS IN (SELECT TOP (200) g.DRGNT_ID_DSRCS FROM dbo.DIRIGEANT AS g ORDER BY g.DRGNT_ID_DRGNT))", 10_000),
            new("dirigeants des dossiers de cet index", "DIRIGEANT", $"DRGNT_ID_DRGNT IN ({DirigeantsIndexes})", 5000),
            new("dirigeants des dossiers de cet index : personnes", "DIRIGEANT_PP", $"DRGPP_ID_DRGNT IN ({DirigeantsIndexes})", 5000),
            new("dirigeants des dossiers de cet index : societes", "DIRIGEANT_PM", $"DRGPM_ID_DRGNT IN ({DirigeantsIndexes})", 5000),
            new("dirigeants des dossiers de cet index : representants des societes", "REPRESENTANT_PM",
                $"RPPM_ID_DRGPM IN (SELECT m.DRGPM_ID_DRGPM FROM dbo.DIRIGEANT_PM AS m WHERE m.DRGPM_ID_DRGNT IN ({DirigeantsIndexes}))", 5000),
            .. EditionsDeReference(),
            .. RelancesDesComptes(),
            .. ModelesHtmlDeReference(),
            .. ModelesHtmlProcessusDeReference(),
            .. InscriptionsDeReference(),
            .. CourriersLesPlusUtilises(),
            .. DerniersModelesDemandes(),
            .. SignalementsRecus(),
            .. ModelesRares(),
            .. ReclamationsDeReference(),
            .. RadiationsDeReference(),
            .. FacturesDeReference(),
            .. BordereauxDeReference(),
            .. KbisDeReference(),
            .. MinutesDeReference(),
            .. PubliciteEnAttenteDeReference(),
            .. PublicitesDeLAudienceDu24Mars(),
            .. ProcedureEtInscription(),
            .. RechercheParNomDeProcedure(),
            .. DossierDuDebiteurEntier(),
            .. DossierAJuger(),
            .. OrdonnancesPresidentAFacturer(),
            .. OrdonnancesEtResultatsDeReference(),
            .. ContestationsJugeCommissaireACabinet(),
            .. TemoinsPetitsEcarts.Tous(),
            // La saisie des demandes encore ouvertes (rcs.SaisieDemande) : la copie n'en avait que 200 etapes sans leurs champs. Les huit plus recentes, 1,4 million de champs dans RIG_DEV, 5 495 remplis pour ces huit.
            new("saisie des demandes encore ouvertes", "ULT",
                "ULT_VALEUR <> '' AND ULT_ID_OPRTN IN (SELECT o.OPRTN_ID_OPRTN FROM dbo.OPERATION o JOIN dbo.ETAPE e ON e.ETP_ID_ETP = o.OPRTN_ID_ETP " +
                "WHERE e.ETP_IDDMD IN (SELECT TOP (8) s.ETP_IDDMD FROM dbo.ETAPE s GROUP BY s.ETP_IDDMD ORDER BY s.ETP_IDDMD DESC))", 8000),
            // Les articles qu'un traitement ajoute (rcs.Traitement.CodesArticles) : les champs ADD_ART du moteur et ce qui y mene, 447, 123 et 207 lignes.
            new("articles ajoutes par un traitement : champs", "ADAPTATEUR_ULT", "ADPUL_CODE = 'ADD_ART'", 2000),
            new("articles ajoutes par un traitement : operations", "ADAPTATEUR_OPERATION", $"ADPOP_ID_MDOPR IN ({OperationsQuiAjoutent})", 2000),
            new("articles ajoutes par un traitement : etapes", "ADAPTATEUR_ETAPE",
                $"ADPET_ID_MDLTP IN (SELECT a.ADPOP_ID_MDLTP FROM dbo.ADAPTATEUR_OPERATION a WHERE a.ADPOP_ID_MDOPR IN ({OperationsQuiAjoutent}))", 2000),
        ],
        Grappes = [new("dossiers des demandes qui attendent", "DOSSIER_RCS", DossiersQuiAttendent, DossierEntier())],
    };

    private const string OperationsQuiAjoutent = "SELECT u.ADPUL_ID_MDOPR FROM dbo.ADAPTATEUR_ULT u WHERE u.ADPUL_CODE = 'ADD_ART'";

    /// <summary>Tous les dirigeants des dossiers des 200 premiers dirigeants (le cas « index de mots des premiers dirigeants »).</summary>
    private const string DirigeantsIndexes = "SELECT a.DRGNT_ID_DRGNT FROM dbo.DIRIGEANT AS a WHERE a.DRGNT_ID_DSRCS IN (SELECT TOP (200) g.DRGNT_ID_DSRCS FROM dbo.DIRIGEANT AS g ORDER BY g.DRGNT_ID_DRGNT)";

    private static string Bilan(BilanRepriseCourriels b)
        => $"{b.Modeles} modele(s), {b.Listes} liste(s) de diffusion, {b.ListesParDefaut} liste(s) par defaut";

    /// <summary>
    /// L'etape 5 : les modeles de courriel de la copie V2 <paramref name="copie"/> (EMAIL_MODEL, LISTE_DISTRIBUTION_MAIL,
    /// EMAIL_MODEL_LISTE_DISTRIB_DEFAUT) repris dans la base V3 <paramref name="baseV3"/> par la reprise du socle
    /// (<see cref="RepriseCourriels.ReprendreAsync"/>), puis compares ligne par ligne (<see cref="RepriseCourriels.ComparerAsync"/>, CA01) : un
    /// ecart leve. Rend null sans rien ecrire si la copie n'a aucun modele, ou si <paramref name="seulementSiAbsents"/> et que la base V3 a
    /// deja un modele de la copie (deja repris : un jeu n'est repris qu'une fois). La reprise remplace les trois tables de la V3 ; un modele
    /// cree dans la V3 (type absent de la copie) est remis apres elle, sans ses listes. Rien d'autre n'est touche : ni les comptes, ni les
    /// preferences des agents (soc.Compte et suivantes).
    /// fix-ok: cause mesuree le 28/11/2026 -- le serveur de dev (port 5080, base rigv3_rep_RIGDEV_v3_20261124_072234) rendait pour
    /// /socle/greffes/3801/modeles-courriel le seul modele « CAPTURE_LOT14 » cree par une capture, aucun des 41 de RIG_DEV.dbo.EMAIL_MODEL :
    /// RepriseCourriels.ReprendreAsync n'avait qu'un appelant, tests/SocleCourrielsCheck/Program.cs:234.
    /// </summary>
    public static async Task<BilanRepriseCourriels?> ReprendreCourrielsAsync(string copie, string baseV3, bool seulementSiAbsents, CancellationToken ct)
    {
        BaseJetable.ExigerServeurLocal(copie);
        BaseJetable.ExigerServeurLocal(baseV3);
        await using var v2 = new SqlConnection(copie);
        await using var v3 = new SqlConnection(baseV3);
        await v2.OpenAsync(ct);
        await v3.OpenAsync(ct);

        // La copie se LIT (un SELECT seul) ; une copie sans la table n'a aucun modele.
        var typesV2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT EMAILMOD_TYPE FROM dbo.EMAIL_MODEL WHERE OBJECT_ID('dbo.EMAIL_MODEL') IS NOT NULL", v2))
        {
            try
            {
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) typesV2.Add(r.GetString(0).Trim());
            }
            catch (SqlException e) when (e.Number == 208) { }   // Invalid object name : la copie n'a pas EMAIL_MODEL
        }
        if (typesV2.Count == 0) return null;

        var typesV3 = new List<string>();
        await using (var cmd = new SqlCommand("SELECT Type FROM soc.ModeleMessage", v3))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) typesV3.Add(r.GetString(0));
        if (seulementSiAbsents && typesV3.Any(typesV2.Contains)) return null;

        // Les modeles crees dans la V3 (absents de la copie) : lus EN MEMOIRE avant la reprise, qui remplace la table, puis remis aussitot
        // apres elle, avant tout controle (un ecart leve ensuite ne les perd pas).
        // fix-ok: cause mesuree le 28/11/2026 -- une table temporaire « SELECT * INTO #ModelesV3 … WHERE Type IN (@t0) » creee par une
        // commande PARAMETREE vit dans le sp_executesql de cette commande : la remise rendait « Invalid object name '#ModelesV3' » APRES la
        // reprise validee, et le modele CAPTURE_LOT14 de la base de dev (cree par une capture du lot 14) a ete perdu.
        var propres = typesV3.Where(t => !typesV2.Contains(t)).ToArray();
        var gardes = new System.Data.DataTable();
        if (propres.Length > 0)
        {
            await using var garde = new SqlCommand(
                $"SELECT * FROM soc.ModeleMessage WHERE Type IN ({string.Join(", ", propres.Select((_, i) => $"@t{i}"))})", v3);
            garde.Parameters.AddRange(propres.Select((t, i) => new SqlParameter($"@t{i}", t)).ToArray());
            await using var r = await garde.ExecuteReaderAsync(ct);
            gardes.Load(r);
        }
        var bilan = await RepriseCourriels.ReprendreAsync(v2, v3, ct);
        if (gardes.Rows.Count > 0)
        {
            using var remise = new SqlBulkCopy(v3, SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.CheckConstraints, null)
            {
                DestinationTableName = "soc.ModeleMessage",
            };
            foreach (System.Data.DataColumn c in gardes.Columns) remise.ColumnMappings.Add(c.ColumnName, c.ColumnName);
            await remise.WriteToServerAsync(gardes, ct);
        }
        // Le controle de la reprise (CA01) : les modeles remis, absents de la copie par definition, n'y sont pas des ecarts.
        var ecarts = (await RepriseCourriels.ComparerAsync(v2, v3, ct))
            .Where(e => !(e.Table == "EMAIL_MODEL" && e.Colonne == "(ligne)" && propres.Contains(e.Cle, StringComparer.OrdinalIgnoreCase))).ToList();
        if (ecarts.Count > 0)
            throw new InvalidOperationException($"modeles de courriel : {ecarts.Count} ecart(s) entre la copie et la base V3 apres leur reprise, dont " +
                                                string.Join(" ; ", ecarts.Take(3).Select(e => $"{e.Table} {e.Cle} {e.Colonne} : « {e.ValeurV2} » / « {e.ValeurV3} »")));
        return bilan;
    }

    /// <summary>Les tables V2 que lisent les reprises du transfert (IRepriseTransfert : comptes et droits, reglages,
    /// compteurs), trouvees comme le transfert les trouve : une reprise ajoutee y entre seule.</summary>
    public static IReadOnlyCollection<string> TablesDuSocle()
        => [.. ReglesTransfert.Decouvrir().Reprises.SelectMany(r => r.Regles).Select(r => r.Table).Distinct(StringComparer.OrdinalIgnoreCase)];

    public static DonneesDev? Lire(string fichier)
        => File.Exists(fichier) ? JsonSerializer.Deserialize<DonneesDev>(File.ReadAllText(fichier), DonneesDev.Json) : null;

    /// <summary>La premiere des trois bases du jeu qui n'existe pas sur le serveur des bancs ; null si les trois sont la.</summary>
    private static async Task<string?> BaseManquanteAsync(string serveur, DonneesDev d, CancellationToken ct)
    {
        await using var cn = new SqlConnection(new SqlConnectionStringBuilder(serveur) { InitialCatalog = "master" }.ConnectionString);
        await cn.OpenAsync(ct);
        foreach (var nom in new[] { d.Copie, d.BaseV3, d.Commune })
        {
            await using var cmd = new SqlCommand("SELECT DB_ID(@n);", cn);
            cmd.Parameters.AddWithValue("@n", nom);
            if (await cmd.ExecuteScalarAsync(ct) is null or DBNull) return nom;
        }
        return null;
    }

    /// <summary>Le motif si la base ne s'ouvre pas (hors ligne, detachee, droits) ; null si elle s'ouvre.</summary>
    private static async Task<string?> InjoignableAsync(string chaine, CancellationToken ct)
    {
        try
        {
            await using var cn = new SqlConnection(chaine);
            await cn.OpenAsync(ct);
            return null;
        }
        catch (SqlException e) { return e.Message.ReplaceLineEndings(" "); }
    }

    /// <summary>Seules les bases de repetition se suppriment ici (comme la commande « supprimer »).</summary>
    private static bool EstBaseDeRepetition(string nom)
        => nom.StartsWith("rigv3_rep_", StringComparison.OrdinalIgnoreCase) && EstNomSimple(nom);
}
