using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER DE VRAIES FICHES DE JUGE (demande GJUGE de RIG v2) DANS LA V3 et comparer (lot 25 du plan-9ec7f16d, 24/12/2026). RIG_DEV dit quel juge a ete cree ou modifie, pas ce
/// que l'agent y a change : le rejeu ressaisit donc TOUTE la fiche. Creation : le juge est retire de la base V3, puis cree depuis une fiche vierge. Modification : ses champs sont
/// brouilles en base, puis la fiche est remise aux valeurs de la copie de RIG v2. Compares : la ligne JUGE entiere, colonne par colonne, son adresse, la demande et son nom.
/// </summary>
internal static partial class RejouerFormalite
{
    internal static async Task<int> JugeAsync(int idDemande, string adresse, string fichier, TextWriter sortie)
    {
        var jeu = JsonDocument.Parse(File.ReadAllText(fichier)).RootElement;
        string J(string nom) => jeu.GetProperty(nom).GetString()!;
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        if (!BaseJetable.EstServeurLocal(chaine.ConnectionString) || chaine.DataSource != J("serveur")
            || Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase))
        {
            sortie.WriteLine("Refuse : --fichier doit nommer un jeu de dev A SOI, sur le SQL Server que RIGV3_SQL vise.");
            return 2;
        }
        chaine.InitialCatalog = J("copie");
        await using var v2 = new SqlConnection(chaine.ConnectionString);
        await v2.OpenAsync();
        chaine.InitialCatalog = J("baseV3");
        await using var v3 = new SqlConnection(chaine.ConnectionString);
        await v3.OpenAsync();
        var d = (await LireAsync(v2, "SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND = @d AND DMND_CODE_PROSS = 'GJUGE' AND DMND_ETAT_DEMANDE = 'V'", ("@d", idDemande))).SingleOrDefault();
        var nom = d is null ? "" : T(d, "DMND_NOM");
        var creation = nom.StartsWith("Création du juge : ", StringComparison.Ordinal);
        if (d is null || !creation && !nom.StartsWith("Modification du juge : ", StringComparison.Ordinal)) { sortie.WriteLine($"Refuse : {idDemande} n'est pas la creation ni la modification d'un juge de la copie."); return 2; }
        var abrege = nom[(nom.IndexOf(" : ", StringComparison.Ordinal) + 3)..];
        var modele = (await LireAsync(v2, "SELECT * FROM dbo.JUGE WHERE JUG_ABREGE = @a", ("@a", abrege))).SingleOrDefault();
        if (modele is null) { sortie.WriteLine($"{idDemande} : le juge « {abrege} » n'existe plus dans la copie de RIG v2 (supprimé, ou son abrégé a changé)."); return 2; }
        var id = Convert.ToInt32(modele["JUG_ID_JUG"], CultureInfo.InvariantCulture);
        var jour = Convert.ToDateTime(d["DMND_DATE_VALIDATION"], CultureInfo.InvariantCulture).Date;

        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", J("compte"));
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        async Task<Dictionary<string, string>> Fiche(int juge)
            => (await http.GetFromJsonAsync<FicheJugeLue>(RoutesEcransMain.Pour(RoutesFicheJuge.Fiche, J("greffe")).Replace("{id}", juge.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal), web))!
                .Champs.ToDictionary(c => c.Titre, c => c.Valeur);
        // La fiche telle que l'agent la voit, aux valeurs de RIG v2 (la base V3 en part), puis le juge retire ou brouille.
        var saisie = await Fiche(id);
        var borne = (await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS d FROM v2.DEMANDE")).Single()["d"];
        if (creation) await ExecuterSqlAsync(v3, "UPDATE v2.JUGE SET JUG_ABREGE = CONCAT('X', LEFT(JUG_ABREGE, 15)) WHERE JUG_ID_JUG = @i", ("@i", id));
        else
            await ExecuterSqlAsync(v3, """
                UPDATE v2.JUGE SET JUG_NOM = 'BROUILLE', JUG_PRENOM = NULL, JUG_STATUT = NULL, JUG_CHAMBRE = NULL, JUG_SECTION = NULL, JUG_TEXTE_LIE = 'X', JUG_ADRESSE_MAIL = NULL, JUG_ACTIF = 1 - JUG_ACTIF,
                    JUG_TELEPHONE = NULL, JUG_FAX = NULL, JUG_DATE_DEBUT = NULL, JUG_DATE_FIN = NULL, JUG_BUREAU = 'X', JUG_SIGNATURE_DEMAT_TYPE_INSTANCES = NULL, JUG_ID_ADRBS = NULL, JUG_JUGE_IP = '9',
                    JUG_JUGE_ORDO = '9', JUG_PRESIDENCE_REFERE = '9', JUG_PRESIDENCE_AUDIENCE = '9', JUG_JUGE_COMMISSAIRE = '9', JUG_TOP_EXPERIAN = 1 WHERE JUG_ID_JUG = @i
                """, ("@i", id));
        var reponse = await http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesFicheJuge.Gestes, J("greffe")),
            new GesteEcran(creation ? TypeGeste.Creer : TypeGeste.Modifier, creation ? [] : [id.ToString(CultureInfo.InvariantCulture)], saisie), web);
        sortie.WriteLine($"GJUGE {idDemande} ({nom}) : {(int)reponse.StatusCode}");
        var resultat = await reponse.Content.ReadFromJsonAsync<ResultatGeste>(web);
        if (!reponse.IsSuccessStatusCode || resultat is not { Fait: true }) { sortie.WriteLine($"  REFUSEE par la V3 : {resultat?.Message}"); return 1; }

        var ecarts = await ComparerLignesAsync(v2, v3, jour, "DEMANDE", [d], await LireAsync(v3, "SELECT * FROM v2.DEMANDE WHERE DMND_ID_DMND > @n ORDER BY DMND_ID_DMND", ("@n", borne)), sortie);
        // La date du dernier envoi a Experian est posee par l'envoi, apres la fiche ; « top Experian » a 0, le meme des deux cotes, repart au prochain envoi.
        modele.Remove("JUG_DATE_EXPERIAN");
        modele.Remove("JUG_TOP_EXPERIAN");
        var ecrit = (await LireAsync(v3, "SELECT * FROM v2.JUGE WHERE JUG_ID_JUG = @i", ("@i", int.Parse(resultat.Ids![0], CultureInfo.InvariantCulture)))).Single();
        // Une signature jamais reglee est vide ou nulle dans RIG v2 : « Valider » l'ecrit vide.
        ecarts += await ComparerLignesAsync(v2, v3, DateTime.MinValue, "JUGE", [modele], [ecrit], sortie);
        if (Convert.ToString(modele["JUG_ID_ADRBS"], CultureInfo.InvariantCulture)!.Length > 0 != (ecrit["JUG_ID_ADRBS"] is int)) { ecarts++; sortie.WriteLine("  ECART JUGE.JUG_ID_ADRBS : l'adresse manque d'un côté"); }
        else if (ecrit["JUG_ID_ADRBS"] is int neuve)
        {
            const string Colonnes = "SELECT NumeroVoie, ComplementNumero, TypeVoie, NomVoie, SuiteAdresse, BoitePostale, CodePostal, Localite FROM rcs.Adresse WHERE Id = @i";
            ecarts += await ComparerLignesAsync(v2, v3, DateTime.MinValue, "ADRESSE", await LireAsync(v3, Colonnes, ("@i", modele["JUG_ID_ADRBS"])), await LireAsync(v3, Colonnes, ("@i", neuve)), sortie);
        }
        if (creation) await ExecuterSqlAsync(v3, "DELETE FROM v2.JUGE WHERE JUG_ID_JUG = @n; UPDATE v2.JUGE SET JUG_ABREGE = @a WHERE JUG_ID_JUG = @i", ("@n", ecrit["JUG_ID_JUG"]), ("@a", abrege), ("@i", id));
        sortie.WriteLine($"  GJUGE {idDemande} : {ecarts} ecart(s)");
        return ecarts == 0 ? 0 : 4;
    }
}
