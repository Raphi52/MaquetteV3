import fs from 'node:fs'
const L = fs.readFileSync('.autowin-tmp/conv-3390/rouge.txt','utf8').split('\n').map(l=>/^\+\s+"([^:]+):(\d+) \[(.*?)\] (.*)",?\r?$/.exec(l)).filter(Boolean)
const seul = L.filter(m=>/^\p{Lu}\p{Ll}+[.…:!?]?$/u.test(m[4]))
console.log('total',L.length,'mot seul',seul.length)
const ctx={}
for (const m of seul){ const line=fs.readFileSync(m[1],'utf8').split('\n')[+m[2]-1]; const i=line.indexOf('"'+m[4]+'"'); const k=(m[1].split('/')[0])+' '+m[4]+' | '+(i<0?'?':line.slice(Math.max(0,i-14),i).replace(/"[^"]*"/g,'""')); ctx[k]=(ctx[k]||0)+1 }
console.log(Object.entries(ctx).sort((a,b)=>b[1]-a[1]).slice(0,60).map(([k,v])=>v+'  '+k).join('\n'))
const phr = L.filter(m=>!seul.includes(m))
console.log('phrases',phr.length, 'uniques', new Set(phr.map(m=>m[4])).size)
const words={}; for(const m of phr) for(const w of m[3].split(', ')) words[w.toLowerCase()]=(words[w.toLowerCase()]||0)+1
console.log(Object.entries(words).sort((a,b)=>b[1]-a[1]).slice(0,80).map(([k,v])=>k+':'+v).join('  '))
for (const p of ['web/src','Pont','Serveur']) console.log(p, phr.filter(m=>m[1].startsWith(p)).length)
