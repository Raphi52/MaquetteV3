// LES TEXTES LUS À L'ÉCRAN GARDENT LEURS ACCENTS : ce fichier trouve ceux qui les ont perdus, dans web/src (texte des composants,
// title, aria-label, placeholder, libellés) et dans les textes que le C# envoie à la page (Pont, Serveur/Socle).
//
// Deux règles. Un mot de « JamaisSansAccent » n'est français sous aucune de ses formes sans accent : il est faux partout. Un mot qui
// existe aussi sans accent (valide, refuse, a, des) n'est faux que dans une tournure : « est valide » reste juste, « a été refuse »,
// « Aller a une demande » ne le sont pas.
//
// Ne sont pas des textes, donc ignorés : commentaires, SQL, noms de colonnes, codes de RIG v2, clés de tri, de filtre et de reprise,
// classes CSS, identifiants (un mot seul en minuscules ou en capitales, ou qui porte « _ »).
import { readFileSync, readdirSync } from 'node:fs'
import { join, relative } from 'node:path'
import { parseSync } from 'vite'

/** Formes sans accent qui ne sont jamais un mot français juste : « Creation », « Depot », « Validee »… */
const JamaisSansAccent = new Set(`
etat detenu
entree

depassent acceptes abrege echap numerises comptabilite

repondu repondue

credit credits dematerialise dematerialises dematerialisee dematerialisees numeriser role roles
affectes ajoutes complete completes dela demat demarre depliez enregistres entraine etes generes idee idees impaye impayes imprimes
numerise prononces qualifies ramene recente recentes rejetes renseignes retires tache taches utilises verrouilles

cree depose deposent genere reserve reclame reclament repond repondent regle reglent rejete repete prefere revele libere
declare declarent declenche delivre detecte detache determine developpe echoue edite elimine execute protege reglemente
selectionne verifie verifient integre ecarte evite mere pese peuplee decoche procede prevoit previent
abime abregee abreges acces accordee accordeon accreditation accredite acquereur acquereurs achevee acquittee acquittees activee
activees activite activites actualite actualites adaptee adressee adressees affectee affectees affichee affichees agree ajoutee
ajoutees aleatoire alertees alignes alinea allumee alteree ambigue ambiguite analysee ancree annee annees annexee annoncee annulee
annulees anterieur anterieure anterieures anterieurs aout apercu apercus apparait apparaitre appelee appelees appliquee appliquees
apportees approuvee apres archivee archivees arret arretee arreter arretes arriere arrivee arrivees assemblee assemblees
assermente associee associes attachee attribuee attribues aupres aussitot autorisee autorisees autorite avancee avalee averee
bareme basculee batiment benefice benefices beneficiaire beneficiaires beta bibliotheque bientot bloquee bloquees boite booleen
bornee bornes branchee branchees cachetee cachetees cachee cachees caducite cafe caledonie caractere caracteres caracteristiques
categorie categories cedant cede centieme centralisee centree centrees certifiee certifiees cessee cesure chaine chaines changee
changees chargee chargees cheque cheques cherchee cherchees chiffree chiffrees cinquieme citee citees civilite civilites clarte
classee classees cle cledemande clemence clientele cloture cloturee cloturees cloturer clotures cochee cochees codee coherence
coherent collee collees collegial collegue collegues colore comite commandee commandees commencant commencee commencees commentee
commercant commercants communaute comparee comparees compatibilite competent compilee compilees complement complementaire
complementaires complements completee completees completent completer completes composee comptabilisee comptabilisees comptee
concatenation concernee concernes confidentialite confidentialites confiee confiees configuree confirmee confirmees conformite
connait connaitre consecutifs conseille consequence consequences conservee considere consomme consommee constatee constatees
consultee consultees contestee contestees continuite contrepassee controlee controlees controler controles controle convoquee
convoquees cooperative coordonnees copiee copiees coproprietaire coproprietaires copropriete corrigee corrigees coulee coupee
cout creait crean creance creances creancier creanciers createur createurs creation creations crediteur creditrice creee creees
creer creera crees critere criteres croisee croisees cumule datee datees debat debats debit debite debiteur debiteurs debitrice
debitrices debits debordement debours debut debuts decalage decalee decede decedee decembre deces decidee decidees decider decidera
decimal decimale decimales decimaux decision decisions declarant declaration declarations declaree declarees declarer
declenche declencher declencheur declencheurs decochee decochees decocher decode decodee decomposee decomposer decomposition
decompte decomptes deconsignations deconsigner decoratif decoupage decoupee decouper decouverte decouvre decret decrets decrit
decrite decrits decroissant decroissante dedie dediee dedoublonnage dedoublonner deductible deduction deduire deduit deduite
defaire defait defaite defaut defauts defavorable defenderesse defendeur defendeurs deficitaire defilement defiler defini definie
definir definitif definition definitive degre deja delai delais delegation delegue deliberation delibere deliberee deliberees
delivrable delivrance delivree delivrer demandee demandees demarrage demarree demarrer dematerialisation dematerialisee
dematerialises demenagement demonstration denomination denominations depart departagent departement departements departs depasse
depassee depassement depasser dependance dependant dependre deplacee deplacement deplacer depliee depliees deplier deployee
deposant deposee deposees deposer deposes depositaire depot depots derniere dernieres derogation derogatoire deroulante derriere
desactivation desactivee desactivees desactiver deserialiser designation designee designer desistement desormais
dessaisissements dessinee destinee destinees detachee detachees detachement detacher detail detaillee details detectee
detecteur detection detention detentions determinee detournee detruire detruite deuxieme developpe developpement developpeur
devolution differee differees difference differences different differente differentes differents differer disparait disparaitre
dispensee disponibilite disponibilites dissociee dixieme domiciliee donnee donnees doree doublee doublees dupliquee duree durees
ecart ecartee ecartees ecarter ecarts echange echangees echanges echantillon echappee echeance echec echecs echelle echoue
echouer echu echue echues eclair ecluse economique economiques ecoule ecoute ecouteur ecran ecrans ecrasement ecraser ecrira ecrire
ecris ecrit ecrite ecrites ecrits ecriture ecritures ecrivain ecrivains edite editee editees editer editeur edition editions effacee
effacees egal egale egales egalite egard egaux eglise elargi elargie elargissement election electronique electroniquement
electroniques element elements eligible emet emetteur emetteurs emettre emettrice emis emise emises emission emolument emoluments
empeche empechent employe encaissee encaissees enchainement enchainer encodee enleve enregistree enregistrees enrole enrolee
enrolees enrolement enrolements enroler entete entiere entierement entieres entite entites entrainement enumeration envoyee
envoyees envoye envoyes epais epreuve epure equilibrage equipe equivalent erronee especes essayee etablie etablissement
etablissements etage etaient etait etalonne etape etapes etat etats ete eteindre eteint eteinte eteintes eteints etendre etendue
etiquetees etiqueter etiquette etiquettes etiree etoile etoiles etranger etrangere etrangeres etre etroit etroite etude etudier
europeen europeenne europeennes europeens evaluee evenement evenements eviter evolution evolutions examinee examinees execute
executee executer execution executions executoire executoires exercee exigee exigees exigibilite exoneres expediteur expedition
expeditions expiree expirees expliquee exportee exterieur exterieure exterieures exterieurs fabriquee facon factorisee facturee
facturees falsifie fantome feminin fenetre fenetres fermee fermees fete fevrier fiabilite figee figees filtree filtrees financiere
financieres fixee fleche fleches fonciere forcee formalite formalites formatee formee formees fraicheur francais francaise frequent
frequente frequentes frequents freres frontiere fusionnee fusionnees gardee gardees gene general generale generales generateur
generation generations generaux generee generees generer generique geometrie gerance gerant gerante gerants geree gerer grace
gravite greve grevee grisee grisees groupee groupees guidee habilite heritees heritier hierarchique horodate hote hypotheque
hypotheques hypothese icone icones identifiee identite identites ieme ignoree ignorees illimite imbriquee immatriculee immediat
immediate immediates immobiliere impayee impayees impecuniosite imperatif implemente importee importees imposee impot impots
imprevue imprimee imprimees inachevee inadapte inapercu inchangee inchangees incoherence incoherences incoherent incoherente
incoherentes incompatibilite incompetence indefini indefiniment independamment independant independante indetermine indeterminee
indiquee indiquees indisponibilite inferieur inhibee insaisissabilite insecable insecables inseree inserer insolvabilite installee
installees integralement integration integre integree integrees integrer integrite interesse interet interets intermediaire
intermediaires interpretation interprete interrogee intitulee inutilise inventee inventees inversee inversees isolee isometrique
jouee jouees journalisee journee journees jugee jugees lachee lacher laissee laissees lancee lancees laterale legal legale
legalement legales legaux leger legislation legitimes levee levees libelle libellee libelles liberal liberale liberation
liberatoire liberee liberees liberer liberes liberte liee liees lignee limitee limitees liquidee lisere listee listees litteral
litterale livree livrees localite localites lumiere maitre majorite maniere manquee manquees marquee marquees masquee masquees
materiel materielle matiere matieres medaillon mediane melangent melee meme memes memoire menee mentionnee mentionnees mesuree
mesurees metal metaux methode methodes metier metiers metropole migree millesime millesimes mobilieres modalite modalites modele
modeles modifiee modifiees moitie montree montrees mosaique nait naitre nationalite nationalites neant necessaire necessaires nee
nees negatif negatifs negative negoce nettoyee nettoyees neutralisee nommee nommees nommement normalisee normalisees notarie notee
notees notifiee numero numeros numerique numeriques numerisable numerisables numerisation numerisee numerisees numeriser
numerotation numerotee numeroter occultee occultes occupee occupees ocerisation ocerisee opacite operateur operation operations
opposabilite opposee otee oter oubliee parait paraitrait parallele parametrable parametrage parametrages parametre parametree
parametrer parametres parentheses parite partagee partagees particuliere particulieres passagere passee passees
patisserie payee payees peche penale pentecote percu percue percus pere peremption perime perimee perimees perimetre periode
periodes periodique periodiques peripheriques perpetuel phonetique piece pieces piegee pivotee placee placees plafonnee plafonnees
planete planifiee plutot poignee pointee pointees pointilles polynesie ponderee portee portees posee posees possede postee
posterieur posterieure posterieures posterieurs poussiere prealable prealables precedants precede precedee precedent precedente
precedentes precedents preceder precis precise precisee preciser precision precisions prefere preference preferences prefixe
prefixee prefixes prejudices prelevement prematuree premiere premieres prenom prenoms preparation preparations preparatoire
prepare preparee preparees preparer preposition prerempli preremplie preremplir preremplissage preselectionne presence presences
present presentation presente presentee presenter presentes presents preside presidence president presidente presidentielle
presidentielles pressee pret prete preter pretes prets prevenir prevention preventions prevenu previent previsionnel prevoit prevu
prevue prevues prevus priorite privee privilege privileges privilegie probleme problemes procede proceder procedure procedures
proces prononcee prononcees proposee proposees proprietaire propriete proprietes prorogee protegee protet prouvee proxenetisme
proximite publicite publicites publiee publiees purgee qualifiee qualifiees qualite quantieme quantite quantites quittee radiee
radiees rafraichir ramenes rangee rangees rapportee rapprochee ratee ratees rattachee rattachees rattrapee rattrapees reactivation
reactiver realisation reattribue recalculee recalculees recapitulatif recapitulatifs recemment recepisse reception receptionnee
receptionner receptions rechargee reclamation reclamations reclamee reclamees reclamer reclassee recochee recommandee recommandees
reconnait reconnaitre reconstitue recontroler recopiee recopiees recreent recreer recrit recu recue recues recuperation recupere
recuperee recuperer recus redaction redeclare redemandee redemarrage redemarrer redigee redigees rediger redirigee reduction
reduire reduit reduite reduites reduits reecrire reecrit reecrite reecrites reecriture reedite reeditee reeditees reediter
reedition reeditions reel reelle reellement reelles reels reemission reenregistre reessaie reessayer refere reference referencee
referencer references referent referentiel referentiels referes refermee reflechit reflexion refusee refusees regeneration
regenere regenerer regime regimes region regions reglable reglage reglages reglee reglees reglement reglementee reglementees
reglements reglent regler regles regroupee regroupees regul regularisation regularisations regularisee regularisees regulariser
regulier reguliere regulieres reimmatricules reimpression reimprimer reinitialiser reintegre reintegrer rejetee rejetees
rejouee rejouees relachee relancee relancees releve relevee relevees releves reliee reliees remontee remplacee remplacees
renommee renommees renouvelee renseignee renseignees renumerotation renumerote renumerotee renumeroter renvoyee renvoyees
reouverture reouvrir repandu reparation reparties repartition reperage reperages repere reperees reperes repertoire repertoires
repertoriee repertorier repertories repetable repete repetee repetees repetition repliee repliees repointee reponse reponses
reportee reportees reposee reposees representant representants representation representee republique requerant requete requetes
requisition requisitions reseau reservation reservee reservees reserver residence resident resiliation resolu resolue resolus
resolution resolutions resolutoire resout responsabilite resserree restauree restaurees restee restees restitue resultat
resultats retabli retablie retablies retablir retablissement retablit retention retiree retirees retouchee retrouvee retrouvees
reuni reunie reunies reunion reunir reunis reunit reussi reussie reussies reussis reussite reutilisable reutiliser revalidee
reveil reveillee reveiller revelable revelee reverifie revetu revetue rognee saisonniere salarie sauvee sauvegardee scannee
scannees scellee scelles scenario schema schemas seance securise securite sedentaire sejour selecteur selectif selection
selectionnee selectionnees selectionner seminaire separait separateur separateurs separee separees separement separer sequence
sequences sequenceur serialisation serialisee serialiser serialiseur serie series serree serrees severe siecle siege sieges
signalee signalees signee signees signifiee simplifiee simulee simulees simultanee simultanees societe societes soiree soldee
soldees sovietique speciale speciales specialise speciaux specifique specifiques structuree subroge succes suffixee suggere
superieur superieure suppleant supplementaire supplementaires supplements supposee supprimee supprimees surete suretes surveillee
surveillees synthese synthetique synthetiques systeme systemes tapee tarifee tarifees tcheque telecharge telechargement
telechargements telecharger telecom telecopie telephone teletransmission teletransmissions temoin temoins tentee tentees
terminee terminees testee tetes theme themes tiree tirees titree titrees tolerance totalisee touchee touchees tournee tracee
traitee traitees tranchee tranchees transferee transferees transferer transformee transfrontaliere tres tresor tresorerie triee
triees troisieme tronquee tronquees trouvee trouvees typee typees ulterieure unanimite unicite unite unites utilisee validee
validees validite variabilite ventilee ventilees verifiable verification verifications verifiee verifiees verifier verifiez
verite verites verrouillee verrouillees videe videes vingtieme vingtiemes visee visees visibilite visualise zero zeros
`.split(/\s+/).filter(Boolean))

