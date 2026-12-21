using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Reglages;

/// <summary>
/// LES DATES DE TRAVAIL ET DE FRAICHEUR DU GREFFE (TRA-017, lot 5 du plan-78e3a1ea) : les lire, dire celles qu'un traitement prend
/// aujourd'hui, et les modifier comme l'ecran « Dates de travail » de RIG v2. La table est ref.DateTravail de la base V3 du greffe
/// (DATE_TRAVAIL de RIG v2 importee par REF-001, Serveur/Import/ReglesReferentiels.cs) : la V3 la lit et l'ecrit a la meme place que
/// les fonctions qui s'en servent deja (CreationNonInscritCommandesWeb, LectureEntreprisesRequi, EcrivainMentionsEnMarge). Ecrite au
/// lot 5 du plan-78e3a1ea sur v2.DATE_TRAVAIL, portee ici au lot 29 quand main a rejoint origin (REF-001 y a deplace ces trois-la).
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_GESTDATE.
///   - LA LISTE : ETP_CATEGORIE.cs:18 -- DateTravail.GetAllDateTravailActive, « SELECT * FROM DATE_TRAVAIL WHERE DTTRV_ACTIF = 1 »
///     (Outils\DLL\RigMetier\Divers\DateTravail.cs:48). Une date inactive n'est ni montree ni modifiable (404).
///   - CE QU'UN TRAITEMENT EN LIT (<see cref="EnVigueurAsync"/>) : DateTravail.GetDateByCodeDateTravail (DateTravail.cs:63-80) -- le jour
///     par defaut, la date saisie si elle n'est pas automatique ; la fraicheur saisie si elle n'est pas automatique, sinon la date de
///     travail retenue. Une fraicheur vide et non automatique se lit 01/01/1800 (DBDateTime.ValeurNull, DBObject.cs:531) : reproduit.
///   - LE CONTROLE (OPE_DATE_TRAVAIL.DoVerifier, :78-102), pour WINS et DATW seulement (« FDDA 12660 : Interdire date superieure (juste
///     pour RCS et Endett) ») : une date de travail apres aujourd'hui est une ERREUR, rien n'est ecrit ; une date de fraicheur apres
///     aujourd'hui, un AVERTISSEMENT (la modification passe).
///   - LES CASES « automatique » (:429-442, :496-505) : cochee, la date de travail prend la date du jour et ne se saisit plus ; la
///     fraicheur automatique prend la date de travail, et la cocher alors qu'elle ne l'etait pas avertit « Attention, cette solution
///     comporte des risques (Délivrance d'un Néant à la date de travail). ».
///   - L'ENREGISTREMENT (DoSauve, :109-137) : l'ancienne date de travail est gardee si elle change (:112-114) ; les deux cases
///     s'ecrivent (:116-117) ; le nom de la demande dit chaque changement « ancien => nouveau » (:122-134, FT 18252) : la V3 en fait le
///     message de la modification et le met au journal des gestes (avant / apres), dans la transaction.
/// NON REPRIS (nommes dans transverse-reglages.md) : l'edition des commandes d'etat d'endettement en attente que la date de fraicheur
/// WINS rend diffusables (:140-149, :170-416) -- des documents, a faire par le moteur des editions ; la demande RIG v2 « GESTDATE » --
/// une trace, que le journal des gestes remplace ; le mail a la hotline sur un plantage (:153-158).
/// </summary>
public static class DatesTravail
{
    /// <summary>Le refus de RIG v2, au mot pres (OPE_DATE_TRAVAIL.cs:85).</summary>
    public const string DateFuture = "La date de travail ne peut pas être supérieure à la date du jour";

    /// <summary>L'avertissement de RIG v2, au mot pres (OPE_DATE_TRAVAIL.cs:95) : la modification passe quand meme.</summary>
    public const string FraicheurFuture = "Attention : Il est très dangereux que la date de fraîcheur soit supérieure à la date de travail.";

    /// <summary>L'avertissement de RIG v2 quand on coche la fraicheur automatique (OPE_DATE_TRAVAIL.cs:503).</summary>
    public const string FraicheurAutomatiqueRisquee = "Attention, cette solution comporte des risques (Délivrance d'un Néant à la date de travail).";

    /// <summary>La date d'une fraicheur vide que lit un traitement de RIG v2 (DBDateTime.ValeurNull, DBObject.cs:531).</summary>
    public static readonly DateTime FraicheurVideV2 = new(1800, 1, 1);

