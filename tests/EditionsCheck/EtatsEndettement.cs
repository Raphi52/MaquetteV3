using System.Globalization;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

// LE REGISTRE DES RÉQUISITIONS (RRME) ET LES STATISTIQUES DES NANTISSEMENTS (STATNANTI) CONTRE RIG v2 (lot 8 du plan-502d009e, 30/12/2026 ; FluxEtatEndettement.cs).
// Une base jetable reçoit de RIG_DEV, sous les noms de la V3, ce que les deux lectures demandent. Puis, sur les MÊMES périodes :
//   1. les statistiques de 2009 et de 2010 = les requêtes de ULT_CALSTATEND.cls jouées sur RIG_DEV, chiffre par chiffre, puis = le XML et le document que RIG v2 a rangés
//      (demandes d'édition 4450641 et 4450640) ;
//   2. le registre de mars 2010 = la requête de RRME et ses cinq champs, ligne à ligne ; celui de janvier 2026 = les états d'aujourd'hui, que RRME ne voit plus.
// Les trois écarts voulus (le dernier jour, le total des états, les états d'après 2022) sont mesurés, et non tolérés. « --etats-endettement » : cette section seule.
// L'état d'un débiteur, néant et à plusieurs types, se compare à RIG v2 dans Inscriptions.cs (LOT2_ETAT_END_RSM).
internal static partial class Programme
{
    private static async Task<List<object?[]>> LignesV2Async(SqlConnection cn, string sql, params (string, object)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        var lignes = new List<object?[]>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var l = new object[r.FieldCount];
            r.GetValues(l);
            lignes.Add([.. l.Select(v => v is DBNull ? null : v)]);
        }
        return lignes;
    }

    private static async Task EtatsEndettementAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        var dossier = Path.Combine(sortie, "etats-endettement");
        Directory.CreateDirectory(dossier);
        await using var jetable = await BaseJetable.CreerAsync("EtatsEndettement");
        await using var cn = new SqlConnection(jetable.Connexion);
        await cn.OpenAsync();
        await PreparerEtatsEndettementAsync(v3, v2, cn);

        using var word = new LecteurWord();
        foreach (var (annee, edition) in new[] { (2009, 4450641), (2010, 4450640) }) await StatistiquesContreV2Async(v3, v2, cn, word, annee, edition, dossier);
        await RegistreContreV2Async(v2, cn);
        await RegistreDAujourdhuiAsync(v2, cn);
        await DocumentRegistreAsync(cn, word, dossier);
        Console.WriteLine($"INFO  : documents dans {dossier}");
    }

    private static async Task PreparerEtatsEndettementAsync(SqlConnection v3, SqlConnection v2, SqlConnection cn)
    {
        foreach (var schema in new[] { "v2", "soc", "rcs", "ref", "fac", "edi" }) await SqlAsync(cn, $"CREATE SCHEMA {schema}");
        const string itreu = "LGEDT_CODE_MODELE_DOC LIKE 'ITREU[_]%[_]___' AND LGEDT_DATE_EDT >= '20090101' AND LGEDT_DATE_EDT < '20110101'";
        const string itreuDuMois = "LGEDT_CODE_MODELE_DOC = 'ITREU_1_IMP' AND LGEDT_DATE_EDT >= '20100301' AND LGEDT_DATE_EDT < '20100401'";
        const string nouveaux = "DMNED_CODE_PROCESSUS = 'ETAT_ENDETTEMENT' AND DMNED_CODE_ENTITE_SOURCE = 'CMD_ETAT_END'";
        const string demandes = $"SELECT LGEDT_ID_DMND FROM dbo.LIGNE_EDITION WHERE {itreuDuMois} UNION SELECT DMNED_ID_DMND FROM dbo.DEMANDE_EDITION WHERE {nouveaux} AND DMNED_DATE_CREATION >= '20260101' AND DMNED_DATE_CREATION < '20260201'";
        const string avecAffaire = $"DMND_ID_DMND IN ({demandes}) OR DMND_ID_AFFRE IN (SELECT DMND_ID_AFFRE FROM dbo.DEMANDE WHERE DMND_ID_AFFRE <> 0 AND DMND_ID_DMND IN ({demandes}))";
        const string numeros = $"SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE {avecAffaire}";
        (string Table, string Requete)[] tables =
        [
            ("rcs.Surete", "SELECT INEDT_ID_INSCR AS Id, INEDT_TYPE_INSCRIPTION AS TypeSurete, INEDT_DATE_INSCRIPTION AS DateInscription FROM dbo.INSCRIPTION"),
            // Mentions et radiations sont des formalités de la sûreté : des numéros distincts (pairs, impairs), comme l'import en donne.
            ("rcs.FormaliteSurete", "SELECT MNMRG_ID_MNMRG * 2 AS Id, MNMRG_ID_INSCR AS IdSurete, N'Mention' AS Nature, MNMRG_DATE AS DateEffet FROM dbo.MENTION_MARGINALE UNION ALL SELECT RDTTL_ID_RDTTL * 2 + 1, RDTTL_ID_INSCR, N'Radiation', RDTTL_DATE_RADIATION FROM dbo.RADIATION_TOTALE"),
            ("rcs.ActeSurete", "SELECT ACEND_ID_ACEND AS Id, ACEND_ID_INSCR AS IdSurete, CASE WHEN ACEND_ID_RDTTL > 0 THEN ACEND_ID_RDTTL * 2 + 1 WHEN ACEND_ID_MNMRG > 0 THEN ACEND_ID_MNMRG * 2 END AS IdFormalite, ACEND_CODE_ACTE_END AS TypeActe FROM dbo.ACTE_ENDETTEMENT"),
            ("rcs.CommandeEtatSurete", "SELECT CMDEND_ID_CMDEND AS Id, CMDEND_ID_DMND AS IdDemande, CMDEND_ID_ENTRP AS IdIdentite, CMDEND_ID_DBEND AS IdPartieSurete, CMDEND_TYPE_INS_CMND AS TypesSurete, CMDEND_NUM_ENR_BTEAU AS NumeroNavire FROM dbo.COMMANDE_ETAT_ENDETTEMENT"),
            ("rcs.PartieSureteNommee", "SELECT DBEND_ID_DBEND AS Id, DBEND_DENOMINATION AS Denomination, DBEND_DESIGNATION AS Designation FROM dbo.DEBITEUR_END WHERE DBEND_ID_DBEND IN (SELECT CMDEND_ID_DBEND FROM dbo.COMMANDE_ETAT_ENDETTEMENT)"),
            // fix-ok: la désignation va entière dans Denomination, comme l'import (ReglesPersonnes.cs) : le nom de jeune fille n'est que là.
            ("rcs.Identite", $"SELECT ENTRP_ID_RPRTR AS Id, ENTRP_CIVILITE AS Civilite, ENTRP_DESIGNATION AS Denomination, ENTRP_PATRONYME AS Patronyme, ENTRP_NOM_USAGE AS NomUsage, ENTRP_PRENOM AS Prenom FROM dbo.ENTREPRISE WHERE ENTRP_ID_RPRTR IN (SELECT DMND_ID_AUTRE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({demandes}) UNION SELECT CMDEND_ID_ENTRP FROM dbo.COMMANDE_ETAT_ENDETTEMENT WHERE CMDEND_ID_DMND IN ({demandes}))"),
            ("rcs.Navire", "SELECT BTEAU_ID_BTEAU AS Id, BTEAU_NOM AS Nom, BTEAU_ABREGE AS Abrege, BTEAU_NUM_ENREGISTREMENT AS NumeroEnregistrement FROM dbo.BATEAU"),
            ("fac.ClientNomme", $"SELECT CLIEN_ID_CLIEN AS Id, CLIEN_NOM AS Nom FROM dbo.CLIENT WHERE CLIEN_ID_CLIEN IN (SELECT X_EXPRM_ID_CLIEN FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND IN ({demandes}))"),
            ("v2.EXPRIMER", $"SELECT X_EXPRM_ID_DMND, X_EXPRM_ID_CLIEN FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND IN ({demandes})"),
            ("edi.LigneEdition", $"SELECT LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC, LGEDT_DATE_EDT, LGEDT_ID_INFDS FROM dbo.LIGNE_EDITION WHERE {itreu}"),
            ("edi.SelectionDeLigne", $"SELECT X_SLCTN_ID_X_SLCTN AS Ordre, X_SLCTN_ID_LGEDT AS IdLigne, RTRIM(X_SLCTN_TYPE) AS Type FROM dbo.PRECISER_SELECTION WHERE X_SLCTN_TYPE <> 'ADRESSE' AND X_SLCTN_ID_LGEDT IN (SELECT LGEDT_ID_LGEDT FROM dbo.LIGNE_EDITION WHERE {itreu})"),
            ("edi.Edition", $"SELECT DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_CODE_PROCESSUS, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_DATE_CREATION, DMNED_ID_INFDS, DMNED_DESIGNATION_DESTINATAIRE, DMNED_LIBELLE_SOURCE, DMNED_PARAMETRE_GENERATION FROM dbo.DEMANDE_EDITION WHERE {nouveaux}"),
            ("edi.DestinataireEdition", $"SELECT INFDS_ID_INFDS, INFDS_NOM_DESTINATAIRE FROM dbo.INFO_DESTINATAIRE WHERE INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM dbo.LIGNE_EDITION WHERE {itreuDuMois} UNION SELECT DMNED_ID_INFDS FROM dbo.DEMANDE_EDITION WHERE {nouveaux})"),
            ("fac.LigneFacture", $"SELECT ARTUT_ID_ARTUT AS Id, ARTUT_NUM_DEMANDE AS NumeroDemande, ARTUT_LIBELLE AS Libelle FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE IN ({numeros})"),
            ("fac.Facture", $"SELECT FACTU_NUMERO_FACTURE AS NumeroFacture, FACTU_NUM_DEMANDE AS NumeroDemande FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE IN ({numeros})"),
        ];
        foreach (var (table, requete) in tables) await RecopierAsync(v2, requete, cn, table);
        // Les types choisis pour un etat sont une liste sur sa ligne dans la V3 (import : PRECISER_SELECTION).
        await SqlAsync(cn, "ALTER TABLE edi.LigneEdition ADD Selection nvarchar(1000) NULL");
        await SqlAsync(cn, "UPDATE l SET Selection = c.Types FROM edi.LigneEdition AS l JOIN (SELECT IdLigne, STRING_AGG(Type, ',') WITHIN GROUP (ORDER BY Ordre) AS Types FROM edi.SelectionDeLigne GROUP BY IdLigne) AS c ON c.IdLigne = l.Id");
        await RecopierDemandesAsync(v2, cn, avecAffaire);
        // Le client de la demande est une colonne de rcs.Demande dans la V3 (import : EXPRIMER).
        await SqlAsync(cn, "IF COL_LENGTH('rcs.DemandeLiee', 'IdClient') IS NULL ALTER TABLE rcs.DemandeLiee ADD IdClient int NULL");
        await SqlAsync(cn, "UPDATE d SET IdClient = e.X_EXPRM_ID_CLIEN FROM rcs.DemandeLiee AS d JOIN v2.EXPRIMER AS e ON e.X_EXPRM_ID_DMND = d.Id");
        foreach (var table in new[] { "ref.FormeJuridique", "ref.TypeVoie", "ref.Pays", "ref.Civilite", "ref.Greffe", "ref.TypeGreffe", "ref.InformationGreffe", "rcs.TypeDemande", "soc.Reglage", "edi.ElementFusion" })
            await RecopierAsync(v3, $"SELECT * FROM {table}", cn, table);
        await RecopierAsync(v3, "SELECT * FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT IN (SELECT NumeroDocument FROM edi.ElementFusion)", cn, "v2.GED_RIG");
        await SqlAsync(cn, "CREATE TABLE edi.ModeleLotUn (Id int IDENTITY, Code nvarchar(40), Version int, Fichier nvarchar(260), Contenu varbinary(max), Empreinte binary(32), ReprisLe datetime2 DEFAULT SYSDATETIME(), Origine nvarchar(260) NULL)");
        foreach (var index in new[] { "rcs.FormaliteSurete (IdSurete)", "rcs.ActeSurete (IdFormalite)", "rcs.ActeSurete (IdSurete)", "rcs.Surete (Id)", "edi.LigneEdition (IdDemande)", "rcs.CommandeEtatSurete (Id)" })
            await SqlAsync(cn, $"CREATE INDEX IX_{index.GetHashCode(StringComparison.Ordinal) & 0xFFFFFF:X} ON {index}");
    }

    // ------------------------------------------------------------------------------------------------------------- 1. LES STATISTIQUES

    /// <summary>Le calcul de RIG v2, ses requêtes (ULT_CALSTATEND.cls) telles quelles sur RIG_DEV : la rubrique et le type → le nombre.</summary>
    private static async Task<SortedDictionary<string, int>> CalculV2Async(SqlConnection v2, DateTime du, DateTime au)
    {
        var c = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Plus(string rubrique, string type, int n) => c[$"{rubrique} {type}"] = c.GetValueOrDefault($"{rubrique} {type}") + n;
        async Task Lire(string rubrique, string sql, DateTime d, DateTime f)
        {
            foreach (var l in await LignesV2Async(v2, sql, ("@min", d), ("@max", f))) Plus(rubrique, l[0]!.ToString()!.Trim(), (int)l[1]!);
        }
        const string radiations = "FROM INSCRIPTION INNER JOIN RADIATION_TOTALE ON INSCRIPTION.INEDT_ID_INSCR = RADIATION_TOTALE.RDTTL_ID_INSCR";
        const string periode = "WHERE RADIATION_TOTALE.RDTTL_DATE_RADIATION >= @min AND RADIATION_TOTALE.RDTTL_DATE_RADIATION <= @max";
        const string inscriptions = "select inedt_type_inscription, count(*) as nb from inscription where inedt_date_inscription >= @min and inedt_date_inscription <= @max group by inedt_type_inscription";
        await Lire("inscriptions", inscriptions, du, au);
        await Lire("un an avant", inscriptions, du.AddYears(-1), au.AddYears(-1));
        await Lire("mentions", "select inedt_type_inscription, count(*) as nb from mention_marginale inner join inscription on mnmrg_id_inscr = inedt_id_inscr where inedt_date_inscription >= @min and inedt_date_inscription <= @max group by inedt_type_inscription", du, au);
        await Lire("radiations", $"SELECT INSCRIPTION.INEDT_TYPE_INSCRIPTION, COUNT(INSCRIPTION.INEDT_TYPE_INSCRIPTION) {radiations} LEFT OUTER JOIN ACTE_ENDETTEMENT ON RADIATION_TOTALE.RDTTL_ID_RDTTL = ACTE_ENDETTEMENT.ACEND_ID_RDTTL {periode} GROUP BY INSCRIPTION.INEDT_TYPE_INSCRIPTION", du, au);
        await Lire("radiations un an avant", $"SELECT INSCRIPTION.INEDT_TYPE_INSCRIPTION, COUNT(INSCRIPTION.INEDT_TYPE_INSCRIPTION) {radiations} LEFT OUTER JOIN ACTE_ENDETTEMENT ON INSCRIPTION.INEDT_ID_INSCR = ACTE_ENDETTEMENT.ACEND_ID_INSCR {periode} GROUP BY INSCRIPTION.INEDT_TYPE_INSCRIPTION", du.AddYears(-1), au.AddYears(-1));
        foreach (var l in await LignesV2Async(v2, $"SELECT INSCRIPTION.INEDT_TYPE_INSCRIPTION, ACTE_ENDETTEMENT.ACEND_CODE_ACTE_END, COUNT(INSCRIPTION.INEDT_TYPE_INSCRIPTION) {radiations} INNER JOIN ACTE_ENDETTEMENT ON RADIATION_TOTALE.RDTTL_ID_RDTTL = ACTE_ENDETTEMENT.ACEND_ID_RDTTL {periode} GROUP BY INSCRIPTION.INEDT_TYPE_INSCRIPTION, ACTE_ENDETTEMENT.ACEND_CODE_ACTE_END", ("@min", du), ("@max", au)))
            Plus(l[1]?.ToString()?.Trim() is "SSP" or "ANT" or "JGT" or "ORD" or "ARR" ? l[1]!.ToString()!.Trim() : "DIV", l[0]!.ToString()!.Trim(), (int)l[2]!);
        const string etats = "from ligne_edition left outer join preciser_selection on lgedt_id_lgedt = x_slctn_id_lgedt where lgedt_code_modele_doc like 'ITREU[_]%[_]___' and not x_slctn_type='ADRESSE' and lgedt_date_edt >= @min and lgedt_date_edt <= @max";
        foreach (var g in (await LignesV2Async(v2, $"select lgedt_id_lgedt, x_slctn_type {etats} and x_slctn_type <> 'Y' and x_slctn_type <> 'H'", ("@min", du), ("@max", au))).GroupBy(l => (int)l[0]!))
            if (g.Count() == 14) Plus("états", EtatsEndettement.Complet, 1);
            else foreach (var l in g) Plus("états", l[1]!.ToString()!.Trim(), 1);
        await Lire("états", $"select x_slctn_type, count(*) {etats} and (x_slctn_type = 'Y' or x_slctn_type = 'H') group by x_slctn_type", du, au);
        return c;
    }

    private static SortedDictionary<string, int> EnComptes(EtatsEndettement.Statistiques s)
    {
        var c = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (rubrique, compte) in new[] { ("inscriptions", s.Inscriptions), ("un an avant", s.UnAnAvant), ("mentions", s.Mentions), ("radiations", s.Radiations), ("radiations un an avant", s.RadiationsUnAnAvant), ("états", s.EtatsDelivres) }
            .Concat(EtatsEndettement.Actes.Select(a => (a, s.RadiationsParActe[a]))))
            foreach (var (type, n) in compte) c[$"{rubrique} {type}"] = n;
        return c;
    }

    private static async Task StatistiquesContreV2Async(SqlConnection v3, SqlConnection v2, SqlConnection cn, LecteurWord word, int annee, int edition, string dossier)
    {
        var (du, au) = (new DateTime(annee, 1, 1), new DateTime(annee, 12, 31));
        var attendu = await CalculV2Async(v2, du, au);
        var s = await EtatsEndettement.StatistiquesAsync(cn, du, au, default, borneV2: true);
        var lu = EnComptes(s);
        var ecarts = attendu.Keys.Union(lu.Keys).Where(k => attendu.GetValueOrDefault(k) != lu.GetValueOrDefault(k)).Select(k => $"{k} : {lu.GetValueOrDefault(k)} au lieu de {attendu.GetValueOrDefault(k)}").ToList();
        Exiger(attendu.Count > 60 && ecarts.Count == 0, $"statistiques {annee} : les {attendu.Count} chiffres des requêtes de RIG v2{(ecarts.Count == 0 ? "" : " -- " + string.Join(" ; ", ecarts.Take(10)))}");

        // Le dernier jour : RIG v2 s'arrête à minuit, l'écran compte la journée. L'écart est exactement ce que RIG_DEV a édité ce jour-là.
        var entier = await EtatsEndettement.StatistiquesAsync(cn, du, au, default);
        var perdues = await LignesV2Async(v2, "SELECT l.LGEDT_ID_LGEDT, p.X_SLCTN_TYPE FROM dbo.LIGNE_EDITION AS l JOIN dbo.PRECISER_SELECTION AS p ON p.X_SLCTN_ID_LGEDT = l.LGEDT_ID_LGEDT WHERE l.LGEDT_CODE_MODELE_DOC LIKE 'ITREU[_]%[_]___' AND p.X_SLCTN_TYPE <> 'ADRESSE' AND l.LGEDT_DATE_EDT > @j AND l.LGEDT_DATE_EDT < DATEADD(day, 1, @j)", ("@j", au));
        var unites = perdues.GroupBy(l => (int)l[0]!).Sum(g => g.Count(l => l[1]!.ToString()!.Trim() is "Y" or "H") + (g.Count(l => l[1]!.ToString()!.Trim() is not ("Y" or "H")) is var n && n == 14 ? 1 : n));
        Exiger(unites > 0 && entier.EtatsDelivres.Total - s.EtatsDelivres.Total == unites && entier.Inscriptions.Total == s.Inscriptions.Total,
            $"statistiques {annee} : le 31/12 compté en entier ajoute {entier.EtatsDelivres.Total - s.EtatsDelivres.Total} état(s) délivré(s), les {unites} que RIG v2 perd ce jour-là");

        // Le XML et le document que RIG v2 a rangés.
        if (await FluxV2Async(v2, edition) is not { } fluxV2) { Exiger(false, $"statistiques {annee} : RIG_DEV porte le XML {edition}"); return; }
        var e = await MoteurModelesHtml.EditionAsync(v2, edition, default, "dbo");
        var fluxV3 = EtatsEndettement.Document(s, e?.IdDemande);
        fluxV2.Save(Path.Combine(dossier, $"statistiques-{annee}-v2.xml"));
        fluxV3.Save(Path.Combine(dossier, $"statistiques-{annee}-v3.xml"));
        var (v2Lu, v3Lu) = (Arbre(fluxV2), Arbre(fluxV3));
        // Les quatre champs que RIG v2 n'arrive pas à calculer : il y laisse 0 ou vide (constaté ici, sur son propre document), la V3 écrit le nombre que ses requêtes rendent.
        string Champ(Dictionary<string, string> arbre, string libelle) => arbre.Single(p => p.Key.EndsWith($"[{libelle}] #1", StringComparison.Ordinal)).Value;
        var avantTotal = attendu.Where(p => p.Key.StartsWith("un an avant ", StringComparison.Ordinal)).Sum(p => p.Value);
        var etatsTotal = attendu.Where(p => p.Key.StartsWith("états ", StringComparison.Ordinal)).Sum(p => p.Value);
        var inscriptionsTotal = attendu.Where(p => p.Key.StartsWith("inscriptions ", StringComparison.Ordinal)).Sum(p => p.Value);
        (string Champ, string V2, string V3)[] corriges = [("Reference J", "0", attendu["un an avant J"].ToString(CultureInfo.InvariantCulture)), ("Reference totale", "0", avantTotal.ToString(CultureInfo.InvariantCulture)),
            ("Evolution totale", "", EtatsEndettement.Evolution(inscriptionsTotal, avantTotal)), ("Etat totale", "0", etatsTotal.ToString(CultureInfo.InvariantCulture))];
        foreach (var c in corriges)
            Exiger(Champ(v2Lu, c.Champ) == c.V2 && Champ(v3Lu, c.Champ) == c.V3 && c.V3 != c.V2, $"statistiques {annee} : « {c.Champ} », « {c.V2} » dans le document de RIG v2, vaut {Champ(v3Lu, c.Champ)} dans la V3, le compte de ses propres requêtes ({c.V3})");
        var champs = v2Lu.Keys.Union(v3Lu.Keys).Where(k => v2Lu.GetValueOrDefault(k) != v3Lu.GetValueOrDefault(k) && !corriges.Any(c => k.EndsWith($"[{c.Champ}] #1", StringComparison.Ordinal))).Select(k => $"{k} : V2 {(v2Lu.TryGetValue(k, out var a) ? $"« {a} »" : "absent")}, V3 {(v3Lu.TryGetValue(k, out var b) ? $"« {b} »" : "absent")}").ToList();
        Exiger(champs.Count == 0, $"statistiques {annee} : XML de la V3 = XML de RIG v2, {v2Lu.Count} champs, ces {corriges.Length} mis à part{(champs.Count == 0 ? "" : $" -- {champs.Count} écart(s) : " + string.Join(" ; ", champs.Take(12)))}");
        // Le document : le même que celui de RIG v2, ces quatre champs remis à ce qu'il a imprimé.
        foreach (var c in corriges) fluxV3.SelectSingleNode($"//ULT[@LIBELLE='{c.Champ}']/@VALEUR")!.Value = c.V2;
        await DocumentStatistiquesContreV2Async(v3, v2, word, annee, edition, e, fluxV3, dossier);
    }

    private static async Task DocumentStatistiquesContreV2Async(SqlConnection v3, SqlConnection v2, LecteurWord word, int annee, int edition, MoteurModelesHtml.Edition? e, XmlDocument flux, string dossier)
    {
        if (e?.NumeroDocument is not { } numero || await DocumentV2Async(v2, numero) is not { } docV2) { Exiger(false, $"statistiques {annee} : RIG_DEV porte le document {edition}"); return; }
        if (await MoteurModelesHtml.ModeleAsync(v3, e.Maquette, default) is not { } m) { Exiger(false, $"statistiques {annee} : la V3 porte le modèle {e.Maquette}"); return; }
        var rendu = MoteurModelesHtml.Fabriquer(m, flux, await MoteurModelesHtml.ContexteAsync(v3, e, await DateDocumentV2Async(v2, numero), default));
        await File.WriteAllBytesAsync(Path.Combine(dossier, $"statistiques-{annee}-v2.doc"), docV2);
        await File.WriteAllBytesAsync(Path.Combine(dossier, $"statistiques-{annee}-v3.doc"), rendu.Octets);
        if (word.Lire(docV2, ".doc") is not { } texteV2 || word.Lire(rendu.Octets, ".doc") is not { } texteV3) { Exiger(false, $"statistiques {annee} : Word lit les deux documents"); return; }
        var (manquent, deTrop, mots) = Ecarts(texteV2.SelectMany(Mots), texteV3.SelectMany(Mots));
        Exiger(mots > 100 && manquent.Count + deTrop.Count == 0, $"statistiques {annee} : document de la V3 = document de RIG v2 mot à mot ({mots} mots){(manquent.Count + deTrop.Count == 0 ? "" : $" -- manquent {string.Join(", ", manquent.Take(12))} ; en trop {string.Join(", ", deTrop.Take(12))}")}");
    }

    // ------------------------------------------------------------------------------------------------------------- 2. LE REGISTRE

    private static string Serre(string? s) => string.Join(' ', Mots(s ?? ""));

    private static async Task RegistreContreV2Async(SqlConnection v2, SqlConnection cn)
    {
        var (du, au) = (new DateTime(2010, 3, 1), new DateTime(2010, 3, 31));
        // RRME et ses champs : 7DEBITEUR, 7CLIENT, 7ARTICLE, 7NUMFACT.
        var v2Lu = (await LignesV2Async(v2, """
            SELECT l.LGEDT_ID_LGEDT, l.LGEDT_DATE_EDT, d.DMND_NUM_DEMANDE,
                   CASE WHEN ISNULL(e.ENTRP_PATRONYME, '') = '' THEN e.ENTRP_DESIGNATION ELSE CONCAT(e.ENTRP_CIVILITE, ' ', e.ENTRP_DESIGNATION) END,
                   COALESCE((SELECT TOP (1) c.CLIEN_NOM FROM dbo.EXPRIMER AS x JOIN dbo.CLIENT AS c ON c.CLIEN_ID_CLIEN = x.X_EXPRM_ID_CLIEN WHERE x.X_EXPRM_ID_DMND = d.DMND_ID_DMND), i.INFDS_NOM_DESTINATAIRE),
                   (SELECT STRING_AGG(CONVERT(nvarchar(max), a.ARTUT_LIBELLE), '|') WITHIN GROUP (ORDER BY a.ARTUT_ID_ARTUT) FROM dbo.ARTICLE_UTILISE AS a WHERE a.ARTUT_NUM_DEMANDE = d.DMND_NUM_DEMANDE),
                   COALESCE((SELECT MIN(f.FACTU_NUMERO_FACTURE) FROM dbo.FACTURE AS f WHERE f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE),
                            (SELECT MIN(f.FACTU_NUMERO_FACTURE) FROM dbo.FACTURE AS f JOIN dbo.DEMANDE AS o ON o.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE WHERE o.DMND_ID_AFFRE = d.DMND_ID_AFFRE AND d.DMND_ID_AFFRE <> 0))
            FROM dbo.LIGNE_EDITION AS l JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = l.LGEDT_ID_DMND LEFT JOIN dbo.ENTREPRISE AS e ON e.ENTRP_ID_RPRTR = d.DMND_ID_AUTRE LEFT JOIN dbo.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS
            WHERE l.LGEDT_CODE_MODELE_DOC = 'ITREU_1_IMP' AND l.LGEDT_DATE_EDT >= @du AND l.LGEDT_DATE_EDT <= @au ORDER BY l.LGEDT_DATE_EDT
            """, ("@du", du), ("@au", au))).ToDictionary(l => $"L{l[0]}", l => l);
        var v3Lu = await EtatsEndettement.RegistreAsync(cn, du, au, default, borneV2: true);
        Exiger(v2Lu.Count > 100 && v3Lu.Select(e => e.Cle).Order().SequenceEqual(v2Lu.Keys.Order()) && v3Lu.Select(e => e.Le).SequenceEqual(v3Lu.Select(e => e.Le).Order()),
            $"registre de mars 2010 : les {v2Lu.Count} lignes de la requête de RRME, au plus ancien d'abord ({v3Lu.Count} dans la V3)");
        foreach (var (champ, i, valeur) in new (string, int, Func<EtatsEndettement.Etat, string>)[] { ("N° de demande", 2, e => e.Demande), ("débiteur", 3, e => e.Debiteur), ("client", 4, e => e.Client), ("article", 5, e => e.Article), ("facture", 6, e => e.Facture) })
        {
            var ecarts = v3Lu.Where(e => v2Lu.TryGetValue(e.Cle, out var l) && Serre(l[i]?.ToString()) != Serre(valeur(e))).Select(e => $"{e.Demande} : « {Court(valeur(e))} » au lieu de « {Court(v2Lu[e.Cle][i]?.ToString() ?? "")} »").ToList();
            var remplies = v3Lu.Count(e => valeur(e).Length > 0);
            Exiger(ecarts.Count == 0 && remplies > 0, $"registre de mars 2010 : {champ}, {remplies} rempli(s) sur {v3Lu.Count}{(ecarts.Count == 0 ? "" : $" -- {ecarts.Count} écart(s) : " + string.Join(" ; ", ecarts.Take(8)))}");
        }
    }

    /// <summary>Janvier 2026 : RRME ne rend plus rien (plus d'ITREU depuis 2023) ; la V3 rend une ligne par commande d'état, à sa première édition.</summary>
    private static async Task RegistreDAujourdhuiAsync(SqlConnection v2, SqlConnection cn)
    {
        var (du, au) = (new DateTime(2026, 1, 1), new DateTime(2026, 1, 31));
        var rrme = (int)(await ScalaireAsync(v2, "SELECT COUNT(*) FROM dbo.LIGNE_EDITION WHERE LGEDT_CODE_MODELE_DOC = 'ITREU_1_IMP' AND LGEDT_DATE_EDT >= '20260101' AND LGEDT_DATE_EDT < '20260201'"))!;
        var attendu = (await LignesV2Async(v2, """
            SELECT s.Source, COALESCE(NULLIF((SELECT TOP (1) DMNED_LIBELLE_SOURCE FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_PROCESSUS = 'ETAT_ENDETTEMENT' AND DMNED_VALEUR_ID_SOURCE = s.Source ORDER BY DMNED_ID_DMNED), ''), '') FROM
            (SELECT DMNED_VALEUR_ID_SOURCE AS Source, MIN(DMNED_DATE_CREATION) AS Le FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_PROCESSUS = 'ETAT_ENDETTEMENT' AND DMNED_CODE_ENTITE_SOURCE = 'CMD_ETAT_END' GROUP BY DMNED_VALEUR_ID_SOURCE) AS s
            WHERE s.Le >= '20260101' AND s.Le < '20260201'
            """)).ToDictionary(l => $"C{l[0]}", l => l[1]!.ToString()!);
        var lu = await EtatsEndettement.RegistreAsync(cn, du, au, default);
        Exiger(rrme == 0 && attendu.Count > 100 && lu.Select(e => e.Cle).Order().SequenceEqual(attendu.Keys.Order()), $"registre de janvier 2026 : {lu.Count} états, les {attendu.Count} commandes éditées ce mois-là ; la requête de RIG v2 en rend {rrme}");
        var sansNom = lu.Where(e => e.Debiteur.Length == 0).Select(e => e.Demande).ToList();
        Exiger(sansNom.Count == 0, $"registre de janvier 2026 : chaque état nomme son débiteur{(sansNom.Count == 0 ? "" : $" -- {sansNom.Count} sans nom : {string.Join(", ", sansNom.Take(5))}")}");
        var autres = lu.Where(e => attendu.GetValueOrDefault(e.Cle) is { Length: > 0 } nom && !Mots(nom.ToUpperInvariant()).Order().Intersect(Mots(e.Debiteur.ToUpperInvariant())).Any()).Select(e => $"{e.Demande} : « {Court(e.Debiteur)} » au lieu de « {Court(attendu[e.Cle])} »").ToList();
        Exiger(autres.Count == 0, $"registre de janvier 2026 : le débiteur est celui de l'édition de RIG v2{(autres.Count == 0 ? "" : $" -- {autres.Count} écart(s) : " + string.Join(" ; ", autres.Take(4)))}");
        var types = lu.Count(e => e.Descriptif.Length > 0);
        Exiger(types == lu.Count, $"registre de janvier 2026 : ce que couvre l'état est dit en clair sur {types} ligne(s) sur {lu.Count}");
        var s = await EtatsEndettement.StatistiquesAsync(cn, du, au, default);
        var unites = lu.Sum(e => EcritureDocumentsRequi.EstTout(e.Types) ? 1 : e.Types.Count);
        Exiger(s.EtatsDelivres.Total == unites, $"janvier 2026 : le registre et les statistiques s'accordent ({unites} états délivrés, par type d'inscription demandé)");
    }

    /// <summary>Le registre imprimé, avec le modèle ARRME_1_IMP du greffe : une ligne par état, celles de l'écran. Aucun registre de RIG v2 n'est relisible dans RIG_DEV (une seule édition, du 27/09/2006, sans document).</summary>
    private static async Task DocumentRegistreAsync(SqlConnection cn, LecteurWord word, string dossier)
    {
        const string code = "ARRME_1_IMP";
        await SqlAsync(cn, "INSERT INTO edi.Edition (Id, Parametres) VALUES (1, N'<PARAMETRES DU=\"2010-03-01\" AU=\"2010-03-31\" />')");
        var date = new DateTime(2026, 12, 30);
        var e = new ModelesLotUn.Edition(1, 0, code, code, "", "", null, "", null);
        if (await ModelesLotUn.FluxAsync(cn, e, date, default) is not { } flux) { Exiger(false, "registre imprimé : la V3 extrait ses données"); return; }
        flux.Save(Path.Combine(dossier, "registre-v3.xml"));
        await ModelesLotUn.ReprendreAsync(cn, ModelesLotUn.DossierParDefaut("9995"), ModelesLotUn.DossierParDefaut("Commun"), default);
        if (await ModelesLotUn.ModeleAsync(cn, code, default) is not { } modele) { Exiger(false, $"registre imprimé : le modèle {code} est repris"); return; }
        var (octets, extension) = await ModelesLotUn.FabriquerAsync(cn, modele, e, flux, date, default);
        await File.WriteAllBytesAsync(Path.Combine(dossier, "registre-v3" + extension), octets);
        if (word.Lire(octets, extension) is not { } texte) { Exiger(false, "registre imprimé : Word lit le document"); return; }
        await File.WriteAllLinesAsync(Path.Combine(dossier, "registre-v3.txt"), texte);
        var mots = Mots(string.Join(' ', texte)).ToHashSet(StringComparer.Ordinal);
        var lignes = await EtatsEndettement.RegistreAsync(cn, new DateTime(2010, 3, 1), new DateTime(2010, 3, 31), default);
        var absentes = lignes.Where(l => !mots.Contains(l.Demande)).Select(l => l.Demande).ToList();
        Exiger(lignes.Count > 100 && absentes.Count == 0, $"registre imprimé : les {lignes.Count} demandes de l'écran y sont{(absentes.Count == 0 ? "" : $" -- {absentes.Count} absente(s) : {string.Join(", ", absentes.Take(5))}")}");
    }
}
