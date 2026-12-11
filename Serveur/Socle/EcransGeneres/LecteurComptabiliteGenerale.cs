using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES LISTES DE LA COMPTABILITÉ GÉNÉRALE ET DE LA TVA DE L'EXPRESSO (lot 23 du plan-0b5d53ce, « Expresso 4/6 », 10/12/2026 ; choix de
// l'utilisateur du 03/12 : l'Expresso EN ENTIER). Descripteurs : Pont/EcransGeneres/ExpressoComptabilite.cs ; gestes :
// EcrivainComptabiliteGenerale.cs et EcrivainTvaExpresso.cs. Mode d'emploi : LecteurEcran.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso (menu : frmLeft.frm:1067-1133) :
//   - « Plan comptable » (PROC_CPTPLAN) : frmComptaPlan.frm, ChargeList (:436-560) -- toute la table COMPTA_COMPTE, « Actif » (CCPTE_DATE_SOMMEIL
//     NULL), « En Sommeil » ou tous ; les natures DIV/CHA/PRO/BAN/CAI et les sens D/C/M en mots ; la fourchette de comptes (cmdRechercherCompte).
//   - « Journaux comptables » (PROC_COMPTA_JOURNAUX) : frmComptaListeJournaux.frm, ChargeList (:278-430) -- COMPTA_JOURNAL ; natures OUV, CLO, ANO,
//     TRE, OD (frmComptaJournal.frm:220-247).
//   - « Exercices comptables » (PROC_COMPTA_EXERCICE) : FrmComptaExercice1.frm, Presentation (:562-705) -- COMPTA_EXERCICE par date d'ouverture ;
//     états « Ouvert », « Pré-clôturé », « Clôturé » (:7-9).
//   - « Saisie des écritures » (PROC_COMPTA_ECRITURES) : frmComptaEcritures.frm, CmdCharger_Click (:830-970) -- les pièces d'un journal et d'un
//     exercice ouverts ou pré-clôturés (Form_Load :1403-1504), une ligne par pièce.
//   - « Passage en comptabilité » (PROC_PASSAGE_COMPTA) : FrmComptaPAssageEnCompta.frm, m_RemplirLsv (:186-300) -- un remis par ligne
//     (ENCAISSEMENT remis, non comptabilisé, encaissé au plus tard le jour) ; un remis sur plus d'une banque, sans banque, ou de plusieurs modes est
//     une anomalie de RIG v2 (ses messages) : la ligne est rouge et ne se coche pas.
//   - « Rapprochement bancaire » (PROC_ETAT_RAPPROCHEMENT) : frmComptaRapproch.frm -- les comptes de classe 5 (Form_Load :670-790), l'exercice ouvert
//     commencé (même :), les écritures du compte « non pointées », « pointées » ou toutes (GetEcritures :1011-1150, ordre date, pièce, libellé).
//   - « Clôture des journaux » (PROC_CLOTJOURNAUX) : frmComptaClotureJournaux.frm, m_RafraichirPeriodes (:150-190) -- les mois de l'exercice
//     (ouvert ou pré-clôturé, Form_Load) qui ont des écritures modifiables (CLECR_MODIFIABLE = 1), une ligne par journal actif et par mois.
//   - « Éditions comptables » (PROC_COMPTA_EDIT) : frmComptaEdition.frm, m_ImprBalance (:1465-1540) -- la balance des comptes sur l'exercice et la
//     période, hors journal CLOTURE ; l'édition choisie (journal, grand livre, balance) se pose par l'écrivain.
//   - « Édition de TVA » (PROC_JTVA) : frmComptaEdition.frm, m_TVACrystal (:2207-2358) -- les comptes 4456 et 4457 (sauf le compte de TVA en
//     attente d'une SELARL) mouvementés du début de l'exercice à la fin du mois ; les résultats de la gestion commerciale d'un brouillon déjà fait
//     (PARAMETRE_FACTURATION « Tmmaaaan », ModGestionTva.bas RecupResultatTVA :1-90) s'ajoutent comme dans RIG v2.
// Une date « aujourd'hui » est le paramètre aujourdhui ; l'exercice par défaut : celui qui contient le jour, le dernier par code si plusieurs le
// contiennent (Form_Load de chaque fenêtre : la boucle garde le dernier trouvé, ORDER BY CEXER_CODE_EXERCICE).
// ============================================================

/// <summary>Ce que les listes comptables partagent : natures, sens, exercices, paramètres du greffe.</summary>
internal static class ComptaGenerale
{
    internal static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>La nature d'un compte en mots (frmComptaPlan.frm ChargeList, frmComptaCompte.frm m_RenvoyerCodeNatureFromLibelle :407-420).</summary>
    internal static readonly IReadOnlyList<(string Code, string Libelle, string Groupe)> NaturesCompte =
    [
        ("DIV", "Divers", "Divers"), ("CHA", "Charge", "Charges"), ("PRO", "Produit", "Produits"), ("BAN", "Banque", "Banques"), ("CAI", "Caisse", "Caisses"),
    ];

    /// <summary>Les natures d'un journal (frmComptaJournal.frm:226-237) : son code, son libellé, son compteur imposé (cboNature_Click :63-126).</summary>
    internal static readonly IReadOnlyList<(string Code, string Libelle, string? Compteur)> NaturesJournal =
    [
        ("TRE", "Trésorerie", "GENERAL"), ("OD", "Opérations diverses", null), ("ANO", "A nouveaux", "A NOUVEAUX"), ("OUV", "Ouverture", "OUVERTURE"),
        ("CLO", "Clôture", "CLOTURE"),
    ];

    internal const string Ouvert = "Ouvert", PreCloture = "Pré-clôturé", Cloture = "Clôturé";

    internal static string NatureCompte(string code) => NaturesCompte.FirstOrDefault(n => n.Code == code.Trim()).Libelle ?? "";
    internal static string GroupeCompte(string code) => NaturesCompte.FirstOrDefault(n => n.Code == code.Trim()).Groupe ?? "Divers";
    internal static string Sens(string code) => code.Trim() switch { "D" => "Débit", "C" => "Crédit", "M" => "Mixte", _ => "" };
    internal static string NatureJournal(string code) => NaturesJournal.FirstOrDefault(n => n.Code == code.Trim()).Libelle ?? code.Trim();

    /// <summary>Le groupe d'un journal à l'écran : sa nature, les trois natures de fin d'exercice ensemble.</summary>
    internal static string GroupeJournal(string code) => code.Trim() switch
    {
        "TRE" => "Trésorerie", "OD" => "Opérations diverses", _ => "À nouveaux, ouverture et clôture",
    };

    internal static string Mois(DateTime d) => d.ToString("MMMM yyyy", Francais);
    internal static string Euros(decimal m) => CriteresConsultation.Euros(m);
    internal static string Montant(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>L'exercice par défaut d'une fenêtre : ouvert (ou pré-clôturé si <paramref name="avecPreCloture"/>) et contenant le jour ; parmi
    /// plusieurs, le dernier par code (la boucle de Form_Load garde le dernier trouvé, ORDER BY CEXER_CODE_EXERCICE).</summary>
    internal static async Task<Exercice?> ExerciceDuJourAsync(SqlConnection baseGreffe, DateTime jour, bool avecPreCloture, CancellationToken ct)
        => ExerciceDuJour(await ExercicesAsync(baseGreffe, ct), jour, avecPreCloture);

    internal static Exercice? ExerciceDuJour(IEnumerable<Exercice> exercices, DateTime jour, bool avecPreCloture)
    {
        Exercice? trouve = null;
        foreach (var e in exercices)
            if ((e.Etat == Ouvert || (avecPreCloture && e.Etat == PreCloture)) && e.Ouverture <= jour && jour < (e.Cloture ?? DateTime.MaxValue)) trouve = e;
        return trouve;
    }

    /// <summary>Les exercices, lus dans la transaction d'un geste (une connexion qui porte une transaction ne lit pas hors d'elle).</summary>
    internal static async Task<List<Exercice>> ExercicesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lus = new List<Exercice>();
        await using var r = await geste.LireAsync(RequeteExercices, ct);
        while (await r.ReadAsync(ct)) lus.Add(Exercice_(r));
        return lus;
    }

    private const string RequeteExercices =
        "SELECT CEXER_CODE_EXERCICE, CEXER_LIBELLE, CEXER_DATE_OUVERTURE, CEXER_DATE_CLOTURE, CEXER_ETAT_COMPTABLE FROM v2.COMPTA_EXERCICE ORDER BY CEXER_CODE_EXERCICE";

    private static Exercice Exercice_(SqlDataReader r) => new(FormeLigne.Texte(r, "CEXER_CODE_EXERCICE").Trim(), FormeLigne.Texte(r, "CEXER_LIBELLE"), r.GetDateTime(2),
        FormeLigne.DateDe(r, "CEXER_DATE_CLOTURE"), FormeLigne.Texte(r, "CEXER_ETAT_COMPTABLE").Trim());

    internal sealed record Exercice(string Code, string Libelle, DateTime Ouverture, DateTime? Cloture, string Etat);

    internal static async Task<List<Exercice>> ExercicesAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        var lus = new List<Exercice>();
        await using var r = await LectureV2.LireAsync(baseGreffe, RequeteExercices, ct);
        while (await r.ReadAsync(ct)) lus.Add(Exercice_(r));
        return lus;
    }

    /// <summary>Un exercice par son code (saisi « E2026 » ou « E2026 - EXERCICE 2026 », comme les listes de RIG v2) ; null s'il n'existe pas.</summary>
    internal static async Task<Exercice?> ExerciceAsync(SqlConnection baseGreffe, string? saisi, CancellationToken ct)
    {
        var code = CodeSaisi(saisi);
        return code.Length == 0 ? null : (await ExercicesAsync(baseGreffe, ct)).FirstOrDefault(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Le code d'un choix de liste « CODE - libellé » ou « CODE : libellé » de RIG v2 (Split(" - ")(0)).</summary>
    internal static string CodeSaisi(string? saisi)
    {
        var t = (saisi ?? "").Trim();
        foreach (var sep in new[] { " - ", " : " })
            if (t.IndexOf(sep, StringComparison.Ordinal) is var i and > 0) t = t[..i];
        return t.Trim();
    }

    /// <summary>Une colonne de GREFFE_PARAMETRE (soc.ParametreGreffe) lue hors geste ; « » si elle manque.</summary>
    internal static async Task<string> ParametreAsync(SqlConnection baseGreffe, string colonne, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, "SELECT TOP (1) CONVERT(varchar(255), Valeur) FROM soc.ParametreGreffe WHERE Colonne = @c", ct,
            new SqlParameter("@c", colonne));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : "";
    }

    /// <summary>Le premier et le dernier jour du mois d'une date (m_RenvoyerDernierJourDuMois, ModGeneral.bas:1640).</summary>
    internal static (DateTime Debut, DateTime Fin) BornesMois(DateTime d) => (new DateTime(d.Year, d.Month, 1), new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1));
}

/// <summary>« Plan comptable » (PROC_CPTPLAN) : COMPTA_COMPTE (voir l'en-tête).</summary>
internal sealed class LecteurPlanComptable : IRechercheEcran
{
    public string Procedure => "PROC_CPTPLAN";

