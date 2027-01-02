import re,subprocess,unicodedata
d=subprocess.run(['git','diff','-U0','--','web/src','Pont','Serveur','Metier'],capture_output=True,text=True,encoding='utf-8').stdout.split('\n')
lit=re.compile(r'"((?:[^"\\\n]|\\.)*)"|\'((?:[^\'\\\n]|\\.)*)\'')
pairs={}
old=[];new=[]
def flush():
    for a,b in zip(old,new):
        x=[m.group(1) or m.group(2) or '' for m in lit.finditer(a)]
        y=[m.group(1) or m.group(2) or '' for m in lit.finditer(b)]
        if len(x)==len(y):
            for p,q in zip(x,y):
                if p!=q and len(p)<50: pairs[p]=q
    old.clear();new.clear()
for l in d:
    if l.startswith('@@') or l.startswith('diff'): flush()
    elif l.startswith('-') and not l.startswith('---'): old.append(l[1:])
    elif l.startswith('+') and not l.startswith('+++'): new.append(l[1:])
flush()
files=subprocess.run(['git','ls-files','web/src','Pont','Metier','Serveur/Socle'],capture_output=True,text=True,encoding='utf-8').stdout.split('\n')
pairs={p:q for p,q in pairs.items() if re.match(r'^\w',p)}
alt='|'.join(sorted(map(re.escape,pairs),key=len,reverse=True))
cs=re.compile(r'\["(%s)"\]'%alt)
ts=re.compile(r"(?:^\s*|[{,]\s*)(?:'(%s)'|(%s))\s*:"%(alt,alt))
for f in files:
    if not f.endswith(('.ts','.tsx','.cs')) or '.test.' in f or '/test/' in f: continue
    for n,l in enumerate(open(f,encoding='utf-8-sig').read().split('\n'),1):
        if l.lstrip().startswith(('//','*','/*')): continue
        for m in (cs if f.endswith('.cs') else ts).finditer(l):
            p=next(g for g in m.groups() if g)
            print(f,n,repr(p),'->',repr(pairs[p]),'|',l.strip()[:110])
print(len(pairs))
