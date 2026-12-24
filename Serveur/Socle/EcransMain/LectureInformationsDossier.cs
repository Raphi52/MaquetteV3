using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Informations du dossier » : TOUTES les lignes rattachées à un dossier RCS dans les 31 tables de la fiche (Metier/InformationsDossier.cs).
/// LECTURE SEULE (LectureV2). Dans la base V3 : DOSSIER_RCS = rcs.Dossier, sous ses noms de RIG v2 (ModeleNeuf) ; les adresses,
/// rcs.Adresse (LectureDossier.AdressesAsync) ; les autres tables, v2.* telles quelles.
///
/// CE QUI RATTACHE UNE TABLE AU DOSSIER (ancien RIG ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier). La liste entière est celle
/// de la purge d'un dossier, une requête par table (D:\RigApplication\Source\Migration Infogreffe Informatique\DedalTools\DossierRCS.cs:70-166),
/// confirmée par les clés étrangères de RIG_DEV (sys.foreign_keys, 17/12/2026) :
///   - par DSSRC_ID_DSRCS : INSCRIT_PM, INSCRIT_PP, ETABLISSEMENT, DIRIGEANT, MENTION_OBSERVATION, EXERCICE, HORS_RESSORT, AFFECTATION_PATRIMOINE,
///     BENEFICIAIRE_EFFECTIF, NOTE_DOSSIER_RCS, CONTRAT_APPUI (_Dossier\DossierRCS.cs:688-1953) ;
///   - l'ACTIVITE : celle du dossier (:847), celles de ses établissements (ETBLS_ID_ACTVT) et de leurs branches (BRACT_ID_ACTVT) ;
///   - par l'établissement : BRANCHE_ACTIVITE (Etablissement\Etablissement.cs:267) ; LOI_1956 (:322) et MUTATION_FONDS (:295), aussi par la branche
///     (Etablissement\BrancheActivite.cs:106,133) ; ACTIVITE_CONDITIONS_EXERCICE par l'un ou l'autre ;
///   - par le dirigeant : DIRIGEANT_PP, DIRIGEANT_PM (DossierRCS.cs:1234-1237) et, par celui-ci, REPRESENTANT_PM (Dirigeant\DirigeantPM.cs:59) ;
///   - par l'inscrit : CAPITAL (InscritPM.cs:176), INSAISISSABILITE (InscritPP.cs:384), SITUATION_MATRIMO (:251, et celle d'un dirigeant par
///     DRGPP_ID_MTRMN), TNS (de l'inscrit ou d'un dirigeant) et, par lui, TNS_BENEFICIAIRE ;
///   - ENTOURAGE : de la société, d'un établissement, d'une branche, d'une mutation ou d'un acte de la loi de 1956 ;
///   - par la mention : OBSERVATION_RCS, OFFICE_PC, OFFICE_AUTRE, MENTION_SPECIAL (Mention\MentionObservation.cs:199) ;
///   - par le bénéficiaire : BEN_EFFEC_MODAL_CTRL (DossierRCS.cs:1950-1954).
/// RIG v2 n'imprime que les lignes vivantes ; la fiche les montre TOUTES, une ligne supprimée le dit dans son nom. Seule exception, celle de
/// RigMetier : une mutation de fonds au prix de -1 n'en est pas une (Etablissement.cs:295).
///
/// UNE VALEUR CODÉE se lit dans la table de référence qui porte le NOM de sa colonne, sans « _2 » ni « _3 » : c'est la règle des écrans de
/// RIG v2 (ULT_3CDD.cls:155-164, « à partir de l'attribut de cette ult, qui correspond à une table de référence ») ; son libellé d'écran est celui
/// que lisent déjà les autres lectures de la V3. Sans table ou sans ligne : le code tel quel. Une table de codes du domaine des référentiels
/// (CIVILITE, PAYS, CODE_GREFFE...) se lit dans sa table neuve (ref.*, lot 4 du plan-ed72ac5b : Code et Libelle), les autres dans v2.*.
///
/// Chaque table v2.* est parcourue UNE fois : la base V3 n'y a que les clés primaires.
/// </summary>
public static partial class LectureInformationsDossier
{
    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Une ligne lue : ses colonnes, sans le préfixe de leur table.</summary>
    internal sealed record Ligne(int Id, Dictionary<string, object?> Colonnes)
    {
        public int? Cle(string colonne) => Colonnes.GetValueOrDefault(colonne) is { } v ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
        public string Texte(string colonne) => (Colonnes.GetValueOrDefault(colonne) as string)?.Trim() ?? "";
        public bool Vrai(string colonne) => Colonnes.GetValueOrDefault(colonne) is true;
        public DateTime? Date(string colonne) => Colonnes.GetValueOrDefault(colonne) as DateTime?;

