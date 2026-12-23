using System.Globalization;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER UNE VRAIE MODIFICATION DE RIG v2 (MB1, MD1) DANS LA V3 (lot 4 du plan-9ec7f16d, 23/12/2026) : le jeu a soi porte le dossier d'APRES la
/// formalite. Il est donc remis dans son etat d'AVANT -- les dirigeants entres sont retires, ceux partis reviennent, l'ancien capital, l'ancienne
/// adresse et l'ancienne denomination se relisent dans le texte des mentions de RIG v2 --, la demande est reposee, la meme saisie est jouee par la
/// route du serveur, puis ce que l'action a ecrit des deux cotes est compare ligne a ligne, comme une immatriculation (RejouerFormalite.cs).
/// COMPARE : seulement les lignes de l'ACTION (un dossier a vecu depuis). Une table que la source n'a pas pour cette demande (facture, editions d'une
/// copie partielle) est dite « non comparee », jamais passee sous silence. Un evenement que l'outil ne sait pas defaire l'arrete.
/// LOT 1 DU PLAN-30d57fd7 (23/12/2026) : tous les evenements que l'ecran inscrit, la deuxieme action des beneficiaires, l'inscrit PM, les etablissements et leurs
/// activites, la facture, les editions et le detail de l'annonce. La source est la copie V2 du jeu a soi (JeuDeDemandes.cs), qui porte ces demandes entieres ; les
/// lignes du dossier reprennent leur etat d'avant a chaque rejeu (RemettreAsync) : la meme demande se rejoue autant de fois qu'on veut.
/// NE SE COMPARE PAS : les frais d'une reclamation (RCREJ), que la demande reposee n'a pas eue ; les tables BODACC, FACTURE en portent la note.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string LesDirigeants = "(SELECT DRGNT_ID_DRGNT FROM {DIRIGEANT} WHERE DRGNT_ID_ACTRC = @a)", LesAnnonces = "(SELECT ACTRC_ID_BDCRC FROM {ACTION_RCS} WHERE ACTRC_ID_ACTRC = @a)",
                         LesEtablissements = "{ETABLISSEMENT} WHERE ETBLS_ID_DSRCS = @s AND (ETBLS_ID_ACTRC = @a OR ETBLS_ID_ACTRC_FIN = @a)",
                         BenefDuJour = "BENEF_ID_DSRCS = @s AND (BENEF_CREATE_DATE >= @j AND BENEF_CREATE_DATE < DATEADD(day, 1, @j) OR BENEF_DATE_MODIFICATION >= @j AND BENEF_DATE_MODIFICATION < DATEADD(day, 1, @j))";

    private static readonly Table[] TablesModification =
    [
        // L'ordre des evenements et des mentions est celui de la saisie de l'agent : ils se comparent par leur code.
        .. Tables.Select(t => t.Nom switch
        {
            "EVENEMENT_RCS" => t with { Ordre = "EVNRC_CODE_EVENEMENT_RCS" }, "MENTION_OBSERVATION" or "OBSERVATION_RCS" => t with { Ordre = "MNTOB_CODE_MENTION" }, "ARTICLE_UTILISE" => t with { Ordre = "SUBSTRING(ARTUT_CODE_ARTICLE, 4, 20), ARTUT_QUANTITE" }, _ => t,
        }).Where(t => t.Nom is "DEMANDE" or "ACTION_RCS" or "EVENEMENT_RCS" or "INSCRIPTION_RCS" or "DEPOT_RCS" or "ACTE_DEPOSE" or "MENTION_OBSERVATION" or "INSCRIT_PM"
            or "OBSERVATION_RCS" or "CAPITAL" or "BODACC" or "FACTURE" or "ARTICLE_UTILISE" or "LIGNE_EDITION"),
        Meme("DOSSIER_RCS", "DSSRC_ID_DSRCS = @s", "DSSRC_NUM_GESTION"),
        Meme("DIRIGEANT", "DRGNT_ID_ACTRC = @a", "DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_MODIF_DIRIGEANT_CFE, DRGNT_NUM_ORDRE, DRGNT_ID_ADRBS"),
        Meme("DIRIGEANT_PP", "DRGPP_ID_DRGNT IN " + LesDirigeants, "DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_ID_DRGPP"),
        Meme("DIRIGEANT_PM", "DRGPM_ID_DRGNT IN " + LesDirigeants, "DRGPM_DENOMINATION_USAGE, DRGPM_ID_DRGPM"),
        Meme("CASIER_JUDICIAIRE", "CSRJD_ID_ACTRC = @a", "CSRJD_PATRONYME, CSRJD_PRENOMS_ETAT_CIVIL"),
        Meme("ETABLISSEMENT", LesEtablissements[(LesEtablissements.IndexOf("WHERE", StringComparison.Ordinal) + 6)..], "ETBLS_TYPE_ADRESSE, ETBLS_ID_ETBLS"),
        Meme("ACTIVITE", $"ACTVT_ID_DSRCS = @s OR ACTVT_ID_ACTVT IN (SELECT ETBLS_ID_ACTVT FROM {LesEtablissements})", "ACTVT_ID_DSRCS, CONVERT(varchar(400), ACTVT_ACTIVITE_DECLAREE), ACTVT_ID_ACTVT"),
        Meme("BENEFICIAIRE_EFFECTIF", BenefDuJour, "BENEF_PATRONYME, BENEF_PRENOM_ETAT_CIVIL"),
        Meme("BEN_EFFEC_MODAL_CTRL", $"BENMC_ID_BENEF IN (SELECT BENEF_ID_BENEF FROM {{BENEFICIAIRE_EFFECTIF}} WHERE {BenefDuJour})", "BENMC_ID_BENEF"),
        Meme("ENTOURAGE", "ENTRG_ID_INSPM IN (SELECT INSPM_ID_INSPM FROM {INSCRIT_PM} WHERE INSPM_ID_DSRCS = @s) AND ENTRG_ROLE_ENTOURAGE = 'ASU'", "ENTRG_ID_ENTRG"),
        Meme("EXERCICE", "EXRCC_ID_DSRCS = @s", "EXRCC_DATE_CLOTURE"),
        Meme("BODACC_RCS_XML", "BDCRCX_ID_BDCRC IN " + LesAnnonces, "BDCRCX_ID_BDCRCX"),
        Meme("BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM {BODACC_RCS_XML} WHERE BDCRCX_ID_BDCRC IN " + LesAnnonces + ")", "CONVERT(varchar(400), BDCRCXD_ADMINISTRATION)"),
    ];

    private static readonly string[] SansDonnee = ["MSTA", "CPAR", "DONA", "DEVO", "PART", "APPO", "RMAND", "PERT", "RECP", "SUBST", "SUBRP", "RLUNI", "UNIRL", "NAGE", "PROR", "MORCA", "MORAP", "REPAC", "ATIT"],
        AvecEtape = ["DSTE", "ASCI", "CAC", "DOMID", "RUEDI", "CAPI", "DENO", "TSSEP", "CESM", "DISS", "FORM", "MACTM", "SIGL", "EXER", "DURE", "PEXE", "TUPA", "OCDOM", "AACT", "SACT", "AACTS", "ENSE", "NOCOM", "SNCOM",
                     "MDDA", "RUE", "TETS", "TSSM", "OETSC", "FETS", "DACR", "MBE", "BEFH", "BEF"];

    /// <summary>Les tables d'un dossier que l'ecran modifie et qui sont encore celles de RIG v2 : leur cle, et les lignes du dossier (@s ; {0} : ses inscrits).</summary>
    private static readonly (string Table, string Cle, string Filtre)[] LignesDuDossier =
    [
        ("ETABLISSEMENT", "ETBLS_ID_ETBLS", "ETBLS_ID_DSRCS = @s"), ("ACTIVITE", "ACTVT_ID_ACTVT", "ACTVT_ID_DSRCS = @s"), ("ENTOURAGE", "ENTRG_ID_ENTRG", "ENTRG_ID_INSPM IN ({0})"),
    ];
    private const string InscritsV2 = "SELECT INSPM_ID_INSPM FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS = @s", InscritsV3 = "SELECT IdInscrit FROM rcs.InscritMoral WHERE IdDossier = @s";

    /// <summary>Celles du modele neuf, une table visee avant celle qui la vise. Une ligne de RIG v2 s'y decoupe (qui il est, ce qu'il fait) : elles ne se relisent pas dans la
    /// copie V2, mais dans la photo prise au premier rejeu du dossier (schema « rejeu » de SA copie V3).</summary>
    private static readonly (string Table, string Cle, string Filtre)[] LignesNeuves =
    [
        ("Identite", "Id", "Id IN (SELECT IdIdentite FROM rcs.Dossier WHERE Id = @s UNION SELECT IdIdentite FROM rcs.DossierMorale WHERE IdDossier = @s)"), ("Dossier", "Id", "Id = @s"),
        ("DossierMorale", "IdDossier", "IdDossier = @s"), ("Dirigeant", "Id", "IdDossier = @s"), ("RepresentantPermanent", "Id", "IdDirigeant IN (SELECT Id FROM rcs.Dirigeant WHERE IdDossier = @s)"),
        ("BeneficiaireEffectif", "Id", "IdDossier = @s"), ("BeneficiaireEffectifVersion", "Id", "IdBeneficiaireEffectif IN (SELECT Id FROM rcs.BeneficiaireEffectif WHERE IdDossier = @s)"),
    ];

    /// <summary>Le dossier de SA copie V3 redevient celui d'avant le premier rejeu : les lignes qu'un rejeu precedent a creees partent, celles qu'il a retirees reviennent, les autres reprennent leurs valeurs.</summary>
    private static async Task RemettreAsync(SqlConnection v2, SqlConnection v3, int dossier)
    {
        foreach (var (table, cle, filtre) in LignesDuDossier.Reverse())
        {
            var source = await LireAsync(v2, $"SELECT * FROM dbo.{table} WHERE {string.Format(CultureInfo.InvariantCulture, filtre, InscritsV2)}", ("@s", dossier));
            var ids = source.Count == 0 ? "0" : string.Join(", ", source.Select(l => T(l, cle)));
            await ExecuterSqlAsync(v3, $"DELETE FROM v2.{table} WHERE {string.Format(CultureInfo.InvariantCulture, filtre, InscritsV3)} AND {cle} NOT IN ({ids})", ("@s", dossier));
            var colonnes = (await LireAsync(v3, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_identity = 0 AND is_computed = 0", ("@t", "v2." + table))).Select(c => T(c, "name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var l in source)
            {
                var valeurs = l.Where(c => colonnes.Contains(c.Key) && !c.Key.Equals(cle, StringComparison.OrdinalIgnoreCase)).ToList();
                await ExecuterSqlAsync(v3, $"UPDATE v2.{table} SET {string.Join(", ", valeurs.Select((c, i) => $"{c.Key} = @v{i}"))} WHERE {cle} = @id", [.. valeurs.Select((c, i) => ($"@v{i}", c.Value)), ("@id", l[cle])]);
            }
        }
        await ExecuterSqlAsync(v3, "IF SCHEMA_ID('rejeu') IS NULL EXEC ('CREATE SCHEMA rejeu')");
        foreach (var (table, _, _) in LignesNeuves)
            // fix-ok: la photo heritait du compteur automatique de Id (SELECT INTO le recopie), et l'INSERT qui la remplit etait refuse ; un UNION ALL ne le recopie pas.
            await ExecuterSqlAsync(v3, $"IF OBJECT_ID('rejeu.{table}') IS NULL SELECT TOP (0) 1 AS DossierRejoue, t.* INTO rejeu.{table} FROM rcs.{table} AS t UNION ALL SELECT TOP (0) 1, t.* FROM rcs.{table} AS t");
        if ((await LireAsync(v3, "SELECT 1 AS n FROM rejeu.Dossier WHERE DossierRejoue = @s", ("@s", dossier))).Count == 0)
        {
            // Le dossier en dernier : une photo coupee en route se reprend.
            foreach (var (table, _, filtre) in LignesNeuves.OrderBy(l => l.Table == "Dossier"))
                await ExecuterSqlAsync(v3, $"DELETE FROM rejeu.{table} WHERE DossierRejoue = @s; INSERT INTO rejeu.{table} SELECT @s, t.* FROM rcs.{table} AS t WHERE {filtre.Replace("Id IN (SELECT IdIdentite", "t.Id IN (SELECT IdIdentite", StringComparison.Ordinal)}", ("@s", dossier));
        }
        else
        {
            await ExecuterSqlAsync(v3, """
                UPDATE rcs.BeneficiaireEffectif SET IdDirigeant = NULL WHERE IdDossier = @s;
                UPDATE v SET IdDirigeant = NULL FROM rcs.BeneficiaireEffectifVersion AS v JOIN rcs.BeneficiaireEffectif AS b ON b.Id = v.IdBeneficiaireEffectif WHERE b.IdDossier = @s;
                DELETE FROM rcs.BeneficiaireEffectif WHERE IdDossier = @s AND Id NOT IN (SELECT Id FROM rejeu.BeneficiaireEffectif WHERE DossierRejoue = @s);
                DELETE FROM rcs.RepresentantPermanent WHERE IdDirigeant IN (SELECT Id FROM rcs.Dirigeant WHERE IdDossier = @s) AND Id NOT IN (SELECT Id FROM rejeu.RepresentantPermanent WHERE DossierRejoue = @s);
                DELETE FROM rcs.Dirigeant WHERE IdDossier = @s AND Id NOT IN (SELECT Id FROM rejeu.Dirigeant WHERE DossierRejoue = @s);
                UPDATE rcs.Identite SET EstCourante = 0 WHERE IdPersonne IN (SELECT IdPersonne FROM rejeu.Identite WHERE DossierRejoue = @s)
                """, ("@s", dossier));
            foreach (var (table, cle, _) in LignesNeuves)
            {
                var colonnes = await LireAsync(v3, "SELECT name, is_identity FROM sys.columns WHERE object_id = OBJECT_ID(@t) AND is_computed = 0", ("@t", "rcs." + table));
                var (noms, automatique) = (colonnes.Select(c => T(c, "name")).ToList(), colonnes.Any(c => Vrai(c["is_identity"])));
                await ExecuterSqlAsync(v3, $"""
                    UPDATE t SET {string.Join(", ", noms.Where(c => c != cle).Select(c => $"{c} = s.{c}"))} FROM rcs.{table} AS t JOIN rejeu.{table} AS s ON s.{cle} = t.{cle} WHERE s.DossierRejoue = @s;
                    {(automatique ? $"SET IDENTITY_INSERT rcs.{table} ON;" : "")}
                    INSERT INTO rcs.{table} ({string.Join(", ", noms)}) SELECT {string.Join(", ", noms)} FROM rejeu.{table} AS s WHERE s.DossierRejoue = @s AND NOT EXISTS (SELECT 1 FROM rcs.{table} AS t WHERE t.{cle} = s.{cle});
                    {(automatique ? $"SET IDENTITY_INSERT rcs.{table} OFF;" : "")}
                    """, ("@s", dossier));
            }
        }
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS = @s", ("@s", dossier))).Single();
        await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EtatDossier = @e, DateCessation = @c, DateFormaliteCessation = @f, DateRadiation = @r, EstSansActivite = @a WHERE Id = @s; DELETE FROM rcs.Mention WHERE IdDossier = @s AND IdV2 IS NULL",
            ("@e", d["DSSRC_ETAT_DOSSIER"]), ("@c", d["DSSRC_DATE_CESSATION"]), ("@f", d["DSSRC_DATE_FORMALITE_CESS"]), ("@r", d["DSSRC_DATE_RADIATION"]), ("@a", d.GetValueOrDefault("DSSRC_SANS_ACTIVITE") ?? false), ("@s", dossier));
    }

    private static async Task<int> ModificationAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int dossier, string code, string adresse, string greffe,
                                                     string compte, TextWriter sortie)
    {
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]), ("@b", d["DMND_ID_ACTION_2"]), ("@n", d["DMND_NUM_DEMANDE"]), ("@j", _jourSource));
        var evenements = await Q("SELECT * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE");
        string Code(Dictionary<string, object?> e) => T(e, "EVNRC_CODE_EVENEMENT_RCS");
        if (evenements.Select(Code).Except([.. SansDonnee, .. AvecEtape]).ToList() is { Count: > 0 } || evenements.Count == 0)
        {
            sortie.WriteLine($"Refuse : {code} {d["DMND_ID_DMND"]} porte des evenements que l'outil ne sait pas defaire ({string.Join(", ", evenements.Select(Code))}).");
            return 2;
        }
        await RemettreAsync(v2, v3, dossier);
        // Les casiers d'essais du jeu partage dont l'action a disparu au reimport : ils pointeraient l'action que ce rejeu cree.
        await ExecuterSqlAsync(v3, "UPDATE v2.CASIER_JUDICIAIRE SET CSRJD_ID_ACTRC = NULL WHERE CSRJD_ID_ACTRC > (SELECT MAX(Id) FROM rcs.Action)");
        // Les anciennes valeurs, dans le texte des mentions de RIG v2.
        var mentions = (await Q("SELECT MNTOB_CODE_MENTION, OBSRC_TEXTE_MENTION, MNTOB_DIFFUSABLE FROM dbo.MENTION_OBSERVATION JOIN dbo.OBSERVATION_RCS ON OBSRC_ID_OBSRC = MNTOB_ID_OBSRC WHERE MNTOB_ID_ACTRC = @a"))
            .GroupBy(m => T(m, "MNTOB_CODE_MENTION")).ToDictionary(g => g.Key, g => g.First());
        var textes = mentions.ToDictionary(m => m.Key, m => T(m.Value, "OBSRC_TEXTE_MENTION"));
        string Entre(string mention, string motif) => Regex.Match(textes.GetValueOrDefault(mention, ""), motif, RegexOptions.Singleline) is { Success: true } m ? m.Groups[1].Value.Trim() : "";
        var coches = evenements.Select(Code).ToHashSet();
        var action = (await Q("SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a")).Single();
        var s = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Demande reçue › Date d'arrivée"] = Jour(DateTime.Today - (_jourSource - ((DateTime)action["ACTRC_DATE_ARRIVEE"]!).Date)),
            ["Dirigeants › Modification des dirigeants (DSTE)"] = coches.Contains("DSTE") ? "true" : "", ["Dirigeants › Modification des associés (ASCI)"] = coches.Contains("ASCI") ? "true" : "",
            ["Dirigeants › Modification des commissaires aux comptes (CAC)"] = coches.Contains("CAC") ? "true" : "",
            ["Actes déposés › Actes déposés"] = Grille((await Q("SELECT * FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a) ORDER BY ACTDP_NUM_ORDRE"))
                .Select(a => new Dictionary<string, string> { ["Pièce"] = T(a, "ACTDP_ABREGE_PIECE"), ["Date de l'acte"] = JourFr(a["ACTDP_DATE"]), ["Nature"] = T(a, "ACTDP_NATURE_ACTE"), ["Forme"] = T(a, "ACTDP_FORME_PIECE") }).ToList()),
            ["Actes déposés › Sans dépôt d'actes"] = action["ACTRC_ID_DPTRC"] is null ? "true" : "",
        };
        // La date d'effet commune ; un evenement qui en a une autre, ou dont l'agent a change le texte, la porte dans « Autres évènements ».
        var effets = evenements.Where(e => e["EVNRC_DATE_EFFET"] is not null).ToList();
        var effet = effets.Count == 0 ? _jourSource : (DateTime)(effets.FirstOrDefault(e => Code(e) is not ("DSTE" or "ASCI" or "CAC")) ?? effets[0])["EVNRC_DATE_EFFET"]!;
        s["Évènements › Date d'effet"] = Jour(effet);
        // La date d'entree ou de sortie des personnes, qui peut n'etre pas celle de l'evenement (6960743 : 28/07/2025, evenement du 19/01/2026).
        var personne = (await Q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_ACTRC = @a ORDER BY CASE WHEN DRGNT_MODIF_DIRIGEANT_CFE = 'M' THEN 1 ELSE 0 END, DRGNT_ID_DRGNT")).Select(g => g["DRGNT_SUPPRIM_DATE_FIN"] ?? g["DRGNT_DATE_EFFET_MODIF"]).FirstOrDefault(x => x is not null);
        var effetPersonnes = coches.Overlaps(["DSTE", "ASCI", "CAC"]) ? personne as DateTime? ?? (DateTime?)evenements.First(e => Code(e) is "DSTE" or "ASCI" or "CAC")["EVNRC_DATE_EFFET"] : null;
        s["Dirigeants › Date d'effet, si elle diffère"] = Jour(effetPersonnes);

        await DirigeantsAsync(v2, v3, Q, s, textes, coches, sortie);
        await SocieteAvantAsync(v3, Q, s, Entre, coches, dossier, effet);
        await EtablissementsAvantAsync(v2, v3, Q, s, Entre, evenements, coches, dossier, sortie);
        await BeneficiairesAvantAsync(v2, v3, Q, s, d, coches, dossier);
        s["Éditions › Sans annonce BODACC"] = action["ACTRC_ID_BDCRC"] is null ? "true" : "";
        s["Facturation › Client à facturer"] = T((await LireAsync(v3, """
            SELECT TOP (1) c.Abrege FROM rec.Client AS c WHERE c.Statut = 'A' AND c.Type = 'D' AND NULLIF(c.Abrege, '') IS NOT NULL
              AND EXISTS (SELECT 1 FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1) ORDER BY c.Id DESC
            """)).Single(), "Abrege");
        // Le rang des mentions suit celles du dossier : celles de cette action et des suivantes n'existaient pas encore.
        await ExecuterSqlAsync(v3, "UPDATE rcs.Mention SET Ordre = 0 WHERE IdDossier = @s AND Ordre >= (SELECT MIN(Ordre) FROM rcs.Mention WHERE IdAction = @a)", ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]));
        // Le texte que l'agent a change a la main se ressaisit : l'essai a blanc (Vérifier) n'ecrit rien, le texte de RIG v2 est donne quand il n'est pas celui du code.
        var defauts = (await LireAsync(v3, "SELECT Code, TexteParDefaut, EstDiffusableKbis FROM rcs.TypeMention")).ToDictionary(m => T(m, "Code"));
        string Diffusee(string c) => mentions.TryGetValue(c, out var m) && Vrai(m["MNTOB_DIFFUSABLE"]) != Vrai(defauts.GetValueOrDefault(c)?["EstDiffusableKbis"]) ? Vrai(m["MNTOB_DIFFUSABLE"]) ? "oui" : "non" : "";
        s["Autres évènements › Autres évènements"] = Grille(evenements.Where(e => Code(e) is not ("MBE" or "BEFH" or "BEF"))
            .Select(e => (e, Libre: TexteLibre(T(defauts.GetValueOrDefault(Code(e)) ?? [], "TexteParDefaut"), textes.GetValueOrDefault(Code(e))), Diffusion: Diffusee(Code(e)),
                AutreDate: e["EVNRC_DATE_EFFET"] is DateTime sienne && (Code(e) is "DSTE" or "ASCI" or "CAC" ? sienne != effetPersonnes : sienne != effet)))
            .Where(x => SansDonnee.Contains(Code(x.e)) || x.Libre is not null || x.AutreDate || x.Diffusion.Length > 0)
            .Select(x => new Dictionary<string, string> { ["Évènement"] = Code(x.e), ["Date d'effet"] = JourFr(x.e["EVNRC_DATE_EFFET"]), ["Texte de la mention"] = x.Libre ?? "", ["Diffusée sur l'extrait (oui ou non)"] = x.Diffusion })
            .DistinctBy(l => l["Évènement"]).ToList());

        var occulteRepris = s.Remove("#occulte repris");
        var numero = await PoserDemandeAsync(v3, d, code, dossier, s);
        await ExecuterSqlAsync(v3, "UPDATE v2.DEMANDE SET DMND_LIBELLE = @l, DMND_LIBELLE_ECRAN = @le, DMND_ETAT_PROSS = @ep, DMND_EDITION = @ed, DMND_ID_ADRBS = @ad, DMND_ID_DSRCS = @s, DMND_DATE_CREATION = DATEADD(day, -@j, GETDATE()) WHERE DMND_NUM_DEMANDE = @n", ("@s", dossier), ("@n", numero),
            // Ce que l'arrivee pose, pas la validation : libelles, etat du processus, adresse de l'expediteur (demandes du comptoir).
            ("@l", d["DMND_LIBELLE"]), ("@le", d["DMND_LIBELLE_ECRAN"]), ("@ep", d["DMND_ETAT_PROSS"]), ("@ed", d["DMND_EDITION"]), ("@ad", d["DMND_ID_ADRBS"]),
            ("@j", (_jourSource - Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date).Days));
        await ExecuterSqlAsync(v3, "UPDATE rcs.Action SET EtatAction = @e WHERE Id = (SELECT DMND_ID_ACTRC FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n)", ("@e", action["ACTRC_ETAT_ACTION"]), ("@n", numero));
        s["Demande reçue › N° de la demande"] = numero;
        foreach (var vide in s.Where(v => v.Value.Length == 0).Select(v => v.Key).ToList()) s.Remove(vide);
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", compte);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_MB1"), new GesteEcran(TypeGeste.Creer, [], s), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        sortie.WriteLine($"{code} {d["DMND_ID_DMND"]} ({string.Join(" + ", evenements.Select(Code))}{(d["DMND_ID_ACTION_2"] is null ? "" : " + beneficiaires")}) -> PROC_MB1, demande {numero} : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync());
        var ecrite = (await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n", ("@n", numero))).Single();
        if (!reponse.IsSuccessStatusCode || T(ecrite, "DMND_ETAT_DEMANDE") != "V") { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }

        var (ecarts, nonComparees, notes) = (0, new List<string>(), new List<string>());
        // Le prix HT de chaque article en V2 : une facture d'avant le tarif courant (44 a 44,48, la taxe BODACC a 116) se compare aux articles et quantites pres.
        async Task<string> TarifAsync(SqlConnection cn, string schema, object? n) => string.Join(";", (await LireAsync(cn, $"SELECT * FROM {schema}.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n", ("@n", n)))
            .Select(a => $"{T(a, "ARTUT_CODE_ARTICLE").Split('-', 2)[^1]} {T(a, "ARTUT_PRIX_UHT")} {(Convert.ToDecimal(a["ARTUT_MONTANT_BODACC"] ?? 0m, CultureInfo.InvariantCulture)):0.00}").Distinct().Order());
        // La reclamation que RIG v2 a facturee avec la validation (RCREJ et son acte 1) : la demande reposee n'en a pas eu, la facture se compare sans elle.
        var reclamation = (await Q("SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n")).Any(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCREJ", StringComparison.Ordinal));
        // Une demande arrivee avant le 02/03/2026 se facture au tarif d'avant (24-) : les memes articles, les memes quantites, d'autres prix.
        var autreTarif = (await Q("SELECT * FROM dbo.ARTICLE_UTILISE WHERE ARTUT_NUM_DEMANDE = @n")).Any(a => T(a, "ARTUT_CODE_ARTICLE").StartsWith("24-", StringComparison.Ordinal));
        if (!autreTarif)
        {
            var (x, y) = (Prix(await TarifAsync(v2, "dbo", d["DMND_NUM_DEMANDE"])), Prix(await TarifAsync(v3, "v2", numero)));
            autreTarif = x.Any(p => y.TryGetValue(p.Key, out var autre) && autre != p.Value);
        }
        static Dictionary<string, string> Prix(string tarif) => tarif.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(' ', 2)).DistinctBy(l => l[0]).ToDictionary(l => l[0], l => l[1]);
        if (autreTarif) notes.Add("le tarif a change depuis la demande : articles, quantites et taux compares, pas les prix");
        foreach (var t in TablesModification)
        {
            var (avant, apres) = (await LignesAsync(v2, t.V2, t.Ordre, d, _jourSource), await LignesAsync(v3, t.V3, t.Ordre, ecrite, DateTime.Today));
            if (t.Nom == "ARTICLE_UTILISE" && reclamation)
            {
                var frais = avant.Where(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCREJ", StringComparison.Ordinal)).ToList();
                avant.RemoveAll(frais.Contains);
                if (avant.FirstOrDefault(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-1", StringComparison.Ordinal) && T(a, "ARTUT_QUANTITE") == T(frais[0], "ARTUT_QUANTITE")) is { } acte) avant.Remove(acte);
                // La relance des beneficiaires (RCSBEN « Relance pour les bénéficiaires effectifs », son acte 1 et sa lettre 801) : des frais d'avant la validation, comme la reclamation.
                if (avant.FirstOrDefault(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith("-RCSBEN", StringComparison.Ordinal)) is { } relance)
                {
                    avant.Remove(relance);
                    foreach (var fin in new[] { "-1", "801" }) if (avant.LastOrDefault(a => T(a, "ARTUT_CODE_ARTICLE").EndsWith(fin, StringComparison.Ordinal)) is { } l) avant.Remove(l);
                }
            }
            if (t.Nom == "LIGNE_EDITION") avant.RemoveAll(l => T(l, "LGEDT_CODE_MODELE_DOC") is "NUMLIASSE1_1_IMP" or "KBISEDIT_1_PDF");
            if (occulteRepris && (t.Nom is "DIRIGEANT" or "DIRIGEANT_PP") && avant.Count == 0) { nonComparees.Add($"{t.Nom} ({apres.Count} en V3)"); continue; }
            if (avant.Count == 0 && (t.Nom is "FACTURE" or "ARTICLE_UTILISE" or "LIGNE_EDITION" or "BODACC_RCS_XML" or "BODACC_RCS_XML_DET") && apres.Count > 0 && !(t.Nom.StartsWith("BODACC", StringComparison.Ordinal) && action["ACTRC_ID_BDCRC"] is null))
            { nonComparees.Add($"{t.Nom} ({apres.Count} en V3)"); continue; }
            if (avant.Count != apres.Count)
            {
                ecarts++;
                var cle = avant.Concat(apres).First().Keys.FirstOrDefault(c => c.Contains("CODE_ARTICLE", StringComparison.Ordinal) || c.Contains("CODE_MODELE", StringComparison.Ordinal) || c.Contains("CODE_MENTION", StringComparison.Ordinal) || c.EndsWith("TYPE_ADRESSE", StringComparison.Ordinal) || c.EndsWith("ADMINISTRATION", StringComparison.Ordinal) || c.EndsWith("PATRONYME", StringComparison.Ordinal));
                sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3{(cle is null ? "" : $" -- V2 {string.Join(" ", avant.Select(l => T(l, cle)))} ; V3 {string.Join(" ", apres.Select(l => T(l, cle)))}")}");
                continue;
            }
            for (var i = 0; i < avant.Count; i++)
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c) && c is not ("EVNRC_NUM_ORDRE" or "MNTOB_NUM_ORDRE" or "MNTOB_NUM_MENTION") && !(reclamation && t.Nom == "FACTURE") && !(autreTarif && (c.Contains("MONTANT", StringComparison.Ordinal) || c.Contains("PRIX", StringComparison.Ordinal)) && t.Nom is "FACTURE" or "ARTICLE_UTILISE")))
                {
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], _jourSource), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], DateTime.Today));
                    // Les dirigeants d'une mention, les phrases d'un descriptif : dans l'ordre ou l'agent les a saisis.
                    if (colonne == "OBSRC_TEXTE_MENTION") (x, y) = (string.Join(" / ", x.Split(" / ").Select(l => l.Trim()).Where(l => l.Length > 0).Order()), string.Join(" / ", y.Split(" / ").Select(l => l.Trim()).Where(l => l.Length > 0).Order()));
                    if (colonne == "BDCRCX_DESCRIPTIF") (x, y) = (string.Join(". ", x.Split(". ").Select(l => l.Trim('.', ' ')).Order()), string.Join(". ", y.Split(". ").Select(l => l.Trim('.', ' ')).Order()));
                    if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) continue;
                    // Une echeance a tant d'annees, tombee un jour different : la meme date.
                    if (avant[i][colonne] is DateTime dx && apres[i][colonne] is DateTime dy && dx == dy) continue;
                    if (NonComparee(colonne, avant[i], y) is { } raison) { notes.Add($"{colonne} : {raison} (V2 « {Court(x)} », V3 « {Court(y)} »)"); continue; }
                    ecarts++;
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{colonne} : V2 « {Court(x)} », V3 « {Court(y)} »");
                }
            if (avant.Count > 0) sortie.WriteLine($"  {t.Nom} : {avant.Count} ligne(s) comparee(s)");
        }
        foreach (var note in notes.Distinct()) sortie.WriteLine("  NOTE " + note);
        if (nonComparees.Count > 0) sortie.WriteLine($"  NON COMPARE (la source n'a pas ces lignes pour la demande) : {string.Join(", ", nonComparees)}");
        sortie.WriteLine($"  {code} {d["DMND_ID_DMND"]} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }

    /// <summary>Ce qui differe sans etre un ecart de l'ecran, et pourquoi ; null : c'en est un. Chaque cas est ecrit dans la sortie du rejeu (NOTE).</summary>
    private static string? NonComparee(string colonne, Dictionary<string, object?> ligneV2, string v3) => colonne switch
    {
        "INSRC_INPI_IO_ETAT" => "l'etat de l'envoi a l'INPI, pose apres coup par le service d'envoi",
        "ETBLS_NB_SALARIES_ENTREPRISE" or "ETBLS_NB_SALARIES" or "ETBLS_NB_APPRENTIS" or "DRGPM_ASSOCIE_UNIQUE" or "DRGPP_ENGAGE_STE" => "reponse de la liasse du guichet unique que l'ecran ne saisit pas",
        "EVNRC_TEXTE_EVENEMENT" when T(ligneV2, "EVNRC_CODE_EVENEMENT_RCS") is "MORCA" or "MORAP" && v3.StartsWith("Suppression", StringComparison.Ordinal) => "le libelle de l'evenement a change dans RIG v2 depuis la demande",
        _ => null,
    };

    private static string Court(string texte) => texte.Length > 260 ? texte[..260] + "…" : texte;

    /// <summary>Le texte de RIG v2 quand l'agent ne l'a pas laisse tel que le code le compose ; null : c'est celui du code, a ses jetons pres.</summary>
    private static string? TexteLibre(string defaut, string? texte)
    {
        if (texte is null || defaut.Length == 0) return null;
        // « [*] » se saisit toujours ; une ligne ajoutee a la main sous les dirigeants (« Jusqu'a l'exercice clos... ») ne se compose pas.
        if (defaut.Contains("[*]", StringComparison.Ordinal)) return texte;
        if (defaut.Contains("[TEXTE_DIRIGEANT]", StringComparison.Ordinal) && texte.Split('\n').Skip(1).Any(l => l.Trim().Length > 0 && !Regex.IsMatch(l, "devient|n'est plus|compter du|Ajout du repr"))) return texte;
        var motif = Regex.Replace(Regex.Escape(Blancs(defaut)), @"\\\[[^\]]*\]", ".*?");
        return Regex.IsMatch(Blancs(texte), "^" + motif + "$", RegexOptions.Singleline) ? null : texte;
        static string Blancs(string t) => Regex.Replace(t, @"\s+", " ").Trim();
    }

    private static Task<List<Dictionary<string, object?>>> LignesAsync(SqlConnection cn, string requete, string ordre, Dictionary<string, object?> demande, DateTime jour) =>
        LireAsync(cn, $"SELECT {requete} ORDER BY {ordre}", ("@d", demande["DMND_ID_DMND"]), ("@s", demande["DMND_ID_DSRCS"]), ("@a", demande["DMND_ID_ACTRC"]), ("@b", demande.GetValueOrDefault("DMND_ID_ACTION_2")),
            ("@n", demande["DMND_NUM_DEMANDE"]), ("@j", jour));

    // ------------------------------------------------------------------------------------------------ LES DIRIGEANTS

    private static async Task DirigeantsAsync(SqlConnection v2, SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Dictionary<string, string> textes, HashSet<string> coches, TextWriter sortie)
    {
        var lignes = await q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_ACTRC = @a ORDER BY DRGNT_ID_DRGNT");
        var (partants, changent, nouveaux, morales, demenagent, occultes) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(),
            new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        var fermes = new List<(string Fonction, string Nom, string Prenoms)>();
        var adresses = textes.GetValueOrDefault("DOMID", "") + textes.GetValueOrDefault("RUEDI", "");
        foreach (var g in lignes.OrderBy(g => T(g, "DRGNT_MODIF_DIRIGEANT_CFE") == "Z"))
        {
            var id = Convert.ToInt32(g["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture);
            var pp = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT = @x", ("@x", id))).FirstOrDefault();
            var pm = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PM WHERE DRGPM_ID_DRGNT = @x", ("@x", id))).FirstOrDefault();
            var (fonction, nom, prenoms) = (T(g, "DRGNT_FONCTION_DIRIGEANT"), pp is not null ? T(pp, "DRGPP_PATRONYME") : T(pm ?? [], "DRGPM_DENOMINATION_USAGE"), pp is null ? "" : T(pp, "DRGPP_PRENOMS_ETAT_CIVIL"));
            var a = await AdresseAsync(v2, g["DRGNT_ID_ADRBS"]);
            var modification = T(g, "DRGNT_MODIF_DIRIGEANT_CFE");
            if (coches.Contains("OCDOM") && Vrai(g["DRGNT_ADRESSE_OCCULTEE"]) && modification != "F"
                && textes.GetValueOrDefault("OCDOM", "").Contains($"{prenoms} {T(pp ?? [], "DRGPP_NOM_USAGE")}".Trim(), StringComparison.OrdinalIgnoreCase))
            {
                occultes.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms });
                await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET EstAdresseOccultee = 0 WHERE IdV2 = @i", ("@i", id));
            }
            switch (modification)
            {
                case "P": partants.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms }); await RouvrirAsync(v3, id); break;
                case "F":
                    fermes.Add((fonction, nom, prenoms));
                    await RouvrirAsync(v3, id);
                    // Sa copie « Z » a garde son rang.
                    await ExecuterSqlAsync(v3, "UPDATE g SET Ordre = z.Ordre FROM rcs.Dirigeant AS g CROSS JOIN (SELECT TOP (1) c.Ordre FROM rcs.DirigeantNomme AS c WHERE c.IdAction = @a AND c.ModificationCfe = 'Z' AND c.Patronyme = @n AND c.Prenoms = @p) AS z WHERE g.IdV2 = @i",
                        ("@a", g["DRGNT_ID_ACTRC"]), ("@n", nom), ("@p", prenoms), ("@i", id));
                    break;
                case "Z":
                    var ancienne = fermes.First(f => f.Nom == nom && f.Prenoms == prenoms);
                    changent.Add(new() { ["Fonction"] = ancienne.Fonction, ["Nom"] = nom, ["Prénoms"] = prenoms, ["Nouvelle fonction"] = fonction });
                    await RetirerAsync(v3, id);
                    break;
                case "N" when pp is not null:
                    var ligne = new Dictionary<string, string> { ["Fonction"] = fonction };
                    Identite(ligne, "", pp, "DRGPP");
                    ligne["Date de la pièce"] = JourFr(pp["DRGPP_DATE_PIECE_IDENT"]);
                    ligne["Date d'entrée"] = JourFr(g["DRGNT_DATE_ENTREE"]);
                    ligne["Date de naissance"] = JourFr(pp["DRGPP_DATE_NAISSANCE"]);
                    (ligne["Domicile — voie"], ligne["Domicile — code postal"], ligne["Domicile — commune"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
                    nouveaux.Add(ligne);
                    await RetirerAsync(v3, id);
                    break;
                case "N":
                    morales.Add(new() { ["Fonction"] = fonction, ["Dénomination"] = nom, ["Forme juridique"] = T(pm!, "DRGPM_FORME_JURIDIQUE_UTI"), ["SIREN"] = T(pm!, "DRGPM_NUM_SIREN"), ["Greffe"] = T(pm!, "DRGPM_CODE_GREFFE"),
                        ["Siège — voie"] = Voie(a), ["Siège — code postal"] = T(a, "ADRBS_CODE_POSTAL"), ["Siège — commune"] = T(a, "ADRBS_LOCALITE_POSTALE") });
                    await RetirerAsync(v3, id);
                    break;
                case "M" when Regex.Match(adresses, Regex.Escape(pp is null ? nom : $"{T(pp, "DRGPP_NOM_USAGE")} {T(pp, "DRGPP_PRENOM_USAGE")}") + @"\s+Ancienne Adresse : (.*?) (\d{5}) (.*?)\s*(\r|\n|$)") is { Success: true } avant:
                    demenagent.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms, ["N° de voie"] = T(a, "ADRBS_NUM_VOIE"), ["Type de voie"] = T(a, "ADRBS_TYPE_VOIE"),
                        ["Voie"] = T(a, "ADRBS_NOM_VOIE"), ["Complément d'adresse"] = T(a, "ADRBS_SUITE_ADRESSE"), ["Code postal"] = T(a, "ADRBS_CODE_POSTAL"), ["Commune"] = T(a, "ADRBS_LOCALITE_POSTALE") });
                    await ExecuterSqlAsync(v3, """
                        INSERT INTO rcs.Adresse (NomVoie, CodePostal, Localite) VALUES (@v, @c, @l);
                        UPDATE rcs.Dirigeant SET IdAdresse = SCOPE_IDENTITY(), IdAction = NULL WHERE IdV2 = @i
                        """, ("@v", avant.Groups[1].Value), ("@c", avant.Groups[2].Value), ("@l", avant.Groups[3].Value), ("@i", id));
                    break;
                case "M" when occultes.Any(o => o["Nom"] == nom && o["Prénoms"] == prenoms):
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET IdAction = NULL, ModificationCfe = NULL WHERE IdV2 = @i", ("@i", id));
                    break;
                case var autre: sortie.WriteLine($"  (dirigeant {id} modifie « {autre} » : pas rejoue)"); break;
            }
        }
        // Une occultation dont la ligne porte aujourd'hui une autre action (6973182) : le nom est dans la mention.
        if (coches.Contains("OCDOM") && occultes.Count == 0)
            foreach (var g in await q("SELECT * FROM dbo.DIRIGEANT JOIN dbo.DIRIGEANT_PP ON DRGPP_ID_DRGNT = DRGNT_ID_DRGNT WHERE DRGNT_ID_DSRCS = @s AND DRGNT_SUPPRIME = 0 AND DRGNT_ADRESSE_OCCULTEE = 1"))
                if (textes.GetValueOrDefault("OCDOM", "").Contains($"{T(g, "DRGPP_PRENOMS_ETAT_CIVIL")} {T(g, "DRGPP_NOM_USAGE")}", StringComparison.OrdinalIgnoreCase))
                {
                    occultes.Add(new() { ["Fonction"] = T(g, "DRGNT_FONCTION_DIRIGEANT"), ["Nom"] = T(g, "DRGPP_PATRONYME"), ["Prénoms"] = T(g, "DRGPP_PRENOMS_ETAT_CIVIL") });
                    sortie.WriteLine("  NOTE la ligne du dirigeant occulte n'est plus reliee a cette action dans RIG v2 : non comparee");
                    s["#occulte repris"] = "oui";
                    await ExecuterSqlAsync(v3, "UPDATE rcs.Dirigeant SET EstAdresseOccultee = 0 WHERE IdV2 = @i", ("@i", g["DRGNT_ID_DRGNT"]));
                }
        // Le premier dirigeant qui demenage se saisit dans les champs, les autres dans la grille : la grille seule suffit a la V3 des qu'il y en a un.
        s["Dirigeants › Dirigeants qui partent"] = Grille(partants);
        s["Dirigeants › Dirigeants qui changent de fonction"] = Grille(changent);
        s["Dirigeants › Autres nouveaux dirigeants"] = Grille(nouveaux);
        s["Dirigeants › Nouveaux dirigeants personnes morales"] = Grille(morales);
        s["Adresse d'un dirigeant › Adresses confidentielles (OCDOM)"] = Grille(occultes);
        if (demenagent.Count == 0) return;
        const string e = "Adresse d'un dirigeant › ";
        s[e + "Adresse d'un dirigeant (DOMID)"] = coches.Contains("DOMID") ? "true" : "";
        s[e + "Par décision municipale (RUEDI)"] = coches.Contains("RUEDI") ? "true" : "";
        var premier = demenagent[0];
        s[e + "Dirigeant"] = $"{premier["Fonction"]} ; {premier["Nom"]}{(demenagent.Count(x => x["Nom"] == premier["Nom"]) > 1 ? $" ; {premier["Prénoms"]}" : "")}";
        foreach (var c in new[] { "N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune" }) s[e + c] = premier[c];
        s[e + "Autres dirigeants qui déménagent"] = Grille(demenagent.Skip(1).ToList());
    }

    // ------------------------------------------------------------------------------------------------ LA SOCIETE

    private static async Task SocieteAvantAsync(SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Func<string, string, string> entre, HashSet<string> coches, int dossier, DateTime effet)
    {
        var pm = (await q("SELECT * FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS = @s")).First();
        Task Inscrit(string colonne, object? valeur) => ExecuterSqlAsync(v3, $"UPDATE rcs.DossierMorale SET {colonne} = @v WHERE IdDossier = @s", ("@v", valeur), ("@s", dossier));
        // Le nom, la forme et le sigle : ceux que le greffe donne a la societe et ceux qu'elle declare (RIG v2 change les deux).
        Task Nommer(string colonne, object? valeur) => ExecuterSqlAsync(v3,
            $"UPDATE rcs.Identite SET {colonne} = @v WHERE Id IN (SELECT IdIdentite FROM rcs.Dossier WHERE Id = @s UNION SELECT IdIdentite FROM rcs.DossierMorale WHERE IdDossier = @s)", ("@v", valeur), ("@s", dossier));
        if (coches.Contains("CAPI"))
        {
            var capital = (await q("SELECT c.* FROM dbo.CAPITAL AS c JOIN dbo.INSCRIT_PM ON INSPM_ID_INSPM = CPTL_ID_INSPM WHERE INSPM_ID_DSRCS = @s")).First();
            var ancien = entre("CAPI", @"Ancien capital : ([\d.]+) ");
            (s["Capital › Modification du capital (CAPI)"], s["Capital › Nouveau capital"], s["Capital › Monnaie"]) = ("true", Convert.ToDecimal(capital["CPTL_MONTANT"], CultureInfo.InvariantCulture).ToString("0.##", CultureInfo.InvariantCulture), T(capital, "CPTL_MONNAIE"));
            s["Capital › Capital variable"] = Vrai(capital["CPTL_VARIABLE"]) ? "true" : "";
            await Inscrit("MontantCapital", decimal.Parse(ancien, CultureInfo.InvariantCulture));
        }
        if (coches.Contains("DENO"))
        {
            (s["Dénomination › Modification de la dénomination (DENO)"], s["Dénomination › Nouvelle dénomination"]) = ("true", T(pm, "INSPM_DENOMINATION_USAGE"));
            await Nommer("Denomination", entre("DENO", @"Ancienne mention : (.*?)\s*\r?\nNouvelle"));
        }
        if (coches.Contains("FORM")) { s["Société › Forme juridique"] = T(pm, "INSPM_FORME_JURIDIQUE_UTI"); await Nommer("FormeJuridique", pm["INSPM_FORME_JURIDIQUE_UTI_2"]); }
        if (coches.Contains("SIGL")) { s["Société › Sigle"] = T(pm, "INSPM_SIGLE") is { Length: > 0 } sigle ? sigle : "-"; await Nommer("Sigle", pm["INSPM_SIGLE_ANC"]); }
        if (coches.Contains("EXER"))
        {
            var cloture = T(pm, "INSPM_CLOTURE_STATUTAIRE");
            s["Société › Clôture de l'exercice"] = $"{cloture[..2]}/{cloture[2..]}";
            await Inscrit("ClotureStatutaire", DateTime.TryParseExact(entre("EXER", @"Ancienne date : (.*?)\s*\r?\n") + " 2024", "d MMMM yyyy", CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var ancienne) ? ancienne.ToString("ddMM", CultureInfo.InvariantCulture) : null);
        }
        if (coches.Contains("DURE")) { s["Société › Date d'expiration"] = Jour(pm["INSPM_EXPIRATION_PM"]); await Inscrit("DateExpiration", null); }
        if (coches.Contains("RLUNI") || coches.Contains("UNIRL")) await Inscrit("EstAssocieUnique", coches.Contains("UNIRL"));
        if (coches.Contains("PEXE") && (await q("SELECT TOP (1) * FROM dbo.EXERCICE WHERE EXRCC_ID_DSRCS = @s ORDER BY EXRCC_DATE_CLOTURE")).FirstOrDefault() is { } exercice)
        {
            s["Société › Clôture du premier exercice"] = Jour(exercice["EXRCC_DATE_CLOTURE"]);
            await ExecuterSqlAsync(v3, "UPDATE rcs.Exercice SET DateCloture = DATEADD(year, -1, DateCloture), EstClotureDerogatoire = 0, DateLimiteAssemblee = NULL, DateLimiteDepot = NULL WHERE IdDossier = @s AND DateCloture = @c", ("@s", dossier), ("@c", exercice["EXRCC_DATE_CLOTURE"]));
        }
        if (coches.Contains("MACTM"))
        {
            s["Société › Objet social"] = T((await q("SELECT TOP (1) * FROM dbo.ACTIVITE WHERE ACTVT_ID_DSRCS = @s ORDER BY ACTVT_ID_ACTVT DESC")).First(), "ACTVT_ACTIVITE_DECLAREE");
            await ExecuterSqlAsync(v3, "UPDATE v2.ACTIVITE SET ACTVT_ACTIVITE_DECLAREE = @v WHERE ACTVT_ID_DSRCS = @s", ("@v", entre("MACTM", @"Ancienne\(s\) activité\(s\) :(.*?)\r?\nNouvelle\(s\)")), ("@s", dossier));
        }
        if (coches.Contains("CESM"))
        {
            s["Cessation d'activité › Cessation totale d'activité (CESM)"] = "true";
            await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EtatDossier = '1', DateCessation = NULL, DateFormaliteCessation = NULL WHERE Id = @s", ("@s", dossier));
        }
        if (coches.Contains("DISS") || coches.Contains("TUPA"))
        {
            if (coches.Contains("DISS"))
            {
                (s["Dissolution › Dissolution (DISS)"], s["Dissolution › Journal d'annonces légales"], s["Dissolution › Date de parution au JAL"]) = ("true", T(pm, "INSPM_JOURNAL_ANNONCES"), Jour(pm["INSPM_DISSO_JAL_DATE"]));
                s["Dissolution › Lieu de liquidation"] = T(pm, "INSPM_LIEU_LIQUIDATION_CFE") switch { "L" => "Adresse du liquidateur", "A" => "Autre adresse", _ => "Siège" };
                if (T(pm, "INSPM_LIEU_LIQUIDATION_CFE") == "A" && (await q($"SELECT * FROM dbo.ADRESSE_BASE WHERE ADRBS_ID_ADRBS = {T(pm, "INSPM_ID_ADRBS")}")).FirstOrDefault() is { } autre)
                    (s["Dissolution › N° de voie"], s["Dissolution › Type de voie"], s["Dissolution › Voie"], s["Dissolution › Complément d'adresse"], s["Dissolution › Code postal"], s["Dissolution › Commune"]) =
                        (T(autre, "ADRBS_NUM_VOIE"), T(autre, "ADRBS_TYPE_VOIE"), T(autre, "ADRBS_NOM_VOIE"), T(autre, "ADRBS_SUITE_ADRESSE"), T(autre, "ADRBS_CODE_POSTAL"), T(autre, "ADRBS_LOCALITE_POSTALE"));
            }
            else
            {
                var associe = (await q("SELECT * FROM dbo.ENTOURAGE JOIN dbo.INSCRIT_PM ON INSPM_ID_INSPM = ENTRG_ID_INSPM JOIN dbo.ADRESSE_BASE ON ADRBS_ID_ADRBS = ENTRG_ID_ADRBS WHERE INSPM_ID_DSRCS = @s AND ENTRG_ROLE_ENTOURAGE = 'ASU' ORDER BY ENTRG_ID_ENTRG DESC")).First();
                s["Dissolution › Transmission à l'associé unique (TUPA)"] = Grille([new()
                {
                    ["Dénomination"] = T(associe, "ENTRG_DENOMINATION"), ["Forme juridique"] = T(associe, "ENTRG_FORME_JURIDIQUE_UTI"), ["SIREN"] = T(associe, "ENTRG_NUM_SIREN"), ["Greffe"] = T(associe, "ENTRG_CODE_GREFFE"),
                    ["N° de voie"] = T(associe, "ADRBS_NUM_VOIE"), ["Type de voie"] = T(associe, "ADRBS_TYPE_VOIE"), ["Voie"] = T(associe, "ADRBS_NOM_VOIE"), ["Complément d'adresse"] = T(associe, "ADRBS_SUITE_ADRESSE"), ["Associé depuis le"] = JourFr(associe["ENTRG_DATE_ENTOURAGE"]), ["Code postal"] = T(associe, "ADRBS_CODE_POSTAL"), ["Commune"] = T(associe, "ADRBS_LOCALITE_POSTALE"),
                    ["Journal d'annonces légales"] = T(pm, "INSPM_JOURNAL_ANNONCES"), ["Date de parution au JAL"] = JourFr(pm["INSPM_DISSO_JAL_DATE"]),
                }]);
                await ExecuterSqlAsync(v3, "DELETE FROM v2.ENTOURAGE WHERE ENTRG_ID_ENTRG = @i", ("@i", associe["ENTRG_ID_ENTRG"]));
            }
            await ExecuterSqlAsync(v3, """
                UPDATE rcs.DossierMorale SET DateDissolution = NULL, DateFormaliteDissolution = NULL, LieuLiquidation = NULL, IdAdresseLiquidation = NULL, JournalAnnonces = NULL, DateAnnonceDissolution = NULL
                WHERE IdDossier = @s;
                UPDATE rcs.Dossier SET EtatDossier = '1' WHERE Id = @s
                """, ("@s", dossier));
        }
        if (coches.Overlaps(["MORCA", "MORAP", "REPAC"]))
            await ExecuterSqlAsync(v3, $"UPDATE rcs.Dossier SET EtatDossier = '2', DateCessation = @e, DateFormaliteCessation = @e{(coches.Contains("MORAP") ? ", DateRadiation = @e" : "")} WHERE Id = @s", ("@e", effet), ("@s", dossier));
    }

    // ------------------------------------------------------------------------------------------------ LES ETABLISSEMENTS

    private static async Task EtablissementsAvantAsync(SqlConnection v2, SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Func<string, string, string> entre,
        List<Dictionary<string, object?>> evenements, HashSet<string> coches, int dossier, TextWriter sortie)
    {
        var nouveaux = await q("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s AND ETBLS_ID_ACTRC = @a ORDER BY ETBLS_ID_ETBLS");
        var anciens = await q("SELECT * FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @s AND ETBLS_ID_ACTRC_FIN = @a ORDER BY ETBLS_ID_ETBLS");
        foreach (var n in nouveaux) await ExecuterSqlAsync(v3, "DELETE FROM v2.ETABLISSEMENT WHERE ETBLS_ID_ETBLS = @i", ("@i", n["ETBLS_ID_ETBLS"]));
        string Ouvert(Dictionary<string, object?> e) => T(e, "ETBLS_TYPE_ADRESSE") switch { "ASM" => "SPM", "AEPM" => "EPM", "AEC" => "EC", var t => t };
        foreach (var a in anciens)
        {
            var remplacant = nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") == Ouvert(a));
            await ExecuterSqlAsync(v3, """
                UPDATE v2.ETABLISSEMENT SET ETBLS_TYPE_ADRESSE = @t, ETBLS_SUPPRIME = 0, ETBLS_SUPPRIM_DATE_FIN = NULL, ETBLS_ID_ACTRC_FIN = NULL, ETBLS_ETAT_ETBLS_CFE = NULL, ETBLS_DESTINATION_ETBLS_CFE = NULL, ETBLS_NUM_ORDRE = @o
                WHERE ETBLS_ID_ETBLS = @i
                """, ("@t", Ouvert(a)), ("@o", Ouvert(a) == "EC" ? remplacant?["ETBLS_NUM_ORDRE"] ?? 2 : 1), ("@i", a["ETBLS_ID_ETBLS"]));
        }
        var lignes = new List<Dictionary<string, string>>();
        async Task<Dictionary<string, string>> LigneAsync(string codes, Dictionary<string, object?>? n, string designation, bool avecAdresse, bool entier)
        {
            var l = new Dictionary<string, string> { ["Évènements"] = codes, ["Établissement"] = designation };
            if (n is null) return l;
            var liste = codes.Split('+');
            if (liste.Any(c => c is "AACT" or "SACT" or "AACTS") || entier)
            {
                var activite = (await LireAsync(v2, "SELECT * FROM dbo.ACTIVITE WHERE ACTVT_ID_ACTVT = @i", ("@i", n["ETBLS_ID_ACTVT"]))).FirstOrDefault() ?? [];
                (l["Activité"], l["Code NAF"], l["Nature de l'activité"]) = (T(activite, "ACTVT_ACTIVITE_DECLAREE"), T(activite, "ACTVT_CODE_NAF"), T(activite, "ACTVT_NATURE_ACTIVITES"));
            }
            var ancien = anciens.FirstOrDefault(a => Ouvert(a) == T(n, "ETBLS_TYPE_ADRESSE"));
            string Change(string colonne) => T(n, colonne) is var v && v == T(ancien ?? [], colonne) && !entier ? "" : v.Length > 0 ? v : entier ? "" : "-";
            l["Enseigne"] = liste.Contains("ENSE") ? T(n, "ETBLS_ENSEIGNE") is { Length: > 0 } enseigne ? enseigne : "-" : Change("ETBLS_ENSEIGNE");
            l["Nom commercial"] = liste.Contains("NOCOM") ? T(n, "ETBLS_NOM_COMMERCIAL") is { Length: > 0 } nom ? nom : "-" : Change("ETBLS_NOM_COMMERCIAL");
            if (entier || liste.Contains("MDDA") || JourFr(n["ETBLS_DATE_DEBUT"]) != JourFr(ancien?["ETBLS_DATE_DEBUT"])) l["Date de début"] = JourFr(n["ETBLS_DATE_DEBUT"]);
            if (entier || liste.Contains("TETS") || T(n, "ETBLS_NIC") != T(ancien ?? [], "ETBLS_NIC")) l["NIC"] = T(n, "ETBLS_NIC");
            if (!avecAdresse) return l;
            var a = await AdresseAsync(v2, n["ETBLS_ID_ADRBS"]);
            (l["N° de voie"], l["Type de voie"], l["Voie"], l["Complément d'adresse"], l["Code postal"], l["Commune"]) =
                (T(a, "ADRBS_NUM_VOIE"), T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_NOM_VOIE"), T(a, "ADRBS_SUITE_ADRESSE"), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
            return l;
        }
        Dictionary<string, object?>? Type(string type) => nouveaux.FirstOrDefault(n => T(n, "ETBLS_TYPE_ADRESSE") == type);
        var (principal, siege, secondaire) = (Type("EPM"), Type("SPM"), Type("EC"));
        if (coches.Contains("TSSEP") && siege is not null)
        {
            var a = await AdresseAsync(v2, siege["ETBLS_ID_ADRBS"]);
            const string e = "Nouveau siège › ";
            (s[e + "Transfert du siège (TSSEP)"], s[e + "N° de voie"], s[e + "Type de voie"], s[e + "Voie"], s[e + "Complément d'adresse"], s[e + "Code postal"], s[e + "Commune"], s[e + "NIC"]) =
                ("true", T(a, "ADRBS_NUM_VOIE"), T(a, "ADRBS_TYPE_VOIE"), T(a, "ADRBS_NOM_VOIE"), T(a, "ADRBS_SUITE_ADRESSE"), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"), T(siege, "ETBLS_NIC"));
        }
        if (coches.Contains("CESM") && anciens.FirstOrDefault(a => Ouvert(a) == "EPM") is { } cesse)
            s["Cessation d'activité › Devenir de l'établissement principal"] = T(cesse, "ETBLS_DESTINATION_ETBLS_CFE") switch { "S" => "Supprimé", "V" => "Vendu", "A" => "Autre", _ => "Fermé" };
        var surPlace = evenements.Select(x => T(x, "EVNRC_CODE_EVENEMENT_RCS")).Where(c => c is "AACT" or "SACT" or "ENSE" or "NOCOM" or "SNCOM" or "MDDA" or "RUE" or "TETS").Distinct().ToList();
        if (surPlace.Count > 0)
            lignes.Add(await LigneAsync(string.Join("+", surPlace), principal ?? secondaire, principal is not null ? "" : T(anciens[0], "ETBLS_NIC"), surPlace.Any(c => c is "RUE" or "TETS"), false));
        if (coches.Contains("AACTS")) lignes.Add(await LigneAsync("AACTS", secondaire, T(anciens.First(a => Ouvert(a) == "EC"), "ETBLS_NIC"), false, false));
        if (coches.Contains("TSSM")) lignes.Add(await LigneAsync("TSSM", siege, "siège", true, false));
        if (coches.Contains("OETSC")) lignes.Add(await LigneAsync("OETSC", secondaire, "", true, true));
        if (coches.Contains("DACR")) lignes.Add(await LigneAsync("DACR", principal, "", false, true));
        if (coches.Contains("FETS")) lignes.Add(await LigneAsync("FETS", null, T(anciens.First(a => Ouvert(a) == "EC"), "ETBLS_NIC"), false, false));
        s["Établissements › Établissements modifiés"] = Grille(lignes);
        if (coches.Contains("DACR")) await ExecuterSqlAsync(v3, "UPDATE rcs.Dossier SET EstSansActivite = 1 WHERE Id = @s", ("@s", dossier));
        if (coches.Contains("MDDA")) await ExecuterSqlAsync(v3, "UPDATE v2.ETABLISSEMENT SET ETBLS_DATE_DEBUT = @d WHERE ETBLS_ID_DSRCS = @s AND ETBLS_TYPE_ADRESSE = 'EPM'",
            ("@d", DateTime.ParseExact(entre("MDDA", @"Ancienne date : (\S+)"), "dd/MM/yyyy", CultureInfo.InvariantCulture)), ("@s", dossier));
        _ = sortie;
    }

    // ------------------------------------------------------------------------------------------------ LES BENEFICIAIRES EFFECTIFS

    private static async Task BeneficiairesAvantAsync(SqlConnection v2, SqlConnection v3, Func<string, Task<List<Dictionary<string, object?>>>> q, Dictionary<string, string> s, Dictionary<string, object?> d, HashSet<string> coches, int dossier)
    {
        var declaration = (await q("SELECT * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC IN (@a, @b) AND EVNRC_CODE_EVENEMENT_RCS IN ('MBE', 'BEFH', 'BEF')")).FirstOrDefault();
        if (declaration is null) return;
        const string e = "Bénéficiaires effectifs › ";
        s[e + "Nature de la déclaration"] = T(declaration, "EVNRC_CODE_EVENEMENT_RCS") switch { "BEFH" => "Régularisation", "BEF" => "Première déclaration", _ => "Modification" };
        if (T(declaration, "EVNRC_CODE_EVENEMENT_RCS") != "MBE" && declaration["EVNRC_DATE_EFFET"] is not null) s[e + "Date d'effet"] = Jour(declaration["EVNRC_DATE_EFFET"]);
        var (nouveaux, modifies, partants, parts) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        foreach (var b in await q($"SELECT * FROM dbo.BENEFICIAIRE_EFFECTIF LEFT JOIN dbo.BEN_EFFEC_MODAL_CTRL ON BENMC_ID_BENEF = BENEF_ID_BENEF WHERE {BenefDuJour} ORDER BY BENEF_ID_BENEF"))
        {
            var (id, nom, prenoms) = (b["BENEF_ID_BENEF"], T(b, "BENEF_PATRONYME"), T(b, "BENEF_PRENOM_ETAT_CIVIL"));
            var ligne = new Dictionary<string, string> { ["Nom"] = nom, ["Prénoms"] = prenoms };
            if (T(b, "BENEF_TYPE_MODIF_BE") == "P")
            {
                ligne["Date de départ"] = JourFr(b["BENEF_DEPART_DATE"]);
                partants.Add(ligne);
                await ExecuterSqlAsync(v3, "UPDATE rcs.BeneficiaireEffectif SET EstSupprime = 0, TypeModification = NULL, DateDepart = NULL, ModifieLe = NULL WHERE IdV2 = @i", ("@i", id));
                continue;
            }
            (ligne["% du capital"], ligne["% des droits de vote"], ligne["Date d'effet"]) = (T(b, "BENMC_CAPITAL_PCT_TOTAL"), T(b, "BENMC_DROITVOTE_PCT_TOTAL"), JourFr(b["BENEF_DATE_EFFET"]));
            if (T(b, "BENEF_TYPE_MODIF_BE") == "N")
            {
                if (b["BENEF_ID_DRGNT"] is { } lien) ligne["Dirigeant"] = T((await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_DRGNT = @i", ("@i", lien))).FirstOrDefault() ?? [], "DRGNT_FONCTION_DIRIGEANT");
                else
                {
                    var a = await AdresseAsync(v2, b["BENEF_ID_ADRBS"]);
                    foreach (var (champ, colonne) in new[] { ("Civilité", "CIVILITE"), ("Nom d'usage", "NOM_USAGE"), ("Lieu de naissance", "LIEU_NAISSANCE"), ("Département de naissance", "DEPARTEMENT_NAISS"), ("Pays de naissance", "PAYS"), ("Nationalité", "NATIONALITE") })
                        ligne[champ] = T(b, "BENEF_" + colonne);
                    ligne["Date de naissance"] = JourFr(b["BENEF_DATE_NAISSANCE"]);
                    (ligne["Voie"], ligne["Code postal"], ligne["Commune"]) = (Voie(a), T(a, "ADRBS_CODE_POSTAL"), T(a, "ADRBS_LOCALITE_POSTALE"));
                }
                nouveaux.Add(ligne);
                await ExecuterSqlAsync(v3, """
                    DELETE v FROM rcs.BeneficiaireEffectifVersion AS v JOIN rcs.BeneficiaireEffectif AS x ON x.Id = v.IdBeneficiaireEffectif WHERE x.IdV2 = @i;
                    UPDATE t SET IdBeneficiaireEffectif = NULL FROM rcs.DivergenceDetail AS t JOIN rcs.BeneficiaireEffectif AS x ON x.Id = t.IdBeneficiaireEffectif WHERE x.IdV2 = @i;
                    DELETE FROM rcs.BeneficiaireEffectif WHERE IdV2 = @i
                    """, ("@i", id));
            }
            else
            {
                modifies.Add(ligne);
                await ExecuterSqlAsync(v3, "UPDATE rcs.BeneficiaireEffectif SET TypeModification = NULL, ModifieLe = NULL WHERE IdV2 = @i", ("@i", id));
            }
            foreach (var (m, mode) in new[] { ("DIRECT", "directe"), ("INDIVI", "indivision"), ("PM", "personne morale") })
                foreach (var (n, nature) in new[] { ("plein", "pleine propriété"), ("nue", "nue-propriété"), ("usu", "usufruit") })
                    if (!(m == "DIRECT" && n == "plein") && (T(b, $"BENMC_CAP_{m}_{n}"), T(b, $"BENMC_DV_{m}_{n}")) is var (c, v) && (c is not ("" or "0") || v is not ("" or "0")))
                        parts.Add(new() { ["Bénéficiaire"] = $"{nom} {prenoms}", ["Mode"] = mode, ["Nature"] = nature, ["% du capital"] = c, ["% des droits de vote"] = v });
        }
        (s[e + "Nouveaux bénéficiaires"], s[e + "Bénéficiaires modifiés"], s[e + "Bénéficiaires qui partent"], s[e + "Modalités de détention"]) = (Grille(nouveaux), Grille(modifies), Grille(partants), Grille(parts));
        _ = (d, coches, dossier);
    }

    /// <summary>Le dirigeant que l'action a fait partir ou a clos revient : actif, a son rang, sans action ni modification.</summary>
    private static Task RouvrirAsync(SqlConnection v3, int id) => ExecuterSqlAsync(v3, """
        UPDATE rcs.Dirigeant SET EstSupprime = 0, DateFin = NULL, ModificationCfe = NULL, IdAction = NULL, Ordre = CASE WHEN Ordre >= 100000 THEN Ordre - 100000 ELSE Ordre END
        WHERE IdV2 = @i
        """, ("@i", id));

    /// <summary>Le dirigeant que l'action a fait entrer n'est pas encore la : sa ligne quitte SA copie, avec ses representants. Le beneficiaire qui le vise reste, sans ce lien.</summary>
    private static Task RetirerAsync(SqlConnection v3, int id) => ExecuterSqlAsync(v3, """
        UPDATE b SET IdDirigeant = NULL FROM rcs.BeneficiaireEffectif AS b JOIN rcs.Dirigeant AS d ON d.Id = b.IdDirigeant WHERE d.IdV2 = @i;
        UPDATE b SET IdDirigeant = NULL FROM rcs.BeneficiaireEffectifVersion AS b JOIN rcs.Dirigeant AS d ON d.Id = b.IdDirigeant WHERE d.IdV2 = @i;
        DELETE r FROM rcs.RepresentantPermanent AS r JOIN rcs.Dirigeant AS d ON d.Id = r.IdDirigeant WHERE d.IdV2 = @i;
        DELETE FROM rcs.Dirigeant WHERE IdV2 = @i
        """, ("@i", id));
}
