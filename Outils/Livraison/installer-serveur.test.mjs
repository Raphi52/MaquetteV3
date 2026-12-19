/**
 * Banc du contrôle Jarvitel de la pose du serveur (Outils/Livraison/installer-serveur.ps1, fonction Test-CleRelaisJarvitel ;
 * plan-9741df71, lot 6). node --test Outils/Livraison/installer-serveur.test.mjs ; aussi dans .\tests.ps1 (groupe NodeOutils).
 *
 * La fonction est tirée du VRAI script par son arbre syntaxique (le script, lui, ne tourne pas : il pose un service), puis
 * jouée par Windows PowerShell 5.1 sur une clé de test sous HKCU\Software, effacée ensuite. Jamais HKLM, jamais un service.
 */
import assert from 'node:assert/strict'
import { spawnSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { test } from 'node:test'
import { fileURLToPath } from 'node:url'

const SCRIPT = join(dirname(fileURLToPath(import.meta.url)), 'installer-serveur.ps1')
const ABSENTE = 'Jarvitel : clé du relais absente, les routes du relais restent fermées (503)'
const COURTE = 'Jarvitel : clé du relais trop courte (moins de 32 signes), les routes du relais restent fermées (503)'
const CLE_RELAIS = 'cle-du-banc-installeur-0123456789-abcdefgh'   // 42 signes
const MARQUE = '@@RESULTAT@@'

// Le harnais : la fonction du vrai script, jouée sur la clé du banc dans l'état demandé (RIG_BANC_ETAT, JSON :
// null = pas de clé du tout ; { entrees: null } = la clé sans valeur Environment ; { entrees: [...] } = cette valeur).
// Il relit la valeur avant et après : le contrôle ne doit rien écrire.
const HARNAIS = String.raw`param([string]$Script, [string]$Cle)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
if (-not $Cle.StartsWith('HKCU:\Software\RigV3Banc-')) { throw "le banc n'ecrit que sous HKCU:\Software\RigV3Banc-*" }
$erreurs = $null
$arbre = [System.Management.Automation.Language.Parser]::ParseFile($Script, [ref]$null, [ref]$erreurs)
if ($erreurs) { throw "installer-serveur.ps1 illisible : $($erreurs[0])" }
$fonction = $arbre.Find({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-CleRelaisJarvitel' }, $true)
if (-not $fonction) { throw 'Test-CleRelaisJarvitel absente de installer-serveur.ps1' }
. ([scriptblock]::Create($fonction.Extent.Text))

if (Test-Path -LiteralPath $Cle) { Remove-Item -LiteralPath $Cle -Recurse -Force }
$etat = $env:RIG_BANC_ETAT | ConvertFrom-Json
if ($null -ne $etat) {
    New-Item -Path $Cle -Force | Out-Null
    if ($null -ne $etat.entrees) {
        New-ItemProperty -LiteralPath $Cle -Name Environment -PropertyType MultiString -Value ([string[]]@($etat.entrees)) -Force | Out-Null
    }
}
function Lire { $v = (Get-ItemProperty -LiteralPath $Cle -Name Environment -ErrorAction SilentlyContinue).Environment
                $t = if ($null -ne $v) { (Get-Item -LiteralPath $Cle).GetValueKind('Environment') } else { 'aucune' }
                "$t|" + (@($v) -join [char]10) }
$avant = Lire
$retour = Test-CleRelaisJarvitel -Cle $Cle
$apres = Lire
Write-Output ('${MARQUE}' + (ConvertTo-Json -Compress -InputObject @{ retour = $retour; inchange = ($avant -ceq $apres); type = ($avant -split '\|')[0] }))
`

function harnais (t) {
  const dossier = mkdtempSync(join(tmpdir(), 'installer-banc-'))
  const fichier = join(dossier, 'harnais.ps1')
  writeFileSync(fichier, HARNAIS, 'utf8')
  const cle = `HKCU:\\Software\\RigV3Banc-installer-${process.pid}-${Date.now()}`
  t.after(() => {
    spawnSync('reg.exe', ['delete', cle.replace('HKCU:', 'HKCU'), '/f'], { windowsHide: true })
    rmSync(dossier, { recursive: true, force: true })
    assert.notEqual(spawnSync('reg.exe', ['query', cle.replace('HKCU:', 'HKCU')], { windowsHide: true }).status, 0, 'la clé du banc est effacée')
  })
  /** Le contrôle sur la clé du banc dans `etat` : { lignes (ce qu'il affiche), retour, inchange, type }. */
  return (etat) => {
    const r = spawnSync('powershell.exe', ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', fichier, '-Script', SCRIPT, '-Cle', cle],
      { env: { ...process.env, RIG_BANC_ETAT: JSON.stringify(etat) }, encoding: 'utf8', timeout: 60000, windowsHide: true })
    assert.equal(r.status, 0, `le harnais a échoué : ${r.stdout}${r.stderr}`)
    assert.ok(!`${r.stdout}${r.stderr}`.includes(CLE_RELAIS), 'la clé ne s\'affiche jamais')
    const lignes = r.stdout.split(/\r?\n/).map((l) => l.trim()).filter(Boolean)
    const resultat = lignes.find((l) => l.startsWith(MARQUE))
    assert.ok(resultat, `pas de résultat du harnais : ${r.stdout}`)
    return { lignes: lignes.filter((l) => !l.startsWith(MARQUE)), ...JSON.parse(resultat.slice(MARQUE.length)) }
  }
}

const windows = { skip: process.platform !== 'win32' && 'Windows seulement' }

test('sans Jarvitel__CleRelais dans l\'environnement du service : « absente », sans rien écrire', windows, (t) => {
  const controle = harnais(t)
  for (const [etat, quoi] of [
    [null, 'pas de clé de service du tout'],
    [{ entrees: null }, 'pas de valeur Environment'],
    [{ entrees: ['ASPNETCORE_ENVIRONMENT=Production', 'Autre=1'] }, "d'autres entrées seulement"],
    [{ entrees: ['Jarvitel__CleRelais=   '] }, 'une entrée blanche'],
    [{ entrees: ['RIGV3_Jarvitel__CleRelais=' + CLE_RELAIS] }, 'un autre nom qui la contient']
  ]) {
    const r = controle(etat)
    assert.deepEqual(r.lignes, [ABSENTE], quoi)
    assert.equal(r.retour, false, quoi)
    assert.equal(r.inchange, true, `${quoi} : rien n'est écrit`)
  }
})

test('une clé de moins de 32 signes : « trop courte » (le serveur la tient pour absente)', windows, (t) => {
  const r = harnais(t)({ entrees: ['Jarvitel__CleRelais=' + 'x'.repeat(31)] })
  assert.deepEqual(r.lignes, [COURTE])
  assert.equal(r.retour, false)
  assert.equal(r.inchange, true)
})

test('le jumeau : la clé posée (32 signes et plus), parmi d\'autres entrées : rien ne s\'affiche', windows, (t) => {
  const controle = harnais(t)
  for (const cle of ['x'.repeat(32), CLE_RELAIS]) {
    const r = controle({ entrees: ['ASPNETCORE_ENVIRONMENT=Production', `Jarvitel__CleRelais=${cle}`, 'Autre=1'] })
    assert.deepEqual(r.lignes, [], 'rien à dire')
    assert.equal(r.retour, true)
    assert.equal(r.inchange, true)
    assert.equal(r.type, 'MultiString', 'la valeur reste un REG_MULTI_SZ')
  }
})

test("l'installeur joue le contrôle sur le service, après l'avoir démarré, sans bloquer", () => {
  const texte = readFileSync(SCRIPT, 'utf8')
  const appel = texte.indexOf('Test-CleRelaisJarvitel -Cle "HKLM:\\SYSTEM\\CurrentControlSet\\Services\\$nom" | Out-Null')
  assert.ok(appel > 0, 'appelé sur la clé de registre du service RigV3Serveur')
  assert.ok(appel > texte.lastIndexOf('Start-Service -Name $nom'), 'après le démarrage du service')
  const definition = texte.slice(texte.indexOf('function Test-CleRelaisJarvitel'), appel)
  assert.doesNotMatch(definition, /\b(Set|New|Remove|Clear|Rename)-Item|\bthrow\b|reg(\.exe)?\s+(add|delete)/i, 'lecture seule, ne bloque jamais')
})
