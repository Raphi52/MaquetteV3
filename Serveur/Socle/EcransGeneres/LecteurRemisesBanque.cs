using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LA BANQUE DE L'EXPRESSO, LUE DANS LA BASE DU GREFFE (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 08/12/2026) : la remise en banque, les
// banques, le journal de caisse et le journal des ventes. Descripteurs : Pont/EcransGeneres/ExpressoEncaissements.cs ; gestes :
// EcrivainRemisesBanque.cs. Mode d'emploi : LecteurEcran.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso :
//   - « Remise en banque » (PROC_REMBANQ) : frmRemiseBanq.frm, CmdCharger_Click (:93-198) : ENCAISSEMENT INNER JOIN MODE_PAIEMENT_BANQUE
//     (le mode a une banque) INNER JOIN BANQUE INNER JOIN UTILISATEUR INNER JOIN MODE_PAIEMENT, encaissé entre le jour de début 0 h et le
//     jour de fin 23 h 59 min 59 s, mode autre que REG ; une banque, un mode (« Tous » : hors PV), un utilisateur choisis ; sans « Non
//     remis inclus » coché : ENCMT_REMIS IS NULL ; ordre BANQU_CODE, convert(varchar(10), date, 10), login, id. La liste du jour, tous, à
//     l'ouverture (Form_Load :941-966). UTILISATEUR : soc.Compte par IdV2, en LEFT JOIN -- un encaissement écrit par un agent de la V3 sans
//     identifiant V2 n'en disparaît pas (écart nommé ; sur les données de RIG v2, chaque utilisateur est repris : même liste).
//     REGLE D'ETAT : ENCMT_REMIS vide -> AFaire « À remettre » ; remis, non comptabilisé -> EnCours « Remis » ; remis et comptabilisé ->
//     Validee. GROUPES : le type du mode (pas de REG dans cette liste).
//   - « Banques » (PROC_GESTBANQ) : frmLstBanq.frm, ChargeList (:5-55) : « SELECT * FROM BANQUE ORDER BY BANQU_CODE ». REGLE D'ETAT : sans
//     compte -> AFaire ; aucun mode de paiement associé (MODE_PAIEMENT_BANQUE) -> EnCours ; sinon Validee. Fiche : les champs de FrmGestBanq.
//   - « Journal de caisse » (PROC_JCAISSE) : frmJournalCaisse.frm, m_PreparerRecordset (:112-162) : ENCAISSEMENT INNER JOIN UTILISATEUR
//     INNER JOIN VENTILATION INNER JOIN AFFAIRE INNER JOIN CLIENT INNER JOIN MODE_PAIEMENT, du jour de début 0 h au jour de fin 23 h 59 min
//     59 s ; les cases Régularisations (REG) et Remboursements (RBT) : aucune -> ni l'un ni l'autre ; l'une ou les deux -> celles-là ;
//     l'utilisateur (UTLST_LOGIN, « Tous ») ; « Espèces seulement » sans REG et trié par utilisateur ou par mode -> type ES ; ordre par
//     date puis montant (tri par date), sinon par montant. Le payeur d'un RBT est le nom du client (CASE R_MODEPAIEME_TYPE WHEN 'RBT').
//     UNE LIGNE PAR ENCAISSEMENT (la requête de RIG v2 en rend une par ventilation, chacune portant le montant de l'encaissement ; l'état
//     Crystal les regroupe) : ses affaires, le client de sa première ventilation ; UTILISATEUR en LEFT JOIN (même écart que la remise).
//     REGLE D'ETAT : comptabilisé -> Validee ; remis -> EnCours ; sinon AFaire. Par défaut : aujourd'hui, l'utilisateur « Tous » (RIG v2
//     pré-sélectionne l'agent qui ouvre l'écran, Form_Load :172-191 : la V3 ne connaît pas l'agent dans le lecteur -- écart nommé).
//   - « Journal des ventes » (PROC_JVENTE) : frmJournalVente.frm, m_PreparerRecordset (:266-620) : ARTICLE_UTILISE INNER JOIN CLIENT LEFT
//     JOIN ARTICLE (ARTCL_CODE_ARTICLE_RIG) LEFT JOIN FACTURE INNER JOIN AFFAIRE, groupé (:470-481) ; les articles facturés dans la période
//     (FACTU_DATE_CREATION, ARTUT_NUMERO_FACTURE non nul), plus les articles tarifés non facturés de la période (ARTUT_DATE_CREATION) si la
//     case est cochée ; un client (abrégé), sinon le type de client (PC, WEB, hors PC ; « Standard » ne filtre pas), sans les clients
//     internes (groupe IN) si coché ; « Articles WEB seulement » (ARTUT_CODE_ARTICLE = 'WEB') ; le taux de TVA (et un prix non nul) ;
//     l'utilisateur (ARTUT_ID_UTLST, FACTU_ID_UTLST pour l'édition par facture) ; ordre : par facture, analytique, par article ou par date.
//     REGLE D'ETAT : facture comptabilisée -> Validee ; facturé -> EnCours ; tarifé non facturé -> AFaire. GROUPES : facturés, tarifés.
// Dans la base V3, CLIENT est fac.ClientNomme, UTILISATEUR soc.Compte (IdV2 ; UTLST_LOGIN = CompteWindows).
// ============================================================

/// <summary>Ce que les lecteurs de la banque partagent : la période et l'utilisateur des critères.</summary>
internal static class CriteresBanque
{
    /// <summary>La période « du|au » (ou « Encaissé du » / « Encaissé au ») ; une borne vide ou illisible reprend aujourd'hui, comme RIG v2
    /// qui ouvre ses écrans sur le jour (m_dtpInitialiser).</summary>
    internal static (DateTime Du, DateTime Au) Periode(string? du, string? au, DateTime aujourdhui)
        => ((CriteresConsultation.Date(du) ?? aujourdhui).Date, (CriteresConsultation.Date(au) ?? aujourdhui).Date);

    internal static (DateTime Du, DateTime Au) Periode(string? periode, DateTime aujourdhui)
    {
        var bornes = (periode ?? "").Split('|');
        return Periode(bornes[0], bornes.Length > 1 ? bornes[1] : null, aujourdhui);
    }

    /// <summary>« Tous » ou vide : aucun utilisateur choisi (cboUtilisateur_Validate).</summary>
    internal static string? Utilisateur(string? saisi) => string.IsNullOrWhiteSpace(saisi) || saisi.Trim().Equals("Tous", StringComparison.OrdinalIgnoreCase) ? null : saisi.Trim();