        /// <summary>Le premier de ces textes qui n'est pas vide.</summary>
        public string Premier(params string[] colonnes) => colonnes.Select(Texte).FirstOrDefault(t => t.Length > 0) ?? "";
    }

    /// <summary>Une table de la fiche : ses lignes dans l'ordre de l'écran, et le nom de chacune une fois les codes traduits.</summary>
    internal sealed record Bloc(string Table, IEnumerable<Ligne> Lignes, Func<Ligne, string> Nom);

    /// <summary>Une table de codes : son nom V2 (celui de la colonne qui porte le code), la table SQL qui la porte (ref.Civilite, [v2].[X]),
    /// et ses colonnes du code et du libellé d'écran.</summary>
    internal sealed record TableDeReference(string Table, string Source, string Valeur, string Libelle);

    /// <summary>Les informations du dossier <paramref name="numero"/> (blancs retirés) ; null si la base n'a pas ce numéro. Le même dossier que
    /// LectureDossier.LireAsync : le plus récent, si deux portent le numéro.</summary>
    public static async Task<InformationsDossierLues?> LireAsync(SqlConnection baseGreffe, string numero, CancellationToken ct)
        => await LireAsync(baseGreffe, numero, null, null, ct);

    // L'écriture réutilise exactement les mêmes rattachements, y compris les liens indirects et les noms V3.
    internal static async Task<InformationsDossierLues?> LireAsync(SqlConnection baseGreffe, string numero, SqlTransaction? tx,
                                                                 SourceCorrection? source, CancellationToken ct)
    {
        if (await DossierAsync(baseGreffe, numero, tx, source, ct) is not { } dossier) return null;
        var schema = await SchemaAsync(baseGreffe, tx, ct);
        source?.Initialiser(dossier.Texte("TYPE_RCS"), schema.References);

        // Les lignes de v2.<table> dont une de ces colonnes est dans ces cles ; aucune cle : aucune ligne, sans parcourir la table.
        async Task<List<Ligne>> Lire(string table, string prefixe, string cle, params (string Colonne, IEnumerable<int?> Cles)[] liens)
        {
            var conditions = liens.Select(l => (l.Colonne, Cles: l.Cles.OfType<int>().Distinct().ToArray())).Where(l => l.Cles.Length > 0)
                                  .Select(l => $"x.{prefixe}_{l.Colonne} IN ({string.Join(", ", l.Cles)})").ToArray();
            if (conditions.Length == 0 || !(ModeleNeuf.Porte(table) || schema.Tables.Contains(table))) return [];
            // Une table passée au modèle neuf : sa table neuve, sous les noms de RIG v2 que la fiche emploie (sa carte : ModeleNeuf).
            if (ModeleNeuf.DeV2(table) is { } neuve)
                return await LireNeuveAsync(neuve, $"SELECT {neuve.ColonnesSousNomsV2("x")} FROM {neuve.Cible} AS x WHERE {string.Join(" OR ",
                    liens.Select(l => (V3: neuve.ColonneV3($"{prefixe}_{l.Colonne}")!, Cles: l.Cles.OfType<int>().Distinct().ToArray())).Where(l => l.Cles.Length > 0)
                         .Select(l => $"x.{l.V3} IN ({string.Join(", ", l.Cles)}) AND {neuve.FiltreSur("x")}"))}", table, prefixe + "_" + cle, neuve.NomsCorrigeables);
            await using var r = await LectureV2.LireAsync(baseGreffe, tx, $"SELECT x.* FROM v2.{table} AS x WHERE {string.Join(" OR ", conditions)}", ct);
            if (source is not null && r.HasRows) source.Decrire(table, prefixe + "_" + cle, r.GetColumnSchema());
            var lues = new List<Ligne>();
            while (await r.ReadAsync(ct)) lues.Add(LigneDe(r, prefixe + "_" + cle));
            return lues;
        }
        async Task<List<Ligne>> LireNeuveAsync(CarteTable neuve, string sql, string table, string cle, Dictionary<string, string> noms)
        {
            await using var r = await LectureV2.LireAsync(baseGreffe, tx, sql, ct);
            if (source is not null && r.HasRows) source.Decrire(table, neuve.ColonneV3(neuve.CleV2) ?? "Id", r.GetColumnSchema(), neuve.Cible, noms);
            var lues = new List<Ligne>();
            while (await r.ReadAsync(ct)) lues.Add(LigneDe(r, cle));
            return lues;
        }
        // Le texte d'une mention, et sa date de jugement : trois tables de RIG v2 (OBSERVATION_RCS, OFFICE_*, MENTION_SPECIAL), des colonnes de rcs.Mention.
        Task<List<Ligne>> DeLaMention(string table, string prefixe, string cle, params (string V2, string V3)[] colonnes)
            => LireNeuveAsync(ModeleNeuf.DeV2("MENTION_OBSERVATION")!, $"SELECT x.Id AS {prefixe}_{cle}, {string.Join(", ", colonnes.Select(c => $"x.{c.V3} AS {prefixe}_{c.V2}"))} FROM rcs.Mention AS x " +
                $"WHERE x.IdDossier = {dossier.Id.ToString(CultureInfo.InvariantCulture)} AND ({string.Join(" OR ", colonnes.Select(c => $"x.{c.V3} IS NOT NULL"))})", table, $"{prefixe}_{cle}",
                colonnes.ToDictionary(c => $"{prefixe}_{c.V2}", c => c.V3));
        int?[] duDossier = [dossier.Id];
        static IEnumerable<int?> Ids(IEnumerable<Ligne> lignes) => lignes.Select(l => (int?)l.Id);
        static IEnumerable<int?> Cles(IEnumerable<Ligne> lignes, string colonne) => lignes.Select(l => l.Cle(colonne));

