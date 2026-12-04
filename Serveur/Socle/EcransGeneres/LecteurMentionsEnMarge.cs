using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Mentions en marge » (PROC_MMA) : les demandes de mention en marge des
/// inscriptions (suretes), une recherche par numero d'inscription, et la FICHE (en lecture) d'une demande. Mode d'emploi :
/// LecteurEcran.cs. Plan « RIG v3 100 % fonctionnel », lot 3, 26/11/2026.
///
/// SOURCE (ancien RIG) : PROC_MMA (D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions\PROC_MMA, fiche proc_mma.md), une
/// demande MMA sur UNE inscription : « MMA sur l'inscription <numero> », DMND_ID_INSCR = l'inscription (PROC_MMA.cs:56-58).
///
/// FILTRE DE LA LISTE : les demandes du processus MMA (DEMANDE.DMND_CODE_PROSS = 'MMA', MetierCodeProcessus,
/// PROC_MMA.Designer.cs:162) rattachees a leur inscription (DMND_ID_INSCR -> INSCRIPTION.INEDT_ID_INSCR). L'inscription est
/// une FICHE REPRISE de la V3 : rec.Inscription (Id = INEDT_ID_INSCR, NumeroInscription, TypeInscription, IdBateau ;
/// Serveur/Recopie/FichesV3.cs:196-209) -- la base V3 n'a pas de v2.INSCRIPTION. ORDRE : date de creation de la demande
/// decroissante. fix-ok: mesure le 26/11/2026 sur la copie de dev (serveur 5231, journal) -- « Invalid object name
/// 'v2.INSCRIPTION' » : la recopie range INSCRIPTION dans rec.Inscription ; le banc, qui creait v2.INSCRIPTION, ne le voyait pas.
///
/// GROUPES (descripteur) : « Inscriptions maritimes » = l'inscription porte un bateau (INEDT_ID_BTEAU, l'etape Bateau que la
/// V2 n'affiche qu'alors, proc_mma.md « ChargerDonnees » 3) ; « Autres inscriptions » sinon.
///
/// REGLE D'ETAT, par l'etat de la demande (ETAT_DEMANDE) et les issues de PROC_MMA (Validee, Reclamee, Refusee, En attente,
/// proc_mma.md « DoGenererLesDemandesEditions ») :
///   - « Validée » (Validee) : V (validee) ou T (terminee) ;
///   - « Refusée » (Rejetee) : O (refus) ;
///   - « En attente » (EnAttente) : N (reclamation) ou W (en attente) -- le descripteur range la reclamation avec l'attente ;
///   - « En cours » (EnCours) : en cours de saisie (DMND_EN_COURS) ou interrompue (I) ;
///   - « À traiter » (AFaire) : toute autre (arrivee A, qualifiee Q...).
///
/// RECHERCHE (IRechercheEcran) : « Numéro d'inscription » (INEDT_NUM_INSCRIPTION) ; le champ de recherche cherche ce numero ou
/// le nom de la demande. NON CHERCHES (nommes) : « Débiteur » et « Créancier », que la V2 lit dans les debiteurs et creanciers
/// de l'inscription (etapes Debiteurs, Creance), non lus par cet ecran.
///
/// FICHE (IFicheEcran) : « Mention en marge » -- la mention de la demande : vierge et SAISISSABLE (type, texte, date) tant que la
/// demande est ouverte (RIG v2 ajoute une mention vierge pour la saisie, _AddOpeMentionMarginaleVierge, PROC_MMA.cs:62-66), celle
/// que la demande a ecrite (DMND_ID_FMEDT -> FORMALITE_ENDETTEMENT -> MENTION_MARGINALE, PROC_MMA.cs:134-138) une fois close ; et
/// « Dernière mention de l'inscription », en lecture (MENTION_MARGINALE par date decroissante, proc_mma.md « Chargement des
/// mentions marginales ») ; « Décision » -- l'issue lue de l'etat de la demande, saisissable tant qu'elle est ouverte. En lecture (lot 17
/// du plan « RIG v3 complet », 28/11/2026 -- ces sections disaient « Non lu ») : « Bateau » -- le bateau d'une inscription maritime
/// (rec.Bateau), aux champs d'OPEG_BATEAU ; « Débiteurs et biens » -- les debiteurs (DEBITEUR_END) et les biens concernes
/// (BIEN_CONCERNE) de l'inscription, comme PROC_MMA les charge (PROC_MMA.cs:72-84 ; Inscription.cs:521, :752) ; « Créance et
/// facturation › Créance ou endettement » (lot 12 du plan-0b5d53ce, 04/12/2026) -- le montant total de la creance de l'inscription et sa
/// monnaie (rec.Creance par rec.Inscription.IdCreance, CNEND_MONTANT_TOTAL et CNEND_MONNAIE) : le montant qui fixe le palier de l'article
/// de la mention (Inscription.GetCodeArticle, Inscription.cs:1209-1218), que l'agent confirme (EcrivainMentionsEnMarge). NON RENDUS :
/// « Facturation » et « Frais postaux » de la section (l'article facture et les frais postaux de la saisie).
///
/// GESTES : EcrivainMentionsEnMarge.cs (lot 6 du plan « RIG v3 complet », 28/11/2026) -- Valider ecrit la mention et valide la
/// demande, sans la facture ni les editions (nommees) ; Réclamer, Refuser et Attendre sont refuses en le disant (les motifs de
/// l'evenement attendu et les lettres ne sont pas repris).
/// </summary>
// fix-ok: mesure le 28/11/2026 (EcransGeneresBaseCheck, PROC_MMA.gestes blocs 1 et 5 rouges : « Bateau › Données du bateau ... (lue :
// absent) ») -- la fiche ne rendait que « Mention en marge » et « Décision » : Bateau et Débiteurs et biens restaient « Non lu ».
internal sealed class LecteurMentionsEnMarge : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_MMA";

    /// <summary>Les groupes du descripteur, au mot pres.</summary>
    internal const string Maritimes = "Inscriptions maritimes", Autres = "Autres inscriptions";

    /// <summary>Le critere du descripteur cherche dans la base.</summary>
    internal const string CritereNumero = "Numéro d'inscription";

    /// <summary>Les sections et champs de la fiche, aux titres et libelles du descripteur (ModifierAffaire.cs).</summary>
    internal const string SectionMention = "Mention en marge", SectionBateau = "Bateau", SectionDebiteursBiens = "Débiteurs et biens",
                          SectionCreance = "Créance et facturation", SectionDecision = "Décision";

    internal const string ChampType = "Type de mention", ChampMention = "Mention marginale", ChampDate = "Date de la mention",
                          ChampDerniere = "Dernière mention de l'inscription", ChampBateau = "Données du bateau", ChampDebiteurs = "Débiteurs",
                          ChampBiens = "Biens concernés", ChampCreance = "Créance ou endettement", ChampDecision = "Décision";

    /// <summary>Les montants au format de l'ecran (« 72 512,78 »), comme CriteresConsultation.Euros.</summary>
    private static readonly NumberFormatInfo FormatMontant = new() { NumberGroupSeparator = " ", NumberDecimalSeparator = ",", NumberGroupSizes = [3] };

    /// <summary>Le montant total d'une creance et sa monnaie (« 72 512,78 EUR ») ; vide sans montant.</summary>
    internal static string Creance(decimal? montant, string monnaie)
        => montant is { } m ? $"{m.ToString("N2", FormatMontant)} {monnaie}".TrimEnd() : "";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero];

    private const string Requete = """
        SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_NOM, d.DMND_ETAT_DEMANDE, d.DMND_EN_COURS, d.DMND_DATE_CREATION,
               e.R_ETATDEMAND_LIBELLE_ECRAN, i.NumeroInscription AS INEDT_NUM_INSCRIPTION, i.TypeInscription AS INEDT_TYPE_INSCRIPTION, i.IdBateau AS INEDT_ID_BTEAU,
               COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        JOIN rec.Inscription AS i ON i.Id = d.DMND_ID_INSCR
        LEFT JOIN v2.ETAT_DEMANDE AS e ON e.R_ETATDEMAND_VALEUR = d.DMND_ETAT_DEMANDE
        WHERE d.DMND_CODE_PROSS = 'MMA' /*recherche*/
        ORDER BY d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*recherche*/", ""), Ligne, ct, new SqlParameter("@plafond", plafond));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var parametres = new List<SqlParameter> { new("@plafond", plafond) };
        var filtres = new List<string>();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add("(i.NumeroInscription LIKE @texte OR d.DMND_NOM LIKE @texte)");
            parametres.Add(new SqlParameter("@texte", FormeLigne.Contient(recherche.Texte)));
        }
        if (recherche.Critere(CritereNumero) is { } numero)
        {
            filtres.Add("i.NumeroInscription LIKE @numero");
            parametres.Add(new SqlParameter("@numero", FormeLigne.Contient(numero)));
        }
        var sql = Requete.Replace("/*recherche*/", filtres.Count == 0 ? "" : " AND " + string.Join(" AND ", filtres));
        return LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, [.. parametres]);
    }

    /// <summary>La regle d'etat (en tete du fichier).</summary>
    internal static string Etat(string etatDemande, bool enCours) => enCours ? "EnCours" : etatDemande switch
    {
        "V" or "T" => "Validee",
        "O" => "Rejetee",
        "N" or "W" => "EnAttente",
        "I" => "EnCours",
        _ => "AFaire",
    };

    /// <summary>L'issue d'une demande CLOSE dans la liste « Décision » du descripteur (V, T, O) ; vide pour une demande ouverte -- une demande
    /// reclamee ou en attente attend sa nouvelle decision (lot 12 du plan-0b5d53ce : la valider, la reclamer de nouveau, la refuser).</summary>
    private static string Decision(string etatDemande) => etatDemande switch
    {
        "V" or "T" => "Valider", "O" => "Refuser", _ => "",
    };

    /// <summary>Le dernier motif de l'evenement attendu de la demande (EIMQPIE, ReclamationRefusV2) : son code et son texte, vides sans motif.</summary>
    private static async Task<(string Code, string Texte)> DernierMotifAsync(SqlConnection baseGreffe, int idDemande, CancellationToken ct)
    {
        if (await LectureV2.ValeurAsync(baseGreffe, "SELECT OBJECT_ID(N'v2.MOTIF_EVENEMENT')", ct) is null
            || await LectureV2.ValeurAsync(baseGreffe, "SELECT OBJECT_ID(N'v2.EVENEMENT_ATTENDU')", ct) is null) return ("", "");
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT TOP (1) m.MTFEV_CODE_MOTIF, m.MTFEV_TEXTE_MOTIF FROM v2.EVENEMENT_ATTENDU AS e JOIN v2.MOTIF_EVENEMENT AS m ON m.MTFEV_ID_EVNAT = e.EVNAT_ID_EVNAT
            WHERE e.EVNAT_ID_DMND = @d AND e.EVNAT_TYPE_EVENEMENT = 'EIMQPIE' ORDER BY m.MTFEV_ID_MTFEV DESC
            """, ct, new SqlParameter("@d", idDemande));
        return await r.ReadAsync(ct) ? (FormeLigne.Texte(r, "MTFEV_CODE_MOTIF"), FormeLigne.Texte(r, "MTFEV_TEXTE_MOTIF")) : ("", "");
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var etat = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var creation = FormeLigne.DateDe(r, "DMND_DATE_CREATION");
        var precisions = FormeLigne.Joindre(
            $"Inscription {FormeLigne.Texte(r, "INEDT_NUM_INSCRIPTION")}", FormeLigne.Texte(r, "INEDT_TYPE_INSCRIPTION"),
            creation is null ? null : $"demande du {FormeLigne.Date(creation)}",
            FormeLigne.Texte(r, "R_ETATDEMAND_LIBELLE_ECRAN").ToLowerInvariant());
        var nom = FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } n ? n : $"MMA sur l'inscription {FormeLigne.Texte(r, "INEDT_NUM_INSCRIPTION")}";
        return new LigneLue(nom, precisions, r["INEDT_ID_BTEAU"] is DBNull ? Autres : Maritimes, Etat(etat, r["DMND_EN_COURS"] is true), [])
        {
            Id = FormeLigne.Texte(r, "DMND_ID_DMND"),
        };
    }

    // ------------------------------------------------------------------ LA FICHE (en lecture)

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        // La mention de la demande close : sa formalite (DMND_ID_FMEDT) ; une base sans cette colonne (un banc) n'en a pas.
        var avecFormalite = await LectureV2.ValeurAsync(baseGreffe, "SELECT COL_LENGTH('v2.DEMANDE', 'DMND_ID_FMEDT')", ct) is not null
                            && await LectureV2.ValeurAsync(baseGreffe, "SELECT OBJECT_ID(N'v2.FORMALITE_ENDETTEMENT')", ct) is not null;
        var mentionDemande = avecFormalite
            ? """
              OUTER APPLY (SELECT TOP (1) md.MNMRG_TYPE_MMA, md.MNMRG_TEXTE_MENTION, md.MNMRG_DATE FROM v2.FORMALITE_ENDETTEMENT AS f
                           JOIN v2.MENTION_MARGINALE AS md ON md.MNMRG_ID_MNMRG = f.FMEDT_ID_MNMRG
                           WHERE f.FMEDT_ID_FMEDT = d.DMND_ID_FMEDT) AS md
              """
            : "OUTER APPLY (SELECT CAST(NULL AS varchar(5)) AS MNMRG_TYPE_MMA, CAST(NULL AS varchar(max)) AS MNMRG_TEXTE_MENTION, CAST(NULL AS datetime) AS MNMRG_DATE) AS md";
        string nom, etat;
        int inscription;
        int? bateau;
        string creance;
        SectionFiche mention;
        await using (var r = await LectureV2.LireAsync(baseGreffe, $"""
            SELECT d.DMND_NOM, d.DMND_ETAT_DEMANDE, i.Id AS IdInscription, i.IdBateau, i.NumeroInscription AS INEDT_NUM_INSCRIPTION,
                   m.MNMRG_TEXTE_MENTION, m.MNMRG_DATE,
                   md.MNMRG_TYPE_MMA AS TypeDemande, md.MNMRG_TEXTE_MENTION AS TexteDemande, md.MNMRG_DATE AS DateDemande,
                   c.MontantTotal AS MontantCreance, c.Monnaie AS MonnaieCreance
            FROM v2.DEMANDE AS d
            JOIN rec.Inscription AS i ON i.Id = d.DMND_ID_INSCR
            LEFT JOIN rec.Creance AS c ON c.Id = i.IdCreance
            OUTER APPLY (SELECT TOP (1) mm.MNMRG_TEXTE_MENTION, mm.MNMRG_DATE FROM v2.MENTION_MARGINALE AS mm
                         WHERE mm.MNMRG_ID_INSCR = i.Id ORDER BY mm.MNMRG_DATE DESC, mm.MNMRG_ID_MNMRG DESC) AS m
            {mentionDemande}
            WHERE d.DMND_ID_DMND = @id AND d.DMND_CODE_PROSS = 'MMA'
            """, ct, new SqlParameter("@id", n)))
        {
            if (!await r.ReadAsync(ct)) return null;
            nom = FormeLigne.Texte(r, "DMND_NOM") is { Length: > 0 } x ? x : $"MMA sur l'inscription {FormeLigne.Texte(r, "INEDT_NUM_INSCRIPTION")}";
            inscription = Convert.ToInt32(r["IdInscription"], CultureInfo.InvariantCulture);
            bateau = r["IdBateau"] is DBNull ? null : Convert.ToInt32(r["IdBateau"], CultureInfo.InvariantCulture);
            creance = Creance(r["MontantCreance"] is decimal montant ? montant : null, FormeLigne.Texte(r, "MonnaieCreance"));
            // Ouverte (ni validee, ni terminee, ni refusee) : la mention vierge et la decision se saisissent (EcrivainMentionsEnMarge).
            etat = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
            var ouvert = etat is not ("V" or "T" or "O");
            mention = new SectionFiche(SectionMention,
            [
                M(ChampType, FormeLigne.Texte(r, "TypeDemande"), ouvert), M(ChampMention, FormeLigne.Texte(r, "TexteDemande"), ouvert),
                M(ChampDate, FormeLigne.DateFiche(FormeLigne.DateDe(r, "DateDemande")), ouvert),
                new(ChampDerniere, FormeLigne.Joindre(FormeLigne.Date(FormeLigne.DateDe(r, "MNMRG_DATE")), FormeLigne.Texte(r, "MNMRG_TEXTE_MENTION"))),
            ]);
        }
        var ouverte = etat is not ("V" or "T" or "O");
        var motif = await DernierMotifAsync(baseGreffe, n, ct);
        return new FicheEcran(Procedure, id, nom,
        [
            mention,
            new SectionFiche(SectionBateau, [CriteresConsultation.Tableau(ChampBateau, ["Donnée", "Valeur"], await BateauAsync(baseGreffe, bateau, ct))]),
            new SectionFiche(SectionDebiteursBiens,
            [
                CriteresConsultation.Tableau(ChampDebiteurs, ["Civilité", "Désignation", "Dénomination", "Siren"],
                    await CriteresConsultation.SousListeAsync(baseGreffe, Debiteurs,
                        d => [FormeLigne.Texte(d, "DBEND_CIVILITE"), FormeLigne.Texte(d, "DBEND_DESIGNATION"), FormeLigne.Texte(d, "DBEND_DENOMINATION"),
                              FormeLigne.Texte(d, "DBEND_NUM_SIREN")],
                        ct, new SqlParameter("@i", inscription))),
                CriteresConsultation.Tableau(ChampBiens, ["Type de bien", "Catégorie", "Description du bien", "Quantité", "Valeur"],
                    await CriteresConsultation.SousListeAsync(baseGreffe, Biens,
                        b => [FormeLigne.Texte(b, "BNCNC_TYPE_BIEN"), FormeLigne.Texte(b, "BNCNC_TYPE_CATEGORIE_BIEN"), FormeLigne.Texte(b, "BNCNC_DESCRIPTION"),
                              FormeLigne.Texte(b, "BNCNC_NOMBRE"),
                              b["BNCNC_VALEUR"] is decimal v ? v.ToString("0.00", CultureInfo.InvariantCulture) : ""],
                        ct, new SqlParameter("@i", inscription))),
            ]),
            // Le montant de la creance qui fixe le palier de l'article de la mention (lot 12, en-tete) ; vide sans creance.
            new SectionFiche(SectionCreance, [new(ChampCreance, creance)]),
            // La decision et son motif (lot 12) : saisis sur une demande ouverte ; le dernier motif se relit sur une demande close.
            new SectionFiche(SectionDecision,
            [
                M(ChampDecision, Decision(etat), ouverte), M(ReclamationRefusV2.ChampCodeMotif, ouverte ? "" : motif.Code, ouverte),
                M(ReclamationRefusV2.ChampMotif, ouverte ? "" : motif.Texte, ouverte), M(ReclamationRefusV2.ChampDateReception, "", ouverte),
                M(EcrivainMentionsEnMarge.ChampRecommande, "", ouverte),
            ]),
            new SectionFiche(FacturationV2.Etape, [M(FacturationV2.ChampClient, "", ouverte), M(FacturationV2.ChampArticles, "", ouverte)]),
            // Les cases « Sans … » des editions de la decision (EcrivainMentionsEnMarge, EditionsRcsV2.Retenues ; lot 12 du plan-0b5d53ce).
            new SectionFiche(EditionsRcsV2.Etape, [.. CasesEditions.Select(c => M(c, "", ouverte))]),
        ]);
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
        SELECT DBEND_CIVILITE, DBEND_DESIGNATION, DBEND_DENOMINATION, DBEND_NUM_SIREN FROM v2.DEBITEUR_END WHERE DBEND_ID_INSCR = @i
        ORDER BY DBEND_ID_DBEND
        """;

    private const string Biens = """
        SELECT BNCNC_TYPE_BIEN, BNCNC_TYPE_CATEGORIE_BIEN, BNCNC_DESCRIPTION, BNCNC_NOMBRE, BNCNC_VALEUR FROM v2.BIEN_CONCERNE
        WHERE BNCNC_ID_INSCR = @i ORDER BY BNCNC_NUM_ORDRE, BNCNC_ID_BNCNC
        """;

    /// <summary>Les donnees du bateau d'une inscription maritime (rec.Bateau, REC-014), une ligne par champ d'OPEG_BATEAU dans l'ordre ou
    /// il les lie (OPEG_BATEAU.cs:150-166), aux titres de son Designer ; aucune ligne sans bateau (la V2 masque alors l'etape,
    /// PROC_MMA.cs:72-78).</summary>
    private static async Task<string[][]> BateauAsync(SqlConnection baseGreffe, int? bateau, CancellationToken ct)
    {
        if (bateau is null) return [];
        await using var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT Abrege, NumeroEnregistrement, Nom, DateImmatriculation, LieuImmatriculation, Proprietaire, Historique, NumeroMatriculeDouane,
                   NumeroOmi, NumeroCinHinWin, Port, Registre, DomaineCommerce, Longueur, Jauge, Nationalite, NomGardien
            FROM rec.Bateau WHERE Id = @b
            """, ct, new SqlParameter("@b", bateau.Value));
        if (!await r.ReadAsync(ct)) return [];
        string T(string colonne) => FormeLigne.Texte(r, colonne);
        return
        [
            ["Abrégé", T("Abrege")], ["N° d'enregistrement", T("NumeroEnregistrement")], ["Nom du bateau", T("Nom")],
            ["Date d'immatriculation", FormeLigne.Date(FormeLigne.DateDe(r, "DateImmatriculation"))], ["Lieu d'immatriculation", T("LieuImmatriculation")],
            ["Propriétaire", T("Proprietaire")], ["Historique", T("Historique")], ["Numéro matricule douane", T("NumeroMatriculeDouane")],
            ["Numéro OMI", T("NumeroOmi")], ["Numéro CIN", T("NumeroCinHinWin")], ["Port", T("Port")], ["Registre", T("Registre")],
            ["Domaine de commerce", T("DomaineCommerce")], ["Longueur", T("Longueur")], ["Jauge", T("Jauge")], ["Nationalité", T("Nationalite")],
            ["Nom du gardien", T("NomGardien")],
        ];
    }
}
