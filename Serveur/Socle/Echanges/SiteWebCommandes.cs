using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES COMMANDES PASSEES SUR LE SITE WEB DU GREFFE (EDI CMD_WEB_LOCAL ; lot 16 du plan-9ec7f16d, 23/12/2026).
//
// RIG v2 (Edi\DLL\EdiMetier\EdiCmdWeb\EdiCmdLocal, Edi\DLL\WWWBase) lit la base du site (WWW_GTC : COMMANDE, COMMANDEARTICLE, ARTICLE, INFOENTREPRISETMP...) : chaque
// commande a envoyer par courrier devient une demande COWE_DEMANDE_COMMANDE, la meme qu'Infogreffe, avec l'emetteur « 00000000 » ; puis elle est recue comme une
// commande Infogreffe, sans accuse ni reponse. Ici de meme : InfogreffeCommandes.cs la recoit et la sert, l'ecran Commandes web et son automate la voient.
// L'article servi est marque dans la base du site (99 servi, 5 piece non numerisee, 2 erreur, 8 annule).
//
// 380 fichiers, 408 commandes du 29/01 au 17/02/2026 (EDI_GREFFE_2025) : 403 Kbis, 41 etats d'endettement. Banc : tests\EchangesCheck\Infogreffe.cs.
// CE QUI N'EST PAS REPRIS : les dates d'impression et d'affranchissement que RIG v2 renvoie au site (UpdateDateAffranchissement) : elles naissent du depart reel du pli.
// ============================================================

/// <summary>Le fichier COWE_DEMANDE_COMMANDE entier (cowe_demande_commande.cs) ; la lecture, elle, prend les commandes une a une (InfogreffeCommandes.cs).</summary>
[XmlRoot("COWE_DEMANDE_COMMANDE")]
public sealed class FichierCommandesInfogreffe
{
    [XmlElement(DataType = "token")] public string? version;
    [XmlElement(DataType = "token")] public string? emetteur;
    [XmlElement(DataType = "token")] public string? destinataire;
    public DateTime dateHeureGenerationXml;
    [XmlElement(DataType = "token")] public string? commentaire;
    [XmlElement("documentParGreffe")] public CommandesParGreffe[]? documentParGreffe;

    private static readonly XmlSerializer Serialiseur = new(typeof(FichierCommandesInfogreffe));

    public byte[] Octets() => MessagesInfogreffe.Octets(Serialiseur, this, sansEspacesDeNoms: false);
}

public sealed class CommandesParGreffe
{
    [XmlElement(DataType = "token")] public string? codeGreffeEdiDestinataire;
    [XmlElement("documentParIdentifiantCommande")] public CommandeInfogreffe[]? documentParIdentifiantCommande;
}

public sealed record BilanSiteWeb(int Commandes, int Recues, string? Fichier, IReadOnlyList<string> Erreurs);

public static class CommandesSiteWeb
{
    public const string CodeEdi = "CMD_WEB_LOCAL";

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    /// <summary>COMMANDEARTICLE.IdTYPEETATCOMMANDE (CommandeArticleWWW.ETATS_COMMANDE_ARTICLE).</summary>
    private const int ATraiter = 0, Erreur = 2, NonNumerisee = 5, Servie = 99;

    private sealed record Article(int Id, string Code, int Etat, int Quantite, int? Document, bool DejaEnGed, int Debiteur, int Adresse, string Siren, string Gestion, string Denomination)
    {
        public bool EstPiece => Code is "ACTESS" or "BILANS";
        public int Suite { get; set; } = -1;
    }

    /// <summary>EDISOR_SQL_DATARIG_EXTRAIRE de CMD_WEB_LOCAL : les commandes payees dont un article part par courrier (type d'envoi 1) et attend d'etre servi. RIG v2 relit
    /// aussi celles dont il ne reste que des pieces non numerisees (etat 5), et n'en fait rien.</summary>
    private const string AServir = """
        SELECT DISTINCT TOP (1000) CONVERT(int, c.ID) AS Id FROM dbo.COMMANDE AS c JOIN dbo.COMMANDEARTICLE AS a ON a.IDCommande = c.ID JOIN dbo.COMMANDEARTICLETYPEENVOI AS e ON e.IDCommandeArticle = a.ID
        JOIN dbo.ARTICLE AS t ON t.ID = a.IDArticle JOIN dbo.INFOENTREPRISETMP AS i ON i.ID = a.IDInfoEntrepriseTMP AND i.IDCommande = c.ID
        WHERE c.Valide = 1 AND a.Valide = 1 AND e.IDTypeEnvoi = 1 AND a.IdTYPEETATCOMMANDE = 0 AND c.DateCommande >= '20210101' ORDER BY Id
        """;

