#!/usr/bin/env node
// LE CLIENT DES MAINS DE JARVITEL : ce qu'Autowin lance pour agir dans l'application RIG de l'agent (plan « Jarvitel
// agit dans RIG », decision 4, 18/12/2026). Node seul, sans dependance. Mode d'emploi : docs/jarvitel-mains.md.
//
//   node Outils/Jarvitel/rig.mjs outils                          le catalogue des outils
//   node Outils/Jarvitel/rig.mjs lire <outil> [<json>|@fichier]  un outil de lecture
//   node Outils/Jarvitel/rig.mjs agir <outil> [<json>|@fichier]  un outil d'ecriture : prepare, attend l'agent, ecrit
//   node Outils/Jarvitel/rig.mjs attendre <id>                   reprend l'attente d'une demande d'ecriture
//   option --app <pid> : l'application visee (sinon l'application vivante la plus recente)
//   option --fil <conv-N> : l'echange Jarvitel qui agit (sinon le fil qu'Autowin pose dans le tour : AUTOWIN_CONVERSATION_ID d'un run,
//     sinon AUTOWIN_FIL_DU_CHAT d'un tour de chat, voir filDuTour). Envoye a la
//     porte (en-tete X-RigV3-Jarvitel) : chaque geste ecrit au journal de RIG dit alors « par Jarvitel », et chaque ecriture
//     confirmee se relit dans la conversation de l'agent (lot 7 du plan « Jarvitel agit dans RIG »).
//
// L'application ecrit sa porte dans %LOCALAPPDATA%\RigV3\porte-jarvitel-<pid>.json (RIGV3_PORTES la remplace) :
// port sur 127.0.0.1 et jeton du lancement (Pont/PorteJarvitel.cs). Le jeton ne sort jamais d'ici : ni sur stdout, ni
// dans un message.
//
// Sortie : un objet JSON sur stdout (le resultat, ou { erreur, motif }) ; un mot en clair sur stderr.
// Codes de sortie :
//   0 fait            1 mauvais usage (arguments, parametres refuses)   2 porte absente (application fermee)
//   3 jeton refuse    4 outil inconnu                                    5 refuse par l'agent (ou sans reponse)
//   6 erreur de l'outil

import fs from 'node:fs'
import http from 'node:http'
import os from 'node:os'
import path from 'node:path'

const CODES = { fait: 0, usage: 1, porteAbsente: 2, jeton: 3, outilInconnu: 4, refuse: 5, erreurOutil: 6 }
const ATTENTE_MS = 1000
// Le fil Autowin, tel que la porte et le serveur le lisent (RoutesIdentite.FilJarvitel) ; l'en-tete qui le porte.
const FIL = /^conv-\d{1,12}$/
const EN_TETE_FIL = 'X-RigV3-Jarvitel'
/** L'echange qui agit : --fil, sinon le tour d'Autowin ; null sans fil lisible (rien n'est alors marque). */
let filEchange = null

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

class Fin extends Error {
  constructor (code, erreur, motif, details) {
    super(erreur)
    this.code = code
    this.motif = motif
    this.details = details
  }
}

function dossierDesPortes () {
  if (process.env.RIGV3_PORTES) return process.env.RIGV3_PORTES
  const local = process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local')
  return path.join(local, 'RigV3')
}

function vivante (pid) {
  try {
    process.kill(pid, 0)
    return true
  } catch (e) {
    return e.code === 'EPERM' // processus d'un autre compte : il existe
  }
}

function lireFichier (fichier) {
  try {
    const porte = JSON.parse(fs.readFileSync(fichier, 'utf8'))
    return Number.isInteger(porte.port) && typeof porte.jeton === 'string' && Number.isInteger(porte.pid) ? porte : null
  } catch {
    return null
  }
}

/** La porte de l'application --app, sinon celle de l'application vivante la plus recente. */
function trouverPorte (pid) {
  const dossier = dossierDesPortes()
  if (pid !== undefined) {
    const fichier = path.join(dossier, `porte-jarvitel-${pid}.json`)
    const porte = fs.existsSync(fichier) ? lireFichier(fichier) : null
    if (!porte || !vivante(porte.pid)) {
      throw new Fin(CODES.porteAbsente, `Aucune application RIG ouverte sous le pid ${pid} (${fichier}).`, 'porte-absente')
    }
    return porte
  }
  const fichiers = fs.existsSync(dossier) ? fs.readdirSync(dossier).filter((f) => /^porte-jarvitel-\d+\.json$/.test(f)) : []
  const portes = fichiers.map((f) => lireFichier(path.join(dossier, f))).filter((p) => p && vivante(p.pid))
  portes.sort((a, b) => String(b.depuis).localeCompare(String(a.depuis)))
  if (portes.length === 0) {
    throw new Fin(CODES.porteAbsente, `Aucune application RIG ouverte sur ce poste (aucune porte vivante dans ${dossier}).`, 'porte-absente')
  }
  return portes[0]
}

