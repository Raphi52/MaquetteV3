// TRAITEMENT EN LOT : la MEME recette appliquee a PLUSIEURS affaires.
//
// Au greffe, un evenement recurrent n'arrive pas dossier par dossier : quarante
// denominations a reprendre font QUARANTE alertes et UNE seule operation. Ici,
// une ligne par dossier, les champs de la recette en colonnes, et une cloture
// PAR DOSSIER -- jamais une cloture globale, qui fermerait des dossiers
// incomplets avec les autres. Le lot n'est propose QUE pour les recettes SANS
// repetition (RecetteTache.ARepetition).
//
// Origine : Sans origine RIG v2. L'ancienne application traitait les taches
// UNE PAR UNE, dossier par dossier ; aucun ecran v2 ne portait le lot. Il n'y a
// donc pas de procedure PROC_ a citer ici.
//
// Porte depuis Components/Ecrans/EcranTachesLot.razor (lot 3) : meme balisage,
// memes classes CSS. Les regles (lots, choix d'ouverture, saisie dans la trace
// DU dossier, cloture par dossier) vivent dans Pont/EcranTachesLot.cs, dans une
// session que la COQUILLE ouvre avec l'etat vivant de l'accueil : React recoit
// son identifiant (session) et « version », qui change quand la coquille
// rouvre l'ecran sur une autre recette.
//
// LISTE MODERNE « Tout reuni » (24/11/2026, plan des listes modernes, lot 6) : la grille du lot prend les briques de
// composants/ListeModerne.tsx -- tete (titre de la recette, synthese, « Aller a un dossier… » Ctrl K qui filtre les
// lignes affichees : un lot compte parfois quarante dossiers), societe en gras et numero en gris, etat du
// dossier en point colore (ce que disait seulement l'infobulle de la ligne), pied. Les champs de la recette RESTENT en
// colonnes, meme au-dela de sept : c'est la saisie en lot elle-meme, les replier dans une ligne depliee la casserait.
// Aucun critere d'etat ou de type : pas de vues. Saisie, propagation et cloture par dossier ne changent pas.
// fix-ok: application du socle des listes en plusieurs editions (lot 6), pas un correctif a l'aveugle.

import { useCallback, useEffect, useRef, useState } from 'react'
import { appeler } from '../pont'
import { useAbandon, useFinDeSaisie, useRepere } from '../brouillons'
import { Saisie, useSaisieDeSession, type VueDeSession } from '../session'
import {
  BarreSelection, CelluleCase, CelluleIdentite, EnteteCase, EnteteListe, ListeModerne, PiedListe, PointEtat, actionsExportCopie,
  normaliser, useSelectionListe,
} from '../composants/ListeModerne'
import { Intitule } from '../composants/Vignette'

export interface LotVue {
  code: string
  titre: string
  dossiers: number
  aRepetition: boolean
  actif: boolean
}

export interface ChampLotVue {
  libelle: string
  /** La colonne REELLE de la base (prefixe compris), montree en infobulle. */
  colonne: string
}

export interface RecetteLotVue {
  code: string
  titre: string
  /** Les codes evenement, joints par « / ». */
  evenements: string
  aRepetition: boolean
  /** « dirigeant » ou « ligne » : le refus de la saisie en lot le nomme. */
  libelleLigne: string
  champs: ChampLotVue[]
  /** Nombre de publications obligatoires de la recette. */
  effets: number
}

export interface DossierLotVue {
  dossier: string
  nom: string
  /** La derniere valeur saisie de chaque champ, dans l'ordre des colonnes. */
  valeurs: string[]
  restants: number
  effetsRestants: number
  pret: boolean
}

export interface VueTachesLot extends VueDeSession {
  lots: LotVue[]
  recette: RecetteLotVue | null
  dossiers: DossierLotVue[]
  dernierMessage: string
}

export interface ProprietesEcranTachesLot {
  /** La session ouverte par la coquille (Pont/EcranTachesLot.cs). */
  session: string
  /** Change quand un nouveau parametre de la coquille a change la recette affichee. */
  version: number
}

