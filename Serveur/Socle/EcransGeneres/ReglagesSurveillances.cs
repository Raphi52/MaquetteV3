using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.ReglagesSurveillances;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Réglages des surveillances » (PROC_SURV_PARAM) : ce que la console, les relances, les injonctions et les radiations d'office lisent dans rcs.ReglageDiligence, et que l'agent change ici.
/// Lot 23 du plan-30d57fd7, 31/12/2026.
///
/// SOURCE (RIG v2, version 2026.6.6) : SURVEILLANCES\PROC_SURV_PARAM, OPE_GROUPE.cs (le groupe : visible, délai d'injonction d'une gestion INJ, lettre au procureur d'une gestion RELROF),
/// OPE_GROUPE_SURVEILLANCE.cs (la surveillance : visible, relances désactivées, articles de loi, règles métier) ; onglet « Paramétrage des radiations », PARAM_RAD : OPE_PARAMETRAGE_RADIATION.cs
/// et ses quatre opérations OPE_RADIATION_DATES, _DELAI, _DIVERS, _EDITIONS (titres au mot près).
///   - un réglage que la base n'a pas NE SE CRÉE PAS (« Leur création relève du paramétrage initial. Merci de contacter Amitel. », OPE_PARAMETRAGE_RADIATION.cs) : la fiche montre l'effet qu'il a
///     quand il manque, en lecture ;
///   - le délai de radiation est celui de la relance (DelaiRelance de RSURV) quand il n'y en a qu'un (GetParametreRelanceUnique) ; masqué pour une divergence de bénéficiaire ;
///   - un nombre d'éditions vide veut dire « aucune édition », 0 « produite sans impression » : vide s'écrit vide.
/// NON REPRIS : ce qui règle l'affichage de la console WinForms (badge, groupe replié, hauteur, ordre des groupes, tableau des éditions), que l'écran de la V3 n'a pas.
/// </summary>
internal static class ReglagesSurveillances
{
    internal const string Groupe = "Groupe de surveillances", Surveillance = "Surveillance", Radiation = "Radiation d'office";
    internal const string GroupeVisible = "Groupe visible dans la console", Procureur = "Lettre au procureur par défaut", Delai = "Délai entre la relance et la radiation", Unite = "Unité du délai";
    internal const string Absent = "Ce réglage n'existe pas encore pour cette surveillance : sa création relève du paramétrage initial. Merci de contacter Amitel.";

    internal enum Nature { Texte, Case, Effet, Entier, EntierOuVide }

    /// <summary>Un réglage : sa section, son libellé, son nom dans rcs.ReglageDiligence et ce qu'il vaut quand la base ne l'a pas.</summary>
    internal sealed record Reglage(string Section, string Libelle, string Nom, Nature Nature, string SansLigne = "")
    {
        /// <summary>Le type (TypeParametre) ou le processus qui le range ; null : l'un ou l'autre ne compte pas.</summary>
        public string? Type { get; init; }
        public string? Processus { get; init; }
        /// <summary>Le réglage est celui de tout le groupe.</summary>
        public bool DuGroupe { get; init; }
        /// <summary>La gestion (GestionDiligence) sans laquelle RIG v2 ne le montre pas.</summary>
        public string? Gestion { get; init; }
    }

    private const string Critere = "CritereMetier", Rof = RechercheSurveillancesV2.Radiation;

