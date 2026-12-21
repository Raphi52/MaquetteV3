using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE MOTEUR COMMUN DES DOCUMENTS DU GREFFE (SED-001, lot 1 du plan-78e3a1ea, 18/12/2026, fil chef conv-892) : le SEUL chemin par lequel
/// la V3 fabrique un document. Une edition (v2.DEMANDE_EDITION) devient un PDF : sa maquette Word du greffe (v2.MAQUETTE, document .docx de
/// GED_RIG) est fusionnee avec ses donnees (<see cref="FusionMaquette"/>), mise en page (<see cref="RenduPdf"/>), rangee dans GED_RIG et
/// attachee a l'edition (DMNED_NUM_DOCUMENT_EDITION), qui avance de phase. Avant ce lot, la V3 posait les editions dans la file et attendait
/// le service d'edition de RIG v2 : aucun document n'etait fabrique (constat de fin du plan precedent).
///
/// POINTS D'ENTREE, pour les autres lots (decision notee au plan) :
///   - <see cref="ProduireAsync"/> : les editions choisies, dans la transaction d'un geste (route RoutesEditions.Produire, ModuleEditions.cs) ;
///   - <see cref="ProduireUneAsync"/> : une edition, dans le geste d'un autre ecrivain qui vient de la poser (EditionsV2.DemandeEditionAsync
///     ou DemandeEditionWordAsync) : il ajoute sa trace et son EditionGeste a son propre resultat ;
///   - <see cref="Fabriquer"/> : la maquette et les donnees en PDF, sans base (bancs, apercus).
/// Les donnees viennent du flux de l'edition s'il est dans la GED (DMNED_NUM_DOCUMENT_FLUX : celui qu'un ecrivain a pose par
/// EditionsV2.FluxAsync, ou celui de RIG v2), sinon de l'extracteur de son entite source (ExtracteursEdition.cs), que la V3 range alors
/// dans la GED comme RIG v2 (PlugIn_E_FUSION_RIG.Extraire, SetFichierFlux).
///
/// SOURCE (ancien RIG), le service d'edition RigEditionLot2 : extraction (Extraction\PlugIn_E_FUSION_RIG.cs), generation
/// (Generation\PlugIn_G_FUSION_RIG.cs : maquette, flux, fusion, SetFichierEdition) puis la phase (PlugIn_G.ChangementPhaseFinTraitement et
/// OutilsGeneral.SetPhaseGenere, :75-85 : « G » si l'edition s'affiche avant impression, sinon « P » prete a imprimer si elle s'imprime,
/// sinon « E » emise). Le service ne prend que les editions a extraire (C) ou a fusionner (I) ; une edition en erreur (CZ, IZ, GZ) se relance.
/// ECARTS NOMMES (docs\reconstruction\editions-moteur.md) : RIG v2 produit un .doc, la V3 un PDF ; une edition qui ne se produit pas reste
/// telle quelle avec son motif (RIG v2 la passe en IZ et ecrit le journal des evenements) ; seuls les types FUSION_RIG et FUSION_ASPOSE (une
/// maquette Word) sont produits -- les etats Crystal, factures, bordereaux, Kbis et emissions simples restent au service de RIG v2.
/// </summary>
internal static class MoteurEditions
{
    /// <summary>Les types de generation qu'une maquette Word produit (DemandeEdition.eTypeGeneration).</summary>
    internal static readonly string[] TypesProduits = ["FUSION_RIG", "FUSION_ASPOSE"];

    /// <summary>Les phases que le service d'edition prend : a extraire, a fusionner, et leurs erreurs (relance).</summary>
    private static readonly string[] PhasesProduisibles = ["", "C", "I", "CZ", "IZ", "GZ"];

    /// <summary>Le document d'une edition produit : l'edition (pour le tableau des editions), sa trace au journal des gestes.</summary>
    internal sealed record Production(int Id, EditionGeste? Edition, TraceGeste? Trace, string? Motif, int Pages = 0, string? Document = null);

