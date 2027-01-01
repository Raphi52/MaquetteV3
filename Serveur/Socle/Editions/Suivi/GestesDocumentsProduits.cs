using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EnvoiDocuments;

namespace RigV3.Serveur.Socle.Editions.Suivi;

/// <summary>
/// LES GESTES DU SUIVI DES DOCUMENTS PRODUITS (SED-003, SED-013 ; lot 12 du plan-78e3a1ea). Chacun joue dans la transaction d'un geste du
/// socle (EcrivainsEcrans.JouerAsync : un refus annule tout, RIEN n'est ecrit ni trace), au journal des gestes (famille « demande », celle
/// des editions : MoteurEditions, EcrivainEditionsAttente). Sources V2, D:\RigApplication\Source\RIG\EXE\Accueil\PROC_PoolEdition :
///
/// REEDITER (PoolEditionProprietes._Valider, :206-317) : une NOUVELLE edition, copie de l'ancienne (DemandeEdition.Copie : toutes ses
///   colonnes) ; « Voulez-vous supprimer l'ancienne édition ? » (:250) -- oui et supprimable : l'ancienne est supprimee, la nouvelle n'est
///   pas marquee reedition (:256-262) ; oui mais non supprimable : « L'ancienne édition ne peut pas être supprimée. Elle est conservée et
///   la nouvelle édition sera une réédition. » (:251-255) ; non : DMNED_ID_DMNED_REEDITEE = l'ancienne, le document et le flux recopies dans
///   la GED (GedRig.Copy, :263-277). Toujours : date de creation et de pre-emission maintenant, hors groupe d'impression, sans le suivi de
///   plieuse de l'originale (:279-284) ; la phase : « simple réémission » G (E si ni impression ni affichage avant impression), « régénération
///   du document » I, « régénération des données » C (:285-296) ; l'agent comme utilisateur et interlocuteur hors E (:297-300).
///   Ce que RIG v2 laisse au service d'edition (phases I et C), la V3 le fait par le MOTEUR COMMUN DU LOT 1 (MoteurEditions.ProduireUneAsync,
///   regle 8 du plan) : « document » garde le flux, « données » le retire -- l'extracteur de l'entite source le recompose.
/// SUPPRIMER (PoolEdition._SupprimerEdition, :930-967 ; cmsSupprimerEdition_Click, :1043-1091) : le verdict des sept regles
///   d'IsEditionSupprimable, au mot pres (LecteurEditionsAttente.MotifsSuppressionAsync), puis le courriel prepare ; l'ecriture est celle du
///   panneau Editions (EcrivainEditionsAttente.SupprimerAsync : la copie dans soc.LigneSupprimee, les reeditees detachees,
///   l'historique, les impressions supplementaires, les evenements, puis l'edition).
/// RESTAURER (cmsRestaurerEdition_Click, :1214-1238 ; DemandeEditionSupprimee.CreateDemandeEdition, RigMetier\Edition\
///   DemandeEditionSupprimee.cs:45-67) : une nouvelle edition, chaque colonne DMNES_ en DMNED_ sauf l'identifiant, l'auteur et la date de
///   suppression ; puis la ligne supprimee effacee. RIG v2 le fait en deux ordres sans transaction ; ici, une seule.
/// PIVOTER (SED-013 : PROC_PDF_WRITER\OPE_ROTATION.cs, RotationPdf) : la page pivotee ECRITE dans le PDF du document (GED_RIG), sous le meme
///   numero -- toutes les editions qui le portent le voient pivote ; la rotation inverse le rend tel qu'avant.
///
/// ECARTS NOMMES (docs/reconstruction/editions-suivi.md) : une edition en cours de traitement (phase en T) ne se reprend ni ne pivote ; une
/// simple reemission d'une edition sans document est refusee (RIG v2 la passerait « générée » sans rien a montrer) ; l'affectation au
/// groupe d'impression et au numero de recommande de la reprise (TableauEditionLot2Parametre.SauveDiffere, :307) n'est pas faite (lot 13 :
/// files et lots d'impression) ; une image pivote a l'ecran seulement (la visionneuse de RIG v2, AmiDocumentViewer, ne l'ecrit pas).
/// </summary>
// fix-ok: cause mesuree le 20/12/2026 (banc EditionsSuiviCheck) -- « Implicit conversion from data type nvarchar to varbinary(max) » : la copie
// d'un document de la GED passait GDRG_FICHIER_PDF NULL en parametre non type ; la GED des jeux du parcours complet n'a pas de GDRG_ID_GED_RIG
// rempli (la rotation designe la ligne par son numero de document). Contre-epreuve : le verdict de suppression retire rend SED-003 CA06 rouge.
internal static class GestesDocumentsProduits
{
    /// <summary>Le nom de l'ecran au journal des gestes.</summary>
    internal const string Ecran = "Documents produits";

