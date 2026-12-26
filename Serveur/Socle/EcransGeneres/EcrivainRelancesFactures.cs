using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// ABAISSER LE NIVEAU DE RELANCE DES FACTURES COCHEES (PROC_FIMP, plan-0b5d53ce, lot 21, 04/12/2026). Lecteur : LecteurRelancesFactures.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, frmRelFacImp.frm, DecrementerNiveau (m_DecrementerNiveau, :1262-1325) : chaque facture
// cochée passe au niveau inférieur (1 -> 0, 2 -> 1, 3 -> 2, au-delà -> 3), puis l'UPDATE du niveau part par lot (m_MajNiveauLot,
// :1326-1331 : « update FACTURE set FACTU_NIVEAU_RELANCE = n where ... »). Le bouton « Abaisser le niveau de relance des factures
// sélectionnées » est le geste ; RIG v2 n'abaisse que depuis un niveau supérieur à 0 (menu contextuel, proc_fimp.md, « Abaisser le niveau »).
//
// ÉCRITURES : v2.FACTURE.FACTU_NIVEAU_RELANCE, seule colonne que le VB6 écrit pour cet écran. Dans la transaction du geste (EcrivainEcran.cs,
// JouerAsync) ; une trace au journal des gestes par facture (famille « facture », verbe « a modifie »).
//
// LIGNE PAR LIGNE (lot 45, 11/12/2026) : les factures bonnes sont abaissées, chaque facture refusée reste en rouge sur sa ligne (IssueGeste.Ligne
// dans IssueGeste.Fait.Erreurs), comme le socle du lot 2 (une ligne refusée n'empêche plus les autres) et comme RIG v2, qui écrit toute facture
// cochée (m_DecrementerNiveau, boucle :1274-1308, aucun refus). Refus : facture introuvable ; niveau déjà 0 (rien à abaisser ; RIG v2 la
// réécrit à 0 sans rien dire, Case "0" :1282-1283). Toutes refusées : rien n'est écrit, le geste est refusé. La lecture se fait sous verrou
// (UPDLOCK) : le niveau abaissé est celui de la transaction.
// fix-ok: cause MESUREE (PROC_FIMP.gestes, blocs 2 et 4 : FIMPF9 et FIMPF8 restaient à leur niveau parce que FIMPF10 ou FIMPF99 était refusée) :
// AbaisserAsync rendait IssueGeste.Refuser dès qu'une ligne était refusée, avant toute écriture ; il écrit désormais les factures bonnes.
//
// LIGNES (LecteurRelancesFactures, Ligne) : « numéro|affaire|rang », une ligne par rattachement de la facture à une affaire. Une facture cochée
// sur plusieurs lignes ne s'abaisse qu'une fois (VB6 écrit par numéro : UPDATE ... WHERE numéro IN (...), m_MajNiveauLot). Une ligne refusée
// (niveau 0, facture disparue) est refusée en rouge, chacune de ses lignes.
//
// ÉCART ASSUMÉ AU VB6 : le VB6 abaisse à partir du niveau affiché dans la liste ; la V3 le relit dans la transaction. Une facture relancée
// par un autre poste entre la lecture et le geste est abaissée depuis son niveau actuel (RIG v2, lui, écarte la ligne périmée : non porté).
//
// LES LETTRES DE RELANCE (« Lettres de relance », lot 40 du plan-0b5d53ce, 09/12/2026) : plus bas, LettresAsync, et son en-tête.
//
// NON REPRIS (nommés) : le passage en perte (lot 22, un encaissement par facture, frmRelFacImp.frm:2071) ; l'envoi des lettres par courriel
// (chkMail, EnvoyerRelanceParMail :1909 : le VB6 exporte un PDF et l'envoie LUI-MÊME, sans file d'attente que la V3 puisse remplir -- à
// arbitrer par le chef) ; les listes imprimées de frmRelFacImp (liste totale, INPI, PE, récapitulatifs, montants : chkListe*, chkMontants).
// Vérifié : le programme VB6 RIG_Factu_Expresso n'écrit nulle part dans FIMP_RELANCE (aucune occurrence dans ses .frm, .bas, .cls) : l'historique
// des relances et l'avoir des frais de relance ne sont donc pas des écritures de l'abaissement, rien à reprendre ici.
// ============================================================

/// <summary>L'écrivain de la liste des factures impayées : ABAISSER le niveau de relance des factures cochées (Agir).</summary>
internal sealed class EcrivainRelancesFactures : IEcrivainEcran
{
    public string Procedure => "PROC_FIMP";
    public string Ecran => "Relance des factures impayées";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le geste de la liste : le bouton « Valider » de son descripteur (Pont/EcransGeneres/ExpressoClients.cs).</summary>
    internal const string Abaisser = "Abaisser le niveau de relance des factures cochées";

    /// <summary>Rien n'est coché : le VB6 ne fait rien (« Aucune facture n'est sélectionnée. »), la V3 le dit.</summary>
    internal const string SelectionVide = "Sélection vide : aucune facture n'est cochée. Cochez au moins une facture.";

