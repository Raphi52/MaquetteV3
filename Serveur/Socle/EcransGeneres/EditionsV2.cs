using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// EDITER COMME RIG v2 : la demande d'une entite judiciaire et sa demande d'edition, telles que le moteur de RIG v2 les ecrit
/// avant de passer la main au service d'edition (plan « RIG v3 100 % fonctionnel », lot 10, 27/11/2026). La V3 n'appelle aucun
/// service : la demande d'edition est posee dans la file des editions (v2.DEMANDE_EDITION, phase C « creee »), que le service
/// d'edition de RIG v2 relit. Utilise par EcrivainCourriersEnMasse.cs ; la demande du processus et le rattachement d'une demande a sa
/// mere, par EcrivainOrdonnancesASigner.cs (dont les editions viennent de l'evenement de procedure : EditionsEvenementV2.cs).
///
/// SOURCE (ancien RIG) :
///   - la demande : Instance.CreateDemande(enCours, codeProcessus) (Outils\DLL\RigMetier\JUDICIAIRE\Instance.cs:4697-4716) --
///     Demande.CreateDemande sur l'affaire de l'instance, nom = INSTN_NOM_COURANT, indicatif = INSTN_NUM_ROLE, numeros = le role
///     et ceux de la PC, des mesures et de la prevention liees, sequenceur 2J = l'instance ; la procedure collective et la
///     prevention de meme (ProcedureCollective / Prevention.CreateDemande). Numero DMD (Demande.cs:493 et :669, comme
///     CreationV2.CreerDemandeAsync). Validee a la sauvegarde du processus (OPE_RESULTAT_COURRIERM_BASE._Sauver) : la V3 l'ecrit
///     validee d'emblee, dans la transaction du geste ;
///   - la demande d'edition : DemandeEdition.CreateDemandeEditionByParametreGeneration (Edition\DemandeEdition.cs:2579-2600) -- le
///     parametre d'edition (PARAMETRE_EDITION) donne le libelle du document s'il n'est pas fourni, le type de generation, le code
///     CFE-CP et la nature Tribunal digital ; null si le parametre n'existe pas. Les valeurs de creation : CreateDemandeEdition
///     (:536-570) -- papier NORMAL, media IMPR, emission N, phase C, un exemplaire, impression, groupage automatique, l'agent comme
///     utilisateur et interlocuteur. La sortie : OPE_RESULTAT_COURRIERM_BASE._GererSortieFileOuImprimane (:98-108), DMNED_LOT pour
///     une file differee, DMNED_IMPRIMANTE pour une imprimante.
/// NON REPRIS (nomme) : DMNED_PARAMETRE_GENERATION, le XML des parametres de generation (ParametreEdition.ListeParametre) que le
/// service d'edition fabrique s'il manque -- les ecrivains des lots 6 et 8 ne l'ecrivent pas non plus.
/// </summary>
internal static class EditionsV2
{
    /// <summary>Les colonnes de <paramref name="table"/> dans la base du greffe (une base de banc n'en porte qu'une partie).</summary>
    internal static async Task<HashSet<string>> ColonnesAsync(GesteEnCours geste, string table, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await geste.LireAsync("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@table)", ct, new SqlParameter("@table", table));
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return colonnes;
    }

    /// <summary>Le parametre d'edition <paramref name="code"/> : son libelle et ce qu'il donne a la demande d'edition ; null s'il
    /// n'existe pas (CreateDemandeEditionByParametreGeneration rend null, DemandeEdition.cs:2580-2584).</summary>
    internal sealed record ParametreEdition(string Code, string Libelle, string TypeGeneration, object? Cfecp, object? NatureTribunalDigital);

