using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES ÉVÈNEMENTS DÉJÀ SAISIS de la fiche PROC_MPC (lot 30 du plan-0b5d53ce, 08/12/2026) : la nouvelle date d'un évènement de la PC ou de la
/// prévention, ou sa suppression, un évènement à la fois, désigné par son n° dans le tableau « Événements de la procédure ».
///
/// SOURCE (ancien RIG) : PROC_MPC.cs:340-350 (les évènements survenus, puis à venir et expirés, une étape ETP_EVENEMENT_PC_SURVENU / _FUTUR chacun) ;
/// OPE_EVENEMENT.cs (Rig_Etape_Instance\ENTITE_JUDICIAIRE (ALL)\Saisie\ETP_EVENEMENT) ; ETP_EVENEMENT.cs (la suppression d'une étape) ;
/// EvenementProcedure.cs (Outils\DLL\RigMetier\JUDICIAIRE : Sauve :2218-2345, Delete :2348-2382, MAJDateEvenementFutur :1924-1963).
///
/// LA NOUVELLE DATE :
///   - d'un SURVENU : EVNPR_DATE ; son texte suit (ULTDateEvePro_ChangementValeur, OPE_EVENEMENT.cs:1170-1181 : l'ancienne date jj/mm/aaaa remplacée
///     par la nouvelle ; un texte sans date reçoit « Le jj/mm/aaaa, » en tête). Ses évènements À VENIR LIÉS (EVNPR_NUMERO_SOURCE_EP_LIE = son numéro
///     source, non survenus, OPE_EVENEMENT.cs:264-268) : RIG v2 demande s'il faut recalculer leur date (:1203-1221) ; la case « Recalculer les
///     évènements à venir liés » est le « Oui » (MAJDateEvenementFutur : les délais PC du code SURVENU, la maxi, sinon la mini, sinon la fixe ; puis le
///     texte refait, ConstructionTexte). Sans la case, c'est le « Non » : leur date reste, et le message le dit ;
///   - d'un À VENIR (ou expiré) : la date qu'il porte (au plus tard, sinon fixe, sinon au plus tôt, comme le tableau) ; sans date, « au plus tard » ;
///     son texte suit (ULTDateFixe/Mini/Maxi_ChangementValeur, :1279-1393 : ancienne date remplacée, ou « Au plus tard le jj/mm/aaaa, » en tête) ;
///   - puis la renumérotation des évènements (ChangementNumOrdreTotal, ETP_EVENEMENT.cs:323-336 : DepotsPcV2.RenumeroterAsync).
///
/// LA SUPPRESSION, contrôlée comme ETP_EVENEMENT.CanDelete (:191-270) AVANT toute écriture (le champ « Supprimer l'évènement » en rouge, message de RIG v2) :
/// une pièce numérisée liée (VIDIGED_INDEX), un document en cours d'océrisation (VIDIGED_INDEX_TMP_OCR non traité), une mention d'office liée à une
/// notification d'un greffe extérieur (EDI_MOF.EDIMOF_ID_DMTNTF), un compte mesure (EVNPR_ID_CPTME), un dépôt AJMJ du coffre-fort (DEMAT_CFEC_AJMJ_VIDIGED),
/// un document de publicité (VIDIGED_INDEX.VGIDX_ID_PBLCT), un évènement SUPBOD ou SUPJAL. Puis, comme EvenementProcedure.Delete : ses dépôts PC
/// (DepotPC.Delete, DepotPC.cs:270-298 : le numéro de dépôt rendu à sa série, RESTITUER_NUMERO -> geste.RestituerNumeroAsync), ses annonces BODACC
/// et publicités non envoyées, ses casiers judiciaires, ses évènements en attente (EVENEMENT_PROCEDURE_EN_ATTENTE), l'évènement ; avec
/// « Supprimer aussi les évènements liés », ceux qu'il a créés (DeleteEPLies, ETP_EVENEMENT.cs:438-530 : le « Oui » à sa question ; eux-mêmes et les leurs,
/// mêmes contrôles) ; puis la renumérotation.
///
/// LA NOUVELLE DATE DU DÉPÔT de l'évènement visé (lot 30 du 09/12/2026, « Nouvelle date du dépôt ») : RIG v2 montre le dépôt d'un évènement déjà déposé
/// (MetierDepotVisible, OPE_EVENEMENT.cs:575) et sa date se modifie (ULTDateDepot, OPE_DEPOT.cs:113-115), pas après aujourd'hui pour un survenu
/// (:159-160) ; DepotPC.Sauve (DepotPC.cs:245-267) n'écrit que ce qui change. Refus en rouge : un évènement sans dépôt, ou avec plusieurs ; la date et la
/// suppression ensemble.
/// LA NOUVELLE CATÉGORIE DU DÉPÔT (« Nouvelle catégorie du dépôt », ULTCBCategorieDepot, OPE_DEPOT.cs:116) : en lecture seule quand le code de
/// l'évènement l'impose (RefreshAffichage, :157-164) ; sinon une catégorie numérotée de CATEGORIE_DEPOT (OPE_DEPOT.Designer.cs:97). Le numéro du dépôt
/// reste (RIG v2 n'en tire un que pour un dépôt qui n'en a pas, :219-222). Refus en rouge au champ : catégorie imposée, inconnue ou sans série.
///
/// NON REPRIS (dit au chef) : une annonce BODACC ou une publicité JAL DÉJÀ ENVOYÉE (numéro de bordereau) : RIG v2 crée alors l'évènement SUPBOD
/// ou SUPJAL du jour et son annonce de suppression (OPE_BODACC.cs:518-547, OPE_PUBLICITE.cs:628-660) ; la V3 refuse la suppression (champ rouge).
/// Le passage d'un à venir en survenu ou en expiré (cases « Survenu », « Expiré »).
/// Un survenu DÉJÀ ENREGISTRÉ dont seule la date change ne génère aucun évènement à venir dans RIG v2, même sans lié : GenererEvenementsProcedure
/// (:1199-1200) ne crée le futur qu'à un évènement neuf ou dont la case « Survenu » ou « Expiré » change (OPE_EVENEMENT.cs:1528 : EVNPR_ID nul, ou
/// EVNPR_SURVENU / EVNPR_DELAI_EXPIRE différents de leur valeur initiale) ; la V3 n'en crée pas non plus (lu le 09/12/2026, lot 30).
/// La réédition du certificat d'un dépôt déjà écrit (« Relancer Éditions », OPE_EVENEMENT.cs:704).
/// </summary>
internal static class EvenementsSaisisPcV2
{
    /// <summary>Les saisies de la section « Événements » (SectionEvenements) qui visent un évènement déjà saisi.</summary>
    internal const string ChampNumero = "N° de l'évènement à modifier ou supprimer", ChampNouvelleDate = "Nouvelle date de l'évènement",
                          ChampRecalculer = "Recalculer les évènements à venir liés", ChampSupprimer = "Supprimer l'évènement",
                          ChampSupprimerLies = "Supprimer aussi les évènements liés",
                          // Le dépôt de l'évènement visé (OPE_DEPOT, lot 30 du 09/12/2026) : RIG v2 montre le dépôt d'un évènement déjà déposé (MetierDepotVisible,
                          // OPE_EVENEMENT.cs:575 : « ListDepots.Count > 0 ») et sa date se modifie (ULTDateDepot lié à DPTPC_DATE, OPE_DEPOT.cs:113-115).
                          ChampNouvelleDateDepot = "Nouvelle date du dépôt",
                          // Sa catégorie (ULTCBCategorieDepot lié à DPTPC_CATEGORIE_DEPOT, OPE_DEPOT.cs:116), quand le code de l'évènement ne l'impose pas.
                          ChampNouvelleCategorieDepot = "Nouvelle catégorie du dépôt";

