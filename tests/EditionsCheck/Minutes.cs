using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Import;
using RigV3Desktop.Pont;

// LES MINUTES REDA FABRIQUEES PAR LA V3 (lot 4 du plan-e9308773, 19/12/2026 ; editions.md « Impression des minutes (REDA) », ecrans.md PROC_IMPLEG).
// L'audience de reference : 29028, du 24/03/2026, ses cinq decisions (449665, 449917, 449920, 449921, 449922), dont RIG v2 a range la minute
// (JGTM) dans GED_RIG le 20/03/2026, puis la meme le 24/03 (octet pour octet). Pour chacune, la V3 prepare la minute depuis SA base
// (MinutesAudience.PreparerAsync : jugement redige, gabarits de soc.GabaritReda, sections d'edition, en-tete de page, DataMatrix) et le Word du
// poste l'assemble (Pont\AssemblageMinuteReda.cs, compile ici par lien). Les deux minutes sont lues par Word et comparees : le corps paragraphe
// par paragraphe et mot a mot, les en-tetes et pieds ligne a ligne, les deux lignes du tableau de tete, les codes des champs dans l'ordre, les
// variables des dix champs d'en-tete et de fin, les deux DataMatrix module par module. Puis les cas limites (refus et leurs jumeaux).
// Le reglage REDA_ENTETE_TEXTE a ete cree dans RIG_DEV le 02/07/2026, APRES ces minutes : la V3 les refait avec les reglages de leur date
// (reglagesAu) ; la regle d'aujourd'hui (le reglage applique) est verifiee a part.
// Les minutes des deux cotes sont ecrites dans %TEMP%\EditionsCheck (minute-<decision>-v2.doc / -v3.doc) pour les regarder.
internal static partial class Programme
{
    private const int AudienceMinutes = 29028;
    private static readonly int[] DecisionsAudienceMinutes = [449665, 449917, 449920, 449921, 449922];
    /// <summary>La minute dont RIG v2 n'a jamais produit le document (demandee le 25/05/2026, decision 448842) : « Visualiser » la fait fabriquer.</summary>
    private const int MinuteNonProduite = 4432476;

    /// <summary>Les dix champs des gabarits d'en-tete et de fin (DOCVARIABLE), compares un a un.</summary>
    private static readonly string[] ChampsMinute =
    [
        "$VilleGreffe", "$DateEntete", "$NomDecision", "$DateEnteteEnLettres",
        "$MentionPresident", "$MentionGreffier", "$Signataire1", "$TexteMentionPresident", "$Signataire2", "$TexteMentionGreffier",
    ];

    private static async Task MinutesAsync(SqlConnection v3, SqlConnection v2, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine($"=== Minutes REDA (JGTM) : l'audience {AudienceMinutes} du 24/03/2026, la V3 face à RIG v2");
        var ct = CancellationToken.None;

        // 1. Les gabarits de la base V3 (reprise SOC-064) : en-tete et fin de la minute, chacun egal octet pour octet a son fichier d'origine.
        await using (var cmd = new SqlCommand("""
            SELECT Partie, Version, Empreinte, CONVERT(char(32), HASHBYTES('MD5', Fichier), 2), Origine FROM soc.GabaritReda
            WHERE TypeEdition = 'Minute' ORDER BY Partie, Version
            """, v3))
        {
            var lignes = new List<string>();
            try
            {
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var ok = r.GetString(2).Equals(r.GetString(3).Trim(), StringComparison.OrdinalIgnoreCase);
                    lignes.Add($"{r.GetString(0)} v{r.GetInt32(1)}");
                    Exiger(ok, $"gabarit {r.GetString(0)} de la minute (v{r.GetInt32(1)}, {r.GetString(4)}) : empreinte MD5 en base = empreinte notée à la reprise ({r.GetString(2)})");
                }
            }
            catch (SqlException e) when (e.Number == 208) { }
            Exiger(lignes.SequenceEqual(["Entete v1", "Fin v1"]), $"la base V3 porte une version de l'en-tête et une de la fin de la minute ({string.Join(", ", lignes)}) : une reprise rejouée n'en ajoute pas");
        }

        // 2. Les sections d'edition de RIG v2 : chacune a sa refonte dans la V3.
        await ComparerSectionsAsync(v2);

        // 3. L'audience : ses decisions a jugement redige, puis chaque minute.
        var decisions = await MinutesAudience.DecisionsAudienceAsync(v3, AudienceMinutes, ct);
        Exiger(decisions.SequenceEqual(DecisionsAudienceMinutes),
            $"audience {AudienceMinutes} : la base V3 porte ses {DecisionsAudienceMinutes.Length} décisions à jugement rédigé ({string.Join(", ", decisions)}) -- sinon compléter la copie de dev (Outils\\Repetition\\DonneesDev.cs, MinutesDeReference)");
        PaquetMinuteReda? reference = null;
        foreach (var dj in DecisionsAudienceMinutes)
        {
            var p = await MinuteAsync(v3, v2, dj, sortie);
            if (dj == 449921) reference = p;
        }

        // 4. Les cas limites, sur la minute de la decision 449921.
        if (reference is not null) await CasLimitesMinuteAsync(v3, reference, sortie);
        await MinuteNonProduiteAsync(v3, sortie);

        // 5. L'impression legale (PROC_IMPLEG) : la demande de minute que la V3 pose, face a celles que RIG v2 a gardees.
        await MinutesImpressionLegaleAsync(v3, v2);

