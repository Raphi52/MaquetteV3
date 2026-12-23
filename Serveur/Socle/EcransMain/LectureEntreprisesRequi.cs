using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransMain.LectureDemandes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Réquisitions » (web/src/ecrans/EcranRequisitions.tsx) : la recherche des entreprises, lue dans la base V3 du greffe.
/// LECTURE SEULE (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 6, 26/11/2026 (marche du lot 17).
///
/// SOURCE (ancien RIG) : PROC_REQUI, OPE_REQUI_RECHERCHE.Rechercher (branche Feature/RCS/275_Refonte_Requi de D:\RigApplication,
/// Source\RIG\DLL\Processus\PROC_REQUI\Opérations\OPE_REQUI_RECHERCHE.cs:140-256) : la raison sociale, le SIREN (blancs retires),
/// l'adresse, le numero de voie, le code postal et la ville, « Inclure les supprimes », la limite de dossiers. La V2 les passe a
/// son moteur RechercheDossier (mots, phonetique, niveaux de fidelite) : RIG v3 reprend la requete de « Dossier RCS »
/// (LecteurDossierRcs.cs, PROC_VDOSSIER) -- designation qui CONTIENT la raison sociale, SIREN egal --, et l'adresse du siege
/// (rcs.Adresse de l'entreprise : voie et ville contiennent, code postal commence par, numero de voie egal).
/// NOMBRE D'INSCRIPTIONS (colonne « Nb Inscriptions », OPE_REQUI_RESULTATS.cs:363-366 de la branche 275 ; frmREQUI.cs:513-517) :
/// RechercheDossier.NombreInscription (Source\Outils\DLL\RigRecherche\Recherche\RechercheDossier.cs:127-165) -- les inscriptions
/// dont un debiteur (DEBITEUR_END) est l'entreprise, a l'adresse du siege s'il en a une, ni perimees ni radiees (RADIATION_TOTALE)
/// et diffusees a la date de fraicheur du domaine ENDETT (RechercheDossier.cs:252 et :313, RecuperationDate :180-228 : la date de
/// fraicheur du type, de son activite puis de son domaine, sinon maintenant).
/// PROCEDURE COLLECTIVE (ce qui bloque le certificat de non-faillite, EntrepriseRequi.ProcedureCollective -> CnfPossible) :
/// VerifSiPC(entreprise, « ENTR ») de OPE_REQUI_PANIER.cs:379 (regle OPE_REQUI_RESULTATS.cs:579-616) -- deux PC ou plus de
/// l'entreprise bloquent ; une seule bloque sauf si elle est non diffusable sans non-inscrit, si son code de cloture arrete la
/// diffusion (R_CODECLOTUR_ARRET_DIFF_INFO) ou si son etat est « N ». Le rouge de la designation (VerifSiPC « DOSS ») n'est pas
/// porte a part : l'ecran n'a qu'un drapeau.
/// LE MOTEUR DE RIG v2 (mots, phonetique, dirigeant, activite, tous les etablissements), pour « Réquisitions » : RechercheEntreprisesRequi.cs choisit les
/// fiches, elles se relisent ici. Sans lui (« Commandes web », automate) : la requete ci-dessous. ORDRE : designation, puis numero de gestion.
/// </summary>
public static class LectureEntreprisesRequi
{
    /// <summary>La limite de dossiers de OPE_REQUI_RECHERCHE (50 a 500).</summary>
    public const int LimiteMin = 50, LimiteMax = 500;

    internal const string Nom = "COALESCE(NULLIF(LTRIM(RTRIM(e.Denomination)), ''), LTRIM(RTRIM(CONCAT(e.Patronyme, ' ', e.Prenom))))";

    /// <summary>Un NON-INSCRIT sous les noms de colonnes d'un dossier RCS : son numero, l'entreprise de son repertoire (NINSC_ID_RPRTR), son
    /// SIREN celui de l'entreprise, sinon le sien (CibleRattachementRepository.cs:329-332 de NéoRIG lit celui de l'entreprise).</summary>
    internal const string FicheNonInscrit = """
        (SELECT n.NINSC_ID_NINSC AS Id, COALESCE(NULLIF(LTRIM(RTRIM(r.SirenDeclare)), ''), n.NINSC_NUM_SIREN) AS Siren, n.NINSC_NUM_NON_INSCRIT AS NumeroGestion,
                n.NINSC_DATE_RADIATION AS DateRadiation, n.NINSC_ID_RPRTR AS IdIdentite, COALESCE(n.NINSC_ID_ADRBS, r.IdAdresse) AS IdAdresse
         FROM v2.NON_INSCRIT AS n JOIN rcs.Identite AS r ON r.Id = n.NINSC_ID_RPRTR)
        """;

