using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES ETATS D'ENDETTEMENT QUE LA DATE DE FRAICHEUR LIBERE (« Dates de travail », code WINS). Un etat commande avec une inscription attend, EN ATTENTE,
/// que l'inscription soit diffusable ; enregistrer la date de fraicheur les edite. SOURCE : OPE_DATE_TRAVAIL.EditerEtatEndettementCommande
/// (PROC_GESTDATE\OPE_DATE_TRAVAIL.cs:173-456) et CommandeEtatEndettement.GetAllEtatEndettementEtatEtatEnAttenteAndDiffusable
/// (CommandeEtatEndettement.cs:278-298). Par commande :
///   1. une demande LPLURI validee « GESTDATE de la [demande] - [designation] », fille de la demande de l'inscription, son entreprise, son dossier et son inscription ;
///   2. les pseudo-variables de la demande de l'inscription (DATE_CERTIFICAT) passent sur elle ;
///   3. le recapitulatif (GESTDATE_EDIT_LETTRE_ENVOI = 1) et l'etat, puis, toutes commandes faites, les Kbis et les certificats de non-faillite,
///      au client de la demande, sinon a celui de la facture ;
///   4. la commande passe VALIDE (2).
/// ECARTS VOULUS : une maquette absente du greffe laisse la commande en attente et le message la nomme (RIG v2 la passe « échec » et demande d'appeler
/// Amitel) ; le nom du debiteur n'est ecrit qu'une fois dans le libelle de l'etat (RIG v2 l'ecrit deux fois, :392-398). Ce geste n'a jamais servi au
/// greffe de RIG_DEV : ses 13 450 commandes sont toutes des commandes directes (etat 4), aucune demande LPLURI n'y porte ce nom (lu le 24/12/2026).
/// </summary>
internal static class EtatsEndettementLiberes
{
    internal const string Champ = "Éditer les états d'endettement en attente";

    private const string EnAttente = "1", Valide = "2";
    private const string Recapitulatif = "LOT2_RECAP_INS_1_IMP", Etat = "LOT2_ETAT_END_RSM", EtatNavire = "LOT2_ETAT_END_BATEAU", Kbis = "LOT1_KBISXML_1_PDF", NonFaillite = "LOT2_CERT_NON_FAILLI";

    private const string Liberees = """
        FROM v2.COMMANDE_ETAT_ENDETTEMENT AS c JOIN rec.Inscription AS i ON i.Id = c.CMDEND_ID_INEDT
        WHERE c.CMDEND_ETAT_TRAITEMENT = '1' AND i.DateDiffusion <= @fraicheur
        """;