    internal static string Inconnue(int id) => $"Aucune édition ne porte l'identifiant {id} dans la base du greffe.";

    internal static string ModeInconnu(string? mode)
        => $"« {mode} » n'est pas une reprise : simple réémission, régénération du document ou régénération des données.";

    internal static string EnCours(string libelle, string phase)
        => $"L'édition « {libelle} » est en cours de traitement ({EditionsV2.Phase(phase)}) : elle se reprend une fois traitée.";

    internal static string SansDocument(string libelle)
        => $"Le document de l'édition « {libelle} » n'est pas produit : une simple réémission n'a rien à recopier.";

    /// <summary>Le message de RIG v2 quand l'ancienne edition ne se supprime pas (PoolEditionProprietes.cs:253).</summary>
    internal const string AncienneConservee =
        "L'ancienne édition ne peut pas être supprimée. Elle est conservée et la nouvelle édition sera une réédition.";

    internal static string SupprimeeInconnue(int id) => $"Aucune édition supprimée ne porte l'identifiant {id} dans la base du greffe.";

    internal static string RienAPivoter(string libelle) => $"Le document de l'édition « {libelle} » n'est pas produit : rien à pivoter.";

    internal static string HorsGed(string numero) => $"Le document {numero} n'est pas dans la GED du greffe (GED_RIG).";

    internal const string ImageAlEcran =
        "Une image pivote à l'écran seulement, comme dans la visionneuse de RIG v2 : seul un PDF garde la rotation de ses pages.";

    internal static string PasUnPdf(string libelle) => $"Le document de l'édition « {libelle} » n'est pas un PDF : ses pages ne pivotent pas ici.";

    // ================================================================ REEDITER

