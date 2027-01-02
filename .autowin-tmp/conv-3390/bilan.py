import re,sys
def lire(p):
    t=re.sub(r'\x1b\[[0-9;]*m','',open(p,encoding='utf-8').read())
    d={}
    for m in re.finditer(r'^ [❯✓×] (src/\S+) \((\d+) tests?(?: \| (\d+) failed)?',t,re.M): d[m.group(1)]=int(m.group(3) or 0)
    for m in re.finditer(r'^ FAIL +(src/\S+)(?: \[[^\]]*\])?\s*$',t,re.M): d[m.group(1)]=999
    return d
a=lire(sys.argv[1]);b=lire(sys.argv[2])
import shutil
for f in open('.autowin-tmp/conv-3390/rouges.txt').read().split():
    if b.get(f,999)>a.get(f,0):
        shutil.copy('.autowin-tmp/conv-3390/avant/'+f.replace('/','_'),'web/'+f); print('annulé',f,a.get(f),b.get(f))
