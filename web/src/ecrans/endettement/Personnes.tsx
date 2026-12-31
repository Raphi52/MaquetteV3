// QUI EST DANS L'INSCRIPTION (plan-502d009e, lot 2, 30/12/2026) : la recherche d'un debiteur au registre ou d'un creancier au repertoire du greffe, et les personnes suivantes, une carte chacune.
import { useEffect, useId, useRef, useState, type ReactNode } from 'react'
import type { ChampEcranVue, ChoixEcranVue } from '../../plan/types'
import { DELAI_RECHERCHE, champLu, type FicheVue, type VueLignesEcran } from '../formes/commun'
import { Cellule, ecrireLignes, lireLignes, type LigneEditable } from '../formes/ListeEditable'
import { type Identite, chercher, decouperAdresse, lireFiche, sansEspace, villePropre } from './inscription'

/** Une ligne trouvee, et l'ecran qui l'a rendue (sa fiche s'y relit). */
type LigneTrouvee = VueLignesEcran['lignes'][number] & { de?: string }

/** Une recherche dans la base du greffe, sur un ecran ou plusieurs (« A B ») : l'agent tape, choisit, et l'ecran remplit. Entree prend le premier resultat. */
export function Recherche({ libelle, invite, procedure, criteres, retenir, choisir, rien, refuse }: {
  libelle: string; invite: string; procedure: string; criteres: Readonly<Record<string, string>>; retenir?: (l: LigneTrouvee) => boolean
  choisir: (l: LigneTrouvee, fiche: FicheVue | null) => void; rien: string
  /** Le champ en rouge et l'id de son message. */
  refuse?: { 'aria-invalid'?: true; 'aria-describedby'?: string }
}) {
  const [texte, poserTexte] = useState('')
  const [trouvees, poserTrouvees] = useState<{ texte: string; lignes: LigneTrouvee[]; message: string | null } | null>(null)
  const [occupe, poserOccupe] = useState(false)
  const cadre = useRef<HTMLDivElement | null>(null)
  const cherche = texte.trim()
  const filtre = JSON.stringify(criteres)
  const garder = useRef(retenir)
  garder.current = retenir
  useEffect(() => {
    if (cherche.length < 2) { poserTrouvees(null); return }
    let actuel = true
    const minuteur = setTimeout(() => {
      Promise.all(procedure.split(' ').map(async (de) => ({ de, ...await chercher(de, cherche, JSON.parse(filtre) as Record<string, string>) }))).then(
        (vues) => { if (actuel) poserTrouvees({ texte: cherche, message: vues.find((v) => v.message)?.message ?? null,
          lignes: vues.flatMap((v) => (v.mode === 'exemple' ? [] : v.lignes.map((l): LigneTrouvee => ({ ...l, de: v.de })).filter((l) => !!l.id && (garder.current?.(l) ?? true)))) }) },
        () => { if (actuel) poserTrouvees({ texte: cherche, lignes: [], message: 'La recherche n’a pas abouti : réessayez.' }) })
    }, DELAI_RECHERCHE)
    return () => { actuel = false; clearTimeout(minuteur) }
  }, [procedure, cherche, filtre])
  const prendre = async (l: LigneTrouvee) => {
    if (occupe) return
    poserOccupe(true)
    try {
      const fiche = await lireFiche(l.de ?? procedure, l.groupe, l.id!).catch(() => null)
      poserTexte(''); poserTrouvees(null)
      choisir(l, fiche)
    } finally { poserOccupe(false) }
  }
  const lignes = trouvees?.lignes ?? []
  return (
    <div className="rig-insc__recherche" ref={cadre} onKeyDown={(e) => {
      if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
      const boutons = [...cadre.current?.querySelectorAll<HTMLElement>('input, li button') ?? []]
      const suivant = boutons[boutons.indexOf(document.activeElement as HTMLElement) + (e.key === 'ArrowDown' ? 1 : -1)]
      if (suivant) { e.preventDefault(); suivant.focus() }
    }}>
      <input type="search" {...refuse} className="rig-saisie-champ__saisie" aria-label={libelle} placeholder={invite} value={texte} onChange={(e) => poserTexte(e.target.value)}
             onKeyDown={(e) => { if (e.key === 'Enter' && !e.ctrlKey) { e.preventDefault(); if (lignes[0] && trouvees?.texte === cherche) void prendre(lignes[0]) } if (e.key === 'Escape') poserTexte('') }} />
      {cherche.length >= 2 && (trouvees === null || trouvees.texte !== cherche) && <p className="rig-insc__note" role="status">Recherche…</p>}
      {lignes.length > 0 && (
        <ul aria-label={`Résultats : ${libelle.toLowerCase()}`}>
          {lignes.slice(0, 30).map((l) => (
            <li key={`${l.de} ${l.groupe} ${l.id}`}><button type="button" disabled={occupe} onClick={() => void prendre(l)}><b>{l.nom}</b><span>{l.precisions}</span></button></li>
          ))}
        </ul>
      )}
      {trouvees !== null && trouvees.texte === cherche && lignes.length === 0 && <p className="rig-insc__note" role="status">{trouvees.message ?? rien}</p>}
    </div>
  )
}