    private static readonly string Requete = Lire("rcs.Dossier", "e.IdAdresse"), RequeteNonInscrits = Lire(FicheNonInscrit, "s.IdAdresse");

    /// <summary>La base porte-t-elle des non-inscrits ? (Une base de banc peut ne pas avoir leur table.)</summary>
    internal static async Task<bool> AvecNonInscritsAsync(SqlConnection baseGreffe, CancellationToken ct)
        => await LectureV2.ValeurAsync(baseGreffe, "SELECT CASE WHEN OBJECT_ID('v2.NON_INSCRIT') IS NULL THEN 0 ELSE 1 END", ct) is 1;

    /// <summary>La lecture des <paramref name="fiches"/> (les dossiers RCS, ou <see cref="FicheNonInscrit"/>), a leur <paramref name="adresse"/>.</summary>
    private static string Lire(string fiches, string adresse) => $"""
        SELECT TOP (@limite) s.Id, s.Siren, s.NumeroGestion, {Nom} AS Designation, e.FormeJuridique,
               CASE WHEN NULLIF(LTRIM(RTRIM(e.Denomination)), '') IS NULL THEN 'PP' ELSE 'PM' END AS Personne,
               LTRIM(RTRIM(CONCAT(a.NumeroVoie, ' ', a.TypeVoie, ' ', a.NomVoie))) AS Adresse, a.CodePostal, a.Localite,
               CASE WHEN s.DateRadiation IS NULL THEN 0 ELSE 1 END AS Radie, COUNT(*) OVER () AS Total, a.Id AS IdAdresse,
               (SELECT COUNT(*) FROM rec.Inscription AS i
                JOIN v2.DEBITEUR_END AS b ON b.DBEND_ID_INSCR = i.Id
                LEFT JOIN v2.RADIATION_TOTALE AS r ON r.RDTTL_ID_INSCR = i.Id
                WHERE {PersonnesRcs.MemePersonne("b.DBEND_ID_RPRTR", "s.IdIdentite")} AND (a.Id IS NULL OR b.DBEND_ID_ADRBS = a.Id)
                  AND (i.DatePeremption >= f.Jour OR i.DatePeremption IS NULL) AND i.DateDiffusion <= f.Jour
                  AND (r.RDTTL_ID_RDTTL IS NULL OR r.RDTTL_DATE_RADIATION > f.Jour)) AS NbInscriptions,
               CASE WHEN (SELECT COUNT(*) FROM v2.PROCEDURE_COLLECTIVE AS p WHERE {PersonnesRcs.MemePersonne("p.PRCLL_ID_RPRTR", "s.IdIdentite")}) >= 2 THEN 1
                    WHEN EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS p
                                 LEFT JOIN v2.CODE_CLOTURE AS cl ON cl.R_CODECLOTUR_VALEUR = p.PRCLL_CODE_CLOTURE
                                 WHERE {PersonnesRcs.MemePersonne("p.PRCLL_ID_RPRTR", "s.IdIdentite")}
                                   AND NOT (ISNULL(p.PRCLL_NON_DIFFUSABLE, 0) = 1 AND p.PRCLL_ID_NINSC IS NULL)
                                   AND ISNULL(cl.R_CODECLOTUR_ARRET_DIFF_INFO, 0) = 0 AND ISNULL(p.PRCLL_ETAT_PC, '') <> 'N') THEN 1
                    ELSE 0 END AS ProcedureCollective
        FROM {fiches} AS s
        JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        LEFT JOIN OPENJSON(@ids) WITH (Id int, Adresse int, Rang int) AS ch ON ch.Id = s.Id
        LEFT JOIN rcs.Adresse AS a ON a.Id = COALESCE(ch.Adresse, {adresse})
        CROSS JOIN (SELECT COALESCE((SELECT TOP (1) COALESCE(db.DateFraicheur, da.DateFraicheur, dd.DateFraicheur)
                                     FROM rec.TypeDemande AS t
                                     LEFT JOIN rec.TypeDemande AS td ON td.Id = t.IdDomaine
                                     LEFT JOIN rec.TypeDemande AS ta ON ta.Id = t.IdActivite
                                     LEFT JOIN ref.DateTravail AS db ON db.Code = t.CodeDateTravail
                                     LEFT JOIN ref.DateTravail AS da ON da.Code = ta.CodeDateTravail
                                     LEFT JOIN ref.DateTravail AS dd ON dd.Code = td.CodeDateTravail
                                     WHERE t.Reference = 'ENDETT'), GETDATE()) AS Jour) AS f
        WHERE (@raison = '' OR {Nom} LIKE '%' + @raison + '%')
          AND (@siren = '' OR s.Siren = @siren)
          AND (@numVoie = '' OR a.NumeroVoie = @numVoie)
          AND (@adresse = '' OR a.NomVoie LIKE '%' + @adresse + '%')
          AND (@codePostal = '' OR a.CodePostal LIKE @codePostal + '%')
          AND (@ville = '' OR a.Localite LIKE '%' + @ville + '%')
          AND (@radies = 1 OR s.DateRadiation IS NULL)
          AND (@ids IS NULL OR ch.Id IS NOT NULL)
        ORDER BY {Nom}, s.NumeroGestion, ch.Rang
        """;

