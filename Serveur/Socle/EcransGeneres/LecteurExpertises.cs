using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES LIGNES DES CINQ ÉCRANS DES EXPERTISES DE L'EXPRESSO (lot 26 du plan-0b5d53ce, 11/12/2026 ; descripteurs :
/// Pont/EcransGeneres/ExpressoExpertises.cs ; gestes : EcrivainExpertises.cs). Mode d'emploi : LecteurEcran.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso :
///   - « Comptes d'expertises » (PROC_EXPERTCOMPTES) : frmExpertComptes.frm m_RemplirLsv (:456-577) -- les mesures ouvertes avant le
///     lendemain de l'arrêté (:487), le débit (DECONS, PFEINF, PFEEGA, PFESUP, PFE, VA, DEBIT), le crédit (RCI, RCC, CREDIT) et le solde
///     (crédit moins débit) des écritures datées avant ce lendemain ou sans date (:478-486) ; filtres : non soldées (solde &lt;&gt; 0) ou un
///     seuil (solde &lt; seuil, :488-500), le numéro d'expertise complété (m_AutoCreeNumRole, ModGeneral.bas:1756-1791), la liste des
///     instances (:506-508), l'année = les 4 premiers caractères du numéro (:511-513), « En cours » (clôture nulle ou après l'arrêté) ou
///     « Clôturées » (:515-518), « Expertises » (MSINS_TYPE_MESURE LIKE 'EXP%') ou « Autres » (:520-530) ; tri par numéro (:532) ;
///   - « Rapprochement des expertises » (PROC_EXPERTERB) : frmExpertERB.frm GetEcritures (:268-358) -- les écritures de la banque choisie
///     (la banque par défaut à l'ouverture, Form_Activate :84-116), non pointées (CPTME_DATE_POINTAGE nulle, par défaut), pointées ou toutes ;
///     le nom : le participant, sinon la partie, le libellé d'un DEBIT ou d'un CREDIT (:318-326) ; tri par date (:300) ;
///   - « Éditions des expertises » (PROC_EXPERTBALANCE) : frmExpertBalance.frm cmdImprimer_Click (:13-180) -- la balance (solde avant la
///     période, débit et crédit de la période, par banque) ou les écritures de la période (journal par date, grand livre par mesure) ;
///   - « Banques d'expertises » (PROC_GESTBANQEXP) : frmLstBanq.frm en mode expertise (« SELECT * FROM BANQUE_EXPERTISE ORDER BY
///     BNQEX_CODE », :165) et la fiche frmExpertBanque.frm (Form_Activate :186-247) ;
///   - « Transfert compte à compte » (PROC_EXPERTTRANSFERT) : les transferts déjà faits -- le DEBIT et le CREDIT que frmExpertTransfert.frm
///     cmdValider_Click (:17-63) écrit sur la mesure « EXPERTISE ».
/// ÉTATS (règle écrite) : un compte ou une écriture au débit -> AFaire « Débiteur », au crédit -> EnCours « Créditeur », soldé -> Validee ;
///   une écriture non pointée -> AFaire, pointée -> Validee ; une banque par défaut -> Validee, avec écritures -> EnCours, sans -> AFaire ;
///   un transfert fait -> Validee (sa seule marche franchie).
/// </summary>
internal static class Expertises
{
    /// <summary>Les opérations au débit d'un compte de mesure (frmExpertComptes.frm:479, frmExpertERB.frm:247).</summary>
    internal const string Debits = "'DECONS', 'PFEINF', 'PFEEGA', 'PFESUP', 'PFE', 'VA', 'DEBIT'";

    /// <summary>Les opérations au crédit (frmExpertComptes.frm:481, frmExpertERB.frm:243).</summary>
    internal const string Credits = "'RCI', 'RCC', 'CREDIT'";

    internal static bool EstCredit(string type) => type is "RCI" or "RCC" or "CREDIT";

    /// <summary>La mesure générale des transferts (frmExpertTransfert.frm:139, frmExpertComptes.frm Command1_Click :608).</summary>
    internal const string MesureGenerale = "EXPERTISE";

    /// <summary>
    /// m_AutoCreeNumRole (ModGeneral.bas:1756-1791) : un numéro de moins de 10 caractères qui porte une lettre se complète -- l'année
    /// avant la lettre (m_FormaterNumPCAvantLettre :1321-1345 : vide = l'année en cours, 2 chiffres = 20xx sous 50, 19xx sinon, 1 ou 3
    /// chiffres complétés par l'année en cours), le rang après la lettre sur 5 chiffres (m_FormaterNumRoleApresLettre). Plusieurs numéros
    /// séparés par « ; ». En majuscules (txtExpertise_Validate :1033-1037).
    /// </summary>
    internal static string CompleterNumero(string saisi, DateTime aujourdhui)
    {
        var annee = aujourdhui.Year.ToString(CultureInfo.InvariantCulture);
        static bool Chiffre(char c) => c is >= '0' and <= '9';
        var numeros = saisi.Replace(" ", "", StringComparison.Ordinal).Split(';', StringSplitOptions.RemoveEmptyEntries).Select(n =>
        {
            if (n.Length >= 10) return n.ToUpperInvariant();
            var lettre = n.ToList().FindIndex(c => !Chiffre(c));
            if (lettre < 0) return n.ToUpperInvariant();
            var fin = lettre;
            while (fin < n.Length && !Chiffre(n[fin])) fin++;
            var avant = n[..lettre];
            avant = avant.Length switch
            {
                4 => avant,
                0 => annee,
                1 => (string.CompareOrdinal(avant, annee[3..]) <= 0 ? annee[..3] : "200") + avant,
                2 => string.CompareOrdinal(avant, "50") < 0 ? "20" + avant : "19" + avant,
                3 => "2" + avant,
                _ => avant,
            };
            return (avant + n[lettre..fin] + n[fin..].PadLeft(5, '0')).ToUpperInvariant();
        });
        return string.Join(";", numeros);
    }

    /// <summary>« oui » d'une case de critère.</summary>
    internal static bool Coche(string? saisi) => CriteresConsultation.OuiNon(saisi) == true;

    /// <summary>Le nom d'une partie ou d'un participant (ConstruitNom, frmExpertComptes.frm:984-1000) : la civilité en minuscules sauf
    /// l'initiale, aucune pour une personne morale (« PM ») ou non définie (« ND »).</summary>
    internal static string Nom(string civilite, string nom)
    {
        var c = civilite.Trim();
        var t = c is "" or "PM" or "ND" ? "" : c.Length > 1 ? char.ToUpperInvariant(c[0]) + c[1..].ToLowerInvariant() : c.ToUpperInvariant();
        return (t + " " + nom.Trim()).Trim();
    }