    /// <summary>Le message quand TOUTES les factures cochées sont refusées : rien n'est écrit, les lignes rouges disent pourquoi.</summary>
    internal const string RienAbaisse = "Abaissement refusé : rien n'est modifié. Les lignes en rouge disent pourquoi.";

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Nom switch
    {
        Abaisser => AbaisserAsync(geste, ct),
        Lettres => LettresAsync(geste, ct),
        _ => Task.FromResult(IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la liste des factures impayées.")),
    };

    /// <summary>VB6 m_DecrementerNiveau (frmRelFacImp.frm:1283-1291) : 1 -> 0, 2 -> 1, 3 -> 2, au-delà -> 3. Le niveau 0 est refusé avant.</summary>
    internal static int NiveauAbaisse(int niveau) => niveau switch
    {
        1 => 0,
        2 => 1,
        3 => 2,
        _ => 3,
    };

    private static async Task<IssueGeste> AbaisserAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lignes = geste.Demande.Ids;
        if (lignes.Length == 0) return IssueGeste.Refuser(SelectionVide);

        // Une ligne = « numéro|affaire|rang » (LecteurRelancesFactures, Ligne). Une facture cochée sur plusieurs lignes ne s'abaisse qu'une
        // fois : VB6 écrit par numéro (UPDATE ... WHERE numéro IN (...), m_MajNiveauLot), et une seconde écriture échouerait sous verrou.
        var numeros = lignes.Select(NumeroDeLigne).Distinct().ToList();
        var niveaux = new Dictionary<string, int?>();
        foreach (var numero in numeros) niveaux[numero] = await NiveauAsync(geste, numero, ct);

        // Les contrôles de chaque ligne : une ligne refusée reste en rouge, les factures bonnes sont abaissées. Toutes refusées : rien n'est écrit.
        var refus = new List<ChampEnErreur>();
        foreach (var ligne in lignes)
        {
            var niveau = niveaux[NumeroDeLigne(ligne)];
            if (niveau is null)
                refus.Add(IssueGeste.Ligne(ligne, "Cette facture n'existe plus : elle ne peut pas être relancée."));
            else if (niveau == 0)
                refus.Add(IssueGeste.Ligne(ligne, "Cette facture n'a pas été relancée : son niveau de relance est déjà 0, il n'y a rien à abaisser."));
        }
        var bonnes = numeros.Where(n => niveaux[n] is > 0).ToList();
        if (bonnes.Count == 0) return IssueGeste.Refuser(RienAbaisse, refus);

        var traces = new List<TraceGeste>();
        foreach (var numero in bonnes)
        {
            var avant = niveaux[numero]!.Value;
            var apres = NiveauAbaisse(avant);
            var ecrites = await geste.EcrireAsync(
                "UPDATE v2.FACTURE SET FACTU_NIVEAU_RELANCE = @apres WHERE FACTU_NUMERO_FACTURE = @n AND ISNULL(FACTU_NIVEAU_RELANCE, 0) = @avant",
                ct, new SqlParameter("@apres", apres), new SqlParameter("@n", numero), new SqlParameter("@avant", avant));
            // Sous verrou, la ligne est toujours là au niveau lu : une autre valeur annule le geste (rien n'est gardé à moitié).
            if (ecrites != 1)
                throw new InvalidOperationException($"Facture {numero} : niveau de relance modifié pendant l'abaissement ({ecrites} ligne(s) touchée(s)).");
            traces.Add(new TraceGeste("facture", $"la facture {numero}", numero, "a modifie", new { NiveauRelance = avant }, new { NiveauRelance = apres }));
        }

        var message = (bonnes.Count == 1
            ? $"Niveau de relance abaissé pour la facture {bonnes[0]}."
            : $"Niveau de relance abaissé pour {bonnes.Count} factures.")
            + (refus.Count > 0 ? $" {refus.Count} ligne{(refus.Count > 1 ? "s" : "")} en rouge : non abaissée{(refus.Count > 1 ? "s" : "")}." : "");
        var lignesAbaissees = lignes.Where(l => niveaux[NumeroDeLigne(l)] is > 0).ToArray();
        return new IssueGeste.Fait(message, [.. traces], lignesAbaissees) { Erreurs = [.. refus] };
    }