export const REGISTRE = 'PROC_VDOSSIER', REPERTOIRE_CREANCIERS = 'PROC_CREANREP'
/** Un debiteur est un dossier du registre ou une entreprise non inscrite deja connue ; pas une demande. */
export const estDebiteur = (l: LigneTrouvee) => l.groupe === 'Dossier RCS' || l.groupe === 'Non-inscrit'

const IDENTITE = 'Identité'
export const identiteDe = (l: LigneTrouvee, fiche: FicheVue | null): Identite & { gestion: string } => ({
  nom: champLu(fiche, IDENTITE, 'Dénomination')?.valeur || l.nom, siren: champLu(fiche, IDENTITE, 'SIREN')?.valeur ?? '', adresse: champLu(fiche, IDENTITE, 'Adresse')?.valeur ?? '',
  radie: (champLu(fiche, IDENTITE, 'Date de radiation')?.valeur ?? '') !== '' || /\bradié/.test(l.precisions),
  gestion: l.groupe === 'Dossier RCS' ? sansEspace(champLu(fiche, IDENTITE, 'Numéro de gestion')?.valeur ?? /RCS (\d{4} ?\w+? ?\d+)/.exec(l.precisions)?.[1] ?? '') : '',
})

/** Ce qu'un creancier du repertoire donne a l'inscription, a la colonne pres d'un creancier suivant (« Nom », « Adresse »…). */
export function creancierDe(fiche: FicheVue | null, l: LigneTrouvee, choix: ChoixEcranVue | null): LigneEditable {
  const v = (section: string, champ: string) => (champLu(fiche, section, champ)?.valeur ?? '').trim()
  const voie = v('Adresse', 'Type de voie')
  const enClair = choix?.listes['voies']?.find((c) => c.code.toLowerCase() === voie.toLowerCase())?.libelle ?? voie
  const adresse = [v('Adresse', 'Numéro'), v('Adresse', 'Complément du numéro'), enClair, v('Adresse', 'Nom de la voie')].filter((x) => x !== '').join(' ') || v('Adresse', "Complément d'adresse")
    || (v('Adresse', 'Boîte postale') && `BP ${v('Adresse', 'Boîte postale')}`)
  const physique = v('Créancier', 'Type de créancier') === 'Personne physique'
  return {
    'Créancier répertorié': v('Créancier', 'Code abrégé'), Nom: v('Créancier', 'Désignation') || l.nom, Civilité: physique ? v('Créancier', 'Civilité') : '', Prénoms: physique ? v('Créancier', 'Prénoms') : '',
    "Nom d'usage": physique ? v('Créancier', "Nom d'usage") : '', 'Forme juridique': physique ? '' : v('Créancier', 'Forme juridique'), SIREN: sansEspace(v('Créancier', 'SIREN')), 'Ville du RCS': v('Créancier', 'Ville du RCS'),
    Adresse: adresse, 'Code postal': v('Adresse', 'Code postal'), Ville: villePropre(`${v('Adresse', 'Ville')} ${v('Adresse', 'Cedex')}`),
  }
}

/** Un client du greffe, en compte ou divers, cherche par son nom, dont la saisie garde l'abrege : personne ne le tape.
    fix-ok: cause mesuree (demonstration rejouee le 31/12/2026, etape 5) : le nom ne se lisait que chez les clients en compte, or le creancier
    propose par « Vérifier » est un client divers (rec.Client, Type D) : son abrege DI… restait a l'ecran. */
