// LES BOUTONS DE L'ELEMENT CHOISI (Ruban.tsx) : ce que l'agent peut faire d'une piece, d'une rubrique, d'une etape ou d'une edition, sans
// aller le chercher dans son menu « trois points », sous les etapes ou dans le tableau. Les memes gestes, les memes libelles et les memes
// refus que la ou ils etaient deja (Modales.tsx MenuNoeud, Apercu.tsx, Etapes.tsx, Editions.tsx), qui les gardent.

import { etatCanal, MODES } from './canauxEdition'
import type { ActionRuban, GroupeRuban } from './Ruban'
import type { DossierVue, ElementDossierVue, GestePlan } from './types'

/** Ce que la page joue elle-meme : le sceau de « Valider », « Interrompre », le menu des destinataires, le curseur dans un champ. */
export interface GestesDeLaPage {
  valider: () => void
  /** Le numero de la demande a interrompre ; null, son etape n'est pas depliee. */
  demande: string | null
  interrompre: () => void
  ajouterDestinataire: () => void
  /** Le premier champ a corriger de l'etape : elle se deroule, et le curseur y entre. */
  viserLeChamp: () => void
}

/** L'image de chaque bouton (wwwroot/objets/<jeu>/). */
export const OBJETS_ELEMENT = {
  imprimer: 'imprimante', envoyer: 'lettre', sauvegarder: 'enregistrer', fenetre: 'versions', editer: 'modele', renommer: 'champ', dupliquer: 'reperes',
  nouveau: 'das', deplier: 'fichier', replier: 'fichier',
  champ: 'taches', ajouter: 'equipe', document: 'pdf', interrompre: 'delais', valider: 'formalites', rouvrir: 'formalites',
  editions: 'arrivees', courriel: 'lettre', destinataire: 'equipe',
} as const

/** Un bouton ; `refus` le grise, dit pourquoi, et il ne fait rien. */
function bouton(code: keyof typeof OBJETS_ELEMENT, libelle: string, detail: string, jouer: () => void, refus?: string | null): ActionRuban {
  return { code, libelle, objet: OBJETS_ELEMENT[code], detail: refus ?? detail, grise: Boolean(refus), jouer: refus ? () => {} : jouer }
}

