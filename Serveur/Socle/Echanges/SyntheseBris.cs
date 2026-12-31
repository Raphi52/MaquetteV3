using System.Globalization;
using System.Xml;
using System.Xml.Xsl;
using PdfSharp.Drawing;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// CE QUE L'AGENT LIT D'UNE NOTIFICATION BRIS (lot 19 du plan-30d57fd7, 31/12/2026) : le « document de synthese » que RIG v2 fabrique depuis le XML recu.
/// SOURCE : Edi\DLL\EdiMetier\EdiBris\BRGenericNotification.cs (les lignes, dans l'ordre et avec les libelles de RIG v2, fautes comprises) et AmiAspose\METIER\Bris.cs (la page). Le XML est lu par le nom
/// de ses noeuds : RIG v2 le deserialise avec 13 700 lignes de classes generees. Les notifications de la premiere version de BRIS passent par la feuille de style du greffe (BrisFromXMLPreformatPDF.xsl).
/// </summary>
public static class SyntheseBris
{
    public sealed record Ligne(string Paragraphe, string Libelle, string Valeur);

    /// <summary>Une notification sur le siege : son nom dans la reference du flux, son libelle, le modele de son contenu et ce qui le nomme dans le XML.</summary>
    public sealed record Siege(string Code, string Libelle)
    {
        public string Noeud => Code["Is".Length..] + "ProceedingDataTemplate";
        public string Reference => $"{Code} ({Libelle})";
    }

    public static readonly IReadOnlyList<Siege> Sieges =
    [
        new("IsCompanyFinancialDocumentChange", "Modification du document financier du siège"), new("IsCompanyLegalFormChange", "Modification de la forme juridique BRIS du siège"),
        new("IsCompanyLegalPersonDocumentChange", "Modification de dirigeant(s) personne morale"), new("IsCompanyNameChange", "Modification de la dénomination du siège"),
        new("IsCompanyNaturalPersonDocumentChange", "Modification de dirigeant(s) personne physique"), new("IsCompanyRegisteredOfficeChange", "Modification de l’adresse du siège"),
        new("IsCompanyRegistrationNumberChange", "Modification du numéro d’immatriculation du siège"),
    ];

    private const string Neant = "<Néant>";

    // ================================================================================================= LE XML

    internal static XmlElement? E(XmlNode? parent, string nom) => parent?.ChildNodes.OfType<XmlElement>().FirstOrDefault(e => e.LocalName == nom);
    private static IEnumerable<XmlElement> Tous(XmlNode? parent, string nom) => parent?.ChildNodes.OfType<XmlElement>().Where(e => e.LocalName == nom) ?? [];

    /// <summary>Le noeud <paramref name="commun"/> type par « xsi:type », sinon le premier noeud qui porte un des noms attendus ; et ce nom.</summary>
    private static (string Nom, XmlElement Noeud)? Modele(XmlNode? parent, string commun, IEnumerable<string> noms)
    {
        if (E(parent, commun) is { } type)
        {
            var declare = type.GetAttribute("type", "http://www.w3.org/2001/XMLSchema-instance").Split(':')[^1];
            return noms.FirstOrDefault(n => declare == n + "Type") is { } n ? (n, type) : null;
        }
        // RIG v2 garde le dernier modele present.
        return noms.Select(n => (n, E(parent, n))).LastOrDefault(x => x.Item2 is not null) is (var nom, { } noeud) ? (nom, noeud) : null;
    }

    /// <summary>Le modele d'une notification : son type de formalite (« REGISTER_BRANCH »...) et son noeud.</summary>
    internal static (string Type, XmlElement Noeud)? Notification(XmlDocument doc)
        => Modele(doc.DocumentElement, "NotificationTemplate", Modeles.Keys) is { } m ? (Modeles[m.Nom], m.Noeud) : null;

    private static readonly Dictionary<string, string> Modeles = new()
    {
        ["RegisterBranchNotificationTemplate"] = "REGISTER_BRANCH", ["UpdateBranchNotificationTemplate"] = "UPDATE_BRANCH", ["CloseBranchNotificationTemplate"] = "CLOSE_BRANCH",
        ["UpdateParentCompanyNotificationTemplate"] = "UPDATE_PARENT_COMP",
    };

