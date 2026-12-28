using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QU'UN EVENEMENT SURVENU D'UNE AFFAIRE PORTE EN PLUS DE LUI-MEME, et que la modification d'une affaire (MJUD) ou d'une procedure (MPC) enregistre avec lui
/// (lot 38 du plan-9ec7f16d, 25/12/2026) :
///   1. SON DEPOT ET SON CERTIFICAT (OPE_DEPOT.cs:174-276, « Dépôt Instance ») : un code « avec depot » (R_CODEEVEPRO_AVEC_DEPOT) sur un evenement neuf d'une instance cree
///      le depot -- la meme ligne DEPOT_PC, le meme numero et le meme certificat que sur une procedure : DepotsPcV2 fait tout, seuls changent la categorie
///      (R_CODEEVEPRO_CATEGORIE_DEPOT_INS), la piece (R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES) et le parametre du certificat (DEPOT_INS ; DEPOT_INSPR pour une prevention, :243-249).
///      Mesure : 2 433 demandes de RIG_DEV depuis 2025 ;
///   2. SA PIECE NUMERISEE (OPE_EVENEMENT.DoGenererLesDemandesEditions, :109-133) : le document scanne, archive au passage du batch (EcrivainSuiviIp.PoserEnAttenteAsync), et une edition par
///      destinataire que l'agent coche au tableau des editions. Imprimee sur papier, non imprimee au coffre ;
///      Les pieces DEJA archivees que l'agent envoie avec la modification : PiecesAffaireV2.cs ;
///   3. LES LIENS DE LA DEMANDE (<see cref="LierAuxSourcesAsync"/>) : une demande est liee a l'evenement (2V), au depot (2D) et a la publicite (2U) dont elle porte une edition.
/// </summary>
internal static class DepotsInstanceV2
{
    /// <summary>Le parametre du certificat de depot d'une instance, et celui d'une instance de prevention (OPE_DEPOT.cs:244-249).</summary>
    internal const string ParametreInstance = "DEPOT_INS", ParametreInstancePrevention = "DEPOT_INSPR";

    /// <summary>Les destinataires du certificat, coches au tableau des editions de RIG v2 ; vide : le document interne.</summary>
    internal const string ChampDestinatairesCertificat = "Destinataires du certificat";

    internal const string ChampPiece = "Pièce numérisée", ChampDestinatairesPiece = "Destinataires de la pièce";