    internal static bool Coche(string? saisi) => CriteresConsultation.OuiNon(saisi) == true;
}

/// <summary>« Remise en banque » (PROC_REMBANQ) : les encaissements à remettre (voir l'en-tête).</summary>
internal sealed class LecteurRemiseEnBanque : IRechercheEcran
{
    public string Procedure => "PROC_REMBANQ";

    internal const string CritereDu = "Encaissé du", CritereAu = "Encaissé au", CritereBanque = "Banque", CritereMode = "Mode de paiement",
                          CritereUtilisateur = "Utilisateur", CritereRemis = "Déjà remis inclus", CritereNumero = "N° de remis";

    // Le lot 24 du plan-30d57fd7 (31/12/2026) reprend de RIG v2 (tag 2026.6.6, PROC_REMBANQ) : LE CHOIX D'UN REMIS (OPE_ACTIONS._ChargerRemis,
    // #2848) -- chaque encaissement remis dit son remis entier, modes, montant et nombre d'encaissements, même hors de la période ; « N° de remis »
    // le trouve quelle que soit la période ; UN MODE SANS BANQUE (OPE_MODEPAIEMENT.ControlModePaiementBanque, #2585) -- l'encaissement se montre, en
    // fin de liste, et dit pourquoi il ne peut pas être remis (l'écran VB6 l'écartait sans le dire).
    public IReadOnlyCollection<string> Criteres { get; } = [CritereDu, CritereAu, CritereBanque, CritereMode, CritereUtilisateur, CritereRemis, CritereNumero];

