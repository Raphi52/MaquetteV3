def edit(p, pairs):
    s=open(p,encoding='utf-8',newline='').read()
    for a,b in pairs:
        assert a in s,(a)
        s=s.replace(a,b,1)
    open(p,'w',encoding='utf-8',newline='').write(s)
edit('web/src/test/sansAccent.ts', [
 ("  const t = s.trim()\n", "  const t = s.trim()\n  // Une classe ou un sélecteur CSS.\n  if (/\\.rig-|(^| )rig-[\\w-]|^[.#]\\w|\\[open\\]/.test(t)) return false\n"),
 ("if (seLit(texte) && !nommeUnChamp(", "if (seLit(texte) && !estCompare(code, debut) && !nommeUnChamp("),
 ("/** Le nom d'un champ de modèle", "/** Un texte comparé ou cherché, même à plusieurs mots : il doit rester celui de ce qu'il reconnaît. */\nconst estCompare = (code: string, debut: number) =>\n  /(\\b(Contains|StartsWith|EndsWith|IndexOf|Equals)\\(|[=!]= |\\bcase |\\b(is|or) )[$@]*$/.test(code.slice(Math.max(0, debut - 14), debut))\n\n/** Le nom d'un champ de modèle"),
 ("case 'Literal': if (typeof n.value === 'string' && !(code_ && motSeul(n.value)))", "case 'Literal': if (typeof n.value === 'string' && !(code_ && (motSeul(n.value) || compare_)))"),
 ("const visiter = (n: Noeud, toujours: boolean, code_ = false) => {", "const visiter = (n: Noeud, toujours: boolean, code_ = false, compare_ = false) => {"),
 ("        if (estNoeud(e)) visiter(e, false, compare || (cle === 'arguments' && appele !== undefined) || (code_ && n.type === 'ConditionalExpression' && cle !== 'test'))",
  "        const cherche = compare || (cle === 'arguments' && /^(includes|startsWith|endsWith|indexOf|has)$/.test(methode)) || (n.type === 'MemberExpression' && cle === 'object' && compare_)\n        if (estNoeud(e)) visiter(e, false, cherche || (cle === 'arguments' && appele !== undefined) || (code_ && n.type === 'ConditionalExpression' && cle !== 'test'), cherche || (compare_ && n.type === 'ArrayExpression'))"),
 ("    for (const [cle, valeur] of Object.entries(n)) {\n      // Les clés", "    const methode = (n.callee as { property?: { name?: string } } | undefined)?.property?.name ?? ''\n    // « ['A', 'B'].includes(x) » : la liste est comparée.\n    if (/^(includes|indexOf)$/.test(methode)) { const objet = (n.callee as { object?: Noeud }).object; if (objet) visiter(objet, false, true, true) }\n    for (const [cle, valeur] of Object.entries(n)) {\n      if (cle === 'callee' && /^(includes|indexOf)$/.test(methode)) continue\n      // Les clés"),
])
