using System.Data;
using System.Globalization;
using System.Net;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// L'ENROLEMENT PAR LE SITE WEB DU GREFFE (TMS_SWLG_ENROLEMENT et processus ETA_WEB de RIG v2 ; lot 30 du plan-9ec7f16d, 25/12/2026).
///
/// RIG v2 : la tache TMS_SWLG_ENROLEMENT (VB6\Web\Site Local) lit les assignations finies du site (AVOCAT_ASSIGNATION, Traite = 0 et EtapesCompletes = 5), en fait un XML
/// « ALEXRIG/PROCESSUS/ETA_WEB » qui ouvre une demande ETA_WEB, et marque l'assignation traitee ; un agent la valide : l'affaire est creee, WEB_DEMANDE la rattache, et l'avocat
/// recoit une confirmation (ULT_EV_ETA_WEB.cls). RIG_DEV : 420 depuis 2025, toutes des referes RDI1WEB d'un meme demandeur repertorie.
/// ICI : le meme XML est inscrit avec ses PDF dans la base commune, puis range a cote des enrolements des avocats (v2.DEMAT_RPJC_ENR) : l'agent l'accepte ou le refuse dans
/// « Consultation judiciaire », comme ceux-la ; la suite (evenement, placet, facture, assignation classee) est la leur (AvocatsAcceptation.cs).
/// ECARTS NOMMES : l'assignation est classee au dossier numerique (RIG v2 la laissait dans le dossier du site) ; « La société SARL X », que le site compose, devient « La SARL X », comme les
/// agents le corrigent (72 affaires) ; une jonction demandee par le site (aucune depuis 2025) est dite a l'agent, qui la fait par « Jonction ».
/// </summary>
public static class EnrolementsSiteWeb
{
    public const string CodeEdi = "ETA_WEB", Processus = "ETA_WEB";

    /// <summary>eDematEtat « Ne pas envoyer » : un enrolement du site traite n'a pas de reponse a la plateforme des avocats (AvocatsRpva ne renvoie que l'etat 2).</summary>
    public const string EtatSansReponse = "10";

    private const string Chemin = "ALEXRIG/PROCESSUS/ETA_WEB", ChefWeb = "WEB";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    public static string NomFichier(string greffe, int assignation, DateTime le) => $"{greffe}-ETAW-{le:dd_MM_yyyy}-{assignation.ToString(CultureInfo.InvariantCulture)}.xml";

    internal static bool EstDuSite(XmlDocument doc) => doc.SelectSingleNode(Chemin) is not null;

    // ================================================================================================= 1. PRENDRE SUR LE SITE

