using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// UN DEPOT DU REGISTRE A CORRIGER : XDAS (un depot d'actes, PROC_XDAS) et XDCA (un depot de comptes, PROC_XDCA), les deux processus VB6 de RIG v2 (MODELE_PROCESSUS 1503 et 1506 de
/// RIG_DEV). Quelle colonne porte chaque champ : une seule table pour la fiche (LecteurCorrectionDepot), l'ecriture (EcrivainCorrectionDepot) et le rejeu
/// (Outils/Repetition/RejouerCorrectionDepot.cs). Les genres, les grilles et les formes sont ceux de la correction d'une formalite (FormaliteCorrigeeV2). Lot 4 du plan-30d57fd7, 28/12/2026.
///
/// SOURCE (ADAPTATEUR_ETAPE, _OPERATION, _ULT de RIG_DEV) : XDAS = XEVRCS, XRDAS, XACT, XRACT_NS/_S ; XDCA = XRDCA, XREXE, XRACT_DCA.
/// L'ecran s'ouvre par le DEPOT et non par sa demande : onze XDAS depuis 2025 corrigent un depot ancien dont la demande n'existe plus.
/// NON REPRIS : l'etat d'une piece, l'etat VAX, « numerise », l'historique des confidentialites -- la V3 n'a pas ces colonnes (Serveur/Import/ReglesRegistre.cs les ecarte, avec leur
/// raison) ; qui a change une confidentialite, quand, et l'ancienne valeur sont dans le journal du geste.
/// </summary>
internal static class DepotCorrigeV2
{
    internal const string SectionAction = "Arrivée", SectionDepot = "Dépôt", SectionExercice = "Exercice", SectionChiffres = "Chiffres des comptes", SectionActes = "Actes", SectionImpressions = "Éditions";
    internal const string ListeActes = "Actes déposés", NonTransmis = "Non transmis à l'INPI", DateDepot = "Date du dépôt", Cloture = "Date de clôture", LimiteAssemblee = "Date limite d'assemblée",
        LimiteDepot = "Date limite de dépôt", Monnaie = "Monnaie", ComptesConfidentiels = "Comptes confidentiels", ResultatConfidentiel = "Résultat confidentiel", Simplifiee = "Présentation simplifiée", Differer = "Différer l'impression";
    /// <summary>La file des documents que l'agent differe (LGEDT_NOM_FILE_DIFFEREE : 8 corrections de comptes depuis 2025, tous leurs documents).</summary>
    internal const string FileDifferee = "Impression différée";
    internal const string TExercice = "rcs.Exercice";

    /// <summary>Un document de la file des editions, dans l'ordre de RIG v2 ; <paramref name="Imprime"/> : ce que RIG v2 coche d'office le plus souvent (RIG_DEV, 661 corrections depuis 2025) ;
    /// <paramref name="Destinataire"/> : la regle du destinataire (LGEDT_REGLE_DESTINATAIRE), « INTERN1 » pour les deux feuilles du greffe des 484 XDAS.</summary>
    internal sealed record Edition(string Champ, string Modele, short Rang, bool SansBlanc, bool Imprime, string? Destinataire = null);

    /// <summary>L'une des deux corrections.</summary>
    internal sealed record Variante(string Procedure, string Processus, string Ecran, string Categorie, bool Comptes, Champ[] Champs, Edition[] Editions);

    private static readonly Champ[] _depot =
    [
        new(SectionDepot, "N° de dépôt", TDepot, "NumeroDepot") { Lecture = true }, new(SectionDepot, DateDepot, TDepot, "DateDepot", Genre.Date) { Requis = true },
        new(SectionDepot, "Catégorie de dépôt", TDepot, "CategorieDepot") { Lecture = true },
    ];

    internal static readonly Variante Actes = new("PROC_XDAS", "XDAS", "Correction d'un dépôt d'actes", "A", false,
        [.. _depot, new(SectionDepot, "Dépôt gratuit à l'INPI", TDepot, "EstGratuit", Genre.Case), new(SectionDepot, NonTransmis, TDepot, "EstEnvoyeInpi", Genre.Case),
         new(SectionDepot, "Saisie simplifiée", TDepot, "EstSaisieSimplifiee", Genre.Case)],
        // TT_CERTDAS : un depot de beneficiaires (BEN, BENM, BENH) a son certificat a lui, CDAS_3 au lieu de CDAS_1.
        [new("Imprimer le certificat de dépôt", "CDAS_1_IMP", 1, true, true), new("Imprimer l'extrait Kbis", "KBISXML_1_PDF", 1, true, false),
         new("Imprimer le bordereau de numérisation", "CDAS_2_IMP", 3, false, false, "INTERN1"), new("Imprimer la page de publicité", "PUDAS_1_IMP", 4, false, false, "INTERN1")]);

