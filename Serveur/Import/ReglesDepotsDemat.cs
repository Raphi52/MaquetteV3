namespace RigV3.Serveur.Import;

/// <summary>
/// LES DEPOTS DEMATERIALISES (lot 33 du plan-ed72ac5b, 01/01/2027). Base/migrations/EDI-060_depots-demat.sql ; explique : docs/reconstruction/modele-v3/echanges.md § 8.
///
/// Quinze tables de RIG v2 disaient la meme chose, un depot recu d'un portail : elles se rangent dans edi.DepotDemat, chacune sous sa <see cref="Depot.Nature"/>, et se lisent par la vue de cette nature.
/// Les fichiers XML, JSON et binaires de la ligne sont dans edi.DepotContenu ; ce qui n'est qu'a une nature est dans sa table.
///
/// Mesure sur RIG_DEV entier le 01/01/2027 (lecture seule) : 332 000 depots, 412 000 messages, 1 275 000 pieces. Les liens sont sains, sauf 7 demandes et 8 instances d'enrolements que RIG v2 a supprimees ; 3 pieces
/// et 4 lignes du journal des suretes ne sont d'aucun depot.
/// </summary>
public static class DepotsDemat
{
    /// <summary>Ce que dit la colonne Nature d'un depot.</summary>
    public const string Comptes = "Comptes", Liasse = "Liasse", Actes = "Actes", Surete = "Surete", Notification = "Notification", ReponseNotification = "ReponseNotification", Mandataire = "Mandataire",
        Enrolement = "Enrolement", Avocat = "Avocat", Renvoi = "Renvoi", Conclusions = "Conclusions", TribunalDigital = "TribunalDigital", SiteWeb = "SiteWeb", Divergence = "Divergence", RetourAudience = "RetourAudience";

    /// <summary>Ce que dit la colonne Nature d'un contenu.</summary>
    public const string Technique = "Technique", Fonctionnel = "Fonctionnel", Paiement = "Paiement", Complement = "Complement", Json = "Json", Analyse = "Analyse", Flux = "Flux";

    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    /// <summary>Une table V2 rangee dans un tronc commun (edi.DepotDemat ou edi.EchangeDepot), lue et corrigee par la vue de sa nature.</summary>
    /// <param name="Tronc">Les colonnes qui vont au tronc.</param>
    /// <param name="Contenus">Les colonnes dont la valeur est un contenu : (colonne V2, nature du contenu, qui est aussi le nom de la colonne dans la vue).</param>
    public sealed record Depot(string Nature, string V2, string Vue, string CleV2, (string V2, string V3)[] Tronc, (string V2, string V3)[] Contenus, string? Propre, (string V2, string V3)[] Propres)
        : CarteTable(V2, Vue, CleV2, [.. Tronc, .. Propres, .. Contenus])
    {
        public Depot(string nature, string v2, string vue, string cleV2, (string V2, string V3)[] tronc, params (string V2, string V3)[] contenus) : this(nature, v2, vue, cleV2, tronc, contenus, null, []) { }

        public override string Schema => Recommandes.Schema;

        /// <summary>Un depot se joint par son numero neuf (IdDepotDemat, IdEchangeDepot) ; sa vue ne montre pas l'ancien.</summary>
        protected override string CleRendue => "Id";

        /// <summary>La table du tronc.</summary>
        public string Table { get; init; } = "edi.DepotDemat";

        /// <summary>La cle etrangere d'un contenu, ou de la table propre, vers le tronc.</summary>
        public string LienTronc => Table == "edi.EchangeDepot" ? "IdEchangeDepot" : "IdDepotDemat";

        /// <summary>Les lignes V2 qui ne sont d'aucun depot.</summary>
        public LignesEcartees[] LignesPerdues { get; init; } = [];

        private ColonneReprise Reprise((string V2, string V3) c) => new(c.V2, c.V3, Conversions.GetValueOrDefault(c.V2));

        private (string, string?)[] LiensDe(IEnumerable<ColonneReprise> colonnes) => [.. colonnes.Select(c => c.V3).Where(Cles.ContainsKey).Select(c => (c, Visees.TryGetValue(c, out var v) ? v : Cles[c]))];

        /// <summary>Les regles d'import : le tronc, la table propre, puis chaque contenu.</summary>
        public IEnumerable<TableImport> Regles()
        {
            ColonneReprise[] tronc = [new("", "Nature", Conversion.Constante(Nature)), .. Tronc.Select(Reprise), .. Complements];
            yield return ReglesPersonnes.Regle(Table, V2, new OrigineV2(V2, CleV2, tronc) { Jointure = Jointure, ColonnesEcartees = Ecartees, Ecartees = LignesPerdues }, LiensDe(tronc)) with { EstRecente = EstRecente };
            if (Propre is not null)
            {
                ColonneReprise[] propres = [new(CleV2, LienTronc), .. Propres.Select(Reprise)];
                yield return ReglesPersonnes.Regle(Propre, Propre == "edi.DemandeRenvoi" ? V2 : null, new OrigineV2(V2, CleV2, propres) { Jointure = Jointure, EstComplement = true }, [(LienTronc, V2), .. LiensDe(propres[1..])])
                    with { EstRecente = EstRecente };
            }
            foreach (var (colonne, nature) in Contenus)
                yield return ReglesPersonnes.Regle("edi.DepotContenu", $"{V2}:{nature}", new OrigineV2(V2, CleV2, [new(CleV2, LienTronc), new("", "Nature", Conversion.Constante(nature)), new(colonne, nature == Flux ? "Binaire" : "Texte")])
                    { EstComplement = true, Filtre = $"{colonne} IS NOT NULL", Ecartees = LignesPerdues }, (LienTronc, V2)) with { EstRecente = EstRecente };
        }
    }

    /// <summary>Les cles etrangeres du tronc et des tables propres, et la table V2 des lignes visees quand la table visee en reunit plusieurs.</summary>
    private static readonly Dictionary<string, string?> Cles = new()
    {
        ["IdDemande"] = null, ["IdDemandePieces"] = null, ["IdDossier"] = "DOSSIER_RCS", ["IdPassageCfe"] = null, ["IdDivergence"] = null, ["IdInstance"] = null, ["IdAudience"] = null, ["IdAudienceChoisie"] = null,
        ["TypeDepot"] = null, ["IdCompteValidation"] = null, ["IdAdresse"] = "ADRESSE_BASE", ["IdInscriptionRegistre"] = null, ["IdDepot"] = null, ["IdReclamationSuite"] = null, ["IdDepotDemat"] = null,
    };

    private static string Connu(string table, string cle, string alias, string colonne) => $"LEFT JOIN (SELECT {alias}x.{cle} AS Id FROM dbo.{table} AS {alias}x) AS {alias} ON {alias}.Id = {colonne}";

    private const string DansUneBase = "le greffe de la base : elle n'en porte qu'un";

    public static readonly Depot

