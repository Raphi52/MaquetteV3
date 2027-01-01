using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;
using B = BancBodacc;
using Bdf = BancBanqueDeFrance;

// Section « TIRAGE BODACC » du banc des echanges (lot 14 du plan-9ec7f16d, 23/12/2026) : Bodacc.cs compare des annonces CHOISIES ; ici elles sont TIREES AU SORT dans la copie
// de dev (ordre de l'empreinte MD5 de leur identifiant : le tirage se rejoue a l'identique). Pour les quatre familles, le code de RIG v2 (OracleV2\OracleBodacc.proj) et la V3
// extraient et construisent les memes annonces : flux, references, etats, noms de fichiers et contenu des zips sont compares octet a octet, hors heure d'emission.
// Une annonce ancienne que le schema d'aujourd'hui refuse doit etre refusee des deux cotes ; chaque famille doit avoir au moins vingt annonces ACCEPTEES.
internal static class BancTirageBodacc
{
    private const string Greffe = "3801";
    private const int Tirage = 150, TiragePcl = 60, PremierBordereau = 900001;

    public static async Task JouerAsync(string racine, string sourcesV2, Action<bool, string> exigerTout)
    {
        Console.WriteLine();
        Console.WriteLine("--- Annonces BODACC tirees au sort (lot 14 du plan-9ec7f16d)");
        void Exiger(bool ok, string quoi) => exigerTout(ok, "TIRAGE BODACC : " + quoi);
        var exe = await Bdf.TemoinAsync(racine, sourcesV2, "OracleBodacc", Exiger);
        if (exe == "") return;
        var source = Bdf.Source();
        var tmp = Directory.CreateTempSubdirectory("EchangesTirage_").FullName;
        try
        {
            await using var v2Edi = await BaseJetable.CreerAsync("TirageV2Edi");
            await using var v2 = await BaseJetable.CreerAsync("TirageV2G" + Greffe);
            await using var commune = await BaseJetable.CreerAsync("TirageCommune");
            await using var v3 = await BaseJetable.CreerAsync("TirageV3G" + Greffe);
            foreach (var b in new[] { commune, v3 }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
            await B.Sql(v2Edi.Connexion, string.Format(CultureInfo.InvariantCulture, Bdf.TablesEdiV2, 13405719));
            var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "" };
            await B.Sql(commune.Connexion, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@c, @c, @s, @c, @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@c", Greffe), ("@s", serveur.DataSource), ("@b", v3.Nom));
            var bases = new BaseRig(commune.Connexion);
            await using (var cn = await bases.OuvrirAsync()) await FluxSortants.ReprendreNumerotationAsync(cn, 13405718, default);

            // --- Le tirage. Une annonce par identifiant client : les schemas de la DILA refusent un doublon dans un fichier.
            async Task<List<int>> Ids(string sql) => [.. (await B.Lignes(source, sql)).Select(l => (int)l[0]!)];
            static string Liste(IEnumerable<int> ids) => string.Join(",", ids.DefaultIfEmpty(0));
            var annonces = new Dictionary<FamilleBodacc, List<int>>();
            foreach (var f in AnnoncesBodacc.Familles.Where(f => !f.ParBordereau))
                annonces[f] = await Ids($"""
                    SELECT TOP ({Tirage}) MIN(BDCCR_ID_BDCRC) FROM BODACC JOIN BORDEREAU ON BRDRC_ID_BRDRC = BDCCR_ID_BRDRC
                    WHERE BDCCR_FLUX_XML IS NOT NULL AND BDCCR_IDENTIFIANT_CLIENT IS NOT NULL AND BRDRC_TYPE_BODACC IN ({string.Join(", ", f.TypesBordereau.Select(t => $"'{t}'"))})
                    GROUP BY BDCCR_IDENTIFIANT_CLIENT ORDER BY {Bdf.AuSort("MIN(BDCCR_ID_BDCRC)")}
                    """);
            var bordereaux = await Ids($"SELECT TOP ({TiragePcl}) BRDRC_ID_BRDRC FROM BORDEREAU WHERE BRDRC_TYPE_BODACC = 'A_PCL' AND BRDRC_DONNEES_XML IS NOT NULL AND EXISTS (SELECT 1 FROM BODACC WHERE BDCCR_ID_BRDRC = BRDRC_ID_BRDRC) ORDER BY {Bdf.AuSort("BRDRC_ID_BRDRC")}");
            var choisies = $"(BDCCR_ID_BDCRC IN ({Liste(annonces.Values.SelectMany(x => x))}) OR BDCCR_ID_BRDRC IN ({Liste(bordereaux)}))";
            foreach (var (table, filtre) in new[]
            {
                ("BODACC", choisies), ("BORDEREAU", $"BRDRC_ID_BRDRC IN ({Liste(bordereaux)})"), ("TYPE_BODACC", "1 = 1"),
                ("ACTION_RCS", $"ACTRC_ID_BDCRC IN (SELECT BDCCR_ID_BDCRC FROM BODACC WHERE {choisies})"),
                ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM ACTION_RCS WHERE ACTRC_ID_BDCRC IN (SELECT BDCCR_ID_BDCRC FROM BODACC WHERE {choisies}))"),
                ("INSCRIPTION_RCS", $"INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM ACTION_RCS WHERE ACTRC_ID_BDCRC IN (SELECT BDCCR_ID_BDCRC FROM BODACC WHERE {choisies}))"),
            })
                await Bdf.CopierAsync(source, v2.Connexion, v3.Connexion, table, filtre);

            // La veille de l'envoi : chaque famille a son bordereau valide (2), ses annonces « a envoyer » (1) ; les bordereaux judiciaires tires redeviennent valides, jamais transmis.
            foreach (var (cn, s) in new[] { (v2.Connexion, "dbo"), (v3.Connexion, "v2") })
            {
                var bordereau = PremierBordereau;
                foreach (var (f, ids) in annonces)
                {
                    await B.Sql(cn, $"""
                        SET IDENTITY_INSERT {s}.BORDEREAU ON;
                        INSERT INTO {s}.BORDEREAU (BRDRC_ID_BRDRC, BRDRC_ID_DMND, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_ETAT_XML) VALUES ({bordereau}, 0, 'TIRAGE{bordereau}', '{f.TypesBordereau[0]}', {ids.Count}, '2');
                        UPDATE {s}.BODACC SET BDCCR_ETAT_XML = '1', BDCCR_ID_BRDRC = {bordereau} WHERE BDCCR_ID_BDCRC IN ({Liste(ids)});
                        """);
                    bordereau++;
                }
                await B.Sql(cn, $"UPDATE {s}.BORDEREAU SET BRDRC_ETAT_XML = '2', BRDRC_ID_TRANSMISSION_XML = NULL WHERE BRDRC_ID_BRDRC IN ({Liste(bordereaux)});");
            }

            // --- Les deux mondes.
            var horloge = new Bdf.Horloge();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(CatalogueGreffes.CleAuthentification, serveur.ConnectionString), new(EnvoiAnnoncesBodacc.CleGreffes, Greffe),
                                                                                  new(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, Path.Combine(tmp, "sortie"))]).Build();
            EnvoiAnnoncesBodacc Envoi(IConfiguration c) => new(new CatalogueGreffes(bases, c), bases, new JournalErreurs(bases, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c,
                                                               NullLogger<EnvoiAnnoncesBodacc>.Instance, horloge);
            var envoi = Envoi(configuration);
            var (code, sortie) = await B.Lancer(exe, ["--edi", B.PourV2(v2Edi.Connexion), "--greffe", $"{Greffe}={B.PourV2(v2.Connexion)}", "--actifs", Greffe, "--tmp", Directory.CreateDirectory(Path.Combine(tmp, "v2")).FullName,
                .. AnnoncesBodacc.Familles.SelectMany(f => new[] { "--param", $"{f.CodeEdi}:SchemaValidateur={envoi.Schema(f).Validateur}", "--param", $"{f.CodeEdi}:SchemaLocation={envoi.Schema(f).Localisation}" })]);
            Exiger(code == 0 && sortie.Contains("fichiers=4", StringComparison.Ordinal), $"le code V2 extrait et construit ses quatre fichiers ({B.Resume(sortie)})");
            // Le partage des schemas coupe (dossier absent), puis a moitie la (le schema sans ceux qu'il inclut) : une erreur par famille, aucune annonce refusee, tout reste du.
            // Mesure le 23/12/2026 : une coupure de \\ged2 refusait les 150 annonces de chaque famille. Le passage suivant, schemas revenus, est le jumeau accepte.
            var seuls = Directory.CreateDirectory(Path.Combine(tmp, "schemas-seuls")).FullName;
            foreach (var f in AnnoncesBodacc.Familles) File.Copy(envoi.Schema(f).Validateur, Path.Combine(seuls, f.Schema));
            var fiche = (await new CatalogueGreffes(bases, configuration).ListerAsync()).Single(g => g.Code == Greffe);
            foreach (var (h, mn, charge) in new[] { (21, 1, EnvoiAnnoncesBodacc.ChargeExtraire), (21, 6, EnvoiAnnoncesBodacc.ChargeConstruire) })
            {
                horloge.Utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Today.AddHours(h).AddMinutes(mn), DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time"));
                const string Ecrits = "SELECT COUNT(*), (SELECT COUNT(*) FROM edi.FichierSortant), (SELECT COUNT(*) FROM soc.ErreurTechnique), (SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%ne se lit pas%') FROM edi.FluxSortant WHERE Etat <> 6";
                foreach (var (dossier, quoi) in new[] { (Path.Combine(tmp, "coupe"), "absents"), (seuls, "sans ceux qu'ils incluent") })
                {
                    var avant = (await B.Lignes(commune.Connexion, Ecrits))[0];
                    await Envoi(new ConfigurationBuilder().AddConfiguration(configuration).AddInMemoryCollection([new(EnvoiAnnoncesBodacc.CleSchemas, dossier)]).Build())
                        .TraiterAsync(new ElementFile(1, EnvoiAnnoncesBodacc.NomTraitement, Greffe, charge, 0), default);
                    var apres = (await B.Lignes(commune.Connexion, Ecrits))[0];
                    var du = await envoi.ChargesDuesAsync(fiche, horloge.Utc, default);
                    Exiger((int)apres[0]! == (int)avant[0]! && (int)apres[1]! == (int)avant[1]! && (int)apres[2]! == (int)avant[2]! + 4 && (int)apres[3]! == (int)avant[3]! + 4 && du.Contains(charge)
                           && await B.Scalaire(commune.Connexion, "SELECT TOP (1) 1 FROM edi.FluxSortant WHERE Etat = 6 AND Erreur LIKE '%ne se lit pas%'") is null,
                        $"« {charge} », schemas {quoi} : une erreur par famille, aucune annonce refusee, aucun fichier inscrit, tout reste du");
                }
                await envoi.TraiterAsync(new ElementFile(1, EnvoiAnnoncesBodacc.NomTraitement, Greffe, charge, 0), default);
            }

            // --- La comparaison, famille par famille. L'heure d'emission est celle de chaque passage ; le message d'un refus du schema est celui de .NET, sa presence seule se compare.
            static string Texte(object? v) => v switch
            {
                null => "", byte[] o => Regex.Replace(Encoding.UTF8.GetString(o), "<dateHeureEmission>[^<]*", "<dateHeureEmission>"),
                string t when t.Contains("RIG.XML.RigXml", StringComparison.Ordinal) => "refuse par le schema",
                string t when Regex.Match(t, @"^(.* : )(?:Il existe une erreur dans le document XML|There is an error in XML document) (\(\d+, \d+\))\.$") is { Success: true } m => m.Groups[1].Value + "XML illisible " + m.Groups[2].Value,
                _ => Convert.ToString(v, CultureInfo.InvariantCulture)!,
            };
            static List<string> Entrees(object? zip) => zip is byte[] o ? [.. B.Entrees(o).Select(e => e.Nom + "|" + Texte(e.Octets))] : ["sans contenu"];
            foreach (var f in AnnoncesBodacc.Familles)
            {
                var flux2 = await B.Lignes(v2Edi.Connexion, $"SELECT FLUSOR_RIG_ID, FLUSOR_ETAT, FLUSOR_FLUX_TYPE, FLUSOR_REFERENCE, FLUSOR_ID_FICSOR, FLUSOR_ERREUR, FLUSOR_FLUX FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = '{f.CodeEdi}' ORDER BY 1");
                var flux3 = await B.Lignes(commune.Connexion, $"SELECT RigId, Etat, Type, Reference, IdFichier, Erreur, Flux FROM edi.FluxSortant WHERE CodeEdi = '{f.CodeEdi}' ORDER BY 1");
                var differents = flux2.Zip(flux3).Where(p => p.First.Where((v, i) => Texte(v) != Texte(p.Second[i])).Any()).Select(p => $"{p.First[0]} (colonnes {string.Join(", ", p.First.Select((v, i) => (v, i)).Where(c => Texte(c.v) != Texte(p.Second[c.i])).Select(c => c.i))})").ToList();
                var fichier2 = (await B.Lignes(v2Edi.Connexion, $"SELECT FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM FICHIER_SORTANT WHERE FICSOR_CODE_EDI = '{f.CodeEdi}' ORDER BY 1")).ToList();
                var fichier3 = (await B.Lignes(commune.Connexion, $"SELECT Nom, Contenu FROM edi.FichierSortant WHERE CodeEdi = '{f.CodeEdi}' ORDER BY 1")).ToList();
                var memesFichiers = fichier2.Count == 1 && fichier3.Count == 1 && Texte(fichier2[0][0]) == Texte(fichier3[0][0]) && Entrees(fichier2[0][1]).SequenceEqual(Entrees(fichier3[0][1]));
                // Un vieux depot de comptes sans type n'est pris d'aucun cote (BodaccCEdiSortant.cs:127) : il reste dans le tirage, et aucun flux ne doit le porter.
                var sansType = f == AnnoncesBodacc.C ? await Ids($"SELECT BDCCR_ID_BDCRC FROM BODACC WHERE BDCCR_TYPE_BODACC IS NULL AND BDCCR_ID_BDCRC IN ({Liste(annonces[f])})") : [];
                var (attendus, acceptes) = ((f.ParBordereau ? bordereaux.Count : annonces[f].Count) - sansType.Count, flux3.Count(l => l[4] is not null));
                Exiger(flux2.Count == attendus && flux3.Count == attendus && differents.Count == 0 && memesFichiers && acceptes >= 20,
                    $"{f.Libelle} : {attendus - differents.Count - Math.Abs(flux2.Count - flux3.Count)} sur {attendus} {(f.ParBordereau ? "bordereaux tires" : "annonces tirees")} au sort identiques a la V2 ({acceptes} dans le fichier, {attendus - acceptes} refuses des deux cotes{(sansType.Count > 0 ? $", {sansType.Count} sans type pris par aucun" : "")}), fichier {(memesFichiers ? "identique" : "DIFFERENT")}"
                    + (differents.Count == 0 ? "" : $" : {string.Join(" ; ", differents.Take(6))}"));
                if (differents.Count > 0)
                    foreach (var (monde, flux) in new[] { ("V2", flux2), ("V3", flux3) })
                        foreach (var g in flux.Where(l => l[5] is not null).GroupBy(l => Regex.Replace(Texte(l[5]).Split('\n')[0], @"\d+", "#")).Take(3)) Console.WriteLine($"    {monde} : {g.Count()} fois « {(g.Key.Length > 260 ? g.Key[..260] : g.Key)} »");
            }
        }
        finally { try { Directory.Delete(tmp, true); } catch (IOException) { } }
    }
}
