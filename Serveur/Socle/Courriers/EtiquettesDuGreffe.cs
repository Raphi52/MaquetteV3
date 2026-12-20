using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Security;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Courriers;

/// <summary>
/// TRA-014 : EDITER DES ETIQUETTES POUR LES DECLARATIONS ET LES INSTANCES (lot 9 du plan-78e3a1ea, 20/12/2026). Mode d'emploi :
/// docs/reconstruction/transverse-courriers.md.
///
/// SOURCE (ancien RIG) :
///   - LES INSTANCES (fonction JREG, « Editer registres et étiquettes du judiciaire ») : l'etat Crystal InstanceEtiquette.rpt (parametres
///     d'edition ETIQUETTES_INSTANCES et ETIQUETTES_INS_DBL de RIG_DEV, FUSION_CRYSTAL, maquettes 3801_ETIQUETTES_INST et 3801_ETIQUETTES_DBL sans
///     document Word) sur la vue CR_SE_Etiquette (BaseDeDonnées\RigDatabase\dbo\Views\CR_SE_Etiquette.sql) : UNE ETIQUETTE PAR PARTIE de
///     l'instance, son numero de role, l'ordre, la civilite, la designation et la qualite de la partie, son postulant et son plaidant
///     (MANDATAIRE), le mode de presentation ; jointure INTERNE sur MODE_PRESENTATION : une partie sans mode de presentation n'a pas
///     d'etiquette ;
///   - LES DECLARATIONS (fonction RETIQ1, « Edition des étiquettes des inscriptions du RCS ») : le processus VB6 ETIQ1 (ULT_0CCETIQ.cls) prend la
///     date de travail (1DT06) et edite la maquette LETIQ1 (RCS\MaquettesLot1\Commun\LETIQ1_2_IMP.htm : chrono, date, titre, SIREN, gestion) :
///     UNE ETIQUETTE PAR INSCRIPTION AU RCS du jour (v2.INSCRIPTION_RCS, son dossier par rec.ActionRegistre).
/// CE QUE FAIT LA V3 : la planche est une MAQUETTE WORD de la V3 (<see cref="Maquette"/> : deux etiquettes par ligne, une region « Planche »
/// repetee par ligne) fusionnee et mise en page par le moteur commun des documents (MoteurEditions.Fabriquer, lot 1) ; la route rend le PDF,
/// sans rien ecrire, comme RIG v2 montre l'etat Crystal a l'ecran (sans DEMANDE_EDITION, EditionsEtatsV2).
/// ECARTS NOMMES (a valider) : RIG v2 imprime un etat Crystal ou une maquette lot 1 HTML, que la V3 n'a pas (ni Crystal ni moteur lot 1) ; la
/// mise en page de la planche est celle de la V3 (deux colonnes), pas celle de l'etiquette d'origine ; les options 1/2 de ETIQ1 (actions RCS,
/// sequence W) ne sont pas reprises : toutes les inscriptions du jour sont etiquetees.
/// </summary>
internal static class EtiquettesDuGreffe
{
    /// <summary>Une etiquette : ses lignes, dans l'ordre.</summary>
    internal sealed record Etiquette(IReadOnlyList<string> Lignes);

    /// <summary>Les qualites de partie de RIG v2 que l'etiquette ecrit en clair (les parties filtrees D, F, I du judiciaire).</summary>
    private static string Qualite(string code) => code.Trim().ToUpperInvariant() switch
    {
        "D" => "Demandeur",
        "F" => "Défendeur",
        "I" => "Intervenant",
        var autre => autre,
    };

