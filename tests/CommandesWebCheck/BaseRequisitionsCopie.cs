using System.IO;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop;

// ============================================================ TOUTES LES RÉQUISITIONS D'UNE COPIE, REJOUÉES (lot 22 du plan-9ec7f16d, 23/12/2026)
// CommandesWebCheck --requisitions-copie : chaque commande REQUI de la copie de RIG_DEV (la base V2 du jeu de dev) qui porte un acte déposé, un
// certificat de dépôt ou une décision est refaite depuis ses propres lignes -- même dossier, même acte, même client, même jour --, terminée par
// EcritureRequisitions.JouerAsync, puis comparée ligne à ligne, dans une transaction toujours annulée. Les prix du jour sont ceux que RIG v2 a facturés
// (RIG_DEV les a changés en place depuis). La copie partagée n'a presque pas de ces commandes : les amener d'abord dans un jeu à soi.
internal static partial class BancRequisitions
{
    private static readonly Dictionary<string, string> Champs = new()
    {
        ["KBISXML_1_PDF"] = RoutesTerminerRequisitions.Kbis, ["CHISTO_1_IMP"] = RoutesTerminerRequisitions.Historique, ["LDAS_1_IMP"] = RoutesTerminerRequisitions.Das,
        ["ACNF_1_IMP"] = RoutesTerminerRequisitions.CertifNonFaillite, ["ACNF_2_IMP"] = RoutesTerminerRequisitions.CertifNonFaillite, ["CETBNQ_1_IMP"] = RoutesTerminerRequisitions.CertifNonRcs,
        ["CNIRC_1_IMP"] = RoutesTerminerRequisitions.CertifNonRcs, ["CNIRC_2_IMP"] = RoutesTerminerRequisitions.CertifNonRsac, ["7CNO_2_IMP"] = RoutesTerminerRequisitions.NonOppoCapital,
        ["7CNO_3_IMP"] = RoutesTerminerRequisitions.NonOppoFusion, ["7CNO_4_IMP"] = RoutesTerminerRequisitions.NonOppoTup, ["7CNO_5_IMP"] = RoutesTerminerRequisitions.NonOppoTupBodacc,
        ["KBISXML_2_PDF"] = RoutesTerminerRequisitions.BeInterne, ["KBISXML_3_PDF"] = RoutesTerminerRequisitions.BeExterne,
    };

    /// <summary>Les commandes de RIG v2 que rien ne peut redonner telles quelles, relues une à une (23/12/2026).</summary>
    private static readonly (string Raison, string[] Numeros)[] Expliques =
    [
        ("réimprimée ou pas encore imprimée : seules les lignes DEMANDE_EDITION, nées à l'impression, diffèrent",
            ["D2502801477", "D2503701005", "D2524701517", "D2524701552", "D2534300951", "D2507000614", "D2507000622", "D2510600601", "D2510600618", "D2519101094"]),
        ("« Terminer » joué deux fois ou plus dans RIG v2 : commandes et factures en double",
            ["D2503001891", "D2507200475", "D2507301204", "D2509700490", "D2512200850", "D2512900152", "D2519800448", "D2522600004", "D2527300117", "D2529000727", "D2532200624", "D2535200537",
             "D2602001098", "D2606500955"]),
        ("article ajouté, ôté ou retarifé à la main avant la facture", ["D2517001118", "D2517801253", "D2524000440", "D2531601126", "D2534301222", "D2606400933"]),
        // Le code l'ajoute toujours (PROC_RECH_LET.cs:734, frmRechLET.cs:4171). Des 128 réquisitions facturées avec la case NP depuis 2024 (« Tout » à part), 74 l'ont
        // et 54 non -- la même personne, mêmes cases, même jour, l'a une fois et pas l'autre (D2530101159, D2530101173) : rien d'enregistré ne les distingue.
        ("l'article des parts de société (PNSCE) de la case NP, que RIG v2 pose dans 74 réquisitions sur 128 sans que rien d'enregistré les distingue", ["D2607201363"]),
        ("la fiche de ce non-inscrit n'est plus dans la base", ["D2516300892", "D2607201496", "D2606100752"]),
        ("RIG v2 a pris une pièce en quantité nulle ; la V3 la refuse", ["D2521600130"]),
        ("l'acte est devenu confidentiel depuis", ["D2600200790"]),
    ];