    internal const string CritereStatut = "Statut", CritereDu = "Compte du", CritereAu = "Compte au", CritereNature = "Nature";
    internal const string ColNumero = "N° de compte", ColLibelle = "Libellé", ColNature = "Nature", ColSens = "Sens de saisie", ColCentralisable = "Centralisable",
                          ColPointable = "Pointable", ColTva = "Compte de TVA", ColReport = "Report à nouveau", ColPrive = "Accès limité", ColActif = "Actif",
                          ColNotes = "Bloc-notes";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereStatut, CritereDu, CritereAu, CritereNature];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        // cboStatutCompte_Click (:161-199) : « Actif », « En Sommeil », « Tous Statut ».
        switch ((recherche.Critere(CritereStatut) ?? "").Trim().ToLowerInvariant())
        {
            case "actif": f.Ajouter("c.CCPTE_DATE_SOMMEIL IS NULL"); break;
            case "en sommeil": f.Ajouter("c.CCPTE_DATE_SOMMEIL IS NOT NULL"); break;
        }
        // La fourchette de cmdRechercherCompte_Click (:284-385) : les numéros entre deux racines.
        if (recherche.Critere(CritereDu) is { Length: > 0 } du) f.Ajouter("c.CCPTE_NUMERO_COMPTE >= @du", ("@du", du.Trim()));
        if (recherche.Critere(CritereAu) is { Length: > 0 } au) f.Ajouter("c.CCPTE_NUMERO_COMPTE <= @au", ("@au", au.Trim() + "ZZZZZZZZ"));
        if (recherche.Critere(CritereNature) is { Length: > 0 } nature
            && ComptaGenerale.NaturesCompte.FirstOrDefault(n => n.Libelle.Equals(nature.Trim(), StringComparison.OrdinalIgnoreCase) || n.Code == nature.Trim()) is { Code: { } code })
            f.Ajouter("c.CCPTE_NATURE = @nature", ("@nature", code));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("c.CCPTE_NUMERO_COMPTE LIKE @texte OR c.CCPTE_LIBELLE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) c.CCPTE_NUMERO_COMPTE, c.CCPTE_LIBELLE, c.CCPTE_NATURE, c.CCPTE_SENS_SAISIE, c.CCPTE_CENTRALISABLE, c.CCPTE_POINTABLE,
                   c.CCPTE_DATE_SOMMEIL, c.CCPTE_BLOC_NOTES, c.CCPTE_REPORT_AUTO, c.CCPTE_PRIVE, t.ARTTV_COMPTE,
                   (SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE AS l WHERE l.CLECR_NUMERO_COMPTE = c.CCPTE_NUMERO_COMPTE) AS Ecritures,
                   COUNT(*) OVER () AS Total
            FROM v2.COMPTA_COMPTE AS c
            LEFT JOIN v2.ARTICLE_TVA AS t ON t.ARTTV_ID_ARTTV = c.CCPTE_ID_TVA
            WHERE 1 = 1 {f.EnSuite}
            ORDER BY c.CCPTE_NUMERO_COMPTE
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var numero = FormeLigne.Texte(r, "CCPTE_NUMERO_COMPTE").Trim();
        var nature = FormeLigne.Texte(r, "CCPTE_NATURE");
        var sommeil = FormeLigne.DateDe(r, "CCPTE_DATE_SOMMEIL");
        var ecritures = Convert.ToInt32(r["Ecritures"], CultureInfo.InvariantCulture);
        // ÉTAT : en sommeil -> AFaire ; actif sans écriture -> EnCours ; actif et mouvementé -> Validee.
        var etat = sommeil is not null ? "AFaire" : ecritures == 0 ? "EnCours" : "Validee";
        return new LigneLue(numero,
            FormeLigne.Joindre(FormeLigne.Texte(r, "CCPTE_LIBELLE"), ComptaGenerale.NatureCompte(nature), ComptaGenerale.Sens(FormeLigne.Texte(r, "CCPTE_SENS_SAISIE")),
                CriteresConsultation.Vrai(r, "CCPTE_POINTABLE") ? "pointable" : null,
                sommeil is { } s ? $"en sommeil depuis le {FormeLigne.Date(s)}" : null,
                ecritures == 0 ? "sans écriture" : $"{ecritures} écriture{(ecritures > 1 ? "s" : "")}"),
            ComptaGenerale.GroupeCompte(nature), etat, []) { Id = numero, Valeurs =
            [
                numero, FormeLigne.Texte(r, "CCPTE_LIBELLE"), ComptaGenerale.NatureCompte(nature), ComptaGenerale.Sens(FormeLigne.Texte(r, "CCPTE_SENS_SAISIE")),
                FormeLigne.Case(CriteresConsultation.Vrai(r, "CCPTE_CENTRALISABLE")), FormeLigne.Case(CriteresConsultation.Vrai(r, "CCPTE_POINTABLE")),
                FormeLigne.Texte(r, "ARTTV_COMPTE").Trim(), FormeLigne.Case(CriteresConsultation.Vrai(r, "CCPTE_REPORT_AUTO")),
                FormeLigne.Case(CriteresConsultation.Vrai(r, "CCPTE_PRIVE")), FormeLigne.Case(sommeil is null), FormeLigne.Texte(r, "CCPTE_BLOC_NOTES"),
            ] };
    }
}

/// <summary>« Journaux comptables » (PROC_COMPTA_JOURNAUX) : COMPTA_JOURNAL (voir l'en-tête).</summary>
internal sealed class LecteurJournauxComptables : IRechercheEcran
{
    public string Procedure => "PROC_COMPTA_JOURNAUX";

    internal const string CritereStatut = "Statut";
    internal const string ColCode = "Code", ColLibelle = "Libellé", ColNature = "Nature", ColContrepartie = "Compte de contrepartie", ColCompteur = "Compteur",
                          ColFavoris = "Comptes favoris", ColInterdits = "Comptes interdits", ColActif = "Actif";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereStatut];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        // cboStatut_Click (:7-48) : « Actif », « En sommeil », tous.
        switch ((recherche.Critere(CritereStatut) ?? "").Trim().ToLowerInvariant())
        {
            case "actif": f.Ajouter("j.CJOUR_DATE_SOMMEIL IS NULL"); break;
            case "en sommeil": f.Ajouter("j.CJOUR_DATE_SOMMEIL IS NOT NULL"); break;
        }
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("j.CJOUR_CODE_JOURNAL LIKE @texte OR j.CJOUR_LIBELLE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) j.CJOUR_CODE_JOURNAL, j.CJOUR_LIBELLE, j.CJOUR_NATURE, j.CJOUR_COMPTE_CONTREPARTIE, j.CJOUR_CODE_COMPTEUR,
                   j.CJOUR_LISTE_COMPTES_FAVORIS, j.CJOUR_LISTE_COMPTES_INTERDITS, j.CJOUR_DATE_SOMMEIL,
                   (SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE AS l WHERE l.CLECR_CODE_JOURNAL = j.CJOUR_CODE_JOURNAL) AS Ecritures,
                   COUNT(*) OVER () AS Total
            FROM v2.COMPTA_JOURNAL AS j WHERE 1 = 1 {f.EnSuite}
            ORDER BY j.CJOUR_CODE_JOURNAL
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var code = FormeLigne.Texte(r, "CJOUR_CODE_JOURNAL").Trim();
        var nature = FormeLigne.Texte(r, "CJOUR_NATURE");
        var sommeil = FormeLigne.DateDe(r, "CJOUR_DATE_SOMMEIL");
        var ecritures = Convert.ToInt32(r["Ecritures"], CultureInfo.InvariantCulture);
        var contrepartie = FormeLigne.Texte(r, "CJOUR_COMPTE_CONTREPARTIE").Trim();
        // ÉTAT : en sommeil -> AFaire ; actif sans écriture -> EnCours ; actif et mouvementé -> Validee.
        var etat = sommeil is not null ? "AFaire" : ecritures == 0 ? "EnCours" : "Validee";
        return new LigneLue(code,
            FormeLigne.Joindre(FormeLigne.Texte(r, "CJOUR_LIBELLE"), ComptaGenerale.NatureJournal(nature),
                contrepartie.Length > 0 ? $"contrepartie {contrepartie}" : null, $"compteur {FormeLigne.Texte(r, "CJOUR_CODE_COMPTEUR").Trim()}",
                sommeil is { } s ? $"en sommeil depuis le {FormeLigne.Date(s)}" : null,
                ecritures == 0 ? "sans écriture" : $"{ecritures} écriture{(ecritures > 1 ? "s" : "")}"),
            ComptaGenerale.GroupeJournal(nature), etat, []) { Id = code, Valeurs =
            [
                code, FormeLigne.Texte(r, "CJOUR_LIBELLE"), ComptaGenerale.NatureJournal(nature), contrepartie, FormeLigne.Texte(r, "CJOUR_CODE_COMPTEUR").Trim(),
                FormeLigne.Texte(r, "CJOUR_LISTE_COMPTES_FAVORIS"), FormeLigne.Texte(r, "CJOUR_LISTE_COMPTES_INTERDITS"), FormeLigne.Case(sommeil is null),
            ] };
    }
}

/// <summary>« Exercices comptables » (PROC_COMPTA_EXERCICE) : COMPTA_EXERCICE (voir l'en-tête).</summary>
internal sealed class LecteurExercicesComptables : IRechercheEcran
{
    public string Procedure => "PROC_COMPTA_EXERCICE";

    internal const string ColCode = "Code", ColLibelle = "Libellé", ColOuverture = "Date d'ouverture", ColCloture = "Date de clôture", ColEtat = "État";

    public IReadOnlyCollection<string> Criteres { get; } = [ColEtat];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (recherche.Critere(ColEtat) is { Length: > 0 } etat) f.Ajouter("e.CEXER_ETAT_COMPTABLE = @etat", ("@etat", etat.Trim()));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("e.CEXER_CODE_EXERCICE LIKE @texte OR e.CEXER_LIBELLE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) e.CEXER_CODE_EXERCICE, e.CEXER_LIBELLE, e.CEXER_DATE_OUVERTURE, e.CEXER_DATE_CLOTURE, e.CEXER_ETAT_COMPTABLE,
                   (SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE AS l WHERE l.CLECR_CODE_EXERCICE = e.CEXER_CODE_EXERCICE) AS Ecritures,
                   COUNT(*) OVER () AS Total
            FROM v2.COMPTA_EXERCICE AS e WHERE 1 = 1 {f.EnSuite}
            ORDER BY e.CEXER_DATE_OUVERTURE, e.CEXER_CODE_EXERCICE
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var code = FormeLigne.Texte(r, "CEXER_CODE_EXERCICE").Trim();
        var etatV2 = FormeLigne.Texte(r, "CEXER_ETAT_COMPTABLE").Trim();
        var ecritures = Convert.ToInt32(r["Ecritures"], CultureInfo.InvariantCulture);
        // ÉTAT : « Ouvert » -> AFaire ; « Pré-clôturé » -> EnCours ; « Clôturé » -> Validee (FrmComptaExercice1.frm:7-9).
        var etat = etatV2 == ComptaGenerale.Cloture ? "Validee" : etatV2 == ComptaGenerale.PreCloture ? "EnCours" : "AFaire";
        var ouverture = FormeLigne.DateDe(r, "CEXER_DATE_OUVERTURE");
        var cloture = FormeLigne.DateDe(r, "CEXER_DATE_CLOTURE");
        return new LigneLue(code,
            FormeLigne.Joindre(FormeLigne.Texte(r, "CEXER_LIBELLE"), $"du {FormeLigne.Date(ouverture)} au {FormeLigne.Date(cloture)}", etatV2.ToLower(ComptaGenerale.Francais),
                ecritures == 0 ? "sans écriture" : $"{ecritures} écriture{(ecritures > 1 ? "s" : "")}"),
            "Exercices", etat, []) { Id = code, Valeurs = [code, FormeLigne.Texte(r, "CEXER_LIBELLE"), FormeLigne.Date(ouverture), FormeLigne.Date(cloture), etatV2] };
    }
}

/// <summary>« Saisie des écritures » (PROC_COMPTA_ECRITURES) : les pièces des exercices ouverts ou pré-clôturés (voir l'en-tête).</summary>
internal sealed class LecteurEcrituresComptables : IRechercheEcran
{
    public string Procedure => "PROC_COMPTA_ECRITURES";

