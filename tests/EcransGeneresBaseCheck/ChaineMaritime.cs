using System.IO;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;

/// <summary>
/// L'HYPOTHÈQUE MARITIME DE BOUT EN BOUT (lot 19 du plan-30d57fd7, 31/12/2026) : saisie, corrigée puis radiée par les vrais écrans, elle prépare ses trois envois au portail
/// des sûretés mobilières, égaux à l'octet à ceux du code de RIG v2 compilé tel quel (../EchangesCheck/TemoinMaritime.cs). Rien n'est envoyé.
/// Jouée après les autres gestes : elle prend un numéro de demande et de facture.
/// </summary>
internal static class ChaineMaritime
{
    internal static async Task JouerAsync(string racine, string greffeCode, string greffe, string commune, Func<string, GesteEcran, Task<ResultatGeste?>> jouer, Action<bool, string> exiger)
    {
        void Exiger(bool ok, string quoi) => exiger(ok, "hypothèque maritime : " + quoi);
        await using var cn = new SqlConnection(greffe);
        await using var edi = new SqlConnection(commune);
        await cn.OpenAsync();
        await edi.OpenAsync();
        async Task Ecrire(string sql) { await using var c = new SqlCommand(sql, cn); await c.ExecuteNonQueryAsync(); }
        async Task<object?> Lu(string sql) { await using var c = new SqlCommand(sql, cn); return await c.ExecuteScalarAsync() is { } v and not DBNull ? v : null; }
        async Task<string> Adresse(int id) => (string)(await Lu($"SELECT CONCAT_WS(' ', a.NumeroVoie, a.ComplementNumero, ISNULL(t.Libelle, a.TypeVoie), a.NomVoie, a.CodePostal, a.Localite) FROM rcs.Adresse a LEFT JOIN ref.TypeVoie t ON t.Code = a.TypeVoie WHERE a.Id = {id}"))!;

        // Le jeu de PROC_GESTDATE met la fraîcheur des inscriptions très loin : tout y paraîtrait périmé, et rien ne se radierait.
        await Ecrire("UPDATE ref.DateTravail SET DateFraicheur = '20261230' WHERE Code = 'WINS'");
        // Les réglages du type Q, aux valeurs de RIG_DEV (INSCRIPTION_PARAMETRE, lue le 30/12/2026).
        await Ecrire("""
            INSERT INTO rcs.TypeSurete (Code, Libelle, SerieNumero, ValiditeAnnees, EstRenouvelable, EstMontantObligatoire)
                SELECT 'Q', N'Hypothèque maritime', 'EHM', 10, 1, 0 WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeSurete WHERE Code = 'Q');
            INSERT INTO rcs.ReglageSurete (TypeSurete, Nom, Valeur, DateActivation) SELECT 'Q', v.n, v.v, '18000101' FROM (VALUES ('IsBlockchain', '1'), ('EtatBateau', '1'), ('TypeNumeroMetier', 'EHM'), ('NbAnneeDeValidite', '10'),
                ('EtatCreancier', '1'), ('EtatBienCon', '0')) AS v (n, v) WHERE NOT EXISTS (SELECT 1 FROM rcs.ReglageSurete r WHERE r.TypeSurete = 'Q' AND r.Nom = v.n);
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) SELECT 'EHM', 2025, 'ALC', 4, 'Q', 6, 1 WHERE NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'EHM' AND Annee = 2025);
            INSERT INTO rcs.ActeParTypeSurete (TypeSurete, TypeActe, EstAdmisInscription, EstAdmisRadiation, EstAuteurObligatoire) SELECT 'Q', 'BR', 0, 1, 0 WHERE NOT EXISTS (SELECT 1 FROM rcs.ActeParTypeSurete WHERE TypeSurete = 'Q' AND TypeActe = 'BR');
            INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_STRING, PARAM_VALEUR_INT, PARAM_VALEUR_TEXT, PARAM_TYPE) VALUES
                ('INSCRIPTION_CODE_ARTICLE', NULL, '16-PNLM', 0, 'TypeInscr=Q;TypeForma=C', 'INSCRIPTION_CODE_ARTICLE'), ('INSCRIPTION_CODE_ARTICLE', NULL, '16-PNLM', 0, 'TypeInscr=Q;TypeForma=R', 'INSCRIPTION_CODE_ARTICLE');
            """);

        var (attendus, prepares) = (new List<object>(), new List<(string Quoi, byte[] Flux, byte[] Fichier, string Reference, string Nom)>());
        var id = 0;
        async Task Envoi(string quoi, string code)
        {
            attendus.Add(await TemoinMaritime.CasAsync(cn, code, greffeCode, id, Adresse));
            var refus = await HypothequesMaritimes.PreparerAsync(cn, edi, greffeCode, () => new DateTime(2026, 12, 31, 10, 0, 0), null, default);
            await using var c = new SqlCommand("SELECT x.Flux, f.Contenu, x.Reference, f.Nom FROM edi.FluxSortant x JOIN edi.FichierSortant f ON f.Id = x.IdFichier WHERE x.CodeEdi = @c AND x.RigId = @i", edi);
            c.Parameters.AddWithValue("@c", code);
            c.Parameters.AddWithValue("@i", id);
            await using var r = await c.ExecuteReaderAsync();
            var trouves = 0;
            while (await r.ReadAsync()) { trouves++; prepares.Add((quoi, (byte[])r[0], (byte[])r[1], (string)r[2], (string)r[3])); }
            Exiger(trouves == 1 && refus.Count == 0, $"{quoi} : un envoi préparé ({trouves}){(refus.Count == 0 ? "" : " ; " + string.Join(" / ", refus))}");
            if (trouves == 0) attendus.RemoveAt(attendus.Count - 1);
        }
        static string Dit(ResultatGeste? r) => r is null ? "illisible" : $"{r.Message} {string.Join(" / ", (r.Erreurs ?? []).Select(e => $"{e.Champ} = {e.Message}"))}";
        async Task<string?> Etat() => await Lu($"SELECT Etat FROM rcs.EnvoiHypothequeMaritime WHERE IdSurete = {id}") as string;

        // 1. La fiche du navire et de ses deux copropriétaires, dans « Bateaux et navires » ; des parts qui ne font pas 100 sont refusées. Puis l'inscription, par le numéro du navire.
        GesteEcran Fiche(string part) => new(TypeGeste.Ajouter, [], new Dictionary<string, string>
        {
            ["Bateau › Nature"] = "Navire", ["Bateau › Numéro d'enregistrement"] = "900001", ["Bateau › Nom"] = "L'ÉTOILE DU BANC", ["Bateau › Port"] = "LR", ["Bateau › Registre"] = "RIF", ["Bateau › Jauge"] = "12,5",
            ["Bateau › Nationalité"] = "FRANCAISE",
            ["Copropriété › Copropriétaires"] = $$"""[{"Civilité":"PM","Nom ou raison sociale":"LOCATAIRE DU BANC","Part (%)":"{{part}}","Gérant":"oui"},{"Civilité":"PM","Nom ou raison sociale":"ARMEMENT DU BANC","Part (%)":"40"}]""",
        });
        Dictionary<string, string> Saisie() => new()
        {
            ["Débiteur › Numéro de gestion"] = "2013B13301", ["Inscription › Type d'inscription"] = "Q", ["Inscription › Date d'inscription"] = "2025-06-12",
            ["Créancier › Nom du créancier"] = "PEAC (FRANCE)", ["Créancier › Forme juridique"] = "SA", ["Créancier › SIREN du créancier"] = "448397042", ["Créancier › Ville du RCS"] = "7501",
            ["Créancier › Adresse du créancier"] = "29 rue du Louvre", ["Créancier › Code postal"] = "75002", ["Créancier › Ville"] = "Paris",
            ["Créance › Montant total"] = "125244,14", ["Créance › Date d'expiration"] = "2030-03-31",
            ["Bateau › Numéro du bateau"] = "900001",
            ["Facturation › Client à facturer"] = "L3CPT",
        };
        var refuse = await jouer("PROC_BATEAU", Fiche("50"));
        Exiger(refuse is { Fait: false } && Dit(refuse).Contains("La somme des parts est différente de 100 (90)", StringComparison.Ordinal), $"des parts qui font 90 sont refusées ({Dit(refuse)})");
        var fiche = await jouer("PROC_BATEAU", Fiche("60"));
        Exiger(fiche is { Fait: true }, $"la fiche du navire est créée ({Dit(fiche)})");
        var cree = await jouer("PROC_CINS", new GesteEcran(TypeGeste.Creer, [], Saisie()));
        id = await Lu("SELECT TOP (1) i.Id FROM rcs.Surete i JOIN rcs.Navire n ON n.Id = i.IdNavire WHERE i.TypeSurete = 'Q' AND n.NumeroEnregistrement = '900001' ORDER BY i.Id DESC") as int? ?? 0;
        Exiger(cree is { Fait: true } && id > 0 && await Etat() == "Nouveau", $"saisie à l'écran, l'inscription est à envoyer ({Dit(cree)})");
        if (id == 0) return;
        // Sans ce lien, l'envoi n'aurait pas la part du débiteur, et le témoin non plus : les octets resteraient égaux.
        Exiger(await Lu($"SELECT c.Part FROM rcs.PartieSurete p JOIN rcs.CoproprieteNavire c ON c.Id = p.IdCoproprieteNavire JOIN rcs.Surete i ON i.Id = p.IdSurete AND i.IdNavire = c.IdNavire WHERE p.IdSurete = {id} AND p.Qualite = N'Debiteur'") is 60m,
            "le débiteur, donné par son numéro de gestion, est relié à sa part de 60 %");
        var tot = await jouer("PROC_RADINS", Radiation(id));
        Exiger(tot is { Fait: false } && Dit(tot).Contains("en cours de transmission", StringComparison.Ordinal), $"pas de radiation avant que le portail la connaisse ({Dit(tot)})");
        await Envoi("création", HypothequesMaritimes.CodeCreation);

        // 2. Corriger, puis 3. radier, une fois le numéro du portail reçu.
        await Ecrire($"UPDATE rcs.EnvoiHypothequeMaritime SET Uuid = 'essai-chaine' WHERE IdSurete = {id}");
        var corrige = await jouer("PROC_XINS", new GesteEcran(TypeGeste.Enregistrer, [$"I{id}"], new Dictionary<string, string> { ["Créance › Montant total"] = "99000,50" }));
        Exiger(corrige is { Fait: true } && await Etat() == "Modifie", $"corrigée à l'écran, sa modification est à envoyer ({Dit(corrige)})");
        await Envoi("modification", HypothequesMaritimes.CodeModification);
        var radie = await jouer("PROC_RADINS", Radiation(id));
        Exiger(radie is { Fait: true } && await Etat() == "Radie", $"radiée à l'écran, sa radiation est à envoyer ({Dit(radie)})");
        await Envoi("radiation", HypothequesMaritimes.CodeRadiation);

        var sources = Environment.GetEnvironmentVariable("RIGV2_SOURCES") is { Length: > 0 } s ? s : @"D:\RigApplication\Source";
        var temoin = attendus.Count == prepares.Count && attendus.Count > 0 ? await TemoinMaritime.JouerAsync(racine, sources, attendus) : [];
        Exiger(temoin.Count == 3, $"les trois envois sont préparés ({prepares.Count})");
        for (var n = 0; n < temoin.Count; n++)
        {
            var (v2, v3) = (temoin[n], prepares[n]);
            var egaux = v2.Fichier.Length > 0 && v2.Flux.SequenceEqual(v3.Flux) && v2.Fichier.SequenceEqual(v3.Fichier) && v2.Reference == v3.Reference && v2.Nom == v3.Nom;
            Exiger(egaux, $"{v3.Quoi} : flux ({v2.Flux.Length} octets), fichier, référence et nom égaux au code de RIG v2{(egaux ? "" : $"\n  RIG v2 : {Encoding.UTF8.GetString(v2.Fichier)} {v2.Reference} {v2.Nom} {v2.Erreur}\n  V3     : {Encoding.UTF8.GetString(v3.Fichier)} {v3.Reference} {v3.Nom}")}");
        }
    }

    private static GesteEcran Radiation(int id) => new(TypeGeste.Enregistrer, [$"I{id}"], new Dictionary<string, string> { ["Décision › Décision"] = "Radier", ["Radiation › Code de l'acte"] = "BR", ["Radiation › Date de l'acte"] = "2026-02-01" });
}