    /// <summary>fac.Banque tient plusieurs sortes de banques : celles-ci sont les banques d'expertise.</summary>
    internal const string UsageBanque = "Expertise", DesExpertises = "Usage = N'" + UsageBanque + "'";

    /// <summary>La banque d'expertise par son code (critère « Banque ») ; sans code : la banque par défaut, sinon la première par code
    /// (frmExpertERB.frm Form_Activate :92-108). Null : aucune banque d'expertise.</summary>
    internal static async Task<(int Id, string Code)?> BanqueAsync(SqlConnection baseGreffe, SqlTransaction? transaction, string? code, CancellationToken ct)
    {
        var sql = code is null
            ? $"SELECT TOP (1) Id, Code FROM fac.Banque WHERE {DesExpertises} ORDER BY CASE WHEN EstParDefaut = 1 THEN 0 ELSE 1 END, Id"
            : $"SELECT TOP (1) Id, Code FROM fac.Banque WHERE {DesExpertises} AND Code = @code ORDER BY Id";
        await using var cmd = new SqlCommand(sql, baseGreffe, transaction);
        if (code is not null) cmd.Parameters.Add(new SqlParameter("@code", System.Data.SqlDbType.NVarChar, 10) { Value = code });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.GetString(1)) : null;
    }

    /// <summary>L'état d'un solde : débiteur -> AFaire, créditeur -> EnCours, soldé -> Validee.</summary>
    internal static string EtatSolde(decimal solde) => solde < 0 ? "AFaire" : solde > 0 ? "EnCours" : "Validee";

    internal static string SensSolde(decimal solde) => solde < 0 ? " débiteur" : solde > 0 ? " créditeur" : "";
}

/// <summary>« Comptes d'expertises » (PROC_EXPERTCOMPTES) : les comptes des mesures (voir l'en-tête).</summary>
internal sealed class LecteurComptesExpertises : IRechercheEcran
{
    public string Procedure => "PROC_EXPERTCOMPTES";

    internal const string CritereExpertise = "N° d'expertise", CritereInstance = "N° d'instance", CritereAnnee = "Année", CritereEtat = "État",
                          CritereType = "Type", CritereArrete = "Arrêté au", CritereNonSoldees = "Non soldées", CritereSeuil = "Seuil";

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereExpertise, CritereInstance, CritereAnnee, CritereEtat, CritereType, CritereNonSoldees, CritereSeuil];   // « Arrêté au » : une saisie (ParametresCherchent)

    // Le débit, le crédit et le solde (crédit moins débit) des écritures datées avant le lendemain de l'arrêté, ou sans date (:478-486).
    private const string Requete = $"""
        SELECT TOP (@plafond) m.Id AS MSINS_ID_MSINS, m.NumeroMesure AS MSINS_NUM_MESURE, m.TypeMesure AS MSINS_TYPE_MESURE, i.NumeroRole AS INSTN_NUM_ROLE, i.NomCourant AS INSTN_NOM_COURANT, s.Debit, s.Credit,
               s.Credit - s.Debit AS Solde, COUNT(*) OVER () AS Total
        FROM pcol.Mesure AS m INNER JOIN pcol.Instance AS i ON i.Id = m.IdInstance
        CROSS APPLY (SELECT ISNULL(SUM(CASE WHEN c.TypeOperationMesure IN ({Expertises.Debits}) THEN ROUND(c.MontantTtc, 2) END), 0) AS Debit,
                            ISNULL(SUM(CASE WHEN c.TypeOperationMesure IN ({Expertises.Credits}) THEN ROUND(c.MontantTtc, 2) END), 0) AS Credit
                     FROM pcol.OperationMesure AS c WHERE c.IdMesure = m.Id AND (c.OpereeLe < @lendemain OR c.OpereeLe IS NULL)) AS s
        WHERE (m.DateOuverture IS NULL OR m.DateOuverture < @lendemain) /*filtres*/
        ORDER BY m.NumeroMesure
        """;

    // RIG v2 ouvre cet écran sans liste (frmExpertComptes.frm Form_Activate :654-677 ne charge rien : « Charger », CmdCharger_Click :449-454) : la liste vient des critères (ChercherAsync).
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (sql, parametres) = Lecture(recherche, aujourdhui, plafond);
        return LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, parametres);
    }

    /// <summary>La date d'arrêté (DtpFin, aujourd'hui à l'ouverture : Form_Activate :659).</summary>
    internal static DateTime Arrete(RechercheEcran recherche, DateTime aujourdhui) => (CriteresConsultation.Date(recherche.Critere(CritereArrete)) ?? aujourdhui).Date;

    /// <summary>La requête des comptes et ses paramètres ; partagée avec l'écrivain (l'état des comptes relit ses lignes).</summary>
    internal static (string Sql, SqlParameter[] Parametres) Lecture(RechercheEcran recherche, DateTime aujourdhui, int plafond)
    {
        var arrete = Arrete(recherche, aujourdhui);
        var f = new FiltresRecherche();
        if (Expertises.Coche(recherche.Critere(CritereNonSoldees))) f.Ajouter("s.Credit - s.Debit <> 0");
        else if (CriteresConsultation.Montant(recherche.Critere(CritereSeuil)) is { } seuil) f.Ajouter("s.Credit - s.Debit < @seuil", ("@seuil", seuil));
        var expertise = recherche.Critere(CritereExpertise) is { } e ? Expertises.CompleterNumero(e, aujourdhui) : null;
        if (expertise is not null) f.Ajouter("m.NumeroMesure = @expertise", ("@expertise", expertise));
        if (recherche.Critere(CritereInstance) is { } inst)
        {
            // m_TransformerEnSQL : la liste des numéros d'instance séparés par « ; » (ou « , »), chacun complété comme le numéro.
            var roles = Expertises.CompleterNumero(inst.Replace(',', ';'), aujourdhui).Split(';', StringSplitOptions.RemoveEmptyEntries);
            f.Ajouter($"i.NumeroRole IN ({string.Join(", ", roles.Select((_, n) => $"@role{n}"))})", [.. roles.Select((r, n) => ($"@role{n}", (object?)r))]);
        }
        // L'année ne vaut que sans numéro d'expertise (txtExpertise_Change :1021-1031 grise la liste).
        if (expertise is null && recherche.Critere(CritereAnnee) is { } annee && !annee.Equals("Tous", StringComparison.OrdinalIgnoreCase))
            f.Ajouter("LEFT(m.NumeroMesure, 4) = @annee", ("@annee", annee));
        switch (recherche.Critere(CritereEtat) ?? "En cours")
        {
            case var t when t.Equals("En cours", StringComparison.OrdinalIgnoreCase):
                f.Ajouter("(m.DateCloture IS NULL OR m.DateCloture > @arreteSoir)");
                break;
            case var t when t.StartsWith("Cl", StringComparison.OrdinalIgnoreCase):
                f.Ajouter("m.DateCloture IS NOT NULL AND m.DateCloture <= @arreteSoir");
                break;
        }
        f.Ajouter((recherche.Critere(CritereType) ?? "Expertises").Equals("Autres", StringComparison.OrdinalIgnoreCase)
            ? "m.TypeMesure NOT LIKE 'EXP%'" : "m.TypeMesure LIKE 'EXP%'");
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(m.NumeroMesure LIKE @texte OR i.NumeroRole LIKE @texte OR i.NomCourant LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return (Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal),
            f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@lendemain", arrete.AddDays(1)),
                         new SqlParameter("@arreteSoir", arrete.AddHours(23).AddMinutes(59).AddSeconds(59))));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var solde = CriteresConsultation.Decimal(r, "Solde") ?? 0m;
        var type = FormeLigne.Texte(r, "MSINS_TYPE_MESURE");
        var expertise = type.StartsWith("EXP", StringComparison.OrdinalIgnoreCase);
        return new LigneLue($"{(expertise ? "Expertise" : "Mesure")} {FormeLigne.Texte(r, "MSINS_NUM_MESURE")} · instance {FormeLigne.Texte(r, "INSTN_NUM_ROLE")}",
            FormeLigne.Joindre(FormeLigne.Texte(r, "INSTN_NOM_COURANT"), $"solde {CriteresConsultation.Euros(solde)}{Expertises.SensSolde(solde)}"),
            expertise ? "Expertises" : "Autres mesures", Expertises.EtatSolde(solde), [])
        { Id = FormeLigne.Texte(r, "MSINS_ID_MSINS") };
    }
}