    // ============================================================
    // LES LETTRES DE RELANCE (« Lettres de relance », lot 40 du plan-0b5d53ce, « Expresso 2b », 09/12/2026).
    // SOURCE FAISANT FOI : frmRelFacImp.frm (RIG_Factu_Expresso), la case « Lettre(s) de relance » (ChkLettres) et « Imprimer » (cmdImprimer_Click
    // :1152-1198) : m_RemplirCrystal (:1332-1849) remplit ##RELFACTIMPAY d'une ligne par facture cochée, puis l'état Expresso_RelFactImpay.rpt
    // (:1785-1815) en imprime les lignes des niveaux « 1er », « 2ème », « 3ème » ; ensuite m_AugmenterNiveau (:1200-1260) passe chaque facture
    // cochée au niveau suivant (0 -> 1, 1 -> 2, 2 -> 3, au-delà 3 : UPDATE FACTURE SET FACTU_NIVEAU_RELANCE, m_MajNiveauLot :1326-1331).
    // CE QUE LA V3 ÉCRIT, dans la transaction du geste : v2.FACTURE.FACTU_NIVEAU_RELANCE (comme RIG v2), et, la V3 n'ayant pas de générateur
    // Crystal, les lettres POSÉES dans la file des éditions (v2.DEMANDE_EDITION, EditionsEtatsV2.PoserAsync, processus RELFACIMP -- le code du
    // menu Expresso, frmLeft.frm:914) : UNE édition par client, ses lettres dans l'ordre des lignes cochées, sa REQUETE relisant les colonnes de
    // ##RELFACTIMPAY (:1400-1431) écrites en clair (TableEtat.Requete). TRACES : « facture ... a modifie » (le niveau), « demande ... a cree ».
    // LA LETTRE D'UNE FACTURE (m_RemplirCrystal :1494-1641, m_RemplirLigneLsv :963-1077, m_PrechargerEditions :1850-1907) :
    //   - le client : abrégé et numéro de compte ; son nom (civilité nom prénom) et sa PREMIÈRE adresse (CLIAD_ID_CLIAD le plus petit, :2726) s'il en
    //     a une, sinon la désignation et l'adresse de facturation de la facture ; « PM » en tête du nom retiré (:1033-1035) ;
    //   - la date, le numéro, le niveau (« 1er », « 2ème », « 3ème »), le reste dû, le TTC ; HT (prix x quantité), BODACC, INPI, débours des articles,
    //     TVA = TTC moins les quatre (:1011-1015) ;
    //   - les libellés des articles, au plus « Articles par lettre » (cboMaxArticles, 7 par défaut, :2444-2446), « ... » si d'autres suivent
    //     (:1572-1594), complétés à sept ;
    //   - le correspondant : l'agent de la facture (FACTU_ID_UTLST), « civilité nom » ou ses initiales selon EXPRESSO_LC_CONTACT (« N » par défaut,
    //     :1395) -- soc.Compte n'a pas UTLST_INITIALES : la V3 prend la première lettre du prénom et du nom (comme EcrivainComptesAnnuels) ;
    //     « MIGRATION » pour une facture de l'agent « Moulinette », dont FACTU_ALATTENTION devient l'ancien numéro (:1563-1567, :1611-1612) ;
    //   - les références : FACTU_REFERENCES_CLIENT, puis le nom courant de l'instance de l'affaire (INSTN_NOM_COURANT), « / » en tête (:1556-1562).
    // CONTRÔLES (une ligne refusée est rouge ; les autres partent, comme RIG v2 qui avertit et poursuit) :
    //   - au moins une facture cochée (:1173-1183, message de RIG v2) ; « Articles par lettre » de 1 à 7, rouge sinon ;
    //   - la facture existe encore, hors clients en compte (la liste, #LA :2553) ;
    //   - niveau 3 ou plus : « La facture ... a déjà été relancée trois fois ! Une lettre de relance personnalisée doit être rédigée. » (:1523-1531),
    //     pas de lettre, niveau inchangé (au-delà de 3, m_AugmenterNiveau le laisse à 3) ;
    //   - le reste dû, RECALCULÉ dans la transaction par l'imputation de la liste (ImputationRelances) sur le couple affaire / client de la ligne, au
    //     seuil par défaut du greffe (EXPRESSO_RELANCE, sinon GRPAR_ROMPU, sinon 0) : une facture réglée depuis la recherche est refusée en rouge.
    // ÉCARTS NOMMÉS : le reste dû de RIG v2 est celui de la liste chargée (au « Montant minimum » saisi) ; la V3, qui ne reçoit pas les critères
    // de la recherche avec le geste, le recalcule au seuil par défaut. Le numéro de e-paiement (FACTU_EPAIEMENT, EncrypteSHA1 de RigMetierCom,
    // :1630-1634) n'est pas calculé (NUM_EPAIEMENT vide). La ligne d'adresse est celle de rec.ClientAdresse (RIG v2 la recompose d'ADRESSE_BASE :
    // toque, pré-adresse, boîte postale, CEDEX, :996-1000). L'envoi par courriel : voir l'en-tête du fichier. RIG v2 imprime TOUTES les lettres
    // en un seul état Crystal, sans titre (LancerEditionCrystal rst, "", :1811) ; la V3 en pose une édition PAR CLIENT, titrée « Lettres de relance
    // - abrégé nom » : la file des éditions montre ainsi le document de chaque client (ses lettres dans l'ordre des lignes, comme ##RELFACTIMPAY).
    // ============================================================

    /// <summary>Le geste des lettres : la case « Lettre(s) de relance » de RIG v2 et son « Imprimer ».</summary>
    internal const string Lettres = "Lettres de relance";

    /// <summary>Le paramètre du geste : le nombre maximum d'articles par lettre (cboMaxArticles, 1 à 7, 7 par défaut).</summary>
    internal const string ParametreArticles = "Articles par lettre";

    internal const string ProcessusLettres = "RELFACIMP", NomRptLettres = "Expresso_RelFactImpay.rpt";

    /// <summary>Rien n'est coché (cmdImprimer_Click :1180-1181), le message de RIG v2.</summary>
    internal const string AucuneFacture = "Aucune facture n'est sélectionnée dans la liste. Sélectionnez au moins une facture.";

    internal const string AucuneLettre = "Aucune lettre de relance n'est posée : les lignes en rouge disent pourquoi.";
    internal const string FactureDisparue = "Cette facture n'existe plus : elle ne peut pas être relancée.";
    internal const string FactureReglee = "Cette facture n'est plus impayée : son reste dû est réglé, elle ne se relance pas.";

    /// <summary>Le refus d'une facture déjà relancée trois fois (frmRelFacImp.frm:1527-1529), les deux parties du message de RIG v2.</summary>
    internal static string TroisFois(string numero) =>
        $"La facture {numero} a déjà été relancée trois fois ! Une lettre de relance personnalisée doit être rédigée.";

    /// <summary>Le niveau imprimé sur la lettre (:1517-1519).</summary>
    internal static string NiveauLettre(int niveau) => niveau switch { 0 => "1er", 1 => "2ème", _ => "3ème" };

