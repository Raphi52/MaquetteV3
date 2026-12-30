// LA FICHE D'UN JUGE, a droite de l'ecran « Acteurs » (lot 25 du plan-9ec7f16d, 24/12/2026) : tous les champs de RIG v2 (OPE_EDITION_GJUGE), la
// creation et la suppression. Les champs, leurs sections, leurs longueurs et leurs choix viennent du serveur (Serveur/Socle/EcransMain/FichesJuge.cs),
// qui fait les controles ; seuls les champs changes partent. La saisie commencee revient apres fermeture (useFicheModifiee).

import { useEffect, useState } from 'react'
import { FicheLaterale } from '../composants/ListeModerne'
import { appeler } from '../pont'
import { AvisCroises, ChampTenu, enErreurs } from './formes/entreTemps'
import { choixDe, useFicheModifiee } from './ficheModifiee'
import { Annonce, ZoneSaisir, useErreurs, type CompteRendu, type ResultatGesteVue } from './formes/commun'
import { Bloc, Mosaique } from '../composants/Mosaique'
import { blocsLarges, famillesDe } from '../composants/blocs'

interface ChampJuge {
  titre: string; section: string; nature: 'texte' | 'date' | 'case' | 'choix'; taille: number | null; obligatoire: boolean; valeur: string
  choix: { code: string; libelle: string }[]
}
interface VueFicheJuge { mode: string; message: string | null; fiche: { id: number; champs: ChampJuge[] } | null }

type Valeurs = Record<string, string>
const valeursDe = (champs: ChampJuge[]): Valeurs => Object.fromEntries(champs.map((c) => [c.titre, c.valeur]))

