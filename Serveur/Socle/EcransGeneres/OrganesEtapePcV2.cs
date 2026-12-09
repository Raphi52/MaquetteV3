using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La section « Organes » de la fiche PROC_MPC (lot 30 du plan-0b5d53ce, 07/12/2026) : les organes d'une PC ou d'une prévention (juges,
/// mandataires, administrateur), lus dans ETRE_JUGE_COMM (ETJCM_ID_PRCLL / ETJCM_ID_PREVE) et GERER_PC (GRRPC_ID_PRCLL / GRRPC_ID_PREVE), et
/// modifiés comme la grille d'organes de RIG v2 : un ajout (« FONCTION ABREGE [MISSION] ») et une fin de mission (« FONCTION ABREGE »).
///
/// SOURCE (ancien RIG) : PROC_MPC.cs:322-386 (la PC : EtapePcOrganes, MetierBase = la PC ; :387-450 : la prévention, EtapePcOrganes = la
/// prévention) ; ETP_ORGANES_PC/OPE_ORGANES_PC.cs (les juges JC, JCT, JCS et JCP, les mandataires LIQ, RDC, LQJ, MDJ, MJ, COP, ADJ, CEP, MAH,
/// CON, l'intervenant), chacun avec son ajout et sa fin de mission. La grille elle-même (ajout, fin de mission, validation des fonctions,
/// des abrégés et des missions) est DepotsPcV2.OrganesAsync et EcrireOrganesAsync, déjà au point pour un dépôt d'évènement : la fiche la
/// reprend telle quelle (même message, même trace).
///
/// LA DATE DE LA MISSION : RIG v2 saisit une date de début (GRRPC_DATE_DEBUT / ETJCM_DATE_DEBUT, à l'ajout) ou de fin (GRRPC_DATE_FIN /
/// ETJCM_DATE_FIN, à la fin de mission) ; la fiche n'a qu'un champ, qui vaut pour les deux saisies du geste.
/// </summary>
internal static class OrganesEtapePcV2
{
    /// <summary>La section de la fiche, son tableau (une ligne par organe) et ses saisies : l'ajout, la fin de mission et leur date (lot 30), puis la
    /// modification et la suppression d'un organe déjà saisi (lot 30 du 07/12/2026).</summary>
    internal const string Section = "Organes", ChampOrganes = "Organes de la procédure", ChampAjouter = "Ajouter un organe",
                          ChampTerminer = "Terminer la mission", ChampDate = "Date de la mission";

    /// <summary>La modification d'un organe déjà saisi : son n° dans le tableau (le rang de <see cref="LireAsync"/>), la personne qui le remplace (son
    /// abrégé), la mission d'un administrateur, ou sa suppression. RIG v2 : OPE_MANDATAIRE_PC.cs:308 (la personne), :390-392 (la suppression) ;
    /// OPE_JUGE.cs:583-612 (le juge : la personne, la suppression).</summary>
    internal const string ChampNumeroOrgane = "N° de l'organe à modifier ou supprimer", ChampNouvelAbrege = "Nouvel abrégé de l'organe",
                          ChampNouvelleMission = "Nouvelle mission de l'administrateur", ChampSupprimerOrgane = "Supprimer l'organe";

    /// <summary>Les dates d'un organe déjà saisi et sa réouverture (lot 30, 07/12/2026) : la date de début (libre ; vide = inchangée), la date de fin (une
    /// mission terminée seulement ; vide = inchangée), la réouverture d'une mission terminée. RIG v2 : OPE_JUGE.cs:308-317 (la date de fin n'est visible et
    /// obligatoire qu'avec la fin de mission, :311-312 ; la case la pilote, :512-514) ; OPE_MANDATAIRE_PC.cs:212-215 (même liaison).</summary>
    internal const string ChampNouvelleDateDebut = "Nouvelle date de début de l'organe", ChampNouvelleDateFin = "Nouvelle date de fin de l'organe",
                          ChampReouvrir = "Réouvrir la mission de l'organe";

    /// <summary>L'effacement de la date de début d'un organe déjà saisi (lot 30, 08/12/2026) : RIG v2 la laisse vider (ultDateDebut lié à
    /// ETJCM_DATE_DEBUT / GRRPC_DATE_DEBUT, sans saisie obligatoire, OPE_JUGE.cs:308 et :315 ; OPE_MANDATAIRE_PC.cs:212-215). Une fiche n'envoie que ce qui
    /// change : la case dit « vider ». La date de fin, elle, est obligatoire avec la fin de mission (OPE_JUGE.cs:311-312) : elle ne s'efface pas.</summary>
    internal const string ChampEffacerDebut = "Effacer la date de début de l'organe";

    /// <summary>Les saisies de la section, comme clés « Section › Libellé » (GesteEcran.Cle) : l'ajout, la fin de mission et leur date, puis la modification.</summary>
    internal static readonly string[] Saisies =
    [
        GesteEcran.Cle(Section, ChampAjouter), GesteEcran.Cle(Section, ChampTerminer), GesteEcran.Cle(Section, ChampDate),
        GesteEcran.Cle(Section, ChampNumeroOrgane), GesteEcran.Cle(Section, ChampNouvelAbrege), GesteEcran.Cle(Section, ChampNouvelleMission),
        GesteEcran.Cle(Section, ChampSupprimerOrgane), GesteEcran.Cle(Section, ChampNouvelleDateDebut), GesteEcran.Cle(Section, ChampNouvelleDateFin),
        GesteEcran.Cle(Section, ChampReouvrir), GesteEcran.Cle(Section, ChampEffacerDebut),
    ];

    /// <summary>Un organe de la PC ou de la prévention : son identifiant (ETJCM_ID_ETJCM ou GRRPC_ID_GRRPC), sa fonction, l'abrégé de la personne,
    /// sa mission (administrateur seulement), sa date de début, sa fin de mission et sa date de fin.</summary>
    internal sealed record Organe(int Id, bool Juge, string Fonction, string Abrege, string? Mission, bool FinMission, DateTime? DateDebut, DateTime? DateFin,
                                  short? Ordre);

    /// <summary>Les organes de la PC ou de la prévention : les juges d'abord, puis les mandataires, chacun dans l'ordre de sa fonction.</summary>
    internal static async Task<IReadOnlyList<Organe>> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var porteur = p.Pc ? "PRCLL" : "PREVE";
        var organes = new List<Organe>();
        var juges = $"""
            SELECT ej.ETJCM_ID_ETJCM AS Id, ej.ETJCM_FONCTION_PC AS Fonction, j.JUG_ABREGE AS Abrege, ej.ETJCM_FIN_MISSION AS FinMission, ej.ETJCM_DATE_DEBUT AS DateDebut,
                   ej.ETJCM_DATE_FIN AS DateFin, ej.ETJCM_NUM_ORDRE AS Ordre
            FROM v2.ETRE_JUGE_COMM AS ej JOIN v2.JUGE AS j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
            WHERE ej.ETJCM_ID_{porteur} = @id ORDER BY ej.ETJCM_FONCTION_PC, ej.ETJCM_NUM_ORDRE, ej.ETJCM_ID_ETJCM
            """;
        var mandataires = $"""
            SELECT g.GRRPC_ID_GRRPC AS Id, g.GRRPC_FONCTION_PC AS Fonction, m.MNDPC_ABREGE AS Abrege, g.GRRPC_CODE_MISSION AS Mission,
                   g.GRRPC_FIN_MISSION AS FinMission, g.GRRPC_DATE_DEBUT AS DateDebut, g.GRRPC_DATE_FIN AS DateFin, g.GRRPC_NUM_ORDRE AS Ordre
            FROM v2.GERER_PC AS g JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
            WHERE g.GRRPC_ID_{porteur} = @id ORDER BY g.GRRPC_FONCTION_PC, g.GRRPC_NUM_ORDRE, g.GRRPC_ID_GRRPC
            """;
        foreach (var (sql, juge) in new[] { (juges, true), (mandataires, false) })
        {
            LectureV2.ExigerLecture(sql);
            await using var cmd = new SqlCommand(sql, cn, tx);
            cmd.Parameters.AddWithValue("@id", p.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                organes.Add(new(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), juge, FormeLigne.Texte(r, "Fonction"), FormeLigne.Texte(r, "Abrege"),
                    juge ? null : FormeLigne.Texte(r, "Mission") is { Length: > 0 } m ? m : null, r["FinMission"] is true,
                    FormeLigne.DateDe(r, "DateDebut"), FormeLigne.DateDe(r, "DateFin"), r["Ordre"] is short o ? o : null));
        }
        return organes;
    }

    /// <summary>Les lignes du tableau de la fiche : n°, fonction, abrégé, mission, date de début, fin de mission (« oui »), date de fin.</summary>
    internal static string[][] Lignes(IReadOnlyList<Organe> organes)
        => [.. organes.Select((o, k) => new[]
        {
            (k + 1).ToString(CultureInfo.InvariantCulture), o.Fonction, o.Abrege, o.Mission ?? "", FormeLigne.Date(o.DateDebut), FormeLigne.Case(o.FinMission), FormeLigne.Date(o.DateFin),
        })];

    /// <summary>La modification prévue d'un organe : la ligne (Cible), son n° dans le tableau (Rang), sa suppression, ou ce qui change : la personne qui le
    /// remplace (NouvelId, NouvelAbrege), la mission (NouvelleMission ; null : inchangée), sa date de début et sa date de fin (NouvelleDateDebut,
    /// NouvelleDateFin ; null : inchangées) et sa réouverture (Reouvrir : la fin de mission est décochée, la date de fin reste liée, comme RIG v2).</summary>
    internal sealed record ModificationOrgane(Organe Cible, int Rang, bool Supprimer, int? NouvelId, string? NouvelAbrege, string? NouvelleMission,
                                              DateTime? NouvelleDateDebut, DateTime? NouvelleDateFin, bool Reouvrir, bool EffacerDebut = false);

    /// <summary>Un refus qui met en rouge le champ « Organes › Libellé » et son message.</summary>
    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, libelle, message)]);

    /// <summary>
    /// La modification ou la suppression saisie, contrôlée AVANT toute écriture (un refus n'écrit rien ; le champ fautif passe en rouge). Null (sans refus) si
    /// rien ne change. Le n° est le rang de l'organe dans le tableau de la fiche. Une personne se cherche comme la grille de RIG v2 (DepotsPcV2 : un juge
    /// actif avec la qualité de sa fonction, un mandataire actif au répertoire) ; une mission ne se saisit que pour un administrateur (ADJ).
    /// </summary>
    internal static async Task<(ModificationOrgane? Prevue, IssueGeste? Refus)> PreparerModificationAsync(GesteEnCours geste, ProcedureLue p,
        IReadOnlyList<Organe> organes, CancellationToken ct)
    {
        var numero = (geste.Valeur(Section, ChampNumeroOrgane) ?? "").Trim();
        var abregeSaisi = (geste.Valeur(Section, ChampNouvelAbrege) ?? "").Trim();
        var missionSaisie = (geste.Valeur(Section, ChampNouvelleMission) ?? "").Trim().ToUpperInvariant();
        var supprimer = geste.Valeur(Section, ChampSupprimerOrgane) == FormeLigne.Case(true);
        var debutSaisi = (geste.Valeur(Section, ChampNouvelleDateDebut) ?? "").Trim();
        var finSaisie = (geste.Valeur(Section, ChampNouvelleDateFin) ?? "").Trim();
        var reouvrir = geste.Valeur(Section, ChampReouvrir) == FormeLigne.Case(true);
        var effacerDebut = geste.Valeur(Section, ChampEffacerDebut) == FormeLigne.Case(true);
        var saisi = abregeSaisi.Length + missionSaisie.Length + debutSaisi.Length + finSaisie.Length > 0 || supprimer || reouvrir || effacerDebut;
        if (numero.Length == 0)
            return (null, saisi ? Rouge(ChampNumeroOrgane, $"« {ChampNumeroOrgane} » : indiquez l'organe à modifier ou à supprimer.") : null);
        if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > organes.Count)
            return (null, Rouge(ChampNumeroOrgane, $"« {ChampNumeroOrgane} » : {p.EnMots} n'a pas d'organe n° {numero}."));
        var cible = organes[k - 1];
        if (supprimer)
        {
            if (abregeSaisi.Length + missionSaisie.Length + debutSaisi.Length + finSaisie.Length > 0 || reouvrir || effacerDebut)
                return (null, Rouge(ChampSupprimerOrgane, "« Supprimer l'organe » : supprimez cet organe, ou modifiez-le, pas les deux."));
            return (new(cible, k, true, null, null, null, null, null, false), null);
        }
        if (!saisi)
            return (null, Rouge(ChampNouvelAbrege, $"« {ChampNouvelAbrege} » : saisissez l'abrégé de la personne qui le remplace, la mission, une date, " +
                                                   $"la réouverture, ou cochez « {ChampSupprimerOrgane} »."));

        int? nouvelId = null;
        string? nouvelAbrege = null;
        if (abregeSaisi.Length > 0 && abregeSaisi != cible.Abrege)
        {
            nouvelId = cible.Juge ? await DepotsPcV2.JugeActifAsync(geste, abregeSaisi, cible.Fonction, ct)
                                  : await DepotsPcV2.MandataireActifAsync(geste, abregeSaisi, ct);
            if (nouvelId is null)
                return (null, Rouge(ChampNouvelAbrege, cible.Juge
                    ? $"Aucun juge actif n'a l'abrégé « {abregeSaisi} » avec la qualité de {cible.Fonction} (JUGE)."
                    : $"Aucun mandataire actif n'a l'abrégé « {abregeSaisi} » dans le répertoire du greffe (MANDATAIRE_PC)."));
            nouvelAbrege = abregeSaisi;
        }
        string? nouvelleMission = null;
        if (missionSaisie.Length > 0 && missionSaisie != (cible.Mission ?? ""))
        {
            if (cible.Fonction != "ADJ")
                return (null, Rouge(ChampNouvelleMission, $"Une mission ne se saisit que pour un administrateur judiciaire (ADJ) : {cible.Fonction} n'en a pas."));
            if (!EcrivainNouvellesProcedures.Missions.Contains(missionSaisie))
                return (null, Rouge(ChampNouvelleMission, $"« {missionSaisie} » n'est pas une mission d'administrateur " +
                                                          $"({string.Join(", ", EcrivainNouvellesProcedures.Missions)})."));
            nouvelleMission = missionSaisie;
        }
        // Les dates (lot 30, 07/12/2026) : une date illisible passe en rouge ; une date identique à celle de la ligne ne change rien. La date de fin ne
        // se saisit que pour une mission terminée (RIG v2 : la date n'est visible qu'avec la fin de mission, OPE_JUGE.cs:311-312) et se réécrit alors.
        // La réouverture décoche la fin de mission d'une mission terminée (OPE_JUGE.cs:512-514) ; la date de fin reste liée, comme dans RIG v2.
        DateTime? nouvelleDebut = null, nouvelleFin = null;
        if (effacerDebut && debutSaisi.Length > 0)
            return (null, Rouge(ChampEffacerDebut, $"« {ChampEffacerDebut} » : saisissez une nouvelle date de début, ou effacez-la, pas les deux."));
        // Une date déjà vide ne change rien.
        var effacer = effacerDebut && cible.DateDebut is not null;
        if (debutSaisi.Length > 0)
        {
            if (!DateTime.TryParseExact(debutSaisi, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var debutLue))
                return (null, Rouge(ChampNouvelleDateDebut, $"« {ChampNouvelleDateDebut} » : date illisible ({debutSaisi})."));
            if (cible.DateDebut?.Date != debutLue.Date) nouvelleDebut = debutLue;
        }
        if (finSaisie.Length > 0)
        {
            if (!cible.FinMission)
                return (null, Rouge(ChampNouvelleDateFin, $"« {ChampNouvelleDateFin} » : la mission de cet organe n'est pas terminée. Sa date de fin " +
                                                          "ne se saisit que pour une mission terminée."));
            if (reouvrir)
                return (null, Rouge(ChampNouvelleDateFin, $"« {ChampNouvelleDateFin} » : une mission réouverte n'a pas de date de fin. " +
                                                          "Retirez l'une des deux saisies."));
            if (!DateTime.TryParseExact(finSaisie, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var finLue))
                return (null, Rouge(ChampNouvelleDateFin, $"« {ChampNouvelleDateFin} » : date illisible ({finSaisie})."));
            if (cible.DateFin?.Date != finLue.Date) nouvelleFin = finLue;
        }
        if (reouvrir && !cible.FinMission)
            return (null, Rouge(ChampReouvrir, "« Réouvrir la mission de l'organe » : sa mission n'est pas terminée, il n'y a rien à rouvrir."));
        if (nouvelId is null && nouvelleMission is null && nouvelleDebut is null && nouvelleFin is null && !reouvrir && !effacer) return (null, null);
        return (new(cible, k, false, nouvelId, nouvelAbrege, nouvelleMission, nouvelleDebut, nouvelleFin, reouvrir, effacer), null);
    }

    /// <summary>
    /// Écrit la modification ou la suppression prévue (dans la transaction du geste) et rend ses traces et son message. La personne et la mission
    /// s'écrivent comme la grille de RIG v2 (GERER_PC.GRRPC_ID_MNDPC et GRRPC_CODE_MISSION ; ETRE_JUGE_COMM.ETJCM_ID_JUG). Une suppression efface la
    /// ligne ; les mandataires de sa fonction reprennent 1..n (RIG v2, OPE_MANDATAIRE_PC.cs:370-381, une classe par fonction), les juges non
    /// (OPE_JUGE.cs:596-606 est commenté : leur rang laisse un trou).
    /// </summary>
    internal static async Task<(List<TraceGeste> Traces, string Message)> EcrireModificationAsync(GesteEnCours geste, ProcedureLue p,
        ModificationOrgane prevu, IReadOnlyList<Organe> organes, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var cible = prevu.Cible;
        var (table, cle) = cible.Juge ? ("v2.ETRE_JUGE_COMM", "ETJCM_ID_ETJCM") : ("v2.GERER_PC", "GRRPC_ID_GRRPC");
        var objet = $"l'organe n° {prevu.Rang} de {p.EnMots}";
        var ligne = cible.Id.ToString(CultureInfo.InvariantCulture);
        if (prevu.Supprimer)
        {
            await geste.EcrireAsync($"DELETE FROM {table} WHERE {cle} = @id", ct, new SqlParameter("@id", cible.Id));
            if (!cible.Juge)
            {
                var restants = organes.Where(o => !o.Juge && o.Fonction == cible.Fonction && o.Id != cible.Id).ToList();
                for (var i = 0; i < restants.Count; i++)
                    await geste.EcrireAsync("UPDATE v2.GERER_PC SET GRRPC_NUM_ORDRE = @o WHERE GRRPC_ID_GRRPC = @id AND ISNULL(GRRPC_NUM_ORDRE, 0) <> @o", ct,
                        new SqlParameter("@o", (short)(i + 1)), new SqlParameter("@id", restants[i].Id));
            }
            traces.Add(new TraceGeste("affaire", objet, ligne, "a supprime", new Dictionary<string, string>(StringComparer.Ordinal)
                { ["Fonction"] = cible.Fonction, ["Abrégé"] = cible.Abrege }, null));
            return (traces, $"organe n° {prevu.Rang} supprimé");
        }

        var sets = new List<string>();
        var parametres = new List<SqlParameter> { new("@id", cible.Id) };
        var avant = new Dictionary<string, string>(StringComparer.Ordinal);
        var apres = new Dictionary<string, string>(StringComparer.Ordinal);
        if (prevu.NouvelId is { } personne && prevu.NouvelAbrege is { } abrege)
        {
            sets.Add(cible.Juge ? "ETJCM_ID_JUG = @personne" : "GRRPC_ID_MNDPC = @personne");
            parametres.Add(new SqlParameter("@personne", personne));
            avant["Abrégé"] = cible.Abrege;
            apres["Abrégé"] = abrege;
        }
        if (prevu.NouvelleMission is { } mission)
        {
            sets.Add("GRRPC_CODE_MISSION = @mission");
            parametres.Add(new SqlParameter("@mission", mission));
            avant["Mission"] = cible.Mission ?? "";
            apres["Mission"] = mission;
        }
        if (prevu.NouvelleDateDebut is { } debutPrevue)
        {
            sets.Add(cible.Juge ? "ETJCM_DATE_DEBUT = @debut" : "GRRPC_DATE_DEBUT = @debut");
            parametres.Add(new SqlParameter("@debut", debutPrevue));
            avant["Début"] = FormeLigne.Date(cible.DateDebut);
            apres["Début"] = FormeLigne.Date(debutPrevue);
        }
        if (prevu.EffacerDebut)
        {
            sets.Add(cible.Juge ? "ETJCM_DATE_DEBUT = NULL" : "GRRPC_DATE_DEBUT = NULL");
            avant["Début"] = FormeLigne.Date(cible.DateDebut);
            apres["Début"] = "";
        }
        if (prevu.NouvelleDateFin is { } finPrevue)
        {
            sets.Add(cible.Juge ? "ETJCM_DATE_FIN = @fin" : "GRRPC_DATE_FIN = @fin");
            parametres.Add(new SqlParameter("@fin", finPrevue));
            avant["Date de fin"] = FormeLigne.Date(cible.DateFin);
            apres["Date de fin"] = FormeLigne.Date(finPrevue);
        }
        if (prevu.Reouvrir)
        {
            sets.Add(cible.Juge ? "ETJCM_FIN_MISSION = 0" : "GRRPC_FIN_MISSION = 0");
            avant["Mission terminée"] = "oui";
            apres["Mission terminée"] = "non";
        }
        await geste.EcrireAsync($"UPDATE {table} SET {string.Join(", ", sets)} WHERE {cle} = @id", ct, [.. parametres]);
        traces.Add(new TraceGeste("affaire", objet, ligne, "a modifie", avant, apres));
        return (traces, $"organe n° {prevu.Rang} modifié");
    }
}
