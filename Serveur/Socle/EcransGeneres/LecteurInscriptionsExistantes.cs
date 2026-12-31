using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransGeneres.EcrivainInscriptionsEndettement;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA LISTE COMMUNE des écrans qui agissent sur une inscription existante : radier, renouveler, corriger (PROC_RADINS, PROC_REN, PROC_XINS) et les mentions en marge (PROC_MMA).
/// Lot 11 du plan-9ec7f16d, 23/12/2026 ; en colonnes, et les inscriptions en vigueur d'abord, au lot 4 du plan-502d009e, 30/12/2026.
/// SANS RECHERCHE : les inscriptions EN VIGUEUR (« I&lt;id&gt; ») -- ni radiées, ni périmées à la date de fraîcheur des inscriptions, une inscription sans péremption comprise --, et, dans leur
/// groupe à elles, les demandes de l'écran. RIG v2 ouvre un champ vide et sa recherche RECH_INS : la liste remplace le numéro à connaître.
/// UNE RECHERCHE (numéro, débiteur, SIREN, créancier) : les mêmes, plus l'inscription dont le numéro est tapé en entier, radiée ou périmée : sa fiche s'ouvre et dit pourquoi elle ne
/// se traite pas. Là où RIG v2 admet une inscription radiée ou périmée (corriger, mentionner), la recherche les rend toutes.
/// </summary>
internal static class ListeInscriptions
{
    internal const string GroupeDemandes = "Demandes", GroupeInscriptions = "Inscriptions";
    internal const string CritereNumero = "Numéro d'inscription", CritereDebiteur = "Débiteur", CritereSiren = "SIREN du débiteur", CritereCreancier = "Créancier";
    internal static readonly string[] Criteres = [CritereNumero, CritereDebiteur, CritereSiren, CritereCreancier];

    /// <summary>L'état d'une inscription que son écran ne traite plus, à côté de « En vigueur » (AFaire).</summary>
    internal const string Radiee = "Radiee", Perimee = "Perimee";

    /// <param name="Processus">Le code des demandes de l'écran.</param>
    internal sealed record Reglage(string Processus)
    {
        /// <summary>Ne montrer que ce qui se renouvelle, la péremption la plus proche d'abord (PROC_REN).</summary>
        public bool ARenouveler { get; init; }

        /// <summary>La recherche rend aussi les inscriptions radiées et périmées (corriger, mentionner).</summary>
        public bool ChercheToutes { get; init; }

        /// <summary>L'identifiant d'une demande : « D&lt;id&gt; », ou son numéro nu (les mentions en marge).</summary>
        public string PrefixeDemande { get; init; } = "D";

        /// <summary>Les autres traitements dont l'écran montre aussi les demandes, à leur nom clair (les jugements définitifs, parmi les mentions en marge).</summary>
        public IReadOnlyDictionary<string, string> Aussi { get; init; } = new Dictionary<string, string>();
    }

    private const string EstRadiee = "EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS x WHERE x.IdSurete = i.Id AND x.Nature = N'Radiation')";

    private const string Colonnes = "i.Id, i.NumeroInscription, i.TypeSurete, i.DateInscription, i.DatePeremption, i.MontantTotal, i.Monnaie";

    /// <summary>Le type et la monnaie en clair, le premier débiteur et le premier créancier de l'inscription « i ».</summary>
    private static readonly string EnClair = $"""
        t.Libelle AS TypeClair, COALESCE(NULLIF(m.LibelleAbrege, ''), i.Monnaie) AS MonnaieClaire,
        (SELECT TOP (1) {LecteurRechercheInscriptions.Nom("b")} FROM rcs.PartieSureteNommee AS b WHERE b.IdSurete = i.Id AND b.Qualite = N'Debiteur' ORDER BY b.Ordre, b.Id) AS Debiteur,
        (SELECT TOP (1) {LecteurRechercheInscriptions.Nom("c")} FROM rcs.PartieSureteNommee AS c WHERE c.IdSurete = i.Id AND c.Qualite = N'Creancier' ORDER BY c.Ordre, c.Id) AS Creancier
        """;