    /// <summary>Les assignations finies par l'avocat ; aucune si le site a desactive l'enrolement (AVOCAT_PARAMETRAGE « Actif »).</summary>
    public static async Task<IReadOnlyList<int>> APrendreAsync(SqlConnection site, CancellationToken ct)
    {
        if (await ParametreAsync(site, "Actif", "0", ct) != "1") return [];
        await using var cmd = new SqlCommand("SELECT CONVERT(int, IDAssignation) FROM dbo.AVOCAT_ASSIGNATION WHERE Traite = 0 AND EtapesCompletes = 5 ORDER BY IDAssignation", site);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<int>();
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    /// <summary>
    /// Inscrit chaque assignation finie, avec ses PDF, puis la marque traitee sur le site : une panne entre les deux la represente, et elle est reconnue a son numero. Une assignation
    /// qui ne se compose pas reste sur le site et est dite, sans arreter les autres. <paramref name="dossierPieces"/> : le dossier du site, « &lt;greffe&gt;\&lt;numero sur 6 chiffres&gt; ».
    /// </summary>
    public static async Task<(int Pris, IReadOnlyList<string> Erreurs)> PrendreAsync(SqlConnection site, SqlConnection baseGreffe, SqlConnection commune, string greffe, string dossierPieces, DateTime le, CancellationToken ct)
    {
        var (pris, erreurs) = (0, new List<string>());
        if (!Directory.Exists(dossierPieces)) throw new InvalidOperationException($"Le dossier des assignations du site est introuvable : {dossierPieces}.");
        foreach (var id in await APrendreAsync(site, ct))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var reference = id.ToString(CultureInfo.InvariantCulture);
                var xml = MessagesExtelia.Ecrire(await ComposerAsync(site, baseGreffe, id, le, ct));
                var pieces = new List<(string Nom, byte[] Contenu)>();
                var dossier = Path.Combine(dossierPieces, greffe, id.ToString("000000", CultureInfo.InvariantCulture));
                if (Directory.Exists(dossier))
                    foreach (var f in Directory.EnumerateFiles(dossier, "*.pdf", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)) pieces.Add((Path.GetFileName(f), await File.ReadAllBytesAsync(f, ct)));
                if (pieces.Count == 0) erreurs.Add($"Enrôlement {reference} du site : aucune assignation numérisée dans {dossier}.");
                await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
                {
                    if (!await DejaPrisAsync(commune, tx, greffe, reference, ct))
                    {
                        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, CodeEdi, NomFichier(greffe, id, le), "XML", xml, EtatsFichierEntrant.Recu, le, "site web du greffe", null, null, ct);
                        var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, CodeEdi, greffe, "XML", xml, null, reference, le, ct);
                        foreach (var (nom, contenu) in pieces) await FluxEntrants.AjouterPieceAsync(commune, tx, flux, nom, "PDF", null, contenu, le, ct);
                        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, EtatsFichierEntrant.Traite, null, le, null, null, ct);
                        pris++;
                    }
                    await tx.CommitAsync(ct);
                }
                await using var marque = new SqlCommand("UPDATE dbo.AVOCAT_ASSIGNATION SET Traite = 1 WHERE IDAssignation = @id", site);
                marque.Parameters.AddWithValue("@id", id);
                await marque.ExecuteNonQueryAsync(ct);
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { erreurs.Add($"Enrôlement {id.ToString(CultureInfo.InvariantCulture)} du site : {e.Message}"); }
        }
        return (pris, erreurs);
    }

    private static async Task<bool> DejaPrisAsync(SqlConnection commune, SqlTransaction tx, string greffe, string reference, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM edi.FluxEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND CodeGreffe = @g AND Reference = @r", commune, tx);
        cmd.Parameters.AddWithValue("@edi", CodeEdi);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@r", reference);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    private static async Task<string> ParametreAsync(SqlConnection site, string code, string defaut, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) VALEUR FROM dbo.AVOCAT_PARAMETRAGE WHERE PARAM = @c", site);
        cmd.Parameters.AddWithValue("@c", code);
        return Convert.ToString(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) is { Length: > 0 } v ? v.Trim() : defaut;
    }

    private static async Task<List<Dictionary<string, string>>> LireAsync(SqlConnection cn, string sql, object cle, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.AddWithValue("@id", cle);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lignes = new List<Dictionary<string, string>>();
        while (await r.ReadAsync(ct))
            lignes.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? "" : r.GetValue(i) is DateTime d ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                : (Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture) ?? "").Trim(), StringComparer.OrdinalIgnoreCase));
        return lignes;
    }

    /// <summary>m_GenererXML : les memes noeuds, dans le meme ordre ; s'y ajoute le courriel de l'avocat (ADRESSE_MAIL), que le site ecrivait lui-meme dans la base de RIG v2.</summary>
    private static async Task<XmlDocument> ComposerAsync(SqlConnection site, SqlConnection baseGreffe, int id, DateTime le, CancellationToken ct)
    {
        var a = (await LireAsync(site, """
            SELECT a.Num_Role_Princ, a.IDAudience, a.Nature_Affaire, a.Date_Assignation, a.Date_Demande, t.CodeAffaire, t.Code_Acte, t.Type_Demande_Web, t.Audience_Type_Classement, u.Mail
            FROM dbo.AVOCAT_ASSIGNATION AS a LEFT JOIN dbo.AVOCAT_TYPE_ASSIGNATION AS t ON t.IDTypeAssignation = a.IDTypeAssignation LEFT JOIN dbo.UTILISATEUR AS u ON u.ID = a.IDUtilisateur WHERE a.IDAssignation = @id
            """, id, ct)).FirstOrDefault() ?? throw new InvalidDataException("elle n'est plus sur le site");
        var audience = int.TryParse(a["IDAudience"], NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? (await LireAsync(baseGreffe, "SELECT DateAudience FROM pcol.Audience WHERE Id = @id", n, ct)).FirstOrDefault()?["DateAudience"] ?? "" : "";
        var principale = a["Num_Role_Princ"].Length == 0 ? "" : (await LireAsync(baseGreffe, "SELECT TOP (1) INSTN_ID_INSTN FROM v2.INSTANCE WHERE INSTN_NUM_ROLE = @id", a["Num_Role_Princ"], ct)).FirstOrDefault()?["INSTN_ID_INSTN"] ?? "";
        var doc = new XmlDocument();
        doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", null));
        XmlElement Sous(XmlNode parent, string nom) { var e = doc.CreateElement(nom); parent.AppendChild(e); return e; }
        var eta = Sous(Sous(Sous(doc, "ALEXRIG"), "PROCESSUS"), "ETA_WEB");
        void Noeud(XmlNode parent, string nom, string valeur) { var e = Sous(parent, nom); if (valeur.Length > 0) e.InnerText = valeur; }
        Noeud(eta, "CODE_AFFAIRE", a["CodeAffaire"]);
        Noeud(eta, "NATURE_AFFAIRE", a["Nature_Affaire"]);
        if (audience.Length > 0) Noeud(eta, "DATE_PREMIERE_AUDIENCE", audience);
        Noeud(eta, "CODE_ACTE", a["Code_Acte"]);
        Noeud(eta, "DATE_ACTE", a["Date_Assignation"]);
        Noeud(eta, "IDWEB", id.ToString(CultureInfo.InvariantCulture));
        Noeud(eta, "TYPE_DEMANDE_WEB", a["Type_Demande_Web"]);
        Noeud(eta, "ETAT_DEMANDE_WEB", await ParametreAsync(site, "ETAT_DEMANDE", "A", ct));
        Noeud(eta, "DATE_DEMANDE_WEB", a["Date_Demande"]);
        Noeud(eta, "CODE_CHEF_DEMANDE", await ParametreAsync(site, "CODE_CHEF_DEMANDE", ChefWeb, ct));
        Noeud(eta, "ID_AUDIENCE", a["IDAudience"]);
        Noeud(eta, "AUDIENCE_TYPE_CLASSEMENT", a["Audience_Type_Classement"]);
        Noeud(eta, "ADRESSE_MAIL", a["Mail"]);
        var premiers = new Dictionary<string, string> { ["DEMANDEUR"] = "", ["DEFENDEUR"] = "" };
        foreach (var p in await LireAsync(site, "SELECT * FROM dbo.AVOCAT_ACTEURS WHERE IDAssignation = @id ORDER BY Type_Acteur DESC, IDActeur", id, ct))
        {
            var type = p["Type_Acteur"].ToUpperInvariant();
            if (!premiers.ContainsKey(type)) throw new InvalidDataException($"l'acteur « {p["Type_Acteur"]} » n'est ni demandeur ni défendeur");
            var societe = p["Denomination"].Length > 0;
            var nom = societe ? "La société " + p["Denomination"] : $"{p["Prenom"]} {p["Nom"]}".Trim();
            if (premiers[type].Length == 0) premiers[type] = societe ? nom : $"{p["Civilite"]} {nom}";
            var partie = Sous(eta, type);
            var mandataires = await LireAsync(site, "SELECT IDRigMandataire, Type_Mandataire FROM dbo.AVOCAT_MANDATAIRES WHERE IDActeur = @id ORDER BY Type_Mandataire DESC", decimal.Parse(p["IDActeur"], CultureInfo.InvariantCulture), ct);
            var (postulant, plaidant) = mandataires.Count >= 2 ? (mandataires[0]["IDRigMandataire"], mandataires[1]["IDRigMandataire"])
                : mandataires.Count == 0 ? ("", "") : mandataires[0]["Type_Mandataire"] == "Postulant" ? (mandataires[0]["IDRigMandataire"], "") : ("", mandataires[0]["IDRigMandataire"]);
            foreach (var (champ, valeur) in new[]
            {
                ("CIVILITE", p["Civilite"]), ("DENOMINATION", nom), ("IDADRESSEBASE", p["IDAdresseRig"]), ("SIREN", p["SIREN"]), ("CPLT_ADRESSE", p["Suite_Adresse"]), ("BP", p["BoitePostale"]), ("CEDEX", p["Cedex"]),
                ("MODE_PRESENTATION", p["Mode_Presentation"]), ("IDMANDATAIRE_POSTULANT", postulant), ("IDMANDATAIRE_PLAIDANT", plaidant), ("ABREGE", p["AbregeRIG"]),
            }) Noeud(partie, $"{type}_{champ}", valeur);
        }
        var affaire = $"{premiers["DEMANDEUR"]} # {premiers["DEFENDEUR"]}";
        Noeud(eta, "NOM_DEMANDE", affaire[..Math.Min(affaire.Length, 250)]);
        if (principale.Length > 0)
        {
            Noeud(eta, "INSTANCE_PRINCIPALE", principale);
            Noeud(eta, "TYPE_JONCTION", await ParametreAsync(site, "TYPE_JONCTION", "R", ct));
            if (await ParametreAsync(site, "DATE_JONCTION", "1", ct) == "1") Noeud(eta, "DATE_JONCTION", le.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        }
        return doc;
    }

    // ================================================================================================= 2. OUVRIR LA DEMANDE

    /// <summary>Ouvre, pour chaque enrolement pris, sa demande et sa ligne de « Consultation judiciaire ». Un flux refuse garde son erreur ; les autres passent.</summary>
    public static async Task<(int Integres, IReadOnlyList<string> Erreurs)> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DistributeurNumeros numeros, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (integres, erreurs) = (0, new List<string>());
        foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, CodeEdi, greffe, ct))
        {
            ct.ThrowIfCancellationRequested();
            var (le, ligne, erreur) = (maintenant(), (int?)null, (string?)null);
            await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
            {
                try
                {
                    ligne = await OuvrirAsync(MessagesExtelia.Geste(baseGreffe, tx, le, numeros), greffe, flux, le, ct);
                    await tx.CommitAsync(ct);
                }
                catch (Exception e) when (e is SqlException or InvalidOperationException or XmlException or FormatException)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    (ligne, erreur) = (null, e.Message);
                }
            }
            await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, ligne, flux.Reference, erreur, le, ct);
            if (erreur is null) integres++; else erreurs.Add($"Enrôlement {flux.Reference} du site : {erreur}");
        }
        return (integres, erreurs);
    }

    private static async Task<int> OuvrirAsync(GesteEnCours geste, string greffe, FluxEntrantAIntegrer flux, DateTime le, CancellationToken ct)
    {
        var eta = MessagesExtelia.Lire(flux.Flux ?? []).SelectSingleNode(Chemin) ?? throw new InvalidOperationException("ce n'est pas un enrôlement du site (ALEXRIG/PROCESSUS/ETA_WEB)");
        string V(string champ) => MessagesExtelia.Valeur(eta, champ).Trim();
        var web = int.Parse(V("IDWEB"), CultureInfo.InvariantCulture);
        // Deja ouvert (panne entre les deux bases) : le meme numero du site ne cree pas deux demandes.
        await using (var r = await geste.LireAsync("SELECT TOP (1) RPJCE_ID_RPJCE FROM v2.DEMAT_RPJC_ENR WITH (UPDLOCK, HOLDLOCK) WHERE RPJCE_NOM_FICHIER_ORIGINE LIKE @n", ct,
                         new SqlParameter("@n", $"{greffe}-ETAW-%-{web.ToString(CultureInfo.InvariantCulture)}.xml")))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        var demandee = V("DATE_DEMANDE_WEB") is { Length: > 0 } d ? DateTime.Parse(d, Francais) : le.Date;
        var cree = await MessagesExtelia.DemandeAsync(geste, Processus, $"Affaire créée le {le:dd-MM-yyyy}", V("NOM_DEMANDE"), "AUT", ct);
        var id = await geste.InsererAsync("v2.DEMAT_RPJC_ENR", "RPJCE_ID_RPJCE", new Dictionary<string, object?>
        {
            ["RPJCE_DATE_CREATION"] = le, ["RPJCE_ETAT"] = AvocatsRpva.EtatIntegre, ["RPJCE_REFERENCE_DEMANDE"] = web.ToString(CultureInfo.InvariantCulture), ["RPJCE_DATE_DEMANDE"] = demandee,
            ["RPJCE_ID_DMND"] = cree.Id, ["RPJCE_NOM_FICHIER_ORIGINE"] = NomFichier(greffe, web, le), ["RPJCE_FLUX"] = flux.Flux,
        }, ct);
        await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
        {
            ["DSSDM_ID_DMND"] = cree.Id, ["DSSDM_CODE_SEQUENCEUR"] = AvocatsRpva.SequenceurEnrolement, ["DSSDM_VALEUR_SEQUENCEUR"] = id.ToString(CultureInfo.InvariantCulture),
        }, ct);
        // Le site suit sa demande dans WEB_DEMANDE : la ligne qu'il a peut-etre deja ecrite, sinon la notre.
        await using (var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.WEB_DEMANDE WHERE WDMND_ID_WEB = @w", ct, new SqlParameter("@w", web))) if (await r.ReadAsync(ct)) return id;
        await geste.InsererAsync("v2.WEB_DEMANDE", "WDMND_ID_WDMND", new Dictionary<string, object?>
        {
            ["WDMND_ID_WEB"] = web, ["WDMND_TYPE_DEMANDE_WEB"] = V("TYPE_DEMANDE_WEB"), ["WDMND_ETAT"] = V("ETAT_DEMANDE_WEB"), ["WDMND_DATE"] = demandee,
            ["WDMND_ADRESSE_MAIL"] = V("ADRESSE_MAIL") is { Length: > 0 and <= 100 } mail ? mail : null,
        }, ct);
        return id;
    }

    // ================================================================================================= 3. ACCEPTER, REFUSER

    /// <summary>L'affaire, comme le processus ETA_WEB : le code, la nature et l'acte du site, ses parties, son audience, le chef de demande « WEB » ; puis la suite commune aux enrolements.</summary>
    internal static async Task<IssueGeste> AccepterAsync(GesteEnCours geste, AcceptationEnrolement.Recu recu, XmlDocument doc,
        Func<int, CancellationToken, Task<IReadOnlyList<AvocatsAcceptation.Assignation>>> lirePieces, ILogger journal, CancellationToken ct)
    {
        var eta = doc.SelectSingleNode(Chemin)!;
        string V(string champ) => MessagesExtelia.Valeur(eta, champ).Trim();
        string Choisi(string champ, string transmis) => (geste.Valeur(TraitementEnrolement.Section, champ) ?? "").Trim() is { Length: > 0 } saisi ? saisi : transmis;
        var (codeAffaire, nature, codeActe) = (Choisi(TraitementEnrolement.CodeAffaire, V("CODE_AFFAIRE")), Choisi(TraitementEnrolement.Nature, V("NATURE_AFFAIRE")), V("CODE_ACTE"));
        var code = await CreationV2.CodeAffaireAsync(geste, codeAffaire, codeActe, ct) ?? throw new AvocatsAcceptation.Impossible($"Le code affaire {codeAffaire} n'existe pas au greffe.");
        await using (var r = await geste.LireAsync("SELECT 1 FROM v2.NATURE_AFFAIRE WHERE R_NATUREAFFA_VALEUR = @n", ct, new SqlParameter("@n", nature)))
            if (!await r.ReadAsync(ct)) throw new AvocatsAcceptation.Impossible($"« {nature} » n'est pas une nature d'affaire du greffe.");
        var texteActe = Choisi(TraitementEnrolement.DateActe, V("DATE_ACTE"));
        var acte = texteActe.Length == 0 ? (DateTime?)null : DateTime.TryParse(texteActe, Francais, DateTimeStyles.None, out var lue) ? lue.Date : throw new AvocatsAcceptation.Impossible($"« {texteActe} » n'est pas une date.");
        var (demandeurs, defendeurs) = (await PartiesAsync(geste, eta, "DEMANDEUR", "D", null, ct), await PartiesAsync(geste, eta, "DEFENDEUR", "F", acte, ct));
        var audience = await AudienceAsync(geste, V("ID_AUDIENCE"), ct);
        var saisie = new CreationV2.InstanceSaisie(codeAffaire, nature, "", codeActe, acte, recu.DemandeLe.Date, geste.Maintenant.Date, null);
        if (CreationV2.VerifierDates(saisie) is { } dates) throw new AvocatsAcceptation.Impossible(dates);
        geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.Nature, nature);
        geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.DateActe, acte?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "");
        var avocats = new[] { "PRT_ID_MNDTR_POS", "PRT_ID_MNDTR_PLAI" }.Select(c => demandeurs[0].Reste.GetValueOrDefault(c)).OfType<int>().ToList();
        var prevu = await AvocatsAcceptation.PrevoirAsync(geste, code, nature, codeActe, [.. demandeurs.Concat(defendeurs).Select(p => (p.Qualifiant, p.Designation))], avocats,
            demandeurs[0].Reste.GetValueOrDefault("PRT_ABREGE") as string, "", recu.DemandeLe.Date, ct);
        var pieces = geste.Demande.Verifier ? [] : await lirePieces(recu.Id, ct);

        // La premiere ecriture : les controles sont passes, « Vérifier » s'arrete la.
        static CreationV2.PartieSaisie Saisie(AcceptationEnrolement.Partie p) => new(p.Civilite, p.Designation, p.Siren);
        var (instance, refus) = await CreationV2.CreerInstanceAsync(geste, code, saisie, recu.IdAffaire, Saisie(demandeurs[0]), "D", Saisie(defendeurs[0]), "F", ct);
        if (instance is null) throw new AvocatsAcceptation.Impossible(refus ?? "Le numéro de rôle n'a pas pu être attribué.");
        foreach (var cote in new[] { defendeurs, demandeurs }) await AcceptationEnrolement.EcrirePartiesAsync(geste, instance.Id, cote, ct);
        await CreationV2.InsererAsync(geste, "pcol.AppelAffaire", "Id", new Dictionary<string, object?>
        {
            ["IdInstance"] = instance.Id, ["NumeroOrdre"] = (short)1, ["IdAudience"] = audience.Id, ["TypeClassement"] = V("AUDIENCE_TYPE_CLASSEMENT") is { Length: > 0 } classement ? classement : null,
            ["EtatPreparation"] = "0", ["EtatRetour"] = "0",
        }, ct);
        await CreationV2.InsererAsync(geste, "v2.CHEF_DEMANDE", "CHFDM_ID_CHFDM", new Dictionary<string, object?>
        {
            ["CHFDM_ID_INSTN"] = instance.Id, ["CHFDM_NUM_ORDRE"] = (short)1, ["CHFDM_CODE_CHEF"] = V("CODE_CHEF_DEMANDE") is { Length: > 0 } chef ? chef : ChefWeb,
        }, ct);
        await geste.EcrireAsync("UPDATE v2.WEB_DEMANDE SET WDMND_ID_INSTN = @i, WDMND_ETAT = 'V' WHERE WDMND_ID_WEB = @w", ct,
            new SqlParameter("@i", instance.Id), new SqlParameter("@w", int.Parse(recu.Reference, CultureInfo.InvariantCulture)));
        await AcceptationEnrolement.CloreAsync(geste, recu.Id, recu.IdDemande, instance, EtatSansReponse, ct);
        var (suite, traces) = await AvocatsAcceptation.EcrireAsync(geste, prevu, instance, new CreationV2.DemandeCreee(recu.IdDemande, recu.NumeroDemande, recu.IdAffaire), recu.DemandeLe.Date, recu.DemandeLe, pieces, journal, ct);
        var jonction = V("INSTANCE_PRINCIPALE").Length == 0 ? "" : " L'avocat demande la jonction à une autre affaire : faites-la par « Jonction ».";
        return IssueGeste.Ecrit($"Enrôlement accepté : affaire {instance.NumRole}, « {instance.NomCourant} », audience du {audience.Date.ToString("dd/MM/yyyy", Francais)}. {suite}{jonction}",
            [recu.Id.ToString(CultureInfo.InvariantCulture)],
            [new TraceGeste("affaire", $"l'affaire {instance.NumRole} depuis l'enrôlement du site {recu.Reference}", instance.Id.ToString(CultureInfo.InvariantCulture), "a cree",
                new { Etat = recu.EtatFlux, Traitement = "" }, new { Etat = EtatSansReponse, Traitement = "A", instance.NumRole, instance.NumRepGeneral, Code = codeAffaire, Demandeurs = demandeurs.Count, Defendeurs = defendeurs.Count }), .. traces]);
    }

    /// <summary>Le refus, que l'avocat lit sur le site (WEB_DEMANDE : etat R et motif). Rend faux si l'enrolement <paramref name="id"/> vient de la plateforme des avocats.</summary>
    internal static async Task<bool> RefuserAsync(GesteEnCours geste, int id, string motif, CancellationToken ct)
    {
        int web;
        await using (var r = await geste.LireAsync("SELECT RPJCE_REFERENCE_DEMANDE FROM v2.DEMAT_RPJC_ENR WHERE RPJCE_ID_RPJCE = @id AND RPJCE_NOM_FICHIER_ORIGINE LIKE '%-ETAW-%'", ct, new SqlParameter("@id", id)))
            if (!await r.ReadAsync(ct) || !int.TryParse(FormeLigne.Texte(r, "RPJCE_REFERENCE_DEMANDE"), NumberStyles.None, CultureInfo.InvariantCulture, out web)) return false;
        await geste.EcrireAsync("UPDATE v2.WEB_DEMANDE SET WDMND_ETAT = 'R', WDMND_MOTIF_REJET = @m WHERE WDMND_ID_WEB = @w", ct, new SqlParameter("@m", motif), new SqlParameter("@w", web));
        return true;
    }

    private static async Task<(int Id, DateTime Date)> AudienceAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        if (int.TryParse(numero, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            await using var r = await geste.LireAsync("SELECT CONVERT(datetime, DateAudience) FROM pcol.Audience WHERE Id = @n AND DateAudience IS NOT NULL", ct, new SqlParameter("@n", id));
            if (await r.ReadAsync(ct)) return (id, r.GetDateTime(0));
        }
        throw new AvocatsAcceptation.Impossible($"L'audience choisie sur le site (n° {numero}) n'existe pas au greffe.");
    }

    /// <summary>Les parties d'un cote : repertoriee (son abrege), societe connue du greffe (son SIREN), sinon telle que l'avocat l'a tapee.</summary>
    private static async Task<List<AcceptationEnrolement.Partie>> PartiesAsync(GesteEnCours geste, XmlNode eta, string cote, string qualifiant, DateTime? acte, CancellationToken ct)
    {
        var parties = new List<AcceptationEnrolement.Partie>();
        foreach (XmlNode n in eta.SelectNodes(cote)!)
        {
            string V(string champ) => MessagesExtelia.Valeur(n, $"{cote}_{champ}").Trim();
            int? Id(string champ) => int.TryParse(V(champ), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
            var (postulant, plaidant) = (Id("IDMANDATAIRE_POSTULANT"), Id("IDMANDATAIRE_PLAIDANT"));
            foreach (var m in new[] { postulant, plaidant }.OfType<int>())
            {
                await using var r = await geste.LireAsync("SELECT 1 FROM v2.MANDATAIRE WHERE MNDTR_ID_MNDTR = @m", ct, new SqlParameter("@m", m));
                if (!await r.ReadAsync(ct)) throw new AvocatsAcceptation.Impossible($"Le mandataire n° {m} choisi sur le site n'existe pas au greffe.");
            }
            var reste = new Dictionary<string, object?> { ["PRT_ID_ADRBS"] = Id("IDADRESSEBASE"), ["PRT_DATE_ACTE"] = acte };
            var (civilite, designation, siren) = (V("CIVILITE"), V("DENOMINATION"), V("SIREN").Replace(" ", "", StringComparison.Ordinal));
            var morale = designation.StartsWith("La société ", StringComparison.Ordinal);
            if (morale) civilite = "PM";
            if (V("ABREGE") is { Length: > 0 } abrege)
            {
                var connu = await EtapesInstanceV2.RepertorieAsync(geste, abrege, ct) ?? throw new AvocatsAcceptation.Impossible($"La partie répertoriée « {abrege} » n'existe pas au greffe, ou n'est plus active.");
                (civilite, designation, siren) = (connu.Civilite, connu.Designation, connu.Siren);
                (reste["PRT_ID_PRTRP"], reste["PRT_ABREGE"], reste["PRT_ID_ADRBS"]) = (connu.Id, connu.Abrege, connu.IdAdresse ?? reste["PRT_ID_ADRBS"]);
                postulant ??= connu.Postulant;
            }
            else if (siren.Length > 0 && await SocieteAsync(geste, siren, ct) is { } societe)
            {
                (reste["PRT_ID_RPRTR"], reste["PRT_FORME_JURIDIQUE_UTI"], reste["PRT_ID_ADRBS"]) = (societe.IdEntreprise, societe.Forme, reste["PRT_ID_ADRBS"] ?? societe.IdAdresse);
                if (societe.Denomination is not null) (civilite, designation) = ("PM", await CreationV2.NomAvecFormeJuridiqueAsync(geste, societe.Denomination, societe.Forme, true, ct));
            }
            else if (morale) designation = await NomSaisiAsync(geste, designation["La société ".Length..].Trim(), ct);
            if (designation.Length == 0) throw new AvocatsAcceptation.Impossible($"Un {cote.ToLowerInvariant()} de l'enrôlement n'a pas de nom.");
            (reste["PRT_ID_MNDTR_POS"], reste["PRT_ID_MNDTR_PLAI"]) = (postulant, plaidant);
            reste["PRT_MODE_PRESENTATION"] = V("MODE_PRESENTATION") is { Length: > 0 } mode ? mode : postulant is null && plaidant is null ? "A" : "RA";
            parties.Add(new AcceptationEnrolement.Partie(qualifiant, civilite, designation, siren, reste));
        }
        return parties.Count > 0 ? parties : throw new AvocatsAcceptation.Impossible($"L'enrôlement du site n'a aucun {cote.ToLowerInvariant()}.");
    }

    private sealed record Societe(int? IdEntreprise, int? IdAdresse, string? Denomination, string? Forme);

    /// <summary>La societe de ce SIREN : l'identite de son dossier (LienDefendeurAsync), sinon celle que le greffe connait sans dossier au registre (ModGene.bas:302 lit ENTREPRISE par son seul SIREN ;
    /// 3 des 420 enrolements depuis 2025). Une personne physique garde le nom que l'avocat a tape.</summary>
    private static async Task<Societe?> SocieteAsync(GesteEnCours geste, string siren, CancellationToken ct)
    {
        var lien = await EcrivainInjonctionsDePayer.LienDefendeurAsync(geste, siren, ct);
        await using var r = await geste.LireAsync("SELECT TOP (1) Id, IdAdresse, Denomination, FormeJuridique FROM rcs.Identite WHERE Id = @i OR (@i IS NULL AND SirenDeclare = @s) ORDER BY EstCourante DESC, Id DESC", ct,
            new SqlParameter("@i", SqlDbType.Int) { Value = (object?)lien.IdEntreprise ?? DBNull.Value }, new SqlParameter("@s", siren));
        if (!await r.ReadAsync(ct)) return null;
        static string? T(object v) => v is string t && t.Trim().Length > 0 ? t.Trim() : null;
        return new Societe(r.GetInt32(0), lien.IdEntreprise is null ? r[1] as int? : lien.IdAdresse, T(r[2]), T(r[3]));
    }

    /// <summary>« SARL X » tape sans SIREN : « La SARL X », « L'EURL X » (EURL n'est pas une forme de la liste du greffe : 24 affaires de 2025) ; sans forme connue du greffe, « La société X », comme le site l'ecrit.</summary>
    private static async Task<string> NomSaisiAsync(GesteEnCours geste, string nom, CancellationToken ct)
    {
        var forme = nom.Split(' ')[0].ToUpperInvariant();
        if (nom.StartsWith("La ", StringComparison.OrdinalIgnoreCase) || nom.StartsWith("L'", StringComparison.OrdinalIgnoreCase)) return nom;
        await using var r = await geste.LireAsync("SELECT TOP (1) 1 FROM ref.FormeJuridique WHERE LibelleAbrege = @f OR Code = @f OR @f = 'EURL'", ct, new SqlParameter("@f", forme));
        return !await r.ReadAsync(ct) ? "La société " + nom : forme[0] is 'E' ? "L'" + nom : "La " + nom;
    }

    // ================================================================================================= CE QUE L'AGENT LIT AVANT DE VALIDER

    /// <summary>Ce qui manquera a l'acceptation, une anomalie par ligne ; vide s'il n'y en a pas.</summary>
    internal static async Task<string> AnomaliesAsync(SqlConnection baseGreffe, XmlDocument doc, CancellationToken ct)
    {
        var (eta, anomalies) = (doc.SelectSingleNode(Chemin)!, new List<string>());
        string V(string champ) => MessagesExtelia.Valeur(eta, champ).Trim();
        async Task Verifier(string sql, string valeur, string sinon)
        {
            await using var r = await LectureV2.LireAsync(baseGreffe, sql, ct, new SqlParameter("@v", valeur));
            if (!await r.ReadAsync(ct)) anomalies.Add(sinon);
        }
        await Verifier("SELECT 1 FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @v", V("CODE_AFFAIRE"), $"Code affaire inconnu du greffe : {V("CODE_AFFAIRE")}");
        await Verifier("SELECT 1 FROM v2.NATURE_AFFAIRE WHERE R_NATUREAFFA_VALEUR = @v", V("NATURE_AFFAIRE"), $"Nature d'affaire inconnue du greffe : {V("NATURE_AFFAIRE")}");
        await Verifier("SELECT 1 FROM pcol.Audience WHERE CONVERT(varchar(12), Id) = @v AND DateAudience IS NOT NULL", V("ID_AUDIENCE"), $"Audience non trouvée : n° {V("ID_AUDIENCE")}");
        foreach (var cote in new[] { "DEMANDEUR", "DEFENDEUR" })
        {
            var parties = eta.SelectNodes(cote)!;
            if (parties.Count == 0) anomalies.Add($"Aucun {cote.ToLowerInvariant()}");
            foreach (XmlNode n in parties)
            {
                if (MessagesExtelia.Valeur(n, cote + "_ABREGE").Trim() is { Length: > 0 } abrege)
                    await Verifier("SELECT 1 FROM v2.REPERTORIE WHERE PRTRP_ABREGE = @v AND PRTRP_ACTIF = 1", abrege, $"Partie répertoriée inconnue ou inactive : {abrege}");
                if (MessagesExtelia.Valeur(n, cote + "_SIREN").Trim() is { Length: > 0 } siren)
                    await Verifier("SELECT 1 FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE ISNULL(d.Siren, e.SirenDeclare) = @v UNION ALL SELECT 1 FROM rcs.Identite WHERE SirenDeclare = @v", siren, $"Aucune entreprise connue du greffe pour le SIREN {siren} : la partie garde le nom tapé par l'avocat");
            }
        }
        if (V("INSTANCE_PRINCIPALE").Length > 0) anomalies.Add("Jonction demandée à une autre affaire : à faire après l'acceptation");
        return string.Join("\r\n", anomalies);
    }

    // ================================================================================================= 4. LA CONFIRMATION A L'AVOCAT

    /// <summary>« Echanges:SiteWeb:CourrielExpediteur » : vide (defaut), aucune confirmation ne part.</summary>
    public const string CleExpediteur = "Echanges:SiteWeb:CourrielExpediteur";

    /// <summary>ULT_EV_ETA_WEB.cls : le courriel d'un enrolement accepte, au mot pres ; null si l'enrolement n'est pas du site, n'est pas accepte, ou n'a pas d'adresse.</summary>
    internal static async Task<CourrielCompose?> ConfirmationAsync(SqlConnection baseGreffe, int id, string expediteur, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT w.WDMND_ADRESSE_MAIL AS Mail, w.WDMND_DATE AS Le, i.INSTN_NUM_ROLE AS Role, i.INSTN_NOM_COURANT AS Nom, (SELECT TOP (1) SiteLocal FROM ref.InformationGreffe) AS Site, (SELECT TOP (1) PRMED_DE_NOM_MIN FROM v2.PARAM_EDITIONS) AS DeNom
            FROM v2.DEMAT_RPJC_ENR AS e JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = e.RPJCE_ID_INSTN JOIN v2.WEB_DEMANDE AS w ON CONVERT(varchar(12), w.WDMND_ID_WEB) = e.RPJCE_REFERENCE_DEMANDE AND w.WDMND_ID_INSTN = i.INSTN_ID_INSTN
            WHERE e.RPJCE_ID_RPJCE = @id AND e.RPJCE_ETAT_TRAITEMENT_RIG = 'A' AND e.RPJCE_NOM_FICHIER_ORIGINE LIKE '%-ETAW-%'
            """, ct, new SqlParameter("@id", SqlDbType.Int) { Value = id });
        if (!await r.ReadAsync(ct)) return null;
        var mail = FormeLigne.Texte(r, "Mail").Trim();
        if (mail.Length == 0) return null;
        var (greffe, site, role, nom) = (FormeLigne.Texte(r, "DeNom").Trim(), FormeLigne.Texte(r, "Site").Trim(), FormeLigne.Texte(r, "Role").Trim(), FormeLigne.Texte(r, "Nom").Trim());
        string Corps(Func<string, string> e, string rc, string lien) => $"Bonjour,{rc}{rc}Votre demande d'enrôlement relative à l'affaire ci-dessous a été enrôlée par le Greffe de Commerce {e(greffe)}.{rc}"
            + $"Vous pouvez la consulter au sein de votre espace sur le site Internet du Greffe, dans l'espace avocat, rubrique menu Historique de vos assignations. ({lien}){rc}{rc}"
            + $"Résumé de l'enrôlement : {rc} Numéro de rôle : {e(role)}{rc}Nom de l'affaire : {e(nom)}";
        var adresse = WebUtility.HtmlEncode(site);
        return new CourrielCompose("SITE_WEB_ENROLEMENT", expediteur, mail, $"Greffe de Commerce {greffe} : Confirmation de votre demande d'enrôlement du {FormeLigne.DateDe(r, "Le")?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}",
            Corps(t => t, "\r\n", site), Corps(t => WebUtility.HtmlEncode(t) ?? "", "<br />", $"<a href=\"{adresse}\" target=\"_blank\">{adresse}</a>"), Origine: "Consultation judiciaire", Agent: MessagesExtelia.AgentEdi);
    }

    /// <summary>Apres le geste enregistre : la confirmation, si le greffe l'a allumee. Un courriel qui ne part pas est dit a l'agent ; l'affaire reste creee.</summary>
    internal static async Task<ResultatGeste> ConfirmerAsync(GesteEnregistre fait, CancellationToken ct)
    {
        var expediteur = fait.Services.GetRequiredService<IConfiguration>()[CleExpediteur]?.Trim() ?? "";
        if (expediteur.Length == 0 || fait.Resultat.Ids is not [var texte] || !int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return fait.Resultat;
        try
        {
            if (await ConfirmationAsync(fait.Base, id, expediteur, ct) is not { } courriel) return fait.Resultat;
            var envoi = await fait.Services.GetRequiredService<ServiceCourriels>().EnvoyerComposeAsync(fait.Greffe, courriel with { Agent = fait.Agent.CompteWindows }, ct);
            return fait.Resultat with { Message = $"{fait.Resultat.Message} {(envoi.Erreur is { } erreur ? $"La confirmation à l'avocat n'est pas partie : {erreur}." : "L'avocat est prévenu par courriel.")}" };
        }
        catch (Exception e) when (e is SqlException or IOException or InvalidOperationException) { return fait.Resultat with { Message = $"{fait.Resultat.Message} La confirmation à l'avocat n'est pas partie : {e.Message}" }; }
    }
}