    internal static readonly Variante Comptes = new("PROC_XDCA", "XDCA", "Correction d'un dépôt de comptes", "B", true,
        [new(SectionAction, "Date d'arrivée", TAction, "DateArrivee", Genre.Date) { Requis = true }, .. _depot,
         new(SectionDepot, ComptesConfidentiels, TDepot, "EstConfidentiel", Genre.Case), new(SectionDepot, ResultatConfidentiel, TDepot, "EstResultatConfidentiel", Genre.Case),
         new(SectionDepot, Simplifiee, TDepot, "EstPresentationSimplifiee", Genre.Case),
         new(SectionExercice, Cloture, TExercice, "DateCloture", Genre.Date) { Requis = true }, new(SectionExercice, LimiteAssemblee, TExercice, "DateLimiteAssemblee", Genre.Date),
         new(SectionExercice, LimiteDepot, TExercice, "DateLimiteDepot", Genre.Date), new(SectionExercice, "Type d'exercice", TExercice, "TypeExercice", Liste: "TYPE_EXERCICE") { Requis = true },
         new(SectionExercice, "Dérogation à la clôture", TExercice, "EstClotureDerogatoire", Genre.Case), new(SectionExercice, "Comptes non approuvés", TExercice, "EstNonApprouve", Genre.Case),
         new(SectionExercice, "Assemblée prorogée", TExercice, "EstAssembleeProrogee", Genre.Case),
         new(SectionChiffres, Monnaie, TExercice, "Monnaie", Liste: "MONNAIE"), new(SectionChiffres, "Total de l'actif", TExercice, "TotalActif", Genre.Montant),
         new(SectionChiffres, "Chiffre d'affaires", TExercice, "ChiffreAffaires", Genre.Montant), new(SectionChiffres, "Résultat net", TExercice, "Resultat", Genre.Montant),
         new(SectionChiffres, "Capital social", TExercice, "CapitalSocial", Genre.Montant), new(SectionChiffres, "Capitaux propres", TExercice, "CapitauxPropres", Genre.Montant),
         new(SectionChiffres, "Autres fonds propres", TExercice, "AutresFondsPropres", Genre.Montant), new(SectionChiffres, "Salariés", TExercice, "NombreSalaries", Genre.Entier),
         new(SectionChiffres, "Durée du bilan en mois", TExercice, "DureeBilan", Genre.Entier)],
        [new("Imprimer le certificat de dépôt", "CDCA_1_IMP", 1, true, true), new("Imprimer l'extrait Kbis", "KBISXML_1_PDF", 1, true, true),
         new("Imprimer le bordereau de numérisation", "CDCA_2_IMP", 2, false, true), new("Imprimer le second bordereau", "CDCA_3_IMP", 3, false, true),
         new("Imprimer la page de publicité", "PUDCA_1_IMP", 4, false, true)]);

    /// <summary>Les actes du depot (XRACT) ; commandable d'office (1CC01, defaut 1).</summary>
    internal static readonly Colonne[] ColonnesActes =
        [new("Ordre", "Ordre"), new("Pièce", "TypeActe", Liste: "ABREGE_PIECE", Requis: true), new("Date de l'acte", "DateActe", Genre.Date), new("Description", "Description"),
         new("Nombre d'exemplaires", "Nombre", Genre.Entier), new("Forme de la pièce", "FormePiece", Liste: "FORME_PIECE"), new("Nature de l'acte", "NatureActe", Liste: "NATURE_ACTE"),
         new("Pages", "NombrePages", Genre.Entier), new("Commandable (oui ou non)", "EstCommandable", Genre.Case, Defaut: "oui")];

    internal const string PieceBilan = "BILA";

    /// <summary>Les pieces que chaque case d'un depot de comptes ajoute ou retire (ULT_XDCACONF01.cs) : un resultat confidentiel porte aussi la declaration de confidentialite.</summary>
    internal static IEnumerable<(string Piece, bool Voulue)> PiecesDesCases(bool comptes, bool resultat, bool simplifiee)
        => [("CONFI", comptes || resultat), ("RESUL", resultat), ("BILAS", simplifiee), ("SIMPL", simplifiee)];

    /// <summary>Un etat INPI au-dela de « a envoyer » : la piece est partie (ULT_K1_SUPPACT.cls, ULT_R0ENVINPI.cls).</summary>
    internal static bool Partie(object? etat) => Convert.ToString(etat, CultureInfo.InvariantCulture)?.Trim() is not (null or "" or "0" or "1");

