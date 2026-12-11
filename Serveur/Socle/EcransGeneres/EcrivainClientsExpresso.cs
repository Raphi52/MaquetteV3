using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;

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
// et la BOÎTE GREFFE, sections « Toque » et « Boîte greffe » (types T et B, ParDefaut = 0 ; « Supprimer » retire l'adresse).
// FAIT (lot 45, 11/12/2026) : l'indicateur « Compte WEB », section « Procédure » (EcritureClients.cs, COMPTE WEB). NON REPRIS (décision de
// sécurité, voir EcritureClients.cs) : « Générer les mots de passe » (frmListeClients.frm:709-740) et le mot de passe de la fiche (SOC-001 CA08). FAIT ensuite : les CONTACTS, section « Contacts » (liste éditable, EcritureClients.cs).
// FAIT (07/12/2026) : la proposition d'un numéro de compte (« Compléter », frmClient.frm:2006) : un préfixe de moins de 8 chiffres est refusé en
// rouge, et le refus remplace le préfixe par le numéro proposé (ResultatGeste.Remplacements, EcritureClients.cs : CompleterCompteAsync).
// TRACE : famille « client », « a cree », « a modifie » (EcritureClients) ou « a supprime ».
// ============================================================

/// <summary>L'écrivain de la liste des clients en compte : ajouter, modifier (la fiche partagée) et supprimer une ligne.</summary>
internal sealed class EcrivainClientsExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_GCLIENT";
    public string Ecran => "Clients en compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    private const string SectionIdentite = "Identité", SectionCommunication = "Communication", SectionParametrage = "Paramétrage",
        SectionInformations = "Informations", SectionProcedure = "Procédure", SectionAdresse = "Adresse", SectionToque = "Toque",
        SectionBoite = "Boîte greffe", SectionContacts = "Contacts";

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
        [RoutesClients.ChampCompteWeb] = GesteEcran.Cle(SectionProcedure, RoutesClients.ChampCompteWeb),
        [RoutesClients.ChampNumeroPc] = GesteEcran.Cle(SectionProcedure, RoutesClients.ChampNumeroPc),
        // fix-ok: cause MESUREE (EcritureClients.cs, adresse par défaut) : ses refus sur l'adresse portent ces clés nues ; sans elles, Rapporter ne
        // les rangeait sur aucun champ de la section « Adresse » et le refus tombait sans champ rouge.
        [RoutesClients.ChampLigneAdresse] = GesteEcran.Cle(SectionAdresse, RoutesClients.ChampLigneAdresse),
        [RoutesClients.ChampComplementAdresse] = GesteEcran.Cle(SectionAdresse, RoutesClients.ChampComplementAdresse),
        [RoutesClients.ChampCodePostal] = GesteEcran.Cle(SectionAdresse, RoutesClients.ChampCodePostal),
        [RoutesClients.ChampVille] = GesteEcran.Cle(SectionAdresse, RoutesClients.ChampVille),
        // Les adresses secondaires (lot 21) : la toque (type T) et la boîte greffe (type B), chacune sous sa section.
        [RoutesClients.ChampLigneToque] = GesteEcran.Cle(SectionToque, RoutesClients.ChampLigneToque),
        [RoutesClients.ChampComplementToque] = GesteEcran.Cle(SectionToque, RoutesClients.ChampComplementToque),
        [RoutesClients.ChampCodePostalToque] = GesteEcran.Cle(SectionToque, RoutesClients.ChampCodePostalToque),
        [RoutesClients.ChampVilleToque] = GesteEcran.Cle(SectionToque, RoutesClients.ChampVilleToque),
        [RoutesClients.ChampSupprimerToque] = GesteEcran.Cle(SectionToque, RoutesClients.ChampSupprimerToque),
        [RoutesClients.ChampLigneBoite] = GesteEcran.Cle(SectionBoite, RoutesClients.ChampLigneBoite),
        [RoutesClients.ChampComplementBoite] = GesteEcran.Cle(SectionBoite, RoutesClients.ChampComplementBoite),
        [RoutesClients.ChampCodePostalBoite] = GesteEcran.Cle(SectionBoite, RoutesClients.ChampCodePostalBoite),
        [RoutesClients.ChampVilleBoite] = GesteEcran.Cle(SectionBoite, RoutesClients.ChampVilleBoite),
        [RoutesClients.ChampContacts] = GesteEcran.Cle(SectionContacts, RoutesClients.ChampContacts),
        [RoutesClients.ChampSupprimerBoite] = GesteEcran.Cle(SectionBoite, RoutesClients.ChampSupprimerBoite),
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

// ============================================================
// LES ÉDITIONS DES CLIENTS EN COMPTE (lot 40 du plan-0b5d53ce, « Expresso 2b », 09/12/2026) : « Visualiser » de la liste des clients
// (PROC_CLILISTE), des étiquettes (PROC_CLIETIQUETTE) et de l'évolution du CA (PROC_CLIEVOLSOLDE). Lecteurs et critères :
// LecteurClientsExpresso.cs (en fin de fichier) ; descripteurs : Pont/EcransGeneres/ExpressoClients.cs. Modèle : EcrivainBalanceClients.cs.
//
// CE QUE RIG v2 ÉCRIT : RIEN en base. Ses trois fenêtres VB6 (D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso) ouvrent un état
// Crystal à l'écran (FrmCrystal.LancerEditionCrystal) sur une requête ou sur une table temporaire globale (##LISTE_CLIENT_COMPTE,
// ##CLIETIQUETTE), détruite après l'aperçu. La V3 n'a pas de générateur Crystal : chaque « Visualiser » pose l'état dans la FILE DES ÉDITIONS
// (v2.DEMANDE_EDITION, phase C, type FUSION_CRYSTAL : EditionsEtatsV2.PoserAsync), avec le fichier Crystal de RIG v2 (NOMRPT), son titre
// (TitreEtat) et la requête qui relit EXACTEMENT ses lignes (REQUETE). Une table temporaire de RIG v2 devient une table de valeurs écrites en
// clair dans la requête (TableEtat.Requete) : ses lignes sont celles que RIG v2 y insérait, dans le même ordre.
// TRACE : famille « demande », « a cree », l'édition posée (le titre, le fichier Crystal, le nombre de lignes).
// L'aperçu Crystal à l'écran n'est pas repris : l'écran de la V3 montre déjà les lignes, et le document sort du service d'édition.
// ============================================================

/// <summary>Les lignes d'un état en table de valeurs (la table temporaire de RIG v2, ##LISTE_CLIENT_COMPTE, ##CLIETIQUETTE, ##RELFACTIMPAY),
/// écrites en clair dans sa requête : « SELECT colonnes FROM (VALUES (1, ...), (2, ...)) AS t(ID, colonnes) ORDER BY t.ID ».</summary>
internal static class TableEtat
{
    internal static string Requete(string[] colonnes, IReadOnlyList<object?[]> lignes)
    {
        var valeurs = lignes.Select((l, i) => $"({i + 1}, {string.Join(", ", l.Select(Litteral))})");
        return $"SELECT {string.Join(", ", colonnes.Select(c => "t." + c))} FROM (VALUES {string.Join(", ", valeurs)}) AS t(ID, {string.Join(", ", colonnes)}) ORDER BY t.ID";
    }

    /// <summary>Une valeur en littéral SQL : texte N'...' (apostrophes doublées), montant à deux décimales, date ISO, entier, NULL.</summary>
    private static string Litteral(object? v) => v switch
    {
        null => "NULL",
        string s => "N'" + s.Replace("'", "''", StringComparison.Ordinal) + "'",
        decimal d => d.ToString("0.00", CultureInfo.InvariantCulture),
        DateTime d => $"CAST('{d:yyyy-MM-ddTHH:mm:ss}' AS datetime)",
        bool b => b ? "1" : "0",
        int n => n.ToString(CultureInfo.InvariantCulture),
        _ => throw new ArgumentException($"Valeur d'état non prise en charge : {v.GetType().Name}."),
    };
}

/// <summary>Les éditions posées par un geste (sans demande V2 : DMNED_ID_DMND vide), relues pour le tableau des éditions de l'écran
/// (ResultatGeste.Editions) : document, destinataire, file et phase en mots (EditionsV2.Phase).</summary>
internal static class EditionsPosees
{
    internal static async Task<EditionGeste[]> LireAsync(GesteEnCours geste, IReadOnlyList<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        var lues = new List<EditionGeste>();
        await using var r = await geste.LireAsync($"""
            SELECT DMNED_ID_DMNED, ISNULL(DMNED_LIBELLE_DOCUMENT, '') AS Document, ISNULL(DMNED_DESIGNATION_DESTINATAIRE, '') AS Destinataire,
                   ISNULL(DMNED_LOT, '') AS Lot, ISNULL(DMNED_PHASE_TRAITEMENT, '') AS Phase
            FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED IN ({string.Join(", ", marques)}) ORDER BY DMNED_ID_DMNED
            """, ct, [.. ids.Select((id, i) => new SqlParameter(marques[i], id))]);
        while (await r.ReadAsync(ct))
            lues.Add(new EditionGeste(FormeLigne.Texte(r, "Document").Trim(), FormeLigne.Texte(r, "Destinataire").Trim(), FormeLigne.Texte(r, "Lot").Trim(),
                EditionsV2.Phase(FormeLigne.Texte(r, "Phase").Trim())) { IdEdition = r.GetInt32(0) });
        return [.. lues];
    }

    /// <summary>Les lignes à l'écran ne sont pas l'édition entière (une recherche ou un groupe en masque) : RIG v2 imprime tout le résultat de ses
    /// critères, la V3 ne pose pas une édition réduite (comme la balance, EcrivainBalanceClients.HorsBalance).</summary>
    internal const string HorsListe = "La liste à l'écran n'est pas l'édition entière : effacez la recherche et les lignes masquées, puis relisez la liste.";
}

/// <summary>
/// « Liste des clients » (PROC_CLILISTE) : « Visualiser » pose la liste des clients en compte dans la file des éditions.
/// SOURCE : frmEditionListeClient.frm, cmdImprimer_Click (:438-522) : sans adresse, Expresso_ListeClients.rpt sur la requête de
/// m_PreparerRecordset (m_LancerCrystal :652-696) ; avec adresse, la table ##LISTE_CLIENT_COMPTE remplie ligne par ligne (m_RemplirCrystal
/// :825-994) puis Expresso_ListeClientsAdresse.rpt (:972) ; le titre : m_ConstruitTitreEtat (:996). Critères et requêtes : CriteresListeClients.
/// CONTRÔLES, avant toute écriture (un refus rougit son critère) :
///   1. chaque liste porte un de ses choix ;
///   2. chaque groupe saisi est au référentiel des groupes (v2.CLIENT_GROUPE_REF) -- dans RIG v2, la fenêtre ne coche que des groupes de ce
///      référentiel (Form_Load :595-606) ; la V3, qui les fait saisir, refuse un code inconnu en rouge ;
///   3. au moins une ligne : sinon « Aucun élément trouvé » (EditionsEtatsV2.AucunElement) ;
///   4. les lignes à l'écran sont la liste ENTIÈRE (EditionsPosees.HorsListe).
/// ÉCART NOMMÉ : RIG v2 refuse « aucun groupe coché », « aucun statut », « aucun type » (:463-494) ; la V3 tient statut et type en listes
/// (toujours un choix) et lit des groupes vides comme « tous » (la fenêtre à l'ouverture) : ces trois refus n'ont pas de saisie qui les produise.
/// </summary>
internal sealed class EcrivainListeClientsExpresso : IEcrivainEcran
{
    public string Procedure => "PROC_CLILISTE";
    public string Ecran => "Liste des clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser", Processus = "CLILISTE";
    internal const string NomRptSansAdresse = "Expresso_ListeClients.rpt", NomRptAvecAdresse = "Expresso_ListeClientsAdresse.rpt";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la liste des clients : RIG v2 n'a que « {Visualiser} ».");
        // 1. Les critères.
        var (criteres, refus) = CriteresListeClients.Lire(c => DemandeClotureeV2.Saisi(geste, c));
        if (criteres is null) return IssueGeste.Refuser(refus!.Message, [refus!]);
        // 2. Les groupes saisis, au référentiel.
        if (criteres.Groupes.Count > 0)
        {
            var connus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var r = await geste.LireAsync("SELECT R_CLIENTGROU_VALEUR FROM v2.CLIENT_GROUPE_REF", ct))
                while (await r.ReadAsync(ct)) connus.Add(FormeLigne.Texte(r, "R_CLIENTGROU_VALEUR").Trim());
            var inconnus = criteres.Groupes.Where(g => !connus.Contains(g)).ToArray();
            if (inconnus.Length > 0)
            {
                var message = $"« {CriteresListeClients.CritereGroupes} » : {(inconnus.Length > 1 ? "groupes inconnus" : "groupe inconnu")} « {string.Join("», « ", inconnus)} ». "
                            + "Les codes sont ceux du référentiel des groupes de clients.";
                return IssueGeste.Refuser(message, [new ChampEnErreur(CriteresListeClients.CritereGroupes, message)]);
            }
        }
        // 3. Les lignes de l'état, dans la transaction du geste.
        var cles = new List<string>();
        var clients = new HashSet<int>();
        await using (var r = await geste.LireAsync($"SELECT z.Cle, z.IdClient FROM ({criteres.Core()}) z ORDER BY {criteres.Ordre}", ct))
            while (await r.ReadAsync(ct))
            {
                cles.Add(FormeLigne.Texte(r, "Cle"));
                clients.Add(Convert.ToInt32(r["IdClient"], CultureInfo.InvariantCulture));
            }
        if (cles.Count == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);
        // 4. La liste entière à l'écran.
        if (!cles.ToHashSet(StringComparer.Ordinal).SetEquals(geste.Demande.Ids)) return IssueGeste.Refuser(EditionsPosees.HorsListe);

        var nomRpt = criteres.AvecAdresse ? NomRptAvecAdresse : NomRptSansAdresse;
        var id = await EditionsEtatsV2.PoserAsync(geste, new EditionsEtatsV2.Etat(Processus, criteres.Titre, nomRpt, criteres.RequeteEtat(), cles.Count, 0m), ct);
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var detail = criteres.AvecAdresse ? $"{clients.Count} client{(clients.Count > 1 ? "s" : "")}, {cles.Count} adresse{(cles.Count > 1 ? "s" : "")}"
                                          : $"{clients.Count} client{(clients.Count > 1 ? "s" : "")}";
        return new IssueGeste.Fait($"{criteres.Titre} : {detail}, placée dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {criteres.Titre} »", idTexte, "a cree", null,
                new { Etat = nomRpt, Clients = clients.Count, Lignes = cles.Count, File = "file des éditions" })], [idTexte])
        { Editions = await EditionsPosees.LireAsync(geste, [id], ct) };
    }
}

/// <summary>
/// « Étiquettes des clients » (PROC_CLIETIQUETTE) : « Visualiser » pose les étiquettes des clients cochés dans la file des éditions.
/// SOURCE : frmClientEtiquettes.frm, cmdImprimer_Click (:268-376) : la table ##CLIETIQUETTE (:280-292) reçoit DEUX étiquettes par ligne
/// (gauche Nom1..Ville1, droite Nom2..Ville2, :299-314), dans l'ordre de la liste (l'abrégé, SortKey 1) ; un nombre impair de clients laisse la
/// dernière droite vide (:317-320) ; puis Expresso_ClientEtiquette.rpt (:350), sans titre (:353), fenêtre « Etiquettes client » (:351).
/// L'ÉTIQUETTE (m_insereClient :446-470) : Trim(civilité nom prénom), puis la ligne, la suite, le code postal et la ville de l'adresse par
/// défaut ; sans adresse par défaut, quatre vides.
/// CONTRÔLES : au moins un client coché ; chaque client coché est encore un client en compte actif hors compte PC (la population de la liste,
/// ChargeList :177), sinon sa ligne est rouge et les autres partent (RIG v2 imprime les clients chargés, la V3 relit leur fiche).
/// ÉCART NOMMÉ : m_insereClient prend la PREMIÈRE adresse de la collection (item(1), :457-458) dès qu'une adresse est par défaut ; la V3 prend
/// l'adresse par défaut elle-même (LecteurEtiquettesClients.Clients), la seule que la liste montre. Le titre posé est celui de la fenêtre.
/// </summary>
internal sealed class EcrivainEtiquettesClients : IEcrivainEcran
{
    public string Procedure => "PROC_CLIETIQUETTE";
    public string Ecran => "Étiquettes des clients";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser", Processus = "CLIETIQUETTE", NomRpt = "Expresso_ClientEtiquette.rpt", Titre = "Etiquettes client";
    internal const string AucunCoche = "Aucun client n'est coché : cochez au moins un client.";
    internal const string HorsListe = "Ce client n'est plus un client en compte actif hors compte PC : il ne figure plus dans la liste des étiquettes.";

    private static readonly string[] Colonnes = ["Nom1", "LigneAdr1", "SuiteAdr1", "CP1", "Ville1", "Nom2", "LigneAdr2", "SuiteAdr2", "CP2", "Ville2"];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des étiquettes des clients : RIG v2 n'a que « {Visualiser} ».");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser(AucunCoche);

        var refus = new List<ChampEnErreur>();
        var entiers = new List<int>();
        foreach (var texte in ids)
            if (CriteresConsultation.Entier(texte) is { } n) entiers.Add(n);
            else refus.Add(IssueGeste.Ligne(texte, $"Client illisible : « {texte} »."));
        // Les clients cochés encore dans la liste, dans l'ordre de la liste (abrégé, puis identifiant).
        var etiquettes = new List<(string Id, string Nom, string Ligne, string Suite, string Cp, string Ville)>();
        if (entiers.Count > 0)
        {
            var marques = entiers.Select((_, i) => $"@c{i}").ToArray();
            await using var r = await geste.LireAsync(
                $"SELECT z.* FROM ({LecteurEtiquettesClients.Clients}) z WHERE z.Id IN ({string.Join(", ", marques)}) ORDER BY z.Abrege, z.Id", ct,
                [.. entiers.Select((id, i) => new SqlParameter(marques[i], id))]);
            while (await r.ReadAsync(ct))
                etiquettes.Add((FormeLigne.Texte(r, "Id"),
                    LecteurEtiquettesClients.NomEtiquette(FormeLigne.Texte(r, "Civilite"), FormeLigne.Texte(r, "Nom"), FormeLigne.Texte(r, "Prenom")),
                    FormeLigne.Texte(r, "LigneAdresse"), FormeLigne.Texte(r, "SuiteAdresse"), FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Localite")));
        }
        var retenus = etiquettes.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var n in entiers)
        {
            var texte = n.ToString(CultureInfo.InvariantCulture);
            if (!retenus.Contains(texte)) refus.Add(IssueGeste.Ligne(ids.First(i => CriteresConsultation.Entier(i) == n), HorsListe));
        }
        if (etiquettes.Count == 0)
            return IssueGeste.Refuser("Aucune étiquette n'est posée : les lignes en rouge disent pourquoi.", refus);

        // Deux étiquettes par ligne (:299-314) ; la dernière droite vide si le nombre est impair (:317-320).
        var lignes = new List<object?[]>();
        for (var i = 0; i < etiquettes.Count; i += 2)
        {
            var g = etiquettes[i];
            (string Id, string Nom, string Ligne, string Suite, string Cp, string Ville) d = i + 1 < etiquettes.Count ? etiquettes[i + 1] : ("", "", "", "", "", "");
            lignes.Add([g.Nom, g.Ligne, g.Suite, g.Cp, g.Ville, d.Nom, d.Ligne, d.Suite, d.Cp, d.Ville]);
        }
        var id = await EditionsEtatsV2.PoserAsync(geste, new EditionsEtatsV2.Etat(Processus, Titre, NomRpt, TableEtat.Requete(Colonnes, lignes), lignes.Count, 0m), ct);
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var message = $"{etiquettes.Count} étiquette{(etiquettes.Count > 1 ? "s" : "")} placée{(etiquettes.Count > 1 ? "s" : "")} dans la file des éditions "
                    + $"({lignes.Count} ligne{(lignes.Count > 1 ? "s" : "")} de deux)."
                    + (refus.Count > 0 ? $" {refus.Count} client{(refus.Count > 1 ? "s" : "")} en rouge : sans étiquette." : "");
        return new IssueGeste.Fait(message,
            [new TraceGeste("demande", $"l'édition « {Titre} »", idTexte, "a cree", null,
                new { Etat = NomRpt, Clients = etiquettes.Select(e => e.Id).ToArray(), Lignes = lignes.Count, File = "file des éditions" })],
            [.. etiquettes.Select(e => e.Id)])
        { Editions = await EditionsPosees.LireAsync(geste, [id], ct), Erreurs = [.. refus] };
    }
}