    /// <summary>
    /// Produit les editions <paramref name="ids"/> du greffe <paramref name="codeGreffe"/> dans la transaction de <paramref name="geste"/> :
    /// Fait des qu'un document est produit (les autres en erreurs de ligne, leur motif) ; refuse, rien d'ecrit, si aucun ne l'est.
    /// </summary>
    internal static async Task<IssueGeste> ProduireAsync(GesteEnCours geste, string codeGreffe, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var productions = new List<Production>();
        foreach (var id in ids.Distinct()) productions.Add(await ProduireUneAsync(geste, codeGreffe, id, ct));
        var erreurs = productions.Where(p => p.Edition is null)
                                 .Select(p => IssueGeste.Ligne(p.Id.ToString(CultureInfo.InvariantCulture), p.Motif ?? "Le document n'est pas produit."))
                                 .ToArray();
        var faites = productions.Where(p => p.Edition is not null).ToList();
        if (faites.Count == 0)
            return erreurs.Length == 0 ? IssueGeste.Refuser("Aucune édition à produire.") : IssueGeste.Refuser(erreurs);
        var message = faites.Count == 1 ? "1 document produit." : $"{faites.Count} documents produits.";
        if (erreurs.Length > 0) message += $" {erreurs.Length} non produit{(erreurs.Length > 1 ? "s" : "")} : voir le motif de chaque ligne.";
        return new IssueGeste.Fait(message, [.. faites.Select(p => p.Trace!)], [.. faites.Select(p => p.Id.ToString(CultureInfo.InvariantCulture))])
        {
            Editions = [.. faites.Select(p => p.Edition!)],
            Erreurs = erreurs,
            Avertissement = erreurs.Length > 0,
        };
    }

