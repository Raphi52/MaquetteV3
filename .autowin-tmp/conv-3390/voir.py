import re
log=re.sub(r'\x1b\[[0-9;]*m','',open('.autowin-tmp/conv-3390/v.log',encoding='utf-8').read())
seen=set()
for bloc in re.split(r'\n(?= FAIL |⎯⎯)',log):
    l=re.search(r'❯ (src/\S+?\.test\.tsx?):(\d+):\d+',bloc)
    if not l or (l[1],l[2]) in seen: continue
    seen.add((l[1],l[2]))
    L=bloc.split('\n')
    print('##',l[1].replace('src/',''),l[2])
    dif=[x for x in L if re.match(r'\s*[-+] |Expected:|Received:',x) and x.strip() not in('- Expected','+ Received')]
    if dif: print('\n'.join(x[:170] for x in dif[:6]))
    else: print([x for x in L if 'Error' in x][:1].__str__()[:250])
    src=open('web/'+l[1],encoding='utf-8').read().split('\n')
    print('  >',src[int(l[2])-1].strip()[:200])
