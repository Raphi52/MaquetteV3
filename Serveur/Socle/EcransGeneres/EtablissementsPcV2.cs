using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurProceduresCollectives;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// La section « Établissements de la PC » de la fiche PROC_MPC : l'étape ETP_ETABLISSEMENT_PC de RIG v2, sur une PC ou une prévention. Lot 30 du
/// plan-0b5d53ce (08/12/2026) : la modification des dates, du nombre de salariés, du NIC, de l'enseigne, du sigle, du nom commercial et de l'activité ;
/// lot 48 (10/12/2026) : tout le reste de l'étape (le type d'adresse, le code NAF, l'origine des fonds, le mode d'exploitation et leurs textes, le code
/// greffe et le n° de gestion hors ressort, la case « commercial », l'adresse prise dans l'annuaire et recopiée à la PC, l'AJOUT d'un établissement,
/// l'EFFACEMENT d'une valeur), l'établissement d'une prévention, et les avertissements BODACC sur l'activité.
///
/// SOURCE (ancien RIG) : ETP_ETABLISSEMENT_PC / OPE_ETABLISSEMENT_PC.cs (Rig_Etape_Instance\PROCEDURE_COLLECTIVE\Saisie\ETP_ETABLISSEMENT_PC) :
///   - les champs (LinkDonneesAndMajTitre, :77-94 ; OPE_ETABLISSEMENT_PC.Designer.cs) : type d'adresse (ComboTypeAdresse, OBLIGATOIRE, Designer:211),
///     commercial, dates de début et de fin, nombre de salariés (chiffres seulement, Designer:125), NIC, ADRESSE (Ult_Adresse : une adresse de l'annuaire
///     des adresses, ADRESSE_BASE = rec.Adresse de la V3), code greffe HR, n° de gestion HR, activité, enseigne, sigle, nom commercial, code NAF,
///     origine des fonds et son texte, mode d'exploitation et son texte ; une liste de référence par combo (TYPE_ADRESSE, CODE_GREFFE, CODE_NAF,
///     ORIGINE_FONDS, MODE_EXPLOITATION) ;
///   - la date de fin ne précède pas la date de début (Dates_VerifierSaisie, :66-72) ;
///   - UpdateAdressePC (:105-114, appelée à chaque changement d'adresse, ETBPC_ID_ADRBS_AfterChangementValeur :116) : l'adresse de l'établissement
///     d'ordre 1 est COPIÉE à la PC (PRCLL_ID_ADRBS) ou à la prévention (PREVE_ID_ADRBS) -- une adresse effacée l'efface aussi, et DoVerifier refuse
///     ensuite la PC sans adresse (OPE_PROCEDURE_COLLECTIVE.cs:867-872, contrôle 4 de l'écrivain) ;
///   - l'AJOUT (MetierCardinaliteMaximum = 99, Designer ; ChangementMetierBase :172-180 : ETBPC_ETAT_INFO « 1 ») : la sauvegarde
///     (ProcedureCollective.Sauve, ProcedureCollective.cs:3087-3096 ; Prevention.Sauve, Prevention.cs:2425-2432) numérote 1..n les établissements qui ont
///     un type d'adresse, dans l'ordre de leur rang, l'ajouté en dernier, et pose ETBPC_ID_PRCLL (ou ETBPC_ID_PREVE) ; EtablissementPC.Sauve
///     (EtablissementPC.cs:248-257) n'écrit que les colonnes posées : un champ non saisi reste NULL ;
///   - un champ vidé dans RIG v2 s'efface (NULL) : la V3 le fait par « Valeur à effacer » (une saisie vide ne touche rien, la fiche n'envoie que les
///     saisies) ; le type d'adresse, obligatoire, ne s'efface pas ;
///   - DoVerifier (:229-263) : les avertissements BODACC sur l'activité de l'établissement d'ordre 1 d'une PC (ProcedureCollective.VerifierActivitePC :
///     vide, sauts de ligne, un point seul, points successifs). Ils ne bloquent pas (ErreurValidation.Warning, FrmRapportVerification.cs:117) : la V3
///     les ajoute au message du geste, mot pour mot.
/// Un refus (date, nombre, longueur, liste, adresse illisible) passe en rouge au champ, sans rien écrire. RIG v2 tronque silencieusement un texte trop long
/// (TronquageAuto) ; la V3 le refuse en le disant.
/// L'établissement à modifier se choisit en COCHANT sa ligne dans le tableau (ChampFiche.Choix, lot 48) : son n° remplit « N° de l'établissement à modifier ».
/// </summary>
internal static class EtablissementsPcV2
{
    /// <summary>La section de la fiche, son tableau et ses saisies (lot 30 du 08/12/2026, complétées au lot 48 du 10/12/2026).</summary>
    internal const string Section = "Établissements de la PC", ChampEtablissements = "Établissements de la procédure",
                          ChampNumero = "N° de l'établissement à modifier", ChampAjouter = "Ajouter un établissement",
                          ChampTypeAdresse = "Nouveau type d'adresse", ChampAdresse = "Nouvelle adresse", ChampCommercial = "Commercial",
                          ChampDebut = "Nouvelle date de début", ChampFin = "Nouvelle date de fin", ChampSalaries = "Nouveau nombre de salariés",
                          ChampNic = "Nouveau NIC", ChampEnseigne = "Nouvelle enseigne", ChampSigle = "Nouveau sigle", ChampNomCommercial = "Nouveau nom commercial",
                          ChampActivite = "Nouvelle activité", ChampNaf = "Nouveau code NAF", ChampOrigineFonds = "Nouvelle origine des fonds",
                          ChampTexteOrigine = "Nouveau texte de l'origine des fonds", ChampModeExploitation = "Nouveau mode d'exploitation",
                          ChampTexteExploitation = "Nouveau texte du mode d'exploitation", ChampCodeGreffe = "Nouveau code greffe HR",
                          ChampGestionHr = "Nouveau n° de gestion HR", ChampEffacer = "Valeur à effacer";

