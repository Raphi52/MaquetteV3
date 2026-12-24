using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES CRÉANCES EN ATTENTE ET LES CRÉANCES INTÉGRÉES D'UNE PC DANS L'EXPRESSO (lot 24 du plan-0b5d53ce, « Expresso 5/6 », 10/12/2026).
// Descripteurs : PROC_CREANCECTRL et PROC_CREANCESREEDIT (Pont/EcransGeneres/ExpressoPc.cs). Mode d'emploi : EcrivainEcran.cs. L'ajout d'une
// créance : EcrivainCreancesExpresso.cs. SOURCE FAISANT FOI : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso -- frmCreanceControle.frm,
// frmCreanceConstestation.frm, frmCreancesReedit.frm, et frmGestionCreances.frm qui les ouvre (cités ligne à ligne plus bas).
// ============================================================

/// <summary>Ce que les écrans des créances d'Expresso partagent : l'intégration d'une créance transitoire par le socle des lots 8 et 27
/// (frmGestionCreances.m_InsertionCreanceRIG / m_InsertionContestRIG), le texte des montants de la grille de RIG v2, la colonne d'une table.</summary>
internal static class CreancesExpresso
{
    /// <summary>m_InsertionCreanceRIG : la créance PC et son créancier (CreancesPcV2.IntegrerAdmissionAsync), puis sa demande validée.</summary>
    internal static async Task<(CreancesPcV2.CreanceIntegree? Creance, TraceGeste? Trace, string? Refus)> IntegrerAdmissionAsync(GesteEnCours geste,
        CreancesPcV2.Transitoire t, CancellationToken ct)
    {
        var (creance, erreur, _) = await CreancesPcV2.IntegrerAdmissionAsync(geste, t, ct);
        if (creance is null) return (null, null, CreancesPcV2.EchecIntegration(erreur ?? "intégration impossible"));
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V' WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", creance.Demande.Id));
        await CreationV2.DaterValidationAsync(geste, creance.Demande.Id, ct);
        return (creance, CreancesPcV2.Trace(t, creance), null);
    }

    /// <summary>m_InsertionContestRIG : l'instance de la contestation (ContestationsCreancesV2.PreparerAsync puis EcrireAsync), sa demande validée.
    /// Rend l'intégration, ou le refus d'écriture, ou les contrôles refusés (chacun sur la ligne de sa créance) avant toute écriture.</summary>
    internal static async Task<(ContestationsCreancesV2.Integree? Integree, IssueGeste? Refus, List<ChampEnErreur> Controles)> IntegrerContestationAsync(
        GesteEnCours geste, CreancesPcV2.Transitoire t, bool editionDuDebiteur, CancellationToken ct)
    {
        var (prevu, controles) = await ContestationsCreancesV2.PreparerAsync(geste, t, new ContestationsCreancesV2.Audience(null, "", "", "", "", "", "", null), ct);
        if (prevu is null) return (null, null, controles);
        var (integree, refus) = await ContestationsCreancesV2.EcrireAsync(geste, prevu, editionDuDebiteur, ct);
        if (refus is not null) return (null, refus, []);
        if (integree is null) return (null, IssueGeste.Refuser("La contestation n'a pas pu être intégrée : rien n'est enregistré."), []);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V' WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", integree.Demande.Id));
        await CreationV2.DaterValidationAsync(geste, integree.Demande.Id, ct);
        return (integree, null, []);
    }

    /// <summary>Ce qu'une contestation intégrée a écrit, pour le message de l'écran.</summary>
    internal static string Bilan(ContestationsCreancesV2.Integree i)
        => $"instance {i.NumRole}" + (i.NumRepertoire is { Length: > 0 } rep ? $" (répertoire {rep})" : "") + $", évènements {string.Join(", ", i.Evenements)}, " +
           $"{i.Editions} édition{(i.Editions > 1 ? "s" : "")} dans la file des éditions, {i.Facture}.";

    internal static TraceGeste TraceAvis(CreancesPcV2.AvisPoses avis)
        => new("demande", $"la demande {avis.Demande.Numero} ({avis.Nom})", avis.Demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
               new { Pc = avis.NumPc, Editions = avis.Editions });

    /// <summary>Les colonnes admises de la grille de RIG v2 et leur libellé (frmCreanceControle m_ChargementGrille :533-540, frmCreancesReedit :972-979).</summary>
    private static readonly (string Colonne, string Libelle)[] Admis =
    [
        ("ADMIS_PRIVI_ECHU", "ADM PRIVI ECHU"), ("ADMIS_PRIVI_NONECHU", "ADM PRIVI NON ECHU"), ("ADMIS_PRIVI_PROVISIONNEL", "ADM PRIVI PROV"),
        ("ADMIS_CHIRO_ECHU", "ADM CHIRO ECHU"), ("ADMIS_CHIRO_NONECHU", "ADM CHIRO NON ECHU"), ("ADMIS_CHIRO_PROVISIONNEL", "ADM CHIRO PROV"),
        ("ADMIS_SUPER_PRIVI_ECHU", "ADM SUPER PRIVI"),
    ];

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Le texte « Montant(s) » de la grille de RIG v2 : chaque montant non nul « LIBELLE : 0,00 » séparé par « ; », le rejeté sous
    /// <paramref name="libelleRejete"/> (« REJETE » ; « CONTESTE » pour une contestation, frmCreanceConstestation :710). <paramref name="prefixe"/> :
    /// « CRTRA_ » (créance transitoire) ou « CRNPC_ » (créance PC). <paramref name="admis"/> faux : le seul rejeté (frmCreancesReedit :1014-1015).</summary>
    internal static string Montants(SqlDataReader r, string prefixe, string libelleRejete, bool admis = true)
    {
        var morceaux = new List<string>();
        if (admis)
            foreach (var (colonne, libelle) in Admis)
                if (CriteresConsultation.Decimal(r, prefixe + colonne) is { } m && m != 0m) morceaux.Add($"{libelle} : {m.ToString("0.00", Francais)}");
        if (CriteresConsultation.Decimal(r, prefixe + "REJETE") is { } rejete && rejete != 0m) morceaux.Add($"{libelleRejete} : {rejete.ToString("0.00", Francais)}");
        return string.Join("; ", morceaux);
    }

