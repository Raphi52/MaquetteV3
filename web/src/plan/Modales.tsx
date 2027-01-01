// LES MODALES du plan de travail (Components/Pages/Home.razor, portees au lot
// 2 du plan « finir le passage a React », 19/11/2026) : imprimer la piece,
// l'envoyer par mail, creer un element dans l'arbre, et le menu du clic droit.
// Un clic sur le voile ferme ; un clic dans le cadre ne remonte pas au voile
// (@onclick:stopPropagation du .razor).
// Chaque cadre est un PANNEAU (19/12/2026, plan-206476cf, lot 4) : la portee
// .rig-panneau le peint de la matiere choisie dans les reglages de l'accueil, et
// re-declare dedans, en Clair et en Sombre, les jetons du texte ; l'habit des
// fenetres est dans wwwroot/rig-accueil.css (.rig-impression.rig-panneau, .rig-ctx).

import { useLayoutEffect, useRef, useState } from 'react'
import type { MouseEvent } from 'react'
import { Liste } from '../accueil/Liste'
import { copierTexte } from './ActionsDossier'
import { IconePiece } from '../composants/IconePiece'
import { Saisie } from '../session'
import { Reprise } from './Reprise'
import type { EcritureCourrierVue, EnvoiMailVue, GestePlan, ImpressionVue, MenuNoeudVue, NouveauVue } from './types'
import { Bloc } from '../composants/Mosaique'
import { Intitule } from '../composants/Vignette'

function retenir(e: MouseEvent): void { e.stopPropagation() }

/** Un geste qu'un dossier du greffe n'a pas : grise, sa raison dans l'info-bulle. */
const refuse = (raison: string | null | undefined) => (raison ? { disabled: true, title: raison } : {})

/** L'ecart garde entre le menu du clic droit et le bord de la fenetre. */
const MARGE_MENU = 8

export function Impression({ vue, plan }: { vue: ImpressionVue, plan: GestePlan }) {
  return (
    <div className="rig-voile rig-voile--haut" onClick={() => plan('fermerImpression')}>
      <div className="rig-impression rig-panneau" onClick={retenir}>
        <Intitule className="rig-kicker">{'Imprimer « '}{vue.libelle}{' »'}</Intitule>{' '}

        <Bloc titre="Où imprimer" teinte="cyan" sujet="Imprimer">
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">File ou imprimante</span>{' '}
            <Liste className="rig-saisie-champ__saisie" valeur={vue.imprimante} changer={(v) => plan('imprimante', v)}>
              {vue.imprimantes.map((i) => <option key={i} value={i}>{i}</option>)}
            </Liste>
          </label>{' '}

          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">File differee</span>{' '}
            <Liste className="rig-saisie-champ__saisie" valeur={vue.file} changer={(v) => plan('fileDifferee', v)}>
              {vue.files.map((f) => <option key={f} value={f}>{f}</option>)}
            </Liste>
          </label>
        </Bloc>{' '}

        <Bloc titre="Comment" teinte="bleu" sujet="Papier">
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Type de papier</span>{' '}
            <Liste className="rig-saisie-champ__saisie" valeur={vue.papier} changer={(v) => plan('papier', v)}>
              {vue.papiers.map((t) => <option key={t} value={t}>{t}</option>)}
            </Liste>
          </label>{' '}

          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Exemplaires</span>{' '}
            <Saisie className="rig-saisie-champ__saisie" type="number" min="1" max="99" quand="change"
                    valeur={String(vue.exemplaires)} changer={(v) => plan('exemplaires', v)} />
          </label>{' '}

          <button className={'rig-bascule ' + (vue.rectoVerso ? 'rig-bascule--actif' : '')}
                  onClick={() => plan('rectoVerso')}>
            <span className="rig-bascule__temoin"></span>{' '}
            <span>Recto-verso</span>
          </button>
        </Bloc>{' '}

        <div className="rig-impression__pied">
          <button className="rig-bouton rig-bouton--fort" onClick={() => plan('lancerImpression')}>Imprimer</button>{' '}
          <button className="rig-bouton" onClick={() => plan('fermerImpression')}>Annuler</button>
        </div>
      </div>
    </div>
  )
}

/** Le canal d'un courrier ; le courriel n'est pas propose a un courrier vide, que l'agent finit dans Word. */
function CanalCourrier({ vue, plan }: { vue: EcritureCourrierVue, plan: GestePlan }) {
  return (
    <Liste className="rig-saisie-champ__saisie" valeur={vue.canal} changer={(v) => plan('courrierCanal', v)}>
      <option value="courrier">Courrier (imprimé)</option>
      {!vue.elements && <option value="courriel">Courriel</option>}
      <option value="lrar">Lettre recommandée avec AR (imprimé La Poste)</option>
      <option value="lr">Lettre recommandée sans AR (imprimé La Poste)</option>
      {vue.envoiAmitel && !vue.elements && <option value="lrar-amitel">Lettre recommandée postée par Amitel</option>}
    </Liste>
  )
}

