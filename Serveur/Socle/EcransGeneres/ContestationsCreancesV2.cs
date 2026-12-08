using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA CONTESTATION ET LE DEFAUT DE REPONSE D'UNE CREANCE, COMME RIG v2 (plan-0b5d53ce, lot 27).
/// SOURCE (ancien RIG) : IntegrationCreances.GenereCreances (D:\RigApplication\Source\RIG\DLL\Processus\PROC_INTEGCREANCE\INTCREA\1 Integration
/// des Creances Transitoires\IntegrationCreances.cs) : l'affaire « Intégration auto de créances » suffixee « (contestation) » ou « (défaut de
/// réponse) » (:95-104), la demande INTCREA nommee « Contestation créance » / « Défaut de réponse » (:121-139), l'instance numerotee (:191-236 :
/// code affaire du reglage, numero de role et de repertoire JGAFF, INSTN_ID_CRTRA, PRCLL), ses dates et son code d'acte (:237-264), ses parties
/// (:268-310), l'appel au cabinet, heure = CRTRA_HEURE_CONVOC (:313-323), la decision du defaut (:326-413), les evenements (:416-455), puis les
/// mots directeurs (OPE_CREANCES_CONTESTATION.cs:604-610). Les controles d'avant validation : OPE_CREANCES_CONTESTATION.cs:366-476 et :479-504.
/// LES ARTICLES DE LA FACTURE (contestation seulement) : OPE_CREANCES_CONTESTATION.cs:550-585 (ceux de l'evenement du debiteur, puis ceux de
/// chaque evenement des creanciers).
/// CE QUI S'ECRIT (les memes tables v2.*, dans la transaction du geste) : une demande INTCREA validee par l'integration, son affaire, l'instance
/// (qualifications de RIG_DEV : K/7 pour KCC7, CJC/PS pour le defaut, comme ParametrageCreance.cs:390-425), ses parties (demandeur : mandataire,
/// adresse, references ; defendeur : le debiteur de la PC, son adresse, son representant), l'appel au cabinet (APPAF_ETAT_RETOUR « A » a la
/// creation, AppelAffaire.cs:684), les evenements (2CONCECDEB du debiteur puis 2CONCEC des creanciers ; defaut : ceux du code affaire) avec leur
/// texte (TexteSurvenu, comme DepotsPcV2), leurs editions (socle du lot 20, EditionsEvenement.CreerAsync), la facture des articles (contestation),
/// la decision du defaut (ordonnance du juge-commissaire de non-reponse : rejet total ou partiel selon les montants, juge, greffier, date prevue),
/// les mots directeurs, et la transitoire integree (audience saisie : CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT,
/// CRTRA_LIEU_CONTEST_CREANCE ; CRTRA_ETAT_CREANCE pour le defaut).
/// LA CONVOCATION (EVNPR_TEXTE_CONVOC) est posee par le socle (EvenementsProcedureV2.SurvenuAsync) : le modele du code, recopie tel quel
/// (EvenementProcedure.Sauve, :2227-2234). Sa salle est dans ce modele, pas celle du lieu de la creance (RIG_DEV : evenement 1716403 « salle
/// d'audience 01 … Grenoble » pour la transitoire 217409 dont le lieu est « salle d'audience n°7 »).
/// NON REPRIS (nomme, pas ecrit) : les qualifications du code affaire absentes du banc (R_CODEAFFAIR_QUALIF_*, valeurs K/7 et CJC/PS de RIG v2 par defaut) ; le contrôle des
/// adresses des dirigeants de la PC (OPE_CREANCES_CONTESTATION.cs:409-416).
/// LA FACTURE AVEC ARTICLES (lignes 336-347, refus rouge « Client de la facture » sans client de PC) : prouvee au banc, sur le code affaire KCC8
/// (son evenement 2CONCEC8 porte l'article 26-2 : facture de 1,24 EUR TTC au client de la PC). KCC7 (2CONCEC, sans article) reste sans facture, comme 497611.
/// LA SAISIE D'AUDIENCE PAR CREANCE : le geste « Saisir l'audience » de la File (Pont/EcransGeneres/Facturer.cs) ecrit cabinet, heure, classement et lieu
/// sur chaque contestation cochee (SaisirAudienceAsync) ; l'integration les lit sur la creance (PreparerAsync). Une creance sans audience : ligne rouge.
/// Juge, greffier et date prevue du defaut restent communs a la selection : la transitoire n'a pas de colonne pour eux.
/// </summary>
internal static class ContestationsCreancesV2
{
    /// <summary>Les libelles des Parametres de la File « Intégrer des créances » : la saisie d'audience, comme la saisit l'agent.</summary>
    internal const string ChampDateCabinet = "Date du cabinet", ChampCabinet = "Cabinet", ChampHeure = "Heure d'appel",
                          ChampClassement = "Type de classement", ChampLieu = "Lieu de l'audience", ChampJuge = "Juge",
                          ChampGreffier = "Greffier", ChampDatePrevue = "Date prévue";

