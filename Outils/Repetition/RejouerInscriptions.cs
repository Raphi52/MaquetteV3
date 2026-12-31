using System.Globalization;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Outils.Copie;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// LA RADIATION (RAD_INS), LE RENOUVELLEMENT (REN) ET LA CORRECTION (XINS) D'UNE INSCRIPTION, REJOUES DANS LA V3 ET COMPARES A RIG v2 (lot 11 du plan-9ec7f16d, 23/12/2026).
///
/// L'ETAT D'AVANT, dans la base V3 du jeu : une radiation ou un renouvellement se defait exactement (la radiation, sa formalite, son acte ; la mention REN1). Ce que l'agent a corrige de la copie pendant un
/// renouvellement se lit en comparant les deux inscriptions de RIG v2, et repart dans le geste. UNE CORRECTION NE SE DEFAIT PAS : RIG v2 ne garde aucune trace de ce qu'il y avait avant. L'etat d'avant est
/// donc FABRIQUE : chaque liste est abimee (noms, adresses, montants, dates changes ; une mention du jour, une radiation du jour retirees), puis le geste renvoie ce que RIG v2 porte ; l'inscription entiere
/// et la demande doivent redevenir celles de RIG v2.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>L'inscription de chaque demande, celle qu'elle renouvelle, celle qui la renouvelle, et tout ce qu'elles portent (demandes-a-soi).</summary>
    internal static CasCopie[] InscriptionsEntieres(IReadOnlyCollection<int> demandes)
    {
        var directes = $"SELECT DMND_ID_INSCR FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({string.Join(", ", demandes.Order())}) AND DMND_ID_INSCR IS NOT NULL";
        var i = $"{directes} UNION SELECT INEDT_ID_INSCR_INSCRIPTION_PRE FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR IN ({directes}) AND INEDT_ID_INSCR_INSCRIPTION_PRE IS NOT NULL " +
                $"UNION SELECT INEDT_ID_INSCR FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR_INSCRIPTION_PRE IN ({directes})";
        var debiteurs = $"SELECT DBEND_ID_RPRTR FROM dbo.DEBITEUR_END WHERE DBEND_ID_INSCR IN ({i}) AND DBEND_ID_RPRTR IS NOT NULL";
        (string Table, string Filtre)[] tables =
        [
            ("INSCRIPTION", $"INEDT_ID_INSCR IN ({i})"), ("CREANCE_END", $"CNEND_ID_CNEND IN (SELECT INEDT_ID_CNEND FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR IN ({i}))"),
            .. new[]
            {
                ("CREANCIER", "CREND"), ("DEBITEUR_END", "DBEND"), ("ACTE_ENDETTEMENT", "ACEND"), ("BIEN_CONCERNE", "BNCNC"), ("MENTION_MARGINALE", "MNMRG"), ("RADIATION_TOTALE", "RDTTL"),
                ("WARRANT", "WARRAN"), ("ZONE_NOTE", "ZNNT"), ("ACTEUR_INSCRIPTION", "ACTINS"),
            }.Select(t => (t.Item1, $"{t.Item2}_ID_INSCR IN ({i})")),
            ("PARTS_NANTIES", $"PRTNA_ID_BNCNC IN (SELECT BNCNC_ID_BNCNC FROM dbo.BIEN_CONCERNE WHERE BNCNC_ID_INSCR IN ({i}))"),
            ("FORMALITE_ENDETTEMENT", $"FMEDT_ID_INSCR IN ({i}) OR FMEDT_ID_RDTTL IN (SELECT RDTTL_ID_RDTTL FROM dbo.RADIATION_TOTALE WHERE RDTTL_ID_INSCR IN ({i})) " +
                                      $"OR FMEDT_ID_MNMRG IN (SELECT MNMRG_ID_MNMRG FROM dbo.MENTION_MARGINALE WHERE MNMRG_ID_INSCR IN ({i}))"),
            ("DOSSIER_RCS", $"DSSRC_ID_RPRTR IN ({debiteurs})"), ("INSCRIPTION_PARAMETRE", "1 = 1"),
            // Les codes que le geste controle, en entier : la copie de dev les coupe a 200 lignes.
            ("COMPATIBILITE_TYPEINS_ACTEEND", "1 = 1"), ("CODE_ACTE_END", "1 = 1"),
            ("LIGNE_RAPP_GENE", $"LRPGN_ID_DMND IN ({string.Join(", ", demandes.Order())})"),
            ("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN (SELECT CREND_ID_ADRBS FROM dbo.CREANCIER WHERE CREND_ID_INSCR IN ({i}) UNION SELECT DBEND_ID_ADRBS FROM dbo.DEBITEUR_END WHERE DBEND_ID_INSCR IN ({i}) " +
                             $"UNION SELECT DMCEL_ID_ADRBS FROM dbo.DOMICILE_ELU JOIN dbo.CREANCIER ON CREND_ID_DMCEL = DMCEL_ID_DMCEL WHERE CREND_ID_INSCR IN ({i}) UNION SELECT BNCNC_ID_ADRBS FROM dbo.BIEN_CONCERNE WHERE BNCNC_ID_INSCR IN ({i}))"),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({string.Join(", ", demandes.Order())})"),
        ];
        return [.. tables.Select(t => new CasCopie($"inscriptions a rejouer : {t.Table}", t.Table, t.Filtre, 100_000))];
    }

    private static (string Nom, string V2, string V3, string Ordre)[] TablesInscription =>
    [
        .. TablesDemande.Where(t => !t.Nom.StartsWith("EDI_IM", StringComparison.Ordinal) && t.Nom is not ("FACTURE" or "ARTICLE_UTILISE" or "DEMANDE_EDITION" or "DOSSIER_DEMANDE")),
        // L'inscription de la demande (« E ») est la colonne DMND_ID_INSCR, deja comparee : le modele neuf la range avec les autres objets.
        ("DOSSIER_DEMANDE", "SELECT * FROM dbo.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = @d ORDER BY DSSDM_ID_DSSDM", $"SELECT * FROM {Cote("DOSSIER_DEMANDE")} WHERE DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR <> 'E' ORDER BY DSSDM_ID_DSSDM", ""),
        // La reedition d'une facture (source FACTURE) vient d'un autre geste ; « GenDoc » est un essai de l'editeur dans RIG_DEV.
        Pareil("DEMANDE_EDITION", "DMNED_ID_DMND = @d AND ISNULL(DMNED_OBSERVATION, '') NOT LIKE 'GenDoc%' AND ISNULL(DMNED_CODE_ENTITE_SOURCE, '') <> 'FACTURE'", "DMNED_LIBELLE_DOCUMENT, DMNED_ID_DMNED"),
        Pareil("ACTE_ENDETTEMENT", "ACEND_ID_INSCR = @i", "ACEND_ID_ACEND"), Pareil("MENTION_MARGINALE", "MNMRG_ID_INSCR = @i", "MNMRG_DATE, MNMRG_TYPE_MMA, MNMRG_ID_MNMRG"),
        Pareil("RADIATION_TOTALE", "RDTTL_ID_INSCR = @i", "RDTTL_ID_RDTTL"),
        ("PARTS_NANTIES", "SELECT p.* FROM dbo.PARTS_NANTIES AS p JOIN dbo.BIEN_CONCERNE ON BNCNC_ID_BNCNC = PRTNA_ID_BNCNC WHERE BNCNC_ID_INSCR = @i ORDER BY PRTNA_ID_PRTNA", $"SELECT PARTS_NANTIES.* FROM {Cote("PARTS_NANTIES")} JOIN {Cote("BIEN_CONCERNE")} ON BNCNC_ID_BNCNC = PRTNA_ID_BNCNC WHERE BNCNC_ID_INSCR = @i ORDER BY PRTNA_ID_PRTNA", ""),
        ("DOMICILE_ELU", "SELECT DMCEL_TEXTE, DMCEL_ID_ADRBS FROM dbo.DOMICILE_ELU JOIN dbo.CREANCIER ON CREND_ID_DMCEL = DMCEL_ID_DMCEL WHERE CREND_ID_INSCR = @i ORDER BY CREND_NUM_ORDRE", $"SELECT DMCEL_TEXTE, DMCEL_ID_ADRBS FROM {Cote("DOMICILE_ELU")} JOIN {Cote("CREANCIER")} ON CREND_ID_DMCEL = DMCEL_ID_DMCEL WHERE CREND_ID_INSCR = @i ORDER BY CREND_NUM_ORDRE", ""),
        ("FORMALITE_LIEE", Tableaux.Replace(FormalitesLiees, m => "dbo." + m.Groups[1].Value), Tableaux.Replace(FormalitesLiees, m => Cote(m.Groups[1].Value)), ""),
    ];

    /// <summary>La formalite de la demande, celles des mentions et de la radiation.</summary>
    private const string FormalitesLiees = """
        SELECT FORMALITE_ENDETTEMENT.*, IIF(EXISTS (SELECT 1 FROM {DEMANDE} WHERE DMND_ID_DMND = @d AND DMND_ID_FMEDT = FMEDT_ID_FMEDT), 1, 0) AS DE_LA_DEMANDE FROM {FORMALITE_ENDETTEMENT}
        WHERE FMEDT_ID_RDTTL IN (SELECT RDTTL_ID_RDTTL FROM {RADIATION_TOTALE} WHERE RDTTL_ID_INSCR = @i) OR FMEDT_ID_MNMRG IN (SELECT MNMRG_ID_MNMRG FROM {MENTION_MARGINALE} WHERE MNMRG_ID_INSCR = @i)
        ORDER BY FMEDT_ID_FMEDT
        """;

    /// <summary>Rejoue ces demandes ; rend 0 sans ecart, 4 avec, 1 si la V3 en refuse une, 2 jeu inutilisable.</summary>
    internal static async Task<int> InscriptionsAsync(IReadOnlyCollection<int> demandes, string adresse, string fichier, TextWriter sortie)
    {
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        var copie = new SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs()) { InitialCatalog = jeu.GetProperty("copie").GetString()!, MultipleActiveResultSets = true };
        if (await OuvrirJeuAsync(fichier, sortie, copie.ConnectionString) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
        // Les adresses et les entreprises que demandes-a-soi vient d'ajouter a la copie vivent au modele neuf (rcs.*) : elles y entrent, sans toucher aux autres.
        await PreparationDonneesDev.ImporterAsync(copie.ConnectionString, v3.ConnectionString.Contains("Password", StringComparison.OrdinalIgnoreCase) ? v3.ConnectionString
            : new SqlConnectionStringBuilder(copie.ConnectionString) { InitialCatalog = v3.Database }.ConnectionString, _ => { }, CancellationToken.None);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var parColonne = new Dictionary<string, int>(StringComparer.Ordinal);
        var bilan = new SortedDictionary<string, (int Rejouees, int Identiques, int Refusees)>(StringComparer.Ordinal);
        var reclamees = 0;
        // Chaque demande se rejoue a sa date de travail : celle du greffe revient a la fin, un autre rejeu sur le meme jeu la lit.
        var dateDuGreffe = (await LireAsync(v3, "SELECT DateTravail, DateFraicheur FROM ref.DateTravail WHERE Code = 'WINS'")).Single();
        await using var remise = new ALaFin(() => ExecuterSqlAsync(v3, "UPDATE ref.DateTravail SET DateTravail = @t, DateFraicheur = @f WHERE Code = 'WINS';", ("@t", dateDuGreffe["DateTravail"]), ("@f", dateDuGreffe["DateFraicheur"])));
        foreach (var id in demandes)
        {
            var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d", ("@d", id))).SingleOrDefault();
            if (d is null || d["DMND_ID_INSCR"] is not int inscription || T(d, "DMND_CODE_PROSS") is not ("RAD_INS" or "REN" or "XINS" or "CINS")) { sortie.WriteLine($"  NON REJOUEE {id} : pas une demande d'inscription du jeu."); continue; }
            var code = T(d, "DMND_CODE_PROSS");
            var jour = ((DateTime)d["DMND_DATE_VALIDATION"]!).Date;
            var titre = $"{code} {T(d, "DMND_NUM_DEMANDE")}";
            if (Convert.ToInt32((await LireAsync(v2, "SELECT COUNT(*) AS N FROM dbo.CREANCIER WHERE CREND_ID_INSCR = @i", ("@i", inscription))).Single()["N"], CultureInfo.InvariantCulture) == 0)
            {
                sortie.WriteLine($"  NON REJOUEE {titre} : son inscription n'a plus ni créancier, ni débiteur, ni bien dans RIG_DEV (vidée depuis) : rien a comparer.");
                continue;
            }
            var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
            var ancienne = inscription;
            DateTime travail;
            if (code == "RAD_INS") travail = await AvantRadiationAsync(v2, v3, inscription, valeurs);
            else if (code == "REN") (ancienne, travail) = await AvantRenouvellementAsync(v2, v3, inscription, valeurs);
            else if (code == "CINS") { await SaisieInscriptionAsync(v2, v3, inscription, valeurs); travail = jour; }
            else travail = await AvantCorrectionAsync(v2, v3, inscription, jour, valeurs);
            // La demande de RIG v2 est deja dans le jeu : elle ne doit pas passer pour une demande en cours.
            await ExecuterSqlAsync(v3, "UPDATE rcs.Demande SET EstEnCours = 0 WHERE Id IN (SELECT IdDemande FROM rcs.DemandeObjet WHERE IdSurete IN (@i, @o)); UPDATE ref.DateTravail SET DateTravail = @t, DateFraicheur = @t WHERE Code = 'WINS';", ("@i", inscription), ("@o", ancienne), ("@t", travail));
            // Une fille de saisie en masse : RIG v2 facture sa mere (PROC_CINSM), l'ecran la joue comme une ligne d'un lot encore ouvert.
            var fille = code == "CINS" && d["DMND_ID_DMND_MERE"] is not null;
            if (code != "XINS" && !fille) await FactureAsync(v2, v3, d, code, valeurs);
            // La saisie facture l'envoi des documents a la demande de l'agent, la radiation et le renouvellement d'office.
            if (code == "CINS" && !fille && !valeurs.Remove("Facturation › Sans frais postaux")) valeurs["Facturation › Facturer les frais postaux"] = "true";
            // Des articles tapes remplacent tout le calcul de l'ecran (l'envoi, le commentaire) : la saisie calcule d'abord les siens, l'outil ne les tape que si elle ne trouve pas l'article du type.
            var articlesTapes = code == "CINS" && valeurs.Remove("Facturation › Articles", out var tapes) ? tapes : null;
            if ((await LireAsync(v2, "SELECT TOP (1) DMNED_REFERENCE_DESTINATAIRE AS R FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_REFERENCE_DESTINATAIRE <> ''", ("@d", id))).SingleOrDefault() is { } references)
                valeurs["Facturation › Références client"] = T(references, "R");
            async Task<ResultatGeste> Jouer(string ligne, Dictionary<string, string> v)
            {
                if (fille)
                {
                    var lot = await http.PostAsJsonAsync(RoutesEcransGeneres.LotsPour(bases.Greffe, "PROC_CINS"), new LotGestes(TypeGeste.Creer, v, [new("1", [], new Dictionary<string, string>())]) { Identifiant = $"rejeu-{id}", Fin = false }, json);
                    return lot.IsSuccessStatusCode ? (await lot.Content.ReadFromJsonAsync<ResultatLot>(json))!.Lignes[0].Resultat : new ResultatGeste(false, $"{(int)lot.StatusCode} {await lot.Content.ReadAsStringAsync()}");
                }
                if (code == "CINS")
                {
                    var c = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(bases.Greffe, "PROC_CINS"), new GesteEcran(TypeGeste.Creer, [], v), json);
                    return c.StatusCode is System.Net.HttpStatusCode.OK or System.Net.HttpStatusCode.UnprocessableEntity ? (await c.Content.ReadFromJsonAsync<ResultatGeste>(json))! : new ResultatGeste(false, $"{(int)c.StatusCode}");
                }
                var r = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(bases.Greffe, code == "RAD_INS" ? "PROC_RADINS" : "PROC_" + code), new GesteEcran(TypeGeste.Enregistrer, [ligne], v), json);
                return r.StatusCode is System.Net.HttpStatusCode.OK or System.Net.HttpStatusCode.UnprocessableEntity ? (await r.Content.ReadFromJsonAsync<ResultatGeste>(json))! : new ResultatGeste(false, $"{(int)r.StatusCode}");
            }
            var ligne = "I" + ancienne;
            ResultatGeste? issue = null;
            var reclameesAvant = reclamees;
            // Une demande reclamee avant d'etre validee : la reclamation d'abord, avec son motif, puis la validation par la ligne de la demande, avec la date de reception.
            foreach (var m in await LireAsync(v2, """
                         SELECT TOP (1) m.MTFEV_CODE_MOTIF, m.MTFEV_TEXTE_MOTIF, t.EVATDT_DATE_RECEPTION FROM dbo.EVENEMENT_ATTENDU AS e JOIN dbo.MOTIF_EVENEMENT AS m ON m.MTFEV_ID_EVNAT = e.EVNAT_ID_EVNAT
                         LEFT JOIN dbo.EVENEMENT_ATTENDU_DETAIL AS t ON t.EVATDT_ID_EVNAT = e.EVNAT_ID_EVNAT WHERE e.EVNAT_ID_DMND = @d AND e.EVNAT_TYPE_EVENEMENT = 'EIMQPIE' ORDER BY m.MTFEV_ID_MTFEV, t.EVATDT_DATE_RECEPTION DESC
                         """, ("@d", id)))
            {
                var reclamationReferencee = (await LireAsync(v2, "SELECT TOP (1) 1 AS X FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_MAQUETTE = 'LOT2_RECLAM_INS' AND DMNED_REFERENCE_DESTINATAIRE <> ''", ("@d", id))).Count > 0;
                var clients = valeurs.Where(v => v.Key.StartsWith("Facturation › Client", StringComparison.Ordinal) || v.Key == "Facturation › Références client" && reclamationReferencee);
                issue = await Jouer(ligne, new(clients) { ["Décision › Décision"] = "Réclamer", ["Décision › Code du motif"] = T(m, "MTFEV_CODE_MOTIF"), ["Décision › Motif"] = T(m, "MTFEV_TEXTE_MOTIF") });
                if (!issue.Fait) break;
                ligne = "D" + issue.Ids![0];
                valeurs["Décision › Date de réception"] = Iso(m["EVATDT_DATE_RECEPTION"] ?? jour);
                reclamees++;
            }
            if (issue is not { Fait: false }) issue = await Jouer(ligne, valeurs);
            // Une zone que l'ecran ne montre pas pour ce type (la date d'expiration, que RIG v2 calcule) : l'agent ne la tape pas, l'outil non plus.
            for (var essai = 0; essai < 3 && code == "CINS" && issue is { Fait: false, Erreurs: { } masques } && masques.Where(e => e.Message.Contains("avec les choix faits : videz", StringComparison.Ordinal)).Select(e => e.Champ).ToArray() is { Length: > 0 } caches; essai++)
            {
                // Pour ces types la zone s'appelle « Date d'exigibilité » : RIG v2 relie les deux a la meme colonne (OPE_CREANCE_ENDETTEMENT.cs:90-91).
                foreach (var cache in caches)
                    if (valeurs.Remove(cache, out var tapee) && cache.EndsWith("Date d'expiration", StringComparison.Ordinal)) valeurs[cache.Replace("Date d'expiration", "Date d'exigibilité", StringComparison.Ordinal)] = tapee;
                sortie.WriteLine($"  NON TAPE {titre} : {string.Join(", ", caches)} (zone masquee pour ce type)");
                issue = await Jouer(ligne, valeurs);
            }
            if (articlesTapes is not null && issue is { Fait: false, Erreurs: { } sansArticle } && sansArticle.Any(e => e.Champ == "Facturation › Articles"))
            {
                valeurs["Facturation › Articles"] = articlesTapes + (valeurs.ContainsKey("Facturation › Facturer les frais postaux") ? "\n802 · commentaire : Envoi des documents" : "");
                sortie.WriteLine($"  ARTICLES TAPES {titre} : {articlesTapes.Replace('\n', ' ')}");
                issue = await Jouer(ligne, valeurs);
            }
            var b = bilan.GetValueOrDefault(code);
            if (issue is not { Fait: true })
            {
                bilan[code] = (b.Rejouees + 1, b.Identiques, b.Refusees + 1);
                sortie.WriteLine($"  REFUS {titre} : {issue?.Message ?? ""} {string.Join(" / ", (issue?.Erreurs ?? []).Select(e => $"{e.Champ} = {e.Message}"))}");
                continue;
            }
            var neuve = (int)(await LireAsync(v3, "SELECT MAX(DMND_ID_DMND) AS D FROM {DEMANDE} WHERE DMND_CODE_PROSS = @c", ("@c", code))).Single()["D"]!;
            // Une demande reclamee avant d'etre validee : son arrivee et sa creation datent de la reclamation, que ce rejeu ne refait pas.
            string[] sauf = ((DateTime)d["DMND_DATE_CREATION"]!).Date == jour ? [] : ["DMND_DATE_CREATION", "ARRV_DATEHEURE", "AFFRE_DATE_CREATION", "AFFRE_LIBELLE", "LRPGN_DATE_EFFECTIVE", "LRPGN_HEURE_DEBUT_SAISIE", "LRPGN_HEURE_FIN", "EVNAT_DATE_TRANSMIS", "DMNED_DATE_CREATION", "EVNAT_DATE_CREATION", "EVNAT_DATE_PREVUE"];
            var client = (await LireAsync(v2, "SELECT CLIEN_NOM AS N, CLIEN_EMAIL AS M FROM dbo.CLIENT WHERE CLIEN_ID_CLIEN = ISNULL(@x, (SELECT TOP (1) FACTU_ID_CLIEN FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE = @n))", ("@x", d["DMND_ID_CLIENT_EXPEDITION"]), ("@n", d["DMND_NUM_DEMANDE"]))).SingleOrDefault();
            // L'agent avait ouvert cette demande dans une affaire de la veille : la V3 en ouvre une par demande.
            if ((await LireAsync(v2, "SELECT AFFRE_DATE_CREATION AS C FROM dbo.AFFAIRE WHERE AFFRE_ID_AFFRE = @a", ("@a", d["DMND_ID_AFFRE"]))).SingleOrDefault()?["C"] is DateTime affaire
                && affaire.Date != ((DateTime)d["DMND_DATE_CREATION"]!).Date) { sauf = [.. sauf, "AFFRE_DATE_CREATION", "AFFRE_LIBELLE"]; _excuses["affaire ouverte la veille par l'agent"] = _excuses.GetValueOrDefault("affaire ouverte la veille par l'agent") + 1; }
            // Une autre demande a repris l'inscription apres celle-ci : sa date de mise a jour, et la formalite que cette reprise a ajoutee, sont les siennes.
            if ((await LireAsync(v2, "SELECT INEDT_DATE_MAJ AS M FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR = @i", ("@i", inscription))).Single()["M"] is DateTime maj && maj.Date > jour)
            { sauf = [.. sauf, "INEDT_DATE_MAJ", "FMEDT_DATE_FORMALITE"]; _excuses["inscription reprise depuis par une autre demande"] = _excuses.GetValueOrDefault("inscription reprise depuis par une autre demande") + 1; }
            var reeditee = (await LireAsync(v2, "SELECT TOP (1) 1 AS X FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'FACTURE'", ("@d", id))).Count > 0;
            if (reclamees > reclameesAvant) sauf = [.. sauf, "EVNAT_DATE_TRANSMIS"];
            var ecarts = await ComparerDemandeAsync(v2, v3, id, neuve, travail, travail, titre, sortie, parColonne, TablesInscription, jour,
                (colonne, a, b, x, y) => Task.FromResult(Excusee(colonne, a, x, y, client is null ? null : T(client, "N"), client is null ? null : T(client, "M"), reeditee)), sauf);
            if (code != "XINS" && !fille) ecarts += await ComparerFactureAsync(v2, v3, d, neuve, titre, sortie, parColonne);
            if (code == "REN") ecarts += await ComparerAncienneAsync(v2, v3, ancienne, titre, travail, sortie, parColonne);
            bilan[code] = (b.Rejouees + 1, b.Identiques + (ecarts == 0 ? 1 : 0), b.Refusees);
            sortie.WriteLine($"  {(ecarts == 0 ? "IDENTIQUE" : $"{ecarts} ECART(S)")} {titre} -> {issue.Message}");
        }
        foreach (var (code, (rejouees, identiques, refusees)) in bilan) sortie.WriteLine($"{code} : {identiques} identiques sur {rejouees} rejouees, {refusees} refusee(s)");
        sortie.WriteLine($"  reclamees d'abord : {reclamees}");
        foreach (var (cause, n) in _excuses) sortie.WriteLine($"  excuse {n,4} : {cause}");
        sortie.WriteLine($"  lignes comparees : {string.Join(", ", _comparees.Where(c => c.Value > 0).Select(c => $"{c.Key} {c.Value}"))}");
        foreach (var (colonne, n) in parColonne.OrderByDescending(p => p.Value)) sortie.WriteLine($"  {n,5} {colonne}");
        return bilan.Values.Any(b => b.Refusees > 0) ? 1 : parColonne.Count > 0 ? 4 : 0;
    }

    /// <summary>Ce qui se remet en place a la sortie, meme sur une erreur.</summary>
    private sealed class ALaFin(Func<Task> remettre) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await remettre();
    }

    /// <summary>La radiation defaite : sa formalite, son acte, elle-meme. Rend sa date, la date de travail de ce jour-la.</summary>
    private static async Task<DateTime> AvantRadiationAsync(SqlConnection v2, SqlConnection v3, int inscription, Dictionary<string, string> s)
    {
        var radiation = (await LireAsync(v2, "SELECT * FROM dbo.RADIATION_TOTALE WHERE RDTTL_ID_INSCR = @i", ("@i", inscription))).Single();
        var acte = (await LireAsync(v2, "SELECT * FROM dbo.ACTE_ENDETTEMENT WHERE ACEND_ID_RDTTL = @r", ("@r", radiation["RDTTL_ID_RDTTL"]))).Single();
        await DefaireRadiationAsync(v3, inscription);
        s["Décision › Décision"] = "Radier";
        foreach (var (champ, colonne) in new[] { ("Code de l'acte", "CODE_ACTE_END"), ("Auteur de l'acte", "AUTEUR"), ("Localisation de l'auteur", "LOCALISATION_AUTEUR"), ("Lieu d'enregistrement", "LIEU_ENREGISTREMENT") })
            s["Radiation › " + champ] = T(acte, "ACEND_" + colonne);
        (s["Radiation › Date de l'acte"], s["Radiation › Date d'enregistrement"]) = (Iso(acte["ACEND_DATE_ACTE"]), Iso(acte["ACEND_DATE_ENREGISTREMENT"]));
        // Le texte n'est pas envoye : la V3 doit le composer comme le bouton « Générer texte » de RIG v2.
        return ((DateTime)radiation["RDTTL_DATE_RADIATION"]!).Date;
    }

    private static Task DefaireRadiationAsync(SqlConnection v3, int inscription) => ExecuterSqlAsync(v3, """
        DELETE FROM rcs.ActeSurete WHERE IdFormalite IN (SELECT Id FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Radiation');
        DELETE FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Radiation';
        """, ("@i", inscription));

    /// <summary>Le renouvellement defait sur l'ancienne, et ce que l'agent avait corrige de la copie. Rend l'ancienne et la date de travail.</summary>
    private static async Task<(int Ancienne, DateTime Travail)> AvantRenouvellementAsync(SqlConnection v2, SqlConnection v3, int neuve, Dictionary<string, string> s)
    {
        var i = (await LireAsync(v2, "SELECT * FROM dbo.INSCRIPTION WHERE INEDT_ID_INSCR = @i", ("@i", neuve))).Single();
        var ancienne = (int)i["INEDT_ID_INSCR_INSCRIPTION_PRE"]!;
        await DefaireRadiationAsync(v3, ancienne);
        await ExecuterSqlAsync(v3, """
            DELETE FROM rcs.FormaliteSurete WHERE IdSurete = @o AND TypeMention = 'REN1';
            UPDATE rcs.Surete SET EstRenouvelable = 1 WHERE Id = @o;
            UPDATE rcs.Surete SET IdSuretePrecedente = NULL WHERE IdSuretePrecedente = @o;
            """, ("@o", ancienne));
        s["Décision › Décision"] = "Renouveler";
        foreach (var liste in EcrivainRenouvellementInscription.Listes)
        {
            var avant = await ContenuInscriptionV2.LireAsync(v3, null, liste, ancienne, CancellationToken.None);
            var apres = await ContenuInscriptionV2.LireAsync(v3, null, liste, neuve, CancellationToken.None);
            // La derniere mention REN2 de la nouvelle vient du renouvellement lui-meme ; un commentaire non publiable de l'ancienne ne passe pas.
            if (liste == ContenuInscriptionV2.Mentions && apres.Count > 0) apres.Remove(apres.Last(m => m.Cellules["Type de mention"] == "REN2"));
            if (liste == ContenuInscriptionV2.Commentaires) avant = [.. avant.Where(c => c.Cellules["Publiable"] == "oui")];
            if (liste.Simple)
            {
                foreach (var c in liste.Colonnes.Where(c => apres.Count > 0 && (avant.Count == 0 || avant[0].Cellules[c.Titre] != apres[0].Cellules[c.Titre]))) s[$"{liste.Section} › {c.Titre}"] = apres[0].Cellules[c.Titre];
                continue;
            }
            bool Egales(ContenuInscriptionV2.Rangee x, ContenuInscriptionV2.Rangee y) => x.Cellules.All(c => y.Cellules[c.Key] == c.Value);
            if (avant.Count == apres.Count && avant.Zip(apres).All(p => Egales(p.First, p.Second))) continue;
            s[$"{liste.Section} › {liste.Champ}"] = Lignes([.. apres.Select((a, n) => (n < avant.Count ? avant[n].Id : (int?)null, a.Cellules))]);
        }
        return (ancienne, ((DateTime)i["INEDT_DATE_INSCRIPTION"]!).Date);
    }

    private static string Lignes(IEnumerable<(int? Id, Dictionary<string, string> Cellules)> lignes) => JsonSerializer.Serialize(lignes.Select(l =>
    {
        var o = l.Cellules.Where(c => c.Value.Length > 0).ToDictionary(c => c.Key, c => c.Value);
        if (l.Id is { } id) o["id"] = id.ToString(CultureInfo.InvariantCulture);
        return o;
    }), new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    /// <summary>L'inscription abimee, et la correction qui la remet comme RIG v2 la porte.</summary>
    private static async Task<DateTime> AvantCorrectionAsync(SqlConnection v2, SqlConnection v3, int inscription, DateTime jour, Dictionary<string, string> s)
    {
        // La mention REN1 qu'un renouvellement rejoue avant cette correction vient de poser sur la meme inscription : ce n'est pas l'etat de RIG v2.
        var registres = JsonSerializer.Serialize((await LireAsync(v2, "SELECT MNMRG_NUM_REGISTRE AS R FROM dbo.MENTION_MARGINALE WHERE MNMRG_ID_INSCR = @i", ("@i", inscription))).Select(m => T(m, "R")));
        await ExecuterSqlAsync(v3, """
            DELETE FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Mention' AND ISNULL(NumeroRegistre, '') NOT IN (SELECT value FROM OPENJSON(@r));
            """, ("@i", inscription), ("@r", registres));
        // ... et celle de RIG v2, que ce rejeu avait defaite, revient avec son numero.
        foreach (var m in await LireAsync(v2, "SELECT m.*, f.FMEDT_DATE_FORMALITE FROM dbo.MENTION_MARGINALE AS m LEFT JOIN dbo.FORMALITE_ENDETTEMENT AS f ON f.FMEDT_ID_MNMRG = m.MNMRG_ID_MNMRG WHERE MNMRG_ID_INSCR = @i ORDER BY MNMRG_ID_MNMRG", ("@i", inscription)))
            await ExecuterSqlAsync(v3, """
                IF NOT EXISTS (SELECT 1 FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Mention' AND NumeroRegistre = @r)
                    INSERT INTO rcs.FormaliteSurete (IdSurete, Nature, Ordre, DateFormalite, DateEffet, TypeMention, Texte, NumeroRegistre, EstEditee)
                    SELECT @i, N'Mention', ISNULL(MAX(Ordre), 0) + 1, @f, @d, @t, @x, @r, @e FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Mention'
                """, ("@i", inscription), ("@r", m["MNMRG_NUM_REGISTRE"]), ("@f", m["FMEDT_DATE_FORMALITE"]), ("@d", m["MNMRG_DATE"]), ("@t", m["MNMRG_TYPE_MMA"]), ("@x", m["MNMRG_TEXTE_MENTION"]), ("@e", m["MNMRG_ETAT_EDIT_C"]));
        var bonnes = new List<(ContenuInscriptionV2.Liste Liste, List<ContenuInscriptionV2.Rangee> Lignes)>();
        foreach (var liste in ContenuInscriptionV2.Toutes) bonnes.Add((liste, await ContenuInscriptionV2.LireAsync(v3, null, liste, inscription, CancellationToken.None)));
        var radiation = (await LireAsync(v3, "SELECT DateEffet, Texte FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Radiation'", ("@i", inscription))).SingleOrDefault();
        await ExecuterSqlAsync(v3, """
            UPDATE rcs.Surete SET DateInscription = DATEADD(day, -3, DateInscription), DatePeremption = DATEADD(day, -3, DatePeremption), DateEffet = NULL, EstRenouvelable = 1 - EstRenouvelable WHERE Id = @i;
            UPDATE rcs.Surete SET MontantTotal = ISNULL(MontantTotal, 0) + 1000, Monnaie = 'USD', DateExpiration = '19990101' WHERE Id = @i AND EstLiquide IS NOT NULL;
            UPDATE i SET Denomination = IIF(p.Qualite = N'Debiteur', N'DEBITEUR ABIME', N'CREANCIER ABIME'), SirenDeclare = NULL, FormeJuridique = IIF(p.Qualite = N'Debiteur', FormeJuridique, NULL)
                FROM rcs.Identite AS i JOIN rcs.PartieSurete AS p ON p.IdIdentite = i.Id WHERE p.IdSurete = @i AND p.Qualite IN (N'Debiteur', N'Creancier') AND NOT EXISTS (SELECT 1 FROM rcs.Dossier AS d WHERE d.IdIdentite = i.Id);
            UPDATE rcs.PartieSurete SET Designation = NULL, CodeGreffe = IIF(Qualite = N'Debiteur', CodeGreffe, NULL) WHERE IdSurete = @i AND Qualite IN (N'Debiteur', N'Creancier');
            UPDATE rcs.BienGreve SET Description = 'BIEN ABIME', Valeur = 1 WHERE IdSurete = @i;
            UPDATE rcs.ActeSurete SET DateActe = '19990101', Auteur = 'AUTEUR ABIME' WHERE IdSurete = @i;
            UPDATE rcs.FormaliteSurete SET Texte = 'MENTION ABIMEE' WHERE IdSurete = @i AND Nature = N'Mention';
            """, ("@i", inscription));
        foreach (var (liste, lignes) in bonnes)
        {
            if (liste.Simple) { foreach (var c in liste.Colonnes.Where(_ => lignes.Count > 0)) s[$"{liste.Section} › {c.Titre}"] = lignes[0].Cellules[c.Titre]; continue; }
            if (lignes.Count > 0) s[$"{liste.Section} › {liste.Champ}"] = Lignes(lignes.Select(l => ((int?)l.Id, l.Cellules)));
        }
        if (radiation is null) return jour;
        await ExecuterSqlAsync(v3, "UPDATE rcs.FormaliteSurete SET Texte = 'RADIATION ABIMEE', DateEffet = '19990101' WHERE IdSurete = @i AND Nature = N'Radiation'", ("@i", inscription));
        (s["Radiation › Date de la radiation"], s["Radiation › Texte de la radiation"]) = (Iso(radiation["DateEffet"]), T(radiation, "Texte"));
        return jour;
    }

    /// <summary>Le choix de l'agent a l'etape Facturation : le client s'il n'est pas celui que l'ecran propose, l'envoi des documents, ou aucune facture.</summary>
    private static async Task FactureAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, string code, Dictionary<string, string> s)
    {
        var articles = await LireAsync(v2, "SELECT ARTUT_CODE_ARTICLE AS C, ARTUT_COMMENTAIRE AS T, ARTUT_ID_TITRE_LIE AS L FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT", ("@n", d["DMND_NUM_DEMANDE"]));
        if (articles.Count == 0) { s["Facturation › Ne pas facturer"] = "oui"; return; }
        var courrier = code == "REN" ? T(articles[0], "C").EndsWith('C') : articles.Any(a => T(a, "C") is "801" or "802");
        if (!courrier) s["Facturation › Sans frais postaux"] = "oui";
        // Une base V3 sans les parametres de COMMUN_RIG (la copie de dev n'a pas cette base, REC-016) ne sait pas calculer l'article : l'agent le saisit, celui que RIG v2 a facture.
        if (Convert.ToInt32((await LireAsync(v3, "SELECT COUNT(*) AS N FROM commun.RIG_PARAMETRE WHERE PARAM_TYPE = 'INSCRIPTION_CODE_ARTICLE'")).Single()["N"], CultureInfo.InvariantCulture) == 0)
            s["Facturation › Articles"] = string.Join('\n', articles.Where(a => a["L"] is null && T(a, "C") is not ("801" or "802")).Select(a => T(a, "C")));
        // RIG v2 refuse un client en sommeil : il etait donc actif ce jour-la.
        await ExecuterSqlAsync(v3, "UPDATE fac.Client SET Statut = 'A' WHERE Statut <> 'A' AND Id IN (SELECT IdClient FROM fac.Facture WHERE NumeroDemande = @n)", ("@n", d["DMND_NUM_DEMANDE"]));
        var client = (await LireAsync(v3, "SELECT c.Abrege, c.Type, c.Statut FROM fac.ClientNomme AS c WHERE c.Id = (SELECT TOP (1) fac.Facture.IdClient FROM fac.Facture WHERE fac.Facture.NumeroDemande = @n)", ("@n", d["DMND_NUM_DEMANDE"]))).SingleOrDefault();
        if (client is not null && T(client, "Abrege") is { Length: > 0 } abrege && abrege[0] != '@') s["Facturation › Client à facturer"] = abrege;
        if (d["DMND_ID_CLIENT_EXPEDITION"] is int expedition && (await LireAsync(v3, "SELECT Abrege FROM fac.ClientNomme WHERE Id = @c", ("@c", expedition))).SingleOrDefault() is { } autre)
            s["Facturation › Client d'expédition"] = T(autre, "Abrege");
    }

    /// <summary>L'inscription renouvelee : son etat, sa mention REN1, sa radiation et sa formalite, comparees a RIG v2.</summary>
    private static async Task<int> ComparerAncienneAsync(SqlConnection v2, SqlConnection v3, int ancienne, string titre, DateTime travail, TextWriter sortie, Dictionary<string, int> parColonne)
    {
        var ecarts = 0;
        foreach (var t in TablesInscription.Where(t => t.Nom is "INSCRIPTION" or "MENTION_MARGINALE" or "RADIATION_TOTALE" or "FORMALITE_LIEE"))
        {
            var (avant, apres) = (await LireAsync(v2, t.V2, ("@i", ancienne), ("@d", 0)), await LireAsync(v3, t.V3, ("@i", ancienne), ("@d", 0)));
            _comparees[t.Nom + " (ancienne)"] = _comparees.GetValueOrDefault(t.Nom + " (ancienne)") + Math.Min(avant.Count, apres.Count);
            void Ecart(string colonne, string detail)
            {
                ecarts++;
                parColonne["ancienne " + colonne] = parColonne.GetValueOrDefault("ancienne " + colonne) + 1;
                if (parColonne["ancienne " + colonne] <= 3) sortie.WriteLine($"  ECART {titre} ancienne {colonne} : {detail}");
            }
            if (avant.Count != apres.Count) Ecart(t.Nom, $"{avant.Count} ligne(s) en V2, {apres.Count} en V3");
            for (var n = 0; n < Math.Min(avant.Count, apres.Count); n++)
                foreach (var c in avant[n].Keys.Where(c => apres[n].ContainsKey(c) && !Ignoree(c) && c != "INEDT_DATE_MAJ" && !ApresLeGeste.Any(x => c.StartsWith(x, StringComparison.Ordinal))))
                {
                    var (x, y) = (await FormeAsync(v2, "dbo", c, avant[n][c], travail, travail), await FormeAsync(v3, "v3", c, apres[n][c], travail, travail));
                    if (!string.Equals(ChiffresMention(c, x), ChiffresMention(c, y), StringComparison.OrdinalIgnoreCase)) Ecart($"{t.Nom}.{c}", $"V2 « {x} », V3 « {y} »");
                }
        }
        return ecarts;
    }

    private static readonly SortedDictionary<string, int> _excuses = new(StringComparer.Ordinal);

    /// <summary>Un ecart dont la cause est mesuree et n'est pas le geste de la V3 : compte et imprime a part, cause par cause.</summary>
    private static bool Excusee(string colonne, Dictionary<string, object?> v2, string x, string y, string? client, string? courriel, bool reeditee)
    {
        static string SansSiren(string t) => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(t, @" \(\d{9}\)", ""), @"renouvellée par \d{4}[A-Z]{1,2}\d{5,6}$", "renouvellée par");
        static string SansAjouts(string t) => System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(t, "( / )?\\s*<CertifNonFaillite.*?</CertifNonFailliteCheckedCommandeEtatEndettement>", ""), "( / )?\\s*<EditionsChecked.*(</EDITIONS_INSCRIPTION>)", " / $2");
        var cause = colonne switch
        {
            // RIG v2 a ajoute le SIREN aux debiteurs a l'automne 2025 (FT 18094, Inscription.cs:577) : les demandes d'avant ne l'ont pas.
            "DMND_NOM" when string.Equals(SansSiren(x), SansSiren(y), StringComparison.OrdinalIgnoreCase) => "nom de demande d'avant l'ajout du SIREN (FT 18094)",
            // Le choix des editions a gagne le certificat de non-faillite et les listes cochees dans la version actuelle (EditionsInscription.Xml.cs).
            "DMND_TEXTE_PARAMETRE" when SansAjouts(x) == SansAjouts(y) => "choix des éditions d'avant la version actuelle de RIG v2",
            "DMNED_NATURE_EDITION" when x.Length == 0 => "nature de l'édition ajoutée depuis au paramètre (PRMED_NATURE_EDITION)",
            "DMNED_ADRESSE_MAIL_DESTINATAIRE" when courriel is not null && string.Equals(courriel, y, StringComparison.OrdinalIgnoreCase) => "fiche du client modifiée depuis dans RIG v2",
            "DMND_FACTURE" when reeditee => "facture refaite depuis dans RIG v2",
            "DMNED_AFF_AVANT_IMPRESSION" or "DMNED_NOMBRE_EXEMPLAIRE" => "nombre d'exemplaires ou aperçu choisis par l'agent dans le tableau",
            "DMNED_IMPRESSION" or "DMNED_MODE_ENVOI" when !Vrai(v2.GetValueOrDefault("DMNED_IMPRESSION")) => "impression décochée par l'agent dans le tableau",
            "DMNED_DESIGNATION_DESTINATAIRE" or "DMNED_BLOC_ADRESSE_DESTINATAIRE" or "DMNED_ADRESSE_MAIL_DESTINATAIRE" or "DMNED_REFERENCE_DESTINATAIRE"
                when client is not null && !string.Equals(T(v2, "DMNED_DESIGNATION_DESTINATAIRE"), client, StringComparison.OrdinalIgnoreCase) => "fiche du client modifiée depuis dans RIG v2",
            _ => null,
        };
        if (cause is null) return false;
        _excuses[cause] = _excuses.GetValueOrDefault(cause) + 1;
        return true;
    }

    /// <summary>
    /// LA FACTURE : les articles que RIG v2 a factures, chaque titre avec sa composition D'AUJOURD'HUI (ARTICLE_COMPOSITION : « 24-98 » en est sorti depuis), a leur prix d'aujourd'hui ; le client ; le commentaire
    /// de l'article, que les versions d'avant coupaient a 20 caracteres et ecrivaient sans SIREN.
    /// </summary>
    private static async Task<int> ComparerFactureAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int neuve, string titre, TextWriter sortie, Dictionary<string, int> parColonne)
    {
        const string articles = "SELECT ARTUT_CODE_ARTICLE AS C, ARTUT_QUANTITE AS Q, ARTUT_COMMENTAIRE AS T, ARTUT_ID_TITRE_LIE AS L, ARTUT_PRIX_UHT AS P FROM {0} WHERE ARTUT_NUM_DEMANDE = @n ORDER BY ARTUT_ID_ARTUT";
        const string facture = "SELECT FACTU_ID_CLIEN AS I FROM {0} WHERE FACTU_NUM_DEMANDE = @n";
        var n = (await LireAsync(v3, "SELECT DMND_NUM_DEMANDE AS N FROM {DEMANDE} WHERE DMND_ID_DMND = @d", ("@d", neuve))).Single()["N"];
        var (a, b) = (await LireAsync(v2, string.Format(CultureInfo.InvariantCulture, articles, "dbo.ARTICLE_UTILISE"), ("@n", d["DMND_NUM_DEMANDE"])), await LireAsync(v3, string.Format(CultureInfo.InvariantCulture, articles, Cote("ARTICLE_UTILISE")), ("@n", n)));
        var ecarts = 0;
        void Ecart(string colonne, string detail) { ecarts++; parColonne[colonne] = parColonne.GetValueOrDefault(colonne) + 1; sortie.WriteLine($"  ECART {titre} {colonne} : {detail}"); }
        var attendus = new List<string>();
        foreach (var ligne in a.Where(l => l["L"] is null || T(l, "T") == "Envoi des documents"))
        {
            attendus.Add($"{T(ligne, "C")} x{T(ligne, "Q")}");
            foreach (var fils in await LireAsync(v2, """
                         SELECT f.ARTCL_CODE_ARTICLE_RIG AS C, X_ARTCP_QUANTITE AS Q FROM dbo.ARTICLE AS p JOIN dbo.ARTICLE_COMPOSITION ON X_ARTCP_ID_ARTCL_PERE = p.ARTCL_ID_ARTCL JOIN dbo.ARTICLE AS f ON f.ARTCL_ID_ARTCL = X_ARTCP_ID_ARTCL_FILS
                         WHERE p.ARTCL_ID_ARTCL = (SELECT MAX(ARTCL_ID_ARTCL) FROM dbo.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @c AND ARTCL_STATUT = 'A')
                         """, ("@c", ligne["C"]))) attendus.Add($"{T(fils, "C")} x{T(fils, "Q")}");
        }
        string Cles(IEnumerable<string> l) => string.Join(", ", l.Order(StringComparer.Ordinal));
        var obtenus = b.Select(l => $"{T(l, "C")} x{T(l, "Q")}").ToList();
        if (Cles(attendus) != Cles(obtenus)) Ecart("FACTURE.ARTICLES", $"attendus {Cles(attendus)} (RIG v2 avait : {Cles(a.Select(l => $"{T(l, "C")} x{T(l, "Q")}"))}), V3 {Cles(obtenus)}");
        else if (Cles(a.Select(l => $"{T(l, "C")} x{T(l, "Q")}")) != Cles(obtenus)) _excuses["composition de l'article changée depuis dans le tarif du greffe"] = _excuses.GetValueOrDefault("composition de l'article changée depuis dans le tarif du greffe") + 1;
        foreach (var l in b)
            if ((await LireAsync(v2, "SELECT TOP (1) ARTCL_PRIX_UHT AS P FROM dbo.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @c AND ARTCL_STATUT = 'A' ORDER BY ARTCL_ID_ARTCL DESC", ("@c", l["C"]))).SingleOrDefault()?["P"] is not { } prix
                || Convert.ToDecimal(prix, CultureInfo.InvariantCulture) != Convert.ToDecimal(l["P"], CultureInfo.InvariantCulture)) Ecart("FACTURE.PRIX", $"{T(l, "C")} {T(l, "P")}");
        if (a.Count > 0 && b.Count > 0)
        {
            // L'article de l'inscription : le premier qui porte un commentaire de debiteurs (« | : » ; « |N°  : » dans les versions d'avant), ou qu'il soit dans la facture.
            static string DuType(List<Dictionary<string, object?>> l) => T(l.FirstOrDefault(x => T(x, "T").StartsWith('|')) ?? l[0], "T").Replace("|N°  : ", "| : ", StringComparison.Ordinal);
            var (x, y) = (DuType(a), DuType(b));
            var (court, long_) = (System.Text.RegularExpressions.Regex.Replace(x, @" \(\d{9}\)", ""), System.Text.RegularExpressions.Regex.Replace(y, @" \(\d{9}\)", ""));
            if (!string.Equals(x, y, StringComparison.OrdinalIgnoreCase))
                if (y.StartsWith(x, StringComparison.OrdinalIgnoreCase) || long_.StartsWith(court.TrimEnd(), StringComparison.OrdinalIgnoreCase)) _excuses["commentaire de l'article d'une version d'avant (20 caractères, sans SIREN)"] = _excuses.GetValueOrDefault("commentaire de l'article d'une version d'avant (20 caractères, sans SIREN)") + 1;
                else Ecart("FACTURE.COMMENTAIRE", $"V2 « {x} », V3 « {y} »");
        }
        var (fa, fb) = (await LireAsync(v2, string.Format(CultureInfo.InvariantCulture, facture, "dbo.FACTURE"), ("@n", d["DMND_NUM_DEMANDE"])), await LireAsync(v3, string.Format(CultureInfo.InvariantCulture, facture, Cote("FACTURE")), ("@n", n)));
        if (fa.Count != fb.Count) Ecart("FACTURE", $"{fa.Count} en V2, {fb.Count} en V3");
        else if (fa.Count == 1 && !Equals(fa[0]["I"], fb[0]["I"])) Ecart("FACTURE.CLIENT", $"V2 {fa[0]["I"]}, V3 {fb[0]["I"]}");
        _comparees["ARTICLE_UTILISE"] = _comparees.GetValueOrDefault("ARTICLE_UTILISE") + Math.Min(a.Count, b.Count);
        return ecarts;
    }

    /// <summary>La mention REN1 cite le numero de la nouvelle, tire a chaque rejeu.</summary>
    private static string ChiffresMention(string colonne, string texte) => colonne == "MNMRG_TEXTE_MENTION" ? string.Concat(texte.Select(c => char.IsAsciiDigit(c) ? '9' : c)) : texte;

    private static string Iso(object? v) => v is DateTime d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
}