/**
 * « Écrire » un courrier de la barre d'un dossier du greffe (lot 24 du plan-78e3a1ea) : comme PROC_COURRIER et son tableau d'edition lot 2
 * dans RIG v2, le destinataire et son adresse, le texte d'un courrier libre, puis le canal -- imprime et poste, ou envoye par courriel (son
 * adresse et un modele de courriel du greffe). Le serveur controle tout a l'ecriture ; un refus se dit dans la colonne du document.
 * Le courrier vide n'a que ses cases (la ville et la date, le greffier, la formule, le sceau), cochees au depart comme dans RIG v2 : son texte s'ecrit dans Word.
 * Les zones de plusieurs lignes ne sont pas reecrites pendant la frappe : elles repartent de la session a chaque nouvelle saisie (numero).
 */
export function EcritureCourrier({ vue, plan }: { vue: EcritureCourrierVue, plan: GestePlan }) {
  const parCourriel = vue.canal === 'courriel'
  return (
    <div className="rig-voile rig-voile--haut" onClick={() => plan('fermerCourrier')}>
      <div className="rig-impression rig-panneau" role="dialog" aria-label={'Écrire « ' + vue.libelle + ' »'} onClick={retenir}>
        <Intitule className="rig-kicker">{'Écrire « '}{vue.libelle}{' »'}</Intitule>{' '}
        <div className="rig-apercu__message">{vue.dossier}</div>{' '}
        <Reprise texte={vue.reprise} repartir={() => plan('courrierRepartir')} className="rig-reprise--dans" />

        {(vue.aussi?.length ?? 0) > 0 && (
          <Bloc titre="Éditer aussi" teinte="vert" sujet="Courrier">
            <fieldset className="rig-saisie-cases">
              <legend className="rig-saisie-champ__libelle">Au même destinataire</legend>
              {vue.aussi!.map((e) => (
                <label key={e.code}>
                  <input type="checkbox" checked={e.coche} onChange={() => plan('courrierAussi', e.code)} /> {e.libelle}
                </label>
              ))}
            </fieldset>
          </Bloc>
        )}{' '}

        {vue.elements && (
          <Bloc titre="Le contenu" teinte="orange" sujet="Courrier">
            <fieldset className="rig-saisie-cases">
              <legend className="rig-saisie-champ__libelle">Le courrier porte</legend>
              {vue.elements.map((e) => (
                <label key={e.code}>
                  <input type="checkbox" checked={e.coche} onChange={() => plan('courrierElement', e.code)} /> {e.libelle}
                </label>
              ))}
            </fieldset>
          </Bloc>
        )}{' '}

        {!vue.sansDestinataire && (
          <>
            <Bloc titre="À qui" teinte="violet" sujet="Destinataire">
              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Destinataire</span>{' '}
                <Saisie className="rig-saisie-champ__saisie" placeholder="Désignation du destinataire" valeur={vue.destinataire}
                        changer={(v) => plan('courrierDestinataire', v)} />
              </label>{' '}

              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Adresse</span>{' '}
                <textarea key={'adresse-' + vue.numero} className="rig-saisie-champ__saisie" rows={3} defaultValue={vue.adresse}
                          placeholder={'Une ligne par ligne d\'adresse\n38000 GRENOBLE'} onChange={(e) => plan('courrierAdresse', e.target.value)} />
              </label>
            </Bloc>{' '}

            <Bloc titre={vue.libre ? 'Le texte et l’envoi' : 'L’envoi'} teinte="cyan" sujet="Courrier">
              {vue.libre && (
                <label className="rig-saisie-champ">
                  <span className="rig-saisie-champ__libelle">Texte du courrier</span>{' '}
                  <textarea key={'texte-' + vue.numero} className="rig-saisie-champ__saisie" rows={4} defaultValue={vue.texte}
                            onChange={(e) => plan('courrierTexte', e.target.value)} />
                </label>
              )}{' '}

              <label className="rig-saisie-champ">
                <span className="rig-saisie-champ__libelle">Canal</span>{' '}
                <CanalCourrier vue={vue} plan={plan} />
              </label>{' '}

              {parCourriel && (
                <>
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Adresse du courriel</span>{' '}
                    <Saisie className="rig-saisie-champ__saisie" type="email" placeholder="nom@exemple.fr" valeur={vue.courriel}
                            changer={(v) => plan('courrierCourriel', v)} />
                  </label>{' '}
                  <label className="rig-saisie-champ">
                    <span className="rig-saisie-champ__libelle">Modèle du courriel</span>{' '}
                    <Liste className="rig-saisie-champ__saisie" valeur={vue.modeleCourriel} changer={(v) => plan('courrierModeleCourriel', v)}>
                      <option value="">Choisir un modèle…</option>
                      {vue.modelesCourriel.map((m) => (
                        <option key={m.type} value={m.type}>{m.libelle ? m.type + ' — ' + m.libelle : m.type}</option>
                      ))}
                    </Liste>
                  </label>
                </>
              )}
            </Bloc>{' '}
          </>
        )}{' '}

        {vue.sansDestinataire && (
          <Bloc titre="L’envoi" teinte="cyan" sujet="Courrier">
            <label className="rig-saisie-champ">
              <span className="rig-saisie-champ__libelle">Canal</span>{' '}
              <CanalCourrier vue={vue} plan={plan} />
            </label>
          </Bloc>
        )}{' '}

        <div className="rig-impression__pied">
          <button className="rig-bouton rig-bouton--fort" onClick={() => plan('courrierEcrire')}>Écrire</button>{' '}
          <button className="rig-bouton" onClick={() => plan('fermerCourrier')}>Annuler</button>
        </div>
      </div>
    </div>
  )
}