    /// <summary>Les champs qui portent une valeur de l'établissement (tous sauf le n°, l'ajout et l'effacement).</summary>
    private static readonly string[] ChampsValeurs =
    [
        ChampTypeAdresse, ChampAdresse, ChampCommercial, ChampDebut, ChampFin, ChampSalaries, ChampNic, ChampEnseigne, ChampSigle, ChampNomCommercial,
        ChampActivite, ChampNaf, ChampOrigineFonds, ChampTexteOrigine, ChampModeExploitation, ChampTexteExploitation, ChampCodeGreffe, ChampGestionHr,
    ];

    /// <summary>Les saisies de la section, comme clés « Section › Libellé » (GesteEcran.Cle).</summary>
    internal static readonly string[] Saisies =
        [.. new[] { ChampNumero, ChampAjouter, ChampEffacer }.Concat(ChampsValeurs).Select(c => GesteEcran.Cle(Section, c))];

    /// <summary>Ce que « Valeur à effacer » propose (son libellé dans la liste) et la colonne qu'il vide ; l'adresse vide aussi celle de la PC (ordre 1).
    /// Le type d'adresse, obligatoire (Designer:211), n'y est pas.</summary>
    internal static readonly (string Libelle, string Colonne, string Champ)[] Effacables =
    [
        ("Adresse", "ETBPC_ID_ADRBS", ChampAdresse), ("Commercial", "ETBPC_COMMERCIAL", ChampCommercial), ("Date de début", "ETBPC_DATE_DEBUT", ChampDebut),
        ("Date de fin", "ETBPC_DATE_FIN", ChampFin), ("Nombre de salariés", "ETBPC_NB_SALARIES", ChampSalaries), ("NIC", "ETBPC_NIC", ChampNic),
        ("Enseigne", "ETBPC_ENSEIGNE", ChampEnseigne), ("Sigle", "ETBPC_SIGLE", ChampSigle), ("Nom commercial", "ETBPC_NOM_COMMERCIAL", ChampNomCommercial),
        ("Activité", "ETBPC_ACTIVITE", ChampActivite), ("Code NAF", "ETBPC_CODE_NAF", ChampNaf), ("Origine des fonds", "ETBPC_ORIGINE_FONDS", ChampOrigineFonds),
        ("Texte de l'origine des fonds", "ETBPC_TEXTE_ORIGINE", ChampTexteOrigine), ("Mode d'exploitation", "ETBPC_MODE_EXPLOITATION", ChampModeExploitation),
        ("Texte du mode d'exploitation", "ETBPC_TEXTE_EXPLOITATION", ChampTexteExploitation), ("Code greffe HR", "ETBPC_CODE_GREFFE", ChampCodeGreffe),
        ("N° de gestion HR", "ETBPC_NUM_GESTION_HORS_RESSORT", ChampGestionHr),
    ];

    /// <summary>Un établissement de la PC ou de la prévention : son identifiant, son rang, et les colonnes de l'étape.</summary>
    internal sealed record Etablissement(int Id, short? Ordre, string TypeAdresse, DateTime? Debut, DateTime? Fin, int? Salaries, string Nic,
                                         string Enseigne, string Sigle, string NomCommercial, string Activite)
    {
        public bool? Commercial { get; init; }
        public int? IdAdresse { get; init; }
        /// <summary>L'adresse lue dans l'annuaire (rec.Adresse), « voie, code postal commune » ; vide sans adresse.</summary>
        public string Adresse { get; init; } = "";
        public string CodeNaf { get; init; } = "";
        public string OrigineFonds { get; init; } = "";
        public string TexteOrigine { get; init; } = "";
        public string ModeExploitation { get; init; } = "";
        public string TexteExploitation { get; init; } = "";
        public string CodeGreffe { get; init; } = "";
        public string GestionHr { get; init; } = "";
        /// <summary>L'établissement d'une extension (ETBPC_ID_DBTAT, DebiteurLie) : VerifierActivitePC ne porte pas sur lui.</summary>
        public bool Extension { get; init; }
    }

