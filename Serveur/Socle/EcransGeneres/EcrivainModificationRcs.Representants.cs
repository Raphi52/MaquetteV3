using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE REPRÉSENTANT PERMANENT D'UNE SOCIÉTÉ DIRIGEANTE, dans une modification (lot 1 du plan-30d57fd7, 23/12/2026) : celui qui part, celui qui arrive, et les phrases que RIG v2 compose.
///   - LA MENTION (ULT_CMPMNTOBS.cls:1682-1691, TexteDirigeantPM) : une société dirigeante modifiée (« M ») qui garde son nom, sa forme et sa fonction s'écrit « modification du représentant permanent de
///     <fonction> <société> <forme> », MÊME QUAND SEUL SON SIÈGE A CHANGÉ : TexteRepresentantPM (:1697) rend toujours vrai. Dessous, « Départ du représentant : … » et « Ajout du représentant : … »
///     (:1764-1766), « Madame Prénoms USAGE née PATRONYME » pour une femme dont le nom d'usage diffère. 62 des 3 852 MB1 et MD1 validées depuis le 13/06/2025 portent cette phrase.
///   - L'ANNONCE (BodaccRepresentant, ULT_GERBODIMR.cls:2598) : « Modification du(es) représentant(s) permanent(s) de <fonction> <société> <forme> : X n'est plus représentant permanent; Y devient
///     représentant permanent. » ; rien quand aucun représentant ne change.
///   - LES LIGNES : le partant supprimé (« P », rang 100 001 et suivants), le nouveau au rang 1 (« N »), la société « M » (28 demandes depuis 2025 : 6981827, 6962857, 6876582...).
/// </summary>
internal sealed partial class EcrivainModificationRcs
{
    internal const string ChampChangementsRepresentant = "Changements de représentant permanent", ColonneMouvement = "Mouvement (arrive ou part)";
    internal const string ColonneRepresentantOcculte = "Représentant permanent";
    private const string Arrive = "arrive", Part = "part";

    /// <summary>Ce qu'une société dirigeante du dossier change à ses représentants : ceux qui partent (leur ligne), ceux qui arrivent. Aucun des deux : la société est seulement marquée modifiée.</summary>
    private sealed record Representants(DirigeantInscrit Societe)
    {
        public List<(int Id, Representant Qui)> Partants { get; } = [];
        public List<Representant> Nouveaux { get; } = [];
    }