    /// <summary>Ce que la notification change au siege, null si elle ne le dit pas.</summary>
    internal static (Siege Siege, XmlElement Noeud)? ChangementSiege(XmlElement notification)
        => Modele(notification, "ProceedingDataTemplate", Sieges.Select(s => s.Noeud)) is { } m ? (Sieges.First(s => s.Noeud == m.Nom), m.Noeud) : null;

    // ================================================================================================= LES LIGNES

    private sealed class Redaction
    {
        public readonly List<Ligne> Lignes = [];
        public string Paragraphe = "";

        public void Ajouter(string libelle, string valeur) => Lignes.Add(new Ligne(Paragraphe, libelle, valeur));

        /// <summary>Un code, un identifiant : sa valeur, ou « Neant ».</summary>
        public void Code(string libelle, XmlElement? e) => Ajouter(libelle, e?.InnerText ?? Neant);

        /// <summary>Un texte : son libelle dit sa langue, et sa qualite pour une denomination.</summary>
        public void Texte(string libelle, XmlElement? e)
        {
            if (e is null) { Ajouter(libelle, Neant); return; }
            var langue = e.GetAttribute("languageID");
            if (!string.IsNullOrWhiteSpace(langue)) libelle += $" ({langue.ToUpper(CultureInfo.CurrentCulture)})";
            if (e.LocalName is "QualifiedCompanyName" or "QualifiedBranchName")
                libelle += e.GetAttribute("qualifierValue") switch { "secondary" => " - Secondaire", "parallel" => " - Parallèle", _ => " - Principal" };
            Ajouter(libelle, e.InnerText);
        }

        public void Textes(string libelle, IEnumerable<XmlElement> tous) => Plusieurs(libelle, tous, Texte);
        public void Codes(string libelle, IEnumerable<XmlElement> tous) => Plusieurs(libelle, tous, Code);

        private static void Plusieurs(string libelle, IEnumerable<XmlElement> tous, Action<string, XmlElement?> ecrire)
        {
            var lus = tous.ToList();
            if (lus.Count == 0) ecrire(libelle, null);
            foreach (var e in lus) ecrire(libelle, e);
        }

        public void Jour(string libelle, XmlElement? e) => Ajouter(libelle, e is null ? Neant : LireJour(e.InnerText).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        public void Heure(string libelle, XmlElement? e)
            => Ajouter(libelle, e is null ? Neant : XmlConvert.ToDateTime(e.InnerText.Trim(), XmlDateTimeSerializationMode.RoundtripKind).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture));

        public void Adresse(string libelle, XmlElement? e, int retrait) => Ajouter(libelle, e is null ? Neant : AdressePostale(e, retrait));
    }

    /// <summary>« xsd:date » comme XmlSerializer : un jour avec un fuseau passe a l'heure du serveur.</summary>
    private static DateTime LireJour(string texte)
        => DateTime.ParseExact(texte, ["yyyy-MM-dd", "yyyy-MM-ddZ", "yyyy-MM-ddzzzzzz"], CultureInfo.InvariantCulture, DateTimeStyles.AllowLeadingWhite | DateTimeStyles.AllowTrailingWhite);

    private static string AdressePostale(XmlElement a, int retrait)
    {
        var debut = new string(' ', retrait + 6);
        string V(string nom) => E(a, nom)?.InnerText is { } t && !string.IsNullOrWhiteSpace(t) ? t : "";
        var lignes = new List<string>();
        foreach (var ligne in new[] { V("AddressLine1"), V("AddressLine2"), V("AddressLine3"), string.Join(" ", new[] { V("PostalCode"), V("City") }.Where(t => t.Length > 0)), V("Country") })
            if (ligne.Length > 0) lignes.Add(debut + ligne);
        if (lignes.Count > 1) lignes.Insert(0, "");
        return string.Join("\r\n", lignes);
    }

