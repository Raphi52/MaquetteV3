using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Créanciers répertoriés » (PROC_CREANREP) : le repertoire des creanciers habituels (rcs.Repertoire, RCS-218). Lot 6 du plan-502d009e, 30/12/2026. Gestes :
/// EcrivainCreanciersRepertories.cs.
///
/// LA LISTE : tous, desactives compris (RIG v2 : « AvecLesDesactive=1 », OPE_SELECTION_CREANREP.cs:11), par nom. LA RECHERCHE porte sur ce que cherche celle de RIG v2 :
/// l'abrege, le nom, le SIREN, l'adresse, et le statut (critere « État »).
/// LE CHOIX D'UN CREANCIER A LA SAISIE est cette meme recherche avec « État » = « Actif » : un creancier desactive n'y est pas. Sa fiche donne les champs a recopier, et
/// une partie ecrite avec PersonnesRcs.AjouterRoleAsync(connue : l'identite de l'entree) reste liee a lui.
/// SES INSCRIPTIONS sont celles ou la meme PERSONNE est creanciere, sous le nom que chacune a garde (PersonnesRcs.MemePersonne).
/// </summary>
internal sealed class LecteurCreanciersRepertories : IRechercheEcran, IFicheEcran, IChoixEcran
{
    public string Procedure => "PROC_CREANREP";

    internal const string Morales = "Personnes morales", Physiques = "Personnes physiques", Etat = "État", Actif = "Actif", Inactif = "Désactivé";

    public IReadOnlyCollection<string> Criteres { get; } = [Etat];

    internal const string De = """
        rcs.Repertoire AS e JOIN rcs.Identite AS i ON i.Id = e.IdIdentite JOIN rcs.Personne AS p ON p.Id = i.IdPersonne LEFT JOIN rcs.Adresse AS a ON a.Id = i.IdAdresse
        """;

