// Point d'entree de la page (wwwroot/index.html charge wwwroot/app/rig-iles.js,
// construit depuis ce fichier ; sous dev.ps1, le serveur Vite sert ce fichier
// lui-meme). Il monte la racine de la fenetre dans #app : voir racine.tsx.
// La sonde des gels de la page (sondeGels.ts) tourne des le chargement : un
// rendu trop long du premier affichage compte aussi.

import { demarrer } from './racine'
import { surveillerGels } from './sondeGels'

const app = document.getElementById('app')
if (app) {
  surveillerGels()
  void demarrer(app)
}
