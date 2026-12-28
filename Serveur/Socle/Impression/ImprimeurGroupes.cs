using System.Globalization;
using System.Security;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// LE SERVICE D'IMPRESSION DE LA V3 (SED-004, SED-005, SED-007 ; lot 13 du plan-78e3a1ea, 21/12/2026) : IMPRIMER UN GROUPE D'IMPRESSION EN UNE
/// FOIS, dans la transaction d'un geste. Avant ce lot, la V3 cloturait une file (« prêt à l'émission ») et attendait le service d'impression de
/// RIG v2 : rien ne sortait.
///
/// SOURCE (ancien RIG) : le service d'impression (Outils\Exe\SERVICES\ServiceImpression : Planificateur.cs, GestionnaireImpressions.cs ;
/// Outils\DLL\ServiceImpression\RigPrint : ImpressionPdfTools.cs, Enveloppe.cs) et le lanceur d'un groupe (EditionLot2ImpressionGroupe, que
/// PROC_RELANCELOT appelle : OPE_EDITGRP.RelancerEditionsManquantes, :219-237). Un groupe « prêt à l'émission » (P) part sur l'imprimante de
/// son groupe : ses editions a imprimer dans l'ordre du groupe (GroupeImpression._loadDemandeEdition : DMNED_NUM_ORDRE_GROUPE, DMNED_ID_DMNED),
/// chacune en autant d'exemplaires que DMNED_NOMBRE_EXEMPLAIRE, en un seul travail (TRAVAIL_IMPRESSION) ; reussi, le groupe et ses editions
/// sont emis (E) ; en echec, le groupe passe en erreur (PZ) et le travail garde la raison (TRVIMPR_RAISON_ECHEC) -- « Relancer un lot » le
/// reprend. Les statuts du travail sont ceux de RIG v2 (EnumStatusTravail : ImpressionReussie, ImpressionEchouee).
///   - Le nom de l'imprimante du groupe est un nom LOGIQUE (celui que les documents et les lots utilisent) : il sort sur l'imprimante PHYSIQUE
///     que le greffe lui declare (v2.IMPRIMANTE_EDITION, IMPED_NOM_LOGIQUE -> IMPED_NOM_PHYSIQUE ; ImprimanteLot2, SED-006). Un nom que le greffe
///     ne declare pas ne sort pas : le groupe passe en erreur avec ce motif.
///   - PAPERCUT (SED-007) : quand le greffe a PaperCut (reglage PAPERCUT_ACTIF) et que l'agent du groupe RETIENT ses impressions sur cette
///     imprimante (sa preference IMPRIMANTE_PAPERCUT_&lt;IMPRIMANTE&gt; = 1), le travail ne sort pas : il est garde dans commun.PAPERCUT jusqu'a ce
///     que l'agent le libere devant l'imprimante (Enveloppe._IsImpressionPapercut, :252-275 ; ImpressionPdfTools.EndDocument, :280-291).
///     L'agent du groupe est celui de sa premiere edition (GroupeImpression.Utilisateur, :124-138), a defaut celui qui imprime.
/// LE DOCUMENT : chaque edition a imprimer qui n'a pas encore son document est produite par le MOTEUR COMMUN DU LOT 1
/// (MoteurEditions.ProduireUneAsync, regle 8 du plan) ; puis les PDF de la GED sont assembles (PDFsharp) en un seul envoi. Une edition qui ne
/// se produit pas, ou dont le document n'est ni un PDF ni un .doc de Word (converti a ce moment), arrete l'envoi : le groupe passe en erreur avec son motif, rien ne sort.
/// ECARTS NOMMES (docs\reconstruction\editions-impression.md) : la V3 imprime A LA DEMANDE (le geste qui cloture ou relance), RIG v2 par son
/// service qui scrute les groupes ; l'imprimante physique est SIMULEE sans le reglage « Impression:Mode » (ImprimanteFichier, ImprimanteWindows) ; l'envoi se fait dans la
/// transaction du geste, avant sa validation (une base qui refuserait la validation laisserait un fichier ecrit).
/// </summary>
internal static class ImprimeurGroupes
{
    /// <summary>Les statuts de commun.TRAVAIL_IMPRESSION que la V3 ecrit (EnumStatusTravail de RIG v2, IServiceImpression.cs:121-146).</summary>
    internal const string Reussie = "ImpressionReussie", Echouee = "ImpressionEchouee";

