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
/// LES GESTES, joués par le pont (la session de l'écran, comme la fenêtre) puis relus par le pont et dans la base, chacun avec son jumeau
/// refusé (rien d'écrit) :
///   - « Publier » = « Ajouter une actualité » de RIG v2 (ETP_SAISIE_NEWS.cs, NewsRig.Sauve : origine = son identifiant, liée au greffe
///     de l'agent, signée de son compte Windows) -- refusé sans description (champ obligatoire de OPE_SAISIE) ;
///   - « Modifier... » (OPE_RESULTAT.ModifierNews) : le formulaire reprend l'actualité, l'agent corrige libellé, description et dates, puis
///     « Enregistrer » écrit une NOUVELLE version (même origine, liée au greffe) et rend l'ancienne obsolète (NewsRig.Sauve :386-399) --
///     refusé quand « Au » précède « Du » (OPE_SAISIE.cs:383, message mot pour mot) ;
///   - « Retirer » = « Modifier » avec « Actualité activée » décochée -- refusé pour 300010, liée à aucun greffe par NEWS_RIG_GREFFE
///     (« appartient à un autre greffe », OPE_RESULTAT.cs:298-302) ;
///   - « Dupliquer... » (OPE_RESULTAT.DupliquerNews, ouvert à tous : même 300012, la lettre RIG d'Amitel que l'agent ne peut pas
///     modifier, OPE_RESULTAT.cs:293-296) : une saisie neuve préremplie (ETP_SAISIE_NEWS.cs:88-101), sans le type LETTRE_RIG qu'un
///     agent de greffe ne reprend pas (:97-99), enregistrée comme une actualité neuve (son origine, le greffe de l'agent) -- refusée
///     tant que l'agent n'a pas choisi de type.
/// Écriture : Serveur/Socle/EcransMain/EcritureActualites.cs. Lot 5 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026).
///
/// LE JEU : l'agent de la sonde, agent de greffe (ni Amitel ni administrateur : la règle de RIG v2 pour un greffe).
/// fix-ok: sonde neuve pour deux gestes neufs (rouge mesuré avant le code : « Geste inconnu de l'ecran des actualites : Au ») ; le jeu
/// passe aux types de RIG v2 (INFO, LETTRE_RIG pour 300012) : le refus de la copie vient de LETTRE_RIG, celui de « Retirer » de 300010.
/// </summary>
public sealed class SondeActualites : ISondeEcran
{
    private const string Agent = "sonde.actualites5";
    private const string Libelle = "Portail INPI indisponible (sonde lot 5)";
    private const string Message = "Le portail de l'INPI ne répond plus depuis 9 h.";
    private const string LibelleCorrige = "Portail INPI indisponible depuis hier (sonde lot 5)";
    private const string MessageCorrige = "Le portail de l'INPI ne répond plus depuis hier 17 h ; retour annoncé sous cinq jours.";
    private const string Copiee = "Nouveautes de la version";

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
        static string J(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var journalAvant = int.Parse(await c.Journal(), CultureInfo.InvariantCulture);

        var vue = await EcranActualites.OuvrirAsync(client, c.Greffe);
        if (vue.Mode != "serveur") return new(false, false, $"Actualités ouvertes par le pont : {vue.Mode} « {vue.MotifLecture} »");
        var s = vue.Session;
        Task<VueActualites> Agir(string geste, object? valeur = null) => EcranActualites.AgirAsync(s, geste, V(valeur));
        async Task<RigV3.Contrats.EcransMain.ActualiteLue[]> Relire() => (await EcranActualites.ActualitesAsync(client, c.Greffe)).Valeur?.Lignes ?? [];
        static int Rang(VueActualites v, int id) => v.Liste.Select((l, i) => (l, i)).Single(x => x.l.Id == id).i;
        try
        {
            // Le menu de RIG v2 (OPE_RESULTAT.Designer.cs:94-148) : « Modifier... » et « Dupliquer... » repris ; « Supprimer... » et les
            // versions, réservés à Amitel, non repris -- l'écran les nomme, comme « Poursuivre » au Contrôle des scans.
            string[] nonRepris = ["Supprimer", "Versions suivantes", "Versions précédentes"];
            if (nonRepris.Where(g => !vue.SourceV2.Contains(g, StringComparison.Ordinal)).ToArray() is { Length: > 0 } tus)
                return new(false, false, $"la note de l'écran tait des gestes de RIG v2 non repris ({string.Join(", ", tus)}) : « {vue.SourceV2} »");

            // 1. « Publier ». Jumeau refusé : sans description, RIG v2 n'enregistre pas (champ obligatoire de OPE_SAISIE).
            await Agir("Titre", Libelle);
            var sansDescription = await Agir("Publier");
            if (sansDescription.StatutRendu != "alerte" || sansDescription.Liste.Any(l => l.Titre == Libelle))
                return new(false, false, $"Publier sans description : ACCEPTÉ « {sansDescription.CompteRendu} »");

            await Agir("Message", Message);
            await Agir("ChoisirType", "ALERTE");
            var fin = c.Jour.AddDays(3);
            await Agir("Au", J(fin));
            var publiee = await Agir("Publier");
            if (publiee.StatutRendu != "ok") return new(false, false, $"Publier : refusé « {publiee.CompteRendu} »");

            var relue = (await Relire()).SingleOrDefault(l => l.Libelle == Libelle);
            if (relue is not { Type: "ALERTE", Activee: true, Origine: "GREFFE", Auteur: Agent, Greffes: ["9201"] } || relue.DateFin != fin
                || relue.DateDebut != c.Jour || relue.IdOrigine != relue.Id)
                return new(true, false, $"Publier fait (« {publiee.CompteRendu} »), mais relu : {(relue is null ? "absente de la liste" : Decrire(relue))}");

            // 2. « Modifier... » : le formulaire reprend l'actualité telle que la base la tient.
            var enModification = await Agir("Modifier", Rang(publiee, relue.Id));
            if (enModification is not { Edition: "modification", Titre: Libelle, Message: Message, Type: "ALERTE", Activee: true }
                || enModification.Du != J(c.Jour) || enModification.Au != J(fin))
                return new(true, false, $"Modifier : le formulaire ne reprend pas l'actualité {relue.Id} ({enModification.Edition}, « {enModification.Titre} », " +
                                        $"« {enModification.Message} », {enModification.Type}, du {enModification.Du} au {enModification.Au})");
            await Agir("Titre", LibelleCorrige);
            await Agir("Message", MessageCorrige);
            await Agir("Du", J(c.Jour.AddDays(-1)));
            // Jumeau refusé : « Au » avant « Du », RIG v2 n'enregistre pas (OPE_SAISIE.cs:379-386) ; rien d'écrit.
            await Agir("Au", J(c.Jour.AddDays(-2)));
            var datesInversees = await Agir("Enregistrer");
            var versionsApresRefus = await c.Valeur($"SELECT COUNT(*) FROM commun.NEWS_RIG WHERE NEWSR_ID_NEWS_ORIGINE = {relue.Id}");
            if (datesInversees.StatutRendu != "alerte" || !datesInversees.CompteRendu.Contains("La 'Date au' ne peut pas être supérieur à la 'Date du'", StringComparison.Ordinal)
                || versionsApresRefus != "1")
                return new(true, false, $"Modifier avec « Au » avant « Du » : ACCEPTÉ « {datesInversees.CompteRendu} », {versionsApresRefus} versions");

            var finCorrigee = c.Jour.AddDays(5);
            await Agir("Au", J(finCorrigee));
            var modifiee = await Agir("Enregistrer");
            if (modifiee.StatutRendu != "ok" || modifiee.Edition != "ajout")
                return new(false, false, $"Modifier : refusé « {modifiee.CompteRendu} » ({modifiee.Edition})");
            var lues = await Relire();
            var corrigee = lues.SingleOrDefault(l => l.Libelle == LibelleCorrige);
            var ancienne = await c.Valeur($"SELECT CONCAT(NEWSR_OBSOLETE, NEWSR_ACTIF) FROM commun.NEWS_RIG WHERE NEWSR_ID_NEWS_RIG = {relue.Id}");
            if (corrigee is not { Type: "ALERTE", Activee: true, Origine: "GREFFE", Auteur: Agent, Greffes: ["9201"], Description: MessageCorrige }
                || corrigee.Id == relue.Id || corrigee.IdOrigine != relue.Id || corrigee.DateDebut != c.Jour.AddDays(-1) || corrigee.DateFin != finCorrigee
                || lues.Any(l => l.Id == relue.Id) || ancienne != "11")
                return new(true, false, $"Modifier fait (« {modifiee.CompteRendu} »), mais relu : {(corrigee is null ? "absente de la liste" : Decrire(corrigee))} ; " +
                                        $"l'ancienne {relue.Id} (obsolète, activée) {ancienne}, encore listée : {lues.Any(l => l.Id == relue.Id)}");

            // 3. « Retirer ». Jumeau refusé : 300010 n'est liée à aucun greffe par NEWS_RIG_GREFFE (OPE_RESULTAT.cs:298-302).
            var refus = await Agir("Retirer", Rang(modifiee, 300010));
            if (refus.StatutRendu != "alerte" || !refus.CompteRendu.Contains("appartient à un autre greffe", StringComparison.Ordinal)
                || !refus.Liste.Any(l => l.Id == 300010))
                return new(true, false, $"Retirer l'actualité d'aucun greffe lié : ACCEPTÉ ou autre motif « {refus.CompteRendu} »");
            var retiree = await Agir("Retirer", Rang(refus, corrigee.Id));
            var versions = await c.Valeur($"SELECT STRING_AGG(CONCAT(NEWSR_OBSOLETE, NEWSR_ACTIF), ',') WITHIN GROUP (ORDER BY NEWSR_ID_NEWS_RIG) " +
                                          $"FROM commun.NEWS_RIG WHERE NEWSR_ID_NEWS_ORIGINE = {relue.Id}");
            var nouvelleLiee = await c.Valeur($"SELECT COUNT(*) FROM commun.NEWS_RIG_GREFFE AS g JOIN commun.NEWS_RIG AS n ON n.NEWSR_ID_NEWS_RIG = g.NEWSR_ID_NWSRG " +
                                              $"WHERE n.NEWSR_ID_NEWS_ORIGINE = {relue.Id} AND n.NEWSR_OBSOLETE = 0 AND g.NEWSR_CODE_GREFFE = '9201'");
            var apresRetrait = await Relire();
            // Les versions publiée puis corrigée : obsolètes, toujours activées (NewsRig.Sauve ne touche que NEWSR_OBSOLETE, :389) ; la
            // dernière : désactivée.
            if (retiree.StatutRendu != "ok" || apresRetrait.Any(l => l.Libelle == LibelleCorrige) || !apresRetrait.Any(l => l.Id == 300010)
                || versions != "11,11,00" || nouvelleLiee != "1")
                return new(true, false, $"Retirer : « {retiree.CompteRendu} » ; versions {versions}, liée {nouvelleLiee}, " +
                                        $"encore listée : {apresRetrait.Any(l => l.Libelle == LibelleCorrige)}");

            // 4. « Dupliquer... » 300012, la lettre RIG d'Amitel que l'agent ne peut ni modifier ni retirer : le formulaire reprend la
            // copie, sans le type LETTRE_RIG qu'un agent de greffe ne reprend pas (ETP_SAISIE_NEWS.cs:97-99).
            var enCopie = await Agir("Dupliquer", Rang(retiree, 300012));
            if (enCopie is not { Edition: "duplication", Titre: Copiee, Message: "Deux greffes concernes.", Type: "", Au: "", Activee: true }
                || enCopie.Du != J(c.Jour.AddDays(-3)))
                return new(true, false, $"Dupliquer : le formulaire ne reprend pas 300012 ({enCopie.Edition}, « {enCopie.Titre} », « {enCopie.Message} », " +
                                        $"type « {enCopie.Type} », du {enCopie.Du} au {enCopie.Au})");
            // Jumeau refusé : sans type que le greffe saisit, rien d'écrit.
            var sansType = await Agir("Publier");
            var copiesApresRefus = await c.Valeur($"SELECT COUNT(*) FROM commun.NEWS_RIG WHERE NEWSR_TITRE = '{Copiee}'");
            if (sansType.StatutRendu != "alerte" || copiesApresRefus != "1")
                return new(true, false, $"Dupliquer sans type : ACCEPTÉ « {sansType.CompteRendu} », {copiesApresRefus} actualités « {Copiee} »");
            await Agir("ChoisirType", "INFO");
            var copiee = await Agir("Publier");
            if (copiee.StatutRendu != "ok" || copiee.Edition != "ajout") return new(false, false, $"Dupliquer : refusé « {copiee.CompteRendu} »");
            var apresCopie = await Relire();
            var copie = apresCopie.SingleOrDefault(l => l.Libelle == Copiee && l.Id != 300012);
            var source = apresCopie.SingleOrDefault(l => l.Id == 300012);
            if (copie is not { Type: "INFO", Activee: true, Origine: "GREFFE", Auteur: Agent, Greffes: ["9201"], Description: "Deux greffes concernes.", DateFin: null }
                || copie.IdOrigine != copie.Id || copie.DateDebut != c.Jour.AddDays(-3) || source is null
                || !source.Greffes.Order(StringComparer.Ordinal).SequenceEqual(["7501", "9201"]))
                return new(true, false, $"Dupliquer fait (« {copiee.CompteRendu} »), mais relu : {(copie is null ? "absente de la liste" : Decrire(copie))} ; " +
                                        $"300012 : {(source is null ? "absente" : Decrire(source))}");

            var journal = int.Parse(await c.Journal(), CultureInfo.InvariantCulture) - journalAvant;
            return journal == 4
                ? new(true, true, $"Publier fait, relu : {Decrire(relue)} ; Modifier fait (« {modifiee.CompteRendu} »), relu : {Decrire(corrigee)}, " +
                                  $"l'ancienne {relue.Id} obsolète ; Retirer fait, versions (obsolète, activée) {versions}, la dernière liée au greffe 9201 ; " +
                                  $"Dupliquer 300012 fait (« {copiee.CompteRendu} »), relu : {Decrire(copie)}, 300012 inchangée ; 4 gestes au journal. " +
                                  $"Refusés : sans description « {sansDescription.CompteRendu} », dates inversées « {datesInversees.CompteRendu} », " +
                                  $"300010 « {refus.CompteRendu} », copie sans type « {sansType.CompteRendu} »")
                : new(true, false, $"les quatre gestes faits et relus, mais le journal compte +{journal} gestes (4 attendus)");
        }
        finally { EcranActualites.Fermer(s); }
    }

    private static string Decrire(RigV3.Contrats.EcransMain.ActualiteLue a)
        => $"{a.Id} {a.Type} « {a.Libelle} » {(a.Activee ? "activée" : "désactivée")}, origine {a.Origine} {a.IdOrigine}, par {a.Auteur}, " +
           $"du {a.DateDebut:dd/MM/yyyy} au {a.DateFin:dd/MM/yyyy}, greffes {string.Join("+", a.Greffes)}";
}
