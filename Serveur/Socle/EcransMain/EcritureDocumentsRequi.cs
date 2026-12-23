using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// LES DOCUMENTS ET LES ARTICLES D'UNE COMMANDE REQUI, écrits comme RIG v2. Un seul écrivain pour « Réquisitions » (EcritureRequisitions.cs)
/// et la saisie au guichet des Commandes web (GuichetCommandesWeb.cs), que NéoRIG reprend du même REQUI. Lot 1 du plan-9ec7f16d, 22/12/2026.
///
/// SOURCE : D:\RigApplication\Source\RCS\Exe\RIG_RECH_LET\RIG\PROC_RECH_LET.cs, le processus que les greffes jouent (activé d'office :
/// frmRechLET.cs:2320-2325 ; l'ancien frmREQUI.cs, d'où venait la première version, n'écrit plus : aucune ITREU_1_IMP depuis 2025) :
///   - DoGenererLesDemandesEditions (:913-1680) : sur la REQUI la lettre EFORMA1_3_IMP (hors guichet) puis la facture FACT_3_IMP ; sur chaque
///     LPLURI ses documents lot un (bac SECURISE) et l'état d'endettement (COMMANDE_ETAT_ENDETTEMENT, traitement « 4 », origine ENTREPRISE, et sa
///     demande d'édition LOT2_ETAT_END_RSM de source CMD_ETAT_END) ; chaque ligne lot un a SA demande d'édition RIG_LOT_UN
///     (_ConvertiLigneEditionToDemandeEdition :1753-1777) ;
///   - DoGenererLesArticles (:290-908) : un titre et ses articles par famille de documents, sommés sur la commande, puis les inscriptions
///     dossier par dossier ;
///   - _SetFileDiffereeAMITEL_Requi (:1693-1751) : la file selon REQUI_EDITION et la toque du client.
/// Colonnes et valeurs comparées aux lignes de RIG_DEV (commandes du 01/01/2025 au 24/03/2026) : tests/CommandesWebCheck/BaseRequisitions.cs.
/// </summary>
internal static class EcritureDocumentsRequi
{
    public const string Lettre = EcritureCommandesWeb.MaquetteLettre, Facture = "FACT_3_IMP";

    /// <summary>L'imprimante proposée par RIG v2 sans réglage REQUI_PRINTER_DEFAULT (frmGestionImprimante.cs, RecupTableParametrage).</summary>
    public const string ImprimanteParDefaut = "Proximité";

    /// <summary>Une case d'inscription du REQUI : son libellé à l'écran, son CMMDE_TYPE et les codes RIG qu'elle commande.</summary>
    internal sealed record CaseInscription(string Libelle, string TypeCommande, string[] Codes);

    /// <summary>L'ordre des lignes COMMANDE (frmRechLET.cs:2739-2764, TraiterTableCommande).</summary>
    internal static readonly CaseInscription[] Cases =
    [
        new("SS", "SS", ["S"]), new("PT", "PT", ["T"]), new("PN", "NJA", ["N", "J", "A", "B"]), new("PV", "PV", ["V"]), new("PNOM", "PNOM", ["O"]),
        new("CB", "CB", ["C"]), new("L", "L", ["L", "R"]), new("F", "F", ["F"]), new("W", "W", ["W"]), new("IN", "IN", ["I"]), new("HF", "HF", ["H"]),
        new("X", "X", ["X"]), new("D", "D", ["D"]), new("PECN", "PECN", ["P", "E"]), new("K", "K", ["K"]), new("U", "U", ["U"]), new("Q", "Q", ["Q"]),
        new("G", "G", ["G"]), new("SC", "SCZ", ["Z"]), new("JF", "JF", ["JF"]), new("NP", "NP", ["NP", "Y"]), new("SF", "SF", ["SF"]),
        new("SM", "SM", ["SM"]), new("SP", "SP", ["SP"]), new("WA", "WA", ["WA"]),
    ];

