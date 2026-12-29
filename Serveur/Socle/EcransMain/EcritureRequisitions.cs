using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Réquisitions » (PROC_REQUI, écran fait main web/src/ecrans/EcranRequisitions.tsx) : le geste TERMINER LA COMMANDE DE DOCUMENTS de RIG v2.
/// Joué par la route POST RoutesTerminerRequisitions.Terminer (ModuleRequisitions.cs) dans la transaction et le journal des gestes du socle
/// (EcrivainsEcrans.JouerAsync) : gardes d'écriture v2.* seulement. La relecture : LectureCommandesRequi.cs.
///
/// SOURCE : D:\RigApplication\Source\RCS\Exe\RIG_RECH_LET, l'exécutable que les greffes utilisent (lot 1 du plan-9ec7f16d, 22/12/2026 ; la première
/// version, du 28/11/2026, suivait l'ancien PROC_REQUI\frmREQUI.cs et sa seule branche sans facture au guichet) :
///   - l'affaire et la demande REQUI de l'ouverture (frmRechLET.cs CreerAffaire :2961-2973 ; Demande.CreateDemande, Outils\DLL\RigMetier\Demande\Demande.cs:476-535) ;
///   - la fenêtre d'impression (frmGestionImprimante.cs, btnValider_Click) : sans client facturé il faut « Non facturable », sans aucun client
///     il faut « Guichet » (ses messages au mot près) ; le destinataire est le facturé sauf « Autre destinataire » ; toque ou boîte : pas de frais postaux ;
///   - la table COMMANDE (TraiterTableCommande :2708-2771) : une ligne par document et par case, sur la REQUI ;
///   - PROC_RECH_LET.cs : les articles et la facture (DoGenererLesArticles :290-908), la lettre et la facture sur la REQUI, une demande LPLURI
///     « REQUI de la [n°] - [nom] » par commande et ses documents (DoGenererLesDemandesEditions :913-1680), l'EXPRIMER du client, la REQUI nommée
///     des numéros des LPLURI, toutes closes « V » (DoSauveAfterEtape). Les documents et les articles : EcritureDocumentsRequi.cs.
///     Une commande de décision va sur la demande LDEC de son affaire, un navire sur sa LPLURI ; les actes déposés se choisissent un par un
///     (PiecesRequi.cs, lot 22 du plan-9ec7f16d, 23/12/2026).
/// L'IMPRESSION attend le service d'édition. TRACE : famille « demande », « a cree ».
/// </summary>
// fix-ok: cause mesurée le 22/12/2026 sur RIG_DEV -- 5 382 des 9 142 LPLURI depuis 2025 portent un état d'inscriptions et 3 407 REQUI une facture, que
// cette écriture refusait : elle suivait frmREQUI.cs, un écran que les greffes n'utilisent plus. L'agent des colonnes *_ID_UTLST est soc.Compte.IdV2.
public static class EcritureRequisitions
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Réquisitions";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Creer];

    /// <summary>frmRechLET.cs, btnTerminer_Click.</summary>
    public const string SansCommande = "Aucune commande n'a été trouvée.";

    /// <summary>IsCommandesValides (PROC_RECH_LET.cs:74-76), au mot près.</summary>
    public static string SansDocument(int numero) => $"La commande n°{numero} ne contient aucun article. Veuillez vérifier votre saisie, ou supprimer cette commande si elle est inutile.";

    /// <summary>frmGestionImprimante.cs, btnValider_Click, au mot près.</summary>
    public const string SansClientFacture = "Vous devez selectionner un client de facturation ou cocher la case 'Non facturable'.";
    public const string SansClient = "Vous devez selectionner un client ou cocher la case 'Guichet'.";

    /// <summary>frmREQUI.cs, LancerTarification : un article inexistant ou en sommeil arrête la validation.</summary>
    public static string ArticleIntrouvable(string code)
        => $"Au moins un article est introuvable en base de données (inexistant ou en sommeil). Validation impossible. Article : {code}.";

    /// <summary>Termine la commande des Valeurs du geste (RoutesTerminerRequisitions.Cle).</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var commandes = new List<EcritureDocumentsRequi.Commande>();
        string[] cibles = [RoutesTerminerRequisitions.Dossier, RoutesTerminerRequisitions.NonInscrit, RoutesTerminerRequisitions.Decision, RoutesTerminerRequisitions.Navire];
        for (var n = 1; cibles.Select(champ => Valeur(geste, n, champ)).FirstOrDefault(v => v is { Length: > 0 }) is { } cle; n++)
        {
            if (Valeur(geste, n, RoutesTerminerRequisitions.Decision) is { Length: > 0 } || Valeur(geste, n, RoutesTerminerRequisitions.Navire) is { Length: > 0 })
            {
                var (horsDossier, motif) = await HorsDossierAsync(geste, n, ct);
                if (horsDossier is null) return IssueGeste.Refuser($"Commande n°{n} : {motif}. Rien n'est enregistré.");
                if (horsDossier.EstVide) return IssueGeste.Refuser(SansDocument(n));
                commandes.Add(horsDossier);
                continue;
            }
            var nonInscrit = Valeur(geste, n, RoutesTerminerRequisitions.Dossier) is not { Length: > 0 };
            if (!int.TryParse(cle, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return IssueGeste.Refuser($"La commande n°{n} ne porte pas un dossier de la base du greffe ({cle}).");
            if (await EcritureDocumentsRequi.LireCibleAsync(geste, nonInscrit, id, ct) is not { } cible)
                return IssueGeste.Refuser($"Le {(nonInscrit ? "non-inscrit" : "dossier")} {id} n'est pas dans la base du greffe. Rien n'est enregistré.");
            if (int.TryParse(Valeur(geste, n, RoutesTerminerRequisitions.Adresse), NumberStyles.None, CultureInfo.InvariantCulture, out var adresse) && adresse != cible.Adresse)
            {
                if (!await EcritureDocumentsRequi.EstSonAdresseAsync(geste, cible, adresse, ct))
                    return IssueGeste.Refuser($"Commande n°{n} : l'adresse choisie n'est plus celle du dossier {cible.Gestion}. Relancez la recherche ; rien n'est enregistré.");
                cible = cible with { Adresse = adresse };
            }
            PieceCommandee[] choisies;
            try { choisies = Valeur(geste, n, RoutesTerminerRequisitions.Pieces) is { Length: > 0 } json ? JsonSerializer.Deserialize<PieceCommandee[]>(json, GuichetCommandesWeb.Json)! : []; }
            catch (JsonException e) { return IssueGeste.Refuser($"Commande n°{n} : les pièces envoyées sont illisibles ({e.Message})."); }
            var (pieces, refusPiece) = await PiecesRequi.ResoudreAsync(geste, cible, choisies, ct);
            if (refusPiece is not null) return IssueGeste.Refuser($"Commande n°{n} : {refusPiece}. Rien n'est enregistré.");
            var (inscriptions, inconnue) = Inscriptions(Valeur(geste, n, RoutesTerminerRequisitions.Inscriptions));
            if (inconnue is not null) return IssueGeste.Refuser($"Commande n°{n} : le type d'inscription « {inconnue} » n'existe pas dans RIG v2. Rien n'est enregistré.");
            var c = new EcritureDocumentsRequi.Commande(n, cible)
            {
                Kbis = Nombre(geste, n, RoutesTerminerRequisitions.Kbis), Historique = Nombre(geste, n, RoutesTerminerRequisitions.Historique),
                ListeActes = Nombre(geste, n, RoutesTerminerRequisitions.Das), NonFaillite = Nombre(geste, n, RoutesTerminerRequisitions.CertifNonFaillite),
                NonRcs = Nombre(geste, n, RoutesTerminerRequisitions.CertifNonRcs), NonRsac = Nombre(geste, n, RoutesTerminerRequisitions.CertifNonRsac),
                ReductionCapital = Nombre(geste, n, RoutesTerminerRequisitions.NonOppoCapital), Fusion = Nombre(geste, n, RoutesTerminerRequisitions.NonOppoFusion),
                Tup = Nombre(geste, n, RoutesTerminerRequisitions.NonOppoTup), TupBodacc = Nombre(geste, n, RoutesTerminerRequisitions.NonOppoTupBodacc),
                BeInterne = Nombre(geste, n, RoutesTerminerRequisitions.BeInterne), BeExterne = Nombre(geste, n, RoutesTerminerRequisitions.BeExterne),
                DateNonFaillite = Jour(geste, n, RoutesTerminerRequisitions.DateCertifNonFaillite), DateNonRcs = Jour(geste, n, RoutesTerminerRequisitions.DateCertifNonRcs),
                DateNonRsac = Jour(geste, n, RoutesTerminerRequisitions.DateCertifNonRsac), Inscriptions = inscriptions, Pieces = pieces,
            };
            if (c.EstVide) return IssueGeste.Refuser(SansDocument(n));
            if (nonInscrit && c.Kbis > 0) return IssueGeste.Refuser($"Commande n°{n} : KBIS interdit, cette ligne n'est pas inscrite au registre. Rien n'est enregistré.");
            if (inscriptions.Count > 0 && cible.Entreprise is null)
                return IssueGeste.Refuser($"Commande n°{n} : l'entreprise du dossier {cible.Gestion} est introuvable, son état d'inscriptions ne peut pas être commandé.");
            // RIG v2 n'édite rien sans le dire quand l'adresse n'a pas d'établissement (PROC_RECH_LET.cs:1078-1093) ; la V3 le dit et n'écrit rien.
            if (c.NonRcs > 0 && cible.Dossier is not null && await EcritureDocumentsRequi.EtablissementAsync(geste, cible, ct) is null)
                return IssueGeste.Refuser($"Commande n°{n} : aucun établissement du dossier {cible.Gestion} à cette adresse, le certificat de non-inscription RCS ne peut pas être édité.");
            commandes.Add(c);
        }
        if (commandes.Count == 0) return IssueGeste.Refuser(SansCommande);

        // La fenêtre d'impression : les clients (frmGestionImprimante.cs, btnValider_Click).
        var guichet = Valeur(geste, RoutesTerminerRequisitions.ChampGuichet) == "1";
        ClientsGuichet clients;
        try
        {
            clients = Valeur(geste, RoutesTerminerRequisitions.ChampClients) is { Length: > 0 } json
                ? JsonSerializer.Deserialize<ClientsGuichet>(json, GuichetCommandesWeb.Json)! : new(null, null, false, true, guichet);
        }
        catch (JsonException e) { return IssueGeste.Refuser($"Le choix des clients envoyé est illisible : {e.Message}"); }
        var destinataireChoisi = clients.DestinataireDistinct ? clients.Destinataire : clients.Facture;
        if (clients.Facture is null && !clients.SansFacture) return IssueGeste.Refuser(SansClientFacture);
        if (clients.Facture is null && destinataireChoisi is null && !guichet) return IssueGeste.Refuser(SansClient);
        // RIG v2 renvoie sans rien dire (frmRechLET.cs:2380) ; la V3 dit ce qui manque.
        if (destinataireChoisi is null && !(clients.SansFacture && guichet)) return IssueGeste.Refuser(SansClient);

        int? agentV2 = await EcritureCommandesWeb.OperateurAsync(geste, ct);
        var maintenant = geste.Maintenant;
        // L'ouverture : l'affaire et la demande REQUI.
        var affaire = await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?>
        {
            ["CreeLe"] = maintenant, ["IdCompteCreateur"] = await DemandesRcs.CompteAsync(geste, ct), ["Libelle"] = "REQUI",
        }, ct);
        var (requi, refus) = await DemandeAsync(geste, affaire, "REQUI", "REQUI", ct);
        if (requi is null) return IssueGeste.Refuser($"{refus} La commande n'est pas enregistrée.");
        // La REQUI prend le dossier de sa première commande ; une décision ou un navire n'en a pas (:972-984).
        if (commandes[0] is { Decision: null, Navire: null }) await RattacherAsync(geste, requi.Value.Id, commandes[0].Cible, ct);

        foreach (var c in commandes)
            foreach (var (type, quantite) in EcritureDocumentsRequi.LignesCommande(c))
                await geste.InsererAsync("rcs.Commande", "Id", new Dictionary<string, object?>
                {
                    ["CommandeeLe"] = maintenant, ["TypeCommande"] = type, ["Quantite"] = quantite, ["IdDemande"] = requi.Value.Id,
                    ["IdDossier"] = await DossierDeAsync(geste, c.Cible, ct), ["Provenance"] = "REQUI", ["EstAuGuichet"] = guichet,
                }, ct);

        // Le client et ses adresses, puis les articles et la facture (la fenêtre de facturation précède les documents).
        var (info, toque) = destinataireChoisi is null ? (null, false) : await GuichetCommandesWeb.DestinataireAsync(geste, destinataireChoisi, ct);
        if (destinataireChoisi is not null && info is null && !guichet) return IssueGeste.Refuser(GuichetCommandesWeb.ClientSansAdresse);
        if ((clients.Facture ?? destinataireChoisi) is { } client) await DemandesRcs.DemandeurAsync(geste, requi.Value.Id, client.Id, ct);
        EcritureFactures.FactureEcrite? facture = null;
        if (!clients.SansFacture)
        {
            var (lignes, absent) = await GuichetCommandesWeb.TarifierAsync(geste, await EcritureDocumentsRequi.ArticlesAsync(geste, commandes, !guichet && !toque, ct), ct);
            if (absent is not null) return IssueGeste.Refuser(ArticleIntrouvable(absent));
            await GuichetCommandesWeb.EcrireArticlesAsync(geste, lignes, affaire, requi.Value.Numero, clients.Facture!.Id, agentV2, ct);
            (facture, var refusFacture) = await EcritureFactures.FacturerDemandeAsync(geste, requi.Value.Numero, ct);
            if (facture is null) return IssueGeste.Refuser($"{refusFacture} La commande n'est pas enregistrée.");
        }

        // Les documents : la lettre et la facture sur la REQUI, puis une LPLURI par commande.
        var (sortie, refusSortie) = await EcritureDocumentsRequi.SortieAsync(geste, await EcritureDocumentsRequi.LireDestinataireAsync(geste, info, toque, ct), agentV2, ct);
        if (sortie is null) return IssueGeste.Refuser(refusSortie!);
        var documents = await EcritureDocumentsRequi.SurLaRequiAsync(geste, sortie, requi.Value.Id, requi.Value.Numero, !guichet, facture is not null, ct);
        var (numeros, ecrites) = (new List<string>(), new List<string>());
        var decisions = commandes.Where(c => c.Decision is not null).ToList();
        if (decisions.Count > 0)
        {
            var (ldec, refusLdec) = await LdecAsync(geste, decisions[0].Decision!, ct);
            if (ldec is null) return IssueGeste.Refuser($"{refusLdec} La commande n'est pas enregistrée.");
            documents.AddRange(await EcritureDocumentsRequi.SurLaLdecAsync(geste, sortie, ldec.Value.Id, ldec.Value.Numero, decisions, ct));
            await CloturerAsync(geste, ldec.Value.Id, null, ct);
            ecrites.Add(ldec.Value.Numero);
        }
        foreach (var c in commandes.Where(c => c.Decision is null))
        {
            var (demande, refusLpluri) = await DemandeAsync(geste, affaire, GuichetCommandesWeb.NomLpluri(requi.Value.Numero, c.Cible.Nom), "LPLURI", ct);
            if (demande is null) return IssueGeste.Refuser($"{refusLpluri} La commande n'est pas enregistrée.");
            await RattacherAsync(geste, demande.Value.Id, c.Cible, ct);
            numeros.Add(demande.Value.Numero);
            if (c.Navire is not null) documents.Add(await EcritureDocumentsRequi.SurLeNavireAsync(geste, sortie, demande.Value.Id, c, ct));
            else documents.AddRange(await EcritureDocumentsRequi.SurLaLpluriAsync(geste, sortie, demande.Value.Id, demande.Value.Numero, c, ct));
            await CloturerAsync(geste, demande.Value.Id, null, ct);
        }
        var liste = GuichetCommandesWeb.NomRequi(numeros);
        await CloturerAsync(geste, requi.Value.Id, liste, ct);
        ecrites.AddRange(numeros);

        var apres = new { Demande = requi.Value.Numero, Demandes = string.Join(";", ecrites), sortie.Imprimante, sortie.Sceau, Guichet = guichet, Facture = facture?.Numero, MontantTtc = facture?.Ttc,
                          Documents = documents.Select(d => new { d.Modele, d.Nombre }) };
        var traces = new List<TraceGeste>
        {
            new("demande", $"la commande de réquisitions {requi.Value.Numero}", requi.Value.Id.ToString(CultureInfo.InvariantCulture), "a cree", null, apres),
        };
        if (facture is not null) traces.Add(EcritureFactures.Trace(facture));
        return IssueGeste.Ecrit($"Votre commande est terminée : demande {requi.Value.Numero} ({commandes.Count} commande(s), demande(s) {string.Join(";", ecrites)}, "
                              + $"{documents.Count} édition(s) pour l'imprimante « {sortie.Imprimante} »). "
                              + (facture is null ? "Non facturée. " : $"Facture n°{facture.Numero} : {CriteresConsultation.Euros(facture.Ttc)} TTC. ")
                              + (guichet ? "Remise au guichet." : "Envoyée avec sa lettre.") + " L'impression attend le service d'édition.",
            [requi.Value.Numero], [.. traces]);
    }

    /// <summary>La commande d'une décision (copies, expéditions) ou d'un navire ; le motif quand elle ne peut pas être servie.</summary>
    private static async Task<(EcritureDocumentsRequi.Commande? Commande, string? Refus)> HorsDossierAsync(GesteEnCours geste, int n, CancellationToken ct)
    {
        if (Valeur(geste, n, RoutesTerminerRequisitions.Navire) is { Length: > 0 } numero)
            return await PiecesRequi.LireNavireAsync(geste, numero, ct) is not { } navire ? (null, $"le navire {numero} n'est pas dans la base du greffe")
                : (new(n, new(null, null, navire.Id, "", navire.Nom, "", "", null)) { Navire = numero, NombreNavire = Nombre(geste, n, RoutesTerminerRequisitions.NombreNavire) }, null);
        if (!int.TryParse(Valeur(geste, n, RoutesTerminerRequisitions.Decision), NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return (null, "la décision envoyée est illisible");
        var (decision, refus) = await PiecesRequi.LireDecisionAsync(geste, id, ct);
        return decision is null ? (null, refus)
            : (new(n, new(null, null, null, decision.Role, decision.Nom, "", "", null)) { Decision = decision, DjCopie = Nombre(geste, n, RoutesTerminerRequisitions.DjCopie), DjExpedition = Nombre(geste, n, RoutesTerminerRequisitions.DjExpedition) }, null);
    }

    /// <summary>La demande LDEC, sur l'affaire de la décision et nommée d'elle (Demande.CreateDemande, :1530) ; ce qu'elle concerne est l'instance (RIG v2 l'ecrivait sous le code DECISION_JUD).</summary>
    private static async Task<((int Id, string Numero)? Demande, string? Refus)> LdecAsync(GesteEnCours geste, PiecesRequi.Decision d, CancellationToken ct)
    {
        if (d.Affaire is not { } affaire) return (null, $"L'affaire {d.Role} n'a pas de dossier d'affaire.");
        var (demande, refus) = await DemandeAsync(geste, affaire, d.Nom, "LDEC", ct);
        if (demande is not { } cree) return (null, refus);
        await CreationV2.RattacherAsync(geste, new CreationV2.DemandeCreee(cree.Id, cree.Numero, affaire), d.Nom, d.Role, $"{d.Role} {d.Repertoire}".Trim(), DemandesRcs.Instance, d.Instance.ToString(CultureInfo.InvariantCulture), ct);
        return (cree, null);
    }

    /// <summary>« SS=1;PN=2 » : les cases d'inscription de RIG v2 et leur quantité ; la première inconnue, sinon null.</summary>
    internal static (IReadOnlyList<(EcritureDocumentsRequi.CaseInscription Case, int Quantite)> Cases, string? Inconnue) Inscriptions(string? valeur)
    {
        var lues = new List<(EcritureDocumentsRequi.CaseInscription, int)>();
        foreach (var morceau in (valeur ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parties = morceau.Split('=');
            if (EcritureDocumentsRequi.Cases.FirstOrDefault(c => c.Libelle == parties[0]) is not { } trouvee) return ([], parties[0]);
            if (parties.Length == 2 && int.TryParse(parties[1], NumberStyles.None, CultureInfo.InvariantCulture, out var quantite) && quantite > 0)
                lues.Add((trouvee, quantite));
        }
        return (lues, null);
    }

    /// <summary>Demande.CreateDemande (Demande.cs:476-524) : numéro DMD, qualifiée « Q », en cours, l'agent, sur l'affaire.</summary>
    private static async Task<((int Id, string Numero)? Demande, string? Refus)> DemandeAsync(GesteEnCours geste, int affaire, string nom,
        string codeProcessus, CancellationToken ct)
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (null, refus);
        // Demande.CreateDemande : qualifiee « Q », en cours -- son arrivee et sa ligne ouverte avec elle (CreationV2.InsererDemandeAvecArriveeAsync).
        var (id, refusArrivee) = await CreationV2.InsererDemandeAvecArriveeAsync(geste, codeProcessus, "Q", new Dictionary<string, object?>
        {
            ["NumeroDemande"] = numero, ["Etat"] = "Q", ["EstEnCours"] = true, ["IdAffaire"] = affaire,
            ["Nom"] = nom, ["NumeroIndicatif"] = "", ["CodeFonction"] = codeProcessus, ["CreeLe"] = geste.Maintenant,
            ["NomAgent"] = geste.Agent.NomAffiche,
        }, ct);
        if (id is null) return (null, refusArrivee);
        return ((id.Value, numero), null);
    }

    /// <summary>Le dossier de la commande : celui du registre, ou celui du non-inscrit.</summary>
    private static async Task<int?> DossierDeAsync(GesteEnCours geste, EcritureDocumentsRequi.Cible cible, CancellationToken ct)
    {
        if (cible.NonInscrit is not { } numero) return cible.Dossier;
        await using var r = await geste.LireAsync($"SELECT {EtablissementsRcs.Dossier(true, "@n")}", ct, new SqlParameter("@n", numero));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }

    /// <summary>Le dossier (aucun pour un non-inscrit), l'entreprise et le numéro de gestion de la commande sur la demande (PROC_RECH_LET.cs:968-995).</summary>
    private static async Task RattacherAsync(GesteEnCours geste, int demande, EcritureDocumentsRequi.Cible cible, CancellationToken ct)
    {
        await geste.EcrireAsync("UPDATE rcs.Demande SET NumeroIndicatif = LEFT(@gestion, 14) WHERE Id = @id", ct, new SqlParameter("@gestion", cible.Gestion), new SqlParameter("@id", demande));
        await DemandesRcs.LierAsync(geste, demande, ct, ("IdDossier", cible.Dossier), ("IdEntreprise", cible.Entreprise));
    }

    /// <summary>Demande.Cloturer (Demande.cs:766, :735-756) : validée « V », plus en cours ; <paramref name="nom"/> : le nouveau nom.</summary>
    private static async Task CloturerAsync(GesteEnCours geste, int demande, string? nom, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE rcs.Demande SET Etat = 'V', EstEnCours = 0, Nom = CASE WHEN @nom IS NULL THEN Nom ELSE NULLIF(@nom, '') END WHERE Id = @id
            """, ct, new SqlParameter("@nom", (object?)nom ?? DBNull.Value), new SqlParameter("@id", demande));
        await CreationV2.DaterValidationAsync(geste, demande, ct);
        await CreationV2.CloreSessionAsync(geste, demande, "V", ct);
    }

    private static string? Valeur(GesteEnCours geste, string cle)
        => geste.Demande.Valeurs.TryGetValue(cle, out var v) ? v?.Trim() : null;

    private static string? Valeur(GesteEnCours geste, int n, string champ) => Valeur(geste, RoutesTerminerRequisitions.Cle(n, champ));

    private static int Nombre(GesteEnCours geste, int n, string champ)
        => int.TryParse(Valeur(geste, n, champ), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 0;

    private static DateTime Jour(GesteEnCours geste, int n, string champ)
        => CreationV2.Date(Valeur(geste, n, champ) ?? "") ?? geste.Maintenant.Date;
}