    internal const string CritereJournal = "Journal", CritereExercice = "Exercice", CriterePiece = "N° de pièce", CritereDu = "Du", CritereAu = "Au";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereJournal, CritereExercice, CriterePiece, CritereDu, CritereAu];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => PiecesAsync(baseGreffe, recherche, aujourdhui, plafond, Ligne, ct);

    /// <summary>Les pièces (une par ligne) : partagées avec « Pièces comptables » et « Import d'écritures » (lot 23, 11/12/2026).</summary>
    internal static async Task<LignesLues> PiecesAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond,
                                                       Func<SqlDataReader, LigneLue> ligne, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        // Form_Load (:1403-1504) : les exercices « Ouvert » ou « Pré-clôturé » ; par défaut celui du jour.
        f.Ajouter("e.CEXER_ETAT_COMPTABLE IN ('Ouvert', 'Pré-clôturé')");
        var exercice = recherche.Critere(CritereExercice) is { Length: > 0 } saisi ? ComptaGenerale.CodeSaisi(saisi)
                     : (await ComptaGenerale.ExerciceDuJourAsync(baseGreffe, aujourdhui, true, ct))?.Code;
        if (exercice is not null) f.Ajouter("l.CLECR_CODE_EXERCICE = @exercice", ("@exercice", exercice));
        if (recherche.Critere(CritereJournal) is { Length: > 0 } journal) f.Ajouter("l.CLECR_CODE_JOURNAL = @journal", ("@journal", ComptaGenerale.CodeSaisi(journal)));
        if (CriteresConsultation.Entier(recherche.Critere(CriterePiece)) is { } piece) f.Ajouter("l.CLECR_NUMERO_PIECE = @piece", ("@piece", piece));
        if (CriteresConsultation.Date(recherche.Critere(CritereDu)) is { } du) f.Ajouter("l.CLECR_DATE_COMPTABLE >= @du", ("@du", du.Date));
        if (CriteresConsultation.Date(recherche.Critere(CritereAu)) is { } au) f.Ajouter("l.CLECR_DATE_COMPTABLE < @au", ("@au", au.Date.AddDays(1)));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("l.CLECR_LIBELLE LIKE @texte OR l.CLECR_REFERENCE LIKE @texte OR l.CLECR_NUMERO_COMPTE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) l.CLECR_CODE_EXERCICE, l.CLECR_CODE_JOURNAL, l.CLECR_NUMERO_PIECE, j.CJOUR_NATURE, j.CJOUR_LIBELLE,
                   MIN(l.CLECR_DATE_COMPTABLE) AS Jour, COUNT(*) AS Lignes, SUM(ISNULL(l.CLECR_DEBIT, 0)) AS Debit, SUM(ISNULL(l.CLECR_CREDIT, 0)) AS Credit,
                   MIN(l.CLECR_LIBELLE) AS Libelle, MIN(CONVERT(int, l.CLECR_MODIFIABLE)) AS Modifiable,
                   COUNT(*) OVER () AS Total
            FROM v2.COMPTA_LIGNE_ECRITURE AS l
            INNER JOIN v2.COMPTA_JOURNAL AS j ON j.CJOUR_CODE_JOURNAL = l.CLECR_CODE_JOURNAL
            INNER JOIN v2.COMPTA_EXERCICE AS e ON e.CEXER_CODE_EXERCICE = l.CLECR_CODE_EXERCICE
            WHERE 1 = 1 {f.EnSuite}
            GROUP BY l.CLECR_CODE_EXERCICE, l.CLECR_CODE_JOURNAL, l.CLECR_NUMERO_PIECE, j.CJOUR_NATURE, j.CJOUR_LIBELLE
            ORDER BY MIN(l.CLECR_DATE_COMPTABLE) DESC, l.CLECR_CODE_JOURNAL, l.CLECR_NUMERO_PIECE DESC
            """, ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    internal static LigneLue Ligne(SqlDataReader r)
    {
        var journal = FormeLigne.Texte(r, "CLECR_CODE_JOURNAL").Trim();
        var exercice = FormeLigne.Texte(r, "CLECR_CODE_EXERCICE").Trim();
        var piece = Convert.ToInt32(r["CLECR_NUMERO_PIECE"], CultureInfo.InvariantCulture);
        var debit = CriteresConsultation.Decimal(r, "Debit") ?? 0m;
        var credit = CriteresConsultation.Decimal(r, "Credit") ?? 0m;
        var lignes = Convert.ToInt32(r["Lignes"], CultureInfo.InvariantCulture);
        var modifiable = Convert.ToInt32(r["Modifiable"], CultureInfo.InvariantCulture) == 1;
        // ÉTAT : une pièce enregistrée a franchi ses deux étapes (la pièce, les lignes) -> Validee ; non équilibrée (une anomalie de la base) -> la
        // ligne est rouge.
        return new LigneLue($"Pièce n° {piece} · {journal}",
            FormeLigne.Joindre(FormeLigne.Date(FormeLigne.DateDe(r, "Jour")), FormeLigne.Texte(r, "Libelle"), $"{lignes} ligne{(lignes > 1 ? "s" : "")}",
                $"débit {ComptaGenerale.Euros(debit)}", $"crédit {ComptaGenerale.Euros(credit)}", $"exercice {exercice}", modifiable ? "modifiable" : "figée"),
            ComptaGenerale.GroupeJournal(FormeLigne.Texte(r, "CJOUR_NATURE")), "Validee", [0, 1])
        {
            Id = $"{exercice}|{journal}|{piece}",
            Erreur = decimal.Round(debit - credit, 2) != 0 ? $"La pièce n°{piece} ne semble pas équilibrée." : null,
            Saisies = new Dictionary<string, string>
            {
                [GesteEcran.Cle(EcrivainEcrituresComptables.SectionPiece, EcrivainEcrituresComptables.ChampJournal)] = journal,
                [GesteEcran.Cle(EcrivainEcrituresComptables.SectionPiece, EcrivainEcrituresComptables.ChampExercice)] = exercice,
            },
        };
    }
}

/// <summary>« Passage en comptabilité » (PROC_PASSAGE_COMPTA) : les remis non comptabilisés (voir l'en-tête).</summary>
internal sealed class LecteurPassageEnCompta : IRechercheEcran
{
    public string Procedure => "PROC_PASSAGE_COMPTA";

    internal const string CritereAu = "Encaissé au plus tard le", CritereBanque = "Banque";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereAu, CritereBanque];

    /// <summary>Un remis de la liste (m_RemplirLsv :186-300) : partagé avec l'écrivain, qui le relit sous verrou.</summary>
    internal sealed record Remis(int Numero, int Nombre, decimal Montant, string Mode, string Type, bool Groupe, DateTime DateMax, int Banques,
        string? BanqueNom, string? Compte, int Modes);

    /// <summary>La requête de m_RemplirLsv, regroupée par remis, avec le nombre de banques et de modes du remis (ses deux contrôles).</summary>
    internal const string Requete = """
        SELECT e.ENCMT_REMIS AS NoRemis, COUNT(e.ENCMT_ID_ENCMT) AS NbEcriture, SUM(e.ENCMT_MONTANT) AS Montant, MIN(e.ENCMT_MODE_PAIEMENT) AS ModeP,
               CONVERT(bit, MAX(CONVERT(int, ISNULL(mp.R_MODEPAIEME_GROUPE, 0)))) AS Groupe, MAX(e.ENCMT_DATE_ENCAISSEMENT) AS DateMax, MIN(mp.R_MODEPAIEME_TYPE) AS TypeMode,
               COUNT(DISTINCT e.ENCMT_MODE_PAIEMENT) AS Modes,
               (SELECT COUNT(DISTINCT b.BANQU_NOM) FROM v2.BANQUE AS b INNER JOIN v2.ENCAISSEMENT AS x ON x.ENCMT_ID_BANQU = b.BANQU_ID_BANQU
                WHERE x.ENCMT_REMIS = e.ENCMT_REMIS) AS Banques,
               (SELECT TOP (1) b.BANQU_NOM FROM v2.BANQUE AS b INNER JOIN v2.ENCAISSEMENT AS x ON x.ENCMT_ID_BANQU = b.BANQU_ID_BANQU
                WHERE x.ENCMT_REMIS = e.ENCMT_REMIS) AS BanqueNom,
               (SELECT TOP (1) b.BANQU_COMPTE FROM v2.BANQUE AS b INNER JOIN v2.ENCAISSEMENT AS x ON x.ENCMT_ID_BANQU = b.BANQU_ID_BANQU
                WHERE x.ENCMT_REMIS = e.ENCMT_REMIS) AS Compte,
               COUNT(*) OVER () AS Total
        FROM v2.ENCAISSEMENT AS e
        INNER JOIN v2.MODE_PAIEMENT AS mp ON e.ENCMT_MODE_PAIEMENT = mp.R_MODEPAIEME_VALEUR
        WHERE e.ENCMT_DATE_ENCAISSEMENT <= @au AND e.ENCMT_REMIS IS NOT NULL AND e.ENCMT_DATE_COMPTABILISATION IS NULL /*filtres*/
        GROUP BY e.ENCMT_REMIS
        """;

    internal static Remis LireRemis(SqlDataReader r) => new(Convert.ToInt32(r["NoRemis"], CultureInfo.InvariantCulture),
        Convert.ToInt32(r["NbEcriture"], CultureInfo.InvariantCulture), CriteresConsultation.Decimal(r, "Montant") ?? 0m, FormeLigne.Texte(r, "ModeP").Trim(),
        FormeLigne.Texte(r, "TypeMode").Trim(), CriteresConsultation.Vrai(r, "Groupe"), r.GetDateTime(r.GetOrdinal("DateMax")),
        Convert.ToInt32(r["Banques"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "BanqueNom") is { Length: > 0 } n ? n : null,
        FormeLigne.Texte(r, "Compte").Trim() is { Length: > 0 } c ? c : null, Convert.ToInt32(r["Modes"], CultureInfo.InvariantCulture));

    /// <summary>L'anomalie qui empêche RIG v2 de lister le remis (m_RemplirLsv :206-260), au mot près ; null sinon.</summary>
    internal static string? Anomalie(Remis m) =>
        m.Banques > 1 ? "Une erreur bloquante s'est produite, impossible de continuer."
        : m.Banques == 0 ? $"Incohérence détectée sur le remis {m.Numero} : banque associée invalide. Traitement interrompu."
        : m.Modes > 1 ? $"Le remis {m.Numero} est constitué de plusieurs mode de paiement." : null;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        var au = CriteresConsultation.Date(recherche.Critere(CritereAu)) ?? aujourdhui;
        if (recherche.Critere(CritereBanque) is { Length: > 0 } banque)
            f.Ajouter("EXISTS (SELECT 1 FROM v2.BANQUE AS b WHERE b.BANQU_ID_BANQU = e.ENCMT_ID_BANQU AND (b.BANQU_CODE = @banque OR b.BANQU_NOM LIKE @banqueNom))",
                ("@banque", banque.Trim()), ("@banqueNom", FormeLigne.Contient(banque)));
        if (CriteresConsultation.Entier(recherche.Texte) is { } numero) f.Ajouter("e.ENCMT_REMIS = @numero", ("@numero", numero));
        return LectureEcran.LireAsync(baseGreffe, $"SELECT TOP (@plafond) * FROM ({Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal)}) AS t ORDER BY t.NoRemis",
            Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@au", au.Date.AddDays(1).AddSeconds(-1))));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var m = LireRemis(r);
        // ÉTAT : tout remis listé est à transférer -> AFaire ; une anomalie de RIG v2 met la ligne en rouge (elle ne se coche pas).
        return new LigneLue($"Remis n° {m.Numero}",
            FormeLigne.Joindre(m.BanqueNom is { } b ? $"banque {b}" : "sans banque", m.Compte is { } c ? $"compte {c}" : null,
                $"{m.Nombre} encaissement{(m.Nombre > 1 ? "s" : "")}", ComptaGenerale.Euros(m.Montant), $"mode {m.Mode}", m.Groupe ? "groupé" : null,
                $"le {FormeLigne.Date(m.DateMax)}"),
            GroupesEncaissement.DuType(m.Type), "AFaire", [])
        {
            Id = m.Numero.ToString(CultureInfo.InvariantCulture), Erreur = Anomalie(m),
        };
    }
}

/// <summary>« Rapprochement bancaire » (PROC_ETAT_RAPPROCHEMENT) : les écritures d'un compte de classe 5 (voir l'en-tête).</summary>
internal sealed class LecteurRapprochementBancaire : IRechercheEcran
{
    public string Procedure => "PROC_ETAT_RAPPROCHEMENT";

    /// <summary>Le groupe unique des écritures d'un rapprochement (voir Ligne).</summary>
    internal const string Groupe = "Écritures bancaires";

    internal const string CritereCompte = "Compte de banque", CritereExercice = "Exercice", CriterePointage = "Écritures";
    internal const string NonPointees = "Non pointées", Pointees = "Pointées", Toutes = "Toutes";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereCompte, CritereExercice, CriterePointage];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    /// <summary>Le compte par défaut : le premier compte de classe 5 du plan (Form_Load :690-715, ORDER BY numéro).</summary>
    internal static async Task<string?> PremierCompteAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, "SELECT TOP (1) CCPTE_NUMERO_COMPTE FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE LIKE '5%' AND CCPTE_POINTABLE = 1 ORDER BY CCPTE_NUMERO_COMPTE", ct);
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : null;
    }

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var compte = recherche.Critere(CritereCompte) is { Length: > 0 } c ? ComptaGenerale.CodeSaisi(c) : await PremierCompteAsync(baseGreffe, ct);
        // L'exercice : ouvert et commencé (Form_Load :716-760, « ORDER BY CEXER_DATE_OUVERTURE » : le dernier commencé).
        string? exercice = null;
        if (recherche.Critere(CritereExercice) is { Length: > 0 } e) exercice = ComptaGenerale.CodeSaisi(e);
        else
            foreach (var x in (await ComptaGenerale.ExercicesAsync(baseGreffe, ct)).OrderBy(x => x.Ouverture))
                if (x.Etat == ComptaGenerale.Ouvert && x.Ouverture <= aujourdhui) exercice = x.Code;
        if (compte is null || exercice is null) return new LignesLues([], 0);
        var f = new FiltresRecherche();
        switch ((recherche.Critere(CriterePointage) ?? NonPointees).Trim())
        {
            case Pointees: f.Ajouter("l.CLECR_REFERENCE_POINTAGE IS NOT NULL"); break;
            case Toutes: break;
            default: f.Ajouter("l.CLECR_REFERENCE_POINTAGE IS NULL"); break;
        }
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("l.CLECR_LIBELLE LIKE @texte OR l.CLECR_REFERENCE LIKE @texte OR l.CLECR_REFERENCE_POINTAGE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) l.CLECR_ID_LIGNE_ECRITURE, l.CLECR_DATE_COMPTABLE, l.CLECR_REFERENCE, l.CLECR_LIBELLE, l.CLECR_DEBIT, l.CLECR_CREDIT,
                   l.CLECR_REFERENCE_POINTAGE, l.CLECR_DATE_POINTAGE, l.CLECR_NUMERO_PIECE, l.CLECR_CODE_JOURNAL, COUNT(*) OVER () AS Total
            FROM v2.COMPTA_LIGNE_ECRITURE AS l
            WHERE l.CLECR_NUMERO_COMPTE = @compte AND l.CLECR_CODE_EXERCICE = @exercice {f.EnSuite}
            ORDER BY l.CLECR_DATE_COMPTABLE, l.CLECR_NUMERO_PIECE, l.CLECR_LIBELLE
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@compte", compte), new SqlParameter("@exercice", exercice)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var debit = CriteresConsultation.Decimal(r, "CLECR_DEBIT") ?? 0m;
        var credit = CriteresConsultation.Decimal(r, "CLECR_CREDIT") ?? 0m;
        var reference = FormeLigne.Texte(r, "CLECR_REFERENCE_POINTAGE");
        // ÉTAT : non pointée -> AFaire ; pointée (CLECR_REFERENCE_POINTAGE) -> Validee. UN seul groupe : le socle envoie un geste par groupe de
        // lignes cochées (useGesteEnLot), et un pointage de débits et de crédits ensemble doit partir du même solde de relevé
        // (frmComptaRapproch.frm RafraichitMontantDuBas :836-925) -- deux groupes « Débits » / « Crédits » le calculaient deux fois (capture
        // du lot 23 du 11/12/2026 : 750,00 € C au lieu de 850,00 € C).
        return new LigneLue($"Pièce n° {r["CLECR_NUMERO_PIECE"]} · {FormeLigne.Texte(r, "CLECR_CODE_JOURNAL").Trim()}",
            FormeLigne.Joindre(FormeLigne.Date(FormeLigne.DateDe(r, "CLECR_DATE_COMPTABLE")), FormeLigne.Texte(r, "CLECR_LIBELLE"),
                FormeLigne.Texte(r, "CLECR_REFERENCE") is { Length: > 0 } rf ? rf : null,
                debit != 0 ? $"débit {ComptaGenerale.Euros(debit)}" : $"crédit {ComptaGenerale.Euros(credit)}",
                reference.Length > 0 ? $"pointée le {FormeLigne.Date(FormeLigne.DateDe(r, "CLECR_DATE_POINTAGE"))} ({reference})" : "non pointée"),
            LecteurRapprochementBancaire.Groupe, reference.Length > 0 ? "Validee" : "AFaire", [])
        { Id = Convert.ToInt64(r["CLECR_ID_LIGNE_ECRITURE"], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) };
    }
}

/// <summary>« Clôture des journaux » (PROC_CLOTJOURNAUX) : les mois de chaque journal actif qui ont des écritures modifiables (voir l'en-tête).</summary>
internal sealed class LecteurClotureJournaux : IRechercheEcran
{
    public string Procedure => "PROC_CLOTJOURNAUX";

    internal const string CritereExercice = "Exercice", CritereJournal = "Journal";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereExercice, CritereJournal];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var exercice = recherche.Critere(CritereExercice) is { Length: > 0 } saisi ? await ComptaGenerale.ExerciceAsync(baseGreffe, saisi, ct)
                     : await ComptaGenerale.ExerciceDuJourAsync(baseGreffe, aujourdhui, true, ct);
        if (exercice is null || exercice.Etat == ComptaGenerale.Cloture) return new LignesLues([], 0);
        var f = new FiltresRecherche();
        if (recherche.Critere(CritereJournal) is { Length: > 0 } journal) f.Ajouter("j.CJOUR_CODE_JOURNAL = @journal", ("@journal", ComptaGenerale.CodeSaisi(journal)));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("j.CJOUR_CODE_JOURNAL LIKE @texte OR j.CJOUR_LIBELLE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) j.CJOUR_CODE_JOURNAL, j.CJOUR_LIBELLE, j.CJOUR_NATURE, YEAR(l.CLECR_DATE_COMPTABLE) AS Annee, MONTH(l.CLECR_DATE_COMPTABLE) AS Mois,
                   COUNT(*) AS NbEcritures, COUNT(*) OVER () AS Total
            FROM v2.COMPTA_LIGNE_ECRITURE AS l
            INNER JOIN v2.COMPTA_JOURNAL AS j ON j.CJOUR_CODE_JOURNAL = l.CLECR_CODE_JOURNAL
            WHERE j.CJOUR_DATE_SOMMEIL IS NULL AND l.CLECR_MODIFIABLE = 1 AND l.CLECR_DATE_COMPTABLE >= @du AND l.CLECR_DATE_COMPTABLE <= @au {f.EnSuite}
            GROUP BY j.CJOUR_CODE_JOURNAL, j.CJOUR_LIBELLE, j.CJOUR_NATURE, YEAR(l.CLECR_DATE_COMPTABLE), MONTH(l.CLECR_DATE_COMPTABLE)
            ORDER BY j.CJOUR_CODE_JOURNAL, YEAR(l.CLECR_DATE_COMPTABLE), MONTH(l.CLECR_DATE_COMPTABLE)
            """, r => Ligne(r, exercice), ct, f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@du", exercice.Ouverture),
                new SqlParameter("@au", exercice.Cloture ?? DateTime.MaxValue)));
    }

    private static LigneLue Ligne(SqlDataReader r, ComptaGenerale.Exercice exercice)
    {
        var journal = FormeLigne.Texte(r, "CJOUR_CODE_JOURNAL").Trim();
        var mois = new DateTime(Convert.ToInt32(r["Annee"], CultureInfo.InvariantCulture), Convert.ToInt32(r["Mois"], CultureInfo.InvariantCulture), 1);
        var n = Convert.ToInt32(r["NbEcritures"], CultureInfo.InvariantCulture);
        // ÉTAT : un mois listé a des écritures modifiables -> AFaire (clôturé, il quitte la liste comme dans RIG v2).
        return new LigneLue($"{journal} · {ComptaGenerale.Mois(mois)}",
            FormeLigne.Joindre(FormeLigne.Texte(r, "CJOUR_LIBELLE"), $"{n} écriture{(n > 1 ? "s" : "")} modifiable{(n > 1 ? "s" : "")}", $"exercice {exercice.Code}"),
            ComptaGenerale.GroupeJournal(FormeLigne.Texte(r, "CJOUR_NATURE")), "AFaire", [])
        { Id = $"{journal}|{mois:yyyy-MM}" };
    }
}

