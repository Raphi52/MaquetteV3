using RigV3.Contrats.EcransGeneres;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Créer une audience » (PROC_AUDIENCE, Pont/EcranAudiences.cs + EcranAudiencesBase.cs) : « Créer l'audience », la saisie
/// OPE_CREATION_AUDIENCE de RIG v2 (écriture : Serveur/Socle/EcransMain/EcritureAudiences.cs), jouée par le pont puis relue par le pont :
/// l'audience est dans les audiences à venir, avec son type, sa chambre, sa section et ses cases. Lot 9 du plan « RIG v3 complet, mesuré
/// par le banc du parcours complet » (28/11/2026).
///
/// LES JUMEAUX, joués par le même pont et vérifiés sans écriture (journal des gestes inchangé) : la même saisie SANS chambre, que le type
/// exige (R_TYPEAUDCAB_PARAMETRAGE_CHAMBRE, OPE_CREATION_AUDIENCE.cs:65-74) -> « Champ obligatoire : Chambre. » ; puis la même audience
/// une seconde fois -> le doublon de RIG v2 (OPE_CREATION_AUDIENCE.cs:127-137).
///
/// LE JEU : les colonnes que la lecture et l'écriture lisent, aux types de RIG_DEV (copie de développement, INFORMATION_SCHEMA du
/// 28/11/2026 : TYPE_AUD_CAB, CHAMBRE, SECTION, TYPE_CLASSEMENT, AUDIENCE_CABINET), ajoutées si absentes -- R_TYPEAUDCAB_AUDIENCE manquait
/// à la base du banc (500 au 28/11) ; un type d'audience « AU39 » qui exige la chambre, la chambre « K39 » qui exige la section, sa section
/// « K39.A », le type de classement « R39 ». Codes « …39 » (lot 9).
/// </summary>
public sealed class SondeAudiences : ISondeEcran
{
    private const string Type = "AU39", Chambre = "K39", Section = "K39.A", Classement = "R39";

    public string Code => "PROC_AUDIENCE";

