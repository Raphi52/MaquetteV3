using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES CHAMPS DE RIG v2 QUE L'INSCRIPTION N'AVAIT PAS (plan-502d009e, lot 2, 30/12/2026) : les clauses de la créance (OPE_CREANCE_ENDETTEMENT), la description du bien
/// (OPEG_BIEN_CONCERNE), le matricule employeur (OPEG_DEBITEUR), la date d'effet, un débiteur ou un créancier personne physique, un créancier du répertoire du greffe. Un champ simple est une
/// ligne de <see cref="Complements"/> : la règle par type (ReglesInscription) et l'écriture la lisent toutes les deux.
/// </summary>
internal sealed partial class EcrivainInscriptionsEndettement
{
    internal enum NatureSaisie { Texte, Date, Montant, Case, Code }

    /// <summary>Un champ de plus : son étape, son libellé, le réglage du greffe qui le montre, sa colonne et sa nature ; <paramref name="Taille"/> : celle de la colonne ;
    /// <paramref name="Liste"/> : la liste de codes de RIG v2 ; <paramref name="Types"/> : les seuls types qui le portent, quand RIG v2 l'écrit en dur.</summary>
    internal sealed record Complement(string Etape, string Champ, string? Reglage, string Colonne, NatureSaisie Nature, int Taille = 0, string? Liste = null, string[]? Types = null);

    internal const string ChampMatricule = "Matricule employeur", ChampDateEffet = "Date d'effet", ChampExigibilite = "Date d'exigibilité", ChampTypeBien = "Type de bien", ChampCategorieBien = "Catégorie du bien",
                          ChampAdresseBien = "Adresse du bien", ChampCodePostalBien = "Code postal du bien", ChampVilleBien = "Ville du bien", ChampBiensSuivants = "Biens suivants",
                          ChampPrixMateriel = "Prix du matériel", ChampPrixMarchandises = "Prix des marchandises", ChampPrixIncorporels = "Prix des éléments incorporels";

    /// <summary>Un débiteur hors RCS ou un créancier personne physique : sa civilité (vide ou PM : une société), ses prénoms ; le nom va dans la dénomination.</summary>
    internal const string ChampCiviliteDebiteur = "Civilité du débiteur", ChampPrenomsDebiteur = "Prénoms du débiteur", ChampNaissanceDebiteur = "Date de naissance du débiteur",
                          ChampLieuNaissanceDebiteur = "Lieu de naissance du débiteur", ChampCiviliteCreancier = "Civilité du créancier", ChampPrenomsCreancier = "Prénoms du créancier",
                          ChampNomUsageCreancier = "Nom d'usage du créancier", ChampRepertoire = "Créancier répertorié", ChampAdresseDomicile = "Adresse du domicile élu",
                          ChampCodePostalDomicile = "Code postal du domicile élu", ChampVilleDomicile = "Ville du domicile élu";

    internal const string ColCivilite = "Civilité", ColPrenoms = "Prénoms", ColNomUsage = "Nom d'usage", ColNaissance = "Date de naissance", ColLieuNaissance = "Lieu de naissance",
                          ColAdresseDomicile = "Adresse du domicile élu", ColCodePostalDomicile = "Code postal du domicile élu", ColVilleDomicile = "Ville du domicile élu",
                          ColDesignationBien = "Désignation";

