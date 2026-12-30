#!/usr/bin/env node
// LE CLIENT DES MAINS DE JARVITEL : ce qu'Autowin lance pour agir dans l'application RIG de l'agent (plan « Jarvitel agit dans
// RIG », decision 4, 18/12/2026 ; par le serveur RIG V3 : plan-9741df71, lot 4, 19/12/2026). Node 18 ou plus, sans dependance.
// Mode d'emploi : docs/jarvitel-mains.md.
//
//   node Outils/Jarvitel/rig.mjs outils                          le catalogue des outils
//   node Outils/Jarvitel/rig.mjs lire <outil> [<json>|@fichier]  un outil de lecture
//   node Outils/Jarvitel/rig.mjs agir <outil> [<json>|@fichier]  un outil d'ecriture : prepare, attend l'agent, ecrit
//   node Outils/Jarvitel/rig.mjs attendre <id>                   reprend l'attente d'une demande d'ecriture
//   option --fil <conv-N> : l'echange Jarvitel vise ; sans elle, le fil qu'Autowin pose dans le tour (AUTOWIN_CONVERSATION_ID d'un
//     run, sinon AUTOWIN_FIL_DU_CHAT d'un tour de chat, voir filDuTour). Sans echange lisible, rien ne part (code 1).
//
// LE CHEMIN : rig.mjs tourne sur la machine d'Autowin ; il n'atteint jamais le poste de l'agent. Il appelle le serveur RIG V3
// (RIGV3_SERVEUR) avec la cle du relais (RIGV3_JARVITEL_CLE, en-tete X-RigV3-Jarvitel-Cle), lus dans l'environnement, sinon dans
// les variables de l'utilisateur Windows, sinon dans le fichier de donnees-dev.ps1 (voir reglages) ; le serveur remet l'appel a
// l'application qui a ouvert CET echange -- son agent, son greffe, sa session -- et a elle seule
// (Serveur/Socle/Jarvitel/ModuleMainsJarvitel.cs). Chaque geste ecrit au journal de RIG dit alors « par Jarvitel », et chaque
// ecriture confirmee se relit dans la conversation de l'agent. La cle ne sort jamais d'ici : ni sur stdout, ni sur stderr.
//
// Sortie : un objet JSON sur stdout (le resultat, ou { erreur, motif, code }) ; un mot en clair sur stderr.
// Codes de sortie :
//   0 fait            1 mauvais usage (arguments, parametres refuses, aucun echange vise)
//   2 application absente (echange inconnu, application de l'echange fermee ou muette, serveur injoignable)
//   3 cle absente ou refusee (ou serveur sans cle)   4 outil inconnu   5 refuse par l'agent (ou sans reponse)
//   6 erreur de l'outil
//
// Banc : node --test Outils/Jarvitel/rig.test.mjs (aussi dans .\tests.ps1, groupe NodeOutils).

import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import { join } from 'node:path'
import { pathToFileURL } from 'node:url'

export const CODES = Object.freeze({ fait: 0, usage: 1, applicationAbsente: 2, cle: 3, outilInconnu: 4, refuse: 5, erreurOutil: 6 })
const ATTENTE_MS = 1000
// Le fil Autowin, tel que le serveur le lit (RoutesIdentite.FilJarvitel).
const FIL = /^conv-\d{1,12}$/
// Contrats/Jarvitel/BoiteJarvitel.cs (RoutesBoiteJarvitel.EnTeteCle) et MainsJarvitel.cs (MotifsMainsJarvitel).
const EN_TETE_CLE = 'X-RigV3-Jarvitel-Cle'
const MOTIFS_APPLICATION = ['echange-inconnu', 'application-fermee', 'delai']

/**
 * Le fil du tour d'Autowin qui lance ce client, dans l'ordre de filDeLAgent (D:\AutoWinOS\scripts\bureau-cache-registre.mjs) : celui
 * d'un RUN (AUTOWIN_CONVERSATION_ID), sinon celui d'un TOUR DE CHAT (AUTOWIN_FIL_DU_CHAT : le seul qu'Autowin pose quand Jarvitel
 * repond a l'agent, D:\AutoWinOS\src\main\providers\claude.ts ; agy.ts y efface meme AUTOWIN_CONVERSATION_ID). Le premier lisible ;
 * null sans aucun.
 */
function filDuTour (env) {
  for (const brut of [env.AUTOWIN_CONVERSATION_ID, env.AUTOWIN_FIL_DU_CHAT]) {
    const lu = String(brut ?? '').trim()
    if (FIL.test(lu)) return lu
  }
  return null
}

