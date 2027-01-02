namespace RigV3Desktop.Pont.EcransGeneres;

// LA MODIFICATION D'UN COMMERÇANT OU D'UN AGENT COMMERCIAL (lot 4 du plan-30d57fd7, 26/12/2026) : les processus MA1 et MAC du moteur VB6 de RIG v2. Le geste est celui de
// « Modification d'une société » (Serveur/Socle/EcransGeneres/EcrivainModificationRcs.cs et .Commercant.cs) : les champs communs portent les mêmes noms, au mot près.
//
// Les lignes sont une démonstration ANONYME (noms fictifs).
public sealed class DomaineModifications : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_MA1", Titre = "Modification d'un commerçant", Sujet = "modifications de commerçants",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, un nom, un SIREN…",
            Criteres = ["N° de la demande", "Nom ou SIREN", "Origine : guichet, guichet unique (INPI)"],
            Valider = "Valider la modification",
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Modifiée"),
                     new EtatEcran("EnAttente", "Réclamation", "en-attente"), new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Guichet", "Guichet unique (INPI)"],
            ChampsParLigne = ["Demande reçue › N° de la demande", "Demande reçue › Date d'arrivée"],
            Marches = [.. ((MarcheEcran[])[
                Marche("Demande reçue", "La demande de modification à traiter : son numéro, ou ouvrez-la dans la liste ci-dessous.", true,
                    Champ.Requis("N° de la demande"), Champ.Date("Date d'arrivée")),
                Marche("Dossier RCS", "Laissez vide : c'est le dossier de la demande.", false, "Numéro de gestion"),
                Marche("Évènements", "La date à laquelle la modification prend effet. Dites ensuite ce qui change, dans « Commerçant » ou dans « Établissements ».", true,
                    Champ.Date("Date d'effet").Requis()),
                // DOMI, RUEPP, NUSA, NOPA, COLL, CTEM : la personne elle-même (rcs.DossierPhysique).
                Marche("Commerçant", "Ne remplissez que ce qui change : son nouveau domicile, son nom, son conjoint collaborateur, ou l'arrêt temporaire de son activité. Un « - » retire le nom d'usage.", false,
                    Champ.Texte("N° de voie") with { Inscrits = [GesteInscrit.Montre("commercant")] }, "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune", "Pays", "Avant la voie (lieu-dit, bâtiment)", Champ.Case("Par décision municipale (RUEPP)"),
                    "Nouveau nom d'usage", "Nouveau nom de naissance",
                    Champ.Liste("Conjoint collaborateur", "Ajout", "Suppression", "Modification"), "Conjoint — civilité", "Conjoint — nom", "Conjoint — prénoms",
                    Champ.Case("Cessation temporaire d'activité (CTEM)")),
                Marche("Établissements", "Dites ce qui change pour son établissement, ou ajoutez celui qui ouvre. Un « - » retire une enseigne ou un nom de domaine.", false,
                    Champ.ListeEditable("Établissements modifiés", "Évènements", "Établissement", "Activité", "Code NAF", "Nature de l'activité", "Activité ambulante (oui ou non)", "Même activité que le dossier (oui ou non)", "Enseigne", "Nom commercial", "Nom de domaine", "Date de début", "NIC", "N° de voie", "Type de voie", "Voie",
                        "Complément d'adresse", "Code postal", "Commune", "Avant la voie (lieu-dit, bâtiment)", "Occupation du local", "Domiciliataire", "SIREN du domiciliataire", "Greffe du domiciliataire", "Date de domiciliation", "Origine du fonds",
                        "Salariés (oui ou non)", "Devenir s'il ferme", "Précision du devenir", "Fin d'emploi des salariés", "Fonds annoncé", "Branche d'activité", "Début de la branche", "Déjà connu (oui ou non)") with { Inscrits = _gestes, Ajouter = "Ajouter un établissement qui ouvre", LigneNeuve = new Dictionary<string, string> { ["Évènements"] = "OETSC" },
                            ColonnesEnPlus = ["Activité ambulante (oui ou non)", "Même activité que le dossier (oui ou non)", "Occupation du local", "Domiciliataire", "SIREN du domiciliataire", "Greffe du domiciliataire", "Date de domiciliation", "Avant la voie (lieu-dit, bâtiment)", "Précision du devenir", "Fin d'emploi des salariés", "Fonds annoncé", "Branche d'activité", "Début de la branche", "Déjà connu (oui ou non)"] }),
                .. DomaineFormalites.FondsRepris(DomaineFormalites.OriginesModification),
                Marche("Autres évènements", "Une mention d'office rapportée, une reprise d'activité ; ou la date et le texte propres à un évènement saisi plus haut.", false,
                    Champ.ListeEditable("Autres évènements", "Évènement", "Date d'effet", "Texte de la mention", "Diffusée sur l'extrait (oui ou non)", "Diffusée dans l'historique (oui ou non)"),
                    Champ.ListeEditable("Observations au registre", "Mention", "Texte", "Diffusée sur l'extrait (oui ou non)")),
                Marche("Actes déposés", "Les pièces déposées avec la modification : rarement pour un commerçant.", false,
                    Champ.ListeEditable("Actes déposés", "Pièce", "Date de l'acte", "Intitulé", "Nature", "Forme"), Champ.Case("Sans dépôt d'actes")),
                // Un micro-entrepreneur ne paie pas : le client n'est demandé que s'il y a une facture (ArticlesCommercant).
                Marche("Facturation", "Le client facturé. Un micro-entrepreneur ne paie pas : laissez vide. Sans mode de paiement, la facture reste due.", false,
                    "Client à facturer", "Client d'expédition", Champ.Zone("Articles"), "Mode de paiement", Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
                Marche("Éditions", "Tout est imprimé et publié comme dans RIG v2, sauf ce que vous cochez.", false,
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans facture"), Champ.Case("Sans Kbis"), Champ.Case("Sans certificat de dépôt"), Champ.Case("Sans annonce BODACC")),
                Marche("Passage CFE", "Seulement pour une demande déposée au guichet du greffe.", false,
                    Champ.Liste("Centre de formalités", "Greffe", "Chambre de commerce", "Chambre des métiers"),
                    Champ.Liste("Type de liasse", "P2 — modification d'une personne physique", "P2pl — modification d'une profession libérale", "AC2 — modification d'un agent commercial"),
                    Champ.Case("Passage direct (article 3)"), Champ.Case("Sans transmission EDI"),
                    Champ.Liste("Signataire", "Représentant légal", "Le mandataire", "Autre signataire"), "Nom du signataire", "Lieu de signature",
                    Champ.Liste("Correspondance", "Siège", "Premier dirigeant", "Le mandataire")),
                Marche("Réclamation ou refus", "Laissez vide pour valider la modification. Sinon, la décision et son motif.", false,
                    Champ.Liste("Décision", "Réclamer", "Mettre en attente", "Refuser"), "Code du motif", Champ.Zone("Motif"), Champ.Montant("Montant manquant"), Champ.Date("Date de réception"),
                    Champ.Liste("Lettre de refus", "Réclamation non régularisée", "Non-conformité", "Demande du client"), Champ.Case("Copie de la lettre au CFE")),
            ]).Select(Champ.AvecCodes)],
            Lignes =
            [
                Ligne("MARTIN Lucie", "Demande D2633900001 · reçue le 10/03/2026", "Guichet", "AFaire"),
                Ligne("DURAND Paul", "Demande D2633900002 · dossier 2019 A 00201 · reçue le 11/03/2026", "Guichet unique (INPI)", "EnCours", 0, 1),
                Ligne("LEROUX Anne", "Demande D2633900006 · dossier 2023 A 00601 · reçue le 11/03/2026", "Guichet", "AFaire"),
                Ligne("PETIT Nadia", "Demande D2633900003 · dossier 2020 A 00301 · modifiée le 12/03/2026", "Guichet unique (INPI)", "Validee", 0, 1, 2),
                Ligne("ROUX Karim", "Demande D2633900004 · dossier 2021 A 00401 · en réclamation", "Guichet unique (INPI)", "EnAttente", 0, 12),
                Ligne("FABRE Inès", "Demande D2633900005 · dossier 2022 AC 00501 · refusée le 13/03/2026", "Guichet", "Rejetee", 0, 12),
            ],
        },
    ];

    private static readonly string[] _adresse = ["N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune"], _activite = ["Activité", "Code NAF", "Nature de l'activité"];

    /// <summary>Ce qui peut changer à l'établissement d'un commerçant ; plusieurs changements du même tiennent sur sa ligne (« AACT+NODET »).</summary>
    private static readonly GesteInscrit[] _gestes =
    [
        .. new (string Libelle, string Code, string Genre, string[] Demande)[]
        {
            ("Transféré", "TSPP", "principal", [.. _adresse, "NIC"]), ("Activité ajoutée", "AACT", "principal", _activite), ("Activité supprimée", "SACT", "principal", _activite), ("Nom commercial", "NOCOP", "principal", ["Nom commercial"]),
            ("Nom commercial retiré", "SNCOP", "principal", []), ("Enseigne", "ENSE", "principal", ["Enseigne"]), ("Nom de domaine", "NODET", "principal", ["Nom de domaine"]), ("Date de début d'activité", "MDDA", "principal", ["Date de début"]),
            ("Rue renommée par la commune", "RUE", "principal", _adresse),
            ("Fonds acheté", "AFDC", "principal", []), ("Fonds acheté par son locataire-gérant", "ACHA", "principal", []), ("Pris en location-gérance", "RELG", "principal", []), ("Repris après une location-gérance", "RALG", "principal", []),
            ("Branche d'activité achetée", "ABDA", "principal", ["Branche d'activité", "Début de la branche", "Déjà connu (oui ou non)"]),
            ("Activité ajoutée", "AACTS", "secondaire", _activite), ("Transféré", "TETS", "secondaire", [.. _adresse, "NIC"]), ("Rue renommée par la commune", "RUE", "secondaire", _adresse), ("Fermé", "FETS", "secondaire", []),
        }.Select(g => new GesteInscrit("etablissements", g.Libelle, new Dictionary<string, string> { ["Évènements"] = g.Code, ["Établissement"] = "@designation" }) { Cumule = "Évènements", Si = ["genre", g.Genre], Demande = g.Demande }),
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) => new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) => new(nom, precisions, groupe, etat, faites);
}