    internal static readonly string[] ColonnesLettre =
    [
        "ABREGE_CLIEN", "NUMERO_CLIEN", "DATE_FACTURE", "NOM_CLIEN", "LIGNE_ADRESSE_CLIEN", "SUITE_ADRESSE_CLIEN", "LOCALITE_POSTALE_CLIEN",
        "CODE_POSTAL_CLIEN", "NUMERO_FACTURE", "NIVEAU_RELANCE", "RESTANT_DU", "TTC_FACTURE", "LIBELLE_ARTICLE1", "LIBELLE_ARTICLE2", "LIBELLE_ARTICLE3",
        "LIBELLE_ARTICLE4", "LIBELLE_ARTICLE5", "LIBELLE_ARTICLE6", "LIBELLE_ARTICLE7", "CORRESPONDANT", "TYPE_RECAP", "REFERENCES_CLIENT", "ANCIENNUMFACT",
        "HT_FACTURE", "BODACC_FACTURE", "INPI_FACTURE", "DEBOURS_FACTURE", "TVA_FACTURE", "NUM_EPAIEMENT",
    ];

    private sealed record FactureCochee(string Numero, int Affaire, int IdClient, int Niveau, List<string> Lignes);

    /// <summary>Les lettres d'un client : une édition dans la file (son titre, ses lignes, le total de leurs restes dus).</summary>
    private sealed class LettresDuClient(int idClient, string abrege, string nom)
    {
        public int IdClient { get; } = idClient;
        public string Abrege { get; } = abrege;
        public string Nom { get; } = nom;
        public List<object?[]> Lignes { get; } = [];
        public decimal Total { get; set; }
    }

    private static async Task<IssueGeste> LettresAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lignes = geste.Demande.Ids;
        if (lignes.Length == 0) return IssueGeste.Refuser(AucuneFacture);
        var saisieArticles = DemandeClotureeV2.Saisi(geste, ParametreArticles);
        var maxArticles = 7;
        if (!string.IsNullOrEmpty(saisieArticles))
        {
            var lu = CriteresConsultation.Entier(saisieArticles);
            if (lu is not (>= 1 and <= 7))
            {
                var horsBornes = $"« {ParametreArticles} » : un nombre de 1 à 7, « {saisieArticles} » saisi.";
                return IssueGeste.Refuser(horsBornes, [new ChampEnErreur(ParametreArticles, horsBornes)]);
            }
            maxArticles = lu.Value;
        }

        // Les factures cochées, une fois chacune (la première ligne qui la porte donne son affaire), dans l'ordre des lignes.
        var refus = new List<ChampEnErreur>();
        var cochees = new List<FactureCochee>();
        foreach (var ligne in lignes)
        {
            var numero = NumeroDeLigne(ligne);
            if (cochees.FirstOrDefault(f => f.Numero == numero) is { } deja) { deja.Lignes.Add(ligne); continue; }
            var parts = ligne.Split('|');
            await using var r = await geste.LireAsync("""
                SELECT ISNULL(f.FACTU_NIVEAU_RELANCE, 0) AS Niveau, f.FACTU_ID_CLIEN AS IdClient,
                       (SELECT TOP (1) d.DMND_ID_AFFRE FROM v2.DEMANDE AS d WHERE d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE AND d.DMND_ID_AFFRE IS NOT NULL
                        ORDER BY d.DMND_ID_DMND) AS Affaire
                FROM v2.FACTURE AS f WITH (UPDLOCK) JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN AND c.Type <> 'C'
                WHERE f.FACTU_NUMERO_FACTURE = @n
                """, ct, new SqlParameter("@n", numero));
            if (!await r.ReadAsync(ct) || r["Affaire"] is DBNull) { cochees.Add(new FactureCochee(numero, 0, 0, -1, [ligne])); continue; }
            var affaire = parts.Length > 1 && CriteresConsultation.Entier(parts[1]) is { } a ? a : Convert.ToInt32(r["Affaire"], CultureInfo.InvariantCulture);
            cochees.Add(new FactureCochee(numero, affaire, Convert.ToInt32(r["IdClient"], CultureInfo.InvariantCulture),
                Convert.ToInt32(r["Niveau"], CultureInfo.InvariantCulture), [ligne]));
        }
        void Refuser(FactureCochee f, string message) => refus.AddRange(f.Lignes.Select(l => IssueGeste.Ligne(l, message)));
        var candidates = new List<FactureCochee>();
        foreach (var f in cochees)
            if (f.Niveau < 0) Refuser(f, FactureDisparue);
            else if (f.Niveau >= 3) Refuser(f, TroisFois(f.Numero));
            else candidates.Add(f);

        // Le reste dû de chaque facture candidate, par l'imputation de la liste sur son couple (affaire / client), au seuil par défaut du greffe.
        var restants = await RestantsDusAsync(geste, candidates.Select(f => f.Affaire).Distinct().ToArray(), ct);
        var lettres = new List<(FactureCochee Facture, decimal RestantDu)>();
        foreach (var f in candidates)
            if (restants.TryGetValue((f.Affaire, f.IdClient, f.Numero), out var du)) lettres.Add((f, du));
            else Refuser(f, FactureReglee);
        if (lettres.Count == 0) return IssueGeste.Refuser(AucuneLettre, refus);

