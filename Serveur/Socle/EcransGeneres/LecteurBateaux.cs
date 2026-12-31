using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.FicheBateau;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Bateaux et navires » (PROC_BATEAU) : rcs.Navire et rcs.CoproprieteNavire. Lot 7 du plan-502d009e, 30/12/2026. Gestes : EcrivainBateaux.cs.
///
/// SOURCE : Inscriptions\PROC_BATEAU\PROC_BATEAU\OPE_RECHERCHE_BATEAU.cs et PROC_RECHERCHE_BATEAU (la liste choisie depuis une inscription).
/// LA LISTE : la derniere fiche de chaque navire, tous les bateaux fluviaux. LA RECHERCHE porte sur le nom, les numeros et, comme RIG v2, sur un ANCIEN nom, qui remonte la derniere fiche ; EN PLUS de
/// RIG v2, sur un coproprietaire.
/// UN NAVIRE, c'est son numero d'enregistrement : ses fiches successives le partagent, et ses inscriptions sont celles de toutes ces fiches (Bateau.cs:354-385). UN BATEAU FLUVIAL n'a qu'une fiche.
/// </summary>
internal sealed class LecteurBateaux : IRechercheEcran, IFicheEcran, IChoixEcran
{
    public string Procedure => "PROC_BATEAU";

    internal const string Nature = "Nature", Coproprietaire = "Copropriétaire";

    public IReadOnlyCollection<string> Criteres { get; } = [Nature, Coproprietaire];

    /// <summary>Un navire ? RIG v2 a laisse des fiches sans le dire : un numero d'enregistrement en fait un navire.</summary>
    internal static string EstNavire(string b) => $"COALESCE({b}.EstNavire, CASE WHEN {b}.NumeroEnregistrement <> N'' THEN 1 ELSE 0 END)";

    /// <summary>Les fiches du meme bateau que <c>b</c> : pour un navire, celles de son numero d'enregistrement.</summary>
    private static string MemeBateau(string autre) => $"({autre}.Id = b.Id OR (b.NumeroEnregistrement <> N'' AND {EstNavire("b")} = 1 AND {autre}.NumeroEnregistrement = b.NumeroEnregistrement))";

