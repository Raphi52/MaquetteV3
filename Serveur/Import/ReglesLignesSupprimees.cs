namespace RigV3.Serveur.Import;

/// <summary>
/// LES LIGNES SUPPRIMEES (soc.LigneSupprimee, SOC-029 ; modele-cible.md § 2.4) : les tables _SUPPRIMEE et _HISTO de RIG v2 dans une seule, la ligne entiere en
/// JSON aux noms de colonnes de la table neuve ou elle vivait. Une source par table V2 (TableV2). Au lot 16 (22/12/2026) : les audiences. Au lot 28 (25/12/2026) : les
/// depots, leurs actes et les suretes, dont RIG v2 ne dit pas qui les a retires (SOC-031). Au lot 20 (29/12/2026) : les procedures collectives. Les
/// lots 8, 21 et 22 ajoutent la leur ici.
/// </summary>
public sealed class ReglesLignesSupprimees : IReglesImport
{
    public string Domaine => "soc";

    /// <summary>L'audience supprimee, aux colonnes de pcol.Audience. DiffuseeLe est la date d'envoi a l'interconnexion (EDI-218) : l'ecran des audiences
    /// supprimees la montre, elle reste donc dans la ligne gardee.</summary>
    private const string Audience = """
        (SELECT AUDNCS_AUDIENCE AS EstAudience, AUDNCS_TYPE_AUD_CAB AS TypeAudience, AUDNCS_TYPE_CLASSEMENT_ADMIS AS TypesClassementAdmis, AUDNCS_DATE AS DateAudience,
                AUDNCS_HEURE AS Heure, AUDNCS_NOMBRE_APPELS AS NombreAppels, AUDNCS_NUM_APPEL_ATTRIB AS ANumerosAppelAttribues, AUDNCS_PUBLIQUE AS EstPublique,
                AUDNCS_CHAMBRE AS Chambre, AUDNCS_SECTION AS Section, AUDNCS_ETAT_AUDIENCE AS EtatAudience, AUDNCS_DEBUT_REEL AS DebutReel, AUDNCS_ID_JUG AS IdJuge,
                AUDNCS_ID_GRASS AS IdGreffierAssermente, AUDNCS_CODE_CABINET AS Cabinet, AUDNCS_ETAT_CABINET AS EtatCabinet, AUDNCS_TOP_DIFFUSION AS EstDiffusee,
                AUDNCS_NON_DISPONIBLE_WEB AS EstNonDisponibleWeb, AUDNCS_DATE_DIFFUSION AS DiffuseeLe FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
        """;

    /// <summary>Une table _HISTO : les colonnes de la table qu'elle double, a un autre prefixe. La carte de celle-ci (<paramref name="carte"/>) dit les noms neufs et ce qui n'est pas repris.</summary>
    /// <param name="retireeLe">La colonne qui dit quand ; null : RIG v2 ne le dit pas.</param>
    /// <param name="absentes">Les colonnes de la table d'origine que son historique n'a pas.</param>
    /// <param name="retireePar">La colonne qui dit qui ; null : RIG v2 ne le dit pas.</param>
    /// <param name="enPlus">Les colonnes du geste de suppression, gardees dans la ligne sous ces noms.</param>
    /// <param name="autres">Celles que la table d'origine n'a pas, ou que sa carte range ailleurs, chacune avec sa raison.</param>
    private static TableImport Histo(string tableV2, string cle, CarteTable carte, string prefixe, string prefixeHisto, string? retireeLe, string[] absentes, ColonneEcartee[] autres,
        string? retireePar = null, (string V2, string V3)[]? enPlus = null)
    {
        string Nom(string colonne) => prefixeHisto + colonne[prefixe.Length..];
        var contenu = $"(SELECT {string.Join(", ", carte.Colonnes.Where(c => !absentes.Contains(c.V2)).Select(c => $"{Nom(c.V2)} AS {c.V3}").Concat((enPlus ?? []).Select(c => $"{c.V2} AS {c.V3}")))} FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)";
        ColonneReprise[] colonnes =
        [
            new("", "TableV3", Conversion.Constante(carte.Cible)), new(Nom(carte.CleV2), "IdLigne"), new("", "Contenu", new Conversion("la ligne entiere en JSON", contenu)),
            .. retireeLe is null ? Array.Empty<ColonneReprise>() : [new(retireeLe, "SupprimeeLe")],
            .. retireePar is null ? Array.Empty<ColonneReprise>() : [new(retireePar, "SupprimeePar")],
        ];
        return ReglesPersonnes.Regle("soc.LigneSupprimee", tableV2, new OrigineV2(tableV2, cle, colonnes)
            { ColonnesEcartees = [.. carte.Ecartees.Where(e => !absentes.Contains(e.V2)).Select(e => e with { V2 = Nom(e.V2) }).Where(e => enPlus is null || !enPlus.Any(c => c.V2 == e.V2)), .. autres] });
    }

