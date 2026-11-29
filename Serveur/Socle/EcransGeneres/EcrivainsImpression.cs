using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES GESTES DES DEUX ECRANS DU SERVICE D'IMPRESSION (lot 6 du plan « Copie de dev de RIG v3 enrichie », 29/11/2026), ecrits dans les
// tables des bases communes reprises dans la base du greffe (commun.PAPERCUT, commun.TRAVAIL_IMPRESSION ; la garde d'ecriture les
// admet, EcrivainEcran.cs). Mode d'emploi : EcrivainEcran.cs ; les listes : LecteursImpression.cs.
//
// CE QUE LA V3 NE FAIT PAS (nomme) : IMPRIMER. Dans RIG v2, « Imprimer » (PaperCut) et « Relancer » (Suivi) appellent le service
// WCF d'impression (RigServiceClient.ClientImpression), qui ECRIT le travail recu dans TRAVAIL_IMPRESSION (Travail.cs:119-143 :
// statut AttenteTraitement, soumis maintenant, puis le planificateur l'imprime). La V3 n'a pas ce service : le geste ecrit le travail
// tel que le service l'ecrit a la reception -- la demande d'impression, en attente -- et rien ne sort sur l'imprimante. C'est la
// decision des gestes de RIG v2 qui n'ecrivent rien eux-memes : la demande est posee dans la file (EditionsEtatsV2.PoserAsync).
// Le serveur de traitement (TRVIMPR_MACHINE_SERVEUR) reste vide : aucun service ne l'a pris.
// ============================================================

/// <summary>
/// « File d'impression » (PROC_PAPERCUT) : les deux boutons de chaque imprimante de la vue globale de RIG v2
/// (Source\RIG\DLL\Processus\PROC_PAPERCUT\ETP_PAPERCUT\OPE_VUE_GLOBALE.cs, Dgv_CellContentClick :68-84), sur la file de l'agent :
///   - « Imprimer » (_Imprimer, :111-142) : remet a imprimer les documents de l'imprimante et de l'agent (p.Sauve, :115-122 -- la
///     requete ne vise que des documents DEJA a imprimer, PPC_NE_PAS_IMPRIMER = 0 et PPC_DATE_IMPRESSION NULL,
///     Papercut.GetPapercutByNomImpUser :43-57 : rien a changer, la V3 ne l'ecrit pas), puis demande au service d'imprimer la file
///     PaperCut (ClientImpression.ImprimePapercut, :124-125 ; ServiceImpression.svc.cs:82-120) : la V3 ecrit le travail que le service
///     ecrit a la reception (en tete du fichier) -- un lot PaperCut sans document (DescriptionLot.ImpressionPapercut, une liasse
///     « Impression papercut », titre et programme vides), imprimante et utilisateur de la ligne. La ligne passe « Impression
///     demandée » (LecteurFileImpression).
///   - « Vider » (_ViderPapercut, :86-109) : DELETE FROM PAPERCUT WHERE PPC_UTILISATEUR = l'agent AND PPC_NOM_IMPRIMANTE =
///     l'imprimante (toutes ses imprimantes si le nom contient « * ») -- documents imprimes compris, sans autre filtre ; la V3 s'en
///     tient aux documents du greffe (ceux que l'ecran montre : la V2 n'a que les imprimantes du greffe, RIMPW_CODE_GREFFE).
/// CONTROLES, avant toute ecriture : un geste connu, une imprimante cochee ; une imprimante et un utilisateur nommes (la V2 sort sans
/// rien faire sinon, :87-89, :112-114 ; messages de FORM_PAPERCUT._Imprimer, :110-117) ; la file est celle de l'agent qui joue le
/// geste -- la V2 n'en montre pas d'autre (AmiEnvironment.UserName, :75, :78) : celle d'un autre agent est refusee par le message de
/// RIG v2 sur l'utilisateur ; « Vider » une file deja vide est refuse (la V2 executerait un DELETE sans effet).
/// La confirmation de « Vider » (:90-96) est celle de l'ecran. Trace : famille « demande » (un travail d'impression).
/// </summary>
internal sealed class EcrivainFileImpression : IEcrivainEcran
{
    public string Procedure => "PROC_PAPERCUT";
    public string Ecran => "File d'impression";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur (ModifierEnvois.cs), au mot pres : les deux colonnes boutons de la vue globale.</summary>
    internal const string Imprimer = "Imprimer", Vider = "Vider";

