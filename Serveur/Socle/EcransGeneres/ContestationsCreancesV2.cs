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
/// (:268-310), l'appel au cabinet, heure = CRTRA_HEURE_CONVOC (:313-323), la decision du defaut (:326-413), les evenements
/// (:416-455). Les controles d'avant validation : OPE_CREANCES_CONTESTATION.cs:366-476 et :479-504.
/// LES ARTICLES DE LA FACTURE (contestation seulement) : OPE_CREANCES_CONTESTATION.cs:550-585 (ceux de l'evenement du debiteur, puis ceux de
/// chaque evenement des creanciers).
/// CE QUI S'ECRIT (les memes tables v2.*, dans la transaction du geste) : une demande INTCREA validee par l'integration, son affaire, l'instance
/// (qualifications de RIG_DEV : K/7 pour KCC7, CJC/PS pour le defaut, comme ParametrageCreance.cs:390-425), ses parties (demandeur : mandataire,
/// adresse, references ; defendeur : le debiteur de la PC, son adresse, son representant), l'appel au cabinet (APPAF_ETAT_RETOUR « A » a la
/// creation, AppelAffaire.cs:684), les evenements (2CONCECDEB du debiteur puis 2CONCEC des creanciers ; defaut : ceux du code affaire) avec leur
/// texte (TexteSurvenu, comme DepotsPcV2), leurs editions (socle du lot 20, EditionsEvenement.CreerAsync), la facture des articles (contestation),
/// la decision du defaut (ordonnance du juge-commissaire de non-reponse : rejet total ou partiel selon les montants, juge, greffier, date prevue),
/// et la transitoire integree (audience saisie : CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT,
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
                          ChampGreffier = "Greffier", ChampDatePrevue = "Date prévue",
                          ChampDateActe = "Date de l'acte introductif (pour les contestations)",
                          ChampConvocation = "Convocation du débiteur", ChampConvocationCreancier = "Convocation du créancier", ChampSansEdition = "Sans aucune édition";

    /// <summary>Qui convoquer pour la societe debitrice. RIG v2 propose le debiteur ET ses dirigeants (CEP_EDITION 1592 : « AVF,LRAR;DIR,LRAR »), et l'agent decoche dans le tableau des editions :
    /// RIG_DEV, convocations du débiteur depuis 2025 : le dirigeant seul 437 fois, le debiteur seul 237 fois, les deux 13 fois. Vide : les deux.</summary>
    internal const string LesDeux = "Le débiteur et son dirigeant", DebiteurSeul = "Le débiteur seul", DirigeantSeul = "Le dirigeant seul";

    /// <summary>Qui convoquer quand le creancier a un mandataire. RIG v2 propose les deux (CEP_EDITION 1593 : « D,LRAR;POD,LRAR ») et l'agent decoche : en 2025, le mandataire seul 324 fois, le creancier seul 136,
    /// les deux 24. Vide : les deux ; un creancier sans mandataire est toujours convoque.</summary>
    internal const string LesDeuxCreancier = "Le créancier et son mandataire", CreancierSeul = "Le créancier seul", MandataireSeul = "Le mandataire seul";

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
        /// <summary>La date de l'acte introductif : UNE saisie pour les contestations cochees, comme celle du bandeau de RIG v2, qui l'ecrit sur chaque creance
        /// (OPE_INFOS_PC_CREANCES._ReplaceDateActe, :163-170). Vide : chaque creance garde la sienne ; une creance qui n'en a pas est refusee.</summary>
        internal DateTime? DateActe { get; init; }

        /// <summary>Qui convoquer pour le debiteur (<see cref="LesDeux"/> si vide), et « Sans aucune édition » : les contestations s'integrent sans courrier (155 lots sur 589 depuis 2025).</summary>
        internal string Convocation { get; init; } = "";
        internal string ConvocationCreancier { get; init; } = "";
        internal bool SansEdition { get; init; }

        internal static Audience Lire(GesteEnCours geste)
        {
            string V(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";
            return new Audience(Date(V(ChampDateCabinet)), V(ChampCabinet), V(ChampHeure), V(ChampClassement), V(ChampLieu),
                                V(ChampJuge), V(ChampGreffier), Date(V(ChampDatePrevue))) 
                { DateActe = Date(V(ChampDateActe)), Convocation = V(ChampConvocation), ConvocationCreancier = V(ChampConvocationCreancier), SansEdition = DemandeInscriptionV2.Coche(V(ChampSansEdition)) };
        }
    }

    /// <summary>Ce que l'integration ecrira, lu et controle AVANT la moindre ecriture.</summary>
    internal sealed record Prevu(CreancesPcV2.Transitoire T, bool Defaut, CreancesPcV2.Pc Pc, CreationV2.CodeAffaire Code, string Nature,
                                 string Acte, string QualifJuridiction, string QualifProcedure, CreationPcV2.Debiteur Debiteur,
                                 int? IdCabinet, string Heure, string Classement, string Lieu, int? IdJuge, int? IdGreffier,
                                 DateTime? DatePrevue, string? TypeDecision, string EtatCreance, string? CodeEveDebiteur,
                                 IReadOnlyList<string> CodesEvenements)
    {
        internal string Convocation { get; init; } = "";
        internal string ConvocationCreancier { get; init; } = "";
        internal bool SansEdition { get; init; }

        /// <summary>Le courrier de convocation du creancier part-il a ce destinataire ?</summary>
        internal bool ConvoqueCreancier(string? code) => ConvocationCreancier switch
        {
            CreancierSeul => code is not "PART_POD",
            MandataireSeul => code is not "PART_D",
            _ => true,
        };

        /// <summary>Le courrier au debiteur part-il a ce destinataire ? Les mandataires et les controleurs restent toujours.</summary>
        internal bool Convoque(string? code) => Convocation switch
        {
            DebiteurSeul => code is not ("DIR" or "PDIR"),
            DirigeantSeul => code is not ("PART_AVF" or "PART_F" or "PART_POF"),
            _ => true,
        };
    }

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
            if (a.DateActe is { } acte)
                await geste.EcrireAsync("UPDATE pcol.CreanceRecue SET DateActe = @d WHERE Id = @id", ct, new SqlParameter("@d", acte), new SqlParameter("@id", t.Id));
            traces.Add(new TraceGeste("affaire", $"l'audience de la créance transitoire n° {t.Id} ({NomDe(t)})", t.Id.ToString(CultureInfo.InvariantCulture),
                "a modifie", null, new { Cabinet = a.Cabinet, Heure = heure, Classement = classement, Lieu = lieu }));
        }
        var quand = a.DateCabinet!.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var n = contestations.Count;
        return new IssueGeste.Fait($"Audience saisie pour {n} contestation{(n > 1 ? "s" : "")} : cabinet {a.Cabinet} le {quand} à {heure}, type de classement {classement}, lieu « {lieu} »{(a.DateActe is { } dateActe ? $", acte introductif du {dateActe:dd/MM/yyyy}" : "")}. " +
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
                SELECT TOP (1) Id, Heure FROM pcol.Audience
                WHERE EstAudience = 0 AND ISNULL(Cabinet, '') = @code AND DateAudience = @date
                ORDER BY Id
                """, ct, new SqlParameter("@code", a.Cabinet), new SqlParameter("@date", jour));
            if (await r.ReadAsync(ct))
            {
                idCabinet = Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture);
                if (heure.Length == 0) heure = FormeLigne.Texte(r, "Heure").Trim();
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
        else if (!await ExisteAsync(geste, "pcol.TypeClassement", "Code", classement, ct))
            erreurs.Add(new ChampEnErreur(ChampClassement, $"« {classement} » n'est pas un type de classement de la base du greffe."));
        var lieu = a.Lieu;
        if (lieu.Length == 0) lieu = await CreationPcV2.ParametreAsync(geste, RegLieu, ct) ?? "";
        if (lieu.Length == 0) erreurs.Add(new ChampEnErreur(ChampLieu, "Le lieu de l'audience est obligatoire (ou le réglage ETCREA_LIEU_CONTEST)."));
        return (idCabinet, heure, classement, lieu);
    }

    private const string DateObligatoire = "La date de l'acte introductif est obligatoire : ", SansElle = " est arrivée sans elle.";

    /// <summary>Un seul champ a remplir pour tout le lot : un seul message, qui nomme trois creanciers au plus.</summary>
    internal static void RegrouperDatesManquantes(List<ChampEnErreur> erreurs)
    {
        var noms = erreurs.Where(e => e.Champ == ChampDateActe && e.Message.EndsWith(SansElle, StringComparison.Ordinal)).Select(e => e.Message[DateObligatoire.Length..^SansElle.Length]).ToList();
        if (noms.Count < 2) return;
        erreurs.RemoveAll(e => e.Champ == ChampDateActe && e.Message.EndsWith(SansElle, StringComparison.Ordinal));
        var cites = noms.Count <= 3 ? $"{string.Join(", ", noms[..^1])} et {noms[^1]}" : $"{string.Join(", ", noms.Take(3))} et {noms.Count - 3} autre{(noms.Count > 4 ? "s" : "")}";
        erreurs.Insert(0, new ChampEnErreur(ChampDateActe, $"{DateObligatoire}{cites} sont arrivées sans elle."));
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
        else if (await PersonnesRcs.CiviliteInconnueAsync(geste, t.Civilite, ct) is { } inconnue) Ligne(inconnue);
        if (await CiviliteMandataireAsync(geste, t, ct) is { } civiliteMand && string.IsNullOrWhiteSpace(civiliteMand))
            Ligne("la civilité du mandataire est obligatoire.");
        if (t.IdAdresse is null && (t.Lignes.CpCr.Trim().Length == 0 || t.Lignes.VilleCr.Trim().Length == 0))
            Ligne("l'adresse du créancier (ou du mandataire) est manquante.");
        if ((t.IdMandataire is not null || t.Lignes.NomMand.Length > 0) && t.IdAdresseMand is null
            && (t.Lignes.CpMand.Trim().Length == 0 || t.Lignes.VilleMand.Trim().Length == 0))
            Ligne("l'adresse du mandataire est manquante.");
        if (!defaut && a.Convocation is not ("" or LesDeux or DebiteurSeul or DirigeantSeul))
            erreurs.Add(new ChampEnErreur(ChampConvocation, $"« {a.Convocation} » n'est pas un choix : {LesDeux}, {DebiteurSeul} ou {DirigeantSeul}."));
        if (!defaut && a.ConvocationCreancier is not ("" or LesDeuxCreancier or CreancierSeul or MandataireSeul))
            erreurs.Add(new ChampEnErreur(ChampConvocationCreancier, $"« {a.ConvocationCreancier} » n'est pas un choix : {LesDeuxCreancier}, {CreancierSeul} ou {MandataireSeul}."));
        if (!defaut && a.DateActe is { } dateActe) t = t with { DateActe = dateActe };
        if (!defaut && t.DateActe is null)
            erreurs.Add(new ChampEnErreur(ChampDateActe, DateObligatoire + nom + SansElle));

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
            // juges EN MISSION de la PC (UltDGV_DefautReponse.cs:163-174 : EstMissionTerminee = 0, les seuls proposes par le combo).
            if (a.Juge.Length == 0)
                erreurs.Add(new ChampEnErreur(ChampJuge, "Un juge est obligatoire pour chaque défaut de réponse."));
            else if ((idJuge = await InjonctionsIsurv.PersonneAsync(geste, "pcol.Juge", "Id", "Abrege", "EstActif", a.Juge, ct)) is null)
                erreurs.Add(new ChampEnErreur(ChampJuge, $"Le juge « {a.Juge} » est introuvable (son abrégé, actif)."));
            else if (!await JugeEnMissionAsync(geste, pc.Id, idJuge.Value, ct))
                erreurs.Add(new ChampEnErreur(ChampJuge, $"Le juge « {a.Juge} » n'est pas en mission sur la PC {pc.Numero} : seuls les juges en mission se choisissent."));
            if (a.Greffier.Length > 0 && (idGreffier = await InjonctionsIsurv.PersonneAsync(geste, "ref.GreffierAssermente", "Id",
                    "Abrege", "EstActif", a.Greffier, ct)) is null)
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
            if (string.IsNullOrWhiteSpace(codeDebiteur) || !await ExisteAsync(geste, "pcol.TypeEvenement", "Code", codeDebiteur.Trim(), ct))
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
            if (!await ExisteAsync(geste, "pcol.TypeEvenement", "Code", c, ct))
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
            if (string.IsNullOrEmpty(typeDecision) || !await ExisteAsync(geste, "pcol.TypeDecision", "Code", typeDecision, ct))
            {
                Ligne($"le type de décision du réglage {regType} n'existe pas dans la base du greffe.");
                return (null, erreurs);
            }
        }

        if (erreurs.Count > 0) return (null, erreurs);
        return (new Prevu(t, defaut, pc, code, nature.Trim(), acte.Trim(), qualifJurid, qualifProc, debiteur, idCabinet,
                          heure, classement, lieu, idJuge, idGreffier, a.DatePrevue, typeDecision, etat, codeDebiteur, codes) { Convocation = a.Convocation, ConvocationCreancier = a.ConvocationCreancier, SansEdition = a.SansEdition }, erreurs);
    }

    /// <summary>La civilite du mandataire du creancier : celle de sa fiche, sinon celle du fichier ; « » si elle manque, null sans mandataire.</summary>
    private static async Task<string?> CiviliteMandataireAsync(GesteEnCours geste, CreancesPcV2.Transitoire t, CancellationToken ct)
        => t.IdMandataire is { } id
            ? await RelancesRsurv.Scalaire(geste, "SELECT ISNULL(Civilite, '') AS Civilite FROM pcol.AvocatNomme WHERE Id = @id", ct, new SqlParameter("@id", id)) as string
            : t.Lignes.NomMand.Length > 0 ? t.Lignes.CiviliteMand : null;

    /// <summary>
    /// LES AVERTISSEMENTS d'une creance controlee, a confirmer avant l'integration (RIG v2 2026.6.6, #1840 et #1841 : OPE_CREANCES_CONTESTATION.cs:479-499,
    /// OPE_CREANCES_DEFAUT_REPONSE.cs:462-482, OPE_CREANCES_BASE.cs ConfirmerAvertissements) : la civilite « ND » n'est plus une erreur, l'agent passe outre.
    /// </summary>
    internal static async Task<List<ChampEnErreur>> AvertissementsAsync(GesteEnCours geste, CreancesPcV2.Transitoire t, CancellationToken ct)
    {
        const string Suite = " est « ND » : si vous ne la corrigez pas, l'affaire ne sera pas centralisée, Infogreffe la rejette.";
        static bool Nd(string? civilite) => string.Equals(civilite?.Trim(), "ND", StringComparison.OrdinalIgnoreCase);
        var nom = t.Nom.Length > 0 ? t.Nom : $"la créance transitoire n° {t.Id}";
        var avertis = new List<ChampEnErreur>();
        void Ligne(string qui) => avertis.Add(IssueGeste.Ligne(t.Id.ToString(CultureInfo.InvariantCulture), $"{nom} : la civilité du {qui}{Suite}"));
        if (Nd(t.Civilite)) Ligne("créancier");
        if (Nd(await CiviliteMandataireAsync(geste, t, ct))) Ligne("mandataire");
        return avertis;
    }

    /// <summary>
    /// ECRIT la creance : la demande, l'instance et ses parties, l'appel, les evenements (texte et editions), la facture (contestation), la
    /// decision (defaut), la transitoire. Rend ce qui a ete cree, ou le refus de l'etape (le socle annule le geste).
    /// </summary>
    /// <remarks><paramref name="articlesDuLot"/> : les articles de la contestation y vont, et la facture est celle du lot (<see cref="FacturerLotAsync"/>) ; null : la creance a sa facture (Expresso).</remarks>
    internal static async Task<(Integree? Integree, IssueGeste? Refus)> EcrireAsync(GesteEnCours geste, Prevu p, bool editionDuDebiteur,
                                                                                    CancellationToken ct, List<FacturationV2.ArticleDemande>? articlesDuLot = null)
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
        // Le client de la procedure, celui de la facture INTCREA : la facturation en masse d'une audience ne facture que les affaires qui en ont un
        // (IntegrationCreances._RenseignerClientAffaire, :552-560, RIG v2 2026.6.6, #1892). Sans client, l'affaire n'en prend pas.
        await geste.EcrireAsync("UPDATE rcs.Affaire SET Libelle = @libelle, IdClient = ISNULL(@client, IdClient) WHERE Id = @id", ct,
            new SqlParameter("@libelle", libelleAffaire), new SqlParameter("@client", System.Data.SqlDbType.Int) { Value = (object?)p.Pc.IdClient ?? DBNull.Value },
            new SqlParameter("@id", demande.IdAffaire));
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
        // Son numero est celui de l'affaire, ses numeros la procedure puis l'affaire (CreanceTransitoire.SauveImportation, :1074-1079) ; ses dossiers : la procedure (EditionCreances.cs:1110-1114),
        // et, plus bas, l'affaire et l'evenement de sa premiere edition. RIG_DEV, contestations depuis 2025 : 5 163 « 2P » sur 5 163 ; « 2J » et « 2V » sur les 4 236 qui ont des editions.
        await RattacherAsync(geste, demande, (p.Defaut ? "Défaut de réponse " : "Contestation créance ") + nom, instance.NumRole, $"{p.Pc.Numero} {instance.NumRole}",
                             DemandesRcs.Procedure, p.Pc.Id.ToString(CultureInfo.InvariantCulture), ct);

        // Ce que RIG v2 pose en plus de CreationV2.CreerInstanceAsync : la transitoire (INSTN_ID_CRTRA), la PC, l'etat VAX, les qualifications,
        // les references et l'adresse des parties (PRT_*), le representant du debiteur (PRT_ID_RPRTR = PRCLL_ID_RPRTR, mesure sur 497611). Le nom courant reste
        // « créancier # débiteur », celui de CreerInstanceAsync : depuis RIG v2 2026.6.6 l'integration ne le remplace plus par le seul creancier (IntegrationCreances.cs:235, :305).
        await geste.EcrireAsync("""
            UPDATE pcol.Instance SET IdCreanceTransitoire = @t, IdProcedure = @pc,
                   QualiteJuridiction = @qj, QualiteProcedure = @qp
            WHERE Id = @i
            """, ct, new SqlParameter("@t", t.Id), new SqlParameter("@pc", p.Pc.Id), new SqlParameter("@qj", p.QualifJuridiction),
            new SqlParameter("@qp", p.QualifProcedure), new SqlParameter("@i", idInstance));
        await Parties.ChangerCellesAsync(geste, idInstance, "D", new Dictionary<string, object?>
        {
            ["IdPostulant"] = idMandataire, ["IdAdresse"] = idAdresse, ["ModePresentation"] = idMandataire is null ? "A" : "R", ["ReferencesPartie"] = t.References,
            ["ReferencesMandataire"] = t.Lignes.RefMand,
        }, ct);
        await Parties.ChangerCellesAsync(geste, idInstance, "F", new Dictionary<string, object?> { ["IdAdresse"] = p.Debiteur.IdAdresse, ["IdEntreprise"] = p.Pc.IdEntreprise }, ct);
        // Le texte de l'acte et le debiteur presente « A » (Instance.ConstruireTexteActeSaisine, Instance.cs:3840-3863 ; Partie.cs:408).
        await EcrivainChangementJuge.CompleterInstanceAsync(geste, idInstance, p.Acte, t.DateActe ?? jour, ct);

        var traces = new List<TraceGeste>
        {
            new("affaire", $"l'instance {instance.TypeInstance} n° {instance.NumRole} de « {nom} »", idInstance.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Demande = demande.Numero, instance.NumRole, instance.NumRepGeneral, Code = p.Code.Valeur, Mode = mode }),
        };

        // L'appel au cabinet (contestation) : le cabinet de la saisie, le classement, l'heure ; etat « A » a la creation (AppelAffaire.cs:684).
        if (!p.Defaut && p.IdCabinet is { } cabinet)
        {
            var colApp = await RelancesRsurv.ColonnesAsync(geste, "pcol.AppelAffaire", ct);
            var appel = new Dictionary<string, object?>
            {
                ["IdInstance"] = idInstance, ["NumeroOrdre"] = (short)1, ["IdAudience"] = cabinet,
                ["TypeClassement"] = p.Classement, ["HeureAppel"] = p.Heure, ["EtatPreparation"] = "0", ["EtatRetour"] = "A",
            };
            var idAppel = await geste.InsererAsync("pcol.AppelAffaire", "Id", appel.Where(v => colApp.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            // La premiere audience est celle du premier appel (Instance.Sauve, Instance.cs:3928-3935).
            if ((await RelancesRsurv.ColonnesAsync(geste, "pcol.Instance", ct)).Contains("DatePremiereAudience"))
                await geste.EcrireAsync("UPDATE pcol.Instance SET DatePremiereAudience = (SELECT DateAudience FROM pcol.Audience WHERE Id = @a) WHERE Id = @i", ct,
                    new SqlParameter("@a", cabinet), new SqlParameter("@i", idInstance));
            traces.Add(new TraceGeste("affaire", $"l'appel du rôle {instance.NumRole} au cabinet {p.Classement} à {p.Heure}", idAppel.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Cabinet = cabinet, p.Classement, p.Heure, p.Lieu }));
        }

        // Les evenements (EvenementsProcedureV2.SurvenuAsync), leur texte (TexteSurvenu, comme DepotsPcV2 :358) et leurs editions (lot 20).
        var colEve = await RelancesRsurv.ColonnesAsync(geste, "pcol.Evenement", ct);
        var colCode = await RelancesRsurv.ColonnesAsync(geste, "pcol.TypeEvenement", ct);
        var evenements = new List<string>();
        var editions = 0;
        var nonRepris = new List<string>();
        var idsSurvenus = new List<(string Code, int Id)>();
        foreach (var codeEve in p.CodesEvenements)
        {
            var ecrit = await EvenementsProcedureV2.SurvenuAsync(geste, idInstance, codeEve, jour, avecFutur: false, ct);
            var developpe = colCode.Contains("LibelleDeveloppe")
                ? await RelancesRsurv.Scalaire(geste, "SELECT LibelleDeveloppe AS R_CODEEVEPRO_DEVELOPPE_EDIT FROM pcol.TypeEvenement WHERE Code = @c", ct,
                    new SqlParameter("@c", codeEve)) as string ?? ""
                : "";
            if (colEve.Contains("Texte"))
                await geste.EcrireAsync("UPDATE pcol.Evenement SET Texte = @t WHERE Id = @id", ct,
                    new SqlParameter("@t", DepotsPcV2.TexteSurvenu(jour, developpe)), new SqlParameter("@id", ecrit.IdSurvenu));
            // L'edition du debiteur (son evenement 2CONCECDEB) : sautee pour une contestation suivante du lot (voir debiteurSansEdition).
            var duDebiteur = codeEve == p.CodeEveDebiteur;
            var bilan = p.SansEdition || (debiteurSansEdition && duDebiteur)
                ? EditionsEvenement.Bilan.Vide
                : await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, ecrit.IdSurvenu, ct, retenu: duDebiteur ? p.Convoque : idMandataire is null ? null : p.ConvoqueCreancier);
            // Un choix qui ne convoque personne se refuse : la procedure n'a pas de dirigeant, ou le debiteur n'est pas un destinataire.
            if (duDebiteur && !p.SansEdition && !debiteurSansEdition && p.Convocation is DebiteurSeul or DirigeantSeul
                && await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_DESTINATAIRE IN ('PART_AVF', 'PART_F', 'PART_POF', 'DIR', 'PDIR')",
                                                 ct, new SqlParameter("@d", demande.Id)) is 0)
            {
                var personne = $"« {p.Convocation} » ne convoque personne sur la PC {p.Pc.Numero} : choisissez un autre destinataire.";
                return (null, IssueGeste.Refuser(personne, [new ChampEnErreur(ChampConvocation, personne)]));
            }
            // Les deux derniers dossiers de la demande, poses avec sa premiere edition : l'affaire (« 2J ») et l'evenement (« 2V »).
            if (editions == 0 && bilan.Editions.Count > 0)
                await EditionsV2.LierAsync(geste, demande.Id, null, [(DemandesRcs.Instance, idInstance.ToString(CultureInfo.InvariantCulture)), (DemandesRcs.Evenement, ecrit.IdSurvenu.ToString(CultureInfo.InvariantCulture))], ct);
            editions += bilan.Editions.Count;
            nonRepris.AddRange(bilan.NonRepris);
            evenements.Add(codeEve);
            idsSurvenus.Add((codeEve, ecrit.IdSurvenu));
        }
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
            if (articlesDuLot is not null) articlesDuLot.AddRange(articles);
            var (texteFacture, refusFacture) = articles.Count > 0 && articlesDuLot is not null ? ("à facturer avec le lot", null) : await FacturerAsync(geste, p.Pc, demande, articles, ct);
            if (refusFacture is not null) return (null, refusFacture);
            facture = texteFacture;
        }

        // La decision du defaut (ordonnance du juge-commissaire de non-reponse) : son type du reglage, sa date prevue, son juge et son greffier.
        string? decision = null;
        if (p.Defaut && p.TypeDecision is { } typeDecision)
        {
            var dec = await EcrivainMiseAuPointChambres.CreerDecisionAsync(geste, idInstance, instance.NumRole, typeDecision, p.DatePrevue, null, ct);
            await geste.EcrireAsync("UPDATE pcol.Decision SET IdJuge = @j, IdGreffierAssermente = @g WHERE Id = @id", ct,
                new SqlParameter("@j", (object?)p.IdJuge ?? DBNull.Value), new SqlParameter("@g", (object?)p.IdGreffier ?? DBNull.Value),
                new SqlParameter("@id", dec.Id));
            // L'ordonnance de la decision, rattachee a la demande de la creance (EditionCreances.cs:1266, decision.CreateDemandeEdition) :
            // la meme edition que les chambres (EditionDecisionAsync). Sans reglage d'edition pour le type, rien n'est pose (comme la V2).
            if (!p.SansEdition && await EcrivainMiseAuPointChambres.EditionDecisionAsync(geste, typeDecision, dec.NumeroSource, ct) is { } editionDecision)
            {
                await EditionsEvenementV2.DeposerAsync(geste, demande.Id, editionDecision, ct);
                editions++;
            }
            decision = $"{typeDecision}" + (p.DatePrevue is { } dp ? $", prévue le {dp:dd/MM/yyyy}" : "");
            traces.Add(new TraceGeste("affaire", $"la décision {typeDecision} du rôle {instance.NumRole}", dec.Id.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { Type = typeDecision, p.DatePrevue, Juge = p.IdJuge, Greffier = p.IdGreffier }));
        }

        // La transitoire integree : sa date d'insertion, son erreur effacee, ses fiches, et l'audience saisie (contestation) ou son etat (defaut).
        await CreancesPcV2.SauverProcedureAsync(geste, p.Pc.Id, t.NomDebiteur, ct);
        await geste.EcrireAsync("""
            UPDATE pcol.CreanceRecue SET IntegreeLe = @maintenant, NatureErreur = NULL, DateActe = ISNULL(@acte, DateActe),
                IdMandataire = @mandataire, IdAdresseCreancier = @adresse,
                IdAdresseMandataire = CASE WHEN @mandataire IS NULL THEN IdAdresseMandataire ELSE ISNULL(@adresseMand, IdAdresseMandataire) END,
                EtatCreance = CASE WHEN @defaut = 1 THEN @etat ELSE EtatCreance END
            WHERE Id = @id
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", t.Id),
            new SqlParameter("@mandataire", (object?)idMandataire ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
            new SqlParameter("@adresse", (object?)idAdresse ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
            new SqlParameter("@adresseMand", (object?)idAdresseMand ?? DBNull.Value) { SqlDbType = System.Data.SqlDbType.Int },
            new SqlParameter("@defaut", p.Defaut ? 1 : 0), new SqlParameter("@etat", p.EtatCreance),
            new SqlParameter("@acte", System.Data.SqlDbType.DateTime2) { Value = (object?)t.DateActe ?? DBNull.Value });
        if (!p.Defaut && p.IdCabinet is { } idCabinetCreance)
            await EcrireAudienceAsync(geste, t.Id, idCabinetCreance, p.Heure, p.Classement, p.Lieu, ct);

        var trace = new TraceGeste("affaire", $"la créance transitoire n° {t.Id} ({nom})", t.Id.ToString(CultureInfo.InvariantCulture), "a modifie", null,
            new { Mode = mode, Instance = instance.NumRole, Demande = demande.Numero });
        return (new Integree(mode, nom, idInstance, instance.NumRole, instance.NumRepGeneral, demande, evenements, editions, debiteurSansEdition,
                             nonRepris, facture, decision, trace), null);
    }

    /// <summary>La facture des <paramref name="articles"/> au client de la procedure, sur <paramref name="demande"/> ; aucun article : aucune facture.</summary>
    private static async Task<(string Facture, IssueGeste? Refus)> FacturerAsync(GesteEnCours geste, CreancesPcV2.Pc pc, DemandeCreee demande,
        IReadOnlyList<FacturationV2.ArticleDemande> articles, CancellationToken ct)
    {
        if (articles.Count == 0) return ("sans facture (aucun article à facturer sur les évènements)", null);
        if (pc.IdClient is null)
            return ("", IssueGeste.Refuser(IssueGeste.Champ("", "Client de la facture", $"La procédure {pc.Numero} n'a pas de client (compte PC) : la facture de la contestation ne peut pas partir.")));
        var (preparation, refusFacture) = await FacturationV2.PreparerAsync(geste, null, "INTCREA", [.. articles], geste.Maintenant.Date, inpi: false, ct, clientParDefaut: pc.IdClient);
        if (preparation is null) return ("", refusFacture);
        var (ecrite, _, refusEcriture) = await FacturationV2.EcrireAsync(geste, preparation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
        if (refusEcriture is not null) return ("", IssueGeste.Refuser(refusEcriture));
        return (ecrite is null ? "facture non écrite" : $"facture écrite ({articles.Count} article{(articles.Count > 1 ? "s" : "")})", null);
    }

    /// <summary>Un lot : les contestations, ou les defauts de reponse, d'une procedure integres ensemble. Listes : les listes des contestations posees ; SansListe : pourquoi il n'y en a pas.</summary>
    internal sealed record Lot(DemandeCreee Demande, string Nom, bool Defaut, string Facture, int Listes, string? SansListe);

    /// <summary>
    /// LA DEMANDE DU LOT (OPE_CREANCES_CONTESTATION.cs:327-337 ; OPE_CREANCES_DEFAUT_REPONSE.cs:319-329) : « Contestations de N créances pour <procedure> », validee, au numero de la procedure.
    /// Elle porte la liste des contestations jointe a la convocation du debiteur (EditionCreances.cs:1298, _demandeProcessus) et la facture des evenements (Processus.facture). RIG_DEV : 589 depuis 2025.
    /// </summary>
    internal static async Task<(Lot? Lot, IssueGeste? Refus)> EcrireLotAsync(GesteEnCours geste, CreancesPcV2.Pc pc, bool defaut, IReadOnlyList<Integree> integrees,
        IReadOnlyList<FacturationV2.ArticleDemande> articles, CancellationToken ct)
    {
        var (demande, nom, refus) = await CreancesPcV2.DemandeDuLotAsync(geste, defaut ? "Défauts de réponse" : "Contestations", integrees.Count, pc.Id, pc.Numero, ct);
        if (demande is null) return (null, IssueGeste.Refuser(refus ?? "La demande du lot n'a pas pu être créée."));
        if (defaut) return (new Lot(demande, nom, true, "", 0, null), null);
        var (facture, refusFacture) = await FacturerAsync(geste, pc, demande, articles, ct);
        if (refusFacture is not null) return (null, refusFacture);
        var (listes, sansListe) = await Editions.ListeCreancesContestees.PoserAsync(geste, [.. integrees.Select(i => i.Demande.Id)], [.. integrees.Select(i => i.IdInstance)], ct, demande.Id);
        return (new Lot(demande, nom, false, facture, listes, sansListe), null);
    }

    /// <summary>L'audience ecrite SUR LA CREANCE (CRTRA_ID_CAB, CRTRA_HEURE_CONVOC, CRTRA_TYPE_CLASSEMENT, CRTRA_LIEU_CONTEST_CREANCE) : la meme
    /// ecriture pour la saisie (SaisirAudienceAsync) et pour l'integration (EcrireAsync), qui la reecrit telle que PreparerAsync l'a controlee.</summary>
    private static async Task EcrireAudienceAsync(GesteEnCours geste, int idCreance, int idCabinet, string heure, string classement, string lieu,
                                                  CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE pcol.CreanceRecue SET IdAudience = @cab, HeureConvocation = @heure, TypeClassement = @classement,
                LieuConvocation = @lieu WHERE Id = @id
            """, ct, new SqlParameter("@cab", idCabinet), new SqlParameter("@heure", heure), new SqlParameter("@classement", classement),
            new SqlParameter("@lieu", lieu), new SqlParameter("@id", idCreance));
    }

    /// <summary>Le code affaire d'admission (ETCREA_CODE_AFFAIRE) : ses qualifications servent le defaut de reponse (RIG v2 : QualifJurid).</summary>
    private static async Task<string?> ReglageCodeAdmission(GesteEnCours geste, CancellationToken ct)
        => (await CreationPcV2.ParametreAsync(geste, RegCodeAdmission, ct))?.Trim() is { Length: > 0 } c ? c : null;

    /// <summary>Les qualifications de juridiction et de procedure d'un code affaire (R_CODEAFFAIR_QUALIF_*) ; null si la base ne les porte pas.</summary>
    internal static async Task<(string? Jurid, string? Proc)> QualifsAsync(GesteEnCours geste, string codeAffaire, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "pcol.TypeAffaire", ct);
        if (!colonnes.Contains("QualiteJuridiction") || !colonnes.Contains("QualiteProcedure")) return (null, null);
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) QualiteJuridiction AS R_CODEAFFAIR_QUALIF_JURIDICTION, QualiteProcedure AS R_CODEAFFAIR_QUALIF_PROCEDURE FROM pcol.TypeAffaire WHERE Code = @c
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

    /// <summary>Vrai si le juge est en mission sur la PC (pcol.JugeDesigne) : le juge d'un defaut se choisit parmi eux
    /// (UltDGV_DefautReponse.cs:163-174, le combo « Juge » ne propose que ceux-la).</summary>
    private static async Task<bool> JugeEnMissionAsync(GesteEnCours geste, int idPc, int idJuge, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM pcol.JugeDesigne WHERE IdProcedure = @pc AND IdMagistrat = @juge AND ISNULL(EstMissionTerminee, 0) = 0
            """, ct, new SqlParameter("@pc", idPc), new SqlParameter("@juge", idJuge));
        return await r.ReadAsync(ct);
    }
}
