using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Editions;
using System.Text;

internal static partial class BancLrar
{
    private const string Preuve = "POSTE_PREUVE_DEPOT";

    // Le fichier V2 contient aussi le dézippeur du centre et les services GAGI et VidiGED.
    // Compiler les méthodes de réception originales, sans ces services. Un déplacement
    // de signature échoue explicitement, aucune décision n'est réécrite dans le témoin.
    /// <summary>Les sources de RIG v2 jouées par le témoin des retours : celles de sa version de référence (dev, ae2c2f5fe), prises dans l'historique
    /// git, lu et jamais modifié. Les fichiers du poste sont arrêtés au 31/08/2026 : ni le statut AARCFM tardif, ni la date saisie par un agent, ni la limite de
    /// trois renvois, ni le poids et le prix du pli n'y sont.</summary>
    private const string VersionV2 = "ae2c2f5fe";

    private static async Task<string> SourcesAJourAsync(string racine, string sourcesV2)
    {
        var copie = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "rigv2-" + VersionV2);
        foreach (var f in new[]
        {
            "Edi/DLL/EdiMetier/EdiPlieuse/CmdPlieuseRetourLaPosteEdiEntrant.cs", "Edi/DLL/EdiMetier/EdiPlieuse/CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs",
            "Edi/DLL/EdiMetier/EdiPlieuse/CmdPlieuseSuiviEdiSortant.cs", "Outils/DLL/RigTools/SQL/OBJETS/SuiviEnveloppe.cs", "Outils/DLL/RigTools/SQL/OBJETS/RemboursementEnveloppe.cs",
            "Outils/DLL/RigMetier/Edition/LrarInfo.cs", "Outils/DLL/RigMetier/Edition/LrarDemat.cs", "Outils/DLL/RigMetier/Edition/eTypeReceptionLrar.cs",
        })
        {
            var cible = Path.Combine(copie, f.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(cible)) continue;
            var info = new System.Diagnostics.ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
            foreach (var a in new[] { "-C", sourcesV2, "show", $"{VersionV2}:./{f}" }) info.ArgumentList.Add(a);
            using var git = System.Diagnostics.Process.Start(info)!;
            var erreur = git.StandardError.ReadToEndAsync();
            var texte = await git.StandardOutput.ReadToEndAsync();
            await git.WaitForExitAsync();
            if (git.ExitCode != 0) throw new InvalidOperationException($"RIG v2 {VersionV2} : {f} illisible dans l'historique de {sourcesV2} ({(await erreur).Trim()}).");
            Directory.CreateDirectory(Path.GetDirectoryName(cible)!);
            await File.WriteAllTextAsync(cible, texte, new UTF8Encoding(true));
        }
        return copie;
    }

    private static void ExtraireReception(string sourcesV2, string sortie)
    {
        var source = File.ReadAllText(Path.Combine(sourcesV2, @"Edi\DLL\EdiMetier\EdiPlieuse\CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs"));
        string Entre(string debut, string fin)
        {
            int a = source.IndexOf(debut, StringComparison.Ordinal);
            int b = a < 0 ? -1 : source.IndexOf(fin, a + debut.Length, StringComparison.Ordinal);
            if (a < 0 || b < 0) throw new InvalidDataException("Source de réception V2 non reconnue : " + debut);
            return source[a..b];
        }
        Directory.CreateDirectory(sortie);
        File.WriteAllText(Path.Combine(sortie, "ReceptionV2.g.cs"), """
            using System;
            using System.IO;
            using System.Linq;
            using System.Collections.Generic;
            using RIG.METIER;
            using RIG.EDI;
            using RIG.SQL;
            using RIG.TOOLS;
            using RigPlieuse;
            namespace EdiPlieuse {
            partial class ReceptionV2 {
            """ +
            Entre("private const string ACCUSE_RECEPTION", "// Root") +
            Entre("public int IntegrerRig()", "private bool _IntegrerEnveloppeAvisReceptionRCS(") +
            Entre("private void _SetErreurFlux(FluxEntrant", "private void _SetErreurFlux(FluxSortant") +
            Entre("private bool _IntegrerEnveloppeAvisReception(", "private bool _InsertionVidiged(") +
            Entre("private static void _SetFluxSucces(", "private bool _IntegrerEnveloppePreuveDepot(") +
            "\n} }");
        // Le suivi du centre d'un greffe RIG : ExtraireRigRig, tel quel.
        var suivi = File.ReadAllText(Path.Combine(sourcesV2, @"Edi\DLL\EdiMetier\EdiPlieuse\CmdPlieuseSuiviEdiSortant.cs"));
        int debutSuivi = suivi.IndexOf("private bool ExtraireRigRig(", StringComparison.Ordinal), finSuivi = suivi.IndexOf("private bool ExtraireRigGagi(", StringComparison.Ordinal);
        if (debutSuivi < 0 || finSuivi < debutSuivi) throw new InvalidDataException("Source du suivi V2 non reconnue");
        File.WriteAllText(Path.Combine(sortie, "SuiviV2.g.cs"), "using System;\nusing RIG.SQL;\nnamespace EdiPlieuse {\npublic class SuiviV2 {\n"
            + "public bool Extraire(string greffe, int id) { return ExtraireRigRig(greffe, RigPlieuse.ImpEnveloppe.GetEnveloppe(id)); }\n" + suivi[debutSuivi..finSuivi] + "\n} }");
    }

    private static async Task PreuvesAsync(Monde v2, Monde v3, DateTime heureDuJeu, string exe, string[] arguments,
        Func<int, Task> copierFlux, Func<Task<string>> sommeCentre, Action<bool, string> exiger)
    {
        const string depot = "PreuveDepot", avis = "AvisReception";
        await Sql(v2.Edi, "CREATE TABLE dbo.Piece (Flux int PRIMARY KEY, Nom varchar(128), Pdf varbinary(max))");
        await Sql(v2.BaseG1, """
            CREATE TABLE dbo.ArchiveAr (Flux int, Enveloppe int, Numero varchar(13), Nom varchar(128), DatePiece datetime, Pdf varbinary(max))
            """);
        // Le classement de l'accusé dans l'affaire de son édition (LrarClassement.cs) : 1004, 1010 et 1011 viennent de l'instance 50.
        await Sql(v3.BaseG1, """
            ALTER TABLE v2.INSTANCE ADD INSTN_NUM_ROLE varchar(20), INSTN_NUMERO_SOURCE varchar(40);
            ALTER TABLE v2.DEMANDE ADD DMND_NUM_DEMANDE varchar(20);
            ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DESIGNATION_DESTINATAIRE varchar(255);
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY PRIMARY KEY, GDRG_NUM_DOCUMENT varchar(50), GDRG_EXTENSION varchar(10), GDRG_FICHIER varbinary(max), GDRG_FICHIER_PDF varbinary(max),
                GDRG_NOM_FICHIER varchar(100), GDRG_REFERENCE varchar(100), GDRG_LOGIN_NT_ARCHIVAGE varchar(35), GDRG_DATE_ARCHIVAGE datetime, GDRG_DATE_FICHIER_PDF datetime, GDRG_GUID_VIDIGED uniqueidentifier);
            CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int IDENTITY PRIMARY KEY, VGIDX_LIBELLE varchar(200), VGIDX_EXTENSION varchar(10), VGIDX_DATE_RECEPTION datetime, VGIDX_NATURE_DOC varchar(50),
                VGIDX_NOM_DEPOSANT varchar(100), VGIDX_TYPE_DEPOSANT varchar(50), VGIDX_ID_ENTITE int, VGIDX_TYPE_ENTITE varchar(50), VGIDX_GUID_DOSSIER uniqueidentifier, VGIDX_GUID_DOCUMENT uniqueidentifier,
                VGIDX_ETAT varchar(3), VGIDX_NB_PAGES int, VGIDX_ORIGINE varchar(50), VGIDX_NUM_LRAR varchar(13), VGIDX_TYPE_GED varchar(15));
            """);
        await Sql(v3.BaseG1, """
            UPDATE v2.INSTANCE SET INSTN_NUM_ROLE='2026F00050' WHERE INSTN_ID_INSTN=50;
            UPDATE v2.DEMANDE_EDITION SET DMNED_CODE_ENTITE_SOURCE='INSTANCE', DMNED_VALEUR_ID_SOURCE=50, DMNED_DESIGNATION_DESTINATAIRE='SOCIETE TEST' WHERE DMNED_NUM_LRAR IN ('EDT0000001010','EDT0000001011');
            INSERT v2.DEMANDE_EDITION (DMNED_ID_DMNED,DMNED_NUM_LRAR,DMNED_CODE_ENTITE_SOURCE,DMNED_VALEUR_ID_SOURCE,DMNED_DESIGNATION_DESTINATAIRE) VALUES (9004,'EDT0000001004','INSTANCE',50,'SOCIETE TEST');
            """);
        var origine = heureDuJeu.Date.AddDays(-6);
        // Après la prise en charge à -72 h, de part et d'autre du délai de 48 h.
        var distribution = heureDuJeu.AddHours(-60);
        var recente = heureDuJeu.AddHours(-24);
        foreach (var m in new[] { v2, v3 })
            await Sql(m.Commun, """
                UPDATE dbo.IMP_ENVELOPPE SET IENV_TYPE_TIMBRE='3', IENV_DATE_AFFRANCHISSEMENT=@depot,
                    IENV_DATE_DISTRIBUTION=CASE IENV_ID_IMP_ENVELOPPE WHEN 1011 THEN @recente WHEN 1004 THEN @ancienne ELSE @date END
                WHERE IENV_ID_IMP_ENVELOPPE IN (1010,1011,1004,1021,2001)
                """, ("@depot", origine), ("@date", distribution), ("@recente", recente), ("@ancienne", origine.AddDays(1)));
        // 1010 : surveillance, 1004 : avisé après la distribution, 1011 : délai non échu.
        // Une pièce de chaque nature et de chaque pli identifiable à l'ouverture.
        await using var commune = new SqlConnection(v3.Edi);
        await using var greffe = new SqlConnection(v3.BaseG1);
        await using var centre = await RetoursLrar.OuvrirPlieuseAsync(v3.Commun, default);
        await commune.OpenAsync();
        await greffe.OpenAsync();
        var edi = new SqlConnectionStringBuilder(v3.Edi).InitialCatalog;
        Task CopierPiece(int id) => Sql(v2.Edi, $"""
            INSERT dbo.Piece SELECT IdFlux, Nom, Contenu FROM [{edi}].edi.PieceJointeEntrant WHERE IdFlux=@id
            """, ("@id", id));
        async Task<int> Flux(int env, string nature, byte[]? pdf)
        {
            var id = await AjouterAsync(commune, env, nature, pdf);
            await copierFlux(id);
            await CopierPiece(id);
            return id;
        }
        async Task Passage(string nom, int succes)
        {
            var avant = await sommeCentre();
            var (code, sortie) = await Lancer(exe, arguments);
            var bilan = await RetoursLrar.PasserAsync(centre, commune, greffe, G1, DateTime.Today.AddDays(1), () => DateTime.Now, default);
            exiger(code == 0 && sortie.Split('\n').Any(x => x.Trim() == $"pieces={succes}") && avant == await sommeCentre(),
                $"LRAR : {nom}, OracleLrar {succes} succès attendus, centre V3 inchangé, V3 {bilan.Integres} intégrés, " +
                $"{bilan.EnAttente} en attente, {bilan.EnErreur} refus. {Dernieres(sortie)}");
        }
        async Task Etat(int id, int env, int attendu, int? attenduV3 = null)
        {
            // L'horloge de chaque processus diffère. L'instant d'intégration existe seulement en cas de succès.
            var a = await Scalaire(v2.Edi, """
                SELECT FLUENT_ETAT FROM dbo.FLUX_ENTRANT WHERE FLUENT_ID_FLUENT=@id AND FLUENT_CODE_EDI='POSTE_PREUVE_DEPOT'
                AND FLUENT_CODE_GREFFE='3801' AND FLUENT_RIG_ID=@env
                AND IIF(FLUENT_DATE_RIG IS NULL,0,1)=IIF(FLUENT_ETAT=2,1,0) AND IIF(FLUENT_ERREUR IS NULL,0,1)=IIF(FLUENT_ETAT=7,1,0)
                """, ("@id", id), ("@env", env));
            var b = await Scalaire(v3.Edi, """
                SELECT Etat FROM edi.FluxEntrant WHERE Id=@id AND CodeEdi='POSTE_PREUVE_DEPOT' AND CodeGreffe='3801' AND RigId=@env
                AND IIF(IntegreLe IS NULL,0,1)=IIF(Etat=2,1,0) AND IIF(Erreur IS NULL,0,1)=IIF(Etat=7,1,0)
                """, ("@id", id), ("@env", env));
            exiger(Equals(a, attendu) && Equals(b, attenduV3 ?? attendu),
                $"LRAR : flux {id}, enveloppe {env}, état V2 {a} / V3 {b}" + (attenduV3 == null ? "" : " (écart voulu, refus V3)"));
        }
        async Task Comparer(int id, int env, string nature, DateTime date, byte[] pdf)
        {
            var numero = $"EDT{env:D10}";
            // V2 : le dépôt est acquitté sans index (Entrant:701-704). Seul son flux possède le PDF.
            var original = nature == depot
                ? await Scalaire(v2.Edi, $"""
                    SELECT p.Pdf FROM dbo.Piece p JOIN dbo.FLUX_ENTRANT f ON f.FLUENT_ID_FLUENT=p.Flux
                    JOIN [{new SqlConnectionStringBuilder(v2.Commun).InitialCatalog}].dbo.IMP_ENVELOPPE e ON e.IENV_ID_IMP_ENVELOPPE=f.FLUENT_RIG_ID
                    JOIN [{new SqlConnectionStringBuilder(v2.BaseG1).InitialCatalog}].dbo.LRAR_INFOS i ON i.LRARI_ID_ENVELOPPE=e.IENV_ID_IMP_ENVELOPPE
                    WHERE p.Flux=@id AND p.Nom=@nom AND i.LRARI_NUM_LRAR=@n AND e.IENV_DATE_AFFRANCHISSEMENT=@date
                    """, ("@id", id), ("@nom", $"{env}.pdf"), ("@n", numero), ("@date", date))
                : await Scalaire(v2.BaseG1, """
                    SELECT Pdf FROM dbo.ArchiveAr WHERE Flux=@id AND Enveloppe=@e AND Numero=@n AND Nom=@nom AND DatePiece=@date
                    """, ("@id", id), ("@e", env), ("@nom", $"{env}.pdf"), ("@n", numero), ("@date", date));
            var lu = await Scalaire(v3.BaseG1, """
                SELECT Contenu FROM edi.PieceLrar WHERE IdFlux=@id AND IdEnveloppe=@e AND Nature=@type AND Numero=@n AND Nom=@nom AND DatePiece=@date
                """, ("@id", id), ("@e", env), ("@type", nature), ("@nom", $"{env}.pdf"), ("@n", numero), ("@date", date));
            exiger(original is byte[] source && pdf.SequenceEqual(source) && lu is byte[] copie && source.SequenceEqual(copie)
                && await LettreTexte(v2, G1, env) == await LettreTexte(v3, G1, env),
                $"LRAR : {nature} {numero}, enveloppe {env}, {date:s}, {pdf.Length} octets et lettre comparés au {(nature == depot ? "flux" : "classement")} V2");
        }

        var preuve = Pdf(1010, depot);
        var ar = Pdf(1010, avis);
        var tardif = Pdf(1004, avis);
        var recent = Pdf(1011, avis);
        var avant = await LettreTexte(v2, G1, 1004);
        var d = await Flux(1010, depot, preuve);
        var a = await Flux(1010, avis, null);
        var b = await Flux(1004, avis, tardif);
        var c = await Flux(1011, avis, recent);
        var autre = await Flux(2001, depot, Pdf(2001, depot));
        var supprime = await Flux(1021, depot, Pdf(1021, depot));
        await Passage("fichier absent, délai, contradiction, mauvais greffe, suppression", 3);
        await Etat(d, 1010, 2);
        await Etat(a, 1010, 1);
        await Etat(b, 1004, 2);
        await Etat(c, 1011, 1);
        await Etat(autre, 2001, 2, 7);
        await Etat(supprime, 1021, 7);
        await Comparer(d, 1010, depot, origine, preuve);
        await Comparer(b, 1004, avis, origine.AddDays(1), tardif);
        exiger(avant == await LettreTexte(v3, G1, 1004)
            && await Scalaire(v3.BaseG1, "SELECT COUNT(*) FROM edi.PieceLrar") is 2
            && await Scalaire(v3.BaseG2, "SELECT COUNT(*) FROM edi.PieceLrar") is 0
            && await Scalaire(v2.BaseG1, "SELECT COUNT(*) FROM dbo.ArchiveAr") is 1,
            "LRAR : le statut postérieur reste acquis, aucun PDF hors greffe, supprimé ou en attente");

        await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync())
        {
            await FluxEntrants.AjouterPieceAsync(commune, tx, a, "1010.pdf", "PDF", null, ar, DateTime.Now, default);
            await tx.CommitAsync();
        }
        await CopierPiece(a);
        // Le statut contradictoire arrive avant les 48 h. L'AR se classe sans dater le pli.
        foreach (var m in new[] { v2, v3 })
            await Sql(m.Commun, """
                INSERT dbo.SUIVI_ENVELOPPE (SVE_IENV_ID_IMP_ENVELOPPE,SVE_CODE_STATUT,SVE_DATE_HEURE_CHANGEMENT_STATUT,SVE_SITE_CHANGEMENT_STATUT)
                VALUES (1011,'RENATT',@date,'TEST')
                """, ("@date", recente.AddHours(1)));
        await Passage("PDF reçu et incident tardif", 2);
        await Etat(a, 1010, 2);
        await Etat(c, 1011, 2);
        await Comparer(a, 1010, avis, distribution, ar);
        await Comparer(c, 1011, avis, recente, recent);
        exiger(await Scalaire(v3.BaseG1, """
            SELECT COUNT(*) FROM v2.LRAR_INFOS WHERE (LRARI_ID_ENVELOPPE=1010 AND LRARI_DATE_RECEPTION=@d AND LRARI_TYPE_DATE='RECEPTION')
                OR (LRARI_ID_ENVELOPPE=1011 AND LRARI_DATE_RECEPTION IS NULL AND LRARI_TYPE_DATE IS NULL)
            """, ("@d", distribution)) is 2, "LRAR : l'AR sans contradiction date le pli, l'incident empêche la datation de l'autre");

        var doubleDepot = await Flux(1010, depot, preuve);
        var doubleAr = await Flux(1010, avis, ar);
        await Passage("deux doublons", 2);
        await Etat(doubleDepot, 1010, 2);
        await Etat(doubleAr, 1010, 2);
        await Sql(v2.Edi, "UPDATE dbo.FLUX_ENTRANT SET FLUENT_ETAT=1, FLUENT_DATE_RIG=NULL WHERE FLUENT_ID_FLUENT=@id", ("@id", a));
        await Sql(v3.Edi, "UPDATE edi.FluxEntrant SET Etat=1, IntegreLe=NULL WHERE Id=@id", ("@id", a));
        var different = await Flux(1010, depot, ar);
        await Passage("reprise après classement et contenu contradictoire", 2);
        await Etat(a, 1010, 2);
        await Etat(different, 1010, 2, 7);
        await Comparer(d, 1010, depot, origine, preuve);
        await Comparer(a, 1010, avis, distribution, ar);
        await Passage("sans nouveau flux", 0);
        exiger(await Scalaire(v3.BaseG1, "SELECT COUNT(*) FROM edi.PieceLrar") is 4
            && await Scalaire(v3.BaseG1, "SELECT COUNT(*) FROM edi.PieceLrar WHERE IdEnveloppe=1010") is 2,
            "LRAR : 9 flux distincts, 4 pièces uniques dont dépôt et AR sur 1010. V2 : doublure GED sans dédoublonnage externe");
        exiger(await Scalaire(v3.BaseG1, """
            SELECT COUNT(*) FROM v2.VIDIGED_INDEX x JOIN sed.DocumentGed d ON d.Numero=CONVERT(varchar(36),x.VGIDX_GUID_DOCUMENT) AND d.TypeEntite='INSTANCE' AND d.IdEntite=50
            JOIN v2.GED_RIG g ON g.GDRG_NUM_DOCUMENT=d.Numero AND g.GDRG_FICHIER IS NOT NULL JOIN edi.PieceLrar p ON p.Numero=x.VGIDX_NUM_LRAR AND p.Nature='AvisReception' AND p.DatePiece=x.VGIDX_DATE_RECEPTION
            WHERE x.VGIDX_TYPE_ENTITE='INSTANCE' AND x.VGIDX_ID_ENTITE=50 AND x.VGIDX_LIBELLE LIKE '2026F00050-LRAR-SOCIETE TEST-%'
            """) is 3 && await Scalaire(v3.BaseG1, "SELECT COUNT(*) FROM v2.VIDIGED_INDEX") is 3,
            "LRAR : les trois accusés sont classés une seule fois dans la GED judiciaire de leur affaire, l'accusé rejoué n'en ajoute pas");
        // L'accusé de la lettre d'un signalement de divergence va avec les pièces de ce signalement (doc.Piece, DOC-001), à la suite, et son fichier dans le
        // dossier du registre ; il n'entre pas dans la GED judiciaire. Jumeau : les trois accusés de l'instance 50, ci-dessus.
        foreach (var m in new[] { v2, v3 })
            await Sql(m.Commun, "UPDATE dbo.IMP_ENVELOPPE SET IENV_TYPE_TIMBRE='3', IENV_DATE_AFFRANCHISSEMENT=@depot, IENV_DATE_DISTRIBUTION=@date WHERE IENV_ID_IMP_ENVELOPPE=1003",
                ("@depot", origine), ("@date", distribution));
        await Sql(v3.BaseG1, """
            SET IDENTITY_INSERT rcs.Divergence ON;
            INSERT rcs.Divergence (Id, IdDossier, Statut, Origine) VALUES (77, 400, 0, 'Signalement');
            SET IDENTITY_INSERT rcs.Divergence OFF;
            INSERT doc.Piece (IdDivergence, Ordre, TypePiece, NomFichier, EstDematerialisee, CreeLe) VALUES (77, 1, 'Synthese', 'synthese.pdf', 1, SYSDATETIME());
            INSERT v2.DEMANDE_EDITION (DMNED_ID_DMNED,DMNED_NUM_LRAR,DMNED_CODE_ENTITE_SOURCE,DMNED_VALEUR_ID_SOURCE,DMNED_DESIGNATION_DESTINATAIRE) VALUES (9003,'EDT0000001003','DIVERGENCE',77,'SOCIETE TEST');
            """);
        var signalement = Pdf(1003, avis);
        var accuse = await Flux(1003, avis, signalement);
        await Passage("accusé d'un signalement de divergence", 1);
        await Etat(accuse, 1003, 2);
        await Comparer(accuse, 1003, avis, distribution, signalement);
        exiger(await Scalaire(v3.BaseG1, """
            SELECT COUNT(*) FROM doc.Piece p JOIN sed.DocumentGed d ON d.Numero=CONVERT(nvarchar(36),p.GuidDocument) AND d.Reference='doc.Piece.GuidDocument' AND d.IdSource=p.Id
                AND d.TypeEntite='DOSSIER_RCS' AND d.IdEntite=400 JOIN v2.GED_RIG g ON g.GDRG_NUM_DOCUMENT=d.Numero AND g.GDRG_FICHIER IS NOT NULL
            WHERE p.IdDivergence=77 AND p.TypePiece='ARN_LRAR' AND p.Ordre=2 AND p.NomFichier='1003.pdf' AND p.EstDematerialisee=0 AND p.Taille=@octets
            """, ("@octets", signalement.Length)) is 1 && await Scalaire(v3.BaseG1, "SELECT COUNT(*) FROM doc.Piece") is 2 && await Scalaire(v3.BaseG1, "SELECT COUNT(*) FROM v2.VIDIGED_INDEX") is 3,
            "LRAR : l'accusé d'un signalement de divergence est sa deuxième pièce, son fichier est dans le dossier du registre, rien dans la GED judiciaire");
        await Sql(v3.BaseG1, "DELETE v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED=9003");

        // V2 ae2c2f5fe : une date de réception saisie par un agent (LRARI_UTIL_MODIF) fait foi, l'accusé classé ensuite ne la remplace pas.
        // Jumeau : 1007, déjà datée sans agent, prend la date de l'accusé.
        foreach (var m in new[] { v2, v3 })
        {
            await Sql(m.Commun, """
                UPDATE dbo.IMP_ENVELOPPE SET IENV_TYPE_TIMBRE='3', IENV_DATE_AFFRANCHISSEMENT=@depot, IENV_DATE_DISTRIBUTION=@date WHERE IENV_ID_IMP_ENVELOPPE IN (1001,1007)
                """, ("@depot", origine), ("@date", distribution));
            await Sql(m.BaseG1, $"UPDATE {m.Schema}.LRAR_INFOS SET LRARI_UTIL_MODIF='AGENT' WHERE LRARI_ID_ENVELOPPE=1001");
        }
        await Sql(v3.BaseG1, "INSERT v2.DEMANDE_EDITION (DMNED_ID_DMNED,DMNED_NUM_LRAR,DMNED_CODE_ENTITE_SOURCE,DMNED_VALEUR_ID_SOURCE,DMNED_DESIGNATION_DESTINATAIRE) VALUES (9007,'EDT0000001007','INSTANCE',50,'SOCIETE TEST')");
        var saisie = await LettreTexte(v2, G1, 1001);
        await Flux(1001, avis, Pdf(1001, avis));
        await Flux(1007, avis, Pdf(1007, avis));
        await Passage("date saisie par un agent, et son jumeau sans agent", 2);
        exiger(saisie == await LettreTexte(v2, G1, 1001) && saisie == await LettreTexte(v3, G1, 1001)
            && await LettreTexte(v2, G1, 1007) == await LettreTexte(v3, G1, 1007)
            && (await LettreTexte(v3, G1, 1007)).StartsWith(distribution.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal),
            "LRAR : une date de réception saisie par un agent reste, l'accusé remplace celle de La Poste, dans les deux mondes");
        await Sql(v3.BaseG1, "DELETE v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN (9004,9007)");
    }

    private static byte[] Pdf(int env, string nature)
    {
        var titre = nature == "PreuveDepot" ? "Preuve de dépôt" : "Avis de réception";
        using var pdf = new DocumentPdf(titre, "Simulation LRAR");
        pdf.NouvellePage();
        pdf.Texte(50, 70, titre, DocumentPdf.Police(24, true));
        pdf.Texte(50, 120, $"EDT{env:D10}  —  Enveloppe {env}  —  Test", DocumentPdf.Police(16));
        return pdf.Enregistrer();
    }

    private static async Task<int> AjouterAsync(SqlConnection cn, int env, string type, byte[]? pdf)
    {
        var reference = $"IdEnveloppe={env};Greffe={G1};Json={env}.json;TypeFichier={type}";
        var lettre = $"{{\"compInfo1\":\"E{env:D10}\"}}";
        var json = type == "PreuveDepot" ? $"{{\"letter\":{lettre}}}" : $"{{\"ackReceipt\":[{{\"letter\":{lettre}}}]}}";
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        var id = await FluxEntrants.InscrireFluxAsync(cn, tx, Preuve, G1, "TXT", 1, Encoding.UTF8.GetBytes(json), env, reference, null, DateTime.Now, default);
        if (pdf != null) await FluxEntrants.AjouterPieceAsync(cn, tx, id, $"{env}.pdf", "PDF", null, pdf, DateTime.Now, default);
        await tx.CommitAsync();
        return id;
    }
}