    /// <summary>Les messages de RIG v2 (FORM_PAPERCUT._Imprimer, :110-117), au mot pres.</summary>
    internal const string SansImprimante = "Le nom de l'imprimante n'est pas défini.",
                          SansDroit = "Le nom de l'utilisateur n'est pas défini ou vous n'avez pas les droits pour effectuer cette action.";

    // Les documents de la file d'un agent sur une imprimante (ou toutes, « * »), parmi ceux du greffe : a imprimer (non imprimes, pas
    // « ne pas imprimer », avec leur fichier : GetPapercutByNomImpUser) et en tout (ce que « Vider » supprime).
    private const string Documents = """
        SELECT ISNULL(SUM(CASE WHEN p.PPC_DATE_IMPRESSION IS NULL AND p.PPC_NE_PAS_IMPRIMER = 0 AND p.PPC_FICHIER IS NOT NULL THEN 1 ELSE 0 END), 0) AS AImprimer,
               ISNULL(SUM(CASE WHEN p.PPC_DATE_IMPRESSION IS NULL AND p.PPC_NE_PAS_IMPRIMER = 0 AND p.PPC_FICHIER IS NOT NULL THEN p.PPC_NB_FEUILLES ELSE 0 END), 0) AS Feuilles,
               COUNT(*) AS Tous
        FROM commun.PAPERCUT AS p
        WHERE p.PPC_UTILISATEUR = @u AND (@toutes = 1 OR p.PPC_NOM_IMPRIMANTE = @imp)
          AND p.PPC_ID_TRVIMPR IN (SELECT t.TRVIMPR_ID FROM commun.TRAVAIL_IMPRESSION AS t WHERE t.TRVIMPR_CODE_GREFFE = @g)
        """;

    private const string Vidage = """
        DELETE FROM commun.PAPERCUT
        WHERE PPC_UTILISATEUR = @u AND (@toutes = 1 OR PPC_NOM_IMPRIMANTE = @imp)
          AND PPC_ID_TRVIMPR IN (SELECT t.TRVIMPR_ID FROM commun.TRAVAIL_IMPRESSION AS t WHERE t.TRVIMPR_CODE_GREFFE = @g)
        """;

