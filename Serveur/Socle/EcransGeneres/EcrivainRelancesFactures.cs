using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// ABAISSER LE NIVEAU DE RELANCE DES FACTURES COCHEES (PROC_FIMP, plan-0b5d53ce, lot 21, 04/12/2026). Lecteur : LecteurRelancesFactures.cs.
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, frmRelFacImp.frm, DecrementerNiveau (m_DecrementerNiveau, :1262-1325) : chaque facture
// cochée passe au niveau inférieur (1 -> 0, 2 -> 1, 3 -> 2, au-delà -> 3), puis l'UPDATE du niveau part par lot (m_MajNiveauLot,
// :1326-1331 : « update FACTURE set FACTU_NIVEAU_RELANCE = n where ... »). Le bouton « Abaisser le niveau de relance des factures
// sélectionnées » est le geste ; RIG v2 n'abaisse que depuis un niveau supérieur à 0 (menu contextuel, proc_fimp.md, « Abaisser le niveau »).
//
// ÉCRITURES : fac.Facture.NiveauRelance, seule colonne que le VB6 écrit pour cet écran. Dans la transaction du geste (EcrivainEcran.cs,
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
// PASSAGE EN PERTE, RÉÉDITION, HISTORIQUE, et l'avoir des frais à l'abaissement : lot 25 du plan-30d57fd7 (RIG v2 2026.6.6), plus bas.
// L'ENVOI PAR COURRIEL (985 relances sur 1 243 de RIG_DEV) : RelancesParCourriel.cs.
// NON REPRIS (nommés) : les listes imprimées de frmRelFacImp (liste totale, INPI, PE,
// récapitulatifs, montants).
// ============================================================

/// <summary>L'écrivain de la liste des factures impayées : ABAISSER le niveau de relance des factures cochées (Agir).</summary>
internal sealed class EcrivainRelancesFactures : IEcrivainEcran, IEcrivainRegle
{
    private bool _production;

    /// <summary>Le serveur est de production (Courriels:Production) : il écrit aux clients ; sinon, seule une adresse d'Amitel reçoit une relance par courriel.</summary>
    public void Regler(IConfiguration configuration) => _production = Courriels.OptionsCourriels.Lire(configuration).Production;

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
        Lettres => LettresAsync(geste, _production, ct),
        Perte => PerteAsync(geste, ct),
        Reediter => ReediterAsync(geste, ct),
        Historique => HistoriqueAsync(geste, ct),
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
        var annulees = new List<(int Id, string Facture, string Frais)>();
        foreach (var numero in bonnes)
        {
            var avant = niveaux[numero]!.Value;
            var apres = NiveauAbaisse(avant);
            var ecrites = await geste.EcrireAsync(
                "UPDATE fac.Facture SET NiveauRelance = @apres WHERE NumeroFacture = @n AND ISNULL(NiveauRelance, 0) = @avant",
                ct, new SqlParameter("@apres", apres), new SqlParameter("@n", numero), new SqlParameter("@avant", avant));
            // Sous verrou, la ligne est toujours là au niveau lu : une autre valeur annule le geste (rien n'est gardé à moitié).
            if (ecrites != 1)
                throw new InvalidOperationException($"Facture {numero} : niveau de relance modifié pendant l'abaissement ({ecrites} ligne(s) touchée(s)).");
            traces.Add(new TraceGeste("facture", $"la facture {numero}", numero, "a modifie", new { NiveauRelance = avant }, new { NiveauRelance = apres }));
            // Les relances retirées passent à « annulée » dans l'historique (HistoriqueRelances.Annuler, niveaux retirés).
            annulees.AddRange(await CampagneRelancesFactures.AnnulerAsync(geste, numero, avant, ct));
        }
        // Les frais de ces relances reçoivent un avoir (OPE_RESULTATS.cs, ProposerLAvoirDesFrais).
        var (avoirs, tracesAvoirs, arret) = await CampagneRelancesFactures.AvoirsDesFraisAsync(geste, annulees, ct);
        if (arret is not null) return IssueGeste.Refuser(arret);
        traces.AddRange(tracesAvoirs);

