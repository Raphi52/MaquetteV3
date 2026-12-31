using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES ENCAISSEMENTS DE L'EXPRESSO, LUS DANS LA BASE DU GREFFE (lot 22 du plan-0b5d53ce, « Expresso 3/6 », 08/12/2026). Descripteurs :
// Pont/EcransGeneres/ExpressoEncaissements.cs ; gestes : EcrivainEncaissementsExpresso.cs. Mode d'emploi : LecteurEcran.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso :
//   - « Gestion commerciale » (PROC_GCOM) : FrmGestionGene.frm, la recherche (cmdRechercher_Click :1080-1240) puis l'arbre des affaires et
//     de leurs encaissements (m_RemplirTreeView :1753, ExpandAffaire :1952) : la V3 en montre les ENCAISSEMENTS, un par ligne, avec leurs
//     affaires ventilées. Un encaissement n'est dans l'arbre que par une ventilation sur une affaire (ExpandAffaire) : EXISTS ventilation.
//     Les critères : numéros d'affaire, de demande, de facture (complété comme m_AutoCreeNumFactu, CompletionNumeroFacture), payeur,
//     numéro de chèque, montant, client (abrégé), mode, période d'encaissement. Sans critère, RIG v2 refuse de chercher (:1105-1160) : la
//     liste de la V3 s'ouvre sur les encaissements du jour, la recherche que RIG v2 accepte avec la seule période du jour.
//     REGLE D'ETAT : ENCMT_DATE_COMPTABILISATION renseignée -> Validee « Comptabilisé » ; sinon ENCMT_REMIS non nul et non zéro (Remis <> 0,
//     AllowMiseAJour, FrmSaisieEncmtEvol.frm:3907) -> EnCours « Remis en banque » ; sinon AFaire « Non remis ».
//     GROUPES : le type du mode (R_MODEPAIEME_TYPE) ; un mode absent de MODE_PAIEMENT va en « Autres modes ».
//   - « Chèques rejetés » (PROC_REJET) : frmListeEncmtRejet.frm, ChargeList (:468-526) : « Select * FROM ENCAISSEMENT_RECUS_REJETES WHERE
//     ENCRR_DATE_ENCMT >= <du> AND ENCRR_DATE_ENCMT <= <au> ORDER BY ENCRR_DATE_ENCMT », du 1er janvier de l'année à aujourd'hui (Form_Load
//     :440-466). La recherche de la V3 (texte) porte sur toutes les années. REGLE D'ETAT (le destinataire de la lettre de rejet) : sans
//     client -> AFaire ; client sans adresse -> EnCours ; client et adresse -> Validee.
//   - « Libérer une affaire » (PROC_LIBAFFAIRE) : FrmLibereAffaire.frm, m_RemplirLsv (:181-240) : les affaires dont AFFRE_ID_UTLST_EN_COURS
//     est renseigné, INNER JOIN UTILISATEUR (soc.Compte par IdV2 dans la V3), leurs demandes « N1, N2 » ; ligne « Affaire n° X par
//     CIVILITE PRENOM NOM » (:98). REGLE D'ETAT : une demande au moins -> AFaire, aucune -> EnCours (Validee « Libérée » : sortie de la liste).
// Dans la base V3, CLIENT est fac.ClientNomme (Id = CLIEN_ID_CLIEN) et UTILISATEUR soc.Compte (IdV2 = UTLST_ID_UTLST).
// ============================================================

/// <summary>Le groupe d'un encaissement : le type de son mode de paiement (descripteur, DomaineExpressoEncaissements.GroupesModes).</summary>
internal static class GroupesEncaissement
{
    internal const string Cheques = "Chèques", Especes = "Espèces", Cartes = "Cartes bancaires", Virements = "Virements",
                          Remboursements = "Remboursements", Regularisations = "Régularisations", Autres = "Autres modes";

    internal static string DuType(string? type) => (type ?? "").Trim().ToUpperInvariant() switch
    {
        "CH" => Cheques, "ES" => Especes, "CB" => Cartes, "VI" => Virements, "RBT" => Remboursements, "REG" => Regularisations, _ => Autres,
    };
}

/// <summary>« Gestion commerciale » (PROC_GCOM) : les encaissements trouvés, un par ligne (voir l'en-tête).</summary>
internal sealed class LecteurGestionCommerciale : IRechercheEcran
{
    public string Procedure => "PROC_GCOM";

