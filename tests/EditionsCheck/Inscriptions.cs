using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;

// LES DOCUMENTS D'INSCRIPTION ET D'ENDETTEMENT FAITS PAR LA V3 SEULE (lot 5 du plan-9ec7f16d, 22/12/2026 ; Serveur/Socle/Editions/FluxInscriptions.cs,
// EtatsCommande.cs). Pour chaque modèle, une ou plusieurs éditions de RIG_DEV dont RIG v2 a rangé le XML et le document :
//   1. le XML ENTIER : la V3 extrait le sien de SA base (copie de dev complétée : Outils\Repetition\DonneesDev.cs, InscriptionsDeReference) ; chaque étape, chaque
//      opération et chaque ULT, lue ou non par le modèle, est comparée à celle du XML de RIG v2 (plus que les processus judiciaires, dont seuls les champs lus le sont) ;
//   2. le document : le modèle de la base V3 fusionné avec ce XML, lu par le Word du poste, égal mot à mot et image à image au document de RIG v2.
// « --inscriptions » : cette section seule ; « --inscriptions=LOT2_CMMA_1_IMP » : ce modèle seulement.
internal static partial class Programme
{
    /// <summary>Les éditions de référence, nées avant la copie du 01/12/2026. Écartées : 4450864, 4450863 et 4450798 (leur numéro est pris dans la copie par des éditions
    /// nées en V3), 4450766 (son document a été fait par NéoRIG),
    /// 4447162 (l'inscription en masse de sa demande n'est plus celle que RIG v2 a imprimée, et celle-là n'est pas dans la copie).</summary>
    private static readonly (string Modele, int[] Editions)[] ReferencesInscriptions =
    [
        ("LETTRE_ENVOI_ENDETTE", [4450578, 4448420, 4448418, 4448293, 4448281]),
        ("LETTRE_ENVOI_CINS", [4448277, 4448252]),
        ("LOT2_RECEPISSE_INS", [4434882, 4448419, 4448294, 4448292, 4448284]),
        ("LOT2_RECLAM_INS", [4450577, 4448295, 4448288, 4448266]),
        ("LOT2_REFUS_INS", [4448282, 4448267]),
        ("LOT2_ATTENTE_INS", [4448254]),
        ("LOT2_CMMA_1_IMP", [4450580, 4448287, 4448286, 4448283, 4448261]),
        ("LOT2_CRADINS_1_IMP", [4448290, 4448289, 4448285, 4448262]),
        ("LOT2_CDEPACT_1_IMP", [4448279, 4448278, 4448257]),
        ("LOT2_CINPI_2_IMP", [4448280, 4448276, 4448259]),
        ("LOT2_CERTI_TRANSF_WA", [4448258]),
        ("LOT2_RECAP_INS_1_IMP", [4448264]),
        ("LOT2_BORDACTE_1_IMP", [4448255]),
        ("LOT2_ETAT_END_RSM", [4450403, 4450206, 4450154, 4448435, 4447038, 4443578, 4439310, 4438074]),
        ("LOT2_ETAT_END_DEBEND_HM", [4450660, 4448434]),
        ("IM_BORD_INS_ACC", [4450592, 4447161, 4447160, 4430006]),
        ("IM_BORD_INS_REJ", [4450599, 4450591, 4447159]),
        ("IM_BORD_INS_ATT", [4450598, 4450597]),
        ("RPT_ETAT_ENDETTEMENT", [4436585, 4436441, 4433005, 4433003]),
        ("RPT_ETAT_FAILLITE", [4431624, 4430403, 4429705]),
        ("RPT_ETAT_NON_OPPOSIT", [4429763, 4429697, 4426398]),
    ];

    /// <summary>L'état du greffe au jour où RIG v2 a fait ces éditions, posé avant chacune dans sa transaction annulée. RIG_DEV sert à d'autres et bouge : au
    /// 26/12/2026, la date de travail des inscriptions (WINS) y est au 21/10/2026 au lieu du 20, et la ville du greffe de dev 9995, alors « . » d'un tribunal des activités économiques, est
    /// « Ville Amitel Dev », tribunal de commerce. Le banc suit les documents, pas la copie du jour.</summary>
    private static readonly string EtatDuGreffe = DatesWins("20261020", "20261020") + "; " + SansFormalitesV3 + "; UPDATE ref.Greffe SET Ville = N'.', TypeGreffe = 'TAE' WHERE Code = '9995'";