    private sealed record File(string Id, string Agent, string Imprimante);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom != Imprimer && nom != Vider) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser(nom == Imprimer ? "Aucune imprimante cochée : rien n'est imprimé." : "Aucune imprimante cochée : rien n'est vidé.");
        var files = new List<File>();
        foreach (var id in ids)
        {
            var coupe = id.IndexOf(LecteurFileImpression.Separateur);
            var agent = coupe < 0 ? "" : id[..coupe].Trim();
            var imprimante = coupe < 0 ? id.Trim() : id[(coupe + 1)..].Trim();
            if (imprimante.Length == 0) return IssueGeste.Refuser(SansImprimante);
            if (agent.Length == 0 || !string.Equals(agent, geste.Agent.CompteWindows, StringComparison.OrdinalIgnoreCase))
                return IssueGeste.Refuser(SansDroit);
            files.Add(new File(id, agent, imprimante));
        }
        var greffe = await GreffeAsync(geste, ct);
        if (greffe is null) return IssueGeste.Refuser("La base du greffe n'a reçu aucune reprise des bases communes : aucune file d'impression.");

        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var f in files)
        {
            var parametres = () => new[]
            {
                new SqlParameter("@u", f.Agent), new SqlParameter("@imp", f.Imprimante), new SqlParameter("@g", greffe),
                new SqlParameter("@toutes", f.Imprimante.Contains('*') ? 1 : 0),
            };
            int aImprimer, feuilles, tous;
            await using (var r = await geste.LireAsync(Documents, ct, parametres()))
            {
                await r.ReadAsync(ct);
                aImprimer = Convert.ToInt32(r["AImprimer"], CultureInfo.InvariantCulture);
                feuilles = Convert.ToInt32(r["Feuilles"], CultureInfo.InvariantCulture);
                tous = Convert.ToInt32(r["Tous"], CultureInfo.InvariantCulture);
            }
            var objet = $"la file PaperCut de l'imprimante {f.Imprimante} ({f.Agent})";
            if (nom == Vider)
            {
                if (tous == 0) return IssueGeste.Refuser($"La file PaperCut de l'imprimante {f.Imprimante} est déjà vide : rien n'est supprimé.");
                var supprimes = await geste.EcrireAsync(Vidage, ct, parametres());
                traces.Add(new TraceGeste("demande", objet, f.Id, "a supprime",
                    new Dictionary<string, string> { ["Documents"] = Nombre(supprimes) }, null));
                faits.Add(supprimes > 1 ? $"{supprimes} documents supprimés de la file de l'imprimante {f.Imprimante}"
                                        : $"1 document supprimé de la file de l'imprimante {f.Imprimante}");
                continue;
            }
            var travail = await geste.InsererAsync("commun.TRAVAIL_IMPRESSION", "TRVIMPR_ID", new Dictionary<string, object?>
            {
                ["TRVIMPR_DESCRIPTION_LOT"] = DescriptionLotPaperCut(greffe, f.Imprimante, f.Agent),
                ["TRVIMPR_NOM_IMPRIMANTE"] = f.Imprimante,
                ["TRVIMPR_DATE_SOUMISSION"] = geste.Maintenant,
                ["TRVIMPR_STATUS"] = "AttenteTraitement",
                ["TRVIMPR_NB_FICHIERS"] = 0,
                ["TRVIMPR_UTILISATEUR"] = f.Agent,
                ["TRVIMPR_CODE_GREFFE"] = greffe,
                ["TRVIMPR_TITRE"] = "",
                ["TRVIMPR_PROGRAMME_EMETTEUR"] = "",
            }, ct);
            traces.Add(new TraceGeste("demande", objet, f.Id, "a cree", null, new Dictionary<string, string>
            {
                ["Travail d'impression"] = Nombre(travail),
                ["Statut"] = "AttenteTraitement",
                ["Documents à imprimer"] = Nombre(aImprimer),
                ["Feuilles"] = Nombre(feuilles),
            }));
            faits.Add($"impression de l'imprimante {f.Imprimante} demandée (travail {travail}, {(aImprimer > 1 ? $"{aImprimer} documents" : $"{aImprimer} document")}, "
                      + $"{(feuilles > 1 ? $"{feuilles} feuilles" : $"{feuilles} feuille")})");
        }
        var message = string.Join(" ; ", faits) + ".";
        if (nom == Imprimer) message += " La V3 n'a pas de service d'impression : la demande attend, rien ne sort sur l'imprimante.";
        return IssueGeste.Ecrit(char.ToUpperInvariant(message[0]) + message[1..], [.. files.Select(f => f.Id)], [.. traces]);
    }

    /// <summary>Le greffe de la base (LectureCommune.GreffeAsync), lu dans la transaction du geste.</summary>
    internal static async Task<string?> GreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
    }

    /// <summary>
    /// La description du lot que le service ecrit pour « Imprimer » (ServiceImpression.svc.cs:83-104), au format de son
    /// DataContractSerializer (Travail.InitialisePersistence, Travail.cs:133-140 ; membres par ordre alphabetique, espace de noms du
    /// contrat ServiceImpression) : une liasse « Impression papercut » sans document, A4, bac NORMAL, sans agrafage. La machine
    /// emettrice, celle du service, reste nulle.
    /// </summary>
    internal static string DescriptionLotPaperCut(string greffe, string imprimante, string utilisateur)
    {
        XNamespace c = "http://schemas.datacontract.org/2004/07/ServiceImpression";
        XNamespace i = "http://www.w3.org/2001/XMLSchema-instance";
        var lot = new XElement(c + "DescriptionLot", new XAttribute(XNamespace.Xmlns + "i", i),
            new XElement(c + "CodeGreffe", greffe),
            new XElement(c + "DescriptionsLiasses",
                new XElement(c + "DescriptionLiasse",
                    new XElement(c + "DescriptionsDocuments"),
                    new XElement(c + "ParametresImpressionLiasse",
                        new XElement(c + "Agrafage", "false"), new XElement(c + "AlgorithmeOMR", ""), new XElement(c + "BacSortie", "NORMAL"),
                        new XElement(c + "Code2D", ""), new XElement(c + "FormatPage", "A4"), new XElement(c + "ParFichier", "false")),
                    new XElement(c + "Titre", "Impression papercut"))),
            new XElement(c + "ImpressionPapercut", "true"),
            new XElement(c + "MachineEmettrice", new XAttribute(i + "nil", "true")),
            new XElement(c + "NomImprimante", imprimante),
            new XElement(c + "ProgrammeEmetteur", ""),
            new XElement(c + "Titre", ""),
            new XElement(c + "Utilisateur", utilisateur));
        return lot.ToString(SaveOptions.DisableFormatting);
    }

    internal static string Nombre(int n) => n.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// « Suivi d'impression » (PROC_SUIVI_IMPRESSION) : le menu de la ligne de RIG v2 (Source\Outils\Exe\Processus\PROC_SUIVI_IMPRESSION\