/// <summary>« Éditions comptables » (PROC_COMPTA_EDIT) : la balance des comptes de l'exercice et de la période (voir l'en-tête).</summary>
internal sealed class LecteurEditionsComptables : IRechercheEcran
{
    public string Procedure => "PROC_COMPTA_EDIT";

    internal const string ParamEdition = "Édition", ParamExercice = "Exercice", ParamDu = "Du", ParamAu = "Au", ParamJournaux = "Journaux", ParamComptes = "Comptes";
    internal const string Journal = "Journal des écritures", GrandLivre = "Grand livre", Balance = "Balance générale";

    public IReadOnlyCollection<string> Criteres { get; } = [ParamEdition, ParamExercice, ParamDu, ParamAu, ParamJournaux, ParamComptes];

    /// <summary>Les critères d'une édition, relus par l'écrivain : l'exercice (par défaut celui du jour), la période (par défaut l'exercice), les
    /// journaux et les racines de comptes (vides : tous).</summary>
    internal sealed record Criteres_(ComptaGenerale.Exercice Exercice, DateTime Du, DateTime Au, string[] Journaux, string[] Comptes);

    internal static (Criteres_? Lus, string? Refus, string? Champ) CriteresDe(IReadOnlyList<ComptaGenerale.Exercice> exercices, Func<string, string?> valeur, DateTime aujourdhui)
    {
        var exercice = valeur(ParamExercice) is { Length: > 0 } saisi
            ? exercices.FirstOrDefault(e => e.Code.Equals(ComptaGenerale.CodeSaisi(saisi), StringComparison.OrdinalIgnoreCase))
            : ComptaGenerale.ExerciceDuJour(exercices, aujourdhui, true);
        if (exercice is null) return (null, "Aucun exercice ne correspond à votre choix.", ParamExercice);
        var du = CriteresConsultation.Date(valeur(ParamDu)) ?? exercice.Ouverture.Date;
        var au = CriteresConsultation.Date(valeur(ParamAu)) ?? (exercice.Cloture ?? aujourdhui).Date;
        if (au < du) return (null, "La date de fin est antérieure à la date de début.", ParamAu);
        static string[] Liste(string? s) => [.. (s ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        return (new Criteres_(exercice, du, au, Liste(valeur(ParamJournaux)), Liste(valeur(ParamComptes))), null, null);
    }

    /// <summary>Le filtre des lignes d'écriture d'une édition (frmComptaEdition.frm : l'exercice, la période « BETWEEN », les journaux ou les comptes
    /// cochés ; la balance et le grand livre écartent le journal CLOTURE, :1488).</summary>
    internal static FiltresRecherche Filtre(Criteres_ c, bool sansCloture)
    {
        var f = new FiltresRecherche();
        f.Ajouter("l.CLECR_CODE_EXERCICE = @exercice", ("@exercice", c.Exercice.Code));
        f.Ajouter("l.CLECR_DATE_COMPTABLE >= @du AND l.CLECR_DATE_COMPTABLE < @auExclu", ("@du", c.Du), ("@auExclu", c.Au.AddDays(1)));
        if (sansCloture) f.Ajouter("l.CLECR_CODE_JOURNAL <> 'CLOTURE'");
        if (c.Journaux.Length > 0)
            f.Ajouter($"l.CLECR_CODE_JOURNAL IN ({string.Join(", ", c.Journaux.Select((_, i) => $"@j{i}"))})", [.. c.Journaux.Select((j, i) => ($"@j{i}", (object?)j))]);
        if (c.Comptes.Length > 0)
            f.Ajouter(string.Join(" OR ", c.Comptes.Select((_, i) => $"l.CLECR_NUMERO_COMPTE LIKE @c{i}")), [.. c.Comptes.Select((x, i) => ($"@c{i}", (object?)(x + "%")))]);
        return f;
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (c, _, _) = CriteresDe(await ComptaGenerale.ExercicesAsync(baseGreffe, ct), recherche.Critere, aujourdhui);
        if (c is null) return new LignesLues([], 0);
        var f = Filtre(c, sansCloture: true);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("l.CLECR_NUMERO_COMPTE LIKE @texte OR cp.CCPTE_LIBELLE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) l.CLECR_NUMERO_COMPTE, MIN(cp.CCPTE_LIBELLE) AS Libelle, SUM(ISNULL(l.CLECR_DEBIT, 0)) AS Debit, SUM(ISNULL(l.CLECR_CREDIT, 0)) AS Credit,
                   COUNT(*) AS Lignes, COUNT(*) OVER () AS Total
            FROM v2.COMPTA_LIGNE_ECRITURE AS l
            INNER JOIN v2.COMPTA_COMPTE AS cp ON cp.CCPTE_NUMERO_COMPTE = l.CLECR_NUMERO_COMPTE
            WHERE 1 = 1 {f.EnSuite}
            GROUP BY l.CLECR_NUMERO_COMPTE
            ORDER BY l.CLECR_NUMERO_COMPTE
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var compte = FormeLigne.Texte(r, "CLECR_NUMERO_COMPTE").Trim();
        var debit = CriteresConsultation.Decimal(r, "Debit") ?? 0m;
        var credit = CriteresConsultation.Decimal(r, "Credit") ?? 0m;
        var solde = debit - credit;
        var classe = compte.Length > 0 && compte[0] is >= '1' and <= '7' ? $"Classe {compte[0]}" : "Autres classes";
        // ÉTAT : solde nul -> Validee « Soldé » ; créditeur -> EnCours ; débiteur -> AFaire.
        var etat = solde == 0 ? "Validee" : solde < 0 ? "EnCours" : "AFaire";
        return new LigneLue(compte,
            FormeLigne.Joindre(FormeLigne.Texte(r, "Libelle"), $"débit {ComptaGenerale.Euros(debit)}", $"crédit {ComptaGenerale.Euros(credit)}",
                solde == 0 ? "soldé" : solde > 0 ? $"solde débiteur {ComptaGenerale.Euros(solde)}" : $"solde créditeur {ComptaGenerale.Euros(-solde)}"),
            classe, etat, [])
        { Id = compte, Valeurs = [compte, FormeLigne.Texte(r, "Libelle"), ComptaGenerale.Montant(debit), ComptaGenerale.Montant(credit), ComptaGenerale.Montant(solde)] };
    }
}

/// <summary>« Édition de TVA » (PROC_JTVA) : l'état mensuel de TVA d'une comptabilité de trésorerie (voir l'en-tête et EcrivainTvaExpresso.cs).</summary>
internal sealed class LecteurTvaMensuelle : IRechercheEcran
{
    public string Procedure => "PROC_JTVA";

    internal const string ParamMois = "Mois";
    /// <summary>Le seul groupe de l'état : RIG v2 (Expresso_TVAEtat.rpt) ne regroupe pas les comptes.</summary>
    internal const string Groupe = "Comptes de TVA";
    internal const string ColCompte = "Compte", ColLibelle = "Libellé", ColDebit = "Débit", ColCredit = "Crédit", ColMois = "Mois de TVA";

    public IReadOnlyCollection<string> Criteres { get; } = [ParamMois];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var lecture = new LectureTva((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p));
        var etat = await lecture.CalculerAsync(recherche.Critere(ParamMois), aujourdhui, ct);
        if (etat.Exercice is null) return new LignesLues([], 0);
        var lignes = etat.Lignes.Take(plafond).Select(l => new LigneLue(l.Compte,
            FormeLigne.Joindre(l.Libelle, l.Debit != 0 ? $"débit {ComptaGenerale.Euros(l.Debit)}" : null, l.Credit != 0 ? $"crédit {ComptaGenerale.Euros(l.Credit)}" : null,
                etat.MoisTva, l.Resultat ? "avec le résultat de la gestion commerciale" : null),
            Groupe, etat.Validee ? "Validee" : "AFaire", [])
        {
            Id = l.Compte, Valeurs = [l.Compte, l.Libelle, ComptaGenerale.Montant(l.Debit), ComptaGenerale.Montant(l.Credit), etat.MoisTva],
        }).ToList();
        return new LignesLues(lignes, etat.Lignes.Count);
    }
}

/// <summary>
/// Le calcul de l'état mensuel de TVA, partagé par le lecteur (hors transaction) et l'écrivain (dans la transaction du geste) : frmComptaEdition.frm,
/// m_ImprTVA (:1542-1975) et m_TVACrystal (:2207-2358) ; le mois (DtpPeriode, Form_Load :1030-1036 : le mois qui suit la dernière TVA validée, sinon
/// le jour) ; l'exercice ouvert ou pré-clôturé du mois (m_RetournerCodeExoChoisi, ModGeneral.bas) ; les comptes 4456 et 4457 (hors compte de TVA en
/// attente d'une SELARL), débit et crédit du début de l'exercice à la fin du mois ; en brouillon, le résultat de la gestion commerciale déjà calculé
/// pour ce mois (PARAMETRE_FACTURATION « Tmmaaaan », RecupResultatTVA, ModGestionTva.bas:1-90 ; RecupCompteTVA :1020-1036 pour un autre taux).
/// </summary>
internal sealed class LectureTva(Func<string, SqlParameter[], Task<SqlDataReader>> lire)
{
    internal sealed record Ligne(string Compte, string Libelle, decimal Debit, decimal Credit, bool Resultat);

    internal sealed record Etat(DateTime Mois, string MoisTva, ComptaGenerale.Exercice? Exercice, bool Validee, bool AvecResultat, List<Ligne> Lignes,
                                string TypeCompta, string CompteAttente);

    private async Task<List<string[]>> LignesAsync(string sql, params SqlParameter[] p)
    {
        var lus = new List<string[]>();
        await using var r = await lire(sql, p);
        while (await r.ReadAsync())
        {
            var v = new string[r.FieldCount];
            for (var i = 0; i < v.Length; i++) v[i] = r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture) ?? "";
            lus.Add(v);
        }
        return lus;
    }

    internal async Task<string> ParametreAsync(string colonne)
        => (await LignesAsync("SELECT TOP (1) CONVERT(varchar(255), Valeur) FROM soc.ParametreGreffe WHERE Colonne = @c", new SqlParameter("@c", colonne)))
           .FirstOrDefault()?[0].Trim() ?? "";

    /// <summary>Le mois saisi (« 12/2026 », « 01/12/2026 », « décembre 2026 ») ; null si vide ou illisible.</summary>
    internal static DateTime? MoisSaisi(string? saisi)
    {
        var t = (saisi ?? "").Trim();
        if (t.Length == 0) return null;
        if (CriteresConsultation.Date(t) is { } d) return new DateTime(d.Year, d.Month, 1);
        foreach (var format in new[] { "MM/yyyy", "M/yyyy", "MMMM yyyy", "yyyy-MM" })
            if (DateTime.TryParseExact(t, format, ComptaGenerale.Francais, DateTimeStyles.None, out var m)) return new DateTime(m.Year, m.Month, 1);
        return null;
    }

    /// <summary>Le mois qui suit la dernière TVA validée, sinon celui du jour (Form_Load :1030-1036).</summary>
    internal async Task<DateTime> MoisParDefautAsync(DateTime aujourdhui)
    {
        if ((await LignesAsync("SELECT OBJECT_ID(N'v2.PARAMETRE_FACTURATION')"))[0][0].Length == 0) return new DateTime(aujourdhui.Year, aujourdhui.Month, 1);
        var t = (await LignesAsync("SELECT TOP (1) PMFCT_IDENTIFIANT FROM v2.PARAMETRE_FACTURATION WHERE PMFCT_VALEUR = 'Validée' ORDER BY PMFCT_ID_PMFCT DESC")).FirstOrDefault()?[0].Trim() ?? "";
        return t.Length >= 7 && int.TryParse(t.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var mois) && mois is >= 1 and <= 12
               && int.TryParse(t.AsSpan(3, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var annee)
            ? new DateTime(annee, mois, 1).AddMonths(1) : new DateTime(aujourdhui.Year, aujourdhui.Month, 1);
    }

    /// <summary>La période validée (PeriodeValidee, FrmEditionTVA.frm : « Tmmaaaa% » et « Validée »).</summary>
    internal async Task<bool> ValideeAsync(DateTime mois)
        => (await LignesAsync("SELECT OBJECT_ID(N'v2.PARAMETRE_FACTURATION')"))[0][0].Length > 0
           && (await LignesAsync("SELECT COUNT(*) FROM v2.PARAMETRE_FACTURATION WHERE PMFCT_IDENTIFIANT LIKE @t AND PMFCT_VALEUR = 'Validée'",
                   new SqlParameter("@t", $"T{mois:MMyyyy}%")))[0][0] != "0";

    internal async Task<Etat> CalculerAsync(string? moisSaisi, DateTime aujourdhui, CancellationToken ct)
    {
        var mois = MoisSaisi(moisSaisi) ?? await MoisParDefautAsync(aujourdhui);
        var (_, fin) = ComptaGenerale.BornesMois(mois);
        var moisTva = mois.ToString("MMMM yyyy", ComptaGenerale.Francais).ToUpper(ComptaGenerale.Francais);
        var typeCompta = await ParametreAsync("GRPAR_COMPTA_TYPE_COMPTA");
        var attente = await ParametreAsync("GRPAR_COMPTA_TVA_ATTENTE");
        // m_RetournerCodeExoChoisi(DtpPeriode, True) : l'exercice ouvert ou pré-clôturé qui contient le jour choisi (le 1er du mois).
        var exo = (await LignesAsync("""
            SELECT TOP (1) CEXER_CODE_EXERCICE, CEXER_LIBELLE, CONVERT(varchar(30), CEXER_DATE_OUVERTURE, 126), CONVERT(varchar(30), CEXER_DATE_CLOTURE, 126), CEXER_ETAT_COMPTABLE
            FROM v2.COMPTA_EXERCICE WHERE CEXER_DATE_OUVERTURE <= @d AND CEXER_DATE_CLOTURE >= @d AND CEXER_ETAT_COMPTABLE IN ('Ouvert', 'Pré-clôturé')
            ORDER BY CEXER_CODE_EXERCICE
            """, new SqlParameter("@d", mois))).FirstOrDefault();
        var validee = await ValideeAsync(mois);
        if (exo is null) return new Etat(mois, moisTva, null, validee, false, [], typeCompta, attente);
        var exercice = new ComptaGenerale.Exercice(exo[0].Trim(), exo[1], DateTime.Parse(exo[2], CultureInfo.InvariantCulture),
            exo[3].Length > 0 ? DateTime.Parse(exo[3], CultureInfo.InvariantCulture) : null, exo[4].Trim());
        var sansAttente = typeCompta == "SELARL" && attente.Length > 0;
        var comptes = await LignesAsync($"""
            SELECT c.CCPTE_NUMERO_COMPTE, MIN(c.CCPTE_LIBELLE),
                   ISNULL((SELECT SUM(ISNULL(l.CLECR_DEBIT, 0)) FROM v2.COMPTA_LIGNE_ECRITURE AS l WHERE l.CLECR_NUMERO_COMPTE = c.CCPTE_NUMERO_COMPTE
                           AND l.CLECR_DATE_COMPTABLE BETWEEN @du AND @au), 0),
                   ISNULL((SELECT SUM(ISNULL(l.CLECR_CREDIT, 0)) FROM v2.COMPTA_LIGNE_ECRITURE AS l WHERE l.CLECR_NUMERO_COMPTE = c.CCPTE_NUMERO_COMPTE
                           AND l.CLECR_DATE_COMPTABLE BETWEEN @du AND @au), 0)
            FROM v2.COMPTA_COMPTE AS c
            WHERE (c.CCPTE_NUMERO_COMPTE LIKE '4456%' OR c.CCPTE_NUMERO_COMPTE LIKE '4457%'){(sansAttente ? " AND c.CCPTE_NUMERO_COMPTE <> @attente" : "")}
            GROUP BY c.CCPTE_NUMERO_COMPTE ORDER BY c.CCPTE_NUMERO_COMPTE
            """, new SqlParameter("@du", exercice.Ouverture.Date), new SqlParameter("@au", fin.AddDays(1).AddSeconds(-1)), new SqlParameter("@attente", attente));
        // Le résultat de la gestion commerciale d'un brouillon déjà fait, tant que le mois n'est pas validé (RecupResultatTVA).
        var resultats = new Dictionary<string, decimal>(StringComparer.Ordinal);
        if (!validee && (await LignesAsync("SELECT OBJECT_ID(N'v2.PARAMETRE_FACTURATION')"))[0][0].Length > 0)
        {
            var colonnes = new Dictionary<char, string> { ['1'] = "GRPAR_COMPTA_TVA_186", ['2'] = "GRPAR_COMPTA_TVA_196", ['3'] = "GRPAR_COMPTA_TVA_206", ['4'] = "GRPAR_COMPTA_TVA_20" };
            foreach (var r in await LignesAsync("SELECT PMFCT_IDENTIFIANT, PMFCT_VALEUR FROM v2.PARAMETRE_FACTURATION WHERE PMFCT_IDENTIFIANT LIKE @t ORDER BY PMFCT_IDENTIFIANT",
                         new SqlParameter("@t", $"T{mois:MMyyyy}%")))
            {
                var parts = r[1].Split('/');
                if (parts.Length < 6 || !decimal.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var tva)) continue;
                var fin_ = r[0].Trim().Length > 0 ? r[0].Trim()[^1] : ' ';
                string compte;
                if (colonnes.TryGetValue(fin_, out var col)) compte = await ParametreAsync(col);
                else if (parts.Length > 6 && decimal.TryParse(parts[6], NumberStyles.Number, CultureInfo.InvariantCulture, out var taux))
                    compte = (await LignesAsync("SELECT TOP (1) ARTTV_COMPTE FROM v2.ARTICLE_TVA WHERE ARTTV_TAUX_TVA = @t AND (ARTTV_COMPTE IS NOT NULL OR ARTTV_COMPTE_EMOL IS NOT NULL)",
                        new SqlParameter("@t", taux))).FirstOrDefault()?[0].Trim() ?? "";
                else continue;
                if (compte.Length > 0) resultats[compte] = resultats.GetValueOrDefault(compte) + tva;
            }
        }
        var lignes = new List<Ligne>();
        foreach (var c in comptes)
        {
            var debit = decimal.Parse(c[2], CultureInfo.InvariantCulture);
            var credit = decimal.Parse(c[3], CultureInfo.InvariantCulture);
            var resultat = resultats.TryGetValue(c[0].Trim(), out var mt);
            if (resultat) { if (mt > 0) credit += mt; else debit -= mt; }
            // « WHERE DEBIT <> 0 or CREDIT <> 0 » (m_TVACrystal :2331), arrondis à deux décimales.
            debit = decimal.Round(debit, 2);
            credit = decimal.Round(credit, 2);
            if (debit != 0 || credit != 0) lignes.Add(new Ligne(c[0].Trim(), c[1], debit, credit, resultat));
        }
        return new Etat(mois, moisTva, exercice, validee, resultats.Count > 0, lignes, typeCompta, attente);
    }
}

/// <summary>
/// Les journées à comptabiliser et les affaires qui les bloquent : FrmComptabilisation.frm (m_RemplirLsv, LancerCompta) et FrmBloquageCompta.frm
/// (m_RemplirLsv). Lues par LecteurComptabilisationJournees, relues dans la transaction du geste par EcrivainComptabilisationJournees.
/// </summary>
internal sealed class LectureJournees(Func<string, SqlParameter[], Task<SqlDataReader>> lire)
{
    /// <summary>Une journée de la liste : ses factures non comptabilisées et ses encaissements non comptabilisés.</summary>
    internal sealed record Journee(DateTime Jour, int Factures, decimal Ttc, int Encaissements, decimal Montant);

