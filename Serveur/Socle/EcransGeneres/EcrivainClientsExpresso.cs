using System.Globalization;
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
//   2. RAMÈNE chaque champ fautif sur la clé de l'écran qui le porte, en rouge : EcritureClients rend ses erreurs PAR CHAMP (un libellé nu
//      par erreur, tous ensemble) ; ClesFiche les range sous « Section › libellé ». Un refus sans champ (client inconnu, client d'attente,
//      aucune modification) met la LIGNE du client en rouge.
//
// SUPPRIMER (Supprimer, une ligne) : frmListeClients.frm, cmdSupprimer_Click (:566-699), dans son ordre :
//   - :591 : seul un compte PC se supprime (IS_PC = rec.Client.EstComptePc), un client standard se passe en sommeil ;
//   - :599 : refus s'il a une facture (v2.FACTURE.FACTU_ID_CLIEN) ; :611 : un encaissement (v2.VENTILATION.VENTI_ID_CLIEN) ;
//   - :623 : refus s'il est lié à une PC métier (v2.PROCEDURE_COLLECTIVE.PRCLL_ID_CLIEN, avec son numéro) ; :635 : à une prévention
//     (v2.PREVENTION.PREVE_ID_CLIEN, avec son numéro) ; :648 : répertorié (v2.REPERTORIE.PRTRP_ID_CLIEN) ;
//   - :669 les adresses (rec.ClientAdresse), :683 les contacts (rec.ClientContact), :694 les soldes (v2.CLIENT_SOLDE), :697 le client.
//   La confirmation (« Confirmez-vous la suppression ? », :662) est portée par le descripteur (Confirmations).
//
// PAR LOT (à l'écran) : « Enregistrer le lot », « Vérifier le lot », « Supprimer le lot » et les lignes neuves se jouent ligne par ligne
// (ReferentielParLot.tsx). Chaque geste envoyé est joué dans sa propre transaction (EcrivainEcran.cs:560, JouerAsync). La route /lots du
// serveur n'accepte que Saisie et Audience (Pont/EcranGenere.cs:106) : ce mode ne passe pas par elle.
// fix-ok: cause MESUREE (revue du lot 21 : « la saisie par lot n'existe pas pour la fiche client ») : un Référentiel n'avait aucun mode par
// lot. ReferentielParLot.tsx le donne (ReferentielParLot.test.tsx : 4 tests verts ; FormeReferentiel sans le mode, 3 tests sur 4 rouges).
//
// FAIT dans ce lot : le compte PC et son numéro, section « Procédure » (règles de frmClient.frm, m_MAJ_PC : EcritureClients.cs) ; l'adresse PAR
// DÉFAUT, section « Adresse » (rec.ClientAdresse, ParDefaut = 1 : contrôles en rouge, écriture dans la transaction : EcritureClients.cs) ; la TOQUE
// et la BOÎTE GREFFE, en LISTE dans la section « Autres adresses » (types T et B, ParDefaut = 0 ; retirer une ligne supprime l'adresse) ; les CONTACTS, section
// « Contacts » (sous-liste éditable, rec.ClientContact : EcritureClients.cs) ; « Compléter » le numéro de compte (ICompleteurEcran, ci-dessous).
// NON REPRIS (décision à prendre, voir EcritureClients.cs) : « Générer les mots de passe » (frmListeClients.frm:709 : un secret, SOC-001 CA08)
// et l'indicateur « client WEB » qui le conditionne.
// TRACE : famille « client », « a cree », « a modifie » (EcritureClients) ou « a supprime ».
// ============================================================

