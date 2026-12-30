// FORME « ETAT » : un journal, un livre, une statistique, un export. Les PARAMETRES de la fiche RIG v2 (la periode...)
// dans le panneau de gauche, le TABLEAU de resultats aux colonnes de la fiche, et ses TOTAUX au pied : chaque colonne
// montant ou nombre est totalisee, par groupe (le mode de paiement d'un journal de caisse) puis en tout. Les gestes de la
// fiche (Editer, Generer, Exporter...) partent a l'ecrivain de la procedure (type Agir, son nom, les lignes AFFICHEES de la base,
// et les PARAMETRES saisis : la periode du titre, le tri) quand les lignes viennent de la base ; sans ecrivain, ou sur des exemples,
// ils ne produisent rien et le disent (plan « RIG v3 100 % fonctionnel », lot 6 : l'impression des registres judiciaires).
// UN envoi par procedure, pas un par groupe (lot 16 du plan-f4fb097f, 28/11/2026) : RIG v2 edite le resultat en un clic -- un
// journal de caisse trie par mode de paiement (OPE_METHODETRI.Editer, OPE_METHODETRI.cs:83-109), une demande par registre dans la
// MEME validation (OPE_REGISTRE_ABSTRACT.cs:113-126, que l'ecrivain fait lui-meme).
// Une liste COUPEE au plafond du serveur (vue.plafonnees) n'est pas le registre : RIG v2 imprime le registre entier avec le
// total de sa requete (OPE_RESULTATS.cs:35-39, :65-73 ; OPE_REGISTRE_GENERAL.cs:221) -- le geste est refuse, rien ne part. SAUF quand
// l'ecrivain relit lui-meme TOUTES les lignes de ses parametres (d.parametresCherchent : les journaux de l'Expresso, lot 22 du
// plan-0b5d53ce) : le geste part, et l'etat porte le registre entier.
// LA BASE (lot 6) : quand le lecteur sait chercher (vue.recherche), le texte et les PARAMETRES (au libelle du descripteur)
// cherchent dans la base (useRecherche, comme une Audience : un parametre ne se lit pas dans une ligne) -- les criteres de
// RIG v2, qui relance sa requete a chaque saisie (proc_regjud.md:156-160) ; resserres, ils levent la coupure. Sinon, la periode
// et le filtre ne portent que sur les lignes chargees : ils ne levent pas la coupure, le message ne les propose donc pas, et
// la periode filtre le tableau sur sa premiere colonne date, quand il en a une.
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : les parametres saisis reviennent, avec la recherche, l'onglet, les lignes cochees et
// l'action qui attendait son « Oui ».

import { useState } from 'react'
import { useBrouillon, useFinDeSaisie, useRepere } from '../../brouillons'
import {
  BarreSelection, CelluleCase, EnCours, EnteteCase, EnteteListe, ListeModerne, montant, PiedListe, VuesListe, actionsExportCopie, useSelectionListe,
} from '../../composants/ListeModerne'
import { dateCourte } from '../../criteres'
import type { DescripteurEcranVue } from '../../plan/types'
import { CasesSansValeurs, cellules, lisible, sansValeurs } from './FormeReferentiel'
import {
  SAISIES_QUI_RESTENT,
  Annonce, ChampSaisie, GroupesVides, NoteRecherche, Provenance, deLaBase, enExemple, Exemple, erreursDeChamps, gestesDe, nombreDe, refus, synthese,
  clesDesLignes, sansFichiersParmi, useSaisiesAVue, useAnnonce, useErreurs, useGeste, useLignes, useRecherche, useTexteDeDepart, type EditionGesteVue, type Saisies,
} from './commun'
import { TableauEditionsGeste } from './TableauEditionsGeste'
import { Intitule } from '../../composants/Vignette'

const Tous = '\u0000tous'

