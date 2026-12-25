using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Une ligne lue pour le Kbis XML, sans rien y retoucher : les blancs d'une saisie partent chez Infogreffe comme RIG v2 les envoie.</summary>
internal sealed class LigneKbis(Dictionary<string, object> colonnes)
{
    public string T(string c) => colonnes.TryGetValue(c, out var v) ? v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture)! : "";
    /// <summary>DBString.ValeurNullable : un texte vide ne s'ecrit pas.</summary>
    public string? Plein(string c) => T(c) is { Length: > 0 } v ? v : null;
    public DateTime? D(string c) => colonnes.GetValueOrDefault(c) as DateTime?;
    public bool B(string c) => colonnes.GetValueOrDefault(c) is true;
    public int? N(string c) => colonnes.TryGetValue(c, out var v) ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
    public decimal? M(string c) => colonnes.TryGetValue(c, out var v) ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;

    public static async Task<List<LigneKbis>> LireAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lues = new List<LigneKbis>();
        while (await r.ReadAsync(ct))
            lues.Add(new LigneKbis(Enumerable.Range(0, r.FieldCount).Where(i => !r.IsDBNull(i)).ToDictionary(r.GetName, r.GetValue, StringComparer.Ordinal)));
        return lues;
    }
}

/// <summary>Un code d'une liste, comme Infogreffe le recoit : TableRef\*.cs, proprietes CodeKBisXml et LibelleKBisXml. <paramref name="Plus"/> : la donnee propre a la liste.</summary>
internal sealed record CodeKbis(string Code, string Infogreffe, string Libelle, LigneKbis Plus);

/// <summary>Les listes de codes du Kbis XML, lues une fois pour tous les dossiers d'un passage.</summary>
internal sealed class ListesKbis
{
    private readonly Dictionary<string, Dictionary<string, CodeKbis>> listes = [];
    private ILookup<string, LigneKbis> communes = Array.Empty<LigneKbis>().ToLookup(_ => "");
    private Dictionary<string, LigneKbis> communesParInsee = [];

    /// <summary>Le greffe qui tient les adresses de la base (INFO_GREFFE.CODE_GREFFE_POURADRESSE).</summary>
    public string Ressort { get; private set; } = "";

    public CodeKbis? this[string liste, string code] => code.Length == 0 ? null : listes[liste].GetValueOrDefault(code.TrimEnd());