    /// <summary>L'état de la base au jour où RIG v2 a fait le document, quand la copie du 01/12/2026 ne l'a plus : (avant le XML, avant le document). Joué dans une
    /// transaction annulée, après <see cref="EtatDuGreffe"/> : la base de dev ne change pas.</summary>
    private static readonly Dictionary<int, (string AvantXml, string AvantDocument)> EtatsDuJour = new()
    {
        // Deux éditions de mars, avant que la date de travail passe au 20/10/2026 ; le greffe de RIG_DEV éditait sous 3801 avant septembre, sous 9995 depuis.
        [4434882] = (DatesWins("20260324", "20260323"), "UPDATE ref.InformationGreffe SET CodeGreffe = '3801'"),
        // Le lot de ce bordereau n'était pas encore facturé (il l'est sous 26-019110).
        [4430006] = ("UPDATE edi.LotInscription SET NumeroFacture = NULL WHERE Id = (SELECT IdLotInscription FROM edi.InscriptionRecue WHERE Id = 90667)", ""),
        // L'inscription 2017J000012, périmée le 19/10/2020 dans RIG_DEV, a été renouvelée en V3 le 30/12/2026.
        [4438074] = (DatesWins("20260324", "20260323") + "; UPDATE rcs.Surete SET DatePeremption = '20201019' WHERE Id = 201257", ""),
        // Le motif de la réclamation, encore attendu ce jour-là, a été satisfait depuis.
        [4450577] = ("UPDATE rcs.ReclamationMotif SET EstLeve = 0 WHERE Id = 397841", ""),
    };

    /// <summary>La copie de dev sert à tous : les formalités et les actes saisis en V3 (sans identifiant v2) sur une inscription reprise de RIG v2 ne sont pas dans ses documents. Rangés sur la plus ancienne
    /// inscription, de 1994, qu'aucune édition du banc ne lit.</summary>
    private const string SansFormalitesV3 = "UPDATE f SET IdSurete = (SELECT MIN(Id) FROM rcs.Surete) FROM rcs.FormaliteSurete AS f JOIN rcs.Surete AS s ON s.Id = f.IdSurete WHERE f.IdV2 IS NULL AND s.IdV2 IS NOT NULL; "
        + "UPDATE a SET IdSurete = (SELECT MIN(Id) FROM rcs.Surete) FROM rcs.ActeSurete AS a JOIN rcs.Surete AS s ON s.Id = a.IdSurete WHERE a.IdV2 IS NULL AND s.IdV2 IS NOT NULL";

    private static string DatesWins(string travail, string fraicheur)
        => $"UPDATE ref.DateTravail SET DateTravail = '{travail}', DateFraicheur = '{fraicheur}', EstAutomatique = 0, EstAutomatiqueFraicheur = 0 WHERE Code = 'WINS'";

    private static string? ArgumentInscriptions => Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--inscriptions", StringComparison.OrdinalIgnoreCase));

    private static bool SeulementInscriptions => ArgumentInscriptions is not null;