/// Resultat\OPE_RESULTAT.cs, cmsImpressions :201-246 ; OPE_RESULTAT.Designer.cs:109, :116, :128) :
///   - « Relancer » / « Relancer sur l'imprimante PS » (_Relancer, :217-233) : renvoie la description du lot au service
///     d'impression, sur l'imprimante du travail ou sur « PS » (ClientImpression(imprimante).ImprimeLot(xml) : le lot relu, son
///     imprimante remplacee, ClientImpression.cs:49-58) ; le service ecrit le NOUVEAU travail (en tete du fichier : AttenteTraitement,
///     programme, machine emettrice, utilisateur, greffe et titre du lot, nombre de fichiers = ses documents) ; puis, si l'envoi
///     reussit et que le travail n'avait pas reussi (EstEnEchec : statut autre que ImpressionReussie, TravailImpressionBD.cs:16),
///     son statut passe « Annule » (:228-231) ;
///   - « Supprimer » (:205-213) : apres confirmation (celle de l'ecran), detruit la ligne de TRAVAIL_IMPRESSION (travail.Delete(null)
///     -- sans connexion, ses documents PaperCut ne sont PAS supprimes, TravailImpressionBD.cs:283-286).
/// CONTROLES, avant toute ecriture : un geste connu, un travail coche ; chaque travail existe parmi ceux du greffe (un agent du greffe
/// ne voit que les siens, OPE_RECHERCHE.cs:58-61) ; pour une relance, une description de lot lisible -- la V2 la relit
/// (DataContractSerializer.ReadObject) et s'arrete sur une description illisible. La V2 n'agit que sur UNE ligne choisie
/// (_GetTravailImpSelected, :238-245) ; la V3 sur chaque ligne cochee. Trace : famille « demande ».
/// NON REPRIS (nomme) : l'imprimante « PS » est ecrite telle quelle -- la V2 la resout en nom Windows dans IMPRIMANTE_WINDOWS (table de
/// COMMUN_RIG non reprise) et refuse une imprimante absente ou hors du service (ClientImpression.cs:20-28) ; le compte rendu du service
/// (« Erreur : (...) », :225-226) : aucun service n'est appele.
/// </summary>
internal sealed class EcrivainSuiviImpression : IEcrivainEcran
{
    public string Procedure => "PROC_SUIVI_IMPRESSION";
    public string Ecran => "Suivi d'impression";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Les gestes du descripteur (Surveiller.cs), au mot pres (OPE_RESULTAT.Designer.cs:109, :116, :128).</summary>
    internal const string Relancer = "Relancer", RelancerPs = "Relancer sur l'imprimante PS", Supprimer = "Supprimer";

    /// <summary>L'imprimante forcee de « Relancer sur l'imprimante PS » (tsmiRelancerSurPS_Click, :214-216).</summary>
    internal const string ImprimantePs = "PS";

    private const string Travail = """
        SELECT t.TRVIMPR_ID, t.TRVIMPR_DESCRIPTION_LOT, t.TRVIMPR_NOM_IMPRIMANTE, t.TRVIMPR_STATUS, t.TRVIMPR_TITRE
        FROM commun.TRAVAIL_IMPRESSION AS t
        WHERE t.TRVIMPR_ID = @id AND t.TRVIMPR_CODE_GREFFE = @g
        """;