    private static readonly (string Nom, string Sql)[] Requetes =
    [
        ("Pays", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle, EstCee FROM ref.Pays"),
        ("Nationalite", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleMajuscule AS Libelle FROM ref.Nationalite"),
        ("Civilite", "SELECT Code, CodeInfogreffe AS Infogreffe, EstToujoursPersonnePhysique, EstToujoursPersonneMorale, EstSexeMasculin, EstSexeFeminin FROM ref.Civilite"),
        ("Forme", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle, TypeBeneficiaire, SiegeEtranger FROM ref.FormeJuridique"),
        ("Greffe", "SELECT g.Code, g.CodeInfogreffe AS Infogreffe, g.Ville AS Libelle, t.NomTribunalMinuscule AS Tribunal FROM ref.Greffe AS g LEFT JOIN ref.TypeGreffe AS t ON t.Code = g.TypeGreffe"),
        ("Voie", "SELECT Code, Libelle FROM ref.TypeVoie"),
        ("Departement", "SELECT Code, Code AS Infogreffe FROM ref.Departement"),
        ("Monnaie", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleMajuscule AS Libelle FROM ref.Monnaie"),
        ("Naf", "SELECT Code, Code AS Infogreffe, LibelleDeveloppe AS Libelle FROM ref.CodeNaf"),
        ("Ape", "SELECT Code, Code AS Infogreffe, LibelleDeveloppe AS Libelle FROM ref.CodeApe"),
        ("Fonction", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle FROM rcs.FonctionDirigeant"),
        ("Duree", "SELECT Code, LibelleDeveloppe AS Libelle FROM rcs.DureeSociete"),
        ("Mention", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle, AgregatInfogreffe FROM rcs.TypeMention"),
        ("Evenement", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle, DecisionInfogreffe, ActivitesCompatibles FROM rcs.TypeEvenementRegistre"),
        ("Acte", "SELECT Code, CodeInfogreffe AS Infogreffe, EstConfidentielRne FROM rcs.TypeActe"),
        ("Depot", "SELECT Code, EstComptesAnnuels FROM rcs.CategorieDepot"),
        ("Divergence", "SELECT Code, Code AS Infogreffe, Libelle FROM rcs.TypeDivergence"),
        ("Origine", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle FROM rcs.TypeOrigineFonds"),
        ("Exploitation", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle FROM rcs.ModeExploitation"),
        ("Role", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle FROM rcs.RoleEntourage"),
        ("Journal", "SELECT R_JOURNALANN_VALEUR AS Code, R_JOURNALANN_DEVELOPPE_EDIT AS Libelle FROM v2.JOURNAL_ANNONCES"),
        ("Fermeture", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleInfogreffe AS Libelle FROM rcs.DestinationEtablissement"),
        ("Arrivee", "SELECT R_MODEARRIVE_VALEUR AS Code, R_MODEARRIVE_INFOGREFFE AS Infogreffe FROM v2.MODE_ARRIVEE"),
        ("Registre", "SELECT R_TYPEREGIST_VALEUR AS Code, R_TYPEREGIST_INFOGREFFE AS Infogreffe FROM v2.TYPE_REGISTRE"),
    ];

    public static async Task<ListesKbis> LireAsync(SqlConnection cn, CancellationToken ct)
    {
        var lues = new ListesKbis();
        foreach (var (nom, sql) in Requetes)
        {
            var codes = new Dictionary<string, CodeKbis>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in await LigneKbis.LireAsync(cn, null, sql, ct)) codes.TryAdd(l.T("Code").TrimEnd(), new CodeKbis(l.T("Code"), l.T("Infogreffe"), l.T("Libelle"), l));
            lues.listes[nom] = codes;
        }
        var toutes = await LigneKbis.LireAsync(cn, null, "SELECT Nom, NomMinuscule, CodePostal, CodeInsee, CodeGreffe, Departement FROM ref.Commune ORDER BY CASE WHEN EstPerime = 0 THEN 1 ELSE 2 END, Id", ct);
        lues.communes = toutes.ToLookup(c => c.T("Nom").TrimEnd(), StringComparer.OrdinalIgnoreCase);
        lues.communesParInsee = toutes.GroupBy(c => c.T("CodeInsee")).ToDictionary(g => g.Key, g => g.First());
        lues.Ressort = (await LigneKbis.LireAsync(cn, null, "SELECT TOP (1) CodeGreffePourAdresse FROM ref.InformationGreffe", ct)).FirstOrDefault()?.T("CodeGreffePourAdresse") ?? "";
        return lues;
    }

    /// <summary>TYPE_GREFFE.GetTypeGreffeByCodeGreffe : « Tribunal de Commerce », sauf la ou la justice a un autre nom.</summary>
    public string Tribunal(string greffe) => this["Greffe", greffe]?.Plus.Plein("Tribunal") ?? "Tribunal de Commerce";

    public LigneKbis? CommuneParInsee(string insee) => communesParInsee.GetValueOrDefault(insee);

    /// <summary>COMMUNE.GetCommuneMin : le nom en minuscules accentuees, dans son departement ou celui de son code postal ; a defaut, une majuscule a chaque mot.</summary>
    public string NomMinuscule(string nom, string departement, string codePostal)
    {
        if (nom.Length == 0) return "";
        var (dpt, cp) = (departement.Trim(), codePostal.Trim());
        cp = cp.Length >= 3 && cp[..2] is "97" or "98" ? cp[..3] : cp.Length >= 2 ? cp[..2] : cp;
        var trouvee = communes[EcransMain.LectureExtraitKbis.NomDeCommune(nom).TrimEnd()]
            .FirstOrDefault(c => dpt.Length > 0 ? c.T("Departement").TrimEnd() == dpt : c.T("CodePostal").StartsWith(cp, StringComparison.Ordinal));
        return trouvee?.T("NomMinuscule") ?? EcransMain.ComposeurExtraitKbis.Majuscules(nom);
    }

    /// <summary>COMMUNE.GetCOMMUNE(nom, pays, departement, arrondissement) : le code INSEE d'une commune de naissance ; null hors de France ou si le nom est ambigu.</summary>
    public string? InseeNaissance(string nom, string pays, string departement, string arrondissement)
    {
        if (nom.Length == 0 || pays is not ("FRA" or "")) return null;
        nom = SansAccent(nom.Replace('-', ' ').Replace('\'', ' ').Trim());
        nom = nom.StartsWith("ST ", StringComparison.Ordinal) ? "SAINT " + nom[3..] : nom.StartsWith("STE ", StringComparison.Ordinal) ? "SAINTE " + nom[4..] : nom;
        var maximum = 0;
        foreach (var (ville, combien) in new[] { ("PARIS", 20), ("LYON", 9), ("MARSEILLE", 16) })
        {
            if (nom.Length > ville.Length + 1 && nom.StartsWith(ville + " ", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(nom[ville.Length + 1])) (arrondissement, nom) = (nom[(ville.Length + 1)..].Trim(), ville);
            if (nom.Equals(ville, StringComparison.OrdinalIgnoreCase)) maximum = combien;
        }
        var ardt = "";
        if (maximum > 0)
        {
            var chiffres = new string([.. arrondissement.SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit)]);
            ardt = chiffres.Length == 0 || !int.TryParse(chiffres, out var n) || n == 0 || n > maximum ? "01" : chiffres.PadLeft(2, '0');
        }
        if (string.IsNullOrWhiteSpace(departement)) return communes[nom].ToList() is [var seule] ? seule.Plein("CodeInsee") : null;
        return communes[nom].FirstOrDefault(c => c.T(departement.Length == 2 ? "CodeInsee" : "CodePostal").StartsWith(departement, StringComparison.OrdinalIgnoreCase)
            && (ardt.Length == 0 || c.T("CodePostal").TrimEnd().EndsWith(ardt, StringComparison.Ordinal)))?.Plein("CodeInsee");
    }

    private static string SansAccent(string nom)
        => new([.. nom.Replace("œ", "oe").Replace("Œ", "oe").Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
}

/// <summary>Les lignes d'un dossier dont son Kbis XML complet est fait (KbisXml.cs), chaque collection avec le filtre et l'ordre de RIG v2 (DossierRCS.cs:1000-1420).</summary>
internal sealed partial class DossierKbis
{
    public required LigneKbis Dossier { get; init; }
    /// <summary>Infogreffe n'a pas dit si la societe existe deja : le Kbis part sans EUID, jamais avec un EUID qui en contredirait un autre.</summary>
    public bool EuidSuspendu { get; private set; }
    internal DossierKbis SansEuid() { EuidSuspendu = true; return this; }
    public LigneKbis? Morale { get; init; }
    public LigneKbis? Physique { get; init; }
    public LigneKbis? Activite { get; init; }
    public List<LigneKbis> Etablissements { get; init; } = [];
    public List<LigneKbis> Activites { get; init; } = [];
    public List<LigneKbis> Branches { get; init; } = [];
    public List<LigneKbis> Mutations { get; init; } = [];
    public List<LigneKbis> Locations { get; init; } = [];
    public List<LigneKbis> Entourages { get; init; } = [];
    public List<LigneKbis> Conditions { get; init; } = [];
    public List<LigneKbis> HorsRessort { get; init; } = [];
    public List<LigneKbis> Dirigeants { get; init; } = [];
    public List<LigneKbis> Representants { get; init; } = [];
    public List<LigneKbis> Situations { get; init; } = [];
    public List<LigneKbis> Domaines { get; init; } = [];
    public List<LigneKbis> Patrimoines { get; init; } = [];
    public List<LigneKbis> Beneficiaires { get; init; } = [];
    public List<LigneKbis> Mentions { get; init; } = [];
    public List<LigneKbis> Actions { get; init; } = [];
    public List<LigneKbis> Evenements { get; init; } = [];
    public List<LigneKbis> Depots { get; init; } = [];
    public List<LigneKbis> Actes { get; init; } = [];
    public List<LigneKbis> Exercices { get; init; } = [];
    public List<LigneKbis> Divergences { get; init; } = [];
    public List<LigneKbis> Signalements { get; init; } = [];
    public required IReadOnlyDictionary<int, LigneKbis> Adresses { get; init; }

    private const string Dans = "(SELECT CONVERT(int, NULLIF(x.value, '')) FROM STRING_SPLIT(@ids, ',') AS x)", DuDossier = "SELECT e.Id FROM rcs.Etablissement AS e WHERE e.IdDossier = @id",
        DesActions = "SELECT a.Id FROM rcs.Action AS a WHERE a.IdDossier = @id", DesDepots = "SELECT a.IdDepot FROM rcs.Action AS a WHERE a.IdDossier = @id AND a.IdDepot IS NOT NULL";

    private const string ColonnesAdresse = "Id, PreAdresse, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, BoitePostale, SuiteAdresse, CodePostal, Localite, Cedex, Pays, CodeInsee";

    /// <summary>D'ou vient le fonds de chaque etablissement et de chaque branche du dossier : une mutation ou une location-gerance, aux memes noms.</summary>
    private static string Fonds(string nature, string plus, string condition = "") => $"""
        SELECT f.Id, f.IdActivite AS IdBranche, f.IdEntourage, f.TexteActe, f.JournalAnnonces AS Journal, f.DateAnnonce AS Parution, f.LienAnnonces AS Lien, f.DateSecondeAnnonce AS Seconde, {plus}
        FROM rcs.OrigineFonds AS f WHERE f.Nature = N'{nature}' AND f.IdEtablissement IN ({DuDossier}){condition} ORDER BY f.Id
        """;

    public static async Task<DossierKbis?> LireAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        Task<List<LigneKbis>> Lire(string sql, IEnumerable<int?>? ids = null)
            => LigneKbis.LireAsync(cn, null, sql, ct, ids is null ? [("@id", id)] : [("@id", id), ("@ids", string.Join(',', ids.OfType<int>().Distinct()))]);
        if ((await Lire("""
            SELECT Id, TypeRcs, NumeroGestion, NumeroAnterieur, Siren, EstSirenProvisoire, DateImmatriculation, DatePremiereImmatriculation, DateRadiation, DateCessation, DateDebutActivite,
                   EstSansActivite, EstAutoEntrepreneur, EstEirl, Euid FROM rcs.Dossier WHERE Id = @id AND Genre = N'Rcs'
            """)).FirstOrDefault() is not { } dossier) return null;
        var type = dossier.T("TypeRcs");
        var type1 = type == "AC" || type.EndsWith('1');
        var morale = (await Lire("""
            SELECT m.IdInscrit, m.Denomination, m.Sigle, m.FormeJuridique, m.EstAssocieUnique, m.EstSansDuree, m.DureeSociete, m.DateExpiration, m.ClotureStatutaire, m.DateDissolution, m.EstSansDirigeant,
                   m.EstEconomieSociale, m.EstMission, m.DateEffetMission, m.EstCapitalVariable, m.MontantCapital, m.MonnaieCapital, m.CapitalMinimum, d.DateAgrement
            FROM rcs.InscritMoral AS m JOIN rcs.DossierMorale AS d ON d.IdDossier = m.IdDossier WHERE m.IdDossier = @id
            """)).FirstOrDefault();
        var physique = morale is not null ? null : (await Lire("""
            SELECT Patronyme, Prenoms, NomUsage, Pseudonyme, PrenomPseudonyme, DateNaissance, NaissanceNonControlee AS AnneeNaissance, LieuNaissance, DepartementNaissance AS Departement,
                   ArrondissementNaissance AS Arrondissement, PaysNaissance AS PaysNaissance, PaysNaissance AS PaysCommune, Nationalite, Civilite, IdAdresseDomicile AS IdAdresse, EstForain, EstConjointCollaborateur,
                   EstConjointSalarie FROM rcs.InscritPhysique WHERE IdDossier = @id
            """)).FirstOrDefault();

        var etablissements = await Lire($"""
            SELECT Id, TypeAdresse, Ordre, EstSupprime AS Supprime, NumeroInfogreffe AS Numero, CodeGreffe AS Greffe, IdAdresse, {Import.Etablissements.ActiviteDe("et")} AS IdActivite, Nic, DateDebut AS Debut,
                   DateFin AS Fin, Destination AS MotifFermeture, NomCommercial, Enseigne, StatutLocal, Domiciliataire, SirenDomiciliataire, GreffeDomiciliataire, OrigineFonds AS Origine, TexteOrigine,
                   ModeExploitation AS Exploitation, TexteExploitation, {Import.Etablissements.MutationDe("et")} AS IdMutation, {Import.Etablissements.LocationDe("et")} AS IdLocation, EstEnAttentePiece AS AttentePiece,
                   {Import.Etablissements.NomDomaineDe("et")} AS NomDomaine, EstCommercial, Categorie, IdActionOuverture AS IdAction, IdActionFermeture AS IdActionFin, EstAmbulant, NumeroGestion, NumeroEtranger,
                   LieuEtranger, CodeRegistreEtranger AS RegistreEtranger, Euid, LibelleRegistreEtranger AS LibelleRegistre, LangueRegistreEtranger AS LangueRegistre,
                   DenominationEtrangere AS LibelleDenomination, LangueDenominationEtrangere AS LangueDenomination, FormeJuridiqueEtrangere AS FormeBris
            FROM rcs.Etablissement AS et WHERE IdDossier = @id ORDER BY Ordre, TypeAdresse DESC
            """);
        var branches = await Lire("""
            SELECT Id, IdEtablissement, Enseigne, ActiviteDeclaree AS Activite, EstAmbulante AS Ambulante, EstSaisonniere AS Saisonniere, EstPermanente AS Permanente, DateDebut AS Debut,
                   EstEnAttentePiece AS AttentePiece, OrigineFonds AS Origine, ModeExploitation AS Exploitation
            FROM rcs.Activite WHERE IdDossier = @id AND Niveau = N'Branche' AND EstSupprimee = 0 AND ISNULL(TypeAdresse, '') <> 'NQ' ORDER BY Ordre
            """);
        var mutations = await Lire(Fonds("Mutation", "f.ElectionDomicile AS Election", " AND f.Montant <> -1"));
        var locations = await Lire(Fonds("LocationGerance", "f.DateEffet AS Effet, f.DateExpiration AS Expiration, f.EstTaciteReconduction AS Tacite, f.TexteDerogation AS Derogation"));
        // Celui de la societe elle-meme : ni d'un etablissement, ni nomme par l'origine d'un fonds (celle d'une mutation ecartee, au prix de -1, ne compte pas).
        const string deLaSociete = "(e.IdEtablissement IS NULL AND NOT EXISTS (SELECT 1 FROM rcs.OrigineFonds AS o WHERE o.IdEntourage = e.Id))";
        // Propre : celui d'un etablissement ou d'une branche, vivant et nomme ; Bris : celui d'une transformation transfrontaliere (MentionObservation._LoadEntourages).
        var entourages = await Lire($"""
            SELECT e.Id, CASE WHEN e.IdActivite IS NULL THEN e.IdEtablissement END AS IdEtablissement, e.IdActivite AS IdBranche, e.Role, e.Civilite, e.Patronyme, e.Prenoms, e.NomUsage, e.DateNaissance,
                   e.LieuNaissance, e.DepartementNaissance AS Departement, e.ArrondissementNaissance AS Arrondissement, e.PaysNaissance, e.PaysNaissance AS PaysCommune, e.Nationalite, e.IdAdresse,
                   e.Denomination, e.Sigle, e.FormeJuridique, e.Siren, e.CodeGreffe AS Greffe, e.NumeroEtranger, e.LieuEtranger, e.CodeRegistreEtranger AS RegistreEtranger, e.Euid,
                   e.LibelleRegistreEtranger AS LibelleRegistre, e.LangueRegistreEtranger AS LangueRegistre, e.DenominationEtrangere AS LibelleDenomination,
                   e.LangueDenominationEtrangere AS LangueDenomination, e.FormeJuridiqueEtrangere AS FormeBris, e.Texte AS Complement, e.SensDateRole AS SensDate,
                   e.DateRole AS DateEntourage,
                   CONVERT(bit, CASE WHEN e.EstSupprime = 0 AND (ISNULL(CONVERT(varchar(30), e.Denomination), '') <> '' OR ISNULL(e.Patronyme, '') <> '' OR ISNULL(e.NomUsage, '') <> '') THEN 1 ELSE 0 END) AS Propre,
                   CONVERT(bit, CASE WHEN e.EstSupprime = 0 AND e.Role = 'FU' AND ({deLaSociete} OR e.IdActivite IS NULL AND e.IdEtablissement IN
                       (SELECT x.Id FROM rcs.Etablissement AS x WHERE x.IdDossier = @id AND x.TypeAdresse IN ('EPM', 'AEPM'))) THEN 1 ELSE 0 END) AS Bris
            FROM rcs.EntourageNomme AS e WHERE e.IdDossier = @id AND (e.IdEtablissement IS NOT NULL OR {deLaSociete} OR e.Id IN {Dans}) ORDER BY e.Ordre
            """, mutations.Concat(locations).Select(m => m.N("IdEntourage")));
        var horsRessort = await Lire("""
            SELECT NumeroInfogreffe AS Numero, TypeRcs, EstSupprimee AS Supprime, IdAdresse, CodeGreffe AS Greffe, Pays, Activite,
                   NumeroEtranger, LieuRegistre, CodeRegistreEtranger AS RegistreEtranger, Euid, LibelleRegistreEtranger AS LibelleRegistre,
                   LangueRegistreEtranger AS LangueRegistre, DenominationEtrangere AS LibelleDenomination, LangueDenominationEtrangere AS LangueDenomination
            FROM rcs.ImmatriculationExterieure WHERE IdDossier = @id ORDER BY Ordre
            """);
        const string etatCivil = "Patronyme, Prenoms, NomUsage, DateNaissance, LieuNaissance, DepartementNaissance AS Departement, PaysNaissance, Nationalite, Civilite, IdAdresse";
        var dirigeants = !type1 ? [] : await Lire($"""
            SELECT Id, Ordre, NumeroInfogreffe AS Numero, IdAction, EstPhysique, EstSupprime, EstAdresseOccultee, Fonction, DateEntree, DateFin, EngagementSociete, TypeConjoint, IdSituationMatrimoniale,
                   TexteRepresentation, ArrondissementNaissance AS Arrondissement, PaysNaissance AS PaysCommune, NaissanceNonControlee AS AnneeNaissance, Pseudonyme, PrenomPseudonyme, Denomination, Sigle,
                   FormeJuridique, EstAssocieUnique, Siren, CodeGreffe AS Greffe, {etatCivil}
            FROM rcs.DirigeantNomme WHERE IdDossier = @id ORDER BY Ordre
            """);
        var representants = dirigeants.Count == 0 ? [] : await Lire($"""
            SELECT Id, IdDirigeant, EstAdresseOccultee, ArrondissementNaissance AS Arrondissement, PaysNaissance AS PaysCommune, Denomination, FormeJuridique, Siren, CodeGreffe AS Greffe, {etatCivil}
            FROM rcs.RepresentantNomme WHERE EstSupprime = 0 AND IdDirigeant IN (SELECT g.Id FROM rcs.Dirigeant AS g WHERE g.IdDossier = @id) ORDER BY Ordre
            """);
        var situations = await Lire($"""
            SELECT Id, IdDossier, EstAdresseOccultee, ArrondissementNaissance AS Arrondissement, PaysSituation AS PaysCommune, NaissanceNonControlee AS AnneeNaissance, {etatCivil}
            FROM rcs.SituationNommee WHERE IdDossier = @id OR Id IN {Dans} ORDER BY Id
            """, dirigeants.Select(d => d.N("IdSituationMatrimoniale")));
        var beneficiaires = !type1 ? [] : await Lire($"""
            SELECT Id, DateEffet, NaissanceNonControlee AS AnneeNaissance, PaysNaissance AS PaysCommune, PartCapital, PartVotes, CapitalDirect, CapitalDirectPlein, CapitalDirectNu, CapitalIndivision,
                   CapitalIndivisionPlein, CapitalIndivisionNu, CapitalSociete, CapitalSocietePlein, CapitalSocieteNu, VotesDirect, VotesDirectPlein, VotesDirectNu, VotesDirectUsufruit, VotesIndivision,
                   VotesIndivisionPlein, VotesIndivisionNu, VotesIndivisionUsufruit, VotesIndirect, VotesSociete, VotesSocietePlein, VotesSocieteNu, VotesSocieteUsufruit, PartPlacement, PartPlacementDirecte,
                   PartPlacementIndirecte, EstTitulaire, AVocation, PeutNommer, ParAutreMoyen, EstRepresentantLegal, DecideEnAssemblee, EstGestionDeleguee, DenominationGestion, SirenGestion, CodeGreffe,
                   IdAdresseGestion, {etatCivil}
            FROM rcs.BeneficiaireNomme WHERE IdDossier = @id AND EstSupprime = 0 ORDER BY Id
            """);
        var patrimoines = await Lire("""
            SELECT NumeroInfogreffe AS Numero, Ordre, Denomination, Objet, ClotureExercice AS Cloture, Registre, LieuRegistre, NumeroDepotInitial AS NumeroDepot, DateDepotInitial AS DateDepot,
                   EstOpposable AS Opposabilite, DateRenoncement AS Renoncement, IdAdresse, IdActionDebut AS IdAction, IdActionFin
            FROM rcs.PatrimoineAffecte WHERE IdDossier = @id ORDER BY DateDepotInitial
            """);
        return new DossierKbis
        {
            Dossier = dossier, Morale = morale, Physique = physique, Etablissements = etablissements, Branches = branches, Mutations = mutations, Locations = locations, Entourages = entourages,
            HorsRessort = horsRessort, Dirigeants = dirigeants, Representants = representants, Situations = situations, Beneficiaires = beneficiaires, Patrimoines = patrimoines,
            Activite = !type1 ? null : (await Lire("SELECT ActiviteDeclaree AS Activite, CodeNaf AS Naf, CodeApe AS Ape FROM rcs.Activite WHERE IdDossier = @id AND Niveau = N'Inscrit'")).FirstOrDefault(),
            Activites = await Lire($"""
                SELECT Id, ActiviteDeclaree AS Activite, EstAmbulante AS Ambulante, EstSaisonniere AS Saisonniere, EstPermanente AS Permanente, CodeNaf AS Naf,
                       CodeApe AS Ape FROM rcs.Activite WHERE Id IN {Dans}
                """, etablissements.Select(e => e.N("IdActivite"))),
            Conditions = await Lire($"""
                SELECT CASE WHEN IdActivite IS NULL THEN IdEtablissement END AS IdEtablissement, IdActivite AS IdBranche, Autorite, DateDelivrance AS Delivrance, DateEcheance AS Echeance
                FROM rcs.ConditionExercice WHERE IdEtablissement IN ({DuDossier}) ORDER BY Id
                """),
            Domaines = morale is null ? [] : await Lire("SELECT Nom FROM rcs.NomDomaine WHERE IdDossier = @id AND IdEtablissement IS NULL AND ISNULL(Etat, '') <> 'Supprime' ORDER BY Nom"),
            Mentions = await Lire("""
                SELECT Id, IdAction, Ordre, NumeroInfogreffe AS Numero, TypeMention, EstDiffusable, EstDiffusableHistorique, NumeroMention, DateMention, Texte
                FROM rcs.Mention WHERE IdDossier = @id AND NOT (EstDiffusable = 0 AND EstDiffusableHistorique = 0) ORDER BY Ordre, Id
                """),
            Actions = await Lire("""
                SELECT a.Id, a.IdDepot, a.IdInscriptionRegistre, i.NumeroChrono, i.DateFormalite, i.EstEnvoyeeInpi, i.Id AS IdInscription, p.Id AS IdPassage, p.NumeroLiaison AS Liasse,
                       p.AncienNumeroLiaison AS AncienneLiasse
                FROM rcs.Action AS a LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre LEFT JOIN rcs.PassageCfe AS p ON p.Id = a.IdPassageCfe
                WHERE a.IdDossier = @id ORDER BY i.DateFormalite, i.NumeroChrono
                """),
            Evenements = await Lire($"SELECT Id, IdAction, TypeEvenement, DateEffet, Texte FROM rcs.EvenementRegistre WHERE IdAction IN ({DesActions}) ORDER BY Ordre"),
            Depots = await Lire($"""
                SELECT d.Id, a.Id AS IdAction, d.IdExercice, d.NumeroDepot, d.DateDepot, d.CategorieDepot, d.EstEnvoyeInpi, d.NumeroDepotAnnule, d.NumeroDepotRemplace, d.EstConfidentiel, d.EstResultatConfidentiel,
                       d.EstPresentationSimplifiee,
                       (SELECT TOP (1) v.ARRV_MODE_ARRIVEE FROM v2.ARRIVEE AS v JOIN v2.DEMANDE AS m ON m.DMND_ID_ARRV = v.ARRV_ID_ARRV WHERE m.DMND_ID_ACTRC = a.Id ORDER BY m.DMND_ID_DMND) AS ModeArrivee
                FROM rcs.Depot AS d JOIN rcs.Action AS a ON a.IdDepot = d.Id WHERE a.IdDossier = @id ORDER BY d.DateDepot, d.NumeroDepot
                """),
            Actes = await Lire($"SELECT Id, IdDepot, Ordre, TypeActe, DateActe, EstSansDocument, NumeroInfogreffe AS Numero FROM rcs.ActeDepose WHERE IdDepot IN ({DesDepots}) ORDER BY Ordre"),
            Exercices = await Lire("""
                SELECT Id, DateCloture, TypeExercice, Duree, DateLimiteAssemblee, Monnaie, NombreSalaries, ChiffreAffaires, Resultat FROM rcs.Exercice WHERE IdDossier = @id ORDER BY DateCloture
                """),
            Divergences = await Lire("SELECT Id, IdAction, CreeLe FROM rcs.Divergence WHERE IdDossier = @id ORDER BY Id"),
            Signalements = await Lire($"""
                SELECT v.Id AS IdDivergence, v.CreeLe, d.TypeDivergence, d.IdBeneficiaireEffectif FROM rcs.Divergence AS v JOIN rcs.DivergenceDetail AS d ON d.IdDivergence = v.Id
                WHERE v.IdAction IN ({DesActions}) AND v.Statut = 0 ORDER BY v.Id, d.Id
                """),
            Adresses = (await Lire($"""
                SELECT {ColonnesAdresse} FROM rcs.Adresse WHERE Id IN {Dans}
                """, new[] { physique }.OfType<LigneKbis>().Concat(etablissements).Concat(entourages).Concat(horsRessort).Concat(dirigeants).Concat(representants).Concat(situations).Concat(beneficiaires).Concat(patrimoines)
                .SelectMany(l => new[] { l.N("IdAdresse"), l.N("IdAdresseGestion") }))).ToDictionary(a => a.N("Id")!.Value),
        };
    }

    // ================================================================================================= les numeros d'Infogreffe

    /// <summary>
    /// MajNumInfogreffe (DossierXml.cs, Etablissement.cs, EtablissementsHorsRessort.cs) : une ligne neuve prend le numero suivant, et le garde ; Infogreffe la reconnait par lui d'un Kbis a l'autre.
    /// Un etablissement qui remplace le precedent prend le sien. Une ligne « ancienne » non supprimee l'est ici, comme RIG v2.
    /// </summary>
    public static async Task NumeroterAsync(SqlConnection cn, SqlTransaction tx, int id, CancellationToken ct)
    {
        static string Suite(string table, string colonne, string dossier, string cle, string dossiers) => $"""
            UPDATE x SET {colonne} = x.Suivant FROM (SELECT t.{colonne}, ROW_NUMBER() OVER (PARTITION BY t.{dossier} ORDER BY t.{cle})
                + ISNULL((SELECT MAX(m.{colonne}) FROM {table} AS m WHERE m.{dossier} = t.{dossier}), 0) AS Suivant FROM {table} AS t WHERE t.{colonne} IS NULL AND t.{dossier} IN ({dossiers})) AS x;
            """;
        const string maximum = "(SELECT MAX(m.n) FROM (SELECT ISNULL(MAX(e.NumeroInfogreffe), 0) AS n FROM rcs.Etablissement AS e WHERE e.IdDossier = @id UNION ALL SELECT ISNULL(MAX(h.NumeroInfogreffe), 0) FROM rcs.ImmatriculationExterieure AS h WHERE h.IdDossier = @id) AS m)";
        static string Etablissement(string filtre) => $"""
            UPDATE x SET NumeroInfogreffe = x.Suivant FROM (SELECT NumeroInfogreffe, ROW_NUMBER() OVER (ORDER BY Id) + {maximum} AS Suivant
                FROM rcs.Etablissement WHERE IdDossier = @id AND ISNULL(NumeroInfogreffe, 0) = 0{filtre}) AS x;
            """;
        await using var cmd = new SqlCommand($"""
            {Suite("rcs.PatrimoineAffecte", "NumeroInfogreffe", "IdDossier", "Id", "@id")}
            {Suite("rcs.Dirigeant", "NumeroInfogreffe", "IdDossier", "Id", "@id")}
            {Suite("rcs.Mention", "NumeroInfogreffe", "IdDossier", "Id", "@id")}
            {Suite("rcs.ActeDepose", "NumeroInfogreffe", "IdDepot", "Id", DesDepots)}
            UPDATE e SET EstSupprime = 1 FROM rcs.Etablissement AS e JOIN ref.TypeAdresse AS t ON t.Code = e.TypeAdresse AND t.EstAncienEtablissement = 1 WHERE e.EstSupprime = 0 AND e.IdDossier = @id;
            UPDATE rcs.Etablissement SET NumeroInfogreffe = -1 WHERE IdDossier = @id AND ISNULL(NumeroInfogreffe, 0) = 0
                AND (TypeAdresse IN ('SPP', 'ASP') OR TypeAdresse LIKE 'X%' OR TypeAdresse LIKE '%NQ%');
            {Etablissement(" AND EstSupprime = 1")}
            UPDATE e SET NumeroInfogreffe = p.NumeroInfogreffe FROM rcs.Etablissement AS e JOIN rcs.Etablissement AS p ON p.IdDossier = e.IdDossier AND p.IdActionFermeture = e.IdActionOuverture
                AND (p.TypeAdresse = 'A' + e.TypeAdresse OR (e.TypeAdresse = 'SPM' AND p.TypeAdresse = 'AHRM')
                     OR (e.TypeAdresse = 'HRM' AND p.TypeAdresse = 'ASM') OR (e.TypeAdresse = 'EPM' AND p.TypeAdresse = 'AESM') OR (e.TypeAdresse = 'ESM' AND p.TypeAdresse = 'AEPM'))
                WHERE e.IdDossier = @id AND ISNULL(e.NumeroInfogreffe, 0) = 0;
            {Etablissement("")}
            UPDATE x SET NumeroInfogreffe = x.Suivant FROM (SELECT NumeroInfogreffe, ROW_NUMBER() OVER (ORDER BY Id) + {maximum} AS Suivant
                FROM rcs.ImmatriculationExterieure WHERE IdDossier = @id AND ISNULL(NumeroInfogreffe, 0) = 0) AS x;
            """, cn, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