        DesComptes = new(Comptes, "DEMAT_DCA", "ComptesRecus", "DMTDCA_ID_DMTDCA", Sous("DMTDCA_",
        [
            ("ID_DMTDCA", "Id"), ("DATE_CREATION", "RecuLe"), ("ETAT_TRAITEMENT", "Etat"), ("DATE_TRAITEMENT_RIG", "TraiteLe"), ("ARCHIVAGE_ETAT", "EtatArchivage"), ("DATE_ARCHIVAGE", "ArchiveLe"),
            ("DATE_RECEPTION_AT", "AccuseLe"), ("DATE_DEPOT", "DeposeLe"), ("NOM_FICHIER", "NomFichier"), ("CODE_IDENTIFIANT", "Siren"), ("NUM_GESTION", "NumeroGestion"), ("ORIGINE", "Portail"),
            ("DEPOT_EMETTEUR", "Emetteur"), ("DEPOT_IDENTIFIANT", "NumeroExterne"), ("NUMERO_NATIONAL_INPI", "NumeroNational"), ("IDREQUEST", "IdRequete"), ("MOTIF_REJET", "MotifRejet"), ("ID_DMND", "IdDemande"),
        ]), Sous("DMTDCA_", ("XML", Fonctionnel), ("XMLT", Technique), ("XML_PAIEMENT", Paiement), ("JSON_IA", Analyse)), "edi.DepotComptes", Sous("DMTDCA_",
        [
            ("RAISON_SOCIALE", "RaisonSociale"), ("FORME_JURIDIQUE", "FormeJuridique"), ("CONTACT", "Contact"), ("TYPE_COMPTE", "TypeComptes"), ("EXERCICE_MILLESIME", "Millesime"), ("EXERCICE_DUREE", "DureeExercice"),
            ("DATE_CLOTURE", "DateCloture"), ("CONFIDENTIALITE", "EstConfidentiel"), ("RESULTAT_CONFI", "EstResultatConfidentiel"), ("PRESENTATION_SIMPLIFIEE", "EstPresentationSimplifiee"),
            ("DISPENSE_ANNEXE", "EstDispenseAnnexe"), ("NOM_FICHIER_DECLA_CONFI", "FichierConfidentialite"), ("NOM_FICHIER_RESULTAT_CONFI", "FichierResultatConfidentiel"),
            ("NOM_FICHIER_PRESENTATION_SIMPLIFIEE", "FichierPresentationSimplifiee"), ("NOM_FICHIER_RAPPORT_CAC", "FichierRapportCommissaire"), ("NOM_FICHIER_BORDEREAU_MANDATAIRE", "FichierBordereauMandataire"),
            ("SIGNATURE_NUM_SERIE", "NumeroSignature"), ("SIGNATURE_DETENTEUR", "DetenteurSignature"), ("PURGE", "EstPurge"), ("DATE_GENERATION_ZIP", "ReponseZippeeLe"), ("ETAT_TRAITEMENT_IA", "EtatAnalyse"),
            ("DATE_TRAITEMENT_IA", "AnalyseLe"), ("DATE_TRAITEMENT_AUTO", "ValideAutoLe"), ("ID_UTLST_TRAITEMENT_AUTO", "IdCompteValidation"),
        ]))
        {
            Jointure = Clients.AgentConnu("DMTDCA_ID_UTLST_TRAITEMENT_AUTO"), Conversions = new() { ["DMTDCA_ID_UTLST_TRAITEMENT_AUTO"] = Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore") },
            Rendues = new() { ["DMTDCA_ID_UTLST_TRAITEMENT_AUTO"] = "(SELECT cpt.IdV2 FROM soc.Compte AS cpt WHERE cpt.Id = f.IdCompteValidation)" },
        },

        DesLiasses = new(Liasse, "DEMAT_LIASSE_CFE", "LiasseRecue", "DMTLCF_ID_DMTLCF", Sous("DMTLCF_",
        [
            ("DATE_CREATION", "RecuLe"), ("ETAT_TRAITEMENT", "Etat"), ("ARCHIVAGE_ETAT", "EtatArchivage"), ("DATE_ARCHIVAGE", "ArchiveLe"), ("ORIGINE", "Portail"), ("CODE_EMETTEUR", "Emetteur"), ("NUM_CREFO", "NumeroExterne"),
            ("NUM_LIAISON_EMETTEUR", "NumeroLiaison"), ("NUM_GESTION", "NumeroGestion"), ("NUMERO_NATIONAL_INPI", "NumeroNational"), ("AVEC_PAIEMENT", "EstAvecPaiement"), ("DATE_SAISINE_C01", "SaisiLe"),
            ("DATE_TRANSMISSION_C04", "TransmisLe"), ("DATE_RECEP_EDI", "RecuEdiLe"), ("ID_FLUENT", "IdFluxEntrant"), ("ID_DMND", "IdDemande"), ("ID_DMND_PJ", "IdDemandePieces"), ("ID_DSRCS", "IdDossier"),
        ]), Sous("DMTLCF_", ("XML", Fonctionnel), ("XMLT", Technique), ("XML_COMPLEMENT", Complement), ("XML_PAIEMENT", Paiement), ("JSON_FONCTIONNEL", Json), ("REPONSE_IA", Analyse))),

        DesActes = new(Actes, "DEMAT_DAS", "ActesRecus", "DMTDAS_ID_DMTDAS", Sous("DMTDAS_",
        [
            ("DATE_CREATION", "RecuLe"), ("ETAT_TRAITEMENT", "Etat"), ("ARCHIVAGE_ETAT", "EtatArchivage"), ("DATE_ARCHIVAGE", "ArchiveLe"), ("CODE_EMETTEUR", "Emetteur"), ("NUM_CREFO", "NumeroExterne"),
            ("NUM_CREFO_FORMALITE_ASSOCIEE", "NumeroFormalite"), ("NUM_LIAISON_FORMALITE_ASSOCIEE", "NumeroLiaison"), ("SIREN", "Siren"), ("NUM_GESTION", "NumeroGestion"), ("NUMERO_NATIONAL_INPI", "NumeroNational"),
            ("IDREQUEST", "IdRequete"), ("ID_DMND", "IdDemande"), ("ID_DMND_PJ", "IdDemandePieces"),
        ]), Sous("DMTDAS_", ("XML_FONCTIONNEL", Fonctionnel), ("XML_TECHNIQUE", Technique), ("XML_PAIEMENT", Paiement))),

        DesSuretes = new(Surete, "DEMAT_RSM", "SureteRecue", "DMTRSM_ID_DMTRSM", Sous("DMTRSM_",
        [
            ("DATE_CREATION", "RecuLe"), ("DATE_DEPOT", "DeposeLe"), ("ARCHIVAGE_ETAT", "EtatArchivage"), ("DATE_ARCHIVAGE", "ArchiveLe"), ("UUID_FORMALITE", "UuidFormalite"), ("NUM_INFOGREFFE", "NumeroExterne"),
            ("TYPE_FORMALITE", "Type"), ("CATEGORIE_SURETE", "CategorieSurete"), ("ID_DMND", "IdDemande"),
        ]), Sous("DMTRSM_", ("JSON_FORMALITE", Json))) { EstRecente = true, Ecartees = EcartsDeListe.Ecarter("DMTRSM_", (DansUneBase, "CODE_GREFFE")) },

        DesNotifications = new(Notification, "DEMAT_NOTIF", "NotificationRecue", "DMTNTF_ID_DMTNTF", Sous("DMTNTF_",
        [
            ("DATE_CREATION", "RecuLe"), ("DATE_RECEPTION_AT", "AccuseLe"), ("ETAT_TRAITEMENT", "Etat"), ("DATE_TRAITEMENT_RIG", "TraiteLe"), ("ARCHIVAGE_ETAT", "EtatArchivage"), ("DATE_ARCHIVAGE", "ArchiveLe"),
            ("CODE_GREFFE_EMETTEUR", "Emetteur"), ("IDENTIFIANT", "NumeroExterne"), ("REFERENCE_FORMALITE", "NumeroFormalite"), ("TYPE_NOTIF", "Type"), ("CODE_IDENTIFIANT", "CodeIdentifiant"), ("SIREN", "Siren"),
            ("NUM_GESTION", "NumeroGestion"), ("TEXTE_MENTION", "Texte"), ("MOTIF_REJET", "MotifRejet"), ("ID_DMND", "IdDemande"), ("ID_PSSCF", "IdPassageCfe"),
        ])) { Ecartees = EcartsDeListe.Ecarter("DMTNTF_", ("la date d'un fichier que RIG v2 ne fabrique pas : vide partout, sans lecteur", "DATE_GENERATION_ZIP")) },

        DesReponses = new(ReponseNotification, "DEMAT_NOTIF_CT", "ReponseNotificationRecue", "DMTCT_ID_DMTCT", Sous("DMTCT_",
        [
            ("DATE_CREATION", "RecuLe"), ("ARCHIVAGE_ETAT", "EtatArchivage"), ("DATE_ARCHIVAGE", "ArchiveLe"), ("GREFFE_EMETTEUR", "Emetteur"), ("ID_DMND", "IdDemande"), ("ID_PSSCF", "IdPassageCfe"),
        ])),

        DesMandataires = new(Mandataire, "DEMAT_CFEC_AJMJ", "DepotMandataire", "CFECAJ_ID_CFECAJ", Sous("CFECAJ_",
        [
            ("DATE_CREATION", "RecuLe"), ("DATE_DEPOT", "DeposeLe"), ("DEMAT_ETAT", "Etat"), ("ETAT_TRAITEMENT_RIG", "Suite"), ("DATE_TRAITEMENT_RIG", "TraiteLe"), ("MOTIF_REJET", "MotifRejet"), ("ID_DOC_COFFRE", "NumeroExterne"),
            ("NOM_DOCUMENT", "NomFichier"), ("DEMAT_CFEC_AJMJ_TYPE_DEPOT", "TypeDepot"), ("TYPE_DOC", "TypeDocument"), ("COMMENTAIRE_DEPOT", "Texte"), ("NOM_DEPOSANT", "NomDeposant"), ("COFFRE_DEPOSANT", "CoffreDeposant"),
            ("NUM_AFF_DEPOSANT", "NumeroAffaireDeposant"), ("NUMERO_AFF", "NumeroAffaire"), ("NOM_AFF", "NomAffaire"), ("NUM_SIREN", "Siren"), ("GUID_VIDIGED", "GuidPiece"), ("ID_DMND", "IdDemande"),
        ])),

        DesEnrolements = new(Enrolement, "DEMAT_RPJC_ENR", "EnrolementRecu", "RPJCE_ID_RPJCE", Sous("RPJCE_",
        [
            ("DATE_CREATION", "RecuLe"), ("DATE_DEMANDE", "DeposeLe"), ("DATE_RECEPTION_EXTELIA_CT", "AccuseLe"), ("ETAT", "Etat"), ("ETAT_TRAITEMENT_RIG", "Suite"), ("DATE_TRAITEMENT_RIG", "TraiteLe"), ("TYPE_REJET_RIG", "TypeRejet"),
            ("MOTIF_REJET_RIG", "MotifRejet"), ("MOTIF_REJET_EXTELIA_CT", "MotifRejetPortail"), ("REFERENCE_DEMANDE", "NumeroExterne"), ("CNBF_DEMANDE", "Cnbf"), ("NOM_FICHIER_ORIGINE", "NomFichier"), ("GUID_VIDIGED", "GuidPiece"),
            ("ID_DMND", "IdDemande"), ("ID_INSTN", "IdInstance"),
        ]), Sous("RPJCE_", ("FLUX", Flux)))
        {
            Jointure = Connu("DEMANDE", "DMND_ID_DMND", "dmd", "RPJCE_ID_DMND") + " " + Connu("INSTANCE", "INSTN_ID_INSTN", "ist", "RPJCE_ID_INSTN"),
            Conversions = new() { ["RPJCE_ID_DMND"] = Clients.SiConnu("dmd", "la demande, si RIG v2 l'a encore : aucune cle ne l'y tenait"), ["RPJCE_ID_INSTN"] = Clients.SiConnu("ist", "l'instance, si RIG v2 l'a encore : aucune cle ne l'y tenait") },
        },

        DesAvocats = new(Avocat, "DEMAT_RPJC_INS", "AvocatRecu", "RPJCI_ID_RPJCI", Sous("RPJCI_",
        [
            ("DATE_CREATION", "RecuLe"), ("DATE_DEMANDE", "DeposeLe"), ("DATE_RECEPTION_EXTELIA_CT", "AccuseLe"), ("ETAT", "Etat"), ("ETAT_TRAITEMENT_RIG", "Suite"), ("DATE_TRAITEMENT_RIG", "TraiteLe"),
            ("USER_TRAITEMENT_RIG", "TraitePar"), ("USER_EN_COURS", "PrisPar"), ("MOTIF_TRAITEMENT_RIG", "MotifRejet"), ("MOTIF_REJET_EXTELIA_CT", "MotifRejetPortail"), ("REFERENCE_DEMANDE", "NumeroExterne"),
            ("NUMERO_CNBF", "Cnbf"), ("NUMERO_SIREN", "Siren"), ("NOM_FICHIER_ORIGINE", "NomFichier"),
        ]), Sous("RPJCI_", ("FLUX", Flux)), "edi.MiseAJourAvocat", Sous("RPJCI_",
        [
            ("TYPE_MAJ", "TypeMaj"), ("TYPE_INTERVENANT", "TypeIntervenant"), ("PP", "EstPersonnePhysique"), ("NOM", "Nom"), ("PRENOM", "Prenom"), ("FORME_JURIDIQUE", "FormeJuridique"), ("DENOMINATION", "Denomination"),
            ("NUMERO_CNBF_STRUCTURE", "CnbfStructure"), ("ID_ADRBS", "IdAdresse"), ("TELEPHONE", "Telephone"), ("TELEPHONE2", "Telephone2"), ("TELEPHONE3", "Telephone3"), ("FAX", "Fax"), ("FAX2", "Fax2"), ("FAX3", "Fax3"),
            ("MAIL", "Courriel"), ("MAIL2", "Courriel2"), ("MAIL3", "Courriel3"),
        ])),

        DesRenvois = new(Renvoi, "DEMAT_RPJC_REN", "RenvoiRecu", "RPJCR_ID_RPJCR", Sous("RPJCR_",
        [
            ("DATE_CREATION", "RecuLe"), ("DATE_DEMANDE", "DeposeLe"), ("DATE_RECEPTION_EXTELIA_CT", "AccuseLe"), ("ETAT", "Etat"), ("ETAT_TRAITEMENT_RIG", "Suite"), ("DATE_TRAITEMENT_RIG", "TraiteLe"),
            ("USER_TRAITEMENT_RIG", "TraitePar"), ("USER_EN_COURS", "PrisPar"), ("CODE_REJET_RIG", "TypeRejet"), ("MOTIF_REJET_RIG", "MotifRejet"), ("MOTIF_REJET_EXTELIA_CT", "MotifRejetPortail"),
            ("REFERENCE_DEMANDE", "NumeroExterne"), ("CNBF_DEMANDE", "Cnbf"), ("NUMERO_AFFAIRE", "NumeroAffaire"), ("NOM_FICHIER_ORIGINE", "NomFichier"),
        ]), Sous("RPJCR_", ("FLUX", Flux)), "edi.DemandeRenvoi", Sous("RPJCR_",
        [
            ("DATE_AUDIENCE_INITIALE", "DateAudienceInitiale"), ("DATE_RENVOI_DEMANDEE", "DateRenvoiDemandee"), ("ID_AUDIENCE_CHOISIE", "IdAudienceChoisie"), ("DATE_PRONONCE_REJET_RIG", "DatePrononce"),
            ("DATE_RECEPTION_EXTELIA_AR", "AccuseRetourLe"),
        ])),

        DesConclusions = new(Conclusions, "DEMAT_RPJC_TRCNC", "ConclusionsRecues", "RPJCC_ID_RPJCC", Sous("RPJCC_",
        [
            ("DATE_CREATION", "RecuLe"), ("DATE_TRANSMISSION", "DeposeLe"), ("DATE_RECEPTION_EXTELIA_AI", "AccuseLe"), ("ETAT", "Etat"), ("ETAT_TRAITEMENT_RIG", "Suite"), ("DATE_TRAITEMENT_RIG", "TraiteLe"),
            ("USER_TRAITEMENT_RIG", "TraitePar"), ("USER_EN_COURS", "PrisPar"), ("MOTIF_TRAITEMENT_RIG", "MotifRejet"), ("MOTIF_REJET_EXTELIA_AI", "MotifRejetPortail"), ("REFERENCE_TRANSMISSION", "NumeroExterne"),
            ("CNBF_TRANSMISSION", "Cnbf"), ("NUMERO_AFFAIRE", "NumeroAffaire"), ("TYPE_DOCUMENT", "TypeDocument"), ("NB_PIECES", "NombrePieces"), ("NOM_FICHIER_ORIGINE", "NomFichier"), ("GUID_VIDIGED", "GuidPiece"),
        ]), Sous("RPJCC_", ("FLUX", Flux))),

        DuTribunalDigital = new(TribunalDigital, "DEMAT_TRIBUNAL_DIGITAL_CREFO", "DepotTribunalDigital", "DTDCREFO_ID_DTDCREFO", Sous("DTDCREFO_",
        [
            ("DATE_CREATION", "RecuLe"), ("ETAT_DEMAT", "Etat"), ("ETAT_TRAITEMENT_RIG", "Suite"), ("DATE_TRAITEMENT_RIG", "TraiteLe"), ("TYPE_REJET", "TypeRejet"), ("MOTIF_REJET", "MotifRejet"), ("TYPE_FORMALITE", "Type"),
            ("CODE_EMETTEUR", "Emetteur"), ("NUM_CREFO", "NumeroExterne"), ("NUM_AFFAIRE", "NumeroAffaire"), ("GUID_VIDIGED", "GuidPiece"), ("INDICE_TRANSMISSION", "IndiceTransmission"), ("DATE_SES_AR", "SesAccuseLe"),
            ("DATE_SES_ACCEPTEE", "SesAccepteLe"), ("DATE_SES_REJETEE", "SesRejeteLe"), ("DATE_SES_TRANSMISION_TRIDIG", "SesTransmisLe"), ("DATE_TRIDIG_RECU", "PortailRecuLe"), ("ERREUR_SES", "ErreurSes"),
            ("ID_DMND", "IdDemande"), ("ID_INSTN", "IdInstance"),
        ])) { EstRecente = true, Ecartees = EcartsDeListe.Ecarter("DTDCREFO_", ("sa demande de renvoi : c'est elle qui dit son depot (edi.DemandeRenvoi)", "ID_DTDREN")) },

        DuSiteWeb = new(SiteWeb, "WEB_DEMANDE", "DemandeSiteWeb", "WDMND_ID_WDMND", Sous("WDMND_",
        [
            ("DATE", "RecuLe"), ("ETAT", "Etat"), ("MOTIF_REJET", "MotifRejet"), ("ID_WEB", "NumeroExterne"), ("TYPE_DEMANDE_WEB", "Type"), ("ADRESSE_MAIL", "Courriel"), ("ID_INSTN", "IdInstance"),
        ])) { Conversions = new() { ["WDMND_ID_WEB"] = new("le numero du site, en texte", "CONVERT(nvarchar(20), {0})") } },

        DesDivergences = new(Divergence, "DIVERGENCE_DEMAT", "DivergenceRecue", "DIVDMT_ID_DIVDMT", Sous("DIVDMT_",
            ("DATE_CREATION", "RecuLe"), ("DATE_RECEP", "DeposeLe"), ("NUM_DIV", "NumeroExterne"), ("ID_DIVER", "IdDivergence")), Sous("DIVDMT_", ("JSON", Json))),

        // Le retour d'un proces-verbal d'audience par RAPTURE : aucun ecran ne le lit encore, la V3 a le sien (EcrivainRetourAudience).
        DesRetours = new(RetourAudience, "DEMAT_RAPTURE", "DepotDemat", "RAPTU_ID_RAPTU", Sous("RAPTU_",
        [
            ("DATE_CREATION", "RecuLe"), ("ETAT", "Etat"), ("DATE_TRAITEMENT", "TraiteLe"), ("MOTIF_ERREUR", "MotifRejet"), ("NUM_AFFAIRE", "NumeroAffaire"), ("NOM_FICHIER_ORIGINE", "NomFichier"),
            ("ID_AUDNC", "IdAudience"), ("ID_INSTN", "IdInstance"),
        ]), Sous("RAPTU_", ("FLUX", Flux)))
        { EstRecente = true, Filtre = "f.Nature = N'RetourAudience'", Rendues = new() { ["RAPTU_FLUX"] = "(SELECT c.Binaire FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = f.Id AND c.Nature = N'Flux')" }, Ecartees = EcartsDeListe.Ecarter("RAPTU_", (DansUneBase, "CODE_GREFFE"), ("l'appel de l'affaire : l'audience et l'instance le disent", "ID_APPAF")) },

        // ------------------------------------------------------------------------------------------ les messages echanges ensuite

        DesFormalites = new("Formalite", "DEMAT_MAJFO", "MessageFormalite", "MAJFO_ID_MAJFO", Sous("MAJFO_",
        [
            ("ID_MAJFO", "Id"), ("ID_DMTLCF", "IdDepotDemat"), ("SENS", "Sens"), ("NUM_ORDRE", "Ordre"), ("DATE_CREATION", "CreeLe"), ("EMETTEUR", "Emetteur"), ("INDICE_TRANS", "IndiceTransmission"), ("CLOTUREE", "EstCloture"),
            ("ID_DMND", "IdDemande"), ("ID_DMND_PJ", "IdDemandePieces"), ("ID_INSRC", "IdInscriptionRegistre"), ("ID_DPTRC", "IdDepot"), ("ID_EVATDT", "IdReclamationSuite"), ("ID_FLUSOR", "IdFluxSortant"), ("ID_FLUENT", "IdFluxEntrant"),
        ]), Sous("MAJFO_", ("XML_TECHNIQUE", Technique), ("XML_FONCTIONNEL", Fonctionnel), ("XML_COMPLEMENT", Complement), ("XML_PAIEMENT", Paiement), ("JSON_FONCTIONNEL", Json)))
        {
            Table = "edi.EchangeDepot", Conversions = new() { ["MAJFO_ID_DMTLCF"] = LeDepot("MAJFO_") }, Visees = new() { ["IdDepotDemat"] = LienImport.SelonLaLigne },
            Ecartees = LAutreDepot("MAJFO_"), Rendues = LesTroisDepots("MAJFO_"), LignesPerdues = [SansDepot("MAJFO_", "le message d'un depot que RIG v2 ne nomme pas")],
        },

        DesMessagesDeComptes = new(Comptes, "DEMAT_MAJFO_DCA", "MessageComptes", "MAJFO_ID_MAJFO", Sous("MAJFO_",
        [
            ("ID_DMTDCA", "IdDepotDemat"), ("SENS", "Sens"), ("NUM_ORDRE", "Ordre"), ("DATE_CREATION", "CreeLe"), ("EMETTEUR", "Emetteur"), ("INDICE_TRANS", "IndiceTransmission"), ("ID_DMND", "IdDemande"),
            ("ID_DPTRC", "IdDepot"), ("ID_EVATDT", "IdReclamationSuite"), ("ID_FLUSOR", "IdFluxSortant"), ("ID_FLUENT", "IdFluxEntrant"),
        ]), Sous("MAJFO_", ("XML_TECHNIQUE", Technique), ("XML_FONCTIONNEL", Fonctionnel), ("XML_PAIEMENT", Paiement)))
        { Table = "edi.EchangeDepot", Visees = new() { ["IdDepotDemat"] = "DEMAT_DCA" } },

        DesSuitesDeRenvoi = new(Renvoi, "DEMAT_RPJC_REN_HISTO", "EchangeDepot", "RPJCRH_ID_RPJCRH", Sous("RPJCRH_",
            ("ID_RPJCR", "IdDepotDemat"), ("ETAT_TRAITEMENT_RIG", "Suite"), ("DATE_TRAITEMENT_RIG", "CreeLe"), ("USER_TRAITEMENT_RIG", "TraitePar"), ("DATE_RENVOI", "DateRenvoi")))
        { Table = "edi.EchangeDepot", Filtre = "f.Nature = N'Renvoi'", Visees = new() { ["IdDepotDemat"] = "DEMAT_RPJC_REN" } };

    /// <summary>Une piece ou un message est d'une liasse, d'actes de societe ou d'une surete : trois colonnes de RIG v2, un seul depot.</summary>
    private static Conversion LeDepot(string p) => Conversion.LUnOuLAutre(("DEMAT_LIASSE_CFE", p + "ID_DMTLCF"), ("DEMAT_DAS", p + "ID_DMTDAS"), ("DEMAT_RSM", p + "ID_DMTRSM"));

    /// <summary>Les trois colonnes de RIG v2, chacune rendue quand le depot est de sa nature : une requete de RIG v2 cherche encore par elles.</summary>
    private static Dictionary<string, string> LesTroisDepots(string p) => new() { [p + "ID_DMTLCF"] = DepotSil(Liasse), [p + "ID_DMTDAS"] = DepotSil(Actes), [p + "ID_DMTRSM"] = DepotSil(Surete) };

    private static string DepotSil(string nature) => $"(SELECT dep.Id FROM edi.DepotDemat AS dep WHERE dep.Id = f.IdDepotDemat AND dep.Nature = N'{nature}')";

    /// <summary>Les pieces de quatre tables de RIG v2 sont dans une seule : celles d'une table sont celles de ses depots.</summary>
    private static string PiecesDe(params string[] natures) => $"EXISTS (SELECT 1 FROM edi.DepotDemat AS dep WHERE dep.Id = f.IdDepotDemat AND dep.Nature IN ({string.Join(", ", natures.Select(n => $"N'{n}'"))}))";

    private static ColonneEcartee[] LAutreDepot(string p) => EcartsDeListe.Ecarter(p, ("le depot dont il est : une seule colonne (IdDepotDemat)", "ID_DMTDAS ID_DMTRSM"));

    /// <summary>Le numero d'un document de la GED : uniqueidentifier dans deux tables de RIG v2, texte dans les autres et dans GED_RIG.</summary>
    private static readonly Conversion NumeroDeDocument = new("le numero du document, en texte", "LOWER(CONVERT(nvarchar(36), {0}))");

    private static LignesEcartees SansDepot(string p, string raison) => new($"{p}ID_DMTLCF IS NULL AND {p}ID_DMTDAS IS NULL AND {p}ID_DMTRSM IS NULL", raison);

    /// <summary>Une table V2 d'une seule table neuve : les pieces, les controles, les montants, les listes.</summary>
    public static readonly Recommandes.Table

        Emetteur = new("EMETTEUR_CREFO_MAJFO", "Emetteur", "R_EMETTEURCR_VALEUR", Sous("R_EMETTEURCR_",
        [
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("CODE_CLIENT", "CodeClient"), ("CODE_ABONNE", "CodeAbonne"), ("CODE_PARTENAIRE_EMETTEUR", "Partenaire"), ("DEMAT", "EstDemat"), ("CREFO", "EnvoieFormalites"),
            ("MAJFO", "RecoitFormalites"), ("CREFO_DCA", "EnvoieComptes"), ("MAJFO_DCA", "RecoitComptes"), ("CREFO_DAS", "EnvoieActes"), ("MAJFO_DAS", "RecoitActes"), ("UTILISABLE_SAISIE", "EstActif"),
        ])) { EstListe = true, Ecartees = EcartsDeListe.Ecarter("R_EMETTEURCR_", (EcartsDeListe.AncienCode, "SYNONYME")) },

        TypePiece = new("TYPE_PJ_CREFO", "TypePieceDepot", "R_TYPEPJCREF_VALEUR", Sous("R_TYPEPJCREF_",
        [
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("DEVELOPPE_EDIT", "LibelleDeveloppe"), ("CATEG_PJ", "Categorie"), ("VISUALISABLE", "EstVisualisable"), ("ABREGE_PIECE", "TypeActe"), ("NUM_ORDRE", "Ordre"),
            ("TYPE_ACIS", "TypeAcis"), ("INPI_PJ", "LibelleInpi"), ("INFOGREFFE_PJ", "LibelleInfogreffe"),
        ])) { EstListe = true, HorsListe = new([new("DEMAT_CREFO_PJ", "DMCOPJ_TYPE_PJ_CREFO")]) },

        TypeDepotMandataire = new("DEMAT_CFEC_AJMJ_TYPE_DEPOT", "TypeDepotMandataire", "CFECAJTD_VALEUR", Sous("CFECAJTD_",
            ("VALEUR", "Code"), ("LIBELLE_ECRAN", "Libelle"), ("CODE_EVE_PRO", "TypeEvenement"), ("UTILISABLE_SAISIE", "EstActif")))
        {
            EstListe = true, HorsListe = new([new("DEMAT_CFEC_AJMJ", "CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT")]),
            Ecartees = EcartsDeListe.Ecarter("CFECAJTD_", (EcartsDeListe.Suivi, "DATE_CREATION AUTEUR_CREATION DATE_MODIFICATION AUTEUR_MODIFICATION")),
        },

        MotifRenvoi = new("DEMAT_RPJC_REN_MOTIF_RENVOI", "MotifRenvoi", "RPJCRMR_CODE", Sous("RPJCRMR_",
            ("CODE", "Code"), ("LIBELLE", "Libelle"), ("DATE_OBLIGATOIRE", "EstDateObligatoire"), ("UTILISABLE_SAISIE", "EstActif")))
        { EstListe = true, EstRecente = true },

        // Les pieces d'une liasse, d'actes ou d'une surete gardent leur numero : l'acte d'une surete et l'adresse d'une piece le citent.
        Piece = new("DEMAT_CREFO_PJ", "PieceDepot", "DMCOPJ_ID_DMCOPJ", Sous("DMCOPJ_",
        [
            ("ID_DMCOPJ", "Id"), ("ID_DMTLCF", "IdDepotDemat"), ("DATE_CREATION", "RecueLe"), ("TYPE_PJ_CREFO", "TypePiece"), ("INDICE", "Indice"), ("NUM_ORDRE", "Ordre"), ("NOM_FICHIER", "NomFichier"), ("DATE_PIECE", "DatePiece"),
            ("SUPPRIME", "EstSupprimee"), ("DATE_MODIFICATION", "ModifieeLe"), ("DATE_SUPPRIME", "SupprimeeLe"), ("ETAT_INFOGREFFE", "EtatPortail"), ("ID_INPI", "ReferencePortail"), ("GUID_GED_RIG", "GuidPiece"),
        ]))
        {
            EstUneSource = true, Filtre = PiecesDe(Liasse, Actes, Surete), Rendues = LesTroisDepots("DMCOPJ_"), Liens = ["IdDepotDemat", "TypePiece"], Visees = new() { ["IdDepotDemat"] = LienImport.SelonLaLigne }, Ecartees = LAutreDepot("DMCOPJ_"),
            Conversions = new() { ["DMCOPJ_ID_DMTLCF"] = LeDepot("DMCOPJ_"), ["DMCOPJ_SUPPRIME"] = new("sans reponse : non", "ISNULL({0}, 0)"), ["DMCOPJ_DATE_PIECE"] = Conversion.JourSeul, ["DMCOPJ_GUID_GED_RIG"] = NumeroDeDocument },
        },

        PieceDuMandataire = new("DEMAT_CFEC_AJMJ_VIDIGED", "PieceDepot", "CFECAJV_ID_CFECAJV", Sous("CFECAJV_",
        [
            ("ID_CFECAJ", "IdDepotDemat"), ("DATE_CREATION", "RecueLe"), ("NATURE_DOC", "TypeDocument"), ("DEMAT_ETAT", "Etat"), ("DATE_TRAITEMENT", "TraiteeLe"), ("ID_EVNPR", "IdEvenement"), ("ID_DPTPC", "IdDepotProcedure"),
            ("ID_DMNED", "IdEdition"), ("FORCER_VIDIGED_SANS_DMNED", "EstSansEdition"), ("TYPE_DEPOSANT", "TypeDeposant"), ("ID_DEPOSANT", "NumeroDeposant"), ("NOM_DEPOSANT", "NomDeposant"), ("GUID_VIDIGED", "GuidPiece"),
        ])) { EstUneSource = true, Filtre = PiecesDe(Mandataire), Liens = ["IdDepotDemat", "IdEvenement", "IdDepotProcedure"], Visees = new() { ["IdDepotDemat"] = "DEMAT_CFEC_AJMJ" } },

        FichierNotification = new("DEMAT_NOTIF_FICHIERS", "PieceDepot", "DTNFIC_ID_DTNFIC", Sous("DTNFIC_",
            ("ID_DMTNTF", "IdDepotDemat"), ("NOM_FICHIER", "NomFichier"), ("TYPE_DOCUMENT", "TypeDocument"), ("BASE_VIDIGED", "BaseGed"), ("GUID_VIDIGED", "GuidPiece")))
        {
            EstUneSource = true, Filtre = PiecesDe(Notification), Liens = ["IdDepotDemat"], Visees = new() { ["IdDepotDemat"] = "DEMAT_NOTIF" }, Conversions = new() { ["DTNFIC_GUID_VIDIGED"] = NumeroDeDocument },
        },

        FichierReponse = new("DEMAT_NOTIF_CT_FICHIERS", "PieceDepot", "DTCTFIC_ID_DTCTFIC", Sous("DTCTFIC_", ("ID_DMTCT", "IdDepotDemat"), ("NOM_FICHIER", "NomFichier"), ("TYPE_DOCUMENT", "TypeDocument")))
        { EstUneSource = true, Filtre = PiecesDe(ReponseNotification), Liens = ["IdDepotDemat"], Visees = new() { ["IdDepotDemat"] = "DEMAT_NOTIF_CT" } },

        Controle = new("DEMAT_PJ_CONTROLE", "ControlePiece", "DMCTLPJ_ID_DMCTLPJ", Sous("DMCTLPJ_",
        [
            ("ID_DMCTLPJ", "Id"), ("ID_DMCOPJ", "IdPieceDepot"), ("ETAT_TRAITEMENT", "Etat"), ("RESULTAT", "Resultat"), ("CODE_ERREUR", "CodeErreur"), ("MESSAGE_ERREUR", "MessageErreur"), ("DATE_CREATION", "CreeLe"),
            ("DATE_TRAITEMENT", "TraiteLe"), ("ID_UTLST", "IdCompte"),
        ]))
        {
            EstRecente = true, Liens = ["IdPieceDepot", "IdCompte"], Visees = new() { ["IdPieceDepot"] = "DEMAT_CREFO_PJ" }, Jointure = Clients.AgentConnu("DMCTLPJ_ID_UTLST"),
            Conversions = new() { ["DMCTLPJ_ID_UTLST"] = Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore") }, Rendues = new() { ["DMCTLPJ_ID_UTLST"] = "(SELECT cpt.IdV2 FROM soc.Compte AS cpt WHERE cpt.Id = f.IdCompte)" },
            Ecartees = EcartsDeListe.Ecarter("DMCTLPJ_", ("le depot de la piece : la piece le dit deja", "ID_DEMAT TYPE_DEMAT")),
        },

        Tarif = new("DEMAT_TARIF", "TarifDepot", "DMTTRF_ID_DMTTRF", Sous("DMTTRF_",
            ("ID_DMTTRF", "Id"), ("ID_DMTDCA", "IdDepotDemat"), ("NOMENCLATURE", "Nomenclature"), ("RUBRIQUE", "Rubrique"), ("MONTANT_HT", "MontantHt"), ("MONTANT_TVA", "MontantTva"), ("MONTANT_TTC", "MontantTtc")))
        { Liens = ["IdDepotDemat"], Visees = new() { ["IdDepotDemat"] = "DEMAT_DCA" }, Sommes = ["MontantHt", "MontantTva", "MontantTtc"] },

        PaiementAnnonce = new("DEMAT_PAIEMENT", "PaiementDepot", "DMTPMT_ID_DMTPMT", Sous("DMTPMT_",
        [
            ("ID_DMTPMT", "Id"), ("ID_DMTDCA", "IdDepotDemat"), ("CLIENT_TYPE", "TypeClient"), ("CLIENT_COMPTE", "CompteClient"), ("MODE_PAIEMENT", "ModePaiement"), ("NOM_PAYEUR", "NomPayeur"), ("PRENOM_PAYEUR", "PrenomPayeur"),
            ("ID_ADRBS_PAYEUR", "IdAdressePayeur"), ("EMAIL_PAYEUR", "CourrielPayeur"), ("MONTANT", "Montant"), ("DATE", "PayeLe"), ("REFERENCE", "Reference"), ("VIREMENT_REFERENCE", "ReferenceVirement"),
        ])) { Liens = ["IdDepotDemat", "IdAdressePayeur"], Visees = new() { ["IdDepotDemat"] = "DEMAT_DCA", ["IdAdressePayeur"] = "ADRESSE_BASE" }, Sommes = ["Montant"] },

        StructureDAvocat = new("CNBF_CORRESP_STRUCTURE", "StructureAvocat", "CNBFC_ID_CNBFC", Sous("CNBFC_",
            ("ID_CNBFC", "Id"), ("NUMERO_CNBF", "NumeroCnbf"), ("NUMERO_CNBF_STRUCTURE", "NumeroCnbfStructure"), ("SIREN", "Siren"), ("ID_RPJCI", "IdDepotDemat")))
        { Liens = ["IdDepotDemat"], Visees = new() { ["IdDepotDemat"] = "DEMAT_RPJC_INS" } };

    private const string Formalite = "frm";

    /// <summary>La demande de renvoi annoncee par le Tribunal Digital : son depot est la ligne DEMAT_TRIBUNAL_DIGITAL_CREFO qui la porte.</summary>
    private static TableImport RenvoiDuTribunalDigital => RenvoiNumerique(new HashSet<string>());

    private static readonly string[] RenvoiTardives = ["DTDREN_ID_AUDIENCE_CHOISIE", "DTDREN_DATE_PRONONCE_REJET_RIG"];

    /// <summary>L'audience choisie et la date du prononce sont arrivees tard dans RIG v2 : une base qui ne les a pas encore les laisse vides.</summary>
    private static TableImport RenvoiNumerique(IReadOnlySet<string> absentes) => ReglesPersonnes.Regle("edi.DemandeRenvoi", "DEMAT_TRIBUNAL_DIGITAL_REN", new OrigineV2("DEMAT_TRIBUNAL_DIGITAL_REN", "DTDREN_ID_DTDREN",
        [
            new("", "IdDepotDemat", new Conversion("le depot qui la porte (DTDCREFO_ID_DTDREN)", "dep.Id")),
            .. Sous("DTDREN_",
            [
                ("NATURE_RENVOI", "NatureRenvoi"), ("NOM_NAISSANCE", "NomNaissance"), ("PRENOM", "Prenom"), ("REFERENCE_SAISINE", "ReferenceSaisine"), ("INIT_NUM_AUDIENCE", "NumeroAudienceInitiale"),
                ("INIT_DATE_AUDIENCE", "DateAudienceInitiale"), ("INIT_HEURE_AUDIENCE", "HeureAudienceInitiale"), ("INIT_HEURE_CONVOCATION", "HeureConvocationInitiale"), ("INIT_CHAMBRE", "ChambreInitiale"),
                ("RENV_NUM_AUDIENCE", "NumeroAudienceDemandee"), ("RENV_DATE_AUDIENCE", "DateRenvoiDemandee"), ("RENV_HEURE_AUDIENCE", "HeureAudienceDemandee"), ("RENV_HEURE_CONVOCATION", "HeureConvocationDemandee"),
                ("RENV_CHAMBRE", "ChambreDemandee"), ("CODE_MOTIF", "Motif"), ("LIBELLE_AUTRE_MOTIF", "AutreMotif"), ("ID_AUDIENCE_CHOISIE", "IdAudienceChoisie"), ("DATE_PRONONCE_REJET_RIG", "DatePrononce"),
            ])
                .Where(c => !absentes.Contains(c.Item1)).Select(c => new ColonneReprise(c.Item1, c.Item2)),
        ])
        {
            Jointure = "LEFT JOIN (SELECT crf.DTDCREFO_ID_DTDREN AS Renvoi, MIN(crf.DTDCREFO_ID_DTDCREFO) AS Id FROM dbo.DEMAT_TRIBUNAL_DIGITAL_CREFO AS crf GROUP BY crf.DTDCREFO_ID_DTDREN) AS dep ON dep.Renvoi = DTDREN_ID_DTDREN",
            ColonnesEcartees = EcartsDeListe.Ecarter("DTDREN_", ("le depot qui la porte le dit deja, et le traitement de la demande est le sien",
                "NUM_AFFAIRE CNBF ETAT ETAT_TRAITEMENT_RIG DATE_TRAITEMENT_RIG USER_TRAITEMENT_RIG CODE_REJET_RIG MOTIF_REJET_RIG")),
        }, [("IdDepotDemat", "DEMAT_TRIBUNAL_DIGITAL_CREFO"), ("Motif", null), .. absentes.Contains(RenvoiTardives[0]) ? Array.Empty<(string, string?)>() : [("IdAudienceChoisie", null)]]) with { EstRecente = true, ColonnesRecentes = absentes.Count > 0 ? [] : RenvoiTardives, SansColonnes = a => RenvoiNumerique(a.ToHashSet()) };

    /// <summary>Le journal d'une formalite des suretes. RIG v2 y ecrit l'identifiant de la formalite, et le depot quand il existe deja : le depot se retrouve par l'identifiant.</summary>
    private static TableImport JournalDesSuretes => ReglesPersonnes.Regle("edi.EchangeDepot", "DEMAT_RSM_LOG", new OrigineV2("DEMAT_RSM_LOG", "DMTLOG_ID_DMTLOG",
        [
            new("", "Nature", Conversion.Constante(Surete)), new("DMTLOG_ID_DMTRSM", "IdDepotDemat", new Conversion("le depot, ou celui de la formalite du meme identifiant", $"ISNULL({{0}}, {Formalite}.Id)")),
            .. Sous("DMTLOG_",
            [
                ("ID_MAJFO", "IdEchange"), ("ID_FLUENT", "IdFluxEntrant"), ("ID_FLUSOR", "IdFluxSortant"), ("TYPE_MOUVEMENT", "TypeMouvement"), ("SENS", "Sens"), ("GRAVITE", "Gravite"), ("VISIBLE_GREFFE", "EstVisibleGreffe"),
                ("LIBELLE", "Libelle"), ("ETAT_TRAITEMENT", "Etat"), ("CODE_EVENEMENT", "CodeEvenement"), ("AUTEUR_EVENEMENT", "AuteurEvenement"), ("DATE_EVENEMENT", "EvenementLe"), ("DATE_CREATION", "CreeLe"),
                ("ETAT_DEMANDE", "EtatDemande"),
            ]).Select(c => new ColonneReprise(c.Item1, c.Item2)),
            new("DMTLOG_ID_UTLST", "IdCompte", Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore")),
        ])
        {
            Jointure = $"LEFT JOIN (SELECT rsm.DMTRSM_UUID_FORMALITE AS Uuid, MIN(rsm.DMTRSM_ID_DMTRSM) AS Id FROM dbo.DEMAT_RSM AS rsm GROUP BY rsm.DMTRSM_UUID_FORMALITE) AS {Formalite} ON {Formalite}.Uuid = DMTLOG_UUID_FORMALITE " +
                Clients.AgentConnu("DMTLOG_ID_UTLST"),
            Ecartees = [new($"DMTLOG_ID_DMTRSM IS NULL AND {Formalite}.Id IS NULL", "la formalite n'est pas arrivee : aucun depot ne la porte")],
            ColonnesEcartees = EcartsDeListe.Ecarter("DMTLOG_", ("l'identifiant de la formalite : le depot le porte", "UUID_FORMALITE")),
        }, ("IdDepotDemat", "DEMAT_RSM"), ("IdEchange", "DEMAT_MAJFO"), ("IdCompte", null)) with { EstRecente = true };

    /// <summary>Le journal des suretes, sous ses noms V2.</summary>
    public static readonly Recommandes.Table Journal = new("DEMAT_RSM_LOG", "EchangeDepot", "DMTLOG_ID_DMTLOG", Sous("DMTLOG_",
    [
        ("ID_DMTRSM", "IdDepotDemat"), ("ID_MAJFO", "IdEchange"), ("ID_FLUENT", "IdFluxEntrant"), ("ID_FLUSOR", "IdFluxSortant"), ("TYPE_MOUVEMENT", "TypeMouvement"), ("SENS", "Sens"), ("GRAVITE", "Gravite"),
        ("VISIBLE_GREFFE", "EstVisibleGreffe"), ("LIBELLE", "Libelle"), ("ETAT_TRAITEMENT", "Etat"), ("CODE_EVENEMENT", "CodeEvenement"), ("AUTEUR_EVENEMENT", "AuteurEvenement"), ("DATE_EVENEMENT", "EvenementLe"),
        ("DATE_CREATION", "CreeLe"), ("ETAT_DEMANDE", "EtatDemande"), ("ID_UTLST", "IdCompte"),
    ])) { Filtre = "f.Nature = N'Surete'", Rendues = new() { ["DMTLOG_ID_UTLST"] = "(SELECT cpt.IdV2 FROM soc.Compte AS cpt WHERE cpt.Id = f.IdCompte)" } };

    /// <summary>Les depots et les messages, chacun avec sa vue.</summary>
    public static readonly Depot[] Depots =
    [
        DesComptes, DesLiasses, DesActes, DesSuretes, DesNotifications, DesReponses, DesMandataires, DesEnrolements, DesAvocats, DesRenvois, DesConclusions, DuTribunalDigital, DuSiteWeb, DesDivergences, DesRetours,
        DesFormalites, DesMessagesDeComptes, DesSuitesDeRenvoi,
    ];

    private static readonly Recommandes.Table[] Simples = [Emetteur, TypePiece, TypeDepotMandataire, Piece, PieceDuMandataire, FichierNotification, FichierReponse, Controle, Tarif, PaiementAnnonce, StructureDAvocat];

    private static readonly CodesHorsListe MotifsDesRenvois = new([new("DEMAT_TRIBUNAL_DIGITAL_REN", "DTDREN_CODE_MOTIF")]);

    private static TableImport LesPieces => Piece.Regle() is var r ? ReglesPersonnes.Regle(r.Cible, r.TableV2, r.Origine! with { Ecartees = [SansDepot("DMCOPJ_", "la piece d'un depot que RIG v2 ne nomme pas")] },
        ("IdDepotDemat", LienImport.SelonLaLigne), ("TypePiece", null)) : r;

    internal static IEnumerable<TableImport> Regles =>
    [
        .. Depots.SelectMany(d => d.Regles()), .. Simples.Where(t => t != Piece).Select(t => t.Regle()), LesPieces, (MotifRenvoi with { HorsListe = MotifsDesRenvois }).Regle(), RenvoiDuTribunalDigital, JournalDesSuretes,
    ];

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly CarteTable[] Tables = [.. Depots, .. Simples, MotifRenvoi, Journal];

    /// <summary>La carte d'une vue (« edi.LiasseRecue ») ou de la table V2 qu'elle remplace.</summary>
    public static Depot? De(string vueOuTable) => Depots.FirstOrDefault(d => string.Equals(d.Cible, vueOuTable, StringComparison.OrdinalIgnoreCase) || string.Equals(d.V2, vueOuTable, StringComparison.OrdinalIgnoreCase));
}

public sealed class ReglesDepotsDemat : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => DepotsDemat.Regles;
}

/// <summary>Les traces de deux traitements de RIG v2, sans lecteur : les valeurs changees par un retour d'audience, et l'erreur d'un envoi automatique au BODACC (Base/migrations/EDI-061_traces-de-la-v2.sql).</summary>
public sealed class ReglesTracesDeLaV2 : IReglesImport
{
    public string Domaine => "soc";

    private const string Changements = "AUDIT_IMPORT_RAPTURE", Erreurs = "BODACC_AUTO_ERREUR";

    private static ColonneReprise Dit(string v3, string texte) => new("", v3, Conversion.Constante(texte));

    public IEnumerable<TableImport> Tables =>
    [
        ReglesPersonnes.Regle("soc.Journal", Changements, new OrigineV2(Changements, "ARIMP_ID_ARIMP",
            [
                new("ARIMP_DATE", "Instant"), Dit("Source", "recopie-v2"), new("ARIMP_USER", "CompteV2"), Dit("Ecran", "Retour d'audience (RIG v2)"), Dit("Famille", "affaire"), Dit("Verbe", "a modifie"),
                new("", "Objet", new Conversion("la table et la colonne changees", "CONCAT(ARIMP_TABLE_CIBLE, '.', ARIMP_COLONNE_CIBLE)")), new("ARIMP_ID_INSTN", "IdObjet", new Conversion("l'instance, en texte", "CONVERT(varchar(20), {0})")),
                new("ARIMP_VALEUR_AVANT", "Avant"), new("ARIMP_VALEUR_APRES", "Apres"),
            ])
            {
                ColonnesEcartees = EcartsDeListe.Ecarter("ARIMP_", ("dites ensemble par Objet", "TABLE_CIBLE COLONNE_CIBLE"), ("l'audience et la procedure se lisent a l'instance", "ID_AUDNC ID_APPAF ID_PRCLL"), ("le greffe de la base", "CODE_GREFFE"),
                    ("le fichier recu et sa version : le depot le garde (edi.DepotDemat, RetourAudience)", "FICHIER_SOURCE RAPTURE_PATH RAPTURE_SCHEMA_VER RAPTURE_EXPORTED_BY RAPTURE_EXPORTED_AT COMMENTAIRE")),
            }) with { EstRecente = true },
        ReglesPersonnes.Regle("soc.ErreurTechnique", Erreurs, new OrigineV2(Erreurs, "BDCAE_ID_BDCAE",
            [
                new("BDCAE_ID_BDCAE", "Suivi", new Conversion("un suivi tire de son numero", "RIGHT(CONCAT('RV2-00000', {0}), 9)")), new("BDCAE_DATE", "Instant"), Dit("Niveau", "erreur"), Dit("Origine", "traitement"), Dit("Serveur", "RIG v2"),
                new("", "Programme", new Conversion("l'envoi automatique, et ce qu'il envoyait", "CONCAT('Envoi automatique au BODACC (', BDCAE_NATURE, ' ', BDCAE_TYPE_BORDEREAU, '), demande ', BDCAE_ID_DMND, ', annonce ', BDCAE_ID_BDCRC)")),
                new("BDCAE_MESSAGE", "Message"),
            ])
            { ColonnesEcartees = EcartsDeListe.Ecarter("BDCAE_", ("dits ensemble par Programme", "ID_BDCRC TYPE_BORDEREAU NATURE ID_DMND")) }) with { EstRecente = true },
    ];
}