/**
 * La vue de la session, relue a chaque changement de session ou de version.
 * Seule la reponse du DERNIER appel est appliquee (meme regle que useSession). Le lot prepare avant la fermeture du programme est d'abord
 * repose dans la session (« Reprendre ») : ses valeurs, jamais ses publications ni ses clotures.
 */
function useVueDeLot(session: string, version: number): [VueTachesLot | null, (geste: string, valeur?: unknown) => void] {
  const [vue, setVue] = useState<VueTachesLot | null>(null)
  const dernier = useRef(0)
  const reprise = useRef<string | null>(null)
  const saisie = useSaisieDeSession()
  const finDeSaisie = useFinDeSaisie()
  const { suivre } = saisie

  const lire = useCallback((appel: Promise<VueTachesLot>, fini = false) => {
    const numero = ++dernier.current
    appel.then((v) => {
      if (fini && v.saisie == null) finDeSaisie()
      if (numero !== dernier.current) return
      suivre(v)
      setVue(v)
    }, (erreur: unknown) => console.error('[pont] appel en échec', erreur))
  }, [suivre, finDeSaisie])

  const { reprise: aReprendre } = saisie
  useEffect(() => {
    const gardee = reprise.current === session ? null : aReprendre()
    reprise.current = session
    lire(gardee ? appeler<VueTachesLot>('EcranTachesLot.Reprendre', session, gardee) : appeler<VueTachesLot>('EcranTachesLot.Vue', session))
  }, [session, version, lire, aReprendre])

  const geste = useCallback((nom: string, valeur?: unknown) => {
    lire(appeler<VueTachesLot>('EcranTachesLot.Agir', session, nom, valeur ?? null), nom === 'Terminer')
  }, [session, lire])

  // « Repartir à vide » : la session est celle de la coquille, elle survit a l'ecran ; elle retire d'elle-meme les valeurs preparees.
  useAbandon(() => { appeler('EcranTachesLot.Agir', session, 'Oublier', null).catch((e: unknown) => console.error('[pont] appel en échec', e)) })

  return [vue, geste]
}

