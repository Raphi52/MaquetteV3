// LA COLONNE DE DROITE de la vue du dossier : le FIL en haut, l'HISTORIQUE des
// pieces dessous, sans onglets (proposition 3 « Colonne de numeros » du /draft du
// 03/12/2026, conv-2344 : « dans la right bar on garde que l'historique et le Fil,
// fil au dessus de l'historique »).
//   - Fil : les notes ecrites sur le dossier et les valeurs changees dans le
//     formulaire, du plus ancien au plus recent, et le champ pour ecrire ;
//   - Historique : les pieces datees de l'affaire, la piece ouverte marquee.
// EN COURS et RESTE A FAIRE, autrefois dans un onglet Suivi, se deroulent sous la
// pastille des points a corriger de l'entete (Visionneuse.tsx) : ce fichier garde
// leurs composants. Le REPLI a droite est tenu par le C# (SuiviReplie) : la colonne
// du corps change.

import { useEffect, useRef } from 'react'
import type { KeyboardEvent } from 'react'
import { useBrouillon } from '../brouillons'
import { HistoriqueDossier, type AvisPiecesVue } from './Historique'
import type {
  EnCoursDossierVue, GestePlan, LienDefautVue, MessageFilVue, PieceHistoriqueVue, TravailDossierVue,
} from './types'

export interface ProprietesSuivi {
  /** Le numero de l'affaire : le message commence dans son Fil l'attend quand on la quitte. */
  numero?: string
  historique: PieceHistoriqueVue[]
  /** Où en est la lecture des pièces d'un dossier du greffe ; rien quand elles sont là. */
  avisPieces?: AvisPiecesVue | null
  fil: MessageFilVue[]
  /** Repliee a droite (geste « suiviReplier ») : il n'en reste qu'un rail pour la rouvrir. */
  replie?: boolean
  /** Une affaire de démonstration, dont le formulaire écrit dans le fil ; un dossier du greffe est en lecture seule (Pont/PlanTravailVue.cs, Exemple). */
  exemple?: boolean
  plan: GestePlan
}

/** « 4 en cours, dont 1 hors delai » : l'infobulle du nombre d'« En cours ». */
export function titreEnCours(e: EnCoursDossierVue): string {
  const n = e.travail.length
  return n + ' en cours' + (e.horsDelai > 0 ? ', dont ' + e.horsDelai + ' hors delai' : '')
}

const titreMessages = (n: number) => n + (n === 1 ? ' message' : ' messages')

export function SuiviDossier({ numero = '', historique, avisPieces = null, fil, replie = false, exemple = true, plan }: ProprietesSuivi) {
  // REPLIEE A DROITE (demande du 19/11/2026) : un rail, tout entier bouton pour la
  // rouvrir, qui garde le nombre de messages du fil. Les points a corriger ne sont
  // plus ici : la pastille de l'entete les montre, colonne repliee ou non.
  if (replie) {
    return (
      <aside className="rig-vged__suivi rig-vged__suivi--replie" aria-label="Fil et historique du dossier">
        <button type="button" className="rig-suivi__rouvrir rig-panneau" title="Rouvrir le fil et l'historique"
                aria-label="Rouvrir le fil et l'historique" onClick={() => plan('suiviDeplier')}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M15 6l-6 6 6 6"></path></svg>
          <span className="rig-suivi__rouvrir-libelle">Fil</span>
          {fil.length > 0 && <b className="rig-suivi__nombre" title={titreMessages(fil.length)}>{fil.length}</b>}
        </button>
      </aside>
    )
  }
  return (
    <aside className="rig-vged__suivi" aria-label="Fil et historique du dossier">
      <FilDossier numero={numero} messages={fil} exemple={exemple} plan={plan} />
      <HistoriqueDossier pieces={historique} avis={avisPieces} plan={plan} />
    </aside>
  )
}

/** Le nom d'une nature de ligne, en tete de la ligne. */
const NATURES: Record<string, string> = { dem: 'Demande', cmd: 'Commande web', cou: 'Courrier', doc: 'Acte' }

/**
 * EN COURS sur l'affaire : le travail qui la porte, le plus urgent d'abord (un clic
 * ouvre son ecran pour ce dossier, geste « enCoursOuvrir »), puis les derniers gestes.
 */