    /// <summary>Les inscriptions ou la personne de l'identite <c>x.IdIdentite</c> est creanciere.</summary>
    private const string SesInscriptions = """
        rcs.Identite AS q JOIN rcs.PartieSurete AS z ON z.IdIdentite = q.Id AND z.Qualite = N'Creancier'
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran("", new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var filtres = new List<string> { "e.Usage = N'Creancier'" };
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        if (recherche.Texte?.Trim() is { Length: > 0 } texte)
        {
            filtres.Add("(e.Abrege LIKE @t OR i.Denomination LIKE @t OR i.NomUsage LIKE @t OR a.NomVoie LIKE @t OR a.CodePostal LIKE @t OR a.Localite LIKE @t OR i.SirenDeclare LIKE @s)");
            parametres.Add(new("@t", FormeLigne.Contient(texte)));
            parametres.Add(new("@s", FormeLigne.Contient(texte.Replace(" ", "", StringComparison.Ordinal))));
        }
        if (recherche.Critere(Etat) is { Length: > 0 } etat)
        {
            filtres.Add("e.EstActif = @actif");
            parametres.Add(new("@actif", !string.Equals(etat.Trim(), Inactif, StringComparison.OrdinalIgnoreCase)));
        }
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT x.*, (SELECT COUNT(DISTINCT z.IdSurete) FROM {SesInscriptions} WHERE q.IdPersonne = x.IdPersonne) AS Inscriptions
            FROM (SELECT TOP (@plafond) e.Id, e.Abrege, e.EstActif, i.Denomination, i.SirenDeclare, i.IdPersonne, p.Nature, a.Localite, COUNT(*) OVER () AS Total
                  FROM {De} WHERE {string.Join(" AND ", filtres)} ORDER BY LTRIM(i.Denomination), e.Abrege, e.Id) AS x
            ORDER BY LTRIM(x.Denomination), x.Abrege, x.Id
            """, Ligne, ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        string T(string c) => FormeLigne.Texte(r, c);
        var actif = CriteresConsultation.Vrai(r, "EstActif");
        var inscriptions = CriteresConsultation.EntierDe(r, "Inscriptions") ?? 0;
        return new LigneLue(T("Denomination"),
            FormeLigne.Joindre(T("Abrege"), FormeLigne.Siren(T("SirenDeclare")), T("Localite"), $"{inscriptions.ToString(CultureInfo.InvariantCulture)} inscription{(inscriptions > 1 ? "s" : "")}"),
            T("Nature") == PersonnesRcs.Physique ? Physiques : Morales, actif ? "AFaire" : "EnCours", [])
        {
            Id = T("Id"),
            Valeurs = [T("Abrege"), T("Denomination"), T("SirenDeclare"), T("Localite"), inscriptions.ToString(CultureInfo.InvariantCulture), FormeLigne.Case(!actif)],
        };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var cle)) return null;
        Dictionary<string, string> v;
        int personne;
        await using (var cmd = new SqlCommand($"SELECT {EntreeRepertoire.Colonnes} FROM {De} WHERE e.Id = @id AND e.Usage = N'Creancier'", baseGreffe))
        {
            cmd.Parameters.AddWithValue("@id", cle);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            v = EntreeRepertoire.Lire(r);
            personne = (int)r["IdPersonne"];
        }
        var inscriptions = await CriteresConsultation.SousListeAsync(baseGreffe, $"""
            SELECT TOP (20) s.NumeroInscription, s.DateInscription, s.TypeSurete AS Type, t.Libelle AS TypeClair, x.Nom,
                   (SELECT TOP (1) COALESCE(NULLIF(b.Denomination, ''), b.Designation) FROM rcs.PartieSureteNommee AS b WHERE b.IdSurete = s.Id AND b.Qualite = N'Debiteur' ORDER BY b.Ordre, b.Id) AS Debiteur
            FROM (SELECT z.IdSurete, MIN(q.Denomination) AS Nom FROM {SesInscriptions} WHERE q.IdPersonne = @p GROUP BY z.IdSurete) AS x
            JOIN rcs.Surete AS s ON s.Id = x.IdSurete LEFT JOIN rcs.TypeSurete AS t ON t.Code = s.TypeSurete
            ORDER BY s.DateInscription DESC, s.Id DESC
            """, r => [FormeLigne.Texte(r, "NumeroInscription"), FormeLigne.Date(FormeLigne.DateDe(r, "DateInscription")), LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "TypeClair"), FormeLigne.Texte(r, "Type")), FormeLigne.Texte(r, "Debiteur"), FormeLigne.Texte(r, "Nom")],
            ct, new SqlParameter("@p", personne));
        await using var compte = new SqlCommand($"SELECT COUNT(DISTINCT z.IdSurete) FROM {SesInscriptions} WHERE q.IdPersonne = @p", baseGreffe);
        compte.Parameters.AddWithValue("@p", personne);
        var nombre = (int)(await compte.ExecuteScalarAsync(ct))!;
        return new FicheEcran(Procedure, id, v[EntreeRepertoire.Designation],
        [
            .. EntreeRepertoire.Champs.GroupBy(c => c.Section).Select(s => new SectionFiche(s.Key, [.. s.Select(c => new ChampFiche(c.Libelle, v[c.Libelle]) { Modifiable = true })])),
            new SectionFiche(EntreeRepertoire.Liees,
            [
                new(EntreeRepertoire.Nombre, nombre.ToString(CultureInfo.InvariantCulture)),
                CriteresConsultation.Tableau(EntreeRepertoire.Dernieres, EntreeRepertoire.ColonnesInscriptions, inscriptions),
            ]),
        ]);
    }

    /// <summary>Les listes de la fiche : civilites d'une personne physique, formes juridiques, greffes, types de voie, pays.</summary>
    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
    {
        var listes = await InscritsDuDossier.ListesAsync(baseGreffe, ct);
        listes["civilites"] = [.. listes["civilites"].Where(c => c.Code is not (EntreeRepertoire.CiviliteMorale or EntreeRepertoire.CiviliteInconnue))];
        return new ChoixEcran(null, new Dictionary<string, InscritAuDossier[]>(), CodeAChoisir.SansCodes(listes.Where(l => l.Key is "civilites" or "formes" or "greffes" or "voies" or "pays")));
    }
}