    internal static readonly string[] Saisies =
    [
        GesteEcran.Cle(SectionEvenements, ChampNumero), GesteEcran.Cle(SectionEvenements, ChampNouvelleDate),
        GesteEcran.Cle(SectionEvenements, ChampRecalculer), GesteEcran.Cle(SectionEvenements, ChampSupprimer),
        GesteEcran.Cle(SectionEvenements, ChampSupprimerLies), GesteEcran.Cle(SectionEvenements, ChampNouvelleDateDepot),
        GesteEcran.Cle(SectionEvenements, ChampNouvelleCategorieDepot),
    ];

    /// <summary>L'ordre du tableau « Événements de la procédure » (les survenus d'abord, puis par date) : le n° d'un évènement est son rang ici.</summary>
    internal const string Ordre = "ISNULL(ev.EVNPR_SURVENU, 0) DESC, COALESCE(ev.EVNPR_DATE, ev.EVNPR_DATE_MAXI, ev.EVNPR_DATE_FIXE, ev.EVNPR_DATE_MINI), ev.EVNPR_ID_EVNPR";

    /// <summary>Un évènement de la PC ou de la prévention, tel que la modification le lit.</summary>
    internal sealed record Evenement(int Id, int Rang, string Code, bool Survenu, DateTime? Date, DateTime? Fixe, DateTime? Maxi, DateTime? Mini,
                                     string? Texte, string? NumeroSource, string? SourceLie, bool CompteMesure)
    {
        /// <summary>La date que le tableau montre : le survenu, sinon au plus tard, fixe, au plus tôt.</summary>
        public DateTime? DateMontree => Date ?? Maxi ?? Fixe ?? Mini;
    }

    /// <summary>Un évènement lié à recalculer : ses trois dates nouvelles et son texte refait.</summary>
    internal sealed record LieRecalcule(Evenement Lie, DateTime? Fixe, DateTime? Maxi, DateTime? Mini, string? Texte);

    /// <summary>Le geste prévu : la nouvelle date (Supprimes vide), ou la suppression de la cible et des liés (Supprimes, la cible en tête).</summary>
    internal sealed record EvenementPrevu(Evenement Cible, DateTime? NouvelleDate, string? NouveauTexte, IReadOnlyList<LieRecalcule> Recalcules,
                                          IReadOnlyList<Evenement> LiesGardes, IReadOnlyList<Evenement> Supprimes, DepotModifie? Depot = null);

