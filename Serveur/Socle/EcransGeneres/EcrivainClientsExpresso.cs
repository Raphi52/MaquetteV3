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
// et la BOÎTE GREFFE, sections « Toque » et « Boîte greffe » (types T et B, ParDefaut = 0 ; « Supprimer » retire l'adresse).
// NON REPRIS (décisions à prendre, voir EcritureClients.cs) : « Générer les mots de passe » (frmListeClients.frm:709 : un secret, SOC-001 CA08)
// et l'indicateur « client WEB » qui le conditionne. FAIT ensuite : les CONTACTS, section « Contacts » (liste éditable, EcritureClients.cs).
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
