// LA PAGE « HORS DU GREFFE » : ce que la recherche ouvre quand on clique une ligne « Hors du greffe » (FIBEN, Interdits de
// gerer, Beneficiaires effectifs), dans la palette Ctrl K ou la page « Recherche » (10/12/2026). Avant, la ligne copiait
// le SIREN, ou ne faisait rien. Sans origine RIG v2 : cette page est nee dans la V3.
//
// Aucun de ces fichiers n'est branche : la page le dit pour chacun, sans rien inventer, et donne ce qui se fait deja pour
// la societe -- son dossier quand la recherche le connait, la copie de son SIREN, l'ecran de RIG qui tient, cote greffe,
// ce que le fichier concerne. Le C# (Pont/PlanTravailHorsGreffe.cs) dit la societe, les fichiers et ces ecrans ; cet
// ecran ne fait que les montrer et remonter les gestes (« ouvrirNumero », « ouvrirCode »).

import { useState } from 'react'
import type { GestePlan, HorsGreffeVue } from '../plan/types'
import { Intitule } from '../composants/Vignette'

export interface ProprietesEcranHorsGreffe {
  vue: HorsGreffeVue | null
  plan: GestePlan
}

export function EcranHorsGreffe({ vue, plan }: ProprietesEcranHorsGreffe) {
  const [copie, poserCopie] = useState(false)
  if (!vue) return <div className="rig-nonmaq"></div>
  const societe = vue.siren.length > 0
  const copierSiren = () => {
    void navigator.clipboard?.writeText(vue.siren).catch(() => undefined)
    poserCopie(true)
  }

  return (
    <div className="rig-proc__corps rig-proc__corps--simple">
      <section className="rig-hg rig-zone rig-zone--defile rig-panneau">
        <Intitule className="rig-zone__titre">Hors du greffe</Intitule>
        {societe
          ? <>
              {/* Sans nom (un SIREN tape seul), le titre dit deja le SIREN : la ligne ne le repete pas. */}
              <div className="rig-nonmaq__titre">{vue.nom || `SIREN ${vue.siren}`}</div>
              <div className="rig-hg__societe">
                {vue.nom && <span>SIREN <b>{vue.siren}</b></span>}
                {vue.numero && <span>dossier <b>{vue.numero}</b></span>}
                {vue.numero && (
                  <button type="button" className="rig-bouton" onClick={() => plan('ouvrirNumero', vue.numero)}>Ouvrir le dossier</button>
                )}
                <button type="button" className="rig-bouton rig-bouton--plat" onClick={copierSiren}>
                  {copie ? 'SIREN copie' : 'Copier le SIREN'}
                </button>
              </div>
            </>
          : <>
              <div className="rig-nonmaq__titre">Aucune societe choisie</div>
              <p className="rig-nonmaq__texte">
                Cherche une societe dans la barre de recherche (ou Ctrl K), puis clique une de ses lignes « Hors du greffe ».
              </p>
            </>}

        <ul className="rig-hg__sources" aria-label="Fichiers hors du greffe">
          {vue.sources.map((s) => (
            <li key={s.code} className={'rig-hg__source' + (s.code === vue.choisie ? ' rig-hg__source--choisie' : '')}
                aria-current={s.code === vue.choisie ? 'true' : undefined}>
              <div className="rig-hg__tete">
                <b>{s.nom}</b>
                <span className="rig-palette__etat">a brancher</span>
              </div>
              <div className="rig-nonmaq__texte rig-hg__objet">{s.objet}</div>
              <div className="rig-nonmaq__texte rig-nonmaq__texte--sourd">
                Pas encore branche : RIG V3 n interroge pas ce fichier{societe ? ' pour cette societe' : ''}.
              </div>
              {s.ecran && (
                <div className="rig-hg__ecran">
                  <span className="rig-nonmaq__texte--sourd">Dans RIG :</span>
                  <button type="button" className="rig-bouton rig-bouton--plat" onClick={() => plan('ouvrirCode', s.ecran)}>
                    {s.ecranLibelle}
                  </button>
                </div>
              )}
            </li>
          ))}
        </ul>
      </section>
    </div>
  )
}
