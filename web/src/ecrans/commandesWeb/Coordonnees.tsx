import { useId, useLayoutEffect, useRef, useState } from 'react'
import { Saisie, type Geste } from '../../session'
import { filtrerSuggestions } from '../../composants/ChampSuggere'
import { usePlaceListe } from '../../composants/placeListe'
import { Bloc } from '../../composants/Mosaique'
import { Intitule } from '../../composants/Vignette'

interface ChampAdresseCw { cle: string; libelle: string; large: boolean; valeur: string }
interface Localite { codeInsee: string; localite: string; codePostal: string }
interface Voie { libelle: string; saisie: string }
export interface CoordonneesCw {
  lectureSeule: boolean
  champs: ChampAdresseCw[]
  lignes: string[]
  alertes: string[]
  adresseCorrigee: boolean
  id?: number | null
  revision?: number
  pays?: { code: string; libelle: string }[] | null
  localites?: Localite[] | null
  voies?: Voie[] | null
  erreur?: string | null
}

type Choix = { libelle: string; valeur: string; insee?: string }
type Changer = (valeur: string, insee?: string) => void

// Même placement et clavier que ChampSuggere. Le serveur classe les voies et conserve le numéro.
// NéoRIG 75b5223b3, CoordonneesDestinataireDialogue.cs:153-209.
function Postal({ ch, choix, changer, disabled }: { ch: ChampAdresseCw; choix: Choix[]; changer: Changer; disabled: boolean }) {
  const champ = useRef<HTMLInputElement | null>(null)
  const liste = useRef<HTMLDivElement>(null)
  const id = useId()
  const [filtre, ouvrir] = useState<string | null>(null)
  const [actif, activer] = useState(-1)
  const libelles = ch.cle === 'Voie' ? choix.map(c => c.libelle) : filtrerSuggestions(choix.map(c => c.libelle), filtre ?? '')
  const options = libelles.map(t => choix.find(c => c.libelle === t)!)
  const ouverte = filtre !== null && options.length > 0
  const { place } = usePlaceListe({ ouverte, voulue: options.length * 32 + 10, cadre: () => champ.current, liste })
  const fermer = () => { ouvrir(null); activer(-1) }
  const prendre = (o: Choix) => { fermer(); changer(o.valeur, o.insee) }
  useLayoutEffect(() => {
    if (ouverte && actif >= 0) document.getElementById(`${id}-${actif}`)?.scrollIntoView?.({ block: 'nearest' })
  }, [ouverte, actif, id])

  return <>
    <Saisie disabled={disabled} className="rig-saisie-champ__saisie" aria-label={ch.libelle} valeur={ch.valeur}
            role="combobox" aria-expanded={ouverte} aria-autocomplete="list" autoComplete="off"
            aria-controls={ouverte ? id : undefined}
            aria-activedescendant={ouverte && options[actif] ? `${id}-${actif}` : undefined}
            changer={v => { ouvrir(v); activer(-1); changer(v) }}
            onFocus={e => { champ.current = e.currentTarget; ouvrir('') }}
            onClick={e => { champ.current = e.currentTarget; ouvrir('') }}
            onBlur={fermer}
            onKeyDown={e => {
              champ.current = e.currentTarget
              if (e.key === 'Escape' && ouverte) { e.preventDefault(); e.stopPropagation(); fermer() }
              if (e.key === 'Enter' && ouverte && options[actif]) { e.preventDefault(); prendre(options[actif]) }
              if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                e.preventDefault()
                if (!ouverte) ouvrir('')
                const n = ouverte ? options.length : choix.length
                if (n) activer(e.key === 'ArrowDown' ? (actif + 1) % n : actif <= 0 ? n - 1 : actif - 1)
              }
            }} />
    {ouverte && <div ref={liste} id={id} role="listbox" aria-label={`Suggestions : ${ch.libelle}`}
                     className="rig-suggestions" style={place} onMouseDown={e => e.preventDefault()}>
      {options.map((o, i) => <div key={o.libelle} id={`${id}-${i}`} role="option"
          className="rig-suggestions__option" aria-selected={i === actif}
          onMouseEnter={() => activer(i)} onClick={e => { e.preventDefault(); prendre(o) }}>
        <span className="rig-suggestions__valeur">{o.libelle}</span>
      </div>)}
    </div>}
  </>
}