    /// <summary>Le nombre de commandes en attente que <paramref name="fraicheur"/> libere.</summary>
    internal static async Task<int> CompterAsync(SqlConnection cn, SqlTransaction? tx, DateTime? fraicheur, CancellationToken ct)
    {
        if (fraicheur is not { } jour || !await ExisteAsync(cn, tx, ct)) return 0;
        await using var cmd = new SqlCommand($"SELECT COUNT(*) {Liberees}", cn, tx);
        cmd.Parameters.AddWithValue("@fraicheur", jour);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    private static async Task<bool> ExisteAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT OBJECT_ID('v2.COMMANDE_ETAT_ENDETTEMENT')", cn, tx);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }

    private sealed record Commande(int Id, int Demande, string Types, bool Kbis, bool NonFaillite, string Origine, string Navire, int? Entreprise, int? AdresseDebiteur, int Inscription,
                                   string NumeroInscription, string Facture);

    /// <summary>Edite les etats liberes ; rend la phrase du message (vide sans commande), les traces, les demandes ecrites, ou un refus de numerotation.</summary>
    internal static async Task<(string Message, IReadOnlyList<TraceGeste> Traces, IReadOnlyList<int> Demandes, string? Refus)> EditerAsync(GesteEnCours geste, string numeroGestdate,
        DateTime? fraicheur, CancellationToken ct)
    {
        if (await CompterAsync(geste.Base, geste.Transaction, fraicheur, ct) == 0) return ("", [], [], null);
        var commandes = new List<Commande>();
        await using (var r = await geste.LireAsync($"""
            SELECT c.CMDEND_ID_CMDEND, c.CMDEND_ID_DMND, c.CMDEND_TYPE_INS_CMND, c.CMDEND_KBIS, c.CMDEND_CERTIF_NON_FAILLITE, c.CMDEND_ORIGINE, c.CMDEND_NUM_ENR_BTEAU, c.CMDEND_ID_ENTRP,
                   c.CMDEND_ID_ADRBS_DBEND, i.Id AS Inscription, i.NumeroInscription, c.CMDEND_NUMERO_FACTURE {Liberees} ORDER BY c.CMDEND_ID_CMDEND
            """, ct, new SqlParameter("@fraicheur", fraicheur!.Value)))
            while (await r.ReadAsync(ct))
                commandes.Add(new Commande(Convert.ToInt32(r["CMDEND_ID_CMDEND"], CultureInfo.InvariantCulture), Convert.ToInt32(r["CMDEND_ID_DMND"], CultureInfo.InvariantCulture),
                    FormeLigne.Texte(r, "CMDEND_TYPE_INS_CMND"), r["CMDEND_KBIS"] is true, r["CMDEND_CERTIF_NON_FAILLITE"] is true, FormeLigne.Texte(r, "CMDEND_ORIGINE").Trim(),
                    FormeLigne.Texte(r, "CMDEND_NUM_ENR_BTEAU").Trim(), r["CMDEND_ID_ENTRP"] as int?, r["CMDEND_ID_ADRBS_DBEND"] as int?, Convert.ToInt32(r["Inscription"], CultureInfo.InvariantCulture),
                    FormeLigne.Texte(r, "NumeroInscription").Trim(), FormeLigne.Texte(r, "CMDEND_NUMERO_FACTURE").Trim()));

        // Les maquettes du greffe. RIG v2 se passe du certificat de non-faillite quand le greffe ne l'a pas (:283-284) ; les autres sont necessaires.
        var avecRecapitulatif = await EcritureCommandesWeb.ReglageAsync(geste, "GESTDATE_EDIT_LETTRE_ENVOI", ct) == "1";
        var parametres = new Dictionary<string, EditionsRcsV2.ParametreLu>(StringComparer.Ordinal);
        foreach (var code in new[] { Recapitulatif, Etat, EtatNavire, Kbis, NonFaillite })
            if ((await EditionsRcsV2.ParametresAsync(geste, [new EditionsRcsV2.EditionPrevue("", code, 0, EditionsRcsV2.TypeEdition.Immediat, null, null)], ct)).Parametres is { } lus)
                parametres[code] = lus[code];
        if (parametres.TryGetValue(Kbis, out var kbis)) parametres[Kbis] = kbis with { TypeGeneration = "KBIS" };                       // eTypeGeneration.KBIS (:260)
        if (parametres.TryGetValue(NonFaillite, out var nonFaillite)) parametres[NonFaillite] = nonFaillite with { TypeGeneration = "KBIS" };

        var editions = new List<EditionsRcsV2.EditionPrevue>();
        var (traces, demandes, enAttente) = (new List<TraceGeste>(), new List<int>(), new List<string>());
        foreach (var c in commandes)
        {
            var etat = c.Origine == "BATEAU" ? EtatNavire : Etat;
            var debiteur = await DebiteurAsync(geste, c, ct);
            var (dossier, gestion, designation) = await DossierAsync(geste, c.Entreprise, ct);
            var types = c.Types.Split(',', StringSplitOptions.RemoveEmptyEntries).Length > 0;
            var manque = new[] { (types && avecRecapitulatif, Recapitulatif), (types, etat), (c.Kbis && dossier is not null, Kbis) }.Where(x => x.Item1 && !parametres.ContainsKey(x.Item2)).Select(x => x.Item2).ToList();
            if (manque.Count > 0) { enAttente.Add($"inscription {c.NumeroInscription} (maquette {string.Join(", ", manque)} absente du greffe)"); continue; }

            var nom = $"GESTDATE de la {numeroGestdate}" + (designation.Length > 0 ? $" - {designation}" : c.Navire.Length > 0 ? $" - {c.Navire}" : "");
            var (creee, _, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, "LPLURI", nom, ct);
            if (refus is not null) return ("", [], [], refus);
            demandes.Add(creee);
            await EditionsV2.LierAsync(geste, creee, c.Demande, [], ct);
            var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct);
            foreach (var (colonne, valeur) in new (string, int?)[] { ("DMND_ID_AUTRE", debiteur.Entreprise ?? c.Entreprise), ("DMND_ID_DSRCS", dossier), ("DMND_ID_INSCR", c.Inscription) })
                if (valeur is { } v && colonnes.Contains(colonne))
                    await geste.EcrireAsync($"UPDATE v2.DEMANDE SET {colonne} = @v WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@v", v), new SqlParameter("@d", creee));
            await geste.EcrireAsync("UPDATE v2.PSEUDO_VARIABLE SET PSDVR_ID_DEMANDE = @n WHERE PSDVR_ID_DEMANDE = @d", ct, new SqlParameter("@n", creee), new SqlParameter("@d", c.Demande));

            var destinataire = await DestinataireAsync(geste, c, ct);
            EditionsRcsV2.EditionPrevue Prevue(string code, int demande, string? source, string entite, int id, string? libelle)
                => new("", code, demande, EditionsRcsV2.TypeEdition.Immediat, source ?? "", destinataire)
                {
                    Partage = $"commande {c.Id}", Source = new EditionsRcsV2.SourceEdition(entite, id.ToString(CultureInfo.InvariantCulture)), LibelleDocument = libelle,
                };
            if (types)
            {
                if (avecRecapitulatif) editions.Add(Prevue(Recapitulatif, creee, debiteur.Nom, "INSCRIPTION", c.Inscription, "Récapitulatif de l'état d'inscriptions"));
                // L'etat est une edition de la demande de l'inscription, pas de la LPLURI (:404).
                editions.Add(Prevue(etat, c.Demande, null, "CMD_ETAT_END", c.Id, $"Editer un état d'inscriptions - {(c.Origine == "BATEAU" ? c.Navire : debiteur.Nom ?? designation)}"));
            }
            if (dossier is { } d)
            {
                if (c.Kbis) editions.Add(Prevue(Kbis, creee, gestion, "DOSSIER_RCS", d, null));
                if (c.NonFaillite && parametres.ContainsKey(NonFaillite)) editions.Add(Prevue(NonFaillite, creee, gestion, "DOSSIER_RCS", d, null));
            }
            await geste.EcrireAsync($"UPDATE v2.COMMANDE_ETAT_ENDETTEMENT SET CMDEND_ETAT_TRAITEMENT = '{Valide}' WHERE CMDEND_ID_CMDEND = @c AND CMDEND_ETAT_TRAITEMENT = '{EnAttente}'", ct, new SqlParameter("@c", c.Id));
            demandes.Add(c.Demande);
            traces.Add(new TraceGeste("dossier", $"la commande d'état d'endettement de l'inscription {c.NumeroInscription}", c.Id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Etat = "En attente" }, new { Etat = "Validée", Demande = creee }));
        }
        // L'ordre du tableau de RIG v2 : les recapitulatifs et les etats, les Kbis, les certificats (:449-452).
        var ecrites = await EditionsRcsV2.EcrireAsync(geste, null,
            [.. editions.OrderBy(e => e.Parametre switch { Kbis => 1, NonFaillite => 2, _ => 0 })], parametres, "", ct);
        var faites = traces.Count;
        var message = (faites == 0 ? "" : $" {faites} état{(faites > 1 ? "s" : "")} d'endettement en attente édité{(faites > 1 ? "s" : "")} : {ecrites.Count} édition{(ecrites.Count > 1 ? "s" : "")} dans la file.")
                      + (enAttente.Count == 0 ? "" : $" Restent en attente : {string.Join(" ; ", enAttente)}.");
        return (message, traces, [.. demandes.Distinct()], null);
    }

    /// <summary>Le debiteur de la commande : celui de l'inscription a son adresse et de son entreprise, sinon le premier (:203-205) ; son nom (DenoOuDesi).</summary>
    private static async Task<(int? Entreprise, string? Nom)> DebiteurAsync(GesteEnCours geste, Commande c, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) DBEND_ID_RPRTR, COALESCE(NULLIF(DBEND_DENOMINATION, ''), DBEND_DESIGNATION) AS Nom FROM v2.DEBITEUR_END WHERE DBEND_ID_INSCR = @i
            ORDER BY CASE WHEN DBEND_ID_ADRBS = @a AND DBEND_ID_RPRTR = @e THEN 0 ELSE 1 END, DBEND_ID_DBEND
            """, ct, new SqlParameter("@i", c.Inscription), new SqlParameter("@a", (object?)c.AdresseDebiteur ?? DBNull.Value), new SqlParameter("@e", (object?)c.Entreprise ?? DBNull.Value));
        return await r.ReadAsync(ct) ? (r["DBEND_ID_RPRTR"] as int?, FormeLigne.Texte(r, "Nom").Trim() is { Length: > 0 } nom ? nom : null) : (null, null);
    }

    /// <summary>Le dernier dossier de l'entreprise (GetDossierRCSLastByEntreprise : la derniere immatriculation), sinon son non-inscrit, pour sa seule designation.</summary>
    private static async Task<(int? Dossier, string? Gestion, string Designation)> DossierAsync(GesteEnCours geste, int? entreprise, CancellationToken ct)
    {
        if (entreprise is not { } e) return (null, null, "");
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) d.Id, d.Genre, d.NumeroGestion, COALESCE(NULLIF(LTRIM(RTRIM(i.Denomination)), ''), LTRIM(RTRIM(CONCAT(i.Patronyme, ' ', i.Prenom)))) AS Designation
            FROM rcs.Dossier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite WHERE {PersonnesRcs.MemePersonne("d.IdIdentite", "@e")}
            ORDER BY CASE WHEN d.Genre = 'Rcs' THEN 0 ELSE 1 END, d.DateImmatriculation DESC, d.Id DESC
            """, ct, new SqlParameter("@e", e));
        if (!await r.ReadAsync(ct)) return (null, null, "");
        var rcs = FormeLigne.Texte(r, "Genre").Trim() == "Rcs";
        return (rcs ? r.GetInt32(0) : null, rcs ? FormeLigne.Texte(r, "NumeroGestion").Trim() : null, FormeLigne.Texte(r, "Designation").Trim());
    }

    /// <summary>Le client d'expedition de la demande, sinon celui de la facture, avec les references de la facture (:213-229) ; null : document interne.</summary>
    private static async Task<EditionsRcsV2.Destinataire?> DestinataireAsync(GesteEnCours geste, Commande c, CancellationToken ct)
    {
        int? client = null;
        string? references = null;
        if (c.Facture.Length > 0)
            await using (var r = await geste.LireAsync("SELECT TOP (1) FACTU_ID_CLIEN, FACTU_REFERENCES_CLIENT FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE = @n", ct, new SqlParameter("@n", c.Facture)))
                if (await r.ReadAsync(ct)) (client, references) = (r["FACTU_ID_CLIEN"] as int?, FormeLigne.Texte(r, "FACTU_REFERENCES_CLIENT").Trim() is { Length: > 0 } t ? t : null);
        if ((await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct)).Contains("DMND_ID_CLIENT_EXPEDITION"))
            await using (var r = await geste.LireAsync("SELECT DMND_ID_CLIENT_EXPEDITION FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@d", c.Demande)))
                if (await r.ReadAsync(ct) && r[0] is int expedition) client = expedition;
        return client is { } id ? await EditionsRcsV2.DestinataireAsync(geste, id, references, ct) : null;
    }
}
