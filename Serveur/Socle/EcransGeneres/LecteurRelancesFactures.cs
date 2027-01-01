// fix-ok: cause mesurée à la compilation (compile-1.log) : CS0101, « CriteresRelance » existe déjà dans l espace de noms (LecteurRelancesComptesAnnuels.cs:414) ; renommé CriteresListeFactures (compile-2.log : exit 0). Le nom et la forme ne changent pas ce que le lecteur rend.
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LA RELANCE DES FACTURES IMPAYEES DE L'EXPRESSO (PROC_FIMP, plan-0b5d53ce, lot 21, 04/12/2026). Lecteur : LecteurRelancesFactures.
// Abaissement du niveau de relance par lot : EcrivainRelancesFactures.cs. Descripteur : Pont/EcransGeneres/ExpressoClients.cs.
// Le mode « Créances clients divers » (PROC_CREANCESCLI, menu CREANCESCLI) est la même liste : LecteurCreancesClientsDivers, plus bas.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso, frmRelFacImp.frm.
//   - les affaires retenues (#LA, :2538-2557) : une affaire qui a une facture de la période (FACTU_DATE_CREATION, jour inclus)
//     ou de la liste de numéros ; clients autres que « C » (CLIEN_TYPE <> 'C') ; l'utilisateur (FACTU_ID_UTLST) et le niveau
//     de relance (FACTU_NIVEAU_RELANCE), en recherche par numéro comme en recherche normale ;
//   - les types de relance (#C, :2575-2625) : « INPI » et « Autres » (chkINPI, chkRelStandard, cochés par défaut). « Autres » : l'affaire
//     n'a pas de montant INPI, ou son montant INPI est encaissé. « INPI » : son montant INPI reste dû. Les deux cochés : aucun filtre ;
//   - le reste dû du couple affaire / client : imputation des règlements (ventilations) et des avoirs sur ses factures, portage de
//     RIG v2 (RIG\DLL\Processus\PROC_FIMP\Metier\ImputationFacturesImpayees.cs, classe ImputationRelances ci-dessous) ;
//   - le seuil par défaut : EXPRESSO_RELANCE, sinon GRPAR_ROMPU, sinon 0 (OPE_CRITERES, GetSeuilParDefaut) ; le seuil et le plafond saisis
//     (« Montant minimum » et « maximum ») filtrent le reste dû du couple (#P, :2569), en recherche par numéro comme en recherche normale ;
//   - la saisie de numéros de moins de 9 caractères se complète (CmdCharger_Click, ModGeneral.bas m_AutoCreeNumFactu) : CompletionNumeroFacture.
//
// DEPUIS LE 01/01/2027 (lot 25 du plan-30d57fd7) : LA RECHERCHE DE RIG v2 2026.6.6 (PROC_FIMP\DataAccess\RequeteFacturesImpayees.cs), qui s'écarte du VB6 :
//   - une recherche par numéro n'a pas d'autre critère : période, niveau, client, montants, types et utilisateur sont ignorés, tout reste dû
//     d'un centime sort. Le mode Créances garde la date de fin pour les ventilations ;
//   - une facture n'a qu'une ligne : celle de sa demande retenue (DemandeRetenue), même si sa demande est rattachée à plusieurs affaires ;
//   - des frais de relance annulés par leur avoir sortent du calcul, tous les deux (#PF) ;
//   - les factures de frais ne s'affichent que sur demande (« Factures de frais »), mais comptent dans le reste dû.
//
// NON REPRIS (nommés, à arbitrer) :
//   - les éditions imprimées de frmRelFacImp (liste totale, liste INPI et PE, récapitulatifs, montants : chkListe*, chkMontants) : non portées.
//     Elles sont des états Crystal (m_RemplirCrystal, :1332-1849) qui lisent des tables temporaires globales (##RELFACTIMPAY, :1433-1434) ;
//     la V3 n'a pas de service qui rende ces modèles à partir d'une demande. « Visualiser » (mode Créances) refuse en le disant ;
//   - le type « PE » (chkPE) : son filtre est désactivé dans le VB6 (ligne :2631, commentée) : rien à porter ;
// Une date de début après la date de fin, ou un critère qui ne se lit pas, rend une liste vide (VB6 demande
// d'inverser les dates : la V3 ne pose pas la question).
// ============================================================

/// <summary>
/// Une facture d'un couple affaire / client (clients autres que « C »), avec la ventilation du couple. Rang : le rang de la ligne de cette
/// facture dans son affaire (toujours 1 : une facture n'a qu'une ligne). FraisDe : la facture dont celle-ci porte les frais de relance, ou vide.
/// Relancee : la date de sa dernière relance encore active.
/// </summary>
internal sealed record FactureDuCouple(int Affaire, int IdClient, string Numero, DateTime DateCreation, decimal Montant, int Niveau,
    string Abrege, string Nom, decimal VentileCouple, int Rang = 1, string FraisDe = "", DateTime? Relancee = null);

/// <summary>Une facture restant due, avec le montant relancé (ImputationRelances.CalculerRestantDu).</summary>
/// <param name="SuitSonOrigine">Des frais de relance dont la facture d'origine reste due : la lettre de l'origine les réclame, ils n'ont pas la leur.</param>
internal sealed record FactureImpayee(FactureDuCouple Facture, decimal RestantDu, bool SuitSonOrigine = false);