    /// <summary>La colonne <paramref name="colonne"/> existe dans <paramref name="table"/> (une base de banc n'a pas toutes celles de RIG_DEV).</summary>
    internal static async Task<bool> ColonneAsync(SqlConnection baseGreffe, string table, string colonne, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COL_LENGTH(@t, @c)", baseGreffe);
        cmd.Parameters.AddWithValue("@t", table);
        cmd.Parameters.AddWithValue("@c", colonne);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }
}

/// <summary>
/// « Contrôle des créances en attente » (PROC_CREANCECTRL) : les créances transitoires pas encore intégrées (frmCreanceControle.frm
/// m_ChargementGrille :516-560 pour les admissions, frmCreanceConstestation.frm m_ChargementGrille :669-727 pour les contestations :
/// « WHERE CRTRA_DATE_INSERTION_RIG IS NULL », CRTRA_CREANCE_IS_CONTESTE = 0 ou 1), dans l'ordre de leur numéro. La ligne : le créancier, la PC
/// indiquée dans le fichier et son nom dans RIG (« Nom PC (RIG) »), le nom de la PC dans le fichier, les montants au texte de la grille, le
/// fichier. Une PC introuvable met la ligne en rouge avec le message de RIG v2 (cmdValider_Click :338-343) ; une créance déjà en erreur porte son
/// erreur. Critères : le fichier (cboNomFichier, « * TOUS * ») et le numéro de PC.
/// ÉCART NOMMÉ : les défauts de réponse (CRTRA_DEFAUT_REPONSE, une colonne de RIG .NET que l'outil VB6 ne connaît pas) restent à « Intégrer des
/// créances ».
/// </summary>
internal sealed class LecteurControleCreances : IRechercheEcran
{
    public string Procedure => "PROC_CREANCECTRL";