    /// <summary>
    /// Une modification (Cible) ou un ajout (Cible null) : le rang de l'établissement, les colonnes à écrire et leur valeur avant et après, l'adresse
    /// (prise dans l'annuaire, ou à y créer) et sa copie à la PC (l'établissement d'ordre 1, UpdateAdressePC).
    /// </summary>
    internal sealed record Modification(Etablissement? Cible, int Rang, IReadOnlyList<(string Colonne, string Libelle, object? Valeur)> Colonnes,
                                        IReadOnlyDictionary<string, string> Avant, IReadOnlyDictionary<string, string> Apres)
    {
        /// <summary>L'adresse saisie qui n'est pas dans l'annuaire : créée à l'écriture (rec.Adresse).</summary>
        public FacturationV2.AdresseSaisie? AdresseACreer { get; init; }
        /// <summary>L'adresse de l'annuaire reprise telle quelle.</summary>
        public int? IdAdresse { get; init; }
        /// <summary>L'adresse de l'établissement change (posée ou effacée).</summary>
        public bool AdresseChange { get; init; }
        /// <summary>L'adresse change sur l'établissement d'ordre 1 : elle se copie à la PC ou à la prévention.</summary>
        public bool CopieAdressePc => AdresseChange && Rang == 1;
        /// <summary>L'établissement garde (ou reçoit) une adresse après le geste.</summary>
        public bool AvecAdresseApres => AdresseACreer is not null || IdAdresse is not null;
        /// <summary>Les établissements à renuméroter avant l'ajout (ProcedureCollective.Sauve : 1..n dans l'ordre), leur id et leur rang nouveau.</summary>
        public IReadOnlyList<(int Id, short Rang)> Renumerotes { get; init; } = [];
        /// <summary>Les avertissements BODACC de l'activité de l'établissement d'ordre 1 (VerifierActivitePC), mot pour mot.</summary>
        public IReadOnlyList<string> Avertissements { get; init; } = [];
    }

    /// <summary>« voie, code postal commune » d'une ligne de rec.Adresse (numéro, type et nom de voie, son complément, puis code postal et localité) ;
    /// une partie vide n'a pas sa virgule. fix-ok: cause lue sur la copie de dev le 10/12/2026 (rec.Adresse 141054, sans voie) -- « , 38160 SAINT-VERAND ».</summary>
    internal const string AdresseLue = """
        CASE WHEN a.Id IS NULL THEN NULL ELSE
            ISNULL(NULLIF(LTRIM(RTRIM(CONCAT(NULLIF(RTRIM(a.NumeroVoie), '') + ' ', NULLIF(RTRIM(a.TypeVoie), '') + ' ', RTRIM(a.NomVoie)))), '') + ', ', '')
            + ISNULL(NULLIF(RTRIM(a.SuiteAdresse), '') + ', ', '') + LTRIM(RTRIM(CONCAT(RTRIM(a.CodePostal), ' ', RTRIM(a.Localite)))) END
        """;