    /// <summary>Une affaire « en cours » (AFFRE_ID_UTLST_EN_COURS) qui a une facture créée ou un encaissement ventilé ce jour-là.</summary>
    internal sealed record Blocage(int Affaire, DateTime Jour, string Agent);

    /// <summary>g_BlnComptaTresoUsed : GRPAR_COMPTA_TRESO_USED (soc.ParametreGreffe ; absent : DEFAULT 1, la trésorerie).</summary>
    internal async Task<bool> TresorerieAsync()
    {
        await using var r = await lire("SELECT TOP (1) CONVERT(varchar(10), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_COMPTA_TRESO_USED'", []);
        return !await r.ReadAsync() || r.IsDBNull(0) || r.GetString(0).Trim() is "1" or "True" or "true";
    }

    /// <summary>m_RemplirLsv (:330-378) : les jours de création des factures non comptabilisées, puis ceux des encaissements encaissés au plus
    /// tard maintenant et non comptabilisés (en trésorerie : du mode REG seul), sans doublon, la plus ancienne d'abord.</summary>
    internal async Task<List<Journee>> JourneesAsync(DateTime maintenant, bool tresorerie)
    {
        var jours = new SortedDictionary<DateTime, Journee>();
        await using (var r = await lire("""
            SELECT CONVERT(date, f.FACTU_DATE_CREATION) AS Jour, COUNT(*) AS Nombre, ISNULL(SUM(f.FACTU_MONTANT_TTC), 0) AS Montant
            FROM v2.FACTURE AS f WHERE f.FACTU_DATE_COMPTABILISATION IS NULL AND f.FACTU_DATE_CREATION IS NOT NULL
            GROUP BY CONVERT(date, f.FACTU_DATE_CREATION)
            """, []))
            while (await r.ReadAsync())
            {
                var jour = r.GetDateTime(0);
                jours[jour] = new Journee(jour, r.GetInt32(1), Convert.ToDecimal(r.GetValue(2), CultureInfo.InvariantCulture), 0, 0m);
            }
        await using (var r = await lire($"""
            SELECT CONVERT(date, e.ENCMT_DATE_ENCAISSEMENT) AS Jour, COUNT(*) AS Nombre, ISNULL(SUM(e.ENCMT_MONTANT), 0) AS Montant
            FROM v2.ENCAISSEMENT AS e INNER JOIN v2.MODE_PAIEMENT AS mp ON e.ENCMT_MODE_PAIEMENT = mp.R_MODEPAIEME_VALEUR
            WHERE e.ENCMT_DATE_ENCAISSEMENT <= @maintenant AND e.ENCMT_DATE_COMPTABILISATION IS NULL{(tresorerie ? " AND mp.R_MODEPAIEME_VALEUR = 'REG'" : "")}
            GROUP BY CONVERT(date, e.ENCMT_DATE_ENCAISSEMENT)
            """, [new SqlParameter("@maintenant", maintenant)]))
            while (await r.ReadAsync())
            {
                var jour = r.GetDateTime(0);
                var (nombre, montant) = (r.GetInt32(1), Convert.ToDecimal(r.GetValue(2), CultureInfo.InvariantCulture));
                jours[jour] = jours.TryGetValue(jour, out var j) ? j with { Encaissements = nombre, Montant = montant } : new Journee(jour, 0, 0m, nombre, montant);
            }
        return [.. jours.Values];
    }

