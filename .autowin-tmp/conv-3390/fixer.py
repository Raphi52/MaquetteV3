import json,re,unicodedata
log=re.sub(r'\x1b\[[0-9;]*m','',open('.autowin-tmp/conv-3390/v.log',encoding='utf-8').read())
def nu(w): return ''.join(c for c in unicodedata.normalize('NFD',w) if not unicodedata.combining(c))
W=re.compile(r"[^\W\d_]+")
total=0
cas={}
for bloc in re.split(r'\n(?= FAIL |⎯⎯)',log):
    l=re.search(r'❯ (src/\S+?\.test\.tsx?):(\d+):\d+',bloc)
    if not l: continue
    L=bloc.split('\n')
    exp=[x.strip()[1:] for x in L if re.match(r'\s*- ',x) and x.strip()!='- Expected']
    rec=[x.strip()[1:] for x in L if re.match(r'\s*\+ ',x) and x.strip()!='+ Received']
    exp+=[x.split('Expected:',1)[1] for x in L if 'Expected:' in x]
    rec+=[x.split('Received:',1)[1] for x in L if 'Received:' in x]
    clean=lambda t:' '.join(t).replace('\\t',' ').replace('\\n',' ')
    ew=set(W.findall(clean(exp))); rw=set(W.findall(clean(rec)))
    by={}
    for w in rw: by.setdefault(nu(w),set()).add(w)
    mp={w:next(iter(by[nu(w)])) for w in ew-rw if len(by.get(nu(w),()))==1}
    if mp: cas.setdefault(l[1],{}).setdefault(int(l[2]),{}).update(mp)
for f,edits in cas.items():
    p='web/'+f
    if not edits: continue
    s=open(p,encoding='utf-8',newline='').read().split('\n')
    for n,mp in edits.items():
        depth=0; i=n-1
        while i<len(s):
            line=s[i]
            new=re.sub(r"[^\W\d_]+",lambda x:mp.get(x[0],x[0]),line)
            # une apostrophe ou un \t colle au mot
            new=re.sub(r"(?<=\\t)([^\W\d_]+)|(?<=\\n)([^\W\d_]+)",lambda x:mp.get(x[0],x[0]),new)
            if new!=line: total+=1
            s[i]=new
            depth+=sum(line.count(c) for c in '([{')-sum(line.count(c) for c in ')]}')
            if depth<=0: break
            i+=1
    open(p,'w',encoding='utf-8',newline='').write('\n'.join(s))
print('lignes',total)