/** Une requete a la porte ; rend { statut, corps }. */
function demander (porte, methode, chemin, corps) {
  const donnees = corps === undefined ? undefined : Buffer.from(corps, 'utf8')
  return new Promise((resoudre, rejeter) => {
    const requete = http.request({
      host: '127.0.0.1',
      port: porte.port,
      method: methode,
      path: chemin,
      headers: {
        Authorization: `Bearer ${porte.jeton}`,
        ...(filEchange ? { [EN_TETE_FIL]: filEchange } : {}),
        ...(donnees ? { 'Content-Type': 'application/json; charset=utf-8', 'Content-Length': donnees.length } : {})
      }
    }, (reponse) => {
      const morceaux = []
      reponse.on('data', (m) => morceaux.push(m))
      reponse.on('end', () => {
        const texte = Buffer.concat(morceaux).toString('utf8')
        let lu = null
        try { lu = texte ? JSON.parse(texte) : null } catch { lu = { erreur: texte } }
        resoudre({ statut: reponse.statusCode, corps: lu })
      })
      reponse.on('error', rejeter)
    })
    requete.on('error', (e) => rejeter(new Fin(CODES.porteAbsente,
      `L'application RIG ${porte.pid} ne répond pas sur sa porte (${e.code || e.message}).`, 'porte-absente')))
    if (donnees) requete.write(donnees)
    requete.end()
  })
}

/** Une reponse en echec de la porte, traduite en code de sortie. */
function echec ({ statut, corps }) {
  const erreur = corps?.erreur || `Réponse HTTP ${statut} inattendue.`
  const motif = corps?.motif
  if (statut === 401) return new Fin(CODES.jeton, erreur, motif)
  if (motif === 'outil-inconnu') return new Fin(CODES.outilInconnu, erreur, motif)
  if (statut === 400 || statut === 404) return new Fin(CODES.usage, erreur, motif)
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

/** Attend la decision de l'agent sur une demande, puis rend son etat final. */
async function attendre (porte, id) {
  let annonce = false
  for (;;) {
    const reponse = await demander(porte, 'GET', `/demande/${encodeURIComponent(id)}`)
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

function application (porte) {
  return { pid: porte.pid, greffe: porte.greffe ?? null, agent: porte.agent ?? null }
}

async function principal (args) {
  let pid
  let fil
  const reste = []
  for (let i = 0; i < args.length; i++) {
    if (args[i] === '--app') {
      pid = Number(args[++i])
      if (!Number.isInteger(pid) || pid <= 0) throw new Fin(CODES.usage, '--app attend le pid de l\'application RIG.', 'usage')
    } else if (args[i] === '--fil') {
      fil = String(args[++i] ?? '').trim()
      if (!FIL.test(fil)) throw new Fin(CODES.usage, '--fil attend le fil Autowin de l\'échange (« conv-123 »).', 'usage')
    } else {
      reste.push(args[i])
    }
  }
  filEchange = fil ?? filDuTour(process.env)
  const [commande, nom, parametres] = reste
  const usage = 'Usage : rig.mjs outils | lire <outil> [<json>] | agir <outil> [<json>] | attendre <id>  [--app <pid>] [--fil <conv-N>]'
  if (!['outils', 'lire', 'agir', 'attendre'].includes(commande)) throw new Fin(CODES.usage, usage, 'usage')
  if (commande !== 'outils' && !nom) throw new Fin(CODES.usage, usage, 'usage')

  const porte = trouverPorte(pid)
  if (commande === 'outils') {
    const reponse = await demander(porte, 'GET', '/outils')
    if (reponse.statut !== 200) throw echec(reponse)
    return { application: application(porte), ...reponse.corps }
  }
  if (commande === 'lire') {
    const reponse = await demander(porte, 'POST', `/lire/${encodeURIComponent(nom)}`, lireParametres(parametres))
    if (reponse.statut !== 200) throw echec(reponse)
    return { application: application(porte), ...reponse.corps }
  }
  if (commande === 'attendre') return { application: application(porte), ...(await attendre(porte, nom)) }

  const reponse = await demander(porte, 'POST', `/agir/${encodeURIComponent(nom)}`, lireParametres(parametres))
  if (reponse.statut === 200) return { application: application(porte), ...reponse.corps } // rien a ecrire
  if (reponse.statut !== 202) throw echec(reponse)
  return { application: application(porte), ...(await attendre(porte, reponse.corps.id)) }
}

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