export class Fin extends Error {
  constructor (code, erreur, motif, details) {
    super(erreur)
    this.code = code
    this.motif = motif
    this.details = details
  }
}

const REGLAGES = ['RIGV3_SERVEUR', 'RIGV3_JARVITEL_CLE']
/** La cle des variables de l'utilisateur Windows. Le banc lit la sienne (sous HKCU\Software) : il n'ecrit jamais ici. */
export const VARIABLES_DE_L_UTILISATEUR = 'HKCU\\Environment'

/**
 * Une variable de l'utilisateur Windows (HKCU\Environment), relue a chaque appel ; null sans elle, ou hors de Windows.
 * Pourquoi : Autowin lance rig.mjs dans SON environnement, celui de son demarrage. Les reglages du relais poses ensuite
 * (docs/jarvitel-mains.md, « Déplacer Autowin » : variables de l'utilisateur, comme lancer-relais.ps1 les relit) n'y
 * etaient pas : au parcours du lot 5 (plan-9741df71, 19/12/2026), le tour de Jarvitel n'avait ni RIGV3_SERVEUR ni
 * RIGV3_JARVITEL_CLE, et toute tache s'arretait la. `cle` : toujours HKCU\Environment, sauf au banc (rig.test.mjs).
 */
export function variableDeLUtilisateur (nom, cle = VARIABLES_DE_L_UTILISATEUR) {
  if (process.platform !== 'win32') return null
  const lu = spawnSync('reg.exe', ['query', cle, '/v', nom], { encoding: 'utf8', windowsHide: true })
  if (lu.status !== 0) return null
  const ligne = new RegExp(`^\\s*${nom}\\s+REG_(EXPAND_)?SZ\\s+(.*)$`, 'im').exec(lu.stdout ?? '')
  if (!ligne) return null
  const valeur = ligne[2].trim()
  return ligne[1] ? valeur.replace(/%([^%]+)%/g, (tout, v) => process.env[v] ?? tout) : valeur
}

/**
 * Les reglages que donnees-dev.ps1 pose sur un poste de developpement : { serveur, jumeaux, cle }, null sans ce fichier.
 * Un fichier, pas des variables de l'utilisateur : RIGV3_SERVEUR posee la brancherait aussi toute application lancee en demonstration.
 */
export function reglagesDuPoste (env = process.env) {
  try {
    return JSON.parse(fs.readFileSync(join(env.LOCALAPPDATA ?? '', 'RigV3', 'jarvitel-relais', 'reglages.json'), 'utf8').replace(/^\uFEFF/, ''))
  } catch (e) {
    if (e?.code === 'ENOENT') return null
    throw new Fin(CODES.usage, 'Réglages du relais illisibles (jarvitel-relais\\reglages.json) : relancer donnees-dev.ps1.', 'usage')
  }
}

/**
 * Le serveur et la cle de la machine d'Autowin (les memes que le relais) : ceux de l'environnement du tour s'il en porte un,
 * sinon les deux variables de l'utilisateur Windows, sinon le fichier du poste (`duPoste`). Jamais l'un de chaque : une cle n'ouvre que le serveur qui va avec.
 * `deLUtilisateur(nom)` : la lecture d'une variable de l'utilisateur ; le banc y passe la sienne, le client jamais.
 */
export function reglages (env, deLUtilisateur = variableDeLUtilisateur, duPoste = reglagesDuPoste) {
  const duTour = REGLAGES.some((nom) => String(env[nom] ?? '').trim())
  let source = duTour ? env : Object.fromEntries(REGLAGES.map((nom) => [nom, deLUtilisateur(nom)]))
  const poste = REGLAGES.some((nom) => String(source[nom] ?? '').trim()) ? null : duPoste()
  if (poste) source = { RIGV3_SERVEUR: poste.serveur, RIGV3_JARVITEL_CLE: poste.cle }
  const serveur = String(source.RIGV3_SERVEUR ?? '').trim().replace(/\/+$/, '')
  let url
  try { url = new URL(serveur) } catch { url = null }
  if (!url || (url.protocol !== 'http:' && url.protocol !== 'https:')) {
    throw new Fin(CODES.usage, `RIGV3_SERVEUR ${serveur ? `n'est pas une adresse http(s) : « ${serveur} »` : `manque${duTour ? '' : ' (ni dans l\'environnement, ni dans les variables de l\'utilisateur Windows)'}`} : l'adresse du serveur RIG V3 (ex. http://127.0.0.1:5080).`, 'usage')
  }
  const cle = String(source.RIGV3_JARVITEL_CLE ?? '').trim()
  if (!cle) throw new Fin(CODES.cle, 'RIGV3_JARVITEL_CLE manque : la clé de relais du serveur RIG (son réglage Jarvitel:CleRelais).', 'cle')
  return { serveur, cle, ...(poste?.jumeaux?.length ? { jumeaux: poste.jumeaux } : {}) }
}

