using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>Imprimé postal, distinct de la lettre Premium. RIG_DEV, M_ULT du processus 1589,
/// opération 92730001, EV_INTER « extraire param edition » et EV_MAJCAB.</summary>
internal static class FluxLrar
{
    internal static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_LRAR", maintenant, ct);
        if (await x.EvenementAsync() is not int evenement) return null;
        // NUMLRAR est attribué à la création. Une visualisation ne doit jamais en tirer un second.
        var ligne = await FluxModelesHtml.LigneAsync(cn, """
            SELECT de.DMNED_NUM_LRAR, ev.EVNPR_CODE_EVE_PRO,
                   COALESCE(NULLIF(u.Initiales,''),UPPER(LEFT(u.Prenom,1)+LEFT(u.Nom,1))) AS Initiales,
                   i.INSTN_NUM_ROLE, a.Audience,
                   CASE WHEN ev.EVNPR_ID_INSTN IS NOT NULL THEN COALESCE(NULLIF(pc.PRCLL_NUM_PC,''),pr.PREVE_NUM_PRV)
                        WHEN ev.EVNPR_ID_PRCLL IS NOT NULL THEN pc.PRCLL_NUM_PC
                        WHEN ev.EVNPR_ID_PREVE IS NOT NULL THEN pr.PREVE_NUM_PRV ELSE m.MSINS_NUM_MESURE END AS Numero,
                   CASE WHEN ev.EVNPR_ID_INSTN IS NOT NULL THEN n.R_NATUREAFFA_SYNONYME
                        ELSE ev.EVNPR_CODE_EVE_PRO END AS Nature
            FROM v2.DEMANDE_EDITION de JOIN v2.DEMANDE d ON d.DMND_ID_DMND=de.DMNED_ID_DMND
            LEFT JOIN soc.Compte u ON u.IdV2=d.DMND_ID_UTLST
            JOIN v2.EVENEMENT_PROCEDURE ev ON ev.EVNPR_ID_EVNPR=@evenement
            LEFT JOIN v2.INSTANCE i ON i.INSTN_ID_INSTN=ev.EVNPR_ID_INSTN
            LEFT JOIN v2.NATURE_AFFAIRE n ON n.R_NATUREAFFA_VALEUR=i.INSTN_NATURE_AFFAIRE
            LEFT JOIN v2.PROCEDURE_COLLECTIVE pc ON pc.PRCLL_ID_PRCLL=CASE WHEN ev.EVNPR_ID_INSTN IS NULL THEN ev.EVNPR_ID_PRCLL ELSE i.INSTN_ID_PRCLL END
            LEFT JOIN v2.PREVENTION pr ON pr.PREVE_ID_PREVE=CASE WHEN ev.EVNPR_ID_INSTN IS NULL THEN ev.EVNPR_ID_PREVE ELSE i.INSTN_ID_PREVE END
            LEFT JOIN v2.MESURE m ON m.MSINS_ID_MSINS=ev.EVNPR_ID_MSINS
            OUTER APPLY (SELECT TOP (1) CONVERT(varchar(10),c.DateAudience,103)+ISNULL(' (ch. '+c.Chambre+')','') Audience
                         FROM pcol.AppelAffaire p JOIN pcol.Audience c ON c.Id=p.IdAudience
                         WHERE p.IdInstance=i.INSTN_ID_INSTN ORDER BY c.DateAudience DESC) a
            WHERE de.DMNED_ID_DMNED=@id
            """, ct, ("@id", e.Id), ("@evenement", evenement));
        if (ligne is null) return null;
        string Lire(string cle) => FluxModelesHtml.Texte(ligne[cle]);
        var numero = Lire("DMNED_NUM_LRAR").Trim();
        if (numero.Length == 0) numero = e.Parametres.GetValueOrDefault("NUMLRAR") ?? e.Parametres.GetValueOrDefault("NUMLR", "");
        if (string.IsNullOrWhiteSpace(numero)) return null;
        await x.DestinataireAsync();
        x.Flux.Etape("LRAR").Operation("LRAR")
            .Ult("code évènement", Lire("EVNPR_CODE_EVE_PRO")).Ult("num LRAR", numero)
            .Ult("Mise à jour du code à barre", "").Ult("code barre", CodeBarre(numero))
            .Ult("reference 1", Lire("Initiales")).Ult("reference 2", Lire("INSTN_NUM_ROLE"))
            .Ult("reference 3", Lire("Audience")).Ult("reference 4", Lire("Numero")).Ult("reference 5", Lire("Nature"));
        return x.Document;
    }

    /// <summary>L'imprime tel que RIG v2 le fait depuis que sa maquette est passee en Word (MQTT_USE_DOCX ; .docx de RIG_DEV du 31/08/2026, les marges
    /// different de quelques millimetres de l'ancienne) : la maquette .docx fusionnee avec <paramref name="flux"/>, ses codes dessines, en DOC.
    /// Null sans maquette .docx : l'appelant garde le modele .html.</summary>
    internal static async Task<byte[]?> DocumentWordAsync(SqlConnection cn, MoteurModelesHtml.Edition e, XmlDocument flux, DateTime date, CancellationToken ct)
    {
        var (maquette, _) = await DonneesEdition.MaquetteAsync(cn, null, e.Maquette, ct);
        if (maquette is null) return null;
        var greffe = await DonneesEdition.GreffeAsync(cn, null, await GreffeEditions.CodeGreffeAsync(cn, ct), date, e.Designation, e.BlocAdresse, e.Reference, ct);
        var donnees = System.Xml.Linq.XElement.Parse(flux.DocumentElement!.OuterXml);
        return await CourrierLrar.DocxEnDocAsync(CodeBarre128.DansDocx(FusionMaquette.Fusionner(maquette, new DonneesFusion(greffe, donnees))), ct);
    }

    // RIG_CliSerL_Numerotation/Numero.cls:904-1008. La police du formulaire attend des caractères
    // Code 128 B/C, y compris le contrôle modulo 103 et les protections propres à la fusion HTML.
    internal static string CodeBarre(string numero)
    {
        var s = numero.Replace(" ", "");
        // Numero.cls:948-949 et 1000-1001 : l'octet 203 est admis en plus
        // des caractères imprimables et représente le code 98 dans la clé.
        if (s.Any(c => c is not (>= ' ' and <= '~' or (char)203))) throw new InvalidDataException("Numéro de recommandé invalide.");
        var codes = new List<int>();
        bool chiffres = false;
        for (int i = 0; i < s.Length;)
        {
            bool Suite(int n) => i + n <= s.Length && !s.AsSpan(i, n).ContainsAnyExceptInRange('0', '9');
            if (!chiffres)
            {
                chiffres = Suite(i == 0 || i + 4 == s.Length ? 4 : 6);
                if (i == 0) codes.Add(chiffres ? 105 : 104);
                else if (chiffres) codes.Add(99);
            }
            if (chiffres && Suite(2))
            {
                codes.Add((s[i] - '0') * 10 + s[i + 1] - '0');
                i += 2;
                continue;
            }
            if (chiffres) codes.Add(100);
            chiffres = false;
            var caractere = s[i++];
            codes.Add(caractere == 203 ? caractere - 105 : caractere - ' ');
        }
        codes.Add(codes.Select((v, i) => v * Math.Max(i, 1)).Sum() % 103);
        codes.Add(106);
        return new string(codes.Select(v => (char)(v + (v < 95 ? 32 : 105))).ToArray())
            .Replace(" ", "Ô").Replace("|", "&#124;").Replace("[", "&#91;").Replace("]", "&#93;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