/// <summary>
/// « Évolution du CA » (PROC_CLIEVOLSOLDE) : « Visualiser » (le bouton « Imprimer » de RIG v2) pose l'évolution du CA dans la file des éditions.
/// SOURCE : frmClientEvolSolde.frm, cmdImprimer_Click (:171-249) : la requête (:191-205), Expresso_ClientEvolSolde.rpt (:219), le titre du type
/// et de la période (:220-229). Critères, requête et titre : CriteresEvolutionCa (LecteurClientsExpresso.cs).
/// CONTRÔLES, avant toute écriture : la période lisible, la fin pas avant le 1er du mois du début (:178-181, message de RIG v2, rouge sur « Date
/// de fin ») ; le type de comptes, un des trois ; au moins une ligne (« Aucun élément trouvé ») ; les lignes à l'écran sont l'état entier.
/// NB_LIGNES : une par client et par mois ; TOTAL : la somme des CA mensuels.
/// </summary>
internal sealed class EcrivainEvolutionCaClients : IEcrivainEcran
{
    public string Procedure => "PROC_CLIEVOLSOLDE";
    public string Ecran => "Évolution du CA";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser", Processus = "CLIEVOLSOLDEW", NomRpt = "Expresso_ClientEvolSolde.rpt";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de l'évolution du CA : RIG v2 n'a que « {Visualiser} ».");
        var (criteres, refus) = CriteresEvolutionCa.Lire(c => DemandeClotureeV2.Saisi(geste, c), geste.Maintenant);
        if (criteres is null) return IssueGeste.Refuser(refus!.Message, [refus!]);
        var requete = criteres.Requete();
        var rangs = new HashSet<string>(StringComparer.Ordinal);
        var total = 0m;
        await using (var r = await geste.LireAsync($"SELECT z.Rang, z.SommeMensuelle FROM ({requete}) z", ct))
            while (await r.ReadAsync(ct))
            {
                rangs.Add(Convert.ToString(r["Rang"], CultureInfo.InvariantCulture)!);
                total += CriteresConsultation.Decimal(r, "SommeMensuelle") ?? 0m;
            }
        if (rangs.Count == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement);
        if (!rangs.SetEquals(geste.Demande.Ids)) return IssueGeste.Refuser(EditionsPosees.HorsListe);

        var etat = $"SELECT z.CLIEN_ABREGE, z.CLIEN_NOM, z.CLIEN_PRENOM, z.CLIEN_CIVILITE, z.annee, z.Mois, z.SommeMensuelle, z.CLIEN_IS_COMPTE_WEB FROM ({requete}) z ORDER BY z.Rang";
        var id = await EditionsEtatsV2.PoserAsync(geste, new EditionsEtatsV2.Etat(Processus, criteres.Titre, NomRpt, etat, rangs.Count, total), ct);
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var titre = criteres.Titre.Replace("\n", " ", StringComparison.Ordinal);
        return new IssueGeste.Fait($"{titre} : {rangs.Count} ligne{(rangs.Count > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)} TTC, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", idTexte, "a cree", null,
                new { Etat = NomRpt, Lignes = rangs.Count, Total = total, File = "file des éditions" })], [idTexte])
        { Editions = await EditionsPosees.LireAsync(geste, [id], ct) };
    }
}

// ============================================================
// LOT 45 du plan-0b5d53ce (« Expresso 2c », 11/12/2026) : les gestes des fenêtres clients que le lot 21 a laissées. Lecteurs :
// LecteurClientsExpresso.cs (fin du fichier) ; descripteurs : Pont/EcransGeneres/ExpressoClients.cs. Mode d'emploi : EcrivainEcran.cs (une
// transaction par geste, tous les contrôles avant la première écriture, le journal des gestes). SOURCE FAISANT FOI : le programme VB6 Expresso,
// D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso. Les tables écrites sont celles de RIG v2 (v2.*), et ses fiches reprises (rec.Client =
// CLIENT, rec.ClientAdresse = CLIENT_ADRESSE, rec.Adresse = ADRESSE_BASE). PAR LOT : une Saisie et un Référentiel se jouent par lot sans rien
// ajouter (route /lots et ReferentielParLot.tsx : une transaction par ligne) ; une File écrit ses lignes bonnes et rend les autres en rouge
// (IssueGeste.Fait.Erreurs), comme la décision du lot 2.
// ============================================================

