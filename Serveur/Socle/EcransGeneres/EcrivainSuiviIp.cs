using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurSuiviIp;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Suivi des injonctions de payer » (PROC_IPSUIVI ; « Modification et suivi des injonctions de payer » dans RIG v2, PROCESSUS_ET_FONCTIONALITE) : « Valider » sur la fiche d'UNE injonction de payer (Id = l'instance IP, la cle de
/// LecteurSuiviIp.cs) enregistre la date saisie -- desistement, signification (et « à personne »), certificat de non-opposition,
/// opposition, reception de la LRAR, provision -- ou le 2e executoire, comme RIG v2 : l'evenement attendu SURVIENT (ou EXPIRE hors
/// delai), l'evenement suivant est cree, l'opposition est enrolee au fond ou une OP de caducite ouverte, les editions partent en
/// file. Mode d'emploi : EcrivainEcran.cs. Plan « RIG v3 100 % fonctionnel », lot 8, 27/11/2026.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_IPSUIVI\Etape\OPE_IPSUIVI.cs -- le choix du traitement
/// (_TypeTraitement, :168-226), les dates saisies (ult_Signification_ChangementValeur :2769-2875, ult_Opposition_ChangementValeur
/// :2877-2935, ult_Certif_Non_Opposition_ChangementValeur :2950-3017, ult_Provision_ChangementValeur :3029-3240), leurs controles
/// (VerifierSaisie, :2696-2766), les traitements de PreparerObjectsEtEditions (:1762-2140), les grisages du chargement (Remplir_IP,
/// :845-1125, et _VerifierCoherenceIP, :1149-1160), une seule date par validation (_SetULTsAccessibility, :1196-1250, sauf
/// signification + certificat, :101-103), la note (:2150) et les demandes validees (MajListeDemande, :2492-2520, :2606-2608) ; le
/// moteur des evenements de RigMetier (JUDICIAIRE\EvenementProcedure.cs : PasserEnSurvenuEveProFutur :1968-1997,
/// creationEvenementFutur :1769-1810 ; les delais du futur, Fonctions diverses\Outils.cs:520-565) ; l'OP sur l'IP :
/// Instance.CreateInstanceOPSurIP (EcrivainSurveillanceIp.CreerOpAsync) ; les editions : EditionsEvenement.cs.
///
/// CONTROLES, dans l'ordre de RIG v2, avant toute ecriture (un refus n'ecrit rien) :
///   1. l'instance est une IP de la base (InstanceIP_EnCours n'accepte qu'une IP, :135-143) ; le verrou de RIG v2 (VerrouDemandeV2) ;
///   2. les alertes de Remplir_IP au mot pres (:976-1050) : desistement survenu, IP europeenne, IP rejetee ; decision sans date --
///      « Date de la décision vide, vous devez aller en ORDOSIGN. » sauf pour le desistement (:1004-1013) ; opposition enrolee (instance
///      TIP1 jointe, :1014-1021) ; aucun evenement futur (:1024-1050) ; une IP close (evenement de fin survenu, :1112-1114) ; les
///      anomalies de _VerifierCoherenceIP (futurs de l'autre loi, plusieurs futurs du meme type) ;
///   3. les dates et les cases que RIG v2 laisse saisir sur CETTE IP (Modifiable de la fiche, ZonesModifiables) ; une seule date a
///      la fois (le 2e executoire compte comme une date : il est grise des qu'une date est saisie) ;
///   4. les controles de saisie, au mot pres (VerifierSaisie) ; « Date incorrect » pour le desistement (:1764-1767) ; l'OP de
///      caducite exige son juge (Juge.GetJuge(Convert.ToInt32(ult_Juge.Valeur)), :2070) et son code affaire IPCADSO, l'enrolement
///      au fond le code affaire TIP1 (codeAffaireInsJ, :95) et son APPEL A L'AUDIENCE, obligatoire (AppelAuFondAsync : une audience
///      existante du greffe, a venir, designee par sa date, son heure et sa chambre ; le type de classement, de TIP1 par defaut) ;
///      l'audience saisie hors enrolement au fond est refusee (RIG v2 ne la montre qu'avec « Enrôlement » cochee, :3211-3228).
///
/// CE QUI S'ECRIT (loi « nouvelle » = decision acceptee rendue a partir du 01/03/2022, DecisionJudiciaireExtentions.cs:13, :29-34) :
///   Desistement   : l'evenement IPDESIN SURVENU a la date (:1768-1770) ; la note « Information » completee de « Désistement »
///                   (:3307-3310) ;
///   Signification : l'evenement attendu IPSIGNIF (nouvelle loi) ou ISIGNI SURVIENT a la date, « à personne » pose (cree s'il
///                   n'est pas attendu, :2795-2803) ; son evenement suivant est cree (IPCERTNOPP, IOIP...) sauf si une opposition
///                   ou un certificat est deja survenu ou un certificat deja attendu (:2809-2822) ;
///                   ANCIENNE LOI, APRES SA DATE MAXI, sans opposition : l'IP est NON AVENUE (:1836-1873) -- la signification attendue
///                   EXPIRE ; avec le reglage IP_NONAVENUE_EVT_SI_PAS_ENROLER_OP, l'evenement du reglage (+ « LR » avec « Envoi en
///                   LRAR », + « R » avec « Envoi en LR ») survient du jour, lie a elle (_CreerEvenementPourEdition, :2176-2190) ;
///                   sans reglage, son code « expire » (IPNAV ; + « LR » s'il existe et qu'un envoi est coche, :1856-1862). « Enrôler
///                   une OP » n'est jamais montre pour une signification (seule la provision le rend visible, :3065) : pas d'OP ici.
///                   NB : dans RIG v2 tel qu'il est, le gestionnaire de saisie (:2790-2819) fait deja survenir la signification
///                   attendue, et ce traitement (:1820-1822) dereference alors un futur introuvable (NullReferenceException) ; la
///                   V3 applique la branche ecrite, dans les delais comme hors delai ;
///   Certificat    : l'evenement IPCERTNOPP attendu SURVIENT (ou est cree survenu) ; l'opposition IPOPOS attendue EXPIRE
///                   (:1887-1910) ;
///   Opposition    : l'evenement attendu IPOPOS (nouvelle loi) ou IOIP SURVIENT avec son suivant (IPAROPOS) ; le certificat attendu
///                   EXPIRE (:2894-2925, :1962-1970). Apres la date maxi de l'ancienne loi, RIG v2 cherche l'opposition FUTURE a la
///                   date saisie pour la faire expirer (:1926-1940) : le gestionnaire de saisie l'a deja fait survenir (:2908-2925),
///                   la recherche ne trouve rien et l'opposition est enregistree comme dans les delais -- la V3 fait de meme ;
///   Reception LRAR: l'evenement attendu IAROIP / IPAROPOS SURVIENT, avec son suivant (la provision attendue) si aucune provision
///                   n'est survenue (:1981-2024) ;
///   Provision     : DANS LES DELAIS (au plus la date prevue de la provision attendue, controle_date :2658-2668 ; ou « Dans les
///                   délais » cochee, :2031) -- sans juridiction exterieure et « Enrôlement » cochee, l'opposition est ENROLEE AU FOND
///                   (:2033-2052, l'instance preparee :3097-3135) : une affaire et sa demande OIPE validee (nom, indicatif, numeros
///                   « role J role IP », lien 2J, :2497-2504) ; l'instance du code affaire TIP1 (nature de l'IP, nature particuliere et
///                   acte du code, acte a la date d'opposition sinon du jour, saisine et enrolement du jour, role de la serie du code
///                   et repertoire JGAFF, :1556-1561), jointe a l'IP ; ses chefs de demande et ses parties dupliques (demandeurs
///                   « DOIP », defendeurs « FOIP ») ; son appel n° 1 a l'audience saisie (section « Audience », AppelAuFondAsync) ;
///                   ses evenements de creation survenus du jour, et leurs editions sur la demande OIPE. Avec une juridiction exterieure, la note recoit « Dossier à renvoyer à la nouvelle juridiction » (:3086-3092).
///                   Puis la provision attendue (IPCONSOPOS / ICONSOIP) SURVIENT a la date (creee si absente), sans suivant, et ses
///                   editions ; forcee, la note recoit « Date de provision forcée, malgré Caducité » (:3230-3232) ;
///                   HORS DELAI : CADUCITE, la note recoit « Caducité » (:3054-3056) -- avec le reglage
///                   IP_CADUCITE_EVT_SI_PAS_ENROLER_OP, la provision attendue expire et l'evenement du reglage (+ « LR » / + « R »)
///                   survient (:2082-2090) ; sans reglage et « Enrôler une OP » cochee, l'OP « IPCADSO » est ouverte sur l'IP (juge,
///                   greffier, date prevue : CreateInstanceOPSurIP, :2060-2078) et la provision expire avec son code « expire »
///                   (IPCAD) ; decochee, elle expire seulement avec son code « expire » (:2094-2097) ;
///   2e executoire : « 2ème exécut. » cochee, l'evenement IPEXECU2 (IPEXECU2LR avec « Envoi en LRAR ») survient du jour, avec ses
///                   editions (:2101-2111). RIG v2 met ce traitement deux fois dans sa liste (:205-208 et :220-223) et cree donc deux
///                   evenements : la V3 n'en cree qu'un ;
///   et toujours : les EDITIONS de l'evenement survenu (CreateDemandeEdition ; EditionsEvenement.cs) et la v2.DEMANDE « IPSUIVI »
///   validee, liee a l'IP (2J). Un evenement suivant porte le numero source de celui qui l'a cree (EVNPR_NUMERO_SOURCE_EP_LIE) et
///   les dates du code (mois, jours ou semaines de CODE_EVE_PRO apres la date survenue).
///
/// AJOUTS DU LOT 9 du plan-0b5d53ce (03/12/2026) :
///   - LA FACTURE ET L'ENCAISSEMENT (le bouton FACTURATION, coche d'office quand la facture est possible, ActualiserFacture :1368-1425 ;
///     DoGenererLesArticles :2306-2349 ; EncaissementProvision :1183-1190) : la provision recue A TEMPS facture l'opposition
///     (Instance.ListeOppositionIPGreffe, RigMetier\JUDICIAIRE\Instance.cs:5568-5605 : 16-IPOPPDR, 16-IPOPPSUP par demandeur au-dela
///     du premier, 16-IPOPPREP par demandeur represente ; 16-IPOPPHR avec une juridiction exterieure), le certificat de non-opposition
///     ses articles CEP_ARTICLE (_hasArticlesIPCERTNOPP :476, EvenementProcedure.CreateArticles :2451-2492) ; la facture va a la demande
///     OIPE de l'instance au fond quand l'opposition est enrolee (demandeInstanceJ, :1506-1513), sinon a la demande IPSUIVI ; le reglage
///     IP_OPPOSITION_TYPE_FACTURATION_CLIENT_DIVERS / _EN_COMPTE (ou IP_CERTIF_NON_OPPOSITION_...) a « R » l'empeche (:1405-1414) ;
///     « Facturation › Facturer = non » decoche le bouton. Le client propose est le premier demandeur (PositionnerCombo « DOIP »,
///     EcrivainInjonctionsDePayer.ClientProposeAsync) ; FacturationV2.cs controle, tarife, ecrit la facture et l'encaissement saisi ;
///   - LE COMMENTAIRE DE L'APPEL (ULTCommAudience -> APPAF_NOTE_AUDIENCE, OPE_APP_AFFAIRE_AUDIENCE.cs:147) ;
///   - L'AUDIENCE ABSENTE : sans audience au jour saisi, RIG v2 ouvre la creation d'audience (PROC_AUDIENCE, OPE_APP_AFFAIRE_AUDIENCE.cs:
///     384-420, date, heure et chambre transmises) : avec « Audience › Type d'audience », la V3 joue le geste « Créer une audience »
///     (EcritureAudiences, ses controles et son doublon) dans la transaction, puis y appelle l'instance ;
///   - LES MOTS DIRECTEURS de l'instance au fond (insJ.GenererMotDirecteur, :1570-1576) et de l'OP de caducite (insOp, :1580-1586,
///     EcrivainSurveillanceIp.CreerOpAsync) : MotsDirecteursV2.cs ;
///   - LE TABLEAU RECAPITULATIF (MajListeDemande, :2520-2600 : la ligne de l'IP validee, ses 14 colonnes, ajoutee a la liste
///     ETP_LISTESUIVI de la session) : la ligne est rendue dans le message du geste et sa trace ;
///   - les dates en faute passent en ROUGE (le champ et son message ; lot 1 du plan).
///
/// LA PIECE DE L'ACTE (lot 9 du plan-0b5d53ce, 03/12/2026 ; opE_GESTION_DOC_GED et opE_SCAN, :3378-3463) : avec la signification ou
/// l'opposition dont le code prend une piece (R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES : IOIP, IPOPOS dans RIG_DEV), « Pièce numérisée »
/// cochee d'office ; l'evenement porte la piece (EVNPR_AVEC_PIECE_NUMERISE) et, sans piece scannee, le CODE-BARRE de la piece a numeriser
/// part en file d'edition avant ses maquettes (GenerateCodeBarre, :1727-1799 ; EditionsEvenement.cs -- 1 127 « Code barre : IPOPOS » en
/// IPSUIVI dans RIG_DEV). Une « Pièce scannée » (un document oceriser) est posee pour l'archivage DIFFERE de RIG v2 (_TraitementDocOcDiffere,
/// :2455-2488 : PoserPieceScanneeAsync) ; non marquee OCR, RIG v2 l'archive sur le moment (_TraitementDocOcSansOCR, :2393-2453, par son
/// service de fichiers) et la V3 la pose dans la meme file marquee sans OCR, que le batch archive tel quel (DocumentScanneAsync).
/// Decochee : ni piece ni code-barre.
///
/// LE TITRE EXECUTOIRE du 2e executoire (TrtTitreExecu, :2139-2141, :2192-2230) : sans ordonnance numerisee, RIG v2 previent (« L'ordonnance
/// n'a pas été numérisée. Le titre exécutoire ne pourra pas être édité. », :2215) et cree l'evenement -- la V3 de meme. Avec elle, la
/// reedition (formule du 2e executoire, OPE_IPSUIVI.cs:2221-2297 ; formule et sceau sur le PDF VidiGED, VidigedIndex.cs:324-436) est
/// faite par TitreExecutoireV2 (lot 20 du plan-0b5d53ce, 04/12/2026), apres les editions de l'evenement, au document interne ; une
/// erreur met « 2ème exécut. » en rouge avec sa cause, rien n'est ecrit ; un document absent de VidiGED est nomme. Ce que les editions
/// ne reprennent pas est dit par EditionsEvenement.
/// </summary>
internal sealed class EcrivainSuiviIp : IEcrivainEcran
{
    public string Procedure => "PROC_IPSUIVI";
    public string Ecran => "Suivi des injonctions de payer";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    /// <summary>« Date incorrect » : l'erreur de la date de desistement (OPE_IPSUIVI.cs:1782), au mot pres.</summary>
    internal const string DateIncorrecte = "Date incorrect";

