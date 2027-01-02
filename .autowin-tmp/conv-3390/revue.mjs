import fs from 'node:fs'
const vu=new Map()
for(const l of fs.readFileSync('.autowin-tmp/conv-3390/journal.tsv','utf8').split('\n')){
  const [f,a,b]=l.split('\t'); const x=JSON.parse(a).split(/(\s+|['’])/), y=JSON.parse(b).split(/(\s+|['’])/)
  for(let i=0;i<Math.max(x.length,y.length);i++) if(x[i]!==y[i]){ const ctx=(y.slice(Math.max(0,i-4),i).join('')+'['+y[i]+']'+(y[i+1]??'')+(y[i+2]??'')).replace(/\s+/g,' ')
    if(process.argv[2].split(' ').includes((y[i]??'').toLowerCase().replace(/[^\p{L}]/gu,''))) vu.set(ctx,f.split('/').pop()) }
}
console.log(vu.size); console.log([...vu].map(([c])=>c).join(' ¦ '))
