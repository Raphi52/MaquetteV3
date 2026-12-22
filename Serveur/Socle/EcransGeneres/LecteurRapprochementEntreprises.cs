using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Entreprises;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Rapprocher des entreprises » (PROC_RCS_RAPP, forme Operation ; TRA-015, lot 10 du plan-78e3a1ea) : les DOSSIERS du registre dont
/// l'entreprise est à rapprocher, à dissocier ou à corriger. Mode d'emploi des lecteurs : LecteurEcran.cs ; les gestes :
/// EcrivainRapprochementEntreprises.cs ; les règles : Serveur/Socle/Entreprises/GestesEntreprises.cs.
///
/// SOURCE (ancien RIG) : les processus VB6 RCS_RAPP, RCS_DISS et XENTREP se lancent sur un dossier choisi par la recherche de
/// l'entreprise (ULT 1RC_ENDSNI « Recherche entreprise dossier et ni ») ; aucun écran de RIG v2 ne liste les doublons. La liste
/// d'ouverture de la V3 montre donc ce que ces processus servent à traiter, lu dans la base V3 du greffe. Depuis RCS-004 (lot 39), une
/// entreprise est une PERSONNE (rcs.Personne) vue sous son identité courante (rcs.Identite, EstCourante = 1 ; LectureEntreprises.Courantes),
/// et un dossier (rec.DossierRcs) vise l'une de ses identités :
///   - les dossiers d'une entreprise qui partage son SIREN (9 caractères : celui de la personne, sinon celui qui est écrit) avec une autre
///     PERSONNE : un DOUBLON, à rapprocher. L'import réunit déjà les fiches de même SIREN valide ET de même nom ou de même naissance
///     (personnes.md § 3) ; restent les noms différents sous un même SIREN, et les SIREN faux -- les « SIREN à regarder » de l'import ;
///   - les dossiers d'une entreprise qui en a plusieurs, toutes ses identités comprises : DISSOCIABLE (ULT_G0DISS.cls : au moins deux
///     dossiers ; les non-inscrits, que l'écran ne liste pas, comptent aussi dans la règle du geste).
/// LA RECHERCHE (IRechercheEcran) cherche dans TOUT le registre, comme la recherche de RIG v2 : chaque mot dans la dénomination, le nom,
/// le prénom, le sigle, le SIREN ou le numéro de gestion d'un dossier de l'entreprise (LectureEntreprises.RechercherAsync, même règle) --
/// pour corriger une entreprise qui n'a pas de doublon, ou trouver le dossier de destination. Les deux critères du descripteur cherchent
/// à l'égalité, blancs retirés : le SIREN de l'entreprise, le numéro de gestion d'un de ses dossiers. Écart à la règle « la recherche
/// s'ajoute aux filtres de la liste » (LecteurEcran.cs, point 7) : RIG v2 n'a pas de liste, seulement sa recherche.
///
/// UNE LIGNE = un dossier (son Id : rec.DossierRcs.Id, que les gestes visent) ; nom = la dénomination courante de son entreprise ; précisions =
/// son numéro de gestion, radié ou non, le SIREN, le nombre d'entreprises à ce SIREN et de dossiers de l'entreprise.
/// GROUPES : « Personnes physiques » pour un dossier A1 ou A2 (ULT_RAPP_VERIF.cls), « Personnes morales » sinon.
/// REGLE D'ETAT (le nombre de dossiers de l'entreprise, ce que la dissociation exige) :
///   un seul dossier               -> AFaire « Un seul dossier » (à rapprocher d'un doublon, ou à corriger) ;
///   deux dossiers ou plus         -> EnCours « Plusieurs dossiers » (dissociable).
/// « Rapprochée » (Validee) n'a pas de ligne : l'entreprise rapprochée est supprimée. Ordre : les doublons d'abord, par SIREN, puis la
/// dénomination, la personne et le numéro de gestion.
/// LA FICHE (IFicheEcran) : l'entreprise du dossier (LectureEntreprises.FicheAsync) -- son identité, ses dossiers, ce qui la cite --,
/// dans la section « Ce que porte l'entreprise » du descripteur, en sous-listes lues.
/// </summary>
internal sealed class LecteurRapprochementEntreprises : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_RCS_RAPP";

    /// <summary>Les groupes et la section de fiche du descripteur, au mot près.</summary>
    internal const string PersonnesMorales = "Personnes morales", PersonnesPhysiques = "Personnes physiques", SectionFiche = "Ce que porte l'entreprise";

    /// <summary>Les critères du descripteur, au mot près : le SIREN de l'entreprise, le numéro de gestion d'un de ses dossiers (blancs retirés).</summary>
    internal const string CritereSiren = "SIREN", CritereGestion = "Numéro de gestion";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereSiren, CritereGestion];

    /// <summary>La requête ; « /*filtre*/ » reçoit la liste d'ouverture (doublons, plusieurs dossiers) ou la recherche.</summary>
    private static readonly string Requete = $"""
        WITH entreprises AS ({LectureEntreprises.Courantes}),
        doublons AS (
            SELECT Siren, COUNT(*) AS Entreprises FROM entreprises WHERE LEN(Siren) = 9 GROUP BY Siren HAVING COUNT(*) > 1),
        dossiers AS (
            SELECT i.IdPersonne, COUNT(*) AS Dossiers FROM rec.DossierRcs AS g JOIN rcs.Identite AS i ON i.Id = g.IdEntreprise GROUP BY i.IdPersonne)
        SELECT TOP (@plafond) d.Id, d.NumeroGestion, d.TypeRcs, d.EtatDossier, e.Id AS IdEntreprise, e.Denomination, e.Siren,
               n.Dossiers, ISNULL(s.Entreprises, 1) AS Entreprises, COUNT(*) OVER () AS Total
        FROM rec.DossierRcs AS d
        JOIN rcs.Identite AS v ON v.Id = d.IdEntreprise
        JOIN entreprises AS e ON e.IdPersonne = v.IdPersonne
        JOIN dossiers AS n ON n.IdPersonne = e.IdPersonne
        LEFT JOIN doublons AS s ON s.Siren = e.Siren
        WHERE /*filtre*/
        ORDER BY CASE WHEN s.Entreprises IS NULL THEN 1 ELSE 0 END, ISNULL(e.Siren, N''), e.Denomination, e.IdPersonne, d.NumeroGestion, d.Id
        """;

    private const string Ouverture = "(n.Dossiers > 1 OR s.Entreprises IS NOT NULL)";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", Ouverture, StringComparison.Ordinal), Ligne, ct,
                                  new SqlParameter("@plafond", plafond));

    /// <summary>La recherche dans tout le registre (en tête du fichier) ; sans texte ni critère, la liste d'ouverture.</summary>
    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var mots = (recherche.Texte ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(6).ToArray();
        var siren = recherche.Critere(CritereSiren)?.Replace(" ", "", StringComparison.Ordinal);
        var gestion = recherche.Critere(CritereGestion)?.Replace(" ", "", StringComparison.Ordinal);
        if (mots.Length == 0 && siren is null && gestion is null) return LireAsync(baseGreffe, aujourdhui, plafond, ct);
        // LectureEntreprises.RechercherAsync : chaque mot dans la dénomination, le nom, le prénom, le sigle, le SIREN ou un numéro de gestion.
        var filtres = mots.Select((_, i) => $"""
            (e.Denomination LIKE @m{i} OR e.Patronyme LIKE @m{i} OR e.Prenom LIKE @m{i} OR e.Sigle LIKE @m{i} OR e.Siren LIKE @m{i}
             OR EXISTS (SELECT 1 FROM rec.DossierRcs AS g WHERE {LectureEntreprises.DossierDe("e", "g")} AND g.NumeroGestion LIKE @m{i}))
            """).ToList();
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        parametres.AddRange(mots.Select((m, i) => new SqlParameter($"@m{i}", FormeLigne.Contient(m))));
        if (siren is not null)
        {
            filtres.Add("e.Siren = @siren");
            parametres.Add(new SqlParameter("@siren", siren));
        }
        if (gestion is not null)
        {
            filtres.Add($"EXISTS (SELECT 1 FROM rec.DossierRcs AS g WHERE {LectureEntreprises.DossierDe("e", "g")} AND REPLACE(g.NumeroGestion, ' ', '') = @gestion)");
            parametres.Add(new SqlParameter("@gestion", gestion));
        }
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", string.Join(" AND ", filtres), StringComparison.Ordinal), Ligne, ct,
                                      [.. parametres]);
    }

    /// <summary>La fiche du dossier <paramref name="id"/> : l'entreprise qu'il porte, sous son identité courante (en tête du fichier) ; null sans
    /// dossier ou sans entreprise.</summary>
    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var dossier)) return null;
        if (await LectureEntreprises.DossierAsync(baseGreffe, null, dossier, ct) is not { IdEntreprise: { } idEntreprise }) return null;
        if (await LectureEntreprises.FicheAsync(baseGreffe, null, idEntreprise, ct) is not { } f) return null;
        var c = f.Citations;
        return new FicheEcran(Procedure, id, f.Denomination,
        [
            new SectionFiche(SectionFiche,
            [
                new ChampFiche("Identité", "")
                {
                    Colonnes = ["Entreprise", "Civilité", "Dénomination", "Nom", "Prénom", "Nom d'usage", "Sigle", "SIREN", "Forme juridique", "Code NAF"],
                    Lignes = [[f.Id.ToString(CultureInfo.InvariantCulture), f.Civilite, f.Denomination, f.Patronyme ?? "", f.Prenom ?? "", f.NomUsage ?? "",
                               f.Sigle ?? "", FormeLigne.Siren(f.Siren), f.FormeJuridique ?? "", f.CodeNaf ?? ""]],
                },
                new ChampFiche("Dossiers", "")
                {
                    Colonnes = ["Numéro de gestion", "Type", "État", "Radié"],
                    Lignes = [.. f.Dossiers.Select(x => new[] { FormeLigne.NumeroGestion(x.NumeroGestion), x.TypeRcs ?? "", x.Etat ?? "", x.Radie ? "oui" : "" })],
                },
                new ChampFiche("Ce qui la cite", "")
                {
                    Colonnes = ["Procédures collectives", "Préventions", "Parties", "Débiteurs d'inscriptions", "Non-inscrits", "Dissociable"],
                    Lignes = [[Nombre(c.ProceduresCollectives), Nombre(c.Preventions), Nombre(c.Parties), Nombre(c.DebiteursInscriptions),
                               Nombre(c.NonInscrits), f.Dissociable ? "oui" : "non"]],
                },
            ]),
        ]);
    }

    private static string Nombre(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static LigneLue Ligne(SqlDataReader r)
    {
        var type = FormeLigne.Texte(r, "TypeRcs");
        var radie = FormeLigne.Texte(r, "EtatDossier") == LectureEntreprises.EtatRadie;
        var dossiers = Convert.ToInt32(r["Dossiers"], CultureInfo.InvariantCulture);
        var entreprises = Convert.ToInt32(r["Entreprises"], CultureInfo.InvariantCulture);
        var siren = FormeLigne.Siren(FormeLigne.Texte(r, "Siren"));
        var precisions = FormeLigne.Joindre($"Dossier {FormeLigne.NumeroGestion(FormeLigne.Texte(r, "NumeroGestion"))}",
                                            radie ? "radié" : null,
                                            siren.Length > 0 ? $"SIREN {siren}" : null,
                                            entreprises > 1 ? $"{entreprises} entreprises à ce SIREN" : null,
                                            dossiers > 1 ? $"{dossiers} dossiers dans l'entreprise" : null);
        var groupe = LectureEntreprises.EstPersonnePhysique(type) ? PersonnesPhysiques : PersonnesMorales;
        return new LigneLue(FormeLigne.Texte(r, "Denomination"), precisions, groupe, Etat(dossiers), []) { Id = FormeLigne.Texte(r, "Id") };
    }

    /// <summary>La règle d'état (en tête du fichier).</summary>
    internal static string Etat(int dossiers) => dossiers > 1 ? "EnCours" : "AFaire";
}
