import re,json,unicodedata,shutil,collections,subprocess
def nu(s): return ''.join(c for c in unicodedata.normalize('NFD',s) if not unicodedata.combining(c))
pairs=json.load(open('.autowin-tmp/conv-3390/paires.json',encoding='utf-8'))
W=re.compile(r'[^\W\d_]+')
mots=collections.defaultdict(collections.Counter)
for a,b in pairs.items():
    x=W.findall(a);y=W.findall(b)
    if len(x)==len(y):
        for p,q in zip(x,y):
            if p!=q and nu(q)==p: mots[p][q]+=1
m={k:v.most_common(1)[0][0] for k,v in mots.items() if len(k)>1}
lit=re.compile(r"'(?:[^'\\\n]|\\.)*'|\"(?:[^\"\\\n]|\\.)*\"|`(?:[^`\\]|\\.)*`|/\^?(?:[^/\\\n]|\\.)+/[a-z]*(?=[\s,)\]}])|(?<=>)[^<>{}\n]+(?=<)")
for f in open('.autowin-tmp/conv-3390/rouges.txt').read().split():
    p='web/'+f
    s=open(p,encoding='utf-8',newline='').read()
    open('.autowin-tmp/conv-3390/avant/'+f.replace('/','_'),'w',encoding='utf-8',newline='').write(s)
    def rep(t):
        x=t.group()
        if 'rig-' in x or re.match(r"['\"]\.{1,2}/",x): return x
        return re.sub(r'(?<![\w.\[-])[^\W\d_]+(?![\w\]-])',lambda w:m.get(w.group(),w.group()),x)
    lines=s.split('\n')
    n='\n'.join(l if l.lstrip().startswith(('//','import ','*','/*')) else lit.sub(rep,l) for l in lines)
    open(p,'w',encoding='utf-8',newline='').write(n)
print(len(m))