    /// <summary>La liste de frmRemiseBanq (CmdCharger_Click), une ligne par encaissement, dans son ordre ; partagée avec l'écrivain.</summary>
    internal const string Requete = """
        SELECT TOP (@plafond) e.ENCMT_ID_ENCMT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_MONTANT, e.ENCMT_MODE_PAIEMENT, e.ENCMT_NUMERO_TITRE,
               e.ENCMT_DESIGNATION_PAYEUR, e.ENCMT_DESIGNATION_BANQUE, e.ENCMT_REMIS, e.ENCMT_DATE_COMPTABILISATION,
               b.Id AS IdBanque, b.Code AS CodeBanque, mp.TypeMode, mp.Libelle AS LibelleMode, u.CompteWindows AS Login,
               STUFF((SELECT DISTINCT ', ' + CONVERT(varchar(12), v.VENTI_ID_AFFRE) FROM v2.VENTILATION AS v
                      WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT FOR XML PATH('')), 1, 2, '') AS Affaires,
               STUFF((SELECT ' / ' + m.ENCMT_MODE_PAIEMENT FROM v2.ENCAISSEMENT AS m WHERE m.ENCMT_REMIS = e.ENCMT_REMIS
                      GROUP BY m.ENCMT_MODE_PAIEMENT ORDER BY m.ENCMT_MODE_PAIEMENT FOR XML PATH('')), 1, 3, '') AS RemisModes,
               rem.Montant AS RemisMontant, rem.Nombre AS RemisNombre,
               COUNT(*) OVER () AS Total
        FROM v2.ENCAISSEMENT AS e
        INNER JOIN fac.ModePaiement AS mp ON mp.Code = e.ENCMT_MODE_PAIEMENT
        LEFT JOIN fac.Banque AS b ON b.Id = mp.IdBanque
        LEFT JOIN soc.Compte AS u ON u.IdV2 = e.ENCMT_ID_UTLST
        OUTER APPLY (SELECT SUM(x.ENCMT_MONTANT) AS Montant, COUNT(*) AS Nombre FROM v2.ENCAISSEMENT AS x WHERE x.ENCMT_REMIS = e.ENCMT_REMIS) AS rem
        WHERE mp.Code <> 'REG' AND (b.Id IS NOT NULL OR (mp.IdBanque IS NULL AND mp.EstActif = 1 AND e.ENCMT_REMIS IS NULL)) /*filtres*/
        ORDER BY CASE WHEN b.Id IS NULL THEN 1 ELSE 0 END, b.Code, CONVERT(varchar(10), e.ENCMT_DATE_ENCAISSEMENT, 10), u.CompteWindows, e.ENCMT_ID_ENCMT
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, Filtres(new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, Filtres(recherche, aujourdhui), plafond, ct);

    internal static FiltresRecherche Filtres(RechercheEcran recherche, DateTime aujourdhui)
    {
        var f = new FiltresRecherche();
        int? numero = recherche.Critere(CritereNumero) is { } saisi
            ? int.TryParse(saisi.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var lu) ? lu : -1 : null;
        if (numero is { } n) f.Ajouter("e.ENCMT_REMIS = @remis", ("@remis", n));
        else
        {
            var (du, au) = CriteresBanque.Periode(recherche.Critere(CritereDu), recherche.Critere(CritereAu), aujourdhui);
            f.Ajouter("e.ENCMT_DATE_ENCAISSEMENT >= @du AND e.ENCMT_DATE_ENCAISSEMENT < @auExclu", ("@du", du), ("@auExclu", au.AddDays(1)));
        }
        if (recherche.Critere(CritereBanque) is { } banque && !banque.Equals("Toutes", StringComparison.OrdinalIgnoreCase))
            f.Ajouter("b.Code = @banque", ("@banque", banque));
        if (recherche.Critere(CritereMode) is { } mode && !mode.Equals("Tous", StringComparison.OrdinalIgnoreCase))
            f.Ajouter("e.ENCMT_MODE_PAIEMENT = @mode OR mp.Libelle = @mode", ("@mode", mode));
        else f.Ajouter("e.ENCMT_MODE_PAIEMENT <> 'PV'");
        if (CriteresBanque.Utilisateur(recherche.Critere(CritereUtilisateur)) is { } u) f.Ajouter("u.CompteWindows = @login", ("@login", u));
        if (numero is null && !CriteresBanque.Coche(recherche.Critere(CritereRemis))) f.Ajouter("e.ENCMT_REMIS IS NULL");
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("e.ENCMT_DESIGNATION_PAYEUR LIKE @texte OR e.ENCMT_NUMERO_TITRE LIKE @texte OR EXISTS (SELECT 1 FROM v2.VENTILATION AS v " +
                      "WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT AND CONVERT(varchar(12), v.VENTI_ID_AFFRE) LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return f;
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var montant = CriteresConsultation.Decimal(r, "ENCMT_MONTANT");
        var remis = CriteresConsultation.EntierDe(r, "ENCMT_REMIS");
        var comptabilise = FormeLigne.DateDe(r, "ENCMT_DATE_COMPTABILISATION") is not null;
        var nombre = CriteresConsultation.EntierDe(r, "RemisNombre") ?? 0;
        var leRemis = $"remis n° {remis} - {FormeLigne.Texte(r, "RemisModes")} - {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "RemisMontant") ?? 0m)} " +
                      $"({nombre} encaissement{(nombre > 1 ? "s" : "")})";
        var banque = FormeLigne.Texte(r, "CodeBanque");
        var (etat, suite) = banque.Length == 0 ? ("AFaire", "ne peut pas être remis : son mode de paiement n'a pas de banque associée")
            : remis is null ? ("AFaire", "à remettre") : comptabilise ? ("Validee", $"{leRemis} · comptabilisé") : ("EnCours", leRemis);
        var affaires = FormeLigne.Texte(r, "Affaires");
        return new LigneLue(LecteurGestionCommerciale.NomEncaissement(FormeLigne.Texte(r, "LibelleMode"), FormeLigne.Texte(r, "ENCMT_NUMERO_TITRE"), montant),
            FormeLigne.Joindre(banque.Length > 0 ? $"banque {banque}" : "sans banque", $"encaissé le {FormeLigne.Date(FormeLigne.DateDe(r, "ENCMT_DATE_ENCAISSEMENT"))}",
                FormeLigne.Texte(r, "ENCMT_DESIGNATION_PAYEUR"), affaires.Length > 0 ? (affaires.Contains(',') ? $"affaires {affaires}" : $"affaire {affaires}") : null,
                FormeLigne.Texte(r, "Login") is { Length: > 0 } l ? $"par {l}" : null, suite),
            GroupesEncaissement.DuType(FormeLigne.Texte(r, "TypeMode")), etat, []) { Id = FormeLigne.Texte(r, "ENCMT_ID_ENCMT") };
    }
}

/// <summary>« Banques » (PROC_GESTBANQ) : la table BANQUE (voir l'en-tête) et la fiche d'une banque.</summary>
internal sealed class LecteurBanques : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_GESTBANQ";

    internal const string SectionBanque = "Banque", SectionLc = "Lettres-chèques";
    internal const string ColCode = "Code", ColNom = "Nom", ColCompte = "Compte", ColAdresse = "Adresse", ColComplement = "Complément", ColCp = "Code postal",
                          ColVille = "Ville", ColLc = "Lettres-chèques", ColCompteur = "N° de la prochaine lettre-chèque", ColModele = "Modèle de lettre-chèque",
                          ColLcNotif = "Lettres-chèques des notifications", ColLcFour = "Lettres-chèques des fournisseurs";

    /// <summary>Les modèles de lettre-chèque de FrmGestBanq (cmdValider_Click :88-112) : le libellé de la liste et son fichier.</summary>
    internal static readonly IReadOnlyList<(string Libelle, string Fichier)> Modeles =
    [
        ("Standard", "Expresso_LC_Standard"), ("CDC", "Expresso_LC_CDC"), ("La Poste", "Expresso_LC_LaPoste"), ("Banque Populaire", "Expresso_LC_BP"),
        ("Crédit Mutuel", "Expresso_LC_CredMut"), ("Crédit Agricole", "Expresso_LC_CA"), ("HSBC", "Expresso_LC_HSBC"), ("Banque Rhône-Alpes", "Expresso_LC_BRA"),
        ("CIC", "Expresso_LC_CIC"), ("SMC", "Expresso_LC_SMC"), ("BNP", "Expresso_LC_BNP"),
    ];

    internal static string ModeleLibelle(string fichier) => Modeles.FirstOrDefault(m => m.Fichier.Equals(fichier, StringComparison.OrdinalIgnoreCase)).Libelle ?? "";

    public IReadOnlyCollection<string> Criteres { get; } = [ColCode, ColNom, ColCompte];

    private const string Colonnes = """
        b.Id, b.Code, b.Nom, b.NumeroCompte, b.LigneAdresse, b.SuiteAdresse, b.CodePostal, b.Localite,
        b.EstPourLettreCheque, b.CompteurLettreCheque, b.ModeleLettreCheque, b.EstPourLettreChequeNotification, b.EstPourLettreChequeFournisseur,
        (SELECT COUNT(*) FROM fac.ModePaiement AS m WHERE m.IdBanque = b.Id) AS Modes
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("b.Code LIKE @texte OR b.Nom LIKE @texte OR b.NumeroCompte LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(ColCode) is { } c) f.Ajouter("b.Code LIKE @code", ("@code", FormeLigne.Contient(c)));
        if (recherche.Critere(ColNom) is { } n) f.Ajouter("b.Nom LIKE @nom", ("@nom", FormeLigne.Contient(n)));
        if (recherche.Critere(ColCompte) is { } p) f.Ajouter("b.NumeroCompte LIKE @compte", ("@compte", FormeLigne.Contient(p)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, $"SELECT TOP (@plafond) {Colonnes}, COUNT(*) OVER () AS Total FROM fac.Banque AS b WHERE b.Usage = 'Greffe' {f.EnSuite} ORDER BY b.Code, b.Id",
            Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));

    private static string[] Valeurs(SqlDataReader r) =>
    [
        FormeLigne.Texte(r, "Code"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "NumeroCompte"), FormeLigne.Texte(r, "LigneAdresse"),
        FormeLigne.Texte(r, "SuiteAdresse"), FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Localite"),
        FormeLigne.Case(CriteresConsultation.Vrai(r, "EstPourLettreCheque")), FormeLigne.Texte(r, "CompteurLettreCheque"), ModeleLibelle(FormeLigne.Texte(r, "ModeleLettreCheque")),
        FormeLigne.Case(CriteresConsultation.Vrai(r, "EstPourLettreChequeNotification")), FormeLigne.Case(CriteresConsultation.Vrai(r, "EstPourLettreChequeFournisseur")),
    ];

    private static LigneLue Ligne(SqlDataReader r)
    {
        var compte = FormeLigne.Texte(r, "NumeroCompte");
        var modes = Convert.ToInt32(r["Modes"], CultureInfo.InvariantCulture);
        var etat = compte.Length == 0 ? "AFaire" : modes == 0 ? "EnCours" : "Validee";
        return new LigneLue(FormeLigne.Texte(r, "Code"),
            FormeLigne.Joindre(FormeLigne.Texte(r, "Nom"), compte.Length > 0 ? $"compte {compte}" : "sans compte",
                modes == 0 ? "sans mode de paiement" : $"{modes} mode{(modes > 1 ? "s" : "")} de paiement",
                CriteresConsultation.Vrai(r, "EstPourLettreCheque") ? $"lettres-chèques n° {FormeLigne.Texte(r, "CompteurLettreCheque")}" : null),
            "Banques", etat, []) { Id = FormeLigne.Texte(r, "Id"), Valeurs = Valeurs(r) };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        await using var r = await LectureV2.LireAsync(baseGreffe, $"SELECT {Colonnes} FROM fac.Banque AS b WHERE b.Usage = 'Greffe' AND b.Id = @id", ct, new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        var v = Valeurs(r);
        ChampFiche M(string libelle, string valeur) => new(libelle, valeur) { Modifiable = true };
        return new FicheEcran(Procedure, id, v[0],
        [
            new SectionFiche(SectionBanque, [M(ColCode, v[0]), M(ColNom, v[1]), M(ColCompte, v[2])]),
            new SectionFiche(SectionLc, [M(ColLc, v[7]), M(ColCompteur, v[8]), M(ColModele, v[9])]),
        ]);
    }
}

/// <summary>« Journal de caisse » (PROC_JCAISSE) : les encaissements de la période (voir l'en-tête).</summary>
internal sealed class LecteurJournalCaisse : IRechercheEcran
{
    public string Procedure => "PROC_JCAISSE";

    internal const string CriterePeriode = "Période", CritereUtilisateur = "Utilisateur", CritereReg = "Régularisations", CritereRbt = "Remboursements",
                          CritereEspeces = "Espèces seulement", CritereTri = "Tri";
    internal const string TriUtilisateur = "Par utilisateur", TriMode = "Par mode de paiement", TriMontant = "Par montant", TriDate = "Par date";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePeriode, CritereUtilisateur, CritereReg, CritereRbt, CritereEspeces, CritereTri];

    // Une ligne par encaissement, sous les jointures de RIG v2 : au moins une ventilation sur une affaire et un client de la base.
    private const string Requete = """
        SELECT TOP (@plafond) e.ENCMT_ID_ENCMT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_MONTANT, e.ENCMT_DESIGNATION_BANQUE, e.ENCMT_NUMERO_TITRE, e.ENCMT_MODE_PAIEMENT,
               e.ENCMT_DATE_COMPTABILISATION, e.ENCMT_REMIS, mp.TypeMode,
               CASE mp.TypeMode WHEN 'RBT' THEN v.ClientNom ELSE e.ENCMT_DESIGNATION_PAYEUR END AS Payeur,
               STUFF((SELECT DISTINCT ', ' + CONVERT(varchar(12), vt.VENTI_ID_AFFRE) FROM v2.VENTILATION AS vt INNER JOIN rcs.Affaire AS a ON a.Id = vt.VENTI_ID_AFFRE
                      INNER JOIN fac.ClientNomme AS c ON c.Id = vt.VENTI_ID_CLIEN WHERE vt.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT FOR XML PATH('')), 1, 2, '') AS Affaires,
               u.CompteWindows AS Login,
               COUNT(*) OVER () AS Total
        FROM v2.ENCAISSEMENT AS e
        INNER JOIN fac.ModePaiement AS mp ON mp.Code = e.ENCMT_MODE_PAIEMENT
        CROSS APPLY (SELECT TOP (1) c.Nom AS ClientNom FROM v2.VENTILATION AS vt INNER JOIN rcs.Affaire AS a ON a.Id = vt.VENTI_ID_AFFRE
                     INNER JOIN fac.ClientNomme AS c ON c.Id = vt.VENTI_ID_CLIEN WHERE vt.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT ORDER BY vt.VENTI_ID_VENTI) AS v
        LEFT JOIN soc.Compte AS u ON u.IdV2 = e.ENCMT_ID_UTLST
        WHERE e.ENCMT_DATE_ENCAISSEMENT >= @du AND e.ENCMT_DATE_ENCAISSEMENT < @auExclu /*filtres*/
        ORDER BY /*tri*/
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (sql, parametres) = Lecture(recherche, aujourdhui, plafond);
        return LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, parametres);
    }

    /// <summary>La requête des lignes (au plus <paramref name="plafond"/>) et ses paramètres : l'écran la lit plafonnée, l'écrivain
    /// (EcrivainJournalCaisse) la relit sans plafond sur les critères du geste, pour compter et totaliser TOUT le journal comme RIG v2.</summary>
    internal static (string Sql, SqlParameter[] Parametres) Lecture(RechercheEcran recherche, DateTime aujourdhui, int plafond)
    {
        var (du, au) = CriteresBanque.Periode(recherche.Critere(CriterePeriode), aujourdhui);
        var tri = recherche.Critere(CritereTri) ?? TriUtilisateur;
        var f = Filtres(recherche, tri);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("e.ENCMT_DESIGNATION_PAYEUR LIKE @texte OR e.ENCMT_NUMERO_TITRE LIKE @texte OR e.ENCMT_DESIGNATION_BANQUE LIKE @texte",
                ("@texte", FormeLigne.Contient(recherche.Texte)));
        var ordre = tri == TriDate
            ? "YEAR(e.ENCMT_DATE_ENCAISSEMENT), MONTH(e.ENCMT_DATE_ENCAISSEMENT), DAY(e.ENCMT_DATE_ENCAISSEMENT), e.ENCMT_MONTANT, e.ENCMT_ID_ENCMT"
            : "e.ENCMT_MONTANT, e.ENCMT_ID_ENCMT";
        return (Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal).Replace("/*tri*/", ordre, StringComparison.Ordinal),
            f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@du", du), new SqlParameter("@auExclu", au.AddDays(1))));
    }

    /// <summary>Les filtres de m_PreparerRecordset (frmJournalCaisse.frm:131-157), hors période ; partagés avec l'écrivain.</summary>
    internal static FiltresRecherche Filtres(RechercheEcran recherche, string tri)
    {
        var f = new FiltresRecherche();
        var reg = CriteresBanque.Coche(recherche.Critere(CritereReg));
        var rbt = CriteresBanque.Coche(recherche.Critere(CritereRbt));
        f.Ajouter((reg, rbt) switch
        {
            (true, true) => "mp.TypeMode = 'REG' OR mp.TypeMode = 'RBT'",
            (false, false) => "mp.TypeMode <> 'REG' AND mp.TypeMode <> 'RBT'",
            (true, false) => "mp.TypeMode = 'REG'",
            _ => "mp.TypeMode = 'RBT'",
        });
        // L'utilisateur par son login ; un login inconnu ne rend rien (« ENCMT_ID_UTLST = -1 », :147-149).
        if (CriteresBanque.Utilisateur(recherche.Critere(CritereUtilisateur)) is { } login)
            f.Ajouter("e.ENCMT_ID_UTLST = ISNULL((SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @login), -1)", ("@login", login));
        if (CriteresBanque.Coche(recherche.Critere(CritereEspeces)) && !reg && tri is TriUtilisateur or TriMode) f.Ajouter("mp.TypeMode = 'ES'");
        return f;
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var montant = CriteresConsultation.Decimal(r, "ENCMT_MONTANT");
        var date = FormeLigne.DateDe(r, "ENCMT_DATE_ENCAISSEMENT");
        var etat = FormeLigne.DateDe(r, "ENCMT_DATE_COMPTABILISATION") is not null ? "Validee"
            : CriteresConsultation.EntierDe(r, "ENCMT_REMIS") is { } n && n != 0 ? "EnCours" : "AFaire";
        var titre = FormeLigne.Texte(r, "ENCMT_NUMERO_TITRE");
        var mode = FormeLigne.Texte(r, "ENCMT_MODE_PAIEMENT");
        return new LigneLue($"Encaissement {FormeLigne.Texte(r, "ENCMT_ID_ENCMT")}",
            FormeLigne.Joindre(mode, CriteresConsultation.Euros(montant), $"le {FormeLigne.Date(date)}", FormeLigne.Texte(r, "Payeur"),
                titre.Length > 0 ? $"titre {titre}" : null, FormeLigne.Texte(r, "Login") is { Length: > 0 } l ? $"par {l}" : null),
            GroupesEncaissement.DuType(FormeLigne.Texte(r, "TypeMode")), etat, [])
        {
            Id = FormeLigne.Texte(r, "ENCMT_ID_ENCMT"),
            Valeurs = [FormeLigne.DateFiche(date), FormeLigne.Texte(r, "Payeur"), CriteresConsultation.MontantFiche(montant), FormeLigne.Texte(r, "ENCMT_DESIGNATION_BANQUE"),
                       titre, mode, FormeLigne.Texte(r, "Affaires"), FormeLigne.Texte(r, "Login")],
        };
    }
}

/// <summary>« Journal des ventes » (PROC_JVENTE) : les articles vendus de la période (voir l'en-tête).</summary>
internal sealed class LecteurJournalVente : IRechercheEcran
{
    public string Procedure => "PROC_JVENTE";

    internal const string CriterePeriode = "Période", CritereUtilisateur = "Utilisateur", CritereClient = "Client (abrégé)", CritereClients = "Clients",
                          CritereInternes = "Exclure les clients internes", CritereTarifes = "Articles tarifés inclus", CritereWeb = "Articles WEB seulement",
                          CritereTva = "Taux de TVA", CritereEdition = "Édition", CritereTri = "Tri";
    internal const string EditionDetaillee = "Détaillée", EditionResumee = "Résumée", EditionFacture = "Par facture", EditionAnalytique = "Analytique",
                          EditionTitre = "Titre seulement", EditionResumeTitre = "Résumé par titre";

    /// <summary>Vrai pour les éditions « Titre seulement » et « Résumé par titre » (optTitre, optResumTitre).</summary>
    internal static bool ParTitre(string? edition) => edition is EditionTitre or EditionResumeTitre;
    internal const string ArticlesFactures = "Articles facturés", Tarifes = "Articles tarifés";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CriterePeriode, CritereUtilisateur, CritereClient, CritereClients, CritereInternes, CritereTarifes, CritereWeb, CritereTva, CritereEdition, CritereTri];

    // Les colonnes de m_PreparerRecordset (:383-428), groupées comme lui (:470-481) : un article par ligne. /*quantite*/, /*ttc*/ et /*ht*/ :
    // l'article tel quel, ou -- éditions par titre -- un TITRE (TI) qui porte la SOMME des articles qui lui sont liés (Montants).
    private const string Requete = """
        SELECT TOP (@plafond) au.ARTUT_ID_ARTUT, au.ARTUT_DATE_CREATION, f.FACTU_DATE_CREATION, au.ARTUT_NUMERO_FACTURE, ISNULL(ar.CodeArticle, au.ARTUT_CODE_ARTICLE) AS Code,
               au.ARTUT_LIBELLE, /*quantite*/ AS ARTUT_QUANTITE, au.ARTUT_PRIX_UHT, /*ttc*/ AS ARTUT_MONTANT_TTC, /*ht*/ AS HtLigne, f.FACTU_MONTANT_TTC,
               au.ARTUT_TAUX_TVA, c.Nom AS ClientNom,
               f.FACTU_DATE_COMPTABILISATION, ar.TypeArticle, ar.Nomenclature,
               COUNT(*) OVER () AS Total
        FROM v2.ARTICLE_UTILISE AS au
        INNER JOIN fac.ClientNomme AS c ON c.Id = au.ARTUT_ID_CLIEN
        LEFT JOIN fac.Article AS ar ON ar.CodeArticle = au.ARTUT_CODE_ARTICLE/*version*/
        LEFT JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE
        INNER JOIN rcs.Affaire AS a ON a.Id = au.ARTUT_ID_AFFRE
        WHERE /*periode*/ /*filtres*/
        GROUP BY au.ARTUT_ID_ARTUT, au.ARTUT_DATE_CREATION, f.FACTU_DATE_CREATION, au.ARTUT_NUMERO_FACTURE, ar.CodeArticle, au.ARTUT_CODE_ARTICLE,
                 au.ARTUT_LIBELLE, au.ARTUT_QUANTITE, au.ARTUT_PRIX_UHT, au.ARTUT_MONTANT_TTC, f.FACTU_MONTANT_TTC, au.ARTUT_TAUX_TVA, c.Nom,
                 f.FACTU_DATE_COMPTABILISATION, ar.TypeArticle, ar.Nomenclature
        ORDER BY /*tri*/
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (sql, parametres) = Lecture(recherche, aujourdhui, plafond);
        return LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, parametres);
    }

    /// <summary>La requête des articles (au plus <paramref name="plafond"/>) et ses paramètres : l'écran la lit plafonnée, l'écrivain
    /// (EcrivainJournalVente) la relit sans plafond sur les critères du geste : le journal imprimé porte TOUS les articles, comme RIG v2.</summary>
    internal static (string Sql, SqlParameter[] Parametres) Lecture(RechercheEcran recherche, DateTime aujourdhui, int plafond)
    {
        var (du, au) = CriteresBanque.Periode(recherche.Critere(CriterePeriode), aujourdhui);
        var (periode, f, ordre) = Requetes(recherche);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("au.ARTUT_CODE_ARTICLE LIKE @texte OR au.ARTUT_LIBELLE LIKE @texte OR au.ARTUT_NUMERO_FACTURE LIKE @texte OR c.Nom LIKE @texte",
                ("@texte", FormeLigne.Contient(recherche.Texte)));
        var (quantite, ttc, ht) = Montants(recherche.Critere(CritereEdition));
        var sql = Requete.Replace("/*periode*/", periode, StringComparison.Ordinal).Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal)
                         .Replace("/*tri*/", ordre, StringComparison.Ordinal).Replace("/*quantite*/", quantite, StringComparison.Ordinal)
                         .Replace("/*ttc*/", ttc, StringComparison.Ordinal).Replace("/*ht*/", ht, StringComparison.Ordinal)
                         .Replace("/*version*/", recherche.Critere(CritereEdition) == EditionAnalytique ? VersionEnVigueur("ar", "au") : "", StringComparison.Ordinal);
        return (sql, f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@du", du), new SqlParameter("@auExclu", au.AddDays(1))));
    }

    /// <summary>
    /// L'ÉDITION ANALYTIQUE ne joint que la VERSION D'ARTICLE EN VIGUEUR (frmJournalVente.frm:840-843 : « and ARTCL_DATE_APPLICATION = (select
    /// max(ARTCL_DATE_APPLICATION) from article where ARTCL_CODE_ARTICLE_RIG = ARTUT_CODE_ARTICLE and ARTCL_DATE_APPLICATION &lt; GETDATE()) ») : un
    /// article du catalogue à plusieurs versions (une nomenclature changée, un tarif à venir) n'y compte qu'une fois, sous sa nomenclature du jour.
    /// Les autres éditions joignent toutes les versions, comme RIG v2. <paramref name="article"/> et <paramref name="utilise"/> : les alias de la
    /// requête (null : les noms de colonnes de RIG v2, pour l'état posé dans la file).
    /// </summary>
    internal static string VersionEnVigueur(string? article, string? utilise)
    {
        var a = article is null ? "" : article + ".";
        var u = utilise is null ? "" : utilise + ".";
        var (table, code, date) = article is null ? ("ARTICLE", "ARTCL_CODE_ARTICLE_RIG", "ARTCL_DATE_APPLICATION") : ("fac.Article", "CodeArticle", "DateApplication");
        return $" AND {a}{date} = (SELECT MAX(v.{date}) FROM {table} AS v WHERE v.{code} = {u}ARTUT_CODE_ARTICLE AND v.{date} < GETDATE())";
    }

    /// <summary>
    /// La quantité, le TTC et le HT d'une ligne. Éditions par titre (m_PreparerRecordset :963-1052, la table ##JOURNAL_VENTES) : un TITRE (TI) porte
    /// la somme des articles qui lui sont liés dans la même facture (ARTUT_ID_TITRE_LIE : TTC, prix x quantité), « Titre seulement » une quantité de
    /// 1 ; les articles liés sont écartés (Requetes). Sinon l'article tel quel (HT = prix x quantité).
    /// </summary>
    internal static (string Quantite, string Ttc, string Ht) Montants(string? edition)
    {
        if (!ParTitre(edition)) return ("au.ARTUT_QUANTITE", "au.ARTUT_MONTANT_TTC", "au.ARTUT_PRIX_UHT * au.ARTUT_QUANTITE");
        const string lies = "FROM v2.ARTICLE_UTILISE AS x WHERE x.ARTUT_ID_TITRE_LIE = au.ARTUT_ID_ARTUT AND x.ARTUT_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE";
        return (edition == EditionTitre ? "1" : "au.ARTUT_QUANTITE",
                $"CASE WHEN ar.TypeArticle = 'TI' THEN ISNULL((SELECT SUM(x.ARTUT_MONTANT_TTC) {lies}), 0) ELSE au.ARTUT_MONTANT_TTC END",
                $"CASE WHEN ar.TypeArticle = 'TI' THEN ISNULL((SELECT SUM(x.ARTUT_PRIX_UHT * x.ARTUT_QUANTITE) {lies}), 0) ELSE au.ARTUT_PRIX_UHT * au.ARTUT_QUANTITE END");
    }

    /// <summary>La période (articles facturés, et tarifés si coché), les filtres et l'ordre de m_PreparerRecordset ; partagés avec l'écrivain.</summary>
    internal static (string Periode, FiltresRecherche Filtres, string Ordre) Requetes(RechercheEcran recherche)
    {
        var facture = "(f.FACTU_DATE_CREATION >= @du AND f.FACTU_DATE_CREATION < @auExclu AND au.ARTUT_NUMERO_FACTURE IS NOT NULL)";
        var periode = CriteresBanque.Coche(recherche.Critere(CritereTarifes))
            ? $"({facture} OR (au.ARTUT_DATE_CREATION >= @du AND au.ARTUT_DATE_CREATION < @auExclu AND au.ARTUT_NUMERO_FACTURE IS NULL))"
            : facture;
        var edition = recherche.Critere(CritereEdition) ?? EditionDetaillee;
        var f = new FiltresRecherche();
        if (recherche.Critere(CritereClient) is { } abrege) f.Ajouter("c.Abrege = @abrege", ("@abrege", abrege));
        else
        {
            switch (recherche.Critere(CritereClients))
            {
                case "PC": f.Ajouter("c.EstComptePc = 1"); break;
                case "WEB": f.Ajouter("c.EstCompteWeb = 1"); break;
                case "Hors PC": f.Ajouter("c.EstComptePc = 0"); break;
            }
            if (CriteresBanque.Coche(recherche.Critere(CritereInternes))) f.Ajouter("ISNULL(c.Groupe, '') <> 'IN'");
        }
        if (CriteresBanque.Coche(recherche.Critere(CritereWeb))) f.Ajouter("au.ARTUT_CODE_ARTICLE = 'WEB'");
        // Éditions par titre : les articles liés à un titre sont dans sa somme (« AND ARTUT_ID_TITRE_LIE IS NULL », :878 et :884).
        if (ParTitre(edition)) f.Ajouter("au.ARTUT_ID_TITRE_LIE IS NULL");
        if (recherche.Critere(CritereUtilisateur) is { } u && CriteresBanque.Utilisateur(u) is { } login)
            f.Ajouter((edition == EditionFacture ? "f.FACTU_ID_UTLST" : "au.ARTUT_ID_UTLST") +
                      " = ISNULL((SELECT TOP (1) IdV2 FROM soc.Compte WHERE CompteWindows = @login), -1)", ("@login", login));
        if (recherche.Critere(CritereTva) is { } tva && !tva.Equals("Tous", StringComparison.OrdinalIgnoreCase)
            && decimal.TryParse(tva.TrimEnd('%').Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var taux))
        {
            f.Ajouter("au.ARTUT_TAUX_TVA = @taux", ("@taux", taux));
            f.Ajouter("au.ARTUT_PRIX_UHT <> 0");
        }
        var ordre = edition == EditionFacture ? "au.ARTUT_NUMERO_FACTURE, au.ARTUT_ID_ARTUT"
            : edition == EditionAnalytique ? "ar.TypeArticle, ar.Nomenclature, au.ARTUT_CODE_ARTICLE, au.ARTUT_ID_ARTUT"
            : recherche.Critere(CritereTri) == "Par article" ? "au.ARTUT_CODE_ARTICLE, au.ARTUT_NUMERO_FACTURE, au.ARTUT_ID_ARTUT"
            : "au.ARTUT_DATE_CREATION, au.ARTUT_NUMERO_FACTURE, au.ARTUT_ID_ARTUT";
        return (periode, f, ordre);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var facture = FormeLigne.Texte(r, "ARTUT_NUMERO_FACTURE");
        var quantite = CriteresConsultation.EntierDe(r, "ARTUT_QUANTITE") ?? 0;
        var prix = CriteresConsultation.Decimal(r, "ARTUT_PRIX_UHT") ?? 0m;
        var ht = decimal.Round(CriteresConsultation.Decimal(r, "HtLigne") ?? prix * quantite, 2);
        var ttc = CriteresConsultation.Decimal(r, "ARTUT_MONTANT_TTC");
        var date = FormeLigne.DateDe(r, "ARTUT_DATE_CREATION");
        var etat = facture.Length == 0 ? "AFaire" : FormeLigne.DateDe(r, "FACTU_DATE_COMPTABILISATION") is not null ? "Validee" : "EnCours";
        var code = FormeLigne.Texte(r, "Code");
        var libelle = FormeLigne.Texte(r, "ARTUT_LIBELLE");
        var client = FormeLigne.Texte(r, "ClientNom");
        return new LigneLue(FormeLigne.Joindre(code, libelle),
            FormeLigne.Joindre(facture.Length > 0 ? $"facture {facture}" : "non facturé", $"le {FormeLigne.Date(date)}", client,
                ht == decimal.Round(prix * quantite, 2) ? $"{quantite} × {CriteresConsultation.Euros(prix)} HT" : $"{CriteresConsultation.Euros(ht)} HT"),
            facture.Length > 0 ? ArticlesFactures : Tarifes, etat, [])
        {
            Id = FormeLigne.Texte(r, "ARTUT_ID_ARTUT"),
            Valeurs = [FormeLigne.DateFiche(date), facture, code, libelle, client, quantite.ToString(CultureInfo.InvariantCulture),
                       CriteresConsultation.MontantFiche(ht), CriteresConsultation.MontantFiche(ttc)],
        };
    }
}

