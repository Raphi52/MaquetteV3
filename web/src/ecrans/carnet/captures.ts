// Les captures jointes aux demandes (Pont/EcranJarvitel.cs, Capture) : elles habillent les planetes et le panneau.
import { useEffect, useState } from 'react'
import { appeler } from '../../pont'

const lues = new Map<string, Promise<string | null>>()

/** La capture d'une demande, en image reduite prete a afficher ; null si le fichier n'est plus sur le poste. */
export function lireCapture(fil: string): Promise<string | null> {
  let lecture = lues.get(fil)
  if (!lecture) {
    // Une lecture ratee se retente a la prochaine demande : elle ne reste pas en memoire.
    lecture = appeler<string | null>('EcranJarvitel.Capture', fil).catch(() => { lues.delete(fil); return null })
    lues.set(fil, lecture)
  }
  return lecture
}

/** L'image, null si elle n'existe plus, undefined le temps de la lire. */
export function useCapture(fil: string, jointe: boolean): string | null | undefined {
  const [vue, montrer] = useState<{ fil: string, image: string | null }>({ fil: '', image: null })
  useEffect(() => {
    if (!jointe) return
    let parti = false
    void lireCapture(fil).then(image => { if (!parti) montrer({ fil, image }) })
    return () => { parti = true }
  }, [fil, jointe])
  return !jointe ? null : vue.fil === fil ? vue.image : undefined
}
