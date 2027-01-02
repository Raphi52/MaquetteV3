import fs from 'node:fs'
const vu=new Map()
for(const l of fs.readFileSync('.autowin-tmp/conv-3390/journal.tsv','utf8').split('\n')){
  const [f,a,b]=l.split('\t'); const x=JSON.parse(a).split(/(\s+|['’])/), y=JSON.parse(b).split(/(\s+|['’])/)
  const idx=[];for(let i=0;i<y.length;i++) if(x[i]!==y[i]) idx.push(i)
  for(const i of idx){ const ctx=(y.slice(Math.max(0,i-4),i).join('')+y[i]+(y[i+1]??'')+(y[i+2]??'')).replace(/\s+/g,' ').trim(); const w=(y[i]).toLowerCase().replace(/[^\p{L}]/gu,''); const k=w+'|'+ctx.replace(/[^\p{L} ]/gu,''); if(!vu.has(k)) vu.set(k,[ctx,f.startsWith(process.argv[2])]) }
}
const r=[...vu.values()].filter(v=>v[1]).map(v=>v[0]); console.log(r.length); console.log(r.join(' ¦ '))