    /// <summary>LancerCompta (:177-205) et FrmBloquageCompta.m_RemplirLsv (:134-200) : les affaires tenues par un agent qui ont une facture créée,
    /// ou un encaissement ventilé (en trésorerie : du mode REG), entre <paramref name="du"/> et <paramref name="au"/> inclus.</summary>
    internal async Task<List<Blocage>> BlocagesAsync(DateTime du, DateTime au, bool tresorerie)
    {
        var blocages = new List<Blocage>();
        await using var r = await lire($"""
            SELECT DISTINCT x.Affaire, x.Jour, LTRIM(CONCAT(u.Civilite, ' ', u.Prenom, ' ', u.Nom)) AS Agent FROM (
                SELECT a.AFFRE_ID_AFFRE AS Affaire, CONVERT(date, f.FACTU_DATE_CREATION) AS Jour, a.AFFRE_ID_UTLST_EN_COURS AS Agent
                FROM v2.AFFAIRE AS a INNER JOIN v2.DEMANDE AS d ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE
                INNER JOIN v2.FACTURE AS f ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                WHERE a.AFFRE_ID_UTLST_EN_COURS IS NOT NULL AND f.FACTU_DATE_CREATION >= @du AND f.FACTU_DATE_CREATION < @lendemain
                UNION
                SELECT a.AFFRE_ID_AFFRE, CONVERT(date, e.ENCMT_DATE_ENCAISSEMENT), a.AFFRE_ID_UTLST_EN_COURS
                FROM v2.AFFAIRE AS a INNER JOIN v2.VENTILATION AS v ON a.AFFRE_ID_AFFRE = v.VENTI_ID_AFFRE
                INNER JOIN v2.ENCAISSEMENT AS e ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
                INNER JOIN v2.MODE_PAIEMENT AS mp ON e.ENCMT_MODE_PAIEMENT = mp.R_MODEPAIEME_VALEUR
                WHERE a.AFFRE_ID_UTLST_EN_COURS IS NOT NULL AND e.ENCMT_DATE_ENCAISSEMENT >= @du AND e.ENCMT_DATE_ENCAISSEMENT < @lendemain
                      {(tresorerie ? "AND mp.R_MODEPAIEME_VALEUR = 'REG'" : "")}
            ) AS x LEFT JOIN soc.Compte AS u ON u.IdV2 = x.Agent
            ORDER BY x.Jour, x.Affaire
            """, [new SqlParameter("@du", du.Date), new SqlParameter("@lendemain", au.Date.AddDays(1))]);
        while (await r.ReadAsync())
            blocages.Add(new Blocage(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture), r.GetDateTime(1), FormeLigne.Texte(r, "Agent").Trim()));
        return blocages;
    }

    /// <summary>« Affaire n° X par M. Prénom NOM (D… ; D…) » : la ligne de FrmBloquageCompta (:155-170), ses demandes jointes.</summary>
    internal async Task<string> AffaireAsync(Blocage b)
    {
        var demandes = new List<string>();
        await using (var r = await lire("SELECT DISTINCT DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_AFFRE = @a ORDER BY DMND_NUM_DEMANDE", [new SqlParameter("@a", b.Affaire)]))
            while (await r.ReadAsync()) demandes.Add(FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim());
        return $"Affaire n° {b.Affaire}" + (b.Agent.Length > 0 ? $" par {b.Agent}" : "") + (demandes.Count > 0 ? $" ({string.Join(" ; ", demandes)})" : "");
    }

    /// <summary>Le titre de la ligne : « Journée du jj-mm-aaaa » (m_RemplirLsv :343).</summary>
    internal static string Libelle(DateTime jour) => "Journée du " + jour.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

    /// <summary>L'identifiant d'une ligne : la journée « aaaa-mm-jj ».</summary>
    internal static string Id(DateTime jour) => jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Le rappel de FrmBloquageCompta (Form_Unload :219-223), au mot près.</summary>
    internal const string Rappel = "Votre comptabilisation a été arrêtée car une personne au moins travaillait sur une affaire de la période choisie. " +
                                   "Relancez la comptabilisation après vous être assuré que toutes les affaires sont bien libérées.";
}

/// <summary>« Comptabilisation des journées » (PROC_FIGER_EXP, menu Expresso FIGER_EXP / FIGEAGE) : FrmComptabilisation.frm, m_RemplirLsv
/// (:330-378) -- une ligne par journée à comptabiliser, la plus ancienne d'abord ; une journée bloquée par une affaire en cours
/// (FrmBloquageCompta.frm) est rouge et nomme ses affaires.</summary>
internal sealed class LecteurComptabilisationJournees : ILecteurEcran
{
    public string Procedure => "PROC_FIGER_EXP";

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var lecture = new LectureJournees((sql, p) => LectureV2.LireAsync(baseGreffe, sql, ct, p));
        var tresorerie = await lecture.TresorerieAsync();
        // « ENCMT_DATE_ENCAISSEMENT <= Now » (:363) : un jour sans heure vaut jusqu'à sa fin.
        var maintenant = aujourdhui.TimeOfDay == TimeSpan.Zero ? aujourdhui.Date.AddDays(1).AddSeconds(-1) : aujourdhui;
        var journees = await lecture.JourneesAsync(maintenant, tresorerie);
        var blocages = journees.Count == 0 ? [] : await lecture.BlocagesAsync(journees[0].Jour, journees[^1].Jour, tresorerie);
        var lignes = new List<LigneLue>();
        foreach (var j in journees.Take(plafond))
        {
            var bloquees = new List<string>();
            foreach (var b in blocages.Where(b => b.Jour == j.Jour)) bloquees.Add(await lecture.AffaireAsync(b));
            var groupe = j.Factures > 0 ? (j.Encaissements > 0 ? "Factures et encaissements" : "Factures") : "Encaissements";
            lignes.Add(new LigneLue(LectureJournees.Libelle(j.Jour),
                FormeLigne.Joindre(j.Factures > 0 ? $"{j.Factures} facture{(j.Factures > 1 ? "s" : "")} non comptabilisée{(j.Factures > 1 ? "s" : "")} ({ComptaGenerale.Euros(j.Ttc)} TTC)" : null,
                    j.Encaissements > 0 ? $"{j.Encaissements} encaissement{(j.Encaissements > 1 ? "s" : "")}{(tresorerie ? " REG" : "")} ({ComptaGenerale.Euros(j.Montant)})" : null,
                    bloquees.Count > 0 ? $"{bloquees.Count} affaire{(bloquees.Count > 1 ? "s" : "")} en cours" : null),
                groupe, bloquees.Count > 0 ? "EnCours" : "AFaire", [])
            {
                Id = LectureJournees.Id(j.Jour),
                Erreur = bloquees.Count > 0 ? "Comptabilisation impossible : " + string.Join(" ; ", bloquees) + ". " + LectureJournees.Rappel : null,
            });
        }
        return new LignesLues(lignes, journees.Count);
    }
}

/// <summary>« Fournisseurs » (PROC_COMPTAFOURN, menu Expresso COMPTAFOURN / FOURNISSEUR) : frmComptaFournisseurs.frm, m_ChargeListe (:467-545) --
/// toute la table COMPTA_FOURNISSEUR par code ; l'adresse jointe comme RIG v2 (ligne, suite, code postal, ville).</summary>
internal sealed class LecteurFournisseursCompta : IRechercheEcran
{
    public string Procedure => "PROC_COMPTAFOURN";

    internal const string ColCode = "Code", ColDesignation = "Désignation", ColAdresse = "Voie", ColSuite = "Complément", ColCodePostal = "Code postal",
                          ColLocalite = "Localité", ColCompte = "Compte";

