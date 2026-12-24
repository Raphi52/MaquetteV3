namespace RigV3Desktop.Pont.EcransGeneres;

// L'IMMATRICULATION D'UN AGENT COMMERCIAL (lot 3 du plan-9ec7f16d, 22/12/2026) : le processus IAC de RIG v2 (MODELE_PROCESSUS 1077, 37 étapes), au
// registre spécial des agents commerciaux. Les étapes saisies : 1GDMN1 et 1RAC (la demande, l'arrivée, le SIREN), 2RIPP_S (l'identité), ETB_PCPEC
// (l'adresse professionnelle APA), 2RPAC_3 (l'activité), 1CLIENTN (le client), 5RCR_1 et GNOVALID (la décision). Ce que la validation écrit :
// Serveur/Socle/EcransGeneres/EcrivainImmatriculation.AgentCommercial.cs ; les lignes : LecteurImmatriculation.cs (LecteurImmatriculationAgent).
//
// Les lignes sont une démonstration ANONYME (noms fictifs).
public sealed class DomaineAgentCommercial : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_IMMATAC", Titre = "Immatriculation d'un agent commercial", Sujet = "immatriculations d'agents commerciaux",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, un nom, un SIREN…",
            Criteres = ["N° de la demande", "Nom ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Valider la formalité",
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Immatriculé"),
                     new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            // Par lot, les demandes de l'INPI (422 des 422 IAC validées depuis 2025) : chaque ligne porte son numéro, l'écrivain prend sa saisie.
            RepriseParLigne = "Demande reçue › N° de la demande",
            Marches =
            [
                Marche("Demande reçue", "La formalité part d'une demande reçue : arrivée au guichet, ou venue du guichet unique (INPI) avec son numéro de liaison. Saisissez son numéro (D…) ; la demande doit être l'immatriculation d'un agent commercial (IAC) qui n'est ni validée, ni refusée, ni supprimée. Ce que l'INPI a envoyé remplit les étapes suivantes en quittant celle-ci, modifiable avant « Valider la formalité ». Sans numéro, c'est une formalité neuve du guichet : sa demande est créée à la validation, et la date d'arrivée est alors obligatoire. Elle ne peut pas être après le jour.", true,
                    "N° de la demande", Champ.Requis("Date d'arrivée")),
                Marche("Dossier RCS", "Le dossier naît de la formalité au registre spécial des agents commerciaux : type AC, numéro de gestion attribué à la validation. L'inscription vaut cinq ans. Le SIREN compte neuf chiffres et sa clé est contrôlée ; il peut être celui d'un commerçant du greffe, mais pas d'un agent commercial déjà inscrit. Vide, la date d'immatriculation est celle du jour. Un micro-entrepreneur paie sa formalité comme les autres.", true,
                    Champ.Requis("SIREN"), Champ.Date("Date d'immatriculation"), Champ.Date("Date d'effet du dossier"), Champ.Case("Micro-entrepreneur")),
                Marche("Agent commercial", "L'identité de l'agent commercial, sa naissance et son domicile, obligatoires (civilité MR ou MME). Moins de 18 ans ou plus de 90 ans est signalé. Il part au casier judiciaire.", true,
                    Champ.Requis("Civilité"), Champ.Requis("Nom"), Champ.Requis("Prénoms"), "Nom d'usage", Champ.Date("Date de naissance").Requis(),
                    Champ.Requis("Lieu de naissance"), "Département de naissance", "Pays de naissance", "Nationalité", Champ.Requis("Domicile — voie"),
                    Champ.Requis("Domicile — code postal"), Champ.Requis("Domicile — commune"), "Nom commercial",
                    Champ.Liste("Pièce d'identité", "CNI — carte nationale d'identité", "PSP — passeport", "TSE — titre de séjour", "TIE — titre étranger", "ATN — acte de naissance"),
                    Champ.Date("Date de la pièce"), "N° de la pièce", "Nom du père, s'il diffère", "Prénoms du père", "Nom de la mère", "Prénoms de la mère", "Prénom d'usage",
                    Champ.Case("Conjoint commun en biens informé"), Champ.Date("Attestation d'information du conjoint, date"), Champ.Case("Dépôt gratuit à l'INPI")),
                Marche("Établissement principal", "L'adresse de l'activité : vide, c'est le domicile. La date de début d'activité est obligatoire. Le NIC est celui que l'INSEE a donné à l'établissement, s'il est connu.", true,
                    "Mention avant la voie", "N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune", Champ.Date("Date de début d'activité").Requis(), Champ.Date("Date d'effet, si différente du début d'activité"), Champ.Case("Emploie des salariés"), Champ.Case("Fonds créé par l'agent"), "Enseigne", "NIC",
                    Champ.Liste("Statut du local", "R — au domicile du représentant", "P — provisoirement au domicile du représentant", "D — contrat de domiciliation",
                        "J — jouissance privative du local", "G — siège d'une société du même groupe", "E — ambulant, ressortissant de l'Union européenne"),
                    "Domiciliataire", "SIREN du domiciliataire", Champ.Date("Date de domiciliation")),
                Marche("Activité", "L'activité déclarée, telle qu'elle figurera sur l'extrait, et son code NAF.", true,
                    Champ.Zone("Activité déclarée").Requis(), Champ.Date("Date de début de l'activité déclarée"), "Code NAF", Champ.Zone("Activité de l'établissement, si différente"), Champ.Date("Date de début de cette activité"),
                    Champ.Liste("Nature de l'activité", "04 — fabrication", "06 — réparation", "07 — transport", "08 — import-export", "09 — commerce de gros",
                        "10 — commerce de détail en magasin", "16 — commerce de détail sur marché", "17 — commerce de détail sur Internet",
                        "11 — profession libérale", "12 — services", "14 — bâtiment, travaux publics", "01 — travaux du bâtiment", "02 — travaux publics",
                        "03 — extraction", "05 — montage", "13 — location de meublés", "15 — services aux entreprises", "20 — location de logements",
                        "21 — location de terrains et autres biens immobiliers", "22 — promotion immobilière de bureaux", "23 — promotion immobilière de logements",
                        "24 — promotion immobilière d'autres bâtiments", "25 — réalisation de programme de construction",
                        "26 — support de patrimoine familial immobilier sans activité de location", "99 — autre"),
                    Champ.Case("Activité ambulante"), Champ.ListeEditable("Observations au registre", "Mention", "Texte", "Diffusée sur l'extrait (oui ou non)")),
                // RCSIAC1 « Facturation sur l'immatriculation d'un agent commercial » : FacturationV2.cs.
                Marche("Facturation", "Le client à facturer est obligatoire (l'étape « Sélection du client » de RIG v2) : son abrégé. Articles : « Vérifier » les calcule comme RIG v2 (l'immatriculation d'un agent commercial, cinq extraits, l'affranchissement ; les frais d'une réclamation) et les pose ici, modifiables avant « Créer ». Encaissement : le mode, le montant (vide : le total), le titre, la banque, le payeur.", true,
                    Champ.Requis("Client à facturer"), "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"),
                    "N° de titre", "Banque", "Payeur"),
                Marche("Éditions", "À la validation, la formalité met dans la file des éditions de RIG v2 : la lettre d'envoi de la formalité, la facture et l'extrait d'immatriculation (quatre exemplaires). Cochez « Sans … » pour en retirer une. Un agent commercial n'a pas d'annonce BODACC.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans Kbis")),
                Marche("Réclamation ou refus", "Décision vide : la formalité est validée. « Réclamer », « Mettre en attente » ou « Refuser » : le motif (code des motifs RCS du greffe, son texte d'office, le montant manquant d'un « 9PAY ») est obligatoire, la formalité n'est pas enregistrée ; la demande passe en réclamation, en attente ou refusée avec sa lettre. Un refus est facturé au client (la décision de refus, et les frais de la réclamation qui l'a précédé) et part en recommandé avec accusé de réception ; sa lettre dit pourquoi : « Réclamation non régularisée » après une réclamation, « Non-conformité » pour un refus direct, ou « Demande du client ». Une demande en réclamation ou en attente se valide, ou se refuse, avec la date de réception de la réponse ; sa validation facture aussi les frais de la réclamation.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), "Date de réception",
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client")),
            ],
            Lignes =
            [
                Ligne("Demande D2635700001", "Demande D2635700001 · arrivée au guichet", "Guichet", "AFaire"),
                Ligne("Nora Vallier J00262010101", "Guichet unique · liasse reçue de l'INPI", "Guichet unique (INPI)", "AFaire"),
                Ligne("Bruno Castel J00262010102", "Guichet unique · en réclamation", "Guichet unique (INPI)", "EnAttente", 0, 7),
                Ligne("DELMAS Claire", "Dossier 2026 AC 0012 · immatriculé le 12/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2, 3, 4, 5),
                Ligne("ROUX Marc", "Dossier 2026 AC 0013 · immatriculé le 13/03/2026", "Guichet", "Validee", 0, 1, 2, 3, 4, 5),
                Ligne("Lucie Ferrand J00262010103", "Guichet unique · refusée", "Guichet unique (INPI)", "Rejetee", 0, 7),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