/**
 * Une requete, remise au serveur ou l'application de l'echange est abonnee ; rend { statut, corps }. Les abonnements vivent en
 * memoire de chaque serveur (ModuleMainsJarvitel) : l'application d'un collegue est sur un serveur jumeau (meme base, meme cle).
 * Un jumeau n'est essaye que si rien n'a ete fait : application fermee pour le premier, ou serveur muet. Aucun ne l'a : le premier
 * echec est rendu.
 */
export async function demander (acces, methode, chemin, corps) {
  let reponse = null
  let muet = null
  try { reponse = await demanderA(acces, methode, chemin, corps) } catch (e) { muet = e }
  if (muet || reponse.corps?.motif === 'application-fermee') {
    for (const serveur of acces.jumeaux ?? []) {
      try {
        const autre = await demanderA({ serveur, cle: acces.cle }, methode, chemin, corps)
        if (autre.statut !== 503 && autre.statut !== 401) return autre
      } catch { /* jumeau muet : le premier echec est rendu */ }
    }
  }
  if (muet) throw muet
  return reponse
}

async function demanderA ({ serveur, cle }, methode, chemin, corps) {
  let reponse
  let texte
  try {
    reponse = await fetch(serveur + chemin, {
      method: methode,
      headers: { [EN_TETE_CLE]: cle, ...(corps === undefined ? {} : { 'Content-Type': 'application/json; charset=utf-8' }) },
      body: corps
    })
    texte = await reponse.text()
  } catch (e) {
    throw new Fin(CODES.applicationAbsente, `Le serveur RIG ${serveur} ne répond pas (${e?.cause?.code || e?.message || e}).`, 'serveur')
  }
  let lu = null
  try { lu = texte ? JSON.parse(texte) : null } catch { lu = { erreur: texte } }
  return { statut: reponse.status, corps: lu }
}

/** Une reponse en echec, du serveur ou de l'application, traduite en code de sortie. */
function echec ({ statut, corps }) {
  const erreur = corps?.erreur || `Réponse HTTP ${statut} inattendue.`
  const motif = corps?.motif
  if (statut === 401) return new Fin(CODES.cle, `Clé refusée par le serveur RIG : RIGV3_JARVITEL_CLE n'est pas sa clé Jarvitel:CleRelais (${erreur}).`, 'cle')
  // Les routes du relais fermees (serveur sans cle) : la seule reponse 503 sans motif (Serveur/Socle/Jarvitel/CleRelaisJarvitel.cs).
  if (statut === 503 && !motif) return new Fin(CODES.cle, erreur, 'cle')
  if (MOTIFS_APPLICATION.includes(motif)) return new Fin(CODES.applicationAbsente, erreur, motif)
  if (motif === 'outil-inconnu') return new Fin(CODES.outilInconnu, erreur, motif)
  if (statut === 400 || statut === 404 || statut === 413) return new Fin(CODES.usage, erreur, motif)
  return new Fin(CODES.erreurOutil, erreur, motif)
}

function lireParametres (argument) {
  if (argument === undefined || argument === '') return '{}'
  const texte = argument.startsWith('@') ? fs.readFileSync(argument.slice(1), 'utf8') : argument
  try {
    const valeur = JSON.parse(texte)
    if (!valeur || typeof valeur !== 'object' || Array.isArray(valeur)) throw new Error('un objet JSON est attendu')
    return JSON.stringify(valeur)
  } catch (e) {
    throw new Fin(CODES.usage, `Paramètres illisibles : ${e.message}. Attendu : un objet JSON, ex. '{"code":"PROC_COMMANDES_WEB"}'.`, 'parametres')
  }
}

const dormir = (ms) => new Promise((r) => setTimeout(r, ms))