    // RIG v2 n'a pas de filtre (m_ChargeListe :497-498, tous par code) ; ceux de la V3 portent sur les colonnes de la grille.
    public IReadOnlyCollection<string> Criteres { get; } = [ColCode, ColDesignation, ColCompte];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("fo.CFOUR_CODE_FOURNISSEUR LIKE @texte OR fo.CFOUR_DESIGNATION LIKE @texte OR fo.CFOUR_VILLE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(ColCode) is { Length: > 0 } code) f.Ajouter("fo.CFOUR_CODE_FOURNISSEUR LIKE @code", ("@code", FormeLigne.Contient(code.Trim())));
        if (recherche.Critere(ColDesignation) is { Length: > 0 } designation)
            f.Ajouter("fo.CFOUR_DESIGNATION LIKE @designation", ("@designation", FormeLigne.Contient(designation.Trim())));
        if (recherche.Critere(ColCompte) is { Length: > 0 } compte) f.Ajouter("fo.CFOUR_NUMERO_COMPTE_ASSOCIE LIKE @compte", ("@compte", compte.Trim() + "%"));
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) fo.CFOUR_ID_CFOUR, fo.CFOUR_CODE_FOURNISSEUR, fo.CFOUR_DESIGNATION, fo.CFOUR_LIGNE_ADRESSE, fo.CFOUR_SUITE_ADRESSE,
                   fo.CFOUR_CODE_POSTAL, fo.CFOUR_VILLE, fo.CFOUR_NUMERO_COMPTE_ASSOCIE,
                   (SELECT COUNT(*) FROM v2.COMPTA_LIGNE_ECRITURE AS l WHERE l.CLECR_ID_CFOUR_LC = fo.CFOUR_ID_CFOUR) AS Ecritures,
                   COUNT(*) OVER () AS Total
            FROM v2.COMPTA_FOURNISSEUR AS fo WHERE 1 = 1 {f.EnSuite}
            ORDER BY fo.CFOUR_CODE_FOURNISSEUR
            """, Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        var id = Convert.ToInt32(r["CFOUR_ID_CFOUR"], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        var ecritures = Convert.ToInt32(r["Ecritures"], CultureInfo.InvariantCulture);
        var adresse = string.Join(" ", new[] { T("CFOUR_LIGNE_ADRESSE"), T("CFOUR_SUITE_ADRESSE"), T("CFOUR_CODE_POSTAL"), T("CFOUR_VILLE") }.Where(x => x.Length > 0));
        var compte = T("CFOUR_NUMERO_COMPTE_ASSOCIE");
        // ÉTAT : sans compte associé -> AFaire ; avec compte, sans lettre-chèque -> EnCours ; payé par lettre-chèque -> Validee.
        var etat = compte.Length == 0 ? "AFaire" : ecritures == 0 ? "EnCours" : "Validee";
        // Le code est la clé de la liste de RIG v2 ; une ligne sans code (posée hors de cette fenêtre) se nomme par son numéro.
        return new LigneLue(T("CFOUR_CODE_FOURNISSEUR") is { Length: > 0 } code ? code : $"Fournisseur n° {id}",
            FormeLigne.Joindre(T("CFOUR_DESIGNATION"), adresse.Length > 0 ? adresse : null, compte.Length > 0 ? $"compte {compte}" : "sans compte associé",
                ecritures > 0 ? $"{ecritures} écriture{(ecritures > 1 ? "s" : "")} de lettre-chèque" : null),
            "Fournisseurs", etat, [])
        {
            Id = id, Valeurs = [T("CFOUR_CODE_FOURNISSEUR"), T("CFOUR_DESIGNATION"), T("CFOUR_LIGNE_ADRESSE"), T("CFOUR_SUITE_ADRESSE"), T("CFOUR_CODE_POSTAL"), T("CFOUR_VILLE"), compte],
        };
    }
}

// ============================================================
// LES LISTES AJOUTÉES LE 11/12/2026 (lot 23, reprise) -- sources dans l'en-tête du 11/12 d'EcrivainComptabiliteGenerale.cs :
//   - « Pièces comptables » (PROC_COMPTA_PIECES) : les pièces des exercices ouverts ou pré-clôturés (CmdCharger_Click, frmComptaEcritures.frm
//     :830-970), une par ligne ; la fiche porte les lignes de la pièce (une ligne figée ou pointée ne se modifie pas).
//   - « Modèles d'écritures » (PROC_COMPTA_MODELES) : COMPTA_MODELE par titre (frmComptaModele.frm Form_Load :514-550, RemplirDetails :556-613).
//   - « Recherche d'écritures » (PROC_COMPTA_RECHERCHE) : cmdRechercher_Click (frmComptaRecherche.frm:671-905), les critères de RIG v2 ; sans
//     critère, rien (« Vous n'avez saisi aucun critère de recherche »).
//   - « Import d'écritures » (PROC_COMPTA_IMPORT) : les pièces de l'exercice du jour (ce que l'import vient d'écrire).
//   - « Lettres-chèques des fournisseurs » (PROC_COMPTA_LCFOURN) : CmdCharger_Click (frmComptaLCFournisseurs.frm:426-484).
//   - « Correction d'erreur » (PROC_MOULINETTEPC) : cmdEtat_Click et cmdEtat2_Click (FrmTraitement.frm:364-389) -- les PC sans compte client
//     (ou au client N_AFFECT), les factures sans demande (de l'année « AA » choisie).
// ============================================================

/// <summary>« Pièces comptables » (PROC_COMPTA_PIECES) : les pièces, et la fiche d'une pièce (voir l'en-tête du 11/12).</summary>
internal sealed class LecteurPiecesComptables : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_COMPTA_PIECES";

    public IReadOnlyCollection<string> Criteres { get; } = [LecteurEcrituresComptables.CritereJournal, LecteurEcrituresComptables.CritereExercice,
        LecteurEcrituresComptables.CriterePiece, LecteurEcrituresComptables.CritereDu, LecteurEcrituresComptables.CritereAu];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LecteurEcrituresComptables.PiecesAsync(baseGreffe, recherche, aujourdhui, plafond, r =>
        {
            var l = LecteurEcrituresComptables.Ligne(r);
            // Une pièce dont une ligne au moins se modifie s'ouvre en saisie ; toute figée, en lecture.
            return l with { Etat = Convert.ToInt32(r["Modifiable"], CultureInfo.InvariantCulture) == 1 ? "EnCours" : "Validee", Faites = [0, 1, 2], Saisies = new Dictionary<string, string>() };
        }, ct);

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (PiecesV2.Cle(id) is not { } cle) return null;
        var (exercice, journal, piece) = cle;
        var lignes = new List<Dictionary<string, string>>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT CLECR_ID_LIGNE_ECRITURE, CLECR_DATE_COMPTABLE, CLECR_NUMERO_COMPTE, CLECR_LIBELLE, CLECR_REFERENCE, ISNULL(CLECR_DEBIT, 0), ISNULL(CLECR_CREDIT, 0)
            FROM v2.COMPTA_LIGNE_ECRITURE WHERE CLECR_CODE_EXERCICE = @e AND CLECR_CODE_JOURNAL = @j AND CLECR_NUMERO_PIECE = @p ORDER BY CLECR_ID_LIGNE_ECRITURE
            """, ct, new SqlParameter("@e", exercice), new SqlParameter("@j", journal), new SqlParameter("@p", piece)))
            while (await r.ReadAsync(ct))
                lignes.Add(new Dictionary<string, string>
                {
                    ["id"] = Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture)!, [EcrivainPiecesComptables.ColDate] = FormeLigne.Date(FormeLigne.DateDe(r, "CLECR_DATE_COMPTABLE")),
                    [EcrivainPiecesComptables.ColCompte] = FormeLigne.Texte(r, "CLECR_NUMERO_COMPTE").Trim(), [EcrivainPiecesComptables.ColLibelle] = FormeLigne.Texte(r, "CLECR_LIBELLE"),
                    [EcrivainPiecesComptables.ColReference] = FormeLigne.Texte(r, "CLECR_REFERENCE"),
                    [EcrivainPiecesComptables.ColDebit] = r.GetDecimal(5) != 0 ? ComptaGenerale.Montant(r.GetDecimal(5)) : "",
                    [EcrivainPiecesComptables.ColCredit] = r.GetDecimal(6) != 0 ? ComptaGenerale.Montant(r.GetDecimal(6)) : "",
                });
        if (lignes.Count == 0) return null;
        var exo = await ComptaGenerale.ExerciceAsync(baseGreffe, exercice, ct);
        var lecture = exo is null || exo.Etat == ComptaGenerale.Cloture || journal == "CLOTURE";
        return new FicheEcran(Procedure, id, $"Pièce n° {piece} · {journal}",
        [
            new SectionFiche(EcrivainPiecesComptables.SectionPiece,
            [
                new ChampFiche(EcrivainPiecesComptables.ChampJournal, journal), new ChampFiche(EcrivainPiecesComptables.ChampExercice, exercice),
                new ChampFiche(EcrivainPiecesComptables.ChampPiece, piece.ToString(CultureInfo.InvariantCulture)),
            ]),
            new SectionFiche(EcrivainPiecesComptables.SectionLignes,
                [new ChampFiche(EcrivainPiecesComptables.ChampLignes, JsonSerializer.Serialize(lignes)) { Modifiable = !lecture }]),
            new SectionFiche(EcrivainPiecesComptables.SectionModele, [new ChampFiche(EcrivainPiecesComptables.ChampTitre, "") { Modifiable = !lecture }]),
        ])
        { LectureSeule = lecture, Motif = lecture ? "la pièce est sur un exercice clôturé ou au journal de clôture (lvwEcritures_DblClick, frmComptaRecherche.frm:1194)" : null };
    }
}

/// <summary>« Modèles d'écritures » (PROC_COMPTA_MODELES) : COMPTA_MODELE, son automatisation et ses lignes.</summary>
internal sealed class LecteurModelesEcritures : ILecteurEcran
{
    public string Procedure => "PROC_COMPTA_MODELES";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, """
            SELECT TOP (@plafond) m.CMODL_ID_CMODL, m.CMODL_LIBELLE, m.CMODL_DATE_PROCHAINE, m.CMODL_DATE_FIN, m.CMODL_PERIODE_NOMBRE, m.CMODL_PERIODE_TYPE,
                   (SELECT TOP (1) l.CLMOD_CODE_JOURNAL FROM v2.COMPTA_LIGNE_MODELE AS l WHERE l.CLMOD_ID_CMODL = m.CMODL_ID_CMODL) AS Journal,
                   (SELECT COUNT(*) FROM v2.COMPTA_LIGNE_MODELE AS l WHERE l.CLMOD_ID_CMODL = m.CMODL_ID_CMODL) AS Lignes,
                   (SELECT ISNULL(SUM(l.CLMOD_DEBIT), 0) FROM v2.COMPTA_LIGNE_MODELE AS l WHERE l.CLMOD_ID_CMODL = m.CMODL_ID_CMODL) AS Debit,
                   COUNT(*) OVER () AS Total
            FROM v2.COMPTA_MODELE AS m ORDER BY m.CMODL_LIBELLE, m.CMODL_ID_CMODL
            """, r =>
        {
            var prochaine = FormeLigne.DateDe(r, "CMODL_DATE_PROCHAINE");
            var fin = FormeLigne.DateDe(r, "CMODL_DATE_FIN");
            var nombre = r["CMODL_PERIODE_NOMBRE"] is DBNull ? "" : Convert.ToString(r["CMODL_PERIODE_NOMBRE"], CultureInfo.InvariantCulture)!;
            var type = r["CMODL_PERIODE_TYPE"] is DBNull ? 0 : int.TryParse(Convert.ToString(r["CMODL_PERIODE_TYPE"], CultureInfo.InvariantCulture), out var t) ? t : 0;
            var periode = type is > 0 and < 5 ? EcrivainModelesEcritures.Periodes[type] : "";
            var lignes = Convert.ToInt32(r["Lignes"], CultureInfo.InvariantCulture);
            var journal = FormeLigne.Texte(r, "Journal").Trim();
            var auto = prochaine is not null;
            return new LigneLue(FormeLigne.Texte(r, "CMODL_LIBELLE"),
                FormeLigne.Joindre(journal.Length > 0 ? $"journal {journal}" : null, $"{lignes} ligne{(lignes > 1 ? "s" : "")}", $"débit {ComptaGenerale.Euros(CriteresConsultation.Decimal(r, "Debit") ?? 0)}",
                    auto ? $"prochaine écriture le {FormeLigne.Date(prochaine)}, tous les {nombre} {periode.ToLowerInvariant()} jusqu'au {FormeLigne.Date(fin)}" : "sans automatisation"),
                "Modèles", auto ? (fin is { } f && f.Date < aujourdhui.Date ? "AFaire" : "EnCours") : "AFaire", [])
            {
                Id = Convert.ToString(r["CMODL_ID_CMODL"], CultureInfo.InvariantCulture),
                Valeurs = [FormeLigne.Texte(r, "CMODL_LIBELLE"), journal, FormeLigne.Date(prochaine), FormeLigne.Date(fin), nombre, periode],
            };
        }, ct, new SqlParameter("@plafond", plafond));
}

/// <summary>« Recherche d'écritures » (PROC_COMPTA_RECHERCHE) : les écritures des critères de RIG v2 (cmdRechercher_Click).</summary>
internal sealed class LecteurRechercheEcritures : IRechercheEcran
{
    public string Procedure => "PROC_COMPTA_RECHERCHE";

    /// <summary>Le groupe unique des écritures trouvées : le socle envoie un geste par groupe de lignes cochées, et « Éditer la recherche »
    /// édite toutes les lignes cochées en une seule édition, comme la grille de frmComptaRecherche.frm (deux groupes « Débits » /
    /// « Crédits » en faisaient deux).</summary>
    internal const string Groupe = "Écritures";

    internal const string CExercice = "Exercice", CJournal = "Journal", CCompte = "Compte", CCommencant = "Compte commençant par", CDu = "Date du", CAu = "Date au",
                          CMin = "Montant entre", CMax = "Montant et", CSens = "Sens", CPieceMin = "N° pièce entre", CPieceMax = "N° pièce et", CTexte = "Contenant",
                          CDans = "Chercher dans", CFournisseur = "Lettre-chèque à", CPointeeDu = "Pointée du", CPointeeAu = "Pointée au", CCreeeDu = "Créée du", CCreeeAu = "Créée au";

