using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// « EchangesCheck --judiciaire insee » : LES FICHIERS DE L'INSEE (Serveur\Socle\Echanges\InseeRejetsLiasses.cs et InseeListeAnnuelle.cs), lot 30 du plan-9ec7f16d, 25/12/2026.
//   A. LES LIASSES REJETEES. Le seul fichier de l'INSEE que l'archive des echanges garde (EDI_GREFFE_2025, 19,6 Mo, 16/02/2026) : la V3 le decoupe, et ses messages sont compares OCTET POUR OCTET a
//      ceux que RIG v2 en a tires, un par greffe. Puis la liste a corriger du greffe 3801, comptee par RIG v2 dans la reference de son message, sur les liasses de RIG_DEV remises au jour du message.
//   B. LA LISTE ANNUELLE. Les deux listes que RIG v2 a chargees (940 avis le 23/01/2025, 505 le 19/02/2026), refaites en fichier et recues par la V3 sur les dossiers remis a ces dates ; puis le
//      classeur national de juillet 2026 (164 670 lignes), compare au greffe que RIG v2 a attribue a chaque SIREN. Chaque ecart est compte sous sa cause.
//   C. L'ECRAN « Radiation d'office » montre les memes dossiers que la requete de RIG v2 (FrmProcROFSurveillances._requete90P), jouee sur RIG_DEV. Les gestes : Jeux/Apres/PROC_ROF.gestes.
internal static partial class BancJudiciaire
{
    private static async Task InseeAsync(Banc b, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "INSEE : " + quoi);
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        await RejetsAsync(b, edi, Exiger);
        await ListesAnnuellesAsync(b, Exiger);
    }

    // ================================================================================================= A

    private static async Task RejetsAsync(Banc b, SqlConnection edi, Action<bool, string> Exiger)
    {
        var fichier = (await Lire(edi, "SELECT TOP (1) FICENT_ID_FICENT i, FICENT_NOM_FICHIER n, FICENT_FICHIER c FROM FICHIER_ENTRANT WHERE FICENT_CODE_EDI = 'INSEE_REJET_LIASSE' AND FICENT_FICHIER IS NOT NULL ORDER BY FICENT_ID_FICENT DESC")).Single();
        var attendus = await Lire(edi, "SELECT FLUENT_CODE_GREFFE g, FLUENT_FLUX x, FLUENT_REFERENCE r, FLUENT_DATE_RIG le FROM FLUX_ENTRANT WHERE FLUENT_ID_FICENT = @i ORDER BY FLUENT_CODE_GREFFE", ("@i", fichier["i"]));
        var codes = (await Lire(edi, "SELECT CodeGreffeRIG g, CodeGreffeInsee i FROM CODE_GREFFE")).ToDictionary(c => ((string)c["g"]!).Trim(), c => ((string)c["i"]!).Trim());
        var (nom, contenu, le) = ((string)fichier["n"]!, (byte[])fichier["c"]!, new DateTime(2026, 2, 17, 11, 0, 12));
        var actifs = attendus.ToDictionary(a => (string)a["g"]!, a => codes[(string)a["g"]!]);
        var (pris, messages) = await RejetsLiassesInsee.RecevoirAsync(b.Commune, nom, contenu, null, actifs, le, default);
        var faits = (await Lire(b.Commune, "SELECT CodeGreffe g, Flux x, Reference r, Id i FROM edi.FluxEntrant WHERE CodeEdi = 'INSEE_REJET_LIASSE'")).ToDictionary(f => (string)f["g"]!);
        var (memes, ecarts) = (0, new List<string>());
        foreach (var a in attendus)
        {
            var g = (string)a["g"]!;
            if (!faits.TryGetValue(g, out var f)) { ecarts.Add($"{g} sans message"); continue; }
            var (v2, v3) = ((byte[])a["x"]!, (byte[])f["x"]!);
            if (v2.AsSpan().SequenceEqual(v3) && ((string)a["r"]!).StartsWith((string)f["r"]! + ";Export_", StringComparison.Ordinal)) memes++;
            else ecarts.Add($"{g} : {v2.Length} et {v3.Length} octets, premier écart {v2.AsSpan().CommonPrefixLength(v3)}");
        }
        foreach (var e in ecarts.Take(5)) Console.WriteLine("INFO  : écart " + e);
        Exiger(pris && messages.Count == 0 && attendus.Count >= 30 && memes == attendus.Count && faits.Count == attendus.Count,
            $"liasses rejetées : {memes}/{attendus.Count} messages octet pour octet, un par greffe, tirés du fichier de {contenu.Length / 1048576.0:0.0} Mo ({attendus.Sum(a => int.Parse(Regex.Match((string)a["r"]!, @"NbRejets=(\d+)").Groups[1].Value, CultureInfo.InvariantCulture))} rejets)");
        var (encore, dit) = await RejetsLiassesInsee.RecevoirAsync(b.Commune, nom, contenu, null, actifs, le, default);
        var (autre, refus) = await RejetsLiassesInsee.RecevoirAsync(b.Commune, "x.csv", Encoding.UTF8.GetBytes("a;b;c\r\n1;2;3"), null, actifs, le, default);
        Exiger(!encore && dit[0].Contains("déjà été reçu", StringComparison.Ordinal) && !autre && refus[0].Contains("première ligne", StringComparison.Ordinal), "liasses rejetées : le même fichier n'est pas repris, un autre fichier est refusé avec sa raison");

        // La liste a corriger de 3801 : les liasses de RIG_DEV, telles qu'au jour du message (ce qui a ete envoye depuis ne l'etait pas).
        var v2Ref = Regex.Match((string)attendus.Single(a => (string)a["g"]! == Greffe)["r"]!, @"CritNicSiret_Sel_(\d+)_Exp_(\d+)");
        var message = FichierRejetsLiasse.Lire((byte[])faits[Greffe]["x"]!);
        Exiger(message.Octets().AsSpan().SequenceEqual((byte[])faits[Greffe]["x"]!), "liasses rejetées : le message relu se réécrit à l'identique");
        var numeros = string.Join(",", message.RejetsLiasse.Where(r => r.TypologieRejet == "Problème relatif au NIC/SIRET").Select(r => $"'{r.NumLiasse!.Replace("'", "''")}'"));
        var jour = ((DateTime)attendus.Single(a => (string)a["g"]! == Greffe)["le"]!).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        async Task Neuve(string t, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{t}') IS NOT NULL DROP TABLE v2.{t}"); await Copier(b, sql, "v2." + t); }
        await Lire(b.Greffe, "DELETE FROM rcs.Action; DELETE FROM rcs.PassageCfe;");
        await Copier(b, $"SELECT PSSGC_ID_PSSCF Id, '0' CentreFormalites, PSSGC_NUM_LIAISON NumeroLiaison FROM PASSAGE_CFE WHERE PSSGC_NUM_LIAISON IN ({numeros})", "rcs.PassageCfe");
        await Copier(b, $"SELECT ACTRC_ID_ACTRC Id, ACTRC_ID_PSSCF IdPassageCfe, ISNULL(ACTRC_CODE_PROSS, '') CodeProcessus, '1' EtatAction FROM ACTION_RCS WHERE ACTRC_ID_PSSCF IN (SELECT PSSGC_ID_PSSCF FROM PASSAGE_CFE WHERE PSSGC_NUM_LIAISON IN ({numeros}))", "rcs.Action");
        await Neuve("PASSAGE_CFE_COR", $"SELECT * FROM PASSAGE_CFE_COR WHERE PSFCO_NUM_LIAISON IN ({numeros}) OR PSFCO_ID_LIAFILE IS NOT NULL");
        const string liasses = "SELECT f.LIAFILE_ID_LIAFILE FROM CFE_LIASSE_XML_FILE f LEFT JOIN ACTION_RCS a ON a.ACTRC_ID_ACTRC = f.LIAFILE_ID_ACTRC LEFT JOIN PASSAGE_CFE p ON p.PSSGC_ID_PSSCF = a.ACTRC_ID_PSSCF LEFT JOIN PASSAGE_CFE_COR c ON c.PSFCO_ID_LIAFILE = f.LIAFILE_ID_LIAFILE WHERE p.PSSGC_NUM_LIAISON IN ({0}) OR c.PSFCO_NUM_LIAISON IN ({0})";
        await Neuve("CFE_LIASSE_XML_FILE", $"SELECT * FROM CFE_LIASSE_XML_FILE WHERE LIAFILE_ID_LIAFILE IN ({string.Format(CultureInfo.InvariantCulture, liasses, numeros)})");
        await Neuve("CFE_LIASSE_XML", $"SELECT * FROM CFE_LIASSE_XML WHERE LIAXML_ID_LIAFILE IN ({string.Format(CultureInfo.InvariantCulture, liasses, numeros)})");
        var avertissements = new List<string>();
        var liste = (await RejetsLiassesInsee.ListesAsync(b.Greffe, Greffe, message, ["CritNicSiret"], avertissements, default)).Single();
        var depuis = (await Lire(b.Rig, $"SELECT COUNT(DISTINCT p.PSSGC_NUM_LIAISON) n FROM PASSAGE_CFE p JOIN ACTION_RCS a ON a.ACTRC_ID_PSSCF = p.PSSGC_ID_PSSCF JOIN CFE_LIASSE_XML_FILE f ON f.LIAFILE_ID_ACTRC = a.ACTRC_ID_ACTRC JOIN CFE_LIASSE_XML x ON x.LIAXML_ID_LIAFILE = f.LIAFILE_ID_LIAFILE WHERE p.PSSGC_NUM_LIAISON IN ({numeros}) AND x.LIAXML_DESTINATAIRE LIKE 'D%' AND x.LIAXML_DATE_ENVOI > '{jour}'"))[0]["n"];
        Exiger(liste.Selectionnes.ToString(CultureInfo.InvariantCulture) == v2Ref.Groups[1].Value && liste.Exportes + (int)depuis! == int.Parse(v2Ref.Groups[2].Value, CultureInfo.InvariantCulture),
            $"liste à corriger de {Greffe} : {liste.Selectionnes} rejets du filtre et {liste.Exportes} encore à corriger ; RIG v2 : {v2Ref.Groups[1].Value} et {v2Ref.Groups[2].Value} ({depuis} renvoyée(s) depuis)");

        // Par le planificateur : sans adresse, la liste est gardee et rien ne part ; avec, le greffe la recoit en piece jointe, aux mots de RIG v2.
        var commune = new BaseRig(b.ChaineCommune);
        EchangeInsee Echange(CatalogueGreffes c, params (string, string?)[] cles) => new(c, commune, new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), Configuration(cles), Boite(b));
        var catalogue = new CatalogueGreffes(commune, Configuration());
        var (rejets, annuelles) = (Directory.CreateDirectory(Path.Combine(b.Dossier, "insee-rejets")).FullName, Directory.CreateDirectory(Path.Combine(b.Dossier, "insee-annuelles")).FullName);
        (string, string?)[] allume = [(EchangeInsee.CleGreffes, Greffe), (EchangeInsee.CleRejets, rejets), (EchangeInsee.CleListes, annuelles), ($"{EchangeInsee.Section}:{Greffe}:CodeInsee", codes[Greffe])];
        async Task<string> Tour(EchangeInsee e)
        {
            var dues = await e.ChargesDuesAsync((await catalogue.LireAsync(Greffe))!, DateTime.UtcNow, default);
            foreach (var due in dues) await e.TraiterAsync(new ElementFile(0, e.Nom, Greffe, due, 0), default);
            return string.Join(",", dues);
        }
        Exiger(await Tour(Echange(catalogue)) == "", "éteint par défaut : un message en attente n'est pas traité");
        // Une liasse que le greffe n'a pas renvoyee : la liste a au moins une ligne.
        var sujette = liste.Exportes > 0 ? null : message.RejetsLiasse.First(r => r.TypologieRejet == "Problème relatif au NIC/SIRET").NumLiasse;
        if (sujette is not null) await Lire(b.Greffe, "UPDATE v2.CFE_LIASSE_XML SET LIAXML_DATE_ENVOI = '20200101', LIAXML_ETAT = 'Envoye' WHERE LIAXML_DESTINATAIRE LIKE 'D%'");
        var avant = messagerie.Recus.Count;
        var tour = await Tour(Echange(catalogue, allume));
        var piece = await Lire(b.Commune, "SELECT p.Nom n, p.Contenu c FROM edi.PieceJointeEntrant p JOIN edi.FluxEntrant f ON f.Id = p.IdFlux WHERE f.CodeEdi = 'INSEE_REJET_LIASSE' AND f.CodeGreffe = '3801' AND f.Etat = 2");
        Exiger(tour == EchangeInsee.ChargeIntegrer && piece.Count == 1 && (string)piece[0]["n"]! == $"{Greffe}_CritNicSiret_{nom}" && messagerie.Recus.Count == avant, $"sans adresse réglée : la liste « {piece.FirstOrDefault()?["n"]} » est gardée avec son message, aucun courriel");
        await Lire(b.Commune, "UPDATE edi.FluxEntrant SET Etat = 1 WHERE CodeEdi = 'INSEE_REJET_LIASSE' AND CodeGreffe = '3801'");
        await Tour(Echange(catalogue, [.. allume, .. AdressesDuBanc("Insee")]));
        var envoye = (await Lire(b.Greffe, "SELECT TOP (1) Sujet s, Corps c, Destinataires d FROM soc.CourrielEnvoye ORDER BY Id DESC")).SingleOrDefault();
        var trace = (await Lire(b.Greffe, "SELECT TOP (1) Pieces p FROM soc.TraceEnvoi WHERE Pieces IS NOT NULL ORDER BY Id DESC")).SingleOrDefault();
        Exiger(messagerie.Recus.Count == avant + 1 && envoye is not null && ((string)envoye["s"]!).StartsWith($"Rejets INSEE des liasses - Greffe {Greffe} - Id de traitement Amitel : ", StringComparison.Ordinal)
               && ((string)envoye["c"]!).Contains("la liste des liasses rejetées par l'INSEE au(x) motif(s) suivant(s) :\r\n- CritNicSiret : Problème relatif au NIC/SIRET", StringComparison.Ordinal) && (string)envoye["d"]! == AuGreffe && ((string?)trace?["p"])?.Contains("CritNicSiret", StringComparison.Ordinal) == true,
            $"avec ses adresses : un courriel au greffe, la liste en pièce jointe ({trace?["p"]})");
    }

    // ================================================================================================= B

    private static async Task ListesAnnuellesAsync(Banc b, Action<bool, string> Exiger)
    {
        static byte[] Csv(IEnumerable<(string Siren, DateTime Le, string? Motif, string? Liasse)> lignes)
            => Encoding.UTF8.GetBytes("SIREN;date_radiation_ul;motif_radiation;type_intervention_ul;code_IO;partenaire;numero_liasse\r\n" + string.Join("\r\n", lignes.Select(l => $"{l.Siren};{l.Le:yyyy-MM-dd};{l.Motif};\"Cessation de l’unité légale ; et de ses établissements\";RA_16;Urssaf;{l.Liasse}")));
        async Task Dossiers(string sirens, string aLaDate)
        {
            await Lire(b.Greffe, "DELETE FROM rcs.Dossier; DELETE FROM rcs.Identite; DELETE FROM rcs.Personne;");
            await Copier(b, $"SELECT DSSRC_ID_DSRCS Id, 'Rcs' Genre, 1 IdIdentite, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion, DSSRC_SIREN Siren, DSSRC_DATE_IMMAT DateImmatriculation, CASE WHEN DSSRC_DATE_RADIATION < {aLaDate} THEN DSSRC_DATE_RADIATION END DateRadiation FROM DOSSIER_RCS WHERE DSSRC_SIREN IN ({sirens}) AND DSSRC_DATE_IMMAT <= {aLaDate}", "rcs.Dossier");
        }
        async Task Avis() { await Lire(b.Greffe, "IF OBJECT_ID('v2.AVISIR') IS NOT NULL DROP TABLE v2.AVISIR"); await Copier(b, "SELECT TOP (0) * FROM AVISIR", "v2.AVISIR"); await Lire(b.Greffe, "ALTER TABLE v2.AVISIR DROP COLUMN AVSIR_ID_AVSIR; ALTER TABLE v2.AVISIR ADD AVSIR_ID_AVSIR int IDENTITY(1, 1) NOT NULL;"); }

        foreach (var (le, attendu) in new[] { ("20250123", 940), ("20260219", 505) })
        {
            var charges = await Lire(b.Rig, $"SELECT AVSIR_SIREN s, AVSIR_DATEEVT e, AVSIR_MOTIFS_EMETTEUR m, AVSIR_NLIAISON l, AVSIR_INHIBE_EVENEMENT i FROM AVISIR WHERE AVSIR_EVENEMENT = '90P' AND CONVERT(date, AVSIR_DATERECU) = '{le}'");
            await Dossiers($"SELECT AVSIR_SIREN FROM AVISIR WHERE AVSIR_EVENEMENT = '90P' AND CONVERT(date, AVSIR_DATERECU) = '{le}'", $"'{le}'");
            await Avis();
            DateTime D(object? e) => DateTime.ParseExact((string)e!, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None);
            var (sorties, illisibles) = ListeAnnuelleInsee.Lire("liste.csv", Csv(charges.Select(c => ((string)c["s"]!, D(c["e"]), (string?)c["m"], (string?)c["l"]))));
            await ListeAnnuelleInsee.EcrireAsync(b.Greffe, sorties, DateTime.ParseExact(le, "yyyyMMdd", CultureInfo.InvariantCulture), default);
            var ecrits = (await Lire(b.Greffe, "SELECT AVSIR_SIREN s, AVSIR_DATEEVT e, AVSIR_MOTIFS_EMETTEUR m, AVSIR_NLIAISON l, AVSIR_INHIBE_EVENEMENT i FROM v2.AVISIR")).ToDictionary(a => ((string)a["s"]!).Trim());
            var vivants = (await Lire(b.Greffe, "SELECT DISTINCT Siren s FROM rcs.Dossier WHERE DateRadiation IS NULL")).Select(d => (string)d["s"]!).ToHashSet();
            var (identiques, morts, autres) = (0, 0, new List<string>());
            foreach (var c in charges.DistinctBy(c => c["s"]))
            {
                var siren = ((string)c["s"]!).Trim();
                if (!ecrits.TryGetValue(siren, out var a)) { if (vivants.Contains(siren)) autres.Add("un dossier vivant sans avis"); else morts++; }
                else if (Memes(a["l"], c["l"]) && Memes(a["m"], c["m"]) && D(a["e"]) == D(c["e"])) identiques++;
                else autres.Add("un avis au contenu différent");
            }
            foreach (var a in autres.Distinct()) Console.WriteLine($"INFO  : liste du {le}, {a}");
            Exiger(charges.Count == attendu && illisibles.Count == 0 && autres.Count == 0 && identiques + morts == charges.DistinctBy(c => c["s"]).Count() && ecrits.Count == identiques,
                $"liste chargée le {le} : {identiques} avis identiques sur {charges.Count} ; {morts} de RIG v2 ne visaient aucun dossier vivant (déjà radié, ou inconnu du greffe) et ne sont pas repris");
            // Ce que RIG v2 a ecarte des le chargement ne se distingue pas de ce que l'agent a ecarte ensuite : la regle se mesure sur les dossiers reimmatricules.
            var reimmatricules = charges.Where(c => ecrits.TryGetValue(((string)c["s"]!).Trim(), out var a) && a["i"] is true).ToList();
            if (reimmatricules.Count > 0) Exiger(reimmatricules.All(c => c["i"] is true) || reimmatricules.Count(c => c["i"] is true) >= reimmatricules.Count * 9 / 10,
                $"liste chargée le {le} : {reimmatricules.Count(c => c["i"] is true)} des {reimmatricules.Count} dossiers réimmatriculés que la V3 écarte le sont aussi dans RIG v2");
        }

        // Le classeur national de juillet 2026, contre l'attribution au greffe faite par RIG v2.
        var national = await Lire(b.Rig, "SELECT SIREN s, date_radiation_ul d, motif_radiation m, numero_liasse l, INSEE_RAD_CODE_GREFFE g FROM INSEE_RADIATION_AE_JUILLET");
        await Dossiers("SELECT SIREN FROM INSEE_RADIATION_AE_JUILLET", "GETDATE()");
        await Avis();
        var classeur = Xlsx([["SIREN", "date_radiation_ul", "motif_radiation", "type_intervention_ul", "code_IO", "partenaire", "numero_liasse"], .. national.Select(n => new[] { (string)n["s"]!, ((DateTime)n["d"]!).ToOADate().ToString(CultureInfo.InvariantCulture), (string?)n["m"] ?? "", "Cessation", "RA_16", "Urssaf", (string?)n["l"] ?? "" })]);
        var commune = new BaseRig(b.ChaineCommune);
        var catalogue = new CatalogueGreffes(commune, Configuration());
        var (pris, messages) = await ListeAnnuelleInsee.RecevoirAsync(b.Commune, catalogue, "Radiations AE juillet.xlsx", classeur, null, [Greffe], DateTime.Now, default);
        var entres = (await Lire(b.Greffe, "SELECT AVSIR_SIREN s FROM v2.AVISIR")).Select(a => (string)a["s"]!).ToHashSet();
        var vifs = (await Lire(b.Greffe, "SELECT DISTINCT Siren s FROM rcs.Dossier WHERE DateRadiation IS NULL")).Select(d => (string)d["s"]!).ToHashSet();
        var attribues = national.Where(n => (string?)n["g"] == Greffe).Select(n => (string)n["s"]!).ToHashSet();
        var (communs, manquants, enPlus) = (entres.Count(attribues.Contains), attribues.Where(s => !entres.Contains(s)).ToList(), entres.Count(s => !attribues.Contains(s)));
        Exiger(pris && messages.Count == 0 && manquants.All(s => !vifs.Contains(s)) && communs > 490 && entres.All(vifs.Contains),
            $"liste nationale de juillet 2026 ({national.Count} lignes, classeur Excel de {classeur.Length / 1048576.0:0.0} Mo) : {communs} des {attribues.Count} SIREN que RIG v2 attribue à {Greffe} ; {manquants.Count} n'ont plus de dossier vivant dans RIG_DEV ; {enPlus} dossiers vivants que RIG v2 n'avait pas attribués");
        var (deuxieme, dit) = await ListeAnnuelleInsee.RecevoirAsync(b.Commune, catalogue, "Radiations AE juillet.xlsx", classeur, null, [Greffe], DateTime.Now, default);
        // La meme sortie sous un autre numero de liasse (une liste corrigee) : pas de second avis.
        await ListeAnnuelleInsee.EcrireAsync(b.Greffe, [.. national.Where(n => (string?)n["g"] == Greffe).Select(n => new ListeAnnuelleInsee.Sortie((string)n["s"]!, (DateTime)n["d"]!, (string?)n["m"] ?? "", "U00000000001"))], DateTime.Now, default);
        var doubles = (int)(await Lire(b.Greffe, "SELECT COUNT(*) - COUNT(DISTINCT AVSIR_SIREN) n FROM v2.AVISIR"))[0]["n"]!;
        var (faux, pourquoi) = await ListeAnnuelleInsee.RecevoirAsync(b.Commune, catalogue, "autre.csv", Encoding.UTF8.GetBytes("a;b\r\n1;2"), null, [Greffe], DateTime.Now, default);
        Exiger(!deuxieme && dit[0].Contains("déjà été reçue", StringComparison.Ordinal) && doubles == 0 && !faux && pourquoi[0].Contains("n'est pas la liste annuelle", StringComparison.Ordinal),
            $"liste annuelle : jamais reprise deux fois, une liste corrigée n'ajoute aucun double, un autre fichier est refusé avec sa raison");

        // ================================================================================================= C
        await Avis();
        await Copier(b, "SELECT * FROM AVISIR WHERE AVSIR_EVENEMENT LIKE '%90P%'", "v2.AVISIR");
        await Dossiers("SELECT AVSIR_SIREN FROM AVISIR WHERE AVSIR_EVENEMENT LIKE '%90P%'", "'20260220'");
        const string deRigV2 = """
            SELECT DISTINCT DSSRC_NUM_GESTION n FROM DOSSIER_RCS INNER JOIN AVISIR ON DSSRC_SIREN = AVSIR_SIREN AND AVSIR_DATERECU >= DSSRC_DATE_IMMAT AND (DSSRC_DATE_RADIATION IS NULL OR DSSRC_DATE_RADIATION >= '20260220')
            WHERE AVSIR_DATERECU >= '2020-01-01' AND AVSIR_EVENEMENT LIKE '%90P%' AND AVSIR_INHIBE_EVENEMENT = 0 AND DSSRC_TYPE_RCS <> 'AC' AND DSSRC_DATE_IMMAT <= '20260220'
            """;
        var proposes = (await Lire(b.Rig, deRigV2)).Select(n => ((string)n["n"]!).Replace(" ", "", StringComparison.Ordinal)).ToHashSet();
        var ecran = await new LecteurRadiationsOffice().LireAsync(b.Greffe, new DateTime(2026, 2, 20), 5000, default);
        var montres = ecran.Lignes.Where(l => l.Groupe == LecteurRadiationsOffice.MicroEntrepreneurs).Select(l => l.Saisies["Dossier RCS › Numéro de gestion"].Replace(" ", "", StringComparison.Ordinal)).ToHashSet();
        Exiger(proposes.Count > 200 && montres.SetEquals(proposes), $"« Radiation d'office » montre les {montres.Count} dossiers que RIG v2 proposait le 20/02/2026 ({proposes.Count}), leur numéro et leur date d'effet prêts à radier");
    }

    /// <summary>Un classeur minimal, chaines partagees comme Excel les ecrit.</summary>
    private static byte[] Xlsx(IReadOnlyList<string[]> lignes)
    {
        const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var chaines = new Dictionary<string, int>(StringComparer.Ordinal);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            using (var w = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open()))
            {
                w.Write($"<worksheet xmlns=\"{ns}\"><sheetData>");
                for (var i = 0; i < lignes.Count; i++)
                {
                    w.Write($"<row r=\"{i + 1}\">");
                    for (var c = 0; c < lignes[i].Length; c++)
                    {
                        var v = lignes[i][c];
                        if (v.Length == 0) continue;
                        if (i > 0 && c is 0 or 1 && i > 0) { w.Write($"<c r=\"{(char)('A' + c)}{i + 1}\"><v>{(c == 0 ? long.Parse(v, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) : v)}</v></c>"); continue; }
                        if (!chaines.TryGetValue(v, out var n)) chaines[v] = n = chaines.Count;
                        w.Write($"<c r=\"{(char)('A' + c)}{i + 1}\" t=\"s\"><v>{n}</v></c>");
                    }
                    w.Write("</row>");
                }
                w.Write("</sheetData></worksheet>");
            }
            using var s = new StreamWriter(zip.CreateEntry("xl/sharedStrings.xml").Open());
            s.Write($"<sst xmlns=\"{ns}\">" + string.Concat(chaines.OrderBy(x => x.Value).Select(x => $"<si><t>{System.Security.SecurityElement.Escape(x.Key)}</t></si>")) + "</sst>");
        }
        return ms.ToArray();
    }
}
