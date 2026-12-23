using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES DEUX MESSAGES DES COMMANDES DE DOCUMENTS D'INFOGREFFE (lot 20 du plan-9ec7f16d, 23/12/2026) : COWE_DEMANDE_COMMANDE (ce qu'il
// commande) et COWE_REPONSE_COMMANDE (ce que le greffe repond). Les champs, leur ordre et leurs attributs sont ceux des classes que RIG v2
// tire des schemas d'Infogreffe : Edi\DLL\EdiClassXSD\EdiCmdWeb\cowe_demande_commande.cs, cowe_demande_commande_extention.cs et
// cowe_reponse_commande.cs. Memes attributs, meme XmlSerializer : le flux decoupe d'un fichier est le meme texte que celui de RIG v2.
// Banc : tests\CommandesWebCheck\BaseReceptionInfogreffe.cs (les classes de RIG v2 compilees telles quelles, a cote).
// ============================================================

/// <summary>Ce que la commande demande (eTypeCommande de RIG v2, cowe_demande_commande_extention.cs:9-23) ; la valeur est CMDWB_FAMILLE.</summary>
public enum FamilleInfogreffe
{
    Kbis = 1, EtatEndetement = 2, Bilan = 3, Acte = 4, Faillite = 5, Jugement = 6, Ordonnance = 7, NonGere = 8, Inconnu = 9,
    BilanSimplifie = 10, EtatEndetementNI = 11, EtatEndetementRequisition = 12, NonOpposition = 13,
}

/// <summary>UNE commande (documentParIdentifiantCommande) : le contenu d'un flux entrant CMD_WEB, reduit a un document.</summary>
[XmlRoot("documentParIdentifiantCommande")]
public sealed class CommandeInfogreffe
{
    public IdentifiantCommandeInfogreffe? identifiantCommande;
    [XmlElement(DataType = "token")] public string? referenceClient;
    [XmlElement(DataType = "token")] public string? identificationClient;
    public string? nbDocumentsParGreffe;
    public string? nbDocumentsTotal;
    public LivraisonInfogreffe? coordonneesLivraison;
    [XmlElement("document")] public DocumentInfogreffe[]? document;

    private static readonly XmlSerializer Serialiseur = new(typeof(CommandeInfogreffe));

    /// <summary>Lit une commande ; leve InvalidOperationException si l'element n'en est pas une lisible.</summary>
    public static CommandeInfogreffe Lire(XmlReader lecteur) => (CommandeInfogreffe)Serialiseur.Deserialize(lecteur)!;

    public static CommandeInfogreffe Lire(byte[] flux)
    {
        using var lecteur = XmlReader.Create(new MemoryStream(flux), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        return Lire(lecteur);
    }

    /// <summary>La commande reduite au document <paramref name="d"/> (constructeur de documentParIdentifiantCommande, :40-48) : un flux par document.</summary>
    public CommandeInfogreffe PourUn(DocumentInfogreffe d) => new()
    {
        identifiantCommande = identifiantCommande, referenceClient = referenceClient, identificationClient = identificationClient,
        nbDocumentsParGreffe = "1", nbDocumentsTotal = "1", coordonneesLivraison = coordonneesLivraison, document = [d],
    };

    public byte[] Octets() => MessagesInfogreffe.Octets(Serialiseur, this, sansEspacesDeNoms: true);
}

public sealed class IdentifiantCommandeInfogreffe
{
    [XmlElement(DataType = "token")] public string? referenceCommande;
    public DateTime dateHeureCommande;
    [XmlElement(DataType = "token")] public string? typeMedia;
}

public sealed class LivraisonInfogreffe
{
    [XmlElement(DataType = "token")] public string? adresseLigne1;
    [XmlElement(DataType = "token")] public string? adresseLigne2;
    [XmlElement(DataType = "token")] public string? adresseLigne3;
    [XmlElement(DataType = "token")] public string? adresseLigne4;
    [XmlElement(DataType = "token")] public string? codePostal;
    [XmlElement(DataType = "token")] public string? bureauDistributeur;
    [XmlElement(DataType = "token")] public string? codePays;
    [XmlElement(DataType = "token")] public string? adresseEmail;
}

public sealed class DocumentInfogreffe
{
    [XmlElement(DataType = "token")] public string? identifiantSuiviCommande;
    public IdentifiantDocumentInfogreffe? identifiantDocument;
    public string? nbExemplaires;
    [XmlElement(DataType = "token")] public string? commentaire;

