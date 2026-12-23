using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE CONTENU D'UNE INSCRIPTION EXISTANTE, lu pour la fiche et corrigé par le geste (PROC_XINS ; PROC_REN, qui le corrige sur la copie). Lot 11 du plan-9ec7f16d, 23/12/2026.
///
/// UNE SEULE DESCRIPTION : chaque liste (créanciers, débiteurs, biens, parts, actes, mentions, commentaires, acteurs, warrant) et chaque champ simple dit sa colonne et sa nature.
/// La fiche, les contrôles et l'écriture s'en servent. Les colonnes sont celles que les opérations de RIG v2 lient à l'écran (les Link d'ETP_INSCRIPTION : OPE_CREANCIER.cs:77-91,
/// OPEG_DEBITEUR.cs:436-456, OPEG_BIEN_CONCERNE.cs:143-163, OPE_PARTS_NANTIES.cs:76-89, OPE_ACTE_ENDETTEMENT.cs:88-95, OPE_MENTION_MARGINALE.cs:114-116, OPE_COMMENTAIRE.cs:30-31,
/// OPE_ACTEUR_INSCRIPTION.cs:55-65, OPE_WARRANT.cs:62-76, OPE_CREANCE_ENDETTEMENT.cs:83-102, OPE_INSCRIPTION.cs:51-144).
///
/// L'écran n'envoie que ce qui a changé : une liste absente du geste reste telle quelle ; une ligne retirée est supprimée, une ligne sans « id » est ajoutée. Une adresse corrigée est une
/// adresse NEUVE : l'ancienne peut servir à un autre objet de la base.
/// </summary>
internal static class ContenuInscriptionV2
{
    internal enum Nature { Texte, Date, Montant, Entier, Case, Voie, CodePostal, Ville, Domicile }

    /// <summary>Une colonne : son titre à l'écran, sa colonne dans la base (pour une adresse : la clé étrangère qui la porte), sa nature.</summary>
    internal sealed record Colonne(string Titre, string Nom, Nature Nature = Nature.Texte)
    {
        /// <summary>La table et la colonne des codes admis (« v2.TYPE_MMA.R_TYPEMMA_VALEUR »).</summary>
        public string? Reference { get; init; }
        public bool Requise { get; init; }
        public bool Adresse => Nature is Nature.Voie or Nature.CodePostal or Nature.Ville;
    }

    /// <summary>Une liste (ou, avec <see cref="Simple"/>, une section de champs) : sa table, sa clé, la colonne qui la rattache.</summary>
    internal sealed record Liste(string Section, string Champ, string Table, string Cle, string Lien, Colonne[] Colonnes)
    {
        public bool Simple { get; init; }
        /// <summary>Le numéro d'ordre des lignes ; une ligne neuve prend le suivant.</summary>
        public string? Ordre { get; init; }
        /// <summary>Vrai : RIG v2 renumérote toute la liste à chaque enregistrement (créanciers et biens, Inscription.cs:1754-1782), pas les débiteurs.</summary>
        public bool Renumerote { get; init; }
        /// <summary>Les valeurs d'une ligne neuve que l'écran ne montre pas (colonnes obligatoires de la table).</summary>
        public (string Colonne, object Valeur)[] Defauts { get; init; } = [];
        public string? Filtre { get; init; }
        public string[] Titres => [.. Colonnes.Select(c => c.Titre)];
    }

    private const string DomicileElu = "CREND_ID_DMCEL", AdresseDomicile = "DMCEL_ID_ADRBS";

    internal static readonly Liste Inscription = new("Inscription", "", "rec.Inscription", "Id", "Id",
    [
        new("Date d'inscription", "DateInscription", Nature.Date) { Requise = true }, new("Date de péremption", "DatePeremption", Nature.Date), new("Date d'effet", "DateEffet", Nature.Date),
        new("Date de diffusion", "DateDiffusion", Nature.Date) { Requise = true }, new("Par transfert", "ParTransfert", Nature.Case), new("Renouvelable", "Renouvelable", Nature.Case),
    ]) { Simple = true };

    internal static readonly Liste Creance = new("Créance", "", "rec.Creance", "Id", "Id",
    [
        new("Montant total", "MontantTotal", Nature.Montant), new("Monnaie", "Monnaie"), new("Montant principal", "MontantPrincipal", Nature.Montant), new("Montant des accessoires", "MontantAccessoires", Nature.Montant),
        new("Taux d'intérêt", "TauxInteret"), new("Date d'expiration", "DateExpiration", Nature.Date), new("Date d'échéance", "DateEcheance", Nature.Date), new("Durée", "Duree"),
        new("Sauf mémoire", "SaufMemoire", Nature.Case), new("Créances futures", "CreancesFutures"), new("Article 244", "Article244", Nature.Case),
        new("Dispositions particulières", "DispositionsParticulieres", Nature.Case), new("Choses fongibles aliénables", "AlienableChosesFongibles", Nature.Case),
        new("Parts sociales aliénables", "AlienablePartsSociales", Nature.Case), new("Action résolutoire", "ActionResolutoire", Nature.Case), new("Pacte commissoire", "PacteCommissoire", Nature.Case),
        new("Marque, brevet, dessin, modèle", "MarqueBrevetDessinModele", Nature.Case),
    ]) { Simple = true };