    public static async Task<IReadOnlyList<int>> AServirAsync(SqlConnection site, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(AServir, site);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var ids = new List<int>();
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return ids;
    }

    /// <summary>
    /// ExtraireRig puis ConstruireFichier : les commandes du site forment un fichier, inscrit comme envoye (CMD_WEB_LOCAL) et recu aussitot comme une commande (CMD_WEB).
    /// Les articles ne sont marques sur le site qu'APRES : une panne entre les deux represente la commande, que l'integration reconnait a sa reference et a son
    /// numero de suivi sans la servir deux fois. Une commande qui ne se compose pas est marquee en erreur sur le site et dite, sans arreter les autres.
    /// </summary>
    public static async Task<BilanSiteWeb> PrendreAsync(SqlConnection site, SqlConnection baseGreffe, SqlConnection commune, string greffe, GreffeInfogreffe codes, Func<DateTime> horloge, CancellationToken ct)
    {
        var (ids, erreurs) = (await AServirAsync(site, ct), new List<string>());
        var (commandes, marques) = (new List<(int Id, CommandeInfogreffe Commande)>(), new List<(int Article, int Etat)>());
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            var suites = new List<(int, int)>();
            try
            {
                var commande = await ComposerAsync(site, baseGreffe, greffe, id, suites, erreurs, ct);
                if (commande is not null) commandes.Add((id, commande));
            }
            catch (InvalidDataException e)
            {
                erreurs.Add($"Commande {id.ToString(C)} du site : {e.Message}");
                suites = [.. suites.Select(s => (s.Item1, Erreur))];
            }
            marques.AddRange(suites);
        }
        string? nom = null;
        if (commandes.Count > 0)
        {
            var le = horloge();
            var octets = Fichier(greffe, codes, le, [.. commandes.Select(x => x.Commande)]).Octets();
            int envoye;
            await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
            {
                var flux = new List<int>();
                foreach (var (id, commande) in commandes)
                    flux.Add(await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, id, EtatsFluxSortant.Extrait, Fichier(greffe, codes, le, [commande]).Octets(), "XML",
                        new ParametresV2().Fixer("GreffeWWW", "WWW" + greffe).Fixer("idCommandeWWW", id.ToString(C)).Fixer("Greffe", greffe).ToString(), null, le, ct));
                // GetNbFluxInf : le numero de transmission est le rang du premier flux.
                await using var rang = new SqlCommand("SELECT COUNT(*) FROM edi.FluxSortant WHERE CodeEdi = @edi AND Id <= @id", commune, tx);
                rang.Parameters.AddWithValue("@edi", CodeEdi);
                rang.Parameters.AddWithValue("@id", flux[0]);
                nom = DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, (int)(await rang.ExecuteScalarAsync(ct))!, le, "DECOM", -1, "COWE", "xml");
                envoye = await FluxSortants.InscrireFichierAsync(commune, tx, CodeEdi, "XML", TransmissionsInfogreffe.IdfCft, le, ct);
                await FluxSortants.FinirFichierAsync(commune, tx, envoye, nom, octets, null, flux, le, ct);
                await tx.CommitAsync(ct);
            }
            var recu = await CommandesInfogreffe.RecevoirAsync(commune, greffe, nom, octets, "site web du greffe", le, ct);
            erreurs.AddRange(recu.MisDeCote);
            if (recu.Erreur is not null) throw new InvalidOperationException(recu.Erreur);
            // Le site n'est pas un partenaire : FICENT_ID_FICSOR_AR porte le fichier lui-meme, « ne pas envoyer d'AR ».
            await using var lien = new SqlCommand("UPDATE edi.FichierEntrant SET IdAccuseEnvoye = @a WHERE Id = @id; UPDATE edi.FichierSortant SET Etat = @e WHERE Id = @a;", commune);
            lien.Parameters.AddWithValue("@a", envoye);
            lien.Parameters.AddWithValue("@id", recu.IdFichier!.Value);
            lien.Parameters.AddWithValue("@e", EtatsFichierSortant.EnvoiCftSucces);
            await lien.ExecuteNonQueryAsync(ct);
        }
        foreach (var (article, etat) in marques)
        {
            await using var cmd = new SqlCommand("UPDATE dbo.COMMANDEARTICLE SET IdTYPEETATCOMMANDE = @e WHERE ID = @id AND IdTYPEETATCOMMANDE = 0;", site);
            cmd.Parameters.AddWithValue("@e", etat);
            cmd.Parameters.AddWithValue("@id", article);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return new BilanSiteWeb(ids.Count, commandes.Count, nom, erreurs);
    }

    private static FichierCommandesInfogreffe Fichier(string greffe, GreffeInfogreffe codes, DateTime le, CommandeInfogreffe[] commandes) => new()
    {
        version = "V2012.01", emetteur = "00000000", destinataire = codes.CodeClient + codes.CodeAbonne, dateHeureGenerationXml = DateTime.SpecifyKind(le, DateTimeKind.Local), commentaire = "Site local",
        documentParGreffe = [new CommandesParGreffe { codeGreffeEdiDestinataire = "G" + greffe, documentParIdentifiantCommande = commandes }],
    };

    // ------------------------------------------------------------------------------------------------ une commande

    /// <summary>CmdWebLocalXmlReponse.GetDocumentParIdCmd ; null si aucun article ne peut partir. <paramref name="marques"/> : ce que deviennent ses articles sur le site.</summary>
    private static async Task<CommandeInfogreffe?> ComposerAsync(SqlConnection site, SqlConnection cn, string greffe, int id, List<(int, int)> marques, List<string> erreurs, CancellationToken ct)
    {
        var (articles, livraison, entete) = (await ArticlesAsync(site, id, ct), await LivraisonAsync(site, cn, id, ct), await LireAsync(site, """
            SELECT c.DateCommande, c.Reference, c.GUID_Paiement_MercanetV2, u.Mail FROM dbo.COMMANDE AS c JOIN dbo.UTILISATEUR AS u ON u.ID = c.IDUtilisateur WHERE c.ID = @id
            """, id, ct));
        marques.AddRange(articles.Where(a => a.Etat == ATraiter).Select(a => (a.Id, Servie)));
        if (entete is null || livraison is null) throw new InvalidDataException("son client ou son adresse d'envoi est introuvable");
        void Marquer(Article a, int etat) => marques[marques.FindIndex(m => m.Item1 == a.Id)] = (a.Id, etat);
        // Le rang d'un article parmi ceux du meme code : la fin de son numero de suivi.
        foreach (var a in articles) a.Suite = articles.Where(x => x.Code == a.Code).ToList().IndexOf(a);
        static bool AuDetail(Article a) => a.Code.Contains("ENDF", StringComparison.Ordinal) || a.Code.Contains("ENDG", StringComparison.Ordinal);
        var documents = new List<DocumentInfogreffe>();
        foreach (var a in articles.Where(a => !AuDetail(a) && a.Etat == ATraiter))
        {
            object produit;
            var (type, suivi) = ("", "");
            switch (a.Code)
            {
                case "EXKBIS": (type, produit) = ("EX-CP", new ProduitSimpleInfogreffe { codeGreffe = greffe, numeroGestion = a.Gestion, siren = a.Siren }); break;
                case "ENDCOM": case "ENDNAN": case "ENDCBA": case "ENDPRI":
                    var (rang, privileges) = Ensembles[a.Code];
                    (type, suivi, produit) = (a.Code == "ENDCOM" ? "ET-CP" : "ET-PT", $"-{rang}-{a.Suite.ToString(C)}", await PrivilegeAsync(cn, greffe, a, privileges, [], ct));
                    break;
                case "BILANS": case "ACTESS":
                    var (piece, etat) = await PieceAsync(cn, greffe, a, ct);
                    if (piece is null) { Marquer(a, etat); if (etat == Erreur) erreurs.Add($"Commande {id.ToString(C)} du site : aucune pièce commandable ({a.Code} {a.Document?.ToString(C)})"); continue; }
                    (type, produit) = (a.Code == "BILANS" ? "BI-BL" : "AC-DE", piece);
                    break;
                case "NONOP1": case "NONOP2": case "NONOP3": case "NONOP4":
                    var n = a.Code[5] - '1';
                    (type, suivi, produit) = (new[] { "CNO-TUP", "CNO-IP", "CNO-RC", "CNO-FS" }[n], $"-{n.ToString(C)}-{a.Suite.ToString(C)}", new NonOppositionInfogreffe { codeGreffe = greffe, siren = a.Siren });
                    break;
                default: throw new InvalidDataException($"l'article {a.Code} ne se sert pas par courrier");
            }
            documents.Add(Document(id, a, type, suivi, produit));
        }
        // Les etats d'endettement au detail (« ENDF_A », « ENDG3 ») : un seul document par debiteur et adresse, avec toutes ses files.
        foreach (var lot in articles.Where(a => AuDetail(a) && a.Etat == ATraiter).GroupBy(a => a.Debiteur == 0 ? (a.Id, -1) : (a.Debiteur, a.Adresse)).OrderBy(g => g.Key.Item2 == -1))
        {
            var files = lot.Select(a => Regex.Match(a.Code, "^END(?:F_([A-Z])[0-9]*|(G)[0-9]+)$") is { Success: true } m
                ? m.Groups[1].Value + m.Groups[2].Value : throw new InvalidDataException($"type de privilège inconnu : {a.Code}")).ToList();
            var categories = lot.Select(a => Regex.Match(a.Code, "G([0-9]+)$").Groups[1].Value).Where(x => x.Length > 0);
            var premier = lot.First();
            documents.Add(Document(id, premier, "ET-PT", "-4-" + premier.Suite.ToString(C), await PrivilegeAsync(cn, greffe, premier, [.. files.Distinct().Order(StringComparer.Ordinal)], [.. categories.Distinct().Order(StringComparer.Ordinal)], ct)));
        }
        if (documents.Count == 0) return null;
        var reference = $"SL-GTC{greffe}-{id.ToString(C)}";
        return new CommandeInfogreffe
        {
            identifiantCommande = new IdentifiantCommandeInfogreffe { referenceCommande = reference[..Math.Min(reference.Length, 20)], dateHeureCommande = (DateTime)entete["DateCommande"]!, typeMedia = "" },
            referenceClient = Texte(entete, "Reference"), identificationClient = Texte(entete, "GUID_Paiement_MercanetV2").ToLowerInvariant(),
            nbDocumentsParGreffe = documents.Count.ToString(C), nbDocumentsTotal = documents.Count.ToString(C), coordonneesLivraison = (livraison with { Courriel = entete["Mail"] as string }).Message(), document = [.. documents],
        };
    }

    private static DocumentInfogreffe Document(int commande, Article a, string type, string suite, object produit) => new()
    {
        identifiantSuiviCommande = commande.ToString(C) + suite, nbExemplaires = a.Quantite.ToString(C), identifiantDocument = new IdentifiantDocumentInfogreffe { typeDeProduit = type, Item = produit },
    };

    /// <summary>Les quatre etats d'endettement tout faits : leur rang dans le numero de suivi, et leurs files (codes d'Infogreffe).</summary>
    private static readonly Dictionary<string, (int Rang, string[] Files)> Ensembles = new(StringComparer.Ordinal)
    {
        ["ENDCOM"] = (0, ["01", "02", "03", "04", "05", "06", "07", "08", "17", "18", "19", "20", "21", "23", "25", "27", "28"]), ["ENDNAN"] = (1, ["25", "21", "01", "07", "02"]),
        ["ENDCBA"] = (2, ["05", "17", "18"]), ["ENDPRI"] = (3, ["03", "04", "06"]),
    };

    private static async Task<List<Article>> ArticlesAsync(SqlConnection site, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT DISTINCT CONVERT(int, a.ID) AS Id, UPPER(RTRIM(LTRIM(a.IDArticle))) AS Code, CONVERT(int, a.IdTYPEETATCOMMANDE) AS Etat, a.Quantite, a.IDRIG_Document, CASE WHEN a.IDRIG_GED IS NULL THEN 0 ELSE 1 END AS EnGed,
                CONVERT(int, ISNULL(a.IDDebiteurRIG, 0)) AS Debiteur, CONVERT(int, ISNULL(a.IDAdresseBaseRIG, 0)) AS Adresse, i.Siren, i.NumGestion, i.RaisonSociale
            FROM dbo.COMMANDEARTICLE AS a JOIN dbo.COMMANDEARTICLETYPEENVOI AS e ON e.IDCommandeArticle = a.ID JOIN dbo.INFOENTREPRISETMP AS i ON i.ID = a.IDInfoEntrepriseTMP
            WHERE a.Valide = 1 AND e.IDTypeEnvoi = 1 AND a.IDCommande = @id ORDER BY Id
            """, site);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lus = new List<Article>();
        string T(int i) => r.IsDBNull(i) ? "" : r.GetString(i).Trim();
        while (await r.ReadAsync(ct))
            lus.Add(new Article(r.GetInt32(0), T(1), r.GetInt32(2), r.IsDBNull(3) ? 1 : r.GetInt32(3), r.IsDBNull(4) ? null : r.GetInt32(4), r.GetInt32(5) == 1, r.GetInt32(6), r.GetInt32(7), T(8), T(9), T(10)));
        return lus;
    }

    // ------------------------------------------------------------------------------------------------ ce que la base du greffe sait

    /// <summary>GetTypeDocument, BILANS et ACTESS : la piece, ou l'etat que prend l'article qui ne part pas (non numerise, erreur).</summary>
    private static async Task<(object? Piece, int Etat)> PieceAsync(SqlConnection cn, string greffe, Article a, CancellationToken ct)
    {
        if (a.DejaEnGed || a.Document is not { } acte) return (null, NonNumerisee);
        if (await LireAsync(cn, """
                SELECT p.GuidDocument, p.EstCommandable, p.DateActe, p.NumeroInfogreffe, d.NumeroDepot, e.DateCloture FROM rcs.ActeDepose AS p LEFT JOIN rcs.Depot AS d ON d.Id = p.IdDepot
                LEFT JOIN rcs.Exercice AS e ON e.Id = d.IdExercice WHERE p.Id = @id
                """, acte, ct) is not { } l) return (null, Erreur);
        if (l["GuidDocument"] is null) return (null, NonNumerisee);
        if (l["NumeroDepot"] is not string depot || l["EstCommandable"] is not true) return (null, Erreur);
        var (numero, date) = (depot.Contains('/') ? depot.Split('/')[1].Trim() : "", l["DateActe"] as DateTime? ?? default);
        if (a.Code == "ACTESS")
            return (new ActeInfogreffe
            {
                codeGreffe = greffe, siren = a.Siren, numeroGestion = a.Gestion, acteStandard = new ActeStandardInfogreffe
                { chronoActe = Convert.ToString(l["NumeroInfogreffe"] ?? 0, C), dateDeDepot = date, infoComplementaire = "", numeroDepot = numero, numeroDepotComplet = depot.Trim() },
            }, Servie);
        return l["DateCloture"] is not DateTime cloture ? (null, Erreur)
            : (new BilanInfogreffe { codeGreffe = greffe, siren = a.Siren, numeroGestion = a.Gestion, dateDeCloture = cloture, dateDeDepot = date, numeroDepot = numero, numeroDepotComplet = depot.Trim() }, Servie);
    }

    /// <summary>EtatEndettement : le debiteur connu du greffe (le plus recent de son entreprise), sinon l'entreprise telle que le client l'a trouvee sur le site.</summary>
    private static async Task<PrivilegeInfogreffe> PrivilegeAsync(SqlConnection cn, string greffe, Article a, string[] files, string[] categories, CancellationToken ct)
    {
        var debiteur = await LireAsync(cn, $"""
            SELECT TOP (1) d.Siren, ISNULL(d.Denomination, d.Designation) AS Nom, d.CodeGreffe AS Greffe FROM v2.DEBITEUR_TRANSCOD_NUMDEB AS t
            JOIN rcs.PartieSureteNommee AS d ON d.Qualite = N'Debiteur' AND {PersonnesRcs.MemePersonne("d.IdIdentite", "t.DEB_TRSCOD_ID_ENTRP")} WHERE t.DEB_TRSCOD_ID_TRSCOD = @id ORDER BY d.Id DESC
            """, a.Debiteur, ct);
        var adresse = await AdresseAsync(cn, a.Adresse, ct);
        if (debiteur is not null)
        {
            if (adresse is null) throw new InvalidDataException($"il n'y a pas d'adresse pour l'article {a.Code}");
            if (debiteur["Greffe"] is string autre && autre != greffe) throw new InvalidDataException($"le débiteur de l'article {a.Code} est celui du greffe {autre}");
        }
        return new PrivilegeInfogreffe
        {
            codeGreffe = greffe, siren = debiteur is null ? a.Siren : Texte(debiteur, "Siren"), numeroDebiteur = debiteur is null ? "" : a.Debiteur.ToString("00000000", C),
            nomDenoRequisition = debiteur is null ? a.Denomination : Texte(debiteur, "Nom"), adresseRequisition = adresse ?? new AdresseRequisitionInfogreffe { adresse = "", codePostal = "", bureauDistributeur = "" },
            typePrivilege = files, categorieBienGage = categories,
        };
    }

    /// <summary>_GetLigneAdresse et AdresseBase.Ligne0, Ligne1, Ligne2, BureauDistributeur.</summary>
    private static async Task<AdresseRequisitionInfogreffe?> AdresseAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        if (await LireAsync(cn, """
                SELECT a.PreAdresse, CONCAT(a.NumeroVoie, ' ', a.ComplementNumero, ' ', ISNULL(t.Libelle, a.TypeVoie), ' ', a.NomVoie) AS Voie, a.BoitePostale, a.SuiteAdresse, a.Localite, a.Cedex, a.CodePostal
                FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie WHERE a.Id = @id
                """, id, ct) is not { } l) return null;
        var (boite, cedex) = (Texte(l, "BoitePostale"), Texte(l, "Cedex"));
        var suite = ((boite.Length > 0 ? $"BP {boite} " : "") + Texte(l, "SuiteAdresse")).Replace("  ", " ", StringComparison.Ordinal).Trim();
        return new AdresseRequisitionInfogreffe
        {
            adresse = (string.Concat(new[] { Texte(l, "PreAdresse"), Regex.Replace(Texte(l, "Voie"), " {2,}", " ") }.Where(x => x.Length > 0).Select(x => x + "\r")) + suite).Trim(),
            codePostal = Texte(l, "CodePostal"), bureauDistributeur = Texte(l, "Localite") + (cedex.Length > 0 ? " CEDEX" + (cedex != "." ? " " + cedex : "") : ""),
        };
    }

    // ------------------------------------------------------------------------------------------------ l'envoi

    private sealed record Livraison(string Nom, string Ligne2, string Ligne3, string CodePostal, string Ville, string Pays, string? Courriel = null)
    {
        public LivraisonInfogreffe Message() => new()
        { adresseLigne1 = Nom, adresseLigne2 = Ligne2, adresseLigne3 = Ligne3, adresseLigne4 = "", codePostal = CodePostal, bureauDistributeur = Ville, codePays = Pays, adresseEmail = Courriel };
    }

    /// <summary>L'adresse d'envoi de la commande, sinon celle du compte professionnel, sinon celle du compte tribunal (CommandeWWW.Coordonnees).</summary>
    private static async Task<Livraison?> LivraisonAsync(SqlConnection site, SqlConnection cn, int id, CancellationToken ct)
    {
        const string compte = """
            SELECT TOP (1) u.Civilite + u.Nom AS Nom, u.Prenom, ISNULL(p.Entreprise, u.Entreprise) AS Entreprise, p.Adresse, p.Adresse2, p.CodePostal AS Codepostal, p.Ville, p.Pays AS CodePays
            FROM dbo.{0} AS p JOIN dbo.UTILISATEUR AS u ON u.ID = p.IDUtilisateur JOIN dbo.COMMANDE AS c ON c.IDUtilisateur = u.ID WHERE c.ID = @id
            """;
        var l = await LireAsync(site, "SELECT TOP (1) Nom, Prenom, Entreprise, Adresse, Adresse2, Codepostal, Ville, CodePays FROM dbo.COMMANDECOORDONNEEENVOI WHERE IDCommande = @id", id, ct)
            ?? await LireAsync(site, string.Format(C, compte, "UTILISATEURPROFESSIONNEL"), id, ct) ?? await LireAsync(site, string.Format(C, compte, "UTILISATEURTRIBUNAL"), id, ct);
        if (l is null) return null;
        var pays = Texte(l, "CodePays");
        if (pays.Length == 0 || pays.Equals("XYZ", StringComparison.OrdinalIgnoreCase)) pays = "FR";
        else
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) CodeInfogreffe FROM ref.Pays WHERE Code = @p", cn);
            cmd.Parameters.AddWithValue("@p", pays);
            if (await cmd.ExecuteScalarAsync(ct) is string connu) pays = connu.Trim();
        }
        return new Livraison($"{Texte(l, "Entreprise")} {Texte(l, "Nom")} {Texte(l, "Prenom")}", Texte(l, "Adresse"), Texte(l, "Adresse2"), Texte(l, "Codepostal"), Texte(l, "Ville"), pays);
    }

    private static string Texte(Dictionary<string, object?> l, string colonne) => (Convert.ToString(l[colonne], C) ?? "").Trim();

    private static async Task<Dictionary<string, object?>?> LireAsync(SqlConnection cn, string sql, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i), StringComparer.OrdinalIgnoreCase) : null;
    }
}

/// <summary>
/// LES COMMANDES DU SITE WEB, au fil de la journee. Actif pour les greffes de <see cref="CleGreffes"/> ; vide (defaut) : rien n'est lu. La base du site se declare par sa chaine de
/// connexion, <c>Echanges:SiteWeb:&lt;greffe&gt;:Connexion</c> : un secret, a donner par le coffre de configuration du serveur, jamais dans le depot. Le greffe doit aussi
/// servir ses commandes Infogreffe (<see cref="ReceptionCommandesInfogreffe.CleGreffes"/>), qui integrent ce que ce service recoit.
/// </summary>
public sealed class ReceptionSiteWeb(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, ILogger<ReceptionSiteWeb> log)
    : ITraitementDeFond, ITachePlanifiee
{
    public const string NomTraitement = "echanges-site-web", ChargePrendre = "prendre";

    public const string CleGreffes = "Echanges:SiteWeb:Greffes";

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string[] greffes = [.. (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    public bool EstActif(string code) => greffes.Contains(code, StringComparer.OrdinalIgnoreCase);

    private string Exige(string cle) => configuration[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim()
        : throw new InvalidOperationException($"{cle} est vide alors que {CleGreffes} = « {configuration[CleGreffes]} » (traitements.md, ligne EdiCmdWebLocal).");

    private async Task<SqlConnection> OuvrirSiteAsync(string greffe, CancellationToken ct)
    {
        var cn = new SqlConnection(Exige($"Echanges:SiteWeb:{greffe}:Connexion"));
        try { await cn.OpenAsync(ct); return cn; }
        catch { await cn.DisposeAsync(); throw; }
    }

    public async Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null) return [];
        await using var site = await OuvrirSiteAsync(greffe.Code, ct);
        return (await CommandesSiteWeb.AServirAsync(site, ct)).Count > 0 ? [ChargePrendre] : [];
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            if (!EstActif(greffe)) return;
            if (element.Charge != ChargePrendre) throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} ».");
            var codes = new GreffeInfogreffe(Exige($"Echanges:Infogreffe:{greffe}:CodeClient"), Exige($"Echanges:Infogreffe:{greffe}:CodeAbonne"), Exige($"Echanges:Infogreffe:{greffe}:CodeGreffeExtelia"));
            await using var site = await OuvrirSiteAsync(greffe, ct);
            await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
            await using var cn = await commune.OuvrirAsync(ct);
            var bilan = await CommandesSiteWeb.PrendreAsync(site, baseGreffe, cn, greffe, codes, () => DateTime.Now, ct);
            log.LogInformation("Site web, greffe {Greffe} : {Recues} commandes reçues sur {Commandes} ({Fichier})", greffe, bilan.Recues, bilan.Commandes, bilan.Fichier);
            foreach (var erreur in bilan.Erreurs)
                await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                    $"traitement {NomTraitement}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            await journal.EcrireAsync(ErreurAEcrire.Depuis(e, Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, element.CodeGreffe, null,
                supervision.Site, $"traitement {NomTraitement}"), CancellationToken.None);
        }
    }
}
