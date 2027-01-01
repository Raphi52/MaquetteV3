using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Ce que l'écran récent de RIG v2 « Gestion comptes PC » (PROC_GPCCP 2026.6.6, codes GPC et GPR) ajoute à « Gestion des comptes PC » (EcrivainGestionComptesPc.cs) : les critères
/// sur la procédure (Arbre\ChargeurArbreGpcCp.cs :525-665, :1534-1640) et les éditions rangées en PDF sous une demande GPC (Edition\MetierEditionGpcCp.cs). Lot 25 du
/// plan-30d57fd7, 01/01/2027.
/// ÉCARTS NOMMÉS : l'envoi des relevés par courriel et l'export Excel de la liste ne sont pas faits ; un seul type de PC à la fois (RIG v2 en coche plusieurs).
/// </summary>
internal static class ComptesPcGpc
{
    internal const string CriterePerimetre = "Périmètre", CritereProcedure = "État de la procédure", CritereType = "Type de PC", CritereCloture = "Code de clôture",
                          CritereProcedureDu = "Procédure du", CritereProcedureAu = "Procédure au", CritereImpecunieuse = "Impécunieuses seulement";

    internal static readonly string[] Criteres = [CriterePerimetre, CritereProcedure, CritereType, CritereCloture, CritereProcedureDu, CritereProcedureAu, CritereImpecunieuse];

    private const string ReglageImpecuniosite = "GPCCP_CODES_IMPECUNIOSITE", ReglageCommentaire = "GPCCP_RELEVE_COMMENTAIRE", LibelleReleve = "Relevé de compte de PC";

    /// <summary>Les filtres de la procédure <c>p</c> du compte <c>c</c> (LecteurGestionComptesPc.Requete).</summary>
    internal static void Filtrer(FiltresRecherche f, RechercheEcran recherche)
    {
        string Lu(string critere) => recherche.Critere(critere)?.Trim() ?? "";
        var prevention = Lu(CriterePerimetre).StartsWith("Prév", StringComparison.OrdinalIgnoreCase);
        f.Ajouter(prevention ? "c.Groupe = 'PR'" : "c.Groupe = 'PC'");
        var etat = Lu(CritereProcedure);
        bool cloturee = etat.StartsWith("Clôtur", StringComparison.OrdinalIgnoreCase), ouverte = etat.StartsWith("Ouvert", StringComparison.OrdinalIgnoreCase);
        if (cloturee) f.Ajouter("p.DateCloture IS NOT NULL");
        else if (ouverte) f.Ajouter("p.Ouverture IS NOT NULL AND p.DateCloture IS NULL");
        else if (etat.StartsWith("En attente", StringComparison.OrdinalIgnoreCase)) f.Ajouter("p.Id IS NOT NULL AND p.Ouverture IS NULL AND p.DateCloture IS NULL");
        if (Lu(CritereCloture) is { Length: > 0 } code) f.Ajouter("p.MotifCloture = @cloture", ("@cloture", code.Split(" - ", 2)[0].Trim()));
        // Les dates portent sur la clôture d'une PC clôturée, sur l'ouverture d'une PC ouverte, et ne jouent pas sinon (:620-634).
        if (cloturee || ouverte)
        {
            var colonne = cloturee ? "p.DateCloture" : "p.Ouverture";
            if (CriteresConsultation.Date(Lu(CritereProcedureDu)) is { } du) f.Ajouter($"{colonne} >= @procedureDu", ("@procedureDu", du.Date));
            if (CriteresConsultation.Date(Lu(CritereProcedureAu)) is { } au) f.Ajouter($"{colonne} < @procedureAu", ("@procedureAu", au.Date.AddDays(1)));
        }
        static string SansPlan(string colonne) => $"ISNULL({colonne}, '') NOT LIKE 'CS%' AND ISNULL({colonne}, '') NOT LIKE 'CT%' AND ISNULL({colonne}, '') <> 'PLSAU'";
        switch (Lu(CritereType))
        {
            case "Avec plan": f.Ajouter("p.EstExterieure = 0 AND (p.Solution LIKE 'CT%' OR p.Solution = 'PLSAU')"); break;
            case "Sans plan": f.Ajouter($"p.Id IS NOT NULL AND {SansPlan("p.Solution")} AND {SansPlan("p.SecondeSolution")}"); break;
            case "RJ": f.Ajouter("p.Solution IS NULL AND p.SecondeSolution IS NULL AND p.DateSauvegarde IS NULL AND p.DateOuverture IS NOT NULL"); break;
            case "Sauvegarde": f.Ajouter("p.Solution LIKE 'PLSAU%' OR p.SecondeSolution LIKE 'PLSAU%'"); break;
            case "LJ": f.Ajouter("p.Solution LIKE 'LIJI%' OR p.Solution LIKE 'LJ%' OR p.SecondeSolution LIKE 'LIJI%' OR p.SecondeSolution LIKE 'LJ%'"); break;
        }
        // Un jugement d'impécuniosité (les décisions du réglage, séparées par des virgules ou des points-virgules) ou une affaire « procédure impécunieuse » (:141-157).
        if (!prevention && CriteresConsultation.OuiNon(Lu(CritereImpecunieuse)) == true)
            f.Ajouter($"""
                EXISTS (SELECT 1 FROM pcol.Instance AS i INNER JOIN pcol.Decision AS j ON j.IdInstance = i.Id
                        WHERE i.IdProcedure = p.Id AND j.TypeDecision IN (SELECT LTRIM(RTRIM(x.value)) FROM soc.Reglage AS g CROSS APPLY STRING_SPLIT(REPLACE(g.Valeur, ';', ','), ',') AS x
                                                                         WHERE g.Code = '{ReglageImpecuniosite}' AND LTRIM(RTRIM(x.value)) <> ''))
                OR EXISTS (SELECT 1 FROM pcol.Instance AS i INNER JOIN pcol.TypeAffaire AS t ON t.Code = i.TypeAffaire WHERE i.IdProcedure = p.Id AND t.Libelle LIKE '%cunieu%')
                """);
    }

