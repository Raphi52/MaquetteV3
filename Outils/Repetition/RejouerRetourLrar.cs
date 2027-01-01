using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UN VRAI RETOUR DE RECOMMANDE (RETOURLRAR) DANS LA V3 et comparer (lot 24 du plan-30d57fd7, 01/01/2027).
/// L'AVANT : le pli redevient a valider, avec la date et la modalite de La Poste ; l'evenement de retour de la meme date et les retraits du role nes ensuite sont retires de l'instance.
/// LE GESTE : « Valider » par la route de « Retour de notification démat », la modalite de La Poste gardee.
/// COMPARES : la demande et ses dossiers, le pli, les evenements de retour, la facture et les editions. Deux textes ont change de forme et sont dits, sans compter : le nom de la demande et ses numeros.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 sans ecart, 4 avec, 1 si la V3 refuse, 2 pour une demande ou un jeu inutilisable.</summary>
    internal static async Task<int> RetourLrarAsync(int idDemande, string adresse, string fichier, TextWriter sortie, string? source)
    {
        if (await OuvrirJeuAsync(fichier, sortie, source ?? CopieDuJeu(fichier)) is not { } jeu) return 2;
        await using var v2 = jeu.V2;
        await using var v3 = jeu.V3;
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'RETOURLRAR' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var numeros = d is null ? [] : T(d, "DMND_LES_NUMEROS").Split(';');
        if (d is null || numeros[0].Length == 0) { sortie.WriteLine($"RETOURLRAR {idDemande} : la demande ne nomme aucun pli, rien a rejouer."); return 2; }
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;
        var pli = (await LireAsync(v2, "SELECT * FROM dbo.LRAR_INFOS WHERE LRARI_NUM_LRAR = @p", ("@p", numeros[0]))).SingleOrDefault();
        var instance = (await LireAsync(v3, "SELECT Id FROM pcol.Instance WHERE NumeroRole = @r", ("@r", d["DMND_NUM_INDICATIF"]))).FirstOrDefault()?["Id"];
        var diligence = (await LireAsync(v3, "SELECT TOP (1) IdDiligence AS i FROM rcs.Relance WHERE IdInstance = @i ORDER BY Id DESC", ("@i", instance))).FirstOrDefault()?["i"];
        if (pli is null || instance is null || diligence is null) { sortie.WriteLine($"RETOURLRAR {idDemande} : le jeu n'a pas {(pli is null ? "son pli" : instance is null ? "son instance" : "sa relance")}."); return 2; }

        // L'AVANT. RIG v2 a marque le pli « citation » en le validant.
        await ExecuterSqlAsync(v3, """
            UPDATE v2.LRAR_INFOS SET LRARI_DATE_VALIDATION_RIG = NULL, LRARI_SLN_CITATION = 0, LRARI_UTIL_MODIF = NULL WHERE LRARI_NUM_LRAR = @p;
            DECLARE @nes TABLE (Id int);
            INSERT INTO @nes SELECT Id FROM pcol.Evenement WHERE IdInstance = @i AND ((TypeEvenement = 'RETOURNOT' AND DateEvenement = CONVERT(date, @r)) OR TypeEvenement LIKE 'RETROLE%');
            UPDATE rcs.DemandeObjet SET IdEvenement = NULL WHERE IdEvenement IN (SELECT Id FROM @nes);
            DELETE FROM pcol.Evenement WHERE Id IN (SELECT Id FROM @nes);
            """, ("@p", numeros[0]), ("@i", instance), ("@r", pli["LRARI_DATE_RECEPTION"]));
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM {DEMANDE}")).Single()["d"];

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_RNSURVDEMAT"), new GesteEcran(TypeGeste.Agir, [$"{numeros[0]}:{diligence}"], new Dictionary<string, string>()) { Nom = "Valider" },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var texte = Regex.Unescape(await reponse.Content.ReadAsStringAsync());
        sortie.WriteLine($"RETOURLRAR {idDemande} (validee le {jour:dd/MM/yyyy}, {T(pli, "LRARI_TYPE_DATE")} le {pli["LRARI_DATE_RECEPTION"]:dd/MM/yyyy}, {T(d, "DMND_NUM_INDICATIF")}) : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + (texte.Length > 700 ? texte[..700] + "…" : texte));
        var neuves = await LireAsync(v3, "SELECT * FROM {DEMANDE} WHERE DMND_ID_DMND > @n ORDER BY DMND_ID_DMND", ("@n", borne));
        var neuve = neuves.FirstOrDefault(n => T(n, "DMND_CODE_PROSS") == "RETOURLRAR");
        if (!reponse.IsSuccessStatusCode || neuve is null) { sortie.WriteLine($"  RETOURLRAR {idDemande} : REFUSEE par la V3"); return 1; }

        var ecarts = 0;
        foreach (var n in neuves.Where(n => n != neuve)) { ecarts++; sortie.WriteLine($"  ECART DEMANDE : « {T(n, "DMND_NOM")} » ({T(n, "DMND_CODE_PROSS")}) en V3 seulement"); }
        var retour = $"EVNPR_ID_INSTN = {instance} AND EVNPR_CODE_EVE_PRO = 'RETOURNOT' AND EVNPR_DATE = '{pli["LRARI_DATE_RECEPTION"]:yyyyMMdd}'";
        // RIG v2 dit la modalite et la date dans le nom de la demande (« LRAR Reçu le 18/02/2025 EDT… »), puis la modalite seule depuis 2026 (« LRAR Réception EDT… ») ; la gestion s'ajoute aux numeros.
        _excuserAffaire = (colonne, _, _, _) => colonne switch
        {
            "DMND_NOM" when T(neuve, "DMND_NOM").EndsWith(numeros[0], StringComparison.Ordinal) => "la forme du nom a change dans RIG v2 en 2026",
            "DMND_LES_NUMEROS" when T(neuve, "DMND_LES_NUMEROS").Split(';') is { Length: 3 } n && n[0] == numeros[0] && n[2] == numeros[^1] => "RIG v2 y ajoute le numero de gestion depuis 2026",
            _ => null,
        };
        try
        {
            ecarts += await ComparerTablesAsync(v2, v3, d, neuve,
            [
                // Le dossier lie (« R » dans la V3) : RIG v2 le pose dans la demande meme, depuis mars 2026.
                Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"), Meme("DOSSIER_DEMANDE", "DSSDM_ID_DMND = @d AND DSSDM_CODE_SEQUENCEUR <> 'R'", "DSSDM_CODE_SEQUENCEUR"),
                Meme("LRAR_INFOS", $"LRARI_NUM_LRAR = '{numeros[0]}'", "LRARI_NUM_LRAR"), Meme("EVENEMENT_PROCEDURE", retour, "EVNPR_ID_EVNPR"), Meme("FACTURE", "FACTU_NUM_DEMANDE = @n", "FACTU_NUMERO_FACTURE"),
            ], jour, sortie);
            ecarts += await ComparerEditionsAsync(v2, v3, d, neuve, jour, sortie);
        }
        finally { _excuserAffaire = null; }
        sortie.WriteLine($"  RETOURLRAR {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