    /// <summary>L'alerte de Remplir_IP sans evenement futur (OPE_IPSUIVI.cs:1031), au mot pres.</summary>
    internal const string AucunFutur = "Aucun évènement futur, traitement impossible en IPSUIVI vous devez aller en MJUD.";

    private const string UneSeuleDate =
        "Une seule date par validation : RIG v2 grise les autres dès qu'une date est saisie (OPE_IPSUIVI.cs:1196-1250), sauf la signification avec le certificat de non-opposition (:101-103).";

    private static readonly string[] Dates = [ChampSignification, ChampOpposition, ChampAr, ChampProvision, ChampCertificat, ChampDesistement];

    private static bool Coche(string v) => v.ToLowerInvariant() is "oui" or "true" or "1";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // 1. L'IP et le verrou.
        if (geste.Demande.Ids is not [var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            return IssueGeste.Refuser($"Injonction de payer introuvable dans la base du greffe ({string.Join(", ", geste.Demande.Ids)}).");
        var colIns = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        var colEve = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        EtatIp? etat = null;
        await using (var r = await geste.LireAsync(RequeteEtat(colIns, verrouiller: true), ct, new SqlParameter("@id", n)))
            if (await r.ReadAsync(ct)) etat = EtatDe(r);
        if (etat is null) return IssueGeste.Refuser($"Injonction de payer introuvable dans la base du greffe ({id}).");
        etat = etat with { Exterieure = await EditionsEvenement.OppositionExterieureAsync(geste, n, ct) };
        if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Instance", VerrouDemandeV2.SequenceurInstance, id, ct) is { } verrou)
            return IssueGeste.Refuser(verrou);

        // Les saisies : les champs des actes et des options, par libelle (et la section de chacun, pour les messages).
        var saisies = new Dictionary<string, string>(StringComparer.Ordinal);
        var sections = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (cle, valeur) in geste.Demande.Valeurs)
        {
            var (section, champ) = ChampsSaisis.FirstOrDefault(c => GesteEcran.Cle(SectionActes, c) == cle) is { } a ? (SectionActes, a)
                                 : ChampsOptions.FirstOrDefault(c => GesteEcran.Cle(SectionOptions, c) == cle) is { } o ? (SectionOptions, o)
                                 : ChampsAudience.FirstOrDefault(c => GesteEcran.Cle(SectionAudience, c) == cle) is { } au ? (SectionAudience, au)
                                 : ChampsFacturation.FirstOrDefault(c => GesteEcran.Cle(FacturationV2.Etape, c) == cle) is { } fa ? (FacturationV2.Etape, fa)
                                 : ChampsPiece.FirstOrDefault(c => GesteEcran.Cle(SectionPiece, c) == cle) is { } pi ? (SectionPiece, pi)
                                 : ("", (string?)null);
            if (champ is null) return IssueGeste.Refuser($"« {cle} » n'est pas une date de la fiche que RIG v2 laisse saisir.");
            saisies[champ] = valeur.Trim();
            sections[champ] = section;
        }
        string Saisie(string champ) => saisies.TryGetValue(champ, out var v) ? v : "";
        var executoire2 = Coche(Saisie(ChampExecutoire2));
        var dates = saisies.Keys.Where(c => Dates.Contains(c)).ToList();
        if (dates.Count == 0 && !executoire2)
            return IssueGeste.Refuser(saisies.ContainsKey(ChampAPersonne)
                ? $"« {ChampAPersonne} » se saisit avec la date de signification (OPE_IPSUIVI.cs:2861-2864)."
                : "Aucune date saisie.");
        foreach (var c in dates)
            if (saisies[c].Length == 0) return Rouge(SectionActes, c, CreationV2.Obligatoire($"{SectionActes} › {c}"));

        // 2. Les alertes de Remplir_IP.
        if (etat.Desiste) return IssueGeste.Refuser("Désistement IP, traitement impossible en IPSUIVI vous devez aller en MJUD.");
        if (etat.Europeenne) return IssueGeste.Refuser("Injonction de payer européenne, traitement impossible en IPSUIVI vous devez aller en MJUD.");
        if (!etat.Accepte) return IssueGeste.Refuser("IP rejetée, traitement impossible en IPSUIVI vous devez aller en MJUD.");
        if (etat.DateDecision is null && (executoire2 || dates.Any(c => c != ChampDesistement)))
            return IssueGeste.Refuser("Date de la décision vide, vous devez aller en ORDOSIGN.");
        if (etat.DateDecision is not null)
        {
            if (etat.OppositionEnrolee is { } tip1) return IssueGeste.Refuser($"Opposition à injonction de payer enrôlée sous le numéro : {tip1}.");
            if (etat.NbFuturs == 0) return IssueGeste.Refuser(AucunFutur);
            if (etat.Fin) return IssueGeste.Refuser("L'IP est close (événement de fin survenu) : RIG v2 grise toutes ses dates (OPE_IPSUIVI.cs:1112-1114).");
            if (Anomalies(etat) is { Count: > 0 } anomalies)
                return IssueGeste.Refuser($"Vous devez corriger {(anomalies.Count > 1 ? "les anomalies" : "l'anomalie")} ci-dessous en MJUD : "
                                          + Environment.NewLine + string.Join(Environment.NewLine, anomalies));
        }

        // 3. Les dates et les cases que RIG v2 laisse saisir ; une date a la fois.
        var modifiables = ZonesModifiables(etat);
        foreach (var c in saisies.Keys)
            if (!modifiables.Contains(c))
                return Rouge(sections[c], c, $"« {sections[c]} › {c} » n'est pas modifiable sur cette IP : RIG v2 la grise (OPE_IPSUIVI.cs:976-1120).");
        var traitements = dates.Count + (executoire2 ? 1 : 0);
        if (traitements > 1 && !(dates.Count == 2 && !executoire2 && dates.Contains(ChampSignification) && dates.Contains(ChampCertificat) && etat.NouvelleLoi))
            return IssueGeste.Refuser(UneSeuleDate);

        // 4. Les controles de saisie.
        DateTime? Lue(string champ) => saisies.TryGetValue(champ, out var v) ? AudiencesV2.Date(v) : null;
        foreach (var c in dates)
            if (Lue(c) is null) return Rouge(SectionActes, c, c == ChampDesistement ? DateIncorrecte : $"« {SectionActes} › {c} » : date illisible ({saisies[c]}).");
        var dateIp = etat.DateIp?.Date;
        var signification = Lue(ChampSignification) ?? etat.Signification;
        var opposition = Lue(ChampOpposition) ?? etat.Opposition;
        var lrar = Coche(Saisie(ChampLrar));
        var lr = !lrar && Coche(Saisie(ChampLr));
        if (Lue(ChampDesistement) is { } desistement && dateIp is { } dip0 && desistement < dip0) return Rouge(SectionActes, ChampDesistement, DateIncorrecte);
        DateTime? nonAvenueApres = null;
        if (Lue(ChampSignification) is { } s)
        {
            if (dateIp is { } dip && s < dip) return Rouge(SectionActes, ChampSignification, "La date de signification ne peut pas être inférieure à la date de l'IP");
            if (opposition is { } o && s > o) return Rouge(SectionActes, ChampSignification, "La date de signification ne peut pas être supérieure à la date d'opposition");
            // _DateSaisieSuperieurDatemaxi(ult_Signification) d'une IP de l'ancienne loi sans opposition (:1823-1836).
            if (!etat.NouvelleLoi && !etat.OppositionSurvenue && etat.Opposition is null && etat.MaxiSignification is { } maxi && s > maxi) nonAvenueApres = maxi;
        }
        if (Lue(ChampCertificat) is { } cert && dateIp is { } dip2 && cert < dip2)
            return Rouge(SectionActes, ChampCertificat, "La date du certificat de non opposition ne peut pas être inférieure à la date de l'IP");
        if (Lue(ChampOpposition) is { } op)
        {
            if (dateIp is { } dip && op < dip) return Rouge(SectionActes, ChampOpposition, "La date de l'opposition ne peut pas être inférieure à la date de l'IP");
            if (signification is { } sg && op < sg) return Rouge(SectionActes, ChampOpposition, "La date de l'opposition ne peut pas être inférieure à la date de la signification");
        }
        if (Lue(ChampAr) is { } ar)
        {
            if (dateIp is { } dip && ar < dip) return Rouge(SectionActes, ChampAr, "La date de réception du LRAR ne peut pas être inférieur à la date de l'IP");
            if (opposition is { } o && ar < o) return Rouge(SectionActes, ChampAr, "La date de réception du LRAR ne peut pas être inférieur à la date de l'opposition");
            if (etat.Provision is { } pv && ar > pv) return Rouge(SectionActes, ChampAr, "La date de provision ne peut pas être supérieur à la date de réception du LRAR");
        }

        // La provision : dans les delais ou caduque, et ce qu'il faut pour l'enrolement au fond ou l'OP de caducite (lu AVANT d'ecrire).
        var provision = Lue(ChampProvision);
        var horsDelai = false;
        CodeTip1? codeJ = null;
        AppelAuFond? appelJ = null;
        EcrivainSurveillanceIp.CodeOp? codeOp = null;
        EcrivainSurveillanceIp.Juge? juge = null;
        int? idGreffier = null;
        DateTime? datePrevue = null;
        var reglages = await EcrivainSurveillanceIp.ReglagesAsync(geste, ct);
        if (provision is { } dpv)
        {
            if (dateIp is { } dip && dpv < dip) return Rouge(SectionActes, ChampProvision, "La date de la provision ne peut pas être inférieure à la date de l'IP");
            if (etat.ReceptionAr is { } ar0 && dpv < ar0) return Rouge(SectionActes, ChampProvision, "La date de la provision ne peut pas être inférieure à la date de réception du LRAR");
            horsDelai = etat.MaxiProvision is { } mp && dpv > mp && !Coche(Saisie(ChampDansLesDelais));
            // fix-ok: mesure le 27/11/2026 (controle final du lot 8) -- la provision etait refusee « pas encore » alors que RIG v2
            // l'enregistre (:2028-2100) ; enrolement au fond, caducite, non-avenue et 2e executoire s'ecrivent desormais ici.
            var enrolerJ = !horsDelai && !etat.Exterieure && (!saisies.ContainsKey(ChampEnrolement) || Coche(Saisie(ChampEnrolement)));
            if (enrolerJ)
            {
                codeJ = await CodeTip1Async(geste, ct);
                if (codeJ is null)
                    return IssueGeste.Refuser("Le code affaire « TIP1 » est absent ou incomplet dans la base du greffe (type de numéro de rôle, type d'instance) : RIG v2 y enrôle l'opposition au fond (OPE_IPSUIVI.cs:95, :3098). Rien n'est enregistré.");
                // L'appel a l'audience de l'instance au fond, obligatoire (en tete du fichier).
                var (appel, refusAppel) = await AppelAuFondAsync(geste, Saisie, codeJ, ct);
                if (appel is null) return refusAppel!;
                appelJ = appel;
            }
            if (horsDelai && reglages.Caducite is null && (!saisies.ContainsKey(ChampEnrolerOp) || Coche(Saisie(ChampEnrolerOp))))
            {
                if (Saisie(ChampJuge).Length == 0) return Rouge(SectionOptions, ChampJuge, CreationV2.Obligatoire($"{SectionOptions} › {ChampJuge}"));
                var idJuge = await InjonctionsIsurv.PersonneAsync(geste, "v2.JUGE", "JUG_ID_JUG", "JUG_ABREGE", "JUG_ACTIF", Saisie(ChampJuge), ct);
                if (idJuge is null)
                    return Rouge(SectionOptions, ChampJuge, $"Le juge « {Saisie(ChampJuge)} » n'est pas utilisable en saisie dans la base du greffe (abrégé inconnu, en double ou inactif).");
                if (Saisie(ChampGreffier) is { Length: > 0 } abregeGreffier)
                {
                    idGreffier = await InjonctionsIsurv.PersonneAsync(geste, "v2.GREFFIER_ASSERMENTE", "GRASS_ID_GRASS", "GRASS_ABREGE", "GRASS_ACTIF", abregeGreffier, ct);
                    if (idGreffier is null)
                        return Rouge(SectionOptions, ChampGreffier, $"Le greffier « {abregeGreffier} » n'est pas utilisable en saisie dans la base du greffe (abrégé inconnu, en double ou inactif).");
                }
                if (Saisie(ChampDatePrevue) is { Length: > 0 } dp)
                {
                    if (AudiencesV2.Date(dp) is not { } d) return Rouge(SectionOptions, ChampDatePrevue, $"« {SectionOptions} › {ChampDatePrevue} » : date illisible ({dp}).");
                    datePrevue = d;
                }
                codeOp = await EcrivainSurveillanceIp.CodeOpAsync(geste, "IPCADSO", ct);
                juge = await EcrivainSurveillanceIp.JugeAsync(geste, idJuge.Value, ct);
                // Le message enveloppe de RIG v2 quand l'OP ne peut pas etre creee (Instance.cs:3527).
                if (codeOp is null || juge is null) return IssueGeste.Refuser($"Problème à la création de l'OP pour l'instance {etat.Role}.");
            }
        }
        // Hors enrolement au fond (pas de provision, provision hors delai, « Enrôlement » decochee), RIG v2 cache l'audience.
        if (appelJ is null && saisies.Keys.FirstOrDefault(c => sections[c] == SectionAudience) is { } horsEnrolement)
            return Rouge(SectionAudience, horsEnrolement, $"« {SectionAudience} › {horsEnrolement} » se saisit avec l'enrôlement au fond d'une provision reçue dans les délais : RIG v2 ne montre l'audience qu'avec « {ChampEnrolement} » cochée (OPE_IPSUIVI.cs:3211-3228).");
        var codeExecutoire2 = lrar ? "IPEXECU2LR" : "IPEXECU2";
        if (executoire2 && await RelancesRsurv.Scalaire(geste, "SELECT R_CODEEVEPRO_VALEUR FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct,
                                                         new SqlParameter("@c", codeExecutoire2)) is null or DBNull)
            return IssueGeste.Refuser($"L'événement « {codeExecutoire2} » est absent des codes d'événement de la base du greffe : RIG v2 le crée pour le 2e exécutoire (OPE_IPSUIVI.cs:2101-2108). Rien n'est enregistré.");
        // Le titre executoire du 2e executoire (TrtTitreExecu, :2139-2141, :2192-2218) : une ordonnance NUMERISEE est relue dans VidiGED et
        // revetue de la formule et du sceau AVANT toute ecriture (TitreExecutoireV2) -- une erreur met le champ en rouge, rien n'est
        // ecrit ; sans elle, RIG v2 previent et cree l'evenement (:2214-2215), comme la V3.
        var ordonnanceNumerisee = executoire2 ? await EcrivainSurveillanceIp.OrdonnanceNumeriseeAsync(geste, n, ct) : null;
        TitreExecutoireV2.Titre? titre = null;
        var titreAbsent = false;
        if (ordonnanceNumerisee is { } idPiece)
        {
            var (texteTitre, refusTexte) = await TitreExecutoireV2.TexteSecondExecutoireAsync(geste, n, etat.NouvelleLoi && etat.Accepte, ct);
            if (refusTexte is not null) return Rouge(SectionOptions, ChampExecutoire2, refusTexte);
            if (texteTitre is not null)
            {
                // Le texte d'abord (:2228-2297), puis le PDF (VidigedIndex.cs:336), la formule et le sceau.
                var (lu, absent, refusTitre) = await TitreExecutoireV2.LireAsync(geste, idPiece, ct);
                if (lu is not null) (titre, refusTitre) = await TitreExecutoireV2.ApposerAsync(geste, lu, n, texteTitre, ct);
                if (refusTitre is not null)
                    return Rouge(SectionOptions, ChampExecutoire2, $"Titre exécutoire de l'IP {etat.Role} : {refusTitre}");
                titreAbsent = absent;
            }
        }

        // 4b. La piece de l'acte (opE_GESTION_DOC_GED et opE_SCAN, OPE_IPSUIVI.cs:3378-3463) : celle de l'opposition ou de la signification
        // saisie, quand le code de son evenement la demande (R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES) ; « Pièce numérisée » cochee d'office.
        var avecPiece = !saisies.ContainsKey(ChampAvecPiece) || Coche(Saisie(ChampAvecPiece));
        var codeActe = Lue(ChampOpposition) is not null ? etat.NouvelleLoi ? "IPOPOS" : "IOIP"
                     : Lue(ChampSignification) is not null && nonAvenueApres is null ? etat.NouvelleLoi ? "IPSIGNIF" : "ISIGNI" : null;
        var pieceActe = codeActe is null ? null : await PieceCodeAsync(geste, codeActe, ct);
        DocumentScanne? document = null;
        if (Saisie(ChampDocument) is { Length: > 0 } numeroDocument)
        {
            if (codeActe is null)
                return Rouge(SectionPiece, ChampDocument, "La pièce scannée se rattache à la signification ou à l'opposition saisie : RIG v2 n'ouvre le scan qu'avec l'une d'elles (OPE_IPSUIVI.cs:3378-3390).");
            if (pieceActe is not { Avec: true })
                return Rouge(SectionPiece, ChampDocument, $"L'événement {codeActe} ne prend pas de pièce numérisée (R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES) : RIG v2 n'ouvre pas le scan (OPE_IPSUIVI.cs:3397-3399).");
            if (!avecPiece)
                return Rouge(SectionPiece, ChampDocument, $"Cocher « {ChampAvecPiece} » pour rattacher une pièce scannée : décochée, RIG v2 cache le scan (OPE_IPSUIVI.cs:3459-3463).");
            var (lu, refusDocument) = await DocumentScanneAsync(geste, numeroDocument, ct);
            if (lu is null) return Rouge(SectionPiece, ChampDocument, refusDocument!);
            document = lu;
        }

        // 5. La facture (ActualiserFacture, DoGenererLesArticles), preparee et controlee AVANT toute ecriture (FacturationV2.cs).
        // L'opposition se facture avec son enrolement au fond, ou vers la juridiction exterieure ; « Enrôlement » decochee, RIG v2 previent
        // qu'il n'y aura ni facture ni encaissement et cache la facturation (ult_EnrolementJ, OPE_IPSUIVI.cs:3484-3492).
        var oppositionFacturee = provision is not null && !horsDelai && (codeJ is not null || etat.Exterieure);
        var (facturation, sansFacture, refusFacturation) = await PreparerFactureAsync(geste, n, etat, Saisie,
            opposition: oppositionFacturee, certificat: Lue(ChampCertificat) is not null, ct);
        if (refusFacturation is not null) return refusFacturation;
        if (provision is not null && !horsDelai && !oppositionFacturee) sansFacture = "Attention, il n'y aura pas de facture, ni d'encaissement de créée.";

        // Les ecritures. L'audience absente d'abord (le processus PROC_AUDIENCE, ouvert en fenetre modale avant la validation, :409-418).
        var traces = new List<TraceGeste>();
        if (appelJ is { IdAudience: 0 } aCreer)
        {
            var creee = await EcritureAudiences.JouerAsync(geste.Pour(new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>
            {
                [RoutesCreationAudience.ChampDate] = aCreer.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                [RoutesCreationAudience.ChampHeure] = aCreer.Heure ?? "", [RoutesCreationAudience.ChampType] = aCreer.TypeAudience ?? "",
                [RoutesCreationAudience.ChampChambre] = aCreer.Chambre ?? "",
            })), ct);
            if (creee is not IssueGeste.Fait { Ids: [var idAudience, ..] } fait)
            {
                var motif = (creee as IssueGeste.Refus)?.Motif ?? "La création de l'audience a échoué.";
                return Rouge(SectionAudience, ChampTypeAudience, $"Création de l'audience du {FormeLigne.Date(aCreer.Date)} (PROC_AUDIENCE) : {motif}");
            }
            traces.AddRange(fait.Traces);
            appelJ = aCreer with { IdAudience = int.Parse(idAudience, CultureInfo.InvariantCulture), Libelle = $"audience créée du {FormeLigne.Date(aCreer.Date)} à {aCreer.Heure}" };
        }

