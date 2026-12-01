using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Outils.Copie;

// Banc de l'outil de copie d'une base V2 (Outils/Copie) : la copie TELLE QUELLE d'une base de greffe sur ce poste. Ses controles
// viennent de l'ancien banc de l'outil (commit 251b6946, retire le 01/12/2026 avec le remplacement des donnees : sections 1, 2,
// CA02, CA03, CA07 et lot 18), gardes pour ce qui reste de l'outil : la forme de la copie, la lecture seule de la source, la
// fermeture sur les cles, les tables entieres et l'elargissement des donnees de developpement.
//
//  1. RIG_DEV (SQL-DEV\DEV) est lu en LECTURE SEULE, par la porte de l'outil (PorteSource : SELECT seul, accord « RIG_DEV ») :
//     un extrait COHERENT -- factures recentes de leurs clients et leur journal AUDIT, parties et leurs clients et adresses,
//     dirigeants, tous les agents, courriels envoyes et leurs traces, lots d'editions et des demandes qui les citent (cle
//     etrangere en TEXTE), des documents de la GED.
//  2. Cet extrait devient une base V2 JETABLE sur le SQL Server local, avec les vraies cles etrangeres de RIG_DEV entre ces
//     tables (verifiees), l'index unique des comptes d'agents et une vue.
//  3. L'outil la copie, puis le banc compare source et copie, ligne a ligne et valeur a valeur (documents compris).
//
// Il lui faut le SQL Server de developpement (docker compose up -d) et la lecture de RIG_DEV (compte Windows ; autre serveur :
// RIGV3_RIG_DEV). Doc : docs/reconstruction/recopie.md (« Repeter le transfert », lot 18).

var chaineRigDev = Environment.GetEnvironmentVariable("RIGV3_RIG_DEV") is { Length: > 0 } c0 ? c0 :
    @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=20";
var baseRigDev = new SqlConnectionStringBuilder(chaineRigDev).InitialCatalog;
var dossier = AppContext.BaseDirectory;

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
void Info(string quoi) => Console.WriteLine("        " + quoi);

// ====================================================================================================
// 1. RIG_DEV, en lecture seule, par la porte de l'outil
// ====================================================================================================
PorteSource rigDev;
try
{
    rigDev = await PorteSource.OuvrirAsync(chaineRigDev, baseRigDev, CancellationToken.None);
    Exiger(true, $"RIG_DEV lu en lecture seule par la porte de l'outil (accord « {baseRigDev} ») : {rigDev.Serveur} / {rigDev.Base}");
}
catch (Exception e)
{
    Exiger(false, $"RIG_DEV lisible ({new SqlConnectionStringBuilder(chaineRigDev).DataSource}) : {e.Message} -- il faut l'acces en lecture a SQL-DEV\\DEV (ou RIGV3_RIG_DEV)");
    return 1;
}

var chrono = Stopwatch.StartNew();
await using var v2 = await BaseJetable.CreerAsync("CopieV2");
async Task<List<int>> Ids(string sql) => [.. (await rigDev.LignesAsync(sql, CancellationToken.None)).Where(l => l[0] is not null).Select(l => Convert.ToInt32(l[0]))];
string Liste(IEnumerable<int> ids) => string.Join(", ", ids.Distinct().DefaultIfEmpty(-1));

var factures = await rigDev.LignesAsync("SELECT TOP 400 FACTU_NUMERO_FACTURE, FACTU_ID_CLIEN, FACTU_ID_ADRBS FROM dbo.FACTURE WITH (NOLOCK) " +
                                        "ORDER BY FACTU_DATE_CREATION DESC, FACTU_NUMERO_FACTURE DESC", CancellationToken.None);
factures.AddRange(await rigDev.LignesAsync("SELECT TOP 40 FACTU_NUMERO_FACTURE, FACTU_ID_CLIEN, FACTU_ID_ADRBS FROM dbo.FACTURE WITH (NOLOCK) " +
                                           "WHERE FACTU_COMMENTAIRE LIKE '%[a-z]%' ORDER BY FACTU_DATE_CREATION DESC", CancellationToken.None));
var numerosFactures = factures.Select(f => (string)f[0]!).Distinct().ToList();
var parties = new List<int>();
foreach (var filtre in new[] { "PRT_ID_CLIEN IS NOT NULL", "PRT_ID_CLIEN IS NULL", "PRT_DATE_NAISSANCE IS NOT NULL", "PRT_ADRESSE_MAIL LIKE '%@%'", "PRT_TELEPHONE LIKE '%[0-9]%'",
                               "PRT_TEXTE_ESQUALITE LIKE '%[a-z]%'", "PRT_TEXTE_ASSISTANCE LIKE '%[a-z]%'" })
    parties.AddRange(await Ids($"SELECT TOP {(filtre == "PRT_ID_CLIEN IS NOT NULL" ? 400 : 60)} PRT_ID_PRT FROM dbo.PARTIE WITH (NOLOCK) WHERE {filtre} ORDER BY PRT_ID_PRT DESC"));
var liensParties = await rigDev.LignesAsync($"SELECT PRT_ID_CLIEN, PRT_ID_ADRBS FROM dbo.PARTIE WITH (NOLOCK) WHERE PRT_ID_PRT IN ({Liste(parties)})", CancellationToken.None);
var clients = new List<int>();
clients.AddRange(factures.Where(f => f[1] is not null).Select(f => Convert.ToInt32(f[1])));
clients.AddRange(liensParties.Where(l => l[0] is not null).Select(l => Convert.ToInt32(l[0])));
foreach (var filtre in new[] { "1 = 1", "CLIEN_DATE_NAISSANCE IS NOT NULL", "CLIEN_EMAIL LIKE '%@%'", "CLIEN_TELEPHONE LIKE '%[0-9]%'", "CLIEN_PRENOM LIKE '%[a-z]%'",
                               "CLIEN_BLOC_NOTES LIKE '%[a-z]%'", "CLIEN_TELEPHONE_PORTABLE LIKE '%[0-9]%'" })
    clients.AddRange(await Ids($"SELECT TOP {(filtre == "1 = 1" ? 300 : 60)} CLIEN_ID_CLIEN FROM dbo.CLIENT WITH (NOLOCK) WHERE {filtre} ORDER BY CLIEN_ID_CLIEN DESC"));
