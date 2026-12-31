using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// UNE DEMANDE SUR UNE INSCRIPTION EXISTANTE : ce que PROC_RADINS (radier), PROC_REN (renouveler) et PROC_XINS (corriger) partagent dans RIG v2 par leur mère
/// PROC_INSCRIPTION_GENERIQUE et leur étape d'entrée OPE_NUM_INSCRIPTION. Lot 11 du plan-9ec7f16d, 23/12/2026.
///
/// UNE INSCRIPTION SUR BATEAU se traite comme les autres (lot 7 du plan-502d009e) : seule une hypothèque maritime dont l'envoi au portail des sûretés
/// mobilières est en cours attend (EtatMaritimeV2), dans un greffe qui les envoie ; cet envoi est éteint d'office.
///
/// L'agent part de l'INSCRIPTION (« I&lt;id&gt; ») : la demande naît avec sa décision. Une demande réclamée ou en attente se reprend par sa ligne (« D&lt;id&gt; »).
/// </summary>
internal static class DemandeInscriptionV2
{
    internal sealed record Inscription(int Id, string Numero, string Type, DateTime Date, DateTime? Peremption, bool Renouvelable, bool Bateau, string? Registre);

    /// <summary>L'inscription visée et la demande décidée (Id 0 : à créer).</summary>
    internal sealed record Cible(Inscription Inscription, EcrivainMentionsEnMarge.Demande Demande);

