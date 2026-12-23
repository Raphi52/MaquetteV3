using RigV3.Outils.Copie;

namespace RigV3.Repetition;

/// <summary>
/// LES RADIATIONS ET MENTIONS D'OFFICE DE REFERENCE (lot 9 du plan-9ec7f16d, 23/12/2026) : les dernieres formalites validees de RIG_DEV de chaque code
/// (EDI_MOF, EDI_ROF, ROF, MOF, RA1, RB1, RB2, RD1, RY, RADAC), quelques-unes par evenement, et leur dossier en entier. L'outil « rejouer-formalite »
/// (RejouerRadiation.cs) remet le dossier dans son etat d'avant, rejoue la formalite par l'ecran V3 et compare les lignes ecrites a celles de RIG v2.
/// Pour celles des echanges : la mention en attente (EDI_MOF), son evenement de procedure et sa procedure collective.
/// </summary>
public static partial class PreparationDonneesDev
{
    private const string RadiationsTemoins = """
        7030047, 7030046, 7030045, 7030044, 7030038, 7023857, 7023855, 7023852, 7020794, 7020791, 7020788, 7005616, 7005602, 7030078, 7030077, 7030076,
        7029753, 7024692, 7017157, 7016122, 7016296, 7016295, 7016293, 7016229, 7016228, 7016222, 7016220, 7016128, 7016127, 6945627, 6945580, 6904375, 6804742,
        7028237, 7027614, 7005312, 7027542, 7004940, 7024015, 6904369, 6904367, 6722187,
        7027144, 7026363, 7024623, 7024588, 7007041, 7006988, 7006299, 7011355, 7008678, 7003832, 6996339,
        7017101, 7011259, 7010346, 6987239, 7012675, 7011851, 7010339, 7023930, 7022384, 7027133, 7024886, 6976821, 6968721,
        7021099, 7019543, 7014808, 7014589, 7010665, 6981535
        """;

    private static CasCopie[] RadiationsDeReference()
    {
        const string dossiers = $"SELECT DMND_ID_DSRCS FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({RadiationsTemoins})";
        const string mentions = $"""
            SELECT m.EDIMOF_ID_EDIMOF FROM dbo.EDI_MOF AS m JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_NUM_GESTION = m.EDIMOF_NUM_GESTION
            JOIN dbo.DEMANDE AS d ON d.DMND_ID_DSRCS = s.DSSRC_ID_DSRCS AND CONVERT(date, d.DMND_DATE_VALIDATION) = CONVERT(date, m.EDIMOF_DATE_EXTRACTION)
            WHERE d.DMND_CODE_PROSS IN ('EDI_MOF', 'EDI_ROF') AND d.DMND_ID_DMND IN ({RadiationsTemoins})
            """;
        const string evenements = $"SELECT EDIMOF_ID_EVEPRO FROM dbo.EDI_MOF WHERE EDIMOF_ID_EDIMOF IN ({mentions})";
        return
        [
            new("radiations de reference : DOSSIER_RCS", "DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})", 100),
            .. DossierEntier().Select(c => c with
            {
                Nom = c.Nom.Replace("dossier des taches", "radiations de reference", StringComparison.Ordinal),
                Filtre = c.Filtre.Replace(GrappeCopie.Marque, dossiers, StringComparison.Ordinal),
            }),
            new("radiations de reference : DEMANDE", "DEMANDE", $"DMND_ID_DMND IN ({RadiationsTemoins})", 100),
            new("radiations de reference : LIGNE_EDITION", "LIGNE_EDITION", $"LGEDT_ID_DMND IN ({RadiationsTemoins})", 600),
            new("radiations de reference : EVENEMENT_PROCEDURE", "EVENEMENT_PROCEDURE", $"EVNPR_ID_EVNPR IN ({evenements})", 60),
            new("radiations de reference : EDI_MOF", "EDI_MOF", $"EDIMOF_ID_EDIMOF IN ({mentions})", 60),
        ];
    }
}
