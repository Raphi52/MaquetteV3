using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// LES COMPTES CLIENTS DU GREFFE, POUR INFOGREFFE (EDI « COMPTE_CLIENT », lot 6 du plan-30d57fd7, 25/12/2026) : un compte ouvert, suspendu ou renommé au greffe se dit à Infogreffe, qui sait alors
// si une commande du web peut se facturer sur lui. 649 fichiers gardés dans EDI_GREFFE_2025, 35 comptes du greffe 3801. RIG v2 : Edi\DLL\EdiMetier\EdiCpteClient\EdiCpteClientEdiSortant.cs.
// L'extraction, le nom du fichier, le zip et la remise sont ceux des Kbis (InfogreffeTransmissions.cs, InfogreffeKbis.cs) : tous les comptes d'un soir dans UN document, nommé par la demande.
// La fiche client pose elle-même « à envoyer » (EcritureClients.cs). Éteint par défaut avec les autres envois (Echanges:Infogreffe:TransmissionsGreffes).
// L'accusé d'Infogreffe (COMPTE_CLIENT_AR) ne change rien dans RIG v2 : il est pris avec ceux des Kbis, qui ont le même type de fichier et la même plateforme.
public static partial class TransmissionsInfogreffe
{
    public const string CodeComptesClients = "COMPTE_CLIENT";

    private const string RacineComptes = "ComptesPaiement", SchemaComptes = "Centralisation_ComptesPaiementGreffes.xsd", EspaceComptes = "http://www.infogreffe.fr/fr/Centralisation/Dossier/v0";

    /// <summary>EdiCpteClientEdiSortant._ClientsAExtraire : les clients en compte « à envoyer », hors comptes de procédure, comptes d'un autre greffe et comptes de service.</summary>
    private const string ComptesAEnvoyer = """
        SELECT Id FROM fac.ClientNomme WHERE EtatEdi = '1' AND Type = 'C' AND EstComptePc = 0 AND CodeGreffe IS NULL AND Abrege NOT LIKE 'g.%' ORDER BY Id
        """;

    /// <summary>ExtraireRig(greffe, client) : le compte, son numéro d'envoi, son nom et son état. RIG v2 colle la civilité au nom, sans espace.</summary>
    internal static byte[] FluxDuCompte(string greffe, string abrege, int envoi, string civilite, string nom, string statut) => Declarer(new XElement(RacineComptes,
        new XAttribute(XNamespace.Xmlns + "xsd", "http://www.w3.org/2001/XMLSchema"), new XAttribute(XNamespace.Xmlns + "xsi", "http://www.w3.org/2001/XMLSchema-instance"),
        new XElement("Compte", new XElement("Identifiant", new XElement("Greffe", greffe), new XElement("NumeroCompte", abrege)), new XElement("NumeroEnvoi", envoi.ToString(C)),
            new XElement("Client", new XElement("Denomination", (civilite is "PM" or "" ? "" : civilite) + nom)), new XElement("Etat", statut switch { "S" => "R", "B" => "I", _ => "A" }))));

    private static byte[] Declarer(XElement x) => [.. "<?xml version=\"1.0\"?>\r\n"u8, .. Octets(x)];

    private static async Task<string?> ExtraireCompteAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, int id, string schemas, DateTime le, CancellationToken ct)
    {
        var c = await LigneAsync(baseGreffe, "SELECT Abrege, Nom, Prenom, Civilite, Statut, NumeroEdi FROM fac.ClientNomme WHERE Id = @id AND EtatEdi = '1'", id, ct);
        if (c is null) return null;   // envoyé depuis la lecture de la liste
        var (abrege, civilite, nom, envoi) = (c.Texte("Abrege").Trim(), c.Texte("Civilite").Trim(), c.Texte("Nom").Trim(), (c.Entier("NumeroEdi") ?? 0) + 1);
        var octets = FluxDuCompte(greffe, abrege, envoi, civilite, nom, c.Texte("Statut").Trim());
        var erreur = Valider(octets, schemas, SchemaComptes) is { } e ? $"Erreur lors de SaveXml du compte {abrege} : {e}" : null;
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using var txGreffe = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        // GetDesignation : la civilité d'une personne, puis son nom.
        var designation = $"{(civilite is "PM" or "" ? "" : civilite + " ")}{nom} {c.Texte("Prenom").Trim()}".Trim();
        await FluxSortants.EcrireAsync(commune, tx, CodeComptesClients, greffe, id, erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction, octets, "XML",
            FluxEntrants.Couper($"{abrege} / {(designation.Length > 0 ? designation : "???")}", FluxEntrants.LongueurReference), erreur, le, ct);
        await ExecuterAsync(baseGreffe, txGreffe, "UPDATE fac.Client SET EtatEdi = '2', NumeroEdi = @n, DateEdi = @le WHERE Id = @id;", ct, ("@n", envoi), ("@le", le), ("@id", id));
        await tx.CommitAsync(ct);
        await txGreffe.CommitAsync(ct);
        return erreur;
    }

    /// <summary>ConstruireFichier(greffe, flux) et corrigeXmlPourInfogreffe : les comptes réunis dans un document à l'espace de noms d'Infogreffe ; la demande nomme ce document par le premier flux.</summary>
    internal static (byte[] Zip, string? Erreur) ZipDesComptes(string nom, GreffeInfogreffe codes, DateTime le, IReadOnlyList<FluxAReunir> flux, string schemas)
    {
        XNamespace n = EspaceComptes;
        static XElement Prefixe(XElement x, XNamespace n) => new(n + x.Name.LocalName, x.HasElements ? x.Elements().Select(e => Prefixe(e, n)).ToArray() : (object?)(x.Value.Length == 0 ? null : x.Value));
        var document = new XElement(n + RacineComptes, new XAttribute(XNamespace.Xmlns + "infogreffe", EspaceComptes), new XAttribute(XNamespace.Xmlns + "xsd", "http://www.w3.org/2001/XMLSchema"),
            new XAttribute(XNamespace.Xmlns + "xsi", "http://www.w3.org/2001/XMLSchema-instance"), new XElement(n + "VersionSchema", "V2014.01"), flux.SelectMany(f => Lire(f.Flux).Elements("Compte")).Select(c => Prefixe(c, n)));
        return ZipDeDemande(nom, codes, le, [(DepotsInpi.Sequence(nom, 2, TypePieceKbis, "xml"), Declarer(document), flux[0].Id)], "COMPTE_GRF", schemas);
    }
}