    /// <summary>Le bateau grevé par l'inscription « i » : « navire LE GOÉLAND (AB1234) ».</summary>
    private static readonly string Bateau = $"""
        (SELECT CASE WHEN {LecteurBateaux.EstNavire("b")} = 1 THEN CONCAT(N'navire ', b.Nom, N' (', b.NumeroEnregistrement, N')') ELSE CONCAT(N'bateau ', b.Nom, N' (', b.Abrege, N')') END FROM rcs.Navire AS b WHERE b.Id = i.IdNavire)
        """;

    private const string Jointures = "LEFT JOIN rcs.TypeSurete AS t ON t.Code = i.TypeSurete LEFT JOIN ref.Monnaie AS m ON m.Code = i.Monnaie";

    internal static async Task<LignesLues> LireAsync(SqlConnection cn, Reglage reglage, RechercheEcran? recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var (filtres, demandes) = (Filtres(recherche, false), Filtres(recherche, true));
        var fraicheur = await DemandeInscriptionV2.FraicheurAsync(LecteurRechercheInscriptions.Hors(cn), ct) ?? aujourdhui.Date;
        var enVigueur = $"NOT {EstRadiee} AND (i.DatePeremption IS NULL OR i.DatePeremption >= @f)";
        if (reglage.ARenouveler) enVigueur += $" AND i.EstRenouvelable = 1 AND i.TypeSurete <> '{TypeTresor}' AND NOT EXISTS (SELECT 1 FROM rcs.Surete AS s WHERE s.IdSuretePrecedente = i.Id)";
        // Le numéro tapé en entier désigne UNE inscription : elle se montre toujours, son état dit pourquoi elle ne se traite pas.
        var exact = recherche?.Critere(CritereNumero) ?? recherche?.Texte?.Trim();
        var choisies = filtres.Vide ? enVigueur : reglage.ChercheToutes ? "1 = 1" : $"({enVigueur} OR i.NumeroInscription = @exact)";
        var ordre = reglage.ARenouveler ? "CASE WHEN i.DatePeremption IS NULL THEN 1 ELSE 0 END, i.DatePeremption, i.Id" : "i.DateInscription DESC, i.Id DESC";
        SqlParameter[] Communs() => [new("@plafond", plafond), new("@f", System.Data.SqlDbType.Date) { Value = fraicheur }, new("@exact", CriteresConsultation.Numero(exact ?? "")), new("@p", reglage.Processus)];
        var inscriptions = await LectureEcran.LireAsync(cn, $"""
            SELECT {Colonnes}, i.DateRadiation, i.EstRadiee, i.Total, {EnClair}
            FROM (SELECT TOP (@plafond) i.*, CASE WHEN {EstRadiee} THEN 1 ELSE 0 END AS EstRadiee, (SELECT MAX(x.DateEffet) FROM rcs.FormaliteSurete AS x WHERE x.IdSurete = i.Id AND x.Nature = N'Radiation') AS DateRadiation,
                         COUNT(*) OVER () AS Total FROM rcs.Surete AS i WHERE {choisies}{filtres.EnSuite} ORDER BY {ordre}) AS i {Jointures}
            ORDER BY {ordre}
            """, r => Inscription(r, fraicheur), ct, filtres.Parametres(Communs()));
        var demandees = await LectureEcran.LireAsync(cn, $"""
            SELECT TOP (@plafond) {Colonnes}, d.Id AS IdDemande, d.Nom, d.CodeFonction, d.NumeroDemande, d.Etat, d.EstEnCours, d.CreeLe, e.Libelle AS EtatLibelle, COUNT(*) OVER () AS Total, {EnClair}
            FROM rcs.DemandeLiee AS d JOIN rcs.Surete AS i ON i.Id = d.IdSurete LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat {Jointures}
            WHERE d.CodeFonction IN (@p{string.Concat(reglage.Aussi.Keys.Select(c => $", '{c}'"))}) AND d.Etat NOT IN ('X', 'T'){demandes.EnSuite}
            ORDER BY CASE WHEN d.Etat IN ('N', 'W') THEN 0 ELSE 1 END, d.CreeLe DESC, d.Id DESC
            """, r => Demande(r, reglage), ct, demandes.Parametres(Communs()));
        return new LignesLues([.. inscriptions.Lignes, .. demandees.Lignes], inscriptions.Total + demandees.Total)
        {
            TotalParGroupe = new Dictionary<string, int> { [GroupeInscriptions] = inscriptions.Total, [GroupeDemandes] = demandees.Total },
        };
    }