/** « Envoyer par mail » : destinataire + message type (demande du 15/09/2026, remplace « Transferer »). */
export function EnvoiMail({ vue, plan }: { vue: EnvoiMailVue, plan: GestePlan }) {
  return (
    <div className="rig-voile rig-voile--haut" onClick={() => plan('fermerMail')}>
      <div className="rig-impression rig-panneau" onClick={retenir}>
        <Intitule className="rig-kicker">{'Envoyer par mail « '}{vue.libelle}{' »'}</Intitule>{' '}
        <Reprise texte={vue.reprise} repartir={() => plan('mailRepartir')} className="rig-reprise--dans" />

        <Bloc titre="À qui" teinte="violet" sujet="Destinataire">
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Destinataire</span>{' '}
            <Saisie className="rig-saisie-champ__saisie" type="email" list="rig-mail-destinataires"
                    placeholder="nom@exemple.fr" valeur={vue.destinataire}
                    changer={(v) => plan('destinataire', v)} />{' '}
            <datalist id="rig-mail-destinataires">
              {vue.destinataires.map((d) => <option key={d} value={d}></option>)}
            </datalist>
          </label>
        </Bloc>{' '}

        <Bloc titre="Le message" teinte="cyan" sujet="Courriel">
          <label className="rig-saisie-champ">
            <span className="rig-saisie-champ__libelle">Message</span>{' '}
            <Liste className="rig-saisie-champ__saisie" valeur={String(vue.message)} changer={(v) => plan('message', v)}>
              {vue.messages.map((titre, i) => <option key={i} value={String(i)}>{titre}</option>)}
            </Liste>
          </label>{' '}

          <div className="rig-apercu__message">{vue.corps}</div>
        </Bloc>{' '}

        <div className="rig-impression__pied">
          <button className="rig-bouton rig-bouton--fort" disabled={!vue.peutEnvoyer}
                  onClick={() => plan('envoyerMail')}>Envoyer</button>{' '}
          <button className="rig-bouton" onClick={() => plan('fermerMail')}>Annuler</button>
        </div>
      </div>
    </div>
  )
}

/** Bouton « Nouveau » de l'arbre : on choisit une NATURE, l'element est cree aussitot et se nomme SUR PLACE. */
export function Nouveau({ vue, plan }: { vue: NouveauVue, plan: GestePlan }) {
  return (
    <div className="rig-voile rig-voile--haut" onClick={() => plan('fermerNouveau')}>
      <div className="rig-impression rig-impression--large rig-panneau" onClick={retenir}>
        <Intitule className="rig-kicker">{'Nouvel element dans « '}{vue.cible}{' »'}</Intitule>{' '}
        <div className="rig-natures">
          {vue.natures.map((n) => (
            <button key={n.code} type="button" className="rig-tuile-nature" title={n.titre}
                    onClick={() => plan('ajouterElement', n.code)}>
              <IconePiece nature={n.code} classe="rig-nature__icone" />{' '}
              <span className="rig-nature__titre">{n.titre}</span>
              {n.extension.length > 0 && <span className="rig-nature__ext">{n.extension}</span>}
            </button>
          ))}
        </div>{' '}
        <div className="rig-impression__pied">
          <button className="rig-bouton" onClick={() => plan('fermerNouveau')}>Annuler</button>
        </div>
      </div>
    </div>
  )
}

