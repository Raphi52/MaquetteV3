        var articles = code == EcrivainDepotsBeneficiaires.CodeProcessus
            ? await ArticlesDasbenNonFacturesAsync(geste, lues, refus: false, dateDepot ?? geste.Maintenant.Date, ct)
            : await ArticlesReclamRefusAsync(geste, lues, code == "DAS", ct);
        return (articles, [.. lues.Select(l => l.Id)]);
    }

    // fix-ok: extension, pas un correctif (lot 47 du plan-0b5d53ce, 11/12/2026) -- les frais d'un refus ou d'une reclamation des beneficiaires
    // effectifs etaient refuses au champ (« ce dépôt ne calcule pas les frais d'un refus ») et leurs refus non factures recevaient les
    // articles du DCA (21-RCDCARET, 804) au lieu de ceux du reglage DASBEN_TARIFS_REFUS.
    /// <summary>
    /// PROC_DASBEN._GetArticlesWithParametrage (RIG\DLL\Processus\PROC_DASBEN\PROC_DASBEN.cs:887-915) : les articles d'UN refus
    /// (LstArticlesRefus, réglage DASBEN_TARIFS_REFUS) ou d'UNE réclamation (LstArticlesReclam, DASBEN_TARIFS_RECLAM) des bénéficiaires
    /// effectifs -- les codes du réglage séparés par « ; » ; en recommandé, un titre (TI) prend sa variante « -LRAR » quand elle existe ; un
    /// code que la composition d'un autre contient est retiré (une fois) ; chacun à sa correspondance à la date de dépôt, quantité 1,
    /// <paramref name="commentaire"/> (« numéro désignation », _commentaireArticle). RIG_DEV (et la copie de dev) : 18-DASBENRET et
    /// 18-DASBENREC, menés à 26-DASBENRET (titre : 26-1 et 26-9 ; sa variante -LRAR y ajoute 806). RIG v2 ne facture rien quand le réglage
    /// manque, et s'arrête sur une exception quand il est vide ou nomme un article absent (Article.GetArticle null) : la V3 le dit sur la case
    /// (<c>Motif</c>), que l'agent décoche pour saisir ses articles.
    /// </summary>
    private static async Task<(List<ArticleDemande> Articles, string? Motif)> ArticlesDasbenAsync(GesteEnCours geste, bool refus, bool lrar,
        string? commentaire, DateTime dateDepot, CancellationToken ct)
    {
        var reglage = refus ? "DASBEN_TARIFS_REFUS" : "DASBEN_TARIFS_RECLAM";
        var quoi = refus ? "d'un refus" : "d'une réclamation";
        if (await ReglageAsync(geste, reglage, ct) is not { Length: > 0 } valeur)
            return ([], $"le greffe n'a pas les tarifs {quoi} des bénéficiaires effectifs (réglage {reglage} vide ou absent) ; décochez la case et saisissez ces articles dans « Articles ».");
        var lus = valeur.Split(';');
        var codes = lus.ToList();
        foreach (var lu in lus)
        {
            if (await ArticleParCodeAsync(geste, lu, ct) is not { } article)
                return ([], $"le réglage {reglage} nomme « {lu} », qui n'est pas un article de la base du greffe ; décochez la case et saisissez ces articles dans « Articles ».");
            var id = article.Id;
            if (article.Type == "TI" && lrar && await ArticleParCodeAsync(geste, lu + "-LRAR", ct) is { } variante)
            {
                codes[codes.FindIndex(c => c == lu)] = lu + "-LRAR";
                id = variante.Id;
            }
            foreach (var (fils, _) in await CompositionAsync(geste, id, ct))
                codes.Remove(fils);
        }
        var articles = new List<ArticleDemande>();
        foreach (var c in codes) articles.Add(new ArticleDemande(await CorrespondanceAsync(geste, c, dateDepot, ct) ?? c, 1, commentaire));
        return (articles, null);
    }

    /// <summary>
    /// ReclamationRefusAFacturerExtended.ArticlesDASBEN (Outils\DLL\RigMetier\ActionRcs\ReclamationRefusAFacturer.cs:209-237) : les articles
    /// des réclamations puis des refus non facturés d'un DBE -- pour chaque groupe, les articles en lettre simple (ArticlesDasbenAsync) au
    /// nombre de ses lignes « LS », puis ceux en recommandé au nombre de ses lignes « LRAR », commentaire « le &lt;date&gt;, le &lt;date&gt; »
    /// (dates distinctes) ; une quantité 0 n'est pas facturée (Facture.cs:1004). Les refus non facturés prennent les tarifs d'un refus, les
    /// réclamations de la demande ceux d'une réclamation (PROC_DASBEN.cs:271-290). Un réglage manquant : aucun article, comme RIG v2.
    /// </summary>
    private static async Task<List<ArticleDemande>> ArticlesDasbenNonFacturesAsync(GesteEnCours geste,
        IReadOnlyList<(int Id, string Etat, DateTime Date, string Mode, int Demande)> lues, bool refus, DateTime dateDepot, CancellationToken ct)
    {
        var articles = new List<ArticleDemande>();
        if (lues.Count == 0) return articles;
        var (simple, _) = await ArticlesDasbenAsync(geste, refus, lrar: false, null, dateDepot, ct);
        var (recommande, _) = await ArticlesDasbenAsync(geste, refus, lrar: true, null, dateDepot, ct);
        foreach (var etat in new[] { "N", "O" })
        {
            var groupe = lues.Where(l => l.Etat == etat).ToList();
            if (groupe.Count == 0) continue;
            var commentaire = string.Join(", ", groupe.Select(l => $"le {l.Date:dd/MM/yyyy}").Distinct());
            var (ls, lr) = (groupe.Count(l => l.Mode == "LS"), groupe.Count(l => l.Mode == "LRAR"));
            if (ls > 0) articles.AddRange(simple.Select(a => a with { Quantite = ls, Commentaire = commentaire }));
            if (lr > 0) articles.AddRange(recommande.Select(a => a with { Quantite = lr, Commentaire = commentaire }));
        }
        return articles;
    }

    /// <summary>Article.GetArticle : l'article de code RIG <paramref name="code"/>, son id et son type ; null s'il n'existe pas.</summary>
    private static async Task<(int Id, string Type)?> ArticleParCodeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ARTCL_ID_ARTCL, ISNULL(RTRIM(ARTCL_TYPE_ARTICLE), '') FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = @c ORDER BY ARTCL_ID_ARTCL
            """, ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.GetString(1)) : null;
    }