var adresses = new List<int>();
adresses.AddRange(liensParties.Where(l => l[1] is not null).Select(l => Convert.ToInt32(l[1])));
adresses.AddRange(factures.Where(f => f[2] is not null).Select(f => Convert.ToInt32(f[2])));
adresses.AddRange(await Ids("SELECT TOP 200 ADRBS_ID_ADRBS FROM dbo.ADRESSE_BASE WITH (NOLOCK) ORDER BY ADRBS_ID_ADRBS DESC"));
var dirigeants = await Ids("SELECT TOP 300 DRGPP_ID_DRGPP FROM dbo.DIRIGEANT_PP WITH (NOLOCK) ORDER BY DRGPP_ID_DRGPP DESC");
dirigeants.AddRange(await Ids("SELECT TOP 60 DRGPP_ID_DRGPP FROM dbo.DIRIGEANT_PP WITH (NOLOCK) WHERE DRGPP_DATE_NAISSANCE IS NOT NULL ORDER BY DRGPP_ID_DRGPP DESC"));
var numerosSql = string.Join(", ", numerosFactures.Select(n => "'" + n.Replace("'", "''") + "'"));
var audits = await Ids($"SELECT AUDIT_ID_AUDIT FROM dbo.AUDIT WITH (NOLOCK) WHERE AUDIT_TABLE = 'FACTURE' AND AUDIT_ID_TABLE IN ({numerosSql})");
audits.AddRange(await Ids("SELECT TOP 100 AUDIT_ID_AUDIT FROM dbo.AUDIT WITH (NOLOCK) WHERE AUDIT_TABLE = 'ENCAISSEMENT' ORDER BY AUDIT_ID_AUDIT DESC"));
var demandes = await Ids("SELECT TOP 300 DMNED_ID_DMNED FROM dbo.DEMANDE_EDITION WITH (NOLOCK) WHERE DMNED_LOT IS NOT NULL ORDER BY DMNED_ID_DMNED DESC");

// fix-ok: mesure du 01/12/2026 (premiere version de ce banc) -- un extrait reduit aux 300 dernieres traces n'en portait aucune qui
// vise un courriel de l'extrait : le cas « traces d'un courriel » de l'elargissement rendait 0 sur 5. Les filtres de l'ancien banc
// (lignes ou chaque champ est rempli, traces avec destinataires) sont repris tels quels.
var extrait = new (string Table, string? Filtre)[]
{
    ("UTILISATEUR", null),
    ("CLIENT", $"CLIEN_ID_CLIEN IN ({Liste(clients)})"),
    ("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN ({Liste(adresses)})"),
    ("PARTIE", $"PRT_ID_PRT IN ({Liste(parties)})"),
    ("DIRIGEANT_PP", $"DRGPP_ID_DRGPP IN ({Liste(dirigeants)})"),
    ("FACTURE", $"FACTU_NUMERO_FACTURE IN ({numerosSql})"),
    ("AUDIT", $"AUDIT_ID_AUDIT IN ({Liste(audits)})"),
    ("ENCAISSEMENT", "ENCMT_ID_ENCMT IN (SELECT TOP 200 ENCMT_ID_ENCMT FROM dbo.ENCAISSEMENT WITH (NOLOCK) ORDER BY ENCMT_ID_ENCMT DESC)"),
    ("EMAIL_ENVOI_TRACE", "EMTRC_ID_EMTRC IN (SELECT TOP 300 EMTRC_ID_EMTRC FROM dbo.EMAIL_ENVOI_TRACE WITH (NOLOCK) ORDER BY EMTRC_ID_EMTRC DESC) " +
                          "OR EMTRC_ID_EMTRC IN (SELECT TOP 200 EMTRC_ID_EMTRC FROM dbo.EMAIL_ENVOI_TRACE WITH (NOLOCK) WHERE EMTRC_TO LIKE '%@%' ORDER BY EMTRC_ID_EMTRC DESC)"),
    ("EMAIL_ENVOYE", "EMAILENV_ID_EMAILENV IN (SELECT TOP 300 EMAILENV_ID_EMAILENV FROM dbo.EMAIL_ENVOYE WITH (NOLOCK) ORDER BY EMAILENV_ID_EMAILENV DESC)"),
    ("LOT", null),
    ("DEMANDE_EDITION", $"DMNED_ID_DMNED IN ({Liste(demandes)})"),
    // Des DOCUMENTS : les 40 derniers documents de la GED de 200 Ko au plus (RIG_DEV, 2026-11-23 : 38 ZIP et 2 XML) ; la copie
    // les recopie a l'octet.
    ("GED_RIG", "GDRG_NUM_DOCUMENT IN (SELECT TOP 40 GDRG_NUM_DOCUMENT FROM dbo.GED_RIG WITH (NOLOCK) WHERE GDRG_FICHIER IS NOT NULL " +
                "AND DATALENGTH(GDRG_FICHIER) BETWEEN 1 AND 200000 ORDER BY GDRG_NUM_DOCUMENT DESC)"),
};
var nomsExtrait = extrait.Select(e => e.Table).ToHashSet(StringComparer.OrdinalIgnoreCase);
var lignesSource = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
foreach (var (table, filtre) in extrait)
{
    await ExecuterAsync(v2.Connexion, await DdlBancAsync(rigDev, table));
    var colonnes = (await rigDev.LignesAsync($"SELECT c.name FROM sys.columns c WHERE c.object_id = OBJECT_ID('dbo.{table}') AND c.is_computed = 0 ORDER BY c.column_id", CancellationToken.None))
        .Select(l => $"[{l[0]}]").ToList();
    await using var lecteur = await rigDev.LireAsync($"SELECT {string.Join(", ", colonnes)} FROM dbo.{table} WITH (NOLOCK){(filtre is null ? "" : " WHERE " + filtre)}", CancellationToken.None);
    using var bulk = new SqlBulkCopy(v2.Connexion, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.TableLock)
    { DestinationTableName = $"dbo.[{table}]", BulkCopyTimeout = 600 };
    for (var i = 0; i < lecteur.FieldCount; i++) bulk.ColumnMappings.Add(lecteur.GetName(i), lecteur.GetName(i));
    await bulk.WriteToServerAsync(lecteur);
    lignesSource[table] = await EntierAsync(v2.Connexion, $"SELECT COUNT_BIG(*) FROM dbo.[{table}]");
}
// L'index unique des comptes d'agents (UTILISATEUR.sql) et les vraies cles etrangeres de RIG_DEV entre ces tables.
await ExecuterAsync(v2.Connexion, "CREATE UNIQUE NONCLUSTERED INDEX [IFK_UTLST_LOGIN] ON dbo.UTILISATEUR ([UTLST_LOGIN] ASC);");
var clesRigDev = await rigDev.LignesAsync(
    "SELECT fk.name, OBJECT_NAME(fk.parent_object_id), OBJECT_NAME(fk.referenced_object_id), COL_NAME(fkc.parent_object_id, fkc.parent_column_id), " +
    "COL_NAME(fkc.referenced_object_id, fkc.referenced_column_id) FROM sys.foreign_keys fk JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id " +
    "WHERE fk.is_not_trusted = 0 AND fk.is_disabled = 0", CancellationToken.None);
