import re
p='web/src/test/sansAccent.ts'
s=open(p,encoding='utf-8',newline='').read()
def rep(a,b):
    global s
    assert a in s,(a)
    s=s.replace(a,b)
m=s.index("const JamaisSansAccent"); n=s.index("const ParticipeApresAuxiliaire")
s=s[:m]+re.sub(r"(?<![\w])[Pp]araphes?(?![\w])[ ]?","",s[m:n])+s[n:]
rep("[\\s'’(«]","[\\s'’(«\"`>]")
rep("(^)(A)(?=","(^[\"'`]?)(A)(?=")
rep("|« ?[a-z]+ ?»|<\\/?[a-z]+/gu","|« ?[a-z]+ ?»|<\\/?[A-Za-z]+|\\{[^{}]*\\}|\\\\?\"[a-z]+\\\\?\":|\\bEchanges:/gu")
rep("if (/^[A-Z_]{4,}=/.test(t)) return false","if (/^[A-Z_]{4,}=|-\\.(xlsx|docx|pdf)$|^edition- |;\\w+=/.test(t)) return false")
open(p,'w',encoding='utf-8',newline='').write(s)
p='web/src/corriger.tmp.test.ts'
c=open(p,encoding='utf-8',newline='').read()
c=c.replace(" paraphe: 'paraphe', paraphes: 'paraphes',","")
open(p,'w',encoding='utf-8',newline='').write(c)