    public string? Jeu => """
        IF OBJECT_ID('v2.TYPE_CLASSEMENT') IS NULL
            CREATE TABLE v2.TYPE_CLASSEMENT (R_TYPECLASSE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPECLASSE_LIBELLE_ECRAN varchar(35) NOT NULL);
        IF COL_LENGTH('v2.TYPE_CLASSEMENT', 'R_TYPECLASSE_UTILISABLE_SAISIE') IS NULL
            ALTER TABLE v2.TYPE_CLASSEMENT ADD R_TYPECLASSE_UTILISABLE_SAISIE bit NOT NULL CONSTRAINT DF_P9_TC_SAISIE DEFAULT (1);
        EXEC sp_executesql N'
        INSERT INTO pcol.TypeAudience (Code, Libelle, AParametrageCabinet, EstActif,
            EstAudience, AParametrageChambre) VALUES (''AU39'', ''Audience de la sonde 39'', 0, 1, 1, 1);
        INSERT INTO pcol.Chambre (Code, Libelle, EstActif, AParametrageSection)
            VALUES (''K39'', ''Chambre de la sonde 39'', 1, 1);
        INSERT INTO pcol.Section (Code, Libelle, EstActif) VALUES (''K39.A'', ''Section A de la sonde 39'', 1);
        INSERT INTO v2.TYPE_CLASSEMENT (R_TYPECLASSE_VALEUR, R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_UTILISABLE_SAISIE) VALUES (''R39'', ''Renvoi de la sonde 39'', 1);';
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var date = c.Jour.AddDays(30).ToString("yyyy-MM-dd");
        var saisie = new SaisieAudience(date, "10:30", Type, Chambre, Section, [Classement], Publique: true, NonDisponibleWeb: false);

        // Jumeau refusé : le type exige la chambre.
        var journal = await c.Journal();
        var sansChambre = await EcranAudiences.CreerAsync(c.Client, c.Greffe, saisie with { Chambre = "", Section = "" });
        if (sansChambre.Fait || sansChambre.Message != "Champ obligatoire : Chambre." || await c.Journal() != journal)
            return new(false, false, $"Créer l'audience sans la chambre que le type exige : attendu le refus « Champ obligatoire : Chambre. », rendu "
                                     + $"{(sansChambre.Fait ? "fait" : "refusé")} « {sansChambre.Message} »");

        var r = await EcranAudiences.CreerAsync(c.Client, c.Greffe, saisie);
        if (!r.Fait || r.Ids is not [var id]) return new(false, false, $"Créer l'audience : {(r.SansEcrivain ? "démonstration" : "refusé")} « {r.Message} »");

        var vue = await EcranAudiences.VueAsync(c.Client, c.Greffe);
        var lue = vue.Lignes.FirstOrDefault(l => l.Date == date && l.Heure == "10:30" && l.Type == "Audience de la sonde 39");
        var enBase = await c.Valeur($"SELECT CONCAT(Chambre, '|', Section, '|', TypesClassementAdmis) FROM pcol.Audience WHERE Id = {int.Parse(id)}");

        // Jumeau refusé : la même audience une seconde fois (le doublon de RIG v2), rien d'écrit.
        journal = await c.Journal();
        var doublon = await EcranAudiences.CreerAsync(c.Client, c.Greffe, saisie);
        if (doublon.Fait || doublon.Message != "L'audience saisie existe déjà. Merci de vérifier votre saisie." || await c.Journal() != journal)
            return new(true, false, $"Créer l'audience fait (n°{id}), mais la même audience rejouée : {(doublon.Fait ? "faite" : "refusée")} « {doublon.Message} »");

        // « Modifier » puis « Supprimer » (lot 21 du plan-9ec7f16d, 23/12/2026) sur une seconde audience, avec leurs jumeaux refusés : rien n'a changé, déjà supprimée.
        var seconde = await EcranAudiences.CreerAsync(c.Client, c.Greffe, saisie with { Heure = "15:00" });
        if (!seconde.Fait || seconde.Ids is not [var id2]) return new(true, false, $"Créer une seconde audience : « {seconde.Message} »");
        journal = await c.Journal();
        var sansChangement = await EcranAudiences.CreerAsync(c.Client, c.Greffe, saisie with { Heure = "15:00" }, TypeGeste.Modifier, [id2]);
        if (sansChangement.Fait || await c.Journal() != journal) return new(true, false, $"Modifier sans changement : attendu un refus, rendu « {sansChangement.Message} »");
        var modifiee = await EcranAudiences.CreerAsync(c.Client, c.Greffe, saisie with { Heure = "16:15", Publique = false }, TypeGeste.Modifier, [id2]);
        var apres = await c.Valeur($"SELECT CONCAT(Heure, '|', CAST(EstPublique AS int)) FROM pcol.Audience WHERE Id = {int.Parse(id2)}");
        if (!modifiee.Fait || apres != "16:15|0") return new(true, false, $"Modifier l'audience : « {modifiee.Message} », base « {apres} »");
        var supprimee = await EcranAudiences.CreerAsync(c.Client, c.Greffe, saisie, TypeGeste.Supprimer, [id2]);
        var reste = await c.Valeur($"SELECT CONCAT((SELECT COUNT(*) FROM pcol.Audience WHERE Id = {int.Parse(id2)}), '|', (SELECT COUNT(*) FROM soc.LigneSupprimee WHERE TableV3 = N'pcol.Audience'))");
        var encore = await EcranAudiences.CreerAsync(c.Client, c.Greffe, saisie, TypeGeste.Supprimer, [id2]);
        if (!supprimee.Fait || !reste.StartsWith("0|", StringComparison.Ordinal) || reste == "0|0" || encore.Fait)
            return new(true, false, $"Supprimer l'audience : « {supprimee.Message} », reste {reste} ; rejoué : « {encore.Message} »");

        return vue.Mode == "serveur" && lue is { Chambre: "Chambre de la sonde 39", Section: "Section A de la sonde 39", Publique: true, Web: true, NbAffaires: 0 }
               && enBase == $"{Chambre}|{Section}|{Classement}"
            ? new(true, true, $"Créer l'audience fait (« {r.Message} »), relue par le pont : {lue.Date} {lue.Heure}, {lue.Type}, {lue.Chambre}, " +
                              $"{lue.Section} ; jumeaux refusés sans écriture (chambre exigée, doublon) ; une seconde modifiée puis supprimée")
            : new(true, false, $"Créer l'audience rendu fait (n°{id}), mais relue : {vue.Mode}, "
                               + (lue is null ? "absente des audiences à venir" : $"« {lue.Chambre} / {lue.Section} / web {lue.Web} »") + $", base « {enBase} »");
    }
}
