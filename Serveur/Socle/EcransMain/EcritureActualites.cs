using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Actualités » (PROC_ACTUALITES, écran fait main web/src/ecrans/EcranActualites.tsx) : les gestes « Ajouter une actualité » (Creer),
/// « Dupliquer... » (Creer avec l'actualité copiée pour seul identifiant) et « Modifier... » (Modifier : libellé, description, type,
/// dates, lien, « Actualité activée » ; le bouton « Retirer » de l'écran V3 la modifie en décochant « Actualité activée ») de RIG v2,
/// écrits dans les tables communes de la base du greffe (commun.NEWS_RIG, commun.NEWS_RIG_GREFFE), dans la transaction et le journal des
/// gestes du socle (GesteFaitMain, route RoutesActualites.Gestes). La lecture : LectureActualitesGreffe.cs. Lot 5 du plan « Copie de dev de
/// RIG v3 enrichie » (29/11/2026).
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - RIG\EXE\Accueil\PROC_RigClientNewsRig\PROC_SAISIE_NEWS\ETP_SAISIE_NEWS.cs, DoChargerDonnees (:66-114) : une actualité neuve part de
///     NewsRig.CreateNews(…, DateTime.Today, actif) -- début aujourd'hui, activée ; « Modifier » CLONE la version (_CloneNewsRig) et la
///     réenregistre comme nouvelle version (identifiant vidé), sauf une livraison, modifiée sur place ; un agent de greffe lie l'actualité
///     à SON greffe (AddNewsRigGreffe(Common.CodeGreffeRig), :83-85, :103-105) ; l'origine est « AMITEL » pour un agent d'Amitel, « GREFFE »
///     sinon (:111) ;
///   - OPE_SAISIE.cs : champs obligatoires (Type, Libellé, Description, Du : OPE_SAISIE.Designer.cs:115-184) et « La 'Date au' ne peut pas
///     être supérieur à la 'Date du' » (OnProcessusEventBeforeChild :379-386) ;
///   - RIG\DLL\RigAccueil\News\NewsRig.cs, Sauve (:376-417) : en modification d'une actualité qui n'est pas une livraison, toutes les
///     versions non obsolètes de la même origine deviennent obsolètes (UPDATE NEWS_RIG SET NEWSR_OBSOLETE = 1 …, :386-391) puis la
///     nouvelle version est insérée ; l'auteur est le compte Windows (AmiEnvironment.UserName, :397), la date de création le jour sans
///     l'heure (:398) ; une actualité neuve prend son propre identifiant pour origine (:401-404) ; ses greffes vont dans NEWS_RIG_GREFFE
///     (:406-411) ; _TronqueChaines (:443-470) coupe libellé, type et lien à la taille de leur colonne (TronquageAuto vaut vrai, :12) ;
///   - la règle du bouton « Modifier » (ETP_RECHERCHE\OPE_RESULTAT.cs:265-311) : LectureActualitesGreffe.PourquoiNonModifiable.
///   - « Dupliquer... » (OPE_RESULTAT.DupliquerNews :533-536, ouvert à tous) et ETP_SAISIE_NEWS.cs:88-101 : la saisie part d'une copie de
///     l'actualité choisie, sans identifiant ni origine ; elle s'enregistre comme une actualité neuve.
/// NON REPRIS (nommés, et dits par la note de l'écran : SessionActualites.SourceBase, Pont/EcranActualitesBase.cs) : dans le menu de la
/// liste (ETP_RECHERCHE\OPE_RESULTAT.Designer.cs:94-148), réservés à Amitel (OPE_RESULTAT.cs:329-342), « Supprimer... » (l'actualité, ses
/// versions, ses greffes et ses alertes, :537-585) et « Versions suivantes... » / « Versions précédentes... » ; les alertes aux agents d'une LIVRAISON (_DoSauveAlertesUsers, ALERTE_UTILISATEUR de chaque greffe) et le
/// paramètre « Redémarrer Rig » (OPE_SAISIE.DoSauve) -- saisies d'Amitel ; le choix des greffes d'un agent d'Amitel (OPE_GREFFE) : la V3
/// lie l'actualité au greffe de l'écran ; le contrôle du lien (CheckLien : répertoire ou document du poste, TypeNewsRig.cs:58-81) ; le
/// texte riche de la description (RTF d'une livraison) ; NEWSR_CODE_GREFFE, que RIG v2 n'exploite plus (ETP_SAISIE_NEWS.cs:126) : la
/// version modifiée et la copie le recopient, une actualité ajoutée le laisse vide.
/// TRACE : famille « reglage » (l'actualité est un réglage d'affichage de l'accueil du greffe), « a cree » / « a modifie ».
/// </summary>
public static class EcritureActualites
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Actualités";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Creer, TypeGeste.Modifier];

    private sealed record Version(int Id, int Origine, string Type, DateTime Debut, DateTime? Fin, bool Activee, string Libelle,
                                  string Description, string Lien, string? CodeGreffe, string? Services);

    /// <summary>Le geste demandé : Creer (Ids vide) ou Modifier (Ids = [NEWSR_ID_NEWS_RIG]).</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string? greffe;
        // Le greffe de la base, comme LectureCommune.GreffeAsync, lu dans la transaction du geste.
        await using (var r = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct))
            greffe = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
        if (greffe is null)
            return IssueGeste.Refuser("La base de ce greffe n'a jamais reçu la reprise des bases communes (RigV3.Transfert commun) : " +
                                      "son greffe RIG v2 est inconnu, l'actualité n'aurait pas de greffe.");
        return geste.Demande.Type == TypeGeste.Creer ? await CreerAsync(geste, greffe, ct) : await ModifierAsync(geste, greffe, ct);
    }

    /// <summary>« Ajouter une actualité » (Ids vide) ou « Dupliquer... » (Ids = [l'actualité copiée]) : une actualité NEUVE.</summary>
    private static async Task<IssueGeste> CreerAsync(GesteEnCours geste, string greffe, CancellationToken ct)
    {
        // CreateNews(…, DateTime.Today, true, …) : début aujourd'hui, activée (ETP_SAISIE_NEWS.cs:67).
        var depart = new Version(0, 0, "", geste.Maintenant.Date, null, true, "", "", "", null, null);
        int? copiee = null;
        IReadOnlyList<string> greffes = [greffe];
        if (geste.Demande.Ids.Length > 0)
        {
            if (geste.Demande.Ids is not [var copieeTexte] || !int.TryParse(copieeTexte, NumberStyles.None, CultureInfo.InvariantCulture, out var idCopiee))
                return IssueGeste.Refuser("Choisissez une seule actualité à dupliquer.");
            // « Dupliquer » (OPE_RESULTAT.cs:533-536, ouvert à tous, quelle que soit la version) : la saisie part d'une copie de tous les
            // champs (_CloneNewsRig, SqlBase.Copie), sans identifiant ni origine, non obsolète (ETP_SAISIE_NEWS.cs:88-101).
            var lue = await LireVersionAsync(geste, idCopiee, ct);
            if (lue is null) return IssueGeste.Refuser($"L'actualité {idCopiee} n'existe pas dans la base de ce greffe.");
            depart = lue.Value.Version;
            // Un agent de greffe ne reprend pas le type LETTRE_RIG (:95-97) : il en choisit un.
            if (depart.Type == "LETTRE_RIG" && !geste.Agent.EstAmitel) depart = depart with { Type = "" };
            // Un agent de greffe lie la copie à SON greffe (:98-100) ; un agent d'Amitel reprend les greffes de l'actualité copiée (:107-110).
            if (geste.Agent.EstAmitel && await GreffesAsync(geste, idCopiee, ct) is { Count: > 0 } siens) greffes = siens;
            copiee = idCopiee;
        }
        var saisie = Lire(geste.Demande.Valeurs, depart, out var refus);
        if (refus is not null) return IssueGeste.Refuser(refus);
        if (Controle(saisie!, geste.Agent.EstAmitel) is { } faux) return IssueGeste.Refuser(faux);

        // Une actualité ajoutée laisse vide NEWSR_CODE_GREFFE ; une copie garde celui de l'actualité copiée (SqlBase.Copie).
        var id = await InsererVersionAsync(geste, copiee is null ? saisie! with { CodeGreffe = null } : saisie!, origine: null, ct);
        // Une actualité neuve prend son identifiant pour origine (NewsRig.Sauve :401-404).
        await geste.EcrireAsync("UPDATE commun.NEWS_RIG SET NEWSR_ID_NEWS_ORIGINE = @id WHERE NEWSR_ID_NEWS_RIG = @id", ct,
            new SqlParameter("@id", SqlDbType.Int) { Value = id });
        foreach (var g in greffes) await LierAuGreffeAsync(geste, id, g, ct);
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var pour = string.Join(", ", greffes);
        return IssueGeste.Ecrit(copiee is null ? $"Actualité « {saisie!.Libelle} » ajoutée pour le greffe {pour}."
                                               : $"Actualité « {saisie!.Libelle} » dupliquée de l'actualité {copiee} pour le greffe {pour}.", [idTexte],
            new TraceGeste("reglage", $"l'actualité « {saisie.Libelle} »", idTexte, "a cree", null, Champs(saisie)));
    }

    /// <summary>Une version de NEWS_RIG et si elle est obsolète ; null si elle n'existe pas.</summary>
    private static async Task<(Version Version, bool Obsolete)?> LireVersionAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT NEWSR_ID_NEWS_RIG, NEWSR_ID_NEWS_ORIGINE, NEWSR_TYPE_NEWS, NEWSR_DATE_DEBUT, NEWSR_DATE_FIN, NEWSR_ACTIF, NEWSR_TITRE,
                   NEWSR_DESCRIPTION, NEWSR_LIEN, NEWSR_CODE_GREFFE, NEWSR_SERVICES_GREFFE, NEWSR_OBSOLETE
            FROM commun.NEWS_RIG WHERE NEWSR_ID_NEWS_RIG = @id
            """, ct, new SqlParameter("@id", SqlDbType.Int) { Value = id });
        if (!await r.ReadAsync(ct)) return null;
        return (new Version(r.GetInt32(0), r.IsDBNull(1) ? r.GetInt32(0) : r.GetInt32(1), Texte(r, 2), r.GetDateTime(3),
                    r.IsDBNull(4) ? null : r.GetDateTime(4), r.GetBoolean(5), Texte(r, 6), Texte(r, 7), Texte(r, 8),
                    r.IsDBNull(9) ? null : r.GetString(9), r.IsDBNull(10) ? null : r.GetString(10)),
                r.GetBoolean(11));
    }

    /// <summary>Les greffes d'une version (NEWS_RIG_GREFFE).</summary>
    private static async Task<List<string>> GreffesAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        var greffes = new List<string>();
        await using var r = await geste.LireAsync("SELECT NEWSR_CODE_GREFFE FROM commun.NEWS_RIG_GREFFE WHERE NEWSR_ID_NWSRG = @id ORDER BY NEWSR_CODE_GREFFE",
                                                  ct, new SqlParameter("@id", SqlDbType.Int) { Value = id });
        while (await r.ReadAsync(ct)) greffes.Add(r.GetString(0));
        return greffes;
    }

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, string greffe, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var idTexte] || !int.TryParse(idTexte, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser("Choisissez une actualité à modifier.");
        var lue = await LireVersionAsync(geste, id, ct);
        if (lue is null) return IssueGeste.Refuser($"L'actualité {id} n'existe pas dans la base de ce greffe.");
        if (lue.Value.Obsolete) return IssueGeste.Refuser("Cette version de l'actualité est obsolète : modifiez la dernière version.");
        var avant = lue.Value.Version;

        var greffes = await GreffesAsync(geste, id, ct);
        if (LectureActualitesGreffe.PourquoiNonModifiable(avant.Type, greffes, greffe, geste.Agent.EstAmitel) is { } interdit)
            return IssueGeste.Refuser(interdit);

        var apres = Lire(geste.Demande.Valeurs, avant, out var refus);
        if (refus is not null) return IssueGeste.Refuser(refus);
        // Le type d'une version existante reste celui que la V2 a pu y mettre ; seul un type CHANGÉ est contrôlé.
        if (Controle(apres!, geste.Agent.EstAmitel, typeInchange: apres!.Type == avant.Type) is { } faux) return IssueGeste.Refuser(faux);
        if (apres == avant) return IssueGeste.Refuser("Rien n'a changé : l'actualité n'est pas réenregistrée.");

        int ecrite;
        if (LectureActualitesGreffe.EstLivraison(avant.Type))
        {
            // Une livraison se modifie sur place, sans historique (ETP_SAISIE_NEWS.cs:78-79, NewsRig.Sauve :386, :394).
            await geste.EcrireAsync("""
                UPDATE commun.NEWS_RIG SET NEWSR_TYPE_NEWS = @type, NEWSR_DATE_DEBUT = @debut, NEWSR_DATE_FIN = @fin, NEWSR_ACTIF = @actif,
                    NEWSR_TITRE = @titre, NEWSR_DESCRIPTION = @description, NEWSR_LIEN = @lien, NEWSR_NOM_AUTEUR_CREATION = @auteur,
                    NEWSR_DATE_CREATION = @jour
                WHERE NEWSR_ID_NEWS_RIG = @id
                """, ct, [.. ParametresVersion(apres, geste), new SqlParameter("@id", SqlDbType.Int) { Value = id }]);
            ecrite = id;
        }
        else
        {
            // Les versions non obsolètes de la même origine deviennent obsolètes, puis la nouvelle version est insérée (NewsRig.Sauve :386-399).
            await geste.EcrireAsync("UPDATE commun.NEWS_RIG SET NEWSR_OBSOLETE = 1 WHERE NEWSR_OBSOLETE = 0 AND NEWSR_ID_NEWS_ORIGINE = @origine", ct,
                new SqlParameter("@origine", SqlDbType.Int) { Value = avant.Origine });
            ecrite = await InsererVersionAsync(geste, apres, avant.Origine, ct);
            // Un agent de greffe : la nouvelle version est liée à SON greffe (ETP_SAISIE_NEWS.cs:83-85) ; un agent d'Amitel garde les
            // greffes de la version modifiée (:107-110).
            foreach (var g in geste.Agent.EstAmitel ? greffes : new List<string> { greffe }) await LierAuGreffeAsync(geste, ecrite, g, ct);
        }
        var ecriteTexte = ecrite.ToString(CultureInfo.InvariantCulture);
        var retiree = avant.Activee && !apres.Activee;
        return IssueGeste.Ecrit(retiree ? $"Actualité « {apres.Libelle} » désactivée : elle ne s'affiche plus sur l'accueil du greffe."
                                        : $"Actualité « {apres.Libelle} » modifiée.", [ecriteTexte],
            new TraceGeste("reglage", $"l'actualité « {apres.Libelle} »", ecriteTexte, "a modifie", Champs(avant), Champs(apres)));
    }

    /// <summary>La saisie : les champs reçus sur <paramref name="depart"/> (un champ absent garde sa valeur) ; <paramref name="refus"/>
    /// dit une valeur que RIG v2 ne peut pas tenir (date ou case illisible).</summary>
    private static Version? Lire(IReadOnlyDictionary<string, string> v, Version depart, out string? refus)
    {
        refus = null;
        var s = depart;
        if (v.TryGetValue(ChampsActualite.Type, out var type)) s = s with { Type = type.Trim().ToUpperInvariant() };
        if (v.TryGetValue(ChampsActualite.Libelle, out var libelle)) s = s with { Libelle = Couper(libelle.Trim(), 150) };
        if (v.TryGetValue(ChampsActualite.Description, out var description)) s = s with { Description = description.Trim() };
        if (v.TryGetValue(ChampsActualite.Lien, out var lien)) s = s with { Lien = Couper(lien.Trim(), 250) };
        if (v.TryGetValue(ChampsActualite.Du, out var du))
        {
            if (!DateTime.TryParseExact(du.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var debut))
            { refus = $"« Du » : une date aaaa-mm-jj, pas « {du} »."; return null; }
            s = s with { Debut = debut };
        }
        if (v.TryGetValue(ChampsActualite.Au, out var au))
        {
            if (string.IsNullOrWhiteSpace(au)) s = s with { Fin = null };
            else if (DateTime.TryParseExact(au.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fin)) s = s with { Fin = fin };
            else { refus = $"« Au » : une date aaaa-mm-jj ou rien, pas « {au} »."; return null; }
        }
        if (v.TryGetValue(ChampsActualite.Activee, out var activee))
        {
            if (!bool.TryParse(activee.Trim(), out var b)) { refus = $"« Actualité activée » : True ou False, pas « {activee} »."; return null; }
            s = s with { Activee = b };
        }
        return s;
    }

    /// <summary>Les contrôles de la saisie de RIG v2 (OPE_SAISIE) ; null si elle passe.</summary>
    private static string? Controle(Version s, bool estAmitel, bool typeInchange = false)
    {
        var types = estAmitel ? LectureActualitesGreffe.TypesAmitel : LectureActualitesGreffe.TypesGreffe;
        if (s.Type.Length == 0) return "Le type de l'actualité est obligatoire.";
        if (!typeInchange && !types.Contains(s.Type))
            return $"Le type « {s.Type} » n'est pas un type d'actualité que vous pouvez saisir ({string.Join(", ", types)}).";
        if (s.Libelle.Length == 0) return "Le libellé de l'actualité est obligatoire.";
        if (s.Description.Length == 0) return "La description de l'actualité est obligatoire.";
        // Le message de RIG v2, mot pour mot (OPE_SAISIE.cs:383).
        if (s.Fin is { } fin && s.Debut > fin) return "La 'Date au' ne peut pas être supérieur à la 'Date du'";
        return null;
    }

    private static async Task<int> InsererVersionAsync(GesteEnCours geste, Version s, int? origine, CancellationToken ct)
        => await geste.InsererAsync("commun.NEWS_RIG", "NEWSR_ID_NEWS_RIG", new Dictionary<string, object?>
        {
            ["NEWSR_ID_NEWS_ORIGINE"] = origine,
            ["NEWSR_ORIGINE_NEWS"] = geste.Agent.EstAmitel ? "AMITEL" : "GREFFE",
            ["NEWSR_TYPE_NEWS"] = Couper(s.Type, 20),
            ["NEWSR_DATE_CREATION"] = geste.Maintenant.Date,
            ["NEWSR_NOM_AUTEUR_CREATION"] = Couper(geste.Agent.CompteWindows, 40),
            ["NEWSR_DATE_DEBUT"] = s.Debut,
            ["NEWSR_DATE_FIN"] = s.Fin,
            ["NEWSR_ACTIF"] = s.Activee,
            ["NEWSR_TITRE"] = s.Libelle,
            ["NEWSR_DESCRIPTION"] = s.Description,
            ["NEWSR_LIEN"] = s.Lien.Length == 0 ? null : s.Lien,
            ["NEWSR_OBSOLETE"] = false,
            ["NEWSR_CODE_GREFFE"] = s.CodeGreffe,
            ["NEWSR_SERVICES_GREFFE"] = s.Services,
        }, ct);

    private static Task<int> LierAuGreffeAsync(GesteEnCours geste, int id, string greffe, CancellationToken ct)
        => geste.InsererAsync("commun.NEWS_RIG_GREFFE", "NEWSR_ID_NEWSR",
            new Dictionary<string, object?> { ["NEWSR_ID_NWSRG"] = id, ["NEWSR_CODE_GREFFE"] = greffe }, ct);

    private static SqlParameter[] ParametresVersion(Version s, GesteEnCours geste) =>
    [
        new("@type", SqlDbType.NVarChar, 20) { Value = Couper(s.Type, 20) },
        new("@debut", SqlDbType.DateTime2) { Value = s.Debut },
        new("@fin", SqlDbType.DateTime2) { Value = (object?)s.Fin ?? DBNull.Value },
        new("@actif", SqlDbType.Bit) { Value = s.Activee },
        new("@titre", SqlDbType.NVarChar, 150) { Value = s.Libelle },
        new("@description", SqlDbType.NVarChar, -1) { Value = s.Description },
        new("@lien", SqlDbType.NVarChar, 250) { Value = s.Lien.Length == 0 ? DBNull.Value : s.Lien },
        new("@auteur", SqlDbType.NVarChar, 40) { Value = Couper(geste.Agent.CompteWindows, 40) },
        new("@jour", SqlDbType.DateTime2) { Value = geste.Maintenant.Date },
    ];

    private static Dictionary<string, string?> Champs(Version s) => new()
    {
        [ChampsActualite.Type] = s.Type,
        [ChampsActualite.Libelle] = s.Libelle,
        [ChampsActualite.Description] = s.Description,
        [ChampsActualite.Lien] = s.Lien,
        [ChampsActualite.Du] = s.Debut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        [ChampsActualite.Au] = s.Fin?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        [ChampsActualite.Activee] = s.Activee.ToString(),
    };

    private static string Texte(SqlDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);

    private static string Couper(string s, int taille) => s.Length <= taille ? s : s[..taille];
}
