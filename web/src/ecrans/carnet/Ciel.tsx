// LE CIEL DU CARNET (conv-2629) : React pose les boutons (une planete par ecran de RIG, une lune par demande), scene.ts
// dessine l'espace et les fait glisser dessus. Sans WebGL, les memes boutons se rangent a plat (Jarvitel.css, data-plat) :
// rien de ce qu'on lit ou decide ici ne depend du dessin.
import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { lireCapture } from './captures'
import type { Ciel as Scene } from './scene'
import { aAccorder, anneaux, decompte, extrait, fil, libelles, lunes, nomsDesAnneaux, statut, type Monde } from './modele'

export const sansWebGL = () => typeof WebGL2RenderingContext === 'undefined'

interface Proprietes {
  mondes: Monde[], ici: string | null, choisie: string | null, sobre: boolean
  choisirMonde: (monde: Monde) => void, choisir: (fil: string) => void
  children: ReactNode
}

export function Ciel({ mondes, ici, choisie, sobre, choisirMonde, choisir, children }: Proprietes) {
  const racine = useRef<HTMLDivElement>(null)
  const scene = useRef<Scene | null>(null)
  const [prete, annoncer] = useState(false)
  const [plat, aplatir] = useState(sansWebGL)
  const vue = useMemo(() => ({
    ici, choisie, mondes: mondes.map(m => ({ nom: m.nom, anneau: m.anneau, lunes: lunes(m, choisie).map(v => ({ fil: fil(v), etat: statut(v) })) })),
  }), [mondes, ici, choisie])

  useEffect(() => {
    if (plat) return
    let parti = false
    void import('./scene').then(({ creerCiel }) => {
      if (parti || !racine.current) return
      scene.current = creerCiel(racine.current, sobre)
      annoncer(true)
    }).catch(() => { if (!parti) aplatir(true) })
    return () => {
      parti = true
      scene.current?.detruire()
      scene.current = null
      annoncer(false)
    }
  }, [plat, sobre])
  useEffect(() => { if (prete) scene.current?.montrer(vue) }, [prete, vue])

  // Une planete porte la derniere capture recue de son ecran.
  const habits = JSON.stringify(mondes.flatMap(m => {
    const v = m.demandes.find(x => x.demande.message.capture)
    return v ? [[m.nom, fil(v)]] : []
  }))
  useEffect(() => {
    if (!prete) return
    let parti = false
    for (const [nom, id] of JSON.parse(habits) as [string, string][]) void lireCapture(id).then(source => {
      if (parti || !source) return
      const image = new Image()
      image.onload = () => { if (!parti) scene.current?.habiller(nom, image) }
      image.src = source
    })
    return () => { parti = true }
  }, [prete, habits])

  const attente = mondes.reduce((n, m) => n + m.demandes.filter(aAccorder).length, 0)
  return <div className="jv-ciel" ref={racine} data-plat={plat || undefined} data-dense={mondes.length > 6 || undefined}>
    <canvas aria-hidden="true" />
    <svg aria-hidden="true"><path data-lien /></svg>
    <div className="jv-zone" data-zone />
    <div className="jv-astres">
      <div className="jv-soleil" data-soleil><b>{attente}</b>à accorder</div>
      {anneaux.map(a => <span key={a} className="jv-anneau" data-anneau={a} aria-hidden="true">{nomsDesAnneaux[a]}</span>)}
      {mondes.map(m => <div key={m.nom} className="jv-monde" role="group" aria-label={m.nom}>
        <button type="button" className="jv-planete" data-monde={m.nom} aria-pressed={m.nom === ici} onClick={() => choisirMonde(m)}>
          <em><b>{m.nom}</b><span>{decompte(m).map(x => <i key={x.etat} data-etat={x.etat}>{x.texte}</i>)}</span></em>
        </button>
        {lunes(m, choisie).map(v => <button key={fil(v)} type="button" className="jv-lune" data-lune={fil(v)} data-etat={statut(v)}
          aria-pressed={fil(v) === choisie} aria-label={libelles[statut(v)] + ' : ' + v.demande.message.texte} onClick={() => choisir(fil(v))}>
          <em>{extrait(v.demande.message.texte)}</em></button>)}
      </div>)}
    </div>
    {children}
  </div>
}
