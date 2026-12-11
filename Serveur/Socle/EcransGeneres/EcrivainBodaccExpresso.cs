using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES GESTES DU BODACC DE L'EXPRESSO (lot 26 du plan-0b5d53ce, 11/12/2026). Mode d'emploi : EcrivainEcran.cs ; les lignes :
/// LecteurBodaccExpresso.cs ; les descripteurs : Pont/EcransGeneres/ExpressoExpertises.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso :
///   - ENREGISTRER LE PAIEMENT (PROC_BODACCGESTION) : frmBODACCGestion.frm cmdValider_Click (:196-381) -- pour chaque facture à payer
///     cochée, INSERT BODACC_PAIEMENT (BODPA_NUM_FACTURE, BODPA_DATE_PAIEMENT, BODPA_NUM_TITRE = le numéro du chèque, BODPA_MONTANT = la
///     somme de la ligne, BODPA_NUMERO_PIECE = NULL sans écriture comptable, :349-363) ; « Votre traitement de N paiement(s) a été
///     correctement enregistré. » (:371) ; aucune facture cochée : rien ne se passe (:232-236) ;
///   - ÉDITER LE SUIVI : cmdEdition_Click (:105-136) -- RequeteChargement relue, Expresso_BODACC_Suivi.rpt, titre « BODACC - Factures à
///     payer », « BODACC - Factures payées » ou « BODACC non facturé », puis « du jj mmmm aaaa au jj mmmm aaaa » ; sans ligne, « Aucun élément
///     correspondant à vos critères n'a été trouvé. L'édition est annulée. » ;
///   - IMPRIMER LE RELEVÉ (PROC_RELVEBOD) : FrmReleveBodacc.frm cmdImprimer_Click (:40-176) -- deux lignes (« G » gratuites, « P »
///     payantes) des comptes de m_RenvoieBodacc et des prix saisis (PRIXBODACCA..P, PRIXRECTIFA et B = la taxe des rectificatifs, PRIXRECTIFC et
///     P = -1,16, PRIXGRATUITES), Expresso_ReleveBodacc2.rpt, titre « &lt;trimestre&gt; trimestre &lt;année&gt; » ; les prix proposés sont ceux de
///     l'année (MAJMontantGratuit :687-770 ; valeurs de la fiche : 1,16, taxe -5, gratuites 0,87).
/// CONTRÔLES, avant toute écriture, EN ROUGE : une facture cochée qui n'est plus à payer (payée entre-temps, introuvable), la date de
///   paiement, une période ou un trimestre illisible.
/// ÉCRITURE : v2.BODACC_PAIEMENT ; les éditions posées dans la file des éditions (EditionsEtatsV2.PoserAsync, processus = la clé du menu Expresso : BODACC, RELVEBOD).
/// NON REPRIS (nommés) : « Créer l'écriture comptable » (chkEcriture, :238-345 : la pièce de deux lignes au journal paramétré, compte BODACC
///   au débit, banque au crédit, par la classe PIECE.Insertion de RIG_CliSerL_FactMet, numérotée au compteur du journal) et l'enregistrement
///   de ses paramètres (cmdSauverParam_Click :141-195, PARAMETRAGE BODACCGEST_*) -- la pièce comptable est le socle de la comptabilité
///   générale (lot 23, en cours) : coché, le geste est refusé sur ce champ ; le relevé des AUTRES greffes d'Amitel (la V2 se connecte à
///   chaque base, m_InsererLigneGreffe) -- la base V3 n'a que son greffe.
/// TRACE : famille « facture » pour un paiement, « demande » pour une édition.
/// </summary>
internal sealed class EcrivainGestionBodacc : IEcrivainEcran
{
    public string Procedure => "PROC_BODACCGESTION";
    public string Ecran => "Gestion du BODACC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Payer = "Enregistrer le paiement", Suivi = "Éditer le suivi";
    internal const string ParamDatePaiement = "Date de paiement", ParamCheque = "N° de chèque", ParamEcriture = "Créer l'écriture comptable";

    internal const string EcritureNonReprise = "La V3 n'écrit pas encore la pièce comptable du paiement (le socle de la comptabilité générale) : " +
                                               "décochez « Créer l'écriture comptable » et passez l'écriture en comptabilité.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom switch
    {
        Payer => await PayerAsync(geste, ct),
        Suivi => await SuiviAsync(geste, ct),
        _ => IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la gestion du BODACC : RIG v2 a « {Payer} » et « {Suivi} »."),
    };