    /// <summary>GetTypeProduit (cowe_demande_commande_extention.cs:73-133).</summary>
    [XmlIgnore]
    public FamilleInfogreffe Famille => identifiantDocument?.typeDeProduit switch
    {
        "EX-AC" or "EX-EI" or "EX-CP" => FamilleInfogreffe.Kbis,
        "ET-CP" or "ET-PT" => FamilleInfogreffe.EtatEndetement,
        "BI-BL" or "BI-BC" or "BI-BR" => FamilleInfogreffe.Bilan,
        "BI-BD" or "BI-SD" or "BI-GD" or "BI-RD" => FamilleInfogreffe.BilanSimplifie,
        "AC-DE" or "AC-BE" or "AP-DE" or "ST-AJ" or "ST-DE" => FamilleInfogreffe.Acte,
        "FA-CF" => FamilleInfogreffe.Faillite,
        "FA-JU" => FamilleInfogreffe.Jugement,
        "FA-OR" => FamilleInfogreffe.Ordonnance,
        "BI-CF" or "BI-SP" or "FA-DP" or "FA-IV" or "HQ-E4" or "HQ-E5" or "HQ-E6" or "HQ-EV" => FamilleInfogreffe.NonGere,
        "ET-CN" or "ET-PN" => FamilleInfogreffe.EtatEndetementNI,
        "ET-CREQ" or "ET-PREQ" => FamilleInfogreffe.EtatEndetementRequisition,
        "CNO-RC" or "CNO-IP" or "CNO-TUP" or "CNO-FS" => FamilleInfogreffe.NonOpposition,
        _ => FamilleInfogreffe.Inconnu,
    };

    /// <summary>Les exemplaires (« illisible : un seul »).</summary>
    [XmlIgnore] public int Exemplaires => int.TryParse(nbExemplaires, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 1;

    /// <summary>« 1 EX-CP/2002B01058 » : la fin de la reference d'un flux (type_document.ToString, :136-138).</summary>
    public override string ToString() => nbExemplaires + " " + identifiantDocument?.typeDeProduit + "/" + identifiantDocument?.Item;
}

public sealed class IdentifiantDocumentInfogreffe
{
    [XmlElement(DataType = "token")] public string? typeDeProduit;
    [XmlElement("identifiantActe", typeof(ActeInfogreffe))]
    [XmlElement("identifiantBilan", typeof(BilanInfogreffe))]
    [XmlElement("identifiantDocumentAuReport", typeof(AuReportInfogreffe))]
    [XmlElement("identifiantDocumentJudiciaire", typeof(JudiciaireInfogreffe))]
    [XmlElement("identifiantPrivilegeNantissement", typeof(PrivilegeInfogreffe))]
    [XmlElement("identifiantProduitSimple", typeof(ProduitSimpleInfogreffe))]
    [XmlElement("identifiantCertificatNonOpposition", typeof(NonOppositionInfogreffe))]
    public object? Item;
}

public sealed class ProduitSimpleInfogreffe
{
    [XmlElement(DataType = "token")] public string? codeGreffe;
    [XmlElement(DataType = "token")] public string? numeroGestion;
    public string? siren;
    public override string ToString() => numeroGestion ?? siren ?? "";
}

public sealed class ActeStandardInfogreffe
{
    [XmlElement(DataType = "date")] public DateTime dateDeDepot;
    [XmlElement(DataType = "token")] public string? numeroDepot;
    [XmlElement(DataType = "token")] public string? numeroDepotComplet;
    [XmlElement(DataType = "token")] public string? chronoActe;
    [XmlElement(DataType = "token")] public string? infoComplementaire;
}

public sealed class ActeInfogreffe
{
    [XmlElement(DataType = "token")] public string? codeGreffe;
    [XmlElement(DataType = "token")] public string? numeroGestion;
    public string? siren;
    public ActeStandardInfogreffe? acteStandard;
    public override string ToString() => (numeroGestion ?? siren) + " (acte "
        + (acteStandard?.numeroDepotComplet ?? acteStandard?.numeroDepot + " " + MessagesInfogreffe.Jour(acteStandard?.dateDeDepot ?? default)) + ")";
}

public sealed class BilanInfogreffe
{
    [XmlElement(DataType = "token")] public string? codeGreffe;
    [XmlElement(DataType = "token")] public string? numeroGestion;
    public string? siren;
    [XmlElement(DataType = "date")] public DateTime dateDeCloture;
    [XmlElement(DataType = "date")] public DateTime dateDeDepot;
    [XmlIgnore] public bool dateDeDepotSpecified;
    [XmlElement(DataType = "token")] public string? numeroDepot;
    [XmlElement(DataType = "token")] public string? numeroDepotComplet;
    public bool ajouterCompteResultat;
    [XmlIgnore] public bool ajouterCompteResultatSpecified;
    public bool utilisateurHabiliteBilanConfidentiel;
    [XmlIgnore] public bool utilisateurHabiliteBilanConfidentielSpecified;