/// <summary>
/// « Écritures des comptes d'expertises » (PROC_EXPERTECRITURES) : les écritures du compte des mesures cherchées, comme la gestion du compte
/// d'une mesure de RIG v2 (Source\VB6\Bin Ult Cliente\CLI_FACTURATION\frmMesureInstruction.frm m_remplirLvw :886-1078, « ORDER BY CPTME_DATE,
/// CPTME_ID_CPTME ») : ses trois cadres en groupes -- les demandes de consignation (DCI, DCC : la partie, la date limite, « Acquittée » calculée
/// par la répartition des consignations reçues, CompteMesure.Repartition), les taxations, ordres de paiement et demandes d'acompte (TAXE*, OP,
/// DVA : la partie, l'expert, la TVA), les autres écritures (consignations reçues, acomptes, paiements, déconsignations, débits et crédits : la
/// partie ou « Expert : », le payeur, le libellé d'un débit ou d'un crédit, la référence de pointage). RIG v2 l'ouvre sur UNE mesure : sans numéro
/// d'expertise, d'instance ni texte, aucune ligne. Le mandataire de la partie (« / mandataire », :925) n'est pas repris dans la ligne.
/// ÉTATS (règle écrite) : une demande non acquittée -> AFaire « À consigner » ; une écriture pointée -> Validee « Pointée » ; toute autre -> EnCours
/// « Enregistrée ».
/// </summary>
internal sealed class LecteurEcrituresExpertises : IRechercheEcran
{
    public string Procedure => "PROC_EXPERTECRITURES";

    internal const string CritereExpertise = "N° d'expertise", CritereInstance = "N° d'instance";

