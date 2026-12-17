namespace RigV3Desktop.Pont;

/// <summary>Une valeur du formulaire portee au document (libelle, valeur).</summary>
public sealed record ValeurDocumentVue(string Libelle, string Valeur);

/// <summary>Une feuille de l'apercu : son numero et son texte (DocumentPartage.TextePage).</summary>
public sealed record FeuilleDocumentVue(int Numero, string Texte);

/// <summary>La piece affichee dans la fenetre detachee.</summary>
/// <param name="Fichier">Le vrai PDF, relatif a wwwroot ; vide = apercu texte.</param>
/// <param name="Feuilles">Au moins une feuille, meme pour une piece sans page.</param>
public sealed record PieceDetacheeVue(string Extension, int Pages, string Date, string Libelle,
                                      bool APdf, string Fichier, ValeurDocumentVue[] Valeurs,
                                      FeuilleDocumentVue[] Feuilles)
{
    /// <summary>Une piece du greffe dont le fichier ne s'affiche pas : pourquoi, a la place du document.</summary>
    public DocumentPiece? Document { get; init; }
}

/// <summary>Une piece de la liste laterale de la fenetre detachee.</summary>
/// <param name="Cle">Son rang dans DocumentDetache.PiecesDuSommaire : ce que la page renvoie au clic.</param>
/// <param name="Icone">Sa nature (AccesGed.CodeIcone), dessinee comme dans l'arbre.</param>
public sealed record PieceSommaireVue(int Cle, string Libelle, string Icone, string Date, int Pages);

/// <summary>Un groupe de la liste laterale : une rubrique, ou les pieces hors rubrique (titre vide).</summary>
/// <param name="Teinte">La couleur de son intercalaire, celle de sa carte dans le classeur (1 a 8) ; 0 hors rubrique.</param>
public sealed record GroupeSommaireVue(string Domaine, string Titre, PieceSommaireVue[] Pieces, int Teinte);

/// <summary>
/// Pont de la FENETRE DETACHEE du document (web/src/composants/DocumentDetacheVue.tsx) :
/// le meme apercu que la 3e zone de l'ecran VDossier, seul dans sa fenetre, avec
/// sur le cote la liste des pieces du dossier pour passer de l'une a l'autre.
///
/// RacineDocumentDetache (Pont/Racines.cs) garde l'abonnement a l'emplacement de
/// SA fenetre (DocumentPartage, service de l'application qui ne traverse pas vers
/// React) et, a chaque changement, passe a React la piece et la liste decrites ici.
/// La decoupe en pages reste celle de DocumentPartage.TextePage : elle n'existe
/// qu'une fois.
/// </summary>
public static class DocumentDetacheVue
{
    /// <summary>La liste laterale de cet emplacement : vide quand la fenetre n'a pas de dossier
    /// (document recu du serveur), et la page ne montre alors pas de liste.</summary>
    public static GroupeSommaireVue[] Sommaire(DocumentDetache emplacement)
    {
        var cle = 0;
        return emplacement.Sommaire
            .Select(g => new GroupeSommaireVue(g.Domaine, g.Titre,
                g.Pieces.Select(p => new PieceSommaireVue(cle++, p.Libelle, AccesGed.CodeIcone(p.Piece), p.Piece.Date, p.Piece.Pages)).ToArray(),
                g.Teinte))
            .ToArray();
    }

    /// <summary>La cle de la piece affichee dans la liste laterale, ou null quand elle n'y est pas.
    /// Par reference : NoeudGed est un record, deux pieces de meme contenu resteraient egales.</summary>
    public static int? Courante(DocumentDetache emplacement)
    {
        var pieces = emplacement.PiecesDuSommaire();
        for (var i = 0; i < pieces.Count; i++)
            if (ReferenceEquals(pieces[i], emplacement.Piece)) return i;
        return null;
    }

    /// <summary>La piece ouverte dans cet emplacement, ou null quand aucune ne l'est.</summary>
    public static PieceDetacheeVue? Vue(DocumentDetache emplacement)
    {
        var piece = emplacement.Piece;
        if (piece is null) return null;
        // Une piece du greffe : son vrai fichier, ou ce qui se dit a sa place ; jamais un texte de demonstration.
        if (emplacement.Document is { } document)
            return new PieceDetacheeVue(piece.Extension, piece.Pages, piece.Date, piece.Libelle, document.Adresse.Length > 0, document.Adresse, [], [])
            {
                Document = document.Adresse.Length > 0 ? null : document,
            };
        // Un texte plus long que ses pages annoncees se montre en entier (l'extrait Kbis d'un dossier du greffe, Pont/DossierDuGreffe.cs).
        var total = Math.Max(Math.Max(1, piece.Pages), DocumentPartage.PagesDuTexte(piece.Apercu));
        return new PieceDetacheeVue(
            piece.Extension, piece.Pages, piece.Date, piece.Libelle, piece.APdf, piece.Fichier,
            (emplacement.Valeurs ?? []).Select(v => new ValeurDocumentVue(v.Libelle, v.Valeur)).ToArray(),
            Enumerable.Range(1, total).Select(f => new FeuilleDocumentVue(f, DocumentPartage.TextePage(piece, f))).ToArray());
    }
}