    /// <summary>Les dossiers de <paramref name="r"/> ; aucun critere cherchable : aucune ligne.</summary>
    public static async Task<EntreprisesLues> LireAsync(SqlConnection baseGreffe, RechercheEntreprises r, CancellationToken ct)
    {
        string T(string? s) => (s ?? "").Trim();
        if (r.Moteur) return await ParLeMoteurAsync(baseGreffe, r, ct);
        var siren = T(r.Siren).Replace(" ", "");
        if (T(r.RaisonSociale).Length == 0 && siren.Length == 0 && T(r.NumVoie).Length == 0 && T(r.Adresse).Length == 0
            && T(r.CodePostal).Length == 0 && T(r.Ville).Length == 0)
            return new EntreprisesLues([], 0);
        var dossiers = await LireAsync(baseGreffe, r, null, false, ct);
        if (!r.NonInscrits || !await AvecNonInscritsAsync(baseGreffe, ct)) return dossiers;
        // Le moteur de RIG v2 rend les non-inscrits avec les dossiers (RechercheDossier) : 450 des 9 000 commandes REQUI depuis 2025 en visent un.
        var nonInscrits = await LireAsync(baseGreffe, r, null, true, ct);
        return new EntreprisesLues([.. dossiers.Lignes.Concat(nonInscrits.Lignes).Take(Math.Clamp(r.Limite, LimiteMin, LimiteMax))], dossiers.Total + nonInscrits.Total);
    }

    /// <summary>Les fiches du moteur de RIG v2, relues dans son ordre ; avec « Tous les etablissements », leurs autres adresses juste dessous.</summary>
    private static async Task<EntreprisesLues> ParLeMoteurAsync(SqlConnection baseGreffe, RechercheEntreprises r, CancellationToken ct)
    {
        if (new[] { r.RaisonSociale, r.Siren, r.NumVoie, r.Adresse, r.CodePostal, r.Ville, r.Dirigeant, r.Activite }.All(string.IsNullOrWhiteSpace)) return new([], 0);
        var trouvees = await RechercheEntreprisesRequi.ChercherAsync(baseGreffe, r, Math.Clamp(r.Limite, LimiteMin, LimiteMax), ct);
        var lignes = await LireParIdsAsync(baseGreffe, trouvees.Fiches, ct);
        if (r.TousEtablissements && lignes.Length > 0)
        {
            var autres = await RechercheEntreprisesRequi.AutresAdressesAsync(baseGreffe, trouvees.Fiches, r.InclureRadies, ct);
            var lues = new List<EntrepriseLue>();
            foreach (var sorte in autres.GroupBy(a => a.NonInscrit))
                lues.AddRange(await LireAdressesAsync(baseGreffe, sorte.Key, [.. sorte.Select((a, rang) => (a.Id, (int?)a.Adresse, rang))], ct));
            var types = autres.ToLookup(a => (a.NonInscrit, a.Id, (int?)a.Adresse), a => a.Type);
            var parFiche = lues.ToLookup(l => (l.NonInscrit, l.Id));
            lignes = [.. lignes.SelectMany(l => parFiche[(l.NonInscrit, l.Id)].Select(a => a with { TypeAdresse = types[(a.NonInscrit, a.Id, a.IdAdresse)].FirstOrDefault() ?? "" }).Prepend(l))];
        }
        return new(lignes, trouvees.Total, trouvees.RadiesEcartes, trouvees.Suite);
    }

