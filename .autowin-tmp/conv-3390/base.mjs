import {execSync} from 'node:child_process'
const d=execSync('git diff -U0 -- Serveur',{maxBuffer:1e8}).toString().split('\n')
let f=''; for(const l of d){ if(l.startsWith('+++')){f=l.split('/').pop();continue} if(l.startsWith('+')&&/\["\w+"\] ?= ?\$?"|Fixer\(|Parameters|AddWithValue|new SqlParameter|Commentaire|Libelle\b|Observation|INSERT|Valeur\b/.test(l)) console.log(f+': '+l.slice(1).trim().slice(0,150)) }
