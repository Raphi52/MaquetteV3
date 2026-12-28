using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// UNE FORMALITE DU REGISTRE A CORRIGER (PROC_XACTION, processus XACTION de RIG v2) : quelle colonne porte chaque champ de l'ecran, une seule table pour la fiche
/// (LecteurCorrectionFormalite), l'ecriture (EcrivainCorrectionFormalite) et le rejeu (Outils/Repetition/RejouerCorrection.cs). Lot 2 du plan-30d57fd7, 23/12/2026.
///
/// SOURCE : MODELE_PROCESSUS 1499 de RIG_DEV (ADAPTATEUR_ETAPE, _OPERATION, _ULT) : XRACTIO, XREVENEM, XRINRCS, XRDEMAND, XRPASCFE, XRBODAC, XBODRECT, XRMOBS, XRDAS_1.
/// CE QUE LES AGENTS Y CORRIGENT (RIG_DEV, 1 714 corrections validees depuis 2025) : 905 fois l'annonce BODACC avant son envoi du matin, 123 fois un rectificatif, 102 fois la
/// liasse XML du centre de formalites refaite, 58 fois la formalite ou le depot supprimes. AUCUNE des formalites corrigees ne porte de piece justificative (JUSTIFICATIF_RCS), de
/// procedure devant le juge (PROCEDURE_JUGE_RCS) ni de notification (NOTIFICATION_RCS) : ces trois etapes ne sont pas a l'ecran.
/// </summary>
internal static class FormaliteCorrigeeV2
{
    internal const string Procedure = "PROC_XACTION", Processus = "XACTION";

    internal const string Demande = "Demande", SectionAction = "Action au registre", Evenements = "Évènements", Inscription = "Inscription au registre", Passage = "Passage CFE",
        Mentions = "Mentions", Annonce = "Annonce BODACC", Texte = "Texte de l'annonce", Depot = "Dépôt", Suppression = "Suppression", SectionEditions = "Éditions";

    internal const string ListeEvenements = "Évènements de la formalité", ListeMentions = "Mentions de la formalité", ListeParties = "Personnes citées",
        Envoi = "Envoi de l'annonce", Suite = "Publier ensuite", SupprimerFormalite = "Supprimer la formalité", LibererFormalite = "Libérer le numéro de formalité",
        SupprimerDepot = "Supprimer le dépôt", LibererDepot = "Libérer le numéro de dépôt", SansKbis = "Sans extrait Kbis", NatureAnnonce = "Nature de l'annonce", Tarif = "Tarif",
        EtatAnnonce = "État de l'annonce", NonTransmisDepot = "Non transmis à l'INPI";
    internal const string Suspendre = "Suspendre l'envoi", Renvoyer = "Renvoyer l'annonce", Rectificatif = "Un rectificatif", Annulation = "Une annulation";

    internal enum Genre { Texte, Date, Case, Montant, Entier }

    /// <summary>Un champ de l'ecran et la colonne qui le porte. Sa longueur : celle de la base. <paramref name="Liste"/> : la liste de codes de RIG v2 qui le controle.</summary>
    internal sealed record Champ(string Section, string Libelle, string Table, string Colonne, Genre Genre = Genre.Texte, string? Liste = null)
    {
        public bool Lecture { get; init; }
        public bool Requis { get; init; }
    }

    internal const string TDemande = "rcs.Demande", TAction = "rcs.Action", TInscription = "rcs.InscriptionRegistre", TPassage = "rcs.PassageCfe", TBodacc = "v2.BODACC",
        TTexte = "v2.BODACC_RCS_XML", TDepot = "rcs.Depot";