    internal const string GroupeDemandes = "Demandes de consignation", GroupeFrais = "Taxations, ordres et demandes d'acompte", GroupeEcritures = "Écritures du compte";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereExpertise, CritereInstance];

    private const string Requete = """
        SELECT c.Id AS CPTME_ID_CPTME, c.IdMesure AS CPTME_ID_MSINS, m.NumeroMesure AS MSINS_NUM_MESURE, c.TypeOperationMesure AS CPTME_TYPE_OPERATION, c.OpereeLe AS CPTME_DATE, c.LimiteLe AS CPTME_DATE_LIMITE,
               CONVERT(decimal(19, 4), ISNULL(c.MontantTtc, 0)) AS Montant, CONVERT(decimal(19, 4), c.MontantTva) AS Tva, c.IdOperationLiee AS CPTME_ID_CPTME_LIE,
               c.IdSecondeOperationLiee AS CPTME_ID_CPTME_2, c.ReferencePointage AS CPTME_REFERENCE_POINTAGE, c.Libelle AS CPTME_LIBELLE, c.NomTireur AS CPTME_NOM_TIREUR, c.NumeroTitre AS CPTME_NUM_TITRE, p.Civilite AS PRT_CIVILITE, p.Denomination AS PRT_DESIGNATION,
               pc.Civilite AS PRTCP_CIVILITE, pc.Denomination AS PRTCP_NOM
        FROM pcol.OperationMesure AS c INNER JOIN pcol.Mesure AS m ON m.Id = c.IdMesure INNER JOIN pcol.Instance AS i ON i.Id = m.IdInstance
        LEFT JOIN pcol.PartieNommee AS p ON p.Id = c.IdPartie LEFT JOIN pcol.ParticipantNomme AS pc ON pc.Id = c.IdParticipant
        WHERE 1 = 1 /*filtres*/
        ORDER BY m.NumeroMesure, c.OpereeLe, c.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    private sealed record Lue(CompteMesure.LigneCompte Ligne, int Mesure, string Numero, DateTime? Date, DateTime? Limite, decimal? Tva, string Reference, string Libelle,
                              string Payeur, string Titre, string Partie, string Expert);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (recherche.Critere(CritereExpertise) is { } e)
        {
            var numeros = Expertises.CompleterNumero(e.Replace(',', ';'), aujourdhui).Split(';', StringSplitOptions.RemoveEmptyEntries);
            f.Ajouter($"m.NumeroMesure IN ({string.Join(", ", numeros.Select((_, n) => $"@mesure{n}"))})", [.. numeros.Select((x, n) => ($"@mesure{n}", (object?)x))]);
        }
        if (recherche.Critere(CritereInstance) is { } inst)
        {
            var roles = Expertises.CompleterNumero(inst.Replace(',', ';'), aujourdhui).Split(';', StringSplitOptions.RemoveEmptyEntries);
            f.Ajouter($"i.NumeroRole IN ({string.Join(", ", roles.Select((_, n) => $"@role{n}"))})", [.. roles.Select((r, n) => ($"@role{n}", (object?)r))]);
        }
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(m.NumeroMesure LIKE @texte OR i.NumeroRole LIKE @texte OR i.NomCourant LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (f.Vide) return new LignesLues([], 0);
        var lues = new List<Lue>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), ct, f.Parametres()))
            while (await r.ReadAsync(ct))
            {
                int? Entier(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                lues.Add(new Lue(new CompteMesure.LigneCompte(r.GetInt32(0), FormeLigne.Texte(r, "CPTME_TYPE_OPERATION").Trim(), r.GetDecimal(6), Entier("CPTME_ID_CPTME_LIE"),
                        Entier("CPTME_ID_CPTME_2")), r.GetInt32(1), FormeLigne.Texte(r, "MSINS_NUM_MESURE"), FormeLigne.DateDe(r, "CPTME_DATE"),
                    FormeLigne.DateDe(r, "CPTME_DATE_LIMITE"), r.IsDBNull(7) ? null : r.GetDecimal(7), FormeLigne.Texte(r, "CPTME_REFERENCE_POINTAGE").Trim(),
                    FormeLigne.Texte(r, "CPTME_LIBELLE"), FormeLigne.Texte(r, "CPTME_NOM_TIREUR"), FormeLigne.Texte(r, "CPTME_NUM_TITRE"),
                    Expertises.Nom(FormeLigne.Texte(r, "PRT_CIVILITE"), FormeLigne.Texte(r, "PRT_DESIGNATION")),
                    Expertises.Nom(FormeLigne.Texte(r, "PRTCP_CIVILITE"), FormeLigne.Texte(r, "PRTCP_NOM"))));
            }
        // La répartition, mesure par mesure, sur toutes ses écritures dans l'ordre du compte.
        var recu = lues.GroupBy(l => l.Mesure).SelectMany(g => CompteMesure.Repartition([.. g.Select(l => l.Ligne)])).ToDictionary(x => x.Key, x => x.Value);
        var lignes = lues.Take(Math.Max(plafond, 0)).Select(l => Ligne(l, recu)).ToList();
        return new LignesLues(lignes, lues.Count);
    }

    private static LigneLue Ligne(Lue l, Dictionary<int, decimal> recu)
    {
        var type = l.Ligne.Type;
        var libelle = CompteMesure.Libelle(type);
        // Une écriture sans date (des demandes de RIG_DEV en ont) : RIG v2 laisse la colonne vide (Format(Null, "DD/MM/YYYY"), :921).
        var nom = $"{char.ToUpperInvariant(libelle[0])}{libelle[1..]}{(l.Date is { } d ? $" du {FormeLigne.Date(d)}" : "")} · {CriteresConsultation.Euros(l.Ligne.Montant)}";
        string groupe, etat;
        var precisions = new List<string?> { $"expertise {l.Numero}" };
        if (CompteMesure.EstDemande(type))
        {
            var acquittee = CompteMesure.Acquittee(l.Ligne.Montant, recu.GetValueOrDefault(l.Ligne.Id));
            groupe = GroupeDemandes;
            etat = acquittee ? "EnCours" : "AFaire";
            precisions.Add(l.Partie);
            if (l.Limite is { } limite) precisions.Add($"à consigner avant le {FormeLigne.Date(limite)}");
            precisions.Add(acquittee ? "acquittée" : $"reçu {CriteresConsultation.Euros(recu.GetValueOrDefault(l.Ligne.Id))}");
        }
        else if (!CompteMesure.DernierCadre(type))
        {
            groupe = GroupeFrais;
            etat = "EnCours";
            precisions.Add(l.Partie.Length > 0 ? l.Partie : null);
            precisions.Add(l.Expert.Length > 0 ? $"expert : {l.Expert}" : null);
            if (CompteMesure.EstTaxation(type) && l.Tva is { } tva) precisions.Add($"TVA {CriteresConsultation.Euros(tva)}");
        }
        else
        {
            groupe = GroupeEcritures;
            etat = l.Reference.Length > 0 ? "Validee" : "EnCours";
            // La partie d'une consignation ou d'une déconsignation, « Expert : » des autres, le libellé d'un débit ou d'un crédit (m_remplirLvw :1022-1052).
            precisions.Add(type is "DEBIT" or "CREDIT" ? l.Libelle : type is "RCI" or "RCC" or "DECONS" ? l.Partie : $"Expert : {l.Expert}");
            precisions.Add(l.Payeur.Length > 0 ? $"payeur {l.Payeur}" : null);
            precisions.Add(l.Titre.Length > 0 ? $"titre {l.Titre}" : null);
            precisions.Add(l.Reference.Length > 0 ? $"pointée « {l.Reference} »" : "non pointée");
        }
        precisions.Add(type);
        return new LigneLue(nom, FormeLigne.Joindre([.. precisions]), groupe, etat, []) { Id = l.Ligne.Id.ToString(CultureInfo.InvariantCulture) };
    }
}

/// <summary>« Rapprochement des expertises » (PROC_EXPERTERB) : les écritures d'une banque d'expertise (voir l'en-tête).</summary>
internal sealed class LecteurRapprochementExpertises : IRechercheEcran
{
    public string Procedure => "PROC_EXPERTERB";

    internal const string CritereBanque = "Banque", CritereEcritures = "Écritures", CritereExpertise = "N° d'expertise";

    // La banque et les écritures sont des saisies de l'écran (ParametresCherchent), lues ici comme critères ; le numéro d'expertise filtre la liste.
    public IReadOnlyCollection<string> Criteres { get; } = [CritereExpertise];

    private const string Requete = """
        SELECT TOP (@plafond) c.Id AS CPTME_ID_CPTME, c.OpereeLe AS CPTME_DATE, m.NumeroMesure AS MSINS_NUM_MESURE, c.TypeOperationMesure AS CPTME_TYPE_OPERATION, c.NumeroTitre AS CPTME_NUM_TITRE, c.MontantTtc AS CPTME_MONTANT_TTC,
               c.Libelle AS CPTME_LIBELLE, c.PointeeLe AS CPTME_DATE_POINTAGE, c.ReferencePointage AS CPTME_REFERENCE_POINTAGE, pc.Denomination AS PRTCP_NOM, p.Denomination AS PRT_DESIGNATION, COUNT(*) OVER () AS Total
        FROM pcol.OperationMesure AS c INNER JOIN pcol.Mesure AS m ON m.Id = c.IdMesure
        LEFT JOIN pcol.PartieNommee AS p ON p.Id = c.IdPartie LEFT JOIN pcol.ParticipantNomme AS pc ON pc.Id = c.IdParticipant
        WHERE c.TypeOperationMesure IN ('DECONS', 'PFEINF', 'PFEEGA', 'PFESUP', 'PFE', 'VA', 'DEBIT', 'RCI', 'RCC', 'CREDIT')
          AND c.IdBanque = @banque /*filtres*/
        ORDER BY c.OpereeLe, c.Id
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (await Expertises.BanqueAsync(baseGreffe, null, recherche.Critere(CritereBanque), ct) is not { } banque) return new LignesLues([], 0);
        var f = new FiltresRecherche();
        switch (recherche.Critere(CritereEcritures) ?? "Non pointées")
        {
            case var t when t.StartsWith("Non", StringComparison.OrdinalIgnoreCase): f.Ajouter("c.PointeeLe IS NULL"); break;
            case var t when t.StartsWith("Point", StringComparison.OrdinalIgnoreCase): f.Ajouter("c.PointeeLe IS NOT NULL"); break;
        }
        if (recherche.Critere(CritereExpertise) is { } e) f.Ajouter("m.NumeroMesure = @expertise", ("@expertise", Expertises.CompleterNumero(e, aujourdhui)));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(m.NumeroMesure LIKE @texte OR c.NumeroTitre LIKE @texte OR c.Libelle LIKE @texte OR p.Denomination LIKE @texte OR pc.Denomination LIKE @texte)",
                ("@texte", FormeLigne.Contient(recherche.Texte)));
        return await LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond), new SqlParameter("@banque", banque.Id)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var type = FormeLigne.Texte(r, "CPTME_TYPE_OPERATION");
        var montant = CriteresConsultation.Decimal(r, "CPTME_MONTANT_TTC") ?? 0m;
        // Le nom : le participant, sinon la partie ; le libellé d'un DEBIT ou d'un CREDIT (GetEcritures :318-326).
        var nom = type is "DEBIT" or "CREDIT" ? FormeLigne.Texte(r, "CPTME_LIBELLE")
            : FormeLigne.Texte(r, "PRTCP_NOM") is { Length: > 0 } pc ? pc : FormeLigne.Texte(r, "PRT_DESIGNATION");
        var pointage = FormeLigne.DateDe(r, "CPTME_DATE_POINTAGE");
        var titre = FormeLigne.Texte(r, "CPTME_NUM_TITRE");
        return new LigneLue($"Écriture du {FormeLigne.Date(FormeLigne.DateDe(r, "CPTME_DATE"))} · {type} · {CriteresConsultation.Euros(montant)}",
            FormeLigne.Joindre($"expertise {FormeLigne.Texte(r, "MSINS_NUM_MESURE")}", nom, titre.Length > 0 ? $"titre {titre}" : null,
                pointage is { } p ? $"pointée « {FormeLigne.Texte(r, "CPTME_REFERENCE_POINTAGE")} » le {FormeLigne.Date(p)}" : "non pointée"),
            Expertises.EstCredit(type) ? "Crédits" : "Débits", pointage is null ? "AFaire" : "Validee", [])
        { Id = FormeLigne.Texte(r, "CPTME_ID_CPTME") };
    }
}

