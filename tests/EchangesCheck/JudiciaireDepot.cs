using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;

// VOIR UN ECHANGE DANS L'APPLICATION (lot 17 du plan-9ec7f16d) : « EchangesCheck --judiciaire deposer <dossier> <chaine de connexion d'une base V3 A SOI> ».
//   Un enrolement d'avocat et une saisine du Tribunal digital, VRAIS (RIG_DEV, depuis 2025) et absents de cette base, sont refaits en fichiers de plateforme dans
//   <dossier>\rpva et <dossier>\td ; les reglages a poser pour le serveur sont ecrits dans <dossier>\reglages.ps1. Le serveur les prend et les integre lui-meme.
//   Les PDF sont fabriques. Le dossier porte de vraies donnees : hors du depot, a effacer apres usage.
internal static partial class BancJudiciaire
{
    public static async Task DeposerAsync(string dossier, string chaine, Action<bool, string> exiger)
    {
        await using var rig = new SqlConnection(Serveur + "RIG_DEV");
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await using var cible = new SqlConnection(chaine);
        foreach (var cn in new[] { rig, edi, cible }) await cn.OpenAsync();
        var code = (await Lire(edi, "SELECT CodeClientExperian c, CodeAbonneExperian a, CodeGreffeExtelia x FROM CODE_GREFFE WHERE CodeGreffeRIG = @g", ("@g", Greffe)))[0];
        var (client, abonne, extelia) = (((string)code["c"]!).Trim(), ((string)code["a"]!).Trim(), ((string)code["x"]!).Trim());
        var (rpva, td, sortie) = (Path.Combine(dossier, "rpva"), Path.Combine(dossier, "td"), Path.Combine(dossier, "sortie"));
        foreach (var d in new[] { rpva, td, sortie }) Directory.CreateDirectory(d);

        // Un enrolement dont l'audience et l'avocat sont dans la base, qu'elle n'a pas encore recu ; a plusieurs pieces s'il y en a un.
        var enrolement = "";
        foreach (var e in await Lire(rig, $"""
            SELECT RPJCE_NOM_FICHIER_ORIGINE n, RPJCE_REFERENCE_DEMANDE r, RPJCE_FLUX f, RPJCE_CNBF_DEMANDE c, APPAF_ID_ADNC a FROM DEMAT_RPJC_ENR JOIN APPEL_AFFAIRE ON APPAF_ID_INSTN = RPJCE_ID_INSTN AND APPAF_NUM_ORDRE = 1
            WHERE RPJCE_DATE_CREATION >= '{Depuis}' AND RPJCE_ETAT_TRAITEMENT_RIG = 'A' AND RPJCE_FLUX IS NOT NULL ORDER BY CASE WHEN CONVERT(varchar(max), RPJCE_FLUX) LIKE '%</pieceJointe>%<pieceJointe>%' THEN 0 ELSE 1 END, HASHBYTES('SHA2_256', CONVERT(varchar(12), RPJCE_ID_RPJCE))
            """))
        {
            if ((int)(await Lire(cible, """
                SELECT COUNT(*) n FROM pcol.Audience WHERE Id = @a AND EXISTS (SELECT 1 FROM jeu.AvocatNommeV2 WHERE MNDTR_NUMERO_CNBF = @c AND MNDTR_ACTIF = 1 AND MNDTR_ABREGE IS NOT NULL)
                AND NOT EXISTS (SELECT 1 FROM v2.DEMAT_RPJC_ENR WHERE RPJCE_REFERENCE_DEMANDE = @r)
                """, ("@a", e["a"]), ("@c", e["c"]), ("@r", e["r"])))[0]["n"]! == 0) continue;
            await File.WriteAllBytesAsync(Path.Combine(rpva, (string)e["n"]!), Fichier(FamilleRpva.Enrolement, (byte[])e["f"]!, client + abonne));
            enrolement = (string)e["r"]!;
            break;
        }
        exiger(enrolement.Length > 0, $"un enrôlement d'avocat déposé dans {rpva} (référence {enrolement})");

        // Une requete en injonction de payer que la base n'a pas.
        var saisine = "";
        foreach (var s in await Lire(rig, $"""
            SELECT c.*, d.DMND_NOM, d.DMND_CODE_PROSS, e.ENCMT_MONTANT, e.ENCMT_MODE_PAIEMENT, e.ENCMT_COMMENTAIRE, e.ENCMT_EXT_ID, e.ENCMT_EXT_DATE, e.ENCMT_DESIGNATION_PAYEUR, CONVERT(varchar(20), NULL) INSTN_NUM_ROLE
            FROM DEMAT_TRIBUNAL_DIGITAL_CREFO c JOIN DEMANDE d ON d.DMND_ID_DMND = c.DTDCREFO_ID_DMND LEFT JOIN ENCAISSEMENT e ON e.ENCMT_ID_ARRV = d.DMND_ID_ARRV AND e.ENCMT_EXT_SOURCE = 'EDI'
            WHERE c.DTDCREFO_DATE_CREATION >= '{Depuis}' AND c.DTDCREFO_TYPE_FORMALITE = 'TD_RQT_INJ_PAYER' AND c.DTDCREFO_NUM_AFFAIRE IS NULL ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), c.DTDCREFO_ID_DTDCREFO))
            """))
        {
            if ((int)(await Lire(cible, "SELECT COUNT(*) n FROM v2.DEMAT_TRIBUNAL_DIGITAL_CREFO WHERE DTDCREFO_NUM_CREFO = @n", ("@n", s["DTDCREFO_NUM_CREFO"])))[0]["n"]! > 0) continue;
            saisine = (string)s["DTDCREFO_NUM_CREFO"]!;
            await File.WriteAllBytesAsync(Path.Combine(td, $"C{client}A{abonne}L000001D20261223H090000TCREFOPJUDI.zip"), FichierSaisines(client + abonne, [(s, NomSaisine(s), null)]));
            break;
        }
        exiger(saisine.Length > 0, $"une saisine du Tribunal digital déposée dans {td} (n° {saisine})");
        await File.WriteAllLinesAsync(Path.Combine(dossier, "reglages.ps1"), new (string, string)[]
        {
            ("Rpva__Greffes", Greffe), ("Rpva__DossierReception", rpva), ("Rpva__DossierSchemas", Schemas), ("Rpva__Destinataire", "00120001"), ($"Rpva__{Greffe}__CodeClient", client), ($"Rpva__{Greffe}__CodeAbonne", abonne),
            ("TribunalDigital__Greffes", Greffe), ("TribunalDigital__DossierReception", td), ("TribunalDigital__DossierSchemas", Schemas), ("TribunalDigital__Destinataire", "10200001"), ($"TribunalDigital__{Greffe}__CodeClient", client),
            ($"TribunalDigital__{Greffe}__CodeAbonne", abonne), ($"TribunalDigital__{Greffe}__CodeGreffeExtelia", extelia), ($"TribunalDigital__{Greffe}__Nom", "Grenoble"), ("DossierSortie", sortie),
        }.Select(r => $"$env:Echanges__{r.Item1} = '{r.Item2}'"));
    }
}