var clesSource = new List<string>();
foreach (var k in clesRigDev.Where(k => nomsExtrait.Contains((string)k[1]!) && nomsExtrait.Contains((string)k[2]!)))
{
    try
    {
        await ExecuterAsync(v2.Connexion, $"ALTER TABLE dbo.[{k[1]}] WITH CHECK ADD CONSTRAINT [{k[0]}] FOREIGN KEY ([{k[3]}]) REFERENCES dbo.[{k[2]}] ([{k[4]}]);");
        clesSource.Add((string)k[0]!);
    }
    catch (SqlException) { Info($"cle {k[0]} : l'extrait ne la verifie pas (ligne referencee hors extrait), non posee"); }
}
await ExecuterAsync(v2.Connexion, "CREATE VIEW dbo.V_CLIENT_FACTURE AS SELECT c.CLIEN_ID_CLIEN, c.CLIEN_NOM, f.FACTU_NUMERO_FACTURE FROM dbo.CLIENT c JOIN dbo.FACTURE f ON f.FACTU_ID_CLIEN = c.CLIEN_ID_CLIEN;");
string[] clesVoulues = ["FK_PARTIE_PRT_ID_CLIEN_CLIENT_CLIEN_ID_CLIEN", "FK_DEMANDE_EDITION_DMNED_LOT_LOT_LOT_NOM", "FK_CLIENT_CLIEN_ID_UTLST_UTILISATEUR_UTLST_ID_UTLST"];
Exiger(clesVoulues.All(clesSource.Contains),
    $"base V2 jetable : extrait de RIG_DEV en {chrono.Elapsed.TotalSeconds:0} s ({string.Join(", ", lignesSource.Select(x => $"{x.Key} {x.Value}"))}) ; " +
    $"{clesSource.Count} cles etrangeres de RIG_DEV verifiees sur l'extrait, dont {string.Join(", ", clesVoulues)}");

// ====================================================================================================
// 2. La copie, la source observee avant et apres
// ====================================================================================================
var nomV2 = new SqlConnectionStringBuilder(v2.Connexion).InitialCatalog;
async Task<(long Ecritures, string Empreinte)> EtatSource()
{
    var ecritures = await EntierAsync(v2.Connexion, "SELECT ISNULL(SUM(user_updates), 0) FROM sys.dm_db_index_usage_stats WHERE database_id = DB_ID()");
    var parts = new List<string>();
    foreach (var t in nomsExtrait.Order())
        parts.Add($"{t}:{await EntierAsync(v2.Connexion, $"SELECT COUNT_BIG(*) FROM dbo.[{t}]")}:{await EntierAsync(v2.Connexion, $"SELECT ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(*)), 0) FROM dbo.[{t}]")}");
    parts.Add("xml:" + await EntierAsync(v2.Connexion, "SELECT ISNULL(CHECKSUM_AGG(CHECKSUM(CONVERT(nvarchar(max), AUDIT_XML), CONVERT(nvarchar(max), AUDIT_XML_NEW))), 0) FROM dbo.AUDIT"));
    return (ecritures, string.Join("|", parts));
}
var avant = await EtatSource();
await using var copie = await BaseJetable.CreerAsync("CopieCopie");
var nomCopie = new SqlConnectionStringBuilder(copie.Connexion).InitialCatalog;
var fichierRapport = Path.Combine(dossier, "rapport-copie.md");
chrono.Restart();
var rapport = await CopieV2.CopierAsync(new OptionsCopie { Source = v2.Connexion, Cible = copie.Connexion, FichierRapport = fichierRapport });
var dureeCopie = chrono.Elapsed;
var apres = await EtatSource();
var texteRapport = File.Exists(fichierRapport) ? await File.ReadAllTextAsync(fichierRapport) : "";
Exiger(rapport.Anomalies.Count == 0 && rapport.Volumes.Count == nomsExtrait.Count && texteRapport.Contains("Copie en clair"),
    $"copie faite en {dureeCopie.TotalSeconds:0.0} s : {rapport.Volumes.Count} tables, anomalies : {(rapport.Anomalies.Count == 0 ? "aucune" : string.Join(" ; ", rapport.Anomalies))} ; " +
    $"son rapport ({Path.GetFileName(fichierRapport)}) la dit copiee telle quelle");
string S(string t) => $"[{nomV2}].dbo.[{t}]";
string C(string t) => $"[{nomCopie}].dbo.[{t}]";

// ====================================================================================================
// La copie TELLE QUELLE : memes volumes, memes valeurs (documents, XML et textes longs compris), memes compteurs
// ====================================================================================================
var volumesOk = rapport.Volumes.All(v => lignesSource.GetValueOrDefault(v.Table[4..]) == v.Lignes);
Exiger(volumesOk, $"copie telle quelle : memes volumes : {string.Join(", ", rapport.Volumes.Select(v => $"{v.Table[4..]} {v.Lignes}"))}");
// Chaque colonne, ligne a ligne, dans les deux sens (EXCEPT) ; une grande valeur (xml, text, ntext, image) se compare par son
// empreinte SHA-256 (EXCEPT ne compare pas ces types).
async Task<long> EcartAsync(string table)
{
    var cols = (await LireAsync(copie.Connexion, $"SELECT name, TYPE_NAME(system_type_id) FROM [{nomV2}].sys.columns WHERE object_id = OBJECT_ID(N'[{nomV2}].dbo.[{table}]') ORDER BY column_id")).Rows
        .Cast<DataRow>().Select(r => (string)r[1] switch
        {
            "xml" or "ntext" => $"HASHBYTES('SHA2_256', CONVERT(nvarchar(max), [{r[0]}])) AS [{r[0]}]",
            "text" => $"HASHBYTES('SHA2_256', CONVERT(varchar(max), [{r[0]}])) AS [{r[0]}]",
            "image" => $"HASHBYTES('SHA2_256', CONVERT(varbinary(max), [{r[0]}])) AS [{r[0]}]",
            _ => $"[{r[0]}]",
        }).ToList();
    var liste = string.Join(", ", cols);
    return await EntierAsync(copie.Connexion, $"SELECT (SELECT COUNT(*) FROM (SELECT {liste} FROM {S(table)} EXCEPT SELECT {liste} FROM {C(table)}) x) + (SELECT COUNT(*) FROM (SELECT {liste} FROM {C(table)} EXCEPT SELECT {liste} FROM {S(table)}) y)");
}
var differentes = new List<string>();
foreach (var table in nomsExtrait.Order())
    if (await EcartAsync(table) is > 0 and var ecart) differentes.Add($"{table} ({ecart})");
