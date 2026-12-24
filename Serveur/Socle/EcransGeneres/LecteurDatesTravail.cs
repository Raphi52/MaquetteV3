using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Reglages;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Dates de travail » (PROC_GESTDATE) : les dates de travail ACTIVES du greffe, table DATE_TRAVAIL de RIG v2, ref.DateTravail de la V3
/// (REF-001, la table que les traitements lisent : DatesTravail.cs). Mode d'emploi : LecteurEcran.cs.
/// Plan « RIG v3 100 % fonctionnel », lot 14, 27/11/2026. Modifier : EcrivainDatesTravail.cs (la V2 n'ajoute ni ne supprime de date).
/// Retire de la V3 le 03/12/2026 (4beff5fb), REMIS au lot 5 du plan-78e3a1ea (TRA-017, 20/12/2026) depuis 4beff5fb^ : la story exige une
/// date de travail changee a l'ecran. Ses regles (etat, controle, modification) sont celles de Serveur/Socle/Reglages/DatesTravail.cs.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_GESTDATE.
///   - LA LISTE : ETP_CATEGORIE.DoChargerDonnees (l. 10-12) -- DateTravail.GetAllDateTravailActive, « SELECT * FROM DATE_TRAVAIL WHERE
///     DTTRV_ACTIF = 1 » (Outils\DLL\RigMetier\Divers\DateTravail.cs:48) ; chaque date a son bloc, titre « code - libelle »
///     (OPE_DATE_TRAVAIL.LinkDonnees, l. 40), la date de travail, la date de fraicheur et leurs deux cases « automatique » (l. 41-44).
///   - LES GROUPES : « RCS et endettement » -- les codes WINS et DATW, les seuls que la V2 controle (« FDDA 12660 : Interdire date
///     superieure (juste pour RCS et Endett pour l'instant) », OPE_DATE_TRAVAIL.DoVerifier, l. 49-50) ; « Autres dates ».
///   - L'ETAT, la regle de DoVerifier (l. 50-70) sur la date du jour (le parametre aujourdhui) : WINS ou DATW dont la date de travail
///     depasse aujourd'hui -> AFaire « Date à corriger » (l'erreur bloquante de la V2) ; WINS ou DATW dont la date de fraicheur depasse
///     aujourd'hui -> EnCours « Fraîcheur à vérifier » (l'avertissement « très dangereux ») ; sinon Validee « À jour ».
///   - ORDRE : par code (la V2 garde l'ordre de la requete, sans ORDER BY : la V3 fixe le code pour un ordre stable).
/// VALEURS : dans l'ordre des Colonnes (Code, Libellé, Date de travail, Date de fraîcheur, Date de travail automatique, Date de fraîcheur
/// automatique, Ancienne date de travail).
/// </summary>
internal sealed class LecteurDatesTravail : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_GESTDATE";

    internal const string Controlees = "RCS et endettement", Autres = "Autres dates";
    internal const string ColCode = "Code", ColLibelle = "Libellé", ColDate = "Date de travail", ColFraicheur = "Date de fraîcheur",
                          ColAuto = "Date de travail automatique", ColAutoFraicheur = "Date de fraîcheur automatique",
                          ColAncienne = "Ancienne date de travail";

    public IReadOnlyCollection<string> Criteres { get; } = [ColCode, ColLibelle];

    /// <summary>Les codes que la V2 controle (OPE_DATE_TRAVAIL.cs:50) : la regle de DatesTravail.Controlee.</summary>
    internal static bool Controlee(string code) => DatesTravail.Controlee(code);

    private const string Requete = """
        SELECT TOP (@plafond) d.Code, d.Libelle, d.DateTravail, d.DateFraicheur, d.EstAutomatique,
               d.EstAutomatiqueFraicheur, d.AncienneDateTravail, COUNT(*) OVER () AS Total
        FROM ref.DateTravail AS d
        WHERE d.EstActif = 1 /*filtres*/
        ORDER BY d.Code
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => Lire(baseGreffe, new FiltresRecherche(), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("d.Code LIKE @texte OR d.Libelle LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Critere(ColCode) is { } code) f.Ajouter("d.Code LIKE @code", ("@code", FormeLigne.Contient(code)));
        if (recherche.Critere(ColLibelle) is { } libelle) f.Ajouter("d.Libelle LIKE @libelle", ("@libelle", FormeLigne.Contient(libelle)));
        return Lire(baseGreffe, f, aujourdhui, plafond, ct);
    }

    private static Task<LignesLues> Lire(SqlConnection baseGreffe, FiltresRecherche f, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtres*/", f.EnSuite, StringComparison.Ordinal), r => Ligne(r, aujourdhui.Date), ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));

    private static LigneLue Ligne(SqlDataReader r, DateTime aujourdhui)
    {
        var code = FormeLigne.Texte(r, "Code");
        var libelle = FormeLigne.Texte(r, "Libelle");
        var date = FormeLigne.DateDe(r, "DateTravail");
        var fraicheur = FormeLigne.DateDe(r, "DateFraicheur");
        var auto = Convert.ToBoolean(r["EstAutomatique"], CultureInfo.InvariantCulture);
        var autoFraicheur = Convert.ToBoolean(r["EstAutomatiqueFraicheur"], CultureInfo.InvariantCulture);
        var controlee = Controlee(code);
        // La regle d'etat de la route des dates de travail (DatesTravail.EtatDe), dans les codes d'etat de l'ecran.
        var etat = DatesTravail.EtatDe(code, date ?? DateTime.MinValue, fraicheur, aujourdhui) switch
        {
            DatesTravail.EtatACorriger => "AFaire",
            DatesTravail.EtatFraicheurAVerifier => "EnCours",
            _ => "Validee",
        };
        var precisions = FormeLigne.Joindre($"code {code}", $"travail {FormeLigne.Date(date)}",
            fraicheur is null ? "fraîcheur non renseignée" : $"fraîcheur {FormeLigne.Date(fraicheur)}", auto ? "automatique" : null);
        return new LigneLue(libelle.Length > 0 ? libelle : code, precisions, controlee ? Controlees : Autres, etat, [])
        {
            Id = code,
            Valeurs = [code, libelle, FormeLigne.DateFiche(date), FormeLigne.DateFiche(fraicheur), FormeLigne.Case(auto), FormeLigne.Case(autoFraicheur),
                       FormeLigne.DateFiche(FormeLigne.DateDe(r, "AncienneDateTravail"))],
        };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT Code, Libelle, DateTravail, DateFraicheur, EstAutomatique, EstAutomatiqueFraicheur, AncienneDateTravail
            FROM ref.DateTravail WHERE Code = @id AND EstActif = 1
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        static ChampFiche M(string libelle, string valeur) => new(libelle, valeur) { Modifiable = true };
        var code = FormeLigne.Texte(r, "Code");
        var libelle = FormeLigne.Texte(r, "Libelle");
        // « Voulez-vous activer l'édition des commandes d'état d'endettement ? » : cochee d'emblee (CbEditCommande, OPE_DATE_TRAVAIL.cs:36-37).
        return new FicheEcran(Procedure, id, $"{code} - {libelle}",
        [
            new("Date de travail", [new ChampFiche(ColCode, code), new ChampFiche(ColLibelle, libelle),
                                    M(ColDate, FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateTravail"))),
                                    M(ColAuto, FormeLigne.Case(Convert.ToBoolean(r["EstAutomatique"], CultureInfo.InvariantCulture))),
                                    new ChampFiche(ColAncienne, FormeLigne.DateFiche(FormeLigne.DateDe(r, "AncienneDateTravail")))]),
            new("Date de fraîcheur", [M(ColFraicheur, FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateFraicheur"))),
                                      M(ColAutoFraicheur, FormeLigne.Case(Convert.ToBoolean(r["EstAutomatiqueFraicheur"], CultureInfo.InvariantCulture))),
                                      M(EtatsEndettementLiberes.Champ, FormeLigne.Case(code == EcrivainDatesTravail.CodeEndettement))]),
        ]);
    }
}
