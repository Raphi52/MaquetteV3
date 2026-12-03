using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Immatriculation d'une société » (PROC_IMMAT) : « Valider la formalité » d'une immatriculation principale de société commerciale par
/// création (processus B1_C de RIG v2) DEPUIS UNE DEMANDE RECUE -- arrivee au guichet ou venue du guichet unique (INPI) --, ou comme une
/// formalite neuve du guichet (B1_C est au menu de RIG v2, PROCF_VISIBLE_DANS_MENU = 1 : sans numero de demande, la demande est creee, numerotee
/// DMD avec son affaire, a la validation : CreationV2.CreerDemandeAsync). Le dossier RCS nait
/// ici, comme dans RIG v2 (ULT_E_RCS_INIT.cls:206-213 : un processus de creation saute l'etape d'entree, le dossier nait de la formalite).
/// Mode d'emploi des ecrivains : EcrivainEcran.cs. Plan-0b5d53ce, lot 11 (03/12/2026).
///
/// SOURCE (ancien RIG) : la saisie est le MODELE du processus B1_C du moteur VB6 (MODELE_PROCESSUS 962), instancie par demande dans
/// v2.ETAPE / OPERATION / ULT -- chaque champ y nomme sa TABLE et sa COLONNE (lu dans RIG_DEV le 03/12/2026 sur la demande 7035482, ARCH
/// MARKET) ; et ce qu'une B1_C VALIDEE a ecrit, table par table (demande 7029838, A PLUS DANS LE BUS, dossier 214692, action 1549833 ;
/// meme profil sur les 300 B1_C validees les plus recentes de RIG_DEV). Sources VB6 : D:\RigApplication\Source\VB6\Bin Ult.
///
/// CE QUE « Valider la formalité » CONTROLE (avant toute ecriture ; un refus met le champ en rouge, toutes les erreurs a la fois) :
///   1. la demande, si un numero est saisi : une B1_C du greffe, ni validee, ni terminee, ni refusee, ni supprimee ; la date d'arrivee (RACR_1A
///      « 1DT02 Date Arrivée », obligatoire ; vide pour une demande recue : sa date de creation, proposee par « Vérifier ») pas apres le jour ;
///   2. le SIREN (ULT_ALABRONE\ULT_G1SIR02.cls:61-125 : longueur 9, chiffres, cle de Luhn, au mot pres) et qu'aucun dossier du greffe ne le porte
///      deja (RDOS_1C « TITREROUGE Siren disponible ») ; la date d'immatriculation (RDOS_1C 5DTW, le jour si vide) pas apres le jour ;
///   3. l'entreprise : denomination et forme juridique obligatoires (RIPM_RL 1AP21, 1CD02), la forme connue de FORME_JURIDIQUE_UTI ; le capital
///      (ULT_MLALISSE_LOT1\ULT_VERIFCAPS.cls:61-160, au mot pres : numerique, positif, renseigne quand R_FORMEJURID_VERIF_CAPITAL l'exige sauf
///      capital variable) ; la duree, de 1 a 99 ans ;
///   4. le siege : voie, code postal (cinq chiffres en France) et commune (ETB_SIEGE S6EF01 « adresse », obligatoire) ; la date de debut
///      d'activite (ETB_PCPEC 1DT01, obligatoire) ; l'activite declaree (RPAC_1C 1TL01, obligatoire) ;
///   5. chaque dirigeant : fonction connue de FONCTION_DIRIGEANT (RDIR_1S 1CD02), civilite, nom, prenoms, date et lieu de naissance (RDPP_1C,
///      obligatoires), domicile (RDIR_1S S6EF01) ; la date de naissance avant le jour (ULT_CPETIOT\ULT_VRFAGEPP.cls:67-71, bloquant) -- moins de 18
///      ou plus de 90 ans est signale sans bloquer (:73-80, avertissement de RIG v2) ;
///   6. les actes : la date des statuts (2RACT_S, STC) ; le premier exercice : sa date de cloture (REXE_PM 1DT01, obligatoire), apres le debut ;
///   7. la facturation : le client a facturer, obligatoire (etape 1CLIENTN « Sélection du client », TYPCLI obligatoire), puis
///      FacturationV2.PreparerAsync (articles RCSIMPMC1 : 21-RCIPM « Immatriculation d'une personne morale », commentaire « PM <denomination> »
///      (RDOS_1C 0COMFACT), 21-42 « Immatriculation principale par création de société » (ADD_CREA « 202;202BIS »), 21-52 « Dépôt d'actes »
///      (ADD_ART « 211 ») -- les codes de la periode tarifaire de la date d'arrivee) ;
///   8. l'annonce BODACC : le type BODACC de l'evenement CCREB (BodaccV2.EvenementAsync, A0020 dans RIG_DEV).
///
/// CE QUE LA VALIDATION ECRIT (etape 9RMJ01 « enregistrer RCS (validation) » ; colonnes et valeurs de la B1_C 7029838) :
///   - les numeros : d'arrivee RA1 (ACTION_RCS.NUM_ARRIVEE, RACR_1A 5NUM_RA1), de gestion RGB (DOSSIER_RCS.NUM_GESTION, RDOS_1C 5NUM_RGB : type
///     B1), chronologique RC1 (INSCRIPTION_RCS.NUM_CHRONO, RINS_1A 5NUM_RC1), de depot RD1 (DEPOT_RCS.NUM_DEPOT, RDEP 5NUM_RD1), du casier RCJN
///     (CASIER_JUDICIAIRE.NUM_CHRONO, RCJU_1C 5NUM_ALL « RCJN ») -- un numero refuse : rien n'est ecrit ;
///   - l'adresse du siege et le domicile de chaque dirigeant (rec.Adresse = ADRESSE_BASE) ; l'entreprise (rec.Entreprise = ENTREPRISE : SIREN,
///     civilite « PM », designation, forme, NAF, etat 3, sans fiche sommaire) ; le DOSSIER (rec.DossierRcs = DOSSIER_RCS : type B1, numero de
///     gestion, SIREN, immatriculation et premiere immatriculation, motif C, etat 1, etat info 1, etat VAX 0101, mises a jour du jour) ;
///   - l'inscrit PM (v2.INSCRIT_PM : denomination, sigle, nom commercial, forme, associe unique, duree, expiration, cloture statutaire jjmm,
///     BODACC a publier) et son capital (v2.CAPITAL) ; l'activite du dossier et celle de l'etablissement (v2.ACTIVITE) ;
///   - le siege SPM et l'etablissement principal EPM (v2.ETABLISSEMENT : NIC 00011, categorie SEP, etat CFE O, greffe, origine C, exploitation
///     D, debut, enseigne, permanent) ;
///   - l'action du registre (rec.ActionRegistre = ACTION_RCS : arrivee, B1_C, etat 1, etat info 1), son inscription (v2.INSCRIPTION_RCS : type
///     I, date de formalite, envoi INPI), son evenement CCREB (v2.EVENEMENT_RCS « Constitution d'une société commerciale par création du
///     <debut> », objet du depot), son depot (v2.DEPOT_RCS categorie A, saisie simplifiee, etat VAX 0101) et ses actes (v2.ACTE_DEPOSE : STC,
///     BANQ, LSOU « <piece> du <date> », commandables) ; la mention CCREB (v2.MENTION_OBSERVATION, numero = le chronologique) ;
///   - le premier exercice (v2.EXERCICE : type 1, limite d'AGO cloture + 6 mois, limite de depot + 8 mois, au dernier jour du mois, non depose,
///     precedent ressort, etat DCA 00) ;
///   - chaque dirigeant (v2.DIRIGEANT : fonction, personne physique, nouveau « N », ordre ; v2.DIRIGEANT_PP : identite) et sa demande au
///     casier judiciaire national (v2.CASIER_JUDICIAIRE : etat 1 « à envoyer », motif IRC, que le service CJN de RIG v2 reprend) ;
///   - la DEMANDE validee (V, dossier, action, numero indicatif = le numero de gestion, numeros « chrono-depot », date de validation) ; sa
///     facture (FacturationV2.EcrireAsync) ; les editions « lot un » qu'une B1_C validee porte dans RIG_DEV (300 sur 300, v2.LIGNE_EDITION,
///     differees : EFORMA1_1_IMP lettre d'envoi, KBISXML_2_PDF et KBISXML_1_PDF (4) Kbis, FACT_3_IMP facture, CDAS_1_IMP certificat de depot)
///     -- LignesEditionV2 ; l'annonce BODACC de creation (BodaccV2.EcrireImmatriculationAsync : capital, activite, siege, debut, une phrase
///     par dirigeant, categorie CPMI).
///
/// NON REPRIS (nommes, le message du geste les repete) : la reclamation, le refus et la mise en attente (5RCR_1, GNOVALID, 9RMJ21 : le socle
/// ReclamationRefusV2 du lot 5 n'est pas encore reuni) ; la declaration des beneficiaires effectifs jointe a la formalite (etapes BEEFFECTIF,
/// FORMALBE, deuxieme action BEF, article 26-BEIMM : a deposer par « Dépôts bénéficiaires », PROC_DASBEN) ; le KBIS_XML que le service Kbis lit
/// (le message batch de RIG v2 : lot 18) ; le passage CFE (PASSAGE_CFE, etapes RM0) et la reponse a l'INPI (DEMAT_MAJFO) ; la ligne du rapport
/// general (LIGNE_RAPP_GENE : socle du lot 5) ; les dirigeants personnes morales (RDPM_1C) ; les numeros de piece d'identite ; la reprise des
/// valeurs que le guichet unique pose dans la demande (v2.ULT) : la saisie V3 les attend de l'agent.
/// </summary>
internal sealed class EcrivainImmatriculation : IEcrivainEcran
{
    internal const string NomEcran = "Immatriculation d'une société";
    internal const string CodeProcessus = LecteurImmatriculation.CodeProcessus;