export function Coordonnees({ d, geste }: { d: CoordonneesCw; geste: Geste }) {
  const [revision, incrementer] = useState(d.revision ?? 0)
  const [attente, patienter] = useState<CoordonneesCw | null>(null)
  const occupe = attente === d
  const actives = d.revision === revision
  const villes = actives ? d.localites ?? [] : []
  const localites = villes.map(v => ({
    libelle: villes.some(a => a.localite === v.localite && a.codeInsee !== v.codeInsee)
      ? `${v.localite} · ${v.codeInsee}` : v.localite,
    valeur: v.localite, insee: v.codeInsee,
  }))
  const voies = actives ? (d.voies ?? []).map(v => ({ valeur: v.saisie, libelle: v.saisie })) : []
  const envoyer = (nom: string) => {
    if (occupe) return
    patienter(d)
    geste(nom, d.id == null ? null : { id: d.id })
  }
  const fermer = () => { if (!occupe) geste('FermerCoordonnees') }
  function champ(ch: ChampAdresseCw) {
    const cle = ch.cle
    const disabled = d.lectureSeule || occupe || (d.id != null && cle === 'Nom')
    const changer: Changer = (valeur, insee) => {
      if (disabled) return
      if (d.id == null) return geste('Adresse', { cle, valeur })
      incrementer(revision + 1)
      geste('Adresse', { id: d.id, revision: revision + 1, cle, valeur, insee })
    }
    if (!d.lectureSeule && d.id != null && (cle === 'Localite' || cle === 'Voie'))
      return <Postal disabled={disabled} ch={ch} choix={cle === 'Localite' ? localites : voies} changer={changer} />
    if (cle === 'Pays' && d.pays)
      return <select className="rig-saisie-champ__saisie" disabled={disabled} value={ch.valeur} onChange={e => changer(e.target.value)}>
        {!d.pays.some(p => p.code === ch.valeur) && <option value={ch.valeur}>{ch.valeur}</option>}
        {d.pays.map(p => <option key={p.code} value={p.code}>{p.libelle}</option>)}
      </select>
    return <Saisie className="rig-saisie-champ__saisie" disabled={disabled} valeur={ch.valeur} changer={changer} />
  }
  return (
    <div className="rig-voile" onClick={fermer}>
      <div className="rig-tcw__dialogue rig-panneau" role="dialog" aria-label="Coordonnées du destinataire" onClick={(e) => e.stopPropagation()}
           onKeyDown={e => { if (e.key === 'Escape') { e.stopPropagation(); fermer() } }}>
        <Intitule className="rig-tcw__dialogue-titre">Coordonnées du destinataire</Intitule>
        {d.lectureSeule && (
          <div className="rig-tcw__discret">Commande déjà traitée : l'adresse se consulte sans se modifier.</div>
        )}
        <div className="rig-tcw__dialogue-corps">
          <Bloc titre="Le destinataire" teinte="violet" sujet="Destinataire">
            <div className="rig-tcw__adresse rig-bloc__champs">
              {d.champs.map((ch) => (
                <label key={ch.cle} className={`rig-saisie-champ ${ch.large ? 'rig-saisie-champ--pleine' : ''}`}>
                  <span className="rig-saisie-champ__libelle">{ch.libelle}</span>
                  {champ(ch)}
                </label>
              ))}
            </div>
          </Bloc>
          <Bloc titre="Aperçu de l'enveloppe" teinte="bleu" sujet="Courrier">
              <div className="rig-tcw__fenetre-enveloppe">
                {d.lignes.map((l, i) => <div key={i}>{l}</div>)}
              </div>
          </Bloc>
        </div>
        {d.erreur && <div role="alert" className="rig-tcw__message rig-tcw__message--erreur">{d.erreur}</div>}
        {d.alertes.map((a, i) => (
          <div key={i} className="rig-tcw__ligne-statut rig-tcw__ligne-statut--attente">{a}</div>
        ))}
        {d.adresseCorrigee && (
          <div className="rig-tcw__discret">Une adresse corrigée est enregistrée pour cette commande.</div>
        )}
        <div className="rig-tcw__dialogue-pied">
          {!d.lectureSeule && d.adresseCorrigee && (
            <button className="rig-bouton" disabled={occupe} onClick={() => envoyer('RevenirAdresseRecue')}>Revenir à l'adresse reçue</button>
          )}
          {!d.lectureSeule && (
            <button className="rig-bouton rig-bouton--fort" disabled={occupe} onClick={() => envoyer('EnregistrerAdresse')}>Enregistrer l'adresse</button>
          )}
          <button className="rig-bouton" onClick={fermer}>Fermer</button>
        </div>
      </div>
    </div>
  )
}