    /// <summary>Les établissements de la PC (ETBPC_ID_PRCLL) ou de la prévention (ETBPC_ID_PREVE), dans l'ordre de leur rang (ETBPC_NUM_ORDRE).</summary>
    internal static async Task<IReadOnlyList<Etablissement>> LireAsync(SqlConnection cn, SqlTransaction? tx, ProcedureLue p, CancellationToken ct)
    {
        var liste = new List<Etablissement>();
        var sql = $"""
            SELECT e.ETBPC_ID_ETBPC AS Id, e.ETBPC_NUM_ORDRE AS Ordre, ISNULL(RTRIM(e.ETBPC_TYPE_ADRESSE), '') AS TypeAdresse,
                   e.ETBPC_DATE_DEBUT AS DateDebut, e.ETBPC_DATE_FIN AS DateFin, e.ETBPC_NB_SALARIES AS Salaries,
                   ISNULL(RTRIM(e.ETBPC_NIC), '') AS Nic, ISNULL(RTRIM(e.ETBPC_ENSEIGNE), '') AS Enseigne, ISNULL(RTRIM(e.ETBPC_SIGLE), '') AS Sigle,
                   ISNULL(RTRIM(e.ETBPC_NOM_COMMERCIAL), '') AS NomCommercial, ISNULL(e.ETBPC_ACTIVITE, '') AS Activite,
                   e.ETBPC_COMMERCIAL AS Commercial, e.ETBPC_ID_ADRBS AS IdAdresse, ISNULL({AdresseLue}, '') AS Adresse,
                   ISNULL(RTRIM(e.ETBPC_CODE_NAF), '') AS CodeNaf, ISNULL(RTRIM(e.ETBPC_ORIGINE_FONDS), '') AS OrigineFonds,
                   ISNULL(e.ETBPC_TEXTE_ORIGINE, '') AS TexteOrigine, ISNULL(RTRIM(e.ETBPC_MODE_EXPLOITATION), '') AS ModeExploitation,
                   ISNULL(e.ETBPC_TEXTE_EXPLOITATION, '') AS TexteExploitation, ISNULL(RTRIM(e.ETBPC_CODE_GREFFE), '') AS CodeGreffe,
                   ISNULL(RTRIM(e.ETBPC_NUM_GESTION_HORS_RESSORT), '') AS GestionHr, CASE WHEN e.ETBPC_ID_DBTAT IS NULL THEN 0 ELSE 1 END AS Extension
            FROM v2.ETABLISSEMENT_PC AS e
            LEFT JOIN rec.Adresse AS a ON a.Id = e.ETBPC_ID_ADRBS
            WHERE e.ETBPC_ID_{(p.Pc ? "PRCLL" : "PREVE")} = @id ORDER BY e.ETBPC_NUM_ORDRE, e.ETBPC_ID_ETBPC
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", p.Id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            liste.Add(new(Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), r["Ordre"] is short o ? o : null, FormeLigne.Texte(r, "TypeAdresse"),
                FormeLigne.DateDe(r, "DateDebut"), FormeLigne.DateDe(r, "DateFin"), r["Salaries"] is int s ? s : null, FormeLigne.Texte(r, "Nic"),
                FormeLigne.Texte(r, "Enseigne"), FormeLigne.Texte(r, "Sigle"), FormeLigne.Texte(r, "NomCommercial"), FormeLigne.Texte(r, "Activite"))
            {
                Commercial = r["Commercial"] is bool c ? c : null, IdAdresse = r["IdAdresse"] is int a ? a : null, Adresse = FormeLigne.Texte(r, "Adresse"),
                CodeNaf = FormeLigne.Texte(r, "CodeNaf"), OrigineFonds = FormeLigne.Texte(r, "OrigineFonds"), TexteOrigine = FormeLigne.Texte(r, "TexteOrigine"),
                ModeExploitation = FormeLigne.Texte(r, "ModeExploitation"), TexteExploitation = FormeLigne.Texte(r, "TexteExploitation"),
                CodeGreffe = FormeLigne.Texte(r, "CodeGreffe"), GestionHr = FormeLigne.Texte(r, "GestionHr"),
                Extension = Convert.ToInt32(r["Extension"], CultureInfo.InvariantCulture) == 1,
            });
        return liste;
    }

    /// <summary>Les colonnes du tableau de la fiche (le n° d'abord : la ligne cochée le donne, ChampFiche.Choix).</summary>
    internal static readonly string[] Colonnes =
        ["N°", "Type d'adresse", "Adresse", "Commercial", "Date de début", "Date de fin", "Salariés", "NIC", "Enseigne", "Nom commercial", "Code NAF",
         "Origine des fonds", "Mode d'exploitation", "Code greffe HR", "N° de gestion HR"];

    /// <summary>Les lignes du tableau de la fiche, une par établissement, dans l'ordre des <see cref="Colonnes"/>.</summary>
    internal static string[][] Lignes(IReadOnlyList<Etablissement> liste)
        => [.. liste.Select((e, k) => new[]
        {
            (k + 1).ToString(CultureInfo.InvariantCulture), e.TypeAdresse, e.Adresse, e.Commercial is { } c ? (c ? "oui" : "non") : "",
            FormeLigne.Date(e.Debut), FormeLigne.Date(e.Fin), e.Salaries?.ToString(CultureInfo.InvariantCulture) ?? "", e.Nic, e.Enseigne, e.NomCommercial,
            e.CodeNaf, e.OrigineFonds, e.ModeExploitation, e.CodeGreffe, e.GestionHr,
        })];

    /// <summary>Un refus qui met en rouge le champ « Établissements de la PC › Libellé » et son message.</summary>
    private static IssueGeste Rouge(string libelle, string message) => IssueGeste.Refuser(message, [IssueGeste.Champ(Section, libelle, message)]);

    /// <summary>
    /// Ce que le geste écrit, contrôlé AVANT toute écriture (un refus n'écrit rien ; le champ fautif passe en rouge). Null (sans refus) si aucune saisie.
    /// Une modification porte sur UN établissement, désigné par la ligne cochée (son n°) ; un ajout, sur un établissement nouveau, au rang suivant.
    /// </summary>
    internal static async Task<(Modification? Modification, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, ProcedureLue p,
        IReadOnlyList<Etablissement> liste, CancellationToken ct)
    {
        string Saisie(string libelle) => (geste.Valeur(Section, libelle) ?? "").Trim();
        var numero = Saisie(ChampNumero);
        var ajout = Saisie(ChampAjouter);
        var effacer = Saisie(ChampEffacer);
        var saisis = ChampsValeurs.Where(c => Saisie(c).Length > 0).ToList();
        if (numero.Length == 0 && ajout.Length == 0 && effacer.Length == 0 && saisis.Count == 0) return (null, null);
        if (ajout.Length > 0 && ajout != "oui")
            return (null, Rouge(ChampAjouter, $"« {ChampAjouter} » : « oui » ou vide ({ajout})."));
        var ajouter = ajout == "oui";
        if (ajouter && numero.Length > 0)
            return (null, Rouge(ChampAjouter, $"« {ChampAjouter} » ajoute un établissement nouveau : décochez la ligne de l'établissement n° {numero}, ou décochez l'ajout."));
        if (ajouter && effacer.Length > 0)
            return (null, Rouge(ChampEffacer, $"« {ChampEffacer} » : un établissement ajouté n'a pas encore de valeur à effacer."));
        Etablissement? cible = null;
        var rang = 0;
        if (!ajouter)
        {
            if (numero.Length == 0)
                return (null, Rouge(ChampNumero, $"« {ChampNumero} » : cochez dans le tableau l'établissement à modifier, ou cochez « {ChampAjouter} »."));
            if (!int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out rang) || rang < 1 || rang > liste.Count)
                return (null, Rouge(ChampNumero, $"« {ChampNumero} » : {p.EnMots} n'a pas d'établissement n° {numero}."));
            cible = liste[rang - 1];
            if (saisis.Count == 0 && effacer.Length == 0)
                return (null, IssueGeste.Refuser($"Aucun champ n'est modifié : l'établissement n° {rang} de {p.EnMots} garde ses valeurs."));
        }

        var colonnes = new List<(string Colonne, string Libelle, object? Valeur)>();
        var avant = new Dictionary<string, string>(StringComparer.Ordinal);
        var apres = new Dictionary<string, string>(StringComparer.Ordinal);
        void Ajouter(string colonne, string libelle, object? valeur, string avantTexte, string apresTexte)
        {
            colonnes.Add((colonne, libelle, valeur));
            if (cible is not null) avant[libelle] = avantTexte;
            apres[libelle] = apresTexte;
        }

        // L'effacement d'une valeur (RIG v2 : le champ vidé s'écrit NULL) : une valeur de la liste, pas en même temps qu'une valeur saisie pour ce champ.
        (string Libelle, string Colonne, string Champ)? efface = null;
        if (effacer.Length > 0)
        {
            efface = Effacables.FirstOrDefault(x => string.Equals(x.Libelle, effacer, StringComparison.OrdinalIgnoreCase));
            if (efface is not { Libelle: not null })
                return (null, Rouge(ChampEffacer, $"« {ChampEffacer} » : « {effacer} » n'est pas une valeur de l'établissement qui s'efface (le type d'adresse est obligatoire). " +
                                                  $"Choisissez : {string.Join(", ", Effacables.Select(x => x.Libelle))}."));
            if (Saisie(efface.Value.Champ).Length > 0)
                return (null, Rouge(efface.Value.Champ, $"« {efface.Value.Champ} » est saisi et « {ChampEffacer} » vaut « {efface.Value.Libelle} » : choisissez l'un ou l'autre."));
        }

        // Le type d'adresse : obligatoire (Designer:211), dans TYPE_ADRESSE (ComboTypeAdresse).
        var type = Saisie(ChampTypeAdresse).ToUpperInvariant();
        if (ajouter && type.Length == 0)
            return (null, Rouge(ChampTypeAdresse, $"« {ChampTypeAdresse} » est obligatoire pour un établissement ajouté (RIG v2 : « Type d'adresse », champ obligatoire)."));
        if (type.Length > 0)
        {
            if (await RefusListeAsync(geste, ListeDeCodes.Referentiel("TYPE_ADRESSE"), type, ChampTypeAdresse, "un type d'adresse", ct) is { } refus)
                return (null, refus);
            Ajouter("ETBPC_TYPE_ADRESSE", ChampTypeAdresse, type, cible?.TypeAdresse ?? "", type);
        }

        // Les dates, comme RIG v2 : une date lisible, puis la fin ne précède pas le début (la date saisie, ou effacée, remplace celle de la fiche).
        DateTime? debut = cible?.Debut, fin = cible?.Fin;
        var texteDebut = Saisie(ChampDebut);
        if (texteDebut.Length > 0)
        {
            if (!DateTime.TryParseExact(texteDebut, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return (null, Rouge(ChampDebut, $"« {ChampDebut} » : date illisible ({texteDebut})."));
            debut = d;
        }
        var texteFin = Saisie(ChampFin);
        if (texteFin.Length > 0)
        {
            if (!DateTime.TryParseExact(texteFin, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
                return (null, Rouge(ChampFin, $"« {ChampFin} » : date illisible ({texteFin})."));
            fin = f;
        }
        if (efface?.Colonne == "ETBPC_DATE_DEBUT") debut = null;
        if (efface?.Colonne == "ETBPC_DATE_FIN") fin = null;
        if (debut is { } db && fin is { } df && df < db)
            return (null, Rouge(texteFin.Length > 0 ? ChampFin : ChampDebut, "La date de fin est antérieure à la date de début."));
        if (texteDebut.Length > 0) Ajouter("ETBPC_DATE_DEBUT", ChampDebut, debut, FormeLigne.DateFiche(cible?.Debut), FormeLigne.DateFiche(debut));
        if (texteFin.Length > 0) Ajouter("ETBPC_DATE_FIN", ChampFin, fin, FormeLigne.DateFiche(cible?.Fin), FormeLigne.DateFiche(fin));

        // La case « commercial » (CheckBoxCommercial) : « oui » ou « non ».
        var commercial = Saisie(ChampCommercial).ToLowerInvariant();
        if (commercial.Length > 0)
        {
            if (commercial is not ("oui" or "non"))
                return (null, Rouge(ChampCommercial, $"« {ChampCommercial} » : « oui » ou « non » ({commercial})."));
            Ajouter("ETBPC_COMMERCIAL", ChampCommercial, commercial == "oui", cible?.Commercial is { } c ? (c ? "oui" : "non") : "", commercial);
        }

        // Le nombre de salariés : des chiffres (MetierRegExSaisie « [0-9] », Designer:125).
        var salaries = Saisie(ChampSalaries);
        if (salaries.Length > 0)
        {
            if (!int.TryParse(salaries, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                return (null, Rouge(ChampSalaries, $"« {ChampSalaries} » : un nombre entier est attendu ({salaries})."));
            Ajouter("ETBPC_NB_SALARIES", ChampSalaries, n, cible?.Salaries?.ToString(CultureInfo.InvariantCulture) ?? "", n.ToString(CultureInfo.InvariantCulture));
        }

        // Les listes de référence (combos de RIG v2), saisies par leur code : chacune dans sa table, encore utilisable en saisie.
        foreach (var (libelle, listeSaisie, nature, colonne, actuel, longueur) in new[]
        {
            (ChampNaf, ListeDeCodes.Referentiel("CODE_NAF"), "un code NAF", "ETBPC_CODE_NAF", cible?.CodeNaf, 6),
            (ChampOrigineFonds, ListeDeCodes.V2("v2.ORIGINE_FONDS", "R_ORIGINEFON"), "une origine des fonds", "ETBPC_ORIGINE_FONDS", cible?.OrigineFonds, 5),
            (ChampModeExploitation, ListeDeCodes.V2("v2.MODE_EXPLOITATION", "R_MODEEXPLOI"), "un mode d'exploitation", "ETBPC_MODE_EXPLOITATION", cible?.ModeExploitation, 5),
            (ChampCodeGreffe, ListeDeCodes.Referentiel("CODE_GREFFE"), "un code greffe", "ETBPC_CODE_GREFFE", cible?.CodeGreffe, 4),
        })
        {
            var code = Saisie(libelle).ToUpperInvariant();
            if (code.Length == 0) continue;
            if (code.Length > longueur) return (null, Rouge(libelle, $"« {libelle} » : {longueur} caractères au plus ({code})."));
            if (await RefusListeAsync(geste, listeSaisie, code, libelle, nature, ct) is { } refus) return (null, refus);
            Ajouter(colonne, libelle, code, actuel ?? "", code);
        }

        // Les textes, chacun dans sa colonne de RIG v2 : un texte plus long que sa colonne passe en rouge, sans écriture (RIG v2 le tronquait).
        foreach (var (libelle, longueurMax, colonne, actuel) in new[]
        {
            (ChampNic, 5, "ETBPC_NIC", cible?.Nic), (ChampEnseigne, 512, "ETBPC_ENSEIGNE", cible?.Enseigne), (ChampSigle, 128, "ETBPC_SIGLE", cible?.Sigle),
            (ChampNomCommercial, 512, "ETBPC_NOM_COMMERCIAL", cible?.NomCommercial), (ChampActivite, 8000, "ETBPC_ACTIVITE", cible?.Activite),
            (ChampTexteOrigine, int.MaxValue, "ETBPC_TEXTE_ORIGINE", cible?.TexteOrigine), (ChampTexteExploitation, int.MaxValue, "ETBPC_TEXTE_EXPLOITATION", cible?.TexteExploitation),
            (ChampGestionHr, 10, "ETBPC_NUM_GESTION_HORS_RESSORT", cible?.GestionHr),
        })
        {
            var texte = Saisie(libelle);
            if (texte.Length == 0) continue;
            if (texte.Length > longueurMax)
                return (null, Rouge(libelle, $"« {libelle} » : {longueurMax} caractères au plus ({texte.Length} saisis)."));
            Ajouter(colonne, libelle, texte, actuel ?? "", texte);
        }

        // L'adresse (Ult_Adresse) : « voie, code postal commune ». Une adresse identique de l'annuaire (rec.Adresse = ADRESSE_BASE) est reprise ; sinon
        // elle y est créée à l'écriture.
        FacturationV2.AdresseSaisie? adresseACreer = null;
        int? idAdresse = cible?.IdAdresse;
        var adresseChange = false;
        var texteAdresse = Saisie(ChampAdresse).Replace("\r", "").Replace('\n', ' ').Trim();
        if (texteAdresse.Length > 0)
        {
            var virgule = texteAdresse.LastIndexOf(',');
            var ville = virgule < 0 ? "" : texteAdresse[(virgule + 1)..].Trim();
            var cp = new string([.. ville.TakeWhile(char.IsDigit)]);
            if (virgule < 1 || cp.Length != 5 || ville[cp.Length..].Trim().Length == 0)
                return (null, Rouge(ChampAdresse, $"« {ChampAdresse} » : « {texteAdresse} » est illisible ; écrivez « voie, code postal commune » (« 12 rue de la Paix, 38000 GRENOBLE »)."));
            var voie = texteAdresse[..virgule].Trim();
            var commune = ville[cp.Length..].Trim().ToUpperInvariant();
            idAdresse = await AdresseAnnuaireAsync(geste, voie, cp, commune, ct);
            if (idAdresse is null) adresseACreer = new FacturationV2.AdresseSaisie(voie, cp, commune);
            // fix-ok: cause mesuree au banc du 10/12/2026 (Apres/PROC_MPC bloc 152) -- une adresse a CREER (idAdresse null) sur un etablissement sans
            // adresse comparait null a null : « Aucun champ n'est modifie ». Une adresse a creer change toujours celle de l'etablissement.
            adresseChange = adresseACreer is not null || idAdresse != cible?.IdAdresse;
            var lue = $"{voie}, {cp} {commune}";
            if (adresseChange)
            {
                if (cible is not null) avant[ChampAdresse] = cible.Adresse;
                apres[ChampAdresse] = lue + (idAdresse is { } trouvee ? $" (annuaire n° {trouvee})" : " (ajoutée à l'annuaire)");
            }
        }
        if (efface is { } e)
        {
            if (e.Colonne == "ETBPC_ID_ADRBS")
            {
                adresseChange = cible!.IdAdresse is not null;
                idAdresse = null;
                if (adresseChange) { avant[ChampAdresse] = cible.Adresse; apres[ChampAdresse] = ""; }
            }
            else if (e.Colonne is not ("ETBPC_DATE_DEBUT" or "ETBPC_DATE_FIN"))
            {
                colonnes.Add((e.Colonne, e.Libelle, null));
                avant[e.Libelle] = ValeurAffichee(cible!, e.Colonne);
                apres[e.Libelle] = "";
            }
            else
            {
                colonnes.Add((e.Colonne, e.Libelle, null));
                avant[e.Libelle] = FormeLigne.DateFiche(e.Colonne == "ETBPC_DATE_DEBUT" ? cible!.Debut : cible!.Fin);
                apres[e.Libelle] = "";
            }
        }

        if (colonnes.Count == 0 && !adresseChange && !ajouter)
            return (null, IssueGeste.Refuser($"Aucun champ n'est modifié : l'établissement n° {rang} de {p.EnMots} garde ses valeurs."));

        // L'ajout : le rang suivant ceux qui ont un type d'adresse (la sauvegarde les numérote 1..n, l'ajouté en dernier).
        var renumerotes = new List<(int Id, short Rang)>();
        if (ajouter)
        {
            var types = liste.Where(x => x.TypeAdresse.Length > 0).ToList();
            for (var k = 0; k < types.Count; k++)
                if (types[k].Ordre != k + 1) renumerotes.Add((types[k].Id, (short)(k + 1)));
            rang = types.Count + 1;
        }

        // Les avertissements BODACC (VerifierActivitePC) : l'activité de l'établissement d'ordre 1 d'une PC, hors extension, après le geste.
        var avertissements = new List<string>();
        if (p.Pc)
        {
            var premier = ajouter && liste.All(x => x.TypeAdresse.Length == 0) ? null : liste.FirstOrDefault(x => x.TypeAdresse.Length > 0);
            var activite = premier is null ? (ajouter ? Saisie(ChampActivite) : null)
                : premier.Id == cible?.Id ? (efface?.Colonne == "ETBPC_ACTIVITE" ? "" : Saisie(ChampActivite) is { Length: > 0 } nouvelle ? nouvelle : premier.Activite)
                : premier.Activite;
            if ((premier is null || !premier.Extension) && activite is not null)
                avertissements.AddRange(VerifierActivite(activite).Select(m =>
                    $"Activité erronée : {m} Le BODACC risque de rejeter les annonces concernants cette procédure collective."));
        }

        return (new Modification(cible, rang, colonnes, avant, apres)
        {
            AdresseACreer = adresseACreer, IdAdresse = idAdresse, AdresseChange = adresseChange || (ajouter && (adresseACreer is not null || idAdresse is not null)),
            Renumerotes = renumerotes, Avertissements = avertissements,
        }, null);
    }

    /// <summary>La valeur actuelle d'une colonne effaçable, telle que la trace la montre.</summary>
    private static string ValeurAffichee(Etablissement e, string colonne) => colonne switch
    {
        "ETBPC_COMMERCIAL" => e.Commercial is { } c ? (c ? "oui" : "non") : "",
        "ETBPC_NB_SALARIES" => e.Salaries?.ToString(CultureInfo.InvariantCulture) ?? "",
        "ETBPC_NIC" => e.Nic, "ETBPC_ENSEIGNE" => e.Enseigne, "ETBPC_SIGLE" => e.Sigle, "ETBPC_NOM_COMMERCIAL" => e.NomCommercial,
        "ETBPC_ACTIVITE" => e.Activite, "ETBPC_CODE_NAF" => e.CodeNaf, "ETBPC_ORIGINE_FONDS" => e.OrigineFonds, "ETBPC_TEXTE_ORIGINE" => e.TexteOrigine,
        "ETBPC_MODE_EXPLOITATION" => e.ModeExploitation, "ETBPC_TEXTE_EXPLOITATION" => e.TexteExploitation, "ETBPC_CODE_GREFFE" => e.CodeGreffe,
        "ETBPC_NUM_GESTION_HORS_RESSORT" => e.GestionHr,
        _ => "",
    };

    /// <summary>ProcedureCollective.VerifierActivitePC (ProcedureCollective.cs) : les défauts du texte de l'activité que le BODACC rejette.</summary>
    internal static List<string> VerifierActivite(string activite)
    {
        var erreurs = new List<string>();
        if (activite.Length == 0) erreurs.Add("Le texte de l'activité est vide.");
        else if (activite.Contains("\r\n", StringComparison.Ordinal)) erreurs.Add("Le texte de l'activité contient des sauts de lignes.");
        else if (activite == ".") erreurs.Add("Le texte de l'activité contient un point.");
        var points = 0;
        for (var i = 0; i <= activite.Length; i++)
        {
            if (i < activite.Length && activite[i] == '.') points++;
            else
            {
                if (points == 2 || points > 3) erreurs.Add($"Le texte de l'activité contient des points successifs ({new string('.', points)}).");
                points = 0;
            }
        }
        return erreurs;
    }

    /// <summary>Une valeur de liste refusée (son champ en rouge) si la table de référence ne la porte pas, ou ne la laisse plus choisir
    /// (sa colonne « utilisable en saisie » fausse, comme ChampsPcV2). Null si elle est acceptée.</summary>
    private static async Task<IssueGeste?> RefusListeAsync(GesteEnCours geste, ListeDeCodes liste, string valeur, string libelle, string nature, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT TOP (1) CAST(ISNULL({liste.Saisie}, 0) AS bit) FROM {liste.Table} WHERE {liste.Code} = @v", ct,
            new SqlParameter("@v", valeur));
        if (!await r.ReadAsync(ct)) return Rouge(libelle, $"« {valeur} » n'est pas {nature} de la base du greffe ({liste.Nom}).");
        return r.GetBoolean(0) ? null : Rouge(libelle, $"« {valeur} » n'est plus utilisable en saisie ({liste.Nom}) : choisissez une autre valeur de la liste.");
    }

    /// <summary>L'adresse de l'annuaire (rec.Adresse) identique à la saisie : sa voie composée (numéro, type, nom), son code postal et sa commune.</summary>
    private static async Task<int?> AdresseAnnuaireAsync(GesteEnCours geste, string voie, string cp, string commune, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) a.Id FROM rec.Adresse AS a
            WHERE LTRIM(RTRIM(CONCAT(NULLIF(RTRIM(a.NumeroVoie), '') + ' ', NULLIF(RTRIM(a.TypeVoie), '') + ' ', RTRIM(a.NomVoie)))) = @voie
                  AND NULLIF(RTRIM(a.SuiteAdresse), '') IS NULL AND RTRIM(a.CodePostal) = @cp AND RTRIM(a.Localite) = @ville
            ORDER BY a.Id DESC
            """, ct, new SqlParameter("@voie", voie), new SqlParameter("@cp", cp), new SqlParameter("@ville", commune));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>
    /// Écrit la modification ou l'ajout dans la transaction du geste : l'adresse créée dans l'annuaire s'il le faut, l'établissement (UPDATE des colonnes
    /// posées, ou INSERT au rang suivant), sa copie d'adresse à la PC ou à la prévention (ordre 1). Rend ses traces et son message.
    /// </summary>
    internal static async Task<(List<TraceGeste> Traces, string Message)> EcrireAsync(GesteEnCours geste, ProcedureLue p, Modification m, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var idAdresse = m.IdAdresse;
        if (m.AdresseACreer is { } nouvelle)
        {
            idAdresse = await FacturationV2.InsererAdresseAsync(geste, nouvelle, ct);
            traces.Add(new TraceGeste("affaire", $"l'adresse « {nouvelle.NomVoie}, {nouvelle.CodePostal} {nouvelle.Localite} »", idAdresse.Value.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Table = "rec.Adresse" }));
        }
        var colonnes = m.Colonnes.ToList();
        if (m.AdresseChange) colonnes.Add(("ETBPC_ID_ADRBS", ChampAdresse, idAdresse));
        var objet = $"l'établissement n° {m.Rang} de {p.EnMots}";
        int idEtablissement;
        if (m.Cible is { } cible)
        {
            var sets = string.Join(", ", colonnes.Select((c, i) => $"{c.Colonne} = @v{i}"));
            var parametres = colonnes.Select((c, i) => new SqlParameter($"@v{i}", c.Valeur ?? DBNull.Value)).ToList();
            var touchees = await geste.EcrireAsync(
                $"UPDATE v2.ETABLISSEMENT_PC SET {sets} WHERE ETBPC_ID_ETBPC = @id AND ETBPC_ID_{(p.Pc ? "PRCLL" : "PREVE")} = @pc", ct,
                [.. parametres, new SqlParameter("@id", cible.Id), new SqlParameter("@pc", p.Id)]);
            if (touchees != 1) throw new InvalidOperationException($"Établissement {cible.Id} de {p.EnMots} : {touchees} ligne(s) mise(s) à jour au lieu d'une.");
            idEtablissement = cible.Id;
            traces.Add(new("affaire", objet, cible.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string>(m.Avant, StringComparer.Ordinal), new Dictionary<string, string>(m.Apres, StringComparer.Ordinal)));
        }
        else
        {
            // La renumérotation 1..n de ceux qui ont un type d'adresse (ProcedureCollective.Sauve, :3087-3096), puis l'ajouté en dernier.
            foreach (var (id, rang) in m.Renumerotes)
                await geste.EcrireAsync("UPDATE v2.ETABLISSEMENT_PC SET ETBPC_NUM_ORDRE = @o WHERE ETBPC_ID_ETBPC = @id", ct,
                    new SqlParameter("@o", rang), new SqlParameter("@id", id));
            var ligne = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [p.Pc ? "ETBPC_ID_PRCLL" : "ETBPC_ID_PREVE"] = p.Id, ["ETBPC_NUM_ORDRE"] = (short)m.Rang, ["ETBPC_ETAT_INFO"] = "1",
            };
            foreach (var (colonne, _, valeur) in colonnes) ligne[colonne] = valeur;
            idEtablissement = await CreationPcV2.InsererPresentesAsync(geste, "v2.ETABLISSEMENT_PC", "ETBPC_ID_ETBPC",
                await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT_PC", ct), ligne, ct);
            traces.Add(new("affaire", objet, idEtablissement.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new Dictionary<string, string>(m.Apres, StringComparer.Ordinal)));
        }

