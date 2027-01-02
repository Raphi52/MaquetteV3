import json,re,sys
d=json.load(open('.autowin-tmp/conv-3390/v.json',encoding='utf-8'))
print(d['numFailedTests'],d['numPassedTests'])
seen={}
for f in d['testResults']:
    n=f['name'].replace('\\','/').split('/web/')[-1]
    if sys.argv[1:] and not any(a in n for a in sys.argv[1:]): continue
    for a in f['assertionResults']:
        if a['status']!='failed': continue
        m=re.sub(r'\x1b\[[0-9;]*m','',a['failureMessages'][0])
        l=re.search(re.escape(n.split('/')[-1])+r':(\d+)',m); l=l.group(1) if l else '?'
        if (n,l) in seen: continue
        seen[(n,l)]=1
        head=m.split('\n    at ')[0]
        L=head.split('\n')
        dif=[x for x in L if re.match(r'\s*[-+] ',x) and not re.match(r'[-+] (Expected|Received)',x.strip())]
        print('##',n.replace('src/',''),l,L[0][:300] if not dif else '')
        if dif: print('\n'.join(x[:200] for x in dif[:8]))
        elif 'Expected:' in m:
            e=re.search(r'Expected: (.*)',m); r=re.search(r'Received: (.*)',m)
            if e and r:
                e,r=e[1],r[1]; k=next((i for i,(x,y) in enumerate(zip(e,r)) if x!=y),0)
                print(' E',e[max(0,k-60):k+60]); print(' R',r[max(0,k-60):k+60])