        var message = (bonnes.Count == 1
            ? $"Niveau de relance abaissé pour la facture {bonnes[0]}."
            : $"Niveau de relance abaissé pour {bonnes.Count} factures.")
            + (refus.Count > 0 ? $" {refus.Count} ligne{(refus.Count > 1 ? "s" : "")} en rouge : non abaissée{(refus.Count > 1 ? "s" : "")}." : "")
            + string.Concat(avoirs.Select(a => " " + a));
        var lignesAbaissees = lignes.Where(l => niveaux[NumeroDeLigne(l)] is > 0).ToArray();
        return new IssueGeste.Fait(message, [.. traces], lignesAbaissees) { Erreurs = [.. refus] };
    }

    // ============================================================
    // LES LETTRES DE RELANCE (« Lettres de relance », lot 40 du plan-0b5d53ce, « Expresso 2b », 09/12/2026).
    // SOURCE FAISANT FOI : frmRelFacImp.frm (RIG_Factu_Expresso), la case « Lettre(s) de relance » (ChkLettres) et « Imprimer » (cmdImprimer_Click
    // :1152-1198) : m_RemplirCrystal (:1332-1849) remplit ##RELFACTIMPAY d'une ligne par facture cochée, puis l'état Expresso_RelFactImpay.rpt
    // (:1785-1815) en imprime les lignes des niveaux « 1er », « 2ème », « 3ème » ; ensuite m_AugmenterNiveau (:1200-1260) passe chaque facture
    // cochée au niveau suivant (0 -> 1, 1 -> 2, 2 -> 3, au-delà 3 : UPDATE FACTURE SET FACTU_NIVEAU_RELANCE, m_MajNiveauLot :1326-1331).
    // CE QUE LA V3 ÉCRIT depuis le 01/01/2027 (lot 25 du plan-30d57fd7) : la campagne de RIG v2 2026.6.6, et non plus l'édition RELFACIMP du VB6 -- une demande
    // FIMP, la lettre et ses factures en PDF, les frais, l'historique, puis le niveau : voir CampagneRelancesFactures.cs et LettreRelanceFacture.cs.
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
    // :1630-1634) n'est pas calculé (NUM_EPAIEMENT vide). La ligne d'adresse est celle de fac.AdresseDeClient (RIG v2 la recompose d'ADRESSE_BASE :
    // toque, pré-adresse, boîte postale, CEDEX, :996-1000).
    // ============================================================

    /// <summary>Le geste des lettres : la case « Lettre(s) de relance » de RIG v2 et son « Imprimer ».</summary>
    internal const string Lettres = "Lettres de relance";

    /// <summary>Le paramètre du geste : le nombre maximum d'articles par lettre (cboMaxArticles, 1 à 7, 7 par défaut).</summary>
    internal const string ParametreArticles = "Articles par lettre";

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

    private static async Task<IssueGeste> LettresAsync(GesteEnCours geste, bool production, CancellationToken ct)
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

        if (!await CampagneRelancesFactures.VerrouAsync(geste, "relance", ct)) return IssueGeste.Refuser(CampagneRelancesFactures.CampagneEnCours);

        // Le modèle et l'expéditeur du courriel, avant toute écriture.
        var (modele, sansCourriel) = await CampagneRelancesFactures.ModeleCourrielAsync(geste, ct);
        if (sansCourriel is not null) return IssueGeste.Refuser(sansCourriel);

        var refus = new List<ChampEnErreur>();
        var lettres = await DuesAsync(geste, lignes, relance: true, refus, ct);
        void Refuser(FactureCochee f, string message) => refus.AddRange(f.Lignes.Select(l => IssueGeste.Ligne(l, message)));

        // Ce que porte chaque lettre, lu AVANT toute écriture : une lettre sur papier sans adresse n'est pas faite (ProducteurLettresEdition.cs).
        var contact = await ReglageAsync(geste, "EXPRESSO_LC_CONTACT", ct) ?? "N";
        var colonnesInstance = await EditionsV2.ColonnesAsync(geste, "pcol.Instance", ct);
        var aFaire = new List<(FactureCochee F, CampagneRelancesFactures.ARelancer R, string Nom, object?[] Ligne, CampagneRelancesFactures.Courriel? Courriel)>();
        foreach (var (f, du) in lettres)
        {
            var (_, nom, ligne) = await LigneLettreAsync(geste, f.Numero, f.Niveau, du, maxArticles, contact, colonnesInstance.Contains("NomCourant"), ct);
            var courriel = await CampagneRelancesFactures.CourrielAsync(geste, modele, f.IdClient, f.Numero, production, ct);
            if (courriel is null && LignesAdresse(ligne).Count == 0) { Refuser(f, SansAdresse); continue; }
            aFaire.Add((f, new CampagneRelancesFactures.ARelancer(f.Numero, f.Affaire, f.IdClient, f.Niveau, du), nom, ligne, courriel));
        }
        if (aFaire.Count == 0) return IssueGeste.Refuser(AucuneLettre, refus);

        // Les frais avant les lettres, qui les annoncent ; une facture dont les frais sont refusés ne part pas.
        var traces = new List<TraceGeste>();
        var frequence = await ReglageAsync(geste, "FIMP_FRAIS_RELANCE_FREQUENCE", ct);
        var titres = await CampagneRelancesFactures.TitresAsync(geste, frequence, ct);
        var parRelance = string.Equals(frequence, "RELANCE", StringComparison.OrdinalIgnoreCase);
        var envois = new List<(FactureCochee F, CampagneRelancesFactures.ARelancer R, string Nom, object?[] Ligne, CampagneRelancesFactures.Courriel? Courriel, List<CampagneRelancesFactures.Frais> Frais)>();
        foreach (var (f, r, nom, ligne, courriel) in aFaire)
        {
            var (frais, refusFrais, arret, trace) = await CampagneRelancesFactures.FraisAsync(geste, r, titres, parRelance, courriel is not null, ct);
            if (arret is not null) return IssueGeste.Refuser(arret, [.. f.Lignes.Select(l => IssueGeste.Ligne(l, arret)), .. refus]);
            if (refusFrais is not null) { Refuser(f, refusFrais); continue; }
            if (trace is not null) traces.Add(trace);
            envois.Add((f, r, nom, ligne, courriel, frais));
        }
        if (envois.Count == 0) return IssueGeste.Refuser(AucuneLettre, refus);

        // La demande de la campagne, puis pour chaque facture : la lettre, la facture impayée, les factures de frais ; l'historique et le niveau.
        var (idDemande, numeroDemande, refusDemande) = await EditionsV2.DemandeProcessusValideeAsync(geste, "FIMP", null, ct);
        if (numeroDemande is null) return IssueGeste.Refuser(refusDemande ?? "La demande de la relance n'a pas pu être écrite.");
        var joindre = await ReglageAsync(geste, "FIMP_JOINDRE_FACTURE", ct) == "O";
        var greffe = await GreffeEditions.PiedExpressoAsync(geste.Base, ct, geste.Transaction);
        var compte = await DemandesRcs.CompteAsync(geste, ct);
        var editions = new List<int>();
        var nonJointes = new List<string>();
        // Une campagne toute par courriel joint ses factures après les lettres ; sur papier, la lettre et ses factures s'impriment à la suite.
        var apresLesLettres = envois.TrueForAll(e => e.Courriel is not null);
        var aJoindre = new List<Func<Task>>();
        foreach (var (f, r, nom, ligne, courriel, frais) in envois)
        {
            object? V(string colonne) => ligne[Array.IndexOf(ColonnesLettre, colonne)];
            string T(string colonne) => Convert.ToString(V(colonne), CultureInfo.InvariantCulture) ?? "";
            var adresse = LignesAdresse(ligne);
            var pdf = LettreRelanceFacture.Pdf(new LettreRelanceFacture.Contenu(greffe, geste.Maintenant, r.NiveauAtteint, [nom, .. adresse], f.Numero,
                T("REFERENCES_CLIENT").Replace('\r', ' '), (DateTime)V("DATE_FACTURE")!, (decimal)V("TTC_FACTURE")!, r.RestantDu,
                [.. frais.Select(x => (x.Numero, x.Du))], [.. Enumerable.Range(1, 7).Select(n => T($"LIBELLE_ARTICLE{n}"))], T("ABREGE_CLIEN"), T("CORRESPONDANT")));
            var bloc = string.Join("|", [nom, .. adresse]);
            var destinataire = courriel is null && await DemandeClotureeV2.TableAsync(geste, "v2.INFO_DESTINATAIRE", ct)
                ? await GestesGestionCommerciale.DestinataireFactureAsync(geste, f.IdClient, geste.Maintenant, ct) : null;
            Task<int> Deposer(string libelle, string numeros, byte[] document)
                => courriel is null ? CampagneRelancesFactures.DeposerAsync(geste, idDemande, libelle, numeros, document, nom, bloc, destinataire, ct)
                    : CampagneRelancesFactures.DeposerCourrielAsync(geste, idDemande, libelle, numeros, document, courriel, ct);

            var lettre = await Deposer($"Lettre de {CampagneRelancesFactures.Ordinal(r.NiveauAtteint)} relance - facture {f.Numero}", f.Numero, pdf);
            editions.Add(lettre);
            var jointes = frais.Select(x => (x.Numero, Libelle: $"Frais de {CampagneRelancesFactures.Ordinal(x.Niveau)} relance {x.Numero}", Numeros: $"{f.Numero} {x.Numero}"));
            if (joindre) jointes = jointes.Prepend((f.Numero, $"Facture impayée {f.Numero}", f.Numero));
            async Task Joindre()
            {
                foreach (var (numero, libelle, numeros) in jointes)
                {
                    var (facture, manque) = await CampagneRelancesFactures.PdfFactureAsync(geste, numero, ct);
                    if (facture is not null) editions.Add(await Deposer(libelle, numeros, facture));
                    else nonJointes.Add($"{numero} ({manque?.TrimEnd('.')})");
                }
            }
            if (apresLesLettres) aJoindre.Add(Joindre);
            else await Joindre();

            await HistoriserAsync(geste, f, r.NiveauAtteint, numeroDemande, courriel, lettre, destinataire, frais.Find(x => x.DeCetteRelance)?.Numero, compte, ct);
            var ecrites = await geste.EcrireAsync(
                "UPDATE fac.Facture SET NiveauRelance = @apres WHERE NumeroFacture = @n AND ISNULL(NiveauRelance, 0) = @avant",
                ct, new SqlParameter("@apres", r.NiveauAtteint), new SqlParameter("@n", f.Numero), new SqlParameter("@avant", f.Niveau));
            if (ecrites != 1)
                throw new InvalidOperationException($"Facture {f.Numero} : niveau de relance modifié pendant la relance ({ecrites} ligne(s) touchée(s)).");
            traces.Add(new TraceGeste("facture", $"la facture {f.Numero}", f.Numero, "a modifie", new { NiveauRelance = f.Niveau },
                new { NiveauRelance = r.NiveauAtteint, RestantDu = r.RestantDu, Frais = frais.Select(x => x.Numero).ToArray(), Demande = numeroDemande }));
        }
        foreach (var joindreLesSiennes in aJoindre) await joindreLesSiennes();
        traces.Add(new TraceGeste("demande", $"la demande {numeroDemande}", numeroDemande, "a cree", null, new { Relance = envois.Count, Editions = editions.Count }));

        static string S(int n) => n > 1 ? "s" : "";
        var facturees = traces.Count(t => t.Famille == "facture" && t.Verbe == "a cree");
        var courriels = envois.Count(e => e.Courriel is not null);
        var message = $"{envois.Count} lettre{S(envois.Count)} de relance faite{S(envois.Count)} (demande {numeroDemande}) ; niveau de relance augmenté."
                    + (courriels > 0 ? $" {courriels} par courriel, prête{S(courriels)} à envoyer." : "")
                    + (facturees > 0 ? $" {facturees} facture{S(facturees)} de frais créée{S(facturees)}." : "")
                    + (nonJointes.Count > 0 ? $" Facture{S(nonJointes.Count)} non jointe{S(nonJointes.Count)} : {string.Join(", ", nonJointes)}." : "")
                    + (refus.Count > 0 ? $" {refus.Count} ligne{S(refus.Count)} en rouge : sans lettre." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. envois.SelectMany(e => e.F.Lignes)])
        {
            Editions = await EditionsPosees.LireAsync(geste, editions, ct),
            Erreurs = [.. refus],
        };
    }

    internal const string FraisReclamesParLOrigine = "Frais de relance : leur facture d'origine est encore due, sa lettre les réclame.";
    internal const string SansAdresse = "Le client n'a pas d'adresse : sa lettre ne peut pas partir. Complétez sa fiche, puis relancez.";
    internal const string SansSolde = "Cette facture n'a plus de reste dû : il n'y a rien à passer en perte.";

    /// <summary>Les lignes d'adresse de la lettre, sans les vides : la voie, le complément, « code postal ville ».</summary>
    private static List<string> LignesAdresse(object?[] ligne)
    {
        string T(string colonne) => (ligne[Array.IndexOf(ColonnesLettre, colonne)] as string ?? "").Trim();
        return [.. new[] { T("LIGNE_ADRESSE_CLIEN"), T("SUITE_ADRESSE_CLIEN"), $"{T("CODE_POSTAL_CLIEN")} {T("LOCALITE_POSTALE_CLIEN")}".Trim() }
            .SelectMany(l => l.Split(['\r', '\n', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))];
    }

    /// <summary>La relance dans l'historique (HistoriqueRelances.Enregistrer) : active, ses frais ; sous pli, son destinataire et aucune édition ; par courriel, l'adresse et la lettre.</summary>
    private static async Task HistoriserAsync(GesteEnCours geste, FactureCochee f, int niveau, string demande, CampagneRelancesFactures.Courriel? courriel,
        int lettre, int? destinataire, string? frais, int? compte, CancellationToken ct)
    {
        string? civilite = null, nom = null, prenom = null;
        await using (var r = await geste.LireAsync("SELECT Civilite, Nom, Prenom FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", f.IdClient)))
            if (await r.ReadAsync(ct))
            {
                string? T(string colonne) => FormeLigne.Texte(r, colonne).Trim() is { Length: > 0 } t ? t : null;
                (civilite, nom, prenom) = (T("Civilite"), T("Nom"), T("Prenom"));
            }
        await geste.InsererAsync("fac.RelanceFacture", "Id", new Dictionary<string, object?>
        {
            ["NumeroFacture"] = f.Numero, ["Niveau"] = (byte)niveau, ["Etat"] = "A", ["ModeEnvoi"] = courriel is null ? "P" : "C", ["Courriel"] = courriel?.Adresse, ["IdEdition"] = courriel is null ? null : lettre, ["RelanceeLe"] = geste.Maintenant, ["IdCompte"] = compte,
            ["NumeroDemande"] = demande, ["IdClient"] = f.IdClient, ["EstAutreDestinataire"] = false, ["IdDestinataire"] = destinataire,
            ["Civilite"] = civilite is { Length: > 8 } ? civilite[..8] : civilite, ["Nom"] = nom, ["Prenom"] = prenom, ["NumeroFactureFrais"] = frais,
        }, ct);
    }

    // ---- Passer en perte ou en profit (Metier/PassageEnPerte.cs). ----

    internal const string Perte = "Passer en perte", ParametrePerte = "Passage en perte ou profit";

    private static async Task<IssueGeste> PerteAsync(GesteEnCours geste, CancellationToken ct)
    {
        var lignes = geste.Demande.Ids;
        if (lignes.Length == 0) return IssueGeste.Refuser(AucuneFacture);
        // Le choix : celui de l'agent, sinon le réglage FIMP_MODE_PAIEMENT_PERTE, sinon le premier mode réglé (ChoixRetenu).
        var choix = (DemandeClotureeV2.Saisi(geste, ParametrePerte) is { Length: > 0 } saisi ? saisi : await ReglageAsync(geste, "FIMP_MODE_PAIEMENT_PERTE", ct) ?? "").ToUpperInvariant();
        if (choix.Length == 0) choix = await ReglageAsync(geste, "EXPRESSO_MODE_PAIEMENT_PERTE", ct) is null ? "PROFIT" : "PERTE";
        if (choix is not ("PERTE" or "PROFIT"))
            return IssueGeste.Refuser(new ChampEnErreur(ParametrePerte, $"« {ParametrePerte} » : perte ou profit, « {choix} » saisi."));
        if (await ReglageAsync(geste, $"EXPRESSO_MODE_PAIEMENT_{choix}", ct) is not { } mode)
            return IssueGeste.Refuser($"Le mode de paiement du passage en {choix.ToLowerInvariant()} n'est pas réglé (EXPRESSO_MODE_PAIEMENT_{choix}).");
        if (!await CampagneRelancesFactures.VerrouAsync(geste, "perte", ct)) return IssueGeste.Refuser("Un autre passage en perte est en cours sur ce greffe : attendez sa fin.");
        var refus = new List<ChampEnErreur>();
        var dues = await DuesAsync(geste, lignes, relance: false, refus, ct);
        // Le solde réel du couple doit couvrir ce qui est coché : sinon un règlement est arrivé depuis.
        foreach (var couple in dues.GroupBy(d => (d.Facture.Affaire, d.Facture.IdClient)).ToList())
            if (-await GestesGestionCommerciale.SoldeAsync(geste, couple.Key.Affaire, couple.Key.IdClient, ct) < couple.Sum(d => d.RestantDu))
                foreach (var d in couple)
                {
                    dues.Remove(d);
                    refus.AddRange(d.Facture.Lignes.Select(l => IssueGeste.Ligne(l, "Un règlement est arrivé sur cette affaire depuis la recherche : relancez la recherche.")));
                }
        if (dues.Count == 0) return IssueGeste.Refuser("Aucune facture n'est passée en perte : les lignes en rouge disent pourquoi.", refus);
        var (demande, refusDemande) = await DemandeClotureeV2.EcrireAsync(geste, "FIMP", "Passage en perte de factures impayées", dues[0].Facture.Affaire, ct, etat: "V");
        if (demande is null) return IssueGeste.Refuser(refusDemande ?? "La demande du passage en perte n'a pas pu être écrite.");
        var payeur = await EcrivainLettresChequesGroupees.IntituleGreffeAsync(geste, ct);
        var compte = await DemandesRcs.CompteAsync(geste, ct);
        var traces = new List<TraceGeste>();
        foreach (var (f, du) in dues)
        {
            int? arrivee = null;
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) d.IdArrivee FROM fac.Facture AS f JOIN rcs.Demande AS d ON d.NumeroDemande = f.NumeroDemande WHERE f.NumeroFacture = @n AND d.IdArrivee IS NOT NULL ORDER BY d.Id
                """, ct, new SqlParameter("@n", f.Numero)))
                if (await r.ReadAsync(ct)) arrivee = r.GetInt32(0);
            var encaissement = await GestesGestionCommerciale.InsererEncaissementAsync(geste, du, geste.Maintenant, mode, null, null, payeur, "Passage en perte automatique", arrivee, compte, ct);
            await GestesGestionCommerciale.InsererVentilationAsync(geste, encaissement, f.Affaire, f.IdClient, null, du, geste.Maintenant, ct);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {encaissement}", encaissement.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Geste = $"passage en {choix.ToLowerInvariant()}", Facture = f.Numero, f.Affaire, Montant = du, Mode = mode, Demande = demande.Numero }));
        }
        var total = CriteresConsultation.Euros(dues.Sum(d => d.RestantDu));
        return new IssueGeste.Fait($"{dues.Count} facture{(dues.Count > 1 ? "s" : "")} passée{(dues.Count > 1 ? "s" : "")} en {choix.ToLowerInvariant()} pour {total} (demande {demande.Numero})."
            + (refus.Count > 0 ? $" {refus.Count} ligne{(refus.Count > 1 ? "s" : "")} en rouge : inchangée{(refus.Count > 1 ? "s" : "")}." : ""),
            [.. traces], [.. dues.SelectMany(d => d.Facture.Lignes)]) { Erreurs = [.. refus] };
    }

    // ---- Rééditer la dernière relance, lire l'historique. ----

    internal const string Reediter = "Rééditer la relance", Historique = "Historique des relances";

    // fix-ok: cause mesurée (banc du 01/01/2027, « un geste ecrit sans trace au journal des gestes ») : une lecture rend aussi sa trace, « a ouvert ».
    private static TraceGeste Ouverture(GesteEnCours geste, string quoi)
    {
        var numeros = string.Join(", ", geste.Demande.Ids.Select(NumeroDeLigne).Distinct());
        return new TraceGeste("facture", $"{quoi} de {numeros}", NumeroDeLigne(geste.Demande.Ids[0]), "a ouvert", null, null);
    }

    private static async Task<IssueGeste> ReediterAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser(AucuneFacture);
        var documents = new List<int>();
        var refus = new List<ChampEnErreur>();
        foreach (var lignes in geste.Demande.Ids.GroupBy(NumeroDeLigne))
            if (await CampagneRelancesFactures.DocumentsAsync(geste, lignes.Key, ct) is { Count: > 0 } lus) documents.AddRange(lus);
            else refus.AddRange(lignes.Select(l => IssueGeste.Ligne(l, $"Aucune relance enregistrée à rééditer pour {lignes.Key}.")));
        if (documents.Count == 0) return IssueGeste.Refuser("Aucune relance à rééditer : les lignes en rouge disent pourquoi.", refus);
        return new IssueGeste.Fait($"{documents.Count} document{(documents.Count > 1 ? "s" : "")} de relance à ouvrir ou à imprimer.", [Ouverture(geste, "les documents de relance")], [.. geste.Demande.Ids])
        {
            Editions = await EditionsPosees.LireAsync(geste, documents, ct), Erreurs = [.. refus],
        };
    }

    private static async Task<IssueGeste> HistoriqueAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser(AucuneFacture);
        var phrases = new List<string>();
        foreach (var numero in geste.Demande.Ids.Select(NumeroDeLigne).Distinct())
        {
            var lues = await CampagneRelancesFactures.HistoriqueAsync(geste, numero, ct);
            phrases.Add(lues.Count == 0 ? $"Facture {numero} : aucune relance enregistrée." : $"Facture {numero} : {string.Join(" ; ", lues)}.");
        }
        return new IssueGeste.Fait(string.Join("\n", phrases), [Ouverture(geste, "l'historique des relances")], [.. geste.Demande.Ids]);
    }

    /// <summary>Les factures cochées qui restent dues, relues dans la transaction ; les autres sont en rouge dans <paramref name="refus"/>.</summary>
    /// <param name="relance">Vrai pour une lettre : une facture déjà relancée trois fois est refusée. Le passage en perte l'accepte.</param>
    private static async Task<List<(FactureCochee Facture, decimal RestantDu)>> DuesAsync(GesteEnCours geste, string[] lignes, bool relance, List<ChampEnErreur> refus,
        CancellationToken ct)
    {
        // Les factures cochées, une fois chacune (la première ligne qui la porte donne son affaire), dans l'ordre des lignes.
        var cochees = new List<FactureCochee>();
        foreach (var ligne in lignes)
        {
            var numero = NumeroDeLigne(ligne);
            if (cochees.FirstOrDefault(f => f.Numero == numero) is { } deja) { deja.Lignes.Add(ligne); continue; }
            await using var r = await geste.LireAsync($"""
                SELECT ISNULL(f.NiveauRelance, 0) AS Niveau, f.IdClient AS IdClient, d.IdAffaire AS Affaire
                FROM fac.Facture AS f WITH (UPDLOCK) JOIN fac.ClientNomme AS c ON c.Id = f.IdClient AND c.Type <> 'C'
                CROSS APPLY {LecteurRelancesFactures.DemandeRetenue("f.NumeroDemande")} AS d
                WHERE f.NumeroFacture = @n
                """, ct, new SqlParameter("@n", numero));
            if (!await r.ReadAsync(ct) || r["Affaire"] is DBNull) { cochees.Add(new FactureCochee(numero, 0, 0, -1, [ligne])); continue; }
            cochees.Add(new FactureCochee(numero, Convert.ToInt32(r["Affaire"], CultureInfo.InvariantCulture), Convert.ToInt32(r["IdClient"], CultureInfo.InvariantCulture),
                Convert.ToInt32(r["Niveau"], CultureInfo.InvariantCulture), [ligne]));
        }
        void Refuser(FactureCochee f, string message) => refus.AddRange(f.Lignes.Select(l => IssueGeste.Ligne(l, message)));
        var candidates = new List<FactureCochee>();
        foreach (var f in cochees)
            if (f.Niveau < 0) Refuser(f, FactureDisparue);
            else if (relance && f.Niveau >= 3) Refuser(f, TroisFois(f.Numero));
            else candidates.Add(f);

        // Le reste dû de chaque facture candidate, par l'imputation de la liste sur son couple (affaire / client) : un centime dû suffit.
        var restants = await RestantsDusAsync(geste, candidates.Select(f => f.Affaire).Distinct().ToArray(), ct);
        var dues = new List<(FactureCochee Facture, decimal RestantDu)>();
        foreach (var f in candidates)
            if (!restants.TryGetValue((f.Affaire, f.IdClient, f.Numero), out var du)) Refuser(f, relance ? FactureReglee : SansSolde);
            else if (relance && du.SuitSonOrigine) Refuser(f, FraisReclamesParLOrigine);
            else dues.Add((f, Math.Round(du.RestantDu, 2, MidpointRounding.AwayFromZero)));
        return dues;
    }

    /// <summary>Le reste dû de chaque facture impayée des couples des affaires <paramref name="affaires"/>, clé (affaire, client, numéro) : la
    /// requête et l'imputation de la liste (LecteurRelancesFactures.RequeteSql, ImputationRelances), dès un centime, sans plafond ni période.</summary>
    private static async Task<Dictionary<(int, int, string), FactureImpayee>> RestantsDusAsync(GesteEnCours geste, int[] affaires, CancellationToken ct)
    {
        var restants = new Dictionary<(int, int, string), FactureImpayee>();
        if (affaires.Length == 0) return restants;
        var marques = affaires.Select((_, i) => $"@a{i}").ToArray();
        List<FactureDuCouple> factures;
        await using (var r = await geste.LireAsync(LecteurRelancesFactures.RequeteSql($"({string.Join(", ", marques)})", creances: false), ct,
                         [.. affaires.Select((a, i) => new SqlParameter(marques[i], a))]))
            factures = await LecteurRelancesFactures.CouplesAsync(r, null, ct);
        foreach (var impayee in ImputationRelances.Imputer(factures, CriteresListeFactures.SeuilParNumero, 999999999m, _ => true))
            restants.TryAdd((impayee.Facture.Affaire, impayee.Facture.IdClient, impayee.Facture.Numero), impayee);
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
            SELECT f.DateFacture AS FACTU_DATE_CREATION, f.MontantTtc AS FACTU_MONTANT_TTC, f.IdCompte, ISNULL(f.NomFacturation, '') AS Designation,
                   ISNULL(f.LigneAdresse, '') AS LigneF, ISNULL(f.SuiteAdresse, '') AS SuiteF,
                   ISNULL(f.CodePostal, '') AS CpF, ISNULL(f.Localite, '') AS VilleF,
                   ISNULL(f.ReferenceClient, '') AS Refs, ISNULL(f.AttentionClient, '') AS AlAttention,
                   ISNULL(c.Abrege, '') AS Abrege, ISNULL(c.NumeroCompte, '') AS Compte, ISNULL(c.Civilite, '') AS Civilite, ISNULL(c.Nom, '') AS Nom,
                   ISNULL(c.Prenom, '') AS Prenom, ad.Id AS IdAdresse, ISNULL(ad.LigneAdresse, '') AS LigneA, ISNULL(ad.SuiteAdresse, '') AS SuiteA,
                   ISNULL(ad.CodePostal, '') AS CpA, ISNULL(ad.Localite, '') AS VilleA,
                   ag.Id AS IdAgent, ISNULL(ag.Civilite, '') AS CivAgent, ISNULL(ag.Nom, '') AS NomAgent, ISNULL(ag.Prenom, '') AS PrenomAgent,
                   CONVERT(bit, CASE WHEN f.IdCompte IS NOT NULL AND f.IdCompte = (SELECT TOP (1) m.Id FROM soc.Compte AS m
                       WHERE m.CompteWindows = 'Moulinette' ORDER BY m.Id) THEN 1 ELSE 0 END) AS Migration
            FROM fac.Facture AS f
            JOIN fac.ClientNomme AS c ON c.Id = f.IdClient
            OUTER APPLY (SELECT TOP (1) a.Id, a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite FROM fac.AdresseDeClient AS a
                         WHERE a.IdClient = c.Id ORDER BY a.ParDefaut DESC, a.Id) AS ad
            OUTER APPLY (SELECT TOP (1) k.Id, k.Civilite, k.Nom, k.Prenom FROM soc.Compte AS k WHERE k.Id = f.IdCompte ORDER BY k.Id) AS ag
            WHERE f.NumeroFacture = @n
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
            SELECT ISNULL(Libelle, '') AS Libelle, ISNULL(Commentaire, '') AS Commentaire, ISNULL(PrixUnitaire, 0) * ISNULL(Quantite, 0) AS HT,
                   ISNULL(MontantBodacc, 0) AS BODACC, ISNULL(MontantInpi, 0) AS INPI, ISNULL(MontantAutre, 0) AS Debours, IdAffaire AS ARTUT_ID_AFFRE
            FROM fac.LigneFacture WHERE NumeroFacture = @n ORDER BY Id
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
            await using var r = await geste.LireAsync("SELECT TOP (1) ISNULL(NomCourant, '') FROM pcol.Instance WHERE IdAffaire = @a ORDER BY Id",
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
        var avecInstance = (await EditionsV2.ColonnesAsync(geste, "pcol.Instance", ct)).Contains("NomCourant");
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
        await using var r = await geste.LireAsync("SELECT ISNULL(NiveauRelance, 0) FROM fac.Facture WITH (UPDLOCK) WHERE NumeroFacture = @n",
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
