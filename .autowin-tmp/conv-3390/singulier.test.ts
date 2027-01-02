import { expect, it } from 'vitest'
import { auSingulier } from './commun'
it('accorde le sujet au nombre', () => {
  expect(auSingulier('lots de surveillances', 1)).toBe('lot de surveillances')
  expect(auSingulier('lots de surveillances', 2)).toBe('lots de surveillances')
  expect(auSingulier('encaissements non utilisés', 1)).toBe('encaissement non utilisé')
  expect(auSingulier('mentions et radiations d’office', 1)).toBe('mention et radiation d’office')
  expect(auSingulier('journaux', 0)).toBe('journal')
  expect(auSingulier('comptes PC dus par le Trésor', 1)).toBe('compte PC dû par le Trésor')
})
