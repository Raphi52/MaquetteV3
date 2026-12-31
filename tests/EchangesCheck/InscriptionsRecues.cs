using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;

// LES INSCRIPTIONS REÇUES PAR FICHIER (lot 6 du plan-30d57fd7, Serveur/Socle/Echanges/InscriptionsRecues.cs) : « EchangesCheck --inscriptions-recues ».
//   1. toujours : des fichiers fabriqués -- réception, refus, double réception, rejet, sécurité sociale, réponse, réglages éteints ;
//   2. avec RIGV3_FORMALITES_REFERENCE=RIG_DEV : les vrais fichiers INS_M et INS_S dont RIG v2 garde encore le contenu (EDI_GREFFE_2025). Le découpage se compare aux flux XML de RIG v2, tous
//      greffes ; l'intégration, aux lignes que RIG v2 a écrites dans RIG_DEV (greffe 3801) ; la réponse, aux octets que RIG v2 a envoyés à Docapost.
internal static partial class BancDemat
{
    private static readonly string[] TablesRecues = ["EDI_IM_LOT", "EDI_IM_INSCRIPTION", "EDI_IM_DEBITEUR", "EDI_IM_CREANCIER", "EDI_IM_ORIGINE", "EDI_IS_LOT", "EDI_IS_DEBITEUR", "DEMANDE", "FACTURE"];

    private const string TablesInscrites = "DELETE FROM rcs.PartieSurete; DELETE FROM rcs.Identite; DELETE FROM rcs.Personne; DELETE FROM rcs.BienGreve; DELETE FROM rcs.Surete; DELETE FROM rcs.Adresse;";

    private const string MediaPoste = @"Server=SQL-DEV\DEV;Database=MEDIA_POSTE;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly";

    public static async Task InscriptionsRecuesAsync(string racine, Action<bool, string> exiger)
    {
        await using var commune = await BaseJetable.CreerAsync("InsRecuesEdi");
        await using var greffe = await BaseJetable.CreerAsync("InsRecuesGreffe");
        var cn = greffe.Connexion;
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        var reelles = await ChoisirSourceAsync();
        await StructureV2Async(cn, TablesRecues);
        await Jouer(cn, string.Concat(new[] { "Adresse", "Identite", "PartieSurete", "BienGreve", "Surete", "ReglageSurete" }.Select(t => $"ALTER TABLE rcs.{t} NOCHECK CONSTRAINT ALL;")));
        foreach (var t in new[] { "TYPE_VOIE", "PAYS", "FORME_JURIDIQUE_UTI" })
        {
            var carte = Referentiels.DeV2(t)!;
            await VerserAsync(cn, "ref." + carte.V3, $"SELECT {string.Join(", ", carte.NomsV3.Select(c => $"{c.Key} AS {c.Value}"))} FROM dbo.{t}");
        }
        // Les codes du fichier, comme l'import les reprend (ReglesEquivalences).
        await VerserAsync(cn, "edi.EquivalenceCode", $"""
            SELECT '{ReglesEquivalences.Inscriptions}' Partenaire, 'ref.TypeVoie' Liste, RTRIM(R_TYPEVOIE_VALEUR) CodeGreffe, R_TYPEVOIE_INS_M_INS_S CodePartenaire FROM dbo.TYPE_VOIE WHERE R_TYPEVOIE_INS_M_INS_S <> ''
            UNION ALL SELECT '{ReglesEquivalences.Inscriptions}', 'ref.FormeJuridique', RTRIM(R_FORMEJURID_VALEUR), R_FORMEJURID_EXPERIAN FROM dbo.FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_EXPERIAN <> ''
            """);
        foreach (var t in new[] { "TYPE_INSCRIPTION", "INSCRIPTION_PARAMETRE" }) await VerserAsync(cn, ModeleNeuf.DeV2(t)!.Cible, ModeleNeuf.DeV2(t)!.SourceV2);
        await using var edi = new SqlConnection(commune.Connexion);
        await edi.OpenAsync();
        await using var bg = new SqlConnection(cn);
        await bg.OpenAsync();
        if (reelles) await RecuesReellesAsync(racine, commune.Connexion, cn, edi, bg, exiger);
        else Console.WriteLine("Fichiers réels d'inscriptions : non joués, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis.");
    }

    private static Task ViderRecuesAsync(string edi, string cn) => Task.WhenAll(Jouer(edi, "DELETE FROM edi.FluxEntrant; DELETE FROM edi.FichierEntrant; DELETE FROM edi.FluxSortant; DELETE FROM edi.FichierSortant;"),
        Jouer(cn, string.Concat(TablesRecues.Select(t => $"DELETE FROM {LiensDuJeu.CibleDe("v2." + t)};")) + TablesInscrites));