    internal sealed class Lu
    {
        public required int Id { get; init; }
        public required Dictionary<string, Dictionary<string, object?>> Tables { get; init; }
        public required List<Dictionary<string, object?>> Evenements { get; init; }
        public required List<Dictionary<string, object?>> Pieces { get; init; }
        /// <summary>La demande qui a depose ; null pour un depot ancien.</summary>
        public int? IdDemande { get; init; }
        public string Formalite { get; init; } = "";
        public string Gestion { get; init; } = "";
        public string Designation { get; init; } = "";
        public string CentreFormalites { get; init; } = "";

        public object? Valeur(string table, string colonne) => Tables.TryGetValue(table, out var ligne) ? ligne.GetValueOrDefault(colonne) : null;
        public string Texte(string table, string colonne) => Convert.ToString(Valeur(table, colonne), CultureInfo.InvariantCulture)?.Trim() ?? "";
        public int Cle(string table) => Convert.ToInt32(Valeur(table, "Id"), CultureInfo.InvariantCulture);
        public string Numero => Texte(TDepot, "NumeroDepot");
    }

    /// <summary>Le depot <paramref name="id"/>, verrouille dans la transaction d'un geste ; null s'il n'existe pas, n'a pas d'action, ou n'est pas de la categorie de cet ecran.</summary>
    internal static async Task<Lu?> LireAsync(SqlConnection cn, SqlTransaction? tx, Variante v, int id, CancellationToken ct)
    {
        var verrou = tx is null ? "" : " WITH (UPDLOCK)";
        async Task<List<Dictionary<string, object?>>> Lignes(string sql, object? cle)
        {
            LectureV2.ExigerLecture(sql);
            await using var cmd = new SqlCommand(sql, cn, tx);
            cmd.Parameters.AddWithValue("@id", cle ?? DBNull.Value);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var lues = new List<Dictionary<string, object?>>();
            while (await r.ReadAsync(ct))
                lues.Add(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i), StringComparer.OrdinalIgnoreCase));
            return lues;
        }
        if ((await Lignes($"SELECT * FROM rcs.Depot{verrou} WHERE Id = @id", id)).SingleOrDefault() is not { } depot || (depot["CategorieDepot"] as string)?.Trim() != v.Categorie) return null;
        if ((await Lignes($"SELECT TOP (1) * FROM rcs.Action{verrou} WHERE IdDepot = @id ORDER BY Id", id)).SingleOrDefault() is not { } action) return null;
        var tables = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal) { [TDepot] = depot, [TAction] = action };
        if (v.Comptes && depot["IdExercice"] is { } exercice && (await Lignes($"SELECT * FROM rcs.Exercice{verrou} WHERE Id = @id", exercice)).SingleOrDefault() is { } e) tables[TExercice] = e;
        var autour = (await Lignes("""
            SELECT s.NumeroGestion, n.Denomination, n.Patronyme, n.Prenom, i.NumeroChrono, c.CentreFormalites,
                   (SELECT TOP (1) d.Id FROM rcs.DemandeLiee AS d WHERE d.IdAction = a.Id AND d.CodeFonction NOT IN ('XDAS', 'XDCA', 'XDPR', 'XACTION') ORDER BY d.Id) AS IdDemande
            FROM rcs.Action AS a LEFT JOIN rcs.Dossier AS s ON s.Id = a.IdDossier LEFT JOIN rcs.Identite AS n ON n.Id = s.IdIdentite
            LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre LEFT JOIN rcs.PassageCfe AS c ON c.Id = a.IdPassageCfe WHERE a.Id = @id
            """, action["Id"])).Single();
        string A(string c) => (autour[c] as string)?.Trim() ?? "";
        return new Lu
        {
            Id = id, Tables = tables, IdDemande = autour["IdDemande"] as int?, Formalite = A("NumeroChrono"), Gestion = A("NumeroGestion"), CentreFormalites = A("CentreFormalites"),
            Designation = A("Patronyme").Length > 0 ? $"{A("Patronyme")} {A("Prenom")}".Trim() : A("Denomination"),
            Evenements = v.Comptes ? [] : await Lignes("SELECT * FROM rcs.EvenementRegistre WHERE IdAction = @id ORDER BY Ordre, Id", action["Id"]),
            Pieces = await Lignes("SELECT * FROM rcs.ActeDepose WHERE IdDepot = @id ORDER BY Ordre, Id", id),
        };
    }
}
