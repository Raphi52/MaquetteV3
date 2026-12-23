using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES SURVEILLANCES DONT LES DOSSIERS VIENNENT D'INFOGREFFE (parametre DataSet de la nature : SDEADPM et SDEADBE « PersonnesDecedees », SADIRPM, SDENODI et SFORMDIR
/// « PMNonAJour »). Lot 10 du plan-9ec7f16d, 23/12/2026 : 586 des relances de RIG_DEV depuis 2025 sont des SDEADPM.
///
/// L'ECRAN DE RIG v2 N'APPELLE PAS INFOGREFFE : il lit le jeu de donnees que l'echange de nuit a RANGE DANS LA BASE DU GREFFE (NDILIND_IFG_DATARECORDS ;
/// NatureDiligence._GetDataInfogreffeJson, NatureDiligence.indicateurs.cs:55-60). La V3 lit le meme, repris dans rcs.IndicateurNatureDiligence.DonneesInfogreffe
/// (migration RCS-110). Le telechargement lui-meme est un echange avec un partenaire : il n'est pas ici, et reste eteint.
///
/// LA RELANCE (_GetResultatRechercheInfoGreffe, NatureDiligence.parametre.cs:1398-1640 de RIG v2 au 17/12/2026), dans l'ordre du jeu, une ligne par SIREN :
///   - personnes decedees (Surveillances.Json.cs:168-190) : une ligne sans nom, prenoms, naissance ou deces est ignoree ; PM non a jour (:273-318) : une ligne sans
///     valeur existante est ignoree -- code postal (SADIRPM), denomination (SDENODI), forme juridique (SFORMDIR) ;
///   - un SIREN valide (Siren.IsValid) ; le dernier dossier de ce SIREN (GetDossierRCSLastByNumSiren : le non radie d'abord, puis la derniere immatriculation), non radie ;
///   - ecarte : un dossier a procedure collective, texte PC et mention « P » a la fois ; une procedure dont la solution ou la cloture n'est pas surveillee (DCA) ; un type
///     de dossier que la nature ne vise pas ; uni ou pluripersonnel ; une diligence de la nature deja en cours ; un dossier exclu de la nature ;
///   - la personne decedee cherchee parmi les dirigeants (SDEADPM), les beneficiaires (SDEADBE) ou l'inscrit : meme nom, memes prenoms, meme lieu et meme date de
///     naissance (casse et accents ignores) ; absente, la ligne le dit (« Aucun dirigeant s'appelant ... ») et part decochee. RIG v2 efface l'avertissement « est partant »
///     juste apres l'avoir pose (:1573-1580) : il ne se montre jamais, ici non plus.
/// L'INJONCTION (:1641-1725) : la relance 1 echue, sans injonction ni formalite en attente (<see cref="SqlInjonctionInfogreffe"/>).
/// </summary>
internal static partial class RechercheSurveillancesV2
{
    private sealed record Signalement(string Siren, string Nom, string Prenoms, string LieuNaissance, string DateNaissance)
    {
        public List<string> Phrases { get; } = [];
    }

    private static async Task<Resultat> DepuisInfogreffeAsync(Lecture lire, Nature n, Criteres c, CancellationToken ct)
    {
        var json = await ScalaireAsync(lire, "SELECT TOP (1) DonneesInfogreffe FROM rcs.IndicateurNatureDiligence WHERE NatureDiligence = @n ORDER BY Id", ct, new SqlParameter("@n", n.Code)) as string;
        if (string.IsNullOrWhiteSpace(json)) return new Resultat([], 0, Infogreffe(n.Code));
        var signalements = Signalements(json, n.ParType("DataSet", "Infogreffe")!, n.Code).Where(s => SirenValide(s.Siren)).ToList();
        var parSiren = await DossiersParSirenAsync(lire, n, c, [.. signalements.Select(s => s.Siren)], ct);
        var retenus = signalements.Where(s => parSiren.ContainsKey(s.Siren)).Take(c.NombreMax).ToList();
        var personnes = n.Code is "SDEADPM" or "SDEADBE" ? await PersonnesAsync(lire, n.Code, [.. retenus.Select(s => parSiren[s.Siren])], ct) : null;
        var trouves = retenus.Select(s =>
        {
            var id = parSiren[s.Siren];
            return new Trouve(id, "", null, null, null, null) { InfosCourrier = string.Join("\r\n", s.Phrases), Avertissement = personnes is null ? "" : Avertissement(s, personnes[id].ToList(), n.Code == "SDEADPM" ? "dirigeant" : "BE") };
        });
        // Deux SIREN du jeu ne visent jamais le meme dossier ; le garde vaut pour un jeu qui repeterait un SIREN sous deux formes.
        var dossiers = await ParNumeroAsync(lire, trouves.DistinctBy(t => t.IdDossier), ct);
        return new Resultat(dossiers, dossiers.Count, null);
    }