    public IReadOnlyCollection<string> Criteres { get; } = [CExercice, CJournal, CCompte, CCommencant, CDu, CAu, CMin, CMax, CSens, CPieceMin, CPieceMax, CTexte, CDans,
        CFournisseur, CPointeeDu, CPointeeAu, CCreeeDu, CCreeeAu];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        string? C(string c) => recherche.Critere(c);
        if (C(CExercice) is { } e) f.Ajouter("l.CLECR_CODE_EXERCICE = @exo", ("@exo", ComptaGenerale.CodeSaisi(e)));
        if (C(CJournal) is { } j) f.Ajouter("l.CLECR_CODE_JOURNAL = @jou", ("@jou", ComptaGenerale.CodeSaisi(j)));
        if (C(CCompte) is { } cpt) f.Ajouter("l.CLECR_NUMERO_COMPTE = @cpt", ("@cpt", ComptaGenerale.CodeSaisi(cpt)));
        if (C(CCommencant) is { } deb) f.Ajouter("l.CLECR_NUMERO_COMPTE LIKE @deb", ("@deb", deb.Trim() + "%"));
        if (CriteresConsultation.Date(C(CDu)) is { } du) f.Ajouter("l.CLECR_DATE_COMPTABLE >= @du", ("@du", du.Date));
        if (CriteresConsultation.Date(C(CAu)) is { } au) f.Ajouter("l.CLECR_DATE_COMPTABLE <= @au", ("@au", au.Date.AddDays(1).AddTicks(-1)));
        var min = CriteresConsultation.Montant(C(CMin));
        var max = CriteresConsultation.Montant(C(CMax));
        if (min is not null || max is not null)
        {
            // :704-760 : un minimum à 0 vaut 0,01 ; débit, crédit, ou l'un ou l'autre.
            var borne = min is 0m ? 0.01m : min;
            string Clause(string col) => borne is not null && max is not null ? $"({col} >= @min AND {col} <= @max)" : borne is not null ? $"{col} >= @min" : $"({col} <= @max AND {col} > 0)";
            var sens = C(CSens) ?? "";
            var clause = sens.StartsWith("D", StringComparison.OrdinalIgnoreCase) ? Clause("l.CLECR_DEBIT") : sens.StartsWith("C", StringComparison.OrdinalIgnoreCase) ? Clause("l.CLECR_CREDIT")
                       : $"({Clause("l.CLECR_DEBIT")} OR {Clause("l.CLECR_CREDIT")})";
            f.Ajouter(clause, ("@min", borne), ("@max", max));
        }
        if (CriteresConsultation.Entier(C(CPieceMin)) is { } pmin) f.Ajouter("l.CLECR_NUMERO_PIECE >= @pmin", ("@pmin", pmin));
        if (CriteresConsultation.Entier(C(CPieceMax)) is { } pmax) f.Ajouter("l.CLECR_NUMERO_PIECE <= @pmax", ("@pmax", pmax));
        if (C(CTexte) is { } texte)
        {
            var dans = C(CDans) ?? "";
            f.Ajouter(dans.StartsWith("Lib", StringComparison.OrdinalIgnoreCase) ? "l.CLECR_LIBELLE LIKE @txt" : dans.StartsWith("R", StringComparison.OrdinalIgnoreCase) ? "l.CLECR_REFERENCE LIKE @txt"
                      : "l.CLECR_LIBELLE LIKE @txt OR l.CLECR_REFERENCE LIKE @txt", ("@txt", FormeLigne.Contient(texte)));
        }
        if (C(CFournisseur) is { } fourn)
            f.Ajouter(fourn.Trim() == "*" ? "l.CLECR_ID_CFOUR_LC IS NOT NULL" : "l.CLECR_ID_CFOUR_LC IN (SELECT CFOUR_ID_CFOUR FROM v2.COMPTA_FOURNISSEUR WHERE CFOUR_CODE_FOURNISSEUR = @four)",
                ("@four", ComptaGenerale.CodeSaisi(fourn)));
        if (CriteresConsultation.Date(C(CPointeeDu)) is { } pdu) f.Ajouter("l.CLECR_DATE_POINTAGE >= @pdu", ("@pdu", pdu.Date));
        if (CriteresConsultation.Date(C(CPointeeAu)) is { } pau) f.Ajouter("l.CLECR_DATE_POINTAGE <= @pau", ("@pau", pau.Date.AddDays(1).AddTicks(-1)));
        if (CriteresConsultation.Date(C(CCreeeDu)) is { } cdu) f.Ajouter("l.CLECR_DATE_CREATION >= @cdu", ("@cdu", cdu.Date));
        if (CriteresConsultation.Date(C(CCreeeAu)) is { } cau) f.Ajouter("l.CLECR_DATE_CREATION <= @cau", ("@cau", cau.Date.AddDays(1).AddTicks(-1)));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("l.CLECR_LIBELLE LIKE @libre OR l.CLECR_REFERENCE LIKE @libre OR l.CLECR_NUMERO_COMPTE LIKE @libre", ("@libre", FormeLigne.Contient(recherche.Texte)));
        // :823-827 : « Vous n'avez saisi aucun critère de recherche » -- rien n'est lu.
        if (f.Vide) return new LignesLues([], 0);
        return await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) l.CLECR_ID_LIGNE_ECRITURE, l.CLECR_NUMERO_PIECE, l.CLECR_DATE_COMPTABLE, l.CLECR_CODE_JOURNAL, l.CLECR_NUMERO_COMPTE, l.CLECR_REFERENCE,
                   l.CLECR_LIBELLE, ISNULL(l.CLECR_DEBIT, 0) AS Debit, ISNULL(l.CLECR_CREDIT, 0) AS Credit, l.CLECR_CODE_EXERCICE, l.CLECR_DATE_POINTAGE, l.CLECR_MODIFIABLE,
                   COUNT(*) OVER () AS Total
            FROM v2.COMPTA_LIGNE_ECRITURE AS l WHERE 1 = 1 {f.EnSuite}
            ORDER BY l.CLECR_DATE_COMPTABLE, l.CLECR_NUMERO_PIECE, l.CLECR_NUMERO_COMPTE, l.CLECR_ID_LIGNE_ECRITURE
            """, r =>
        {
            var debit = CriteresConsultation.Decimal(r, "Debit") ?? 0;
            var credit = CriteresConsultation.Decimal(r, "Credit") ?? 0;
            var pointage = FormeLigne.DateDe(r, "CLECR_DATE_POINTAGE");
            var modifiable = r["CLECR_MODIFIABLE"] is bool b && b;
            return new LigneLue($"Pièce n° {r["CLECR_NUMERO_PIECE"]} · {FormeLigne.Texte(r, "CLECR_CODE_JOURNAL").Trim()} · {FormeLigne.Texte(r, "CLECR_NUMERO_COMPTE").Trim()}",
                FormeLigne.Joindre(FormeLigne.Date(FormeLigne.DateDe(r, "CLECR_DATE_COMPTABLE")), FormeLigne.Texte(r, "CLECR_LIBELLE"), FormeLigne.Texte(r, "CLECR_REFERENCE"),
                    debit != 0 ? $"débit {ComptaGenerale.Euros(debit)}" : null, credit != 0 ? $"crédit {ComptaGenerale.Euros(credit)}" : null,
                    $"exercice {FormeLigne.Texte(r, "CLECR_CODE_EXERCICE").Trim()}", pointage is null ? null : $"pointée le {FormeLigne.Date(pointage)}"),
                LecteurRechercheEcritures.Groupe, pointage is not null ? "Validee" : modifiable ? "AFaire" : "EnCours", [])
            {
                Id = Convert.ToString(r["CLECR_ID_LIGNE_ECRITURE"], CultureInfo.InvariantCulture),
            };
        }, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }
}

/// <summary>« Import d'écritures » (PROC_COMPTA_IMPORT) : les pièces de l'exercice du jour, où l'import écrit ; les critères de « Saisie des
/// écritures » (le journal, l'exercice, le numéro, la période) pour retrouver les pièces importées d'un autre exercice.</summary>
internal sealed class LecteurImportEcritures : IRechercheEcran
{
    public string Procedure => "PROC_COMPTA_IMPORT";

    public IReadOnlyCollection<string> Criteres { get; } = [LecteurEcrituresComptables.CritereJournal, LecteurEcrituresComptables.CritereExercice,
        LecteurEcrituresComptables.CriterePiece, LecteurEcrituresComptables.CritereDu, LecteurEcrituresComptables.CritereAu];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LecteurEcrituresComptables.PiecesAsync(baseGreffe, recherche, aujourdhui, plafond,
            r => LecteurEcrituresComptables.Ligne(r) with { Saisies = new Dictionary<string, string>() }, ct);
}

/// <summary>« Lettres-chèques des fournisseurs » (PROC_COMPTA_LCFOURN) : les écritures à payer par lettre-chèque, non éditées.</summary>
internal sealed class LecteurLcFournisseurs : IRechercheEcran
{
    public string Procedure => "PROC_COMPTA_LCFOURN";

    internal const string CBanque = "Banque", CDu = "Du", CAu = "Au";

    public IReadOnlyCollection<string> Criteres { get; } = [CBanque, CDu, CAu];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (recherche.Critere(CBanque) is { } b) f.Ajouter("b.BANQU_CODE = @banque", ("@banque", ComptaGenerale.CodeSaisi(b)));
        if (CriteresConsultation.Date(recherche.Critere(CDu)) is { } du) f.Ajouter("l.CLECR_DATE_COMPTABLE >= @du", ("@du", du.Date));
        if (CriteresConsultation.Date(recherche.Critere(CAu)) is { } au) f.Ajouter("l.CLECR_DATE_COMPTABLE <= @au", ("@au", au.Date.AddDays(1).AddTicks(-1)));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("l.CLECR_LIBELLE LIKE @t OR l.CLECR_REFERENCE LIKE @t OR f.CFOUR_DESIGNATION LIKE @t OR f.CFOUR_CODE_FOURNISSEUR LIKE @t", ("@t", FormeLigne.Contient(recherche.Texte)));
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) l.CLECR_ID_LIGNE_ECRITURE, l.CLECR_NUMERO_PIECE, l.CLECR_DATE_COMPTABLE, l.CLECR_REFERENCE, l.CLECR_LIBELLE, ISNULL(l.CLECR_CREDIT, 0) AS Credit,
                   f.CFOUR_CODE_FOURNISSEUR, f.CFOUR_DESIGNATION, b.BANQU_CODE, b.BANQU_NOM, COUNT(*) OVER () AS Total
            FROM v2.COMPTA_LIGNE_ECRITURE AS l INNER JOIN v2.COMPTA_FOURNISSEUR AS f ON l.CLECR_ID_CFOUR_LC = f.CFOUR_ID_CFOUR
            INNER JOIN v2.BANQUE AS b ON l.CLECR_NUMERO_COMPTE = b.BANQU_COMPTE
            WHERE l.CLECR_ID_CFOUR_LC IS NOT NULL AND l.CLECR_ID_CFOUR_LC <> 0 AND l.CLECR_DATE_EDITION_LC IS NULL AND b.BANQU_POUR_LC_FOUR = 1 {f.EnSuite}
            ORDER BY l.CLECR_DATE_COMPTABLE, l.CLECR_ID_LIGNE_ECRITURE
            """, r => new LigneLue($"Pièce n° {r["CLECR_NUMERO_PIECE"]} · {FormeLigne.Texte(r, "CFOUR_DESIGNATION").Trim()}",
                FormeLigne.Joindre(FormeLigne.Date(FormeLigne.DateDe(r, "CLECR_DATE_COMPTABLE")), FormeLigne.Texte(r, "CLECR_LIBELLE"), FormeLigne.Texte(r, "CLECR_REFERENCE"),
                    ComptaGenerale.Euros(CriteresConsultation.Decimal(r, "Credit") ?? 0), $"fournisseur {FormeLigne.Texte(r, "CFOUR_CODE_FOURNISSEUR").Trim()}",
                    $"banque {FormeLigne.Texte(r, "BANQU_CODE").Trim()} - {FormeLigne.Texte(r, "BANQU_NOM").Trim()}"),
                // Le groupe du descripteur (« Banques ») : la banque de chaque écriture est dans ses précisions, une banque à la fois s'édite.
                "Banques", "AFaire", [])
            {
                Id = Convert.ToString(r["CLECR_ID_LIGNE_ECRITURE"], CultureInfo.InvariantCulture),
            }, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }
}

/// <summary>« Correction d'erreur » (PROC_MOULINETTEPC) : les PC sans compte client et les factures sans demande (FrmTraitement.frm).</summary>
internal sealed class LecteurCorrectionErreur : IRechercheEcran
{
    public string Procedure => "PROC_MOULINETTEPC";

    internal const string CAnnee = "Année (AA)";

    public IReadOnlyCollection<string> Criteres { get; } = [CAnnee];

    // Form_Load (FrmTraitement.frm:602-645) n'affiche rien : les deux comptes viennent des boutons « Etat » (cmdEtat_Click, cmdEtat2_Click) --
    // ici, la recherche.
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var lignes = new List<LigneLue>();
        var annee = recherche.Critere(CAnnee)?.Trim();
        var texte = string.IsNullOrWhiteSpace(recherche.Texte) ? null : FormeLigne.Contient(recherche.Texte);
        // cmdEtat_Click (:364-375) : PRCLL_ID_CLIEN NULL ou le client N_AFFECT.
        var pc = await LectureEcran.LireAsync(baseGreffe, """
            SELECT TOP (@plafond) p.PRCLL_ID_PRCLL, p.PRCLL_NUM_PC, e.Denomination, COUNT(*) OVER () AS Total
            FROM v2.PROCEDURE_COLLECTIVE AS p LEFT JOIN rec.Entreprise AS e ON e.Id = p.PRCLL_ID_RPRTR
            WHERE (p.PRCLL_ID_CLIEN IS NULL OR p.PRCLL_ID_CLIEN = (SELECT TOP (1) c.Id FROM rec.Client AS c WHERE c.Abrege = 'N_AFFECT'))
              AND (@texte IS NULL OR p.PRCLL_NUM_PC LIKE @texte OR e.Denomination LIKE @texte)
            ORDER BY p.PRCLL_NUM_PC
            """, r => new LigneLue($"PC {FormeLigne.Texte(r, "PRCLL_NUM_PC").Trim()}", FormeLigne.Joindre(FormeLigne.Texte(r, "Denomination"), "sans compte client"),
                EcrivainCorrectionErreur.GroupePc, "AFaire", []) { Id = Convert.ToString(r["PRCLL_ID_PRCLL"], CultureInfo.InvariantCulture) },
            ct, new SqlParameter("@plafond", plafond), new SqlParameter("@texte", (object?)texte ?? DBNull.Value));
        // cmdEtat2_Click (:377-389) : FACTURE sans DEMANDE (de l'année « AA- »).
        var factures = await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) f.FACTU_NUMERO_FACTURE, f.FACTU_DATE_CREATION, f.FACTU_MONTANT_TTC, f.FACTU_NUM_DEMANDE, COUNT(*) OVER () AS Total
            FROM v2.FACTURE AS f LEFT OUTER JOIN v2.DEMANDE AS d ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE
            WHERE d.DMND_NUM_DEMANDE IS NULL{(annee is { Length: > 0 } ? " AND f.FACTU_NUMERO_FACTURE LIKE @annee" : "")} AND (@texte IS NULL OR f.FACTU_NUMERO_FACTURE LIKE @texte)
            ORDER BY f.FACTU_DATE_CREATION, f.FACTU_NUMERO_FACTURE
            """, r => new LigneLue($"Facture {FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE").Trim()}",
                FormeLigne.Joindre(FormeLigne.Date(FormeLigne.DateDe(r, "FACTU_DATE_CREATION")), ComptaGenerale.Euros(CriteresConsultation.Decimal(r, "FACTU_MONTANT_TTC") ?? 0),
                    FormeLigne.Texte(r, "FACTU_NUM_DEMANDE").Trim() is { Length: > 0 } dm ? $"demande {dm} introuvable" : "sans demande"),
                EcrivainCorrectionErreur.GroupeFacture, "AFaire", []) { Id = FormeLigne.Texte(r, "FACTU_NUMERO_FACTURE").Trim() },
            ct, new SqlParameter("@plafond", plafond), new SqlParameter("@annee", (annee ?? "") + "-%"), new SqlParameter("@texte", (object?)texte ?? DBNull.Value));
        lignes.AddRange(pc.Lignes);
        lignes.AddRange(factures.Lignes);
        return new LignesLues(lignes, pc.Total + factures.Total)
        {
            TotalParGroupe = new Dictionary<string, int> { [EcrivainCorrectionErreur.GroupePc] = pc.Total, [EcrivainCorrectionErreur.GroupeFacture] = factures.Total },
        };
    }
}