    /// <summary>Les reglages du greffe de l'integration (ETCREA_*, ParametrageCreance.cs:126-153), lus par CreationPcV2.ParametreAsync.</summary>
    internal const string RegCodeContest = "ETCREA_CODE_AFFAIRE_CONTEST", RegNatureContest = "ETCREA_NATURE_AFFAIRE_CONTEST",
                          RegActeContest = "ETCREA_CODE_ACTE_CONTEST", RegEveDebiteur = "ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR",
                          RegLieu = "ETCREA_LIEU_CONTEST", RegCodeDefaut = "ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE",
                          RegNatureDefaut = "ETCREA_NATURE_AFFAIRE_DEFAUT_REPONSE", RegActeDefaut = "ETCREA_CODE_ACTE_DEFAUT_REPONSE",
                          RegDecisionRejetTotal = "ETCREA_TYPE_DECISION_REJET_TOTAL_DEFAUT_REPONSE",
                          RegDecisionRejetPartiel = "ETCREA_TYPE_DECISION_REJET_PARTIEL_DEFAUT_REPONSE", RegCodeAdmission = "ETCREA_CODE_AFFAIRE";

    /// <summary>Les qualifications de RIG v2 sans code affaire (ParametrageCreance.cs:390-425) : contestation K/7, defaut CJC/PS.</summary>
    private const string QualifJuridContestDefaut = "K", QualifProcContestDefaut = "7", QualifJuridAdmissionDefaut = "CJC", QualifProcAdmissionDefaut = "PS";

    /// <summary>Les qualifiants des parties d'une instance (CreationV2.CreerInstanceAsync) : le demandeur « D », le defendeur « F » (RIG_DEV, 497611).</summary>
    private const string QualifDemandeur = "D", QualifDefendeur = "F";