    public override string ToString()
    {
        static string B(bool v) => v ? "1" : "0";
        return (numeroGestion ?? siren) + " (depot " + (numeroDepotComplet ?? numeroDepot + " " + MessagesInfogreffe.Jour(dateDeDepot)) + ")"
            + B(ajouterCompteResultat) + B(ajouterCompteResultatSpecified) + B(utilisateurHabiliteBilanConfidentiel) + B(utilisateurHabiliteBilanConfidentielSpecified);
    }
}

public sealed class AuReportInfogreffe
{
    [XmlElement(DataType = "token")] public string? codeGreffe;
    [XmlElement(DataType = "token")] public string? denomination;
    [XmlElement(DataType = "token")] public string? adresse;
    [XmlElement(DataType = "token")] public string? commune;
    public override string ToString() => denomination ?? "";
}

public sealed class JudiciaireInfogreffe
{
    [XmlElement(DataType = "token")] public string? codeGreffe;
    [XmlElement(DataType = "token")] public string? numeroAffaire;
    [XmlElement(DataType = "date")] public DateTime dateJugement;
    [XmlElement(DataType = "token")] public string? chronoHistorique;
    public override string ToString() => numeroAffaire ?? "";
}

public sealed class AdresseRequisitionInfogreffe
{
    [XmlElement(DataType = "token")] public string? adresse;
    [XmlElement(DataType = "token")] public string? codePostal;
    [XmlElement(DataType = "token")] public string? bureauDistributeur;
}

public sealed class PrivilegeInfogreffe
{
    [XmlElement(DataType = "token")] public string? codeGreffe;
    public string? siren;
    [XmlElement(DataType = "token")] public string? numeroDebiteur;
    [XmlElement(DataType = "token")] public string? nomDenoRequisition;
    public AdresseRequisitionInfogreffe? adresseRequisition;
    [XmlElement("typePrivilege", DataType = "token")] public string[]? typePrivilege;
    [XmlElement("categorieBienGage", DataType = "token")] public string[]? categorieBienGage;
    public override string ToString() => siren + " " + nomDenoRequisition;
}

public sealed class NonOppositionInfogreffe
{
    public string? codeGreffe;
    public string? siren;
    public string? numeroAffaire;
    public override string ToString() => numeroAffaire ?? siren ?? "";
}

/// <summary>La reponse aux commandes (CmdWebXmlReponse de RIG v2) : l'en-tete du greffe et un verdict par document commande.</summary>
[XmlRoot("COWE_REPONSE_COMMANDE", Namespace = "", IsNullable = false)]
public sealed class ReponseInfogreffe
{
    public const string Ok = "OK", Ko = "KO";