    /// <summary>Le document de synthese d'une notification : son sous-titre et ses lignes, dans l'ordre de RIG v2.</summary>
    public static (string SousTitre, IReadOnlyList<Ligne> Lignes) Rediger(XmlDocument doc)
    {
        var (type, n) = Notification(doc) ?? throw new InvalidOperationException("Une erreur indéterminée est survenue");
        var r = new Redaction { Paragraphe = "Données générales" };
        r.Heure("Date de la notification", E(n, "NotificationDateTime"));
        r.Heure("Date d'émission de la notification", E(n, "IssuanceDateTime"));
        foreach (var (titre, nom) in new[] { ("Registre émetteur", "IssuingOrganisation"), ("Registre destinataire", "RecipientOrganisation") })
        {
            r.Paragraphe = titre;
            var registre = E(n, nom);
            r.Code("Code registre", E(registre, "BusinessRegisterCode"));
            r.Code("Code Pays", E(registre, "BusinessRegisterCountry"));
            r.Textes("Nom du registre", Tous(registre, "LocalisedBusinessRegisterName"));
        }
        r.Paragraphe = "Informations réglementaires ";
        r.Textes("Référence légal", Tous(E(n, "LegislationReferences"), "LegislationReference"));

        r.Paragraphe = "Données du siège";
        var societe = E(n, "CompanyData");
        r.Code("EUID", E(societe, "CompanyEUID"));
        var autres = Tous(E(societe, "AlternateIdentifiers"), "AlternateID").ToList();
        r.Codes(autres.Count > 0 ? "Type ID" : "Nom du registre", autres);
        if (type != "UPDATE_PARENT_COMP" && societe is not null)
        {
            r.Code("Forme juridique BRIS", E(societe, "LegalFormCode"));
            r.Code("Dénomination", E(societe, "Name")); // RIG v2 calcule le libelle avec sa langue, puis ne l'ecrit pas
        }

        if (type != "UPDATE_PARENT_COMP")
        {
            var (titre, paragraphe) = type switch
            {
                "REGISTER_BRANCH" => ("Immatriculation d'une succursale", "Données d'immatriculation de la succursale"), "UPDATE_BRANCH" => ("Mise à jour d'une succursale", "Données de mise à jour de la succursale"),
                _ => ("Radiation d'une succursale", "Données de radiation de la succursale"),
            };
            r.Paragraphe = paragraphe;
            var b = E(n, "BranchData");
            r.Jour("Date d'effet", E(b, "EffectiveDate"));
            r.Code("EUID", E(b, "BranchEUID"));
            r.Textes("Dénomination", Tous(E(b, "Names"), "QualifiedBranchName"));
            if (type == "CLOSE_BRANCH") r.Jour("Date de la radiation", E(b, "StrikingOffDate"));
            else
            {
                r.Jour(type == "REGISTER_BRANCH" ? "Date d'immatriculation" : "Date de la mise à jour", E(b, type == "REGISTER_BRANCH" ? "RegistrationDate" : "UpdateDate"));
                r.Adresse("Adresse", E(b, "RegisteredOffice"), 0);
            }
            return (titre, r.Lignes);
        }

        if (ChangementSiege(n) is not var (siege, p)) return ("", r.Lignes);
        r.Paragraphe = "Données de " + siege.Libelle;
        r.Jour("Date de la modification", E(p, "RegistrationDate"));
        r.Jour("Date d'effet", E(p, "EffectiveDate"));
        switch (siege.Code)
        {
            case "IsCompanyFinancialDocumentChange":
                var document = E(p, "Document");
                if (document is null) r.Ajouter("Période", Neant);
                else if (document.HasAttribute("period")) r.Ajouter("Période", document.GetAttribute("period"));
                Document(r, document, 0);
                break;
            case "IsCompanyLegalFormChange":
                r.Code("Ancienne forme juridique BRIS", E(p, "FormerCompanyLegalForm"));
                r.Code("Nouvelle forme juridique BRIS", E(p, "NewCompanyLegalForm"));
                break;
            case "IsCompanyNameChange":
                r.Textes("Ancienne dénomination", Tous(E(p, "FormerCompanyNames"), "QualifiedCompanyName"));
                r.Textes("Nouvelle dénomination", Tous(E(p, "NewCompanyNames"), "QualifiedCompanyName"));
                break;
            case "IsCompanyRegisteredOfficeChange":
                r.Adresse("Ancienne adresse", E(p, "FormerRegisteredOffice"), 6);
                r.Adresse("Nouvelle adresse", E(p, "NewRegisteredOffice"), 6);
                break;
            case "IsCompanyRegistrationNumberChange":
                r.Code("Ancien numéro d'immatriculation national", E(p, "FormerCompanyRegistrationNumber"));
                r.Code("Nouveau numéro d'immatriculation national", E(p, "NewCompanyRegistrationNumber"));
                break;
            default:
                foreach (var dirigeant in Tous(p, "AdditionalData")) Dirigeant(r, dirigeant, siege.Code == "IsCompanyLegalPersonDocumentChange");
                break;
        }
        return (siege.Libelle, r.Lignes);
    }

