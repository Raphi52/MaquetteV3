        var articles = codeProcessus == EcrivainDepotsBeneficiaires.CodeProcessus
            ? await ArticlesDasbenNonFacturesAsync(geste, lues, refus: true, dateDepot ?? geste.Maintenant.Date, ct)
            : await ArticlesReclamRefusAsync(geste, lues, codeProcessus == "DAS", ct);
        return (articles, [.. lues.OrderBy(l => l.Etat == "N" ? 0 : 1).Select(l => l.Id)]);
