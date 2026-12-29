// fenetre-sql.ps1 eteint toujours la base qu'elle a allumee, et jamais celle d'un autre. Un faux docker tient l'etat : aucun conteneur reel.
import test from 'node:test'
import assert from 'node:assert/strict'
import { spawn, spawnSync } from 'node:child_process'
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { setTimeout as attendre } from 'node:timers/promises'
import { fileURLToPath } from 'node:url'

const script = fileURLToPath(new URL('../fenetre-sql.ps1', import.meta.url))

// Un poste a part : son dossier RigV3 et son faux docker.
function poste() {
  const d = mkdtempSync(join(tmpdir(), 'fenetre-sql-'))
  mkdirSync(join(d, 'RigV3'))
  writeFileSync(join(d, 'docker.ps1'), `
$on = Join-Path $PSScriptRoot 'on'
Add-Content (Join-Path $PSScriptRoot 'journal') "$args"
if ($args[0] -eq 'start') { New-Item $on | Out-Null }
elseif ($args[0] -eq 'stop') { Remove-Item $on }
elseif ("$args" -match 'Running') { "$(Test-Path $on)".ToLower() }
elseif ("$args" -match 'StartedAt') { 'date-1' }
elseif ("$args" -match 'Health') { 'healthy' }
elseif ("$args" -match 'RestartPolicy') { Get-Content (Join-Path $PSScriptRoot 'politique') }
elseif ($args[0] -eq 'update') { Set-Content (Join-Path $PSScriptRoot 'politique') $args[2] }
exit 0`)
  return d
}
const arguments_ = commandes => ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', script, ...commandes]
const options = d => ({ encoding: 'utf8', env: { ...process.env, LOCALAPPDATA: d, PATH: d + ';' + process.env.PATH, Path: d + ';' + process.env.PATH } })

function jouer(commandes, { allume = false, repere = null, ticketPerdu = false, politique = 'unless-stopped' } = {}) {
  const d = poste()
  try {
    writeFileSync(join(d, 'politique'), politique)
    if (allume) writeFileSync(join(d, 'on'), '')
    if (repere) writeFileSync(join(d, 'RigV3', 'sql-fenetre.txt'), repere)
    if (ticketPerdu) {
      mkdirSync(join(d, 'RigV3', 'sql-file'))
      writeFileSync(join(d, 'RigV3', 'sql-file', '0000000000000000001-1'), '')
    }
    const r = spawnSync('powershell', arguments_(commandes), { ...options(d), timeout: 60000 })
    return { code: r.status, sortie: r.stdout + r.stderr, allume: existsSync(join(d, 'on')), politique: readFileSync(join(d, 'politique'), 'utf8').trim(), journal: readFileSync(join(d, 'journal'), 'utf8') }
  } finally { rmSync(d, { recursive: true, force: true }) }
}

test('allume, joue, eteint', () => {
  const r = jouer(['cmd /c exit 0'])
  assert.equal(r.code, 0, r.sortie)
  assert.match(r.journal, /^start rigv3-sql$[\s\S]*^stop rigv3-sql$/m)
  assert.equal(r.allume, false)
})
test('un rouge : la suite est jouee, la base eteinte, le code vaut 1', () => {
  const r = jouer(['cmd /c exit 3', 'Write-Output suite-jouee; cmd /c exit 0'])
  assert.equal(r.code, 1, r.sortie)
  assert.match(r.sortie, /^suite-jouee/m)
  assert.equal(r.allume, false)
})
test('la base allumee par un autre reste allumee', () => {
  const r = jouer(['cmd /c exit 0'], { allume: true })
  assert.equal(r.code, 0, r.sortie)
  assert.equal(r.allume, true)
})
test('la base laissee par une fenetre tuee est eteinte', () => {
  assert.equal(jouer(['cmd /c exit 0'], { allume: true, repere: 'date-1' }).allume, false)
})
test('apres un arret brutal du poste, Docker ne rallume pas la base tout seul', () => {
  assert.equal(jouer(['cmd /c exit 0']).politique, 'no')
})
test('la base que Docker a rallumee tout seul apres une fenetre coupee est eteinte', () => {
  const r = jouer(['cmd /c exit 0'], { allume: true, repere: 'date-0' })
  assert.equal(r.allume, false, r.sortie)
  assert.equal(r.politique, 'no')
})
test('la base allumee par la fenetre, puis partagee aux collegues pendant qu elle joue, reste allumee', () => {
  // Start-Partage (donnees-dev.ps1) retire le repere : la base n'est plus a la fenetre.
  const r = jouer(["Remove-Item (Join-Path $env:LOCALAPPDATA 'RigV3\\sql-fenetre.txt'); cmd /c exit 0"])
  assert.equal(r.code, 0, r.sortie)
  assert.equal(r.allume, true, r.sortie)
})
test("la base rallumee par quelqu'un apres une fenetre coupee reste allumee", () => {
  assert.equal(jouer(['cmd /c exit 0'], { allume: true, repere: 'date-0', politique: 'no' }).allume, true)
})
test("une place perdue par un arret brutal du poste n'arrete pas la file", () => {
  const r = jouer(['cmd /c exit 0'], { ticketPerdu: true })
  assert.equal(r.code, 0, r.sortie)
})
test("les fenetres passent dans l'ordre d'arrivee, une fenetre tuee perd sa place", async () => {
  const d = poste()
  const enCours = []
  try {
    // La commande de la fenetre s'inscrit dans 'ordre' ; la premiere garde la base jusqu'au fichier 'libre'.
    const ouvrir = async (nom, suite, attendu) => {
      const p = spawn('powershell', arguments_([`Add-Content '${join(d, 'ordre')}' ${nom}${suite}; cmd /c exit 0`]), options(d))
      let sortie = ''
      p.stdout.on('data', x => { sortie += x })
      p.stderr.on('data', x => { sortie += x })
      const f = { p, fin: new Promise(ok => p.on('exit', ok)) }
      enCours.push(f)
      for (let i = 0; !sortie.includes(attendu); i++) { assert.ok(i < 300, `${nom} : ${sortie}`); await attendre(100) }
      return f
    }
    const a = await ouvrir('A', `; while (-not (Test-Path '${join(d, 'libre')}')) { Start-Sleep -Milliseconds 200 }`, '=== ')
    const tuee = await ouvrir('tuee', '', 'attente')
    const b = await ouvrir('B', '', 'attente')
    await attendre(2500)
    const c = await ouvrir('C', '', 'attente')
    tuee.p.kill()
    // Juste apres un essai de B, donc juste avant celui de C : sans file, C passait devant.
    await attendre(2500)
    writeFileSync(join(d, 'libre'), '')
    assert.deepEqual(await Promise.all([a.fin, b.fin, c.fin]), [0, 0, 0])
    assert.deepEqual(readFileSync(join(d, 'ordre'), 'utf8').trim().split(/\r?\n/), ['A', 'B', 'C'])
  } finally {
    for (const f of enCours) { f.p.kill(); await f.fin }
    rmSync(d, { recursive: true, force: true })
  }
})