        // 6. « Publicités en attente » (PROC_EPENATTENTE, sa case « impression légale ») : la minute que la V3 pose, face a celles de RIG v2.
        await MinutesPublicitesEnAttenteAsync(v3, v2);
        await AnnexesRedaAsync(v2);
        // 7. « Rédaction d'une décision » (PROC_REDA) : des minutes tirees au sort (MinutesRedaction.cs).
        await MinutesRedactionAsync(v3, v2, sortie);
    }

    /// <summary>Les minutes que RIG v2 a posees par « Publicités en attente » pour les decisions de l'audience du 24/03/2026 (decision -> edition de
    /// RIG_DEV ; mesure du 20/12/2026 : JGTM de ces decisions sur une demande EPENATTENTE, une par instance).</summary>
    private static readonly (int Decision, int Edition)[] MinutesPublicitesEnAttente =
        [(449922, 4431085), (449665, 4431219), (449917, 4431259), (449920, 4431329), (449921, 4431442)];

    /// <summary>
    /// LES MINUTES DE « PUBLICITÉS EN ATTENTE » (PROC_EPENATTENTE ; conv-2904, refus du controle final : la minute de reference 4431442 vient de cet
    /// ecran, pas de l'impression legale). RIG v2 y pose la minute de chaque publicite cochee « Impleg » par le MEME code que l'impression legale
    /// (OPE_LIST_EVE_PRO_EN_ATTENTE.cs:1458-1505, TraiterImpression(ImpressionLegaleEnMasse) -> DocumentREDA._TraiterImpressionLégale) ; la V3 la
    /// pose par MinutesAudience.DemandeMinuteAsync (EcrivainPublicitesEnAttente). Reference : les minutes JGTM de RIG_DEV posees sur une demande
    /// EPENATTENTE pour les decisions de l'audience du 24/03/2026, comparees colonne a colonne ; les reglages de RIG_DEV qui decident de les
    /// imprimer et de les garder sont affiches (DocumentREDA.cs:1879-1889, TableauEditionLot2Parametre.cs:363-367).
    /// </summary>
    private static async Task MinutesPublicitesEnAttenteAsync(SqlConnection v3, SqlConnection v2)
    {
        var ct = CancellationToken.None;
        await using (var cmd = new SqlCommand("""
            SELECT RTRIM(PARAM_CODE), RTRIM(PARAM_VALEUR) FROM dbo.PARAMETRAGE
            WHERE PARAM_CODE IN ('REDA_MINUTE_IMPLEG', 'REDA_VALIDATION_GREFFE_IMPRESSION_MINUTE', 'REDA_VALIDATION_GREFFE_IMPRESSION_LEGALE', 'REDA_NUMERISATION')
            """, v2))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) Console.WriteLine($"       (RIG_DEV : {r.GetString(0)} = « {(r.IsDBNull(1) ? "" : r.GetString(1))} »)");
        var references = new List<(int Edition, string Demande, int Decision, Dictionary<string, string> Colonnes)>();
        await using (var cmd = new SqlCommand($"""
            SELECT e.DMNED_ID_DMNED, d.DMND_NUM_DEMANDE, d.DMND_CODE_PROSS, CAST(LTRIM(RTRIM(e.DMNED_VALEUR_ID_SOURCE)) AS int) AS Decision,
                   {string.Join(", ", ColonnesMinuteComparees.Select(c => "e." + c))}, e.DMNED_TYPE_PAPIER, e.DMNED_CODE_CFECP, e.DMNED_AFF_AVANT_IMPRESSION,
                   e.DMNED_ENVOI_PAR_MAIL, e.DMNED_ENVOI_AU_COFFRE
            FROM dbo.DEMANDE_EDITION AS e JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
            WHERE e.DMNED_ID_DMNED IN ({string.Join(", ", MinutesPublicitesEnAttente.Select(m => m.Edition))})
            ORDER BY e.DMNED_ID_DMNED
            """, v2))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var colonnes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 4; i < r.FieldCount; i++) colonnes[r.GetName(i)] = Valeur(r.IsDBNull(i) ? null : r.GetValue(i));
                var (edition, decision) = (r.GetInt32(0), r.GetInt32(3));
                Exiger(r.GetString(2).Trim() == "EPENATTENTE" && MinutesPublicitesEnAttente.Contains((decision, edition)),
                    $"RIG_DEV : la minute {edition} (décision {decision}) est sur la demande {r.GetString(1).Trim()} du processus « {r.GetString(2).Trim()} » (Publicités en attente)");
                references.Add((edition, r.GetString(1).Trim(), decision, colonnes));
            }
        Exiger(references.Count == MinutesPublicitesEnAttente.Length && references.Any(x => x.Edition == 4431442),
            $"RIG_DEV porte les minutes posées par « Publicités en attente » pour l'audience du 24/03/2026, dont 4431442 ({string.Join(", ", references.Select(x => $"{x.Edition} sur {x.Demande}"))})");
        foreach (var (edition, demande, dj, v2Colonnes) in references)
        {
            var prefixe = $"publicités en attente, minute de la décision {dj} (RIG v2 : édition {edition} de {demande})";
            Console.WriteLine($"       ({prefixe} : impression « {v2Colonnes["DMNED_IMPRESSION"]} », aperçu « {v2Colonnes["DMNED_AFF_AVANT_IMPRESSION"]} », courriel « {v2Colonnes["DMNED_ENVOI_PAR_MAIL"]} », coffre « {v2Colonnes["DMNED_ENVOI_AU_COFFRE"]} », nature Tribunal digital « {v2Colonnes["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"]} »)");
            var v3Minute = await MinutesAudience.DemandeMinuteAsync(v3, null, dj, ct);
            // « Publicités en attente » la garde toujours, imprimée ou non (EditionsLegalesV2.PoserAsync, avecEvenements ; banc EcransGeneresBaseCheck, PROC_EPENATTENTE).
            foreach (var colonne in ColonnesMinuteComparees)
            {
                var attendu = v2Colonnes[colonne];
                var obtenu = Valeur(v3Minute.Colonnes.GetValueOrDefault(RigV3.Serveur.Import.Editions.ColonnesDeLEdition()[colonne["DMNED_".Length..]]!));
                Exiger(attendu == obtenu, $"{prefixe} : {colonne} = « {attendu} » (V3 : « {obtenu} »)");
            }
        }
    }

    /// <summary>Les minutes que RIG v2 a gardees a l'impression legale D2623800018 du 26/08/2026 (decision -> edition de RIG_DEV).</summary>
    private static readonly (int Decision, int Edition)[] MinutesImpressionLegale = [(447081, 4435282), (447085, 4435283)];

    /// <summary>Les colonnes que RIG v2 ecrit a la creation de la minute (CreerDemandeEditionDecision) et que son tableau des editions ne change pas.
    /// Hors comparaison, nommees : DMNED_TYPE_PAPIER (NORMAL sur 3 054 des 3 057 minutes d'impression legale de RIG_DEV depuis 2025, quand
    /// REDA_TYPE_PAPIER_MINUTE vaut SECURISE) et DMNED_CODE_CFECP (vide sur les 8 149 minutes depuis 2025, quand le type de decision en porte un) :
    /// RIG v2 les ecrit a la creation (DocumentREDA.cs:2140-2172), puis ils changent avant l'enregistrement, a un endroit non localise.</summary>
    private static readonly string[] ColonnesMinuteComparees =
    [
        "DMNED_TYPE_DOCUMENT", "DMNED_LIBELLE_DOCUMENT", "DMNED_LES_NUMEROS", "DMNED_CODE_ENTITE_SOURCE", "DMNED_VALEUR_ID_SOURCE", "DMNED_IMPRESSION",
        "DMNED_RECTO_VERSO", "DMNED_READ_ONLY", "DMNED_TYPE_GENERATION", "DMNED_TRIBUNAL_DIGITAL_NATURE_DOC",
        "DMNED_NOMBRE_EXEMPLAIRE", "DMNED_AGRAFAGE", "DMNED_GROUPAGE_AUTOMATIQUE",
    ];

    /// <summary>
    /// « Imprimer la sélection » de l'impression legale pose la demande de minute de chaque decision (EcrivainImpressionLegale, par
    /// MinutesAudience.DemandeMinuteAsync, lue ici sans ecrire). Reference des colonnes : les deux minutes de D2623800018, l'essai d'un developpeur le
    /// 26/08/2026. Aucune des 111 impressions legales du greffe depuis 2025 n'a garde sa minute non imprimee (REDA_MINUTE_IMPLEG = 0), nature Tribunal
    /// digital ou non : la V3 non plus (lot 25 du plan-9ec7f16d, Outils\Repetition\RejouerImpressionLegale.cs).
    /// </summary>
    private static async Task MinutesImpressionLegaleAsync(SqlConnection v3, SqlConnection v2)
    {
        var ct = CancellationToken.None;
        foreach (var (dj, edition) in MinutesImpressionLegale)
        {
            var prefixe = $"impression légale, minute de la décision {dj} (RIG v2 : édition {edition} de D2623800018)";
            var v2Colonnes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            await using (var cmd = new SqlCommand($"SELECT {string.Join(", ", ColonnesMinuteComparees)}, DMNED_TYPE_PAPIER, DMNED_CODE_CFECP FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @e", v2))
            {
                cmd.Parameters.AddWithValue("@e", edition);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                    for (var i = 0; i < r.FieldCount; i++) v2Colonnes[r.GetName(i)] = Valeur(r.IsDBNull(i) ? null : r.GetValue(i));
            }
            if (v2Colonnes.Count == 0) { Exiger(false, $"{prefixe} : RIG_DEV porte l'édition"); continue; }
            var v3Minute = await MinutesAudience.DemandeMinuteAsync(v3, null, dj, ct);
            Exiger(!v3Minute.Garder && !v3Minute.Imprimer, $"{prefixe} : non imprimée, donc pas gardée au tableau des éditions, nature Tribunal digital comprise (REDA_MINUTE_IMPLEG = 0)");
            foreach (var colonne in ColonnesMinuteComparees)
            {
                var attendu = v2Colonnes[colonne];
                var obtenu = Valeur(v3Minute.Colonnes.GetValueOrDefault(RigV3.Serveur.Import.Editions.ColonnesDeLEdition()[colonne["DMNED_".Length..]]!));
                Exiger(attendu == obtenu, $"{prefixe} : {colonne} = « {attendu} » (V3 : « {obtenu} »)");
            }
            foreach (var colonne in new[] { "DMNED_TYPE_PAPIER", "DMNED_CODE_CFECP" })
                Console.WriteLine($"       (non comparé : {colonne}, RIG v2 « {v2Colonnes[colonne]} », V3 « {Valeur(v3Minute.Colonnes.GetValueOrDefault(RigV3.Serveur.Import.Editions.ColonnesDeLEdition()[colonne["DMNED_".Length..]]!))} » écrit à la création par RIG v2)");
        }

        // Jumeau : 448842 (type REF.PROJET, sans nature Tribunal digital) -- la minute non imprimee n'est pas gardee.
        await using (var cmd = new SqlCommand("""
            SELECT td.NaturePieceTribunalDigital FROM pcol.Decision AS dj
            JOIN pcol.TypeDecision AS td ON td.Code = dj.TypeDecision WHERE dj.Id = 448842
            """, v3))
        {
            var nature = await cmd.ExecuteScalarAsync(ct);
            var sans = await MinutesAudience.DemandeMinuteAsync(v3, null, 448842, ct);
            Exiger(nature is null or DBNull && !sans.Garder && !sans.Imprimer,
                $"impression légale, jumeau : la décision 448842 (type sans nature Tribunal digital : « {Valeur(nature)} ») n'a pas de minute gardée (REDA_MINUTE_IMPLEG = 0)");
        }
    }

    /// <summary>Une valeur de colonne en texte comparable (booleen « 1 »/« 0 », texte sans blancs de fin, nul vide).</summary>
    private static string Valeur(object? v) => v switch
    {
        null or DBNull => "",
        bool b => b ? "1" : "0",
        string s => s.Trim(),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    /// <summary>La minute d'une decision : V3 et RIG v2 lues par Word, comparees.</summary>
    private static async Task<PaquetMinuteReda?> MinuteAsync(SqlConnection v3, SqlConnection v2, int dj, string sortie, string type = MinutesAudience.TypeDocument)
    {
        var prefixe = $"{MinutesAudience.Gabarits[type].ToLowerInvariant()} de la décision {dj}";
        string? numero = null;
        DateTime archivee = default;
        int edition = 0;
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) de.DMNED_ID_DMNED, de.DMNED_NUM_DOCUMENT_EDITION, g.GDRG_DATE_ARCHIVAGE FROM dbo.DEMANDE_EDITION AS de
            JOIN dbo.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = de.DMNED_NUM_DOCUMENT_EDITION
            WHERE de.DMNED_TYPE_DOCUMENT = @type AND de.DMNED_VALEUR_ID_SOURCE = @dj AND (@type = 'JGTM' OR g.GDRG_NOM_FICHIER LIKE '%.doc' AND DATALENGTH(g.GDRG_FICHIER) > 0) ORDER BY de.DMNED_ID_DMNED DESC
            """, v2))
        {
            cmd.Parameters.AddWithValue("@type", type);
            cmd.Parameters.AddWithValue("@dj", dj.ToString(CultureInfo.InvariantCulture));
            await using var r = await cmd.ExecuteReaderAsync();
            if (await r.ReadAsync()) { edition = r.GetInt32(0); numero = r.GetString(1); archivee = r.GetDateTime(2); }
        }
        if (numero is null || await DocumentV2Async(v2, numero) is not { } docV2) { Exiger(false, $"{prefixe} : RIG_DEV porte son document {type} dans GED_RIG"); return null; }
        prefixe += $" (édition {edition} de RIG v2, rangée le {archivee:dd/MM/yyyy})";

        var preparation = await MinutesAudience.PreparerAsync(v3, dj, CancellationToken.None, reglagesAu: archivee, gabarit: MinutesAudience.Gabarits[type]);
        Exiger(preparation.Paquet is not null, $"{prefixe} : la V3 la prépare depuis sa base ({preparation.Motif ?? "jugement, gabarits, sections, en-tête"})");
        if (preparation.Paquet is not { } paquet) return null;
        byte[] minute;
        try { minute = await AssemblageMinuteReda.AssemblerAsync(paquet); }
        catch (RefusMinuteReda e) { Exiger(false, $"{prefixe} : le Word du poste l'assemble ({e.Message})"); return null; }
        var fichierV3 = Path.Combine(sortie, $"{(type == MinutesAudience.TypeDocument ? "minute" : type)}-{dj}-v3.doc");
        var fichierV2 = Path.Combine(sortie, $"{(type == MinutesAudience.TypeDocument ? "minute" : type)}-{dj}-v2.doc");
        await File.WriteAllBytesAsync(fichierV3, minute);
        await File.WriteAllBytesAsync(fichierV2, docV2);

        // D'abord le texte brut, avant toute transformation : un retour de paragraphe vide de plus ne se voit pas plus loin.
        var brut2 = LireBrut(fichierV2);
        var brut3 = LireBrut(fichierV3);
        ComparerBrut(prefixe, "RIG v2", brut2, "V3", brut3, entetes: true);

        var lu2 = LireWord(fichierV2, avecImages: true);
        var lu3 = LireWord(fichierV3, avecImages: true);
        var m2 = LireMinute(fichierV2);
        var m3 = LireMinute(fichierV3);
        if (lu2 is null || lu3 is null || m2 is null || m3 is null) { Exiger(false, $"{prefixe} : le Word du poste lit les deux minutes"); return paquet; }

        // Le corps : les memes paragraphes, dans le meme ordre ; puis les memes mots.
        var ecart = PremierEcart(lu2.Corps, lu3.Corps);
        Exiger(ecart is null, $"{prefixe} : corps, les mêmes {lu2.Corps.Count} paragraphes dans le même ordre (V3 : {lu3.Corps.Count}){ecart}");
        ComparerMots(prefixe + ", corps", lu2.Corps.SelectMany(Mots), lu3.Corps.SelectMany(Mots));
        // L'en-tete de page : son texte et ses champs par leur code (« PAGE ») -- le numero affiche est un resultat que Word recalcule a
        // l'impression (des minutes de RIG v2 de la meme audience le gardent a 0, d'autres a 1).
        Exiger(m2.Marges.SequenceEqual(m3.Marges), $"{prefixe} : en-tête et pied de page, mêmes lignes, champs compris (V2 : {string.Join(" | ", m2.Marges)} ; V3 : {string.Join(" | ", m3.Marges)})");
        Exiger(m2.Tete.SequenceEqual(m3.Tete), $"{prefixe} : les deux lignes du tableau de tête (V2 : {string.Join(" / ", m2.Tete)} ; V3 : {string.Join(" / ", m3.Tete)})");
        var ecartChamps = PremierEcart(m2.Champs, m3.Champs);
        Exiger(ecartChamps is null, $"{prefixe} : les mêmes {m2.Champs.Count} champs Word dans le même ordre, codes compris (V3 : {m3.Champs.Count}){ecartChamps}");
        foreach (var champ in ChampsMinute)
        {
            var a = m2.Variables.GetValueOrDefault(champ.ToUpperInvariant());
            var b = m3.Variables.GetValueOrDefault(champ.ToUpperInvariant());
            Exiger(a == b, $"{prefixe} : champ {champ} = « {a ?? "(non posé)"} » dans les deux (V3 : « {b ?? "(non posé)"} »)");
        }
        // Les DataMatrix « JUDO<decision> » et « END/<decision> » : la grille de la V3 retrouvee, module par module, dans les images des deux minutes ; les autres types n'en portent pas.
        foreach (var texte in type != MinutesAudience.TypeDocument ? [] : new[] { $"JUDO{dj}", $"END/{dj}" })
        {
            var grille = DataMatrix.Grille(texte);
            Exiger(lu2.Images.Any(i => MemeGrille(i, grille)) && lu3.Images.Any(i => MemeGrille(i, grille)),
                $"{prefixe} : DataMatrix « {texte} » ({grille.GetLength(0)} x {grille.GetLength(0)} modules) identique module par module dans les deux minutes ({lu2.Images.Count} image(s) V2, {lu3.Images.Count} V3)");
        }
        Exiger(m2.Formes == m3.Formes, $"{prefixe} : autant d'images flottantes ({m2.Formes} V2, {m3.Formes} V3)");
        return paquet;
    }

    /// <summary>Chaque section d'edition de RIG_DEV (SECTION_MAQUETTE, niveau de fusion 2) a sa refonte dans la V3. Que la requete du greffe soit
    /// celle dont la refonte part se controle a la fabrication (MinutesAudience.PreparerAsync compare les empreintes et refuse sinon).</summary>
    private static async Task ComparerSectionsAsync(SqlConnection v2)
    {
        var sections = new List<string>();
        await using (var cmd = new SqlCommand("SELECT SCTMQ_CODE_SECTION_MAQUETTE FROM dbo.SECTION_MAQUETTE WHERE SCTMQ_NIVEAU_FUSION = 2 ORDER BY 1", v2))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) sections.Add(r.GetString(0).Trim());
        Exiger(sections.Count > 0 && sections.All(s => MinutesAudience.SectionsRefaites.Contains(s, StringComparer.OrdinalIgnoreCase)),
            $"les {sections.Count} sections d'édition de RIG_DEV sont refaites par la V3 ({string.Join(", ", sections)})");
    }

    /// <summary>Les premiers paragraphes qui different, ou null.</summary>
    private static string? PremierEcart(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        for (var i = 0; i < Math.Max(a.Count, b.Count); i++)
        {
            var x = i < a.Count ? a[i] : "(rien)";
            var y = i < b.Count ? b[i] : "(rien)";
            if (x != y) return $" -- 1er écart au n° {i + 1} : V2 « {CourtMinute(x)} », V3 « {CourtMinute(y)} »";
        }
        return null;
    }

    private static string CourtMinute(string s) => s.Length > 120 ? s[..120] + "…" : s;

    // ------------------------------------------------------------------------------------------------------------- CAS LIMITES

    private static async Task CasLimitesMinuteAsync(SqlConnection v3, PaquetMinuteReda paquet, string sortie)
    {
        Console.WriteLine();
        Console.WriteLine("=== Minutes REDA : cas limites (décision 449921)");

        // Cas 2 : aucun gabarit pour un type d'edition -> refus nomme, aucun document ; jumeau : la minute a les siens.
        string? motif = null;
        var absent = await GabaritsReda.LireAsync(v3, "TypeSansGabarit", CancellationToken.None, m => motif = m);
        Exiger(absent is null && motif is not null && motif.Contains("Gabarit REDA absent", StringComparison.Ordinal),
            $"cas 2, gabarits absents : refus sans document, motif « {motif} »");
        var minute = await GabaritsReda.LireAsync(v3, "Minute", CancellationToken.None);
        Exiger(minute is not null, $"cas 2, jumeau : la minute a ses deux gabarits ({minute?.Origine})");

        // Cas 9 : un tableau de tete deforme (3 lignes) -> refus avec le message de RIG v2, aucun document ; le jumeau est la minute nominale.
        var deforme = Path.Combine(sortie, "jugement-449921-tableau-deforme.doc");
        await File.WriteAllBytesAsync(deforme, paquet.Jugement);
        if (!AjouterLigneTableauTete(deforme)) Exiger(false, "cas 9 : Word ajoute une ligne au tableau de tête d'une copie du jugement");
        else
        {
            string? refus = null;
            byte[]? produit = null;
            try { produit = await AssemblageMinuteReda.AssemblerAsync(paquet with { Jugement = await File.ReadAllBytesAsync(deforme) }); }
            catch (RefusMinuteReda e) { refus = e.Message; }
            Exiger(produit is null && refus is not null && refus.Contains("Une mauvaise manipulation a modifié le tableau en entête de votre décision.", StringComparison.Ordinal),
                $"cas 9, tableau de tête de 3 lignes : refus sans document, message de RIG v2 ({refus?.Split(Environment.NewLine).Skip(2).FirstOrDefault()})");
        }

        // Cas 11 et 12 : une section sans ligne est videe (ANNOTATION, COPIE_EXECUTOIRE des minutes de reference, comparees plus haut a RIG v2) ;
        // deux lignes : le bloc est repete, chaque copie avec sa ligne, dans l'ordre.
        var deux = paquet.Sections.Select(s => s.Code == "ANNOTATION"
            ? s with { Lignes = [LigneSection("$DateAnnotation", "* ANNOTATION DU 01/04/2026", "$LibelleAnnotation", "Première annotation du banc"),
                                 LigneSection("$DateAnnotation", "* ANNOTATION DU 02/04/2026", "$LibelleAnnotation", "Seconde annotation du banc")] }
            : s).ToList();
        var fichier12 = Path.Combine(sortie, "minute-449921-deux-annotations-v3.doc");
        await File.WriteAllBytesAsync(fichier12, await AssemblageMinuteReda.AssemblerAsync(paquet with { Sections = deux }));
        var lu12 = LireWord(fichier12, avecImages: false);
        var m12 = LireMinute(fichier12);
        var corps12 = string.Join(" ¶ ", lu12?.Corps ?? []);
        var i1 = corps12.IndexOf("* ANNOTATION DU 01/04/2026", StringComparison.Ordinal);
        var i2 = corps12.IndexOf("* ANNOTATION DU 02/04/2026", StringComparison.Ordinal);
        var annotations = m12?.Champs.Count(c => c.Contains("$DateAnnotation", StringComparison.OrdinalIgnoreCase)) ?? 0;
        Exiger(i1 >= 0 && i2 > i1 && corps12.Contains("Première annotation du banc", StringComparison.Ordinal) && corps12.Contains("Seconde annotation du banc", StringComparison.Ordinal) && annotations == 2,
            $"cas 12, deux annotations : le bloc ANNOTATION répété, chaque copie avec sa ligne, dans l'ordre ({annotations} champ(s) $DateAnnotation : "
            + string.Join(" / ", (lu12?.Corps ?? []).Where(p => p.Contains("annotation", StringComparison.OrdinalIgnoreCase)).Select(Court)) + ")");
        var m11 = LireMinute(Path.Combine(sortie, "minute-449921-v3.doc"));
        Exiger(m11 is not null && !m11.Champs.Any(c => c.Contains("$DateAnnotation", StringComparison.OrdinalIgnoreCase) || c.Contains("$TexteCopieExecutoire", StringComparison.OrdinalIgnoreCase))
                               && m11.Champs.Contains("<SECTION ANNOTATION>") && m11.Champs.Contains("</SECTION ANNOTATION>"),
            "cas 11, aucune annotation ni copie exécutoire : le contenu des deux sections est retiré, leurs balises restent (comme dans la minute de RIG v2)");

        // Cas 16 : la meme minute fabriquee deux fois donne le meme texte ; la base n'a pas bouge (aucun gabarit en double, verifie plus haut).
        var fichier16 = Path.Combine(sortie, "minute-449921-bis-v3.doc");
        await File.WriteAllBytesAsync(fichier16, await AssemblageMinuteReda.AssemblerAsync(paquet));
        var a = LireWord(Path.Combine(sortie, "minute-449921-v3.doc"), avecImages: false);
        var b = LireWord(fichier16, avecImages: false);
        var ma = LireMinute(Path.Combine(sortie, "minute-449921-v3.doc"));
        var mb = LireMinute(fichier16);
        Exiger(a is not null && b is not null && ma is not null && mb is not null && a.Corps.SequenceEqual(b.Corps) && ma.Marges.SequenceEqual(mb.Marges)
               && ma.Champs.SequenceEqual(mb.Champs),
            $"cas 16, réimpression : deux fabrications de la même minute donnent le même texte, les mêmes en-têtes et les mêmes champs ({a?.Corps.Count} paragraphes"
            + (a is not null && b is not null ? PremierEcart(a.Corps, b.Corps) : "") + (ma is not null && mb is not null ? PremierEcart(ma.Marges, mb.Marges) : "") + ")");
        ComparerBrut("cas 16, réimpression", "1re fabrication", LireBrut(Path.Combine(sortie, "minute-449921-v3.doc")), "2e", LireBrut(fichier16), entetes: true);

        await BaliseSansFermetureAsync(paquet, sortie, ma);
        SectionQueWordNeVidePas();
        RetoursDeParagrapheSectionVidee();

        // La regle d'aujourd'hui : le reglage REDA_ENTETE_TEXTE (« NUM_ROLE - NUM_MINUTE / %PAGE% » dans la base) est applique.
        var aujourdhui = await MinutesAudience.PreparerAsync(v3, 449921, CancellationToken.None);
        Exiger(aujourdhui.Paquet?.TexteEntetePage == "2025F02520 - 2608300051 / %PAGE%" && paquet.TexteEntetePage == "2025F02520 - 2608300051/%PAGE%",
            $"en-tête de page : le réglage REDA_ENTETE_TEXTE s'applique aujourd'hui (« {aujourdhui.Paquet?.TexteEntetePage} »), le défaut de RIG v2 avant sa création le 02/07/2026 (« {paquet.TexteEntetePage} »)");
        // Le meme reglage, assemble : face a la minute de RIG v2 (faite avant lui), le corps brut est le meme et l'en-tete ne differe que des deux
        // espaces autour du « / » -- l'ecart de la regle d'aujourd'hui, compare a part de l'en-tete de mars (verifie egal plus haut).
        if (aujourdhui.Paquet is { } regleDuJour)
        {
            var fichierJour = Path.Combine(sortie, "minute-449921-reglage-du-jour-v3.doc");
            await File.WriteAllBytesAsync(fichierJour, await AssemblageMinuteReda.AssemblerAsync(regleDuJour));
            var v2Brut = LireBrut(Path.Combine(sortie, "minute-449921-v2.doc"));
            var jour = LireBrut(fichierJour);
            ComparerBrut("en-tête du 02/07, minute 449921", "RIG v2", v2Brut, "V3 au réglage du jour", jour, entetes: false);
            var e2 = string.Join("|", v2Brut?.Marges ?? []);
            var e3 = string.Join("|", jour?.Marges ?? []);
            var ajouts = EcartsCaracteres(e2, e3);
            Exiger(v2Brut is not null && jour is not null && ajouts.Count == 2 && ajouts.All(x => x.Code == ' ')
                   && e3.Remove(ajouts[1].Position, 1).Remove(ajouts[0].Position, 1) == e2 && e3[ajouts[0].Position + 1] == '/' && e3[ajouts[1].Position - 1] == '/',
                $"en-tête du 02/07, minute 449921 : seul écart à RIG v2, deux espaces autour du « / » ({e2.Length} / {e3.Length} caractères, "
                + $"ajouts aux positions {string.Join(", ", ajouts.Select(x => $"{x.Position} (code {(int)x.Code})"))})");
        }
        Exiger(MinutesAudience.DateEnLettres("21/11/2071") == "vingt et un novembre deux mille soixante et onze"
               && MinutesAudience.DateEnLettres("01/05/1980") == "premier mai mille neuf cent quatre-vingts"
               && MinutesAudience.DateEnLettres("80/08/2026") == "indéfini août deux mille vingt-six",
            "dbo.DateEnLettres refaite : mêmes résultats que RIG_DEV sur 21/11/2071, 01/05/1980 et un jour hors bornes (80/08/2026)");
    }

    private static IReadOnlyDictionary<string, string> LigneSection(string k1, string v1, string k2, string v2)
        => new Dictionary<string, string> { [k1] = v1, [k2] = v2 };

    /// <summary>Cas 21 : une balise ouvrante sans fermeture. RIG v2 en fait une section qui englobe tout ce qui la suit (SectionREDA.cs:62-79) : les
    /// sections suivantes gardent leur vraie englobante et leurs valeurs. Il echoue s'il faut la repeter ou la vider (son champ de fin est nul) :
    /// la V3 refuse alors la minute en nommant la section.</summary>
    private static async Task BaliseSansFermetureAsync(PaquetMinuteReda paquet, string sortie, MinuteLue? nominale)
    {
        AssemblageMinuteReda.Noeud[] attendu = [new("ORPHELINE", 1, 0, -1), new("A", 2, 3, 0), new("B", 5, 8, 0), new("C", 6, 7, 2)];
        var arbre = AssemblageMinuteReda.Arbre([(1, "ORPHELINE", true), (2, "A", true), (3, "A", false), (5, "B", true), (6, "C", true), (7, "C", false), (8, "B", false)]);
        Exiger(arbre.SequenceEqual(attendu),
            $"cas 21, arbre des sections : l'ouvrante sans fermeture reste une section qui englobe la suite, chacune désigne sa vraie englobante ({string.Join(" ; ", arbre)})");
        AssemblageMinuteReda.Noeud[] attenduFermantes = [new("A", 2, 5, -1), new("B", 3, 4, 0)];
        var fermantes = AssemblageMinuteReda.Arbre([(1, "Z", false), (2, "A", true), (3, "B", true), (4, "A", false), (5, "Y", false)]);
        Exiger(fermantes.SequenceEqual(attenduFermantes),
            $"cas 21, fermantes : une fermante ferme la section courante quel que soit son nom, hors de toute section elle est ignorée, comme RIG v2 ({string.Join(" ; ", fermantes)})");

        // Accepte : une section inconnue des sections d'edition, ni repetee ni videe ; la minute garde les valeurs de la minute nominale.
        var (refus, minute) = await AssemblerAvecOrphelineAsync(paquet, sortie, "ORPHELINE", paquet.Sections);
        var ecarts = ChampsMinute.Where(c => minute?.Variables.GetValueOrDefault(c.ToUpperInvariant()) != nominale?.Variables.GetValueOrDefault(c.ToUpperInvariant())).ToList();
        Exiger(refus is null && minute is not null && nominale is not null && ecarts.Count == 0 && minute.Champs.Contains("<SECTION ORPHELINE>"),
            $"cas 21, « <SECTION ORPHELINE> » sans fermeture devant les sections du jugement : la minute s'assemble, ses dix champs ont les valeurs de la minute nominale ("
            + (refus ?? (ecarts.Count == 0 ? "aucun écart" : "écarts : " + string.Join(", ", ecarts))) + ")");

        // Refuses : la meme balise sur une section a vider (ANNOTATION sans ligne), puis a repeter (deux lignes).
        (refus, minute) = await AssemblerAvecOrphelineAsync(paquet, sortie, "ANNOTATION", paquet.Sections);
        Exiger(minute is null && refus == AssemblageMinuteReda.SectionSansFin("ANNOTATION", "vidée"),
            $"cas 21, « <SECTION ANNOTATION> » sans fermeture et sans ligne : refus sans document, motif « {refus} »");
        var deux = paquet.Sections.Select(s => s.Code == "ANNOTATION"
            ? s with { Lignes = [LigneSection("$DateAnnotation", "* ANNOTATION DU 01/04/2026", "$LibelleAnnotation", "Première"),
                                 LigneSection("$DateAnnotation", "* ANNOTATION DU 02/04/2026", "$LibelleAnnotation", "Seconde")] }
            : s).ToList();
        (refus, minute) = await AssemblerAvecOrphelineAsync(paquet, sortie, "ANNOTATION", deux);
        Exiger(minute is null && refus == AssemblageMinuteReda.SectionSansFin("ANNOTATION", "répétée une fois par ligne"),
            $"cas 21, « <SECTION ANNOTATION> » sans fermeture et deux lignes : refus sans document, motif « {refus} »");
    }

    /// <summary>La minute assemblee depuis une copie du jugement ou « &lt;SECTION <paramref name="code"/>&gt; », sans fermeture, precede la 1re balise
    /// de section : le refus, ou la minute lue par Word.</summary>
    private static async Task<(string? Refus, MinuteLue? Minute)> AssemblerAvecOrphelineAsync(PaquetMinuteReda paquet, string sortie, string code,
                                                                                                 IReadOnlyList<SectionMinuteReda> sections)
    {
        var jugement = Path.Combine(sortie, $"jugement-449921-{code}-sans-fermeture.doc");
        await File.WriteAllBytesAsync(jugement, paquet.Jugement);
        var posee = false;
        AvecWord(word =>
        {
            dynamic d = word.Documents.Open(jugement, false, false, false);
            int n = d.Fields.Count;
            for (var i = 1; i <= n && !posee; i++)
            {
                dynamic f = d.Fields[i];
                if (!((string)f.Code.Text).Trim().StartsWith("<SECTION", StringComparison.OrdinalIgnoreCase)) continue;
                int debut = (int)f.Code.Start - 1;                      // le caractere qui ouvre le champ
                d.Fields.Add(d.Range(debut, debut), -1, $"<SECTION {code}>", false);
                posee = true;
            }
            if (posee) d.Save();
            d.Close(0);
        });
        if (!posee) return ($"Word n'a pas posé « <SECTION {code}> » dans une copie du jugement", null);
        var fichier = Path.Combine(sortie, $"minute-449921-{code}-sans-fermeture-v3.doc");
        try { await File.WriteAllBytesAsync(fichier, await AssemblageMinuteReda.AssemblerAsync(paquet with { Jugement = await File.ReadAllBytesAsync(jugement), Sections = sections })); }
        catch (RefusMinuteReda e) { return (e.Message, null); }
        return (null, LireMinute(fichier));
    }

    /// <summary>Cas 22 : Word refuse d'effacer le contenu d'une section a vider (un controle de contenu verrouille : « Impossible de supprimer la
    /// plage. ») : la minute est refusee en nommant la section, jamais rendue avec la section pleine. Jumeau : sans verrou, le contenu part et les
    /// balises restent. Sur un document neuf : un .doc n'a pas de controle de contenu.</summary>
    private static void SectionQueWordNeVidePas()
    {
        foreach (var verrou in new[] { true, false })
        {
            string? refus = null;
            var reste = "";
            var balises = 0;
            var joue = AvecWord(word =>
            {
                dynamic d = word.Documents.Add();
                try
                {
                    d.Content.Text = "avant\rAAA BBB CCC\rapres";
                    if (verrou)
                    {
                        dynamic p = d.Paragraphs[2].Range;
                        dynamic cc = d.ContentControls.Add(1, d.Range((int)p.Start + 4, (int)p.Start + 7));   // wdContentControlText, sur « BBB »
                        cc.LockContentControl = true;
                        cc.LockContents = true;
                    }
                    dynamic r = d.Paragraphs[2].Range;
                    d.Fields.Add(d.Range((int)r.End - 1, (int)r.End - 1), -1, "</SECTION ANNOTATION>", false);
                    r = d.Paragraphs[2].Range;
                    d.Fields.Add(d.Range((int)r.Start, (int)r.Start), -1, "<SECTION ANNOTATION>", false);
                    List<AssemblageMinuteReda.Balise> avant = AssemblageMinuteReda.Balises(d);
                    try { AssemblageMinuteReda.Vider(d, avant.Single()); }
                    catch (RefusMinuteReda e) { refus = e.Message; }
                    reste = ((string)d.Paragraphs[2].Range.Text).Trim();
                    List<AssemblageMinuteReda.Balise> apres = AssemblageMinuteReda.Balises(d);
                    balises = apres.Count;
                }
                finally { d.Close(0); }
            });
            if (verrou)
                Exiger(joue && refus is not null && refus.Contains("« ANNOTATION »", StringComparison.Ordinal) && reste.Contains("BBB", StringComparison.Ordinal),
                    $"cas 22, Word refuse de vider la section ANNOTATION (contrôle de contenu verrouillé) : la minute est refusée, motif « {refus} »");
            else
                Exiger(joue && refus is null && !reste.Contains("AAA", StringComparison.Ordinal) && !reste.Contains("CCC", StringComparison.Ordinal) && balises == 1,
                    $"cas 22, jumeau sans verrou : le contenu de la section est retiré (reste « {reste} »), ses balises restent ({balises} section)");
        }
    }

    /// <summary>Cas 23 : une section a vider dont le contenu finit par des retours de paragraphe (la forme de ANNOTATION dans les jugements
    /// de l'audience 29028 : deux champs, chacun suivi d'un retour). Tout part, retours compris, avec le reglage « couper-coller intelligent » du
    /// Word du poste (affiche, jamais change) ; les paragraphes vides voulus hors de la section restent, et le saut de page qui suit aussi.</summary>
    private static void RetoursDeParagrapheSectionVidee()
    {
        string? refus = null;
        var (avant, apres, entre, intelligent) = ("", "", -1, false);
        var joue = AvecWord(word =>
        {
            intelligent = (bool)word.Options.SmartCutPaste;
            dynamic d = word.Documents.Add();
            try
            {
                // « avant », un paragraphe vide voulu, la section (AAA, BBB : deux paragraphes), un paragraphe vide voulu, un saut de page, « apres ».
                d.Content.Text = "avant\r\rAAA\rBBB\r\r\fapres";
                dynamic p5 = d.Paragraphs[5].Range;                     // le paragraphe vide qui suit la section : la fermante y entre
                d.Fields.Add(d.Range((int)p5.Start, (int)p5.Start), -1, "</SECTION ANNOTATION>", false);
                dynamic p3 = d.Paragraphs[3].Range;
                d.Fields.Add(d.Range((int)p3.Start, (int)p3.Start), -1, "<SECTION ANNOTATION>", false);
                avant = Brut(d.Content);
                List<AssemblageMinuteReda.Balise> section = AssemblageMinuteReda.Balises(d);
                try { AssemblageMinuteReda.Vider(d, section.Single()); }
                catch (RefusMinuteReda e) { refus = e.Message; }
                apres = Brut(d.Content);
                List<AssemblageMinuteReda.Balise> videe = AssemblageMinuteReda.Balises(d);
                var b = videe.Single();
                entre = b.Fin - b.Debut;
            }
            finally { d.Close(0); }
        });
        // Attendu : le texte d'avant, sans « AAA\rBBB\r » (le contenu de la section, ses deux retours compris), le reste a l'identique.
        var attendu = avant.Replace("AAA\rBBB\r", "", StringComparison.Ordinal);
        Exiger(joue && refus is null && entre == 0 && apres == attendu && Compter(apres, '\r') == Compter(avant, '\r') - 2 && Compter(apres, '\f') == 1,
            $"cas 23, section vidée dont le contenu finit par des retours de paragraphe (Word du poste, couper-coller intelligent : {intelligent}) : "
            + $"ses 2 retours partent, le paragraphe vide voulu de chaque côté et le saut de page restent ({Compter(avant, '\r')} → {Compter(apres, '\r')} retours, "
            + $"{Compter(apres, '\f')} saut, {entre} position(s) entre les balises{(refus is null ? "" : ", refus : " + refus)}{(apres == attendu ? "" : ", 1er écart à l'attendu : " + DecrireEcart(attendu, apres))})");

        static string Brut(dynamic plage)
        {
            dynamic r = plage.Duplicate;
            r.TextRetrievalMode.IncludeFieldCodes = true;
            return (string)r.Text;
        }
    }

    // ------------------------------------------------------------------------------------------------------------- LE TEXTE BRUT D'UNE MINUTE

    /// <summary>Ce que Word rend d'une minute rouverte, sans aucune transformation : le texte du corps (Content.Text : retours de paragraphe 13,
    /// fins de cellule 7, sauts de page ou de section 12, tabulations 9 compris ; les images flottantes n'y sont pas), les en-tetes et pieds de
    /// chaque section avec les codes de leurs champs (le numero de page affiche est un resultat que Word recalcule), les pages et les sections ;
    /// CorpsAvecCodes : le meme corps, chaque champ lu par son code (balises de section, DOCVARIABLE renommes) au lieu de son resultat.</summary>
    private sealed record MinuteBrute(string Corps, string CorpsAvecCodes, IReadOnlyList<string> Marges, int Pages, int Sections, int Paragraphes);

    private static MinuteBrute? LireBrut(string fichier)
    {
        MinuteBrute? resultat = null;
        AvecWord(word =>
        {
            dynamic d = word.Documents.Open(fichier, false, true, false);
            try
            {
                var marges = new List<string>();
                foreach (dynamic s in d.Sections)
                    foreach (var pied in new[] { false, true })
                        for (var i = 1; i <= 3; i++)
                        {
                            dynamic h = pied ? s.Footers[i] : s.Headers[i];
                            if (!(bool)h.Exists) continue;
                            dynamic r = h.Range.Duplicate;
                            r.TextRetrievalMode.IncludeFieldCodes = true;
                            marges.Add($"{(pied ? "pied" : "en-tête")} {i} : {(string)r.Text}");
                        }
                dynamic codes = d.Content.Duplicate;
                codes.TextRetrievalMode.IncludeFieldCodes = true;
                resultat = new MinuteBrute((string)d.Content.Text, (string)codes.Text, marges, (int)d.ComputeStatistics(2), (int)d.Sections.Count, (int)d.Paragraphs.Count);
            }
            finally { d.Close(0); }
        });
        return resultat;
    }

    /// <summary>Le controle strict de deux minutes : le corps brut caractere pour caractere (resultats des champs, puis leurs codes), puis les decomptes par paire (longueur, retours de
    /// paragraphe, fins de cellule, sauts, pages, sections) et, si <paramref name="entetes"/>, les en-tetes et pieds bruts. Un ecart est decrit par
    /// sa position et les codes des caracteres autour (« t » pour un caractere de texte) : jamais le texte du dossier.</summary>
    private static void ComparerBrut(string prefixe, string nomA, MinuteBrute? a, string nomB, MinuteBrute? b, bool entetes)
    {
        if (a is null || b is null) { Exiger(false, $"{prefixe} : le Word du poste rouvre les deux minutes pour le contrôle strict"); return; }
        Exiger(a.Corps == b.Corps,
            $"{prefixe} : corps intégral, texte brut identique caractère pour caractère ({nomA} {a.Corps.Length}, {nomB} {b.Corps.Length} caractères"
            + (a.Corps == b.Corps ? "" : " ; " + DecrireEcart(a.Corps, b.Corps)) + ")");
        Exiger(a.CorpsAvecCodes == b.CorpsAvecCodes,
            $"{prefixe} : corps intégral lu avec les codes des champs, identique caractère pour caractère ({nomA} {a.CorpsAvecCodes.Length}, {nomB} {b.CorpsAvecCodes.Length} caractères"
            + (a.CorpsAvecCodes == b.CorpsAvecCodes ? "" : " ; " + DecrireEcart(a.CorpsAvecCodes, b.CorpsAvecCodes)) + ")");
        var (ca, cb) = (Decompte(a), Decompte(b));
        Exiger(ca == cb, $"{prefixe} : décomptes bruts, {nomA} [{ca}] ; {nomB} [{cb}]");
        if (!entetes) return;
        var ecart = Enumerable.Range(0, Math.Max(a.Marges.Count, b.Marges.Count)).FirstOrDefault(i => i >= a.Marges.Count || i >= b.Marges.Count || a.Marges[i] != b.Marges[i], -1);
        Exiger(ecart == -1,
            $"{prefixe} : en-têtes et pieds bruts identiques, champs par leur code ({a.Marges.Count} / {b.Marges.Count}"
            + (ecart == -1 ? "" : $" ; 1er écart dans le n° {ecart + 1} : {DecrireEcart(a.Marges.ElementAtOrDefault(ecart) ?? "", b.Marges.ElementAtOrDefault(ecart) ?? "")}") + ")");
    }

    private static string Decompte(MinuteBrute m) =>
        $"{m.Corps.Length} car., 13x{Compter(m.Corps, '\r')}, 7x{Compter(m.Corps, '\a')}, 12x{Compter(m.Corps, '\f')}, 11x{Compter(m.Corps, '\v')}, "
        + $"9x{Compter(m.Corps, '\t')}, {m.Paragraphes} paragraphes, {m.Pages} pages, {m.Sections} section(s)";

    private static int Compter(string s, char c) => s.Count(x => x == c);

    /// <summary>La 1re position ou deux textes different, les codes des caracteres autour de chaque cote (de -3 a +3), et si un seul caractere
    /// insere ou retire a cette position rend tout le reste identique.</summary>
    private static string DecrireEcart(string a, string b)
    {
        var i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        static string Autour(string s, int i) => string.Join(" ", Enumerable.Range(i - 3, 7).Where(k => k >= 0 && k < s.Length).Select(k => s[k] < 32 ? ((int)s[k]).ToString(CultureInfo.InvariantCulture) : "t"));
        var seul = b.Length == a.Length + 1 && a[i..] == b[(i + 1)..] ? $", un seul caractère de plus du 2nd côté, code {(int)b[i]}, suivi du code {(i + 1 < b.Length && b[i + 1] < 32 ? ((int)b[i + 1]).ToString(CultureInfo.InvariantCulture) : "t")}"
                 : a.Length == b.Length + 1 && a[(i + 1)..] == b[i..] ? $", un seul caractère de moins du 2nd côté, code {(int)a[i]}"
                 : "";
        return $"1er écart à la position {i} : codes [{Autour(a, i)}] / [{Autour(b, i)}]{seul}";
    }

    /// <summary>Les caracteres que <paramref name="b"/> ajoute a <paramref name="a"/> (positions dans b), si b n'est que a plus des insertions ; vide sinon.</summary>
    private static List<(int Position, char Code)> EcartsCaracteres(string a, string b)
    {
        var ajouts = new List<(int, char)>();
        var i = 0;
        for (var j = 0; j < b.Length; j++)
        {
            if (i < a.Length && a[i] == b[j]) { i++; continue; }
            ajouts.Add((j, b[j]));
        }
        return i == a.Length ? ajouts : [];
    }

    /// <summary>« Visualiser » d'une minute que RIG v2 n'a pas produite (edition 4432476) : offerte, et son paquet s'assemble en une minute lisible.</summary>
    private static async Task MinuteNonProduiteAsync(SqlConnection v3, string sortie)
    {
        var offertes = await MaquettesV3.FabricablesAsync(v3, [MinuteNonProduite], CancellationToken.None);
        Exiger(offertes.Contains(MinuteNonProduite), $"« Visualiser » : la minute non produite {MinuteNonProduite} est offerte (MaquettesV3.FabricablesAsync)");
        var document = await MaquettesV3.DocumentEditionAsync(v3, MinuteNonProduite, DateTime.Now, CancellationToken.None);
        if (document?.Type != PaquetMinuteReda.Type || document.Contenu is null || PaquetMinuteReda.DepuisJson(document.Contenu) is not { } paquet)
        {
            Exiger(false, $"« Visualiser » : le serveur rend le paquet de la minute {MinuteNonProduite} ({document?.Motif ?? document?.Type ?? "rien"})");
            return;
        }
        var fichier = Path.Combine(sortie, $"minute-edition-{MinuteNonProduite}-v3.doc");
        await File.WriteAllBytesAsync(fichier, await AssemblageMinuteReda.AssemblerAsync(paquet));
        var lu = LireWord(fichier, avecImages: false);
        var m = LireMinute(fichier);
        Exiger(lu is not null && m is not null && m.Tete.Count == 2 && m.Tete[0].Contains("TRIBUNAL DE COMMERCE DE", StringComparison.Ordinal)
               && lu.Marges.Any(l => l.Contains('/', StringComparison.Ordinal)) && lu.Corps.Any(p => p.Contains("Ainsi jugé et prononcé", StringComparison.Ordinal)),
            $"« Visualiser » : la minute {MinuteNonProduite} (décision {paquet.IdDecision}) s'assemble et se lit : tableau de tête « {m?.Tete.FirstOrDefault()} », en-tête « {lu?.Marges.FirstOrDefault()} »");
    }

    // ------------------------------------------------------------------------------------------------------------- LECTURE D'UNE MINUTE PAR WORD

    /// <summary>Ce que Word lit d'une minute au-dela du texte : les deux lignes du tableau de tete (texte des cellules, lignes vides retirees), les
    /// codes des champs du corps dans l'ordre, les variables « $… » (nom court, sans « (#)n », en majuscules), le nombre d'images flottantes.</summary>
    private sealed record MinuteLue(IReadOnlyList<string> Tete, IReadOnlyList<string> Champs, IReadOnlyDictionary<string, string> Variables, int Formes,
                                    IReadOnlyList<string> Marges);

    private static MinuteLue? LireMinute(string fichier)
    {
        MinuteLue? resultat = null;
        AvecWord(word =>
        {
            dynamic d = word.Documents.Open(fichier, false, true, false);
            var tete = new List<string>();
            if ((int)d.Tables.Count > 0 && (int)d.Tables[1].Range.Start == 0)
            {
                dynamic t = d.Tables[1];
                foreach (var (l, cs) in new[] { (1, new[] { 1 }), (2, new[] { 1, 2 }) })
                    tete.Add(string.Join(" | ", cs.Select(c => string.Join(" ", LignesMarge((string)t.Cell(l, c).Range.Text)))));
            }
            var champs = new List<string>();
            foreach (dynamic f in d.Fields) champs.Add(Norme((string)f.Code.Text));
            var variables = new Dictionary<string, string>();
            foreach (dynamic v in d.Variables)
            {
                string nom = v.Name;
                if (!nom.StartsWith('$')) continue;                     // jamais les variables techniques du modele (chaine de connexion...)
                var court = nom.IndexOf("(#)", StringComparison.Ordinal) is var x and > -1 ? nom[..x] : nom;
                variables[court.ToUpperInvariant()] = Norme((string)v.Value);
            }
            int formes = d.Shapes.Count;
            // En-tetes et pieds de page, les champs lus par leur code (TextRetrievalMode.IncludeFieldCodes) et non par leur resultat.
            var marges = new List<string>();
            foreach (dynamic s in d.Sections)
            {
                foreach (dynamic h in s.Headers) if ((bool)h.Exists) marges.AddRange(MargeAvecCodes(h.Range));
                foreach (dynamic f in s.Footers) if ((bool)f.Exists) marges.AddRange(MargeAvecCodes(f.Range));
            }
            d.Close(0);
            resultat = new MinuteLue(tete, champs, variables, formes, marges);
        });
        return resultat;
    }

    private static List<string> MargeAvecCodes(dynamic plage)
    {
        dynamic r = plage.Duplicate;
        r.TextRetrievalMode.IncludeFieldCodes = true;
        return [.. LignesMarge((string)r.Text)];
    }

    /// <summary>Une ligne ajoutee au tableau de tete d'une copie du jugement (le cas d'un tableau deforme) ; faux si Word ne l'a pas fait.</summary>
    private static bool AjouterLigneTableauTete(string fichier)
    {
        var ok = false;
        AvecWord(word =>
        {
            dynamic d = word.Documents.Open(fichier, false, false, false);
            d.Tables[1].Rows.Add();
            ok = (int)d.Tables[1].Rows.Count == 3;
            d.Save();
            d.Close(0);
        });
        return ok;
    }

    /// <summary><paramref name="geste"/> sur une instance de Word a soi, sans fenetre ni boite de dialogue, macros coupees, dans un fil STA ; Word est
    /// quitte a la fin. Faux sans Word ou si Word a echoue (son message est ecrit).</summary>
    private static bool AvecWord(Action<dynamic> geste)
    {
        var ok = false;
        var fil = new Thread(() =>
        {
            dynamic? word = null;
            try
            {
                if (Type.GetTypeFromProgID("Word.Application") is not { } type) return;
                word = Activator.CreateInstance(type)!;
                word.Visible = false;
                word.DisplayAlerts = 0;
                word.AutomationSecurity = 3;                            // aucune macro du document ne s'execute
                geste(word);
                ok = true;
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or MissingMemberException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            {
                Console.WriteLine($"       (Word : {e.Message})");
            }
            finally
            {
                try { word?.Quit(0); } catch (System.Runtime.InteropServices.COMException) { }
            }
        });
        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        fil.Join();
        return ok;
    }
}