    private static FiltresRecherche Filtres(RechercheEcran? recherche, bool demande)
    {
        var f = new FiltresRecherche();
        if (recherche is null) return f;
        static string Siren(string p) => LecteurRechercheInscriptions.Partie("Debiteur", $"b.Siren LIKE {p}");
        if (recherche.Texte?.Trim() is { Length: > 0 } texte)
            f.Ajouter($"i.NumeroInscription LIKE @texteNumero OR {LecteurRechercheInscriptions.ParNom("Debiteur", "@texte")} OR {LecteurRechercheInscriptions.ParNom("Creancier", "@texte")} OR {Siren("@texteNumero")}" +
                (demande ? " OR d.NumeroDemande LIKE @texteNumero" : ""), ("@texte", FormeLigne.Contient(texte)), ("@texteNumero", FormeLigne.Contient(CriteresConsultation.Numero(texte))));
        if (recherche.Critere(CritereNumero) is { } numero) f.Ajouter("i.NumeroInscription LIKE @numero", ("@numero", FormeLigne.Contient(CriteresConsultation.Numero(numero))));
        if (recherche.Critere(CritereDebiteur) is { } debiteur) f.Ajouter(LecteurRechercheInscriptions.ParNom("Debiteur", "@debiteur"), ("@debiteur", FormeLigne.Contient(debiteur)));
        if (recherche.Critere(CritereSiren) is { } siren) f.Ajouter(Siren("@siren"), ("@siren", FormeLigne.Contient(CriteresConsultation.Numero(siren))));
        if (recherche.Critere(CritereCreancier) is { } creancier) f.Ajouter(LecteurRechercheInscriptions.ParNom("Creancier", "@creancier"), ("@creancier", FormeLigne.Contient(creancier)));
        return f;
    }

