using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.Echanges;
using B = BancBodacc;

// Section 6 ter du banc des ECHANGES : LES GREFFES GAGI ET LE CENTRE D'IMPRESSION (lot 3 du plan-30d57fd7, 23/12/2026 ; Serveur\Socle\Echanges\PlieuseGagi.cs).
//
// LE TEMOIN EST CE QUE RIG v2 A VRAIMENT RECU ET ENVOYE : EDI_GREFFE_2025 (SQL-DEV\DEV, base EDI de production copiee le 18/02/2026) garde le contenu des fichiers des
// 16 et 17/02/2026. Les fichiers sont TIRES AU SORT (empreinte MD5 de leur identifiant et de la graine) :
//   1. PLIEUSE : 25 vrais ZIP decoupes par la V3 ; flux, references, pieces, XML d'origine et ACCUSE (nom et octets) compares a ceux de RIG v2 ;
//   2. PLIEUSE, second temps : les plis de ces ZIP crees au centre (vrai schema de IMP_ENVELOPPE et IMP_FICHIER), un par flux, rejoues sans doublon. Les lignes du centre
//      de production ne sont pas accessibles : leurs valeurs suivent CmdPlieuseEdiEntrant.cs:162-219, ce temps-la n'est PAS compare a RIG v2 ;
//   3. PLIEUSE_SUIVI et POSTE_STATUTS : le centre est reconstruit depuis de vrais fichiers envoyes, la V3 les refait ; nom et octets du XML ;
//   4. POSTE_PREUVE_DEPOT : 15 vraies pieces rendues a leur greffe ; nom du ZIP, JSON et PDF.
// Lecture seule sur SQL-DEV ; aucun fichier n'est ecrit hors des bases jetables ; aucun nom n'est affiche.
internal static partial class BancLrar
{
    private static List<(string Nom, byte[] Octets)> Dezipper(byte[] zip)
    {
        using var a = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return [.. a.Entries.Select(e => { using var m = new MemoryStream(); using (var s = e.Open()) s.CopyTo(m); return (e.Name, m.ToArray()); })];
    }

    private static DateTime Moment(string texte, string format) => DateTime.ParseExact(texte, format, CultureInfo.InvariantCulture);
    private static DateTime? Le(XElement de, string champ) => de.Element(champ) is { Value.Length: > 0 } e ? DateTime.Parse(e.Value, CultureInfo.InvariantCulture, DateTimeStyles.None) : null;

    /// <summary>Le premier endroit ou deux fichiers different, sans leur contenu.</summary>
    private static string? Differe(string quoi, byte[] v2, byte[] v3)
        => v2.AsSpan().SequenceEqual(v3) ? null : $"{quoi} : {v2.Length} octets pour RIG v2, {v3.Length} pour la V3, premier écart à l'octet {v2.AsSpan().CommonPrefixLength(v3)}";