var documents = await EntierAsync(copie.Connexion, $"SELECT COUNT(*) FROM {C("GED_RIG")} WHERE GDRG_FICHIER IS NOT NULL");
Exiger(differentes.Count == 0 && documents == lignesSource["GED_RIG"] && documents > 0,
    $"copie telle quelle : les {nomsExtrait.Count} tables sont identiques valeur a valeur, noms, adresses, journal XML et {documents} documents de la GED compris" +
    (differentes.Count == 0 ? "" : $" -- ecarts : {string.Join(", ", differentes)}"));
var identites = await LireAsync(copie.Connexion,
    $"SELECT s.name, CONVERT(decimal(38,0), s.last_value), CONVERT(decimal(38,0), c.last_value) FROM [{nomV2}].sys.identity_columns s " +
    $"JOIN [{nomV2}].sys.tables ts ON ts.object_id = s.object_id JOIN [{nomCopie}].sys.tables tc ON tc.name = ts.name " +
    $"JOIN [{nomCopie}].sys.identity_columns c ON c.object_id = tc.object_id");
Exiger(identites.Rows.Count > 0 && identites.Rows.Cast<DataRow>().All(r => Equals(r[1], r[2])),
    $"copie telle quelle : les compteurs d'identite reprennent a la meme valeur ({identites.Rows.Count} tables, ex. {identites.Rows.Cast<DataRow>().Select(r => $"{r[0]} {r[1]}").FirstOrDefault()})");
// La forme : l'index unique des comptes, la vue, les cles etrangeres refaites ET verifiees (dont la cle en TEXTE DMNED_LOT -> LOT_NOM).
var indexLogin = await EntierAsync(copie.Connexion, $"SELECT COUNT(*) FROM [{nomCopie}].sys.indexes WHERE name = 'IFK_UTLST_LOGIN' AND is_unique = 1");
var cleLot = await EntierAsync(copie.Connexion, $"SELECT COUNT(*) FROM [{nomCopie}].sys.foreign_keys WHERE name = 'FK_DEMANDE_EDITION_DMNED_LOT_LOT_LOT_NOM' AND is_not_trusted = 0");
Exiger(indexLogin == 1 && cleLot == 1 && clesSource.All(k => rapport.ClesVerifiees.Any(v => v.EndsWith("." + k))) && rapport.ModulesCrees.Any(m => m.Contains("V_CLIENT_FACTURE")),
    $"forme de la copie : index unique IFK_UTLST_LOGIN refait, vue V_CLIENT_FACTURE refaite, les {clesSource.Count} cles etrangeres refaites ET verifiees, " +
    "dont la cle en TEXTE DMNED_LOT -> LOT_NOM");
// CONTRE-EPREUVE : un nom change dans la copie est vu par la comparaison (sinon le vert ci-dessus ne prouverait rien). La copie
// n'est plus comparee ensuite.
await ExecuterAsync(copie.Connexion, $"UPDATE TOP (1) {C("CLIENT")} SET CLIEN_NOM = STUFF(CLIEN_NOM, 1, 1, CASE WHEN LEFT(CLIEN_NOM, 1) = 'Z' THEN 'Y' ELSE 'Z' END) " +
                                     "WHERE LEN(CLIEN_NOM) > 0");
var ecartSabot = await EcartAsync("CLIENT");
Exiger(ecartSabot == 2, $"copie telle quelle (contre-epreuve) : un seul nom de client change dans la copie -> la comparaison le voit ({ecartSabot} ligne(s), une par sens)");

// ====================================================================================================
// La source n'est lue qu'en lecture seule, avec l'accord donne pour elle ; on n'ecrit que la copie
// ====================================================================================================
Exiger(avant == apres && rapport.EcrituresSourceAvant == rapport.EcrituresSourceApres && rapport.EcrituresSourceAvant is not null,
    $"lecture seule : aucune ecriture sur la source pendant la copie : journal du serveur (user_updates) {avant.Ecritures} avant, {apres.Ecritures} apres ; " +
    $"contenu des {nomsExtrait.Count} tables identique (empreinte) ; {rapport.RequetesSource} requetes, toutes par la porte de lecture");
var sortie = new StringWriter();
var erreurs = new StringWriter();
var horsPoste = $"Server=SQL-DEV\\DEV;Database=RIG_COPIE_{Guid.NewGuid():N}"[..60] + ";Integrated Security=True;TrustServerCertificate=True";
var nomInterdit = $"{BaseJetable.Prefixe}CopieRefus_{Guid.NewGuid():N}";
var cibleInterdite = new SqlConnectionStringBuilder(copie.Connexion) { InitialCatalog = nomInterdit }.ConnectionString;
var chronoRefus = Stopwatch.StartNew();
var codeCible = await Programme.ExecuterAsync(["copier", "--source", v2.Connexion, "--cible", horsPoste, "--rapport", Path.Combine(dossier, "refus.md")], sortie, erreurs);
var refusCible = erreurs.ToString();
Exiger(codeCible == 1 && refusCible.Contains("Serveur refuse") && chronoRefus.Elapsed < TimeSpan.FromSeconds(5),
    $"lecture seule : une copie vers SQL-DEV est refusee AVANT toute connexion (code {codeCible}, {chronoRefus.ElapsedMilliseconds} ms) ; jumeau accepte : la copie vers ce poste, ci-dessus");
erreurs.GetStringBuilder().Clear();
var codeSansAccord = await Programme.ExecuterAsync(["copier", "--source", chaineRigDev, "--cible", cibleInterdite, "--rapport", Path.Combine(dossier, "refus.md")], sortie, erreurs);
var refusAccord = erreurs.ToString();
erreurs.GetStringBuilder().Clear();
var codeAutreAccord = await Programme.ExecuterAsync(["copier", "--source", chaineRigDev, "--cible", cibleInterdite, "--accord", "RIG_AMIENS", "--rapport", Path.Combine(dossier, "refus.md")], sortie, erreurs);
var refusAutre = erreurs.ToString();
Exiger(codeSansAccord == 1 && refusAccord.Contains($"--accord {baseRigDev}") && codeAutreAccord == 1 && refusAutre.Contains("RIG_AMIENS") && !await BaseJetable.ExisteAsync(nomInterdit),
    $"lecture seule : {baseRigDev} (hors poste) refusee sans accord et avec l'accord d'une autre base (RIG_AMIENS), aucune base copie creee ; " +
    $"jumeau accepte : avec l'accord donne pour {baseRigDev}, la porte de l'outil la lit (section 1)");