/// <summary>L'écrivain de la liste des clients en compte : ajouter, modifier (la fiche partagée) et supprimer une ligne.</summary>
internal sealed class EcrivainClientsExpresso : IEcrivainEcran, ICompleteurEcran
{
    public string Procedure => "PROC_GCLIENT";
    public string Ecran => "Clients en compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    private const string SectionIdentite = "Identité", SectionCommunication = "Communication", SectionParametrage = "Paramétrage",
        SectionInformations = "Informations", SectionProcedure = "Procédure", SectionAdresse = "Adresse";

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
        [RoutesClients.ChampComptePc] = GesteEcran.Cle(SectionProcedure, RoutesClients.ChampComptePc),
        [RoutesClients.ChampNumeroPc] = GesteEcran.Cle(SectionProcedure, RoutesClients.ChampNumeroPc),
        // fix-ok: cause MESUREE (EcritureClients.cs, adresse par défaut) : ses refus sur l'adresse portent ces clés nues ; sans elles, Rapporter ne
        // les rangeait sur aucun champ de la section « Adresse » et le refus tombait sans champ rouge.
        [RoutesClients.ChampLigneAdresse] = GesteEcran.Cle(SectionAdresse, RoutesClients.ChampLigneAdresse),
        [RoutesClients.ChampComplementAdresse] = GesteEcran.Cle(SectionAdresse, RoutesClients.ChampComplementAdresse),
        [RoutesClients.ChampCodePostal] = GesteEcran.Cle(SectionAdresse, RoutesClients.ChampCodePostal),
        [RoutesClients.ChampVille] = GesteEcran.Cle(SectionAdresse, RoutesClients.ChampVille),
    };

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Supprimer => SupprimerAsync(geste, ct),
        _ => FicheAsync(geste, ct),
    };

    /// <summary>Ajouter (Ids vides) ou modifier (Ids = [id]) : la fiche partagée, avec les clés traduites ; ses refus rendus sur les champs.</summary>
    private static async Task<IssueGeste> FicheAsync(GesteEnCours geste, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        // La provision se lit comme on la tape (« 1 500,00 » ou « 1500.00 ») : CriteresConsultation.Montant, dans EcritureClients.
        foreach (var (cle, valeur) in geste.Demande.Valeurs) valeurs[LibelleNu(cle)] = valeur;
        var issue = await EcritureClients.JouerAsync(geste.Pour(geste.Demande with { Valeurs = valeurs }), ct);
        return issue is IssueGeste.Refus refus ? Rapporter(refus, geste.Demande.Ids) : issue;
    }

    /// <summary>« Identité › Prénom » -> « Prénom » ; une clé sans section reste telle quelle.</summary>
    internal static string LibelleNu(string cle)
    {
        var i = cle.IndexOf(" › ", StringComparison.Ordinal);
        return i < 0 ? cle : cle[(i + " › ".Length)..];
    }

    // fix-ok: cause MESUREE au banc EcransGeneresBaseCheck (PROC_GCLIENT.gestes, bloc 6 « deux champs fautifs ») : rouge avant correctif, le refus
    // ne rendait que le 1er champ fautif. Cause a la source : EcritureClients s'arrêtait à sa 1re erreur, et Rapporter devinait le champ par regex
    // sur le message. Corrigé là (EcritureClients rassemble ses erreurs par champ) ; la regex est retirée ici.
    /// <summary>Le refus de EcritureClients, ramené sur les champs qu'il nomme (en rouge, chacun sous sa clé d'écran) ; un refus sans champ
    /// (client d'attente, aucune modification...) met la ligne du client en rouge.</summary>
    private static IssueGeste Rapporter(IssueGeste.Refus refus, string[] ids)
    {
        if (refus.Erreurs.Length > 0)
            return refus with { Erreurs = [.. refus.Erreurs.Select(e => ClesFiche.TryGetValue(e.Champ, out var cle) ? e with { Champ = cle } : e)] };
        return ids is [var id]
            ? IssueGeste.Refuser(refus.Motif, new[] { IssueGeste.Ligne(id, refus.Motif) })
            : refus;
    }

    /// <summary>Un refus sur la ligne du client (rouge), avec son motif.</summary>
    private static IssueGeste Ligne(string id, string motif) => IssueGeste.Refuser(motif, new[] { IssueGeste.Ligne(id, motif) });

    /// <summary>Le numéro de compte tient en 15 caractères (rec.Client.NumeroCompte, varchar(15)).</summary>
    private const int LongueurCompte = 15;

    /// <summary>« COMPLÉTER » le numéro de compte (frmClient.frm, cmdCompleteCompte :2006-2044) : le plus grand numéro de compte standard (type « C »)
    /// qui commence par ce que l'agent a tapé, plus un ; sans numéro, le préfixe suivi de cinq zéros (VB6 n'ajoute pas un). Lecture seule. Lot 21 (07/12/2026).</summary>
    public async Task<ResultatCompletion> CompleterAsync(SqlConnection baseGreffe, string champ, string saisie, CancellationToken ct)
    {
        if (champ != RoutesClients.ChampCompte) return new ResultatCompletion(null, $"Le champ « {champ} » ne se complète pas.");
        var prefixe = saisie.Trim();
        // Le préfixe est un TEXTE : ses jokers LIKE (% _ [) s'échappent, sinon « 4% » lirait tout autre numéro.
        var motif = prefixe.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal).Replace("[", "\\[", StringComparison.Ordinal);
        await using var commande = new SqlCommand(
            "SELECT TOP (1) NumeroCompte FROM rec.Client WHERE Type = 'C' AND NumeroCompte LIKE @prefixe + '%' ESCAPE '\\' ORDER BY NumeroCompte DESC", baseGreffe);
        commande.Parameters.AddWithValue("@prefixe", motif);
        var dernier = await commande.ExecuteScalarAsync(ct) as string;
        if (dernier is null) return Completee(prefixe + "00000");
        if (!long.TryParse(dernier, NumberStyles.None, CultureInfo.InvariantCulture, out var numero))
            return new ResultatCompletion(null, $"Le compte « {dernier} » n'est pas un numéro : le numéro suivant ne se calcule pas.");
        return Completee((numero + 1).ToString(CultureInfo.InvariantCulture));
    }

    private static ResultatCompletion Completee(string numero) => numero.Length <= LongueurCompte
        ? new ResultatCompletion(numero, null)
        : new ResultatCompletion(null, $"Le numéro de compte « {numero} » dépasse {LongueurCompte} caractères.");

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