    /// <summary>Vingt demandes de ce processus depuis 2025, tirées au sort par l'empreinte de leur numéro : la même requête rend les mêmes sur RIG_DEV.</summary>
    private static string Tirage(string processus) => $"SELECT TOP (20) t.DMND_ID_DMND FROM dbo.DEMANDE AS t WHERE t.DMND_CODE_PROSS = '{processus}' AND t.DMND_DATE_CREATION BETWEEN '20250101' AND '20261130' ORDER BY HASHBYTES('SHA2_256', CONCAT('lot22-', t.DMND_NUM_DEMANDE))";

    /// <param name="tirage">Null : toutes. « LPLURI » ou « LDEC » : les réquisitions des vingt demandes tirées au sort de ce processus.</param>
    public static async Task<int> RejouerLaCopieAsync(string racine, string? tirage = null)
    {
        if (await OuvrirAsync() is not { } ouverte) { Console.WriteLine("Pas de copie de dev joignable."); return 2; }
        await using var _ = ouverte.Base;
        _cn = ouverte.Base;
        var v2 = JsonDocument.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json"))).RootElement.GetProperty("copie").GetString()!;
        var temoins = Path.Combine(racine, "tests", "CommandesWebCheck", "Temoins");
        Task<List<object[]>> V2(string sql, params (string, object?)[] p) => LireAsync(sql.Replace("dbo.", $"[{v2}].dbo.", StringComparison.Ordinal), p);

        var requis = await V2(tirage switch
        {
            "LPLURI" => $"SELECT r.DMND_ID_DMND, r.DMND_NUM_DEMANDE, r.DMND_ID_AFFRE, r.DMND_DATE_CREATION FROM dbo.DEMANDE AS r WHERE r.DMND_CODE_PROSS = 'REQUI' AND r.DMND_ID_AFFRE IN (SELECT DMND_ID_AFFRE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({Tirage(tirage)})) ORDER BY r.DMND_ID_DMND",
            // La demande LDEC a sa propre affaire : sa REQUI est celle que le même agent a ouverte juste avant.
            "LDEC" => $"SELECT r.DMND_ID_DMND, r.DMND_NUM_DEMANDE, r.DMND_ID_AFFRE, r.DMND_DATE_CREATION FROM dbo.DEMANDE AS l CROSS APPLY (SELECT TOP (1) q.* FROM dbo.DEMANDE AS q WHERE q.DMND_CODE_PROSS = 'REQUI' AND q.DMND_ID_DMND < l.DMND_ID_DMND AND q.DMND_ID_DMND > l.DMND_ID_DMND - 20 AND q.DMND_ID_UTLST = l.DMND_ID_UTLST ORDER BY q.DMND_ID_DMND DESC) AS r WHERE l.DMND_ID_DMND IN ({Tirage(tirage)}) ORDER BY r.DMND_ID_DMND",
            _ => """
            SELECT r.DMND_ID_DMND, r.DMND_NUM_DEMANDE, r.DMND_ID_AFFRE, r.DMND_DATE_CREATION FROM dbo.DEMANDE AS r
            WHERE r.DMND_CODE_PROSS = 'REQUI' AND r.DMND_DATE_CREATION BETWEEN '20250101' AND '20261130' AND (EXISTS (SELECT 1 FROM dbo.COMMANDE WHERE CMMDE_ID_DMND = r.DMND_ID_DMND AND CMMDE_TYPE IN ('DJCOPIE', 'DJEXPE'))
              OR EXISTS (SELECT 1 FROM dbo.DEMANDE AS l JOIN dbo.LIGNE_EDITION ON LGEDT_ID_DMND = l.DMND_ID_DMND WHERE l.DMND_ID_AFFRE = r.DMND_ID_AFFRE AND l.DMND_CODE_PROSS = 'LPLURI'
                         AND LGEDT_CODE_MODELE_DOC IN ('ACTE_1_PDF', 'DASL_1_IMP', 'ADCANEG_1_IMP', 'ADCACONF_1_IMP')))
            ORDER BY r.DMND_ID_DMND
            """,
        });
        int memes = 0, demandes = 0;
        var ecarts = new List<(string Numero, string Quoi)>();
        foreach (var r in requis)
        {
            var (id, numero, jour) = ((int)r[0], (string)r[1], (DateTime)r[3]);
            var valeurs = new Dictionary<string, string>();
            var n = 0;
            var lpluris = await V2("SELECT DMND_ID_DMND, DMND_ID_DSRCS, DMND_ID_AUTRE FROM dbo.DEMANDE WHERE DMND_ID_AFFRE = @a AND DMND_CODE_PROSS = 'LPLURI' ORDER BY DMND_ID_DMND", ("@a", r[2]));
            foreach (var l in lpluris)
            {
                n++;
                string C(string champ) => RoutesTerminerRequisitions.Cle(n, champ);
                if (l[1] is int dossier) valeurs[C(RoutesTerminerRequisitions.Dossier)] = dossier.ToString();
                else valeurs[C(RoutesTerminerRequisitions.NonInscrit)] = (await V2("SELECT TOP (1) NINSC_ID_NINSC FROM dbo.NON_INSCRIT WHERE NINSC_ID_RPRTR = @e", ("@e", l[2]))).Select(x => x[0].ToString()!).FirstOrDefault() ?? "0";
                var pieces = new List<PieceCommandee>();
                foreach (var e in await V2("SELECT LGEDT_CODE_MODELE_DOC, CAST(LGEDT_NOMBRE AS int), LGEDT_TEXTE_PARAMETRE FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d ORDER BY LGEDT_NUM_ORDRE, LGEDT_ID_LGEDT", ("@d", l[0])))
                    if (Champs.TryGetValue((string)e[0], out var champ)) valeurs[C(champ)] = e[1].ToString()!;
                    else if ((string)e[0] == "ACTE_1_PDF" && ((string)e[2]).Split("guidFormaliteVidiged=") is [_, var liasse])
                        pieces.Add(new("FORM", (int)e[1], (await LireAsync("SELECT Id FROM rcs.PassageCfe WHERE GuidLiasse = @g", ("@g", Guid.Parse(liasse.Split(';')[0])))).Select(x => (int)x[0]).FirstOrDefault()));
                    else if ((string)e[0] == "ACTE_1_PDF") pieces.Add(new("ACTE", (int)e[1], int.Parse(((string)e[2]).Split('=')[1].TrimEnd(';'))));
                    else if ((string)e[0] == "ADCANEG_1_IMP") pieces.Add(new("NONDCA", (int)e[1], Cloture: "01/01/1980"));
                    // Un bordereau sans copie : l'acte n'est pas numérisé, seule la facture le nomme.
                    else if ((string)e[0] == "DASL_1_IMP" && pieces.Count == 0)
                        foreach (var a in await V2("""
                            SELECT ad.ACTDP_ID_ACDPS, CAST(u.ARTUT_QUANTITE AS int) FROM dbo.ARTICLE_UTILISE AS u JOIN dbo.DEPOT_RCS AS p ON u.ARTUT_COMMENTAIRE LIKE '%n° ' + p.DPTRC_NUM_DEPOT + '%'
                            CROSS APPLY (SELECT TOP (1) ACTDP_ID_ACDPS FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = p.DPTRC_ID_DPTRC ORDER BY ACTDP_ID_ACDPS) AS ad JOIN dbo.ACTION_RCS ON ACTRC_ID_DPTRC = p.DPTRC_ID_DPTRC AND ACTRC_ID_DSRCS = @s WHERE u.ARTUT_NUM_DEMANDE = @n
                            """, ("@s", l[1]), ("@n", numero))) pieces.Add(new("ACTE", (int)a[1], (int)a[0]));
                if (pieces.Count > 0) valeurs[C(RoutesTerminerRequisitions.Pieces)] = JsonSerializer.Serialize(pieces, JsonSerializerOptions.Web);
                foreach (var e in await V2("SELECT CMDEND_TYPE_INS_CMND, (SELECT TOP (1) CAST(DMNED_NOMBRE_EXEMPLAIRE AS int) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'CMD_ETAT_END') FROM dbo.COMMANDE_ETAT_ENDETTEMENT WHERE CMDEND_ID_DMND = @d", ("@d", l[0])))
                    valeurs[C(RoutesTerminerRequisitions.Inscriptions)] = string.Join(";", JeuDemo.CasesInscription.Where(c => c.Codes.Length > 0 && c.Codes.Split(", ").All(((string)e[0]).Split(',').Contains)).Select(c => $"{c.Libelle}={e[1]}"));
            }
            // Les décisions : la demande LDEC que le même agent a ouverte juste après la REQUI.
            var ldec = (await V2("SELECT TOP (1) l.DMND_ID_DMND, l.DMND_NUM_DEMANDE FROM dbo.DEMANDE AS l JOIN dbo.DEMANDE AS q ON q.DMND_ID_DMND = @d WHERE l.DMND_CODE_PROSS = 'LDEC' AND l.DMND_ID_DMND > @d AND l.DMND_ID_DMND < @d + 20 AND l.DMND_ID_UTLST = q.DMND_ID_UTLST ORDER BY l.DMND_ID_DMND", ("@d", id))).FirstOrDefault();
            if (ldec is not null)
                foreach (var e in await V2("SELECT DMNED_VALEUR_ID_SOURCE, DMNED_TYPE_DOCUMENT, CAST(DMNED_NOMBRE_EXEMPLAIRE AS int) FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d ORDER BY DMNED_ID_DMNED", ("@d", ldec[0])))
                {
                    n++;
                    valeurs[RoutesTerminerRequisitions.Cle(n, RoutesTerminerRequisitions.Decision)] = (string)e[0];
                    valeurs[RoutesTerminerRequisitions.Cle(n, (string)e[1] == "JGTC" ? RoutesTerminerRequisitions.DjCopie : RoutesTerminerRequisitions.DjExpedition)] = e[2].ToString()!;
                }
            var guichet = (await V2("SELECT TOP (1) CMMDE_GUICHET FROM dbo.COMMANDE WHERE CMMDE_ID_DMND = @d", ("@d", id))).FirstOrDefault()?[0] is true;
            var client = (await V2("SELECT TOP (1) X_EXPRM_ID_CLIEN FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND = @d", ("@d", id))).FirstOrDefault()?[0] as int?;
            // Un client que la copie n'a pas : un autre, à adresse postale (seule sa présence se compare).
            if (client is not null && (await LireAsync("SELECT 1 FROM fac.ClientNomme WHERE Id = @c", ("@c", client))).Count == 0)
                client = (int)(await LireAsync("""
                    SELECT TOP (1) c.Id FROM fac.ClientNomme AS c JOIN fac.AdresseDeClient AS a ON a.IdClient = c.Id AND a.ParDefaut = 1 AND a.TypeAdresse = 'P' JOIN rcs.Adresse AS b ON b.Id = a.IdAdresse
                    WHERE ISNULL(b.TypeSpecial, '') = '' AND NOT EXISTS (SELECT 1 FROM fac.AdresseDeClient WHERE IdClient = c.Id AND TypeAdresse <> 'P') ORDER BY c.Id
                    """))[0][0];
            var facturee = (await V2("SELECT TOP (1) 1 FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", numero))).Count > 0;
            valeurs[RoutesTerminerRequisitions.ChampGuichet] = guichet ? "1" : "0";
            valeurs[RoutesTerminerRequisitions.ChampClients] = JsonSerializer.Serialize(new ClientsGuichet(client is { } c1 ? new(c1) : null, null, false, !facturee, guichet), JsonSerializerOptions.Web);

            demandes += lpluris.Count;
            _tx = (Microsoft.Data.SqlClient.SqlTransaction)await _cn.BeginTransactionAsync();
            try
            {
                await PreparerAsync(temoins);
                await LireAsync($"UPDATE a SET PrixUnitaire = u.ARTUT_PRIX_UHT FROM fac.Article AS a JOIN [{v2}].dbo.ARTICLE_UTILISE AS u ON u.ARTUT_CODE_ARTICLE = a.CodeArticle WHERE u.ARTUT_NUM_DEMANDE = @n", ("@n", numero));
                var issue = await EcritureRequisitions.JouerAsync(new GesteEnCours(_cn, _tx, new GesteEcran(TypeGeste.Creer, [], valeurs), ouverte.Agent, jour, new DistributeurNumeros()), default);
                if (issue is not IssueGeste.Fait fait) { ecarts.Add((numero, "refusée : " + (issue as IssueGeste.Refus)?.Motif)); continue; }
                var attendues = (await V2(Export.Replace("v2.", "dbo.", StringComparison.Ordinal), ("@n", numero))).Select(x => (string)x[0]).ToList();
                var lues = (await LireAsync(Export, ("@n", fait.Ids[0]))).Select(x => (string)x[0]).ToList();
                if (ldec is not null)
                {
                    // Ce qu'elle concerne : l'instance, que RIG v2 range sous le code DECISION_JUD.
                    const string Edition = """
                        SELECT CONCAT('LDEC ', DMNED_CODE_ENTITE_SOURCE, ' ', DMNED_VALEUR_ID_SOURCE, ' ', DMNED_TYPE_DOCUMENT, ' ', DMNED_LIBELLE_DOCUMENT, ' ', DMNED_LES_NUMEROS, ' ', DMNED_NOMBRE_EXEMPLAIRE, ' ', DMNED_TYPE_PAPIER, ' ',
                               DMNED_RECTO_VERSO, ' ', DMNED_TYPE_GENERATION, ' ', DMNED_DESIGNATION_DESTINATAIRE, ' ', DMNED_TRIBUNAL_DIGITAL_NATURE_DOC, ' ',
                        """;
                    const string Editee = """
                        SELECT CONCAT('LDEC ', ed.EntiteSource, ' ', ed.ValeurSource, ' ', ed.TypeDocument, ' ', ed.LibelleDocument, ' ', ed.Numeros, ' ', ed.NombreExemplaires, ' ', ed.TypePapier, ' ',
                               ed.EstRectoVerso, ' ', ed.TypeGeneration, ' ', ed.NomDestinataire, ' ', ed.NatureTribunalDigital, ' ',
                        """;
                    const string Ldec = Editee + """
                         d.Nom, ' ', d.NumeroIndicatif, ' ', d.Numeros, ' ', d.IdAffaire, ' ', d.Etat, d.EstEnCours, ' ', o.Nature, '=', o.IdInstance)
                        FROM rcs.Demande AS d JOIN edi.Edition AS ed ON ed.IdDemande = d.Id JOIN rcs.DemandeObjet AS o ON o.IdDemande = d.Id WHERE d.Id = @d ORDER BY ed.Id
                        """;
                    const string LdecV2 = Edition + """
                         DMND_NOM, ' ', DMND_NUM_INDICATIF, ' ', DMND_LES_NUMEROS, ' ', DMND_ID_AFFRE, ' ', DMND_ETAT_DEMANDE, DMND_EN_COURS, ' ', IIF(DSSDM_CODE_SEQUENCEUR = 'DECISION_JUD', 'Instance', DSSDM_CODE_SEQUENCEUR), '=', DSSDM_VALEUR_SEQUENCEUR)
                        FROM dbo.DEMANDE JOIN dbo.DEMANDE_EDITION ON DMNED_ID_DMND = DMND_ID_DMND JOIN dbo.DOSSIER_DEMANDE ON DSSDM_ID_DMND = DMND_ID_DMND WHERE DMND_ID_DMND = @d ORDER BY DMNED_ID_DMNED
                        """;
                    var ecrite = (await LireAsync("SELECT TOP (1) Id FROM rcs.DemandeLiee WHERE CodeFonction = 'LDEC' ORDER BY Id DESC"))[0][0];
                    attendues.AddRange((await V2(LdecV2, ("@d", ldec[0]))).Select(x => (string)x[0]));
                    lues.AddRange((await LireAsync(Ldec, ("@d", ecrite))).Select(x => (string)x[0]));
                }
                if (lues.SequenceEqual(attendues)) { memes++; continue; }
                string Differences(List<string> a, List<string> b) => string.Join(" | ", a.GroupBy(x => x).Where(g => g.Count() > b.Count(y => y == g.Key)).Select(g => g.Key + (g.Count() - b.Count(y => y == g.Key) is > 1 and var k ? $" x{k}" : "")));
                ecarts.Add((numero, $"manque [{Differences(attendues, lues)}] ; en trop [{Differences(lues, attendues)}]"));
            }
            catch (Exception e) { ecarts.Add((numero, e.GetType().Name + " : " + e.Message)); }
            finally { await _tx.RollbackAsync(); await _tx.DisposeAsync(); _tx = null!; }
        }
        foreach (var (numero, quoi) in ecarts) Console.WriteLine(Expliques.FirstOrDefault(e => e.Numeros.Contains(numero)).Raison is { } raison ? $"expliqué {numero} : {raison} -- {quoi}" : $"ECART {numero} : {quoi}");
        var restants = ecarts.Count(e => !Expliques.Any(x => x.Numeros.Contains(e.Numero)));
        Console.WriteLine($"{memes} commande(s) sur {requis.Count} ({demandes} demandes LPLURI) écrites ligne pour ligne comme RIG v2, {ecarts.Count - restants} avec un écart expliqué, {restants} sans explication.");
        return restants == 0 ? 0 : 4;
    }
}
