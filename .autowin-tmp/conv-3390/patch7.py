p='web/src/test/sansAccent.ts'
s=open(p,encoding='utf-8',newline='').read()
a="    ...fichiers(join(depot, 'Serveur/Socle'), (f) => f.endsWith('.cs')),\n"
if a not in s: a=a.replace('\n','\r\n')
assert a in s
s=s.replace(a,a+a.replace("'Serveur/Socle'","'Metier'"),1)
open(p,'w',encoding='utf-8',newline='').write(s)
