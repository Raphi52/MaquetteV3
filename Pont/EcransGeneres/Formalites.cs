namespace RigV3Desktop.Pont.EcransGeneres;

// LES FORMALITES RCS (plan-0b5d53ce « RIG V3 : tout ce que les greffes faisaient dans leurs procs », lot 11, 03/12/2026) : les
// formalites que RIG v2 saisit dans son MOTEUR VB6 (PROCESSUS_ET_FONCTIONALITE.PROCF_TYPE = PROCVB6), pas dans un processus .NET.
// Elles n'ont donc ni fiche Documentation\reference\proc ni dossier PROC_* : leur saisie est le MODELE du processus (MODELE_PROCESSUS,
// ses etapes, operations et ULT), instancie pour chaque demande dans rcs.SaisieDemande. Le descripteur reprend ce modele, lu
// dans RIG_DEV le 03/12/2026 sur la demande B1_C 7035482 (ARCH MARKET, 41 etapes, la table et la colonne de chaque champ) et sur la
// demande validee 7029838 (A PLUS DANS LE BUS, dossier 214692) : ce qu'elle a ecrit, table par table, fait foi pour l'ecrivain
// (Serveur/Socle/EcransGeneres/EcrivainImmatriculation.cs, qui cite chaque source).
//
// Les lignes sont une demonstration ANONYME (noms fictifs).
//
// fix-ok: mesure dans RIG_DEV le 03/12/2026 (2e reprise du lot 11) -- l'etape BEEFFECTIF est OBLIGATOIRE dans le modele B1_C (ETAPE de 7035482 :
// ETP_OBLIGATOIRE 1, cardinalite 1 a n ; 3 357 B1_C validees sur 3 361 depuis 2025 ont beneficiaires, deuxieme action et mention BEF) et
// manquait a l'ecran ; la lettre d'un refus est l'une des trois notifications ARECRET22/23/24 (MODELE_LI_EDITION), choisie selon sa raison
// (22 apres reclamation ou non, 23 toujours apres, 24 jamais : 158 refus), pas deduite de la seule reclamation.
// fix-ok: lu le 03/12/2026 (3e reprise du lot 11) -- par lot, une ligne INPI ne partait pas : SaisieParLot.tsx (controlerCommunes,
// controlerRang) exigeait les champs obligatoires communs que le flux INPI a deja poses dans la demande (3 577 des 3 582 B1_C recues
// depuis 2025 dans RIG_DEV) ; RepriseParLigne nomme le champ qui porte la demande, l'ecrivain prend le reste de sa saisie.
//
// NON REPRIS (lot 12 du plan-0b5d53ce, 04/12/2026 ; repartition du chef conv-2314, msg-f64814b3) : les autres formalites RCS du moteur VB6
// de RIG v2 n'ont pas encore d'ecran ; chacune est aussi grosse que l'immatriculation B1_C. Mesure dans RIG_DEV (demandes creees depuis le
// 01/01/2025, validees entre parentheses) :
//   - MB1 « Modification société commerciale principale » : 13 318 (10 873), 12 795 venues du guichet unique ; 44 etapes, une soixantaine
//     de codes d'evenement (DSTE 3 826, MSTA 1 761, DOMID 1 267, CESM 1 261, TSSEP 1 252, DISS 1 251, CAPI 1 040, MBE 856...) -> lot 32 ;
//   - D1 « Immatriculation principale société civile » : 1 625 (1 496) -> ecran PROC_IMMAT, comme D1_T ; A1_T et I1 -> PROC_IMMATPP ; IAC -> PROC_IMMATAC
//     (FormalitesAgent.cs) ; REPRIPP et REPRIPM2 -> PROC_REPRIPM : lot 3 du plan-9ec7f16d, 22/12/2026 ;
//   - REPRIPM « RBE reprise d'historique » (le flux RBE_HISTO et ULT_RBEHISTO.cs ; l'alerte 223 « REPRIPM a valider ») : 3 250 (3 238) ;
//     B2 « Immatriculation secondaire société commerciale » : 427 (371) -> lot 34, ecran PROC_IMMATSEC ; MB2B1 « Transformation d'un B2 en B1 » :
//     45 (35) -> lot 34, variante du transfert de PROC_IMMAT ;
//   - RB1 « Radiation d'un dossier RCS de type B1 » : 1 410 (1 230) et RD1 : 548 (499) -- pas des codes releves au terrain
//     (docs/reconstruction/operations-terrain.md), laisses de cote.
// Un premier jet de RB1, MB1, MB2B1 et REPRIPM (moteur commun FormaliteDossierV2.cs) avait ete pose sur la branche lot12-brouillon-formalites-dossier
// (1ad51a15) : ni la branche ni le commit n'existent plus (git cat-file -e 1ad51a15 echoue, lot 34, 10/12/2026) ; les lots 32, 34 et 35 sont partis
// de RIG v2.
public sealed class DomaineFormalites : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // B1_C « Immatriculation principale société commerciale - Création » (MODELE_PROCESSUS 962, categorie 842, famille B1,
        // CTGR_CREATION_DOSSIER vrai : ULT_E_RCS_INIT.cls:206-213 saute l'etape d'entree, le dossier nait de la formalite).
        new DescripteurEcran
        {
            Code = "PROC_IMMAT", Titre = "Immatriculation d'une société", Sujet = "immatriculations de sociétés",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, une dénomination, un SIREN…",
            Criteres = ["N° de la demande", "Dénomination ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Valider la formalité", // etape 9RMJ01 « MAJ dossier-greffe sur valid » (R9VSQ « enregistrer RCS (validation) »).
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Immatriculée"),
                     new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            // Par lot, les demandes de l'INPI (3 577 des 3 582 B1_C recues depuis 2025) : chaque ligne porte son numero et part sans
            // ressaisie, l'ecrivain prend ce que le flux INPI a pose dans sa saisie (EcrivainImmatriculation.RepriseAsync).
            RepriseParLigne = "Demande reçue › N° de la demande",
            Marches =
            [
                // 1GDMN1 « demande » (G1DM_1) et l'action RCS (RACR_1A « 1DT02 Date Arrivée », obligatoire).
                Marche("Demande reçue", "La formalité part d'une demande reçue : arrivée au guichet, ou venue du guichet unique (INPI) avec son numéro de liaison. Saisissez son numéro (D…) ; la demande doit être une immatriculation de société (B1_C, B1_A ou B1_L si elle reprend un fonds, C1 pour un groupement, D1 pour une société civile, B1_T, B1_TA, B1_TL et D1_T pour un transfert, MB2B1 pour la transformation d'une immatriculation secondaire du greffe) qui n'est ni validée, ni refusée, ni supprimée. Ce que l'INPI a envoyé (SIREN, entreprise, siège, activité, dirigeants, actes, exercice, bénéficiaires) remplit les étapes suivantes en quittant celle-ci, modifiable avant « Valider la formalité ». Sans numéro, c'est une formalité neuve du guichet, comme depuis le menu de RIG v2 : sa demande est créée à la validation, et la date d'arrivée est alors obligatoire. Vide pour une demande reçue, la date d'arrivée est celle de la demande. Elle ne peut pas être après le jour.", true,
                    "N° de la demande", Champ.Requis("Date d'arrivée")),
                // RDOS_1C « créer le dossier RCS » : SIREN (G1SIR02), date d'immatriculation (5DTW, le jour), motif C, type B1.
                Marche("Dossier RCS", "Le dossier naît de la formalité : type B1 pour une société commerciale, D1 pour une société civile (la forme juridique le dit), motif « création », numéro de gestion attribué à la validation dans sa série. Le SIREN compte neuf chiffres et sa clé est contrôlée ; un SIREN déjà porté par un dossier en cours du même registre est refusé. Vide, la date d'immatriculation est celle du jour.", true,
                    Champ.Requis("SIREN"), Champ.Date("Date d'immatriculation")),
                // 2RIPM_1 « saisir identité PM » (RIPM_RL) et RCAP_1C « saisir le capital inscrit PM » (ULT VERIFCAPS).
                Marche("Entreprise", "La dénomination et la forme juridique (code de RIG v2 : SAS, SARL, SA… ; SCI, GAEC, SELARL… pour une société civile) sont obligatoires. La forme choisit le registre : une société civile s'immatricule ici aussi, sous son propre numéro. Le capital est contrôlé comme RIG v2 : numérique, positif, et renseigné quand la forme l'exige, sauf capital variable. Sans durée, 99 ans ; la date d'expiration en découle. L'annonce BODACC est publiée, sauf si l'associé unique est aussi le dirigeant : la société en est dispensée, choisissez-le.", true,
                    Champ.Requis("Dénomination"), "Sigle", "Nom commercial", Champ.Requis("Forme juridique"), Champ.Case("Associé unique"), Champ.Nombre("Durée en années"),
                    Champ.Montant("Capital"), "Monnaie", Champ.Case("Capital variable"), Champ.Montant("Capital minimum statutaire") with { VisibleSi = "Capital variable" },
                    // INSPM_BODACC_PUBLIER (2RIPM_1, « Doit publier au Bodacc ? ») : 1, 6 ou 0 ; les options, au mot près d'EcrivainImmatriculation.CodePublication.
                    Champ.Liste("Annonce BODACC", "Publiée", "Dispensée — associé unique dirigeant", "Jamais — forme juridique non publiée"),
                    Champ.Case("Économie sociale et solidaire")),
                // ETB_SIEGE et ETB_PCPEC : le siège (SPM) et l'établissement principal (EPM), a la meme adresse (ADRESSE_BASE).
                Marche("Siège et établissement", "L'adresse du siège, où s'exploite aussi l'établissement principal (création, exploitation directe), sauf si vous cochez « à une autre adresse ». Un contrat de domiciliation nomme son domiciliataire et son SIREN. La voie, le code postal (cinq chiffres en France) et la commune sont obligatoires, comme la date de début d'activité. Le NIC est celui que l'INSEE a donné à l'établissement ; vide pour une création, c'est celui du premier établissement, calculé du SIREN. « Société sans activité » : le siège seul est inscrit, sans établissement principal, et la date de début est celle de la constitution.", true,
                    "Mention avant la voie", "N° de voie", "Type de voie", Champ.Requis("Voie"), "Complément d'adresse", Champ.Requis("Code postal"), Champ.Requis("Commune"), Champ.Requis("Date de début d'activité"), Champ.Date("Date d'effet, si différente du début d'activité"), Champ.Case("Emploie des salariés"), "Enseigne", "NIC", Champ.Case("Société sans activité"),
                    Champ.Liste("Statut du local", "R — au domicile du représentant", "P — provisoirement au domicile du représentant", "D — contrat de domiciliation",
                        "J — jouissance privative du local", "G — siège d'une société du même groupe", "E — ambulant, ressortissant de l'Union européenne"),
                    "Domiciliataire", "SIREN du domiciliataire", Champ.Date("Date de domiciliation"),
                    Champ.Case("Établissement principal à une autre adresse"),
                    Champ.Texte("Établissement principal — voie").Requis() with { VisibleSi = "Établissement principal à une autre adresse" },
                    Champ.Texte("Établissement principal — code postal").Requis() with { VisibleSi = "Établissement principal à une autre adresse" },
                    Champ.Texte("Établissement principal — commune").Requis() with { VisibleSi = "Établissement principal à une autre adresse" },
                    Champ.Texte("Établissement principal — NIC") with { VisibleSi = "Établissement principal à une autre adresse" }),
                .. FondsRepris("Achat", "Achat d'un fonds artisanal", "Adjudication", "Apport", "Apport d'un fonds artisanal", "Location-gérance"),
                // fix-ok: cause mesurée (lot 29, 05/12/2026) -- le descripteur n'a aucune marche de transfert (0 occurrence de « transfert » ni de
                // HORS_RESSORT / ASM dans la version lot29-immat-pm) : une demande B1_T (banc, Jeux/PROC_IMMAT.sql, demande 1101014) ne pouvait ni
                // être saisie ni voir ses champs d'origine ; sa refus était générique, sans champ rouge.
                // B1_T « Immatriculation principale société commerciale avec transfert » (MODELE_PROCESSUS 964, famille B1) : le siège et
                // l'établissement principal viennent d'un autre ressort. Lu dans l'extrait RIG_DEV du chef (conv-687, 04/12/2026, demande
                // 7035361) : HORS_RESSORT (2RIHR_1), ETABLISSEMENT ASM (ETB_SIEGE occurrence 1) et AEPM (ETB_PCPEC occurrence 1), événements
                // ITRCB, TEPMH et MBE (REVN_1A). Ces champs ne s'affichent que case cochée ; ce qui est obligatoire quand elle l'est est
                // contrôlé par l'écrivain. Les index des marches qui suivent se comptent avec ceux du fonds repris (LecteurImmatriculation.MarcheTransfert = 6).
                Marche("Transfert depuis un autre ressort", "Une société venue d'un autre ressort (B1_T, ou D1_T pour une société civile) : cochez la case, puis saisissez son immatriculation d'origine (greffe, numéro de gestion, date), la date d'effet du transfert et son ancien siège. Son ancien établissement principal est à l'adresse de l'ancien siège, sauf si vous cochez « une autre adresse ». Sans case cochée, ces champs ne sont pas lus. Un transfert se facture comme RIG v2 : l'immatriculation principale par transfert, le dépôt d'actes, la taxe BODACC de son annonce, la notification au greffe d'origine selon son type (rien sans type ; sans la mise à jour des renseignements si le chèque est à l'ordre du greffe extérieur) et, s'il déclare ses bénéficiaires effectifs, leur dépôt modificatif. Sa réclamation, sa mise en attente et son refus se décident à l'étape « Réclamation ou refus », comme ceux d'une création. Une société qui a déjà ici une immatriculation secondaire (B2) et y transfère son siège : cochez aussi « Transformation » (MB2B1) ; son dossier secondaire devient principal, avec son numéro de gestion et sa date d'immatriculation, son ancien siège hors ressort se ferme, et la formalité se facture comme une modification (le titre de la modification d'une personne morale, la taxe BODACC de l'annonce « Nouveau siège. », le dépôt d'actes).", false,
                    Champ.Case("Immatriculation par transfert (B1_T)"),
                    // MB2B1 « Transformation d'un B2 en B1 » (MODELE_PROCESSUS 1189, lot 34) : les étapes du transfert (2RIHR_1, ETB_SIEGE, ETB_PCPEC,
                    // 2RIPM_1, 2RDIR_S1, BEEFFECTIF, 2RDAS, 1REXEPM) sur le dossier secondaire B2 du greffe, qui devient principal.
                    Champ.Case("Transformation d'une immatriculation secondaire du greffe (MB2B1)") with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Texte("Greffe d'origine").Requis() with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Texte("N° de gestion hors ressort").Requis() with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Date("Date d'immatriculation hors ressort").Requis() with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Date("Date d'effet du transfert").Requis() with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Texte("Ancien siège — voie").Requis() with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Texte("Ancien siège — code postal").Requis() with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Texte("Ancien siège — commune").Requis() with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Texte("Ancien siège — NIC") with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Case("Ancien établissement principal à une autre adresse") with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Texte("Ancien établissement principal — voie").Requis() with { VisibleSi = "Ancien établissement principal à une autre adresse" },
                    Champ.Texte("Ancien établissement principal — code postal").Requis() with { VisibleSi = "Ancien établissement principal à une autre adresse" },
                    Champ.Texte("Ancien établissement principal — commune").Requis() with { VisibleSi = "Ancien établissement principal à une autre adresse" },
                    // 4RNOT_XML « Construire les notifications » (NOTXMLGR : #TYPNOTIFPR, TYPE_NOTIFICATION ; NOTXML : #CHEQUE_GREFFE_EXTERIEUR) :
                    // le type de la notification au greffe d'origine fait sa facture (ULT_ADD_NOTIFX.cls, étape « Articles Notification » de
                    // RCSIMPMT1). Les types d'un transfert de personne morale, libellés de TYPE_NOTIFICATION de RIG_DEV.
                    Champ.Liste("Notification au greffe d'origine", "MTS — transfert, ancien principal supprimé", "MTM — transfert, ancien principal maintenu",
                        "MTP — transfert vers un secondaire préexistant", "NGR — notification gratuite") with { VisibleSi = "Immatriculation par transfert (B1_T)" },
                    Champ.Case("Chèque à l'ordre du greffe extérieur") with { VisibleSi = "Immatriculation par transfert (B1_T)" }),
                // 2RPAC_2 « principales activités » (RPAC_1C) et RAEE_1C « activité » de l'établissement.
                Marche("Activité", "L'activité déclarée de la société (son objet), telle qu'elle figurera sur le Kbis, et son code NAF ; celle de l'établissement principal si elle est plus étroite, que publie alors l'annonce BODACC.", true,
                    Champ.Zone("Activité déclarée").Requis(), "Code NAF", Champ.Zone("Activité de l'établissement, si différente"),
                    Champ.Liste("Nature de l'activité", _natures),
                    Champ.Case("Activité ambulante"), Champ.ListeEditable("Observations au registre", "Mention", "Texte", "Diffusée sur l'extrait (oui ou non)")),
                // 2RDIR_S1 : RDIR_1S « typer dirigeant », RDPP_1C « saisir dirigeant PP » (VRFAGEPP), RCJU_1C « casier judiciaire ».
                Marche("Dirigeants", "Le premier dirigeant, personne physique : sa fonction (code de RIG v2 : PRPM président, DG directeur général, GER gérant…), son identité, sa naissance et son domicile. Moins de 18 ans ou plus de 90 ans est signalé. Les autres dirigeants personnes physiques : une ligne chacun dans la grille « Autres dirigeants » (« Ajouter une ligne »), tout obligatoire sauf le département de naissance, la nationalité, le nom d'usage, le pays de naissance et la pièce d'identité (CNI, PSP, TSE, TIE ou ATN). Chaque dirigeant part au casier judiciaire. Une personne morale dirigeante (président, directeur général…) : une ligne de la grille « Dirigeants personnes morales », sa forme juridique en code de RIG v2 (AS pour une SAS, RL pour une SARL…), son SIREN facultatif ; son représentant permanent, s'il en a un, dans la grille « Représentants permanents », au numéro de la ligne de sa personne morale (1 pour la première). Son rang parmi tous les dirigeants, s'il n'est pas à la suite des personnes physiques. Une personne morale peut être seule dirigeante : le premier dirigeant personne physique est alors facultatif. Une date de naissance de grille s'écrit jj/mm/aaaa. Si un dirigeant demande la confidentialité de son domicile et dépose des actes occultés, cochez la case.", true,
                    // Pas « Requis » : l'interface bloquerait l'envoi d'un dirigeant personne morale seul ; l'écrivain met en rouge ce qui manque, sans personne morale.
                    // Les grilles (lot 56, 12/12/2026) : leurs colonnes, au mot près d'EcrivainImmatriculation.Colonnes*.
                    "Fonction", "Civilité", "Nom", "Prénoms", "Nom d'usage", "Date de naissance", "Lieu de naissance", "Département de naissance",
                    "Pays de naissance", "Nationalité", "Domicile — voie", "Domicile — code postal", "Domicile — commune", "Domicile — pays",
                    Champ.Liste("Pièce d'identité", "CNI — carte nationale d'identité", "PSP — passeport", "TSE — titre de séjour", "TIE — titre étranger", "ATN — acte de naissance"),
                    Champ.Date("Date de la pièce"), "N° de la pièce",
                    "Nom du père, s'il diffère", "Prénoms du père", "Nom de la mère", "Prénoms de la mère", "Prénom d'usage",
                    Champ.Liste("Engage la société", "S — seul", "C — conjointement", "N — n'engage pas la société", "X — autre"), Champ.Date("Date d'effet du mandat"),
                    Champ.Case("Domiciles des dirigeants confidentiels"),
                    Champ.ListeEditable("Autres dirigeants", "Fonction", "Civilité", "Nom", "Prénoms", "Date de naissance", "Lieu de naissance",
                        "Département de naissance", "Nationalité", "Domicile — voie", "Domicile — code postal", "Domicile — commune", "Nom d'usage", "Pays de naissance", "Pièce d'identité",
                        "Date de la pièce", "N° de la pièce", "Prénoms du père", "Nom de la mère", "Prénoms de la mère", "Nom du père, s'il diffère", "Prénom d'usage",
                        "Engage la société", "Date d'effet du mandat", "Domicile — pays"),
                    Champ.ListeEditable("Dirigeants personnes morales", "Fonction", "Dénomination", "Forme juridique", "SIREN", "Siège — voie",
                        "Siège — code postal", "Siège — commune", "Rang"),
                    Champ.ListeEditable("Représentants permanents", "Dirigeant personne morale n°", "Civilité", "Nom", "Prénoms", "Date de naissance",
                        "Lieu de naissance", "Nationalité", "Domicile — voie", "Domicile — code postal", "Domicile — commune")),
                // BEEFFECTIF « Bénéficiaire Effectif » (obligatoire, une occurrence au moins par beneficiaire : INFIDBEEFF l'identite et
                // l'adresse, MODCTRLBE les modalites de controle) et FORMALBE « Traitement formalité BE » : la deuxieme action, la mention BEF.
                Marche("Bénéficiaires effectifs", "La déclaration des bénéficiaires effectifs jointe à l'immatriculation, obligatoire comme dans RIG v2 pour une création (facultative pour un transfert) : sa date d'effet, puis une ligne par bénéficiaire dans la grille « Bénéficiaires ». Un dirigeant saisi : son seul numéro dans « Dirigeant n° » (1 : celui des champs de l'étape « Dirigeants », puis les lignes de « Autres dirigeants ») et ses pourcentages, son identité et son domicile sont repris. Une autre personne : son identité, son adresse (voie, code postal, commune obligatoires) et ses pourcentages. Un bénéficiaire effectif est une personne physique ; ce qu'il détient autrement qu'en pleine propriété directe se saisit dans la grille « Modalités de détention », une ligne par part : le numéro de sa ligne de bénéficiaire, le mode « directe », « indivision » ou « personne morale » (détention indirecte, par des sociétés), la nature « pleine propriété » (vide), « nue-propriété » ou « usufruit » (droits de vote seulement), et ses pourcentages, compris dans le total du bénéficiaire. La pleine propriété directe est le reste du total, calculée. « Décide en assemblée » (oui) : il détermine les décisions en assemblée générale sans atteindre les seuils. « Pays de l'adresse » vide : la France. La déclaration est inscrite (mention BEF, MBE pour un transfert) et facturée avec l'immatriculation.", false,
                    Champ.Requis("Date d'effet"),
                    Champ.ListeEditable("Bénéficiaires", "Dirigeant n°", "Civilité", "Nom", "Prénoms", "Date de naissance", "Lieu de naissance",
                        "Département de naissance", "Nationalité", "Voie", "Code postal", "Commune", "% du capital", "% des droits de vote", "Nom d'usage", "Pays de naissance", "Date d'effet", "Pays de l'adresse", "Décide en assemblée"),
                    Champ.ListeEditable("Modalités de détention", "Bénéficiaire n°", "Mode", "Nature", "% du capital", "% des droits de vote")),
                // 2RDAS « dépôt d'actes d'une société » et 2RACT_S : les statuts (STC), l'attestation de depot des fonds (BANQ), la liste des
                // souscripteurs (LSOU), chacun « <piece> du <date> ».
                Marche("Actes déposés", "Les statuts sont obligatoires : constitutifs pour une création, mis à jour pour un transfert, qui dépose aussi la liste de ses sièges antérieurs. L'attestation de dépôt des fonds et la liste des souscripteurs se déposent avec leur date. Toute autre pièce : une ligne de « Autres actes », par son abrégé de RIG v2 (LCSOU, ASCO, RAAP, AGE, DASU, STCCONF…).", true,
                    // Pas « Requis » : les statuts peuvent être une autre pièce de la grille (STCCONF, STC5...) ; l'écrivain les exige autrement, en rouge.
                    Champ.Date("Date des statuts"), "Date de l'attestation de dépôt des fonds", "Date de la liste des souscripteurs",
                    Champ.Date("Date de la liste des sièges antérieurs"), Champ.ListeEditable("Autres actes", "Pièce", "Date de l'acte"),
                    Champ.Liste("Type de statuts", "T — statuts types", "D — statuts différents des statuts types")),
                // 1REXEPM « exercices sociaux » (REXE_PM) : le premier exercice, ses limites d'AGO et de depot.
                // Pas « obligatoire » à l'écran : une société civile qui ne dépose pas ses comptes n'en a pas (1 414 des 1 511 D1 de RIG_DEV depuis 2025) ;
                // l'écrivain l'exige de toutes les autres, son champ en rouge.
                Marche("Premier exercice", "La date de clôture du premier exercice, obligatoire pour une société qui dépose ses comptes : toute société commerciale, et une société d'exercice libéral. Une société civile immobilière peut laisser l'étape vide. La clôture statutaire, la limite d'approbation et la limite de dépôt des comptes en découlent.", false,
                    Champ.Date("Date de clôture")),
                // RCSIMPMC1 « Facturation immat princ PM création » : etape de RIG v2 ecrite par FacturationV2.cs (lot 3).
                Marche("Facturation", "Une immatriculation est toujours facturée. Le client à facturer est obligatoire (l'étape « Sélection du client » de RIG v2) : son abrégé. Articles : « Vérifier » les calcule comme RIG v2 (immatriculation d'une personne morale, création de société, dépôt des actes) et les pose ici, modifiables avant « Créer » (« code » ou « code x quantité », une ligne par article). Encaissement : le mode, le montant (vide : le total), le titre, la banque, le payeur ; sans mode, la facture reste due au compte du client. Une demande venue de l'INPI ne se facture pas à un client en compte.", true,
                    Champ.Requis("Client à facturer"), "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur"),
                // Les editions « lot un » qu'une B1_C validee porte dans RIG_DEV (300 demandes de 2025-2026 sur 300) : lettre d'envoi,
                // facture, Kbis (deux lignes) et certificat de depot d'actes.
                Marche("Éditions", "À la validation, la formalité met dans la file des éditions de RIG v2 : la lettre d'envoi de la formalité, la facture, l'extrait Kbis (un pour le dossier, quatre pour le client) et le certificat de dépôt des actes. Le service d'édition de RIG v2 les produit. Cochez « Sans … » pour en retirer une. L'annonce BODACC de la création est posée pour le flux BODACC de RIG v2.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans Kbis"), Champ.Case("Sans certificat de dépôt")),
                // RM0 « passage CFE » (lot 56, 14/12/2026) : PASSAGE_CFE et INFO_CFE d'une demande du guichet, écrits par PassageCfeV2.cs ; champs au mot près.
                Marche("Passage CFE", "Une demande déposée au guichet du greffe passe au centre de formalités (étape RM0 de RIG v2) ; une demande du guichet unique (INPI) arrive avec son passage : laissez l'étape vide. Centre vide : pas de passage CFE. « Greffe » : le greffe est le centre ; la liasse (M0 pour une création, M2 pour un transfert, d'office) reçoit un numéro de liaison et part en EDI (cochez « Sans transmission EDI » sinon) ; le signataire est le représentant légal (le premier dirigeant), le mandataire (le client facturé) ou une autre personne dont vous saisissez le nom ; avec la transmission EDI, l'adresse de correspondance (le siège, le premier dirigeant ou le mandataire) est obligatoire. « Chambre de commerce » ou « Chambre des métiers » : ce centre transmet lui-même la liasse, sans signataire ni correspondance. La liasse XML est produite par RIG v2.", false,
                    Champ.Liste("Centre de formalités", "Greffe", "Chambre de commerce", "Chambre des métiers"),
                    Champ.Liste("Type de liasse", "M0 — création d'entreprise", "M2 — modification d'entreprise"),
                    Champ.Case("Passage direct (article 3)"), Champ.Case("Sans transmission EDI"),
                    Champ.Liste("Signataire", "Représentant légal", "Le mandataire", "Autre signataire"), "Nom du signataire", "Lieu de signature",
                    Champ.Liste("Correspondance", "Siège", "Premier dirigeant", "Le mandataire")),
                // 5RCR_1 « élément attendu, motif et avis » et GNOVALID « à rejeter, réserver ou attendre » (les boutons Rejeter, Retourner,
                // Attendre de RIG v2 : ULT_1ACTREPR.cls) ; 9RMJ21 « rejet attendre formalité » écrit la décision (ReclamationRefusV2.cs).
                Marche("Réclamation ou refus", "Décision vide : la formalité est validée. « Réclamer », « Mettre en attente » ou « Refuser » : le motif (code des motifs RCS du greffe, son texte d'office, le montant manquant d'un « 9PAY ») est obligatoire, la formalité n'est pas enregistrée ; la demande passe en réclamation, en attente ou refusée avec sa lettre. Un refus est facturé au client (la décision de refus, et les frais de la réclamation qui l'a précédé) et part en recommandé avec accusé de réception ; sa lettre dit pourquoi : « Réclamation non régularisée » après une réclamation, « Non-conformité » pour un refus direct, ou « Demande du client » ; cochez « Copie de la lettre au CFE » pour en poser la copie au centre de formalités. Une demande en réclamation ou en attente se valide, ou se refuse, avec la date de réception de la réponse ; sa validation facture aussi les frais de la réclamation.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), "Date de réception",
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client"),
                    // Lot 56 : la copie de la lettre de refus au CFE (ARECLARET_32/33/34_IMP), au choix de l'agent (EcrivainImmatriculation.ChampCopieCfe).
                    Champ.Case("Copie de la lettre au CFE")),
            ],
            Lignes =
            [
                Ligne("Alpha Conseil SAS", "Demande D2633700001 · arrivée au guichet", "Guichet", "AFaire"),
                Ligne("Bêta Négoce SARL", "Demande D2633700002 · SIREN et forme saisis", "Guichet", "EnCours", 0, 1, 2),
                Ligne("Gamma Bâtiment SAS", "Dossier 2026 B 00101 · immatriculée le 12/03/2026", "Guichet", "Validee", 0, 1, 2, 3, 7, 8, 9, 10, 11, 12),
                Ligne("Delta Voyages SAS J00261778740", "Guichet unique · liasse reçue de l'INPI", "Guichet unique (INPI)", "AFaire"),
                Ligne("Epsilon Café SARL J00261760409", "Guichet unique · en réclamation", "Guichet unique (INPI)", "EnAttente", 0, 15),
                Ligne("Zêta Transport SAS J00261760410", "Dossier 2026 B 00102 · immatriculée le 14/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 3, 7, 8, 9, 10, 11, 12),
                Ligne("Êta Immobilier SCI J00261760411", "Guichet unique · refusée", "Guichet unique (INPI)", "Rejetee", 0, 15),
                Ligne("Iota Patrimoine SCI J00261760413", "Dossier 2026 D 00012 · société civile, immatriculée le 16/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 3, 7, 8, 9, 10, 12),
                Ligne("Thêta Transfert SAS J00261760412", "Guichet unique · transfert, immatriculée le 13/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 3, 6, 7, 8, 9, 10, 11, 12),
            ],
        },
        // A1_C « Immatriculation principale personne physique - création » (MODELE_PROCESSUS 875 de RIG v2, 35 étapes : extrait RIG_DEV du chef
        // conv-687 du 07/12/2026 ; lot 29 du plan-0b5d53ce, 08/12/2026). Les étapes saisies : 1GDMN1 et 1RA1 (la demande, l'arrivée, le SIREN),
        // 2RIPP_S (l'identité du commerçant, obligatoire), ETB_PCPEC (l'établissement principal EPP), 2RPAC_PP (l'activité), 1CLIENTN (le client),
        // 5RCR_1 et GNOVALID (la décision). Ce que la validation écrit, relevé dans RIG_DEV (demandes 7035488 et 7028686) :
        // Serveur/Socle/EcransGeneres/EcrivainImmatriculation.Commercant.cs. Les lignes sont une démonstration ANONYME (noms fictifs).
        new DescripteurEcran
        {
            Code = "PROC_IMMATPP", Titre = "Immatriculation d'un commerçant", Sujet = "immatriculations de commerçants",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, un nom, un SIREN…",
            Criteres = ["N° de la demande", "Nom ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Valider la formalité", // etape 9RMJ01 « mettre à jour le dossier-greffe après validation d'une formalité ».
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Immatriculé"),
                     new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            // Par lot, les demandes de l'INPI (toutes les A1_C validées en 2026 dans RIG_DEV) : chaque ligne porte son numéro, l'écrivain prend ce
            // que le flux INPI a posé dans sa saisie.
            RepriseParLigne = "Demande reçue › N° de la demande",
            Marches =
            [
                // 1GDMN1 « demande » et 1RA1 « configurer une immatriculation commerçant personne physique » (l'action RCS, sa date d'arrivée).
                Marche("Demande reçue", "La formalité part d'une demande reçue : arrivée au guichet, ou venue du guichet unique (INPI) avec son numéro de liaison. Saisissez son numéro (D…) ; la demande doit être une immatriculation de commerçant (A1_C, A1_T pour un transfert, I1 pour l'EIRL d'un non-commerçant) qui n'est ni validée, ni refusée, ni supprimée. Ce que l'INPI a envoyé remplit les étapes suivantes en quittant celle-ci, modifiable avant « Valider la formalité ». Sans numéro, c'est une formalité neuve du guichet : sa demande est créée à la validation, et la date d'arrivée est alors obligatoire. Elle ne peut pas être après le jour.", true,
                    "N° de la demande", Champ.Requis("Date d'arrivée")),
                // Le dossier A1 : SIREN (G1SIR02), date d'immatriculation, motif (MOTIF_IMMAT 1 « nouveau commerçant », 2 « reprise après cessation »),
                // régime micro-social (DOSSIER_RCS.AUTO_ENTREPRENEUR : 867 des 914 A1_C validées en 2026).
                Marche("Dossier RCS", "Le dossier naît de la formalité : type A1, numéro de gestion attribué à la validation. Le SIREN compte neuf chiffres et sa clé est contrôlée ; un SIREN déjà porté par un dossier en cours du même registre est refusé (un dossier radié n'empêche pas une reprise après cessation). Vide, la date d'immatriculation est celle du jour, et le motif « Nouveau commerçant ». Un micro-entrepreneur ne paie pas les émoluments de l'immatriculation : sans réclamation, sa formalité n'est pas facturée. L'EIRL d'une profession libérale ou d'un non-commerçant (I1) : cochez sa case ; elle a son propre registre, sans casier ni annonce.", true,
                    Champ.Requis("SIREN"), Champ.Date("Date d'immatriculation"), Champ.Liste("Motif", "Nouveau commerçant", "Reprise après cessation"),
                    Champ.Case("Micro-entrepreneur"), Champ.Case("EIRL d'un non-commerçant (I1)")),
                // 2RIPP_S « saisir identité d'une personne physique (informations réglementaires) » : INSCRIT_PP, ENTREPRISE, le casier judiciaire.
                Marche("Commerçant", "L'identité du commerçant, sa naissance et son domicile, obligatoires (civilité MR ou MME). Le nom du père est celui de l'intéressé s'il n'est pas saisi ; tapez « inconnu » pour le laisser vide. Il a au moins 18 ans ; au-delà de 90 ans, c'est signalé. Il part au casier judiciaire. Le nom commercial figure au registre et dans l'annonce BODACC.", true,
                    Champ.Requis("Civilité"), Champ.Requis("Nom"), Champ.Requis("Prénoms"), "Nom d'usage", Champ.Date("Date de naissance").Requis(),
                    Champ.Requis("Lieu de naissance"), "Département de naissance", "Pays de naissance", "Nationalité", Champ.Requis("Domicile — voie"),
                    Champ.Requis("Domicile — code postal"), Champ.Requis("Domicile — commune"), "Nom commercial",
                    Champ.Liste("Pièce d'identité", "CNI — carte nationale d'identité", "PSP — passeport", "TSE — titre de séjour", "TIE — titre étranger", "ATN — acte de naissance"),
                    Champ.Date("Date de la pièce"), "N° de la pièce", "Nom du père, s'il diffère", "Prénoms du père", "Nom de la mère", "Prénoms de la mère", "Prénom d'usage",
                    Champ.Case("Conjoint commun en biens informé"), Champ.Date("Attestation d'information du conjoint, date"), Champ.Case("Dépôt gratuit à l'INPI")),
                // ETB_PCPEC « établissement PRINCIPAL ou COMPLEMENTAIRE » : l'établissement principal EPP (création, exploitation directe).
                Marche("Établissement principal", "L'adresse où s'exploite le fonds (création, exploitation directe) : vide, c'est le domicile (797 des 914 commerçants immatriculés en 2026 dans RIG v2). La date de début d'activité est obligatoire. Le NIC est celui que l'INSEE a donné à l'établissement, s'il est connu.", true,
                    "Mention avant la voie", "N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune", Champ.Date("Date de début d'activité").Requis(), Champ.Date("Date d'effet, si différente du début d'activité"), Champ.Case("Emploie des salariés"), Champ.Case("Commerçant ambulant"), "Enseigne", "NIC",
                    Champ.Liste("Statut du local", "R — au domicile du représentant", "P — provisoirement au domicile du représentant", "D — contrat de domiciliation",
                        "J — jouissance privative du local", "G — siège d'une société du même groupe", "E — ambulant, ressortissant de l'Union européenne"),
                    "Domiciliataire", "SIREN du domiciliataire", Champ.Date("Date de domiciliation")),
                .. FondsRepris("Achat", "Achat d'un fonds artisanal", "Adjudication", "Apport", "Apport d'un fonds artisanal", "Location-gérance", "Donation"),
                // A1_T (MODELE_PROCESSUS 877 ; lot 3 du plan-9ec7f16d, 22/12/2026) : l'ancien établissement AEPP, la date d'effet de l'évènement ITRCA, la première
                // immatriculation du dossier et la notification 4RNOT_XML. Pas d'ancien siège ni de numéro de gestion d'origine : RIG v2 n'en garde aucun.
                Marche("Transfert depuis un autre ressort", "Un commerçant venu d'un autre ressort (A1_T) : cochez la case, puis saisissez son greffe d'origine, sa date d'immatriculation là-bas, la date d'effet du transfert et l'adresse de l'établissement qu'il quitte. Sans case cochée, ces champs ne sont pas lus. Un transfert se facture comme RIG v2 : l'immatriculation principale et la notification au greffe d'origine selon son type, dont un micro-entrepreneur est dispensé, et la taxe BODACC, que tous paient. Il ne repart pas au casier judiciaire.", false,
                    Champ.Case("Immatriculation par transfert (A1_T)"),
                    Champ.Texte("Greffe d'origine").Requis() with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Date("Date d'immatriculation hors ressort").Requis() with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Date("Date d'effet du transfert").Requis() with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — voie").Requis() with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — complément d'adresse") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — code postal").Requis() with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — commune").Requis() with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — NIC") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Liste("Ancien établissement — devenir", "Fermé", "Supprimé", "Vendu", "Devient un établissement secondaire", "Autre") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — précision du devenir") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Date("Ancien établissement — fin d'emploi des salariés") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Date("Ancien établissement — début d'activité") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Zone("Ancien établissement — activité") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Liste("Ancien établissement — nature de l'activité", _natures) with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Case("Ancien établissement — activité ambulante") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Case("Ancien établissement — présence de salariés") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — nom commercial") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — enseigne") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Liste("Ancien établissement — statut du local", "R — au domicile du représentant", "P — provisoirement au domicile du représentant", "D — contrat de domiciliation",
                        "J — jouissance privative du local", "G — siège d'une société du même groupe", "E — ambulant, ressortissant de l'Union européenne") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — domiciliataire") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Texte("Ancien établissement — SIREN du domiciliataire") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Date("Ancien établissement — date de domiciliation") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Liste("Notification au greffe d'origine", "PTS — transfert, ancien principal supprimé", "PTM — transfert, ancien principal maintenu",
                        "PTP — transfert vers un secondaire préexistant", "NGR — notification gratuite") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Case("Chèque à l'ordre du greffe extérieur") with { VisibleSi = "Immatriculation par transfert (A1_T)" },
                    Champ.Zone("Texte de la mention, s'il est retouché") with { VisibleSi = "Immatriculation par transfert (A1_T)" }),
                // 2RPAC_PP « Code activité PP » : l'activité de l'établissement et le code NAF du dossier.
                Marche("Activité", "L'activité déclarée, telle qu'elle figurera sur le Kbis, et son code NAF.", true,
                    Champ.Zone("Activité déclarée").Requis(), "Code NAF",
                    Champ.Liste("Nature de l'activité", _natures),
                    Champ.Case("Activité ambulante"), Champ.ListeEditable("Observations au registre", "Mention", "Texte", "Diffusée sur l'extrait (oui ou non)")),
                // RCSIMPPP « Facturation sur immatriculation PP principale » : FacturationV2.cs (lot 3).
                Marche("Facturation", "Le client à facturer est obligatoire (l'étape « Sélection du client » de RIG v2) : son abrégé. Articles : « Vérifier » les calcule comme RIG v2 (l'immatriculation d'une personne physique, la création d'une entreprise ; les frais d'une réclamation) et les pose ici, modifiables avant « Créer ». Un micro-entrepreneur ne paie que les frais d'une réclamation : sans réclamation, aucune facture. Encaissement : le mode, le montant (vide : le total), le titre, la banque, le payeur.", true,
                    Champ.Requis("Client à facturer"), "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur"),
                // Les éditions « lot un » d'une A1_C validée dans RIG_DEV (914 en 2026) : lettre d'envoi, facture, extrait Kbis.
                Marche("Éditions", "À la validation, la formalité met dans la file des éditions de RIG v2 : la lettre d'envoi de la formalité, la facture (s'il y en a une) et l'extrait Kbis (un exemplaire pour un micro-entrepreneur, quatre sinon). Cochez « Sans … » pour en retirer une. L'annonce BODACC de l'immatriculation est posée pour le flux BODACC de RIG v2.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans Kbis"), Champ.Case("Sans certificat de dépôt")),
                // 5RCR_1, GNOVALID, puis 9RMJ21 « traiter décision rejet attendre formalité » (ReclamationRefusV2.cs) ; REJETRCS et RCSIMPPR facturent.
                Marche("Réclamation ou refus", "Décision vide : la formalité est validée. « Réclamer », « Mettre en attente » ou « Refuser » : le motif (code des motifs RCS du greffe, son texte d'office, le montant manquant d'un « 9PAY ») est obligatoire, la formalité n'est pas enregistrée ; la demande passe en réclamation, en attente ou refusée avec sa lettre. Un refus est facturé au client (la décision de refus, et les frais de la réclamation qui l'a précédé) et part en recommandé avec accusé de réception ; sa lettre dit pourquoi : « Réclamation non régularisée » après une réclamation, « Non-conformité » pour un refus direct, ou « Demande du client ». Une demande en réclamation ou en attente se valide, ou se refuse, avec la date de réception de la réponse ; sa validation facture aussi les frais de la réclamation.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), "Date de réception",
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client")),
            ],
            Lignes =
            [
                Ligne("Demande D2633800001", "Demande D2633800001 · arrivée au guichet", "Guichet", "AFaire"),
                Ligne("Camille Lefort J00261880101", "Guichet unique · liasse reçue de l'INPI", "Guichet unique (INPI)", "AFaire"),
                Ligne("Hugo Marchal J00261880102", "Guichet unique · en réclamation", "Guichet unique (INPI)", "EnAttente", 0, 10),
                Ligne("MARCHAND Léa", "Dossier 2026 A 00101 · immatriculé le 12/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 3, 7, 8),
                Ligne("PETIT Jean", "Dossier 2026 A 00102 · micro-entrepreneur, immatriculé le 13/03/2026", "Guichet", "Validee", 0, 1, 2, 3, 7, 8),
                Ligne("ROCHE Paul", "Dossier 2026 A 00103 · transfert depuis un autre ressort, immatriculé le 14/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 3, 6, 7, 8),
                Ligne("Inès Garnier J00261880103", "Guichet unique · refusée", "Guichet unique (INPI)", "Rejetee", 0, 10),
            ],
        },
        // B2 « Immatriculation secondaire d'une société commerciale » (MODELE_PROCESSUS 967, catégorie 847, 28 étapes ; lot 34 du plan-0b5d53ce,
        // relevé RIG_DEV du chef conv-687 du 09/12/2026 : 427 B2 créées depuis 2025, 371 validées). Le dossier naît de la formalité (type B2) :
        // Serveur/Socle/EcransGeneres/EcrivainImmatriculation.Secondaire.cs. Les lignes sont une démonstration ANONYME (noms fictifs).
        new DescripteurEcran
        {
            Code = "PROC_IMMATSEC", Titre = "Immatriculation secondaire d'une société", Sujet = "immatriculations secondaires",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, une dénomination, un SIREN…",
            Criteres = ["N° de la demande", "Dénomination ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Valider la formalité", // etape 9RMJ01 « mettre à jour le dossier-greffe après validation d'une formalité ».
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Immatriculée"),
                     new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            // fix-ok: cause mesurée (capture du bureau caché, lot 34, 10/12/2026) -- sans cette liste, « Par lot » ne mettait en grille que la première
            // étape et faisait saisir le SIREN, la dénomination et les adresses UNE fois pour tout le lot : chaque ligne d'une B2 est une autre société.
            // Par lot, chaque ligne porte sa société, son immatriculation principale et son établissement ; la date d'arrivée, le client et les
            // éditions se saisissent une fois (aucun champ de reprise : la saisie du guichet unique d'une B2 n'est pas relevée).
            ChampsParLigne = ["Demande reçue › N° de la demande", "Dossier RCS › SIREN", "Entreprise › Dénomination", "Entreprise › Forme juridique",
                              "Immatriculation principale › Greffe de l'immatriculation principale", "Immatriculation principale › Siège — voie",
                              "Immatriculation principale › Siège — code postal", "Immatriculation principale › Siège — commune",
                              "Établissement secondaire › Voie", "Établissement secondaire › Code postal", "Établissement secondaire › Commune",
                              "Établissement secondaire › Date de début d'activité", "Activité › Activité déclarée"],
            Marches =
            [
                // 1GDMN1 « demande » et 1RBC « configurer une immatriculation de personne morale (B, C) » (l'action RCS, sa date d'arrivée).
                Marche("Demande reçue", "La formalité part d'une demande reçue : arrivée au guichet, ou venue du guichet unique (INPI) avec son numéro de liaison. Saisissez son numéro (D…) ; la demande doit être une immatriculation secondaire (B2, C2 pour un groupement, D2 pour une société civile) qui n'est ni validée, ni refusée, ni supprimée. Sans numéro, c'est une formalité neuve du guichet : sa demande est créée à la validation. La date d'arrivée est obligatoire (vide pour une demande reçue, « Vérifier » propose sa date de création) ; elle ne peut pas être après le jour.", true,
                    "N° de la demande", Champ.Requis("Date d'arrivée")),
                // Le dossier B2 (motif 5) : SIREN (G1SIR02), date d'immatriculation.
                Marche("Dossier RCS", "Le dossier secondaire naît de la formalité : type B2, C2 ou D2 selon la forme juridique, numéro de gestion attribué à la validation. Le SIREN est celui de la société, immatriculée dans un autre greffe ; sa clé est contrôlée. Un SIREN déjà porté par un dossier du greffe est refusé : un établissement de plus d'une société déjà immatriculée ici est une modification. Vide, la date d'immatriculation est celle du jour.", true,
                    Champ.Requis("SIREN"), Champ.Date("Date d'immatriculation")),
                // 2RIPM_1 « saisir identité d'une personne morale » (obligatoire) : INSCRIT_PM, ENTREPRISE.
                Marche("Entreprise", "La dénomination et la forme juridique (code de RIG v2 : SAS, SARL, SA…) de la société, obligatoires. Une immatriculation secondaire ne porte ni capital, ni durée, ni dirigeant : ils sont au greffe de l'immatriculation principale.", true,
                    Champ.Requis("Dénomination"), "Sigle", Champ.Requis("Forme juridique"), Champ.Case("Associé unique")),
                // ETB_SIEGE2 « établissement SIEGE » : le siège hors ressort (HRM), au greffe de l'immatriculation principale.
                Marche("Immatriculation principale", "Le greffe où la société est immatriculée à titre principal (son code sur quatre chiffres, autre que celui-ci) et l'adresse de son siège, obligatoires. La formalité y notifie la mise à jour des renseignements.", true,
                    Champ.Requis("Greffe de l'immatriculation principale"), Champ.Requis("Siège — voie"), Champ.Requis("Siège — code postal"), Champ.Requis("Siège — commune")),
                // ETB_PCPEC « établissement PRINCIPAL ou COMPLEMENTAIRE » : l'établissement secondaire EC (création, exploitation directe).
                Marche("Établissement secondaire", "L'établissement ouvert dans le ressort : son adresse (voie, code postal sur cinq chiffres, commune) et sa date de début d'activité, obligatoires ; son enseigne et son nom commercial s'il en a. L'origine du fonds (création si elle est vide) et le rôle de l'établissement fixent les évènements : un fonds pris en location-gérance ou reçu par apport, fusion ou transmission ajoute l'extrait facturé ; un établissement principal dont le siège est ailleurs publie une annonce au BODACC. Un fonds acheté n'est pas repris.", true,
                    Champ.Liste("Rôle de l'établissement", "Secondaire", "Principal (siège dans un autre ressort)", "Principal, transféré du siège"),
                    "NIC de l'ancien établissement principal",
                    Champ.Liste("Origine du fonds", "Création", "Location-gérance", "Apport partiel d'actif", "Fusion", "Transmission universelle du patrimoine"), "N° de voie", "Type de voie", Champ.Requis("Voie"), "Complément d'adresse",
                    Champ.Requis("Code postal"), Champ.Requis("Commune"), Champ.Date("Date de début d'activité").Requis(), "Enseigne", "Nom commercial"),
                // RAEE_1C « activité » de l'établissement.
                Marche("Activité", "L'activité déclarée de l'établissement, telle qu'elle figurera sur le Kbis, et son code NAF.", true,
                    Champ.Zone("Activité déclarée").Requis(), "Code NAF",
                    Champ.Liste("Nature de l'activité", _natures)),
                // RCSIMPMS1 « Facturation sur immatriculation PM secondaire » : FacturationV2.cs (lot 3).
                Marche("Facturation", "Une immatriculation secondaire est toujours facturée. Le client à facturer est obligatoire (l'étape « Sélection du client » de RIG v2) : son abrégé. Articles : « Vérifier » les calcule comme RIG v2 (l'immatriculation d'une personne morale, l'immatriculation secondaire, la mise à jour des renseignements et la notification au greffe principal ; les frais d'une réclamation) et les pose ici, modifiables avant « Créer ». Encaissement : le mode, le montant (vide : le total), le titre, la banque, le payeur.", true,
                    Champ.Requis("Client à facturer"), "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur"),
                // Les éditions d'une B2 validée dans RIG_DEV (371 depuis 2025) : lettre d'envoi, facture, extrait Kbis, notification au greffe principal.
                Marche("Éditions", "À la validation, la formalité met dans la file des éditions de RIG v2 : la lettre d'envoi de la formalité, la facture, l'extrait Kbis (quatre exemplaires) et la notification au greffe de l'immatriculation principale, qui part tout de suite. Cochez « Sans … » pour en retirer une. Une immatriculation secondaire par création n'a pas d'annonce BODACC.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans Kbis"), Champ.Case("Sans certificat de dépôt")),
                // 5RCR_1, GNOVALID, puis 9RMJ21 « traiter décision rejet attendre formalité » (ReclamationRefusV2.cs) ; REJETRCS et RCSIMPMSR1 facturent.
                Marche("Réclamation ou refus", "Décision vide : la formalité est validée. « Réclamer », « Mettre en attente » ou « Refuser » : le motif (code des motifs RCS du greffe, son texte d'office, le montant manquant d'un « 9PAY ») est obligatoire, la formalité n'est pas enregistrée ; la demande passe en réclamation, en attente ou refusée avec sa lettre. Un refus est facturé au client (la décision de refus et son avis, et les frais de la réclamation qui l'a précédé) et part en recommandé avec accusé de réception ; sa lettre dit pourquoi : « Réclamation non régularisée » (après une réclamation), « Non-conformité » (refus direct) ou « Demande du client ». La réponse à une réclamation se valide avec sa date de réception.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), "Date de réception",
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client")),
            ],
            Lignes =
            [
                Ligne("Demande D2633900001", "Demande D2633900001 · arrivée au guichet", "Guichet", "AFaire"),
                Ligne("ATELIERS DU NORD J00261890101", "Guichet unique · liasse reçue de l'INPI", "Guichet unique (INPI)", "AFaire"),
                Ligne("MAISON VERTE J00261890102", "Guichet unique · en réclamation", "Guichet unique (INPI)", "EnAttente", 0, 8),
                Ligne("Demande D2633900004", "Demande D2633900004 · arrivée au guichet", "Guichet", "AFaire"),
                Ligne("TRANSPORTS ALPINS", "Dossier 2026 B 00201 · immatriculée le 12/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 3, 4, 5, 6),
                Ligne("CAFÉ DU PORT J00261890103", "Guichet unique · refusée", "Guichet unique (INPI)", "Rejetee", 0, 8),
            ],
        },
        // MB1 « Modification société commerciale principale » (MODELE_PROCESSUS 1181, 44 étapes : extrait RIG_DEV du chef conv-687 du 07/12/2026 ;
        // lots 32 et 44 du plan-0b5d53ce). Les évènements que la V3 sait écrire : DSTE 3 826, DOMID 1 267, CESM 1 261, TSSEP 1 252, DISS 1 251,
        // CAPI 1 040, DENO 268 des 11 597 MB1 validées depuis 2025 ; les autres sont refusés par leur nom (Serveur/Socle/EcransGeneres/
        // EcrivainModificationRcs.cs, NON REPRIS).
        new DescripteurEcran
        {
            Code = "PROC_MB1", Titre = "Modification d'une société", Sujet = "modifications de sociétés",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, une dénomination, un SIREN…",
            Criteres = ["N° de la demande", "Dénomination ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Valider la modification", // étapes 4R1 « finir une formalité inscription RCS », 4RBOD, 9VAL_RCS.
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Modifiée"),
                     new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            // Par lot : la demande (la première étape, comme sans cette liste) et la nouvelle dénomination, propre à chaque société (lot 44) ; les
            // autres champs se saisissent une fois pour tout le lot.
            ChampsParLigne = ["Demande reçue › N° de la demande", "Demande reçue › Date d'arrivée", "Dénomination › Nouvelle dénomination"],
            Marches = Codes(
            [
                // 1GDMN1 « demande » : la demande MB1 reçue (guichet ou guichet unique), son dossier posé dès l'arrivée.
                Marche("Demande reçue", "La demande de modification à traiter : son numéro, ou ouvrez-la dans la liste ci-dessous.", true,
                    Champ.Requis("N° de la demande"), Champ.Date("Date d'arrivée")),
                // 1RMABCD « configurer une modification de personne » : le dossier modifié, une société commerciale immatriculée à titre principal (B1).
                Marche("Dossier RCS", "Laissez vide : c'est le dossier de la demande.", false,
                    "Numéro de gestion"),
                // Les évènements RCS de la modification (REVN, EVENEMENT_RCS) : leur date d'effet (EVNRC_DATE_EFFET) ; chaque évènement se coche dans
                // sa section (Dirigeants, Nouveau siège, Capital, Adresse d'un dirigeant, Cessation d'activité, Dissolution, Dénomination), qui montre
                // alors ses champs.
                Marche("Évènements", "La date de la décision. Dites ensuite ce qui change, étape par étape. Seule une déclaration de bénéficiaires s'en passe. L'achat d'un fonds et la location-gérance se disent dans « Établissements », puis dans « Fonds repris » ; une fusion dans « Fusion, apport ».", true,
                    Champ.Date("Date d'effet").Requis() with { BloqueSi = "Sans date d'effet" },
                    // 29 déclarations de bénéficiaires accompagnées d'une cession sur 139 n'en ont pas (6959390).
                    Champ.Case("Sans date d'effet")),
                // 2RDIR_S1 « saisir un dirigeant d'une personne morale RCS » : le dirigeant qui part (DRGNT_MODIF_DIRIGEANT_CFE « P »), le nouveau (« N »),
                // celui qui change de fonction (l'ancienne ligne « F », la nouvelle « Z » : le gérant qui devient liquidateur d'une dissolution).
                Marche("Dirigeants", "Dites ce qui arrive à chaque personne inscrite, puis ajoutez celles qui arrivent.", false,
                    Champ.Case("Modification des dirigeants (DSTE)"),
                    // Les associés d'une société civile (évènement ASCI, D1 seulement) : mêmes grilles, fonction ASSO ; elles servent aux deux cases, donc
                    // toujours montrées (VisibleSi ne suit qu'une case) : remplies sans aucune des deux, elles refusent.
                    Champ.Case("Modification des associés (ASCI)"),
                    // Les associés d'une société en nom collectif (évènement ASSO, B1 surtout), fonction ASNC.
                    Champ.Case("Modification des associés en nom (ASSO)"), Champ.Case("Modification des dirigeants du groupement (DGIE)"), Champ.Case("Modification des membres du groupement (MGIE)"),
                    // Les commissaires aux comptes (évènement CAC) : les mêmes grilles, fonctions CCT et CCS.
                    Champ.Case("Modification des commissaires aux comptes (CAC)"),
                    // MB1 6771682 de RIG_DEV : la dénomination au 17/04/2025, l'administrateur parti le 01/04/2025.
                    Champ.Date("Date d'effet, si elle diffère"),
                    // Les grilles (lot 56, 12/12/2026) : leurs colonnes, au mot près d'EcrivainModificationRcs et de DirigeantsV2.
                    Champ.ListeEditable("Dirigeants qui partent", "Fonction", "Nom", "Prénoms", "Date de départ") with { Inscrits = [new("dirigeants", "Part", Personne) { Coche = "@case", Demande = [] }] },
                    Champ.ListeEditable("Dirigeants qui changent de fonction", "Fonction", "Nom", "Prénoms", "Nouvelle fonction", "Date d'effet", "Rang", "Correction interne (oui)") with { Inscrits = [new("dirigeants", "Change de fonction", Personne) { Coche = "@case", Demande = ["Nouvelle fonction"] }] },
                    // « C » de DRGNT_MODIF_DIRIGEANT_CFE : l'associé nommé gérant, qui reste associé (11 % des MD1).
                    Champ.ListeEditable("Fonctions ajoutées à un dirigeant", "Fonction", "Nom", "Prénoms", "Fonction ajoutée", "Date d'effet", "Pièce d'identité", "Date de la pièce", "N° de la pièce", "Rang", "Correction interne (oui)") with { Inscrits = [new("dirigeants", "Prend une fonction de plus", Personne) { Coche = "@case", Demande = ["Fonction ajoutée"] }] },
                    Champ.ListeEditable("Dirigeants dont l'identité change", "Fonction", "Nom", "Prénoms", "Nouveau nom", "Nouveaux prénoms", "Nouveau nom d'usage", "Nouvelle forme juridique") with { Inscrits = [new("dirigeants", "Change de nom", Personne) { Coche = "@case" }] },
                    // La fiche rouverte sans rien y changer : RIG v2 garde qu'elle a été revue (« M », 6837916).
                    Champ.ListeEditable("Dirigeants revus sans changement", "Fonction", "Nom", "Prénoms", "Date d'effet", "Rang", "Correction interne (oui)") with { Inscrits = [new("dirigeants", "Fiche revue, rien ne change", Personne) { Demande = [] }] },
                    // COLPM : TYPE_CONJOINT du dirigeant et son conjoint (EcrivainModificationRcs.Societe.cs, EcrireConjointsAsync).
                    Champ.ListeEditable("Conjoint d'un dirigeant", "Fonction", "Nom", "Prénoms", "Son conjoint est", "Conjoint — civilité", "Conjoint — nom", "Conjoint — prénoms", "Conjoint — date de naissance", "Conjoint — lieu de naissance") with
                        { Inscrits = [new("dirigeants", "Son conjoint travaille avec lui", Personne) { Demande = ["Son conjoint est", "Conjoint — civilité", "Conjoint — nom", "Conjoint — prénoms", "Conjoint — date de naissance", "Conjoint — lieu de naissance"] }] },
                    // REPRESENTANT_PM « P » et « N » d'une société dirigeante « M » : 28 demandes depuis 2025 (EcrivainModificationRcs.Representants.cs).
                    Champ.ListeEditable("Changements de représentant permanent", "Fonction", "Dénomination", "Mouvement (arrive ou part)", "Civilité", "Nom", "Prénoms", "Nom d'usage", "Date de naissance", "Lieu de naissance",
                        "Département de naissance", "Pays de naissance", "Nationalité", "Domicile — voie", "Domicile — code postal", "Domicile — commune", "Domicile — pays") with { Inscrits =
                    [
                        new("representants", "Part", new Dictionary<string, string> { ["Fonction"] = "@fonction", ["Dénomination"] = "@societe", ["Mouvement (arrive ou part)"] = "part", ["Nom"] = "@nom", ["Prénoms"] = "@prenoms" }) { Coche = "@case", Demande = [] },
                        new("dirigeants", "Nouveau représentant permanent", new Dictionary<string, string> { ["Fonction"] = "@fonction", ["Dénomination"] = "@nom", ["Mouvement (arrive ou part)"] = "arrive" }) { Coche = "@case", Si = ["personne", "morale"] },
                    ] },
                    // Ceux qui arrivent : une fiche chacun (les champs « Nouveau dirigeant » d'avant le lot 16 doublaient cette liste ; l'écrivain les lit encore).
                    Champ.ListeEditable("Nouveaux dirigeants", "Fonction", "Civilité", "Nom", "Prénoms", "Nom d'usage", "Date de naissance", "Lieu de naissance",
                        "Département de naissance", "Pays de naissance", "Nationalité", "Domicile — voie", "Domicile — code postal", "Domicile — commune", "Domicile — pays",
                        "Pièce d'identité", "Date de la pièce", "N° de la pièce", "Date d'entrée", "Date d'effet", "Rang", "Correction interne (oui)") with { CocheSelon = "Fonction", Ajouter = "Ajouter un dirigeant", ColonnesEnPlus = ["Pièce d'identité", "Date de la pièce", "N° de la pièce", "Date d'entrée", "Date d'effet", "Rang", "Correction interne (oui)"] },
                    Champ.ListeEditable("Nouveaux dirigeants personnes morales", "Fonction", "Dénomination", "Forme juridique", "SIREN", "Greffe", "Siège — voie",
                        "Siège — code postal", "Siège — commune", "Siège — pays", "Date d'entrée", "Date d'effet", "Rang", "Correction interne (oui)") with { CocheSelon = "Fonction", Ajouter = "Ajouter une société dirigeante", ColonnesEnPlus = ["Date d'entrée", "Date d'effet", "Rang", "Correction interne (oui)"] },
                    Champ.ListeEditable("Représentants permanents", "Dirigeant personne morale n°", "Civilité", "Nom", "Prénoms", "Date de naissance",
                        "Lieu de naissance", "Nationalité", "Domicile — voie", "Domicile — code postal", "Domicile — commune") with { Ajouter = "Ajouter le représentant d'une société dirigeante" }),
                // ETB_SIEGE et ETB_PCPEC : le nouveau siège (SPM) et l'établissement principal (EPM) à la même adresse ; l'ancien passe ASM et AEPM.
                Marche("Nouveau siège", "La nouvelle adresse du siège ; l'établissement principal le suit.", false,
                    Champ.Case("Transfert du siège (TSSEP)"),
                    Champ.Texte("Avant la voie (lieu-dit, bâtiment)") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("N° de voie") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Type de voie") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Voie").Requis() with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Complément d'adresse") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Code postal").Requis() with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Commune").Requis() with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("NIC") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    // STATUT_LOCAL et le contrat de domiciliation (ETBLS_DOMICILIATAIRE) : propres au nouveau siège, jamais repris de l'ancien.
                    Champ.Liste("Occupation du local", "Contrat de domiciliation", "Au domicile du représentant", "Provisoirement au domicile du représentant", "Siège d'une société du même groupe", "Jouissance privative") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Domiciliataire") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("SIREN du domiciliataire") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Greffe du domiciliataire") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Date("Date de domiciliation") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    // L'établissement principal que le siège emmène (ETB_PCPEC) : vides, son activité et l'origine du fonds le suivent.
                    Champ.Zone("Activité de l'établissement principal") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Code NAF") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Nature de l'activité") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Origine du fonds") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Liste("Même activité que la société", "Oui", "Non") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Liste("Emploie des salariés", "Oui", "Non", "Sans réponse") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Date("Date de début d'activité") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Enseigne") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("Nom commercial") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    // ETBLS_DESTINATION_ETBLS_CFE de l'ancien : vide, il est fermé.
                    Champ.Liste("Devenir de l'ancien établissement", "Fermé", "Supprimé", "Vendu", "Devient un établissement secondaire", "Autre") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    // ETBLS_DESTINATION_AUTRE et ETBLS_DATE_CES_EMPLOI_SALARIE de l'ancien.
                    Champ.Texte("Précision du devenir") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Date("Fin d'emploi des salariés") with { VisibleSi = "Transfert du siège (TSSEP)" },
                    Champ.Texte("NIC de l'ancien établissement") with { VisibleSi = "Transfert du siège (TSSEP)" }),
                // 2RIPM_1 « saisir identité d'une personne morale » : le capital (RCAP_1C, rcs.DossierMorale modifié sur place).
                Marche("Capital", "Le nouveau capital de la société.", false,
                    Champ.Case("Modification du capital (CAPI)"),
                    Champ.Montant("Nouveau capital") with { VisibleSi = "Modification du capital (CAPI)" },
                    Champ.Texte("Monnaie") with { VisibleSi = "Modification du capital (CAPI)" },
                    Champ.Case("Capital variable") with { VisibleSi = "Modification du capital (CAPI)" },
                    Champ.Montant("Capital minimum statutaire") with { VisibleSi = "Capital variable" }),
                // 2RDIR_S1 : la nouvelle adresse personnelle d'un dirigeant inscrit (DOMID), écrite sur sa ligne (DRGNT_MODIF_DIRIGEANT_CFE « M »).
                Marche("Adresse d'un dirigeant", "Choisissez qui déménage, puis saisissez sa nouvelle adresse personnelle.", false,
                    Champ.Case("Adresse d'un dirigeant (DOMID)"),
                    // Une ligne par personne qui déménage ; un couple d'associés, une fratrie déménagent dans la même modification.
                    Champ.ListeEditable("Dirigeants qui déménagent", "Fonction", "Nom", "Prénoms", "N° de voie", "Type de voie", "Voie", "Complément d'adresse",
                        "Code postal", "Commune", "Pays", "Avant la voie (lieu-dit, bâtiment)", "Date d'effet", "Correction interne (oui)") with { Inscrits = [new("dirigeants", "Déménage", Personne) { Coche = "Adresse d'un dirigeant (DOMID)", Demande = ["N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune", "Pays"] }] },
                    // RUEDI : la même adresse, changée par décision municipale (gratuite). OCDOM : l'adresse que l'extrait ne montre plus (DRGNT_ADRESSE_OCCULTEE).
                    Champ.Case("Par décision municipale (RUEDI)"),
                    Champ.ListeEditable("Adresses confidentielles (OCDOM)", "Fonction", "Nom", "Prénoms", "Représentant permanent") with { Inscrits =
                    [
                        new("dirigeants", "Adresse confidentielle", Personne) { Demande = [] },
                        new("representants", "Adresse confidentielle", new Dictionary<string, string> { ["Fonction"] = "@fonction", ["Nom"] = "@societe", ["Représentant permanent"] = "@qui" }) { Demande = [] },
                    ] }),
                // CESM : la date de cessation du dossier (DSSRC_DATE_CESSATION, état « en sommeil ») et l'établissement principal fermé (AEPM).
                Marche("Cessation d'activité", "La société cesse toute activité sans disparaître, à la date d'effet.", false,
                    Champ.Case("Cessation totale d'activité (CESM)"),
                    Champ.Liste("Devenir de l'établissement principal", "Fermé", "Supprimé", "Vendu", "Autre") with { VisibleSi = "Cessation totale d'activité (CESM)" },
                    Champ.Date("Fin d'emploi des salariés") with { VisibleSi = "Cessation totale d'activité (CESM)" }),
                // DISS : la date de dissolution, le lieu de liquidation et le journal d'annonces légales de l'inscrit PM (INSPM_*). Le liquidateur se
                // saisit dans « Dirigeants » (le gérant qui devient liquidateur, ou un nouveau dirigeant LIQ).
                Marche("Dissolution", "La société est dissoute à la date d'effet. Le liquidateur se nomme dans « Dirigeants ». Le patrimoine transmis à l'associé unique (TUPA) : remplissez seulement sa liste.", false,
                    Champ.Case("Dissolution (DISS)"),
                    // Exigés par l'écrivain, sauf d'une société immatriculée ici à titre secondaire (MB2).
                    Champ.Texte("Journal d'annonces légales") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Date("Date de parution au JAL") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Liste("Lieu de liquidation", "Siège", "Adresse du liquidateur", "Autre adresse") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Texte("Avant la voie (lieu-dit, bâtiment)") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Texte("N° de voie") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Texte("Type de voie") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Texte("Voie") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Texte("Complément d'adresse") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Texte("Code postal") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Texte("Commune") with { VisibleSi = "Dissolution (DISS)" },
                    Champ.Texte("Pays") with { VisibleSi = "Dissolution (DISS)" },
                    // TUPA : la dissolution sans liquidation, l'associé unique qui reçoit le patrimoine (ENTOURAGE ASU).
                    Champ.ListeEditable("Transmission à l'associé unique (TUPA)", "Dénomination", "Forme juridique", "SIREN", "Greffe", "N° de gestion", "N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune", "Associé depuis le",
                        "Journal d'annonces légales", "Date de parution au JAL")),
                // 2RIPM_1 « saisir identité d'une personne morale » : la dénomination de l'inscrit PM (INSPM_DENOMINATION_USAGE ; l'ancienne gardée
                // dans INSPM_DENOMINATION_USAGE_ANC, ULT_CTR_ANCIEN.cls:75-80) et celle de la fiche entreprise (ENTRP_DESIGNATION).
                Marche("Dénomination", "Le nouveau nom de la société.", false,
                    Champ.Case("Modification de la dénomination (DENO)"),
                    Champ.Texte("Nouvelle dénomination").Requis() with { VisibleSi = "Modification de la dénomination (DENO)" }),
                // 2RIPM_1 et RACT : ce qu'une modification change à la société même (EcrivainModificationRcs.Societe.cs) ; chaque champ rempli inscrit son évènement.
                Marche("Société", "Ne remplissez que ce qui change. Un « - » retire le sigle.", false,
                    "Forme juridique", Champ.Zone("Objet social"), "Sigle", "Clôture de l'exercice", Champ.Date("Date d'expiration"), Champ.Date("Clôture du premier exercice"),
                    // NODOM (NOMDOMAINE_PM) : les noms de domaine de la société même, un par ligne.
                    Champ.ListeEditable("Noms de domaine de la société", "Nom de domaine", "Mouvement (ajouté ou supprimé)")),
                // ETB_PCPEC et 2RMOB_1 : un établissement se ferme et sa copie porte la modification.
                Marche("Établissements", "Dites ce qui change pour chaque établissement, ou ajoutez celui qui ouvre. Un « - » retire une enseigne ou un nom commercial.", false,
                    Champ.ListeEditable("Établissements modifiés", "Évènements", "Établissement", "Activité", "Code NAF", "Nature de l'activité", "Enseigne", "Nom commercial", "Date de début", "NIC", "N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune", "Avant la voie (lieu-dit, bâtiment)",
                        "Occupation du local", "Domiciliataire", "SIREN du domiciliataire", "Greffe du domiciliataire", "Date de domiciliation", "Origine du fonds", "Salariés (oui ou non)", "Même activité que la société (oui ou non)", "Devenir s'il ferme", "Précision du devenir", "Fin d'emploi des salariés", "Greffe", "Fonds annoncé", "Branche d'activité", "Début de la branche", "Déjà connu (oui ou non)") with { Inscrits = _gestesEtablissement, Ajouter = "Ajouter un établissement qui ouvre", LigneNeuve = new Dictionary<string, string> { ["Évènements"] = "OETSC" },
                            ColonnesEnPlus = ["Occupation du local", "Domiciliataire", "SIREN du domiciliataire", "Greffe du domiciliataire", "Date de domiciliation", "Avant la voie (lieu-dit, bâtiment)", "Précision du devenir", "Fin d'emploi des salariés", "Greffe", "Fonds annoncé", "Branche d'activité", "Début de la branche", "Déjà connu (oui ou non)"] }),
                .. FondsRepris(OriginesModification),
                // FUSI et APAF (EcrivainModificationRcs.Fonds.cs) : les sociétés qui ont pris part, ENTOURAGE « FU » et « APA ».
                Marche("Fusion, apport", "Une fusion ou un apport partiel d'actif : les sociétés qui y ont pris part. L'annonce ne paraît que si le capital augmente.", false,
                    Champ.Case("Fusion"), Champ.Case("Apport partiel d'actif"), Champ.Case("L'opération augmente le capital"),
                    Champ.ListeEditable("Sociétés participantes", ["Rôle (apporteuse ou bénéficiaire)", "Dénomination", "Forme juridique", "SIREN", "Greffe", "N° de gestion", .. _adresse])),
                // BEEFFECTIF, FORMALBE : les bénéficiaires effectifs (EcrivainModificationRcs.Beneficiaires.cs).
                Marche("Bénéficiaires effectifs", "Dites ce qui change pour chaque bénéficiaire, ou ajoutez-en un. Sans date, celle de la modification.", false,
                    Champ.Liste("Nature de la déclaration", "Modification", "Modification gratuite", "Régularisation", "Première déclaration"), Champ.Date("Date d'effet"),
                    Champ.ListeEditable("Nouveaux bénéficiaires", "Dirigeant", "Civilité", "Nom", "Prénoms", "Nom d'usage", "Date de naissance", "Lieu de naissance", "Département de naissance", "Pays de naissance", "Nationalité",
                        "Voie", "Code postal", "Commune", "Pays", "% du capital", "% des droits de vote", "Date d'effet") with { Inscrits = [new("dirigeants", "Devient bénéficiaire effectif", new Dictionary<string, string> { ["Dirigeant"] = "@fonction", ["Nom"] = "@nom", ["Prénoms"] = "@prenoms" }) { Si = ["personne", "physique"], Demande = ["% du capital", "% des droits de vote"] }], Ajouter = "Ajouter un bénéficiaire qui n'est pas dirigeant", ColonnesEnPlus = ["Dirigeant", "Date d'effet"] },
                    Champ.ListeEditable("Bénéficiaires modifiés", "Nom", "Prénoms", "% du capital", "% des droits de vote", "Date d'effet", "Voie", "Code postal", "Commune", "Pays") with { Inscrits = [new("beneficiaires", "Change", new Dictionary<string, string> { ["Nom"] = "@nom", ["Prénoms"] = "@prenoms", ["% du capital"] = "~capital", ["% des droits de vote"] = "~votes" }) { Demande = ["% du capital", "% des droits de vote"] }] },
                    Champ.ListeEditable("Bénéficiaires qui partent", "Nom", "Prénoms", "Date de départ") with { Inscrits = [new("beneficiaires", "Part", new Dictionary<string, string> { ["Nom"] = "@nom", ["Prénoms"] = "@prenoms" }) { Demande = ["Date de départ"] }] },
                    Champ.ListeEditable("Modalités de détention", "Bénéficiaire", "Mode", "Nature", "% du capital", "% des droits de vote"),
                    // DIVERGENCE (ULT_ADD_FACTBE.cs) : les signalements en cours du dossier passent traités et se facturent.
                    Champ.Case("Signalements de divergence traités")),
                // REVN : les évènements qui n'écrivent que l'évènement et sa mention (EcrivainModificationRcs.Mentions.cs, SansDonnee).
                Marche("Autres évènements", "Statuts, cessions de parts, pertes… : un évènement par ligne. Vides, la date est celle de la modification et le texte celui de RIG v2.", false,
                    Champ.ListeEditable("Autres évènements", "Évènement", "Date d'effet", "Texte de la mention", "Diffusée sur l'extrait (oui ou non)", "Diffusée dans l'historique (oui ou non)"),
                    // La mention libre (OBS : carence de la gérance, dévolution en cours) : une mention sans évènement (44 depuis 2025).
                    Champ.ListeEditable("Observations au registre", "Mention", "Texte", "Diffusée sur l'extrait (oui ou non)")),
                // 2RACT « actes déposés » (lot 56, 12/12/2026) : les pièces du dépôt d'actes (ACTE_DEPOSE), une ligne de grille chacune ; colonnes au mot
                // près d'EcrivainModificationRcs (ColonnePiece, ColonneDateActe).
                Marche("Actes déposés", "Les pièces déposées avec la modification. Sans intitulé, celui de RIG v2.", false,
                    Champ.ListeEditable("Actes déposés", "Pièce", "Date de l'acte", "Intitulé", "Nature", "Forme"), Champ.Case("Sans dépôt d'actes")),
                // RCSMOPMP22 « Facturation sur modification PM principale » : écrite par FacturationV2.cs (lot 3).
                Marche("Facturation", "Le client facturé. « Vérifier » propose les articles. Sans mode de paiement, la facture reste due.", true,
                    Champ.Requis("Client à facturer"), "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur"),
                // Les éditions « lot un » d'une MB1 validée dans RIG_DEV et l'annonce BODACC (4RBOD, étape conditionnelle).
                Marche("Éditions", "Tout est imprimé et publié comme dans RIG v2, sauf ce que vous cochez.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans Kbis"), Champ.Case("Sans certificat de dépôt"),
                    Champ.Case("Sans annonce BODACC"),
                    // La société a un établissement au ressort d'un autre greffe : une notification et deux articles par greffe (47 et 49).
                    Champ.Texte("Autres greffes à notifier (nombre)")),
                // RM0 « passage CFE » (lot 56, 14/12/2026) : PASSAGE_CFE et INFO_CFE d'une demande du guichet, écrits par PassageCfeV2.cs ; champs au mot près.
                Marche("Passage CFE", "Seulement pour une demande déposée au guichet du greffe.", false,
                    Champ.Liste("Centre de formalités", "Greffe", "Chambre de commerce", "Chambre des métiers"),
                    Champ.Liste("Type de liasse", "M2 — modification d'entreprise", "M3 — modification des dirigeants", "M3RL — modification des gérants"),
                    Champ.Case("Passage direct (article 3)"), Champ.Case("Sans transmission EDI"),
                    Champ.Liste("Signataire", "Représentant légal", "Le mandataire", "Autre signataire"), "Nom du signataire", "Lieu de signature",
                    Champ.Liste("Correspondance", "Siège", "Premier dirigeant", "Le mandataire")),
                // 5RCR_1 « éléments attendus, avis de rejet » et 9RMJ21 « traiter décision rejet attendre formalité », REJETRCS et RCSMOPMR22.
                Marche("Réclamation ou refus", "Laissez vide pour valider la modification. Sinon, la décision et son motif.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), Champ.Date("Date de réception"),
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client"),
                    // Lot 56 : la copie de la lettre de refus au CFE (ARECLARET_32/33/34_IMP), au choix de l'agent (EcrivainImmatriculation.ChampCopieCfe ; 739 refus MB1 de RIG_DEV la portent).
                    Champ.Case("Copie de la lettre au CFE")),
            ]),
            Lignes =
            [
                Ligne("Iota Conseil SAS", "Demande D2633800001 · reçue le 10/03/2026", "Guichet", "AFaire"),
                Ligne("Kappa Négoce SARL", "Demande D2633800002 · dossier 2019 B 00201 · reçue le 11/03/2026", "Guichet unique (INPI)", "EnCours", 0, 1),
                Ligne("Lambda Bâtiment SAS", "Demande D2633800003 · dossier 2020 B 00301 · modifiée le 12/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 18),
                Ligne("Mu Transport SAS", "Demande D2633800004 · dossier 2021 B 00401 · en réclamation", "Guichet unique (INPI)", "EnAttente", 0, 21),
                Ligne("Nu Immobilier SCI", "Demande D2633800005 · dossier 2022 B 00501 · refusée le 13/03/2026", "Guichet", "Rejetee", 0, 21),
                Ligne("Xi Services SARL", "Demande D2633800006 · dossier 2023 B 00601 · modifiée le 14/03/2026", "Guichet", "Validee", 0, 1, 2, 18),
            ],
        },
    ];

    /// <summary>Le fonds repris d'une immatriculation (B1_A, B1_L, B1_TA, B1_TL, A1_A, A1_L de RIG v2 ; lot 11 du plan-30d57fd7) : Serveur/Socle/EcransGeneres/EcrivainImmatriculation.Fonds.cs. Les états des listes
    /// désignent les étapes par leur rang : en insérer une les recale.</summary>
    internal static MarcheEcran[] FondsRepris(params string[] origines) =>
    [
        Marche("Fonds repris", "Laissez l'étape vide pour un fonds créé. Pour un fonds acheté ou apporté : l'acte, le prix et le lieu des oppositions (pour un apport, le greffe où déclarer les créances). Pour une location-gérance : ses dates. « Vérifier » compose le texte de l'annonce, que vous pouvez corriger.", false,
            Champ.Liste("Origine du fonds", ["Création", .. origines]), Champ.Liste("Nature de l'acte", "Acte sous seing privé", "Acte authentique"), Champ.Date("Date de l'acte"), "Précision sur l'acte", Champ.Date("Entrée en jouissance"),
            Champ.Montant("Prix"), "Enregistré à", Champ.Date("Enregistré le"), "Dossier d'enregistrement", "Référence d'enregistrement", Champ.Zone("Oppositions"), "Journal d'annonces légales", Champ.Date("Date de parution"),
            Champ.Date("Premier avis publié au BODACC le"), Champ.Date("Début de la location-gérance"), Champ.Date("Fin de la location-gérance"), Champ.Case("Tacite reconduction"), Champ.Zone("Texte de l'annonce")),
        Marche("Précédent exploitant", "Celui qui vend, apporte, loue ou donne le fonds : une société par sa dénomination, une personne par son nom. Quand la société met elle-même son fonds en location-gérance, ou change de locataire : celui qui le prend.", false,
            Champ.Liste("Civilité", "Société", "Monsieur", "Madame", "Autre"), "Dénomination", "Nom de naissance", "Prénoms", "Nom d'usage", "SIREN", "Code du greffe", "Numéro de gestion", Champ.Case("Non inscrit au registre"),
            "Forme juridique", Champ.Liste("Situation déclarée", "Nouveau"), Champ.Date("Date de naissance"), "Lieu de naissance", "Département de naissance", "Pays de naissance", "Nationalité",
            "N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune"),
    ];

    /// <summary>D'où vient le fonds qu'une modification inscrit : toutes les origines que RIG v2 y a écrites depuis 2025.</summary>
    internal static readonly string[] OriginesModification = ["Achat", "Achat d'un fonds artisanal", "Adjudication", "Achat en liquidation judiciaire", "Achat dans un plan de cession", "Apport", "Apport d'un fonds artisanal", "Apport partiel d'actif", "Apport par fusion", "Acquisition par fusion", "Transmission universelle du patrimoine", "Location-gérance", "Gérance-mandat", "Donation", "Concession", "Achat d'un fonds artisanal, sans annonce", "Achat d'une clientèle civile", "Apport d'un fonds artisanal, sans annonce"];

    private static MarcheEcran[] Codes(MarcheEcran[] marches) => [.. marches.Select(Champ.AvecCodes)];

    /// <summary>Une personne inscrite, dans une liste : sa fonction, son nom, ses prénoms, tels que l'écrivain la retrouve.</summary>
    private static readonly Dictionary<string, string> Personne = new() { ["Fonction"] = "@fonction", ["Nom"] = "@nom", ["Prénoms"] = "@prenoms" };

    /// <summary>Les natures d'activité de RIG v2 (NATURE_ACTIVITE) : leur code est le début de l'option.</summary>
    private static readonly string[] _natures =
        ["04 — fabrication", "06 — réparation", "07 — transport", "08 — import-export", "09 — commerce de gros", "10 — commerce de détail en magasin", "16 — commerce de détail sur marché", "17 — commerce de détail sur Internet", "11 — profession libérale", "12 — services", "14 — bâtiment, travaux publics", "01 — travaux du bâtiment", "02 — travaux publics", "03 — extraction", "05 — montage", "13 — location de meublés", "15 — services aux entreprises", "20 — location de logements", "21 — location de terrains et autres biens immobiliers", "22 — promotion immobilière de bureaux", "23 — promotion immobilière de logements", "24 — promotion immobilière d'autres bâtiments", "25 — réalisation de programme de construction", "26 — support de patrimoine familial immobilier sans activité de location", "99 — autre"];

    private static readonly string[] _adresse = ["N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune"], _activite = ["Activité", "Code NAF", "Nature de l'activité"],
        _occupation = ["Occupation du local", "Domiciliataire", "SIREN du domiciliataire", "Date de domiciliation"];

    /// <summary>Ce qui peut changer à un établissement inscrit ; plusieurs changements du même tiennent sur sa ligne (« ENSE+NOCOM »).</summary>
    private static readonly GesteInscrit[] _gestesEtablissement =
    [
        .. new (string Libelle, string Code, string Genre, string[] Demande)[]
        {
            ("Transféré seul", "TSSM", "siège", [.. _adresse, .. _occupation]), ("Rue renommée par la commune", "RUE", "siège", _adresse),
            ("Activité ajoutée", "AACT", "principal", _activite), ("Activité supprimée", "SACT", "principal", _activite), ("Enseigne", "ENSE", "principal", ["Enseigne"]), ("Nom commercial", "NOCOM", "principal", ["Nom commercial"]),
            ("Nom commercial retiré", "SNCOM", "principal", []), ("Date de début d'activité", "MDDA", "principal", ["Date de début"]), ("Rue renommée par la commune", "RUE", "principal", _adresse), ("Transféré", "TETS", "principal", [.. _adresse, "NIC"]),
            ("Activité ajoutée", "AACTS", "secondaire", _activite), ("Activité supprimée", "SACT", "secondaire", _activite), ("Enseigne", "ENSE", "secondaire", ["Enseigne"]), ("Nom commercial", "NOCOM", "secondaire", ["Nom commercial"]),
            ("Nom commercial retiré", "SNCOM", "secondaire", []), ("Rue renommée par la commune", "RUE", "secondaire", _adresse), ("Transféré", "TETS", "secondaire", [.. _adresse, "NIC"]), ("Fermé", "FETS", "secondaire", []),
            ("Mis en location-gérance", "MLGE", "principal", []), ("Locataire-gérant changé", "MLOG", "principal", []), ("Transféré ici depuis un autre ressort", "TEPMH", "principal", [.. _adresse, "NIC"]),
            ("Mis en location-gérance", "MLGE", "secondaire", []), ("Locataire-gérant changé", "MLOG", "secondaire", []), ("Origine du fonds", "ORIG", "secondaire", ["Origine du fonds"]),
            // Une société immatriculée ici à titre secondaire (MB2) : son siège est dans un autre ressort, son principal peut être chez nous.
            ("Transféré", "TSSM", "siège hors ressort", [.. _adresse, "Greffe"]), ("Rue renommée par la commune", "RUEN", "siège hors ressort", _adresse),
            ("Activité modifiée", "AACT2", "principal d'une secondaire", _activite), ("Enseigne", "ENSE", "principal d'une secondaire", ["Enseigne"]), ("Nom commercial", "NOCOM", "principal d'une secondaire", ["Nom commercial"]),
            ("Rue renommée par la commune", "RUE", "principal d'une secondaire", _adresse), ("Transféré", "TETS", "principal d'une secondaire", [.. _adresse, "NIC"]), ("Mis en location-gérance", "MLGE", "principal d'une secondaire", []), ("Locataire-gérant changé", "MLOG", "principal d'une secondaire", []),
            // La notification d'un autre greffe (MY).
            ("Transféré dans un autre ressort", "TETSN", "principal", ["Greffe", "NIC"]),
        }
        // Le fonds change de mains (EcrivainModificationRcs.Fonds.cs) : son prix, son vendeur et ses dates se saisissent dans « Fonds repris » et « Précédent exploitant ».
        .Concat(new[] { "principal", "secondaire", "principal d'une secondaire" }.SelectMany(genre => new (string Libelle, string Code, string Genre, string[] Demande)[]
        {
            ("Fonds acheté par la société", "AFDC", genre, []), ("Fonds acheté par la société, qui en était locataire-gérante", "ACHA", genre, []), ("Pris en location-gérance", "RELG", genre, []),
            ("Repris après une location-gérance", "RALG", genre, []), ("Branche d'activité achetée", "ABDA", genre, ["Branche d'activité", "Début de la branche", "Déjà connu (oui ou non)"]),
        }))
        .Select(g => new GesteInscrit("etablissements", g.Libelle, new Dictionary<string, string> { ["Évènements"] = g.Code, ["Établissement"] = "@designation" }) { Cumule = "Évènements", Si = ["genre", g.Genre], Demande = g.Demande }),
        // Le fonds qu'un avis préalable (BOAP) a annoncé : l'agent le reprend, sans ressaisir son adresse ni son activité.
        .. new[] { ("Début d'activité dans ce fonds", "DAAC"), ("Établissement ouvert dans ce fonds", "OETSA") }.Select(g =>
            new GesteInscrit("etablissements", g.Item1, new Dictionary<string, string> { ["Évènements"] = g.Item2, ["Fonds annoncé"] = "@designation" }) { Si = ["genre", "fonds annoncé"], Demande = ["Salariés (oui ou non)"] }),
        new GesteInscrit("exterieures", "Fermé, sur la notification de ce greffe", new Dictionary<string, string> { ["Évènements"] = "FETSN", ["Greffe"] = "@greffe" }) { Demande = [] },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