/// <summary>
/// « Clients divers » (PROC_CLIDIVERS) : frmGestClienDivers.frm.
/// METTRE À JOUR (Modifier ; CmdMiseAjour_Click :1889-2010) -- les contrôles, avant toute écriture, chacun sur son champ en rouge :
///   - le nom obligatoire (« Le nom ne peut pas être vide », :1895-1898), l'adresse obligatoire (« L'adresse ne peut pas être vide », :1900-1903) ;
///   - la civilité, une de la liste du greffe (cbocivilite : CIVILITE utilisable en saisie, Form_Load :2785-2791) ; le statut A ou S (chkCltActif) ;
///     la date de naissance lisible ; les longueurs de la base (nom 255, prénom 60, voie 70) ;
///   - rien de changé : la ligne en rouge (RIG v2 n'active « Mettre à jour » qu'après une modification, m_ModifDetectee :3597-3600).
///   L'ÉCRITURE : l'adresse (une ADRESSE_BASE neuve, rec.Adresse, et le lien CLIENT_ADRESSE du client -- le premier, mis à jour, sinon créé par
///   défaut, type P, :1944-1965), puis le client (CLIENT.MiseAJour, :1967-1993) : civilité, nom, prénom, courriel, SIREN, date de naissance,
///   statut, groupe DS et relevé de factures pour un client spécial (sinon groupe vide et relevé décoché), date de modification, utilisateur.
/// FUSIONNER (« Client maître » rempli ; cmdFusionner_Click :1589-1682, FusionClientDivers :3794-3889) : le maître est un client divers d'un
///   autre abrégé ; un nom très différent (NomsTresDifferents :3642-3792, seuil 0,7) est refusé en rouge sauf case cochée (RIG v2 le demande en
///   question) ; puis, dans la transaction : le maître en sommeil est réactivé si ce client est actif, ses lignes passent au maître (ARTICLE_UTILISE,
///   ENCAISSEMENT_EMIS_RATES, FACTURE, VENTILATION, EXPRIMER, DEMANDE expédition, INFO_DESTINATAIRE, le réglage IM_ID_CLIENT_EXPERIAN,
///   LETTRAGE, MANDATAIRE, AFFAIRE, ULT « ID CLIENT DIVERS EN COURS » / « ID CLIENT INTERESSE EN COURS »), ses adresses et le client sont supprimés.
/// CRÉER (Ajouter) : frmGestClienDivers n'a pas de bouton « Nouveau » ; RIG v2 crée un client divers à la facture (Client.Sauve : abrégé TEMPO
///   puis « DI » + identifiant, compte 41100100). La V3 le crée ici par le socle de la facture (FacturationV2.ClientAsync), mêmes contrôles que la
///   mise à jour ; un client divers de mêmes nom et adresse (Client.cs:494-502) est refusé en rouge : RIG v2 le reprendrait au lieu d'en créer un.
/// GESTES DE LIGNE (le menu de la ligne ; par lot, joués sur chaque ligne cochée) : « Détail des utilisations » (cmdDetailUtilisation
///   :2549-2696, un classeur Excel) et « État général du client » (MnuEtatClient :3309-3445, un document Word), rendus au poste.
/// LES AUTRES ONGLETS : « Stats globales » (cmdStats, cmdRechStats, cmdFusionStats :1683-1880 : doublons, inutilisés, sans mouvement, et leur
///   fusion, suppression ou mise en sommeil en masse), « Stats de création » (CmdCharger :1417-1447) et l'« Export excel » de la liste
///   (cmdExporter :1504-1578) : l'écran « Statistiques des clients divers » (PROC_CLIDIVSTATS, EcrivainStatistiquesClientsDivers ci-dessous),
///   une liste à cocher -- la grille de cet écran joue ses gestes ligne par ligne, un classeur des lignes cochées ne s'y fait pas d'un geste.
/// SANS OBJET DANS LA V3 (dit au chef) :
///   - la présentation (Form_Unload :2915-2953, DoPresentation :2734-2760) : la taille et la position de la FENÊTRE VB6 et la largeur des
///     colonnes de sa ListView, en twips, dans le réglage commun du greffe EXPRESSO_CLIDIVERS_PRESENTATION. L'écran de la V3 dispose ses
///     colonnes lui-même ; y écrire changerait la fenêtre RIG v2 des agents qui s'en servent encore, sans rien changer à la V3 ;
///   - « Copier » / « Coller » (cmdCopier :1474-1485, cmdColler :1458-1472) : un presse-papiers de la fiche, dans la mémoire de la fenêtre ;
///     la V3 ne garde aucun état entre deux gestes, le copier-coller du poste le remplace ;
///   - « Voir les factures de ce client » (MnuFactClient :3576-3578, lblUtilisation_Click :2966-2990) ouvre la gestion commerciale filtrée sur
///     le client : un geste de la V3 ouvre un écran sur une fiche (IssueGeste.OuvrirEcran), pas sur une recherche ; l'écran « Gestion
///     commerciale » (PROC_GCOM, au menu « Encaissements ») a le critère « Client ».
/// NON REPRIS (nommé au chef, une édition) : le relevé (cmdReleve :1391-1402) ouvre frmReleveCompte en mode client, l'état Crystal du relevé
///   d'un compte ; les éditions des clients sont au lot 40 et, pour ce qui reste, au lot 61 (« éditions clients restantes »).
/// TRACE : famille « client », « a cree », « a modifie », « a supprime » (fusion), « a ouvert » (détail des utilisations, état général).
/// </summary>
internal sealed class EcrivainClientsDivers : IEcrivainEcran
{
    public string Procedure => "PROC_CLIDIVERS";
    public string Ecran => "Clients divers";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Agir];

    /// <summary>Les gestes de ligne (le menu de la ligne) : cmdDetailUtilisation et MnuEtatClient (le menu du clic droit).</summary>
    internal const string DetailUtilisations = "Détail des utilisations", EtatGeneral = "État général du client";

    private sealed record Fiche(string Civilite, string Nom, string Prenom, string Statut, string Ligne, string Suite, string CodePostal, string Ville,
        string Mail, string Siren, DateTime? Naissance, bool Special);

    private sealed record ClientDivers(int Id, string Abrege, Fiche Fiche, int? IdAdresseClient, int? IdAdresse);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Type == TypeGeste.Ajouter) return await AjouterAsync(geste, ct);
        if (geste.Demande.Ids is not [var texte]) return IssueGeste.Refuser("Un client divers se met à jour seul : ouvrez sa ligne.");
        if (CriteresConsultation.Entier(texte) is not { } id || await LireAsync(geste, id, ct) is not { } client)
            return LigneRefusee(texte, "Ce client ne figure pas parmi les clients divers du greffe.");
        if (geste.Demande.Type == TypeGeste.Agir)
            return geste.Demande.Nom switch
            {
                DetailUtilisations => await DetailUtilisationsAsync(geste, texte, client, ct),
                EtatGeneral => await EtatGeneralAsync(geste, texte, client, ct),
                _ => IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des clients divers : « {DetailUtilisations} » ou « {EtatGeneral} »."),
            };
        if (geste.Valeur(LecteurClientsDivers.SectionFusion, LecteurClientsDivers.ChampMaitre)?.Trim() is { Length: > 0 } maitre)
            return await FusionnerAsync(geste, texte, client, maitre, ct);
        return await ModifierAsync(geste, texte, client, ct);
    }

    private static IssueGeste LigneRefusee(string id, string motif) => IssueGeste.Refuser(motif, new[] { IssueGeste.Ligne(id, motif) });

    private static async Task<ClientDivers?> LireAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT c.Id, c.Abrege, c.Civilite, c.Nom, c.Prenom, c.Statut, c.Email, c.Siren, c.DateNaissance, c.Groupe, c.ReleveFacture,
                   ad.Id AS IdAdresseClient, ad.IdAdresse, ad.LigneAdresse, ad.SuiteAdresse, ad.CodePostal, ad.Localite
            FROM rec.Client AS c WITH (UPDLOCK)
            OUTER APPLY (SELECT TOP (1) a.Id, a.IdAdresse, a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite FROM rec.ClientAdresse AS a
                         WHERE a.IdClient = c.Id ORDER BY a.ParDefaut DESC, a.Id) AS ad
            WHERE c.Id = @id AND c.Type = 'D'
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        string T(string c) => FormeLigne.Texte(r, c);
        var fiche = new Fiche(T("Civilite"), T("Nom"), T("Prenom"), T("Statut"), T("LigneAdresse"), T("SuiteAdresse"), T("CodePostal"), T("Localite"),
            T("Email"), T("Siren"), FormeLigne.DateDe(r, "DateNaissance"), T("Groupe") == "DS" && r["ReleveFacture"] is true);
        return new ClientDivers(r.GetInt32(0), T("Abrege"), fiche, CriteresConsultation.EntierDe(r, "IdAdresseClient"), CriteresConsultation.EntierDe(r, "IdAdresse"));
    }

    /// <summary>La fiche saisie : chaque valeur envoyée remplace celle de <paramref name="avant"/> ; la date de naissance saisie, telle quelle.</summary>
    private static (Fiche Fiche, string? Naissance) Saisie(GesteEnCours geste, Fiche avant)
    {
        string Col(string libelle, string defaut) => geste.Demande.Valeurs.TryGetValue(libelle, out var v) ? v?.Trim() ?? "" : defaut;
        string Sec(string section, string libelle, string defaut) => geste.Valeur(section, libelle) is { } v ? v.Trim() : defaut;
        const string A = LecteurClientsDivers.SectionAdresse, I = LecteurClientsDivers.SectionIdentification, P = LecteurClientsDivers.SectionParametrage;
        var naissance = geste.Valeur(I, LecteurClientsDivers.ChampNaissance)?.Trim();
        var special = geste.Valeur(P, LecteurClientsDivers.ChampSpecial) is { } s ? LecteurClientsDivers.Oui(s) : avant.Special;
        var fiche = new Fiche(Col(LecteurClientsDivers.ChampCivilite, avant.Civilite).ToUpperInvariant(), Col(LecteurClientsDivers.ChampNom, avant.Nom),
            Col(LecteurClientsDivers.ChampPrenom, avant.Prenom), Col(LecteurClientsDivers.ChampStatut, avant.Statut).ToUpperInvariant(),
            Sec(A, LecteurClientsDivers.ChampAdresse, avant.Ligne), Sec(A, LecteurClientsDivers.ChampComplement, avant.Suite),
            Sec(A, LecteurClientsDivers.ChampCodePostal, avant.CodePostal), Sec(A, LecteurClientsDivers.ChampVille, avant.Ville).ToUpperInvariant(),
            Sec(I, LecteurClientsDivers.ChampMail, avant.Mail), Sec(I, LecteurClientsDivers.ChampSiren, avant.Siren),
            naissance is null ? avant.Naissance : naissance.Length == 0 ? null : CriteresConsultation.Date(naissance), special);
        return (fiche, naissance);
    }

    /// <summary>Les contrôles de CmdMiseAjour_Click et de la base, chacun sur son champ.</summary>
    private static async Task<List<ChampEnErreur>> ControlerAsync(GesteEnCours geste, Fiche f, string? naissance, CancellationToken ct)
    {
        const string A = LecteurClientsDivers.SectionAdresse;
        var erreurs = new List<ChampEnErreur>();
        if (f.Nom.Length == 0) erreurs.Add(new ChampEnErreur(LecteurClientsDivers.ChampNom, "Le nom ne peut pas être vide."));
        else if (f.Nom.Length > 255) erreurs.Add(new ChampEnErreur(LecteurClientsDivers.ChampNom, "Le nom dépasse 255 caractères."));
        if (f.Prenom.Length > 60) erreurs.Add(new ChampEnErreur(LecteurClientsDivers.ChampPrenom, "Le prénom dépasse 60 caractères."));
        if (f.Civilite.Length > 0 && await DemandeClotureeV2.TableAsync(geste, "v2.CIVILITE", ct))
        {
            var saisie = await DemandeClotureeV2.ColonneAsync(geste, "v2.CIVILITE", "R_CIVILITE_UTILISABLE_SAISIE", ct) ? " AND R_CIVILITE_UTILISABLE_SAISIE = 1" : "";
            await using var r = await geste.LireAsync($"SELECT COUNT(*) FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = @c{saisie}", ct,
                new SqlParameter("@c", f.Civilite));
            if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0)
                erreurs.Add(new ChampEnErreur(LecteurClientsDivers.ChampCivilite, $"« {f.Civilite} » n'est pas une civilité de la liste du greffe."));
        }
        if (f.Statut is not ("A" or "S"))
            erreurs.Add(new ChampEnErreur(LecteurClientsDivers.ChampStatut, "Le statut est A (actif) ou S (en sommeil) : la case « Client actif » de RIG v2."));
        if (f.Ligne.Length == 0) erreurs.Add(IssueGeste.Champ(A, LecteurClientsDivers.ChampAdresse, "L'adresse ne peut pas être vide."));
        else if (f.Ligne.Length > 70) erreurs.Add(IssueGeste.Champ(A, LecteurClientsDivers.ChampAdresse, "La voie dépasse 70 caractères."));
        if (f.CodePostal.Length > 10) erreurs.Add(IssueGeste.Champ(A, LecteurClientsDivers.ChampCodePostal, "Le code postal dépasse 10 caractères."));
        if (f.Ville.Length > 70) erreurs.Add(IssueGeste.Champ(A, LecteurClientsDivers.ChampVille, "La ville dépasse 70 caractères."));
        if (naissance is { Length: > 0 } && f.Naissance is null)
            erreurs.Add(IssueGeste.Champ(LecteurClientsDivers.SectionIdentification, LecteurClientsDivers.ChampNaissance, "La date de naissance ne se lit pas (jj/mm/aaaa)."));
        return erreurs;
    }

    private static object Nul(string s) => s.Length == 0 ? DBNull.Value : s;

    /// <summary>Le client (CLIENT.MiseAJour) : ses champs, groupe DS et relevé pour un client spécial, date et auteur de la modification.</summary>
    private static Task<int> EcrireClientAsync(GesteEnCours geste, int id, Fiche f, CancellationToken ct)
        => geste.EcrireAsync("""
            UPDATE rec.Client SET Civilite = @civ, Nom = @nom, Prenom = @prenom, Email = @mail, Siren = @siren, DateNaissance = @naissance, Statut = @statut,
                   Groupe = @groupe, ReleveFacture = @releve, DateDerniereModification = @maintenant, IdCompteRattachement = @agent
            WHERE Id = @id
            """, ct, new SqlParameter("@civ", Nul(f.Civilite)), new SqlParameter("@nom", f.Nom), new SqlParameter("@prenom", Nul(f.Prenom)),
            new SqlParameter("@mail", Nul(f.Mail)), new SqlParameter("@siren", Nul(f.Siren)),
            new SqlParameter("@naissance", (object?)f.Naissance ?? DBNull.Value), new SqlParameter("@statut", f.Statut),
            new SqlParameter("@groupe", f.Special ? "DS" : DBNull.Value), new SqlParameter("@releve", f.Special),
            new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@agent", geste.Agent.Id), new SqlParameter("@id", id));

    /// <summary>L'adresse (OpenAdresse :3238-3263 puis :1944-1965) : une ADRESSE_BASE neuve, et le lien du client (le premier, sinon un neuf).</summary>
    private static async Task EcrireAdresseAsync(GesteEnCours geste, int idClient, int? idAdresseClient, Fiche f, CancellationToken ct)
    {
        var idAdresse = await geste.InsererAsync("rec.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NomVoie"] = f.Ligne, ["SuiteAdresse"] = f.Suite.Length == 0 ? null : f.Suite, ["CodePostal"] = f.CodePostal.Length == 0 ? null : f.CodePostal,
            ["Localite"] = f.Ville.Length == 0 ? null : f.Ville, ["Pays"] = "FRA", ["EtatInfo"] = "1",
        }, ct);
        if (idAdresseClient is { } lien)
            await geste.EcrireAsync("""
                UPDATE rec.ClientAdresse SET IdAdresse = @a, LigneAdresse = @l, SuiteAdresse = @s, CodePostal = @cp, Localite = @v WHERE Id = @id
                """, ct, new SqlParameter("@a", idAdresse), new SqlParameter("@l", f.Ligne), new SqlParameter("@s", Nul(f.Suite)),
                new SqlParameter("@cp", Nul(f.CodePostal)), new SqlParameter("@v", Nul(f.Ville)), new SqlParameter("@id", lien));
        else
            await geste.InsererAsync("rec.ClientAdresse", "Id", new Dictionary<string, object?>
            {
                ["IdClient"] = idClient, ["LigneAdresse"] = f.Ligne, ["SuiteAdresse"] = f.Suite.Length == 0 ? null : f.Suite,
                ["CodePostal"] = f.CodePostal.Length == 0 ? null : f.CodePostal, ["Localite"] = f.Ville.Length == 0 ? null : f.Ville, ["ParDefaut"] = true,
                ["TypeAdresse"] = "P", ["Pays"] = "FRA", ["IdAdresse"] = idAdresse,
            }, ct);
    }

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, string texte, ClientDivers c, CancellationToken ct)
    {
        var (f, naissance) = Saisie(geste, c.Fiche);
        var erreurs = await ControlerAsync(geste, f, naissance, ct);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        var adresseChange = (f.Ligne, f.Suite, f.CodePostal, f.Ville) != (c.Fiche.Ligne, c.Fiche.Suite, c.Fiche.CodePostal, c.Fiche.Ville);
        if (f == c.Fiche) return LigneRefusee(texte, "Aucune modification n'a été saisie : rien n'est enregistré.");
        if (adresseChange) await EcrireAdresseAsync(geste, c.Id, c.IdAdresseClient, f, ct);
        await EcrireClientAsync(geste, c.Id, f, ct);
        var nom = LecteurClientsDivers.Designation(f.Civilite, f.Nom, f.Prenom);
        return IssueGeste.Ecrit($"Le client divers {c.Abrege} ({nom}) est mis à jour.", [texte],
            new TraceGeste("client", $"le client divers {c.Abrege}", texte, "a modifie", c.Fiche, f));
    }

    private static async Task<IssueGeste> AjouterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (f, naissance) = Saisie(geste, new Fiche("", "", "", "A", "", "", "", "", "", "", null, false));
        var erreurs = await ControlerAsync(geste, f, naissance, ct);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        // Client.cs:494-502 (GetClientDiversNormalise) : un client divers de mêmes civilité, nom, prénom et adresse existe -- RIG v2 le reprend.
        var choisi = await FacturationV2.ClientDiversAsync(geste, f.Civilite, f.Nom, f.Prenom.Length == 0 ? null : f.Prenom,
            new FacturationV2.AdresseSaisie(f.Ligne, f.CodePostal, f.Ville), ct);
        if (choisi.Id is not null)
            return IssueGeste.Refuser(new ChampEnErreur(LecteurClientsDivers.ChampNom,
                $"Ce client divers existe déjà à cette adresse (abrégé {choisi.Abrege}) : recherchez-le pour le mettre à jour."));
        var (id, cree) = await FacturationV2.ClientAsync(geste, choisi, ct);
        // Le complément d'adresse (ADRBS_SUITE_ADRESSE, CLIAD_SUITE_ADRESSE), que l'adresse saisie du socle ne porte pas.
        if (f.Suite.Length > 0)
        {
            await geste.EcrireAsync("UPDATE rec.ClientAdresse SET SuiteAdresse = @s WHERE IdClient = @c", ct, new SqlParameter("@s", f.Suite), new SqlParameter("@c", id));
            await geste.EcrireAsync("UPDATE rec.Adresse SET SuiteAdresse = @s WHERE Id IN (SELECT IdAdresse FROM rec.ClientAdresse WHERE IdClient = @c)", ct,
                new SqlParameter("@s", f.Suite), new SqlParameter("@c", id));
        }
        await EcrireClientAsync(geste, id, f with { Civilite = choisi.Civilite }, ct);
        var cle = id.ToString(CultureInfo.InvariantCulture);
        var nom = LecteurClientsDivers.Designation(choisi.Civilite, f.Nom, f.Prenom);
        return IssueGeste.Ecrit($"Le client divers {cree} ({nom}) est créé.", [cle],
            new TraceGeste("client", $"le client divers {cree}", cle, "a cree", null, f with { Civilite = choisi.Civilite }));
    }

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>« 1 234,56 » (Format « # ### ##0.00 » de RIG v2), blancs ordinaires.</summary>
    private static string Montant(decimal m) => m.ToString("N2", Francais).Replace(' ', ' ').Replace(' ', ' ');

    /// <summary>« Détail des utilisations » (cmdDetailUtilisation_Click :2549-2696, AfficheSolde :2698-2717) : le classeur « DETAIL DU CLIENT
    /// abrégé - civilité prénom nom » rendu au poste. Sous les titres AFFAIRE, DATE, IDENTIFIANT, FACTURE, ENCAISSE : les factures et les
    /// encaissements par affaire (UNION, l'affaire puis les factures avant les encaissements, par date), chaque affaire suivie de son solde
    /// (SOLDEE, RESTANT DU ou TROP PERCU), puis les demandes tarifées non facturées, les lignes d'édition (INFO_DESTINATAIRE), les demandes
    /// dont il est client d'expédition et celles dont il est client par défaut (EXPRIMER) sans facture à son nom. RIG v2 ouvre Excel sans
    /// enregistrer ; la V3 rend le classeur au poste (ClasseurExcel : sa feuille « Resultat », titre en A1, titres en ligne 3, comme les autres
    /// exports). Rien n'est écrit en base ; le geste est au journal (« a ouvert »).</summary>
    private static async Task<IssueGeste> DetailUtilisationsAsync(GesteEnCours geste, string texte, ClientDivers c, CancellationToken ct)
    {
        var p = () => new SqlParameter("@c", c.Id);
        var lignes = new List<object?[]>();
        void Ligne(params object?[] cellules) => lignes.Add(cellules);
        Ligne("-- FACTURES ET ENCAISSEMENTS --");
        string? affaire = null;
        decimal facture = 0, encaisse = 0;
        void Solde()
        {
            if (affaire is null) return;
            var ecart = facture - encaisse;
            if (ecart > 0) Ligne(null, null, null, "RESTANT DU", null, ecart);
            else if (ecart < 0) Ligne(null, null, null, "TROP PERCU", -ecart, null);
            else Ligne(null, null, null, "SOLDEE", 0m, 0m);
            Ligne();
        }
        await using (var r = await geste.LireAsync("""
            SELECT 'F' AS Type, f.FACTU_NUMERO_FACTURE AS Id, d.DMND_ID_AFFRE AS IdAffaire, f.FACTU_MONTANT_TTC AS Montant, f.FACTU_DATE_CREATION AS DateCreation
            FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE WHERE f.FACTU_ID_CLIEN = @c
            UNION
            SELECT 'E', e.ENCMT_MODE_PAIEMENT + ISNULL(' ' + e.ENCMT_NUMERO_TITRE, ''), v.VENTI_ID_AFFRE, v.VENTI_MONTANT, e.ENCMT_DATE_ENCAISSEMENT
            FROM v2.VENTILATION AS v INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT WHERE v.VENTI_ID_CLIEN = @c
            ORDER BY IdAffaire, Type DESC, DateCreation
            """, ct, p()))
            while (await r.ReadAsync(ct))
            {
                var idAffaire = FormeLigne.Texte(r, "IdAffaire");
                if (affaire != idAffaire)
                {
                    Solde();
                    (facture, encaisse, affaire) = (0, 0, idAffaire);
                }
                var montant = CriteresConsultation.Decimal(r, "Montant") ?? 0m;
                var estFacture = FormeLigne.Texte(r, "Type") == "F";
                if (estFacture) facture += montant; else encaisse += montant;
                Ligne(null, idAffaire, FormeLigne.Date(FormeLigne.DateDe(r, "DateCreation")), FormeLigne.Texte(r, "Id"),
                    estFacture ? montant : null, estFacture ? null : montant);
            }
        Solde();
        Ligne();
        Ligne("-- DEMANDES TARIFEES --");
        await using (var r = await geste.LireAsync("""
            SELECT DISTINCT ARTUT_NUM_DEMANDE FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE IS NULL AND ARTUT_ID_CLIEN = @c ORDER BY ARTUT_NUM_DEMANDE
            """, ct, p()))
            while (await r.ReadAsync(ct)) Ligne(null, FormeLigne.Texte(r, "ARTUT_NUM_DEMANDE"));
        async Task DemandesAsync(string titre, string? sql)
        {
            Ligne();
            Ligne(titre);
            if (sql is null) return;
            await using var r = await geste.LireAsync(sql, ct, p());
            while (await r.ReadAsync(ct)) Ligne(null, FormeLigne.Texte(r, "DMND_ID_AFFRE"), FormeLigne.Texte(r, "DMND_NUM_DEMANDE"));
        }
        // Les lignes d'édition : INFO_DESTINATAIRE et LIGNE_EDITION, que la base d'un banc peut ne pas porter.
        await DemandesAsync("-- LIGNES EDITIONS --",
            await DemandeClotureeV2.ColonneAsync(geste, "v2.INFO_DESTINATAIRE", "INFDS_ID_CLIEN", ct) && await DemandeClotureeV2.ColonneAsync(geste, "v2.LIGNE_EDITION", "LGEDT_ID_DMND", ct)
                ? """
                  SELECT d.DMND_ID_AFFRE, d.DMND_NUM_DEMANDE FROM v2.INFO_DESTINATAIRE AS i INNER JOIN v2.LIGNE_EDITION AS l ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS
                  INNER JOIN v2.DEMANDE AS d ON l.LGEDT_ID_DMND = d.DMND_ID_DMND WHERE i.INFDS_ID_CLIEN = @c ORDER BY d.DMND_ID_DMND
                  """ : null);
        await DemandesAsync("-- CLIENT EXPEDITION (Nouveaux processus) --",
            "SELECT DMND_ID_AFFRE, DMND_NUM_DEMANDE FROM v2.DEMANDE WHERE DMND_ID_CLIENT_EXPEDITION = @c ORDER BY DMND_ID_DMND");
        await DemandesAsync("-- CLIENTS PAR DEFAUT --", """
            SELECT d.DMND_ID_AFFRE, d.DMND_NUM_DEMANDE FROM v2.EXPRIMER AS x INNER JOIN v2.DEMANDE AS d ON x.X_EXPRM_ID_DMND = d.DMND_ID_DMND
            WHERE x.X_EXPRM_ID_CLIEN = @c
              AND x.X_EXPRM_ID_DMND NOT IN (SELECT d2.DMND_ID_DMND FROM v2.DEMANDE AS d2 INNER JOIN v2.FACTURE AS f ON d2.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
                                           WHERE f.FACTU_ID_CLIEN = @c)
            ORDER BY d.DMND_ID_DMND
            """);
        var f = c.Fiche;
        var titre = $"DETAIL DU CLIENT {c.Abrege} - {string.Join(" ", new[] { f.Civilite, string.Join(" ", new[] { f.Prenom, f.Nom }.Where(x => x.Length > 0)) }.Where(x => x.Length > 0))}";
        var fichier = $"Detail-client-{c.Id}.xlsx";
        var classeur = ClasseurExcel.Ecrire(titre, ["", "AFFAIRE", "DATE", "IDENTIFIANT", "FACTURE", "ENCAISSE"], lignes);
        return new IssueGeste.Fait($"« {titre} » : classeur enregistré sur le poste ({fichier}).",
            [new TraceGeste("client", $"le client divers {c.Abrege}", texte, "a ouvert", null, new { Export = DetailUtilisations, Fichier = fichier })], [texte])
        { Fichier = new FichierGeste(fichier, Convert.ToBase64String(classeur)) { EnBase64 = true } };
    }

    /// <summary>« Editer un état général pour ce client » (MnuEtatClient_Click :3309-3445) : le document Word « ETAT GENERAL DU CLIENT abrégé -
    /// civilité nom prénom au jj/mm/aaaa à hh:mm », le tableau Date, Type, N° fact. ou payeur, Montant des factures (FACTURE) et des
    /// encaissements ventilés sur le client (VENTILATION, le payeur de l'encaissement), par date, et la ligne « Solde » (encaissé - facturé).
    /// Sans écriture : « Aucune écriture trouvée pour ce client » (:3434-3436). RIG v2 ouvre Word sans enregistrer ; la V3 rend le .docx au
    /// poste (DocumentWord : le titre en en-tête de page, en paysage -- RIG v2 met le titre dans le corps, en portrait). Rien n'est écrit en
    /// base ; le geste est au journal (« a ouvert »).</summary>
    private static async Task<IssueGeste> EtatGeneralAsync(GesteEnCours geste, string texte, ClientDivers c, CancellationToken ct)
    {
        var lignes = new List<IReadOnlyList<string>>();
        decimal solde = 0;
        await using (var r = await geste.LireAsync("""
            SELECT f.FACTU_DATE_CREATION AS DateMvt, 'Facture' AS Type, f.FACTU_NUMERO_FACTURE AS Libelle, f.FACTU_MONTANT_TTC AS Montant, f.FACTU_ID_CLIEN AS Cle
            FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = @c
            UNION
            SELECT v.VENTI_DATE_VENTILATION, 'Encaissement', e.ENCMT_DESIGNATION_PAYEUR, v.VENTI_MONTANT, v.VENTI_ID_VENTI
            FROM v2.VENTILATION AS v INNER JOIN v2.ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT WHERE v.VENTI_ID_CLIEN = @c
            ORDER BY 1, 2, 3
            """, ct, new SqlParameter("@c", c.Id)))
            while (await r.ReadAsync(ct))
            {
                var type = FormeLigne.Texte(r, "Type");
                var montant = CriteresConsultation.Decimal(r, "Montant") ?? 0m;
                solde += type == "Facture" ? -montant : montant;
                lignes.Add([FormeLigne.Date(FormeLigne.DateDe(r, "DateMvt")), type, FormeLigne.Texte(r, "Libelle"), Montant(montant)]);
            }
        if (lignes.Count == 0) return LigneRefusee(texte, "Aucune écriture trouvée pour ce client.");
        lignes.Add(["Solde", "", "", Montant(solde)]);
        var nom = LecteurClientsDivers.Designation(c.Fiche.Civilite, c.Fiche.Nom, c.Fiche.Prenom);
        var titre = $"ETAT GENERAL DU CLIENT {c.Abrege} - {nom} au {geste.Maintenant.ToString("dd/MM/yyyy 'à' HH:mm", Francais)}";
        var fichier = $"Etat-general-{c.Abrege}.docx";
        var document = DocumentWord.Paysage([titre], "", ["Date", "Type", "N° fact. ou payeur", "Montant"], lignes);
        return new IssueGeste.Fait($"État général du client {c.Abrege} : {lignes.Count - 1} écriture{(lignes.Count > 2 ? "s" : "")}, solde {Montant(solde)} €, " +
                                   $"document enregistré sur le poste ({fichier}).",
            [new TraceGeste("client", $"le client divers {c.Abrege}", texte, "a ouvert", null, new { Export = EtatGeneral, Fichier = fichier, Solde = solde })], [texte])
        { Fichier = new FichierGeste(fichier, Convert.ToBase64String(document)) { EnBase64 = true } };
    }

    /// <summary>Les lignes que la fusion fait passer du client copié au maître (FusionClientDivers :3832-3869), dans l'ordre de RIG v2.</summary>
    private static readonly (string Table, string Colonne)[] Reprises =
    [
        ("v2.ARTICLE_UTILISE", "ARTUT_ID_CLIEN"), ("v2.ENCAISSEMENT_EMIS_RATES", "ENCER_ID_CLIENT"), ("v2.FACTURE", "FACTU_ID_CLIEN"),
        ("v2.VENTILATION", "VENTI_ID_CLIEN"), ("v2.EXPRIMER", "X_EXPRM_ID_CLIEN"), ("v2.DEMANDE", "DMND_ID_CLIENT_EXPEDITION"),
        ("v2.INFO_DESTINATAIRE", "INFDS_ID_CLIEN"), ("v2.LETTRAGE", "LTTRG_ID_CLIEN"), ("v2.MANDATAIRE", "MNDTR_ID_CLIEN"), ("v2.AFFAIRE", "AFFRE_ID_CLIEN"),
    ];

    private static async Task<IssueGeste> FusionnerAsync(GesteEnCours geste, string texte, ClientDivers copie, string abregeMaitre, CancellationToken ct)
    {
        const string F = LecteurClientsDivers.SectionFusion;
        (int Id, string Nom, string Statut)? maitre = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.Id, LTRIM(RTRIM(CONCAT(c.Nom, ' ', c.Prenom))), ISNULL(c.Statut, '') FROM rec.Client AS c WITH (UPDLOCK)
            WHERE c.Abrege = @a AND c.Type = 'D' ORDER BY c.Id
            """, ct, new SqlParameter("@a", abregeMaitre)))
            if (await r.ReadAsync(ct)) maitre = (r.GetInt32(0), r.GetString(1), r.GetString(2));
        if (maitre is null)
            return IssueGeste.Refuser(IssueGeste.Champ(F, LecteurClientsDivers.ChampMaitre, $"Aucun client divers n'a l'abrégé « {abregeMaitre} » : le client maître est un client divers."));
        var m = maitre.Value;
        if (m.Id == copie.Id)
            return IssueGeste.Refuser(IssueGeste.Champ(F, LecteurClientsDivers.ChampMaitre, "Le client maître est ce client lui-même : choisissez un autre client divers."));
        // cmdFusionner_Click (:1611-1641) : l'alerte « Noms très différents du client maître ».
        var nomCopie = $"{copie.Fiche.Nom} {copie.Fiche.Prenom}".Trim();
        if (m.Nom.Length > 0 && NomsTresDifferents(m.Nom, nomCopie) && !LecteurClientsDivers.Oui(geste.Valeur(F, LecteurClientsDivers.ChampMalgre)))
            return IssueGeste.Refuser(IssueGeste.Champ(F, LecteurClientsDivers.ChampMaitre,
                $"Le nom du client maître '{m.Nom}' est très différent de celui de ce client ('{nomCopie}'). Cochez « Fusionner malgré des noms très différents » " +
                "pour fusionner quand même."));

        var (reprises, traces) = await FusionClientDiversAsync(geste, m.Id, copie.Id, ct);
        var lignes = reprises.Values.Sum();
        traces.Insert(0, new TraceGeste("client", $"le client divers {copie.Abrege}", texte, "a supprime", copie.Fiche,
            new { FusionneDans = abregeMaitre, IdMaitre = m.Id, Reprises = reprises }));
        return new IssueGeste.Fait($"Le client divers {copie.Abrege} est fusionné sur le client maître {abregeMaitre} ({lignes} ligne{(lignes > 1 ? "s" : "")} reprise" +
                                   $"{(lignes > 1 ? "s" : "")}), puis supprimé.", [.. traces], [texte]);
    }

    /// <summary>FusionClientDivers (:3794-3889), dans la transaction du geste : le maître en sommeil réactivé si la copie est active, les lignes
    /// de la copie passées au maître, puis ses adresses et la copie supprimées. Commune à « Fusionner » (cmdFusionner_Click) et à la fusion des
    /// doublons de « Statistiques des clients divers » (cmdFusionStats_Click :1701-1786). Rend les lignes reprises par table et les traces du
    /// réglage IM_ID_CLIENT_EXPERIAN repris.</summary>
    internal static async Task<(Dictionary<string, int> Reprises, List<TraceGeste> Traces)> FusionClientDiversAsync(GesteEnCours geste, int idMaitre, int idCopie,
                                                                                                                   CancellationToken ct)
    {
        // Les statuts relus à chaque fusion (:3807-3812) : une fusion précédente du même lot a pu réactiver le maître.
        string statutMaitre = "", statutCopie = "";
        await using (var r = await geste.LireAsync("SELECT Id, ISNULL(Statut, '') FROM rec.Client WITH (UPDLOCK) WHERE Id IN (@m, @c)", ct,
                         new SqlParameter("@m", idMaitre), new SqlParameter("@c", idCopie)))
            while (await r.ReadAsync(ct))
                if (r.GetInt32(0) == idMaitre) statutMaitre = r.GetString(1); else statutCopie = r.GetString(1);
        if (statutMaitre == "S" && statutCopie == "A")
            await geste.EcrireAsync("UPDATE rec.Client SET Statut = 'A' WHERE Id = @m", ct, new SqlParameter("@m", idMaitre));
        var reprises = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (table, colonne) in Reprises)
            if (await DemandeClotureeV2.ColonneAsync(geste, table, colonne, ct))
                reprises[table] = await geste.EcrireAsync($"UPDATE {table} SET {colonne} = @m WHERE {colonne} = @c", ct,
                    new SqlParameter("@m", idMaitre), new SqlParameter("@c", idCopie));
        var traces = new List<TraceGeste>();
        // PARAMETRAGE IM_ID_CLIENT_EXPERIAN (:3851-3852) : le réglage du greffe, s'il désigne ce client.
        if (await FacturationV2.ReglageAsync(geste, "IM_ID_CLIENT_EXPERIAN", ct) is { } experian && experian.Trim() == idCopie.ToString(CultureInfo.InvariantCulture)
            && await geste.ModifierReglageAsync("IM_ID_CLIENT_EXPERIAN", idMaitre.ToString(CultureInfo.InvariantCulture), ct) is ReglageEcrit.Modifie modifie)
            traces.Add(modifie.Trace);
        // Les deux colonnes lues (:3818) : la v2.ULT des bancs n'a pas ULT_LIBELLE (SQL 207 « Invalid column name », banc du 11/12/2026).
        if (await DemandeClotureeV2.ColonneAsync(geste, "v2.ULT", "ULT_VALEUR", ct) && await DemandeClotureeV2.ColonneAsync(geste, "v2.ULT", "ULT_LIBELLE", ct))
            reprises["v2.ULT"] = await geste.EcrireAsync("""
                UPDATE v2.ULT SET ULT_VALEUR = @m WHERE ULT_VALEUR = @c AND (ULT_LIBELLE = 'ID CLIENT DIVERS EN COURS' OR ULT_LIBELLE = 'ID CLIENT INTERESSE EN COURS')
                """, ct, new SqlParameter("@m", idMaitre.ToString(CultureInfo.InvariantCulture)), new SqlParameter("@c", idCopie.ToString(CultureInfo.InvariantCulture)));
        await geste.EcrireAsync("DELETE FROM rec.ClientAdresse WHERE IdClient = @c", ct, new SqlParameter("@c", idCopie));
        await geste.EcrireAsync("DELETE FROM rec.Client WHERE Id = @c", ct, new SqlParameter("@c", idCopie));
        return (reprises, traces);
    }

    /// <summary>NomsTresDifferents (:3642-3672) : les mots significatifs des deux noms, normalisés, se ressemblent à moins de 70 %.</summary>
    internal static bool NomsTresDifferents(string nomA, string nomB)
    {
        var a = MotsSignificatifs(Normaliser(nomA));
        var b = MotsSignificatifs(Normaliser(nomB));
        if (a == b) return false;
        if (a.Length == 0 || b.Length == 0) return true;
        var ta = a.Split(' ');
        var tb = b.Split(' ');
        return Math.Max(Score(ta, tb), Score(tb, ta)) < 0.7;
    }

    /// <summary>NormaliserNomComparaison (:3674-3701) : majuscules, accents retirés, tout ce qui n'est ni lettre A-Z ni chiffre devient un blanc.</summary>
    private static string Normaliser(string nom)
    {
        const string avec = "ÀÁÂÃÄÅÇÈÉÊËÌÍÎÏÑÒÓÔÕÖÙÚÛÜÝ", sans = "AAAAAACEEEEIIIINOOOOOUUUUY";
        var sb = new System.Text.StringBuilder();
        foreach (var x in nom.ToUpperInvariant())
        {
            var c = avec.IndexOf(x, StringComparison.Ordinal) is var i and >= 0 ? sans[i] : x;
            sb.Append(c is >= 'A' and <= 'Z' or >= '0' and <= '9' ? c : ' ');
        }
        return string.Join(" ", sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>MotsSignificatifsNom (:3703-3720) : sans les formes juridiques, civilités et articles ; le nom entier s'il ne reste rien.</summary>
    private static string MotsSignificatifs(string nom)
    {
        const string ignores = " SOCIETE STE SARL SAS SASU SA SCI EURL SNC SELARL SCP SCM EARL GAEC ASSOCIATION ASS CABINET MAITRE ME ETS ETABLISSEMENTS M MME MR MLLE LE LA LES DE DU DES ET L D ";
        if (nom.Length == 0) return nom;
        var reste = string.Join(" ", nom.Split(' ').Where(m => !ignores.Contains(" " + m + " ", StringComparison.Ordinal)));
        return reste.Length > 0 ? reste : nom;
    }

    /// <summary>ScoreMotsCommuns (:3722-3747) : pour chaque mot de a, sa meilleure ressemblance dans b (1 - Levenshtein / longueur), pondérée.</summary>
    private static double Score(string[] a, string[] b)
    {
        double total = 0;
        long poids = 0;
        foreach (var x in a)
        {
            double meilleure = 0;
            foreach (var y in b)
            {
                var longueur = Math.Max(x.Length, y.Length);
                if (longueur > 0) meilleure = Math.Max(meilleure, 1 - (double)Levenshtein(x, y) / longueur);
            }
            total += x.Length * meilleure;
            poids += x.Length;
        }
        return poids > 0 ? total / poids : 0;
    }

    private static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prec = Enumerable.Range(0, b.Length + 1).ToArray();
        var cour = new int[b.Length + 1];
        for (var i = 1; i <= a.Length; i++)
        {
            cour[0] = i;
            for (var j = 1; j <= b.Length; j++)
                cour[j] = Math.Min(Math.Min(prec[j] + 1, cour[j - 1] + 1), prec[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prec, cour) = (cour, prec);
        }
        return prec[b.Length];
    }
}

/// <summary>
/// « Provisionner un compte » (PROC_CLIPROVI) : FrmAddProviCliCmpte.frm.
/// LE CLIENT (m_Controle_Client :528-619), chaque refus sur le champ « Client » : vide (« Aucun client n'a été saisi! », cmdSuite_Click :465-472) ;
///   un numéro de PC se complète en son abrégé (DetectComptePC / m_AutoCreeNumPC, :539) ; inconnu (« Aucun client ne correspond à cet abrégé ! ») ;
///   pas en compte (« Le client correspondant à cet abrégé n'est pas un client en compte ! ») ; en sommeil (« … est en sommeil ! ») ; bloqué : RIG v2
///   demande « Voulez-vous continuer ? » (:556-565), la V3 refuse en rouge sauf case « Accepter un client bloqué » cochée.
/// L'ENCAISSEMENT (la fenêtre de saisie ULT_CLI_ENCMT_EVOL en mode enacm_AddEncmt, :343-345) : les contrôles de la gestion commerciale
///   (GestesGestionCommerciale : le mode de paiement utilisable en saisie, celui du client sinon CH, pas PV ; le montant obligatoire et non nul, de
///   signe compatible avec le type du mode ; le payeur obligatoire hors espèces, « civilité nom prénom » du client par défaut ; la date : ni future,
///   ni avant la dernière TVA validée ou le dernier relevé du client).
/// L'ÉCRITURE (AjoutProvision :234-405), dans une seule transaction : l'AFFAIRE (« VENTILATION du compte client : &lt;id&gt; (&lt;abrégé&gt;) », son
///   créateur), l'ARRIVEE AUT et la DEMANDE FACT à l'état V, focus 1, état de processus 1, nommée « VENTILATION du Cmpt N° &lt;id&gt; » (le socle
///   CreationV2.CreerDemandeAvecArriveeAsync : numéro DMD, catégorie, ligne du rapport général close), le lien EXPRIMER client / demande (:334),
///   puis l'ENCAISSEMENT (date sans heure, mode, titre, banque, payeur, commentaire, l'utilisateur ; NF525 : la file) et sa VENTILATION de tout le
///   montant sur l'affaire et le client (le tiers payeur de la PC pour un compte PC). L'arrivée de l'encaissement reste vide : 28 des 30
///   provisions de RIG_DEV (affaires « VENTILATION du compte client », copie du 04/12/2026) ont ENCMT_ID_ARRV NULL.
/// PAR LOT : un client par ligne, son montant, son titre et son payeur (ChampsParLigne) ; chaque ligne sa transaction (route /lots).
/// TRACE : famille « encaissement », « a cree ».
/// </summary>
internal sealed class EcrivainProvisionsClients : IEcrivainEcran
{
    public string Procedure => "PROC_CLIPROVI";
    public string Ecran => "Provisionner un compte";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string EtapeClient = "Client", EtapeEncaissement = "Encaissement";
    internal const string ChampClient = "Client", ChampBloque = "Accepter un client bloqué", ChampMontant = "Montant", ChampMode = "Mode de paiement",
                          ChampDate = "Date d'encaissement", ChampPayeur = "Payeur", ChampBanque = "Banque", ChampTitre = "N° de titre", ChampCommentaire = "Commentaire";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string V(string etape, string libelle) => geste.Valeur(etape, libelle)?.Trim() ?? "";
        ChampEnErreur Client(string message) => IssueGeste.Champ(EtapeClient, ChampClient, message);
        ChampEnErreur Enc(string champ, string message) => IssueGeste.Champ(EtapeEncaissement, champ, message);

        // 1. Le client (m_Controle_Client).
        var saisi = V(EtapeClient, ChampClient).ToUpperInvariant();
        if (saisi.Length == 0)
            return IssueGeste.Refuser(Client("Aucun client n'a été saisi! Poursuite impossible : saisissez un abrégé client ou utilisez la recherche."));
        if (LecteurLettresChequesComptes.NumeroPc(saisi, geste.Maintenant) is { } pc) saisi = pc.Cle[2..4] + pc.Nature.ToUpperInvariant() + pc.Cle[4..];
        var client = await GestesGestionCommerciale.ClientAsync(geste, saisi, null, ct);
        if (client is null) return IssueGeste.Refuser(Client("Aucun client ne correspond à cet abrégé ! Vérifiez votre saisie ou utilisez la recherche de client."));
        if (!string.Equals(client.Type, "C", StringComparison.OrdinalIgnoreCase))
            return IssueGeste.Refuser(Client("Le client correspondant à cet abrégé n'est pas un client en compte ! Vérifiez votre saisie ou utilisez la recherche de client."));
        if (client.Statut == "S")
            return IssueGeste.Refuser(Client("Le client correspondant à cet abrégé est en sommeil ! Vérifiez votre saisie ou utilisez la recherche de client."));
        if (client.Statut == "B" && !LecteurClientsDivers.Oui(V(EtapeClient, ChampBloque)))
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeClient, ChampBloque,
                "Le client correspondant à cet abrégé est bloqué. Cochez « Accepter un client bloqué » pour continuer."));

        // 2. L'encaissement (FrmSaisieEncmtEvol, m_VerifierSaisie) : tous les champs, puis un seul refus.
        var erreurs = new List<ChampEnErreur>();
        decimal montant = 0m;
        if (V(EtapeEncaissement, ChampMontant) is not { Length: > 0 } texteMontant) erreurs.Add(Enc(ChampMontant, "Le montant de l'encaissement n'est pas saisi."));
        else if (CriteresConsultation.Montant(texteMontant) is not { } m) erreurs.Add(Enc(ChampMontant, "Le montant ne se lit pas."));
        else if ((montant = decimal.Round(m, 2)) == 0m) erreurs.Add(Enc(ChampMontant, "Au moins une de vos ventilations avait un montant à ZERO, ce qui est interdit."));
        var modeSaisi = V(EtapeEncaissement, ChampMode) is { Length: > 0 } ms ? ms : client.ModePaiement ?? "CH";
        var (mode, typeMode) = await GestesGestionCommerciale.ModeAsync(geste, modeSaisi, ct);
        if (mode is null) erreurs.Add(Enc(ChampMode, $"Le mode de réglement « {modeSaisi} » n'est pas un mode de paiement utilisable en saisie."));
        else if (string.IsNullOrEmpty(typeMode)) erreurs.Add(Enc(ChampMode, "Le type de paiement associé au mode de paiement séléctionné est introuvable."));
        else if (mode == "PV") erreurs.Add(Enc(ChampMode, "La reprise d'un encaissement (mode PV, ENCAISSEMENT_REPRIS) ne se fait pas dans la V3."));
        var payeur = V(EtapeEncaissement, ChampPayeur) is { Length: > 0 } p ? p : client.Designation;
        if (typeMode is not null && typeMode != "ES" && payeur.Length == 0) erreurs.Add(Enc(ChampPayeur, "Le payeur n'est pas renseigné."));
        if (montant != 0m && typeMode == "RBT" && montant > 0m)
            erreurs.Add(Enc(ChampMontant, "Le mode de paiement choisi est de type 'Remboursement'. Il ne peut être associé qu'à un montant négatif."));
        if (montant < 0m && typeMode is not null && typeMode != "RBT" && typeMode != "REG")
            erreurs.Add(Enc(ChampMontant, "Vous avez saisi un encaissement avec un montant négatif.  Pourtant le mode de réglement choisi n'est ni un remboursement ni une régularisation !"));
        var date = geste.Maintenant.Date;
        var cleDate = GesteEcran.Cle(EtapeEncaissement, ChampDate);
        if (V(EtapeEncaissement, ChampDate) is { Length: > 0 } texteDate)
        {
            if (CriteresConsultation.Date(texteDate) is { } d) date = d.Date;
            else erreurs.Add(new ChampEnErreur(cleDate, "La date d'encaissement ne se lit pas (jj/mm/aaaa)."));
        }
        if (erreurs.All(e => e.Champ != cleDate) && await GestesGestionCommerciale.TesterDateAsync(geste, date, [client.Id], cleDate, ct) is { } erreurDate)
            erreurs.Add(erreurDate);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // 3. AjoutProvision : l'affaire, l'arrivée et la demande FACT à l'état V, puis EXPRIMER.
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var (demande, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, "FACT", "V", ct);
        if (demande is null) return IssueGeste.Refuser(refus ?? "Votre demande n'a pu aboutir : une incompatibilité a été détectée dans la base de donnée. Rien n'est enregistré.");
        var idClient = client.Id.ToString(CultureInfo.InvariantCulture);
        await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_LIBELLE = @libelle, AFFRE_ID_UTLST_CREATION = @agent WHERE AFFRE_ID_AFFRE = @id", ct,
            new SqlParameter("@libelle", $"VENTILATION du compte client : {idClient} ({client.Abrege})"), new SqlParameter("@agent", (object?)utilisateur ?? DBNull.Value),
            new SqlParameter("@id", demande.IdAffaire));
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE", ct);
        var valeurs = new List<(string Colonne, object Valeur)> { ("DMND_NOM", LecteurProvisionsClients.PrefixeDemande + idClient) };
        foreach (var (colonne, valeur) in new (string, object)[] { ("DMND_FOCUS", 1), ("DMND_ETAT_PROSS", "1") })
            if (colonnes.Contains(colonne)) valeurs.Add((colonne, valeur));
        await geste.EcrireAsync($"UPDATE v2.DEMANDE SET {string.Join(", ", valeurs.Select(v => $"{v.Colonne} = @{v.Colonne}"))} WHERE DMND_ID_DMND = @id", ct,
            [.. valeurs.Select(v => new SqlParameter("@" + v.Colonne, v.Valeur)), new SqlParameter("@id", demande.Id)]);
        // :334 n'écrit que le client et la demande ; le reste vient des DEFAULT de RIG v2 (EXPRIMER.sql), absents de la base V3 : SQL 515
        // « Cannot insert the value NULL into column 'X_EXPRM_DESIGNATION' » sur la copie de dev, capture du 11/12/2026.
        await GuichetCommandesWeb.ExprimerAsync(geste, demande.Id, client.Id, ct);

        // 4. L'encaissement et sa ventilation (le tiers payeur de la PC d'un compte PC).
        int? payeurPc = null;
        if (client.ComptePc)
            await using (var r = await geste.LireAsync("SELECT TOP (1) PRCLL_ID_PYEUR FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_CLIEN = @c", ct, new SqlParameter("@c", client.Id)))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) payeurPc = Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
        var encaissement = await GestesGestionCommerciale.InsererEncaissementAsync(geste, montant, date, mode!, V(EtapeEncaissement, ChampTitre),
            V(EtapeEncaissement, ChampBanque), payeur, V(EtapeEncaissement, ChampCommentaire), null, utilisateur, ct);
        await GestesGestionCommerciale.InsererVentilationAsync(geste, encaissement, demande.IdAffaire, client.Id, payeurPc, montant, date, ct);
        var cle = demande.Id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Provision de {CriteresConsultation.Euros(montant)} ({mode}) enregistrée sur le compte {client.Abrege} : encaissement n° {encaissement}, " +
                                $"demande n° {demande.Numero}.", [cle],
            new TraceGeste("encaissement", $"la provision du compte {client.Abrege}", encaissement.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Client = client.Abrege, Montant = montant, Mode = mode, Payeur = payeur, Date = date, Demande = demande.Numero, Affaire = demande.IdAffaire }));
    }
}

/// <summary>
/// « Trop-perçus » (PROC_TROPPERCU) : frmGestTropPercus.frm.
/// COMMUN AUX GESTES : au moins une affaire cochée (« Aucune affaire n'est sélectionnée dans la liste. », cmdImprimer_Click :1903-1908) ; le greffe
///   qui utilise les lettres-chèques de trop-perçu (GRPAR_USE_LC_TROP_PERCU, Form_Activate :2378-2389). Chaque affaire cochée est relue dans la
///   transaction (LecteurTropPercus.AffairesAsync) : une affaire qui n'est plus terminée, ou plus en trop-perçu, est refusée en rouge et ne part pas ;
///   les autres partent (RIG v2 écrit chaque affaire dans sa propre transaction, Solde_Factures :2229-2258).
/// LETTRES-CHÈQUES (EditLettreChq :1475-1885, VerifImpression :2133-2176, Solde_Factures :2191-2309) : la banque de remboursement (BANQU_POUR_LC,
///   mode RBT, Form_Activate :2398-2417 ; aucune : « Aucune banque de remboursement n'a été spécifiée... »), le numéro de la première lettre-chèque
///   (frmLettresChequesInit, chiffres seuls ; le compteur de la banque par défaut), une lettre-chèque PAR affaire, numérotée dans l'ordre du greffe
///   (EXPRESSO_LC_ORDRE_NUM : C croissant, D décroissant, :1524-1535). Pour chaque affaire : UN ENCAISSEMENT (date du jour sans heure, banque =
///   son nom, payeur = l'intitulé du greffe, l'utilisateur, l'arrivée d'une demande de l'affaire sinon la première, MOINS le trop-perçu, titre =
///   le numéro de la lettre-chèque, le mode de la banque) et SA VENTILATION ; puis le compteur de la banque (dernier numéro + 1, ou - 1 en
///   décroissant, :2264-2271). Les lettres-chèques (« &lt;modèle de la banque&gt;_TropPercu.rpt ») et leur duplicata (Expresso_CHEQUE_TROPPERCUD.rpt,
///   GRPAR_DUPLICATA_LETTRE_CHEQUE) vont dans la file des éditions. Le mode retenu est gardé dans EXPRESSO_LC_MODEPAIEMENT_CH (SaveParamModePaiement
///   :1958-1971), s'il existe.
/// VIREMENT (cmdImprimer_Click :1924-1936) : les mêmes encaissements, sans numéro ni compteur ; le mode est gardé dans EXPRESSO_LC_MODEPAIEMENT_VI.
/// LISTE DES REMBOURSEMENTS (EditListeRemb :1300-1473) : « Expresso_TropPercu.rpt » des affaires cochées dans la file des éditions, sans écriture.
/// PASSER EN PROFIT (cmdProfit_Click :1987-2113) : le mode EXPRESSO_MODE_PAIEMENT_PROFIT (absent : « Le mode de paiement à utiliser pour le passage
///   en profit n'a pas été défini. ») ; par affaire au trop-perçu non nul, un ENCAISSEMENT « Passage en profit automatique » (maintenant, payeur =
///   l'intitulé du greffe, MOINS le trop-perçu, l'arrivée, l'utilisateur) et sa VENTILATION (maintenant).
/// ÉCARTS NOMMÉS : RIG v2 imprime puis demande si l'impression s'est bien passée (VerifImpression) ; la V3 écrit et pose les éditions dans la file
///   (une lettre-chèque ratée s'enregistre dans « Chèques émis perdus »). La réédition des factures après les lettres-chèques
///   (ReediterFactures :2328-2351, EXPRESSO_LC_REEDITFACT) n'est pas reprise : le duplicata d'une facture se fait dans « Gestion commerciale ».
///   Un réglage absent de la base (EXPRESSO_LC_ORDRE_NUM, EXPRESSO_LC_MODEPAIEMENT_*) n'est pas créé : la V3 ne crée pas de réglage (EcritureReglage).
/// NF525 : chaque encaissement entre dans la file FILE_TRAITEMENT (GestesGestionCommerciale.InsererEncaissementAsync).
/// TRACE : famille « encaissement », « a cree » ; « demande » pour la liste.
/// </summary>
internal sealed class EcrivainTropPercus : IEcrivainEcran
{
    public string Procedure => "PROC_TROPPERCU";
    public string Ecran => "Trop-perçus";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string LettresCheques = "Lettres-chèques", Virement = "Virement", Liste = "Liste des remboursements", Profit = "Passer en profit";
    internal const string ParamBanque = "Banque de remboursement", ParamNumero = "N° de la première lettre-chèque", Processus = "TROPPERCU";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (LettresCheques or Virement or Liste or Profit))
            return IssueGeste.Refuser($"Geste « {nom} » inconnu des trop-perçus : {LettresCheques}, {Virement}, {Liste} ou {Profit}.");
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucune affaire n'est sélectionnée dans la liste.");
        if (await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_USE_LC_TROP_PERCU", ct) is { } usage && !Convert.ToBoolean(usage, CultureInfo.InvariantCulture))
            return IssueGeste.Refuser("Votre greffe est configuré pour ne pas utiliser les lettres chèques de trop perçu (cf les paramètres globaux)");

        var erreurs = new List<ChampEnErreur>();
        var cochees = new List<(int Affaire, int Client, string Id)>();
        foreach (var id in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
        {
            var parts = id.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var a)
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var c)) cochees.Add((a, c, id));
            else erreurs.Add(IssueGeste.Ligne(id, "Cette ligne ne se lit pas : relisez la liste."));
        }
        // Les affaires relues, sans période ni rompu (tout trop-perçu non nul se rembourse ou passe en profit, :2034).
        var criteres = new LecteurTropPercus.CriteresCharges(geste.Maintenant.Date, geste.Maintenant.Date, true, false, [], -999_999_999m, null,
            [.. LecteurLettresChequesGroupees.Services], null);
        var lues = await LecteurTropPercus.AffairesAsync(geste.Base, geste.Transaction, criteres, [.. cochees.Select(x => x.Affaire).Distinct()], ct);
        var retenues = new List<LecteurTropPercus.AffaireTropPercu>();
        foreach (var (affaire, client, id) in cochees)
        {
            var l = lues.FirstOrDefault(x => x.Affaire == affaire && x.Client == client);
            if (l is null || l.ARembourser == 0m || (nom != Profit && l.ARembourser < 0m))
                erreurs.Add(IssueGeste.Ligne(id, $"L'affaire n° {affaire} n'a plus de trop-perçu à rembourser à ce client (affaire en cours, ou soldée) : relisez la liste."));
            else retenues.Add(l);
        }
        if (retenues.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucune affaire cochée n'est à rembourser.", erreurs);

        return nom switch
        {
            Liste => await ListeAsync(geste, retenues, erreurs, ct),
            Profit => await ProfitAsync(geste, retenues, erreurs, ct),
            _ => await RembourserAsync(geste, nom == LettresCheques, retenues, erreurs, ct),
        };
    }

    private static string Valeur(GesteEnCours geste, string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";

    private static string Fin(List<ChampEnErreur> erreurs)
        => erreurs.Count == 0 ? "" : $" {erreurs.Count} affaire{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge.";

    private static async Task<IssueGeste> RembourserAsync(GesteEnCours geste, bool lettre, List<LecteurTropPercus.AffaireTropPercu> retenues,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var banques = await EcrivainLettresChequesGroupees.BanquesAsync(geste, ct);
        if (banques.Count == 0) return IssueGeste.Refuser("Aucune banque de remboursement n'a été spécifiée. Vous ne pouvez pas éditer de lettres chèques.");
        var champs = new List<ChampEnErreur>();
        var banque = EcrivainLettresChequesGroupees.Choisir(banques, Valeur(geste, ParamBanque));
        if (banque is null)
            champs.Add(new ChampEnErreur(ParamBanque, $"« {Valeur(geste, ParamBanque)} » n'est pas une banque de remboursement : {string.Join(", ", banques.Select(b => b.Libelle))}."));
        long premier = 0;
        if (lettre && banque is not null)
        {
            var saisi = Valeur(geste, ParamNumero);
            if (saisi.Length == 0) premier = banque.Compteur ?? 1;
            else if (saisi.All(char.IsAsciiDigit) && saisi.Length <= 9) premier = long.Parse(saisi, CultureInfo.InvariantCulture);
            else champs.Add(new ChampEnErreur(ParamNumero, "Le numéro de la lettre-chèque ne se saisit qu'en chiffres."));
        }
        if (champs.Count > 0) return IssueGeste.Refuser(champs[0].Message, champs);

        var decroissant = lettre && (await FacturationV2.ReglageAsync(geste, "EXPRESSO_LC_ORDRE_NUM", ct))?.Trim() == "D";
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var payeur = await EcrivainLettresChequesGroupees.IntituleGreffeAsync(geste, ct);
        var jour = geste.Maintenant.Date;
        var traces = new List<TraceGeste>();
        var lettres = new List<(LecteurTropPercus.AffaireTropPercu Affaire, long Numero, int Encaissement)>();
        var numero = premier;
        foreach (var a in retenues)
        {
            var arrivee = await EcrivainLettresChequesGroupees.ArriveeAsync(geste, a.Affaire, ct);
            var enc = await GestesGestionCommerciale.InsererEncaissementAsync(geste, -a.ARembourser, jour, banque!.Mode,
                lettre ? numero.ToString(CultureInfo.InvariantCulture) : null, banque.Nom.Trim(), payeur, null, arrivee, utilisateur, ct);
            await GestesGestionCommerciale.InsererVentilationAsync(geste, enc, a.Affaire, a.Client, null, -a.ARembourser, jour, ct);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {enc}", enc.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Geste = lettre ? LettresCheques : Virement, Affaire = a.Affaire, Montant = -a.ARembourser, Mode = banque.Mode, Banque = banque.Code,
                      Titre = lettre ? numero : (long?)null }));
            lettres.Add((a, numero, enc));
            if (lettre) numero += decroissant ? -1 : 1;
        }
        var editions = new List<EditionGeste>();
        var total = retenues.Sum(a => a.ARembourser);
        if (lettre)
        {
            // Le compteur de la banque : le dernier numéro imprimé + 1 (croissant) ou - 1 (décroissant), :2264-2271.
            var dernier = lettres[^1].Numero;
            var suivant = decroissant ? dernier - 1 : dernier + 1;
            await geste.EcrireAsync("UPDATE v2.BANQUE SET BANQU_LC_COMPTEUR = @n WHERE BANQU_ID_BANQU = @b", ct, new SqlParameter("@n", suivant), new SqlParameter("@b", banque!.Id));
            traces.Add(new TraceGeste("reglage", $"le compteur des lettres-chèques de la banque {banque.Code}", banque.Id.ToString(CultureInfo.InvariantCulture),
                "a modifie", new { Compteur = banque.Compteur }, new { Compteur = suivant }));
            var requete = RequeteLettres(lettres, total);
            var titre = lettres.Count == 1 ? $"Lettre-chèque n° {premier}" : $"Lettres-chèques n° {premier} à {dernier}";
            editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, titre, $"{banque.Modele}_TropPercu.rpt",
                requete, lettres.Count, total), "", ct)).Edition);
            if (await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_DUPLICATA_LETTRE_CHEQUE", ct) is { } d && Convert.ToBoolean(d, CultureInfo.InvariantCulture))
                editions.Add((await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, titre + " (duplicata)",
                    "Expresso_CHEQUE_TROPPERCUD.rpt", requete, lettres.Count, total), "", ct)).Edition);
        }
        // SaveParamModePaiement (:1958-1971) : le mode retenu, si le réglage existe.
        if (await geste.ModifierReglageAsync(lettre ? "EXPRESSO_LC_MODEPAIEMENT_CH" : "EXPRESSO_LC_MODEPAIEMENT_VI", banque!.Mode, ct) is ReglageEcrit.Modifie m)
            traces.Add(m.Trace);
        var message = lettre
            ? $"{lettres.Count} lettre{(lettres.Count > 1 ? "s" : "")}-chèque{(lettres.Count > 1 ? "s" : "")} ({banque.Libelle}, n° {premier}" +
              $"{(lettres.Count > 1 ? $" à {lettres[^1].Numero}" : "")}) pour {CriteresConsultation.Euros(total)} : un encaissement par affaire. Prochaine lettre-chèque : n° " +
              $"{(decroissant ? lettres[^1].Numero - 1 : lettres[^1].Numero + 1)}. Les lettres-chèques sont dans la file des éditions."
            : $"Virement de {CriteresConsultation.Euros(total)} ({banque.Libelle}) : {lettres.Count} affaire{(lettres.Count > 1 ? "s" : "")} remboursée{(lettres.Count > 1 ? "s" : "")}, " +
              "un encaissement par affaire.";
        return new IssueGeste.Fait(message + Fin(erreurs), [.. traces], [.. retenues.Select(a => a.Id)]) { Editions = [.. editions], Erreurs = [.. erreurs] };
    }

    private static async Task<IssueGeste> ProfitAsync(GesteEnCours geste, List<LecteurTropPercus.AffaireTropPercu> retenues, List<ChampEnErreur> erreurs,
        CancellationToken ct)
    {
        var mode = (await FacturationV2.ReglageAsync(geste, "EXPRESSO_MODE_PAIEMENT_PROFIT", ct))?.Trim();
        if (string.IsNullOrEmpty(mode))
            return IssueGeste.Refuser("Le mode de paiement à utiliser pour le passage en profit n'a pas été défini. Veuillez le paramétrer dans les paramètres globaux.");
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var payeur = await EcrivainLettresChequesGroupees.IntituleGreffeAsync(geste, ct);
        var traces = new List<TraceGeste>();
        foreach (var a in retenues)
        {
            var arrivee = await EcrivainLettresChequesGroupees.ArriveeAsync(geste, a.Affaire, ct);
            var enc = await GestesGestionCommerciale.InsererEncaissementAsync(geste, -a.ARembourser, geste.Maintenant, mode, null, null, payeur,
                "Passage en profit automatique", arrivee, utilisateur, ct);
            await GestesGestionCommerciale.InsererVentilationAsync(geste, enc, a.Affaire, a.Client, null, -a.ARembourser, geste.Maintenant, ct);
            traces.Add(new TraceGeste("encaissement", $"l'encaissement n° {enc}", enc.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Geste = Profit, Affaire = a.Affaire, Montant = -a.ARembourser, Mode = mode }));
        }
        var total = retenues.Sum(a => a.ARembourser);
        return new IssueGeste.Fait($"Passage en profit de {retenues.Count} trop-perçu{(retenues.Count > 1 ? "s" : "")} ({CriteresConsultation.Euros(total)}, mode {mode})." +
                                   Fin(erreurs), [.. traces], [.. retenues.Select(a => a.Id)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>« Liste des remboursements » (EditListeRemb :1300-1473) : Expresso_TropPercu.rpt des affaires cochées, sans écriture en base.</summary>
    private static async Task<IssueGeste> ListeAsync(GesteEnCours geste, List<LecteurTropPercus.AffaireTropPercu> retenues, List<ChampEnErreur> erreurs,
        CancellationToken ct)
    {
        var total = retenues.Sum(l => l.ARembourser);
        var lignes = retenues.Select(l => new object?[] { l.Affaire, l.Client, l.Beneficiaire, Adresse(l), l.Encaisse, l.Facture, l.ARembourser, l.Factures }).ToList();
        var requete = TableEtat.Requete(["ID_AFFAIRE", "ID_CLIENT", "NOM_CLIEN", "ADRESSE_CLIEN", "ENCAISSE", "FACTURE", "TROPPERCU", "FACTURES"], lignes);
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, "Liste des trop perçus", "Expresso_TropPercu.rpt",
            requete, retenues.Count, total), "", ct);
        return new IssueGeste.Fait($"Liste des trop perçus ({retenues.Count} affaire{(retenues.Count > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)}) dans la file des éditions." +
                                   Fin(erreurs),
            [new TraceGeste("demande", "la liste des trop perçus", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = "Expresso_TropPercu.rpt", Affaires = retenues.Select(l => l.Affaire).ToArray(), Total = total })],
            [.. retenues.Select(l => l.Id)]) { Editions = [edition], Erreurs = [.. erreurs] };
    }

    private static string Adresse(LecteurTropPercus.AffaireTropPercu l)
        => l.LigneAdresse + (string.IsNullOrWhiteSpace(l.SuiteAdresse) ? "" : "\n\r" + l.SuiteAdresse.Trim()) + "\n\r" + l.CodePostal + " " + l.Ville;

    private static string Sql(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>Les lettres-chèques (EditLettreChq :1581-1835) : pour chaque affaire, son bénéficiaire, son numéro, son montant en chiffres et en lettres,
    /// puis les factures et les encaissements de l'affaire, sans l'encaissement de remboursement qui vient d'être écrit.</summary>
    private static string RequeteLettres(List<(LecteurTropPercus.AffaireTropPercu Affaire, long Numero, int Encaissement)> lettres, decimal total)
        => string.Join(" UNION ALL ", lettres.Select(x =>
        {
            var (a, numero, enc) = x;
            var entete = $"{a.Affaire} AS ID_AFFAIRE, {Sql(a.Beneficiaire)} AS NOM_CLIEN, {Sql(Adresse(a))} AS ADRESSE_CLIEN, c.CLIEN_ABREGE AS REFERENCE, " +
                         $"'{numero.ToString(CultureInfo.InvariantCulture)}' AS NUM_CHEQUE, '{a.ARembourser.ToString("0.00", CultureInfo.InvariantCulture)}' AS TROPPERCU, " +
                         $"{Sql(NombreEnLettres.Euros(a.ARembourser))} AS TROPPERCULETTRES";
            return $"SELECT {entete}, 'Facture' AS FACT_OU_ENC, ISNULL(f.FACTU_REFERENCES_CLIENT, '') + ' ' AS REF_FACTURE, f.FACTU_DATE_CREATION AS DATE, " +
                   "f.FACTU_MONTANT_TTC AS MONTANT, f.FACTU_NUMERO_FACTURE AS NUMERO FROM FACTURE AS f INNER JOIN DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE " +
                   $"INNER JOIN CLIENT AS c ON c.CLIEN_ID_CLIEN = f.FACTU_ID_CLIEN WHERE d.DMND_ID_AFFRE = {a.Affaire} AND f.FACTU_ID_CLIEN = {a.Client} " +
                   $"UNION ALL SELECT {entete}, 'Encaissement', ' ', v.VENTI_DATE_VENTILATION, v.VENTI_MONTANT, e.ENCMT_NUMERO_TITRE FROM VENTILATION AS v " +
                   "INNER JOIN ENCAISSEMENT AS e ON e.ENCMT_ID_ENCMT = v.VENTI_ID_ENCMT INNER JOIN CLIENT AS c ON c.CLIEN_ID_CLIEN = v.VENTI_ID_CLIEN " +
                   $"WHERE v.VENTI_ID_AFFRE = {a.Affaire} AND v.VENTI_ID_CLIEN = {a.Client} AND v.VENTI_ID_ENCMT <> {enc}";
        }));
}

/// <summary>
/// « Comptes des mandataires » (PROC_CPTEMANDATAIRE) : frmCpteMandataires.frm. Deux gestes, aucune écriture en base (RIG v2 ne remplit qu'une table
/// temporaire, ##CPTEMANDATAIRE, pour son état) :
///   - IMPRIMER (cmdImprimer_Click :522-553, m_RemplirCrystal :555-847) : au moins un payeur coché (« Aucun tiers-payeur n'est sélectionné dans la
///     liste. ») ; pour chaque payeur coché, chaque compte PC (procédure, client non en sommeil, facturé ou ventilé à ce payeur jusqu'à l'arrêté,
///     filtre de clôture), son HT (prix x quantité des articles facturés), sa TVA, ses débours et son encaissé (:701-716) ; le compte est gardé
///     selon « Débiteurs seulement » (chkOnlyDebit : solde négatif), « Hors rompu » (chkRompu : |solde| au-dessus du rompu du greffe) et « Seuil »
///     (txtSeuil : solde sous le seuil) ; un payeur sans compte gardé garde une ligne d'en-tête ; le total des débiteurs (TOTAL_DEB, :779-784).
///     L'état « Expresso_CpteMandataire.rpt », titre « Compte de mandataire arrêté au jj mmmm aaaa », dans la file des éditions.
///   - IMPRIMER LA SÉLECTION (cmdImpSelect_Click :885-1032) : RIG v2 ouvre un tableau Word des payeurs cochés (abrégé, nom, nombre de PC, facturé,
///     encaissé, solde, émoluments HT, débours, et la ligne des totaux) ; la V3 rend ce tableau en fichier texte pour le poste (ResultatGeste.Fichier).
/// NON REPRIS (nommés) : le relevé des comptes PC (chkCptePC, EditerPC :864-883, CLI_ED_CRYSTAL « RelCptePC ») et le relevé des tiers payeurs
/// débiteurs (CmdReleveTpDebiteur :1034-1042, frmRecapPCPyeur) : deux autres fenêtres d'Expresso.
/// TRACE : famille « demande », « a cree » (l'état posé) ; « Imprimer la sélection » n'écrit rien (la trace du fichier rendu).
/// </summary>
internal sealed class EcrivainComptesMandataires : IEcrivainEcran
{
    public string Procedure => "PROC_CPTEMANDATAIRE";
    public string Ecran => "Comptes des mandataires";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Imprimer = "Imprimer", ImprimerSelection = "Imprimer la sélection", Processus = "CPTEMANDATAIRE", NomRpt = "Expresso_CpteMandataire.rpt";
    internal const string ParamLettre = "Avec lettre", ParamDebiteurs = "Débiteurs seulement", ParamRompu = "Hors rompu", ParamSeuil = "Seuil";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (Imprimer or ImprimerSelection))
            return IssueGeste.Refuser($"Geste « {nom} » inconnu des comptes des mandataires : {Imprimer} ou {ImprimerSelection}.");
        if (geste.Demande.Ids.Length == 0)
            return IssueGeste.Refuser(nom == Imprimer ? "Aucun tiers-payeur n'est sélectionné dans la liste." : "Aucun payeur n'est sélectionné dans la liste");
        string? Critere(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        if (LecteurComptesMandataires.LireCriteres(Critere, geste.Maintenant) is not { } c)
            return IssueGeste.Refuser("L'arrêté ou le filtre de clôture ne se lit pas : relisez la liste.");
        var ids = new List<int>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var t in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
            if (CriteresConsultation.Entier(t) is { } n) ids.Add(n);
            else erreurs.Add(IssueGeste.Ligne(t, "Cette ligne ne se lit pas : relisez la liste."));
        var payeurs = await LecteurComptesMandataires.MandatairesAsync(geste.Base, geste.Transaction, c.Arrete, c.Cloture, ids, ct);
        foreach (var n in ids.Where(n => payeurs.All(p => p.Id != n)))
            erreurs.Add(IssueGeste.Ligne(n.ToString(CultureInfo.InvariantCulture), $"Le mandataire d'Id {n} est introuvable"));
        if (payeurs.Count == 0) return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : "Aucun payeur coché n'est un payeur principal.", erreurs);
        return nom == Imprimer ? await ImprimerAsync(geste, payeurs, c.Arrete, c.Cloture, erreurs, ct) : Selection(payeurs, c.Arrete, erreurs);
    }

    private static async Task<IssueGeste> ImprimerAsync(GesteEnCours geste, List<LecteurComptesMandataires.Mandataire> payeurs, DateTime arrete, string? cloture,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        string V(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";
        decimal? seuil = null;
        if (V(ParamSeuil).Length > 0)
        {
            if (CriteresConsultation.Montant(V(ParamSeuil)) is not { } s) return IssueGeste.Refuser(new ChampEnErreur(ParamSeuil, "Le seuil est un montant (deux décimales)."));
            seuil = s;
        }
        var debiteurs = LecteurClientsDivers.Oui(V(ParamDebiteurs));
        var horsRompu = LecteurClientsDivers.Oui(V(ParamRompu));
        var avecLettre = LecteurClientsDivers.Oui(V(ParamLettre)) ? "1" : "0";
        var rompu = await LecteurLettresChequesGroupees.RompuAsync(geste.Base, geste.Transaction, ct) ?? 0m;
        var finExclu = arrete.Date.AddDays(1);
        var filtre = LecteurComptesMandataires.FiltreCloture(cloture, "pc");
        var lignes = new List<object?[]>();
        foreach (var p in payeurs)
        {
            (string Abrege, string Libelle, string Ligne, string Suite, string Ville, string Cp) payeur = ("", "", "", "", "", "");
            await using (var r = await geste.LireAsync("""
                SELECT ISNULL(PYEUR_ABREGE, ''), ISNULL(PYEUR_LIBELLE, ''), ISNULL(PYEUR_LIGNE_ADRESSE, ''), ISNULL(PYEUR_SUITE_ADRESSE, ''),
                       ISNULL(PYEUR_LOCALITE_POSTALE, ''), ISNULL(PYEUR_CODE_POSTAL, '') FROM v2.PAYEUR WHERE PYEUR_ID_PYEUR = @p
                """, ct, new SqlParameter("@p", p.Id)))
                if (await r.ReadAsync(ct)) payeur = (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5));
            var comptes = new List<(string Abrege, string NumPc, string Nom, decimal Ht, decimal Tva, decimal Debours, decimal Encaisse)>();
            await using (var r = await geste.LireAsync($"""
                SELECT DISTINCT pc.PRCLL_NUM_PC, c.Id, c.Nom, c.Abrege,
                       (SELECT ISNULL(SUM(au.ARTUT_PRIX_UHT * au.ARTUT_QUANTITE), 0) FROM v2.ARTICLE_UTILISE AS au INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE
                        WHERE au.ARTUT_ID_CLIEN = c.Id AND f.FACTU_ID_PYEUR = @p AND au.ARTUT_DATE_CREATION < @fin) AS Ht,
                       (SELECT ISNULL(SUM(ISNULL(f.FACTU_MONTANT_TVA, 0)), 0) FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = c.Id AND f.FACTU_ID_PYEUR = @p AND f.FACTU_DATE_CREATION < @fin) AS Tva,
                       (SELECT ISNULL(SUM(au.ARTUT_MONTANT_INPI + au.ARTUT_MONTANT_BODACC + au.ARTUT_MONTANT_AUTRE), 0) FROM v2.ARTICLE_UTILISE AS au
                        INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE WHERE au.ARTUT_ID_CLIEN = c.Id AND f.FACTU_ID_PYEUR = @p AND au.ARTUT_DATE_CREATION < @fin) AS Debours,
                       (SELECT ISNULL(SUM(v.VENTI_MONTANT), 0) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = c.Id AND v.VENTI_ID_PYEUR = @p AND v.VENTI_DATE_VENTILATION < @fin) AS Encaisse
                FROM v2.PROCEDURE_COLLECTIVE AS pc INNER JOIN rec.Client AS c ON c.Id = pc.PRCLL_ID_CLIEN
                WHERE c.Statut <> 'S' AND c.EstComptePc = 1{filtre}
                  AND (EXISTS (SELECT 1 FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = c.Id AND f.FACTU_ID_PYEUR = @p AND f.FACTU_DATE_CREATION < @fin)
                       OR EXISTS (SELECT 1 FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = c.Id AND v.VENTI_ID_PYEUR = @p AND v.VENTI_DATE_VENTILATION < @fin))
                ORDER BY pc.PRCLL_NUM_PC
                """, ct, new SqlParameter("@p", p.Id), new SqlParameter("@fin", finExclu)))
                while (await r.ReadAsync(ct))
                    comptes.Add((FormeLigne.Texte(r, "Abrege"), FormeLigne.Texte(r, "PRCLL_NUM_PC"), FormeLigne.Texte(r, "Nom"), CriteresConsultation.Decimal(r, "Ht") ?? 0m,
                        CriteresConsultation.Decimal(r, "Tva") ?? 0m, CriteresConsultation.Decimal(r, "Debours") ?? 0m, CriteresConsultation.Decimal(r, "Encaisse") ?? 0m));
            var gardes = 0;
            decimal totalDebiteur = 0m;
            var premiere = lignes.Count;
            foreach (var x in comptes)
            {
                var solde = x.Encaisse - x.Ht - x.Tva - x.Debours;
                if (debiteurs && solde >= 0m) continue;
                if (horsRompu && Math.Abs(solde) <= rompu) continue;
                if (seuil is { } s && !(s > solde)) continue;
                lignes.Add([avecLettre, "", arrete.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), payeur.Abrege, payeur.Libelle, payeur.Ligne, payeur.Suite,
                    payeur.Ville, payeur.Cp, x.Abrege, x.NumPc, x.Nom, x.Ht, x.Tva, x.Debours, x.Ht + x.Tva + x.Debours, x.Encaisse, 0m]);
                gardes++;
                if (-x.Encaisse + x.Ht + x.Tva + x.Debours > 0m) totalDebiteur += -x.Encaisse + x.Ht + x.Tva + x.Debours;
            }
            if (gardes == 0)
                lignes.Add([avecLettre, "", arrete.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), payeur.Abrege, payeur.Libelle, payeur.Ligne, payeur.Suite,
                    payeur.Ville, payeur.Cp, "", "", "", 0m, 0m, 0m, 0m, 0m, 0m]);
            else
                for (var i = premiere; i < lignes.Count; i++) lignes[i][^1] = Math.Max(totalDebiteur, 0m);
        }
        var colonnes = new[] { "AVEC_LETTRE", "DATE_DEBUT", "DATE_FIN", "PAYEUR_ABREGE", "PAYEUR_LIBELLE", "PAYEUR_LIGNE_ADRESSE", "PAYEUR_SUITE_ADRESSE",
                               "PAYEUR_LOCALITE_POSTALE", "PAYEUR_CODE_POSTAL", "COMPTE_PC", "NUM_PC", "NOM_CLIENT", "HT_PC", "TVA_PC", "DEBOURS_PC", "FACTURE_PC",
                               "ENCAISSE_PC", "TOTAL_DEB" };
        var titre = $"Compte de mandataire arrêté au {arrete.ToString("dd MMMM yyyy", Francais)}";
        var requete = TableEtat.Requete(colonnes, lignes);
        var tri = requete.Replace(" ORDER BY t.ID", " ORDER BY t.PAYEUR_ABREGE, t.COMPTE_PC, t.ID", StringComparison.Ordinal);
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, titre, NomRpt, tri, lignes.Count,
            payeurs.Sum(p => p.Solde)), "", ct);
        return new IssueGeste.Fait($"{titre} : {payeurs.Count} payeur{(payeurs.Count > 1 ? "s" : "")}, {lignes.Count} ligne{(lignes.Count > 1 ? "s" : "")}, placé dans la file des éditions." +
                                   (erreurs.Count > 0 ? $" {erreurs.Count} ligne{(erreurs.Count > 1 ? "s" : "")} en rouge." : ""),
            [new TraceGeste("demande", $"l'édition « {titre} »", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = NomRpt, Payeurs = payeurs.Select(p => p.Abrege).ToArray(), Lignes = lignes.Count, File = "file des éditions" })],
            [.. payeurs.Select(p => p.Id.ToString(CultureInfo.InvariantCulture))]) { Editions = [edition], Erreurs = [.. erreurs] };
    }

    /// <summary>« Imprimer la sélection » : le tableau de cmdImpSelect_Click (:905-1009), en texte séparé par des tabulations, avec ses totaux.</summary>
    private static IssueGeste Selection(List<LecteurComptesMandataires.Mandataire> payeurs, DateTime arrete, List<ChampEnErreur> erreurs)
    {
        static string M(decimal x) => x.ToString("N2", Francais);
        var n = payeurs.Count;
        var lignes = new List<string>
        {
            $"DETAIL {(n > 1 ? $"DES {n} PAYEURS SELECTIONNES" : " DU PAYEUR SELECTIONNE")} AU {arrete:dd/MM/yyyy}",
            string.Join('\t', "Abrégé", "Nom", "Nb PC", "Fact.", "Enc.", "Solde", "Emol. HT", "Débours"),
        };
        lignes.AddRange(payeurs.Select(p => string.Join('\t', p.Abrege, p.Libelle, p.ComptesPc.ToString(CultureInfo.InvariantCulture), M(p.Facture), M(p.Encaisse),
            M(p.Solde), M(p.EmolumentsHt), M(p.Debours))));
        lignes.Add(string.Join('\t', "Totaux", "", payeurs.Sum(p => p.ComptesPc).ToString(CultureInfo.InvariantCulture), M(payeurs.Sum(p => p.Facture)),
            M(payeurs.Sum(p => p.Encaisse)), M(payeurs.Sum(p => p.Solde)), M(payeurs.Sum(p => p.EmolumentsHt)), M(payeurs.Sum(p => p.Debours))));
        var nom = $"Comptes des mandataires au {arrete:yyyy-MM-dd}.txt";
        return new IssueGeste.Fait($"Le détail {(n > 1 ? $"des {n} payeurs sélectionnés" : "du payeur sélectionné")} au {arrete:dd/MM/yyyy} est prêt : {nom}.",
            [new TraceGeste("demande", "le détail des payeurs sélectionnés", nom, "a cree", null, new { Payeurs = payeurs.Select(p => p.Abrege).ToArray() })],
            [.. payeurs.Select(p => p.Id.ToString(CultureInfo.InvariantCulture))])
        { Fichier = new FichierGeste(nom, string.Join("\r\n", lignes) + "\r\n"), Erreurs = [.. erreurs] };
    }
}

/// <summary>
/// « Centralisation des avocats » (PROC_CENTRAVOC) : FrmCentralisationCOmpteAvocat.frm.
/// LE PARAMÉTRAGE D'ABORD (Form_Activate :905-993), sinon la fenêtre ne s'ouvre pas : GRPAR_CENTRALISATION (« Votre paramètrage indique que les
///   comptes avocats ne sont pas centralisés. Cette fonction est donc inaccessible. »), GRPAR_CENTRALISATION_COMPTE (« Vous n'avez pas spécifié de
///   compte de centralisation avocat... ») et son client (« Le client de centralisation avocat de compte X est introuvable... »).
/// LES SAISIES, chacune sur son champ : « Période » (un mois) lisible ; « Avocat » vide (« * TOUS * ») ou l'abrégé d'un client du groupe AV hors
///   compte central (cboAvocat, :973-984) ; « Du » et « Au » lisibles (la semaine dernière, du lundi au dimanche, par défaut : :964-965).
/// VALIDER LA PÉRIODE (cmdValPer_Click :764-857) : « Avocat » vide (le bouton est grisé pour un avocat, cboAvocat_Click :291-298) ; le droit
///   EXPCOMPTA (« Seul un utilisateur ayant les droit comptable peut effectuer cette opération. ») ; le mois terminé (« La période sélectionnée n'est
///   pas encore terminée. ») ; pas déjà validé (« La période sélectionnée est déjà validée... ») ; le mois précédent validé (« La période précédente
///   n'est pas validée. »), puis le solde : le dernier solde du compte central jusqu'au 1er du mois (m_calcul_solde :322-335), les provisions du
///   compte central du mois, les factures du mois des avocats (groupe AV), les encaissements du mois des avocats hors compte central -- au mot
///   près de RIG v2, ses bornes comprises (« &gt; » le 1er à minuit, « &lt; » le dernier jour à 23:59:59) et sa règle : sans facture, solde - provisions ;
///   sinon provisions - factures + solde (:822-828) -- ; il s'écrit dans CLIENT_SOLDE au 1er du mois suivant, au client central, par l'utilisateur.
/// IMPRIMER (cmdImprimer_Click :387-435, m_Remplir_Crystal :437-598) : les articles des factures du mois des avocats (de l'avocat choisi), le
///   solde précédent, les provisions du compte central du mois, et les encaissements des avocats du « Du » au « Au » (RIG v2 y prend les dates de la
///   période, :535-538) ; « Expresso_CentralisationAvocat.rpt » (« Compte de centralisation des avocats (mars 2026) ») ou, « Détail par avocat »
///   coché, « Expresso_CentralisationAvocatDetail.rpt » (« Sous compte avocat (mars 2026) »), dans la file des éditions. Sans facture : « Aucun
///   mouvement n'a été trouvé sur la période. Impression annulée. » Un mois précédent non validé : l'avertissement de RIG v2 dans le message.
/// VISUALISER LA PÉRIODE (cmdVisuPeriode_Click :863-903, m_Remplir_Crystal_periode :600-762) : les factures du « Du » au « Au », le solde au début de
///   la période (m_calcul_solde_periode :337-377), le titre « (du jj/mm/aaaa au jj/mm/aaaa) ».
/// TRACE : famille « client », « a cree » (le solde validé) ; « demande », « a cree » (l'état posé).
/// </summary>
internal sealed class EcrivainCentralisationAvocats : IEcrivainEcran
{
    public string Procedure => "PROC_CENTRAVOC";
    public string Ecran => "Centralisation des avocats";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Valider = "Valider la période", Imprimer = "Imprimer", Visualiser = "Visualiser la période", Processus = "CENTRAVOC";
    internal const string ParamPeriode = "Période", ParamAvocat = "Avocat", ParamDu = "Du", ParamAu = "Au", ParamDetail = "Détail par avocat";
    internal const string NomRpt = "Expresso_CentralisationAvocat.rpt", NomRptDetail = "Expresso_CentralisationAvocatDetail.rpt";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (Valider or Imprimer or Visualiser))
            return IssueGeste.Refuser($"Geste « {nom} » inconnu de la centralisation des avocats : {Valider}, {Imprimer} ou {Visualiser}.");
        var p = await LecteurCentralisationAvocats.ParametrageAsync(geste.Base, geste.Transaction, ct);
        if (!p.Active)
            return IssueGeste.Refuser("Votre paramètrage indique que les comptes avocats ne sont pas centralisés. Cette fonction est donc inaccessible.");
        if (p.Compte.Length == 0)
            return IssueGeste.Refuser("Vous n'avez pas spécifié de compte de centralisation avocat. Cette fonction est donc inaccessible.");
        if (p.IdClient is not { } central)
            return IssueGeste.Refuser($"Le client de centralisation avocat de compte {p.Compte} est introuvable. Cette fonction est donc inaccessible.");

        string V(string libelle) => geste.Demande.Valeurs.GetValueOrDefault(libelle)?.Trim() ?? "";
        var erreurs = new List<ChampEnErreur>();
        var mois = LecteurCentralisationAvocats.Mois(V(ParamPeriode), p, geste.Maintenant);
        if (mois is null) erreurs.Add(new ChampEnErreur(ParamPeriode, "La période est un mois : mm/aaaa."));
        var avocat = V(ParamAvocat) is var a && (a.Length == 0 || a == "* TOUS *") ? null : V(ParamAvocat);
        if (avocat is not null)
        {
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM rec.Client WHERE Abrege = @a AND Groupe = 'AV' AND NumeroCompte <> @c", ct,
                new SqlParameter("@a", avocat), new SqlParameter("@c", p.Compte));
            if (!await r.ReadAsync(ct) || r.GetInt32(0) == 0)
                erreurs.Add(new ChampEnErreur(ParamAvocat, $"« {avocat} » n'est pas un avocat (client du groupe AV hors compte central) : videz le champ pour tous."));
        }
        // La semaine dernière, du lundi au dimanche (Form_Activate :964-965).
        var lundi = geste.Maintenant.Date.AddDays(-(((int)geste.Maintenant.DayOfWeek + 6) % 7) - 7);
        DateTime du = lundi, au = lundi.AddDays(6);
        if (V(ParamDu).Length > 0) { if (CriteresConsultation.Date(V(ParamDu)) is { } d) du = d.Date; else erreurs.Add(new ChampEnErreur(ParamDu, "La date de début ne se lit pas (jj/mm/aaaa).")); }
        if (V(ParamAu).Length > 0) { if (CriteresConsultation.Date(V(ParamAu)) is { } d) au = d.Date; else erreurs.Add(new ChampEnErreur(ParamAu, "La date de fin ne se lit pas (jj/mm/aaaa).")); }
        if (nom == Valider && avocat is not null && erreurs.All(e => e.Champ != ParamAvocat))
            erreurs.Add(new ChampEnErreur(ParamAvocat, "La validation porte sur tous les avocats : videz « Avocat » (RIG v2 grise « Valider la période » pour un avocat)."));
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs[0].Message, erreurs);

        return nom switch
        {
            Valider => await ValiderAsync(geste, p, central, mois!.Value, ct),
            Imprimer => await ImprimerAsync(geste, p, central, mois!.Value, mois.Value, mois.Value.AddMonths(1), du, au.AddDays(1), avocat, false, ct),
            _ => await ImprimerAsync(geste, p, central, mois!.Value, du, au.AddDays(1), du, au.AddDays(1), avocat, true, ct),
        };
    }

    private static async Task<decimal> SommeAsync(GesteEnCours geste, string sql, CancellationToken ct, params SqlParameter[] parametres)
    {
        await using var r = await geste.LireAsync(sql, ct, parametres);
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture) : 0m;
    }

    /// <summary>m_calcul_solde (:322-335) : le dernier solde du compte central jusqu'au <paramref name="premier"/>, sinon 0.</summary>
    private static Task<decimal> SoldeAsync(GesteEnCours geste, int central, DateTime premier, CancellationToken ct)
        => SommeAsync(geste, "SELECT TOP (1) CLISO_MONTANT FROM v2.CLIENT_SOLDE WHERE CLISO_ID_CLIEN = @c AND CLISO_DATE_SOLDE <= @d ORDER BY CLISO_DATE_SOLDE DESC", ct,
            new SqlParameter("@c", central), new SqlParameter("@d", premier));

    private static async Task<IssueGeste> ValiderAsync(GesteEnCours geste, LecteurCentralisationAvocats.Parametrage p, int central, DateTime mois, CancellationToken ct)
    {
        if (!await EditionsEtatsV2.ProcessusAutoriseAsync(geste, "EXPCOMPTA", ct))
            return IssueGeste.Refuser("Seul un utilisateur ayant les droit comptable peut effectuer cette opération. Si la validation de cette période est nécessaire, " +
                                      "demandez à votre comptable d'effectuer l'opération.");
        var dernierJour = mois.AddMonths(1).AddDays(-1);
        if (dernierJour > geste.Maintenant.Date)
            return IssueGeste.Refuser(new ChampEnErreur(ParamPeriode, "La période sélectionnée n'est pas encore terminée. Veuillez attendre le début du mois prochain pour valider cette période."));
        if (await LecteurCentralisationAvocats.PeriodeValideeAsync(geste.Base, geste.Transaction, central, mois.AddMonths(1), ct))
            return IssueGeste.Refuser(new ChampEnErreur(ParamPeriode, "La période sélectionnée est déjà validée. Il est impossible de valider deux fois la même période."));
        if (!await LecteurCentralisationAvocats.PeriodeValideeAsync(geste.Base, geste.Transaction, central, mois, ct))
            return IssueGeste.Refuser(new ChampEnErreur(ParamPeriode, "La période précédente n'est pas validée. Veuillez valider la période précédente avant de valider celle-ci."));

        // cmdValPer_Click (:796-841), au mot près : « > » le 1er à minuit, « < » le dernier jour à 23:59:59.
        var apres = new SqlParameter("@apres", mois);
        var avant = new SqlParameter("@avant", dernierJour.AddHours(23).AddMinutes(59).AddSeconds(59));
        var solde = await SoldeAsync(geste, central, mois, ct);
        var provisions = await SommeAsync(geste, """
            SELECT ISNULL(SUM(v.VENTI_MONTANT), 0) FROM v2.VENTILATION AS v INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
            WHERE c.NumeroCompte = @compte AND v.VENTI_DATE_VENTILATION > @apres AND v.VENTI_DATE_VENTILATION < @avant
            """, ct, new SqlParameter("@compte", p.Compte), apres, avant);
        decimal? factures;
        await using (var r = await geste.LireAsync("""
            SELECT SUM(f.FACTU_MONTANT_TTC) FROM rec.Client AS c INNER JOIN v2.FACTURE AS f ON f.FACTU_ID_CLIEN = c.Id
            WHERE c.Groupe = 'AV' AND f.FACTU_DATE_CREATION > @apres AND f.FACTU_DATE_CREATION < @avant
            """, ct, new SqlParameter("@apres", mois), new SqlParameter("@avant", avant.Value)))
            factures = await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToDecimal(r.GetValue(0), CultureInfo.InvariantCulture) : null;
        var montant = factures is null ? solde - provisions : provisions - factures.Value + solde;
        montant += await SommeAsync(geste, """
            SELECT ISNULL(SUM(v.VENTI_MONTANT), 0) FROM rec.Client AS c INNER JOIN v2.VENTILATION AS v ON v.VENTI_ID_CLIEN = c.Id
            WHERE c.Groupe = 'AV' AND v.VENTI_DATE_VENTILATION > @apres AND v.VENTI_DATE_VENTILATION < @avant AND c.NumeroCompte <> @compte
            """, ct, new SqlParameter("@apres", mois), new SqlParameter("@avant", avant.Value), new SqlParameter("@compte", p.Compte));
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var id = await geste.InsererAsync("v2.CLIENT_SOLDE", "CLISO_ID_CLISO", new Dictionary<string, object?>
        {
            ["CLISO_DATE_SOLDE"] = mois.AddMonths(1), ["CLISO_MONTANT"] = montant, ["CLISO_ID_CLIEN"] = central, ["CLISO_ID_UTLST"] = utilisateur,
        }, ct);
        var libelle = mois.ToString("MMMM yyyy", Francais);
        return IssueGeste.Ecrit($"Le mois de {libelle} est validé : solde du compte central {p.Compte} au {mois.AddMonths(1):dd/MM/yyyy} = {CriteresConsultation.Euros(montant)}.",
            [], new TraceGeste("client", $"le solde du compte central {p.Compte} ({libelle})", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Compte = p.Compte, Date = mois.AddMonths(1), Montant = montant, SoldePrecedent = solde, Provisions = provisions, Factures = factures }));
    }

    private static async Task<IssueGeste> ImprimerAsync(GesteEnCours geste, LecteurCentralisationAvocats.Parametrage p, int central, DateTime mois,
        DateTime du, DateTime auExclu, DateTime encDu, DateTime encAuExclu, string? avocat, bool periode, CancellationToken ct)
    {
        var detail = LecteurClientsDivers.Oui(geste.Demande.Valeurs.GetValueOrDefault(ParamDetail));
        // Le solde du début : m_calcul_solde (le mois) ou m_calcul_solde_periode (:337-377 : le solde du 1er, moins les factures et plus les
        // encaissements du compte central entre le 1er du mois et le début de la période).
        var debut = periode ? new DateTime(du.Year, du.Month, 1) : mois;
        var solde = await SoldeAsync(geste, central, debut, ct);
        if (periode)
        {
            solde -= await SommeAsync(geste, """
                SELECT ISNULL(SUM(f.FACTU_MONTANT_TTC), 0) FROM rec.Client AS c INNER JOIN v2.FACTURE AS f ON f.FACTU_ID_CLIEN = c.Id
                WHERE c.Groupe = 'AV' AND f.FACTU_DATE_CREATION >= @d AND f.FACTU_DATE_CREATION < @du
                """, ct, new SqlParameter("@d", debut), new SqlParameter("@du", du));
            solde += await SommeAsync(geste, """
                SELECT ISNULL(SUM(v.VENTI_MONTANT), 0) FROM v2.VENTILATION AS v INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
                WHERE c.NumeroCompte = @compte AND v.VENTI_DATE_VENTILATION > @d AND v.VENTI_DATE_VENTILATION < @du
                """, ct, new SqlParameter("@compte", p.Compte), new SqlParameter("@d", debut), new SqlParameter("@du", du));
        }
        var provisions = await SommeAsync(geste, """
            SELECT ISNULL(SUM(v.VENTI_MONTANT), 0) FROM v2.VENTILATION AS v INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN
            WHERE c.NumeroCompte = @compte AND v.VENTI_DATE_VENTILATION >= @du AND v.VENTI_DATE_VENTILATION < @au
            """, ct, new SqlParameter("@compte", p.Compte), new SqlParameter("@du", du), new SqlParameter("@au", auExclu));
        var filtre = avocat is null ? "" : " AND c.Abrege = @avocat";
        SqlParameter[] Par(DateTime d1, DateTime d2, bool compte) => [new SqlParameter("@du", d1), new SqlParameter("@au", d2),
            .. (compte ? new[] { new SqlParameter("@compte", p.Compte) } : []), .. (avocat is null ? [] : new[] { new SqlParameter("@avocat", avocat) })];
        var lignes = new List<object?[]>();
        var numeroEnCours = "";
        await using (var r = await geste.LireAsync($"""
            SELECT f.FACTU_DATE_CREATION, f.FACTU_NUMERO_FACTURE, f.FACTU_MONTANT_TTC, f.FACTU_MONTANT_TVA, c.Abrege, c.Nom, c.Prenom, c.Civilite, c.NumeroCompte,
                   au.ARTUT_LIBELLE, au.ARTUT_COMMENTAIRE, au.ARTUT_PRIX_UHT, au.ARTUT_QUANTITE, au.ARTUT_MONTANT_INPI, au.ARTUT_MONTANT_BODACC, au.ARTUT_MONTANT_AUTRE
            FROM v2.ARTICLE_UTILISE AS au INNER JOIN rec.Client AS c ON c.Id = au.ARTUT_ID_CLIEN
            INNER JOIN v2.FACTURE AS f ON f.FACTU_NUMERO_FACTURE = au.ARTUT_NUMERO_FACTURE
            WHERE c.Groupe = 'AV' AND f.FACTU_DATE_CREATION >= @du AND f.FACTU_DATE_CREATION < @au{filtre}
            ORDER BY c.Abrege, f.FACTU_NUMERO_FACTURE
            """, ct, Par(du, auExclu, false)))
            while (await r.ReadAsync(ct))
            {
                string T(string c) => FormeLigne.Texte(r, c);
                decimal D(string c) => CriteresConsultation.Decimal(r, c) ?? 0m;
                var numero = T("FACTU_NUMERO_FACTURE");
                var premiere = numero != numeroEnCours;
                var commentaire = T("ARTUT_COMMENTAIRE");
                lignes.Add([solde, provisions, T("Abrege"), $"{T("Civilite")} {T("Prenom")} {T("Nom")}", $"{T("ARTUT_LIBELLE")} - {(commentaire.Length > 255 ? commentaire[..255] : commentaire)}",
                    numero, D("ARTUT_PRIX_UHT") * D("ARTUT_QUANTITE"), premiere ? D("FACTU_MONTANT_TVA") : 0m, D("ARTUT_MONTANT_INPI"), D("ARTUT_MONTANT_BODACC"),
                    D("ARTUT_MONTANT_AUTRE"), premiere ? D("FACTU_MONTANT_TTC") : 0m, T("NumeroCompte"), FormeLigne.DateDe(r, "FACTU_DATE_CREATION"), T("Nom"), 0m]);
                numeroEnCours = numero;
            }
        if (lignes.Count == 0)
            return IssueGeste.Refuser(periode ? "Aucun mouvement n'a été trouvé sur la période choisie. Impression annulée."
                                              : "Aucun mouvement n'a été trouvé sur la période. Impression annulée.");
        await using (var r = await geste.LireAsync($"""
            SELECT c.Abrege, c.Nom, c.Prenom, c.Civilite, c.NumeroCompte, e.ENCMT_MODE_PAIEMENT, e.ENCMT_NUMERO_TITRE, v.VENTI_DATE_VENTILATION, v.VENTI_MONTANT
            FROM v2.VENTILATION AS v INNER JOIN rec.Client AS c ON c.Id = v.VENTI_ID_CLIEN INNER JOIN v2.ENCAISSEMENT AS e ON v.VENTI_ID_ENCMT = e.ENCMT_ID_ENCMT
            WHERE c.Groupe = 'AV' AND c.NumeroCompte <> @compte AND v.VENTI_DATE_VENTILATION >= @du AND v.VENTI_DATE_VENTILATION < @au{filtre}
            ORDER BY v.VENTI_ID_VENTI
            """, ct, Par(encDu, encAuExclu, true)))
            while (await r.ReadAsync(ct))
            {
                string T(string c) => FormeLigne.Texte(r, c);
                var titre = T("ENCMT_NUMERO_TITRE");
                lignes.Add([solde, provisions, T("Abrege"), $"{T("Civilite")} {T("Prenom")} {T("Nom")}", $"Encaissement {T("ENCMT_MODE_PAIEMENT")}{(titre.Length > 0 ? $" n°{titre}" : "")}",
                    "", 0m, 0m, 0m, 0m, 0m, 0m, T("NumeroCompte"), FormeLigne.DateDe(r, "VENTI_DATE_VENTILATION"), T("Nom"), CriteresConsultation.Decimal(r, "VENTI_MONTANT") ?? 0m]);
            }
        var colonnes = new[] { "SOLDEPREC", "PROVISION", "CLIENT", "NOM_CLIENT", "LIBELLE", "NUM_FACT", "FRAIS_GREFFE", "TVA", "INPI", "BODACC", "DEBOURS", "TOTAL_TTC",
                               "COMPTE_CLIENT", "DATE", "NOM_AVOCAT", "CREDIT" };
        var requete = TableEtat.Requete(colonnes, lignes);
        if (periode) requete = requete.Replace(" ORDER BY t.ID", " ORDER BY t.CLIENT, t.NUM_FACT, t.ID", StringComparison.Ordinal);
        var quand = periode ? $"du {du:dd/MM/yyyy} au {auExclu.AddDays(-1):dd/MM/yyyy}" : mois.ToString("MMMM yyyy", Francais);
        var titreEtat = detail ? $"Sous compte avocat ({quand})" : $"Compte de centralisation des avocats ({quand})";
        var nomRpt = detail ? NomRptDetail : NomRpt;
        var total = lignes.Sum(l => (decimal)l[11]!);
        var (id, edition) = await EncaissementsExpresso.PoserEditionAsync(geste, new EditionsEtatsV2.Etat(Processus, titreEtat, nomRpt, requete, lignes.Count, total), "", ct);
        // cmdImprimer_Click (:395-400) : le mois précédent non validé, l'avertissement de RIG v2 (l'édition part quand même).
        var avertissement = !periode && !await LecteurCentralisationAvocats.PeriodeValideeAsync(geste.Base, geste.Transaction, central, mois, ct)
            ? " La période précédente n'est pas validée. Le solde de début de période sera le dernier solde connu. Le solde en fin de période sera donc faussé." : "";
        return new IssueGeste.Fait($"{titreEtat} : {lignes.Count} ligne{(lignes.Count > 1 ? "s" : "")}, placé dans la file des éditions.{avertissement}",
            [new TraceGeste("demande", $"l'édition « {titreEtat} »", id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Etat = nomRpt, Lignes = lignes.Count, Avocat = avocat ?? "* TOUS *", File = "file des éditions" })], [])
        { Editions = [edition], Avertissement = avertissement.Length > 0 };
    }
}

/// <summary>
/// « Statistiques des clients divers » (PROC_CLIDIVSTATS) : les onglets « Stats globales » et « Stats de création » de frmGestClienDivers.frm
/// et l'« Export excel » de sa liste. Lecteur : LecteurStatistiquesClientsDivers (LecteurClientsExpresso.cs), dont l'Id de chaque ligne dit ce
/// qu'elle désigne (C- un client de la recherche, D- un groupe de doublons, I- un inutilisé, S- un client sans mouvement, U- un créateur).
/// Chaque geste écrit ses lignes bonnes dans la transaction du geste et rend chaque ligne refusée en rouge (IssueGeste.Fait.Erreurs), comme
/// la décision du lot 2 ; sans ligne bonne, il refuse.
///   - « Informations générales » (cmdStats_Click :2527-2547, bouton « Raffraichir », sans ligne cochée) : le nombre de clients divers et
///     intéressés (TYPE D ou I), dont actifs (statut autre que S), et le dernier identifiant de client en base. Rien n'est écrit.
///   - « Export excel » (cmdExporter_Click :1504-1578) : le classeur des clients cochés, aux 11 colonnes de RIG v2 (Abrégé, Civilité, Prénom,
///     Nom, Adresse, CP, Ville, Utilisateur, Date création -- la date de dernière modification, SubItems(12) --, Boite interne, eMail), par nom
///     puis abrégé. RIG v2 l'ouvre sans titre, ses titres en ligne 1 ; la V3 rend au poste le classeur commun des exports (ClasseurExcel : titre
///     en A1, titres en ligne 3). L'adresse : la ligne, la suite, le code postal et la ville du lien CLIENT_ADRESSE, séparés par « / »
///     (RigAdresse.RetournerAdresse de RIG v2 met en forme ADRESSE_BASE). Rien n'est écrit en base.
///   - « Fusionner » (cmdFusionStats_Click :1701-1786) : chaque groupe de doublons coché garde son client le plus ANCIEN (le plus petit
///     identifiant) ; pour chaque client du groupe, un lien d'adresse en double (même adresse de base) laisse le seul plus récent (:1729-1738,
///     clients divers seulement) ; puis chaque autre client est fusionné sur le gardé (EcrivainClientsDivers.FusionClientDiversAsync :
///     FusionClientDivers :3794-3889). Un groupe dont un client a disparu ou changé de type est refusé en rouge (« Incohérence dans le nombre
///     de duplications trouvées », :1777-1784) : RIG v2 arrête tout ; la V3 fusionne les autres groupes.
///   - « Supprimer » (cmdFusionStats_Click :1788-1836, SupprimerClientDivers :3890-3905) : les clients inutilisés cochés, leurs liens
///     d'adresse puis le client. La V3 recontrôle, sous verrou, qu'aucune ligne ne le cite (les tables de la recherche) : sinon, en rouge.
///   - « Mettre en sommeil » (:1838-1876) : CLIEN_STATUT = 'S' pour chaque client sans mouvement coché.
/// Les questions de RIG v2 avant « Fusionner », « Supprimer » et « Mettre en sommeil » sont les Confirmations du descripteur.
/// TRACE : famille « client » ; « a supprime » (fusion, suppression), « a modifie » (mise en sommeil), « a ouvert » (export, informations).
/// </summary>
internal sealed class EcrivainStatistiquesClientsDivers : IEcrivainEcran
{
    public string Procedure => "PROC_CLIDIVSTATS";
    public string Ecran => "Statistiques des clients divers";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Agir];

    internal const string Informations = "Informations générales", Exporter = "Export excel", Fusionner = "Fusionner", Supprimer = "Supprimer",
                          Sommeil = "Mettre en sommeil";
    internal const string AucunCoche = "Aucun client n'est selectionné dans la liste. L'opération est annulée.";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");
    private static string Nombre(int n) => n.ToString("N0", Francais).Replace('\u202F', ' ').Replace('\u00A0', ' ');

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Type == TypeGeste.Ajouter) return await InformationsAsync(geste, ct);
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser(AucunCoche);
        return geste.Demande.Nom switch
        {
            Exporter => await ExporterAsync(geste, ct),
            Fusionner => await FusionnerAsync(geste, ct),
            Supprimer => await SupprimerAsync(geste, ct),
            Sommeil => await SommeilAsync(geste, ct),
            _ => IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des statistiques des clients divers : « {Exporter} », « {Fusionner} », « {Supprimer} » ou « {Sommeil} »."),
        };
    }

    /// <summary>Les lignes cochées : celles de <paramref name="prefixes"/> donnent leur identifiant, les autres sont refusées (<paramref name="motif"/>).</summary>
    private static (List<(string Ligne, string Cle)> Retenues, List<ChampEnErreur> Erreurs) Trier(GesteEnCours geste, string motif, params string[] prefixes)
    {
        var retenues = new List<(string, string)>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var ligne in geste.Demande.Ids.Distinct(StringComparer.Ordinal))
            if (prefixes.FirstOrDefault(p => ligne.StartsWith(p, StringComparison.Ordinal)) is { } p && ligne[p.Length..] is { Length: > 0 } cle)
                retenues.Add((ligne, cle));
            else erreurs.Add(IssueGeste.Ligne(ligne, motif));
        return (retenues, erreurs);
    }

    /// <summary>Le geste fait sur les lignes bonnes, les autres en rouge ; aucune bonne : refusé.</summary>
    private static IssueGeste Issue(string message, List<TraceGeste> traces, List<string> faites, List<ChampEnErreur> erreurs)
    {
        if (faites.Count == 0)
            return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"Aucune des {erreurs.Count} lignes cochées n'est traitée : chacune est en rouge.", erreurs);
        var rouges = erreurs.Count == 0 ? "" : $" {erreurs.Count} ligne{(erreurs.Count > 1 ? "s" : "")} en rouge, non traitée{(erreurs.Count > 1 ? "s" : "")}.";
        return new IssueGeste.Fait(message + rouges, [.. traces], [.. faites]) { Erreurs = [.. erreurs] };
    }

    private static async Task<IssueGeste> InformationsAsync(GesteEnCours geste, CancellationToken ct)
    {
        int clients = 0, actifs = 0, dernier = 0;
        await using (var r = await geste.LireAsync("""
            SELECT (SELECT COUNT(Id) FROM rec.Client WHERE Type IN ('D', 'I')),
                   (SELECT COUNT(Id) FROM rec.Client WHERE Type IN ('D', 'I') AND Statut <> 'S'),
                   ISNULL((SELECT TOP (1) Id FROM rec.Client ORDER BY Id DESC), 0)
            """, ct))
            if (await r.ReadAsync(ct)) (clients, actifs, dernier) = (r.GetInt32(0), r.GetInt32(1), r.GetInt32(2));
        return new IssueGeste.Fait($"Nombre de clients divers : {Nombre(clients)} · dont actifs : {Nombre(actifs)} · Dernier ID en base : {Nombre(dernier)}.",
            [new TraceGeste("client", "les statistiques des clients divers", null, "a ouvert", null, new { Clients = clients, Actifs = actifs, DernierId = dernier })], []);
    }

    private static async Task<IssueGeste> ExporterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (retenues, erreurs) = Trier(geste, "Seul un client s'exporte : cette ligne n'est pas un client divers.",
            LecteurStatistiquesClientsDivers.IdClient, LecteurStatistiquesClientsDivers.IdInutilise, LecteurStatistiquesClientsDivers.IdSansMouvement);
        var parId = new Dictionary<int, string>();
        foreach (var (ligne, cle) in retenues)
            if (CriteresConsultation.Entier(cle) is { } id) parId.TryAdd(id, ligne);
            else erreurs.Add(IssueGeste.Ligne(ligne, "Cette ligne ne désigne aucun client : relancez la recherche."));
        var lignes = new List<object?[]>();
        var exportees = new List<string>();
        if (parId.Count > 0)
        {
            // Des entiers relus ci-dessus : la liste IN ne porte aucun texte saisi.
            await using var r = await geste.LireAsync($"""
                SELECT c.Id, c.Abrege, c.Civilite, c.Prenom, c.Nom, ad.LigneAdresse, ad.SuiteAdresse, ISNULL(b.CodePostal, ad.CodePostal) AS CodePostal,
                       ISNULL(b.Localite, ad.Localite) AS Localite, b.TypeSpecial, b.ValeurSpecial, u.Civilite AS CiviliteAgent, u.Nom AS NomAgent,
                       c.DateDerniereModification, c.Email
                FROM rec.Client AS c
                OUTER APPLY (SELECT TOP (1) a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite, a.IdAdresse FROM rec.ClientAdresse AS a
                             WHERE a.IdClient = c.Id ORDER BY a.ParDefaut DESC, a.Id) AS ad
                LEFT JOIN rec.Adresse AS b ON b.Id = ad.IdAdresse
                LEFT JOIN soc.Compte AS u ON u.Id = c.IdCompteRattachement
                WHERE c.Id IN ({string.Join(", ", parId.Keys)}) AND c.Type IN ('D', 'I')
                ORDER BY c.Nom, c.Abrege, c.Id
                """, ct);
            while (await r.ReadAsync(ct))
            {
                string T(string col) => FormeLigne.Texte(r, col);
                var ville = $"{T("CodePostal")} {T("Localite")}".Trim();
                var adresse = string.Join(" / ", new[] { T("LigneAdresse"), T("SuiteAdresse"), ville }.Where(x => x.Length > 0));
                // RenvoieTexteToque (ModGeneral.bas) : le type de la boîte spéciale et son numéro.
                var boite = T("TypeSpecial") switch { "B" => "Boîte Greffe", "C" => "Case", "T" => "Toque", "O" => "Boîte Ordre", _ => "" };
                if (T("TypeSpecial").Length > 0 && T("ValeurSpecial").Length > 0) boite += " n° " + T("ValeurSpecial");
                lignes.Add([T("Abrege"), T("Civilite"), T("Prenom"), T("Nom"), adresse, T("CodePostal"), T("Localite"),
                    $"{T("CiviliteAgent")} {T("NomAgent")}".Trim(), FormeLigne.DateDe(r, "DateDerniereModification"), boite, T("Email")]);
                exportees.Add(parId[r.GetInt32(0)]);
            }
        }
        foreach (var (id, ligne) in parId.Where(x => !exportees.Contains(x.Value)))
            erreurs.Add(IssueGeste.Ligne(ligne, "Ce client divers n'est plus dans la base du greffe : relancez la recherche."));
        if (exportees.Count == 0) return Issue("", [], exportees, erreurs);
        const string nom = "Clients divers";
        const string fichier = "Clients-divers.xlsx";
        var classeur = ClasseurExcel.Ecrire(nom, ["Abrégé", "Civilité", "Prénom", "Nom", "Adresse", "CP", "Ville", "Utilisateur", "Date création",
            "Boite interne", "eMail"], lignes);
        var issue = Issue($"« {nom} » : {exportees.Count} client{(exportees.Count > 1 ? "s" : "")}, classeur enregistré sur le poste ({fichier}).",
            [new TraceGeste("client", $"l'export « {nom} »", null, "a ouvert", null, new { Clients = exportees.Count, Fichier = fichier })], exportees, erreurs);
        return issue is IssueGeste.Fait fait ? fait with { Fichier = new FichierGeste(fichier, Convert.ToBase64String(classeur)) { EnBase64 = true } } : issue;
    }

    private static async Task<IssueGeste> FusionnerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (retenues, erreurs) = Trier(geste, "Seul un groupe de la liste « Doublons » se fusionne.", LecteurStatistiquesClientsDivers.IdDoublon);
        var traces = new List<TraceGeste>();
        var faites = new List<string>();
        var supprimes = 0;
        foreach (var (ligne, cle) in retenues)
        {
            // Un client cité deux fois (deux liens vers la même adresse de base, compté deux fois par le GROUP BY comme dans RIG v2) : une fois.
            var lus = cle.Split('+').Select(CriteresConsultation.Entier).ToArray();
            var ids = lus.OfType<int>().Distinct().ToArray();
            if (lus.Length < 2 || ids.Length != lus.Distinct().Count())
            {
                erreurs.Add(IssueGeste.Ligne(ligne, "Cette ligne ne désigne aucun groupe de doublons : relancez la recherche."));
                continue;
            }
            var clients = new Dictionary<int, (string Abrege, string Nom, string Type)>();
            await using (var r = await geste.LireAsync($"""
                SELECT Id, ISNULL(Abrege, ''), LTRIM(RTRIM(CONCAT(Civilite, ' ', Nom, ' ', Prenom))), Type FROM rec.Client WITH (UPDLOCK)
                WHERE Id IN ({string.Join(", ", ids)}) AND Type IN ('D', 'I')
                """, ct))
                while (await r.ReadAsync(ct)) clients[r.GetInt32(0)] = (r.GetString(1), r.GetString(2), r.GetString(3));
            // :1716 et :1777-1784 : le nombre de clients relus est celui du groupe, sinon la ligne n'est plus juste.
            if (clients.Count != ids.Length)
            {
                erreurs.Add(IssueGeste.Ligne(ligne, "Incohérence dans le nombre de duplications trouvées : un client du groupe n'est plus un client divers. Relancez la recherche."));
                continue;
            }
            var maitre = clients.Keys.Min();
            foreach (var id in clients.Keys.Order())
            {
                // :1729-1738 : un lien d'adresse en double (le même client et la même adresse de base) ne garde que le plus récent.
                if (clients[id].Type == "D")
                {
                    int? garde = null;
                    await using (var r = await geste.LireAsync("""
                        SELECT TOP (1) MAX(Id) FROM rec.ClientAdresse WHERE IdClient = @c GROUP BY IdClient, IdAdresse HAVING COUNT(*) > 1
                        """, ct, new SqlParameter("@c", id)))
                        if (await r.ReadAsync(ct)) garde = r.GetInt32(0);
                    if (garde is { } g)
                        await geste.EcrireAsync("DELETE FROM rec.ClientAdresse WHERE IdClient = @c AND Id <> @g", ct, new SqlParameter("@c", id), new SqlParameter("@g", g));
                }
                if (id == maitre) continue;
                var (reprises, autres) = await EcrivainClientsDivers.FusionClientDiversAsync(geste, maitre, id, ct);
                supprimes++;
                traces.Add(new TraceGeste("client", $"le client divers {clients[id].Abrege}", id.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new { clients[id].Abrege, clients[id].Nom }, new { FusionneDans = clients[maitre].Abrege, IdMaitre = maitre, Reprises = reprises }));
                traces.AddRange(autres);
            }
            faites.Add(ligne);
        }
        return Issue($"La fusion de clients s'est correctement terminée. {supprimes} ligne(s) client ont été supprimée(s).", traces, faites, erreurs);
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (retenues, erreurs) = Trier(geste, "Seul un client de la liste « Inutilisés » se supprime.", LecteurStatistiquesClientsDivers.IdInutilise);
        var inutilise = await LecteurStatistiquesClientsDivers.ClausesInutiliseAsync((t, c) => DemandeClotureeV2.ColonneAsync(geste, t, c, ct));
        var traces = new List<TraceGeste>();
        var faites = new List<string>();
        foreach (var (ligne, cle) in retenues)
        {
            (string Abrege, string Nom)? client = null;
            if (CriteresConsultation.Entier(cle) is { } id)
                await using (var r = await geste.LireAsync($"""
                    SELECT ISNULL(c.Abrege, ''), LTRIM(RTRIM(CONCAT(c.Civilite, ' ', c.Nom, ' ', c.Prenom))) FROM rec.Client AS c WITH (UPDLOCK)
                    WHERE c.Id = @id AND c.Type IN ('D', 'I') {inutilise}
                    """, ct, new SqlParameter("@id", id)))
                    if (await r.ReadAsync(ct)) client = (r.GetString(0), r.GetString(1));
            if (client is not { } cl || CriteresConsultation.Entier(cle) is not { } idClient)
            {
                erreurs.Add(IssueGeste.Ligne(ligne, "Ce client n'est plus inutilisé (une ligne le cite depuis la recherche) ou n'est plus dans la base : il n'est pas supprimé."));
                continue;
            }
            await geste.EcrireAsync("DELETE FROM rec.ClientAdresse WHERE IdClient = @c", ct, new SqlParameter("@c", idClient));
            await geste.EcrireAsync("DELETE FROM rec.Client WHERE Id = @c", ct, new SqlParameter("@c", idClient));
            traces.Add(new TraceGeste("client", $"le client divers {cl.Abrege}", cle, "a supprime", new { cl.Abrege, cl.Nom }, null));
            faites.Add(ligne);
        }
        return Issue($"La suppression de clients s'est correctement terminée. {faites.Count} ligne(s) client ont été supprimée(s).", traces, faites, erreurs);
    }

    private static async Task<IssueGeste> SommeilAsync(GesteEnCours geste, CancellationToken ct)
    {
        var (retenues, erreurs) = Trier(geste, "Seul un client de la liste « Sans mouvement » se met en sommeil.", LecteurStatistiquesClientsDivers.IdSansMouvement);
        var traces = new List<TraceGeste>();
        var faites = new List<string>();
        foreach (var (ligne, cle) in retenues)
        {
            (string Abrege, string Statut)? client = null;
            if (CriteresConsultation.Entier(cle) is { } id)
                await using (var r = await geste.LireAsync("SELECT ISNULL(Abrege, ''), ISNULL(Statut, '') FROM rec.Client WITH (UPDLOCK) WHERE Id = @id AND Type = 'D'", ct,
                                 new SqlParameter("@id", id)))
                    if (await r.ReadAsync(ct)) client = (r.GetString(0), r.GetString(1));
            if (client is not { } cl || CriteresConsultation.Entier(cle) is not { } idClient)
            {
                erreurs.Add(IssueGeste.Ligne(ligne, "Ce client divers n'est plus dans la base du greffe : relancez la recherche."));
                continue;
            }
            await geste.EcrireAsync("UPDATE rec.Client SET Statut = 'S' WHERE Id = @c", ct, new SqlParameter("@c", idClient));
            traces.Add(new TraceGeste("client", $"le client divers {cl.Abrege}", cle, "a modifie", new { Statut = cl.Statut }, new { Statut = "S" }));
            faites.Add(ligne);
        }
        var n = faites.Count;
        return Issue($"La mise en sommeil des clients sélectionnés s'est correctement terminée. {n} client{(n > 1 ? "s ont" : " a")} été mis en sommeil.",
            traces, faites, erreurs);
    }
}
