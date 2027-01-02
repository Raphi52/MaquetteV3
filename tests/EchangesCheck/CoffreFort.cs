using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « COFFRE-FORT » (Serveur\Socle\Echanges\CoffreFortDepots.cs, CoffreFortRetours.cs), lot 20 du plan-30d57fd7 : « EchangesCheck --cfec ».
//   A. CE QUE LE PORTAIL A RECU : des depots du 3801 TIRES AU SORT (SHA-256 de « lot20 » + identifiant, le tirage se rejoue), quinze par nature (ordonnances, jugements, courriers, certificats de depot),
//      plus dix pieces numerisees, dans les fichiers que l'archive garde depuis 2026 ; le XML de la V3, refait depuis les tables, est compare au leur ; puis tous les flux gardes, octet a octet, et leur reference ;
//   B. CE QUI CREE UN DEPOT : les memes editions, recochees « envoi au coffre » : les depots que la V3 cree, colonne a colonne contre DEMAT_CFEC, et un second passage qui n'en cree aucun ;
//   C. LE CIRCUIT, deux fois, chacun sur les depots d'un vrai fichier tire de meme : cases cochees, archive, compte rendu, vrais avis d'envoi et de reception (l'archive les garde) ; etats et dates contre DEMAT_CFEC ;
//   D. les refus : compte rendu rejete, avis refuse, depot inconnu, fichier en double, destinataire sans coffre ; eteint par defaut.
// Aucun nom de RIG_DEV n'est ecrit ni affiche : un ecart ne dit que le noeud ou la colonne.
internal static partial class BancJudiciaire
{
    private const string GraineCfec = "chef20", PlateformeCfec = "00230001";

    private static string TirageCfec(string id) => $"HASHBYTES('SHA2_256', '{GraineCfec}' + CONVERT(varchar(12), {id}))";

    private static async Task CfecAsync(Banc b, string racine, string sourcesV2, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "coffre-fort : " + quoi);
        static string Ecarts(IReadOnlyCollection<string> e, int n = 10) => e.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", e.Take(n));
        static string V(XmlNode? n, string chemin) => MessagesExtelia.Valeur(n, chemin);
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        var greffes = (await Lire(edi, "SELECT CodeGreffeRIG g, CodeClientExperian c, CodeAbonneExperian a, CodeGreffeExtelia x FROM CODE_GREFFE WHERE CodeClientExperian IS NOT NULL AND CodeAbonneExperian IS NOT NULL"))
            .GroupBy(l => ((string)l["g"]!).Trim()).ToDictionary(l => l.Key, l => new GreffeInfogreffe(((string)l.First()["c"]!).Trim(), ((string)l.First()["a"]!).Trim(), (l.First()["x"] as string ?? "").Trim()));
        var nous = greffes[Greffe];
        var prefixe = $"C{nous.CodeClient}A{nous.CodeAbonne}L";