    /// <summary>La cle de chaque table, et la colonne de l'action (alias a) ou de la demande qui y mene.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Cles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [TDemande] = "Id", [TAction] = "Id", [TInscription] = "Id", [TPassage] = "Id", [TBodacc] = "BDCCR_ID_BDCRC", [TTexte] = "BDCRCX_ID_BDCRCX", [TDepot] = "Id",
    };

    internal static readonly Champ[] Champs =
    [
        // XRDEMAND. L'etat, le traitement et « en cours » se corrigent par « Corriger la demande » (XDEMANDE), avec leurs controles.
        new(Demande, "N° de la demande", TDemande, "NumeroDemande") { Lecture = true }, new(Demande, "Nom de la demande", TDemande, "Nom"),
        new(Demande, "N° de dossier", TDemande, "NumeroIndicatif"), new(Demande, "Libellé complet", TDemande, "Libelle"),
        new(Demande, "Libellé écran", TDemande, "LibelleEcran"), new(Demande, "N° de liaison de la demande", TDemande, "NumeroLiaison"),
        // XRACTIO.
        new(SectionAction, "Date d'arrivée", TAction, "DateArrivee", Genre.Date) { Requis = true }, new(SectionAction, "N° d'arrivée", TAction, "NumeroArrivee"),
        new(SectionAction, "Traitement", TAction, "CodeProcessus") { Lecture = true },
        // XRINRCS. « ENVOI_INPI » a 1 : ne pas envoyer (« cocher pour ne pas envoyer à l'INPI »).
        new(Inscription, "N° de formalité", TInscription, "NumeroChrono") { Lecture = true }, new(Inscription, "Type d'inscription", TInscription, "TypeInscription", Liste: "TYPE_INS_RCS") { Requis = true },
        new(Inscription, "Date de la formalité", TInscription, "DateFormalite", Genre.Date) { Lecture = true }, new(Inscription, "Ne pas envoyer à l'INPI", TInscription, "EstEnvoyeeInpi", Genre.Case),
        // XRPASCFE (RCFE_1A).
        new(Passage, "Centre de formalités", TPassage, "CentreFormalites", Liste: "CFE") { Requis = true }, new(Passage, "Type de liasse", TPassage, "TypeLiasse", Liste: "TYPE_LIASSE_CFE"),
        new(Passage, "N° de liaison", TPassage, "NumeroLiaison"), new(Passage, "Date du CFE", TPassage, "DateCfe", Genre.Date),
        new(Passage, "Passage direct", TPassage, "EstDirect", Genre.Case), new(Passage, "Chambre de commerce", TPassage, "EstChambreCommerce", Genre.Case),
        new(Passage, "Chambre des métiers", TPassage, "EstChambreMetiers", Genre.Case), new(Passage, "Chambre d'agriculture", TPassage, "EstChambreAgriculture", Genre.Case),
        // XRBODAC, XBODACC.
        new(Annonce, "Type d'annonce", TBodacc, "BDCCR_TYPE_ANNONCE") { Lecture = true }, new(Annonce, EtatAnnonce, TBodacc, "BDCCR_ETAT_BODACC") { Lecture = true },
        new(Annonce, NatureAnnonce, TBodacc, "BDCCR_TYPE_BODACC", Liste: "TYPE_BODACC") { Requis = true }, new(Annonce, Tarif, TBodacc, "BDCCR_TARIF_BO_APPLIQUE", Liste: "CODE_TARIF_BODACC"),
        new(Annonce, "Coût", TBodacc, "BDCCR_COUT_BODACC", Genre.Montant) { Lecture = true },
        new(Annonce, "Avis préalable", TBodacc, "BDCCR_BODACC_PREALABLE", Genre.Case), new(Annonce, "Avis préalable sur un non-inscrit", TBodacc, "BDCCR_AP_SUR_NI", Genre.Case),
        new(Annonce, "Contrôle qualité vérifié", TBodacc, "BDCCR_CONTROLE_QUALITE_VERIFIE", Genre.Case),
        new(Annonce, "N° de parution", TBodacc, "BDCCR_NUM_PARUTION") { Lecture = true }, new(Annonce, "Motif du rejet", TBodacc, "BDCCR_MOTIF_REJET_BODACC_1") { Lecture = true },
        // XRBODAC, XBODRCXML.
        new(Texte, "Statut au registre", TTexte, "BDCRCX_STATUT_RCS", Liste: "STATUT_RCS"), new(Texte, "Dénomination", TTexte, "BDCRCX_DENOMINATION_USAGE"), new(Texte, "Capital", TTexte, "BDCRCX_MONTANT", Genre.Montant),
        new(Texte, "Monnaie", TTexte, "BDCRCX_MONNAIE", Liste: "MONNAIE"), new(Texte, "Capital variable", TTexte, "BDCRCX_VARIABLE", Genre.Case),
        new(Texte, "Patronyme", TTexte, "BDCRCX_PATRONYME"), new(Texte, "Prénoms", TTexte, "BDCRCX_PRENOMS_ETAT_CIVIL"), new(Texte, "Nom d'usage", TTexte, "BDCRCX_NOM_USAGE"),
        new(Texte, "Pseudonyme", TTexte, "BDCRCX_PSEUDONYME"), new(Texte, "Nom commercial", TTexte, "BDCRCX_NOM_COMMERCIAL"), new(Texte, "Sigle", TTexte, "BDCRCX_SIGLE"),
        new(Texte, "Forme juridique", TTexte, "BDCRCX_FORME_JURIDIQUE_UTI", Liste: "FORME_JURIDIQUE_UTI"), new(Texte, "Activité déclarée", TTexte, "BDCRCX_ACTIVITE_DECLAREE"),
        new(Texte, "Qualité de l'établissement", TTexte, "BDCRCX_TYPE_ADRESSE"), new(Texte, "Date de début d'activité", TTexte, "BDCRCX_DATE_DEBUT_ACTIVITE", Genre.Date),
        new(Texte, "Date d'effet", TTexte, "BDCRCX_DATE_EFFET", Genre.Date), new(Texte, "Radiation", TTexte, "BDCRCX_RADIATION", Genre.Case),
        new(Texte, "Date de cessation d'activité", TTexte, "BDCRCX_DATE_CESSATION_ACTIVITE", Genre.Date), new(Texte, "Date de clôture", TTexte, "BDCRCX_DATE_CLOTURE", Genre.Date),
        new(Texte, "Origine du fonds", TTexte, "BDCRCX_ORIGINE_FONDS"), new(Texte, "Date de publication au journal", TTexte, "BDCRCX_JOURNAL_DATE", Genre.Date), new(Texte, "Journal de publication", TTexte, "BDCRCX_JOURNAL_TITRE"),
        new(Texte, "Oppositions", TTexte, "BDCRCX_OPPOSITIONS"), new(Texte, "Déclaration de créances", TTexte, "BDCRCX_DECLARATION_CREANCES"), new(Texte, "Descriptif des modifications", TTexte, "BDCRCX_DESCRIPTIF"),
        new(Texte, "Catégorie", TTexte, "BDCRCX_BODACC_CATEGORIE", Liste: "BODACC_CATEGORIE"), new(Texte, "Greffe", TTexte, "BDCRCX_CODE_GREFFE", Liste: "CODE_GREFFE"),
        // XRDAS_1.
        new(Depot, "N° de dépôt", TDepot, "NumeroDepot") { Lecture = true }, new(Depot, "Date du dépôt", TDepot, "DateDepot", Genre.Date) { Lecture = true },
        new(Depot, "Catégorie de dépôt", TDepot, "CategorieDepot") { Lecture = true }, new(Depot, "Dépôt gratuit à l'INPI", TDepot, "EstGratuit", Genre.Case), new(Depot, NonTransmisDepot, TDepot, "EstEnvoyeInpi", Genre.Case),
    ];

    /// <summary>Les adresses de l'annonce : la voie, le code postal et la commune d'une rcs.Adresse que designe la colonne.</summary>
    internal static readonly (string Prefixe, string Colonne)[] Adresses = [("Siège", "BDCRCX_ID_ADRBS_SP"), ("Établissement", "BDCRCX_ID_ADRBS_EP")];
    internal static string Voie(string prefixe) => $"{prefixe} — voie";
    internal static string CodePostal(string prefixe) => $"{prefixe} — code postal";
    internal static string Commune(string prefixe) => $"{prefixe} — commune";

    /// <summary>Une colonne d'une grille et la colonne qui la porte ; <paramref name="Requis"/> : une ligne ne s'en passe pas ; <paramref name="Defaut"/> : ce que prend une ligne neuve laissee vide.</summary>
    internal sealed record Colonne(string Titre, string Nom, Genre Genre = Genre.Texte, string? Liste = null, bool Requis = false, string Defaut = "");

    // XEVENEM, XRMOBS (et leur texte, OBSERVATION_RCS fondue dans rcs.Mention), XBODRCXMLD.
    internal static readonly Colonne[] ColonnesEvenements =
        [new("Ordre", "Ordre"), new("Évènement", "TypeEvenement", Liste: "CODE_EVENEMENT_RCS", Requis: true), new("Date d'effet", "DateEffet", Genre.Date), new("Objet du dépôt (oui ou non)", "EstObjetDepot", Genre.Case), new("Texte", "Texte")];
    internal static readonly Colonne[] ColonnesMentions =
        [new("Ordre", "Ordre"), new("Mention", "TypeMention", Liste: "CODE_MENTION", Requis: true), new("Date de la mention", "DateMention", Genre.Date), new("Diffusée dans l'historique (oui ou non)", "EstDiffusableHistorique", Genre.Case), new("Texte", "Texte")];
    internal static readonly Colonne[] ColonnesParties =
        [new("Type", "BDCRCXD_TYPE_DETAIL", Requis: true), new("Texte", "BDCRCXD_ADMINISTRATION"), new("SIREN", "BDCRCXD_SIREN"), new("N° de gestion", "BDCRCXD_NUM_GESTION"),
         new("Greffe", "BDCRCXD_CODE_GREFFE", Liste: "CODE_GREFFE"), new("Statut", "BDCRCXD_STATUT_RCS", Liste: "STATUT_RCS"), new("Non-inscrit (oui ou non)", "BDCRCXD_NON_INSCRIT", Genre.Case), new("Société (oui ou non)", "BDCRCXD_PM", Genre.Case),
         new("Dénomination", "BDCRCXD_DENOMINATION_USAGE"), new("Patronyme", "BDCRCXD_PATRONYME"), new("Prénoms", "BDCRCXD_PRENOMS"), new("Nom d'usage", "BDCRCXD_NOM_USAGE")];

    /// <summary>Les types d'une personne citee (gcstrBODACC_TD_* de modFctBodacc.bas) : dirigeant, acquereur, precedent exploitant, precedent proprietaire.</summary>
    internal static readonly string[] TypesPartie = ["DIRI", "ACQ", "PE", "PPRO"];

    // Les etats de l'annonce (modFctBodacc.bas, gcstrBODACC_ET_*).
    internal const string AEnvoyer = "1", Envoye = "2", Publie = "5", AttenteSiren = "7", ApresSuspension = "8", Rejet = "9", AttenteAvis = "12", Prepare = "13", Suspendu = "14";
    internal const string Creation = "C", Rectification = "M", Suppressive = "S";

    /// <summary>Une annonce envoyee ou publiee ne se corrige plus (ULT_BODGERETA.cls, FigerBodacc et FigerBodaccXML).</summary>
    internal static bool Figee(string etat) => etat is Envoye or Publie;

    /// <summary>La formalite lue : ses cles, et chaque ligne par table (colonne -> valeur).</summary>
    internal sealed class Lue
    {
        public required int Id { get; init; }
        public required Dictionary<string, Dictionary<string, object?>> Tables { get; init; }
        public required List<Dictionary<string, object?>> Evenements { get; init; }
        public required List<Dictionary<string, object?>> Mentions { get; init; }
        public required List<Dictionary<string, object?>> Parties { get; init; }
        public required Dictionary<string, (string Voie, string CodePostal, string Commune)> Adresses { get; init; }
        /// <summary>L'entreprise comme la nomme RIG v2 : la denomination, ou la civilite, le patronyme et le PREMIER prenom (demandes XACTION de RIG_DEV rejouees).</summary>
        public string Designation { get; init; } = "";

        public object? Valeur(string table, string colonne) => Tables.TryGetValue(table, out var ligne) ? ligne.GetValueOrDefault(colonne) : null;
        public string Texte(string table, string colonne) => Convert.ToString(Valeur(table, colonne), CultureInfo.InvariantCulture)?.Trim() ?? "";
        public int? Cle(string table) => Valeur(table, Cles[table]) is { } v ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
        public string Numero => Texte(TDemande, "NumeroDemande");
        public string Etat => Texte(TBodacc, "BDCCR_ETAT_BODACC");
    }

    /// <summary>La valeur d'un champ au format de l'ecran (Contrats/EcransGeneres/FicheEcran.cs).</summary>
    internal static string Forme(Genre genre, object? valeur) => genre switch
    {
        Genre.Date => valeur is DateTime d ? FormeLigne.DateFiche(d) : "",
        Genre.Case => valeur is true ? "oui" : "",
        Genre.Montant => valeur is null ? "" : Convert.ToDecimal(valeur, CultureInfo.InvariantCulture).ToString("0.00##", CultureInfo.InvariantCulture),
        _ => (Convert.ToString(valeur, CultureInfo.InvariantCulture) ?? "").Trim().ReplaceLineEndings("\n"),
    };

    /// <summary>Une cellule d'une grille : « oui » ou « non » pour une case, la date en jj/mm/aaaa.</summary>
    internal static string Cellule(Genre genre, object? valeur) => genre switch
    {
        Genre.Case => valeur is true ? "oui" : "non",
        Genre.Date => FormeLigne.Date(valeur as DateTime?),
        _ => Forme(genre, valeur),
    };

    /// <summary>Une grille, au format d'une liste editable : une ligne par objet, son « id », une cle par colonne.</summary>
    internal static string Grille(IEnumerable<Dictionary<string, object?>> lignes, string cle, Colonne[] colonnes) =>
        ListeSaisie.Ecrire(lignes.Select(l => (IReadOnlyDictionary<string, string?>)new Dictionary<string, string?>(colonnes.Select(c => new KeyValuePair<string, string?>(c.Titre, Cellule(c.Genre, l.GetValueOrDefault(c.Nom)))),
            StringComparer.Ordinal) { ["id"] = Convert.ToString(l[cle], CultureInfo.InvariantCulture) })) ?? "[]";

    /// <summary>La formalite de la demande <paramref name="id"/>, verrouillee dans la transaction d'un geste ; null si la demande n'existe pas ou n'a pas d'action au registre.</summary>
    internal static async Task<Lue?> LireAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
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
            {
                var ligne = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                lues.Add(ligne);
            }
            return lues;
        }
        var demande = (await Lignes($"SELECT * FROM rcs.DemandeLiee{verrou} WHERE Id = @id", id)).SingleOrDefault();
        if (demande?["IdAction"] is not { } idAction) return null;
        if ((await Lignes($"SELECT * FROM {TAction}{verrou} WHERE Id = @id", idAction)).SingleOrDefault() is not { } action) return null;
        var tables = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal) { [TDemande] = demande, [TAction] = action };
        foreach (var (table, lien) in new[] { (TInscription, "IdInscriptionRegistre"), (TPassage, "IdPassageCfe"), (TBodacc, "IdAnnonceBodacc"), (TDepot, "IdDepot") })
            if (action[lien] is { } cle && (await Lignes($"SELECT * FROM {table}{verrou} WHERE {Cles[table]} = @id", cle)).SingleOrDefault() is { } ligne) tables[table] = ligne;
        var parties = new List<Dictionary<string, object?>>();
        var adresses = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        if (tables.TryGetValue(TBodacc, out var annonce) && (await Lignes($"SELECT TOP (1) * FROM {TTexte}{verrou} WHERE BDCRCX_ID_BDCRC = @id ORDER BY BDCRCX_ID_BDCRCX", annonce["BDCCR_ID_BDCRC"])).SingleOrDefault() is { } texte)
        {
            tables[TTexte] = texte;
            parties = await Lignes("SELECT * FROM v2.BODACC_RCS_XML_DET WHERE BDCRCXD_ID_BDCRCX = @id ORDER BY BDCRCXD_ID_BDCRCXD", texte["BDCRCX_ID_BDCRCX"]);
            foreach (var (prefixe, colonne) in Adresses)
                if (texte.GetValueOrDefault(colonne) is { } idAdresse && (await Lignes("SELECT NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite FROM rcs.Adresse WHERE Id = @id", idAdresse)).SingleOrDefault() is { } a)
                {
                    string A(string c) => Convert.ToString(a[c], CultureInfo.InvariantCulture)?.Trim() ?? "";
                    adresses[prefixe] = (string.Join(" ", new[] { "NumeroVoie", "ComplementNumero", "TypeVoie", "NomVoie" }.Select(A).Where(m => m.Length > 0)), A("CodePostal"), A("Localite"));
                }
        }
        var nom = action["IdDossier"] is not { } idDossier ? null : (await Lignes("SELECT i.Denomination, i.Civilite, i.Patronyme, i.Prenom FROM rcs.Dossier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite WHERE d.Id = @id", idDossier)).SingleOrDefault();
        string N(string c) => Convert.ToString(nom?[c], CultureInfo.InvariantCulture)?.Trim() ?? "";
        return new Lue
        {
            Id = id, Tables = tables, Parties = parties, Adresses = adresses,
            Evenements = await Lignes("SELECT * FROM rcs.EvenementRegistre WHERE IdAction = @id ORDER BY Ordre, Id", idAction),
            Mentions = await Lignes("SELECT * FROM rcs.Mention WHERE IdAction = @id ORDER BY Ordre, Id", idAction),
            Designation = nom is null ? "" : N("Patronyme").Length > 0 ? string.Join(" ", new[] { N("Civilite"), N("Patronyme"), N("Prenom").Split(' ')[0] }.Where(m => m.Length > 0)) : N("Denomination"),
        };
    }
}