    /// <summary>La ligne du fichier refaite depuis le XML du flux de RIG v2 : chaque champ à sa place, complété comme il l'était.</summary>
    private static string LigneRefaite(XElement x, ChampFixe[] champs, int longueur)
    {
        var ligne = new string(' ', longueur).ToCharArray();
        foreach (var c in champs)
        {
            var v = x.Element(c.Nom)?.Value ?? "";
            (c.SansZeros ? v.PadLeft(c.Longueur, '0') : v.PadRight(c.Longueur)).CopyTo(0, ligne, c.Debut, c.Longueur);
        }
        return new string(ligne);
    }

    /// <summary>Un fichier INS_S refait depuis ses flux (positions de DemandeSurveillance.cs) ; un accusé « 01 » s'y ajoute, que la réception doit laisser.</summary>
    private static string SurveillancesRefaites(IEnumerable<XElement> dossiers)
    {
        static string Jour(string d) => DateTime.ParseExact(d, "dd/MM/yyyy", CultureInfo.InvariantCulture).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var lignes = new List<string>();
        foreach (var x in dossiers)
        {
            string C(string nom, int longueur) => (x.Element(nom) ?? x.Element("infosClient")!.Element(nom) ?? x.Element("adresse")!.Element(nom))!.Value.PadRight(longueur);
            if (lignes.Count == 0) lignes.Add(("0000" + Jour(C("DateArrivee", 10))).PadRight(80));
            string[] Dossier(string mouvement) =>
            [
                "0102" + new string(' ', 10) + C("CodeGreffe", 4) + C("TypeFichier", 3) + C("NumLot", 8) + C("NumSurveillance", 10),
                "0142001" + C("CodeClient", 8) + Jour(C("DateDemande", 10)) + C("CodeCatalogueIp", 2) + C("RefClient", 15) + C("Siren", 10) + new string(' ', 8) + mouvement + C("NumGestion", 8) + C("NumDebiteur", 8),
                "0142010" + C("DenominationRequis", 64), "0142011" + C("AdresseRequis", 64), "0142012" + C("NumVoie", 8) + C("TypeVoie", 4) + C("LibelleVoie", 20) + C("AdresseComplementaire", 32),
                "0142013" + C("CodePostal", 5) + C("BureauDistributeur", 26) + C("NomClient", 42), "0197",
            ];
            lignes.AddRange(Dossier("00"));
            if (lignes.Count < 10) lignes.AddRange(Dossier("01"));
        }
        return string.Join("\r\n", lignes) + "\r\n\0";
    }

    private static string Aplati(XElement x) => string.Join("|", x.Descendants().Where(e => !e.HasElements && e.Name.LocalName != "Blanc").Select(e => $"{e.Name.LocalName}={e.Value.ReplaceLineEndings("\n")}"));