    /// <summary>L'ordre des codes d'un état (Commande.ListeTypes, RIG_RECH_LET.cs:179-225), celui de CMDEND_TYPE_INS_CMND.</summary>
    private static readonly string[] OrdreDesCodes =
        ["N", "J", "A", "B", "V", "O", "S", "T", "P", "E", "C", "L", "R", "W", "I", "Z", "H", "X", "D", "F", "K", "U", "Q", "G", "JF", "NP", "Y", "SF", "SM", "SP", "WA"];

    internal static string[] Ordonner(IEnumerable<string> codes)
        => [.. codes.Select(c => c.ToUpperInvariant()).Distinct().OrderBy(c => Array.IndexOf(OrdreDesCodes, c) is >= 0 and var rang ? rang : int.MaxValue)];

    /// <summary>« Tout » : toutes les cases sauf le Proxénétisme (chkAll_CheckedChanged, frmRechLET.cs:1955-1997, FDNC 9541).</summary>
    internal static bool EstTout(IReadOnlyCollection<string> codes) => OrdreDesCodes.All(c => c == "X" || codes.Contains(c));

    // ------------------------------------------------------------------------- la commande

    /// <summary>Un document lot un : son modèle et son nombre d'exemplaires.</summary>
    internal sealed record Document(string Modele, int Nombre);

    /// <summary>Ce qu'un dossier du panier commande : la cible (dossier RCS ou non-inscrit), les quantités, les cases d'inscription.</summary>
    internal sealed record Commande(int Numero, Cible Cible)
    {
        public int Kbis, Historique, ListeActes, NonFaillite, NonRcs, NonRsac, ReductionCapital, Fusion, Tup, TupBodacc, BeInterne, BeExterne;
        public DateTime DateNonFaillite, DateNonRcs, DateNonRsac;
        /// <summary>Les cases d'inscription cochées et leur quantité.</summary>
        public IReadOnlyList<(CaseInscription Case, int Quantite)> Inscriptions = [];

        public int NonOpposition => ReductionCapital + Fusion + Tup + TupBodacc;
        public string[] Codes => Ordonner(Inscriptions.SelectMany(i => i.Case.Codes));
        /// <summary>Les exemplaires de l'état : UN document porte toutes les cases (nbInscr) ; des quantités inégales rendent la plus grande.</summary>
        public int ExemplairesEtat => Inscriptions.Count == 0 ? 0 : Inscriptions.Max(i => i.Quantite);
        public bool EstVide => Kbis + Historique + ListeActes + NonFaillite + NonRcs + NonRsac + NonOpposition + BeInterne + BeExterne == 0 && Inscriptions.Count == 0;
    }

    /// <summary>La cible d'une commande, relue en base ; <c>Dossier</c> nul : un non-inscrit, <c>Gestion</c> est alors son numéro.</summary>
    internal sealed record Cible(int? Dossier, int? NonInscrit, int? Entreprise, string Gestion, string Nom, string Siren, string TypeRcs, int? Adresse);

