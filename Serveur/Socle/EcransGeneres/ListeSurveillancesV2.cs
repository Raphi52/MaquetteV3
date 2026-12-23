using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA LISTE A COCHER DES SURVEILLANCES, COMME RIG v2 : les dossiers que la recherche propose (RechercheSurveillancesV2), et pour chacun s'il est coche d'office, decoche mais
/// cochable, ou bloque. Lot 10 du plan-9ec7f16d, 23/12/2026. Les ecrans « Relances des surveillances » (PROC_RSURV) et « Injonctions des surveillances » (PROC_ISURV) la
/// montrent ; leurs gestes et la console la relisent dans leur transaction : ce qui se relance est ce qui se montre.
///
/// SOURCE (RIG v2 au 17/12/2026) : TreeViewDossiersRCS.LoadDossierRCS (Rig_Etape_Surveillance\Controls\TreeViewDossiersRCS\TreeViewDossiersRCS.cs) :
///   - BLOQUE (« Blocage ») : une personne morale sans dirigeant, sans dirigeant representant legal, ou dont un representant legal n'a pas d'adresse ; un dossier sans
///     adresse d'etablissement referent ; un dossier radie ; et, groupe Greffe, une procedure collective ni solutionnee ni cloturee ;
///   - DECOCHE, cochable (« Avertissement ») : un etablissement secondaire (type 2) ; une cessation ; une dissolution ; SDCA, un autre exercice depose clos le meme mois que
///     l'exercice relance ; l'avertissement de la recherche (Infogreffe) ; une procedure collective non cloturee (colonne « Pc en cours ») ; et, groupe Greffe, une demande en
///     cours sur le dossier, une mise a jour du dossier posterieure a sa derniere relance ;
///   - l'effet de la radiation, de la cessation et de la dissolution se regle par nature (MotifDateRadiation, MotifDateCessation, MotifDateDissolution :
///     BLOCAGE, AVERTISSEMENT, AUCUN) ; aucun de ces reglages n'est pose dans RIG_DEV, les defauts ci-dessus valent.
/// NON REPRIS (nomme) : l'avertissement « dernier depot des comptes posterieur a la relance » du groupe Greffe (GetAvertissementsRadiation, DossierRCS.cs:3543), et le
/// rechargement des dossiers exclus a cote des autres (« Inclure »).
/// </summary>
internal static class ListeSurveillancesV2
{
    internal const string Greffe = "Greffe", JugeCommis = "JugeCommis";

    /// <summary>Une surveillance de la console (LecteurConsoleSurveillances.SurveillancesSql).</summary>
    internal sealed record Surveillance(string Nature, string Libelle, string CodeGroupe, string Groupe, string Gestion, bool SansRelance, bool SansRadiation, int NbMax);

    /// <summary>Un dossier de la liste ; <see cref="Blocage"/> : non cochable ; <see cref="Avertissement"/> : decoche d'office, cochable.</summary>
    internal sealed record Ligne(Surveillance Surveillance, int Relance, RechercheSurveillancesV2.Trouve Trouve, string Nom, string? Siren, string Blocage, string Avertissement)
    {
        public bool CocheeDOffice => Blocage.Length == 0 && Avertissement.Length == 0;
        public string Id => $"{Surveillance.Nature}:{Trouve.IdDossier.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>Les lignes d'une surveillance, le nombre de dossiers de la recherche, ou la raison d'une recherche impossible.</summary>
    internal sealed record Liste(IReadOnlyList<Ligne> Lignes, int Total, string? Refus, RechercheSurveillancesV2.Nature Nature, int Relance);

    internal static async Task<List<Surveillance>> SurveillancesAsync(RechercheSurveillancesV2.Lecture lire, CancellationToken ct)
    {
        var surveillances = new List<Surveillance>();
        await using var r = await lire($"SELECT * FROM ({LecteurConsoleSurveillances.SurveillancesSql}) AS l ORDER BY l.Ordre, l.CodeGroupe, l.Nature", ct);
        while (await r.ReadAsync(ct))
            surveillances.Add(new Surveillance(FormeLigne.Texte(r, "Nature"), FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "CodeGroupe"), FormeLigne.Texte(r, "Groupe"),
                FormeLigne.Texte(r, "Gestion"), Convert.ToInt32(r["SansRelance"], CultureInfo.InvariantCulture) == 1, Convert.ToInt32(r["SansRadiation"], CultureInfo.InvariantCulture) == 1,
                r["NbMax"] is int max && max > 0 ? max : EcrivainConsoleSurveillances.NbMaxParDefaut));
        return surveillances;
    }

