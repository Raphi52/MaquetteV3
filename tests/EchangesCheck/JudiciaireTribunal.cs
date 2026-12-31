using System.Globalization;
using System.IO.Compression;
using System.Text;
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

// Section « ECHANGES JUDICIAIRES », LE TRIBUNAL DIGITAL (Serveur\Socle\Echanges\TribunalDigital.cs), lot 17 du plan-9ec7f16d :
//   A. vingt saisines TIREES AU SORT parmi celles recues depuis 2025. RIG v2 archive leur dossier hors de la base : le fichier du portail est refait
//      depuis ce qu'elle en a ecrit (type, numero, nom, affaire, paiement), son XML fonctionnel est le vrai quand l'archive des echanges le garde encore.
//      La V3 le prend et l'integre par son planificateur ; la saisine, la demande, l'affaire, l'arrivee, l'encaissement sont compares a RIG v2 ;
//   B. toutes les reponses dont l'archive garde les octets, recomposees par la V3 et comparees octet a octet a ce que RIG v2 a envoye ;
//   C. tous les retours du portail dont l'archive garde le contenu, rejoues ; les dates et l'etat compares a ceux de RIG v2 ;
//   D. les refus et leurs jumeaux.
internal static partial class BancJudiciaire
{
    private static async Task TribunalDigitalAsync(Banc b, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Tribunal digital : " + quoi);
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        var code = (await Lire(edi, "SELECT CodeClientExperian c, CodeAbonneExperian a, CodeGreffeExtelia x FROM CODE_GREFFE WHERE CodeGreffeRIG = @g", ("@g", Greffe)))[0];
        var (client, abonne, extelia) = (((string)code["c"]!).Trim(), ((string)code["a"]!).Trim(), ((string)code["x"]!).Trim());
        Console.WriteLine($"INFO  : Tribunal digital, {(await Lire(b.Rig, $"SELECT COUNT(*) n FROM DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_DATE_CREATION >= '{Depuis}'"))[0]["n"]} saisines reçues depuis 2025 dans RIG_DEV ; "
            + $"{(await Lire(b.Rig, "SELECT COUNT(*) n FROM TRIBUNAL_DIGITAL_ENVOI"))[0]["n"]} document envoyé par ce greffe au tribunal digital (EdiFluxTRID, non repris)");
        const string saisines = """
            SELECT c.*, d.DMND_NOM, d.DMND_CODE_PROSS, a.AFFRE_LIBELLE, r.ARRV_MODE_ARRIVEE, e.ENCMT_MONTANT, e.ENCMT_MODE_PAIEMENT, e.ENCMT_COMMENTAIRE, e.ENCMT_EXT_ID, e.ENCMT_EXT_DATE, e.ENCMT_DESIGNATION_PAYEUR, i.INSTN_NUM_ROLE
            FROM {0}DEMAT_TRIBUNAL_DIGITAL_CREFO c JOIN {0}DEMANDE d ON d.DMND_ID_DMND = c.DTDCREFO_ID_DMND LEFT JOIN {0}AFFAIRE a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE LEFT JOIN {0}ARRIVEE r ON r.ARRV_ID_ARRV = d.DMND_ID_ARRV
            LEFT JOIN {0}ENCAISSEMENT e ON e.ENCMT_ID_ARRV = d.DMND_ID_ARRV AND e.ENCMT_EXT_SOURCE = 'EDI' LEFT JOIN {0}INSTANCE i ON i.INSTN_ID_INSTN = c.DTDCREFO_ID_INSTN
            """;
        await Copier(b, "SELECT TOP (0) * FROM dbo.DEMAT_TRIBUNAL_DIGITAL_CREFO", "v2.DEMAT_TRIBUNAL_DIGITAL_CREFO");
        await Copier(b, "SELECT TOP (0) * FROM dbo.GED_RIG", "v2.GED_RIG");

        var tirees = await Lire(b.Rig, string.Format(CultureInfo.InvariantCulture, saisines.Replace("SELECT c.*", $"SELECT TOP ({Tirage}) c.*"), "dbo.")
            + $" WHERE c.DTDCREFO_DATE_CREATION >= '{Depuis}' AND c.DTDCREFO_TYPE_FORMALITE <> 'TD_RENVOI' ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), c.DTDCREFO_ID_DTDCREFO))");
        var (reception, sortie) = (Path.Combine(b.Dossier, "td-recus"), Path.Combine(b.Dossier, "td-sortie"));
        Directory.CreateDirectory(reception);
        var configuration = Configuration([.. AdressesDuBanc("TribunalDigital"), ("Echanges:TribunalDigital:Greffes", Greffe), ("Echanges:TribunalDigital:DossierReception", reception), ("Echanges:TribunalDigital:DossierSchemas", Schemas),
            ("Echanges:TribunalDigital:Destinataire", "10200001"), ($"Echanges:TribunalDigital:{Greffe}:CodeClient", client), ($"Echanges:TribunalDigital:{Greffe}:CodeAbonne", abonne),
            ($"Echanges:TribunalDigital:{Greffe}:CodeGreffeExtelia", extelia), ($"Echanges:TribunalDigital:{Greffe}:Nom", "Grenoble"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie)]);
        var commune = new BaseRig(b.ChaineCommune);
        EchangeTribunalDigital Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, NullLogger<EchangeTribunalDigital>.Instance, Boite(b));
        var (echange, catalogue) = (Echange(configuration), new CatalogueGreffes(commune, configuration));
        string Nom(int n, string type) => $"C{client}A{abonne}L{n:D6}D20261223H090000T{type}PJUDI.zip";