        var morales = await Lire("INSCRIT_PM", "INSPM", "ID_INSPM", ("ID_DSRCS", duDossier));
        var physiques = await Lire("INSCRIT_PP", "INSPP", "ID_INSPP", ("ID_DSRCS", duDossier));
        // Les lignes vivantes d'abord, le siege en tete (DossierRCS.cs:1060-1062), puis le numero d'ordre.
        var etablissements = (await Lire("ETABLISSEMENT", "ETBLS", "ID_ETBLS", ("ID_DSRCS", duDossier)))
            .OrderBy(e => e.Vrai("SUPPRIME")).ThenBy(e => e.Texte("TYPE_ADRESSE") switch { "SPM" or "ASM" or "HRM" or "AHRM" => 1, "EC" or "AEC" or "APS" or "AAPS" => 3, _ => 2 })
            .ThenBy(e => e.Cle("NUM_ORDRE")).ThenBy(e => e.Id).ToList();
        var dirigeants = ParOrdre(await Lire("DIRIGEANT", "DRGNT", "ID_DRGNT", ("ID_DSRCS", duDossier)));
        var mentions = ParOrdre(await Lire("MENTION_OBSERVATION", "MNTOB", "ID_MNOBS", ("ID_DSRCS", duDossier)));
        var beneficiaires = ParOrdre(await Lire("BENEFICIAIRE_EFFECTIF", "BENEF", "ID_BENEF", ("ID_DSRCS", duDossier)));
        var dirigeantsPp = Suivant(dirigeants, await Lire("DIRIGEANT_PP", "DRGPP", "ID_DRGPP", ("ID_DRGNT", Ids(dirigeants))), "ID_DRGNT");
        var dirigeantsPm = Suivant(dirigeants, await Lire("DIRIGEANT_PM", "DRGPM", "ID_DRGPM", ("ID_DRGNT", Ids(dirigeants))), "ID_DRGNT");
        var representants = Suivant(dirigeantsPm, ParOrdre(await Lire("REPRESENTANT_PM", "RPPM", "ID_RPPM", ("ID_DRGPM", Ids(dirigeantsPm)))), "ID_DRGPM");
        var branches = Suivant(etablissements, ParOrdre(await Lire("BRANCHE_ACTIVITE", "BRACT", "ID_ANACT", ("ID_ETBLS", Ids(etablissements)))), "ID_ETBLS");
        var activites = (await Lire("ACTIVITE", "ACTVT", "ID_ACTVT", ("ID_DSRCS", duDossier), ("ID_ACTVT", Cles(etablissements, "ID_ACTVT").Concat(Cles(branches, "ID_ACTVT")))))
            .OrderBy(a => a.Cle("ID_DSRCS") == dossier.Id ? 0 : 1).ThenBy(a => a.Id).ToList();
        var conditions = await Lire("ACTIVITE_CONDITIONS_EXERCICE", "ACTCE", "ID_ACTCE", ("ID_ETBLS", Ids(etablissements)), ("ID_ANACT", Ids(branches)));
        var locations = await Lire("LOI_1956", "LOI56", "ID_LOI56", ("ID_LOI56", Cles(etablissements, "ID_LOI56")), ("ID_ANACT", Ids(branches)));
        var mutations = (await Lire("MUTATION_FONDS", "MTFND", "ID_MTFND", ("ID_MTFND", Cles(etablissements, "ID_MTFND")), ("ID_ANACT", Ids(branches))))
            .Where(m => m.Colonnes.GetValueOrDefault("MONTANT") is not -1m).ToList();
        // Celui de la societe, d'un etablissement ou d'une branche ; sinon, celui que nomme l'origine d'un fonds de la fiche.
        var duFonds = Cles(locations, "ID_ENTRG").Concat(Cles(mutations, "ID_ENTRG")).ToHashSet();
        var entourage = ParOrdre(await Lire("ENTOURAGE", "ENTRG", "ID_ENTRG", ("ID_INSPM", duDossier)))
            .Where(e => e.Cle("ID_INSPM") is not null || e.Cle("ID_ETBLS") is not null || e.Cle("ID_ANACT") is not null || duFonds.Contains(e.Id)).ToList();
        var situations = await Lire("SITUATION_MATRIMO", "MTRMN", "ID_MTRMN", ("ID_INSPP", duDossier), ("ID_MTRMN", Cles(dirigeantsPp, "ID_MTRMN")));
        var tns = await Lire("TNS", "TNS", "ID_TNS", ("ID_INSPP", Ids(physiques)), ("ID_DRGPP", Cles(dirigeantsPp, "ID_LIGNE_V2")));