    private static async Task RecuesReellesAsync(string racine, string cxEdi, string cn, SqlConnection edi, SqlConnection bg, Action<bool, string> exiger)
    {
        await using (var poste = new SqlConnection(MediaPoste))
        {
            await poste.OpenAsync();
            var b = await FichierPostal.ReprendreAsync(poste, bg, default);
            Console.WriteLine($"  fichier postal : {b.Communes} communes, {b.Voies} voies");
        }
        await ViderRecuesAsync(cxEdi, cn);
        var numeros = new DistributeurNumeros();
        // Les fichiers dont il reste les flux du greffe ; celui du 17/02/2026 est encore entier.
        var fichiers = await Lignes(EdiDev, """
            SELECT f.FICENT_ID_FICENT id, RTRIM(f.FICENT_CODE_EDI) edi, f.FICENT_NOM_FICHIER nom, f.FICENT_FICHIER x FROM dbo.FICHIER_ENTRANT f WHERE f.FICENT_CODE_EDI IN ('INS_M', 'INS_S') AND f.FICENT_DATE_CREATION >= '20260201'
              AND EXISTS (SELECT 1 FROM dbo.FLUX_ENTRANT x WHERE x.FLUENT_ID_FICENT = f.FICENT_ID_FICENT AND x.FLUENT_CODE_GREFFE = '3801' AND x.FLUENT_FLUX IS NOT NULL) ORDER BY f.FICENT_ID_FICENT
            """);
        var (decoupes, flux, attendus) = (0, 0, new List<(string Edi, string Reference, XElement X)>());
        // Les créanciers du greffe avant ces fichiers.
        await CopierLignes(sourceRegent, cn, "dbo.EDI_IM_CREANCIER", "1 = 1", "v2.EDI_IM_CREANCIER");
        foreach (var f in fichiers)
        {
            var (code, id) = ((string)f["edi"]!, (int)f["id"]!);
            var entier = f["x"] is byte[];
            var v2 = await Lignes(EdiDev, $"SELECT RTRIM(FLUENT_CODE_GREFFE) g, FLUENT_REFERENCE r, FLUENT_FLUX x FROM dbo.FLUX_ENTRANT WHERE FLUENT_ID_FICENT = {id} AND FLUENT_FLUX IS NOT NULL {(entier ? "" : "AND FLUENT_CODE_GREFFE = '3801'")} ORDER BY FLUENT_ID_FLUENT");
            var xs = v2.Select(l => (G: (string)l["g"]!, R: (string)l["r"]!, X: XDocument.Parse(Encoding.UTF8.GetString((byte[])l["x"]!).TrimStart('\uFEFF')).Root!)).ToList();
            byte[] contenu;
            if (entier) contenu = (byte[])f["x"]!;
            else if (code == InscriptionsRecues.CodeMasse)
            {
                var jour = DateTime.ParseExact(xs[0].X.Element("DateArrivee")!.Value, "dd/MM/yyyy", CultureInfo.InvariantCulture).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                contenu = FluxSortants.Ansi.GetBytes(string.Join("\r\n", xs.Select(x => LigneRefaite(x.X, x.X.Name.LocalName == "LigneRequerant" ? InscriptionsRecues.ChampsRequerant : InscriptionsRecues.ChampsInscription, 2560))
                    .Prepend(("01" + "PUBLICITES".PadRight(25) + jour).PadRight(2560))) + "\r\n\0");
            }
            else contenu = FluxSortants.Ansi.GetBytes(SurveillancesRefaites(xs.Select(x => x.X)));
            var greffes = entier ? xs.Select(x => x.G).Distinct().ToList() : [Greffe];
            var (pris, messages) = await InscriptionsRecues.RecevoirAsync(edi, code, (string)f["nom"]!, contenu, null, greffes, DateTime.Now, default);
            var v3 = await Lignes(cxEdi, "SELECT CodeGreffe g, Reference r, Flux x FROM edi.FluxEntrant WHERE IdFichier = (SELECT MAX(Id) FROM edi.FichierEntrant)");
            string Cle(string g, string r, XElement x) => $"{g}#{Regex.Replace(r, @" \((nouveau|lot existant|rien à faire|créancier|inscription existante).*\)$", "")}#{Aplati(x)}";
            var (gauche, droite) = (xs.Select(x => Cle(x.G, x.R, x.X)).Order(StringComparer.Ordinal).ToList(), v3.Select(l => Cle((string)l["g"]!, (string)l["r"]!, XDocument.Parse(Encoding.UTF8.GetString((byte[])l["x"]!)).Root!)).Order(StringComparer.Ordinal).ToList());
            var egaux = gauche.Intersect(droite).Count();
            (decoupes, flux) = (decoupes + egaux, flux + gauche.Count);
            Console.WriteLine($"  {code} {id}{(entier ? " (fichier entier de RIG v2)" : " (refait depuis ses flux)")} : {gauche.Count} flux de RIG v2, {droite.Count} de la V3, {egaux} identiques {string.Join(" ; ", messages.Take(2))}");
            if (!pris || egaux != gauche.Count || droite.Count != gauche.Count)
                foreach (var (a, b) in gauche.Except(droite).Zip(droite.Except(gauche)).Take(2)) Console.WriteLine($"    écart : {Difference(a, b)}");
            attendus.AddRange(xs.Where(x => x.G == Greffe).Select(x => (code, x.R, x.X)));
        }
        exiger(fichiers.Count > 5 && decoupes == flux, $"fichiers d'inscriptions réels découpés comme RIG v2 : {decoupes}/{flux} flux identiques, {fichiers.Count} fichiers");

        // L'intégration au greffe, puis la même une seconde fois.
        var erreurs = new List<string>();
        foreach (var code in new[] { InscriptionsRecues.CodeMasse, InscriptionsRecues.CodeSurveillance })
            erreurs.AddRange(await InscriptionsRecues.IntegrerAsync(edi, bg, code, Greffe, numeros, () => DateTime.Now, default));
        foreach (var e in erreurs.Take(5)) Console.WriteLine("  " + e);
        await ComparerRecusAsync(cn, erreurs.Count, exiger);

        async Task<string> Compte() => string.Join(" ", (await Task.WhenAll(new[] { "EDI_IM_LOT", "EDI_IM_INSCRIPTION", "EDI_IM_DEBITEUR", "EDI_IM_ORIGINE", "EDI_IM_CREANCIER", "EDI_IS_LOT", "EDI_IS_DEBITEUR" }
            .Select(async t => $"{t}={await Scalaire(cn, $"SELECT COUNT(*) FROM {LiensDuJeu.CibleDe("v2." + t)}")}"))).Append($"adresses={await Scalaire(cn, "SELECT COUNT(*) FROM rcs.Adresse")}"));
        var avant = await Compte();
        var (refus, reprises) = (0, 0);
        foreach (var f in await Lignes(cxEdi, "SELECT CodeEdi e, Nom n, Contenu x FROM edi.FichierEntrant ORDER BY Id"))
        {
            var octets = (byte[])f["x"]!;
            if (!(await InscriptionsRecues.RecevoirAsync(edi, (string)f["e"]!, (string)f["n"]!, octets, null, [Greffe], DateTime.Now, default)).Pris) refus++;
            // Le même contenu dans un fichier qui diffère d'un octet : il entre, et n'ajoute rien.
            if ((await InscriptionsRecues.RecevoirAsync(edi, (string)f["e"]!, "bis_" + f["n"], [.. octets, (byte)'\n'], null, [Greffe], DateTime.Now, default)).Pris) reprises++;
        }
        foreach (var code in new[] { InscriptionsRecues.CodeMasse, InscriptionsRecues.CodeSurveillance }) await InscriptionsRecues.IntegrerAsync(edi, bg, code, Greffe, numeros, () => DateTime.Now, default);
        var apres = await Compte();
        exiger(refus > 0 && refus == reprises && avant == apres, $"reçus deux fois : {refus} fichiers identiques refusés, {reprises} renommés relus sans rien ajouter ({apres})");

        // Un caractère interdit en XML dans un fichier de surveillances devient une espace (#2432) ; avant, le fichier entier était refusé. Celui des inscriptions en masse le refuse toujours, comme RIG v2.
        foreach (var (code, attendu) in new[] { (InscriptionsRecues.CodeSurveillance, true), (InscriptionsRecues.CodeMasse, false) })
        {
            var sain = (byte[])(await Lignes(cxEdi, $"SELECT TOP (1) Contenu x FROM edi.FichierEntrant WHERE CodeEdi = '{code}' AND Etat = {EtatsFichierEntrant.Traite} ORDER BY Id"))[0]["x"]!;
            var abime = (byte[])sain.Clone();
            // Une espace de milieu de fichier : la lecture d'une surveillance ne doit rien changer.
            var place = Array.FindIndex(abime, abime.Length / 2, o => o == (byte)' ');
            abime[place] = 0x01;
            const string dernier = "SELECT Flux x FROM edi.FluxEntrant WHERE IdFichier = (SELECT MAX(Id) FROM edi.FichierEntrant) ORDER BY Id";
            await InscriptionsRecues.RecevoirAsync(edi, code, "sain_" + code, [.. sain, (byte)'\n', (byte)'\n'], null, [Greffe], DateTime.Now, default);
            var voulu = (await Lignes(cxEdi, dernier)).Select(l => Encoding.UTF8.GetString((byte[])l["x"]!)).ToList();
            var (pris, dits) = await InscriptionsRecues.RecevoirAsync(edi, code, "abime_" + code, abime, null, [Greffe], DateTime.Now, default);
            var lu = (await Lignes(cxEdi, dernier)).Select(l => Encoding.UTF8.GetString((byte[])l["x"]!)).ToList();
            exiger(pris == attendu && (!attendu || voulu.Count > 0 && voulu.SequenceEqual(lu)), $"caractère interdit en XML, {code} : {(pris ? $"reçu, {lu.Count} flux" : "refusé")} {string.Join(" ; ", dits)}");
        }

        await ReponsesReellesAsync(racine, cxEdi, cn, edi, bg, exiger);
    }