/** `id` 0 : un juge a creer. `ecrit` : le juge enregistre ou cree (son numero), ou supprime (null) ; l'ecran relit sa liste. */
export function FicheJuge({ id, nom, precisions, fermer, ecrit }: {
  id: number; nom: string; precisions: string; fermer: () => void; ecrit: (id: number | null, message: string) => void | Promise<void>
}) {
  const [vue, setVue] = useState<VueFicheJuge | null>(null)
  const [lecture, setLecture] = useState(0)
  useEffect(() => {
    let perime = false
    void appeler<VueFicheJuge>('FicheJuge.Lire', id)
      .then((v) => { if (!perime) setVue(v) })
      .catch(() => { if (!perime) setVue({ mode: 'erreur', message: "La fiche du juge n'a pas pu être lue.", fiche: null }) })
    return () => { perime = true }
  }, [id, lecture])
  const champs = vue?.fiche?.id === id ? vue.fiche.champs : []
  const tenue = useFicheModifiee<Valeurs>(id === 0 ? 'juge neuf' : `juge ${id}`, champs.length > 0 ? valeursDe(champs) : null)
  const { fiche, commencee, changer, oublier } = tenue
  const [annonce, setAnnonce] = useState<CompteRendu>(null)
  const [envoi, setEnvoi] = useState(false)
  const [aConfirmer, setAConfirmer] = useState(false)
  const rouges = useErreurs()
  const choix = choixDe(tenue, { libelles: Object.fromEntries(champs.map((c) => [c.titre, c.titre])), choisi: () => setAnnonce(null) })
  const enRouge = enErreurs(choix)

  async function envoyer(geste: () => Promise<ResultatGesteVue>, supprime: boolean) {
    setEnvoi(true)
    try {
      const r = await geste()
      setAnnonce(r.fait || r.sansEcrivain ? r.message : { refus: r.message })
      // Le serveur nomme un champ « Section › Titre ».
      rouges.poser(Object.fromEntries((r.erreurs ?? []).map((e) => [e.champ.slice(e.champ.lastIndexOf('› ') + 2), e.message])))
      if (!r.fait) return
      oublier()
      await ecrit(supprime ? null : Number(r.ids[0] ?? id), r.message)
      if (!supprime && id !== 0) setLecture((n) => n + 1)
    } catch {
      setAnnonce({ refus: "Le pont n'a pas répondu : rien n'est enregistré." })
    } finally {
      setEnvoi(false)
      setAConfirmer(false)
    }
  }
  function enregistrer() {
    if (!fiche || rouges.retenir(choix, setAnnonce)) return
    const avant = valeursDe(champs)
    const saisis = Object.fromEntries(Object.entries(fiche).filter(([k, v]) => id === 0 ? v !== '' : v !== avant[k]))
    void envoyer(() => appeler<ResultatGesteVue>('FicheJuge.Enregistrer', id, saisis), false)
  }

  const poser = (titre: string, valeur: string) => { rouges.retirer(titre); changer((f) => ({ ...f, [titre]: valeur })) }
  const champ = (c: ChampJuge) => {
    const valeur = fiche?.[c.titre] ?? ''
    if (c.nature === 'case')
      return (
        <button key={c.titre} type="button" className={`rig-bascule${valeur === 'oui' ? ' rig-bascule--actif' : ''}`} aria-pressed={valeur === 'oui'}
                onClick={() => poser(c.titre, valeur === 'oui' ? '' : 'oui')}>
          <span className="rig-bascule__temoin"></span><span>{c.titre.replace(/^Signature /, '')}</span>
        </button>
      )
    return (
      <ChampTenu key={c.titre} libelle={c.titre} pleine={/mail/i.test(c.titre)} requis={c.obligatoire} erreur={rouges.erreurs[c.titre] ?? enRouge[c.titre]}>{(controle) =>
        c.nature === 'choix' ? (
          <select {...controle} value={valeur} onChange={(e) => poser(c.titre, e.target.value)}>
            {!c.choix.some((x) => x.code === valeur) && <option value={valeur}>{valeur}</option>}
            {!c.obligatoire && valeur !== '' && <option value=""></option>}
            {c.choix.map((x) => <option key={x.code} value={x.code}>{x.libelle}</option>)}
          </select>
        ) : (
          <input {...controle} type={c.nature === 'date' ? 'date' : 'text'} value={valeur} maxLength={c.taille ?? undefined} onChange={(e) => poser(c.titre, e.target.value)} />
        )}</ChampTenu>
    )
  }

  const sections = [...new Set(champs.map((c) => c.section))]
  const familles = famillesDe(sections)
  const larges = blocsLarges(sections.map((section) => ({ champs: champs.filter((c) => c.section === section).length })))

  const actions = aConfirmer
    ? [{ libelle: 'Oui, supprimer ce juge', fort: true, desactive: envoi, agir: () => void envoyer(() => appeler<ResultatGesteVue>('FicheJuge.Supprimer', id), true) },
       { libelle: 'Non', desactive: envoi, agir: () => { setAConfirmer(false); setAnnonce(null) } }]
    : [{ libelle: id === 0 ? 'Créer le juge' : 'Enregistrer', fort: true, desactive: envoi || !fiche, agir: enregistrer },
       ...(commencee ? [{ libelle: 'Abandonner la saisie', desactive: envoi, agir: () => { oublier(); rouges.poser({}); setAnnonce(null) } }] : []),
       ...(id === 0 ? [] : [{ libelle: 'Supprimer', desactive: envoi || !fiche, agir: () => { setAConfirmer(true); setAnnonce('Voulez-vous vraiment supprimer ce juge ?') } }])]

  return (
    <FicheLaterale nom={nom} precisions={precisions} fermer={fermer} actions={actions}>
      <div ref={rouges.racine} data-saisie-tenue="">
        <AvisCroises choix={choix} />
        <Annonce texte={annonce ?? (vue && !vue.fiche && vue.message ? { refus: vue.message } : null)} />
        <Mosaique>
          {sections.map((section, i) => {
            const siens = champs.filter((c) => c.section === section)
            return (
              <Bloc key={section} titre={section} teinte={familles[i]!.teinte} large={larges[i]}>
                <ZoneSaisir titre={section} nombre={siens.length}>{siens.map(champ)}</ZoneSaisir>
              </Bloc>
            )
          })}
        </Mosaique>
      </div>
    </FicheLaterale>
  )
}