    private static async Task<IssueGeste> PayerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var date = geste.Maintenant.Date;
        if (GestesExpertises.Saisie(geste, ParamDatePaiement) is { } d)
        {
            if (CriteresConsultation.Date(d) is { } lue) date = lue.Date;
            else erreurs.Add(new ChampEnErreur(ParamDatePaiement, $"La date « {d} » n'est pas une date."));
        }
        if (Expertises.Coche(GestesExpertises.Saisie(geste, ParamEcriture))) erreurs.Add(new ChampEnErreur(ParamEcriture, EcritureNonReprise));
        var cheque = GestesExpertises.Saisie(geste, ParamCheque);
        if (cheque is { Length: > 32 }) erreurs.Add(new ChampEnErreur(ParamCheque, "Le numéro de chèque : 32 caractères au plus."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucune facture BODACC à payer n'est cochée : aucun paiement n'a été enregistré.");

        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var ecrits = new List<string>();
        foreach (var id in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            var morceaux = id.Split('|');
            if (morceaux.Length != 3 || morceaux[0] != "F") { erreurs.Add(IssueGeste.Ligne(id, "Seule une facture à payer se paie.")); continue; }
            var (facture, type) = (morceaux[1], morceaux[2]);
            // La somme de la ligne (RequeteChargement :71 : round(sum(BDCCR_montant_facture),2) par facture, date et type), relue sans paiement.
            decimal? somme = null;
            int nb = 0;
            await using (var r = await geste.LireAsync("""
                SELECT ROUND(SUM(b.BDCCR_MONTANT_FACTURE), 2), COUNT(*) FROM v2.BODACC AS b
                WHERE b.BDCCR_NUM_FACTURE = @f AND LEFT(b.BDCCR_TYPE_BODACC, 1) = @t
                  AND NOT EXISTS (SELECT 1 FROM v2.BODACC_PAIEMENT AS p WITH (UPDLOCK, HOLDLOCK) WHERE p.BODPA_NUM_FACTURE = b.BDCCR_NUM_FACTURE)
                """, ct, new SqlParameter("@f", facture), new SqlParameter("@t", type)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) (somme, nb) = (Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture), r.GetInt32(1));
            if (somme is null || nb == 0) { erreurs.Add(IssueGeste.Ligne(id, $"La facture BODACC {facture} n'est plus à payer : relisez la liste.")); continue; }
            if (somme.Value <= 0m) { erreurs.Add(IssueGeste.Ligne(id, $"La facture BODACC {facture} n'a pas de montant à payer.")); continue; }
            var idPaiement = await geste.InsererAsync("v2.BODACC_PAIEMENT", "BODPA_ID_BODPA", new Dictionary<string, object?>
            {
                ["BODPA_NUM_FACTURE"] = facture, ["BODPA_DATE_PAIEMENT"] = date, ["BODPA_NUM_TITRE"] = cheque ?? "", ["BODPA_MONTANT"] = somme.Value,
                ["BODPA_NUMERO_PIECE"] = null,
            }, ct);
            var cle = idPaiement.ToString(CultureInfo.InvariantCulture);
            traces.Add(new TraceGeste("facture", $"le paiement de la facture BODACC {facture}", cle, "a cree", null,
                new { Facture = facture, Type = type, Annonces = nb, Montant = somme.Value, Date = date, Cheque = cheque }));
            ecrits.Add(id);
            faits.Add($"{facture} ({type}, {CriteresConsultation.Euros(somme.Value)})");
        }
        if (ecrits.Count == 0) return GestesExpertises.Refus(erreurs, "Aucun paiement n'a été enregistré.");
        return new IssueGeste.Fait($"Votre traitement de {ecrits.Count} paiement(s) a été correctement enregistré : facture{(ecrits.Count > 1 ? "s" : "")} {string.Join(", ", faits)}, " +
                                   $"payée{(ecrits.Count > 1 ? "s" : "")} le {GestesExpertises.Jour(date)}{(cheque is null ? "" : $" (chèque {cheque})")}." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} ligne{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : ""),
            [.. traces], [.. ecrits]) { Erreurs = [.. erreurs] };
    }