    private static ColonneEcartee Autre(string colonne, string raison) => new(colonne, raison, ColonneEcartee.Toutes);

    public IEnumerable<TableImport> Tables =>
    [
        Histo("DEPOT_RCS_HISTO", "DPTRCH_ID_DPTRCH", ModeleNeuf.DeV2("DEPOT_RCS")!, "DPTRC_", "DPTRCH_", null, ["DPTRC_HISTO_PRESENTATION_SIMPLIFIEE"],
            [Autre("DPTRCH_NUM_ARRIVEE", "le numero d'arrivee est sur le passage au registre (rcs.Action)")]),
        Histo("ACTE_DEPOSE_HISTO", "ACTDPH_ID_ACTDPH", ModeleNeuf.DeV2("ACTE_DEPOSE")!, "ACTDP_", "ACTDPH_", null, ["ACTDP_SANS_DOCUMENT", "ACTDP_CMDWEB_FLUX_ID", "ACTDP_CMDWEB_DATE", "ACTDP_CMDWEB_DATE_ALERTE"],
            [Autre("ACTDPH_CODE_TARIF", "code d'un ancien tarif, qu'aucun ecran de la V3 ne lit"), Autre("ACTDPH_INFO_NUMERISATION", "suivi de la numerisation, qu'aucun ecran de la V3 ne lit")]),
        Histo("INSCRIPTION_HISTO", "INEDTH_ID_INEDTH", Suretes.Inscription, "INEDT_", "INEDTH_", "INEDTH_DATE_HISTO", [],
            [Autre("INEDTH_ID_CNEND", "sa creance a ete effacee avec elle"), Autre("INEDTH_ETAT_INFO", "etat de la saisie dans RIG v2, qu'aucun ecran de la V3 ne lit"),
            Autre("INEDTH_ETAT_VAX", EcartsDeListe.Partenaire), Autre("INEDTH_DATE_MAJ_INFOG", EcartsDeListe.Partenaire), Autre("INEDTH_DATE_MAJ_INTERG", EcartsDeListe.Partenaire),
            Autre("INEDTH_ETAT_TRANSMISSION", EcartsDeListe.Partenaire), Autre("INEDTH_DATE_MODIF_FLAG_TRANS", EcartsDeListe.Partenaire)]),
        // Le numero du non-inscrit retrouve son dossier (rcs.Dossier.NumeroNonInscrit) : IdDossier, brut dans la ligne gardee, ne dit que l'inscrit.
        Histo("PROCEDURE_COLLECTIVE_SUPPRIMEE", "PRCLLS_ID_PRCLLS", Procedures.Procedure, "PRCLL_", "PRCLLS_", "PRCLLS_DATE_SUPPRESSION",
            ["PRCLL_SUITE_ADRESSE_X", "PRCLL_TYPE_LIEU_X", "PRCLL_LIEU_RATTACHE_1_X", "PRCLL_LIEU_RATTACHE_2_X", "PRCLL_BOITE_POSTALE_X", "PRCLL_CEDEX_X", "PRCLL_DIVISION_TERRIT_X", "PRCLL_ID_ADRESSE_BASE_X",
                "PRCLL_TYPE_LIAISON_2EMEADR_X", "PRCLL_DEUXIEME_ADRESSE_X"],
            [], "PRCLLS_AUTEUR_SUPPRESSION",
            [
                ("PRCLLS_ID_NINSC", "NumeroNonInscrit"), ("PRCLLS_NUMERO_LIBERE", "EstNumeroLibere"), ("PRCLLS_TYPE_NUM_PC_A_LIBERER", "TypeNumeroALiberer"), ("PRCLLS_ANNEE_DE_LIBERATION", "AnneeLiberation"),
                ("PRCLLS_INFO_SUPPRESSION", "InformationSuppression"), ("PRCLLS_TOP_EXPERIAN_SUPPRESSION", "ASupprimerExperian"), ("PRCLLS_DATE_EXPERIAN_SUPPRESSION", "SupprimeeExperianLe"),
            ]),
        // Lot 22 (31/12/2026) : une prevention supprimee reste confidentielle, aucun ecran ne la montre.
        Histo("PREVENTION_SUPPRIMEE", "PREVES_ID_PREVES", Preventions.Prevention, "PREVE_", "PREVES_", "PREVES_DATE_SUPPRESSION",
            ["PREVE_SUITE_ADRESSE_X", "PREVE_BOITE_POSTALE_X", "PREVE_CEDEX_X", "PREVE_DIVISION_TERRIT_X"], [], "PREVES_AUTEUR_SUPPRESSION",
            [
                ("PREVES_NUMERO_LIBERE", "EstNumeroLibere"), ("PREVES_TYPE_NUM_PRV_A_LIBERER", "TypeNumeroALiberer"), ("PREVES_ANNEE_DE_LIBERATION", "AnneeLiberation"),
                ("PREVES_INFO_SUPPRESSION", "InformationSuppression"), ("PREVES_TOP_EXPERIAN_SUPPRESSION", "ASupprimerExperian"), ("PREVES_DATE_EXPERIAN_SUPPRESSION", "SupprimeeExperianLe"),
            ]),
        Histo("MESURE_SUPPRIMEE", "MSINSS_ID_MSINSS", Preventions.Mesure, "MSINS_", "MSINSS_", "MSINSS_DATE_SUPPRESSION", [], [], "MSINSS_AUTEUR_SUPPRESSION",
            [
                ("MSINSS_NUMERO_LIBERE", "EstNumeroLibere"), ("MSINSS_TYPE_NUM_MESURE_A_LIBERER", "TypeNumeroALiberer"), ("MSINSS_ANNEE_DE_LIBERATION", "AnneeLiberation"),
                ("MSINSS_INFO_SUPPRESSION", "InformationSuppression"),
            ]),
        // Lot 34 (01/01/2027) : une edition supprimee se restaure depuis l'ecran des documents produits.
        Histo("DEMANDE_EDITION_SUPPRIMEE", "DMNES_ID_DMNES", Editions.Edition, "DMNED_", "DMNES_", "DMNES_DATE_SUPPRESSION", ["DMNED_ID_DMNED_REEDITEE"], [], "DMNES_AUTEUR_SUPPRESSION"),
        new("soc.LigneSupprimee", $"""
            SELECT AUDNCS_ID_AUDNCS AS IdV2, N'pcol.Audience' AS TableV3, AUDNCS_ID_AUDNC AS IdLigne, {Audience} AS Contenu,
                   AUDNCS_AUTEUR_SUPPRESSION AS SupprimeePar, AUDNCS_DATE_SUPPRESSION AS SupprimeeLe
            FROM dbo.AUDIENCE_CABINET_SUPPRIMEE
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
