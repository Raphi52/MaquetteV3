using System.Globalization;
using System.IO.Compression;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Délibérés » (PROC_LISTE_DELIBERES) : « Editer le résultat » écrit le document Word de la liste et le met dans la FILE DES EDITIONS.
/// Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurListeDeliberes.cs (Id = « instance|reference|duree|types|enrolement|juge »). Plan « RIG v3
/// complet, mesure par le banc du parcours complet », lot 1, 28/11/2026 ; document complet, lot 18 du plan-0b5d53ce (05/12/2026).
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\Judiciaire\Exe\PROC_LISTE_DELIBERES\frmListeDelibere.cs -- un programme sans demande ni
/// ecriture en base :
///   - « Editer le résultat » (EDITER, :51-54 ; tbListeDelib_ButtonClick, :593-597) ouvre un document Word des lignes du resultat
///     (AfficherWord, :263-322), titre « Liste affaires (&lt;types&gt;) en cours au &lt;reference&gt; et en délibéré depuis plus de &lt;n&gt;
///     jours » (:277, TypeInstanceGenererTitreWord :375-396). Le bouton n'est actif qu'avec au moins une ligne (:135-139) : sans ligne, refus ;
///   - « Délibérés repoussés non rendus » (EXCEL, :60-61 ; _GenererExcelDeliberer, :568-590) lance EXECUTE_EXCEL sur sa propre requete
///     (Resources\SQL_DeliberesRepoussesNonRendus.txt, sans rapport avec les lignes affichees) : un classeur sur le poste. RIG v3 ne
///     produit pas de classeur : refuse, dit -- comme « Éditer les détails » du suivi de dematerialisation (EcrivainSuiviDematerialisation.cs).
/// LA V3 : le document est écrit ici (DocumentWord.cs) à partir des lignes du geste, par la requête de la liste (LecteurListeDeliberes.RequeteDocument) :
/// l'en-tête (titre, « Juge de l'affaire : », « (Affaires enrôlées après le …) » quand ils sont cochés, :278-286), « Total : n », puis le tableau aux
/// colonnes de la grille de RIG v2 (Entetes ; toutes cochées à l'ouverture, :68-74). Il est rangé en GED (RangerAsync), et l'édition le porte
/// (DMNED_NUM_DOCUMENT_EDITION, phase « E », générée, comme TitreExecutoireV2) : « Ouvrir » de la file des éditions l'ouvre dans Word
/// (EditionsV2.DocumentAsync). Une édition de la V3 est une demande dans la file des éditions (décision du plan, EditionsV2.SansParametre).
/// Les colonnes ne se choisissent pas à l'écran : toutes, comme à l'ouverture de RIG v2 ; le document n'est pas imprimé (DMNED_IMPRESSION = non).
/// Trace : famille « demande », l'edition creee, « a cree ».
/// </summary>
internal sealed class EcrivainListeDeliberes : IEcrivainEcran
{
    public string Procedure => "PROC_LISTE_DELIBERES";
    public string Ecran => "Délibérés";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur (Surveiller.cs), au mot pres (frmListeDelibere.cs:53, :61).</summary>
    internal const string Editer = "Editer le résultat", Repousses = "Délibérés repoussés non rendus";

    /// <summary>
    /// Les colonnes du tableau, dans l'ordre de la grille de RIG v2 (frmListeDelibere.Designer.cs:120-205) : numLigne n'a pas de titre
    /// (HeaderText vide), les autres ont celui de RIG v2 (N° Role, N° Joint, ...). Toutes cochées à l'ouverture (frmListeDelibere.cs:68-74).
    /// </summary>
    internal static readonly string[] Entetes =
        ["", "N° Role", "N° Joint", "NomAffaire", "Date Délib", "Code Plum.", "Durée Delib", "Type DJ prévue", "Date prev.", "Juge", "Localisation"];

    internal const string SansLigne = "« Editer le résultat » n'est actif qu'avec au moins un délibéré à l'écran : RIG v2 le grise sans résultat.";
    internal const string ClasseurNonRepris =
        "« Délibérés repoussés non rendus » ouvre un classeur Excel sur le poste (EXECUTE_EXCEL de RIG v2) : RIG v3 ne produit pas de classeur, rien n'est édité.";
    internal const string LigneDisparue = "Une affaire de la liste n'est plus dans la base du greffe : relancez la recherche.";

    /// <summary>Les criteres de la recherche qui a produit les lignes (LecteurListeDeliberes.IdLigne) : toutes les lignes d'un geste en ont les memes.</summary>
    private sealed record CriteresLigne(DateTime Reference, int Duree, string Types, DateTime? Enrolement, string Juge);

    /// <summary>Une ligne du geste : son instance, et les criteres de la recherche.</summary>
    private readonly record struct LigneId(int Instance, CriteresLigne Criteres);