    internal static async Task<Cible?> LireCibleAsync(GesteEnCours geste, bool nonInscrit, int id, CancellationToken ct)
    {
        if (nonInscrit && (await EditionsV2.ColonnesAsync(geste, "v2.NON_INSCRIT", ct)).Count == 0) return null;
        var fiche = nonInscrit
            ? $"SELECT d.Id, d.NumeroGestion, d.IdIdentite, d.Siren, '' AS TypeRcs, d.IdAdresse, {LectureEntreprisesRequi.Nom} AS Nom FROM {LectureEntreprisesRequi.FicheNonInscrit} AS d"
            : $"SELECT d.Id, d.NumeroGestion, d.IdIdentite, COALESCE(NULLIF(LTRIM(RTRIM(d.Siren)), ''), e.SirenDeclare) AS Siren, d.TypeRcs, e.IdAdresse, {LectureEntreprisesRequi.Nom} AS Nom FROM rcs.Dossier AS d";
        await using var r = await geste.LireAsync($"{fiche} LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @id", ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string T(string colonne) => FormeLigne.Texte(r, colonne).Trim();
        int? N(string colonne) => r[colonne] is DBNull ? null : Convert.ToInt32(r[colonne], CultureInfo.InvariantCulture);
        return new(nonInscrit ? null : id, nonInscrit ? id : null, N("IdIdentite"), T("NumeroGestion"), T("Nom"), T("Siren"), T("TypeRcs"), N("IdAdresse"));
    }

    /// <summary>TraiterTableCommande (frmRechLET.cs:2708-2771) : une ligne par document et par case, dans son ordre.</summary>
    internal static IEnumerable<(string Type, int Quantite)> LignesCommande(Commande c)
    {
        (string, int)[] documents =
        [
            ("KBIS", c.Kbis), ("HISTO", c.Historique), ("LDAS", c.ListeActes), ("CNF", c.NonFaillite), ("CNRCS", c.NonRcs), ("CNRAC", c.NonRsac), ("CNRCS", c.NonRsac),
            ("CNO", c.ReductionCapital), ("CNO", c.Fusion), ("CNO", c.Tup), ("CNO", c.TupBodacc),
        ];
        return documents.Where(d => d.Item2 > 0)
            .Concat(Cases.SelectMany(x => c.Inscriptions.Where(i => i.Case.Libelle == x.Libelle && i.Quantite > 0).Select(i => (x.TypeCommande, i.Quantite))));
    }

    // ------------------------------------------------------------------------- les articles de la facture

    /// <summary>
    /// DoGenererLesArticles (:290-908) : par famille, un titre commenté des dossiers, ses articles et -- frais postaux dus -- son 801, sommés
    /// sur la commande ; puis chaque dossier à inscriptions, « Tout » en un 24-PCOMPLET, sinon un article par code (réglage REQUI_INS_x),
    /// le 24-99 d'un J, A ou B sans N, le Proxénétisme à part ; un 802 pour la commande. Une seule adresse par dossier : celle que l'écran retient.
    /// </summary>
    internal static async Task<List<GuichetCommandesWeb.ArticleAFacturer>> ArticlesAsync(GesteEnCours geste, IReadOnlyList<Commande> commandes, bool fraisPostauxDus,
                                                                                         CancellationToken ct)
    {
        var articles = new List<GuichetCommandesWeb.ArticleAFacturer>();
        void Famille(string titre, string[] codes, Func<Commande, int> quantite, string? mention = null)
        {
            var portees = commandes.Where(c => quantite(c) > 0).ToList();
            if (portees.Count == 0) return;
            var total = portees.Sum(quantite);
            articles.Add(new(titre, total, Couper(string.Join("/", portees.Select(c => Couper(c.Cible.Nom, 40))), 254)));
            articles.AddRange(codes.Select(code => new GuichetCommandesWeb.ArticleAFacturer(code, total, mention)));
            if (fraisPostauxDus) articles.Add(new("801", total));
        }
        static bool Individuel(Commande c) => c.Cible.TypeRcs is "I1" or "I2";
        static bool Agent(Commande c) => c.Cible.TypeRcs == "AC";
        Famille("KBIS", ["213"], c => Individuel(c) || Agent(c) ? 0 : c.Kbis);
        Famille("KAC", ["223"], c => Agent(c) ? c.Kbis : 0);
        Famille("KEIRL", ["256"], c => Individuel(c) ? c.Kbis : 0);
        Famille("REQUI", ["214"], c => c.Historique);
        Famille("REQUI", ["GRATUIT"], c => c.BeInterne + c.BeExterne, "Commande extraits BE");
        Famille("REQUI", ["101"], c => c.ListeActes);
        Famille("REQUI", ["212"], c => c.NonRcs + c.NonRsac);
        Famille("REQUI", ["24-1", "24-2"], c => c.NonFaillite);
        Famille("REQUI", ["24-1", "24-2"], c => c.NonOpposition);
        foreach (var c in commandes.Where(c => c.Inscriptions.Count > 0))
        {
            var codes = c.Codes;
            // Une quantité par case (fiche 275) ; RIG v2 n'en a qu'une, « Tout » suppose donc la même partout.
            int De(string code) => c.Inscriptions.First(i => i.Case.Codes.Contains(code)).Quantite;
            var tout = EstTout(codes) && c.Inscriptions.Where(i => i.Case.Libelle != "X").Select(i => i.Quantite).Distinct().Count() == 1;
            async Task Titre(string code) => articles.Add(new(await ReglageAsync(geste, "REQUI_INS_" + code, ct) is { Length: > 0 } regle ? regle
                                                             : "24-" + GuichetCommandesWeb.TitreParType[code].Replace("24-", ""), De(code), c.Cible.Nom));
            if (tout) articles.Add(new("24-PCOMPLET", De("N"), c.Cible.Nom));
            else
            {
                var fonds = codes.Contains("N");
                foreach (var code in codes.Where(code => code != "X" && GuichetCommandesWeb.TitreParType.ContainsKey(code)))
                {
                    await Titre(code);
                    if (code is not ("J" or "A" or "B") || fonds) continue;
                    articles.Add(new("24-99", De(code), c.Cible.Nom));
                    fonds = true;
                }
            }
            if (codes.Contains("X")) await Titre("X");
        }
        // UN SEUL 802 par commande : le code lu l'ajoute à chaque dossier (:834-842), mais les 41 commandes envoyées et facturées de RIG_DEV qui portent
        // un état sur plusieurs dossiers (2 à 6, du 01/01/2025 au 24/03/2026) n'en ont toutes qu'un, en dernier. C'est ce que RIG v2 facture qui fait foi.
        if (fraisPostauxDus && commandes.Any(c => c.Inscriptions.Count > 0)) articles.Add(new("802", commandes.Max(c => c.ExemplairesEtat)));
        return articles;
    }

    // ------------------------------------------------------------------------- la sortie et les documents

    /// <summary>Le destinataire des documents, tel que son INFO_DESTINATAIRE le porte ; servi par toque ou boîte.</summary>
    internal sealed record Destinataire(int Id, string Nom, string Bloc, bool Toque);

    /// <summary>L'imprimante, le sceau, la signature de la lettre, recto verso, la file, l'agent, le destinataire, l'état paramétré.</summary>
    internal sealed record Sortie(string Imprimante, string Sceau, string Signature, bool RectoVerso, string? File, int? Agent, Destinataire? Destinataire);

    internal static async Task<Destinataire?> LireDestinataireAsync(GesteEnCours geste, int? info, bool toque, CancellationToken ct)
    {
        if (info is not { } id) return null;
        await using var r = await geste.LireAsync("SELECT INFDS_NOM_DESTINATAIRE, INFDS_BLOC_ADRESSE FROM v2.INFO_DESTINATAIRE WHERE INFDS_ID_INFDS = @i", ct,
                                                  new SqlParameter("@i", id));
        return await r.ReadAsync(ct) ? new(id, FormeLigne.Texte(r, "INFDS_NOM_DESTINATAIRE"), FormeLigne.Texte(r, "INFDS_BLOC_ADRESSE"), toque) : null;
    }

    /// <summary>Les réglages de la sortie ; le refus de RIG v2 quand REQUI_EDITION demande une file que le greffe ne déclare pas (:1716, :1731).</summary>
    internal static async Task<(Sortie? Sortie, string? Refus)> SortieAsync(GesteEnCours geste, Destinataire? destinataire, int? agent, CancellationToken ct)
    {
        var toque = destinataire?.Toque == true;
        var (amitel, greffe) = (await ReglageAsync(geste, "REQUI_FILE_AMITEL", ct), await ReglageAsync(geste, "REQUI_FILE_GREFFE", ct));
        string? file = null;
        switch (await ReglageAsync(geste, "REQUI_EDITION", ct))
        {
            case "1" when amitel is null || greffe is null: return (null, "Aucune file déclarée pour ce paramétrage (REQUI_EDITION).");
            case "1": file = toque ? greffe : amitel; break;
            case "2" when amitel is null: return (null, "Aucune file déclarée pour ce paramétrage (REQUI_EDITION).");
            case "2": file = toque ? null : amitel; break;
            case "3": file = greffe; break;
        }
        // Le sceau proposé : la famille de dossier de la catégorie LEGAL ; la lettre prend sa seule partie « signature » (RetournerSignatureSsSceau).
        string sceau;
        await using (var r = await geste.LireAsync("SELECT TOP (1) FamilleDossier FROM rec.TypeDemande WHERE Abrege = 'LEGAL'", ct))
            sceau = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "FamilleDossier").Trim() : "";
        var debut = sceau.IndexOf("signature", StringComparison.OrdinalIgnoreCase);
        return (new(await ReglageAsync(geste, "REQUI_PRINTER_DEFAULT", ct) ?? ImprimanteParDefaut, sceau, debut > 0 ? sceau[debut..] : sceau,
                    await ReglageAsync(geste, "REQUI_RECTO_VERSO", ct) != "0", string.IsNullOrEmpty(file) ? null : file, agent, destinataire), null);
    }