    /// <summary>La saisie d'audience, lue des Parametres de l'ecran (par libelle) ; vide ce qui n'est pas saisi.</summary>
    internal sealed record Audience(DateTime? DateCabinet, string Cabinet, string Heure, string Classement, string Lieu, string Juge,
                                    string Greffier, DateTime? DatePrevue)
    {
        internal static Audience Lire(GesteEnCours geste)
        {
            string V(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";
            return new Audience(Date(V(ChampDateCabinet)), V(ChampCabinet), V(ChampHeure), V(ChampClassement), V(ChampLieu),
                                V(ChampJuge), V(ChampGreffier), Date(V(ChampDatePrevue)));
        }
    }

    /// <summary>Ce que l'integration ecrira, lu et controle AVANT la moindre ecriture.</summary>
    internal sealed record Prevu(CreancesPcV2.Transitoire T, bool Defaut, CreancesPcV2.Pc Pc, CreationV2.CodeAffaire Code, string Nature,
                                 string Acte, string QualifJuridiction, string QualifProcedure, CreationPcV2.Debiteur Debiteur,
                                 int? IdCabinet, string Heure, string Classement, string Lieu, int? IdJuge, int? IdGreffier,
                                 DateTime? DatePrevue, string? TypeDecision, string EtatCreance, string? CodeEveDebiteur,
                                 IReadOnlyList<string> CodesEvenements);

    /// <summary>Ce qu'une creance integree a produit : le role, la demande, les evenements, les editions, la facture, la decision.
    /// DebiteurSansEdition : la convocation du debiteur n'est pas posee pour cette contestation (elle part une fois pour le lot, avec la premiere).</summary>
    internal sealed record Integree(string Mode, string Nom, int IdInstance, string NumRole, string? NumRepertoire, DemandeCreee Demande,
                                    IReadOnlyList<string> Evenements, int Editions, bool DebiteurSansEdition, IReadOnlyList<string> NonRepris,
                                    string Facture, string? Decision, TraceGeste Trace);

    /// <summary>
    /// LA SAISIE D'AUDIENCE PAR CREANCE (geste « Saisir l'audience », lot 27) : le cabinet, l'heure, le type de classement et le lieu sont
    /// ecrits SUR LA CREANCE (CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT, CRTRA_LIEU_CONTEST_CREANCE), comme RIG v2 : la grille de la
    /// contestation range l'audience de chaque ligne (UltDGV_Contestation.cs:894-908, _RefreshCabinetOnRow ; le lieu par defaut,
    /// CreanceTransitoire.cs:584-585). Les valeurs tapees (Parametres de l'ecran, communes aux creances cochees : le mode par lot) sont
    /// controlees AVANT toute ecriture ; ce qui manque est rouge sur son champ. Une creance qui n'est pas une contestation (defaut de reponse,
    /// admission) n'a pas d'audience : sa ligne est rouge, la selection entiere est refusee, rien n'est ecrit.
    /// </summary>
    internal static async Task<IssueGeste> SaisirAudienceAsync(GesteEnCours geste, IReadOnlyList<int> ids, CancellationToken ct)
    {
        string NomDe(CreancesPcV2.Transitoire x) => x.Nom.Length > 0 ? x.Nom : $"la créance transitoire n° {x.Id}";
        var a = Audience.Lire(geste);
        var erreurs = new List<ChampEnErreur>();
        var contestations = new List<CreancesPcV2.Transitoire>();
        foreach (var id in ids)
        {
            var idTexte = id.ToString(CultureInfo.InvariantCulture);
            if (await CreancesPcV2.TransitoireAsync(geste, id, ct) is not { } t)
                erreurs.Add(IssueGeste.Ligne(idTexte, "n'est plus à intégrer (déjà intégrée ou absente) : pas d'audience à saisir."));
            else if (!t.Contestee || t.DefautReponse)
                erreurs.Add(IssueGeste.Ligne(idTexte, $"{NomDe(t)} : seule une contestation a une audience (un défaut de réponse saisit son juge, son greffier et sa date prévue à l'intégration)."));
            else contestations.Add(t);
        }
        var (idCabinet, heure, classement, lieu) = await AudienceControleeAsync(geste, a, erreurs, ct);
        if (erreurs.Count > 0)
            return IssueGeste.Refuser($"Audience non saisie : {erreurs.Count} point{(erreurs.Count > 1 ? "s" : "")} à compléter, en rouge. Rien n'est enregistré.",
                                      erreurs.DistinctBy(e => (e.Champ, e.Id, e.Message)).ToList());

        var traces = new List<TraceGeste>();
        foreach (var t in contestations)
        {
            await EcrireAudienceAsync(geste, t.Id, idCabinet!.Value, heure, classement, lieu, ct);
            traces.Add(new TraceGeste("affaire", $"l'audience de la créance transitoire n° {t.Id} ({NomDe(t)})", t.Id.ToString(CultureInfo.InvariantCulture),
                "a modifie", null, new { Cabinet = a.Cabinet, Heure = heure, Classement = classement, Lieu = lieu }));
        }
        var quand = a.DateCabinet!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var n = contestations.Count;
        return new IssueGeste.Fait($"Audience saisie pour {n} contestation{(n > 1 ? "s" : "")} : cabinet {a.Cabinet} le {quand} à {heure}, type de classement {classement}, lieu « {lieu} ». " +
                                   "Rien n'est intégré : « Intégrer les créances sélectionnées » intègre ces contestations.",
                                   [.. traces], [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))]);
    }

    /// <summary>La saisie d'audience, controlee sans ecriture (cabinet trouve a sa date, heure, classement de la base, lieu par defaut) : rend
    /// ses valeurs ; ce qui manque ou ne se trouve pas s'ajoute aux erreurs, rouge sur son champ (OPE_CREANCES_CONTESTATION.cs:429-465).</summary>
    private static async Task<(int? IdCabinet, string Heure, string Classement, string Lieu)> AudienceControleeAsync(GesteEnCours geste, Audience a,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        int? idCabinet = null;
        var cabinetInconnu = false;
        var heure = a.Heure;
        if (a.DateCabinet is null) erreurs.Add(new ChampEnErreur(ChampDateCabinet, "La date du cabinet est obligatoire pour trouver le cabinet de la contestation."));
        if (a.Cabinet.Length == 0) erreurs.Add(new ChampEnErreur(ChampCabinet, "Un cabinet de juge est obligatoire : la contestation n'en a pas. Choisissez le code de sa chambre."));
        else if (a.DateCabinet is { } jour)
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) AUDNC_ID_ADNC, AUDNC_HEURE FROM v2.AUDIENCE_CABINET
                WHERE AUDNC_AUDIENCE = 0 AND ISNULL(AUDNC_CODE_CABINET, '') = @code AND AUDNC_DATE = @date
                ORDER BY AUDNC_ID_ADNC
                """, ct, new SqlParameter("@code", a.Cabinet), new SqlParameter("@date", jour));
            if (await r.ReadAsync(ct))
            {
                idCabinet = Convert.ToInt32(r["AUDNC_ID_ADNC"], CultureInfo.InvariantCulture);
                if (heure.Length == 0) heure = FormeLigne.Texte(r, "AUDNC_HEURE").Trim();
            }
            else
            {
                cabinetInconnu = true;
                erreurs.Add(new ChampEnErreur(ChampCabinet, $"Aucun cabinet « {a.Cabinet} » le {jour:dd/MM/yyyy} : vérifiez le code de la chambre et la date."));
            }
        }
        // Sans cabinet trouve, l'heure ne peut pas venir de lui : son erreur n'ajoute rien au refus du cabinet.
        if (heure.Length == 0 && !cabinetInconnu) erreurs.Add(new ChampEnErreur(ChampHeure, "L'heure d'appel est obligatoire (ou celle du cabinet)."));
        var classement = a.Classement;
        if (classement.Length == 0) erreurs.Add(new ChampEnErreur(ChampClassement, "Le type de classement est obligatoire."));
        else if (!await ExisteAsync(geste, "v2.TYPE_CLASSEMENT", "R_TYPECLASSE_VALEUR", classement, ct))
            erreurs.Add(new ChampEnErreur(ChampClassement, $"« {classement} » n'est pas un type de classement de la base du greffe."));
        var lieu = a.Lieu;
        if (lieu.Length == 0) lieu = await CreationPcV2.ParametreAsync(geste, RegLieu, ct) ?? "";
        if (lieu.Length == 0) erreurs.Add(new ChampEnErreur(ChampLieu, "Le lieu de l'audience est obligatoire (ou le réglage ETCREA_LIEU_CONTEST)."));
        return (idCabinet, heure, classement, lieu);
    }

    /// <summary>
    /// CONTROLES, sans ecriture (un refus n'ecrit rien). Rend ce qui s'integrera, ou les erreurs : un champ de la saisie (rouge sur le champ,
    /// le cabinet manquant d'abord) ou une ligne de creance (rouge sur sa ligne, avec son message).
    /// </summary>
    internal static async Task<(Prevu? Prevu, List<ChampEnErreur> Erreurs)> PreparerAsync(GesteEnCours geste, CreancesPcV2.Transitoire t,
        Audience a, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var nom = t.Nom.Length > 0 ? t.Nom : $"la créance transitoire n° {t.Id}";
        void Ligne(string message) => erreurs.Add(IssueGeste.Ligne(t.Id.ToString(CultureInfo.InvariantCulture), $"{nom} : {message}"));
        if (t.Contestee && t.DefautReponse) { Ligne("conflit : contestation et défaut de réponse à la fois."); return (null, erreurs); }
        var defaut = t.DefautReponse;

        var pc = await CreancesPcV2.PcAsync(geste, t, ct);
        if (pc is null)
        {
            Ligne(t.NumPc is { Length: > 0 } n ? $"le N° de PC {n} est introuvable." : "le N° de PC n'est pas renseigné.");
            return (null, erreurs);
        }
        if (string.IsNullOrWhiteSpace(t.Civilite)) Ligne("la civilité du créancier est obligatoire.");
        if (t.IdAdresse is null && (t.Lignes.CpCr.Trim().Length == 0 || t.Lignes.VilleCr.Trim().Length == 0))
            Ligne("l'adresse du créancier (ou du mandataire) est manquante.");
        if ((t.IdMandataire is not null || t.Lignes.NomMand.Length > 0) && t.IdAdresseMand is null
            && (t.Lignes.CpMand.Trim().Length == 0 || t.Lignes.VilleMand.Trim().Length == 0))
            Ligne("l'adresse du mandataire est manquante.");
        // DateActeIntroductif (date d'acte, sinon de creation), comme OPE_CREANCES_CONTESTATION.cs:431 : une creance importee n'a pas de date d'acte.
        if (!defaut && t.DateActeIntroductif is null) Ligne("la date de l'acte introductif n'est pas renseignée.");

        // L'audience d'une CONTESTATION est celle de SA creance (transitoire : CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT,
        // CRTRA_LIEU_CONTEST_CREANCE), saisie par « Saisir l'audience » (AudienceControleeAsync) : l'integration la lit sur la creance, pas dans
        // les Parametres. Sans audience complete, la ligne est rouge et rien n'est integre pour elle (UltDGV_Contestation.cs:901-908).
        int? idCabinet = null;
        var heure = "";
        var classement = "";
        var lieu = "";
        int? idJuge = null, idGreffier = null;
        if (!defaut)
        {
            var heureCreance = (t.Heure ?? "").Trim();
            var classementCreance = (t.Classement ?? "").Trim();
            var lieuCreance = (t.Lieu ?? "").Trim();
            if (t.IdCabinet is null || heureCreance.Length == 0 || classementCreance.Length == 0 || lieuCreance.Length == 0)
                Ligne("son audience n'est pas saisie (cabinet, heure, type de classement ou lieu). Sélectionnez-la, saisissez son audience et cliquez « Saisir l'audience ».");
            idCabinet = t.IdCabinet;
            heure = heureCreance;
            classement = classementCreance;
            lieu = lieuCreance;
        }
        else
        {
            // Le juge du defaut est obligatoire (OPE_CREANCES_DEFAUT_REPONSE.cs:434-441 : « Un juge est obligatoire »). Il se choisit parmi les
            // juges EN MISSION de la PC (UltDGV_DefautReponse.cs:163-174 : ETJCM_FIN_MISSION = 0, les seuls proposes par le combo).
            if (a.Juge.Length == 0)
                erreurs.Add(new ChampEnErreur(ChampJuge, "Un juge est obligatoire pour chaque défaut de réponse."));
            else if ((idJuge = await InjonctionsIsurv.PersonneAsync(geste, "v2.JUGE", "JUG_ID_JUG", "JUG_ABREGE", "JUG_ACTIF", a.Juge, ct)) is null)
                erreurs.Add(new ChampEnErreur(ChampJuge, $"Le juge « {a.Juge} » est introuvable (son abrégé, actif)."));
            else if (!await JugeEnMissionAsync(geste, pc.Id, idJuge.Value, ct))
                erreurs.Add(new ChampEnErreur(ChampJuge, $"Le juge « {a.Juge} » n'est pas en mission sur la PC {pc.Numero} : seuls les juges en mission se choisissent."));
            if (a.Greffier.Length > 0 && (idGreffier = await InjonctionsIsurv.PersonneAsync(geste, "v2.GREFFIER_ASSERMENTE", "GRASS_ID_GRASS",
                    "GRASS_ABREGE", "GRASS_ACTIF", a.Greffier, ct)) is null)
                erreurs.Add(new ChampEnErreur(ChampGreffier, $"Le greffier « {a.Greffier} » est introuvable (son abrégé, actif)."));
        }

        // Le code affaire, son acte, ses qualifications : contestation (KCC7) ou defaut (le code d'admission, comme RIG v2 :
        // INSTN_QUALIF_JURIDICTION = QualifJurid pour le defaut, ParametrageCreance.cs:390-425).
        var regCode = defaut ? RegCodeDefaut : RegCodeContest;
        var regNature = defaut ? RegNatureDefaut : RegNatureContest;
        var regActe = defaut ? RegActeDefaut : RegActeContest;
        var codeValeur = await CreationPcV2.ParametreAsync(geste, regCode, ct);
        var nature = await CreationPcV2.ParametreAsync(geste, regNature, ct);
        var acte = await CreationPcV2.ParametreAsync(geste, regActe, ct);
        if (string.IsNullOrWhiteSpace(codeValeur) || string.IsNullOrWhiteSpace(nature) || string.IsNullOrWhiteSpace(acte))
        {
            Ligne($"le réglage {regCode}, {regNature} ou {regActe} est vide dans la base du greffe.");
            return (null, erreurs);
        }
        var code = await CodeAffaireAsync(geste, codeValeur.Trim(), acte.Trim(), ct);
        if (code is null) { Ligne($"le code affaire {codeValeur.Trim()} du réglage {regCode} n'existe pas."); return (null, erreurs); }
        var qualifCode = defaut ? (await ReglageCodeAdmission(geste, ct) ?? code.Valeur) : code.Valeur;
        var (jurid, proc) = await QualifsAsync(geste, qualifCode, ct);
        var qualifJurid = jurid ?? (defaut ? QualifJuridAdmissionDefaut : QualifJuridContestDefaut);
        var qualifProc = proc ?? (defaut ? QualifProcAdmissionDefaut : QualifProcContestDefaut);

        // Les evenements : le debiteur (contestation, 2CONCECDEB), puis ceux de creation du code affaire (2CONCEC ; defaut : ceux du defaut).
        string? codeDebiteur = null;
        if (!defaut)
        {
            codeDebiteur = await CreationPcV2.ParametreAsync(geste, RegEveDebiteur, ct);
            if (string.IsNullOrWhiteSpace(codeDebiteur) || !await ExisteAsync(geste, "v2.CODE_EVE_PRO", "R_CODEEVEPRO_VALEUR", codeDebiteur.Trim(), ct))
            {
                Ligne($"l'évènement du débiteur du réglage {RegEveDebiteur} n'existe pas dans la base du greffe.");
                return (null, erreurs);
            }
            codeDebiteur = codeDebiteur.Trim();
        }
        var creation = await EcrivainInjonctionsDePayer.CodesCreationAsync(geste, code.Valeur, ct);
        if (creation.Count == 0)
        {
            Ligne($"le code affaire {code.Valeur} n'a pas d'évènement de création (R_CODEAFFAIR_CODE_EVE_PRO_CREA) : rien à survenir.");
            return (null, erreurs);
        }
        foreach (var c in creation)
            if (!await ExisteAsync(geste, "v2.CODE_EVE_PRO", "R_CODEEVEPRO_VALEUR", c, ct))
                Ligne($"l'évènement {c} du code affaire {code.Valeur} n'existe pas dans la base du greffe.");
        var codes = new List<string>();
        if (codeDebiteur is not null) codes.Add(codeDebiteur);
        codes.AddRange(creation);

        // Le debiteur : la designation et la civilite de la PC (defendeur, comme l'entreprise de RIG v2).
        var debiteur = await CreationPcV2.DebiteurDePartieAsync(geste, pc.IdDossier, pc.IdNonInscrit, ct);
        if (debiteur is null) { Ligne($"le débiteur de la PC {pc.Numero} est introuvable."); return (null, erreurs); }

        // La decision du defaut : l'etat « 3 » (rejet total) si aucun montant admis et un rejete ; sinon « 0 » (RIG v2 :
        // OPE_CREANCES_DEFAUT ; TypeDecisionRTDefautReponse pour « 3 », TypeDecisionRPDefautReponse sinon).
        string? typeDecision = null;
        var etat = "0";
        if (defaut)
        {
            var sansAdmis = CreancesPcV2.Montants.Where(m => m.Suffixe.StartsWith("ADMIS_", StringComparison.Ordinal)).All(m => t.Admis[m.Suffixe] is null);
            etat = sansAdmis && t.Admis["REJETE"] is not null ? "3" : "0";
            var regType = etat == "3" ? RegDecisionRejetTotal : RegDecisionRejetPartiel;
            typeDecision = (await CreationPcV2.ParametreAsync(geste, regType, ct))?.Trim();
            if (string.IsNullOrEmpty(typeDecision) || !await ExisteAsync(geste, "v2.TYPE_DECISION", "R_TYPEDECISI_VALEUR", typeDecision, ct))
            {
                Ligne($"le type de décision du réglage {regType} n'existe pas dans la base du greffe.");
                return (null, erreurs);
            }
        }

        if (erreurs.Count > 0) return (null, erreurs);
        return (new Prevu(t, defaut, pc, code, nature.Trim(), acte.Trim(), qualifJurid, qualifProc, debiteur, idCabinet,
                          heure, classement, lieu, idJuge, idGreffier, a.DatePrevue, typeDecision, etat, codeDebiteur, codes), erreurs);
    }

    /// <summary>
    /// ECRIT la creance : la demande, l'instance et ses parties, l'appel, les evenements (texte et editions), la facture (contestation), la
    /// decision (defaut), les mots directeurs, la transitoire. Rend ce qui a ete cree, ou le refus de l'etape (le socle annule le geste).
    /// </summary>
    internal static async Task<(Integree? Integree, IssueGeste? Refus)> EcrireAsync(GesteEnCours geste, Prevu p, bool editionDuDebiteur,
                                                                                    CancellationToken ct)
    {
        var t = p.T;
        var jour = geste.Maintenant.Date;
        var mode = p.Defaut ? "Défaut de réponse" : "Contestation";
        var nom = t.Nom.Length > 0 ? t.Nom : $"la créance transitoire n° {t.Id}";
        // fix-ok: cause mesurée à la lecture de RIG v2 : la convocation du débiteur est posée UNE fois par lot, sur l'évènement débiteur de la
        // PREMIÈRE contestation (EditionCreances.cs:1138-1157, « un évènement Débiteur pour éditions unique pour toutes les contestations ») ;
        // ici chaque contestation la posait : N convocations pour N créances. Les évènements, eux, restent par créance (IntegrationCreances.cs:421-423).
        var debiteurSansEdition = !p.Defaut && !editionDuDebiteur;

        // La demande INTCREA et son affaire (IntegrationCreances.cs:95-104, :121-139), validee par l'integration (EcrivainIntegrationCreances).
        var (demande, refusDemande) = await CreerDemandeAsync(geste, "INTCREA", "Q", ct);
        if (demande is null) return (null, IssueGeste.Refuser(refusDemande ?? "La demande de la créance n'a pas pu être créée."));
        var libelleAffaire = "Intégration auto de créances" + (p.Defaut ? " (défaut de réponse)" : " (contestation)");
        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @libelle WHERE AFFRE_ID_AFFRE = @id", ct,
            new SqlParameter("@libelle", libelleAffaire), new SqlParameter("@id", demande.IdAffaire));
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255) WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@nom", (p.Defaut ? "Défaut de réponse " : "Contestation créance ") + nom), new SqlParameter("@id", demande.Id));
        await CreancesPcV2.CategorieEtLigneAsync(geste, demande.Id, ct);

        // Le mandataire et les adresses (les memes fiches que l'admission) ; le debiteur est le defendeur.
        var (idMandataire, idAdresse, idAdresseMand) = await CreancesPcV2.TiersAsync(geste, t, ct);
        var demandeur = new PartieSaisie(t.Civilite ?? "", nom, t.Siren ?? "");
        var defendeur = new PartieSaisie(p.Debiteur.Civilite, p.Debiteur.Designation, "");
        var saisie = new InstanceSaisie(p.Code.Valeur, p.Nature, "", p.Acte, t.DateActe ?? jour, jour, jour, null);
        var (instance, refusInstance) = await CreerInstanceAsync(geste, p.Code, saisie, demande.IdAffaire, demandeur, QualifDemandeur,
                                                                 defendeur, QualifDefendeur, ct);
        if (instance is null) return (null, IssueGeste.Refuser(refusInstance ?? "L'instance de la créance n'a pas pu être créée."));
        var idInstance = instance.Id;

        // Ce que RIG v2 pose en plus de CreationV2.CreerInstanceAsync : la transitoire (INSTN_ID_CRTRA), la PC, l'etat VAX, les qualifications,
        // les references et l'adresse des parties (PRT_*), le representant du debiteur (PRT_ID_RPRTR = PRCLL_ID_RPRTR, mesure sur 497611).
        await geste.EcrireAsync("""
            UPDATE v2.INSTANCE SET INSTN_ID_CRTRA = @t, INSTN_ID_PRCLL = @pc, INSTN_ETAT_VAX = '0202',
                   INSTN_QUALIF_JURIDICTION = @qj, INSTN_QUALIF_PROCEDURE = @qp
            WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@t", t.Id), new SqlParameter("@pc", p.Pc.Id), new SqlParameter("@qj", p.QualifJuridiction),
            new SqlParameter("@qp", p.QualifProcedure), new SqlParameter("@i", idInstance));
        await geste.EcrireAsync("""
            UPDATE v2.PARTIE SET PRT_ID_MNDTR_POS = @mandataire, PRT_ID_ADRBS = @adresse, PRT_MODE_PRESENTATION = @mode,
                   PRT_REFERENCES = @references, PRT_REFERENCES_MANDATAIRE = @referencesMand
            WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = 'D'
            """, ct, new SqlParameter("@mandataire", (object?)idMandataire ?? DBNull.Value), new SqlParameter("@adresse", (object?)idAdresse ?? DBNull.Value),
            new SqlParameter("@mode", idMandataire is null ? "A" : "R"), new SqlParameter("@references", (object?)t.References ?? DBNull.Value),
            new SqlParameter("@referencesMand", (object?)t.Lignes.RefMand ?? DBNull.Value), new SqlParameter("@i", idInstance));
        await geste.EcrireAsync("""
            UPDATE v2.PARTIE SET PRT_ID_ADRBS = @adresse, PRT_ID_RPRTR = @rprtr WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = 'F'
            """, ct, new SqlParameter("@adresse", (object?)p.Debiteur.IdAdresse ?? DBNull.Value),
            new SqlParameter("@rprtr", (object?)p.Pc.IdEntreprise ?? DBNull.Value), new SqlParameter("@i", idInstance));

        var traces = new List<TraceGeste>
        {
            new("affaire", $"l'instance {instance.TypeInstance} n° {instance.NumRole} de « {nom} »", idInstance.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Demande = demande.Numero, instance.NumRole, instance.NumRepGeneral, Code = p.Code.Valeur, Mode = mode }),
        };

        // L'appel au cabinet (contestation) : le cabinet de la saisie, le classement, l'heure ; etat « A » a la creation (AppelAffaire.cs:684).
        if (!p.Defaut && p.IdCabinet is { } cabinet)
        {
            var colApp = await RelancesRsurv.ColonnesAsync(geste, "v2.APPEL_AFFAIRE", ct);
            var appel = new Dictionary<string, object?>
            {
                ["APPAF_ID_INSTN"] = idInstance, ["APPAF_NUM_ORDRE"] = (short)1, ["APPAF_ID_ADNC"] = cabinet,
                ["APPAF_TYPE_CLASSEMENT"] = p.Classement, ["APPAF_HEURE_APPEL"] = p.Heure, ["APPAF_ETAT_PREPARATION"] = "0", ["APPAF_ETAT_RETOUR"] = "A",
            };
            var idAppel = await geste.InsererAsync("v2.APPEL_AFFAIRE", "APPAF_ID_APPAF", appel.Where(v => colApp.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            traces.Add(new TraceGeste("affaire", $"l'appel du rôle {instance.NumRole} au cabinet {p.Classement} à {p.Heure}", idAppel.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Cabinet = cabinet, p.Classement, p.Heure, p.Lieu }));
        }

        // Les evenements (EvenementsProcedureV2.SurvenuAsync), leur texte (TexteSurvenu, comme DepotsPcV2 :358) et leurs editions (lot 20).
        var colEve = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        var colCode = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        var evenements = new List<string>();
        var editions = 0;
        var nonRepris = new List<string>();
        var idsSurvenus = new List<(string Code, int Id)>();
        foreach (var codeEve in p.CodesEvenements)
        {
            var ecrit = await EvenementsProcedureV2.SurvenuAsync(geste, idInstance, codeEve, jour, avecFutur: false, ct);
            var developpe = colCode.Contains("R_CODEEVEPRO_DEVELOPPE_EDIT")
                ? await RelancesRsurv.Scalaire(geste, "SELECT R_CODEEVEPRO_DEVELOPPE_EDIT FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct,
                    new SqlParameter("@c", codeEve)) as string ?? ""
                : "";
            if (colEve.Contains("EVNPR_TEXTE"))
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_TEXTE = @t WHERE EVNPR_ID_EVNPR = @id", ct,
                    new SqlParameter("@t", DepotsPcV2.TexteSurvenu(jour, developpe)), new SqlParameter("@id", ecrit.IdSurvenu));
            // L'edition du debiteur (son evenement 2CONCECDEB) : sautee pour une contestation suivante du lot (voir debiteurSansEdition).
            var bilan = debiteurSansEdition && codeEve == p.CodeEveDebiteur
                ? EditionsEvenement.Bilan.Vide
                : await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, ecrit.IdSurvenu, ct);
            editions += bilan.Editions.Count;
            nonRepris.AddRange(bilan.NonRepris);
            evenements.Add(codeEve);
            idsSurvenus.Add((codeEve, ecrit.IdSurvenu));
        }
        // La liste des contestations jointe a la convocation du debiteur (EditionCreances.cs:1172-1208, selon le reglage
        // EditionListeContestationsDebiteur) : la V3 ne la fait pas encore ; elle est nommee dans le message, pas passee sous silence.
        if (!p.Defaut && editionDuDebiteur)
            nonRepris.Add("la liste des contestations jointe à la convocation du débiteur (RIG v2, EditionCreances.cs:1172-1208, selon le réglage EditionListeContestationsDebiteur)");
        traces.Add(new TraceGeste("affaire", $"les évènements {string.Join(", ", evenements)} de l'instance {instance.NumRole}", idInstance.ToString(CultureInfo.InvariantCulture),
            "a cree", null, new { Evenements = evenements, Editions = editions }));

        // La facture (contestation seulement) : les articles des evenements, facturés au client de la PC (DepotsPcV2.cs:910, lot 8).
        var facture = "sans facture (contestation seulement)";
        if (!p.Defaut)
        {
            var articles = new List<FacturationV2.ArticleDemande>();
            foreach (var (codeEve, _) in idsSurvenus)
            {
                var (lus, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, idInstance, codeEve, null, null, ct);
                if (refusArticles is not null) return (null, IssueGeste.Refuser(refusArticles));
                articles.AddRange(lus ?? []);
            }
            if (articles.Count > 0)
            {
                if (p.Pc.IdClient is null)
                    return (null, IssueGeste.Refuser(IssueGeste.Champ("", "Client de la facture", $"La procédure {p.Pc.Numero} n'a pas de client (compte PC) : la facture de la contestation ne peut pas partir.")));
                var (preparation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, "INTCREA", articles, jour, inpi: false, ct,
                                                                                    clientParDefaut: p.Pc.IdClient);
                if (preparation is null) return (null, refusFacture);
                var (ecrite, _, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation,
                    new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
                if (refusEcriture is not null) return (null, IssueGeste.Refuser(refusEcriture));
                facture = ecrite is null ? "facture non écrite" : $"facture écrite ({articles.Count} article{(articles.Count > 1 ? "s" : "")})";
            }
            else facture = "sans facture (aucun article à facturer sur les évènements)";
        }

        // La decision du defaut (ordonnance du juge-commissaire de non-reponse) : son type du reglage, sa date prevue, son juge et son greffier.
        string? decision = null;
        if (p.Defaut && p.TypeDecision is { } typeDecision)
        {
            var dec = await EcrivainMiseAuPointChambres.CreerDecisionAsync(geste, idInstance, instance.NumRole, typeDecision, p.DatePrevue, null, ct);
            await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ID_JUG = @j, DCJDC_ID_GRASS = @g WHERE DCJDC_ID_DCJDC = @id", ct,
                new SqlParameter("@j", (object?)p.IdJuge ?? DBNull.Value), new SqlParameter("@g", (object?)p.IdGreffier ?? DBNull.Value),
                new SqlParameter("@id", dec.Id));
            // L'ordonnance de la decision, rattachee a la demande de la creance (EditionCreances.cs:1266, decision.CreateDemandeEdition) :
            // la meme edition que les chambres (EditionDecisionAsync). Sans reglage d'edition pour le type, rien n'est pose (comme la V2).
            if (await EcrivainMiseAuPointChambres.EditionDecisionAsync(geste, typeDecision, dec.NumeroSource, ct) is { } editionDecision)
            {
                await EditionsEvenementV2.DeposerAsync(geste, demande.Id, editionDecision, ct);
                editions++;
            }
            decision = $"{typeDecision}" + (p.DatePrevue is { } dp ? $", prévue le {dp:dd/MM/yyyy}" : "");
            traces.Add(new TraceGeste("affaire", $"la décision {typeDecision} du rôle {instance.NumRole}", dec.Id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Type = typeDecision, p.DatePrevue, Juge = p.IdJuge, Greffier = p.IdGreffier }));
        }

        // Les mots directeurs de l'instance (OPE_CREANCES_CONTESTATION.cs:604-610, :607).
        await MotsDirecteursV2.GenererAsync(geste, idInstance, ct);

        // La transitoire integree : sa date d'insertion, son erreur effacee, ses fiches, et l'audience saisie (contestation) ou son etat (defaut).
        await geste.EcrireAsync("""
            UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_DATE_INSERTION_RIG = @maintenant, CRTRA_NATURE_ERREUR = NULL,
                CRTRA_ID_MNDTR = @mandataire, CRTRA_ID_ADRBS_CR = @adresse,
                CRTRA_ID_ADRBS_MAND = CASE WHEN @mandataire IS NULL THEN CRTRA_ID_ADRBS_MAND ELSE ISNULL(@adresseMand, CRTRA_ID_ADRBS_MAND) END,
                CRTRA_ETAT_CREANCE = CASE WHEN @defaut = 1 THEN @etat ELSE CRTRA_ETAT_CREANCE END
            WHERE CRTRA_ID_CRTRA = @id
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", t.Id),
            new SqlParameter("@mandataire", (object?)idMandataire ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
            new SqlParameter("@adresse", (object?)idAdresse ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
            new SqlParameter("@adresseMand", (object?)idAdresseMand ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
            new SqlParameter("@defaut", p.Defaut ? 1 : 0), new SqlParameter("@etat", p.EtatCreance));
        if (!p.Defaut && p.IdCabinet is { } idCabinetCreance)
            await EcrireAudienceAsync(geste, t.Id, idCabinetCreance, p.Heure, p.Classement, p.Lieu, ct);

        var trace = new TraceGeste("affaire", $"la créance transitoire n° {t.Id} ({nom})", t.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null,
            new { Mode = mode, Instance = instance.NumRole, Demande = demande.Numero });
        return (new Integree(mode, nom, idInstance, instance.NumRole, instance.NumRepGeneral, demande, evenements, editions, debiteurSansEdition,
                             nonRepris, facture, decision, trace), null);
    }

    /// <summary>L'audience ecrite SUR LA CREANCE (CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT, CRTRA_LIEU_CONTEST_CREANCE) : la meme
    /// ecriture pour la saisie (SaisirAudienceAsync) et pour l'integration (EcrireAsync), qui la reecrit telle que PreparerAsync l'a controlee.</summary>
    private static async Task EcrireAudienceAsync(GesteEnCours geste, int idCreance, int idCabinet, string heure, string classement, string lieu,
                                                  CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_ID_CAB = @cab, CRTRA_HEURE_CONVOC = @heure, CRTRA_TYPE_CLASSEMENT = @classement,
                CRTRA_LIEU_CONTEST_CREANCE = @lieu WHERE CRTRA_ID_CRTRA = @id
            """, ct, new SqlParameter("@cab", idCabinet), new SqlParameter("@heure", heure), new SqlParameter("@classement", classement),
            new SqlParameter("@lieu", lieu), new SqlParameter("@id", idCreance));
    }

    /// <summary>Le code affaire d'admission (ETCREA_CODE_AFFAIRE) : ses qualifications servent le defaut de reponse (RIG v2 : QualifJurid).</summary>
    private static async Task<string?> ReglageCodeAdmission(GesteEnCours geste, CancellationToken ct)
        => (await CreationPcV2.ParametreAsync(geste, RegCodeAdmission, ct))?.Trim() is { Length: > 0 } c ? c : null;

    /// <summary>Les qualifications de juridiction et de procedure d'un code affaire (R_CODEAFFAIR_QUALIF_*) ; null si la base ne les porte pas.</summary>
    private static async Task<(string? Jurid, string? Proc)> QualifsAsync(GesteEnCours geste, string codeAffaire, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_AFFAIRE", ct);
        if (!colonnes.Contains("R_CODEAFFAIR_QUALIF_JURIDICTION") || !colonnes.Contains("R_CODEAFFAIR_QUALIF_PROCEDURE")) return (null, null);
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) R_CODEAFFAIR_QUALIF_JURIDICTION, R_CODEAFFAIR_QUALIF_PROCEDURE FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c
            """, ct, new SqlParameter("@c", codeAffaire));
        if (!await r.ReadAsync(ct)) return (null, null);
        var j = FormeLigne.Texte(r, "R_CODEAFFAIR_QUALIF_JURIDICTION").Trim();
        var p = FormeLigne.Texte(r, "R_CODEAFFAIR_QUALIF_PROCEDURE").Trim();
        return (j.Length > 0 ? j : null, p.Length > 0 ? p : null);
    }

    /// <summary>Vrai si la valeur existe dans la table de reference (une colonne de valeur), pour controler un type ou un code.</summary>
    private static async Task<bool> ExisteAsync(GesteEnCours geste, string table, string colonne, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT COUNT(*) FROM {table} WHERE {colonne} = @v", ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>Vrai si le juge est en mission sur la PC (v2.ETRE_JUGE_COMM, ETJCM_FIN_MISSION = 0) : le juge d'un defaut se choisit parmi eux
    /// (UltDGV_DefautReponse.cs:163-174, le combo « Juge » ne propose que ceux-la).</summary>
    private static async Task<bool> JugeEnMissionAsync(GesteEnCours geste, int idPc, int idJuge, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ETJCM_ID_ETJCM FROM v2.ETRE_JUGE_COMM WHERE ETJCM_ID_PRCLL = @pc AND ETJCM_ID_JUG = @juge AND ISNULL(ETJCM_FIN_MISSION, 0) = 0
            """, ct, new SqlParameter("@pc", idPc), new SqlParameter("@juge", idJuge));
        return await r.ReadAsync(ct);
    }
}