/** Attend la decision de l'agent sur une demande de l'echange, puis rend son etat final. */
async function attendre (acces, fil, id) {
  let annonce = false
  for (;;) {
    const reponse = await demander(acces, 'GET', `/jarvitel/mains/${encodeURIComponent(fil)}/demandes/${encodeURIComponent(id)}`)
    if (reponse.statut !== 200) throw echec(reponse)
    const etat = reponse.corps
    if (etat.statut === 'en-attente' || etat.statut === 'en-cours') {
      if (!annonce) {
        process.stderr.write(`En attente de l'agent (demande ${id}, jusqu'à ${etat.expire}) : ${etat.resume}\n`)
        annonce = true
      }
      await dormir(ATTENTE_MS)
      continue
    }
    if (etat.statut === 'refuse') throw new Fin(CODES.refuse, etat.raison || 'refusé par l\'agent', 'refuse', etat)
    if (etat.statut === 'erreur') throw new Fin(CODES.erreurOutil, etat.erreur || 'l\'écriture a échoué', 'outil', etat)
    return etat
  }
}

async function principal (args) {
  let fil
  const reste = []
  for (let i = 0; i < args.length; i++) {
    if (args[i] === '--fil') {
      fil = String(args[++i] ?? '').trim()
      if (!FIL.test(fil)) throw new Fin(CODES.usage, '--fil attend le fil Autowin de l\'échange (« conv-123 »).', 'usage')
    } else if (args[i] === '--app') {
      throw new Fin(CODES.usage, '--app n\'existe plus : rig.mjs vise l\'échange par son fil (--fil, sinon le fil du tour d\'Autowin), et le serveur RIG le remet à l\'application de cet échange.', 'usage')
    } else {
      reste.push(args[i])
    }
  }
  const [commande, nom, parametres] = reste
  const usage = 'Usage : rig.mjs outils | lire <outil> [<json>] | agir <outil> [<json>] | attendre <id>  [--fil <conv-N>]'
  if (!['outils', 'lire', 'agir', 'attendre'].includes(commande)) throw new Fin(CODES.usage, usage, 'usage')
  if (commande !== 'outils' && !nom) throw new Fin(CODES.usage, usage, 'usage')
  const echange = fil ?? filDuTour(process.env)
  if (!echange) {
    throw new Fin(CODES.usage, 'Aucun échange visé : hors d\'un tour d\'Autowin (ni AUTOWIN_CONVERSATION_ID ni AUTOWIN_FIL_DU_CHAT lisible), passer --fil conv-N.', 'usage')
  }
  const corps = commande === 'lire' || commande === 'agir' ? lireParametres(parametres) : undefined
  const acces = reglages(process.env)
  const base = `/jarvitel/mains/${encodeURIComponent(echange)}`

  if (commande === 'outils') {
    const reponse = await demander(acces, 'GET', `${base}/outils`)
    if (reponse.statut !== 200) throw echec(reponse)
    return { echange, ...reponse.corps }
  }
  if (commande === 'lire') {
    const reponse = await demander(acces, 'POST', `${base}/lire/${encodeURIComponent(nom)}`, corps)
    if (reponse.statut !== 200) throw echec(reponse)
    return { echange, ...reponse.corps }
  }
  if (commande === 'attendre') return { echange, ...(await attendre(acces, echange, nom)) }

  const reponse = await demander(acces, 'POST', `${base}/agir/${encodeURIComponent(nom)}`, corps)
  if (reponse.statut === 200) return { echange, ...reponse.corps } // rien a ecrire
  if (reponse.statut !== 202) throw echec(reponse)
  return { echange, ...(await attendre(acces, echange, reponse.corps.id)) }
}

/**
 * Lance par node (et non importe par son banc) ? Node charge le script principal par son chemin REEL (lien et jonction
 * resolus) ; process.argv[1], lui, garde le chemin tape : on le resout de la meme facon avant de comparer. Sans cela, un
 * rig.mjs atteint par une jonction ne ferait rien et sortirait en code 0 (rig.test.mjs le joue).
 */
function lanceParNode () {
  if (!process.argv[1]) return false
  try { return pathToFileURL(fs.realpathSync(process.argv[1])).href === import.meta.url } catch { return false }
}

if (lanceParNode()) {
  try {
    const resultat = await principal(process.argv.slice(2))
    process.stdout.write(JSON.stringify(resultat, null, 2) + '\n')
    process.exitCode = CODES.fait
  } catch (e) {
    const fin = e instanceof Fin ? e : new Fin(CODES.erreurOutil, e?.message || String(e), 'client')
    process.stdout.write(JSON.stringify({ erreur: fin.message, motif: fin.motif ?? null, code: fin.code, ...(fin.details ? { demande: fin.details } : {}) }, null, 2) + '\n')
    process.stderr.write(fin.message + '\n')
    process.exitCode = fin.code
  }
}