    /// <summary>
    /// Les etiquettes des instances <paramref name="ids"/> (dans cet ordre) : une par partie, comme CR_SE_Etiquette -- « Rôle n° », la partie et
    /// sa qualite, son postulant, son plaidant. Une instance absente de la base n'en a aucune.
    /// </summary>
    internal static async Task<List<Etiquette>> InstancesAsync(SqlConnection cn, IReadOnlyList<int> ids, CancellationToken ct)
    {
        var etiquettes = new List<Etiquette>();
        if (ids.Count == 0) return etiquettes;
        var marques = ids.Select((_, i) => $"@i{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT i.INSTN_ID_INSTN, ISNULL(i.INSTN_NUM_ROLE, ''), ISNULL(p.PRT_CIVILITE, ''), ISNULL(p.PRT_DESIGNATION, ''),
                   ISNULL(p.PRT_QUALIF_PARTIE, ''), ISNULL(pos.MNDTR_CIVILITE, ''), ISNULL(pos.MNDTR_NOM, ''), ISNULL(pla.MNDTR_CIVILITE, ''),
                   ISNULL(pla.MNDTR_NOM, ''), ISNULL(mp.R_MODEPRESEN_DEVELOPPE_EDIT, '')
            FROM v2.INSTANCE AS i
            INNER JOIN v2.PARTIE AS p ON p.PRT_ID_INSTN = i.INSTN_ID_INSTN
            LEFT JOIN v2.MANDATAIRE AS pos ON pos.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_POS
            LEFT JOIN v2.MANDATAIRE AS pla ON pla.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_PLAI
            INNER JOIN v2.MODE_PRESENTATION AS mp ON mp.R_MODEPRESEN_VALEUR = p.PRT_MODE_PRESENTATION
            WHERE i.INSTN_ID_INSTN IN ({string.Join(", ", marques)})
            ORDER BY p.PRT_NUM_ORDRE, p.PRT_ID_PRT
            """, cn);
        for (var i = 0; i < ids.Count; i++) cmd.Parameters.AddWithValue(marques[i], ids[i]);
        var parInstance = ids.Distinct().ToDictionary(id => id, _ => new List<Etiquette>());
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                string S(int k) => Convert.ToString(r.GetValue(k), CultureInfo.InvariantCulture)!.Trim();
                var lignes = new List<string> { $"Rôle n° {S(1)}", Joint(S(2), S(3)) };
                if (S(4).Length > 0) lignes.Add(Qualite(S(4)) + (S(9).Length > 0 ? $" — {S(9)}" : ""));
                if (S(6).Length > 0) lignes.Add($"Postulant : {Joint(S(5), S(6))}");
                if (S(8).Length > 0) lignes.Add($"Plaidant : {Joint(S(7), S(8))}");
                parInstance[r.GetInt32(0)].Add(new Etiquette(lignes));
            }
        foreach (var id in ids.Distinct()) etiquettes.AddRange(parInstance[id]);
        return etiquettes;
    }

    /// <summary>
    /// Les etiquettes des declarations inscrites au RCS le jour <paramref name="jour"/> (INSRC_DATE_FORMALITE), par numero chrono : le chrono et
    /// la date, le type d'inscription (TYPE_INS_RCS en forme d'edition), la denomination, le numero de gestion et le SIREN du dossier.
    /// </summary>
    internal static async Task<List<Etiquette>> DeclarationsAsync(SqlConnection cn, DateTime jour, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT ISNULL(i.INSRC_NUM_CHRONO, ''), i.INSRC_DATE_FORMALITE, ISNULL(t.R_TYPEINSRCS_SIMPLIFIE_EDIT, ISNULL(i.INSRC_TYPE_INS_RCS, '')),
                   ISNULL(d.NumeroGestion, ''), ISNULL(e.Denomination, ''), ISNULL(ISNULL(e.Siren, d.Siren), '')
            FROM v2.INSCRIPTION_RCS AS i
            OUTER APPLY (SELECT TOP (1) a.IdDossier FROM rec.ActionRegistre AS a WHERE a.IdInscriptionRegistre = i.INSRC_ID_INSRC ORDER BY a.Id) AS a
            LEFT JOIN rec.DossierRcs AS d ON d.Id = a.IdDossier
            LEFT JOIN rec.Entreprise AS e ON e.Id = d.IdEntreprise
            LEFT JOIN v2.TYPE_INS_RCS AS t ON t.R_TYPEINSRCS_VALEUR = i.INSRC_TYPE_INS_RCS
            WHERE i.INSRC_DATE_FORMALITE >= @jour AND i.INSRC_DATE_FORMALITE < DATEADD(day, 1, @jour)
            ORDER BY i.INSRC_NUM_CHRONO, i.INSRC_ID_INSRC
            """, cn);
        cmd.Parameters.AddWithValue("@jour", jour.Date);
        var etiquettes = new List<Etiquette>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string S(int k) => r.IsDBNull(k) ? "" : Convert.ToString(r.GetValue(k), CultureInfo.InvariantCulture)!.Trim();
            var date = r.IsDBNull(1) ? "" : DonneesEdition.Date(r.GetDateTime(1));
            var lignes = new List<string> { $"Inscription n° {S(0)} du {date}" };
            if (S(2).Length > 0) lignes.Add(char.ToUpperInvariant(S(2)[0]) + S(2)[1..]);
            if (S(4).Length > 0) lignes.Add(S(4));
            var siren = DonneesEdition.Siren(S(5));
            var references = string.Join(" — ", new[] { S(3).Length > 0 ? $"Gestion {S(3)}" : "", siren.Length > 0 ? $"RCS {siren}" : "" }
                                                     .Where(x => x.Length > 0));
            if (references.Length > 0) lignes.Add(references);
            etiquettes.Add(new Etiquette(lignes));
        }
        return etiquettes;
    }

    private static string Joint(string civilite, string nom) => civilite.Length == 0 ? nom : $"{civilite} {nom}";

    /// <summary>
    /// La PLANCHE en PDF : la maquette de la V3 fusionnee par le moteur commun avec une etape « Planche » par ligne de deux etiquettes ; rend le
    /// PDF et son nombre de pages. <paramref name="simples"/> : les donnees du greffe (DonneesEdition.GreffeAsync).
    /// </summary>
    internal static (byte[] Pdf, int Pages) Produire(IReadOnlyDictionary<string, string> simples, IReadOnlyList<Etiquette> etiquettes)
        => MoteurEditions.Fabriquer(Maquette.Value, new DonneesFusion(simples, Flux(etiquettes)));

    /// <summary>Le flux de la planche : une etape « Planche » par ligne, son operation « Etiquettes » et ses ULT « Gauche » et « Droite ».</summary>
    internal static XElement Flux(IReadOnlyList<Etiquette> etiquettes)
    {
        var document = DonneesEdition.Document("ETIQUETTES");
        for (var i = 0; i < etiquettes.Count; i += 2)
            document.Add(DonneesEdition.Etape("Planche", DonneesEdition.Operation("Etiquettes",
                ("Gauche", Valeur(etiquettes[i])), ("Droite", i + 1 < etiquettes.Count ? Valeur(etiquettes[i + 1]) : ""))));
        return document;
    }

    /// <summary>Les lignes d'une etiquette en une valeur de flux : sauts de ligne « ;cr;;lf; » de RIG v2, encodee pour le decodage de la fusion
    /// (HttpUtility.UrlDecode) ; un « | » d'une donnee, que la fusion lirait comme un saut de ligne, devient un blanc.</summary>
    private static string Valeur(Etiquette e)
        => WebUtility.UrlEncode(string.Join(";cr;;lf;", e.Lignes.Select(l => l.Replace("|", " ", StringComparison.Ordinal))));

    // ------------------------------------------------------------------ LA MAQUETTE DE LA PLANCHE

    private const string NsW = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>
    /// La maquette Word de la planche, au format des maquettes de RIG v2 (champs MERGEFIELD complexes, region TableStart / TableEnd) : A4, marges
    /// de 1 cm, un tableau de deux colonnes de 9,5 cm ; chaque ligne (hauteur 3,7 cm au moins) est la region « Planche », repetee par le moteur
    /// pour chaque etape « Planche » du flux, avec les champs « Planche-Etiquettes-Gauche » et « Planche-Etiquettes-Droite ».
    /// </summary>
    internal static readonly Lazy<byte[]> Maquette = new(() =>
    {
        static string Champ(string nom)
            => "<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>"
               + $"<w:r><w:instrText xml:space=\"preserve\"> MERGEFIELD {SecurityElement.Escape(nom)} \\* MERGEFORMAT </w:instrText></w:r>"
               + "<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>"
               + $"<w:r><w:t>«{SecurityElement.Escape(nom)}»</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";
        const string Cellule = "<w:tcPr><w:tcW w:w=\"5386\" w:type=\"dxa\"/></w:tcPr>";
        var corps = "<w:tbl><w:tblPr><w:tblW w:w=\"10772\" w:type=\"dxa\"/><w:tblLayout w:type=\"fixed\"/><w:tblBorders>"
                    + "<w:top w:val=\"dotted\" w:sz=\"4\"/><w:left w:val=\"dotted\" w:sz=\"4\"/><w:bottom w:val=\"dotted\" w:sz=\"4\"/>"
                    + "<w:right w:val=\"dotted\" w:sz=\"4\"/><w:insideH w:val=\"dotted\" w:sz=\"4\"/><w:insideV w:val=\"dotted\" w:sz=\"4\"/></w:tblBorders>"
                    + "<w:tblCellMar><w:top w:w=\"170\" w:type=\"dxa\"/><w:left w:w=\"227\" w:type=\"dxa\"/><w:bottom w:w=\"113\" w:type=\"dxa\"/>"
                    + "<w:right w:w=\"227\" w:type=\"dxa\"/></w:tblCellMar></w:tblPr>"
                    + "<w:tblGrid><w:gridCol w:w=\"5386\"/><w:gridCol w:w=\"5386\"/></w:tblGrid>"
                    + "<w:tr><w:trPr><w:cantSplit/><w:trHeight w:val=\"2098\" w:hRule=\"atLeast\"/></w:trPr>"
                    + $"<w:tc>{Cellule}<w:p>{Champ("TableStart:Planche")}{Champ("Planche-Etiquettes-Gauche")}</w:p></w:tc>"
                    + $"<w:tc>{Cellule}<w:p>{Champ("Planche-Etiquettes-Droite")}{Champ("TableEnd:Planche")}</w:p></w:tc>"
                    + "</w:tr></w:tbl><w:p/>";
        using var memoire = new MemoryStream();
        using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Partie(string nom, string contenu)
            {
                using var e = zip.CreateEntry(nom).Open();
                e.Write(Encoding.UTF8.GetBytes(contenu));
            }
            Partie("[Content_Types].xml", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                <Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/>
                </Types>
                """);
            Partie("_rels/.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                </Relationships>
                """);
            Partie("word/_rels/document.xml.rels", """
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rIdStyles" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
                </Relationships>
                """);
            Partie("word/styles.xml", $"""
                <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
                <w:styles xmlns:w="{NsW}"><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="Arial" w:hAnsi="Arial"/><w:sz w:val="20"/></w:rPr>
                </w:rPrDefault></w:docDefaults><w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/>
                <w:pPr><w:spacing w:after="0"/></w:pPr></w:style></w:styles>
                """);
            Partie("word/document.xml", $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="{NsW}"><w:body>{corps}"""
                + """<w:sectPr><w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="567" w:right="567" w:bottom="567" w:left="567" w:header="0" w:footer="0"/>"""
                + "</w:sectPr></w:body></w:document>");
        }
        return memoire.ToArray();
    });
}