export function ChoixClient({ libelle, abrege, erreur, changer, lecture = false }: { libelle: string; abrege: string; erreur?: ReactNode; changer: (abrege: string) => void; lecture?: boolean }) {
  const [lu, poserLu] = useState({ abrege: '', nom: '' })
  const idErreur = useId()
  const refuse = erreur ? { 'aria-invalid': true as const, 'aria-describedby': idErreur } : {}
  useEffect(() => {
    if (abrege === '' || lu.abrege === abrege) return
    let vivant = true
    const nomDe = (v: VueLignesEcran) => v.lignes.filter((l) => abregeDe(l) === abrege).map(nomDuClient)[0]
    chercher(CLIENTS, '', { Abrégé: abrege }).then(async (v) => nomDe(v) ?? nomDe(await chercher(CLIENTS_DIVERS, abrege, SANS_CRITERE)) ?? '')
      .then((nom) => { if (vivant) poserLu({ abrege, nom }) }, () => {})
    return () => { vivant = false }
  }, [abrege, lu.abrege])
  return (
    <div className={`rig-saisie-champ${erreur ? ' rig-saisie-champ--erreur' : ''}`}>
      <span className="rig-saisie-champ__libelle">{libelle}</span>
      {abrege !== '' || lecture
        ? <div className="rig-insc__choisi rig-insc__tete"><b>{(lu.abrege === abrege && lu.nom) || abrege || '—'}</b>{!lecture && <button type="button" className="rig-lm-outil" aria-label={`Retirer : ${libelle}`} {...refuse} onClick={() => changer('')}>Retirer</button>}</div>
        : <Recherche libelle={`Chercher : ${libelle}`} invite="Nom ou abrégé d’un client" procedure={`${CLIENTS} ${CLIENTS_DIVERS}`} criteres={SANS_CRITERE} retenir={estActif} rien="Aucun client ne répond."
                     refuse={refuse} choisir={(l) => { const code = abregeDe(l); poserLu({ abrege: code, nom: nomDuClient(l) }); changer(code) }} />}
      {erreur && <span className="rig-saisie-champ__erreur" id={idErreur}>{erreur}</span>}
    </div>
  )
}

/** Les articles d'une facture, au nom du tarif et a la quantite : le texte garde la forme que lit FacturationV2.ArticlesSaisis (« code x quantité · libellé »), et la composition (« ↳ », « = ») suit son titre. */
export function ChoixArticles({ texte, erreur, changer }: { texte: string; erreur?: ReactNode; changer: (texte: string) => void }) {
  const blocs = texte.split('\n').filter((x) => x.trim() !== '')
    .reduce<string[][]>((faits, l) => (/^\s*[↳=]/.test(l) && faits.length > 0 ? [...faits.slice(0, -1), [...faits.at(-1)!, l]] : [...faits, [l]]), [])
  const ecrire = (suite: string[][]) => changer(suite.flat().join('\n'))
  return (
    <div className="rig-insc__articles">
      {blocs.map((bloc, i) => {
        const [tete = '', ...reste] = bloc[0]!.split(' · ')
        const [, code = tete, quantite = '1'] = /^(\S+)(?:\s+[xX]\s+(\d+))?/.exec(tete.trim()) ?? []
        const nom = reste[0] ?? code
        return (
          <div key={`${code}-${i}`} className="rig-insc__choisi rig-insc__tete">
            <div><b>{nom}</b></div>
            <label className="rig-insc__quantite">Quantité <input type="number" min={1} className="rig-saisie-champ__saisie" aria-label={`Quantité : ${nom}`} value={quantite}
                   onChange={(e) => { const q = Math.max(1, Math.trunc(Number(e.target.value)) || 1); ecrire(blocs.map((b, j) => (j === i ? [[q === 1 ? code : `${code} x ${q}`, ...reste].join(' · '), ...b.slice(1)] : b))) }} /></label>
            <button type="button" className="rig-lm-outil" aria-label={`Retirer : ${nom}`} onClick={() => ecrire(blocs.filter((_, j) => j !== i))}>Retirer</button>
          </div>
        )
      })}
      <Recherche libelle="Chercher un article du tarif" invite="Ajouter un article : son nom au tarif" procedure="PROC_ARTICLE" criteres={SANS_CRITERE} retenir={enVigueur} rien="Aucun article du tarif ne répond."
                 choisir={(l) => ecrire([...blocs, [`${l.valeurs![1]!} · ${l.nom.replace(/ · /g, ' ')}`]])} />
      {erreur && <span className="rig-saisie-champ__erreur">{erreur}</span>}
    </div>
  )
}
const enVigueur = (l: LigneTrouvee) => l.etat === 'Validee' && !!l.valeurs?.[1]
const CLIENTS = 'PROC_GCLIENT', CLIENTS_DIVERS = 'PROC_CLIDIVERS', SANS_CRITERE = {}
/** L'abrege d'un client : la premiere colonne des clients en compte ; en tete des precisions d'un client divers, dont la liste n'a pas cette colonne. */
const abregeDe = (l: LigneTrouvee) => (l.groupe === 'Clients divers' ? /^abrégé (\S+)/.exec(l.precisions)?.[1] : l.valeurs?.[0]) ?? ''
/** « SOGELEASE FRANCE », pas « PM SOGELEASE FRANCE » : la liste des clients divers met le code de civilite devant le nom. */
const nomDuClient = (l: LigneTrouvee) => (l.groupe === 'Clients divers' && [l.valeurs?.[1], l.valeurs?.[2]].filter(Boolean).join(' ')) || l.nom
const estActif = (l: LigneTrouvee) => l.etat === 'Validee' && abregeDe(l) !== ''