        // Les lignes des lettres (##RELFACTIMPAY), lues AVANT le passage au niveau suivant : la lettre porte le niveau d'avant (:1517-1519).
        var contact = await ReglageAsync(geste, "EXPRESSO_LC_CONTACT", ct) ?? "N";
        var colonnesInstance = await EditionsV2.ColonnesAsync(geste, "v2.INSTANCE", ct);
        var parClient = new List<LettresDuClient>();
        foreach (var (f, du) in lettres)
        {
            var (abrege, nom, ligneLettre) = await LigneLettreAsync(geste, f.Numero, f.Niveau, du, maxArticles, contact,
                colonnesInstance.Contains("INSTN_NOM_COURANT"), ct);
            if (parClient.Find(c => c.IdClient == f.IdClient) is not { } client)
                parClient.Add(client = new LettresDuClient(f.IdClient, abrege, nom));
            client.Lignes.Add(ligneLettre);
            client.Total += du;
        }

        // m_AugmenterNiveau (:1200-1260) : chaque facture relancée au niveau suivant.
        var traces = new List<TraceGeste>();
        foreach (var (f, _) in lettres)
        {
            var apres = f.Niveau + 1;
            var ecrites = await geste.EcrireAsync(
                "UPDATE v2.FACTURE SET FACTU_NIVEAU_RELANCE = @apres WHERE FACTU_NUMERO_FACTURE = @n AND ISNULL(FACTU_NIVEAU_RELANCE, 0) = @avant",
                ct, new SqlParameter("@apres", apres), new SqlParameter("@n", f.Numero), new SqlParameter("@avant", f.Niveau));
            if (ecrites != 1)
                throw new InvalidOperationException($"Facture {f.Numero} : niveau de relance modifié pendant la relance ({ecrites} ligne(s) touchée(s)).");
            traces.Add(new TraceGeste("facture", $"la facture {f.Numero}", f.Numero, "a modifie", new { NiveauRelance = f.Niveau },
                new { NiveauRelance = apres, Lettre = NiveauLettre(f.Niveau) }));
        }

