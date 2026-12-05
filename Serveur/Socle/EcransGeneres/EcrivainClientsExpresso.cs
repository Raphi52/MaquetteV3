using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// « CLIENTS EN COMPTE » DE L'EXPRESSO (PROC_GCLIENT, lot 21 du plan-0b5d53ce, « Expresso 2/6 », 05/12/2026) : la liste et la fiche
// d'un client en compte. Lecteur : LecteurClientsExpresso.cs ; descripteur : Pont/EcransGeneres/ExpressoClients.cs.
//
// AJOUTER et MODIFIER (Ajouter, Modifier) : la fiche client PARTAGEE, Serveur/Socle/EcransMain/EcritureClients.cs (tables rec.Client et
// v2.CLIENT_SOLDE, demande GCLIENT, trace « client »). Ce fichier ne recopie AUCUNE règle de cette fiche. Il fait deux choses :
//   1. TRADUIT les clés de l'écran (« Identité › Prénom », « Paramétrage › Provision ») en libellés nus, la clé que lit EcritureClients ;
//   2. RAMÈNE chaque refus sur le champ de l'écran qui le porte, en rouge : EcritureClients refuse par message ; le message dit le champ
//      (« « Nom » est obligatoire. », « L'abrégé ... », « Le groupe « X » n'est pas dans la liste ») et c'est ce champ qui se met en rouge
//      (ChampsFiche). Un refus sans champ (client inconnu, client d'attente, aucune modification) met la LIGNE du client en rouge.
//
// SUPPRIMER (Supprimer, une ligne) : frmListeClients.frm, cmdSupprimer_Click (:566-699), dans son ordre :
//   - :591 : seul un compte PC se supprime (IS_PC = rec.Client.EstComptePc), un client standard se passe en sommeil ;
//   - :599 : refus s'il a une facture (v2.FACTURE.FACTU_ID_CLIEN) ; :611 : un encaissement (v2.VENTILATION.VENTI_ID_CLIEN) ;
//   - :623 : refus s'il est lié à une PC métier (v2.PROCEDURE_COLLECTIVE.PRCLL_ID_CLIEN, avec son numéro) ; :635 : à une prévention
//     (v2.PREVENTION.PREVE_ID_CLIEN, avec son numéro) ; :648 : répertorié (v2.REPERTORIE.PRTRP_ID_CLIEN) ;
//   - :669 les adresses (rec.ClientAdresse), :683 les contacts (rec.ClientContact), :694 les soldes (v2.CLIENT_SOLDE), :697 le client.
//   La confirmation (« Confirmez-vous la suppression ? », :662) est portée par le descripteur (Confirmations).
//
// NON REPRIS (nommés) : « Générer les mots de passe » (cmdGenrereMdps_Click, :709 ; écrit un secret, aucune colonne de mot de passe dans
// la V3, SOC-001 CA08) ; la suppression PAR LOT (un Référentiel ne coche pas plusieurs lignes : manque du socle, noté au chef) ; le compte
// PC et prévention (chkCptePC, frmClient.frm:1616) ; la proposition d'un numéro de compte (cmdCompleteCompte, :2006) ; les adresses et les
// contacts de la fiche (lvwAdresse, lvwContacts : autres gestes).
// TRACE : famille « client », « a cree », « a modifie » (EcritureClients) ou « a supprime ».
// ============================================================

