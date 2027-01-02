def edit(p, pairs):
    s=open(p,encoding='utf-8',newline='').read().replace('\r\n','\n')
    for a,b in pairs:
        assert a in s,(a)
        s=s.replace(a,b,1)
    open(p,'w',encoding='utf-8',newline='').write(s)
edit('web/src/test/sansAccent.ts', [
 ("function textesDuScript(fichier: string, code: string): { position: number; texte: string }[] {", "function textesDuScript(fichier: string, code: string): { position: number; fin: number; texte: string }[] {"),
 ("/** Tous les textes lus à l'écran", "/** Les mots d'un type fermé de la page (« type TypeGesteVue = 'Creer' | 'Decider' ») : des codes, que le C# compare. */\nfunction codesDesTypes(sources: readonly string[]): Set<string> {\n  return new Set(sources.filter((f) => /\\.tsx?$/.test(f)).flatMap((f) =>\n    readFileSync(f, 'utf8').split('\\n').filter((l) => /^\\s*(export )?type \\w+ =|^\\s*\\| '/.test(l) || /\\b\\w+\\??: '\\p{L}+' \\| '/u.test(l))\n      .flatMap((l) => [...l.matchAll(/'(\\p{Lu}\\p{L}*)'/gu)].map((m) => m[1]!))))\n}\n\n/** Tous les textes lus à l'écran"),
 ("  return sources.flatMap((chemin) => {\n", "  const codes = codesDesTypes(sources)\n  return sources.flatMap((chemin) => {\n"),
 ("      const mot = motSeul(texte)\n", "      const mot = motSeul(texte)\n      // Un code d'un type fermé, sauf écrit comme libellé (« libelle: 'Créer' »).\n      if (mot && codes.has(texte) && !/(libelle|titre|label|aide)\\??: ?['\"]?$|>\\s*$/.test(code.slice(Math.max(0, position - 12), position))) return []\n"),
])