        // La demande (les editions s'y rattachent), puis chaque date dans l'ordre de _TypeTraitement.
        var (idDemande, numeroDemande, refusDemande) = await EcrivainSurveillanceIp.DemandeInstanceAsync(geste, "IPSUIVI", n, etat.Affaire,
                                                                                                          etat.NomCourant ?? etat.Role, etat.Role, ct);
        if (idDemande is null) return IssueGeste.Refuser(refusDemande!);
        var faits = new List<string>();
        var bilans = new List<EditionsEvenement.Bilan>();
        var avertissements = new List<string>();
        CreationV2.DemandeCreee? demandeFacturee = null;
        string? roleJ = null, roleOp = null;
        var apres = new Dictionary<string, string?> { ["Demande"] = numeroDemande };
        var note = etat.Note ?? "";
        void Noter(string texte) { if (!note.Contains(texte, StringComparison.Ordinal)) note = (note + " " + texte).Trim(); }
        async Task Editions(int idEvenement, bool codeBarre = false)
            => bilans.Add(await EditionsEvenement.CreerAsync(geste, idDemande.Value, numeroDemande, idEvenement, ct, codeBarre: codeBarre));
        // fix-ok: pas un correctif -- lot 9 du plan-0b5d53ce : la piece de l'acte de RIG v2 (OPE_IPSUIVI.cs:1727-1799, :3378-3463) posee en
        // plusieurs points de JouerAsync (lecture du champ, controles 4b, ecriture ci-dessous) ; aucun defaut corrige.
        // La piece de l'acte, puis ses editions (PreparerObjectsEtEditions, :1727-1799, :1943-1955 ; DoAfterSauve, :1644-1660) : la piece
        // portee par l'evenement (EVNPR_AVEC_PIECE_NUMERISE : vrai si son code la demande et la case est cochee, faux sinon) ; une piece
        // scannee est posee pour l'archivage differe ; sans elle, le code-barre de la piece a numeriser.
        var piecesPosees = new List<string>();
        async Task EditionsActe(int idEve, string codeEve, DateTime dateEve)
        {
            var avec = pieceActe is { Avec: true } && avecPiece;
            if (colEve.Contains("EVNPR_AVEC_PIECE_NUMERISE"))
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_AVEC_PIECE_NUMERISE = @p WHERE EVNPR_ID_EVNPR = @e", ct,
                    new SqlParameter("@p", avec), new SqlParameter("@e", idEve));
            if (avec && document is not null)
                piecesPosees.Add(await PoserPieceScanneeAsync(geste, idDemande.Value, idEve, etat.Role, codeEve, dateEve, pieceActe!, document, colEve, ct));
            await Editions(idEve, codeBarre: avec && document is null);
        }
        var nom = etat.NomCourant ?? etat.Role;

        if (Lue(ChampDesistement) is { } dd)
        {
            var idEve = (await EvenementsProcedureV2.SurvenuAsync(geste, n, "IPDESIN", dd, avecFutur: false, ct)).IdSurvenu;
            await Editions(idEve);
            Noter("Désistement");
            faits.Add($"désistement du {FormeLigne.Date(dd)} (événement IPDESIN)");
            apres["Desistement"] = FormeLigne.Date(dd);
        }
        if (Lue(ChampSignification) is { } ds && nonAvenueApres is { } maxiSignif)
        {
            // Non avenue (:1836-1873) : la signification attendue expire, avec l'evenement du reglage ou son code « expire ».
            var futur = await FuturAsync(geste, n, "'ISIGNI','IPSIGNIF'", ct);
            if (futur is null) return IssueGeste.Refuser($"L'évènement futur n'existe plus. Impossible de traiter l'instance {etat.Role}. Problème de récupération");
            string? code;
            if (reglages.NonAvenue is { } rg) code = lrar ? rg.Lrar : lr ? rg.Lr : rg.Code;
            else
            {
                code = await CodeExpireAsync(geste, futur.Code, ct);
                if (code is not null && (lrar || lr) && await EcrivainSurveillanceIp.SuffixeAsync(geste, code, "LR", ct) is var avecLr && avecLr != code) code = avecLr;
            }
            var (survenu, idSurvenu) = await EcrivainSurveillanceIp.ExpirerAsync(geste, Echeance(futur, n, etat, nom), code is { Length: > 0 } ? code : null, colEve, ct);
            if (idSurvenu is { } idS) await Editions(idS);
            faits.Add($"signification du {FormeLigne.Date(ds)} après sa date maxi ({FormeLigne.Date(maxiSignif)}) : IP non avenue ({futur.Code} expiré{(survenu is null ? "" : $", événement {survenu}")})");
            apres["NonAvenue"] = survenu ?? $"{futur.Code} expiré";
        }
        else if (Lue(ChampSignification) is { } ds2)
        {
            var code = etat.NouvelleLoi ? "IPSIGNIF" : "ISIGNI";
            var aPersonne = Coche(Saisie(ChampAPersonne));
            // Le suivant (le certificat attendu) se cree meme avec le certificat saisi : RIG v2 le cree a la saisie de la signification
            // (:2809-2822), puis le traitement du certificat le fait survenir (:1891-1896).
            var lie = !etat.OppositionSurvenue && etat.Certificat is null && !etat.FuturCertificat;
            var (idEve, suivant) = await SurvenirAsync(geste, n, code, ds2, aPersonne, lie, colEve, ct);
            await EditionsActe(idEve, code, ds2);
            faits.Add($"signification du {FormeLigne.Date(ds2)}{(aPersonne ? " à personne" : "")} (événement {code}{(suivant is null ? "" : $", {suivant} attendu")})");
            apres["Signification"] = FormeLigne.Date(ds2);
        }
        if (Lue(ChampCertificat) is { } dc)
        {
            var (idEve, _) = await SurvenirAsync(geste, n, "IPCERTNOPP", dc, null, false, colEve, ct);
            await Editions(idEve);
            await ExpirerFutursAsync(geste, n, "IPOPOS", colEve, ct);
            faits.Add($"certificat de non-opposition du {FormeLigne.Date(dc)} (événement IPCERTNOPP)");
            apres["Certificat"] = FormeLigne.Date(dc);
        }
        if (Lue(ChampOpposition) is { } dop)
        {
            var code = etat.NouvelleLoi ? "IPOPOS" : "IOIP";
            var (idEve, suivant) = await SurvenirAsync(geste, n, code, dop, null, true, colEve, ct);
            await EditionsActe(idEve, code, dop);
            await ExpirerFutursAsync(geste, n, "IPCERTNOPP", colEve, ct);
            faits.Add($"opposition du {FormeLigne.Date(dop)} (événement {code}{(suivant is null ? "" : $", {suivant} attendu")})");
            apres["Opposition"] = FormeLigne.Date(dop);
        }
        if (Lue(ChampAr) is { } dar)
        {
            var code = etat.CodeFuturAr ?? (etat.NouvelleLoi ? "IPAROPOS" : "IAROIP");
            var (idEve, suivant) = await SurvenirAsync(geste, n, code, dar, null, etat.Provision is null, colEve, ct);
            await Editions(idEve);
            faits.Add($"réception de la LRAR du {FormeLigne.Date(dar)} (événement {code}{(suivant is null ? "" : $", {suivant} attendu")})");
            apres["ReceptionLrar"] = FormeLigne.Date(dar);
        }
        if (provision is { } dprov && !horsDelai)
        {
            // Dans les delais (:2031-2058) : l'enrolement au fond, puis la provision attendue survient.
            string? enrolee = null;
            if (codeJ is not null)
            {
                var (role, demandeJ, motsJ, refusJ) = await EnrolerAuFondAsync(geste, n, etat, codeJ, appelJ!, bilans, traces, ct);
                if (role is null) return IssueGeste.Refuser(refusJ!);
                enrolee = roleJ = role;
                demandeFacturee = demandeJ;
                apres["InstanceAuFond"] = role;
                apres["Audience"] = appelJ!.Libelle;
                if (appelJ.Commentaire is { } com) apres["CommentaireAudience"] = com;
                if (motsJ is not null) apres["MotsDirecteurs"] = motsJ;
            }
            else if (etat.Exterieure) Noter("Dossier à renvoyer à la nouvelle juridiction");
            var code = etat.CodeFuturConso ?? "IPCONSOPOS";
            var (idEve, _) = await SurvenirAsync(geste, n, code, dprov, null, false, colEve, ct);
            await Editions(idEve);
            if (etat.MaxiProvision is { } mp && dprov > mp) Noter("Date de provision forcée, malgré Caducité");
            faits.Add($"provision du {FormeLigne.Date(dprov)} (événement {code}{(enrolee is null ? "" : $" ; opposition enrôlée au fond sous le n° {enrolee}, code affaire TIP1, appelée à l'{appelJ!.Libelle}{(appelJ.HeureAppel is { } ha ? $", appel à {ha}" : "")}, classement {appelJ.TypeClassement}{(appelJ.Commentaire is null ? "" : ", avec son commentaire")}{(apres.ContainsKey("MotsDirecteurs") ? ", ses mots directeurs enregistrés" : "")}")})");
            apres["Provision"] = FormeLigne.Date(dprov);
        }
        else if (provision is { } dcad)
        {
            // Hors delai (:2059-2099) : caducite.
            Noter("Caducité");
            var futur = await FuturAsync(geste, n, "'ICONSOIP','IPCONSOPOS'", ct);
            if (futur is null) return IssueGeste.Refuser($"L'évènement futur n'existe plus. Impossible de traiter l'instance {etat.Role}. Problème de récupération");
            string? code;
            string? opRole = null, ordonnance = null;
            if (reglages.Caducite is { } rg) code = lrar ? rg.Lrar : lr ? rg.Lr : rg.Code;
            else
            {
                if (codeOp is not null)
                {
                    var (creee, refusOp) = await EcrivainSurveillanceIp.CreerOpAsync(geste, Echeance(futur, n, etat, nom), codeOp, juge!, idGreffier, datePrevue, bilans, ct);
                    if (creee is null) return IssueGeste.Refuser(refusOp!);
                    (opRole, ordonnance) = (creee.Value.Role, creee.Value.Ordonnance);
                    // Les numeros de sa demande OPE : « role OP role IP » (MajListeDemande, :2508-2515).
                    await geste.EcrireAsync("""
                        UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = LEFT(@n, 128)
                        WHERE DMND_CODE_PROSS = 'OPE' AND DMND_ID_DMND IN (SELECT DSSDM_ID_DMND FROM v2.DOSSIER_DEMANDE
                                                                           WHERE DSSDM_CODE_SEQUENCEUR = '2J' AND DSSDM_VALEUR_SEQUENCEUR = @op)
                        """, ct, new SqlParameter("@n", $"{creee.Value.Role} {etat.Role}"),
                        new SqlParameter("@op", creee.Value.Id.ToString(CultureInfo.InvariantCulture)));
                    roleOp = opRole;
                    apres["Opposition"] = opRole;
                    if (creee.Value.Mots is not null) apres["MotsDirecteursOpposition"] = creee.Value.Mots;
                }
                code = await CodeExpireAsync(geste, futur.Code, ct);
            }
            var (survenu, idSurvenu) = await EcrivainSurveillanceIp.ExpirerAsync(geste, Echeance(futur, n, etat, nom), code is { Length: > 0 } ? code : null, colEve, ct);
            if (idSurvenu is { } idS) await Editions(idS);
            faits.Add($"provision du {FormeLigne.Date(dcad)} après sa date prévue ({FormeLigne.Date(etat.MaxiProvision!.Value)}) : caducité ({futur.Code} expiré{(survenu is null ? "" : $", événement {survenu}")}{(opRole is null ? "" : $", opposition {opRole} enrôlée{(apres.ContainsKey("MotsDirecteursOpposition") ? ", ses mots directeurs enregistrés" : "")}")})");
            if (ordonnance is not null) faits.Add($"ordonnance « {ordonnance} » en file d'édition");
            apres["Caducite"] = survenu ?? $"{futur.Code} expiré";
        }
        if (executoire2)
        {
            // Le 2e executoire (:2101-2111), une fois.
            var idEve = (await EvenementsProcedureV2.SurvenuAsync(geste, n, codeExecutoire2, geste.Maintenant.Date, avecFutur: false, ct)).IdSurvenu;
            await Editions(idEve);
            faits.Add($"2e exécutoire (événement {codeExecutoire2})");
            // Le titre, APRES les editions de l'evenement (:2133-2141), au document interne (RIG_DEV : DEMANDE_EDITION 4215024).
            if (titre is not null)
            {
                await TitreExecutoireV2.EcrireAsync(geste, idDemande.Value, titre, await TitreExecutoireV2.LesNumerosAsync(geste, n, ct), null, ct);
                faits.Add("titre exécutoire revêtu de la formule et du sceau, rangé en GED et en file d'édition");
                apres["TitreExecutoire"] = $"VidiGED {titre.Piece.Guid}";
            }
            // OPE_IPSUIVI.cs:2215, au mot pres : l'ordonnance non numerisee n'est pas reeditee.
            else if (ordonnanceNumerisee is null)
                avertissements.Add("L'ordonnance n'a pas été numérisée. Le titre exécutoire ne pourra pas être édité.");
            else if (titreAbsent)
                avertissements.Add(TitreExecutoireV2.FichiersVidigedAbsents + etat.Role);
            apres["Executoire2"] = codeExecutoire2;
        }

        // La note « Information » (ult_Information, enregistree dans INSTN_NOTE_AUDIENCE, :2150).
        if (colIns.Contains("INSTN_NOTE_AUDIENCE") && note != (etat.Note ?? ""))
        {
            await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_NOTE_AUDIENCE = @note WHERE INSTN_ID_INSTN = @id", ct,
                new SqlParameter("@note", note), new SqlParameter("@id", n));
            apres["Information"] = note;
        }

        // La facture et l'encaissement (FacturationV2.EcrireAsync) : sur la demande OIPE de l'instance au fond si l'opposition est
        // enrolee (demandeInstanceJ, :1506-1513), sinon sur la demande IPSUIVI et l'affaire de l'IP.
        string? factureTexte = null;
        if (facturation is not null)
        {
            var cible = demandeFacturee ?? new CreationV2.DemandeCreee(idDemande.Value, numeroDemande!,
                Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ct,
                                                             new SqlParameter("@d", idDemande.Value)), CultureInfo.InvariantCulture));
            var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
                new FacturationV2.DemandeAFacturer(cible.Id, cible.Numero, cible.IdAffaire), ct);
            if (facture is null) return IssueGeste.Refuser(refusFacture!);
            factureTexte = facture.Message();
            traces.AddRange(facture.Traces(idClientCree));
            apres["Facture"] = facture.Facture.Numero;
        }

        // Le tableau recapitulatif (MajListeDemande, :2520-2600) : la ligne de l'IP validee, ses 14 colonnes.
        var recap = await RecapitulatifAsync(geste, n, etat, Lue, roleOp ?? roleJ, note, ct);
        apres["Recapitulatif"] = recap;

        var message = $"Enregistré sur l'IP {etat.Role} : {string.Join(" ; ", faits.Concat(piecesPosees))}"
                    + (factureTexte is null ? "" : $" ; {factureTexte}") + (sansFacture is null ? "" : $" ; {sansFacture.TrimEnd('.')}")
                    + $".{EditionsEvenement.Message(bilans)} Tableau récapitulatif : {recap}."
                    + (avertissements.Count == 0 ? "" : " " + string.Join(" ", avertissements));
        return IssueGeste.Ecrit(message, [id],
            [new TraceGeste("affaire", $"l'injonction de payer {etat.Role}", id, "a modifie",
                new Dictionary<string, string?> { ["Information"] = etat.Note }, apres), .. traces]);
    }

    /// <summary>Les anomalies de _VerifierCoherenceIP (OPE_IPSUIVI.cs:1149-1176), au mot pres.</summary>
    private static List<string> Anomalies(EtatIp e)
    {
        var messages = new List<string>();
        if (e.NouvelleLoiDecision && e.NbFuturIsigni > 0) messages.Add("- Vous avez des évènements futurs 'ISIGNI' au lieu de 'IPSIGNIF'");
        if (!e.NouvelleLoiDecision && e.NbFuturIpsignif > 0) messages.Add("- Vous avez des évènements futurs 'IPSIGNIF' au lieu de 'ISIGNI'");
        if (e.NouvelleLoiDecision && e.NbFuturIoip > 0) messages.Add("- Vous avez des évènements futurs 'IOIP' au lieu de 'IPOPOS'");
        if (!e.NouvelleLoiDecision && e.NbFuturIpopos > 0) messages.Add("- Vous avez des évènements futurs 'IPOPOS' au lieu de 'IOIP'");
        if (e.NbFuturIsigni + e.NbFuturIpsignif > 1) messages.Add("- Vous avez plusieurs évènements futurs de signification ('ISIGNI','IPSIGNIF')");
        if (e.NbFuturIoip + e.NbFuturIpopos > 1) messages.Add("- Vous avez plusieurs évènements futurs d'opposition ('IOIP','IPOPOS')");
        if (e.NbFuturAr > 1) messages.Add("- Vous avez plusieurs évènements futurs de LRAR provision ('IAROIP','IPAROPOS')");
        if (e.NbFuturConso > 1) messages.Add("- Vous avez plusieurs évènements futurs de provision ('ICONSOIP','IPCONSOPOS')");
        if (e.NbFuturCertif > 1) messages.Add("- Vous avez plusieurs évènements futurs de certificat de non opposition ('IPCERTNOPP')");
        return messages;
    }

    // ------------------------------------------------------------------ L'ENROLEMENT AU FOND (TIP1)

    /// <summary>Le code affaire de l'instance au fond (codeAffaireInsJ = CODE_AFFAIRE « TIP1 », OPE_IPSUIVI.cs:95) : ce que
    /// Instance.CreateInstance et la numerotation lisent (:3098-3107, :1556-1561). Null s'il manque, sans serie ou sans type.</summary>
    internal sealed record CodeTip1(string TypeNumRole, string TypeInstance, bool Repertoire, string? NatAffPart, string? Acte, string? Creation,
                                    string? TypeClassement);

    private static async Task<CodeTip1?> CodeTip1Async(GesteEnCours geste, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_AFFAIRE", ct);
        if (!col.Contains("R_CODEAFFAIR_TYPE_NUM_ROLE") || !col.Contains("R_CODEAFFAIR_TYPE_INSTANCE")) return null;
        string C(string c) => col.Contains(c) ? c : $"CAST(NULL AS varchar(255)) AS {c}";
        await using var r = await geste.LireAsync($"""
            SELECT R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, {C("R_CODEAFFAIR_NUM_REPERTOIRE")}, {C("R_CODEAFFAIR_NAT_AFF_PART")},
                   {C("R_CODEAFFAIR_CODE_ACTE_PRO")}, {C("R_CODEAFFAIR_CODE_EVE_PRO_CREA")}, {C("R_CODEAFFAIR_TYPE_CLASSEMENT")}
            FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = 'TIP1'
            """, ct);
        if (!await r.ReadAsync(ct)) return null;
        string? O(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } s ? s : null;
        if (O("R_CODEAFFAIR_TYPE_NUM_ROLE") is not { } num || O("R_CODEAFFAIR_TYPE_INSTANCE") is not { } type) return null;
        return new CodeTip1(num, type, r["R_CODEAFFAIR_NUM_REPERTOIRE"] is true or 1 or "1", O("R_CODEAFFAIR_NAT_AFF_PART"),
                            O("R_CODEAFFAIR_CODE_ACTE_PRO"), O("R_CODEAFFAIR_CODE_EVE_PRO_CREA"), O("R_CODEAFFAIR_TYPE_CLASSEMENT"));
    }

    // ------------------------------------------------------------------ L'APPEL A L'AUDIENCE DE L'INSTANCE AU FOND

    /// <summary>L'audience choisie pour l'instance au fond, son type de classement et l'heure d'appel.</summary>
    internal sealed record AppelAuFond(int IdAudience, string Libelle, string TypeClassement, string? HeureAppel)
    {
        /// <summary>Le commentaire de l'appel (APPAF_NOTE_AUDIENCE), null sans saisie.</summary>
        public string? Commentaire { get; init; }

        /// <summary>L'audience a CREER (IdAudience = 0) : sa date, son heure, sa chambre et son type (PROC_AUDIENCE).</summary>
        public DateTime Date { get; init; }
        public string? Heure { get; init; }
        public string? Chambre { get; init; }
        public string? TypeAudience { get; init; }
    }

    /// <summary>
    /// L'appel a l'audience que RIG v2 fait saisir avec l'enrolement au fond (opE_APP_AFFAIRE, OPE_IPSUIVI.cs:3211-3225 : un AppelAffaire
    /// neuf, son type de classement pris du code affaire TIP1 ; rattache a l'instance au fond, devenue le MetierBase du processus,
    /// :3209 et OPE_APP_AFFAIRE.cs:1022-1042, puis enregistre avec elle). OBLIGATOIRE : l'operation est construite par
    /// OPE_APP_AFFAIRE() = this(true) (OPE_APP_AFFAIRE.cs:324-337), et ses champs Date, Heure, Chambre, Type de classement sont
    /// MetierObligatoire (OPE_APP_AFFAIRE_AUDIENCE.Designer.cs:117-169). En IPSUIVI c'est une AUDIENCE, sans choix du cabinet
    /// (OPE_APP_AFFAIRE.cs:185-187). RIG v2 la choisit parmi les audiences du greffe : celles du jour saisi (AUDNC_AUDIENCE = 1, a
    /// l'heure saisie ; GetListAudienceCabinetParDate, AudienceCabinet.cs:802-824), a la chambre saisie (OPE_APP_AFFAIRE_AUDIENCE.cs:243,
    /// :281) ; une seule est prise d'office (:422-430), plusieurs demandent la recherche (:432-439), aucune ouvre la creation d'audience
    /// (PROC_AUDIENCE, :384-420), que la V3 ne reprend pas. Controles : la date d'audience passee (:386-387 sans audience ; sinon
    /// VerifierDates, :660-661 : la saisine de l'instance au fond est du jour). Le type de classement saisi doit etre une valeur de
    /// TYPE_CLASSEMENT (la liste de la combo, :110) ; l'heure d'appel tient en cinq caracteres (APPAF_HEURE_APPEL varchar(5)).
    /// Rend l'appel, ou le refus (rien n'est ecrit).
    /// </summary>
    private static async Task<(AppelAuFond? Appel, IssueGeste? Refus)> AppelAuFondAsync(GesteEnCours geste, Func<string, string> saisie, CodeTip1 code,
                                                                                         CancellationToken ct)
    {
        string Nom(string champ) => $"{SectionAudience} › {champ}";
        (AppelAuFond?, IssueGeste?) Refus(string champ, string message) => (null, Rouge(SectionAudience, champ, message));
        var jour = geste.Maintenant.Date;
        if (saisie(ChampDateAudience).Length == 0)
            return Refus(ChampDateAudience, CreationV2.Obligatoire(Nom(ChampDateAudience)) + " RIG v2 rend l'appel à l'audience de l'instance au fond obligatoire (OPE_APP_AFFAIRE.cs:324-337).");
        if (AudiencesV2.Date(saisie(ChampDateAudience)) is not { } date)
            return Refus(ChampDateAudience, $"« {Nom(ChampDateAudience)} » : date illisible ({saisie(ChampDateAudience)}).");
        var heure = saisie(ChampHeureAudience) is { Length: > 0 } h ? h : null;
        var chambre = saisie(ChampChambre) is { Length: > 0 } c ? c : null;
        var heureAppel = saisie(ChampHeureAppel) is { Length: > 0 } ha ? ha : null;
        if (heureAppel is { Length: > 5 }) return Refus(ChampHeureAppel, $"« {Nom(ChampHeureAppel)} » : cinq caractères au plus (« 09:30 »).");
        var commentaire = saisie(ChampCommentaire) is { Length: > 0 } com ? com : null;
        if (commentaire is { Length: > 4000 }) return Refus(ChampCommentaire, $"« {Nom(ChampCommentaire)} » : 4 000 caractères au plus (APPAF_NOTE_AUDIENCE varchar(4000)).");
        var typeAudience = saisie(ChampTypeAudience) is { Length: > 0 } ta ? ta : null;
        var classement = saisie(ChampClassement) is { Length: > 0 } tc ? tc : code.TypeClassement ?? "";
        if (classement.Length == 0) return Refus(ChampClassement, CreationV2.Obligatoire(Nom(ChampClassement)));
        if (await RelancesRsurv.Scalaire(geste, "SELECT R_TYPECLASSE_VALEUR FROM v2.TYPE_CLASSEMENT WHERE R_TYPECLASSE_VALEUR = @t", ct,
                                         new SqlParameter("@t", classement)) is null or DBNull)
            return Refus(ChampClassement, $"Le type de classement « {classement} » n'est pas dans la base du greffe.");

        var trouvees = new List<(int Id, string Libelle)>();
        await using (var r = await geste.LireAsync($$"""
            SELECT a.AUDNC_ID_ADNC AS Id, {{AudiencesV2.Libelle}} AS Libelle
            FROM v2.AUDIENCE_CABINET AS a {{AudiencesV2.Jointures}}
            WHERE a.AUDNC_DATE >= @jour AND a.AUDNC_DATE < DATEADD(day, 1, @jour) AND a.AUDNC_AUDIENCE = 1
              AND (@heure IS NULL OR a.AUDNC_HEURE = @heure) AND (@chambre IS NULL OR a.AUDNC_CHAMBRE = @chambre)
            ORDER BY a.AUDNC_HEURE, a.AUDNC_ID_ADNC
            """, ct, new SqlParameter("@jour", date), new SqlParameter("@heure", (object?)heure ?? DBNull.Value),
            new SqlParameter("@chambre", (object?)chambre ?? DBNull.Value)))
            while (await r.ReadAsync(ct)) trouvees.Add((Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Libelle")));
        var criteres = $"le {FormeLigne.Date(date)}{(heure is null ? "" : $" à {heure}")}{(chambre is null ? "" : $" pour la chambre {chambre}")}";
        if (trouvees.Count == 0)
        {
            if (date < jour) return Refus(ChampDateAudience, "La date d'audience renseignée est antérieure à la date du jour. Impossible en création d'instance.");
            // L'outil de creation d'audience (PROC_AUDIENCE, :393-418) : date, heure et chambre transmises, le type a choisir.
            if (typeAudience is null)
                return Refus(ChampTypeAudience, $"Aucune audience {criteres} dans la base du greffe : RIG v2 ouvre alors la création d'audience (PROC_AUDIENCE, OPE_APP_AFFAIRE_AUDIENCE.cs:384-420). Saisissez le type d'audience (et l'heure) pour la créer.");
            if (heure is null) return Refus(ChampHeureAudience, $"Aucune audience {criteres} : l'heure de l'audience à créer est obligatoire (PROC_AUDIENCE, OPE_CREATION_AUDIENCE.Designer.cs:98).");
            return (new AppelAuFond(0, $"audience à créer du {FormeLigne.Date(date)} à {heure}", classement, heureAppel)
                    { Commentaire = commentaire, Date = date, Heure = heure, Chambre = chambre, TypeAudience = typeAudience }, null);
        }
        if (typeAudience is not null)
            return Refus(ChampTypeAudience, $"Une audience existe {criteres} : le type d'audience ne se saisit que pour créer une audience absente.");
        if (trouvees.Count > 1)
            return Refus(ChampHeureAudience, $"{trouvees.Count} audiences correspondent au(x) critère(s), veuillez lancer la recherche. Précisez « {Nom(ChampHeureAudience)} » ou « {Nom(ChampChambre)} » ({criteres}).");
        if (date < jour) return Refus(ChampDateAudience, "La date de 1ère audience ne peut être antérieure à la date de saisine du tribunal !");
        return (new AppelAuFond(trouvees[0].Id, trouvees[0].Libelle, classement, heureAppel) { Commentaire = commentaire, Date = date }, null);
    }

    /// <summary>Ecrit l'appel n° 1 de l'instance au fond : un AppelAffaire neuf (new AppelAffaire, OPE_IPSUIVI.cs:3214-3221), ses etats
    /// de preparation et de retour a leur valeur par defaut « 0 » (APPEL_AFFAIRE.cs:100, et le DEFAULT ((0)) de RIG_DEV ; l'etat « A »
    /// est celui d'un renvoi, AppelAffaire.CreateAppelAffaire :684). Mesure sur RIG_DEV le 27/11/2026 : les 161 instances TIP1 enrolees
    /// depuis 2024 ont toutes leur appel n° 1 (type ANL, celui de TIP1).</summary>
    private static async Task<TraceGeste> InsererAppelAsync(GesteEnCours geste, int idInstance, string role, AppelAuFond appel, CancellationToken ct)
    {
        var colApp = await RelancesRsurv.ColonnesAsync(geste, "v2.APPEL_AFFAIRE", ct);
        var valeurs = new Dictionary<string, object?>
        {
            ["APPAF_ID_INSTN"] = idInstance, ["APPAF_NUM_ORDRE"] = (short)1, ["APPAF_ID_ADNC"] = appel.IdAudience,
            ["APPAF_TYPE_CLASSEMENT"] = appel.TypeClassement, ["APPAF_HEURE_APPEL"] = appel.HeureAppel, ["APPAF_NOTE_AUDIENCE"] = appel.Commentaire,
            ["APPAF_ETAT_PREPARATION"] = "0", ["APPAF_ETAT_RETOUR"] = "0",
        };
        var id = await geste.InsererAsync("v2.APPEL_AFFAIRE", "APPAF_ID_APPAF",
            valeurs.Where(v => v.Value is not null && colApp.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        return new TraceGeste("affaire", $"l'appel du rôle {role} à l'{appel.Libelle}", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                              new { Instance = role, Audience = appel.Libelle, appel.TypeClassement, appel.HeureAppel, appel.Commentaire, NumOrdre = 1 });
    }

    /// <summary>
    /// L'opposition ENROLEE AU FOND (OPE_IPSUIVI.cs:2033-2052, l'instance preparee par ult_Provision_ChangementValeur :3097-3135 et
    /// numerotee a la validation :1556-1561, sa demande validee :2497-2504 et :2606-2608), en tete du fichier. Rend son role, ou le
    /// refus de la numerotation.
    /// </summary>
    private static async Task<(string? Role, CreationV2.DemandeCreee? Demande, string? Mots, string? Refus)> EnrolerAuFondAsync(GesteEnCours geste,
        int idIp, EtatIp ip, CodeTip1 code, AppelAuFond appel, List<EditionsEvenement.Bilan> bilans, List<TraceGeste> traces, CancellationToken ct)
    {
        var jour = geste.Maintenant.Date;
        var (role, refusRole) = await CreationV2.NumeroAsync(geste, code.TypeNumRole, geste.Maintenant.Year, ct);
        if (role is null) return (null, null, null, refusRole);
        string? repertoire = null;
        if (code.Repertoire)
        {
            // RIG v2 demande JGAFF sans annee (Numerotation.Generer(.., "JGAFF", 0, ..), :1559) ; la numerotation de la V3 tient ses
            // series par annee : l'annee en cours, comme l'OP (EcrivainSurveillanceIp.CreerOpAsync).
            var (rep, refusRep) = await CreationV2.NumeroAsync(geste, "JGAFF", geste.Maintenant.Year, ct);
            if (rep is null) return (null, null, null, refusRep);
            repertoire = rep;
        }
        var colIns = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        var nature = colIns.Contains("INSTN_NATURE_AFFAIRE")
            ? await RelancesRsurv.Scalaire(geste, "SELECT INSTN_NATURE_AFFAIRE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", idIp)) as string
            : null;

        // Les parties de l'IP, lues avant d'ecrire : demandeurs (D%) et defendeurs (F%), par ordre (ListePartiesDemandeur / Defendeur).
        var colPrt = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        var copiees = EcrivainSurveillanceIp.ColonnesPartie.Where(colPrt.Contains).ToArray();
        var parties = new List<(char Qualite, Dictionary<string, object?> Valeurs)>();
        await using (var r = await geste.LireAsync($"""
            SELECT PRT_QUALIF_PARTIE{string.Concat(copiees.Select(c => ", " + c))} FROM v2.PARTIE
            WHERE PRT_ID_INSTN = @i AND (PRT_QUALIF_PARTIE LIKE 'D%' OR PRT_QUALIF_PARTIE LIKE 'F%') ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
            """, ct, new SqlParameter("@i", idIp)))
            while (await r.ReadAsync(ct))
            {
                var v = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var c in copiees) v[c] = r[c] is DBNull ? null : r[c];
                parties.Add((FormeLigne.Texte(r, "PRT_QUALIF_PARTIE")[0], v));
            }
        var nomCourant = CreationV2.NomCourant(parties.FirstOrDefault(p => p.Qualite == 'D').Valeurs?["PRT_DESIGNATION"] as string,
                                               parties.FirstOrDefault(p => p.Qualite == 'F').Valeurs?["PRT_DESIGNATION"] as string);

        // La demande OIPE et son affaire (Affaire.CreateAffaire puis Demande.CreateDemande(false, affaire de la J, ..., "OIPE", "2J"),
        // :3110-3111, :2037-2039), validee a la fin.
        var (demande, refusDemande) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, "OIPE", "V", ct); // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la demande OIPE creee ici n'avait ni arrivee ni ligne du rapport (CreationV2.cs:386)
        if (demande is null) return (null, null, null, refusDemande);
        var instance = new Dictionary<string, object?>
        {
            ["INSTN_ID_AFFRE"] = demande.IdAffaire, ["INSTN_CODE_AFFAIRE"] = "TIP1", ["INSTN_NATURE_AFFAIRE"] = nature,
            ["INSTN_NAT_AFF_PART"] = code.NatAffPart, ["INSTN_CODE_ACTE_PROCE"] = code.Acte, ["INSTN_ETAT_INSTANCE"] = "0", ["INSTN_ETAT_INFO"] = "1",
            ["INSTN_DATE_SAISINE_GREFFE"] = jour, ["INSTN_DATE_ENROLEMENT"] = jour, ["INSTN_DATE_ACTE"] = ip.Opposition?.Date ?? jour,
            ["INSTN_TYPE_INSTANCE"] = code.TypeInstance, ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire, ["INSTN_NOM_COURANT"] = nomCourant,
            ["INSTN_ID_INSTN_INSTANCE_PRINCIPA"] = idIp, ["INSTN_DATE_JONCTION"] = jour,
        };
        var idJ = await CreationV2.InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN",
            instance.Where(v => colIns.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);

        // Les chefs de demande de l'IP (ChefDemande.DupliquerChefDemande, :3121-3124).
        var colChef = await RelancesRsurv.ColonnesAsync(geste, "v2.CHEF_DEMANDE", ct);
        if (colChef.Contains("CHFDM_ID_INSTN"))
        {
            var autres = colChef.Where(c => c is not ("CHFDM_ID_CHFDM" or "CHFDM_ID_INSTN")).ToArray();
            var chefs = new List<Dictionary<string, object?>>();
            await using (var r = await geste.LireAsync($"SELECT {string.Join(", ", autres)} FROM v2.CHEF_DEMANDE WHERE CHFDM_ID_INSTN = @i ORDER BY CHFDM_ID_CHFDM",
                                                       ct, new SqlParameter("@i", idIp)))
                while (await r.ReadAsync(ct))
                    chefs.Add(autres.ToDictionary(c => c, c => r[c] is DBNull ? null : r[c], StringComparer.OrdinalIgnoreCase));
            foreach (var chef in chefs)
            {
                chef["CHFDM_ID_INSTN"] = idJ;
                await CreationV2.InsererAsync(geste, "v2.CHEF_DEMANDE", "CHFDM_ID_CHFDM", chef.Where(c => c.Value is not null).ToDictionary(c => c.Key, c => c.Value), ct);
            }
        }

        // Les parties dupliquees (Partie.DupliquerPartie, numero source neuf, Partie.cs:1412) : « DOIP », « FOIP » (:3126-3136).
        foreach (var (qualite, valeurs) in parties)
        {
            var v = new Dictionary<string, object?>(valeurs, StringComparer.OrdinalIgnoreCase)
            {
                ["PRT_ID_INSTN"] = idJ, ["PRT_QUALIF_PARTIE"] = qualite == 'D' ? "DOIP" : "FOIP",
            };
            if (colPrt.Contains("PRT_NUMERO_SOURCE")) v["PRT_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant();
            await CreationV2.InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", v.Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value), ct);
        }

        // L'appel a l'audience (en tete de AppelAuFondAsync) : rattache a l'instance au fond, enregistre avec elle.
        traces.Add(await InsererAppelAsync(geste, idJ, role, appel, ct));

        // Les evenements de creation du code affaire, survenus du jour, et leurs editions sur la demande OIPE (:2040-2050).
        foreach (var eve in (code.Creation ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var idEve = (await EvenementsProcedureV2.SurvenuAsync(geste, idJ, eve, jour, avecFutur: false, ct)).IdSurvenu;
            bilans.Add(await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, idEve, ct));
        }

        // La demande validee : nom, indicatif, numeros « role J role IP », lien 2J (MajListeDemande, :2497-2504).
        await CreationV2.RattacherAsync(geste, demande, nomCourant, role, $"{role} {ip.Role}", VerrouDemandeV2.SequenceurInstance,
                                        idJ.ToString(CultureInfo.InvariantCulture), ct);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_DATE_VALIDATION = @m WHERE DMND_ID_DMND = @d", ct,
            new SqlParameter("@m", geste.Maintenant), new SqlParameter("@d", demande.Id));

        // Ses mots directeurs (insJ.GenererMotDirecteur, :1570-1576) : parties, appel et audience ecrits, dans la transaction du geste.
        var mots = await MotsDirecteursV2.GenererAsync(geste, idJ, ct);
        return (role, demande, mots, null);
    }

    // ------------------------------------------------------------------ LA FACTURE DE L'OPPOSITION OU DU CERTIFICAT

    /// <summary>Un refus d'un champ de la fiche : le champ passe en rouge avec son message (lot 1 du plan-0b5d53ce).</summary>
    private static IssueGeste Rouge(string section, string champ, string message)
        => IssueGeste.Refuser(message, [IssueGeste.Champ(section, champ, message)]);

    private static bool Decoche(string v) => v.ToLowerInvariant() is "non" or "false" or "0";

    /// <summary>
    /// La facture de la provision recue a temps (l'opposition, « OIPE ») ou du certificat de non-opposition (en tete du fichier),
    /// preparee par FacturationV2 AVANT toute ecriture. Rend la preparation (null : rien a facturer), la raison d'une facture absente
    /// a dire dans le message, ou le refus (le champ de l'etape Facturation en rouge).
    /// </summary>
    private static async Task<(FacturationV2.Preparation? Preparation, string? SansFacture, IssueGeste? Refus)> PreparerFactureAsync(
        GesteEnCours geste, int idIp, EtatIp etat, Func<string, string> saisie, bool opposition, bool certificat, CancellationToken ct)
    {
        var saisis = ChampsFacturation.Where(c => saisie(c).Length > 0).ToList();
        var type = opposition ? "OIPE" : certificat ? "IPCERTNOPP" : null;
        if (type is null)
            return saisis.FirstOrDefault() is { } c0
                ? (null, null, Rouge(FacturationV2.Etape, c0, "Rien à facturer : RIG v2 ne facture que la provision reçue à temps (l'opposition) et le certificat de non-opposition (OPE_IPSUIVI.cs:2306-2349)."))
                : (null, null, null);
        if (Decoche(saisie(ChampFacturer)))
            return saisis.FirstOrDefault(c => c != ChampFacturer) is { } c1
                ? (null, null, Rouge(FacturationV2.Etape, c1, "« Facturer » est décochée : rien n'est facturé, ce champ ne se saisit pas."))
                : (null, "sans facture (« Facturer » décochée)", null);

        // Les articles (DoGenererLesArticles, :2306-2349).
        var articles = type == "OIPE" ? await ArticlesOppositionAsync(geste, idIp, etat, ct) : await ArticlesCertificatAsync(geste, idIp, ct);
        if (articles.Refus is { } refusArticles) return (null, null, Rouge(FacturationV2.Etape, FacturationV2.ChampArticles, refusArticles));
        if (articles.Liste.Count == 0)
            // Le certificat sans article : RIG v2 n'affiche pas le bouton de facturation (_hasArticlesIPCERTNOPP, :2989-2995).
            return saisis.FirstOrDefault(c => c != ChampFacturer) is { } c2 && saisie(FacturationV2.ChampArticles).Length == 0
                ? (null, null, Rouge(FacturationV2.Etape, c2, "Le certificat de non-opposition n'a pas d'article à facturer (CEP_ARTICLE de IPCERTNOPP) : RIG v2 n'affiche pas la facturation."))
                : saisie(FacturationV2.ChampArticles).Length == 0 ? (null, null, null) : await Preparer([]);
        return await Preparer(articles.Liste);

        async Task<(FacturationV2.Preparation?, string?, IssueGeste?)> Preparer(List<FacturationV2.ArticleDemande> liste)
        {
            var (client, saisine) = await DemandeurAsync(geste, idIp, ct);
            // La correspondance des articles de l'opposition se fait a la date de saisine de l'IP (Instance.cs:5585-5596), ceux du
            // certificat au jour (CreateArticles sans date, EvenementProcedure.cs:2443-2445).
            var (prep, refus) = await FacturationV2.PreparerAsync(geste, null, "IPSUIVI", liste,
                type == "OIPE" ? saisine ?? geste.Maintenant.Date : geste.Maintenant.Date, inpi: false, ct, clientPropose: client);
            if (prep is null) return (null, null, refus);
            // Le reglage du type de facturation (ActualiserFacture, :1371-1414) : « R », pas de facture pour ce type de client.
            var reglage = (type == "OIPE" ? "IP_OPPOSITION_TYPE_FACTURATION_CLIENT_" : "IP_CERTIF_NON_OPPOSITION_TYPE_FACTURATION_CLIENT_")
                          + (prep.Client.Type == "C" ? "EN_COMPTE" : "DIVERS");
            if (await FacturationV2.ReglageAsync(geste, reglage, ct) == "R")
                return saisis.FirstOrDefault(c => c != ChampFacturer) is { } c3
                    ? (null, null, Rouge(FacturationV2.Etape, c3, $"Le réglage {reglage} vaut « R » : RIG v2 décoche la facturation pour ce client (OPE_IPSUIVI.cs:1405-1424)."))
                    : (null, $"sans facture (réglage {reglage} = R)", null);
            return (prep, null, null);
        }
    }

    /// <summary>Instance.ListeOppositionIPGreffe (Instance.cs:5568-5605) : 16-IPOPPDR, 16-IPOPPSUP x (demandeurs - 1), 16-IPOPPREP x
    /// demandeurs representes (un mandataire postulant) ; avec une juridiction exterieure (IsIPOppositionGreffeExterieur, la voie de
    /// recours de la decision), 16-IPOPPHR seul. Les quantites nulles sautent (DoGenererLesArticlesOppositionValidee, :2344-2348).</summary>
    private static async Task<(List<FacturationV2.ArticleDemande> Liste, string? Refus)> ArticlesOppositionAsync(GesteEnCours geste, int idIp, EtatIp etat,
                                                                                                                 CancellationToken ct)
    {
        if (etat.Exterieure) return ([new FacturationV2.ArticleDemande("16-IPOPPHR", 1)], null);
        var colPrt = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        int demandeurs = 0, representes = 0;
        await using (var r = await geste.LireAsync($"""
            SELECT COUNT(*), {(colPrt.Contains("PRT_ID_MNDTR_POS") ? "SUM(CASE WHEN PRT_ID_MNDTR_POS IS NULL THEN 0 ELSE 1 END)" : "0")}
            FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE LIKE 'D%'
            """, ct, new SqlParameter("@i", idIp)))
            if (await r.ReadAsync(ct))
            {
                demandeurs = r.GetInt32(0);
                representes = r.IsDBNull(1) ? 0 : Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture);
            }
        var liste = new List<FacturationV2.ArticleDemande> { new("16-IPOPPDR", 1) };
        if (demandeurs > 1) liste.Add(new("16-IPOPPSUP", demandeurs - 1));
        if (representes > 0) liste.Add(new("16-IPOPPREP", representes));
        return (liste, null);
    }

    /// <summary>EvenementProcedure.CreateArticles (:2451-2492) pour IPCERTNOPP : ses articles CEP_ARTICLE de type « I » dont la condition
    /// est remplie (EditionsEvenementV2.Condition), au nombre de CEPAR_NOMBRE (GetNombreArticles, :2497-2560) quand il est un entier
    /// signe. RIG_DEV n'a que ce cas (21-1, 21-2, 801, nombre 1, sans condition : CEP_ARTICLE lu le 03/12/2026). La condition se lit sur
    /// l'instance et sur les ACTEURS de la liste des destinataires de l'evenement (EditionsEvenementV2.ListeAsync, le calcul unique du lot 20
    /// du plan-0b5d53ce ; acteurs : ses codes de tete de ENTITE, CreateArticles :2454-2463) ; un nombre compte aussi par destinataire
    /// (<see cref="NombreArticles"/>). Une condition dont un terme n'est pas lu par la V3 (TF, EE, DR, HF, CP...) est refusee avec son
    /// nom : les articles se saisissent alors dans « Articles ».</summary>
    private static async Task<(List<FacturationV2.ArticleDemande> Liste, string? Refus)> ArticlesCertificatAsync(GesteEnCours geste, int idIp,
                                                                                                                 CancellationToken ct)
    {
        var liste = new List<FacturationV2.ArticleDemande>();
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.CEP_ARTICLE')", ct) is null or DBNull) return (liste, null);
        var colCep = await RelancesRsurv.ColonnesAsync(geste, "v2.CEP_ARTICLE", ct);
        var lignes = new List<(string Article, string Condition, string Nombre)>();
        await using (var r = await geste.LireAsync($"""
            SELECT CEPAR_CODE_ARTICLE, CEPAR_CONDITION, {(colCep.Contains("CEPAR_NOMBRE") ? "CEPAR_NOMBRE" : "CAST('1' AS varchar(50)) AS CEPAR_NOMBRE")}
            FROM v2.CEP_ARTICLE WHERE CEPAR_CODE_EVE_PRO = 'IPCERTNOPP' AND CEPAR_TYPE_EP = 'I' ORDER BY {(colCep.Contains("CEPAR_NUM_ORDRE") ? "CEPAR_NUM_ORDRE, " : "")}CEPAR_ID_CEPAR
            """, ct))
            while (await r.ReadAsync(ct))
                lignes.Add((FormeLigne.Texte(r, "CEPAR_CODE_ARTICLE").Trim(), FormeLigne.Texte(r, "CEPAR_CONDITION"), FormeLigne.Texte(r, "CEPAR_NOMBRE").Trim()));
        if (lignes.Count == 0) return (liste, null);
        EditionsEvenementV2.Instance? inst = null;
        await using (var r = await geste.LireAsync("""
            SELECT INSTN_NUM_ROLE, INSTN_NUMERO_SOURCE, INSTN_NATURE_AFFAIRE, INSTN_NAT_AFF_PART, INSTN_CODE_ACTE_PROCE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", idIp)))
            if (await r.ReadAsync(ct))
            {
                string? T(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } v ? v : null;
                inst = new EditionsEvenementV2.Instance(idIp, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), T("INSTN_NUMERO_SOURCE"), T("INSTN_NATURE_AFFAIRE"),
                                                        T("INSTN_NAT_AFF_PART"), T("INSTN_CODE_ACTE_PROCE"));
            }
        if (inst is null) return (liste, null);
        // La liste des destinataires de l'evenement (_EntiteParente.destinataireEditionLot2 : les parties et les institutionnels) et ses
        // acteurs, les codes de tete de ENTITE (ENTT_TETE_DE_BRANCHE nul, Entite.GetTousLesCodesPourArticles).
        var destinataires = await EditionsEvenementV2.ListeAsync(geste, inst, new EditionsEvenementV2.Acteurs(Parties: true), ct);
        var codesTete = new HashSet<string>(StringComparer.Ordinal);
        if ((await RelancesRsurv.ColonnesAsync(geste, "v2.ENTITE", ct)).Contains("ENTT_TETE_DE_BRANCHE"))
            await using (var r = await geste.LireAsync("SELECT ENTT_CODE_ENTITE FROM v2.ENTITE WHERE ENTT_TETE_DE_BRANCHE IS NULL", ct))
                while (await r.ReadAsync(ct)) codesTete.Add(FormeLigne.Texte(r, "ENTT_CODE_ENTITE").Trim());
        var acteurs = destinataires.Select(d => d.Code).Where(codesTete.Contains).ToList();
        var typesInstitutionnels = await EditionsEvenementV2.TypesInstitutionnelsAsync(geste, ct);
        foreach (var (article, condition, nombre) in lignes)
        {
            if (EditionsEvenementV2.Condition(condition, inst, acteurs) is not { } remplie)
                return (liste, $"La condition « {condition.Trim()} » de l'article {article} du certificat (CEP_ARTICLE de IPCERTNOPP) porte un terme que RIG v3 ne lit pas (AnalyseCondition, EvenementProcedure.cs:3586-3960) : saisissez les articles dans « Articles ».");
            if (!remplie) continue;
            if (NombreArticles(nombre.Length == 0 ? "1" : nombre, destinataires, typesInstitutionnels) is var total and > 0)
                liste.Add(new FacturationV2.ArticleDemande(article, total));
        }
        return (liste, null);
    }

    /// <summary>GetNombreArticles (EvenementProcedure.cs:2497-2584) pour une instance : chaque terme signe de <paramref name="nombre"/> est un
    /// entier, ou un code de destinataire compte une fois par destinataire distinct (libelle + adresse) de la liste -- une partie (D, AVD,
    /// POD... : PART_&lt;code&gt;), un acteur de PC, prevention ou mesure (DIR compte aussi PDIR), un type d'institutionnel (INST_&lt;type&gt;), sinon
    /// le code tel quel ; CSE et DELP l'un pour l'autre s'il manque ; CR25 ne compte que sur une PC (0 ici). Jamais moins de 0.</summary>
    internal static int NombreArticles(string nombre, IReadOnlyList<EditionsEvenementV2.Destinataire> liste, IReadOnlySet<string> typesInstitutionnels)
    {
        string[] codesParties = ["D", "AVD", "POD", "PLD", "F", "AVF", "POF", "PLF", "I", "AVI", "POI", "PLI", "DJ", "AVDJ", "PODJ", "PLDJ", "FJ", "AVFJ",
                                 "POFJ", "PLFJ", "IJ", "AVIJ", "POIJ", "PLIJ"];
        string[] codesPc = ["PC", "PRV", "JCT", "JCS", "JC", "JCP", "ADJSC", "ADJ", "RDCSC", "RDC", "LQJSC", "LQJ", "LIQSC", "LIQ", "MDJSC", "MDJ", "MJSC",
                            "MJ", "MAH", "CON", "CEPSC", "CEP", "COPSC", "COP", "DELP", "RSAL", "CAC", "E", "EPRV", "PDIR", "DIR", "CTRL", "ETSEXT", "HUI",
                            "COMP", "EXPPC", "CI", "IPC", "RMPC", "CREAN", "EXP", "CSE", "MEA"];
        var total = 0;
        var comptes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var terme in nombre.Replace("+", ";+", StringComparison.Ordinal).Replace("-", ";-", StringComparison.Ordinal).Split(';'))
        {
            if (terme.Length == 0) continue;
            var signe = terme[0] == '-' ? -1 : 1;
            var code = terme[0] is '+' or '-' ? terme[1..] : terme;
            if (int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) { total += signe * n; continue; }
            if (code == "CR25") continue;                                                        // le nombre de creances d'une PC (:2536-2546)
            string type = codesParties.Contains(code) ? "PART_" + code : codesPc.Contains(code) ? code
                        : typesInstitutionnels.Contains(code) ? "INST_" + code : code;
            var type2 = type == "DIR" ? "PDIR" : null;
            if (type == "CSE" && !liste.Any(d => d.Code == "CSE")) type = "DELP";
            else if (type == "DELP" && !liste.Any(d => d.Code == "DELP")) type = "CSE";
            foreach (var d in liste.Where(d => d.Code == type || (type2 is not null && d.Code == type2)))
                if (comptes.Add(d.Libelle + " " + d.Adresse)) total += signe;
        }
        return Math.Max(total, 0);
    }

    /// <summary>Le client propose de la facture (PositionnerCombo « DOIP », OPE_FACTU_GESTCOM.cs:650-653, :723-728) : le premier demandeur
    /// de l'IP (EcrivainInjonctionsDePayer.ClientProposeAsync) ; et la date de saisine de l'IP.</summary>
    private static async Task<(FacturationV2.ClientChoisi? Client, DateTime? Saisine)> DemandeurAsync(GesteEnCours geste, int idIp, CancellationToken ct)
    {
        var saisine = await RelancesRsurv.Scalaire(geste, "SELECT INSTN_DATE_SAISINE_GREFFE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct,
                                                   new SqlParameter("@i", idIp)) as DateTime?;
        var colPrt = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        string C(string c) => colPrt.Contains(c) ? c : $"CAST(NULL AS int) AS {c}";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) ISNULL(PRT_CIVILITE, '') AS PRT_CIVILITE, ISNULL(PRT_DESIGNATION, '') AS PRT_DESIGNATION, {C("PRT_ID_CLIEN")}, {C("PRT_ID_ADRBS")}
            FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE LIKE 'D%' ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
            """, ct, new SqlParameter("@i", idIp));
        if (!await r.ReadAsync(ct)) return (null, saisine);
        var civilite = FormeLigne.Texte(r, "PRT_CIVILITE");
        var designation = FormeLigne.Texte(r, "PRT_DESIGNATION");
        var partie = new Dictionary<string, object?>
        {
            ["PRT_ID_CLIEN"] = r["PRT_ID_CLIEN"] is DBNull ? null : r["PRT_ID_CLIEN"],
            ["PRT_ID_ADRBS"] = r["PRT_ID_ADRBS"] is DBNull ? null : r["PRT_ID_ADRBS"],
        };
        await r.CloseAsync();
        return (await EcrivainInjonctionsDePayer.ClientProposeAsync(geste, civilite, designation, partie, ct), saisine);
    }

    // ------------------------------------------------------------------ LE TABLEAU RECAPITULATIF

    /// <summary>La ligne du tableau recapitulatif (MajListeDemande, OPE_IPSUIVI.cs:2520-2600), ses 14 colonnes dans leur ordre : n° IP,
    /// date IP, acceptee, demandeur et defendeur (30 caracteres), signification, a personne (vide pour une opposition sans
    /// signification), certificat, opposition, juridiction exterieure (« X »), reception LRAR, provision, role de l'OP sinon de l'instance
    /// au fond, information. Les dates sont celles de la fiche apres validation (la saisie, sinon celle de l'IP).</summary>
    private static async Task<string> RecapitulatifAsync(GesteEnCours geste, int idIp, EtatIp etat, Func<string, DateTime?> lue,
                                                         string? role, string note, CancellationToken ct)
    {
        // « À personne » : la case de la fiche (ult_A_Personne), liee a la signification survenue (la saisie de ce geste comprise).
        var colEve = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        var aPersonne = colEve.Contains("EVNPR_SIGNIF_A_PERSONNE") && await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) EVNPR_SIGNIF_A_PERSONNE FROM v2.EVENEMENT_PROCEDURE
            WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO IN ('ISIGNI', 'IPSIGNIF') AND EVNPR_SURVENU = 1 ORDER BY EVNPR_ID_EVNPR DESC
            """, ct, new SqlParameter("@i", idIp)) is true;
        var noms = new Dictionary<char, string>();
        var colPrt = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        await using (var r = await geste.LireAsync($"""
            SELECT LEFT(PRT_QUALIF_PARTIE, 1) AS Q, {(colPrt.Contains("PRT_NOM") ? "ISNULL(PRT_NOM, PRT_DESIGNATION)" : "PRT_DESIGNATION")} AS Nom
            FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND LEFT(PRT_QUALIF_PARTIE, 1) IN ('D', 'F') ORDER BY PRT_NUM_ORDRE, PRT_ID_PRT
            """, ct, new SqlParameter("@i", idIp)))
            while (await r.ReadAsync(ct))
            {
                var q = FormeLigne.Texte(r, "Q")[0];
                if (!noms.ContainsKey(q)) noms[q] = FormeLigne.Texte(r, "Nom") is { Length: > 30 } n30 ? n30[..30] : FormeLigne.Texte(r, "Nom");
            }
        string D(DateTime? d) => d is { } x ? FormeLigne.Date(x) : "";
        var signification = lue(ChampSignification) ?? etat.Signification;
        var opposition = lue(ChampOpposition) ?? etat.Opposition;
        var colonnes = new (string Titre, string Valeur)[]
        {
            ("N° IP", etat.Role), ("Date IP", D(etat.DateIp)), ("Acceptée", etat.Accepte ? "Oui" : "Non"),
            ("Demandeur", noms.GetValueOrDefault('D', "")), ("Défendeur", noms.GetValueOrDefault('F', "")),
            ("Signification", D(signification)),
            ("À personne", aPersonne ? "Oui" : signification is null && opposition is not null ? "" : "Non"),
            ("Certificat", D(lue(ChampCertificat) ?? etat.Certificat)), ("Opposition", D(opposition)),
            ("Juridiction extérieure", etat.Exterieure ? "X" : ""), ("Réception LRAR", D(lue(ChampAr) ?? etat.ReceptionAr)),
            ("Provision", D(lue(ChampProvision) ?? etat.Provision)), ("N° rôle", role ?? ""), ("Information", note),
        };
        return string.Join(" · ", colonnes.Select(c => $"{c.Titre} {(c.Valeur.Length == 0 ? "—" : c.Valeur)}"));
    }

    // ------------------------------------------------------------------ LES EVENEMENTS

    /// <summary>Un evenement attendu de l'IP parmi <paramref name="codes"/> (le 1er des futurs, ListeEvenementsProcedureFutursSeuls) :
    /// son id, son code, son numero source.</summary>
    private sealed record Futur(int Id, string Code, string? Source);

    private static async Task<Futur?> FuturAsync(GesteEnCours geste, int idInstance, string codes, CancellationToken ct)
    {
        var colEve = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) EVNPR_ID_EVNPR, EVNPR_CODE_EVE_PRO,
                   {(colEve.Contains("EVNPR_NUMERO_SOURCE") ? "EVNPR_NUMERO_SOURCE" : "CAST(NULL AS varchar(40))")} AS Source
            FROM v2.EVENEMENT_PROCEDURE
            WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO IN ({codes}) AND ISNULL(EVNPR_SURVENU, 0) = 0 AND ISNULL(EVNPR_DELAI_EXPIRE, 0) = 0
            ORDER BY EVNPR_NUM_ORDRE, EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@i", idInstance));
        if (!await r.ReadAsync(ct)) return null;
        return new Futur(Convert.ToInt32(r["EVNPR_ID_EVNPR"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO").Trim(),
                         FormeLigne.Texte(r, "Source") is { Length: > 0 } s ? s : null);
    }

    /// <summary>L'echeance d'EcrivainSurveillanceIp pour un evenement attendu de cette IP (ExpirerAsync, CreerOpAsync).</summary>
    private static EcrivainSurveillanceIp.Echeance Echeance(Futur f, int idInstance, EtatIp ip, string nom)
        => new(f.Id, f.Code, true, f.Source, idInstance, ip.Role, nom, ip.Affaire);

    /// <summary>Le code « expire » d'un code d'evenement (R_CODEEVEPRO_CODE_EVE_PRO_EXPIRE : ISIGNI -> IPNAV, IPCONSOPOS -> IPCAD dans
    /// RIG_DEV) ; null sans code.</summary>
    private static async Task<string?> CodeExpireAsync(GesteEnCours geste, string code, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT R_CODEEVEPRO_CODE_EVE_PRO_EXPIRE FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct,
                                        new SqlParameter("@c", code)) is string { Length: > 0 } x && x.Trim().Length > 0 ? x.Trim() : null;

    /// <summary>Ce que le code d'un evenement dit de sa piece (CODE_EVE_PRO) : avec piece (R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES), nature,
    /// type et nom du deposant GED (les valeurs d'office du panneau, OPE_IPSUIVI.cs:3393-3423), libelle ecran (MetierTitreBase).</summary>
    internal sealed record PieceCode(bool Avec, string? Nature, string? TypeDeposant, string? NomDeposant, string? Libelle);

    private static async Task<PieceCode?> PieceCodeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        string C(string c) => col.Contains(c) ? c : $"CAST(NULL AS varchar(100)) AS {c}";
        await using var r = await geste.LireAsync(
            $"SELECT {C("R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES")}, {C("R_CODEEVEPRO_NATURE_DOC_GED")}, {C("R_CODEEVEPRO_TYPE_DEPOSANT_GED")}, "
            + $"{C("R_CODEEVEPRO_NOM_DEPOSANT_GED")}, {C("R_CODEEVEPRO_LIBELLE_ECRAN")} FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct,
            new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } v ? v : null;
        return new PieceCode(r["R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES"] is true or 1 or "1", T("R_CODEEVEPRO_NATURE_DOC_GED"),
                             T("R_CODEEVEPRO_TYPE_DEPOSANT_GED"), T("R_CODEEVEPRO_NOM_DEPOSANT_GED"), T("R_CODEEVEPRO_LIBELLE_ECRAN"));
    }

    /// <summary>Un document oceriser choisi au scan (DocumentOcerise : DOCUMENT_OCERISE), son fichier PDF et son marquage « pages blanches ».</summary>
    internal sealed record DocumentScanne(int Id, string NomFichier, DateTime? Creation, byte[] Fichier, bool PagesBlanches, bool Ocr);

    /// <summary>
    /// Le document scanne <paramref name="saisi"/> (son DOCOC_ID_DOCOC), s'il peut etre rattache comme RIG v2 le rattache depuis IPSUIVI.
    /// RIG v2 prend la voie DIFFEREE pour un document marque pour l'OCR (IsTraitementDiffere = un tag OCR_DIFFERE a « 1 »,
    /// Divers\DocumentOcerise.cs:59-68 ; DOCUMENT_OCERISE_TAGS) : la file VIDIGED_INDEX_TMP_OCR, que le batch TraitementDiffereProcNUM archive
    /// dans VidiGED (TraitementDiffereOCR.cs). Un document NON marque, RIG v2 l'archive AUSSITOT dans VidiGED (_TraitementDocOcSansOCR, :2393-2453 ;
    /// DocumentOcerise.CreateVidigedIndex -> RigVidiged.ArchiverDocument, un service hors de la base du greffe, que la V3 n'appelle pas) : la
    /// V3 le pose dans la MEME file, marque sans OCR (VITOC_OCR = 0, Ocr faux) -- le batch prend toutes les lignes non traitees
    /// (VidigedTmpOCR.GetAllVidigedTmpOCRATraiter, VidigedTmpOCR.cs:181-191) et, sans OCR ni sur la ligne ni sur le document, archive le PDF tel
    /// quel (« Pas de traitement à faire », TraitementDiffereOCR.cs:381-385), cree le VIDIGED_INDEX de l'evenement et repointe l'edition
    /// (:398-470) : le meme resultat, archive au passage du batch et non sur le moment, son VIDIGED_INDEX d'origine « DocumentOcerise_VIDI_OCR »
    /// au lieu de « DocumentOcerise ». Le batch tourne si l'OCR differe est actif (ACTIVER_OCR, COMMUN_RIG.RIG_PARAMETRE,
    /// TraitementDiffereOCR.cs:30-50), un reglage hors de la base du greffe que la V3 ne lit pas -- la voie OCR en depend de meme ; dans
    /// RIG_DEV, les 4 996 lignes de la file sont traitees (lu le 03/12/2026). Refus : un document reserve par un autre traitement
    /// (DOCOC_ID_UTLST_EN_COURS), sans fichier
    /// (« Fichier introuvable ou corrompu », CreateVidigedIndex), pas un PDF (RIG v2 le convertit, GetFichierPDF ; les 467 documents marques
    /// OCR de RIG_DEV sont des PDF, lu le 03/12/2026), ou deja en attente d'archivage.
    /// </summary>
    internal static async Task<(DocumentScanne? Document, string? Refus)> DocumentScanneAsync(GesteEnCours geste, string saisi, CancellationToken ct)
    {
        if (!int.TryParse(saisi, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return (null, $"« {saisi} » n'est pas un n° de document océrisé (un nombre).");
        foreach (var table in new[] { "v2.DOCUMENT_OCERISE", "v2.DOCUMENT_OCERISE_TAGS", "v2.VIDIGED_INDEX_TMP_OCR", "v2.GED_RIG" })
            if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(@t)", ct, new SqlParameter("@t", table)) is DBNull or null)
                return (null, $"La table {table[3..]} est absente de la base du greffe : la pièce scannée ne peut pas être rattachée.");
        var col = await RelancesRsurv.ColonnesAsync(geste, "v2.DOCUMENT_OCERISE", ct);
        DocumentScanne? doc = null;
        var reserve = false;
        await using (var r = await geste.LireAsync(
            "SELECT DOCOC_NOM_FICHIER, DOCOC_DATE_CREATION, DOCOC_FICHIER, "
            + (col.Contains("DOCOC_ID_UTLST_EN_COURS") ? "DOCOC_ID_UTLST_EN_COURS" : "CAST(NULL AS int) AS DOCOC_ID_UTLST_EN_COURS")
            + " FROM v2.DOCUMENT_OCERISE WHERE DOCOC_ID_DOCOC = @id", ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Aucun document océrisé ne porte le n° {id} dans la base du greffe.");
            reserve = r["DOCOC_ID_UTLST_EN_COURS"] is not DBNull;
            doc = new DocumentScanne(id, FormeLigne.Texte(r, "DOCOC_NOM_FICHIER"), FormeLigne.DateDe(r, "DOCOC_DATE_CREATION"),
                                     r["DOCOC_FICHIER"] as byte[] ?? [], false, false);
        }
        if (reserve) return (null, $"Le document océrisé n° {id} est pris par un autre traitement de RIG v2 (réservé) : le libérer avant de le rattacher.");
        if (doc.Fichier.Length == 0) return (null, $"Document océrisé n° {id} : Fichier introuvable ou corrompu");
        if (doc.Fichier.Length < 4 || doc.Fichier[0] != '%' || doc.Fichier[1] != 'P' || doc.Fichier[2] != 'D' || doc.Fichier[3] != 'F')
            return (null, $"Le document océrisé n° {id} n'est pas un PDF : RIG v2 le convertit avant de l'archiver (DocumentOcerise.GetFichierPDF), la V3 ne convertit pas d'image. Le rattacher dans RIG v2.");
        var ocr =Convert.ToInt32(await RelancesRsurv.Scalaire(geste,
            "SELECT COUNT(*) FROM v2.DOCUMENT_OCERISE_TAGS WHERE DOCOT_ID_DOCOC = @id AND DOCOT_TYPE = 'OCR_DIFFERE' AND DOCOT_DONNEES_OCERISEES = '1'", ct,
            new SqlParameter("@id", id)), CultureInfo.InvariantCulture) > 0;
        if (Convert.ToInt32(await RelancesRsurv.Scalaire(geste,
                "SELECT COUNT(*) FROM v2.VIDIGED_INDEX_TMP_OCR WHERE VITOC_ID_DOC_OCR = @id AND VITOC_DATE_TRAITEMENT IS NULL", ct,
                new SqlParameter("@id", id)), CultureInfo.InvariantCulture) > 0)
            return (null, $"Le document océrisé n° {id} attend déjà son archivage différé (VIDIGED_INDEX_TMP_OCR) : il est rattaché ailleurs.");
        var pagesBlanches = Convert.ToInt32(await RelancesRsurv.Scalaire(geste,
            "SELECT COUNT(*) FROM v2.DOCUMENT_OCERISE_TAGS WHERE DOCOT_ID_DOCOC = @id AND DOCOT_TYPE = 'PB_DIFFERE' AND DOCOT_DONNEES_OCERISEES = '1'", ct,
            new SqlParameter("@id", id)), CultureInfo.InvariantCulture) > 0;
        return (doc with { PagesBlanches = pagesBlanches, Ocr = ocr }, null);
    }

    /// <summary>
    /// La piece scannee <paramref name="doc"/> posee pour l'archivage differe, sur l'evenement <paramref name="idEve"/> de l'IP
    /// (_TraitementDocOcDiffere, OPE_IPSUIVI.cs:2455-2488 ; RecupererParametreDocument, :1611-1630 ; VidigedTmpOCR.CreateVidigedTmpOCRFromEvenement,
    /// JUDICIAIRE\VidigedTmpOCR.cs) :
    ///   - l'evenement porte la piece : nature GED du code (sinon « ISCAN »), type de deposant du code, son nom s'il est « AUTRE » ;
    ///   - le PDF en GED (GedRig.CreateGedRig : le fichier dans une archive ZIP, Divers\GedRig.cs:173-225), reference
    ///     « DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION » pour ne pas etre nettoye ;
    ///   - la ligne d'attente VIDIGED_INDEX_TMP_OCR : document, GED, numero source de l'evenement, OCR, pages blanches, cle « ||||| »,
    ///     commentaire « Ientite : role - Evt : source - Libelle : role - Evènement sur l'instance : CODE - date - libelle » (la forme des
    ///     lignes de RIG_DEV, VITOC 4999-5000) ;
    ///   - l'edition de la piece, non imprimee (PreparerObjectsEtEditions, :1733-1755), source VIDI_IDX_TMP_OCR (:2476-2481,
    ///     DemandeEditionPourServices.cs:40), libelle « nom du fichier date de creation », au document interne.
    /// Le batch de RIG v2 l'archive ensuite dans VidiGED, cree son VIDIGED_INDEX et repointe l'edition (TraitementDiffereOCR.cs:390-500).
    /// </summary>
    private static async Task<string> PoserPieceScanneeAsync(GesteEnCours geste, int idDemande, int idEve, string role, string codeEve, DateTime date,
        PieceCode piece, DocumentScanne doc, HashSet<string> colEve, CancellationToken ct)
    {
        var sets = new List<string> { "EVNPR_AVEC_PIECE_NUMERISE = 1" };
        if (colEve.Contains("EVNPR_NATURE_DOC_GED")) sets.Add("EVNPR_NATURE_DOC_GED = @nature");
        if (colEve.Contains("EVNPR_TYPE_DEPOSANT_GED")) sets.Add("EVNPR_TYPE_DEPOSANT_GED = @type");
        if (colEve.Contains("EVNPR_NOM_DEPOSANT_GED")) sets.Add("EVNPR_NOM_DEPOSANT_GED = @nom");
        if (colEve.Contains("EVNPR_ID_DEPOSANT_GED")) sets.Add("EVNPR_ID_DEPOSANT_GED = NULL");
        await geste.EcrireAsync($"UPDATE v2.EVENEMENT_PROCEDURE SET {string.Join(", ", sets)} WHERE EVNPR_ID_EVNPR = @e", ct,
            new SqlParameter("@nature", piece.Nature ?? "ISCAN"), new SqlParameter("@type", (object?)piece.TypeDeposant ?? DBNull.Value),
            new SqlParameter("@nom", piece.TypeDeposant == "AUTRE" && piece.NomDeposant is { } nd ? nd : DBNull.Value), new SqlParameter("@e", idEve));

        // Le PDF en GED et la ligne d'attente du batch.
        var source = await RelancesRsurv.Scalaire(geste, "SELECT EVNPR_NUMERO_SOURCE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @e", ct,
                                                  new SqlParameter("@e", idEve)) as string ?? "";
        var commentaire = $"Ientite : {role} - Evt : {source} - Libelle : {role} - Evènement sur l'instance : {codeEve} - "
                        + $"{date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}{(piece.Libelle is { } l ? $" - {l}" : "")}";
        var (numeroGed, idAttente) = await PoserEnAttenteAsync(geste, doc, "VITOC_NUM_SOURCE_EVENEMENT", source, commentaire, ct);

        // L'edition de la piece, non imprimee.
        var libelle = $"{doc.NomFichier} {(doc.Creation is { } c ? c.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture) : "")}".Trim();
        await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle, "VIDI_IDX_TMP_OCR",
            idAttente.ToString(CultureInfo.InvariantCulture), null, null, ct, new Dictionary<string, object?>
            {
                ["DMNED_IMPRESSION"] = false, ["DMNED_NUM_DOCUMENT_EDITION"] = numeroGed, ["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne",
                ["DMNED_LES_NUMEROS"] = role,
            });
        return $"pièce scannée n° {doc.Id} rattachée à l'événement {codeEve}, en attente d'archivage différé{(doc.Ocr ? "" : " sans OCR")} (VIDIGED_INDEX_TMP_OCR n° {idAttente})";
    }

    /// <summary>
    /// Le PDF du document scanne <paramref name="doc"/> en GED (GedRig.CreateGedRig : le fichier dans une archive ZIP, Divers\GedRig.cs:173-225),
    /// reference « DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION » pour ne pas etre nettoye, puis sa ligne d'attente VIDIGED_INDEX_TMP_OCR
    /// (VidigedTmpOCR.CreateVidigedTmpOCRFromEvenement / FromDecision, JUDICIAIRE\VidigedTmpOCR.cs:30-121) : document, GED, numero source de
    /// l'objet qui porte la piece (<paramref name="colonneSource"/> : VITOC_NUM_SOURCE_EVENEMENT ou VITOC_NUM_SOURCE_DECISION), OCR, pages
    /// blanches, cle « ||||| », commentaire tronque a la colonne (VerifieLongueurMax(true)). Rend le numero GED et la ligne d'attente.
    /// Partage par le suivi des IP (evenement) et la decision neuve d'une instance (EtapesInstanceV2, lot 60 du plan-0b5d53ce).
    /// </summary>
    internal static async Task<(string NumeroGed, int IdAttente)> PoserEnAttenteAsync(GesteEnCours geste, DocumentScanne doc, string colonneSource,
        string source, string commentaire, CancellationToken ct)
    {
        var nomFichier = string.Concat((doc.NomFichier.Length > 0 ? doc.NomFichier : $"document{doc.Id}").Split(Path.GetInvalidFileNameChars()));
        if (!nomFichier.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) nomFichier += ".pdf";
        byte[] archive;
        using (var memoire = new MemoryStream())
        {
            using (var zip = new System.IO.Compression.ZipArchive(memoire, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            await using (var entree = zip.CreateEntry(nomFichier).Open())
                await entree.WriteAsync(doc.Fichier, ct);
            archive = memoire.ToArray();
        }
        var numeroGed = Guid.NewGuid().ToString();
        var login = geste.Agent.CompteWindows;
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numeroGed, ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = nomFichier, ["GDRG_EXTENSION"] = "pdf",
            ["GDRG_REFERENCE"] = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION", ["GDRG_LOGIN_NT_ARCHIVAGE"] = login.Length > 35 ? login[..35] : login,
            ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        // VerifieLongueurMax(true) : tronque a la longueur de la colonne (en caracteres ; -1 = max).
        if (await RelancesRsurv.Scalaire(geste, """
                SELECT CASE WHEN TYPE_NAME(system_type_id) LIKE 'n%' AND max_length > 0 THEN max_length / 2 ELSE max_length END
                FROM sys.columns WHERE object_id = OBJECT_ID(N'v2.VIDIGED_INDEX_TMP_OCR') AND name = 'VITOC_COMMENTAIRE'
                """, ct) is { } longueur and not DBNull
            && Convert.ToInt32(longueur, CultureInfo.InvariantCulture) is > 0 and var max && commentaire.Length > max)
            commentaire = commentaire[..max];
        var ligne = new Dictionary<string, object?>
        {
            ["VITOC_DATE_CREATION"] = geste.Maintenant, ["VITOC_ID_DOC_OCR"] = doc.Id, ["VITOC_NUM_DOCUMENT_GED_RIG"] = numeroGed,
            [colonneSource] = source, ["VITOC_OCR"] = doc.Ocr, ["VITOC_PAGES_BLANCHES"] = doc.PagesBlanches,
            ["VITOC_IENTITE_KEY"] = "|||||", ["VITOC_COMMENTAIRE"] = commentaire,
        };
        // fix-ok: cause mesuree (lot 60 du plan-0b5d53ce, 15/12/2026, copie de dev) -- l'insertion comptait sur le DEFAULT 0 de RIG_DEV
        // (DF_VITOC_IS_ERREUR_CRITIQUE), que la copie de dev ne porte pas : « Cannot insert the value NULL into column VITOC_IS_ERREUR_CRITIQUE ».
        // RIG v2 l'ecrit lui-meme a faux (VIDIGED_INDEX_TMP_OCR.cs:184-185, champ de l'insertion) : la V3 aussi.
        if ((await RelancesRsurv.ColonnesAsync(geste, "v2.VIDIGED_INDEX_TMP_OCR", ct)).Contains("VITOC_IS_ERREUR_CRITIQUE"))
            ligne["VITOC_IS_ERREUR_CRITIQUE"] = false;
        var idAttente = await geste.InsererAsync("v2.VIDIGED_INDEX_TMP_OCR", "VITOC_ID_VITOC", ligne, ct);
        return (numeroGed, idAttente);
    }

    /// <summary>L'evenement attendu <paramref name="code"/> de l'instance SURVIENT a <paramref name="date"/> (PasserEnSurvenuEveProFutur,
    /// EvenementProcedure.cs:1968-1997 : dates mini, maxi et fixe effacees, texte a reconstruire) ; sans evenement attendu, il est
    /// d'abord cree attendu a cette date (AddEvenementProcedureFuturOuExpire("", code, false, date), OPE_IPSUIVI.cs:2795-2803).
    /// <paramref name="lie"/> : son suivant (R_CODEEVEPRO_CODE_EVE_PRO_FUTUR) est cree attendu, aux dates du code
    /// (creationEvenementFutur, :1769-1810). Rend l'id survenu et le code du suivant cree.</summary>
    private static async Task<(int Id, string? Suivant)> SurvenirAsync(GesteEnCours geste, int idInstance, string code, DateTime date, bool? aPersonne,
        bool lie, HashSet<string> colEve, CancellationToken ct)
    {
        var idFutur = await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE
            WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c AND ISNULL(EVNPR_SURVENU, 0) = 0 AND ISNULL(EVNPR_DELAI_EXPIRE, 0) = 0
            ORDER BY EVNPR_NUM_ORDRE, EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@i", idInstance), new SqlParameter("@c", code)) is int f ? f : (int?)null;
        var id = idFutur ?? await EvenementAttenduAsync(geste, idInstance, code, date, null, null, null, colEve, ct);
        var sets = new List<string> { "EVNPR_SURVENU = 1", "EVNPR_DATE = @d", "EVNPR_DATE_MAXI = NULL", "EVNPR_DATE_MINI = NULL", "EVNPR_DATE_FIXE = NULL" };
        if (colEve.Contains("EVNPR_TEXTE")) sets.Add("EVNPR_TEXTE = NULL");
        if (aPersonne is { } p && colEve.Contains("EVNPR_SIGNIF_A_PERSONNE")) sets.Add($"EVNPR_SIGNIF_A_PERSONNE = {(p ? 1 : 0)}");
        await geste.EcrireAsync($"UPDATE v2.EVENEMENT_PROCEDURE SET {string.Join(", ", sets)} WHERE EVNPR_ID_EVNPR = @id", ct,
            new SqlParameter("@d", date), new SqlParameter("@id", id));
        if (!lie) return (id, null);

        // Le suivant et ses dates (Outils.CalculDate{Maxi,Mini,Fixe}EveProSurvenuInstanceMesure : mois, sinon jours, sinon semaines).
        var colCode = await RelancesRsurv.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        if (!colCode.Contains("R_CODEEVEPRO_CODE_EVE_PRO_FUTUR")) return (id, null);
        string Col(string c) => colCode.Contains(c) ? c : $"CAST(NULL AS int) AS {c}";
        string? suivant = null;
        DateTime? maxi = null, mini = null, fixe = null;
        await using (var r = await geste.LireAsync($"""
            SELECT R_CODEEVEPRO_CODE_EVE_PRO_FUTUR,
                   {Col("R_CODEEVEPRO_MOIS_DATE_MAXI")}, {Col("R_CODEEVEPRO_JOURS_DATE_MAXI")}, {Col("R_CODEEVEPRO_SEMAINES_DATE_MAXI")},
                   {Col("R_CODEEVEPRO_MOIS_DATE_MINI")}, {Col("R_CODEEVEPRO_JOURS_DATE_MINI")}, {Col("R_CODEEVEPRO_SEMAINES_DATE_MINI")},
                   {Col("R_CODEEVEPRO_MOIS_DATE_FIXE")}, {Col("R_CODEEVEPRO_JOURS_DATE_FIXE")}, {Col("R_CODEEVEPRO_SEMAINES_DATE_FIXE")}
            FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", code)))
            if (await r.ReadAsync(ct))
            {
                suivant = FormeLigne.Texte(r, "R_CODEEVEPRO_CODE_EVE_PRO_FUTUR").Trim() is { Length: > 0 } s ? s : null;
                DateTime? Delai(string borne)
                {
                    int? N(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                    if (N($"R_CODEEVEPRO_MOIS_DATE_{borne}") is { } m) return date.AddMonths(m);
                    if (N($"R_CODEEVEPRO_JOURS_DATE_{borne}") is { } j) return date.AddDays(j);
                    if (N($"R_CODEEVEPRO_SEMAINES_DATE_{borne}") is { } sem) return date.AddDays(sem * 7);
                    return null;
                }
                (maxi, mini, fixe) = (Delai("MAXI"), Delai("MINI"), Delai("FIXE"));
            }
        if (suivant is null) return (id, null);
        var source = await RelancesRsurv.Scalaire(geste, "SELECT EVNPR_NUMERO_SOURCE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id", ct,
                                                  new SqlParameter("@id", id)) as string;
        await EvenementAttenduAsync(geste, idInstance, suivant, maxi, mini, fixe, source, colEve, ct);
        return (id, suivant);
    }

    /// <summary>Un evenement ATTENDU (futur) sur l'instance : Instance.AddEvenementProcedureFuturOuExpire (Instance.cs:571-600), numero
    /// d'ordre = nombre d'evenements + 1 (AddEvenementProcedure, :588-594), numero source neuf, lie a <paramref name="lie"/>.</summary>
    private static async Task<int> EvenementAttenduAsync(GesteEnCours geste, int idInstance, string code, DateTime? maxi, DateTime? mini, DateTime? fixe,
        string? lie, HashSet<string> colEve, CancellationToken ct)
    {
        var type = await RelancesRsurv.Scalaire(geste, "SELECT R_CODEEVEPRO_TYPE_EVE_PRO FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", ct,
                                                new SqlParameter("@c", code)) as string;
        var rang = Convert.ToInt32(await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i", ct,
                                                                new SqlParameter("@i", idInstance)), CultureInfo.InvariantCulture) + 1;
        var valeurs = new Dictionary<string, object?>
        {
            ["EVNPR_ID_INSTN"] = idInstance, ["EVNPR_CODE_EVE_PRO"] = code, ["EVNPR_SURVENU"] = false, ["EVNPR_DELAI_EXPIRE"] = false,
            ["EVNPR_DATE_MAXI"] = maxi, ["EVNPR_DATE_MINI"] = mini, ["EVNPR_DATE_FIXE"] = fixe, ["EVNPR_NUM_ORDRE"] = (short)rang,
            ["EVNPR_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(), ["EVNPR_NUMERO_SOURCE_EP_LIE"] = lie,
            ["EVNPR_TYPE_EVE_PRO"] = type is { Length: > 0 } t ? t[..1] : null,
        };
        return await CreationV2.InsererAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR",
            valeurs.Where(v => colEve.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    /// <summary>Les evenements attendus <paramref name="code"/> de l'instance EXPIRENT, texte a reconstruire (OPE_IPSUIVI.cs:1902-1907,
    /// :1964-1969).</summary>
    private static Task ExpirerFutursAsync(GesteEnCours geste, int idInstance, string code, HashSet<string> colEve, CancellationToken ct)
        => geste.EcrireAsync($"""
               UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_DELAI_EXPIRE = 1{(colEve.Contains("EVNPR_TEXTE") ? ", EVNPR_TEXTE = NULL" : "")}
               WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c AND ISNULL(EVNPR_SURVENU, 0) = 0 AND ISNULL(EVNPR_DELAI_EXPIRE, 0) = 0
               """, ct, new SqlParameter("@i", idInstance), new SqlParameter("@c", code));
}