export function EcranTachesLot({ session, version }: ProprietesEcranTachesLot) {
  const [vue, geste] = useVueDeLot(session, version)
  // « Aller a un dossier… » (Ctrl K) : filtre les lignes AFFICHEES, sans rien demander a la session. Il ne vaut que
  // pour la recette ou il a ete tape : une autre tache (clic a gauche, ou la coquille) repart sans filtre.
  const [filtreDe, setFiltreDe] = useState({ recette: '', texte: '' })
  const recette = vue?.recette ?? null
  const rapide = filtreDe.recette === (recette?.code ?? '') ? filtreDe.texte : ''
  const cherche = normaliser(rapide.trim())
  const dossiers = vue?.dossiers ?? []
  const affiches = cherche === '' ? dossiers : dossiers.filter((d) => normaliser(`${d.dossier} ${d.nom}`).includes(cherche))
  // Les dossiers coches, toujours parmi les lignes affichees : un dossier sorti par le filtre quitte la selection.
  // Avec le lot prepare, ils survivent a la fermeture du programme (des numeros de dossier) ; tant que la session n'a pas repondu, ils attendent.
  const coches = useRepere<ReadonlySet<string>>('dossiers coches', new Set())
  const selectionListe = useSelectionListe(recette === null || recette.aRepetition ? [] : affiches.map((d) => d.dossier),
                                           { tenues: coches, etablie: vue !== null })
  if (vue === null) return null

  const setRapide = (texte: string) => setFiltreDe({ recette: recette?.code ?? '', texte })
  const prets = affiches.filter((d) => d.pret).length
  const cochees = affiches.filter((d) => selectionListe.estCochee(d.dossier))
  const aPropager = cochees.filter((d) => d.effetsRestants > 0)
  const aTerminer = cochees.filter((d) => d.pret)
  // Case, societe, champs de la recette, etat, propagation, cloture.
  const nbColonnes = (recette?.champs.length ?? 0) + 5

  return (
    // Chaque valeur est ecrite dans la trace du dossier des la sortie du champ ; le lot prepare reste une saisie tant qu'il n'est pas termine.
    <div className="rig-proc__corps" data-saisie-tenue="">

      <aside className="rig-criteres rig-panneau">
        <Intitule className="rig-kicker" style={{ marginBottom: 'var(--rig-esp-3)' }}>Tâches en attente</Intitule>

        {vue.lots.map((lot) => (
          <button key={lot.code}
                  className={`rig-alerte rig-alerte--lien ${lot.actif ? 'rig-alerte--actif' : ''}`}
                  type="button"
                  title={lot.aRepetition
                    ? 'Cette tâche se saisit dossier par dossier'
                    : `Traiter les ${lot.dossiers} dossiers en lot`}
                  onClick={() => geste('Choisir', lot.code)}>
            <span className="rig-filet-v rig-filet-v--action"></span>
            <span className="rig-alerte__corps" style={{ minWidth: 'max-content' }}>
              <span className="rig-alerte__titre">{lot.titre}</span>{' '}
              <span className="rig-alerte__detail">
                {/* Memes morceaux de texte que Razor : le nombre, puis « dossier(s) »
                    qui garde le blanc d'avant le @if, puis la puce sans blanc. */}
                {lot.dossiers}{' dossier(s) '}{lot.aRepetition && '· saisie ligne par ligne'}
              </span>
            </span>
          </button>
        ))}
        {vue.lots.length === 0 && (
          <div className="rig-vide">Aucune tâche en attente.</div>
        )}
      </aside>

      <ListeModerne etiquette="Traitement en lot">
        <EnteteListe titreMontre titre={recette?.titre ?? 'Traitement en lot'}
                     synthese={<>
                       {recette !== null && <>{recette.evenements}{' · '}</>}
                       {affiches.length}{' dossier(s)'}
                       {prets > 0 && <>{' · '}<b>{prets}</b>{' prêt(s) à terminer'}</>}
                     </>}
                     filtre={recette !== null && !recette.aRepetition
                       ? { valeur: rapide, changer: setRapide, indication: 'Aller à un dossier…' } : undefined} />

        {recette === null ? (
          <div className="rig-vide rig-eg-note" role="status">Choisir une tâche à gauche pour traiter ses dossiers ensemble.</div>
        ) : recette.aRepetition ? (
          // Refus EXPLIQUE, pas un tableau vide : cette tache porte plusieurs
          // lignes par dossier, elle se traite une par une.
          <div className="rig-vide rig-eg-note" role="note">
            {'« '}{recette.titre}{' » se saisit '}<b>ligne par ligne</b>
            {' (plusieurs '}{recette.libelleLigne}{"s par dossier). Ouvrir chaque affaire depuis la file d'alertes."}
          </div>
        ) : (
          <>
            <div className="rig-table-cadre">
              <table className="rig-table rig-lm-table">
                <colgroup>
                  <col style={{ width: 34 }} />
                  <col style={{ width: '24%' }} />
                  {recette.champs.map((_, j) => <col key={j} />)}
                  <col style={{ width: '120px' }} /><col style={{ width: '104px' }} /><col style={{ width: '104px' }} />
                </colgroup>
                <thead>
                  <tr>
                    <EnteteCase etat={selectionListe.etat} basculer={selectionListe.basculerToutes} desactive={affiches.length === 0} />
                    <th>Dossier</th>
                    {recette.champs.map((c, j) => (
                      <th key={j} title={c.colonne}>{c.libelle}</th>
                    ))}
                    <th>État</th>
                    <th>Propagation</th>
                    <th></th>
                  </tr>
                </thead>
                <tbody>
                  {affiches.map((d) => (
                    <tr key={d.dossier} className={selectionListe.estCochee(d.dossier) ? 'rig-lm-cochee' : undefined}
                        title={d.pret ? 'Prêt à terminer' : `${d.restants} champ(s) et ${d.effetsRestants} publication(s) à traiter`}>
                      <CelluleCase cochee={selectionListe.estCochee(d.dossier)} basculer={(plage) => selectionListe.basculer(d.dossier, plage)}
                                   libelle={`Cocher le dossier ${d.dossier}`} />
                      <CelluleIdentite nom={d.nom} objet={<span>{d.dossier}</span>} titre={`${d.nom} · ${d.dossier}`} />
                      {recette.champs.map((_, j) => (
                        <td key={j}>
                          <Saisie className="rig-saisie-champ__saisie" quand="change"
                                  valeur={d.valeurs[j] ?? ''}
                                  changer={(v) => geste('Ecrire', { dossier: d.dossier, champ: j, valeur: v })} />
                        </td>
                      ))}
                      <td>
                        {d.pret ? <PointEtat teinte="vert">Prêt</PointEtat>
                          : <PointEtat teinte="orange">{d.restants + d.effetsRestants}{' à traiter'}</PointEtat>}
                      </td>
                      <td className="rig-table__mono">
                        {recette.effets - d.effetsRestants}{' / '}{recette.effets}{' '}
                        <button className="rig-bouton rig-bouton--plat"
                                title="Marquer toutes les publications de ce dossier comme traitées"
                                onClick={() => geste('ToutPropager', d.dossier)}>tout</button>
                      </td>
                      <td>
                        <button className="rig-bouton rig-tache__terminer" disabled={!d.pret}
                                title={d.pret
                                  ? 'Terminer la tâche sur ce dossier'
                                  : 'Renseigner les champs et les publications d\'abord'}
                                onClick={() => geste('Terminer', d.dossier)}>Terminer</button>
                      </td>
                    </tr>
                  ))}
                  {vue.dossiers.length === 0 && (
                    <tr><td colSpan={nbColonnes} className="rig-table__vide">Plus aucun dossier en attente pour cette tâche.</td></tr>
                  )}
                  {vue.dossiers.length > 0 && affiches.length === 0 && (
                    <tr><td colSpan={nbColonnes} className="rig-table__vide">
                      {`Aucun des ${vue.dossiers.length} dossiers ne contient « ${rapide.trim()} ».`}
                    </td></tr>
                  )}
                </tbody>
              </table>
            </div>
            <BarreSelection nombre={cochees.length} vider={selectionListe.vider} actions={[
              { libelle: 'Tout propager', desactive: aPropager.length === 0,
                titre: aPropager.length === 0 ? 'Aucun dossier coché n\'a de publication à traiter'
                  : `Marquer les publications de ${aPropager.length} dossier(s) comme traitées`,
                agir: () => { for (const d of aPropager) geste('ToutPropager', d.dossier) } },
              { libelle: 'Terminer', fort: true, desactive: aTerminer.length === 0,
                titre: aTerminer.length === 0 ? 'Aucun dossier coché n\'est prêt à terminer' : `Terminer la tâche sur ${aTerminer.length} dossier(s)`,
                agir: () => { for (const d of aTerminer) geste('Terminer', d.dossier) } },
              ...actionsExportCopie({
                fichier: 'traitement-en-lot-selection.csv',
                entetes: ['Dossier', 'Société', ...recette.champs.map((c) => c.libelle), 'État', 'Propagation'],
                lignes: () => cochees.map((d) => [
                  d.dossier, d.nom, ...recette.champs.map((_, j) => d.valeurs[j] ?? ''),
                  d.pret ? 'Prêt' : `${d.restants + d.effetsRestants} à traiter`, `${recette.effets - d.effetsRestants} / ${recette.effets}`,
                ]),
              }),
            ]} />
            {vue.dernierMessage.length > 0 && (
              <div className="rig-fiche__note">{vue.dernierMessage}</div>
            )}
            <PiedListe aide="Terminer clôt la tâche sur ce seul dossier, quand ses champs et ses publications sont faits.">
              <span><b>{affiches.length}</b>{' dossier(s) affiché(s)'}</span>
              <span>Prêts <b>{prets}</b></span>
            </PiedListe>
          </>
        )}
      </ListeModerne>
    </div>
  )
}