/// <summary>
/// « Suivi des encaissements » (PROC_SUIVIENCAISS) : par compte bancaire, le solde comptable de l'exercice en cours et les encaissements
/// en attente (remis non comptabilisés, non remis). Mode d'emploi : LecteurEcran.cs ; le geste : EcrivainSuiviEncaissements
/// (EcrivainRemisesBanque.cs). Lot 22 du plan-0b5d53ce, 09/12/2026.
///
/// SOURCE (VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) : le menu SUIVIENCAISS (frmLeft.frm:972-975) ouvre
/// frmSuiviEncaiss.frm. L'exercice en cours (m_RecupExoEnCours :157-176) : le DERNIER (par code) des exercices « Ouvert » ou « Pré-clôturé »
/// qui contient maintenant. Les lignes (m_RemplirLsv :106-155) : MODE_PAIEMENT_BANQUE x BANQUE x COMPTA_COMPTE (BANQU_COMPTE =
/// CCPTE_NUMERO_COMPTE), sans les comptes privés (CCPTE_PRIVE) si l'agent n'a pas l'habilitation EXPBANKSPE (soc.Droit, comme
/// EditionsEtatsV2.ProcessusAutoriseAsync) ; UNE LIGNE PAR COMPTE, ses modes de paiement joints par « , » (RIG v2 : « ; » ; la lecture d'une base V2
/// refuse tout « ; » dans sa requête, LectureV2). Les montants : le solde comptable
/// (GetSoldeCompte, ModGeneral.bas:1688-1735 : SUM(CLECR_CREDIT) - SUM(CLECR_DEBIT) du compte sur l'exercice, changé de signe, :139) ; les
/// remis non comptabilisés et les non remis (GetSommeEnAttente :178-200 : SUM(ENCMT_MONTANT) non comptabilisé, ENCMT_REMIS renseigné ou
/// non, du mode, encaissé dans l'exercice), additionnés mode par mode ; « solde après remise » = solde + remis ; « solde prévisionnel » =
/// solde + remis + non remis. Sans exercice en cours, RIG v2 prévient (« Aucun exercice ouvert n'a pu être trouvé », Form_Activate :90-94)
/// et ses sommes valent 0 : de même ici ; le geste refuse.
/// GROUPES : « Comptes bancaires » / « Comptes privés ». ETAT : des non remis -> AFaire « À remettre » ; des remis non comptabilisés ->
/// EnCours « À comptabiliser » ; sinon Validee « À jour ». Id = le numéro de compte. Sans agent connu (un banc) : la liste d'un agent sans
/// l'habilitation.
/// </summary>
internal sealed class LecteurSuiviEncaissements : IRechercheEcran, ILectureDeLAgent
{
    public string Procedure => "PROC_SUIVIENCAISS";

