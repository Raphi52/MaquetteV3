import { afterEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react'
import { SaisieCourante, SaisieDeLEcran, useBrouillon, useRepere, type OptionsBrouillon } from './brouillons'
import { deranger, ranger } from './saisies'

// Quand une saisie est-elle commencee, quand est-elle finie (src/brouillons.tsx). Les ecrans entiers : composants/SaisieGardee.test.tsx.

const fait = { fait: true, message: '', sansEcrivain: false }
const refuse = { fait: false, message: 'Non.', sansEcrivain: false }

describe('Ce qui finit une saisie', () => {
  const commencee = () => {
    const saisie = new SaisieDeLEcran()
    saisie.poser('motif', 'x', { resteApresEcriture: true })
    return saisie
  }

  it('une ecriture faite la finit ; refusee, verifiee ou en demonstration, non', () => {
    const saisie = commencee()
    for (const r of [refuse, { ...refuse, controlesPasses: true }, { ...refuse, sansEcrivain: true }, null, { lignes: [{ nom: 'A' }] }]) saisie.repondue(r)
    expect(saisie.enCours()).toBe(true)
    saisie.poser('motif', 'xy', { resteApresEcriture: true })
    saisie.repondue(fait)
    expect(saisie.enCours()).toBe(false)
  })

  it('un lot dont une ligne est refusee reste a finir, dans quelque ordre qu\'arrivent les reponses', () => {
    const saisie = commencee()
    saisie.repondue({ lignes: [{ resultat: fait }, { resultat: refuse }] })
    saisie.repondue(fait)
    expect(saisie.enCours()).toBe(true)
    saisie.poser('motif', 'xy', { resteApresEcriture: true })
    saisie.repondue({ lignes: [{ resultat: fait }] })
    expect(saisie.enCours()).toBe(false)
  })
})

describe('useBrouillon', () => {
  afterEach(cleanup)
  function Champ({ cle, reste = false }: { cle: string; reste?: boolean }) {
    const [texte, poser] = useBrouillon(cle, '', { resteApresEcriture: reste })
    return <input aria-label="texte" value={texte} onChange={(e) => poser(e.target.value)} />
  }
  const champ = () => screen.getByLabelText('texte') as HTMLInputElement

  it('la valeur suit sa cle, et attend le composant demonte ; vide, elle ne tient plus rien', () => {
    const saisie = new SaisieDeLEcran()
    const monter = (cle: string | null) => <SaisieCourante.Provider value={saisie}>{cle && <Champ cle={cle} />}</SaisieCourante.Provider>
    const { rerender } = render(monter('A'))
    fireEvent.change(champ(), { target: { value: 'pour A' } })
    rerender(monter('B'))
    expect(champ().value).toBe('')
    rerender(monter(null))
    rerender(monter('A'))
    expect(champ().value).toBe('pour A')
    expect(saisie.enCours()).toBe(true)
    fireEvent.change(champ(), { target: { value: '' } })
    expect(saisie.enCours()).toBe(false)
  })

  it('un champ qui reste apres l\'ecriture est fini tel quel, jusqu\'a la frappe suivante', () => {
    const saisie = new SaisieDeLEcran()
    render(<SaisieCourante.Provider value={saisie}><Champ cle="motif" reste /></SaisieCourante.Provider>)
    fireEvent.change(champ(), { target: { value: 'Pièce illisible' } })
    act(() => saisie.repondue(fait))
    expect([champ().value, saisie.enCours()]).toEqual(['Pièce illisible', false])
    fireEvent.change(champ(), { target: { value: 'Pièce illisible, page 2' } })
    expect(saisie.enCours()).toBe(true)
  })
})

describe('Ce qui est garde d\'une saisie', () => {
  afterEach(cleanup)
  const gardee = (contenu: string) => ({ ecran: 'E', contexte: '', contenu, le: '2026-12-22T14:05:00' })
  /** L'ecran ferme, son contenu garde en base, puis rouvert. */
  const rouverte = (saisie: SaisieDeLEcran) => new SaisieDeLEcran(gardee(saisie.contenu()!))

  it('JSON, Set, Map et Date reviennent tels quels, meme imbriques ou sous une cle « $ »', () => {
    const valeur = { t: 'é', n: 1.5, b: false, r: null, l: [1, undefined], s: new Set([1, 'a']), m: new Map([[{ k: 1 }, new Date(0)]]), o: { $: 'Set', v: 1 } }
    const ecarte = vi.fn()
    expect(deranger(JSON.parse(JSON.stringify(ranger(valeur, ecarte))))).toEqual(valeur)
    expect(ecarte).not.toHaveBeenCalled()
  })

  it('un fichier, un element, une fonction, un objet qui se contient sont ecartes et dits, jamais une erreur', () => {
    const boucle: Record<string, unknown> = { a: 1 }
    boucle.moi = boucle
    const ecarte = vi.fn()
    expect(ranger({ f: new File(['x'], 'scan.pdf'), e: document.body, g: () => 1, l: ['a', new Blob()], boucle }, ecarte)).toEqual({ l: ['a'], boucle: { a: 1 } })
    expect(ecarte).toHaveBeenCalledTimes(5)
    const saisie = new SaisieDeLEcran()
    saisie.poser('piece', { nom: 'KBIS', fichier: new File(['x'], 'scan.pdf') })
    expect(saisie.entiere()).toBe(false)
    expect(rouverte(saisie).lire('piece')).toEqual({ nom: 'KBIS' })
    expect(rouverte(saisie).avis()).toContain('Ce que vous aviez joint n’est pas gardé')
  })

  it('ce qu\'un ecran declare ne jamais garder (un mot de passe) ne sort pas de la page', () => {
    const saisie = new SaisieDeLEcran()
    saisie.poser('compte', { nom: 'A', secret: 'azerty' }, { jamaisGarde: (c) => ({ ...c, secret: '' }) })
    expect(saisie.contenu()).not.toContain('azerty')
    expect(saisie.contenu()).toContain('"nom":"A"')
  })

  it('un repere revient avec la saisie, mais ne la commence pas', () => {
    const saisie = new SaisieDeLEcran()
    saisie.situer('étape', 2)
    expect([saisie.enCours(), saisie.contenu()]).toEqual([false, null])
    saisie.poser('nom', 'SCI')
    expect(rouverte(saisie).repere('étape', 0)).toBe(2)
    expect(rouverte(saisie).avis()).toBe('Votre saisie du 22/12 à 14 h 05 est revenue, elle n’est pas encore enregistrée.')
    const reprise = rouverte(saisie)
    reprise.poser('nom', 'SCI DU PARC')
    expect(reprise.avis()).toContain('du 22/12 à 14 h 05')   // la suite de la frappe ne la rajeunit pas
    saisie.poser('nom', '')
    expect(saisie.contenu()).toBeNull()
  })

  it('chacun dit ce qui est a remettre ; une saisie d\'avant (perdu : 1) parle de la piece jointe', () => {
    const saisie = new SaisieDeLEcran()
    saisie.poser('paiement', { banque: 'BNP', carte: '4970' }, { jamaisGarde: ({ banque }) => ({ banque, carte: '' }), ecarte: 'Retapez le numéro.' })
    expect(rouverte(saisie).avis()).toMatch(/enregistrée\. Retapez le numéro\.$/)
    expect(new SaisieDeLEcran(gardee('{"v":1,"brouillons":{"a":{"v":"x"}},"perdu":1}')).avis()).toContain('Ce que vous aviez joint n’est pas gardé')
  })

  it('illisible (format inconnu, JSON coupe) : a vide, dit, et ce qui est garde n\'est pas touche avant que l\'agent recommence', () => {
    for (const contenu of ['{"v":9,"brouillons":{}}', '{"v":1,', '{"v":1,"brouillons":{"a":{"v":{"$":"Neuf"}}}}']) {
      const saisie = new SaisieDeLEcran(gardee(contenu))
      expect([saisie.enCours(), saisie.contenu()]).toEqual([false, undefined])
      expect(saisie.avis()).toBe('Votre saisie du 22/12 à 14 h 05 n’a pas pu être relue : l’écran s’ouvre à vide.')
      saisie.poser('a', 'neuf')
      saisie.poser('a', '')
      expect([saisie.avis(), saisie.contenu()]).toEqual([null, null])
    }
  })

  function Lignes({ options }: { options?: OptionsBrouillon<string[]> }) {
    const [lignes, poser] = useBrouillon<string[]>('lignes', [], options)
    const [etape] = useRepere('étape', 0)
    return <button onClick={() => poser([...lignes, 'neuve'])}>{lignes.join() || 'vide'} {etape}</button>
  }
  const monter = (saisie: SaisieDeLEcran, options?: OptionsBrouillon<string[]>) =>
    render(<SaisieCourante.Provider value={saisie}><Lignes {...(options ? { options } : {})} /></SaisieCourante.Provider>)

  it('une valeur d\'un autre genre que celle de l\'ecran est ecartee : depart, et le dire', () => {
    const saisie = new SaisieDeLEcran(gardee('{"v":1,"brouillons":{"lignes":{"v":{"a":1}}},"reperes":{"étape":"deux"}}'))
    monter(saisie)
    expect(screen.getByRole('button').textContent).toBe('vide 0')
    expect(saisie.avis()).toContain('n’a pas pu être relue')
  })

  it('relu, un brouillon reprend les reglages de son ecran', () => {
    const avant = new SaisieDeLEcran()
    avant.poser('lignes', ['a'])
    const saisie = rouverte(avant)
    monter(saisie, { resteApresEcriture: true })
    act(() => saisie.repondue(fait))
    expect([screen.getByRole('button').textContent, saisie.contenu(), saisie.prendrePresse()]).toEqual(['a 0', null, true])
  })
})
