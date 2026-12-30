using System.Data;
using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// CE QUE CHAQUE EXTRACTION DE L'INTERCONNEXION DES JURIDICTIONS LIT ET MARQUE (lot 18 du plan-30d57fd7 ; la forme et l'échange : InterJuridictions.cs).
//
// Une ligne « à envoyer » (la colonne ..._TOP_EXPERIAN de RIG v2 à 0) donne un flux dans la base commune, puis ses marques dans la base du greffe, dans cet ordre : une coupure entre les deux refait
// le même flux au passage suivant, elle n'en perd pas. Une ligne qui annonce un événement à venir reste « à envoyer » : elle repart chaque soir jusqu'à ce qu'il ait eu lieu.
//
// Une liste (natures, types de décision, juges...) dont un code sert repart au partenaire si elle n'a pas été envoyée depuis cent jours : edi.EnvoiListe.
// ============================================================
public static partial class InterJuridictions
{
    /// <summary>Une ligne lue, comme DBObject de RIG v2 la rend : un texte absent est vide.</summary>
    internal sealed class Rangee(Dictionary<string, object?> valeurs)
    {
        internal string T(string colonne) => valeurs[colonne] as string ?? "";
        internal int? N(string colonne) => valeurs[colonne] is { } v ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
        internal decimal? M(string colonne) => valeurs[colonne] is { } v ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;
        internal DateTime? D(string colonne) => valeurs[colonne] as DateTime?;
        internal bool B(string colonne) => valeurs[colonne] is true;
        /// <summary>La valeur brute ; null si la lecture n'a pas cette colonne.</summary>
        internal object? Colonne(string colonne) => valeurs.GetValueOrDefault(colonne);
        internal bool Vide(string colonne) => valeurs[colonne] is null;
    }

    /// <summary>Ce qu'une ligne du greffe donne : son flux, sa référence, et ce que l'envoi change dans la base du greffe.</summary>
    internal sealed record Extrait(int RigId, byte[]? Flux, string Reference, IReadOnlyList<Ordre> Marques, IReadOnlyList<string> Signalements);

    internal sealed record Ordre(string Sql, params (string Nom, object? Valeur)[] Parametres);

    /// <summary>L'état d'une extraction : XMLInstance.updateTopExperian, audience_de_enrolement_renvoi_delibere_SuperieurADateDuJour, et ce qu'il faudra écrire.</summary>
    private sealed class Travail(string greffe, DateTime maintenant)
    {
        internal string Greffe { get; } = greffe;
        internal DateTime Maintenant { get; } = maintenant;
        internal Dictionary<string, List<Fiche>> Blocs { get; } = new(StringComparer.Ordinal);
        internal List<Ordre> Marques { get; } = [];
        internal List<string> Signalements { get; } = [];
        internal bool Envoyee { get; private set; } = true;
        internal bool AudienceAVenir { get; set; }

        internal Fiche Ajouter(string bloc, string etiquette, string numero)
        {
            var f = new Fiche(etiquette, Greffe, numero);
            if (!Blocs.TryGetValue(bloc, out var fiches)) Blocs.Add(bloc, fiches = []);
            fiches.Add(f);
            return f;
        }

        /// <summary>Fonctions.StrictementSuperierADateDuJour : une date absente est « à venir » ; une décision à venir garde l'affaire « à envoyer », une audience à venir non.</summary>
        internal bool AVenir(DateTime? date, bool audience = false)
        {
            if (date <= Maintenant.Date) return false;
            if (date is not null && !audience) Envoyee = false;
            return true;
        }

        /// <summary>PARAM.tagJxx : la liste repart au partenaire si ce code sert et n'a pas été envoyé depuis cent jours ; une personne (tagJ24), seulement si son envoi n'est pas daté.</summary>
        internal void Employer(string liste, string code, bool personne = false)
        {
            if (code.Length == 0) return;
            Marques.Add(new("UPDATE edi.EnvoiListe SET EstEnvoye = 0 WHERE Liste = @l AND CodeGreffe = @c AND EstEnvoye = 1 AND (EnvoyeLe IS NULL OR EnvoyeLe < @d)",
                ("@l", liste), ("@c", code), ("@d", personne ? DateTime.MinValue.AddYears(1899) : Maintenant.AddDays(-100))));
        }

        /// <summary>PARAM.idGreffier, idJuge, idProcureur : « 1 », « 2 » ou « 3 », puis dix chiffres.</summary>
        internal string Personne(char categorie, int id)
        {
            Employer(categorie switch { '1' => "GREFFIER_ASSERMENTE", '2' => "JUGE", _ => "PARQUETIER" }, id.ToString(CultureInfo.InvariantCulture), personne: true);
            return categorie + id.ToString("D10", CultureInfo.InvariantCulture);
        }

        internal byte[] Document() => Xml("XMLInstance", [new XElement("CodeGreffe", Greffe), new XElement("updateTopExperian", Envoyee), new XElement("audience_de_enrolement_renvoi_delibere_SuperieurADateDuJour", AudienceAVenir)],
            Blocs, seul: "jaf");
    }

    private static string Jour(DateTime? d) => d?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? "";

    private static string Oui(bool oui) => oui ? "1" : "0";