    private static async Task<IssueGeste> SuiviAsync(GesteEnCours geste, CancellationToken ct)
    {
        var c = LecteurGestionBodacc.Lire(new RechercheEcran(null, geste.Demande.Valeurs), geste.Maintenant);
        int n = 0;
        decimal total = 0m;
        await using (var r = await geste.LireAsync(LecteurGestionBodacc.Requete(c, "v2."), ct))
            while (await r.ReadAsync(ct))
            {
                n++;
                total += r["SommeFacture"] is DBNull ? 0m : Convert.ToDecimal(r["SommeFacture"], CultureInfo.InvariantCulture);
            }
        if (n == 0)
            return IssueGeste.Refuser("Aucun élément correspondant à vos critères n'a été trouvé. L'édition est annulée. Veuillez modifier vos critères.");
        var francais = CultureInfo.GetCultureInfo("fr-FR");
        var titre = (c.Option switch
        {
            LecteurGestionBodacc.Payees => "BODACC - Factures payées",
            LecteurGestionBodacc.NonFacturees => "BODACC non facturé",
            _ => "BODACC - Factures à payer",
        }) + $"\r\n du {c.Du.ToString("dd MMMM yyyy", francais)} au {c.Au.ToString("dd MMMM yyyy", francais)}";
        var (idEdition, edition) = await GestesExpertises.PoserAsync(geste, "BODACC", titre, "Expresso_BODACC_Suivi.rpt", LecteurGestionBodacc.Requete(c, ""), n, total, ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        var court = titre.Replace("\r\n", "", StringComparison.Ordinal);
        return new IssueGeste.Fait($"{court} : {n} ligne{(n > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)}, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {court} »", cle, "a cree", null, new { Etat = "Expresso_BODACC_Suivi.rpt", Lignes = n, Total = total })], [cle]) { Editions = [edition] };
    }
}

/// <summary>« Relevé BODACC » (PROC_RELVEBOD) : « Imprimer » pose le relevé du trimestre dans la file des éditions.</summary>
internal sealed class EcrivainReleveBodacc : IEcrivainEcran
{
    public string Procedure => "PROC_RELVEBOD";
    public string Ecran => "Relevé BODACC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer";
    internal const string PrixA = "Prix BODACC A", PrixB = "Prix BODACC B", PrixC = "Prix BODACC C", PrixAPc = "Prix BODACC A PC", TaxeRectif = "Taxe des rectificatifs",
                          PrixGratuites = "Prix des gratuites";