    /// <summary>Une ligne par SIREN, dans l'ordre du jeu ; les deux formes de l'API d'Infogreffe (« fields », ou « record.fields » dans la version 2).</summary>
    private static List<Signalement> Signalements(string json, string jeu, string nature)
    {
        var lignes = new List<Signalement>();
        var connus = new Dictionary<string, Signalement>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        foreach (var e in document.RootElement.EnumerateArray())
        {
            var fields = e.TryGetProperty("fields", out var f) ? f : e.GetProperty("record").GetProperty("fields");
            string? Champ(string nom) => fields.TryGetProperty(nom, out var v) && v.ValueKind != JsonValueKind.Null ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText() : null;
            if (Champ("siren") is not { Length: > 0 } siren) continue;
            if (jeu == "PersonnesDecedees")
            {
                if (Champ("nom_patronymique") is null || Champ("prenoms") is null || Champ("date_de_naissance") is null || Champ("date_deces") is null) continue;
            }
            else if (string.IsNullOrEmpty(Champ(nature switch { "SADIRPM" => "cp_dirigeant", "SDENODI" => "denomination_dirigeant", _ => "forme_juridique_dirigeant" }))) continue;
            if (!connus.TryGetValue(siren, out var s))
                lignes.Add(connus[siren] = s = new Signalement(siren, Champ("nom_patronymique") ?? "", Champ("prenoms") ?? "", Champ("commune_naissance") ?? "", Champ("date_de_naissance") ?? ""));
            var phrase = Phrase(nature, Champ);
            // Une personne deja dite ne se repete pas ; les valeurs d'une PM, si (GetExtractionDataInfoGreffe, Surveillances.Json.cs:168-190 et :273-318).
            if (jeu != "PersonnesDecedees" || !s.Phrases.Contains(phrase)) s.Phrases.Add(phrase);
        }
        return lignes;
    }

    /// <summary>La phrase du courrier (NatureDiligenceRecherche.SetInfosCourrier, NatureDiligence.cs:333-390). RIG v2 y laisse « [PVREPLACE] » pour un point-virgule (son remplacement
    /// n'est pas repris) : ici, le point-virgule.</summary>
    private static string Phrase(string nature, Func<string, string?> champ)
    {
        static string Jour(string? d) => DateTime.TryParse(d, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var j) ? FormeLigne.Date(j) : d ?? "";
        string Pm(string quoi, string existante, string attendue)
            => $"Il apparaît que {quoi} de {champ("denomination_dirigeant")} dont le numéro SIREN est {champ("siren_dirigeant")} est {champ(existante)} alors qu'elle devrait être {champ(attendue)}.";
        return nature switch
        {
            "SADIRPM" => Pm("l'adresse", "cp_dirigeant", "cp_attendu"),
            "SDENODI" => Pm("la dénomination", "denomination_dirigeant", "denomination_attendue"),
            "SFORMDIR" => Pm("la forme juridique", "forme_juridique_dirigeant", "forme_juridique_attendue"),
            _ => $"Il apparaît que le {(nature == "SDEADBE" ? "bénéficiaire effectif" : "dirigeant")} {champ("nom_patronymique")!.ToUpper(CultureInfo.GetCultureInfo("fr-FR"))} "
                 + $"{CultureInfo.GetCultureInfo("fr-FR").TextInfo.ToTitleCase(champ("prenoms")!.ToLower(CultureInfo.GetCultureInfo("fr-FR")))} né(e) le {Jour(champ("date_de_naissance"))} est décédé(e) le {Jour(champ("date_deces"))}.",
        };
    }

    /// <summary>Siren.IsValid (Numerotation\Siren.cs:22-35) : neuf chiffres et la cle de Luhn.</summary>
    private static bool SirenValide(string siren)
    {
        if (siren.Length != 9 || !siren.All(char.IsAsciiDigit)) return false;
        var somme = 0;
        for (var i = 0; i < 9; i++)
        {
            var chiffre = siren[i] - '0';
            somme += i % 2 == 0 ? chiffre : chiffre * 2 > 9 ? chiffre * 2 - 9 : chiffre * 2;
        }
        return somme % 10 == 0;
    }