    /// <summary>LONGUEUR_MAX_LIBELLE : le motif du greffe tient sur 500 caracteres, le schema en accepte 400.</summary>
    public const int LongueurMotif = 400;

    [XmlElement(DataType = "token")] public string? version;
    [XmlElement(DataType = "token")] public string? emetteur;
    [XmlElement(DataType = "token")] public string? destinataire;
    public string? dateHeureGenerationXml;
    [XmlElement(DataType = "token")] public string? commentaire;
    [XmlElement(DataType = "token")] public string? codeGreffeEdiEmetteur;
    [XmlElement("document")] public DocumentRepondu[]? document;

    private static readonly XmlSerializer Serialiseur = new(typeof(ReponseInfogreffe));

    /// <summary>CmdWebXmlReponse : constructeur puis AddDocument(suivi, reference, verdict, motif) pour chaque commande repondue.</summary>
    public static ReponseInfogreffe Composer(ReglagesInfogreffe reglages, GreffeInfogreffe greffe, DateTime maintenant,
                                             IEnumerable<(string Suivi, string Reference, string Verdict, string? Motif)> commandes) => new()
    {
        version = reglages.Version, emetteur = greffe.CodeClient + greffe.CodeAbonne, destinataire = reglages.CodeDestinataire,
        dateHeureGenerationXml = maintenant.ToString("s", CultureInfo.InvariantCulture), commentaire = "", codeGreffeEdiEmetteur = "G" + greffe.CodeGreffeExtelia,
        document =
        [
            .. commandes.Select(c => new DocumentRepondu
            {
                identifiantSuiviCommande = c.Suivi, referenceCommande = c.Reference, commentaire = "",
                etatCommande = new EtatRepondu { dateEtat = maintenant.Date, codeEtatTraitement = c.Verdict, libelleComplementaireEtatTraitement = FluxEntrants.Couper(c.Motif ?? "", LongueurMotif) },
            }),
        ],
    };

    public byte[] Octets() => MessagesInfogreffe.Octets(Serialiseur, this, sansEspacesDeNoms: false);

    public static ReponseInfogreffe Lire(byte[] flux)
    {
        using var lecteur = XmlReader.Create(new MemoryStream(flux), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        return (ReponseInfogreffe)Serialiseur.Deserialize(lecteur)!;
    }
}

public sealed class DocumentRepondu
{
    [XmlElement(DataType = "token")] public string? identifiantSuiviCommande;
    [XmlElement(DataType = "token")] public string? referenceCommande;
    public EtatRepondu? etatCommande;
    [XmlElement(DataType = "token")] public string? commentaire;
}

public sealed class EtatRepondu
{
    [XmlElement(DataType = "date")] public DateTime dateEtat;
    [XmlElement(DataType = "token")] public string? codeEtatTraitement;
    [XmlElement(DataType = "token")] public string? libelleComplementaireEtatTraitement;
}

internal static class MessagesInfogreffe
{
    /// <summary>ToShortDateString sur un Windows francais.</summary>
    internal static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>AmiSerialisation.SerializeObjetToMemoryStream (AmiSystem\AmiSerialisation.cs:11-28) : UTF-8 sans BOM, indente, avec l'en-tete XML.</summary>
    internal static byte[] Octets(XmlSerializer serialiseur, object objet, bool sansEspacesDeNoms)
    {
        using var m = new MemoryStream();
        using (var w = XmlWriter.Create(m, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", Encoding = new UTF8Encoding(false) }))
            serialiseur.Serialize(w, objet, sansEspacesDeNoms ? new XmlSerializerNamespaces([XmlQualifiedName.Empty]) : null);
        return m.ToArray();
    }
}