    /// <summary>Des fiches a une adresse choisie (nulle : la leur), dans leur rang.</summary>
    private static async Task<EntrepriseLue[]> LireAdressesAsync(SqlConnection baseGreffe, bool nonInscrits, IReadOnlyList<(int Id, int? Adresse, int Rang)> choix, CancellationToken ct)
    {
        var lues = new List<EntrepriseLue>();
        foreach (var lot in choix.Chunk(LimiteMax))
            lues.AddRange((await LireAsync(baseGreffe, new RechercheEntreprises("", "", "", "", "", "", InclureRadies: true, LimiteMax), lot, nonInscrits, ct)).Lignes);
        return [.. lues];
    }

    /// <summary>Les dossiers RCS et les non-inscrits d'identifiants <paramref name="ids"/>, dans leur ordre, lus comme ceux de la recherche
    /// (PropositionsCommandesWeb.cs les a choisis) : memes inscriptions, meme regle de procedure collective.</summary>
    internal static async Task<EntrepriseLue[]> LireParIdsAsync(SqlConnection baseGreffe, IReadOnlyList<(bool NonInscrit, int Id)> ids, CancellationToken ct)
    {
        var lus = new List<EntrepriseLue>();
        foreach (var sorte in ids.GroupBy(i => i.NonInscrit, i => i.Id))
            lus.AddRange(await LireAdressesAsync(baseGreffe, sorte.Key, [.. sorte.Select((id, rang) => (id, (int?)null, rang))], ct));
        var parFiche = lus.ToLookup(l => (l.NonInscrit, l.Id));
        return [.. ids.Select(i => parFiche[i].FirstOrDefault()).OfType<EntrepriseLue>()];
    }

    private static async Task<EntreprisesLues> LireAsync(SqlConnection baseGreffe, RechercheEntreprises r, IReadOnlyList<(int Id, int? Adresse, int Rang)>? ids, bool nonInscrits,
                                                         CancellationToken ct)
    {
        string T(string? s) => (s ?? "").Trim();
        var siren = T(r.Siren).Replace(" ", "");
        var lignes = new List<EntrepriseLue>();
        var total = 0;
        await using var lu = await LectureV2.LireAsync(baseGreffe, nonInscrits ? RequeteNonInscrits : Requete, ct,
            new SqlParameter("@limite", SqlDbType.Int) { Value = Math.Clamp(r.Limite, LimiteMin, LimiteMax) },
            new SqlParameter("@raison", SqlDbType.VarChar, 512) { Value = T(r.RaisonSociale) },
            new SqlParameter("@siren", SqlDbType.VarChar, 14) { Value = siren },
            new SqlParameter("@numVoie", SqlDbType.VarChar, 15) { Value = T(r.NumVoie) },
            new SqlParameter("@adresse", SqlDbType.VarChar, 70) { Value = T(r.Adresse) },
            new SqlParameter("@codePostal", SqlDbType.VarChar, 10) { Value = T(r.CodePostal) },
            new SqlParameter("@ville", SqlDbType.VarChar, 70) { Value = T(r.Ville) },
            new SqlParameter("@radies", SqlDbType.Bit) { Value = r.InclureRadies },
            new SqlParameter("@ids", SqlDbType.NVarChar, -1) { Value = ids is null ? DBNull.Value : JsonSerializer.Serialize(ids.Select(i => new { i.Id, i.Adresse, i.Rang })) });
        while (await lu.ReadAsync(ct))
        {
            total = Convert.ToInt32(lu["Total"], CultureInfo.InvariantCulture);
            lignes.Add(new EntrepriseLue(Convert.ToInt32(lu["Id"], CultureInfo.InvariantCulture), Chaine(lu, "Siren"), Chaine(lu, "NumeroGestion"),
                Chaine(lu, "Designation"), Chaine(lu, "Personne"), Chaine(lu, "FormeJuridique"), Chaine(lu, "Adresse"), Chaine(lu, "CodePostal"), Chaine(lu, "Localite"),
                Convert.ToInt32(lu["Radie"], CultureInfo.InvariantCulture) == 1, Convert.ToInt32(lu["NbInscriptions"], CultureInfo.InvariantCulture),
                Convert.ToInt32(lu["ProcedureCollective"], CultureInfo.InvariantCulture) == 1, nonInscrits, lu["IdAdresse"] is int adresse ? adresse : null));
        }
        return new EntreprisesLues([.. lignes], total);
    }
}
