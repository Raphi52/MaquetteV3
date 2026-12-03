// FORME « SAISIE » : creer un objet (une instance, une procedure collective, un depot, une creance). Un enchainement
// d'etapes y est legitime -- la fiche RIG v2 cree en plusieurs ecrans --, mais chaque etape porte de VRAIS champs
// (texte, date, liste, case), pas des puces, et on la parcourt librement par la frise. Creer controle les etapes
// obligatoires de la fiche. Sous le formulaire, les saisies du greffe (les lignes) en liste moderne.
// Creer va a l'ecrivain de la procedure (type Creer, les champs remplis) ; cree, la saisie se vide et la liste est relue
// (plan « RIG v3 100 % fonctionnel », lot 2). Sans ecrivain ou sans serveur : « Demonstration », la saisie reste.
// LES CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026) : Creer controle d'abord chaque etape -- un champ exige vide, un format faux
// (controlerSections), une etape obligatoire sans aucun champ rempli (manquantes) -- et met chaque fautif en rouge avec son message,
// l'etape marquee dans la frise ; la saisie va a la PREMIERE etape en erreur, l'agent sur son premier champ. Rien ne part. Refuse par
// l'ecrivain : ses champs en rouge de meme. « Vérifier » joue ces controles puis ceux de l'ecrivain, sans rien creer.
// PAR LOT (lot 2 du plan-0b5d53ce, 03/12/2026) : une Saisie que son descripteur n'en exclut pas (d.parLot) offre « Un dossier | Par lot » ;
// par lot, SaisieParLot.tsx (une grille, une ligne par dossier) joue le MEME ecrivain ligne par ligne. La liste du greffe lui est passee.
// CE QUE L'ECRIVAIN CALCULE (lot 3 du plan-0b5d53ce, 03/12/2026) : un « Vérifier » qui passe rend ce que l'ecrivain a calcule avant
// d'ecrire (ResultatGeste.Propositions -- les articles de la facture d'un depot, son client), pose dans les champs restes vides, que
// l'agent modifie avant « Créer », comme le tableau de facturation de RIG v2. Une valeur proposee depend des etapes qui la precedent :
// changer un champ d'une etape anterieure retire celles que l'agent n'a pas touchees (« Vérifier » les recalcule ; vides, « Créer »
// facture ce que l'ecrivain calcule alors).

import { useState } from 'react'
import { EnteteListe, ListeModerne, PiedListe } from '../../composants/ListeModerne'
import type { DescripteurEcranVue } from '../../plan/types'
import {
  Annonce, Provenance, Sections, TableLignes, aCorriger, cleChamp, controlerSections, erreursDeChamps, manquantes, obligatoire, partiesDe,
  refus, saisissable, sectionFaite, useAnnonce, useErreurs, useGeste, useLignes, type Erreurs, type ResultatGesteVue, type Saisies,
} from './commun'
import { ChoixMode, SaisieParLot } from './SaisieParLot'