    private static void Document(Redaction r, XmlElement? document, int retrait)
    {
        var debut = new string(' ', retrait);
        r.Texte(debut + "Nom du document", E(document, "Title"));
        r.Code(debut + "Référence du document", E(document, "AttachmentReference"));
    }

    private static void Dirigeant(Redaction r, XmlElement d, bool morale)
    {
        const string debut = "      ";
        r.Ajouter("", "");
        r.Ajouter("Dirigeant", "");
        var numeroPersonnel = E(d, "NationalPersonalIdentificationNumber");
        if (morale)
        {
            r.Texte(debut + "Dénomination", E(d, "CompanyName"));
            r.Code(debut + "Numéro d'immatriculation national / EUID", E(d, "CompanyEUID") ?? E(d, "CompanyRegistrationNumber"));
            r.Code(debut + "Forme juridique BRIS", E(d, "CompanyLegalForm"));
            r.Code(debut + "Numéro national d'identification personnelle", numeroPersonnel);
        }
        else
        {
            r.Texte(debut + "Nom", E(d, "Surname"));
            r.Texte(debut + "Nom", E(d, "Name")); // le prenom : RIG v2 l'appelle « Nom » aussi
            if (numeroPersonnel is not null) r.Code(debut + "Numéro national d'identification personnelle", numeroPersonnel);
            else r.Jour(debut + "Date de naissance", E(d, "BirthDate"));
        }

        r.Ajouter(debut + "Représentation", "");
        const string plus = debut + debut;
        var representation = E(d, "Representation");
        r.Ajouter(plus + "Type", representation is null ? Neant
            : representation.GetAttribute("type") switch { "ALONE" => "Seul représentant", "JOINT" => "Membre d'un groupe de représentant", "OTHER" => "Autres", _ => "Seul représentant" });
        if (E(representation, "Document") is { } document) Document(r, document, 12);
        else r.Texte(plus + "Description", E(representation, "Description"));

        r.Ajouter(debut + "Situation", E(d, "PositionStatus") is not { } situation ? Neant : situation.InnerText.Trim() switch
        {
            "APPOINTMENT" => "Nouveau", "UPDATE_TO_EXISTING_APPOINTMENT" => "Change de situation et/ou de qualité", "TERMINATION" => "Partant", _ => "",
        });
        var piece = E(d, "IdentificationDocumentNumber");
        r.Ajouter(debut + "Numéro du document d'identité", piece is null ? Neant
            : piece.GetAttribute("belongsTo") is { Length: > 0 } a ? $"{piece.InnerText}  ({piece.InnerText} appartenant à {a})" : piece.InnerText);
        r.Texte(debut + "Lieu de naissance", E(d, "BirthPlaceName"));
        r.Codes(debut + "Nationalité", Tous(E(d, "Nationalities"), "Nationality"));
        r.Adresse(debut + "Adresse", E(d, "Address"), 6);
    }

    // ================================================================================================= LA PAGE

    private const double Marge = 50, Bas = DocumentPdf.Hauteur - 60;

    private static XFont Arial(double taille, bool gras = false) => new("Arial", taille, gras ? XFontStyleEx.Bold : XFontStyleEx.Regular);

    /// <summary>Le PDF de la synthese : la page de RIG v2 (A4, titre centre, un titre par paragraphe, « libelle : valeur »), aux lignes plus serrees que les siennes.</summary>
    public static byte[] Pdf(string sousTitre, IReadOnlyList<Ligne> lignes, DateTime le)
        => EnDeuxPasses("DOCUMENT DE SYNTHESE BRIS", sousTitre, page =>
        {
            page.Doc.Texte(Marge, 20, "Edité le " + le.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture), Arial(9));
            page.Doc.Texte(Marge, 70, "DOCUMENT DE SYNTHESE BRIS", Arial(18, true), DocumentPdf.Largeur - 2 * Marge, XStringAlignment.Center);
            page.Doc.Texte(Marge, 96, sousTitre, Arial(14), DocumentPdf.Largeur - 2 * Marge, XStringAlignment.Center);
            page.Y = 140;
            foreach (var paragraphe in lignes.GroupBy(l => l.Paragraphe))
            {
                page.Place(50);
                page.Ecrire(paragraphe.Key, Arial(14, true), 30, 24);
                foreach (var l in paragraphe)
                {
                    var texte = string.IsNullOrWhiteSpace(l.Libelle) && string.IsNullOrWhiteSpace(l.Valeur) ? "" : $"{l.Libelle} : {l.Valeur}";
                    foreach (var ligne in texte.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
                        page.Ecrire(ligne.TrimStart(), Arial(11), (ligne.Length - ligne.TrimStart().Length) * 3.1, 16);
                }
                page.Y += 14;
            }
        });