    internal static readonly Liste Creanciers = new("Créanciers", "Créanciers", "v2.CREANCIER", "CREND_ID_CREND", "CREND_ID_INSCR",
    [
        new("Civilité", "CREND_CIVILITE") { Reference = "ref.Civilite.Code" }, new("Nom", "CREND_NOM") { Requise = true }, new("Prénoms", "CREND_PRENOMS"), new("Nom d'usage", "CREND_NOM_USAGE"),
        new("Forme juridique", "CREND_FORME_JURIDIQUE_UTI"), new("SIREN", "CREND_NUM_SIREN"), new("Ville du RCS", "CREND_RCS_VILLE"),
        new("Adresse", "CREND_ID_ADRBS", Nature.Voie), new("Code postal", "CREND_ID_ADRBS", Nature.CodePostal), new("Ville", "CREND_ID_ADRBS", Nature.Ville),
        new("Résolution", "CREND_RESOLUTION", Nature.Case), new("Domicile élu", "DMCEL_TEXTE", Nature.Domicile),
        new("Adresse du domicile élu", AdresseDomicile, Nature.Voie), new("Code postal du domicile élu", AdresseDomicile, Nature.CodePostal), new("Ville du domicile élu", AdresseDomicile, Nature.Ville),
    ]) { Ordre = "CREND_NUM_ORDRE", Renumerote = true, Defauts = [("CREND_SUBROGE", false), ("CREND_RESOLUTION", false), ("CREND_CIVILITE", "PM")] };

    internal static readonly Liste Debiteurs = new("Débiteurs", "Débiteurs", "v2.DEBITEUR_END", "DBEND_ID_DBEND", "DBEND_ID_INSCR",
    [
        new("SIREN", "DBEND_NUM_SIREN"), new("Civilité", "DBEND_CIVILITE") { Reference = "ref.Civilite.Code" }, new("Dénomination", "DBEND_DENOMINATION"), new("Désignation", "DBEND_DESIGNATION"),
        new("Patronyme", "DBEND_PATRONYME"), new("Prénoms", "DBEND_PRENOMS"),
        new("Adresse", "DBEND_ID_ADRBS", Nature.Voie), new("Code postal", "DBEND_ID_ADRBS", Nature.CodePostal), new("Ville", "DBEND_ID_ADRBS", Nature.Ville),
        new("Date de naissance", "DBEND_DATE_NAISSANCE", Nature.Date), new("Lieu de naissance", "DBEND_LIEU_NAISSANCE"), new("Département de naissance", "DBEND_DEPARTEMENT_NAISS"),
        new("Pays de naissance", "DBEND_PAYS"), new("Nationalité", "DBEND_NATIONALITE"), new("Matricule employeur", "DBEND_NUM_MATRICULE_EMPLOYEUR"),
    ]) { Ordre = "DBEND_NUM_ORDRE" };

    internal static readonly Liste Biens = new("Biens concernés", "Biens concernés", "v2.BIEN_CONCERNE", "BNCNC_ID_BNCNC", "BNCNC_ID_INSCR",
    [
        new("Catégorie", "BNCNC_TYPE_CATEGORIE_BIEN") { Reference = "v2.TYPE_CATEGORIE_BIEN.R_TYPECATEGO_VALEUR" }, new("Description", "BNCNC_DESCRIPTION"), new("Type de bien", "BNCNC_TYPE_BIEN"),
        new("Quantité", "BNCNC_NOMBRE", Nature.Entier), new("Qualité", "BNCNC_QUALITE"), new("Valeur", "BNCNC_VALEUR", Nature.Montant), new("Marque", "BNCNC_MARQUE"), new("Numéro de série", "BNCNC_NUMERO_SERIE"),
        new("Immatriculation", "BNCNC_NUM_IMMAT"), new("Gardien", "BNCNC_GARDIEN"), new("Désignation du contrat", "BNCNC_DESIGNATION_CONTRAT"), new("Autres éléments", "BNCNC_AUTRES_ELEMENTS"),
        new("Prix du matériel", "BNCNC_PRIX_MATERIEL", Nature.Montant), new("Prix des marchandises", "BNCNC_PRIX_MARCHANDISE", Nature.Montant),
        new("Prix des éléments incorporels", "BNCNC_PRIX_ELEMENT_INCORPOREL", Nature.Montant), new("Prix total", "BNCNC_PRIX_TOTAL", Nature.Montant),
        new("Adresse", "BNCNC_ID_ADRBS", Nature.Voie), new("Code postal", "BNCNC_ID_ADRBS", Nature.CodePostal), new("Ville", "BNCNC_ID_ADRBS", Nature.Ville),
        new("Déplaçable", "BNCNC_DEPLACEMENT", Nature.Case), new("Facture annexée", "BNCNC_FACT_ANNEXEE", Nature.Case), new("Diminution des stocks", "BNCNC_DIMINUTION_PART_STOCKS", Nature.Case),
    ])
    { Ordre = "BNCNC_NUM_ORDRE", Renumerote = true, Defauts = [("BNCNC_SAISIE_PARTIELLE", false), ("BNCNC_DEPLACEMENT", false), ("BNCNC_FACT_ANNEXEE", false), ("BNCNC_DIMINUTION_PART_STOCKS", false)] };

    /// <summary>Les parts nanties d'un bien de catégorie 12 : elles se corrigent ; une ligne neuve se rattache au premier bien de l'inscription.</summary>
    internal static readonly Liste Parts = new("Biens concernés", "Parts nanties", "v2.PARTS_NANTIES", "PRTNA_ID_PRTNA", "PRTNA_ID_BNCNC",
    [
        new("SIREN", "PRTNA_SIREN"), new("Dénomination", "PRTNA_DENOMINATION") { Requise = true }, new("Forme juridique", "PRTNA_FORME_JURIDIQUE_UTI"), new("Code greffe", "PRTNA_CODE_GREFFE"),
        new("Nombre de parts", "PRTNA_NOMBRE", Nature.Entier), new("Valeur nominale", "PRTNA_VALEUR_NOMINALE", Nature.Montant), new("Monnaie", "PRTNA_MONNAIE"), new("Numéros des parts", "PRTNA_NUM_PARTS"),
        new("Créancier agréé", "PRTNA_CREANCIER_AGREE", Nature.Case),
        new("Adresse", "PRTNA_ID_ADRBS", Nature.Voie), new("Code postal", "PRTNA_ID_ADRBS", Nature.CodePostal), new("Ville", "PRTNA_ID_ADRBS", Nature.Ville),
    ])
    { Defauts = [("PRTNA_CREANCIER_AGREE", false)], Filtre = "x.PRTNA_ID_BNCNC IN (SELECT BNCNC_ID_BNCNC FROM v2.BIEN_CONCERNE WHERE BNCNC_ID_INSCR = @i)" };