/// <summary>
/// Répartit les règlements et les avoirs d'un couple sur ses factures et dit lesquelles restent dues : portage de
/// ImputationFacturesImpayees.Imputer de RIG v2, sans les frais de relance ni INPI (voir l'en-tête). Une facture n'est lue qu'une fois.
/// </summary>
internal static class ImputationRelances
{
    /// <param name="factures">Les factures des couples, triées par affaire, client puis numéro : cet ordre décide quelle facture est soldée en premier.</param>
    /// <param name="seuil">Seuil du reste dû d'un couple, et du montant d'une facture pour qu'elle soit retenue.</param>
    /// <param name="plafond">Reste dû maximum d'un couple (au-delà, le couple n'est pas retenu).</param>
    /// <param name="dansLaPeriode">Vrai si la facture entre dans la période demandée (toujours vrai en recherche par numéro).</param>
    public static List<FactureImpayee> Imputer(IReadOnlyList<FactureDuCouple> factures, decimal seuil, decimal plafond,
        Func<FactureDuCouple, bool> dansLaPeriode)
    {
        var impayees = new List<FactureImpayee>();
        int debut = 0;
        while (debut < factures.Count)
        {
            int fin = debut + 1;
            while (fin < factures.Count && factures[fin].Affaire == factures[debut].Affaire && factures[fin].IdClient == factures[debut].IdClient)
                fin++;
            ImputerCouple(factures, debut, fin, seuil, plafond, dansLaPeriode, impayees);
            debut = fin;
        }
        return impayees;
    }

    private static void ImputerCouple(IReadOnlyList<FactureDuCouple> factures, int debut, int fin, decimal seuil, decimal plafond,
        Func<FactureDuCouple, bool> dansLaPeriode, List<FactureImpayee> impayees)
    {
        decimal totalFacture = 0m, totalAvoir = 0m;
        for (int k = debut; k < fin; k++)
        {
            totalFacture += factures[k].Montant;
            if (factures[k].Montant < 0m) totalAvoir += factures[k].Montant;
        }
        decimal ventileCouple = factures[debut].VentileCouple;
        // Le couple n'est retenu que si son reste dû est dans les bornes (ImputationFacturesImpayees.cs:103-109).
        decimal reste = Math.Round(totalFacture - ventileCouple, 2, MidpointRounding.AwayFromZero);
        if (reste < seuil || reste > plafond) return;
        // Un avoir compte comme un règlement de plus, sans être rattaché à une facture (:110-118).
        if (totalAvoir < 0m) ventileCouple -= totalAvoir;
        decimal solde = ventileCouple;
        decimal soldeApresDernierePrise = 0m;
        // L'origine, plus ancienne que ses frais, est passée avant eux (tri par numéro) ; absente du couple, ses frais la suivent.
        HashSet<string> vues = new(StringComparer.OrdinalIgnoreCase), dues = new(StringComparer.OrdinalIgnoreCase);
        for (int k = debut; k < fin; k++)
        {
            var facture = factures[k];
            // Seules les factures (montant > 0) sont imputées : les avoirs sont déjà dans le ventilé (RIG v2 : FACTU_MONTANT_TTC > 0).
            if (facture.Montant <= 0m) continue;
            vues.Add(facture.Numero);
            solde -= facture.Montant;
            // Soldée : le règlement la couvre (:124-132). Le solde d'après-dernière-prise n'est pas mis à jour (comme RIG v2).
            if (solde > -seuil || solde >= 0m) continue;
            dues.Add(facture.Numero);
            if (facture.Montant >= seuil && dansLaPeriode(facture))
                impayees.Add(new FactureImpayee(facture, CalculerRestantDu(facture.Montant, ventileCouple, solde, soldeApresDernierePrise),
                    facture.FraisDe.Length > 0 && (!vues.Contains(facture.FraisDe) || dues.Contains(facture.FraisDe))));
            soldeApresDernierePrise = solde;
        }
    }

    /// <summary>
    /// Le montant relancé : la première facture non soldée du couple ne porte que le manque constaté, les suivantes leur montant
    /// entier. Si le ventilé est négatif, le plus grand des deux montants (ImputationFacturesImpayees.cs:183-194).
    /// </summary>
    internal static decimal CalculerRestantDu(decimal montant, decimal ventileCouple, decimal solde, decimal soldeApresDernierePrise)
    {
        if (soldeApresDernierePrise != 0m) return montant;
        decimal manque = -solde;
        if (ventileCouple < 0m) return manque > montant ? manque : montant;
        return manque > montant ? montant : manque;
    }
}

/// <summary>
/// La complétion d'un numéro de facture saisi court (frmRelFacImp, CmdCharger_Click : une saisie de moins de 9 caractères passe par
/// m_AutoCreeNumFactu, ModGeneral.bas). « 650 » devient « 26-000650 » ; « 26-650 » devient « 26-000650 » ; « 2026FA123 » devient
/// « 2026FA0000123 » ; une référence avec « / » (format DOCAPOST) reste telle quelle. Les jetons se séparent par « ; ».
/// </summary>
public static class CompletionNumeroFacture
{
    /// <summary>La saisie complétée : une saisie de 9 caractères ou plus rend ce qui est tapé, sans rien changer.</summary>
    public static string Completer(string saisie, int annee)
    {
        if (saisie.Length >= 9) return saisie;
        var jetons = saisie.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant().Split(';');
        return string.Join(';', jetons.Select(j => CompleterJeton(j, annee)));
    }

