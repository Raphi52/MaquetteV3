import re,collections,ast
lex={}
for l in open('.autowin-tmp/conv-3390/lexique.txt',encoding='utf-8'):
    k,p,v=l.rstrip('\n').split('\t'); lex[k]=ast.literal_eval(v)
c=collections.Counter()
for l in open('.autowin-tmp/conv-3390/rouge.txt',encoding='utf-8'):
    m=re.match(r'\+\s+"([^:]+):(\d+) \[(.*?)\] (.*)",?$',l.rstrip())
    if m:
        for w in m[3].split(', '):
            if not w.startswith('«') and ' ' not in w: c[w.lower()]+=1
print(len(c))
print(' | '.join(f"{w}>{'/'.join(x for x,_ in lex.get(w,[])) or '??'}" for w,n in sorted(c.items())))
