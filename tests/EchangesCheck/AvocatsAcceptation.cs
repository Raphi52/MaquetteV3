using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using RigV3.Bancs;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Echanges;

// « EchangesCheck --judiciaire suites [n] » : CE QUI SUIT L'ACCEPTATION D'UN ENROLEMENT (Serveur\Socle\Echanges\AvocatsAcceptation.cs), lot 29 du plan-9ec7f16d, 25/12/2026.
//   Vingt enrolements acceptes par un agent dans RIG v2 depuis 2025, TIRES AU SORT (empreinte SHA-256 de l'identifiant : le tirage se rejoue ; n = 0 : tous). La V3 les
//   accepte a la meme date, depuis le meme flux ; articles, facture, evenement, placet, provision et piece classee sont compares ligne a ligne a RIG_DEV.
//   CE QUE L'AGENT A CHOISI DANS RIG v2 (il n'est pas dans le flux) est rejoue comme lui : le code affaire et la nature quand il les a changes, « Facturer » au lieu de
//   « Tarifer », la demande de provision, la date de l'acte ; ses articles, son client et son deposant SEULEMENT quand ils different de ce que la V3 propose : comptes a part.
//   N'EST COMPARE QUE CE QUE LE GESTE D'ACCEPTATION A ECRIT : RIG_DEV porte aussi ce qui a suivi (facture faite apres coup, courrier reedite, piece ajoutee), a sa date. Une fiche de
//   client ou d'avocat renommee depuis se reconnait a son identifiant, le meme des deux cotes, et a son texte d'aujourd'hui, relu dans RIG_DEV : comptee a part, jamais tue.
internal static partial class BancJudiciaire
{
    /// <summary>Les tables que l'acceptation lit et ecrit apres l'affaire ; <paramref name="ids"/> : les enrolements joues.</summary>
    private static async Task PreparerSuitesAsync(Banc b, string ids)
    {
        async Task Neuve(string table, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{table}') IS NOT NULL DROP TABLE v2.{table}"); await Copier(b, sql, "v2." + table); }
        foreach (var t in new[] { "EVENEMENT_PROCEDURE", "DEMANDE_EDITION", "FACTURE", "ARTICLE_UTILISE", "GED_RIG", "VIDIGED_HISTO", "LIGNE_RAPP_GENE", "PROCEDURE_COLLECTIVE", "PREVENTION", "ENTITE_JUDICIAIRE", "GERER_PC" })
            if ((await Lire(b.Rig, "SELECT OBJECT_ID(@t) i", ("@t", "dbo." + t)))[0]["i"] is not null)
            await Neuve(t, $"SELECT TOP (0) * FROM dbo.{t}");
        foreach (var t in new[] { "CODE_EVE_PRO", "CEP_EDITION", "VIDIGED_PARAMETRAGE", "ARTICLE_CHARGE", "CHARGE", "DESTINATAIRE_INSTITUTIONNEL" })
            if ((await Lire(b.Rig, "SELECT OBJECT_ID(@t) i", ("@t", "dbo." + t)))[0]["i"] is not null) await Neuve(t, "SELECT * FROM dbo." + t);
        await Lire(b.Greffe, "DELETE FROM jeu.ParametreEditionV2");
        await Copier(b, "SELECT * FROM dbo.PARAMETRE_EDITION", "jeu.ParametreEditionV2");
        // Les articles et leurs tarifs, aux valeurs que l'import range (Serveur\Import\ReglesTarifs.cs).
        foreach (var t in Tarifs.Tables.Reverse()) await Lire(b.Greffe, $"DELETE FROM {t.Cible}");
        foreach (var t in Tarifs.Tables) await Copier(b, $"SELECT {string.Join(", ", t.NomsV3.Values)} FROM ({t.SourceV2}) s", t.Cible);
        // Un reglage d'essai pose dans RIG_DEV apres les acceptations (premiere edition le 22/10/2026, trois demandes) : il n'existait pas quand RIG v2 les a traitees.
        await Lire(b.Greffe, "DELETE FROM jeu.EditionParEvenementV2 WHERE CEPED_CODE_EDITION = 'PV_AUDITION_REF'");
        foreach (var c in await Lire(b.Rig, "SELECT R_CIVILITE_VALEUR v, R_CIVILITE_ABREGE_EDIT a FROM CIVILITE WHERE R_CIVILITE_VALEUR <> ''"))
            await Lire(b.Greffe, "UPDATE ref.Civilite SET LibelleAbrege = @a WHERE Code = @v", ("@v", c["v"]), ("@a", c["a"]));
        foreach (var c in await Lire(b.Rig, "SELECT R_TYPEVOIE_VALEUR v, R_TYPEVOIE_LIBELLE_ECRAN a FROM TYPE_VOIE WHERE R_TYPEVOIE_VALEUR <> ''"))
            await Lire(b.Greffe, "UPDATE ref.TypeVoie SET Libelle = @a WHERE Code = @v", ("@v", c["v"]), ("@a", c["a"]));
        // Le dossier VidiGED du greffe se lit sur un document deja classe.
        await Neuve("VIDIGED_INDEX", "SELECT TOP (1) * FROM dbo.VIDIGED_INDEX WHERE VGIDX_GUID_DOSSIER IS NOT NULL");
        await Lire(b.Greffe, "DELETE FROM soc.Reglage WHERE Code LIKE 'CJUD%'");
        foreach (var p in await Lire(b.Rig, "SELECT PARAM_CODE c, PARAM_VALEUR v FROM PARAMETRAGE WHERE PARAM_CODE LIKE 'CJUD%'"))
            await Lire(b.Greffe, "INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (@c, @c, @v)", ("@c", p["c"]), ("@v", p["v"]));
        // Les clients : en compte, ceux que RIG v2 a factures, ceux au nom d'un avocat ; leurs adresses et celles des avocats.
        await Lire(b.Greffe, "DELETE FROM fac.ClientAdresse; DELETE FROM fac.Client; DELETE FROM rcs.Adresse;");
        var factures = string.Join(",", (await Lire(b.Rig, $"SELECT DISTINCT a.ARTUT_ID_CLIEN c FROM dbo.DEMAT_RPJC_ENR e JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = e.RPJCE_ID_DMND JOIN dbo.ARTICLE_UTILISE a ON a.ARTUT_NUM_DEMANDE = d.DMND_NUM_DEMANDE WHERE e.RPJCE_ID_RPJCE IN ({ids})")).Select(l => l["c"]));
        var clients = $"""
            SELECT c.CLIEN_ID_CLIEN FROM dbo.CLIENT c WHERE c.CLIEN_TYPE = 'C' OR c.CLIEN_NUMERO_COMPTE = '99999999' OR (c.CLIEN_TYPE = 'D' AND c.CLIEN_NOM IN (SELECT MNDTR_NOM FROM dbo.MANDATAIRE WHERE MNDTR_ACTIF = 1))
                OR c.CLIEN_ID_CLIEN IN ({(factures.Length == 0 ? "0" : factures)})
            """;
        // Les adresses d'abord : celle d'un client les nomme (jeu.ClientAdresse).
        await Copier(b, $"""
            SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, ADRBS_TYPE_VOIE TypeVoie, ADRBS_NOM_VOIE NomVoie, ADRBS_CODE_POSTAL CodePostal, ADRBS_LOCALITE_POSTALE Localite, ADRBS_CEDEX Cedex, ADRBS_BOITE_POSTALE BoitePostale,
                   ADRBS_PAYS Pays, ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse, ADRBS_TYPE_SPECIAL TypeSpecial, ADRBS_VALEUR_SPECIAL ValeurSpecial, CONVERT(bit, 0) EstInconnue
            FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS IN (SELECT CLIAD_ID_ADRBS FROM dbo.CLIENT_ADRESSE WHERE CLIAD_ID_CLIEN IN ({clients})) OR ADRBS_ID_ADRBS IN (SELECT MNDTR_ID_ADRBS FROM dbo.MANDATAIRE)
            """, "rcs.Adresse");
        foreach (var (table, cible, cle, ou) in new[] { ("CLIENT", "jeu.Client", "CLIEN_ID_CLIEN", $"CLIEN_ID_CLIEN IN ({clients})"), ("CLIENT_ADRESSE", "jeu.ClientAdresse", "CLIAD_ID_CLIAD", $"CLIAD_ID_CLIEN IN ({clients})") })
        {
            var regle = ReglesFichesV3.Fiches.Single(f => f.Recopie.TableV3 == cible.Replace("jeu.", "rec.", StringComparison.Ordinal)).Recopie;
            await Copier(b, $"SELECT {cle} AS Id, {string.Join(", ", regle.Correspondance!.Where(c => c.V3 != "IdCompteRattachement").Select(c => $"{c.V2} AS [{c.V3}]"))} FROM dbo.{table} WHERE {ou}", cible);
        }
    }

    private static readonly byte[] PdfFabrique = Fabriquer();
    private static byte[] Fabriquer()
    {
        using var doc = new PdfSharp.Pdf.PdfDocument();
        doc.AddPage().Height = PdfSharp.Drawing.XUnit.FromPoint(842);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private sealed class JournalTenu : ILogger
    {
        internal int Lignes;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel niveau) => true;
        public void Log<TState>(LogLevel niveau, EventId id, TState etat, Exception? e, Func<TState, Exception?, string> texte) { if (niveau >= LogLevel.Warning && e is not null) Lignes++; }
    }

    private static async Task SuitesAsync(Banc b, Action<bool, string> exigerBrut, int nombre)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Suites de l'acceptation : " + quoi);
        // Jumeau : trois pieces font un document de trois pages, dans l'ordre ; une piece illisible, et elles restent trois.
        AvocatsAcceptation.Assignation Une(string nom, byte[] octets) => new(nom, octets);
        var journal = new JournalTenu();
        var reunies = AvocatsAcceptation.Reunir([Une("a.pdf", PdfFabrique), Une("b.pdf", PdfFabrique), Une("c.pdf", PdfFabrique)], NullLogger.Instance);
        Exiger(reunies.Count == 1 && AvocatsAcceptation.Mesurer(reunies[0].Contenu, "pdf", NullLogger.Instance).Pages == 3, "trois PDF reçus n'en font qu'un, de trois pages");
        Exiger(AvocatsAcceptation.Reunir([Une("a.pdf", PdfFabrique), Une("b.pdf", "%PDF-1.4 tronque"u8.ToArray())], journal).Count == 2, "un PDF abîmé parmi deux : les deux pièces sont gardées, séparées");
        Exiger(AvocatsAcceptation.Mesurer(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 tronque"), "pdf", journal) == (null, null, null) && AvocatsAcceptation.Mesurer(PdfFabrique, "pdf", NullLogger.Instance).Pages == 1, "une assignation dont le PDF est tronqué se classe sans ses mesures, au lieu d'arrêter l'acceptation");
        Exiger(journal.Lignes == 2, "ces deux échecs (réunir, mesurer) sont écrits au journal des erreurs");
        static string V(object? v) => v switch { null or DBNull => "", DateTime d => d.ToString("s", CultureInfo.InvariantCulture), decimal or double or float => Convert.ToDecimal(v, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture), bool x => x ? "1" : "0", _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() };
        static string Net(string v) => Regex.Replace(System.Net.WebUtility.HtmlDecode(v), @"\s+", " ").Trim();
        var haut = nombre == 0 ? "" : $"TOP ({nombre})";
        var tires = await Lire(b.Rig, $"""
            SELECT {haut} e.RPJCE_ID_RPJCE i, e.RPJCE_ID_INSTN n, e.RPJCE_ID_DMND d, x.DMND_NUM_DEMANDE num, x.DMND_DATE_VALIDATION le, s.INSTN_CODE_AFFAIRE ca, s.INSTN_NATURE_AFFAIRE na, s.INSTN_NUM_ROLE role,
                   (SELECT COUNT(*) FROM DEMANDE_EDITION WHERE DMNED_ID_DMND = e.RPJCE_ID_DMND AND DMNED_CODE_MAQUETTE LIKE '%DEM_PROVISION') prov,
                   (SELECT TOP (1) FACTU_NUMERO_FACTURE FROM FACTURE WHERE FACTU_NUM_DEMANDE = x.DMND_NUM_DEMANDE AND FACTU_DATE_CREATION <= DATEADD(second, 60, x.DMND_DATE_VALIDATION)) facture,
                   s.INSTN_DATE_ACTE acte, (SELECT MIN(p.v.value('.', 'date')) FROM (SELECT CONVERT(xml, e.RPJCE_FLUX) f) z CROSS APPLY z.f.nodes('/demandeEnrolement/defendeur/dateAssignation') p(v)) transmise,
                   (SELECT COUNT(*) FROM DEMAT_RPJC_ENR y CROSS APPLY (SELECT CONVERT(xml, y.RPJCE_FLUX) f) z CROSS APPLY z.f.nodes('/demandeEnrolement/pieceJointe') p(v) WHERE y.RPJCE_ID_RPJCE = e.RPJCE_ID_RPJCE) nbPieces,
                   (SELECT TOP (1) m.MNDTR_ABREGE FROM EVENEMENT_PROCEDURE v JOIN MANDATAIRE m ON m.MNDTR_ID_MNDTR = v.EVNPR_ID_DEPOSANT_GED WHERE v.EVNPR_ID_INSTN = e.RPJCE_ID_INSTN AND v.EVNPR_NUM_ORDRE = 1 AND v.EVNPR_TYPE_DEPOSANT_GED = 'MANDATAIRE') deposant
            FROM DEMAT_RPJC_ENR e JOIN DEMANDE x ON x.DMND_ID_DMND = e.RPJCE_ID_DMND JOIN INSTANCE s ON s.INSTN_ID_INSTN = e.RPJCE_ID_INSTN
            WHERE e.RPJCE_DATE_CREATION >= '{Depuis}' AND e.RPJCE_ETAT_TRAITEMENT_RIG = 'A' ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), e.RPJCE_ID_RPJCE))
            """);
        var ids = string.Join(",", tires.Select(t => t["i"]));
        await PreparerAcceptationAsync(b, ids, string.Join(",", tires.Select(t => t["d"])));
        await PreparerSuitesAsync(b, ids);
        foreach (var j in tires.Select(t => (DateTime)t["le"]!).Select(d => d.Year).Distinct())
            foreach (var type in new[] { "FACT", "FACV3", "DMD" }.Concat((await Lire(b.Greffe, "SELECT DISTINCT R_CODEAFFAIR_TYPE_NUM_ROLE t FROM jeu.TypeAffaireV2 WHERE R_CODEAFFAIR_TYPE_NUM_ROLE <> ''")).Select(l => V(l["t"]))))
                await Lire(b.Greffe, "IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = @t AND Annee = @y) INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (@t, @y, 'AC', 2, '', 6, 1)", ("@t", type), ("@y", j));
        // Les pieces que l'archive des echanges garde encore ; les autres sont fabriquees (une page), leur taille n'est pas comparee.
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        var pieces = (await Lire(edi, $"""
            SELECT f.FLUENT_RIG_ID i, p.PIJOEN_PIECE_NOM n, p.PIJOEN_PIECE_JOINTE c FROM FLUX_ENTRANT f JOIN PIECE_JOINTE_ENTRANT p ON p.PIJOEN_ID_FLUENT = f.FLUENT_ID_FLUENT
            WHERE f.FLUENT_CODE_EDI = 'DEMAT_RPJC_ENR' AND f.FLUENT_CODE_GREFFE = '{Greffe}' ORDER BY p.PIJOEN_ID_PIJOEN
            """)).GroupBy(p => Convert.ToInt32(p["i"], CultureInfo.InvariantCulture)).Where(g => g.All(p => p["c"] is not null))
            .ToDictionary(g => g.Key, g => (IReadOnlyList<AvocatsAcceptation.Assignation>)[.. g.Select(p => Une(V(p["n"]), (byte[])p["c"]!))]);
        var nombres = tires.ToDictionary(t => (int)t["i"]!, t => (int)t["nbPieces"]!);
        IReadOnlyList<AvocatsAcceptation.Assignation> Pieces(int id) => pieces.GetValueOrDefault(id) ?? [.. Enumerable.Range(1, nombres[id]).Select(k => Une($"piece{k}.pdf", PdfFabrique))];

        async Task<(IssueGeste? Issue, IReadOnlyDictionary<string, string> Propositions)> Jouer(int id, DateTime le, Dictionary<string, string> saisies, bool verifier)
        {
            var valeurs = saisies.ToDictionary(s => GesteEcran.Cle(TraitementEnrolement.Section, s.Key), s => s.Value);
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var geste = new GesteEnCours(b.Greffe, tx, new GesteEcran(TypeGeste.Enregistrer, [], valeurs) { Verifier = verifier }, new Appelant(0, "amiservice", "amiservice", false, false, false), le, new DistributeurNumeros());
            try
            {
                var issue = await AcceptationEnrolement.AccepterAsync(geste, id, (i, _) => Task.FromResult(Pieces(i)), NullLogger.Instance, default);
                if (issue is IssueGeste.Fait) await tx.CommitAsync(); else await tx.RollbackAsync();
                return (issue, geste.Calcule.Propositions);
            }
            catch (ControlesPasses) { await tx.RollbackAsync(); return (null, geste.Calcule.Propositions); }
        }

        var (faits, sansEcart, lignes, egales, articlesProposes, clientsProposes, reelles, reclassees, corriges, tauxNuls, deposants, actes, renommes, plusieurs, reunis, reecrites) = (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var (refus, ecarts, details) = (new List<string>(), new SortedDictionary<string, int>(), new List<string>());
        foreach (var t in tires)
        {
            var (id, le) = ((int)t["i"]!, (DateTime)t["le"]!);
            var saisies = new Dictionary<string, string> { [TraitementEnrolement.CodeAffaire] = V(t["ca"]), [TraitementEnrolement.Nature] = V(t["na"]) };
            if ((int)t["prov"]! > 0) saisies[TraitementEnrolement.Provision] = "1";
            var articlesV2 = await Lire(b.Rig, "SELECT a.*, c.CLIEN_ABREGE abrege, c.CLIEN_TYPE typeClient FROM ARTICLE_UTILISE a JOIN CLIENT c ON c.CLIEN_ID_CLIEN = a.ARTUT_ID_CLIEN WHERE a.ARTUT_NUM_DEMANDE = @d AND a.ARTUT_DATE_CREATION <= DATEADD(second, 60, @v) ORDER BY a.ARTUT_ID_ARTUT", ("@d", t["num"]), ("@v", le));
            if (t["acte"] is DateTime acte && t["transmise"] is DateTime transmise && acte.Date != transmise.Date) { actes++; saisies[TraitementEnrolement.DateActe] = acte.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
            saisies[TraitementEnrolement.Mode] = articlesV2.Count == 0 ? AvocatsAcceptation.ModeSansFacture : t["facture"] is null ? FacturationV2.ModeTarifer : FacturationV2.ModeFacturer;
            // « Vérifier » : ce que la V3 propose, contre ce que l'agent a facture.
            var (refusee, propose) = await Jouer(id, le, saisies, verifier: true);
            if (refusee is IssueGeste.Refus r0) { refus.Add($"{id} : {r0.Motif}"); continue; }
            string P(string champ) => propose.GetValueOrDefault(GesteEcran.Cle(TraitementEnrolement.Section, champ)) ?? "";
            if (V(t["deposant"]) is { Length: > 0 } deposant && deposant != P(TraitementEnrolement.Deposant)) { deposants++; details.Add($"{id} : l'agent a choisi un autre déposant que l'avocat de la demande"); saisies[TraitementEnrolement.Deposant] = deposant; }
            if (articlesV2.Count > 0)
            {
                var titres = articlesV2.Where(a => a["ARTUT_ID_TITRE_LIE"] is null).Select(a => $"{V(a["ARTUT_CODE_ARTICLE"])} x {V(a["ARTUT_QUANTITE"])}").ToList();
                var prevus = P(TraitementEnrolement.Articles).Split('\n').Where(l => l.Length > 0 && !l.StartsWith('↳')).Select(l => l.Split(" · ")[0]).Select(l => l.Contains(" x ", StringComparison.Ordinal) ? l : l + " x 1").ToList();
                if (titres.Order().SequenceEqual(prevus.Order())) articlesProposes++;
                else { details.Add($"{id} : l'agent a facturé {string.Join(", ", titres)}, la V3 propose {string.Join(", ", prevus)}"); saisies[TraitementEnrolement.Articles] = string.Join("\n", titres); }
                var abrege = V(articlesV2[0]["abrege"]);
                var suggere = P(TraitementEnrolement.Client);
                // Le meme avocat a parfois plusieurs fiches de client divers ; et quand il a demenage depuis, la V3 en propose une neuve a son nom : c'est le meme client.
                var meme = suggere == abrege || (suggere.Length == 0 && (await Lire(b.Rig, """
                    SELECT 1 x FROM CLIENT a JOIN MANDATAIRE m ON m.MNDTR_NOM = a.CLIEN_NOM JOIN PARTIE p ON m.MNDTR_ID_MNDTR IN (p.PRT_ID_MNDTR_POS, p.PRT_ID_MNDTR_PLAI) WHERE a.CLIEN_ABREGE = @a AND a.CLIEN_TYPE = 'D' AND p.PRT_ID_INSTN = @n
                    """, ("@a", abrege), ("@n", t["n"]))).Count > 0) || (suggere.Length > 0 && (await Lire(b.Rig, """
                    SELECT 1 x FROM CLIENT a JOIN CLIENT z ON z.CLIEN_NOM = a.CLIEN_NOM AND ISNULL(z.CLIEN_PRENOM, '') = ISNULL(a.CLIEN_PRENOM, '') AND z.CLIEN_TYPE = a.CLIEN_TYPE WHERE a.CLIEN_ABREGE = @a AND z.CLIEN_ABREGE = @z
                    """, ("@a", abrege), ("@z", suggere))).Count > 0);
                if (meme) clientsProposes++;
                else details.Add($"{id} : l'agent a facturé un autre client ({abrege}, type {V(articlesV2[0]["typeClient"])}) que celui que la V3 propose ({(suggere.Length == 0 ? "un client divers à créer" : suggere)})");
                if (suggere != abrege) saisies[TraitementEnrolement.Client] = abrege;
            }
            else { articlesProposes++; clientsProposes++; }

            // Le nom de l'affaire que l'agent a corrige avant de valider est ecrit sur le premier article : il se saisit de meme dans la V3.
            if (articlesV2.Count > 0 && V(articlesV2[0]["ARTUT_COMMENTAIRE"]) is { Length: > 0 } nomFacture)
            {
                var propose1 = saisies.GetValueOrDefault(TraitementEnrolement.Articles) ?? P(TraitementEnrolement.Articles);
                var nomPropose = Regex.Match(P(TraitementEnrolement.Articles), @"commentaire : ([^\n]*)").Groups[1].Value;
                var nomAffaire = V((await Lire(b.Rig, "SELECT INSTN_NOM_COURANT n FROM INSTANCE WHERE INSTN_ID_INSTN = @n", ("@n", t["n"])))[0]["n"]);
                if (Net(nomPropose) != Net(nomFacture) && Net(nomFacture) != Net(nomAffaire))
                {
                    corriges++;
                    var l = propose1.Split('\n');
                    l[0] = l[0].Split(" · ")[0] + " · commentaire : " + nomFacture;
                    saisies[TraitementEnrolement.Articles] = string.Join("\n", l);
                }
            }
            var (issue, _) = await Jouer(id, le, saisies, verifier: false);
            if (issue is not IssueGeste.Fait) { refus.Add($"{id} : {(issue as IssueGeste.Refus)?.Motif}"); continue; }
            faits++;
            var n = (await Lire(b.Greffe, "SELECT RPJCE_ID_INSTN i, INSTN_NUM_ROLE r FROM jeu.EnrolementRecuV2 JOIN jeu.InstanceV2 ON INSTN_ID_INSTN = RPJCE_ID_INSTN WHERE RPJCE_ID_RPJCE = @i", ("@i", id)))[0];
            var (roleV2, roleV3) = (V(t["role"]), V(n["r"]));
            var (nomV2, nomV3) = (V((await Lire(b.Rig, "SELECT INSTN_NOM_COURANT n FROM INSTANCE WHERE INSTN_ID_INSTN = @n", ("@n", t["n"])))[0]["n"]), V((await Lire(b.Greffe, "SELECT INSTN_NOM_COURANT n FROM jeu.InstanceV2 WHERE INSTN_ID_INSTN = @n", ("@n", n["i"])))[0]["n"]));
            // Les noms des parties, que l'agent a pu corriger (comptes par la section « acceptation »), et leur numero de role : le meme texte des deux cotes.
            // RIG v2 garde les « &amp; » du flux dans ses textes ; la V3 les ecrit « & ».
            string Commun(object? v, string role, string nom) => (Net(V(v)) is var x && nom.Length > 0 && x == Net(nom) ? "<nom de l'affaire>" : x).Replace(role, "<role>", StringComparison.Ordinal);
            if (pieces.ContainsKey(id)) reelles++;
            var piece = pieces.ContainsKey(id) ? ", VGIDX_NB_PAGES, VGIDX_TAILLE, VGIDX_HAUTEUR_DOCUMENT_DEBUT" : "";
            var ecart = false;
            // Apres l'acceptation, RIG v2 a pu : facturer les frais tarifes (la demande n'est plus « facturee »), reclasser la piece au cabinet de la procedure collective.
            var facturePlusTard = t["facture"] is null && articlesV2.Any(a => V(a["ARTUT_NUMERO_FACTURE"]).Length > 0);
            var reclassee = (await Lire(b.Rig, "SELECT VGIDX_ORIGINE o FROM VIDIGED_INDEX JOIN EVENEMENT_PROCEDURE ON EVNPR_ID_EVNPR = VGIDX_ID_EVNPR WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE = 1", ("@n", t["n"]))) is var origines && origines.All(o => V(o["o"]) != AvocatsAcceptation.Origine);
            if (reclassee) reclassees++;
            foreach (var (quoi, v2, v3) in new (string, string, string)[]
            {
                ("article", "SELECT a.ARTUT_CODE_ARTICLE, a.ARTUT_QUANTITE, a.ARTUT_PRIX_UHT, a.ARTUT_TAUX_TVA, a.ARTUT_MONTANT_TTC, a.ARTUT_LIBELLE, a.ARTUT_COMMENTAIRE, a.ARTUT_ID_AFFRE, a.ARTUT_MONTANT_INPI, a.ARTUT_MONTANT_BODACC, a.ARTUT_MONTANT_AUTRE, c.CLIEN_ABREGE client, (SELECT x.ARTUT_CODE_ARTICLE FROM ARTICLE_UTILISE x WHERE x.ARTUT_ID_ARTUT = a.ARTUT_ID_TITRE_LIE) titre FROM ARTICLE_UTILISE a JOIN CLIENT c ON c.CLIEN_ID_CLIEN = a.ARTUT_ID_CLIEN WHERE a.ARTUT_NUM_DEMANDE = @d AND a.ARTUT_DATE_CREATION <= @fin ORDER BY a.ARTUT_ID_ARTUT",
                            "SELECT a.ARTUT_CODE_ARTICLE, a.ARTUT_QUANTITE, a.ARTUT_PRIX_UHT, a.ARTUT_TAUX_TVA, a.ARTUT_MONTANT_TTC, a.ARTUT_LIBELLE, a.ARTUT_COMMENTAIRE, a.ARTUT_ID_AFFRE, a.ARTUT_MONTANT_INPI, a.ARTUT_MONTANT_BODACC, a.ARTUT_MONTANT_AUTRE, c.Abrege client, (SELECT x.ARTUT_CODE_ARTICLE FROM jeu.LigneFactureV2 x WHERE x.ARTUT_ID_ARTUT = a.ARTUT_ID_TITRE_LIE) titre FROM jeu.LigneFactureV2 a JOIN fac.ClientNomme c ON c.Id = a.ARTUT_ID_CLIEN WHERE a.ARTUT_NUM_DEMANDE = @d ORDER BY a.ARTUT_ID_ARTUT"),
                ("facture", $"SELECT FACTU_MONTANT_TTC, FACTU_MONTANT_TVA, FACTU_REFERENCES_CLIENT, FACTU_COMMENTAIRE, FACTU_ALATTENTION, FACTU_DESIGNATION_FACTURATION, FACTU_LIGNE_ADRESSE_FACTURATION, FACTU_SUITE_ADRESSE_FACTURATION, FACTU_CODE_POSTAL_FACTURATION, FACTU_LOCALITE_POSTALE_FACTURATION, FACTU_TYPE_PIECE, (SELECT CLIEN_ABREGE FROM CLIENT WHERE CLIEN_ID_CLIEN = FACTU_ID_CLIEN) client FROM FACTURE WHERE FACTU_NUMERO_FACTURE = '{V(t["facture"])}'",
                            "SELECT FACTU_MONTANT_TTC, FACTU_MONTANT_TVA, FACTU_REFERENCES_CLIENT, FACTU_COMMENTAIRE, FACTU_ALATTENTION, FACTU_DESIGNATION_FACTURATION, FACTU_LIGNE_ADRESSE_FACTURATION, FACTU_SUITE_ADRESSE_FACTURATION, FACTU_CODE_POSTAL_FACTURATION, FACTU_LOCALITE_POSTALE_FACTURATION, FACTU_TYPE_PIECE, (SELECT Abrege FROM fac.ClientNomme WHERE Id = FACTU_ID_CLIEN) client FROM jeu.FactureV2 WHERE FACTU_NUM_DEMANDE = @d"),
                ("événement", Evenement("dbo."), Evenement("v2.")),
                ("édition", Editions("dbo."), Editions("v2.")),
                ("pièce classée", Piece("dbo.", piece), Piece("v2.", piece)),
                ("demande", "SELECT DMND_FACTURE, (SELECT COUNT(*) FROM DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = DMND_ID_DMND AND DSSDM_CODE_SEQUENCEUR = '2J') dossiers, (SELECT COUNT(*) FROM LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = DMND_ID_DMND AND LRPGN_ETAT_DEMANDE_SORTIE = 'V') validations FROM DEMANDE WHERE DMND_NUM_DEMANDE = @d",
                            "SELECT DMND_FACTURE, (SELECT COUNT(*) FROM jeu.DossierDemandeV2 WHERE DSSDM_ID_DMND = DMND_ID_DMND AND DSSDM_CODE_SEQUENCEUR = '2J') dossiers, (SELECT COUNT(*) FROM jeu.DemandePassageV2 WHERE LRPGN_ID_DMND = DMND_ID_DMND AND LRPGN_ETAT_DEMANDE_SORTIE = 'V') validations FROM jeu.DemandeV2 WHERE DMND_NUM_DEMANDE = @d"),
            })
            {
                var attendues = await Lire(b.Rig, v2, ("@d", t["num"]), ("@n", t["n"]), ("@dm", t["d"]), ("@fin", le.AddSeconds(60)));
                if (quoi == "pièce classée" && attendues.Count > 1) attendues.RemoveAll(a => (DateTime)a["VGIDX_DATE_RECEPTION"]! > le);   // une pièce ajoutée plus tard par l'agent
                var ecrites = await Lire(b.Greffe, v3, ("@d", t["num"]), ("@n", n["i"]), ("@dm", t["d"]), ("@fin", le.AddSeconds(60)));
                if (attendues.Count != ecrites.Count) { ecart = true; ecarts[$"{quoi} : nombre"] = ecarts.GetValueOrDefault($"{quoi} : nombre") + 1; details.Add($"{id} {quoi} : {attendues.Count} ligne(s) dans RIG v2, {ecrites.Count} dans la V3"); }
                for (var k = 0; k < Math.Min(attendues.Count, ecrites.Count); k++)
                {
                    lignes++;
                    var differentes = attendues[k].Keys.Where(c => Net(V(attendues[k][c])) != Net(V(ecrites[k][c])) && Commun(attendues[k][c], roleV2, nomV2) != Commun(ecrites[k][c], roleV3, nomV3)).ToList();
                    if (facturePlusTard) differentes.Remove("DMND_FACTURE");
                    // Un article sans prix saisi a la main (ER00001 « DIVERS ») : 0 euro des deux cotes, RIG v2 garde le taux de 20 %, la V3 ecrit 0 comme pour 35 575 articles nuls sur 36 073.
                    if (quoi == "article" && V(attendues[k]["ARTUT_PRIX_UHT"]) == "0.00" && differentes.Remove("ARTUT_TAUX_TVA")) tauxNuls++;
                    // RIG v2 reecrit le fichier (Aspose reunit les pieces, la reconnaissance de texte passe la nuit) : ses octets ne se comparent qu'aux memes pages ; les pages, si.
                    if (quoi == "pièce classée" && !differentes.Contains("VGIDX_NB_PAGES") && differentes.Remove("VGIDX_TAILLE")) reecrites++;
                    if (reclassee && quoi == "pièce classée") differentes.RemoveAll(c => c is "VGIDX_LIBELLE" or "VGIDX_DATE_RECEPTION" or "VGIDX_NOM_DEPOSANT" or "VGIDX_ORIGINE" || c.StartsWith("VGIDX_NB", StringComparison.Ordinal) || c.StartsWith("VGIDX_TAILLE", StringComparison.Ordinal) || c.StartsWith("VGIDX_HAUTEUR", StringComparison.Ordinal));
                    if (differentes.Count > 0 && await RenommeeAsync(b, quoi, attendues[k], ecrites[k], differentes, V) is > 0 and var n0) renommes += n0;
                    // Le nom de l'affaire au moment de l'acceptation est celui du premier article ; il a pu etre corrige depuis sur l'instance.
                    if (quoi == "édition" && articlesV2.Count > 0 && Net(V(attendues[k]["DMNED_LIBELLE_SOURCE"])) == Net(V(articlesV2[0]["ARTUT_COMMENTAIRE"])) && Net(V(ecrites[k]["DMNED_LIBELLE_SOURCE"])) == Net(nomV3)) differentes.Remove("DMNED_LIBELLE_SOURCE");
                    if (differentes.Count == 0) { egales++; continue; }
                    ecart = true;
                    foreach (var c in differentes)
                    {
                        ecarts[$"{quoi} : {c}"] = ecarts.GetValueOrDefault($"{quoi} : {c}") + 1;
                        details.Add(Environment.GetEnvironmentVariable("RIGV3_BANC_VALEURS") == "1" ? $"{id} {quoi} {k + 1} {c} : « {V(attendues[k][c])} » / « {V(ecrites[k][c])} »" : $"{id} {quoi} {k + 1} {c}");
                    }
                }
            }
            if (nombres[id] > 1)
            {
                plusieurs++;
                var classee = await Lire(b.Greffe, "SELECT VGIDX_NB_PAGES p FROM v2.VIDIGED_INDEX JOIN jeu.EvenementV2 ON EVNPR_ID_EVNPR = VGIDX_ID_EVNPR WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE = 1", ("@n", n["i"]));
                if (classee.Count == 1 && V(classee[0]["p"]) == V(Pieces(id).Sum(p => AvocatsAcceptation.Mesurer(p.Contenu, "pdf", NullLogger.Instance).Pages))) reunis++;
                else { ecart = true; details.Add($"{id} : {nombres[id]} pièces reçues, {classee.Count} document(s) classé(s)"); }
            }
            if (!ecart) sansEcart++;
        }
        foreach (var d in details.Take(nombre == 0 ? 400 : 200)) Console.WriteLine("       " + d);
        foreach (var r in refus) Console.WriteLine("       REFUS " + r);
        Console.WriteLine("       écarts : " + (ecarts.Count == 0 ? "aucun" : string.Join(", ", ecarts.Select(e => $"{e.Key} ×{e.Value}"))));
        Exiger(faits == tires.Count, $"{faits}/{tires.Count} enrôlements acceptés{(refus.Count == 0 ? "" : $" ; refusés : {refus.Count}")}");
        Exiger(sansEcart >= tires.Count * 0.9, $"{sansEcart}/{tires.Count} acceptations sans aucun écart ; {egales}/{lignes} lignes égales (articles, facture, événements, éditions, pièce classée, demande) ; {reelles} pièce(s) réelle(s) mesurée(s), {reclassees} reclassée(s) depuis par RIG v2, {corriges} nom(s) corrigé(s) par l'agent sur la facture, {tauxNuls} taux de TVA d'un article à 0 €, {renommes} fiche(s) renommée(s) depuis (même identifiant), {reecrites} fichier(s) réécrit(s) par RIG v2 (mêmes pages, autre taille)");
        Exiger(plusieurs == reunis, $"{reunis}/{plusieurs} enrôlements à plusieurs pièces : toutes leurs pages dans un seul document");
        Console.WriteLine($"       corrigé par l'agent, saisi de même dans la V3 : déposant ×{deposants}, date de l'acte ×{actes}");
        Exiger(articlesProposes >= tires.Count * 0.8, $"articles proposés par la V3 = ceux que l'agent a facturés : {articlesProposes}/{tires.Count} ; client proposé = le sien : {clientsProposes}/{tires.Count}");

        // Une fiche renommee depuis : meme client (l'article le porte) ou meme avocat (identifiant ou numero source du destinataire), et la V3 porte le texte d'aujourd'hui.
        static async Task<int> RenommeeAsync(Banc b, string quoi, Dictionary<string, object?> v2, Dictionary<string, object?> v3, List<string> differentes, Func<object?, string> texte)
        {
            var avant = differentes.Count;
            if (quoi == "facture" && differentes.Exists(c => c is "FACTU_DESIGNATION_FACTURATION" or "FACTU_LIGNE_ADRESSE_FACTURATION") && texte(v2["client"]) == texte(v3["client"]))
            {
                var fiche = (await Lire(b.Rig, "SELECT CLIEN_NOM nom, (SELECT TOP (1) CLIAD_LIGNE_ADRESSE FROM CLIENT_ADRESSE WHERE CLIAD_ID_CLIEN = CLIEN_ID_CLIEN ORDER BY CLIAD_ADRESSE_PAR_DEFAUT DESC, CLIAD_ID_CLIAD) voie FROM CLIENT WHERE CLIEN_ABREGE = @a", ("@a", v2["client"]))).FirstOrDefault();
                foreach (var (colonne, cle) in new[] { ("FACTU_DESIGNATION_FACTURATION", "nom"), ("FACTU_LIGNE_ADRESSE_FACTURATION", "voie") })
                    if (fiche is not null && texte(fiche[cle]) is { Length: > 0 } f && texte(v3[colonne]).Contains(f, StringComparison.Ordinal) && !texte(v2[colonne]).Contains(f, StringComparison.Ordinal)) differentes.Remove(colonne);
            }
            if (quoi != "édition" || texte(v2["DMNED_VALEUR_ID_DESTINATAIRE"]) != texte(v3["DMNED_VALEUR_ID_DESTINATAIRE"])) return avant - differentes.Count;
            var id = texte(v2["DMNED_VALEUR_ID_DESTINATAIRE"]);
            if (id.Length == 0 && texte(v2["DMNED_DESIGNATION_DESTINATAIRE"]) != texte(v3["DMNED_DESIGNATION_DESTINATAIRE"])) return avant - differentes.Count;
            var avocats = await Lire(b.Rig, $"SELECT MNDTR_NOM nom, ADRBS_NOM_VOIE voie, MNDTR_ADRESSE_MAIL mail FROM MANDATAIRE LEFT JOIN ADRESSE_BASE ON ADRBS_ID_ADRBS = MNDTR_ID_ADRBS WHERE {(id.Length > 0 ? "CONVERT(varchar(50), MNDTR_ID_MNDTR) = @i OR MNDTR_NUMERO_SOURCE = @i" : "MNDTR_ACTIF = 1 AND RTRIM(MNDTR_NOM) = @i")}", ("@i", id.Length > 0 ? id : texte(v3["DMNED_DESIGNATION_DESTINATAIRE"])));
            // Le courriel de l'avocat change ou s'efface apres coup : la V3 porte celui d'aujourd'hui, vide compris.
            if (avocats.Exists(a => texte(a["mail"]) == texte(v3["DMNED_ADRESSE_MAIL_DESTINATAIRE"]))) differentes.Remove("DMNED_ADRESSE_MAIL_DESTINATAIRE");
            foreach (var (colonne, cle) in new[] { ("DMNED_DESIGNATION_DESTINATAIRE", "nom"), ("DMNED_BLOC_ADRESSE_DESTINATAIRE", "voie") })
                // Une adresse dont seule la casse a change, ou le nom d'un avocat reconnu a son numero : le texte d'aujourd'hui suffit.
                if (avocats.Exists(a => texte(a[cle]) is { Length: > 0 } f && texte(v3[colonne]).Contains(f, StringComparison.Ordinal)
                    && (!texte(v2[colonne]).Contains(f, StringComparison.Ordinal) || (cle == "nom" ? id.Length > 0 : texte(v2[colonne]).Equals(texte(v3[colonne]), StringComparison.OrdinalIgnoreCase))))) differentes.Remove(colonne);
            return avant - differentes.Count;
        }
        static string Evenement(string s) => $"SELECT EVNPR_CODE_EVE_PRO, EVNPR_NUM_ORDRE, EVNPR_DATE, EVNPR_TYPE_EVE_PRO, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_AVEC_PIECE_NUMERISE, EVNPR_NATURE_DOC_GED, EVNPR_TYPE_DEPOSANT_GED, EVNPR_ID_DEPOSANT_GED, EVNPR_NOM_DEPOSANT_GED, EVNPR_TEXTE FROM {LiensDuJeu.CibleDe(s + "EVENEMENT_PROCEDURE")} WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE <= (SELECT 1 + COUNT(DISTINCT DMNED_CODE_MAQUETTE) FROM {LiensDuJeu.CibleDe(s + "DEMANDE_EDITION")} WHERE DMNED_ID_DMND = @dm AND DMNED_CODE_MAQUETTE LIKE '%DEM_PROVISION') ORDER BY EVNPR_NUM_ORDRE";
        static string Editions(string s) => $"SELECT DMNED_CODE_MAQUETTE, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_SOURCE, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_TYPE_DESTINATAIRE, DMNED_MEDIA, DMNED_TYPE_GENERATION, DMNED_CODE_PROCESSUS, DMNED_NOMBRE_EXEMPLAIRE, DMNED_IMPRESSION, DMNED_READ_ONLY, DMNED_GROUPAGE_AUTOMATIQUE, DMNED_DESIGNATION_DESTINATAIRE, DMNED_VALEUR_ID_DESTINATAIRE, DMNED_BLOC_ADRESSE_DESTINATAIRE, DMNED_ADRESSE_MAIL_DESTINATAIRE, DMNED_PARAMETRE_GENERATION, DMNED_LIBELLE_SOURCE, DMNED_RECTO_VERSO, DMNED_ENVOI_PAR_MAIL, DMNED_ENVOI_AU_COFFRE FROM {LiensDuJeu.CibleDe(s + "DEMANDE_EDITION")} WHERE DMNED_ID_DMND = @dm AND DMNED_DATE_CREATION <= @fin ORDER BY CASE WHEN DMNED_CODE_MAQUETTE LIKE 'FACT%' THEN 2 WHEN DMNED_CODE_MAQUETTE LIKE '%PLACET' THEN 0 ELSE 1 END, DMNED_ID_DMNED";
        static string Piece(string s, string mesures) => $"SELECT VGIDX_LIBELLE, VGIDX_EXTENSION, VGIDX_DATE_RECEPTION, VGIDX_NATURE_DOC, VGIDX_ID_DEPOSANT, VGIDX_NOM_DEPOSANT, VGIDX_TYPE_DEPOSANT, VGIDX_TYPE_ENTITE, VGIDX_ETAT, VGIDX_ORIGINE, VGIDX_GUID_DOSSIER{mesures} FROM {s}VIDIGED_INDEX JOIN {LiensDuJeu.CibleDe(s + "EVENEMENT_PROCEDURE")} ON EVNPR_ID_EVNPR = VGIDX_ID_EVNPR WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE = 1";
    }
}
