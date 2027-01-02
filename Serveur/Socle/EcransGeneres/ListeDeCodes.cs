using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Une liste de reference saisie par son code (les combos de RIG v2, Outils.makeSqlStandard) : sa table, sa colonne du code, sa
/// colonne « utilisable en saisie », et le nom de la liste que les messages montrent (celui de RIG v2, que l'agent connait).
/// Table et colonnes sont des constantes du code, jamais une saisie.
///
/// Deux formes pendant la reconstruction du modele (plan-ed72ac5b) : une liste encore en v2.* (<see cref="V2"/>, colonnes « R_&lt;PREFIXE&gt;_... »), et une
/// liste du modele cible (<see cref="Referentiel"/>), dans la FORME UNIQUE que toutes partagent (modele-cible.md § 2.3, lot 16) : Code (cle primaire), Libelle,
/// LibelleAbrege, LibelleEdition, LibelleDeveloppe, Ordre, EstActif. Une liste de plus : sa ligne dans <see cref="Neuves"/>, rien d'autre.
/// </summary>
internal sealed record ListeDeCodes(string Table, string Code, string Saisie, string Nom)
{
    /// <summary>Les listes a la forme unique, par le nom de RIG v2 : c'est lui que portent encore les colonnes des tables v2.* (« INSPP_CIVILITE » se lit dans
    /// ref.Civilite) et les messages.</summary>
    public static readonly IReadOnlyDictionary<string, string> Neuves = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ANCIEN_CODE_GREFFE"] = "ref.AncienCodeGreffe", ["CALENDRIER"] = "ref.Calendrier", ["CATEGORIE_JURIDIQUE"] = "ref.CategorieJuridique", ["CIVILITE"] = "ref.Civilite",
        ["CODE_APE"] = "ref.CodeApe", ["CODE_GREFFE"] = "ref.Greffe", ["CODE_NAF"] = "ref.CodeNaf", ["CODE_SITUATION"] = "ref.CodeSituation", ["DEPARTEMENT"] = "ref.Departement",
        ["ENTITE"] = "ref.Entite", ["FORME_JURIDIQUE_UTI"] = "ref.FormeJuridique", ["MENU_SOUSMENU"] = "ref.MenuSousMenu", ["MONNAIE"] = "ref.Monnaie",
        ["NATIONALITE"] = "ref.Nationalite", ["PAYS"] = "ref.Pays", ["PIECE_IDENTITE"] = "ref.PieceIdentite", ["QUALIF_PROFESSION"] = "ref.QualificationProfession",
        ["SENS_DATE_ENTOURAGE"] = "ref.SensDateEntourage", ["STATUT"] = "ref.Statut", ["STATUT_LOCAL"] = "ref.StatutLocal", ["TYPE_ADRESSE"] = "ref.TypeAdresse",
        ["TYPE_GREFFE"] = "ref.TypeGreffe", ["JURIDICTION_EXTERIEURE"] = "ref.Juridiction", ["TYPE_VOIE"] = "ref.TypeVoie",
        ["MOTIF_DILIGENCE"] = "rcs.MotifDiligence", ["NATURE_DILIGENCE"] = "rcs.NatureDiligence", ["NATURE_DILIGENCE_GESTION"] = "rcs.GestionDiligence",
        ["NATURE_DILIGENCE_GROUPE"] = "rcs.GroupeDiligence", ["TYPE_RELANCE"] = "rcs.TypeRelance",
        ["ABREGE_PIECE"] = "rcs.TypeActe", ["CODE_DUREE_SOCIETE"] = "rcs.DureeSociete", ["CATEGORIE_DEPOT"] = "rcs.CategorieDepot", ["CODE_EVENEMENT_RCS"] = "rcs.TypeEvenementRegistre", ["CODE_MENTION"] = "rcs.TypeMention",
        ["DIVERGENCE_REFERENCE"] = "rcs.TypeDivergence", ["DIVERGENCE_TYPE_MOTIF"] = "rcs.MotifDivergence",
        ["CODE_REGIME_MAT"] = "rcs.RegimeMatrimonial", ["CODE_REJET"] = "rcs.MotifRejetCasier", ["FONCTION_DIRIGEANT"] = "rcs.FonctionDirigeant", ["FORME_PIECE"] = "rcs.FormePiece", ["MOTIF_IMMAT"] = "rcs.MotifImmatriculation", ["NATURE_ACTE"] = "rcs.NatureActe", ["TYPE_COLLEGIAL"] = "rcs.OrganeCollegial", ["TYPE_EXERCICE"] = "rcs.TypeExercice",
        ["CATEGORIE_ETBLS_CFE"] = "rcs.CategorieEtablissement", ["DESTINATION_ETBLS_CFE"] = "rcs.DestinationEtablissement", ["ETAT_ETBLS_CFE"] = "rcs.EtatEtablissement",
        ["LIEU_EXERCICE_CFE"] = "rcs.LieuExercice", ["MODE_EXPLOITATION"] = "rcs.ModeExploitation", ["NATURE_ACTIVITES"] = "rcs.NatureActivite", ["ORIGINE_FONDS"] = "rcs.TypeOrigineFonds",
        ["ROLE_ENTOURAGE"] = "rcs.RoleEntourage",
        ["MODE_ARRIVEE"] = "rcs.ModeArrivee", ["TYPE_INS_RCS"] = "rcs.TypeInscriptionRegistre", ["TYPE_NON_INSCRIT"] = "rcs.MotifNonInscrit", ["TYPE_EVENEMENT"] = "rcs.TypeReclamation", ["COMMANDE_TYPE"] = "rcs.TypeCommande", ["MODELE_PROCESSUS"] = "rcs.Traitement", ["PARAMETRAGE_OP_RCS"] = "rcs.DepotOrdonnance", ["CODE_MOTIF"] = "ref.Motif", ["TYPE_RCS"] = "rcs.TypeRcs",
        ["CODE_ACTE_END"] = "rcs.TypeActeSurete", ["TYPE_BIEN"] = "rcs.TypeBien", ["TYPE_CATEGORIE_BIEN"] = "rcs.CategorieBien", ["TYPE_INSCRIPTION"] = "rcs.TypeSurete",
        ["TYPE_MMA"] = "rcs.TypeMentionSurete", ["TYPE_PATRIMOINE_EI"] = "rcs.TypePatrimoine", ["TYPE_REGISTRE"] = "rcs.TypeRegistre",
        ["CHAMBRE"] = "pcol.Chambre", ["CODE_CABINET"] = "pcol.Cabinet", ["SECTION"] = "pcol.Section", ["TYPE_AUD_CAB"] = "pcol.TypeAudience",
        ["CATEGORIE_TAE"] = "pcol.CategorieTae", ["CODE_ACTE_PROCE"] = "pcol.TypeActeProcedure", ["CODE_CLOTURE"] = "pcol.MotifCloture", ["CODE_EVE_PRO"] = "pcol.TypeEvenement", ["CODE_SOLUTION"] = "pcol.Solution",
        ["LIEN_CODEACTEPROCE_ENTITEPC"] = "pcol.RoleProcedure", ["LIEN_PRINCIPALE"] = "pcol.LienProcedure", ["PC_ETAT"] = "pcol.EtatProcedure", ["REGIME_PC"] = "pcol.RegimeProcedure",
        ["FONCTION_PC"] = "pcol.FonctionOrgane", ["CODE_MISSION"] = "pcol.TypeMission", ["TYPE_EVE_PRO"] = "pcol.FamilleEvenement", ["TYPE_PC"] = "pcol.TypeProcedure",
        ["CODE_AFFAIRE"] = "pcol.TypeAffaire", ["CODE_PLUMITIF"] = "pcol.TypePlumitif", ["NATURE_AFFAIRE"] = "pcol.NatureAffaire", ["TYPE_CLASSEMENT"] = "pcol.TypeClassement", ["TYPE_DECISION"] = "pcol.TypeDecision",
        ["AVANT_DIRE_DROIT"] = "pcol.AvantDireDroit", ["CODE_CHEF"] = "pcol.TypeChef", ["CODE_REPONSE"] = "pcol.TypeReponse", ["CONTRADICTOIRE"] = "pcol.Contradictoire", ["DELIVRANCE"] = "pcol.ModeDelivrance",
        ["EXECUTION_PROVISOIRE"] = "pcol.ExecutionProvisoire", ["NAT_AFF_PART"] = "pcol.NatureParticuliere", ["QUALIF_PARTIE"] = "pcol.QualitePartie", ["SENS_GENERAL"] = "pcol.SensDecision",
        ["TYPE_RECOURS"] = "pcol.TypeRecours",
        ["ETAT_CREANCE"] = "pcol.EtatCreance", ["TYPE_MESURE"] = "pcol.TypeMesure", ["TYPE_OPERATION"] = "pcol.TypeOperationMesure", ["TYPE_PARTICIPANT"] = "pcol.TypeParticipant", ["TYPE_PRV"] = "pcol.TypePrevention",
        ["CODE_CHIFFRE"] = "pcol.TypeChiffre", ["CODE_ETAPE_CALENDRIER"] = "pcol.TypeEtapeCalendrier", ["MODE_PRESENTATION"] = "pcol.ModePresentation", ["QUALIF_JURIDICTION"] = "pcol.QualiteJuridiction",
        ["QUALIF_PROCEDURE"] = "pcol.QualiteProcedure", ["DEMAT_ORIGINE"] = "pcol.OrigineInstance",
        ["INTERVENANT"] = "rcs.IntervenantRelance", ["PARAM_LRAR_INFOS"] = "edi.TypeRetourRecommande", ["SUIVI_ENVELOPPE_CODE_STATUT"] = "edi.CodeStatutPoste",
        ["CFE"] = "rcs.CentreFormalites", ["TYPE_LIASSE_CFE"] = "rcs.TypeLiasse", ["CHAMBRE_METIER"] = "ref.ChambreMetier", ["TRIBUNAL_DIGITAL_NATURE_DOC"] = "edi.NatureDocumentTribunal",
        ["JOURNAL_ANNONCES"] = "edi.JournalAnnonces", ["BODACC_CATEGORIE"] = "edi.CategorieAnnonce", ["MOTIF_REJET_BODACC"] = "edi.MotifRejetAnnonce", ["SYNONYME_BODACC"] = "edi.ZoneRectifiee",
        ["EDI_IM_MOTIF_REJET"] = "edi.MotifRejetInscription", ["EDI_IS_MOTIF_REJET"] = "edi.MotifRejetSurveillance", ["TYPE_NOTIFICATION"] = "edi.TypeNotification",
        ["MODELE_DOCUMENT"] = "edi.ModeleDocument", ["MODE_ENVOI"] = "edi.ModeEnvoi", ["CODE_DOCUMENT"] = "edi.TypeCopie",
        ["MODE_PAIEMENT"] = "fac.ModePaiement", ["CLIENT_GROUPE_REF"] = "fac.GroupeClient", ["CODE_TARIF_BODACC"] = "fac.TarifBodacc", ["CODE_LC_MODELE"] = "fac.ModeleLettreCheque", ["COMPTA_COMPTE"] = "fac.Compte", ["COMPTA_JOURNAL"] = "fac.JournalComptable", ["COMPTA_EXERCICE"] = "fac.ExerciceComptable",
    };

    /// <summary>Les listes FERMEES (modele-cible.md § 2.3) : ni table ni ligne a ajouter, un CHECK borne le code et son libelle est ici. Une source SQL aux colonnes Code et Libelle.</summary>
    public static readonly IReadOnlyDictionary<string, string> Fermees = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ENGAGE_STE"] = "(SELECT v.Code, v.Libelle FROM (VALUES (N'S', N'peut engager seul la société'), (N'C', N'peut engager conjointement la ste'), (N'N', N'Ne peut engager la société'), (N'X', N'Information Inconnue')) AS v (Code, Libelle))",
        // Un etablissement et ce qui s'y exerce (RCS-010) : les cases de la liasse, telles que RIG v2 les nomme.
        ["ETAT_HR"] = Fermee(("0", "sans précision"), ("1", "ancien siège supprimé"), ("2", "secondaire actif ancien siège"), ("3", "ancien secondaire supprimé"), ("4", "secondaire actif")),
        ["MAINTENU_SUPPRIME"] = Fermee(("0", "inapplicable"), ("1", "RCS hors ressort maintenu (EC)"), ("2", "RCS hors ressort supprimé"), ("3", "inconnu"), ("4", "hors ressort maintenu (étab. ppal)")),
        ["PRINCIPALE"] = Fermee(("1", "principale"), ("2", "accessoire"), ("3", "inconnu ou incertain")),
        ["ACTIVITE_ORIGINE_CFE"] = Fermee(("A", "Adjonction d'activité"), ("AD", "Adjonction + Disparition"), ("AR", "Adjonction + Reprise"), ("AU", "Adjonction + Autre"), ("AV", "Adjonction + Vente"), ("C", "Sortie de champ rcs, sup. partielle d'act."), ("D", "Disparition, sup. partielle d'act."), ("L", "Mise en LG, sup. partielle d'act."), ("M", "Sortie de champ rm, sup. partielle d'act."), ("R", "Reprise, sup. partielle d'act."), ("U", "Autre"), ("V", "Vente, sup. partielle d'act."), ("X", "Correction interne")),
        ["MODIF_DIRIGEANT_CFE"] = Fermee(("M", "Modification de la situation personnelle sans changement de fonction"), ("F", "Modification de fonction et si nécessaire, changement de la situation personnelle"), ("C", "Nvelle fonction (après cumule fct)"), ("P", "Partant"), ("T", "Nouveau pour Greffe (Cas du tsfert)"), ("N", "Nouveau"), ("X", "Correction interne"), ("Z", "Nvelle fonction (aprés chg fction)")),
        ["FISCAL_DECLARATION_CFE"] = Fermee(("BNC", "Régime spécial BNC"), ("DCON", "Déclaration controlée BNC"), ("MIC", "Micro Bic"), ("RF", "Revenu foncier"), ("RNBIC", "Réel normal BIC"), ("RNIS", "Réel normal  IS"), ("RSBIC", "Réel simplifié BIC"), ("RSIS", "Réel simpifié IS")),
        ["FISCAL_FRANCHISE_TVA_CFE"] = Fermee(("FRAN", "Franchise en base"), ("MR", "Mini Réel"), ("RN", "Réel normal"), ("RS", "Réel simplifié")),
        ["FISCAL_OPTION_TVA_CFE"] = Fermee(("AOIO", "Assujetissement à la TVA en cas d'opérations imposables sur option"), ("AOIO2", "Assujetissement TVA opérations imposables + Option déclaration annuelle"), ("DANN", "Option déclaration annuelle"), ("DTRI", "Option déclaration trimestrielle"), ("DTTV", "Option déclaration trimestrielle si TVA < 4000 €/an"), ("DTTV2", "Option déclaration trimestrielle TVA < 4000 €/an + Assujetissement TVA opérations imposables")),
        // L'etat d'une demande de casier judiciaire (RCS-011).
        ["ETAT_CJN"] = Fermee(("0", "à envoyer par la poste"), ("1", "à envoyer CJN"), ("2", "rejet casier (à corriger)"), ("3", "à communiquer juge"), ("4", "consulter parquet"),
            ("5", "régularisation en cours"), ("6", "modification en cours"), ("7", "radiation en cours"), ("8", "pas de casier"), ("9", "terminer, à archiver")),
        // L'etat d'une demande du guichet (RCS-014).
        ["ETAT_DEMANDE"] = DemandesRcs.Etats,
        // Une saisine du juge commis a la surveillance du registre (RCS-012).
        ["ETAT_JUGE_RCS"] = Fermee(("2", "à vérifier greffe"), ("3", "à communiquer juge"), ("5", "décision rendue"), ("6", "décision notifiée"), ("7", "appel formé"), ("8", "décision définitive"), ("9", "terminé")),
        // Une piece attendue d'une forme juridique au depot des comptes, et le domaine de commerce d'un navire (RCS-013).
        ["COMPATIBLE_DCA"] = Fermee(("0", "Jamais"), ("1", "Possible"), ("2", "Possible si CC"), ("3", "Possible si LIQ"), ("4", "Proposée"), ("5", "Proposée si CC"), ("6", "Obligatoire"), ("7", "Obligatoire (erreur)")),
        ["TYPE_DOMAINE_COMMERCE_NAVIRE"] = Fermee(("AQUACULT", "Aquaculture"), ("COMMERCE", "Commerce"), ("NAVIREETAT", "Navire de l'état"), ("PECHE", "Pêche"), ("PLAISANCE", "Plaisance")),
        // Les ports d'attache d'un navire (QuartiersMaritimes.cs).
        [QuartierMaritime] = Fermee(QuartiersMaritimes.Valeurs),
        // Une procedure collective (PCOL-003).
        ["ETAT_PC"] = Fermee(("1", "en période d'observation"), ("2", "en cours hors période d'observation"), ("3", "clotûre avec maintien mentions"), ("4", "en cours d'exécution du plan"), ("5", "clotûre extinction"),
            ("8", "indeterminé (ouverture certaine)"), ("9", "indeterminé (ouverture inconnue)"), ("N", "non ouverte"), ("10", "sauvegarde"), ("14", "rétablissement professionnel"), ("15", "traitement de sortie de crise")),
        ["MODALITE_INSOLVABILITE"] = Fermee(("1", "Non concerné"), ("2", "Principale"), ("3", "Secondaire"), ("4", "Territoriale")),
        // Une decision (PCOL-010).
        ["RESSORT"] = Fermee(("0", "inapplicable ou inconnu"), ("1", "en premier ressort"), ("2", "en dernier ressort")),
        ["ETAT_REDACTION"] = Fermee(("0", "à créer"), ("1", "brouillon"), ("2", "projet en révision"), ("3", "projet révisé à rendre"), ("4", "jugement rendu avant signature"), ("5", "jugement rendu et signé")),
        ["LIEN_DATES_JAL"] = Fermee(("au", "du ... au ..."), ("et", "et aussi le ..."), ("RE", "rectificatif du ...")),
        // L'envoi d'une notification du greffe (Docaposte).
        ["ETAT_TRAITMENT"] = Fermee(("2", "A envoyer"), ("3", "Envoyé"), ("4", "Réceptionné"), ("5", "Refusé Greffe"), ("6", "Validé Greffe"), ("8", "Erreur envoi"), ("9", "Rejet Docapost"), ("10", "Clôturé")),
        // Une annonce legale (EDI-027) : au BODACC, dans un journal ; son type, edi.TypeAnnonce, se lit par support.
        ["ETAT_BODACC"] = Fermee(("1", "à envoyer"), ("10", "rectif. (rejet) fait, à vérifier"), ("11", "annulation à envoyer (XML)"), ("12", "envoi suspendu, attente AP"), ("13", "préparé (borenv effectué)"),
            ("14", "envoi suspendu par le greffe"), ("2", "envoyé"), ("3", "rectif. (rejet) à envoyer"), ("4", "rectif. (rejet) envoyé"), ("5", "publicité faite, à vérifier"), ("6", "publicité faite et vérifiée"),
            ("7", "envoi suspendu, attente siren"), ("8", "à envoyer après suspension"), ("9", "rejet Bodacc, à rectifier"), ("99", "extraction en erreur")),
        ["ETAT_PUBLICITE"] = Fermee(("1", "à envoyer"), ("2", "envoyé"), ("5", "à vérifier"), ("6", "Vérifié OK")),
        // Un depot dematerialise (EDI-060) : l'etat de son echange, et celui d'une notification recue d'un autre greffe.
        ["DEMAT_ETAT"] = Fermee(("1", "Intégré avec succès"), ("2", "Traité par le greffe"), ("3", "Envoyé à Extelia"), ("4", "Validé par Extelia"), ("8", "Erreur d'envoi à Extelia"),
            ("9", "Rejeté par Extelia"), ("10", "Ne pas envoyer à Extelia")),
        ["ETAT_DEMAT_NOTIF"] = Fermee(("1", "En Attente"), ("2", "Traité Greffe"), ("3", "Envoyé"), ("4", "Réceptionné"), ("8", "Erreur envoi"), ("9", "Rejet Docapost")),
        ["TYPE_BODACC"] = "(SELECT Code, Libelle, EstActif FROM edi.TypeAnnonce WHERE Support = N'Bodacc')",
        ["TYPE_JAL"] = "(SELECT Code, Libelle, EstActif FROM edi.TypeAnnonce WHERE Support = N'Journal')",
    };

    public const string QuartierMaritime = "QUARTIER_MARITIME";

    private static string Fermee(params (string Code, string Libelle)[] valeurs)
        => $"(SELECT v.Code, v.Libelle FROM (VALUES {string.Join(", ", valeurs.Select(v => $"(N'{v.Code}', N'{v.Libelle.Replace("'", "''")}')"))}) AS v (Code, Libelle))";

    /// <summary>Une liste encore en v2.* : R_&lt;PREFIXE&gt;_VALEUR et R_&lt;PREFIXE&gt;_UTILISABLE_SAISIE.</summary>
    public static ListeDeCodes V2(string table, string prefixe) => new(table, $"{prefixe}_VALEUR", $"{prefixe}_UTILISABLE_SAISIE", table[3..]);

    /// <summary>La liste du modele cible qui reprend la table <paramref name="nomV2"/> de RIG v2 (« PAYS » : ref.Pays). Une table hors de
    /// <see cref="Neuves"/> est une faute du code : refusee.</summary>
    public static ListeDeCodes Referentiel(string nomV2)
        => Neuves.TryGetValue(nomV2, out var table) ? new(table, "Code", "EstActif", nomV2)
         : throw new ArgumentException($"{nomV2} n'est pas une liste de codes du modele cible (ListeDeCodes.Neuves).", nameof(nomV2));

    /// <summary>La liste fermee <paramref name="nomV2"/> (<see cref="Fermees"/>) : tous ses codes se saisissent.</summary>
    public static ListeDeCodes DeFermee(string nomV2) => new(Fermees[nomV2] + " AS f", "Code", "1", nomV2);

    /// <summary>La colonne neuve d'une forme de libelle de RIG v2 (« DEVELOPPE_EDIT » de R_PAYS_DEVELOPPE_EDIT).</summary>
    public static string Forme(string colonneV2) => colonneV2 switch
    {
        "LIBELLE_ECRAN" => "Libelle",
        "ABREGE_EDIT" => "LibelleAbrege",
        "SIMPLIFIE_EDIT" => "LibelleEdition",
        "DEVELOPPE_EDIT" => "LibelleDeveloppe",
        "EXHAUSTIF_EDIT" => "LibelleExhaustif",   // ref.FormeJuridique, pcol.TypeEvenement, pcol.TypeDecision seules
        _ => throw new ArgumentException($"{colonneV2} n'est pas une forme de libelle des listes du modele cible.", nameof(colonneV2)),
    };

    /// <summary>Les codes qu'une liste propose a la saisie (alias C, L), dans l'ordre que le greffe leur donne, sinon par libelle.</summary>
    /// <param name="table">Une table de <see cref="Neuves"/>.</param>
    /// <param name="condition">Une condition de plus sur ses colonnes (constante du code) ; vide : aucune.</param>
    public static string ChoixSql(string table, string condition = "")
        => $"SELECT Code AS C, Libelle AS L FROM {table} WHERE EstActif = 1{(condition.Length == 0 ? "" : $" AND {condition}")} ORDER BY ISNULL(Ordre, 2147483647), Libelle, Code";
}