    internal static readonly Complement[] Complements =
    [
        new(Creance, "Taux d'intérêt", "EtatCreEndTauxInteret", "TauxInteret", NatureSaisie.Texte, 64),
        new(Creance, "Date d'échéance", "EtatCreEndDateEcheance", "DateEcheance", NatureSaisie.Date),
        new(Creance, "Créances futures", "EtatCreEndCreancesFutures", "CreancesFutures", NatureSaisie.Texte, 256),
        new(Creance, "Sauf mémoire", "GererCreEndSaufMemoire", "EstSaufMemoire", NatureSaisie.Case),
        new(Creance, "Dispositions particulières", "EtatCreEndDisposPart", "AvecDispositionsParticulieres", NatureSaisie.Case),
        new(Creance, "Convention particulière (article 244 du code des douanes)", "EtatCreEndConvPartArt244", "AvecArticle244", NatureSaisie.Case),
        new(Creance, "Faculté d'aliéner les choses fongibles", "EtatCreEndAlienerFongible", "SontChosesAlienables", NatureSaisie.Case),
        new(Creance, "Faculté de déplacer les choses fongibles", "EtatCreEndDeplaceFongible", "SontChosesDeplacables", NatureSaisie.Case),
        new(Creance, "Faculté d'aliéner les parts sociales", "EtatCreEndAlienerParSoc", "SontPartsAlienables", NatureSaisie.Case),
        new(Creance, "Action résolutoire", "EtatCreEndActionResol", "AvecActionResolutoire", NatureSaisie.Case),
        new(Creance, "Pacte commissoire", "EtatCreEndExistePacteCom", "AvecPacteCommissoire", NatureSaisie.Case),
        new(Creance, "Marque, brevet, dessin ou modèle", "EtatCreEndElementsPropInt", "AvecProprieteIndustrielle", NatureSaisie.Case),

        new(Bien, ChampTypeBien, null, "TypeBien", NatureSaisie.Code, 3, "TYPE_BIEN"),
        new(Bien, ChampCategorieBien, null, "CategorieBien", NatureSaisie.Code, 5, "TYPE_CATEGORIE_BIEN", [TypeGage]),
        new(Bien, "Désignation du contrat", "EtatBienConDesignContrat", "DesignationContrat", NatureSaisie.Texte, 256),
        new(Bien, "Immatriculation", "EtatBienConImmatBien", "NumeroImmatriculation", NatureSaisie.Texte, 128),
        new(Bien, "Quantité", null, "Nombre", NatureSaisie.Texte, 10, null, [TypeGage, TypeGageStocks]),
        new(Bien, "Qualité", null, "Qualite", NatureSaisie.Texte, 256, null, [TypeGage, TypeGageStocks]),
        new(Bien, "Marque", null, "Marque", NatureSaisie.Texte, 128, null, [TypeGage]),
        new(Bien, "Numéro de série", null, "NumeroSerie", NatureSaisie.Texte, 128, null, [TypeGage]),
        new(Bien, "Gardien", null, "Gardien", NatureSaisie.Texte, 256, null, [TypeGageStocks]),
        new(Bien, "Valeur", null, "Valeur", NatureSaisie.Montant, 0, null, [TypeGageStocks]),
        new(Bien, "Diminution du stock engagé", null, "AvecDiminutionStocks", NatureSaisie.Case, 0, null, [TypeGageStocks]),
        new(Bien, ChampPrixMateriel, "EtatBienConPrix", "PrixMateriel", NatureSaisie.Montant),
        new(Bien, ChampPrixMarchandises, "EtatBienConPrix", "PrixMarchandise", NatureSaisie.Montant),
        new(Bien, ChampPrixIncorporels, "EtatBienConPrix", "PrixElementIncorporel", NatureSaisie.Montant),
        new(Bien, "Matériel susceptible d'être déplacé", "GererBienConDeplacement", "EstDeplacable", NatureSaisie.Case),
        new(Bien, "Facture annexée au bordereau", "GererBienConFactuAnnexBor", "AvecFactureAnnexee", NatureSaisie.Case),
        new(Bien, "Autres éléments", "EtatBienConAutresElements", "AutresElements", NatureSaisie.Texte, 2000),
    ];

    internal const string TypeGageStocks = "K";

    /// <summary>Les colonnes d'un bien suivant : sa désignation, son adresse, et les compléments que RIG v2 répète par bien (OPEGS_BIEN_CONCERNE) d'un nantissement de fonds ou d'un privilège de vendeur.</summary>
    internal static readonly string[] ColonnesBiens = [ColDesignationBien, ChampTypeBien, ColAdresse, ColCodePostal, ColVille, "Autres éléments", ChampPrixMateriel, ChampPrixMarchandises, ChampPrixIncorporels];

    /// <summary>L'état d'un complément pour un type : le réglage du greffe, ou les types que RIG v2 écrit en dur. Sans réglage, il est offert.</summary>
    internal static string EtatDuComplement(Complement c, string type, Func<string, string> etat)
        => c.Champ == ChampTypeBien ? (type is TypeGage or TypeNantissementParts ? RegleDeChamp.Masque : RegleDeChamp.Facultatif)
         : c.Types is { } types ? (types.Contains(type) ? RegleDeChamp.Facultatif : RegleDeChamp.Masque)
         : etat(c.Reglage!);