    internal static readonly Liste Actes = new("Actes", "Actes d'endettement", "v2.ACTE_ENDETTEMENT", "ACEND_ID_ACEND", "ACEND_ID_INSCR",
    [
        new("Code de l'acte", "ACEND_CODE_ACTE_END") { Reference = "v2.CODE_ACTE_END.R_CODEACTEEN_VALEUR", Requise = true }, new("Date de l'acte", "ACEND_DATE_ACTE", Nature.Date),
        new("Désignation", "ACEND_DESIGNATION"), new("Auteur", "ACEND_AUTEUR"), new("Localisation de l'auteur", "ACEND_LOCALISATION_AUTEUR"),
        new("Date d'enregistrement", "ACEND_DATE_ENREGISTREMENT", Nature.Date), new("Lieu d'enregistrement", "ACEND_LIEU_ENREGISTREMENT"), new("Réponse à l'impayé", "ACEND_REPONSE_IMPAYE"),
        new("Durée de validité", "ACEND_DUREE_VALIDITE"),
    ]) { Defauts = [("ACEND_ETAT_EDIT_C", false), ("ACEND_CERTIFICAT_DEPOT", false)] };

    internal static readonly Liste Mentions = new("Mentions et commentaires", "Mentions marginales", "v2.MENTION_MARGINALE", "MNMRG_ID_MNMRG", "MNMRG_ID_INSCR",
    [
        new("Type de mention", "MNMRG_TYPE_MMA") { Reference = "v2.TYPE_MMA.R_TYPEMMA_VALEUR", Requise = true }, new("Texte de la mention", "MNMRG_TEXTE_MENTION") { Requise = true },
        new("Date de la mention", "MNMRG_DATE", Nature.Date), new("Ne pas éditer dans le certificat", "MNMRG_ETAT_EDIT_C", Nature.Case),
    ]) { Defauts = [("MNMRG_ETAT_EDIT_C", false)] };

    internal static readonly Liste Commentaires = new("Mentions et commentaires", "Commentaires", "v2.ZONE_NOTE", "ZNNT_ID_ZNNT", "ZNNT_ID_INSCR",
        [new("Commentaire", "ZNNT_TEXTE") { Requise = true }, new("Publiable", "ZNNT_PUBLIABLE", Nature.Case)]) { Defauts = [("ZNNT_PUBLIABLE", false)] };

    internal static readonly Liste Acteurs = new("Acteurs et warrant", "Acteurs", "v2.ACTEUR_INSCRIPTION", "ACTINS_ID_ACTINS", "ACTINS_ID_INSCR",
    [
        new("Civilité", "ACTINS_CIVILITE") { Reference = "ref.Civilite.Code" }, new("Raison sociale", "ACTINS_DENOMINATION"), new("Patronyme", "ACTINS_PATRONYME"), new("Prénoms", "ACTINS_PRENOMS"),
        new("Nom d'usage", "ACTINS_NOM_USAGE"), new("Forme juridique", "ACTINS_FORME_JURIDIQUE_UTI"), new("SIREN", "ACTINS_NUM_SIREN"), new("Ville du RCS", "ACTINS_RCS_VILLE"),
        new("Numéro de dépôt", "ACTINS_NUM_DEPOT"), new("Date de dépôt", "ACTINS_DATE_DEPOT", Nature.Date),
        new("Adresse", "ACTINS_ID_ADRBS", Nature.Voie), new("Code postal", "ACTINS_ID_ADRBS", Nature.CodePostal), new("Ville", "ACTINS_ID_ADRBS", Nature.Ville),
    ]);

    internal static readonly Liste Warrant = new("Acteurs et warrant", "Warrant", "v2.WARRANT", "WARRAN_ID_WARRAN", "WARRAN_ID_INSCR",
    [
        new("Qualité du débiteur", "WARRAN_QUALITE_DEBITEUR"), new("Propriétaire avisé", "WARRAN_IS_AVIS", Nature.Case), new("Date d'envoi du recommandé", "WARRAN_DATE_ENVOI_LRAR", Nature.Date),
        new("Date d'opposition", "WARRAN_DATE_OPPOSITION", Nature.Date), new("Dispense à l'escompteur", "WARRAN_DISPENSE_A_ESCOMPTE", Nature.Case), new("Numéro d'ordre attribué", "WARRAN_NUM_ORDRE_ATTRIB", Nature.Case),
        new("Acceptation de la garde", "WARRAN_ACCEPTATION_GARDE", Nature.Case), new("Interdiction d'aliéner", "WARRAN_INTERDICTION_ALIENER", Nature.Case), new("Par transfert", "WARRAN_IS_TRANSFERT", Nature.Case),
        new("Numéro initial", "WARRAN_NUM_INITIAL"), new("Date initiale", "WARRAN_DATE_INITIAL", Nature.Date), new("Lieu initial", "WARRAN_LIEU_INITIAL"),
    ]) { Defauts = [("WARRAN_IS_AVIS", false), ("WARRAN_DISPENSE_A_ESCOMPTE", false)] };

