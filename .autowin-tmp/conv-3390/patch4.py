def edit(p, pairs):
    s=open(p,encoding='utf-8',newline='').read()
    for a,b in pairs:
        assert a in s,(a)
        s=s.replace(a,b,1)
    open(p,'w',encoding='utf-8',newline='').write(s)
edit('web/src/test/sansAccent.ts', [
 ("const JamaisSansAccent = new Set(`", "const JamaisSansAccent = new Set(`\ndepassent acceptes abrege echap numerises comptabilite\n"),
 ("|reste|restent|rien|", "|répond|répondent|repond|repondent|trouvée?s?|reste|restent|rien|"),
 ("if (/\\s/.test(t)) return true", "// Un blanc au bord : un morceau de phrase (« ' pieces' »).\n  if (/\\s/.test(s)) return true"),
])
edit('web/src/corriger.tmp.test.ts', [
 ("const Choix: Record<string, string> = {", "const Choix: Record<string, string> = {\n  depassent: 'dépassent', acceptes: 'acceptés', abrege: 'abrégé', echap: 'échap', numerises: 'numérisés', comptabilite: 'comptabilité',"),
])