    internal static readonly Reglage[] Tous =
    [
        new(Groupe, "Délai d'injonction", "DelaiInjonction", Nature.Texte) { DuGroupe = true, Gestion = "INJ" },
        new(Groupe, Procureur, "LettreProcureurParDefaut", Nature.Case) { DuGroupe = true, Gestion = "RELROF" },
        new(Surveillance, "Visible dans son groupe", "VisibleConsole", Nature.Case, "oui") { Type = "ParamMetier" },
        new(Surveillance, "Relances désactivées", "SansRelance", Nature.Case),
        new(Surveillance, "Articles de loi", "ArticlesLoi", Nature.Texte) { Type = "ParamMetier" },
        new(Surveillance, "Règles métier", "ReglesMetier", Nature.Texte) { Type = "ParamMetier" },
        new(Radiation, "Date de radiation", "MotifDateRadiation", Nature.Effet, "Blocage") { Type = Critere },
        new(Radiation, "Date de cessation", "MotifDateCessation", Nature.Effet, "Avertissement") { Type = Critere },
        new(Radiation, "Date de dissolution", "MotifDateDissolution", Nature.Effet, "Avertissement") { Type = Critere },
        new(Radiation, "Dépôt des comptes postérieur à la relance", "MotifDernierDepotComptes", Nature.Effet, "Avertissement") { Type = Critere },
        new(Radiation, "Délai de levée de mention avant nouvelle radiation (en jours)", "DelaiLeveeMention", Nature.Entier, "45") { Type = Critere },
        new(Radiation, "Ne sélectionner que les sociétés déjà relancées par défaut", "SeulementDejaRelanceParDefaut", Nature.Case) { Processus = Rof },
        new(Radiation, "Nombre d'éditions de la MOF", "NbEditionMof", Nature.EntierOuVide) { Processus = Rof },
        new(Radiation, "Nombre d'éditions de la ROF", "NbEditionRof", Nature.EntierOuVide) { Processus = Rof },
        new(Radiation, "Nombre d'éditions du Kbis", "NbEditionKbis", Nature.EntierOuVide) { Processus = Rof },
        new(Radiation, "Nombre d'éditions du bordereau", "NbEditionBdx", Nature.EntierOuVide) { Processus = Rof },
        new(Radiation, "Envoyer les éditions au coffre-fort du procureur", "EnvoiCoffreFort", Nature.Case) { Type = "Maquette" },
    ];

    /// <summary>eMotifDate (NatureDiligence.parametre.cs) : son code et son libellé.</summary>
    internal static readonly (string Code, string Libelle)[] Effets = [("AUCUN", "Aucun effet"), ("AVERTISSEMENT", "Avertissement"), ("BLOCAGE", "Blocage")];

    /// <summary>eUniteDelai : la clé de la valeur « Mois=3 » et son libellé.</summary>
    internal static readonly (string Code, string Libelle)[] Unites = [("Jour", "Jours"), ("Mois", "Mois"), ("Annee", "Années")];

    internal static bool Vrai(string? v) => v?.Trim() is "1" or "true" or "True" or "TRUE";

    /// <summary>Une surveillance ouverte : sa nature, son groupe, et la ligne (Id, valeur) de chaque réglage que la base a.</summary>
    internal sealed record Ouverte(string Code, string Libelle, string? CodeGroupe, string LibelleGroupe, bool GroupeActif, string Gestion, bool Mof)
    {
        public Dictionary<string, (int Id, string Valeur)> Lignes { get; } = new(StringComparer.Ordinal);
        /// <summary>Le délai de relance, quand il n'y en a qu'un ; null sinon.</summary>
        public (int Id, string Valeur)? DelaiUnique { get; set; }
        public bool DivergenceBe => new RechercheSurveillancesV2.Nature(Code, Gestion, []).DivergenceBe;

        /// <summary>RIG v2 montre ce réglage pour cette surveillance ; des deux nombres d'éditions, seul sert celui de son type (IsTypeInscriptionMof).</summary>
        public bool Montre(Reglage g) => (g.Gestion is null || g.Gestion == Gestion) && !(g.Nom == "NbEditionMof" && !Mof) && !(g.Nom == "NbEditionRof" && Mof);

        /// <summary>La valeur à l'écran.</summary>
        public string Valeur(Reglage g)
        {
            if (!Lignes.TryGetValue(g.Nom, out var l)) return g.SansLigne;
            var v = l.Valeur.Trim();
            return g.Nature switch
            {
                Nature.Case => Vrai(v) ? "oui" : "", Nature.Effet => Effets.FirstOrDefault(e => string.Equals(e.Code, v, StringComparison.OrdinalIgnoreCase)).Libelle ?? g.SansLigne,
                Nature.Entier => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ? v : g.SansLigne, _ => l.Valeur,
            };
        }