    /// <summary>Le code <paramref name="code"/> tel qu'il depose sur une INSTANCE ; null s'il n'y depose pas (ou dans une base de banc sans ces colonnes).</summary>
    internal static async Task<DepotsPcV2.CodeAvecDepot?> CodeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var col = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        if (!col.Contains("R_CODEEVEPRO_AVEC_DEPOT") || !col.Contains("R_CODEEVEPRO_CATEGORIE_DEPOT_INS")) return null;
        if (await DepotsPcV2.CodeAsync(geste, code, ct, avecDepot: false) is not { } lu) return null;
        await using var r = await geste.LireAsync($"""
            SELECT c.R_CODEEVEPRO_CATEGORIE_DEPOT_INS AS Categorie, cd.TypeNumeroDepot AS Serie,
                   CONVERT(bit, ISNULL({(col.Contains("R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES") ? "c.R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES" : "0")}, 0)) AS Piece
            FROM v2.CODE_EVE_PRO AS c LEFT JOIN rcs.CategorieDepot AS cd ON cd.Code = c.R_CODEEVEPRO_CATEGORIE_DEPOT_INS
            WHERE c.R_CODEEVEPRO_VALEUR = @c AND c.R_CODEEVEPRO_AVEC_DEPOT = 1
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct)
            ? lu with { AvecDepot = true, Categorie = FormeLigne.Texte(r, "Categorie").Trim(), SerieDepot = FormeLigne.Texte(r, "Serie").Trim() is { Length: > 0 } s ? s : null, PieceNumerisee = r["Piece"] is true }
            : null;
    }

    /// <summary>Les destinataires saisis, une ligne « CODE » ou « CODE/valeur » chacun, dans l'ordre de la liste ; ou le refus de la premiere ligne fausse. « DI » : le document interne.</summary>
    internal static (List<EditionsEvenementV2.Destinataire>? Retenus, string? Refus) Retenir(IReadOnlyList<EditionsEvenementV2.Destinataire> liste, string saisie, string deQuoi)
    {
        var retenus = new List<EditionsEvenementV2.Destinataire>();
        foreach (var ligne in DepotsPcV2.Lignes(saisie))
        {
            if (ligne.Equals("DI", StringComparison.OrdinalIgnoreCase)) { retenus.Add(new EditionsEvenementV2.Destinataire { ParDefaut = "1" }); continue; }
            var barre = ligne.IndexOf('/', StringComparison.Ordinal);
            var code = (barre < 0 ? ligne : ligne[..barre]).Trim();
            var valeur = barre < 0 ? null : ligne[(barre + 1)..].Trim();
            var trouves = liste.Where(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase) && (valeur is null || e.Valeur.Equals(valeur, StringComparison.OrdinalIgnoreCase)))
                               .DistinctBy(e => (e.Code, e.Valeur)).ToList();
            if (trouves.Count > 1)
                return (null, $"Plusieurs destinataires « {code.ToUpperInvariant()} » dans la liste {deQuoi} : précisez lequel -- {string.Join(", ", trouves.Select(e => $"{e.Code}/{e.Valeur} ({e.Libelle})"))}.");
            if (trouves.Count == 0)
                return (null, $"Aucun destinataire « {ligne} » dans la liste {deQuoi} (ses destinataires : {string.Join(", ", liste.Select(e => e.Code).Where(c => c.Length > 0).Distinct())}).");
            if (!retenus.Any(e => e.Code == trouves[0].Code && e.Valeur == trouves[0].Valeur)) retenus.Add(trouves[0]);
        }
        return (retenus, null);
    }

    /// <summary>Les destinataires que l'agent garde pour les editions de l'evenement, coches au tableau des editions de RIG v2 ; vide : ceux du reglage de chaque edition.</summary>
    internal const string ChampDestinatairesEditions = "Destinataires des éditions", AucunDestinataire = "Aucun";

    /// <summary>Le choix de « Destinataires des éditions » : null sans saisie (ceux du reglage), vide pour « Aucun », sinon les destinataires choisis ; un destinataire hors de la liste de l'affaire est
    /// refuse. EditionsEvenement.Choisir les coche. Mesure : la proposition d'AVISMJJC au « PC » n'est jamais gardee, une 2CONCEC garde souvent un seul destinataire.</summary>
    internal static async Task<(IReadOnlyList<EditionsEvenementV2.Destinataire>? Choisis, string? Refus)> ChoisisAsync(string saisie, Func<Task<List<EditionsEvenementV2.Destinataire>>> liste, string deQuoi)
    {
        if (saisie.Length == 0) return (null, null);
        if (saisie.Equals(AucunDestinataire, StringComparison.OrdinalIgnoreCase)) return ([], null);
        var (lignes, volets) = (new List<string>(), new List<string>());
        foreach (var ligne in DepotsPcV2.Lignes(saisie))
        {
            if (ligne.Equals(EditionsEvenementV2.Destinataire.CodeBarre, StringComparison.OrdinalIgnoreCase)) { lignes.Add("DI"); volets.Add(EditionsEvenementV2.Destinataire.CodeBarre); continue; }
            var volet = new[] { EditionsEvenementV2.Destinataire.SansImprime, EditionsEvenementV2.Destinataire.ImprimeSeul }.FirstOrDefault(v => ligne.EndsWith(" " + v, StringComparison.OrdinalIgnoreCase)) ?? "";
            lignes.Add(volet.Length == 0 ? ligne : ligne[..^volet.Length].Trim());
            volets.Add(volet);
        }
        var destinataires = await liste();
        var retenus = new List<EditionsEvenementV2.Destinataire>();
        for (var k = 0; k < lignes.Count; k++)
        {
            var (lus, refus) = Retenir(destinataires, lignes[k], deQuoi);
            if (lus is null) return (null, refus);
            foreach (var d in lus) { var copie = d.Copie(); copie.Volet = volets[k]; retenus.Add(copie); }
        }
        return (retenus, null);
    }

    /// <summary>La piece numerisee d'un evenement neuf, controlee avant toute ecriture : le document et ses destinataires.</summary>
    internal sealed record PiecePrevue(EcrivainSuiviIp.DocumentScanne Document, IReadOnlyList<EditionsEvenementV2.Destinataire> Destinataires);

    /// <summary>Le document <paramref name="numero"/> et ses destinataires ; sinon le champ fautif et son message. Rien de saisi : (null, null, null).</summary>
    internal static async Task<(PiecePrevue? Piece, string? Champ, string? Refus)> PieceAsync(GesteEnCours geste, string numero, string destinataires,
        Func<Task<List<EditionsEvenementV2.Destinataire>>> liste, string deQuoi, CancellationToken ct)
    {
        if (numero.Length == 0)
            return destinataires.Length == 0 ? (null, null, null) : (null, ChampPiece, $"« {ChampPiece} » : indiquez le n° du document à envoyer à ces destinataires.");
        var (doc, refusDoc) = await EcrivainSuiviIp.DocumentScanneAsync(geste, numero, ct);
        if (doc is null) return (null, ChampPiece, refusDoc);
        if (destinataires.Length == 0) return (new PiecePrevue(doc, [new EditionsEvenementV2.Destinataire { ParDefaut = "1" }]), null, null);
        var (retenus, refus) = Retenir(await liste(), destinataires, deQuoi);
        return retenus is null ? (null, ChampDestinatairesPiece, refus) : (new PiecePrevue(doc, retenus), null, null);
    }

    /// <summary>
    /// La piece sur l'evenement (sa nature et son deposant sont ceux de son code, deja poses), sa ligne d'attente d'archivage, puis une edition par destinataire : « nom du fichier date », non
    /// imprimee au document interne ni au coffre, imprimee sur papier. <paramref name="porteur"/> :
    /// « l'instance » ou « la PC », pour le commentaire du batch. L'edition est repointee sur le document archive par le batch de RIG v2 (TraitementDiffereOCR.cs:390-500).
    /// </summary>
    internal static async Task<string> EcrirePieceAsync(GesteEnCours geste, int idDemande, int idEvenement, string codeEve, DateTime date, string numero, string porteur, PiecePrevue piece, CancellationToken ct,
        string? numeros = null)
    {
        await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_AVEC_PIECE_NUMERISE = 1 WHERE EVNPR_ID_EVNPR = @e", ct, new SqlParameter("@e", idEvenement));
        var source = await RelancesRsurv.Scalaire(geste, "SELECT EVNPR_NUMERO_SOURCE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @e", ct, new SqlParameter("@e", idEvenement)) as string ?? "";
        var doc = piece.Document;
        var (numeroGed, idAttente) = await EcrivainSuiviIp.PoserEnAttenteAsync(geste, doc, "VITOC_NUM_SOURCE_EVENEMENT", source,
            $"Ientite : {numero} - Evt : {source} - Libelle : {numero} - Evènement sur {porteur} : {codeEve} - {date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}", ct);
        var libelle = $"{doc.NomFichier} {(doc.Creation is { } c ? c.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) : "")}".Trim();
        numeros ??= await RelancesRsurv.Scalaire(geste, "SELECT Numeros AS DMND_LES_NUMEROS FROM rcs.Demande WHERE Id = @d", ct, new SqlParameter("@d", idDemande)) as string;
        foreach (var d in piece.Destinataires)
        {
            static object? Nul(string s) => s.Length == 0 ? null : s;
            var coffre = d.NomCoffre.Length > 0;
            await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle, "VIDI_IDX_TMP_OCR", idAttente.ToString(CultureInfo.InvariantCulture),
                null, null, ct, new Dictionary<string, object?>
                {
                    ["DMNED_IMPRESSION"] = !d.EstDocumentInterne && !coffre, ["DMNED_NUM_DOCUMENT_EDITION"] = numeroGed, ["DMNED_TYPE_DESTINATAIRE"] = "ENTITE",
                    ["DMNED_CODE_ENTITE_DESTINATAIRE"] = Nul(d.Code), ["DMNED_VALEUR_ID_DESTINATAIRE"] = Nul(d.Valeur),
                    ["DMNED_DESIGNATION_DESTINATAIRE"] = d.EstDocumentInterne ? EditionsEvenementV2.DocumentInterne : d.Libelle, ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = Nul(d.Adresse),
                    ["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = Nul(d.Email), ["DMNED_REFERENCE_DESTINATAIRE"] = d.Reference, ["DMNED_NOM_COFFRE_FORT"] = Nul(d.NomCoffre),
                    ["DMNED_ENVOI_AU_COFFRE"] = coffre, ["DMNED_CODE_CFECP"] = coffre ? EditionsEvenementV2.NatureCoffreParDefaut : null, ["DMNED_LES_NUMEROS"] = numeros,
                });
        }
        return $"pièce numérisée n° {doc.Id} jointe à l'événement, {piece.Destinataires.Count} édition{(piece.Destinataires.Count > 1 ? "s" : "")}, en attente d'archivage";
    }

    /// <summary>
    /// LES LIENS QUE RIG v2 POSE DU FAIT DES EDITIONS : la demande porte le nature de chaque entite source de ses editions (DICO_CHEMIN) -- 2V l'evenement (EVT_PROC), 2D le depot
    /// (DEPOT_PC), 2U la publicite (PUBLICITE), 2C l'annonce (BODACC). Une ligne par nature : a plusieurs evenements, le premier (RIG_DEV : 387 demandes sur 667 ; jamais deux 2V ni deux 2D). Mesure dans RIG_DEV, demandes MPC et MJUD validees depuis 2025 (groupes de 15 et plus) :
    /// 4 729 demandes ont une edition d'evenement, toutes ont 2V, et aucune autre ; 2D de meme avec le certificat. La decision (2W) est deja posee par sa creation (EtapesInstanceV2.EditionsAsync).
    /// </summary>
    internal static async Task LierAuxSourcesAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        foreach (var (entite, nature, table, id, numero) in new[]
                 {
                     ("DEPOT_PC", DemandesRcs.DepotProcedure, "v2.DEPOT_PC", "DPTPC_ID_DPTPC", "DPTPC_NUMERO_SOURCE"), ("EVT_PROC", DemandesRcs.Evenement, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", "EVNPR_NUMERO_SOURCE"),
                     ("BODACC", DemandesRcs.AnnonceBodacc, "v2.BODACC", "BDCCR_ID_BDCRC", "BDCCR_NUMERO_SOURCE"), ("PUBLICITE", DemandesRcs.AnnonceJournal, "v2.PUBLICITE", "PBLCT_ID_PBLCT", "PBLCT_NUMERO_SOURCE"),
                 })
        {
            if (await EditionsV2.ColonnesAsync(geste, table, ct) is var col && !(col.Contains(numero) && col.Contains(id))) continue;
            var valeurs = new List<string>();
            await using (var r = await geste.LireAsync($"""
                SELECT TOP (1) s.{id} FROM v2.DEMANDE_EDITION AS e JOIN {table} AS s ON s.{numero} = e.DMNED_VALEUR_ID_SOURCE
                WHERE e.DMNED_ID_DMND = @d AND e.DMNED_CODE_ENTITE_SOURCE = @s
                  AND NOT EXISTS (SELECT 1 FROM rcs.DemandeObjet AS x WHERE x.IdDemande = @d AND x.Nature = @q)
                ORDER BY e.DMNED_ID_DMNED
                """, ct, new SqlParameter("@d", idDemande), new SqlParameter("@s", entite), new SqlParameter("@q", nature)))
                while (await r.ReadAsync(ct)) valeurs.Add(Convert.ToString(r[0], CultureInfo.InvariantCulture)!);
            await EditionsV2.LierAsync(geste, idDemande, null, valeurs.Select(v => (nature, v)), ct);
        }
    }
}
