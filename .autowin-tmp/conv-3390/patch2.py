def edit(p, pairs):
    s=open(p,encoding='utf-8',newline='').read()
    for a,b in pairs:
        assert a in s,(a)
        s=s.replace(a,b,1)
    open(p,'w',encoding='utf-8',newline='').write(s)
edit('web/src/test/sansAccent.ts', [
 ("\nabandonne accepte", "\nbouge signe abandonne accepte"),
 ("'ferme', 'signe', 'valide'", "'ferme', 'valide'"),
 ("function textesDuScript", "export function textesDuScript"),
 ("const JamaisSansAccent = new Set(`", "const JamaisSansAccent = new Set(`\nrepondu repondue\n"),
])
edit('web/src/corriger.tmp.test.ts', [
 ("(\\S*(?:[_\\\\]|", "(\\S*(?:_|"),
 ("for (const faute of t.fautes) {", "for (const faute of [...t.fautes].sort((a, b) => Number(b.includes(' ')) - Number(a.includes(' ')))) {"),
])
