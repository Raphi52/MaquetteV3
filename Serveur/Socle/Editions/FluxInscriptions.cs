using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Reglages;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNÉES DES DOCUMENTS D'INSCRIPTION ET D'ENDETTEMENT, extraites de la base V3 (lot 5 du plan-9ec7f16d, 22/12/2026). Trois processus de RIG v2 :
///   - ALL_INSCRIPTIONS_LOT2 (récépissé, lettre d'envoi, réclamation, refus, attente, certificats de mention, de radiation, INPI…) : le greffon C#
///     PROC_ProcessusEditionLot2\Extraction\Inscriptions\PlugIn_E_ALL_INSCRIPTIONS_LOT2.cs ;
///   - ETAT_ENDETTEMENT (l'état d'endettement d'une entreprise ou d'un bateau) : PlugIn_E_ETAT_ENDETTEMENT.cs ;
///   - EDIT_INSCR (les bordereaux des inscriptions reçues en masse, IM_BORD_INS_*) : le moteur C++, dont le processus est décrit dans M_ETAPE,
///     M_OPERATION et M_ULT (MDPRC_ID_MDPRC 1654, relu dans RIG_DEV le 22/12/2026).
/// La source suivie est la branche Feature/RCS/WLI_2027.1 (commit ae2c2f5fe du dépôt RIG) : c'est la version que RIG v2 dev exécute depuis novembre 2026 (ses
/// réclamations impriment l'inscription de la saisie interrompue, FT 861 : <see cref="ContenuSaisiAsync"/>, FluxInscriptions.Saisie.cs).
/// Les étapes et opérations des deux greffons sont celles de PROC_ProcessusEditionLot2\ProcessusLot1 (Etape\, Etape\Inscriptions\, OperationMetier\) :
/// chaque méthode ci-dessous nomme la sienne. La V3 écrit TOUTES leurs ULT, pas seulement celles que les modèles lisent. Comme DOCUMENT.AddEtape
/// (RigEditionLot2\OutilsGeneral\FluxDonnees.cs:22-35), une ULT vide n'est pas écrite ; une opération sans ULT, si.
///
/// Les entités dans la base V3 : l'inscription et sa créance (rec.Inscription, rec.Creance), le bateau (rec.Bateau), l'entreprise (rcs.Identite, même
/// numéro qu'ENTREPRISE), son dossier (rcs.Dossier), les adresses (rcs.Adresse) ; le reste est encore dans v2.* jusqu'au passage de leur domaine.
///
/// Ce que RIG v2 ÉCRIT en même temps qu'il extrait (les mentions marquées éditées, la date de l'état commandé) est à part :
/// <see cref="ApresProductionAsync"/>, appelé quand le document est rangé. Une extraction seule ne change rien à la base.
///
/// ÉCARTS NOMMÉS : l'adresse de courriel du greffe (« MailRejet », R_CODEGREFFE_EMAIL) n'est pas dans ref.Greffe, aucun modèle ne la lit ; le port d'un
/// navire sort par son code, la table des quartiers maritimes étant dans la base commune de RIG v2 (RIG_DEV n'a ni bateau ni inscription maritime :
/// ces branches suivent la source, sans cas réel comparé) ; depuis le 28/08/2026 RIG v2 dev fait
/// le récépissé d'inscription avec un modèle Word (réglage MQTT_USE_DOCX), la V3 avec son modèle HTML ; à Papeete, le numéro d'une entreprise est son SIREN, pas son numéro de gestion abrégé.
/// </summary>
internal sealed partial class FluxInscriptions
{
    /// <summary>La date nulle que lit RIG v2 (DBDateTime.ValeurNull, RigTools\SQL\DBObject.cs:531) : imprimée telle quelle là où la source ne teste pas le vide.</summary>
    private static readonly DateTime DateVide = new(1800, 1, 1);

