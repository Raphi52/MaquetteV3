using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LES RECLAMATIONS, LES RETOURS ET LE BORDEREAU D'INSCRIPTION « LOT 1 » DE RIG v2 FABRIQUES PAR LA V3 (lot 6 du plan-9ec7f16d, 23/12/2026 ;
// Serveur\Socle\Editions\ModelesLotUn.cs, FluxReclamations.cs). Les modeles RIG .html du meme lot (LOT2_RECLAM_RCS, REFUS_DCA_DEMAT_STD, REGUL_BE_47_1...) sont
// juges avec les autres, par ModelesHtmlProcessus.cs.
// RIG v2 ne garde pas les donnees de ces quatre modeles (son fichier « .mot » disparait, DMNED_NUM_DOCUMENT_FLUX est nul) : ses valeurs ne se lisent que dans le
// document qu'il a range en GED. Pour chaque edition de reference (copie de dev : Outils\Repetition\DonneesDev.cs, ReclamationsDeReference) :
//   1. champ par champ : chaque valeur que la V3 extrait de SA base et que le modele imprime se lit dans le document de RIG v2 ;
//   2. mot a mot : le document que la V3 fabrique porte exactement les mots et les images de celui de RIG v2, zones de texte et en-tetes compris -- une valeur de RIG v2
//      que la V3 n'aurait pas extraite manquerait ici ;
//   3. contre-epreuve : le meme document avec UN champ change n'est plus egal (la comparaison voit une donnee fausse).
// Puis « Visualiser » (MaquettesV3) : la meme edition, videe de son document le temps d'une transaction annulee, est offerte et rendue. « EditionsCheck --reclamations » ne joue que cette section ;
// « --reclamations=4448824,... » ces editions.
internal static partial class Programme
{
    /// <summary>Les editions de reference : le modele, ses editions de RIG_DEV (aout a novembre 2026), un champ dont le changement doit se voir.</summary>
    private static readonly (string Modele, int[] Editions, string Temoin)[] ReferencesLotUn =
    [
        ("ARECLAREJ_7_IMP", [4448825, 4448824, 4435102, 4435049], "Date Clot Reclam"),
        ("ARECLAREJ_6_IMP", [4448823, 4433050], "Date Clot Reclam"),
        ("ARECLARET_8_IMP", [4448829, 4448828], "montant DCA"),
        ("BORDACTE_1_IMP", [4450581, 4448831, 4447154, 4434884], "Nom controleur"),
    ];

    private static bool SeulementReclamations => Argument("--reclamations") is not null;