        /// <summary>DelaiSurveillance : « Jour=15 », « Mois=3 », « Annee=1 » ; la dernière unité renseignée l'emporte, le mois sans rien.</summary>
        public (string Nombre, string Unite) DelaiLu()
        {
            var (nombre, unite) = ("", "Mois");
            var parties = (DelaiUnique?.Valeur ?? "").Split([';', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var (code, libelle) in Unites)
                if (parties.FirstOrDefault(p => p.StartsWith(code + "=", StringComparison.OrdinalIgnoreCase)) is { } p && int.TryParse(p[(code.Length + 1)..].Trim(), out var n))
                    (nombre, unite) = (n.ToString(CultureInfo.InvariantCulture), libelle);
            return (nombre, unite);
        }
    }

    internal static async Task<Ouverte?> OuvrirAsync(RechercheSurveillancesV2.Lecture lire, string code, CancellationToken ct)
    {
        Ouverte o;
        await using (var r = await lire("""
            SELECT n.Code, ISNULL(n.Libelle, n.Code) AS Libelle, g.Code AS CodeGroupe, ISNULL(g.Libelle, '') AS LibelleGroupe, ISNULL(g.EstActif, 0) AS GroupeActif, ISNULL(n.GestionDiligence, '') AS Gestion,
                   (SELECT TOP (1) q.Valeur FROM rcs.ReglageDiligence AS q WHERE q.Niveau = 'Nature' AND q.NatureDiligence = n.Code AND q.Nom = 'IsTypeInscriptionMof' ORDER BY q.Id) AS Mof
            FROM rcs.NatureDiligence AS n LEFT JOIN rcs.GroupeDiligence AS g ON g.Code = n.GroupeDiligence WHERE n.Code = @n
            """, ct, new SqlParameter("@n", code)))
        {
            if (!await r.ReadAsync(ct)) return null;
            o = new Ouverte(FormeLigne.Texte(r, "Code"), FormeLigne.Texte(r, "Libelle"), r["CodeGroupe"] as string, FormeLigne.Texte(r, "LibelleGroupe"), r["GroupeActif"] is true,
                FormeLigne.Texte(r, "Gestion"), Vrai(r["Mof"] as string));
        }
        var delais = new List<(int, string)>();
        await using (var r = await lire("""
            SELECT Id, Niveau, Nom, CodeProcessus, TypeParametre, Ordre, Valeur FROM rcs.ReglageDiligence
            WHERE (Niveau = 'Nature' AND NatureDiligence = @n) OR (Niveau = 'Groupe' AND GroupeDiligence = @g) ORDER BY Id
            """, ct, new SqlParameter("@n", code), new SqlParameter("@g", (object?)o.CodeGroupe ?? DBNull.Value)))
            while (await r.ReadAsync(ct))
            {
                static bool Meme(object? a, string? b) => b is null || string.Equals((a as string)?.Trim(), b, StringComparison.OrdinalIgnoreCase);
                var (nom, groupe, ligne) = (r.GetString(2).Trim(), r.GetString(1) == "Groupe", (r.GetInt32(0), r.GetString(6)));
                if (!groupe && Meme(nom, "DelaiRelance") && Meme(r["CodeProcessus"], RechercheSurveillancesV2.Relance)) delais.Add(ligne);
                if (r["Ordre"] is DBNull && Tous.FirstOrDefault(g => g.DuGroupe == groupe && Meme(nom, g.Nom) && Meme(r["TypeParametre"], g.Type) && Meme(r["CodeProcessus"], g.Processus)) is { } reglage)
                    o.Lignes.TryAdd(reglage.Nom, ligne);
            }
        if (delais.Count == 1 && !o.DivergenceBe) o.DelaiUnique = delais[0];
        return o;
    }
}

/// <summary>La liste des surveillances du greffe, par groupe, et la fiche de leurs réglages.</summary>
internal sealed class LecteurReglagesSurveillances : ILecteurEcran, IFicheEcran
{
    public string Procedure => "PROC_SURV_PARAM";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, """
            SELECT TOP (@plafond) n.Code, ISNULL(n.Libelle, n.Code) AS Libelle, g.Libelle AS Groupe, g.EstActif, v.Valeur AS Visible, s.Valeur AS SansRelance, COUNT(*) OVER () AS Total
            FROM rcs.NatureDiligence AS n JOIN rcs.GroupeDiligence AS g ON g.Code = n.GroupeDiligence
            OUTER APPLY (SELECT TOP (1) q.Valeur FROM rcs.ReglageDiligence AS q WHERE q.Niveau = 'Nature' AND q.NatureDiligence = n.Code AND q.Nom = 'VisibleConsole' AND q.Ordre IS NULL ORDER BY q.Id) AS v
            OUTER APPLY (SELECT TOP (1) q.Valeur FROM rcs.ReglageDiligence AS q WHERE q.Niveau = 'Nature' AND q.NatureDiligence = n.Code AND q.Nom = 'SansRelance' AND q.Ordre IS NULL ORDER BY q.Id) AS s
            WHERE n.EstActif = 1 AND n.GestionDiligence IS NOT NULL ORDER BY g.Ordre, g.Code, n.Code
            """, r =>
            {
                var visible = r["EstActif"] is true && (r["Visible"] is not string v || Vrai(v));
                var sansRelance = Vrai(r["SansRelance"] as string);
                return new LigneLue(FormeLigne.Texte(r, "Libelle"), FormeLigne.Joindre(FormeLigne.Texte(r, "Code"), visible ? "" : "cachée de la console", sansRelance ? "relances désactivées" : ""),
                    FormeLigne.Texte(r, "Groupe"), visible ? "Validee" : "AFaire", [])
                { Id = FormeLigne.Texte(r, "Code"), Valeurs = [FormeLigne.Texte(r, "Code"), FormeLigne.Texte(r, "Libelle"), visible ? "oui" : "non", sansRelance ? "non" : "oui"] };
            }, ct, new SqlParameter("@plafond", plafond));

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (await OuvrirAsync(RechercheSurveillancesV2.Dans(baseGreffe), id, ct) is not { } o) return null;
        var (nombre, unite) = o.DelaiLu();
        IEnumerable<ChampFiche> Champs(string section) => Tous.Where(g => g.Section == section && o.Montre(g)).Select(g => new ChampFiche(g.Libelle, o.Valeur(g)) { Modifiable = o.Lignes.ContainsKey(g.Nom) });
        return new FicheEcran(Procedure, id, $"{o.Libelle} ({o.Code})",
        [
            new SectionFiche(Groupe, [new("Groupe", o.LibelleGroupe), new(GroupeVisible, o.GroupeActif ? "oui" : "") { Modifiable = o.CodeGroupe is not null }, .. Champs(Groupe)]),
            new SectionFiche(Surveillance, [.. Champs(Surveillance)]),
            new SectionFiche(Radiation,
            [
                .. o.DivergenceBe ? Array.Empty<ChampFiche>() : [new(Delai, nombre) { Modifiable = o.DelaiUnique is not null }, new(Unite, unite) { Modifiable = o.DelaiUnique is not null }],
                .. Champs(Radiation),
            ]),
        ]);
    }
}