    /// <summary>Les cellules d'une ligne, aux colonnes du descripteur : numéro, type, débiteur, créancier, montant, date, péremption.</summary>
    private static LigneLue Ligne(SqlDataReader r, string nom, string id, string groupe, string etat, params string?[] precisions)
    {
        var type = LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "TypeClair"), FormeLigne.Texte(r, "TypeSurete"));
        var montant = CriteresConsultation.Decimal(r, "MontantTotal");
        return new LigneLue(nom, FormeLigne.Joindre([$"Inscription {FormeLigne.Texte(r, "NumeroInscription")}", type, .. precisions]), groupe, etat, [])
        {
            Id = id,
            Valeurs = [FormeLigne.Texte(r, "NumeroInscription"), type, FormeLigne.Texte(r, "Debiteur") is { Length: > 0 } debiteur ? debiteur : "Sans débiteur", FormeLigne.Texte(r, "Creancier"),
                FormeLigne.Texte(r, "Monnaie") is "EUR" ? CriteresConsultation.MontantFiche(montant) : LecteurRechercheInscriptions.Montant(montant, FormeLigne.Texte(r, "MonnaieClaire")),
                FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateInscription")), FormeLigne.DateFiche(FormeLigne.DateDe(r, "DatePeremption"))],
            Filtres = new Dictionary<string, string> { ["Type"] = type },
        };
    }

    private static LigneLue Inscription(SqlDataReader r, DateTime fraicheur)
    {
        var (radiee, radiation, peremption) = (Convert.ToInt32(r["EstRadiee"], CultureInfo.InvariantCulture) == 1, FormeLigne.DateDe(r, "DateRadiation"), FormeLigne.DateDe(r, "DatePeremption"));
        return Ligne(r, FormeLigne.Texte(r, "Debiteur") is { Length: > 0 } nom ? nom : "Sans débiteur", $"I{Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture)}", GroupeInscriptions,
            radiee ? Radiee : peremption < fraicheur ? Perimee : "AFaire", $"du {FormeLigne.Date(FormeLigne.DateDe(r, "DateInscription"))}",
            peremption is null ? "sans péremption" : $"{(peremption < fraicheur ? "périmée le" : "jusqu'au")} {FormeLigne.Date(peremption)}", FormeLigne.Texte(r, "Creancier"),
            radiee ? $"radiée le {FormeLigne.Date(radiation)}" : null);
    }

    private static LigneLue Demande(SqlDataReader r, Reglage reglage)
        => Ligne(r, FormeLigne.Texte(r, "Debiteur") is { Length: > 0 } nom ? nom : "Sans débiteur", $"{reglage.PrefixeDemande}{Convert.ToInt32(r["IdDemande"], CultureInfo.InvariantCulture)}", GroupeDemandes,
            EtatDemande(FormeLigne.Texte(r, "Etat"), r["EstEnCours"] is true),
            reglage.Aussi.GetValueOrDefault(FormeLigne.Texte(r, "CodeFonction"))?.ToLowerInvariant(), $"demande {FormeLigne.Texte(r, "NumeroDemande")} du {FormeLigne.Date(FormeLigne.DateDe(r, "CreeLe"))}", FormeLigne.Texte(r, "EtatLibelle").ToLowerInvariant());

    /// <summary>L'état d'une demande : validée (V), refusée (O), réclamée ou en attente (N, W), sinon en cours -- « En vigueur » (AFaire) ne se dit que d'une inscription.</summary>
    internal static string EtatDemande(string etat, bool enCours) => enCours ? "EnCours" : etat switch { "V" or "T" => "Validee", "O" => "Rejetee", "N" or "W" => "EnAttente", _ => "EnCours" };

    /// <summary>L'inscription visée, dite en clair au-dessus de la fiche : elle reste visible pendant tout le geste.</summary>
    internal static async Task<Visee?> ViseeAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(cn, $"SELECT {Colonnes}, {EnClair}, {Bateau} AS Bateau FROM rcs.Surete AS i {Jointures} WHERE i.Id = @i", ct, new SqlParameter("@i", id));
        if (!await r.ReadAsync(ct)) return null;
        var type = LecteurRechercheInscriptions.Clair(FormeLigne.Texte(r, "TypeClair"), FormeLigne.Texte(r, "TypeSurete"));
        var (debiteur, creancier, montant) = (FormeLigne.Texte(r, "Debiteur"), FormeLigne.Texte(r, "Creancier"), CriteresConsultation.Decimal(r, "MontantTotal"));
        return new Visee(FormeLigne.Texte(r, "NumeroInscription"), FormeLigne.Texte(r, "TypeSurete"), type, debiteur, FormeLigne.Joindre(type, FormeLigne.Texte(r, "Bateau"),
            creancier.Length > 0 ? $"au profit de {creancier}" : null, montant is null ? null : LecteurRechercheInscriptions.Montant(montant, FormeLigne.Texte(r, "Monnaie") is "EUR" ? "€" : FormeLigne.Texte(r, "MonnaieClaire")),
            $"du {FormeLigne.Date(FormeLigne.DateDe(r, "DateInscription"))}", FormeLigne.DateDe(r, "DatePeremption") is { } p ? $"péremption le {FormeLigne.Date(p)}" : "sans péremption"));
    }

    internal sealed record Visee(string Numero, string Type, string TypeClair, string Debiteur, string Precisions)
    {
        public string Nom => $"Inscription {Numero} · {(Debiteur.Length > 0 ? Debiteur : "sans débiteur")}";
    }

    /// <summary>La nature d'une demande close, relue : « Cette demande est close (« Validée ») ».</summary>
    internal static string Close(string libelle) => $"cette demande est close (« {libelle} »), elle se relit. Pour une nouvelle demande, choisissez l'inscription dans la liste";

    /// <summary>Un motif de RIG v2 (« Inscription radiée le… ») dans la phrase de la fiche (« Fiche en lecture seule : inscription radiée le… »).</summary>
    internal static string EnPhrase(string motif) => (motif.Length == 0 ? motif : char.ToLowerInvariant(motif[0]) + motif[1..]).TrimEnd('.');
}