        // Une édition par client dans la file des éditions.
        var editions = new List<int>();
        foreach (var c in parClient)
        {
            var titre = $"Lettres de relance - {c.Abrege} {c.Nom}".TrimEnd();
            var id = await EditionsEtatsV2.PoserAsync(geste,
                new EditionsEtatsV2.Etat(ProcessusLettres, titre, NomRptLettres, TableEtat.Requete(ColonnesLettre, c.Lignes), c.Lignes.Count, c.Total), ct);
            editions.Add(id);
            traces.Add(new TraceGeste("demande", $"l'édition « {titre} »", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = NomRptLettres, Client = c.Abrege, Lettres = c.Lignes.Count, RestantDu = c.Total, File = "file des éditions" }));
        }

        var n = lettres.Count;
        var message = $"{n} lettre{(n > 1 ? "s" : "")} de relance placée{(n > 1 ? "s" : "")} dans la file des éditions pour {parClient.Count} client"
                    + $"{(parClient.Count > 1 ? "s" : "")} ; niveau de relance augmenté."
                    + (refus.Count > 0 ? $" {refus.Count} ligne{(refus.Count > 1 ? "s" : "")} en rouge : sans lettre." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. lettres.SelectMany(l => l.Facture.Lignes)])
        {
            Editions = await EditionsPosees.LireAsync(geste, editions, ct),
            Erreurs = [.. refus],
        };
    }

    /// <summary>Le reste dû de chaque facture impayée des couples des affaires <paramref name="affaires"/>, clé (affaire, client, numéro) : la
    /// requête et l'imputation de la liste (LecteurRelancesFactures.RequeteSql, ImputationRelances), au seuil par défaut, sans plafond ni période.</summary>
    private static async Task<Dictionary<(int, int, string), decimal>> RestantsDusAsync(GesteEnCours geste, int[] affaires, CancellationToken ct)
    {
        var restants = new Dictionary<(int, int, string), decimal>();
        if (affaires.Length == 0) return restants;
        decimal? expresso, rompu;
        await using (var r = await geste.LireAsync(LecteurRelancesFactures.SeuilExpressoSql, ct)) expresso = await LecteurRelancesFactures.MontantLuAsync(r, ct);
        await using (var r = await geste.LireAsync(LecteurRelancesFactures.SeuilRompuSql, ct)) rompu = await LecteurRelancesFactures.MontantLuAsync(r, ct);
        var marques = affaires.Select((_, i) => $"@a{i}").ToArray();
        List<FactureDuCouple> factures;
        await using (var r = await geste.LireAsync(LecteurRelancesFactures.RequeteSql($"({string.Join(", ", marques)})", creances: false), ct,
                         [.. affaires.Select((a, i) => new SqlParameter(marques[i], a))]))
            factures = await LecteurRelancesFactures.CouplesAsync(r, ct);
        foreach (var impayee in ImputationRelances.Imputer(factures, expresso ?? rompu ?? 0m, 999999999m, _ => true))
            restants.TryAdd((impayee.Facture.Affaire, impayee.Facture.IdClient, impayee.Facture.Numero), Math.Round(impayee.RestantDu, 2, MidpointRounding.AwayFromZero));
        return restants;
    }

    /// <summary>Un réglage du greffe (soc.Reglage, RecupTableParametrage de RIG v2) ; null s'il est absent ou vide.</summary>
    private static async Task<string?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) CONVERT(nvarchar(100), Valeur) FROM soc.Reglage WHERE Code = @c", ct,
            new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Trim() is { Length: > 0 } v ? v : null;
    }

    /// <summary>La ligne de ##RELFACTIMPAY d'une facture (m_RemplirCrystal :1494-1641), dans l'ordre de <see cref="ColonnesLettre"/> ; avec l'abrégé
    /// et le nom du client (le titre de son édition).</summary>
    private static async Task<(string Abrege, string Nom, object?[] Ligne)> LigneLettreAsync(GesteEnCours geste, string numero, int niveau, decimal restantDu,
        int maxArticles, string contact, bool avecInstance, CancellationToken ct)
    {
        string abrege, compte, nom, ligneAdresse, suite, cp, ville, references, ancien, correspondant;
        DateTime date;
        decimal ttc;
        await using (var r = await geste.LireAsync("""
            SELECT f.FACTU_DATE_CREATION, f.FACTU_MONTANT_TTC, f.FACTU_ID_UTLST, ISNULL(f.FACTU_DESIGNATION_FACTURATION, '') AS Designation,
                   ISNULL(f.FACTU_LIGNE_ADRESSE_FACTURATION, '') AS LigneF, ISNULL(f.FACTU_SUITE_ADRESSE_FACTURATION, '') AS SuiteF,
                   ISNULL(f.FACTU_CODE_POSTAL_FACTURATION, '') AS CpF, ISNULL(f.FACTU_LOCALITE_POSTALE_FACTURATION, '') AS VilleF,
                   ISNULL(f.FACTU_REFERENCES_CLIENT, '') AS Refs, ISNULL(f.FACTU_ALATTENTION, '') AS AlAttention,
                   ISNULL(c.Abrege, '') AS Abrege, ISNULL(c.NumeroCompte, '') AS Compte, ISNULL(c.Civilite, '') AS Civilite, ISNULL(c.Nom, '') AS Nom,
                   ISNULL(c.Prenom, '') AS Prenom, ad.Id AS IdAdresse, ISNULL(ad.LigneAdresse, '') AS LigneA, ISNULL(ad.SuiteAdresse, '') AS SuiteA,
                   ISNULL(ad.CodePostal, '') AS CpA, ISNULL(ad.Localite, '') AS VilleA,
                   ag.Id AS IdAgent, ISNULL(ag.Civilite, '') AS CivAgent, ISNULL(ag.Nom, '') AS NomAgent, ISNULL(ag.Prenom, '') AS PrenomAgent,
                   CONVERT(bit, CASE WHEN f.FACTU_ID_UTLST IS NOT NULL AND f.FACTU_ID_UTLST = (SELECT TOP (1) m.IdV2 FROM soc.Compte AS m
                       WHERE m.CompteWindows = 'Moulinette' AND m.IdV2 IS NOT NULL) THEN 1 ELSE 0 END) AS Migration
            FROM v2.FACTURE AS f
            JOIN rec.Client AS c ON c.Id = f.FACTU_ID_CLIEN
            OUTER APPLY (SELECT TOP (1) a.Id, a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite FROM rec.ClientAdresse AS a
                         WHERE a.IdClient = c.Id ORDER BY a.Id) AS ad
            OUTER APPLY (SELECT TOP (1) k.Id, k.Civilite, k.Nom, k.Prenom FROM soc.Compte AS k WHERE k.IdV2 = f.FACTU_ID_UTLST ORDER BY k.Id) AS ag
            WHERE f.FACTU_NUMERO_FACTURE = @n
            """, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Facture {numero} disparue pendant la relance.");
            date = ((DateTime)r["FACTU_DATE_CREATION"]).Date;
            ttc = CriteresConsultation.Decimal(r, "FACTU_MONTANT_TTC") ?? 0m;
            abrege = FormeLigne.Texte(r, "Abrege");
            compte = FormeLigne.Texte(r, "Compte");
            // :986-1006 : un client qui a une adresse donne son nom et cette adresse ; sinon la désignation et l'adresse de facturation.
            if (r["IdAdresse"] is not DBNull)
            {
                nom = $"{FormeLigne.Texte(r, "Civilite")} {FormeLigne.Texte(r, "Nom")} {FormeLigne.Texte(r, "Prenom")}".Trim();
                (ligneAdresse, suite, cp, ville) = (FormeLigne.Texte(r, "LigneA"), FormeLigne.Texte(r, "SuiteA"), FormeLigne.Texte(r, "CpA"), FormeLigne.Texte(r, "VilleA"));
            }
            else
            {
                nom = FormeLigne.Texte(r, "Designation").Trim();
                (ligneAdresse, suite, cp, ville) = (FormeLigne.Texte(r, "LigneF"), FormeLigne.Texte(r, "SuiteF"), FormeLigne.Texte(r, "CpF"), FormeLigne.Texte(r, "VilleF"));
            }
            if (nom.Length > 3 && nom.StartsWith("PM ", StringComparison.Ordinal)) nom = nom[3..];
            var migration = r["Migration"] is true;
            references = FormeLigne.Texte(r, "Refs");
            ancien = migration ? FormeLigne.Texte(r, "AlAttention") : " ";
            correspondant = r["IdAgent"] is DBNull ? "" : migration ? "MIGRATION"
                : contact == "N" ? $"{FormeLigne.Texte(r, "CivAgent")} {FormeLigne.Texte(r, "NomAgent")}".Trim()
                : $"{Initiale(FormeLigne.Texte(r, "PrenomAgent"))}{Initiale(FormeLigne.Texte(r, "NomAgent"))}";
        }

        // Les articles de la facture (m_PrechargerEditions :1891-1895) et leurs montants (#AU : HT = prix x quantité, BODACC, INPI, débours).
        var articles = new List<(string Libelle, string Commentaire)>();
        decimal ht = 0m, bodacc = 0m, inpi = 0m, debours = 0m;
        int? affaireArticle = null;
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL(ARTUT_LIBELLE, '') AS Libelle, ISNULL(ARTUT_COMMENTAIRE, '') AS Commentaire, ISNULL(ARTUT_PRIX_UHT, 0) * ISNULL(ARTUT_QUANTITE, 0) AS HT,
                   ISNULL(ARTUT_MONTANT_BODACC, 0) AS BODACC, ISNULL(ARTUT_MONTANT_INPI, 0) AS INPI, ISNULL(ARTUT_MONTANT_AUTRE, 0) AS Debours, ARTUT_ID_AFFRE
            FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE = @n ORDER BY ARTUT_ID_ARTUT
            """, ct, new SqlParameter("@n", numero)))
            while (await r.ReadAsync(ct))
            {
                articles.Add((FormeLigne.Texte(r, "Libelle"), FormeLigne.Texte(r, "Commentaire")));
                ht += CriteresConsultation.Decimal(r, "HT") ?? 0m;
                bodacc += CriteresConsultation.Decimal(r, "BODACC") ?? 0m;
                inpi += CriteresConsultation.Decimal(r, "INPI") ?? 0m;
                debours += CriteresConsultation.Decimal(r, "Debours") ?? 0m;
                affaireArticle ??= r["ARTUT_ID_AFFRE"] is DBNull ? null : Convert.ToInt32(r["ARTUT_ID_AFFRE"], CultureInfo.InvariantCulture);
            }
        // Le nom courant de l'instance de l'affaire du premier article (LEFT JOIN INSTANCE ON ARTUT_ID_AFFRE = INSTN_ID_AFFRE, :1893).
        var nomCourant = "";
        if (avecInstance && affaireArticle is { } affaire)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) ISNULL(INSTN_NOM_COURANT, '') FROM v2.INSTANCE WHERE INSTN_ID_AFFRE = @a ORDER BY INSTN_ID_INSTN",
                ct, new SqlParameter("@a", affaire));
            if (await r.ReadAsync(ct)) nomCourant = r.GetString(0);
        }
        if (nomCourant.Length > 0) references = references + "\r" + nomCourant;
        if (references.Length > 0) references = " / " + references;
        if (references.Length > 250) references = references[..250];

        var ligne = new List<object?>
        {
            abrege, compte, date, nom, ligneAdresse, suite, ville, cp, numero, NiveauLettre(niveau), restantDu, ttc,
        };
        ligne.AddRange(LibellesArticles(articles, maxArticles));
        ligne.AddRange([correspondant, "0", references, ancien, ht, bodacc, inpi, debours, ttc - ht - bodacc - inpi - debours, ""]);
        return (abrege, nom, [.. ligne]);
    }

    /// <summary>Les lignes de ##RELFACTIMPAY d'une LISTE imprimée (créances) : celles des lettres, mais TYPE_RECAP vaut 1 avec les libellés d'articles
    /// (:1625-1629) et le niveau au-delà de 3 s'écrit « 4ème » (:1522 : le niveau plus un).</summary>
    internal static async Task<List<object?[]>> LignesListeAsync(GesteEnCours geste, IReadOnlyList<FactureImpayee> impayees, bool avecArticles, CancellationToken ct)
    {
        var contact = await ReglageAsync(geste, "EXPRESSO_LC_CONTACT", ct) ?? "N";
        var avecInstance = (await EditionsV2.ColonnesAsync(geste, "v2.INSTANCE", ct)).Contains("INSTN_NOM_COURANT");
        var lignes = new List<object?[]>();
        foreach (var i in impayees)
        {
            var (_, _, ligne) = await LigneLettreAsync(geste, i.Facture.Numero, i.Facture.Niveau, Math.Round(i.RestantDu, 2, MidpointRounding.AwayFromZero), 7, contact, avecInstance, ct);
            if (i.Facture.Niveau >= 3) ligne[Array.IndexOf(ColonnesLettre, "NIVEAU_RELANCE")] = $"{i.Facture.Niveau + 1}ème";
            if (avecArticles) ligne[Array.IndexOf(ColonnesLettre, "TYPE_RECAP")] = "1";
            lignes.Add(ligne);
        }
        return lignes;
    }

    private static string Initiale(string mot) => mot.Trim() is { Length: > 0 } m ? m[..1].ToUpperInvariant() : "";

    /// <summary>Les sept libellés d'articles d'une lettre (:1570-1602) : « - libellé - commentaire » (248 caractères), au plus <paramref name="max"/> ;
    /// le dernier admis finit par « ... » s'il reste des articles ; complétés par des vides jusqu'à sept.</summary>
    internal static string[] LibellesArticles(IReadOnlyList<(string Libelle, string Commentaire)> articles, int max)
    {
        static string Gauche(string s, int n) => s.Length > n ? s[..n] : s;
        var libelles = new List<string>();
        for (var j = 0; j < articles.Count && libelles.Count < max; j++)
        {
            var (libelle, commentaire) = articles[j];
            var avecCommentaire = commentaire.Trim().Length > 0;
            if (libelles.Count + 1 == max && j < articles.Count - 1)
                libelles.Add(avecCommentaire ? Gauche($" - {libelle} - {commentaire.Trim()}", 245) + "..." : Gauche($" - {libelle}", 245) + " ...");
            else
                libelles.Add(Gauche(avecCommentaire ? $" - {libelle.Trim()} - {commentaire.Trim()}" : $" - {libelle.Trim()}", 248));
        }
        while (libelles.Count < 7) libelles.Add("");
        return [.. libelles];
    }

    /// <summary>Le numéro de facture d'une ligne : « numéro|affaire|rang » (un identifiant sans « | » est le numéro lui-même).</summary>
    internal static string NumeroDeLigne(string ligne) => ligne.Split('|')[0];

    /// <summary>Le niveau de relance, lu sous verrou (UPDLOCK) ; null si la facture n'existe plus.</summary>
    private static async Task<int?> NiveauAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(FACTU_NIVEAU_RELANCE, 0) FROM v2.FACTURE WITH (UPDLOCK) WHERE FACTU_NUMERO_FACTURE = @n",
            ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return null;
        return Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// « Visualiser » de l'état des créances « clients divers » (PROC_CREANCESCLI, frmRelFacImp en mode Creances, lot 18 du plan-9ec7f16d, 26/12/2026) :
/// cmdImprimer_Click (:1152-1198) et m_RemplirCrystal (:1332-1849) posent la liste choisie dans la file des éditions, une ligne par facture.
/// LES LISTES (cases :134-250, exclusives :851-892) : « Liste complète » (cochée par défaut, :142) imprime TOUTE la recherche ; « avec adresse clients »,
/// « avec libellés articles » (TYPE_RECAP 1, :1625) et « avec montants détaillés » (Expresso_RelFactImpayRecapMontants.rpt, :1736) les factures cochées
/// (A_RELANCER = 1, :1718). Les critères arrivent avec le geste (ParametresCherchent) : la liste et ses restes dus, ventilations à la date de fin
/// (:2642), sont relus dans la transaction par la requête de l'écran (LecteurRelancesFactures.ImpayeesAsync).
/// LE TITRE (:1743-1750) : « Etat des créances client divers entre le ... et le ... (Rompu : ...) », ou sans période en recherche par numéro.
/// Les colonnes sont celles de ##RELFACTIMPAY, comme les lettres (LigneLettreAsync), sept articles au plus (cboMaxArticles, sa valeur par défaut).
/// Rien n'est relancé : le niveau des factures ne change pas (seules les lettres l'augmentent, :1187). NON REPRIS (nommé) : « Liste INPI en attente »
/// (chkListeINPI) ; les critères « INPI = oui », « Autres = non » rendent les factures dont le montant INPI reste dû.
/// fix-ok: cause mesurée (ParcoursCompletCheck du 26/12/2026) -- le seul geste de l'écran refusait toujours, faute de recevoir les critères.
/// </summary>
internal sealed class EcrivainCreancesClientsDivers : IEcrivainEcran
{
    public string Procedure => "PROC_CREANCESCLI";
    public string Ecran => "Créances clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser", ParametreListe = "Liste à imprimer", Complete = "Liste complète", Adresses = "Avec adresse clients",
                          Articles = "Avec libellés articles", Montants = "Avec montants détaillés", Processus = "CREANCESCLI";

    internal const string CriteresIllisibles = "Les critères de la recherche ne se lisent pas : corrigez-les, puis relancez la recherche.";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des créances clients : RIG v2 n'a que « {Visualiser} ».");
        var liste = DemandeClotureeV2.Saisi(geste, ParametreListe) is { Length: > 0 } choisie ? choisie : Complete;
        if (liste is not (Complete or Adresses or Articles or Montants))
        {
            var inconnue = $"« {ParametreListe} » : « {liste} » n'est pas une liste de RIG v2.";
            return IssueGeste.Refuser(inconnue, [new ChampEnErreur(ParametreListe, inconnue)]);
        }
        var cochees = geste.Demande.Ids.ToHashSet(StringComparer.Ordinal);
        if (liste != Complete && cochees.Count == 0) return IssueGeste.Refuser(EcrivainRelancesFactures.AucuneFacture);
        if (CriteresListeFactures.Lire(new RechercheEcran(null, geste.Demande.Valeurs), geste.Maintenant) is not { } criteres) return IssueGeste.Refuser(CriteresIllisibles);

        var (impayees, seuil) = await LecteurRelancesFactures.ImpayeesAsync(geste.LireAsync, criteres, creances: true, ct);
        var imprimees = liste == Complete ? impayees : impayees.Where(i => cochees.Contains(LecteurRelancesFactures.CleLigne(i.Facture))).ToList();
        // « If rstRelFActImpay.EOF » (:1727) : sans ligne, RIG v2 n'ouvre pas l'état.
        if (imprimees.Count == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);

        var lignes = await EcrivainRelancesFactures.LignesListeAsync(geste, imprimees, avecArticles: liste == Articles, ct);
        var total = imprimees.Sum(i => i.RestantDu);
        var rompu = $"(Rompu : {seuil.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR"))})";
        var titre = criteres.ParNumero ? $"Etat des créances client divers {rompu}"
            : $"Etat des créances client divers entre le {FormeLigne.Date(criteres.Debut)} et le {FormeLigne.Date(criteres.Fin)} {rompu}";
        var rpt = liste == Montants ? "Expresso_RelFactImpayRecapMontants.rpt" : "Expresso_RelFactImpayRecap.rpt";
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat(Processus, titre, rpt, TableEtat.Requete(EcrivainRelancesFactures.ColonnesLettre, lignes), lignes.Count, total), "", ct);
        var cle = id.ToString(CultureInfo.InvariantCulture);
        var n = lignes.Count;
        return new IssueGeste.Fait($"{titre} : {n} facture{(n > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)} restant dû, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Etat = rpt, Liste = liste, Lignes = n, RestantDu = total })], [cle])
            { Editions = [edition] };
    }
}
