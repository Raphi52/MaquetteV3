using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE REGISTRE DES ARRIVEES DES FORMALITES (LRDADF_1, processus REGR de RIG v2 ; lot 39 du plan-9ec7f16d, 25/12/2026) : chaque formalite arrivee, ses reclamations et ses regularisations, la suite donnee, et le
/// delai moyen de traitement en jours ouvres. SOURCE : VB6\Bin Ult\ULT_EHEURTIER\ULT_EHEURTIER_EDI\ULT_GEN_RDADF.cls (OnEvt, CalculerDelai).
/// </summary>
internal static partial class FluxEditionsRcs
{
    private static async Task<bool> ArriveesFormalitesAsync(FluxXml flux, SqlConnection cn, IReadOnlyDictionary<string, string> p, CancellationToken ct)
    {
        if (Date(p, ParamDu) is not { } du || Date(p, ParamAu) is not { } au) return false;
        const string actions = """
            FROM rcs.Action AS a JOIN v2.DEMANDE AS d ON d.DMND_ID_ACTRC = a.Id
            WHERE a.DateArrivee >= @du AND a.DateArrivee <= @au AND EXISTS (SELECT 1 FROM rec.TypeDemande AS t WHERE t.Reference = a.CodeProcessus AND t.RegistreArrivee = 1)
            """;
        var lignes = await LignesAsync(cn, $"""
            SELECT x.*, s.NumeroGestion, m.Denomination, i.Civilite, i.NomUsage, i.Prenom, r.DateFormalite FROM (
                SELECT a.Id, a.NumeroArrivee, a.DateArrivee, a.CodeProcessus, a.IdDossier, a.IdInscriptionRegistre, d.DMND_NUM_INDICATIF, d.DMND_NOM, d.DMND_ETAT_DEMANDE, ROW_NUMBER() OVER (PARTITION BY a.Id ORDER BY d.DMND_ID_DMND) AS Rang {actions}) AS x
            LEFT JOIN rcs.Dossier AS s ON s.Id = x.IdDossier LEFT JOIN rcs.InscritMoral AS m ON m.IdDossier = s.Id LEFT JOIN rcs.InscritPhysique AS i ON i.IdDossier = s.Id
            LEFT JOIN rcs.InscriptionRegistre AS r ON r.Id = x.IdInscriptionRegistre WHERE x.Rang = 1 ORDER BY x.NumeroArrivee, x.Id
            """, ct, ("@du", du), ("@au", au));
        var etapes = (await LignesAsync(cn, $"""
            SELECT a.Id, e.EVATDT_ETAT_DEMANDE AS Etat, e.EVATDT_DATE_TRAITEMENT AS Traite, e.EVATDT_DATE_RECEPTION AS Regularise
            {actions.Replace("WHERE", "JOIN v2.EVENEMENT_ATTENDU AS n ON n.EVNAT_ID_DMND = d.DMND_ID_DMND JOIN v2.EVENEMENT_ATTENDU_DETAIL AS e ON e.EVATDT_ID_EVNAT = n.EVNAT_ID_EVNAT\nWHERE", StringComparison.Ordinal)}
              AND ISNULL(e.EVATDT_ETAT_DEMANDE, '') <> '' ORDER BY e.EVATDT_ID_EVATDT
            """, ct, ("@du", du), ("@au", au))).ToLookup(e => (int)e["Id"]!);
        var libelles = (await LignesAsync(cn, "SELECT R_ETATDEMAND_VALEUR AS Code, R_ETATDEMAND_SIMPLIFIE_EDIT AS Libelle FROM v2.ETAT_DEMANDE", ct)).ToDictionary(l => FluxModelesHtml.Texte(l["Code"]).Trim(), l => FluxModelesHtml.Texte(l["Libelle"]));

        var etape = flux.Etape("registre des arrivées", false);
        var (total, comptes) = (0, 0);
        var suites = new List<Action>();
        foreach (var f in lignes)
        {
            string V(string c) => FluxModelesHtml.Texte(f[c]).Trim();
            var nom = V("Denomination").Length + V("Civilite").Length + V("NomUsage").Length + V("Prenom").Length > 0 ? $"{V("Denomination")}{V("Civilite")} {V("NomUsage")} {V("Prenom")}".Trim() : V("DMND_NOM");
            string[] identite = [V("NumeroArrivee"), DateVb(f["DateArrivee"]), nom, V("CodeProcessus"), V("NumeroGestion") is { Length: > 0 } g ? g : V("DMND_NUM_INDICATIF")];
            void Ligne(string etat, string traite, string regularise, string delai)
            {
                var i = identite;
                suites.Add(() => etape.Operation("Données").Ult("NArr", i[0]).Ult("DArr", i[1]).Ult("Deno", i[2]).Ult("Nat", i[3]).Ult("Gestion", i[4])
                    .Ult("Etat", libelles.GetValueOrDefault(etat, "")).Ult("Trtmt", traite).Ult("Regul", regularise).Ult("Delai", delai));
                identite = ["", "", "", "", ""];   // Une formalite sur plusieurs lignes ne se nomme qu'a la premiere.
            }
            string Delai(object? debut, object? fin)
            {
                if (debut is not DateTime d1 || fin is not DateTime d2) return "";
                var jours = 0;
                for (var j = d1.Date; j < d2.Date; j = j.AddDays(1)) if (j.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) jours++;
                (total, comptes) = (total + jours, comptes + 1);
                return jours.ToString(CultureInfo.InvariantCulture);
            }
            var (depart, reclamee, etat) = (f["DateArrivee"], false, V("DMND_ETAT_DEMANDE"));
            foreach (var e in etapes[(int)f["Id"]!])
            {
                var code = FluxModelesHtml.Texte(e["Etat"]).Trim();
                reclamee |= code == "N";
                Ligne(code, DateVb(e["Traite"]), DateVb(e["Regularise"]), Delai(depart, e["Traite"]));
                depart = e["Regularise"];
            }
            if (etapes[(int)f["Id"]!].Any() && etat is not ("V" or "R")) continue;
            Ligne(etat, Jour(f["DateFormalite"]), "", reclamee && etat == "R" ? "" : Delai(depart, f["DateFormalite"]));
        }
        etape.Operation("generation registre").Ult("DateDebut", Jour(du)).Ult("DateFin", Jour(au)).Ult("MDEB", comptes == 0 ? "0" : ((double)total / comptes).ToString("0.00", FluxModelesHtml.Fr));
        foreach (var ecrire in suites) ecrire();
        return true;
    }

    /// <summary>Une date telle que VB6 l'ecrit : son heure seulement si elle en a une, a la seconde la plus proche.</summary>
    private static string DateVb(object? date)
    {
        if (date is not DateTime d) return "";
        var seconde = d.AddMilliseconds(500);
        return seconde.ToString(seconde.TimeOfDay < TimeSpan.FromSeconds(1) ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm:ss", FluxModelesHtml.Fr);
    }
}