/// <summary>L'écrivain de la liste des clients en compte : ajouter, modifier (la fiche partagée) et supprimer une ligne.</summary>
internal sealed class EcrivainClientsExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_GCLIENT";
    public string Ecran => "Clients en compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    private const string SectionIdentite = "Identité", SectionCommunication = "Communication", SectionParametrage = "Paramétrage",
        SectionInformations = "Informations";

    /// <summary>Chaque libellé de la fiche et la clé d'écran qui le porte : une colonne a sa clé nue, un champ de section « Section › libellé ».</summary>
    internal static readonly IReadOnlyDictionary<string, string> ClesFiche = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [RoutesClients.ChampAbrege] = RoutesClients.ChampAbrege,
        [RoutesClients.ChampNom] = RoutesClients.ChampNom,
        [RoutesClients.ChampCompte] = RoutesClients.ChampCompte,
        [RoutesClients.ChampGroupe] = RoutesClients.ChampGroupe,
        [RoutesClients.ChampEtat] = RoutesClients.ChampEtat,
        [RoutesClients.ChampPrenom] = GesteEcran.Cle(SectionIdentite, RoutesClients.ChampPrenom),
        [RoutesClients.ChampSiren] = GesteEcran.Cle(SectionIdentite, RoutesClients.ChampSiren),
        [RoutesClients.ChampMail] = GesteEcran.Cle(SectionCommunication, RoutesClients.ChampMail),
        [RoutesClients.ChampTelephone] = GesteEcran.Cle(SectionCommunication, RoutesClients.ChampTelephone),
        [RoutesClients.ChampPortable] = GesteEcran.Cle(SectionCommunication, RoutesClients.ChampPortable),
        [RoutesClients.ChampModePaiement] = GesteEcran.Cle(SectionParametrage, RoutesClients.ChampModePaiement),
        [RoutesClients.ChampProvision] = GesteEcran.Cle(SectionParametrage, RoutesClients.ChampProvision),
        [RoutesClients.ChampReleveFacture] = GesteEcran.Cle(SectionParametrage, RoutesClients.ChampReleveFacture),
        [RoutesClients.ChampNotes] = GesteEcran.Cle(SectionInformations, RoutesClients.ChampNotes),
    };

    /// <summary>Le libellé qu'un message de refus de EcritureClients nomme (« « Nom » est obligatoire. »). Un mot entier, sans accent
    /// ignoré : « Nom » ne prend pas « Prénom ».</summary>
    private static readonly (Regex Mot, string Libelle)[] MotsDesChamps =
    [
        (Mot("numéro du compte|n° de compte"), RoutesClients.ChampCompte),
        (Mot("état du compte"), RoutesClients.ChampEtat),
        (Mot("abrégé"), RoutesClients.ChampAbrege),
        (Mot("prénom"), RoutesClients.ChampPrenom),
        (Mot("nom"), RoutesClients.ChampNom),
        (Mot("groupe"), RoutesClients.ChampGroupe),
        (Mot("courriel"), RoutesClients.ChampMail),
        (Mot("siren"), RoutesClients.ChampSiren),
        (Mot("téléphone"), RoutesClients.ChampTelephone),
        (Mot("portable"), RoutesClients.ChampPortable),
        (Mot("mode de paiement"), RoutesClients.ChampModePaiement),
        (Mot("provision"), RoutesClients.ChampProvision),
        (Mot("relevé de factures"), RoutesClients.ChampReleveFacture),
        (Mot("bloc-notes"), RoutesClients.ChampNotes),
    ];

    private static Regex Mot(string motifs) => new($@"\b(?:{motifs})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Supprimer => SupprimerAsync(geste, ct),
        _ => FicheAsync(geste, ct),
    };

    /// <summary>Ajouter (Ids vides) ou modifier (Ids = [id]) : la fiche partagée, avec les clés traduites ; ses refus rendus sur les champs.</summary>
    private static async Task<IssueGeste> FicheAsync(GesteEnCours geste, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (cle, valeur) in geste.Demande.Valeurs)
        {
            var libelle = LibelleNu(cle);
            // La provision se saisit « 1 500,00 » comme à l'écran de Expresso : la fiche partagée lit « 1500.00 ».
            valeurs[libelle] = libelle == RoutesClients.ChampProvision ? valeur.Trim().Replace(" ", "").Replace(' ', ' ').Replace(',', '.') : valeur;
        }
        var issue = await EcritureClients.JouerAsync(geste.Pour(geste.Demande with { Valeurs = valeurs }), ct);
        return issue is IssueGeste.Refus refus ? Rapporter(refus, geste.Demande.Ids) : issue;
    }

    /// <summary>« Identité › Prénom » -> « Prénom » ; une clé sans section reste telle quelle.</summary>
    internal static string LibelleNu(string cle)
    {
        var i = cle.IndexOf(" › ", StringComparison.Ordinal);
        return i < 0 ? cle : cle[(i + " › ".Length)..];
    }

    /// <summary>Le refus de EcritureClients, ramené sur le champ qu'il nomme (en rouge) ; sinon sur la ligne du client.</summary>
    // fix-ok: cause lue au code (EcritureClients.cs:112-115 rendait un seul obligatoire, sans champ ; Rapporter ne traduisait pas ses clés nues
    // vers « Section › libellé »), MESURÉE au banc après correctif : PROC_GCLIENT.gestes blocs 1, 2, 6, 7, 8 rendent chaque erreur sur son champ
    // (« Abrégé = … », « N° de compte = … ») et le banc EcransGeneresBaseCheck est vert (05/12/2026).
    private static IssueGeste Rapporter(IssueGeste.Refus refus, string[] ids)
    {
        // Des champs nommés par EcritureClients (libellé nu) : chacun prend la clé de son écran (« Identité › Prénom » pour une section).
        if (refus.Erreurs.Length > 0)
            return refus with { Erreurs = [.. refus.Erreurs.Select(e => ClesFiche.TryGetValue(e.Champ, out var cle) ? e with { Champ = cle } : e)] };
        var libelle = MotsDesChamps.FirstOrDefault(m => m.Mot.IsMatch(refus.Motif)).Libelle;
        if (libelle is not null && ClesFiche.TryGetValue(libelle, out var cle))
            return IssueGeste.Refuser(refus.Motif, new[] { new ChampEnErreur(cle, refus.Motif) });
        return ids is [var id]
            ? IssueGeste.Refuser(refus.Motif, new[] { IssueGeste.Ligne(id, refus.Motif) })
            : refus;
    }

    /// <summary>Un refus sur la ligne du client (rouge), avec son motif.</summary>
    private static IssueGeste Ligne(string id, string motif) => IssueGeste.Refuser(motif, new[] { IssueGeste.Ligne(id, motif) });

    private sealed record ClientEnCompte(int Id, string Abrege, string Nom, string Compte, bool EstComptePc);

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Ids is not [var texte]) return IssueGeste.Refuser("Un seul client se supprime à la fois : sélectionnez sa ligne.");
        if (CriteresConsultation.Entier(texte) is not { } id) return IssueGeste.Refuser($"Client illisible : « {texte} ».");
        if (await LireAsync(geste, id, ct) is not { } client)
            return Ligne(texte, "Ce client ne figure pas parmi les clients en compte du greffe.");
        if (await MotifAsync(geste, client, ct) is { } motif) return Ligne(texte, motif);

        // frmListeClients.frm:669-697 : adresses, contacts, soldes, puis le client.
        await geste.EcrireAsync("DELETE FROM rec.ClientAdresse WHERE IdClient = @id", ct, new SqlParameter("@id", id));
        await geste.EcrireAsync("DELETE FROM rec.ClientContact WHERE IdClient = @id", ct, new SqlParameter("@id", id));
        await geste.EcrireAsync("DELETE FROM v2.CLIENT_SOLDE WHERE CLISO_ID_CLIEN = @id", ct, new SqlParameter("@id", id));
        await geste.EcrireAsync("DELETE FROM rec.Client WHERE Id = @id", ct, new SqlParameter("@id", id));

        return IssueGeste.Ecrit($"Suppression réussie : le client {client.Abrege} ({client.Nom}) est supprimé.", [texte],
            new TraceGeste("client", $"le client {client.Abrege}", texte, "a supprime",
                new { client.Compte, client.Abrege, client.Nom, client.EstComptePc }, null));
    }

    /// <summary>Le motif qui refuse la suppression, dans l'ordre de cmdSupprimer_Click, ou null : le client peut partir.</summary>
    private static async Task<string?> MotifAsync(GesteEnCours geste, ClientEnCompte c, CancellationToken ct)
    {
        // frmListeClients.frm:591-596 : un client standard ne se supprime pas, il se passe en sommeil.
        if (!c.EstComptePc) return "Ce client n'est pas un compte PC. Il ne peut être supprimé. Passez ce client en sommeil pour le rendre inactif.";
        // :599-608 : une facture.
        if (await NombreAsync(geste, "SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = @id", c.Id, ct) > 0)
            return "Ce compte PC ne peut être supprimé car il est associé à une ou plusieurs factures.";
        // :611-620 : un encaissement.
        if (await NombreAsync(geste, "SELECT COUNT(*) FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = @id", c.Id, ct) > 0)
            return "Ce compte PC ne peut être supprimé car il est associé à un ou plusieurs encaissements.";
        // :623-632 : une PC métier, avec son numéro.
        if (await TexteAsync(geste, "SELECT TOP (1) ISNULL(PRCLL_NUM_PC, '') FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_CLIEN = @id", c.Id, ct) is { } pc)
            return $"Ce compte PC est associé à une PC métier existante : {pc}";
        // :635-645 : une prévention, avec son numéro.
        if (await TexteAsync(geste, "SELECT TOP (1) ISNULL(PREVE_NUM_PRV, '') FROM v2.PREVENTION WHERE PREVE_ID_CLIEN = @id", c.Id, ct) is { } prevention)
            return $"Ce compte est associé à une prévention existante : {prevention}";
        // :648-657 : répertorié.
        if (await NombreAsync(geste, "SELECT COUNT(*) FROM v2.REPERTORIE WHERE PRTRP_ID_CLIEN = @id", c.Id, ct) > 0)
            return "Ce compte PC est repertorié.";
        return null;
    }

    private static async Task<int> NombreAsync(GesteEnCours geste, string sql, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }

    /// <summary>La première valeur de la requête, null s'il n'y a aucune ligne.</summary>
    private static async Task<string?> TexteAsync(GesteEnCours geste, string sql, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? r.GetString(0) : null;
    }

    /// <summary>Le client, s'il est un client en compte (CLIEN_TYPE = 'C', ChargeList :879).</summary>
    private static async Task<ClientEnCompte?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT c.Id, c.Abrege, c.Nom, c.NumeroCompte, c.EstComptePc FROM rec.Client AS c WITH (UPDLOCK)
            WHERE c.Id = @id AND c.Type = 'C'
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new ClientEnCompte(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2),
            r.IsDBNull(3) ? "" : r.GetString(3), r.GetBoolean(4));
    }
}