    /// <summary>Un bien saisi : ses colonnes, son adresse, et s'il n'a que des parts ou une catégorie incorporelle (l'article d'un gage en dépend).</summary>
    private sealed record BienSaisi(string Description, Dictionary<string, object?> Colonnes, FacturationV2.AdresseSaisie? Adresse)
    {
        public string? Categorie => Colonnes.GetValueOrDefault("CategorieBien") as string;
    }

    /// <summary>Ce que les compléments donnent à écrire.</summary>
    private sealed record ComplementsLus(Dictionary<string, object?> Surete, IReadOnlyList<BienSaisi> Biens, string? Matricule);

    /// <summary>Lit et contrôle les compléments, avant toute écriture ; une réclamation, une attente ou un refus n'enregistre pas l'inscription et n'en lit aucun.</summary>
    private static async Task<ComplementsLus> LireComplementsAsync(GesteEnCours geste, string? type, DateTime dateInscription, bool decision, DateTime? expiration, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        string S(string etape, string champ) => CreationV2.Saisi(geste, etape, champ);
        var surete = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (decision) return new(surete, [], null);

        foreach (var c in Complements.Where(c => c.Etape == Creance))
            if (await ValeurAsync(geste, c, S(c.Etape, c.Champ), m => erreurs.Add(IssueGeste.Champ(c.Etape, c.Champ, m)), ct) is { } valeur) surete[c.Colonne] = valeur;
        // L'exigibilité et l'expiration sont la même colonne de RIG v2 (CREED_DATE_EXPIRATION) : l'écran montre l'une ou l'autre selon le type.
        if (S(Creance, ChampExigibilite) is { Length: > 0 } texteExigibilite)
        {
            if (DateSaisie(texteExigibilite) is not { } exigibilite) erreurs.Add(IssueGeste.Champ(Creance, ChampExigibilite, $"« {ChampExigibilite} » : date illisible ({texteExigibilite})."));
            else if (expiration is { } e && e != exigibilite) erreurs.Add(IssueGeste.Champ(Creance, ChampExigibilite, $"« {ChampExigibilite} » et « {ChampExpiration} » désignent la même date : saisissez l'une des deux."));
            else surete["DateExpiration"] = exigibilite;
        }
        if (S(Inscription, ChampDateEffet) is { Length: > 0 } texteEffet)
        {
            if (DateSaisie(texteEffet) is { } effet) surete["DateEffet"] = effet;
            else erreurs.Add(IssueGeste.Champ(Inscription, ChampDateEffet, $"« {ChampDateEffet} » : date illisible ({texteEffet})."));
        }

        var matricule = S(Debiteur, ChampMatricule);
        if (matricule.Length > 32) erreurs.Add(IssueGeste.Champ(Debiteur, ChampMatricule, $"« {ChampMatricule} » : 32 caractères au plus."));

        // Le type de bien par défaut du type d'inscription (FT 14770, OPEG_BIEN_CONCERNE.DoRefresh) : « Un fonds de commerce » pour un nantissement de fonds.
        var typeParDefaut = type is null ? null : await ParametreAsync(geste, type, "TypeDefautBienCon", dateInscription, ct);
        if (typeParDefaut is not { Length: > 0 } || await HorsListeAsync(geste, "TYPE_BIEN", ChampTypeBien, typeParDefaut, ct) is not null) typeParDefaut = null;
        var biens = new List<BienSaisi>();
        if (await BienAsync(Bien, S(Bien, ChampBien), c => S(Bien, c), S(Bien, ChampAdresseBien), S(Bien, ChampCodePostalBien), S(Bien, ChampVilleBien), null, (c, m) => erreurs.Add(IssueGeste.Champ(Bien, c, m))) is { } premier)
            biens.Add(premier);
        foreach (var l in LignesSaisies(geste, Bien, ChampBiensSuivants, erreurs))
        {
            void Rouge(string _, string message) => erreurs.Add(IssueGeste.Champ(Bien, ChampBiensSuivants, $"Ligne {l.Rang} : {message}"));
            if (biens.Count == 0) Rouge("", "saisissez d'abord le premier bien.");
            if (l[ColDesignationBien].Length == 0) Rouge("", CreationV2.Obligatoire(ColDesignationBien));
            // Sans adresse, un bien suivant est à celle du premier (OPEGS_BIEN_CONCERNE, types N et V).
            if (await BienAsync(Bien, l[ColDesignationBien], c => ColonnesBiens.Contains(c) ? l[c] : "", l[ColAdresse], l[ColCodePostal], l[ColVille], biens.FirstOrDefault()?.Adresse, Rouge) is { } suivant)
                biens.Add(suivant);
        }
        return new(surete, biens, Vide(matricule));

        async Task<BienSaisi?> BienAsync(string etape, string description, Func<string, string> lire, string voie, string codePostal, string ville, FacturationV2.AdresseSaisie? heritee, Action<string, string> rouge)
        {
            var colonnes = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var c in Complements.Where(c => c.Etape == etape))
                if (await ValeurAsync(geste, c, lire(c.Champ), m => rouge(c.Champ, m), ct) is { } valeur) colonnes[c.Colonne] = valeur;
            if (voie.Length > 0 && codePostal.Length == 0) rouge(ChampCodePostalBien, CreationV2.Obligatoire(ChampCodePostalBien));
            if (voie.Length > 0 && ville.Length == 0) rouge(ChampVilleBien, CreationV2.Obligatoire(ChampVilleBien));
            if (voie.Length == 0 && codePostal.Length + ville.Length > 0) rouge(ChampAdresseBien, $"« {ChampCodePostalBien} » et « {ChampVilleBien} » se saisissent avec « {ChampAdresseBien} ».");
            if (description.Length == 0 && voie.Length == 0 && colonnes.Count == 0) return null;
            var prix = new[] { "PrixMateriel", "PrixMarchandise", "PrixElementIncorporel" }.Select(p => colonnes.GetValueOrDefault(p) as decimal?).Where(p => p is not null).ToArray();
            if (prix.Length > 0) colonnes["PrixTotal"] = prix.Sum();
            if (typeParDefaut is not null) colonnes.TryAdd("TypeBien", typeParDefaut);
            return new BienSaisi(description, colonnes, voie.Length > 0 ? new FacturationV2.AdresseSaisie(voie, codePostal, ville.ToUpperInvariant()) : heritee);
        }
    }

    /// <summary>La valeur d'un complément, à sa nature ; null : rien de saisi, ou une saisie refusée.</summary>
    private static async Task<object?> ValeurAsync(GesteEnCours geste, Complement c, string saisie, Action<string> refuser, CancellationToken ct)
    {
        if (saisie.Length == 0) return null;
        switch (c.Nature)
        {
            case NatureSaisie.Case:
                return Coche(saisie) ? true : null;
            case NatureSaisie.Date:
                if (DateSaisie(saisie) is { } date) return date;
                refuser($"« {c.Champ} » : date illisible ({saisie}).");
                return null;
            case NatureSaisie.Montant:
                if (decimal.TryParse(saisie.Replace(" ", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var montant) && montant >= 0) return decimal.Round(montant, 2);
                refuser($"« {c.Champ} » : {saisie} n'est pas un montant.");
                return null;
            case NatureSaisie.Code:
                var code = saisie.Split(" · ", 2)[0].Trim();
                if (await HorsListeAsync(geste, c.Liste!, c.Champ, code, ct) is not { } refus) return code;
                refuser(refus);
                return null;
            default:
                if (saisie.Length <= c.Taille) return saisie;
                refuser($"« {c.Champ} » : {c.Taille} caractères au plus.");
                return null;
        }
    }

    /// <summary>Un bien, à son rang et avec son adresse ; une adresse déjà écrite par ce geste (celle du débiteur, du premier bien) est reprise.</summary>
    private static async Task EcrireBienSaisiAsync(GesteEnCours geste, int idInscription, int ordre, BienSaisi b, Dictionary<FacturationV2.AdresseSaisie, int> adressesEcrites, CancellationToken ct)
    {
        var colonnes = new Dictionary<string, object?>(b.Colonnes) { ["IdSurete"] = idInscription, ["Ordre"] = ordre, ["Description"] = Vide(b.Description) };
        if (b.Adresse is { } adresse) colonnes["IdAdresse"] = await AdresseEcriteAsync(geste, adresse, adressesEcrites, ct);
        await geste.InsererAsync("rcs.BienGreve", "Id", colonnes, ct);
    }

    private static async Task<int> AdresseEcriteAsync(GesteEnCours geste, FacturationV2.AdresseSaisie adresse, Dictionary<FacturationV2.AdresseSaisie, int> adressesEcrites, CancellationToken ct)
    {
        if (adressesEcrites.TryGetValue(adresse, out var deja)) return deja;
        return adressesEcrites[adresse] = await FacturationV2.InsererAdresseAsync(geste, adresse, ct);
    }

    /// <summary>Une personne physique (MR, MME, MLLE, ME) ; vide ou PM : une société.</summary>
    private static bool EstPhysique(string? civilite) => civilite is { Length: > 0 } and not "PM";

    /// <summary>Le code d'une civilité choisie (« MME » ou « MME · Madame ») et, si elle n'est pas de la liste du greffe, le refus.</summary>
    private static async Task<string> CiviliteAsync(GesteEnCours geste, string champ, string saisie, Action<string> refuser, CancellationToken ct)
    {
        var code = saisie.Split(" · ", 2)[0].Trim().ToUpperInvariant();
        if (await HorsListeAsync(geste, "CIVILITE", champ, code, ct) is { } refus) refuser(refus);
        return code;
    }

    /// <summary>Le nom d'un débiteur hors RCS ou d'un créancier : une personne physique a ses prénoms, une société n'en a pas.</summary>
    private static void ControlerPersonne(string civilite, string champPrenoms, string prenoms, Action<string, string> rouge)
    {
        if (EstPhysique(civilite) && prenoms.Length == 0) rouge(champPrenoms, $"« {champPrenoms} » est obligatoire pour une personne physique.");
        if (!EstPhysique(civilite) && prenoms.Length > 0) rouge(champPrenoms, $"« {champPrenoms} » ne sert qu'à une personne physique : choisissez sa civilité ou videz ce champ.");
    }

    /// <summary>L'identité du créancier répertorié (rcs.Repertoire, écran « Créanciers répertoriés ») que l'agent a choisi par son code ; null : aucune ne porte ce code.</summary>
    private static async Task<int?> CreancierRepertorieAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) IdIdentite FROM rcs.Repertoire WHERE Usage = N'Creancier' AND Abrege = @a AND EstActif = 1 ORDER BY Id", ct, new SqlParameter("@a", abrege));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>Un débiteur dont l'adresse n'est pas du ressort, quand le greffe l'exige pour ce type (OPEG_DEBITEUR.DoVerifier, :225-231) ; sans adresse, RIG v2 ne refuse pas.</summary>
    private static async Task<bool> HorsDuRessortExigeAsync(GesteEnCours geste, DossierDebiteur d, CancellationToken ct)
        => d.Adresse is { } saisie ? await CommuneHorsRessortAsync(geste, saisie, ct) : d.IdAdresse is not null && await HorsRessortAsync(geste, d.IdAdresse, ct);

    /// <summary>Le greffe dont les communes font le ressort : INFO_GREFFE.CODE_GREFFE_POURADRESSE (RIG v2 : DataEntreprise.cs:880), et pas CODE_GREFFE : une base de recette porte 9995 et ses
    /// communes 3801, et tout débiteur y passait pour hors ressort (mesuré à l'écran le 30/12/2026).</summary>
    private static async Task<string?> GreffeDuRessortAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) ISNULL(RTRIM(CodeGreffePourAdresse), '') FROM ref.InformationGreffe", ct))
            if (await r.ReadAsync(ct) && r.GetString(0) is { Length: > 0 } code) return code;
        return await BodaccV2.CodeGreffeAsync(geste, ct);
    }

    private static async Task<bool> CommuneHorsRessortAsync(GesteEnCours geste, FacturationV2.AdresseSaisie a, CancellationToken ct)
    {
        if (await GreffeDuRessortAsync(geste, ct) is not { Length: > 0 } greffe) return false;
        if (!await DemandeClotureeV2.ColonneAsync(geste, "ref.Commune", "CodePostal", ct)) return false;
        await using var r = await geste.LireAsync("SELECT COUNT(*), ISNULL(SUM(CASE WHEN CodeGreffe = @g THEN 1 ELSE 0 END), 0) FROM ref.Commune WHERE CodePostal = @cp", ct,
            new SqlParameter("@cp", a.CodePostal), new SqlParameter("@g", greffe));
        // Un code postal que la base ne connaît pas (un CEDEX) ne dit rien du ressort.
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0 && r.GetInt32(1) == 0;
    }

    /// <summary>L'entreprise ou la personne d'un débiteur hors RCS nouveau, avec son adresse : écrite avant la partie qui la désigne.</summary>
    private static async Task<DossierDebiteur> CreerDebiteurAsync(GesteEnCours geste, DossierDebiteur d, Dictionary<FacturationV2.AdresseSaisie, int> adressesEcrites, CancellationToken ct)
    {
        int? idAdresse = d.Adresse is { } a ? await AdresseEcriteAsync(geste, a, adressesEcrites, ct) : null;
        var physique = d.Patronyme.Length > 0;
        var id = await PersonnesRcs.CreerAsync(geste, physique ? PersonnesRcs.Physique : PersonnesRcs.Morale, new Dictionary<string, object?>
        {
            ["IdAdresse"] = idAdresse, ["SirenDeclare"] = Vide(d.Siren), ["Civilite"] = d.Civilite, ["Denomination"] = Vide(d.Denomination), ["Patronyme"] = Vide(d.Patronyme), ["Prenoms"] = Vide(d.Prenom),
            ["DateNaissance"] = d.Naissance, ["LieuNaissance"] = Vide(d.LieuNaissance), ["FormeJuridique"] = Vide(d.FormeJuridique),
        }, ct);
        return d with { IdEntreprise = id, IdAdresse = idAdresse, Nouveau = false };
    }

    /// <summary>
    /// Un débiteur HORS RCS (RIG v2 : un débiteur non répertorié, DebiteurEnd.cs:440-456, sauvé avec son entreprise du répertoire), le premier ou un suivant : <paramref name="lire"/> rend la valeur
    /// d'un champ du premier débiteur. Un nom, un SIREN qui n'est celui d'aucun dossier RCS, une adresse avec son code postal et sa ville. Un SIREN déjà répertorié hors RCS reprend cette entreprise
    /// (EntrepriseSansDossierAsync) ; sinon elle est NOUVELLE et s'écrit avec la créance.
    /// </summary>
    private static async Task<DossierDebiteur> LireHorsRcsAsync(GesteEnCours geste, Func<string, string> lire, Action<string, string> rouge, CancellationToken ct)
    {
        var (nom, prenoms, siren) = (lire(ChampDenominationDebiteur), lire(ChampPrenomsDebiteur), lire(ChampSiren).Replace(" ", "", StringComparison.Ordinal));
        var (voie, codePostal, ville) = (lire(ChampAdresseDebiteur), lire(ChampCodePostalDebiteur), lire(ChampVilleDebiteur));
        var civilite = await CiviliteAsync(geste, ChampCiviliteDebiteur, lire(ChampCiviliteDebiteur), m => rouge(ChampCiviliteDebiteur, m), ct);
        var physique = EstPhysique(civilite);
        if (nom.Length == 0) rouge(ChampDenominationDebiteur, CreationV2.Obligatoire(ChampDenominationDebiteur) + " Un débiteur hors RCS se nomme.");
        ControlerPersonne(civilite, ChampPrenomsDebiteur, prenoms, rouge);
        if (siren.Length > 0 && (siren.Length != 9 || !siren.All(char.IsAsciiDigit))) rouge(ChampSiren, $"« {ChampSiren} » : 9 chiffres ({siren}).");
        else if (siren.Length > 0 && await DossierAsync(geste, "d.Siren = @v", siren, ct) is { } dossier)
            rouge(ChampSiren, $"Le SIREN {siren} désigne le dossier RCS {dossier.NumeroGestion} : décochez « {ChampHorsRcs} ».");
        if (voie.Length > 0 && codePostal.Length == 0) rouge(ChampCodePostalDebiteur, CreationV2.Obligatoire(ChampCodePostalDebiteur));
        if (voie.Length > 0 && ville.Length == 0) rouge(ChampVilleDebiteur, CreationV2.Obligatoire(ChampVilleDebiteur));
        var forme = lire(ChampFormeDebiteur);
        if (await HorsListeAsync(geste, "FORME_JURIDIQUE_UTI", ChampFormeDebiteur, forme, ct) is { } refusForme) rouge(ChampFormeDebiteur, refusForme);
        DateTime? naissance = null;
        if (lire(ChampNaissanceDebiteur) is { Length: > 0 } texte && (naissance = DateSaisie(texte)) is null) rouge(ChampNaissanceDebiteur, $"« {ChampNaissanceDebiteur} » : date illisible ({texte}).");

        var existante = siren.Length > 0 ? await EntrepriseSansDossierAsync(geste, siren, ct) : null;
        return new DossierDebiteur(existante?.IdEntreprise ?? 0, "", physique ? civilite : "PM", physique ? "" : nom, physique ? nom : "", prenoms, physique ? "" : forme, siren, null, Nouveau: existante is null)
        {
            Adresse = voie.Length > 0 ? new FacturationV2.AdresseSaisie(voie, codePostal, ville.ToUpperInvariant()) : null,
            Naissance = physique ? naissance : null, LieuNaissance = physique ? lire(ChampLieuNaissanceDebiteur) : "",
        };
    }

    /// <summary>Un débiteur suivant hors RCS : les colonnes de sa ligne qui tiennent les champs du premier.</summary>
    private static readonly Dictionary<string, string> ColonnesHorsRcs = new(StringComparer.Ordinal)
    {
        [ChampDenominationDebiteur] = ColNom, [ChampPrenomsDebiteur] = ColPrenoms, [ChampSiren] = ColSiren, [ChampAdresseDebiteur] = ColAdresse, [ChampCodePostalDebiteur] = ColCodePostal,
        [ChampVilleDebiteur] = ColVille, [ChampCiviliteDebiteur] = ColCivilite, [ChampFormeDebiteur] = ColForme, [ChampNaissanceDebiteur] = ColNaissance, [ChampLieuNaissanceDebiteur] = ColLieuNaissance,
    };

    /// <summary>Les noms des éditions, tels que l'agent les lit dans le récapitulatif.</summary>
    private static readonly Dictionary<string, string> NomsEditions = new(StringComparer.Ordinal)
    {
        ["LETTRE_ENVOI_ENDETTE"] = "lettre d'envoi", ["LOT1_BORDACTE_1_IMP"] = "bordereau de numérisation", ["LOT2_CERTI_TRANSF_WA"] = "certificat de transfert de warrant", ["LOT2_CINPI_2_IMP"] = "certificat INPI",
        ["LOT2_CMMA_1_IMP"] = "certificat de mention en marge", ["LOT2_CDEPACT_1_IMP"] = "certificat de dépôt", ["LOT2_RECEPISSE_INS"] = "récépissé d'inscription", ["LOT2_ARECLAE_4_IMP"] = "demande de provision",
        ["LOT2_REQMMA_1_IMP"] = "réquisition de mention en marge", ["LOT2_FACTURE"] = "facture",
    };

    /// <summary>Le récapitulatif de l'écran, posé par « Vérifier » avant la première écriture : la page le lit à ces clés (EcranInscriptionEndettement.tsx).</summary>
    internal const string EtapeRecapitulatif = "Récapitulatif";

    private static void ProposerRecapitulatif(GesteEnCours geste, DossierDebiteur debiteur, DateTime dateInscription, DateTime? peremption, IEnumerable<string> editions, IEnumerable<string> avertissements)
    {
        void Pose(string libelle, string valeur) => geste.Proposer(EtapeRecapitulatif, libelle, valeur);
        Pose("Débiteur", debiteur.Designation);
        Pose("Date d'inscription", FormeLigne.Date(dateInscription));
        Pose("Péremption", peremption is { } p ? FormeLigne.Date(p) : "sans date de péremption");
        Pose("Éditions", string.Join("\n", editions.Select(e => NomsEditions.GetValueOrDefault(e, e)).Distinct()));
        if (string.Join("\n", avertissements) is { Length: > 0 } avis) Pose("À vérifier", avis);
    }

    /// <summary>Ce que RIG v2 signale sans bloquer : une devise qui n'est pas celle du greffe (OPE_CREANCE_ENDETTEMENT), un acte trop ancien (NbJourMaxApresActeEndDate).</summary>
    private static async Task<List<string>> AvertissementsAsync(GesteEnCours geste, string type, DateTime dateInscription, decimal? montant, string monnaie, string monnaieDuGreffe, IEnumerable<DateTime?> datesActes, CancellationToken ct)
    {
        var avis = new List<string>();
        if (montant is not null && monnaie != monnaieDuGreffe) avis.Add($"La créance est en {monnaie}, pas en {monnaieDuGreffe} : l'article facturé ne tient pas compte de son montant.");
        var delai = Entier(await ParametreAsync(geste, type, "NbJourMaxApresActeEndDate", dateInscription, ct));
        if (delai > 0 && datesActes.Any(d => d is { } date && (dateInscription - date).TotalDays > delai)) avis.Add($"L'acte date de plus de {delai} jours : vérifiez que l'inscription est encore recevable.");
        return avis;
    }
}