    // Les etapes et champs du descripteur PROC_IMMAT (Pont/EcransGeneres/Formalites.cs), au mot pres.
    internal const string EtapeDemande = "Demande reçue", EtapeDossier = "Dossier RCS", EtapeEntreprise = "Entreprise",
                          EtapeSiege = "Siège et établissement", EtapeActivite = "Activité", EtapeDirigeants = "Dirigeants",
                          EtapeActes = "Actes déposés", EtapeExercice = "Premier exercice", EtapeReclamation = "Réclamation ou refus";

    internal const string ChampDemande = "N° de la demande", ChampArrivee = "Date d'arrivée", ChampSiren = "SIREN", ChampImmat = "Date d'immatriculation",
                          ChampDenomination = "Dénomination", ChampSigle = "Sigle", ChampNomCommercial = "Nom commercial", ChampForme = "Forme juridique",
                          ChampAssocieUnique = "Associé unique", ChampDuree = "Durée en années", ChampCapital = "Capital", ChampMonnaie = "Monnaie",
                          ChampVariable = "Capital variable", ChampNumeroVoie = "N° de voie", ChampTypeVoie = "Type de voie", ChampVoie = "Voie",
                          ChampComplement = "Complément d'adresse", ChampCodePostal = "Code postal", ChampCommune = "Commune",
                          ChampDebut = "Date de début d'activité", ChampEnseigne = "Enseigne", ChampActivite = "Activité déclarée", ChampNaf = "Code NAF",
                          ChampFonction = "Fonction", ChampCivilite = "Civilité", ChampNom = "Nom", ChampPrenoms = "Prénoms", ChampNomUsage = "Nom d'usage",
                          ChampNaissance = "Date de naissance", ChampLieu = "Lieu de naissance", ChampDepartement = "Département de naissance",
                          ChampPays = "Pays de naissance", ChampNationalite = "Nationalité", ChampDomVoie = "Domicile — voie",
                          ChampDomCp = "Domicile — code postal", ChampDomCommune = "Domicile — commune", ChampAutres = "Autres dirigeants",
                          ChampStatuts = "Date des statuts", ChampFonds = "Date de l'attestation de dépôt des fonds",
                          ChampSouscripteurs = "Date de la liste des souscripteurs", ChampCloture = "Date de clôture";

    /// <summary>Les cases de l'etape « Éditions ».</summary>
    internal const string SansLettre = "Sans lettre d'envoi", SansFacture = "Sans facture", SansKbis = "Sans Kbis", SansCertificat = "Sans certificat de dépôt";

    private static readonly string[] Facturation =
        [FacturationV2.ChampClient, FacturationV2.ChampExpedition, FacturationV2.ChampArticles, FacturationV2.ChampMode, FacturationV2.ChampMontant,
         FacturationV2.ChampTitre, FacturationV2.ChampBanque, FacturationV2.ChampPayeur];

    /// <summary>Les seules saisies que « Valider la formalité » lit : toute autre saisie remplie refuse le geste (un champ ignore donnerait un
    /// dossier qui ne dit pas ce que l'agent a saisi, comme EcrivainComptesAnnuels.SaisiesLues).</summary>
    private static readonly HashSet<string> SaisiesLues =
    [
        .. new[] { ChampDemande, ChampArrivee }.Select(c => GesteEcran.Cle(EtapeDemande, c)),
        .. new[] { ChampSiren, ChampImmat }.Select(c => GesteEcran.Cle(EtapeDossier, c)),
        .. new[] { ChampDenomination, ChampSigle, ChampNomCommercial, ChampForme, ChampAssocieUnique, ChampDuree, ChampCapital, ChampMonnaie, ChampVariable }
            .Select(c => GesteEcran.Cle(EtapeEntreprise, c)),
        .. new[] { ChampNumeroVoie, ChampTypeVoie, ChampVoie, ChampComplement, ChampCodePostal, ChampCommune, ChampDebut, ChampEnseigne }
            .Select(c => GesteEcran.Cle(EtapeSiege, c)),
        .. new[] { ChampActivite, ChampNaf }.Select(c => GesteEcran.Cle(EtapeActivite, c)),
        .. new[] { ChampFonction, ChampCivilite, ChampNom, ChampPrenoms, ChampNomUsage, ChampNaissance, ChampLieu, ChampDepartement, ChampPays,
                   ChampNationalite, ChampDomVoie, ChampDomCp, ChampDomCommune, ChampAutres }.Select(c => GesteEcran.Cle(EtapeDirigeants, c)),
        .. new[] { ChampStatuts, ChampFonds, ChampSouscripteurs }.Select(c => GesteEcran.Cle(EtapeActes, c)),
        GesteEcran.Cle(EtapeExercice, ChampCloture),
        .. Facturation.Select(c => GesteEcran.Cle(FacturationV2.Etape, c)),
        .. EditionsRcsV2.Saisies([SansLettre, SansFacture, SansKbis, SansCertificat]),
    ];

    /// <summary>Le refus de l'etape « Réclamation ou refus » remplie (voir NON REPRIS).</summary>
    internal const string ReclamationNonReprise = "« Réclamation ou refus » est rempli : la réclamation, le refus et la mise en attente d'une immatriculation " +
                                                  "ne sont pas encore repris par la V3, à faire dans RIG v2 ; « Valider la formalité » n'enregistre qu'une immatriculation acceptée.";

    /// <summary>Ce que le message du geste rappelle de ce que la V3 ne fait pas encore (voir NON REPRIS).</summary>
    internal const string NonRepris = "Non repris par la V3 : la déclaration des bénéficiaires effectifs jointe (à déposer par « Dépôts bénéficiaires »), " +
                                      "le Kbis XML du service Kbis, le passage CFE et la réponse à l'INPI.";