    /// <summary>La grille « Changements de représentant permanent » : une ligne par personne, désignée par la fonction et la dénomination de sa société, telles qu'inscrites.</summary>
    private static async Task<List<Representants>> LireRepresentantsAsync(GesteEnCours geste, int idDossier, string texte, DateTime jour, List<ChampEnErreur> erreurs,
        Func<string, string, string, string, string, string, Task<DirigeantInscrit?>> designer, CancellationToken ct)
    {
        static bool EstLui(Representant q, ListeSaisie.Ligne l) => string.Equals(q.Nom, l[ColonneNom], StringComparison.OrdinalIgnoreCase)
            && (l[ColonnePrenoms].Length == 0 || string.Equals(q.Prenoms, l[ColonnePrenoms], StringComparison.OrdinalIgnoreCase));
        var lus = new List<Representants>();
        foreach (var l in ListeSaisie.Lire(texte, EtapeDirigeants, ChampChangementsRepresentant, erreurs))
        {
            void Rouge(string message) => erreurs.Add(IssueGeste.Champ(EtapeDirigeants, ChampChangementsRepresentant, $"Ligne {l.Rang} : {message}"));
            if (new[] { ColonneFonction, ColonneDenomination }.Where(c => l[c].Length == 0).ToList() is { Count: > 0 } manquants) { Rouge(Manquent(manquants)); continue; }
            var mouvement = l[ColonneMouvement].ToLowerInvariant();
            if (mouvement is not ("" or Arrive or Part)) { Rouge($"« {l[ColonneMouvement]} » n'est pas un mouvement : « {Arrive} », « {Part} », ou vide si seule la société est modifiée."); continue; }
            // La même société a parfois deux sièges au conseil, un par représentant (6962857) : celui qui part dit lequel ; celui qui arrive prend le siège de la ligne d'avant.
            var fonction = l[ColonneFonction].ToUpperInvariant();
            var memes = await DirigeantsAsync(geste, idDossier, fonction, l[ColonneDenomination], ct);
            DirigeantInscrit? societe = null;
            if (memes.Count > 1 && mouvement == Part)
                foreach (var m in memes) if ((await RepresentantsInscritsAsync(geste, m.Id, ct)).Any(x => EstLui(x.Qui, l))) { societe = m; break; }
            if (memes.Count > 1 && mouvement == Arrive) societe = lus.LastOrDefault(x => x.Partants.Count > x.Nouveaux.Count && memes.Any(m => m.Id == x.Societe.Id))?.Societe;
            societe ??= await designer(EtapeDirigeants, ChampChangementsRepresentant, l[ColonneFonction], l[ColonneDenomination], "change de représentant : nommez d'abord celui qui part", "");
            if (societe is null) continue;
            if (societe.FormePm is null) { Rouge($"« {societe.Patronyme} » est une personne physique : elle n'a pas de représentant permanent."); continue; }
            var r = lus.FirstOrDefault(x => x.Societe.Id == societe.Id);
            if (r is null) lus.Add(r = new Representants(societe));
            if (mouvement.Length == 0)
            {
                if (!l.Vide(ColonneNom, ColonnePrenoms)) Rouge($"dites si {l[ColonneNom]} « {Arrive} » ou « {Part} ».");
                continue;
            }
            if (mouvement == Part)
            {
                if (l[ColonneNom].Length == 0) { Rouge(Manquent([ColonneNom])); continue; }
                var trouves = (await RepresentantsInscritsAsync(geste, societe.Id, ct)).Where(x => EstLui(x.Qui, l)).ToList();
                if (trouves.Count != 1) Rouge(trouves.Count == 0 ? $"« {l[ColonneNom]} » n'est pas un représentant permanent inscrit de {societe.Patronyme}." : $"deux représentants de {societe.Patronyme} s'appellent « {l[ColonneNom]} » : saisissez aussi ses prénoms.");
                else if (r.Partants.Any(p => p.Id == trouves[0].Id)) Rouge($"{l[ColonneNom]} est saisi deux fois.");
                else r.Partants.Add(trouves[0]);
                continue;
            }
            var (pays, refusPays) = await PaysAsync(geste, l[ColonneDomPays], ct);
            if (refusPays is not null) { Rouge(refusPays); continue; }
            if (new[] { ColonneCivilite, ColonneNom, ColonnePrenoms, ColonneNaissance, ColonneLieu, ColonneDomVoie, ColonneDomCp, ColonneDomCommune }.Where(c => l[c].Length == 0 && !(c == ColonneDomCp && pays != "FRA")).ToList() is { Count: > 0 } vides)
            { Rouge(Manquent(vides)); continue; }
            if (ListeSaisie.Date(l[ColonneNaissance]) is not { } naissance || naissance >= jour) { Rouge($"« {l[ColonneNaissance]} » n'est pas une date de naissance (jj/mm/aaaa) antérieure à la date du jour."); continue; }
            if (await PersonnesRcs.EtatCivilInconnuAsync(geste, l[ColonneCivilite].ToUpperInvariant(), l[ChampPays].ToUpperInvariant(), l[ColonneNationalite].ToUpperInvariant(), ct) is { } codeInconnu) { Rouge(codeInconnu); continue; }
            if (pays == "FRA" && !CodePostalFrancais(l[ColonneDomCp])) { Rouge($"le code postal du domicile « {l[ColonneDomCp]} » doit compter cinq chiffres."); continue; }
            r.Nouveaux.Add(new Representant(l[ColonneCivilite].ToUpperInvariant(), l[ColonneNom].ToUpperInvariant(), l[ColonnePrenoms], naissance, l[ColonneLieu], NulSiVide(l[ColonneNationalite].ToUpperInvariant()) ?? "FRA",
                l[ColonneDomVoie], l[ColonneDomCp], l[ColonneDomCommune], NulSiVide(l[ChampNomUsage].ToUpperInvariant()), NulSiVide(l[ChampDepartement]), NulSiVide(l[ChampPays].ToUpperInvariant()), pays));
        }
        return lus;
    }

