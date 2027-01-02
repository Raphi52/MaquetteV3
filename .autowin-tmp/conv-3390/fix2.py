import re
def apo(ligne,pos):
    # Dans une chaîne '…' du TypeScript, l'apostrophe s'échappe.
    q=None; i=0
    while i<pos:
        c=ligne[i]
        if c=='\\': i+=2; continue
        if q is None and c in "'\"`" and (i==0 or ligne[:i].rstrip()[-1:] in ('','=','(',':','[',',','{','?','+','|','&','>') ): q=c
        elif c==q: q=None
        i+=1
    return "\\'" if q=="'" else "'"
R=[(r'\baccuse de réception','accusé de réception'),(r'— dépose(?!\w)','— déposé'),(r'\brefuse par\b','refusé par'),(r'(?<!\w)signe par\b','signé par'),
   (r'Rien trouve(?!\w)','Rien trouvé'),(r'Passage trouve(?!\w)','Passage trouvé'),(r'passages trouves\b','passages trouvés'),(r'passage trouve(?!\w)','passage trouvé'),
   (r"jusqu'a(?!\w)","jusqu'à"),(r"jusqu\\'a(?!\w)","jusqu\\'à"),(r'Vérifié l ','Vérifie l '),(r'Geste refuse par','Geste refusé par'),(r"n'est pas gerable","n'est pas gérable"),
   (r'à déjà été traité','a déjà été traité'),(r'"Creation"','"Création"'),(r'"Proprietaire"','"Propriétaire"'),(r'Mise a disposition','Mise à disposition'),
   (r'"Location-gerance"','"Location-gérance"'),(r'\bPresident"','Président"'),(r'(?<![\w.-])N (?=(?:[Aa]rrivée|[Dd]emande|[Dd]ossier|[Dd]épôt)\b)','N° '),(r'(?<![\w.-])n (?=(?:arrivée|demande)\b)','n° ')]
E=re.compile(r"(?<![\w'’.-])(d|l|s|n|qu|j|aujourd) (?=(?:abord|affaire|affaires|arrivée|arrivées|en|est|hui|orthographe|occupe|arbre|un|une)\b)")
done=set()
for l in open('.autowin-tmp/conv-3390/rouge.txt',encoding='utf-8'):
    m=re.match(r'\+\s+"(.+?):(\d+) \[',l)
    if not m or (m[1],m[2]) in done: continue
    done.add((m[1],m[2]))
    p,n=m[1],int(m[2])
    L=open(p,'rb').read().decode('utf-8').split('\n')
    for j in range(n-1,min(n+3,len(L))):
        if L[j].lstrip().startswith('//'): continue
        s=L[j]
        for a,b in R: s=re.sub(a,lambda x:b,s)
        while True:
            x=E.search(s)
            if not x: break
            s=s[:x.start()]+x[1]+apo(s,x.start())+s[x.end():]
        if s!=L[j]:
            L[j]=s; print(p.split('/')[-1],j+1,s.strip()[:150])
            if not p.endswith('.cs') and j>n-1: pass
    open(p,'wb').write('\n'.join(L).encode('utf-8'))
