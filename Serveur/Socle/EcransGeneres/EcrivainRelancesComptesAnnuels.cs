using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurRelancesComptesAnnuels;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Relances comptes annuels » (PROC_DCA_RELANCE) : « Valider » envoie la relance 1 des dossiers coches (lignes « A relancer »
/// d'Id « dossier:<id> ») et la relance SUIVANTE (2 ou 3) des diligences cochees dont la relance precedente est echue. Mode
/// d'emploi : EcrivainEcran.cs ; la liste et la regle « A relancer » : LecteurRelancesComptesAnnuels.cs. Plan « RIG v3 100 %
/// fonctionnel », lot 8, 26/11/2026.
///
/// SOURCE (ancien RIG) : le moteur de relance qui tourne, PROC_RSURV (SURVEILLANCES\PROC_RSURV\PROC_RSURV.cs), branche SDCA
/// d'une relance N >= 2 (Sauvegarder, l. 79-131), ses courriers (GenererLesEditionsRelance, l. 320-380) et la cloture de ses
/// demandes a la validation (l. 245-247) ; ses reglages par numero de relance dans NATURE_DILIGENCE_PARAM (nature SDCA,
/// processus RSURV). PROC_RDCA (la classe de la fiche proc_dca_relance.md, qui ne compile plus : LecteurRelancesComptesAnnuels)
/// donne le nom de la demande du lot (PROC_RDCA.cs:115-119).
///
/// CONTROLES, dans l'ordre, avant toute ecriture :
///   1. au plus 1500 relances a la fois (DoVerifier, PROC_RSURV.cs:53-57), au message de RIG v2 ;
///   2. chaque ligne cochee est un dossier dont des exercices sont dans la recherche de la relance 1, ou une diligence SDCA dont
///      la relance suivante est DUE (les regles du lecteur, relues dans la transaction). RIG v2 ne propose pas les autres (ses
///      requetes ne les selectionnent pas) : la V3 refuse, sans rien ecrire ;
///   3. la relance N n'existe pas deja sur la diligence : RIG v2 l'avertit au message cite (PROC_RSURV.cs:121-122) et ne la
///      cree pas ; la V3 refuse avec ce message, sans rien ecrire.
///
/// CE QUI S'ECRIT POUR LA RELANCE 1, par dossier coche (Sauvegarder, branche SDCA, NumRelance 1, l. 79-131) :
///   - rcs.Action : l'action SDCA du dossier -- la seule action SDCA d'etat « 2 » qu'il a deja (DossierRCS.
///     ActionsRcsSDCAEtat2, DossierRCS.cs:1635-1640), sinon une neuve (ActionRcs.CreateActionRcs, l. 91 : code processus « SDCA »,
///     arrivee du jour, numero RA1, etat info « 1 », etat « 2 ») ; la meme pour tous les exercices du dossier (« un autre exercice
///     du dossier peut deja avoir ete relance et on a donc deja pu creer l'action RCS SDCA », l. 88) ;
///   - v2.DILIGENCE_RCS : UNE diligence par exercice (DiligenceRcs.CreateDiligenceRcs("G", "SDCA", "NP", "1", "2"), l. 86) :
///     origine « G », motif « NP », en cours, etat relance « 2 » (l. 110), etat EDI « 1 » (l. 113) ; l'exercice la porte
///     (exer.CreerDiligence : EXRCC_ID_DLGRC) ;
///   - v2.RELANCE_RCS : sa relance 1 (l. 123-125) : auteur « 3 » (greffe, l. 93), intervenant « 1 », type = le reglage
///     TypeRelance, « S » sans reglage, date limite = aujourd'hui + DelaiRelance (« Mois=1 » dans RIG_DEV), non facturee ;
///   - rcs.Exercice : DateRelance = aujourd'hui, EtatDca = « 22 » (l. 128-129) ;
///   - rcs.Demande : la demande RSURV validee du dossier, « Relance 1 SDCA (clotures) : designation », portant l'action, parametres
///     LstIdExer, NumRelance=1, NatureDiligence, IdDiligenceRcs (la derniere diligence creee, l. 207-209) ; le courrier
///     (CodeParamEdition de la relance 1 : LOT2_RGDCA dans RIG_DEV), comme pour les relances suivantes ci-dessous.
///   Un exercice deja lie a une diligence (close, ou en cours sans relance) en recoit une neuve, et RIG v2 l'avertit (l. 82-85) :
///   la V3 ajoute son avertissement au message, au mot pres.
///
/// CE QUI S'ECRIT, par diligence (la relance N = son etat relance / 2 + 1) :
///   - v2.DILIGENCE_RCS : DLGRC_ETAT_RELANCE = N x 2 (l. 110) et DLGRC_ETAT_EDI « 1 » (eEtatRelance.AEnvoyer, l. 113 ;
///     EtatRelance.cs:4) ;
///   - v2.RELANCE_RCS : la relance N (DiligenceRcs.AddRelanceRcs, l. 124) : auteur « 4 » (juge RCS, l. 99), intervenant « 1 »
///     (l. 79), date du jour, type = le reglage TypeRelance de la relance N, « S » (lettre simple) sans reglage (l. 334-335),
///     date limite = aujourd'hui + le reglage DelaiRelance (« Jour=15 », « Mois=1 » : NatureDiligence.CalculDateLimiteRelance,
///     NatureDiligence.cs:233-249), sans limite sans reglage (l. 125), non facturee ;
///   - rcs.Exercice, pour chaque exercice a relancer de la diligence : DateRelance = aujourd'hui, EtatDca =
///     l'etat relance deux fois (« 44 », l. 128-129) ;
///   - rcs.Demande : une demande du dossier, numerotee DMD, processus RSURV, nommee « Relance N SDCA (clotures) : dossier »
///     (l. 344-345), fille de la demande du lot (DMND_ID_DMND_MERE, l. 348), ses parametres (LstIdExer, NumRelance,
///     NatureDiligence, IdDiligenceRcs : l. 130, 207-209, au format ListeParametre « cle=valeur;... »), validee (l. 246) ;
///     et UNE demande du lot, « Relance des DCA - n occurence(s) » (PROC_RDCA.cs:115-119), validee ;
///   - v2.DEMANDE_EDITION : le courrier de la relance, si le reglage CodeParamEdition de la relance N designe un parametre
///     d'edition (v2.PARAMETRE_EDITION) -- sans lui, RIG v2 ne cree aucun courrier (l. 365) : la V3 non plus, et le dit. Les
///     valeurs de DemandeEdition.CreateDemandeEdition (DemandeEdition.cs) et CreateDemandeEditionByParametreGeneration :
///     phase « C » (a generer), papier NORMAL, media IMPR, un exemplaire, libelle = celui du parametre + « SDCA » (l. 366),
///     recto-verso et affichage avant impression du parametre, file d'impression (reglage FileImpression), destinataire = le
///     dossier. Le courrier lui-meme (le document Word) n'est pas produit : la file d'edition le generera.
/// Traces : famille « dossier », « a modifie », la relance avant et apres.
///
/// La demande du dossier porte l'action RCS de la diligence (trt.Dmnd.AddActionRcs, l. 115 : DMND_ID_ACTRC).
/// LE DESTINATAIRE DU COURRIER (lot 5 du plan-0b5d53ce, 03/12/2026 ; GenererLesEditionsRelance, PROC_RSURV.cs:372-405 :
/// RelancesRsurv.DestinataireAsync) : l'adresse de l'etablissement referent du dossier, la designation du premier representant legal
/// personne physique a la meme adresse ajoutee a la ligne suivante, et le premier dirigeant a son adresse quand le reglage
/// DestinataireRelance vaut « D » (RIG_DEV : « S » pour la relance 2 SDCA).
/// LA LISTE DES DOSSIERS RELANCES (lot 5 du plan-0b5d53ce ; CreateDemandeEditionListeDossierRcs, PROC_RSURV.cs:466-500 ;
/// RelancesRsurv.ListeDossiersAsync) : une par numero de relance, sur la demande du lot -- une demande d'edition FUSION_ASPOSE et son flux
/// XML dans la GED, que le service des editions de RIG v2 fusionne (reglages EditionListAspose et CodeParamEditionListAspose de la nature).
/// L'ARRIVEE, LA CATEGORIE ET LA LIGNE DU RAPPORT GENERAL que Demande.CreateDemande cree avec chaque demande (Demande.cs:476-517), pour
/// l'ecran de recherche des demandes de RIG v2 : la demande de chaque relance et celle du lot les recoivent (RelancesRsurv.DemandeAsync ->
/// CreationV2.EnregistrerDemandeAsync, ajoute au socle par le lot 5 du plan-0b5d53ce, 03/12/2026 ; ligne close « V »).
/// </summary>
internal sealed class EcrivainRelancesComptesAnnuels : IEcrivainEcran
{
    public string Procedure => "PROC_DCA_RELANCE";
    public string Ecran => "Relances comptes annuels";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le groupe du lot quand la relance vient de PROC_RSURV (« Relances du groupe Surveillances Président - n occurence(s) », PROC_RSURV.cs, fin de Sauvegarder) ;
    /// null : l'ecran PROC_RDCA, « Relance des DCA - n occurence(s) ».</summary>
    internal string? GroupeDuLot { get; init; }

    /// <summary>Les exercices que la liste de PROC_RSURV propose (ses criteres : les trois derniers exercices dans RIG_DEV) : la relance 1 s'y tient, elle n'en relance pas de plus
    /// anciens ; null : les exercices de la recherche de cet ecran.</summary>
    internal IReadOnlyCollection<int>? ExercicesDeLaListe { get; init; }

    /// <summary>Le refus de volume de RIG v2 (PROC_RSURV.cs:55-56), au mot pres.</summary>
    internal const int RelancesMax = 1500;
    internal const string MessageVolume = "Vous ne pouvez sélectionner que 1500 relances simultanéments";

    // La diligence cochee, son dossier et sa relance due (la regle du lecteur) ; une diligence passee a l'injonction en est
    // exclue, comme de la liste.
    private const string Diligence = $"""
        SELECT g.Id, g.EtatRelance, g.IdActionRcs, s.Id AS IdDossier, s.NumeroGestion, s.Siren, e.Civilite, e.Denomination,
               {RelanceDueSql} AS RelanceDue
        FROM rcs.Diligence AS g
        JOIN rcs.Action AS a ON a.Id = g.IdActionRcs
        JOIN rcs.Dossier AS s ON s.Id = a.IdDossier
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        WHERE g.Id = @id AND g.NatureDiligence = 'SDCA'
          AND NOT EXISTS (SELECT 1 FROM rcs.Relance AS i WHERE i.IdDiligence = g.Id
                          AND i.TypeRelance = 'IDCA' AND i.IdInstance IS NOT NULL)
        """;

    // Les exercices a relancer de la diligence (la regle du lecteur).
    private const string Exercices = $"""
        SELECT xd.Id AS EXRCC_ID_EXRCC, xd.DateCloture AS EXRCC_DATE_CLOTURE, xd.DateLimiteDepot AS EXRCC_LIMITE_DEPOT
        FROM rcs.Exercice AS xd JOIN rcs.Diligence AS g ON g.Id = xd.IdDiligence
        JOIN rcs.Dossier AS s ON s.Id = xd.IdDossier
        WHERE g.Id = @id AND {ExerciceARelancerSql}
        ORDER BY xd.DateCloture, xd.Id
        """;

    private const string RelanceExistante = "SELECT COUNT(*) FROM rcs.Relance WHERE IdDiligence = @id AND NumeroOrdre = @num";

    // Le dossier coche pour la relance 1, et ses exercices dans la recherche de la relance 1 (la regle du lecteur).
    private const string DossierRelance1 = """
        SELECT s.Id, s.NumeroGestion, s.Siren, e.Civilite, e.Denomination
        FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        WHERE s.Id = @id
        """;

    private const string ExercicesRelance1 = $"""
        SELECT xd.Id AS EXRCC_ID_EXRCC, xd.DateCloture AS EXRCC_DATE_CLOTURE, xd.IdDiligence AS EXRCC_ID_DLGRC, xd.DateLimiteDepot AS EXRCC_LIMITE_DEPOT
        FROM rcs.Exercice AS xd JOIN rcs.Dossier AS s ON s.Id = xd.IdDossier
        WHERE s.Id = @id AND {ExerciceRelance1Sql}
        ORDER BY xd.DateCloture, xd.Id
        """;

    // L'action SDCA d'etat « 2 » du dossier, s'il n'en a qu'une (DossierRCS.ActionsRcsSDCAEtat2, DossierRCS.cs:1635-1640).
    private const string ActionSdca = """
        SELECT MIN(a.Id) AS Id, COUNT(*) AS Nombre FROM rcs.Action AS a
        WHERE a.IdDossier = @id AND a.CodeProcessus = 'SDCA' AND a.EtatAction = '2'
        """;

    /// <summary>Un dossier coche pour la relance 1 : son nom a l'ecran, la designation de RIG v2, ses exercices trouves.</summary>
    private sealed record DossierR1(int IdDossier, string NumeroGestion, string Nom, string Designation,
                                    List<(int Id, DateTime Cloture, int? Diligence)> Exercices);

    // Nom : la ligne de l'ecran (designation et SIREN) ; Designation : celle de RIG v2, civilite et denomination
    // (DossierRCS.DesignationShortAvecCivilite), dans le nom de la demande et le destinataire du courrier.
    private sealed record Ligne(int Id, string EtatRelance, int IdAction, int IdDossier, string NumeroGestion, string Nom, string Designation, int Relance);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser("Aucune relance cochée : rien n'est relancé.");
        // 1. Le volume (DoVerifier).
        if (ids.Length > RelancesMax) return IssueGeste.Refuser(MessageVolume);
        var jour = geste.Maintenant.Date;
        // Les criteres de la recherche (CriteresRelance, les Parametres de l'ecran) : la relance relit les exercices trouves AVEC eux ; une
        // saisie fautive passe en rouge sur son champ (OPE_EXERCICES.DoVerifier, CriteresRechercheSurveillance.TestOpeExercice).
        var erreursCriteres = CriteresRelance.Erreurs(geste.Demande.Valeurs).Select(e => new ChampEnErreur(e.Champ, e.Message)).ToArray();
        if (erreursCriteres.Length > 0) return IssueGeste.Refuser(erreursCriteres);
        var criteres = CriteresRelance.Lire(geste.Demande.Valeurs);
        SqlParameter[] Recherche() => [Jour(jour), .. criteres.Parametres()];

        // 2. et 3. Chaque ligne : un dossier de la relance 1, ou une diligence dont la relance est due et pas deja faite.
        var lignes = new List<(Ligne L, List<(int Id, DateTime Cloture)> Exercices)>();
        var dossiers = new List<DossierR1>();
        // La liste des dossiers relances (PROC_RSURV._AjouterLigneListeEditee, l. 289-317) : la denomination du dossier, et la limite de
        // depot de chaque exercice relance.
        var denominations = new Dictionary<int, string>();
        var limites = new Dictionary<int, DateTime?>();
        // Chaque ligne cochee qui ne se relance pas passe en rouge avec son motif (IssueGeste.Ligne, exigence 3 du plan-0b5d53ce) ; une
        // seule suffit a ce que RIEN ne soit relance (DoVerifier s'arrete avant le traitement).
        var fautives = new List<ChampEnErreur>();
        void Rouge(string id, string message) => fautives.Add(IssueGeste.Ligne(id, message));
        foreach (var id in ids)
        {
            if (id.StartsWith(PrefixeDossier, StringComparison.Ordinal))
            {
                if (!int.TryParse(id[PrefixeDossier.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var idDossier))
                {
                    Rouge(id, $"Relance introuvable dans la base du greffe ({id}).");
                    continue;
                }
                DossierR1? d = null;
                await using (var r = await geste.LireAsync(DossierRelance1, ct, new SqlParameter("@id", idDossier)))
                    if (await r.ReadAsync(ct))
                        {
                        d = new DossierR1(idDossier, FormeLigne.Texte(r, "NumeroGestion"), FormeRelance.NomDossier(r),
                                          string.Join(' ', new[] { FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Denomination") }.Where(x => x.Length > 0)), []);
                        denominations[idDossier] = FormeLigne.Texte(r, "Denomination");
                    }
                if (d is null)
                {
                    Rouge(id, $"Relance introuvable dans la base du greffe ({id}).");
                    continue;
                }
                await using (var r = await geste.LireAsync(ExercicesDeLaListe is { } proposes ? $"SELECT * FROM ({ExercicesRelance1.Replace("ORDER BY xd.DateCloture, xd.Id", "", StringComparison.Ordinal)}) AS l WHERE l.EXRCC_ID_EXRCC IN ({string.Join(",", proposes.DefaultIfEmpty(0))}) ORDER BY l.EXRCC_DATE_CLOTURE, l.EXRCC_ID_EXRCC" : ExercicesRelance1, ct, [new SqlParameter("@id", idDossier), .. Recherche()]))
                    while (await r.ReadAsync(ct))
                    {
                        d.Exercices.Add(((int)r["EXRCC_ID_EXRCC"], (DateTime)r["EXRCC_DATE_CLOTURE"], r["EXRCC_ID_DLGRC"] is int g ? g : null));
                        limites[(int)r["EXRCC_ID_EXRCC"]] = FormeLigne.DateDe(r, "EXRCC_LIMITE_DEPOT");
                    }
                if (d.Exercices.Count == 0)
                    Rouge(id, $"{d.Nom} : aucune relance n'est due (aucun exercice du dossier n'est dans la recherche de la relance 1).");
                else dossiers.Add(d);
                continue;
            }
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var idDiligence))
            {
                Rouge(id, $"Relance introuvable dans la base du greffe ({id}).");
                continue;
            }
            Ligne? l = null;
            await using (var r = await geste.LireAsync(Diligence, ct, [new SqlParameter("@id", idDiligence), .. Recherche()]))
                if (await r.ReadAsync(ct))
                {
                    denominations[(int)r["IdDossier"]] = FormeLigne.Texte(r, "Denomination");
                    l = new Ligne(idDiligence, FormeLigne.Texte(r, "EtatRelance"), (int)r["IdActionRcs"], (int)r["IdDossier"],
                                  FormeLigne.Texte(r, "NumeroGestion"), FormeRelance.NomDossier(r),
                                  string.Join(' ', new[] { FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Denomination") }.Where(x => x.Length > 0)),
                                  r["RelanceDue"] is int n ? n : 0);
                }
            if (l is null)
            {
                Rouge(id, $"Relance introuvable dans la base du greffe ({id}).");
                continue;
            }
            if (l.Relance == 0)
            {
                Rouge(id, $"{l.Nom} : aucune relance n'est due (la relance précédente n'est pas échue, ou la diligence est close).");
                continue;
            }
            var exercices = new List<(int, DateTime)>();
            await using (var r = await geste.LireAsync(Exercices, ct, [new SqlParameter("@id", idDiligence), .. Recherche()]))
                while (await r.ReadAsync(ct))
                {
                    exercices.Add(((int)r["EXRCC_ID_EXRCC"], (DateTime)r["EXRCC_DATE_CLOTURE"]));
                    limites[(int)r["EXRCC_ID_EXRCC"]] = FormeLigne.DateDe(r, "EXRCC_LIMITE_DEPOT");
                }
            if (Convert.ToInt32(await RelancesRsurv.Scalaire(geste, RelanceExistante, ct, new SqlParameter("@id", idDiligence), new SqlParameter("@num", l.Relance)),
                                CultureInfo.InvariantCulture) > 0)
            {
                Rouge(id, $"L'exercice {FormeLigne.Date(exercices.FirstOrDefault().Item2)} du dossier {l.NumeroGestion} est déjà lié à une relance {l.Relance}.");
                continue;
            }
            lignes.Add((l, exercices));
        }
        if (fautives.Count > 0) return IssueGeste.Refuser([.. fautives]);

        // La demande du lot (PROC_RDCA.cs:115-119), validee avec ses filles (PROC_RSURV.cs:245-247).
        var lot = await RelancesRsurv.DemandeAsync(geste, null, $"{(GroupeDuLot is null ? "Relance des DCA" : $"Relances du groupe {GroupeDuLot}")} - {lignes.Count + dossiers.Count} occurence(s)", null, null, null, null, ct);
        if (lot.Refus is not null) return IssueGeste.Refuser(lot.Refus);

        var traces = new List<TraceGeste>();
        var courriers = new List<string>();
        var faites = new List<int>();
        var idsFaits = new List<string>();
        var avertissements = new List<string>();

        // La relance 1 des dossiers coches (PROC_RSURV.cs:79-131, NumRelance 1).
        if (dossiers.Count > 0)
        {
            var reglages1 = await RelancesRsurv.ReglagesAsync(geste, "SDCA", 1, ct);
            var limite1 = RelancesRsurv.Limite(reglages1.Delai, jour);
            foreach (var d in dossiers)
            {
                int action;
                var (actionExistante, nombre) = (0, 0);
                await using (var r = await geste.LireAsync(ActionSdca, ct, new SqlParameter("@id", d.IdDossier)))
                    if (await r.ReadAsync(ct)) (actionExistante, nombre) = (r["Id"] is int a ? a : 0, (int)r["Nombre"]);
                string? arrivee = null;
                if (nombre == 1) action = actionExistante;
                else
                {
                    var (numero, refusArrivee) = await CreationV2.NumeroAsync(geste, "RA1", jour.Year, ct);
                    if (numero is null) return IssueGeste.Refuser(refusArrivee!);
                    arrivee = numero;
                    action = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
                    {
                        ["IdDossier"] = d.IdDossier, ["NumeroArrivee"] = numero, ["DateArrivee"] = jour, ["CodeProcessus"] = "SDCA",
                        ["EtatAction"] = "2",
                    }, ct);
                }
                var derniere = 0;
                foreach (var (idExercice, cloture, diligenceAvant) in d.Exercices)
                {
                    if (diligenceAvant is not null)
                        avertissements.Add($"L'exercice {FormeLigne.Date(cloture)} du dossier {d.NumeroGestion} est déjà lié à une diligence.");
                    derniere = await geste.InsererAsync("rcs.Diligence", "Id", new Dictionary<string, object?>
                    {
                        ["IdActionRcs"] = action, ["OrigineInformation"] = "G", ["NatureDiligence"] = "SDCA", ["MotifDiligence"] = "NP",
                        ["EtatDiligence"] = "1", ["EtatRelance"] = "2", ["EtatEdi"] = "1",
                    }, ct);
                    await geste.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
                    {
                        ["IdDiligence"] = derniere, ["NumeroOrdre"] = (short)1, ["Auteur"] = "3", ["Intervenant"] = "1",
                        ["DateRelance"] = jour, ["TypeRelance"] = reglages1.Type, ["DateLimite"] = limite1, ["EstFacturee"] = false,
                    }, ct);
                    await geste.EcrireAsync("""
                        UPDATE rcs.Exercice SET IdDiligence = @dlg, DateRelance = @jour, EtatDca = '22' WHERE Id = @id
                        """, ct, new SqlParameter("@dlg", derniere), new SqlParameter("@jour", jour), new SqlParameter("@id", idExercice));
                    idsFaits.Add(derniere.ToString(CultureInfo.InvariantCulture));
                }
                var clotures = $" ({string.Join(",", d.Exercices.Select(x => FormeLigne.Date(x.Cloture)))})";
                var parametres = $"LstIdExer={string.Concat(d.Exercices.Select(x => x.Id.ToString(CultureInfo.InvariantCulture) + ","))};"
                               + $"NumRelance=1;NatureDiligence=SDCA;IdDiligenceRcs={derniere}";
                var designation1 = (await FormaliteOfficeV2.DossierAsync(geste, d.IdDossier, ct))?.AvecCivilite ?? d.Designation;
                var fille = await RelancesRsurv.DemandeAsync(geste, d.IdDossier, $"Relance 1 SDCA{clotures} : {designation1}", d.NumeroGestion, lot.Id,
                                                             parametres, action, ct);
                if (fille.Refus is not null) return IssueGeste.Refuser(fille.Refus);
                var destinataire1 = await RelancesRsurv.DestinataireAsync(geste, d.IdDossier, designation1, reglages1.Destinataire, ct);
                var courrier = await RelancesRsurv.CourrierAsync(geste, fille.Id!.Value, d.IdDossier, destinataire1.Designation, "SDCA", reglages1, ct,
                                                                 destinataire1.Bloc);
                if (courrier is not null) courriers.Add(courrier);
                faites.Add(1);
                traces.Add(new TraceGeste("dossier", $"le dossier {d.NumeroGestion}", d.IdDossier.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new Dictionary<string, string>
                    {
                        ["Relance"] = $"relance 1 du {FormeLigne.Date(jour)}{(limite1 is { } l1 ? $", limite {FormeLigne.Date(l1)}" : "")}",
                        ["Exercices"] = string.Join(", ", d.Exercices.Select(x => FormeLigne.Date(x.Cloture))),
                        ["Action"] = arrivee is null ? $"action SDCA {action} reprise" : $"arrivée {arrivee}", ["Demande"] = fille.Numero!,
                        ["Courrier"] = courrier ?? "aucun : pas de paramètre d'édition",
                    }));
            }
        }

        foreach (var (l, exercices) in lignes)
        {
            var reglages = await RelancesRsurv.ReglagesAsync(geste, "SDCA", l.Relance, ct);
            var etatRelance = (l.Relance * 2).ToString(CultureInfo.InvariantCulture);
            var limite = RelancesRsurv.Limite(reglages.Delai, jour);

            await geste.EcrireAsync("UPDATE rcs.Diligence SET EtatRelance = @etat, EtatEdi = '1' WHERE Id = @id", ct,
                new SqlParameter("@etat", etatRelance), new SqlParameter("@id", l.Id));
            await geste.InsererAsync("rcs.Relance", "Id", new Dictionary<string, object?>
            {
                ["IdDiligence"] = l.Id, ["NumeroOrdre"] = (short)l.Relance, ["Auteur"] = "4", ["Intervenant"] = "1",
                ["DateRelance"] = jour, ["TypeRelance"] = reglages.Type, ["DateLimite"] = limite, ["EstFacturee"] = false,
            }, ct);
            foreach (var (idExercice, _) in exercices)
                await geste.EcrireAsync("UPDATE rcs.Exercice SET DateRelance = @jour, EtatDca = @etatDca WHERE Id = @id", ct,
                    new SqlParameter("@jour", jour), new SqlParameter("@etatDca", etatRelance + etatRelance), new SqlParameter("@id", idExercice));

            var clotures = exercices.Count == 0 ? "" : $" ({string.Join(",", exercices.Select(x => FormeLigne.Date(x.Cloture)))})";
            var parametres = $"LstIdExer={string.Concat(exercices.Select(x => x.Id.ToString(CultureInfo.InvariantCulture) + ","))};"
                           + $"NumRelance={l.Relance};NatureDiligence=SDCA;IdDiligenceRcs={l.Id}";
            var designation = (await FormaliteOfficeV2.DossierAsync(geste, l.IdDossier, ct))?.AvecCivilite ?? l.Designation;
            var fille = await RelancesRsurv.DemandeAsync(geste, l.IdDossier, $"Relance {l.Relance} SDCA{clotures} : {designation}", l.NumeroGestion, lot.Id,
                parametres, l.IdAction, ct);
            if (fille.Refus is not null) return IssueGeste.Refuser(fille.Refus);

            var destinataire = await RelancesRsurv.DestinataireAsync(geste, l.IdDossier, designation, reglages.Destinataire, ct);
            var courrier = await RelancesRsurv.CourrierAsync(geste, fille.Id!.Value, l.IdDossier, destinataire.Designation, "SDCA", reglages, ct,
                                                             destinataire.Bloc);
            if (courrier is not null) courriers.Add(courrier);
            traces.Add(new TraceGeste("dossier", $"le dossier {l.NumeroGestion}", l.IdDossier.ToString(CultureInfo.InvariantCulture), "a modifie",
                new Dictionary<string, string> { ["Relance"] = $"relance {l.Relance - 1} échue", ["Etat relance"] = l.EtatRelance },
                new Dictionary<string, string>
                {
                    ["Relance"] = $"relance {l.Relance} du {FormeLigne.Date(jour)}{(limite is { } d ? $", limite {FormeLigne.Date(d)}" : "")}",
                    ["Etat relance"] = etatRelance, ["Demande"] = fille.Numero!, ["Courrier"] = courrier ?? "aucun : pas de paramètre d'édition",
                }));
        }

        faites.AddRange(lignes.Select(x => x.L.Relance));
        idsFaits.AddRange(lignes.Select(x => x.L.Id.ToString(CultureInfo.InvariantCulture)));

        // La liste des dossiers relances, une par numero de relance (CreateDemandeEditionListeDossierRcs, PROC_RSURV.cs:466-500), sur
        // la demande du lot : un exercice par ligne, dans l'ordre de la relance.
        var listes = new List<string>();
        var parRelance = dossiers.SelectMany(d => d.Exercices.Select(x => (Relance: 1, d.IdDossier, d.NumeroGestion, x.Id, x.Cloture)))
            .Concat(lignes.SelectMany(l => l.Exercices.Select(x => (l.L.Relance, l.L.IdDossier, l.L.NumeroGestion, x.Id, x.Cloture))))
            .GroupBy(x => x.Relance).OrderBy(g => g.Key);
        foreach (var g in parRelance)
        {
            var (liste, refusListe) = await RelancesRsurv.ListeDossiersAsync(geste, lot.Id!.Value, lot.Numero!, "SDCA", g.Key,
                [.. g.Select(x => new RelancesRsurv.LigneListe(x.NumeroGestion.Trim(), denominations.GetValueOrDefault(x.IdDossier, ""),
                                                               x.Cloture, limites.GetValueOrDefault(x.Id)))], ct);
            if (refusListe is not null) return IssueGeste.Refuser(refusListe);
            if (liste is not null) listes.Add(liste);
        }
        var message = Message(faites, courriers) + (listes.Count == 0 ? "" : $" Liste des dossiers relancés : {string.Join(", ", listes)}.");
        return IssueGeste.Ecrit(avertissements.Count == 0 ? message : $"{message} {string.Join(" ", avertissements)}", [.. idsFaits], [.. traces]);
    }

    /// <summary>« Relances 2 et 3 faites pour 2 dossiers : 2 courriers « … », « … » en file d'édition. »</summary>
    internal static string Message(IEnumerable<int> relances, IReadOnlyCollection<string> courriers)
    {
        var faites = relances.ToList();
        var numeros = faites.Distinct().Order().Select(x => x.ToString(CultureInfo.InvariantCulture)).ToList();
        var quoi = numeros.Count == 1 ? $"Relance {numeros[0]} faite" : $"Relances {string.Join(", ", numeros[..^1])} et {numeros[^1]} faites";
        var n = faites.Count;
        return $"{quoi} pour {n} dossier{(n > 1 ? "s" : "")} : {RelancesRsurv.Courriers(courriers)}";
    }

    private static SqlParameter Jour(DateTime jour) => new("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = jour };
}