        var textes = new Textes(schema.References);
        // Qui est qui : le nom d'une ligne nomme souvent celle dont elle depend.
        string Dirigeant(int? id) => Personne(dirigeantsPp.FirstOrDefault(p => p.Cle("ID_DRGNT") == id)) is { Length: > 0 } nom ? nom
            : Personne(dirigeantsPm.FirstOrDefault(p => p.Cle("ID_DRGNT") == id));
        string Etablissement(int? id) => etablissements.FirstOrDefault(e => e.Id == id) is { } e
            ? Joindre(textes.Lu(e, "TYPE_ADRESSE"), e.Premier("ENSEIGNE", "NOM_COMMERCIAL") is { Length: > 0 } enseigne ? enseigne : textes.Lu(e, "ID_ADRBS")) : "";
        string DeLaBranche(int? id) => Etablissement(branches.FirstOrDefault(b => b.Id == id)?.Cle("ID_ETBLS"));
        string Mention(Ligne? m) => m is null ? "" : Joindre(("Mention " + m.Texte("NUM_MENTION")).TrimEnd(), DuJour(m.Date("DATE_MENTION")));
        string DuTns(Ligne? t) => t is null ? "" : t.Cle("ID_DRGPP") is { } pp ? Personne(dirigeantsPp.FirstOrDefault(p => p.Cle("ID_LIGNE_V2") == pp)) : Personne(physiques.FirstOrDefault(p => p.Id == t.Cle("ID_INSPP")));
        string ParMention(Ligne l) => Mention(mentions.FirstOrDefault(m => m.Id == l.Id));

