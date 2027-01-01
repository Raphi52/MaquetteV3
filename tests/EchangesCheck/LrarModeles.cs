using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Editions;

// TOUS LES MODELES DE LETTRES PREMIUM (lot 3 du plan-30d57fd7, 24/12/2026) :
//   EchangesCheck.exe --lrar-circuit modeles <jeu.json> [graine]   apres « preparer » ; <jeu.json> n'est plus a jouer a l'ecran ensuite.
// Pour chaque modele que RIG v2 a envoye en recommande electronique depuis 2025, de vraies lettres tirees au sort redeviennent « a fabriquer » dans la copie jetable, telles que
// leur ecran les a posees ; le vrai passage du serveur (EnvoiLrar.PasserAsync) les fabrique et les met sous pli, a leur date d'origine. Leur nombre de pages se compare a
// celui de RIG v2 (GED_RIG de RIG_DEV) ; leur texte l'est deja, modele par modele, par tests/EditionsCheck (ModelesHtmlProcessus.cs). Un modele que la V3 ne refait pas doit rester en attente et le dire.
internal static partial class BancLrar
{
    private static async Task<int> ModelesAsync(string cn, string greffe, string graine)
    {
        // Les modeles que RIG v2 a vraiment envoyes en recommande electronique, et leur file. La copie de developpement garde peu de ces lettres : a defaut, une edition du meme modele
        // partie par une autre voie fait la lettre.
        var premium = await Brutes(Dev("RIG_DEV"), """
            SELECT DMNED_CODE_PROCESSUS, DMNED_CODE_MAQUETTE, MAX(DMNED_LOT), COUNT(*) FROM dbo.DEMANDE_EDITION
            WHERE DMNED_DATE_CREATION >= '20250101' AND DMNED_MODE_ENVOI = 64 AND DMNED_LOT LIKE 'AMI%' AND DMNED_IMPRESSION = 1 AND DMNED_TYPE_GENERATION = 'FUSION_RIG'
            GROUP BY DMNED_CODE_PROCESSUS, DMNED_CODE_MAQUETTE ORDER BY COUNT(*) DESC
            """);
        var tirage = new List<object?[]>();
        foreach (var m in premium)
        {
            var tirees = await Brutes(cn, """
                SELECT TOP (3) e.DMNED_ID_DMNED, e.DMNED_CODE_PROCESSUS, e.DMNED_CODE_MAQUETTE, @lot, ISNULL(e.DMNED_DATE_PRE_GENERATION, e.DMNED_DATE_CREATION), e.DMNED_NUM_DOCUMENT_EDITION, @total FROM jeu.DemandeEditionV2 e
                WHERE e.DMNED_CODE_PROCESSUS = @p AND e.DMNED_CODE_MAQUETTE = @m AND e.DMNED_TYPE_GENERATION = 'FUSION_RIG' AND e.DMNED_ID_DMNED_REEDITEE IS NULL AND e.DMNED_ID_DMND IS NOT NULL
                  AND e.DMNED_NUM_DOCUMENT_EDITION IS NOT NULL AND LEN(e.DMNED_BLOC_ADRESSE_DESTINATAIRE) > 0 AND LEN(e.DMNED_DESIGNATION_DESTINATAIRE) > 0
                  AND NOT EXISTS (SELECT 1 FROM rec.AnnexeOrdonnance a WHERE a.IdNotification = e.DMNED_ID_DMNED)
                ORDER BY CASE WHEN e.DMNED_MODE_ENVOI = 64 AND e.DMNED_LOT LIKE 'AMI%' THEN 0 ELSE 1 END, HASHBYTES('SHA2_256', CONCAT(@graine, e.DMNED_ID_DMNED))
                """, ("@p", m[0]), ("@m", m[1]), ("@lot", m[2]), ("@total", m[3]), ("@graine", graine));
            if (tirees.Count == 0) Console.WriteLine($"  {m[0]}/{m[1]} ({m[3]} lettres) : aucune edition dans la copie de developpement");
            tirage.AddRange(tirees);
        }
        // Rejouable : le centre refuse une piece deja recue.
        await Sql(cn, """
            DELETE dbo.IMP_FICHIER; DELETE dbo.IMP_ENVELOPPE;
            DELETE commun.RIG_PARAMETRE WHERE PARAM_NOM = 'MISE_SOUS_PLI2';
            INSERT commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_STRING, PARAM_VALEUR_INT, PARAM_VALEUR_TEXT)
            SELECT 'MISE_SOUS_PLI2', @g, value, 2, 'BLOC_ADRESSE_DESTINATAIRE' FROM STRING_SPLIT(@lots, ',');
            UPDATE soc.Reglage SET Valeur = '0', AuteurModif = 'circuit LRAR', DateModif = SYSUTCDATETIME() WHERE Code LIKE 'DELAI[_]%';
            """, ("@g", greffe), ("@lots", string.Join(',', premium.Select(m => ((string)m[2]!).Trim()).Distinct())));
        var envoi = new EnvoiLrar(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [EnvoiLrar.CleBase] = cn, [EnvoiLrar.CleGreffe] = greffe }).Build(), new BaseRig(cn), NullLogger<EnvoiLrar>.Instance);
        int recues = 0, attendues = 0, pagesLues = 0, pagesEgales = 0, nommees = 0, inconnues = 0;
        var modelesRecus = new HashSet<string>();
        var modeles = tirage.Select(t => $"{t[1]}/{t[2]}").Distinct().Count();
        foreach (var t in tirage)
        {
            var (id, processus, maquette, lot, le) = ((int)t[0]!, ((string?)t[1] ?? "").Trim(), ((string?)t[2] ?? "").Trim(), ((string)t[3]!).Trim(), (DateTime)t[4]!);
            // Comme l'ecran la pose : a fabriquer, seule de sa file (les pieces jointes d'une ordonnance se jouent avec « preparer »). Une relance de surveillance garde son numero « EDT ».
            var garde = processus == "SURV_DBE";
            await Sql(cn, """
                DELETE jeu.LettreSuivieV2 WHERE LRARI_NUM_LRAR = 'EDT' + RIGHT('0000000000' + CONVERT(varchar(10), @id), 10);
                UPDATE jeu.DemandeEditionV2 SET DMNED_IMPRESSION = 0 WHERE DMNED_ID_DMND = (SELECT DMNED_ID_DMND FROM jeu.DemandeEditionV2 WHERE DMNED_ID_DMNED = @id) AND DMNED_ID_DMNED <> @id;
                UPDATE jeu.DemandeEditionV2 SET DMNED_PHASE_TRAITEMENT = 'C', DMNED_IMPRESSION = 1, DMNED_LOT = @lot, DMNED_MODE_ENVOI = 64, DMNED_NUM_DOCUMENT_EDITION = NULL, DMNED_NUM_GROUPE = NULL, DMNED_AFF_AVANT_IMPRESSION = 0,
                    DMNED_NUM_LRAR = CASE WHEN @garde = 1 THEN 'EDT' + RIGHT('0000000000' + CONVERT(varchar(10), @id), 10) END WHERE DMNED_ID_DMNED = @id;
                IF @garde = 1 INSERT jeu.LettreSuivieV2 (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_SLN_CITATION) VALUES ('EDT' + RIGHT('0000000000' + CONVERT(varchar(10), @id), 10), 'CIPREMIUM_LRAR', 0);
                UPDATE rcs.Demande SET ValideeLe = DATEADD(DAY, -1, @le) WHERE Id = (SELECT DMNED_ID_DMND FROM jeu.DemandeEditionV2 WHERE DMNED_ID_DMNED = @id);
                """, ("@id", id), ("@garde", garde ? 1 : 0), ("@le", le), ("@lot", lot));
            var connu = FluxModelesHtml.SaitExtraire(processus, maquette);
            var bilan = await envoi.PasserAsync(le, default);
            var pli = await Brutes(cn, """
                SELECT f.IFIC_FICHIER_PDF, f.IFIC_NB_PAGE, e.DMNED_NUM_LRAR, e.DMNED_PHASE_TRAITEMENT FROM jeu.DemandeEditionV2 e LEFT JOIN dbo.IMP_FICHIER f ON f.IFIC_FICHIER_ID = e.DMNED_ID_DMNED WHERE e.DMNED_ID_DMNED = @id
                """, ("@id", id));
            var recu = bilan.Recus == 1 && pli is [[byte[], _, string numero, string phase]] && numero == $"EDT{id:D10}" && phase.Trim() == "E";
            string dit;
            if (!connu)
            {
                inconnues++;
                var nomme = bilan.Recus == 0 && bilan.Attente.Any(a => a.Contains(maquette, StringComparison.Ordinal));
                if (nomme) nommees++;
                dit = nomme ? "en attente, modele nomme" : "ECHEC : ni recu ni nomme";
            }
            else
            {
                attendues++;
                if (recu) { recues++; modelesRecus.Add($"{processus}/{maquette}"); }
                dit = recu ? "recue" : "ECHEC : " + string.Join(" ; ", bilan.Attente.DefaultIfEmpty("rien"));
                if (recu && t[5] is string doc && (await Brutes(Dev("RIG_DEV"), "SELECT GDRG_NB_PAGE FROM dbo.GED_RIG WHERE GDRG_NUM_DOCUMENT = @d", ("@d", doc))) is [[int pagesV2], ..])
                {
                    var pages = (int)pli[0][1]!;
                    pagesLues++;
                    if (pages == pagesV2) pagesEgales++; else dit += $", {pages} page(s) pour {pagesV2} chez RIG v2";
                }
            }
            Console.WriteLine($"  {processus}/{maquette} ({t[6]} lettres) {lot} {id} : {dit}");
            // Une lettre en attente ne doit pas revenir au passage suivant.
            await Sql(cn, "UPDATE jeu.DemandeEditionV2 SET DMNED_IMPRESSION = 0, DMNED_PHASE_TRAITEMENT = 'E' WHERE DMNED_ID_DMNED = @id", ("@id", id));
        }
        var ok = attendues > 0 && recues == attendues && nommees == inconnues;
        Console.WriteLine($"{(ok ? "OK   " : "ECHEC")} : tirage « {graine} », {tirage.Count} vraies lettres de {modeles} modeles ; {recues} sur {attendues} fabriquees et mises sous pli ({modelesRecus.Count} modeles) ; "
            + $"{nommees} sur {inconnues} d'un modele non refait gardees en attente et nommees ; nombre de pages de RIG v2 pour {pagesEgales} sur {pagesLues}");
        return ok ? 0 : 1;
    }
}
