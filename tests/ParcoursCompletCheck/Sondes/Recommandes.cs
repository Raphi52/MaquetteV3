using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Lettres recommandées » (PROC_RECOMMANDES, Pont/EcranRecommandes.cs), écran NEUF de la V3 (lot 8 du plan-78e3a1ea, 20/12/2026) : la saisie
/// d'une lettre et son imprimé, le bordereau, le retour, les courriers revenus NPAI. Le détail (contrôles de RIG v2, numéros NUM-017, imprimés
/// des vraies maquettes La Poste, bordereau, NPAI) est prouvé par tests/TransverseRecommandesCheck ; ici, le parcours par le pont.
///
/// LE JEU : un pli recommandé avec AR parti AUJOURD'HUI (jeu.DemandeEditionV2 800001, LRAR_INFOS 2C08000000016, sans retour), les modalités de
/// retour de RIG_DEV (PARAM_LRAR_INFOS), les tables et colonnes créées si absentes ; la fonction RETOURLRAR donnée au rôle du banc.
/// LE GESTE : « Enregistrer le retour » du pli, réception datée d'aujourd'hui, PAR LE PONT ; jumeau refusé joué d'abord : le même pli sans
/// date ni case « Date non renseignée » -- le message de RIG v2, rien d'écrit (journal inchangé). Relu : la liste du jour, par le pont,
/// montre le pli « Reçu le » à la date saisie.
/// </summary>
// fix-ok: causes mesurees (tests.ps1 ParcoursComplet, 20/12/2026) -- la base des jeux exige DMNED_LIBELLE_DOCUMENT et des cases sans defaut (plantage
// « Cannot insert the value NULL ») ; les droits se jugent dans la base du greffe et RETOURLRAR n'est pas au catalogue des migrations (refus 'RETOURLRAR').
public sealed class SondeRecommandes : ISondeEcran
{
    private const string Numero = "2C08000000016";

    public string Code => EcranRecommandes.Code;

    public string? Jeu => $"""
        EXEC sp_executesql N'
        IF NOT EXISTS (SELECT 1 FROM edi.TypeRetourRecommande WHERE Code = ''RECEPTION'')
            INSERT INTO edi.TypeRetourRecommande (Code, Libelle, EstAGerer) VALUES (''RECEPTION'', N''Reçu le'', 1), (''NPAI'', N''NPAI reçu le'', 1),
                (''PAS_ENVOYE'', N''Non envoyé le'', 0);
        IF NOT EXISTS (SELECT 1 FROM jeu.LettreSuivieV2 WHERE LRARI_NUM_LRAR = ''{Numero}'')
            INSERT INTO jeu.LettreSuivieV2 (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_SLN_CITATION) VALUES (''{Numero}'', ''LRAR'', 0);
        IF NOT EXISTS (SELECT 1 FROM jeu.DemandeEditionV2 WHERE DMNED_NUM_LRAR = ''{Numero}'')
        BEGIN
            DECLARE @id int = 800001;
            WHILE EXISTS (SELECT 1 FROM jeu.DemandeEditionV2 WHERE DMNED_ID_DMNED = @id) SET @id += 1;
            INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMNED, DMNED_DATE_CREATION, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
                DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_NUM_LRAR)
            VALUES (@id, @jour, ''E'', N''Imprimé LRAR La Poste'', N''Maître SONDE RECOMMANDE'', ''8 rue de la Sonde|38000 GRENOBLE'', ''{Numero}'');
        END', N'@jour datetime', @jour = @aujourdhui;
        """;

    /// <summary>La fonction RETOURLRAR (« Retour LRAR » de RIG v2, absente du catalogue des migrations) donnee a TOUS les roles de la base jetable
    /// du banc -- l'agent de la sonde a les siens, et ServiceDroits juge dans la base du greffe de l'adresse. Rend les roles qui ne l'ont pas (0).</summary>
    private const string Droit = """
        IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'RETOURLRAR') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('RETOURLRAR', 'Retour LRAR', 'DLL');
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, 'RETOURLRAR' FROM soc.Role AS r
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'RETOURLRAR');
        SELECT COUNT(*) FROM soc.Role AS r WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'RETOURLRAR');
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        await c.Sql(Droit);
        if (await c.Valeur("SELECT COUNT(*) FROM soc.Role AS r WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS f WHERE f.Role = r.Nom AND f.Fonction = 'RETOURLRAR')") != "0"
            || await c.Commune(Droit) != "0")
            return new(false, false, "la fonction RETOURLRAR ne se donne pas aux rôles du banc (base du greffe, base commune)");
        var jour = c.Jour.ToString("yyyy-MM-dd");
        var lue = await EcranRecommandes.LireAsync(c.Client, c.Greffe, jour);
        if (lue is not { Mode: EcranRecommandes.Serveur } || lue.Lettres.FirstOrDefault(l => l.Numero == Numero) is not { Retour: null })
            return new(false, false, $"la liste du jour ne montre pas le pli {Numero} sans retour : {lue.Mode} « {lue.Message} », {lue.Lettres.Length} lettre(s)");

        // Jumeau refusé : ni date ni case « Date non renseignée » (OPE_RETOURLRAR_RECEPTION.cs:107-110), rien d'écrit.
        var journalAvant = await c.Journal();
        var refuse = await EcranRecommandes.RetourAsync(c.Client, c.Greffe, new RetourVue([Numero], "Réception", null, false));
        if (refuse.Fait || refuse.Erreurs.All(e => !e.Message.Contains("Date non renseignée", StringComparison.Ordinal)) || await c.Journal() != journalAvant)
            return new(false, false, $"jumeau : retour sans date ni case : « {refuse.Message} », journal {journalAvant} -> {await c.Journal()}");

        var fait = await EcranRecommandes.RetourAsync(c.Client, c.Greffe, new RetourVue([Numero], "Réception", jour, false));
        if (!fait.Fait) return new(false, false, $"Enregistrer le retour du pli {Numero} : refusé « {fait.Message} »");
        var relue = await EcranRecommandes.LireAsync(c.Client, c.Greffe, jour);
        return relue.Lettres.FirstOrDefault(l => l.Numero == Numero) is { Retour: "Reçu le" } l && l.DateRetour?.Date == c.Jour.Date
            ? new(true, true, $"Retour du pli {Numero} enregistré par le pont (« {fait.Message} »), relu dans la liste du jour : {l.Retour} {l.DateRetour:dd/MM/yyyy}. " +
                              $"Refusé d'abord sans date : « {refuse.Message} », rien d'écrit")
            : new(true, false, $"retour rendu fait (« {fait.Message} »), mais relu : {relue.Mode}, retour « {relue.Lettres.FirstOrDefault(x => x.Numero == Numero)?.Retour} »");
    }
}