    /// <summary>Les montants comme .NET Framework les écrit en français : « 38 000,00 », groupes séparés par une espace insécable (U+00A0 ; .NET récent met U+202F).</summary>
    private static readonly NumberFormatInfo Montants = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "\u00A0" };

    private readonly SqlConnection _cn;
    private readonly MoteurModelesHtml.Edition _e;
    private readonly DateTime _maintenant;
    private readonly CancellationToken _ct;
    private readonly FluxXml _flux;
    private readonly Dictionary<string, string> _adresses = [];
    private readonly Dictionary<(string Table, string Code), Ligne?> _references = [];
    private List<Ligne> _reglages = [];
    private Ligne _greffe = new([]);
    private Ligne _coordonnees = new([]);
    private bool _greffeConnu;

    private FluxInscriptions(SqlConnection cn, MoteurModelesHtml.Edition e, string libelle, DateTime maintenant, CancellationToken ct)
        => (_cn, _e, _flux, _maintenant, _ct) = (cn, e, new FluxXml(libelle), maintenant, ct);

    /// <summary>Une ligne lue : le texte, la date, le booléen et le nombre d'une colonne comme les DBxxx de RIG v2 les rendent.</summary>
    private sealed class Ligne(Dictionary<string, object?> colonnes)
    {
        public object? this[string c] => colonnes.GetValueOrDefault(c);
        public bool Vide(string c) => this[c] is null;
        public string T(string c) => FluxModelesHtml.Texte(this[c]);
        public string D(string c) => (this[c] as DateTime? ?? DateVide).ToString("dd/MM/yyyy", FluxModelesHtml.Fr);
        public string DOuVide(string c) => Vide(c) ? "" : D(c);
        public DateTime Date(string c) => this[c] as DateTime? ?? DateVide;
        public bool B(string c) => this[c] is true;
        public int N(string c) => this[c] is { } v ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : 0;
        public string Nombre(string c, string format) => Convert.ToDecimal(this[c] ?? 0m, CultureInfo.InvariantCulture).ToString(format, Montants);
    }

    // ------------------------------------------------------------------------------------------------------------- LES TROIS PROCESSUS

    /// <summary>PlugIn_E_ALL_INSCRIPTIONS_LOT2.CreateDocument.</summary>
    public static async Task<XmlDocument?> InscriptionAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = new FluxInscriptions(cn, e, e.Maquette, maintenant, ct);
        if (e.IdDemande is not { } idDemande || await x.DemandeAsync(idDemande) is not { } demande) return null;
        await x.PreparerAsync();
        // Sans inscription en base (refus, réclamation d'une demande pas encore validée), celle de la saisie interrompue.
        var enBase = demande["DMND_ID_INSCR"] is int idInscription ? await x.InscriptionLigneAsync(idInscription) : null;
        var contenu = enBase is not null ? await x.ContenuAsync(enBase) : demande.Vide("DMND_ID_INSCR") ? await x.ContenuSaisiAsync(demande) : null;
        var inscription = contenu?.Inscription;
        var principale = await x.DemandePrincipaleAsync(demande);
        var (travail, fraicheur) = await DatesTravail.EnVigueurAsync(cn, null, "WINS", maintenant, ct);

        await x.EnteteEditionAsync(demande, principale, inscription);
        x.Greffe();
        await x.CaracteristiquesInscriptionAsync(demande, inscription, contenu?.Actes.Count ?? 0, travail, fraicheur);
        await x.ReferencesAsync(demande, principale, inscription);
        if (contenu is not null)
        {
            if (contenu.Creance is { } creance) x.Creance(x.Etape("caractéristiques créance"), creance, contenu.Inscription);
            foreach (var c in contenu.Creanciers) await x.CreancierAsync(x.Etape("caractéristiques créancier"), c, false);
            foreach (var d in contenu.Debiteurs) await x.DebiteurAsync(x.Etape("caractéristiques débiteur"), d, false);
            foreach (var b in contenu.Biens)
            {
                // CaracteristiquesDuBien.cs : l'étape est écrite pour chaque bien, l'opération seulement s'il est décrit, adressé ou classé.
                var etape = x.Etape("caractéristiques bien concerne");
                if (!b.Vide("BNCNC_DESCRIPTION") || !b.Vide("BNCNC_ID_ADRBS") || !b.Vide("BNCNC_TYPE_CATEGORIE_BIEN")) await x.BienAsync(etape, b);
            }
            foreach (var a in contenu.Actes) x.Acte(x.Etape("caractéristiques acte endettement"), a);
            foreach (var m in contenu.Mentions.Where(m => !m.B("MNMRG_ETAT_EDIT_C"))) Mention(x.Etape("caractéristiques mention marginale"), m);
            if (contenu.Radiation is { } radiation)
                x.Etape("caractéristiques radiation").Operation("RADIATION_TOTALE").Ult("RDTTL_DATE_RADIATION", radiation.D("RDTTL_DATE_RADIATION"))
                    .Ult("RDTTL_TEXTE_RADIATION", radiation.T("RDTTL_TEXTE_RADIATION"));
            if (contenu.Warrant is { } warrant) x.Warrant(x.Etape("caractéristiques warrant"), warrant, contenu.Inscription);
        }
        await x.TexteLettreAsync(demande, principale, enBase);
        await x.EvenementAttenduAsync(demande);
        if (enBase is not null && e.Maquette == "LOT2_RECEPISSE_INS")
            await x.CompositionAsync(enBase.T("TypeInscription"), false, fraicheur, enBase, true, true, false);
        return SansVides(x._flux.Document);
    }

    /// <summary>PlugIn_E_ETAT_ENDETTEMENT.CreateDocument : l'en-tête, le destinataire, puis chaque type d'inscription commandé, ses inscriptions en
    /// vigueur à la date de l'état, ou « néant ». Null sans commande (RIG v2 rend alors un document sans étape).</summary>
    public static async Task<XmlDocument?> EtatEndettementAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = new FluxInscriptions(cn, e, e.Maquette, maintenant, ct);
        if (e.IdDemande is not { } idDemande || await x.DemandeAsync(idDemande) is not { } demande || await x.CommandeAsync() is not { } commande) return null;
        await x.PreparerAsync();
        var (_, fraicheur) = await DatesTravail.EnVigueurAsync(cn, null, "WINS", maintenant, ct);
        var date = commande["CMDEND_DATE_EDITION"] as DateTime? ?? fraicheur;
        string[] types = commande.T("CMDEND_TYPE_INS_CMND").ToUpper(FluxModelesHtml.Fr).Split(',', StringSplitOptions.RemoveEmptyEntries);

        Ligne? bateau = null, entreprise = null;
        List<Ligne> inscriptions = [];
        if (commande.T("CMDEND_ORIGINE") == "BATEAU")
        {
            bateau = await x.UneAsync("SELECT TOP (1) * FROM rec.Bateau WHERE NumeroEnregistrement = @p ORDER BY Id DESC", commande.T("CMDEND_NUM_ENR_BTEAU"));
            inscriptions = await x.LignesAsync($"""
                SELECT i.* FROM rec.Inscription AS i WHERE {EnVigueur} AND EXISTS (SELECT 1 FROM rec.Bateau AS b WHERE b.Id = i.IdBateau AND b.NumeroEnregistrement = @p)
                  AND EXISTS (SELECT 1 FROM v2.DEBITEUR_END AS d JOIN rcs.Adresse AS a ON a.Id = d.DBEND_ID_ADRBS WHERE d.DBEND_ID_INSCR = i.Id)
                ORDER BY i.Id
                """, commande.T("CMDEND_NUM_ENR_BTEAU"), ("@date", date));
        }
        else if (commande.T("CMDEND_ORIGINE") == "ENTREPRISE" && commande["CMDEND_ID_ENTRP"] is int idEntreprise)
        {
            entreprise = await x.UneAsync("SELECT * FROM rcs.Identite WHERE Id = @p", idEntreprise);
            inscriptions = await x.InscriptionsEntrepriseAsync(idEntreprise, types, date);
        }

        // Les inscriptions de chaque type, dans l'ordre des types commandés ; un gage de la catégorie 12 (parts sociales) passe avec les nantissements de parts.
        var parType = new List<(string Type, List<Ligne> Inscriptions)>();
        foreach (var t in types) parType.Add((t, []));
        foreach (var i in inscriptions.OrderBy(i => i.Date("DateInscription")))
        {
            var type = i.T("TypeInscription");
            if (type == "G" && (await x.BiensAsync(i.N("Id"))).FirstOrDefault()?.T("BNCNC_TYPE_CATEGORIE_BIEN") == "12") type = "NP";
            // Un type qui n'est pas commandé (un bateau les rend tous) n'est pas écrit.
            parType.FirstOrDefault(p => p.Type == type).Inscriptions?.Add(i);
        }

        // PlugIn_E_ETAT_ENDETTEMENT refuse l'état d'un bateau ou d'une entreprise introuvable.
        if (commande.T("CMDEND_ORIGINE") is "BATEAU" && bateau is null || commande.T("CMDEND_ORIGINE") is "ENTREPRISE" && entreprise is null) return null;
        await x.EnteteEtatAsync(fraicheur, bateau, entreprise, commande);
        await x.DestinataireAsync(demande);
        foreach (var (type, liste) in parType)
        {
            if (liste.Count == 0) await x.CompositionAsync(type, true, date, null, true, true, true);
            for (var n = 0; n < liste.Count; n++) await x.CompositionAsync(type, false, date, liste[n], n == 0, n == liste.Count - 1, true);
        }
        return SansVides(x._flux.Document);
    }

    /// <summary>Le processus EDIT_INSCR du moteur C++ : l'inscription reçue en masse que l'édition nomme (source IM_INSCR), sinon celle de la demande
    /// (DOSSIER_DEMANDE, séquenceur 3E). Une opération que son script rend conditionnelle (« opé cond si… ») n'est pas écrite ; une ULT vide, si.</summary>
    public static async Task<XmlDocument?> EnMasseAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = new FluxInscriptions(cn, e, "EDIT_INSCR", maintenant, ct);
        var source = e.EntiteSource == "IM_INSCR" ? e.IdSource
            : (await FluxModelesHtml.DossierDemandeAsync(cn, e.IdDemande, ct)).GetValueOrDefault("3E")?.FirstOrDefault();
        if (!int.TryParse(source, CultureInfo.InvariantCulture, out var id)
            || await x.UneAsync("SELECT * FROM v2.EDI_IM_INSCRIPTION WHERE IMINS_ID_IMINS = @p", id) is not { } i) return null;
        var cle = id.ToString(CultureInfo.InvariantCulture);
        x._flux.Etape("inscription");
        var etape = x._flux.Etape("inscription IM");
        var rejet = await x.UneAsync("SELECT * FROM v2.EDI_IM_MOTIF_REJET WHERE IMREJ_VALEUR = TRY_CONVERT(numeric(18, 0), @p)", i.T("IMINS_MOTIF_REJET"));
        etape.Operation("inscription IM").Ult("3E - EDI_IM_INSCRIPTION", cle).Ult("num EDI", i.T("IMINS_NUMERO_EDI"))
            .Ult("type inscription", (await x.TypeAsync(i.T("IMINS_TYPE_INSCRIPTION")))?.T("R_TYPEINSCRI_DEVELOPPE_EDIT"))
            .Ult("num inscription", i.T("IMINS_NUM_INSCRIPTION")).Ult("date inscription", i.DOuVide("IMINS_DATE_INSCRIPTION"))
            .Ult("références", i.T("IMINS_REFERENCE_CONTRAT") is { Length: > 0 } r ? "références : " + r : "").Ult("code motif rejet", i.T("IMINS_MOTIF_REJET"))
            .Ult("3E3 - EDI_IM_MOTIF_REJET", rejet?.T("IMREJ_VALEUR").Trim()).Ult("libellé motif rejet", rejet?.T("IMREJ_LIBELLE"));
        Description(etape, "description du bien IM", "3E - EDI_IM_INSCRIPTION", cle, i.T("IMINS_DESCRIPTION_BIEN"));
        if (i.T("IMINS_TEXTE_COMMENTAIRE") is { Length: > 0 } commentaire)
            etape.Operation("commentaire IM").Ult("3E - EDI_IM_INSCRIPTION", cle).Ult("publiable/non publiable", i.B("IMINS_COMMENTAIRE_PUBLIABLE") ? "publiable" : "non publiable")
                .Ult("texte commentaire", commentaire).Ult("date commentaire", i.DOuVide("IMINS_DATE_COMMENTAIRE")).Ult("opé cond si texte comm vide", commentaire);
        Montant(etape, "montant garanti IM", "3E - EDI_IM_INSCRIPTION", cle, i, "IMINS_");
        if (await x.UneAsync("SELECT * FROM v2.EDI_IM_LOT WHERE IMLOT_ID_IMLOT = @p", i.N("IMINS_ID_IMLOT")) is { } lot)
        {
            etape.Operation("lot IM").Ult("3E1 - EDI_IM_LOT", lot.T("IMLOT_ID_IMLOT")).Ult("date arrivée", lot.DOuVide("IMLOT_DATE_ARRIVEE"))
                .Ult("num EDI", lot.T("IMLOT_NUMERO_EDI")).Ult("num facture", lot.T("IMLOT_NUMERO_FACTURE"));
            if (await x.UneAsync("SELECT * FROM v2.EDI_IM_CREANCIER WHERE IMCRN_ID_IMCRN = @p", lot.N("IMLOT_ID_IMCRN")) is { } creancier)
                etape.Operation("créancier IM").Ult("3E11 - EDI_IM_CREANCIER", creancier.T("IMCRN_ID_IMCRN")).Ult("civilité", await x.CiviliteDeveloppeeAsync(creancier.T("IMCRN_CIVILITE")))
                    .Ult("nom", creancier.T("IMCRN_NOM")).Ult("adresse", await x.AdresseAsync(creancier["IMCRN_ID_ADRBS"], "\r\n"));
        }
        foreach (var d in await x.LignesAsync("SELECT * FROM v2.EDI_IM_DEBITEUR WHERE IMDEB_ID_IMINS = @p ORDER BY IMDEB_NUM_ORDRE, IMDEB_ID_IMDEB", id))
            etape.Operation("débiteur IM").Ult("3E11 - EDI_IM_ DEBITEUR", d.T("IMDEB_ID_IMDEB")).Ult("civilité", await x.CiviliteDeveloppeeAsync(d.T("IMDEB_CIVILITE")))
                .Ult("désignation", d.T("IMDEB_DESIGNATION")).Ult("dénomination", d.T("IMDEB_DENOMINATION")).Ult("adresse", await x.AdresseAsync(d["IMDEB_ID_ADRBS"], "\r\n"))
                .Ult("forme juridique", d.T("IMDEB_LIBELLE_FORME_JURI")).Ult("siren", d.T("IMDEB_NUM_SIREN"));

        var origine = x._flux.Etape("inscription IM origine");
        if (await x.UneAsync("SELECT TOP (1) * FROM v2.EDI_IM_ORIGINE WHERE IMORI_ID_IMINS = @p ORDER BY IMORI_ID_IMORI", id) is { } o)
        {
            origine.Operation("inscription IM origine").Ult("3E4 - EDI_IM_ORIGINE", cle).Ult("civilité", await x.CiviliteDeveloppeeAsync(o.T("IMORI_CIVILITE")))
                .Ult("désignation", o.T("IMORI_DESIGNATION")).Ult("dénomination", o.T("IMORI_DENOMINATION")).Ult("adresse", await x.AdresseAsync(o["IMORI_ID_ADRBS"], "\r\n"))
                .Ult("siren", o.T("IMORI_NUM_SIREN"));
            Description(origine, "description du bien IM origine", "3E4 - EDI_IM_ORIGINE", cle, o.T("IMORI_DESCRIPTION_BIEN"));
            Montant(origine, "montant garanti IM origine", "3E4 - EDI_IM_ORIGINE", cle, o, "IMORI_");
            if (!o.Vide("IMORI_DATE_EXPIRATION") && i.T("IMINS_TYPE_INSCRIPTION").Trim() == "R")
                origine.Operation("date expiration IM origine").Ult("3E - EDI_IM_INSCRIPTION", cle).Ult("type inscription", i.T("IMINS_TYPE_INSCRIPTION"))
                    .Ult("3E4 - EDI_IM_ORIGINE", cle).Ult("date expiration", o.D("IMORI_DATE_EXPIRATION")).Ult("opé cond si date vide ou type <> R", o.D("IMORI_DATE_EXPIRATION"));
        }
        x._flux.Etape("Commit Transaction").Operation("Commit Transaction").Ult("Commit Transaction", "");
        foreach (XmlAttribute a in x._flux.Document.SelectNodes("//ULT/@VALEUR")!.Cast<XmlAttribute>())
            a.Value = a.Value.Replace("\r", ";cr;", StringComparison.Ordinal).Replace("\n", ";lf;", StringComparison.Ordinal);
        return x._flux.Document;

        static void Description(FluxXml.Noeud etape, string operation, string sequenceur, string cle, string texte)
        {
            if (texte.Length > 0) etape.Operation(operation).Ult(sequenceur, cle).Ult("description du bien", texte).Ult("opé cond si description vide", texte);
        }

        static void Montant(FluxXml.Noeud etape, string operation, string sequenceur, string cle, Ligne l, string prefixe)
        {
            if (l.Vide(prefixe + "MONTANT_TOTAL")) return;
            var montant = l.Nombre(prefixe + "MONTANT_TOTAL", "0.####");
            etape.Operation(operation).Ult(sequenceur, cle).Ult("montant total", montant).Ult("monnaie", l.T(prefixe + "MONNAIE")).Ult("opé cond si montant vide", montant);
        }
    }

    /// <summary>
    /// Ce que RIG v2 écrit en extrayant ces documents, fait par la V3 une fois le document rangé (<see cref="ProductionV3"/>), pour les seules éditions de ces
    /// deux processus :
    ///   - ALL_INSCRIPTIONS_LOT2 : les mentions de l'inscription sont marquées éditées (MNMRG_ETAT_EDIT_C) avec la DERNIÈRE édition de ce processus dans son groupe
    ///     (PlugIn_E_ALL_INSCRIPTIONS_LOT2.cs, FT 17849) : le certificat de la mention suivante ne les reprend pas ;
    ///   - ETAT_ENDETTEMENT : la commande sans date d'état prend la date de fraîcheur du jour (CMDEND_DATE_EDITION) : une réédition rend le même état.
    /// </summary>
    public static async Task ApresProductionAsync(SqlConnection cn, int idEdition, DateTime maintenant, CancellationToken ct)
    {
        if (await MoteurModelesHtml.EditionAsync(cn, idEdition, ct) is not { IdDemande: not null } e || !FluxModelesHtml.SaitExtraire(e.Processus, e.Maquette)) return;
        var x = new FluxInscriptions(cn, e, "", maintenant, ct);
        if (e.Processus.Equals("ALL_INSCRIPTIONS_LOT2", StringComparison.OrdinalIgnoreCase))
            await x.EcrireAsync("""
                UPDATE m SET MNMRG_ETAT_EDIT_C = 1
                FROM v2.MENTION_MARGINALE AS m JOIN v2.DEMANDE AS d ON d.DMND_ID_INSCR = m.MNMRG_ID_INSCR
                JOIN v2.DEMANDE_EDITION AS e ON e.DMNED_ID_DMND = d.DMND_ID_DMND
                WHERE e.DMNED_ID_DMNED = @p AND ISNULL(m.MNMRG_ETAT_EDIT_C, 0) = 0
                  AND ISNULL(e.DMNED_NUM_ORDRE_GROUPE, 0) = (SELECT MAX(ISNULL(g.DMNED_NUM_ORDRE_GROUPE, 0)) FROM v2.DEMANDE_EDITION AS g
                                                             WHERE g.DMNED_NUM_GROUPE = e.DMNED_NUM_GROUPE AND g.DMNED_CODE_PROCESSUS = e.DMNED_CODE_PROCESSUS)
                """, idEdition);
        else if (e.Processus.Equals("ETAT_ENDETTEMENT", StringComparison.OrdinalIgnoreCase) && await x.CommandeAsync() is { } commande && commande.Vide("CMDEND_DATE_EDITION"))
            await x.EcrireAsync("UPDATE v2.COMMANDE_ETAT_ENDETTEMENT SET CMDEND_DATE_EDITION = @date WHERE CMDEND_ID_CMDEND = @p AND CMDEND_DATE_EDITION IS NULL",
                commande.N("CMDEND_ID_CMDEND"), ("@date", (await DatesTravail.EnVigueurAsync(cn, null, "WINS", maintenant, ct)).Fraicheur));
    }

    // ------------------------------------------------------------------------------------------------------------- ENTITÉS

    private async Task PreparerAsync()
    {
        _reglages = await LignesAsync("SELECT * FROM v2.INSCRIPTION_PARAMETRE ORDER BY INEDTP_PARAM_DATE_ACTIVATION DESC, INEDTP_ID_INEDTP");
        var greffe = await UneAsync("SELECT * FROM ref.Greffe WHERE Code = @p", await GreffeEditions.CodeGreffeAsync(_cn, _ct));
        (_greffeConnu, _greffe) = (greffe is not null, greffe ?? new([]));
        _coordonnees = await UneAsync("""
            SELECT (SELECT TOP (1) PRMED_TELEPHONE FROM v2.PARAM_EDITIONS) AS Telephone, (SELECT TOP (1) PRMED_TELECOPIE FROM v2.PARAM_EDITIONS) AS Telecopie,
                   (SELECT TOP (1) CourrielRcs FROM ref.InformationGreffe) AS CourrielRcs
            """) ?? new([]);
    }

    private Task<Ligne?> DemandeAsync(int id) => UneAsync("SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND = @p", id);

    /// <summary>Demande.DemandePrincipaleCINS (Demande.cs:241-247) : la demande mère si elle est une CINS, sinon la CINS de l'affaire modifiée en dernier.</summary>
    private async Task<Ligne?> DemandePrincipaleAsync(Ligne demande)
        => demande["DMND_ID_DMND_MERE"] is int mere && await DemandeAsync(mere) is { } m && m.T("DMND_CODE_PROSS") == "CINS" ? m
           : demande["DMND_ID_AFFRE"] is int affaire
               ? await UneAsync("SELECT TOP (1) * FROM v2.DEMANDE WHERE DMND_ID_AFFRE = @p AND DMND_CODE_PROSS = 'CINS' ORDER BY DMND_DATE_MODIFICATION DESC, DMND_ID_DMND", affaire)
               : null;

    private Task<Ligne?> InscriptionLigneAsync(int id) => UneAsync("SELECT * FROM rec.Inscription WHERE Id = @p", id);

    private async Task<Ligne?> CreanceAsync(Ligne inscription) => inscription["IdCreance"] is int id ? await UneAsync("SELECT * FROM rec.Creance WHERE Id = @p", id) : null;

    private Task<List<Ligne>> CreanciersAsync(int inscription) => LignesAsync("SELECT * FROM v2.CREANCIER WHERE CREND_ID_INSCR = @p ORDER BY CREND_NUM_ORDRE, CREND_ID_CREND", inscription);

    private Task<List<Ligne>> DebiteursAsync(int inscription) => LignesAsync("""
        SELECT d.*, (SELECT TOP (1) c.COPBT_PART FROM v2.COPROPRIETE_BATEAU AS c WHERE c.COPBT_ID_COPBT = d.DBEND_ID_COPBT) AS Part
        FROM v2.DEBITEUR_END AS d WHERE d.DBEND_ID_INSCR = @p ORDER BY d.DBEND_ID_DBEND
        """, inscription);

    private Task<List<Ligne>> BiensAsync(int inscription) => LignesAsync("SELECT * FROM v2.BIEN_CONCERNE WHERE BNCNC_ID_INSCR = @p ORDER BY BNCNC_NUM_ORDRE, BNCNC_ID_BNCNC", inscription);

    private Task<List<Ligne>> ActesAsync(int inscription) => LignesAsync("""
        SELECT a.*, c.R_CODEACTEEN_LIBELLE_ECRAN AS LibelleActe
        FROM v2.ACTE_ENDETTEMENT AS a LEFT JOIN v2.CODE_ACTE_END AS c ON c.R_CODEACTEEN_VALEUR = a.ACEND_CODE_ACTE_END
        WHERE a.ACEND_ID_INSCR = @p ORDER BY a.ACEND_ID_ACEND
        """, inscription);

    private Task<List<Ligne>> MentionsAsync(int inscription) => LignesAsync("SELECT * FROM v2.MENTION_MARGINALE WHERE MNMRG_ID_INSCR = @p ORDER BY MNMRG_ID_MNMRG", inscription);

    private Task<Ligne?> WarrantAsync(int inscription) => UneAsync("SELECT TOP (1) * FROM v2.WARRANT WHERE WARRAN_ID_INSCR = @p ORDER BY WARRAN_ID_WARRAN", inscription);

    /// <summary>La commande de l'état : celle que l'édition nomme (source CMD_ETAT_END), sinon celle de la demande.</summary>
    private async Task<Ligne?> CommandeAsync()
        => _e.EntiteSource == "CMD_ETAT_END"
            ? int.TryParse(_e.IdSource, CultureInfo.InvariantCulture, out var id) ? await UneAsync("SELECT * FROM v2.COMMANDE_ETAT_ENDETTEMENT WHERE CMDEND_ID_CMDEND = @p", id) : null
            : await UneAsync("SELECT TOP (1) * FROM v2.COMMANDE_ETAT_ENDETTEMENT WHERE CMDEND_ID_DMND = @p ORDER BY CMDEND_ID_CMDEND", _e.IdDemande ?? 0);

    /// <summary>Une inscription i encore publiée à @date : ni périmée, ni radiée, diffusée.</summary>
    private const string EnVigueur = """
        (i.DatePeremption >= @date OR i.DatePeremption IS NULL) AND i.DateDiffusion <= @date
        AND NOT EXISTS (SELECT 1 FROM v2.RADIATION_TOTALE AS r WHERE r.RDTTL_ID_INSCR = i.Id AND r.RDTTL_DATE_RADIATION <= @date)
        """;

    /// <summary>Entreprise.GetInscriptionsForEtatEndettement (_Dossier\Entreprise.cs:168-222) : les inscriptions en vigueur où l'entreprise est débitrice, des types
    /// commandés ; avec un nantissement de parts (NP), aussi les gages de la catégorie 12.</summary>
    private async Task<List<Ligne>> InscriptionsEntrepriseAsync(int entreprise, string[] types, DateTime date)
    {
        const string debitrice = "FROM v2.DEBITEUR_END AS d JOIN rec.Inscription AS i ON i.Id = d.DBEND_ID_INSCR JOIN rcs.Adresse AS a ON a.Id = d.DBEND_ID_ADRBS WHERE d.DBEND_ID_RPRTR = @p AND " + EnVigueur;
        var liste = (await LignesAsync($"SELECT i.* {debitrice} ORDER BY i.NumeroInscription", entreprise, ("@date", date)))
            .Where(i => types.Contains(i.T("TypeInscription"), StringComparer.OrdinalIgnoreCase)).ToList();
        if (types.Contains("NP"))
            foreach (var g in await LignesAsync($"""
                SELECT i.* {debitrice} AND i.TypeInscription = 'G' AND EXISTS (SELECT 1 FROM v2.BIEN_CONCERNE AS b WHERE b.BNCNC_ID_INSCR = i.Id AND b.BNCNC_TYPE_CATEGORIE_BIEN = '12')
                ORDER BY i.NumeroInscription
                """, entreprise, ("@date", date)))
                if (liste.All(i => i.N("Id") != g.N("Id"))) liste.Add(g);
        return liste;
    }

    // ------------------------------------------------------------------------------------------------------------- ÉTAPES DES LETTRES ET CERTIFICATS

    private FluxXml.Noeud Etape(string libelle) => _flux.Etape(libelle, false);

    /// <summary>enteteEditionRcs.EtpEnteteEditionRcs (sans action ni dossier RCS : l'opération « dossier RCS » est vide).</summary>
    private async Task EnteteEditionAsync(Ligne demande, Ligne? principale, Ligne? inscription)
    {
        var etape = Etape("enteteEditionRcs");
        var facture = await FactureAsync(demande) ?? (principale is null ? null : await FactureAsync(principale));
        etape.Operation("demande").Ult("NumDemande", demande.T("DMND_NUM_DEMANDE")).Ult("NumParticulier", inscription?.T("NumeroInscription"))
            .Ult("NumFacture", facture?.T("FACTU_NUMERO_FACTURE"));
        Coordonnees(etape).Ult("MailRCS", _coordonnees.T("CourrielRcs"));
        AdresseGreffe(etape);
        etape.Operation("dossier RCS");
        (await ReferencesClientAsync(etape, demande)).Ult("adresse destinataire", (_e.Designation + "|" + _e.BlocAdresse).Replace("\r\n", "|", StringComparison.Ordinal));
        await InterlocuteurAsync(etape, demande, principale);
        // DemandeEditionPourServices.GetLibelleModeEnvoi : un seul mode, la lettre simple n'est pas dite.
        var mode = (await UneAsync("SELECT DMNED_MODE_ENVOI FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @p", _e.Id))?.N("DMNED_MODE_ENVOI") switch
        {
            16 => "Lettre suivie", 32 => "Lettre suivie avec signature", 64 => "Lettre recommandée avec AR", 128 => "Envoi au coffre", 256 => "Envoi au tribunal digital",
            512 => "Envoi par courriel", 1024 => "Envoi en LR", _ => "",
        };
        etape.Operation("Edition").Ult("ModeEnvoi", mode);
    }

    private Task<Ligne?> FactureAsync(Ligne demande) => UneAsync("SELECT TOP (1) * FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @p ORDER BY FACTU_NUMERO_FACTURE", demande.T("DMND_NUM_DEMANDE"));

    /// <summary>Demande.factureByAffaire : la première facture de l'affaire.</summary>
    private async Task<Ligne?> FactureAffaireAsync(Ligne demande) => demande["DMND_ID_AFFRE"] is int affaire
        ? await UneAsync("""
            SELECT TOP (1) f.* FROM v2.FACTURE AS f JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE WHERE d.DMND_ID_AFFRE = @p
            ORDER BY f.FACTU_DATE_CREATION, f.FACTU_NUMERO_FACTURE
            """, affaire)
        : null;

    private FluxXml.Noeud Coordonnees(FluxXml.Noeud etape)
        => etape.Operation("coordonnees").Ult("Telephone", _coordonnees.T("Telephone")).Ult("Telecopie", _coordonnees.T("Telecopie"));

    private void AdresseGreffe(FluxXml.Noeud etape)
    {
        if (!_greffeConnu) return;
        string V(string c) => _greffe.T(c);
        etape.Operation("Adresse greffe").Ult("adresse greffe", V("PiedPageLigne1") + "|" + V("PiedPageLigne2") + "|" + V("PiedPageLigne3"))
            .Ult("adresse greffe DCA", $"{V("SuiteAdresse")} {V("NumeroVoie")} {V("TypeVoie")} {V("NomVoie")} {V("BoitePostale")}|{V("CodePostal")} {V("LocalitePostale")} {V("Cedex")}")
            .Ult("localité", V("LibelleEdition")).Ult("nom", V("NomGreffe"));
    }

    /// <summary>CaracteristiquesGreffe.EtpCaracteristiquesGreffe.</summary>
    private void Greffe()
    {
        var etape = Etape("greffe");
        etape.Operation("donnees").Ult("NomGreffe", _greffe.T("LibelleEdition"));
        Coordonnees(etape);
        AdresseGreffe(etape);
    }

    private async Task<FluxXml.Noeud> ReferencesClientAsync(FluxXml.Noeud etape, Ligne demande)
    {
        var references = (await FactureAffaireAsync(demande))?.T("FACTU_REFERENCES_CLIENT") ?? "";
        if (references == "") references = _e.Reference;
        return etape.Operation("références client").Ult("références client", references == "" ? "non indiquées" : references);
    }

    /// <summary>CaracteristiquesIdentiteInterlocuteur.OpeInterlocuteur : l'agent de la demande, et celui de la demande CINS principale.</summary>
    private async Task InterlocuteurAsync(FluxXml.Noeud etape, Ligne demande, Ligne? principale)
    {
        async Task<string> Agent(Ligne? d)
        {
            if (d?["DMND_ID_UTLST"] is not int id || await UneAsync("SELECT TOP (1) Prenom, Nom, Abrege FROM soc.Compte WHERE IdV2 = @p", id) is not { } u) return "";
            return await GreffeEditions.ReglageAsync(_cn, "INITIALES_POUR_INTERLOCUTEUR", _ct) == "1" ? u.T("Abrege") : FluxEditionsRcs.PremieresMajuscules(u.T("Prenom")) + " " + u.T("Nom");
        }
        etape.Operation("interlocuteur").Ult("'Votre interlocuteur :'", "Votre interlocuteur :").Ult("interlocuteur", await Agent(demande)).Ult("interlocuteur inscription", await Agent(principale));
    }

    /// <summary>CaracteristiquesInscription.EtpCaracteristiquesInscription.</summary>
    private async Task CaracteristiquesInscriptionAsync(Ligne demande, Ligne? inscription, int actes, DateTime travail, DateTime fraicheur)
    {
        var etape = Etape("caractéristiques inscription");
        etape.Operation("éditer civilité");
        etape.Operation("dates travail WINS").Ult("date de travail", Jour(travail)).Ult("date de fraîcheur", Jour(fraicheur));
        etape.Operation("plusieurs actes").Ult("'LibPieces'", inscription is null ? "" : actes > 1 ? "des pièces suivantes : " : "de la pièce suivante : ");
        await InscriptionOperationAsync(etape, inscription, fraicheur, true);
        etape.Operation("type inscription").Ult("text certificat mention", inscription is null ? "" : Reglage(inscription, "TextCertifMentionMarge"));
        var (nature, preposition) = demande.T("DMND_CODE_PROSS") switch
        {
            "CINS" or "CINSM" => ("Inscription", "d'inscription"),
            "MMA" => ("Modification", "de modification"),
            "RAD_INS" => ("Radiation", "de radiation"),
            "REN" => ("Renouvellement", "de renouvellement"),
            _ => ("", ""),
        };
        etape.Operation("nature formalité").Ult("nature formalité", nature).Ult("nature formalité avec préposition", preposition);

        // La saisie interrompue d'une demande mise en attente ou réclamée : le type et le débiteur y sont, l'inscription n'existe pas encore.
        var operation = etape.Operation("Informations interrompues");
        if (demande.T("DMND_INTERROMPU") is not { Length: > 0 } interrompu) return;
        XElement saisie;
        try { saisie = XElement.Parse(interrompu); }
        catch (XmlException) { return; }
        var type = Saisi(saisie, "ultTypeInscription", "OPE_TYPE_INSCRIPTION", null) ?? "";
        string[] designations = ["ultDesignationEntreprise", "ultDenomination", "ultDesignation"];
        operation.Ult("LibelleTypeInscriptionInterrompue", (await TypeAsync(type))?.T("R_TYPEINSCRI_LIBELLE_ECRAN") ?? type)
            .Ult("LibelleSirenDebiteurInterrompue", Saisi(saisie, "ultSiren", "OPEG_DEBITEUR", 1))
            .Ult("LibelleDenoDesiDebiteurInterrompue", designations.Select(d => Saisi(saisie, d, "OPEG_DEBITEUR", 1)).FirstOrDefault(d => !string.IsNullOrEmpty(d)));
    }

    /// <summary>Demande.GetValeurInInterrompu (Demande.cs:3004-3052) : la valeur du champ <paramref name="champ"/> s'il est seul de ce nom, sinon le seul de
    /// l'opération <paramref name="operation"/>, sinon celui de l'opération numéro <paramref name="ordre"/> ; null si le doute reste.</summary>
    private static string? Saisi(XElement saisie, string champ, string operation, int? ordre)
    {
        if (saisie.Element("metierBase") is not null) return null;
        var champs = saisie.DescendantsAndSelf(champ).ToList();
        if (champs.Count > 1) champs = [.. champs.Where(c => c.Parent!.Name.LocalName.Contains(operation, StringComparison.Ordinal))];
        if (champs.Count > 1) champs = [.. champs.Where(c => ordre is { } n && (string?)c.Parent!.Attribute("NumOrdre") == n.ToString(CultureInfo.InvariantCulture))];
        return champs.Count == 1 ? champs[0].LastAttribute?.Value : null;
    }

    /// <summary>CaracteristiquesDossier.EtpCaracteristiquesDossier : l'étape « références ».</summary>
    private async Task ReferencesAsync(Ligne demande, Ligne? principale, Ligne? inscription)
    {
        var etape = Etape("références");
        etape.Operation("adresse destinataire").Ult("bloc adresse destinataire", _e.Designation + "|" + _e.BlocAdresse);
        await ReferencesClientAsync(etape, demande);
        var facture = principale is null ? null : await FactureAsync(principale);
        var action = await ActionAsync(demande);
        etape.Operation("nos références").Ult("'N° de demande :'", "N° de demande :").Ult("DMND_NUM_DEMANDE", demande.T("DMND_NUM_DEMANDE"))
            .Ult("'N° d'inscription :'", "N° d'inscription :").Ult("INEDT_NUM_INSCRIPTION", inscription?.T("NumeroInscription"))
            .Ult("INEDT_DATE_INSCRIPTION", inscription?.DOuVide("DateInscription"))
            .Ult("INEDT_TYPE_INSCRIPTION", inscription is null ? "" : (await TypeAsync(inscription.T("TypeInscription")))?.T("R_TYPEINSCRI_DEVELOPPE_EDIT"))
            .Ult("'Facture n° :'", "Facture n° :").Ult("FACTU_NUMERO_FACTURE", facture?.T("FACTU_NUMERO_FACTURE")).Ult("FACTU_NUM_DEMANDE", facture?.T("FACTU_NUM_DEMANDE"))
            .Ult("DATE_ARRIVEE", action?.D("DateArrivee"));
        await InterlocuteurAsync(etape, demande, principale);
    }

    private async Task<Ligne?> ActionAsync(Ligne demande) => demande["DMND_ID_ACTRC"] is int id ? await UneAsync("SELECT DateArrivee FROM rcs.Action WHERE Id = @p", id) : null;

    /// <summary>TexteLettre.EtpTexteLettre, sans les demandes filles : la civilité du destinataire, l'objet, les pièces jointes (celles de la demande CINS principale).</summary>
    private async Task TexteLettreAsync(Ligne demande, Ligne? principale, Ligne? inscription)
    {
        var etape = Etape("texte lettre");
        // OpeALattentionDe(demandePrincipale) : le client d'expédition, sinon celui de la facture ; sans civilité ou société : « Madame, Monsieur » (ND).
        Ligne? client = null;
        var attention = "";
        if (principale is not null)
        {
            attention = (await UneAsync("SELECT TOP (1) X_EXPRM_ALATTENTION FROM v2.EXPRIMER WHERE X_EXPRM_ID_DMND = @p", principale.N("DMND_ID_DMND")))?.T("X_EXPRM_ALATTENTION") ?? "";
            var idClient = principale["DMND_ID_CLIENT_EXPEDITION"] ?? (await FactureAsync(principale))?["FACTU_ID_CLIEN"];
            if (idClient is not null) client = await UneAsync("SELECT Civilite FROM rec.Client WHERE Id = @p", idClient);
        }
        var civilite = await ReferenceAsync("ref.Civilite", "Code", client?.T("Civilite") is { Length: > 0 } c && c != "PM" ? c : "ND");
        etape.Operation("a l’attention de").Ult("R_CIVILITE_DEVELOPPE_EDIT", civilite?.T("LibelleDeveloppe")).Ult("R_CIVILITE_POLITESSE_SIMPLE", civilite?.T("PolitesseSimple"))
            .Ult("à l'attention de", attention);

        // ObjetEnvoi : le type de demande, « d' » devant une voyelle.
        var categorie = demande["DMND_ID_CTGR"] is int idCategorie ? await UneAsync(FluxEditionsRcs.TypeDeDemande, idCategorie) : null;
        static string De(string s) => s.Length > 0 && "AEIOU".Contains(char.ToUpperInvariant(s[0]), StringComparison.Ordinal) ? "d'" : "de ";
        var (libelle, edition) = (categorie?.T("Libelle") ?? "", categorie?.T("LibelleEdition") ?? "");
        if (libelle.Length > 0) libelle = De(libelle) + char.ToLower(libelle[0], FluxModelesHtml.Fr) + libelle[1..];
        edition = De(edition) + edition;
        etape.Operation("objet de l'envoi").Ult("date arrivee", (await ActionAsync(demande))?.D("DateArrivee"))
            .Ult("texte objet regul", $"Nous vous informons que votre demande {libelle} a été prise sous le n° {inscription?.T("NumeroInscription")}"
                                      + (inscription is null ? "" : " le " + inscription.D("DateInscription")) + " par les services du greffe.")
            .Ult("texte objet attente", $"Suite au contrôle de légalité et de conformité du greffier, nous vous informons que votre demande {edition} a été mise en attente par les services du greffe.")
            .Ult("objet envoi", $"Votre demande {edition} a été régularisée par les services du greffe. Vous trouverez sous ce pli :")
            .Ult("objet envoi CINS", $"Votre demande {edition} a été régularisée par les services du greffe.");

        foreach (var piece in await LignesAsync("""
            SELECT de.DMNED_NOMBRE_EXEMPLAIRE, ISNULL(m.MQTT_LIBELLE, de.DMNED_LIBELLE_DOCUMENT) AS Modele
            FROM v2.DEMANDE_EDITION AS de LEFT JOIN v2.MAQUETTE AS m ON m.MQTT_CODE_MAQUETTE = de.DMNED_CODE_MAQUETTE
            WHERE de.DMNED_ID_DMND = @p AND (de.DMNED_IMPRESSION = 1 OR de.DMNED_ENVOI_PAR_MAIL = 1) AND ISNULL(de.DMNED_NATURE_EDITION, '') <> 'RECLAMATION'
              AND de.DMNED_ID_DMNED <> @edition AND ISNULL(de.DMNED_NUM_GROUPE, '') = @groupe AND ISNULL(de.DMNED_DESIGNATION_DESTINATAIRE, '') <> 'Document interne'
            ORDER BY de.DMNED_IMPRIMANTE, de.DMNED_NUM_ORDRE_GROUPE, de.DMNED_ID_DMNED
            """, (principale ?? demande).N("DMND_ID_DMND"), ("@edition", _e.Id), ("@groupe", _e.Groupe)))
        {
            var modele = piece.T("Modele");
            etape.Operation("piece jointe").Ult("code modele doc", modele.Length == 0 ? "" : char.ToUpper(modele[0], FluxModelesHtml.Fr) + modele[1..])
                .Ult("nb exemplaires", piece.N("DMNED_NOMBRE_EXEMPLAIRE").ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>EvtAttenduAndMotifEvt : la réclamation, le refus ou l'attente de la demande, et ses motifs encore attendus.</summary>
    private async Task EvenementAttenduAsync(Ligne demande)
    {
        if (await UneAsync("""
            SELECT TOP (1) e.*, t.R_TYPEEVENEM_VALEUR AS Type, t.R_TYPEEVENEM_DEVELOPPE_EDIT AS LibelleType, t.R_TYPEEVENEM_UTILISABLE_SAISIE AS Utilisable,
                   (SELECT TOP (1) d.EVATDT_DATE_TRAITEMENT FROM v2.EVENEMENT_ATTENDU_DETAIL AS d WHERE d.EVATDT_ID_EVNAT = e.EVNAT_ID_EVNAT AND d.EVATDT_ETAT_DEMANDE = 'N'
                    ORDER BY d.EVATDT_ID_EVATDT DESC) AS DateRejet
            FROM v2.EVENEMENT_ATTENDU AS e LEFT JOIN v2.TYPE_EVENEMENT AS t ON t.R_TYPEEVENEM_VALEUR = e.EVNAT_TYPE_EVENEMENT
            WHERE e.EVNAT_ID_DMND = @p AND ISNULL(e.EVNAT_TYPE_EVENEMENT, '') <> 'RETOURNER' ORDER BY e.EVNAT_ID_EVNAT
            """, demande.N("DMND_ID_DMND")) is not { } evenement) return;
        var etape = Etape("éditer évènement attendu et motif");
        var utilisable = evenement.B("Utilisable");
        etape.Operation("EVENEMENT_ATTENDU").Ult("EVNAT_TYPE_EVENEMENT", utilisable ? evenement.T("LibelleType") : "").Ult("EVNAT_DATE_TRANSMIS", utilisable ? evenement.D("EVNAT_DATE_TRANSMIS") : "")
            .Ult("DATE_REJET", evenement.DOuVide("DateRejet")).Ult("DMND_NUM_DEMANDE", demande.T("DMND_NUM_DEMANDE"));
        foreach (var motif in await LignesAsync("SELECT * FROM v2.MOTIF_EVENEMENT WHERE MTFEV_ID_EVNAT = @p AND ISNULL(MTFEV_ETAT_SURVENU, 0) = 0 ORDER BY MTFEV_ID_MTFEV", evenement.N("EVNAT_ID_EVNAT")))
        {
            var texte = motif.T("MTFEV_TEXTE_MOTIF");
            etape.Operation("MOTIF_EVENEMENT").Ult("MTFEV_CODE_MOTIF", motif.T("MTFEV_CODE_MOTIF")).Ult("MTFEV_TEXTE_MOTIF", texte == "" ? "" : (texte.StartsWith('-') ? "" : "- ") + texte + "|");
        }
    }

    // ------------------------------------------------------------------------------------------------------------- ÉTAPES DE L'ÉTAT D'ENDETTEMENT

    /// <summary>EnteteEtatEndettement : la date de fraîcheur, l'entreprise et son siège (ou le bateau), l'adresse demandée si elle n'est pas le siège.</summary>
    private async Task EnteteEtatAsync(DateTime fraicheur, Ligne? bateau, Ligne? entreprise, Ligne commande)
    {
        var etape = Etape("Entete etat endettement");
        etape.Operation("InfosDiverses").Ult("DateFraicheur", Jour(fraicheur));
        int? siege = null;
        if (entreprise is not null)
        {
            siege = await SiegeAsync(entreprise);
            etape.Operation("Entreprise").Ult("ENTRP_DESIGNATION", entreprise.T("Denomination")).Ult("ENTRP_ID_ADRBS", await AdresseAsync(entreprise["IdAdresse"]))
                .Ult("ENTRP_SIREN", entreprise.T("SirenDeclare")).Ult("AdresseSiege", await AdresseAsync(siege));
        }
        else if (bateau is not null) Bateau(etape, bateau, null);
        object? autre = null;
        if (siege is not null)
        {
            var debiteur = commande["CMDEND_ID_DBEND"] is int id ? (await UneAsync("SELECT DBEND_ID_ADRBS FROM v2.DEBITEUR_END WHERE DBEND_ID_DBEND = @p", id))?["DBEND_ID_ADRBS"] : null;
            if (debiteur is int d && d != siege) autre = d;
            else if (commande["CMDEND_ID_ADRBS_CONCERNANT"] is int concernant && concernant != siege) autre = concernant;
        }
        etape.Operation("Concernant").Ult("AnnoncerAdresseCommandeeSiDiffSiege", autre is null ? "" : "Réquisition concernant l'adresse : ")
            .Ult("AdresseCommandeeSiDiffSiege", await AdresseAsync(autre));
    }

    /// <summary>OPE_ENTREPRISE, « Adresse du siège » : du dernier dossier de l'entreprise (en cours d'abord, par son SIREN sinon par sa fiche), l'établissement principal d'une
    /// personne physique (à défaut hors ressort, HRP), le siège d'une société, sinon l'établissement référent ; d'un non-inscrit, son premier établissement.</summary>
    private async Task<int?> SiegeAsync(Ligne entreprise)
    {
        const string dossierDe = """
            SELECT TOP (1) d.Id, d.TypeRcs, (SELECT TOP (1) 1 FROM v2.INSCRIT_PP AS p WHERE p.INSPP_ID_DSRCS = d.Id) AS EstPp, m.INSPM_ID_INSPM, f.SiegeEtranger
            FROM rcs.Dossier AS d OUTER APPLY (SELECT TOP (1) * FROM v2.INSCRIT_PM AS x WHERE x.INSPM_ID_DSRCS = d.Id) AS m
            LEFT JOIN ref.FormeJuridique AS f ON f.Code = m.INSPM_FORME_JURIDIQUE_UTI
            """;
        const string dernier = " ORDER BY CASE WHEN d.DateRadiation IS NULL THEN 1 ELSE 2 END, d.DateImmatriculation DESC";
        var id = entreprise.N("Id");
        var dossier = await UneAsync($"{dossierDe} WHERE d.IdIdentite = @p{dernier}", id);
        if (dossier is not null && entreprise.T("SirenDeclare") is { Length: > 0 } siren) dossier = await UneAsync($"{dossierDe} WHERE d.Siren = @p{dernier}", siren) ?? dossier;
        if (dossier is null)
            return (await UneAsync("""
                SELECT TOP (1) e.ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT AS e
                WHERE e.ETBLS_ID_NINSC = (SELECT MAX(n.NINSC_ID_NINSC) FROM v2.NON_INSCRIT AS n WHERE n.NINSC_ID_RPRTR = @p) ORDER BY e.ETBLS_NUM_ORDRE, e.ETBLS_ID_ETBLS
                """, id))?["ETBLS_ID_ADRBS"] as int?;

        async Task<int?> Etablissement(string condition, string ordre = "ETBLS_NUM_ORDRE, ETBLS_TYPE_ADRESSE DESC") => (await UneAsync(
            $"SELECT TOP (1) ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @p AND ETBLS_SUPPRIME = 0 AND {condition} ORDER BY {ordre}", dossier.N("Id")))?["ETBLS_ID_ADRBS"] as int?;
        if (!dossier.Vide("EstPp") && (await Etablissement("(ETBLS_TYPE_ADRESSE LIKE 'EP%' OR ETBLS_TYPE_ADRESSE = 'APA')") ?? await Etablissement("ETBLS_TYPE_ADRESSE = 'HRP'")) is { } principal) return principal;
        var societe = !dossier.Vide("INSPM_ID_INSPM");
        if (societe && await Etablissement("ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM')", "ETBLS_ID_ETBLS") is { } siege) return siege;
        // DossierRCS.EtablissementReferent : une société de type 1 au siège français n'a pas d'autre référent que son siège.
        if (societe && dossier.T("TypeRcs") is var type && type != "AC" && type.Length > 1 && type[1] == '1' && dossier.T("SiegeEtranger") != "1") return null;
        return await Etablissement("""
            ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM')
            AND (ETBLS_CODE_GREFFE IS NULL OR ETBLS_CODE_GREFFE = (SELECT TOP (1) CodeGreffePourAdresse FROM ref.InformationGreffe))
            """, "CASE WHEN ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN ETBLS_TYPE_ADRESSE = 'EC' THEN 2 ELSE 3 END, ETBLS_NUM_ORDRE");
    }

    /// <summary>DestinataireEdition.GetDestinataireEditionClient : le client de la première facture de l'affaire.</summary>
    private async Task DestinataireAsync(Ligne demande)
    {
        var f = await FactureAffaireAsync(demande);
        Etape("Destinataire edition").Operation("Destinataire client").Ult("références client", f is null ? "non indiquées" : f.T("FACTU_DESIGNATION_FACTURATION"))
            .Ult("adresse client", f is null ? "" : $"{f.T("FACTU_LIGNE_ADRESSE_FACTURATION")} {f.T("FACTU_CODE_POSTAL_FACTURATION")} {f.T("FACTU_LOCALITE_POSTALE_FACTURATION")}");
    }

    /// <summary>CompositionInscription.EtpCompositionInscription : le titre du type (et « néant »), l'inscription et tout ce qu'elle porte, le texte particulier du type.
    /// <paramref name="aLaDate"/> : seules les mentions au plus tard à <paramref name="date"/> sont annoncées et écrites.</summary>
    private async Task CompositionAsync(string type, bool neant, DateTime date, Ligne? inscription, bool premiere, bool derniere, bool aLaDate)
    {
        var etape = Etape("CompositionInscription");
        var particulier = Reglage(type, "EditionTexteParticulier", date);
        if (premiere)
        {
            var phrase = neant ? Reglage(type, "EditionNeantPhrase", date) : "";
            etape.Operation("BlocTitreNeant").Ult("Titre", Reglage(type, "EditionTitre", date)).Ult("TexteLegaux", Reglage(type, "EditionTexteLegaux", date))
                .Ult("PhraseNeant", phrase + (phrase != "" && particulier != "" ? "|" : "")).Ult("TexteParticulier", particulier);
        }
        if (inscription is not null)
        {
            var id = inscription.N("Id");
            var debiteurs = await DebiteursAsync(id);
            await InscriptionOperationAsync(etape, inscription, date, aLaDate);
            if (inscription["IdBateau"] is int idBateau && await UneAsync("SELECT * FROM rec.Bateau WHERE Id = @p", idBateau) is { } bateau) Bateau(etape, bateau, debiteurs);
            if (await CreanceAsync(inscription) is { } creance) Creance(etape, creance, inscription);
            foreach (var a in await ActesAsync(id)) Acte(etape, a);
            foreach (var b in await BiensAsync(id))
            {
                await BienAsync(etape, b);
                if (await UneAsync("SELECT TOP (1) * FROM v2.PARTS_NANTIES WHERE PRTNA_ID_BNCNC = @p ORDER BY PRTNA_ID_PRTNA", b.N("BNCNC_ID_BNCNC")) is { } parts) await PartsAsync(etape, parts);
            }
            foreach (var d in debiteurs) await DebiteurAsync(etape, d, true);
            var creanciers = await CreanciersAsync(id);
            foreach (var c in creanciers) await CreancierAsync(etape, c, true);
            if (creanciers.FirstOrDefault() is { } premier && await DomicileAsync(premier) is { } domicile)
                etape.Operation("DOMICILE_ELU").Ult("DMCEL_TEXTE", domicile.T("DMCEL_TEXTE")).Ult("DMCEL_ADRESSE", await AdresseAsync(domicile["DMCEL_ID_ADRBS"], "|"));
            foreach (var m in (await MentionsAsync(id)).Where(m => !aLaDate || m.Date("MNMRG_DATE").Date <= date.Date)) Mention(etape, m);
            if (await WarrantAsync(id) is { } warrant) Warrant(etape, warrant, inscription);
            foreach (var a in await LignesAsync("SELECT * FROM v2.ACTEUR_INSCRIPTION WHERE ACTINS_ID_INSCR = @p ORDER BY ACTINS_ID_ACTINS", id)) await ActeurAsync(etape, type, a);
            foreach (var z in await LignesAsync("SELECT * FROM v2.ZONE_NOTE WHERE ZNNT_ID_INSCR = @p ORDER BY ZNNT_ID_ZNNT", id))
                etape.Operation("ZONE_NOTE").Ult("ZNNT_TEXTE", z.T("ZNNT_TEXTE")).Ult("LibelleZoneNote", z.T("ZNNT_TEXTE") != "" && z.B("ZNNT_PUBLIABLE") ? z.T("ZNNT_TEXTE") + " | " : "");
        }
        if (derniere && particulier != "") etape.Operation("TexteParticulier").Ult("TexteParticulier", particulier);
    }

    // ------------------------------------------------------------------------------------------------------------- OPÉRATIONS (OperationMetier\)

    /// <summary>« Libellé : valeur| » si la valeur n'est pas vide : la forme des ULT « Libelle… » des opérations.</summary>
    private static string Dit(string libelle, string valeur, string fin = "|") => valeur == "" ? "" : libelle + valeur + fin;

    /// <summary>OPE_INSCRIPTION.</summary>
    private async Task InscriptionOperationAsync(FluxXml.Noeud etape, Ligne? i, DateTime fraicheur, bool aLaDate)
    {
        var o = etape.Operation("INSCRIPTION");
        if (i is null) return;
        var renouvelee = i["IdInscriptionPrecedente"] is int idPrecedente ? await InscriptionLigneAsync(idPrecedente) : null;
        var annoncer = (await MentionsAsync(i.N("Id"))).Any(m => !aLaDate || m.Date("MNMRG_DATE") <= fraicheur);
        var numero = i.T("NumeroInscription");
        o.Ult("type inscription", (await TypeAsync(i.T("TypeInscription")))?.T("R_TYPEINSCRI_DEVELOPPE_EDIT")).Ult("INEDT_DATE_INSCRIPTION", i.DOuVide("DateInscription")).Ult("INEDT_DATE_EFFET", i.DOuVide("DateEffet"))
            .Ult("Renouvellement", renouvelee is null ? "" : $"Renouvelle l’inscription n° {renouvelee.T("NumeroInscription")} du {renouvelee.D("DateInscription")}")
            .Ult("AnnoncerMentionsMarginales", annoncer ? "Mentions marginales :" : "").Ult("INEDT_NUM_INSCRIPTION", numero).Ult("'NumInscription'", numero == "" ? "" : "N° d'inscription : ");
    }

    /// <summary>OPE_BATEAU ; <paramref name="debiteurs"/> : leur part de copropriété fait la fraction indivise grevée.</summary>
    private static void Bateau(FluxXml.Noeud etape, Ligne b, List<Ligne>? debiteurs)
    {
        var navire = b.B("EstNavire");
        var (nom, numero, port) = (b.T("Nom"), b.T(navire ? "NumeroEnregistrement" : "Abrege"), b.T("Port"));
        var (lieu, date) = (b.T("LieuImmatriculation"), b.DOuVide("DateImmatriculation"));
        var immatriculation = date != "" ? "Immatriculé le " + date + (lieu != "" ? " à/au " + lieu : "") : lieu != "" ? "Lieu d'immatriculation : " + lieu : "";
        var fraction = (debiteurs ?? []).Sum(d => d["Part"] is { } p ? Convert.ToDecimal(p, CultureInfo.InvariantCulture) : 0m);
        var texte = fraction.ToString(Montants);
        etape.Operation("BATEAU").Ult("LibelleBateauOuNavire", navire ? "Navire : " : "Bateau : ").Ult("BTEAU_NOM", nom)
            .Ult("LibelleNomBateau", Dit($"Nom ou devise du {(navire ? "navire" : "bateau")} : ", nom, "")).Ult("BTEAU_NUM_ENREGISTREMENT_IMMATRICULATION", numero)
            .Ult("LibelleNumEnrImmat", Dit(navire ? "N° d'enregistrement : " : "N° d'immatriculation : ", numero)).Ult("BTEAU_PORT", port).Ult("LibellePortBateau", Dit("Port d’enregistrement : ", port))
            .Ult("BTEAU_LIEU_IMMAT", lieu).Ult("BTEAU_DATE_IMMAT", date).Ult("LibelleLieuDateImmat", Dit("", immatriculation)).Ult("BTEAU_FRACTION_INDIVISE_GREVEE", texte)
            .Ult("LibelleFractionIndiviseGrevee", fraction == 0 ? "" : "Fraction indivise grevée : " + texte + "%|");
    }

    /// <summary>OPE_CREANCE_END : chaque clause n'est dite que si le réglage du type d'inscription la montre.</summary>
    private void Creance(FluxXml.Noeud etape, Ligne c, Ligne inscription)
    {
        var montant = c.Vide("MontantTotal") ? "" : c.Nombre("MontantTotal", "N2");
        var taux = c.T("TauxInteret");
        if (!c.Vide("TauxInteret") && Regex.IsMatch(taux, @"^[-+]?\d*[.,]?\d*$", RegexOptions.CultureInvariant)) taux += " %";
        var (expiration, futures) = (c.DOuVide("DateExpiration"), c.T("CreancesFutures"));
        var (article244, dispositions) = (c.B("Article244") ? "Oui" : "Non", c.B("DispositionsParticulieres") ? "Oui" : "Non");
        string Montre(string reglage, string texte) => Reglage(inscription, reglage) is "1" or "2" or "3" or "4" ? texte : "";
        var o = etape.Operation("CREANCE_END").Ult("'montant garanti'", "montant garanti").Ult("'somme conservée'", "somme conservée : ").Ult("CNEND_MONTANT_TOTAL", montant)
            .Ult("CNEND_MONNAIE", c.T("Monnaie")).Ult("LibelleMontantMonnaie", Dit("Montant : ", montant, " " + c.T("Monnaie")))
            .Ult("CNEND_DATE_EXPIRATION", expiration).Ult("LibelleDateExigibilite", Montre("EtatCreEndDateExigibilite", Dit("Date de son exigibilité (ou éléments permettant de la déterminer)  : ", expiration)))
            .Ult("CNEND_TAUX_INTERET", taux).Ult("LibelleTauxInterets", Montre("EtatCreEndTauxInteret", Dit("Taux d’intérêts : ", taux)))
            .Ult("CNEND_CREANCES_FUTURES", futures).Ult("LibelleCreancesFutures", Montre("EtatCreEndCreancesFutures", Dit("Créances futures : ", futures)))
            .Ult("CNEND_IS_244", article244)
            .Ult("LibelleArticle244", Montre("EtatCreEndConvPartArt244", $"Existence d’une disposition particulière en application de l’article 244 du code des douanes : {article244}|"))
            .Ult("CNEND_DISPOSITIONS_PARTICULIERES", dispositions)
            .Ult("LibelleDispositionsParticulieres", Montre("EtatCreEndDisposPart", $"Existence d’autres dispositions particulières entre les parties : {dispositions}|"));
        foreach (var (colonne, ult, libelle, reglage, texte) in new[]
        {
            ("AlienableChosesFongibles", "CNEND_ALIENABLE_CHOSES_FONGIBLES", "LibelleAlienableChoseFongible", "EtatCreEndAlienerFongible", "Faculté d’aliéner les choses fongibles (art.2342 c. civ.) |"),
            ("DeplacableChosesFongibles", "CNEND_DEPLACABLE_CHOSES_FONGIBLES", "LibelleDeplacableChoseFongible", "EtatCreEndDeplaceFongible", "Possibilité de déplacer les choses fongibles gagées |"),
            ("PacteCommissoire", "CNEND_PACTE_COMMISSOIRE", "LibellePacteCommissoire", "EtatCreEndExistePacteCom", "Existence d’un pacte commissoire |"),
            ("ActionResolutoire", "CNEND_ACTION_RESOLUTOIRE", "LibelleActionResolutoire", "EtatCreEndActionResol", "Action résolutoire |"),
            ("AlienablePartsSociales", "CNEND_ALIENABLE_PARTS_SOCIALES", "LibelleAlienablePartsSociales", "EtatCreEndAlienerParSoc", "Faculté d’aliéner les parts sociales |"),
            ("MarqueBrevetDessinModele", "CNEND_MARQUE_BREVET_DESSIN_MODELE", "LibelleMarqueBrevetDessinModele", "EtatCreEndElementsPropInt", "Marque, brevet, dessin, modèle |"),
        })
            if (c.B(colonne)) o.Ult(ult, "Oui").Ult(libelle, Montre(reglage, texte));
    }

    /// <summary>OPE_ACTE_ENDETTEMENT.</summary>
    private void Acte(FluxXml.Noeud etape, Ligne a)
    {
        var libelle = a.T("LibelleActe");
        etape.Operation("ACTE_ENDETTEMENT").Ult("ACEND_DATE_ACTE", a.DOuVide("ACEND_DATE_ACTE")).Ult("CodeActe", libelle).Ult("LibCodeActe", libelle)
            .Ult("LibelleCodeActeAndDate", a.Vide("LibelleActe") ? "" : libelle + Dit(" en date du ", a.DOuVide("ACEND_DATE_ACTE"), "") + ". ")
            .Ult("LibelleAuteurDeLActe", a.Vide("ACEND_AUTEUR") ? "" : "Signé par " + a.T("ACEND_AUTEUR") + (a.Vide("ACEND_LOCALISATION_AUTEUR") ? "" : " à " + a.T("ACEND_LOCALISATION_AUTEUR")) + ". ")
            .Ult("LibelleDureeValidite", a.Vide("ACEND_DUREE_VALIDITE") ? "" : $"Durée de validité (en année) : {a.T("ACEND_DUREE_VALIDITE")}. ");
    }

    /// <summary>OPE_BIEN_CONCERNE.</summary>
    private async Task BienAsync(FluxXml.Noeud etape, Ligne b)
    {
        var adresse = await AdresseAsync(b["BNCNC_ID_ADRBS"]);
        var categorie = await ReferenceAsync("v2.TYPE_CATEGORIE_BIEN", "R_TYPECATEGO_VALEUR", b.T("BNCNC_TYPE_CATEGORIE_BIEN"));
        var o = etape.Operation("BIEN_CONCERNE").Ult("'sur'", "sur").Ult("'bien concerné'", "bien concerné : ").Ult("'categorie'", "Catégorie : ").Ult("BNCNC_TYPE_BIEN", b.T("BNCNC_TYPE_BIEN"))
            .Ult("BNCNC_TYPE_CATEGORIE_BIEN", categorie?.T("R_TYPECATEGO_LIBELLE_ECRAN")).Ult("'sis'", "sis").Ult("ETIQUETTE", adresse).Ult("BNCNC_ID_ADRBS", adresse).Ult("LibelleAdresse", Dit("Adresse : ", adresse))
            .Ult("BNCNC_DESCRIPTION", b.T("BNCNC_DESCRIPTION")).Ult("LibelleDescription", Dit("Description : ", b.T("BNCNC_DESCRIPTION").Replace("\r\n", "|", StringComparison.Ordinal)));
        foreach (var (colonne, libelle, dit) in new[]
        {
            ("BNCNC_DESIGNATION_CONTRAT", "LibelleDesignationContrat", "Désignation contrat : "), ("BNCNC_NOMBRE", "LibelleQuantite", "Quantité : "), ("BNCNC_QUALITE", "LibelleQualite", "Qualité : "),
            ("BNCNC_MARQUE", "LibelleMarque", "Marque : "), ("BNCNC_NUMERO_SERIE", "LibelleNumSerie", "N° de série : "), ("BNCNC_NUM_IMMAT", "LibelleNumImmat", "N° d'immatriculation : "),
            ("BNCNC_AUTRES_ELEMENTS", "LibelleAutresElements", "Autres éléments : "),
        })
            o.Ult(colonne, b.T(colonne)).Ult(libelle, Dit(dit, b.T(colonne)));
        var prix = string.Concat(new[]
        {
            ("BNCNC_PRIX_MATERIEL", "Prix du matériel : "), ("BNCNC_PRIX_MARCHANDISE", "Prix des marchandises : "), ("BNCNC_PRIX_ELEMENT_INCORPOREL", "Prix des éléments incorporels : "),
            ("BNCNC_PRIX_TOTAL", "Prix total : "),
        }.Where(p => !b.Vide(p.Item1)).Select(p => p.Item2 + b.Nombre(p.Item1, "N2") + " Eur."));
        o.Ult("LibelleDifferentsPrix", Dit("", prix));
    }

    /// <summary>OPE_PARTS_NANTIES.</summary>
    private async Task PartsAsync(FluxXml.Noeud etape, Ligne p)
    {
        var siren = p.T("PRTNA_SIREN");
        var greffe = await ReferenceAsync("ref.Greffe", "Code", p.T("PRTNA_CODE_GREFFE"));
        var forme = await FormeJuridiqueAsync(p.T("PRTNA_FORME_JURIDIQUE_UTI")) ?? p.T("PRTNA_FORME_JURIDIQUE_UTI");
        var adresse = await AdresseAsync(p["PRTNA_ID_ADRBS"]);
        var valeur = p.Vide("PRTNA_VALEUR_NOMINALE") ? "" : p.Nombre("PRTNA_VALEUR_NOMINALE", "0.####");
        etape.Operation("PARTS_NANTIES").Ult("PRTNA_SIREN", siren).Ult("LibelleSiren", Dit("", siren, (greffe is null ? "" : " RCS " + greffe.T("Ville")) + "| "))
            .Ult("PRTNA_DENOMINATION", p.T("PRTNA_DENOMINATION")).Ult("LibelleDenomination", Dit("Dénomination sociale : ", p.T("PRTNA_DENOMINATION")))
            .Ult("PRTNA_FORME_JURIDIQUE_UTI", forme).Ult("LibelleFormeJuridique", Dit("Forme Juridique : ", forme)).Ult("ETIQUETTE", adresse).Ult("LibelleAdresse", Dit("Adresse : ", adresse))
            .Ult("PRTNA_NOMBRE", p.T("PRTNA_NOMBRE")).Ult("LibelleNombreParts", Dit("Nombre total de parts nanties : ", p.T("PRTNA_NOMBRE")))
            .Ult("PRTNA_NUM_PARTS", p.T("PRTNA_NUM_PARTS")).Ult("LibelleNumerosParts", Dit("Numéros des parts : ", p.T("PRTNA_NUM_PARTS")))
            .Ult("PRTNA_VALEUR_NOMINALE", valeur).Ult("LibelleValeurNominale", Dit("Valeur nominale : ", valeur)).Ult("PRTNA_MONNAIE", p.T("PRTNA_MONNAIE")).Ult("LibelleDevise", Dit("Devise : ", p.T("PRTNA_MONNAIE")))
            .Ult("LibelleCreancierAgree", $"Le créancier nanti a été agréé par la société ou les associés : {(p.B("PRTNA_CREANCIER_AGREE") ? "Oui" : "Non")}|");
    }

    /// <summary>OPE_DEBITEUR_END ; <paramref name="selonNature"/> : l'opération DEBITEUR_END_PM ou DEBITEUR_END_PP de l'état, sinon DEBITEUR_END des lettres.</summary>
    private async Task DebiteurAsync(FluxXml.Noeud etape, Ligne d, bool selonNature)
    {
        var pm = d.T("DBEND_CIVILITE") == "PM";
        var forme = await FormeJuridiqueAsync(d.T("DBEND_FORME_JURIDIQUE_UTI"));
        var o = etape.Operation(!selonNature ? "DEBITEUR_END" : pm ? "DEBITEUR_END_PM" : "DEBITEUR_END_PP").Ult("'séparateur'", d.N("DBEND_NUM_ORDRE") > 1 ? "/" : "")
            .Ult("civilité", await CiviliteAsync(d.T("DBEND_CIVILITE")));
        if (!selonNature || !pm) o.Ult("DBEND_PATRONYME", d.T("DBEND_PATRONYME")).Ult("DBEND_PRENOMS", d.T("DBEND_PRENOMS")).Ult("DBEND_DESIGNATION", d.T("DBEND_DESIGNATION"));
        if (!selonNature || pm) o.Ult("DBEND_DENOMINATION", d.T("DBEND_DENOMINATION")).Ult("DBEND_FORME_JURIDIQUE_UTI", forme);
        else o.Ult("DesignationDebiteurPP", d.Vide("DBEND_DESIGNATION") ? d.T("DBEND_PATRONYME") + " " + d.T("DBEND_PRENOMS") : d.T("DBEND_DESIGNATION"));
        var siren = d.T("DBEND_NUM_SIREN");
        var ville = siren == "" ? "" : _greffe.T("Ville");
        var libelleVille = Dit("RCS (Ville) : ", ville);
        // Une entreprise non inscrite sans dossier n'a pas de RCS (17447).
        if (libelleVille != "" && d["DBEND_ID_RPRTR"] is int entreprise && await UneAsync("""
            SELECT 1 AS NonInscrite WHERE EXISTS (SELECT 1 FROM v2.NON_INSCRIT WHERE NINSC_ID_RPRTR = @p) AND NOT EXISTS (SELECT 1 FROM rcs.Dossier WHERE IdIdentite = @p)
            """, entreprise) is not null) libelleVille = "";
        var part = d["Part"] is { } p ? Convert.ToDecimal(p, CultureInfo.InvariantCulture).ToString(Montants) : "";
        o.Ult("DBEND_SIGLE", d.T("DBEND_SIGLE")).Ult("DBEND_ID_ADRBS", await AdresseAsync(d["DBEND_ID_ADRBS"])).Ult("DBEND_RCS_VILLE", ville).Ult("LibelleRcsVille", libelleVille)
            .Ult("DBEND_NUM_SIREN", siren).Ult("LibelleNumSiren", Dit("N° unique d’identification : ", siren, libelleVille == "" ? ".|" : ". "))
            .Ult("Fraction indivise", part).Ult("LibelleFractionIndiviseGrevee", Dit("Part de la fraction indivise grevée : ", part, "%|"))
            .Ult("DBEND_NUM_MATRICULE_EMPLOYEUR", d.T("DBEND_NUM_MATRICULE_EMPLOYEUR")).Ult("LibelleNumMatriculeEmployeur", Dit("Numéro de matricule employeur : ", d.T("DBEND_NUM_MATRICULE_EMPLOYEUR"), ""));
    }

    private async Task<Ligne?> DomicileAsync(Ligne creancier) => creancier["Domicile"] as Ligne ?? (creancier["CREND_ID_DMCEL"] is int id ? await UneAsync("SELECT * FROM v2.DOMICILE_ELU WHERE DMCEL_ID_DMCEL = @p", id) : null);

    /// <summary>OPE_CREANCIER ; <paramref name="selonNature"/> comme <see cref="DebiteurAsync"/>.</summary>
    private async Task CreancierAsync(FluxXml.Noeud etape, Ligne c, bool selonNature)
    {
        var pm = c.T("CREND_CIVILITE") == "PM";
        var o = etape.Operation(!selonNature ? "CREANCIER" : pm ? "CREANCIER_PM" : "CREANCIER_PP").Ult("'séparateur'", c.N("CREND_NUM_ORDRE") > 1 ? "/" : "")
            .Ult("civilité", await CiviliteAsync(c.T("CREND_CIVILITE"))).Ult("CREND_NOM", c.T("CREND_NOM"));
        if (!selonNature || !pm) o.Ult("CREND_PRENOMS", c.T("CREND_PRENOMS")).Ult("CREND_NOM_USAGE", c.T("CREND_NOM_USAGE"));
        if (!selonNature || pm) o.Ult("CREND_FORME_JURIDIQUE_UTI", await FormeJuridiqueAsync(c.T("CREND_FORME_JURIDIQUE_UTI")));
        var ville = (await ReferenceAsync("ref.Greffe", "Code", c.T("CREND_RCS_VILLE")))?.T("Ville") ?? c.T("CREND_RCS_VILLE");
        var elu = "";
        if (await DomicileAsync(c) is { } domicile && (!domicile.Vide("DMCEL_TEXTE") || !domicile.Vide("DMCEL_ID_ADRBS")))
        {
            elu = "Election de domicile du créancier :";
            if (!domicile.Vide("DMCEL_TEXTE")) elu += " " + domicile.T("DMCEL_TEXTE").Trim() + (domicile.T("DMCEL_TEXTE").Trim().EndsWith('.') ? "" : ".");
            if (!domicile.Vide("DMCEL_ID_ADRBS")) elu += " " + await AdresseAsync(domicile["DMCEL_ID_ADRBS"]);
        }
        o.Ult("CREND_RCS_VILLE", ville).Ult("LibelleRcsVille", Dit("RCS (Ville) : ", ville)).Ult("CREND_NUM_SIREN", c.T("CREND_NUM_SIREN"))
            .Ult("LibelleNumSiren", Dit("N° unique d’identification : ", c.T("CREND_NUM_SIREN"), ville == "" ? ".|" : ". ")).Ult("LibelleDomicileElu", elu)
            .Ult("CREND_ID_ADRBS", await AdresseAsync(c["CREND_ID_ADRBS"]));
    }

    /// <summary>OPE_MENTION_MARGINALE.</summary>
    private static void Mention(FluxXml.Noeud etape, Ligne m)
        => etape.Operation("MENTION_MARGINALE").Ult("'en date du'", "en date du").Ult("MNMRG_DATE", m.DOuVide("MNMRG_DATE")).Ult("MNMRG_TEXTE_MENTION", m.T("MNMRG_TEXTE_MENTION"));

    /// <summary>OPE_WARRANT.</summary>
    private void Warrant(FluxXml.Noeud etape, Ligne w, Ligne inscription)
    {
        var visible = Reglage(inscription, "EtatWarrant") is "1" or "2" or "3" or "4";
        var qualite = w.T("WARRAN_QUALITE_DEBITEUR").Trim() switch
        {
            "PROPRIETAIRE" => "Propriétaire usufruiter",
            "LOCAT_SANS_AVIS" => "Locataire sans avis au propriétaire",
            "LOCAT_AVEC_AVIS" => "Locataire avec avis au propriétaire",
            _ => "",
        };
        var (dispense, avise, transfert) = (w.B("WARRAN_DISPENSE_A_ESCOMPTE"), w.B("WARRAN_IS_AVIS"), w.B("WARRAN_IS_TRANSFERT"));
        var (ordre, garde, aliener) = (w.B("WARRAN_NUM_ORDRE_ATTRIB"), w.B("WARRAN_ACCEPTATION_GARDE"), w.B("WARRAN_INTERDICTION_ALIENER"));
        var (lrar, opposition) = (w.DOuVide("WARRAN_DATE_ENVOI_LRAR"), w.DOuVide("WARRAN_DATE_OPPOSITION"));
        var annoncer = visible && (transfert || dispense || avise || !w.Vide("WARRAN_QUALITE_DEBITEUR") || lrar != "" || opposition != "" || ordre || garde || aliener);
        etape.Operation("WARRANT").Ult("WARRAN_NUM_INITIAL", w.T("WARRAN_NUM_INITIAL")).Ult("WARRAN_DATE_INITIAL", w.DOuVide("WARRAN_DATE_INITIAL")).Ult("WARRAN_LIEU_INITIAL", w.T("WARRAN_LIEU_INITIAL"))
            .Ult("LibelleTransfertWA", !transfert ? "" : $"Inscription initiale numéro {w.T("WARRAN_NUM_INITIAL")} prise le {w.DOuVide("WARRAN_DATE_INITIAL")} à/au {w.T("WARRAN_LIEU_INITIAL")}.|")
            .Ult("WARRAN_DISPENSE_A_ESCOMPTE", dispense ? "Oui" : "Non").Ult("LibelleDispenseEscompteur", dispense && visible ? "Dispense à escompteur |" : "")
            .Ult("WARRAN_QUALITE_DEBITEUR", qualite).Ult("LibelleQualiteDebiteur", Dit("Qualité du débiteur : ", qualite, ".|"))
            .Ult("WARRAN_DATE_ENVOI_LRAR", lrar).Ult("LibelleDateEnvoiLrar", Dit("Envoi du LRAR le ", lrar, ".|")).Ult("WARRAN_DATE_OPPOSITION", opposition).Ult("LibelleDateOpposition", Dit("Opposition le ", opposition, ".|"))
            .Ult("WARRAN_IS_AVIS", avise ? "Oui" : "Non").Ult("LibelleProprietaireAvise", avise && visible ? "Propriétaire avisé .|" : "")
            .Ult("WARRAN_NUM_ORDRE_ATTRIB", ordre ? "Oui" : "")
            .Ult("LibelleNumOrdreAttrib", ordre ? "Numéro d'ordre attribué à la lettre d'avis en application de l'article R. 342-2 lorsqu'un avis a été donné en application de l'article L. 342-2 du code rural et de la pêche maritime. |" : "")
            .Ult("WARRAN_ACCEPTATION_GARDE", garde ? "Oui" : "")
            .Ult("LibelleAcceptationGarde", garde ? "Acceptation de la garde des objets engagés par le dépositaire de ces objets ou du bailleur des locaux. |" : "")
            .Ult("WARRAN_INTERDICTION_ALIENER", aliener ? "Oui" : "")
            .Ult("LibelleInterdictionAliener", aliener ? "Existence de l'interdiction pour le constituant d'aliéner les choses fongibles gagées dans les conditions prévues par l'article 2342 du code civil. |" : "")
            .Ult("AnnoncerWarrantAgricole", annoncer ? "Données liées au warrant agricole :|" : "");
    }

    /// <summary>OPE_ACTEUR_INSCRIPTION.</summary>
    private async Task ActeurAsync(FluxXml.Noeud etape, string type, Ligne a)
    {
        var titre = type switch
        {
            "D" => "Identification de la société bénéficiaire de l'apport du fonds de commerce :|",
            "WA" => "Désignation du propriétaire ou usufruitier :|",
            "I" => "Identification de l'immeuble et du fonds de commerce aux fins d'hébergement y exploité :|",
            _ => "",
        };
        var (depot, numero, code) = (a.DOuVide("ACTINS_DATE_DEPOT"), a.T("ACTINS_NUM_DEPOT"), a.T("ACTINS_FORME_JURIDIQUE_UTI"));
        // La forme juridique développée n'est suivie d'aucune espace dans RIG v2 (OPE_ACTEUR_INSCRIPTION.cs) ; un code inconnu, si.
        var identification = a.T("ACTINS_DESIGNATION") != ""
            ? (code == "" ? "" : await FormeJuridiqueAsync(code) ?? code + " ") + a.T("ACTINS_DESIGNATION")
            : (a.T("ACTINS_NOM_USAGE") != "" ? a.T("ACTINS_NOM_USAGE") : a.T("ACTINS_PATRONYME")) + " " + a.T("ACTINS_PRENOMS");
        etape.Operation("ACTEUR_INSCRIPTION").Ult("'acteur inscription'", titre).Ult("ACTINS_DATE_DEPOT", depot)
            .Ult("LibelleDateDepot", Dit("Date du dépôt au greffe de l'acte de constitution de la société bénéficiaire : ", depot)).Ult("ACTINS_NUM_DEPOT", numero)
            .Ult("LibelleNumDepot", Dit("Numéro du dépôt au greffe de l'acte de constitution de la société bénéficiaire : ", numero))
            .Ult("IdentificationSociete", identification + Dit(" .Siren : ", a.T("ACTINS_NUM_SIREN"), "") + "|")
            .Ult("AdresseActeur", a.Vide("ACTINS_ID_ADRBS") ? "" : await AdresseAsync(a["ACTINS_ID_ADRBS"]) + "|");
    }

    // ------------------------------------------------------------------------------------------------------------- OUTILS

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", FluxModelesHtml.Fr);

    /// <summary>PARAMETRE.Inscription.GetParametreValeur : le réglage <paramref name="nom"/> du type, le plus récent en vigueur à <paramref name="date"/>, sinon celui de
    /// tous les types ; vide sans réglage.</summary>
    private string Reglage(string type, string nom, DateTime date)
    {
        Ligne? Du(string t) => _reglages.FirstOrDefault(r => r.T("INEDTP_PARAM_NOM") == nom && r.T("INEDTP_TYPE_INSCRIPTION").Trim() == t && r.Date("INEDTP_PARAM_DATE_ACTIVATION") <= date);
        return (Du(type) ?? Du(""))?.T("INEDTP_PARAM_VALEUR") ?? "";
    }

    /// <summary>Le réglage du type de l'inscription, à sa date.</summary>
    private string Reglage(Ligne inscription, string nom) => Reglage(inscription.T("TypeInscription"), nom, inscription.Date("DateInscription"));

    private Task<Ligne?> TypeAsync(string code) => ReferenceAsync("v2.TYPE_INSCRIPTION", "R_TYPEINSCRI_VALEUR", code);

    /// <summary>ULT_TableDeRef.GetCiviliteNonPM : vide pour une société.</summary>
    private async Task<string> CiviliteAsync(string code) => await ReferenceAsync("ref.Civilite", "Code", code) is { } c && !c.B("EstToujoursPersonneMorale") ? c.T("LibelleEdition") : "";

    private async Task<string> CiviliteDeveloppeeAsync(string code) => (await ReferenceAsync("ref.Civilite", "Code", code))?.T("LibelleDeveloppe") ?? "";

    private async Task<string?> FormeJuridiqueAsync(string code) => (await ReferenceAsync("ref.FormeJuridique", "Code", code))?.T("LibelleDeveloppe");

    /// <summary>La ligne d'une table de référence pour ce code (null : code vide ou inconnu), lue une fois.</summary>
    private async Task<Ligne?> ReferenceAsync(string table, string cle, string code)
    {
        if (code.Length == 0) return null;
        if (_references.TryGetValue((table, code), out var connue)) return connue;
        return _references[(table, code)] = await UneAsync($"SELECT TOP (1) * FROM {table} WHERE {cle} = @p", code);
    }

    /// <summary>AdresseBase.AdresseComplete (sur une ligne), ou ses lignes séparées par <paramref name="separateur"/>.</summary>
    private async Task<string> AdresseAsync(object? id, string separateur = " ")
    {
        if (id is not int n) return "";
        var cle = separateur + n.ToString(CultureInfo.InvariantCulture);
        return _adresses.TryGetValue(cle, out var a) ? a : _adresses[cle] = await FluxEditionsRcs.AdresseMultiLignesAsync(_cn, n, _ct, separateur);
    }

    private async Task<Ligne?> UneAsync(string sql, object? valeur = null, params (string Nom, object Valeur)[] autres) => (await LignesAsync(sql, valeur, autres)).FirstOrDefault();

    /// <summary>Les lignes de <paramref name="sql"/>, dont le paramètre principal est « @p ».</summary>
    private async Task<List<Ligne>> LignesAsync(string sql, object? valeur = null, params (string Nom, object Valeur)[] autres)
    {
        await using var cmd = Commande(sql, valeur, autres);
        await using var r = await cmd.ExecuteReaderAsync(_ct);
        var lignes = new List<Ligne>();
        while (await r.ReadAsync(_ct))
            lignes.Add(new(Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i), StringComparer.OrdinalIgnoreCase)));
        return lignes;
    }

    private async Task EcrireAsync(string sql, object valeur, params (string Nom, object Valeur)[] autres)
    {
        await using var cmd = Commande(sql, valeur, autres);
        await cmd.ExecuteNonQueryAsync(_ct);
    }

    private SqlCommand Commande(string sql, object? valeur, (string Nom, object Valeur)[] autres)
    {
        var cmd = new SqlCommand(sql, _cn);
        if (valeur is not null) cmd.Parameters.AddWithValue("@p", valeur);
        foreach (var (nom, v) in autres) cmd.Parameters.AddWithValue(nom, v);
        return cmd;
    }

    /// <summary>DOCUMENT.AddEtape : une ULT sans valeur n'est pas écrite.</summary>
    private static XmlDocument SansVides(XmlDocument doc)
    {
        foreach (var u in doc.SelectNodes("//ULT[@VALEUR='']")!.Cast<XmlNode>().ToList()) u.ParentNode!.RemoveChild(u);
        return doc;
    }
}