export function groupesDeLElement(e: ElementDossierVue, d: DossierVue, plan: GestePlan, page: GestesDeLaPage): GroupeRuban[] {
  const agir = (code: string) => () => plan('elementAgir', code)
  const modifier = (avant: ActionRuban[] = []): GroupeRuban => ({
    nom: 'Modifier',
    actions: [...avant, bouton('renommer', 'Renommer', 'Changer son nom dans le classeur', agir('renommer')),
      bouton('dupliquer', 'Dupliquer', 'En ajouter une copie à côté', agir('dupliquer'))],
  })
  switch (e.genre) {
    case 'piece': return [
      { nom: 'Sortir', actions: [
        bouton('imprimer', 'Imprimer', 'Imprimer cette pièce', agir('imprimer'), e.refus?.imprimer),
        bouton('envoyer', 'Envoyer par mail', 'Envoyer cette pièce par mail', agir('envoyer'), e.refus?.envoiMail),
        bouton('sauvegarder', 'Sauvegarder', 'Enregistrer cette pièce sur ce poste', agir('sauvegarder'), e.refus?.sauvegarder)] },
      { nom: 'Lire', actions: [bouton('fenetre', 'Ouvrir dans une fenêtre', 'Sortir cette pièce dans sa fenêtre, sur un autre écran', agir('fenetre'), e.refus?.detacher)] },
      modifier([bouton('editer', 'Éditer', 'Ouvrir le formulaire de cette pièce', agir('editer'), e.editable ? null : 'Cette pièce n’a pas de formulaire.')]),
    ]
    case 'rubrique': {
      const vide = e.pieces === 0 ? 'Aucune pièce dans ce dossier.' : null
      return [
        { nom: e.pieces === 1 ? '1 pièce' : `Les ${e.pieces} pièces`, actions: [
          bouton('imprimer', 'Imprimer', 'Imprimer toutes ses pièces, sous-dossiers compris', agir('imprimer'), vide ?? e.refus?.imprimer),
          bouton('envoyer', 'Envoyer par mail', 'Envoyer toutes ses pièces dans un seul mail', agir('envoyer'), vide ?? e.refus?.envoiMail)] },
        { nom: 'Ranger', actions: [
          bouton('nouveau', 'Nouvel élément ici…', 'Ajouter un dossier ou une pièce ici', agir('nouveau')),
          e.toutOuvert
            ? bouton('replier', 'Tout replier', 'Refermer ce dossier', agir('replier'))
            : bouton('deplier', 'Tout déplier', 'Ouvrir ce dossier et ses sous-dossiers', agir('deplier'))] },
        modifier(),
      ]
    }
    case 'etape': {
      const pas = d.etapes?.pas[e.etape], recap = d.etapes?.recap
      const manque = (pas?.refuses ?? 0) + (pas?.manquants ?? 0) > 0
      const reste = recap?.nombre ?? 0
      return [
        { nom: 'Compléter', actions: [
          bouton('champ', 'Champ manquant', 'Aller au premier champ à corriger de cette étape', page.viserLeChamp, manque ? null : 'Rien ne manque à cette étape.'),
          ...(e.multiple ? [bouton('ajouter', '+ Ajouter', `Ajouter ${e.titre.toLowerCase()}`, agir('ajouter'))] : [])] },
        { nom: 'Lire', actions: [bouton('document', 'Afficher le document', 'Rouvrir le document au centre', () => plan('afficherDocument'),
          d.etapes?.oeil ? null : d.apercu ? 'Le document est déjà affiché.' : 'Aucun document à afficher.')] },
        { nom: 'Finir', actions: [
          bouton('interrompre', 'Interrompre', `Interrompre la demande ${page.demande ?? ''}`, page.interrompre,
            page.demande === null ? 'Dépliez l’étape Demande : son numéro dit quelle demande interrompre' : null),
          recap?.valide
            ? bouton('rouvrir', 'Rouvrir la saisie', 'Le dossier est validé : le rouvrir pour le corriger', () => plan('rouvrir'))
            : bouton('valider', 'Valider le dossier', 'Toutes les étapes sont complètes', page.valider,
                reste > 0 ? `Il reste ${reste} ${reste > 1 ? 'points' : 'point'} à corriger.` : null)] },
      ]
    }
    case 'edition': {
      const edition = d.editions[e.ligne]
      if (!edition) return []
      const retiree = edition.retiree ? 'Destinataire retiré : rétablissez-le pour modifier cette case.' : null
      const figee = (canal: string) => d.editionsFigees.find((f) => f.ligne === e.ligne && f.canal === canal)
      const imprime = figee('imp'), courriel = figee('mel'), { coche } = etatCanal(edition, 'mel')
      // Les trois crans suivent la regle du tableau (Editions.tsx, ModesEnvoi) : ils valent pour une impression qui part.
      const mode = retiree ?? (edition.imprimer ? null : 'L’impression de cette ligne ne part pas.') ?? (imprime && !imprime.cibleSeule ? imprime.motif : null) ?? figee('mode')?.motif ?? null
      const erreurs = d.editionsErreurs.length
      return [
        { nom: 'Partir', actions: [bouton('editions', 'Envoyer', 'Envoyer les éditions', () => plan('editionsValider'),
          erreurs > 0 ? "Corrigez les erreurs avant d'envoyer" : null)] },
        { nom: 'Impression', actions: [], crans: {
          aria: `Envoi de l'impression pour ${edition.destinataire}`,
          crans: MODES.map((m) => {
            const actif = m.code === (edition.modeEnvoi ?? 'simple')
            return {
              code: m.code, nom: m.nom, titre: mode ?? m.titre, actif, inerte: mode !== null,
              prendre: () => { if (!actif) plan('editionModifier', { ligne: e.ligne, canal: 'imp', mode: m.code }) },
            }
          }),
        } },
        { nom: 'Canaux', actions: [{
          ...bouton('courriel', 'Courriel', coche ? 'Ne plus l’envoyer par courriel' : 'L’envoyer aussi par courriel',
            () => plan('editionModifier', { ligne: e.ligne, canal: 'mel', coche: !coche }), retiree ?? (courriel && !courriel.cibleSeule ? courriel.motif : null)),
          presse: coche,
        }] },
        { nom: 'Destinataires', actions: [bouton('destinataire', 'Ajouter un destinataire', 'Ajouter un destinataire à ces éditions', page.ajouterDestinataire,
          d.editionsDestinataires.length === 0 ? 'Aucun destinataire à proposer pour ce dossier.' : null)] },
      ]
    }
  }
}
