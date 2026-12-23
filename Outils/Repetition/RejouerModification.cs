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
/// copie partielle) est dite « non comparee », jamais passee sous silence. Evenements rejoues : DSTE, ASCI, DOMID, CAPI, DENO et ceux sans donnee ; un
/// autre arrete l'outil.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string LesDirigeants = "(SELECT DRGNT_ID_DRGNT FROM {DIRIGEANT} WHERE DRGNT_ID_ACTRC = @a)";

    private static readonly Table[] TablesModification =
    [
        // L'ordre des evenements et des mentions est celui de la saisie de l'agent : ils se comparent par leur code.
        Meme("BODACC_RCS_XML", "BDCRCX_ID_BDCRC IN " + De(UneAction, "ACTRC_ID_BDCRC"), "BDCRCX_ID_BDCRCX"),
        .. Tables.Select(t => t.Nom switch
        {
            "EVENEMENT_RCS" => t with { Ordre = "EVNRC_CODE_EVENEMENT_RCS" }, "MENTION_OBSERVATION" or "OBSERVATION_RCS" => t with { Ordre = "MNTOB_CODE_MENTION" }, _ => t,
        }).Where(t => t.Nom is "DEMANDE" or "ACTION_RCS" or "EVENEMENT_RCS" or "INSCRIPTION_RCS" or "DEPOT_RCS" or "ACTE_DEPOSE" or "MENTION_OBSERVATION"
            or "OBSERVATION_RCS" or "CAPITAL" or "BODACC" or "FACTURE" or "ARTICLE_UTILISE" or "LIGNE_EDITION"),
        Meme("DIRIGEANT", "DRGNT_ID_ACTRC = @a", "DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_MODIF_DIRIGEANT_CFE, DRGNT_ID_ADRBS"),
        Meme("DIRIGEANT_PP", "DRGPP_ID_DRGNT IN " + LesDirigeants, "DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_ID_DRGPP"),
        Meme("DIRIGEANT_PM", "DRGPM_ID_DRGNT IN " + LesDirigeants, "DRGPM_DENOMINATION_USAGE, DRGPM_ID_DRGPM"),
        Meme("BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCX IN (SELECT BDCRCX_ID_BDCRCX FROM {BODACC_RCS_XML} WHERE BDCRCX_ID_BDCRC IN " + De(UneAction, "ACTRC_ID_BDCRC") + ")", "BDCRCXD_ID_BDCRCXD"),
    ];

    private static readonly string[] SansDonnee = ["MSTA", "CPAR", "DONA", "DEVO", "PART", "APPO", "RMAND", "PERT", "RECP", "SUBST", "SUBRP"];

    private static async Task<int> ModificationAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, int dossier, string code, string adresse, string greffe,
                                                     string compte, TextWriter sortie)
    {
        Task<List<Dictionary<string, object?>>> Q(string sql) => LireAsync(v2, sql, ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]), ("@n", d["DMND_NUM_DEMANDE"]));
        var evenements = await Q("SELECT * FROM dbo.EVENEMENT_RCS WHERE EVNRC_ID_ACTRC = @a ORDER BY EVNRC_NUM_ORDRE");
        string Code(Dictionary<string, object?> e) => T(e, "EVNRC_CODE_EVENEMENT_RCS");
        if (evenements.Select(Code).Except([.. SansDonnee, "DSTE", "ASCI", "DOMID", "CAPI", "DENO"]).ToList() is { Count: > 0 } inconnus || evenements.Count == 0)
        {
            sortie.WriteLine($"Refuse : {code} {d["DMND_ID_DMND"]} porte des evenements que l'outil ne sait pas defaire ({string.Join(", ", evenements.Select(Code))}).");
            return 2;
        }
        // Les anciennes valeurs, dans le texte des mentions de RIG v2.
        var textes = (await Q("SELECT MNTOB_CODE_MENTION, OBSRC_TEXTE_MENTION FROM dbo.MENTION_OBSERVATION JOIN dbo.OBSERVATION_RCS ON OBSRC_ID_OBSRC = MNTOB_ID_OBSRC WHERE MNTOB_ID_ACTRC = @a"))
            .GroupBy(m => T(m, "MNTOB_CODE_MENTION")).ToDictionary(g => g.Key, g => T(g.First(), "OBSRC_TEXTE_MENTION"));
        var coches = evenements.Select(Code).ToHashSet();
        var action = (await Q("SELECT * FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a")).Single();
        var s = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Demande reçue › Date d'arrivée"] = Jour(DateTime.Today - (_jourSource - ((DateTime)action["ACTRC_DATE_ARRIVEE"]!).Date)),
            ["Évènements › Date d'effet"] = Jour((evenements.FirstOrDefault(e => Code(e) is not ("DSTE" or "ASCI")) ?? evenements[0])["EVNRC_DATE_EFFET"]),
            ["Dirigeants › Date d'effet, si elle diffère"] = Jour(evenements.FirstOrDefault(e => Code(e) is "DSTE" or "ASCI")?["EVNRC_DATE_EFFET"]),
            ["Dirigeants › Modification des dirigeants (DSTE)"] = coches.Contains("DSTE") ? "true" : "", ["Dirigeants › Modification des associés (ASCI)"] = coches.Contains("ASCI") ? "true" : "",
            ["Autres évènements › Autres évènements"] = Grille(evenements.Where(e => SansDonnee.Contains(Code(e))).Select(e => new Dictionary<string, string>
            {
                ["Évènement"] = Code(e), ["Date d'effet"] = JourFr(e["EVNRC_DATE_EFFET"]), ["Texte de la mention"] = Code(e) is "SUBST" or "SUBRP" ? textes.GetValueOrDefault(Code(e), "") : "",
            }).ToList()),
            ["Actes déposés › Actes déposés"] = Grille((await Q("SELECT * FROM dbo.ACTE_DEPOSE WHERE ACTDP_ID_DPTRC = (SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC = @a) ORDER BY ACTDP_NUM_ORDRE"))
                .Select(a => new Dictionary<string, string> { ["Pièce"] = T(a, "ACTDP_ABREGE_PIECE"), ["Date de l'acte"] = JourFr(a["ACTDP_DATE"]) }).ToList()),
        };

        var lignes = await Q("SELECT * FROM dbo.DIRIGEANT WHERE DRGNT_ID_ACTRC = @a ORDER BY DRGNT_ID_DRGNT");
        var (partants, changent, nouveaux, morales, demenagent) = (new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>(),
            new List<Dictionary<string, string>>(), new List<Dictionary<string, string>>());
        var fermes = new List<(string Fonction, string Nom, string Prenoms)>();
        foreach (var g in lignes.OrderBy(g => T(g, "DRGNT_MODIF_DIRIGEANT_CFE") == "Z"))
        {
            var id = Convert.ToInt32(g["DRGNT_ID_DRGNT"], CultureInfo.InvariantCulture);
            var pp = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT = @x", ("@x", id))).FirstOrDefault();
            var pm = (await LireAsync(v2, "SELECT * FROM dbo.DIRIGEANT_PM WHERE DRGPM_ID_DRGNT = @x", ("@x", id))).FirstOrDefault();
            var (fonction, nom, prenoms) = (T(g, "DRGNT_FONCTION_DIRIGEANT"), pp is not null ? T(pp, "DRGPP_PATRONYME") : T(pm ?? [], "DRGPM_DENOMINATION_USAGE"), pp is null ? "" : T(pp, "DRGPP_PRENOMS_ETAT_CIVIL"));
            var a = await AdresseAsync(v2, g["DRGNT_ID_ADRBS"]);
            switch (T(g, "DRGNT_MODIF_DIRIGEANT_CFE"))
            {
                case "P": partants.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms }); await RouvrirAsync(v3, id); break;
                case "F": fermes.Add((fonction, nom, prenoms)); await RouvrirAsync(v3, id); break;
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
                    morales.Add(new() { ["Fonction"] = fonction, ["Dénomination"] = nom, ["Forme juridique"] = T(pm!, "DRGPM_FORME_JURIDIQUE_UTI"), ["SIREN"] = T(pm!, "DRGPM_NUM_SIREN"),
                        ["Siège — voie"] = Voie(a), ["Siège — code postal"] = T(a, "ADRBS_CODE_POSTAL"), ["Siège — commune"] = T(a, "ADRBS_LOCALITE_POSTALE") });
                    await RetirerAsync(v3, id);
                    break;
                case "M" when coches.Contains("DOMID"):
                    demenagent.Add(new() { ["Fonction"] = fonction, ["Nom"] = nom, ["Prénoms"] = prenoms, ["N° de voie"] = T(a, "ADRBS_NUM_VOIE"), ["Type de voie"] = T(a, "ADRBS_TYPE_VOIE"),
                        ["Voie"] = T(a, "ADRBS_NOM_VOIE"), ["Complément d'adresse"] = T(a, "ADRBS_SUITE_ADRESSE"), ["Code postal"] = T(a, "ADRBS_CODE_POSTAL"), ["Commune"] = T(a, "ADRBS_LOCALITE_POSTALE") });
                    var usage = pp is null ? nom : $"{T(pp, "DRGPP_NOM_USAGE")} {T(pp, "DRGPP_PRENOM_USAGE")}";
                    var avant = Regex.Match(textes.GetValueOrDefault("DOMID", ""), Regex.Escape(usage) + @"\s+Ancienne Adresse : (.*?) (\d{5}) (.*?)\s*(\r|\n|$)");
                    await ExecuterSqlAsync(v3, """
                        INSERT INTO rcs.Adresse (NomVoie, CodePostal, Localite) VALUES (@v, @c, @l);
                        UPDATE rcs.Dirigeant SET IdAdresse = SCOPE_IDENTITY(), IdAction = NULL WHERE IdV2 = @i
                        """, ("@v", avant.Success ? avant.Groups[1].Value : "ADRESSE D'AVANT INCONNUE"), ("@c", avant.Success ? avant.Groups[2].Value : "00000"),
                        ("@l", avant.Success ? avant.Groups[3].Value : "INCONNUE"), ("@i", id));
                    break;
                case var autre: sortie.WriteLine($"  (dirigeant {id} modifie « {autre} » : pas rejoue)"); break;
            }
        }
        // Le premier dirigeant qui demenage se saisit dans les champs, les autres dans la grille : la grille seule suffit a la V3 des qu'il y en a un.
        s["Dirigeants › Dirigeants qui partent"] = Grille(partants);
        s["Dirigeants › Dirigeants qui changent de fonction"] = Grille(changent);
        s["Dirigeants › Autres nouveaux dirigeants"] = Grille(nouveaux);
        s["Dirigeants › Nouveaux dirigeants personnes morales"] = Grille(morales);
        if (coches.Contains("DOMID") && demenagent.Count > 0)
        {
            s["Adresse d'un dirigeant › Adresse d'un dirigeant (DOMID)"] = "true";
            var (premier, e) = (demenagent[0], "Adresse d'un dirigeant › ");
            s[e + "Dirigeant"] = $"{premier["Fonction"]} ; {premier["Nom"]}{(demenagent.Count(x => x["Nom"] == premier["Nom"]) > 1 ? $" ; {premier["Prénoms"]}" : "")}";
            foreach (var c in new[] { "N° de voie", "Type de voie", "Voie", "Complément d'adresse", "Code postal", "Commune" }) s[e + c] = premier[c];
            s[e + "Autres dirigeants qui déménagent"] = Grille(demenagent.Skip(1).ToList());
        }
        if (coches.Contains("CAPI"))
        {
            var capital = (await Q("SELECT c.* FROM dbo.CAPITAL AS c JOIN dbo.INSCRIT_PM ON INSPM_ID_INSPM = CPTL_ID_INSPM WHERE INSPM_ID_DSRCS = @s")).First();
            var ecrit = Regex.Match(textes["CAPI"], @"Ancien capital : ([\d.]+) .*?Nouveau capital : ([\d.]+) ", RegexOptions.Singleline);
            (s["Capital › Modification du capital (CAPI)"], s["Capital › Nouveau capital"], s["Capital › Monnaie"]) = ("true", ecrit.Groups[2].Value, T(capital, "CPTL_MONNAIE"));
            s["Capital › Capital variable"] = Vrai(capital["CPTL_VARIABLE"]) ? "true" : "";
            await ExecuterSqlAsync(v3, "UPDATE rcs.DossierMorale SET MontantCapital = @m WHERE IdDossier = @s",
                ("@m", decimal.Parse(ecrit.Groups[1].Value, CultureInfo.InvariantCulture)), ("@s", dossier));
        }
        if (coches.Contains("DENO"))
        {
            var ecrit = Regex.Match(textes["DENO"], @"Ancienne mention : (.*?)\s*\r?\nNouvelle mention : (.*?)\s*\r?\n");
            (s["Dénomination › Modification de la dénomination (DENO)"], s["Dénomination › Nouvelle dénomination"]) = ("true", ecrit.Groups[2].Value);
            await ExecuterSqlAsync(v3, "UPDATE i SET Denomination = @m FROM rcs.Identite AS i JOIN rcs.DossierMorale AS m ON m.IdIdentite = i.Id WHERE m.IdDossier = @s", ("@m", ecrit.Groups[1].Value), ("@s", dossier));
        }
        s["Éditions › Sans annonce BODACC"] = action["ACTRC_ID_BDCRC"] is null ? "true" : "";
        s["Facturation › Client à facturer"] = T((await LireAsync(v3, """
            SELECT TOP (1) c.Abrege FROM rec.Client AS c WHERE c.Statut = 'A' AND c.Type = 'D' AND NULLIF(c.Abrege, '') IS NOT NULL
              AND EXISTS (SELECT 1 FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.ParDefaut = 1) ORDER BY c.Id DESC
            """)).Single(), "Abrege");
        // Le rang des mentions suit celles du dossier : celles de cette action et des suivantes n'existaient pas encore.
        await ExecuterSqlAsync(v3, "UPDATE rcs.Mention SET Ordre = 0 WHERE IdDossier = @s AND Ordre >= (SELECT MIN(Ordre) FROM rcs.Mention WHERE IdAction = @a)", ("@s", dossier), ("@a", d["DMND_ID_ACTRC"]));

        var numero = await PoserDemandeAsync(v3, d, code, dossier, s);
        await ExecuterSqlAsync(v3, "UPDATE v2.DEMANDE SET DMND_ID_DSRCS = @s, DMND_DATE_CREATION = DATEADD(day, -@j, GETDATE()) WHERE DMND_NUM_DEMANDE = @n", ("@s", dossier), ("@n", numero),
            ("@j", (_jourSource - Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date).Days));
        s["Demande reçue › N° de la demande"] = numero;
        foreach (var vide in s.Where(v => v.Value.Length == 0).Select(v => v.Key).ToList()) s.Remove(vide);
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(3) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", compte);
        var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(greffe, "PROC_MB1"), new GesteEcran(TypeGeste.Creer, [], s), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        sortie.WriteLine($"{code} {d["DMND_ID_DMND"]} ({string.Join(" + ", evenements.Select(Code))}) -> PROC_MB1, demande {numero} : {(int)reponse.StatusCode}");
        sortie.WriteLine("  " + await reponse.Content.ReadAsStringAsync());
        var ecrite = (await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n", ("@n", numero))).Single();
        if (!reponse.IsSuccessStatusCode || T(ecrite, "DMND_ETAT_DEMANDE") != "V") { sortie.WriteLine("  REFUSEE par la V3 : rien a comparer."); return 1; }

        var (ecarts, nonComparees) = (0, new List<string>());
        foreach (var t in TablesModification)
        {
            var (avant, apres) = (await LignesAsync(v2, t.V2, t.Ordre, d), await LignesAsync(v3, t.V3, t.Ordre, ecrite));
            if (avant.Count == 0 && (t.Nom is "FACTURE" or "ARTICLE_UTILISE" or "LIGNE_EDITION" or "BODACC_RCS_XML" or "BODACC_RCS_XML_DET")) { nonComparees.Add($"{t.Nom} ({apres.Count} en V3)"); continue; }
            if (avant.Count != apres.Count) { ecarts++; sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3"); }
            for (var i = 0; i < Math.Min(avant.Count, apres.Count); i++)
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c) && c is not ("EVNRC_NUM_ORDRE" or "MNTOB_NUM_ORDRE")))
                {
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], _jourSource), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], DateTime.Today));
                    // Les dirigeants d'une mention, eux aussi, dans l'ordre ou l'agent les a saisis.
                    if (colonne == "OBSRC_TEXTE_MENTION") (x, y) = (string.Join(" / ", x.Split(" / ").Order()), string.Join(" / ", y.Split(" / ").Order()));
                    if (string.Equals(x, y, StringComparison.OrdinalIgnoreCase)) continue;
                    ecarts++;
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} »");
                }
            if (avant.Count > 0) sortie.WriteLine($"  {t.Nom} : {avant.Count} ligne(s) comparee(s)");
        }
        if (nonComparees.Count > 0) sortie.WriteLine($"  NON COMPARE (la source n'a pas ces lignes pour la demande) : {string.Join(", ", nonComparees)}");
        sortie.WriteLine($"  {code} {d["DMND_ID_DMND"]} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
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
