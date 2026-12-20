using System.Text.Json;

namespace RigV3.Contrats.EcransGeneres;

/// <summary>
/// LA MINUTE D'UNE DECISION A ASSEMBLER PAR LE WORD DU POSTE (lot 4 du plan-e9308773, 19/12/2026 ; docs/reconstruction/couverture-v2/editions.md,
/// « Impression des minutes (REDA) »). RIG v2 fabrique la minute sur son serveur d'editions (RigEditionLot2\REDA\TemplateDocumentREDA.cs,
/// GenererEditionREDA) : le jugement redige, ses gabarits d'en-tete et de fin, les variables des sections d'edition. Le serveur V3 n'appelle
/// jamais Word : il rassemble ici, depuis SA base, tout ce qu'il faut (Serveur\Socle\Editions\MinutesAudience.cs), et le poste l'assemble avec
/// son Word (Pont\AssemblageMinuteReda.cs). Le paquet voyage dans <see cref="DocumentEdition.Contenu"/>, en JSON, sous le type <see cref="Type"/>.
/// </summary>
/// <param name="IdDecision">DCJDC_ID_DCJDC.</param>
/// <param name="NomDocument">Le nom du document, comme RIG v2 le range : « $doc_&lt;instance&gt;_&lt;decision&gt;.doc ».</param>
/// <param name="Jugement">Le jugement redige (DOCUMENT_DOSSIER.DCMDS_NUM_DOCUMENT_1, un Word 97 de la GED), tel quel.</param>
/// <param name="Entete">Le gabarit d'en-tete ($edi_Entete_Minute.doc), son tableau donne les deux lignes du tableau de tete.</param>
/// <param name="Fin">Le gabarit de fin ($edi_Fin_Minute.doc), ajoute en fin de document.</param>
/// <param name="TexteEntetePage">L'en-tete de page (reglage REDA_ENTETE_TEXTE) : NUM_ROLE et NUM_MINUTE deja remplaces, un mot entre % est un
/// champ Word (« 2025F02520 - 2608300051/%PAGE% »).</param>
/// <param name="Sections">Les sections d'edition (SECTION_MAQUETTE au niveau de fusion « edition ») et leurs lignes.</param>
/// <param name="DataMatrixDebut">L'image PNG du DataMatrix « JUDO&lt;decision&gt; » (minute numerisee), ou null.</param>
/// <param name="DataMatrixFin">L'image PNG du DataMatrix « END/&lt;decision&gt; », ou null.</param>
/// <param name="NumRole">INSTN_NUM_ROLE de l'instance (le message d'un tableau de tete deforme le nomme).</param>
/// <param name="TableauDeTeteCm">Hauteurs des deux lignes du tableau de tete et largeur de la 1re cellule de la 2e, en cm (REDA_TAILLE_LIGNE1_ENTETE,
/// REDA_TAILLE_LIGNE2_ENTETE, REDA_LARGEUR_COL1_LIGNE2_ENTETE ; 4, 1 et 3 par defaut : TemplateDocumentREDA.FormaterTableauPremierePage).</param>
public sealed record PaquetMinuteReda(
    int IdDecision,
    string NomDocument,
    byte[] Jugement,
    byte[] Entete,
    byte[] Fin,
    string TexteEntetePage,
    IReadOnlyList<SectionMinuteReda> Sections,
    byte[]? DataMatrixDebut,
    byte[]? DataMatrixFin,
    string NumRole,
    IReadOnlyList<double> TableauDeTeteCm,
    AnnexesMinuteReda? Annexes = null)
{
    /// <summary>Le type du paquet dans <see cref="DocumentEdition.Type"/> : le poste le reconnait et l'assemble avant de le montrer.</summary>
    public const string Type = "application/vnd.rigv3.minute-reda+json";

    public byte[] EnJson() => JsonSerializer.SerializeToUtf8Bytes(this);

    /// <summary>Le paquet lu ; null s'il est illisible ou incomplet (le poste montre alors un motif au lieu du document). Incomplet : un JSON bien
    /// forme auquel manque un champ attendu, un tableau de tete sans ses trois mesures, une section sans code ou sans lignes (un serveur d'une autre
    /// version). System.Text.Json laisse null un champ absent sans rien dire : sans ce controle, « {} » faisait ecrire un jugement null et
    /// « Visualiser » levait une exception au lieu de son motif (tests\ApercuEditionCheck, paquets 24 a 26).</summary>
    public static PaquetMinuteReda? DepuisJson(byte[] json)
    {
        PaquetMinuteReda? paquet;
        try { paquet = JsonSerializer.Deserialize<PaquetMinuteReda>(json); }
        catch (JsonException) { return null; }
        return paquet is { NomDocument.Length: > 0, Jugement.Length: > 0, Entete.Length: > 0, Fin.Length: > 0, TexteEntetePage: not null,
                           Sections: not null, NumRole: not null, TableauDeTeteCm.Count: 3 }
               && paquet.Sections.All(s => s is { Code: not null, Lignes: not null } && s.Lignes.All(l => l is not null))
               && (paquet.Annexes is null || paquet.Annexes is { Pieces.Count: > 0, Prefixe.Length: > 0, Taille: > 0 } a
                   && !string.IsNullOrWhiteSpace(a.Police) && a.Pieces.All(p => p is { Length: > 0 }))
            ? paquet
            : null;
    }
}

/// <summary>Une section d'edition de la minute et les lignes de sa requete (SectionREDA.ConvertDataReader : nom de colonne -> valeur en texte).</summary>
/// <param name="Code">SCTMQ_CODE_SECTION_MAQUETTE (« ENTETE_EDITION »), tel que le document le balise : « &lt;SECTION ENTETE_EDITION&gt; ».</param>
/// <param name="Occurrence">SCTMQ_NIVEAU_OCCURRENCE : au-dessus de 1, le contenu de la section est repete une fois par ligne.</param>
/// <param name="Persistance">SCTMQ_NIVEAU_PERSISTANCE : 0, une section sans ligne est videe.</param>
/// <param name="Lignes">Les lignes ; les noms de colonne gardent leur « $ » (« $VilleGreffe ») et se comparent sans casse.</param>
public sealed record SectionMinuteReda(string Code, int Occurrence, int Persistance, IReadOnlyList<IReadOnlyDictionary<string, string>> Lignes);