        // UpdateAdressePC (OPE_ETABLISSEMENT_PC.cs:105-114) : l'adresse de l'établissement d'ordre 1 copiée à la PC ou à la prévention.
        if (m.CopieAdressePc)
        {
            var (table, colonne, cle) = p.Pc ? ("v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_ADRBS", "PRCLL_ID_PRCLL") : ("v2.PREVENTION", "PREVE_ID_ADRBS", "PREVE_ID_PREVE");
            await geste.EcrireAsync($"UPDATE {table} SET {colonne} = @a WHERE {cle} = @p", ct,
                new SqlParameter("@a", (object?)idAdresse ?? DBNull.Value), new SqlParameter("@p", p.Id));
            traces.Add(new("affaire", $"l'adresse de {p.EnMots}", p.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                new { Colonne = colonne, Adresse = idAdresse, Etablissement = idEtablissement }));
        }
        var message = m.Cible is null ? $"établissement n° {m.Rang} ajouté" : $"établissement n° {m.Rang} modifié";
        if (m.CopieAdressePc) message += idAdresse is null ? " (adresse de la PC effacée)" : " (son adresse devient celle de la PC)";
        if (m.Avertissements.Count > 0) message += " -- avertissement : " + string.Join(" ", m.Avertissements);
        return (traces, message);
    }
}