    internal const string GroupeAdmissions = "Admissions", GroupeContestations = "Contestations", CritereFichier = "Fichier", CriterePc = "N° de PC";
    internal const string PcInconnue = "Le n°PC indiqué dans la colonne N°PC (n° indiqué dans le fichier) ne semble pas correspondre à un n° de PC existant dans RIG.";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereFichier, CriterePc];

    private const string Requete = """
        SELECT TOP (@plafond) t.CRTRA_ID_CRTRA, t.CRTRA_NOM_CR, t.CRTRA_NUM_PC, t.CRTRA_NOM_DEBITEUR, t.CRTRA_NOM_FICHIER, t.CRTRA_CREANCE_IS_CONTESTE,
               t.CRTRA_NATURE_ERREUR, t.CRTRA_ADMIS_PRIVI_ECHU, t.CRTRA_ADMIS_PRIVI_NONECHU, t.CRTRA_ADMIS_PRIVI_PROVISIONNEL, t.CRTRA_ADMIS_CHIRO_ECHU,
               t.CRTRA_ADMIS_CHIRO_NONECHU, t.CRTRA_ADMIS_CHIRO_PROVISIONNEL, t.CRTRA_ADMIS_SUPER_PRIVI_ECHU, t.CRTRA_REJETE,
               p.Trouvee, p.PRCLL_NOM_AFFAIRE, COUNT(*) OVER () AS Total
        FROM v2.CREANCE_TRANSITOIRE AS t
        OUTER APPLY (SELECT TOP (1) 1 AS Trouvee, PRCLL_NOM_AFFAIRE FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC = t.CRTRA_NUM_PC ORDER BY PRCLL_ID_PRCLL) AS p
        WHERE t.CRTRA_DATE_INSERTION_RIG IS NULL AND ISNULL(t.CRTRA_DEFAUT_REPONSE, 0) = 0 /*filtres*/
        ORDER BY t.CRTRA_ID_CRTRA
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (recherche.Critere(CritereFichier) is { } fichier && !fichier.Trim().Equals("* TOUS *", StringComparison.OrdinalIgnoreCase))
            f.Ajouter("t.CRTRA_NOM_FICHIER = @fichier", ("@fichier", fichier.Trim()));
        if (recherche.Critere(CriterePc) is { } pc) f.Ajouter("t.CRTRA_NUM_PC = @pc", ("@pc", ComptesPcExpresso.NumeroPc(pc, aujourdhui) ?? pc.Trim().ToUpperInvariant()));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("(t.CRTRA_NOM_CR LIKE @texte OR t.CRTRA_NUM_PC LIKE @texte OR t.CRTRA_NOM_FICHIER LIKE @texte)", ("@texte", FormeLigne.Contient(recherche.Texte)));
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var contestee = r["CRTRA_CREANCE_IS_CONTESTE"] is true;
        var trouvee = r["Trouvee"] is not DBNull;
        var erreur = FormeLigne.Texte(r, "CRTRA_NATURE_ERREUR");
        var message = !trouvee ? PcInconnue : erreur.Length > 0 ? erreur : null;
        return new LigneLue(CreancesTransitoires.Nom(r),
            FormeLigne.Joindre($"PC {FormeLigne.Texte(r, "CRTRA_NUM_PC")}", trouvee ? $"RIG : {FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE")}" : "PC introuvable dans RIG",
                FormeLigne.Texte(r, "CRTRA_NOM_DEBITEUR") is { Length: > 0 } nomFichier ? $"nom dans le fichier : {nomFichier}" : null,
                CreancesExpresso.Montants(r, "CRTRA_", contestee ? "CONTESTE" : "REJETE", admis: !contestee),
                FormeLigne.Texte(r, "CRTRA_NOM_FICHIER") is { Length: > 0 } f ? $"fichier {f}" : null),
            contestee ? GroupeContestations : GroupeAdmissions, message is null ? "AFaire" : "EnCours", [])
        { Id = FormeLigne.Texte(r, "CRTRA_ID_CRTRA"), Erreur = message };
    }
}

/// <summary>
/// « Contrôle des créances en attente » (PROC_CREANCECTRL) : « Valider le contrôle » puis l'intégration, ou « Refuser » (la case « Del »), sur les
/// créances cochées. SOURCE : frmCreanceControle.frm cmdValider_Click :321-371 (admissions) et frmCreanceConstestation.frm cmdValider_Click
/// :422-511 (contestations), puis frmGestionCreances.frm cmdControle_Click :1258-1292 / cmdContestations_Click :1211-1256, qui intègrent aussitôt
/// (m_IntegrationRig :1465-1526, m_IntegrationContestRig :1528-1560) :
///   - LES CONTRÔLES, au mot près, chacun sur la ligne de sa créance : « Le n° de PC est obligatoire » (:333) ; la PC introuvable (:340) ; pour
///     une contestation, la date de l'acte introductif (« La date de l'acte introductif est obligatoire. », « … est invalide. », :435-445) ;
///     son audience (cabinet, type de classement, lieu, :459-477) est celle de « Saisir l'audience » (ContestationsCreancesV2.SaisirAudienceAsync,
///     lot 27), saisie ici avec les mêmes champs et contrôlée par l'intégration (ContestationsCreancesV2.PreparerAsync, chaque manque en rouge) ;
///   - L'ÉCRITURE : « UPDATE CREANCE_TRANSITOIRE SET CRTRA_NUM_PC = …, CRTRA_ETAT_CREANCE = … » (admission, :350) ou « … CRTRA_NUM_PC,
///     CRTRA_DATE_ACTE, CRTRA_ID_CAB, CRTRA_TYPE_CLASSEMENT, CRTRA_LIEU_CONTEST_CREANCE, CRTRA_HEURE_CONVOC » (contestation, :488-495) ; puis
///     l'intégration par le socle (CreancesExpresso : les admissions et leurs avis d'admission, une demande par PC ; les contestations, la
///     convocation du débiteur une fois par PC), comme « Créances d'une PC » ;
///   - « REFUSER » (la case « Del ») : « CRTRA_DATE_INSERTION_RIG = maintenant, CRTRA_NATURE_ERREUR = 'Créance refusée lors du contrôle' » (:355,
///     :500) -- la créance n'est pas intégrée et sort de la liste.
/// ÉCARTS NOMMÉS : RIG v2 valide tout le fichier affiché (chaque ligne non « Del ») ; la V3 valide les lignes cochées, avec des valeurs communes à
/// la sélection (vides : celles de chaque créance). La case « Utiliser le nom PC RIG pour les éditions » (binNomFichier) : les avis de la V3
/// portent le nom de la PC dans RIG (CreancesPcV2.AvisAsync). La question « Date acte introductif inchangée » (:448-453) : la V3 ne pose que la
/// date saisie, celle de la créance sinon.
/// </summary>
internal sealed class EcrivainControleCreances : IEcrivainEcran
{
    public string Procedure => "PROC_CREANCECTRL";
    public string Ecran => "Contrôle des créances en attente";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Valider = "Valider le contrôle", Refuser = "Refuser";
    internal const string ParamPc = "N° de PC", ParamEtat = "Etat créance", ParamDateActe = "Date acte introductif";
    internal const string RefuseeAuControle = "Créance refusée lors du contrôle";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom != Valider && nom != Refuser) return IssueGeste.Refuser($"Geste « {nom} » inconnu du contrôle des créances : « {Valider} » ou « {Refuser} ».");
        var ids = geste.Demande.Ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n > 0).Distinct().Order().ToList();
        if (ids.Count == 0) return IssueGeste.Refuser("Vous n'avez sélectionné aucune créance dans la liste.");
        string V(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";
        var erreurs = new List<ChampEnErreur>();
        var lues = new List<CreancesPcV2.Transitoire>();
        foreach (var id in ids)
        {
            if (await CreancesPcV2.TransitoireAsync(geste, id, ct) is { } t) lues.Add(t);
            else erreurs.Add(IssueGeste.Ligne(id.ToString(CultureInfo.InvariantCulture), "Cette créance n'est plus en attente (déjà intégrée ou refusée) : relisez la liste."));
        }
        if (lues.Count == 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);

        if (nom == Refuser)
        {
            var tracesRefus = new List<TraceGeste>();
            foreach (var t in lues)
            {
                await geste.EcrireAsync("UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_DATE_INSERTION_RIG = @m, CRTRA_NATURE_ERREUR = @e WHERE CRTRA_ID_CRTRA = @id", ct,
                    new SqlParameter("@m", geste.Maintenant), new SqlParameter("@e", RefuseeAuControle), new SqlParameter("@id", t.Id));
                tracesRefus.Add(new TraceGeste("affaire", $"la créance transitoire n° {t.Id} ({t.Nom})", t.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    null, new { NatureErreur = RefuseeAuControle }));
            }
            var nr = lues.Count;
            return new IssueGeste.Fait($"{nr} créance{(nr > 1 ? "s refusées" : " refusée")} lors du contrôle : {(nr > 1 ? "elles ne seront pas intégrées" : "elle ne sera pas intégrée")} dans RIG.",
                [.. tracesRefus], [.. lues.Select(t => t.Id.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. erreurs] };
        }

        // Les valeurs du contrôle, communes aux lignes cochées (la grille de RIG v2 les porte par ligne : la V3 les applique à la sélection).
        var saisiPc = V(ParamPc);
        var numeroCommun = saisiPc.Length == 0 ? null : ComptesPcExpresso.NumeroPc(saisiPc, geste.Maintenant) ?? saisiPc.ToUpperInvariant();
        string? etat = null;
        if (V(ParamEtat) is { Length: > 0 } etatSaisi)
        {
            etat = etatSaisi.Split(" - ", 2)[0].Trim();
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.ETAT_CREANCE WHERE R_ETATCREANC_VALEUR = @e", ct, new SqlParameter("@e", etat));
            if (await r.ReadAsync(ct) && r.GetInt32(0) == 0)
                return IssueGeste.Refuser($"« {etatSaisi} » n'est pas un état de créance de la base du greffe.",
                    [new ChampEnErreur(ParamEtat, $"« {etatSaisi} » n'est pas un état de créance de la base du greffe.")]);
        }
        DateTime? dateActe = null;
        if (V(ParamDateActe) is { Length: > 0 } texteActe && (dateActe = CreationV2.Date(texteActe) ?? CriteresConsultation.Date(texteActe)) is null)
            return IssueGeste.Refuser("La date de l'acte introductif est invalide.", [new ChampEnErreur(ParamDateActe, "La date de l'acte introductif est invalide.")]);

        // Les contrôles de chaque ligne, avant toute écriture.
        var retenues = new List<(CreancesPcV2.Transitoire T, string NumPc)>();
        foreach (var t in lues)
        {
            var cle = t.Id.ToString(CultureInfo.InvariantCulture);
            var numPc = numeroCommun ?? t.NumPc ?? "";
            if (numPc.Length == 0) { erreurs.Add(IssueGeste.Ligne(cle, "Le n° de PC est obligatoire")); continue; }
            var existe = false;
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC = @n", ct, new SqlParameter("@n", numPc)))
                existe = await r.ReadAsync(ct) && r.GetInt32(0) > 0;
            if (!existe) { erreurs.Add(IssueGeste.Ligne(cle, LecteurControleCreances.PcInconnue)); continue; }
            if (t.Contestee && (dateActe ?? t.DateActe) is null) { erreurs.Add(IssueGeste.Ligne(cle, "La date de l'acte introductif est obligatoire.")); continue; }
            retenues.Add((t, numPc));
        }
        if (retenues.Count == 0)
            return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} créances à corriger, en rouge : rien n'est intégré.", erreurs);

        // L'audience des contestations retenues (frmCreanceConstestation :488-495) : celle saisie, par le socle de « Saisir l'audience ».
        var contestations = retenues.Where(x => x.T.Contestee).Select(x => x.T.Id).ToList();
        if (contestations.Count > 0 && V(ContestationsCreancesV2.ChampCabinet).Length > 0
            && await ContestationsCreancesV2.SaisirAudienceAsync(geste, contestations, ct) is IssueGeste.Refus refusAudience)
            return refusAudience;

        // Les corrections du contrôle (:350, :488-489), puis l'intégration (m_IntegrationRig, m_IntegrationContestRig).
        var traces = new List<TraceGeste>();
        var demandes = new List<int>();
        var admissions = new List<(CreancesPcV2.Transitoire T, CreancesPcV2.CreanceIntegree C)>();
        var faits = new List<string>();
        var pcsConvoquees = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (lue, numPc) in retenues)
        {
            await geste.EcrireAsync(lue.Contestee
                ? "UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_NUM_PC = @n, CRTRA_DATE_ACTE = ISNULL(@d, CRTRA_DATE_ACTE) WHERE CRTRA_ID_CRTRA = @id"
                : "UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_NUM_PC = @n, CRTRA_ETAT_CREANCE = ISNULL(@e, CRTRA_ETAT_CREANCE) WHERE CRTRA_ID_CRTRA = @id", ct,
                new SqlParameter("@n", numPc), new SqlParameter("@d", System.Data.SqlDbType.DateTime) { Value = (object?)dateActe?.Date ?? DBNull.Value },
                new SqlParameter("@e", System.Data.SqlDbType.VarChar, 1) { Value = (object?)etat ?? DBNull.Value }, new SqlParameter("@id", lue.Id));
            var t = await CreancesPcV2.TransitoireAsync(geste, lue.Id, ct)
                ?? throw new InvalidOperationException($"Créance transitoire {lue.Id} : introuvable juste après son contrôle.");
            if (t.Contestee)
            {
                var (integree, refus, controles) = await CreancesExpresso.IntegrerContestationAsync(geste, t, editionDuDebiteur: pcsConvoquees.Add(numPc), ct);
                if (controles.Count > 0)
                    return IssueGeste.Refuser($"Contrôle refusé : {controles.Count} point{(controles.Count > 1 ? "s" : "")} à compléter, en rouge. Rien n'est intégré.", controles);
                if (integree is null) return refus!;
                traces.Add(integree.Trace);
                demandes.Add(integree.Demande.Id);
                faits.Add($"contestation de {t.Nom} sur la PC {numPc} : " + CreancesExpresso.Bilan(integree).TrimEnd('.'));
            }
            else
            {
                var (creance, trace, refusAdmission) = await CreancesExpresso.IntegrerAdmissionAsync(geste, t, ct);
                if (creance is null) return IssueGeste.Refuser(refusAdmission!, [IssueGeste.Ligne(t.Id.ToString(CultureInfo.InvariantCulture), refusAdmission!)]);
                traces.Add(trace!);
                demandes.Add(creance.Demande.Id);
                admissions.Add((t, creance));
                faits.Add($"créance n° {creance.NumeroOrdre} de la PC {creance.NumPc} pour {t.Nom}");
            }
        }
        // Les avis d'admission, une demande par PC (frmGestionCreances m_IntegrationRig :1502-1517 : une édition par PC).
        foreach (var parPc in admissions.GroupBy(a => a.C.IdPc))
        {
            var (avis, refusAvis) = await CreancesPcV2.AvisAsync(geste, [.. parPc], ct);
            if (refusAvis is not null) return IssueGeste.Refuser(refusAvis);
            if (avis is null) continue;
            traces.Add(CreancesExpresso.TraceAvis(avis));
            demandes.Add(avis.Demande.Id);
            faits.Add($"avis d'admission de la PC {avis.NumPc} : {avis.Editions - 1} avis et le bordereau (demande {avis.Demande.Numero})");
        }
        var n = retenues.Count;
        var message = $"{n} créance{(n > 1 ? "s contrôlées et intégrées" : " contrôlée et intégrée")} : {string.Join(" ; ", faits)}." +
                      (erreurs.Count > 0 ? $" {erreurs.Count} créance{(erreurs.Count > 1 ? "s" : "")} en rouge, non intégrée{(erreurs.Count > 1 ? "s" : "")}." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. retenues.Select(x => x.T.Id.ToString(CultureInfo.InvariantCulture))])
        {
            Erreurs = [.. erreurs],
            Editions = await EditionsV2.DuGesteAsync(geste, [.. demandes], ct),
        };
    }
}

/// <summary>
/// « Créances intégrées d'une PC » (PROC_CREANCESREEDIT) : les créances d'UNE PC (frmCreancesReedit.frm m_ChargementGrille :942-1043), ouverte
/// sur sa recherche comme la fenêtre de RIG v2 (« If txtNumPC = "" Then Exit Sub ») : la PC (son numéro, « 26RJ0080 » lu 2026RJ0080) et
/// « Contestations » (optContestations). Admises : les créances PC de la PC (CREANCE_PC et CREANCIER_PC), avec leur instance (INSTN_ID_CRNPC) et
/// la date de son premier évènement (« Date dépôt »), hors contestations, dans l'ordre de leur numéro ; Id « A&lt;créance PC&gt; ». Contestées : les
/// instances de la PC portées par une créance transitoire contestée, dans l'ordre de la date de l'acte ; Id « C&lt;instance&gt; ». Le texte des
/// montants est celui de la grille.
/// ÉCART NOMMÉ : RIG v2 joint les évènements de l'instance (une ligne par évènement) ; la V3 garde une ligne par créance, la date du premier.
/// </summary>
internal sealed class LecteurCreancesIntegrees : IRechercheEcran
{
    public string Procedure => "PROC_CREANCESREEDIT";

    internal const string CriterePc = "N° PC", CritereContestations = "Contestations", GroupeAdmises = "Créances admises", GroupeContestations = "Contestations";

    public IReadOnlyCollection<string> Criteres { get; } = [CriterePc, CritereContestations];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => Task.FromResult(new LignesLues([], 0));

    public async Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var saisie = recherche.Critere(CriterePc) ?? (string.IsNullOrWhiteSpace(recherche.Texte) ? null : recherche.Texte.Trim());
        if (saisie is null) return new LignesLues([], 0);
        var numero = ComptesPcExpresso.NumeroPc(saisie, aujourdhui) ?? saisie.ToUpperInvariant();
        var instanceCrnpc = await CreancesExpresso.ColonneAsync(baseGreffe, "v2.INSTANCE", "INSTN_ID_CRNPC", ct);
        var instanceCrtra = await CreancesExpresso.ColonneAsync(baseGreffe, "v2.INSTANCE", "INSTN_ID_CRTRA", ct);
        if (CriteresConsultation.OuiNon(recherche.Critere(CritereContestations)) == true)
        {
            if (!instanceCrtra) return new LignesLues([], 0);
            var heure = await CreancesExpresso.ColonneAsync(baseGreffe, "v2.CREANCE_TRANSITOIRE", "CRTRA_HEURE_CONVOC", ct) ? "t.CRTRA_HEURE_CONVOC, " : "";
            return await LectureEcran.LireAsync(baseGreffe, $"""
                SELECT TOP (@plafond) i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, t.CRTRA_DATE_ACTE, t.CRTRA_NOM_CR, t.CRTRA_REJETE, COUNT(*) OVER () AS Total
                FROM v2.INSTANCE AS i INNER JOIN v2.CREANCE_TRANSITOIRE AS t ON t.CRTRA_ID_CRTRA = i.INSTN_ID_CRTRA
                INNER JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = i.INSTN_ID_PRCLL
                WHERE p.PRCLL_NUM_PC = @pc AND t.CRTRA_CREANCE_IS_CONTESTE = 1
                ORDER BY t.CRTRA_DATE_ACTE, {heure}t.CRTRA_ID_CRTRA
                """, r => new LigneLue(FormeLigne.Texte(r, "CRTRA_NOM_CR"),
                    FormeLigne.Joindre($"rôle {FormeLigne.Texte(r, "INSTN_NUM_ROLE")}", $"acte du {FormeLigne.Date(FormeLigne.DateDe(r, "CRTRA_DATE_ACTE"))}",
                        CreancesExpresso.Montants(r, "CRTRA_", "CONTESTE", admis: false)),
                    GroupeContestations, "Validee", [])
                { Id = "C" + FormeLigne.Texte(r, "INSTN_ID_INSTN") }, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@pc", numero));
        }
        var instance = !instanceCrnpc ? ""
            : "LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_CRNPC = c.CRNPC_ID_CRNPC" + (instanceCrtra ? " LEFT JOIN v2.CREANCE_TRANSITOIRE AS t ON t.CRTRA_ID_CRTRA = i.INSTN_ID_CRTRA" : "");
        var colonnesInstance = instanceCrnpc
            ? "i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, (SELECT TOP (1) e.EVNPR_DATE FROM v2.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_INSTN = i.INSTN_ID_INSTN ORDER BY e.EVNPR_ID_EVNPR) AS EVNPR_DATE"
            : "CAST(NULL AS int) AS INSTN_ID_INSTN, CAST(NULL AS varchar(20)) AS INSTN_NUM_ROLE, CAST(NULL AS datetime) AS EVNPR_DATE";
        var horsContestations = instanceCrnpc && instanceCrtra ? "AND (i.INSTN_ID_CRTRA IS NULL OR ISNULL(t.CRTRA_CREANCE_IS_CONTESTE, 0) = 0)" : "";
        return await LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) c.CRNPC_ID_CRNPC, c.CRNPC_NUM_ORDRE, {colonnesInstance}, cr.CREPC_NOM, c.CRNPC_ADMIS_PRIVI_ECHU, c.CRNPC_ADMIS_PRIVI_NONECHU,
                   c.CRNPC_ADMIS_PRIVI_PROVISIONNEL, c.CRNPC_ADMIS_CHIRO_ECHU, c.CRNPC_ADMIS_CHIRO_NONECHU, c.CRNPC_ADMIS_CHIRO_PROVISIONNEL,
                   c.CRNPC_ADMIS_SUPER_PRIVI_ECHU, c.CRNPC_REJETE, COUNT(*) OVER () AS Total
            FROM v2.CREANCE_PC AS c INNER JOIN v2.CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC
            INNER JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = c.CRNPC_ID_PRCLL
            {instance}
            WHERE p.PRCLL_NUM_PC = @pc {horsContestations}
            ORDER BY c.CRNPC_ID_CRNPC
            """, r => new LigneLue(FormeLigne.Texte(r, "CREPC_NOM"),
                FormeLigne.Joindre($"créance n° {FormeLigne.Texte(r, "CRNPC_NUM_ORDRE")}",
                    FormeLigne.Texte(r, "INSTN_NUM_ROLE") is { Length: > 0 } role ? $"rôle {role}" : "sans instance",
                    FormeLigne.DateDe(r, "EVNPR_DATE") is { } depot ? $"dépôt du {FormeLigne.Date(depot)}" : null,
                    CreancesExpresso.Montants(r, "CRNPC_", "REJETE")),
                GroupeAdmises, "Validee", [])
            { Id = "A" + FormeLigne.Texte(r, "CRNPC_ID_CRNPC") }, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@pc", numero));
    }
}