    private static async Task ReclamationsAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine("=== Réclamations, retours et bordereau d'inscription « lot 1 » : données et document contre RIG v2");
        var choisies = Argument("--reclamations=")?.Split('=', 2)[1].Split(',').Select(int.Parse).ToHashSet();
        Exiger(ModelesLotUn.Processus.Keys.Order(StringComparer.Ordinal).SequenceEqual(ReferencesLotUn.Select(r => r.Modele).Concat(ModelesRequisition.Keys).Order(StringComparer.Ordinal)),
            "chaque modèle « lot 1 » que la V3 fabrique a ses éditions de référence, ici ou tirées au sort (DocumentsRequisition.cs)");
        using var word = new LecteurWord();
        foreach (var (modele, editions, temoin) in ReferencesLotUn)
        {
            if (await ModelesLotUn.ModeleAsync(v3, modele, CancellationToken.None) is not { } m)
            {
                Exiger(false, $"{modele} : modèle repris dans edi.ModeleLotUn (.\\donnees-dev.ps1)");
                continue;
            }
            // Un jeu de dev prepare avant que RIG_DEV soit remise a une date anterieure porte parfois une autre formalite sous le meme numero : la comparer ne prouverait rien.
            var memes = new List<int>();
            foreach (var id in choisies is null ? editions : editions.Where(choisies.Contains))
                if (await FormaliteLotUnAsync(v3, "v2", id) == await FormaliteLotUnAsync(v2, "dbo", id)) memes.Add(id);
                else Console.WriteLine($"       {modele} : l'édition {id} écartée, RIG_DEV porte aujourd'hui une autre formalité sous ce numéro");
            Exiger(choisies is not null || memes.Count >= 2, $"{modele} : {memes.Count} éditions de référence comparables sur {editions.Length} (deux au moins)");
            foreach (var id in memes) await UneEditionLotUnAsync(v3, v2, word, m, id, temoin, sortie);
            if (choisies is null && memes.Count > 0) await VisualiserLotUnAsync(v3, word, modele, memes[0]);
        }
    }

    /// <summary>Ce qui fait la demande de l'edition : son numero, et ce que sa formalite d'endettement porte.</summary>
    private static async Task<string?> FormaliteLotUnAsync(SqlConnection cn, string schema, int id)
    {
        await using var cmd = new SqlCommand($"""
            SELECT CONCAT(d.DMND_NUM_DEMANDE, '|', f.FMEDT_ID_INSCR, '|', f.FMEDT_ID_MNMRG, '|', f.FMEDT_ID_RDTTL)
            FROM {(schema == "v2" ? "(SELECT Id AS DMNED_ID_DMNED, IdDemande AS DMNED_ID_DMND FROM edi.Edition)" : "dbo.DEMANDE_EDITION")} AS e JOIN {(schema == "v2" ? "(SELECT Id AS DMND_ID_DMND, NumeroDemande AS DMND_NUM_DEMANDE, IdFormaliteSurete AS DMND_ID_FMEDT FROM rcs.DemandeLiee)" : "dbo.DEMANDE")} AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
            LEFT JOIN {schema}.FORMALITE_ENDETTEMENT AS f ON f.FMEDT_ID_FMEDT = d.DMND_ID_FMEDT
            WHERE e.DMNED_ID_DMNED = @i
            """, cn);
        cmd.Parameters.AddWithValue("@i", id);
        return await cmd.ExecuteScalarAsync() as string;
    }

    private static async Task VisualiserLotUnAsync(SqlConnection v3, LecteurWord word, string modele, int id)
    {
        async Task JouerAsync(string sql)
        {
            await using var cmd = new SqlCommand(sql, v3);
            await cmd.ExecuteNonQueryAsync();
        }
        Exiger(!(await MaquettesV3.FabricablesAsync(v3, [id], CancellationToken.None)).Contains(id), $"{modele} : l'édition {id}, dont le document existe, n'est pas refaite");
        await JouerAsync("BEGIN TRANSACTION");
        try
        {
            await JouerAsync($"UPDATE edi.Edition SET NumeroDocument = NULL WHERE Id = {id}");
            var offerte = (await MaquettesV3.FabricablesAsync(v3, [id], CancellationToken.None)).Contains(id);
            var document = await MaquettesV3.DocumentEditionAsync(v3, id, DateTime.Now, CancellationToken.None);
            var mots = document is null ? 0 : word.Lire(document.Contenu!, Path.GetExtension(document.Nom))?.SelectMany(Mots).Count() ?? 0;
            Exiger(offerte && mots > 20, $"« Visualiser » : l'édition {id} ({modele}) sans document est offerte et rendue ({document?.Nom}, {mots} mots)");
        }
        finally { await JouerAsync("ROLLBACK TRANSACTION"); }
    }

    private static async Task UneEditionLotUnAsync(SqlConnection v3, SqlConnection v2, LecteurWord word, ModelesLotUn.Modele m, int id, string temoin, string sortie)
    {
        var ct = CancellationToken.None;
        var titre = $"{m.Code} (demande d'édition {id})";
        if (await ModelesLotUn.EditionAsync(v3, id, ct) is not { } e) { Exiger(false, $"{titre} : l'édition est dans la base V3 (.\\donnees-dev.ps1 -Completer)"); return; }
        var numero = (await ModelesLotUn.EditionAsync(v2, id, ct, "dbo"))?.NumeroDocument;
        if (numero is null || await DocumentV2Async(v2, numero) is not { } docV2 || word.Lire(docV2, ".doc") is not { } texteV2) { Exiger(false, $"{titre} : document de RIG v2 lisible"); return; }
        var imagesV2 = word.Images;
        var date = await DateDocumentV2Async(v2, numero);
        if (await ModelesLotUn.FluxAsync(v3, e, date, ct) is not { } flux) { Exiger(false, $"{titre} : la V3 extrait ses données"); return; }

        // 1. Chaque valeur imprimee, ligne par ligne, dans le document de RIG v2.
        var lus = m.Html is { } html ? MoteurModelesHtml.References(html).Select(r => r.Ult).ToHashSet(StringComparer.Ordinal)
            : FusionDocx.Champs(m.Docx!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        static string Serre(string s) => string.Concat(SansTypographie(s).Where(c => !char.IsWhiteSpace(c)));
        var pageV2 = Serre(string.Concat(texteV2));
        var champs = flux.SelectNodes("//ULT")!.Cast<XmlNode>().Where(u => m.Docx is null || !u.ParentNode!.Attributes!["LIBELLE"]!.Value.Contains('.', StringComparison.Ordinal))
            .Select(u => (Champ: u.Attributes!["LIBELLE"]!.Value, Valeur: u.Attributes!["VALEUR"]!.Value)).Where(c => lus.Contains(c.Champ) && c.Valeur.Length > 0).ToList();
        var absents = champs.Where(c => c.Valeur.Split('|').Any(l => !pageV2.Contains(Serre(l), StringComparison.Ordinal))).Select(c => $"[{c.Champ}] = « {Court(c.Valeur)} »").ToList();
        Exiger(absents.Count == 0 && champs.Count > 0, $"{titre} : {champs.Count} champs extraits de la base V3, tous lus dans le document de RIG v2{(absents.Count == 0 ? "" : " -- " + string.Join(", ", absents))}");

        // 2. Le document, mot a mot.
        async Task<string> EcartAsync(XmlDocument donnees, string? fichier)
        {
            var (octets, extension) = await ModelesLotUn.FabriquerAsync(v3, m, e, donnees, date, ct);
            if (fichier is not null) await File.WriteAllBytesAsync(Path.Combine(sortie, $"{fichier}{extension}"), octets);
            if (word.Lire(octets, extension) is not { } texteV3) return "Word ne lit pas le document de la V3";
            if (fichier is not null) await File.WriteAllLinesAsync(Path.Combine(sortie, $"{fichier}.txt"), texteV3);
            var (manquent, deTrop, _) = Ecarts(texteV2.Select(SansTypographie).SelectMany(Mots), texteV3.Select(SansTypographie).SelectMany(Mots));
            var mots = manquent.Count == 0 && deTrop.Count == 0 || Serre(string.Concat(texteV3)) == pageV2;
            return (mots ? "" : $"manquent à la V3 {string.Join(", ", manquent.Take(8))} ; en trop {string.Join(", ", deTrop.Take(8))}") + (word.Images == imagesV2 ? "" : $" ; images {imagesV2} V2, {word.Images} V3");
        }
        var ecart = await EcartAsync(flux, $"{m.Code}-{id}-v3");
        await File.WriteAllBytesAsync(Path.Combine(sortie, $"{m.Code}-{id}-v2.doc"), docV2);
        await File.WriteAllLinesAsync(Path.Combine(sortie, $"{m.Code}-{id}-v2.txt"), texteV2);
        Exiger(ecart.Length == 0, $"{titre} : document de la V3 = document de RIG v2 mot à mot ({texteV2.SelectMany(Mots).Count()} mots, {imagesV2} image(s) ou zone(s)){(ecart.Length == 0 ? "" : " -- " + ecart)}");

        // 3. La contre-epreuve.
        var faux = (XmlDocument)flux.CloneNode(true);
        ((XmlElement)faux.SelectSingleNode($"//ULT[@LIBELLE='{temoin}']")!).SetAttribute("VALEUR", "99/99");
        Exiger((await EcartAsync(faux, null)).Contains("99/99", StringComparison.Ordinal), $"{titre} : contre-épreuve, le champ [{temoin}] changé se voit dans la comparaison");
    }
}