    /// <summary>Le PDF d'une notification de la premiere version : la feuille de style du greffe donne les blocs (XSL-FO), poses l'un sous l'autre avec leur retrait, leur gras et leurs espaces.</summary>
    public static byte[] PdfPremiereVersion(XmlDocument doc, string feuille)
    {
        var xsl = new XslCompiledTransform();
        xsl.Load(feuille, XsltSettings.Default, null);
        var blocs = new XmlDocument();
        using (var ecrit = blocs.CreateNavigator()!.AppendChild()) xsl.Transform(doc, null, ecrit);
        if (blocs.DocumentElement!.GetElementsByTagName("flow", Fo).Count == 0) throw new InvalidOperationException("la feuille de style ne connaît pas cette notification");
        return EnDeuxPasses("Notification BRIS", "", page =>
        {
            page.Y = 50;
            foreach (XmlElement flux in blocs.DocumentElement.GetElementsByTagName("flow", Fo)) Bloc(page, flux, false, 0, false);
        });
    }

    private const string Fo = "http://www.w3.org/1999/XSL/Format";

    private static void Bloc(Page page, XmlElement bloc, bool gras, double retrait, bool centre)
    {
        double Mm(string nom) => bloc.GetAttribute(nom) is { Length: > 2 } v && double.TryParse(v[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var mm) ? XUnit.FromMillimeter(mm).Point : 0;
        (gras, centre) = (gras || bloc.GetAttribute("font-weight") == "bold", centre || bloc.GetAttribute("text-align") == "center");
        if (bloc.HasAttribute("text-indent")) retrait = Mm("text-indent");
        page.Y += Mm("space-before");
        var texte = "";
        void Poser()
        {
            var propre = string.Join(' ', texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            texte = "";
            if (propre.Length > 0) page.Ecrire(propre, Arial(10, gras), retrait, 14, centre);
        }
        foreach (XmlNode n in bloc.ChildNodes)
        {
            if (n is XmlElement { LocalName: "block" } dedans) { Poser(); Bloc(page, dedans, gras, retrait, centre); }
            else texte += n.InnerText;
        }
        Poser();
        page.Y += Mm("space-after");
    }

    private sealed class Page(DocumentPdf doc, int total)
    {
        public readonly DocumentPdf Doc = doc;
        public double Y;

        public void Ouvrir()
        {
            Doc.NouvellePage();
            Doc.Texte(Marge, DocumentPdf.Hauteur - 32, $"Page {Doc.Pages} / {total}", Arial(9), DocumentPdf.Largeur - 2 * Marge, XStringAlignment.Far);
            Y = Marge;
        }

        public void Place(double hauteur) { if (Y + hauteur > Bas) Ouvrir(); }

        public void Ecrire(string texte, XFont police, double retrait, double interligne, bool centre = false)
        {
            var largeur = DocumentPdf.Largeur - 2 * Marge - retrait;
            foreach (var ligne in Doc.Couper(texte, police, largeur))
            {
                Place(interligne);
                Doc.Texte(Marge + retrait, Y, ligne, police, centre ? largeur : 0, centre ? XStringAlignment.Center : XStringAlignment.Near);
                Y += interligne;
            }
        }
    }

    // « Page x / y » : la premiere passe compte les pages.
    private static byte[] EnDeuxPasses(string titre, string sujet, Action<Page> dessiner)
    {
        var total = 0;
        for (var passe = 0; ; passe++)
        {
            using var doc = new DocumentPdf(titre, sujet);
            var page = new Page(doc, total);
            page.Ouvrir();
            dessiner(page);
            if (passe == 1) return doc.Enregistrer();
            total = doc.Pages;
        }
    }
}