    public static async Task GagiAsync(string racine, Action<bool, string> exigerTout, string? graine = null)
    {
        void Exiger(bool ok, string quoi) => exigerTout(ok, "GAGI RÉEL : " + quoi);
        graine = string.IsNullOrWhiteSpace(graine) ? "lot3" : graine;
        Console.WriteLine($"\n--- GAGI : vrais fichiers du centre d'impression, tirage « {graine} »");
        string edi = Dev("EDI_GREFFE_2025"), commun = Dev("COMMUN_RIG");
        await using var baseCentre = await BaseJetable.CreerAsync("GagiCentre");
        await using var baseCommune = await BaseJetable.CreerAsync("GagiCommune");
        await Migrateur.AppliquerAsync(baseCommune.Connexion, Path.Combine(racine, "Base", "migrations"));
        foreach (var t in new[] { "IMP_ENVELOPPE", "IMP_FICHIER", "IMP_FILE_DIFFEREE", "SUIVI_ENVELOPPE" }) await B.CopierStructure(commun, "dbo." + t, baseCentre.Connexion, "dbo." + t);
        await Sql(baseCentre.Connexion, """
            CREATE TABLE dbo.REMBOURSEMENT_ENVELOPPE (RMB_ID_RMB int IDENTITY(1, 1) NOT NULL PRIMARY KEY, RMB_CODEGREFFE varchar(5) NOT NULL, RMB_DATE_REMBOURSEMENT_LA_POSTE datetime NULL, RMB_ID_IMP_ENVELOPPE int NULL);
            DECLARE @s nvarchar(max) = N'', @v nvarchar(max) = N'';
            SELECT @s += N', ' + QUOTENAME(name), @v += CASE WHEN system_type_id IN (167, 175, 231, 239) THEN N', ''''' ELSE N', 0' END FROM sys.columns
            WHERE object_id = OBJECT_ID('dbo.IMP_FILE_DIFFEREE') AND is_identity = 0 AND is_nullable = 0 AND name NOT IN ('IFIL_NOM_FILE', 'IFIL_ID_IMP_FILE_DIFFEREE');
            EXEC (N'INSERT INTO dbo.IMP_FILE_DIFFEREE (IFIL_NOM_FILE' + @s + N') VALUES (''Impression Amitel''' + @v + N')');
            """);
        await Sql(baseCommune.Connexion, "INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_BOOL) VALUES ('LA_POSTE_ACTIVER_GAGI', 1);");
        await using var centre = new SqlConnection(baseCentre.Connexion);
        await using var commune = new SqlConnection(baseCommune.Connexion);
        await centre.OpenAsync();
        await commune.OpenAsync();
        string AuSort(string id) => $"HASHBYTES('MD5', CONCAT('{graine.Replace("'", "''")}', {id}))";
        var ct = CancellationToken.None;

        // --- 1. Recevoir et accuser.
        var accuses = new Dictionary<string, (string Nom, byte[] Xml)>();
        foreach (var a in await Brutes(edi, "SELECT FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM FICHIER_SORTANT WHERE FICSOR_CODE_EDI = 'PLIEUSE_AR' AND FICSOR_DATE_CREATION >= '20260216' AND FICSOR_FICHIER IS NOT NULL"))
        {
            var (_, xml) = Dezipper((byte[])a[1]!).Single();
            accuses[XElement.Load(new MemoryStream(xml)).Element("NomFichier")!.Value] = ((string)a[0]!, xml);
        }
        var zips = await Brutes(edi, $"""
            SELECT TOP (25) FICENT_ID_FICENT, FICENT_NOM_FICHIER, FICENT_FICHIER, FICENT_FICHIER_XMLT_NOM, FICENT_FICHIER_XMLT FROM FICHIER_ENTRANT
            WHERE FICENT_CODE_EDI = 'PLIEUSE' AND FICENT_DATE_CREATION >= '20260216' AND FICENT_FICHIER_LEN < 3000000 AND FICENT_FICHIER IS NOT NULL ORDER BY {AuSort("FICENT_ID_FICENT")}
            """);
        var ecarts = new List<string>();
        int flux = 0, pieces = 0, sansAccuse = 0;
        var greffes = new SortedSet<string>();
        foreach (var z in zips)
        {
            var nom = (string)z[1]!;
            var connu = accuses.TryGetValue(nom, out var ar);
            var le = connu ? Moment(ar.Nom.Split('.')[2], "yyyyMMddHHmmssfff") : new DateTime(2026, 2, 17);
            var (accuse, enveloppes, erreur) = await PlieuseGagi.RecevoirAsync(commune, nom, (byte[])z[2]!, null, le, ct);
            if (erreur is not null) ecarts.Add($"{nom} : {erreur}");
            const string V2 = """
                SELECT RTRIM(FLUENT_CODE_GREFFE), FLUENT_FLUX_TYPE, FLUENT_REFERENCE, FLUENT_FLUX, PIJOEN_PIECE_NOM, PIJOEN_PIECE_TYPE, PIJOEN_REFERENCE, PIJOEN_PIECE_JOINTE, FLUENT_ID_FLUENT
                FROM FLUX_ENTRANT JOIN PIECE_JOINTE_ENTRANT ON PIJOEN_ID_FLUENT = FLUENT_ID_FLUENT WHERE FLUENT_ID_FICENT = @f ORDER BY FLUENT_ID_FLUENT, PIJOEN_ID_PIJOEN
                """;
            const string V3 = """
                SELECT f.CodeGreffe, f.Type, f.Reference, f.Flux, p.Nom, p.Type, p.Reference, p.Contenu, f.Id FROM edi.FluxEntrant f JOIN edi.PieceJointeEntrant p ON p.IdFlux = f.Id
                JOIN edi.FichierEntrant e ON e.Id = f.IdFichier WHERE e.Nom = @f ORDER BY f.Id, p.Id
                """;
            var (la, ici) = (await Brutes(edi, V2, ("@f", z[0])), await Brutes(baseCommune.Connexion, V3, ("@f", nom)));
            if (la.Count != ici.Count) ecarts.Add($"{nom} : {la.Count} pièces pour RIG v2, {ici.Count} pour la V3");
            foreach (var (a, b) in la.Zip(ici))
                for (var c = 0; c < 8; c++)
                    if (a[c] is byte[] x ? Differe($"{nom}, {(c == 3 ? "flux" : "pièce")}", x, (byte[])b[c]!) is { } d : (string)a[c]! != (string)b[c]! && (d = $"{nom}, colonne {c}") is not null) ecarts.Add(d);
            if (connu)
            {
                var (nomXml, xml) = Dezipper(accuse.Contenu).Single();
                if (accuse.Nom != ar.Nom || nomXml + ".zip" != ar.Nom) ecarts.Add($"{nom} : accusé {accuse.Nom} au lieu de {ar.Nom}");
                // L'heure de prise en compte est « maintenant » dans les deux codes, un instant apres celle du nom.
                static byte[] SansHeure(byte[] o) => Encoding.UTF8.GetBytes(Regex.Replace(Encoding.UTF8.GetString(o), "<DatePriseEnCompte>[^<]*<", "<DatePriseEnCompte><"));
                if (Differe($"{nom}, accusé", SansHeure(ar.Xml), SansHeure(xml)) is { } d) ecarts.Add(d);
            }
            else sansAccuse++;
            var origine = await Brutes(baseCommune.Connexion, "SELECT TOP (1) * FROM edi.FichierEntrant WHERE Nom = @f", ("@f", nom));
            if (z[4] is byte[] xmlt && !origine[0].OfType<byte[]>().Any(o => o.AsSpan().SequenceEqual(xmlt))) ecarts.Add($"{nom} : le XML d'origine n'est pas gardé tel quel");
            flux += enveloppes; pieces += ici.Count; foreach (var l in ici) greffes.Add((string)l[0]!);
        }
        Exiger(zips.Count == 25 && ecarts.Count == 0 && sansAccuse == 0, $"PLIEUSE : {zips.Count} vrais ZIP de {greffes.Count} greffes, {flux} enveloppes et {pieces} PDF, flux, références, pièces et accusés identiques octet pour octet "
            + $"à RIG v2, {ecarts.Count} écart{(sansAccuse == 0 ? "" : $", {sansAccuse} accusé(s) introuvable(s)")}{Liste(ecarts)}");

        // --- 2. Les plis au centre.
        var pays = (await Brutes(Dev("RIG_DEV"), "SELECT * FROM PAYS")).Count;
        int plis = 0, bis = 0;
        var refus = new List<string>();
        foreach (var g in greffes)
        {
            var r = await PlieuseGagi.IntegrerAsync(centre, commune, commune, g, _ => Task.FromResult<string?>("PAYS"), new DateTime(2026, 2, 17, 21, 0, 0), ct);
            plis += r.Plis; refus.AddRange(r.Erreurs);
        }
        await Sql(baseCommune.Connexion, "UPDATE edi.FluxEntrant SET Etat = 1 WHERE CodeEdi = 'PLIEUSE'");   // coupure entre le centre et la base commune
        foreach (var g in greffes) bis += (await PlieuseGagi.IntegrerAsync(centre, commune, commune, g, _ => Task.FromResult<string?>("PAYS"), new DateTime(2026, 2, 17, 21, 5, 0), ct)).Plis;
        var auCentre = (await Lignes(baseCentre.Connexion, "SELECT (SELECT COUNT(*) FROM dbo.IMP_ENVELOPPE), (SELECT COUNT(*) FROM dbo.IMP_FICHIER), (SELECT COUNT(DISTINCT IENV_CIP_REF_CLIENT) FROM dbo.IMP_ENVELOPPE)"))[0];
        Exiger(pays > 0 && refus.Count == 0 && plis == flux && bis == flux && auCentre == $"{flux} | {pieces} | {flux}", $"PLIEUSE : {plis} plis et {pieces} fichiers créés au centre (vrai schéma), rejoués après coupure sans doublon ({auCentre}){Liste(refus)}");

        // --- 3. Le suivi, puis les statuts : de vrais fichiers refaits.
        await FichiersRefaitsAsync("PLIEUSE_SUIVI", "ReponseEnveloppe", 8);
        await FichiersRefaitsAsync("POSTE_STATUTS", "ReponseSuiviEnveloppe", 8);

        async Task FichiersRefaitsAsync(string code, string element, int combien)
        {
            var faux = new List<string>();
            var vrais = await Brutes(edi, $"""
                SELECT TOP ({combien}) FICSOR_ID_FICSOR, FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM FICHIER_SORTANT WHERE FICSOR_CODE_EDI = '{code}' AND FICSOR_ETAT = 3 AND FICSOR_DATE_CREATION >= '20260216'
                  AND FICSOR_FICHIER IS NOT NULL ORDER BY {AuSort("FICSOR_ID_FICSOR")}
                """);
            int refaits = 0, reponses = 0, remises = 0;
            foreach (var f in vrais)
            {
                await Sql(baseCentre.Connexion, "DELETE dbo.IMP_FICHIER; DELETE dbo.SUIVI_ENVELOPPE; DELETE dbo.IMP_ENVELOPPE;");
                await Sql(baseCommune.Connexion, "DELETE edi.PieceJointeEntrant; DELETE edi.FluxEntrant; DELETE edi.PieceJointeSortant; DELETE edi.FluxSortant; DELETE edi.FichierSortant;");
                var nom = (string)f[1]!;
                var (nomXml, xml) = Dezipper((byte[])f[2]!).Single();
                var lot = XElement.Load(new MemoryStream(xml)).Elements(element).ToList();
                // L'enveloppe de chaque reponse : le flux sortant du fichier (RIG_ID et « E<enveloppe> <demande> »).
                var origines = (await Brutes(edi, "SELECT FLUSOR_RIG_ID, FLUSOR_REFERENCE, RTRIM(FLUSOR_CODE_GREFFE) FROM FLUX_SORTANT WHERE FLUSOR_ID_FICSOR = @f ORDER BY FLUSOR_ID_FLUSOR", ("@f", f[0])))
                    .Select(o => (Rig: (int)o[0]!, Env: int.Parse(Regex.Match((string)o[1]!, @"E(\d{10}) ").Groups[1].Value, CultureInfo.InvariantCulture), Demande: ((string)o[1]!).Split(' ')[^1], Greffe: (string)o[2]!)).ToList();
                if (origines.Count != lot.Count) { faux.Add($"{nom} : {lot.Count} réponses, {origines.Count} flux"); continue; }
                var greffe = origines[0].Greffe;
                foreach (var r in lot)
                {
                    var o = origines.First(x => x.Demande == r.Element("IdEnveloppeExpediteur")!.Value );
                    origines.Remove(o);
                    var t = r.Element("Traitement");
                    var matrice = (t ?? r).Element("DataMatrix")?.Value ?? "";
                    var timbre = matrice.StartsWith('%') ? matrice : null;
                    var barre = matrice.Length > 0 && timbre is null ? matrice : null;
                    var imprimee = t is null ? (matrice.Length > 0 ? new DateTime(2026, 2, 1) : null) : Le(t, "DateImpression");
                    await Sql(baseCentre.Connexion, """
                        IF NOT EXISTS (SELECT 1 FROM dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE = @id)
                        BEGIN
                            SET IDENTITY_INSERT dbo.IMP_ENVELOPPE ON;
                            INSERT INTO dbo.IMP_ENVELOPPE (IENV_ID_IMP_ENVELOPPE, IENV_BLOC_ADRESSE, IENV_DELETED, IENV_CODEGREFFE, IENV_NUM_DEMANDE, IENV_ETAT, IENV_NOM_FILE_RIG, IENV_NB_PAGES, IENV_NB_FEUILLE, IENV_POIDS, IENV_DATE_IMPRESSION,
                                IENV_DATAMATRIX_TIMBRE, IENV_CODE_BARRE, IENV_CIP_TYPE_ENVOI, IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_DEPOT, IENV_CIP_ERREUR_CODE_RETOUR_ANNONCE_DEPOT, IENV_DATE_MAX_ENVOI, IENV_DATE_CREATION, IENV_DATE_AFFRANCHISSEMENT,
                                IENV_PRIX_AFFRANCHISSEMENT, IENV_DATE_DISTRIBUTION, IENV_CIP_ID_PLI, IENV_TYPE_TIMBRE, IENV_PHASE)
                            VALUES (@id, '', 0, @g, @d, 'M', 'GAGI', @p, @f, @poids, @imp, COALESCE(@timbre, @refuse), @barre, CASE WHEN @timbre IS NULL AND @refuse IS NULL THEN '0' ELSE '1' END, @imp, CASE WHEN @refuse IS NULL THEN NULL ELSE 'KO' END,
                                @max, ISNULL(@cree, '20260201'), @aff, @prix, @remise, @cip, '3', 'CREEE');
                            SET IDENTITY_INSERT dbo.IMP_ENVELOPPE OFF;
                        END
                        """, ("@id", o.Env), ("@g", greffe), ("@d", o.Demande), ("@p", (int?)t?.Element("NbPages")), ("@f", (int?)t?.Element("NbFeuilles") ?? 1), ("@poids", (int?)t?.Element("Poids")), ("@imp", imprimee),
                        ("@timbre", timbre), ("@refuse", matrice.Length == 0 && imprimee is not null ? "%REFUSE" : null), ("@barre", barre), ("@max", t is null ? null : Le(t, "DateMaxTimbre")), ("@cree", t is null ? null : Le(t, "DatePriseEnCompte")),
                        ("@aff", t is null ? null : Le(t, "DateAffranchissement")), ("@prix", (decimal?)t?.Element("PrixAffranchissement")), ("@remise", t is null ? null : Le(t, "DateDistribution")), ("@cip", r.Element("CpiIdPli")?.Value));
                    if (t is not null && Le(t, "DateDistribution") is not null) remises++;
                    // L'enveloppe d'origine recue du greffe ; une suppression sans origine n'en a pas (CpiIdPli vide).
                    if (r.Element("CpiIdPli") is not { Value.Length: 0 })
                        await Sql(baseCommune.Connexion, "INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, Type, RigId, Flux, Reference, CreeLe) VALUES ('PLIEUSE', @g, 2, 'XML', @id, @x, '', '20260201')", ("@g", greffe), ("@id", o.Env),
                            ("@x", Encoding.UTF8.GetBytes(new XElement("EnveloppeType", new XElement("CodeExpediteur", r.Element("CodeExpediteur")!.Value), new XElement("IdEnveloppe", r.Element("IdEnveloppeExpediteur")!.Value)).ToString())));
                    var suivis = r.Elements("TraitementSuiviEnveloppe").ToList();
                    for (var i = 0; i < suivis.Count; i++)
                        await Sql(baseCentre.Connexion, """
                            SET IDENTITY_INSERT dbo.SUIVI_ENVELOPPE ON;
                            INSERT INTO dbo.SUIVI_ENVELOPPE (SVE_ID_SUIVI_ENVELOPPE, SVE_IENV_ID_IMP_ENVELOPPE, SVE_DATE_DEPOT, SVE_CODE_STATUT, SVE_DATE_HEURE_CHANGEMENT_STATUT, SVE_SITE_CHANGEMENT_STATUT, SVE_DATE_HEURE_ENREGISTREMENT_AMITEL, SVE_IS_NEW)
                            VALUES (@id, @e, @d, @c, @le, @s, @en, 1);
                            SET IDENTITY_INSERT dbo.SUIVI_ENVELOPPE OFF;
                            """, ("@id", i == 0 ? o.Rig : -(o.Rig + i * 20000000)), ("@e", o.Env), ("@d", Le(suivis[i], "DateDepot")), ("@c", suivis[i].Element("CodeStatut")!.Value), ("@le", Le(suivis[i], "DateChangementStatut")),
                            ("@s", suivis[i].Element("SiteChangementStatut")?.Value ?? ""), ("@en", Le(suivis[i], "DateEnregistrementAmitel")));
                }
                var le = code == "POSTE_STATUTS" ? Moment(Regex.Match(nom, @"\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d-\d{3}").Value, "yyyy-MM-dd_HH-mm-ss-fff") : Moment(nom.Split('.')[2], "yyyyMMddHHmmssfff");
                var ecrits = code == "POSTE_STATUTS" ? await PlieuseGagi.StatutsAsync(centre, commune, commune, greffe, le, ct) : await PlieuseGagi.SuivreAsync(centre, commune, commune, greffe, le, ct);
                var construits = await PlieuseGagi.ConstruireAsync(commune, greffe, le, ct);
                if (construits.Count != 1) { faux.Add($"{nom} : {construits.Count} fichiers construits, {ecrits} flux pour {lot.Count} réponses"); continue; }
                var (nomRefait, refait) = Dezipper(construits[0].Contenu).Single();
                // L'ordre des reponses est celui des identifiants de flux : la V2 parcourt les enveloppes dans l'ordre rendu par SQL Server, sans ORDER BY.
                static string SansPremier(string n) => Regex.Replace(n, @"_LaPoste_\d+_", "_LaPoste_N_");
                if (SansPremier(construits[0].Nom) != SansPremier(nom) || SansPremier(nomRefait) != SansPremier(nomXml)) faux.Add($"{nom} : nommé {construits[0].Nom} ({nomRefait} au lieu de {nomXml})");
                static string[] Blocs(byte[] o, string e) => [.. Regex.Split(Encoding.UTF8.GetString(o), $@"(?=  <{e}>)").Select((b, i) => i == 0 ? b : b[..(b.IndexOf($"</{e}>", StringComparison.Ordinal) + e.Length + 3)]).Order(StringComparer.Ordinal)];
                var (la, ici) = (Blocs(xml, element), Blocs(refait, element));
                if (xml.Length != refait.Length || !la.SequenceEqual(ici)) faux.Add($"{nom} : {la.Except(ici).Count()} réponse(s) différente(s) sur {lot.Count}, {xml.Length} octets pour RIG v2, {refait.Length} pour la V3 ; ex. {Masque(la.Except(ici).FirstOrDefault())} /// {Masque(ici.Except(la).FirstOrDefault())}");
                if ((code == "POSTE_STATUTS" ? await PlieuseGagi.StatutsAsync(centre, commune, commune, greffe, le, ct) : await PlieuseGagi.SuivreAsync(centre, commune, commune, greffe, le, ct)) != 0 || (await PlieuseGagi.ConstruireAsync(commune, greffe, le, ct)).Count != 0)
                    faux.Add($"{nom} : un second passage le refait");
                refaits++; reponses += lot.Count;
            }
            static string Masque(string? x) => x is null ? "-" : Regex.Replace(Regex.Replace(x, @"\s+", " "), @"<(IdEnveloppeExpediteur|DataMatrix|CpiIdPli)>[^<]*", "<$1>…");
            Exiger(refaits == combien && faux.Count == 0, $"{code} : {refaits} vrais fichiers refaits, {reponses} enveloppes{(remises > 0 ? $" dont {remises} remises" : "")}, mêmes noms, mêmes octets réponse par réponse, second passage vide, {faux.Count} écart{Liste(faux)}");
        }

        // --- 4. Les preuves et accuses rendus.
        await Sql(baseCommune.Connexion, "DELETE edi.PieceJointeSortant; DELETE edi.FluxSortant; DELETE edi.FichierSortant;");
        var rendues = await Brutes(edi, $"""
            SELECT TOP (15) RTRIM(FLUSOR_CODE_GREFFE), FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_FLUX, PIJOSO_PIECE_NOM, PIJOSO_PIECE_JOINTE, FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM FLUX_SORTANT
            JOIN PIECE_JOINTE_SORTANT ON PIJOSO_ID_FLUSOR = FLUSOR_ID_FLUSOR JOIN FICHIER_SORTANT ON FICSOR_ID_FICSOR = FLUSOR_ID_FICSOR
            WHERE FLUSOR_CODE_EDI = 'POSTE_PREUVE_DEPOT' AND FLUSOR_DATE_CREATION >= '20260216' AND FICSOR_FICHIER IS NOT NULL ORDER BY {AuSort("FLUSOR_ID_FLUSOR")}
            """);
        var mauvaises = new List<string>();
        foreach (var p in rendues)
        {
            var mots = ((string)p[2]!).Split(' ');
            await Sql(baseCentre.Connexion, """
                SET IDENTITY_INSERT dbo.IMP_ENVELOPPE ON;
                IF NOT EXISTS (SELECT 1 FROM dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE = @id) INSERT INTO dbo.IMP_ENVELOPPE (IENV_ID_IMP_ENVELOPPE, IENV_BLOC_ADRESSE, IENV_DELETED, IENV_CODEGREFFE, IENV_NUM_DEMANDE, IENV_TYPE_TIMBRE, IENV_DATE_CREATION, IENV_ETAT, IENV_PHASE) VALUES (@id, '', 0, @g, @d, '3', '20260201', 'M', 'CREEE');
                SET IDENTITY_INSERT dbo.IMP_ENVELOPPE OFF;
                """, ("@id", p[1]), ("@g", p[0]), ("@d", mots[^1]));
            await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync())
            {
                await PlieuseGagi.GarderPreuveAsync(centre, commune, tx, new((string)p[0]!, (int)p[1]!, true, string.Join(' ', mots[1..^2]), "", (string)p[4]!, (byte[])p[5]!, (byte[])p[3]!), DateTime.Now, ct);
                await tx.CommitAsync();
            }
            if (await Scalaire(baseCommune.Connexion, "SELECT TOP (1) Reference FROM edi.FluxSortant ORDER BY Id DESC") as string != (string)p[2]!) mauvaises.Add($"{p[6]} : référence");
            var fichier = (await PlieuseGagi.ConstruireAsync(commune, (string)p[0]!, DateTime.Now, ct)).Single();
            var (la, ici) = (Dezipper((byte[])p[7]!).OrderBy(e => e.Nom).ToList(), Dezipper(fichier.Contenu).OrderBy(e => e.Nom).ToList());
            if (fichier.Nom != (string)p[6]! || !la.Select(e => e.Nom).SequenceEqual(ici.Select(e => e.Nom))) mauvaises.Add($"{p[6]} : nommé {fichier.Nom} ({string.Join(", ", ici.Select(e => e.Nom))} au lieu de {string.Join(", ", la.Select(e => e.Nom))})");
            else mauvaises.AddRange(la.Zip(ici).Select(c => Differe((string)p[6]! + "/" + c.First.Nom, c.First.Octets, c.Second.Octets)).OfType<string>());
        }
        Exiger(rendues.Count == 15 && mauvaises.Count == 0, $"POSTE_PREUVE_DEPOT : {rendues.Count} vraies pièces rendues à leur greffe, référence, nom du ZIP, JSON et PDF identiques octet pour octet, {mauvaises.Count} écart{Liste(mauvaises)}");
    }
}