    internal static string CompleterJeton(string jeton, int annee)
    {
        if (jeton.Contains('/')) return jeton;
        // Format REPLAY (AAAA[FA|AV]CCCCCCC) : l'année à 4 chiffres avant FA ou AV, puis un compteur sur 7 chiffres.
        if (jeton.Contains("AV", StringComparison.Ordinal) || jeton.Contains("FA", StringComparison.Ordinal))
        {
            var complet = jeton.IndexOf("AV", StringComparison.Ordinal) == 2 || jeton.IndexOf("FA", StringComparison.Ordinal) == 2 ? "20" + jeton : jeton;
            var apres = complet.Length > 6 ? complet[6..] : "";
            return complet[..Math.Min(6, complet.Length)] + apres.PadLeft(7, '0');
        }
        if (jeton.Length >= 9) return jeton;
        var tiret = jeton.IndexOf('-');
        if (tiret >= 0) return FormaterAvantTiret(jeton[..tiret], annee) + "-" + FormaterApresTiret(jeton[(tiret + 1)..]);
        return (annee % 100).ToString("D2", CultureInfo.InvariantCulture) + "-" + FormaterApresTiret(jeton);
    }

    /// <summary>m_FormaterNumFactAvantTiret : un avant-tiret de 2 chiffres (l'année) ; un seul chiffre : la dizaine de l'année si le chiffre
    /// ne dépasse pas le chiffre des unités de l'année, sinon 0.</summary>
    private static string FormaterAvantTiret(string avant, int annee)
    {
        if (avant.Length == 2) return avant;
        if (avant.Length == 1)
        {
            var dizaine = (annee % 100 / 10).ToString(CultureInfo.InvariantCulture);
            var unite = (annee % 10).ToString(CultureInfo.InvariantCulture);
            return (string.CompareOrdinal(avant, unite) <= 0 ? dizaine : "0") + avant;
        }
        return (annee % 100).ToString("D2", CultureInfo.InvariantCulture) + avant;
    }

    /// <summary>m_FormaterNumFactApresTiret : le compteur sur 6 chiffres, complété de zéros à gauche.</summary>
    private static string FormaterApresTiret(string apres) => apres.PadLeft(6, '0');
}