export function EnCoursDossier({ enCours, plan }: { enCours: EnCoursDossierVue, plan: GestePlan }) {
  const { travail, activite } = enCours
  return (
    <section className="rig-encours" aria-label="En cours sur le dossier">
      <div className="rig-suivi__titre" title={travail.length > 0 ? titreEnCours(enCours) : undefined}>
        En cours · {travail.length}
      </div>
      {travail.length === 0
        ? <div className="rig-suivi__vide">Rien en cours sur ce dossier.</div>
        : (
          <ul className="rig-encours__liste">
            {travail.map((t, i) => <LigneEnCours key={t.nature + t.numero + i} t={t} plan={plan} />)}
          </ul>
        )}
      {activite.length > 0 && (
        <>
          <div className="rig-suivi__titre rig-encours__sous-titre">Dernieres actions</div>
          <ol className="rig-encours__activite">
            {activite.map((a, i) => (
              <li key={i} className="rig-encours__geste">
                <span><b>{a.agent}</b> {a.verbe} {a.objet}</span>
                <span className="rig-encours__quand">{a.depuis}</span>
              </li>
            ))}
          </ol>
        </>
      )}
    </section>
  )
}

/** Une ligne d'« En cours » : nature, numero, etat, titre, delai ; puis qui s'en occupe et « M'attribuer ». */
function LigneEnCours({ t, plan }: { t: TravailDossierVue, plan: GestePlan }) {
  const corps = (
    <>
      <span className="rig-encours__tete">
        <span className="rig-encours__nature">{NATURES[t.nature] ?? t.nature}</span>
        <span className="rig-encours__numero">{t.numero}</span>
        <span className={'rig-encours__etat' + (t.ton ? ' rig-encours__etat--' + t.ton : '')}>{t.etat}</span>
      </span>
      <span className="rig-encours__titre" title={t.detail}>{t.titre}</span>
      {t.delai && <span className="rig-encours__delai">{t.delai}</span>}
    </>
  )
  return (
    <li className={'rig-encours__ligne' + (t.ton === 'al' ? ' rig-encours__ligne--alerte' : '')}>
      <span className={'rig-filet-v rig-filet-v--' + t.filet} aria-hidden="true"></span>
      <div className="rig-encours__corps">
        {/* L'ecran de la ligne s'ouvre POUR ce dossier (l'onglet retient l'affaire) ; sans
            ecran ouvrable ici (perimetre du login, onglet sorti), la ligne se lit seulement. */}
        {t.ecranLibelle
          ? (
            <button type="button" className="rig-encours__ouvrir" title={'Ouvrir l\'ecran ' + t.ecranLibelle + ' pour ce dossier'}
                    onClick={() => plan('enCoursOuvrir', { nature: t.nature, numero: t.numero })}>
              {corps}
            </button>
          )
          : <div className="rig-encours__ouvrir rig-encours__ouvrir--fixe">{corps}</div>}
        <div className="rig-encours__pied">
          {t.qui
            ? (
              <span className="rig-encours__qui" title={t.aMoi ? 'A moi' : t.qui.nom + ' s\'en occupe'}>
                <span className={'rig-encours__avatar' + (t.aMoi ? ' rig-encours__avatar--moi' : '')} aria-hidden="true">{t.qui.initiales}</span>
                {t.qui.signature}
              </span>
            )
            : <span className="rig-encours__qui rig-encours__qui--personne">Personne</span>}
          {t.attribuable && (
            <button type="button" className="rig-encours__attribuer" title="Passer cette demande a mon nom"
                    onClick={() => plan('paletteAttribuer', { numero: t.numero, signature: null })}>
              M'attribuer
            </button>
          )}
        </div>
      </div>
    </li>
  )
}

/** RESTE A FAIRE : les points a corriger, une ligne par etape ; un clic ouvre l'etape. Deroule sous la pastille de l'entete. */
export function ResteAFaire({ liens, plan }: { liens: LienDefautVue[], plan: GestePlan }) {
  return (
    <section className="rig-reste" aria-label="Reste a faire">
      <div className="rig-suivi__titre">Reste a faire · {liens.length}</div>
      {liens.length === 0
        ? <div className="rig-suivi__vide">Rien a corriger.</div>
        : (
          <ul className="rig-reste__liste">
            {liens.map((l, i) => (
              <li key={i}>
                <button type="button" className={'rig-reste__ligne' + (l.refuse ? ' rig-reste__ligne--refuse' : '')}
                        title={l.titre}
                        onClick={() => plan('allerAuDefautBandeau', { etape: l.indexEtape, fiche: l.fiche })}>
                  <span className="rig-reste__case" aria-hidden="true"></span>
                  <span className="rig-reste__etape">{l.etape}{l.suffixe}</span>
                  <span className="rig-reste__nombre">{l.nombre}{l.nombre === 1 ? ' point' : ' points'}</span>
                </button>
              </li>
            ))}
          </ul>
        )}
    </section>
  )
}