    // fix-ok: extension, pas un correctif (lot 18 du plan-0b5d53ce, 05/12/2026) -- cause mesuree : l'ancien geste ne rangeait aucun document (sa
    // son en-tete ne reprenait pas le contenu du Word, frmListeDelibere.cs:263-322, absent de la V3) ; le document est fabrique ici (DocumentWord),
    // rendu par le banc (PROC_LISTE_DELIBERES.gestes, blocs 3 et 5 : document relu ligne a ligne, phase E, GED docx).
    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom == Repousses) return IssueGeste.Refuser(ClasseurNonRepris);
        if (geste.Demande.Nom != Editer) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {geste.Demande.Nom}.");
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser(SansLigne);

        // Les lignes : « instance|reference|duree|types|enrolement|juge » (LecteurListeDeliberes.IdLigne), toutes de la meme recherche.
        var lues = geste.Demande.Ids.Select(Lire).ToArray();
        if (lues.Any(l => l is null) || lues.Select(l => l!.Value.Criteres).Distinct().Count() != 1)
            return IssueGeste.Refuser(LigneDisparue);
        var instances = lues.Select(l => l!.Value.Instance).Distinct().ToArray();
        int trouvees;
        // Des entiers relus ci-dessus : la liste IN ne porte aucun texte saisi.
        await using (var r = await geste.LireAsync(
            $"SELECT COUNT(*) FROM v2.INSTANCE WHERE INSTN_ID_INSTN IN ({string.Join(", ", instances.Select(EditionsV2.Texte))})", ct))
            trouvees = await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
        if (trouvees != instances.Length) return IssueGeste.Refuser(LigneDisparue);

        var criteres = lues[0]!.Value.Criteres;
        var titre = $"Liste affaires ({string.Join(",", criteres.Types.Split(',').Select(LecteurListeDeliberes.LibelleType))}) en cours au " +
                    $"{criteres.Reference.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} et en délibéré depuis plus de {criteres.Duree} jours";

        // Le document : les lignes du geste, lues par la requête de la liste, dans son ordre (numLigne = leur rang).
        var (sql, parametres) = LecteurListeDeliberes.RequeteDocument(criteres.Reference, criteres.Duree, criteres.Types, instances);
        var lignes = new List<string[]>();
        await using (var r = await geste.LireAsync(sql, ct, parametres))
            while (await r.ReadAsync(ct)) lignes.Add(LecteurListeDeliberes.CellulesDocument(r, lignes.Count + 1));
        // Autant de lignes que d'identifiants : sinon la base a bouge depuis l'affichage, et le document ne serait pas celui de l'ecran.
        if (lignes.Count != instances.Length) return IssueGeste.Refuser(LigneDisparue);

        var enTete = new List<string> { titre };
        if (criteres.Juge.Length > 0) enTete.Add($"Juge de l'affaire : {criteres.Juge}");
        if (criteres.Enrolement is { } enrolement)
            enTete.Add($"(Affaires enrôlées après le {enrolement.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})");
        var document = DocumentWord.Paysage(enTete, $"Total : {lignes.Count}", Entetes, lignes);
        var numero = await RangerAsync(geste, document, $"Liste-deliberes-{criteres.Reference:yyyyMMdd}.docx", ct);

        var id = await EditionsV2.DemandeEditionAsync(geste, null, EditionsV2.SansParametre(titre, "FUSION_ASPOSE"), titre, null, null, null, null, ct,
            new Dictionary<string, object?>
            {
                ["DMNED_LIBELLE_SOURCE"] = "Liste des délibérés", ["DMNED_PHASE_TRAITEMENT"] = "E", ["DMNED_NUM_DOCUMENT_EDITION"] = numero,
                ["DMNED_IMPRESSION"] = false,
            });
        var n = instances.Length;
        var trace = new TraceGeste("demande", $"l'édition « {titre} »", EditionsV2.Texte(id), "a cree", null,
            new { Document = titre, Affaires = n, File = "file des éditions" });
        // fix-ok: lot 51 (reprise Opus du lot 18, plan-0b5d53ce, 15/12/2026) -- cause mesuree : le geste rangeait le Word sans le rendre a l'ecran
        // (aucune EditionGeste), l'agent ne pouvait pas l'ouvrir ; RIG v2 l'ouvre aussitot dans Word (AfficherWord, frmListeDelibere.cs:263-322).
        // Le tableau des editions du geste le porte, produit : « Ouvrir » l'ouvre dans Word (EditionsV2.DocumentAsync).
        return (IssueGeste.Fait)IssueGeste.Ecrit($"« {titre} » ({n} affaire{(n > 1 ? "s" : "")}) : placé dans la file des éditions.", [EditionsV2.Texte(id)], trace)
            with { Editions = [new EditionGeste(titre, "", "", EditionsV2.Phase("E")) { IdEdition = id, Produite = true }] };
    }

    /// <summary>
    /// Range le document en GED, comme TitreExecutoireV2.RangerAsync : une archive ZIP (une entree, le .docx) dans GDRG_FICHIER, son nom et son
    /// extension, la reference vers la demande d'edition. Rend le numero du document, que l'edition porte (DMNED_NUM_DOCUMENT_EDITION).
    /// </summary>
    internal static async Task<string> RangerAsync(GesteEnCours geste, byte[] document, string nomFichier, CancellationToken ct)
    {
        byte[] archive;
        using (var memoire = new MemoryStream())
        {
            using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
            await using (var entree = zip.CreateEntry(nomFichier).Open())
                await entree.WriteAsync(document, ct);
            archive = memoire.ToArray();
        }
        var numeroGed = Guid.NewGuid().ToString("D").ToUpperInvariant();
        var login = geste.Agent.CompteWindows;
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numeroGed, ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = nomFichier,
            ["GDRG_EXTENSION"] = Path.GetExtension(nomFichier).TrimStart('.'),
            ["GDRG_REFERENCE"] = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION", ["GDRG_LOGIN_NT_ARCHIVAGE"] = login.Length > 35 ? login[..35] : login,
            ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        return numeroGed;
    }

    private static LigneId? Lire(string id)
    {
        var parts = id.Split('|', 6);
        if (parts.Length != 6
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var instance)
            || !DateTime.TryParseExact(parts[1], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var reference)
            || !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var duree)
            || parts[3].Length == 0)
            return null;
        DateTime? enrolement = null;
        if (parts[4].Length > 0)
        {
            if (!DateTime.TryParseExact(parts[4], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var depuis)) return null;
            enrolement = depuis;
        }
        return new LigneId(instance, new CriteresLigne(reference, duree, parts[3], enrolement, parts[5]));
    }
}
