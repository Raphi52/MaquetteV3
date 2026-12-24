namespace RigV3.Serveur.Import;

/// <summary>
/// LES PIECES AU MODELE CIBLE (lot 26 du plan-ed72ac5b, 23/12/2026) : Base/migrations/DOC-001_pieces.sql ; modele-cible.md § 4.17. Une table neuve pour les neuf tables
/// de pieces de RIG v2 (GED_RIG et VIDIGED_INDEX compris) : une regle par source, le lot 9 ajoute les siennes. Les pieces ont donc des numeros neufs, leur cle V2 est
/// dans TableV2 et IdV2.
/// </summary>
public sealed class ReglesPieces : IReglesImport
{
    public string Domaine => "doc";

    public IEnumerable<TableImport> Tables => [DesDivergences];

    private static TableImport DesDivergences => ReglesPersonnes.Regle("doc.Piece", "DIVERGENCE_PJ", new OrigineV2("DIVERGENCE_PJ", "DIVPJ_ID_DIVPJ",
        [
            new("DIVPJ_ID_DIVER", "IdDivergence"), new("DIVPJ_NUM_ORDRE", "Ordre"), new("DIVPJ_TYPE_PJ", "TypePiece"), new("DIVPJ_NOM_FICHIER", "NomFichier"), new("DIVPJ_GUID", "GuidDocument"),
            new("DIVPJ_NB_PAGE", "NombrePages"), new("DIVPJ_TAILLE", "Taille"), new("DIVPJ_IS_DEMAT", "EstDematerialisee", new Conversion("sans reponse : non", "ISNULL({0}, 0)")),
            new("DIVPJ_DATE_CREATION", "CreeLe"),
        ]), ("IdDivergence", null));
}