    /// <summary>
    /// Produit le document de l'edition <paramref name="id"/> dans la transaction de <paramref name="geste"/> : son PDF dans GED_RIG, l'edition
    /// avancee de phase. Rend la production (Edition, Trace) ou son motif (rien d'ecrit).
    /// </summary>
    internal static async Task<Production> ProduireUneAsync(GesteEnCours geste, string codeGreffe, int id, CancellationToken ct)
    {
        var e = await LireAsync(geste.Base, geste.Transaction, id, ct);
        if (e is null) return new Production(id, null, null, $"L'édition {id} n'existe pas dans la base du greffe.");
        if (e.NumeroDocument.Length > 0) return new Production(id, null, null, $"Le document de l'édition « {e.Libelle} » est déjà produit.");
        if (!PhasesProduisibles.Contains(e.Phase))
            return new Production(id, null, null, e.Phase.EndsWith('T')
                ? $"L'édition « {e.Libelle} » est en cours de traitement ({EditionsV2.Phase(e.Phase)}) : elle ne se produit pas deux fois."
                : $"L'édition « {e.Libelle} » est {EditionsV2.Phase(e.Phase)} : elle ne se produit plus.");

        var fabrication = await FabriquerAsync(geste.Base, geste.Transaction, codeGreffe, e, geste.Maintenant, geste.Agent.NomAffiche, ct);
        if (fabrication.Pdf is null) return new Production(id, null, null, fabrication.Motif);

        // Le flux compose par la V3 va dans la GED, comme RIG v2 range le sien (SetFichierFlux) : le document se refait a l'identique.
        string? numeroFlux = null;
        if (fabrication.FluxCompose is { } flux)
            numeroFlux = await EditionsV2.FluxAsync(geste, DonneesEdition.Texte(flux), ct);
        var numero = await RangerAsync(geste, fabrication.Pdf, fabrication.Pages, ct);
        // SED-009 (lot 15) : le document produit est range dans la GED du greffe, avec son affaire, dans la meme transaction.
        await Ged.GedGreffe.RangerProduitAsync(geste, id, e.Libelle, e.EntiteSource, e.IdSource, numero, fabrication.Pages, fabrication.Pdf.Length, ct);
        var phase = e.AfficherAvantImpression ? "G" : e.Impression ? "P" : "E";
        var ecrites = await geste.EcrireAsync("""
            UPDATE v2.DEMANDE_EDITION
            SET DMNED_NUM_DOCUMENT_EDITION = @n, DMNED_PHASE_TRAITEMENT = @p, DMNED_NUM_DOCUMENT_FLUX = COALESCE(@f, DMNED_NUM_DOCUMENT_FLUX)
            WHERE DMNED_ID_DMNED = @id AND DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, ct, new SqlParameter("@n", numero), new SqlParameter("@p", phase), new SqlParameter("@f", (object?)numeroFlux ?? DBNull.Value),
            new SqlParameter("@id", id));
        if (ecrites != 1) throw new InvalidOperationException($"L'édition {id} a reçu un document pendant sa production.");
        // La famille et l'objet des editions au journal des gestes, ceux du tableau des editions (EcrivainEditionsAttente) ; l'objet tient en 120.
        var objet = $"l'édition « {e.Libelle} » pour {(e.Destinataire.Length > 0 ? e.Destinataire : "le greffe")}";
        var trace = new TraceGeste("demande", objet.Length > 120 ? objet[..120] : objet, id.ToString(CultureInfo.InvariantCulture), "a modifie",
                                   new { Phase = e.Phase, Document = (string?)null },
                                   new { Phase = phase, Document = numero, Pages = fabrication.Pages, Maquette = e.Maquette });
        var edition = new EditionGeste(e.Libelle, e.Destinataire, e.Lot, EditionsV2.Phase(phase)) { IdEdition = id, Produite = true };
        return new Production(id, edition, trace, null, fabrication.Pages, numero);
    }

    /// <summary>Une edition telle que le moteur la lit.</summary>
    internal sealed record LigneEdition(int Id, string Phase, string Libelle, string Maquette, string TypeGeneration, string NumeroDocument,
                                        string NumeroFlux, string EntiteSource, string IdSource, string Destinataire, string Adresse,
                                        string Reference, string? NumeroDemande, bool Impression, bool AfficherAvantImpression, string Lot,
                                        string ProcessusFlux);

    /// <summary>L'edition <paramref name="id"/> ; null si elle n'existe pas.</summary>
    internal static async Task<LigneEdition?> LireAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var demande = await DonneesEdition.TableAsync(cn, tx, "v2.DEMANDE", ct);
        await using var cmd = new SqlCommand($"""
            SELECT e.DMNED_ID_DMNED, ISNULL(e.DMNED_PHASE_TRAITEMENT, ''), ISNULL(e.DMNED_LIBELLE_DOCUMENT, ''), ISNULL(e.DMNED_CODE_MAQUETTE, ''),
                   ISNULL(e.DMNED_TYPE_GENERATION, ''), ISNULL(e.DMNED_NUM_DOCUMENT_EDITION, ''), ISNULL(e.DMNED_NUM_DOCUMENT_FLUX, ''),
                   ISNULL(e.DMNED_CODE_ENTITE_SOURCE, ''), ISNULL(e.DMNED_VALEUR_ID_SOURCE, ''), ISNULL(e.DMNED_DESIGNATION_DESTINATAIRE, ''),
                   ISNULL(e.DMNED_BLOC_ADRESSE_DESTINATAIRE, ''), ISNULL(e.DMNED_REFERENCE_DESTINATAIRE, ''),
                   {(demande ? "(SELECT d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d WHERE d.DMND_ID_DMND = e.DMNED_ID_DMND)" : "NULL")},
                   ISNULL(e.DMNED_IMPRESSION, 0), ISNULL(e.DMNED_AFF_AVANT_IMPRESSION, 0), ISNULL(e.DMNED_LOT, ''), ISNULL(e.DMNED_CODE_PROCESSUS, '')
            FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_ID_DMNED = @id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        return new LigneEdition(r.GetInt32(0), S(1).ToUpperInvariant(), S(2), S(3), S(4).ToUpperInvariant(), S(5), S(6), S(7), S(8), S(9), S(10), S(11),
                                r.IsDBNull(12) ? null : S(12), Convert.ToBoolean(r.GetValue(13), CultureInfo.InvariantCulture),
                                Convert.ToBoolean(r.GetValue(14), CultureInfo.InvariantCulture), S(15), S(16));
    }

    /// <summary>Le PDF fabrique (et ses pages) ; <see cref="FluxCompose"/> : le flux que la V3 a compose, a ranger ; sans PDF, le motif.</summary>
    internal sealed record Fabrication(byte[]? Pdf, int Pages, XElement? FluxCompose, string? Motif);

    /// <summary>
    /// FABRIQUE le PDF de l'edition <paramref name="e"/> sans rien ecrire : maquette, donnees (flux de la GED ou de l'extracteur, valeurs du
    /// greffe et du destinataire), fusion, mise en page. Un refus porte le motif de RIG v2 quand il en a un.
    /// </summary>
    internal static async Task<Fabrication> FabriquerAsync(SqlConnection cn, SqlTransaction? tx, string codeGreffe, LigneEdition e, DateTime maintenant,
                                                           string nomAgent, CancellationToken ct)
    {
        if (!TypesProduits.Contains(e.TypeGeneration))
            return new Fabrication(null, 0, null, e.TypeGeneration.Length == 0
                ? $"L'édition « {e.Libelle} » n'a pas de type de génération : RIG v3 ne sait pas quel document produire."
                : $"Le type de génération {e.TypeGeneration} n'est pas produit par RIG v3 (seules les maquettes Word : {string.Join(", ", TypesProduits)}).");
        var (maquette, motifMaquette) = await DonneesEdition.MaquetteAsync(cn, tx, e.Maquette, ct);
        if (maquette is null) return new Fabrication(null, 0, null, motifMaquette);

        var greffe = await DonneesEdition.GreffeAsync(cn, tx, codeGreffe, maintenant, e.Destinataire, e.Adresse, e.Reference, ct);
        XElement? fluxCompose = null;
        var flux = await DonneesEdition.FluxAsync(cn, tx, e.NumeroFlux, ct);
        if (flux is null)
        {
            if (ExtracteursEdition.De(e.EntiteSource) is not { } extracteur)
                return new Fabrication(null, 0, null, e.EntiteSource.Length == 0
                    ? "On a pas de flux de donnees : l'édition n'a ni fichier de données ni entité source."
                    : $"On a pas de flux de donnees : RIG v3 ne compose pas encore les données de l'entité « {e.EntiteSource} » "
                      + $"(entités lues : {string.Join(", ", ExtracteursEdition.Entites)}).");
            var (etapes, motif) = await extracteur.ExtraireAsync(cn, tx, e.IdSource, ct);
            if (etapes is null) return new Fabrication(null, 0, null, motif);
            var parametres = await DonneesEdition.ParametresEditionAsync(cn, tx, ct);
            fluxCompose = DonneesEdition.Document(e.ProcessusFlux.Length > 0 ? e.ProcessusFlux : e.EntiteSource);
            fluxCompose.Add(etapes);
            fluxCompose.Add(ExtracteursEdition.InfoGeneral(parametres, greffe, codeGreffe, e.NumeroDemande, nomAgent, maintenant));
            flux = fluxCompose;
        }
        try
        {
            var (pdf, pages) = Fabriquer(maquette, new DonneesFusion(greffe, flux));
            return new Fabrication(pdf, pages, fluxCompose, null);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or InvalidOperationException)
        {
            // « Une erreur est survenue pendant la fusion Aspose des maquettes lot 2 » (FusionDocx, :180) : la maquette ne se lit pas.
            return new Fabrication(null, 0, null, $"Une erreur est survenue pendant la fusion de la maquette ({e.Maquette}) : {ex.Message}");
        }
    }

    /// <summary>La maquette <paramref name="maquette"/> (.docx) fusionnee avec <paramref name="donnees"/>, en PDF, et son nombre de pages.</summary>
    internal static (byte[] Pdf, int Pages) Fabriquer(byte[] maquette, DonneesFusion donnees)
        => RenduPdf.Rendre(FusionMaquette.Fusionner(maquette, donnees));

    /// <summary>Le PDF dans GED_RIG, comme GedRig.CreateGedRig de RIG v2 : une archive ZIP du fichier « &lt;guid&gt;.pdf », reference
    /// DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION. Rend son numero de document.</summary>
    private static async Task<string> RangerAsync(GesteEnCours geste, byte[] pdf, int pages, CancellationToken ct)
    {
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        var nom = $"{numero}.pdf";
        byte[] archive;
        using (var memoire = new MemoryStream())
        {
            using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
            using (var entree = zip.CreateEntry(nom, CompressionLevel.Optimal).Open())
                entree.Write(pdf);
            archive = memoire.ToArray();
        }
        var valeurs = new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numero, ["GDRG_EXTENSION"] = "pdf", ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = nom,
            ["GDRG_REFERENCE"] = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION",
            ["GDRG_LOGIN_NT_ARCHIVAGE"] = geste.Agent.CompteWindows, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        };
        if ((await EditionsV2.ColonnesAsync(geste, "v2.GED_RIG", ct)).Contains("GDRG_NB_PAGE")) valeurs["GDRG_NB_PAGE"] = pages;
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", valeurs, ct);
        return numero;
    }
}