    /// <summary>Joue <paramref name="sql"/> et rend ses lectures, l'une après l'autre.</summary>
    private static async Task<List<List<Rangee>>> LireAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] parametres)
    {
        await using var cmd = Commande(cn, null, sql, parametres);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lectures = new List<List<Rangee>>();
        do
        {
            var lignes = new List<Rangee>();
            while (await r.ReadAsync(ct))
            {
                var v = new Dictionary<string, object?>(r.FieldCount, StringComparer.Ordinal);
                for (var i = 0; i < r.FieldCount; i++) v[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                lignes.Add(new Rangee(v));
            }
            lectures.Add(lignes);
        }
        while (await r.NextResultAsync(ct));
        return lectures;
    }

    private static SqlCommand Commande(SqlConnection cn, SqlTransaction? tx, string sql, IEnumerable<(string Nom, object? Valeur)> parametres)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (nom, valeur) in parametres)
            cmd.Parameters.Add(valeur is DateTime d ? new SqlParameter(nom, SqlDbType.DateTime2) { Value = d } : new SqlParameter(nom, valeur ?? DBNull.Value));
        return cmd;
    }

    /// <summary>L'adresse « a » d'une ligne, avec le libellé de son type de voie et le code pays du partenaire.</summary>
    private const string ColonnesAdresse = """
        a.Id AS IdAdresse, a.PreAdresse, a.SuiteAdresse, a.BoitePostale, a.NumeroVoie, a.ComplementNumero, CASE WHEN tv.Code IS NULL THEN a.TypeVoie ELSE tv.LibelleEdition END AS TypeVoie, a.NomVoie,
        a.Localite, a.CodePostal, a.Cedex, CASE WHEN a.Pays <> '' THEN py.CodeInfogreffe END AS Pays
        """;

    private const string JointuresAdresse = "LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie LEFT JOIN ref.Pays AS py ON py.Code = a.Pays";

    /// <summary>Fonctions.affecterAdresse.</summary>
    private static void Adresse(Fiche f, Rangee l)
    {
        if (l.Vide("IdAdresse")) return;
        var complement = l.T("PreAdresse").Trim();
        if (l.T("SuiteAdresse") is { Length: > 0 } suite) complement = $"{complement} {suite}".Trim();
        if (l.T("BoitePostale") is { Length: > 0 } boite) complement = $"{complement} BP {boite}".Trim();
        var (localite, cedex) = (l.T("Localite"), l.T("Cedex"));
        (f["ADR_CPLT"], f["ADR_NO_VOIE"], f["ADR_TYPE_VOIE"], f["ADR_VOIE"]) = (complement, $"{l.T("NumeroVoie")} {l.T("ComplementNumero")}".Trim(), l.T("TypeVoie"), l.T("NomVoie"));
        (f["ADR_LOCALITE"], f["ADR_CP"]) = (localite, l.T("CodePostal"));
        f["ADR_BDI"] = cedex.Length == 0 ? localite : cedex == "." ? localite + " CEDEX" : $"{localite} CEDEX {cedex}";
        f["ADR_PA_C"] = l.T("Pays") is { Length: > 0 } pays ? pays : "FR";
    }

    /// <summary>Fonctions.tableCiviliteJ16 : la civilité telle que le partenaire la connaît ; une personne morale n'en a pas.</summary>
    private static string Civilite(string code) => code.ToUpperInvariant() switch { "ME" => "Me", "MR" => "M.", "MME" => "Mme", "MLLE" => "Mlle", _ => "" };

    /// <summary>Fonctions.makeNom : une civilité inconnue du partenaire laisse quand même son espace, sauf ND, PM et PM2.</summary>
    private static string NomDe(string civilite, string nom) => civilite.Length == 0 || civilite.ToUpperInvariant() is "ND" or "PM" or "PM2" ? nom : $"{Civilite(civilite)} {nom}";

    /// <summary>Fonctions.tableCiviliteJ35 : P, M, ou NC quand la civilité ne tranche pas.</summary>
    private static string TypePersonne(Rangee l) => (l.B("EstPP"), l.B("EstPM")) switch { (true, false) => "P", (false, true) => "M", _ => "NC" };

    /// <summary>Fonctions.tableRolePersonneJ23 : président d'audience ou juge.</summary>
    private static string FonctionDuJuge(string titre) => titre switch { "PAU" => "PDT", "JAU" => "JUG", _ => "" };

    private static string Qualite(string qualification) => qualification[..1] switch { "D" => "DE", "F" => "DF", "I" => "TIE", _ => "" };

    /// <summary>Fonctions.formeJuridiqueInfoGreffeEtTAGJ11 : le code du partenaire, sinon celui du greffe, dont la liste repart alors.</summary>
    private static string? Forme(Travail t, string code, string codePartenaire)
    {
        if (code.Length == 0) return null;
        if (codePartenaire.Length > 0) return codePartenaire;
        t.Employer("FORME_JURIDIQUE_UTI", code);
        return code;
    }

    // ------------------------------------------------------------ INTERJCT_AFFAIRE

    /// <summary>EdiINTERJCTInstanceEdiSortant._InstanceAExtraire.</summary>
    internal const string AffairesAEnvoyer = """
        SELECT INSTN_ID_INSTN AS Id FROM v2.INSTANCE WHERE INSTN_NATURE_AFFAIRE NOT IN ('X', '') AND INSTN_TYPE_INSTANCE IN ('07', '08', '09', 'JC', 'RP', 'IP') AND INSTN_TOP_EXPERIAN = 0 ORDER BY INSTN_ID_INSTN
        """;

    private const string LireAffaire = $"""
        SELECT i.INSTN_NUM_ROLE AS Role, i.INSTN_TYPE_INSTANCE AS Type, i.INSTN_DATE_ENROLEMENT AS Enrolement, i.INSTN_CODE_ACTE_PROCE AS Acte, i.INSTN_NATURE_AFFAIRE AS Nature, i.INSTN_CODE_AFFAIRE AS CodeAffaire,
               i.INSTN_CALENDRIER AS Calendrier, i.INSTN_DATE_DEBUT_CAL AS DebutCalendrier, i.INSTN_DATE_MAJ_INFOG AS MajLe, n.R_NATUREAFFA_ORIGINE_ISO AS Origine, pp.INSTN_ID_INSTN AS IdPrincipale,
               pp.INSTN_NUM_ROLE AS RolePrincipale, pc.PRCLL_ID_PRCLL AS IdProcedure, pc.PRCLL_NUM_PC AS NumeroProcedure,
               CASE WHEN EXISTS (SELECT * FROM v2.ETAPE_CALENDRIER AS e WHERE e.ETPCA_ID_INSTN = i.INSTN_ID_INSTN) THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END AS AEtapes,
               (SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = 'DJ_OCCULTATION_PAR_DEFAUT') AS OccultationParDefaut
        FROM v2.INSTANCE AS i LEFT JOIN v2.NATURE_AFFAIRE AS n ON n.R_NATUREAFFA_VALEUR = i.INSTN_NATURE_AFFAIRE LEFT JOIN v2.INSTANCE AS pp ON pp.INSTN_ID_INSTN = i.INSTN_ID_INSTN_INSTANCE_PRINCIPA
             LEFT JOIN v2.PROCEDURE_COLLECTIVE AS pc ON pc.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
        WHERE i.INSTN_ID_INSTN = @id;

        SELECT p.Id, p.IdAudience, p.NumeroOrdre, p.HeureAppel, p.CodePlumitif, a.DateAudience, a.Heure, a.EstAudience, a.IdJuge, a.EstDiffusee, a.DiffuseeLe, c.CMPST_ID_CMAUD AS IdComposition,
               g.Id AS IdGreffier, q.PRQTR_ID_PRQTR AS IdParquetier
        FROM pcol.AppelAffaire AS p JOIN pcol.Audience AS a ON a.Id = p.IdAudience LEFT JOIN v2.COMPOSITION AS c ON c.CMPST_ID_CMAUD = p.IdComposition
             LEFT JOIN ref.GreffierAssermente AS g ON g.Id = c.CMPST_ID_GRASS LEFT JOIN v2.PARQUETIER AS q ON q.PRQTR_ID_PRQTR = c.CMPST_ID_PRQTR
        WHERE p.IdInstance = @id ORDER BY a.DateAudience, ISNULL(a.Heure, ''), p.NumeroOrdre, p.Id;

        SELECT s.SGR_ID_CMAUD AS IdComposition, s.SGR_ID_JUG AS IdJuge, s.SGR_TITRE_SIEGEANT AS Titre
        FROM v2.SIEGER AS s JOIN v2.JUGE AS j ON j.JUG_ID_JUG = s.SGR_ID_JUG WHERE s.SGR_ID_CMAUD IN (SELECT IdComposition FROM pcol.AppelAffaire WHERE IdInstance = @id) ORDER BY s.SGR_ID_CMAUD, s.SGR_NUM_ORDRE, s.SGR_ID_SGR;

        SELECT d.DCJDC_ID_DCJDC AS Id, d.DCJDC_ID_APPAF_PRONONCER AS IdAppel, ISNULL(d.DCJDC_DATE, d.DCJDC_DATE_PREVUE) AS Date, d.DCJDC_TYPE_DECISION AS Type, d.DCJDC_NUM_REPERTOIRE AS Repertoire,
               d.DCJDC_AVANT_DIRE_DROIT AS AvantDireDroit, d.DCJDC_ETAT_REDACTION AS Redaction, d.DCJDC_DEBAT_PUBLIC AS DebatPublic, t.R_TYPEDECISI_VALEUR AS CodeType, t.R_TYPEDECISI_DECISION_AVEC_REDACTION AS ARediger,
               t.R_TYPEDECISI_ADD_EXPERTISE AS Expertise, t.R_TYPEDECISI_SURSIS_STATUER AS Sursis, o.*,
               (SELECT TOP (1) OODDS_ETAT FROM v2.OODRIVE_DOCUMENT_SIGNE WHERE OODDS_ID_DCJDC = d.DCJDC_ID_DCJDC ORDER BY OODDS_ID_OODDS) AS EtatSignature
        FROM v2.DECISION_JUDICIAIRE AS d LEFT JOIN v2.TYPE_DECISION AS t ON t.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
             LEFT JOIN v2.DECISION_JUDICIAIRE_OCCULTATIONS AS o ON o.DJOC_ID_DCJDC = d.DCJDC_ID_DCJDC
        WHERE d.DCJDC_ID_INSTN = @id ORDER BY d.DCJDC_NUM_ORDRE, d.DCJDC_ID_DCJDC;

        SELECT m.DJOM_ID_DJOC AS IdOccultation, m.DJOM_A_MASQUER AS AMasquer, m.DJOM_MOTS AS Mots
        FROM v2.DECISION_JUDICIAIRE AS d JOIN v2.DECISION_JUDICIAIRE_OCCULTATIONS AS o ON o.DJOC_ID_DCJDC = d.DCJDC_ID_DCJDC JOIN v2.DECISION_JUDICIAIRE_OCCULTATIONS_MOTS AS m ON m.DJOM_ID_DJOC = o.DJOC_ID_DJOC
        WHERE d.DCJDC_ID_INSTN = @id ORDER BY m.DJOM_ID_DJOM;

        SELECT p.PRT_ID_PRT AS Id, p.PRT_QUALIF_PARTIE AS Qualification, p.PRT_NUM_ORDRE AS Ordre, p.PRT_CODE_GREFFE AS CodeGreffe, p.PRT_SIREN AS Siren, p.PRT_CIVILITE AS Civilite, p.PRT_DESIGNATION AS Designation,
               p.PRT_FORME_JURIDIQUE_UTI AS Forme, f.CodeInfogreffe AS FormePartenaire, p.PRT_MODE_PRESENTATION AS Presentation, p.PRT_ID_MNDTR_POS AS IdPostulant, p.PRT_ID_MNDTR_PLAI AS IdPlaidant,
               c.EstToujoursPersonnePhysique AS EstPP, c.EstToujoursPersonneMorale AS EstPM, {ColonnesAdresse}
        FROM v2.PARTIE AS p LEFT JOIN ref.Civilite AS c ON c.Code = p.PRT_CIVILITE LEFT JOIN ref.FormeJuridique AS f ON f.Code = p.PRT_FORME_JURIDIQUE_UTI LEFT JOIN rcs.Adresse AS a ON a.Id = p.PRT_ID_ADRBS {JointuresAdresse}
        WHERE p.PRT_ID_INSTN = @id ORDER BY p.PRT_ID_PRT;

        SELECT m.MNDTR_ID_MNDTR AS Id, m.MNDTR_CIVILITE AS Civilite, m.MNDTR_NOM AS Nom, m.MNDTR_TELEPHONE AS Telephone, m.MNDTR_ADRESSE_MAIL AS Courriel, ISNULL(NULLIF(m.MNDTR_NUMERO_CNBF, ''), m.MNDTR_NUMERO_CNBF_STRUCTURE) AS Cnbf,
               m.MNDTR_SIREN AS Siren, c.EstToujoursPersonnePhysique AS EstPP, c.EstToujoursPersonneMorale AS EstPM, {ColonnesAdresse}
        FROM v2.MANDATAIRE AS m LEFT JOIN ref.Civilite AS c ON c.Code = m.MNDTR_CIVILITE LEFT JOIN rcs.Adresse AS a ON a.Id = m.MNDTR_ID_ADRBS {JointuresAdresse}
        WHERE m.MNDTR_ID_MNDTR IN (SELECT PRT_ID_MNDTR_POS FROM v2.PARTIE WHERE PRT_ID_INSTN = @id UNION ALL SELECT PRT_ID_MNDTR_PLAI FROM v2.PARTIE WHERE PRT_ID_INSTN = @id);

        SELECT EXPHC_ID_EXPHC AS Id, EXPHC_NUM_HISTO AS Numero, EXPHC_REFERENCE AS Reference, EXPHC_APPAF_ID_APPAF AS IdAppel, EXPHC_DCJDC_ID_DCJDC AS IdDecision
        FROM v2.EXPERIAN_HISTO_CENTRALISATION WHERE EXPHC_INSTN_ID_INSTN = @id ORDER BY EXPHC_NUM_HISTO, EXPHC_ID_EXPHC;
        """;

    /// <summary>EdiINTERJCTInstanceEdiSortant.ExtraireRig : une affaire du tribunal.</summary>
    internal static async Task<Extrait> AffaireAsync(SqlConnection cn, string greffe, int id, DateTime maintenant, CancellationToken ct)
    {
        var lu = await LireAsync(cn, LireAffaire, ct, ("@id", id));
        var (i, appels, sieges, decisions, mots, parties, mandataires) = (lu[0].Single(), lu[1], lu[2], lu[3], lu[4], lu[5], lu[6]);
        var t = new Travail(greffe, maintenant);
        var role = i.T("Role");

        EnTeteAffaire(t, i, appels, decisions, parties, mandataires);
        Deroulement(t, role, appels, sieges);
        var historique = new Historique(lu[7]);
        HistoriqueAffaire(t, i, appels, decisions, mots, historique);
        t.Marques.AddRange(historique.Marques(id));

        // Le numéro d'ordre des parties est refait par qualité (D, F, I) ; le représentant porte celui de sa partie.
        var ordonnees = parties.OrderBy(p => p.N("Ordre")).ToList();
        var numeros = new Dictionary<int, int>();
        foreach (var qualite in "DFI")
        {
            var siennes = ordonnees.Where(p => p.T("Qualification").StartsWith(qualite)).ToList();
            foreach (var (p, n) in siennes.Select((p, n) => (p, n + 1)))
            {
                numeros.Add(p.N("Id")!.Value, n);
                if (p.N("Ordre") != n) t.Marques.Add(new("UPDATE v2.PARTIE SET PRT_NUM_ORDRE = @n WHERE PRT_ID_PRT = @p", ("@n", n), ("@p", p.N("Id"))));
                Partie(t, role, p, n);
            }
            if (siennes.Count > 0 || qualite != 'D') continue;
            var inconnu = t.Ajouter("jpa", "JPA", role);
            (inconnu["JPA_QP_C"], inconnu["JPA_NO"], inconnu["JPA_NOM_RS"], inconnu["JPA_TY_PE_C"]) = ("DE", "1", "-", "NC");
        }
        foreach (var qualite in "DFI")
            foreach (var p in ordonnees.Where(p => p.T("Qualification").StartsWith(qualite)))
            {
                var rang = 0;
                foreach (var avocat in new[] { p.N("IdPostulant"), p.N("IdPlaidant") }.Where(m => m is not null).Select(m => mandataires.Single(x => x.N("Id") == m)))
                    Representant(t, role, avocat, Qualite(p.T("Qualification")), numeros[p.N("Id")!.Value], ++rang);
            }

        // EdiINTERJCTEdiSortant.CreateFluxSortant puis Instance.Sauve : la date de mise à jour avance si l'affaire est envoyée, ou si elle a plus d'un jour. Le déclencheur T_INSTANCE_MAJ_TOP_EXPERIAN de RIG v2
        // remet alors ses audiences à diffuser, sauf quand l'affaire vient d'être marquée envoyée (il se tait si TOP_EXPERIAN change).
        var ancienne = i.D("MajLe") is not { } maj || (maintenant - maj).Days != 0;
        t.Marques.Add(new("UPDATE v2.INSTANCE SET INSTN_TOP_EXPERIAN = @top, INSTN_DATE_EXPERIAN = @le, INSTN_DATE_MAJ_INFOG = CASE WHEN @maj = 1 THEN @le ELSE INSTN_DATE_MAJ_INFOG END WHERE INSTN_ID_INSTN = @id",
            ("@top", t.Envoyee), ("@maj", t.Envoyee || ancienne), ("@le", maintenant), ("@id", id)));
        if (!t.Envoyee && ancienne)
            t.Marques.Add(new("UPDATE pcol.Audience SET EstDiffusee = 0 WHERE EstDiffusee = 1 AND Id IN (SELECT IdAudience FROM pcol.AppelAffaire WHERE IdInstance = @id)", ("@id", id)));
        // TagAudience : une audience diffusée il y a cent jours ou plus repart.
        foreach (var a in appels.Where(a => a.B("EstDiffusee") && (a.D("DiffuseeLe") ?? DateTime.MinValue) <= maintenant.Date.AddDays(-100)))
            t.Marques.Add(new("UPDATE pcol.Audience SET EstDiffusee = 0 WHERE Id = @a", ("@a", a.N("IdAudience"))));

        return new Extrait(id, t.Document(), role + (i.Vide("IdProcedure") ? "" : " , PC liée : " + i.T("NumeroProcedure")), t.Marques, t.Signalements);
    }

    private static void EnTeteAffaire(Travail t, Rangee i, List<Rangee> appels, List<Rangee> decisions, List<Rangee> parties, List<Rangee> mandataires)
    {
        var jaf = t.Ajouter("jaf", "JAF", i.T("Role"));
        jaf["JAF_SAISINE_D"] = Jour(i.D("Enrolement"));
        jaf["JAF_MS_C"] = i.T("Acte");
        t.Employer("CODE_ACTE_PROCE", i.T("Acte"));
        jaf["JAF_NA_C"] = "NAT_" + i.T("Nature");
        t.Employer("NATURE_AFFAIRE", i.T("Nature"));
        jaf["JAF_TA_C"] = i.T("Type") switch { "07" => "F", "08" => i.T("Origine") == "07" ? "L" : "P", "09" => "R", "IP" => "I", "JC" => "M", "RP" => "O", _ => "" };

        // La prochaine audience, sinon la dernière.
        var aVenir = appels.Where(a => AVenir(a, t.Maintenant)).ToList();
        jaf.Numero("JAF_AU_NUM_C_ENROL", (aVenir.Count > 0 ? aVenir[0] : appels.OrderByDescending(a => a.D("DateAudience")).ThenByDescending(a => a.T("Heure"), StringComparer.Ordinal).FirstOrDefault())?.N("IdAudience") ?? -1);
        if (!i.Vide("IdPrincipale")) jaf["JAF_AFF_JOINTE_NO"] = i.T("RolePrincipale");

        // La dernière décision rendue, et rédigée si son type le demande : elle juge l'affaire, sauf avant dire droit, expertise ou sursis.
        var rendue = decisions.Where(d => !d.Vide("CodeType") && d.D("Date") <= t.Maintenant && (!d.B("ARediger") || d.T("Redaction") is "4" or "5" || d.T("Repertoire").TrimEnd().Length is >= 1 and < 10))
            .OrderByDescending(d => d.D("Date")).ThenBy(d => d.N("Id")).FirstOrDefault();
        jaf["JAF_TOP_JUGEMENT"] = "0";
        if (rendue is not null)
        {
            var datee = !t.AVenir(rendue.D("Date"));
            jaf["JAF_TOP_JUGEMENT"] = Oui(datee && rendue.T("AvantDireDroit") != "1" && !rendue.B("Expertise") && !rendue.B("Sursis"));
            jaf["JAF_JUGEMENT_D"] = datee ? Jour(rendue.D("Date")) : "";
            jaf["JAF_RO_C"] = rendue.T("CodeType");
            t.Employer("TYPE_DECISION", rendue.T("CodeType"));
        }

        jaf["JAF_PO_C"] = "ENCOURS";
        foreach (var d in decisions.Where(d => !d.Vide("Date")))
            if (!t.AVenir(d.D("Date")) && d.T("AvantDireDroit") != "1" && !d.Vide("CodeType") && !d.B("Sursis") && !d.B("Expertise"))
            {
                jaf["JAF_PO_C"] = i.T("Type") is "09" or "JC" or "RP" or "RC" or "IP" ? "TERMORDO" : "TERMJUG";
                break;
            }

        foreach (var (qualite, champ) in new[] { ("D", "DE"), ("F", "DF") })
            if (parties.FirstOrDefault(p => p.T("Qualification").StartsWith(qualite, StringComparison.Ordinal)) is { } p)
            {
                var avocat = p.Vide("IdPostulant") ? null : mandataires.FirstOrDefault(m => m.N("Id") == p.N("IdPostulant"));
                jaf["JAF_NOM_" + champ] = NomDe(p.T("Civilite"), p.T("Designation"));
                jaf["JAF_NOM_REPR_" + champ] = avocat?.T("Nom") is { Length: > 0 } nom ? NomDe(avocat.T("Civilite"), nom) : p.T("Presentation") switch
                {
                    // Les fautes sont celles que le partenaire reçoit de RIG v2.
                    "A" => "Attente", "EP" => "En personne", "G" => "Greffe(demmandeur)", "NC" => "Non comparant", "NC2" => "Nom comparant malgrè courrier", "RD" => "Représenté par dirigeants de droit", _ => "",
                };
            }
        if (!i.Vide("IdProcedure")) jaf["JAF_NO_FF"] = i.T("NumeroProcedure");
        jaf["JAF_GREFFE_D"] = Jour(t.Maintenant);
        jaf["JAF_DEMAT_ON"] = Oui(i.T("CodeAffaire").EndsWith("INFOG", StringComparison.Ordinal));
    }

    /// <summary>AudienceCabinet.ModeAudienceCabinet = FUTUR : le jour même, tant que l'heure n'est pas passée ; sans heure lisible, toute la journée (et une date passée dont l'heure n'est pas « hh:mm » reste à venir).</summary>
    private static bool AVenir(Rangee audience, DateTime maintenant)
    {
        if (audience.D("DateAudience") is not { } date) return false;
        if (date < maintenant.Date && audience.Vide("Heure")) return false;
        return audience.T("Heure") is not { Length: 5 } heure || !TimeSpan.TryParse(heure + ":00", CultureInfo.InvariantCulture, out var a) || date + a > maintenant;
    }

    /// <summary>JDA et JJA : qui tient chaque audience de l'affaire ; un cabinet n'a que son juge.</summary>
    private static void Deroulement(Travail t, string role, List<Rangee> appels, List<Rangee> sieges)
    {
        foreach (var a in appels.DistinctBy(a => a.N("IdAudience")))
        {
            var audience = a.N("IdAudience")!.Value;
            if (!a.B("EstAudience"))
            {
                if (a.N("IdJuge") is not { } juge) continue;
                var jja = t.Ajouter("jja", "JJA", role);
                jja.Numero("JJA_JAU_NUM_C", audience);
                jja["JJA_JPE_CHRONO"] = t.Personne('2', juge);
                jja["JJA_CONV_H"] = (a.Vide("HeureAppel") ? a.T("Heure") : a.T("HeureAppel")) is { Length: > 0 } heure ? heure : "00:00";
                continue;
            }
            void Siege(char categorie, int id, string fonction)
            {
                var jda = t.Ajouter("jda", "JDA", role);
                jda.Numero("JDA_JAU_NUM_C", audience);
                (jda["JDA_JPE_CHRONO"], jda["JDA_JTP_C"]) = (t.Personne(categorie, id), fonction);
            }
            foreach (var s in sieges.Where(s => s.N("IdComposition") == a.N("IdComposition")).DistinctBy(s => s.N("IdJuge")))
                Siege('2', s.N("IdJuge")!.Value, FonctionDuJuge(s.T("Titre")));
            if (a.N("IdGreffier") is { } greffier) Siege('1', greffier, "GRF");
            if (a.N("IdParquetier") is { } parquetier) Siege('3', parquetier, "PRO");
        }
    }

    /// <summary>
    /// v2.EXPERIAN_HISTO_CENTRALISATION : le numéro que chaque événement de l'affaire garde d'un envoi à l'autre. Un événement neuf prend le suivant du dernier de la liste ; un événement disparu perd sa ligne.
    /// </summary>
    private sealed class Historique
    {
        private sealed class Evenement
        {
            public int? Id, IdAppel, IdDecision, AncienAppel;
            public int Numero, AncienNumero;
            public string Reference = "";
            public bool Repris;
        }

        private readonly List<Evenement> liste;

        internal Historique(List<Rangee> lignes)
            // Une ligne sans référence vient d'avant la reprise : son numéro ne compte plus.
            => liste = [.. lignes.Select(l => new Evenement
            {
                Id = l.N("Id"), IdAppel = l.N("IdAppel"), AncienAppel = l.N("IdAppel"), IdDecision = l.N("IdDecision"), Reference = l.T("Reference"), AncienNumero = l.N("Numero")!.Value,
                Numero = l.T("Reference").Length == 0 ? 0 : l.N("Numero")!.Value,
            })];

        internal int Prendre(string reference, int? idAppel = null, int? idDecision = null)
        {
            var e = liste.FirstOrDefault(x => x.Reference == reference && reference switch { "AUDIENCE_CABINET" => x.IdAppel == idAppel, "DECISION_JUDICIAIRE" => x.IdDecision == idDecision, _ => true });
            if (e is null) liste.Add(e = new Evenement { Numero = liste.Count == 0 ? 1 : liste[^1].Numero + 1, Reference = reference, IdDecision = idDecision });
            (e.Repris, e.IdAppel) = (true, idAppel);
            return e.Numero;
        }

        internal IEnumerable<Ordre> Marques(int instance)
        {
            foreach (var e in liste)
                if (e.Id is { } id)
                {
                    if (!e.Repris) yield return new("DELETE FROM v2.EXPERIAN_HISTO_CENTRALISATION WHERE EXPHC_ID_EXPHC = @e", ("@e", id));
                    else if (e.IdAppel != e.AncienAppel || e.Numero != e.AncienNumero)
                        yield return new("UPDATE v2.EXPERIAN_HISTO_CENTRALISATION SET EXPHC_APPAF_ID_APPAF = @a, EXPHC_NUM_HISTO = @n WHERE EXPHC_ID_EXPHC = @e", ("@a", e.IdAppel), ("@n", e.Numero), ("@e", id));
                }
                else
                    yield return new("""
                        INSERT INTO v2.EXPERIAN_HISTO_CENTRALISATION (EXPHC_ID_EXPHC, EXPHC_INSTN_ID_INSTN, EXPHC_NUM_HISTO, EXPHC_REFERENCE, EXPHC_APPAF_ID_APPAF, EXPHC_DCJDC_ID_DCJDC)
                        SELECT ISNULL(MAX(EXPHC_ID_EXPHC), 0) + 1, @i, @n, @r, @a, @d FROM v2.EXPERIAN_HISTO_CENTRALISATION WITH (UPDLOCK, HOLDLOCK)
                        """, ("@i", instance), ("@n", e.Numero), ("@r", e.Reference), ("@a", e.IdAppel), ("@d", e.IdDecision));
        }
    }

    /// <summary>JHI : l'enrôlement, le calendrier, chaque audience (ce que la précédente a donné, et la suivante), chaque décision.</summary>
    private static void HistoriqueAffaire(Travail t, Rangee i, List<Rangee> appels, List<Rangee> decisions, List<Rangee> mots, Historique historique)
    {
        var role = i.T("Role");
        Fiche Evenement(string date, int numero, string code, int suivi, int enrolement)
        {
            var jhi = t.Ajouter("jhi", "JHI", role);
            (jhi["JHI_D"], jhi["JHI_DN_C"], jhi["JHI_TOP_NUMERISE"]) = (date, code, "0");
            jhi.Numero("JHI_NO", numero);
            jhi.Numero("JHI_AU_NUM_C", suivi);
            jhi.Numero("JHI_AU_NUM_C_ENROL", enrolement);
            return jhi;
        }

        var premier = appels.FirstOrDefault();
        var enrolement = Evenement(i.Vide("Enrolement") ? "19000101" : Jour(i.D("Enrolement")), historique.Prendre("ENROLEMENT", premier?.N("Id")), "ENROLEMENT", -1, premier?.N("IdAudience") ?? -1);
        if (i.Vide("Enrolement")) t.Signalements.Add($"affaire {role} sans date d'enrôlement : transmise au 01/01/1900, à corriger au greffe.");
        if (premier is not null)
        {
            enrolement["JHI_CONVOC_H"] = premier.T("HeureAppel");
            if (t.AVenir(premier.D("DateAudience"), audience: true)) t.AudienceAVenir = true;
        }

        if (i.B("AEtapes") && i.T("Calendrier").Length > 0 && !i.Vide("DebutCalendrier"))
        {
            Evenement(Jour(i.D("DebutCalendrier")), historique.Prendre("CALENDRIER"), i.T("Calendrier"), -1, -1);
            t.Employer("CALENDRIER", i.T("Calendrier"));
        }

        void Decision(Rangee d, int? idAppel, DateTime? date, int suivi)
        {
            var numero = historique.Prendre("DECISION_JUDICIAIRE", idAppel, d.N("Id"));
            if (t.AVenir(date)) return;
            t.Employer("TYPE_DECISION", d.T("Type"));
            var jhi = Evenement(Jour(date), numero, d.T("Type") is { Length: > 0 } type ? type : "DJVIDE", suivi, -1);
            jhi["JHI_MINUTE"] = d.T("Repertoire");
            jhi["JHI_SIGNATURE_ON"] = Oui(d.T("EtatSignature") == "SIGNE_GREFFIER");
            jhi["JHI_DEBAT_CONSEIL_ON"] = Oui(d.B("DebatPublic"));
            Occulter(t, i, jhi, d, mots);
        }

        Rangee? precedent = null;
        foreach (var a in appels)
        {
            if (a.N("Id") != premier!.N("Id"))
            {
                var numero = historique.Prendre("AUDIENCE_CABINET", a.N("Id"));
                // Après une audience à venir, la suivante ne se dit pas.
                if (!t.AudienceAVenir)
                {
                    var plumitif = precedent!.T("CodePlumitif");
                    t.Employer("CODE_PLUMITIF", plumitif);
                    Evenement(Jour(precedent.D("DateAudience")), numero, plumitif.Length > 0 ? plumitif : "CPVIDE", precedent.N("IdAudience")!.Value, a.N("IdAudience")!.Value)["JHI_CONVOC_H"] = a.T("HeureAppel");
                    if (t.AVenir(a.D("DateAudience"), audience: true)) t.AudienceAVenir = true;
                }
            }
            if (decisions.FirstOrDefault(d => d.N("IdAppel") == a.N("Id")) is { } prononcee) Decision(prononcee, a.N("Id"), a.D("DateAudience"), a.N("IdAudience")!.Value);
            precedent = a;
        }
        foreach (var d in decisions.Where(d => d.Vide("IdAppel"))) Decision(d, null, d.D("Date"), -1);
    }

    private const string OccultationSansReglage = "01111111000";

    private static readonly string[] Occultations = ["PM", "PPM", "ADRESSE", "DATE_CIVILES", "PLAQUE_IMMATRICULATION", "CADASTRE", "NUMERO_IDENTIFICATION", "COORDONNEES_ELECTRONIQUES", "NOM_JUGE_GREFFIER", "MOTIFS",
        "MOTIFS_SECRET_AFFAIRES"];

    /// <summary>Ce qu'il faut cacher dans la décision diffusée : le choix du greffe sur cette décision, sinon le réglage DJ_OCCULTATION_PAR_DEFAUT.</summary>
    private static void Occulter(Travail t, Rangee i, Fiche jhi, Rangee d, List<Rangee> mots)
    {
        if (d.N("DJOC_ID_DJOC") is not { } id)
        {
            var reglage = i.T("OccultationParDefaut").Split(';');
            if (reglage.Length != 12) t.Signalements.Add("le réglage DJ_OCCULTATION_PAR_DEFAUT manque ou n'a pas douze valeurs : l'occultation de RIG v2 sans réglage est transmise.");
            (jhi["JHI_INTERET_PART"], jhi["JHI_OCCULTATION"]) = reglage.Length == 12 ? (reglage[0], string.Concat(reglage[1..])) : ("0", OccultationSansReglage);
            return;
        }
        (jhi["JHI_INTERET_PART"], jhi["JHI_OCCULTATION"]) = (Oui(d.B("DJOC_INTERET_PARTICULIER")), string.Concat(Occultations.Select(o => Oui(d.B("DJOC_OCCULTER_" + o)))));
        const int large = 4000;
        foreach (var (masquer, champ) in new[] { (false, "JHI_CONSERVE_ELT"), (true, "JHI_SUPPRIME_ELT") })
        {
            var liste = string.Join("§§", mots.Where(m => m.N("IdOccultation") == id && m.B("AMasquer") == masquer).Select(m => m.T("Mots")));
            if (liste.Length > 2 * large) t.Signalements.Add($"affaire {i.T("Role")} : les mots à {(masquer ? "supprimer" : "garder")} dépassent {2 * large} caractères, ils ne partent pas.");
            else if (liste.Length > 0)
            {
                jhi[champ] = liste[..Math.Min(large, liste.Length)];
                if (liste.Length > large) jhi[champ + "_SUITE"] = liste[large..];
            }
        }
    }

    private static void Partie(Travail t, string role, Rangee p, int numero)
    {
        var jpa = t.Ajouter("jpa", "JPA", role);
        (jpa["JPA_QP_C"], jpa["JPA_NO"], jpa["JPA_RCS_GR_NUME"]) = (Qualite(p.T("Qualification")), numero.ToString(CultureInfo.InvariantCulture), p.T("CodeGreffe"));
        jpa["JPA_RCS_SIREN"] = p.T("Siren").All(char.IsDigit) ? p.T("Siren") : "";
        (jpa["JPA_CI_C"], jpa["JPA_FO_JU_C"], jpa["JPA_NOM_RS"]) = (Civilite(p.T("Civilite")), Forme(t, p.T("Forme"), p.T("FormePartenaire")), p.T("Designation"));
        Adresse(jpa, p);
        jpa["JPA_TY_PE_C"] = TypePersonne(p);
    }

    private static void Representant(Travail t, string role, Rangee avocat, string qualite, int partie, int rang)
    {
        var jre = t.Ajouter("jre", "JRE", role);
        (jre["JRE_QP_C"], jre["JRE_PA_NO"], jre["JRE_NO"]) = (qualite, partie.ToString(CultureInfo.InvariantCulture), rang.ToString(CultureInfo.InvariantCulture));
        (jre["JRE_CI_C"], jre["JRE_FO_JU_C"], jre["JRE_NOM_RS"]) = (Civilite(avocat.T("Civilite")), "", avocat.T("Nom"));
        Adresse(jre, avocat);
        (jre["JRE_TEL"], jre["JRE_MAIL"], jre["JRE_CNBF"], jre["JRE_SIREN"], jre["JRE_TY_PE_C"]) = (avocat.T("Telephone"), avocat.T("Courriel"), avocat.T("Cnbf"), avocat.T("Siren"), TypePersonne(avocat));
    }

    // ------------------------------------------------------------ INTERJCT_AUDIENCE

    /// <summary>EdiINTERJCTAudienceEdiSortant._AudienceAExtraire.</summary>
    internal const string AudiencesAEnvoyer = "SELECT Id FROM pcol.Audience WHERE EstDiffusee = 0 ORDER BY Id";

    private const string LireAudience = """
        SELECT a.Id, a.EstAudience, a.DateAudience, a.Heure, a.DebutReel, a.TypeAudience, a.IdJuge, a.EstNonDisponibleWeb, a.Chambre, a.Section, a.Cabinet, c.Code AS CodeChambre, c.LibelleDeveloppe AS LibelleChambre,
               c.SalleAudience AS SalleChambre, c.EstDePlacement AS PlacementChambre, c.EstDiffusable AS DiffusableChambre, s.Code AS CodeSection, s.SalleAudience AS SalleSection, s.EstDePlacement AS PlacementSection,
               s.EstDiffusable AS DiffusableSection, b.Code AS CodeCabinet, b.LibelleDeveloppe AS LibelleCabinet
        FROM pcol.Audience AS a LEFT JOIN pcol.Chambre AS c ON c.Code = a.Chambre LEFT JOIN pcol.Section AS s ON s.Code = a.Section LEFT JOIN pcol.Cabinet AS b ON b.Code = a.Cabinet
        WHERE a.Id = @id;

        SELECT TOP (1) CMPST_ID_CMAUD AS Id, CMPST_ID_GRASS AS IdGreffier, CMPST_ID_PRQTR AS IdParquetier FROM v2.COMPOSITION WHERE CMPST_ID_ADNC = @id ORDER BY CMPST_NUM_ORDRE, CMPST_ID_CMAUD;

        SELECT SGR_ID_JUG AS IdJuge, SGR_TITRE_SIEGEANT AS Titre FROM v2.SIEGER
        WHERE SGR_ID_CMAUD = (SELECT TOP (1) CMPST_ID_CMAUD FROM v2.COMPOSITION WHERE CMPST_ID_ADNC = @id ORDER BY CMPST_NUM_ORDRE, CMPST_ID_CMAUD) ORDER BY SGR_NUM_ORDRE, SGR_ID_SGR;
        """;

    /// <summary>EdiINTERJCTAudienceEdiSortant.ExtraireRig : une audience, ou un cabinet, et qui la tient.</summary>
    internal static async Task<Extrait> AudienceAsync(SqlConnection cn, string greffe, int id, DateTime maintenant, CancellationToken ct)
    {
        var lu = await LireAsync(cn, LireAudience, ct, ("@id", id));
        var (a, composition, sieges) = (lu[0].Single(), lu[1].FirstOrDefault(), lu[2]);
        var t = new Travail(greffe, maintenant);
        var numero = id.ToString(CultureInfo.InvariantCulture);

        var jau = t.Ajouter("jau", "JAU", numero);
        (jau["JAU_D"], jau["JAU_TU_C"]) = (Jour(a.D("DateAudience")), a.T("TypeAudience"));
        (jau["JAU_H"], jau["JAU_CONV_H"]) = (a.Vide("Heure") ? "00:00" : a.T("Heure"), a.Vide("DebutReel") ? "00:00" : a.T("DebutReel"));
        t.Employer("TYPE_AUD_CAB", a.T("TypeAudience"));
        (jau["JAU_CH_C"], jau["JAU_TI_C"], jau["JAU_PLACEMENT_ON"], jau["JAU_DIFFUSION_ON"]) = ("Non précisé par le greffe", "VIDE", "0", "0");
        if (a.B("EstAudience"))
        {
            var deLaSection = !a.Vide("CodeSection");
            if (!a.Vide("CodeChambre"))
            {
                var code = a.T(deLaSection ? "CodeSection" : "CodeChambre");
                (jau["JAU_CH_C"], jau["JAU_TI_C"]) = (a.T("LibelleChambre"), code);
                t.Employer(deLaSection ? "SECTION" : "CHAMBRE", code);
            }
            (jau["JAU_SECTION_C"], jau["JAU_SALLE_C"]) = (a.T("Section"), a.T(deLaSection ? "SalleSection" : "SalleChambre"));
            if (!a.B("EstNonDisponibleWeb")) (jau["JAU_PLACEMENT_ON"], jau["JAU_DIFFUSION_ON"]) = (Oui(a.B(deLaSection ? "PlacementSection" : "PlacementChambre")), Oui(a.B(deLaSection ? "DiffusableSection" : "DiffusableChambre")));
        }
        else if (!a.Vide("CodeCabinet"))
        {
            (jau["JAU_CH_C"], jau["JAU_TI_C"]) = (a.T("LibelleCabinet"), a.T("CodeCabinet"));
            t.Employer("CODE_CABINET", a.T("CodeCabinet"));
        }

        void Siege(char categorie, int personne, string fonction)
        {
            var jca = t.Ajouter("jca", "JCA", numero);
            (jca["JCA_JPE_CHRONO"], jca["JCA_JTP_C"]) = (t.Personne(categorie, personne), fonction);
        }
        if (composition is not null)
        {
            if (composition.N("IdGreffier") is { } greffier) Siege('1', greffier, "GRF");
            if (composition.N("IdParquetier") is { } parquetier) Siege('3', parquetier, "PRO");
            foreach (var s in sieges.DistinctBy(s => s.N("IdJuge"))) Siege('2', s.N("IdJuge") ?? 0, FonctionDuJuge(s.T("Titre")));
        }
        else if (!a.B("EstAudience") && a.N("IdJuge") is { } juge) Siege('2', juge, "JUG");

        t.Marques.Add(new("UPDATE pcol.Audience SET EstDiffusee = 1, DiffuseeLe = @le WHERE Id = @id", ("@le", maintenant), ("@id", id)));
        return new Extrait(id, Xml("XMLAudience", [new XElement("CodeGreffe", greffe)], t.Blocs), ReferenceAudience(numero, a), t.Marques, t.Signalements);
    }

    /// <summary>AudienceCabinet.Reference : le numéro, le jour, et la section, la chambre ou le cabinet.</summary>
    private static string ReferenceAudience(string numero, Rangee a) => $"{numero} ,{a.D("DateAudience")?.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture)}"
        + (!a.B("EstAudience") ? " , Code Cabinet : " + a.T("Cabinet") : a.Vide("Section") ? " , Chambre : " + a.T("Chambre") : " , Section : " + a.T("Section"));
}