await using (var porte = await PorteSource.OuvrirAsync(v2.Connexion, null, CancellationToken.None))
{
    string? refus = null;
    try { await using var _ = await porte.LireAsync("UPDATE dbo.CLIENT SET CLIEN_NOM = 'X'", CancellationToken.None); }
    catch (InvalidOperationException e) { refus = e.Message; }
    var compte = await porte.ValeurAsync("SELECT COUNT(*) FROM dbo.CLIENT", CancellationToken.None);
    Exiger(refus is not null && Convert.ToInt64(compte) == lignesSource["CLIENT"],
        $"lecture seule : la porte de la source refuse une ecriture (« {refus?[..Math.Min(60, refus.Length)]}… ») ; jumeau : un SELECT passe ({compte} clients)");
}
erreurs.GetStringBuilder().Clear();
var codeMeme = await Programme.ExecuterAsync(["copier", "--source", v2.Connexion, "--cible", v2.Connexion, "--rapport", Path.Combine(dossier, "refus.md")], sortie, erreurs);
var refusMeme = erreurs.ToString();
erreurs.GetStringBuilder().Clear();
var codePleine = await Programme.ExecuterAsync(["copier", "--source", v2.Connexion, "--cible", copie.Connexion, "--rapport", Path.Combine(dossier, "refus.md")], sortie, erreurs);
var refusPleine = erreurs.ToString();
Exiger(codeMeme == 1 && refusMeme.Contains("meme base") && codePleine == 1 && refusPleine.Contains("n'est pas vide"),
    "lecture seule : l'outil n'ecrit que dans une copie neuve : refus de copier sur la source elle-meme, et sur une base deja remplie (jumeau accepte : base vide, ci-dessus)");
// Une source qui CACHE ses definitions -- compte de lecture sans VIEW DEFINITION, comme sur RIG_LE_PUY (SQL-PROD) le 2026-11-23 --
// est refusee AVANT toute base copie. Sans ce refus, la copie perdait en silence valeurs par defaut, contraintes, filtres d'index
// et modules, puis plantait apres 36 min de donnees sur « CHECK ; ». Ici, la vue de l'extrait est le module cache.
var loginLimite = $"banc_sans_definition_{Guid.NewGuid():N}"[..40];
var mdpLimite = $"Banc_{Guid.NewGuid():N}!";
await ExecuterAsync(copie.Connexion, $"CREATE LOGIN [{loginLimite}] WITH PASSWORD = N'{mdpLimite}', CHECK_POLICY = OFF;");
try
{
    await ExecuterAsync(v2.Connexion, $"CREATE USER [{loginLimite}] FOR LOGIN [{loginLimite}]; ALTER ROLE db_datareader ADD MEMBER [{loginLimite}];");
    var sourceLimitee = new SqlConnectionStringBuilder(v2.Connexion) { UserID = loginLimite, Password = mdpLimite }.ConnectionString;
    var nomCache = $"{BaseJetable.Prefixe}CopieCache_{Guid.NewGuid():N}";
    erreurs.GetStringBuilder().Clear();
    var codeCache = await Programme.ExecuterAsync(["copier", "--source", sourceLimitee, "--cible",
        new SqlConnectionStringBuilder(copie.Connexion) { InitialCatalog = nomCache }.ConnectionString, "--rapport", Path.Combine(dossier, "refus.md")], sortie, erreurs);
    var refusCache = erreurs.ToString();
    Exiger(codeCache == 1 && refusCache.Contains("VIEW DEFINITION") && refusCache.Contains("modules") && !await BaseJetable.ExisteAsync(nomCache),
        $"lecture seule : une source qui cache ses definitions (compte sans VIEW DEFINITION) est refusee avant toute base copie (code {codeCache} : " +
        $"« {refusCache.Trim()[..Math.Min(140, refusCache.Trim().Length)]}… ») ; jumeau accepte : la copie par un compte qui les voit, ci-dessus");
}
finally
{
    // Les connexions du compte restent dans le pool : sans les fermer, SQL Server refuse de supprimer un compte connecte.
    SqlConnection.ClearAllPools();
    await ExecuterAsync(copie.Connexion, $"DROP LOGIN [{loginLimite}];");
}

// Une copie de deux tables liees : DEMANDE_EDITION porte une cle en TEXTE vers LOT et une cle vers elle-meme (demande reeditee) :
// toutes doivent etre verifiees, aucune posee sans.
await using var lots = await BaseJetable.CreerAsync("CopieLots");
var rapportLots = await CopieV2.CopierAsync(new OptionsCopie { Source = v2.Connexion, Cible = lots.Connexion, Tables = ["LOT", "DEMANDE_EDITION"] });
Exiger(rapportLots.ClesNonVerifiees.Count == 0 && rapportLots.ClesVerifiees.Any(c => c.EndsWith(".FK_DEMANDE_EDITION_DMNED_LOT_LOT_LOT_NOM", StringComparison.Ordinal)),
    $"copie de LOT et DEMANDE_EDITION seules : cles verifiees : {string.Join(", ", rapportLots.ClesVerifiees)}");