    internal static async Task<ParametreEdition?> ParametreAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var colonnes = await ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct);
        if (colonnes.Count == 0) return null;
        string Colonne(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        await using var r = await geste.LireAsync($"""
            SELECT PRMED_CODE, PRMED_LIBELLE, {Colonne("PRMED_TYPE_GENERATION")}, {Colonne("PRMED_LISTE")}, {Colonne("PRMED_CODE_CFECP")},
                   {Colonne("PRMED_TRIBUNAL_DIGITAL_NATURE_DOC")}
            FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @code
            """, ct, new SqlParameter("@code", code));
        if (!await r.ReadAsync(ct)) return null;
        return new ParametreEdition(FormeLigne.Texte(r, "PRMED_CODE"), FormeLigne.Texte(r, "PRMED_LIBELLE"),
            RelancesRsurv.TypeGeneration(FormeLigne.Texte(r, "PRMED_TYPE_GENERATION"), FormeLigne.Texte(r, "PRMED_LISTE")),
            r["PRMED_CODE_CFECP"] is DBNull ? null : r["PRMED_CODE_CFECP"],
            r["PRMED_TRIBUNAL_DIGITAL_NATURE_DOC"] is DBNull ? null : r["PRMED_TRIBUNAL_DIGITAL_NATURE_DOC"]);
    }

    /// <summary>L'objet d'une demande (Instance / ProcedureCollective / Prevention.CreateDemande) : son affaire, son nom, son
    /// indicatif, ses numeros, et le sequenceur qui le lie a la demande.</summary>
    internal sealed record ObjetDemande(int? IdAffaire, string Nom, string Indicatif, string Numeros, string Sequenceur, string Valeur);

    /// <summary>Une demande V2 validee de <paramref name="codeProcessus"/> sur <paramref name="objet"/> ; son id et son numero, ou le refus
    /// de la numerotation DMD.</summary>
    internal static async Task<(int Id, string? Numero, string? Refus)> DemandeValideeAsync(GesteEnCours geste, string codeProcessus, ObjetDemande objet,
        CancellationToken ct)
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (0, null, refus);
        static string Couper(string s, int n) => s.Length > n ? s[..n] : s;
        // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la demande validee d'un edition (DemandeValideeAsync et DemandeProcessusValideeAsync : 13 appels dans 7 fichiers, EcrivainKbisInterne, EcrivainOrdonnancesASigner, EcrivainRappelsRbe, EcrivainRedactionEnMasse, EcrivainSignatureElectronique, EcritureArchivage, EcritureCloture)
        // etait inseree sans arrivee ni ligne du rapport ; InsererDemandeAvecArriveeAsync les pose dans le meme geste (Demande.cs:476-517).
        var (idCree, refusArrivee) = await CreationV2.InsererDemandeAvecArriveeAsync(geste, codeProcessus, "V", new Dictionary<string, object?>
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_ETAT_DEMANDE"] = "V", ["DMND_CODE_PROSS"] = codeProcessus, ["DMND_ID_AFFRE"] = objet.IdAffaire,
            ["DMND_NOM"] = Couper(objet.Nom, 255), ["DMND_NUM_INDICATIF"] = Couper(objet.Indicatif, 14), ["DMND_LES_NUMEROS"] = Couper(objet.Numeros, 128),
            ["DMND_DATE_CREATION"] = geste.Maintenant, ["DMND_DATE_VALIDATION"] = geste.Maintenant, ["DMND_EN_COURS"] = false,
            ["DMND_NOM_UTILISATEUR"] = geste.Agent.NomAffiche,
        }, ct);
        if (idCree is not { } id) return (0, null, refusArrivee);
        await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
        {
            ["DSSDM_ID_DMND"] = id, ["DSSDM_CODE_SEQUENCEUR"] = objet.Sequenceur, ["DSSDM_VALEUR_SEQUENCEUR"] = objet.Valeur,
        }, ct);
        return (id, numero, null);
    }

    /// <summary>La demande DU PROCESSUS (Processus.demande de RIG v2 : sans dossier ni affaire, nommee par le processus), validee : la
    /// demande mere des demandes par entite (DMND_ID_DMND_MERE, OPE_LISTE_ORDONNANCES.cs:3348-3349, :3390). Rend son id et son numero, ou
    /// le refus de la numerotation DMD. Un <paramref name="nom"/> null laisse DMND_NOM vide, comme la demande que le moteur de RIG v2 cree a
    /// l'ouverture d'un processus « avec demande » (Processus(param, true) : les demandes SURVBOD de RIG_DEV n'ont pas de nom, lu le
    /// 28/11/2026).</summary>
    internal static async Task<(int Id, string? Numero, string? Refus)> DemandeProcessusValideeAsync(GesteEnCours geste, string codeProcessus, string? nom,
        CancellationToken ct)
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (0, null, refus);
        // La demande du processus est une demande creee : son arrivee et sa ligne du rapport avec elle (lot 18 du plan-0b5d53ce).
        var (idCree, refusArrivee) = await CreationV2.InsererDemandeAvecArriveeAsync(geste, codeProcessus, "V", new Dictionary<string, object?>
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_ETAT_DEMANDE"] = "V", ["DMND_CODE_PROSS"] = codeProcessus,
            ["DMND_NOM"] = nom is null ? null : nom.Length > 255 ? nom[..255] : nom,
            ["DMND_DATE_CREATION"] = geste.Maintenant, ["DMND_DATE_VALIDATION"] = geste.Maintenant, ["DMND_EN_COURS"] = false,
            ["DMND_NOM_UTILISATEUR"] = geste.Agent.NomAffiche,
        }, ct);
        if (idCree is not { } id) return (0, null, refusArrivee);
        return (id, numero, null);
    }

    /// <summary>Rattache la demande <paramref name="idDemande"/> a sa demande mere (DMND_ID_DMND_MERE) et lui ajoute les dossiers
    /// <paramref name="dossiers"/> (sequenceur, valeur) -- ceux que RIG v2 lie apres coup (Instance.DossierDemandeAddSequenceurLie,
    /// Instance.cs:4761-4767). Une base sans la colonne de la mere (un banc) garde la demande sans mere.</summary>
    internal static async Task LierAsync(GesteEnCours geste, int idDemande, int? idMere, IEnumerable<(string Sequenceur, string Valeur)> dossiers, CancellationToken ct)
    {
        if (idMere is { } mere && (await ColonnesAsync(geste, "v2.DEMANDE", ct)).Contains("DMND_ID_DMND_MERE"))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_DMND_MERE = @m WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@m", mere), new SqlParameter("@d", idDemande));
        foreach (var (sequenceur, valeur) in dossiers)
            await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
            {
                ["DSSDM_ID_DMND"] = idDemande, ["DSSDM_CODE_SEQUENCEUR"] = sequenceur, ["DSSDM_VALEUR_SEQUENCEUR"] = valeur,
            }, ct);
    }

    /// <summary>
    /// La demande d'edition de <paramref name="parametre"/> sur la demande <paramref name="idDemande"/>, pour l'entite source
    /// (<paramref name="codeEntite"/>, <paramref name="idSource"/>), vers la file differee <paramref name="lot"/> ou l'imprimante
    /// <paramref name="imprimante"/> (une des deux, ou aucune : le tableau d'editions la choisit). Rend son id. Sans demande
    /// (<paramref name="idDemande"/> null), DMNED_ID_DMND reste vide : la trace est le journal des gestes, comme les registres judiciaires
    /// (EcrivainRegistresJudiciaires.cs). <paramref name="autres"/> : des colonnes de plus (DMNED_LIBELLE_SOURCE...), ecrites si la table
    /// les porte.
    /// </summary>
    // fix-ok: pas un correctif -- lot 1 du plan-f4fb097f (28/11/2026) : les editions de « Surveiller » (SURVBOD, SRBE_RAPPEL, deliberes,
    // taxes, pilotage, statistiques) ont besoin d'une demande facultative, d'une entite source facultative et de colonnes de plus ; les
    // appelants existants passent un int et une entite, inchanges (conversion implicite).
    internal static async Task<int> DemandeEditionAsync(GesteEnCours geste, int? idDemande, ParametreEdition parametre, string? libelle,
        string? codeEntite, string? idSource, string? lot, string? imprimante, CancellationToken ct,
        IReadOnlyDictionary<string, object?>? autres = null)
    {
        var compte = geste.Agent.CompteWindows.Length > 32 ? geste.Agent.CompteWindows[..32] : geste.Agent.CompteWindows;
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["DMNED_ID_DMND"] = idDemande, ["DMNED_DATE_CREATION"] = geste.Maintenant, ["DMNED_TYPE_PAPIER"] = "NORMAL", ["DMNED_MEDIA"] = "IMPR",
            ["DMNED_ETAT_EMISSION"] = "N", ["DMNED_PHASE_TRAITEMENT"] = "C", ["DMNED_UTILISATEUR"] = compte, ["DMNED_INTERLOCUTEUR"] = compte,
            ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)1, ["DMNED_IMPRESSION"] = true, ["DMNED_PAPIER_TRAME"] = false, ["DMNED_AGRAFAGE"] = false,
            ["DMNED_RECTO_VERSO"] = false, ["DMNED_AFF_AVANT_IMPRESSION"] = false,
            ["DMNED_LIBELLE_DOCUMENT"] = string.IsNullOrWhiteSpace(libelle) ? parametre.Libelle : libelle,
            ["DMNED_GROUPAGE_AUTOMATIQUE"] = true, ["DMNED_RESUME"] = false, ["DMNED_READ_ONLY"] = false,
            ["DMNED_TYPE_GENERATION"] = parametre.TypeGeneration, ["DMNED_CODE_CFECP"] = parametre.Cfecp,
            ["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = parametre.NatureTribunalDigital,
            ["DMNED_CODE_ENTITE_SOURCE"] = codeEntite, ["DMNED_VALEUR_ID_SOURCE"] = idSource,
            ["DMNED_LOT"] = lot, ["DMNED_IMPRIMANTE"] = imprimante,
            // NOT NULL dans la base V3 sans le defaut ((0)) de RIG_DEV : la V2 les laisse a ce defaut (EcrivainRegistresJudiciaires).
            ["DMNED_ENVOI_PAR_MAIL"] = false, ["DMNED_HAS_NUMLRAR"] = false, ["DMNED_IS_NON_SUPPRESSIBLE"] = false, ["DMNED_HAS_NUMLR"] = false,
            ["DMNED_MASQUER_COFFRE_FORT"] = false,
            // fix-ok: mesure du lot 47 du plan-0b5d53ce (11/12/2026) -- la facture du DCA D2632700087 de RIG_DEV (edition 4448511) porte
            // DMNED_ENVOI_AU_COFFRE et DMNED_MAIL_ENVOYE_VALIDATION a 0, les defauts ((0)) de RIG_DEV (CreateDemandeEdition laisse le second
            // nul, DemandeEdition.cs:593 ; le premier n'est pose qu'avec un coffre actif, :528) ; la V3, sans ces defauts, les laissait nuls.
            ["DMNED_ENVOI_AU_COFFRE"] = false, ["DMNED_MAIL_ENVOYE_VALIDATION"] = false,
        };
        foreach (var (colonne, valeur) in autres ?? new Dictionary<string, object?>()) valeurs[colonne] = valeur;
        VerrouillerFacture(valeurs);
        var presentes = await ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        return await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
            valeurs.Where(v => presentes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    // fix-ok: cause mesuree (lots 33 et 35 du plan-9ec7f16d, 24/12/2026) -- l'edition d'une facture restait modifiable (DMNED_READ_ONLY 0) : RIG v2 la
    // verrouille a l'enregistrement, pour tout processus (RIG_DEV, 2026 : 12 281 editions FACT_3_IMP sur 12 281).
    /// <summary>« Facture non modifiable » (DemandeEdition.Sauve, DemandeEdition.cs:1296-1298 ; isFacture, :2008 : la maquette « FACT_[0-9]*_IMP ») : l'edition
    /// d'une facture passe en lecture seule, quel que soit l'ecran. Appelee juste avant chaque ecriture d'une demande d'edition.</summary>
    internal static void VerrouillerFacture(IDictionary<string, object?> edition)
    {
        if (edition.TryGetValue("DMNED_CODE_MAQUETTE", out var maquette) && maquette is string code
            && System.Text.RegularExpressions.Regex.IsMatch(code, "FACT_[0-9]*_IMP"))
            edition["DMNED_READ_ONLY"] = true;
    }

    /// <summary>
    /// Une edition que RIG v2 produit SUR LE POSTE, sans parametre d'edition ni file : un document Word (RigWord), un etat Crystal
    /// affiche, un classeur Excel. Decision du plan « RIG v3 complet, mesure par le banc du parcours complet » (lot 1, plan-f4fb097f,
    /// 28/11/2026, fil chef conv-2206) : une edition de la V3 est une DEMANDE DANS LA FILE DES EDITIONS, comme toute edition de RIG v2
    /// (EcrivainFileEditions.cs) ; <paramref name="typeGeneration"/> est le type de RIG v2 du meme genre de document
    /// (DemandeEdition.eTypeGeneration, DemandeEdition.cs:160-205 : FUSION_ASPOSE pour un Word de donnees, FUSION_CRYSTAL_NET pour un etat
    /// Crystal .NET, REPORT_SQL pour une requete mise en tableau). Le libelle du document est son titre dans RIG v2.
    /// </summary>
    internal static ParametreEdition SansParametre(string libelle, string typeGeneration) => new("", libelle, typeGeneration, null, null);

    /// <summary>Archive le PDF d'une émission simple dans la transaction de son édition (titres exécutoires et reçus).</summary>
    internal static async Task<string> RangerPdfAsync(GesteEnCours geste, byte[] pdf, CancellationToken ct)
    {
        var nomFichier = $"{Guid.NewGuid():D}.pdf";
        byte[] archive;
        using (var memoire = new MemoryStream())
        {
            using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
            await using (var entree = zip.CreateEntry(nomFichier).Open())
                await entree.WriteAsync(pdf, ct);
            archive = memoire.ToArray();
        }
        var numeroGed = Guid.NewGuid().ToString("D").ToUpperInvariant();
        var login = geste.Agent.CompteWindows;
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numeroGed, ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = nomFichier, ["GDRG_EXTENSION"] = "pdf",
            ["GDRG_REFERENCE"] = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION", ["GDRG_LOGIN_NT_ARCHIVAGE"] = login.Length > 35 ? login[..35] : login,
            ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        return numeroGed;
    }

    /// <summary>
    /// LE FICHIER DE DONNEES XML d'une fusion Word (AsposeHelper.ToXML, SetFichierFlux, AmiAspose\AsposeHelper.cs:69-135 ; RIG v2 le range dans
    /// la GED, GedRig.CreateGedRig, puis le zippe) : le fichier est zippe sous un nom temporaire, range dans v2.GED_RIG (reference
    /// DEMANDE_EDITION.DMNED_NUM_DOCUMENT_FLUX), et rend son numero, qui va dans DMNED_NUM_DOCUMENT_FLUX de la demande d'edition. Le service
    /// d'edition de RIG v2 relit ce flux pour fusionner la maquette. Le XML est en ISO-8859-1, comme son en-tete le declare.
    /// Lot 18 du plan-0b5d53ce (04/12/2026) : extrait de RelancesRsurv.ListeDossiersAsync, qui le faisait seul pour les listes SDCA.
    /// </summary>
    internal static async Task<string> FluxAsync(GesteEnCours geste, string xml, CancellationToken ct, string reference = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_FLUX",
        System.Text.Encoding? encodage = null)
    {
        var numeroFlux = Guid.NewGuid().ToString().ToUpperInvariant();
        var nomFichier = $"{Guid.NewGuid().ToString().ToUpperInvariant()}.xml";
        byte[] archive;
        using (var memoire = new MemoryStream())
        {
            using (var zip = new System.IO.Compression.ZipArchive(memoire, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            using (var flux = zip.CreateEntry(nomFichier).Open())
                flux.Write((encodage ?? System.Text.Encoding.Latin1).GetBytes(xml));
            archive = memoire.ToArray();
        }
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numeroFlux, ["GDRG_EXTENSION"] = "xml", ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = nomFichier,
            ["GDRG_REFERENCE"] = reference,
            ["GDRG_LOGIN_NT_ARCHIVAGE"] = geste.Agent.CompteWindows, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        return numeroFlux;
    }

    // fix-ok: lot 18 (plan-0b5d53ce, 04/12/2026) -- cause mesurée : la liste SRBE n'avait aucun XML (EcrivainRappelsRbe.cs:36, « NON REPRIS »),
    // et le seul écrivain de liste (RelancesRsurv.ListeDossiersAsync, RelancesRsurv.cs:322-345) gardait le sien ; il est remonté ici pour être partagé.
    /// <summary>
    /// Le XML d'une liste de dossiers (DemandeEditionAspose) que la fusion Word lit, comme AsposeHelper.ToXML (AmiAspose\AsposeHelper.cs:69-135) :
    /// les champs simples de la page (<paramref name="champsSimples"/> : EntetePage, PiedPage, Titre), puis une ligne DossierRcsAspose par
    /// entree de <paramref name="lignes"/>, ses attributs dans l'ordre donne (celui des proprietes de DossierRcsAspose,
    /// Rig_Etape_Surveillance\Classes\DossierRcsAspose.cs). Les listes du socle l'ecrivent ainsi : SDCA et SDBE (RelancesRsurv.ListeDossiersAsync)
    /// et SRBE (EcrivainRappelsRbe). <see cref="FluxAsync"/> le range ensuite dans la GED.
    /// <paramref name="nomLigne"/> : la balise d'une ligne, qui est le nom de sa classe C# dans RIG v2 (DossierRcsAspose pour les listes de
    /// dossiers ; sMemoryTraitementsMASSEClotPC pour la liste préparatoire de la clôture, ListePreparatoireXmlV2).
    /// </summary>
    internal static string XmlListeAspose(IReadOnlyList<(string Cle, string Valeur)> champsSimples,
        IReadOnlyList<IReadOnlyList<(string Nom, string Valeur)>> lignes, string nomLigne = "DossierRcsAspose")
    {
        var xml = new System.Text.StringBuilder();
        xml.Append("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>\r\n<DemandeEditionAspose>\r\n<ChampsSimples>\r\n");
        foreach (var (cle, valeur) in champsSimples)
            xml.Append($"<item key=\"{cle}\" value=\"{EncoderXml(valeur)}\" />\r\n");
        xml.Append($"</ChampsSimples>\r\n<ChampsTableaux>\r\n<items name=\"{nomLigne}\">\r\n");
        foreach (var ligne in lignes)
        {
            xml.Append($"<{nomLigne}");
            foreach (var (nom, valeur) in ligne) xml.Append($" {nom}=\"{EncoderXml(valeur)}\"");
            xml.Append(" />");
        }
        xml.Append("</items>\r\n</ChampsTableaux>\r\n</DemandeEditionAspose>\r\n");
        return xml.ToString();
    }

    /// <summary>HtmlEncode de RIG v2 (HttpUtility.HtmlEncode, AsposeHelper.cs:87 et :127) : &lt; &gt; " &amp; ' en entites, et de 160 a 255 en
    /// entite numerique, comme le fait aussi WebUtility.HtmlEncode (flux d'une liste SDBE lu le 15/12/2026, lot 51 : « Num&amp;#233;ro de la
    /// demande m&amp;#232;re »). Au-dela de 255, RIG v2 laisse le caractere, ecrit dans la page de code du poste (Encoding.Default,
    /// DemandeEdition.cs:780) ; la V3 l'ecrit en entite numerique : le XML se declare ISO-8859-1, qui ne le porte pas.</summary>
    internal static string EncoderXml(string texte)
    {
        var e = System.Net.WebUtility.HtmlEncode(texte);
        var sb = new System.Text.StringBuilder(e.Length);
        foreach (var c in e) sb.Append(c > 255 ? $"&#{(int)c};" : c.ToString());
        return sb.ToString();
    }

    // fix-ok: lot 51 (reprise Opus du lot 18, plan-0b5d53ce, 15/12/2026) -- cause mesuree : la demande partait en phase C, celle de
    // CreateDemandeEdition (:575), alors que CreateDemandeEditionForDocWord la passe ensuite a PHASE_TRAITEMENT_INITIAL (DemandeEdition.cs:789 ;
    // « I », DemandeEditionPourServices.cs:17) : le service de RIG v2 fusionne d'abord la maquette avec le flux. Banc PROC_SRBE_RAPPEL.gestes.
    /// <summary>
    /// DemandeEdition.CreateDemandeEditionForDocWord (Edition\DemandeEdition.cs:759-792) : la demande d'edition d'un document Word du
    /// parametre <paramref name="code"/>, sur la demande <paramref name="idDemande"/>. Le parametre doit exister et porter une maquette, sinon
    /// RIG v2 leve -- ses deux messages, au mot pres (:761, :769), sont rendus en refus. La demande reprend le parametre
    /// (CreateDemandeEditionWithParametreEdition, :713-748 : libelle, lot, affichage avant impression, agrafage, entite source, maquette,
    /// processus, groupage, impression, imprimante, nature, exemplaires, non supprimable, lecture seule, recto verso, papier, nature
    /// Tribunal digital ; « USER » du lot remplace par le compte de l'agent, :720), puis FUSION_ASPOSE, sans courriel, phase « I » a
    /// fusionner (:787-789).
    /// <paramref name="xmlFlux"/> : le fichier de donnees XML de la fusion (AsposeHelper.ToXML, SetFichierFlux, :743-750), que
    /// <see cref="FluxAsync"/> range dans la GED ; l'appelant le compose avec les lignes de SA liste. Null : la demande part sans flux, et
    /// le service ne fusionne rien de donnees -- l'appelant le nomme dans son en-tete.
    /// </summary>
    internal static async Task<(int Id, string? Refus)> DemandeEditionWordAsync(GesteEnCours geste, int? idDemande, string code, CancellationToken ct,
        IReadOnlyDictionary<string, object?>? autres = null, string? xmlFlux = null)
    {
        if (await RepriseParametreAsync(geste, code, ct) is not { } reprise)
            return (0, "Erreur CreateDemandeEditionForDocWord: Le paramètre édition ne peut être null.");
        var (libelle, valeurs) = reprise;
        if (!valeurs.ContainsKey("DMNED_CODE_MAQUETTE"))
            return (0, $"Erreur CreateDemandeEditionForDocWord: Aucune maquette n'est associée au paramètre édition {code}.");
        valeurs["DMNED_ENVOI_PAR_MAIL"] = false;
        valeurs["DMNED_PHASE_TRAITEMENT"] = "I";
        if (xmlFlux is not null) valeurs["DMNED_NUM_DOCUMENT_FLUX"] = await FluxAsync(geste, xmlFlux, ct);
        foreach (var (colonne, valeur) in autres ?? new Dictionary<string, object?>()) valeurs[colonne] = valeur;
        var id = await DemandeEditionAsync(geste, idDemande, SansParametre(libelle, "FUSION_ASPOSE"), libelle,
            valeurs.TryGetValue("DMNED_CODE_ENTITE_SOURCE", out var entite) ? entite as string : null, null,
            valeurs.TryGetValue("DMNED_LOT", out var lu) ? lu as string : null, valeurs.TryGetValue("DMNED_IMPRIMANTE", out var imp) ? imp as string : null,
            ct, valeurs);
        return (id, null);
    }

    /// <summary>
    /// Ce que DemandeEdition.CreateDemandeEditionWithParametreEdition (Edition\DemandeEdition.cs:682-717) reprend du parametre d'edition
    /// <paramref name="code"/> : le libelle du document (PRMED_LIBELLE_DOCUMENT, a defaut PRMED_LIBELLE) et les colonnes de la demande
    /// d'edition qu'il donne, celles qu'il porte seulement (« USER » du lot remplace par le compte de l'agent, :689) ; null s'il n'existe
    /// pas. Lue par DemandeEditionWordAsync et par l'ajout d'un document au tableau des editions (EcrivainEditionsAttente, plan-b3b4f134 lot 3).
    /// </summary>
    // fix-ok: pas un correctif -- extraction (plan-b3b4f134 lot 3) de la lecture que DemandeEditionWordAsync faisait sur place, pour que l'ajout
    // d'un document la reutilise ; trois pas d'ecriture (extraire, rebrancher l'appelant, deconstruire sans motif positionnel sur un nullable).
    internal static async Task<(string Libelle, Dictionary<string, object?> Valeurs)?> RepriseParametreAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var colonnes = await ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct);
        if (colonnes.Count == 0) return null;
        string Colonne(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        // Le parametre de RIG v2 -> la colonne de la demande d'edition (CreateDemandeEditionWithParametreEdition, :689-714).
        (string Parametre, string Edition)[] reprises =
        [
            ("PRMED_LOT", "DMNED_LOT"), ("PRMED_AFFICHER_AVANT_IMPRESSION", "DMNED_AFF_AVANT_IMPRESSION"), ("PRMED_AGRAFAGE", "DMNED_AGRAFAGE"),
            ("PRMED_CODE_ENTITE_SOURCE", "DMNED_CODE_ENTITE_SOURCE"), ("PRMED_CODE_MAQUETTE", "DMNED_CODE_MAQUETTE"),
            ("PRMED_CODE_PROCESSUS", "DMNED_CODE_PROCESSUS"), ("PRMED_GROUPAGE_AUTOMATIQUE", "DMNED_GROUPAGE_AUTOMATIQUE"),
            ("PRMED_IMPRESSION", "DMNED_IMPRESSION"), ("PRMED_IMPRIMANTE", "DMNED_IMPRIMANTE"), ("PRMED_NATURE_EDITION", "DMNED_NATURE_EDITION"),
            ("PRMED_NOMBRE_EXEMPLAIRES", "DMNED_NOMBRE_EXEMPLAIRE"), ("PRMED_NON_SUPPRESSIBLE", "DMNED_IS_NON_SUPPRESSIBLE"),
            ("PRMED_READ_ONLY", "DMNED_READ_ONLY"), ("PRMED_RECTO_VERSO", "DMNED_RECTO_VERSO"), ("PRMED_TYPE_PAPIER", "DMNED_TYPE_PAPIER"),
            ("PRMED_TRIBUNAL_DIGITAL_NATURE_DOC", "DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"),
        ];
        string libelle;
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        await using (var r = await geste.LireAsync($"""
            SELECT PRMED_CODE, PRMED_LIBELLE, {Colonne("PRMED_LIBELLE_DOCUMENT")}, {string.Join(", ", reprises.Select(x => Colonne(x.Parametre)))}
            FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @code
            """, ct, new SqlParameter("@code", code)))
        {
            if (!await r.ReadAsync(ct)) return null;
            libelle = FormeLigne.Texte(r, "PRMED_LIBELLE_DOCUMENT") is { Length: > 0 } doc ? doc : FormeLigne.Texte(r, "PRMED_LIBELLE");
            foreach (var (parametre, edition) in reprises)
                if (r[parametre] is not DBNull) valeurs[edition] = r[parametre];
        }
        if (valeurs.TryGetValue("DMNED_LOT", out var lot) && lot is string l)
            valeurs["DMNED_LOT"] = l.Replace("USER", geste.Agent.CompteWindows.ToUpperInvariant(), StringComparison.Ordinal);
        if (valeurs.TryGetValue("DMNED_NOMBRE_EXEMPLAIRE", out var n) && n is not null)
            valeurs["DMNED_NOMBRE_EXEMPLAIRE"] = Convert.ToInt16(n, CultureInfo.InvariantCulture);
        return (libelle, valeurs);
    }

    /// <summary>Un identifiant en texte invariant.</summary>
    internal static string Texte(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// L'identifiant d'une ligne d'un ETAT qui s'edite sur une periode (taxes et tours, pilotage, statistiques cour d'appel) :
    /// « cle|aaaammjj|aaaammjj ». La forme Etat n'envoie au geste que les identifiants des lignes affichees (FormeEtat.tsx, useGesteEnLot),
    /// pas ses parametres : la periode que le lecteur a calculee voyage avec la ligne, et l'edition porte la periode du tableau affiche.
    /// </summary>
    internal static string IdSurPeriode(string cle, DateTime debut, DateTime fin)
        => FormattableString.Invariant($"{cle}|{debut:yyyyMMdd}|{fin:yyyyMMdd}");

    /// <summary>La cle et la periode d'un identifiant <see cref="IdSurPeriode"/> ; null s'il n'en est pas un.</summary>
    internal static (string Cle, DateTime Debut, DateTime Fin)? LirePeriode(string? id)
    {
        var parts = (id ?? "").Split('|');
        return parts.Length == 3 && parts[0].Length > 0
               && DateTime.TryParseExact(parts[1], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var debut)
               && DateTime.TryParseExact(parts[2], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fin)
            ? (parts[0], debut, fin) : null;
    }

    // fix-ok: extension, pas un correctif (lot 5 du plan-0b5d53ce, 03/12/2026) -- decision du chef : un geste montre les editions de sa
    // demande (document, destinataire, file, etat) comme le tableau des editions de RIG v2 apres la validation ; aucune ecriture changee.
    /// <summary>Les editions des demandes <paramref name="idsDemandes"/> (v2.DEMANDE_EDITION), dans leur ordre de creation : le libelle du
    /// document, le destinataire, la file (DMNED_LOT) et la phase de traitement de RIG v2 en mots (DemandeEditionPourServices.cs:17-37).</summary>
    internal static async Task<EditionGeste[]> DuGesteAsync(GesteEnCours geste, IReadOnlyCollection<int> idsDemandes, CancellationToken ct)
    {
        if (idsDemandes.Count == 0) return [];
        var marques = idsDemandes.Select((_, i) => $"@d{i}").ToArray();
        await using var r = await geste.LireAsync(RequeteEditions(marques), ct, [.. idsDemandes.Select((id, i) => new SqlParameter(marques[i], id))]);
        return await EditionsLuesAsync(r, ct);
    }

    // fix-ok: extension, pas un correctif (lot 5 du plan-0b5d53ce, 03/12/2026) -- decision du chef : les editions d'une demande deja validee
    // se relisent, et leur document produit s'ouvre (PDF dans l'appli, Word sinon) ; DuGesteAsync garde sa lecture, mise en commun ici.
    /// <summary>Les editions de la demande <paramref name="idDemande"/>, lues hors d'un geste (la route RoutesEcransGeneres.EditionsDemande :
    /// le tableau des editions d'une demande validee, comme RIG v2 le rouvre en lecture seule).</summary>
    internal static async Task<EditionGeste[]> DeLaDemandeAsync(SqlConnection baseGreffe, int idDemande, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(RequeteEditions(["@d0"]), baseGreffe);
        cmd.Parameters.AddWithValue("@d0", idDemande);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await EditionsLuesAsync(r, ct);
    }

    private static string RequeteEditions(IEnumerable<string> marques) => $"""
        SELECT DMNED_ID_DMNED, ISNULL(DMNED_LIBELLE_DOCUMENT, '') AS Document, ISNULL(DMNED_DESIGNATION_DESTINATAIRE, '') AS Destinataire,
               ISNULL(DMNED_LOT, '') AS Lot, ISNULL(DMNED_PHASE_TRAITEMENT, '') AS Phase,
               CONVERT(bit, CASE WHEN DMNED_NUM_DOCUMENT_EDITION IS NULL THEN 0 ELSE 1 END) AS Produite
        FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({string.Join(", ", marques)}) ORDER BY DMNED_ID_DMNED
        """;

    private static async Task<EditionGeste[]> EditionsLuesAsync(SqlDataReader r, CancellationToken ct)
    {
        var editions = new List<EditionGeste>();
        while (await r.ReadAsync(ct))
            editions.Add(new EditionGeste(FormeLigne.Texte(r, "Document").Trim(), FormeLigne.Texte(r, "Destinataire").Trim(),
                                          FormeLigne.Texte(r, "Lot").Trim(), Phase(FormeLigne.Texte(r, "Phase").Trim()))
            {
                IdEdition = r.GetInt32(0), Produite = r["Produite"] is true,
            });
        return [.. editions];
    }

    /// <summary>
    /// Le DOCUMENT PRODUIT de l'edition <paramref name="idEdition"/>, comme RIG v2 l'affiche (Document.AffichageByIdDemandeEdition,
    /// RigTools\DOCUMENT\Document.cs:559-565) : son document de GED_RIG (DMNED_NUM_DOCUMENT_EDITION = GDRG_NUM_DOCUMENT), decompresse et choisi
    /// comme GedRig.GetFile (FichierGed.Extraire ; sans archive, sa version PDF). Type : celui que ses premiers octets disent (FichierGed.Type :
    /// un PDF, une image) ; null pour un autre format (un Word .doc, que RIG v2 ouvre avec Word). Null : aucune edition de cet identifiant.
    /// Un document que la V3 fabrique a ce « Visualiser » est date de <paramref name="maintenant"/>, l'heure du greffe (SED-015 CA05).
    /// </summary>
    internal static async Task<DocumentEdition?> DocumentAsync(SqlConnection baseGreffe, int idEdition, DateTime maintenant, CancellationToken ct)
    {
        string? numero = null, nom = "", extension = "";
        byte[]? archive = null, versionPdf = null;
        var aLaGed = false;
        Guid? numerisee = null;
        // GDRG_GUID_VIDIGED : une GED de RIG v2 qui ne l'aurait pas (jeux reduits des bancs) n'a aucune piece numerisee a pointer.
        bool avecGuid;
        await using (var col = new SqlCommand("SELECT COL_LENGTH('v2.GED_RIG', 'GDRG_GUID_VIDIGED')", baseGreffe))
            avecGuid = await col.ExecuteScalarAsync(ct) is not (null or DBNull);
        await using (var cmd = new SqlCommand($"""
            SELECT CONVERT(varchar(64), de.DMNED_NUM_DOCUMENT_EDITION) AS Numero, g.GDRG_FICHIER, g.GDRG_FICHIER_PDF,
                   ISNULL(g.GDRG_NOM_FICHIER, '') AS NomFichier, ISNULL(g.GDRG_EXTENSION, '') AS Extension,
                   CONVERT(bit, CASE WHEN g.GDRG_NUM_DOCUMENT IS NULL THEN 0 ELSE 1 END) AS ALaGed,
                   {(avecGuid ? "TRY_CONVERT(uniqueidentifier, g.GDRG_GUID_VIDIGED)" : "CONVERT(uniqueidentifier, NULL)")} AS Numerisee
            FROM v2.DEMANDE_EDITION AS de LEFT JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = de.DMNED_NUM_DOCUMENT_EDITION
            WHERE de.DMNED_ID_DMNED = @id
            """, baseGreffe))
        {
            cmd.Parameters.AddWithValue("@id", idEdition);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            numero = r.IsDBNull(0) ? null : r.GetString(0).Trim();
            archive = r.IsDBNull(1) ? null : (byte[])r[1];
            versionPdf = r.IsDBNull(2) ? null : (byte[])r[2];
            nom = r.GetString(3).Trim();
            extension = r.GetString(4).Trim().ToLowerInvariant();
            aLaGed = r["ALaGed"] is true;
            numerisee = r["Numerisee"] is Guid g ? g : null;
        }
        var nomFichier = nom.Length > 0 ? Path.GetFileName(nom) : $"edition-{idEdition.ToString(CultureInfo.InvariantCulture)}.{(extension.Length > 0 ? extension : "doc")}";
        // Un ETAT que la V3 a pose (EditionsEtatsV2.PoserAsync) n'est jamais produit par le service d'edition : la V3 l'affiche elle-meme, comme
        // RIG v2 l'ouvre a l'ecran (ApercuEtatV2 ; decision du chef pour le lot 47 du plan-0b5d53ce).
        // Un document que la V3 fabrique est RANGE dans la GED et lie a l'edition a ce premier « Visualiser », comme le service d'edition de RIG v2
        // a la generation : les suivants le relisent ci-dessous, sans le refaire (Editions.ProductionV3, lot 5 du plan-e7d4ca9f).
        if (numero is null)
            return await ApercuEtatV2.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
                   ?? await Editions.ProductionV3.ProduireAsync(baseGreffe, idEdition, maintenant, ct)
                   ?? new DocumentEdition(nomFichier, null, null, "Le document n'est pas encore produit : le service d'édition de RIG v2 le produira (l'édition est « à générer »).");
        // Une ligne de GED qui ne fait que pointer une piece numerisee (GDRG_GUID_VIDIGED, sans fichier) : RIG v2 lit le fichier dans VidiGED
        // (ServiceFichiers\METIER\GedRig.cs:86-96) ; la V3 le lit dans sa GED, ou la reprise des pieces numerisees l'a copie (lot 1 du
        // plan-e7d4ca9f, PiecesNumerisees).
        if (aLaGed && archive is null && versionPdf is null && numerisee is { } guid)
        {
            var piece = await PiecesNumerisees.LireAsync(baseGreffe, null, guid, ct);
            if (piece.Fichier is { } octets) return await TamponneAsync(octets);
            return new DocumentEdition(nomFichier, null, null, piece.Motif
                ?? $"La pièce numérisée {guid:D} du document {numero} n'est pas dans la GED de RIG V3 : elle n'a pas été reprise (RigV3.Transfert pieces).");
        }
        if (!aLaGed || (archive is null && versionPdf is null))
            return new DocumentEdition(nomFichier, null, null, $"Le document {numero} n'est pas dans la GED du greffe (GED_RIG).");
        string? motif = null;
        var fichier = archive is not null ? FichierGed.Extraire(archive, nom, out motif) : versionPdf;
        if (fichier is null && versionPdf is not null) fichier = versionPdf;
        return fichier is null ? new DocumentEdition(nomFichier, null, null, motif ?? "Le fichier du document est illisible.") : await TamponneAsync(fichier);

        // Le tampon « copie conforme » de l'edition se pose a la lecture : la GED garde le document sans lui (TamponCopieConforme).
        async Task<DocumentEdition> TamponneAsync(byte[] lu)
        {
            var type = await TamponCopieConforme.TypeAsync(baseGreffe, null, idEdition, ct);
            var (pdf, refus) = await TamponCopieConforme.AppliquerAsync(baseGreffe, null, type, lu, ct);
            return pdf is null ? new DocumentEdition(nomFichier, null, null, $"La copie conforme ne se fait pas : {refus}") : new DocumentEdition(nomFichier, FichierGed.Type(pdf), pdf);
        }
    }

    /// <summary>
    /// Les editions d'un geste, celles qui s'ouvrent marquees <see cref="EditionGeste.Produite"/> : un document deja produit
    /// (DMNED_NUM_DOCUMENT_EDITION), ou un ETAT pose par la V3 (FUSION_CRYSTAL avec sa REQUETE), qu'ApercuEtatV2 affiche -- le tableau des
    /// editions (TableauEditionsGeste.tsx) n'offre « Visualiser » que sur elles. Appele une fois pour tous les ecrivains, apres la validation
    /// du geste (EcrivainEcran.JouerAsync) : chaque ecrivain d'etat bâtit son tableau a sa facon. Decision du chef pour le lot 47 du plan-0b5d53ce.
    /// </summary>
    internal static async Task<EditionGeste[]> VisualisablesAsync(SqlConnection baseGreffe, EditionGeste[] editions, CancellationToken ct)
    {
        var aLire = editions.Where(e => e.IdEdition > 0 && !e.Produite).Select(e => e.IdEdition).Distinct().ToArray();
        if (aLire.Length == 0) return editions;
        var etats = await ApercuEtatV2.ColonnesAsync(baseGreffe, null, ct)
            ? $" OR (DMNED_TYPE_GENERATION = '{ApercuEtatV2.TypeEtat}' AND DMNED_PARAMETRE_GENERATION LIKE '%REQUETE=%')" : "";
        var marques = aLire.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand(
            $"SELECT DMNED_ID_DMNED FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND (DMNED_NUM_DOCUMENT_EDITION IS NOT NULL{etats})",
            baseGreffe);
        for (var i = 0; i < aLire.Length; i++) cmd.Parameters.AddWithValue(marques[i], aLire[i]);
        var ouvrables = new HashSet<int>();
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ouvrables.Add(r.GetInt32(0));
        ouvrables.UnionWith(await Editions.MaquettesV3.FabricablesAsync(baseGreffe, aLire, ct));
        return [.. editions.Select(e => ouvrables.Contains(e.IdEdition) ? e with { Produite = true } : e)];
    }

    /// <summary>La phase de traitement d'une edition en mots (DemandeEditionPourServices.cs:17-37) : I a fusionner, C a generer, G generee,
    /// P prete a imprimer, E emise ; un suffixe T « en cours », Z « en erreur ».</summary>
    internal static string Phase(string phase)
    {
        if (phase.Length == 0) return "";
        var base_ = phase[0] switch { 'I' => "à fusionner", 'C' => "à générer", 'G' => "générée", 'P' => "prête à imprimer", 'E' => "émise", 'Z' => "en erreur", _ => phase };
        return phase.Length > 1 ? phase[1] switch { 'T' => $"{base_} (en cours)", 'Z' => $"{base_} (en erreur)", _ => base_ } : base_;
    }
}