/** Formes justes au présent (« il valide ») qui, après être ou avoir, sont un participe auquel il manque son « é ». */
const ParticipeApresAuxiliaire = new Set(`
bouge signe abandonne accepte acquitte adopte adresse affecte affiche ajoute annule appele applique archive arrete arrive associe attache
autorise barre bloque calcule cache certifie cesse change cherche classe cloture coche colle commence compare compile
compose concerne configure confirme conserve constate consulte conteste controle copie corrige coupe coche cree
debite decide declare decoche defini delivre demande demarre deplace depose designe detache detecte determine dispense
duplique ecarte efface enregistre envoye establi evalue execute exige expire exporte facture fige filtre fixe
fusionne garde genere gere grise ignore importe impose imprime indique insere installe juge laisse lance leve
libere lie liste  masque mentionne mesure modifie montre nomme notifie numerise occupe ote paye
perime plafonne pose precise prepare presente prononce propose protege publie purge qualifie radie 
rattache recherche reclame recommande recopie redige reedite refuse regle regroupe rejete rejoue relance releve relie remplace
renomme renseigne renvoye repete replie reporte repose represente reserve restaure retire retrouve reuni reussi revele sauve
scanne scelle separe serre signale simule solde supprime surveille tape tarife teste tire touche trace traite
transfere transforme trie tronque trouve utilise ventile verifie verrouille vise
`.split(/\s+/).filter(Boolean))