/// <summary>
/// LA FICHE de « Radier », « Renouveler » et « Corriger une inscription » (PROC_RADINS, PROC_REN, PROC_XINS). Lot 11 du plan-9ec7f16d, 23/12/2026.
/// OUVERTE DÉJÀ REMPLIE sur une inscription : son identifiant est « I&lt;id de rcs.Surete&gt; », dans le groupe « Inscriptions » (OuvertureEcran(procédure, GroupeInscriptions, "I…", nom)). Une demande
/// réclamée ou en attente se reprend par sa ligne (« D&lt;id&gt; »), une demande close se relit.
/// Une inscription que l'écran ne traite pas (radiée, périmée, demande en cours...) s'ouvre en lecture seule, avec le refus que l'écrivain lui opposerait.
/// </summary>
internal abstract class LecteurInscriptionsExistantes(string procedure, string processus) : IRechercheEcran, IFicheEcran, IChoixEcran
{
    public string Procedure { get; } = procedure;

    internal const string GroupeDemandes = ListeInscriptions.GroupeDemandes, GroupeInscriptions = ListeInscriptions.GroupeInscriptions;

    public IReadOnlyCollection<string> Criteres => ListeInscriptions.Criteres;

    private protected virtual ListeInscriptions.Reglage Reglage { get; } = new(processus);

