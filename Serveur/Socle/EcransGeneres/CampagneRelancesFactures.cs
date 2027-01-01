using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LA CAMPAGNE DE RELANCE DES FACTURES IMPAYEES, comme RIG v2 2026.6.6 (PROC_FIMP ; lot 25 du plan-30d57fd7, 01/01/2027). Elle remplace la lettre du VB6
// (une edition RELFACIMP par client, lot 40 du plan-0b5d53ce) : RIG v2 n'ecrit plus cette edition depuis novembre 2026.
//   - UNE demande FIMP par campagne, sans nom ni affaire, validee (Editions/ProducteurLettresEdition.cs) ; par facture, dans cet ordre : la lettre,
//     « Facture impayee N » si FIMP_JOINDRE_FACTURE, puis les factures de frais annoncees par la lettre ;
//   - les frais (Metier/FraisDeRelance.cs) : le titre « 26-TFREL<niveau> » s'il est coche dans FIMP_ARTICLES_TITRES_RELANCE, facture a part dans
//     l'affaire et au client de la facture ; jamais deux fois (FIMP_FRAIS_RELANCE_FREQUENCE : par relance, ou par facture) ; les frais des relances
//     precedentes encore dus sont annonces pour leur reste ;
//   - l'historique (DataAccess/HistoriqueRelances.cs) : une ligne de fac.RelanceFacture par lettre, etat « A » (active) ; l'abaissement les passe a
//     « N » (annulee) et fait l'avoir de leurs frais (Etapes/OPE_RESULTATS.cs, ProposerLAvoirDesFrais) ;
//   - le passage en perte (Metier/PassageEnPerte.cs) : un encaissement du reste du de chaque facture, ventile sur son affaire et son client.
// Tout est dans la transaction du geste : un refus en cours de route n'ecrit rien (RIG v2 rattrape facture par facture).
// L'envoi par courriel : RelancesParCourriel.cs. NON PORTE, nomme : le destinataire de substitution.
// ============================================================