/// <summary>Enregistre les réglages changés d'une surveillance ; tout est contrôlé avant la première écriture.</summary>
internal sealed class EcrivainReglagesSurveillances : IEcrivainEcran
{
    public string Procedure => "PROC_SURV_PARAM";
    public string Ecran => "Réglages des surveillances";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Enregistrer];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var id = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (await OuvrirAsync(geste.LireAsync, id, ct) is not { } o) return IssueGeste.Refuser($"Surveillance introuvable dans la base du greffe ({id}).");
        var erreurs = new List<ChampEnErreur>();
        var ecritures = new List<(int Id, string Valeur)>();
        var (avant, apres) = (new Dictionary<string, string>(), new Dictionary<string, string>());
        void Change(string libelle, string lue, string saisie) => (avant[libelle], apres[libelle]) = (lue, saisie);

        foreach (var g in Tous)
        {
            if (geste.Valeur(g.Section, g.Libelle) is not { } brut) continue;
            var saisie = g.Nature == Nature.Texte ? brut : brut.Trim();
            var lue = o.Valeur(g);
            void Erreur(string message) => erreurs.Add(IssueGeste.Champ(g.Section, g.Libelle, message));
            if (g.Nature == Nature.Case) saisie = saisie.ToLowerInvariant() is "oui" or "true" or "1" ? "oui" : "";
            if (saisie == lue) continue;
            if (!o.Montre(g) || !o.Lignes.TryGetValue(g.Nom, out var ligne)) { Erreur(Absent); continue; }
            string? valeur = g.Nature switch
            {
                Nature.Case => saisie == "oui" ? "1" : "0",
                Nature.Effet => Effets.FirstOrDefault(e => e.Libelle == saisie || e.Code == saisie).Code,
                Nature.Entier or Nature.EntierOuVide => int.TryParse(saisie, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n.ToString(CultureInfo.InvariantCulture)
                    : g.Nature == Nature.EntierOuVide && saisie.Length == 0 ? "" : null,
                _ => saisie,
            };
            if (valeur is null) { Erreur(g.Nature == Nature.Effet ? $"« {saisie} » n'est pas un effet : {string.Join(", ", Effets.Select(e => e.Libelle))}." : $"« {saisie} » n'est pas un nombre entier."); continue; }
            ecritures.Add((ligne.Id, valeur));
            Change(g.Libelle, lue, saisie);
        }

        // Le délai : le nombre et son unité font une seule valeur (DelaiSurveillance.ToString).
        var (nombreLu, uniteLue) = o.DelaiLu();
        var (nombre, unite) = (geste.Valeur(Radiation, Delai)?.Trim() ?? nombreLu, geste.Valeur(Radiation, Unite)?.Trim() ?? uniteLue);
        if (nombre != nombreLu || unite != uniteLue)
        {
            var code = Unites.FirstOrDefault(u => u.Libelle == unite || u.Code == unite).Code;
            if (o.DelaiUnique is not { } delai) erreurs.Add(IssueGeste.Champ(Radiation, Delai, Absent));
            else if (!int.TryParse(nombre, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) erreurs.Add(IssueGeste.Champ(Radiation, Delai, $"« {nombre} » n'est pas un nombre entier."));
            else if (code is null) erreurs.Add(IssueGeste.Champ(Radiation, Unite, $"« {unite} » n'est pas une unité : {string.Join(", ", Unites.Select(u => u.Libelle))}."));
            else
            {
                ecritures.Add((delai.Id, $"{code}={n.ToString(CultureInfo.InvariantCulture)}"));
                Change(Delai, $"{nombreLu} {uniteLue}", $"{nombre} {unite}");
            }
        }
        bool? groupeActif = geste.Valeur(Groupe, GroupeVisible) is { } visible && visible.Trim().ToLowerInvariant() is "oui" or "true" or "1" != o.GroupeActif ? !o.GroupeActif : null;
        if (groupeActif is not null && o.CodeGroupe is null) erreurs.Add(IssueGeste.Champ(Groupe, GroupeVisible, "Cette surveillance n'a pas de groupe."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        if (ecritures.Count == 0 && groupeActif is null) return IssueGeste.Refuser("Rien à enregistrer : aucun réglage n'a changé.");

        foreach (var (ligne, valeur) in ecritures)
            await geste.EcrireAsync("UPDATE rcs.ReglageDiligence SET Valeur = @v WHERE Id = @id", ct, new SqlParameter("@v", valeur), new SqlParameter("@id", ligne));
        if (groupeActif is { } actif)
        {
            await geste.EcrireAsync("UPDATE rcs.GroupeDiligence SET EstActif = @a WHERE Code = @g", ct, new SqlParameter("@a", actif), new SqlParameter("@g", o.CodeGroupe!));
            Change(GroupeVisible, o.GroupeActif ? "oui" : "non", actif ? "oui" : "non");
        }
        return IssueGeste.Ecrit($"Réglages de « {o.Libelle} » enregistrés ({string.Join(", ", apres.Keys)}).", [id], new TraceGeste("reglage", $"la surveillance {o.Code}", id, "a modifie", avant, apres));
    }
}