    /// <summary>Les refus d'entrée de l'écran : l'inscription doit être en vigueur, elle doit se renouveler.</summary>
    private protected abstract (bool EnVigueur, bool Renouvelable) Entree { get; }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => ListeInscriptions.LireAsync(baseGreffe, Reglage, null, aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ListeInscriptions.LireAsync(baseGreffe, Reglage, recherche, aujourdhui, plafond, ct);

    public Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct) => ReglesInscription.ChoixExistantesAsync(baseGreffe, ct);

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (id.Length < 2 || id[0] is not ('I' or 'D') || !int.TryParse(id[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        var lire = LecteurRechercheInscriptions.Hors(baseGreffe);
        var (inscription, demande, etat, libelle) = (n, 0, "", "");
        if (id[0] == 'D')
            await using (var r = await lire($"""
                SELECT d.IdSurete, d.Etat, e.Libelle AS EtatLibelle FROM rcs.DemandeLiee AS d LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat WHERE d.Id = @n AND d.IdSurete IS NOT NULL
                """, ct, new SqlParameter("@n", n)))
            {
                if (!await r.ReadAsync(ct)) return null;
                (inscription, demande, etat, libelle) = (r.GetInt32(0), n, FormeLigne.Texte(r, "Etat"), FormeLigne.Texte(r, "EtatLibelle"));
            }
        if (await DemandeInscriptionV2.LireAsync(lire, inscription, false, ct) is not { } i || await ListeInscriptions.ViseeAsync(baseGreffe, inscription, ct) is not { } visee) return null;
        var motif = etat is "V" or "T" or "O" ? ListeInscriptions.Close(libelle)
            : await EtatMaritimeV2.RefusAsync(lire, i, Entree.EnVigueur ? EtatMaritimeV2.Geste.Radier : EtatMaritimeV2.Geste.Modifier, ct) is { } attente ? ListeInscriptions.EnPhrase(attente)
            : Entree.Renouvelable && i.Type == TypeTresor ? "une inscription du Trésor se renouvelle en saisissant la nouvelle, dans « Saisir une inscription »"
            : await DemandeInscriptionV2.RefusEntreeAsync(lire, i, demande, Entree.EnVigueur && etat != "N", Entree.Renouvelable, DemandeInscriptionV2.LibelleTraitement, ct) is { } refus ? ListeInscriptions.EnPhrase(refus) : null;
        var travail = await EcrivainMentionsEnMarge.DateTravailAsync(lire, maintenant, ct);
        (DateTime? Date, string Texte) radiation = (null, "");
        await using (var r = await lire("SELECT TOP (1) DateEffet, Texte FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'Radiation' ORDER BY Ordre", ct, new SqlParameter("@i", inscription)))
            if (await r.ReadAsync(ct)) radiation = (r.IsDBNull(0) ? null : r.GetDateTime(0), FormeLigne.Texte(r, "Texte"));
        var (sections, effet) = await SectionsAsync(baseGreffe, i, visee, motif is null, radiation, travail, ct);
        return new FicheEcran(Procedure, id, visee.Nom, [.. sections]) { LectureSeule = motif is not null, Motif = motif, Precisions = visee.Precisions, Effet = motif is null ? effet : null };
    }

    /// <summary>Les sections de la fiche, et ce que l'enregistrement fera, annoncé avant de valider.</summary>
    private protected abstract Task<(List<SectionFiche> Sections, string Effet)> SectionsAsync(SqlConnection cn, DemandeInscriptionV2.Inscription i, ListeInscriptions.Visee visee, bool ouverte,
        (DateTime? Date, string Texte) radiation, DateTime travail, CancellationToken ct);

    private protected static ChampFiche M(string libelle, string valeur, bool modifiable) => new(libelle, valeur) { Modifiable = modifiable };

    /// <summary>La décision et sa facture, partagées par la radiation et le renouvellement.</summary>
    private protected static IEnumerable<SectionFiche> Decision(bool ouverte, params string[] editions) =>
    [
        new(LecteurMentionsEnMarge.SectionDecision, [M(LecteurMentionsEnMarge.ChampDecision, "", ouverte), M(ReclamationRefusV2.ChampCodeMotif, "", ouverte), M(ReclamationRefusV2.ChampMotif, "", ouverte),
            M(ReclamationRefusV2.ChampDateReception, "", ouverte), M(EcrivainMentionsEnMarge.ChampRecommande, "", ouverte), M(EcrivainInscriptionsEndettement.ChampDemandeRsm, "", ouverte)]),
        new(FacturationV2.Etape, [M(FacturationV2.ChampClient, "", ouverte), M(FacturationV2.ChampExpedition, "", ouverte), M(FacturationV2.ChampReferences, "", ouverte), M(FacturationV2.ChampAttention, "", ouverte), M(FacturationV2.ChampCourriel, "", ouverte), M(FacturationV2.ChampArticles, "", ouverte), M(EcrivainMentionsEnMarge.SansFraisPostaux, "", ouverte), M(DemandeInscriptionV2.NePasFacturer, "", ouverte)]),
        new(EditionsRcsV2.Etape, [.. editions.Select(c => M(c, "", ouverte))]),
    ];
}

/// <summary>« Radier une inscription » : l'inscription en lecture (ETP_RECAP_INSCRIPTION), l'acte et le texte de la radiation, la décision.</summary>
internal sealed class LecteurRadiationInscription() : LecteurInscriptionsExistantes("PROC_RADINS", EcrivainRadiationInscription.Processus)
{
    private protected override (bool EnVigueur, bool Renouvelable) Entree => (true, false);

    private protected override async Task<(List<SectionFiche> Sections, string Effet)> SectionsAsync(SqlConnection cn, DemandeInscriptionV2.Inscription i, ListeInscriptions.Visee visee, bool ouverte,
        (DateTime? Date, string Texte) radiation, DateTime travail, CancellationToken ct)
    {
        var saisie = ouverte && radiation.Date is null;
        return ([
            new SectionFiche(EcrivainRadiationInscription.SectionRadiation,
            [
                M(ChampCodeActe, "", saisie) with { ListeDeCodes = $"{ReglesInscription.MotifsRadiation} {i.Type}" },
                .. new[] { ChampDateActe, ChampAuteur, ChampLocalisation, ChampDateEnregistrement, ChampLieuEnregistrement }.Select(c => M(c, "", saisie)),
                M(EcrivainRadiationInscription.ChampTexte, radiation.Texte, saisie), new(EcrivainRadiationInscription.ChampRadieeLe, FormeLigne.Date(radiation.Date)),
            ]),
            .. Decision(ouverte, SansLettreEnvoi, SansFacture, EcrivainRadiationInscription.SansCertificat, SansBordereau, SansLettreDecision, SansLettreRecommandee),
            .. await ContenuInscriptionV2.SectionsAsync(cn, i.Id, false,
                [ContenuInscriptionV2.Inscription, ContenuInscriptionV2.Creance, ContenuInscriptionV2.Creanciers, ContenuInscriptionV2.Debiteurs, ContenuInscriptionV2.Biens, ContenuInscriptionV2.Mentions, ContenuInscriptionV2.Commentaires], ct),
        ], $"Décision « {EcrivainRadiationInscription.Radier} » : toute l'inscription {i.Numero} est radiée au {FormeLigne.Date(travail)}. Éditions produites : la lettre d'envoi, la facture, le certificat de radiation et le bordereau de numérisation.");
    }
}

/// <summary>« Renouveler une inscription » : ce que la copie portera, à corriger avant de renouveler, puis la décision.</summary>
internal sealed class LecteurRenouvellementInscription() : LecteurInscriptionsExistantes("PROC_REN", EcrivainRenouvellementInscription.Processus)
{
    private protected override ListeInscriptions.Reglage Reglage { get; } = new(EcrivainRenouvellementInscription.Processus) { ARenouveler = true };
    private protected override (bool EnVigueur, bool Renouvelable) Entree => (true, true);

    private protected override async Task<(List<SectionFiche> Sections, string Effet)> SectionsAsync(SqlConnection cn, DemandeInscriptionV2.Inscription i, ListeInscriptions.Visee visee, bool ouverte,
        (DateTime? Date, string Texte) radiation, DateTime travail, CancellationToken ct)
    {
        var neuve = new List<SectionFiche>();
        var effet = "";
        if (ouverte)
        {
            var code = await EcrivainRenouvellementInscription.TypeNeufAsync(LecteurRechercheInscriptions.Hors(cn), i, ct);
            var type = (await ReglesInscription.TypesAsync(cn, null, travail, code, ct)).FirstOrDefault(t => t.Code == code);
            var peremption = EcrivainRenouvellementInscription.Peremption(travail, type?.Reglages.GetValueOrDefault("NbAnneeDeValidite"), type?.Reglages.GetValueOrDefault("NbMoisDeValidite"));
            var clair = LecteurRechercheInscriptions.Clair(type?.Libelle ?? "", code);
            var jusque = peremption is { } p ? FormeLigne.Date(p) : "";
            neuve.Add(new SectionFiche(EcrivainRenouvellementInscription.SectionNouvelle,
            [
                new("Type", clair + (code == i.Type ? "" : $" (l'ancien type, {visee.TypeClair.ToLowerInvariant()}, ne se prend plus)")), new("Date d'inscription", FormeLigne.Date(travail)),
                new("Nouvelle péremption", jusque.Length > 0 ? jusque : "Sans péremption : la durée de ce type n'est pas réglée"), new("Ancienne inscription", $"{i.Numero}, radiée par caducité au {FormeLigne.Date(travail)}"),
            ]));
            effet = $"Décision « {EcrivainRenouvellementInscription.Renouveler} » : une nouvelle inscription est créée ({clair.ToLowerInvariant()}){(jusque.Length > 0 ? $", valable jusqu'au {jusque}" : "")}, et {i.Numero} est radiée par caducité au {FormeLigne.Date(travail)}. " +
                    "Éditions produites : la lettre d'envoi, la facture, le certificat de mention en marge et le bordereau de numérisation.";
        }
        // Radiée ou périmée : rien ne sera créé, la section le dit au lieu de « Non lu dans la base par la V3 » (vu à l'écran le 31/12/2026).
        else neuve.Add(new SectionFiche(EcrivainRenouvellementInscription.SectionNouvelle,
            [new("Type", ""), new("Date d'inscription", ""), new("Nouvelle péremption", ""), new("Ancienne inscription", $"{i.Numero}, qui ne se renouvelle plus")]));
        return ([
            .. neuve,
            .. Decision(ouverte, SansLettreEnvoi, SansFacture, EcrivainMentionsEnMarge.SansCertificat, SansBordereau, SansLettreDecision, SansLettreRecommandee),
            .. await ContenuInscriptionV2.SectionsAsync(cn, i.Id, false, [ContenuInscriptionV2.Inscription], ct),
            .. await ContenuInscriptionV2.SectionsAsync(cn, i.Id, ouverte, EcrivainRenouvellementInscription.Listes, ct),
        ], effet);
    }
}

/// <summary>« Corriger une inscription » : tout ce qu'elle porte, et sa radiation.</summary>
internal sealed class LecteurCorrectionInscription() : LecteurInscriptionsExistantes("PROC_XINS", EcrivainCorrectionInscription.Processus)
{
    private protected override ListeInscriptions.Reglage Reglage { get; } = new(EcrivainCorrectionInscription.Processus) { ChercheToutes = true };
    private protected override (bool EnVigueur, bool Renouvelable) Entree => (false, false);

    private protected override async Task<(List<SectionFiche> Sections, string Effet)> SectionsAsync(SqlConnection cn, DemandeInscriptionV2.Inscription i, ListeInscriptions.Visee visee, bool ouverte,
        (DateTime? Date, string Texte) radiation, DateTime travail, CancellationToken ct) =>
    ([
        .. await ContenuInscriptionV2.SectionsAsync(cn, i.Id, ouverte, ContenuInscriptionV2.Toutes, ct),
        new SectionFiche(EcrivainCorrectionInscription.SectionRadiation,
        [
            M(EcrivainCorrectionInscription.ChampDate, FormeLigne.DateFiche(radiation.Date), ouverte), M(EcrivainCorrectionInscription.ChampTexte, radiation.Texte, ouverte),
            M(EcrivainCorrectionInscription.ChampSupprimer, "", ouverte && radiation.Date is not null),
        ]),
        new SectionFiche(EditionsRcsV2.Etape, [M(SansRecepisse, "", ouverte)]),
        new SectionFiche(FacturationV2.Etape, [M(FacturationV2.ChampClient, "", ouverte), M(FacturationV2.ChampReferences, "", ouverte)]),
    ], $"« Enregistrer » corrige l'inscription {i.Numero} sur place : seuls les champs changés sont écrits, son numéro et son type restent. Édition produite : le récépissé de correction, sans facture.");
}