/// <summary>« Éditions des expertises » (PROC_EXPERTBALANCE) : la balance des comptes, ou les écritures du journal et du grand livre.</summary>
internal sealed class LecteurEditionsExpertises : IRechercheEcran
{
    public string Procedure => "PROC_EXPERTBALANCE";

    internal const string CriterePeriode = "Période", CritereBanque = "Banque", CritereType = "Type", CritereEdition = "Édition",
                          CritereNonSoldees = "Non soldées", CritereNonSoldeesPeriode = "Non soldées sur la période";
    internal const string Balance = "Balance", Journal = "Journal", GrandLivre = "Grand livre";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePeriode, CritereBanque, CritereType, CritereEdition, CritereNonSoldees, CritereNonSoldeesPeriode];

    /// <summary>Les critères lus : la période (du 1er janvier au jour : Form_Load :563-564 ; le début ramené au 1er du mois, DtpDebut_Validate
    /// :557-559), la banque (0 : toutes), le type (« Expertises » par défaut) et l'édition.</summary>
    internal sealed record Choix(DateTime Du, DateTime Au, int Banque, string? CodeBanque, string Type, string Edition, bool NonSoldees, bool NonSoldeesPeriode);

    internal static async Task<Choix?> ChoixAsync(SqlConnection baseGreffe, SqlTransaction? transaction, RechercheEcran recherche, DateTime aujourdhui, CancellationToken ct)
    {
        var bornes = (recherche.Critere(CriterePeriode) ?? "").Split('|');
        var du = CriteresConsultation.Date(bornes[0]) ?? new DateTime(aujourdhui.Year, 1, 1);
        du = new DateTime(du.Year, du.Month, 1);
        var au = (CriteresConsultation.Date(bornes.Length > 1 ? bornes[1] : null) ?? aujourdhui).Date;
        var code = recherche.Critere(CritereBanque) is { } c && !c.StartsWith('*') ? c : null;
        var banque = 0;
        if (code is not null)
        {
            if (await Expertises.BanqueAsync(baseGreffe, transaction, code, ct) is not { } b) return null;
            banque = b.Id;
        }
        var type = recherche.Critere(CritereType) ?? "Expertises";
        var edition = recherche.Critere(CritereEdition) ?? Balance;
        return new Choix(du, au, banque, code, type, edition, Expertises.Coche(recherche.Critere(CritereNonSoldees)),
            Expertises.Coche(recherche.Critere(CritereNonSoldeesPeriode)));
    }

    /// <summary>Le filtre du type de mesure (cboTypeExpertise, :130-136), sur l'alias <paramref name="alias"/>.</summary>
    internal static string FiltreType(string type, string alias) => type switch
    {
        "Expertises" => $" AND {alias}.TypeMesure LIKE 'EXP%'",
        "Autres" => $" AND {alias}.TypeMesure NOT LIKE 'EXP%'",
        _ => "",
    };

    // La balance (:22-128) : le solde avant le début, le débit et le crédit de la période (« (date >= début AND date <= fin 23:59:59) OR
    // date IS NULL »), sur la banque choisie ; non soldées : le solde à la fin <> 0, ou (période) mouvementées dans la période.
    private static string RequeteBalance(Choix c) => $"""
        SELECT TOP (@plafond) m.Id AS MSINS_ID_MSINS, m.NumeroMesure AS MSINS_NUM_MESURE, i.NumeroRole AS INSTN_NUM_ROLE, i.NomCourant AS INSTN_NOM_COURANT, s.Debit, s.Credit, s.SoldePrec, COUNT(*) OVER () AS Total
        FROM pcol.Mesure AS m INNER JOIN pcol.Instance AS i ON i.Id = m.IdInstance
        CROSS APPLY (SELECT
            ISNULL(SUM(CASE WHEN x.TypeOperationMesure IN ({Expertises.Debits}) AND ((x.OpereeLe >= @du AND x.OpereeLe <= @auSoir) OR x.OpereeLe IS NULL) THEN ROUND(x.MontantTtc, 2) END), 0) AS Debit,
            ISNULL(SUM(CASE WHEN x.TypeOperationMesure IN ({Expertises.Credits}) AND ((x.OpereeLe >= @du AND x.OpereeLe <= @auSoir) OR x.OpereeLe IS NULL) THEN ROUND(x.MontantTtc, 2) END), 0) AS Credit,
            ISNULL(SUM(CASE WHEN x.TypeOperationMesure IN ({Expertises.Credits}) AND x.OpereeLe < @du THEN ROUND(x.MontantTtc, 2) END), 0)
              - ISNULL(SUM(CASE WHEN x.TypeOperationMesure IN ({Expertises.Debits}) AND x.OpereeLe < @du THEN ROUND(x.MontantTtc, 2) END), 0) AS SoldePrec,
            ISNULL(SUM(CASE WHEN x.TypeOperationMesure IN ({Expertises.Credits}) AND (x.OpereeLe < @lendemain OR x.OpereeLe IS NULL) THEN ROUND(x.MontantTtc, 2) END), 0)
              - ISNULL(SUM(CASE WHEN x.TypeOperationMesure IN ({Expertises.Debits}) AND (x.OpereeLe < @lendemain OR x.OpereeLe IS NULL) THEN ROUND(x.MontantTtc, 2) END), 0) AS SoldeFin,
            COUNT(CASE WHEN x.TypeOperationMesure IN ({Expertises.Credits}, {Expertises.Debits}) AND x.OpereeLe >= @du AND x.OpereeLe < @lendemain THEN 1 END) AS Mouvements
            FROM pcol.OperationMesure AS x WHERE x.IdMesure = m.Id{(c.Banque != 0 ? " AND x.IdBanque = @banque" : "")}) AS s
        WHERE 1 = 1{(c.NonSoldees || c.NonSoldeesPeriode ? $" AND (s.SoldeFin <> 0{(c.NonSoldeesPeriode ? " OR s.Mouvements > 0" : "")})" : "")}{FiltreType(c.Type, "m")} /*texte*/
        ORDER BY m.NumeroMesure
        """;

    // Le journal (:131-176, par date) et le grand livre (:177-226, par mesure) : les écritures de la période (« CPTME_DATE BETWEEN début AND
    // fin 23:59:59 »), sur la banque choisie, au libellé de leur opération (TYPE_OPERATION.R_TYPEOPERAT_SIMPLIFIE_EDIT).
    private static string RequeteEcritures(Choix c) => $"""
        SELECT TOP (@plafond) x.Id AS CPTME_ID_CPTME, x.OpereeLe AS CPTME_DATE, m.NumeroMesure AS MSINS_NUM_MESURE, x.TypeOperationMesure AS CPTME_TYPE_OPERATION, t.LibelleEdition AS R_TYPEOPERAT_SIMPLIFIE_EDIT, x.MontantTtc AS CPTME_MONTANT_TTC,
               CASE WHEN x.TypeOperationMesure IN ('RCI', 'RCC') THEN p.Denomination WHEN x.TypeOperationMesure IN ('DEBIT', 'CREDIT') THEN x.Libelle END AS Payeur,
               CASE WHEN x.TypeOperationMesure IN ('VA', 'PFE', 'PFEINF', 'PFEEGA', 'PFESUP') THEN pc.Denomination WHEN x.TypeOperationMesure = 'DECONS' THEN p.Denomination END AS Beneficiaire,
               COUNT(*) OVER () AS Total
        FROM pcol.Mesure AS m INNER JOIN pcol.OperationMesure AS x ON x.IdMesure = m.Id
        INNER JOIN pcol.TypeOperationMesure AS t ON t.Code = x.TypeOperationMesure
        LEFT JOIN pcol.PartieNommee AS p ON p.Id = x.IdPartie LEFT JOIN pcol.ParticipantNomme AS pc ON pc.Id = x.IdParticipant
        WHERE x.OpereeLe BETWEEN @du AND @auSoir AND x.TypeOperationMesure IN ({Expertises.Credits}, {Expertises.Debits})
          {(c.Banque != 0 ? "AND x.IdBanque = @banque" : "")}{FiltreType(c.Type, "m")} /*texte*/
        ORDER BY {(c.Edition == GrandLivre ? "m.NumeroMesure, x.OpereeLe" : "x.OpereeLe, m.NumeroMesure")}, x.Id
        """;

    /// <summary>La requête des lignes et ses paramètres (au plus <paramref name="plafond"/>) ; partagée avec l'écrivain.</summary>
    internal static (string Sql, SqlParameter[] Parametres) Lecture(Choix c, string? texte, int plafond)
    {
        var balance = c.Edition is not (Journal or GrandLivre);
        var sql = balance ? RequeteBalance(c) : RequeteEcritures(c);
        var p = new List<SqlParameter>
        {
            new("@plafond", plafond), new("@du", c.Du), new("@auSoir", c.Au.AddHours(23).AddMinutes(59).AddSeconds(59)), new("@lendemain", c.Au.AddDays(1)),
            new("@banque", c.Banque),
        };
        if (!string.IsNullOrWhiteSpace(texte))
        {
            sql = sql.Replace("/*texte*/", balance ? "AND (m.NumeroMesure LIKE @texte OR i.NumeroRole LIKE @texte OR i.NomCourant LIKE @texte)"
                                                   : "AND (m.NumeroMesure LIKE @texte OR x.Libelle LIKE @texte)", StringComparison.Ordinal);
            p.Add(new SqlParameter("@texte", FormeLigne.Contient(texte)));
        }
        return (sql, [.. p]);
    }

    // RIG v2 ouvre cet écran sans liste (frmExpertBalance.frm : des critères et « Imprimer ») : la liste vient des critères (ChercherAsync).
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (await ChoixAsync(baseGreffe, null, recherche, aujourdhui, ct) is not { } c) return new LignesLues([], 0);
        var (sql, parametres) = Lecture(c, recherche.Texte, plafond);
        return await LectureEcran.LireAsync(baseGreffe, sql, c.Edition is Journal or GrandLivre ? LigneEcriture : LigneCompte, ct, parametres);
    }

    private static LigneLue LigneCompte(SqlDataReader r)
    {
        var (debit, credit, prec) = (CriteresConsultation.Decimal(r, "Debit") ?? 0m, CriteresConsultation.Decimal(r, "Credit") ?? 0m, CriteresConsultation.Decimal(r, "SoldePrec") ?? 0m);
        var solde = prec + credit - debit;
        var numero = FormeLigne.Texte(r, "MSINS_NUM_MESURE");
        return new LigneLue(numero, FormeLigne.Joindre($"instance {FormeLigne.Texte(r, "INSTN_NUM_ROLE")}", FormeLigne.Texte(r, "INSTN_NOM_COURANT")),
            "Comptes", Expertises.EtatSolde(solde), [])
        {
            Id = FormeLigne.Texte(r, "MSINS_ID_MSINS"),
            Valeurs = ["", numero, $"{FormeLigne.Texte(r, "INSTN_NUM_ROLE")} {FormeLigne.Texte(r, "INSTN_NOM_COURANT")}".Trim(),
                       CriteresConsultation.MontantFiche(prec), CriteresConsultation.MontantFiche(debit), CriteresConsultation.MontantFiche(credit), CriteresConsultation.MontantFiche(solde)],
        };
    }

    private static LigneLue LigneEcriture(SqlDataReader r)
    {
        var type = FormeLigne.Texte(r, "CPTME_TYPE_OPERATION");
        var montant = CriteresConsultation.Decimal(r, "CPTME_MONTANT_TTC") ?? 0m;
        var credit = Expertises.EstCredit(type);
        var date = FormeLigne.DateDe(r, "CPTME_DATE");
        var libelle = FormeLigne.Joindre(FormeLigne.Texte(r, "R_TYPEOPERAT_SIMPLIFIE_EDIT"), FormeLigne.Texte(r, "Payeur"), FormeLigne.Texte(r, "Beneficiaire"));
        return new LigneLue($"{FormeLigne.Date(date)} · {FormeLigne.Texte(r, "MSINS_NUM_MESURE")} · {type}", FormeLigne.Joindre(libelle, CriteresConsultation.Euros(montant)),
            "Écritures", credit ? "EnCours" : "AFaire", [])
        {
            Id = FormeLigne.Texte(r, "CPTME_ID_CPTME"),
            Valeurs = [FormeLigne.DateFiche(date), FormeLigne.Texte(r, "MSINS_NUM_MESURE"), libelle, "",
                       credit ? "" : CriteresConsultation.MontantFiche(montant), credit ? CriteresConsultation.MontantFiche(montant) : "", ""],
        };
    }
}