/// <summary>
/// « Créances intégrées d'une PC » (PROC_CREANCESREEDIT) : « Générer les éditions » et « Supprimer » sur les créances cochées (frmCreancesReedit.frm).
///   - « GÉNÉRER LES ÉDITIONS » (cmdImprimer_Click :380-449) : admises, la date de dépôt saisie devient celle des évènements de leur instance
///     (« UPDATE EVENEMENT_PROCEDURE SET EVNPR_DATE = … WHERE EVNPR_ID_INSTN = … », :401-404), puis leurs avis d'admission (CLI_ED_ETCREA
///     .LancerEdition) -- par le socle, une demande par PC (CreancesPcV2.AvisAsync, lot 8) ; contestées, les éditions de leurs évènements
///     (LancerEditionContestations, …Debiteur, …LRAR) -- les éditions des évènements de l'instance (EditionsEvenement.CreerAsync, lot 20), sur la
///     demande de la contestation (celle de l'affaire de l'instance) ;
///   - « SUPPRIMER » (cmdSuppr_Click :513-734), après la question de RIG v2 (descripteur) : contestée, sa créance transitoire « Supprimée » ; puis
///     l'instance et ce qui en dépend (décision, dépôt, évènements, parties, appels, mots directeurs et leurs dates, destinataires lot 2, notes,
///     chefs de demande et leurs décisions, l'instance) ; admise, la créance PC et son créancier ; enfin le numéro de rôle (JRJC) et le numéro
///     de dépôt (JDOJC) rendus au compteur dans leur année (« Annulation adm créances »).
/// Un numéro qui ne se rend pas n'arrête pas la suppression : RIG v2 l'annonce (« Une erreur est survenue lors de la libération du n° de JC … »,
/// :679, :706) et continue ; la V3 aussi (le geste est écrit, en avertissement).
/// ÉCARTS NOMMÉS : RIG v2 restitue les numéros hors de sa transaction ; la V3 fait tout dans la transaction du geste. Le courriel de
/// restitution à la hotline judiciaire (EnvoyerMailJud :684, :711) n'est pas envoyé : la V3 n'appelle aucun service extérieur. Les imprimés LRAR
/// des contestations : les éditions de l'évènement portent la lettre recommandée de leur code (lot 20). Une table absente de la base est sautée.
/// </summary>
internal sealed class EcrivainCreancesIntegrees : IEcrivainEcran
{
    public string Procedure => "PROC_CREANCESREEDIT";
    public string Ecran => "Créances intégrées d'une PC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Editer = "Générer les éditions", Supprimer = "Supprimer", ParamDateDepot = "Date de dépôt";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom != Editer && nom != Supprimer) return IssueGeste.Refuser($"Geste « {nom} » inconnu des créances intégrées : « {Editer} » ou « {Supprimer} ».");
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Vous n'avez sélectionné aucune créance dans la liste.");
        var erreurs = new List<ChampEnErreur>();
        var admises = new List<(string Cle, int Creance)>();
        var contestees = new List<(string Cle, int Instance)>();
        foreach (var cle in geste.Demande.Ids.Distinct())
        {
            var id = cle.Length > 1 && int.TryParse(cle.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
            if (id > 0 && cle[0] == 'A') admises.Add((cle, id));
            else if (id > 0 && cle[0] == 'C') contestees.Add((cle, id));
            else erreurs.Add(IssueGeste.Ligne(cle, "Cette ligne ne désigne pas une créance intégrée : relisez la liste."));
        }
        return nom == Editer ? await EditerAsync(geste, admises, contestees, erreurs, ct) : await SupprimerAsync(geste, admises, contestees, erreurs, ct);
    }

