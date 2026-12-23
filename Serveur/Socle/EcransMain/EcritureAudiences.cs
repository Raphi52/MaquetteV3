using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Créer une audience » (PROC_AUDIENCE, écran fait main web/src/ecrans/EcranAudiences.tsx) : le geste CRÉER L'AUDIENCE, la saisie
/// OPE_CREATION_AUDIENCE de RIG v2, écrite dans la base du greffe. Jouée par la route POST RoutesCreationAudience.Creer (ModuleAudiences.cs)
/// dans la transaction et le journal des gestes du socle (EcrivainsEcrans.JouerAsync, sa version pour un écran fait main). Plan « RIG v3
/// complet, mesuré par le banc du parcours complet », lot 9, 28/11/2026 ; la lecture : LectureAudiences.cs.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - RIG\DLL\Processus\PROC_AUDIENCE\Processus\PROC_AUDIENCE.cs:48-62 : une audience neuve (AudienceCabinet.CreateAudience,
///     Outils\DLL\RigMetier\JUDICIAIRE\AudienceCabinet.cs:1254-1267 : AUDNC_AUDIENCE = 1, type, chambre, section, date, heure) ;
///   - les OBLIGATOIRES (Etapes\OPE_CREATION_AUDIENCE.Designer.cs:88, 98, 108, 120) : date, heure, type ; la chambre l'est quand le type
///     le demande (R_TYPEAUDCAB_PARAMETRAGE_CHAMBRE, OPE_CREATION_AUDIENCE.cs:65-74), la section quand la chambre le demande
///     (R_CHAMBRE_PARAMETRAGE_SECTION, :76-83) et qu'elle a des sections ; message de RIG v2 « Champ obligatoire » et le titre du champ
///     (RigAutomate\ULT\Ult.moteur.cs:14, :516-517) ;
///   - les sections offertes sont celles dont le code contient celui de la chambre (:84-98) ; une liste ne propose que ses valeurs
///     utilisables en saisie, un type d'AUDIENCE (R_TYPEAUDCAB_AUDIENCE = 1 : un cabinet se crée dans PROC_CABINET) : une valeur hors
///     liste est refusée (RIG v2 n'a pas de message : la valeur n'est pas dans la liste) ;
///   - les types de classement admis, codes séparés par « ; » (OPE_TYPE_CLASSEMENT_ADMIS.TypesClassementAdmis, EtapeJudiciaire\
///     Rig_Etape_Instance\INSTANCE\Saisie\ETP_APP_AFFAIRE\GESTION_AUD_CAB\OPE_TYPE_CLASSEMENT_ADMIS.cs:31-40 ; écrits à la sauvegarde,
///     OPE_CREATION_AUDIENCE.cs:116-121) ; un code absent de TYPE_CLASSEMENT : « Impossible de trouver le Type de Classement souhaité. »
///     (:197) ;
///   - le DOUBLON (OPE_CREATION_AUDIENCE.cs:127-137 ; AudienceCabinet.GetAudience(chambre, date, heure, section), :881-905) : une audience
///     (AUDNC_AUDIENCE = 1) à la même chambre, date, heure et section -> « L'audience saisie existe déjà. Merci de vérifier votre saisie. » ;
///   - les valeurs par défaut (Outils\DLL\RigBaseGreffe\GREFFE\AUDIENCE_CABINET.cs:240-271) : 0 appel, numéros d'appel non attribués,
///     publique, non diffusée, disponible sur le web ; l'état « 1 » de l'audience et du cabinet, celui de toutes les audiences de RIG_DEV
///     (mesuré le 28/11/2026 sur la copie de développement ; même choix qu'EcrivainCabinets.cs pour PROC_CABINET).
/// LOT 21 du plan-9ec7f16d (23/12/2026) : MODIFIER et SUPPRIMER une audience, et la DEMANDE GESTAUD de chaque geste (PROC_AUDIENCE.DoSauveBeforeEtape, :74-85 ; RIG_DEV
/// 7029305 : « Création : Audience du 02/09/2026 à 14:00 - Chambre PC : assignation en RJ/LJ (ASS) »). Les invitations de calendrier (:81-155) sont éteintes au greffe.
/// NON REPRIS (nommé) : le préremplissage des classements admis par le paramétrage de la chambre ou de la section
/// (R_*_ORDRE_PAR_TYPE, OPE_TYPE_CLASSEMENT_ADMIS.cs:105-140) : l'écran V3 fait cocher les types admis.
/// TRACE : famille « reglage » (comme les cabinets de la même table), « a cree ».
/// </summary>
public static partial class EcritureAudiences
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Créer une audience";

    /// <summary>Le message de RIG v2 d'un champ obligatoire vide (Ult.moteur.cs:14).</summary>
    public const string ChampObligatoire = "Champ obligatoire";

    /// <summary>Le doublon (OPE_CREATION_AUDIENCE.cs:135).</summary>
    public const string AudienceExistante = "L'audience saisie existe déjà. Merci de vérifier votre saisie.";

    /// <summary>Un type de classement absent de TYPE_CLASSEMENT (OPE_TYPE_CLASSEMENT_ADMIS.cs:197).</summary>
    public const string ClassementIntrouvable = "Impossible de trouver le Type de Classement souhaité.";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Creer, TypeGeste.Modifier, TypeGeste.Supprimer];

    /// <summary>Le code du processus de RIG v2, celui de la demande que chaque geste laisse (RIG_DEV : 840 demandes GESTAUD depuis 2025).</summary>
    private const string CodeProcessus = "GESTAUD";

    /// <summary>L'audience saisie.</summary>
    private sealed record Saisie(DateTime Date, string Heure, string Type, string? Chambre, string? Section, string? Classements, bool Publique,
                                 bool NonDisponibleWeb);

    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // Modifier et supprimer visent UNE audience (PROC_RECHERCHE_AUDCAB.Modifier et Supprimer, :1041-1240).
        AudienceExistee? existante = null;
        if (geste.Demande.Type is TypeGeste.Modifier or TypeGeste.Supprimer
            && (geste.Demande.Ids.Length != 1 || !int.TryParse(geste.Demande.Ids[0], NumberStyles.None, CultureInfo.InvariantCulture, out var voulue)
                || (existante = await ExistanteAsync(geste, voulue, ct)) is null))
            return IssueGeste.Refuser("Cette audience n'est plus dans la base du greffe : relisez la liste.");
        if (geste.Demande.Type == TypeGeste.Supprimer) return await SupprimerAsync(geste, existante!, ct);

        // Les obligatoires, dans l'ordre des champs de l'écran (Designer.cs:88, 98, 108).
        var dateTexte = Valeur(geste, RoutesCreationAudience.ChampDate);
        if (dateTexte.Length == 0) return Obligatoire(RoutesCreationAudience.ChampDate);
        if (!DateTime.TryParseExact(dateTexte, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return IssueGeste.Refuser($"« {RoutesCreationAudience.ChampDate} » n'est pas une date : {dateTexte}.");
        var heure = Valeur(geste, RoutesCreationAudience.ChampHeure);
        if (heure.Length == 0) return Obligatoire(RoutesCreationAudience.ChampHeure);
        if (!Heure().IsMatch(heure)) return IssueGeste.Refuser($"« {RoutesCreationAudience.ChampHeure} » : une heure HH:MM ({heure}).");
        var type = Valeur(geste, RoutesCreationAudience.ChampType);
        if (type.Length == 0) return Obligatoire(RoutesCreationAudience.ChampType);

        string libelleType;
        bool chambreExigee;
        await using (var r = await geste.LireAsync("""
            SELECT Libelle, AParametrageChambre FROM pcol.TypeAudience
            WHERE Code = @t AND EstAudience = 1 AND EstActif = 1
            """, ct, new SqlParameter("@t", type)))
        {
            if (!await r.ReadAsync(ct))
                return IssueGeste.Refuser($"« {RoutesCreationAudience.ChampType} » : « {type} » n'est pas un type d'audience de la liste (TYPE_AUD_CAB).");
            libelleType = FormeLigne.Texte(r, "Libelle");
            chambreExigee = r["AParametrageChambre"] is true;
        }

        var chambre = Valeur(geste, RoutesCreationAudience.ChampChambre);
        var sectionExigee = false;
        string? libelleChambre = null;
        if (chambre.Length == 0)
        {
            if (chambreExigee) return Obligatoire(RoutesCreationAudience.ChampChambre);
        }
        else
        {
            await using var r = await geste.LireAsync("""
                SELECT Libelle, AParametrageSection FROM pcol.Chambre WHERE Code = @c AND EstActif = 1
                """, ct, new SqlParameter("@c", chambre));
            if (!await r.ReadAsync(ct))
                return IssueGeste.Refuser($"« {RoutesCreationAudience.ChampChambre} » : « {chambre} » n'est pas une chambre de la liste (CHAMBRE).");
            libelleChambre = FormeLigne.Texte(r, "Libelle");
            sectionExigee = r["AParametrageSection"] is true;
        }

        // Les sections de la chambre : leur code contient celui de la chambre (OPE_CREATION_AUDIENCE.cs:84-98).
        var section = Valeur(geste, RoutesCreationAudience.ChampSection);
        var sectionsDeLaChambre = chambre.Length == 0 ? 0 : await CompterAsync(geste,
            "SELECT COUNT(*) FROM pcol.Section WHERE EstActif = 1 AND CHARINDEX(@c, Code) > 0", ct,
            new SqlParameter("@c", chambre));
        if (section.Length == 0)
        {
            if (sectionExigee && sectionsDeLaChambre > 0) return Obligatoire(RoutesCreationAudience.ChampSection);
        }
        else if (chambre.Length == 0 || await CompterAsync(geste, """
                     SELECT COUNT(*) FROM pcol.Section WHERE Code = @s AND EstActif = 1 AND CHARINDEX(@c, Code) > 0
                     """, ct, new SqlParameter("@s", section), new SqlParameter("@c", chambre)) == 0)
            return IssueGeste.Refuser(chambre.Length == 0
                ? $"« {RoutesCreationAudience.ChampSection} » : une section se choisit dans celles de la chambre ; aucune chambre n'est choisie."
                : $"« {RoutesCreationAudience.ChampSection} » : « {section} » n'est pas une section de la chambre {chambre} (SECTION).");

        // Les types de classement admis : chacun dans TYPE_CLASSEMENT, la liste dans les 128 caractères de la colonne.
        var classements = Valeur(geste, RoutesCreationAudience.ChampClassements)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToArray();
        foreach (var c in classements)
            if (await CompterAsync(geste, "SELECT COUNT(*) FROM v2.TYPE_CLASSEMENT WHERE R_TYPECLASSE_VALEUR = @c AND R_TYPECLASSE_UTILISABLE_SAISIE = 1",
                    ct, new SqlParameter("@c", c)) == 0)
                return IssueGeste.Refuser($"{ClassementIntrouvable} ({c})");
        var admis = classements.Length == 0 ? null : string.Join(";", classements);
        if (admis is { Length: > 128 })
            return IssueGeste.Refuser($"« {RoutesCreationAudience.ChampClassements} » : {admis.Length} caractères, la colonne en porte 128 (TypesClassementAdmis).");

        var publique = Oui(Valeur(geste, RoutesCreationAudience.ChampPublique), parDefaut: true);
        var nonWeb = Oui(Valeur(geste, RoutesCreationAudience.ChampNonDisponibleWeb), parDefaut: false);
        if (publique is null || nonWeb is null)
            return IssueGeste.Refuser($"« {RoutesCreationAudience.ChampPublique} » et « {RoutesCreationAudience.ChampNonDisponibleWeb} » : oui ou non.");
        var s = new Saisie(date.Date, heure, type, chambre.Length == 0 ? null : chambre, section.Length == 0 ? null : section, admis,
                           publique.Value, nonWeb.Value);

        // Le doublon : AudienceCabinet.GetAudience(chambre, date, heure, section), une valeur vide = NULL (DBString, :881-905).
        if (await CompterAsync(geste, """
                SELECT COUNT(*) FROM pcol.Audience WITH (UPDLOCK, HOLDLOCK)
                WHERE EstAudience = 1 AND Id <> @moi AND ISNULL(Chambre, '') = @c AND DateAudience = @d AND ISNULL(Heure, '') = @h
                  AND ISNULL(Section, '') = @s
                """, ct, new SqlParameter("@c", chambre), new SqlParameter("@d", s.Date), new SqlParameter("@h", heure),
                new SqlParameter("@s", section), new SqlParameter("@moi", existante?.Id ?? 0)) > 0)
            return IssueGeste.Refuser(AudienceExistante);
        if (existante is not null) return await ModifierAsync(geste, existante, s, libelleType, ct);

        var id = await geste.InsererAsync("pcol.Audience", "Id", new Dictionary<string, object?>
        {
            ["EstAudience"] = true,
            ["TypeAudience"] = s.Type,
            ["TypesClassementAdmis"] = s.Classements,
            ["DateAudience"] = s.Date,
            ["Heure"] = s.Heure,
            ["NombreAppels"] = (short)0,
            ["ANumerosAppelAttribues"] = false,
            ["EstPublique"] = s.Publique,
            ["Chambre"] = s.Chambre,
            ["Section"] = s.Section,
            ["EtatAudience"] = "1",
            ["EtatCabinet"] = "1",
            ["EstDiffusee"] = false,
            ["EstNonDisponibleWeb"] = s.NonDisponibleWeb,
        }, ct);
        var (_, _, refusDemande) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus, "Création : " + await NomAsync(geste, s, ct), ct);
        if (refusDemande is not null) return IssueGeste.Refuser(refusDemande);
        var texteId = id.ToString(CultureInfo.InvariantCulture);
        var quoi = $"l'audience du {FormeLigne.Date(s.Date)} à {s.Heure}";
        return IssueGeste.Ecrit($"Audience créée : {libelleType} du {FormeLigne.Date(s.Date)} à {s.Heure}"
                                + (libelleChambre is null ? "." : $", {libelleChambre}."), [texteId],
            new TraceGeste("reglage", quoi, texteId, "a cree", null, s));
    }

    /// <summary>L'audience visée, telle que la base la porte.</summary>
    private sealed record AudienceExistee(int Id, Saisie Valeurs, int Appels);

    private static async Task<AudienceExistee?> ExistanteAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT a.DateAudience, a.Heure, a.TypeAudience, a.Chambre, a.Section, a.TypesClassementAdmis, a.EstPublique, a.EstNonDisponibleWeb,
                   (SELECT COUNT(*) FROM pcol.AppelAffaire AS x WHERE x.IdAudience = a.Id) AS Appels
            FROM pcol.Audience AS a WITH (UPDLOCK) WHERE a.Id = @id AND a.EstAudience = 1
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } v ? v : null;
        return new(id, new Saisie(FormeLigne.DateDe(r, "DateAudience") ?? DateTime.MinValue, T("Heure") ?? "", T("TypeAudience") ?? "", T("Chambre"), T("Section"), T("TypesClassementAdmis"),
            r["EstPublique"] is true, r["EstNonDisponibleWeb"] is true), Convert.ToInt32(r["Appels"], CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// MODIFIER (PROC_AUDIENCE ouvert sur l'audience, ModifierAudience, PROC_RECHERCHE_AUDCAB.cs:1025-1031) : la saisie et les contrôles de la création ; sans changement, rien
    /// n'est écrit (Audience.isChanged, PROC_AUDIENCE.cs:73). La demande « Modification (n°) : … ». Les invitations de calendrier sont éteintes au greffe (réglages
    /// INVITATION_MAIL_AUDIENCE_JUGE et _GREFFIER à 0 dans RIG_DEV) : aucune ne part.
    /// </summary>
    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, AudienceExistee avant, Saisie s, string libelleType, CancellationToken ct)
    {
        if (avant.Valeurs == s) return IssueGeste.Refuser("Rien n'a changé sur cette audience : rien n'est enregistré.");
        await geste.EcrireAsync("""
            UPDATE pcol.Audience SET TypeAudience = @t, TypesClassementAdmis = @k, DateAudience = @d, Heure = @h, EstPublique = @p, Chambre = @c, Section = @s, EstNonDisponibleWeb = @w
            WHERE Id = @id
            """, ct, new SqlParameter("@t", s.Type), new SqlParameter("@k", (object?)s.Classements ?? DBNull.Value), new SqlParameter("@d", s.Date), new SqlParameter("@h", s.Heure),
            new SqlParameter("@p", s.Publique), new SqlParameter("@c", (object?)s.Chambre ?? DBNull.Value), new SqlParameter("@s", (object?)s.Section ?? DBNull.Value),
            new SqlParameter("@w", s.NonDisponibleWeb), new SqlParameter("@id", avant.Id));
        var (_, _, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus, $"Modification ({avant.Id}) : {await NomAsync(geste, s, ct)}", ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var texteId = avant.Id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Audience modifiée : {libelleType} du {FormeLigne.Date(s.Date)} à {s.Heure}"
                                + (avant.Appels == 0 ? "." : $" ; {avant.Appels} affaire{(avant.Appels > 1 ? "s" : "")} au rôle la suivent."), [texteId],
            new TraceGeste("reglage", $"l'audience du {FormeLigne.Date(s.Date)} à {s.Heure}", texteId, "a modifie", avant.Valeurs, s));
    }

    /// <summary>
    /// SUPPRIMER (PROC_RECHERCHE_AUDCAB.cs:1058-1240) : jamais une audience qui a un appel d'affaire ou une composition (:1073-1103, au mot près) ; la ligne rangée aux audiences
    /// supprimées (AUDIENCE_CABINET_SUPPRIMEE, que « Audiences supprimées » montre : soc.LigneSupprimee), puis retirée ; la demande « Suppression (n°) : … » (:1217).
    /// </summary>
    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, AudienceExistee a, CancellationToken ct)
    {
        var compositions = await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.COMPOSITION')", ct) is null or DBNull ? 0
            : await CompterAsync(geste, "SELECT COUNT(*) FROM v2.COMPOSITION WHERE CMPST_ID_ADNC = @id", ct, new SqlParameter("@id", a.Id));
        if (a.Appels > 0 || compositions > 0)
            return IssueGeste.Refuser("Il est impossible de supprimer une audience rattachée à un ou plusieurs appels d'affaire ou compositions.");
        await geste.RangerSupprimeeAsync("pcol.Audience", a.Id, ct);
        await geste.EcrireAsync("DELETE FROM pcol.Audience WHERE Id = @id", ct, new SqlParameter("@id", a.Id));
        var (_, _, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus, $"Suppression ({a.Id}) : {await NomAsync(geste, a.Valeurs, ct)}", ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var texteId = a.Id.ToString(CultureInfo.InvariantCulture);
        var quoi = $"l'audience du {FormeLigne.Date(a.Valeurs.Date)} à {a.Valeurs.Heure}";
        return IssueGeste.Ecrit($"Audience supprimée : {quoi[2..]}. Elle reste visible dans « Audiences supprimées ».", [texteId],
            new TraceGeste("reglage", quoi, texteId, "a supprime", a.Valeurs, null));
    }

    /// <summary>GetInfosAudience (AudienceCabinet.cs:218) : « Audience du 26/05/2026 à 11:00 - Section audience interactive (INT.LU) », la chambre sans section.</summary>
    private static async Task<string> NomAsync(GesteEnCours geste, Saisie s, CancellationToken ct)
    {
        var (table, mot, code) = s.Section is { } section ? ("pcol.Section", "Section", section) : ("pcol.Chambre", "Chambre", s.Chambre);
        var debut = $"Audience du {FormeLigne.Date(s.Date)} à {s.Heure}";
        if (code is null) return debut;
        var libelle = await RelancesRsurv.Scalaire(geste, $"SELECT TOP (1) Libelle FROM {table} WHERE Code = @c", ct, new SqlParameter("@c", code)) as string;
        return $"{debut} - {mot} {libelle} ({code})";
    }

    private static IssueGeste Obligatoire(string champ) => IssueGeste.Refuser($"{ChampObligatoire} : {champ}.");

    private static string Valeur(GesteEnCours geste, string cle)
        => geste.Demande.Valeurs.TryGetValue(cle, out var v) ? v?.Trim() ?? "" : "";

    /// <summary>« oui » / « non » d'une case ; vide : <paramref name="parDefaut"/> ; autre chose : null.</summary>
    private static bool? Oui(string texte, bool parDefaut) => texte.ToLowerInvariant() switch
    {
        "" => parDefaut,
        "oui" or "true" or "1" => true,
        "non" or "false" or "0" => false,
        _ => null,
    };

    private static async Task<int> CompterAsync(GesteEnCours geste, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        await using var r = await geste.LireAsync(sql, ct, p);
        await r.ReadAsync(ct);
        return r.GetInt32(0);
    }

    [GeneratedRegex(@"^([01]\d|2[0-3]):[0-5]\d$")]
    private static partial Regex Heure();
}
