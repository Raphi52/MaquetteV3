import re,os,unicodedata,collections,subprocess
def strip(w): return ''.join(c for c in unicodedata.normalize('NFD',w) if not unicodedata.combining(c))
acc=collections.Counter(); plain=collections.Counter()
W=re.compile(r"[A-Za-zÀ-ÖØ-öø-ÿ]+")
fs=subprocess.run(['git','ls-files','web/src','Pont','Serveur','Metier','Contrats','wwwroot','tests','docs/formation'],capture_output=True,text=True).stdout.splitlines()
for f in fs:
    if f.endswith(('.ts','.tsx','.cs','.md','.html')):
        t=open(f,encoding='utf-8',errors='ignore').read()
        for w in W.findall(unicodedata.normalize('NFC',t)):
            l=w.lower()
            (acc if strip(l)!=l else plain)[l]+=1
c={}
for w,n in acc.items(): c.setdefault(strip(w),[]).append((w,n))
with open('.autowin-tmp/conv-3390/lexique.txt','w',encoding='utf-8',newline='') as o:
    for k,v in sorted(c.items()):
        o.write(f"{k}\t{plain[k]}\t{sorted(v,key=lambda x:-x[1])[:3]}\n")
print(len(c))