    private const string Radiee = "EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS f WHERE f.IdSurete = s.Id AND f.Nature = N'Radiation')";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran("", new Dictionary<string, string>()), aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var filtres = new List<string> { $"({EstNavire("b")} = 0 OR b.EstDerniere = 1 OR b.EstDerniere IS NULL)" };
        var parametres = new List<SqlParameter> { new("@plafond", plafond), new("@jour", aujourdhui.Date) };
        if (recherche.Texte?.Trim() is { Length: > 0 } texte)
        {
            filtres.Add($"EXISTS (SELECT 1 FROM rcs.Navire AS a WHERE {MemeBateau("a")} AND (a.Nom LIKE @t OR a.NumeroEnregistrement LIKE @t OR a.Abrege LIKE @t))");
            parametres.Add(new("@t", FormeLigne.Contient(texte)));
        }
        if (recherche.Critere(Nature)?.Trim() is { Length: > 0 } nature)
        {
            filtres.Add($"{EstNavire("b")} = @nature");
            parametres.Add(new("@nature", nature.StartsWith("Navire", StringComparison.OrdinalIgnoreCase) ? 1 : 0));
        }
        if (recherche.Critere(Coproprietaire)?.Trim() is { Length: > 0 } qui)
        {
            filtres.Add("(b.Proprietaire LIKE @q OR EXISTS (SELECT 1 FROM rcs.CoproprieteNavire AS c JOIN rcs.Identite AS i ON i.Id = c.IdIdentite WHERE c.IdNavire = b.Id AND (i.Denomination LIKE @q OR i.Patronyme LIKE @q)))");
            parametres.Add(new("@q", FormeLigne.Contient(qui)));
        }
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) b.Id, b.Nom, b.Abrege, b.NumeroEnregistrement, b.Port, {EstNavire("b")} AS Navire, COUNT(*) OVER () AS Total,
                   (SELECT COUNT(*) FROM rcs.Surete AS s JOIN rcs.Navire AS a ON a.Id = s.IdNavire WHERE {MemeBateau("a")} AND (s.DatePeremption IS NULL OR s.DatePeremption >= @jour) AND NOT {Radiee}) AS EnVigueur
            FROM rcs.Navire AS b WHERE {string.Join(" AND ", filtres)} ORDER BY b.Nom, b.Id
            """, Ligne, ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var navire = CriteresConsultation.EntierDe(r, "Navire") == 1;
        var (numero, port) = (FormeLigne.Texte(r, navire ? "NumeroEnregistrement" : "Abrege"), navire ? QuartiersMaritimes.Nom(FormeLigne.Texte(r, "Port")) : "");
        var n = CriteresConsultation.EntierDe(r, "EnVigueur") ?? 0;
        return new LigneLue(FormeLigne.Texte(r, "Nom"), FormeLigne.Joindre(numero, port, n == 0 ? "" : $"{n.ToString(CultureInfo.InvariantCulture)} inscription{(n > 1 ? "s" : "")} en vigueur"),
            navire ? Navires : Fluviaux, n > 0 ? "EnCours" : "AFaire", [])
        { Id = FormeLigne.Texte(r, "Id"), Valeurs = [numero, FormeLigne.Texte(r, "Nom"), port, n.ToString(CultureInfo.InvariantCulture)] };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var cle)) return null;
        Dictionary<string, string> v;
        bool navire, derniere;
        await using (var r = await LectureV2.LireAsync(baseGreffe, $"SELECT {Colonnes} FROM rcs.Navire AS b WHERE b.Id = @id", ct, new SqlParameter("@id", cle)))
        {
            if (!await r.ReadAsync(ct)) return null;
            (v, navire, derniere) = Lire(r);
        }
        var parts = new List<Part>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, Part.Requete, ct, new SqlParameter("@id", cle)))
            while (await r.ReadAsync(ct)) parts.Add(Part.Lire(r));
        var inscriptions = await CriteresConsultation.SousListeAsync(baseGreffe, $"""
            SELECT s.Id, s.NumeroInscription, s.DateInscription, s.TypeSurete AS Type, t.Libelle AS TypeClair,
                   (SELECT STRING_AGG(COALESCE(NULLIF(p.Denomination, ''), p.Designation), ', ') WITHIN GROUP (ORDER BY p.Ordre, p.Id) FROM rcs.PartieSureteNommee AS p WHERE p.IdSurete = s.Id AND p.Qualite = N'Debiteur') AS Debiteurs,
                   CASE WHEN {Radiee} THEN N'Radiée' WHEN s.DatePeremption < @jour THEN N'Périmée' ELSE N'En vigueur' END AS Situation
            FROM rcs.Navire AS b JOIN rcs.Navire AS a ON {MemeBateau("a")} JOIN rcs.Surete AS s ON s.IdNavire = a.Id LEFT JOIN rcs.TypeSurete AS t ON t.Code = s.TypeSurete
            WHERE b.Id = @id ORDER BY s.DateInscription DESC, s.Id DESC
            """, r => [FormeLigne.Texte(r, "NumeroInscription"), FormeLigne.Date(FormeLigne.DateDe(r, "DateInscription")), LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "TypeClair"), FormeLigne.Texte(r, "Type")), FormeLigne.Texte(r, "Debiteurs"),
                       FormeLigne.Texte(r, "Situation"), FormeLigne.Texte(r, "Id")],
            ct, new SqlParameter("@id", cle), new SqlParameter("@jour", maintenant.Date));
        var anciennes = await CriteresConsultation.SousListeAsync(baseGreffe, $"""
            SELECT a.Nom, a.Port, (SELECT COUNT(*) FROM rcs.Surete AS s WHERE s.IdNavire = a.Id) AS Prises,
                   (SELECT STRING_AGG(COALESCE(NULLIF(i.Denomination, ''), CONCAT(i.Patronyme, ' ', i.Prenoms)) + N' (' + FORMAT(c.Part, '0.##', 'fr-FR') + N' %)', ', ') WITHIN GROUP (ORDER BY c.Id)
                    FROM rcs.CoproprieteNavire AS c JOIN rcs.Identite AS i ON i.Id = c.IdIdentite WHERE c.IdNavire = a.Id) AS Coproprietaires
            FROM rcs.Navire AS b JOIN rcs.Navire AS a ON a.Id <> b.Id AND {MemeBateau("a")} WHERE b.Id = @id ORDER BY a.Id DESC
            """, r => [FormeLigne.Texte(r, "Nom"), QuartiersMaritimes.Nom(FormeLigne.Texte(r, "Port")), FormeLigne.Texte(r, "Coproprietaires"), FormeLigne.Texte(r, "Prises")], ct, new SqlParameter("@id", cle));
        var fiche = new FicheEcran(Procedure, id, v[Nom],
        [
            new SectionFiche(SectionBateau, [new(Nature, v[Nature]), .. Champs.Select(c => new ChampFiche(c.Libelle, v[c.Libelle]) { Modifiable = true })]),
            new SectionFiche(SectionCopropriete, [new(Coproprietaires, JsonSerializer.Serialize(parts.Select(p => p.Cellules))) { Modifiable = navire }]),
            new SectionFiche("Inscriptions liées", [CriteresConsultation.Tableau("Inscriptions du bateau", ["Inscription", "Date", "Type", "Débiteurs", "Situation", "Clé"], inscriptions)]),
            new SectionFiche("Fiches précédentes", [CriteresConsultation.Tableau("Anciennes fiches", ["Nom", "Port", "Copropriétaires", "Inscriptions"], anciennes)]),
        ]);
        return navire && !derniere ? fiche with { LectureSeule = true, Motif = Depassee } : fiche;
    }

    /// <summary>Les listes de la fiche : ports, domaines de commerce, et celles d'un coproprietaire. « Personne morale » reste dans les civilites : c'est elle qui dit une societe.</summary>
    public async Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct)
    {
        var listes = (await InscritsDuDossier.ListesAsync(baseGreffe, ct)).Where(l => l.Key is "civilites" or "formes" or "nationalites").ToDictionary(l => l.Key, l => l.Value);
        listes["ports"] = QuartiersMaritimes.Choix();
        listes["domaines"] = await InscritsDuDossier.CodesAsync(baseGreffe, $"SELECT Code, Libelle FROM {ListeDeCodes.Fermees["TYPE_DOMAINE_COMMERCE_NAVIRE"]} AS f ORDER BY 2", ct);
        return new ChoixEcran(null, new Dictionary<string, InscritAuDossier[]>(), CodeAChoisir.SansCodes(listes));
    }
}

/// <summary>La fiche d'un bateau telle que l'agent la saisit : les champs de l'ecran (Pont/EcransGeneres/Bateaux.cs) et leur colonne de rcs.Navire.</summary>
internal static class FicheBateau
{
    internal const string SectionBateau = "Bateau", SectionCopropriete = "Copropriété", Coproprietaires = "Copropriétaires", Navires = "Navires", Fluviaux = "Bateaux fluviaux";
    internal const string Nature = "Nature", Navire = "Navire", Fluvial = "Bateau fluvial", Enregistrement = "Numéro d'enregistrement", Immatriculation = "Numéro d'immatriculation", Nom = "Nom", Port = "Port",
        Domaine = "Domaine de commerce", Longueur = "Longueur", Jauge = "Jauge", DateImmatriculation = "Date d'immatriculation";
    internal const string Depassee = "Cette fiche a été remplacée par une plus récente : rouvrez le navire depuis la liste.";

    /// <summary>Un champ : sa colonne, sa longueur (0 : pas de limite), et s'il est d'un navire, d'un bateau fluvial ou (null) des deux.</summary>
    internal sealed record ChampBateau(string Libelle, string Colonne, int Longueur, bool? DuNavire);

    /// <summary>OPEG_BATEAU.Designer.cs (navire) et OPE_BATEAU_HF.Designer.cs (bateau fluvial) : les champs montres, leurs longueurs.</summary>
    internal static readonly ChampBateau[] Champs =
    [
        new(Enregistrement, "NumeroEnregistrement", 6, true), new(Immatriculation, "Abrege", 12, false), new(Nom, "Nom", 70, null), new(Port, "Port", 2, true), new("Registre", "Registre", 50, true),
        new(Domaine, "DomaineCommerce", 50, true), new(Longueur, "Longueur", 0, true), new(Jauge, "Jauge", 0, true), new("Nationalité", "Nationalite", 15, true),
        new("Numéro matricule douane", "NumeroMatriculeDouane", 5, true), new("Numéro OMI", "NumeroOmi", 7, true), new("Numéro CIN", "NumeroCoque", 15, true), new("Nom du gardien", "NomGardien", 70, true),
        new(DateImmatriculation, "DateImmatriculation", 0, false), new("Lieu d'immatriculation", "LieuImmatriculation", 35, false), new("Propriétaire", "Proprietaire", 0, false),
        new("Description", "Historique", 0, false),
    ];

    internal static readonly string Colonnes = string.Join(", ", Champs.Select(c => "b." + c.Colonne)) + $", {LecteurBateaux.EstNavire("b")} AS Navire, b.EstDerniere";

    internal static (Dictionary<string, string> Valeurs, bool Navire, bool Derniere) Lire(SqlDataReader r)
    {
        var navire = CriteresConsultation.EntierDe(r, "Navire") == 1;
        var v = Champs.ToDictionary(c => c.Libelle, c => c.DuNavire == !navire ? "" : c.Libelle switch
        {
            Longueur or Jauge => Nombre(CriteresConsultation.Decimal(r, c.Colonne)),
            DateImmatriculation => FormeLigne.DateFiche(FormeLigne.DateDe(r, c.Colonne)),
            _ => FormeLigne.Texte(r, c.Colonne),
        });
        v[Nature] = navire ? Navire : Fluvial;
        return (v, navire, r["EstDerniere"] is not false);
    }

    /// <summary>« 12,5 », comme l'agent l'ecrit ; vide sans valeur.</summary>
    internal static string Nombre(decimal? n) => n is { } d ? d.ToString("0.######", CultureInfo.GetCultureInfo("fr-FR")) : "";

    /// <summary>Un coproprietaire enregistre : sa ligne, l'identite et l'adresse qu'elle vise, et ses cellules aux titres de la liste de l'ecran.</summary>
    internal sealed record Part(int Id, int Identite, int? Adresse, Dictionary<string, string> Cellules)
    {
        internal const string Qui = "Nom ou raison sociale", Civilite = "Civilité", Prenoms = "Prénoms", NomUsage = "Nom d'usage", Nationalite = "Nationalité", Siren = "SIREN", Forme = "Forme juridique",
            Taux = "Part (%)", Gerant = "Gérant", Debut = "Date de début", Voie = "Adresse", CodePostal = "Code postal", Ville = "Ville";
        internal static readonly string[] Titres = [Qui, Civilite, Prenoms, NomUsage, Nationalite, Siren, Forme, Taux, Gerant, Debut, Voie, CodePostal, Ville];

        internal const string Requete = """
            SELECT c.Id, c.IdIdentite, c.IdAdresse, c.Part, c.EstGerant, c.DateDebut, i.Civilite, i.Denomination, i.Patronyme, i.Prenoms, i.NomUsage, i.Nationalite, i.SirenDeclare, i.FormeJuridique, p.Nature,
                   LTRIM(CONCAT(a.NumeroVoie, ' ' + NULLIF(a.ComplementNumero, ''), ' ' + NULLIF(a.TypeVoie, ''), ' ' + NULLIF(a.NomVoie, ''))) AS Voie, a.CodePostal, a.Localite
            FROM rcs.CoproprieteNavire AS c JOIN rcs.Identite AS i ON i.Id = c.IdIdentite JOIN rcs.Personne AS p ON p.Id = i.IdPersonne LEFT JOIN rcs.Adresse AS a ON a.Id = c.IdAdresse
            WHERE c.IdNavire = @id ORDER BY c.Id
            """;

        internal static Part Lire(SqlDataReader r)
        {
            string T(string c) => FormeLigne.Texte(r, c);
            var physique = T("Nature") == PersonnesRcs.Physique;
            return new((int)r["Id"], (int)r["IdIdentite"], r["IdAdresse"] as int?, new Dictionary<string, string>
            {
                ["id"] = T("Id"), [Qui] = physique && T("Patronyme").Length > 0 ? T("Patronyme") : T("Denomination"), [Civilite] = physique ? T("Civilite") : EntreeRepertoire.CiviliteMorale, [Prenoms] = T("Prenoms"),
                [NomUsage] = T("NomUsage"), [Nationalite] = T("Nationalite"), [Siren] = T("SirenDeclare"), [Forme] = T("FormeJuridique"), [Taux] = Nombre((decimal)r["Part"]),
                [Gerant] = FormeLigne.Case(r["EstGerant"] is true), [Debut] = FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateDebut")), [Voie] = T("Voie"), [CodePostal] = T("CodePostal"), [Ville] = T("Localite"),
            });
        }
    }
}
