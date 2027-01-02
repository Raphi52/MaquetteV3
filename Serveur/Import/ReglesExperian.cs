namespace RigV3.Serveur.Import;

/// <summary>
/// LES NANTISSEMENTS TRANSMIS CHAQUE SOIR A EXPERIAN (EDI-228, lot 28 du plan-30d57fd7) : ou en est chaque inscription, sous quel numero Experian connait son debiteur, et ce qu'il en a refuse.
/// REJET_SERPENT est entree dans RIG v2 avec la version 2026.6.6 : une base plus ancienne ne l'a pas.
/// </summary>
public static class Experian
{
    private static (string, string)[] Sous(string prefixe, params (string V2, string V3)[] colonnes) => [.. colonnes.Select(c => (prefixe + c.V2, c.V3))];

    public static readonly Recommandes.Table Rejet = new("REJET_SERPENT", "RejetExperian", "RJSRP_ID_RJSRP", Sous("RJSRP_",
        [
            ("ID_RJSRP", "Id"), ("ETAT_TRAITEMENT", "EstTraite"), ("DATE_CREATION", "CreeLe"), ("DATE_TRAITEMENT", "TraiteLe"), ("ID_UTLST", "IdCompte"), ("ID_TRSCOD", "IdSocieteSurveillee"), ("ID_INSCR", "IdSurete"),
            ("NUMERO_ENVOI", "NumeroEnvoi"), ("DATE_ENVOI", "EnvoyeLe"), ("DATE_COMPTE_RENDU", "CompteRenduLe"), ("TYPE_SEGMENT", "TypeSegment"), ("CODE_RUBRIQUE", "CodeRubrique"), ("CODE_ERREUR", "CodeErreur"),
            ("LIBELLE_ERREUR", "LibelleErreur"), ("LIGNE_REJETEE", "LigneRejetee"), ("ID_FLUENT", "IdFlux"),
        ]))
        {
            Liens = ["IdCompte", "IdSocieteSurveillee", "IdSurete"], EstRecente = true, Jointure = Clients.AgentConnu("RJSRP_ID_UTLST"),
            Conversions = new()
            {
                ["RJSRP_ETAT_TRAITEMENT"] = new("« T » : traite ; « A » : a traiter", "CAST(CASE WHEN {0} = 'T' THEN 1 ELSE 0 END AS bit)"),
                ["RJSRP_ID_UTLST"] = Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore"),
            },
            Rendues = new() { ["RJSRP_ETAT_TRAITEMENT"] = "CASE WHEN f.EstTraite = 1 THEN 'T' ELSE 'A' END" },
        };

    /// <summary>Ce que <see cref="ModeleNeuf"/> en garde.</summary>
    public static readonly Recommandes.Table[] Tables = [Rejet];

    /// <summary>L'etat d'envoi de l'inscription ; sans etat (jamais suivie), pas de ligne.</summary>
    internal static TableImport Envois => ReglesPersonnes.Regle("rcs.EnvoiExperian", "INSCRIPTION (Experian)", new OrigineV2("INSCRIPTION", "INEDT_ID_INSCR",
        [new("INEDT_ID_INSCR", "IdSurete"), new("INEDT_ETAT_TRANSMISSION", "Etat"), new("INEDT_DATE_MODIF_FLAG_TRANS", "ChangeLe")])
        { EstComplement = true, Filtre = "INEDT_ETAT_TRANSMISSION <> ''" }, ("IdSurete", null));

    /// <summary>Le numero du debiteur : RIG v2 le retrouve par l'entreprise et l'adresse.</summary>
    internal static TableImport Numeros => ReglesPersonnes.Regle("edi.DebiteurExperian", null, new OrigineV2("DEBITEUR_END", "DBEND_ID_DBEND",
        [new("DBEND_ID_DBEND", "IdPartieSurete"), new("", "IdSocieteSurveillee", new Conversion("le numero de son entreprise a son adresse", "trs.Numero"))])
        {
            EstComplement = true, Ecartees = [new("trs.Numero IS NULL", "debiteur sans numero : RIG v2 ne l'a jamais transmis")],
            Jointure = "LEFT JOIN (SELECT MIN(t.DEB_TRSCOD_ID_TRSCOD) AS Numero, t.DEB_TRSCOD_ID_ENTRP AS Ent, t.DEB_TRSCOD_ID_ADRBS AS Adr FROM dbo.DEBITEUR_TRANSCOD_NUMDEB AS t " +
                       "GROUP BY t.DEB_TRSCOD_ID_ENTRP, t.DEB_TRSCOD_ID_ADRBS) AS trs ON trs.Ent = DBEND_ID_RPRTR AND trs.Adr = DBEND_ID_ADRBS",
        }, ("IdPartieSurete", "DEBITEUR_END"), ("IdSocieteSurveillee", null));
}

public sealed class ReglesExperian : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => [Experian.Numeros, .. Experian.Tables.Select(t => t.Regle())];
}

public sealed class ReglesEnvoisExperian : IReglesImport
{
    public string Domaine => "rcs";

    public IEnumerable<TableImport> Tables => [Experian.Envois];
}