export function FormeEtat({ d }: { d: DescripteurEcranVue }) {
  const lues = useLignes(d)
  const { vue, lignes } = lues
  const [parametres, poserParametres] = useBrouillon<Saisies>('paramètres', {}, { ...SAISIES_QUI_RESTENT, jamaisGarde: sansFichiersParmi(d.parametres) })
  useSaisiesAVue(parametres)
  const [texte, poserTexte] = useRepere('recherche', useTexteDeDepart())
  const [groupe, poserGroupe] = useRepere('onglet', Tous)
  const [annonce, annoncer] = useAnnonce()
  // LES PARAMETRES EN ROUGE (lot 15 du plan-0b5d53ce, 04/12/2026) : un refus de l'ecrivain sur un parametre (ChampEnErreur au libelle du
  // parametre : « Type d'état » d'une edition des tarifs) le met en rouge avec son message, comme les champs d'une Fiche ; une saisie
  // l'efface. fix-ok: mesure -- l'Etat n'avait aucun champ rouge : le refus ne s'ecrivait qu'en bas d'ecran (EtatParametresRouges.test.tsx).
  const rouges = useErreurs()
  const jouerGeste = useGeste(d, vue, annoncer)
  // LES PARAMETRES PROPOSES (lot 26 du plan-0b5d53ce, 11/12/2026) : ce que l'ecrivain propose (ResultatGeste.Propositions, au libelle du
  // parametre) remplit les parametres restes vides, comme une Saisie (FormeSaisie.tsx, proposer) -- les prix de l'annee que RIG v2 pose dans
  // ses champs avant d'imprimer le relevé BODACC (FrmReleveBodacc.frm MAJMontantGratuit). Un parametre saisi n'est pas touche.
  // fix-ok: mesure -- l'Etat ignorait les propositions : les prix n'apparaissaient jamais dans les champs (EtatPropositions.test.tsx).
  // L'ETAT POSE ET SON APERCU (lot 54 du plan-0b5d53ce, 12/12/2026) : « Visualiser » d'un Etat pose l'etat dans la file des editions et
  // l'ecrivain le rend (ResultatGeste.Editions, EditionsPosees.LireAsync) ; le tableau des editions l'ouvre, comme RIG v2 l'affiche a
  // l'ecran (frmEditionTarif.frm:230-276, FrmCrystal ; ApercuEtatV2.cs, decision du chef au lot 47). fix-ok: cause mesuree -- capture b13
  // du lot 54 : « placé dans la file des éditions » sans aucun moyen de voir l'etat, l'Etat ne lisait pas ResultatGesteVue.editions
  // (la File et la Saisie, si : FormeFile.tsx:116, FormeSaisie.tsx).
  const [editions, poserEditions] = useState<EditionGesteVue[]>([])
  const finir = useFinDeSaisie()
  const jouer: typeof jouerGeste = async (g, demonstration, apres) => {
    const r = await jouerGeste(g, demonstration, apres)
    if (r?.fait) finir()   // meme apres un premier refus, que l'agent n'a eu qu'a rejouer
    poserEditions(r?.editions ?? [])
    rouges.poser(erreursDeChamps(r))
    const proposes = r?.propositions ?? {}
    if (Object.keys(proposes).length > 0)
      poserParametres((avant) => ({ ...avant, ...Object.fromEntries(Object.entries(proposes).filter(([c]) => (avant[c] ?? '').trim() === '')) }))
    return r
  }

  // La periode (premier parametre de type Periode) borne la premiere colonne date du tableau.
  const periode = d.parametres.find((p) => p.type === 'Periode')
  const [du = '', au = ''] = (periode ? parametres[periode.libelle] ?? '' : '').split('|')
  const colonneDate = d.colonnes.findIndex((c) => c.type === 'Date')
  // Le texte filtre ici les lignes que la base n'a pas cherchees ; les parametres partent a la base si elle cherche.
  const { visibles: trouvees, enBase, etablie } = useRecherche(lues, texte, parametres, false)
  // Les lignes de l'etat (filtre, parametres, periode), tous onglets : l'en-tete et chaque onglet les comptent, comme la base les
  // compte quand elle cherche. fix-ok: compter `lignes` titrait FIBEN « 60 relevés · du 01/10/2025 au 31/12/2025 » pour 1 ligne.
  const retenues = trouvees.filter((l) => {
    if (enBase) return true
    const jour = colonneDate >= 0 ? cellules(d, l)[colonneDate] ?? '' : ''
    return jour === '' || ((du === '' || jour >= du) && (au === '' || jour <= au))
  })
  const visibles = retenues.filter((l) => groupe === Tous || l.groupe === groupe)
  // La case de chaque ligne (plan-d19f5870, lot 2) : copier ou exporter les lignes cochees. Les gestes de l'Etat, eux, portent toujours
  // sur toutes les lignes affichees, comme RIG v2 imprime le registre entier.
  const cles = clesDesLignes(vue, lignes)
  const cleDe = (l: (typeof visibles)[number]) => cles.get(l.i) ?? ''
  const tenues = useRepere<ReadonlySet<string>>('lignes cochées', new Set())
  const selection = useSelectionListe(visibles.map(cleDe), { tenues, etablie })
  // Une ligne comme elle s'affiche : la selection l'exporte en CSV, « Exporter » de la barre la met en classeur avec toutes les autres (TRA-026).
  const affichee = (l: (typeof visibles)[number]) => cellules(d, l).map((v, k) => lisible(d.colonnes[k]!, v))
  const lignesCochees = () => visibles.filter((l) => selection.estCochee(cleDe(l))).map(affichee)
  // Les totaux : chaque colonne montant ou nombre, en tout et par groupe -- sauf une colonne qui ne s'additionne pas (moyenne, plus gros :
  // ChampEcran.SansTotal), dont Statistiques affichait le « Total moyenne ».
  const totalisees = d.colonnes.map((c, k) => ({ c, k }))
    .filter(({ c }) => (c.type === 'Montant' || c.type === 'Nombre') && !c.sansTotal)
  // fix-ok: un total sans aucune valeur lue (lignes d'exemple sans cellules) s'ecrivait « 0,00 € » : un faux chiffre. Il dit « — ».
  const somme = (k: number, groupeVise?: string): number | null => {
    const lus = visibles.filter((l) => groupeVise === undefined || l.groupe === groupeVise)
      .map((l) => nombreDe(cellules(d, l)[k])).filter((n) => !Number.isNaN(n))
    return lus.length === 0 ? null : lus.reduce((s, n) => s + n, 0)
  }
  const ecrire = (type: string, n: number | null) => (n === null ? '—' : type === 'Montant' ? montant(n) : n.toLocaleString('fr-FR'))
  const groupesVus = d.groupes.filter((g) => visibles.some((l) => l.groupe === g))
  // Le geste g sur les lignes affichees (en tete) ; ecrit, l'Etat se relit (lot 13 : « Lettrer » change les sommes du lettrage).
  // fix-ok: cause mesuree (vitest EcranGenere.test.tsx « journal de caisse en Tout », 28/11/2026 : rouge « Chèque : Journal… Espèces :
  // Journal… ») -- l'Etat passait par useGesteEnLot, qui fait un envoi par GROUPE, et n'envoyait aucun parametre ({}) : deux editions
  // au meme titre, sur les dates des lignes et non sur la periode saisie.
  // Les lignes d'exemple (un groupe sans lecteur) ne partent pas ; sans ligne de la base, la demonstration (useGeste).
  const viseesDe = () => {
    const lignesBase = visibles.filter((l) => deLaBase(vue, l))
    return lignesBase.length > 0 ? lignesBase : visibles
  }
  const agir = (g: string) => {
    const demonstration = (n: number) => refus(g, `: aucun état n’est produit (${n} ligne${n > 1 ? 's' : ''} à l’écran)`)
    const visees = viseesDe()
    // Aucune ligne DANS LA BASE pour ces parametres : RIG v2 edite l'etat vide, le geste part. Vide par le seul filtre de l'ecran, non.
    const sansLigne = visees.length === 0 && etablie && (enBase || lignes.length === 0)
    void jouer({ type: 'Agir', nom: g, groupe: visees[0]?.groupe ?? d.titre, ids: visees.map((l) => l.id), valeurs: parametres, sansLigne },
      demonstration(visibles.length), lues.relire)
  }
  // LA CONFIRMATION (lot 16 du plan-0b5d53ce, 04/12/2026), comme la File (FormeFile.tsx) : un geste que RIG v2 fait confirmer
  // (« Ajouter la requete '…' à vos favoris ? », OPE_REQUETE.cs:187) ne part qu'apres « Oui » ; « Non » n'envoie rien. {lignes} cite
  // les lignes visees, {Parametre} une saisie ; une valeur citee vide, la question ne se pose pas (l'ecrivain refuse).
  const [attente, poserAttente] = useRepere<string | null>('action à confirmer', null)
  const questionDe = (g: string): string | null => {
    const modele = d.confirmations?.[g]
    if (modele === undefined) return null
    let vide = false
    const texte = modele.replace(/\{([^}]+)\}/g, (_, cle: string) => {
      const valeur = cle === 'lignes' ? viseesDe().map((l) => l.nom).join(', ') : (parametres[cle] ?? '').trim()
      if (valeur === '') vide = true
      return valeur
    })
    return vide ? null : texte.trim()
  }
  const demander = (g: string) => (questionDe(g) === null ? agir(g) : poserAttente(g))
  // La question se relit a chaque affichage : revenue apres fermeture, elle porte sur les lignes relues.
  const question = attente === null || (!etablie && vue?.mode !== 'erreur') ? null : questionDe(attente)

  return (
    <div className="rig-proc__corps rig-eg" data-forme="Etat">
      <aside className="rig-criteres rig-panneau" aria-label={`Paramètres — ${d.titre}`}>
        <Intitule className="rig-kicker">Paramètres</Intitule>
        {d.parametres.map((p) => (
          <ChampSaisie key={p.libelle} champ={p} valeur={parametres[p.libelle] ?? ''} erreur={rouges.erreurs[p.libelle]}
                       changer={(v) => { rouges.retirer(p.libelle); poserParametres((avant) => ({ ...avant, [p.libelle]: v })) }} />
        ))}
        <div className="rig-criteres__actions">
          <button type="button" className="rig-bouton rig-bouton--plat" onClick={() => poserParametres({})}>Effacer</button>
        </div>
      </aside>
      <ListeModerne etiquette={d.titre}>
        <EnteteListe titre={d.titre} synthese={<>{synthese(d, vue, retenues)}{du || au ? <> · du {du ? dateCourte(du) : '…'} au {au ? dateCourte(au) : '…'}</> : null}</>}
                     filtre={{ valeur: texte, changer: poserTexte, indication: d.recherche }}
                     exporter={{ entetes: d.colonnes.map((c) => c.libelle), lignes: () => visibles.map(affichee) }} />
        {vue && <Provenance vue={vue} />}
        <NoteRecherche enBase={enBase} />
        <VuesListe vues={[{ cle: Tous, libelle: 'Tout', compte: retenues.length },
                          ...d.groupes.map((g) => ({ cle: g, libelle: g, compte: retenues.filter((l) => l.groupe === g).length }))]}
                   active={groupe} choisir={poserGroupe}>
          {attente !== null && question !== null ? (
            <span className="rig-eg-lot" role="alertdialog" aria-label={`Confirmer « ${attente} »`}>
              <span className="rig-eg-lot__compte">{question}</span>
              <button type="button" className="rig-lm-outil rig-lm-outil--fort"
                      onClick={() => { poserAttente(null); agir(attente) }}>Oui</button>
              <button type="button" className="rig-lm-outil" onClick={() => poserAttente(null)}>Non</button>
            </span>
          ) : gestesDe(d).map((g, k) => (
            <button key={g} type="button" className={`rig-lm-outil${k === 0 ? ' rig-lm-outil--fort' : ''}`}
                    onClick={() => (!d.parametresCherchent && visibles.some((l) => vue?.plafonnees?.includes(l.groupe))
                      ? annoncer({ refus: `« ${g} » : la liste est coupée (${vue?.message ?? ''}). RIG v2 imprime toutes les lignes ; `
                                        + (enBase
                                          ? 'resserrez les paramètres, qui cherchent dans la base, pour qu’elles soient toutes à l’écran : rien n’est enregistré.'
                                          : 'RIG v3 ne lit que celles-ci, la période et le filtre ne portent que sur elles : rien n’est enregistré.') })
                      : demander(g))}>{g}</button>
          ))}
        </VuesListe>
        <Annonce texte={annonce} />
        <TableauEditionsGeste editions={editions} />
        <div className="rig-table-cadre">
          <table className="rig-table rig-lm-table rig-eg-table rig-eg-colonnes">
            <thead>
              <tr>
                <EnteteCase etat={selection.etat} basculer={selection.basculerToutes} desactive={visibles.length === 0} />
                {d.colonnes.map((c) => <th key={c.libelle} title={c.libelle} className={c.type === 'Montant' || c.type === 'Nombre' ? 'rig-lm-droite' : undefined}>{c.libelle}</th>)}
              </tr>
            </thead>
            <tbody>
              {visibles.map((l) => (
                <tr key={l.i}>
                  <CelluleCase cochee={selection.estCochee(cleDe(l))} basculer={(plage) => selection.basculer(cleDe(l), plage)}
                               libelle={`Cocher ${l.nom}`} />
                  {sansValeurs(l) ? <CasesSansValeurs d={d} vue={vue} l={l} /> : cellules(d, l).map((v, k) => {
                    const c = d.colonnes[k]!
                    return (
                      <td key={c.libelle} title={k === 0 ? `${l.nom} — ${l.precisions}` : v}
                          className={c.type === 'Montant' || c.type === 'Nombre' ? 'rig-lm-droite' : undefined}>
                        {lisible(c, v)}{k === 0 && enExemple(vue, l) && <> <Exemple /></>}
                      </td>
                    )
                  })}
                </tr>
              ))}
              {visibles.length === 0 && (
                <tr><td colSpan={d.colonnes.length + 1} className="rig-table__vide">
                  {vue === null ? <EnCours>Lecture des lignes…</EnCours> : lignes.length === 0 ? 'Aucune ligne dans la base du greffe.' : 'Rien pour ces paramètres.'}
                </td></tr>
              )}
            </tbody>
          </table>
        </div>
        <BarreSelection nombre={selection.cochees.length} vider={selection.vider}
                        actions={actionsExportCopie({ fichier: `${d.titre}.csv`, entetes: d.colonnes.map((c) => c.libelle), lignes: lignesCochees })} />
        <GroupesVides vue={vue} />
        <PiedListe>
          <span><b>{visibles.length}</b> ligne{visibles.length > 1 ? 's' : ''}</span>
          {totalisees.map(({ c, k }) => (
            <span key={c.libelle} className="rig-eg-totaux">
              {groupesVus.length > 1 && groupesVus.map((g) => <span key={g}>{g} <b>{ecrire(c.type, somme(k, g))}</b></span>)}
              <span className="rig-eg-total">Total {c.libelle.toLowerCase()} <b>{ecrire(c.type, somme(k))}</b></span>
            </span>
          ))}
        </PiedListe>
      </ListeModerne>
    </div>
  )
}
