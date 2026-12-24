using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.EcrivainInscriptionsEndettement;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA LISTE ET LA FICHE de « Radier », « Renouveler » et « Corriger une inscription » (PROC_RADINS, PROC_REN, PROC_XINS). Lot 11 du plan-9ec7f16d, 23/12/2026.
/// SANS RECHERCHE : les demandes de l'écran, les plus récentes d'abord ; une demande réclamée ou en attente se reprend par sa ligne (« D&lt;id&gt; »), une demande close se relit.
/// UNE RECHERCHE (numéro d'inscription, débiteur, SIREN, créancier) : les INSCRIPTIONS elles-mêmes (« I&lt;id&gt; »), comme l'étape « Numéro d'inscription » et sa recherche RECH_INS dans RIG v2.
/// LA FICHE : l'inscription et ce qu'elle porte (ContenuInscriptionV2), modifiable selon l'écran ; puis ce que l'écran décide.
/// </summary>
internal abstract class LecteurInscriptionsExistantes(string procedure, string processus) : IRechercheEcran, IFicheEcran
{
    public string Procedure { get; } = procedure;

    internal const string GroupeDemandes = "Demandes", GroupeInscriptions = "Inscriptions";
    internal const string CritereNumero = "Numéro d'inscription", CritereDebiteur = "Débiteur", CritereSiren = "SIREN du débiteur", CritereCreancier = "Créancier";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CritereDebiteur, CritereSiren, CritereCreancier];

    private const string Debiteur = "(SELECT TOP (1) COALESCE(NULLIF(b.DBEND_DENOMINATION, ''), b.DBEND_DESIGNATION) FROM v2.DEBITEUR_END AS b WHERE b.DBEND_ID_INSCR = i.Id ORDER BY b.DBEND_NUM_ORDRE, b.DBEND_ID_DBEND)";
    private const string Creancier = "(SELECT TOP (1) c.CREND_NOM FROM v2.CREANCIER AS c WHERE c.CREND_ID_INSCR = i.Id ORDER BY c.CREND_NUM_ORDRE, c.CREND_ID_CREND)";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) CONCAT('D', d.DMND_ID_DMND) AS Cle, d.DMND_NOM, d.DMND_NUM_DEMANDE, d.DMND_ETAT_DEMANDE, d.DMND_DATE_CREATION, e.R_ETATDEMAND_LIBELLE_ECRAN, i.NumeroInscription, i.TypeInscription,
                   COUNT(*) OVER () AS Total
            FROM v2.DEMANDE AS d JOIN rec.Inscription AS i ON i.Id = d.DMND_ID_INSCR LEFT JOIN v2.ETAT_DEMANDE AS e ON e.R_ETATDEMAND_VALEUR = d.DMND_ETAT_DEMANDE
            WHERE d.DMND_CODE_PROSS = @p AND d.DMND_ETAT_DEMANDE NOT IN ('X', 'T')
            ORDER BY CASE WHEN d.DMND_ETAT_DEMANDE IN ('N', 'W') THEN 0 ELSE 1 END, d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
            """, Demande, ct, new SqlParameter("@plafond", plafond), new SqlParameter("@p", processus));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        var filtres = new List<string>();
        void Filtrer(string? valeur, string nom, string filtre)
        {
            if (string.IsNullOrWhiteSpace(valeur)) return;
            filtres.Add(filtre);
            parametres.Add(new SqlParameter(nom, FormeLigne.Contient(valeur)));
        }
        const string debiteur = "i.Id IN (SELECT b.DBEND_ID_INSCR FROM v2.DEBITEUR_END AS b WHERE b.DBEND_DENOMINATION LIKE {0} OR b.DBEND_DESIGNATION LIKE {0} OR b.DBEND_PATRONYME LIKE {0})";
        const string siren = "i.Id IN (SELECT b.DBEND_ID_INSCR FROM v2.DEBITEUR_END AS b WHERE b.DBEND_NUM_SIREN LIKE {0})";
        const string creancier = "i.Id IN (SELECT c.CREND_ID_INSCR FROM v2.CREANCIER AS c WHERE c.CREND_NOM LIKE {0})";
        string Avec(string filtre, string nom) => string.Format(CultureInfo.InvariantCulture, filtre, nom);
        Filtrer(recherche.Texte, "@texte", $"(i.NumeroInscription LIKE @texte OR {Avec(debiteur, "@texte")} OR {Avec(siren, "@texte")} OR {Avec(creancier, "@texte")})");
        Filtrer(recherche.Critere(CritereNumero), "@numero", "i.NumeroInscription LIKE @numero");
        Filtrer(recherche.Critere(CritereDebiteur), "@debiteur", Avec(debiteur, "@debiteur"));
        Filtrer(recherche.Critere(CritereSiren)?.Replace(" ", "", StringComparison.Ordinal), "@siren", Avec(siren, "@siren"));
        Filtrer(recherche.Critere(CritereCreancier), "@creancier", Avec(creancier, "@creancier"));
        if (filtres.Count == 0) return LireAsync(baseGreffe, aujourdhui, plafond, ct);
        return LectureEcran.LireAsync(baseGreffe, $"""
            SELECT TOP (@plafond) CONCAT('I', i.Id) AS Cle, i.NumeroInscription, i.TypeInscription, i.DateInscription, i.DatePeremption, {Debiteur} AS Debiteur, {Creancier} AS Creancier,
                   (SELECT MAX(t.RDTTL_DATE_RADIATION) FROM v2.RADIATION_TOTALE AS t WHERE t.RDTTL_ID_INSCR = i.Id) AS Radiee, COUNT(*) OVER () AS Total
            FROM rec.Inscription AS i WHERE {string.Join(" AND ", filtres)} ORDER BY i.DateInscription DESC, i.Id DESC
            """, Inscription, ct, [.. parametres]);
    }

    private static LigneLue Demande(SqlDataReader r) => new(
        FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } nom ? nom : $"Inscription {FormeLigne.Texte(r, "NumeroInscription")}",
        FormeLigne.Joindre($"Inscription {FormeLigne.Texte(r, "NumeroInscription")}", FormeLigne.Texte(r, "TypeInscription"), $"demande {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")} du {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}",
            FormeLigne.Texte(r, "R_ETATDEMAND_LIBELLE_ECRAN").ToLowerInvariant()),
        GroupeDemandes, LecteurMentionsEnMarge.Etat(FormeLigne.Texte(r, "DMND_ETAT_DEMANDE"), false), []) { Id = FormeLigne.Texte(r, "Cle") };

    private static LigneLue Inscription(SqlDataReader r) => new(
        FormeLigne.Texte(r, "Debiteur") is { Length: > 0 } nom ? nom : "Sans débiteur",
        FormeLigne.Joindre($"Inscription {FormeLigne.Texte(r, "NumeroInscription")}", FormeLigne.Texte(r, "TypeInscription"), $"du {FormeLigne.Date(FormeLigne.DateDe(r, "DateInscription"))}",
            FormeLigne.DateDe(r, "DatePeremption") is { } p ? $"jusqu'au {FormeLigne.Date(p)}" : null, FormeLigne.Texte(r, "Creancier"), FormeLigne.DateDe(r, "Radiee") is { } x ? $"radiée le {FormeLigne.Date(x)}" : null),
        GroupeInscriptions, "AFaire", []) { Id = FormeLigne.Texte(r, "Cle") };

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (id.Length < 2 || id[0] is not ('I' or 'D') || !int.TryParse(id[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        var filtre = id[0] == 'I' ? "i.Id = @n" : "i.Id = (SELECT DMND_ID_INSCR FROM v2.DEMANDE WHERE DMND_ID_DMND = @n)";
        int inscription;
        int? creance;
        string nom, etat = "", libelle = "";
        await using (var r = await LectureV2.LireAsync(baseGreffe, $"SELECT i.Id, i.IdCreance, i.NumeroInscription, i.TypeInscription, {Debiteur} AS Debiteur FROM rec.Inscription AS i WHERE {filtre}", ct, new SqlParameter("@n", n)))
        {
            if (!await r.ReadAsync(ct)) return null;
            (inscription, creance) = (r.GetInt32(0), r["IdCreance"] is int c ? c : null);
            nom = $"Inscription {FormeLigne.Texte(r, "NumeroInscription")} ({FormeLigne.Texte(r, "TypeInscription")}) · {FormeLigne.Texte(r, "Debiteur")}";
        }
        if (id[0] == 'D')
            await using (var r = await LectureV2.LireAsync(baseGreffe, """
                SELECT d.DMND_ETAT_DEMANDE, e.R_ETATDEMAND_LIBELLE_ECRAN FROM v2.DEMANDE AS d LEFT JOIN v2.ETAT_DEMANDE AS e ON e.R_ETATDEMAND_VALEUR = d.DMND_ETAT_DEMANDE WHERE d.DMND_ID_DMND = @n
                """, ct, new SqlParameter("@n", n)))
                if (await r.ReadAsync(ct)) (etat, libelle) = (FormeLigne.Texte(r, "DMND_ETAT_DEMANDE"), FormeLigne.Texte(r, "R_ETATDEMAND_LIBELLE_ECRAN"));
        var ouverte = etat is not ("V" or "T" or "O");
        (DateTime? Date, string Texte) radiation = (null, "");
        await using (var r = await LectureV2.LireAsync(baseGreffe, "SELECT TOP (1) RDTTL_DATE_RADIATION, RDTTL_TEXTE_RADIATION FROM v2.RADIATION_TOTALE WHERE RDTTL_ID_INSCR = @i", ct, new SqlParameter("@i", inscription)))
            if (await r.ReadAsync(ct)) radiation = (r.GetDateTime(0), FormeLigne.Texte(r, "RDTTL_TEXTE_RADIATION"));
        return new FicheEcran(Procedure, id, nom, [.. await SectionsAsync(baseGreffe, inscription, creance, ouverte, radiation, ct)])
        {
            LectureSeule = !ouverte, Motif = ouverte ? null : $"Cette demande est close (« {libelle} ») : elle se relit. Cherchez l'inscription pour une nouvelle demande.",
        };
    }

    private protected abstract Task<List<SectionFiche>> SectionsAsync(SqlConnection cn, int inscription, int? creance, bool ouverte, (DateTime? Date, string Texte) radiation, CancellationToken ct);

    private protected static ChampFiche M(string libelle, string valeur, bool modifiable) => new(libelle, valeur) { Modifiable = modifiable };

    /// <summary>La décision et sa facture, partagées par la radiation et le renouvellement.</summary>
    private protected static IEnumerable<SectionFiche> Decision(bool ouverte, params string[] editions) =>
    [
        new(LecteurMentionsEnMarge.SectionDecision, [M(LecteurMentionsEnMarge.ChampDecision, "", ouverte), M(ReclamationRefusV2.ChampCodeMotif, "", ouverte), M(ReclamationRefusV2.ChampMotif, "", ouverte),
            M(ReclamationRefusV2.ChampDateReception, "", ouverte), M(EcrivainMentionsEnMarge.ChampRecommande, "", ouverte)]),
        new(FacturationV2.Etape, [M(FacturationV2.ChampClient, "", ouverte), M(FacturationV2.ChampExpedition, "", ouverte), M(FacturationV2.ChampReferences, "", ouverte), M(FacturationV2.ChampAttention, "", ouverte), M(FacturationV2.ChampCourriel, "", ouverte), M(FacturationV2.ChampArticles, "", ouverte), M(EcrivainMentionsEnMarge.SansFraisPostaux, "", ouverte), M(DemandeInscriptionV2.NePasFacturer, "", ouverte)]),
        new(EditionsRcsV2.Etape, [.. editions.Select(c => M(c, "", ouverte))]),
    ];
}

/// <summary>« Radier une inscription » : l'inscription en lecture (ETP_RECAP_INSCRIPTION), l'acte et le texte de la radiation, la décision.</summary>
internal sealed class LecteurRadiationInscription() : LecteurInscriptionsExistantes("PROC_RADINS", EcrivainRadiationInscription.Processus)
{
    private protected override async Task<List<SectionFiche>> SectionsAsync(SqlConnection cn, int inscription, int? creance, bool ouverte, (DateTime? Date, string Texte) radiation, CancellationToken ct) =>
    [
        new SectionFiche(EcrivainRadiationInscription.SectionRadiation,
        [
            .. new[] { ChampCodeActe, ChampDateActe, ChampAuteur, ChampLocalisation, ChampDateEnregistrement, ChampLieuEnregistrement }.Select(c => M(c, "", ouverte && radiation.Date is null)),
            M(EcrivainRadiationInscription.ChampTexte, radiation.Texte, ouverte && radiation.Date is null), new("Radiée le", FormeLigne.Date(radiation.Date)),
        ]),
        .. Decision(ouverte, SansLettreEnvoi, SansFacture, EcrivainRadiationInscription.SansCertificat, SansBordereau, SansLettreDecision, SansLettreRecommandee),
        .. await ContenuInscriptionV2.SectionsAsync(cn, inscription, creance, false,
            [ContenuInscriptionV2.Inscription, ContenuInscriptionV2.Creance, ContenuInscriptionV2.Creanciers, ContenuInscriptionV2.Debiteurs, ContenuInscriptionV2.Biens, ContenuInscriptionV2.Mentions, ContenuInscriptionV2.Commentaires], ct),
    ];
}

/// <summary>« Renouveler une inscription » : ce que la copie portera, à corriger avant de renouveler, puis la décision.</summary>
internal sealed class LecteurRenouvellementInscription() : LecteurInscriptionsExistantes("PROC_REN", EcrivainRenouvellementInscription.Processus)
{
    private protected override async Task<List<SectionFiche>> SectionsAsync(SqlConnection cn, int inscription, int? creance, bool ouverte, (DateTime? Date, string Texte) radiation, CancellationToken ct) =>
    [
        .. Decision(ouverte, SansLettreEnvoi, SansFacture, EcrivainMentionsEnMarge.SansCertificat, SansBordereau, SansLettreDecision, SansLettreRecommandee),
        .. await ContenuInscriptionV2.SectionsAsync(cn, inscription, creance, false, [ContenuInscriptionV2.Inscription], ct),
        .. await ContenuInscriptionV2.SectionsAsync(cn, inscription, creance, ouverte, EcrivainRenouvellementInscription.Listes, ct),
    ];
}

/// <summary>« Corriger une inscription » : tout ce qu'elle porte, et sa radiation.</summary>
internal sealed class LecteurCorrectionInscription() : LecteurInscriptionsExistantes("PROC_XINS", EcrivainCorrectionInscription.Processus)
{
    private protected override async Task<List<SectionFiche>> SectionsAsync(SqlConnection cn, int inscription, int? creance, bool ouverte, (DateTime? Date, string Texte) radiation, CancellationToken ct) =>
    [
        .. await ContenuInscriptionV2.SectionsAsync(cn, inscription, creance, ouverte, ContenuInscriptionV2.Toutes, ct),
        new SectionFiche(EcrivainCorrectionInscription.SectionRadiation,
        [
            M(EcrivainCorrectionInscription.ChampDate, FormeLigne.DateFiche(radiation.Date), ouverte), M(EcrivainCorrectionInscription.ChampTexte, radiation.Texte, ouverte),
            M(EcrivainCorrectionInscription.ChampSupprimer, "", ouverte && radiation.Date is not null),
        ]),
        new SectionFiche(EditionsRcsV2.Etape, [M(SansRecepisse, "", ouverte)]),
        new SectionFiche(FacturationV2.Etape, [M(FacturationV2.ChampClient, "", ouverte), M(FacturationV2.ChampReferences, "", ouverte)]),
    ];
}