    /// <summary>Le programme emetteur ecrit au travail (TRVIMPR_PROGRAMME_EMETTEUR).</summary>
    internal const string Programme = "RIG v3";

    /// <summary>Ce dont l'impression a besoin hors de la base du greffe : l'imprimante physique, et PaperCut actif pour le greffe (lu dans la
    /// base commune avant le geste, ReglagesTraitement.PaperCut).</summary>
    internal sealed record Contexte(IImprimantePhysique Imprimante, bool PaperCutActif);

    /// <summary>Ce qu'un envoi a donne : imprime (sorti ou retenu) ou non (<see cref="Motif"/>), ou il est parti, combien de documents et de pages,
    /// le travail ecrit, et ce que le geste trace et montre (les documents produits pour l'occasion).</summary>
    internal sealed record Envoi(bool Imprime, bool Retenue, string Logique, string Physique, string? Motif, string? Sortie, int Documents, int Pages,
                                 int Travail, List<TraceGeste> Traces, List<EditionGeste> Editions);

    private sealed record Groupe(string Numero, string Lot, string Imprimante, string Phase, DateTime? Fin);

    private sealed record Edition(int Id, string Libelle, string Phase, bool Impression, int Exemplaires, string Document, string Utilisateur);

    /// <summary>Le groupe <paramref name="numero"/> verrouille jusqu'a la fin du geste ; null s'il n'existe pas.</summary>
    private static async Task<Groupe?> GroupeAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT GPIMP_NUM_GROUPE, ISNULL(GPIMP_NOM_LOT, '') AS Lot, ISNULL(GPIMP_NOM_IMPRIMANTE, '') AS Imprimante,
                   ISNULL(GPIMP_PHASE_TRAITEMENT, '') AS Phase, GPIMP_DATE_FIN
            FROM v2.GROUPE_IMPRESSION WITH (UPDLOCK, ROWLOCK) WHERE GPIMP_NUM_GROUPE = @g
            """, ct, new SqlParameter("@g", numero));
        if (!await r.ReadAsync(ct)) return null;
        return new Groupe(r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetString(3).Trim().ToUpperInvariant(),
                          r.IsDBNull(4) ? null : r.GetDateTime(4));
    }

    /// <summary>Les editions du groupe, dans l'ordre d'impression de RIG v2 (GroupeImpression._loadDemandeEdition, :102-107).</summary>
    private static async Task<List<Edition>> EditionsAsync(GesteEnCours geste, string groupe, CancellationToken ct)
    {
        var editions = new List<Edition>();
        await using var r = await geste.LireAsync("""
            SELECT e.DMNED_ID_DMNED, ISNULL(e.DMNED_LIBELLE_DOCUMENT, '') AS Libelle, ISNULL(e.DMNED_PHASE_TRAITEMENT, '') AS Phase,
                   CONVERT(bit, ISNULL(e.DMNED_IMPRESSION, 0)) AS Impression, e.DMNED_NOMBRE_EXEMPLAIRE AS Exemplaires,
                   ISNULL(CONVERT(varchar(64), e.DMNED_NUM_DOCUMENT_EDITION), '') AS Document, ISNULL(e.DMNED_UTILISATEUR, '') AS Utilisateur
            FROM v2.DEMANDE_EDITION AS e WITH (UPDLOCK, ROWLOCK)
            WHERE e.DMNED_NUM_GROUPE = @g
            ORDER BY e.DMNED_NUM_ORDRE_GROUPE, e.DMNED_ID_DMNED
            """, ct, new SqlParameter("@g", groupe));
        while (await r.ReadAsync(ct))
        {
            var exemplaires = r.IsDBNull(4) ? 1 : Convert.ToInt32(r.GetValue(4), CultureInfo.InvariantCulture);
            var libelle = r.GetString(1).Trim();
            editions.Add(new Edition(r.GetInt32(0), libelle.Length > 0 ? libelle : $"Édition {r.GetInt32(0)}", r.GetString(2).Trim().ToUpperInvariant(),
                                     r.GetBoolean(3), Math.Max(1, exemplaires), r.GetString(5).Trim(), r.GetString(6).Trim()));
        }
        return editions;
    }

    /// <summary>
    /// IMPRIME le groupe <paramref name="numero"/> en un seul envoi : les editions a imprimer pas encore emises, ou toutes si
    /// <paramref name="tout"/> (« Tout réimprimer »). Rend l'envoi ; ecrit la phase du groupe (E reussi, PZ en echec), celle des editions
    /// imprimees (E) et le travail d'impression. Ne refuse jamais : un echec est ecrit (le groupe en erreur), comme au service de RIG v2.
    /// </summary>
    internal static async Task<Envoi> ImprimerAsync(GesteEnCours geste, string codeGreffe, string numero, bool tout, Contexte contexte, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var produites = new List<EditionGeste>();
        var groupe = await GroupeAsync(geste, numero, ct)
                     ?? throw new InvalidOperationException($"Groupe d'impression {numero} introuvable : l'appelant le controle avant.");
        var editions = (await EditionsAsync(geste, numero, ct)).Where(e => e.Impression && (tout || e.Phase != PhasesImpression.Emis)).ToList();
        var titre = $"Lot {(groupe.Lot.Length > 0 ? groupe.Lot : "direct")}";
        var utilisateur = editions.Select(e => e.Utilisateur).FirstOrDefault(u => u.Length > 0) ?? geste.Agent.CompteWindows;
        var (logique, physique, motifImprimante) = await ImprimanteAsync(geste, groupe.Imprimante, ct);

        async Task<Envoi> EchecAsync(string motif)
        {
            await geste.EcrireAsync("UPDATE v2.GROUPE_IMPRESSION SET GPIMP_PHASE_TRAITEMENT = @p WHERE GPIMP_NUM_GROUPE = @g", ct,
                new SqlParameter("@p", PhasesImpression.Erreur), new SqlParameter("@g", numero));
            var travail = await TravailAsync(geste, codeGreffe, groupe, titre, physique.Length > 0 ? physique : logique, utilisateur, Echouee,
                                             editions.Count, 0, 0, motif, null, editions, ct);
            traces.Add(TraceGroupe(groupe, titre, PhasesImpression.Erreur, travail, motif));
            return new Envoi(false, false, logique, physique, motif, null, editions.Count, 0, travail, traces, produites);
        }

        if (editions.Count == 0) return await EchecAsync("Aucun document à imprimer dans ce groupe : rien n'est envoyé.");
        if (motifImprimante is not null) return await EchecAsync(motifImprimante);

        // Les documents : produits par le moteur commun s'ils ne le sont pas, puis lus dans la GED (dans la transaction : ceux qu'on vient
        // de produire n'y sont pas encore valides).
        var pdfs = new List<(Edition Edition, byte[] Pdf)>();
        foreach (var e in editions)
        {
            var document = e.Document;
            if (document.Length == 0)
            {
                var production = await MoteurEditions.ProduireUneAsync(geste, codeGreffe, e.Id, ct);
                if (production.Edition is null) return await EchecAsync($"« {e.Libelle} » (n° {e.Id}) ne se produit pas : {production.Motif}");
                traces.Add(production.Trace!);
                produites.Add(production.Edition);
                document = production.Document ?? "";
            }
            var (pdf, motif) = await PdfAsync(geste, document, ct);
            if (pdf is not null)
                (pdf, motif) = await TamponCopieConforme.AppliquerAsync(geste.Base, geste.Transaction, await TamponCopieConforme.TypeAsync(geste.Base, geste.Transaction, e.Id, ct), pdf, ct);
            if (pdf is null) return await EchecAsync($"« {e.Libelle} » (n° {e.Id}) ne s'imprime pas : {motif}");
            pdfs.Add((e, pdf));
        }

        byte[] assemble;
        int pages;
        try
        {
            (assemble, pages) = Assembler(pdfs.Select(p => (p.Pdf, p.Edition.Exemplaires)));
        }
        catch (Exception ex) when (ex is PdfReaderException or InvalidOperationException or NotSupportedException)
        {
            return await EchecAsync($"Les documents ne s'assemblent pas en un seul envoi : {ex.Message}");
        }

        // Retenue PaperCut, ou sortie sur l'imprimante physique.
        var retenue = contexte.PaperCutActif && await RetientAsync(geste, utilisateur, physique, ct);
        string? sortie = null;
        if (!retenue)
        {
            try { sortie = await contexte.Imprimante.ImprimerAsync(physique, $"{titre} {numero}", assemble, geste.Maintenant, ct); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return await EchecAsync($"L'imprimante « {physique} » n'a pas pris l'envoi : {ex.Message}");
            }
        }
        var travailOk = await TravailAsync(geste, codeGreffe, groupe, titre, physique, utilisateur, Reussie, pdfs.Count, pages, pdfs.Count, null,
                                           sortie, editions, ct);
        if (retenue) await RetenirAsync(geste, travailOk, utilisateur, physique, titre, $"{titre} : {pdfs.Count} document(s)", pdfs.Count, pages, assemble, ct);

        foreach (var (e, _) in pdfs)
        {
            await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT = @p WHERE DMNED_ID_DMNED = @id", ct,
                new SqlParameter("@p", PhasesImpression.Emis), new SqlParameter("@id", e.Id));
            traces.Add(new TraceGeste("demande", Borne($"l'édition « {e.Libelle} » du {titre.ToLowerInvariant()}", 120), e.Id.ToString(CultureInfo.InvariantCulture),
                                      "a modifie", new { Phase = e.Phase }, new { Phase = PhasesImpression.Emis, Travail = travailOk }));
        }
        await geste.EcrireAsync("""
            UPDATE v2.GROUPE_IMPRESSION SET GPIMP_PHASE_TRAITEMENT = @p, GPIMP_DATE_FIN = COALESCE(GPIMP_DATE_FIN, @fin) WHERE GPIMP_NUM_GROUPE = @g
            """, ct, new SqlParameter("@p", PhasesImpression.Emis), new SqlParameter("@fin", geste.Maintenant), new SqlParameter("@g", numero));
        traces.Add(TraceGroupe(groupe, titre, PhasesImpression.Emis, travailOk, null));
        return new Envoi(true, retenue, logique, physique, null, sortie, pdfs.Count, pages, travailOk, traces, produites);
    }

    private static TraceGeste TraceGroupe(Groupe groupe, string titre, string phase, int travail, string? motif)
        => new("demande", Borne($"le groupe d'impression du {titre.ToLowerInvariant()}", 120), groupe.Numero, "a modifie",
               new { Phase = PhasesImpression.Libelle(groupe.Phase) }, new { Phase = PhasesImpression.Libelle(phase), Travail = travail, Motif = motif });

    /// <summary>Le nom logique <paramref name="logique"/> et l'imprimante physique que le greffe lui declare (ImprimanteLot2 : IMPED_NOM_LOGIQUE ->
    /// IMPED_NOM_PHYSIQUE, la casse ignoree) ; sinon le motif.</summary>
    internal static async Task<(string Logique, string Physique, string? Motif)> ImprimanteAsync(GesteEnCours geste, string logique, CancellationToken ct)
    {
        if (logique.Length == 0) return ("", "", "Aucune imprimante n'est choisie pour ce groupe : rien n'est envoyé.");
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) IMPED_NOM_LOGIQUE, ISNULL(IMPED_NOM_PHYSIQUE, '') FROM v2.IMPRIMANTE_EDITION WHERE UPPER(IMPED_NOM_LOGIQUE) = UPPER(@n)
            """, ct, new SqlParameter("@n", logique));
        if (!await r.ReadAsync(ct))
            return (logique, "", $"L'imprimante « {logique} » n'est pas déclarée dans le greffe (Impressions › Imprimantes) : rien n'est envoyé.");
        var physique = r.GetString(1).Trim();
        return physique.Length == 0
            ? (r.GetString(0).Trim(), "", $"L'imprimante « {logique} » n'est redirigée vers aucune imprimante physique : rien n'est envoyé.")
            : (r.GetString(0).Trim(), physique, null);
    }

    /// <summary>Les premiers octets d'un document Word 97-2003 (.doc).</summary>
    private static ReadOnlySpan<byte> DocumentWord => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Le PDF du document <paramref name="numero"/> de la GED (archive decompressee comme GedRig.GetFile, sinon sa version PDF) ; sinon
    /// le motif (absent, illisible, pas un PDF).</summary>
    private static async Task<(byte[]? Pdf, string? Motif)> PdfAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        byte[]? archive = null, versionPdf = null;
        var nom = "";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) GDRG_FICHIER, GDRG_FICHIER_PDF, ISNULL(GDRG_NOM_FICHIER, '') FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n
            """, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"son document {numero} n'est pas dans la GED du greffe.");
            archive = r.IsDBNull(0) ? null : (byte[])r[0];
            versionPdf = r.IsDBNull(1) ? null : (byte[])r[1];
            nom = r.GetString(2).Trim();
        }
        string? motif = null;
        var fichier = archive is not null ? FichierGed.Extraire(archive, nom, out motif) : null;
        if (fichier is not null && FichierGed.Type(fichier) != "application/pdf" && versionPdf is not null) fichier = versionPdf;
        fichier ??= versionPdf;
        return fichier is null ? (null, motif ?? "le fichier du document est illisible.") : await EnPdfAsync(fichier, nom, ct);
    }

    /// <summary>Le fichier en PDF, tel qu'il part sur l'imprimante ; sinon pourquoi il n'y va pas.</summary>
    internal static async Task<(byte[]? Pdf, string? Motif)> EnPdfAsync(byte[] fichier, string nom, CancellationToken ct)
    {
        // Un .doc de Word (une minute REDA, un imprime de La Poste) passe en PDF au moment d'imprimer, comme le service Word de RIG v2 (SavePDF,
        // FileTraitementThread.cs:150-155) ; la GED garde son document. Sans le convertisseur, le motif le dit.
        if (fichier.AsSpan().StartsWith(DocumentWord))
        {
            try { return (await CourrierLrar.PdfAsync(fichier, ct), null); }
            catch (InvalidDataException e) { return (null, $"son document Word ne passe pas en PDF : {e.Message}"); }
        }
        return FichierGed.Type(fichier) == "application/pdf"
            ? (fichier, null)
            : (null, $"seul un PDF part sur l'imprimante, et son document est un {(Path.GetExtension(nom) is { Length: > 1 } x ? x[1..] : "fichier")} (à rééditer par le moteur commun).");
    }

    /// <summary>Les PDF en UN seul document, dans l'ordre, chacun en autant d'exemplaires que demande ; rend ses octets et son nombre de pages.</summary>
    internal static (byte[] Pdf, int Pages) Assembler(IEnumerable<(byte[] Pdf, int Exemplaires)> documents)
    {
        using var sortie = new PdfDocument();
        foreach (var (pdf, exemplaires) in documents)
        {
            using var entree = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
            for (var n = 0; n < Math.Max(1, exemplaires); n++)
                foreach (var page in entree.Pages) sortie.AddPage(page);
        }
        var pages = sortie.PageCount;
        using var memoire = new MemoryStream();
        sortie.Save(memoire);
        return (memoire.ToArray(), pages);
    }

    /// <summary>Vrai si l'agent <paramref name="compte"/> retient ses impressions sur <paramref name="physique"/> : sa preference
    /// (RoutesImpression.PreferenceRetenue) vaut « 1 » (Enveloppe._IsImpressionPapercut, :253-265 ; la V3 garde les preferences en JSON).</summary>
    internal static async Task<bool> RetientAsync(GesteEnCours geste, string compte, string physique, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT COUNT(*) FROM soc.Preference AS p JOIN soc.Compte AS c ON c.Id = p.IdCompte
            WHERE c.CompteWindows = @c AND p.Nom = @n AND LTRIM(RTRIM(p.Valeur)) IN (N'1', N'"1"', N'true')
            """, ct, new SqlParameter("@c", compte), new SqlParameter("@n", Borne(RoutesImpression.PreferenceRetenue(physique), 60)));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    /// <summary>Le travail retenu dans commun.PAPERCUT (Papercut.CreatePapercut puis ImpressionPdfTools.EndDocument, :282-291), dernier de la file
    /// de l'agent sur cette imprimante.</summary>
    private static async Task RetenirAsync(GesteEnCours geste, int travail, string compte, string physique, string titreLot, string titre, int documents,
                                           int pages, byte[] pdf, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            INSERT INTO commun.PAPERCUT (PPC_ID_TRVIMPR, PPC_NUM_ORDRE, PPC_DATE_CREATION, PPC_UTILISATEUR, PPC_NOM_IMPRIMANTE, PPC_DATE_IMPRESSION,
                PPC_TITRE_LOT, PPC_TITRE, PPC_NB_DOCUMENTS, PPC_NB_FEUILLES, PPC_NE_PAS_IMPRIMER, PPC_FICHIER)
            VALUES (@t, 1, @d, @u, @i, NULL, @tl, @ti, @n, @f, 0, @pdf)
            """, ct, new SqlParameter("@t", travail), new SqlParameter("@d", geste.Maintenant), new SqlParameter("@u", Borne(compte, 35)),
            new SqlParameter("@i", Borne(physique, 32)), new SqlParameter("@tl", Borne(titreLot, 80)), new SqlParameter("@ti", Borne(titre, 200)),
            new SqlParameter("@n", documents), new SqlParameter("@f", pages), new SqlParameter("@pdf", System.Data.SqlDbType.VarBinary, -1) { Value = pdf });
    }

    /// <summary>Le travail d'impression (commun.TRAVAIL_IMPRESSION), avec sa description : le groupe, les editions, la sortie. Rend son id.</summary>
    private static async Task<int> TravailAsync(GesteEnCours geste, string codeGreffe, Groupe groupe, string titre, string imprimante, string compte,
                                                string statut, int fichiers, int pages, int imprimes, string? raison, string? sortie,
                                                IEnumerable<Edition> editions, CancellationToken ct)
    {
        var description = Description(groupe.Numero, imprimante, editions.Select(e => e.Id), sortie);
        return await geste.InsererAsync("commun.TRAVAIL_IMPRESSION", "TRVIMPR_ID", new Dictionary<string, object?>
        {
            ["TRVIMPR_DESCRIPTION_LOT"] = description, ["TRVIMPR_NOM_IMPRIMANTE"] = Borne(imprimante, 32), ["TRVIMPR_DATE_SOUMISSION"] = geste.Maintenant,
            ["TRVIMPR_DATE_DEBUT_ETAPE"] = geste.Maintenant, ["TRVIMPR_DATE_FIN"] = geste.Maintenant, ["TRVIMPR_STATUS"] = statut,
            ["TRVIMPR_NB_FICHIERS"] = fichiers, ["TRVIMPR_NB_FICHIERS_RECUPERES"] = fichiers, ["TRVIMPR_NB_PAGES"] = pages,
            ["TRVIMPR_NB_FICHIERS_IMPRIMES"] = imprimes, ["TRVIMPR_TIMEOUT_ETAPE"] = false, ["TRVIMPR_RAISON_ECHEC"] = raison,
            ["TRVIMPR_MACHINE_SERVEUR"] = Borne(Environment.MachineName, 20), ["TRVIMPR_UTILISATEUR"] = Borne(compte, 35),
            ["TRVIMPR_CODE_GREFFE"] = Borne(codeGreffe, 20), ["TRVIMPR_TITRE"] = Borne(titre, 80), ["TRVIMPR_PROGRAMME_EMETTEUR"] = Programme,
        }, ct);
    }

    /// <summary>La description d'un travail de la V3 : le groupe, l'imprimante, les editions et la sortie (TRVIMPR_DESCRIPTION_LOT ; RIG v2 y
    /// range sa DescriptionLot en XML, ServiceImpression.svc.cs:83-104). <see cref="Groupe"/> et <see cref="SortieDe"/> la relisent.</summary>
    internal static string Description(string groupe, string imprimante, IEnumerable<int> editions, string? sortie)
        => $"<DescriptionLotV3><Groupe>{Xml(groupe)}</Groupe><NomImprimante>{Xml(imprimante)}</NomImprimante>"
           + $"<Editions>{string.Join(",", editions.Select(e => e.ToString(CultureInfo.InvariantCulture)))}</Editions>"
           + (sortie is null ? "" : $"<Sortie>{Xml(sortie)}</Sortie>") + "</DescriptionLotV3>";

    /// <summary>Le motif LIKE qui retrouve les travaux d'un groupe dans leur description.</summary>
    internal static string MotifGroupe(string groupe) => $"%<Groupe>{Xml(groupe)}</Groupe>%";

    /// <summary>La sortie ecrite dans la description d'un travail de la V3 ; null s'il n'en a pas (retenu, en echec, ou un travail de RIG v2).</summary>
    internal static string? SortieDe(string? description)
    {
        if (string.IsNullOrEmpty(description)) return null;
        var debut = description.IndexOf("<Sortie>", StringComparison.Ordinal);
        var fin = description.IndexOf("</Sortie>", StringComparison.Ordinal);
        return debut < 0 || fin < debut ? null : System.Net.WebUtility.HtmlDecode(description[(debut + 8)..fin]);
    }

    private static string Xml(string texte) => SecurityElement.Escape(texte) ?? "";

    internal static string Borne(string texte, int taille) => texte.Length <= taille ? texte : texte[..taille];
}
