import json,re
d=json.load(open('.autowin-tmp/conv-3390/v.json',encoding='utf-8'))
print(d['numFailedTests'],d['numPassedTests'])
for f in d['testResults']:
    r=[a for a in f['assertionResults'] if a['status']=='failed']
    if not r and f['status']!='failed': continue
    n=f['name'].replace('\\','/').split('/web/')[-1]
    for a in r:
        m=a['failureMessages'][0]
        l=re.search(re.escape(n.split('/')[-1])+r':(\d+)',m)
        head=re.sub(r'\x1b\[[0-9;]*m','',m).split('\n')[0]
        print(n.replace('src/',''),l.group(1) if l else '?',head[:110])
    if not r: print('SUITE',n,f['message'][:300])
