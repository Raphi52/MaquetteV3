using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Outils.Copie;

namespace RigV3.Repetition;

/// <summary>
/// DE VRAIS LOTS D'INS_S (Surveillances recues) REJOUES DANS LA V3, ET COMPARES A RIG v2 (lot 6 du plan-30d57fd7, 25/12/2026) : des lots valides depuis 2025 tires au sort (la graine donne toujours
/// les memes), et les plus divers (nouvelle entreprise, plusieurs codes). Chacun revient « à traiter » dans la base V3, chaque surveillance recoit la decision de l'agent par la route des gestes --
/// l'entreprise prise dans celles que l'ecran propose --, le lot est valide ; ce que RIG v2 a ecrit est compare colonne par colonne.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static CasCopie[] LotsInsSAcopier(int nombre, string graine)
    {
        if (graine.Any(c => !char.IsAsciiLetterOrDigit(c))) throw new ArgumentException("--graine : lettres et chiffres seulement");
        var lots = $"""
            SELECT I FROM (SELECT TOP ({nombre.ToString(CultureInfo.InvariantCulture)}) ISLOT_ID_ISLOT AS I FROM dbo.EDI_IS_LOT WHERE ISLOT_ID_DMND IS NOT NULL AND ISLOT_DATE_ARRIVEE >= '20250101'
                ORDER BY HASHBYTES('SHA1', CONCAT('{graine}', ISLOT_ID_ISLOT))) AS a
            UNION SELECT I FROM (SELECT TOP (5) ISLOT_ID_ISLOT AS I FROM dbo.EDI_IS_LOT JOIN dbo.EDI_IS_DEBITEUR ON ISDEB_ID_ISLOT = ISLOT_ID_ISLOT WHERE ISLOT_ID_DMND IS NOT NULL AND ISLOT_DATE_ARRIVEE >= '20250101'
                GROUP BY ISLOT_ID_ISLOT ORDER BY SUM(CASE WHEN ISDEB_TYPE_MOUVEMENT <> '02' OR ISDEB_CODE_CATALOGUE_IP <> '71' THEN 1 ELSE 0 END) DESC, ISLOT_ID_ISLOT DESC) AS b
            """;
        var entreprises = $"SELECT ISDEB_ID_RPRTR FROM dbo.EDI_IS_DEBITEUR WHERE ISDEB_ID_ISLOT IN ({lots}) AND ISDEB_ID_RPRTR IS NOT NULL";
        var demandes = $"SELECT ISLOT_ID_DMND FROM dbo.EDI_IS_LOT WHERE ISLOT_ID_ISLOT IN ({lots})";
        (string Table, string Filtre)[] tables =
        [
            ("EDI_IS_LOT", $"ISLOT_ID_ISLOT IN ({lots})"), ("EDI_IS_DEBITEUR", $"ISDEB_ID_ISLOT IN ({lots})"), ("DEBITEUR_TRANSCOD_NUMDEB", $"DEB_TRSCOD_ID_ENTRP IN ({entreprises})"),
            ("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN (SELECT ISDEB_ID_ADRBS FROM dbo.EDI_IS_DEBITEUR WHERE ISDEB_ID_ISLOT IN ({lots}) UNION SELECT ISDEB_ID_ADRBS_CIBLE FROM dbo.EDI_IS_DEBITEUR WHERE ISDEB_ID_ISLOT IN ({lots}) " +
                             $"UNION SELECT DEB_TRSCOD_ID_ADRBS FROM dbo.DEBITEUR_TRANSCOD_NUMDEB WHERE DEB_TRSCOD_ID_ENTRP IN ({entreprises}))"),
            ("ENTREPRISE", $"ENTRP_ID_RPRTR IN ({entreprises})"), ("DOSSIER_RCS", $"DSSRC_ID_RPRTR IN ({entreprises})"), ("NON_INSCRIT", $"NINSC_ID_RPRTR IN ({entreprises})"),
            ("ETABLISSEMENT", $"ETBLS_ID_DSRCS IN (SELECT DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_RPRTR IN ({entreprises})) OR ETBLS_ID_NINSC IN (SELECT NINSC_ID_NINSC FROM dbo.NON_INSCRIT WHERE NINSC_ID_RPRTR IN ({entreprises}))"),
            ("DEMANDE", $"DMND_ID_DMND IN ({demandes})"), ("LIGNE_RAPP_GENE", $"LRPGN_ID_DMND IN ({demandes})"), ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN ({demandes})"), ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({demandes})"),
            ("EDI_IS_CATALOGUE", "1 = 1"), ("EDI_IS_MOTIF_REJET", "1 = 1"),
        ];
        return [.. tables.Select(t => new CasCopie($"lots INS_S a rejouer : {t.Table}", t.Table, t.Filtre, 100_000))];
    }

    private static readonly string[] TablesInsS = ["DEMANDE", "AFFAIRE", "ARRIVEE", "LIGNE_RAPP_GENE", "DOSSIER_DEMANDE", "DEMANDE_EDITION", "EVENEMENT_ATTENDU", "FACTURE"];

    /// <summary>0 sans ecart, 4 avec, 1 si la V3 refuse, 2 jeu inutilisable.</summary>
    internal static async Task<int> LotsInsSAsync(string adresse, string fichier, TextWriter sortie)
    {
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        var copie = new SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs()) { InitialCatalog = jeu.GetProperty("copie").GetString()!, MultipleActiveResultSets = true };
        if (await OuvrirJeuAsync(fichier, sortie, copie.ConnectionString) is not { } bases) return 2;
        await using var v2 = bases.V2;
        await using var v3 = bases.V3;
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", bases.Compte);
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<ResultatGeste> Jouer(string nom, string id, Dictionary<string, string>? valeurs = null)
        {
            var r = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(bases.Greffe, "PROC_INS_S"), new GesteEcran(TypeGeste.Agir, [id], valeurs ?? []) { Nom = nom }, json);
            return r.IsSuccessStatusCode ? (await r.Content.ReadFromJsonAsync<ResultatGeste>(json))! : new ResultatGeste(false, $"{(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        }

        var lots = await LireAsync(v2, "SELECT * FROM dbo.EDI_IS_LOT WHERE ISLOT_ID_DMND IS NOT NULL AND ISLOT_DATE_ARRIVEE >= '20250101' AND EXISTS (SELECT 1 FROM dbo.DEMANDE WHERE DMND_ID_DMND = ISLOT_ID_DMND) ORDER BY ISLOT_ID_ISLOT");
        var parColonne = new Dictionary<string, int>(StringComparer.Ordinal);
        var (refus, surveillances, egales, proposees, office, demandes, demandesEgales) = (0, 0, 0, 0, 0, 0, 0);
        var tables = TablesDemande.Where(t => TablesInsS.Contains(t.Nom)).ToArray();
        foreach (var lot in lots)
        {
            var (id, numero) = ((int)lot["ISLOT_ID_ISLOT"]!, T(lot, "ISLOT_NUMERO_EDI"));
            await ExecuterSqlAsync(v3, """
                UPDATE v2.EDI_IS_DEBITEUR SET ISDEB_ID_RPRTR = NULL, ISDEB_ID_ADRBS_CIBLE = NULL, ISDEB_ID_TRSCOD = NULL, ISDEB_ETAT_TRAITEMENT = 'A', ISDEB_TYPE_MOUVEMENT = '00' WHERE ISDEB_ID_ISLOT = @l;
                UPDATE v2.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'A', ISLOT_ID_UTLST = NULL, ISLOT_ID_DMND = NULL, ISLOT_DATE_CLOTURE = NULL WHERE ISLOT_ID_ISLOT = @l;
                """, ("@l", id));
            var recues = await LireAsync(v2, "SELECT * FROM dbo.EDI_IS_DEBITEUR WHERE ISDEB_ID_ISLOT = @l ORDER BY ISDEB_ID_ISDEB", ("@l", id));
            foreach (var s in recues)
            {
                surveillances++;
                var cle = "S" + T(s, "ISDEB_ID_ISDEB");
                var (accepte, nouvelle) = (T(s, "ISDEB_ETAT_TRAITEMENT") == "V", T(s, "ISDEB_TYPE_MOUVEMENT") == "03");
                var saisie = new Dictionary<string, string>(StringComparer.Ordinal) { ["Décision › Décision"] = accepte ? "Acceptée" : "Rejetée" };
                if (!accepte) saisie["Décision › Motif de rejet"] = T(s, "ISDEB_TYPE_MOUVEMENT");
                else
                {
                    var fiche = (await http.GetFromJsonAsync<FicheEcran>(RoutesEcransGeneres.FichePour(bases.Greffe, "PROC_INS_S", cle), json))!;
                    var lignes = fiche.Sections.Single(x => x.Titre == "Entreprises trouvées").Champs[0].Lignes;
                    string[]? choix = null;
                    foreach (var p in lignes)
                        if ((await LireAsync(v3, p[0][0] == 'D' ? "SELECT IdIdentite AS E FROM rcs.Dossier WHERE Id = @x" : "SELECT IdIdentite AS E FROM rcs.NonInscrit WHERE Id = @x", ("@x", int.Parse(p[0][1..], CultureInfo.InvariantCulture))))
                            .FirstOrDefault()?["E"] is { } e && Equals(e, s["ISDEB_ID_RPRTR"]))
                        {
                            choix ??= p;
                            if (p[1] == T(s, "ISDEB_ID_ADRBS_CIBLE")) { choix = p; break; }
                        }
                    if (choix is not null) proposees++;
                    string Deja(string champ) => fiche.Sections.Single(x => x.Titre == "Débiteur").Champs.Single(c => c.Libelle == champ).Valeur;
                    if (choix is not null && Deja("Entreprise retenue") == choix[0]) office++;
                    // Une entreprise creee ce jour-la est aujourd'hui dans la base : elle se retient.
                    saisie["Débiteur › Entreprise retenue"] = choix?[0] ?? "E" + T(s, "ISDEB_ID_RPRTR");
                    saisie["Débiteur › Adresse retenue"] = T(s, "ISDEB_ID_ADRBS_CIBLE");
                }
                if (await Jouer("Enregistrer la décision", cle, saisie) is { Fait: false } r) { refus++; sortie.WriteLine($"  REFUS {numero} {cle} : {r.Message} {string.Join(" ; ", (r.Erreurs ?? []).Select(e => e.Message))}"); }
                var neuve = (await LireAsync(v3, "SELECT * FROM v2.EDI_IS_DEBITEUR WHERE ISDEB_ID_ISDEB = @i", ("@i", s["ISDEB_ID_ISDEB"]))).Single();
                var faux = s.Keys.Where(c => neuve.ContainsKey(c) && !(c == "ISDEB_TYPE_MOUVEMENT" && nouvelle) && T(s, c) != T(neuve, c)).ToList();
                if (faux.Count == 0) egales++;
                foreach (var c in faux)
                {
                    parColonne[c] = parColonne.GetValueOrDefault(c) + 1;
                    if (parColonne[c] <= 3) sortie.WriteLine($"  ECART {numero}/{cle} {c} : V2 « {T(s, c)} », V3 « {T(neuve, c)} »");
                }
            }
            if (await Jouer("Valider le lot dans RIG", "L" + id.ToString(CultureInfo.InvariantCulture)) is { Fait: false } v) { refus++; sortie.WriteLine($"  REFUS validation {numero} : {v.Message}"); continue; }
            var apres = (await LireAsync(v3, "SELECT * FROM v2.EDI_IS_LOT WHERE ISLOT_ID_ISLOT = @l", ("@l", id))).Single();
            demandes++;
            var ecarts = await ComparerDemandeAsync(v2, v3, (int)lot["ISLOT_ID_DMND"]!, (int)apres["ISLOT_ID_DMND"]!, DateTime.MinValue, DateTime.MinValue, $"lot {numero}", sortie, parColonne, tables,
                // RIG v2 laisse vide le numero d'arrivee de ces demandes (278 sur 278 depuis 2025) : la V3 en donne un.
                sauf: "ARRV_NUM_ARRIVEE");
            if (T(apres, "ISLOT_ETAT_TRAITEMENT") != "V") { ecarts++; parColonne["EDI_IS_LOT.ETAT"] = parColonne.GetValueOrDefault("EDI_IS_LOT.ETAT") + 1; }
            if (ecarts == 0) demandesEgales++;
        }
        sortie.WriteLine($"{lots.Count} lots rejoues, {refus} refus ; surveillances {egales} identiques sur {surveillances} ; validations {demandesEgales} identiques sur {demandes}");
        sortie.WriteLine($"  entreprise de l'agent dans la liste proposee : {proposees} sur {surveillances}, retenue d'office {office} fois");
        sortie.WriteLine($"  lignes comparees : {string.Join(", ", _comparees.Where(c => c.Value > 0).Select(c => $"{c.Key} {c.Value}"))}");
        foreach (var (colonne, n) in parColonne.OrderByDescending(p => p.Value)) sortie.WriteLine($"  {n,5} {colonne}");
        return refus > 0 ? 1 : parColonne.Count > 0 ? 4 : 0;
    }
}
