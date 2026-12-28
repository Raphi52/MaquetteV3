using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.DepotCorrigeV2;
using FC = RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

internal sealed class LecteurCorrectionDepotActes() : LecteurCorrectionDepot(Actes);

internal sealed class LecteurCorrectionDepotComptes() : LecteurCorrectionDepot(DepotCorrigeV2.Comptes);

/// <summary>
/// « Correction d'un dépôt d'actes » (PROC_XDAS) et « Correction d'un dépôt de comptes » (PROC_XDCA) : les depots a corriger et leur fiche. Ce qui se corrige : DepotCorrigeV2.cs ; ce
/// que la correction ecrit : EcrivainCorrectionDepot.cs. Lot 4 du plan-30d57fd7, 28/12/2026.
/// LISTE : RIG v2 ouvre sur un choix de dossier, puis d'action (E_ACTRC). La V3 montre les depots des quinze derniers jours ; tout autre se cherche. ETAT : « Corrigé » si une demande XDAS
/// ou XDCA validee porte sur son action. GROUPE : une piece du depot est deja a l'INPI (elle ne se retire plus), ou aucune.
/// </summary>
internal abstract class LecteurCorrectionDepot(Variante v) : IRechercheEcran, IFicheEcran, IChoixEcran
{
    public string Procedure => v.Procedure;

    internal const string CritereDepot = "N° de dépôt", CritereDossier = "Dossier ou dénomination", CritereDemande = "N° de la demande";
    public IReadOnlyCollection<string> Criteres { get; } = [CritereDepot, CritereDossier, CritereDemande];

    internal const string AucunEnvoi = "Pas encore à l'INPI", DejaPartie = "Des pièces sont à l'INPI";

    private const string Requete = """
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total
        FROM (
        SELECT p.Id, p.NumeroDepot, p.DateDepot, s.NumeroGestion, e.Denomination, e.Patronyme, e.Prenom, i.NumeroChrono, x.DateCloture, c.Corrige,
               (SELECT COUNT(*) FROM rcs.ActeDepose AS t WHERE t.IdDepot = p.Id) AS Actes,
               CASE WHEN EXISTS (SELECT 1 FROM rcs.ActeDepose AS t WHERE t.IdDepot = p.Id AND ISNULL(t.EtatInpi, '') NOT IN ('', '0', '1')) THEN 1 ELSE 0 END AS Partie
        FROM rcs.Depot AS p
        JOIN rcs.Action AS a ON a.IdDepot = p.Id
        LEFT JOIN rcs.Dossier AS s ON s.Id = a.IdDossier
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre
        LEFT JOIN rcs.Exercice AS x ON x.Id = p.IdExercice
        OUTER APPLY (SELECT MAX(d.ValideeLe) AS Corrige FROM rcs.DemandeLiee AS d WHERE d.IdAction = a.Id AND d.CodeFonction = @processus AND d.Etat = 'V') AS c
        WHERE p.CategorieDepot = @categorie AND /*filtre*/
        ) AS l
        ORDER BY l.DateDepot DESC, l.Id DESC
        """;