internal static partial class CampagneRelancesFactures
{
    internal const string Groupe = "RelanceFacture", Imprimante = "Production", PrefixeFrais = "Frais de relance", PrefixeAvoir = "Avoir de la facture N° ";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>« Frais de relance 2 - facture N », ou l'ancien « Frais de relance - facture N » sans niveau (FraisDeRelance.cs).</summary>
    [GeneratedRegex(@"^Frais de relance(?: (\d+))? - facture (.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MotifFrais();

    internal static string Ordinal(int niveau) => niveau == 1 ? "1re" : niveau.ToString(Inv) + "e";

    /// <summary>La demande RETENUE d'une facture, celle de la liste (LecteurRelancesFactures.DemandeRetenue).</summary>
    private static readonly string DemandeRetenue = $"CROSS APPLY {LecteurRelancesFactures.DemandeRetenue("f.NumeroDemande")} AS d";

    /// <summary>Deux campagnes (ou deux passages en perte) ne se croisent pas (VerrouApplicatif.cs) ; faux : un autre agent en a une en cours.</summary>
    internal static async Task<bool> VerrouAsync(GesteEnCours geste, string nom, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @r int;
            EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
            SELECT @r;
            """, geste.Base, geste.Transaction);
        cmd.Parameters.AddWithValue("@res", "rigv3:fimp:" + nom);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), Inv) >= 0;
    }

    internal const string CampagneEnCours = "Une autre relance est en cours sur ce greffe : attendez sa fin, puis recommencez.";

    // ---- Les frais. ----

    /// <summary>Une facture a relancer.</summary>
    internal sealed record ARelancer(string Numero, int Affaire, int IdClient, int Niveau, decimal RestantDu)
    {
        internal int NiveauAtteint => Math.Min(Niveau + 1, 3);
    }

    /// <summary>Une facture de frais annoncee par la lettre : son niveau et ce qui en reste du. <paramref name="DeCetteRelance"/> : celle que porte l'historique.</summary>
    internal sealed record Frais(string Numero, int Niveau, decimal Du, bool DeCetteRelance);

    /// <summary>Les articles titres coches, par niveau, a la correspondance du jour ; un titre sans tarif ne facture rien (ResoudreLesArticles), ni la
    /// frequence « JAMAIS », qui est aussi celle d'un greffe sans reglage (OPE_ETATS.cs, FraisDemandes).</summary>
    internal static async Task<Dictionary<int, string>> TitresAsync(GesteEnCours geste, string? frequence, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(frequence) || string.Equals(frequence, "JAMAIS", StringComparison.OrdinalIgnoreCase)) return [];
        var coches = (await FacturationV2.ReglageAsync(geste, "FIMP_ARTICLES_TITRES_RELANCE", ct) ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var titres = new Dictionary<int, string>();
        for (var niveau = 1; niveau <= 3; niveau++)
        {
            var titre = $"26-TFREL{niveau}";
            if (!coches.Contains(titre) || await FacturationV2.CorrespondanceAsync(geste, titre, geste.Maintenant, ct) is not { Length: > 0 } code) continue;
            await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM fac.Article WHERE CodeArticle = @c AND Statut = 'A' AND DateApplication <= @le", ct,
                new SqlParameter("@c", code), new SqlParameter("@le", geste.Maintenant));
            if (await r.ReadAsync(ct)) titres[niveau] = code;
        }
        return titres;
    }

    /// <summary>La facture est elle-meme une facture de frais : elle se relance sans frais.</summary>
    private static async Task<bool> EstUneFactureDeFraisAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(
            "SELECT TOP (1) 1 FROM fac.LigneFacture WHERE NumeroFacture = @n AND (CodeArticle LIKE '[0-9][0-9]-TFREL[0-9]' OR Commentaire LIKE 'Frais de relance%- facture %')",
            ct, new SqlParameter("@n", numero));
        return await r.ReadAsync(ct);
    }

    /// <summary>Les frais deja factures pour cette facture (RequeteFraisDeRelance) : sa facture de frais non avoiree, ou null. <paramref name="parRelance"/> : ceux de
    /// ce niveau seul ; un ancien commentaire sans niveau ne compte pas alors.</summary>
    private static async Task<string?> DejaFacturesAsync(GesteEnCours geste, ARelancer f, bool parRelance, CancellationToken ct)
    {
        var frais = new List<string>();
        var avoirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await geste.LireAsync($"""
            SELECT DISTINCT Commentaire, NumeroFacture FROM fac.LigneFacture
            WHERE IdAffaire = @a AND NumeroFacture IS NOT NULL AND (Commentaire LIKE '{PrefixeFrais}%' OR Commentaire LIKE N'{PrefixeAvoir}%')
            """, ct, new SqlParameter("@a", f.Affaire));
        while (await r.ReadAsync(ct))
        {
            var commentaire = r.GetString(0).Trim();
            if (commentaire.StartsWith(PrefixeAvoir, StringComparison.OrdinalIgnoreCase)) { avoirs.Add(commentaire[PrefixeAvoir.Length..].Trim()); continue; }
            var m = MotifFrais().Match(commentaire);
            if (!m.Success || !string.Equals(m.Groups[2].Value.Trim(), f.Numero, StringComparison.OrdinalIgnoreCase)) continue;
            if (parRelance && (!m.Groups[1].Success || m.Groups[1].Value != f.NiveauAtteint.ToString(Inv))) continue;
            frais.Add(r.GetString(1).Trim());
        }
        return frais.Find(n => !avoirs.Contains(n));
    }

    /// <summary>Ce qui reste du de factures de frais, et leurs ventilations (RequeteFraisEncaisses) : les reglements du couple affaire / client, moins ses factures
    /// anterieures, puis elle.</summary>
    internal static async Task<(decimal Montant, decimal Du, bool Ventilee)> ResteDesFraisAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT f.MontantTtc,
                   (SELECT ISNULL(SUM(v.Montant), 0) FROM fac.Ventilation AS v WHERE v.IdAffaire = d.IdAffaire AND v.IdClient = f.IdClient)
                   - (SELECT ISNULL(SUM(a.MontantTtc), 0) FROM fac.Facture AS a
                      WHERE a.IdClient = f.IdClient AND a.NumeroDemande IN (SELECT dd.NumeroDemande FROM rcs.Demande AS dd WHERE dd.IdAffaire = d.IdAffaire)
                        AND (a.DateFacture < f.DateFacture OR a.DateFacture = f.DateFacture AND a.NumeroFacture < f.NumeroFacture))
                   - f.MontantTtc AS Reste,
                   (SELECT COUNT(*) FROM fac.Ventilation AS v WHERE v.IdAffaire = d.IdAffaire AND v.IdClient = f.IdClient) AS Ventilations
            FROM fac.Facture AS f {DemandeRetenue} WHERE f.NumeroFacture = @n
            """, ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return (0m, 0m, false);
        var montant = r.GetDecimal(0);
        return (montant, Math.Min(montant, Math.Max(0m, -r.GetDecimal(1))), r.GetInt32(2) > 0);
    }

    /// <summary>Les frais des relances precedentes encore dus (FraisPrecedentsDus), le plus bas niveau qui les a factures, sans ceux qu'un avoir annule.</summary>
    private static async Task<List<Frais>> PrecedentsAsync(GesteEnCours geste, ARelancer f, CancellationToken ct)
    {
        var lus = new List<(string Numero, int Niveau)>();
        await using (var r = await geste.LireAsync($"""
            SELECT h.NumeroFactureFrais, MIN(h.Niveau) FROM fac.RelanceFacture AS h JOIN fac.Facture AS f ON f.NumeroFacture = h.NumeroFactureFrais {DemandeRetenue}
            WHERE h.NumeroFacture = @n AND h.NumeroAvoir IS NULL AND f.MontantTtc > 0
              AND NOT EXISTS (SELECT 1 FROM fac.LigneFacture AS l WHERE l.IdAffaire = d.IdAffaire AND l.Commentaire = N'{PrefixeAvoir}' + f.NumeroFacture)
            GROUP BY h.NumeroFactureFrais ORDER BY MIN(h.Niveau), h.NumeroFactureFrais
            """, ct, new SqlParameter("@n", f.Numero)))
            while (await r.ReadAsync(ct)) lus.Add((r.GetString(0).Trim(), Convert.ToInt32(r.GetValue(1), Inv)));
        var dus = new List<Frais>();
        foreach (var (numero, niveau) in lus)
            if ((await ResteDesFraisAsync(geste, numero, ct)).Du is > 0m and var du) dus.Add(new Frais(numero, niveau, du, false));
        return dus;
    }

    /// <summary>
    /// Les frais annonces par la lettre de <paramref name="f"/> : ceux de cette relance (factures ici, ou deja factures), puis les precedents encore dus. Un refus
    /// avant toute ecriture ne vaut que pour cette facture (<c>Refus</c>) ; une facture de frais refusee apres la creation de sa demande annule tout le geste
    /// (<c>Arret</c>).
    /// </summary>
    internal static async Task<(List<Frais> Frais, string? Refus, string? Arret, TraceGeste? Trace)> FraisAsync(GesteEnCours geste, ARelancer f,
        IReadOnlyDictionary<int, string> titres, bool parRelance, bool parCourriel, CancellationToken ct)
    {
        if (await EstUneFactureDeFraisAsync(geste, f.Numero, ct)) return ([], null, null, null);
        var precedents = await PrecedentsAsync(geste, f, ct);
        if (!titres.TryGetValue(f.NiveauAtteint, out var code)) return (precedents, null, null, null);
        // fix-ok: le titre des frais, sans prix, garde son taux de TVA (1 867 lignes TFREL sur 1 869 a 20 % dans RIG_DEV, 01/01/2027), contrairement aux titres du tableau de facturation.
        var article = new FacturationV2.ArticleDemande(code, 1, $"{PrefixeFrais} {f.NiveauAtteint} - facture {f.Numero}") { TauxGarde = true };
        if (parCourriel) article = await SansCourrierAsync(geste, article, ct);
        if (article is null) return (precedents, null, null, null);
        if (await DejaFacturesAsync(geste, f, parRelance, ct) is { } deja)
        {
            precedents.RemoveAll(p => string.Equals(p.Numero, deja, StringComparison.OrdinalIgnoreCase));
            return (await ResteDesFraisAsync(geste, deja, ct)).Du is > 0m and var du
                ? ([new Frais(deja, f.NiveauAtteint, du, true), .. precedents], null, null, null)
                : (precedents, null, null, null);
        }
        if (await ClientAsync(geste, f.IdClient, ct) is not { } client) return ([], "Le client de cette facture est introuvable : ses frais de relance ne peuvent pas être facturés.", null, null);
        var (p, refus) = await FacturationV2.PreparerAsync(geste, null, "FIMP", [article], geste.Maintenant,
            inpi: false, ct, clientPropose: client);
        if (p is null) return ([], "Les frais de relance ne peuvent pas être facturés : " + (refus as IssueGeste.Refus)?.Motif, null, null);
        var (demande, refusDemande) = await DemandeClotureeV2.EcrireAsync(geste, "FIMP", "Frais de relance de la facture N° " + f.Numero, f.Affaire, ct, etat: "V");
        if (demande is null) return ([], null, refusDemande ?? "La demande des frais de relance n'a pas pu être écrite.", null);
        await GestesGestionCommerciale.EcrireLignesTarifeesAsync(geste, p.Lignes, f.Affaire, demande.Numero, f.IdClient, ct);
        var (facture, refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, demande.Numero, ct, seulementLaDemande: true);
        if (facture is null) return ([], null, refusFacture ?? "La facture des frais de relance n'a pas pu être écrite.", null);
        var destinataire = await DemandeClotureeV2.TableAsync(geste, "v2.INFO_DESTINATAIRE", ct)
            ? await GestesGestionCommerciale.DestinataireFactureAsync(geste, f.IdClient, geste.Maintenant, ct) : null;
        if (await DemandeClotureeV2.TableAsync(geste, "v2.LIGNE_EDITION", ct))
            await GestesGestionCommerciale.LigneEditionFactureAsync(geste, demande.Id, destinataire, ct, new Dictionary<string, object?> { ["LGEDT_DESTINATION_PHYSIQUE"] = Imprimante });
        return ([new Frais(facture.Numero, f.NiveauAtteint, facture.Ttc, true), .. precedents], null, null, EcritureFactures.Trace(facture));
    }

    /// <summary>Le client de la facture, en sommeil compris : c'est lui qui recoit la lettre (FraisDeRelance.Facturer, Client.GetClient).</summary>
    private static async Task<FacturationV2.ClientChoisi?> ClientAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(RTRIM(Abrege), ''), RTRIM(Type), ISNULL(RTRIM(Civilite), ''), ISNULL(RTRIM(Nom), ''), RTRIM(Prenom), EstComptePc FROM fac.ClientNomme WHERE Id = @id
            """, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct)
            ? new FacturationV2.ClientChoisi(id, r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), null, r.GetBoolean(5))
            : null;
    }

    // ---- Les documents. ----

    /// <summary>Une edition de la campagne, son PDF deja range, prete a imprimer (RIG v2 : EMISSION_SIMPLE, groupe « RelanceFacture », imprimante « Production »).</summary>
    internal static async Task<int> DeposerAsync(GesteEnCours geste, int idDemande, string libelle, string lesNumeros, byte[] pdf, string destinataire, string blocAdresse,
        int? idDestinataire, CancellationToken ct)
        => await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle, null, null, null, Imprimante, ct,
            new Dictionary<string, object?>
            {
                ["DMNED_PHASE_TRAITEMENT"] = "G", ["DMNED_NUM_GROUPE"] = Groupe, ["DMNED_LES_NUMEROS"] = lesNumeros,
                ["DMNED_NUM_DOCUMENT_EDITION"] = await EditionsV2.RangerPdfAsync(geste, pdf, ct), ["DMNED_IMPRESSION"] = true,
                ["DMNED_DESIGNATION_DESTINATAIRE"] = destinataire, ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = blocAdresse, ["DMNED_ID_INFDS"] = idDestinataire,
            });

    /// <summary>Le PDF d'une facture, tel que la V3 l'edite ; ou ce qui lui manque.</summary>
    internal static async Task<(byte[]? Pdf, string? Manque)> PdfFactureAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        var flux = await Facture.FluxAsync(new Facture.Lecture(geste.Base, geste.Transaction), numero, null, geste.Maintenant, ct);
        return flux.Document is null ? (null, flux.Manque)
            : (Facture.Pdf(flux.Document, await Facture.NomGreffeAsync(geste.Base, ct, geste.Transaction), null), null);
    }

    // ---- L'historique. ----

    /// <summary>Annule les relances actives de niveau <paramref name="depuis"/> ou plus (HistoriqueRelances.Annuler) ; rend celles qui ont facture des frais.</summary>
    internal static async Task<List<(int Id, string Facture, string Frais)>> AnnulerAsync(GesteEnCours geste, string numero, int depuis, CancellationToken ct)
    {
        var compte = await DemandesRcs.CompteAsync(geste, ct);
        var annulees = new List<(int, string, string)>();
        await using (var r = await geste.LireAsync("""
            SELECT Id, ISNULL(RTRIM(NumeroFactureFrais), '') FROM fac.RelanceFacture WITH (UPDLOCK) WHERE NumeroFacture = @n AND Etat = 'A' AND Niveau >= @niv ORDER BY Id
            """, ct, new SqlParameter("@n", numero), new SqlParameter("@niv", depuis)))
            while (await r.ReadAsync(ct)) annulees.Add((r.GetInt32(0), numero, r.GetString(1)));
        if (annulees.Count > 0)
            await geste.EcrireAsync("""
                UPDATE fac.RelanceFacture SET Etat = 'N', AnnuleeLe = @le, IdCompteAnnulation = @qui WHERE NumeroFacture = @n AND Etat = 'A' AND Niveau >= @niv
                """, ct, new SqlParameter("@le", geste.Maintenant), new SqlParameter("@qui", (object?)compte ?? DBNull.Value), new SqlParameter("@n", numero),
                new SqlParameter("@niv", depuis));
        return [.. annulees.Where(a => a.Item3.Length > 0)];
    }

    /// <summary>
    /// L'avoir des frais des relances annulees, un par facture de frais (ProposerLAvoirDesFrais) : aucun si une relance active la porte encore, si elle a deja un
    /// avoir, ou si elle est encaissee. Rend les phrases du compte rendu et les traces ; <c>Arret</c> : un avoir commence n'a pas pu finir, tout le geste s'annule.
    /// </summary>
    internal static async Task<(List<string> Lignes, List<TraceGeste> Traces, string? Arret)> AvoirsDesFraisAsync(GesteEnCours geste,
        IReadOnlyList<(int Id, string Facture, string Frais)> annulees, CancellationToken ct)
    {
        List<string> lignes = [], tropPercus = [];
        List<TraceGeste> traces = [];
        var aFaire = new List<(int Id, string Frais, bool EnPartie)>();
        int portes = 0, encaisses = 0;
        foreach (var a in annulees.DistinctBy(x => x.Frais, StringComparer.OrdinalIgnoreCase))
        {
            await using (var r = await geste.LireAsync($"""
                SELECT TOP (1) 1 WHERE EXISTS (SELECT 1 FROM fac.RelanceFacture WHERE NumeroFactureFrais = @f AND (Etat = 'A' OR NumeroAvoir IS NOT NULL))
                    OR EXISTS (SELECT 1 FROM fac.Facture AS f {DemandeRetenue} JOIN fac.LigneFacture AS l ON l.IdAffaire = d.IdAffaire
                               WHERE f.NumeroFacture = @f AND l.Commentaire = N'{PrefixeAvoir}' + f.NumeroFacture)
                """, ct, new SqlParameter("@f", a.Frais)))
                if (await r.ReadAsync(ct)) { portes++; continue; }
            var (montant, du, ventilee) = await ResteDesFraisAsync(geste, a.Frais, ct);
            if (ventilee && du <= 0m) { encaisses++; continue; }
            aFaire.Add((a.Id, a.Frais, ventilee && du < montant));
        }
        static string S(int n) => n > 1 ? "s" : "";
        if (portes > 0) lignes.Add($"{portes} facture{S(portes)} de frais restent dues par une relance précédente ou ont déjà un avoir : aucun avoir n'est créé sur ces frais.");
        if (encaisses > 0) lignes.Add($"{encaisses} relance{S(encaisses)} annulée{S(encaisses)} ont des frais déjà encaissés : aucun avoir n'est créé sur ces frais.");
        if (aFaire.Count == 0) return (lignes, traces, null);
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, "EXPAVOIR", ct))
        {
            lignes.Add($"{aFaire.Count} facture{S(aFaire.Count)} de frais de relance restent dues : vous n'avez pas les droits pour faire un avoir.");
            return (lignes, traces, null);
        }
        var creees = new List<string>();
        foreach (var (id, frais, enPartie) in aFaire)
        {
            var (avoir, refus, arret) = await GestesGestionCommerciale.AvoirDUneFactureAsync(geste, frais, ct);
            if (arret is not null) return (lignes, traces, arret);
            if (avoir is null) { lignes.Add($"L'avoir des frais {frais} n'a pas pu être créé : {refus}"); continue; }
            await geste.EcrireAsync("UPDATE fac.RelanceFacture SET NumeroAvoir = @v WHERE Id = @id", ct, new SqlParameter("@v", avoir.Numero), new SqlParameter("@id", id));
            creees.Add(avoir.Numero);
            traces.Add(EcritureFactures.Trace(avoir));
            if (enPartie) tropPercus.Add(frais);
        }
        if (tropPercus.Count > 0)
            lignes.Add($"Frais déjà payés en partie : {string.Join(", ", tropPercus)}. Ce que le client a payé devient un trop-perçu à rembourser ou à réaffecter.");
        if (creees.Count > 0) lignes.Add($"{creees.Count} avoir{S(creees.Count)} créé{S(creees.Count)} sur les frais de relance : {string.Join(", ", creees)}.");
        return (lignes, traces, null);
    }

    /// <summary>« Historique des relances » (HistoriqueRelances.LireLHistorique) : une phrase par relance, la plus ancienne d'abord.</summary>
    internal static async Task<List<string>> HistoriqueAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        var lignes = new List<string>();
        await using var r = await geste.LireAsync("""
            SELECT h.RelanceeLe, h.Niveau, h.Etat, h.ModeEnvoi, h.EstAutreDestinataire, LTRIM(RTRIM(CONCAT(h.Prenom, ' ', h.Nom))) AS Qui, ISNULL(h.Courriel, '') AS Courriel,
                   ISNULL(h.NumeroFactureFrais, '') AS Frais, ISNULL(h.NumeroAvoir, '') AS Avoir, h.AnnuleeLe, ISNULL(u.CompteWindows, '') AS Auteur, ISNULL(x.CompteWindows, '') AS AuteurX
            FROM fac.RelanceFacture AS h LEFT JOIN soc.Compte AS u ON u.Id = h.IdCompte LEFT JOIN soc.Compte AS x ON x.Id = h.IdCompteAnnulation
            WHERE h.NumeroFacture = @n ORDER BY h.Id
            """, ct, new SqlParameter("@n", numero));
        while (await r.ReadAsync(ct))
        {
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var qui = T("Courriel") is { Length: > 0 } courriel ? T("Qui").Length > 0 ? $"{T("Qui")} ({courriel})" : courriel : T("Qui");
            var ligne = $"{FormeLigne.Date(r.GetDateTime(0))} - niveau {r.GetValue(1)}{(T("ModeEnvoi") == "C" ? " - par courriel" : " - par courrier")}"
                + (qui.Length > 0 ? " - à " + qui : "") + (r.GetBoolean(4) ? " (autre destinataire que le client)" : "")
                + (T("Frais").Length > 0 ? " - frais facturés : " + T("Frais") : "") + (T("Auteur").Length > 0 ? " - par " + T("Auteur") : "");
            if (T("Etat") == "N")
                ligne += " - Annulée" + (r["AnnuleeLe"] is DateTime le ? " le " + FormeLigne.Date(le) : "") + (T("AuteurX").Length > 0 ? " par " + T("AuteurX") : "")
                    + (T("Avoir").Length > 0 ? ", frais annulés par l'avoir " + T("Avoir") : "");
            lignes.Add(ligne);
        }
        return lignes;
    }

    /// <summary>« Rééditer la relance » : les documents de la derniere relance ACTIVE, si son niveau est celui de la facture (PreparerLaReedition) : la lettre puis ses
    /// factures jointes, dont le premier numero est la facture relancee. Null : aucune relance a reediter ; vide : la demande n'a aucun document.</summary>
    internal static async Task<List<int>?> DocumentsAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        int demande;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) h.Niveau, ISNULL(f.NiveauRelance, 0), ISNULL(CASE WHEN h.IdEdition IS NULL
                       THEN (SELECT TOP (1) d.Id FROM rcs.Demande AS d WHERE d.NumeroDemande = h.NumeroDemande ORDER BY d.Id)
                       ELSE (SELECT e.DMNED_ID_DMND FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMNED = h.IdEdition) END, 0)
            FROM fac.RelanceFacture AS h JOIN fac.Facture AS f ON f.NumeroFacture = h.NumeroFacture WHERE h.NumeroFacture = @n AND h.Etat = 'A' ORDER BY h.Id DESC
            """, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct) || Convert.ToInt32(r.GetValue(0), Inv) != Convert.ToInt32(r.GetValue(1), Inv)) return null;
            demande = Convert.ToInt32(r.GetValue(2), Inv);
        }
        if (demande == 0) return null;
        var ids = new List<int>();
        var suivi = (await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct)).Contains("DMNED_ID_DMNED_REEDITEE");
        await using (var r = await geste.LireAsync($"""
            SELECT e.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMND = @d AND LTRIM(ISNULL(e.DMNED_LES_NUMEROS, '')) + ' ' LIKE @n + ' %'
              {(suivi ? "AND NOT EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS c WHERE c.DMNED_ID_DMNED_REEDITEE = e.DMNED_ID_DMNED)" : "")} ORDER BY e.DMNED_ID_DMNED
            """, ct, new SqlParameter("@d", demande), new SqlParameter("@n", numero)))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }
}