    /// <summary>Les représentants permanents actifs de la société dirigeante <paramref name="dirigeant"/> : ce que la mention et l'annonce disent d'eux.</summary>
    private static async Task<List<(int Id, Representant Qui)>> RepresentantsInscritsAsync(GesteEnCours geste, int dirigeant, CancellationToken ct)
    {
        var liste = new List<(int, Representant)>();
        await using var r = await geste.LireAsync("""
            SELECT Id, ISNULL(Civilite, ''), ISNULL(RTRIM(COALESCE(Patronyme, Denomination)), ''), ISNULL(RTRIM(Prenoms), ''), RTRIM(NomUsage) FROM rcs.RepresentantNomme WHERE IdDirigeant = @d AND EstSupprime = 0 ORDER BY Ordre, Id
            """, ct, new SqlParameter("@d", dirigeant));
        while (await r.ReadAsync(ct))
            liste.Add((r.GetInt32(0), new Representant(r.GetString(1), r.GetString(2), r.GetString(3), default, "", "", "", "", "", r.IsDBNull(4) ? null : r.GetString(4))));
        return liste;
    }

    /// <summary>L'adresse d'un représentant devient confidentielle (OCDOM ; TexteOccultation, ULT_CMPMNTOBS.cls:1882) : la sienne, jamais celle de sa société ; tous deux sont « M » si rien d'autre ne les
    /// change (7007480, 6840901), et la société garde sa date d'effet (4 demandes sur 4). Rend sa ligne de mention ; vide si la société n'a pas ce représentant, ce que la lecture a déjà refusé.</summary>
    private static async Task<string> OcculterRepresentantAsync(GesteEnCours geste, int idDossier, int idAction, string fonction, string societe, string representant, CancellationToken ct)
    {
        var texte = "";
        foreach (var d in await DirigeantsAsync(geste, idDossier, fonction, societe, ct))
            foreach (var (id, qui) in (await RepresentantsInscritsAsync(geste, d.Id, ct)).Where(r => EstNomme(r.Qui, representant)))
            {
                await geste.EcrireAsync("UPDATE rcs.RepresentantPermanent SET EstAdresseOccultee = 1, ModificationCfe = CASE WHEN ModificationCfe = N'N' AND IdDirigeant IN (SELECT Id FROM rcs.Dirigeant WHERE IdAction = @a) THEN N'N' ELSE N'M' END WHERE Id = @i",
                    ct, new SqlParameter("@a", idAction), new SqlParameter("@i", id));
                await geste.EcrireAsync("UPDATE rcs.Dirigeant SET ModificationCfe = CASE WHEN IdAction = @a THEN ModificationCfe ELSE N'M' END, IdAction = @a WHERE Id = @i", ct, new SqlParameter("@a", idAction), new SqlParameter("@i", d.Id));
                texte += $"\r\nOccultation de l'adresse du représentant {EcrivainImmatriculation.NomOccultation(qui.Nom, qui.Prenoms, qui.NomUsage)}";
            }
        return texte;
    }

    /// <summary>« LEMAIRE » ou « LEMAIRE Paul » désigne ce représentant.</summary>
    private static bool EstNomme(Representant q, string saisi) => string.Equals(q.Nom, saisi, StringComparison.OrdinalIgnoreCase) || string.Equals($"{q.Nom} {q.Prenoms}", saisi, StringComparison.OrdinalIgnoreCase);

