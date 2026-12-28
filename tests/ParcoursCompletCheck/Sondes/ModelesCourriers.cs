using RigV3.Contrats.Socle;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Modèles de courriers » (PROC_MODELES_COURRIERS, Pont/EcranModelesCourriers.cs), écran NEUF de la V3 (conv-3050, conv-3072) : un courrier se crée et se
/// modifie dans l'application, sans Word. Le détail (copies, passages communs, remplissage, retrait) est prouvé par tests/ModelesCourriersCheck ; ici, le
/// parcours par le pont : créer une page à l'en-tête du greffe, y écrire un texte, puis la relire à sa version 2, dans la liste et ouverte.
/// Jumeau refusé joué d'abord : un courrier sans nom, rien n'est créé.
/// </summary>
public sealed class SondeModelesCourriers : ISondeEcran
{
    private const string Libelle = "Courrier de la sonde du parcours", Texte = "La sonde du parcours est passée par là.";

    public string Code => EcranModelesCourriers.Code;

    /// <summary>La fonction MAQUETTE, qui autorise à modifier un modèle, donnée aux rôles du banc.</summary>
    public string? Jeu => """
        INSERT INTO soc.Fonction (Code, Libelle, TypeV2)
        SELECT 'MAQUETTE', 'Modification des maquettes', 'DLL' WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'MAQUETTE');
        INSERT INTO soc.RoleFonction (Role, Fonction) SELECT r.Nom, 'MAQUETTE' FROM soc.Role AS r
        WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Nom AND x.Fonction = 'MAQUETTE');
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var avant = await c.Valeur("SELECT COUNT(*) FROM edi.ModeleCourrier");
        var refus = await EcranModelesCourriers.CreerAsync(c.Client, c.Greffe, new SaisieCourrierNeuf(" ", RoutesCourriers.EntiteDossierRcs, null, true));
        if (refus.Ok || await c.Valeur("SELECT COUNT(*) FROM edi.ModeleCourrier") != avant) return new(false, false, $"un courrier sans nom n'est pas refusé : « {refus.Message} »");

        var cree = await EcranModelesCourriers.CreerAsync(c.Client, c.Greffe, new SaisieCourrierNeuf(Libelle, RoutesCourriers.EntiteDossierRcs, null, true));
        if (!cree.Ok || cree.Code is not { } code) return new(false, false, $"Créer un courrier : « {cree.Message} »");
        var ouvert = await EcranModelesCourriers.ModeleAsync(c.Client, c.Greffe, code, null);
        if (ouvert.Modele is not { Version: 1, PeutModifier: true } m || !m.Corps.Contains("Votre texte", StringComparison.Ordinal))
            return new(true, false, $"courrier {code} créé, mais il ne s'ouvre pas à sa version 1, modifiable (« {ouvert.Message} »)");
        var version = await EcranModelesCourriers.EnregistrerAsync(c.Client, c.Greffe,
            new SaisieVersionModele(code, 1, m.Corps.Replace("Votre texte", Texte, StringComparison.Ordinal), "1 paragraphe modifié", []));
        if (!version.Ok) return new(true, false, $"courrier {code} créé, mais son texte ne s'enregistre pas : « {version.Message} »");

        var relu = (await EcranModelesCourriers.ModeleAsync(c.Client, c.Greffe, code, null)).Modele;
        var liste = await EcranModelesCourriers.OuvrirAsync(c.Client, c.Greffe);
        var ligne = liste.Modeles.FirstOrDefault(x => x.Code == code);
        return relu is { Version: 2 } && relu.Corps.Contains(Texte, StringComparison.Ordinal) && ligne is { Version: 2, Libelle: Libelle, Retire: false }
            ? new(true, true, $"courrier {code} créé puis modifié (« {version.Message} »), relu par le pont : version 2, son texte, dans la liste ; sans nom, refusé « {refus.Message} »")
            : new(true, false, $"courrier {code} enregistré, mais relu version {relu?.Version}, liste {(ligne is null ? "absent" : $"version {ligne.Version}")}");
    }
}