    internal static async Task<(Cible? Cible, IssueGeste? Refus)> CibleAsync(GesteEnCours geste, string processus, string quoi, Func<Inscription, string, string> nom, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [{ Length: > 1 } texte] || !int.TryParse(texte[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || texte[0] is not ('I' or 'D'))
            return (null, IssueGeste.Refuser("Choisissez une seule inscription dans la liste."));
        var (idDemande, idInscription, numero, etat, libelle) = (0, id, "", "", "");
        if (texte[0] == 'D')
        {
            await using var r = await geste.LireAsync($"""
                SELECT d.IdSurete AS DMND_ID_INSCR, d.NumeroDemande AS DMND_NUM_DEMANDE, d.Etat AS DMND_ETAT_DEMANDE, e.Libelle AS EtatLibelle FROM rcs.DemandeLiee AS d WITH (UPDLOCK, HOLDLOCK)
                LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat WHERE d.Id = @id AND d.CodeFonction = @p AND d.IdSurete IS NOT NULL
                """, ct, new SqlParameter("@id", id), new SqlParameter("@p", processus));
            if (!await r.ReadAsync(ct)) return (null, IssueGeste.Refuser("Cette demande n'existe plus dans la base du greffe."));
            (idDemande, idInscription) = (id, r.GetInt32(0));
            (numero, etat, libelle) = (FormeLigne.Texte(r, "DMND_NUM_DEMANDE"), FormeLigne.Texte(r, "DMND_ETAT_DEMANDE"), FormeLigne.Texte(r, "EtatLibelle"));
        }
        if (await LireAsync(geste.LireAsync, idInscription, true, ct) is not { } i) return (null, IssueGeste.Refuser("Cette inscription n'existe plus dans la base du greffe."));
        if (etat is "V" or "T" or "O") return (null, IssueGeste.Refuser($"La demande {numero} est close (« {libelle} ») : elle se relit, rien ne s'y enregistre."));
        // Une hypothèque maritime attend la fin de son envoi au portail des sûretés mobilières (EtatMaritimeV2) ; les autres inscriptions sur bateau se traitent comme les autres.
        if (await EtatMaritimeV2.RefusAsync(geste.LireAsync, i, EtatMaritimeV2.DuProcessus(processus), ct) is { } attente) return (null, IssueGeste.Refuser(attente));
        var debiteur = "";
        await using (var r = await geste.LireAsync($"SELECT TOP (1) COALESCE(NULLIF(Denomination, ''), Designation, '') AS Nom FROM {SuretesRcs.Parties} WHERE IdSurete = @i AND Qualite = N'{SuretesRcs.Debiteur}' ORDER BY Ordre, Id", ct,
                         new SqlParameter("@i", i.Id)))
            if (await r.ReadAsync(ct)) debiteur = FormeLigne.Texte(r, "Nom");
        var (d, refus) = await DemandeRsmV2.LireAsync(geste, new(idDemande, numero, nom(i, debiteur), etat, libelle.Length > 0 ? libelle : "À saisir", i.Id, i.Numero) { Processus = processus, Quoi = quoi }, ct);
        return d is null ? (null, refus) : (new Cible(i, d), null);
    }

    /// <param name="verrou">Vrai : l'inscription est tenue jusqu'à la fin de la transaction du geste.</param>
    internal static async Task<Inscription?> LireAsync(Lecture lire, int id, bool verrou, CancellationToken ct)
    {
        await using var r = await lire($"""
            SELECT Id, NumeroInscription, TypeSurete, DateInscription, DatePeremption, EstRenouvelable, IdNavire, NumeroRegistre FROM rcs.Surete {(verrou ? "WITH (UPDLOCK, HOLDLOCK) " : "")}WHERE Id = @i
            """, ct, new SqlParameter("@i", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Inscription(id, FormeLigne.Texte(r, "NumeroInscription"), FormeLigne.Texte(r, "TypeSurete"), r.GetDateTime(3), r.IsDBNull(4) ? null : r.GetDateTime(4), r["EstRenouvelable"] is true,
            r["IdNavire"] is not DBNull, FormeLigne.Texte(r, "NumeroRegistre") is { Length: > 0 } registre ? registre : null);
    }

    /// <summary>Lire, dans la transaction d'un geste (GesteEnCours.LireAsync) ou hors de tout geste (une fiche, LectureV2).</summary>
    internal delegate Task<SqlDataReader> Lecture(string sql, CancellationToken ct, params SqlParameter[] parametres);

    /// <summary>
    /// LES REFUS D'ENTRÉE, dans l'ordre et aux mots de RIG v2 (OPE_NUM_INSCRIPTION.cs:149-186) : une autre demande est en cours ; <paramref name="ouverte"/> : l'inscription est radiée ou périmée,
    /// sauf pour une demande en réclamation ; <paramref name="renouvelable"/> : elle ne se renouvelle pas, ou l'est déjà. Null : l'inscription passe.
    /// </summary>
    internal static Task<string?> RefusEntreeAsync(GesteEnCours geste, Cible c, bool ouverte, bool renouvelable, CancellationToken ct)
        => RefusEntreeAsync(geste.LireAsync, c.Inscription, c.Demande.Id, ouverte && c.Demande.Etat != "N", renouvelable, "CodeFonction", ct);

    /// <summary>Les mêmes refus, pour qui n'a pas de geste : la fiche d'une inscription grise ses boutons par eux (LecteurRechercheInscriptions.cs).</summary>
    /// <param name="traitement">La colonne qui nomme la demande en cours : son code de fonction, ou son libellé (<see cref="LibelleTraitement"/>).</param>
    internal static async Task<string?> RefusEntreeAsync(Lecture lire, Inscription i, int idDemande, bool ouverte, bool renouvelable, string traitement, CancellationToken ct)
    {
        await using (var r = await lire($"SELECT TOP (1) d.NumeroDemande AS DMND_NUM_DEMANDE, d.{traitement} AS Traitement FROM (SELECT x.*, {LibelleSql} AS {LibelleTraitement} FROM rcs.DemandeLiee AS x) AS d WHERE d.IdSurete = @i AND d.EstEnCours = 1 AND d.Id <> @d", ct,
                         new SqlParameter("@i", i.Id), new SqlParameter("@d", idDemande)))
            if (await r.ReadAsync(ct)) return $"Une demande est en cours sur cette inscription : {FormeLigne.Texte(r, "DMND_NUM_DEMANDE")} ({FormeLigne.Texte(r, "Traitement")}).";
        if (ouverte)
        {
            await using (var r = await lire($"SELECT TOP (1) DateEffet FROM rcs.FormaliteSurete WHERE IdSurete = @i AND Nature = N'{SuretesRcs.Radiation}' ORDER BY Ordre", ct, new SqlParameter("@i", i.Id)))
                if (await r.ReadAsync(ct)) return $"Inscription radiée le {FormeLigne.Date(r.GetDateTime(0))}.";
            if (i.Peremption is { } p && await FraicheurAsync(lire, ct) > p) return $"Inscription périmée le {FormeLigne.Date(p)}.";
        }
        if (!renouvelable) return null;
        await using (var r = await lire("SELECT TOP (1) DateInscription, NumeroInscription FROM rcs.Surete WHERE IdSuretePrecedente = @i ORDER BY Id DESC", ct, new SqlParameter("@i", i.Id)))
            if (await r.ReadAsync(ct)) return $"Inscription déjà renouvelée le {FormeLigne.Date(r.GetDateTime(0))} sous le numéro {FormeLigne.Texte(r, "NumeroInscription")}.";
        return i.Renouvelable ? null : "Inscription non renouvelable.";
    }

    /// <summary>Le libellé du traitement d'une demande « x » (soc.Fonction), à défaut son code.</summary>
    internal const string LibelleTraitement = "LibelleTraitement";
    private const string LibelleSql = "COALESCE((SELECT f.Libelle FROM soc.Fonction AS f WHERE f.Code = x.CodeFonction), x.CodeFonction)";

    /// <summary>La date de fraîcheur des inscriptions (« WINS ») : une péremption d'avant elle est périmée. Null : la base n'en a pas.</summary>
    internal static async Task<DateTime?> FraicheurAsync(Lecture lire, CancellationToken ct)
    {
        await using var r = await lire("SELECT DateFraicheur FROM ref.DateTravail WHERE Code = 'WINS' AND EstActif = 1", ct);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetDateTime(0) : null;
    }

    /// <summary>L'inscription radiée : sa radiation passe au registre sous le numéro de l'inscription (Inscription.Sauve l'impose à la radiation, Inscription.cs:1784-1790). Rend son identifiant.</summary>
    internal static Task<int> RadierAsync(GesteEnCours geste, Inscription i, DateTime travail, string? texte, CancellationToken ct)
        => SuretesRcs.AjouterFormaliteAsync(geste, i.Id, SuretesRcs.Radiation, travail, i.Registre, ct, effet: travail, texte: texte);

    /// <summary>La demande validée, créée si elle ne l'est pas : son inscription, son numéro indicatif, son nom, ses numéros, sa formalité, sa date.</summary>
    internal static async Task<(CreationV2.DemandeCreee? Demande, string? Refus)> ValiderAsync(GesteEnCours geste, EcrivainMentionsEnMarge.Demande d, string nom, int idInscription, string indicatif,
        string? numeros, int? formalite, CancellationToken ct)
    {
        if (d.Id == 0)
        {
            var (creee, refus) = await EcrivainMentionsEnMarge.CreerAsync(geste, d, ct, "V");
            if (creee is null) return (null, refus);
            d = creee;
        }
        else await RapportAsync(geste, d.Id, "V", ct);
        var (demande, refusReprise) = await DepotsRcsV2.ReprendreDemandeAsync(geste, d.Id, "V", ct);
        if (demande is null) return (null, refusReprise);
        await geste.EcrireAsync($"""
            UPDATE rcs.Demande SET ValideeLe = @maintenant, Nom = LEFT(@nom, 255), NumeroIndicatif = LEFT(@indicatif, 14), Numeros = LEFT(@numeros, 128) WHERE Id = @id;{DemandesRcs.Lier("IdSurete", "@i", "@id")}{DemandesRcs.Lier("IdFormaliteSurete", "@formalite", "@id")}
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", DemandeRsmV2.Nom(d, nom)), new SqlParameter("@i", idInscription), new SqlParameter("@indicatif", indicatif),
            new SqlParameter("@numeros", (object?)numeros ?? DBNull.Value), new SqlParameter("@formalite", (object?)formalite ?? DBNull.Value), new SqlParameter("@id", d.Id));
        return (demande, null);
    }

    /// <summary>La ligne du rapport général d'une reprise : RIG v2 numérote 1 chaque session d'une demande d'inscription (LRPGN_NUM_LIGNE = 1 sur les 55 lignes des 44 demandes RAD_INS et REN tirées au sort,
    /// dont 11 réclamées puis validées).</summary>
    internal static async Task RapportAsync(GesteEnCours geste, int idDemande, string etat, CancellationToken ct)
        => await CreationV2.EcrireLigneRapportAsync(geste, idDemande, await DemandesRcs.CompteAsync(geste, ct), 1, etat, ct);

    /// <summary>Le commentaire de l'article d'une inscription : « |N° &lt;numéro&gt; : &lt;débiteurs sur 100 caractères&gt; » (_SIZE_DEBITEURS_FACT, PROC_INSCRIPTION_GENERIQUE.cs:32).</summary>
    internal static string Commentaire(string numero, string debiteurs) => $"|N° {numero} : {(debiteurs.Length > 100 ? debiteurs[..100] : debiteurs)}";

    /// <summary>La case qui valide sans facture (MODE_FACTURATION autre que FACTURER, PROC_RADINS.cs:149) : le client reste celui des éditions. Mesuré : la radiation D2522601199, sans article.</summary>
    internal const string NePasFacturer = "Ne pas facturer";

    /// <summary>La facture préparée, ou le seul client quand l'agent ne facture pas ; un refus sinon.</summary>
    internal sealed record Facturation(FacturationV2.Preparation? Preparation, FacturationV2.ClientChoisi? Client, FacturationV2.ClientChoisi? Expedition);

    internal static async Task<(Facturation? Facturation, IssueGeste? Refus)> PreparerAsync(GesteEnCours geste, string processus, int idInscription, IReadOnlyList<FacturationV2.ArticleDemande> articles, DateTime travail,
        CancellationToken ct, int? compteDeclarant = null)
    {
        var creancier = await EcrivainMentionsEnMarge.CreancierAsync(geste, idInscription, ct);
        if (Coche(geste.Valeur(FacturationV2.Etape, NePasFacturer)))
        {
            var (client, expedition, refusClient) = await FacturationV2.ClientsAsync(geste, null, processus, ct, creancier, compteDeclarant);
            return client is null ? (null, refusClient) : (new Facturation(null, client, expedition), null);
        }
        var (preparee, refus) = await FacturationV2.PreparerAsync(geste, null, processus, articles, travail, false, ct, clientPropose: creancier, clientParDefaut: compteDeclarant);
        return preparee is null ? (null, refus) : (new Facturation(preparee, null, preparee.Expedition), null);
    }

    /// <summary>
    /// Les éditions écrites, toutes adressées au client d'expédition s'il y en a un, sinon au client facturé -- la facture aussi (_AddDestinataire, PROC_INSCRIPTION_GENERIQUE.cs:527-537 ; mesuré sur la
    /// radiation D2526900440 : facturée à CA SRA, ses quatre éditions à la caisse de Grenoble). Leur rang, leurs paramètres et leur envoi au poste (8), comme RIG v2 les pose sur chacune.
    /// </summary>
    internal static async Task<IReadOnlyList<EditionsRcsV2.EditionEcrite>> EcrireEditionsAsync(GesteEnCours geste, IEnumerable<EditionsRcsV2.EditionPrevue> prevues,
        IReadOnlyDictionary<string, EditionsRcsV2.ParametreLu> parametres, string numeroDemande, CancellationToken ct, Func<EditionsRcsV2.EditionPrevue, int, (int Rang, string Numero)>? dansLeLot = null)
        => await EditionsRcsV2.EcrireAsync(geste, null, [.. EditionsRcsV2.Retenues(geste, prevues).Select((p, n) => p with
        {
            Colonnes = new Dictionary<string, object?>
            {
                ["DMNED_NUM_ORDRE_GROUPE"] = dansLeLot?.Invoke(p, n).Rang ?? n + 1, ["DMNED_MODE_ENVOI"] = 8, ["DMNED_READ_ONLY"] = p.Parametre == "LOT2_FACTURE",
                ["DMNED_REFERENCE_DESTINATAIRE"] = p.TypeDestinataire is null && CreationV2.Saisi(geste, FacturationV2.Etape, FacturationV2.ChampReferences) is { Length: > 0 } references ? references : null,
                ["DMNED_PARAMETRE_GENERATION"] = $"<PARAMETRES HAS_OBSERVATION=\"{(p.Parametre == "LOT2_FACTURE" ? 1 : 0)}\" NUM_DEMANDE=\"{dansLeLot?.Invoke(p, n).Numero ?? numeroDemande}\" />",
            },
        })], parametres, "", ct);

    /// <summary>La facture écrite (ou le client seul) : l'identifiant du destinataire des éditions, ce que le message en dit, ses traces.</summary>
    internal static async Task<(int Client, string Message, IReadOnlyList<TraceGeste> Traces, string? Refus)> FacturerAsync(GesteEnCours geste, Facturation f, CreationV2.DemandeCreee demande, CancellationToken ct)
    {
        if (f.Preparation is null) return ((await FacturationV2.ClientAsync(geste, f.Expedition ?? f.Client!, ct)).Id, "non facturée", [], null);
        var (facture, idClientCree, refus) = await FacturationV2.EcrireAsync(geste, f.Preparation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct);
        return facture is null ? (0, "", [], refus) : (f.Expedition?.Id ?? facture.Facture.Client, facture.Clair(), [.. facture.Traces(idClientCree)], null);
    }

    private const EditionsRcsV2.TypeEdition Immediat = EditionsRcsV2.TypeEdition.Immediat;

    /// <summary>Les quatre éditions d'une validation facturée, dans l'ordre de RIG v2 : la lettre d'envoi, la facture, le certificat du processus, le bordereau de numérisation.</summary>
    internal static IEnumerable<EditionsRcsV2.EditionPrevue> Editions(int idDemande, EditionsRcsV2.Destinataire? client, EditionsRcsV2.SourceEdition source, string libelle, string caseCertificat, string certificat, bool facture = true)
    {
        yield return new(EcrivainInscriptionsEndettement.SansLettreEnvoi, "LETTRE_ENVOI_ENDETTE", idDemande, Immediat, libelle, client) { Source = source };
        if (facture) yield return new(EcrivainInscriptionsEndettement.SansFacture, "LOT2_FACTURE", idDemande, Immediat, EcrivainInscriptionsEndettement.Inscriptions, client) { Source = EcrivainInscriptionsEndettement.AucuneSource };
        yield return new(caseCertificat, certificat, idDemande, Immediat, libelle, client) { Source = source };
        yield return new(EcrivainInscriptionsEndettement.SansBordereau, "LOT1_BORDACTE_1_IMP", idDemande, Immediat, libelle, null) { Source = source, TypeDestinataire = "ENTITE" };
    }

    internal static EditionsRcsV2.SourceEdition Source(int idInscription) => new("INSCRIPTION", idInscription.ToString(CultureInfo.InvariantCulture));

    internal static bool Coche(string? valeur) => valeur?.Trim() is "true" or "1" or "oui" or "Oui";
}
