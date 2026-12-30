// UNE OPERATION SUR UN OBJET, PAR LOT (lot 12 du plan-0b5d53ce, 04/12/2026 ; exigence 2 du plan : « chaque saisie unitaire a aussi son mode
// par lot, plusieurs dossiers d'un coup, resultat ligne par ligne »). Une Operation sur UN objet designe par son numero (descripteur.objetUnique :
// PROC_XEX, « Édition interne d'un Kbis » d'un dossier RCS) n'a pas de liste a cocher : RIG v2 recoit le numero de l'ecran qui l'ouvre. Par lot,
// l'agent colle plusieurs numeros (un par ligne), confirme, et l'operation unitaire part sur CHAQUE objet, l'un apres l'autre (EcranGenere.Geste,
// un id par appel : le meme ecrivain, sa propre transaction, ses propres controles). Chaque numero est retrouve comme a l'unite : parmi les
// lignes lues, sinon dans la base (EcranGenere.Chercher, son critere) ; introuvable, il passe en rouge sans rien envoyer. Le resultat se lit
// ligne par ligne -- fait, ou refuse en rouge avec le message de l'ecrivain -- sans qu'un refus arrete les autres.
// fix-ok: ajout, pas un correctif a l'aveugle -- lu le 04/12/2026 (controle du lot 12) : PROC_XEX n'avait aucun mode par lot (FormeOperation,
// OperationSurUnObjet : un numero, un objet) ; la Saisie (SaisieParLot.tsx) et la Fiche (FicheParLot.tsx) l'avaient.
// LE PROGRAMME ROUVERT (plan-faba250a, lot 3, 22/12/2026) : les numeros reviennent. Chacun quitte la zone des qu'il est traite ; celui dont la reponse
// manque y reste, mais ne repart que si l'agent le demande (useEnvois).

import { useState, type ReactNode } from 'react'
import { useBrouillon, useFinDeSaisie } from '../../brouillons'
import { EnteteListe, ListeModerne, normaliser, PiedListe } from '../../composants/ListeModerne'
import { appeler } from '../../pont'
import type { DescripteurEcranVue } from '../../plan/types'
import { Annonce, BlocDeChamps, ChampSaisie, EnvoiInterrompu, Provenance, deLaBase, envoyerGeste, resultatInconnu, useAnnonce, useEnvois, type LignesTenues, type VueLignesEcran } from './commun'

const pluriel = (n: number, un: string, plusieurs: string) => `${n} ${n > 1 ? plusieurs : un}`

/** Le resultat d'un numero du lot : l'objet retrouve (nom, precisions) et ce que l'operation a donne. */
interface ResultatNumero { numero: string; objet: string | null; fait: boolean; message: string }