    /// <summary>La liste de la surveillance <paramref name="s"/> pour <paramref name="processus"/>, au plus <paramref name="nbMax"/> dossiers, par numero de gestion.
    /// <paramref name="seulement"/> : les dossiers coches d'un geste ; leurs motifs seuls se relisent, la recherche reste entiere.</summary>
    internal static async Task<Liste> LireAsync(SqlConnection cn, SqlTransaction? tx, DateTime maintenant, Surveillance s, string processus, int nbMax, CancellationToken ct, DateTime? depuis = null,
        IReadOnlySet<int>? seulement = null)
    {
        RechercheSurveillancesV2.Lecture lire = (sql, jeton, p) => Greffes.LectureV2.LireAsync(cn, tx, sql, jeton, p);
        var nature = await RechercheSurveillancesV2.NatureAsync(lire, s.Nature, ct);
        var relance = RechercheSurveillancesV2.CriteresParDefaut(nature, processus, maintenant.Date, nbMax).NumRelance;
        var resultat = await RechercheSurveillancesV2.RechercherAsync(lire, maintenant, nature, processus, nbMax, ct, depuis);
        var lignes = new List<Ligne>();
        foreach (var lot in resultat.Dossiers.Where(d => seulement?.Contains(d.IdDossier) != false).Chunk(500)) lignes.AddRange(await MotifsAsync(cn, tx, lire, s, nature, relance, lot, ct));
        return new Liste(lignes, resultat.Compte, resultat.Refus, nature, relance);
    }

    private static string Ajouter(string motifs, string motif) => motifs.Length == 0 ? motif : $"{motifs}. {motif}";