// ====================================================================================================
// REC-008 (lot 18) -- copie REDUITE fermee sur ses cles etrangeres : aucune ligne n'y vise un parent absent
// ====================================================================================================
// L'extrait porte les vraies cles de RIG_DEV entre ses tables (PARTIE -> CLIENT, CLIENT -> UTILISATEUR, DEMANDE_EDITION -> LOT
// et vers elle-meme...). Ses 20 premieres lignes par table (ordre de la cle) ne sont pas fermees : la fermeture doit y ajouter les
// parents. Le banc compte LUI-MEME, cle par cle de la copie, les lignes dont toutes les colonnes de la cle sont remplies et qui ne
// trouvent pas leur parent (la regle de SQL Server) -- sans se fier au rapport de l'outil.
async Task<(int Cles, int NonVerifiees, long Orphelins, List<string> Detail)> OrphelinsAsync(string chaine)
{
    var cles = await LireAsync(chaine,
        "SELECT fk.object_id, QUOTENAME(SCHEMA_NAME(e.schema_id)) + '.' + QUOTENAME(e.name), QUOTENAME(SCHEMA_NAME(p.schema_id)) + '.' + QUOTENAME(p.name), " +
        "QUOTENAME(COL_NAME(fkc.parent_object_id, fkc.parent_column_id)), QUOTENAME(COL_NAME(fkc.referenced_object_id, fkc.referenced_column_id)), fk.name, fk.is_not_trusted " +
        "FROM sys.foreign_keys fk JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id " +
        "JOIN sys.tables e ON e.object_id = fk.parent_object_id JOIN sys.tables p ON p.object_id = fk.referenced_object_id ORDER BY fk.object_id, fkc.constraint_column_id");
    var parCle = cles.Rows.Cast<DataRow>().GroupBy(r => (int)r[0]).ToList();
    long orphelins = 0;
    var detail = new List<string>();
    foreach (var k in parCle)
    {
        var (enfant, parent) = ((string)k.First()[1], (string)k.First()[2]);
        var remplies = string.Join(" AND ", k.Select(r => $"c.{r[3]} IS NOT NULL"));
        var lien = string.Join(" AND ", k.Select(r => $"p.{r[4]} = c.{r[3]}"));
        var n = await EntierAsync(chaine, $"SELECT COUNT_BIG(*) FROM {enfant} c WHERE {remplies} AND NOT EXISTS (SELECT 1 FROM {parent} p WHERE {lien})");
        orphelins += n;
        if (n > 0) detail.Add($"{k.First()[5]} ({n})");
    }
    return (parCle.Count, parCle.Count(k => (bool)k.First()[6]), orphelins, detail);
}
const int Reduite = 20;
await using var fermee = await BaseJetable.CreerAsync("CopieFermee");
chrono.Restart();
var rapportFermee = await CopieV2.CopierAsync(new OptionsCopie { Source = v2.Connexion, Cible = fermee.Connexion, MaxLignes = Reduite });
var dureeFermee = chrono.Elapsed;
var orphelinsFermee = await OrphelinsAsync(fermee.Connexion);
var volumesFermee = new List<string>();
foreach (var t in nomsExtrait.Order())
{
    var n = await EntierAsync(fermee.Connexion, $"SELECT COUNT_BIG(*) FROM dbo.[{t}]");
    var ajout = rapportFermee.AjoutsFermeture.FirstOrDefault(a => a.Table == $"dbo.{t}").Lignes;
    if (n != Math.Min(lignesSource[t], Reduite) + ajout || n > lignesSource[t]) volumesFermee.Add($"{t} ({n} : {lignesSource[t]} dans la source, {ajout} ajoutees)");
}
// La contre-epreuve : la reduction du lot 8 (les N premieres lignes seules) sur la meme source. Le compte du banc DOIT y trouver des
// lignes orphelines, sinon le vert du controle ci-dessous ne prouverait pas que la fermeture les a reparees.
await using var nonFermee = await BaseJetable.CreerAsync("CopieNonFermee");
var rapportNonFermee = await CopieV2.CopierAsync(new OptionsCopie
{
    Source = v2.Connexion, Cible = nonFermee.Connexion, MaxLignes = Reduite, FermerSurLesCles = false,
});
var orphelinsNonFermee = await OrphelinsAsync(nonFermee.Connexion);
Exiger(orphelinsNonFermee.Orphelins > 0 && !rapportNonFermee.Fermee && rapportNonFermee.ClesVerifiees.Count == 0,
    $"REC-008 (contre-epreuve) : la reduction NON fermee ({Reduite} premieres lignes par table) laisse {orphelinsNonFermee.Orphelins} lignes orphelines " +
    $"sur {orphelinsNonFermee.Detail.Count} cles ({string.Join(", ", orphelinsNonFermee.Detail.Take(4))}) ; ses {rapportNonFermee.ClesNonVerifiees.Count} cles posees sans verification");
Exiger(rapportFermee.Fermee && rapportFermee.Anomalies.Count == 0 && orphelinsFermee.Orphelins == 0 && orphelinsFermee.NonVerifiees == 0
       && orphelinsFermee.Cles == clesSource.Count && rapportFermee.ClesVerifiees.Count == clesSource.Count
       && rapportFermee.AjoutsFermeture.Sum(a => a.Lignes) > 0 && volumesFermee.Count == 0,
    $"REC-008 : copie réduite fermée : aucune clé étrangère orpheline -- {Reduite} premieres lignes par table puis {rapportFermee.AjoutsFermeture.Sum(a => a.Lignes)} lignes parentes " +
    $"({string.Join(", ", rapportFermee.AjoutsFermeture.Select(a => $"{a.Table} +{a.Lignes}"))}) en {rapportFermee.ToursFermeture} tours, {dureeFermee.TotalSeconds:0.0} s ; " +
    $"compte du banc : {orphelinsFermee.Cles} cles, {orphelinsFermee.Orphelins} orphelines{(orphelinsFermee.Detail.Count == 0 ? "" : " (" + string.Join(", ", orphelinsFermee.Detail) + ")")}, " +
    $"{orphelinsFermee.NonVerifiees} non verifiees ; anomalies : {(rapportFermee.Anomalies.Count == 0 ? "aucune" : string.Join(" ; ", rapportFermee.Anomalies))} ; " +
    $"volumes = min(source, {Reduite}) + ajouts : {(volumesFermee.Count == 0 ? "tous" : "SAUF " + string.Join(", ", volumesFermee))}");

// Une copie reduite qui garde des tables EN ENTIER (OptionsCopie.TablesEntieres : les donnees de developpement, dont les comptes,
// droits et compteurs doivent etre complets) : la plus grosse table de l'extrait a toutes ses lignes, les autres restent reduites,
// la copie reste fermee. Jumeau : dans la copie reduite sans l'option (ci-dessus), la meme table n'a pas toutes ses lignes.
var entiere = nomsExtrait.Where(t => lignesSource[t] > Reduite).OrderByDescending(t => lignesSource[t]).First();
await using var avecEntiere = await BaseJetable.CreerAsync("CopieEntiere");
var rapportEntiere = await CopieV2.CopierAsync(new OptionsCopie
{
    Source = v2.Connexion, Cible = avecEntiere.Connexion, MaxLignes = Reduite, TablesEntieres = [entiere],
});
var lignesEntiere = await EntierAsync(avecEntiere.Connexion, $"SELECT COUNT_BIG(*) FROM dbo.[{entiere}]");
var lignesSansOption = await EntierAsync(fermee.Connexion, $"SELECT COUNT_BIG(*) FROM dbo.[{entiere}]");
var autresReduites = new List<string>();
foreach (var t in nomsExtrait.Where(t => t != entiere && lignesSource[t] > Reduite))
{
    var n = await EntierAsync(avecEntiere.Connexion, $"SELECT COUNT_BIG(*) FROM dbo.[{t}]");
    if (n >= lignesSource[t]) autresReduites.Add($"{t} ({n} sur {lignesSource[t]})");
}
var orphelinsEntiere = await OrphelinsAsync(avecEntiere.Connexion);
Exiger(lignesEntiere == lignesSource[entiere] && lignesSansOption < lignesSource[entiere] && rapportEntiere.TablesEntieres.SequenceEqual([$"dbo.{entiere}"])
       && autresReduites.Count == 0 && orphelinsEntiere.Orphelins == 0 && rapportEntiere.Anomalies.Count == 0,
    $"Donnees de dev : copie reduite a {Reduite} lignes avec {entiere} EN ENTIER : {lignesEntiere} lignes sur {lignesSource[entiere]} " +
    $"(sans l'option : {lignesSansOption}) ; les autres tables restent reduites{(autresReduites.Count == 0 ? "" : " SAUF " + string.Join(", ", autresReduites))} ; " +
    $"{orphelinsEntiere.Orphelins} ligne(s) orpheline(s), rapport : {string.Join(", ", rapportEntiere.TablesEntieres)}");