    private static async Task InscriptionsAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine("=== Inscriptions et états d'endettement : XML extrait par la V3, document fabriqué depuis ce XML");
        var dossier = Path.Combine(sortie, "inscriptions");
        Directory.CreateDirectory(dossier);
        var filtre = ArgumentInscriptions?.Split('=', 2) is [_, var f] ? f : null;
        using var word = new LecteurWord();
        foreach (var (modele, editions) in ReferencesInscriptions.Where(r => filtre is null || filtre.Split(',').Contains(r.Modele, StringComparer.Ordinal)))
            foreach (var id in editions)
                await AnnuleAsync(v3, () => UneInscriptionAsync(v3, v2, word, modele, id, dossier));
        if (filtre is null)
        {
            await AnnuleAsync(v3, () => ApresProductionInscriptionsAsync(v3));
            await RefusEtatsCommandeAsync(v3);
        }
    }

    /// <summary>Joue <paramref name="essai"/> dans une transaction toujours annulée.</summary>
    private static async Task AnnuleAsync(SqlConnection v3, Func<Task> essai)
    {
        await SqlAsync(v3, "BEGIN TRANSACTION");
        try { await essai(); }
        finally { await SqlAsync(v3, "IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION"); }
    }

    private static async Task SqlAsync(SqlConnection cn, string sql)
    {
        if (sql.Length == 0) return;
        await using var cmd = new SqlCommand(sql, cn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalaireAsync(SqlConnection cn, string sql)
    {
        await using var cmd = new SqlCommand(sql, cn);
        return await cmd.ExecuteScalarAsync() is { } v and not DBNull ? v : null;
    }

    /// <summary>Ce que RIG v2 écrit avec le document : la mention certifiée n'est marquée éditée qu'à la dernière édition du groupe ; la commande sans date d'état prend
    /// la date de fraîcheur, une commande datée garde la sienne.</summary>
    private static async Task ApresProductionInscriptionsAsync(SqlConnection v3)
    {
        const string marquee = "SELECT CONVERT(int, EstEditee) FROM rcs.FormaliteSurete WHERE Id = 235201";
        await SqlAsync(v3, "UPDATE edi.Edition SET NumeroGroupe = 'BANC' WHERE Id IN (4450578, 4450580)");
        await FluxInscriptions.ApresProductionAsync(v3, 4450578, DateTime.Now, CancellationToken.None);
        var apresLettre = await ScalaireAsync(v3, marquee);
        await FluxInscriptions.ApresProductionAsync(v3, 4450580, DateTime.Now, CancellationToken.None);
        var apresCertificat = await ScalaireAsync(v3, marquee);
        Exiger(apresLettre is 0 && apresCertificat is 1, $"mention certifiée : pas marquée éditée après la lettre ({apresLettre}), marquée après la dernière édition du groupe ({apresCertificat})");

        const string commande = "FROM rcs.CommandeEtatSurete WHERE IdDemande = (SELECT IdDemande FROM edi.Edition WHERE Id = 4450403)";
        await SqlAsync(v3, DatesWins("20260324", "20260323"));
        await SqlAsync(v3, $"UPDATE rcs.CommandeEtatSurete SET DateEdition = '20260102' WHERE Id IN (SELECT Id {commande})");
        await FluxInscriptions.ApresProductionAsync(v3, 4450403, DateTime.Now, CancellationToken.None);
        var datee = await ScalaireAsync(v3, $"SELECT DateEdition {commande}");
        await SqlAsync(v3, $"UPDATE rcs.CommandeEtatSurete SET DateEdition = NULL WHERE Id IN (SELECT Id {commande})");
        await FluxInscriptions.ApresProductionAsync(v3, 4450403, DateTime.Now, CancellationToken.None);
        var sansDate = await ScalaireAsync(v3, $"SELECT DateEdition {commande}");
        Exiger(datee is DateTime d && d == new DateTime(2026, 1, 2) && sansDate is DateTime f && f == new DateTime(2026, 3, 23),
            $"état d'endettement : la commande datée garde sa date ({datee}), celle sans date prend la fraîcheur du jour ({sansDate})");
    }

    /// <summary>Une commande qui porte une requête, ou un modèle à nœuds, n'est pas fabriquée ; la même sans l'une ni l'autre, si.</summary>
    private static async Task RefusEtatsCommandeAsync(SqlConnection v3)
    {
        static MoteurModelesHtml.Modele Modele(string corps) => new("RPT", "rpt.htm", corps, null, "", []);
        var parametres = new Dictionary<string, string> { ["NOM"] = "A;cr;;lf;B" };
        Exiger(EtatsCommande.Remplir(Modele("<p><!--REPORT_SQL.PARAMETRE:NOM--></p>"), parametres)?.Corps == "<p>A<br/>B</p>"
               && EtatsCommande.Remplir(Modele("<!--REPORT_SQL.NOEUD:X-->"), parametres) is null, "état d'une commande : le paramètre est posé, un modèle à nœuds est refusé");
        if (await MoteurModelesHtml.EditionAsync(v3, 4431624, CancellationToken.None, type: EtatsCommande.TypeGeneration) is not { } e) { Exiger(false, "l'édition 4431624 est dans la base V3"); return; }
        Exiger(EtatsCommande.Flux(e) is not null && EtatsCommande.Flux(e with { Parametres = new Dictionary<string, string> { ["REQUETE_SQL"] = "SELECT 1" } }) is null,
            "état d'une commande : une demande qui porte une requête est refusée, la même sans requête est faite");
    }

    private static async Task UneInscriptionAsync(SqlConnection v3, SqlConnection v2, LecteurWord word, string modele, int id, string dossier)
    {
        var etat = modele.StartsWith("RPT_", StringComparison.Ordinal);
        var cas = $"{modele} (demande d'édition {id})";
        var e = await MoteurModelesHtml.EditionAsync(v3, id, CancellationToken.None, type: etat ? EtatsCommande.TypeGeneration : MoteurModelesHtml.TypeGeneration);
        if (e is null || e.Maquette != modele) { Exiger(false, $"{cas} : la base V3 porte cette édition (compléter la copie de dev : .\\donnees-dev.ps1 -Completer)"); return; }
        var numero = (await MoteurModelesHtml.EditionAsync(v2, id, CancellationToken.None, "dbo", etat ? EtatsCommande.TypeGeneration : MoteurModelesHtml.TypeGeneration))?.NumeroDocument;
        var fluxV2 = await FluxV2Async(v2, id);
        if (fluxV2 is null || numero is null || await DocumentV2Async(v2, numero) is not { } docV2) { Exiger(false, $"{cas} : RIG_DEV porte le XML et le document"); return; }

        var (avantXml, avantDocument) = EtatsDuJour.GetValueOrDefault(id, ("", ""));
        await SqlAsync(v3, EtatDuGreffe);
        await SqlAsync(v3, avantXml);

        // 1. Le XML entier, à la minute où RIG v2 a rangé le sien.
        var fluxV3 = etat ? EtatsCommande.Flux(e) : await FluxModelesHtml.FluxAsync(v3, e, CancellationToken.None, await DateFluxV2Async(v2, id));
        if (fluxV3 is null) { Exiger(false, $"{cas} : la V3 extrait ses données de sa base"); return; }
        fluxV2.Save(Path.Combine(dossier, $"{modele}-{id}-v2.xml"));
        fluxV3.Save(Path.Combine(dossier, $"{modele}-{id}-v3.xml"));
        var (attendu, lu) = (Arbre(fluxV2), Arbre(fluxV3));
        // Le code du motif de rejet est une clé de la liste depuis EDI-029 : sans le blanc final que RIG v2 range (« 67  ») ; le document imprimé est le même mot à mot.
        foreach (var cle in attendu.Keys.Where(k => k.Contains("[code motif rejet]", StringComparison.Ordinal)).ToList()) attendu[cle] = attendu[cle].TrimEnd();
        var ecarts = attendu.Where(p => !lu.TryGetValue(p.Key, out var v) || v != p.Value).Select(p => $"{p.Key} = « {Court(p.Value)} » (V3 {(lu.TryGetValue(p.Key, out var v) ? $"« {Court(v)} »" : "absent")})")
            .Concat(lu.Where(p => !attendu.ContainsKey(p.Key)).Select(p => $"{p.Key} en trop dans la V3 (« {Court(p.Value)} »)")).ToList();
        Exiger(ecarts.Count == 0, $"{cas} : XML de la V3 = XML de RIG v2, {attendu.Count} étapes, opérations et champs{(ecarts.Count == 0 ? "" : $" -- {ecarts.Count} écart(s) : " + string.Join(" ; ", ecarts.Take(8)))}");

        // 2. Le document, depuis le XML de la V3 et le contexte de la base V3.
        var m = await MoteurModelesHtml.ModeleAsync(v3, modele, CancellationToken.None, MoteurModelesHtml.Origine);
        if (m is not null && etat) m = EtatsCommande.Remplir(m, e.Parametres);
        if (m is null || MoteurModelesHtml.NonRepris(m) is not null) { Exiger(false, $"{cas} : la V3 sait fusionner son modèle"); return; }
        await SqlAsync(v3, avantDocument);
        // Fait par RIG v2 avec la version Word du modèle (MQTT_USE_DOCX, depuis le 28/08/2026) : la V3 aussi, et la mise en page se compare (DocumentsWordLot2.cs).
        var date = await DateDocumentV2Async(v2, numero);
        var docx = m.Souple && await EstVersionWordAsync(v2, numero) ? await ModelesWord.DocumentAsync(v3, e, fluxV3, date, CancellationToken.None) : null;
        var (octetsV3, extension) = docx is not null ? (docx, ".docx") : (MoteurModelesHtml.Fabriquer(m, fluxV3, await MoteurModelesHtml.ContexteAsync(v3, e, date, CancellationToken.None)).Octets, ".doc");
        await File.WriteAllBytesAsync(Path.Combine(dossier, $"{modele}-{id}-v2.doc"), docV2);
        await File.WriteAllBytesAsync(Path.Combine(dossier, $"{modele}-{id}-v3{extension}"), octetsV3);
        // Word, au milieu d'une longue série, compte parfois 2 ou 3 pages (« 1/2 », « 1/3 ») au même document, celui de RIG v2 compris (LOT2_ETAT_END_RSM
        // 4450206, 25/12/2026 ; ouvert seul, 3 pages des deux côtés à chaque fois) : un écart se relit, trois lectures au plus. Un vrai écart y reste.
        string[]? texteV2, texteV3;
        int images, mots, lectures = 0;
        List<string> manquent, deTrop;
        do
        {
            texteV2 = word.Lire(docV2, ".doc");
            images = word.Images;
            texteV3 = word.Lire(octetsV3, extension);
            if (texteV2 is null || texteV3 is null) { Exiger(false, $"{cas} : Word lit les deux documents"); return; }
            (manquent, deTrop, mots) = Ecarts(texteV2.SelectMany(Mots), texteV3.SelectMany(Mots));
        }
        while ((manquent.Count + deTrop.Count > 0 || images != word.Images) && ++lectures < 3);
        Exiger(manquent.Count == 0 && deTrop.Count == 0 && images == word.Images,
            $"{cas} : document de la V3 = document de RIG v2 mot à mot ({mots} mots, {images} images)"
            + (manquent.Count + deTrop.Count == 0 ? "" : $" -- manquent {string.Join(", ", manquent.Take(12))} ; en trop {string.Join(", ", deTrop.Take(12))}")
            + (images == word.Images ? "" : $" -- images : {images} dans RIG v2, {word.Images} dans la V3"));
        if (docx is null) return;
        var page = EcartsDeMiseEnPage(word, docV2, docx, dossier, $"{modele}-{id}");
        Exiger(page.Count == 0, $"{cas} : mise en page de la version Word, pages, tableaux, images et paragraphes à leur place{(page.Count == 0 ? "" : " -- " + string.Join(" ; ", page))}");
        // « Visualiser » rend cette version ; si le greffe a changé le texte du modèle dans « Modèles de courriers », c'est son texte qui sort, pas la version Word.
        async Task<string> NomRendu() => (await MoteurModelesHtml.DocumentAsync(v3, e, date, CancellationToken.None))?.Nom ?? "rien";
        var rendu = await NomRendu();
        await SqlAsync(v3, $"INSERT INTO edi.VersionModele (CodeMaquette, Numero, Corps, Resume, IdCompte) SELECT '{modele}', 2 + ISNULL(MAX(v.Numero), 1), N'<html><body>Texte du greffe</body></html>', N'banc', (SELECT MIN(Id) FROM soc.Compte) FROM edi.VersionModele AS v WHERE v.CodeMaquette = '{modele}'");
        var change = await NomRendu();
        Exiger(rendu.EndsWith(".docx", StringComparison.Ordinal) && change.EndsWith(".doc", StringComparison.Ordinal), $"{cas} : « Visualiser » rend la version Word ({rendu}), et le texte du greffe une fois changé ({change})");
    }

    /// <summary>Le XML d'une édition en « étape #j › opération #i › [ult] » → valeur ; une étape ou une opération y est aussi, même vide.</summary>
    private static Dictionary<string, string> Arbre(XmlDocument flux)
    {
        var arbre = new Dictionary<string, string>(StringComparer.Ordinal) { ["DOCUMENT"] = flux.DocumentElement!.GetAttribute("LIBELLE") };
        void Descendre(XmlNode noeud, string chemin)
        {
            foreach (var enfant in noeud.ChildNodes.OfType<XmlElement>())
            {
                var libelle = enfant.GetAttribute("LIBELLE");
                var cle = enfant.Name == "ULT" ? $"{chemin}[{libelle}]" : $"{chemin}{libelle}";
                var n = 1;
                while (!arbre.TryAdd($"{cle} #{n}", enfant.GetAttribute("VALEUR"))) n++;
                Descendre(enfant, $"{cle} #{n} › ");
            }
        }
        Descendre(flux.DocumentElement!, "");
        return arbre;
    }
}
