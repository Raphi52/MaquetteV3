import re,subprocess,collections,os
d=subprocess.run(['git','diff','-U0','--','web/src','Pont','Serveur'],capture_output=True,text=True,encoding='utf-8').stdout
lit=re.compile(r'"((?:[^"\\\n]|\\.)*)"|\'((?:[^\'\\\n]|\\.)*)\'')
old=collections.Counter(); new=set()
for l in d.split('\n'):
    if l[:1] in '-+' and not l.startswith(('---','+++')):
        for m in lit.finditer(l[1:]):
            t=m.group(1) or m.group(2)
            if not t: continue
            if l[0]=='-': old[t]+=1
            else: new.add(t)
changes=[t for t in old if t not in new and re.search(r'[A-Za-z]{3}',t) and len(t)<60]
files=subprocess.run(['git','ls-files','web/src','Pont','Serveur','Metier','Base','tests'],capture_output=True,text=True,encoding='utf-8').stdout.split('\n')
src={}
for f in files:
    if f.endswith(('.cs','.ts','.tsx','.sql')) and 'sansAccent' not in f:
        try: src[f]=open(f,encoding='utf-8-sig').read()
        except Exception: pass
for t in changes:
    pats=('"%s"'%t,"'%s'"%t)
    hits=[(f,src[f][:src[f].find(p)].count('\n')+1) for f in src for p in pats if p in src[f]]
    if hits:
        prod=[h for h in hits if not h[0].startswith('tests/') and '.test.' not in h[0]]
        print(repr(t),len(hits),'prod:',' '.join('%s:%d'%h for h in prod[:4]))