/// <summary>« Banques d'expertises » (PROC_GESTBANQEXP) : la table BANQUE_EXPERTISE (voir l'en-tête).</summary>
internal sealed class LecteurBanquesExpertises : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_GESTBANQEXP";

    internal const string SectionBanque = "Banque", SectionLc = "Lettres-chèques";
    internal const string ColCode = "Code", ColNom = "Nom", ColAdresse = "Adresse", ColComplement = "Complément", ColCp = "Code postal", ColVille = "Ville",
                          ColLc = "Lettres-chèques", ColCompteur = "N° de la prochaine lettre-chèque", ColModele = "Modèle de lettre-chèque", ColDefaut = "Par défaut";

    /// <summary>Les modèles de frmExpertBanque.frm (cmdValider_Click :70-95 à la création, :105-130 à la modification) : le libellé et le fichier.</summary>
    internal static readonly IReadOnlyList<(string Libelle, string Fichier)> Modeles =
    [
        ("Standard", "Expresso_LC_Standard"), ("CDC", "Expresso_LC_CDC"), ("La Poste", "Expresso_LC_LaPoste"), ("Banque Populaire", "Expresso_LC_BP"),
        ("Crédit Mutuel", "Expresso_LC_CredMut"), ("Crédit Agricole", "Expresso_LC_CA"), ("HSBC", "Expresso_LC_HSBC"), ("Banque Rhône-Alpes", "Expresso_LC_BRA"),
        ("CIC", "Expresso_LC_CIC"), ("SMC", "Expresso_LC_SMC"), ("BNP", "Expresso_LC_BNP"),
    ];

    /// <summary>Le libellé d'un fichier de modèle ; un modèle inconnu se lit « Standard » (Form_Activate :236-237).</summary>
    internal static string ModeleLibelle(string fichier) =>
        fichier.Length == 0 ? "" : Modeles.FirstOrDefault(m => m.Fichier.Equals(fichier, StringComparison.OrdinalIgnoreCase)).Libelle ?? "Standard";

    public IReadOnlyCollection<string> Criteres { get; } = [ColCode, ColNom];

    private const string Colonnes = """
        b.Id AS BNQEX_ID_BNQEX, b.Code AS BNQEX_CODE, b.Nom AS BNQEX_NOM, b.LigneAdresse AS BNQEX_LIGNE_ADRESSE, b.SuiteAdresse AS BNQEX_SUITE_ADRESSE, b.CodePostal AS BNQEX_CODE_POSTAL, b.Localite AS BNQEX_LOCALITE_POSTALE,
        b.EstPourLettreCheque AS BNQEX_POUR_LC, b.CompteurLettreCheque AS BNQEX_LC_COMPTEUR, b.ModeleLettreCheque AS BNQEX_LC_MODELE, b.EstParDefaut AS BNQEX_DEFAUT,
        (SELECT COUNT(*) FROM pcol.OperationMesure AS c WHERE c.IdBanque = b.Id) AS Ecritures
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(b.Code LIKE @texte OR b.Nom LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(ColCode) is { } c) f.Ajouter("b.Code LIKE @code", ("@code", FormeLigne.Contient(c)));
        if (recherche.Critere(ColNom) is { } n) f.Ajouter("b.Nom LIKE @nom", ("@nom", FormeLigne.Contient(n)));
        return Lire(baseGreffe, f, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe,
            $"SELECT TOP (@plafond) {Colonnes}, COUNT(*) OVER () AS Total FROM fac.Banque AS b WHERE b.{Expertises.DesExpertises} {f.EnSuite} ORDER BY b.Code, b.Id",
            Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));

    private static string[] Valeurs(SqlDataReader r) =>
    [
        FormeLigne.Texte(r, "BNQEX_CODE"), FormeLigne.Texte(r, "BNQEX_NOM"), FormeLigne.Texte(r, "BNQEX_LIGNE_ADRESSE"), FormeLigne.Texte(r, "BNQEX_SUITE_ADRESSE"),
        FormeLigne.Texte(r, "BNQEX_CODE_POSTAL"), FormeLigne.Texte(r, "BNQEX_LOCALITE_POSTALE"), FormeLigne.Case(CriteresConsultation.Vrai(r, "BNQEX_POUR_LC")),
        FormeLigne.Texte(r, "BNQEX_LC_COMPTEUR"), ModeleLibelle(FormeLigne.Texte(r, "BNQEX_LC_MODELE")), FormeLigne.Case(CriteresConsultation.Vrai(r, "BNQEX_DEFAUT")),
    ];

    private static LigneLue Ligne(SqlDataReader r)
    {
        var ecritures = Convert.ToInt32(r["Ecritures"], CultureInfo.InvariantCulture);
        var defaut = CriteresConsultation.Vrai(r, "BNQEX_DEFAUT");
        return new LigneLue(FormeLigne.Texte(r, "BNQEX_CODE"),
            FormeLigne.Joindre(FormeLigne.Texte(r, "BNQEX_NOM"), defaut ? "banque par défaut" : null,
                ecritures == 0 ? "sans écriture" : $"{ecritures} écriture{(ecritures > 1 ? "s" : "")}",
                CriteresConsultation.Vrai(r, "BNQEX_POUR_LC") ? $"lettres-chèques n° {FormeLigne.Texte(r, "BNQEX_LC_COMPTEUR")}" : null),
            "Banques d'expertises", defaut ? "Validee" : ecritures > 0 ? "EnCours" : "AFaire", [])
        { Id = FormeLigne.Texte(r, "BNQEX_ID_BNQEX"), Valeurs = Valeurs(r) };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        await using var r = await LectureV2.LireAsync(baseGreffe, $"SELECT {Colonnes} FROM fac.Banque AS b WHERE b.Id = @id AND b.{Expertises.DesExpertises}", ct, new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        var v = Valeurs(r);
        ChampFiche M(string libelle, string valeur) => new(libelle, valeur) { Modifiable = true };
        return new FicheEcran(Procedure, id, v[0],
        [
            new SectionFiche(SectionBanque, [M(ColCode, v[0]), M(ColNom, v[1]), M(ColAdresse, v[2]), M(ColComplement, v[3]), M(ColCp, v[4]), M(ColVille, v[5]), M(ColDefaut, v[9])]),
            new SectionFiche(SectionLc, [M(ColLc, v[6]), M(ColCompteur, v[7]), M(ColModele, v[8])]),
        ]);
    }
}

/// <summary>« Transfert compte à compte » (PROC_EXPERTTRANSFERT) : les transferts déjà faits sur l'expertise générale (voir l'en-tête).</summary>
internal sealed class LecteurTransfertsExpertises : IRechercheEcran
{
    public string Procedure => "PROC_EXPERTTRANSFERT";

    internal const string CritereBanque = "Banque";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereBanque];

    // Le DEBIT, puis le CREDIT du même montant, de la même date, du même libellé et du même titre écrit juste après (cmdValider_Click :31-49).
    private const string Requete = """
        SELECT TOP (@plafond) d.Id AS CPTME_ID_CPTME, d.OpereeLe AS CPTME_DATE, d.MontantTtc AS CPTME_MONTANT_TTC, d.Libelle AS CPTME_LIBELLE, d.NumeroTitre AS CPTME_NUM_TITRE, bd.Code AS Depart, bc.Code AS Destination,
               COUNT(*) OVER () AS Total
        FROM pcol.OperationMesure AS d INNER JOIN pcol.Mesure AS m ON m.Id = d.IdMesure
        LEFT JOIN fac.Banque AS bd ON bd.Id = d.IdBanque
        OUTER APPLY (SELECT TOP (1) c.IdBanque FROM pcol.OperationMesure AS c
                     WHERE c.IdMesure = d.IdMesure AND c.TypeOperationMesure = 'CREDIT' AND c.Id > d.Id
                       AND c.MontantTtc = d.MontantTtc AND (c.OpereeLe = d.OpereeLe OR c.OpereeLe IS NULL AND d.OpereeLe IS NULL)
                     ORDER BY c.Id) AS cr
        LEFT JOIN fac.Banque AS bc ON bc.Id = cr.IdBanque
        WHERE m.NumeroMesure = 'EXPERTISE' AND d.TypeOperationMesure = 'DEBIT' /*filtres*/
        ORDER BY d.OpereeLe DESC, d.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (recherche.Critere(CritereBanque) is { } b) f.Ajouter("(bd.Code = @banque OR bc.Code = @banque)", ("@banque", b));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(d.Libelle LIKE @texte OR d.NumeroTitre LIKE @texte OR bd.Code LIKE @texte OR bc.Code LIKE @texte)",
                ("@texte", FormeLigne.Contient(recherche.Texte)));
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var libelle = FormeLigne.Texte(r, "CPTME_LIBELLE");
        var titre = FormeLigne.Texte(r, "CPTME_NUM_TITRE");
        return new LigneLue($"Transfert du {FormeLigne.Date(FormeLigne.DateDe(r, "CPTME_DATE"))} · {CriteresConsultation.Euros(CriteresConsultation.Decimal(r, "CPTME_MONTANT_TTC"))}",
            FormeLigne.Joindre($"de {FormeLigne.Texte(r, "Depart")} vers {FormeLigne.Texte(r, "Destination")}", libelle.Length > 0 ? $"« {libelle} »" : null,
                titre.Length > 0 ? $"titre {titre}" : null),
            "Transferts", "Validee", [0])
        { Id = FormeLigne.Texte(r, "CPTME_ID_CPTME") };
    }
}