/// <summary>Les critères de la liste, lus comme OPE_CRITERES. Une valeur qui ne se lit pas rend null : liste vide.</summary>
internal sealed record CriteresListeFactures(string? Numeros, int? Niveau, decimal? Minimum, decimal? Maximum, DateTime Debut, DateTime Fin,
    string? Client, string? Texte, bool Inpi = true, bool Autres = true, string? Utilisateur = null, bool AvecFrais = false)
{
    public bool ParNumero => Numeros is not null;

    /// <summary>Un reste dû d'un centime suffit à une recherche par numéro (SEUIL_RECHERCHE_PAR_NUMERO).</summary>
    internal const decimal SeuilParNumero = 0.01m;

    public static CriteresListeFactures? Lire(RechercheEcran recherche, DateTime aujourdhui)
    {
        // « Factures de frais » (_ultCheckBoxFrais, décochée par défaut) ; elle vaut aussi pour une recherche par numéro.
        if (!LireCoche(recherche.Critere(LecteurRelancesFactures.CritereFrais) ?? "non", out var frais)) return null;
        var texte = Nettoye(recherche.Texte);
        // Un numéro saisi est le seul critère (RequeteFacturesImpayees.Construire, parNumero). La date de fin ne sert qu'au mode Créances.
        if (LireNumeros(NumerosComplets(recherche, aujourdhui.Year)) is { } numeros)
        {
            LireDate(recherche.Critere(LecteurRelancesFactures.CritereFin), aujourdhui.Date, out var finDeNumero);
            LireMontant(recherche.Critere(LecteurRelancesFactures.CritereMinimum), out var rompu);   // il reste dans le titre de l'état des créances
            return new CriteresListeFactures(numeros, null, rompu, null, DateTime.MinValue, finDeNumero, null, texte, AvecFrais: frais);
        }

        // Les types de relance (VB6 chkINPI et chkRelStandard, cochés par défaut) : vide ou « oui » = coché ; « non » = décoché.
        if (!LireCoche(recherche.Critere(LecteurRelancesFactures.CritereInpi), out var inpi)
            || !LireCoche(recherche.Critere(LecteurRelancesFactures.CritereAutres), out var autres)) return null;
        // Aucun type coché : la recherche est refusée (« Aucun type de relance n'est coché. »).
        if (!inpi && !autres) return null;
        var utilisateur = recherche.Critere(LecteurRelancesFactures.CritereUtilisateur);

        // « Tous » (la valeur par défaut, VB6 « * Tous * ») ne filtre pas ; « 0 » à « 3 » filtrent (« 3 - mise en demeure » aussi).
        int? niveau = null;
        var niveauTexte = Nettoye(recherche.Critere(LecteurRelancesFactures.CritereNiveau));
        if (niveauTexte is not null && !niveauTexte.Equals("Tous", StringComparison.OrdinalIgnoreCase))
        {
            if (niveauTexte[0] < '0' || niveauTexte[0] > '3') return null;
            niveau = niveauTexte[0] - '0';
        }
        if (!LireMontant(recherche.Critere(LecteurRelancesFactures.CritereMinimum), out var minimum)) return null;
        if (!LireMontant(recherche.Critere(LecteurRelancesFactures.CritereMaximum), out var maximum)) return null;

        // Période : par défaut, du 1er du mois à aujourd'hui (VB6 dtpDateDebut / dtpDateFin).
        if (!LireDate(recherche.Critere(LecteurRelancesFactures.CritereDebut), new DateTime(aujourdhui.Year, aujourdhui.Month, 1), out var debut)
            || !LireDate(recherche.Critere(LecteurRelancesFactures.CritereFin), aujourdhui.Date, out var fin)
            || debut > fin)
            return null;
        return new CriteresListeFactures(null, niveau, minimum, maximum, debut, fin, Nettoye(recherche.Critere(LecteurRelancesFactures.CritereClient)), texte,
            inpi, autres, utilisateur, frais);
    }

    /// <summary>Les numéros saisis, chacun complété (CriteresFacturesImpayees.AffecterNumerosFacture) ; null si le critère est vide.</summary>
    private static string? NumerosComplets(RechercheEcran recherche, int annee)
    {
        if (!recherche.Criteres.TryGetValue(LecteurRelancesFactures.CritereNumeros, out var brut) || string.IsNullOrWhiteSpace(brut)) return null;
        return string.Join(',', brut.Replace(" ", "").ToUpperInvariant().Split([';', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(n => CompletionNumeroFacture.CompleterJeton(n, annee)).Distinct());
    }

    /// <summary>« F21R0001, F21R0002 » ou « F21R0001;F21R0002 » : les numéros saisis, séparés par des virgules ; null s'il n'y en a aucun.</summary>
    private static string? LireNumeros(string? texte)
    {
        var morceaux = (texte ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return morceaux.Length == 0 ? null : string.Join(',', morceaux);
    }

    /// <summary>Une case de type de relance : vide ou « oui » = cochée ; « non » = décochée ; un autre texte ne se lit pas (faux).</summary>
    private static bool LireCoche(string? texte, out bool coche)
    {
        coche = true;
        if (texte is null || texte.Equals("oui", StringComparison.OrdinalIgnoreCase)) return true;
        if (texte.Equals("non", StringComparison.OrdinalIgnoreCase))
        {
            coche = false;
            return true;
        }
        return false;
    }

    /// <summary>Un montant de critère : vide = absent (vrai, sans valeur) ; un texte qui ne se lit pas = faux.</summary>
    private static bool LireMontant(string? texte, out decimal? montant)
    {
        montant = null;
        if (string.IsNullOrWhiteSpace(texte)) return true;
        montant = CriteresConsultation.Montant(texte);
        return montant is not null;
    }

    /// <summary>Une date de critère : vide = la date par défaut ; un texte qui ne se lit pas = faux.</summary>
    private static bool LireDate(string? texte, DateTime defaut, out DateTime date)
    {
        date = defaut;
        if (string.IsNullOrWhiteSpace(texte)) return true;
        var lue = CriteresConsultation.Date(texte);
        if (lue is null) return false;
        date = lue.Value;
        return true;
    }

    private static string? Nettoye(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();
}

/// <summary>La liste des factures impayées (PROC_FIMP) : lecture comme « Charger » de frmRelFacImp, avec l'imputation du reste dû.</summary>
internal sealed class LecteurRelancesFactures : IRechercheEcran
{
    public string Procedure => "PROC_FIMP";

    /// <summary>Le groupe unique de la liste (le descripteur n'en nomme qu'un).</summary>
    internal const string Groupe = "Factures impayées";

    // Les critères, au mot près du descripteur (Pont/EcransGeneres/ExpressoClients.cs).
    internal const string CritereNiveau = "Niveau de relance", CritereClient = "Client", CritereNumeros = "Numéros de facture",
                          CritereMinimum = "Montant minimum", CritereMaximum = "Montant maximum",
                          CritereDebut = "Date de début", CritereFin = "Date de fin",
                          CritereInpi = "INPI", CritereAutres = "Autres", CritereUtilisateur = "Utilisateur",
                          CritereFrais = "Factures de frais";

    /// <summary>Les critères de la liste, communs aux deux écrans (PROC_FIMP et PROC_CREANCESCLI).</summary>
    internal static readonly string[] CriteresCommuns =
        [CritereNiveau, CritereClient, CritereNumeros, CritereMinimum, CritereMaximum, CritereDebut, CritereFin, CritereInpi, CritereAutres, CritereUtilisateur, CritereFrais];

    public IReadOnlyCollection<string> Criteres { get; } = CriteresCommuns;

    /// <summary>Reste dû maximum quand le critère est vide (RIG v2 PLAFOND_PAR_DEFAUT, repris du VB6).</summary>
    private const decimal PlafondParDefaut = 999999999m;

    /// <summary>
    /// Les factures des clients autres que « C », une ligne par affaire de leur demande (#FD : une demande compte pour toutes ses affaires,
    /// comme en VB6), et l'agent qui les a faites.
    /// </summary>
    private const string FacturesSql = """
        SELECT f.NumeroFacture AS Numero, f.DateFacture AS DateCreation, f.MontantTtc AS Montant,
               f.IdClient AS IdClient, ISNULL(f.NiveauRelance, 0) AS Niveau, f.IdCompte AS IdUtilisateur,
               c.Abrege, c.Nom, d.IdAffaire AS Affaire
        FROM fac.Facture AS f
        JOIN fac.ClientNomme AS c ON c.Id = f.IdClient AND c.Type <> 'C'
        JOIN rcs.Demande AS d ON d.NumeroDemande = f.NumeroDemande AND d.IdAffaire IS NOT NULL
        """;

    /// <summary>La demande retenue d'une facture (RequeteFacturesImpayees.DemandeRetenue) : le numéro d'une demande n'est pas unique. Celle qui a une
    /// arrivée d'abord, puis la plus petite affaire, puis la plus ancienne.</summary>
    internal static string DemandeRetenue(string numeroDemande) => $"""
        (SELECT TOP (1) x.Id, x.IdAffaire, x.IdArrivee FROM rcs.Demande AS x WHERE x.NumeroDemande = {numeroDemande}
         ORDER BY CASE WHEN x.IdArrivee IS NULL THEN 1 ELSE 0 END, x.IdAffaire, x.Id)
        """;

    /// <summary>Les lignes lues : toutes les factures des couples dont l'affaire est dans la portée, avec la ventilation du couple.
    /// En mode Créances, une ventilation ne compte qu'à la date de fin (@finSuivant : le jour suivant, exclu).
    /// #FD : les factures des affaires, chacune dans la seule affaire de sa demande retenue ; FraisDe (#FR) : l'origine d'une facture de frais (le lien
    /// de l'historique, sinon le commentaire de son article) ; AnnuleHisto, AnnuleArticle (#PF) : la facture de frais qu'un avoir annule, la paire
    /// étant retirée par <see cref="SansFraisAnnules"/>. Un seul SELECT : LectureV2 n'en laisse pas passer d'autre.</summary>
    // fix-ok: cause mesurée (banc du 01/01/2027, « seule une requete SELECT seule est permise ») : la recherche de RIG v2 passe par des tables temporaires, LectureV2 non.
    internal static string RequeteSql(string portee, bool creances) => $"""
        SELECT fd.IdAffaire AS Affaire, fd.IdClient, fd.NumeroFacture AS Numero, f.DateFacture AS DateCreation, fd.MontantTtc AS Montant, ISNULL(f.NiveauRelance, 0) AS Niveau,
               c.Abrege, c.Nom, ISNULL(V.Montant, 0) AS Ventile,
               CASE WHEN fd.MontantTtc > 0 THEN COALESCE(HF.Origine, TF.Origine) END AS FraisDe,
               CASE WHEN fd.MontantTtc < 0 THEN HA.Frais END AS AnnuleHisto,
               CASE WHEN fd.MontantTtc < 0 THEN (SELECT MIN(SUBSTRING(l.Commentaire, LEN(N'Avoir de la facture N°') + 2, 100)) FROM fac.LigneFacture AS l
                                                 WHERE l.NumeroFacture = fd.NumeroFacture AND l.Commentaire LIKE N'Avoir de la facture N° %') END AS AnnuleArticle,
               HR.RelanceeLe AS Relancee
        FROM (SELECT DISTINCT f.NumeroFacture, d.IdAffaire, f.IdClient, f.MontantTtc, f.NumeroDemande
              FROM rcs.Demande AS d JOIN fac.Facture AS f ON f.NumeroDemande = d.NumeroDemande JOIN fac.ClientNomme AS c ON c.Id = f.IdClient AND c.Type <> 'C'
              WHERE d.IdAffaire IN {portee}) AS fd
        CROSS APPLY {DemandeRetenue("fd.NumeroDemande")} AS dr
        JOIN fac.Facture AS f ON f.NumeroFacture = fd.NumeroFacture JOIN fac.ClientNomme AS c ON c.Id = fd.IdClient
        LEFT JOIN (SELECT h.NumeroFactureFrais AS Frais, h.NumeroFacture AS Origine, ROW_NUMBER() OVER (PARTITION BY h.NumeroFactureFrais ORDER BY h.Id DESC) AS Rang
                   FROM fac.RelanceFacture AS h WHERE h.NumeroFactureFrais IS NOT NULL) AS HF ON HF.Frais = fd.NumeroFacture AND HF.Rang = 1
        LEFT JOIN (SELECT l.NumeroFacture, MIN(LTRIM(RTRIM(SUBSTRING(l.Commentaire, CHARINDEX(' - facture ', l.Commentaire) + 11, 100)))) AS Origine
                   FROM fac.LigneFacture AS l
                   WHERE l.CodeArticle IN (SELECT a.CodeArticle FROM fac.Article AS a WHERE a.CodeArticle LIKE '[0-9][0-9]-TFREL[0-9]')
                     AND l.Commentaire LIKE 'Frais de relance% - facture %' GROUP BY l.NumeroFacture) AS TF ON TF.NumeroFacture = fd.NumeroFacture
        LEFT JOIN (SELECT h.NumeroAvoir AS Avoir, MAX(h.NumeroFactureFrais) AS Frais FROM fac.RelanceFacture AS h
                   WHERE h.NumeroAvoir IS NOT NULL GROUP BY h.NumeroAvoir) AS HA ON HA.Avoir = fd.NumeroFacture
        LEFT JOIN (SELECT h.NumeroFacture, h.RelanceeLe, ROW_NUMBER() OVER (PARTITION BY h.NumeroFacture ORDER BY h.Id DESC) AS Rang
                   FROM fac.RelanceFacture AS h WHERE h.Etat = 'A') AS HR ON HR.NumeroFacture = fd.NumeroFacture AND HR.Rang = 1
        LEFT JOIN (SELECT v.IdAffaire AS Affaire, v.IdClient AS IdClient,
                          SUM({(creances ? "CASE WHEN v.DateVentilation < @finSuivant THEN ISNULL(v.Montant, 0) ELSE 0 END" : "v.Montant")}) AS Montant
                   FROM fac.Ventilation AS v WHERE v.IdAffaire IN {portee} GROUP BY v.IdAffaire, v.IdClient) AS V
            ON V.Affaire = fd.IdAffaire AND V.IdClient = fd.IdClient
        WHERE dr.IdAffaire = fd.IdAffaire
        ORDER BY fd.IdAffaire, fd.IdClient, fd.NumeroFacture
        """;

    /// <summary>#PF : une facture de frais et l'avoir de même montant qui l'annule, dans le même couple, sortent ensemble de la liste. En mode Créances,
    /// un avoir fait après la date de fin n'annule pas encore des frais plus anciens : il sort seul.</summary>
    private static List<FactureDuCouple> SansFraisAnnules(List<(FactureDuCouple Facture, string[] Annule)> lues, DateTime? finSuivant)
    {
        var frais = lues.Where(l => l.Facture.FraisDe.Length > 0).ToLookup(l => l.Facture.Numero, l => l.Facture, StringComparer.OrdinalIgnoreCase);
        var retirees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (avoir, annule) in lues)
            foreach (var f in annule.SelectMany(n => frais[n]))
            {
                if (f.Affaire != avoir.Affaire || f.IdClient != avoir.IdClient || f.Montant != -avoir.Montant) continue;
                retirees.Add(avoir.Numero);
                if (finSuivant is not { } fin || avoir.DateCreation < fin || f.DateCreation >= fin) retirees.Add(f.Numero);
            }
        return [.. lues.Select(l => l.Facture).Where(f => !retirees.Contains(f.Numero))];
    }

    /// <summary>frmRelFacImp : rien n'est chargé à l'ouverture, la recherche lance la liste (« Charger »).</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherSelonModeAsync(baseGreffe, recherche, aujourdhui, plafond, creances: false, ct);

    /// <summary>La liste des factures impayées, en mode normal ou « Créances » (frmRelFacImp, Mode = "Creances").</summary>
    internal static async Task<LignesLues> ChercherSelonModeAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui,
        int plafond, bool creances, CancellationToken ct)
    {
        var criteres = CriteresListeFactures.Lire(recherche, aujourdhui);
        if (criteres is null) return new LignesLues([], 0);
        var (impayees, _) = await ImpayeesAsync((sql, jeton, p) => LectureV2.LireAsync(baseGreffe, sql, jeton, p), criteres, creances, ct);
        return new LignesLues(impayees.Take(plafond).Select(Ligne).ToList(), impayees.Count);
    }

    /// <summary>Une lecture de la base du greffe : celle de la recherche, ou celle d'un geste, dans sa transaction (GesteEnCours.LireAsync).</summary>
    internal delegate Task<SqlDataReader> Lecture(string sql, CancellationToken ct, params SqlParameter[] parametres);

    /// <summary>Les factures impayées des critères, et le seuil (« Rompu », txtRompu) qui les a retenues. Lues aussi par « Visualiser » de l'état des
    /// créances (EcrivainCreancesClientsDivers) : la liste imprimée est celle de l'écran.</summary>
    internal static async Task<(List<FactureImpayee> Impayees, decimal Seuil)> ImpayeesAsync(Lecture baseGreffe, CriteresListeFactures criteres, bool creances,
        CancellationToken ct)
    {

        // L'utilisateur (VB6 cboUtilisateur, « * Tous * » par défaut) : son identifiant RIG v2 (soc.Compte.IdV2), lu par son login (CompteWindows).
        int? idUtilisateur = null;
        if (criteres.Utilisateur is not null)
        {
            idUtilisateur = await IdUtilisateurAsync(baseGreffe, criteres.Utilisateur, ct);
            if (idUtilisateur is null) return ([], criteres.Minimum ?? 0m);   // un login sans agent : aucune facture ne lui appartient
        }

        // Le seuil et le plafond ne filtrent pas une recherche par numéro : tout reste dû d'un centime est retenu.
        var seuil = criteres.Minimum ?? await SeuilParDefautAsync(baseGreffe, ct);
        var plafondReste = criteres.Maximum ?? PlafondParDefaut;

        var factures = await LireFacturesAsync(baseGreffe, criteres, idUtilisateur, creances, ct);
        if (criteres.Client is not null)
            factures = factures.Where(f => string.Equals(f.Abrege, criteres.Client, StringComparison.OrdinalIgnoreCase)).ToList();

        var impayees = ImputationRelances.Imputer(factures, criteres.ParNumero ? CriteresListeFactures.SeuilParNumero : seuil, plafondReste,
            f => (criteres.AvecFrais || f.FraisDe.Length == 0)
                && (criteres.ParNumero || f.DateCreation.Date >= criteres.Debut.Date && f.DateCreation.Date <= criteres.Fin.Date));
        if (criteres.Texte is not null)
            impayees = impayees.Where(i => i.Facture.Numero.Contains(criteres.Texte, StringComparison.OrdinalIgnoreCase)
                                        || i.Facture.Abrege.Contains(criteres.Texte, StringComparison.OrdinalIgnoreCase)).ToList();

        return (impayees, seuil);
    }

    /// <summary>Le compte (soc.Compte) de l'agent dont le login est saisi ; null si aucun agent ne porte ce login.</summary>
    private static async Task<int?> IdUtilisateurAsync(Lecture baseGreffe, string login, CancellationToken ct)
    {
        await using var r = await baseGreffe(
            "SELECT TOP (1) Id FROM soc.Compte WHERE CompteWindows = @login ORDER BY Id", ct, new SqlParameter("@login", login));
        if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return null;
        return Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
    }

    /// <summary>Une ligne : le numéro de facture, puis le client, la date, le montant, le restant dû et le niveau.</summary>
    private static LigneLue Ligne(FactureImpayee impayee)
    {
        var f = impayee.Facture;
        var etat = f.Niveau == 0 ? "AFaire" : f.Niveau >= 3 ? "Validee" : "EnCours";
        var precisions = FormeLigne.Joindre($"client {f.Abrege}", f.Nom, $"du {FormeLigne.Date(f.DateCreation)}",
            $"montant {CriteresConsultation.Euros(f.Montant)}", $"restant dû {CriteresConsultation.Euros(impayee.RestantDu)}",
            $"niveau {f.Niveau}", f.Relancee is { } le ? $"relancée le {FormeLigne.Date(le)}" : "",
            f.FraisDe.Length > 0 ? $"frais de relance de la facture {f.FraisDe}" : "");
        // L'identifiant d'une ligne : « numéro|affaire|rang ». EcrivainRelancesFactures y lit le numéro.
        return new LigneLue(f.Numero, precisions, Groupe, etat, []) { Id = CleLigne(f) };
    }

    /// <summary>L'identifiant d'une ligne de la liste (voir <see cref="Ligne"/>).</summary>
    internal static string CleLigne(FactureDuCouple f) => $"{f.Numero}|{f.Affaire}|{f.Rang}";

    /// <summary>
    /// Le seuil par défaut du reste dû : EXPRESSO_RELANCE (PARAMETRAGE de RIG v2, repris dans soc.Reglage : RecupTableParametrage, ModGeneral.bas),
    /// sinon GRPAR_ROMPU (soc.ParametreGreffe, g_MontantRompu), sinon 0. Lu à part : EXPRESSO_RELANCE n'est pas une colonne du greffe.
    /// </summary>
    private static async Task<decimal> SeuilParDefautAsync(Lecture baseGreffe, CancellationToken ct)
    {
        var expresso = await MontantReglageAsync(baseGreffe, SeuilExpressoSql, ct);
        var rompu = await MontantReglageAsync(baseGreffe, SeuilRompuSql, ct);
        return expresso ?? rompu ?? 0m;
    }

    /// <summary>Les deux réglages du seuil par défaut, lus aussi dans la transaction des lettres de relance (EcrivainRelancesFactures).</summary>
    internal const string SeuilExpressoSql = "SELECT TOP (1) CONVERT(nvarchar(100), Valeur) FROM soc.Reglage WHERE Code = 'EXPRESSO_RELANCE'",
                          SeuilRompuSql = "SELECT TOP (1) CONVERT(nvarchar(100), Valeur) FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_ROMPU'";

    /// <summary>Le montant d'un paramètre lu en texte (« 15,00 » ou « 15.00 ») ; null s'il est absent ou ne se lit pas.</summary>
    private static async Task<decimal?> MontantReglageAsync(Lecture baseGreffe, string requete, CancellationToken ct)
    {
        await using var r = await baseGreffe(requete, ct);
        return await MontantLuAsync(r, ct);
    }

    /// <summary>La première valeur lue, en montant (« 15,00 » ou « 15.00 ») ; null si rien n'est lu ou si elle ne se lit pas.</summary>
    internal static async Task<decimal?> MontantLuAsync(SqlDataReader r, CancellationToken ct)
    {
        if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return null;
        var valeur = r.GetString(0).Trim().Replace(',', '.');
        return decimal.TryParse(valeur, NumberStyles.Number, CultureInfo.InvariantCulture, out var montant) ? montant : null;
    }

    /// <summary>
    /// Les factures des couples de la portée, triées par affaire, client puis numéro. La portée : les affaires qui ont une facture au critère
    /// (la période et le niveau, ou la liste de numéros), de l'utilisateur voulu, et dont le type de relance est coché (VB6 #LA et #C).
    /// </summary>
    private static async Task<List<FactureDuCouple>> LireFacturesAsync(Lecture baseGreffe, CriteresListeFactures criteres, int? idUtilisateur,
        bool creances, CancellationToken ct)
    {
        var condition = criteres.ParNumero
            ? "p.Numero IN (SELECT value FROM STRING_SPLIT(@numeros, ','))"
            : "p.DateCreation >= @debut AND p.DateCreation < @finSuivant";
        // Le niveau vaut en recherche par numéro comme en recherche normale (#LA : FACTU_NIVEAU_RELANCE = cboNivRelance).
        if (criteres.Niveau is not null) condition += " AND p.Niveau = @niveau";
        var utilisateur = idUtilisateur is not null ? " AND p.IdUtilisateur = @utilisateur" : "";
        var portee = $"(SELECT DISTINCT p.Affaire FROM ({FacturesSql}) AS p {JointuresTypes(criteres, creances)} "
                   + $"WHERE {condition}{FiltreTypes(criteres, creances)}{utilisateur})";

        // Les paramètres : la fin (jour suivant, exclu) sert aussi à la date des ventilations en mode Créances, en recherche par numéro comme
        // en recherche normale (VB6 : VENTI_DATE_VENTILATION <= dtpDateFin, :2642, sans condition sur le numéro).
        var parametres = new List<SqlParameter> { new("@finSuivant", criteres.Fin.Date.AddDays(1)) };
        if (criteres.ParNumero) parametres.Add(new SqlParameter("@numeros", criteres.Numeros));
        else parametres.Add(new SqlParameter("@debut", criteres.Debut));
        if (criteres.Niveau is { } niveau) parametres.Add(new SqlParameter("@niveau", niveau));
        if (idUtilisateur is { } utilisateurId) parametres.Add(new SqlParameter("@utilisateur", utilisateurId));

        await using var r = await baseGreffe(RequeteSql(portee, creances), ct, parametres.ToArray());
        return await CouplesAsync(r, creances ? criteres.Fin.Date.AddDays(1) : null, ct);
    }

    /// <summary>Les factures des couples lues par <see cref="RequeteSql"/> (aussi dans la transaction des lettres de relance, EcrivainRelancesFactures).</summary>
    internal static async Task<List<FactureDuCouple>> CouplesAsync(SqlDataReader r, DateTime? finSuivant, CancellationToken ct)
    {
        var lues = new List<(FactureDuCouple, string[])>();
        // Le rang d'une ligne : la facture rattachée deux fois à une même affaire (deux lignes de demande) garde une ligne par rattachement.
        // RequeteSql trie par affaire puis numéro : les lignes d'une même (affaire, facture) se suivent.
        var rangs = new Dictionary<(int Affaire, string Numero), int>();
        while (await r.ReadAsync(ct))
        {
            var affaire = Convert.ToInt32(r["Affaire"], CultureInfo.InvariantCulture);
            var numero = FormeLigne.Texte(r, "Numero");
            var cle = (affaire, numero);
            rangs[cle] = rangs.GetValueOrDefault(cle) + 1;
            lues.Add((new FactureDuCouple(
                affaire, Convert.ToInt32(r["IdClient"], CultureInfo.InvariantCulture),
                numero, (DateTime)r["DateCreation"], Convert.ToDecimal(r["Montant"], CultureInfo.InvariantCulture),
                Convert.ToInt32(r["Niveau"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "Nom"),
                Convert.ToDecimal(r["Ventile"], CultureInfo.InvariantCulture), rangs[cle],
                FormeLigne.Texte(r, "FraisDe").Trim(), r["Relancee"] as DateTime?),
                [FormeLigne.Texte(r, "AnnuleHisto").Trim(), FormeLigne.Texte(r, "AnnuleArticle").Trim()]));
        }
        return SansFraisAnnules(lues, finSuivant);
    }

    /// <summary>Les jointures des types de relance (VB6 #C) : le montant INPI de l'affaire, ses encaissements INPI (VI ; VT non daté en mode
    /// Créances) et le total facturé de l'affaire quand elle a un montant INPI (TF). Rien quand les deux types sont cochés.</summary>
    private static string JointuresTypes(CriteresListeFactures c, bool creances)
    {
        if (c.Inpi && c.Autres) return "";
        var jointures = $"""
            LEFT JOIN rcs.Affaire AS AF ON AF.Id = p.Affaire
            LEFT JOIN (SELECT v.IdAffaire AS Affaire, SUM(ISNULL(v.Montant, 0)) AS MT
                       FROM fac.Ventilation AS v INNER JOIN fac.Encaissement AS e ON e.Id = v.IdEncaissement
                       WHERE e.SourceExterne = 'INPI'{(creances ? " AND v.DateVentilation < @finSuivant" : "")}
                       GROUP BY v.IdAffaire) AS VI ON VI.Affaire = p.Affaire
            LEFT JOIN (SELECT d.IdAffaire AS Affaire, SUM(f.MontantTtc) AS MT
                       FROM fac.Facture AS f INNER JOIN rcs.Demande AS d ON d.NumeroDemande = f.NumeroDemande
                       INNER JOIN rcs.Affaire AS a ON a.Id = d.IdAffaire
                       WHERE a.MontantInpi IS NOT NULL GROUP BY d.IdAffaire) AS TF ON TF.Affaire = p.Affaire
            """;
        if (!creances) return jointures;
        return jointures + """

            LEFT JOIN (SELECT v.IdAffaire AS Affaire, SUM(ISNULL(v.Montant, 0)) AS MT
                       FROM fac.Ventilation AS v INNER JOIN fac.Encaissement AS e ON e.Id = v.IdEncaissement
                       WHERE e.SourceExterne = 'INPI' GROUP BY v.IdAffaire) AS VT ON VT.Affaire = p.Affaire
            """;
    }

    /// <summary>Le filtre des types de relance (VB6 #C, « CAC sur en attente INPI/PE/Relances Standard ») : « Autres » seul, « INPI » seul,
    /// ou rien quand les deux sont cochés. En mode Créances, le test INPI prend les encaissements non datés (VT), comme le VB6.</summary>
    private static string FiltreTypes(CriteresListeFactures c, bool creances)
    {
        if (c.Inpi && c.Autres) return "";
        const string autres = "(ISNULL(AF.MontantInpi, 0) = 0 OR (ISNULL(AF.MontantInpi, 0) > 0 AND "
                            + "(ABS(ISNULL(VI.MT, 0) - AF.MontantInpi) < 0.05 OR ABS(ISNULL(VI.MT, 0) - ISNULL(TF.MT, 0)) < 0.05)))";
        var encaisse = creances ? "VT.MT" : "VI.MT";
        var inpi = $"(AF.MontantInpi IS NOT NULL AND ISNULL({encaisse}, 0) - AF.MontantInpi < -0.05 "
                 + "AND ISNULL(VI.MT, 0) - ISNULL(TF.MT, 0) < -0.05)";
        return " AND " + (c.Autres ? autres : inpi);
    }
}

/// <summary>
/// L'état des créances « clients divers » (PROC_CREANCESCLI : frmRelFacImp en mode « Creances », menu CREANCESCLI, frmLeft.frm:919-923) : la même
/// liste et les mêmes critères, sans l'abaissement du niveau, ni les lettres, ni le passage en perte. Différence VB6 portée : les ventilations
/// ne comptent qu'à la date de fin (VENTI_DATE_VENTILATION, frmRelFacImp.frm:2642) et le test INPI les prend sans date (VT, :2579-2583).
/// </summary>
internal sealed class LecteurCreancesClientsDivers : IRechercheEcran
{
    public string Procedure => "PROC_CREANCESCLI";

    public IReadOnlyCollection<string> Criteres { get; } = LecteurRelancesFactures.CriteresCommuns;

    /// <summary>L'écran s'ouvre vide, la recherche lance la liste (« Rechercher »), comme frmRelFacImp.</summary>
    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Task.FromResult(new LignesLues([], 0));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LecteurRelancesFactures.ChercherSelonModeAsync(baseGreffe, recherche, aujourdhui, plafond, creances: true, ct);
}
