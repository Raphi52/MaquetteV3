using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES ETATS POSES PAR LA V3 QU'ELLE SAIT FABRIQUER ELLE-MEME (lot 4 du plan-72560f4a). Un etat FUSION_CRYSTAL pose par la V3 porte sa maquette
/// (NOMRPT) et sa requete (REQUETE) ; ApercuEtatV2 le montrait en tableau generique (les colonnes de la requete). Quand la maquette est une de
/// celles que Socle/Editions refait, le « Visualiser » rend le vrai document :
///   - ETCREA_Avis.rpt (avis d'admission, pose par CreancesPcV2.AvisAsync : REQUETE « … WHERE c.CRNPC_ID_CRNPC = n », Destinataire, AdrDesti,
///     TitreEtat) : <see cref="AvisAdmissionCreance"/>.
/// Null : une autre maquette, que le tableau generique continue de montrer.
/// </summary>
public static class MaquettesV3
{
    private static readonly Regex CreanceUnique = new(@"\bWHERE\s+c\.CRNPC_ID_CRNPC\s*=\s*(\d+)\s*$", RegexOptions.CultureInvariant);

    /// <summary>Le document de l'etat dont la liste de parametres est <paramref name="liste"/> (&lt;PARAMETRES cle="valeur" … /&gt;), si la V3
    /// sait fabriquer sa maquette ; null sinon. <paramref name="maintenant"/> : l'heure du greffe recue de la route (SED-015 CA05).</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection baseGreffe, string? liste, DateTime maintenant, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(liste)) return null;
        XElement racine;
        try { racine = XElement.Parse(liste); }
        catch (XmlException) { return null; }
        string P(string cle) => ((string?)racine.Attribute(cle) ?? "").Trim();
        if (string.Equals(P("NOMRPT"), AvisAdmissionCreance.Maquette, StringComparison.OrdinalIgnoreCase)
            && CreanceUnique.Match(P("REQUETE")) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var idCreance))
        {
            var adresse = P("AdrDesti").Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            var titre = P("TitreEtat").Length > 0 ? P("TitreEtat") : "Avis d'admission";
            var pdf = await AvisAdmissionCreance.PdfAsync(baseGreffe, idCreance, new AvisAdmissionCreance.Destinataire(P("Destinataire"), adresse), titre,
                                                     maintenant, ct);
            return pdf is null ? null : new DocumentEdition(Fichier(titre), "application/pdf", pdf);
        }
        return null;
    }

    /// <summary>Le document d'une demande d'edition que RIG v2 n'a pas produit (DMNED_NUM_DOCUMENT_EDITION vide), quand la V3 le fabrique elle-meme ;
    /// null sinon (EditionsV2.DocumentAsync dit alors « pas encore produit »). Lot 1 du plan-e9308773 : les modeles « RIG .html »
    /// (<see cref="MoteurModelesHtml"/>) dont la V3 extrait les donnees (<see cref="FluxModelesHtml"/>).
    /// Lot 2 du meme plan : la facture FACT_3_IMP (<see cref="Facture"/>). <paramref name="maintenant"/> : l'heure du greffe recue de la route
    /// (SED-015 CA05), qui date le document a la place de l'horloge du serveur.</summary>
    public static async Task<DocumentEdition?> DocumentEditionAsync(SqlConnection baseGreffe, int idEdition, DateTime maintenant, CancellationToken ct)
        => await MoteurModelesHtml.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
           ?? await Facture.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
           // Lot 6 du plan-9ec7f16d : les editions « lot 1 » (reclamation et retour des comptes annuels, bordereau d'inscription ; ModelesLotUn).
           ?? await ModelesLotUn.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
           // Lot 4 du meme plan : le bordereau de numerisation CDCA_2_IMP (BordereauNumerisation, maquette .docx fusionnee par FusionDocx).
           ?? await BordereauNumerisation.DocumentAsync(baseGreffe, idEdition, ct)
           // Et les listes Word FUSION_ASPOSE : maquette .docx et flux XML de l'edition (FusionAspose).
           ?? await FusionAspose.DocumentAsync(baseGreffe, idEdition, ct)
           // Les etats des commandes sans processus, RPT_ETAT_* (EtatsCommande, lot 5 du plan-9ec7f16d).
           ?? await EtatsCommande.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
           // Le bordereau d'envoi d'une commande et la liste des editions d'un lot (DocumentsCommande, lot 12 du plan-9ec7f16d).
           ?? await DocumentsCommande.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
           // La liste des depots PC crees en masse, LDEPPCM (ListeDepotsPc, meme lot).
           ?? await ListeDepotsPc.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
           // Le registre des procedures collectives, LOT2_REG_PC (RegistreDesPc, lot 39 du plan-9ec7f16d).
           ?? await RegistreDesPc.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
           // L'acte numerise qu'une commande delivre, ACTE_1_PDF (ActeNumerise, meme lot).
           ?? await ActeNumerise.DocumentAsync(baseGreffe, idEdition, ct)
           // Lot 3 du meme plan : l'extrait Kbis KBISXML_1_PDF, compose depuis la base (Kbis).
           ?? await Kbis.DocumentAsync(baseGreffe, idEdition, maintenant, ct)
           // Et les minutes REDA (JGTM) : le paquet que le Word du poste assemble (MinutesAudience, Pont\AssemblageMinuteReda.cs).
           ?? await MinutesAudience.DocumentAsync(baseGreffe, idEdition, ct)
           // La lettre d'envoi des grosses et des expeditions (JGTL), modele .docx fusionne (LettreEnvoiReda, lot 25 du plan-9ec7f16d).
           ?? await LettreEnvoiReda.DocumentAsync(baseGreffe, idEdition, ct);

    /// <summary>Parmi <paramref name="ids"/>, les editions non produites dont la V3 fabrique le document : « Visualiser » s'y offre
    /// (EditionsV2.VisualisablesAsync).</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection baseGreffe, IReadOnlyCollection<int> ids, CancellationToken ct)
        => [.. await MoteurModelesHtml.FabricablesAsync(baseGreffe, ids, ct),
            .. await Facture.FabricablesAsync(baseGreffe, ids, ct),
            .. await ModelesLotUn.FabricablesAsync(baseGreffe, ids, ct),
            .. await BordereauNumerisation.FabricablesAsync(baseGreffe, ids, ct),
            .. await FusionAspose.FabricablesAsync(baseGreffe, ids, ct),
            .. await EtatsCommande.FabricablesAsync(baseGreffe, ids, ct),
            .. await DocumentsCommande.FabricablesAsync(baseGreffe, ids, ct),
            .. await ListeDepotsPc.FabricablesAsync(baseGreffe, ids, ct),
            .. await RegistreDesPc.FabricablesAsync(baseGreffe, ids, ct),
            .. await ActeNumerise.FabricablesAsync(baseGreffe, ids, ct),
            .. await LettreEnvoiReda.FabricablesAsync(baseGreffe, ids, ct),
            .. await Kbis.FabricablesAsync(baseGreffe, ids, ct),
            .. await MinutesAudience.FabricablesAsync(baseGreffe, ids, ct)];

    private static string Fichier(string titre)
    {
        var propre = new string([.. titre.Select(c => Path.GetInvalidFileNameChars().Contains(c) || char.IsControl(c) ? ' ' : c)]).Trim();
        return (propre.Length > 80 ? propre[..80].Trim() : propre) + ".pdf";
    }
}