    /// <summary>« \r\nDépart du représentant : X\r\nAjout du représentant : Y » (TexteRepresentantPM) ; vide sans changement.</summary>
    private static async Task<string> TexteRepresentantsAsync(GesteEnCours geste, IEnumerable<Representant> partants, IEnumerable<Representant> nouveaux, CancellationToken ct)
    {
        var texte = "";
        foreach (var (verbe, qui) in partants.Select(p => ("Départ", p)).Concat(nouveaux.Select(n => ("Ajout", n))))
        {
            var nom = qui.Civilite == "MME" && !string.IsNullOrWhiteSpace(qui.NomUsage) && qui.NomUsage != qui.Nom ? $"{qui.NomUsage} née {qui.Nom}" : qui.Nom;
            texte += $"\r\n{verbe} du représentant : {await DeveloppeAsync(geste, "ref.Civilite", qui.Civilite, ct)} {qui.Prenoms} {nom}";
        }
        return texte;
    }

    /// <summary>La société dirigeante modifiée sans changer de nom, de forme ni de fonction (R1CC12, ULT_CMPMNTOBS.cls:1687).</summary>
    private static async Task<string> LigneSocieteModifieeAsync(GesteEnCours geste, DirigeantInscrit d, string representants, CancellationToken ct)
        => $"modification du représentant permanent de {Mot(await FonctionAsync(geste, d.Fonction, ct) ?? d.Fonction)}{Mot(d.Patronyme)}{Mot(await DeveloppeAsync(geste, "ref.FormeJuridique", d.FormePm!, ct))}{SansRetour(representants)}\r\n";

    /// <summary>Ecrit(…) de RIG v2 : le texte et une espace ; son saut de ligne de tête reste (Trim de VB6 n'ôte que les espaces).</summary>
    private static string SansRetour(string representants) => representants.Length == 0 ? "" : representants.Trim(' ') + " ";

    /// <summary>La phrase de l'annonce (BodaccDirigeantPM, gcstrMODDIR_ModifMemeFct) ; null sans changement de représentant.</summary>
    private static async Task<string?> PhraseRepresentantsAsync(GesteEnCours geste, DirigeantInscrit d, Representants r, CancellationToken ct)
    {
        static string Nomme(Representant q) => $"{Mot(q.Nom)}{Mot(q.Prenoms)}{(string.IsNullOrWhiteSpace(q.NomUsage ?? q.Nom) ? "" : $"nom d'usage : {q.NomUsage ?? q.Nom}")}".Trim();
        var suite = r.Partants.Select(p => $"{Nomme(p.Qui)} n'est plus représentant permanent").Concat(r.Nouveaux.Select(n => $"{Nomme(n)} devient représentant permanent")).ToList();
        if (suite.Count == 0) return null;
        var forme = d.FormePm is { Length: > 0 } f ? await FormeSimplifieeAsync(geste, f, ct) : "";
        return $"Modification du(es) représentant(s) permanent(s) de {Mot(await FonctionAsync(geste, d.Fonction, ct) ?? d.Fonction)}{Mot(d.Patronyme)}{Mot(forme)}".TrimEnd() + $" : {string.Join("; ", suite)}.";
    }

    /// <summary>Inscrit le changement : les partants fermés à la suite des fermés, les nouveaux sur <paramref name="dirigeant"/> (la ligne qui reste, celle de sa nouvelle fonction s'il en change).</summary>
    private static async Task EcrireRepresentantsAsync(GesteEnCours geste, Representants r, int dirigeant, CancellationToken ct)
    {
        foreach (var (id, _) in r.Partants)
            await geste.EcrireAsync("""
                UPDATE rcs.RepresentantPermanent SET EstSupprime = 1, ModificationCfe = N'P',
                       Ordre = (SELECT ISNULL(MAX(x.Ordre), 100000) + 1 FROM rcs.RepresentantPermanent AS x WHERE x.IdDirigeant = @d AND x.Ordre > 100000) WHERE Id = @i
                """, ct, new SqlParameter("@d", r.Societe.Id), new SqlParameter("@i", id));
        foreach (var n in r.Nouveaux) await EcrireRepresentantAsync(geste, dirigeant, n, "N", ct);
    }
}
