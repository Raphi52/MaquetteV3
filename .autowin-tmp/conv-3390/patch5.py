def edit(p, pairs):
    s=open(p,encoding='utf-8',newline='').read()
    for a,b in pairs:
        assert a in s,(a)
        s=s.replace(a,b,1)
    open(p,'w',encoding='utf-8',newline='').write(s)
edit('web/src/test/sansAccent.ts', [
 ("\\bEchanges:/gu", "\\bEchanges:|(?<![\\p{L}])[\\p{L}-]+-(?=\\s|\\{|$)/gu"),
 ("const JamaisSansAccent = new Set(`", "const JamaisSansAccent = new Set(`\nentree\n"),
 ("      if (mot && fichier.startsWith('Serveur/')) return []\n", "      if (mot && fichier.startsWith('Serveur/')) return []\n      // Les codes de touche, comparés : la page écrit « Entrée » et « Échap » (EcranCorrespondances.Lisible).\n      if (/^(Entree|Echap)$/.test(texte) && fichier.startsWith('Pont/')) return []\n"),
])
edit('web/src/corriger.tmp.test.ts', [("const Choix: Record<string, string> = {", "const Choix: Record<string, string> = {\n  entree: 'entrée',")])
