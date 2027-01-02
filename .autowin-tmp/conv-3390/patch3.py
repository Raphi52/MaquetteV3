def edit(p, pairs):
    s=open(p,encoding='utf-8',newline='').read()
    for a,b in pairs:
        assert a in s,(a)
        s=s.replace(a,b,1)
    open(p,'w',encoding='utf-8',newline='').write(s)
edit('web/src/test/sansAccent.ts', [
 ("|-\\.(xlsx|docx|pdf)$|", "|-\\s*\\.(xlsx|docx|pdf)$|"),
 ("|été|jamais|", "|été|ete|jamais|"),
 ("(e)(s?)(?![\\p{L}\\p{N}_'’-])", "(e)(s?)(?![\\p{L}\\p{N}_'’(-])"),
])
edit('web/src/corriger.tmp.test.ts', [
 ("|bien|été|jamais|", "|bien|été|ete|jamais|"),
 ("if (t.fautes.some((f) => f.startsWith('«'))) m = accentuerTournures(m)", "m = accentuerTournures(m)"),
 ("const Choix: Record<string, string> = {", "const Choix: Record<string, string> = {\n  peuplee: 'peuplée', repondu: 'répondu', repondue: 'répondue',"),
])