export function ObjetUniqueParLot({ d, lues, mode }: { d: DescripteurEcranVue; lues: LignesTenues; mode: ReactNode }) {
  const { vue, lignes, relire } = lues
  const critere = d.criteres[0] ?? 'Numéro'
  const [numeros, poserNumeros] = useBrouillon('lot : numéros', '')
  const [aConfirmer, poserAConfirmer] = useState(false)
  const [occupe, poserOccupe] = useState(false)
  const [resultats, poserResultats] = useState<ResultatNumero[]>([])
  const [annonce, annoncer] = useAnnonce()
  // Les numeros colles, un par ligne (ou separes par des virgules, points-virgules, blancs), sans doublon, dans l'ordre.
  const numerosDe = (texte: string) => [...new Set(texte.split(/[\n,;\t ]+/).map((n) => n.trim()).filter((n) => n !== ''))]
  const envois = useEnvois('lot : numéros : envoi')
  const finir = useFinDeSaisie()
  const colles = numerosDe(numeros)
  const interrompus = colles.filter((n) => envois.interrompues.includes(n))
  const liste = colles.filter((n) => !interrompus.includes(n))

  // Le numero retrouve comme a l'unite (OperationSurUnObjet.trouver) : parmi les lignes lues, sinon dans la base par le critere.
  const trouver = async (numero: string) => {
    const cherche = normaliser(numero)
    const lue = lignes.find((l) => normaliser(l.nom) === cherche)
    if (lue) return lue
    try {
      const v = await appeler<VueLignesEcran>('EcranGenere.Chercher', d.code, '', { [critere]: numero })
      return v.lignes.find((l) => normaliser(l.nom) === cherche) ?? null
    } catch {
      return null
    }
  }

  const lancer = async () => {
    poserAConfirmer(false)
    const obtenus: ResultatNumero[] = []
    poserOccupe(true)
    try {
      for (const numero of liste) {
        const objet = await trouver(numero)
        if (!objet) { obtenus.push({ numero, objet: null, fait: false, message: `Aucune ligne ne porte le numéro « ${numero} » : rien n’est envoyé.` }); continue }
        const nom = `${objet.nom} — ${objet.precisions}`
        if (!deLaBase(vue, objet)) { obtenus.push({ numero, objet: nom, fait: false, message: 'Ligne d’exemple : rien n’est envoyé à la base.' }); continue }
        envois.partir([numero])
        const r = await envoyerGeste(d, { type: 'Confirmer', nom: d.valider, groupe: objet.groupe, ids: [objet.id!], valeurs: {} })
        const fait = r !== null && !r.sansEcrivain && r.fait
        // Traite, il quitte la zone ; refuse, il y reste, a corriger puis a rejouer.
        if (fait) { finir(); poserNumeros((avant) => numerosDe(avant).filter((n) => n !== numero).join('\n')) }
        if (r !== null && resultatInconnu(r)) envois.douter([numero])
        else envois.revenir([numero])
        obtenus.push({ numero, objet: nom, fait,
          message: r === null ? 'Le pont n’a pas répondu : rien n’est enregistré pour ce numéro.'
            : fait ? r.message : (r.erreurs ?? []).map((e) => e.message).join(' ') || r.message })
      }
    } finally {
      poserOccupe(false)
    }
    poserResultats(obtenus)
    const faits = obtenus.filter((o) => o.fait).length
    const refuses = obtenus.length - faits
    const compte = `« ${d.valider} » : ${pluriel(faits, 'numéro traité', 'numéros traités')}`
      + (refuses > 0 ? ` ; ${pluriel(refuses, 'numéro refusé', 'numéros refusés')}, en rouge, rien d’écrit pour ${refuses > 1 ? 'eux' : 'lui'}` : '') + '.'
    annoncer(refuses > 0 ? { refus: compte } : compte)
    if (faits > 0) relire()
  }

  return (
    <div className="rig-proc__corps rig-eg" data-forme="Operation" data-par-lot="oui">
      <ListeModerne etiquette={`${d.titre} — par lot`}>
        <EnteteListe titre={d.titre} synthese={<><b>{liste.length}</b> numéro{liste.length > 1 ? 's' : ''}</>} mode={mode} />
        <p className="rig-eg-note" role="note">
          Par lot : collez un « {critere} » par ligne, puis « {d.valider} ». Chaque numéro est joué seul, dans sa
          transaction, comme à l’unité : un numéro refusé passe en rouge avec son message et n’arrête pas les autres.
        </p>
        {vue && <Provenance vue={vue} />}
        <BlocDeChamps titre="Dossiers du lot">
          <div className="rig-bloc__champs">
            <ChampSaisie champ={{ libelle: `${critere} (un par ligne)`, type: 'Zone', options: [] }} valeur={numeros}
                         changer={(v) => { poserNumeros(v); poserAConfirmer(false) }} />
          </div>
        </BlocDeChamps>
        {aConfirmer && (
          <div className="rig-eg-recap" role="alertdialog" aria-label="Confirmation">
            <p>{d.valider} sur {pluriel(liste.length, 'numéro', 'numéros')} ?</p>
            <div className="rig-eg-edition-actions">
              <button type="button" className="rig-lm-outil rig-lm-outil--fort" onClick={() => void lancer()}>Confirmer</button>
              <button type="button" className="rig-lm-outil" onClick={() => poserAConfirmer(false)}>Annuler</button>
            </div>
          </div>
        )}
        {resultats.length > 0 && (
          <table className="rig-table rig-lm-table rig-eg-table" aria-label="Résultat du lot">
            <thead><tr><th>{critere}</th><th>Objet</th><th>Résultat</th></tr></thead>
            <tbody>
              {resultats.map((o) => (
                <tr key={o.numero} className={o.fait ? undefined : 'rig-eg-ligne--erreur'}>
                  <td>{o.numero}</td><td>{o.objet ?? '—'}</td>
                  <td className={o.fait ? undefined : 'rig-saisie-champ__erreur'}>{o.message}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        <Annonce texte={annonce} />
        <EnvoiInterrompu noms={interrompus} geste="Renvoyer" renvoyer={() => envois.revenir(interrompus)} />
        <PiedListe aide="Collez les numéros, un par ligne, puis lancez l’opération sur chacun.">
          <button type="button" className="rig-lm-outil rig-lm-outil--fort" disabled={liste.length === 0 || occupe || aConfirmer}
                  onClick={() => { annoncer(null); poserAConfirmer(true) }}>{d.valider} sur le lot</button>
        </PiedListe>
      </ListeModerne>
    </div>
  )
}
