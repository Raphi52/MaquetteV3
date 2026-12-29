// fenetre-sql.ps1 eteint toujours la base qu'elle a allumee, et jamais celle d'un autre. Un faux docker tient l'etat : aucun conteneur reel.
import test from 'node:test'
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'

const script = fileURLToPath(new URL('../fenetre-sql.ps1', import.meta.url))

function jouer(commandes, { allume = false, repere = null } = {}) {
  const d = mkdtempSync(join(tmpdir(), 'fenetre-sql-'))
  try {
    if (allume) writeFileSync(join(d, 'on'), '')
    mkdirSync(join(d, 'RigV3'))
    if (repere) writeFileSync(join(d, 'RigV3', 'sql-fenetre.txt'), repere)
    writeFileSync(join(d, 'docker.ps1'), `
$on = Join-Path $PSScriptRoot 'on'
Add-Content (Join-Path $PSScriptRoot 'journal') $args[0]
if ($args[0] -eq 'start') { New-Item $on | Out-Null }
elseif ($args[0] -eq 'stop') { Remove-Item $on }
elseif ("$args" -match 'Running') { "$(Test-Path $on)".ToLower() }
elseif ("$args" -match 'StartedAt') { 'date-1' }
elseif ("$args" -match 'Health') { 'healthy' }
exit 0`)
    const r = spawnSync('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', script, ...commandes], {
      encoding: 'utf8', env: { ...process.env, LOCALAPPDATA: d, PATH: d + ';' + process.env.PATH, Path: d + ';' + process.env.PATH }
    })
    return { code: r.status, sortie: r.stdout + r.stderr, allume: existsSync(join(d, 'on')), journal: readFileSync(join(d, 'journal'), 'utf8') }
  } finally { rmSync(d, { recursive: true, force: true }) }
}

test('allume, joue, eteint', () => {
  const r = jouer(['cmd /c exit 0'])
  assert.equal(r.code, 0, r.sortie)
  assert.match(r.journal, /start[\s\S]*stop/)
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