/**
 * Clic droit dans l'arbre : toutes les operations sur le noeud. D'abord ce qu'on fait
 * de son CONTENU (plan « Vue du dossier », lot 4, 20/11/2026 ; RIG v2 : _Print recursif,
 * _EnvoiDossierParMail, _Copy) : une piece s'ouvre dans une fenetre, s'imprime, s'envoie ;
 * un dossier s'imprime ou s'envoie ENTIER (le nombre de pieces est dit) ; tout noeud se
 * copie, un dossier numerote par son numero. Puis les operations sur l'arbre.
 */
export function MenuNoeud({ vue, plan }: { vue: MenuNoeudVue, plan: GestePlan }) {
  // Un presse-papiers refuse se dit dans le menu, qui reste ouvert ; copie, il se ferme.
  const [copieImpossible, setCopieImpossible] = useState(false)
  const copier = () => {
    void copierTexte(vue.copie).then((ok) => { if (ok) plan('fermerMenu'); else setCopieImpossible(true) })
  }
  // Une fiche, un dossier vide : rien a imprimer ni a envoyer.
  const contenu = vue.estPiece || vue.pieces > 0
  const combien = vue.estPiece ? '' : ' (' + vue.pieces + (vue.pieces === 1 ? ' pièce)' : ' pièces)')
  // Pose sous le pointeur, mais DANS la fenetre : ouvert sur une carte du bas, le menu
  // passait sous son bord et « Supprimer » n'etait plus atteignable (vu en capture,
  // 20/11/2026). Mesure avant d'etre peint, il remonte (ou recule) de ce qui depasse.
  const cadre = useRef<HTMLDivElement>(null)
  const [place, setPlace] = useState({ x: vue.x, y: vue.y })
  useLayoutEffect(() => {
    const menu = cadre.current
    if (menu === null) return
    const { width, height } = menu.getBoundingClientRect()
    setPlace({
      x: Math.max(MARGE_MENU, Math.min(vue.x, window.innerWidth - width - MARGE_MENU)),
      y: Math.max(MARGE_MENU, Math.min(vue.y, window.innerHeight - height - MARGE_MENU)),
    })
  }, [vue.x, vue.y, vue.estPiece, vue.pieces])
  return (
    <>
      <div className="rig-voile rig-voile--transparent" onClick={() => plan('fermerMenu')}
           onContextMenu={(e) => { e.preventDefault(); plan('fermerMenu') }}></div>{' '}
      <div ref={cadre} className="rig-ctx rig-panneau" style={{ left: `${place.x}px`, top: `${place.y}px` }} onClick={retenir}>
        <Intitule className="rig-ctx__titre">{vue.titre}</Intitule>{' '}
        {vue.estPiece && <button className="rig-ctx__item" {...refuse(vue.refus?.detacher)} onClick={() => plan('menuFenetre')}>Ouvrir dans une fenêtre</button>}
        {contenu && <button className="rig-ctx__item" {...refuse(vue.refus?.imprimer)} onClick={() => plan('menuImprimer')}>{'Imprimer' + combien}</button>}
        {contenu && <button className="rig-ctx__item" {...refuse(vue.refus?.envoiMail)} onClick={() => plan('menuEnvoyer')}>{'Envoyer par mail' + combien}</button>}
        <button className="rig-ctx__item" title={vue.copie} onClick={copier}>
          {copieImpossible ? 'Copie impossible' : vue.copieNumero ? 'Copier le n° ' + vue.copie : 'Copier le libellé'}
        </button>
        <div className="rig-ctx__filet"></div>{' '}
        <button className="rig-ctx__item" onClick={() => plan('menuRenommer')}>Renommer</button>
        {!vue.estPiece && (
          <>
            <button className="rig-ctx__item" onClick={() => plan('menuNouveauSous')}>{'Nouvel élément ici…'}</button>{' '}
            <button className="rig-ctx__item" onClick={() => plan('menuDeplier')}>Tout déplier</button>{' '}
            <button className="rig-ctx__item" onClick={() => plan('menuReplier')}>Tout replier</button>
          </>
        )}
        <button className="rig-ctx__item" onClick={() => plan('menuDupliquer')}>Dupliquer</button>{' '}
        <div className="rig-ctx__filet"></div>{' '}
        <button className="rig-ctx__item rig-ctx__item--danger"
                onClick={() => plan('menuSupprimer')}>Supprimer</button>
      </div>
    </>
  )
}
