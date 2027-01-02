# Les libellés retirés par le diff (C#) : quels bancs les attendent encore ?
import subprocess,re,json,glob,collections
diff=subprocess.run(['git','diff','-U0','HEAD~1','HEAD','--','Pont','Serveur','Metier','Contrats'],capture_output=True,text=True,encoding='utf-8').stdout
lit=re.compile(r'"((?:[^"\\\n]|\\.)*)"')
old=set(); new=set()
for l in diff.split('\n'):
    if l.startswith('-') and not l.startswith('---'): old.update(lit.findall(l))
    if l.startswith('+') and not l.startswith('+++'): new.update(lit.findall(l))
old={o for o in old-new if len(o)>=5}
print(len(old))
rx=re.compile('|'.join(re.escape(o) for o in sorted(old,key=len,reverse=True)))
res=collections.defaultdict(set)
for f in glob.glob('tests/*/**/*',recursive=True):
    if not f.endswith(('.cs','.gestes','.attendu','.json','.txt')) or re.search(r'[\\/](bin|obj|binverif)[\\/]',f): continue
    try: s=open(f,encoding='utf-8-sig').read()
    except Exception: continue
    for m in rx.finditer(s): res[f.replace('\\','/').split('/')[1]].add(m[0])
for k,v in sorted(res.items()): print(k,len(v),list(v)[:3])