    internal const string CritereAffaire = "N° d'affaire", CritereFacture = "N° de facture", CritereDemande = "N° de demande", CritereInstance = "N° d'instance", CriterePayeur = "Payeur",
                          CritereCheque = "N° de chèque", CritereMontant = "Montant", CritereClient = "Client", CritereMode = "Mode de paiement",
                          CritereDu = "Encaissé du", CritereAu = "Encaissé au";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereAffaire, CritereFacture, CritereDemande, CritereInstance, CriterePayeur, CritereCheque, CritereMontant, CritereClient, CritereMode, CritereDu, CritereAu];

    private const string Requete = """
        SELECT TOP (@plafond) e.ENCMT_ID_ENCMT, e.ENCMT_MONTANT, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_DESIGNATION_PAYEUR, e.ENCMT_NUMERO_TITRE,
               e.ENCMT_MODE_PAIEMENT, e.ENCMT_DESIGNATION_BANQUE, e.ENCMT_DATE_COMPTABILISATION, e.ENCMT_REMIS, e.ENCMT_COMMENTAIRE,
               mp.Libelle AS Mode, mp.TypeMode AS TypeMode,
               STUFF((SELECT DISTINCT ', ' + CONVERT(varchar(12), v.VENTI_ID_AFFRE) FROM v2.VENTILATION AS v
                      WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT AND v.VENTI_ID_AFFRE IS NOT NULL FOR XML PATH('')), 1, 2, '') AS Affaires,
               (SELECT TOP (1) LTRIM(RTRIM(CONCAT(c.Nom, ' ', c.Prenom))) FROM v2.VENTILATION AS v INNER JOIN fac.ClientNomme AS c ON c.Id = v.VENTI_ID_CLIEN
                WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT ORDER BY v.VENTI_ID_VENTI) AS Client,
               u.CompteWindows AS Utilisateur,
               COUNT(*) OVER () AS Total
        FROM v2.ENCAISSEMENT AS e
        LEFT JOIN fac.ModePaiement AS mp ON mp.Code = e.ENCMT_MODE_PAIEMENT
        LEFT JOIN soc.Compte AS u ON u.IdV2 = e.ENCMT_ID_UTLST
        WHERE EXISTS (SELECT 1 FROM v2.VENTILATION AS v WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT AND v.VENTI_ID_AFFRE IS NOT NULL) /*filtres*/
        ORDER BY e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_ID_ENCMT
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        f.Ajouter("e.ENCMT_DATE_ENCAISSEMENT >= @du AND e.ENCMT_DATE_ENCAISSEMENT < @auExclu", ("@du", aujourdhui.Date), ("@auExclu", aujourdhui.Date.AddDays(1)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        // Le numéro d'instance saisi devient le numéro de rôle complet, avant toute lecture ; sans catégorie de rôle connue, rien ne répond.
        if (recherche.Critere(CritereInstance) is { } instance)
            recherche = recherche with { Criteres = new Dictionary<string, string>(recherche.Criteres) { [CritereInstance] = await NumeroInstanceSaisi.CompleterAsync(baseGreffe, instance, aujourdhui.Year, ct) ?? "?" } };
        // L'arbre des affaires nommées par un numéro d'affaire, de facture, de demande ou d'instance (ArbreGestionCommerciale.cs) : l'affaire, ses demandes,
        // tarifications, factures et avoirs, puis ses encaissements (ceux-ci) et leurs ventilations -- l'ordre des nœuds d'ExpandAffaire.
        var encaissements = await ChercherEncaissementsAsync(baseGreffe, recherche, aujourdhui, plafond, ct);
        var affaires = await ArbreGestionCommerciale.AffairesAsync(baseGreffe, recherche, aujourdhui, ct);
        if (affaires.Count == 0) return encaissements;
        var etats = encaissements.Lignes.Where(l => l.Id is not null).GroupBy(l => l.Id!).ToDictionary(g => g.Key, g => g.First().Etat);
        var (arbre, ventilations) = await ArbreGestionCommerciale.LignesAsync(baseGreffe, affaires, etats, ct);
        return new LignesLues([.. arbre, .. encaissements.Lignes, .. ventilations], encaissements.Total + arbre.Count + ventilations.Count);
    }

    private static Task<LignesLues> ChercherEncaissementsAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("e.ENCMT_DESIGNATION_PAYEUR LIKE @texte OR e.ENCMT_NUMERO_TITRE LIKE @texte OR e.ENCMT_DESIGNATION_BANQUE LIKE @texte " +
                      "OR e.ENCMT_COMMENTAIRE LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (CriteresConsultation.Entier(recherche.Critere(CritereAffaire)) is { } affaire)
            f.Ajouter("EXISTS (SELECT 1 FROM v2.VENTILATION AS v WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT AND v.VENTI_ID_AFFRE = @affaire)", ("@affaire", affaire));
        else if (recherche.Critere(CritereAffaire) is not null) f.Ajouter("1 = 0");
        if (recherche.Critere(CritereFacture) is { } facture)
            f.Ajouter("EXISTS (SELECT 1 FROM v2.VENTILATION AS v INNER JOIN rcs.Demande AS d ON d.IdAffaire = v.VENTI_ID_AFFRE " +
                      "INNER JOIN v2.FACTURE AS fa ON fa.FACTU_NUM_DEMANDE = d.NumeroDemande WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT AND fa.FACTU_NUMERO_FACTURE = @facture)",
                ("@facture", CompletionNumeroFacture.Completer(facture, aujourdhui.Year)));
        if (recherche.Critere(CritereDemande) is { } demande)
            f.Ajouter("EXISTS (SELECT 1 FROM v2.VENTILATION AS v INNER JOIN rcs.Demande AS d ON d.IdAffaire = v.VENTI_ID_AFFRE " +
                      "WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT AND d.NumeroDemande = @demande)", ("@demande", demande));
        if (recherche.Critere(CritereInstance) is { } instance)
            f.Ajouter("EXISTS (SELECT 1 FROM v2.VENTILATION AS v INNER JOIN pcol.Instance AS i ON i.IdAffaire = v.VENTI_ID_AFFRE " +
                      "WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT AND i.NumeroRole = @instance)", ("@instance", instance));
        if (recherche.Critere(CriterePayeur) is { } payeur) f.Ajouter("e.ENCMT_DESIGNATION_PAYEUR LIKE @payeur", ("@payeur", FormeLigne.Contient(payeur)));
        if (recherche.Critere(CritereCheque) is { } cheque) f.Ajouter("e.ENCMT_NUMERO_TITRE LIKE @cheque", ("@cheque", FormeLigne.Contient(cheque)));
        if (recherche.Critere(CritereMontant) is { } texteMontant)
        {
            if (CriteresConsultation.Montant(texteMontant) is { } montant) f.Ajouter("e.ENCMT_MONTANT = @montant", ("@montant", montant));
            else f.Ajouter("1 = 0");
        }
        if (recherche.Critere(CritereClient) is { } client)
            f.Ajouter("EXISTS (SELECT 1 FROM v2.VENTILATION AS v INNER JOIN fac.ClientNomme AS c ON c.Id = v.VENTI_ID_CLIEN " +
                      "WHERE v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT AND c.Abrege = @client)", ("@client", client));
        if (recherche.Critere(CritereMode) is { } mode)
            f.Ajouter("e.ENCMT_MODE_PAIEMENT = @mode OR mp.Libelle = @mode", ("@mode", mode));
        Periode(f, recherche.Critere(CritereDu), recherche.Critere(CritereAu));
        return Lire(baseGreffe, f, plafond, ct);
    }

    /// <summary>La période d'encaissement : du jour 0 h, au lendemain du jour de fin exclu (les bornes de FrmGestionGene, « 23:59:59 »). Une
    /// borne qui ne se lit pas ne rend rien.</summary>
    internal static void Periode(FiltresRecherche f, string? du, string? au)
    {
        if (du is not null)
        {
            if (CriteresConsultation.Date(du) is { } d) f.Ajouter("e.ENCMT_DATE_ENCAISSEMENT >= @du", ("@du", d));
            else f.Ajouter("1 = 0");
        }
        if (au is not null)
        {
            if (CriteresConsultation.Date(au) is { } a) f.Ajouter("e.ENCMT_DATE_ENCAISSEMENT < @auExclu", ("@auExclu", a.AddDays(1)));
            else f.Ajouter("1 = 0");
        }
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    /// <summary>Le nom d'un encaissement : son mode, son numéro de titre et son montant (« Chèque n° 0045871 · 850,00 € »).</summary>
    internal static string NomEncaissement(string mode, string titre, decimal? montant)
        => FormeLigne.Joindre($"{(mode.Length > 0 ? mode : "Encaissement")}{(titre.Length > 0 ? " n° " + titre : "")}", CriteresConsultation.Euros(montant));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var id = FormeLigne.Texte(r, "ENCMT_ID_ENCMT");
        var montant = CriteresConsultation.Decimal(r, "ENCMT_MONTANT");
        var comptabilise = FormeLigne.DateDe(r, "ENCMT_DATE_COMPTABILISATION");
        var remis = CriteresConsultation.EntierDe(r, "ENCMT_REMIS") is { } n && n != 0 ? n : (int?)null;
        var (etat, suite) = comptabilise is { } c ? ("Validee", $"comptabilisé le {FormeLigne.Date(c)}")
            : remis is { } numero ? ("EnCours", $"remis n° {numero}") : ("AFaire", "non remis");
        var affaires = FormeLigne.Texte(r, "Affaires");
        var precisions = FormeLigne.Joindre($"encaissé le {FormeLigne.Date(FormeLigne.DateDe(r, "ENCMT_DATE_ENCAISSEMENT"))}",
            FormeLigne.Texte(r, "ENCMT_DESIGNATION_PAYEUR"), FormeLigne.Texte(r, "ENCMT_DESIGNATION_BANQUE"),
            affaires.Length > 0 ? (affaires.Contains(',') ? $"affaires {affaires}" : $"affaire {affaires}") : null,
            FormeLigne.Texte(r, "Client") is { Length: > 0 } client ? $"client {client}" : null,
            FormeLigne.Texte(r, "Utilisateur") is { Length: > 0 } u ? $"par {u}" : null, suite, FormeLigne.Texte(r, "ENCMT_COMMENTAIRE"));
        return new LigneLue(NomEncaissement(FormeLigne.Texte(r, "Mode"), FormeLigne.Texte(r, "ENCMT_NUMERO_TITRE"), montant), precisions,
            GroupesEncaissement.DuType(FormeLigne.Texte(r, "TypeMode")), etat, []) { Id = id };
    }
}

/// <summary>« Chèques rejetés » (PROC_REJET) : ENCAISSEMENT_RECUS_REJETES (voir l'en-tête) ; la fiche d'une ligne, pour sa modification.</summary>
internal sealed class LecteurChequesRejetes : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_REJET";

    internal const string SectionCheque = "Chèque", SectionRejet = "Rejet";
    internal const string ColTitre = "N° de titre", ColDate = "Date de l'encaissement", ColMontant = "Montant", ColMotif = "Motif du rejet",
                          ColPayeur = "Payeur", ColBanque = "Banque", ColClient = "Client", ColAdresse = "Adresse du client";
    internal const string Groupe = "Chèques rejetés";

    public IReadOnlyCollection<string> Criteres { get; } = [ColTitre, ColPayeur, ColMotif, ColClient];

    private const string Colonnes = """
        r.ENCRR_ID_ENCRR, r.ENCRR_NUM_TITRE, r.ENCRR_DATE_ENCMT, r.ENCRR_MONTANT, r.ENCRR_RAISON_REJET, r.ENCRR_DESIGNATION_PAYEUR,
        r.ENCRR_DESIGNATION_BANQUE, r.ENCRR_CLIENT, r.ENCRR_CLIENT_ADRESSE, r.ENCRR_DATE_CREATION
        """;

    private static readonly string Requete = $"""
        SELECT TOP (@plafond) {Colonnes}, COUNT(*) OVER () AS Total
        FROM v2.ENCAISSEMENT_RECUS_REJETES AS r
        WHERE 1 = 1 /*filtres*/
        ORDER BY r.ENCRR_DATE_ENCMT, r.ENCRR_ID_ENCRR
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        // Du 1er janvier de l'année à aujourd'hui (frmListeEncmtRejet.frm:440-466), bornes comprises.
        var f = new FiltresRecherche();
        f.Ajouter("r.ENCRR_DATE_ENCMT >= @du AND r.ENCRR_DATE_ENCMT < @auExclu",
            ("@du", new DateTime(aujourdhui.Year, 1, 1)), ("@auExclu", aujourdhui.Date.AddDays(1)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("r.ENCRR_NUM_TITRE LIKE @texte OR r.ENCRR_DESIGNATION_PAYEUR LIKE @texte OR r.ENCRR_RAISON_REJET LIKE @texte OR r.ENCRR_CLIENT LIKE @texte",
                ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(ColTitre) is { } t) f.Ajouter("r.ENCRR_NUM_TITRE LIKE @titre", ("@titre", FormeLigne.Contient(t)));
        if (recherche.Critere(ColPayeur) is { } p) f.Ajouter("r.ENCRR_DESIGNATION_PAYEUR LIKE @payeur", ("@payeur", FormeLigne.Contient(p)));
        if (recherche.Critere(ColMotif) is { } m) f.Ajouter("r.ENCRR_RAISON_REJET LIKE @motif", ("@motif", FormeLigne.Contient(m)));
        if (recherche.Critere(ColClient) is { } c) f.Ajouter("r.ENCRR_CLIENT LIKE @client", ("@client", FormeLigne.Contient(c)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var titre = FormeLigne.Texte(r, "ENCRR_NUM_TITRE");
        var date = FormeLigne.DateDe(r, "ENCRR_DATE_ENCMT");
        var montant = CriteresConsultation.Decimal(r, "ENCRR_MONTANT");
        var client = FormeLigne.Texte(r, "ENCRR_CLIENT");
        var adresse = FormeLigne.Texte(r, "ENCRR_CLIENT_ADRESSE");
        var etat = client.Length == 0 ? "AFaire" : adresse.Length == 0 ? "EnCours" : "Validee";
        return new LigneLue($"Chèque {titre}",
            FormeLigne.Joindre($"encaissé le {FormeLigne.Date(date)}", CriteresConsultation.Euros(montant), FormeLigne.Texte(r, "ENCRR_DESIGNATION_PAYEUR"),
                FormeLigne.Texte(r, "ENCRR_RAISON_REJET"), client.Length > 0 ? $"lettre à {client}" : "destinataire à saisir"),
            Groupe, etat, [])
        {
            Id = FormeLigne.Texte(r, "ENCRR_ID_ENCRR"),
            Valeurs = [titre, FormeLigne.DateFiche(date), CriteresConsultation.MontantFiche(montant), FormeLigne.Texte(r, "ENCRR_RAISON_REJET"),
                       FormeLigne.Texte(r, "ENCRR_DESIGNATION_PAYEUR"), FormeLigne.Texte(r, "ENCRR_DESIGNATION_BANQUE"), client, adresse],
        };
    }

    /// <summary>La fiche d'un rejet : le chèque (lu seulement : zones grisées de frmEncmt_Rejet en modification, Form_Activate :364-377) et
    /// le rejet (le motif, le client et son adresse : ce que cmdValider_Click « ModFrm » réécrit, :296-311).</summary>
    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        await using var r = await LectureV2.LireAsync(baseGreffe, $"SELECT {Colonnes} FROM v2.ENCAISSEMENT_RECUS_REJETES AS r WHERE r.ENCRR_ID_ENCRR = @id", ct,
            new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        return new FicheEcran(Procedure, id, $"Chèque {FormeLigne.Texte(r, "ENCRR_NUM_TITRE")}",
        [
            new SectionFiche(SectionCheque,
            [
                new ChampFiche(ColTitre, FormeLigne.Texte(r, "ENCRR_NUM_TITRE")),
                new ChampFiche(ColDate, FormeLigne.DateFiche(FormeLigne.DateDe(r, "ENCRR_DATE_ENCMT"))),
                new ChampFiche(ColMontant, CriteresConsultation.MontantFiche(CriteresConsultation.Decimal(r, "ENCRR_MONTANT"))),
                new ChampFiche(ColPayeur, FormeLigne.Texte(r, "ENCRR_DESIGNATION_PAYEUR")),
                new ChampFiche(ColBanque, FormeLigne.Texte(r, "ENCRR_DESIGNATION_BANQUE")),
            ]),
            new SectionFiche(SectionRejet,
            [
                new ChampFiche(ColMotif, FormeLigne.Texte(r, "ENCRR_RAISON_REJET")) { Modifiable = true },
                new ChampFiche(ColClient, FormeLigne.Texte(r, "ENCRR_CLIENT")) { Modifiable = true },
                new ChampFiche(ColAdresse, FormeLigne.Texte(r, "ENCRR_CLIENT_ADRESSE")) { Modifiable = true },
            ]),
        ]);
    }
}

/// <summary>« Libérer une affaire » (PROC_LIBAFFAIRE) : les affaires verrouillées (voir l'en-tête).</summary>
internal sealed class LecteurAffairesVerrouillees : IRechercheEcran
{
    public string Procedure => "PROC_LIBAFFAIRE";

    internal const string AvecDemande = "Avec une demande", SansDemande = "Sans demande";
    internal const string CritereAffaire = "N° d'affaire", CritereUtilisateur = "Utilisateur", CritereDemande = "Demande";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereAffaire, CritereUtilisateur, CritereDemande];

    private const string Requete = """
        SELECT TOP (@plafond) a.Id, c.Civilite, c.Prenom, c.Nom,
               STUFF((SELECT ', ' + d.NumeroDemande FROM rcs.Demande AS d WHERE d.IdAffaire = a.Id
                      ORDER BY d.Id FOR XML PATH(''), TYPE).value('.', 'varchar(max)'), 1, 2, '') AS Demandes,
               COUNT(*) OVER () AS Total
        FROM rcs.Affaire AS a
        INNER JOIN soc.Compte AS c ON c.Id = a.IdCompteEnCours
        WHERE a.IdCompteEnCours IS NOT NULL /*filtres*/
        ORDER BY a.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("CONVERT(varchar(12), a.Id) LIKE @texte OR c.Nom LIKE @texte OR c.Prenom LIKE @texte " +
                      "OR EXISTS (SELECT 1 FROM rcs.Demande AS d WHERE d.IdAffaire = a.Id AND d.NumeroDemande LIKE @texte)",
                ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(CritereAffaire) is { } affaire)
        {
            if (CriteresConsultation.Entier(affaire) is { } n) f.Ajouter("a.Id = @affaire", ("@affaire", n));
            else f.Ajouter("1 = 0");
        }
        if (recherche.Critere(CritereUtilisateur) is { } u)
            f.Ajouter("c.Nom LIKE @utilisateur OR c.Prenom LIKE @utilisateur OR c.CompteWindows LIKE @utilisateur", ("@utilisateur", FormeLigne.Contient(u)));
        if (recherche.Critere(CritereDemande) is { } d)
            f.Ajouter("EXISTS (SELECT 1 FROM rcs.Demande AS d WHERE d.IdAffaire = a.Id AND d.NumeroDemande LIKE @demande)",
                ("@demande", FormeLigne.Contient(d)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r)
    {
        var id = FormeLigne.Texte(r, "Id");
        var demandes = FormeLigne.Texte(r, "Demandes");
        // « Affaire n° X par CIVILITE PRENOM NOM » (FrmLibereAffaire.frm:98).
        var qui = string.Join(" ", new[] { FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Prenom"), FormeLigne.Texte(r, "Nom") }.Where(m => m.Length > 0));
        return new LigneLue($"Affaire n° {id} par {qui}",
            demandes.Length == 0 ? "aucune demande" : demandes.Contains(',') ? $"demandes {demandes}" : $"demande {demandes}",
            demandes.Length > 0 ? AvecDemande : SansDemande, demandes.Length > 0 ? "AFaire" : "EnCours", []) { Id = id };
    }
}

/// <summary>
/// « Encaissements non utilisés » (PROC_NONUTIL) : les encaissements ventilés qu'aucune facture n'a consommés. Mode d'emploi : LecteurEcran.cs ;
/// geste : EcrivainEncaissementsNonUtilises (EcrivainEncaissementsExpresso.cs). Lot 22 du plan-0b5d53ce, 09/12/2026.
///
/// SOURCE (VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) : le menu NONUTIL (frmLeft.frm:925-928, « Trait.
/// périodiques ») ouvre frm_EncmtNonUtilise.frm (classe frmEncmtNonUtilise). « Visualiser » (cmdImprimer_Click :543-559) :
///   - CalculerAffaires (:244-336) : par affaire et client de leurs ventilations, la somme ventilée moins les factures TTC du client sur les
///     demandes de l'affaire, des clients qui ne sont pas en compte, ou du client d'attente 99999999 (:271-272) ; les ventilations de la
///     période (« sur date d'encaissement », le défaut : VENTI_DATE_VENTILATION du jour « du » à minuit au jour « au » inclus), ou des
///     affaires FACTURÉES dans la période (« sur date d'affaire » : FACTU_DATE_CREATION, :266-270) ; gardées : au-dessus du rompu (txtRompu,
///     GRPAR_ROMPU, Form_Load :571-582 : STRICTEMENT, :297) ;
///   - TraitNonUtil (:338-415) : « Seulement ceux qui ne sont pas à rembourser » écarte les affaires terminées (VerifFinAffaire,
///     ModGeneral.bas:2448-2487) d'un client autre que le client d'attente ; puis TOUTES les ventilations du couple (pas seulement celles de la
///     période), par date et encaissement : les négatives s'ajoutent aux factures ; les positives sont consommées dans l'ordre ; une ventilation
///     pas ou en partie consommée donne une ligne -- son affaire, sa date, le nom du client (« (Payeur : … ) » pour le client d'attente),
///     son compte, le titre et le mode de l'encaissement, le montant ventilé, la part non utilisée, « X » si l'affaire est terminée (à
///     rembourser) et le client n'est pas le client d'attente.
/// La liste s'ouvre VIDE : la fenêtre de RIG v2 n'a pas de liste, « Visualiser » calcule et imprime ; la V3 calcule sur les critères (du
/// 1er du mois à aujourd'hui par défaut, m_dtpInitialiser :599-616) et montre les lignes avant de les imprimer.
/// ÉCART NOMMÉ : une ventilation sans affaire est écartée (RIG v2 s'arrête sur « Invalid use of Null » en passant VENTI_ID_AFFRE à TraitNonUtil).
/// GROUPES : « À rembourser » (X) / « Non utilisés ». ÉTAT : à rembourser -> AFaire ; sinon EnCours « Affaire en cours ». Id = la ventilation.
/// </summary>
internal sealed class LecteurEncaissementsNonUtilises : IRechercheEcran
{
    public string Procedure => "PROC_NONUTIL";

    internal const string CriterePeriode = "Période", CritereDateAffaire = "Sur date d'affaire", CritereRompu = "Montant des rompus",
                          CriterePasARembourser = "Seulement ceux qui ne sont pas à rembourser", CritereDetail = "Affichage détaillé";
    internal const string GroupeARembourser = "À rembourser", GroupeNonUtilises = "Non utilisés";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePeriode, CritereDateAffaire, CritereRompu, CriterePasARembourser, CritereDetail];

    /// <summary>Une ventilation pas (ou en partie) consommée par les factures (StructEncmtNonUtil, :228-238).</summary>
    internal sealed record NonUtilise(int Ventilation, int Affaire, DateTime? Date, string Nom, string Compte, string Titre, string Mode,
        decimal Encaisse, decimal NonUtil, bool ARembourser)
    {
        public string Id => Ventilation.ToString(CultureInfo.InvariantCulture);
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (Rompu(recherche.Critere(CritereRompu)) is not { } rompu)
            rompu = recherche.Critere(CritereRompu) is null ? await RompuGreffeAsync(baseGreffe, null, ct) : -1m;
        if (rompu < 0m) return new LignesLues([], 0);
        var (du, au) = Periode(recherche.Critere(CriterePeriode), aujourdhui);
        var lus = await CalculerAsync(baseGreffe, null, du, au, CriteresBanque.Coche(recherche.Critere(CritereDateAffaire)), rompu,
            CriteresBanque.Coche(recherche.Critere(CriterePasARembourser)), ct);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            var t = recherche.Texte.Trim();
            lus = [.. lus.Where(l => l.Nom.Contains(t, StringComparison.OrdinalIgnoreCase) || l.Titre.Contains(t, StringComparison.OrdinalIgnoreCase)
                                     || l.Compte.Contains(t, StringComparison.OrdinalIgnoreCase) || l.Affaire.ToString(CultureInfo.InvariantCulture) == t)];
        }
        return new LignesLues([.. lus.Take(plafond).Select(Ligne)], lus.Count);
    }

    /// <summary>La période « du|au » ; vide : du 1er du mois à aujourd'hui (m_dtpInitialiser :599-616) ; une borne illisible prend sa valeur par défaut.</summary>
    internal static (DateTime Du, DateTime Au) Periode(string? periode, DateTime aujourdhui)
    {
        var bornes = (periode ?? "").Split('|');
        var du = CriteresConsultation.Date(bornes[0]) ?? new DateTime(aujourdhui.Year, aujourdhui.Month, 1);
        var au = (bornes.Length > 1 ? CriteresConsultation.Date(bornes[1]) : null) ?? aujourdhui;
        return (du.Date, au.Date);
    }

    /// <summary>Le rompu saisi (txtRompu_Validate :696-706 : un nombre) ; null s'il n'est pas un nombre.</summary>
    internal static decimal? Rompu(string? saisi) => string.IsNullOrWhiteSpace(saisi) ? null : CriteresConsultation.Montant(saisi);

    /// <summary>GRPAR_ROMPU (Form_Load :571-582), 0 sans paramètre.</summary>
    internal static async Task<decimal> RompuGreffeAsync(SqlConnection cnx, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) CONVERT(varchar(40), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_ROMPU'", cnx, tx);
        return CriteresConsultation.Montant(Convert.ToString(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture)) ?? 0m;
    }

    /// <summary>CalculerAffaires puis TraitNonUtil (voir l'en-tête), dans l'ordre de RIG v2 : affaire, client, puis date et encaissement.</summary>
    internal static async Task<List<NonUtilise>> CalculerAsync(SqlConnection cnx, SqlTransaction? tx, DateTime du, DateTime au, bool surDateAffaire,
        decimal rompu, bool pasARembourser, CancellationToken ct)
    {
        var periode = surDateAffaire
            ? "v.VENTI_ID_AFFRE IN (SELECT DISTINCT dp.IdAffaire FROM rcs.Demande AS dp INNER JOIN v2.FACTURE AS fp ON fp.FACTU_NUM_DEMANDE = dp.NumeroDemande " +
              "WHERE fp.FACTU_DATE_CREATION >= @du AND fp.FACTU_DATE_CREATION < @auExclu)"
            : "v.VENTI_DATE_VENTILATION >= @du AND v.VENTI_DATE_VENTILATION < @auExclu";
        // VerifFinAffaire (ModGeneral.bas:2455-2457), mot pour mot : une demande hors V/T/R/O/X, ou un article non facturé du client.
        var articles = await LecteurLettresChequesGroupees.TableAsync(cnx, tx, "v2.ARTICLE_UTILISE", ct);
        var enCours = articles
            ? "EXISTS (SELECT 1 FROM rcs.Demande AS dd LEFT JOIN v2.ARTICLE_UTILISE AS au2 ON au2.ARTUT_ID_AFFRE = dd.IdAffaire WHERE dd.IdAffaire = g.Affaire " +
              "AND (dd.Etat NOT IN ('V', 'T', 'R', 'O', 'X') OR (au2.ARTUT_NUMERO_FACTURE IS NULL AND au2.ARTUT_ID_CLIEN = g.Client)))"
            : "EXISTS (SELECT 1 FROM rcs.Demande AS dd WHERE dd.IdAffaire = g.Affaire AND dd.Etat NOT IN ('V', 'T', 'R', 'O', 'X'))";
        var sql = $"""
            SELECT g.Affaire, g.Client, g.SommeFact, CASE WHEN {enCours} THEN 0 ELSE 1 END AS FinAffaire,
                   CASE WHEN c.NumeroCompte = '99999999' THEN 1 ELSE 0 END AS Attente, c.Nom, c.NumeroCompte,
                   v.VENTI_ID_VENTI, v.VENTI_MONTANT, v.VENTI_DATE_VENTILATION, e.ENCMT_NUMERO_TITRE, e.ENCMT_MODE_PAIEMENT, e.ENCMT_DESIGNATION_PAYEUR
            FROM (SELECT v.VENTI_ID_AFFRE AS Affaire, v.VENTI_ID_CLIEN AS Client, SUM(v.VENTI_MONTANT) AS SommeVentil,
                         ISNULL((SELECT SUM(f.FACTU_MONTANT_TTC) FROM v2.FACTURE AS f INNER JOIN rcs.Demande AS d ON d.NumeroDemande = f.FACTU_NUM_DEMANDE
                                 WHERE d.IdAffaire = v.VENTI_ID_AFFRE AND f.FACTU_ID_CLIEN = v.VENTI_ID_CLIEN), 0) AS SommeFact
                  FROM v2.VENTILATION AS v INNER JOIN fac.ClientNomme AS cg ON cg.Id = v.VENTI_ID_CLIEN
                  WHERE {periode} AND v.VENTI_ID_AFFRE IS NOT NULL AND (cg.Type <> 'C' OR cg.NumeroCompte = '99999999')
                  GROUP BY v.VENTI_ID_AFFRE, v.VENTI_ID_CLIEN) AS g
            INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_AFFRE = g.Affaire AND v.VENTI_ID_CLIEN = g.Client
            INNER JOIN fac.ClientNomme AS c ON c.Id = v.VENTI_ID_CLIEN
            INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT
            WHERE g.SommeVentil - g.SommeFact > @rompu
            ORDER BY g.Affaire, g.Client, v.VENTI_DATE_VENTILATION, v.VENTI_ID_ENCMT, v.VENTI_ID_VENTI
            """;
        var couples = new List<(int Affaire, int Client, decimal Fact, bool Fin, bool Attente, List<(int Id, decimal Montant, DateTime? Date, string Nom, string Compte, string Titre, string Mode)> Ventils)>();
        await using (var cmd = new SqlCommand(sql, cnx, tx))
        {
            cmd.Parameters.AddRange([new SqlParameter("@du", du.Date), new SqlParameter("@auExclu", au.Date.AddDays(1)), new SqlParameter("@rompu", rompu)]);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var affaire = r.GetInt32(0);
                var client = r.GetInt32(1);
                if (couples.Count == 0 || couples[^1].Affaire != affaire || couples[^1].Client != client)
                    couples.Add((affaire, client, CriteresConsultation.Decimal(r, "SommeFact") ?? 0m, Convert.ToInt32(r["FinAffaire"], CultureInfo.InvariantCulture) == 1,
                        Convert.ToInt32(r["Attente"], CultureInfo.InvariantCulture) == 1, []));
                var attente = couples[^1].Attente;
                var nom = FormeLigne.Texte(r, "Nom");
                couples[^1].Ventils.Add((Convert.ToInt32(r["VENTI_ID_VENTI"], CultureInfo.InvariantCulture), CriteresConsultation.Decimal(r, "VENTI_MONTANT") ?? 0m,
                    FormeLigne.DateDe(r, "VENTI_DATE_VENTILATION"), attente ? $"{nom} (Payeur : {FormeLigne.Texte(r, "ENCMT_DESIGNATION_PAYEUR")})" : nom,
                    FormeLigne.Texte(r, "NumeroCompte"), FormeLigne.Texte(r, "ENCMT_NUMERO_TITRE"), FormeLigne.Texte(r, "ENCMT_MODE_PAIEMENT")));
            }
        }
        var lignes = new List<NonUtilise>();
        foreach (var (affaire, _, fact, fin, attente, ventils) in couples)
        {
            // « Seulement ceux qui ne sont pas à rembourser » (:346-349) : une affaire terminée, hors client d'attente, est écartée.
            if (pasARembourser && fin && !attente) continue;
            var totalFact = fact - ventils.Where(v => v.Montant < 0m).Sum(v => v.Montant);
            var consomme = 0m;
            foreach (var v in ventils.Where(v => v.Montant > 0m))
            {
                decimal? nonUtil = null;
                if (consomme >= totalFact) nonUtil = v.Montant;
                else if (consomme + v.Montant > totalFact) { nonUtil = v.Montant - totalFact + consomme; consomme = totalFact; }
                else consomme += v.Montant;
                if (nonUtil is { } n)
                    lignes.Add(new NonUtilise(v.Id, affaire, v.Date, v.Nom, v.Compte, v.Titre, v.Mode, v.Montant, n, fin && !attente));
            }
        }
        return lignes;
    }

    private static LigneLue Ligne(NonUtilise l)
    {
        var precisions = FormeLigne.Joindre(l.Nom, l.Date is { } d ? $"ventilé le {FormeLigne.Date(d)}" : null, $"encaissé {CriteresConsultation.Euros(l.Encaisse)}",
            $"non utilisé {CriteresConsultation.Euros(l.NonUtil)}", l.Titre.Length > 0 ? $"titre {l.Titre}" : null, l.Mode.Length > 0 ? l.Mode : null);
        return new LigneLue($"Affaire {l.Affaire.ToString(CultureInfo.InvariantCulture)}", precisions, l.ARembourser ? GroupeARembourser : GroupeNonUtilises,
            l.ARembourser ? "AFaire" : "EnCours", [])
        {
            Id = l.Id,
            Valeurs = [l.Affaire.ToString(CultureInfo.InvariantCulture), FormeLigne.DateFiche(l.Date), l.Nom, l.Compte, l.Titre, l.Mode,
                       CriteresConsultation.MontantFiche(l.Encaisse), CriteresConsultation.MontantFiche(l.NonUtil), l.ARembourser ? "X" : ""],
        };
    }
}
