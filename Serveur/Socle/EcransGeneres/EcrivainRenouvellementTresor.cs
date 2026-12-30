using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.EcrivainInscriptionsEndettement;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Renouveler le privilège du Trésor » (RENTP) : l'agent cherche le débiteur, choisit une de ses inscriptions du Trésor renouvelables, corrige ce qui change, renouvelle. Plan-502d009e, lot 5, 30/12/2026.
///
/// UN SEUL MOTEUR : le renouvellement est celui de « Inscriptions d'endettement » par le numéro de l'inscription renouvelée (<see cref="EcrivainInscriptionsEndettement"/>, qui porte
/// Inscription.RenouvelerInscription, Inscription.cs:1392-1418). Cet écran remplit sa saisie d'après l'ancienne inscription et la lui confie dans la même transaction : numéro, mentions, radiation, facture et
/// éditions sont les siens, sa demande aussi (CINS). La liste : LecteurRenouvellementTresor (GetInscriptionsDuTresorARenouveler, :1365-1386).
/// ÉCARTS : une inscription à la fois, comme chaque passage de RIG v2 (chacune a sa facture) ; le créancier et le montant sont repris de l'ancienne, à corriger, quand RIG v2 les faisait retaper.
/// </summary>
internal sealed class EcrivainRenouvellementTresor : IEcrivainEcran
{
    public string Procedure => "PROC_RENTP";
    public string Ecran => "Renouveler le privilège du Trésor";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Confirmer];

    /// <summary>Ce que l'agent corrige : les champs de « Inscriptions d'endettement », sous le même nom, que son écrivain relit tels quels.</summary>
    internal static readonly (string Section, string[] Champs)[] Champs =
    [
        (Inscription, [ChampDate]), (Creance, [ChampMontant, ChampExpiration]), (Creancier, [ChampNom, ChampSirenCreancier, ChampAdresse, ChampCodePostal, ChampVille, ChampDomicile]),
        (FacturationV2.Etape, [FacturationV2.ChampClient, FacturationV2.ChampExpedition, FacturationV2.ChampArticles, ChampFraisPostaux]),
        (EditionsRcsV2.Etape, [SansLettreEnvoi, SansRecepisse, SansBordereau, SansFacture]),
    ];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [{ Length: > 1 } cle] || cle[0] != 'I' || !int.TryParse(cle[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser("Choisissez une seule inscription à renouveler : chacune a sa facture.");
        var valeurs = await ReprendreAsync(geste.Base, geste.Transaction, id, ct);
        if (valeurs.Count == 0) return IssueGeste.Refuser("Cette inscription n'existe plus dans la base du greffe : relancez la recherche.");
        if (!valeurs.ContainsKey(GesteEcran.Cle(Debiteur, ChampGestion)) && !valeurs.ContainsKey(GesteEcran.Cle(Debiteur, ChampSiren)))
            return IssueGeste.Refuser("Le débiteur de cette inscription n'a ni dossier au registre ni SIREN : rapprochez-le d'une entreprise (« Transférer des inscriptions »), puis renouvelez.");
        var permis = Champs.SelectMany(s => s.Champs.Select(c => GesteEcran.Cle(s.Section, c))).ToHashSet(StringComparer.Ordinal);
        foreach (var (champ, valeur) in geste.Demande.Valeurs) if (permis.Contains(champ)) valeurs[champ] = valeur;

        var moteur = geste.Pour(new GesteEcran(TypeGeste.Creer, [], valeurs));
        IssueGeste issue;
        try { issue = await new EcrivainInscriptionsEndettement().JouerAsync(moteur, ct); }
        finally
        {
            // Ce que « Vérifier » a calculé (les articles, le client) revient sur cet écran, dont les champs ont les mêmes noms.
            foreach (var (champ, valeur) in moteur.Calcule.Propositions)
                if (permis.Contains(champ) && champ.Split(" › ", 2) is [var section, var libelle]) geste.Proposer(section, libelle, valeur);
            foreach (var phrase in moteur.Calcule.Calculs) geste.Calculer(phrase);
        }
        return issue switch
        {
            // Le rappel sur les bateaux ne concerne pas le Trésor.
            IssueGeste.Fait fait => fait with { Message = fait.Message.Replace(NonRepris, "", StringComparison.Ordinal).TrimEnd() },
            IssueGeste.Refus { Erreurs.Length: > 0 } refus => Traduire(refus, permis),
            _ => issue,
        };
    }

    /// <summary>Un refus sur un champ que cet écran n'a pas (le débiteur, l'inscription renouvelée) se dit sans champ ; l'article manquant, sans le nom de la table qui le cherche.</summary>
    private static IssueGeste Traduire(IssueGeste.Refus refus, HashSet<string> permis)
    {
        var articles = GesteEcran.Cle(FacturationV2.Etape, FacturationV2.ChampArticles);
        ChampEnErreur Clair(ChampEnErreur e) => e.Champ == articles && e.Message.IndexOf("Saisissez l", StringComparison.Ordinal) is > 0 and var i
            ? e with { Message = "Aucun article de renouvellement n'est réglé pour le privilège du Trésor. " + e.Message[i..].Replace("que la V3 a calculés", "déjà calculés", StringComparison.Ordinal) } : e;
        var (ici, ailleurs) = (refus.Erreurs.Where(e => permis.Contains(e.Champ)).Select(Clair).ToArray(), refus.Erreurs.Where(e => !permis.Contains(e.Champ)).Select(e => e.Message).ToArray());
        return new IssueGeste.Refus(string.Join(" ", ailleurs.Concat(ici.Select(e => e.Message)))) { Erreurs = ici, Propositions = refus.Propositions, Remplacements = refus.Remplacements };
    }

    /// <summary>La saisie de la nouvelle inscription, d'après l'ancienne : ses débiteurs, ses créanciers, son montant. Vide si elle n'existe plus.</summary>
    internal static async Task<Dictionary<string, string>> ReprendreAsync(SqlConnection cn, SqlTransaction? tx, int inscription, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        void Poser(string section, string champ, string valeur) { if (valeur.Length > 0) valeurs[GesteEcran.Cle(section, champ)] = valeur; }
        SqlCommand Lire(string sql)
        {
            var cmd = new SqlCommand(sql, cn, tx);
            cmd.Parameters.AddWithValue("@i", inscription);
            return cmd;
        }
        await using (var cmd = Lire("SELECT NumeroInscription, MontantTotal, Monnaie FROM rcs.Surete WHERE Id = @i"))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return valeurs;
            Poser(Inscription, ChampType, TypeTresor);
            Poser(Inscription, ChampRenouvelee, FormeLigne.Texte(r, "NumeroInscription"));
            Poser(Creance, ChampMontant, r["MontantTotal"] is decimal m ? m.ToString("0.00", CultureInfo.GetCultureInfo("fr-FR")) : "");
            Poser(Creance, ChampMonnaie, FormeLigne.Texte(r, "Monnaie"));
        }
        var autres = new List<Dictionary<string, string>>();
        await using (var cmd = Lire($"""
            SELECT b.Denomination, b.Designation, b.Siren, b.FormeJuridique, (SELECT TOP (1) d.NumeroGestion FROM rcs.Dossier AS d JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE e.IdPersonne = b.IdPersonne AND d.Genre = 'Rcs' ORDER BY d.Id DESC) AS Gestion
            FROM {SuretesRcs.Parties} AS b WHERE b.IdSurete = @i AND b.Qualite = N'{SuretesRcs.Debiteur}' ORDER BY b.Ordre, b.Id
            """))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            for (var rang = 0; await r.ReadAsync(ct); rang++)
            {
                var (gestion, siren) = (FormeLigne.Texte(r, "Gestion"), FormeLigne.Texte(r, "Siren"));
                if (rang > 0) { autres.Add(new() { [ColGestion] = gestion, [ColSiren] = gestion.Length > 0 ? "" : siren }); continue; }
                Poser(Debiteur, ChampGestion, gestion);
                if (gestion.Length > 0 || siren.Length == 0) continue;
                Poser(Debiteur, ChampHorsRcs, "true");
                Poser(Debiteur, ChampSiren, siren);
                Poser(Debiteur, ChampDenominationDebiteur, FormeLigne.Texte(r, "Denomination") is { Length: > 0 } nom ? nom : FormeLigne.Texte(r, "Designation"));
                Poser(Debiteur, ChampFormeDebiteur, FormeLigne.Texte(r, "FormeJuridique"));
            }
        if (autres.Count > 0) Poser(SectionAutresDebiteurs, ChampAutresDebiteurs, JsonSerializer.Serialize(autres));
        var suivants = new List<Dictionary<string, string>>();
        var creanciers = await ContenuInscriptionV2.LireAsync(cn, tx, ContenuInscriptionV2.Creanciers, inscription, ct);
        foreach (var (c, rang) in creanciers.Select((c, n) => (c.Cellules, n)))
        {
            if (rang > 0)
            {
                suivants.Add(new[] { ColNom, ColForme, ColVilleRcs, ColAdresse, ColCodePostal, "SIREN", "Ville", "Domicile élu" }.ToDictionary(k => k, k => c.GetValueOrDefault(k, "")));
                continue;
            }
            Poser(Creancier, ChampNom, c["Nom"]);
            Poser(Creancier, ChampForme, c["Forme juridique"]);
            Poser(Creancier, ChampSirenCreancier, c["SIREN"]);
            Poser(Creancier, ChampVilleRcs, c["Ville du RCS"]);
            Poser(Creancier, ChampAdresse, c["Adresse"]);
            Poser(Creancier, ChampCodePostal, c["Code postal"]);
            Poser(Creancier, ChampVille, c["Ville"]);
            Poser(Creancier, ChampDomicile, c["Domicile élu"]);
        }
        if (suivants.Count > 0) Poser(SectionAutresCreanciers, ChampAutresCreanciers, JsonSerializer.Serialize(suivants));
        return valeurs;
    }
}