    /// <summary>Les prix de l'année (MAJMontantGratuit :687-770), partis des valeurs de la fiche (A, B, C, A PC 1,16 ; taxe -5 ; gratuites 0,87).</summary>
    internal static (decimal A, decimal B, decimal C, decimal APc, decimal Taxe, decimal Gratuites) PrixParDefaut(int annee, string trimestre)
    {
        decimal a = 1.16m, b = 1.16m, c = 1.16m, apc = 1.16m, taxe = -5m, gratuites = 0.87m;
        switch (annee)
        {
            case 2017: gratuites = 1.0166m; break;
            case 2018: gratuites = 0.725m; break;
            case 2019: gratuites = 0.4833m; break;
            case 2020: gratuites = 0.2416m; break;
            case 2021 or 2022: gratuites = 0m; break;
            case 2023 when trimestre is "1er" or "2ème": gratuites = 0m; break;
            case 2023: (a, b, c, taxe, gratuites) = (0.87m, 0.87m, 0.87m, -1.16m, 0m); break;
            case 2024: (a, b, c, taxe, gratuites) = (0.58m, 0.58m, 0.58m, -1.16m, 0m); break;
            case 2025: (a, b, c, taxe, gratuites) = (0.29m, 0.29m, 0.29m, -1.16m, 0m); break;
            case 2026: (a, b, taxe, gratuites) = (0m, 0m, -1.16m, 0m); break;   // la V2 laisse le prix C à sa valeur précédente (1,16 de la fiche)
            default: gratuites = 0m; break;
        }
        return (a, b, c, apc, taxe, gratuites);
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Imprimer) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu du relevé BODACC : RIG v2 n'a que « {Imprimer} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        if (LecteurReleveBodacc.Periode(valeurs, geste.Maintenant) is not { } p)
            return IssueGeste.Refuser(new ChampEnErreur(LecteurReleveBodacc.CritereTrimestre, "Le trimestre est « 1er », « 2ème », « 3ème » ou « 4ème », l'année un nombre."));
        var defaut = PrixParDefaut(p.Annee, p.Trimestre);
        // RIG v2 MONTRE les prix de l'année dans ses champs avant l'impression (MAJMontantGratuit :687-770, appelé au choix du trimestre et de
        // l'année) et l'agent les corrige. Un prix laissé vide n'est donc pas imprimé d'office : il est proposé dans son champ, en rouge, et
        // rien ne part ; « Imprimer » de nouveau imprime les prix affichés.
        var proposes = new (string Libelle, decimal Prix)[]
            { (PrixA, defaut.A), (PrixB, defaut.B), (PrixC, defaut.C), (PrixAPc, defaut.APc), (TaxeRectif, defaut.Taxe), (PrixGratuites, defaut.Gratuites) }
            .Where(x => string.IsNullOrWhiteSpace(valeurs.Critere(x.Libelle))).ToArray();
        if (proposes.Length > 0)
            return new IssueGeste.Refus($"Prix BODACC du {p.Trimestre} trimestre {p.Annee} proposés comme RIG v2 : vérifiez-les, puis « {Imprimer} ».")
            {
                Erreurs = [.. proposes.Select(x => new ChampEnErreur(x.Libelle, $"Prix de RIG v2 pour {p.Annee} proposé : vérifiez-le."))],
                Propositions = proposes.ToDictionary(x => x.Libelle, x => x.Prix.ToString("0.00##", CultureInfo.InvariantCulture)),
            };
        var erreurs = new List<ChampEnErreur>();
        decimal Prix(string libelle, decimal parDefaut)
        {
            if (valeurs.Critere(libelle) is not { } s) return parDefaut;
            if (CriteresConsultation.Montant(s) is { } m) return m;
            erreurs.Add(new ChampEnErreur(libelle, $"« {libelle} » est un montant."));
            return parDefaut;
        }
        var (a, b, c, apc, taxe, gratuites) = (Prix(PrixA, defaut.A), Prix(PrixB, defaut.B), Prix(PrixC, defaut.C), Prix(PrixAPc, defaut.APc), Prix(TaxeRectif, defaut.Taxe),
                                               Prix(PrixGratuites, defaut.Gratuites));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        LecteurReleveBodacc.LigneReleve[] lignes;
        await using (var r = await geste.LireAsync(LecteurReleveBodacc.Comptes, ct, new SqlParameter("@debut", p.Debut), new SqlParameter("@finSoir", p.Fin.AddHours(23).AddMinutes(59).AddSeconds(59))))
            lignes = await LecteurReleveBodacc.LignesAsync(r, ct);
        var greffe = await BodaccV2.CodeGreffeAsync(geste, ct) ?? "";
        string M(decimal m) => m.ToString("0.0###", CultureInfo.InvariantCulture);
        // Les deux lignes de ##RELEVEBODACC (:556-567), dans l'ordre et aux colonnes du SELECT de l'état (:141-146).
        var requete = string.Join(" UNION ALL ", lignes.Select(l =>
            $"SELECT '{greffe.Replace("'", "''", StringComparison.Ordinal)}' AS LIBELLE_GREFFE, '{(l.Gratuites ? "G" : "P")}' AS TYPE, " +
            string.Join(", ", new[] { "A", "B", "C", "P" }.Select(t => $"{l.Nombre[t]} AS NOMBRE{t}, {l.Rectif[t]} AS RECTIF{t}")) + ", " +
            string.Join(", ", new[] { "A", "B", "C", "P" }.Select(t => $"{l.NonRev[t]} AS NONREV{t}")) +
            $", {M(a)} AS PRIXBODACCA, {M(b)} AS PRIXBODACCB, {M(c)} AS PRIXBODACCC, {M(apc)} AS PRIXBODACCP, {M(taxe)} AS PRIXRECTIFA, {M(taxe)} AS PRIXRECTIFB, " +
            $"-1.16 AS PRIXRECTIFC, -1.16 AS PRIXRECTIFP, {M(gratuites)} AS PRIXGRATUITES"));
        var annonces = lignes.Sum(l => l.Nombre.Values.Sum() + l.Rectif.Values.Sum() + l.NonRev.Values.Sum());
        var titre = $"{p.Trimestre} trimestre {p.Annee}";
        var (idEdition, edition) = await GestesExpertises.PoserAsync(geste, "RELVEBOD", titre, "Expresso_ReleveBodacc2.rpt", requete, lignes.Length, annonces, ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        var detail = string.Join(", ", new[] { "A", "B", "C", "P" }.Select(t => $"{t} {lignes.Sum(l => l.Nombre[t] + l.Rectif[t] + l.NonRev[t])}"));
        return new IssueGeste.Fait($"Relevé BODACC du {titre} : {annonces} annonce{(annonces > 1 ? "s" : "")} ({detail}), placé dans la file des éditions.",
            [new TraceGeste("demande", $"le relevé BODACC du {titre}", cle, "a cree", null,
                new { Etat = "Expresso_ReleveBodacc2.rpt", Annonces = annonces, Prix = new { a, b, c, apc, taxe, gratuites } })], [cle]) { Editions = [edition] };
    }
}
