using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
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
//   « Tarifer », la demande de provision ; ses articles et son client SEULEMENT quand ils different de ce que la V3 propose : le banc compte ces cas a part.
internal static partial class BancJudiciaire
{
    /// <summary>Les tables que l'acceptation lit et ecrit apres l'affaire ; <paramref name="ids"/> : les enrolements joues.</summary>
    private static async Task PreparerSuitesAsync(Banc b, string ids)
    {
        async Task Neuve(string table, string sql) { await Lire(b.Greffe, $"IF OBJECT_ID('v2.{table}') IS NOT NULL DROP TABLE v2.{table}"); await Copier(b, sql, "v2." + table); }
        foreach (var t in new[] { "EVENEMENT_PROCEDURE", "DEMANDE_EDITION", "FACTURE", "ARTICLE_UTILISE", "GED_RIG", "VIDIGED_HISTO", "DOSSIER_DEMANDE", "LIGNE_RAPP_GENE", "PROCEDURE_COLLECTIVE", "PREVENTION", "ENTITE_JUDICIAIRE", "GERER_PC" })
            if ((await Lire(b.Rig, "SELECT OBJECT_ID(@t) i", ("@t", "dbo." + t)))[0]["i"] is not null)
            await Neuve(t, $"SELECT TOP (0) * FROM dbo.{t}");
        foreach (var t in new[] { "CODE_EVE_PRO", "CEP_ARTICLE", "CEP_EDITION", "PARAMETRE_EDITION", "VIDIGED_PARAMETRAGE", "ARTICLE", "ARTICLE_COMPOSITION", "ARTICLE_GROUPE", "ARTICLE_TVA", "ARTICLE_CHARGE", "CHARGE", "ARTICLE_CORRESP", "ARTICLE_CORRESP_PERIODE", "DESTINATAIRE_INSTITUTIONNEL" })
            if ((await Lire(b.Rig, "SELECT OBJECT_ID(@t) i", ("@t", "dbo." + t)))[0]["i"] is not null) await Neuve(t, "SELECT * FROM dbo." + t);
        // Un reglage d'essai pose dans RIG_DEV apres les acceptations (premiere edition le 22/10/2026, trois demandes) : il n'existait pas quand RIG v2 les a traitees.
        await Lire(b.Greffe, "DELETE FROM v2.CEP_EDITION WHERE CEPED_CODE_EDITION = 'PV_AUDITION_REF'");
        foreach (var c in await Lire(b.Rig, "SELECT R_CIVILITE_VALEUR v, R_CIVILITE_ABREGE_EDIT a FROM CIVILITE WHERE R_CIVILITE_VALEUR <> ''"))
            await Lire(b.Greffe, "UPDATE ref.Civilite SET LibelleAbrege = @a WHERE Code = @v", ("@v", c["v"]), ("@a", c["a"]));
        // Le dossier VidiGED du greffe se lit sur un document deja classe.
        await Neuve("VIDIGED_INDEX", "SELECT TOP (1) * FROM dbo.VIDIGED_INDEX WHERE VGIDX_GUID_DOSSIER IS NOT NULL");
        await Lire(b.Greffe, "DELETE FROM soc.Reglage WHERE Code LIKE 'CJUD%'");
        foreach (var p in await Lire(b.Rig, "SELECT PARAM_CODE c, PARAM_VALEUR v FROM PARAMETRAGE WHERE PARAM_CODE LIKE 'CJUD%'"))
            await Lire(b.Greffe, "INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (@c, @c, @v)", ("@c", p["c"]), ("@v", p["v"]));
        // Les clients : en compte, ceux que RIG v2 a factures, ceux au nom d'un avocat ; leurs adresses et celles des avocats.
        await Lire(b.Greffe, "DELETE FROM rec.ClientAdresse; DELETE FROM rec.Client; DELETE FROM rcs.Adresse;");
        var factures = string.Join(",", (await Lire(b.Rig, $"SELECT DISTINCT a.ARTUT_ID_CLIEN c FROM dbo.DEMAT_RPJC_ENR e JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = e.RPJCE_ID_DMND JOIN dbo.ARTICLE_UTILISE a ON a.ARTUT_NUM_DEMANDE = d.DMND_NUM_DEMANDE WHERE e.RPJCE_ID_RPJCE IN ({ids})")).Select(l => l["c"]));
        var clients = $"""
            SELECT c.CLIEN_ID_CLIEN FROM dbo.CLIENT c WHERE c.CLIEN_TYPE = 'C' OR c.CLIEN_NUMERO_COMPTE = '99999999' OR (c.CLIEN_TYPE = 'D' AND c.CLIEN_NOM IN (SELECT MNDTR_NOM FROM dbo.MANDATAIRE WHERE MNDTR_ACTIF = 1))
                OR c.CLIEN_ID_CLIEN IN ({(factures.Length == 0 ? "0" : factures)})
            """;
        foreach (var (table, cible, cle, ou) in new[] { ("CLIENT", "rec.Client", "CLIEN_ID_CLIEN", $"CLIEN_ID_CLIEN IN ({clients})"), ("CLIENT_ADRESSE", "rec.ClientAdresse", "CLIAD_ID_CLIAD", $"CLIAD_ID_CLIEN IN ({clients})") })
        {
            var regle = ReglesFichesV3.Fiches.Single(f => f.Recopie.TableV3 == cible).Recopie;
            await Copier(b, $"SELECT {cle} AS Id, {string.Join(", ", regle.Correspondance!.Where(c => c.V3 != "IdCompteRattachement").Select(c => $"{c.V2} AS [{c.V3}]"))}{(table == "CLIENT" ? ", CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM dbo.CLIENT x WHERE x.CLIEN_ABREGE = CLIENT.CLIEN_ABREGE AND x.CLIEN_ID_CLIEN < CLIENT.CLIEN_ID_CLIEN) THEN 1 ELSE 0 END) DoublonHerite" : "")} FROM dbo.{table} WHERE {ou}", cible);
        }
        await Copier(b, $"""
            SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, ADRBS_TYPE_VOIE TypeVoie, ADRBS_NOM_VOIE NomVoie, ADRBS_CODE_POSTAL CodePostal, ADRBS_LOCALITE_POSTALE Localite,
                   ADRBS_PAYS Pays, ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse, ADRBS_TYPE_SPECIAL TypeSpecial, ADRBS_VALEUR_SPECIAL ValeurSpecial, CONVERT(bit, 0) EstInconnue
            FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS IN (SELECT CLIAD_ID_ADRBS FROM dbo.CLIENT_ADRESSE WHERE CLIAD_ID_CLIEN IN ({clients})) OR ADRBS_ID_ADRBS IN (SELECT MNDTR_ID_ADRBS FROM dbo.MANDATAIRE)
            """, "rcs.Adresse");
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

    private static async Task SuitesAsync(Banc b, Action<bool, string> exigerBrut, int nombre)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Suites de l'acceptation : " + quoi);
        Exiger(AvocatsAcceptation.Mesurer(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 tronque"), "pdf") == (null, null, null) && AvocatsAcceptation.Mesurer(PdfFabrique, "pdf").Pages == 1, "une assignation dont le PDF est tronqué se classe sans ses mesures, au lieu d'arrêter l'acceptation");
        static string V(object? v) => v switch { null or DBNull => "", DateTime d => d.ToString("s", CultureInfo.InvariantCulture), decimal or double or float => Convert.ToDecimal(v, CultureInfo.InvariantCulture).ToString("0.00", CultureInfo.InvariantCulture), bool x => x ? "1" : "0", _ => Convert.ToString(v, CultureInfo.InvariantCulture)!.Trim() };
        static string Net(string v) => Regex.Replace(System.Net.WebUtility.HtmlDecode(v), @"\s+", " ").Trim();
        var haut = nombre == 0 ? "" : $"TOP ({nombre})";
        var tires = await Lire(b.Rig, $"""
            SELECT {haut} e.RPJCE_ID_RPJCE i, e.RPJCE_ID_INSTN n, e.RPJCE_ID_DMND d, x.DMND_NUM_DEMANDE num, x.DMND_DATE_VALIDATION le, s.INSTN_CODE_AFFAIRE ca, s.INSTN_NATURE_AFFAIRE na, s.INSTN_NUM_ROLE role,
                   (SELECT COUNT(*) FROM DEMANDE_EDITION WHERE DMNED_ID_DMND = e.RPJCE_ID_DMND AND DMNED_CODE_MAQUETTE LIKE '%DEM_PROVISION') prov,
                   (SELECT TOP (1) FACTU_NUMERO_FACTURE FROM FACTURE WHERE FACTU_NUM_DEMANDE = x.DMND_NUM_DEMANDE AND CONVERT(date, FACTU_DATE_CREATION) = CONVERT(date, x.DMND_DATE_VALIDATION)) facture
            FROM DEMAT_RPJC_ENR e JOIN DEMANDE x ON x.DMND_ID_DMND = e.RPJCE_ID_DMND JOIN INSTANCE s ON s.INSTN_ID_INSTN = e.RPJCE_ID_INSTN
            WHERE e.RPJCE_DATE_CREATION >= '{Depuis}' AND e.RPJCE_ETAT_TRAITEMENT_RIG = 'A' ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), e.RPJCE_ID_RPJCE))
            """);
        var ids = string.Join(",", tires.Select(t => t["i"]));
        await PreparerAcceptationAsync(b, ids, string.Join(",", tires.Select(t => t["d"])));
        await PreparerSuitesAsync(b, ids);
        foreach (var j in tires.Select(t => (DateTime)t["le"]!).Select(d => d.Year).Distinct())
            foreach (var type in new[] { "FACT", "FACV3", "DMD" }.Concat((await Lire(b.Greffe, "SELECT DISTINCT R_CODEAFFAIR_TYPE_NUM_ROLE t FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_TYPE_NUM_ROLE <> ''")).Select(l => V(l["t"]))))
                await Lire(b.Greffe, "IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = @t AND Annee = @y) INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (@t, @y, 'AC', 2, '', 6, 1)", ("@t", type), ("@y", j));
        // Les pieces que l'archive des echanges garde encore ; les autres sont fabriquees (une page), leur taille n'est pas comparee.
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        var pieces = (await Lire(edi, $"""
            SELECT f.FLUENT_RIG_ID i, p.PIJOEN_PIECE_NOM n, p.PIJOEN_PIECE_JOINTE c FROM FLUX_ENTRANT f JOIN PIECE_JOINTE_ENTRANT p ON p.PIJOEN_ID_FLUENT = f.FLUENT_ID_FLUENT
            WHERE f.FLUENT_CODE_EDI = 'DEMAT_RPJC_ENR' AND f.FLUENT_CODE_GREFFE = '{Greffe}' AND p.PIJOEN_PIECE_JOINTE IS NOT NULL
            """)).GroupBy(p => Convert.ToInt32(p["i"], CultureInfo.InvariantCulture)).ToDictionary(g => g.Key, g => (byte[])g.First()["c"]!);

        async Task<(IssueGeste? Issue, IReadOnlyDictionary<string, string> Propositions)> Jouer(int id, DateTime le, Dictionary<string, string> saisies, bool verifier)
        {
            var valeurs = saisies.ToDictionary(s => GesteEcran.Cle(TraitementEnrolement.Section, s.Key), s => s.Value);
            await using var tx = (SqlTransaction)await b.Greffe.BeginTransactionAsync();
            var geste = new GesteEnCours(b.Greffe, tx, new GesteEcran(TypeGeste.Enregistrer, [], valeurs) { Verifier = verifier }, new Appelant(0, "amiservice", "amiservice", false, false, false), le, new DistributeurNumeros());
            try
            {
                var issue = await AcceptationEnrolement.AccepterAsync(geste, id, (i, _) => Task.FromResult<AvocatsAcceptation.Assignation?>(new("assignation.pdf", pieces.GetValueOrDefault(i) ?? PdfFabrique)), default);
                if (issue is IssueGeste.Fait) await tx.CommitAsync(); else await tx.RollbackAsync();
                return (issue, geste.Calcule.Propositions);
            }
            catch (ControlesPasses) { await tx.RollbackAsync(); return (null, geste.Calcule.Propositions); }
        }

        var (faits, sansEcart, lignes, egales, articlesProposes, clientsProposes, reelles, reclassees, corriges, tauxNuls) = (0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var (refus, ecarts, details) = (new List<string>(), new SortedDictionary<string, int>(), new List<string>());
        foreach (var t in tires)
        {
            var (id, le) = ((int)t["i"]!, (DateTime)t["le"]!);
            var saisies = new Dictionary<string, string> { [TraitementEnrolement.CodeAffaire] = V(t["ca"]), [TraitementEnrolement.Nature] = V(t["na"]) };
            if ((int)t["prov"]! > 0) saisies[TraitementEnrolement.Provision] = "1";
            var articlesV2 = await Lire(b.Rig, "SELECT a.*, c.CLIEN_ABREGE abrege, c.CLIEN_TYPE typeClient FROM ARTICLE_UTILISE a JOIN CLIENT c ON c.CLIEN_ID_CLIEN = a.ARTUT_ID_CLIEN WHERE a.ARTUT_NUM_DEMANDE = @d ORDER BY a.ARTUT_ID_ARTUT", ("@d", t["num"]));
            saisies[TraitementEnrolement.Mode] = articlesV2.Count == 0 ? AvocatsAcceptation.ModeSansFacture : t["facture"] is null ? FacturationV2.ModeTarifer : FacturationV2.ModeFacturer;
            // « Vérifier » : ce que la V3 propose, contre ce que l'agent a facture.
            var (refusee, propose) = await Jouer(id, le, saisies, verifier: true);
            if (refusee is IssueGeste.Refus r0) { refus.Add($"{id} : {r0.Motif}"); continue; }
            string P(string champ) => propose.GetValueOrDefault(GesteEcran.Cle(TraitementEnrolement.Section, champ)) ?? "";
            string Simple(string code) => Regex.Replace(code, @"^\d\d-", "");
            if (articlesV2.Count > 0)
            {
                var titres = articlesV2.Where(a => a["ARTUT_ID_TITRE_LIE"] is null).Select(a => $"{V(a["ARTUT_CODE_ARTICLE"])} x {V(a["ARTUT_QUANTITE"])}").ToList();
                var prevus = P(TraitementEnrolement.Articles).Split('\n').Where(l => l.Length > 0 && !l.StartsWith('↳')).Select(l => l.Split(" · ")[0]).Select(l => l.Contains(" x ", StringComparison.Ordinal) ? l : l + " x 1").ToList();
                if (titres.Order().SequenceEqual(prevus.Order())) articlesProposes++;
                else { details.Add($"{id} : l'agent a facturé {string.Join(", ", titres)}, la V3 propose {string.Join(", ", prevus)}"); saisies[TraitementEnrolement.Articles] = string.Join("\n", titres.Select(Simple)); }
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
            var n = (await Lire(b.Greffe, "SELECT RPJCE_ID_INSTN i, INSTN_NUM_ROLE r FROM v2.DEMAT_RPJC_ENR JOIN v2.INSTANCE ON INSTN_ID_INSTN = RPJCE_ID_INSTN WHERE RPJCE_ID_RPJCE = @i", ("@i", id)))[0];
            var (roleV2, roleV3) = (V(t["role"]), V(n["r"]));
            var (nomV2, nomV3) = (V((await Lire(b.Rig, "SELECT INSTN_NOM_COURANT n FROM INSTANCE WHERE INSTN_ID_INSTN = @n", ("@n", t["n"])))[0]["n"]), V((await Lire(b.Greffe, "SELECT INSTN_NOM_COURANT n FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @n", ("@n", n["i"])))[0]["n"]));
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
                ("article", "SELECT a.ARTUT_CODE_ARTICLE, a.ARTUT_QUANTITE, a.ARTUT_PRIX_UHT, a.ARTUT_TAUX_TVA, a.ARTUT_MONTANT_TTC, a.ARTUT_LIBELLE, a.ARTUT_COMMENTAIRE, a.ARTUT_ID_AFFRE, a.ARTUT_MONTANT_INPI, a.ARTUT_MONTANT_BODACC, a.ARTUT_MONTANT_AUTRE, c.CLIEN_ABREGE client, (SELECT x.ARTUT_CODE_ARTICLE FROM ARTICLE_UTILISE x WHERE x.ARTUT_ID_ARTUT = a.ARTUT_ID_TITRE_LIE) titre FROM ARTICLE_UTILISE a JOIN CLIENT c ON c.CLIEN_ID_CLIEN = a.ARTUT_ID_CLIEN WHERE a.ARTUT_NUM_DEMANDE = @d ORDER BY a.ARTUT_ID_ARTUT",
                            "SELECT a.ARTUT_CODE_ARTICLE, a.ARTUT_QUANTITE, a.ARTUT_PRIX_UHT, a.ARTUT_TAUX_TVA, a.ARTUT_MONTANT_TTC, a.ARTUT_LIBELLE, a.ARTUT_COMMENTAIRE, a.ARTUT_ID_AFFRE, a.ARTUT_MONTANT_INPI, a.ARTUT_MONTANT_BODACC, a.ARTUT_MONTANT_AUTRE, c.Abrege client, (SELECT x.ARTUT_CODE_ARTICLE FROM v2.ARTICLE_UTILISE x WHERE x.ARTUT_ID_ARTUT = a.ARTUT_ID_TITRE_LIE) titre FROM v2.ARTICLE_UTILISE a JOIN rec.Client c ON c.Id = a.ARTUT_ID_CLIEN WHERE a.ARTUT_NUM_DEMANDE = @d ORDER BY a.ARTUT_ID_ARTUT"),
                ("facture", $"SELECT FACTU_MONTANT_TTC, FACTU_MONTANT_TVA, FACTU_REFERENCES_CLIENT, FACTU_COMMENTAIRE, FACTU_ALATTENTION, FACTU_DESIGNATION_FACTURATION, FACTU_LIGNE_ADRESSE_FACTURATION, FACTU_SUITE_ADRESSE_FACTURATION, FACTU_CODE_POSTAL_FACTURATION, FACTU_LOCALITE_POSTALE_FACTURATION, FACTU_TYPE_PIECE FROM FACTURE WHERE FACTU_NUMERO_FACTURE = '{V(t["facture"])}'",
                            "SELECT FACTU_MONTANT_TTC, FACTU_MONTANT_TVA, FACTU_REFERENCES_CLIENT, FACTU_COMMENTAIRE, FACTU_ALATTENTION, FACTU_DESIGNATION_FACTURATION, FACTU_LIGNE_ADRESSE_FACTURATION, FACTU_SUITE_ADRESSE_FACTURATION, FACTU_CODE_POSTAL_FACTURATION, FACTU_LOCALITE_POSTALE_FACTURATION, FACTU_TYPE_PIECE FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @d"),
                ("événement", Evenement("dbo."), Evenement("v2.")),
                ("édition", Editions("dbo."), Editions("v2.")),
                ("pièce classée", Piece("dbo.", piece), Piece("v2.", piece)),
                ("demande", "SELECT DMND_FACTURE, (SELECT COUNT(*) FROM DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = DMND_ID_DMND AND DSSDM_CODE_SEQUENCEUR = '2J') dossiers, (SELECT COUNT(*) FROM LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = DMND_ID_DMND AND LRPGN_ETAT_DEMANDE_SORTIE = 'V') validations FROM DEMANDE WHERE DMND_NUM_DEMANDE = @d",
                            "SELECT DMND_FACTURE, (SELECT COUNT(*) FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = DMND_ID_DMND AND DSSDM_CODE_SEQUENCEUR = '2J') dossiers, (SELECT COUNT(*) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = DMND_ID_DMND AND LRPGN_ETAT_DEMANDE_SORTIE = 'V') validations FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @d"),
            })
            {
                var attendues = await Lire(b.Rig, v2, ("@d", t["num"]), ("@n", t["n"]), ("@dm", t["d"]), ("@le", le.Date));
                var ecrites = await Lire(b.Greffe, v3, ("@d", t["num"]), ("@n", n["i"]), ("@dm", t["d"]), ("@le", le.Date));
                if (attendues.Count != ecrites.Count) { ecart = true; ecarts[$"{quoi} : nombre"] = ecarts.GetValueOrDefault($"{quoi} : nombre") + 1; details.Add($"{id} {quoi} : {attendues.Count} ligne(s) dans RIG v2, {ecrites.Count} dans la V3"); }
                for (var k = 0; k < Math.Min(attendues.Count, ecrites.Count); k++)
                {
                    lignes++;
                    var differentes = attendues[k].Keys.Where(c => Net(V(attendues[k][c])) != Net(V(ecrites[k][c])) && Commun(attendues[k][c], roleV2, nomV2) != Commun(ecrites[k][c], roleV3, nomV3)).ToList();
                    if (facturePlusTard) differentes.Remove("DMND_FACTURE");
                    // Un article sans prix saisi a la main (ER00001 « DIVERS ») : 0 euro des deux cotes, RIG v2 garde le taux de 20 %, la V3 ecrit 0 comme pour 35 575 articles nuls sur 36 073.
                    if (quoi == "article" && V(attendues[k]["ARTUT_PRIX_UHT"]) == "0.00" && differentes.Remove("ARTUT_TAUX_TVA")) tauxNuls++;
                    if (reclassee && quoi == "pièce classée") differentes.RemoveAll(c => c is "VGIDX_LIBELLE" or "VGIDX_DATE_RECEPTION" or "VGIDX_NOM_DEPOSANT" or "VGIDX_ORIGINE" || c.StartsWith("VGIDX_NB", StringComparison.Ordinal) || c.StartsWith("VGIDX_TAILLE", StringComparison.Ordinal) || c.StartsWith("VGIDX_HAUTEUR", StringComparison.Ordinal));
                    if (differentes.Count == 0) { egales++; continue; }
                    ecart = true;
                    foreach (var c in differentes)
                    {
                        ecarts[$"{quoi} : {c}"] = ecarts.GetValueOrDefault($"{quoi} : {c}") + 1;
                        details.Add(Environment.GetEnvironmentVariable("RIGV3_BANC_VALEURS") == "1" ? $"{id} {quoi} {k + 1} {c} : « {V(attendues[k][c])} » / « {V(ecrites[k][c])} »" : $"{id} {quoi} {k + 1} {c}");
                    }
                }
            }
            if (!ecart) sansEcart++;
        }
        foreach (var d in details.Take(nombre == 0 ? 400 : 200)) Console.WriteLine("       " + d);
        foreach (var r in refus) Console.WriteLine("       REFUS " + r);
        Console.WriteLine("       écarts : " + (ecarts.Count == 0 ? "aucun" : string.Join(", ", ecarts.Select(e => $"{e.Key} ×{e.Value}"))));
        Exiger(faits == tires.Count, $"{faits}/{tires.Count} enrôlements acceptés{(refus.Count == 0 ? "" : $" ; refusés : {refus.Count}")}");
        Exiger(sansEcart >= tires.Count * 0.9, $"{sansEcart}/{tires.Count} acceptations sans aucun écart ; {egales}/{lignes} lignes égales (articles, facture, événements, éditions, pièce classée, demande) ; {reelles} pièce(s) réelle(s) mesurée(s), {reclassees} reclassée(s) depuis par RIG v2, {corriges} nom(s) corrigé(s) par l'agent sur la facture, {tauxNuls} taux de TVA d'un article à 0 €");
        Exiger(articlesProposes >= tires.Count * 0.8, $"articles proposés par la V3 = ceux que l'agent a facturés : {articlesProposes}/{tires.Count} ; client proposé = le sien : {clientsProposes}/{tires.Count}");

        static string Evenement(string s) => $"SELECT EVNPR_CODE_EVE_PRO, EVNPR_NUM_ORDRE, EVNPR_DATE, EVNPR_TYPE_EVE_PRO, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_AVEC_PIECE_NUMERISE, EVNPR_NATURE_DOC_GED, EVNPR_TYPE_DEPOSANT_GED, EVNPR_ID_DEPOSANT_GED, EVNPR_NOM_DEPOSANT_GED, EVNPR_TEXTE FROM {s}EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE <= (SELECT 1 + COUNT(*) FROM {s}DEMANDE_EDITION WHERE DMNED_ID_DMND = @dm AND DMNED_CODE_MAQUETTE LIKE '%DEM_PROVISION') ORDER BY EVNPR_NUM_ORDRE";
        static string Editions(string s) => $"SELECT DMNED_CODE_MAQUETTE, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_SOURCE, DMNED_CODE_ENTITE_DESTINATAIRE, DMNED_TYPE_DESTINATAIRE, DMNED_MEDIA, DMNED_TYPE_GENERATION, DMNED_CODE_PROCESSUS, DMNED_NOMBRE_EXEMPLAIRE, DMNED_IMPRESSION, DMNED_READ_ONLY, DMNED_GROUPAGE_AUTOMATIQUE, DMNED_DESIGNATION_DESTINATAIRE, DMNED_PARAMETRE_GENERATION, DMNED_LIBELLE_SOURCE, DMNED_RECTO_VERSO, DMNED_ENVOI_PAR_MAIL, DMNED_ENVOI_AU_COFFRE FROM {s}DEMANDE_EDITION WHERE DMNED_ID_DMND = @dm AND CONVERT(date, DMNED_DATE_CREATION) = @le ORDER BY CASE WHEN DMNED_CODE_MAQUETTE LIKE 'FACT%' THEN 2 WHEN DMNED_CODE_MAQUETTE LIKE '%PLACET' THEN 0 ELSE 1 END, DMNED_ID_DMNED";
        static string Piece(string s, string mesures) => $"SELECT VGIDX_LIBELLE, VGIDX_EXTENSION, VGIDX_DATE_RECEPTION, VGIDX_NATURE_DOC, VGIDX_ID_DEPOSANT, VGIDX_NOM_DEPOSANT, VGIDX_TYPE_DEPOSANT, VGIDX_TYPE_ENTITE, VGIDX_ETAT, VGIDX_ORIGINE, VGIDX_GUID_DOSSIER{mesures} FROM {s}VIDIGED_INDEX JOIN {s}EVENEMENT_PROCEDURE ON EVNPR_ID_EVNPR = VGIDX_ID_EVNPR WHERE EVNPR_ID_INSTN = @n AND EVNPR_NUM_ORDRE = 1";
    }
}