        Bloc[] blocs =
        [
            new("DOSSIER_RCS", [dossier], _ => ""),
            new("NOTE_DOSSIER_RCS", ParOrdre(await Lire("NOTE_DOSSIER_RCS", "NDSRC", "ID_NDSRC_", ("ID_DSRCS", duDossier))), _ => "Note"),
            new("MENTION_OBSERVATION", mentions, m => Joindre(Mention(m), textes.Lu(m, "CODE_MENTION"))),
            new("OBSERVATION_RCS", Suivant(mentions, await DeLaMention("OBSERVATION_RCS", "OBSRC", "ID_OBSRC", ("TEXTE_MENTION", "Texte")), parent: "ID_MNOBS"), ParMention),
            new("MENTION_SPECIAL", Suivant(mentions, await DeLaMention("MENTION_SPECIAL", "MNTSP", "ID_MNTSP", ("JUGEMENT_EN_DATE_DU", "DateJugement"), ("DUREE_INTERDICTION", "DureeInterdiction")), parent: "ID_MNOBS"), ParMention),
            new("CONTRAT_APPUI", await Lire("CONTRAT_APPUI", "COAPP", "ID_COAPP", ("ID_DSRCS", duDossier)), c => c.Texte("DENOMINATION")),
            new("INSCRIT_PP", physiques, Personne),
            new("INSAISISSABILITE", await Lire("INSAISISSABILITE", "INSAI", "ID_INSAI", ("ID_INSPP", duDossier)), _ => "Déclaration"),
            new("SITUATION_MATRIMO", situations, s => dirigeantsPp.FirstOrDefault(p => p.Cle("ID_MTRMN") == s.Id) is { } p ? Personne(p) : Personne(physiques.FirstOrDefault())),
            new("TNS", tns, DuTns),
            new("TNS_BENEFICIAIRE", ParOrdre(await Lire("TNS_BENEFICIAIRE", "TNSBE", "ID_TNSBE", ("ID_TNS", Ids(tns)))),
                b => Joindre(Personne(b), DuTns(tns.FirstOrDefault(t => t.Id == b.Cle("ID_TNS"))) is { Length: > 0 } de ? "ayant droit de " + de : "")),
            new("ENTOURAGE", entourage, e => Joindre(textes.Lu(e, "ROLE_ENTOURAGE"), Personne(e))),
            new("INSCRIT_PM", morales, Personne),
            new("CAPITAL", await Lire("CAPITAL", "CPTL", "ID_CPTL", ("ID_INSPM", Ids(morales))), c => Joindre("Capital", DuJour(c.Date("DATE_EFFET")))),
            // Le plus recent d'abord : un vieux dossier en a des dizaines.
            new("EXERCICE", (await Lire("EXERCICE", "EXRCC", "ID_EXRCC", ("ID_DSRCS", duDossier))).OrderByDescending(e => e.Date("DATE_CLOTURE")).ThenByDescending(e => e.Id),
                e => e.Date("DATE_CLOTURE") is { } clos ? $"Exercice clos le {FormeLigne.Date(clos)}" : "Exercice"),
            new("LOI_1956", locations, l => etablissements.FirstOrDefault(e => e.Cle("ID_LOI56") == l.Id) is { } e ? Etablissement(e.Id) : DeLaBranche(l.Cle("ID_ANACT"))),
            new("ACTIVITE", activites, a => a.Cle("ID_DSRCS") == dossier.Id ? "Activité de l'inscrit"
                : etablissements.FirstOrDefault(e => e.Cle("ID_ACTVT") == a.Id) is { } e ? Etablissement(e.Id) : DeLaBranche(branches.FirstOrDefault(b => b.Cle("ID_ACTVT") == a.Id)?.Id)),
            new("ACTIVITE_CONDITIONS_EXERCICE", conditions, c => Joindre(c.Texte("AUTORITE"), c.Cle("ID_ETBLS") is { } e ? Etablissement(e) : DeLaBranche(c.Cle("ID_ANACT")))),
            new("BRANCHE_ACTIVITE", branches, b => Joindre(b.Premier("RESUME", "ENSEIGNE") is { Length: > 0 } quoi ? quoi : textes.Lu(b, "PRINCIPALE"), Etablissement(b.Cle("ID_ETBLS")))),
            new("ETABLISSEMENT", etablissements, e => Etablissement(e.Id)),
            new("MUTATION_FONDS", mutations, m => Joindre(textes.Lu(m, "NATURE_ACTE"),
                etablissements.FirstOrDefault(e => e.Cle("ID_MTFND") == m.Id) is { } e ? Etablissement(e.Id) : DeLaBranche(m.Cle("ID_ANACT")))),
            new("AFFECTATION_PATRIMOINE", (await Lire("AFFECTATION_PATRIMOINE", "AFFPA", "ID_AFFPA", ("ID_DSRCS", duDossier))).OrderBy(a => a.Vrai("SUPPRIME")).ThenBy(a => a.Date("DATE_DEPOT_INITIAL")),
                a => a.Premier("DENOMINATION", "OBJET")),
            new("HORS_RESSORT", ParOrdre(await Lire("HORS_RESSORT", "HRRSS", "ID_HRRSS", ("ID_DSRCS", duDossier))),
                h => Joindre(h.Vrai("ETRANGER") ? h.Premier("NOM_REGISTRE", "LIEU_REGISTRE") : textes.Lu(h, "CODE_GREFFE"), h.Premier("NUM_GESTION", "NUM_ETRANGER"))),
            new("DIRIGEANT", dirigeants, d => Joindre(textes.Lu(d, "FONCTION_DIRIGEANT"), Dirigeant(d.Id))),
            new("DIRIGEANT_PP", dirigeantsPp, p => Joindre(Personne(p), textes.Lu(dirigeants.FirstOrDefault(d => d.Id == p.Cle("ID_DRGNT")), "FONCTION_DIRIGEANT"))),
            new("DIRIGEANT_PM", dirigeantsPm, p => Joindre(Personne(p), textes.Lu(dirigeants.FirstOrDefault(d => d.Id == p.Cle("ID_DRGNT")), "FONCTION_DIRIGEANT"))),
            new("REPRESENTANT_PM", representants, r => Joindre(Personne(r), Personne(dirigeantsPm.FirstOrDefault(p => p.Id == r.Cle("ID_DRGPM"))) is { Length: > 0 } pm ? "représente " + pm : "")),
            new("BENEFICIAIRE_EFFECTIF", beneficiaires, Personne),
            new("BEN_EFFEC_MODAL_CTRL", Suivant(beneficiaires, await Lire("BEN_EFFEC_MODAL_CTRL", "BENMC", "ID_BENMC", ("ID_BENEF", Ids(beneficiaires))), "ID_BENEF"),
                c => Personne(beneficiaires.FirstOrDefault(b => b.Id == c.Cle("ID_BENEF")))),
            // Le texte d'office d'une mention est avec les autres (OBSERVATION_RCS) : rcs.Mention.Texte n'en fait plus trois tables.
            new("OFFICE_PC", [], _ => ""),
            new("OFFICE_AUTRE", [], _ => ""),
        ];

