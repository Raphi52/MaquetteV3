using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.FormaliteCorrigeeV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Correction d'une formalité » (PROC_XACTION, processus XACTION de RIG v2 « Corriger toute information sur une formalité du registre du commerce ») : les formalites
/// validees, et leur fiche. Ce qui se corrige et ce que la correction ecrit : EcrivainCorrectionFormalite.cs ; les champs : FormaliteCorrigeeV2.cs. Lot 2 du plan-30d57fd7.
///
/// LISTE : RIG v2 ouvre sur un choix de dossier, puis d'action (E_ENT_ACTR). La V3 montre d'abord ce que les agents y corrigent plus d'une fois sur deux : les formalites dont
/// l'annonce BODACC n'est pas partie (etats autres que 2, 5 et 6), puis celles validees depuis quinze jours. Toute autre se cherche, par sa demande, son dossier, son numero
/// de formalite ou de depot, sa denomination.
/// ETAT DE LA LIGNE : « Corrigée » si une demande XACTION validee la designe (DMND_ID_AUTRE), sinon « À corriger ». GROUPE : l'annonce pas encore envoyee, envoyee, ou aucune.
/// </summary>
internal sealed class LecteurCorrectionFormalite : IRechercheEcran, IFicheEcran
{
    public string Procedure => FormaliteCorrigeeV2.Procedure;