    private static async Task<List<Ligne>> MotifsAsync(SqlConnection cn, SqlTransaction? tx, RechercheSurveillancesV2.Lecture lire, Surveillance s, RechercheSurveillancesV2.Nature nature,
        int relance, IReadOnlyList<RechercheSurveillancesV2.Trouve> trouves, CancellationToken ct)
    {
        var greffe = s.CodeGroupe == Greffe;
        var ids = string.Join(",", trouves.Select(t => t.IdDossier));
        // Le reglage d'une date (GetMotifDate, NatureDiligence.parametre.cs:560-600) : le code de la nature, sinon le defaut de RIG v2.
        string Effet(string code, string defaut) => nature.Parametres.FirstOrDefault(p => p.Code == code)?.Valeur.Trim().ToUpperInvariant() is { } v && v is ("BLOCAGE" or "AVERTISSEMENT" or "AUCUN") ? v : defaut;
        string radiation = Effet("MotifDateRadiation", "BLOCAGE"), cessation = Effet("MotifDateCessation", "AVERTISSEMENT"), dissolution = Effet("MotifDateDissolution", "AVERTISSEMENT");

        var memeMois = new Dictionary<int, string>();
        var exercices = trouves.SelectMany(t => t.Exercices).ToList();
        if (s.Nature == "SDCA" && exercices.Count > 0)
            await using (var r = await lire($"""
                SELECT e.IdDossier, MIN(d.DateCloture) AS Depose, e.DateCloture FROM rcs.Exercice AS e
                JOIN rcs.Exercice AS d ON d.IdDossier = e.IdDossier AND d.Id <> e.Id AND d.EstDepose = 1 AND YEAR(d.DateCloture) = YEAR(e.DateCloture) AND MONTH(d.DateCloture) = MONTH(e.DateCloture)
                WHERE e.Id IN ({string.Join(",", exercices)}) GROUP BY e.IdDossier, e.Id, e.DateCloture ORDER BY e.IdDossier, e.DateCloture
                """, ct))
                while (await r.ReadAsync(ct))
                    memeMois[r.GetInt32(0)] = Ajouter(memeMois.GetValueOrDefault(r.GetInt32(0), ""),
                        $"Exercice déposé clos le {FormeLigne.Date(r.GetDateTime(1))}, même mois que l'exercice relancé du {FormeLigne.Date(r.GetDateTime(2))}");

        var lus = new Dictionary<int, (string Nom, string? Siren, bool Pm, bool SiegeSur, string Blocage, string Avertissement)>();
        await using (var r = await lire($"""
            SELECT s.Id, s.Siren, s.TypeRcs, s.DateRadiation, s.DateCessation, pm.INSPM_DATE_DISSOLUTION AS DateDissolution, e.Denomination, e.Civilite, e.Patronyme, e.NomUsage, e.Prenom,
                   CASE WHEN pm.INSPM_ID_DSRCS IS NULL THEN 0 ELSE 1 END AS Pm, dg.Vivants, dg.Legaux, dg.SansAdresse, pc.Numero AS PcEnCours,
                   CASE WHEN ISNULL(fj.SiegeEtranger, '0') = '1' THEN 0 ELSE siege.France END AS SiegeSur,
                   {(greffe ? "pn.Nue" : "0")} AS PcNue, {(greffe ? "dm.Demande" : "NULL")} AS Demande,
                   {(greffe ? "CASE WHEN dr.Le IS NOT NULL AND CONVERT(date, s.ModifieLe) > dr.Le THEN 1 ELSE 0 END" : "0")} AS MajApresRelance
            FROM rcs.Dossier AS s
            LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            OUTER APPLY (SELECT TOP (1) * FROM v2.INSCRIT_PM AS x WHERE x.INSPM_ID_DSRCS = s.Id ORDER BY x.INSPM_ID_INSPM) AS pm
            LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = pm.INSPM_FORME_JURIDIQUE_UTI
            OUTER APPLY (SELECT COUNT(*) AS Vivants, ISNULL(SUM(CASE WHEN f.R_FONCTIONDI_REP_LEGAL = 1 THEN 1 ELSE 0 END), 0) AS Legaux,
                                ISNULL(SUM(CASE WHEN f.R_FONCTIONDI_REP_LEGAL = 1 AND d.DRGNT_ID_ADRBS IS NULL THEN 1 ELSE 0 END), 0) AS SansAdresse
                         FROM v2.DIRIGEANT AS d LEFT JOIN v2.FONCTION_DIRIGEANT AS f ON f.R_FONCTIONDI_VALEUR = d.DRGNT_FONCTION_DIRIGEANT
                         WHERE d.DRGNT_ID_DSRCS = s.Id AND d.DRGNT_SUPPRIME = 0) AS dg
            OUTER APPLY (SELECT TOP (1) 1 AS France FROM v2.ETABLISSEMENT AS t JOIN rcs.Adresse AS a ON a.Id = t.ETBLS_ID_ADRBS AND a.Pays = 'FRA'
                         WHERE t.ETBLS_ID_DSRCS = s.Id AND t.ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM') AND t.ETBLS_SUPPRIME = 0) AS siege
            OUTER APPLY (SELECT TOP (1) ISNULL(p.PRCLL_NUM_PC, 'non ouverte') AS Numero FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_DSRCS = s.Id AND p.PRCLL_DATE_CLOTURE IS NULL ORDER BY p.PRCLL_ID_PRCLL) AS pc
            {(greffe ? """
            OUTER APPLY (SELECT COUNT(*) AS Nue FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_DSRCS = s.Id AND p.PRCLL_CODE_SOLUTION IS NULL AND p.PRCLL_CODE_CLOTURE IS NULL) AS pn
            OUTER APPLY (SELECT TOP (1) CONCAT('Demande N° ', q.DMND_NUM_DEMANDE, ' (', q.DMND_CODE_PROSS, ') ', CASE WHEN q.DMND_EN_COURS = 1 THEN 'en cours' ELSE
                                CASE q.DMND_ETAT_DEMANDE WHEN 'N' THEN 'en état réclamée' WHEN 'I' THEN 'en état interrompue' WHEN 'W' THEN 'en attente' ELSE 'en état Qualifiée' END END, ' sur le dossier') AS Demande
                         FROM v2.DEMANDE AS q WHERE q.DMND_ID_DSRCS = s.Id AND (q.DMND_ETAT_DEMANDE IN ('N', 'I', 'W', 'Q') OR q.DMND_EN_COURS = 1) ORDER BY q.DMND_ID_DMND) AS dm
            OUTER APPLY (SELECT MAX(CONVERT(date, l.DateRelance)) AS Le FROM rcs.Action AS a JOIN rcs.Diligence AS g ON g.IdActionRcs = a.Id AND g.NatureDiligence = @nature AND g.EtatDiligence = '1'
                         JOIN rcs.Relance AS l ON l.IdDiligence = g.Id WHERE a.IdDossier = s.Id) AS dr
            """ : "")}
            WHERE s.Id IN ({ids})
            """, ct, greffe ? [new SqlParameter("@nature", s.Nature)] : []))
            while (await r.ReadAsync(ct))
            {
                int Nombre(string colonne) => r[colonne] is DBNull ? 0 : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
                string blocage = "", avertissement = FormeLigne.Texte(r, "Demande");
                var pm = Nombre("Pm") == 1;
                if (FormeLigne.Texte(r, "TypeRcs").EndsWith('2')) avertissement = Ajouter(avertissement, "Établissement secondaire");
                if (pm && Nombre("Vivants") == 0) blocage = "! absence dirigeants !";
                else if (pm && Nombre("Legaux") == 0) blocage = "! absence dirigeants représentants légaux !";
                else if (pm && Nombre("SansAdresse") > 0) blocage = "Pb de récupération d'adresse dirigeant";
                foreach (var (colonne, libelle, effet) in new[] { ("DateRadiation", "Radié le", radiation), ("DateCessation", "Cessation le", cessation), ("DateDissolution", "Dissolution le", dissolution) })
                    if (FormeLigne.DateDe(r, colonne) is { } d)
                    {
                        if (effet == "BLOCAGE") blocage = Ajouter(blocage, $"{libelle} {FormeLigne.Date(d)}");
                        else if (effet == "AVERTISSEMENT") avertissement = Ajouter(avertissement, $"{libelle} {FormeLigne.Date(d)}");
                    }
                if (Nombre("MajApresRelance") == 1) avertissement = Ajouter(avertissement, "Le dossier a été mis à jour après la dernière relance");
                if (Nombre("PcNue") > 0) blocage = Ajouter(blocage, "PROCEDURE EN COURS SUR LE DOSSIER");
                if (FormeLigne.Texte(r, "PcEnCours") is { Length: > 0 } enCours) avertissement = Ajouter(avertissement, $"Procédure collective en cours : {enCours}");
                var nom = FormeLigne.Texte(r, "Patronyme") is { Length: > 0 } patronyme
                    ? $"{(FormeLigne.Texte(r, "NomUsage") is { Length: > 0 } usage ? usage : patronyme)} {FormeLigne.Texte(r, "Prenom")}".Trim() : FormeLigne.Texte(r, "Denomination");
                lus[r.GetInt32(0)] = (nom, FormeLigne.Texte(r, "Siren") is { Length: > 0 } siren ? siren : null, pm, FormeLigne.Texte(r, "TypeRcs").EndsWith('1') && pm && Nombre("SiegeSur") == 1, blocage, avertissement);
            }

        var lignes = new List<Ligne>();
        foreach (var t in trouves)
        {
            if (!lus.TryGetValue(t.IdDossier, out var l)) continue;
            var blocage = l.Blocage;
            // L'adresse de l'etablissement referent : le siege en France d'une personne morale suffit ; les autres (personne physique, siege etranger, sans siege) un a un.
            if (!l.SiegeSur && (await DestinataireDossierV2.ReferentAsync(cn, tx, t.IdDossier, ct))?.IdAdresse is null)
                blocage = Ajouter(blocage, "Pb de récupération adresse établissement référent");
            var avertissement = l.Avertissement;
            if (memeMois.TryGetValue(t.IdDossier, out var depose)) avertissement = Ajouter(avertissement, depose);
            if (t.Avertissement.Length > 0) avertissement = Ajouter(avertissement, t.Avertissement);
            lignes.Add(new Ligne(s, relance, t, l.Nom, l.Siren, blocage, avertissement));
        }
        return lignes;
    }
}