    /// <summary>« Visualiser » : un relevé PDF par compte ou par tiers payeur, rangé sous une demande GPC validée. Un compte sans adresse par défaut est écarté et nommé.</summary>
    internal static async Task<IssueGeste> VisualiserAsync(GesteEnCours geste, IReadOnlyList<RelevesComptesPc.Compte> comptes, RelevesComptesPc.Options o, CancellationToken ct)
    {
        var greffe = await GreffeEditions.PiedExpressoAsync(geste.Base, ct, geste.Transaction);
        var documents = new List<(string Libelle, byte[] Pdf, string? Reference, string? Designation, string? Adresse)>();
        var ecartes = new List<(int Client, string Abrege)>();
        var groupePc = false;
        foreach (var compte in comptes)
        {
            var demande = new ReleveComptePc.Demande(compte.Client, compte.Payeur, o.Partiel, o.Au, o.AvecLettre, ReleveGestionComptesPc.TitreEtat(o.Partiel, o.Du, o.Au, geste.Maintenant), o.Du, ReglageCommentaire);
            if (await ReleveComptePc.LireAsync(geste.Base, demande, ct, geste.Transaction) is not { } releve) continue;
            if (releve.Client.Lignes.Count == 0) { ecartes.Add((compte.Client, releve.Abrege)); continue; }
            groupePc |= releve.GroupePc;
            var adresse = string.Join("|", releve.Client.Lignes.SelectMany(l => l.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')));
            documents.Add((LibelleReleve, ReleveGestionComptesPc.Pdf(releve, demande, o.Synthetique, greffe), releve.Abrege, releve.NomClient, adresse));
        }
        var sansAdresse = ecartes.Select(e => e.Abrege).Distinct().ToList();
        var message = $"Ces comptes ne sont pas édités (adresse par défaut absente) : {string.Join(", ", sansAdresse)}.";
        var erreurs = ecartes.Select(e => e.Client).Distinct().Select(c => IssueGeste.Ligne(c.ToString(CultureInfo.InvariantCulture), "Ce compte n'a pas d'adresse par défaut : complétez-la, puis relancez l'édition.")).ToList();
        if (documents.Count == 0) return IssueGeste.Refuser(message, erreurs);
        var resume = $"{documents.Count} relevé{(documents.Count > 1 ? "s" : "")} de compte PC {(o.Synthetique ? "synthétique" : "détaillé")}{(documents.Count > 1 ? "s" : "")}" +
                     $"{(o.AvecLettre == "0" ? "" : ", avec lettre d'envoi")} arrêté{(documents.Count > 1 ? "s" : "")} au {o.Au.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
        return await RangerAsync(geste, groupePc ? "GPC" : "GPR", documents, resume, sansAdresse.Count == 0 ? "" : " " + message, erreurs, ct);
    }

    /// <summary>« Imprimer la sélection » : le détail des comptes cochés à la date d'arrêté, un seul document (GPC_DetSelPC_NET).</summary>
    internal static async Task<IssueGeste> ImprimerSelectionAsync(GesteEnCours geste, IReadOnlyList<int> clients, DateTime arrete, CancellationToken ct)
    {
        var comptes = new List<ReleveGestionComptesPc.Compte>();
        var groupePc = false;
        await using (var r = await geste.LireAsync($"""
            SELECT x.Abrege, x.PRCLL_NUM_PC, x.EstAuForfait, x.Nom, x.PYEUR_ABREGE, x.Solde, x.Groupe, ISNULL(f.Ttc, 0) AS Ttc, ISNULL(f.Tva, 0) AS Tva, ISNULL(a.Bodacc, 0) AS Bodacc, ISNULL(a.Debours, 0) AS Debours,
                   ISNULL(v.Encaisse, 0) AS Encaisse
            FROM ({LecteurGestionComptesPc.Requete(" AND c.Id IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ','))").Replace("/*solde*/", "", StringComparison.Ordinal)}) AS x
            OUTER APPLY (SELECT SUM(MontantTtc) AS Ttc, SUM(MontantTva) AS Tva FROM fac.Facture WHERE IdClient = x.Id AND DateFacture <= @arrete) AS f
            OUTER APPLY (SELECT SUM(u.MontantBodacc) AS Bodacc, SUM(ISNULL(u.MontantInpi, 0) + ISNULL(u.MontantAutre, 0)) AS Debours
                         FROM fac.LigneFacture AS u INNER JOIN fac.Facture AS g ON g.NumeroFacture = u.NumeroFacture WHERE g.IdClient = x.Id AND g.DateFacture <= @arrete) AS a
            OUTER APPLY (SELECT SUM(Montant) AS Encaisse FROM fac.Ventilation WHERE IdClient = x.Id AND DateVentilation <= @arrete) AS v
            ORDER BY x.Abrege
            """, ct, new SqlParameter("@plafond", clients.Count), new SqlParameter("@arrete", arrete), new SqlParameter("@ids", string.Join(",", clients.Select(c => c.ToString(CultureInfo.InvariantCulture))))))
            while (await r.ReadAsync(ct))
            {
                decimal M(string colonne) => CriteresConsultation.Decimal(r, colonne) ?? 0m;
                var numero = FormeLigne.Texte(r, "PRCLL_NUM_PC");
                groupePc |= FormeLigne.Texte(r, "Groupe") == "PC";
                comptes.Add(new ReleveGestionComptesPc.Compte(FormeLigne.Texte(r, "Abrege"), numero.Length == 0 ? "-" : r["EstAuForfait"] is true ? $"{numero} (F)" : numero, FormeLigne.Texte(r, "Nom"),
                    FormeLigne.Texte(r, "PYEUR_ABREGE") is { Length: > 0 } payeur ? payeur : "Pas de payeur", M("Solde"), M("Ttc") - M("Tva") - M("Bodacc") - M("Debours"), M("Tva"), M("Bodacc"), M("Debours"), M("Encaisse")));
            }
        var titre = ReleveGestionComptesPc.TitreDetail(comptes.Count, arrete);
        var pdf = ReleveGestionComptesPc.Detail(comptes, arrete, await GreffeEditions.PiedExpressoAsync(geste.Base, ct, geste.Transaction));
        return await RangerAsync(geste, groupePc ? "GPC" : "GPR", [(titre, pdf, null, "Document interne", null)], $"Détail de {comptes.Count} compte{(comptes.Count > 1 ? "s" : "")}, solde {CriteresConsultation.Euros(comptes.Sum(c => c.Solde))}", "", [], ct);
    }

    private static async Task<IssueGeste> RangerAsync(GesteEnCours geste, string code, IReadOnlyList<(string Libelle, byte[] Pdf, string? Reference, string? Designation, string? Adresse)> documents, string resume, string suite,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var (demande, numero, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, code, null, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        foreach (var d in documents)
            await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(d.Libelle, "EMISSION_SIMPLE"), d.Libelle, null, null, null, "Production", ct, new Dictionary<string, object?>
            {
                ["DMNED_PHASE_TRAITEMENT"] = "P", ["DMNED_NUM_DOCUMENT_EDITION"] = await EditionsV2.RangerPdfAsync(geste, d.Pdf, ct), ["DMNED_REFERENCE_DESTINATAIRE"] = d.Reference,
                ["DMNED_DESIGNATION_DESTINATAIRE"] = d.Designation, ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = d.Adresse,
            });
        var cle = demande.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{resume} : rangé{(documents.Count > 1 ? "s" : "")} sous la demande {numero}.{suite}",
            [new TraceGeste("demande", $"la demande {numero}", cle, "a cree", null, new { Code = code, Documents = documents.Count, Resume = resume })], [cle])
            { Editions = await EditionsV2.DuGesteAsync(geste, [demande], ct), Erreurs = [.. erreurs] };
    }
}