        await textes.TraduireAsync(baseGreffe, blocs.SelectMany(b => b.Lignes), tx, ct);
        // Les dirigeants supprimes passent leur fin a leur ligne d'identite, qui n'en a pas.
        string Fin(Bloc b, Ligne l) => FinDe(b.Table is "DIRIGEANT_PP" or "DIRIGEANT_PM" ? dirigeants.FirstOrDefault(d => d.Id == l.Cle("ID_DRGNT")) ?? l : l);
        source?.Retenir(blocs, Fin);
        return new InformationsDossierLues(dossier.Id, dossier.Texte("NUM_GESTION"),
            [.. blocs.Select(b => new BlocInformationsLu(b.Table, [.. b.Lignes.Select(l => new LigneInformationsLue(l.Id, NomDe(b, l) + Fin(b, l), textes.Valeurs(l)))],
                                                         Absente: !ModeleNeuf.Porte(b.Table) && !schema.Tables.Contains(b.Table)))]);

        // Le dossier et son inscrit decrivent la page elle-meme : seuls, ils n'ont pas besoin d'un nom.
        static string NomDe(Bloc b, Ligne l)
            => b.Table is "DOSSIER_RCS" or "INSCRIT_PM" or "INSCRIT_PP" && !b.Lignes.Skip(1).Any() ? ""
             : b.Nom(l) is { Length: > 0 } nom ? char.ToUpper(nom[0], Francais) + nom[1..] : "Sans nom";
    }

    // ================= Lire =================

    /// <summary>Le dossier, aux noms de colonnes de RIG v2 (sa carte : ReglesRegistre.cs) ; null si aucun ne porte ce numéro.</summary>
    private static async Task<Ligne?> DossierAsync(SqlConnection baseGreffe, string numero, SqlTransaction? tx, SourceCorrection? source, CancellationToken ct)
    {
        var neuve = ModeleNeuf.DeV2("DOSSIER_RCS")!;
        await using var r = await LectureV2.LireAsync(baseGreffe, tx,
            $"SELECT TOP (1) {neuve.ColonnesSousNomsV2("s")} FROM {neuve.Cible} AS s WHERE s.NumeroGestion = @numero AND {neuve.FiltreSur("s")} ORDER BY s.Id DESC", ct,
            new SqlParameter("@numero", SqlDbType.VarChar) { Value = CriteresConsultation.Numero(numero) });
        if (!await r.ReadAsync(ct)) return null;
        source?.Decrire("DOSSIER_RCS", "Id", r.GetColumnSchema(), neuve.Cible, neuve.NomsCorrigeables);
        return LigneDe(r, "DSSRC_ID_DSRCS");
    }

    private static Ligne LigneDe(SqlDataReader r, string cle)
    {
        var colonnes = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) colonnes[SansPrefixe(r.GetName(i))] = r.IsDBNull(i) ? null : r.GetValue(i);
        return new Ligne(Convert.ToInt32(r[cle], CultureInfo.InvariantCulture), colonnes);
    }

    /// <summary>« DRGNT_NUM_ORDRE » : « NUM_ORDRE », comme la fiche l'écrit. En capitales : RIG v2 nomme certaines colonnes en minuscules
    /// (« BENMC_CAP_DIRECT_total »), la fiche jamais ; sans cela, le pourcentage resterait vide sans un mot.</summary>
    private static string SansPrefixe(string colonne) => colonne[(colonne.IndexOf('_', StringComparison.Ordinal) + 1)..].ToUpperInvariant();

    /// <summary>Les tables de la base, et celles de référence (une colonne R_..._VALEUR et son libellé d'écran).</summary>
    private static async Task<(HashSet<string> Tables, Dictionary<string, TableDeReference> References)> SchemaAsync(SqlConnection baseGreffe, SqlTransaction? tx, CancellationToken ct)
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var references = new Dictionary<string, TableDeReference>(StringComparer.OrdinalIgnoreCase);
        // « LBELLE_ECRAN » : la colonne de TYPE_AFFILIATION_REGIME s'ecrit ainsi dans RIG v2.
        await using var r = await LectureV2.LireAsync(baseGreffe, tx, """
            SELECT t.name AS NomTable, v.name AS Valeur, l.name AS Libelle FROM sys.tables AS t
            OUTER APPLY (SELECT TOP (1) c.name FROM sys.columns AS c WHERE c.object_id = t.object_id AND c.name LIKE 'R[_]%[_]VALEUR' ORDER BY LEN(c.name), c.column_id) AS v
            OUTER APPLY (SELECT TOP (1) c.name FROM sys.columns AS c WHERE c.object_id = t.object_id AND c.name LIKE 'R[_]%[_]L%BELLE[_]ECRAN' ORDER BY LEN(c.name), c.column_id) AS l
            WHERE t.schema_id = SCHEMA_ID('v2')
            """, ct);
        while (await r.ReadAsync(ct))
        {
            var table = r.GetString(0);
            tables.Add(table);
            if (!r.IsDBNull(1) && !r.IsDBNull(2)) references[table] = new(table, $"[v2].[{table.Replace("]", "]]")}]", r.GetString(1), r.GetString(2));
        }
        // Les listes du modèle cible : leur table neuve, ou leurs libellés dans le code, à la place de leur copie v2.* (que le lot 10 retire).
        foreach (var (nom, table) in ListeDeCodes.Neuves.Concat(ListeDeCodes.Fermees)) references[nom] = new(nom, table, "Code", "Libelle");
        return (tables, references);
    }

    // ================= Ranger =================

    /// <summary>Les lignes vivantes d'abord, puis le numéro d'ordre de RIG v2 (DossierRCS.cs:1237, 1389).</summary>
    private static List<Ligne> ParOrdre(IEnumerable<Ligne> lignes)
        => [.. lignes.OrderBy(l => l.Vrai("SUPPRIME")).ThenBy(l => l.Cle("NUM_ORDRE")).ThenBy(l => l.Id)];

    /// <summary>Les lignes qui dépendent d'autres, dans l'ordre de celles-ci : un représentant suit l'ordre des dirigeants.</summary>
    /// <param name="enfant">La colonne par laquelle l'enfant nomme son parent.</param>
    /// <param name="parent">Sinon, celle par laquelle le parent nomme l'enfant (une mention et son texte).</param>
    private static List<Ligne> Suivant(List<Ligne> parents, List<Ligne> enfants, string? enfant = null, string? parent = null)
    {
        int Rang(Ligne l) => parents.FindIndex(p => enfant is not null ? p.Id == l.Cle(enfant) : p.Cle(parent!) == l.Id);
        return [.. enfants.Select((l, i) => (Ligne: l, I: i, Rang: Rang(l))).OrderBy(x => x.Rang).ThenBy(x => x.I).Select(x => x.Ligne)];
    }

    // ================= Nommer =================

    /// <summary>« FAUCHER Pascal », « SODEVIM » : le nom d'usage, sinon le patronyme, puis le prénom d'usage, sinon ceux de l'état civil (Divers\Metier.cs:329-355,
    /// comme LectureDossier) ; une société, sa dénomination.</summary>
    private static string Personne(Ligne? l)
        => l is null ? ""
         : $"{l.Premier("NOM_USAGE", "PATRONYME")} {l.Premier("PRENOM_USAGE", "PRENOMS_ETAT_CIVIL", "PRENOM_ETAT_CIVIL", "PRENOMS", "PRENOM")}".Trim() is { Length: > 0 } personne ? personne
         : l.Premier("DENOMINATION_USAGE", "DENOMINATION_STATUT", "DENOMINATION");

    private static string FinDe(Ligne l) => !l.Vrai("SUPPRIME") ? "" : l.Date("SUPPRIM_DATE_FIN") is { } fin ? $" (jusqu'au {FormeLigne.Date(fin)})" : " (supprimé)";

    private static string DuJour(DateTime? jour) => jour is null ? "" : $"du {FormeLigne.Date(jour)}";

    /// <summary>« administrateur — FAUCHER Pascal » ; une date suit d'un simple blanc.</summary>
    private static string Joindre(string quoi, string precision)
        => quoi.Length == 0 ? precision : precision.Length == 0 ? quoi : quoi + (precision.StartsWith("du ", StringComparison.Ordinal) ? " " : " — ") + precision;

    // ================= Écrire les valeurs =================

    /// <summary>Ce que l'agent lit de chaque colonne : les codes traduits et les adresses en toutes lettres, lus une fois pour tout le dossier.</summary>
    private sealed partial class Textes(Dictionary<string, TableDeReference> references)
    {
        private readonly Dictionary<(string Table, string Code), string> Libelles = [];
        private Dictionary<int, (string Texte, string Pays)> Adresses = [];

        /// <summary>Ces codes-là se disent par leur numéro : l'extrait Kbis imprime « 9312Z », un greffier dit « 3801 ». Le libellé suit.</summary>
        private static readonly HashSet<string> AvecLeCode = new(StringComparer.Ordinal) { "CODE_NAF", "CODE_APE", "CODE_GREFFE" };

        /// <summary>Les parts d'un bénéficiaire effectif, des décimaux depuis RCS-009.</summary>
        private static readonly HashSet<string> Pourcentages = [.. ReglesBeneficiaires.Parts.Select(p => p.V2.ToUpperInvariant())];

        /// <summary>« CODE_GREFFE_2 » se lit dans CODE_GREFFE, « PAYS_3 » dans PAYS, « TYPE_AFFILIATION_REGIME_VALEUR » dans TYPE_AFFILIATION_REGIME (sa clé étrangère).</summary>
        private TableDeReference? Reference(string colonne)
            => references.GetValueOrDefault(Suffixe().Replace(colonne, ""));

        [GeneratedRegex("_([23]|VALEUR)$")]
        internal static partial Regex Suffixe();

        [GeneratedRegex(@"^\d{4}$")]
        private static partial Regex JourEtMois();

        public async Task TraduireAsync(SqlConnection baseGreffe, IEnumerable<Ligne> lignes, SqlTransaction? tx, CancellationToken ct)
        {
            var valeurs = lignes.SelectMany(l => l.Colonnes).ToArray();
            Adresses = await LectureDossier.AdressesAsync(baseGreffe, valeurs.Where(c => c.Key == "ID_ADRBS" && c.Value is not null).Select(c => (int?)Convert.ToInt32(c.Value, CultureInfo.InvariantCulture)), ct, tx);
            var codes = valeurs.Where(c => c.Value is string { Length: > 0 }).Select(c => (Reference: Reference(c.Key), Code: ((string)c.Value!).Trim()))
                               .Where(c => c.Reference is not null && c.Code.Length > 0).Distinct().GroupBy(c => c.Reference!, c => c.Code).ToArray();
            if (codes.Length == 0) return;
            var p = new List<SqlParameter>();
            string Parametre(string code) { p.Add(new SqlParameter("@c" + p.Count.ToString(CultureInfo.InvariantCulture), code)); return p[^1].ParameterName; }
            var requete = string.Join("\nUNION ALL ", codes.Select(g =>
                $"SELECT '{g.Key.Table}' AS NomTable, RTRIM(x.{g.Key.Valeur}) AS Code, x.{g.Key.Libelle} AS Libelle FROM {g.Key.Source} AS x WHERE x.{g.Key.Valeur} IN ({string.Join(", ", g.Select(Parametre))})"));
            await using var r = await LectureV2.LireAsync(baseGreffe, tx, requete, ct, [.. p]);
            while (await r.ReadAsync(ct))
                if (FormeLigne.Texte(r, "Libelle").Trim() is { Length: > 0 } libelle) Libelles.TryAdd((FormeLigne.Texte(r, "NomTable"), Cle(FormeLigne.Texte(r, "Code"))), libelle);
        }

        // Les bases de RIG v2 ne distinguent pas la casse d'un code.
        private static string Cle(string code) => code.Trim().ToUpperInvariant();

        public string Lu(Ligne? l, string colonne) => l is null ? "" : Texte(colonne, l.Colonnes.GetValueOrDefault(colonne));

        /// <summary>Les colonnes que la fiche peut montrer : toutes, sauf les clés techniques. L'adresse reste : c'est un champ de l'écran.</summary>
        public Dictionary<string, string> Valeurs(Ligne l)
            => l.Colonnes.Where(c => c.Key == "ID_ADRBS" || !c.Key.StartsWith("ID_", StringComparison.Ordinal)).ToDictionary(c => c.Key, c => Texte(c.Key, c.Value), StringComparer.Ordinal);

        private string Texte(string colonne, object? valeur) => valeur switch
        {
            null => "",
            _ when colonne == "ID_ADRBS" => Adresses.TryGetValue(Convert.ToInt32(valeur, CultureInfo.InvariantCulture), out var a) ? a.Texte : "",
            bool oui => oui ? "Oui" : "Non",
            DateTime jour => FormeLigne.Date(jour),
            // Un prix comme l'extrait Kbis l'imprime (Pont/ApercuKbis.cs) ; un pourcentage sans zeros inutiles.
            decimal part when Pourcentages.Contains(colonne) => part.ToString("#,##0.####", Francais),
            decimal montant => montant.ToString("N2", Francais),
            double part => part.ToString("#,##0.####", Francais),
            string texte => DuTexte(colonne, texte.Replace("\r\n", "\n", StringComparison.Ordinal).Trim()),
            _ => Convert.ToString(valeur, CultureInfo.InvariantCulture) ?? "",
        };

        private string DuTexte(string colonne, string texte)
        {
            if (texte.Length == 0) return "";
            if (Reference(colonne) is { } table && Libelles.TryGetValue((table.Table, Cle(texte)), out var libelle))
                return AvecLeCode.Contains(table.Table) ? $"{texte} — {libelle}" : libelle;
            return colonne switch
            {
                "SIREN" or "NUM_SIREN" or "SIREN_RESP" or "SIREN_DOMICI" => FormeLigne.Siren(texte),
                // Le jour et le mois de cloture, « 3112 » (EcrivainImmatriculation.cs l'ecrit ainsi) : pas une annee.
                "CLOTURE_STATUTAIRE" or "DATE_CLOTURE" when JourEtMois().IsMatch(texte) => $"{texte[..2]}/{texte[2..]}",
                _ => texte,
            };
        }
    }
}
