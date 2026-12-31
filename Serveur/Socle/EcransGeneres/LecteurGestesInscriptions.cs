using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.EcrivainInscriptionsEndettement;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES LISTES ET LES FICHES de « Supprimer une inscription », « Transférer des inscriptions » et « Renouveler le privilège du Trésor » (PROC_XXINS, PROC_TRA_INS, PROC_RENTP).
/// Plan-502d009e, lot 5, 30/12/2026. Écrans : Pont/EcransGeneres/GestesInscriptions.cs.
///
/// La recherche porte sur les INSCRIPTIONS elles-mêmes (celle de LecteurInscriptionsExistantes, et le numéro de gestion du débiteur en plus). La fiche dit l'inscription en entier, ses codes par leur
/// libellé, et seulement les listes et les colonnes qu'elle a.
/// </summary>
internal abstract class LecteurGestesInscriptions(string procedure) : IRechercheEcran, IFicheEcran
{
    public string Procedure { get; } = procedure;

    internal const string Groupe = "Inscriptions", CritereGestion = "Numéro de gestion";

    public IReadOnlyCollection<string> Criteres { get; } =
        [ListeInscriptions.CritereNumero, ListeInscriptions.CritereDebiteur, ListeInscriptions.CritereSiren, CritereGestion, ListeInscriptions.CritereCreancier];

    /// <summary>Ce que la ligne désigne : l'inscription, ou un de ses débiteurs.</summary>
    private protected virtual string Cle => "CONCAT('I', i.Id)";
    private protected virtual string Source => $"rcs.Surete AS i OUTER APPLY (SELECT TOP (1) * FROM {SuretesRcs.Parties} AS x WHERE x.IdSurete = i.Id AND x.Qualite = N'{SuretesRcs.Debiteur}' ORDER BY x.Ordre, x.Id) AS b";
    /// <summary>Ce que l'écran propose, toute recherche comprise ; vide : toutes.</summary>
    private protected virtual string Filtre => "";
    private protected virtual bool AvecType => true;

    /// <summary>La date de travail des inscriptions (WINS), sinon le jour : la péremption s'y compare.</summary>
    internal const string Travail = "ISNULL((SELECT TOP (1) CAST(DateTravail AS date) FROM ref.DateTravail WHERE Code = 'WINS' AND EstActif = 1), CAST(@jour AS date))";

    internal const string NomPartie = "COALESCE(NULLIF({0}.Denomination, ''), NULLIF({0}.Designation, ''), LTRIM(RTRIM(CONCAT({0}.Patronyme, ' ', {0}.Prenoms))))";
    /// <summary>L'entreprise à qui le débiteur {0} est rattaché quand ce n'est plus celle qu'il nomme (« Transférer des inscriptions » ne change pas ce qui est écrit) : son nom et son SIREN courants.</summary>
    private const string Rattachee = """
        OUTER APPLY (SELECT TOP (1) ISNULL(NULLIF(x.Denomination, ''), LTRIM(RTRIM(CONCAT(x.Patronyme, ' ', x.Prenom)))) AS Nom, ISNULL(p.Siren, x.SirenDeclare) AS Siren
                     FROM rcs.Personne AS p JOIN rcs.Identite AS x ON x.IdPersonne = p.Id AND x.EstCourante = 1 WHERE p.Id = {0}.IdPersonne AND ISNULL(p.Siren, x.SirenDeclare) <> {0}.Siren) AS h
        """;
    private static string Titulaire(SqlDataReader r) => FormeLigne.Texte(r, "NomTitulaire") is { Length: > 0 } nom ? $"{nom}, SIREN {FormeLigne.Siren(FormeLigne.Texte(r, "SirenTitulaire"))}" : "";