    /// <summary>Le dossier a relancer de chaque SIREN (en tete) ; un SIREN sans dossier retenu n'y est pas.</summary>
    private static async Task<Dictionary<string, int>> DossiersParSirenAsync(Lecture lire, Nature n, Criteres c, IReadOnlyList<string> sirens, CancellationToken ct)
    {
        var parSiren = new Dictionary<string, int>(StringComparer.Ordinal);
        if (c.TypesDossier.Count == 0) return parSiren;
        var associe = c.UniOuPluri switch { "UNI" => "AND ISNULL(pm.INSPM_ASSOCIE_UNIQUE, 0) = 1", "PLURI" => "AND pm.INSPM_ASSOCIE_UNIQUE = 0", _ => "" };
        foreach (var lot in sirens.Chunk(500))
        {
            await using var r = await lire($"""
                SELECT s.Siren, s.Id FROM (
                    SELECT Id, Siren, TypeRcs, DateRadiation, ProcedureCollective,
                           ROW_NUMBER() OVER (PARTITION BY Siren ORDER BY CASE WHEN DateRadiation IS NULL THEN 1 ELSE 2 END, DateImmatriculation DESC, Id) AS Rang
                    FROM rcs.Dossier WHERE Siren IN ({string.Join(", ", lot.Select(Texte))})) AS s
                LEFT JOIN v2.INSCRIT_PM AS pm ON pm.INSPM_ID_DSRCS = s.Id
                WHERE s.Rang = 1 AND s.DateRadiation IS NULL AND s.TypeRcs IN ({string.Join(", ", c.TypesDossier.Select(Texte))}) {associe}
                  AND NOT (s.ProcedureCollective IS NOT NULL AND EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_DSRCS = s.Id)
                           AND EXISTS (SELECT 1 FROM rcs.Mention AS m JOIN rcs.TypeMention AS t ON t.Code = m.TypeMention WHERE m.IdDossier = s.Id AND t.Nature = 'P' AND m.EstDiffusable = 1))
                  AND NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS p JOIN v2.CODE_SOLUTION AS x ON x.R_CODESOLUTI_VALEUR = p.PRCLL_CODE_SOLUTION WHERE p.PRCLL_ID_DSRCS = s.Id AND x.R_CODESOLUTI_SURVEILLANCE_DCA = 0)
                  AND NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS p JOIN v2.CODE_CLOTURE AS x ON x.R_CODECLOTUR_VALEUR = p.PRCLL_CODE_CLOTURE WHERE p.PRCLL_ID_DSRCS = s.Id AND x.R_CODECLOTUR_SURVEILLANCE_DCA = 0)
                  AND NOT EXISTS (SELECT 1 FROM rcs.Diligence AS g JOIN rcs.Action AS a ON a.Id = g.IdActionRcs WHERE a.IdDossier = s.Id AND g.NatureDiligence = @n AND g.EtatDiligence = '1')
                  AND NOT EXISTS (SELECT 1 FROM rcs.DiligenceExclue AS x WHERE x.IdDossier = s.Id AND x.NatureDiligence = @n)
                """, ct, new SqlParameter("@n", n.Code));
            while (await r.ReadAsync(ct)) parSiren.TryAdd(r.GetString(0).Trim(), r.GetInt32(1));
        }
        return parSiren;
    }

    private sealed record Personne(string Nom, string Prenoms, string Lieu, DateTime? Naissance);

    private static async Task<ILookup<int, Personne>> PersonnesAsync(Lecture lire, string nature, IReadOnlyList<int> dossiers, CancellationToken ct)
    {
        var personnes = new List<(int Dossier, Personne P)>();
        foreach (var lot in dossiers.Chunk(500))
        {
            await using var r = await lire(nature == "SDEADPM" ? $"""
                SELECT d.DRGNT_ID_DSRCS, p.DRGPP_PATRONYME, p.DRGPP_PRENOMS_ETAT_CIVIL, p.DRGPP_LIEU_NAISSANCE, p.DRGPP_DATE_NAISSANCE
                FROM v2.DIRIGEANT AS d JOIN v2.DIRIGEANT_PP AS p ON p.DRGPP_ID_DRGNT = d.DRGNT_ID_DRGNT WHERE d.DRGNT_ID_DSRCS IN ({string.Join(",", lot)})
                """ : $"""
                SELECT b.BENEF_ID_DSRCS, b.BENEF_PATRONYME, b.BENEF_PRENOM_ETAT_CIVIL, b.BENEF_LIEU_NAISSANCE, b.BENEF_DATE_NAISSANCE
                FROM v2.BENEFICIAIRE_EFFECTIF AS b WHERE b.BENEF_ID_DSRCS IN ({string.Join(",", lot)})
                """, ct);
            string T(int i) => r.IsDBNull(i) ? "" : r.GetString(i);
            while (await r.ReadAsync(ct)) personnes.Add((r.GetInt32(0), new Personne(T(1), T(2), T(3), r.IsDBNull(4) ? null : r.GetDateTime(4))));
        }
        return personnes.ToLookup(p => p.Dossier, p => p.P);
    }