        // --- Les fichiers gardes : chaque depot, le flux qui le porte, sa ligne de DEMAT_CFEC.
        var depots = new Dictionary<int, (int Fichier, string Nom, XmlNode Depot, XmlElement Racine)>();
        var reunis = await Lire(edi, "SELECT FICSOR_ID_FICSOR i, FICSOR_NOM_FICHIER n, FICSOR_FICHIER_XMLT x FROM FICHIER_SORTANT WHERE FICSOR_CODE_EDI = 'DEMAT_COFFRE_FORT' AND FICSOR_DATE_CREATION >= '20260101' AND FICSOR_FICHIER_XMLT IS NOT NULL AND FICSOR_NOM_FICHIER LIKE @p", ("@p", prefixe + "%"));
        foreach (var f in reunis)
            foreach (XmlNode d in MessagesExtelia.Lire((byte[])f["x"]!).DocumentElement!.SelectNodes("depot")!)
                depots[int.Parse(V(d, "referenceDepot/identifiantDepot"), CultureInfo.InvariantCulture)] = ((int)f["i"]!, (string)f["n"]!, d, d.OwnerDocument!.DocumentElement!);
        var flux = (await Lire(edi, "SELECT FLUSOR_ID_FLUSOR i, FLUSOR_RIG_ID r, FLUSOR_FLUX x, FLUSOR_REFERENCE f, FLUSOR_ID_FICSOR s FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'DEMAT_COFFRE_FORT' AND FLUSOR_CODE_GREFFE = @g AND FLUSOR_DATE_CREATION >= '20260101' AND FLUSOR_RIG_ID IS NOT NULL", ("@g", Greffe)))
            .ToDictionary(l => (int)l["i"]!);
        var vrais = (await Lire(b.Rig, "SELECT * FROM DEMAT_CFEC WHERE CFEC_DATE_CREATION >= '20260101'")).ToDictionary(l => (int)l["CFEC_ID_CFEC"]!);
        static byte[] Empreinte(int id) => System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(GraineCfec + id.ToString(CultureInfo.InvariantCulture)));
        var candidats = depots.Keys.Where(k => flux.ContainsKey(k) && vrais.ContainsKey((int)flux[k]["r"]!)).OrderBy(k => Convert.ToHexString(Empreinte((int)flux[k]["r"]!)), StringComparer.Ordinal).ToList();
        static string Famille(Dictionary<string, object?> l) => (string)l["CFEC_TYPE_ENTITE"]! != "EDITION" ? "pièce numérisée" : ((string)l["CFEC_NATURE_DOC"]!).Trim() switch
        {
            "ORDONNANCE_JC" or "ORDONNANCE_OP_TC" => "ordonnance", "JUGEMENT" => "jugement", "CERTIFICAT_DEPOT" => "certificat de dépôt", "COURRIER" => "courrier", _ => "autre",
        };
        var tires = candidats.GroupBy(k => Famille(vrais[(int)flux[k]["r"]!])).ToDictionary(g => g.Key, g => g.Take(g.Key is "pièce numérisée" ? 10 : g.Key is "autre" ? 5 : 15).ToList());
        var gardes = flux.Values.Where(l => l["x"] is byte[] && vrais.ContainsKey((int)l["r"]!)).ToList();
        // Deux vrais fichiers de quatre a vingt depots, tous des editions encore dans RIG_DEV.
        var fichiers = depots.Where(d => flux.ContainsKey(d.Key)).GroupBy(d => d.Value.Fichier).Where(g => g.Count() is >= 4 and <= 20 && g.All(d => flux[d.Key]["x"] is byte[] && vrais.TryGetValue((int)flux[d.Key]["r"]!, out var l) && (string)l["CFEC_TYPE_ENTITE"]! == "EDITION" && (string)l["CFEC_ETAT"]! == "4"))
            .OrderBy(g => Convert.ToHexString(Empreinte(g.Key)), StringComparer.Ordinal).Take(2).Select(g => g.Select(d => (int)flux[d.Key]["r"]!).Distinct().Order().ToList()).ToList();
        Console.WriteLine($"INFO  : coffre-fort, {depots.Count} dépôts dans {reunis.Count} fichiers gardés depuis 2026, {gardes.Count} flux gardés ; tirage « {GraineCfec} » : {string.Join(", ", tires.Select(t => $"{t.Value.Count} {t.Key}"))}, fichiers de {string.Join(" et ", fichiers.Select(f => f.Count))} dépôts");

        await PreparerCfecAsync(b, [.. tires.Values.SelectMany(t => t).Select(k => (int)flux[k]["r"]!).Concat(gardes.Select(l => (int)l["r"]!)).Concat(fichiers.SelectMany(f => f)).Distinct()]);

        // --- A. Le XML.
        var contenus = new Dictionary<int, (DepotsCoffreFort.Contenu? Contenu, string? Erreur)>();
        await using (var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync())
        {
            var geste = MessagesExtelia.Geste(b.Greffe, tx, DateTime.Now, new DistributeurNumeros());
            foreach (var id in tires.Values.SelectMany(t => t).Select(k => (int)flux[k]["r"]!).Concat(gardes.Select(l => (int)l["r"]!)).Distinct())
                try { contenus[id] = (await DepotsCoffreFort.ContenuAsync(geste, await DepotsCoffreFort.LireAsync(geste, id, default), default), null); }
                catch (InvalidOperationException e) { contenus[id] = (null, e.Message); }
        }
        static DateTime Le(XmlNode r) => DateTime.Parse(V(r, "dateHeureGenerationXml"), CultureInfo.InvariantCulture);
        // Le premier noeud different, une metadonnee dite par son code.
        static string Noeud(XmlNode attendu, XmlNode obtenu)
        {
            static List<(string, string)> Plat(XmlNode n) => [.. n.SelectNodes(".//*[not(*)]")!.Cast<XmlNode>().Where(x => x.LocalName != "codeMetadonnees")
                .Select(x => (x.LocalName == "valeurMetadonnees" ? V(x.ParentNode, "codeMetadonnees") : x.LocalName, x.InnerText))];
            var (a, o) = (Plat(attendu), Plat(obtenu));
            return string.Join("+", a.Except(o).Concat(o.Except(a)).Select(x => x.Item1).Distinct());
        }
        var (tous, total, par, ecarts) = (0, 0, new List<string>(), new List<string>());
        foreach (var (famille, cles) in tires)
        {
            var justesIci = 0;
            foreach (var k in cles)
            {
                var (id, (_, _, attendu, tete)) = ((int)flux[k]["r"]!, depots[k]);
                if (contenus[id].Contenu is not { } c) { ecarts.Add($"{id} ({contenus[id].Erreur})"); continue; }
                var obtenu = MessagesExtelia.Lire(DepotsCoffreFort.Flux(c, k, nous, V(tete, "destinataire"), Le(tete), V(attendu, "documentADeposer/fichierDocument"))).DocumentElement!.SelectSingleNode("depot")!;
                if (obtenu.OuterXml == attendu.OuterXml) justesIci++; else ecarts.Add($"{famille} {id} ({Noeud(attendu, obtenu)})");
            }
            (tous, total) = (tous + justesIci, total + cles.Count);
            par.Add($"{justesIci}/{cles.Count} {famille}");
        }
        Exiger(total >= 60 && tires.Count(t => t.Value.Count == 15) == 4 && tous >= total * 0.9, $"{tous}/{total} dépôts tirés au sort au XML que le portail a reçu ({string.Join(", ", par)}){Ecarts(ecarts, 20)}");

        var (justes, references) = (0, 0);
        ecarts = [];
        var ecartsReference = new List<string>();
        // Une procedure ouverte depuis n'avait pas encore de numero le jour de l'envoi (le nom garde commence par « _ ») : le depot est refait sans ce numero.
        async Task<DepotsCoffreFort.Contenu> SansNumeroAsync(int id, string numero)
        {
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var geste = MessagesExtelia.Geste(b.Greffe, tx, DateTime.Now, new DistributeurNumeros());
            await DepotsCoffreFort.ExecuterAsync(b.Greffe, tx, "UPDATE pcol.ProcedureCollective SET NumeroProcedure = '' WHERE NumeroProcedure = @n; UPDATE pcol.Prevention SET NumeroPrevention = '' WHERE NumeroPrevention = @n", default, ("@n", numero));
            return await DepotsCoffreFort.ContenuAsync(geste, await DepotsCoffreFort.LireAsync(geste, id, default), default);
        }
        var sansNumero = 0;
        foreach (var l in gardes)
        {
            var (id, octets) = ((int)l["r"]!, (byte[])l["x"]!);
            if (contenus[id].Contenu is not { } c) { ecarts.Add($"{id} ({contenus[id].Erreur})"); continue; }
            var tete = MessagesExtelia.Lire(octets).DocumentElement!;
            var v3 = DepotsCoffreFort.Flux(c, (int)l["i"]!, nous, V(tete, "destinataire"), Le(tete), V(tete, "depot/documentADeposer/fichierDocument"));
            if (!v3.AsSpan().SequenceEqual(octets) && V(tete, "depot/documentADeposer/nomDocumentDansCoffre").StartsWith('_'))
            {
                v3 = DepotsCoffreFort.Flux(await SansNumeroAsync(id, c.Donnees.First(d => d.Code == "NUMERO_AFF").Valeur), (int)l["i"]!, nous, V(tete, "destinataire"), Le(tete), V(tete, "depot/documentADeposer/fichierDocument"));
                if (v3.AsSpan().SequenceEqual(octets)) sansNumero++;
            }
            if (v3.AsSpan().SequenceEqual(octets)) justes++;
            else ecarts.Add($"{id} ({(Noeud(tete, MessagesExtelia.Lire(v3).DocumentElement!) is { Length: > 0 } n ? n : PremierEcart(octets, v3))})");
            if (FluxEntrants.Couper(c.Reference, FluxEntrants.LongueurReference).TrimEnd() == ((string)l["f"]!).TrimEnd()) references++; else ecartsReference.Add($"référence {id}");
        }
        Exiger(gardes.Count >= 200 && justes >= gardes.Count * 0.9, $"{justes}/{gardes.Count} flux gardés, aux octets de RIG v2, dont {sansNumero} refaits sans le numéro que leur procédure a reçu depuis{Ecarts(ecarts, 20)}");
        Exiger(references >= gardes.Count * 0.9, $"{references}/{gardes.Count} références de dépôt, comme RIG v2{Ecarts(ecartsReference, 5)}");

        // La reunion : le fichier entier, refait des flux gardes.
        var entiers = reunis.Where(f => depots.Where(d => d.Value.Fichier == (int)f["i"]!).All(d => flux.TryGetValue(d.Key, out var x) && x["x"] is byte[])).ToList();
        (justes, ecarts) = (0, []);
        foreach (var f in entiers)
        {
            var (octets, nom) = ((byte[])f["x"]!, MessagesExtelia.Decoder((string)f["n"]!)!);
            var tete = MessagesExtelia.Lire(octets).DocumentElement!;
            var numero = int.Parse(nom.Transmission, CultureInfo.InvariantCulture);
            var v3 = DepotsCoffreFort.Reunir(tete.SelectNodes("depot")!.Cast<XmlNode>().Select((d, i) => ((byte[])flux[int.Parse(V(d, "referenceDepot/identifiantDepot"), CultureInfo.InvariantCulture)]["x"]!, DepotsCoffreFort.NomPiece(nous, numero, nom.Le, i + 2, "PDF"))), nous, V(tete, "destinataire"), Le(tete));
            if (v3.AsSpan().SequenceEqual(octets)) justes++; else ecarts.Add($"{f["i"]} ({PremierEcart(octets, v3)})");
        }
        Exiger(entiers.Count >= 10 && justes == entiers.Count, $"{justes}/{entiers.Count} fichiers réunis, aux octets et aux noms de pièces de RIG v2{Ecarts(ecarts)}");

        // --- B. Les depots crees.
        async Task Cocher(IEnumerable<int> ids) => await Lire(b.Greffe, $"""
            DELETE FROM v2.DEMAT_CFEC; DELETE FROM v2.DEMAT_CFEC_DMNED;
            UPDATE jeu.DemandeEditionV2 SET DMNED_ENVOI_AU_COFFRE = 0;
            UPDATE jeu.DemandeEditionV2 SET DMNED_ENVOI_AU_COFFRE = 1, DMNED_PHASE_TRAITEMENT = 'E', DMNED_ENVOI_PAR_MAIL = 0, DMNED_BATCH_POST_EDITION = NULL
            WHERE DMNED_ID_DMNED IN (SELECT DCNED_ID_DMNED FROM jeuCfec.Lien WHERE DCNED_ID_CFEC IN ({string.Join(",", ids)}));
            """);
        async Task<List<Dictionary<string, object?>>> Depots() => await Lire(b.Greffe, "SELECT c.*, (SELECT STRING_AGG(CONVERT(varchar(12), l.DCNED_ID_DMNED), ',') WITHIN GROUP (ORDER BY l.DCNED_ID_DMNED) FROM v2.DEMAT_CFEC_DMNED l WHERE l.DCNED_ID_CFEC = c.CFEC_ID_CFEC) AS EDITIONS FROM v2.DEMAT_CFEC c ORDER BY c.CFEC_ID_CFEC");
        var liens = (await Lire(b.Greffe, "SELECT DCNED_ID_CFEC c, DCNED_ID_DMNED e FROM jeuCfec.Lien")).GroupBy(l => (int)l["c"]!).ToDictionary(g => g.Key, g => string.Join(",", g.Select(l => (int)l["e"]!).Order()));
        var aCreer = tires.Where(t => t.Key is not "pièce numérisée").SelectMany(t => t.Value).Select(k => (int)flux[k]["r"]!).ToList();
        // Une piece numerisee effacee de RIG_DEV depuis (VIDIGED_INDEX) : le role de son edition ne se retrouve plus, aucune des deux versions ne la reunirait aujourd'hui.
        var perdus = (await Lire(b.Greffe, $"SELECT DISTINCT l.DCNED_ID_CFEC c FROM jeuCfec.Lien l JOIN jeu.DemandeEditionV2 d ON d.DMNED_ID_DMNED = l.DCNED_ID_DMNED WHERE d.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND l.DCNED_ID_CFEC IN ({string.Join(",", aCreer)}) AND NOT EXISTS (SELECT 1 FROM v2.VIDIGED_INDEX v WHERE CONVERT(varchar(12), v.VGIDX_ID_VGIDX) = d.DMNED_VALEUR_ID_SOURCE)")).Select(l => (int)l["c"]!).ToHashSet();
        aCreer.RemoveAll(perdus.Contains);
        await Cocher(aCreer);
        var bilan = await DepotsCoffreFort.CreerAsync(b.Greffe, Greffe, new DistributeurNumeros(), () => DateTime.Now, default);
        string[] colonnes = ["CFEC_NATURE_DOC", "CFEC_ID_ENTITE", "CFEC_TYPE_ENTITE", "CFEC_NUM_ENTITE", "CFEC_NOM_DOCUMENT_DS_COFFRE", "CFEC_TYPE_DE_DESTINATAIRE", "CFEC_CODE_DESTINATAIRE", "CFEC_ID_DESTINATAIRE", "CFEC_DOC_PRIORITAIRE", "CFEC_USER_TRAITEMENT_RIG", "CFEC_DESCRIPTION", "CFEC_GUID_DOCUMENT"];
        var crees = await Depots();
        (justes, ecarts) = (0, []);
        foreach (var id in aCreer)
        {
            var v3 = crees.FirstOrDefault(c => (string?)c["EDITIONS"] == liens[id]);
            var differents = v3 is null ? ["absent"] : colonnes.Where(c => !Memes(vrais[id][c], v3[c])).Select(c => c[5..]).ToList();
            if (v3 is not null && (string)v3["CFEC_ETAT"]! != "2") differents.Add("état");
            if (differents.Count == 0) justes++; else ecarts.Add($"{id} ({string.Join(", ", differents)})");
        }
        Exiger(aCreer.Count >= 60 && crees.Count == aCreer.Count && justes >= aCreer.Count * 0.9, $"{justes}/{aCreer.Count} dépôts créés des éditions cochées comme RIG v2, éditions réunies comprises ({crees.Count} lignes ; {perdus.Count} écartés, leur pièce numérisée est effacée de RIG_DEV){Ecarts(ecarts, 12)}{(bilan.ADire.Count == 0 ? "" : " ; à dire : " + bilan.ADire[0])}");
        var encore = await DepotsCoffreFort.CreerAsync(b.Greffe, Greffe, new DistributeurNumeros(), () => DateTime.Now, default);
        Exiger(encore is { Crees: 0, Relances: 0 } && (await Depots()).Count == crees.Count, "un second passage ne crée rien");
        // L'agent recoche une edition deja deposee : le meme depot repart. Un destinataire sans coffre : ecarte, dit au journal, jamais repris.
        var premier = (int)crees[0]["CFEC_ID_ENTITE"]!;
        await Lire(b.Greffe, "UPDATE v2.DEMAT_CFEC SET CFEC_ETAT = '4'; UPDATE jeu.DemandeEditionV2 SET DMNED_ENVOI_AU_COFFRE = 1 WHERE DMNED_ID_DMNED = @e; UPDATE jeu.DemandeEditionV2 SET DMNED_ENVOI_AU_COFFRE = 1, DMNED_NOM_COFFRE_FORT = NULL WHERE DMNED_ID_DMNED = @s", ("@e", premier), ("@s", crees[^1]["CFEC_ID_ENTITE"]));
        var relance = await DepotsCoffreFort.CreerAsync(b.Greffe, Greffe, new DistributeurNumeros(), () => DateTime.Now, default);
        var apres = await Depots();
        Exiger(relance is { Crees: 0, Relances: 1, ADire.Count: 1 } && apres.Count == crees.Count && apres.Count(l => (string)l["CFEC_ETAT"]! == "2") == 1 && (await DepotsCoffreFort.CreerAsync(b.Greffe, Greffe, new DistributeurNumeros(), () => DateTime.Now, default)) is { Crees: 0, Relances: 0, ADire.Count: 0 },
            $"une édition recochée renvoie le même dépôt, une édition sans coffre est écartée une fois et dite ({relance.Crees} créés, {relance.Relances} relancés, {relance.ADire.Count} à dire)");

        await CircuitCfecAsync(b, edi, greffes, fichiers, vrais, Cocher, Depots, liens, Exiger);
        await TransmettreCfecAsync(b, Exiger);
    }

    /// <summary>Les tables que le coffre-fort lit, pour ces depots ; jeuCfec.Lien garde leurs editions.</summary>
    private static async Task PreparerCfecAsync(Banc b, IReadOnlyCollection<int> ids)
    {
        foreach (var t in new[] { "DEMANDE_EDITION", "DEMAT_CFEC", "DEMAT_CFEC_DMNED", "DEMAT_CFEC_PARAMETRAGE", "TYPE_CFEC", "DESTINATAIRE_INSTITUTIONNEL", "VIDIGED_PARAMETRAGE", "CHIFFRES_PC",
                     "VIDIGED_INDEX", "PREVENTION", "MESURE", "BODACC", "PUBLICITE", "GED_RIG" })
            await Lire(b.Greffe, $"DROP TABLE IF EXISTS v2.{t}");
        // Les non-inscrits se posent par la vue de jeu : une section jouee avant l'a peut-etre deja faite.
        if ((await Lire(b.Greffe, "SELECT OBJECT_ID('jeu.PoserNonInscrit') i"))[0]["i"] is null) await LiensDuJeu.SuspendreAsync(b.ChaineGreffe);
        await Lire(b.Greffe, "DELETE FROM jeu.NonInscrit; DELETE FROM jeu.PartieNommeeV2; DELETE FROM jeu.DecisionV2; DELETE FROM jeu.InstanceV2; DELETE FROM jeu.TypeDecisionV2; DELETE FROM jeu.NatureAffaireV2; DELETE FROM jeu.EvenementV2; DELETE FROM jeu.DepotProcedureV2; DELETE FROM jeu.ProcedureCollectiveV2; DELETE FROM jeu.DemandeV2; DELETE FROM rcs.Mention; DELETE FROM rcs.Dossier; EXEC ('CREATE SCHEMA jeuCfec')");
        // Les dossiers, inscrits ou non, se posent avant les preventions et les procedures qui les visent.
        await Copier(b, "SELECT DISTINCT DSSRC_ID_DSRCS Id, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion, DSSRC_SIREN Siren, CONVERT(date, '20000101') DateImmatriculation, 'X' MotifImmatriculation, GETDATE() ModifieLe, '1' EtatDossier FROM dbo.DOSSIER_RCS "
            + "WHERE DSSRC_ID_DSRCS IN (SELECT PRCLL_ID_DSRCS FROM dbo.PROCEDURE_COLLECTIVE) OR DSSRC_ID_DSRCS IN (SELECT PREVE_ID_DSRCS FROM dbo.PREVENTION)", "rcs.Dossier");
        await Copier(b, "SELECT NINSC_ID_NINSC AS Id, NINSC_NUM_SIREN AS Siren, CONVERT(bit, 1) AS EstMorale, 'NON-INSCRIT ' + CONVERT(varchar(12), NINSC_ID_NINSC) AS Denomination FROM dbo.NON_INSCRIT WHERE NINSC_ID_NINSC IN (SELECT PRCLL_ID_NINSC FROM dbo.PROCEDURE_COLLECTIVE) "
            + "OR NINSC_ID_NINSC IN (SELECT PREVE_ID_NINSC FROM dbo.PREVENTION)", "jeu.NonInscrit");
        var liste = string.Join(",", ids);
        const string depots = "dbo.DEMAT_CFEC WHERE CFEC_ID_CFEC IN ({0})";
        string Du(string colonnes) => $"SELECT {colonnes} FROM " + string.Format(CultureInfo.InvariantCulture, depots, liste);
        var liens = $"dbo.DEMAT_CFEC_DMNED WHERE DCNED_ID_CFEC IN ({liste})";
        var editions = $"dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN (SELECT DCNED_ID_DMNED FROM {liens})";
        string Vers(string origines) => $"SELECT DMNED_VALEUR_ID_SOURCE FROM {editions} AND DMNED_CODE_ENTITE_SOURCE IN ({origines})";
        await Copier(b, Du("*"), "v2.DEMAT_CFEC");
        await Copier(b, $"SELECT * FROM {liens}", "v2.DEMAT_CFEC_DMNED");
        await Copier(b, $"SELECT DCNED_ID_CFEC, DCNED_ID_DMNED FROM {liens}", "jeuCfec.Lien");
        await Copier(b, $"SELECT * FROM {editions}", "jeu.DemandeEditionV2");
        await Copier(b, $"SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND IN (SELECT DMNED_ID_DMND FROM {editions})", "jeu.DemandeV2");
        await Copier(b, "SELECT TP_CFEC_TYPE_COFFRE_EXPERIAN, TP_CFEC_LIBELLE FROM dbo.TYPE_CFEC", "v2.TYPE_CFEC");   // sans TABLE_CONCERNEE, que la V3 ne reprend pas
        foreach (var t in new[] { "DEMAT_CFEC_PARAMETRAGE", "DESTINATAIRE_INSTITUTIONNEL", "VIDIGED_PARAMETRAGE", "TYPE_DECISION", "NATURE_AFFAIRE", "PREVENTION", "MESURE" }) await Copier(b, $"SELECT * FROM dbo.{t}", "v2." + t);
        await Copier(b, "SELECT CHFPC_ID_PRCLL, CHFPC_ID_PREVE, CHFPC_CHIFFRE_AFFAIRE, CHFPC_SALARIES_OUVERTURE FROM dbo.CHIFFRES_PC", "jeu.ChiffresProcedureV2");
        await Copier(b, "SELECT INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NUMERO_SOURCE, INSTN_NOM_COURANT, INSTN_ID_PRCLL, INSTN_ID_PREVE, INSTN_NATURE_AFFAIRE FROM dbo.INSTANCE", "v2.INSTANCE");
        await Copier(b, $"SELECT * FROM dbo.VIDIGED_INDEX WHERE CONVERT(varchar(12), VGIDX_ID_VGIDX) IN ({Vers("'VIDIGED_INDEX'")})", "v2.VIDIGED_INDEX");
        await Copier(b, $"SELECT * FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_NUMERO_SOURCE IN ({Vers("'DECI_JUDICIAIRE'")}) OR CONVERT(varchar(12), DCJDC_ID_DCJDC) IN ({Vers("'DECISION_JUD', 'REDA_DECI_JUD'")})"
            + $" OR DCJDC_ID_DCJDC IN (SELECT VGIDX_ID_DCJDC FROM dbo.VIDIGED_INDEX WHERE CONVERT(varchar(12), VGIDX_ID_VGIDX) IN ({Vers("'VIDIGED_INDEX'")})) OR DCJDC_ID_DCJDC IN ({Du("CFEC_ID_DECISION_JUDICIAIRE")})", "jeu.DecisionV2");
        await Copier(b, $"SELECT * FROM dbo.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE IN ({Vers("'DEPOT_PC'")})", "jeu.DepotProcedureV2");
        // L'evenement de chaque source, et celui dont l'identifiant est celui de l'entite du depot (RIG v2 y prend le SIREN).
        await Copier(b, $"SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_NUMERO_SOURCE IN ({Vers("'EVT_PROC'")}) OR EVNPR_ID_EVNPR IN (SELECT DPTPC_ID_EVNPR FROM dbo.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE IN ({Vers("'DEPOT_PC'")}))"
            + $" OR EVNPR_ID_EVNPR IN (SELECT VGIDX_ID_EVNPR FROM dbo.VIDIGED_INDEX WHERE CONVERT(varchar(12), VGIDX_ID_VGIDX) IN ({Vers("'VIDIGED_INDEX'")})) OR EVNPR_ID_EVNPR IN ({Du("CFEC_ID_ENTITE")}) OR EVNPR_ID_EVNPR IN ({Du("CFEC_ID_EVENEMENT_PROCEDURE")})", "jeu.EvenementV2");
        await Copier(b, "SELECT TOP (0) * FROM dbo.BODACC", "jeu.AnnonceV2");
        await Copier(b, "SELECT TOP (0) * FROM dbo.PUBLICITE", "jeu.AnnonceJournalV2");
        await Copier(b, "SELECT * FROM dbo.PROCEDURE_COLLECTIVE", "jeu.ProcedureCollectiveV2");
        await Lire(b.Greffe, "DELETE FROM jeu.MandataireNommeV2; DELETE FROM jeu.FonctionOrganeV2; DELETE FROM rcs.CategorieDepot");
        await Copier(b, "SELECT * FROM dbo.MANDATAIRE_PC", "v2.MANDATAIRE_PC");
        await Copier(b, "SELECT * FROM dbo.FONCTION_PC", "v2.FONCTION_PC");
        await Copier(b, "SELECT R_CATEGORIED_VALEUR Code, R_CATEGORIED_LIBELLE_ECRAN Libelle FROM dbo.CATEGORIE_DEPOT", "rcs.CategorieDepot");
        await Copier(b, "SELECT * FROM dbo.VIDIGED_PARAMETRAGE_COPIE_CONFORME", "v2.VIDIGED_PARAMETRAGE_COPIE_CONFORME");
    }

    /// <summary>C et D : le circuit par le planificateur, un vrai fichier apres l'autre, puis les refus.</summary>
    private static async Task CircuitCfecAsync(Banc b, SqlConnection edi, Dictionary<string, GreffeInfogreffe> greffes, List<List<int>> fichiers, Dictionary<int, Dictionary<string, object?>> vrais, Func<IEnumerable<int>, Task> cocher,
        Func<Task<List<Dictionary<string, object?>>>> depots, Dictionary<int, string> liens, Action<bool, string> exiger)
    {
        var nous = greffes[Greffe];
        var (reception, sortie) = (Path.Combine(b.Dossier, "cfec-recus"), Path.Combine(b.Dossier, "cfec-sortie"));
        Directory.CreateDirectory(reception);
        var configuration = Configuration(("Echanges:CoffreFort:Greffes", Greffe), ("Echanges:CoffreFort:DossierReception", reception), ("Echanges:CoffreFort:DossierSchemas", Schemas), ("Echanges:CoffreFort:Destinataire", PlateformeCfec),
            ($"Echanges:CoffreFort:{Greffe}:CodeClient", nous.CodeClient), ($"Echanges:CoffreFort:{Greffe}:CodeAbonne", nous.CodeAbonne), ($"Echanges:CoffreFort:{Greffe}:CodeGreffeExtelia", nous.CodeGreffeExtelia),
            (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie));
        var commune = new BaseRig(b.ChaineCommune);
        EchangeCoffreFort Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, NullLogger<EchangeCoffreFort>.Instance);
        var (echange, catalogue) = (Echange(configuration), new CatalogueGreffes(commune, configuration));
        // Le document de chaque edition : celui de la GED, ou fabrique quand RIG_DEV ne le garde pas.
        await Copier(b, "SELECT TOP (0) * FROM dbo.GED_RIG", "v2.GED_RIG");
        var pieces = (await Lire(b.Greffe, $"SELECT DISTINCT DMNED_NUM_DOCUMENT_EDITION d FROM jeu.DemandeEditionV2 WHERE DMNED_NUM_DOCUMENT_EDITION <> '' AND DMNED_ID_DMNED IN (SELECT DCNED_ID_DMNED FROM jeuCfec.Lien WHERE DCNED_ID_CFEC IN ({string.Join(",", fichiers.SelectMany(f => f))}))")).Select(l => (string)l["d"]!).ToList();
        await Copier(b, $"SELECT * FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT IN ({string.Join(",", pieces.Select(p => $"'{p.Replace("'", "''")}'").DefaultIfEmpty("''"))})", "v2.GED_RIG");
        var fabriques = (await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.GED_RIG WHERE GDRG_FICHIER IS NULL AND GDRG_FICHIER_PDF IS NULL"))[0]["n"];
        await Lire(b.Greffe, "UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF = @p, GDRG_DATE_FICHIER_PDF = DATEADD(day, 1, GDRG_DATE_ARCHIVAGE) WHERE GDRG_FICHIER IS NULL AND GDRG_FICHIER_PDF IS NULL", ("@p", PdfFabrique));
        // Le sceau des copies conformes, comme l'import le reprend : sans lui, une ordonnance a joindre en copie conforme ne part pas.
        await Copier(b, "SELECT * FROM dbo.ELEMENT_FUSION", "jeu.ElementFusionV2");
        await Copier(b, "SELECT * FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT IN (SELECT ELMFS_NUM_DOCUMENT FROM dbo.ELEMENT_FUSION)", "v2.GED_RIG");

        await cocher(fichiers[0]);
        exiger(await TourAsync(Echange(Configuration()), catalogue) == "" && (await depots()).Count == 0, "éteint par défaut : des éditions cochées ne deviennent rien");

        var recu = 0;
        string Recu(string type) => Path.Combine(reception, DepotsInpi.NomExtelia(nous.CodeClient, nous.CodeAbonne, 900000 + ++recu, DateTime.Now, type, -1, "CFEC", "xml"));
        static string Texte(object? v) => System.Security.SecurityElement.Escape(Convert.ToString(v, CultureInfo.InvariantCulture)) ?? "";
        string Entete(string racine, string corps) => $"<?xml version=\"1.0\" encoding=\"utf-8\"?><{racine} xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><version>V2017.01</version><emetteur>{PlateformeCfec}</emetteur><destinataire>{nous.CodeClient}{nous.CodeAbonne}</destinataire>"
            + $"<dateHeureGenerationXml>{DateTime.Now:yyyy-MM-ddTHH:mm:ss}</dateHeureGenerationXml>{corps}</{racine}>";
        Task CompteRendu(string fichier, DateTime le, string etat, string erreurs = "") => File.WriteAllTextAsync(Recu("CTFIC"), Entete("FW_CTFIC", $"<nomFichierRecu>{fichier}</nomFichierRecu><dateHeureFichierRecu>{le:yyyy-MM-ddTHH:mm:ss}</dateHeureFichierRecu><etatTraitementFichier>{etat}</etatTraitementFichier>{erreurs}"));
        async Task<List<string>> NouveauxMessages(Func<Task> quoi) { var n = (await JournalAsync(b)).Count; await quoi(); return [.. (await JournalAsync(b)).Skip(n)]; }
        async Task Retours() { await TourAsync(echange, catalogue, "recevoir"); await TourAsync(echange, catalogue, "integrer"); }
        async Task<List<Dictionary<string, object?>>> Fichiers() => await Lire(b.Commune, "SELECT Id i, Nom n, Contenu c, Erreur x, Etat e, EtatCompteRendu ct FROM edi.FichierSortant WHERE CodeEdi = 'DEMAT_COFFRE_FORT' ORDER BY Id");

        // --- C. Deux fois le tour complet.
        for (var tour = 0; tour < fichiers.Count; tour++)
        {
            var ids = fichiers[tour];
            var quoi = $"circuit {tour + 1} ({ids.Count} dépôts)";
            await cocher(ids);
            var avantFichiers = (await Fichiers()).Count;
            var messages = await NouveauxMessages(() => TourAsync(echange, catalogue));
            var (faits, construits) = (await depots(), (await Fichiers()).Skip(avantFichiers).ToList());
            var valide = "";
            if (construits is [{ } f] && f["c"] is byte[] zip)
            {
                using var archive = new ZipArchive(new MemoryStream(zip));
                var technique = archive.Entries.Where(x => x.Name.Contains("TXMLTC", StringComparison.Ordinal)).ToList();
                var xml = technique.Count == 1 ? MessagesExtelia.Octets(technique[0]) : [];
                valide = technique.Count != 1 ? "pas de fichier technique" : MessagesExtelia.Valider(xml, Path.Combine(Schemas, "EdiCoffreFort", "cfec_depot_documents.xsd")) ?? "";
                var nommees = xml.Length == 0 ? [] : MessagesExtelia.Lire(xml).SelectNodes("//fichierDocument")!.Cast<XmlNode>().Select(n => n.InnerText).ToList();
                if (valide == "" && (nommees.Count != ids.Count || nommees.Any(n => archive.GetEntry(n) is null) || archive.Entries.Count != ids.Count + 1)) valide = "les pièces de l'archive ne sont pas celles du XML";
                if (valide == "" && !File.Exists(Path.Combine(sortie, (string)f["n"]!))) valide = "l'archive n'est pas dans le dossier de sortie";
            }
            exiger(construits.Count == 1 && valide == "" && faits.Count == ids.Count && faits.All(l => (string)l["CFEC_ETAT"]! == "3" && l["CFEC_IDENTIFIANT_DEPOT"] is string), $"{quoi} : créés, réunis en un fichier conforme au schéma, pièces comprises, état « envoyé »{(valide == "" ? "" : " ; " + valide)}{(messages.Count == 0 ? "" : " ; journal : " + messages[0])}");
            if (construits.Count != 1) continue;
            await TourAsync(echange, catalogue);
            exiger((await Fichiers()).Count == avantFichiers + 1 && (await depots()).Count == ids.Count, $"{quoi} : un second passage ne crée ni n'envoie rien");

            // Le compte rendu, puis les vrais avis : seul le numero du depot est celui de la V3.
            var ici = ids.ToDictionary(id => id, id => faits.FirstOrDefault(l => (string?)l["EDITIONS"] == liens[id])?["CFEC_IDENTIFIANT_DEPOT"] as string);
            var avis = await Lire(edi, $"SELECT FLUENT_CODE_EDI c, FLUENT_RIG_ID r, FLUENT_FLUX x FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI IN ('DEMAT_COFFRE_FORT_AV', 'DEMAT_COFFRE_FORT_RE') AND FLUENT_CODE_GREFFE = @g AND FLUENT_RIG_ID IN ({string.Join(",", ids)}) AND FLUENT_DATE_CREATION >= '20260101' AND FLUENT_FLUX IS NOT NULL", ("@g", Greffe));
            messages = [];
            // L'ordre du jour : RIG v2 ecrit la meme date depuis le compte rendu et depuis l'avis d'envoi, le dernier lu l'emporte. Dates egales : le compte rendu est passe apres.
            var apresLAvis = ids.All(id => Equals(vrais[id]["CFEC_DATE_RECEPTION_CT"], vrais[id]["CFEC_DATE_RECEPTION_AR"]));
            async Task Pris()
            {
                await CompteRendu((string)construits[0]["n"]!, (DateTime)vrais[ids[0]]["CFEC_DATE_RECEPTION_AR"]!, "TC");
                messages.AddRange(await NouveauxMessages(Retours));
            }
            if (!apresLAvis) await Pris();
            async Task Avis(string code, string type, string racineXml, string noeud)
            {
                var corps = avis.Where(a => (string)a["c"]! == code && ici[(int)a["r"]!] is not null).Select(a => $"<{noeud}>" + Regex.Replace(MessagesExtelia.Lire((byte[])a["x"]!).DocumentElement!.InnerXml, "<identifiantDepot>[^<]*<", $"<identifiantDepot>{ici[(int)a["r"]!]}<") + $"</{noeud}>");
                await File.WriteAllTextAsync(Recu(type), Entete(racineXml, string.Concat(corps)));
                messages.AddRange(await NouveauxMessages(Retours));
            }
            await Avis(RetoursCoffreFort.CodeAvisEnvoi, "AVENV", "CFEC_AVIS_ENVOI", "avisEnvoi");
            if (apresLAvis) await Pris();
            await Avis(RetoursCoffreFort.CodeAvisReception, "AVREC", "CFEC_AVIS_RECEPTION", "avisReception");
            string[] suivies = ["CFEC_ETAT", "CFEC_DATE_RECEPTION_AR", "CFEC_DATE_RECEPTION_CT", "CFEC_DATE_DEPOT", "CFEC_DATE_ACCUSE_RECEPTION", "CFEC_DATE_LECTURE", "CFEC_ERREUR"];
            var suivis = await depots();
            var (justes, ecarts) = (0, new List<string>());
            foreach (var id in ids)
            {
                var v3 = suivis.FirstOrDefault(l => (string?)l["EDITIONS"] == liens[id]);
                var differents = v3 is null ? ["absent"] : suivies.Where(c => !Memes(vrais[id][c], v3[c])).Select(c => c[5..]).ToList();
                if (differents.Count == 0) justes++; else ecarts.Add($"{id} ({string.Join(", ", differents)})");
            }
            exiger(justes == ids.Count, $"{quoi} : compte rendu et {avis.Count} vrais avis intégrés, {justes}/{ids.Count} dépôts aux états et aux dates de DEMAT_CFEC{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(6)))}{(messages.Count == 0 ? "" : " ; journal : " + messages[0])}");
        }
        await TourAsync(echange, catalogue);
        var accuses = Directory.GetFiles(sortie, "*TARFICPCFEC.xml").Length;
        exiger(accuses == 2 * fichiers.Count, $"un accusé de réception par fichier d'avis, aucun pour un compte rendu ({accuses})");

        // --- D. Les refus. Trois depots repartent : un rejete par le compte rendu avec ses voisins remis en file, un refuse par le portail, un par le coffre.
        await cocher(fichiers[0].Take(3));
        await TourAsync(echange, catalogue);
        var trois = await depots();
        var rejet = (await Fichiers())[^1];
        var fautif = (string)trois[0]["CFEC_IDENTIFIANT_DEPOT"]!;
        await CompteRendu((string)rejet["n"]!, DateTime.Now, "RT", $"<fichierEnErreur><nomFichier>depot.xml</nomFichier><indexEnErreur><index>1</index><valeurIndex>{nous.CodeClient}{nous.CodeAbonne}-{fautif}</valeurIndex><erreur><rubriqueEnErreur>nomCoffreDestinataire</rubriqueEnErreur><codeErreur>Erreur fonctionnelle</codeErreur><libelleErreur>coffre fermé</libelleErreur></erreur></indexEnErreur></fichierEnErreur>");
        var dits = await NouveauxMessages(async () => { await Retours(); });
        var lus = await depots();
        exiger((string)lus[0]["CFEC_ETAT"]! == "9" && Equals(lus[0]["CFEC_ERREUR"], RetoursCoffreFort.RejetTotal) && lus.Skip(1).All(l => (string)l["CFEC_ETAT"]! == "3") && dits.Any(m => m.Contains("coffre fermé")),
            $"fichier rejeté : le dépôt en faute est rejeté, les deux autres attendent le fichier suivant (états {string.Join(",", lus.Select(l => l["CFEC_ETAT"]))}{(dits.Count == 0 ? "" : " ; " + dits[0])})");
        await TourAsync(echange, catalogue);
        var suivant = (await Fichiers())[^1];
        var repartis = Convert.ToInt32((await Lire(b.Commune, "SELECT COUNT(*) n FROM edi.FluxSortant WHERE IdFichier = @f", ("@f", suivant["i"])))[0]["n"], CultureInfo.InvariantCulture);
        exiger((int)suivant["i"]! > (int)rejet["i"]! && repartis == 2, $"les deux autres repartent, sans le fautif ({repartis})");
        string Refus(int i, string noeud, string corps, string racineXml) => Entete(racineXml, $"<{noeud}><referenceDepotGreffe><emetteurDepot>{nous.CodeClient}{nous.CodeAbonne}</emetteurDepot><identifiantDepot>{(i < 0 ? "999999999" : trois[i]["CFEC_IDENTIFIANT_DEPOT"])}</identifiantDepot></referenceDepotGreffe>{corps}</{noeud}>");
        await File.WriteAllTextAsync(Recu("AVENV"), Refus(1, "avisEnvoi", "<depotRejeteSes><dateHeureRejetEnvoi>2026-12-30T10:00:00</dateHeureRejetEnvoi><codeErreur>E1</codeErreur><libelleErreur>refusé</libelleErreur><detailErreur><rubriqueOuParametreEnErreur>NOM_AFF</rubriqueOuParametreEnErreur><libelleDetailErreur>trop long</libelleDetailErreur></detailErreur></depotRejeteSes>", "CFEC_AVIS_ENVOI"));
        await File.WriteAllTextAsync(Recu("AVREC"), Refus(2, "avisReception", "<depotRejeteCecurity><codeErreur>E2</codeErreur><libelleErreur>coffre plein</libelleErreur></depotRejeteCecurity>", "CFEC_AVIS_RECEPTION"));
        await File.WriteAllTextAsync(Recu("AVREC"), Refus(-1, "avisReception", "<depotRejeteCecurity><codeErreur>E3</codeErreur></depotRejeteCecurity>", "CFEC_AVIS_RECEPTION"));
        await File.WriteAllTextAsync(Recu("AVENV"), Entete("CFEC_AVIS_ENVOI", "<avisEnvoi><inconnu/></avisEnvoi>"));
        await CompteRendu("C0007A0031L999999D20260101H000000TDEDOCPCFEC.zip", DateTime.Now, "TC");
        dits = await NouveauxMessages(Retours);
        lus = await depots();
        exiger((string)lus[1]["CFEC_ETAT"]! == "9" && Equals(lus[1]["CFEC_ERREUR"], "Erreur : refusé\r\nDétail erreur : trop long") && (string)lus[2]["CFEC_ETAT"]! == "9" && Equals(lus[2]["CFEC_ERREUR"], "Erreur : coffre plein"),
            $"refus du portail et du coffre : état « rejeté » et leur motif sur le dépôt (états {string.Join(",", lus.Select(l => l["CFEC_ETAT"]))})");
        exiger(dits.Any(m => m.Contains("999999999")) && dits.Any(m => m.Contains("L999999D")) && dits.Any(m => m.Contains("Xsd", StringComparison.OrdinalIgnoreCase)), $"dépôt inconnu, fichier inconnu et avis hors schéma : dits au journal, rien d'écrit ({dits.Count} messages)");
        // Le meme fichier depose deux fois : pris une seule.
        var nombre = Convert.ToInt32((await Lire(b.Commune, "SELECT COUNT(*) n FROM edi.FluxEntrant WHERE CodeEdi LIKE 'DEMAT_COFFRE_FORT%'"))[0]["n"], CultureInfo.InvariantCulture);
        var dernier = (byte[])(await Lire(b.Commune, "SELECT TOP (1) Contenu c FROM edi.FichierEntrant WHERE CodeEdi = 'DEMAT_COFFRE_FORT_RE' AND Contenu IS NOT NULL ORDER BY Id DESC"))[0]["c"]!;
        await File.WriteAllBytesAsync(Recu("AVREC"), dernier);
        await Retours();
        exiger(Convert.ToInt32((await Lire(b.Commune, "SELECT COUNT(*) n FROM edi.FluxEntrant WHERE CodeEdi LIKE 'DEMAT_COFFRE_FORT%'"))[0]["n"], CultureInfo.InvariantCulture) == nombre, "un avis déjà reçu, déposé une seconde fois, n'est pas repris");
        Console.WriteLine($"INFO  : coffre-fort, {pieces.Count} documents joints, dont {fabriques} fabriqués (RIG_DEV ne garde plus leur contenu)");
    }
}