    internal static async Task<IssueGeste> ReediterAsync(GesteEnCours geste, string codeGreffe, ReeditionDocument demande, CancellationToken ct)
    {
        var mode = (demande.Mode ?? ModesReedition.Simple).Trim().ToLowerInvariant();
        if (!ModesReedition.Tous.Contains(mode)) return IssueGeste.Refuser(ModeInconnu(demande.Mode));
        var id = demande.Id;
        if (await EcrivainEditionsAttente.LigneAsync(geste, id, ct) is not { } ancienne) return IssueGeste.Refuser(Inconnue(id));
        string T(string colonne) => Convert.ToString(ancienne.GetValueOrDefault(colonne), CultureInfo.InvariantCulture)?.Trim() ?? "";
        bool Coche(string colonne) => ancienne.GetValueOrDefault(colonne) is true;
        var libelle = Libelle(T("LibelleDocument"), id);
        var phaseAncienne = T("Etat").ToUpperInvariant();
        if (phaseAncienne.EndsWith('T')) return IssueGeste.Refuser(EnCours(libelle, phaseAncienne));
        var document = T("NumeroDocument");
        if (mode == ModesReedition.Simple && document.Length == 0) return IssueGeste.Refuser(SansDocument(libelle));

        // « Voulez-vous supprimer l'ancienne édition ? » : seulement si elle se supprime.
        var remplacer = demande.Remplacer;
        string? conservee = null;
        if (remplacer && await MotifNonSupprimableAsync(geste, id, libelle, ct) is { } motif)
        {
            remplacer = false;
            conservee = $"{AncienneConservee} ({motif})";
        }

        var colonnes = await EditionsV2.ColonnesAsync(geste, "edi.Edition", ct);
        var copie = new Dictionary<string, object?>(ancienne, StringComparer.OrdinalIgnoreCase);
        copie.Remove("Id");
        void Poser(string colonne, object? valeur) { if (colonnes.Contains(colonne)) copie[colonne] = valeur; }
        Poser("CreeLe", geste.Maintenant);
        Poser("PreEmiseLe", geste.Maintenant);
        Poser("NumeroGroupe", null);
        foreach (var plieuse in new[] { "ImprimeeLe", "AffranchieLe", "RemiseLe" })
            Poser(plieuse, null);
        if (remplacer) Poser("PreGenereeLe", geste.Maintenant);
        else
        {
            Poser("IdEditionRefaite", id);
            // Une reedition ne part jamais a la mise sous pli d'Amitel : elle s'imprime au greffe (OPE_TABLOT2.cs:762-766, tag 2026.6.6).
            if (EditionsEvenementV2.FileAmitel(T("NomFile"))) Poser("NomFile", null);
            // La reedition a SON document et SON flux (GedRig.Copy) : une rotation ou une suppression de l'une ne touche pas l'autre.
            if (mode == ModesReedition.Simple) Poser("NumeroDocument", await CopierDocumentGedAsync(geste, document, ct));
            if (mode != ModesReedition.Donnees && T("NumeroDonnees") is { Length: > 0 } flux)
                Poser("NumeroDonnees", await CopierDocumentGedAsync(geste, flux, ct));
        }
        if (mode != ModesReedition.Simple) Poser("NumeroDocument", null);
        if (mode == ModesReedition.Donnees) Poser("NumeroDonnees", null);
        var phase = mode switch
        {
            ModesReedition.Document => "I",
            ModesReedition.Donnees => "C",
            _ => Coche("EstImprimee") || Coche("EstAfficheeAvantImpression") ? "G" : "E",
        };
        Poser("Etat", phase);
        if (phase != "E")
            Poser("CreePar", geste.Agent.CompteWindows);

        var destinataire = T("NomDestinataire");
        var traces = new List<TraceGeste>();
        if (remplacer)
        {
            await EcrivainEditionsAttente.SupprimerAsync(geste, id, colonnes, ct);
            traces.Add(new TraceGeste("demande", Objet(libelle, destinataire), Texte(id), "a supprime",
                                      new { Phase = phaseAncienne, Document = document, RemplaceeParUneReprise = mode }, null));
        }
        var nouvelle = await CreationV2.InsererAsync(geste, "edi.Edition", "Id", copie, ct);
        traces.Add(new TraceGeste("demande", Objet(libelle, destinataire), Texte(nouvelle), "a cree", null,
                                  new { Reprise = mode, De = remplacer ? (int?)null : id, Remplace = remplacer ? id : (int?)null, Phase = phase }));

        var message = remplacer ? $"L'édition « {libelle} » est remplacée par une nouvelle (n° {nouvelle})."
                                : $"L'édition « {libelle} » est rééditée (n° {nouvelle}).";
        var avertissement = conservee is not null;
        if (conservee is not null) message += " " + conservee;
        EditionGeste[] editions;
        if (mode == ModesReedition.Simple)
            editions = [new EditionGeste(libelle, destinataire, copie.GetValueOrDefault("NomFile") as string ?? "", EditionsV2.Phase(phase)) { IdEdition = nouvelle, Produite = true }];
        else
        {
            // Le document refait par le moteur commun (lot 1), dans la meme transaction.
            var production = await MoteurEditions.ProduireUneAsync(geste, codeGreffe, nouvelle, ct);
            if (production.Edition is { } produite)
            {
                traces.Add(production.Trace!);
                editions = [produite];
                message += " Son document est produit.";
            }
            else
            {
                editions = [];
                avertissement = true;
                message += $" Son document n'est pas produit : {production.Motif} Elle attend « {EditionsV2.Phase(phase)} ».";
            }
        }
        return new IssueGeste.Fait(message, [.. traces], [Texte(nouvelle)]) { Editions = editions, Avertissement = avertissement };
    }

