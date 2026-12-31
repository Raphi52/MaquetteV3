// LE BATEAU D'UNE INSCRIPTION (plan-502d009e, lot 7, 30/12/2026) : il se cherche dans « Bateaux et navires », la saisie n'en garde que le numero ; ses coproprietaires se designent d'un clic
// comme debiteurs. Le serveur relie le debiteur a sa part (EcrivainInscriptionsEndettement.Bateau.cs).
import { useContext, useEffect, useState } from 'react'
import { champLu, OuvrirEcran, type FicheVue, type VueLignesEcran } from '../formes/commun'
import { lireLignes, type LigneEditable } from '../formes/ListeEditable'
import { REGISTRE, Recherche, estPhysique, identiteDe } from './Personnes'
import { chercher, lireFiche, sansEspace, type Identite } from './inscription'

const BATEAUX = 'PROC_BATEAU'
interface Connu { numero: string; nom: string; port: string; parts: readonly LigneEditable[] }
const connuDe = (l: VueLignesEcran['lignes'][number], fiche: FicheVue | null): Connu => ({
  numero: l.valeurs?.[0] ?? '', nom: l.nom, port: l.valeurs?.[2] ?? '', parts: lireLignes(champLu(fiche, 'Copropriété', 'Copropriétaires')?.valeur ?? ''),
})
const nomDe = (p: LigneEditable) => [p['Prénoms'], p['Nom ou raison sociale']].filter(Boolean).join(' ')

export function ChoixBateau({ navire, numero, erreur, changer, designer }: {
  navire: boolean; numero: string; erreur: string | undefined; changer: (numero: string) => void
  /** Le coproprietaire devient debiteur : son dossier au registre s'il y est, sinon ce que la fiche du navire sait de lui. */
  designer: (gestion: string, identite: Identite, valeurs: LigneEditable) => void
}) {
  const ouvrirEcran = useContext(OuvrirEcran)
  const [connu, poserConnu] = useState<Connu | null>(null)
  const nature = navire ? 'Navire' : 'Bateau fluvial'
  const lu = connu?.numero === numero ? connu : null
  useEffect(() => {
    if (numero === '' || lu) return
    let vivant = true
    void (async () => {
      const l = (await chercher(BATEAUX, numero, { Nature: nature })).lignes.find((x) => x.valeurs?.[0] === numero && !!x.id)
      const fiche = l ? await lireFiche(BATEAUX, l.groupe, l.id!) : null
      if (vivant && l) poserConnu(connuDe(l, fiche))
    })().catch(() => {})
    return () => { vivant = false }
  }, [numero, nature, lu])

  const prendre = async (p: LigneEditable) => {
    const siren = sansEspace(p['SIREN'] ?? '')
    const identite: Identite = { nom: nomDe(p), siren, adresse: [p['Adresse'], p['Code postal'], p['Ville']].filter(Boolean).join(' '), radie: false }
    if (siren !== '') {
      const l = await chercher(REGISTRE, siren, {}).then((v) => v.lignes.find((x) => x.groupe === 'Dossier RCS' && !!x.id), () => undefined)
      if (l) {
        const { gestion, ...i } = identiteDe(l, await lireFiche(REGISTRE, l.groupe, l.id!).catch(() => null))
        if (gestion !== '' && sansEspace(i.siren) === siren) { designer(gestion, i, {}); return }
      }
    }
    const physique = estPhysique(p['Civilité'])
    designer('', identite, {
      Nom: p['Nom ou raison sociale'] ?? '', ...(physique ? { Civilité: p['Civilité'] ?? '', Prénoms: p['Prénoms'] ?? '' } : { 'Forme juridique': p['Forme juridique'] ?? '', SIREN: siren }),
      Adresse: p['Adresse'] ?? '', 'Code postal': p['Code postal'] ?? '', Ville: p['Ville'] ?? '',
    })
  }

  if (numero === '') return <>
    <Recherche key={nature} libelle={navire ? 'Chercher le navire' : 'Chercher le bateau'} invite={navire ? 'Nom ou numéro d’enregistrement du navire' : 'Nom ou immatriculation du bateau'} procedure={BATEAUX} criteres={{ Nature: nature }}
               rien={navire ? 'Aucun navire ne répond : créez d’abord sa fiche.' : 'Aucun bateau ne répond : créez d’abord sa fiche.'}
               choisir={(l, fiche) => { poserConnu(connuDe(l, fiche)); changer(l.valeurs?.[0] ?? '') }} />
    {erreur && <p className="rig-insm__alerte" role="alert">{erreur}</p>}
    {ouvrirEcran && <div><button type="button" className="rig-insc__lien" onClick={() => ouvrirEcran({ code: BATEAUX, groupe: navire ? 'Navires' : 'Bateaux fluviaux', id: 'nouveau', nom: 'Nouveau bateau' })}>{navire ? 'Créer la fiche du navire' : 'Créer la fiche du bateau'}</button></div>}
  </>
  return <>
    <div className="rig-insc__choisi">
      <div><b>{lu?.nom || `${nature} ${numero}`}</b><span>{[`${navire ? 'N° d’enregistrement' : 'Immatriculation'} ${numero}`, lu?.port].filter(Boolean).join(' · ')}</span></div>
      <button type="button" className="rig-lm-outil" onClick={() => changer('')}>Changer de bateau</button>
    </div>
    {erreur && <p className="rig-insm__alerte" role="alert">{erreur}</p>}
    {lu && lu.parts.length > 0 && <>
      <p className="rig-insc__note">Copropriétaires : choisissez celui ou ceux que l’inscription vise, ils deviennent débiteurs.</p>
      {lu.parts.map((p, i) => (
        <div key={p.id ?? i} className="rig-insc__choisi">
          <div><b>{nomDe(p)}</b><span>{[`${p['Part (%)']} %`, p['Gérant'] === 'oui' && 'gérant', p['SIREN'] && `SIREN ${p['SIREN']}`].filter(Boolean).join(' · ')}</span></div>
          <button type="button" className="rig-lm-outil" aria-label={`Désigner débiteur : ${nomDe(p)}`} onClick={() => void prendre(p)}>Désigner débiteur</button>
        </div>
      ))}
    </>}
  </>
}
