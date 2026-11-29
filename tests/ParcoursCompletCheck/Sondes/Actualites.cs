using System.Globalization;
using System.Text.Json;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Actualités » (PROC_ACTUALITES, Pont/EcranActualites.cs) branché sur le greffe : les actualités de RIG v2 (commun.NEWS_RIG /
/// NEWS_RIG_GREFFE, jeu tests/EcransGeneresBaseCheck/Jeux/Communs/PROC_ACTUALITES.sql, greffe 9201).
///
/// LES DONNÉES : celles que l'accueil du greffe montre ce jour (NewsRig.GetListeNewsNonObsoleteGreffe(code, date), lues par le pont) --
/// les cinq du jeu, dans l'ordre de RIG v2 : 300006, 300008, 300012, 300001, 300010.
/// LE GESTE, joué par le pont (la session de l'écran, comme la fenêtre) puis relu par le pont : « Publier » = « Ajouter une actualité »
/// de RIG v2 (ETP_SAISIE_NEWS.cs, NewsRig.Sauve : origine = son identifiant, liée au greffe de l'agent, signée de son compte Windows),
/// puis « Retirer » = « Modifier une actualité » avec « Actualité activée » décochée (l'ancienne version devient obsolète, une nouvelle
/// version inactive la remplace : elle quitte l'accueil). Jumeaux refusés : une actualité sans description (champ obligatoire de la
/// saisie), et le retrait d'une actualité liée à un autre greffe aussi (300012 : 9201 et 7501, « appartient à un autre greffe »).
/// Écriture : Serveur/Socle/EcransMain/EcritureActualites.cs. Lot 5 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026).
///
/// LE JEU : l'agent de la sonde, agent de greffe (ni Amitel ni administrateur : la règle de RIG v2 pour un greffe).
/// </summary>
public sealed class SondeActualites : ISondeEcran
{
    private const string Agent = "sonde.actualites5";
    private const string Libelle = "Portail INPI indisponible (sonde lot 5)";

    public string Code => "PROC_ACTUALITES";

    public string? Jeu => $"""
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
        SELECT TOP 1 '{Agent}', 'ACTUALITES', 'Sonde', 'SACTU5', 'M.', CodeGreffe, Id, 0 FROM soc.Service ORDER BY Id;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte WHERE CompteWindows = '{Agent}';
        """;

    public Task<PreuveSonde>? DonneesAsync(ContexteSonde c) => DonneesBaseAsync(c);

    private static async Task<PreuveSonde> DonneesBaseAsync(ContexteSonde c)
    {
        var lu = await EcranActualites.ActualitesAsync(c.ClientDe(Agent), c.Greffe);
        var ids = lu.Valeur?.Lignes.Select(l => l.Id).ToArray() ?? [];
        int[] attendus = [300006, 300008, 300012, 300001, 300010];
        return lu is { Mode: "serveur", Valeur.GreffeV2: "9201" } && ids.SequenceEqual(attendus)
            ? new(true, true, $"base (pont EcranActualites.ActualitesAsync : les {ids.Length} actualités du greffe 9201 à ce jour, ordre de RIG v2)")
            : new(false, false, $"actualités lues par le pont : {lu.Mode} « {lu.Message} », greffe {lu.Valeur?.GreffeV2}, ids {string.Join(", ", ids)}");
    }

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(Agent);
        static JsonElement V(object? v) => JsonSerializer.SerializeToElement(v);
        var journalAvant = int.Parse(await c.Journal(), CultureInfo.InvariantCulture);

        var vue = await EcranActualites.OuvrirAsync(client, c.Greffe);
        if (vue.Mode != "serveur") return new(false, false, $"Actualités ouvertes par le pont : {vue.Mode} « {vue.MotifLecture} »");
        var s = vue.Session;
        try
        {
            // Le menu de RIG v2 a aussi « Dupliquer... », « Supprimer... » et les versions (OPE_RESULTAT.Designer.cs:94-148), non repris :
            // l'écran les nomme, comme « Poursuivre » au Contrôle des scans.
            string[] nonRepris = ["Dupliquer", "Supprimer", "Versions suivantes", "Versions précédentes"];
            if (nonRepris.Where(g => !vue.SourceV2.Contains(g, StringComparison.Ordinal)).ToArray() is { Length: > 0 } tus)
                return new(false, false, $"la note de l'écran tait des gestes de RIG v2 non repris ({string.Join(", ", tus)}) : « {vue.SourceV2} »");

            // Jumeau refusé : sans description, RIG v2 n'enregistre pas (champ obligatoire de OPE_SAISIE).
            await EcranActualites.AgirAsync(s, "Titre", V(Libelle));
            var sansDescription = await EcranActualites.AgirAsync(s, "Publier", V(null));
            if (sansDescription.StatutRendu != "alerte" || sansDescription.Liste.Any(l => l.Titre == Libelle))
                return new(false, false, $"Publier sans description : ACCEPTÉ « {sansDescription.CompteRendu} »");

            await EcranActualites.AgirAsync(s, "Message", V("Le portail de l'INPI ne répond plus depuis 9 h."));
            await EcranActualites.AgirAsync(s, "ChoisirType", V("ALERTE"));
            await EcranActualites.AgirAsync(s, "Jours", V("3"));
            var publiee = await EcranActualites.AgirAsync(s, "Publier", V(null));
            if (publiee.StatutRendu != "ok") return new(false, false, $"Publier : refusé « {publiee.CompteRendu} »");

            var fin = c.Jour.AddDays(3);
            var relue = (await EcranActualites.ActualitesAsync(client, c.Greffe)).Valeur?.Lignes.SingleOrDefault(l => l.Libelle == Libelle);
            if (relue is not { Type: "ALERTE", Activee: true, Origine: "GREFFE", Auteur: Agent, Greffes: ["9201"] } || relue.DateFin != fin
                || relue.DateDebut != c.Jour || relue.IdOrigine != relue.Id)
                return new(true, false, $"Publier fait (« {publiee.CompteRendu} »), mais relu : {(relue is null ? "absente de la liste" : Decrire(relue))}");

            // Jumeau refusé : 300012 est liée à 9201 ET 7501 (OPE_RESULTAT.cs:299-304).
            var partagee = publiee.Liste.Select((l, i) => (l, i)).Single(x => x.l.Id == 300012).i;
            var refus = await EcranActualites.AgirAsync(s, "Retirer", V(partagee));
            if (refus.StatutRendu != "alerte" || !refus.Liste.Any(l => l.Id == 300012))
                return new(true, false, $"Retirer l'actualité de deux greffes : ACCEPTÉ « {refus.CompteRendu} »");

            var rang = refus.Liste.Select((l, i) => (l, i)).Single(x => x.l.Id == relue.Id).i;
            var retiree = await EcranActualites.AgirAsync(s, "Retirer", V(rang));
            var versions = await c.Valeur($"SELECT STRING_AGG(CONCAT(NEWSR_OBSOLETE, NEWSR_ACTIF), ',') WITHIN GROUP (ORDER BY NEWSR_ID_NEWS_RIG) " +
                                          $"FROM commun.NEWS_RIG WHERE NEWSR_ID_NEWS_ORIGINE = {relue.Id}");
            var nouvelleLiee = await c.Valeur($"SELECT COUNT(*) FROM commun.NEWS_RIG_GREFFE AS g JOIN commun.NEWS_RIG AS n ON n.NEWSR_ID_NEWS_RIG = g.NEWSR_ID_NWSRG " +
                                              $"WHERE n.NEWSR_ID_NEWS_ORIGINE = {relue.Id} AND n.NEWSR_OBSOLETE = 0 AND g.NEWSR_CODE_GREFFE = '9201'");
            var apresRetrait = (await EcranActualites.ActualitesAsync(client, c.Greffe)).Valeur?.Lignes ?? [];
            var journal = int.Parse(await c.Journal(), CultureInfo.InvariantCulture) - journalAvant;
            return retiree.StatutRendu == "ok" && retiree.Liste.All(l => l.Titre != Libelle) && apresRetrait.All(l => l.Libelle != Libelle)
                   // L'ancienne version : obsolète, toujours activée (NewsRig.Sauve ne touche que NEWSR_OBSOLETE) ; la nouvelle : désactivée.
                   // fix-ok: mesure au banc du 29/11 -- la sonde attendait « 10,00 » ; la base rend « 11,00 », conforme a NewsRig.Sauve :389.
                   && apresRetrait.Any(l => l.Id == 300012) && versions == "11,00" && nouvelleLiee == "1" && journal == 2
                ? new(true, true, $"Publier fait (« {publiee.CompteRendu} »), relu par le pont : {Decrire(relue)} ; Retirer fait (« {retiree.CompteRendu} »), " +
                                  $"relu : absente de l'accueil, versions (obsolète, activée) {versions}, la nouvelle liée au greffe 9201 ; 2 gestes au journal. " +
                                  $"Refusés : sans description « {sansDescription.CompteRendu} », 300012 « {refus.CompteRendu} »")
                : new(true, false, $"Retirer : « {retiree.CompteRendu} » ; versions {versions}, liée {nouvelleLiee}, journal +{journal}, " +
                                   $"encore listée : {apresRetrait.Any(l => l.Libelle == Libelle)}");
        }
        finally { EcranActualites.Fermer(s); }
    }

    private static string Decrire(RigV3.Contrats.EcransMain.ActualiteLue a)
        => $"{a.Id} {a.Type} « {a.Libelle} » {(a.Activee ? "activée" : "désactivée")}, origine {a.Origine} {a.IdOrigine}, par {a.Auteur}, " +
           $"du {a.DateDebut:dd/MM/yyyy} au {a.DateFin:dd/MM/yyyy}, greffes {string.Join("+", a.Greffes)}";
}