/**
 * Le fil : son entete (replier la colonne, puis le titre), les messages, puis le
 * champ pour ecrire (Entree envoie, Maj+Entree passe a la ligne).
 */
export function FilDossier({ numero = '', messages, exemple = true, plan }:
  { numero?: string, messages: MessageFilVue[], exemple?: boolean, plan: GestePlan }) {
  // Range par affaire, sous le code de son onglet (Application.tsx) : il revient avec elle, et ne passe pas dans une autre.
  const [texte, setTexte] = useBrouillon(`AFFAIRE:${numero}\u0000fil`, '')
  const liste = useRef<HTMLOListElement>(null)
  // Le dernier message en vue, a l'ouverture de l'affaire et a chaque nouveau message.
  useEffect(() => {
    const l = liste.current
    if (l) l.scrollTop = l.scrollHeight
  }, [messages.length])
  const envoyer = () => {
    if (texte.trim().length === 0) return
    plan('filEcrire', texte)
    setTexte('')
  }
  const touche = (e: KeyboardEvent<HTMLTextAreaElement>) => {
    if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); envoyer() }
  }
  return (
    <section className="rig-fil rig-panneau" aria-label="Fil">
      {/* Le bouton de repli DANS la carte, au bord INTERIEUR : le miroir de celui de
          l'arbre, au bout de son entete (demande du 05/12/2026, conv-2379 : pose
          au-dessus de la carte, il la decalait vers le bas, en escalier avec l'arbre). */}
      <div className="rig-fil__entete">
        <button type="button" className="rig-suivi__replier" title="Replier le fil et l'historique a droite"
                aria-label="Replier le fil et l'historique" onClick={() => plan('suiviReplier')}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 6l6 6-6 6"></path></svg>
        </button>
        <div className="rig-suivi__titre" title={messages.length > 0 ? titreMessages(messages.length) : undefined}>
          Fil <b>{messages.length}</b>
        </div>
      </div>
      {messages.length === 0
        ? <div className="rig-suivi__vide rig-fil__vide">{exemple
            ? "Aucun message sur ce dossier. Une note écrite ici reste attachée au dossier ; les valeurs changées dans le formulaire s'y ajoutent seules."
            : 'Aucun message sur ce dossier. Une note écrite ici reste attachée au dossier.'}</div>
        : (
          <ol className="rig-fil__liste" ref={liste}>
            {messages.map((m, i) => (
              <li key={i} className={'rig-fil__message' + (m.modification ? ' rig-fil__message--modif' : '')}>
                <span className="rig-fil__avatar" aria-hidden="true">{m.initiales}</span>
                <div className="rig-fil__corps">
                  <div className="rig-fil__tete">
                    {m.modification
                      ? <span><b>{m.auteur}</b>{' a modifié '}<b>{m.champ}</b></span>
                      : <b>{m.auteur}</b>}
                    <span className="rig-fil__quand">{m.quand}</span>
                  </div>
                  {m.modification
                    ? (
                      <div className="rig-fil__diff">
                        <s>{m.avant}</s>{' → '}<b>{m.apres}</b>
                      </div>
                    )
                    : <div className="rig-fil__bulle">{m.texte}</div>}
                </div>
              </li>
            ))}
          </ol>
        )}
      <div className="rig-fil__saisie">
        <textarea className="rig-fil__champ" rows={2} placeholder="Écrire au fil…" aria-label="Écrire au fil"
                  value={texte} onChange={(e) => setTexte(e.target.value)} onKeyDown={touche}></textarea>
        <button type="button" className="rig-bouton rig-bouton--fort rig-fil__envoyer"
                disabled={texte.trim().length === 0} onClick={envoyer}>Envoyer</button>
      </div>
    </section>
  )
}
