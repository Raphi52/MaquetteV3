namespace RigV3.Serveur.Import;

/// <summary>
/// CE QUE LE PARTENAIRE A DÉJÀ REÇU DES LISTES DU GREFFE (lot 18 du plan-30d57fd7, Socle/Echanges/InterJuridictions*.cs) : les colonnes ..._TOP_EXPERIAN et ..._DATE_EXPERIAN de quinze listes de RIG v2,
/// dans une seule table. Un code jamais envoyé n'y a pas de ligne.
/// </summary>
public sealed class ReglesInterJuridictions : IReglesImport
{
    /// <summary>La famille d'instance (J22) d'une chambre, d'une section ou d'un cabinet chez le partenaire : son nom dans edi.EquivalenceCode.</summary>
    internal const string FamillesInstance = "InterconnexionJ22";

    /// <summary>La liste de RIG v2, le préfixe de ses colonnes, son code et le libellé qu'elle envoie.</summary>
    private static readonly (string Table, string Prefixe, string Code, string Libelle)[] Listes =
    [
        De("CHAMBRE", "R_CHAMBRE", "SIMPLIFIE_EDIT"), De("SECTION", "R_SECTION", "SIMPLIFIE_EDIT"), De("CODE_CABINET", "R_CODECABINE", "SIMPLIFIE_EDIT"), De("TYPE_AUD_CAB", "R_TYPEAUDCAB", "LIBELLE_ECRAN"),
        De("CODE_ACTE_PROCE", "R_CODEACTEPR", "DEVELOPPE_EDIT"), De("NATURE_AFFAIRE", "R_NATUREAFFA", "DEVELOPPE_EDIT"), De("CATEGORIE_DEPOT", "R_CATEGORIED", "DEVELOPPE_EDIT"),
        De("TYPE_DECISION", "R_TYPEDECISI", "DEVELOPPE_EDIT"), De("FORME_JURIDIQUE_UTI", "R_FORMEJURID", "EXHAUSTIF_EDIT"), De("CODE_PLUMITIF", "R_CODEPLUMIT", "DEVELOPPE_EDIT"),
        De("TYPE_CLASSEMENT", "R_TYPECLASSE", "DEVELOPPE_EDIT"), De("CALENDRIER", "R_CALENDRIER", "DEVELOPPE_EDIT"),
        Personne("GREFFIER_ASSERMENTE", "GRASS"), Personne("JUGE", "JUG"), Personne("PARQUETIER", "PRQTR"),
    ];

    private static (string, string, string, string) De(string table, string prefixe, string libelle) => (table, prefixe, $"{prefixe}_VALEUR", $"{prefixe}_{libelle}");

    private static (string, string, string, string) Personne(string table, string prefixe) => (table, prefixe, $"{prefixe}_ID_{prefixe}", "");

    /// <summary>Celles que la V3 lit encore dans v2 : seul le suivi de leurs envois en est repris. La regle qui les reprendra les retire d'ici.</summary>
    private static readonly string[] EncoreEnV2 = ["NATURE_AFFAIRE", "TYPE_DECISION", "CODE_PLUMITIF", "TYPE_CLASSEMENT", "JUGE", "PARQUETIER"];

    /// <summary>Le code est un texte ; celui d'une personne ou d'une audience est son numéro.</summary>
    private static readonly Conversion EnTexte = Conversion.EnType("nvarchar(20)");

    public string Domaine => "edi";

    // L'étiquette (TableV2) distingue ces lignes de celles que la même liste donne ailleurs ; la source reste la table (OrigineV2).
    public IEnumerable<TableImport> Tables =>
    [
        .. Envois, .. new[] { ("CHAMBRE", "R_CHAMBRE", "pcol.Chambre"), ("SECTION", "R_SECTION", "pcol.Section"), ("CODE_CABINET", "R_CODECABINE", "pcol.Cabinet") }.Select(l => Famille(l.Item1, l.Item2, l.Item3)),
        // Une audience supprimée se note par son ancien numéro : c'est lui que le partenaire connaît.
        ReglesPersonnes.Regle("edi.EnvoiListe", "AUDIENCE_CABINET_SUPPRIMEE (envois)", new OrigineV2("AUDIENCE_CABINET_SUPPRIMEE", "AUDNCS_ID_AUDNCS",
            [new("", "Liste", Conversion.Constante("AUDIENCE_CABINET_SUPPRIMEE")), new("AUDNCS_ID_AUDNC", "CodeGreffe", EnTexte), new("AUDNCS_TOP_DIFFUSION", "EstEnvoye"), new("AUDNCS_DATE_DIFFUSION", "EnvoyeLe")])
            { EstComplement = true, Filtre = "AUDNCS_TOP_DIFFUSION = 1" }),
    ];

    /// <summary>La famille d'instance (J22) que le partenaire donne à une chambre, une section ou un cabinet.</summary>
    private static TableImport Famille(string table, string prefixe, string liste) => ReglesPersonnes.Regle("edi.EquivalenceCode", $"{table} ({FamillesInstance})", new OrigineV2(table, $"{prefixe}_VALEUR",
        [
            new("", "Partenaire", Conversion.Constante(FamillesInstance)), new("", "Liste", Conversion.Constante(liste)), new($"{prefixe}_VALEUR", "CodeGreffe"),
            new($"{prefixe}_INFOGREFFE_J22", "CodePartenaire"),
        ]) { EstComplement = true, Filtre = $"{prefixe}_INFOGREFFE_J22 <> ''" });

    private static IEnumerable<TableImport> Envois => Listes.Select(l => ReglesPersonnes.Regle("edi.EnvoiListe", $"{l.Table} (envois)", new OrigineV2(l.Table, l.Code,
        [
            new("", "Liste", Conversion.Constante(l.Table)), new(l.Code, "CodeGreffe", EnTexte),
            l.Libelle.Length > 0 ? new(l.Libelle, "Libelle") : new($"{l.Prefixe}_NOM", "Libelle", new Conversion("nom et prenom", $"LEFT(CONCAT({{0}}, '|', {l.Prefixe}_PRENOM), 400)")),
            new($"{l.Prefixe}_TOP_EXPERIAN", "EstEnvoye"), new($"{l.Prefixe}_DATE_EXPERIAN", "EnvoyeLe"),
        ]) { EstComplement = true, EstEncoreEnV2 = EncoreEnV2.Contains(l.Table), Filtre = $"{l.Prefixe}_TOP_EXPERIAN = 1 OR {l.Prefixe}_DATE_EXPERIAN IS NOT NULL" }));
}