    // ================================================================ SUPPRIMER

    internal static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        if (await EcrivainEditionsAttente.LigneAsync(geste, id, ct) is not { } ligne) return IssueGeste.Refuser(Inconnue(id));
        string T(string colonne) => Convert.ToString(ligne.GetValueOrDefault(colonne), CultureInfo.InvariantCulture)?.Trim() ?? "";
        var libelle = Libelle(T("LibelleDocument"), id);
        if (await MotifNonSupprimableAsync(geste, id, libelle, ct) is { } motif) return IssueGeste.Refuser(motif);
        await EcrivainEditionsAttente.SupprimerAsync(geste, id, await EditionsV2.ColonnesAsync(geste, "edi.Edition", ct), ct);
        var trace = new TraceGeste("demande", Objet(libelle, T("NomDestinataire")), Texte(id), "a supprime",
                                   new { Phase = T("Etat"), Document = T("NumeroDocument") }, null);
        return new IssueGeste.Fait($"L'édition « {libelle} » est supprimée : elle se restaure en cochant « Inclure les supprimées ».", [trace], [Texte(id)]);
    }

    // ================================================================ RESTAURER

    internal static async Task<IssueGeste> RestaurerAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        int cle;
        string auteur;
        object? supprimeeLe;
        var edition = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await geste.LireAsync(
                         "SELECT TOP (1) Id, Contenu, SupprimeePar, SupprimeeLe FROM soc.LigneSupprimee WHERE TableV3 = N'edi.Edition' AND IdLigne = @id ORDER BY Id DESC", ct,
                         new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(SupprimeeInconnue(id));
            cle = r.GetInt32(0);
            auteur = r.IsDBNull(2) ? "" : r.GetString(2).Trim();
            supprimeeLe = r.IsDBNull(3) ? null : r.GetValue(3);
            using var contenu = JsonDocument.Parse(r.GetString(1));
            foreach (var p in contenu.RootElement.EnumerateObject())
                edition[p.Name] = p.Value.ValueKind switch
                {
                    JsonValueKind.Number => p.Value.GetInt32(), JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Null => null, _ => p.Value.GetString(),
                };
        }
        // Elle revient avec un numero neuf ; ce qu'elle designait et qui a disparu depuis ne se retrouve pas.
        foreach (var propre in new[] { "Id", "TableV2", "IdV2" }) edition.Remove(propre);
        foreach (var (lien, table) in new[] { ("IdDemande", "rcs.Demande"), ("IdLigneEdition", "edi.LigneEdition"), ("IdDestinataire", "edi.DestinataireEdition"), ("IdEditionRefaite", "edi.Edition") })
            if (edition.GetValueOrDefault(lien) is { } vise)
            {
                await using var r = await geste.LireAsync($"SELECT 1 FROM {table} WHERE Id = @vise", ct, new SqlParameter("@vise", vise));
                if (!await r.ReadAsync(ct)) edition[lien] = null;
            }
        var nouvelle = await CreationV2.InsererAsync(geste, "edi.Edition", "Id", edition, ct);
        await geste.OublierSupprimeeAsync("edi.Edition", cle, ct);

        string S(string colonne) => Convert.ToString(edition.GetValueOrDefault(colonne), CultureInfo.InvariantCulture)?.Trim() ?? "";
        var libelle = Libelle(S("LibelleDocument"), id);
        var trace = new TraceGeste("demande", Objet(libelle, S("NomDestinataire")), Texte(nouvelle), "a cree", null,
                                   new { RestaureeDe = id, SupprimeePar = auteur, SupprimeeLe = supprimeeLe });
        return new IssueGeste.Fait($"L'édition « {libelle} » est restaurée (n° {nouvelle}).", [trace], [Texte(nouvelle)]);
    }

    // ================================================================ PIVOTER (SED-013)

    internal static async Task<IssueGeste> PivoterAsync(GesteEnCours geste, RotationPage demande, CancellationToken ct)
    {
        var id = demande.Id;
        if (await EcrivainEditionsAttente.LigneAsync(geste, id, ct) is not { } ligne) return IssueGeste.Refuser(Inconnue(id));
        string T(string colonne) => Convert.ToString(ligne.GetValueOrDefault(colonne), CultureInfo.InvariantCulture)?.Trim() ?? "";
        var libelle = Libelle(T("LibelleDocument"), id);
        var phase = T("Etat").ToUpperInvariant();
        if (phase.EndsWith('T')) return IssueGeste.Refuser(EnCours(libelle, phase));
        if (!RotationPdf.Angles.Contains(demande.Angle)) return IssueGeste.Refuser(RotationPdf.AngleRefuse(demande.Angle));
        var numero = T("NumeroDocument");
        if (numero.Length == 0) return IssueGeste.Refuser(RienAPivoter(libelle));

        var avecPdf = (await EditionsV2.ColonnesAsync(geste, "v2.GED_RIG", ct)).Contains("GDRG_FICHIER_PDF");
        // La ligne de la GED se designe par son numero de document (DMNED_NUM_DOCUMENT_EDITION = GDRG_NUM_DOCUMENT), comme EditionsV2.DocumentAsync
        // la lit : la GED des jeux n'a pas d'identifiant GDRG_ID_GED_RIG rempli.
        byte[]? archive = null, versionPdf = null;
        var nom = "";
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) g.GDRG_FICHIER, {(avecPdf ? "g.GDRG_FICHIER_PDF" : "NULL")} AS FichierPdf, ISNULL(g.GDRG_NOM_FICHIER, '') AS Nom
            FROM v2.GED_RIG AS g WHERE g.GDRG_NUM_DOCUMENT = @n
            """, ct, new SqlParameter("@n", numero)))
        {
            if (await r.ReadAsync(ct))
            {
                archive = r.IsDBNull(0) ? null : (byte[])r[0];
                versionPdf = r.IsDBNull(1) ? null : (byte[])r[1];
                nom = r.GetString(2).Trim();
            }
        }
        if (archive is null && versionPdf is null) return IssueGeste.Refuser(HorsGed(numero));
        // Le fichier que la visionneuse montre (EditionsV2.DocumentAsync) : celui de l'archive, sinon la version PDF.
        string? motif = null;
        var fichier = (archive is not null ? FichierGed.Extraire(archive, nom, out motif) : null) ?? versionPdf;
        if (fichier is null) return IssueGeste.Refuser(motif ?? HorsGed(numero));
        var type = FichierGed.Type(fichier);
        if (type is not null && type.StartsWith("image/", StringComparison.Ordinal)) return IssueGeste.Refuser(ImageAlEcran);
        if (type != "application/pdf") return IssueGeste.Refuser(PasUnPdf(libelle));
        if (RotationPdf.Pivoter(fichier, demande.Page, demande.Angle, out motif) is not { } pivote) return IssueGeste.Refuser(motif!);

        var parametres = new List<SqlParameter> { new("@n", numero) };
        var affectations = new List<string>();
        if (archive is not null && FichierGed.Extraire(archive, nom, out _) is not null)
        {
            affectations.Add("GDRG_FICHIER = @fichier");
            parametres.Add(new SqlParameter("@fichier", FichierGed.Remplacer(archive, nom, pivote.Pdf, out _)));
        }
        // La version PDF en cache suit le document montre : sans elle a jour, le service de fichiers de RIG v2 servirait l'ancienne.
        if (versionPdf is not null)
        {
            affectations.Add("GDRG_FICHIER_PDF = @pdf");
            parametres.Add(new SqlParameter("@pdf", pivote.Pdf));
        }
        await geste.EcrireAsync($"UPDATE v2.GED_RIG SET {string.Join(", ", affectations)} WHERE GDRG_NUM_DOCUMENT = @n", ct, [.. parametres]);
        var trace = new TraceGeste("demande", ObjetDocument(libelle, T("NomDestinataire")), Texte(id), "a modifie",
                                   new { Document = numero, Page = demande.Page, Rotation = pivote.Avant },
                                   new { Document = numero, Page = demande.Page, Rotation = pivote.Apres, Angle = demande.Angle });
        return new IssueGeste.Fait($"La page {demande.Page} du document « {libelle} » a pivoté de {demande.Angle}° : elle est enregistrée ainsi.",
                                   [trace], [Texte(id)]);
    }

    // ================================================================ OUTILS

    /// <summary>Le motif qui interdit de supprimer l'edition <paramref name="id"/> ; null si elle se supprime.</summary>
    private static async Task<string?> MotifNonSupprimableAsync(GesteEnCours geste, int id, string libelle, CancellationToken ct)
    {
        var motifs = await LecteurEditionsAttente.MotifsSuppressionAsync(geste, [id], ct);
        if (!motifs.TryGetValue(id, out var motif)) return LectureDocumentsProduits.SansDemande;
        if (motif is not null) return motif;
        return await FileCourriels.NombreAsync(geste.Base, geste.Transaction, id, ct) > 0 ? EcrivainEditionsAttente.CourrielPrepare(libelle) : null;
    }

    /// <summary>La copie, sous un numero neuf, du document <paramref name="numero"/> de la GED (GedRig.Copy) ; null s'il n'y est pas.</summary>
    private static async Task<string?> CopierDocumentGedAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        Dictionary<string, object?>? ligne = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) * FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n", ct,
                                                   new SqlParameter("@n", numero)))
        {
            if (await r.ReadAsync(ct))
            {
                ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            }
        }
        if (ligne is null) return null;
        // Une colonne vide est omise, pas copiee : un parametre NULL est un nvarchar, que SQL Server ne convertit pas en varbinary
        // (GDRG_FICHIER_PDF d'un document sans version PDF) -- omise, elle reste NULL.
        foreach (var vide in ligne.Where(c => c.Value is null).Select(c => c.Key).ToList()) ligne.Remove(vide);
        var neuf = Guid.NewGuid().ToString().ToUpperInvariant();
        ligne.Remove("GDRG_ID_GED_RIG");
        ligne["GDRG_NUM_DOCUMENT"] = neuf;
        if (ligne.ContainsKey("GDRG_LOGIN_NT_ARCHIVAGE")) ligne["GDRG_LOGIN_NT_ARCHIVAGE"] = geste.Agent.CompteWindows;
        if (ligne.ContainsKey("GDRG_DATE_ARCHIVAGE")) ligne["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant;
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", ligne, ct);
        return neuf;
    }

    private static string Libelle(string libelle, int id) => libelle.Length > 0 ? libelle : $"Édition {id}";

    /// <summary>L'objet d'une edition au journal, celui du moteur et du panneau (« l'édition « X » pour Y »), en 120 caracteres.</summary>
    private static string Objet(string libelle, string destinataire)
        => Borne($"l'édition « {libelle} » pour {(destinataire.Length > 0 ? destinataire : "le greffe")}");

    private static string ObjetDocument(string libelle, string destinataire)
        => Borne($"le document de l'édition « {libelle} » pour {(destinataire.Length > 0 ? destinataire : "le greffe")}");

    private static string Borne(string objet) => objet.Length > 120 ? objet[..120] : objet;

    private static string Texte(int id) => id.ToString(CultureInfo.InvariantCulture);
}
