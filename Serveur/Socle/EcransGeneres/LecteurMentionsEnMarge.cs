using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Mentions en marge » (PROC_MMA) : porter une mention sur une inscription, par un choix dans la liste des inscriptions. Lot 3 du plan « RIG v3 100 % fonctionnel », 26/11/2026 ; repris au lot 4 du
/// plan-502d009e, 30/12/2026 : l'agent part de l'INSCRIPTION, plus d'une demande créée d'avance.
/// SOURCE (ancien RIG) : PROC_MMA (D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions\PROC_MMA, fiche proc_mma.md), une demande MMA sur UNE inscription (PROC_MMA.cs:56-58).
///
/// LA LISTE : ListeInscriptions (LecteurInscriptionsExistantes.cs), les inscriptions en vigueur puis, dans leur groupe, les demandes de mention et de jugement définitif. RIG v2 mentionne aussi
/// une inscription radiée ou périmée : la recherche les rend.
/// LA FICHE s'ouvre sur « I&lt;id de rcs.Surete&gt; » (la demande naît à l'enregistrement) ou sur l'identifiant d'une demande : ouverte, elle se décide ; close, elle se relit. Le type de mention se
/// choisit parmi ceux que le type d'inscription admet et propose son texte (OPE_MENTION_MARGINALE), les mentions déjà portées se lisent à côté, le bateau, les débiteurs, les biens et la créance
/// de l'inscription aussi (PROC_MMA.cs:72-84). « Jugement définitif » : JugementDefinitifV2.cs.
/// </summary>
internal sealed class LecteurMentionsEnMarge : IRechercheEcran, IFicheEcran, IChoixEcran
{
    public string Procedure => "PROC_MMA";

    /// <summary>Le groupe des demandes : « Rechercher une inscription » y ouvre celle qui attend.</summary>
    internal const string Autres = ListeInscriptions.GroupeDemandes;

    /// <summary>Les sections et champs de la fiche, aux titres et libelles du descripteur (ModifierAffaire.cs).</summary>
    internal const string SectionMention = "Mention en marge", SectionBateau = "Bateau", SectionDebiteursBiens = "Débiteurs et biens",
                          SectionCreance = "Créance", SectionDecision = "Décision";

    internal const string ChampType = "Type de mention", ChampMention = "Mention marginale", ChampDate = "Date de la mention",
                          ChampPortees = "Mentions déjà portées", ChampHorsCertificat = "Ne pas éditer dans le certificat", ChampBateau = "Données du bateau", ChampDebiteurs = "Débiteurs",
                          ChampBiens = "Biens concernés", ChampCreance = "Créance ou endettement", ChampDecision = "Décision";

    /// <summary>Les montants au format de l'ecran (« 72 512,78 »), comme CriteresConsultation.Euros.</summary>
    private static readonly NumberFormatInfo FormatMontant = new() { NumberGroupSeparator = " ", NumberDecimalSeparator = ",", NumberGroupSizes = [3] };

    /// <summary>Le montant total d'une creance et sa monnaie (« 72 512,78 EUR ») ; vide sans montant.</summary>
    internal static string Creance(decimal? montant, string monnaie)
        => montant is { } m ? $"{m.ToString("N2", FormatMontant)} {monnaie}".TrimEnd() : "";

    private static readonly ListeInscriptions.Reglage Reglage = new("MMA")
    {
        ChercheToutes = true, PrefixeDemande = "", Aussi = JugementDefinitifV2.Tous.ToDictionary(j => j.Processus, j => j.Geste),
    };