export function FormeSaisie({ d }: { d: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes, relire } = lues
  const etapes = partiesDe(d)
  const [courante, poserCourante] = useState(0)
  const [saisies, poserSaisies] = useState<Saisies>({})
  const [annonce, annoncer] = useAnnonce()
  const jouer = useGeste(d, vue, annoncer)
  const rouges = useErreurs()
  const [parLot, poserParLot] = useState(false)
  // Les valeurs posees par « Vérifier » (ResultatGeste.Propositions), telles qu'elles ont ete posees.
  const [proposees, poserProposees] = useState<Saisies>({})
  const etape = etapes[courante]

  // Une etape est en erreur quand l'un de ses champs l'est, ou elle-meme (obligatoire, rien de rempli).
  const enErreur = (titre: string, e: Erreurs) => Object.keys(e).some((cle) => cle === titre || cle.startsWith(`${titre} › `))
  // Les erreurs posees, et la saisie menee a la premiere etape fautive (l'agent sur son premier champ : useErreurs).
  const montrer = (e: Erreurs) => {
    rouges.poser(e)
    const premiere = etapes.findIndex((x) => enErreur(x.titre, e))
    if (premiere >= 0) poserCourante(premiere)
  }
  // Les controles avant l'envoi : chaque champ de chaque etape, puis la regle de la fiche RIG v2 -- une etape obligatoire sans aucun
  // champ rempli, en rouge sur l'etape quand aucun de ses champs n'est exige (sinon ce champ le dit deja).
  const controler = (): Erreurs => {
    const e: Record<string, string> = { ...controlerSections(etapes, (s, c) => ({ valeur: saisies[cleChamp(s.titre, c.libelle)] ?? '', saisie: true })) }
    for (const titre of manquantes(etapes, saisies)) if (!enErreur(titre, e)) e[titre] = obligatoire(titre)
    return e
  }
  const remplies = () => Object.fromEntries(Object.entries(saisies).filter(([, v]) => v.trim() !== ''))
  const bloque = (prefixe = ''): boolean => {
    const e = controler()
    montrer(e)
    const n = Object.keys(e).length
    if (n > 0) annoncer({ refus: `${prefixe}${aCorriger(n)}` })
    return n > 0
  }

  const creer = () => {
    if (bloque()) return
    void jouer({ type: 'Creer', groupe: d.groupes[0] ?? d.titre, ids: [], valeurs: remplies() },
      refus('Créer', ': rien n’est créé dans la base, la saisie reste à l’écran'),
      () => { poserSaisies({}); poserProposees({}); poserCourante(0); relire() }).then((r) => montrer(erreursDeChamps(r)))
  }
  // Ce que l'ecrivain propose (ResultatGeste.Propositions) remplit les champs restes vides, et leur retire le rouge.
  const proposer = (r: ResultatGesteVue | null) => {
    const p = r?.propositions ?? {}
    const cles = Object.keys(p).filter((c) => (saisies[c] ?? '').trim() === '')
    if (cles.length === 0) return
    poserSaisies((avant) => ({ ...avant, ...Object.fromEntries(cles.filter((c) => (avant[c] ?? '').trim() === '').map((c) => [c, p[c]!])) }))
    poserProposees((avant) => ({ ...avant, ...Object.fromEntries(cles.map((c) => [c, p[c]!])) }))
    rouges.retirer(...cles, ...cles.map((c) => c.split(' › ')[0]!))
  }
  // « Vérifier » : les memes controles, puis ceux de l'ecrivain ; rien n'est cree, la saisie reste.
  const verifier = () => {
    if (bloque('Vérification : ')) return
    void jouer({ type: 'Creer', groupe: d.groupes[0] ?? d.titre, ids: [], valeurs: remplies(), verifier: true },
      refus('Vérifier', ': rien n’est vérifié dans la base')).then((r) => { montrer(erreursDeChamps(r)); proposer(r) })
  }
  const rang = (cle: string) => etapes.findIndex((e) => e.titre === cle.split(' › ')[0])
  const changer = (cle: string, v: string) => {
    // Les valeurs proposees des etapes SUIVANTES, que l'agent n'a pas modifiees, sont perimees : elles se retirent.
    const perimees = Object.keys(proposees).filter((c) => rang(c) > rang(cle))
    poserSaisies((avant) => {
      const apres: Record<string, string> = { ...avant, [cle]: v }
      for (const c of perimees) if (apres[c] === proposees[c]) delete apres[c]
      return apres
    })
    if (perimees.length > 0) poserProposees((avant) => Object.fromEntries(Object.entries(avant).filter(([c]) => !perimees.includes(c))))
    rouges.retirer(cle, cle.split(' › ')[0]!)
  }

  const lotOffert = d.parLot !== false
  if (lotOffert && parLot) return <SaisieParLot d={d} lues={lues} mode={<ChoixMode parLot basculer={poserParLot} />} />
  return (
    <div className="rig-proc__corps rig-eg" data-forme="Saisie" ref={rouges.racine}>
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} synthese={<>Nouvelle saisie · étape <b>{courante + 1}</b> sur {etapes.length}</>} />
        {lotOffert && <ChoixMode parLot={false} basculer={poserParLot} />}
        <div className="rig-saisie rig-eg-saisie">
          <ol className="rig-frise" aria-label="Étapes de la saisie">
            {etapes.map((e, k) => {
              const faite = saisissable(e) && sectionFaite(e, saisies)
              const fautive = enErreur(e.titre, rouges.erreurs)
              return (
                <li key={e.titre} className={`rig-frise__pas${faite ? ' rig-frise__pas--complet' : ''}${k === courante ? ' rig-frise__pas--courant' : ''}${fautive ? ' rig-frise__pas--erreur' : ''}`}>
                  <button type="button" className="rig-frise__bouton" aria-current={k === courante ? 'step' : undefined}
                          onClick={() => poserCourante(k)}>
                    <span className="rig-frise__pastille">{faite ? '✓' : k + 1}</span>
                    <span className="rig-frise__libelle">{e.titre}</span>
                    {e.obligatoire && saisissable(e) && <span className="rig-saisie-champ__requis">requis</span>}
                  </button>
                </li>
              )
            })}
          </ol>
          <div className="rig-eg-etape">
            {etape && <Sections sections={[etape]} saisies={saisies} erreurs={rouges.erreurs} changer={changer} />}
            <Annonce texte={annonce} />
            <PiedListe>
              <button type="button" className="rig-lm-outil" disabled={courante === 0} onClick={() => poserCourante(courante - 1)}>Précédent</button>
              <button type="button" className="rig-lm-outil" disabled={courante >= etapes.length - 1} onClick={() => poserCourante(courante + 1)}>Suivant</button>
              <span className="rig-eg-espace" />
              <button type="button" className="rig-lm-outil" onClick={verifier}
                      title="Joue les contrôles de RIG v2 sur la saisie, sans rien créer">Vérifier</button>
              <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={creer} title={`Dans RIG v2 : « ${d.valider} »`}>Créer</button>
            </PiedListe>
          </div>
        </div>
      </ListeModerne>

      <ListeModerne etiquette={`Saisies du greffe — ${d.titre}`}>
        <EnteteListe titre="Saisies du greffe" synthese={<><b>{lignes.length}</b> {d.sujet}</>} />
        {vue && <Provenance vue={vue} />}
        <TableLignes d={d} vue={vue} lignes={lignes} total={lignes.length} />
      </ListeModerne>
    </div>
  )
}