    /// <summary>Les lignes intégrées contre celles de RIG v2 ; la casse d'une suite d'adresse, que RIG v2 remet à jour sur l'adresse partagée, ne compte pas. L'écran a pu retoucher le débiteur depuis : l'identité se compare à EDI_IM_ORIGINE, la copie de ce qui a été reçu.</summary>
    private static async Task ComparerRecusAsync(string cn, int erreurs, Action<bool, string> exiger)
    {
        const string lots = """
            SELECT i.IMINS_NUMERO_EDI cle, l.IMLOT_NUMERO_EDI lot, l.IMLOT_DATE_ARRIVEE arrivee, RTRIM(c.IMCRN_NUMERO_EDI) creancier, c.IMCRN_NOM nom, i.IMINS_TYPE_INSCRIPTION type, i.IMINS_DATE_EXPIRATION expiration,
                i.IMINS_DESCRIPTION_BIEN bien, i.IMINS_MONTANT_TOTAL montant, i.IMINS_MONNAIE monnaie, i.IMINS_REFERENCE_CONTRAT contrat, d.IMDEB_NUM_ORDRE ordre, d.IMDEB_NUMERO_EDI debiteur, d.IMDEB_ACTIVITE activite,
                d.IMDEB_LIBELLE_FORME_JURI libelle, d.IMDEB_FORME_JURIDIQUE_UTI forme, o.IMORI_CIVILITE civilite, o.IMORI_DESIGNATION designation, o.IMORI_PATRONYME patronyme, o.IMORI_PRENOMS prenoms, o.IMORI_DENOMINATION denomination,
                o.IMORI_NUM_SIREN siren, o.IMORI_DATE_EXPIRATION oexpiration, o.IMORI_DESCRIPTION_BIEN obien, o.IMORI_MONTANT_TOTAL omontant, o.IMORI_MONNAIE omonnaie, {0}
            FROM {1}.EDI_IM_INSCRIPTION i JOIN {1}.EDI_IM_LOT l ON l.IMLOT_ID_IMLOT = i.IMINS_ID_IMLOT JOIN {1}.EDI_IM_CREANCIER c ON c.IMCRN_ID_IMCRN = l.IMLOT_ID_IMCRN JOIN {1}.EDI_IM_DEBITEUR d ON d.IMDEB_ID_IMINS = i.IMINS_ID_IMINS
            JOIN {1}.EDI_IM_ORIGINE o ON o.IMORI_ID_IMINS = i.IMINS_ID_IMINS LEFT JOIN {2} WHERE i.IMINS_NUMERO_EDI IN ({3})
            """;
        const string surveillances = """
            SELECT CONCAT(l.ISLOT_NUMERO_EDI, '/', d.ISDEB_NUM_SURVEILLANCE) cle, l.ISLOT_DATE_ARRIVEE arrivee, l.ISLOT_CODE_CLIENT client, l.ISLOT_NOM_CLIENT nom, d.ISDEB_REF_CLIENT reference, d.ISDEB_DATE_DEMANDE demande,
                d.ISDEB_CODE_CATALOGUE_IP catalogue, d.ISDEB_SIREN siren, d.ISDEB_DENOMINATION denomination, {0}
            FROM {1}.EDI_IS_DEBITEUR d JOIN {1}.EDI_IS_LOT l ON l.ISLOT_ID_ISLOT = d.ISDEB_ID_ISLOT LEFT JOIN {2} WHERE CONCAT(l.ISLOT_NUMERO_EDI, '/', d.ISDEB_NUM_SURVEILLANCE) IN ({3})
            """;
        const string adresseV2 = "a.ADRBS_NUM_VOIE numero, a.ADRBS_COMPLEMENT_NO indice, a.ADRBS_TYPE_VOIE voie, a.ADRBS_NOM_VOIE nomvoie, a.ADRBS_CODE_POSTAL cp, a.ADRBS_LOCALITE_POSTALE ville, a.ADRBS_SUITE_ADRESSE suite, a.ADRBS_CEDEX cedex, a.ADRBS_CODE_INSEE insee",
            adresseV3 = "a.NumeroVoie numero, a.ComplementNumero indice, a.TypeVoie voie, a.NomVoie nomvoie, a.CodePostal cp, a.Localite ville, a.SuiteAdresse suite, a.Cedex cedex, a.CodeInsee insee";
        foreach (var (titre, sql, colonne, cles) in new[]
                 {
                     ("inscriptions en masse", lots, "o.IMORI_ID_ADRBS", "SELECT IMINS_NUMERO_EDI c FROM v2.EDI_IM_INSCRIPTION"),
                     ("mises sous surveillance", surveillances, "d.ISDEB_ID_ADRBS", "SELECT CONCAT(l.ISLOT_NUMERO_EDI, '/', d.ISDEB_NUM_SURVEILLANCE) c FROM v2.EDI_IS_DEBITEUR d JOIN v2.EDI_IS_LOT l ON l.ISLOT_ID_ISLOT = d.ISDEB_ID_ISLOT"),
                 })
        {
            var liste = string.Join(",", (await Lignes(cn, cles)).Select(l => $"'{l["c"]}'").Append("''"));
            var v2 = await Lignes(RigDev, string.Format(CultureInfo.InvariantCulture, sql, adresseV2, "dbo", $"dbo.ADRESSE_BASE a ON a.ADRBS_ID_ADRBS = {colonne}", liste));
            var v3 = (await Lignes(cn, string.Format(CultureInfo.InvariantCulture, sql, adresseV3, "v2", $"rcs.Adresse a ON a.Id = {colonne}", liste))).ToDictionary(l => l["cle"]!.ToString()!);
            var (bons, retouches, parChamp) = (0, 0, new SortedDictionary<string, List<string>>());
            foreach (var a in v2)
            {
                var ecarts = v3.TryGetValue(a["cle"]!.ToString()!, out var b) ? a.Keys.Where(k => !string.Equals(Net(a[k]), Net(b[k]), k == "suite" ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)).ToList() : ["absente"];
                // La réception écrit NULL pour un champ vide ; une chaîne vide vient de l'écran INS_M, qui a depuis réécrit le débiteur (forme et activité d'une personne physique).
                retouches += ecarts.RemoveAll(k => k is "forme" or "activite" && a[k] is "");
                if (ecarts.Count == 0) bons++;
                foreach (var k in ecarts) (parChamp.TryGetValue(k, out var l) ? l : parChamp[k] = []).Add(k == "absente" ? a["cle"]!.ToString()! : $"{a["cle"]} V2 « {Court(Net(a[k]))} » V3 « {Court(Net(b![k]))} »");
            }
            foreach (var (k, l) in parChamp) Console.WriteLine($"  écart {titre}, {k} ({l.Count}) : {string.Join(" ; ", l.Take(3))}");
            Console.WriteLine($"  {titre} : {bons} identiques sur {v2.Count}, {v3.Count} reçues, {erreurs} erreurs, {retouches} champs vidés depuis par l'écran de RIG v2 non comparés");
            exiger(v2.Count > 0 && v3.Count == v2.Count && bons == v2.Count, $"{titre} réelles intégrées comme RIG v2 : {bons}/{v2.Count} lignes identiques (lot, créancier, inscription, débiteur, copie d'origine, adresse)");
        }
        static string Net(object? v) => v switch { null or DBNull => "", decimal d => d.ToString("0.00", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() };
    }

    /// <summary>Les lots traités tels que RIG_DEV les a : leurs lignes reçues, et ce que RIG v2 a inscrit (inscription, créance, débiteur, bien, adresse).</summary>
    private static async Task ChargerLotsTraitesAsync(string cn, string ids)
    {
        await Jouer(cn, string.Concat(TablesRecues.Where(t => t.StartsWith("EDI_IM")).Select(t => $"DELETE FROM {LiensDuJeu.CibleDe("v2." + t)};")) + TablesInscrites);
        var inscriptions = $"SELECT IMINS_ID_INSCR FROM dbo.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT IN ({ids})";
        foreach (var (t, filtre) in new[]
                 {
                     ("EDI_IM_LOT", $"IMLOT_ID_IMLOT IN ({ids})"), ("EDI_IM_INSCRIPTION", $"IMINS_ID_IMLOT IN ({ids})"), ("EDI_IM_DEBITEUR", $"IMDEB_ID_IMINS IN (SELECT IMINS_ID_IMINS FROM dbo.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMLOT IN ({ids}))"),
                     ("EDI_IM_CREANCIER", "1 = 1"),
                 })
            await CopierLignes(sourceRegent, cn, "dbo." + t, filtre, "v2." + t);
        await VerserAsync(cn, "rcs.Adresse", $"""
            SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, ADRBS_TYPE_VOIE TypeVoie, ADRBS_NOM_VOIE NomVoie, ADRBS_CODE_POSTAL CodePostal, ADRBS_LOCALITE_POSTALE Localite, ADRBS_PAYS Pays,
                ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse FROM dbo.ADRESSE_BASE
            WHERE ADRBS_ID_ADRBS IN (SELECT DBEND_ID_ADRBS FROM dbo.DEBITEUR_END WHERE DBEND_ID_INSCR IN ({inscriptions}) UNION SELECT IMDEB_ID_ADRBS FROM dbo.EDI_IM_DEBITEUR JOIN dbo.EDI_IM_INSCRIPTION ON IMINS_ID_IMINS = IMDEB_ID_IMINS WHERE IMINS_ID_IMLOT IN ({ids}))
            """);
        await VerserAsync(cn, "rcs.Surete", $"""
            SELECT INEDT_ID_INSCR Id, INEDT_NUM_INSCRIPTION NumeroInscription, RTRIM(INEDT_TYPE_INSCRIPTION) TypeSurete, INEDT_DATE_INSCRIPTION DateInscription, INEDT_PAR_TRANSFERT EstParTransfert, INEDT_RENOUVELABLE EstRenouvelable,
                INEDT_DATE_DIFFUSION DateDiffusion, CNEND_LIQUIDE_EVALUEE EstLiquide, CNEND_MONNAIE Monnaie, CONVERT(decimal(19, 4), CNEND_MONTANT_TOTAL) MontantTotal, CNEND_DATE_EXPIRATION DateExpiration
            FROM dbo.INSCRIPTION LEFT JOIN dbo.CREANCE_END ON CNEND_ID_CNEND = INEDT_ID_CNEND WHERE INEDT_ID_INSCR IN ({inscriptions})
            """);
        var debiteurs = $"FROM dbo.DEBITEUR_END WHERE DBEND_ID_INSCR IN ({inscriptions})";
        await VerserAsync(cn, "rcs.Personne", $"SELECT DBEND_ID_DBEND Id, 'Physique' Nature {debiteurs}");
        await VerserAsync(cn, "rcs.Identite", $"SELECT DBEND_ID_DBEND Id, DBEND_ID_DBEND IdPersonne, RTRIM(DBEND_CIVILITE) Civilite, DBEND_DENOMINATION Denomination, DBEND_PATRONYME Patronyme, DBEND_PRENOMS Prenoms, DBEND_NUM_SIREN SirenDeclare {debiteurs}");
        await VerserAsync(cn, "rcs.PartieSurete", $"SELECT DBEND_ID_DBEND Id, DBEND_ID_DBEND IdIdentite, DBEND_ID_INSCR IdSurete, 'Debiteur' Qualite, DBEND_NUM_ORDRE Ordre, DBEND_ID_ADRBS IdAdresse {debiteurs}");
        await VerserAsync(cn, "rcs.BienGreve", $"SELECT BNCNC_ID_BNCNC Id, BNCNC_ID_INSCR IdSurete, BNCNC_NUM_ORDRE Ordre, BNCNC_DESCRIPTION Description FROM dbo.BIEN_CONCERNE WHERE BNCNC_ID_INSCR IN ({inscriptions})");
    }

    /// <summary>
    /// La réponse. A : chaque lot dont RIG v2 garde le flux envoyé, refait depuis ses lignes traitées, octet à octet. B : le code de RIG v2 (OracleV2/OracleInscriptions.proj) rejoué sur TOUS les lots
    /// rejetés depuis 2025, dont l'envoi n'est plus gardé, et 60 autres tirés au sort : flux, référence et fichier entier comparés à ceux que la V3 prépare.
    /// </summary>
    private static async Task ReponsesReellesAsync(string racine, string cxEdi, string cn, SqlConnection edi, SqlConnection bg, Action<bool, string> exiger)
    {
        var envois = await Lignes(EdiDev, "SELECT FLUSOR_RIG_ID lot, FLUSOR_REFERENCE r, FLUSOR_FLUX x FROM dbo.FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'INS_M' AND FLUSOR_CODE_GREFFE = '3801' AND FLUSOR_FLUX IS NOT NULL ORDER BY FLUSOR_ID_FLUSOR");
        await ChargerLotsTraitesAsync(cn, string.Join(",", envois.Select(e => e["lot"])));
        var (egaux, lignesEgales, total) = (0, 0, 0);
        foreach (var e in envois)
        {
            var reference = ((string)e["r"]!).Split(" / ");
            var creancier = (string)(await Scalaire(cn, $"SELECT RTRIM(IMCRN_NUMERO_EDI) FROM v2.EDI_IM_CREANCIER JOIN v2.EDI_IM_LOT ON IMLOT_ID_IMCRN = IMCRN_ID_IMCRN WHERE IMLOT_ID_IMLOT = {e["lot"]}"))!;
            var b = (await InscriptionsRecues.LignesDeReponseAsync(bg, Greffe, Convert.ToInt32(e["lot"]), reference[0], creancier, reference[1], default)).Order(StringComparer.Ordinal).ToList();
            // L'ordre des lignes d'un même état n'est pas fixé par la requête de RIG v2 : comparées triées. Quinze envois sont vides : des lots sans inscription.
            var a = FluxSortants.Ansi.GetString((byte[])e["x"]!).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToList();
            (total, lignesEgales) = (total + a.Count, lignesEgales + a.Intersect(b).Count());
            if (a.SequenceEqual(b)) egaux++;
            else Console.WriteLine($"  écart de réponse, lot {reference[0]} : {a.Count} lignes de RIG v2, {b.Count} de la V3, {EcartDeLigne(a, b)}");
        }
        exiger(envois.Count > 10 && egaux == envois.Count, $"réponses réelles des lots facturés : {egaux}/{envois.Count} lots et {lignesEgales}/{total} lignes identiques à l'octet à celles que RIG v2 a envoyées");

        const string rejetes = "SELECT IMINS_ID_IMLOT FROM dbo.EDI_IM_INSCRIPTION WHERE IMINS_ETAT_TRAITEMENT = 'N'";
        var tires = string.Join(",", (await Lignes(RigDev, $"""
            SELECT IMLOT_ID_IMLOT id FROM dbo.EDI_IM_LOT WHERE IMLOT_DATE_ARRIVEE >= '20250101' AND IMLOT_ETAT_TRAITEMENT = 'E' AND IMLOT_ID_IMLOT IN ({rejetes})
            UNION SELECT id FROM (SELECT TOP (60) IMLOT_ID_IMLOT id FROM dbo.EDI_IM_LOT WHERE IMLOT_DATE_ARRIVEE >= '20250101' AND IMLOT_ETAT_TRAITEMENT = 'E' ORDER BY HASHBYTES('SHA1', CONCAT('lot6', IMLOT_ID_IMLOT))) t
            """)).Select(l => l["id"]));
        var temoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-inscriptions") + Path.DirectorySeparatorChar;
        var (construit, dit) = await LancerRecues("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleInscriptions.proj"), "--nologo", "-v:q", $"-p:OutputPath={temoin}");
        foreach (var t in new[] { "dbo.FLUX_SORTANT", "dbo.FICHIER_SORTANT" }) await CopierStructure(EdiDev, cxEdi, t);
        var (code, sortie) = construit != 0 ? (construit, dit) : await LancerRecues(temoin + "OracleInscriptions.exe", RigDev, cxEdi.Replace("Trust Server Certificate", "TrustServerCertificate"), tires);
        exiger(code == 0, "témoin : EdiInscriptionInsMEdiSortant.cs de RIG v2 compilé tel quel et joué" + (code == 0 ? "" : " : " + sortie[..Math.Min(1500, sortie.Length)]));
        if (code != 0) return;

        await ChargerLotsTraitesAsync(cn, tires);
        await Jouer(cn, "UPDATE v2.EDI_IM_LOT SET IMLOT_ETAT_TRAITEMENT = 'F', IMLOT_ID_TRANSMISSION_DEPART = NULL");
        var rejets = (await Lignes(cn, "SELECT DISTINCT IMINS_ID_IMLOT id FROM v2.EDI_IM_INSCRIPTION WHERE IMINS_ETAT_TRAITEMENT = 'N'")).Select(l => (int)l["id"]!).ToHashSet();
        var erreurs = await InscriptionsRecues.ExtraireAsync(edi, bg, Greffe, () => DateTime.Now, default);
        // Ouverte par la fabrique : ConstruireAsync la referme.
        async Task<SqlConnection> Ouvrir(string _, CancellationToken ct) { var c = new SqlConnection(cn); await c.OpenAsync(ct); return c; }
        var nom = await InscriptionsRecues.ConstruireAsync(edi, [Greffe], Ouvrir, "GPOREAMI", null, () => DateTime.Now, default);
        var v2 = (await Lignes(cxEdi, "SELECT FLUSOR_RIG_ID lot, FLUSOR_REFERENCE r, FLUSOR_FLUX x FROM dbo.FLUX_SORTANT")).ToDictionary(l => (int)l["lot"]!);
        var v3 = (await Lignes(cxEdi, "SELECT RigId lot, Reference r, Flux x FROM edi.FluxSortant WHERE CodeEdi = 'INS_M'")).ToDictionary(l => (int)l["lot"]!);
        var (justes, rejetsJustes) = (0, 0);
        foreach (var (lot, a) in v2)
        {
            var ok = v3.TryGetValue(lot, out var b) && ((byte[]?)a["x"] ?? []).AsSpan().SequenceEqual((byte[]?)b["x"] ?? []) && Equals(a["r"], b["r"]);
            if (ok) (justes, rejetsJustes) = (justes + 1, rejetsJustes + (rejets.Contains(lot) ? 1 : 0));
            else Console.WriteLine($"  écart avec le témoin, lot {a["r"]} / {b?["r"]} : " + EcartDeLigne([.. FluxSortants.Ansi.GetString((byte[]?)a["x"] ?? []).Split("\r\n")], [.. FluxSortants.Ansi.GetString((byte[]?)b?["x"] ?? []).Split("\r\n")]));
        }
        exiger(v2.Count == v3.Count && justes == v2.Count && rejets.Count > 0, $"réponses contre le code de RIG v2 : {justes}/{v2.Count} lots identiques à l'octet, dont {rejetsJustes}/{rejets.Count} avec un rejet {string.Join(" ; ", erreurs.Take(2))}");
        var (f2, f3) = ((byte[])(await Scalaire(cxEdi, "SELECT TOP (1) FICSOR_FICHIER FROM dbo.FICHIER_SORTANT ORDER BY 1 DESC"))!, (byte[])(await Scalaire(cxEdi, "SELECT TOP (1) Contenu FROM edi.FichierSortant ORDER BY Id DESC"))!);
        // Le même fichier, à l'ordre des lots près : la V2 réunit dans l'ordre où ses flux sont créés, ici celui du banc.
        string[] Triees(byte[] f) => [.. FluxSortants.Ansi.GetString(f).Split("\r\n").Order(StringComparer.Ordinal)];
        exiger(Triees(f2).SequenceEqual(Triees(f3)) && f2.Length == f3.Length && nom == $"INS_M_{await Scalaire(cxEdi, "SELECT MAX(Id) FROM edi.FichierSortant")}.txt"
               && (int)(await Scalaire(cn, "SELECT COUNT(*) FROM v2.EDI_IM_LOT WHERE IMLOT_ETAT_TRAITEMENT <> 'E' OR IMLOT_ID_TRANSMISSION_DEPART IS NULL"))! == 0,
            $"le fichier de réponse a les lignes de celui de RIG v2 ({f3.Length} octets, entête et fin comprises) ; chaque lot est « émis » et porte son fichier");
        exiger((await InscriptionsRecues.ExtraireAsync(edi, bg, Greffe, () => DateTime.Now, default)).Count == 0 && await InscriptionsRecues.ConstruireAsync(edi, [Greffe], Ouvrir, null, null, () => DateTime.Now, default) is null
               && (int)(await Scalaire(cxEdi, "SELECT COUNT(*) FROM edi.FichierSortant"))! == 1, "un second soir ne refait aucune réponse");
    }

    private static string EcartDeLigne(List<string> a, List<string> b)
    {
        var i = Enumerable.Range(0, Math.Min(a.Count, b.Count)).FirstOrDefault(n => a[n] != b[n]);
        if (i >= a.Count || i >= b.Count) return "aucune ligne";
        var p = Enumerable.Range(0, Math.Min(a[i].Length, b[i].Length)).FirstOrDefault(n => a[i][n] != b[i][n]);
        return $"ligne {i + 1} position {p} : V2 « {a[i].Substring(p, Math.Min(30, a[i].Length - p))} » V3 « {b[i].Substring(p, Math.Min(30, b[i].Length - p))} »";
    }

    private static async Task<(int Code, string Sortie)> LancerRecues(string exe, params string[] arguments)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
        var (sortie, erreur) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        await p.WaitForExitAsync();
        return (p.ExitCode, await sortie + await erreur);
    }
}