// Une copie reduite ELARGIE (OptionsCopie.Elargir : les donnees de developpement, Outils\Repetition\DonneesDev.cs) : les lignes ENFANTS
// des lignes copiees (les parties d'un client), un lien NON DECLARE ferme vers le parent (le courriel d'une trace d'envoi, sans cle
// dans RIG_DEV) et des CAS choisis (des clients qui ont des parties, des traces d'un courriel). Sur cinq tables de l'extrait, sans
// documents : la copie reste courte. Jumeau : la meme copie avec les seuls cas laisse des parties et des courriels manquants.
string[] tablesElargies = ["CLIENT", "PARTIE", "ADRESSE_BASE", "EMAIL_ENVOI_TRACE", "EMAIL_ENVOYE"];
CasCopie[] casElargis =
[
    new("clients avec parties", "CLIENT", "CLIEN_ID_CLIEN IN (SELECT p.PRT_ID_CLIEN FROM dbo.PARTIE p)", 5),
    new("traces d'un courriel", "EMAIL_ENVOI_TRACE", "EMTRC_ID_EMAILENV IN (SELECT e.EMAILENV_ID_EMAILENV FROM dbo.EMAIL_ENVOYE e)", 5),
];
// Les lignes que chaque cas choisit dans la source (meme filtre, meme ordre : la cle decroissante), presentes dans la copie. Le
// rapport ne compte que les lignes AJOUTEES par un cas : une ligne choisie que la fermeture avait deja copiee n'y compte pas.
// fix-ok: mesure du 29/11/2026 (banc en 248 s) -- le controle exigeait « +N ajoutees » par cas ; « clients avec parties » a rendu +0
// alors que ses 5 clients etaient deja copies par la fermeture (402 parties enfants, 0 manquante) : il juge desormais la presence.
(string Table, string Cle)[] clesDesCas = [("CLIENT", "CLIEN_ID_CLIEN"), ("EMAIL_ENVOI_TRACE", "EMTRC_ID_EMTRC")];
async Task<long[]> CasPresentsAsync(string chaineCopie)
{
    var nom = new SqlConnectionStringBuilder(chaineCopie).InitialCatalog;
    return [.. await Task.WhenAll(casElargis.Zip(clesDesCas).Select(x => EntierAsync(v2.Connexion,
        $"SELECT COUNT_BIG(*) FROM (SELECT TOP ({x.First.Lignes}) {x.Second.Cle} AS Id FROM dbo.{x.Second.Table} WHERE ({x.First.Filtre}) " +
        $"ORDER BY {x.Second.Cle} DESC) s WHERE s.Id IN (SELECT {x.Second.Cle} FROM [{nom}].dbo.{x.Second.Table})")))];
}
async Task<(Rapport Rapport, long PartiesManquantes, long CourrielsManquants, long ClesNonDeclarees)> CopieElargieAsync(BaseJetable cible, ElargissementCopie elargir)
{
    var r = await CopieV2.CopierAsync(new OptionsCopie
    {
        Source = v2.Connexion, Cible = cible.Connexion, MaxLignes = Reduite, Tables = tablesElargies, Elargir = elargir,
    });
    var nom = new SqlConnectionStringBuilder(cible.Connexion).InitialCatalog;
    return (r,
        // Les parties de la source dont le client est copie, absentes de la copie (les identifiants sont gardes).
        await EntierAsync(cible.Connexion, $"SELECT COUNT_BIG(*) FROM [{nomV2}].dbo.PARTIE s WHERE s.PRT_ID_CLIEN IN (SELECT CLIEN_ID_CLIEN FROM [{nom}].dbo.CLIENT) " +
                                           $"AND s.PRT_ID_PRT NOT IN (SELECT PRT_ID_PRT FROM [{nom}].dbo.PARTIE)"),
        // Les traces copiees dont le courriel existe dans la source et manque a la copie.
        await EntierAsync(cible.Connexion, $"SELECT COUNT_BIG(*) FROM [{nom}].dbo.EMAIL_ENVOI_TRACE t WHERE t.EMTRC_ID_EMAILENV IN (SELECT EMAILENV_ID_EMAILENV FROM [{nomV2}].dbo.EMAIL_ENVOYE) " +
                                           $"AND t.EMTRC_ID_EMAILENV NOT IN (SELECT EMAILENV_ID_EMAILENV FROM [{nom}].dbo.EMAIL_ENVOYE)"),
        // Un lien non declare dans la source n'est jamais pose en cle dans la copie.
        await EntierAsync(cible.Connexion, $"SELECT COUNT_BIG(*) FROM [{nom}].sys.foreign_keys WHERE parent_object_id = OBJECT_ID('[{nom}].dbo.EMAIL_ENVOI_TRACE') " +
                                           $"AND referenced_object_id = OBJECT_ID('[{nom}].dbo.EMAIL_ENVOYE')"));
}
await using var elargie = await BaseJetable.CreerAsync("CopieElargie");
var (rapportElargie, partiesElargie, courrielsElargie, clesElargie) = await CopieElargieAsync(elargie, new ElargissementCopie
{
    LiensNonDeclares = [new("EMAIL_ENVOI_TRACE", ["EMTRC_ID_EMAILENV"], "EMAIL_ENVOYE", ["EMAILENV_ID_EMAILENV"])],
    Enfants = [new("PARTIE", ["PRT_ID_CLIEN"], "CLIENT", ["CLIEN_ID_CLIEN"])],
    Cas = casElargis,
});
await using var casSeuls = await BaseJetable.CreerAsync("CopieCasSeuls");
var (_, partiesCasSeuls, courrielsCasSeuls, _) = await CopieElargieAsync(casSeuls, new ElargissementCopie { Cas = casElargis });
// Toutes les lignes ajoutees aux N premieres, par table : parents, cas, enfants -- le volume d'une table reduite est min(source, N)
// plus ce nombre.
var ajoutsElargie = rapportElargie.AjoutsFermeture.Concat(rapportElargie.Cas.Select(c => (c.Table, c.Lignes))).Concat(rapportElargie.Enfants.Select(e => (e.Table, e.Lignes)))
    .GroupBy(a => a.Item1, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Sum(a => a.Item2), StringComparer.OrdinalIgnoreCase);