    /// <summary>Le dépôt de l'évènement visé qui change : son id, son numéro, sa date d'avant et la nouvelle (null : inchangée), sa catégorie d'avant et
    /// la nouvelle (null : inchangée).</summary>
    internal sealed record DepotModifie(int Id, string Numero, DateTime? Avant, DateTime? Apres, string CategorieAvant = "", string? CategorieApres = null);

    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(SectionEvenements, libelle, message)]);

    private static string Fr(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>Les lignes du tableau de la fiche : « N° », « Code », « Nature », « Date ».</summary>
    internal static async Task<string[][]> LignesAsync(SqlConnection cn, ProcedureLue p, CancellationToken ct)
    {
        var sql = $"""
            SELECT ev.EVNPR_CODE_EVE_PRO, CAST(ISNULL(ev.EVNPR_SURVENU, 0) AS bit), COALESCE(ev.EVNPR_DATE, ev.EVNPR_DATE_MAXI, ev.EVNPR_DATE_FIXE, ev.EVNPR_DATE_MINI)
            FROM v2.EVENEMENT_PROCEDURE AS ev
            WHERE ev.{(p.Pc ? DepotsPcV2.PorteurPc : DepotsPcV2.PorteurPrevention)} = @id AND ev.EVNPR_CODE_EVE_PRO IS NOT NULL
            ORDER BY {Ordre}
            """;
        LectureV2.ExigerLecture(sql);
        var lignes = new List<string[]>();
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lignes.Add([(lignes.Count + 1).ToString(CultureInfo.InvariantCulture), r.IsDBNull(0) ? "" : r.GetString(0).Trim(),
                        r.GetBoolean(1) ? "Survenu" : "À venir", r.IsDBNull(2) ? "" : FormeLigne.Date(r.GetDateTime(2))]);
        return [.. lignes];
    }

    /// <summary>Les évènements de la PC ou de la prévention, dans l'ordre du tableau (le rang = le n°), dans la transaction du geste.</summary>
    internal static async Task<IReadOnlyList<Evenement>> LireAsync(GesteEnCours geste, ProcedureLue p, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        string Col(string nom, string type) => colonnes.Contains(nom) ? $"ev.{nom}" : $"CAST(NULL AS {type}) AS {nom}";
        var liste = new List<Evenement>();
        await using var r = await geste.LireAsync($"""
            SELECT ev.EVNPR_ID_EVNPR, ev.EVNPR_CODE_EVE_PRO, CAST(ISNULL(ev.EVNPR_SURVENU, 0) AS bit) AS Survenu, ev.EVNPR_DATE, ev.EVNPR_DATE_FIXE,
                   ev.EVNPR_DATE_MAXI, ev.EVNPR_DATE_MINI, {Col("EVNPR_TEXTE", "varchar(max)")}, {Col("EVNPR_NUMERO_SOURCE", "varchar(50)")},
                   {Col("EVNPR_NUMERO_SOURCE_EP_LIE", "varchar(50)")}, {Col("EVNPR_ID_CPTME", "int")}
            FROM v2.EVENEMENT_PROCEDURE AS ev
            WHERE ev.{(p.Pc ? DepotsPcV2.PorteurPc : DepotsPcV2.PorteurPrevention)} = @id AND ev.EVNPR_CODE_EVE_PRO IS NOT NULL
            ORDER BY {Ordre}
            """, ct, new SqlParameter("@id", p.Id));
        while (await r.ReadAsync(ct))
            liste.Add(new(r.GetInt32(0), liste.Count + 1, FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO"), r["Survenu"] is true,
                FormeLigne.DateDe(r, "EVNPR_DATE"), FormeLigne.DateDe(r, "EVNPR_DATE_FIXE"), FormeLigne.DateDe(r, "EVNPR_DATE_MAXI"),
                FormeLigne.DateDe(r, "EVNPR_DATE_MINI"), r["EVNPR_TEXTE"] as string, FormeLigne.Texte(r, "EVNPR_NUMERO_SOURCE") is { Length: > 0 } s ? s : null,
                FormeLigne.Texte(r, "EVNPR_NUMERO_SOURCE_EP_LIE") is { Length: > 0 } l ? l : null, r["EVNPR_ID_CPTME"] is not DBNull));
        return liste;
    }

    /// <summary>
    /// La saisie de la section, contrôlée AVANT toute écriture. (null, null) : rien n'est saisi, ou la date saisie est déjà celle de l'évènement.
    /// </summary>
    internal static async Task<(EvenementPrevu? Prevu, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p,
        IReadOnlyList<Evenement> evenements, CancellationToken ct)
    {
        var numero = (geste.Valeur(SectionEvenements, ChampNumero) ?? "").Trim();
        var texteDate = (geste.Valeur(SectionEvenements, ChampNouvelleDate) ?? "").Trim();
        var recalculer = geste.Valeur(SectionEvenements, ChampRecalculer) == FormeLigne.Case(true);
        var supprimer = geste.Valeur(SectionEvenements, ChampSupprimer) == FormeLigne.Case(true);
        var supprimerLies = geste.Valeur(SectionEvenements, ChampSupprimerLies) == FormeLigne.Case(true);
        var texteDepot = (geste.Valeur(SectionEvenements, ChampNouvelleDateDepot) ?? "").Trim();
        var texteCategorie = (geste.Valeur(SectionEvenements, ChampNouvelleCategorieDepot) ?? "").Trim();
        if (numero.Length == 0 && texteDate.Length == 0 && !recalculer && !supprimer && !supprimerLies && texteDepot.Length == 0 && texteCategorie.Length == 0)
            return (null, null);

        if (numero.Length == 0)
            return (null, Rouge(ChampNumero, $"« {ChampNumero} » : indiquez l'évènement visé, par son n° dans le tableau « {ChampEvenementsProcedure} »."));
        if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1 || k > evenements.Count)
            return (null, Rouge(ChampNumero, $"« {ChampNumero} » : {p.EnMots} n'a pas d'évènement n° {numero}."));
        var cible = evenements[k - 1];
        if (supprimer && texteDate.Length > 0)
            return (null, Rouge(ChampSupprimer, "Un évènement se modifie ou se supprime, pas les deux dans le même geste : videz sa nouvelle date, ou décochez « Supprimer l'évènement »."));
        if (supprimerLies && !supprimer)
            return (null, Rouge(ChampSupprimerLies, $"« {ChampSupprimerLies} » ne vaut qu'avec « {ChampSupprimer} »."));
        if (recalculer && (supprimer || !cible.Survenu))
            return (null, Rouge(ChampRecalculer, $"« {ChampRecalculer} » ne vaut que pour la nouvelle date d'un évènement survenu (l'évènement n° {k} " +
                                                 (cible.Survenu ? "est supprimé)." : "est à venir).")));
        if (supprimer && texteDepot.Length > 0)
            return (null, Rouge(ChampNouvelleDateDepot, $"L'évènement n° {k} est supprimé avec son dépôt : videz « {ChampNouvelleDateDepot} », ou décochez « {ChampSupprimer} »."));
        if (supprimer && texteCategorie.Length > 0)
            return (null, Rouge(ChampNouvelleCategorieDepot, $"L'évènement n° {k} est supprimé avec son dépôt : videz « {ChampNouvelleCategorieDepot} », ou décochez « {ChampSupprimer} »."));
        if (supprimer) return await PreparerSuppressionAsync(geste, p, evenements, cible, supprimerLies, ct);

        // La nouvelle date du DÉPÔT de l'évènement (OPE_DEPOT, lot 30 du 09/12/2026) : l'évènement a un dépôt (RIG v2 n'en montre pas sinon, OPE_EVENEMENT.cs:575 ;
        // un seul, celui de son étape) ; pour un survenu, pas après aujourd'hui (ULTDateDepot, DateControl.InfOrEqualTodayDate, OPE_DEPOT.cs:159-160).
        DepotModifie? depot = null;
        if (texteDepot.Length > 0 || texteCategorie.Length > 0)
        {
            // Le champ en rouge quand l'évènement n'a pas un dépôt et un seul : celui que l'agent a saisi (la date d'abord).
            var champDepot = texteDepot.Length > 0 ? ChampNouvelleDateDepot : ChampNouvelleCategorieDepot;
            DateTime? dateDepot = null;
            if (texteDepot.Length > 0)
            {
                if (!DateTime.TryParseExact(texteDepot, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateLue))
                    return (null, Rouge(ChampNouvelleDateDepot, $"« {ChampNouvelleDateDepot} » : date illisible ({texteDepot})."));
                dateDepot = dateLue.Date;
            }
            var depots = new List<(int Id, string Numero, DateTime? Date, string Categorie)>();
            await using (var r = await geste.LireAsync("SELECT DPTPC_ID_DPTPC, ISNULL(DPTPC_NUM_DEPOT, '') AS Numero, DPTPC_DATE, ISNULL(DPTPC_CATEGORIE_DEPOT, '') AS Categorie " +
                "FROM v2.DEPOT_PC WHERE DPTPC_ID_EVNPR = @e ORDER BY DPTPC_ID_DPTPC", ct, new SqlParameter("@e", cible.Id)))
                while (await r.ReadAsync(ct))
                    depots.Add((r.GetInt32(0), FormeLigne.Texte(r, "Numero").Trim(), r["DPTPC_DATE"] as DateTime?, FormeLigne.Texte(r, "Categorie").Trim()));
            if (depots.Count == 0)
                return (null, Rouge(champDepot, $"L'évènement n° {k} ({cible.Code}) n'a pas de dépôt : RIG v2 ne montre de dépôt que pour un évènement déposé. Videz ce champ."));
            if (depots.Count > 1)
                return (null, Rouge(champDepot, $"L'évènement n° {k} ({cible.Code}) a {depots.Count} dépôts ({string.Join(", ", depots.Select(d => d.Numero))}) : " +
                                                "la V3 ne modifie que le dépôt d'un évènement qui n'en a qu'un. Faites-le dans RIG v2."));
            if (cible.Survenu && dateDepot > geste.Maintenant.Date)
                return (null, Rouge(ChampNouvelleDateDepot, $"La date du dépôt d'un évènement survenu ne peut pas être postérieure à aujourd'hui ({Fr(dateDepot!.Value)})."));
            var (idDepot, numeroDepot, dateAvant, categorieAvant) = depots[0];
            var (categorie, refusCategorie) = await CategorieDepotAsync(geste, cible, categorieAvant, texteCategorie, ct);
            if (refusCategorie is not null) return (null, Rouge(ChampNouvelleCategorieDepot, refusCategorie));
            var dateChangee = dateDepot is { } dd && dateAvant?.Date != dd;
            if (dateChangee || categorie is not null)
                depot = new DepotModifie(idDepot, numeroDepot, dateAvant, dateChangee ? dateDepot : null, categorieAvant, categorie);
            if (texteDate.Length == 0 && !recalculer)
                return depot is null ? (null, null) : (new(cible, null, null, [], [], [], depot), null);
        }

        if (texteDate.Length == 0)
            return (null, Rouge(ChampNouvelleDate, $"« {ChampNouvelleDate} » : saisissez la nouvelle date de l'évènement n° {k} ({cible.Code}), " +
                                                   $"ou cochez « {ChampSupprimer} »."));
        if (!DateTime.TryParseExact(texteDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return (null, Rouge(ChampNouvelleDate, $"« {ChampNouvelleDate} » : date illisible ({texteDate})."));
        var avant = cible.DateMontree;
        if (avant?.Date == date.Date && !recalculer) return depot is null ? (null, null) : (new(cible, null, null, [], [], [], depot), null);

        // Le texte suit la date (OPE_EVENEMENT.cs:1170-1181 pour un survenu, :1279-1393 pour un à venir) : l'ancienne date remplacée, sinon le préfixe.
        string? texte = cible.Texte;
        if (!string.IsNullOrEmpty(texte))
        {
            var prefixe = cible.Survenu ? "Le " : cible.Maxi is not null ? "Au plus tard le " : cible.Fixe is not null ? "Pour le " : cible.Mini is not null ? "Au plus tôt le " : "Au plus tard le ";
            texte = avant is { } a ? texte.Replace(Fr(a), Fr(date), StringComparison.Ordinal)
                  : cible.Survenu || !texte.Contains(prefixe, StringComparison.Ordinal) ? $"{prefixe}{Fr(date)}, {texte}" : texte;
        }

        // Les à venir liés d'un survenu (OPE_EVENEMENT.cs:1203-1221, MAJDateEvenementFutur) : recalculés avec la case, gardés sinon (le « Non »).
        var recalcules = new List<LieRecalcule>();
        var gardes = new List<Evenement>();
        if (cible.Survenu && cible.NumeroSource is { } source)
        {
            var lies = evenements.Where(e => !e.Survenu && e.SourceLie == source).ToList();
            if (lies.Count > 0 && await DelaisAsync(geste, cible.Code, ct) is { } delais)
            {
                DateTime? Delai(string t) => EvenementsProcedureV2.Delai(date, delais[$"MOIS_DATE_{t}_PC"], delais[$"JOURS_DATE_{t}_PC"], delais[$"SEMAINES_DATE_{t}_PC"]);
                var (maxi, mini, fixe) = (Delai("MAXI"), Delai("MINI"), Delai("FIXE"));
                foreach (var lie in lies)
                {
                    // « En mise à jour, l'ordre de priorité devient : Maxi, Mini, Fixe » (EvenementProcedure.cs:1949-1962) : une seule date posée.
                    var (nf, nmx, nmn) = (lie.Fixe, lie.Maxi, lie.Mini);
                    if (maxi is not null) nmx = maxi;
                    else if (mini is not null) nmn = mini;
                    else if (fixe is not null) nf = fixe;
                    if ((maxi is null || maxi == lie.Maxi) && (mini is null || mini == lie.Mini) && (fixe is null || fixe == lie.Fixe)) continue;
                    if (!recalculer) { gardes.Add(lie); continue; }
                    var developpe = await DeveloppeAsync(geste, lie.Code, ct);
                    recalcules.Add(new(lie, nf, nmx, nmn, lie.Texte is null ? null : DepotsPcV2.TexteAVenir(nmn, nmx, nf, developpe)));
                }
            }
        }
        if (avant?.Date == date.Date && recalcules.Count == 0) return depot is null ? (null, null) : (new(cible, null, null, [], [], [], depot), null);
        return (new(cible, date, texte, recalcules, gardes, [], depot), null);
    }

    /// <summary>Les délais PC du code (R_CODEEVEPRO_{MOIS|JOURS|SEMAINES}_DATE_{FIXE|MAXI|MINI}_PC) ; null si le code n'en a pas (une base de banc).</summary>
    private static async Task<Dictionary<string, int?>?> DelaisAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        string[] noms = [.. new[] { "FIXE", "MAXI", "MINI" }.SelectMany(t => new[] { $"MOIS_DATE_{t}_PC", $"JOURS_DATE_{t}_PC", $"SEMAINES_DATE_{t}_PC" })];
        if (!noms.Any(n => colonnes.Contains("R_CODEEVEPRO_" + n))) return null;
        await using var r = await geste.LireAsync($"""
            SELECT {string.Join(", ", noms.Select(n => colonnes.Contains("R_CODEEVEPRO_" + n) ? "R_CODEEVEPRO_" + n : $"CAST(NULL AS int) AS R_CODEEVEPRO_{n}"))}
            FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        return noms.ToDictionary(n => n, n => r["R_CODEEVEPRO_" + n] is DBNull ? (int?)null : Convert.ToInt32(r["R_CODEEVEPRO_" + n], CultureInfo.InvariantCulture));
    }

    /// <summary>Le développé pour édition du code (R_CODEEVEPRO_DEVELOPPE_EDIT), que ConstructionTexte met après la date.</summary>
    private static async Task<string> DeveloppeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct)).Contains("R_CODEEVEPRO_DEVELOPPE_EDIT")) return "";
        await using var r = await geste.LireAsync("SELECT R_CODEEVEPRO_DEVELOPPE_EDIT FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && r[0] is string d ? d : "";
    }

    /// <summary>Le nombre de lignes de <paramref name="table"/> que <paramref name="condition"/> retient ; 0 si la table ou une colonne manque.</summary>
    private static async Task<int> CompterAsync(GesteEnCours geste, string table, string[] colonnesRequises, string condition, CancellationToken ct,
                                                params SqlParameter[] parametres)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, table, ct);
        if (colonnesRequises.Any(c => !colonnes.Contains(c))) return 0;
        await using var r = await geste.LireAsync($"SELECT COUNT(*) FROM {table} WHERE {condition}", ct, parametres);
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    /// <summary>
    /// La suppression de <paramref name="cible"/> (et de ses liés, avec la case) : les contrôles d'ETP_EVENEMENT.CanDelete (:191-270) sur chaque
    /// évènement supprimé, AVANT toute écriture ; le premier refus met « Supprimer l'évènement » en rouge, avec le message de RIG v2.
    /// </summary>
    private static async Task<(EvenementPrevu? Prevu, IssueGeste? Refus)> PreparerSuppressionAsync(GesteEnCours geste, ProcedureLue p,
        IReadOnlyList<Evenement> evenements, Evenement cible, bool avecLies, CancellationToken ct)
    {
        var supprimes = new List<Evenement> { cible };
        // DeleteEPLies (ETP_EVENEMENT.cs:438-530) : les évènements que la cible a créés (EVNPR_NUMERO_SOURCE_EP_LIE), puis les leurs (SupprEPAutomatique) ;
        // 15 tours au plus, comme TentativesMax.
        for (var tour = 0; avecLies && tour < 15; tour++)
        {
            var sources = supprimes.Select(e => e.NumeroSource).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var nouveaux = evenements.Where(e => e.SourceLie is { } l && sources.Contains(l) && supprimes.All(s => s.Id != e.Id)).ToList();
            if (nouveaux.Count == 0) break;
            supprimes.AddRange(nouveaux);
        }
        foreach (var e in supprimes)
        {
            var quoi = $"l'évènement {e.Code}{(e.DateMontree is { } d ? " du " + Fr(d) : "")}{(e.Id == cible.Id ? "" : $" (lié à l'évènement n° {cible.Rang})")}";
            var id = new SqlParameter("@id", e.Id);
            var pieces = await CompterAsync(geste, "v2.VIDIGED_INDEX", ["VGIDX_ID_EVNPR"], "VGIDX_ID_EVNPR = @id", ct, id);
            if (pieces > 0)
                return (null, Rouge(ChampSupprimer, $"{Majuscule(quoi)} a {(pieces == 1 ? "une pièce numérisée liée" : pieces + " pièces numérisées liées")}. Veuillez supprimer " +
                    $"{(pieces == 1 ? "la pièce numérisée" : "les " + pieces + " pièces numérisées")} via le processus GEDJUD avant de pouvoir supprimer l'évènement de procédure."));
            if (e.NumeroSource is { } src)
            {
                var ocr = await CompterAsync(geste, "v2.VIDIGED_INDEX_TMP_OCR", ["VITOC_NUM_SOURCE_EVENEMENT", "VITOC_DATE_TRAITEMENT"],
                    "VITOC_DATE_TRAITEMENT IS NULL AND VITOC_NUM_SOURCE_EVENEMENT = @s", ct, new SqlParameter("@s", src));
                if (ocr > 0)
                    return (null, Rouge(ChampSupprimer, $"{Majuscule(quoi)} est lié à {(ocr == 1 ? "un document" : ocr + " documents")} en cours d'océrisation. Veuillez attendre " +
                        "la fin de l'océrisation pour pouvoir supprimer les pièces numérisées via le processus GEDJUD avant de pouvoir supprimer l'évènement de procédure."));
            }
            if (await CompterAsync(geste, "v2.EDI_MOF", ["EDIMOF_ID_EVEPRO", "EDIMOF_ID_DMTNTF"], "EDIMOF_ID_EVEPRO = @id AND EDIMOF_ID_DMTNTF IS NOT NULL", ct,
                    new SqlParameter("@id", e.Id)) > 0)
                return (null, Rouge(ChampSupprimer, $"Vous ne pouvez pas supprimer {quoi} car il est lié à une notification d'un greffe extérieur. " +
                                                    "Veuillez contacter Amitel si vous souhaitez vraiment supprimer cet événement."));
            if (e.CompteMesure)
                return (null, Rouge(ChampSupprimer, $"Vous ne pouvez pas supprimer {quoi} car il a été créé suite à la saisie d'une opération dans la Gestion du " +
                                                    "Compte de la Mesure : supprimez l'opération correspondante dans la gestion du compte."));
            if (await CompterAsync(geste, "v2.DEMAT_CFEC_AJMJ_VIDIGED", ["CFECAJV_ID_EVNPR"], "CFECAJV_ID_EVNPR = @id", ct, new SqlParameter("@id", e.Id)) > 0)
                return (null, Rouge(ChampSupprimer, $"Vous ne pouvez pas supprimer {quoi} car il a été créé dans le processus DCOFFRE suite à un dépôt AJMJ par " +
                                                    "le coffre-fort. Si vous souhaitez quand même supprimer l'évènement veuillez contacter Amitel."));
            var colonnesPub = await EditionsV2.ColonnesAsync(geste, "v2.PUBLICITE", ct);
            if (colonnesPub.Contains("PBLCT_ID_EVNPR"))
            {
                var documents = await CompterAsync(geste, "v2.VIDIGED_INDEX", ["VGIDX_ID_PBLCT"],
                    "VGIDX_ID_PBLCT IN (SELECT PBLCT_ID_PBLCT FROM v2.PUBLICITE WHERE PBLCT_ID_EVNPR = @id)", ct, new SqlParameter("@id", e.Id));
                if (documents > 0)
                    return (null, Rouge(ChampSupprimer, $"{Majuscule(quoi)} a {(documents == 1 ? "un document lié à la publicité" : documents + " documents liés à la publicité")}. " +
                        "Veuillez les supprimer via le processus GEDJUD avant de pouvoir supprimer l'évènement de procédure."));
            }
            // DepotPC.Delete (DepotPC.cs:275-290) : l'année du numéro de dépôt à rendre est celle du dépôt, ou une année à ±10 ans que le numéro contient ;
            // sinon RIG v2 s'arrête (exception) et rien n'est supprimé.
            foreach (var (numeroDepot, dateDepot) in await DepotsNumerotesAsync(geste, e.Id, ct))
                if (AnneeDepot(numeroDepot, dateDepot) is null)
                    return (null, Rouge(ChampSupprimer, $"Impossible de trouver l'année afin de restituer correctement le numéro de dépôt {numeroDepot} de {quoi}. " +
                                                        "Veuillez contacter Amitel avec les informations du dossier en cours."));
            if (e.Code is "SUPBOD" or "SUPJAL")
                return (null, Rouge(ChampSupprimer, $"Vous ne pouvez pas supprimer {quoi} car il a été créé suite à la suppression d'une étape d'évènement avec " +
                                                    $"{(e.Code == "SUPBOD" ? "BODACC" : "publicité JAL")}. Veuillez contacter Amitel si vous souhaitez vraiment le supprimer."));
            // Une annonce DÉJÀ ENVOYÉE (bordereau) : RIG v2 pose l'évènement SUPBOD / SUPJAL et l'annonce de suppression, que la V3 ne rédige pas.
            if (await CompterAsync(geste, "v2.BODACC", ["BDCCR_ID_EVNPR", "BDCCR_NUM_BORDEREAU"], "BDCCR_ID_EVNPR = @id AND ISNULL(BDCCR_NUM_BORDEREAU, '') <> ''", ct,
                    new SqlParameter("@id", e.Id)) > 0
                || (colonnesPub.Contains("PBLCT_NUM_BORDEREAU") && await CompterAsync(geste, "v2.PUBLICITE", ["PBLCT_ID_EVNPR"],
                    "PBLCT_ID_EVNPR = @id AND ISNULL(PBLCT_NUM_BORDEREAU, '') <> ''", ct, new SqlParameter("@id", e.Id)) > 0))
                return (null, Rouge(ChampSupprimer, $"L'annonce de {quoi} est déjà envoyée (numéro de bordereau) : sa suppression demande une annonce de suppression " +
                                                    "(évènement SUPBOD ou SUPJAL) que la V3 ne rédige pas encore. Rien n'est supprimé : faites-la dans RIG v2."));
        }
        return (new(cible, null, null, [], [], supprimes), null);
    }

    /// <summary>
    /// LA NOUVELLE CATÉGORIE du dépôt d'un évènement déjà déposé (ULTCBCategorieDepot, OPE_DEPOT.cs:116) : la liste est en lecture seule quand le code de
    /// l'évènement impose la catégorie que le dépôt porte (RefreshAffichage, :157-164 : AVEC_DEPOT et CATEGORIE_DEPOT_INS, ou AVEC_DEPOT_PC et
    /// CATEGORIE_DEPOT) ; sinon elle propose les catégories qui ont une série de numéros (ULT_COMBO_CATEGORIE_DEPOT, OPE_DEPOT.Designer.cs:97 :
    /// « WHERE R_CATEGORIED_TYPE_NUM_DEPOT IS NOT NULL »). Rend la catégorie à écrire (null : rien ne change) ou le refus.
    /// </summary>
    private static async Task<(string? Categorie, string? Refus)> CategorieDepotAsync(GesteEnCours geste, Evenement cible, string categorieAvant, string saisie,
        CancellationToken ct)
    {
        if (saisie.Length == 0 || string.Equals(saisie, categorieAvant, StringComparison.OrdinalIgnoreCase)) return (null, null);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        string C(string nom, string vide) => colonnes.Contains(nom) ? $"c.{nom}" : $"{vide} AS {nom}";
        await using (var r = await geste.LireAsync($"""
            SELECT CONVERT(bit, ISNULL({C("R_CODEEVEPRO_AVEC_DEPOT", "CAST(0 AS bit)")}, 0)) AS AvecDepot, {C("R_CODEEVEPRO_CATEGORIE_DEPOT_INS", "CAST(NULL AS varchar(10))")},
                   CONVERT(bit, ISNULL({C("R_CODEEVEPRO_AVEC_DEPOT_PC", "CAST(0 AS bit)")}, 0)) AS AvecDepotPc, {C("R_CODEEVEPRO_CATEGORIE_DEPOT", "CAST(NULL AS varchar(10))")}
            FROM v2.CODE_EVE_PRO AS c WHERE c.R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", cible.Code)))
        {
            if (await r.ReadAsync(ct))
            {
                string Cat(string col) => r[col] is string s ? s.Trim() : "";
                var imposee = r["AvecDepot"] is true && Cat("R_CODEEVEPRO_CATEGORIE_DEPOT_INS") is { Length: > 0 } ins && string.Equals(ins, categorieAvant, StringComparison.OrdinalIgnoreCase)
                    ? ins
                    : r["AvecDepotPc"] is true && Cat("R_CODEEVEPRO_CATEGORIE_DEPOT") is { Length: > 0 } pc && string.Equals(pc, categorieAvant, StringComparison.OrdinalIgnoreCase)
                        ? pc : null;
                if (imposee is not null)
                    return (null, $"Le code « {cible.Code} » impose la catégorie de dépôt « {imposee} » (RIG v2 la fixe) : elle ne se change pas en « {saisie} ».");
            }
        }
        await using var c2 = await geste.LireAsync("SELECT R_CATEGORIED_VALEUR, R_CATEGORIED_TYPE_NUM_DEPOT FROM v2.CATEGORIE_DEPOT WHERE R_CATEGORIED_VALEUR = @c",
            ct, new SqlParameter("@c", saisie));
        if (!await c2.ReadAsync(ct)) return (null, $"La catégorie de dépôt « {saisie} » n'existe pas dans la base du greffe (CATEGORIE_DEPOT).");
        if (c2["R_CATEGORIED_TYPE_NUM_DEPOT"] is not string serie || serie.Trim().Length == 0)
            return (null, $"La catégorie de dépôt « {saisie} » n'a pas de série de numéros : RIG v2 ne la propose pas (seules les catégories numérotées le sont).");
        return (FormeLigne.Texte(c2, "R_CATEGORIED_VALEUR").Trim(), null);
    }

    /// <summary>Les dépôts numérotés et datés de l'évènement (ceux dont RIG v2 rend le numéro).</summary>
    private static async Task<List<(string Numero, DateTime Date)>> DepotsNumerotesAsync(GesteEnCours geste, int idEvenement, CancellationToken ct)
    {
        var liste = new List<(string, DateTime)>();
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEPOT_PC", ct);
        if (!colonnes.Contains("DPTPC_ID_EVNPR") || !colonnes.Contains("DPTPC_NUM_DEPOT") || !colonnes.Contains("DPTPC_DATE")) return liste;
        await using var r = await geste.LireAsync("SELECT DPTPC_NUM_DEPOT, DPTPC_DATE FROM v2.DEPOT_PC WHERE DPTPC_ID_EVNPR = @id AND ISNULL(DPTPC_NUM_DEPOT, '') <> '' " +
                                                  "AND DPTPC_DATE IS NOT NULL", ct, new SqlParameter("@id", idEvenement));
        while (await r.ReadAsync(ct)) liste.Add((r.GetString(0).Trim(), r.GetDateTime(1)));
        return liste;
    }

    /// <summary>L'année du numéro de dépôt (DepotPC.cs:275-290) : celle du dépôt si le numéro la contient, sinon la première de [année - 10, année + 10[ qu'il contient.</summary>
    private static int? AnneeDepot(string numero, DateTime date)
    {
        if (numero.Contains(date.Year.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)) return date.Year;
        foreach (var a in Enumerable.Range(date.Year - 10, 20))
            if (numero.Contains(a.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)) return a;
        return null;
    }

    private static string Majuscule(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>
    /// Écrit le geste prévu (dans la transaction du geste) : la nouvelle date et son texte, les liés recalculés ; ou la suppression (dépôts et leur
    /// numéro rendu, annonces et publicités non envoyées, casiers, évènements en attente, l'évènement) ; puis la renumérotation. Rend ses traces et
    /// le message court de la liste.
    /// </summary>
    internal static async Task<(List<TraceGeste> Traces, string Message)> EcrireAsync(GesteEnCours geste, ProcedureLue p, EvenementPrevu prevu, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var porteur = p.Pc ? DepotsPcV2.PorteurPc : DepotsPcV2.PorteurPrevention;
        var cible = prevu.Cible;
        var objet = $"l'évènement {cible.Code} de {p.EnMots}";
        string message = "";
        if (prevu.Supprimes.Count == 0 && prevu.NouvelleDate is { } date)
        {
            var colonneDate = cible.Survenu ? "EVNPR_DATE" : cible.Maxi is not null ? "EVNPR_DATE_MAXI" : cible.Fixe is not null ? "EVNPR_DATE_FIXE"
                            : cible.Mini is not null ? "EVNPR_DATE_MINI" : "EVNPR_DATE_MAXI";
            var avecTexte = prevu.NouveauTexte is not null && prevu.NouveauTexte != cible.Texte;
            await geste.EcrireAsync($"UPDATE v2.EVENEMENT_PROCEDURE SET {colonneDate} = @d{(avecTexte ? ", EVNPR_TEXTE = @t" : "")} WHERE EVNPR_ID_EVNPR = @id", ct,
                [new SqlParameter("@d", date.Date), new SqlParameter("@id", cible.Id), .. avecTexte ? [new SqlParameter("@t", prevu.NouveauTexte)] : Array.Empty<SqlParameter>()]);
            traces.Add(new TraceGeste("affaire", objet, cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Date"] = FormeLigne.Date(cible.DateMontree) },
                new Dictionary<string, string>(StringComparer.Ordinal) { ["Date"] = FormeLigne.Date(date) }));
            message = $"évènement n° {cible.Rang} ({cible.Code}) au {Fr(date)}";
            foreach (var l in prevu.Recalcules)
            {
                var avecTexteLie = l.Texte is not null && l.Texte != l.Lie.Texte;
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_DATE_FIXE = @f, EVNPR_DATE_MAXI = @mx, EVNPR_DATE_MINI = @mn" +
                    $"{(avecTexteLie ? ", EVNPR_TEXTE = @t" : "")} WHERE EVNPR_ID_EVNPR = @id", ct,
                    [new SqlParameter("@f", (object?)l.Fixe ?? DBNull.Value), new SqlParameter("@mx", (object?)l.Maxi ?? DBNull.Value),
                     new SqlParameter("@mn", (object?)l.Mini ?? DBNull.Value), new SqlParameter("@id", l.Lie.Id),
                     .. avecTexteLie ? [new SqlParameter("@t", l.Texte)] : Array.Empty<SqlParameter>()]);
                traces.Add(new TraceGeste("affaire", $"l'évènement à venir {l.Lie.Code} de {p.EnMots}", l.Lie.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["Date"] = FormeLigne.Date(l.Lie.DateMontree) },
                    new Dictionary<string, string>(StringComparer.Ordinal) { ["Date"] = FormeLigne.Date(l.Maxi ?? l.Fixe ?? l.Mini) }));
                message += $", {l.Lie.Code} lié recalculé au {Fr((l.Maxi ?? l.Fixe ?? l.Mini)!.Value)}";
            }
            if (prevu.LiesGardes.Count > 0)
                message += $" ; {string.Join(", ", prevu.LiesGardes.Select(l => l.Code))} lié{(prevu.LiesGardes.Count > 1 ? "s" : "")} gardant sa date (« {ChampRecalculer} » la recalcule)";
        }
        else if (prevu.Supprimes.Count > 0)
        {
            foreach (var e in prevu.Supprimes)
                traces.AddRange(await SupprimerAsync(geste, p, e, ct));
            message = $"évènement n° {cible.Rang} ({cible.Code}) supprimé" +
                      (prevu.Supprimes.Count > 1 ? $", avec {prevu.Supprimes.Count - 1} évènement{(prevu.Supprimes.Count > 2 ? "s" : "")} lié{(prevu.Supprimes.Count > 2 ? "s" : "")}" : "");
        }
        // La nouvelle date ou catégorie du dépôt de l'évènement (OPE_DEPOT, DepotPC.Sauve : DepotPC.cs:245-267 -- ce qui change seul ; le numéro reste,
        // RIG v2 ne le tire que pour un dépôt qui n'en a pas, OPE_DEPOT.cs:219-222).
        if (prevu.Depot is { } d)
        {
            var colonnes = new List<string>();
            var parametres = new List<SqlParameter> { new("@id", d.Id) };
            var avantDepot = new Dictionary<string, string>(StringComparer.Ordinal);
            var apresDepot = new Dictionary<string, string>(StringComparer.Ordinal);
            var dit = new List<string>();
            if (d.Apres is { } dateApres)
            {
                colonnes.Add("DPTPC_DATE = @d");
                parametres.Add(new SqlParameter("@d", dateApres));
                (avantDepot["Date"], apresDepot["Date"]) = (FormeLigne.Date(d.Avant), FormeLigne.Date(dateApres));
                dit.Add($"au {Fr(dateApres)}");
            }
            if (d.CategorieApres is { } categorieApres)
            {
                colonnes.Add("DPTPC_CATEGORIE_DEPOT = @c");
                parametres.Add(new SqlParameter("@c", categorieApres));
                (avantDepot["Catégorie"], apresDepot["Catégorie"]) = (d.CategorieAvant, categorieApres);
                dit.Add($"en catégorie {categorieApres}");
            }
            await geste.EcrireAsync($"UPDATE v2.DEPOT_PC SET {string.Join(", ", colonnes)} WHERE DPTPC_ID_DPTPC = @id", ct, [.. parametres]);
            traces.Add(new TraceGeste("affaire", $"le dépôt {d.Numero} de l'évènement {cible.Code}", d.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                avantDepot, apresDepot));
            message += (message.Length > 0 ? ", " : "") + $"dépôt {d.Numero} de l'évènement n° {cible.Rang} ({cible.Code}) {string.Join(" et ", dit)}";
        }
        await DepotsPcV2.RenumeroterAsync(geste, p.Id, ct, porteur);
        return (traces, message);
    }

    /// <summary>EvenementProcedure.Delete (EvenementProcedure.cs:2348-2382) d'un évènement : ses dépôts (le numéro rendu, DepotPC.cs:270-298), ses annonces et
    /// publicités (non envoyées : le contrôle a refusé les autres), ses casiers, ses évènements en attente, puis l'évènement.</summary>
    private static async Task<List<TraceGeste>> SupprimerAsync(GesteEnCours geste, ProcedureLue p, Evenement e, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var id = e.Id.ToString(CultureInfo.InvariantCulture);
        var rendus = new List<string>();
        var depots = new List<(int Id, string? Numero, string? Categorie, DateTime? Date)>();
        var colonnesDepot = await EditionsV2.ColonnesAsync(geste, "v2.DEPOT_PC", ct);
        if (colonnesDepot.Contains("DPTPC_ID_EVNPR"))
        {
            string Col(string nom, string type) => colonnesDepot.Contains(nom) ? nom : $"CAST(NULL AS {type}) AS {nom}";
            await using (var r = await geste.LireAsync($"SELECT DPTPC_ID_DPTPC, {Col("DPTPC_NUM_DEPOT", "varchar(20)")}, {Col("DPTPC_CATEGORIE_DEPOT", "varchar(5)")}, " +
                             $"{Col("DPTPC_DATE", "datetime")} FROM v2.DEPOT_PC WHERE DPTPC_ID_EVNPR = @id", ct, new SqlParameter("@id", e.Id)))
                while (await r.ReadAsync(ct))
                    depots.Add((r.GetInt32(0), FormeLigne.Texte(r, "DPTPC_NUM_DEPOT") is { Length: > 0 } n ? n : null,
                                FormeLigne.Texte(r, "DPTPC_CATEGORIE_DEPOT") is { Length: > 0 } c ? c : null, FormeLigne.DateDe(r, "DPTPC_DATE")));
        }
        foreach (var d in depots)
        {
            // « Libérer le numéro de dépôt car supprimé » : la série de sa catégorie, l'année du dépôt, ou celle que le numéro contient (±10 ans).
            if (d.Numero is { } numero && d.Categorie is { } categorie && d.Date is { } dateDepot)
            {
                string? serie = null;
                await using (var r = await geste.LireAsync("SELECT R_CATEGORIED_TYPE_NUM_DEPOT FROM v2.CATEGORIE_DEPOT WHERE R_CATEGORIED_VALEUR = @c", ct,
                                 new SqlParameter("@c", categorie)))
                    if (await r.ReadAsync(ct) && r[0] is string s && s.Trim().Length > 0) serie = s.Trim();
                if (serie is not null && AnneeDepot(numero, dateDepot) is { } annee)
                {
                    // RIG v2 ne lit pas le retour de RESTITUER_NUMERO (DepotPC.cs:294) : l'issue est gardée à la trace de la suppression.
                    var rendu = await geste.RestituerNumeroAsync(new DemandeRestitution(serie, numero, null, annee), ct);
                    rendus.Add($"{numero} ({serie} {annee} : {rendu.Issue ?? rendu.Code.ToString(CultureInfo.InvariantCulture)})");
                }
            }
            await geste.EcrireAsync("DELETE FROM v2.DEPOT_PC WHERE DPTPC_ID_DPTPC = @id", ct, new SqlParameter("@id", d.Id));
        }
        foreach (var (table, colonne) in new[] { ("v2.BODACC", "BDCCR_ID_EVNPR"), ("v2.PUBLICITE", "PBLCT_ID_EVNPR"), ("v2.CASIER_JUDICIAIRE", "CSRJD_ID_EVNPR") })
            if ((await EditionsV2.ColonnesAsync(geste, table, ct)).Contains(colonne))
                await geste.EcrireAsync($"DELETE FROM {table} WHERE {colonne} = @id", ct, new SqlParameter("@id", e.Id));
        var colonnesAttente = await EditionsV2.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE_EN_ATTENTE", ct);
        if (colonnesAttente.Contains("EVNPA_ID_EVNPR_INST") && colonnesAttente.Contains("EVNPA_ID_EVNPR_PC"))
            await geste.EcrireAsync("DELETE FROM v2.EVENEMENT_PROCEDURE_EN_ATTENTE WHERE EVNPA_ID_EVNPR_INST = @id OR EVNPA_ID_EVNPR_PC = @id", ct,
                new SqlParameter("@id", e.Id));
        await geste.EcrireAsync("DELETE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id", ct, new SqlParameter("@id", e.Id));
        traces.Add(new TraceGeste("affaire", $"l'évènement {e.Code} de {p.EnMots}", id, "a supprime",
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Code"] = e.Code, ["Date"] = FormeLigne.Date(e.DateMontree), ["Dépôts"] = depots.Count.ToString(CultureInfo.InvariantCulture),
                                                                       ["Numéros de dépôt rendus"] = string.Join(", ", rendus) },
            null));
        return traces;
    }
}