    /// <summary>La lettre d'envoi (hors guichet) puis la facture, sur la REQUI (:937-953). Rend les modèles posés.</summary>
    internal static async Task<List<Document>> SurLaRequiAsync(GesteEnCours geste, Sortie s, int requi, string numero, bool lettre, bool facture, CancellationToken ct)
    {
        var poses = new List<Document>();
        foreach (var (voulu, modele, sceau) in new[] { (lettre, Lettre, s.Signature), (facture, Facture, s.Sceau) })
            if (voulu)
            {
                poses.Add(new(modele, 1));
                await LotUnAsync(geste, s, requi, numero, new(modele, 1), poses.Count, "NORMAL", sceau, ct);
            }
        return poses;
    }

    /// <summary>Les documents d'une LPLURI (:1000-1520), dans l'ordre de RIG v2 ; rend les modèles posés.</summary>
    internal static async Task<List<Document>> SurLaLpluriAsync(GesteEnCours geste, Sortie s, int demande, string numero, Commande c, CancellationToken ct)
    {
        var documents = new List<Document>();
        void Ajouter(string modele, int nombre) { if (nombre > 0) documents.Add(new(modele, nombre)); }
        var inscrit = c.Cible.Dossier is not null;
        Ajouter("KBISXML_1_PDF", c.Kbis);
        Ajouter("CHISTO_1_IMP", c.Historique);
        Ajouter("LDAS_1_IMP", c.ListeActes);
        Ajouter(inscrit ? "ACNF_1_IMP" : "ACNF_2_IMP", c.NonFaillite);
        // UNE pseudo-variable de date par demande : la première commandée l'emporte (PVCertifFaite, :1031-1108).
        if ((c.NonFaillite > 0 ? c.DateNonFaillite : c.NonRcs > 0 ? c.DateNonRcs : c.NonRsac > 0 ? c.DateNonRsac : (DateTime?)null) is { } date)
            await VariableAsync(geste, demande, "DATE_CERTIFICAT", date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), ct);
        if (c.NonRcs > 0 && !inscrit) Ajouter("CNIRC_1_IMP", c.NonRcs);
        else if (c.NonRcs > 0 && await EtablissementAsync(geste, c.Cible, ct) is { } etablissement)
        {
            await VariableAsync(geste, demande, "ETBLS_PARUTION", etablissement.ToString(CultureInfo.InvariantCulture), ct);
            Ajouter("CETBNQ_1_IMP", c.NonRcs);
        }
        Ajouter("CNIRC_2_IMP", c.NonRsac);
        Ajouter("7CNO_2_IMP", c.ReductionCapital);
        Ajouter("7CNO_3_IMP", c.Fusion);
        Ajouter("7CNO_4_IMP", c.Tup);
        Ajouter("7CNO_5_IMP", c.TupBodacc);
        Ajouter("KBISXML_2_PDF", c.BeInterne);
        Ajouter("KBISXML_3_PDF", c.BeExterne);
        if (c.Inscriptions.Count > 0) await EtatAsync(geste, s, demande, numero, c, ct);
        for (var i = 0; i < documents.Count; i++) await LotUnAsync(geste, s, demande, numero, documents[i], i + 1, "SECURISE", s.Sceau, ct);
        if (c.Inscriptions.Count > 0) documents.Add(new(EcritureCommandesWeb.MaquetteEtatEndettement, c.ExemplairesEtat));
        return documents;
    }

    /// <summary>L'établissement du dossier à l'adresse commandée (:1078-1081), que le certificat CETBNQ nomme ; aucun : RIG v2 n'édite rien.</summary>
    internal static async Task<int?> EtablissementAsync(GesteEnCours geste, Cible c, CancellationToken ct)
    {
        if (c.Adresse is not { } adresse || (await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT", ct)).Count == 0) return null;
        await using var r = await geste.LireAsync("SELECT TOP (1) ETBLS_ID_ETBLS FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @d AND ETBLS_ID_ADRBS = @a ORDER BY ETBLS_ID_ETBLS",
            ct, new SqlParameter("@d", c.Dossier!.Value), new SqlParameter("@a", adresse));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>Une ligne lot un et sa demande d'édition RIG_LOT_UN (_ConvertiLigneEditionToDemandeEdition, :1753-1777).</summary>
    private static async Task LotUnAsync(GesteEnCours geste, Sortie s, int demande, string numero, Document d, int rang, string bac, string sceau, CancellationToken ct)
    {
        var libelles = await EcritureCommandesWeb.LibellesModelesAsync(geste, [d.Modele], ct);
        var libelle = libelles.GetValueOrDefault(d.Modele, d.Modele) + " "; // R_CODEMODELE_LIBELLE_ECRAN + " " + LGEDT_TEXTE_PARAMETRE (vide)
        var ligne = await LignesEditionV2.AjouterAsync(geste, demande, d.Modele, (short)rang, s.Imprimante, sceau, ct, checked((short)d.Nombre), bac, s.RectoVerso,
                                                       s.Destinataire?.Id, s.Agent);
        await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(libelle, "RIG_LOT_UN"), libelle, null, null, s.File, s.Imprimante, ct,
            Entete(s, d.Nombre, s.RectoVerso, bac, $"<PARAMETRES GARDER_EDITION_LOT1=\"1\" NUM_DEMANDE=\"{numero}\" />", s.Destinataire?.Nom ?? "", new()
            {
                ["DMNED_CODE_MAQUETTE"] = d.Modele, ["DMNED_CODE_PROCESSUS"] = "REQUI", ["DMNED_ID_LGEDT"] = ligne, ["DMNED_LIBELLE_SOURCE"] = numero,
            }));
    }

    /// <summary>L'état d'endettement (:1165-1250) : les codes commandés, l'entreprise et l'adresse, le premier débiteur en vigueur à cette adresse.</summary>
    private static async Task EtatAsync(GesteEnCours geste, Sortie s, int demande, string numero, Commande c, CancellationToken ct)
    {
        var parametre = await EcritureCommandesWeb.ParametreEtatAsync(geste, ct)
                        ?? new(EcritureCommandesWeb.GenerationEtat, EcritureCommandesWeb.MaquetteEtatEndettement, "ETAT_ENDETTEMENT", "SECURISE", true);
        var debiteur = await EnvoisCommandesWeb.DebiteurAsync(geste, c.Cible.Entreprise!.Value, c.Codes, ct, c.Cible.Adresse);
        if (debiteur.AutresInscriptions) await VariableAsync(geste, demande, EnvoisCommandesWeb.AutresInscriptions, EnvoisCommandesWeb.ValeurAutresInscriptions, ct);
        var commande = await geste.InsererAsync("v2.COMMANDE_ETAT_ENDETTEMENT", "CMDEND_ID_CMDEND", new Dictionary<string, object?>
        {
            ["CMDEND_ID_DMND"] = demande, ["CMDEND_TYPE_INS_CMND"] = string.Join(",", c.Codes), ["CMDEND_KBIS"] = false, ["CMDEND_CERTIF_NON_FAILLITE"] = false,
            ["CMDEND_ETAT_TRAITEMENT"] = "4", ["CMDEND_ORIGINE"] = "ENTREPRISE", ["CMDEND_ID_ENTRP"] = c.Cible.Entreprise, ["CMDEND_ID_DBEND"] = debiteur.Id,
            ["CMDEND_ID_ADRBS_CONCERNANT"] = debiteur.Adresse,
        }, ct);
        await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(EcritureCommandesWeb.LibelleEtat, parametre.TypeGeneration),
            EcritureCommandesWeb.LibelleEtat, "CMD_ETAT_END", EditionsV2.Texte(commande), s.File, s.Imprimante, ct,
            Entete(s, c.ExemplairesEtat, parametre.RectoVerso, parametre.TypePapier, $"<PARAMETRES HAS_OBSERVATION=\"0\" NUM_DEMANDE=\"{numero}\" />",
                s.Destinataire?.Nom ?? "interne", new()
                {
                    ["DMNED_CODE_MAQUETTE"] = parametre.Maquette, ["DMNED_CODE_PROCESSUS"] = parametre.Processus,
                    ["DMNED_LIBELLE_SOURCE"] = debiteur.Nom ?? c.Cible.Nom, ["DMNED_LES_NUMEROS"] = c.Cible.Siren.Length > 0 ? c.Cible.Siren : null,
                }));
    }

    private static Dictionary<string, object?> Entete(Sortie s, int exemplaires, bool rectoVerso, string papier, string parametres, string destinataire,
                                                      Dictionary<string, object?> propres)
    {
        propres["DMNED_TYPE_PAPIER"] = papier;
        propres["DMNED_TYPE_DESTINATAIRE"] = "LIBRE";
        propres["DMNED_NOMBRE_EXEMPLAIRE"] = checked((short)exemplaires);
        propres["DMNED_RECTO_VERSO"] = rectoVerso;
        propres["DMNED_PARAMETRE_GENERATION"] = parametres;
        propres["DMNED_DESIGNATION_DESTINATAIRE"] = destinataire;
        propres["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = s.Destinataire?.Bloc ?? "";
        propres["DMNED_NB_TENTATIVES"] = 0;
        propres["DMNED_MODE_ENVOI"] = 8;
        return propres;
    }

    private static Task<int> VariableAsync(GesteEnCours geste, int demande, string nom, string valeur, CancellationToken ct)
        => geste.InsererAsync("v2.PSEUDO_VARIABLE", "PSDVR_CPT", new Dictionary<string, object?>
        {
            ["PSDVR_ID_DEMANDE"] = demande, ["PSDVR_NOM_VARIABLE"] = nom, ["PSDVR_VALEUR_VARIABLE"] = valeur,
        }, ct);

    private static async Task<string?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
        => await EcritureCommandesWeb.ReglageAsync(geste, code, ct) is { Length: > 0 } valeur ? valeur : null;

    private static string Couper(string s, int n) => s.Length <= n ? s : s[..n];
}
