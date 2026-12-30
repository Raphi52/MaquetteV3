/**
 * Banc du client des mains de Jarvitel (Outils/Jarvitel/rig.mjs) : OÙ il lit RIGV3_SERVEUR et RIGV3_JARVITEL_CLE, et ce
 * qu'il dit quand ils manquent (plan-9741df71, lot 6). node --test Outils/Jarvitel/rig.test.mjs ; aussi dans .\tests.ps1
 * (groupe NodeOutils).
 *
 * La règle (lot 5) : l'environnement du tour d'Autowin s'il porte au moins un des deux réglages, sinon les deux variables de
 * l'utilisateur Windows ; jamais un de chaque. Le banc n'écrit JAMAIS dans HKCU\Environment : reglages() reçoit un faux
 * lecteur des variables de l'utilisateur, et la vraie lecture (reg.exe) est jouée sur une clé du banc sous HKCU\Software,
 * effacée ensuite.
 */
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { lstatSync, mkdtempSync, rmdirSync, rmSync, symlinkSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { test } from 'node:test'
import { fileURLToPath } from 'node:url'
import { createServer } from 'node:http'
import { CODES, demander, Fin, reglages as reglagesDeRig, variableDeLUtilisateur } from './rig.mjs'

const ICI = dirname(fileURLToPath(import.meta.url))
const TOUR = { RIGV3_SERVEUR: 'http://tour.banc:5080', RIGV3_JARVITEL_CLE: 'cle-du-tour-0123456789-abcdefghijklmn' }
const UTILISATEUR = { RIGV3_SERVEUR: 'http://utilisateur.banc:5080/', RIGV3_JARVITEL_CLE: 'cle-de-l-utilisateur-0123456789-abcd' }
const CLES = [TOUR.RIGV3_JARVITEL_CLE, UTILISATEUR.RIGV3_JARVITEL_CLE]
const EXEMPLE = "l'adresse du serveur RIG V3 (ex. http://127.0.0.1:5080)."
const CLE_MANQUE = 'RIGV3_JARVITEL_CLE manque : la clé de relais du serveur RIG (son réglage Jarvitel:CleRelais).'

/** Sans fichier du poste, sauf au cas qui le donne : le banc ne lit jamais celui de cette machine. */
const reglages = (env, lire, duPoste = () => null) => reglagesDeRig(env, lire, duPoste)

/** Un faux lecteur des variables de l'utilisateur : `valeurs[nom]`, null sans elle ; il note chaque lecture. */
function lecteur (valeurs) {
  const lire = (nom) => { lire.lus.push(nom); return valeurs[nom] ?? null }
  lire.lus = []
  return lire
}

/** reglages() qui doit refuser : rend son Fin, et vérifie qu'aucune clé n'y est recopiée. */
function refus (env, lire) {
  let rendu
  try { rendu = reglages(env, lire) } catch (e) {
    assert.ok(e instanceof Fin, `un Fin attendu, pas ${e}`)
    for (const cle of CLES) assert.ok(!e.message.includes(cle), 'la clé ne sort jamais dans le message')
    return e
  }
  assert.fail(`reglages() devait refuser, il a rendu ${JSON.stringify(rendu?.serveur)}`)
}

test("l'environnement du tour l'emporte sur les variables de l'utilisateur", () => {
  const lire = lecteur(UTILISATEUR)
  assert.deepEqual(reglages({ ...TOUR }, lire), { serveur: 'http://tour.banc:5080', cle: TOUR.RIGV3_JARVITEL_CLE })
  assert.deepEqual(lire.lus, [], 'le tour porte ses réglages : les variables de l\'utilisateur ne sont pas lues')
})

test("sans réglage dans le tour : les deux variables de l'utilisateur Windows", () => {
  for (const env of [{}, { RIGV3_SERVEUR: '  ', RIGV3_JARVITEL_CLE: '' }, { AUTRE: 'x' }]) {
    const lire = lecteur(UTILISATEUR)
    assert.deepEqual(reglages(env, lire), { serveur: 'http://utilisateur.banc:5080', cle: UTILISATEUR.RIGV3_JARVITEL_CLE },
      `tour ${JSON.stringify(env)} : les réglages de l'utilisateur (adresse sans « / » final)`)
    assert.deepEqual([...lire.lus].sort(), ['RIGV3_JARVITEL_CLE', 'RIGV3_SERVEUR'])
  }
})

test('sans réglage du tour ni de l\'utilisateur : le fichier du poste, avec les serveurs jumeaux', () => {
  const poste = { serveur: 'http://poste.banc:5080', jumeaux: ['http://collegues.banc:5081'], cle: 'cle-du-poste-0123456789-abcdefghijkl' }
  assert.deepEqual(reglages({}, lecteur({}), () => poste), poste)
  assert.equal(reglages({}, lecteur(UTILISATEUR), () => poste).cle, UTILISATEUR.RIGV3_JARVITEL_CLE, "l'utilisateur passe avant")
  assert.equal(refus({ RIGV3_SERVEUR: TOUR.RIGV3_SERVEUR }, lecteur({})).code, CODES.cle, 'le fichier ne complète pas le tour')
})

test('application abonnée à un serveur jumeau : l\'appel y est remis ; fermée partout, le premier refus est rendu', async (t) => {
  const recus = []
  const ouvrir = (nom, statut, corps) => new Promise((fait) => {
    const s = createServer((req, res) => { recus.push(nom); res.writeHead(statut); res.end(JSON.stringify(corps)) })
    t.after(() => { s.close(); s.closeAllConnections() })
    s.listen(0, '127.0.0.1', () => fait(`http://127.0.0.1:${s.address().port}`))
  })
  const ferme = await ouvrir('ferme', 503, { motif: 'application-fermee', erreur: 'le premier' })
  const fermeAussi = await ouvrir('ferme aussi', 503, { motif: 'application-fermee', erreur: 'le second' })
  const abonne = await ouvrir('abonne', 200, { outils: [] })
  const appel = (serveur, jumeaux) => demander({ serveur, jumeaux, cle: TOUR.RIGV3_JARVITEL_CLE }, 'GET', '/x')

  assert.equal((await appel(ferme, [abonne])).statut, 200)
  assert.deepEqual(recus.splice(0), ['ferme', 'abonne'])
  assert.equal((await appel(abonne, [ferme])).statut, 200)
  assert.deepEqual(recus.splice(0), ['abonne'], 'servi par le premier : le jumeau ne reçoit rien')
  assert.equal((await appel(ferme, [fermeAussi, 'http://127.0.0.1:9'])).corps.erreur, 'le premier')
  await assert.rejects(appel('http://127.0.0.1:9', [ferme]), (e) => e instanceof Fin && e.motif === 'serveur')
})

test("jamais un réglage de chaque : une clé n'ouvre que le serveur qui va avec", () => {
  const adresseSeule = refus({ RIGV3_SERVEUR: TOUR.RIGV3_SERVEUR }, lecteur(UTILISATEUR))
  assert.equal(adresseSeule.code, CODES.cle, "le tour n'a que l'adresse : la clé de l'utilisateur ne la complète pas")
  assert.equal(adresseSeule.message, CLE_MANQUE)

  const cleSeule = refus({ RIGV3_JARVITEL_CLE: TOUR.RIGV3_JARVITEL_CLE }, lecteur(UTILISATEUR))
  assert.equal(cleSeule.code, CODES.usage, "le tour n'a que la clé : l'adresse de l'utilisateur ne la complète pas")
  assert.equal(cleSeule.message, `RIGV3_SERVEUR manque : ${EXEMPLE}`)

  const utilisateurSansCle = refus({}, lecteur({ RIGV3_SERVEUR: UTILISATEUR.RIGV3_SERVEUR }))
  assert.equal(utilisateurSansCle.code, CODES.cle, "l'utilisateur n'a que l'adresse : rien n'est pris ailleurs")
})

test('adresse absente ou fausse : code « usage », avec le message qui dit quoi poser', () => {
  const absente = refus({}, lecteur({}))
  assert.equal(absente.code, CODES.usage)
  assert.equal(absente.motif, 'usage')
  assert.equal(absente.message,
    `RIGV3_SERVEUR manque (ni dans l'environnement, ni dans les variables de l'utilisateur Windows) : ${EXEMPLE}`)

  for (const fausse of ['pas-une-adresse', 'ftp://serveur.banc', 'serveur.banc:5080']) {
    for (const [env, lire, ou] of [
      [{ RIGV3_SERVEUR: fausse, RIGV3_JARVITEL_CLE: TOUR.RIGV3_JARVITEL_CLE }, lecteur(UTILISATEUR), 'du tour'],
      [{}, lecteur({ RIGV3_SERVEUR: fausse, RIGV3_JARVITEL_CLE: UTILISATEUR.RIGV3_JARVITEL_CLE }), "de l'utilisateur"]
    ]) {
      const r = refus(env, lire)
      assert.equal(r.code, CODES.usage, `« ${fausse} » ${ou}`)
      assert.equal(r.message, `RIGV3_SERVEUR n'est pas une adresse http(s) : « ${fausse} » : ${EXEMPLE}`)
    }
  }
})

test('clé absente : code « clé »', () => {
  for (const [env, lire] of [
    [{ RIGV3_SERVEUR: TOUR.RIGV3_SERVEUR }, lecteur({})],
    [{ RIGV3_SERVEUR: TOUR.RIGV3_SERVEUR, RIGV3_JARVITEL_CLE: '   ' }, lecteur({})],
    [{}, lecteur({ RIGV3_SERVEUR: UTILISATEUR.RIGV3_SERVEUR, RIGV3_JARVITEL_CLE: '' })]
  ]) {
    const r = refus(env, lire)
    assert.equal(r.code, CODES.cle)
    assert.equal(r.motif, 'cle')
    assert.equal(r.message, CLE_MANQUE)
  }
})

// ---- Le client lancé pour de vrai : ses codes de sortie ------------------------------------------------------------

/** L'environnement du banc, sans aucun réglage RIGV3_* ni fil AUTOWIN_* hérité, plus `ajout`. */
function environnement (ajout) {
  const env = Object.fromEntries(Object.entries(process.env).filter(([nom]) => !/^(RIGV3_|AUTOWIN_)/i.test(nom)))
  return { ...env, ...ajout }
}

/** node <rig> outils --fil conv-1, dans `env` : { code, json, erreur }. */
function lancer (rig, env) {
  const r = spawnSync(process.execPath, [rig, 'outils', '--fil', 'conv-1'], { env, encoding: 'utf8', timeout: 20000, windowsHide: true })
  const sorties = `${r.stdout}${r.stderr}`
  for (const cle of CLES) assert.ok(!sorties.includes(cle), 'la clé ne sort jamais : ni sur stdout, ni sur stderr')
  let json = null
  try { json = JSON.parse(r.stdout) } catch {}
  return { code: r.status, json, erreur: r.stderr }
}

// Chaque cas porte un réglage dans le tour : le client ne lit donc jamais les variables de l'utilisateur du poste.
test('le client lancé : code 1 sur une adresse fausse, 3 sans clé ; le jumeau avec les deux va jusqu\'au serveur', () => {
  const rig = join(ICI, 'rig.mjs')
  const fausse = lancer(rig, environnement({ RIGV3_SERVEUR: 'pas-une-adresse', RIGV3_JARVITEL_CLE: TOUR.RIGV3_JARVITEL_CLE }))
  assert.equal(fausse.code, CODES.usage)
  assert.equal(fausse.json?.motif, 'usage')
  assert.match(fausse.erreur, /RIGV3_SERVEUR n'est pas une adresse http\(s\)/)

  const sansCle = lancer(rig, environnement({ RIGV3_SERVEUR: 'http://127.0.0.1:9' }))
  assert.equal(sansCle.code, CODES.cle)
  assert.equal(sansCle.json?.erreur, CLE_MANQUE)

  // Le jumeau accepté : les deux réglages passent, l'appel part et bute sur un serveur fermé (port 9 local) : code 2.
  const lesDeux = lancer(rig, environnement({ RIGV3_SERVEUR: 'http://127.0.0.1:9', RIGV3_JARVITEL_CLE: TOUR.RIGV3_JARVITEL_CLE }))
  assert.equal(lesDeux.code, CODES.applicationAbsente)
  assert.equal(lesDeux.json?.motif, 'serveur')
})

test('lancé par une jonction, le client tourne quand même (jamais un code 0 muet)', { skip: process.platform !== 'win32' && 'Windows seulement' }, (t) => {
  const dossier = mkdtempSync(join(tmpdir(), 'rig-banc-'))
  const jonction = join(dossier, 'Jarvitel')
  symlinkSync(ICI, jonction, 'junction')
  t.after(() => {
    // La jonction seule (rmdir ne suit pas le lien), puis le dossier du banc, une fois la jonction partie.
    rmdirSync(jonction)
    let encore = true
    try { lstatSync(jonction) } catch { encore = false }
    if (!encore) rmSync(dossier, { recursive: true, force: true })
  })
  const r = lancer(join(jonction, 'rig.mjs'), environnement({ RIGV3_SERVEUR: 'pas-une-adresse', RIGV3_JARVITEL_CLE: TOUR.RIGV3_JARVITEL_CLE }))
  assert.equal(r.code, CODES.usage, 'par la jonction : le même refus que par le vrai chemin')
  assert.equal(r.json?.motif, 'usage')
})

// ---- La vraie lecture des variables de l'utilisateur, sur une clé du banc ------------------------------------------

test("la vraie lecture (reg.exe), sur une clé du banc sous HKCU\\Software : REG_SZ, REG_EXPAND_SZ, absente", { skip: process.platform !== 'win32' && 'Windows seulement' }, (t) => {
  const cle = `HKCU\\Software\\RigV3Banc-rig-${process.pid}-${Date.now()}`
  assert.match(cle, /^HKCU\\Software\\RigV3Banc-/, 'le banc n\'écrit que sous sa propre clé')
  const reg = (...args) => spawnSync('reg.exe', args, { encoding: 'utf8', windowsHide: true })
  t.after(() => {
    reg('delete', cle, '/f')
    delete process.env.RIG_BANC_PREFIXE
    assert.notEqual(reg('query', cle).status, 0, 'la clé du banc est effacée')
  })
  process.env.RIG_BANC_PREFIXE = 'cle-du-registre'
  assert.equal(reg('add', cle, '/v', 'RIGV3_SERVEUR', '/t', 'REG_SZ', '/d', 'http://registre.banc:5080/', '/f').status, 0)
  assert.equal(reg('add', cle, '/v', 'RIGV3_JARVITEL_CLE', '/t', 'REG_EXPAND_SZ', '/d', '%RIG_BANC_PREFIXE%-0123456789-abcdefghijkl', '/f').status, 0)

  assert.equal(variableDeLUtilisateur('RIGV3_SERVEUR', cle), 'http://registre.banc:5080/')
  assert.equal(variableDeLUtilisateur('RIGV3_JARVITEL_CLE', cle), 'cle-du-registre-0123456789-abcdefghijkl', 'REG_EXPAND_SZ : %VARIABLE% développée')
  assert.equal(variableDeLUtilisateur('RIGV3_ABSENTE', cle), null)
  assert.equal(variableDeLUtilisateur('RIGV3_SERVEUR', `${cle}\\absente`), null)
  assert.deepEqual(reglages({}, (nom) => variableDeLUtilisateur(nom, cle)),
    { serveur: 'http://registre.banc:5080', cle: 'cle-du-registre-0123456789-abcdefghijkl' })
})