    internal const string Bancaires = "Comptes bancaires", Prives = "Comptes privés", Habilitation = "EXPBANKSPE";
    internal const string CritereCompte = "Compte", CritereLibelle = "Libellé";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereCompte, CritereLibelle];

    /// <summary>L'exercice en cours de RIG v2 (m_RecupExoEnCours) : le dernier par code qui contient @maintenant.</summary>
    internal const string Exercice = """
        SELECT TOP (1) Code, DateOuverture AS Du, DateCloture AS Au FROM fac.ExerciceComptable
        WHERE EtatComptable IN ('Ouvert', N'Pré-clôturé') AND @maintenant >= DateOuverture AND CAST(@maintenant AS date) <= DateCloture
        ORDER BY Code DESC
        """;

    /// <summary>Les comptes et leurs sommes ; /*prive*/ retire les comptes privés, /*filtres*/ porte la recherche. Un SELECT seul, sans WITH :
    /// la lecture d'une base V2 n'accepte que lui (LectureV2) ; l'exercice est une table dérivée (TOP (1)).</summary>
    internal static readonly string Requete = $"""
        SELECT TOP (@plafond) c.Compte, c.Libelle, c.Modes, c.Prive, c.Remis, c.NonRemis,
               -(SELECT ISNULL(SUM(l.Credit), 0) - ISNULL(SUM(l.Debit), 0) FROM fac.LigneEcriture AS l CROSS JOIN ({Exercice}) AS exo
                 WHERE l.NumeroCompte = c.Compte AND l.CodeExercice = exo.Code) AS Solde,
               COUNT(*) OVER () AS Total
        FROM (
            SELECT m.Compte, MIN(m.Libelle) AS Libelle, STRING_AGG(m.Mode, ', ') WITHIN GROUP (ORDER BY m.Mode) AS Modes, MAX(m.Prive) AS Prive,
                   SUM(m.Remis) AS Remis, SUM(m.NonRemis) AS NonRemis
            FROM (
                SELECT b.NumeroCompte AS Compte, cc.Libelle AS Libelle, mpb.Code AS Mode, ISNULL(CAST(cc.EstPrive AS int), 0) AS Prive,
                       (SELECT ISNULL(SUM(e.ENCMT_MONTANT), 0) FROM v2.ENCAISSEMENT AS e CROSS JOIN ({Exercice}) AS exo
                        WHERE e.ENCMT_DATE_COMPTABILISATION IS NULL AND e.ENCMT_REMIS IS NOT NULL AND e.ENCMT_MODE_PAIEMENT = mpb.Code
                          AND e.ENCMT_DATE_ENCAISSEMENT >= CAST(exo.Du AS date) AND e.ENCMT_DATE_ENCAISSEMENT < DATEADD(day, 1, CAST(exo.Au AS date))) AS Remis,
                       (SELECT ISNULL(SUM(e.ENCMT_MONTANT), 0) FROM v2.ENCAISSEMENT AS e CROSS JOIN ({Exercice}) AS exo
                        WHERE e.ENCMT_DATE_COMPTABILISATION IS NULL AND e.ENCMT_REMIS IS NULL AND e.ENCMT_MODE_PAIEMENT = mpb.Code
                          AND e.ENCMT_DATE_ENCAISSEMENT >= CAST(exo.Du AS date) AND e.ENCMT_DATE_ENCAISSEMENT < DATEADD(day, 1, CAST(exo.Au AS date))) AS NonRemis
                FROM fac.ModePaiement AS mpb
                INNER JOIN fac.Banque AS b ON b.Id = mpb.IdBanque
                INNER JOIN fac.Compte AS cc ON cc.Code = b.NumeroCompte AND cc.EstActif = 1
                WHERE 1 = 1 /*prive*/) AS m
            GROUP BY m.Compte) AS c
        WHERE 1 = 1 /*filtres*/
        ORDER BY c.Compte
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), false, aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, Filtres(recherche), false, aujourdhui, plafond, ct);

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, Comptes.Appelant agent, RechercheEcran recherche, DateTime aujourdhui, int plafond,
                                            CancellationToken ct)
        => await Lire(baseGreffe, Filtres(recherche), await HabiliteAsync(baseGreffe, agent.Id, ct), aujourdhui, plafond, ct);

    /// <summary>L'habilitation EXPBANKSPE de l'agent (VerifierHabilitationEnSQL, frmSuiviEncaiss.frm:116) : les comptes privés.</summary>
    internal static async Task<bool> HabiliteAsync(SqlConnection baseGreffe, int agent, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, "SELECT COUNT(*) FROM soc.Droit WHERE IdCompte = @agent AND Fonction = @fonction", ct,
            new SqlParameter("@agent", agent), new SqlParameter("@fonction", Habilitation));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    private static FiltresRecherche Filtres(RechercheEcran recherche)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(c.Compte LIKE @texte OR c.Libelle LIKE @texte OR c.Modes LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereCompte) is { } compte) f.Ajouter("c.Compte LIKE @compte", ("@compte", FormeLigne.Contient(compte)));
        if (recherche.Critere(CritereLibelle) is { } libelle) f.Ajouter("c.Libelle LIKE @libelle", ("@libelle", FormeLigne.Contient(libelle)));
        return f;
    }

    internal static string AvecPrive(string requete, bool prives) =>
        requete.Replace("/*prive*/", prives ? "" : " AND ISNULL(CAST(cc.EstPrive AS int), 0) = 0", StringComparison.Ordinal);

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, bool prives, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, AvecPrive(Requete, prives).Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@maintenant", aujourdhui)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var compte = FormeLigne.Texte(r, "Compte");
        var solde = CriteresConsultation.Decimal(r, "Solde") ?? 0m;
        var remis = CriteresConsultation.Decimal(r, "Remis") ?? 0m;
        var nonRemis = CriteresConsultation.Decimal(r, "NonRemis") ?? 0m;
        var etat = nonRemis != 0m ? "AFaire" : remis != 0m ? "EnCours" : "Validee";
        return new LigneLue($"Compte {compte} · {FormeLigne.Texte(r, "Libelle")}",
            FormeLigne.Joindre($"modes {FormeLigne.Texte(r, "Modes")}", $"solde {CriteresConsultation.Euros(solde)}", $"remis à comptabiliser {CriteresConsultation.Euros(remis)}",
                $"non remis {CriteresConsultation.Euros(nonRemis)}", $"prévisionnel {CriteresConsultation.Euros(solde + remis + nonRemis)}"),
            r.GetInt32(r.GetOrdinal("Prive")) != 0 ? Prives : Bancaires, etat, [])
        {
            Id = compte,
            Valeurs = [compte, FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "Modes"), CriteresConsultation.MontantFiche(solde),
                       CriteresConsultation.MontantFiche(remis), CriteresConsultation.MontantFiche(nonRemis), CriteresConsultation.MontantFiche(solde + remis),
                       CriteresConsultation.MontantFiche(solde + remis + nonRemis)],
        };
    }
}
