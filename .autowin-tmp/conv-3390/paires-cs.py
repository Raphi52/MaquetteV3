# Chaque ligne changée du C# : « n  fichier:ligne | avant -> après (seuls les mots changés, avec le contexte) »
import subprocess,re,sys
d=subprocess.run(['git','diff','-U0','1b9874b8b','HEAD','--',sys.argv[1]],capture_output=True,text=True,encoding='utf-8').stdout
f=None; out=[]
lines=d.split('\n'); i=0
while i<len(lines):
    l=lines[i]
    if l.startswith('+++ '): f=l[6:]
    m=re.match(r'@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@',l)
    if m:
        a=int(m[2] or 1); b=int(m[4] or 1); n=int(m[3])
        old=lines[i+1:i+1+a]; new=lines[i+1+a:i+1+a+b]
        for k,(x,y) in enumerate(zip(old,new)):
            x=x[1:].strip(); y=y[1:].strip()
            T=r'\w+|\W'
            X=re.findall(T,x); Y=re.findall(T,y)
            idx=[j for j,(u,v) in enumerate(zip(X,Y)) if u!=v]
            if not idx: continue
            segs=[]; last=-99
            for j in idx:
                if j-last>8: segs.append([j,j])
                else: segs[-1][1]=j
                last=j
            txt=' … '.join(''.join(Y[max(0,s-7):e+6]) for s,e in segs)
            out.append((f,n+k,txt))
        i+=a+b
    i+=1
cur=None
for f,n,t in out:
    if f!=cur: cur=f; print('=== '+f)
    print(f'{n}: {t[:150]}')