    public IReadOnlyCollection<string> Criteres => ListeInscriptions.Criteres;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct) => ListeInscriptions.LireAsync(baseGreffe, Reglage, null, aujourdhui, plafond, ct);

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ListeInscriptions.LireAsync(baseGreffe, Reglage, recherche, aujourdhui, plafond, ct);

    public Task<ChoixEcran> LireChoixAsync(SqlConnection baseGreffe, string demande, string dossier, CancellationToken ct) => ReglesInscription.ChoixExistantesAsync(baseGreffe, ct);

    /// <summary>L'issue d'une demande CLOSE dans la liste « Décision » du descripteur (V, T, O) ; vide pour une demande ouverte -- une demande
    /// reclamee ou en attente attend sa nouvelle decision (lot 12 du plan-0b5d53ce : la valider, la reclamer de nouveau, la refuser).</summary>
    private static string Decision(string etatDemande) => etatDemande switch
    {
        "V" or "T" => "Valider", "O" => "Refuser", _ => "",
    };

    /// <summary>Le dernier motif de l'evenement attendu de la demande (EIMQPIE, ReclamationRefusV2) : son code et son texte, vides sans motif.</summary>
    private static async Task<(string Code, string Texte)> DernierMotifAsync(SqlConnection baseGreffe, int idDemande, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT TOP (1) m.Motif, m.Texte FROM rcs.Reclamation AS e JOIN rcs.ReclamationMotif AS m ON m.IdReclamation = e.Id
            WHERE e.IdDemande = @d AND e.TypeReclamation = 'EIMQPIE' ORDER BY m.Id DESC
            """, ct, new SqlParameter("@d", idDemande));
        return await r.ReadAsync(ct) ? (FormeLigne.Texte(r, "Motif"), FormeLigne.Texte(r, "Texte")) : ("", "");
    }

    // ------------------------------------------------------------------ LA FICHE

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        var parInscription = id.StartsWith('I');
        if (!int.TryParse(parInscription ? id[1..] : id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        var lire = LecteurRechercheInscriptions.Hors(baseGreffe);
        // Une demande : son état, et la mention qu'elle a portée (sa formalité).
        var (inscription, demande, etat, libelle, typePorte, textePorte, datePortee, horsCertificat) = (n, 0, "", "", "", "", "", false);
        if (!parInscription)
            await using (var r = await lire($"""
                SELECT d.IdSurete, d.Etat, e.Libelle AS EtatLibelle, m.TypeMention, m.Texte, m.DateEffet, m.EstEditee FROM rcs.DemandeLiee AS d LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat
                LEFT JOIN rcs.FormaliteSurete AS m ON m.Id = d.IdFormaliteSurete AND m.Nature = N'Mention'
                WHERE d.Id = @n AND d.IdSurete IS NOT NULL AND d.CodeFonction IN ('MMA'{string.Concat(JugementDefinitifV2.Tous.Select(j => $", '{j.Processus}'"))})
                """, ct, new SqlParameter("@n", n)))
            {
                if (!await r.ReadAsync(ct)) return null;
                (inscription, demande, etat, libelle) = (r.GetInt32(0), n, FormeLigne.Texte(r, "Etat"), FormeLigne.Texte(r, "EtatLibelle"));
                (typePorte, textePorte, datePortee, horsCertificat) = (FormeLigne.Texte(r, "TypeMention"), FormeLigne.Texte(r, "Texte"), FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateEffet")), r["EstEditee"] is true);
            }
        if (await DemandeInscriptionV2.LireAsync(lire, inscription, false, ct) is not { } i || await ListeInscriptions.ViseeAsync(baseGreffe, inscription, ct) is not { } visee) return null;
        var motif = etat is "V" or "T" or "O" ? ListeInscriptions.Close(libelle)
            : !parInscription ? null
            : await EtatMaritimeV2.RefusAsync(lire, i, EtatMaritimeV2.Geste.Modifier, ct) is { } attente ? ListeInscriptions.EnPhrase(attente)
            : await DemandeInscriptionV2.RefusEntreeAsync(lire, i, 0, false, false, DemandeInscriptionV2.LibelleTraitement, ct) is { } refus ? ListeInscriptions.EnPhrase(refus) : null;
        var ouverte = motif is null;
        var travail = await EcrivainMentionsEnMarge.DateTravailAsync(lire, maintenant, ct);
        var textes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (ouverte)
            await using (var r = await lire("SELECT Code, TexteParDefaut FROM rcs.TypeMentionSurete WHERE NULLIF(TexteParDefaut, '') IS NOT NULL", ct))
                while (await r.ReadAsync(ct)) textes[r.GetString(0).Trim()] = r.GetString(1).Trim();
        var portees = await CriteresConsultation.SousListeAsync(baseGreffe, """
            SELECT m.DateEffet, COALESCE(NULLIF(t.Libelle, ''), m.TypeMention) AS TypeClair, m.Texte, m.NumeroRegistre FROM rcs.FormaliteSurete AS m LEFT JOIN rcs.TypeMentionSurete AS t ON t.Code = m.TypeMention
            WHERE m.IdSurete = @i AND m.Nature = N'Mention' ORDER BY m.DateEffet DESC, m.Ordre DESC
            """, m => [FormeLigne.Date(FormeLigne.DateDe(m, "DateEffet")), LecteurRechercheInscriptions.Clair(FormeLigne.Texte(m, "TypeClair"), ""), FormeLigne.Texte(m, "Texte"), FormeLigne.Texte(m, "NumeroRegistre")], ct, new SqlParameter("@i", inscription));
        string creance;
        await using (var r = await lire("SELECT MontantTotal, Monnaie FROM rcs.Surete WHERE Id = @i", ct, new SqlParameter("@i", inscription)))
            creance = await r.ReadAsync(ct) ? Creance(r["MontantTotal"] is decimal montant ? montant : null, FormeLigne.Texte(r, "Monnaie")) : "";
        int? bateau = null;
        if (i.Bateau)
            await using (var r = await lire("SELECT IdNavire FROM rcs.Surete WHERE Id = @i", ct, new SqlParameter("@i", inscription)))
                if (await r.ReadAsync(ct)) bateau = r.GetInt32(0);
        var decide = await DernierMotifAsync(baseGreffe, demande, ct);
        var inactifs = new Dictionary<string, string>();
        foreach (var j in JugementDefinitifV2.Tous)
            if (await JugementDefinitifV2.RaisonAsync(lire, i, parInscription, j, ct) is { } raison) inactifs[j.Geste] = i.Type == j.Type ? raison : ""; // d'un autre type : le geste n'a pas de sens ici, il ne se montre pas
        var jugement = JugementDefinitifV2.Tous.FirstOrDefault(j => !inactifs.ContainsKey(j.Geste));

        return new FicheEcran(Procedure, id, visee.Nom,
        [
            new SectionFiche(SectionMention,
            [
                M(ChampType, typePorte, ouverte) with { ListeDeCodes = ouverte ? $"{ReglesInscription.TypesMention} {i.Type}" : null },
                M(ChampMention, textePorte, ouverte) with { ProposeSelon = ouverte ? ChampType : null, Propositions = textes },
                M(ChampDate, datePortee, ouverte), M(ChampHorsCertificat, horsCertificat ? "oui" : "", ouverte),
                CriteresConsultation.Tableau(ChampPortees, ["Date", "Type de mention", "Texte", "N° au registre"], portees),
            ]),
            new SectionFiche(EcrivainMentionsEnMarge.SectionActe,
                [.. EcrivainMentionsEnMarge.ChampsActe.Select(c => c == EcrivainInscriptionsEndettement.ChampCodeActe ? M(c, "", ouverte) with { ListeDeCodes = $"{ReglesInscription.Actes} {i.Type}" } : M(c, "", ouverte))]),
            JugementDefinitifV2.SectionFiche(jugement, ouverte && jugement is not null, travail),
            // La decision et son motif (lot 12) : saisis sur une demande ouverte ; le dernier motif se relit sur une demande close.
            new SectionFiche(SectionDecision,
            [
                M(ChampDecision, Decision(etat), ouverte), M(ReclamationRefusV2.ChampCodeMotif, ouverte ? "" : decide.Code, ouverte),
                M(ReclamationRefusV2.ChampMotif, ouverte ? "" : decide.Texte, ouverte), M(ReclamationRefusV2.ChampDateReception, "", ouverte),
                M(EcrivainMentionsEnMarge.ChampRecommande, "", ouverte), M(EcrivainInscriptionsEndettement.ChampDemandeRsm, "", ouverte),
            ]),
            new SectionFiche(FacturationV2.Etape, [M(FacturationV2.ChampClient, "", ouverte), M(FacturationV2.ChampArticles, "", ouverte), M(EcrivainMentionsEnMarge.SansFraisPostaux, "", ouverte)]),
            new SectionFiche(EditionsRcsV2.Etape, [.. CasesEditions.Select(c => M(c, "", ouverte))]),
            new SectionFiche(SectionDebiteursBiens,
            [
                CriteresConsultation.Tableau(ChampDebiteurs, ["Civilité", "Désignation", "Dénomination", "Siren"],
                    await CriteresConsultation.SousListeAsync(baseGreffe, Debiteurs,
                        d => [FormeLigne.Texte(d, "Civilite") is var civilite && civilite == EntreeRepertoire.CiviliteMorale ? EntreeRepertoire.Morale : civilite, FormeLigne.Texte(d, "Designation"), FormeLigne.Texte(d, "Denomination"), FormeLigne.Texte(d, "Siren")],
                        ct, new SqlParameter("@i", inscription))),
                CriteresConsultation.Tableau(ChampBiens, ["Type de bien", "Catégorie", "Description du bien", "Quantité", "Valeur"],
                    await CriteresConsultation.SousListeAsync(baseGreffe, Biens,
                        b => [FormeLigne.Texte(b, "TypeBien"), FormeLigne.Texte(b, "CategorieBien"), FormeLigne.Texte(b, "Description"), FormeLigne.Texte(b, "Nombre"),
                              b["Valeur"] is decimal v ? v.ToString("0.00", CultureInfo.InvariantCulture) : ""],
                        ct, new SqlParameter("@i", inscription))),
            ]),
            // Le montant de la creance fixe le palier de l'article de la mention (ArticlesInscriptionV2).
            new SectionFiche(SectionCreance, [new(ChampCreance, creance)]),
            new SectionFiche(SectionBateau, [CriteresConsultation.Tableau(ChampBateau, ["Donnée", "Valeur"], await BateauAsync(baseGreffe, bateau, ct))]),
        ])
        {
            LectureSeule = !ouverte, Motif = motif, Precisions = visee.Precisions, GestesInactifs = inactifs,
            Effet = ouverte ? await EffetAsync(baseGreffe, i, visee, travail, ct) : null,
            SectionsUtiles = [SectionMention, EcrivainMentionsEnMarge.SectionActe, .. jugement is null ? Array.Empty<string>() : [JugementDefinitifV2.Section], SectionDecision, FacturationV2.Etape, EditionsRcsV2.Etape, SectionDebiteursBiens, SectionCreance,
                .. i.Bateau ? [SectionBateau] : Array.Empty<string>()],
        };
    }

    /// <summary>Ce que « Valider » fera : la mention portée, l'inscription qui reste en vigueur, sa péremption si la mention la change, les éditions.</summary>
    private static async Task<string> EffetAsync(SqlConnection cn, DemandeInscriptionV2.Inscription i, ListeInscriptions.Visee visee, DateTime travail, CancellationToken ct)
    {
        var peremption = "";
        if (i.Type == "N" && (await ReglesInscription.TypesAsync(cn, null, i.Date, i.Type, ct)).FirstOrDefault() is { } type
            && EcrivainRenouvellementInscription.Peremption(travail, type.Reglages.GetValueOrDefault("NbAnneeDeValidite"), type.Reglages.GetValueOrDefault("NbMoisDeValidite")) is { } p)
            peremption = $" Une première mention de nantissement judiciaire définitif porte la péremption au {FormeLigne.Date(p)}.";
        return $"Décision « {EcrivainMentionsEnMarge.Valider} » : la mention est portée sur l'inscription {visee.Numero}, à la date du {FormeLigne.Date(travail)} si vous n'en saisissez pas d'autre. L'inscription n'est pas radiée, même par une mainlevée partielle.{peremption} " +
               "Éditions produites : la lettre d'envoi, la facture, le certificat de mention en marge et le bordereau de numérisation.";
    }

    private static ChampFiche M(string libelle, string valeur, bool modifiable) => new(libelle, valeur) { Modifiable = modifiable };

    /// <summary>Les cases de la section « Éditions », au mot pres du descripteur (ModifierAffaire.cs) : une par edition qu'une decision pose.</summary>
    internal static readonly string[] CasesEditions =
    [
        EcrivainInscriptionsEndettement.SansLettreEnvoi, EcrivainInscriptionsEndettement.SansFacture, EcrivainMentionsEnMarge.SansCertificat,
        EcrivainInscriptionsEndettement.SansBordereau, EcrivainInscriptionsEndettement.SansLettreDecision, EcrivainInscriptionsEndettement.SansLettreRecommandee,
    ];

    // Les debiteurs de l'inscription (Inscription._LoadDebiteursEnd, Inscription.cs:521 : sans ORDER BY, l'ordre de la cle) et ses biens
    // concernes par numero d'ordre (_LoadBiensConcernes, :752). Les champs : ceux qu'OPEG_DEBITEUR et OPEG_BIEN_CONCERNE lient en tete
    // (OPEG_DEBITEUR.cs:436-439, OPEG_BIEN_CONCERNE.cs:145-154), aux titres de leurs Designer.
    private const string Debiteurs = """
        SELECT Civilite, Designation, Denomination, Siren FROM rcs.PartieSureteNommee WHERE IdSurete = @i AND Qualite = N'Debiteur' ORDER BY Id
        """;

    private const string Biens = """
        SELECT COALESCE(NULLIF(t.Libelle, ''), b.TypeBien) AS TypeBien, COALESCE(NULLIF(c.Libelle, ''), b.CategorieBien) AS CategorieBien, b.Description, b.Nombre, b.Valeur
        FROM rcs.BienGreve AS b LEFT JOIN rcs.TypeBien AS t ON t.Code = b.TypeBien LEFT JOIN rcs.CategorieBien AS c ON c.Code = b.CategorieBien WHERE b.IdSurete = @i ORDER BY b.Ordre, b.Id
        """;

    /// <summary>Les donnees du bateau d'une inscription maritime (rcs.Navire), une ligne par champ d'OPEG_BATEAU dans l'ordre ou
    /// il les lie (OPEG_BATEAU.cs:150-166), aux titres de son Designer ; aucune ligne sans bateau (la V2 masque alors l'etape,
    /// PROC_MMA.cs:72-78).</summary>
    private static async Task<string[][]> BateauAsync(SqlConnection baseGreffe, int? bateau, CancellationToken ct)
    {
        if (bateau is null) return [];
        await using var r = await LectureV2.LireAsync(baseGreffe, $"""
            SELECT Abrege, NumeroEnregistrement, Nom, DateImmatriculation, LieuImmatriculation, Proprietaire, Historique, NumeroMatriculeDouane,
                   NumeroOmi, NumeroCoque, Port, Registre, COALESCE(d.Libelle, DomaineCommerce) AS DomaineCommerce, Longueur, Jauge, Nationalite, NomGardien
            FROM rcs.Navire AS b LEFT JOIN {ListeDeCodes.Fermees["TYPE_DOMAINE_COMMERCE_NAVIRE"]} AS d ON d.Code = b.DomaineCommerce WHERE b.Id = @b
            """, ct, new SqlParameter("@b", bateau.Value));
        if (!await r.ReadAsync(ct)) return [];
        string T(string colonne) => FormeLigne.Texte(r, colonne); string N(string colonne) => FicheBateau.Nombre(CriteresConsultation.Decimal(r, colonne));
        return
        [
            ["Abrégé", T("Abrege")], ["N° d'enregistrement", T("NumeroEnregistrement")], ["Nom du bateau", T("Nom")],
            ["Date d'immatriculation", FormeLigne.Date(FormeLigne.DateDe(r, "DateImmatriculation"))], ["Lieu d'immatriculation", T("LieuImmatriculation")],
            ["Propriétaire", T("Proprietaire")], ["Historique", T("Historique")], ["Numéro matricule douane", T("NumeroMatriculeDouane")],
            ["Numéro OMI", T("NumeroOmi")], ["Numéro CIN", T("NumeroCoque")], ["Port", QuartiersMaritimes.Nom(T("Port"))], ["Registre", T("Registre")],
            ["Domaine de commerce", T("DomaineCommerce")], ["Longueur", N("Longueur")], ["Jauge", N("Jauge")], ["Nationalité", T("Nationalite")],
            ["Nom du gardien", T("NomGardien")],
        ];
    }
}