        // Le nom d'origine d'une saisine : a la validation RIG v2 renomme la demande aux parties, seule la reference du flux recu le garde.
        async Task<string?> NomRecu(object? id, string type)
        {
            var reference = (await Lire(edi, "SELECT FLUENT_REFERENCE r FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = @e AND FLUENT_CODE_GREFFE = @g AND FLUENT_RIG_ID = @r AND FLUENT_REFERENCE LIKE '% - Nom:%'",
                ("@e", SaisinesTribunalDigital.Types[type].Edi), ("@g", Greffe), ("@r", id))).FirstOrDefault()?["r"] as string;
            return reference?[(reference.IndexOf(" - Nom:", StringComparison.Ordinal) + 7)..].Split(" / ")[0];
        }
        foreach (var s in tirees) s["nom"] = await NomRecu(s["DTDCREFO_ID_DTDCREFO"], (string)s["DTDCREFO_TYPE_FORMALITE"]!);

        // --- A. Deux fichiers de dix saisines, comme le portail les groupe.
        var vrais = 0;
        async Task<(string, byte[]?)> Saisine(Dictionary<string, object?> s)
        {
            var type = (string)s["DTDCREFO_TYPE_FORMALITE"]!;
            var vrai = (await Lire(edi, "SELECT FLUENT_FLUX f FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = @e AND FLUENT_CODE_GREFFE = @g AND FLUENT_RIG_ID = @r AND FLUENT_FLUX IS NOT NULL",
                ("@e", SaisinesTribunalDigital.Types[type].Edi), ("@g", Greffe), ("@r", s["DTDCREFO_ID_DTDCREFO"]))).FirstOrDefault()?["f"] as byte[];
            if (vrai is not null) vrais++;
            return (s["nom"] as string ?? NomSaisine(s), vrai);
        }
        for (var lot = 0; lot < 2; lot++)
        {
            var parties = new List<(Dictionary<string, object?>, string, byte[]?)>();
            foreach (var s in tirees.Skip(lot * 10).Take(10)) { var (nom, vrai) = await Saisine(s); parties.Add((s, nom, vrai)); }
            await File.WriteAllBytesAsync(Path.Combine(reception, Nom(lot + 1, "CREFO")), FichierSaisines(client + abonne, parties));
        }
        var eteint = Echange(Configuration(("Echanges:TribunalDigital:DossierReception", reception)));
        Exiger(!eteint.EstActif(Greffe) && await TourAsync(eteint, catalogue) == "" && Directory.GetFiles(reception).Length == 2, "éteint par défaut : sans Echanges:TribunalDigital:Greffes, aucun fichier n'est pris");
        var deja = (await JournalAsync(b)).Count;
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        var (justes, nommees, ecarts) = (0, 0, new List<string>());
        var types = string.Join(", ", tirees.GroupBy(s => (string)s["DTDCREFO_TYPE_FORMALITE"]!).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"));
        foreach (var v2 in tirees)
        {
            var v3 = (await Lire(b.Greffe, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, saisines, "v2.")) + " WHERE c.DTDCREFO_NUM_CREFO = @n AND c.DTDCREFO_TYPE_FORMALITE = @t", ("@n", v2["DTDCREFO_NUM_CREFO"]), ("@t", v2["DTDCREFO_TYPE_FORMALITE"]))).SingleOrDefault();
            if (v3 is null) { ecarts.Add($"{v2["DTDCREFO_ID_DTDCREFO"]} (absente)"); continue; }
            var differents = new[] { "DTDCREFO_CODE_EMETTEUR", "DTDCREFO_NUM_AFFAIRE", "DMND_CODE_PROSS", "AFFRE_LIBELLE", "ARRV_MODE_ARRIVEE", "ENCMT_MODE_PAIEMENT", "ENCMT_COMMENTAIRE", "ENCMT_EXT_ID", "ENCMT_EXT_DATE", "ENCMT_DESIGNATION_PAYEUR" }.Where(c => !Memes(v2[c], v3[c])).ToList();
            if (Convert.ToDecimal(v2["ENCMT_MONTANT"] ?? 0m, CultureInfo.InvariantCulture) != Convert.ToDecimal(v3["ENCMT_MONTANT"] ?? 0m, CultureInfo.InvariantCulture)) differents.Add("ENCMT_MONTANT");
            // La demande que RIG v2 n'a pas encore renommee porte le nom a comparer ; validee, elle porte celui des parties. L'instance d'une saisine sans affaire arrive aussi a ce moment.
            if (((string)v2["DMND_NOM"]!).StartsWith("TD ", StringComparison.Ordinal)) { nommees++; if (((string)v2["DMND_NOM"]!).Split(" - REJET - ")[0] != (string?)v3["DMND_NOM"]) differents.Add("DMND_NOM"); }
            else if (!((string)v3["DMND_NOM"]!).EndsWith($" : {v2["DTDCREFO_NUM_CREFO"]} - {v2["nom"]}", StringComparison.Ordinal)) differents.Add("DMND_NOM");
            if (v3["DTDCREFO_ID_INSTN"] is not null && !Memes(v2["DTDCREFO_ID_INSTN"], v3["DTDCREFO_ID_INSTN"])) differents.Add("DTDCREFO_ID_INSTN");
            if ((string)v3["DTDCREFO_ETAT_DEMAT"]! != "1") differents.Add("DTDCREFO_ETAT_DEMAT");
            if ((await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = UPPER(@g) AND DATALENGTH(GDRG_FICHIER) > 0", ("@g", v3["DTDCREFO_GUID_VIDIGED"])))[0]["n"] is not 1) differents.Add("dossier");
            if (differents.Count == 0) justes++; else ecarts.Add($"{v2["DTDCREFO_ID_DTDCREFO"]} {v2["DTDCREFO_TYPE_FORMALITE"]} ({string.Join(", ", differents)})");
        }
        var dits = (await JournalAsync(b)).Skip(deja).Select(j => j.Split('\n')[0]).ToList();
        Exiger(tirees.Count == Tirage && justes >= Tirage * 0.9, $"{justes}/{tirees.Count} saisines tirées au sort intégrées comme RIG v2 ({types} ; {vrais} avec leur XML fonctionnel d'origine, {nommees} dont RIG v2 garde encore le nom de demande){(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts))}{(dits.Count == 0 ? "" : " ; journal : " + string.Join(" | ", dits.Take(3)))}");

        // --- B. Les reponses que RIG v2 a envoyees.
        var reglages = new ReglagesTribunalDigital("10200001", null, Schemas, "Grenoble", new Dictionary<string, GreffeInfogreffe> { [Greffe] = new(client, abonne, extelia) });
        var envoyees = await Lire(edi, "SELECT FLUSOR_RIG_ID i, FLUSOR_FLUX f, FLUSOR_DATE_CREATION d, FLUSOR_REFERENCE r FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'MAJFO_JUD' AND FLUSOR_CODE_GREFFE = @g AND FLUSOR_FLUX IS NOT NULL AND FLUSOR_ETAT = 2", ("@g", Greffe));
        await Lire(b.Greffe, "DELETE FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO; DELETE FROM jeu.DemandeV2;");
        var liste = string.Join(",", envoyees.Select(e => e["i"]));
        await Copier(b, $"SELECT * FROM dbo.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ID_DTDCREFO IN ({liste})", "v2.DEMAT_TRIBUNAL_DIGITAL_CREFO");
        await Copier(b, $"SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND IN (SELECT DTDCREFO_ID_DMND FROM dbo.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ID_DTDCREFO IN ({liste}))", "jeu.DemandeV2");
        // Leur dossier recu, refait avec le nom du flux d'origine : la base commune du banc est jetable.
        var sansNom = 0;
        foreach (var e in envoyees)
        {
            var s = (await Lire(b.Greffe, "SELECT * FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ID_DTDCREFO = @i", ("@i", e["i"])))[0];
            s["DMND_CODE_PROSS"] = ""; s["ENCMT_MONTANT"] = null;
            var type = (string)s["DTDCREFO_TYPE_FORMALITE"]!;
            if (await NomRecu(e["i"], type) is not { } nom) { sansNom++; continue; }
            await Lire(b.Commune, "DELETE FROM edi.PieceJointeEntrant WHERE IdFlux IN (SELECT Id FROM edi.FluxEntrant WHERE CodeEdi = @e AND CodeGreffe = @g AND RigId = @r); UPDATE edi.FluxEntrant SET RigId = NULL WHERE CodeEdi = @e AND CodeGreffe = @g AND RigId = @r",
                ("@e", SaisinesTribunalDigital.Types[type].Edi), ("@g", Greffe), ("@r", e["i"]));
            await DossierRecu(b.Commune, SaisinesTribunalDigital.Types[type].Edi, (int)e["i"]!, FichierSaisines(client + abonne, [(s, nom, null)]));
        }
        var (reelles, refus, ecartsReels) = (0, 0, new List<string>());
        foreach (var e in envoyees)
        {
            var octets = (byte[])e["f"]!;
            var indice = int.Parse(MessagesExtelia.Valeur(MessagesExtelia.Lire(octets).DocumentElement, "formalite/identifiantTransmission/indiceTransmission"), CultureInfo.InvariantCulture);
            await Lire(b.Greffe, "UPDATE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO SET DTDCREFO_INDICE_TRANSMISSION = @i WHERE DTDCREFO_ID_DTDCREFO = @id", ("@i", indice - 1), ("@id", e["i"]));
            var (doc, reference, _) = await SaisinesTribunalDigital.ComposerAsync(b.Commune, b.Greffe, Greffe, (int)e["i"]!, reglages.Greffes[Greffe], reglages, DateTime.Parse(MessagesExtelia.Valeur(MessagesExtelia.Lire(octets).DocumentElement, "dateHeureGenerationXml"), CultureInfo.InvariantCulture), default);
            var v3 = MessagesExtelia.Ecrire(doc);
            if (Encoding.UTF8.GetString(octets).Contains("REFUS_GREFFE", StringComparison.Ordinal)) refus++;
            if (v3.AsSpan().SequenceEqual(octets) && reference == (string)e["r"]!) reelles++;
            else ecartsReels.Add($"{e["i"]} ({(v3.AsSpan().SequenceEqual(octets) ? "référence" : PremierEcart(octets, v3))})");
        }
        Exiger(envoyees.Count >= 20 && reelles >= envoyees.Count * 0.9, $"{reelles}/{envoyees.Count} réponses ({refus} refus, {sansNom} sans nom d'origine) identiques aux octets que RIG v2 a envoyés{(ecartsReels.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecartsReels))}");

        // Les memes, preparees par le planificateur : un zip, un XML qui les porte toutes, rien d'envoye.
        await Lire(b.Greffe, "UPDATE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO SET DTDCREFO_ETAT_DEMAT = '2'");
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeEnvoyer);
        var zips = Directory.Exists(sortie) ? Directory.GetFiles(sortie, "*.zip") : [];
        var reunies = 0;
        if (zips.Length == 1)
        {
            using var zip = ZipFile.OpenRead(zips[0]);
            var octets = MessagesExtelia.Octets(zip.Entries.Single());
            if (MessagesExtelia.Valider(octets, Path.Combine(Schemas, "EdiFluxGenerique", "dmat_majfo.xsd")) is null) reunies = MessagesExtelia.Lire(octets).DocumentElement!.SelectNodes("formalite")!.Count;
        }
        var envoyes = (int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ETAT_DEMAT = '3'"))[0]["n"]!;
        Exiger(reunies == envoyees.Count && envoyes == envoyees.Count, $"{reunies} réponses réunies en un zip valide par le schéma du portail, déposé et non envoyé ({(zips.Length == 1 ? "un fichier" : zips.Length + " fichiers")})");

        // --- C. Les retours du portail.
        var retours = await Lire(edi, "SELECT FLUENT_RIG_ID i, FLUENT_FLUX f FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'MAJFO_JUD' AND FLUENT_CODE_GREFFE = @g AND FLUENT_FLUX IS NOT NULL AND FLUENT_ETAT = 2 ORDER BY FLUENT_ID_FLUENT", ("@g", Greffe));
        var vises = string.Join(",", retours.Select(e => e["i"]).Distinct());
        await Lire(b.Greffe, $"DELETE FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ID_DTDCREFO IN ({vises})");
        await Copier(b, $"SELECT * FROM dbo.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ID_DTDCREFO IN ({vises})", "v2.DEMAT_TRIBUNAL_DIGITAL_CREFO");
        await Lire(b.Greffe, "UPDATE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO SET DTDCREFO_ETAT_DEMAT = '3', DTDCREFO_DATE_SES_ACCEPTEE = NULL, DTDCREFO_DATE_SES_TRANSMISION_TRIDIG = NULL, DTDCREFO_DATE_TRIDIG_RECU = NULL, DTDCREFO_DATE_SES_REJETEE = NULL, DTDCREFO_ERREUR_SES = NULL");
        var numeroFichier = 100;
        foreach (var e in retours) await File.WriteAllBytesAsync(Path.Combine(reception, Nom(++numeroFichier, "MAJFO")), Zip(client + abonne, (byte[])e["f"]!));
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        var (bons, ecartsRetours) = (0, new List<string>());
        var ids = retours.Select(e => (int)e["i"]!).Distinct().ToList();
        foreach (var id in ids)
        {
            const string sql = "DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ID_DTDCREFO = @i";
            var (v2, v3) = ((await Lire(b.Rig, "SELECT * FROM " + sql, ("@i", id)))[0], (await Lire(b.Greffe, "SELECT * FROM v2." + sql, ("@i", id)))[0]);
            var differents = new[] { "DTDCREFO_ETAT_DEMAT", "DTDCREFO_DATE_SES_ACCEPTEE", "DTDCREFO_DATE_SES_TRANSMISION_TRIDIG", "DTDCREFO_DATE_TRIDIG_RECU", "DTDCREFO_DATE_SES_REJETEE", "DTDCREFO_ERREUR_SES" }.Where(c => !Memes(v2[c], v3[c])).ToList();
            if (differents.Count == 0) bons++; else ecartsRetours.Add($"{id} ({string.Join(", ", differents)})");
        }
        Exiger(ids.Count > 0 && bons == ids.Count, $"{retours.Count} retours du portail rejoués, {bons}/{ids.Count} saisines dans l'état que RIG v2 leur a donné{(ecartsRetours.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecartsRetours))}");

        // --- D. Un rejet du portail, au texte de RIG v2 ; une saisine deja recue ; une affaire introuvable ; un dossier incomplet ; un type inconnu.
        var modele = Encoding.UTF8.GetString((byte[])retours[0]["f"]!);
        var debut = modele.IndexOf("<majEtatSes>", StringComparison.Ordinal);
        var rejet = modele[..debut] + "<majEtatSes><etatFormalite><indiceEtat>1</indiceEtat><dateHeureEtat>2026-12-23T10:00:00</dateHeureEtat><typeEtat>EMIS_PAR_SES</typeEtat><codeEtat>MAJ_FOR_REJETEE_SES</codeEtat>"
            + "<erreurFormalite><codeErreur>REPONSE_INTERDITE</codeErreur><libelleErreur>Close.</libelleErreur><fichierEnErreur>f.xml</fichierEnErreur><rubriqueEnErreur>DMAT_MAJFO/x</rubriqueEnErreur><valeurEnErreur>v</valeurEnErreur></erreurFormalite></etatFormalite></majEtatSes></formalite></DMAT_MAJFO>";
        await File.WriteAllBytesAsync(Path.Combine(reception, Nom(200, "MAJFO")), Zip(client + abonne, Encoding.UTF8.GetBytes(rejet)));
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        var rejetee = (await Lire(b.Greffe, "SELECT DTDCREFO_ETAT_DEMAT e, DTDCREFO_ERREUR_SES m FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_ID_DTDCREFO = @i", ("@i", retours[0]["i"])))[0];
        Exiger((string?)rejetee["e"] == "9" && (string?)rejetee["m"] == "REPONSE_INTERDITE - Close.\r\nf.xml\r\nDMAT_MAJFO/x - v\r\n", $"un rejet du portail passe la saisine à l'état 9 avec son motif ({rejetee["e"]})");

        async Task<(int Saisines, string Journal)> Deposer(int n, params (Dictionary<string, object?>, string, byte[]?)[] parties)
        {
            var (avant, j) = ((int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO"))[0]["n"]!, (await JournalAsync(b)).Count);
            await File.WriteAllBytesAsync(Path.Combine(reception, Nom(n, "CREFO")), FichierSaisines(client + abonne, parties));
            await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
            return ((int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO"))[0]["n"]! - avant, string.Join(" ", (await JournalAsync(b)).Skip(j)));
        }
        Dictionary<string, object?> Inventee(string type, string numero, string? affaire) => new(StringComparer.OrdinalIgnoreCase)
        { ["DTDCREFO_TYPE_FORMALITE"] = type, ["DTDCREFO_CODE_EMETTEUR"] = "TRIBUNAL_DIGITAL", ["DTDCREFO_NUM_CREFO"] = numero, ["DTDCREFO_NUM_AFFAIRE"] = affaire, ["DMND_CODE_PROSS"] = "", ["ENCMT_MONTANT"] = null };
        var role = (string)(await Lire(b.Greffe, "SELECT TOP (1) INSTN_NUM_ROLE r FROM jeu.InstanceV2 WHERE INSTN_NUM_ROLE LIKE '2024J%' ORDER BY INSTN_ID_INSTN"))[0]["r"]!;
        var connue = await Deposer(300, (Inventee("TD_TRANS_DOCUMENT", "900001", role), "BANCA", null));
        var etatConnue = (string)(await Lire(b.Greffe, "SELECT DTDCREFO_ETAT_DEMAT e FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_NUM_CREFO = '900001'"))[0]["e"]!;
        Exiger(connue == (1, "") && etatConnue == "1", "une saisine sur une affaire connue entre, prête à traiter");
        var introuvable = await Deposer(301, (Inventee("TD_TRANS_DOCUMENT", "900002", "1999Z99999"), "BANCB", null));
        var etatIntrouvable = (string)(await Lire(b.Greffe, "SELECT DTDCREFO_ETAT_DEMAT e FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_NUM_CREFO = '900002'"))[0]["e"]!;
        Exiger(introuvable.Saisines == 1 && etatIntrouvable == "10" && introuvable.Journal.Contains("1999Z99999 est introuvable", StringComparison.Ordinal), "un numéro d'affaire inconnu : la saisine entre à l'état 10 et le journal dit quoi corriger, comme RIG v2");
        var doublon = await Deposer(302, (Inventee("TD_TRANS_DOCUMENT", "900001", role), "BANCA", null), (Inventee("TD_OUV_PROC_COLL", "900003", null), "BANCC", null));
        Exiger(doublon.Saisines == 1 && doublon.Journal.Contains("il existe déjà un enregistrement", StringComparison.Ordinal), "une saisine déjà reçue est refusée, l'autre saisine du même fichier entre");
        var inconnue = await Deposer(303, (Inventee("TD_INVENTE", "900004", null), "BANCD", null), (Inventee("TD_OUV_PROC_COLL", "900005", null), "BANCE", null));
        Exiger(inconnue.Saisines == 0 && inconnue.Journal.Contains("TD_INVENTE", StringComparison.Ordinal), "un type de saisine inconnu : le fichier entier est rejeté et rangé à part");
    }

    /// <summary>Un dossier deja integre, rattache a un fichier recu quelconque du banc.</summary>
    private static Task DossierRecu(SqlConnection commune, string edi, int saisine, byte[] zip) => Lire(commune, """
        INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, Type, RigId, IdFichier, CreeLe) SELECT TOP (1) @e, @g, 2, 'XML', @r, Id, SYSDATETIME() FROM edi.FichierEntrant;
        INSERT INTO edi.PieceJointeEntrant (IdFlux, Nom, Type, Contenu, CreeLe) VALUES (SCOPE_IDENTITY(), 'dossier.zip', 'ZIP', @z, SYSDATETIME());
        """, ("@e", edi), ("@g", Greffe), ("@r", saisine), ("@z", zip));

    /// <summary>Le nom de la saisine, a la fin du nom de sa demande.</summary>
    private static string NomSaisine(Dictionary<string, object?> s)
    {
        var nom = (string)s["DMND_NOM"]!;
        var i = nom.IndexOf($"{s["DTDCREFO_NUM_CREFO"]} - ", StringComparison.Ordinal);
        return i < 0 ? "INCONNU" : nom[(i + $"{s["DTDCREFO_NUM_CREFO"]} - ".Length)..].Trim();
    }

    private static byte[] Zip(string greffe, byte[] technique, params (string Nom, byte[] Octets)[] pieces)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var (nom, octets) in pieces.Prepend(($"C{greffe[..4]}A{greffe[4..]}L000001D20261223H090000TXMLTCS001PJUDI.xml", technique))) { using var s = zip.CreateEntry(nom).Open(); s.Write(octets); }
        return ms.ToArray();
    }

    /// <summary>Un fichier CREFO du portail (dmat_crefo.xsd) refait depuis ce que RIG v2 a garde de ces saisines ; les PDF et, sans l'archive, le XML fonctionnel sont fabriques.</summary>
    private static byte[] FichierSaisines(string greffe, IReadOnlyList<(Dictionary<string, object?> S, string Nom, byte[]? Fonctionnel)> saisines)
    {
        var doc = new XmlDocument();
        doc.AppendChild(doc.CreateXmlDeclaration("1.0", "UTF-8", ""));
        var racine = MessagesExtelia.Noeud(doc, "DMAT_CREFO");
        MessagesExtelia.Ajouter(racine, "version", "V2014.01");
        MessagesExtelia.Ajouter(racine, "emetteur", "10200001");
        MessagesExtelia.Ajouter(racine, "destinataire", greffe);
        MessagesExtelia.Ajouter(racine, "dateHeureGenerationXml", new DateTime(2026, 12, 23, 9, 0, 0));
        var fichiers = new List<(string, byte[])>();
        foreach (var (s, nom, vrai) in saisines)
        {
            var (type, numero) = ((string)s["DTDCREFO_TYPE_FORMALITE"]!, (string)s["DTDCREFO_NUM_CREFO"]!);
            var f = MessagesExtelia.Noeud(racine, "formalite");
            var identifiant = MessagesExtelia.Noeud(f, "identifiantFormalite");
            MessagesExtelia.Ajouter(identifiant, "typeFormalite", type);
            MessagesExtelia.Ajouter(identifiant, "codePartenaireEmetteur", (string)s["DTDCREFO_CODE_EMETTEUR"]!);
            MessagesExtelia.Ajouter(identifiant, "numeroFormalite", numero);
            MessagesExtelia.Ajouter(f, "nomFormalite", nom);
            var destinataire = MessagesExtelia.Noeud(f, "destinataireFormalite");
            MessagesExtelia.Ajouter(MessagesExtelia.Noeud(destinataire, "codeDestinataire"), "codePartenaire", "G3801");
            MessagesExtelia.Ajouter(f, "dateHeureDepot", new DateTime(2026, 12, 23, 8, 0, 0));
            var n = 0;
            void Piece(string sorte, string format, byte[] octets)
            {
                var p = MessagesExtelia.Noeud(f, "pieceJointe");
                var fichier = $"C{greffe[..4]}A{greffe[4..]}L{numero.PadLeft(6, '0')[^6..]}D20261223H090000TPIJTES{++n + 1:D3}PJUDI.{(format == "XML" ? "xml" : "pdf")}";
                MessagesExtelia.Ajouter(p, "indicePieceJointe", n.ToString(CultureInfo.InvariantCulture));
                MessagesExtelia.Ajouter(p, "typePieceJointe", sorte);
                MessagesExtelia.Ajouter(p, "formatPieceJointe", format);
                MessagesExtelia.Ajouter(p, "fichierPieceJointe", fichier);
                fichiers.Add((fichier, octets));
            }
            var nature = (s["DMND_CODE_PROSS"] as string)?.Trim() == "EPR_TRIDIG" ? "PREV_CONCILIATION" : "AUTRE";
            Piece("XML_FONCTIONNEL", "XML", vrai ?? Encoding.UTF8.GetBytes($"<JUDI_FONCTIONNEL><version>V2018.01</version><numeroAffaire>{s["DTDCREFO_NUM_AFFAIRE"]}</numeroAffaire><natureRequete>{nature}</natureRequete></JUDI_FONCTIONNEL>"));
            Piece("AUTRE", "PDF", Encoding.ASCII.GetBytes("%PDF-1.4 banc"));
            if (s["ENCMT_MONTANT"] is { } montant)
            {
                var payeur = ((string)s["ENCMT_DESIGNATION_PAYEUR"]!).Split(' ', 2);
                Piece("XML_PAIEMENT", "XML", Encoding.UTF8.GetBytes($"<DMAT_PAIEMENT><paiementCarteBleue><identitePayeur><nomPayeur>{System.Security.SecurityElement.Escape(payeur[0])}</nomPayeur><prenomPayeur>{System.Security.SecurityElement.Escape(payeur.ElementAtOrDefault(1))}</prenomPayeur></identitePayeur>"
                    + $"<montantPaiement>{Convert.ToDecimal(montant, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.GetCultureInfo("fr-FR"))}</montantPaiement><referencePaiement>{s["ENCMT_EXT_ID"]}</referencePaiement><dateHeurePaiement>{s["ENCMT_EXT_DATE"]:s}</dateHeurePaiement></paiementCarteBleue></DMAT_PAIEMENT>"));
            }
            var information = MessagesExtelia.Noeud(f, "informationDestinataire");
            MessagesExtelia.Ajouter(MessagesExtelia.Noeud(information, "codeDestinataire"), "codePartenaire", "G3801");
            MessagesExtelia.Ajouter(information, "indiceXmlFonctionnel", "1");
        }
        return Zip(greffe, MessagesExtelia.Ecrire(doc), [.. fichiers]);
    }
}
