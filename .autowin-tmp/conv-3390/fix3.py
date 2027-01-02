import re
rouge=open('.autowin-tmp/conv-3390/rouge.txt',encoding='utf-8').read()
lieux={}
for f,n in re.findall(r'"([\w./]+):(\d+) \[',rouge): lieux.setdefault(f,set()).add(int(n))
APO=re.compile(r"(?<![\w'’.\-])(?!s ont )([dlnsj]|[Qq]u|[Aa]ujourd) (?=[aàâeéèêiîoôuh][a-zà-ÿ])")
NUM=re.compile(r"(?<![\w'’.\-])([Nn]) (?=identifiant)")
A=re.compile(r"(?<![\w])A (?=(?:moi|traiter)\b)")
def quote_at(l,i):
    """guillemet de la chaine qui contient la position i (None : texte JSX ou gabarit)"""
    q=None;j=0
    while j<i:
        c=l[j]
        if q:
            if c=='\\': j+=2; continue
            if c==q: q=None
        elif c in '"\'`': q=c
        elif c=='/' and l[j:j+2]=='//': break
        j+=1
    return q
total=0
for f,ns in lieux.items():
    L=open(f,encoding='utf-8',newline='').read().split('\n')
    for n in ns:
        # un gabarit de plusieurs lignes est signale a sa premiere : on suit jusqu'a la faute
        i=n-1
        while i<len(L) and not (APO.search(L[i]) or NUM.search(L[i]) or A.search(L[i])): i+=1
        fin=i
        multi = i>n-1
        k=n-1
        while k<=min(fin if not multi else len(L)-1,len(L)-1):
            l=L[k]
            if l.lstrip().startswith(('//','*','/*')): k+=1; continue
            def apo(m):
                q=quote_at(l,m.start()) if not f.endswith('.cs') else None
                return m[1]+("\\'" if q=="'" else "'")
            new=APO.sub(apo,l); new=NUM.sub(r'\1° ',new); new=A.sub('À ',new)
            if new!=l: total+=1; L[k]=new
            if k>=fin: break
            k+=1
    open(f,'w',encoding='utf-8',newline='').write('\n'.join(L))
print('lignes',total)
