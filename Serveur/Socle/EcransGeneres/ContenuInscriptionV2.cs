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
    internal enum Nature { Texte, Date, Montant, Entier, Case, Voie, CodePostal, Ville, Mention }

    /// <summary>Une colonne : son titre à l'écran, sa colonne dans la base (pour une adresse : la clé étrangère qui la porte), sa nature.</summary>
    internal sealed record Colonne(string Titre, string Nom, Nature Nature = Nature.Texte)
    {
        /// <summary>La liste des codes admis (« rcs.TypeMentionSurete »).</summary>
        public string? Reference { get; init; }
        /// <summary>Les seules valeurs admises, quand elles ne sont dans aucune liste de la base.</summary>
        public string[] Admises { get; init; } = [];
        public bool Requise { get; init; }
        /// <summary>Le titre d'une case sans sa réponse attendue « (oui) », que l'écran de saisie rend en case à cocher : celui des écrans de lecture.</summary>
        public string Nu => Titre.Replace(" (oui)", "", StringComparison.Ordinal);
        public bool Adresse => Nature is Nature.Voie or Nature.CodePostal or Nature.Ville;
    }

    /// <summary>Une liste (ou, avec <see cref="Simple"/>, une section de champs) : sa table (ou la vue qui la rend avec les noms, <see cref="PersonnesRcs"/>) et la colonne qui la rattache.</summary>
    internal sealed record Liste(string Section, string Champ, string Table, string Lien, Colonne[] Colonnes)
    {
        public bool Simple { get; init; }
        /// <summary>Les lignes ont un numéro d'ordre (Ordre) ; une ligne neuve prend le suivant.</summary>
        public bool Ordonnee { get; init; }
        /// <summary>La valeur qui met une ligne dans cette liste : la qualité d'une partie, la nature d'un passage au registre.</summary>
        public (string Colonne, string Valeur)? Selon { get; init; }
        /// <summary>Au plus une par inscription, SUR la ligne de l'inscription (sa créance, ses clauses de warrant) : la colonne qui, vide, dit qu'elle n'en a pas.</summary>
        public string? Presence { get; init; }
        /// <summary>Vrai : RIG v2 renumérote toute la liste à chaque enregistrement (créanciers et biens, Inscription.cs:1754-1782), pas les débiteurs.</summary>
        public bool Renumerote { get; init; }
        /// <summary>Les valeurs d'une ligne neuve que l'écran ne montre pas (colonnes obligatoires de la table).</summary>
        public (string Colonne, object Valeur)[] Defauts { get; init; } = [];
        /// <summary>Les lignes de l'inscription « @i ».</summary>
        public string Filtre => (Selon, Presence) switch
        {
            _ when this == Parts => "IdBienGreve IN (SELECT b.Id FROM rcs.BienGreve AS b WHERE b.IdSurete = @i)",
            ({ } s, _) => $"{Lien} = @i AND {s.Colonne} = N'{s.Valeur}'", (_, { } p) => $"{Lien} = @i AND {p} IS NOT NULL", _ => $"{Lien} = @i",
        };
        /// <summary>La table qui s'écrit.</summary>
        public string Ecrite => PersonnesRcs.TableDe(Table);
        public string[] Titres => [.. Colonnes.Select(c => c.Titre)];
    }

    private const string AdresseDomicile = "IdAdresseDomicileElu";

    internal static readonly Liste Inscription = new("Inscription", "", "rcs.Surete", "Id",
    [
        new("Date d'inscription", "DateInscription", Nature.Date) { Requise = true }, new("Date de péremption", "DatePeremption", Nature.Date), new("Date d'effet", "DateEffet", Nature.Date),
        new("Date de diffusion", "DateDiffusion", Nature.Date) { Requise = true }, new("Par transfert", "EstParTransfert", Nature.Case), new("Renouvelable", "EstRenouvelable", Nature.Case),
    ]) { Simple = true };

    internal static readonly Liste Creance = new("Créance", "", "rcs.Surete", "Id",
    [
        new("Montant total", "MontantTotal", Nature.Montant), new("Monnaie", "Monnaie") { Reference = "ref.Monnaie" }, new("Montant principal", "MontantPrincipal", Nature.Montant),
        new("Montant des accessoires", "MontantAccessoires", Nature.Montant),
        new("Taux d'intérêt", "TauxInteret"), new("Date d'expiration", "DateExpiration", Nature.Date), new("Date d'échéance", "DateEcheance", Nature.Date), new("Durée", "Duree"),
        new("Sauf mémoire", "EstSaufMemoire", Nature.Case), new("Créances futures", "CreancesFutures"), new("Article 244", "AvecArticle244", Nature.Case),
        new("Dispositions particulières", "AvecDispositionsParticulieres", Nature.Case), new("Choses fongibles aliénables", "SontChosesAlienables", Nature.Case),
        new("Parts sociales aliénables", "SontPartsAlienables", Nature.Case), new("Action résolutoire", "AvecActionResolutoire", Nature.Case), new("Pacte commissoire", "AvecPacteCommissoire", Nature.Case),
        new("Marque, brevet, dessin, modèle", "AvecProprieteIndustrielle", Nature.Case),
    ]) { Simple = true, Presence = "EstLiquide", Defauts = [("EstLiquide", true)] };

    internal static readonly Liste Creanciers = new("Créanciers", "Créanciers", SuretesRcs.Parties, "IdSurete",
    [
        new("Civilité", "Civilite") { Reference = "ref.Civilite" }, new("Nom", "Denomination") { Requise = true }, new("Prénoms", "Prenoms"), new("Nom d'usage", "NomUsage"),
        new("Forme juridique", "FormeJuridique") { Reference = "ref.FormeJuridique" }, new("SIREN", "Siren"), new("Ville du RCS", "CodeGreffe"),
        new("Adresse", "IdAdresse", Nature.Voie), new("Code postal", "IdAdresse", Nature.CodePostal), new("Ville", "IdAdresse", Nature.Ville),
        new("Résolution (oui)", "AvecResolution", Nature.Case), new("Domicile élu", "DomicileElu"),
        new("Adresse du domicile élu", AdresseDomicile, Nature.Voie), new("Code postal du domicile élu", AdresseDomicile, Nature.CodePostal), new("Ville du domicile élu", AdresseDomicile, Nature.Ville),
    ]) { Ordonnee = true, Renumerote = true, Selon = ("Qualite", SuretesRcs.Creancier), Defauts = [("Civilite", "PM")] };

    internal static readonly Liste Debiteurs = new("Débiteurs", "Débiteurs", SuretesRcs.Parties, "IdSurete",
    [
        new("SIREN", "Siren"), new("Civilité", "Civilite") { Reference = "ref.Civilite" }, new("Dénomination", "Denomination"), new("Désignation", "Designation"),
        new("Patronyme", "Patronyme"), new("Prénoms", "Prenoms"),
        new("Adresse", "IdAdresse", Nature.Voie), new("Code postal", "IdAdresse", Nature.CodePostal), new("Ville", "IdAdresse", Nature.Ville),
        new("Date de naissance", "DateNaissance", Nature.Date), new("Lieu de naissance", "LieuNaissance"), new("Département de naissance", "DepartementNaissance"),
        new("Pays de naissance", "PaysNaissance") { Reference = "ref.Pays" }, new("Nationalité", "Nationalite") { Reference = "ref.Nationalite" }, new("Matricule employeur", "MatriculeEmployeur"),
    ]) { Ordonnee = true, Selon = ("Qualite", SuretesRcs.Debiteur) };

    internal static readonly Liste Biens = new("Biens concernés", "Biens concernés", "rcs.BienGreve", "IdSurete",
    [
        new("Catégorie", "CategorieBien") { Reference = "rcs.CategorieBien" }, new("Description", "Description"), new("Type de bien", "TypeBien") { Reference = "rcs.TypeBien" },
        new("Quantité", "Nombre", Nature.Entier), new("Qualité", "Qualite"), new("Valeur", "Valeur", Nature.Montant), new("Marque", "Marque"), new("Numéro de série", "NumeroSerie"),
        new("Immatriculation", "NumeroImmatriculation"), new("Gardien", "Gardien"), new("Désignation du contrat", "DesignationContrat"), new("Autres éléments", "AutresElements"),
        new("Prix du matériel", "PrixMateriel", Nature.Montant), new("Prix des marchandises", "PrixMarchandise", Nature.Montant),
        new("Prix des éléments incorporels", "PrixElementIncorporel", Nature.Montant), new("Prix total", "PrixTotal", Nature.Montant),
        new("Adresse", "IdAdresse", Nature.Voie), new("Code postal", "IdAdresse", Nature.CodePostal), new("Ville", "IdAdresse", Nature.Ville),
        new("Déplaçable (oui)", "EstDeplacable", Nature.Case), new("Facture annexée (oui)", "AvecFactureAnnexee", Nature.Case), new("Diminution des stocks (oui)", "AvecDiminutionStocks", Nature.Case),
    ]) { Ordonnee = true, Renumerote = true };

    /// <summary>Les parts nanties d'un bien de catégorie 12 : elles se corrigent ; une ligne neuve se rattache au premier bien de l'inscription.</summary>
    internal static readonly Liste Parts = new("Biens concernés", "Parts nanties", SuretesRcs.PartsNanties, "IdBienGreve",
    [
        new("SIREN", "Siren"), new("Dénomination", "Denomination") { Requise = true }, new("Forme juridique", "FormeJuridique") { Reference = "ref.FormeJuridique" }, new("Code greffe", "CodeGreffe"),
        new("Nombre de parts", "Nombre", Nature.Entier), new("Valeur nominale", "ValeurNominale", Nature.Montant), new("Monnaie", "Monnaie") { Reference = "ref.Monnaie" }, new("Numéros des parts", "Numeros"),
        new("Créancier agréé (oui)", "EstCreancierAgree", Nature.Case),
        new("Adresse", "IdAdresse", Nature.Voie), new("Code postal", "IdAdresse", Nature.CodePostal), new("Ville", "IdAdresse", Nature.Ville),
    ]);

    internal static readonly Liste Actes = new("Actes", "Actes d'endettement", "rcs.ActeSurete", "IdSurete",
    [
        new("Code de l'acte", "TypeActe") { Reference = "rcs.TypeActeSurete", Requise = true }, new("Date de l'acte", "DateActe", Nature.Date),
        new("Désignation", "Designation"), new("Auteur", "Auteur"), new("Localisation de l'auteur", "LocalisationAuteur"),
        new("Date d'enregistrement", "DateEnregistrement", Nature.Date), new("Lieu d'enregistrement", "LieuEnregistrement"), new("Réponse à l'impayé", "ReponseImpaye"),
        new("Durée de validité", "DureeValidite"),
    ]);

    /// <summary>Les actes que la CORRECTION montre : ceux d'une mention en marge disent laquelle, par son rang dans la liste des mentions, et un acte s'y rattache (ACEND_ID_MNMRG, version 2026.6.6 de
    /// RIG v2 : OPE_MENTION_MARGINALE.cs, _ChargerActesEndettement, « mention enregistrée, en XINS : ses actes, modifiables »). Le renouvellement ne le montre pas, comme lui.</summary>
    internal static readonly Liste ActesEtMention = Actes with { Colonnes = [.. Actes.Colonnes, new("Rang de sa mention", "IdFormalite", Nature.Mention)] };

    internal static readonly Liste Mentions = new("Mentions et commentaires", "Mentions marginales", "rcs.FormaliteSurete", "IdSurete",
    [
        new("Type de mention", "TypeMention") { Reference = "rcs.TypeMentionSurete", Requise = true }, new("Texte de la mention", "Texte") { Requise = true },
        new("Date de la mention", "DateEffet", Nature.Date), new("Ne pas éditer dans le certificat (oui)", "EstEditee", Nature.Case),
    ]) { Ordonnee = true, Selon = ("Nature", SuretesRcs.Mention) };

    internal static readonly Liste Commentaires = new("Mentions et commentaires", "Commentaires", "rcs.Note", "IdSurete",
        [new("Commentaire", "Texte") { Requise = true }, new("Publiable (oui)", "EstDiffusable", Nature.Case)]) { Defauts = [("EstDiffusable", false)] };

    internal static readonly Liste Acteurs = new("Acteurs et warrant", "Acteurs", SuretesRcs.Parties, "IdSurete",
    [
        new("Civilité", "Civilite") { Reference = "ref.Civilite" }, new("Raison sociale", "Denomination"), new("Patronyme", "Patronyme"), new("Prénoms", "Prenoms"),
        new("Nom d'usage", "NomUsage"), new("Forme juridique", "FormeJuridique") { Reference = "ref.FormeJuridique" }, new("SIREN", "Siren"), new("Ville du RCS", "CodeGreffe"),
        new("Numéro de dépôt", "NumeroDepot"), new("Date de dépôt", "DateDepot", Nature.Date),
        new("Adresse", "IdAdresse", Nature.Voie), new("Code postal", "IdAdresse", Nature.CodePostal), new("Ville", "IdAdresse", Nature.Ville),
    ]) { Ordonnee = true, Selon = ("Qualite", SuretesRcs.AutreActeur) };

    internal static readonly Liste Warrant = new("Acteurs et warrant", "Warrant", "rcs.Surete", "Id",
    [
        new("Qualité du débiteur", "QualiteDebiteur") { Admises = ["PROPRIETAIRE", "LOCAT_SANS_AVIS", "LOCAT_AVEC_AVIS"] }, new("Propriétaire avisé (oui)", "EstProprietaireAvise", Nature.Case),
        new("Date d'envoi du recommandé", "DateEnvoiRecommande", Nature.Date),
        new("Date d'opposition", "DateOpposition", Nature.Date), new("Dispense à l'escompteur (oui)", "EstDispenseEscompteur", Nature.Case), new("Numéro d'ordre attribué (oui)", "AvecNumeroOrdre", Nature.Case),
        new("Acceptation de la garde (oui)", "EstGardeAcceptee", Nature.Case), new("Interdiction d'aliéner (oui)", "EstAlienationInterdite", Nature.Case), new("Par transfert (oui)", "EstWarrantTransfere", Nature.Case),
        new("Numéro initial", "NumeroInitial"), new("Date initiale", "DateInitiale", Nature.Date), new("Lieu initial", "LieuInitial"),
    ]) { Presence = "EstProprietaireAvise", Defauts = [("EstProprietaireAvise", false)] };

    /// <summary>Tout ce qui se corrige, dans l'ordre d'écriture : les biens avant leurs parts.</summary>
    internal static readonly Liste[] Toutes = [Inscription, Creance, Creanciers, Debiteurs, Biens, Parts, ActesEtMention, Mentions, Commentaires, Acteurs, Warrant];

    // ------------------------------------------------------------------------------------------------------------------ LECTURE

    /// <summary>Une ligne lue : son identifiant et ses cellules au format de l'écran, par titre.</summary>
    internal sealed record Rangee(int Id, Dictionary<string, string> Cellules);

    /// <summary>Le rang de chaque mention de l'inscription « @i », dans l'ordre où l'écran les liste.</summary>
    private const string RangsMentions = $"(SELECT Id, ROW_NUMBER() OVER (ORDER BY Ordre, Id) AS Rang FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'{SuretesRcs.Mention}')";

    /// <summary>Les lignes de la liste, dans l'ordre de RIG v2.</summary>
    internal static async Task<List<Rangee>> LireAsync(SqlConnection cn, SqlTransaction? tx, Liste liste, int idInscription, CancellationToken ct)
    {
        var champs = liste.Colonnes.Select(c => c.Nature switch
        {
            Nature.Voie => $"LTRIM(RTRIM(CONCAT(a_{c.Nom}.NumeroVoie + ' ', a_{c.Nom}.ComplementNumero + ' ', a_{c.Nom}.TypeVoie + ' ', a_{c.Nom}.NomVoie)))",
            Nature.CodePostal => $"a_{c.Nom}.CodePostal", Nature.Ville => $"a_{c.Nom}.Localite",
            Nature.Mention => $"(SELECT m.Rang FROM {RangsMentions} AS m WHERE m.Id = x.{c.Nom})", _ => $"x.{c.Nom}",
        });
        var adresses = liste.Colonnes.Where(c => c.Nature == Nature.Voie).Select(c => $"LEFT JOIN rcs.Adresse AS a_{c.Nom} ON a_{c.Nom}.Id = x.{c.Nom}");
        var sql = $"SELECT x.Id, {string.Join(", ", champs)} FROM (SELECT * FROM {liste.Table} WHERE {liste.Filtre}) AS x {string.Join(" ", adresses)} ORDER BY {(liste.Ordonnee ? "x.Ordre, " : "")}x.Id";
        var lignes = new List<Rangee>();
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@i", idInscription);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lignes.Add(new Rangee(r.GetInt32(0), liste.Colonnes.Select((c, i) => (c.Titre, Valeur: Texte(r.IsDBNull(i + 1) ? null : r.GetValue(i + 1), liste.Simple)))
                .ToDictionary(c => c.Titre, c => c.Valeur, StringComparer.Ordinal)));
        return lignes;
    }

    /// <summary>La longueur admise de chaque colonne de la table (0 : sans limite).</summary>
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
    internal static async Task<List<SectionFiche>> SectionsAsync(SqlConnection cn, int idInscription, bool modifiable, IReadOnlyCollection<Liste> listes, CancellationToken ct)
    {
        var sections = new Dictionary<string, List<ChampFiche>>();
        foreach (var liste in listes)
        {
            var champs = sections.TryGetValue(liste.Section, out var deja) ? deja : sections[liste.Section] = [];
            var lignes = await LireAsync(cn, null, liste, idInscription, ct);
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
    internal static async Task<List<Changement>> ControlerAsync(GesteEnCours geste, int idInscription, IReadOnlyCollection<Liste> listes, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var changements = new List<Changement>();
        foreach (var liste in listes)
        {
            var saisies = Saisies(geste, liste, erreurs);
            if (saisies is null) continue;
            var lues = await LireAsync(geste.Base, geste.Transaction, liste, idInscription, ct);
            if (liste.Simple) saisies = [(lues.FirstOrDefault()?.Id, saisies[0].Cellules)];
            else if (liste.Presence is not null && saisies.Count > 1) erreurs.Add(IssueGeste.Champ(liste.Section, liste.Champ, $"Une inscription n'a qu'un {liste.Champ.ToLowerInvariant()}."));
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
                    // Une liste de choix envoie « code · libellé » : le code seul s'écrit.
                    var valeur = c.Reference is null ? brut.Trim() : EcrivainNouvelleInstance.Code(brut.Trim());
                    if (c.Requise && valeur.Length == 0) { Erreur(c, CreationV2.Obligatoire(c.Titre)); continue; }
                    var (objet, lisible) = Lire(c, valeur);
                    if (!lisible) { Erreur(c, $"« {c.Titre} » : {valeur} n'est pas {(c.Nature == Nature.Date ? "une date (jj/mm/aaaa)" : c.Nature == Nature.Case ? "« oui » ou vide" : "un nombre")}."); continue; }
                    // Une valeur non changée ne se contrôle pas : une ancienne ligne de RIG v2 peut porter un code disparu.
                    if (avant is not null && Equals(Lire(c, avant.Cellules[c.Titre]).Valeur, objet) || avant is null && objet is null or false) continue;
                    if (c.Reference is { } reference && valeur.Length > 0 && !await CodeAsync(geste, reference, valeur, ct)) { Erreur(c, $"« {c.Titre} » : {valeur} n'est pas un code du greffe."); continue; }
                    if (c.Admises.Length > 0 && valeur.Length > 0 && !c.Admises.Contains(valeur, StringComparer.Ordinal)) { Erreur(c, $"« {c.Titre} » : {valeur} n'est pas l'une des valeurs admises ({string.Join(", ", c.Admises)})."); continue; }
                    var max = c.Nature switch { Nature.CodePostal => 10, Nature.Ville => 50, _ => tailles.GetValueOrDefault(c.Nom) };
                    if (objet is string t && max > 0 && t.Length > max) { Erreur(c, $"« {c.Titre} » : {max} caractères au plus."); continue; }
                    if (c.Titre == "SIREN" && valeur.Length > 0 && !(valeur.Length == 9 && valeur.All(char.IsAsciiDigit))) { Erreur(c, $"« SIREN » : {valeur} n'a pas neuf chiffres."); continue; }
                    if (c.Nature == Nature.Mention && objet is int rangMention)
                    {
                        objet = await MentionAsync(geste, idInscription, rangMention, ct);
                        if (objet is null) { Erreur(c, $"« {c.Titre} » : l'inscription n'a pas de mention enregistrée au rang {rangMention}."); continue; }
                    }
                    ligne.Cellules[c.Titre] = valeur;
                    if (!c.Adresse) ligne.Colonnes[c.Nom] = objet;
                }
                // Une adresse changée est écrite entière : ses trois parties, corrigées ou non.
                foreach (var c in liste.Colonnes.Where(c => c.Adresse)) ligne.Cellules.TryAdd("=" + c.Titre, cellules.GetValueOrDefault(c.Titre, "").Trim());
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
            case Nature.Entier or Nature.Mention:
                return int.TryParse(valeur, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? (n, true) : (null, false);
            case Nature.Case:
                return valeur.ToLowerInvariant() switch { "oui" or "true" or "1" => (true, true), "non" or "false" or "0" => (false, true), _ => (null, false) };
            default:
                return (valeur, true);
        }
    }

    /// <summary>La mention enregistrée à ce rang de la liste ; null s'il n'y en a pas.</summary>
    private static async Task<object?> MentionAsync(GesteEnCours geste, int idInscription, int rang, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT m.Id FROM {RangsMentions} AS m WHERE m.Rang = @r", ct, new SqlParameter("@i", idInscription), new SqlParameter("@r", rang));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    private static async Task<bool> CodeAsync(GesteEnCours geste, string reference, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT 1 FROM {reference} WHERE Code = @v", ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct);
    }

    // ------------------------------------------------------------------------------------------------------------------ ÉCRITURE

    /// <summary>Écrit les changements sur l'inscription ; <paramref name="copies"/> : pour un renouvellement, l'identifiant de la copie de chaque ligne lue sur l'ancienne. Rend un refus de
    /// numérotation, ou null.</summary>
    internal static async Task<string?> AppliquerAsync(GesteEnCours geste, IEnumerable<Changement> changements, int idInscription, DateTime travail,
        IReadOnlyDictionary<(string Table, int Id), int>? copies, CancellationToken ct)
    {
        foreach (var (liste, lignes, supprimees) in changements)
        {
            int Copie(int id) => copies is null ? id : copies.TryGetValue((liste.Ecrite, id), out var copie) ? copie : 0;
            foreach (var id in supprimees.Select(Copie).Where(i => i != 0)) await SupprimerAsync(geste, liste, id, ct);
            foreach (var ligne in lignes)
            {
                var surLInscription = liste.Simple || liste.Presence is not null;
                int? cible = surLInscription ? idInscription : ligne.Id is { } id ? Copie(id) : null;
                if (cible == 0) continue;
                await AdressesAsync(geste, liste, ligne, ct);
                if (cible is { } existante)
                {
                    if (ligne.Colonnes.Count == 0) continue;
                    if (surLInscription && ligne.Id is null) foreach (var (nom, valeur) in liste.Defauts) ligne.Colonnes.TryAdd(nom, valeur);
                    if (liste.Table != liste.Ecrite) { await PersonnesRcs.ChangerRoleAsync(geste, liste.Table, existante, ligne.Colonnes, ct); continue; }
                    var noms = ligne.Colonnes.Keys.ToArray();
                    await geste.EcrireAsync($"UPDATE {liste.Table} SET {string.Join(", ", noms.Select((n, i) => $"{n} = @p{i}"))} WHERE Id = @id", ct,
                        [.. noms.Select((n, i) => new SqlParameter($"@p{i}", ligne.Colonnes[n] ?? DBNull.Value)), new SqlParameter("@id", existante)]);
                    continue;
                }
                if (await AjouterAsync(geste, liste, ligne, idInscription, travail, ct) is { } refus) return refus;
            }
            if (liste.Renumerote)
                await geste.EcrireAsync($"""
                    UPDATE {liste.Ecrite} SET Ordre = r.Rang FROM {liste.Ecrite} AS x
                    JOIN (SELECT Id AS Cle, ROW_NUMBER() OVER (ORDER BY Ordre, Id) AS Rang FROM {liste.Ecrite} WHERE {liste.Filtre}) AS r ON r.Cle = x.Id
                    WHERE ISNULL(x.Ordre, 0) <> r.Rang
                    """, ct, new SqlParameter("@i", idInscription));
        }
        return null;
    }

    /// <summary>Les adresses d'une ligne : une adresse changée est écrite neuve, et sa clé mise dans la ligne.</summary>
    private static async Task AdressesAsync(GesteEnCours geste, Liste liste, LigneChangee ligne, CancellationToken ct)
    {
        foreach (var cle in liste.Colonnes.Where(c => c.Nature == Nature.Voie).Select(c => c.Nom))
        {
            if (!liste.Colonnes.Any(c => c.Nom == cle && ligne.Cellules.ContainsKey(c.Titre))) continue;
            string Lue(Nature nature) => ligne.Cellules.GetValueOrDefault("=" + liste.Colonnes.First(c => c.Nom == cle && c.Nature == nature).Titre, "");
            var a = new FacturationV2.AdresseSaisie(Lue(Nature.Voie), Lue(Nature.CodePostal), Lue(Nature.Ville));
            ligne.Colonnes[cle] = (a.NomVoie + a.CodePostal + a.Localite).Length == 0 ? null : await FacturationV2.InsererAdresseAsync(geste, a, ct);
        }
    }

    private static async Task<string?> AjouterAsync(GesteEnCours geste, Liste liste, LigneChangee ligne, int idInscription, DateTime travail, CancellationToken ct)
    {
        if (ligne.Dossier is { } dossier)
        {
            await EcrivainInscriptionsEndettement.EcrireDebiteurAsync(geste, idInscription, await SuivantAsync(geste, liste, idInscription, ct), dossier, ct);
            return null;
        }
        var valeurs = liste.Defauts.ToDictionary(d => d.Colonne, d => (object?)d.Valeur);
        foreach (var (nom, valeur) in ligne.Colonnes) valeurs[nom] = valeur;
        valeurs[liste.Lien] = idInscription;
        if (liste.Ordonnee) valeurs["Ordre"] = await SuivantAsync(geste, liste, idInscription, ct);
        if (liste.Selon is { } selon) valeurs[selon.Colonne] = selon.Valeur;
        if (liste == Parts)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) Id FROM rcs.BienGreve WHERE IdSurete = @i ORDER BY Ordre, Id", ct, new SqlParameter("@i", idInscription));
            if (!await r.ReadAsync(ct)) return "Des parts nanties se rattachent à un bien : ajoutez d'abord le bien concerné.";
            valeurs[liste.Lien] = r.GetInt32(0);
        }
        if (liste == Mentions)
        {
            // Une mention neuve prend la date de travail et un numéro de registre « EAR » de son année (Inscription.cs:1838-1843) ; AssurerFormalitesAsync la passe au registre.
            var date = valeurs.GetValueOrDefault("DateEffet") as DateTime? ?? travail;
            var (registre, refus) = await CreationV2.NumeroAsync(geste, EcrivainMentionsEnMarge.SerieRegistre, date.Year, ct);
            if (registre is null) return refus;
            (valeurs["DateEffet"], valeurs["NumeroRegistre"]) = (date, registre);
        }
        if (liste == Commentaires)
        {
            await using var r = await geste.LireAsync("SELECT DateInscription FROM rcs.Surete WHERE Id = @i", ct, new SqlParameter("@i", idInscription));
            valeurs["EcriteLe"] = await r.ReadAsync(ct) ? r.GetDateTime(0) : travail;
        }
        if (liste.Table != liste.Ecrite) await PersonnesRcs.AjouterRoleAsync(geste, liste.Table, valeurs, ct);
        else await geste.InsererAsync(liste.Table, "Id", valeurs, ct);
        return null;
    }

    private static Task<int> SuivantAsync(GesteEnCours geste, Liste liste, int idInscription, CancellationToken ct) => SuretesRcs.SuivantAsync(geste, liste.Ecrite, liste.Filtre, idInscription, ct);

    private static async Task SupprimerAsync(GesteEnCours geste, Liste liste, int id, CancellationToken ct)
    {
        if (liste == Mentions) { await SuretesRcs.RetirerFormaliteAsync(geste, id, ct); return; }
        if (liste.Presence is not null)
        {
            // Les clauses du warrant sont sur la ligne de l'inscription : elles se vident.
            await geste.EcrireAsync($"UPDATE {liste.Table} SET {string.Join(", ", liste.Colonnes.Select(c => $"{c.Nom} = {(c.Nature == Nature.Case && c.Nom != liste.Presence ? "0" : "NULL")}"))} WHERE Id = @id", ct,
                new SqlParameter("@id", id));
            return;
        }
        if (liste == Biens) await geste.EcrireAsync("DELETE FROM rcs.PartsNanties WHERE IdBienGreve = @id", ct, new SqlParameter("@id", id));
        if (liste == Debiteurs) await geste.EcrireAsync("UPDATE rcs.CommandeEtatSurete SET IdPartieSurete = NULL WHERE IdPartieSurete = @id", ct, new SqlParameter("@id", id));
        await geste.EcrireAsync($"DELETE FROM {liste.Ecrite} WHERE Id = @id", ct, new SqlParameter("@id", id));
    }

    /// <summary>
    /// Chaque mention de l'inscription, puis l'inscription, passe au REGISTRE : RIG v2 crée à l'enregistrement la formalité qui manque (OPEGS_MENTION_MARGINALE.cs:163-168, OPEG_INSCRIPTION), à la date de
    /// travail et sous le registre de ce qu'elle couvre. Mesuré sur le renouvellement 6671600 : 226282 à 226285 les mentions, 226286 l'inscription.
    /// </summary>
    internal static async Task AssurerFormalitesAsync(GesteEnCours geste, int idInscription, DateTime travail, CancellationToken ct)
    {
        await geste.EcrireAsync($"UPDATE rcs.FormaliteSurete SET DateFormalite = @d WHERE IdSurete = @i AND Nature = N'{SuretesRcs.Mention}' AND DateFormalite IS NULL", ct,
            new SqlParameter("@d", travail.Date), new SqlParameter("@i", idInscription));
        string? registre;
        await using (var r = await geste.LireAsync($"""
            SELECT s.NumeroRegistre FROM rcs.Surete AS s WHERE s.Id = @i AND NOT EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS f WHERE f.IdSurete = s.Id AND {SuretesRcs.PasseInscription("f")})
            """, ct, new SqlParameter("@i", idInscription)))
        {
            if (!await r.ReadAsync(ct)) return;
            registre = r.IsDBNull(0) ? null : r.GetString(0);
        }
        await SuretesRcs.AjouterFormaliteAsync(geste, idInscription, SuretesRcs.Inscription, travail, registre, ct);
    }

    /// <summary>Copie les lignes de <paramref name="table"/> que <paramref name="filtre"/> garde, avec <paramref name="changees"/> par-dessus ; rend l'identifiant de chaque copie. Une copie ne vient pas
    /// de RIG v2 : elle n'a pas l'ancien numéro de sa source.</summary>
    internal static async Task<List<(int Ancienne, int Copie)>> CopierAsync(GesteEnCours geste, string table, string filtre, int id, Dictionary<string, object?> changees, CancellationToken ct)
    {
        var lignes = new List<(int Id, Dictionary<string, object?> Valeurs)>();
        await using (var r = await geste.LireAsync($"SELECT * FROM {table} WHERE {filtre} ORDER BY Id", ct, new SqlParameter("@i", id)))
            while (await r.ReadAsync(ct))
            {
                var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < r.FieldCount; i++) if (r.GetName(i) is not ("Id" or "IdV2" or "TableV2") && !r.IsDBNull(i)) valeurs[r.GetName(i)] = r.GetValue(i);
                foreach (var (nom, valeur) in changees) valeurs[nom] = valeur;
                lignes.Add(((int)r["Id"], valeurs));
            }
        var copies = new List<(int, int)>();
        foreach (var (ancienne, valeurs) in lignes) copies.Add((ancienne, await geste.InsererAsync(table, "Id", valeurs, ct)));
        return copies;
    }
}