    /// <summary>Tout ce qui se corrige, dans l'ordre d'écriture : les biens avant leurs parts.</summary>
    internal static readonly Liste[] Toutes = [Inscription, Creance, Creanciers, Debiteurs, Biens, Parts, Actes, Mentions, Commentaires, Acteurs, Warrant];

    // ------------------------------------------------------------------------------------------------------------------ LECTURE

    /// <summary>Une ligne lue : son identifiant et ses cellules au format de l'écran, par titre.</summary>
    internal sealed record Rangee(int Id, Dictionary<string, string> Cellules);

    /// <summary>Les lignes de la liste, dans l'ordre de RIG v2 ; pour la créance, <paramref name="id"/> est celui de la créance. Vide si la base n'a pas la table.</summary>
    internal static async Task<List<Rangee>> LireAsync(SqlConnection cn, SqlTransaction? tx, Liste liste, int id, CancellationToken ct)
    {
        var tailles = await TaillesAsync(cn, tx, liste.Table, ct);
        if (tailles.Count == 0) return [];
        var colonnes = liste.Colonnes.Where(c => c.Nature == Nature.Domicile || c.Nom == AdresseDomicile || tailles.ContainsKey(c.Nom)).ToArray();
        var domicile = colonnes.Any(c => c.Nature == Nature.Domicile) && (await TaillesAsync(cn, tx, "v2.DOMICILE_ELU", ct)).Count > 0;
        if (!domicile) colonnes = [.. colonnes.Where(c => c.Nature != Nature.Domicile && c.Nom != AdresseDomicile)];
        var champs = new List<string> { $"x.{liste.Cle}" };
        var jointures = new List<string>();
        if (domicile) jointures.Add($"LEFT JOIN v2.DOMICILE_ELU AS d ON d.DMCEL_ID_DMCEL = x.{DomicileElu}");
        for (var i = 0; i < colonnes.Length; i++)
        {
            var c = colonnes[i];
            var alias = $"a_{c.Nom}";
            champs.Add(c.Nature switch
            {
                Nature.Voie => $"LTRIM(RTRIM(CONCAT({alias}.NumeroVoie + ' ', {alias}.ComplementNumero + ' ', {alias}.TypeVoie + ' ', {alias}.NomVoie)))",
                Nature.CodePostal => $"{alias}.CodePostal", Nature.Ville => $"{alias}.Localite", Nature.Domicile => "d.DMCEL_TEXTE", _ => $"x.{c.Nom}",
            });
            if (c.Nature == Nature.Voie) jointures.Add($"LEFT JOIN rcs.Adresse AS {alias} ON {alias}.Id = {(c.Nom == AdresseDomicile ? "d" : "x")}.{c.Nom}");
        }
        var sql = $"SELECT {string.Join(", ", champs)} FROM {liste.Table} AS x {string.Join(" ", jointures)} WHERE {liste.Filtre ?? $"x.{liste.Lien} = @i"} ORDER BY " +
                  (liste.Ordre is { } o && tailles.ContainsKey(o) ? $"x.{o}, " : "") + $"x.{liste.Cle}";
        var lignes = new List<Rangee>();
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@i", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var cellules = liste.Colonnes.ToDictionary(c => c.Titre, _ => "", StringComparer.Ordinal);
            for (var i = 0; i < colonnes.Length; i++) cellules[colonnes[i].Titre] = Texte(r.IsDBNull(i + 1) ? null : r.GetValue(i + 1), liste.Simple);
            lignes.Add(new Rangee(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture), cellules));
        }
        return lignes;
    }

    /// <summary>La longueur admise de chaque colonne de la table (0 : sans limite) ; vide si la table n'existe pas.</summary>
    private static async Task<Dictionary<string, int>> TaillesAsync(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        var tailles = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("""
            SELECT c.name, CASE WHEN t.name IN ('nvarchar', 'nchar') AND c.max_length > 0 THEN c.max_length / 2 WHEN t.name IN ('varchar', 'char') AND c.max_length > 0 THEN c.max_length ELSE 0 END
            FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID(@t)
            """, cn, tx);
        cmd.Parameters.AddWithValue("@t", table);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) tailles[r.GetString(0)] = Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture);
        return tailles;
    }

    private static string Texte(object? valeur, bool simple) => valeur switch
    {
        null => "", bool b => b ? "oui" : "", DateTime d => simple ? FormeLigne.DateFiche(d) : FormeLigne.Date(d),
        decimal m => m.ToString("0.00##", CultureInfo.InvariantCulture), _ => Convert.ToString(valeur, CultureInfo.InvariantCulture)!.Trim(),
    };

    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>La valeur d'une liste pour l'écran (web/src/ecrans/formes/ListeEditable.tsx) : une ligne par objet, « id » et ses cellules remplies ; vide sans ligne.</summary>
    internal static string Ecrire(IReadOnlyCollection<Rangee> lignes) => lignes.Count == 0 ? "" : JsonSerializer.Serialize(lignes.Select(l =>
    {
        var objet = new Dictionary<string, string> { ["id"] = l.Id.ToString(CultureInfo.InvariantCulture) };
        foreach (var (titre, valeur) in l.Cellules) if (valeur.Length > 0) objet[titre] = valeur;
        return objet;
    }), Json);

    /// <summary>Les sections d'une fiche, remplies depuis la base ; <paramref name="modifiable"/> : l'écran les laisse corriger.</summary>
    internal static async Task<List<SectionFiche>> SectionsAsync(SqlConnection cn, int idInscription, int? idCreance, bool modifiable, IReadOnlyCollection<Liste> listes, CancellationToken ct)
    {
        var sections = new Dictionary<string, List<ChampFiche>>();
        foreach (var liste in listes)
        {
            var champs = sections.TryGetValue(liste.Section, out var deja) ? deja : sections[liste.Section] = [];
            var lignes = await LireAsync(cn, null, liste, liste == Creance ? idCreance ?? 0 : idInscription, ct);
            if (liste.Simple) champs.AddRange(liste.Colonnes.Select(c => new ChampFiche(c.Titre, lignes.FirstOrDefault()?.Cellules[c.Titre] ?? "") { Modifiable = modifiable }));
            else champs.Add(new ChampFiche(liste.Champ, Ecrire(lignes)) { Modifiable = modifiable });
        }
        return [.. sections.Select(s => new SectionFiche(s.Key, [.. s.Value]))];
    }

    // ------------------------------------------------------------------------------------------------------------------ CONTRÔLES

    /// <summary>Une ligne à écrire : son identifiant (null : neuve) et ses seules cellules changées.</summary>
    internal sealed record LigneChangee(int? Id, Dictionary<string, string> Cellules, Dictionary<string, object?> Colonnes)
    {
        /// <summary>Le dossier ou l'entreprise d'un débiteur ajouté.</summary>
        public EcrivainInscriptionsEndettement.DossierDebiteur? Dossier { get; init; }
    }

    internal sealed record Changement(Liste Liste, List<LigneChangee> Lignes, List<int> Supprimees);

    /// <summary>Ce que l'agent a changé, contrôlé en entier AVANT la première écriture : chaque erreur nomme sa ligne et sa colonne.</summary>
    internal static async Task<List<Changement>> ControlerAsync(GesteEnCours geste, int idInscription, int? idCreance, IReadOnlyCollection<Liste> listes, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var changements = new List<Changement>();
        foreach (var liste in listes)
        {
            var saisies = Saisies(geste, liste, erreurs);
            if (saisies is null) continue;
            var lues = await LireAsync(geste.Base, geste.Transaction, liste, liste == Creance ? idCreance ?? 0 : idInscription, ct);
            if (liste.Simple) saisies = [(lues.FirstOrDefault()?.Id, saisies[0].Cellules)];
            var tailles = await TaillesAsync(geste.Base, geste.Transaction, liste.Table, ct);
            var lignes = new List<LigneChangee>();
            for (var n = 0; n < saisies.Count; n++)
            {
                var (id, cellules) = saisies[n];
                var avant = id is null ? null : lues.FirstOrDefault(l => l.Id == id);
                var rang = $"Ligne {n + 1} : ";
                void Erreur(Colonne? c, string message) => erreurs.Add(liste.Simple ? IssueGeste.Champ(liste.Section, c!.Titre, message) : IssueGeste.Champ(liste.Section, liste.Champ, rang + message));
                if (id is not null && avant is null && !liste.Simple) { Erreur(null, "elle n'existe plus dans la base : rouvrez la fiche."); continue; }
                var ligne = new LigneChangee(id, new(StringComparer.Ordinal), []);
                foreach (var c in liste.Colonnes)
                {
                    if (!cellules.TryGetValue(c.Titre, out var brut)) { if (liste.Simple) continue; brut = ""; }
                    var valeur = brut.Trim();
                    if (c.Requise && valeur.Length == 0) { Erreur(c, CreationV2.Obligatoire(c.Titre)); continue; }
                    var (objet, lisible) = Lire(c, valeur);
                    if (!lisible) { Erreur(c, $"« {c.Titre} » : {valeur} n'est pas {(c.Nature == Nature.Date ? "une date (jj/mm/aaaa)" : c.Nature == Nature.Case ? "« oui » ou vide" : "un nombre")}."); continue; }
                    // Une valeur non changée ne se contrôle pas : une ancienne ligne de RIG v2 peut porter un code disparu.
                    if (avant is not null && Equals(Lire(c, avant.Cellules[c.Titre]).Valeur, objet) || avant is null && objet is null or false) continue;
                    if (c.Reference is { } reference && valeur.Length > 0 && !await CodeAsync(geste, reference, valeur, ct)) { Erreur(c, $"« {c.Titre} » : {valeur} n'est pas un code du greffe."); continue; }
                    var max = c.Nature switch { Nature.CodePostal => 10, Nature.Ville => 50, _ => tailles.GetValueOrDefault(c.Nom) };
                    if (objet is string t && max > 0 && t.Length > max) { Erreur(c, $"« {c.Titre} » : {max} caractères au plus."); continue; }
                    if (c.Titre == "SIREN" && valeur.Length > 0 && !(valeur.Length == 9 && valeur.All(char.IsAsciiDigit))) { Erreur(c, $"« SIREN » : {valeur} n'a pas neuf chiffres."); continue; }
                    ligne.Cellules[c.Titre] = valeur;
                    if (!c.Adresse && c.Nature != Nature.Domicile) ligne.Colonnes[c.Nom] = objet;
                }
                // Une adresse changée est écrite entière : ses trois parties, corrigées ou non.
                foreach (var c in liste.Colonnes.Where(c => c.Adresse || c.Nature == Nature.Domicile)) ligne.Cellules.TryAdd("=" + c.Titre, cellules.GetValueOrDefault(c.Titre, "").Trim());
                if (liste == Debiteurs && id is null)
                {
                    var siren = cellules.GetValueOrDefault("SIREN", "").Trim();
                    var dossier = siren.Length == 9 ? await EcrivainInscriptionsEndettement.DossierAsync(geste, "ISNULL(e.SirenDeclare, d.Siren) = @v", siren, ct)
                                                      ?? await EcrivainInscriptionsEndettement.EntrepriseSansDossierAsync(geste, siren, ct) : null;
                    if (dossier is null) { Erreur(null, $"un débiteur ajouté se nomme par le SIREN de son dossier{(siren.Length > 0 ? $" : aucune entreprise ne porte {siren}" : "")}."); continue; }
                    ligne = ligne with { Dossier = dossier };
                }
                if (id is null && !liste.Simple || ligne.Cellules.Keys.Any(k => k[0] != '=')) lignes.Add(ligne);
            }
            var gardees = saisies.Where(s => s.Id is not null).Select(s => s.Id!.Value).ToHashSet();
            var supprimees = liste.Simple ? [] : lues.Where(l => !gardees.Contains(l.Id)).Select(l => l.Id).ToList();
            if ((liste == Creanciers || liste == Debiteurs) && saisies.Count == 0 && lues.Count > 0)
                erreurs.Add(IssueGeste.Champ(liste.Section, liste.Champ, $"Une inscription garde au moins un {(liste == Creanciers ? "créancier" : "débiteur")}."));
            if (lignes.Count > 0 || supprimees.Count > 0) changements.Add(new Changement(liste, lignes, supprimees));
        }
        return changements;
    }

    /// <summary>Les lignes saisies de la liste, « id » compris ; null si l'écran n'a rien envoyé d'elle.</summary>
    private static List<(int? Id, Dictionary<string, string> Cellules)>? Saisies(GesteEnCours geste, Liste liste, List<ChampEnErreur> erreurs)
    {
        if (liste.Simple)
        {
            var champs = liste.Colonnes.Select(c => (c.Titre, Valeur: geste.Valeur(liste.Section, c.Titre))).Where(c => c.Valeur is not null).ToDictionary(c => c.Titre, c => c.Valeur!);
            return champs.Count == 0 ? null : [(null, champs)];
        }
        if (geste.Valeur(liste.Section, liste.Champ) is not { } texte) return null;
        if (texte.Trim().Length == 0) return [];
        try
        {
            return [.. (JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(texte) ?? [])
                .Select(l => l.ToDictionary(c => c.Key, c => c.Value.ValueKind == JsonValueKind.String ? c.Value.GetString() ?? "" : c.Value.ToString(), StringComparer.Ordinal))
                .Where(l => l.Any(c => c.Key != "id" && c.Value.Trim().Length > 0))
                .Select(l => (int.TryParse(l.GetValueOrDefault("id"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? (int?)id : null, l))];
        }
        catch (JsonException)
        {
            erreurs.Add(IssueGeste.Champ(liste.Section, liste.Champ, $"« {liste.Champ} » est illisible : une liste de lignes est attendue."));
            return null;
        }
    }

    private static (object? Valeur, bool Lisible) Lire(Colonne c, string valeur)
    {
        if (valeur.Length == 0) return (c.Nature == Nature.Case ? false : null, true);
        switch (c.Nature)
        {
            case Nature.Date:
                return DateTime.TryParseExact(valeur, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (d, true) : (null, false);
            case Nature.Montant:
                return decimal.TryParse(valeur.Replace(" ", "", StringComparison.Ordinal).Replace("\u00a0", "", StringComparison.Ordinal).Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? (m, true) : (null, false);
            case Nature.Entier:
                return int.TryParse(valeur, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (n, true) : (null, false);
            case Nature.Case:
                return valeur.ToLowerInvariant() switch { "oui" or "true" or "1" => (true, true), "non" or "false" or "0" => (false, true), _ => (null, false) };
            default:
                return (valeur, true);
        }
    }

    private static async Task<bool> CodeAsync(GesteEnCours geste, string reference, string valeur, CancellationToken ct)
    {
        var coupe = reference.LastIndexOf('.');
        await using var r = await geste.LireAsync($"SELECT TOP (1) 1 FROM {reference[..coupe]} WHERE {reference[(coupe + 1)..]} = @v", ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct);
    }

    // ------------------------------------------------------------------------------------------------------------------ ÉCRITURE

    /// <summary>Écrit les changements sur l'inscription ; <paramref name="copies"/> : pour un renouvellement, l'identifiant de la copie de chaque ligne lue sur l'ancienne. Rend un refus de
    /// numérotation, ou null.</summary>
    internal static async Task<string?> AppliquerAsync(GesteEnCours geste, IEnumerable<Changement> changements, int idInscription, int? idCreance, DateTime travail,
        IReadOnlyDictionary<(string Table, int Id), int>? copies, CancellationToken ct)
    {
        foreach (var (liste, lignes, supprimees) in changements)
        {
            int Copie(int id) => copies is null ? id : copies.TryGetValue((liste.Table, id), out var copie) ? copie : 0;
            foreach (var id in supprimees.Select(Copie).Where(i => i != 0)) await SupprimerAsync(geste, liste, id, ct);
            foreach (var ligne in lignes)
            {
                var cible = liste.Simple ? (liste == Creance ? idCreance : idInscription) : ligne.Id is { } id ? Copie(id) : null;
                if (cible == 0) continue;
                await AdressesAsync(geste, liste, ligne, cible, ct);
                if (cible is { } existante)
                {
                    if (ligne.Colonnes.Count == 0) continue;
                    var noms = ligne.Colonnes.Keys.ToArray();
                    await geste.EcrireAsync($"UPDATE {liste.Table} SET {string.Join(", ", noms.Select((n, i) => $"{n} = @p{i}"))} WHERE {liste.Cle} = @id", ct,
                        [.. noms.Select((n, i) => new SqlParameter($"@p{i}", ligne.Colonnes[n] ?? DBNull.Value)), new SqlParameter("@id", existante)]);
                    continue;
                }
                if (await AjouterAsync(geste, liste, ligne, idInscription, travail, ct) is { } refus) return refus;
            }
            if (liste is { Ordre: { } ordre, Renumerote: true })
                await geste.EcrireAsync($"""
                    UPDATE {liste.Table} SET {ordre} = r.Rang FROM {liste.Table}
                    JOIN (SELECT {liste.Cle} AS Cle, ROW_NUMBER() OVER (ORDER BY {ordre}, {liste.Cle}) AS Rang FROM {liste.Table} WHERE {liste.Lien} = @i) AS r ON r.Cle = {liste.Table}.{liste.Cle}
                    WHERE {ordre} <> r.Rang
                    """, ct, new SqlParameter("@i", idInscription));
        }
        return null;
    }

    /// <summary>Une créance vide, rattachée à une inscription qui n'en a pas : l'agent lui en saisit une.</summary>
    internal static async Task<int> CreanceNeuveAsync(GesteEnCours geste, int idInscription, CancellationToken ct)
    {
        var creance = await EcrivainInscriptionsEndettement.EcrireCreanceAsync(geste, null, null, null, ct);
        await geste.EcrireAsync("UPDATE rec.Inscription SET IdCreance = @c WHERE Id = @i", ct, new SqlParameter("@c", creance), new SqlParameter("@i", idInscription));
        return creance;
    }

    /// <summary>Les adresses et le domicile élu d'une ligne : une adresse changée est écrite neuve, et sa clé mise dans la ligne.</summary>
    private static async Task AdressesAsync(GesteEnCours geste, Liste liste, LigneChangee ligne, int? cible, CancellationToken ct)
    {
        async Task<int?> AdresseAsync(string cle)
        {
            string Lue(Nature nature) => ligne.Cellules.GetValueOrDefault("=" + liste.Colonnes.First(c => c.Nom == cle && c.Nature == nature).Titre, "");
            var a = new FacturationV2.AdresseSaisie(Lue(Nature.Voie), Lue(Nature.CodePostal), Lue(Nature.Ville));
            return (a.NomVoie + a.CodePostal + a.Localite).Length == 0 ? null : await FacturationV2.InsererAdresseAsync(geste, a, ct);
        }
        bool Change(string cle) => liste.Colonnes.Any(c => c.Nom == cle && ligne.Cellules.ContainsKey(c.Titre));
        foreach (var cle in liste.Colonnes.Where(c => c.Nature == Nature.Voie && c.Nom != AdresseDomicile).Select(c => c.Nom))
            if (Change(cle)) ligne.Colonnes[cle] = await AdresseAsync(cle);
        if (liste != Creanciers || !Change("DMCEL_TEXTE") && !Change(AdresseDomicile)) return;
        var texte = ligne.Cellules.GetValueOrDefault("=Domicile élu", "");
        int? adresse;
        if (Change(AdresseDomicile)) adresse = await AdresseAsync(AdresseDomicile);
        else
        {
            await using var r = await geste.LireAsync("SELECT d.DMCEL_ID_ADRBS FROM v2.CREANCIER AS c JOIN v2.DOMICILE_ELU AS d ON d.DMCEL_ID_DMCEL = c.CREND_ID_DMCEL WHERE c.CREND_ID_CREND = @c", ct,
                new SqlParameter("@c", (object?)cible ?? DBNull.Value));
            adresse = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
        }
        ligne.Colonnes[DomicileElu] = texte.Length == 0 && adresse is null ? null : await geste.InsererAsync("v2.DOMICILE_ELU", "DMCEL_ID_DMCEL",
            new Dictionary<string, object?> { ["DMCEL_TEXTE"] = texte.Length > 0 ? texte : null, ["DMCEL_ID_ADRBS"] = adresse }, ct);
    }

    private static async Task<string?> AjouterAsync(GesteEnCours geste, Liste liste, LigneChangee ligne, int idInscription, DateTime travail, CancellationToken ct)
    {
        if (ligne.Dossier is { } dossier)
        {
            var neuf = await EcrivainInscriptionsEndettement.EcrireDebiteurAsync(geste, idInscription, await SuivantAsync(geste, liste, idInscription, ct), dossier, null, ct);
            return neuf > 0 ? null : "débiteur non écrit";
        }
        var valeurs = liste.Defauts.ToDictionary(d => d.Colonne, d => (object?)d.Valeur);
        foreach (var (nom, valeur) in ligne.Colonnes) valeurs[nom] = valeur;
        valeurs[liste.Lien] = idInscription;
        if (liste.Ordre is { } ordre) valeurs[ordre] = await SuivantAsync(geste, liste, idInscription, ct);
        if (liste == Parts)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) BNCNC_ID_BNCNC FROM v2.BIEN_CONCERNE WHERE BNCNC_ID_INSCR = @i ORDER BY BNCNC_NUM_ORDRE, BNCNC_ID_BNCNC", ct, new SqlParameter("@i", idInscription));
            if (!await r.ReadAsync(ct)) return "Des parts nanties se rattachent à un bien : ajoutez d'abord le bien concerné.";
            valeurs[liste.Lien] = r.GetInt32(0);
        }
        if (liste == Mentions)
        {
            // Une mention neuve prend la date de travail et un numéro de registre « EAR » de son année (Inscription.cs:1838-1843) ; sa formalité vient avec AssurerFormalitesAsync.
            var date = valeurs.GetValueOrDefault("MNMRG_DATE") as DateTime? ?? travail;
            var (registre, refus) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, date.Year, ct);
            if (registre is null) return refus;
            (valeurs["MNMRG_DATE"], valeurs["MNMRG_NUM_REGISTRE"]) = (date, registre);
        }
        if (liste == Commentaires)
        {
            await using var r = await geste.LireAsync("SELECT DateInscription FROM rec.Inscription WHERE Id = @i", ct, new SqlParameter("@i", idInscription));
            valeurs["ZNNT_DATE"] = await r.ReadAsync(ct) ? r.GetDateTime(0) : travail;
        }
        await geste.InsererAsync(liste.Table, liste.Cle, valeurs, ct);
        return null;
    }

    private static async Task<short> SuivantAsync(GesteEnCours geste, Liste liste, int idInscription, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT ISNULL(MAX({liste.Ordre}), 0) + 1 FROM {liste.Table} WHERE {liste.Lien} = @i", ct, new SqlParameter("@i", idInscription));
        return await r.ReadAsync(ct) ? Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture) : (short)1;
    }

    private static async Task SupprimerAsync(GesteEnCours geste, Liste liste, int id, CancellationToken ct)
    {
        var p = new SqlParameter("@id", id);
        if (liste == Mentions) await geste.EcrireAsync("DELETE FROM v2.FORMALITE_ENDETTEMENT WHERE FMEDT_ID_MNMRG = @id", ct, new SqlParameter("@id", id));
        if (liste == Biens) await geste.EcrireAsync("DELETE FROM v2.PARTS_NANTIES WHERE PRTNA_ID_BNCNC = @id", ct, new SqlParameter("@id", id));
        await geste.EcrireAsync($"DELETE FROM {liste.Table} WHERE {liste.Cle} = @id", ct, p);
    }

    /// <summary>
    /// Chaque mention de l'inscription, puis l'inscription, a sa FORMALITÉ : RIG v2 crée à l'enregistrement celle qui manque (OPEGS_MENTION_MARGINALE.cs:163-168, OPEG_INSCRIPTION), à la date de
    /// travail et sous le registre de ce qu'elle couvre. Mesuré sur le renouvellement 6671600 : 226282 à 226285 les mentions, 226286 l'inscription.
    /// </summary>
    internal static async Task AssurerFormalitesAsync(GesteEnCours geste, int idInscription, DateTime travail, CancellationToken ct)
    {
        var manquantes = new List<(int Mention, string? Registre)>();
        await using (var r = await geste.LireAsync("""
            SELECT m.MNMRG_ID_MNMRG, m.MNMRG_NUM_REGISTRE FROM v2.MENTION_MARGINALE AS m WHERE m.MNMRG_ID_INSCR = @i
              AND NOT EXISTS (SELECT 1 FROM v2.FORMALITE_ENDETTEMENT AS f WHERE f.FMEDT_ID_MNMRG = m.MNMRG_ID_MNMRG) ORDER BY m.MNMRG_ID_MNMRG
            """, ct, new SqlParameter("@i", idInscription)))
            while (await r.ReadAsync(ct)) manquantes.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetString(1)));
        foreach (var (mention, registre) in manquantes) await FormaliteAsync(geste, "FMEDT_ID_MNMRG", mention, travail, registre, ct);
        string? registreInscription = null;
        var manque = false;
        await using (var r = await geste.LireAsync("""
            SELECT i.NumeroRegistre FROM rec.Inscription AS i WHERE i.Id = @i AND NOT EXISTS (SELECT 1 FROM v2.FORMALITE_ENDETTEMENT AS f WHERE f.FMEDT_ID_INSCR = i.Id)
            """, ct, new SqlParameter("@i", idInscription)))
            if (await r.ReadAsync(ct)) (manque, registreInscription) = (true, r.IsDBNull(0) ? null : r.GetString(0));
        if (manque) await FormaliteAsync(geste, "FMEDT_ID_INSCR", idInscription, travail, registreInscription, ct);
    }

    /// <summary>Une formalité rattachée à une inscription, une mention ou une radiation (<paramref name="lien"/>).</summary>
    internal static Task<int> FormaliteAsync(GesteEnCours geste, string lien, int id, DateTime date, string? registre, CancellationToken ct)
        => geste.InsererAsync("v2.FORMALITE_ENDETTEMENT", "FMEDT_ID_FMEDT", new Dictionary<string, object?>
        {
            [lien] = id, ["FMEDT_DATE_FORMALITE"] = date, ["FMEDT_NUM_REGISTRE"] = registre, ["FMEDT_TRAITEMENT_SURV"] = false, ["FMEDT_IS_DEMAT"] = false, ["FMEDT_VIDI_ARCHIVAGE_ETAT"] = "0",
        }, ct);

    /// <summary>Copie les lignes de <paramref name="table"/> que <paramref name="filtre"/> garde, avec <paramref name="changees"/> par-dessus ; rend l'identifiant de chaque copie.</summary>
    internal static async Task<List<(int Ancienne, int Copie)>> CopierAsync(GesteEnCours geste, string table, string cle, string filtre, int id, Dictionary<string, object?> changees, CancellationToken ct)
    {
        var lignes = new List<(int Id, Dictionary<string, object?> Valeurs)>();
        await using (var r = await geste.LireAsync($"SELECT * FROM {table} WHERE {filtre} ORDER BY {cle}", ct, new SqlParameter("@i", id)))
            while (await r.ReadAsync(ct))
            {
                var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < r.FieldCount; i++) if (!r.GetName(i).Equals(cle, StringComparison.OrdinalIgnoreCase) && !r.IsDBNull(i)) valeurs[r.GetName(i)] = r.GetValue(i);
                // Une base réduite (un banc) n'a pas toutes les colonnes de RIG v2 : seules celles que la table porte.
                var portees = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var (nom, valeur) in changees.Where(c => portees.Contains(c.Key))) valeurs[nom] = valeur;
                lignes.Add((Convert.ToInt32(r[cle], CultureInfo.InvariantCulture), valeurs));
            }
        var copies = new List<(int, int)>();
        foreach (var (ancienne, valeurs) in lignes) copies.Add((ancienne, await geste.InsererAsync(table, cle, valeurs, ct)));
        return copies;
    }
}
