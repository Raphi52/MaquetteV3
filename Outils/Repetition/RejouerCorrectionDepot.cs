using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.DepotCorrigeV2;
using FC = RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE CORRECTION DE DEPOT (XDAS, XDCA) DE RIG v2 DANS LA V3 (lot 4 du plan-30d57fd7, 28/12/2026), par la methode de « Correction d'une formalité » (RejouerCorrectionFormalite.cs) :
/// RIG v2 ne garde pas l'ancienne valeur. L'outil prend le depot tel que RIG v2 l'a LAISSE, ALTERE dans la V3 tout champ que l'ecran sait corriger, remet les actes que le passage a retires
/// (ACTE_DEPOSE_HISTO), ote ceux qu'il a ajoutes, enregistre par l'ecran les valeurs de RIG v2, et compare TOUTES les colonnes du depot, de l'action, de l'exercice, des evenements et des
/// actes, puis la trace : sa demande, son arrivee, sa ligne du rapport, ses editions.
/// AJOUTES PAR LE PASSAGE : les actes numerotes apres le dernier acte des demandes validees dans les deux jours d'avant. Une declaration que la case du depot ajoute seule (CONFI, RESUL, BILAS,
/// SIMPL) n'est pas saisie : la V3 doit la creer.
/// PAS COMPARE : ce que la numerisation, Infogreffe et l'INPI ecrivent APRES le passage (EcritApres) ; un acte transmis depuis en V2 vaut « a transmettre » en V3 ; les numeros neufs.
/// Le jeu est remis en etat a la fin, meme apres un refus.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Les colonnes d'un acte que d'autres ecrivent apres la correction : la numerisation (VIDIGED, « Actes numérisés » pour « sans document »), la saisie du bilan, l'envoi a Infogreffe, les commandes web.</summary>
    private static bool EcritApres(string colonne) => colonne is "ACTDP_ID_ACDPS" or "ACTDP_SCAN" or "ACTDP_DateArchivage" or "ACTDP_IDAminum" or "ACTDP_EMPREINTE_MD5" or "ACTDP_PAGE_GARDE" or "ACTDP_ID_GED" or "ACTDP_NUM_INFOGREFFE" or "ACTDP_SANS_DOCUMENT"
        || new[] { "VIDI", "SAISIE_BILAN", "EDI_INFOGREFFE", "CMDWEB", "NUMERISATION" }.Any(m => colonne.Contains(m, StringComparison.Ordinal));

    /// <summary>La version de RIG v2 qui n'ecrit plus « a facturer » sur une correction de depot : 1 sur toutes les demandes XDAS et XDCA d'avant, 0 sur toutes celles d'apres (RIG_DEV).</summary>
    private static readonly DateTime SansFactureDepuis = new(2026, 3, 19);

    /// <summary>La demande qui a depose, prise dans la copie de RIG v2 : rcs.Demande et son action (le modele neuf ne lit plus v2.DEMANDE).</summary>
    private static async Task CopierOrigineAsync(SqlConnection v2, SqlConnection v3, int origine, int idAction)
    {
        if ((await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @k", ("@k", origine))).SingleOrDefault() is not { } o) return;
        await ExecuterSqlAsync(v3, """
            SET IDENTITY_INSERT rcs.Demande ON;
            INSERT INTO rcs.Demande (Id, NumeroDemande, CodeFonction, Etat, Nom, NumeroIndicatif, CreeLe, ValideeLe) VALUES (@k, @n, @c, @e, @nom, @i, @cree, @v);
            SET IDENTITY_INSERT rcs.Demande OFF;
            INSERT INTO rcs.DemandeObjet (IdDemande, Nature, Role, IdAction) VALUES (@k, N'Action', N'Principal', @a);
            """, ("@k", origine), ("@n", o["DMND_NUM_DEMANDE"]), ("@c", T(o, "DMND_CODE_PROSS")), ("@e", T(o, "DMND_ETAT_DEMANDE")), ("@nom", o["DMND_NOM"]), ("@i", o["DMND_NUM_INDICATIF"]),
            ("@cree", o["DMND_DATE_CREATION"]), ("@v", o["DMND_DATE_VALIDATION"]), ("@a", idAction));
    }

    internal static async Task<int> CorrectionDepotAsync(int idPassage, string adresse, string fichier, TextWriter sortie, string? source = null)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;
        var x = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS IN ('XDAS', 'XDCA') AND DMND_ETAT_DEMANDE = 'V'", ("@d", idPassage))).SingleOrDefault();
        if (x?["DMND_ID_ACTRC"] is not int idAction) { sortie.WriteLine($"Demande {idPassage} : pas une correction de depot validee."); return 2; }
        var v = T(x, "DMND_CODE_PROSS") == "XDAS" ? Actes : DepotCorrigeV2.Comptes;
        var titre = $"{v.Processus} {idPassage}";
        var (debut, fin) = (Instant(x["DMND_DATE_CREATION"]).AddSeconds(-2), Instant(x["DMND_DATE_VALIDATION"]).AddSeconds(5));
        if ((await LireAsync(v3, "SELECT IdDepot FROM rcs.Action WHERE Id = @a", ("@a", idAction))).SingleOrDefault()?["IdDepot"] is not int id || await DepotCorrigeV2.LireAsync(v3, null, v, id, default) is not { } f)
        { sortie.WriteLine($"{titre} : le depot n'est pas dans ce jeu, ou n'existe plus."); return 2; }
        titre += $" sur le depot {f.Numero}";
        // Un depot ancien : le jeu ne porte pas la demande qui l'a depose ; la base d'un greffe, elle, la garde.
        if (f.IdDemande is null && x["DMND_ID_AUTRE"] is int origine && (await LireAsync(v3, "SELECT 1 AS Un FROM {DEMANDE} WHERE DMND_ID_DMND = @d", ("@d", origine))).Count == 0)
            await CopierOrigineAsync(v2, v3, origine, idAction);
        // Les actes que le passage a ajoutes.
        var seuil = (await LireAsync(v2, """
            SELECT MAX(ACTDP_ID_ACDPS) AS Seuil FROM dbo.ACTE_DEPOSE JOIN dbo.ACTION_RCS ON ACTRC_ID_DPTRC = ACTDP_ID_DPTRC JOIN dbo.DEMANDE ON DMND_ID_ACTRC = ACTRC_ID_ACTRC
            WHERE DMND_DATE_VALIDATION BETWEEN DATEADD(DAY, -2, @debut) AND @debut AND DMND_DATE_CREATION < @debut
              AND NOT EXISTS (SELECT 1 FROM dbo.DEMANDE AS s WHERE s.DMND_ID_ACTRC = ACTRC_ID_ACTRC AND s.DMND_CODE_PROSS IN ('XDAS', 'XDCA', 'XACTION') AND s.DMND_DATE_VALIDATION >= @debut)
            """, ("@debut", debut))).Single()["Seuil"] as int? ?? int.MaxValue;
        var retires = (await LireAsync(v2, "SELECT * FROM dbo.ACTE_DEPOSE_HISTO WHERE ACTDPH_ID_DPTRC = @d", ("@d", id))).Where(h => f.Pieces.All(p => !Equals(p["Id"], h["ACTDPH_ID_ACDPS"]))).ToList();

        // LA PHOTO du jeu, remise a la fin.
        var photos = new List<(string Table, List<Dictionary<string, object?>> Lignes)> { ("rcs.Depot", [f.Tables[FC.TDepot]]), ("rcs.Action", [f.Tables[FC.TAction]]) };
        if (f.Tables.TryGetValue(TExercice, out var exercice)) photos.Add((TExercice, [exercice]));
        photos.Add(("rcs.EvenementRegistre", f.Evenements));
        photos.Add(("rcs.ActeDepose", f.Pieces));
        var phases = await LireAsync(v3, "SELECT DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT FROM v2.DEMANDE_EDITION JOIN {DEMANDE} ON DMND_ID_DMND = DMNED_ID_DMND WHERE DMND_ID_ACTRC = @a", ("@a", idAction));
        var (alteres, intouches) = (0, new List<string>());
        async Task Alterer(string table, object? idLigne, string colonne, object? altere)
        {
            try { await ExecuterSqlAsync(v3, $"UPDATE {table} SET {colonne} = @v WHERE Id = @id", ("@v", altere), ("@id", idLigne)); alteres++; }
            catch (SqlException) { intouches.Add($"{table}.{colonne}"); } // une contrainte de la base refuse la valeur alteree : ce champ garde la sienne, dit en sortie.
        }
        async Task<object?> Autre(FC.Genre genre, string? liste, bool requis, object? avant)
        {
            if (liste is not null && ListeDeCodes.Neuves.TryGetValue(liste, out var table) && (requis || avant is null))
                return (await LireAsync(v3, $"SELECT TOP (1) Code FROM {table} WHERE Code <> @c ORDER BY Code", ("@c", avant ?? ""))).Single()["Code"];
            return genre switch
            {
                FC.Genre.Case => avant is not true, FC.Genre.Date => avant is DateTime d ? d.AddDays(1) : new DateTime(2000, 1, 1),
                FC.Genre.Montant => avant is null ? 1m : Convert.ToDecimal(avant, CultureInfo.InvariantCulture) + 1, _ => avant is null || Convert.ToString(avant, CultureInfo.InvariantCulture)!.Trim() is "" or "0" ? "9" : null,
            };
        }
        try
        {
            // LA SAISIE : ce que RIG v2 a laisse.
            var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
            void Poser(string section, string champ, string valeur) => valeurs[GesteEcran.Cle(section, champ)] = valeur;
            foreach (var c in v.Champs.Where(c => !c.Lecture && f.Tables.ContainsKey(c.Table))) Poser(c.Section, c.Libelle, FC.Forme(c.Genre, f.Valeur(c.Table, c.Colonne)));
            if (!v.Comptes) Poser(FC.Evenements, FC.ListeEvenements, FC.Grille(f.Evenements, "Id", FC.ColonnesEvenements));
            var declarations = PiecesDesCases(f.Valeur(FC.TDepot, "EstConfidentiel") is true, f.Valeur(FC.TDepot, "EstResultatConfidentiel") is true, f.Valeur(FC.TDepot, "EstPresentationSimplifiee") is true).ToList();
            // Un depot dont les declarations ne suivent pas les cases ne les a pas changees dans ce passage : les changer ici en ajouterait une.
            var casesLibres = v.Comptes && declarations.All(d => d.Voulue == f.Pieces.Any(p => T(p, "TypeActe") == d.Piece));
            var ajoutes = f.Pieces.Where(p => Convert.ToInt32(p["Id"], CultureInfo.InvariantCulture) > seuil).ToList();
            foreach (var p in ajoutes.ToList())
                try { await ExecuterSqlAsync(v3, "DELETE FROM rcs.ActeDepose WHERE Id = @id", ("@id", p["Id"])); }
                catch (SqlException) { ajoutes.Remove(p); intouches.Add("un acte ajouté que la base retient"); }
            Poser(SectionActes, ListeActes, FC.Grille(f.Pieces.Where(p => !ajoutes.Contains(p) || !casesLibres || !declarations.Any(d => d.Voulue && d.Piece == T(p, "TypeActe")))
                .Select(p => ajoutes.Contains(p) ? new Dictionary<string, object?>(p, StringComparer.OrdinalIgnoreCase) { ["Id"] = null } : p), "Id", ColonnesActes));
            foreach (var h in retires)
                await ExecuterSqlAsync(v3, "INSERT INTO rcs.ActeDepose (IdDepot, Ordre, TypeActe) VALUES (@d, @o, @t)", ("@d", id), ("@o", 200 + retires.IndexOf(h)), ("@t", T(h, "ACTDPH_ABREGE_PIECE")));

            // L'AVANT : chaque champ modifiable altere.
            // « Non transmis à l'INPI » donne le meme etat a l'acte et a ses donnees : un depot ou ils different ne l'a pas change dans ce passage.
            var restants = f.Pieces.Where(p => !ajoutes.Contains(p)).ToList();
            var inpiLibre = f.CentreFormalites != "J" && f.Pieces.All(p => !Partie(p["EtatInpi"]) && !Partie(p["EtatInpiDonnees"]) && T(p, "EtatInpi") == T(p, "EtatInpiDonnees"));
            foreach (var c in v.Champs.Where(c => !c.Lecture && f.Tables.ContainsKey(c.Table)))
            {
                var avant = f.Valeur(c.Table, c.Colonne);
                if (c.Colonne == "EstEnvoyeInpi" && !inpiLibre || !casesLibres && c.Colonne is "EstConfidentiel" or "EstResultatConfidentiel" or "EstPresentationSimplifiee") { intouches.Add($"{c.Table}.{c.Colonne}"); continue; }
                if (c.Genre == FC.Genre.Date && avant is DateTime { TimeOfDay.Ticks: > 0 }) { intouches.Add($"{c.Table}.{c.Colonne} (un instant)"); continue; }
                await Alterer(c.Table, f.Cle(c.Table), c.Colonne, await Autre(c.Genre, c.Liste, c.Requis, avant));
                if (c.Colonne == "EstEnvoyeInpi")
                    foreach (var p in restants.Where(p => T(p, "EtatInpi") == (avant is true ? "0" : "1")))
                        foreach (var e in new[] { "EtatInpi", "EtatInpiDonnees" }) await Alterer("rcs.ActeDepose", p["Id"], e, avant is true ? "1" : "0");
            }
            foreach (var (table, lignes, colonnes) in new[] { ("rcs.EvenementRegistre", f.Evenements, FC.ColonnesEvenements), ("rcs.ActeDepose", restants, ColonnesActes) })
                foreach (var ligne in lignes)
                    foreach (var c in colonnes)
                        await Alterer(table, ligne["Id"], c.Nom, c.Nom == "Ordre" ? Convert.ToInt32(ligne[c.Nom] ?? 0, CultureInfo.InvariantCulture) + 50 : await Autre(c.Genre, c.Liste, c.Requis, ligne[c.Nom]));

            var editionsV2 = await LireAsync(v2, "SELECT * FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d ORDER BY LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC", ("@d", idPassage));
            foreach (var e in v.Editions)
                Poser(SectionImpressions, e.Champ, editionsV2.Any(l => (T(l, "LGEDT_CODE_MODELE_DOC") == e.Modele || e.Modele == "CDAS_1_IMP" && T(l, "LGEDT_CODE_MODELE_DOC") == "CDAS_3_IMP") && l["LGEDT_IMPRIMER"] is true) ? "oui" : "");

            Poser(SectionImpressions, Differer, editionsV2.Any(l => l["LGEDT_DIFFERE"] is true) ? "oui" : "");

            // LE GESTE.
            using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
            http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
            var maintenant = DateTime.Now;
            var reponse = await http.PostAsJsonAsync($"/ecrans-generes/{bases.Greffe}/{v.Procedure}/gestes", new GesteEcran(TypeGeste.Enregistrer, [id.ToString(CultureInfo.InvariantCulture)], valeurs), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (!reponse.IsSuccessStatusCode) { sortie.WriteLine($"{titre} : REFUSEE par la V3 ({(int)reponse.StatusCode}, {await reponse.Content.ReadAsStringAsync()})"); return 1; }

            // LA COMPARAISON.
            var ecarts = new List<string>();
            var moi = T((await LireAsync(v3, "SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ("@c", bases.Compte))).Single(), "IdV2");
            string Forme(bool deV2, string colonne, object? valeur)
            {
                if (colonne == "LRPGN_HEURE_FIN" && deV2 && valeur is DateTime h && h >= debut) return Passage;
                if (valeur is DateTime t) return (deV2 ? t >= debut && t <= fin : Math.Abs((t - maintenant).TotalMinutes) < 10) ? Passage : t.ToString("s", CultureInfo.InvariantCulture);
                var texte = valeur switch { null or false => "", true => "1", decimal or double or float => Convert.ToDecimal(valeur, CultureInfo.InvariantCulture).ToString("0.####", CultureInfo.InvariantCulture),
                    _ => Convert.ToString(valeur, CultureInfo.InvariantCulture)!.Trim().ReplaceLineEndings("\n") };
                if (colonne.EndsWith("ID_UTLST", StringComparison.Ordinal)) return texte == (deV2 ? T(x, "DMND_ID_UTLST") : moi) ? SonAgent : texte;
                if (colonne == "DMND_NOM_UTILISATEUR") return deV2 || texte.Contains("/" + bases.Compte, StringComparison.OrdinalIgnoreCase) ? SonPoste : texte;
                if (colonne.StartsWith("ACTDP_INPI_ETAT", StringComparison.Ordinal) && Partie(texte)) return "1";
                return texte == "0" ? "" : texte;
            }
            void Comparer(string table, List<Dictionary<string, object?>> a, List<Dictionary<string, object?>> b, Func<string, bool> ignoree)
            {
                if (a.Count != b.Count) { ecarts.Add($"{table} : {a.Count} ligne(s) en V2, {b.Count} en V3"); return; }
                for (var i = 0; i < a.Count; i++)
                    foreach (var c in a[i].Keys.Where(c => b[i].ContainsKey(c) && !ignoree(c) && !PoseesParLEnvoi.Contains(c)))
                        if (Forme(true, c, a[i][c]) is var p && Forme(false, c, b[i][c]) is var q && p != q) ecarts.Add($"{table}.{c} : V2 « {p} », V3 « {q} »");
            }
            async Task Table(string table, string filtre, object? cle, string ordre, Func<string, bool>? ignoree = null)
                => Comparer(table, await LireAsync(v2, $"SELECT * FROM dbo.{table} WHERE {filtre} ORDER BY {ordre}", ("@k", cle)), await LireAsync(v3, $"SELECT * FROM {Cote(table)} WHERE {filtre} ORDER BY {ordre}", ("@k", cle)), ignoree ?? (_ => false));
            await Table("DEPOT_RCS", "DPTRC_ID_DPTRC = @k", id, "DPTRC_ID_DPTRC");
            await Table("ACTION_RCS", "ACTRC_ID_ACTRC = @k", idAction, "ACTRC_ID_ACTRC");
            if (!v.Comptes) await Table("EVENEMENT_RCS", "EVNRC_ID_ACTRC = @k", idAction, "EVNRC_ID_EVNRC");
            if (exercice is not null)
            {
                await Table("EXERCICE", "EXRCC_ID_EXRCC = @k", exercice["Id"], "EXRCC_ID_EXRCC", c => c == "EXRCC_ID_CHPSL");
                // Les chiffres, une table a part en V2, sont des colonnes de l'exercice en V3 : relus et compares a leur valeur d'avant l'alteration, qui est celle de RIG v2.
                var relu = (await LireAsync(v3, "SELECT * FROM rcs.Exercice WHERE Id = @k", ("@k", exercice["Id"]))).Single();
                foreach (var c in relu.Keys.Where(c => Forme(false, c, relu[c]) != Forme(false, c, exercice[c]))) ecarts.Add($"{TExercice}.{c} : attendu « {exercice[c]} », V3 « {relu[c]} »");
            }
            // « Pas encore d'état » et « rien à envoyer » se valent tant que l'acte n'est pas numerise : un acte ajoute n'a pas d'etat, la numerisation d'apres lui en donne un.
            var aSaisir = ajoutes.Select(p => T(p, "Ordre")).ToHashSet();
            var (actesV2, actesV3) = (await LireAsync(v2, "SELECT * FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = @k ORDER BY ACTDP_NUM_ORDRE, ACTDP_ABREGE_PIECE", ("@k", id)),
                await LireAsync(v3, $"SELECT * FROM {Cote("ACTE_DEPOSE")} WHERE ACTDP_ID_DPTRC = @k ORDER BY ACTDP_NUM_ORDRE, ACTDP_ABREGE_PIECE", ("@k", id)));
            foreach (var a in actesV2.Concat(actesV3).Where(a => aSaisir.Contains(T(a, "ACTDP_NUM_ORDRE")))) foreach (var c in new[] { "ACTDP_INPI_ETAT", "ACTDP_INPI_ETAT_DATA" }) a[c] = null;
            // Une declaration que la case a creee n'a pas de pages : la numerisation les compte.
            foreach (var a in actesV2.Concat(actesV3).Where(a => casesLibres && aSaisir.Contains(T(a, "ACTDP_NUM_ORDRE")) && declarations.Any(d => d.Voulue && d.Piece == T(a, "ACTDP_ABREGE_PIECE")))) a["ACTDP_NBR_PAGES"] = null;
            Comparer("ACTE_DEPOSE", actesV2, actesV3, EcritApres);
            var trace = (await LireAsync(v3, "SELECT TOP (1) * FROM {DEMANDE} WHERE DMND_CODE_PROSS = @p AND DMND_ID_ACTRC = @a ORDER BY DMND_ID_DMND DESC", ("@p", v.Processus), ("@a", idAction))).Single();
            var ancienne = Instant(x["DMND_DATE_VALIDATION"]) < SansFactureDepuis;
            Comparer("trace DEMANDE", [x], [trace], c => c is "DMND_ID_DMND" or "DMND_NUM_DEMANDE" or "DMND_ID_ARRV" or "DMND_ID_AFFRE" || ancienne && c == "DMND_FACTURE");
            var (rapportV2, rapportV3) = (await LireAsync(v2, "SELECT * FROM dbo.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = @k ORDER BY LRPGN_ID_LRPGN", ("@k", idPassage)), await LireAsync(v3, "SELECT * FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = @k ORDER BY LRPGN_ID_LRPGN", ("@k", trace["DMND_ID_DMND"])));
            Comparer("trace LIGNE_RAPP_GENE", [.. rapportV2.Select(SansPoste)], [.. rapportV3.Select(SansPoste)], c => c is "LRPGN_ID_LRPGN" or "LRPGN_ID_DMND" or "LRPGN_DATE_EFFECTIVE");
            Comparer("trace ARRIVEE", await LireAsync(v2, "SELECT * FROM dbo.ARRIVEE WHERE ARRV_ID_ARRV = @k", ("@k", x["DMND_ID_ARRV"])), await LireAsync(v3, "SELECT * FROM v2.ARRIVEE WHERE ARRV_ID_ARRV = @k", ("@k", trace["DMND_ID_ARRV"])),
                c => c is "ARRV_ID_ARRV" or "ARRV_NUM_ARRIVEE" or "ARRV_DATE_ARRIVEE");
            var editionsV3 = await LireAsync(v3, "SELECT * FROM v2.LIGNE_EDITION WHERE LGEDT_ID_DMND = @k ORDER BY LGEDT_NUM_ORDRE, LGEDT_CODE_MODELE_DOC", ("@k", trace["DMND_ID_DMND"]));
            foreach (var (a, b, sens) in new[] { (editionsV2, editionsV3, "manque en V3"), (editionsV3, editionsV2, "en trop en V3") })
                foreach (var e in a.Where(e => b.All(q => T(q, "LGEDT_CODE_MODELE_DOC") != T(e, "LGEDT_CODE_MODELE_DOC")))) ecarts.Add($"trace LIGNE_EDITION : {T(e, "LGEDT_CODE_MODELE_DOC")} {sens}");
            List<Dictionary<string, object?>> Communes(List<Dictionary<string, object?>> a, List<Dictionary<string, object?>> b) => [.. a.Where(e => b.Any(q => T(q, "LGEDT_CODE_MODELE_DOC") == T(e, "LGEDT_CODE_MODELE_DOC")))];
            Comparer("trace LIGNE_EDITION", Communes(editionsV2, editionsV3), Communes(editionsV3, editionsV2), _ => false);
            sortie.WriteLine($"{titre}, {alteres} champs alteres, {ajoutes.Count} acte(s) ajoute(s), {retires.Count} retire(s) : {(ecarts.Count == 0 ? "sans ecart" : ecarts.Count + " ecart(s)")}"
                + (intouches.Count == 0 ? "" : $" [non alteres : {string.Join(", ", intouches.Distinct())}]") + (ancienne ? " [« a facturer » : ancienne version de RIG v2]" : ""));
            foreach (var e in ecarts) sortie.WriteLine("  ECART " + e);
            return ecarts.Count == 0 ? 0 : 4;
        }
        finally
        {
            foreach (var p in await LireAsync(v3, "SELECT Id FROM rcs.ActeDepose WHERE IdDepot = @d", ("@d", id)))
                if (f.Pieces.All(q => !Equals(q["Id"], p["Id"]))) await ExecuterSqlAsync(v3, "DELETE FROM rcs.ActeDepose WHERE Id = @id", ("@id", p["Id"]));
            foreach (var (table, lignes) in photos)
                foreach (var ligne in lignes)
                {
                    var noms = ligne.Keys.Where(c => !c.Equals("Id", StringComparison.OrdinalIgnoreCase)).ToList();
                    await ExecuterSqlAsync(v3, $"""
                        IF EXISTS (SELECT 1 FROM {table} WHERE Id = @id) UPDATE {table} SET {string.Join(", ", noms.Select((c, i) => $"{c} = @p{i}"))} WHERE Id = @id
                        ELSE BEGIN SET IDENTITY_INSERT {table} ON; INSERT INTO {table} (Id, {string.Join(", ", noms)}) VALUES (@id, {string.Join(", ", noms.Select((_, i) => "@p" + i))}); SET IDENTITY_INSERT {table} OFF; END
                        """, [("@id", ligne["Id"]), .. noms.Select((c, i) => ("@p" + i, ligne[c]))]);
                }
            foreach (var p in phases) await ExecuterSqlAsync(v3, "UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT = @p WHERE DMNED_ID_DMNED = @id", ("@p", p["DMNED_PHASE_TRAITEMENT"]), ("@id", p["DMNED_ID_DMNED"]));
        }
    }
}