    private static async Task<IssueGeste> EditerAsync(GesteEnCours geste, List<(string Cle, int Creance)> admises, List<(string Cle, int Instance)> contestees,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var texteDate = geste.Demande.Valeurs.GetValueOrDefault(ParamDateDepot)?.Trim() ?? "";
        DateTime? depot = null;
        if (texteDate.Length > 0 && (depot = CreationV2.Date(texteDate) ?? CriteresConsultation.Date(texteDate)) is null)
            return IssueGeste.Refuser("La date saisie ne semble pas être valide.", [new ChampEnErreur(ParamDateDepot, "La date saisie ne semble pas être valide.")]);
        var traces = new List<TraceGeste>();
        var demandes = new List<int>();
        var faits = new List<string>();
        var faites = new List<string>();
        var avis = new List<(CreancesPcV2.Transitoire T, CreancesPcV2.CreanceIntegree C)>();
        var instanceCrnpc = await DemandeClotureeV2.ColonneAsync(geste, "v2.INSTANCE", "INSTN_ID_CRNPC", ct);
        foreach (var (cle, creance) in admises)
        {
            int idCreancier, idPc, ordre;
            string nomCreancier, numPc;
            int? instance;
            await using (var r = await geste.LireAsync($"""
                SELECT c.CRNPC_ID_CREPC, c.CRNPC_ID_PRCLL, c.CRNPC_NUM_ORDRE, ISNULL(cr.CREPC_NOM, '') AS Nom, p.PRCLL_NUM_PC,
                       {(instanceCrnpc ? "(SELECT TOP (1) i.INSTN_ID_INSTN FROM v2.INSTANCE AS i WHERE i.INSTN_ID_CRNPC = c.CRNPC_ID_CRNPC)" : "CAST(NULL AS int)")} AS Instance
                FROM v2.CREANCE_PC AS c INNER JOIN v2.CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC
                INNER JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = c.CRNPC_ID_PRCLL WHERE c.CRNPC_ID_CRNPC = @c
                """, ct, new SqlParameter("@c", creance)))
            {
                if (!await r.ReadAsync(ct)) { erreurs.Add(IssueGeste.Ligne(cle, "Cette créance n'existe plus : relisez la liste.")); continue; }
                idCreancier = r.GetInt32(0);
                idPc = r.GetInt32(1);
                ordre = Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture);
                nomCreancier = FormeLigne.Texte(r, "Nom");
                numPc = FormeLigne.Texte(r, "PRCLL_NUM_PC");
                instance = CriteresConsultation.EntierDe(r, "Instance");
            }
            if (depot is { } d && instance is { } i)
            {
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_DATE = @d WHERE EVNPR_ID_INSTN = @i", ct, new SqlParameter("@d", d.Date), new SqlParameter("@i", i));
                traces.Add(new TraceGeste("affaire", $"les évènements de l'instance de la créance n° {ordre} ({nomCreancier})", i.ToString(CultureInfo.InvariantCulture), "a modifie",
                    null, new { DateDepot = d.Date }));
            }
            // CreancesPcV2.AvisAsync ne lit de la transitoire que le nom du créancier, et de la créance ses identifiants et sa PC.
            avis.Add((new CreancesPcV2.Transitoire(0, numPc, nomCreancier, null, null, null, null, null, false, false, "1", null,
                          new Dictionary<string, decimal?>(), new Dictionary<string, decimal?>(), null, null),
                      new CreancesPcV2.CreanceIntegree(creance, ordre, idCreancier, idPc, numPc, new CreationV2.DemandeCreee(0, "", 0))));
            faites.Add(cle);
        }
        foreach (var parPc in avis.GroupBy(a => a.C.IdPc))
        {
            var (poses, refus) = await CreancesPcV2.AvisAsync(geste, [.. parPc], ct);
            if (refus is not null) return IssueGeste.Refuser(refus);
            if (poses is null) continue;
            traces.Add(CreancesExpresso.TraceAvis(poses));
            demandes.Add(poses.Demande.Id);
            faits.Add($"PC {poses.NumPc} : {poses.Editions - 1} avis d'admission et le bordereau (demande {poses.Demande.Numero})");
        }
        var demandesContestees = new List<int>();
        foreach (var (cle, instance) in contestees)
        {
            // La demande de la contestation : celle de l'affaire de son instance (ContestationsCreancesV2.EcrireAsync crée l'instance sur l'affaire de sa demande).
            int? idDemande = null;
            string numeroDemande = "", role = "";
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, i.INSTN_NUM_ROLE FROM v2.INSTANCE AS i
                LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_AFFRE = i.INSTN_ID_AFFRE WHERE i.INSTN_ID_INSTN = @i ORDER BY d.DMND_ID_DMND DESC
                """, ct, new SqlParameter("@i", instance)))
                if (await r.ReadAsync(ct))
                {
                    idDemande = CriteresConsultation.EntierDe(r, "DMND_ID_DMND");
                    numeroDemande = FormeLigne.Texte(r, "DMND_NUM_DEMANDE");
                    role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
                }
            if (idDemande is null) { erreurs.Add(IssueGeste.Ligne(cle, "Cette contestation n'a plus de demande à laquelle rattacher ses éditions : relisez la liste.")); continue; }
            var evenements = new List<int>();
            await using (var r = await geste.LireAsync("SELECT EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i ORDER BY EVNPR_ID_EVNPR", ct, new SqlParameter("@i", instance)))
                while (await r.ReadAsync(ct)) evenements.Add(r.GetInt32(0));
            var editions = 0;
            foreach (var evenement in evenements) editions += (await EditionsEvenement.CreerAsync(geste, idDemande.Value, numeroDemande, evenement, ct)).Editions.Count;
            traces.Add(new TraceGeste("demande", $"les éditions de la contestation {role}", idDemande.Value.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Instance = instance, Evenements = evenements.Count, Editions = editions }));
            demandes.Add(idDemande.Value);
            demandesContestees.Add(idDemande.Value);
            faits.Add($"contestation {role} : {editions} édition{(editions > 1 ? "s" : "")} de ses {evenements.Count} évènement{(evenements.Count > 1 ? "s" : "")}");
            faites.Add(cle);
        }
        if (faites.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} créances refusées, en rouge : rien n'est édité.", erreurs);
        if (demandesContestees.Count > 0 && await ListeCreancesContestees.PoserAsync(geste, demandesContestees, [.. contestees.Where(c => faites.Contains(c.Cle)).Select(c => c.Instance)], ct) is var (listes, sansListe))
        {
            if (listes > 0) faits.Add($"la liste des contestations jointe à la convocation du débiteur");
            else if (sansListe is not null) faits.Add($"sans la liste des contestations : {sansListe}");
        }
        return new IssueGeste.Fait($"Éditions générées : {string.Join(" ; ", faits)}.", [.. traces], [.. faites])
        {
            Erreurs = [.. erreurs],
            Editions = await EditionsV2.DuGesteAsync(geste, [.. demandes], ct),
        };
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, List<(string Cle, int Creance)> admises, List<(string Cle, int Instance)> contestees,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var instanceCrnpc = await DemandeClotureeV2.ColonneAsync(geste, "v2.INSTANCE", "INSTN_ID_CRNPC", ct);
        var instanceCrtra = await DemandeClotureeV2.ColonneAsync(geste, "v2.INSTANCE", "INSTN_ID_CRTRA", ct);
        var aSupprimer = new List<(string Cle, int? Creance, int? Creancier, int? Instance, int? Transitoire, string Role, string Nom)>();
        foreach (var (cle, creance) in admises)
        {
            await using var r = await geste.LireAsync($"""
                SELECT c.CRNPC_ID_CREPC, ISNULL(cr.CREPC_NOM, '') AS Nom, {(instanceCrnpc ? "i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE" : "CAST(NULL AS int) AS INSTN_ID_INSTN, CAST(NULL AS varchar(20)) AS INSTN_NUM_ROLE")}
                FROM v2.CREANCE_PC AS c LEFT JOIN v2.CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC
                {(instanceCrnpc ? "LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_CRNPC = c.CRNPC_ID_CRNPC" : "")} WHERE c.CRNPC_ID_CRNPC = @c
                """, ct, new SqlParameter("@c", creance));
            if (!await r.ReadAsync(ct)) { erreurs.Add(IssueGeste.Ligne(cle, "Cette créance n'existe plus : relisez la liste.")); continue; }
            aSupprimer.Add((cle, creance, CriteresConsultation.EntierDe(r, "CRNPC_ID_CREPC"), CriteresConsultation.EntierDe(r, "INSTN_ID_INSTN"), null,
                FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "Nom")));
        }
        foreach (var (cle, instance) in contestees)
        {
            await using var r = await geste.LireAsync($"""
                SELECT i.INSTN_NUM_ROLE, {(instanceCrtra ? "i.INSTN_ID_CRTRA, ISNULL(t.CRTRA_NOM_CR, '') AS Nom" : "CAST(NULL AS int) AS INSTN_ID_CRTRA, '' AS Nom")} FROM v2.INSTANCE AS i
                {(instanceCrtra ? "LEFT JOIN v2.CREANCE_TRANSITOIRE AS t ON t.CRTRA_ID_CRTRA = i.INSTN_ID_CRTRA" : "")} WHERE i.INSTN_ID_INSTN = @i
                """, ct, new SqlParameter("@i", instance));
            if (!await r.ReadAsync(ct)) { erreurs.Add(IssueGeste.Ligne(cle, "Cette contestation n'existe plus : relisez la liste.")); continue; }
            aSupprimer.Add((cle, null, null, instance, CriteresConsultation.EntierDe(r, "INSTN_ID_CRTRA"), FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "Nom")));
        }
        if (aSupprimer.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} créances refusées, en rouge : rien n'est supprimé.", erreurs);

        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        var avertissements = new List<string>();
        foreach (var (cle, creance, creancier, instance, transitoire, role, nomCreancier) in aSupprimer)
        {
            // 1 - le dépôt de l'instance (:576-589) ; 2 - les suppressions (:592-660).
            int? idDepot = null;
            var numDepot = "";
            if (instance is { } inst && await DemandeClotureeV2.TableAsync(geste, "v2.DEPOT_PC", ct))
                await using (var r = await geste.LireAsync("""
                    SELECT TOP (1) d.DPTPC_ID_DPTPC, d.DPTPC_NUM_DEPOT FROM v2.EVENEMENT_PROCEDURE AS e INNER JOIN v2.DEPOT_PC AS d ON e.EVNPR_ID_EVNPR = d.DPTPC_ID_EVNPR
                    WHERE e.EVNPR_ID_INSTN = @i
                    """, ct, new SqlParameter("@i", inst)))
                    if (await r.ReadAsync(ct)) { idDepot = r.GetInt32(0); numDepot = FormeLigne.Texte(r, "DPTPC_NUM_DEPOT"); }
            if (transitoire is { } idTransitoire)
                await geste.EcrireAsync("UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_NATURE_ERREUR = 'Supprimée' WHERE CRTRA_ID_CRTRA = @t", ct, new SqlParameter("@t", idTransitoire));
            if (instance is { } i)
            {
                await geste.EcrireAsync("DELETE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i", ct, new SqlParameter("@i", i));
                if (idDepot is { } dep) await geste.EcrireAsync("DELETE FROM v2.DEPOT_PC WHERE DPTPC_ID_DPTPC = @d", ct, new SqlParameter("@d", dep));
                await geste.EcrireAsync("DELETE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i", ct, new SqlParameter("@i", i));
                await geste.EcrireAsync("DELETE FROM v2.PARTIE WHERE PRT_ID_INSTN = @i", ct, new SqlParameter("@i", i));
                foreach (var (table, sql) in Dependances)
                    if (await DemandeClotureeV2.TableAsync(geste, table, ct)) await geste.EcrireAsync(sql, ct, new SqlParameter("@i", i));
                await geste.EcrireAsync("DELETE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", i));
            }
            if (creance is { } c)
            {
                await geste.EcrireAsync("DELETE FROM v2.CREANCE_PC WHERE CRNPC_ID_CRNPC = @c", ct, new SqlParameter("@c", c));
                if (creancier is { } cr) await geste.EcrireAsync("DELETE FROM v2.CREANCIER_PC WHERE CREPC_ID_CREPC = @c", ct, new SqlParameter("@c", cr));
            }
            // 3 - le numéro de rôle (JRJC) et 4 - le numéro de dépôt (JDOJC), rendus dans leur année (:663-717). Un numéro qui ne se rend pas
            // n'arrête pas la suppression : RIG v2 l'annonce (« Une erreur est survenue lors de la libération du n° de JC … ») et continue.
            if (instance is not null && role.Length >= 4)
            {
                var annee = int.TryParse(role.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : geste.Maintenant.Year;
                var rendu = await geste.RestituerNumeroAsync(new DemandeRestitution("JRJC", role, "Annulation adm créances", annee), ct);
                if (rendu.Code < 0) avertissements.Add($"Une erreur est survenue lors de la libération du n° de JC {role} (code {rendu.Code}). Veuillez contacter un administrateur AMITEL.");
                if (numDepot.Length >= 7)
                {
                    var anneeDepot = int.TryParse(numDepot.AsSpan(3, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var ad) ? ad : annee;
                    var renduDepot = await geste.RestituerNumeroAsync(new DemandeRestitution("JDOJC", numDepot, "Annulation adm créances", anneeDepot), ct);
                    if (renduDepot.Code < 0)
                        avertissements.Add($"Une erreur est survenue lors de la libération du n° de dépot {numDepot} (code {renduDepot.Code}). Veuillez contacter un administrateur AMITEL.");
                }
            }
            traces.Add(new TraceGeste("affaire", creance is not null ? $"la créance PC de {nomCreancier}" : $"la contestation {role} de {nomCreancier}",
                (creance ?? instance ?? 0).ToString(CultureInfo.InvariantCulture), "a supprime",
                new { Creance = creance, Creancier = creancier, Instance = instance, Role = role, Depot = numDepot, Transitoire = transitoire }, null));
            faits.Add(creance is not null ? $"créance de {nomCreancier}" + (role.Length > 0 ? $" (rôle {role} rendu)" : "") : $"contestation {role} de {nomCreancier} (rôle rendu)");
        }
        var n = aSupprimer.Count;
        return new IssueGeste.Fait($"{n} créance{(n > 1 ? "s supprimées" : " supprimée")} : {string.Join(" ; ", faits)}." +
                                   (avertissements.Count > 0 ? " " + string.Join(" ", avertissements) : ""), [.. traces], [.. aSupprimer.Select(x => x.Cle)])
            { Erreurs = [.. erreurs], Avertissement = avertissements.Count > 0 };
    }

    /// <summary>Ce qui dépend d'une instance et que RIG v2 supprime avec elle (:614-648), quand la table existe dans la base.</summary>
    private static readonly (string Table, string Sql)[] Dependances =
    [
        ("pcol.AppelAffaire", "DELETE FROM pcol.AppelAffaire WHERE IdInstance = @i"),
        ("v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE", "DELETE FROM v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE WHERE MDAUD_ID_MDPCI IN (SELECT MDPCI_ID_MDPCI FROM v2.RIG_MOTS_DIRECTEUR_PCINST WHERE MDPCI_ID_INSTN = @i)"),
        ("v2.RIG_MOTS_DIRECTEUR_PCINST", "DELETE FROM v2.RIG_MOTS_DIRECTEUR_PCINST WHERE MDPCI_ID_INSTN = @i"),
        ("v2.DESTINATAIRES_EDITIONS_LOT2", "DELETE FROM v2.DESTINATAIRES_EDITIONS_LOT2 WHERE DESED_ID_INSTN = @i"),
        ("v2.NOTE_PROCEDURE", "DELETE FROM v2.NOTE_PROCEDURE WHERE NTPRC_ID_INSTN = @i"),
        ("v2.CHEF_DECISION", "DELETE FROM v2.CHEF_DECISION WHERE CHDCS_ID_CHFDM IN (SELECT CHFDM_ID_CHFDM FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @i)"),
        ("v2.CHEF_DEMANDE", "DELETE FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @i"),
    ];
}