const PHYSIQUES = new Set(['MR', 'MME', 'MLLE', 'ME'])
export const estPhysique = (civilite: string | undefined) => PHYSIQUES.has((civilite ?? '').split(' · ')[0]!.trim().toUpperCase())

/** Une societe, ou une personne et sa civilite : le reste des champs en depend. */
export function ChoixPersonne({ nom, civilite, changer }: { nom: string; civilite: string; changer: (civilite: string) => void }) {
  const choisie = civilite.split(' · ')[0]!.trim().toUpperCase()
  const autre = estPhysique(choisie) && !['MR', 'MME'].includes(choisie) ? [[choisie, choisie === 'ME' ? 'Maître' : 'Mademoiselle'] as const] : []
  return (
    <div className="rig-insm__choix" role="radiogroup" aria-label={nom}>
      {([['', 'Société'], ['MR', 'Monsieur'], ['MME', 'Madame'], ...autre] as const).map(([code, libelle]) => {
        const coche = code === '' ? !estPhysique(choisie) : choisie === code
        return <label key={code} className={coche ? 'rig-insm__choisi' : undefined}><input type="radio" name={nom} checked={coche} onChange={() => changer(code)} />{libelle}</label>
      })}
    </div>
  )
}

/** Un debiteur hors du registre, tel que la recherche le connait : ses champs a remplir. */
export const horsRcsDe = (i: Identite) => { const a = decouperAdresse(i.adresse); return { Nom: i.nom, SIREN: sansEspace(i.siren), Adresse: a.codePostal ? a.voie : '', 'Code postal': a.codePostal, Ville: a.ville } }

/** Les personnes suivantes, une carte chacune : qui elle est, puis les seuls champs qui la concernent. */
export function Suivants({ champ, choix, valeur, changer, titre, colonnes, repliees = [], ajouts, avant, neuve }: {
  champ: ChampEcranVue; choix: ChoixEcranVue | null; valeur: string; changer: (valeur: string) => void
  titre: (l: LigneEditable, rang: number) => ReactNode; colonnes: (l: LigneEditable) => readonly string[]; repliees?: readonly string[]
  ajouts: ReactNode; avant?: (l: LigneEditable, poser: (v: LigneEditable) => void, rang: number) => ReactNode; neuve: string
}) {
  const lignes = lireLignes(valeur)
  const [ouvertes, poserOuvertes] = useState<ReadonlySet<number>>(new Set())
  const ecrire = (suite: LigneEditable[]) => changer(suite.length > 0 ? ecrireLignes(suite) : '')
  return (
    <>
      {lignes.map((l, i) => {
        const poser = (v: LigneEditable) => ecrire(lignes.map((x, j) => (j === i ? { ...x, ...v } : x)))
        const enPlus = colonnes(l).filter((c) => repliees.includes(c) && (l[c] ?? '') === '' && !ouvertes.has(i))
        const rang = i + 2
        return (
          <div key={l.id ?? `suivant-${i}`} className="rig-insc__personne" role="group" aria-label={`${champ.libelle} : ligne ${i + 1}`}>
            <div className="rig-insc__tete"><b>{titre(l, rang)}</b><button type="button" className="rig-lm-outil" onClick={() => { poserOuvertes(new Set()); ecrire(lignes.filter((_, j) => j !== i)) }}>Retirer</button></div>
            {avant?.(l, poser, rang)}
            <div className="rig-insm__champs rig-bloc__champs">
              {colonnes(l).filter((c) => !enPlus.includes(c)).map((c) => <Cellule key={c} champ={champ} choix={choix} colonne={c} ligne={l} rang={rang} lecture={false} changer={poser} />)}
            </div>
            {enPlus.length > 0 && <button type="button" className="rig-insc__lien" onClick={() => poserOuvertes(new Set([...ouvertes, i]))}>Compléter : {enPlus.map((c) => c.toLowerCase()).join(', ')}</button>}
          </div>
        )
      })}
      {ajouts}
      <div><button type="button" className="rig-lm-outil" onClick={() => ecrire([...lignes, {}])}>{neuve}</button></div>
    </>
  )
}