    private sealed record Lu(int Id, string? Description, string Imprimante, string Statut, string? Titre);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom != Relancer && nom != RelancerPs && nom != Supprimer) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser(nom == Supprimer ? "Aucun travail coché : rien n'est détruit." : "Aucun travail coché : rien n'est relancé.");
        var greffe = await EcrivainFileImpression.GreffeAsync(geste, ct);

        var travaux = new List<Lu>();
        foreach (var id in ids)
        {
            Lu? lu = null;
            if (greffe is not null && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var numero))
                await using (var r = await geste.LireAsync(Travail, ct, new SqlParameter("@id", numero), new SqlParameter("@g", greffe)))
                    if (await r.ReadAsync(ct))
                        lu = new Lu(numero, r["TRVIMPR_DESCRIPTION_LOT"] as string, (string)r["TRVIMPR_NOM_IMPRIMANTE"], (string)r["TRVIMPR_STATUS"],
                                    r["TRVIMPR_TITRE"] as string);
            if (lu is null) return IssueGeste.Refuser($"Travail d'impression introuvable parmi ceux du greffe ({id}).");
            if (nom != Supprimer && Lot(lu.Description) is null)
                return IssueGeste.Refuser($"Le travail {id} ne se relance pas : la description de son lot est illisible pour le service d'impression.");
            travaux.Add(lu);
        }

        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var t in travaux)
        {
            var id = EcrivainFileImpression.Nombre(t.Id);
            var objet = $"le travail d'impression {id}{(string.IsNullOrWhiteSpace(t.Titre) ? "" : $" ({t.Titre.Trim()})")}";
            if (nom == Supprimer)
            {
                await geste.EcrireAsync("DELETE FROM commun.TRAVAIL_IMPRESSION WHERE TRVIMPR_ID = @id", ct, new SqlParameter("@id", t.Id));
                traces.Add(new TraceGeste("demande", objet, id, "a supprime",
                    new Dictionary<string, string> { ["Statut"] = t.Statut, ["Imprimante"] = t.Imprimante }, null));
                faits.Add($"travail {id} détruit");
                continue;
            }
            var imprimante = nom == RelancerPs ? ImprimantePs : t.Imprimante;
            var lot = Lot(t.Description)!;
            var c = lot.Name.Namespace;
            lot.Element(c + "NomImprimante")?.SetValue(imprimante);
            string? Membre(string nomMembre) => lot.Element(c + nomMembre) is { } e && e.Attribute(XNamespace.Get("http://www.w3.org/2001/XMLSchema-instance") + "nil")?.Value != "true"
                ? e.Value : null;
            var nouveau = await geste.InsererAsync("commun.TRAVAIL_IMPRESSION", "TRVIMPR_ID", new Dictionary<string, object?>
            {
                ["TRVIMPR_DESCRIPTION_LOT"] = lot.ToString(SaveOptions.DisableFormatting),
                ["TRVIMPR_NOM_IMPRIMANTE"] = imprimante,
                ["TRVIMPR_DATE_SOUMISSION"] = geste.Maintenant,
                ["TRVIMPR_STATUS"] = "AttenteTraitement",
                ["TRVIMPR_NB_FICHIERS"] = lot.Descendants(c + "DescriptionDocument").Count(),
                ["TRVIMPR_MACHINE_EMETTRICE"] = Membre("MachineEmettrice"),
                ["TRVIMPR_UTILISATEUR"] = Membre("Utilisateur"),
                ["TRVIMPR_CODE_GREFFE"] = Membre("CodeGreffe"),
                ["TRVIMPR_TITRE"] = Membre("Titre"),
                ["TRVIMPR_PROGRAMME_EMETTEUR"] = Membre("ProgrammeEmetteur"),
            }, ct);
            traces.Add(new TraceGeste("demande", $"le travail d'impression {EcrivainFileImpression.Nombre(nouveau)}", EcrivainFileImpression.Nombre(nouveau), "a cree", null,
                new Dictionary<string, string> { ["Relance du travail"] = id, ["Imprimante"] = imprimante, ["Statut"] = "AttenteTraitement" }));
            var annule = t.Statut != "ImpressionReussie";
            if (annule)
            {
                await geste.EcrireAsync("UPDATE commun.TRAVAIL_IMPRESSION SET TRVIMPR_STATUS = 'Annule' WHERE TRVIMPR_ID = @id", ct, new SqlParameter("@id", t.Id));
                traces.Add(new TraceGeste("demande", objet, id, "a modifie",
                    new Dictionary<string, string> { ["Statut"] = t.Statut }, new Dictionary<string, string> { ["Statut"] = "Annule" }));
            }
            faits.Add($"travail {id} renvoyé sur l'imprimante {imprimante} : travail {nouveau} en attente{(annule ? $", le travail {id} passe « Annule »" : "")}");
        }
        var message = string.Join(" ; ", faits) + ".";
        if (nom != Supprimer) message += " La V3 n'a pas de service d'impression : la demande attend, rien ne sort sur l'imprimante.";
        return IssueGeste.Ecrit(char.ToUpperInvariant(message[0]) + message[1..], [.. travaux.Select(t => EcrivainFileImpression.Nombre(t.Id))], [.. traces]);
    }

    /// <summary>La description du lot relue comme le client du service la relit (DescriptionLot de son contrat) ; null si illisible.</summary>
    private static XElement? Lot(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        try
        {
            var lot = XElement.Parse(description);
            return lot.Name.LocalName == "DescriptionLot" && lot.Name.NamespaceName == "http://schemas.datacontract.org/2004/07/ServiceImpression" ? lot : null;
        }
        catch (XmlException) { return null; }
    }
}
