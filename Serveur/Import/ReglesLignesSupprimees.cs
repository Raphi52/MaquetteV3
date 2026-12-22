namespace RigV3.Serveur.Import;

/// <summary>
/// LES LIGNES SUPPRIMEES (soc.LigneSupprimee, SOC-029 ; modele-cible.md § 2.4) : les tables _SUPPRIMEE et _HISTO de RIG v2 dans une seule, la ligne entiere en
/// JSON aux noms de colonnes de la table neuve ou elle vivait. Une source par table V2 (TableV2). Au lot 16 (22/12/2026) : les audiences. Les lots 8, 18 et
/// 20 a 22 ajoutent la leur ici.
/// </summary>
public sealed class ReglesLignesSupprimees : IReglesImport
{
    public string Domaine => "soc";

    /// <summary>L'audience supprimee, aux colonnes de pcol.Audience. DiffuseeLe n'y est plus (edi.Transmission, lot 24) : l'ecran des audiences
    /// supprimees la montre, elle reste donc dans la ligne gardee.</summary>
    private const string Audience = """
        (SELECT AUDNCS_AUDIENCE AS EstAudience, AUDNCS_TYPE_AUD_CAB AS TypeAudience, AUDNCS_TYPE_CLASSEMENT_ADMIS AS TypesClassementAdmis, AUDNCS_DATE AS DateAudience,
                AUDNCS_HEURE AS Heure, AUDNCS_NOMBRE_APPELS AS NombreAppels, AUDNCS_NUM_APPEL_ATTRIB AS ANumerosAppelAttribues, AUDNCS_PUBLIQUE AS EstPublique,
                AUDNCS_CHAMBRE AS Chambre, AUDNCS_SECTION AS Section, AUDNCS_ETAT_AUDIENCE AS EtatAudience, AUDNCS_DEBUT_REEL AS DebutReel, AUDNCS_ID_JUG AS IdJuge,
                AUDNCS_ID_GRASS AS IdGreffierAssermente, AUDNCS_CODE_CABINET AS Cabinet, AUDNCS_ETAT_CABINET AS EtatCabinet, AUDNCS_TOP_DIFFUSION AS EstDiffusee,
                AUDNCS_NON_DISPONIBLE_WEB AS EstNonDisponibleWeb, AUDNCS_DATE_DIFFUSION AS DiffuseeLe FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
        """;

    public IEnumerable<TableImport> Tables =>
    [
        new("soc.LigneSupprimee", $"""
            SELECT AUDNCS_ID_AUDNCS AS IdV2, N'pcol.Audience' AS TableV3, AUDNCS_ID_AUDNC AS IdLigne, {Audience} AS Contenu,
                   AUDNCS_AUTEUR_SUPPRESSION AS SupprimeePar, AUDNCS_DATE_SUPPRESSION AS SupprimeeLe
            FROM dbo.AUDIENCE_CABINET_SUPPRIMEE ORDER BY AUDNCS_ID_AUDNCS
            """, "SELECT COUNT(*) FROM dbo.AUDIENCE_CABINET_SUPPRIMEE")
        {
            TableV2 = "AUDIENCE_CABINET_SUPPRIMEE",
            Origine = new OrigineV2("AUDIENCE_CABINET_SUPPRIMEE", "AUDNCS_ID_AUDNCS",
            [
                new("", "TableV3", Conversion.Constante("pcol.Audience")), new("AUDNCS_ID_AUDNC", "IdLigne"),
                new("", "Contenu", new Conversion("la ligne entiere en JSON", Audience)),
                new("AUDNCS_AUTEUR_SUPPRESSION", "SupprimeePar"), new("AUDNCS_DATE_SUPPRESSION", "SupprimeeLe"),
            ])
            {
                ColonnesEcartees = [new("AUDNCS_DATE_DIFFUSION_CENTRALISATION_AUDIENCE", EcartsDeListe.Partenaire, ColonneEcartee.Toutes)],
            },
        },
    ];
}