    public string Procedure => "PROC_IMMAT";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private static bool Coche(string valeur) => valeur is "true" or "1" or "oui" or "Oui";

    /// <summary>Un dirigeant personne physique saisi (RDIR_1S, RDPP_1C, RCJU_1C).</summary>
    private sealed record Dirigeant(string Fonction, string Civilite, string Nom, string Prenoms, string? NomUsage, DateTime Naissance, string Lieu,
                                    string? Departement, string Pays, string Nationalite, string Voie, string CodePostal, string Commune);

    /// <summary>La demande recue : son id, son numero, son nom, son affaire, sa date de creation, le guichet unique.</summary>
    private sealed record DemandeRecue(int Id, string Numero, string Nom, int? IdAffaire, DateTime? Creation, bool Inpi);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        // 0. Une etape que la V3 ne reprend pas, une saisie non lue.
        if (geste.Demande.Valeurs.Any(v => v.Key.StartsWith(GesteEcran.Cle(EtapeReclamation, ""), StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(v.Value)))
            return IssueGeste.Refuser(ReclamationNonReprise);
        if (geste.Demande.Valeurs.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Value) && !SaisiesLues.Contains(v.Key)) is { Key: { } nonLue })
            return IssueGeste.Refuser($"« {nonLue} » n'est pas lu par « Valider la formalité » de la V3 : l'immatriculation l'ignorerait, rien n'est enregistré.");

        // 1. La demande recue ; sans numero, une formalite neuve du guichet (B1_C est au menu de RIG v2 : PROCF_VISIBLE_DANS_MENU = 1),
        //    dont la demande est creee a la validation.
        var numeroDemande = S(EtapeDemande, ChampDemande);
        DemandeRecue? demande = null;
        if (numeroDemande.Length > 0)
        {
            var (lue, refusDemande) = await DemandeAsync(geste, numeroDemande, ct);
            if (lue is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeDemande, ChampDemande, refusDemande!));
            demande = lue;
        }

        var erreurs = new List<ChampEnErreur>();
        void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        var jour = geste.Maintenant.Date;
        DateTime? LireDate(string etape, string champ, bool obligatoire, string? vide = null)
        {
            var texte = S(etape, champ);
            if (texte.Length == 0) { if (obligatoire) Rouge(etape, champ, vide ?? Obligatoire($"{etape} › {champ}")); return null; }
            if (Date(texte) is { } d) return d.Date;
            Rouge(etape, champ, $"« {etape} › {champ} » : date illisible ({texte}).");
            return null;
        }
        string Requis(string etape, string champ)
        {
            var v = S(etape, champ);
            if (v.Length == 0) Rouge(etape, champ, Obligatoire($"{etape} › {champ}"));
            return v;
        }

        // La date d'arrivee : saisie, sinon la creation de la demande (proposee par « Vérifier »).
        var arrivee = S(EtapeDemande, ChampArrivee).Length > 0 ? LireDate(EtapeDemande, ChampArrivee, true) : demande?.Creation?.Date;
        if (arrivee is null && S(EtapeDemande, ChampArrivee).Length == 0) Rouge(EtapeDemande, ChampArrivee, Obligatoire($"{EtapeDemande} › {ChampArrivee}"));
        if (arrivee > jour) Rouge(EtapeDemande, ChampArrivee, "La date d'arrivée doit être antérieure ou égale à la date du jour.");

        // 2. Le dossier : SIREN (G1SIR02) et disponibilite, date d'immatriculation.
        var siren = S(EtapeDossier, ChampSiren).Replace(" ", "", StringComparison.Ordinal);
        if (siren.Length == 0) Rouge(EtapeDossier, ChampSiren, Obligatoire($"{EtapeDossier} › {ChampSiren}"));
        else if (ControleSiren(siren) is { } refusSiren) Rouge(EtapeDossier, ChampSiren, refusSiren);
        else if (await DossierDuSirenAsync(geste, siren, ct) is { } existant)
            Rouge(EtapeDossier, ChampSiren, $"Le SIREN {FormeLigne.Siren(siren)} est déjà porté par le dossier {FormeLigne.NumeroGestion(existant)} du greffe : une immatriculation principale crée un dossier neuf.");
        var immat = S(EtapeDossier, ChampImmat).Length > 0 ? LireDate(EtapeDossier, ChampImmat, false) : jour;
        if (immat > jour) Rouge(EtapeDossier, ChampImmat, "La date d'immatriculation doit être antérieure ou égale à la date du jour.");

        // 3. L'entreprise et son capital (VERIFCAPS).
        var denomination = Requis(EtapeEntreprise, ChampDenomination);
        var forme = S(EtapeEntreprise, ChampForme).ToUpperInvariant();
        bool? verifCapital = null;
        if (forme.Length == 0) Rouge(EtapeEntreprise, ChampForme, Obligatoire($"{EtapeEntreprise} › {ChampForme}"));
        else if (await FormeAsync(geste, forme, ct) is not { } exige)
            Rouge(EtapeEntreprise, ChampForme, $"La forme juridique « {forme} » n'existe pas dans RIG v2 (FORME_JURIDIQUE_UTI) : saisissez son code (SAS, SARL, SA…).");
        else verifCapital = exige;
        var variable = Coche(S(EtapeEntreprise, ChampVariable));
        decimal? capital = null;
        if (S(EtapeEntreprise, ChampCapital) is { Length: > 0 } texteCapital)
        {
            if (!decimal.TryParse(texteCapital.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var c))
                Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social n'est pas numérique.");
            else if (c < 0) Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social est négatif.");
            else capital = c;
        }
        if (verifCapital == true && !variable && (capital ?? 0) <= 0 && !erreurs.Any(e => e.Champ == GesteEcran.Cle(EtapeEntreprise, ChampCapital)))
            Rouge(EtapeEntreprise, ChampCapital, "Le montant du capital social n'est pas renseigné.");
        var monnaie = S(EtapeEntreprise, ChampMonnaie) is { Length: > 0 } m ? m.ToUpperInvariant() : "EUR";
        var duree = 99;
        if (S(EtapeEntreprise, ChampDuree) is { Length: > 0 } texteDuree
            && (!int.TryParse(texteDuree, NumberStyles.Integer, CultureInfo.InvariantCulture, out duree) || duree is < 1 or > 99))
            Rouge(EtapeEntreprise, ChampDuree, $"La durée de la société se compte en années, de 1 à 99 : « {texteDuree} ».");

        // 4. Le siege, l'activite.
        var voie = Requis(EtapeSiege, ChampVoie);
        var codePostal = Requis(EtapeSiege, ChampCodePostal);
        if (codePostal.Length > 0 && !CodePostalFrancais(codePostal)) Rouge(EtapeSiege, ChampCodePostal, $"Le code postal « {codePostal} » doit compter cinq chiffres.");
        var commune = Requis(EtapeSiege, ChampCommune);
        var debut = LireDate(EtapeSiege, ChampDebut, true);
        var activite = Requis(EtapeActivite, ChampActivite);

        // 5. Les dirigeants.
        var avertissements = new List<string>();
        var dirigeants = new List<Dirigeant>();
        var fonction = S(EtapeDirigeants, ChampFonction).ToUpperInvariant();
        if (fonction.Length == 0) Rouge(EtapeDirigeants, ChampFonction, Obligatoire($"{EtapeDirigeants} › {ChampFonction}"));
        else if (await FonctionAsync(geste, fonction, ct) is null)
            Rouge(EtapeDirigeants, ChampFonction, $"La fonction « {fonction} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT) : saisissez son code (PRPM, DG, GER…).");
        var civilite = Requis(EtapeDirigeants, ChampCivilite).ToUpperInvariant();
        var nom = Requis(EtapeDirigeants, ChampNom);
        var prenoms = Requis(EtapeDirigeants, ChampPrenoms);
        var naissance = LireDate(EtapeDirigeants, ChampNaissance, true);
        if (naissance >= jour) Rouge(EtapeDirigeants, ChampNaissance, "La date de naissance doit être inférieure à la date du jour.");
        var lieu = Requis(EtapeDirigeants, ChampLieu);
        var domVoie = Requis(EtapeDirigeants, ChampDomVoie);
        var domCp = Requis(EtapeDirigeants, ChampDomCp);
        var domCommune = Requis(EtapeDirigeants, ChampDomCommune);
        if (naissance is { } n0 && n0 < jour && fonction.Length > 0 && civilite.Length > 0 && nom.Length > 0 && prenoms.Length > 0 && lieu.Length > 0
            && domVoie.Length > 0 && domCp.Length > 0 && domCommune.Length > 0)
            dirigeants.Add(new Dirigeant(fonction, civilite, nom.ToUpperInvariant(), prenoms, NulSiVide(S(EtapeDirigeants, ChampNomUsage)), n0, lieu,
                NulSiVide(S(EtapeDirigeants, ChampDepartement)), S(EtapeDirigeants, ChampPays) is { Length: > 0 } p ? p.ToUpperInvariant() : "FRA",
                S(EtapeDirigeants, ChampNationalite) is { Length: > 0 } nat ? nat.ToUpperInvariant() : "FRA", domVoie, domCp, domCommune));
        var ligneAutre = 0;
        foreach (var ligne in S(EtapeDirigeants, ChampAutres).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            ligneAutre++;
            var x = ligne.Split(';').Select(t => t.Trim()).ToArray();
            DateTime? ne = x.Length > 4 ? Date(x[4]) : null;
            if (x.Length != 11 || x[0].Length == 0 || x[1].Length == 0 || x[2].Length == 0 || x[3].Length == 0 || ne is null || x[5].Length == 0
                || x[8].Length == 0 || x[9].Length == 0 || x[10].Length == 0)
            {
                Rouge(EtapeDirigeants, ChampAutres, $"Ligne {ligneAutre} illisible : « fonction ; civilité ; nom ; prénoms ; date de naissance (aaaa-mm-jj) ; lieu ; département ; nationalité ; voie ; code postal ; commune », onze parties, toutes sauf le département obligatoires.");
                continue;
            }
            if (await FonctionAsync(geste, x[0].ToUpperInvariant(), ct) is null)
            {
                Rouge(EtapeDirigeants, ChampAutres, $"Ligne {ligneAutre} : la fonction « {x[0]} » n'existe pas dans RIG v2 (FONCTION_DIRIGEANT).");
                continue;
            }
            if (ne >= jour) { Rouge(EtapeDirigeants, ChampAutres, $"Ligne {ligneAutre} : la date de naissance doit être inférieure à la date du jour."); continue; }
            dirigeants.Add(new Dirigeant(x[0].ToUpperInvariant(), x[1].ToUpperInvariant(), x[2].ToUpperInvariant(), x[3], null, ne!.Value, x[5],
                NulSiVide(x[6]), "FRA", x[7].Length > 0 ? x[7].ToUpperInvariant() : "FRA", x[8], x[9], x[10]));
        }
        foreach (var d in dirigeants)
            if (Age(d.Naissance, jour) is var age && (age >= 90 || age < 18))
                avertissements.Add($"{d.Nom} {d.Prenoms} : " + (age >= 90 ? "Ce dirigeant a plus de 90 ans." : "Ce dirigeant a moins de 18 ans."));

        // 6. Les actes et le premier exercice.
        var statuts = LireDate(EtapeActes, ChampStatuts, true);
        var fonds = LireDate(EtapeActes, ChampFonds, false);
        var souscripteurs = LireDate(EtapeActes, ChampSouscripteurs, false);
        var cloture = LireDate(EtapeExercice, ChampCloture, true);
        if (cloture is { } cl && debut is { } db && cl <= db)
            Rouge(EtapeExercice, ChampCloture, "La clôture du premier exercice doit suivre la date de début d'activité.");

        // 7. Le client a facturer (etape « Sélection du client » de RIG v2, obligatoire pour une immatriculation).
        if (Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient).Length == 0)
            erreurs.Add(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampClient,
                "Le client à facturer est obligatoire : une immatriculation se facture au client choisi à l'étape « Sélection du client » de RIG v2 (son abrégé)."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (S(EtapeDemande, ChampArrivee).Length == 0)
            geste.Proposer(EtapeDemande, ChampArrivee, arrivee!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        // La facture, tarifee a la date d'arrivee (RCSIMPMC1), avant toute ecriture.
        var entite = new DepotsRcsV2.EntiteRcs(true, 0, "", "B1", false, false, denomination, null);
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, entite, CodeProcessus,
        [
            new FacturationV2.ArticleDemande("21-RCIPM", 1, $"PM {denomination}"), new FacturationV2.ArticleDemande("21-42", 1),
            new FacturationV2.ArticleDemande("21-52", 1),
        ], arrivee!.Value, demande?.Inpi ?? false, ct);
        if (facturation is null) return refusFacturation!;
        // 8. L'annonce BODACC de la creation (CCREB) : son type, avant toute ecriture.
        var (annonce, refusBodacc) = await BodaccV2.EvenementAsync(geste, "CCREB", ct);
        if (annonce is null) return IssueGeste.Refuser(refusBodacc!);

        // ------------------------------------------------ LES ECRITURES (9RMJ01, R9VSQ)
        // La demande d'une formalite neuve du guichet : numerotee DMD avec son affaire (CreationV2.CreerDemandeAsync, Demande.cs:493).
        if (demande is null)
        {
            var (creee, refusCreation) = await CreerDemandeAsync(geste, CodeProcessus, "A", ct);
            if (creee is null) return IssueGeste.Refuser(refusCreation!);
            demande = new DemandeRecue(creee.Id, creee.Numero, "", creee.IdAffaire, geste.Maintenant, false);
        }
        var (numArrivee, r1) = await NumeroAsync(geste, "RA1", arrivee.Value.Year, ct);
        if (numArrivee is null) return IssueGeste.Refuser(r1!);
        var (gestion, r2) = await NumeroAsync(geste, "RGB", immat!.Value.Year, ct);
        if (gestion is null) return IssueGeste.Refuser(r2!);
        var (chrono, r3) = await NumeroAsync(geste, "RC1", jour.Year, ct);
        if (chrono is null) return IssueGeste.Refuser(r3!);
        var (numDepot, r4) = await NumeroAsync(geste, "RD1", jour.Year, ct);
        if (numDepot is null) return IssueGeste.Refuser(r4!);

        var siege = await AdresseAsync(geste, S(EtapeSiege, ChampNumeroVoie), S(EtapeSiege, ChampTypeVoie), voie, S(EtapeSiege, ChampComplement), codePostal, commune, ct);
        var naf = NulSiVide(S(EtapeActivite, ChampNaf).ToUpperInvariant());
        var idEntreprise = await geste.InsererAsync("rec.Entreprise", "Id", new Dictionary<string, object?>
        {
            ["IdAdresse"] = siege, ["Siren"] = siren, ["Civilite"] = "PM", ["Denomination"] = denomination, ["FormeJuridique"] = forme,
            ["Sigle"] = NulSiVide(S(EtapeEntreprise, ChampSigle)), ["CodeNaf"] = naf, ["EtatInfo"] = "3", ["FicheSommaire"] = false,
        }, ct);
        var idDossier = await geste.InsererAsync("rec.DossierRcs", "Id", new Dictionary<string, object?>
        {
            ["IdEntreprise"] = idEntreprise, ["TypeRcs"] = "B1", ["NumeroGestion"] = gestion, ["Siren"] = siren, ["DateImmatriculation"] = immat,
            ["MotifImmatriculation"] = "C", ["ProvisoirementSans"] = false, ["CompteurMaj"] = (short)0, ["DateMaj"] = jour, ["EtatDossier"] = "1",
            ["EtatInfo"] = "1", ["EtatVax"] = "0101", ["DateMajInfogreffe"] = jour, ["DateMajIntergreffe"] = jour, ["InscritRegistreMetiers"] = false,
            ["EtatInfogreffeAnterieur"] = (byte)0, ["ModificationInterne"] = false, ["SirenProvisoire"] = false, ["Accre"] = false,
            ["AutoEntrepreneur"] = false, ["Eirl"] = false, ["DatePremiereImmatriculation"] = immat, ["AutoEntrepreneurRegularise"] = false,
        }, ct);

        // L'inscrit PM et son capital (RIPM_RL, RCAP_1C).
        var idInscrit = await geste.InsererAsync("v2.INSCRIT_PM", "INSPM_ID_INSPM", Present(await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PM", ct),
            new Dictionary<string, object?>
            {
                ["INSPM_ID_DSRCS"] = idDossier, ["INSPM_DENOMINATION_USAGE"] = denomination, ["INSPM_SIGLE"] = NulSiVide(S(EtapeEntreprise, ChampSigle)),
                ["INSPM_NOM_COMMERCIAL"] = NulSiVide(S(EtapeEntreprise, ChampNomCommercial)), ["INSPM_FORME_JURIDIQUE_UTI"] = forme,
                ["INSPM_ASSOCIE_UNIQUE"] = Coche(S(EtapeEntreprise, ChampAssocieUnique)), ["INSPM_ABSENCE_DUREE"] = false, ["INSPM_DUREE"] = (short)duree,
                ["INSPM_EXPIRATION_PM"] = immat.Value.AddYears(duree), ["INSPM_CLOTURE_STATUTAIRE"] = cloture!.Value.ToString("ddMM", CultureInfo.InvariantCulture),
                ["INSPM_DISSOLUTION"] = false, ["INSPM_ETAT_INFO"] = "1", ["INSPM_BODACC_PUBLIER"] = "1", ["INSPM_AMBULANT_CESSATION"] = false,
                ["INSPM_FUSION_AUGM_CAP"] = false, ["INSPM_PRESENCE_SALARIE_RAD_NON"] = false, ["INSPM_PRESENCE_SALARIE_RAD_OUI"] = false,
                ["INSPM_CARENCE_DIRI"] = false, ["INSPM_ECO_SOCI_SOLI"] = false, ["INSPM_SOCI_COTEE"] = false, ["INSPM_SOCI_A_MISSION"] = false,
            }), ct);
        if (capital is not null || variable)
            await geste.InsererAsync("v2.CAPITAL", "CPTL_ID_CPTL", Present(await EditionsV2.ColonnesAsync(geste, "v2.CAPITAL", ct), new Dictionary<string, object?>
            {
                ["CPTL_ID_INSPM"] = idInscrit, ["CPTL_MONNAIE"] = monnaie, ["CPTL_MONTANT"] = capital, ["CPTL_VARIABLE"] = variable,
                ["CPTL_PARTIEL_LIBERE"] = false, ["CPTL_APPORTS_NATURE"] = false, ["CPTL_APPORT_INDUSTRIE"] = false, ["CPTL_ETAT_INFO"] = "1",
            }), ct);

        // Les activites : celle du dossier (RPAC_1C) et celle de l'etablissement principal (RAEE_1C).
        var colActivite = await EditionsV2.ColonnesAsync(geste, "v2.ACTIVITE", ct);
        Dictionary<string, object?> Activite(int? dossier) => new()
        {
            ["ACTVT_ID_DSRCS"] = dossier, ["ACTVT_ACTIVITE_DECLAREE"] = activite, ["ACTVT_CODE_NAF"] = naf, ["ACTVT_ACTIVITE_AMBULANTE"] = false,
            ["ACTVT_ACTIVITE_FORAINE"] = false, ["ACTVT_ACTIVITE_REGLEMENTEE"] = false, ["ACTVT_ETAT_INFO"] = "1", ["ACTVT_PERMANENTE"] = dossier is null,
            ["ACTVT_SAISONNIERE"] = false,
        };
        await geste.InsererAsync("v2.ACTIVITE", "ACTVT_ID_ACTVT", Present(colActivite, Activite(idDossier)), ct);
        var idActiviteEtab = await geste.InsererAsync("v2.ACTIVITE", "ACTVT_ID_ACTVT", Present(colActivite, Activite(null)), ct);

        // L'action du registre, son inscription, son evenement, son depot et ses actes.
        var idInscription = await geste.InsererAsync("v2.INSCRIPTION_RCS", "INSRC_ID_INSRC", Present(await EditionsV2.ColonnesAsync(geste, "v2.INSCRIPTION_RCS", ct),
            new Dictionary<string, object?>
            {
                ["INSRC_NUM_CHRONO"] = chrono, ["INSRC_TYPE_INS_RCS"] = "I", ["INSRC_DATE_FORMALITE"] = geste.Maintenant, ["INSRC_ENVOI_INPI"] = true,
                ["INSRC_ETAT_INFO"] = "1", ["INSRC_INPI_ETAT"] = "0",
            }), ct);
        var idDepot = await InsererAsync(geste, "v2.DEPOT_RCS", "DPTRC_ID_DPTRC", new Dictionary<string, object?>
        {
            ["DPTRC_NUM_DEPOT"] = numDepot, ["DPTRC_DATE"] = jour, ["DPTRC_CATEGORIE_DEPOT"] = "A", ["DPTRC_NUMERISE"] = false,
            ["DPTRC_SAISIE_SIMPLIFIEE"] = true, ["DPTRC_ENVOI_INPI"] = demande.Inpi, ["DPTRC_GRATUIT"] = demande.Inpi, ["DPTRC_ETAT_INFO"] = "1",
            ["DPTRC_ETAT_VAX"] = "0101", ["DPTRC_DATE_MAJ_INTERG"] = jour, ["DPTRC_DATE_MAJ_INFOG"] = jour, ["DPTRC_DATE_MODIF_FLAG_TRANS"] = geste.Maintenant,
        }, ct);
        var idAction = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
        {
            ["IdDossier"] = idDossier, ["IdDepot"] = idDepot, ["IdInscriptionRegistre"] = idInscription, ["NumeroArrivee"] = numArrivee,
            ["DateArrivee"] = arrivee.Value, ["CodeProcessus"] = CodeProcessus, ["EtatInfo"] = "1", ["EtatAction"] = "1", ["SurNotification"] = false,
        }, ct);
        await InsererAsync(geste, "v2.EVENEMENT_RCS", "EVNRC_ID_EVNRC", new Dictionary<string, object?>
        {
            ["EVNRC_ID_ACTRC"] = idAction, ["EVNRC_NUM_ORDRE"] = (short)1, ["EVNRC_CODE_EVENEMENT_RCS"] = "CCREB", ["EVNRC_DATE_EFFET"] = debut,
            ["EVNRC_OBJET_DEPOT"] = true, ["EVNRC_TEXTE_EVENEMENT"] = $"Constitution d'une société commerciale par création du {debut:dd/MM/yyyy}",
        }, ct);
        var ordre = 0;
        foreach (var (piece, libelle, date) in new[] { ("STC", "Statuts constitutifs", statuts), ("BANQ", "Attestation de dépôt des fonds", fonds),
                                                     ("LSOU", "Liste des souscripteurs", souscripteurs) })
            if (date is { } dt)
                await InsererAsync(geste, "v2.ACTE_DEPOSE", "ACTDP_ID_ACDPS", new Dictionary<string, object?>
                {
                    ["ACTDP_ID_DPTRC"] = idDepot, ["ACTDP_NUM_ORDRE"] = ++ordre, ["ACTDP_ABREGE_PIECE"] = piece, ["ACTDP_NOMBRE"] = "1", ["ACTDP_DATE"] = dt,
                    ["ACTDP_DESCRIPTION"] = $"{libelle} du {dt:dd/MM/yyyy}", ["ACTDP_COMMANDABLE"] = true,
                }, ct);
        if (await DemandeClotureeV2.TableAsync(geste, "v2.MENTION_OBSERVATION", ct))
            await geste.InsererAsync("v2.MENTION_OBSERVATION", "MNTOB_ID_MNOBS", Present(await EditionsV2.ColonnesAsync(geste, "v2.MENTION_OBSERVATION", ct),
                new Dictionary<string, object?>
                {
                    ["MNTOB_ID_DSRCS"] = idDossier, ["MNTOB_ID_ACTRC"] = idAction, ["MNTOB_DIFFUSABLE"] = false, ["MNTOB_NUM_ORDRE"] = (short)1,
                    ["MNTOB_DATE_MENTION"] = jour, ["MNTOB_CODE_MENTION"] = "CCREB", ["MNTOB_NUM_MENTION"] = chrono, ["MNTOB_ETAT_INFO"] = "1",
                    ["MNTOB_DIFFUSABLE_HISTO"] = true, ["MNTOB_ARTICLE60_A_ENVOYER"] = true,
                }), ct);

        // Le siege et l'etablissement principal (ETB_SIEGE, ETB_PCPEC), a l'adresse du siege.
        var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
        var colEtab = await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT", ct);
        foreach (var principal in new[] { false, true })
            await InsererAsync(geste, "v2.ETABLISSEMENT", "ETBLS_ID_ETBLS", Present(colEtab, new Dictionary<string, object?>
            {
                ["ETBLS_ID_DSRCS"] = idDossier, ["ETBLS_ID_ADRBS"] = siege, ["ETBLS_ID_ACTRC"] = idAction, ["ETBLS_NUM_ORDRE"] = 1,
                ["ETBLS_TYPE_ADRESSE"] = principal ? "EPM" : "SPM", ["ETBLS_ACTIVITE_IDEM"] = principal, ["ETBLS_NIC"] = "00011", ["ETBLS_ETAT_INFO"] = "1",
                ["ETBLS_ADRESSE_IDEM"] = false, ["ETBLS_COMMERCIAL"] = true, ["ETBLS_SUPPRIME"] = false, ["ETBLS_CODE_GREFFE"] = greffe,
                ["ETBLS_ETAT_ETBLS_CFE"] = "O", ["ETBLS_CATEGORIE_ETBLS_CFE"] = "SEP", ["ETBLS_PERMANENT"] = true, ["ETBLS_NUM_INFOGREFFE"] = principal ? 2 : 1,
                ["ETBLS_ID_ACTVT"] = principal ? idActiviteEtab : null, ["ETBLS_DATE_DEBUT"] = principal ? debut : null,
                ["ETBLS_ORIGINE_FONDS"] = principal ? "C" : null, ["ETBLS_MODE_EXPLOITATION"] = principal ? "D" : null,
                ["ETBLS_ENSEIGNE"] = principal ? NulSiVide(S(EtapeSiege, ChampEnseigne)) : null,
                ["ETBLS_NOM_COMMERCIAL"] = principal ? NulSiVide(S(EtapeEntreprise, ChampNomCommercial)) : null,
            }), ct);

        // Le premier exercice (REXE_PM) : limites d'AGO et de depot (cloture + 6 et + 8 mois, au dernier jour : 30/09/2027 -> 31/03/2028,
        // 31/05/2028 dans RIG_DEV).
        await geste.InsererAsync("v2.EXERCICE", "EXRCC_ID_EXRCC", Present(await EditionsV2.ColonnesAsync(geste, "v2.EXERCICE", ct), new Dictionary<string, object?>
        {
            ["EXRCC_ID_DSRCS"] = idDossier, ["EXRCC_NUM_ORDRE"] = (short)1, ["EXRCC_TYPE_EXERCICE"] = "1", ["EXRCC_DEROGATION_CLOTURE"] = false,
            ["EXRCC_DATE_CLOTURE"] = cloture.Value, ["EXRCC_PROROGATION_AGO"] = false, ["EXRCC_DATE_LIMITE_AGO"] = DernierJour(cloture.Value.AddMonths(6)),
            ["EXRCC_LIMITE_DEPOT"] = DernierJour(cloture.Value.AddMonths(8)), ["EXRCC_DEPOSE"] = false, ["EXRCC_PRECEDENT_RESSORT"] = true,
            ["EXRCC_ETAT_DCA"] = "00", ["EXRCC_ETAT_INFO"] = "1", ["EXRCC_NON_APPROBATION_COMPTES"] = false,
        }), ct);

        // Les dirigeants, leur identite, leur casier judiciaire ; la phrase BODACC de chacun.
        var colDir = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT", ct);
        var colPp = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PP", ct);
        var colCasier = await EditionsV2.ColonnesAsync(geste, "v2.CASIER_JUDICIAIRE", ct);
        var administration = new List<string>();
        var numerosCasier = new List<string>();
        for (var i = 0; i < dirigeants.Count; i++)
        {
            var d = dirigeants[i];
            var domicile = await AdresseAsync(geste, "", "", d.Voie, "", d.CodePostal, d.Commune, ct);
            var idDirigeant = await InsererAsync(geste, "v2.DIRIGEANT", "DRGNT_ID_DRGNT", Present(colDir, new Dictionary<string, object?>
            {
                ["DRGNT_ID_ADRBS"] = domicile, ["DRGNT_ID_DSRCS"] = idDossier, ["DRGNT_ID_ACTRC"] = idAction, ["DRGNT_NUM_ORDRE"] = i + 1,
                ["DRGNT_ORGANE_COLLEGIAL"] = false, ["DRGNT_FONCTION_DIRIGEANT"] = d.Fonction, ["DRGNT_PERSONNE_PHYSIQUE"] = true,
                ["DRGNT_ASSOCIE_ISR"] = false, ["DRGNT_DIRECTION_ADMINI"] = false, ["DRGNT_SURVEILLANCE"] = false, ["DRGNT_CONTROLE_EXTERNE"] = false,
                ["DRGNT_SUPPRIME"] = false, ["DRGNT_PAS_SUR_MINITEL"] = false, ["DRGNT_ETAT_INFO"] = "1", ["DRGNT_ENG_SEUL_STE_OUI"] = false,
                ["DRGNT_ENG_SEUL_STE_NON"] = false, ["DRGNT_MODIF_DIRIGEANT_CFE"] = "N", ["DRGNT_NUM_INFOGREFFE"] = i + 1, ["DRGNT_ADRESSE_OCCULTEE"] = false,
            }), ct);
            await InsererAsync(geste, "v2.DIRIGEANT_PP", "DRGPP_ID_DRGPP", Present(colPp, new Dictionary<string, object?>
            {
                ["DRGPP_ID_DRGNT"] = idDirigeant, ["DRGPP_CIVILITE"] = d.Civilite, ["DRGPP_PATRONYME"] = d.Nom, ["DRGPP_PRENOMS_ETAT_CIVIL"] = d.Prenoms,
                ["DRGPP_NOM_USAGE"] = d.NomUsage ?? d.Nom, ["DRGPP_PRENOM_USAGE"] = d.Prenoms.Split(' ')[0], ["DRGPP_DATE_NAISSANCE"] = d.Naissance,
                ["DRGPP_LIEU_NAISSANCE"] = d.Lieu, ["DRGPP_DEPARTEMENT_NAISS"] = d.Departement, ["DRGPP_PAYS"] = d.Pays, ["DRGPP_NATIONALITE"] = d.Nationalite,
                ["DRGPP_ETAT_INFO"] = "1", ["DRGPP_TUTELLE"] = false, ["DRGPP_CURATELLE"] = false,
            }), ct);
            if (colCasier.Contains("CSRJD_ID_ACTRC"))
            {
                var (numCasier, r5) = await NumeroAsync(geste, "RCJN", jour.Year, ct);
                if (numCasier is null) return IssueGeste.Refuser(r5!);
                numerosCasier.Add(numCasier);
                await InsererAsync(geste, "v2.CASIER_JUDICIAIRE", "CSRJD_ID_CSRJD", Present(colCasier, new Dictionary<string, object?>
                {
                    ["CSRJD_ID_ACTRC"] = idAction, ["CSRJD_NUM_ORDRE"] = (short)(i + 1), ["CSRJD_SEXE"] = d.Civilite.StartsWith("MR", StringComparison.Ordinal) || d.Civilite == "M." ? "M" : "F",
                    ["CSRJD_PATRONYME"] = d.Nom, ["CSRJD_PRENOMS_ETAT_CIVIL"] = d.Prenoms, ["CSRJD_NOM_USAGE"] = d.NomUsage ?? d.Nom,
                    ["CSRJD_DATE_NAISSANCE"] = d.Naissance, ["CSRJD_DATE_NAISS_FORCEE"] = false, ["CSRJD_LIEU_NAISSANCE"] = d.Lieu,
                    ["CSRJD_DEPARTEMENT_NAISS"] = d.Departement, ["CSRJD_PAYS"] = d.Pays, ["CSRJD_NOM_PERE"] = d.Nom, ["CSRJD_ETAT_CJN"] = "1",
                    ["CSRJD_ETAT_INFO"] = "1", ["CSRJD_NATIONALITE"] = d.Nationalite, ["CSRJD_NUM_CHRONO"] = numCasier,
                    ["CSRJD_DATE_HEURE_CREATION"] = geste.Maintenant, ["CSRJD_CODE_MOTIF"] = "IRC",
                }), ct);
            }
            administration.Add(BodaccV2.PhraseDirigeant(await FonctionAsync(geste, d.Fonction, ct) ?? d.Fonction, d.Nom, d.Prenoms, d.NomUsage ?? d.Nom));
        }

        // La demande validee (ses numeros « chrono-depot », comme RIG_DEV : « F26/009854-A2026/004017 »), avec son affaire.
        int idAffaire;
        if (demande.IdAffaire is { } affaireExistante) idAffaire = affaireExistante;
        else
        {
            idAffaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_AFFRE = @a WHERE DMND_ID_DMND = @id", ct,
                new SqlParameter("@a", idAffaire), new SqlParameter("@id", demande.Id));
        }
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V', DMND_EN_COURS = 0, DMND_ID_DSRCS = @dossier, DMND_ID_ACTRC = @action,
                   DMND_NUM_INDICATIF = @gestion, DMND_LES_NUMEROS = LEFT(@numeros, 128), DMND_DATE_VALIDATION = @maintenant,
                   DMND_NOM = CASE WHEN NULLIF(LTRIM(RTRIM(DMND_NOM)), '') IS NULL THEN LEFT(@nom, 255) ELSE DMND_NOM END
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@dossier", idDossier), new SqlParameter("@action", idAction), new SqlParameter("@gestion", gestion),
            new SqlParameter("@numeros", $"{chrono}-{numDepot}"), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", denomination),
            new SqlParameter("@id", demande.Id));

        // La facture preparee (RCSIMPMC1 puis 9VALCLI), les editions « lot un », l'annonce BODACC.
        var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation,
            new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, idAffaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusFacture!);
        var editions = new List<string>();
        foreach (var (code, ordreEdition, nombre, sceau, bac, sans, libelle) in Editions())
            if (!Coche(Saisi(geste, EditionsRcsV2.Etape, sans)))
            {
                await LignesEditionV2.AjouterAsync(geste, demande.Id, code, ordreEdition, null, sceau, ct, nombre, bac, rectoVerso: true, differe: true);
                if (!editions.Contains(libelle)) editions.Add(libelle);
            }
        var annonceEcrite = annonce with
        {
            Etat = BodaccV2.AEnvoyer, StatutRcs = "B", Denomination = denomination.Length > 200 ? denomination[..200] : denomination, Forme = forme,
            Sigle = NulSiVide(S(EtapeEntreprise, ChampSigle)), AdresseSiege = siege, CodeGreffe = greffe,
        };
        var idAnnonce = await BodaccV2.EcrireImmatriculationAsync(geste, annonceEcrite, idAction,
            new BodaccV2.Immatriculation(capital, monnaie, variable, activite, debut, administration), ct);

        var message = $"Immatriculation enregistrée dans la base du greffe : dossier {FormeLigne.NumeroGestion(gestion)} de {denomination} " +
                      $"(SIREN {FormeLigne.Siren(siren)}), demande {demande.Numero} validée, arrivée {numArrivee}, inscription {chrono}, dépôt {numDepot}, " +
                      $"{dirigeants.Count} dirigeant{(dirigeants.Count > 1 ? "s" : "")}" +
                      (numerosCasier.Count > 0 ? $" (casier judiciaire à interroger : {string.Join(", ", numerosCasier)})" : "") +
                      $" ; {facture.Message()} ; éditions mises dans la file : {(editions.Count == 0 ? "aucune" : string.Join(", ", editions))} ; " +
                      $"{BodaccV2.Message(annonceEcrite)}. {NonRepris}";
        if (avertissements.Count > 0) message += " Attention : " + string.Join(" ", avertissements);
        return IssueGeste.Ecrit(message, [demande.Id.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("dossier", $"le dossier RCS {FormeLigne.NumeroGestion(gestion)}", idDossier.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Gestion = gestion, Siren = siren, Denomination = denomination, Forme = forme, Demande = demande.Numero, Arrivee = numArrivee,
                      Chrono = chrono, Depot = numDepot, Dirigeants = dirigeants.Select(d => $"{d.Fonction} {d.Nom} {d.Prenoms}").ToArray() }),
            .. facture.Traces(idClientCree),
            new TraceGeste("dossier", $"l'annonce BODACC {annonce.Type} du dossier {FormeLigne.NumeroGestion(gestion)}", idAnnonce.ToString(CultureInfo.InvariantCulture),
                "a cree", null, new { annonce.Type, Etat = annonceEcrite.Etat, Action = idAction }),
        ]);
    }

    /// <summary>Les editions « lot un » d'une B1_C validee, dans l'ordre et avec les valeurs de RIG_DEV (300 B1_C validees sur 300, lues le
    /// 03/12/2026) : code du modele, rang, exemplaires, sceau, bac, la case qui la retire, son libelle au message.</summary>
    private static IEnumerable<(string Code, short Ordre, short Nombre, string Sceau, string Bac, string Sans, string Libelle)> Editions() =>
    [
        ("EFORMA1_1_IMP", 1, 1, "signature", "NORMAL", SansLettre, "lettre d'envoi de la formalité"),
        ("KBISXML_2_PDF", 2, 1, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
        ("FACT_3_IMP", 2, 1, "sceau-et-signature", "NORMAL", SansFacture, "facture"),
        ("KBISXML_1_PDF", 4, 4, "sceau-et-signature", "SB", SansKbis, "extrait Kbis"),
        ("CDAS_1_IMP", 6, 1, "sceau-et-signature", "SB", SansCertificat, "certificat de dépôt des actes"),
    ];

    /// <summary>La demande recue de numero <paramref name="numero"/>, verrouillee pour le geste ; null et le refus sinon.</summary>
    private static async Task<(DemandeRecue? Demande, string? Refus)> DemandeAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_ID_AFFRE, d.DMND_DATE_CREATION, d.DMND_ETAT_DEMANDE, d.DMND_CODE_PROSS,
                   d.DMND_NUM_LIAISON
            FROM v2.DEMANDE AS d WITH (UPDLOCK) WHERE d.DMND_NUM_DEMANDE = @n ORDER BY d.DMND_ID_DMND DESC
            """, ct, new SqlParameter("@n", numero));
        if (!await r.ReadAsync(ct)) return (null, $"Aucune demande ne porte le numéro « {numero} » dans la base du greffe.");
        var code = FormeLigne.Texte(r, "DMND_CODE_PROSS");
        if (code != CodeProcessus)
            return (null, $"La demande {numero} est une formalité « {code} », pas une immatriculation principale de société par création (B1_C).");
        var etat = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        if (etat is "V" or "T") return (null, $"La demande {numero} est déjà validée : son dossier est immatriculé.");
        if (etat == "O") return (null, $"La demande {numero} est refusée : elle ne se valide plus.");
        if (etat == "X") return (null, $"La demande {numero} est supprimée.");
        return (new DemandeRecue(r.GetInt32(0), FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), FormeLigne.Texte(r, "DMND_NOM"),
                                 r.IsDBNull(3) ? null : Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture),
                                 FormeLigne.DateDe(r, "DMND_DATE_CREATION"), FormeLigne.Texte(r, "DMND_NUM_LIAISON").StartsWith('J')), null);
    }

    /// <summary>Le controle du SIREN de RIG v2 (ULT_G1SIR02.cls:70-125), au mot pres : null s'il passe.</summary>
    internal static string? ControleSiren(string siren)
    {
        if (siren.Length != 9) return "N° de Siren incorrect : la longueur n'est pas égale à 9.";
        if (!siren.All(char.IsAsciiDigit)) return "N° de Siren incorrect : il ne doit contenir que des caractères numériques";
        var z = 0;
        for (var i = 9; i >= 1; i -= 2) z += siren[i - 1] - '0';
        for (var i = 8; i >= 2; i -= 2)
        {
            var t = (siren[i - 1] - '0') * 2;
            if (t > 9) { z += 1; t -= 10; }
            z += t;
        }
        return z % 10 == 0 ? null : "Le numéro de Siren est non valide";
    }

    private static bool CodePostalFrancais(string cp) => cp.Length == 5 && cp.All(char.IsAsciiDigit);

    private static string? NulSiVide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static DateTime DernierJour(DateTime d) => new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1);

    private static int Age(DateTime naissance, DateTime jour) => jour.Year - naissance.Year - (jour.DayOfYear < naissance.DayOfYear ? 1 : 0);

    /// <summary>Les valeurs dont la table porte la colonne (une base de banc n'en a qu'une partie) : les colonnes essentielles, absentes,
    /// font echouer l'insertion (rien n'est ecrit).</summary>
    private static Dictionary<string, object?> Present(HashSet<string> colonnes, Dictionary<string, object?> valeurs)
        => valeurs.Where(v => colonnes.Contains(v.Key) || v.Key.EndsWith("_ID_DSRCS", StringComparison.Ordinal) || v.Key.EndsWith("_ID_DRGNT", StringComparison.Ordinal)
                              || v.Key.EndsWith("_ID_INSPM", StringComparison.Ordinal) || v.Key.EndsWith("_ID_ACTRC", StringComparison.Ordinal))
                  .ToDictionary(v => v.Key, v => v.Value);

    /// <summary>Le dossier du greffe qui porte deja le SIREN <paramref name="siren"/> : son numero de gestion ; null sinon.</summary>
    private static async Task<string?> DossierDuSirenAsync(GesteEnCours geste, string siren, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) NumeroGestion FROM rec.DossierRcs WHERE Siren = @s ORDER BY Id", ct, new SqlParameter("@s", siren));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "NumeroGestion") : null;
    }

    /// <summary>La forme juridique de RIG v2 : vrai si elle exige un capital (R_FORMEJURID_VERIF_CAPITAL, VERIFCAPS:52-55) ; null si elle n'existe
    /// pas. Une base sans la table (un banc) admet toute forme, sans exiger de capital.</summary>
    private static async Task<bool?> FormeAsync(GesteEnCours geste, string forme, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.FORME_JURIDIQUE_UTI", ct)) return false;
        var verif = await DemandeClotureeV2.ColonneAsync(geste, "v2.FORME_JURIDIQUE_UTI", "R_FORMEJURID_VERIF_CAPITAL", ct);
        await using var r = await geste.LireAsync($"""
            SELECT {(verif ? "CONVERT(bit, ISNULL(R_FORMEJURID_VERIF_CAPITAL, 0))" : "CONVERT(bit, 0)")} FROM v2.FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR = @f
            """, ct, new SqlParameter("@f", forme));
        return await r.ReadAsync(ct) ? r.GetBoolean(0) : null;
    }

    /// <summary>La fonction de dirigeant de RIG v2 : son libelle developpe (R_FONCTIONDI_DEVELOPPE_EDIT, celui de la phrase BODACC), sinon son
    /// libelle d'ecran, sinon son code ; null si elle n'existe pas.</summary>
    private static async Task<string?> FonctionAsync(GesteEnCours geste, string fonction, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.FONCTION_DIRIGEANT", ct)) return fonction;
        var developpe = await DemandeClotureeV2.ColonneAsync(geste, "v2.FONCTION_DIRIGEANT", "R_FONCTIONDI_DEVELOPPE_EDIT", ct);
        var ecran = await DemandeClotureeV2.ColonneAsync(geste, "v2.FONCTION_DIRIGEANT", "R_FONCTIONDI_LIBELLE_ECRAN", ct);
        await using var r = await geste.LireAsync($"""
            SELECT COALESCE({(developpe ? "NULLIF(RTRIM(R_FONCTIONDI_DEVELOPPE_EDIT), ''), " : "")}{(ecran ? "NULLIF(RTRIM(R_FONCTIONDI_LIBELLE_ECRAN), ''), " : "")}R_FONCTIONDI_VALEUR)
            FROM v2.FONCTION_DIRIGEANT WHERE R_FONCTIONDI_VALEUR = @f
            """, ct, new SqlParameter("@f", fonction));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : null;
    }

    /// <summary>Une adresse en France (rec.Adresse = ADRESSE_BASE) : une adresse identique est reprise, sinon creee (comme
    /// GuichetCommandesWeb.AdresseAsync).</summary>
    private static async Task<int> AdresseAsync(GesteEnCours geste, string numero, string typeVoie, string voie, string complement, string codePostal,
                                                string commune, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM rec.Adresse
            WHERE ISNULL(RTRIM(NumeroVoie), '') = @num AND ISNULL(RTRIM(TypeVoie), '') = @type AND RTRIM(NomVoie) = @voie
                  AND ISNULL(RTRIM(SuiteAdresse), '') = @suite AND RTRIM(CodePostal) = @cp AND RTRIM(Localite) = @ville
            ORDER BY Id DESC
            """, ct, new SqlParameter("@num", numero.Trim()), new SqlParameter("@type", typeVoie.Trim()), new SqlParameter("@voie", voie.Trim()),
            new SqlParameter("@suite", complement.Trim()), new SqlParameter("@cp", codePostal.Trim()), new SqlParameter("@ville", commune.Trim().ToUpperInvariant())))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return await geste.InsererAsync("rec.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NumeroVoie"] = NulSiVide(numero), ["TypeVoie"] = NulSiVide(typeVoie), ["NomVoie"] = voie.Trim(), ["SuiteAdresse"] = NulSiVide(complement),
            ["CodePostal"] = codePostal.Trim(), ["Localite"] = commune.Trim().ToUpperInvariant(), ["Pays"] = "FRA", ["EtatInfo"] = "1",
        }, ct);
    }
}