/** Adjectifs après « être » (« est valide », « est vide »), participes après « avoir » (« a validé »). */
const ParticipeApresAvoir = new Set(['active', 'charge', 'complete', 'ferme', 'valide', 'vide'])

const Auxiliaire = /(^|[\s'’(])(est|sont|était|étaient|été|ete|était|etait|être|etre|déjà|deja|sera|seront|serait|seraient|soit|soient|être|a|ont|avait|avaient|aura|auront|aurait|aient|avoir|déjà)(\s+(pas|plus|déjà|bien|été|ete|jamais|encore|aussi))*\s+([a-zà-ÿ]+?)(e)(s?)(?![\p{L}\p{N}_'’(-])/giu

/**
 * « a » mis pour « à », « des » mis pour « dès ». « a » est aussi le verbe avoir (« il a un dossier ») : il n'est fautif qu'après un mot
 * qui appelle « à », devant « partir », « jour »…, ou devant un infinitif. « ou » / « où » ne se devine pas : il se relit.
 */
const Tournures: ReadonlyArray<readonly [RegExp, string]> = [
  [/((?:^|[\s'’(«"`>])(?:aller|revenir|grâce|jusqu['’]|jusque|prêt|prête|prêts|rattacher|rattachée?s?|joindre|jointe?s?|ajouter|ajoutée?s?|envoyer|envoyée?s?|envoye[es]{0,2}|présenter|presenter|répond|répondent|repond|repondent|trouvée?s?|reste|restent|rien|conforme|destinée?s?|réservée?s?|liée?s?|partir|partiront|relatifs?|mise?s? à jour|mettre)\s+)(a)(?= )/giu, '« a » pour « à »'],
  [/((?:^|[\s'’(«"`>]))(a)(?= (?:partir|jour|nouveau|côté|chaque|compter|défaut|condition) )/giu, '« a » pour « à »'],
  [/((?:^|[\s'’(«"`>]))(a)(?= (?!(?:dossier|papier|courrier|premier|dernier|greffier|fichier|métier|entier|particulier|hier|autre|notre|votre|quatre|titre|ministre|maître|centre|contre|entre|lettre)\b)[\p{Ll}]{3,}(?:er|ir|dre|tre)(?![\p{L}]))/gu, '« a » pour « à »'],
  [/(^["'`]?)(A)(?= (?:partir|jour) |(?: )(?!(?:dossier|courrier|greffier)\b)[\p{Ll}]{3,}(?:er|ir|dre)(?![\p{L}]))/gu, '« A » pour « À »'],
  [/((?:Notification|Convocation|transmission|Libellé|Commissaire|répondu|ouverte|tenues|cocher|inscrit)\s+)(a)(?= (?:l\\?['’]|la |une? |ce |des ))/giu, '« a » pour « à »'],
  [/((?:^|[\s'’(«"`>]))(a)(?= (?:ce jour|l\\?['’]égard)(?![\p{L}]))/giu, '« a » pour « à »'],
  [/(Utilisateur )(designe)(?![\p{L}])/gu, '« désigne » pour « désigné »'],
  [/((?:société|societe|unipersonnelle)\s+)(a)(?= (?:responsabilité|responsabilite|mission|capital|associé) )/giu, '« a » pour « à »'],
  [/((?:^|\s)d)(es)(?= que )/giu, '« des » pour « dès »'],
]

/** Fautes relevées à la relecture : apostrophe ou « ° » manquants, participes sans accent, « à » mis pour « a ». */
const Relues: ReadonlyArray<readonly [RegExp, string]> = [
  [/(?<![\p{L}\p{N}_'’.-])(?!s ont(?![\p{L}]))(?:[dlnsj]|[Qq]u|[Aa]ujourd) (?=[aàâeéèêiîoôuh]\p{Ll})/u, 'apostrophe manquante'],
  [/(?<![\p{L}\p{N}_])A (?=(?:moi|traiter|faire|signer|envoyer|venir|voir)(?![\p{L}]))/u, '« A » pour « À »'],
  [/(?<![\p{L}\p{N}_'’.-])[Nn] (?=(?:[Aa]rrivée|[Dd]emande|[Dd]ossier|[Dd]épôt|identifiant)(?![\p{L}]))/u, '« N » pour « N° »'],
  [/(?<![\p{L}])(?:refuse|signe) par(?![\p{L}])|Rien trouve(?![\p{L}])|[Pp]assages? trouves?(?![\p{L}])|accuse de réception|jusqu['’]a(?![\p{L}])|— (?:dépose|notifie)(?![\p{L}])|Mise a disposition|Location-gerance|(?<![\p{L}])ventile\(s\)|entièrement ventile(?![\p{L}])/u, 'participe ou « à » sans accent'],
  // Le participe qui suit son nom (« documents lies », « Montant encaisse ») : au présent, un verbe appelle un complément.
  [/(?<![\p{L}])(?:dossiers|dépôts|contrôles|articles|mouvements|flux|documents|pièces|demandes?|lignes?) (?:affiches|lies|traites|coches|trouves)(?![\p{L}])|(?<![\p{L}])(?:dépôt|contrôle|article|mouvement|flux|[Ll]ibellé) affiche$|(?<![\p{L}])(?:[Cc]ourrier arrive|[Mm]ontant encaisse|[Cc]ompte utilisateur lie|[Ll]ogin connecte|non exige|affaire prononce)$|^Prononce le$|(?<![\p{L}])(?:article|contact|client|dossier) enregistre(?= ?(?:[.:]|$))|[Cc]ompte bloque(?= ?(?:[.:]|$))/u, 'participe sans accent'],
  [/(?<![\p{L}\p{N}_'’.-])N (?=(?:de |[Cc]ompte|[Ff]lux))/u, '« N » pour « N° »'],
  [/(?<![\p{L}])à (?=(?:pu|déjà|été|pris)(?![\p{L}]))/u, '« à » pour « a »'],
]

/** Les tournures fautives d'un morceau de texte, remplacées : « a » par « à », « des » par « dès ». */
export function accentuerTournures(texte: string): string {
  return Tournures.reduce((t, [tournure, nom]) => t.replace(tournure, (_x, avant: string, mot: string) =>
    avant + (nom.includes('désigné') ? 'désigné' : nom.includes('dès') ? 'ès' : mot === 'A' ? 'À' : 'à')), texte)
}

/**
 * Ce qui se lit mais reste un identifiant : un nom d'outil de Jarvitel (« ecran-chercher »), un champ cité (« « cle » »), le nom
 * d'une balise.
 */
export const Identifiants = /(?<![\p{L}-])(?:(?:ecran|ecrans|redaction|depots-jud|cloture|arrivee|requisitions|dca|ouvrir|outils)-[a-z-]+|[a-z]+-(?:lire|chercher|decrire|geste|enrolements|ecran))|« ?[a-z]+ ?»|<\/?[A-Za-z]+|\{[^{}]*\}|\\?"[a-z]+\\?":|\bEchanges:|(?<![\p{L}])[\p{L}-]+-(?=\s|\{|$)/gu

const Mot = /(?<![\p{L}\p{N}_])\p{L}+(?![\p{L}\p{N}_])/gu

/** Les verbes inscrits dans soc.Journal : des valeurs de la base, lues à l'écran par JournalGestes.Verbes (« a créé »). */
const VerbesDuJournal = new Set(['a cree', 'a modifie', 'a desactive', 'a supprime', 'a valide', 'a ouvert'])

/** Ce qu'un texte a perdu : les mots ou les tournures fautifs (vide = le texte est juste). */
export function fautes(texte: string): string[] {
  const trouvees: string[] = []
  // Un verbe du journal, un nuanceur GLSL, une valeur CSS.
  if (VerbesDuJournal.has(texte) || /\buniform\b|\bvec[234]\b|var\(--/.test(texte)) return trouvees
  // Un chemin, un nom de fichier, une adresse, un « Ecran.Methode » ne se lisent pas comme une phrase.
  const lu = texte.replace(Identifiants, ' ').replace(/\S*(?:[\\/_]|[.:](?=\p{L}{2}|\{))\S*/gu, (m) => (/^\p{L}+\/\p{L}+[.,;:!?]?$/u.test(m) ? m : ' '))
  for (const [mot] of lu.matchAll(Mot))
    if (JamaisSansAccent.has(mot.toLowerCase()) && !/^\p{Lu}{2,}$/u.test(mot)) trouvees.push(mot)
  for (const m of lu.matchAll(Auxiliaire)) {
    const forme = `${m[5]}${m[6]}`.toLowerCase()
    if (/^\p{Lu}{2,}$/u.test(`${m[5]}${m[6]}`)) continue // un code (« la nature est FACTURE ou AVOIR »)
    if (ParticipeApresAuxiliaire.has(forme) || (ParticipeApresAvoir.has(forme) && /^(a|ont|avait|avaient|aura|auront|aurait|aient|avoir)$/i.test(m[2]!))) trouvees.push(`${m[2]} ${m[5]}${m[6]}${m[7]}`)
  }
  for (const [faute, nom] of Relues) if (faute.test(lu)) trouvees.push(nom)
  for (const [tournure, nom] of Tournures) if (lu.search(tournure) >= 0) trouvees.push(nom)
  return trouvees
}

/** Un seul mot à majuscule : libellé ou code, selon l'endroit où il est écrit. */
const motSeul = (s: string) => /^\p{Lu}\p{L}*$/u.test(s.trim())
const sansAccents = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '')

export interface Texte { fichier: string; ligne: number; texte: string; debut: number; fin: number }

/** Un mot seul en minuscules ou en capitales, un identifiant, du SQL : pas un texte. Un mot seul à majuscule est un libellé. */
function seLit(s: string): boolean {
  const t = s.trim()
  // Une classe ou un sélecteur CSS.
  if (/\.rig-|(^| )rig-[\w-]|^[.#]\w|\[open\]/.test(t)) return false
  if (/^[A-Z_]{4,}=|-\s*\.(xlsx|docx|pdf)$|^edition- |;\w+=/.test(t)) return false
  if (/^[\w.]+(, ?[\w.]+){2,}/.test(t) && /\p{Ll}\p{Lu}/u.test(t)) return false
  if (/\b(SELECT|INSERT INTO|UPDATE|DELETE FROM|FROM|WHERE|JOIN|DECLARE|EXEC|ORDER BY|GROUP BY|LIKE|ISNULL|AND ISNULL)\b|\bdecimal\(\d|\w\.\w+ ?= ?@|^\^|\\b|\(\?[:=!]|@\w|\bAS \p{Lu}|\bIS (NOT )?NULL\b|\bCAST\(|[=(,] ?N'|\w = '/u.test(t)) return false
  // Un blanc au bord : un morceau de phrase (« ' pieces' »).
  if (/\s/.test(s)) return true
  return /^\p{Lu}\p{Ll}+[.…:!?]?$/u.test(t)
}

/** Les attributs qui ne se lisent pas, et ceux qui se lisent toujours, même d'un seul mot en minuscules. */
const AttributTechnique = /^(className|class|key|id|htmlFor|name|type|style|cle|tri|role|data-.*)$/
const AttributLu = /^(title|aria-label|placeholder|alt|libelle|titre|label|aide)$/
/** Le premier argument de ces fonctions est une clé de reprise ou de réglage, pas un texte. */
const ClesDeReprise = new Set(['useRepere', 'useNombreRepere', 'useBrouillon', 'useBrouillonTenu'])

type Noeud = { type: string; start: number; [cle: string]: unknown }
const estNoeud = (v: unknown): v is Noeud => typeof v === 'object' && v !== null && typeof (v as Noeud).type === 'string'

export function textesDuScript(fichier: string, code: string): { position: number; fin: number; texte: string }[] {
  const textes: { position: number; fin: number; texte: string }[] = []
  const { program, errors } = parseSync(fichier, code)
  if (errors.length > 0) throw new Error(`${fichier} : ${errors[0]?.message}`)
  // « code_ » : le nœud est comparé, cas d'un switch ou argument d'un appel ; un mot seul y est un code, pas un libellé.
  const visiter = (n: Noeud, toujours: boolean, code_ = false, compare_ = false) => {
    const prendre = (position: number, texte: string, force: boolean) => {
      if (force ? texte.trim() !== '' : seLit(texte)) textes.push({ position, fin: n.end as number, texte })
    }
    switch (n.type) {
      case 'ImportDeclaration': case 'ExportAllDeclaration': case 'TSTypeAliasDeclaration': case 'TSInterfaceDeclaration': return
      case 'JSXText': prendre(n.start, n.value as string, true); return
      case 'Literal': if (typeof n.value === 'string' && !(code_ && (motSeul(n.value) || compare_))) prendre(n.start, n.value, toujours); return
      case 'TemplateElement': prendre(n.start, (n.value as { cooked: string | null }).cooked ?? '', toujours); return
      case 'JSXAttribute': {
        const nom = (n.name as { name: unknown }).name
        if (typeof nom === 'string' && AttributTechnique.test(nom)) return
        if (estNoeud(n.value)) visiter(n.value, typeof nom === 'string' && AttributLu.test(nom))
        return
      }
    }
    const appele = n.type === 'CallExpression' ? (n.callee as { name?: string }).name : undefined
    const methode = (n.callee as { property?: { name?: string } } | undefined)?.property?.name ?? ''
    // « ['A', 'B'].includes(x) » : la liste est comparée.
    if (/^(includes|indexOf)$/.test(methode)) { const objet = (n.callee as { object?: Noeud }).object; if (objet) visiter(objet, false, true, true) }
    for (const [cle, valeur] of Object.entries(n)) {
      if (cle === 'callee' && /^(includes|indexOf)$/.test(methode)) continue
      // Les clés d'objet et de membre sont des identifiants ; une annotation de type ne s'affiche pas.
      if (cle === 'typeAnnotation' || cle === 'typeArguments' || (cle === 'key' && n.type === 'Property')) continue
      const enfants = Array.isArray(valeur) ? valeur : [valeur]
      enfants.forEach((e, rang) => {
        if (cle === 'arguments' && rang === 0 && appele !== undefined && ClesDeReprise.has(appele)) return
        const compare = (n.type === 'BinaryExpression' && /^[=!]==?$/.test(n.operator as string)) || (n.type === 'SwitchCase' && cle === 'test')
        const cherche = compare || (cle === 'arguments' && /^(includes|startsWith|endsWith|indexOf|has)$/.test(methode)) || (n.type === 'MemberExpression' && cle === 'object' && compare_)
        // « n > 1 ? 'pieces' : 'piece' » : un mot accordé au nombre se lit, même seul et en minuscules.
        const [x, y] = n.type === 'ConditionalExpression' ? [(n.consequent as Noeud).value, (n.alternate as Noeud).value] : []
        const accord = cle !== 'test' && typeof x === 'string' && typeof y === 'string' && (x === `${y}s` || y === `${x}s`)
        if (estNoeud(e)) visiter(e, accord, cherche || (compare_ && n.type === 'ArrayExpression') || (cle === 'arguments' && appele !== undefined) || (code_ && n.type === 'ConditionalExpression' && cle !== 'test'), cherche || (compare_ && n.type === 'ArrayExpression'))
      })
    }
  }
  visiter(program as unknown as Noeud, false)
  return textes
}

/**
 * Un mot seul du C# tenu pour une clé ou un nom de colonne : entre crochets (`ligne["Civilite"]`, `["Civilite"] =`), lu d'une
 * ligne (`Texte(r, "Libelle")`), comparé ou filtré (`== "Validee"`, `case "Validee"`), cas d'un choix (`"Numero" =>`).
 */
function estUneCle(code: string, debut: number, fin: number): boolean {
  const avant = code.slice(Math.max(0, debut - 40), debut).replace(/[$@]+$/, '')
  const apres = code.slice(fin, fin + 4)
  return /(\[|\w\(r, |\bT\(|[=!]= |\bis |\bcase |\bor |Contains\(|\bSoumettre\(|\bAgir\(|\bValidationEnBase\(|Path\.Combine\([^)]*, )$/.test(avant) || /^\s?(=>|\]\s=)/.test(apres)
}

/** Un texte comparé ou cherché, même à plusieurs mots : il doit rester celui de ce qu'il reconnaît. */
const estCompare = (code: string, debut: number) =>
  /(\b(Contains|StartsWith|EndsWith|IndexOf|Equals)\(|[=!]= |\bcase |\b(is|or) )[$@]*$/.test(code.slice(Math.max(0, debut - 14), debut))

/** Le nom d'un champ de modèle ou d'une clé de dictionnaire, même à plusieurs mots : `Fixer("Numero de Bordereau", …)`, `["Etat relance"] = …`. */
function nommeUnChamp(code: string, debut: number, fin: number): boolean {
  const avant = code.slice(Math.max(0, debut - 8), debut)
  return /\bFixer\($/.test(avant) || (/\[$/.test(avant) && /^\]\s?=/.test(code.slice(fin, fin + 4)))
}

/**
 * Les chaînes du C#, commentaires sautés : « … », @« … », $« … » (les trous {…} sont ôtés) et """ … """.
 */
export function textesDuCSharp(code: string): { position: number; fin: number; texte: string }[] {
  const textes: { position: number; fin: number; texte: string }[] = []
  let i = 0
  const lireChaine = (interpolee: boolean, verbatim: boolean): string => {
    let texte = ''
    const brute = code.startsWith('"""', i)
    if (brute) {
      const ouverture = /^"+/.exec(code.slice(i))![0]
      const fin = code.indexOf(ouverture, i + ouverture.length)
      texte = code.slice(i + ouverture.length, fin)
      i = fin + ouverture.length
      return interpolee ? texte.replace(/\{[^{}]*\}/g, ' ') : texte
    }
    i++
    while (i < code.length) {
      const c = code[i]!
      if (c === '"') {
        if (verbatim && code[i + 1] === '"') { texte += '"'; i += 2; continue }
        i++
        break
      }
      if (c === '\\' && !verbatim) { texte += code[i + 1] === 'n' ? '\n' : code[i + 1]; i += 2; continue }
      if (interpolee && c === '{') {
        if (code[i + 1] === '{') { texte += '{'; i += 2; continue }
        // Le trou : du code, qui peut porter ses propres chaînes.
        let profondeur = 1
        i++
        texte += ' '
        while (i < code.length && profondeur > 0) {
          if (code[i] === '"') { const p = i; const t = lireChaine(code[i - 1] === '$', code[i - 1] === '@'); if (seLit(t)) textes.push({ position: p, fin: i, texte: t }); continue }
          if (code[i] === '{') profondeur++
          if (code[i] === '}') profondeur--
          i++
        }
        continue
      }
      texte += c
      i++
    }
    return texte
  }
  while (i < code.length) {
    const c = code[i]!
    if (c === '/' && code[i + 1] === '/') { const fin = code.indexOf('\n', i); i = fin < 0 ? code.length : fin; continue }
    if (c === '/' && code[i + 1] === '*') { const fin = code.indexOf('*/', i + 2); i = fin < 0 ? code.length : fin + 2; continue }
    if (c === "'") { const m = /^'(\\.[^']*|[^'\\])'/.exec(code.slice(i, i + 12)); i += m ? m[0].length : 1; continue }
    if (c === '"') {
      const prefixe = code.slice(Math.max(0, i - 2), i)
      const debut = i
      const texte = lireChaine(prefixe.includes('$'), prefixe.includes('@'))
      // « n > 1 ? "pieces" : "piece" » : un mot accordé au nombre se lit, même seul et en minuscules.
      const ligne = code.slice(code.lastIndexOf('\n', debut) + 1, debut)
      const accord = /^\p{Ll}+$/u.test(texte) && (new RegExp(`\\?\\s*"${texte}s"\\s*:\\s*$`, 'u').test(ligne) || new RegExp(`^\\s*:\\s*"${texte}"`, 'u').test(code.slice(i))
        || new RegExp(`\\?\\s*"${texte.slice(0, -1)}"\\s*:\\s*$`, 'u').test(ligne) || new RegExp(`^\\s*:\\s*"${texte}s"`, 'u').test(code.slice(i)))
      if (accord) textes.push({ position: debut, fin: i, texte })
      else if (seLit(texte) && !estCompare(code, debut) && !(/^\p{L}+$/u.test(texte) && /Path\.Combine/.test(code.slice(code.lastIndexOf('\n', debut), debut))) && !nommeUnChamp(code, debut, i) && !(/^\p{L}+$/u.test(texte) && estUneCle(code, debut, i) && !/ChoixPossibles: \[[^\]]*$/.test(code.slice(code.lastIndexOf('\n', debut) + 1, debut)))) textes.push({ position: debut, fin: i, texte })
      continue
    }
    i++
  }
  return textes
}

function fichiers(dossier: string, garder: (chemin: string) => boolean): string[] {
  return readdirSync(dossier, { withFileTypes: true }).flatMap((e) => {
    const chemin = join(dossier, e.name)
    if (e.isDirectory()) return ['bin', 'obj', 'node_modules', 'test'].includes(e.name) ? [] : fichiers(chemin, garder)
    return garder(chemin) ? [chemin] : []
  })
}

/**
 * Ce qui ne s'écrit pas pour l'écran, avec sa raison : les textes comparés mot à mot à RIG v2 ou envoyés tels quels ne changent pas.
 */
const HorsEcran: readonly RegExp[] = [
  /^Serveur\/Socle\/Editions\//,                    // documents imprimés
  /\/(Kbis(Xml|Ecarts)|FeuilleNationaleKbis|ComposeurExtraitKbis|LectureExtraitKbis)[\w.]*\.cs$/, // extraits Kbis
  /Mentions[\w.]*\.cs$/,                              // mentions inscrites au registre
  /\/(Bodacc\w*Xsd\w*|BopfXsd\w*|BodaccRedaction)\.cs$/, // annonces envoyées au BODACC et au BOPF
  /\/MessagesBatchV2\.cs$/,                            // messages inscrits dans la file des traitements de RIG v2
]

/**
 * « Validee » et « Rejetee » seuls sont des codes d'état (EtatEcran, LigneEcran, EtatsGestes : la page lit le libellé à côté),
 * sauf sur l'écran Demandes, où la valeur est aussi ce que l'agent lit.
 */
const codeDEtat = (fichier: string, texte: string) => /^(Validee|Rejetee)$/.test(texte) && !fichier.includes('EcranDemandes')

/** Les états d'une demande du carnet (web/src/ecrans/carnet/modele.ts) : des valeurs, la page écrit leur libellé. */
const codeDeCarnet = (fichier: string, texte: string) => fichier.startsWith('web/src/ecrans/carnet/') && /^(Lancee|Refusee|Annulee)$/.test(texte)

/** Les mots d'un type fermé de la page (« type TypeGesteVue = 'Creer' | 'Decider' ») : des codes, que le C# compare. */
function codesDesTypes(sources: readonly string[]): Set<string> {
  return new Set(sources.filter((f) => /\.tsx?$/.test(f)).flatMap((f) =>
    readFileSync(f, 'utf8').split('\n').filter((l) => /^\s*(export )?type \w+ =|^\s*\| '/.test(l) || /\b\w+\??: '\p{L}+' \| '/u.test(l))
      .flatMap((l) => [...l.matchAll(/'(\p{Lu}\p{L}*)'/gu)].map((m) => m[1]!))))
}

/**
 * LES TEXTES D'ORIGINE : écrits en base, envoyés, comparés, imprimés ou composés pour le registre. Ils gardent l'orthographe de
 * RIG v2 (ou celle que leur lecteur attend), même lus aussi à l'écran. [fichier, morceaux de texte (null : tout le fichier), raison].
 */
const COMPOSE = 'texte d’un document composé ou imprimé, comparé à RIG v2'
const REGISTRE = 'texte composé pour le registre ou le BODACC'
const ECRIT = 'valeur écrite en base, dans le journal ou dans la file des éditions'
const ENVOYE = 'texte envoyé (courriel, échange, fichier) tel que RIG v2 l’envoie'
const COMPARE = 'texte comparé ou lu par le code : l’accentuer casse la règle'
const TexteDOrigine: ReadonlyArray<readonly [string, readonly string[] | null, string]> = [
  ['Serveur/Socle/EcransGeneres/LecteurSuppressions.cs', ['supprimee'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainBeneficiairesDossier.cs', ['Beneficiaires d\'un dossier'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainProceduresCollectives.cs', ['Procedure collective'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainClientsExpresso.cs', ['Boite interne'], 'en-tête du classeur exporté, celui de RIG v2'],
  ['Metier/CourriersDivers.cs', null, COMPOSE],
  ['Metier/SimulationEdi.cs', null, 'contenu d’un flux reçu simulé : de la donnée'],
  ['Pont/ApercuKbis.cs', null, REGISTRE],
  ['Serveur/Socle/AnalyseDepots/ReglesDca.cs', ['resultat', 'retrait du role'], COMPARE],
  ['Serveur/Socle/Courriers/ModuleCourriers.cs', ['Etiquettes'], 'nom du fichier PDF imprimé'],
  ['Serveur/Socle/Echanges/CasierDossierNumerique.cs', ['A communiquer juge'], COMPARE],
  ['Serveur/Socle/Echanges/CorrectifsBanqueDeFrance.cs', ['Etat : A envoyer'], ECRIT],
  ['Serveur/Socle/Echanges/ChiffresClesRecus.cs', ['date de cloture'], ECRIT],
  ['Serveur/Socle/Echanges/EnvoiAvisRcsBanqueDeFrance.cs', ['ou deposer', 'depose dans'], 'journal du serveur, pas un écran'],
  ['Serveur/Socle/Echanges/InpiFormalites.cs', ['references absent'], 'nom d’élément XML'],
  ['Serveur/Socle/Echanges/LrarClassement.cs', ['Entite mere'], ECRIT],
  ['Serveur/Socle/Echanges/LrarRetours.cs', ['Le parametre', 'a partir duquel', 'pas creee'], 'texte de RIG v2 et journal du serveur'],

  ['Serveur/Socle/Echanges/CourrielsEchanges.cs', ['mettre a jour', 'mis a jour', 'formalite'], ENVOYE],
  ['Serveur/Socle/Echanges/DivergencesBeneficiaires.cs', ['Non defini'], COMPARE],
  ['Serveur/Socle/Echanges/HypothequesMaritimes.cs', ['hypotheque', 'Echec d'], ENVOYE],
  ['Serveur/Socle/Echanges/InfogreffeCommandes.cs', ['Etat de faillite', 'ActeDepose numero'], COMPARE],
  ['Serveur/Socle/Echanges/InfogreffeXsd.cs', ['(depot'], ENVOYE],
  ['Serveur/Socle/Echanges/NotificationsReponses.cs', ['Emetteur :'], ENVOYE],
  ['Serveur/Socle/Echanges/RegistresEuropeens.cs', ['schema validateur'], ENVOYE],
  ['Pont/DossierDuGreffePieces.cs', ['RigV3.Transfert pieces'], 'commande à taper : Outils/Transfert/LigneDeCommande.cs'],
  ['Serveur/Socle/EcransGeneres/EditionsV2.cs', ['RigV3.Transfert pieces'], 'commande à taper : Outils/Transfert/LigneDeCommande.cs'],
  ['Serveur/Socle/Echanges/SegmentsExperian.cs', ['du materiel', 'des elements incorporels', 'Etat exécutoire'], ENVOYE],
  ['Serveur/Socle/Echanges/TransportFichiers.cs', ['Infos et Resultat'], ENVOYE],
  ['Serveur/Socle/EcransGeneres/DepotsInstanceV2.cs', ['Libelle :'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs', ['Libelle :'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainSuiviIp.cs', ['Libelle :'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainAvisPrealable.cs', ['Etablissement'], REGISTRE],
  ['Serveur/Socle/EcransGeneres/EcrivainImmatriculation.Fonds.cs', ['Etablissement principal'], REGISTRE],
  ['Serveur/Socle/EcransGeneres/EcrivainImmatriculation.cs', ['propriete', 'non precisee'], COMPARE],
  ['Serveur/Socle/EcransGeneres/EcrivainModificationRcs.Fonds.cs', ['Etablissement'], REGISTRE],
  ['Serveur/Socle/EcransGeneres/EcrivainModificationRcs.cs', ['nouvelle identite'], REGISTRE],
  ['Serveur/Socle/EcransGeneres/EcrivainClientsExpresso.cs', ['Etiquettes client'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainComptabiliteGenerale.cs', ['Emoluments facturés', 'Ecritures comptables'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainComptesPc.cs', ['Etat des comptes PC'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainEditionTarifs.cs', ['Edition du tarif'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainEncaissementsExpresso.cs', ['reedition recu'], 'journal signé NF525'],
  ['Serveur/Socle/EcransGeneres/EcrivainExpertises.cs', ['Etat du compte', 'Etat des comptes'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainGestionComptesPc.cs', ['Regul pour solde'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainInscriptionsMasse.Lot.cs', ['Emission directe'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainRegistreDesPc.cs', ['Emission directe'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainRelancesFactures.cs', ['Etat des créances'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EcrivainTauxTva.cs', ['Emolument HT'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainTvaExpresso.cs', ['Edition mensuelle'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/EtatsEndettementLiberes.cs', ['Editer un état'], ECRIT],
  ['Serveur/Socle/EcransGeneres/LecteurClientsExpresso.cs', ['Evolution du CA'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/LecteurEtatAffaire.cs', ["Etat de l'affaire"], COMPOSE],
  ['Serveur/Socle/EcransGeneres/LecteurStatistiquesExpresso.cs', ['Evolution du'], COMPOSE],
  ['Serveur/Socle/EcransGeneres/LecteurDiligencesRcs.cs', ['A faire'], 'libellés ETAT_RELANCE de RIG v2'],

  ['Serveur/Socle/EcransMain/AnomaliesEnrolement.cs', ['Defendeur :', 'de numero CNBF'], ECRIT],
  ['Serveur/Socle/EcransMain/EcritureCommandesWeb.cs', ['Editer un état'], ECRIT],
  ['Serveur/Socle/EcransMain/EcritureDocumentsRequi.cs', ['Editer un état'], ECRIT],
  ['Serveur/Socle/EcransMain/PiecesCommandesWeb.cs', ['Entete etat'], COMPOSE],
  ['Serveur/Socle/EcransMain/RejetCommandesWeb.cs', ['role="presentation"'], 'attribut HTML'],
  ['Serveur/Socle/Recommandes/LettresRecommandees.cs', ['reference '], 'nom de champ de la fusion des lettres'],
  ['Serveur/Socle/EcransGeneres/EcrivainInscriptionsEndettement.cs', ['Le greffier reclame', 'Le greffier met la formalite', 'Le greffier refuse la formalite', 'Le greffier valide la formalite'], ECRIT],
  ['Serveur/Socle/EcransGeneres/LecteurEditionsAttente.cs', ['5 - Emise'], ECRIT],
  ['Serveur/Socle/Reglages/DatesTravail.cs', ['Date fraicheur', 'Date de fraicheur automatique'], ECRIT],
  ['Serveur/Socle/EcransGeneres/EcrivainIntegrationCreances.cs', ['Echec intégration INTCREA'], ENVOYE],
  // NaturesDuLibelle : cherché dans un libellé dont accents et apostrophes sont ôtés.
  ['Metier/ArbreGed.cs', ['titre de sejour', 'proces verbal', 'annonce legale', 'pieces jointes', 'piece jointe', 'demande d immatriculation'], COMPARE],
  ['Pont/ClientsEnvoi.cs', ['Interesse'], ECRIT],
  ['Pont/EcranClientsBase.cs', ['Prevention'], COMPARE],
  ['Pont/EcranCommandesWeb.cs', ['Complement', 'Localite'], COMPARE],
  ['Pont/EcranCommandesWebSaisie.cs', ['Etablissement'], COMPARE],
  ['Pont/EcransGeneres/InscriptionsMasse.cs', ['Emis'], 'code d’état'],
  ['Pont/EcransGeneres/SurveillancesRecues.cs', ['Emis'], 'code d’état'],
  ['Pont/EcranTachesLot.cs', ['publications marquees', 'terminee en lot'], ECRIT],
  ['Pont/PlanTravail.cs', ['terminee par', 'nouvel element', 'piece jointe', 'controle final', 'apres validation'], ECRIT],
  ['Pont/PlanTravail.cs', ['piece', 'Convocation', 'Madame, Monsieur', 'Demande de pieces'], 'modèle de courriel envoyé'],
  ['Pont/PlanTravailPalette.cs', ['piece jointe'], ECRIT],
  ['Pont/PlanTravail.cs', ['Tache '], ECRIT],
  ['Pont/ChatJarvitel.cs', ['envie ou tache'], 'mot que le code relit dans la réponse (LigneNature)'],
  ['Metier/AlertesGreffe.cs', ['tache:'], 'clé d’une alerte'],
  ['Serveur/Socle/Courriers/ExtracteursCourriers.cs', ['Num role'], 'nom de champ des modèles de courrier de RIG v2'],
  ['Serveur/Socle/EcransGeneres/DemandesRcs.cs', ['Nature, Role'], 'colonnes SQL'],
  ['Serveur/Socle/EcransGeneres/EcrivainListeDeliberes.cs', ['N° Role'], COMPOSE],
  ['Serveur/Socle/Echanges/AvocatsRpva.cs', ['demat RPJC'], 'texte de RIG v2 et journal du serveur'],
  ['Serveur/Socle/Echanges/DematActes.cs', ['DAS Demat'], ECRIT],
  ['Serveur/Socle/Echanges/DematComptesAnnuels.cs', ['DCA Demat'], ECRIT],
]
export const dOrigine = (fichier: string, texte: string) =>
  TexteDOrigine.some(([f, morceaux]) => f === fichier && (morceaux === null || morceaux.some((m) => texte.includes(m))))

/** Tous les textes lus à l'écran qui ont perdu un accent. */
export function textesSansAccent(depot: string): (Texte & { fautes: string[] })[] {
  const sources = [
    ...fichiers(join(depot, 'web/src'), (f) => /\.tsx?$/.test(f) && !/\.test\.tsx?$/.test(f)),
    ...fichiers(join(depot, 'Pont'), (f) => f.endsWith('.cs')),
    ...fichiers(join(depot, 'Serveur/Socle'), (f) => f.endsWith('.cs')),
    ...fichiers(join(depot, 'Metier'), (f) => f.endsWith('.cs')),
  ]
  const codes = codesDesTypes(sources)
  return sources.flatMap((chemin) => {
    const fichier = relative(depot, chemin).replaceAll('\\', '/')
    if (HorsEcran.some((h) => h.test(fichier))) return []
    const code = readFileSync(chemin, 'utf8')
    const textes = fichier.endsWith('.cs') ? textesDuCSharp(code) : textesDuScript(chemin, code)
    return textes.flatMap(({ position, fin, texte }, rang, tous) => {
      const mot = motSeul(texte)
      // Un code d'un type fermé, sauf écrit comme libellé (« libelle: 'Créer' »).
      if (mot && codes.has(texte) && !/(libelle|titre|label|aide)\??: ?['"]?$|>\s*$/.test(code.slice(Math.max(0, position - 12), position))) return []
      if (dOrigine(fichier, texte)) return []
      // Dans le serveur, un mot seul nomme une colonne, un champ ou un élément XML : ses libellés sont des phrases.
      if (mot && fichier.startsWith('Serveur/')) return []
      // Les codes de touche, comparés : la page écrit « Entrée » et « Échap » (EcranCorrespondances.Lisible).
      if (/^(Entree|Echap)$/.test(texte) && fichier.startsWith('Pont/')) return []
      // « ['Prenom', 'Prénom'] » : le premier est la clé, le second le libellé.
      const suivant = tous[rang + 1]?.texte ?? ''
      if (mot && suivant !== texte && sansAccents(suivant) === texte) return []
      const trouvees = codeDEtat(fichier, texte) || codeDeCarnet(fichier, texte) ? [] : fautes(texte)
      return trouvees.length === 0 ? [] : [{ fichier, ligne: code.slice(0, position).split('\n').length, texte: texte.trim(), fautes: trouvees, debut: position, fin }]
    })
  })
}
