import re,subprocess,unicodedata
def nu(s): return ''.join(c for c in unicodedata.normalize('NFD',s) if not unicodedata.combining(c))
for f in subprocess.run(['git','diff','--name-only','--','web/src'],capture_output=True,text=True).stdout.split():
    if '.test.' not in f: continue
    s=open(f,encoding='utf-8',newline='').read()
    n=re.sub(r'rig-[\w-]+',lambda m:nu(m.group()),s)
    n=re.sub(r'détails(?=[\[\s\'">.])(?=[^\n]*\))',lambda m:'details',n) if 'querySelector' in n else n
    n=re.sub(r"(querySelector(?:All)?(?:<\w+>)?\(|closest(?:<\w+>)?\()([^\n]*?)\)",lambda m:m.group(1)+nu(m.group(2))+')' if re.search(r'[.\[]',m.group(2)) and 'has-text' not in m.group(2) and not re.search(r'\[(aria-label|title)',m.group(2)) else m.group(),n)
    if n!=s: open(f,'w',encoding='utf-8',newline='').write(n); print(f)