    private static string Nom(string alias) => string.Format(CultureInfo.InvariantCulture, NomPartie, alias);

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) 
        => ListerAsync(baseGreffe, [Ouverture], [], aujourdhui, plafond, ct);

    /// <summary>Ce que la liste montre avant toute recherche : les trente derniers jours d'inscriptions du greffe (RIG v2 ouvre ces gestes sur une recherche, sans liste). La recherche, elle, voit tout.</summary>
    private protected virtual string Ouverture => "i.DateInscription > (SELECT DATEADD(DAY, -30, MAX(x.DateInscription)) FROM rcs.Surete AS x WHERE x.DateInscription <= @jour)";

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (filtres, parametres) = (new List<string>(), new List<SqlParameter>());
        void Filtrer(string? valeur, string nom, string filtre)
        {
            if (string.IsNullOrWhiteSpace(valeur)) return;
            filtres.Add($"({string.Format(CultureInfo.InvariantCulture, filtre, nom)})");
            parametres.Add(new SqlParameter(nom, FormeLigne.Contient(valeur.Trim())));
        }
        const string numero = "i.NumeroInscription LIKE {0}";
        var debiteur = DUneParte(SuretesRcs.Debiteur, "(x.Denomination LIKE {0} OR x.Designation LIKE {0} OR x.Patronyme LIKE {0} OR x.IdPersonne IN (SELECT n.IdPersonne FROM rcs.Identite AS n WHERE n.EstCourante = 1 AND (n.Denomination LIKE {0} OR n.Patronyme LIKE {0})))");
        var siren = DUneParte(SuretesRcs.Debiteur, "(x.Siren LIKE {0} OR x.IdPersonne IN (SELECT n.Id FROM rcs.Personne AS n WHERE n.Siren LIKE {0}))");
        var creancier = DUneParte(SuretesRcs.Creancier, "x.Denomination LIKE {0}");
        const string gestion = """
            i.Id IN (SELECT p.IdSurete FROM rcs.Dossier AS d JOIN rcs.Identite AS e ON e.Id = d.IdIdentite JOIN rcs.Identite AS n ON n.IdPersonne = e.IdPersonne
                     JOIN rcs.PartieSurete AS p ON p.IdIdentite = n.Id AND p.Qualite = N'Debiteur' WHERE d.Genre = 'Rcs' AND d.NumeroGestion LIKE {0})
            """;
        var texte = recherche.Texte?.Trim() ?? "";
        // Un SIREN ou un numéro de gestion collé avec ses espaces.
        var serre = texte.Replace(" ", "", StringComparison.Ordinal);
        Filtrer(texte.Any(char.IsAsciiDigit) && serre.Length >= 9 ? serre : texte, "@texte", $"{numero} OR {debiteur} OR {siren} OR {creancier} OR {gestion}");
        Filtrer(recherche.Critere(ListeInscriptions.CritereNumero), "@numero", numero);
        Filtrer(recherche.Critere(ListeInscriptions.CritereDebiteur), "@debiteur", debiteur);
        Filtrer(recherche.Critere(ListeInscriptions.CritereSiren)?.Replace(" ", "", StringComparison.Ordinal), "@siren", siren);
        Filtrer(recherche.Critere(CritereGestion)?.Replace(" ", "", StringComparison.Ordinal), "@gestion", gestion);
        Filtrer(recherche.Critere(ListeInscriptions.CritereCreancier), "@creancier", creancier);
        return ListerAsync(baseGreffe, filtres, parametres, aujourdhui, plafond, ct);
    }

    private static string DUneParte(string qualite, string condition) => $"i.Id IN (SELECT x.IdSurete FROM {SuretesRcs.Parties} AS x WHERE x.Qualite = N'{qualite}' AND {condition})";

    private Task<LignesLues> ListerAsync(SqlConnection cn, IEnumerable<string> filtres, IEnumerable<SqlParameter> parametres, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var ou = string.Join(" AND ", new[] { Filtre }.Concat(filtres).Where(f => f.Length > 0));
        return LectureEcran.LireAsync(cn, $"""
            SELECT TOP (@plafond) {Cle} AS Cle, i.NumeroInscription, i.TypeSurete, t.Libelle AS TypeLibelle, i.DateInscription, i.DatePeremption, i.MontantTotal, i.Monnaie, {Nom("b")} AS Debiteur, b.Siren, h.Nom AS NomTitulaire, h.Siren AS SirenTitulaire, c.Denomination AS Creancier, r.DateEffet AS Radiee,
                   r.Id AS IdRadiation, CASE WHEN i.DatePeremption <= {Travail} THEN 1 ELSE 0 END AS Perimee, CASE WHEN i.DatePeremption <= DATEADD(MONTH, 3, {Travail}) THEN 1 ELSE 0 END AS Bientot, COUNT(*) OVER () AS Total
            FROM {Source}
            {string.Format(CultureInfo.InvariantCulture, Rattachee, "b")}
            LEFT JOIN rcs.TypeSurete AS t ON t.Code = i.TypeSurete
            OUTER APPLY (SELECT TOP (1) x.Denomination FROM {SuretesRcs.Parties} AS x WHERE x.IdSurete = i.Id AND x.Qualite = N'{SuretesRcs.Creancier}' ORDER BY x.Ordre, x.Id) AS c
            OUTER APPLY (SELECT TOP (1) x.Id, x.DateEffet FROM rcs.FormaliteSurete AS x WHERE x.IdSurete = i.Id AND x.Nature = N'{SuretesRcs.Radiation}' ORDER BY x.Ordre) AS r
            {(ou.Length > 0 ? $"WHERE {ou}" : "")}
            ORDER BY i.DateInscription DESC, i.NumeroInscription DESC, i.Id DESC
            """, Ligne, ct, [new("@plafond", plafond), new("@jour", aujourdhui), .. parametres]);
    }

    private LigneLue Ligne(SqlDataReader r) => new(
        FormeLigne.Texte(r, "Debiteur") is { Length: > 0 } nom ? nom : "Sans débiteur",
        FormeLigne.Joindre($"Inscription {FormeLigne.Texte(r, "NumeroInscription")}", AvecType ? LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "TypeLibelle"), FormeLigne.Texte(r, "TypeSurete")) : null, $"du {FormeLigne.Date(FormeLigne.DateDe(r, "DateInscription"))}",
            FormeLigne.DateDe(r, "DatePeremption") is { } p ? $"jusqu'au {FormeLigne.Date(p)}" : null, FormeLigne.Texte(r, "Siren") is { Length: > 0 } siren ? $"SIREN {FormeLigne.Siren(siren)}" : null,
            Titulaire(r) is { Length: > 0 } titulaire ? $"rattachée à {titulaire}" : null,
            FormeLigne.Texte(r, "Creancier"), r["IdRadiation"] is int ? FormeLigne.DateDe(r, "Radiee") is { } x ? $"radiée le {FormeLigne.Date(x)}" : "radiée" : null),
        Groupe, EtatDe(r), [])
    {
        Id = FormeLigne.Texte(r, "Cle"),
        // Les colonnes des quatre écrans d'une inscription existante (DomaineInscriptionsExistantes.Colonnes).
        Valeurs = [FormeLigne.Texte(r, "NumeroInscription"), LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "TypeLibelle"), FormeLigne.Texte(r, "TypeSurete")),
            (FormeLigne.Texte(r, "Debiteur") is { Length: > 0 } debiteur ? debiteur : "Sans débiteur") + (Titulaire(r) is { Length: > 0 } rattache ? $" (rattachée à {rattache})" : ""), FormeLigne.Texte(r, "Creancier"),
            FormeLigne.Texte(r, "Monnaie") is "EUR" or "" ? CriteresConsultation.MontantFiche(CriteresConsultation.Decimal(r, "MontantTotal")) : LecteurRechercheInscriptions.Montant(CriteresConsultation.Decimal(r, "MontantTotal"), FormeLigne.Texte(r, "Monnaie")),
            FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateInscription")), FormeLigne.DateFiche(FormeLigne.DateDe(r, "DatePeremption"))],
    };

    private protected virtual string EtatDe(SqlDataReader r) => r["IdRadiation"] is int || r.GetInt32(r.GetOrdinal("Perimee")) == 1 ? "EnCours" : "AFaire";

    /// <summary>L'inscription que la ligne désigne ; null si elle n'existe plus.</summary>
    private protected virtual string InscriptionDe => "SELECT i.Id FROM rcs.Surete AS i WHERE i.Id = @n";
    private protected virtual char Lettre => 'I';

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (id.Length < 2 || id[0] != Lettre || !int.TryParse(id[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        int inscription;
        await using (var r = await LectureV2.LireAsync(baseGreffe, InscriptionDe, ct, new SqlParameter("@n", n)))
        {
            if (!await r.ReadAsync(ct)) return null;
            inscription = r.GetInt32(0);
        }
        var (numero, contenu) = await ContenuAsync(baseGreffe, inscription, ct);
        return new FicheEcran(Procedure, id, $"Inscription {numero}", [.. await DecisionAsync(baseGreffe, inscription, numero, ct), .. contenu]);
    }

    /// <summary>Ce que l'écran décide, avant le contenu de l'inscription.</summary>
    private protected abstract Task<List<SectionFiche>> DecisionAsync(SqlConnection cn, int inscription, string numero, CancellationToken ct);

    private protected static ChampFiche Saisi(string libelle, string valeur = "") => new(libelle, valeur) { Modifiable = true };

    internal static ChampFiche Tableau(string libelle, string[] colonnes, IEnumerable<string[]> lignes) => new(libelle, "") { Colonnes = colonnes, Lignes = [.. lignes] };

    // ------------------------------------------------------------------------------------------------------------------ L'INSCRIPTION ENTIÈRE

    private static async Task<(string Numero, List<SectionFiche> Sections)> ContenuAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        var caracteristiques = new List<string[]>();
        void Dire(string rubrique, string valeur) { if (valeur.Length > 0) caracteristiques.Add([rubrique, valeur]); }
        string numero;
        var radiation = new List<string[]>();
        await using (var r = await LectureV2.LireAsync(cn, $"""
            SELECT i.NumeroInscription, i.TypeSurete, t.Libelle AS TypeLibelle, i.NumeroRegistre, i.DateInscription, i.DateEffet, i.DatePeremption, i.EstRenouvelable, i.EstParTransfert, a.NumeroInscription AS Renouvelle,
                   (SELECT TOP (1) n.NumeroInscription FROM rcs.Surete AS n WHERE n.IdSuretePrecedente = i.Id ORDER BY n.Id DESC) AS RenouveleePar,
                   r.Id AS IdRadiation, r.DateEffet AS Radiee, r.Texte AS TexteRadiation, h.Nom AS NomTitulaire, h.Siren AS SirenTitulaire
            FROM rcs.Surete AS i LEFT JOIN rcs.TypeSurete AS t ON t.Code = i.TypeSurete LEFT JOIN rcs.Surete AS a ON a.Id = i.IdSuretePrecedente
            OUTER APPLY (SELECT TOP (1) x.Id, x.DateEffet, x.Texte FROM rcs.FormaliteSurete AS x WHERE x.IdSurete = i.Id AND x.Nature = N'{SuretesRcs.Radiation}' ORDER BY x.Ordre) AS r
            OUTER APPLY (SELECT TOP (1) x.IdPersonne, x.Siren FROM {SuretesRcs.Parties} AS x WHERE x.IdSurete = i.Id AND x.Qualite = N'{SuretesRcs.Debiteur}' ORDER BY x.Ordre, x.Id) AS b
            {string.Format(CultureInfo.InvariantCulture, Rattachee, "b")}
            WHERE i.Id = @i
            """, ct, new SqlParameter("@i", id)))
        {
            if (!await r.ReadAsync(ct)) return ("", []);
            numero = FormeLigne.Texte(r, "NumeroInscription");
            Dire("Numéro d'inscription", numero);
            Dire("Type d'inscription", LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "TypeLibelle"), FormeLigne.Texte(r, "TypeSurete")));
            Dire("Rattachée à l'entreprise", Titulaire(r));
            Dire("Date d'inscription", FormeLigne.Date(FormeLigne.DateDe(r, "DateInscription")));
            Dire("Date d'effet", FormeLigne.Date(FormeLigne.DateDe(r, "DateEffet")));
            Dire("Date de péremption", FormeLigne.Date(FormeLigne.DateDe(r, "DatePeremption")));
            Dire("Numéro au registre", FormeLigne.Texte(r, "NumeroRegistre"));
            Dire("Renouvelable", r["EstRenouvelable"] is true ? "Oui" : "Non");
            Dire("Par transfert", r["EstParTransfert"] is true ? "Oui" : "");
            Dire("Renouvelle l'inscription", FormeLigne.Texte(r, "Renouvelle"));
            Dire("Renouvelée par l'inscription", FormeLigne.Texte(r, "RenouveleePar"));
            if (r["IdRadiation"] is int) radiation.Add([FormeLigne.Date(FormeLigne.DateDe(r, "Radiee")), FormeLigne.Texte(r, "TexteRadiation")]);
        }
        var libelles = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var rangee in await ContenuInscriptionV2.LireAsync(cn, null, ContenuInscriptionV2.Creance, id, ct))
            foreach (var c in ContenuInscriptionV2.Creance.Colonnes) Dire(c.Titre, await DireAsync(cn, c, rangee.Cellules[c.Titre], libelles, ct));

        var sections = new List<SectionFiche>();
        async Task Ajouter(string titre, params ContenuInscriptionV2.Liste[] listes)
        {
            var champs = new List<ChampFiche>();
            foreach (var liste in listes)
            {
                var lignes = await ContenuInscriptionV2.LireAsync(cn, null, liste, id, ct);
                var colonnes = liste.Colonnes.Where(c => lignes.Any(l => l.Cellules[c.Titre].Length > 0)).ToArray();
                if (colonnes.Length > 0)
                {
                    var dites = new List<string[]>();
                    foreach (var l in lignes)
                    {
                        var cellules = new List<string>();
                        foreach (var c in colonnes) cellules.Add(await DireAsync(cn, c, l.Cellules[c.Titre], libelles, ct));
                        dites.Add([.. cellules]);
                    }
                    champs.Add(Tableau(liste.Champ, [.. colonnes.Select(c => c.Nu)], dites));
                }
                if (liste == ContenuInscriptionV2.Mentions && radiation.Count > 0) champs.Add(Tableau("Radiation", ["Date", "Texte"], radiation));
            }
            if (champs.Count > 0) sections.Add(new SectionFiche(titre, [.. champs]));
        }
        sections.Add(new SectionFiche("L'inscription", [Tableau("Caractéristiques", ["Rubrique", "Valeur"], caracteristiques)]));
        await Ajouter("Débiteurs et créanciers", ContenuInscriptionV2.Debiteurs, ContenuInscriptionV2.Creanciers, ContenuInscriptionV2.Acteurs);
        await Ajouter("Garantie", ContenuInscriptionV2.Biens, ContenuInscriptionV2.Parts, ContenuInscriptionV2.Warrant);
        await Ajouter("Actes et mentions", ContenuInscriptionV2.Actes, ContenuInscriptionV2.Mentions, ContenuInscriptionV2.Commentaires);
        return (numero, sections);
    }

    private static readonly Dictionary<string, string> Qualites = new(StringComparer.Ordinal)
    { ["PROPRIETAIRE"] = "Propriétaire", ["LOCAT_SANS_AVIS"] = "Locataire, sans avis au propriétaire", ["LOCAT_AVEC_AVIS"] = "Locataire, avec avis au propriétaire" };

    /// <summary>Une cellule en clair : un code par son libellé, une case par « Oui », un montant à la française.</summary>
    private static async Task<string> DireAsync(SqlConnection cn, ContenuInscriptionV2.Colonne c, string valeur, Dictionary<string, Dictionary<string, string>> libelles, CancellationToken ct)
    {
        if (valeur.Length == 0) return "";
        if (c.Admises.Length > 0) return Qualites.GetValueOrDefault(valeur, valeur);
        if (c.Nature == ContenuInscriptionV2.Nature.Case) return "Oui";
        if (c.Nature == ContenuInscriptionV2.Nature.Montant && decimal.TryParse(valeur, NumberStyles.Number, CultureInfo.InvariantCulture, out var m)) return m.ToString("N2", CultureInfo.GetCultureInfo("fr-FR"));
        if (c.Nature == ContenuInscriptionV2.Nature.Date && DateTime.TryParseExact(valeur, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return FormeLigne.Date(d);
        var (table, colonne) = c.Nom == "CodeGreffe" ? ("ref.Greffe", "Ville") : (c.Reference, "Libelle");
        if (table is null) return valeur;
        if (!libelles.TryGetValue(table, out var liste))
        {
            libelles[table] = liste = new(StringComparer.OrdinalIgnoreCase);
            await using var r = await LectureV2.LireAsync(cn, $"SELECT RTRIM(Code) AS Code, {colonne} AS Libelle FROM {table}", ct);
            while (await r.ReadAsync(ct)) liste[FormeLigne.Texte(r, "Code")] = FormeLigne.Texte(r, "Libelle");
        }
        return liste.GetValueOrDefault(valeur) is { Length: > 0 } libelle ? libelle : valeur;
    }
}

/// <summary>« Supprimer une inscription » : la case du numéro, ce qui disparaît et ce qui reste.</summary>
internal sealed class LecteurSuppressionInscription() : LecteurGestesInscriptions("PROC_XXINS")
{
    private protected override async Task<List<SectionFiche>> DecisionAsync(SqlConnection cn, int inscription, string numero, CancellationToken ct)
    {
        var (disparait, reste) = await EcrivainSuppressionInscription.ConsequencesAsync((sql, p) => LectureV2.LireAsync(cn, sql, ct, p), inscription, numero, ct);
        return
        [
            new SectionFiche(EcrivainSuppressionInscription.Section,
            [
                Saisi(EcrivainSuppressionInscription.ChampLiberer), Tableau("Ce qui disparaît", ["Élément", "Nombre"], disparait),
                .. reste.Count > 0 ? new[] { Tableau("Ce qui reste", ["Élément", "Ce qu'il devient"], reste) } : [],
            ]),
        ];
    }
}

/// <summary>« Transférer des inscriptions » : une ligne par débiteur d'une inscription (« P&lt;id&gt; »), car c'est lui qui change, pas l'inscription.</summary>
internal sealed class LecteurTransfertInscriptions() : LecteurGestesInscriptions("PROC_TRA_INS")
{
    private protected override string Cle => "CONCAT('P', b.Id)";
    private protected override string Source => $"rcs.Surete AS i JOIN {SuretesRcs.Parties} AS b ON b.IdSurete = i.Id AND b.Qualite = N'{SuretesRcs.Debiteur}'";
    private protected override string InscriptionDe => "SELECT p.IdSurete FROM rcs.PartieSurete AS p WHERE p.Id = @n";
    private protected override char Lettre => 'P';

    private protected override Task<List<SectionFiche>> DecisionAsync(SqlConnection cn, int inscription, string numero, CancellationToken ct)
        => Task.FromResult<List<SectionFiche>>([new(EcrivainTransfertInscriptions.Section, [Saisi(EcrivainTransfertInscriptions.ChampArrivee)])]);
}

/// <summary>
/// « Renouveler le privilège du Trésor » : les inscriptions renouvelables, aux conditions d'Inscription.GetInscriptionsDuTresorARenouveler (Inscription.cs:1365-1386) -- du Trésor, renouvelables, sans radiation,
/// péremption après la date de travail --, et la nouvelle inscription remplie d'après l'ancienne.
/// </summary>
internal sealed class LecteurRenouvellementTresor() : LecteurGestesInscriptions("PROC_RENTP")
{
    private protected override string Filtre => $"""
        i.TypeSurete = '{TypeTresor}' AND i.EstRenouvelable = 1 AND i.DatePeremption > {Travail} AND NOT EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS x WHERE x.IdSurete = i.Id AND x.Nature = N'{SuretesRcs.Radiation}')
        """;
    private protected override string Ouverture => "";
    private protected override bool AvecType => false;
    private protected override string EtatDe(SqlDataReader r) => r.GetInt32(r.GetOrdinal("Bientot")) == 1 ? "EnCours" : "AFaire";

    private protected override async Task<List<SectionFiche>> DecisionAsync(SqlConnection cn, int inscription, string numero, CancellationToken ct)
    {
        var reprise = await EcrivainRenouvellementTresor.ReprendreAsync(cn, null, inscription, ct);
        return [.. EcrivainRenouvellementTresor.Champs.Select(s => new SectionFiche(s.Section, [.. s.Champs.Select(c => Saisi(c, reprise.GetValueOrDefault(GesteEcran.Cle(s.Section, c), "")))]))];
    }
}
