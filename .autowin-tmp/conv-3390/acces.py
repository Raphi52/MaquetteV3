import re,subprocess
exec(open('.autowin-tmp/conv-3390/cles.py',encoding='utf-8').read().split('alt=')[0])
alt='|'.join(sorted(map(re.escape,pairs),key=len,reverse=True))
lit=re.compile(r'"(%s)"'%alt)
sql=re.compile(r'SELECT|INSERT|UPDATE|FROM |WHERE ')
n=0
for f in files:
    if not f.endswith('.cs'): continue
    for i,l in enumerate(open(f,encoding='utf-8-sig').read().split('\n'),1):
        s=l.strip()
        if s.startswith(('//','*','/*')) or sql.search(s): continue
        for m in lit.finditer(l):
            av=l[:m.start()]
            # lecture d'une ligne de base : Texte(r, "X"), r["X"]
            if re.search(r'(\br\[|\b(Texte|Entier|Date|Bool|Decimal|Long|T|E|D|N|B)\(r\w?, |GetOrdinal\()$',av): continue
            print(f'{f}:{i} {m.group(1)!r} | {s[:130]}'); n+=1
print(n,file=__import__('sys').stderr)
