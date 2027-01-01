// LE SUJET D'UN TITRE, ET SON DESSIN (conv-3290). Une vue ne choisit pas son image : elle donne son titre (Vignette.tsx), et le mot
// nomme ici rend l'objet de wwwroot/objets/ qui le montre. Le meme sujet porte donc le meme dessin dans toute l'application.
// Vignette.test.tsx refuse un titre sans sujet connu : on ajoute alors son mot a la ligne de son objet.

import { normaliser } from '../format'

/** Du plus precis au plus general : le premier mot trouve donne l'objet. Sans accent, en minuscules. */
const SUJETS: ReadonlyArray<readonly [RegExp, string]> = [
  // --- Ce qui l'emporte sur les autres mots du titre : une suppression, une alerte, un historique
  [/supprim|suppression|annul|ecarter|radi(ation|er)|cessation|dissolution|perdu|perte\b/, 'corbeille'],
  [/injonctions? de payer|impaye/, 'injonctions'],
  [/erreur|anomalie|conflit|divergence|en rejet|rejete|\brejet|refus|incident|signaler|signalement|malgre|contestation|reclamation/, 'alerte'],
  [/historique|version|evenement|dernier|chronolog|ancien(ne)? touche|fiches? precedente|a change/, 'versions'],
  [/^parametr/, 'reglages'],
  [/etapes?\b(?! de recherche)|premiers pas|avancement|nouveautes?/, 'etapes'],

  // --- Le judiciaire
  [/ordonnance|signature|\bsigner|signataire|paraphe/, 'ordonnances'],
  [/procedures? collectives?|\bpc\b|proc\. collective|liquidat|prevention|mandataire/, 'procedures-collectives'],
  [/huissier|avocat|\bjuges?\b|magistrat|greffier|parquet|expert|notaire|toque/, 'juge'],
  [/convocation|convoquer|alerte|relance|rappel|injonction|enjoindre/, 'convocation'],
  [/delibere|decision|jugement|minute|sanction|condamnation|interdi/, 'decisions'],
  [/tribunal|chambre|cabinet|ressort|juridiction|entite judiciaire/, 'tribunal'],
  [/acteur/, 'identite'],
  [/audience|composition|\broles?\b|enrolement|requete|saisine|contentieux/, 'audiences'],
  [/affaire|instance|judiciaire|instruction|mesure|procedure|motif|litige|depens\b/, 'affaires'],

  // --- L'argent
  [/coffre/, 'coffre'],
  [/caisse|encaiss|paiement|payeur|payer|cheque|\blc\b|remboursement|acompte|consign|tresor|monnaie|virement|trop-percu|solder/, 'monnaie'],
  [/banque|bancaire|\brib\b|provision/, 'coffre'],
  [/compta|\btva\b|ecriture|creance|solde|montant|credit|balance|journal (de|des)|journaux|cout\b|calcul|charges?\b|ventil|rapprochement|pointage|releve/, 'comptabilite'],
  [/factur|tarif|articles?\b|taxe|frais|emolument|\bprix|remise en|expresso|gestion commerciale|\bavoir\b|vente/, 'injonctions'],
  [/statistique|repartition|parts?\b|indicateur/, 'repartition'],
  [/comptes? annuels?|bilan|exercice|chiffre|capital|evolution|\bca\b|\bdca\b|financ|fiben|profit/, 'dca'],
  [/compte windows|session|login|connecte/, 'cle'],
  [/\bcomptes?\b|depense/, 'comptabilite'],

  // --- Ce qui se tape, s'imprime, s'envoie
  [/modele|redige|redaction|gabarit/, 'modele'],
  [/etiquette|libelle|categorie|\btypes?\b|\bcodes?\b|bareme|caracter|classement/, 'champ'],
  [/imprim|impression|\bedition|reedition|\bediter|\bediteur|bordereau|\blots?\b|\btout le lot/, 'imprimante'],
  [/scan|numeris|dematerialis|demat\b|vidiged|\bged\b/, 'scanner'],
  [/telephone|contact|\bappel telephon/, 'telephone'],
  [/adresse|coordonnees|domicil/, 'adresse'],
  [/messagerie|conversation|\bfil\b|reponse|repondre|communication|invitation|commentaire|declarant|question|pourquoi/, 'bulles'],
  [/recommande|lrar|courrier|lettre|courriel|e-?mail|enveloppe|\bplis?\b|expediteur|renvoi|envoi|envoyer|\btransmettre\b|message|notification|retours?\b|destinataire|requisition/, 'lettre'],
  [/registres et parutions/, 'fichier'],
  [/bodacc|parution|publi|annonce|actualite|\bavis\b|journal|journalier|diffusion/, 'actualites'],
  [/\bjoint|piece/, 'trombone'],
  [/copies?\b/, 'pdf'],
  [/\bpdf\b|\bimage\b|apercu|document/, 'pdf'],

  // --- Les personnes
  [/beneficiaire|associe|filiale|\bdbe\b|\brbe\b|organe|groupe/, 'dbe'],
  [/agent commercial|contrat|convention|mandat|partenaire|cession/, 'accord'],
  [/conjoint|mineur|famil|filiation|naissance|heritier|indivi/, 'famille'],
  [/\bagents\b/, 'equipe'],
  [/commercant|fonds|enseigne|boutique|activite/, 'boutique'],
  [/personne|exploitant|dirigeant|representant|debiteur|creancier|identite|identification|etat civil|demandeur|defendeur|intervenant|proprietaire|gerant|requerant|profil/, 'identite'],
  [/client|fournisseur|tiers|parties\b|partie\b|membre|equipe|utilisateur|collegue|administration/, 'equipe'],

  // --- Le registre
  [/surveill|observation|visibilite|voit|voir\b|visualis|vigilance|consultation/, 'surveillances'],
  [/cloture|desactiv|fermeture|verrou|detenteur|retention|sommeil/, 'collegues'],
  [/certificat|endettement|kbis|extrait|diplome|autoris|attestation|justificat|licence/, 'certificat'],
  [/garantie|nantissement|nanti|privilege|surete|gage|warrant|bateau|navire|liee?s?\b|lier\b|lien/, 'chaine'],
  [/inscription|mention/, 'finale'],
  [/\bregistre|\blivres?\b/, 'registre'],
  [/archiv|historisation|stock|casier/, 'archives'],
  [/transf(er|ert)|passage|echange|propagation|integration|\bflux\b|redirig|import|rapprocher|synchro|fusion|doublon|deplacer/, 'echange'],
  [/fichier|referentiel|catalogue|classeur|\bbases?\b/, 'fichier'],
  [/depot|deposee?s?\b|\bactes?\b|statuts|\brecue?s?\b|reception|recues\b|\bdas\b/, 'das'],
  [/entreprise|societe|etablissement|siege|denomination|forme juridique|immatricul|patrimoine|\bbiens?\b|elements? actifs?/, 'siege'],
  [/greffes?\b/, 'tribunal'],
  [/dossier|bienvenue|objet/, 'dossiers-rcs'],

  // --- Le temps
  [/\bdates?\b|calendrier|\bjours?\b|journees?|periode|periodique|annee|mois\b|echeance|planning|agenda|a venir|prochain/, 'calendrier'],
  [/en retard|delai|duree|attente|en cours|differe|bientot|urgent|depuis|suspendu/, 'delais'],

  // --- Le travail
  [/securite|protection|confidential|protege|valid(ation|er)|controle|verifi|coherence|conforme/, 'bouclier'],
  [/droit|acces|secret/, 'cle'],
  [/parametr|reglage|configur|options?\b|\bmodes?\b|automatis|generation|traiter|traitement|trait\.|execution|modalite/, 'reglages'],
  [/outil|gestes?\b|raccourci|touche|clavier|actions?\b|utilisation/, 'outils'],
  [/filtre|critere|selection|\btri\b/, 'filtre'],
  [/recherche|resultat|chercher|trouve|introuvable|analyse|examen|diligence/, 'loupe'],
  [/saisi|corriger|correction|modif|modifier|formulaire|complement|abaissement/, 'crayon'],
  [/note|remarque|memo|texte/, 'note'],
  [/etats?\b|suivis?\b|suivre|canal|supervision|serveur|\bpostes?\b|synthese|diagnostic|jarvitel|statut/, 'suivis'],
  [/enregistre|enregistrement|declar|visa/, 'tampon'],
  [/internet|web|portail|\bsites?\b|domaine|en ligne/, 'internet'],
  [/formalite|demande|commande|confirm|recapitul|regularis/, 'formalites'],
  [/tache|faire|preparer|\bfait|termine|reste|cochee?s?/, 'taches'],
  [/idee|conseil|astuce|aide|propose|a savoir|essentiel/, 'ampoule'],
  [/favori|mien|a moi/, 'favoris'],
  [/arrivee|boite|bannette|\bfile\b/, 'arrivees'],
  [/theme|couleur|apparence|affiche/, 'palette'],
  [/performance|vitesse|taux|priorite|niveau/, 'performance'],
  [/listes?\b|lignes?|menu|pagination|contenu|disposition|supplement|divers|toutes?|\btous\b|autres?\b|ensemble|general/, 'liste'],
  [/donnee|information|infos?\b|precision|detail|description|numero|renseignement/, 'feuille'],
]

/** Les objets que les titres montrent : dessins.test.tsx exige leur image dans chaque jeu. */
export const OBJETS_SUJETS: readonly string[] = [...new Set(SUJETS.map(([, objet]) => objet))]

/** L'objet du sujet nomme dans un titre ; aucun sujet connu, rien. */
export function objetDe(titre: string): string | undefined {
  const mots = normaliser(titre).replace(/’/g, "'")
  return SUJETS.find(([sujet]) => sujet.test(mots))?.[1]
}