    internal const string CritereDemande = "N° de la demande", CritereDossier = "Dossier ou dénomination", CritereNumero = "N° de formalité ou de dépôt";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereDemande, CritereDossier, CritereNumero];

    internal const string PasPartie = "Annonce pas encore envoyée", Partie = "Annonce envoyée", SansAnnonce = "Sans annonce";

    private const string Requete = """
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total
        FROM (
        SELECT d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_CODE_PROSS, d.DMND_DATE_VALIDATION, s.NumeroGestion, e.Denomination, e.Patronyme, e.Prenom,
               i.NumeroChrono, p.NumeroDepot, b.BDCCR_ID_BDCRC, b.BDCCR_ETAT_BODACC, eb.R_ETATBODACC_LIBELLE_ECRAN AS EtatAnnonce, x.Corrigee,
               CASE WHEN b.BDCCR_ID_BDCRC IS NOT NULL AND ISNULL(b.BDCCR_ETAT_BODACC, '') NOT IN ('2', '5', '6') THEN 1 ELSE 0 END AS PasPartie
        FROM v2.DEMANDE AS d
        JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC
        LEFT JOIN rcs.Dossier AS s ON s.Id = a.IdDossier
        LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
        LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre
        LEFT JOIN rcs.Depot AS p ON p.Id = a.IdDepot
        LEFT JOIN v2.BODACC AS b ON b.BDCCR_ID_BDCRC = a.IdAnnonceBodacc
        LEFT JOIN v2.ETAT_BODACC AS eb ON eb.R_ETATBODACC_VALEUR = b.BDCCR_ETAT_BODACC
        OUTER APPLY (SELECT MAX(c.DMND_DATE_VALIDATION) AS Corrigee FROM v2.DEMANDE AS c WHERE c.DMND_CODE_PROSS = 'XACTION' AND c.DMND_ETAT_DEMANDE = 'V' AND c.DMND_ID_AUTRE = d.DMND_ID_DMND) AS x
        WHERE d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_CODE_PROSS NOT IN ('XACTION', 'MDEMANDE', 'XDEMANDE') AND /*filtre*/
        ) AS l
        ORDER BY l.PasPartie DESC, l.DMND_DATE_VALIDATION DESC, l.DMND_ID_DMND DESC
        """;

    private const string Recentes = "((b.BDCCR_ID_BDCRC IS NOT NULL AND ISNULL(b.BDCCR_ETAT_BODACC, '') NOT IN ('2', '5', '6') AND d.DMND_DATE_VALIDATION >= DATEADD(MONTH, -3, @aujourdhui)) " +
                                    "OR d.DMND_DATE_VALIDATION >= DATEADD(DAY, -15, @aujourdhui))";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", Recentes, StringComparison.Ordinal), Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = aujourdhui.Date });

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        const string nom = "(e.Denomination LIKE {0} OR e.Patronyme LIKE {0} OR d.DMND_NOM LIKE {0})";
        var f = new FiltresRecherche();
        static string Colle(string v) => v.Replace(" ", "", StringComparison.Ordinal).Trim();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter(string.Format(CultureInfo.InvariantCulture, nom, "@texte") + " OR d.DMND_NUM_DEMANDE = @exact OR s.NumeroGestion = @exact OR i.NumeroChrono = @exact OR p.NumeroDepot = @exact",
                ("@texte", FormeLigne.Contient(recherche.Texte)), ("@exact", Colle(recherche.Texte)));
        if (recherche.Critere(CritereDemande) is { } demande) f.Ajouter("d.DMND_NUM_DEMANDE = @demande", ("@demande", Colle(demande)));
        if (recherche.Critere(CritereDossier) is { } dossier)
            f.Ajouter("s.NumeroGestion = @gestion OR s.Siren = @gestion OR " + string.Format(CultureInfo.InvariantCulture, nom, "@dossier"), ("@gestion", Colle(dossier)), ("@dossier", FormeLigne.Contient(dossier)));
        if (recherche.Critere(CritereNumero) is { } numero) f.Ajouter("i.NumeroChrono = @numero OR p.NumeroDepot = @numero", ("@numero", Colle(numero)));
        return f.Vide ? LireAsync(baseGreffe, aujourdhui, plafond, ct)
            : LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct, f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        string T(string c) => FormeLigne.Texte(r, c);
        var entreprise = T("Patronyme").Length > 0 ? $"{T("Patronyme")} {T("Prenom")}".Trim() : T("Denomination");
        var corrigee = FormeLigne.DateDe(r, "Corrigee");
        var annonce = r["BDCCR_ID_BDCRC"] is not DBNull;
        return new LigneLue(entreprise.Length > 0 ? entreprise : T("DMND_NOM") is { Length: > 0 } n ? n : $"Demande {T("DMND_NUM_DEMANDE")}",
            FormeLigne.Joindre($"Demande {T("DMND_NUM_DEMANDE")} ({T("DMND_CODE_PROSS")})", T("NumeroGestion").Length > 0 ? $"dossier {FormeLigne.NumeroGestion(T("NumeroGestion"))}" : null,
                T("NumeroChrono").Length > 0 ? $"formalité {T("NumeroChrono")}" : null, T("NumeroDepot").Length > 0 ? $"dépôt {T("NumeroDepot")}" : null,
                $"validée le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_VALIDATION"))}", annonce ? $"annonce : {T("EtatAnnonce")}" : null, corrigee is null ? null : $"corrigée le {FormeLigne.Date(corrigee)}"),
            !annonce ? SansAnnonce : Convert.ToInt32(r["PasPartie"], CultureInfo.InvariantCulture) == 1 ? PasPartie : Partie, corrigee is null ? "AFaire" : "Validee", [])
        { Id = T("DMND_ID_DMND") };
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || await FormaliteCorrigeeV2.LireAsync(baseGreffe, null, n, ct) is not { } f) return null;
        var libelleEtat = "";
        await using (var r = await LectureV2.LireAsync(baseGreffe, "SELECT R_ETATBODACC_LIBELLE_ECRAN FROM v2.ETAT_BODACC WHERE R_ETATBODACC_VALEUR = @e", ct, new SqlParameter("@e", f.Etat)))
            if (await r.ReadAsync(ct)) libelleEtat = FormeLigne.Texte(r, "R_ETATBODACC_LIBELLE_ECRAN");
        var sections = new List<SectionFiche>();
        var figee = Figee(f.Etat);
        SectionFiche Section(string titre, params ChampFiche[] autres) => new(titre,
            [.. Champs.Where(c => c.Section == titre).Select(c => new ChampFiche(c.Libelle, c.Libelle == EtatAnnonce ? libelleEtat : c.Libelle == "Type d'annonce" ? TypeAnnonce(f.Texte(c.Table, c.Colonne)) : Forme(c.Genre, f.Valeur(c.Table, c.Colonne)))
                { Modifiable = !c.Lecture }), .. autres]);
        static ChampFiche Saisie(string libelle, string valeur = "") => new(libelle, valeur) { Modifiable = true };
        sections.Add(Section(Demande));
        sections.Add(Section(SectionAction));
        sections.Add(new SectionFiche(Evenements, [Saisie(ListeEvenements, Grille(f.Evenements, "Id", ColonnesEvenements))]));
        if (f.Tables.ContainsKey(TInscription)) sections.Add(Section(Inscription));
        if (f.Tables.ContainsKey(TPassage)) sections.Add(Section(Passage));
        sections.Add(new SectionFiche(Mentions, [Saisie(ListeMentions, Grille(f.Mentions, "Id", ColonnesMentions))]));
        if (f.Tables.ContainsKey(TBodacc)) sections.Add(Section(Annonce, Saisie(Envoi), Saisie(Suite)));
        if (f.Tables.ContainsKey(TTexte))
            sections.Add(Section(Texte, [.. Adresses.SelectMany(a => f.Adresses.GetValueOrDefault(a.Prefixe) is var (voie, cp, commune)
                ? new[] { Saisie(Voie(a.Prefixe), voie ?? ""), Saisie(CodePostal(a.Prefixe), cp ?? ""), Saisie(Commune(a.Prefixe), commune ?? "") } : []), Saisie(ListeParties, Grille(f.Parties, "BDCRCXD_ID_BDCRCXD", ColonnesParties))]));
        if (f.Tables.ContainsKey(TDepot)) sections.Add(Section(Depot));
        sections.Add(new SectionFiche(Suppression, [.. new[] { SupprimerFormalite, LibererFormalite, SupprimerDepot, LibererDepot }.Select(c => Saisie(c))]));
        sections.Add(new SectionFiche(SectionEditions, [Saisie(SansKbis)]));
        return new FicheEcran(Procedure, id, f.Designation.Length > 0 ? f.Designation : f.Texte(TDemande, "DMND_NOM"), [.. sections])
        {
            // Ce qui se corrige le plus vient d'abord : l'annonce tant qu'elle n'est pas partie, les évènements et les mentions sinon.
            SectionsUtiles = !f.Tables.ContainsKey(TBodacc) ? [SectionAction, Evenements, Mentions] : figee ? [Annonce, Evenements, Mentions] : [Annonce, Texte, Evenements],
        };
    }

    internal static string TypeAnnonce(string code) => code switch { Rectification => "Rectificatif", Suppressive => "Annulation", _ => "Création" };
}