    public const string EtatAJour = "À jour", EtatACorriger = "Date à corriger", EtatFraicheurAVerifier = "Fraîcheur à vérifier";

    /// <summary>Les codes que RIG v2 controle (OPE_DATE_TRAVAIL.cs:80).</summary>
    public static bool Controlee(string code) => code is "WINS" or "DATW";

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Une ligne de ref.DateTravail.</summary>
    internal sealed record Ligne(string Code, string Libelle, DateTime Date, DateTime? Fraicheur, bool Auto, bool AutoFraicheur, DateTime? Ancienne, bool Actif);

    private const string Colonnes = """
        Code, ISNULL(Libelle, N''), DateTravail, DateFraicheur, EstAutomatique,
        EstAutomatiqueFraicheur, AncienneDateTravail, EstActif
        """;

    private static Ligne Lire(SqlDataReader r) => new(
        r.GetString(0), r.GetString(1), r.GetDateTime(2), r.IsDBNull(3) ? null : r.GetDateTime(3),
        r.GetBoolean(4), r.GetBoolean(5), r.IsDBNull(6) ? null : r.GetDateTime(6), r.GetBoolean(7));

    private static async Task<bool> TableAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'ref.DateTravail') IS NULL THEN 0 ELSE 1 END", cn, tx);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>Les dates de travail ACTIVES du greffe, par code (ETP_CATEGORIE.cs:18 ; la V2 n'a pas d'ORDER BY, la V3 fixe le code).
    /// Une base sans la table : aucune date.</summary>
    public static async Task<DateTravailGreffe[]> ListeAsync(SqlConnection cn, SqlTransaction? tx, DateTime aujourdhui, CancellationToken ct)
    {
        if (!await TableAsync(cn, tx, ct)) return [];
        await using var cmd = new SqlCommand($"SELECT {Colonnes} FROM ref.DateTravail WHERE EstActif = 1 ORDER BY Code", cn, tx);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var liste = new List<DateTravailGreffe>();
        while (await r.ReadAsync(ct)) liste.Add(Vue(Lire(r), aujourdhui.Date));
        return [.. liste];
    }

    /// <summary>
    /// La date de travail et la date de fraicheur qu'un traitement prend aujourd'hui pour le code <paramref name="code"/>, comme
    /// DateTravail.GetDateByCodeDateTravail (DateTravail.cs:63-80) : le jour pour les deux si le code est vide ou absent (actif ou non :
    /// la V2 ne filtre pas) ; sinon la date saisie, ou le jour si elle est automatique ; la fraicheur saisie, ou la date de travail retenue
    /// si elle est automatique (une fraicheur vide non automatique : 01/01/1800, <see cref="FraicheurVideV2"/>).
    /// </summary>
    public static async Task<(DateTime Travail, DateTime Fraicheur)> EnVigueurAsync(SqlConnection cn, SqlTransaction? tx, string? code,
                                                                                    DateTime aujourdhui, CancellationToken ct)
    {
        var jour = aujourdhui.Date;
        if (string.IsNullOrEmpty(code) || !await TableAsync(cn, tx, ct)) return (jour, jour);
        await using var cmd = new SqlCommand($"SELECT {Colonnes} FROM ref.DateTravail WHERE Code = @c", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@c", System.Data.SqlDbType.NVarChar, 10) { Value = code });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? EnVigueur(Lire(r), jour) : (jour, jour);
    }

    private static (DateTime Travail, DateTime Fraicheur) EnVigueur(Ligne l, DateTime jour)
    {
        var travail = l.Auto ? jour : l.Date;
        return (travail, l.AutoFraicheur ? travail : l.Fraicheur ?? FraicheurVideV2);
    }

    /// <summary>L'etat d'une date (DoVerifier, :78-102) : « Date à corriger » pour une date de travail future d'un code controle,
    /// « Fraîcheur à vérifier » pour sa fraicheur future, sinon « À jour ». La route et l'ecran « Dates de travail » le lisent ici.</summary>
    public static string EtatDe(string code, DateTime date, DateTime? fraicheur, DateTime jour)
        => Controlee(code) && date > jour.Date ? EtatACorriger : Controlee(code) && fraicheur > jour.Date ? EtatFraicheurAVerifier : EtatAJour;

    private static DateTravailGreffe Vue(Ligne l, DateTime jour)
    {
        var (travail, fraicheur) = EnVigueur(l, jour);
        return new DateTravailGreffe(l.Code, l.Libelle, l.Date, l.Fraicheur, l.Auto, l.AutoFraicheur, l.Ancienne, travail, fraicheur,
                                     Controlee(l.Code), EtatDe(l.Code, l.Date, l.Fraicheur, jour));
    }

    /// <summary>Ce que rend <see cref="ModifierAsync"/> : refusee (rien d'ecrit), absente, ou ecrite avec son avant et son apres.</summary>
    internal sealed record Issue(bool Absente, bool Fait, string Message, string? Avertissement, DateTravailGreffe? Avant, DateTravailGreffe? Apres);

    /// <summary>La relecture d'une date sous verrou, avant de la modifier (un SELECT seul : l'ecran la passe a GesteEnCours.LireAsync).</summary>
    internal const string LectureVerrouillee = $"SELECT {Colonnes} FROM ref.DateTravail WITH (UPDLOCK) WHERE Code = @c";

    /// <summary>L'ecriture d'une date modifiee (DoSauve, :109-117), ses parametres par <see cref="ParametresEcriture"/>.</summary>
    internal const string Ecriture = """
        UPDATE ref.DateTravail SET DateTravail = @date, DateFraicheur = @fraicheur, EstAutomatique = @auto,
            EstAutomatiqueFraicheur = @autoFraicheur, AncienneDateTravail = @ancienne
        WHERE Code = @code
        """;

    internal static SqlParameter ParametreCode(string code) => new("@c", System.Data.SqlDbType.NVarChar, 10) { Value = code };

    internal static SqlParameter[] ParametresEcriture(Ligne l) =>
    [
        new("@date", System.Data.SqlDbType.DateTime2) { Value = l.Date },
        new("@fraicheur", System.Data.SqlDbType.DateTime2) { Value = (object?)l.Fraicheur ?? DBNull.Value },
        new("@auto", System.Data.SqlDbType.Bit) { Value = l.Auto },
        new("@autoFraicheur", System.Data.SqlDbType.Bit) { Value = l.AutoFraicheur },
        new("@ancienne", System.Data.SqlDbType.DateTime2) { Value = (object?)l.Ancienne ?? DBNull.Value },
        new("@code", System.Data.SqlDbType.NVarChar, 10) { Value = l.Code },
    ];

    /// <summary>Une ligne relue par <see cref="LectureVerrouillee"/>.</summary>
    internal static Ligne LigneLue(SqlDataReader r) => Lire(r);

    /// <summary>Le refus d'une date absente ou inactive (GetAllDateTravailActive : RIG v2 ne la montre pas).</summary>
    internal static string Introuvable(string code) => $"Date de travail introuvable dans la base du greffe ({code}).";

    /// <summary>
    /// Ce que devient la date <paramref name="avant"/> sous la saisie <paramref name="saisie"/>, sans rien ecrire : un refus de RIG v2
    /// (<see cref="Decision.Refus"/>), ou la ligne a ecrire, le nom de la demande et l'avertissement non bloquant. LA regle de
    /// modification, une seule fois : la route PUT (<see cref="ModifierAsync"/>) et l'ecran « Dates de travail »
    /// (EcrivainDatesTravail.cs) la jouent toutes deux.
    /// </summary>
    internal static Decision Decider(Ligne avant, SaisieDateTravail saisie, DateTime maintenant)
    {
        var jour = maintenant.Date;
        static Decision Refus(string motif) => new(motif, null, motif, null);

        // Les cases : cochee, la date de travail prend le jour (:437) et ne se saisit plus ; la fraicheur automatique prend la date de
        // travail (:430, :501) et ne se saisit plus.
        var auto = saisie.Automatique ?? avant.Auto;
        var autoFraicheur = saisie.FraicheurAutomatique ?? avant.AutoFraicheur;
        var date = avant.Date;
        if (saisie.DateTravail is { } d)
        {
            if (auto) return Refus("La date de travail automatique ne se saisit pas : elle vaut la date du jour (RIG v2 la montre en lecture seule).");
            if (d.Trim().Length == 0) return Refus("« Date de travail » est obligatoire.");
            if (CriteresConsultation.Date(d) is not { } lu) return Refus($"« Date de travail » : une date (jj/mm/aaaa) ({d.Trim()}).");
            date = lu;
        }
        if (auto && !avant.Auto) date = jour;
        var fraicheur = avant.Fraicheur;
        if (saisie.DateFraicheur is { } f)
        {
            if (autoFraicheur) return Refus("La date de fraîcheur automatique ne se saisit pas : elle suit la date de travail (RIG v2 la montre en lecture seule).");
            if (f.Trim().Length == 0) fraicheur = null;
            else if (CriteresConsultation.Date(f) is { } lu) fraicheur = lu;
            else return Refus($"« Date de fraîcheur » : une date (jj/mm/aaaa) ({f.Trim()}).");
        }
        if (autoFraicheur && (!avant.AutoFraicheur || date != avant.Date)) fraicheur = date;

        var apres = avant with { Date = date, Fraicheur = fraicheur, Auto = auto, AutoFraicheur = autoFraicheur };
        // DoSauve (:112-114) : l'ancienne date de travail, si elle change.
        if (apres.Date != avant.Date) apres = apres with { Ancienne = avant.Date };
        if (apres == avant) return Refus("Rien à enregistrer : aucune valeur ne change.");

        // DoVerifier (:78-102) : WINS et DATW seulement ; l'erreur arrete tout, l'avertissement laisse passer.
        var avertissements = new List<string>();
        if (Controlee(avant.Code))
        {
            if (apres.Date > jour) return Refus(DateFuture);
            if (apres.Fraicheur > jour) avertissements.Add(FraicheurFuture);
        }
        if (apres.AutoFraicheur && !avant.AutoFraicheur) avertissements.Add(FraicheurAutomatiqueRisquee);
        return new Decision(null, apres, NomDeLaDemande(avant, apres), avertissements.Count == 0 ? null : string.Join(" ", avertissements));
    }

    /// <summary>Ce que <see cref="Decider"/> rend : <see cref="Refus"/> (rien a ecrire), ou <see cref="Apres"/>, la ligne a ecrire, avec le
    /// nom de la demande de RIG v2 (<see cref="Message"/>) et l'avertissement qui laisse passer.</summary>
    internal sealed record Decision(string? Refus, Ligne? Apres, string Message, string? Avertissement);

    /// <summary>
    /// Modifie la date de travail <paramref name="code"/> dans <paramref name="tx"/> ; l'appelant a juge le droit (GESTDATE), ecrit le
    /// journal et valide. Un refus n'ecrit rien.
    /// </summary>
    internal static async Task<Issue> ModifierAsync(SqlConnection cn, SqlTransaction tx, string code, SaisieDateTravail saisie, DateTime maintenant,
                                                    CancellationToken ct)
    {
        Ligne? lue = null;
        if (await TableAsync(cn, tx, ct))
        {
            await using var cmd = new SqlCommand(LectureVerrouillee, cn, tx);
            cmd.Parameters.Add(ParametreCode(code));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) lue = Lire(r);
        }
        if (lue is not { Actif: true } avant) return new Issue(true, false, Introuvable(code), null, null, null);
        var decision = Decider(avant, saisie, maintenant);
        if (decision.Apres is not { } apres) return new Issue(false, false, decision.Message, null, null, null);
        await using (var cmd = new SqlCommand(Ecriture, cn, tx))
        {
            cmd.Parameters.AddRange(ParametresEcriture(apres));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return new Issue(false, true, decision.Message, decision.Avertissement, Vue(avant, maintenant.Date), Vue(apres, maintenant.Date));
    }

    /// <summary>Le nom de la demande de RIG v2 (DoSauve, :122-137) : « Mise à jour LIBELLE : » puis chaque changement « ancien => nouveau ; »,
    /// le tout sans l'espace final. Une fraicheur vide s'ecrit « vide » (RIG v2 ecrivait 01/01/1800, sa date nulle).</summary>
    private static string NomDeLaDemande(Ligne avant, Ligne apres)
    {
        static string D(DateTime? d) => d?.ToString("dd/MM/yyyy", Fr) ?? "vide";
        var nom = $"Mise à jour {avant.Libelle} : ";
        if (apres.Date != avant.Date) nom += $"Date travail {D(avant.Date)} => {D(apres.Date)}; ";
        if (apres.Fraicheur != avant.Fraicheur) nom += $"Date fraicheur {D(avant.Fraicheur)} => {D(apres.Fraicheur)}; ";
        if (apres.Auto != avant.Auto) nom += $"Date de travail automatique {(avant.Auto ? 1 : 0)} => {(apres.Auto ? 1 : 0)}; ";
        if (apres.AutoFraicheur != avant.AutoFraicheur)
            nom += $"Date de fraicheur automatique {(avant.AutoFraicheur ? 1 : 0)} => {(apres.AutoFraicheur ? 1 : 0)}; ";
        return nom.Trim();
    }
}