var volumesElargie = new List<string>();
foreach (var t in tablesElargies)
{
    var n = await EntierAsync(elargie.Connexion, $"SELECT COUNT_BIG(*) FROM dbo.[{t}]");
    var ajout = ajoutsElargie.GetValueOrDefault($"dbo.{t}");
    if (n != Math.Min(lignesSource[t], Reduite) + ajout || n > lignesSource[t]) volumesElargie.Add($"{t} ({n} : {lignesSource[t]} dans la source, {ajout} ajoutees)");
}
var orphelinsElargie = await OrphelinsAsync(elargie.Connexion);
var enfantsElargie = rapportElargie.Enfants.Sum(e => e.Lignes);
var casElargie = await CasPresentsAsync(elargie.Connexion);
var casFermee = await CasPresentsAsync(fermee.Connexion);
Exiger(partiesCasSeuls > 0 && courrielsCasSeuls > 0 && casFermee.Zip(casElargis).Any(x => x.First < x.Second.Lignes),
    $"Donnees de dev (contre-epreuve) : avec les seuls cas, {partiesCasSeuls} partie(s) d'un client copie et {courrielsCasSeuls} courriel(s) d'une trace copiee " +
    $"manquent a la copie ; sans elargissement, lignes choisies par les cas presentes : {string.Join(", ", casFermee.Zip(casElargis).Select(x => $"{x.First} sur {x.Second.Lignes}"))} " +
    "-- sinon le vert ci-dessous ne prouverait ni les liens ni les cas");
Exiger(partiesElargie == 0 && courrielsElargie == 0 && clesElargie == 0 && enfantsElargie > 0 && rapportElargie.Cas.Count == 2
       && casElargie.Zip(casElargis).All(x => x.First == x.Second.Lignes) && volumesElargie.Count == 0 && orphelinsElargie.Orphelins == 0
       && rapportElargie.Anomalies.Count == 0,
    $"Donnees de dev : copie reduite a {Reduite} lignes ELARGIE -- cas {string.Join(", ", rapportElargie.Cas.Zip(casElargie).Select(x => $"« {x.First.Nom} » +{x.First.Lignes} (choisies presentes : {x.Second})"))} ; " +
    $"{enfantsElargie} ligne(s) enfant(s) ({string.Join(", ", rapportElargie.Enfants.Select(e => $"{e.Lien} +{e.Lignes}"))}), parties d'un client copie manquantes : " +
    $"{partiesElargie} ; courriels d'une trace manquants (lien non declare) : {courrielsElargie}, pose en cle : {clesElargie} ; volumes = min(source, {Reduite}) + ajouts : " +
    $"{(volumesElargie.Count == 0 ? "tous" : "SAUF " + string.Join(", ", volumesElargie))} ; {orphelinsElargie.Orphelins} orpheline(s) ; anomalies : {rapportElargie.Anomalies.Count}");
// Refus : l'elargissement sans la fermeture (ses liens ne seraient pas suivis), avant toute ecriture. Jumeau accepte : la copie ci-dessus.
await using var elargieNonFermee = await BaseJetable.CreerAsync("CopieElargieNonFermee");
string? refusElargie = null;
try
{
    await CopieV2.CopierAsync(new OptionsCopie
    {
        Source = v2.Connexion, Cible = elargieNonFermee.Connexion, MaxLignes = Reduite, FermerSurLesCles = false, Tables = tablesElargies,
        Elargir = new ElargissementCopie { Cas = casElargis },
    });
}
catch (RefusCopie e) { refusElargie = e.Message; }
Exiger(refusElargie is not null && await EntierAsync(elargieNonFermee.Connexion, "SELECT COUNT(*) FROM sys.tables") == 0,
    $"Donnees de dev : un elargissement sans fermeture sur les cles est refuse, rien n'est ecrit : {refusElargie ?? "ACCEPTE"}");

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "CopieCheck : VERT" : $"CopieCheck : {echecs.Count} ECHEC(S)");
return echecs.Count == 0 ? 0 : 1;

// ----------------------------------------------------------------------------------------------------
static async Task ExecuterAsync(string chaine, string sql)
{
    await using var cn = new SqlConnection(chaine);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
    await cmd.ExecuteNonQueryAsync();
}
static async Task<object?> ScalaireAsync(string chaine, string sql)
{
    await using var cn = new SqlConnection(chaine);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
    var v = await cmd.ExecuteScalarAsync();
    return v is DBNull ? null : v;
}
static async Task<long> EntierAsync(string chaine, string sql) => Convert.ToInt64(await ScalaireAsync(chaine, sql) ?? 0);
static async Task<DataTable> LireAsync(string chaine, string sql)
{
    await using var cn = new SqlConnection(chaine);
    await cn.OpenAsync();
    await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
    var t = new DataTable();
    await using var l = await cmd.ExecuteReaderAsync();
    t.Load(l);
    return t;
}

/// <summary>
/// La table telle que RIG_DEV la declare (colonnes, types, collation, identite, cle primaire), ecrite par le banc LUI-MEME
/// (independamment de la reecriture de l'outil, Outils/Copie/Schema.cs, qu'il controle). La collation de chaque texte est
/// reprise : la copie en masse refuse deux colonnes de langues differentes (« L'ID '1036' ... ne correspond pas a l'ID '1033' »).
/// </summary>
static async Task<string> DdlBancAsync(PorteSource rigDev, string table)
{
    var colonnes = await rigDev.LignesAsync(
        "SELECT c.name, TYPE_NAME(c.system_type_id), CONVERT(int, c.max_length), CONVERT(int, c.precision), CONVERT(int, c.scale), c.is_nullable, c.is_identity, c.collation_name " +
        $"FROM sys.columns c WHERE c.object_id = OBJECT_ID('dbo.{table}') AND c.is_computed = 0 ORDER BY c.column_id", CancellationToken.None);
    var cle = await rigDev.LignesAsync(
        "SELECT COL_NAME(ic.object_id, ic.column_id) FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id " +
        $"WHERE i.is_primary_key = 1 AND i.object_id = OBJECT_ID('dbo.{table}') ORDER BY ic.key_ordinal", CancellationToken.None);
    var defs = colonnes.Select(c =>
    {
        var (nom, type, lg, pr, ec) = ((string)c[0]!, (string)c[1]!, (int)c[2]!, (int)c[3]!, (int)c[4]!);
        var t = type switch
        {
            "varchar" or "char" or "varbinary" or "binary" => $"{type}({(lg < 0 ? "max" : lg)})",
            "nvarchar" or "nchar" => $"{type}({(lg < 0 ? "max" : lg / 2)})",
            "decimal" or "numeric" => $"{type}({pr},{ec})",
            "datetime2" or "time" or "datetimeoffset" => $"{type}({ec})",
            "timestamp" => "binary(8)",
            _ => type,
        };
        return $"[{nom}] {t}{(c[7] is string collation ? $" COLLATE {collation}" : "")}{((bool)c[6]! ? " IDENTITY(1,1)" : "")}{((bool)c[5]! ? " NULL" : " NOT NULL")}";
    });
    var pk = cle.Count > 0 ? $", CONSTRAINT [PK_{table}] PRIMARY KEY CLUSTERED ({string.Join(", ", cle.Select(k => $"[{k[0]}]"))})" : "";
    return $"CREATE TABLE dbo.[{table}] ({string.Join(", ", defs)}{pk});";
}