    private SqlParameter[] Fixes(int plafond) => [new("@plafond", plafond), new("@categorie", v.Categorie), new("@processus", v.Processus)];

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", "p.DateDepot >= DATEADD(DAY, -15, @aujourdhui)", StringComparison.Ordinal), Ligne, ct,
            [.. Fixes(plafond), new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = aujourdhui.Date }]);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        const string nom = "(e.Denomination LIKE {0} OR e.Patronyme LIKE {0})", demande = "a.Id IN (SELECT q.IdAction FROM rcs.DemandeLiee AS q WHERE q.NumeroDemande = {0})";
        var f = new FiltresRecherche();
        static string Colle(string t) => t.Replace(" ", "", StringComparison.Ordinal).Trim();
        static string Avec(string sql, string p) => string.Format(CultureInfo.InvariantCulture, sql, p);
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter($"{Avec(nom, "@texte")} OR p.NumeroDepot = @exact OR s.NumeroGestion = @exact OR s.Siren = @exact OR {Avec(demande, "@exact")}",
                ("@texte", FormeLigne.Contient(recherche.Texte)), ("@exact", Colle(recherche.Texte)));
        if (recherche.Critere(CritereDepot) is { } depot) f.Ajouter("p.NumeroDepot = @depot", ("@depot", Colle(depot)));
        if (recherche.Critere(CritereDossier) is { } dossier)
            f.Ajouter("s.NumeroGestion = @gestion OR s.Siren = @gestion OR " + Avec(nom, "@dossier"), ("@gestion", Colle(dossier)), ("@dossier", FormeLigne.Contient(dossier)));
        if (recherche.Critere(CritereDemande) is { } numero) f.Ajouter(Avec(demande, "@numero"), ("@numero", Colle(numero)));
        return f.Vide ? LireAsync(baseGreffe, aujourdhui, plafond, ct)
            : LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(Fixes(plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        string T(string c) => FormeLigne.Texte(r, c);
        var entreprise = T("Patronyme").Length > 0 ? $"{T("Patronyme")} {T("Prenom")}".Trim() : T("Denomination");
        var (corrige, cloture, actes) = (FormeLigne.DateDe(r, "Corrige"), FormeLigne.DateDe(r, "DateCloture"), Convert.ToInt32(r["Actes"], CultureInfo.InvariantCulture));
        return new LigneLue(entreprise.Length > 0 ? entreprise : $"Dépôt {T("NumeroDepot")}",
            FormeLigne.Joindre($"Dépôt {T("NumeroDepot")} du {FormeLigne.Date(FormeLigne.DateDe(r, "DateDepot"))}", cloture is null ? null : $"exercice clos le {FormeLigne.Date(cloture)}",
                T("NumeroGestion").Length > 0 ? $"dossier {FormeLigne.NumeroGestion(T("NumeroGestion"))}" : null, T("NumeroChrono").Length > 0 ? $"formalité {T("NumeroChrono")}" : null,
                actes == 1 ? "1 acte" : $"{actes} actes", corrige is null ? null : $"corrigé le {FormeLigne.Date(corrige)}"),
            Convert.ToInt32(r["Partie"], CultureInfo.InvariantCulture) == 1 ? DejaPartie : AucunEnvoi, corrige is null ? "AFaire" : "Validee", [])
        { Id = T("Id") };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || await DepotCorrigeV2.LireAsync(baseGreffe, null, v, n, ct) is not { } f) return null;
        SectionFiche Section(string titre) => new(titre, [.. v.Champs.Where(c => c.Section == titre && f.Tables.ContainsKey(c.Table)).Select(c => new ChampFiche(c.Libelle, FC.Forme(c.Genre, f.Valeur(c.Table, c.Colonne)))
            { Modifiable = !c.Lecture && !(c.Libelle == NonTransmis && f.CentreFormalites == "J") })]);
        static SectionFiche Grille(string titre, string champ, string valeur) => new(titre, [new ChampFiche(champ, valeur) { Modifiable = true }]);
        var actes = Grille(SectionActes, ListeActes, FC.Grille(f.Pieces, "Id", ColonnesActes));
        var sections = new List<SectionFiche>();
        if (v.Comptes)
        {
            sections.AddRange([Section(SectionAction), Section(SectionDepot)]);
            if (f.Tables.ContainsKey(TExercice)) sections.AddRange([Section(SectionExercice), Section(SectionChiffres)]);
            sections.Add(actes);
        }
        else sections.AddRange([Grille(FC.Evenements, FC.ListeEvenements, FC.Grille(f.Evenements, "Id", FC.ColonnesEvenements)), Section(SectionDepot), actes]);
        sections.Add(new SectionFiche(SectionImpressions, [.. v.Editions.Select(e => new ChampFiche(e.Champ, e.Imprime ? "oui" : "") { Modifiable = true }), new ChampFiche(Differer, "") { Modifiable = true }]));
        return new FicheEcran(Procedure, id, f.Designation.Length > 0 ? f.Designation : $"Dépôt {f.Numero}", [.. sections])
        {
            SectionsUtiles = v.Comptes ? [SectionExercice, SectionActes, SectionDepot] : [SectionActes, FC.Evenements, SectionDepot],
        };
    }

    /// <summary>Les codes des champs et des grilles, a leur libelle : l'agent choisit, comme dans une saisie du registre.</summary>
    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
    {
        Task<CodeAChoisir[]> Codes(string table) => InscritsDuDossier.CodesAsync(baseGreffe, $"SELECT Code, COALESCE(NULLIF(RTRIM(LibelleDeveloppe), ''), Libelle) FROM {table} WHERE EstActif = 1 ORDER BY 2", ct);
        return new ChoixEcran(null, new Dictionary<string, InscritAuDossier[]>(), new Dictionary<string, CodeAChoisir[]>
        {
            ["actes"] = await Codes("rcs.TypeActe"), ["formesPiece"] = await Codes("rcs.FormePiece"), ["naturesActe"] = await Codes("rcs.NatureActe"), ["evenements"] = await Codes("rcs.TypeEvenementRegistre"),
            ["typesExercice"] = await Codes("rcs.TypeExercice"), ["monnaies"] = await Codes("ref.Monnaie"),
        });
    }
}