    /// <summary>« Aucun dirigeant s'appelant ... n'a pu etre trouve. » (:1565-1570) ; vide si le dossier porte la personne.</summary>
    private static string Avertissement(Signalement s, IReadOnlyCollection<Personne> personnes, string quoi)
    {
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        if (personnes.Count == 0) return $"Il n'existe aucun {quoi} sur le dossier.";
        var lisible = DateTime.TryParse(s.DateNaissance, fr, DateTimeStyles.None, out var naissance);
        bool Egal(string a, string b) => string.Compare(a.ToLower(fr), b.ToLower(fr), fr, CompareOptions.IgnoreNonSpace) == 0;
        if (lisible && personnes.Any(p => Egal(p.Nom, s.Nom) && Egal(p.Prenoms, s.Prenoms) && Egal(p.Lieu, s.LieuNaissance) && p.Naissance?.Date == naissance.Date)) return "";
        return $"Aucun {quoi} s'appelant {s.Nom} {s.Prenoms} né(e) le {FormeLigne.Date(naissance)} à {s.LieuNaissance} n'a pu être trouvé.";
    }

    /// <summary>La requete RIG v2 des injonctions d'une nature d'Infogreffe, en noms V2 (:1641-1725) : (resultats, comptage).</summary>
    private static (string Resultats, string Comptage)? SqlInjonctionInfogreffe(Nature n, Criteres c)
    {
        var dossier = $"""
            Dossier AS (
                SELECT DISTINCT DSSRC_ID_DSRCS, DSSRC_TYPE_RCS, DSSRC_DATE_RADIATION
                FROM DOSSIER_RCS
                INNER JOIN ACTION_RCS ON DSSRC_ID_DSRCS = ACTRC_ID_DSRCS
                INNER JOIN INSCRIT_PM ON INSPM_ID_DSRCS = DSSRC_ID_DSRCS
                INNER JOIN DILIGENCE_RCS ON DLGRC_ID_ACTRC = ACTRC_ID_ACTRC AND DLGRC_NATURE_DILIGENCE = {Texte(n.Code)} AND DLGRC_ETAT_DILIGENCE = 1 AND DLGRC_ETAT_RELANCE = 2
                INNER JOIN RELANCE_RCS ON RLCRC_ID_DLGRC = DLGRC_ID_DLGRC AND RLCRC_NUM_ORDRE = 1 AND RLCRC_DATE_LIMITE < GETDATE())
            """;
        var filtre = $"""
             FROM Dossier WHERE DSSRC_DATE_RADIATION IS NULL
              AND NOT EXISTS (SELECT 1 FROM DEMANDE WHERE DMND_CODE_PROSS LIKE '%[MR][BCD]1%' AND DMND_ETAT_DEMANDE IN ('Q', 'W', 'I', 'N') AND DMND_ID_DSRCS = DSSRC_ID_DSRCS)
              AND NOT EXISTS (SELECT 1 FROM RELANCE_RCS REL INNER JOIN DILIGENCE_RCS ON DLGRC_ID_DLGRC = RLCRC_ID_DLGRC INNER JOIN ACTION_RCS ON ACTRC_ID_ACTRC = DLGRC_ID_ACTRC
                              WHERE ACTRC_ID_DSRCS = DSSRC_ID_DSRCS AND REL.RLCRC_TYPE_RELANCE = {Texte(CodeTypeRelance(n.Code))} AND RLCRC_ID_INSTN IS NOT NULL)
              AND NOT EXISTS (SELECT 1 FROM DILIGENCE_RCS_EXCLUE WHERE DLGEX_ID_DSRCS = DSSRC_ID_DSRCS AND DLGEX_NATURE_DILIGENCE = {Texte(n.Code)})
              AND DSSRC_TYPE_RCS IN ({string.Join(", ", c.TypesDossier.DefaultIfEmpty("").Select(Texte))})
            """;
        return ($"{dossier} SELECT TOP {c.NombreMax.ToString(CultureInfo.InvariantCulture)} DSSRC_ID_DSRCS{filtre} ORDER BY DSSRC_ID_DSRCS", $"{dossier} SELECT COUNT(DISTINCT DSSRC_ID_DSRCS) AS nbElem{filtre}");
    }
}