/// <summary>Une entree du repertoire telle que l'agent la saisit : les champs de l'ecran (Pont/EcransGeneres/CreanciersRepertories.cs) et leur colonne.</summary>
internal static class EntreeRepertoire
{
    internal const string SectionCreancier = "Créancier", SectionAdresse = "Adresse", SectionEtat = "Désactivation", Liees = "Inscriptions liées";
    internal const string Abrege = "Code abrégé", TypeCreancier = "Type de créancier", Civilite = "Civilité", Designation = "Désignation", Prenoms = "Prénoms", NomUsage = "Nom d'usage",
        Forme = "Forme juridique", Siren = "SIREN", VilleRcs = "Ville du RCS", Voie = "Nom de la voie", TypeVoie = "Type de voie", Pays = "Pays", Ville = "Ville", Desactive = "Désactivé",
        Nombre = "Nombre d'inscriptions", Dernieres = "Dernières inscriptions";
    internal const string Morale = "Personne morale", Physique = "Personne physique", CiviliteMorale = "PM", CiviliteInconnue = "ND";
    internal static readonly string[] ColonnesInscriptions = ["Inscription", "Date", "Type", "Débiteur", "Nom du créancier inscrit"];

    /// <summary>Un champ : sa section, son libelle, la table et la colonne qui le portent (e : le repertoire, i : son identite, a : son adresse), et ce que RIG v2 y laisse ecrire.</summary>
    internal sealed record ChampEntree(string Section, string Libelle, string Colonne, int Longueur);

    /// <summary>La designation : 128 caracteres (OPE_CREANREP.cs:82), son message a elle ; les autres longueurs sont celles de CREANCIER_REPERTO et d'ADRESSE_BASE.</summary>
    internal static readonly ChampEntree[] Champs =
    [
        new(SectionCreancier, Abrege, "e.Abrege", 16), new(SectionCreancier, TypeCreancier, "p.Nature", 20), new(SectionCreancier, Civilite, "i.Civilite", 7), new(SectionCreancier, Designation, "i.Denomination", 128),
        new(SectionCreancier, Prenoms, "i.Prenoms", 70), new(SectionCreancier, NomUsage, "i.NomUsage", 70), new(SectionCreancier, Forme, "i.FormeJuridique", 10),
        new(SectionCreancier, Siren, "i.SirenDeclare", 10), new(SectionCreancier, VilleRcs, "e.CodeGreffe", 4),
        new(SectionAdresse, "Numéro", "a.NumeroVoie", 15), new(SectionAdresse, "Complément du numéro", "a.ComplementNumero", 7), new(SectionAdresse, TypeVoie, "a.TypeVoie", 4),
        new(SectionAdresse, Voie, "a.NomVoie", 70), new(SectionAdresse, "Bâtiment, étage, service", "a.PreAdresse", 255), new(SectionAdresse, "Complément d'adresse", "a.SuiteAdresse", 255),
        new(SectionAdresse, "Boîte postale", "a.BoitePostale", 7), new(SectionAdresse, "Code postal", "a.CodePostal", 10), new(SectionAdresse, Ville, "a.Localite", 70),
        new(SectionAdresse, "Cedex", "a.Cedex", 5), new(SectionAdresse, Pays, "a.Pays", 3),
        new(SectionEtat, Desactive, "e.EstActif", 3),
    ];

    /// <summary>Les colonnes que <see cref="Lire"/> attend, dans l'ordre des champs.</summary>
    internal static readonly string Colonnes = string.Join(", ", Champs.Select((c, k) => $"{c.Colonne} AS c{k}")) + ", i.Id AS IdIdentite, i.IdPersonne, i.IdAdresse, p.EstEntreprise";

    /// <summary>Ce que l'ecran montre de chaque champ, par libelle. La civilite « personne morale » est dite par le type ; « non determinee » (454 entrees reprises) se lit vide.</summary>
    internal static Dictionary<string, string> Lire(SqlDataReader r)
    {
        var v = Champs.Select((c, k) => (c.Libelle, Texte: FormeLigne.Texte(r, $"c{k}"))).ToDictionary(c => c.Libelle, c => c.Texte);
        v[TypeCreancier] = v[TypeCreancier] == PersonnesRcs.Physique ? Physique : Morale;
        if (v[Civilite] is CiviliteMorale or CiviliteInconnue) v[Civilite] = "";
        v[Desactive] = FormeLigne.Case(r[$"c{Champs.Length - 1}"] is false);
        return v;
    }
}
