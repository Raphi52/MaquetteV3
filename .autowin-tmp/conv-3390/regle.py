p='web/src/test/sansAccent.ts'
s=open(p,encoding='utf-8',newline='').read()
a=s.index("  [/(?<![\\p{L}\\p{N}_'’.-])(?:d|l|s|n|qu|j|aujourd) ")
b=s.index('\n',a)
new="  [/(?<![\\p{L}\\p{N}_'’.-])(?:[dDlLnNsS]|[Qq]u|[Jj]|[Aa]ujourd) (?=[aàâeéèêiîoôuh]\\p{Ll})/u, 'apostrophe manquante'],\n  [/(?<![\\p{L}\\p{N}_])A (?=(?:moi|traiter|faire|signer|envoyer|venir|voir)(?![\\p{L}]))/u, '« A » pour « À »'],"
s=s[:a]+new+s[b:]
open(p,'w',encoding='utf-8',newline='').write(s)
