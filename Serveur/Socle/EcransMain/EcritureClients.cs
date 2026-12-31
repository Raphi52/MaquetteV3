using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Clients » (PROC_GCLIENT) et « Fiche client » (PROC_FCLIENT), écrans faits main web/src/ecrans/EcranClients.tsx et
/// EcranFicheClient.tsx : le geste « Valider » de la fiche client de RIG v2, qui CRÉE un client en compte (bouton « Nouveau » de la
/// liste, FORM_GCLIENT.cs:24-28, la fiche ouverte vide) ou MODIFIE celui qu'on a ouvert (menu « Ouvrir » de la liste, OPE_RESULTAT.cs:
/// 183-192). Joué par la route POST RoutesClients.Enregistrer (ModuleClients.cs) dans la transaction et le journal des gestes du socle
/// (EcrivainsEcrans.JouerAsync) : écritures dans rec.Client (la fiche partagée CLIENT, REC-013) et v2.* seulement. Plan « RIG v3 complet,
/// mesuré par le banc du parcours complet », lot 12, 28/11/2026 ; la lecture : LectureClients.cs.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - PROC_FCLIENT.cs : un client neuf est de type « C » (:30-33) ; DoSauveBeforeEtape (:60-96) sauve le client neuf ou changé, met
///     CLIEN_ETAT_EDI à 1 quand le nom ou le statut change sur un compte « C » hors PC et hors groupe « GR » (:64-67), et écrit la
///     demande « Création de client &lt;abrégé&gt; » ou « Modification du client &lt;abrégé&gt; » au code GCLIENT (:71-75), close à la
///     fin du processus (DemandeClotureeV2) ;
///   - OPE_IDENTIFICATION.cs : obligatoires l'abrégé, le nom, le groupe, l'état du compte (Designer :105, :116, :215, :225) et le
///     numéro de compte (« Le numero du compte est obligatoire », DoVerifier :150-152) ; l'état « A » par défaut (:89) ; un abrégé
///     porté par un autre client est refusé (« Veuillez choisir un abrégé différent. », :176-183 ; unique dans la V3, REC-012:168-173) ;
///     le numéro de compte ne se change plus une fois le client créé (:95), l'abrégé non plus une fois transmis à Infogreffe
///     (CLIEN_ETAT_EDI ni vide ni « 1 », :92) ;
///   - RigMetier\Facture\Client.cs, Sauve (:454-570) : le type ne se change jamais (:469-473), le client d'attente (compte 99999999,
///     :22, :205-217) ne se modifie pas (:475-480) ; mode de paiement « CH », civilité « PM », nom « . » quand ils sont vides
///     (:482-484) ; date de dernière modification et utilisateur courant à chaque sauvegarde (:521-523, ici rec.Client.IdCompteRattachement
///     = le compte de l'agent, REC-013 CA02) ;
///   - LE PREMIER SOLDE (lot 54 du plan-0b5d53ce, 12/12/2026) : un client « C » NEUF hors compte PC reçoit un solde à 0 daté du solde le plus
///     récent de v2.CLIENT_SOLDE, tous clients confondus, le premier jour du mois si la table est vide (Client.cs:586-596 ; la VB6 de même,
///     Bin Client Serveur Local\RIG_CliSerL_FactMet\CLIENT.cls:472-485), à son utilisateur V2 (soc.Compte.IdV2 ; un agent sans identifiant V2
///     est refusé, comme EcrivainRelevesClients.cs). UN COMPTE PC N'EN REÇOIT PAS (Client.cs:570) : la VB6 l'appellerait pour tout client
///     (frmClient.frm:4224-4225), mais RIG_DEV tranche -- sur les 3 000 derniers clients en compte, 0 des 2 980 comptes PC a un solde, les 20
///     comptes standard en ont tous un (requêtes R2-R3 du lot 54 jouées par le chef le 12/12/2026, rigdev-lot54.txt).
/// COMPTE PC (lot 21 ; frmClient.frm : chkCptePC_Click :1616-1648, m_MAJ_PC :6291-6312) : la case, le numéro de la procédure ou de la
/// prévention, son lien (PRCLL_ID_CLIEN / PREVE_ID_CLIEN) et les payeurs par défaut des factures et ventilations sans payeur. Un compte PC
/// ne reçoit pas de premier solde (txtSolde masqué, :1650-1654 ; RIG_DEV ci-dessus).
/// ÉCARTS À LA VB6, nommés : (a) la confirmation du changement de type (chkCptePC_Click) n'est pas posée : la V3 ne demande pas de
/// confirmation par champ ; (b) un abrégé qui n'est pas les 8 derniers caractères du numéro : VB6 propose la correction (:2180-2190), la V3
/// la montre en rouge ; (c) le numéro se saisit tel quel : la mise en forme automatique (ModGeneral.bas:1267, m_AutoCreeNumPC) n'est pas
/// portée ; (d) le groupe PR désigne une prévention : VB6 le teste à l'ouverture (frmClient.frm:2973) et à la sauvegarde (m_MAJ_PC), la V3 le
/// teste partout.
/// ADRESSE PAR DÉFAUT (lot 21, 07/12/2026) : la ligne, le complément, le code postal et la ville de rec.ClientAdresse ParDefaut = 1, celle que la
/// facture prend (EcritureFactures.cs:141). Contrôlée en rouge AVANT toute écriture, écrite dans la transaction du client (type P, comme la
/// principale de frmClient.frm). Pays : non saisi par cette fiche. Lien à rcs.Adresse (IdAdresse, le dialogue oAdresse) : non fait, écart nommé.
/// ADRESSES SECONDAIRES (lot 21, même fiche) : la TOQUE (type T) et la BOÎTE GREFFE (type B) de rec.ClientAdresse, ParDefaut = 0, une par type
/// (lvwAdresse, frmClient.frm:1463 « Toq », :1525 « Bg ») : mêmes contrôles en rouge que l'adresse par défaut, écrites dans la transaction du client ;
/// « Supprimer » retire l'adresse (cmdAdresse(2)). Les types T et B : GuichetCommandesWeb.cs:74 et :643.
/// CONTACTS (lot 21, 07/12/2026 ; frmClient.frm, lvwContacts :699, cmdAddContact_Click :1769) : rec.ClientContact, une liste saisie
/// (TypeChamp.ListeEditable, socle) : ajout, correction, retrait ; un nom ou un prénom par contact (:1797) ; écrits dans la transaction du client.
/// COMPLÉTER (lot 21, 07/12/2026 ; cmdCompleteCompte :2006) : le numéro d'un NOUVEAU client se complète à 8 chiffres. Un préfixe plus court
/// est refusé en rouge, et le refus REMPLACE le préfixe par le numéro proposé (ResultatGeste.Remplacements, socle) : il n'est jamais enregistré.
/// COMPTE WEB (tranché au lot 45, 11/12/2026 ; frmClient.frm, chkWeb_Click :1708-1760, chkCptePC_Click :1636-1645, :4197 et :4429 IS_WEB =
/// CLIEN_IS_COMPTE_WEB) : la case « Compte WEB » écrit rec.Client.EstCompteWeb. Un compte PC déjà relié à sa procédure ne devient pas WEB (:1714-1718,
/// le message de RIG v2, en rouge) ; un compte ne peut être PC et WEB à la fois (RIG v2 décoche l'autre case : la V3 le montre en rouge). La
/// question « Vous allez faire de ce client un client WEB / standard » (:1724, :1745) n'est pas posée : le changement se lit sur la case cochée.
/// NON REPRIS (décision de sécurité, pas un oubli) : le MOT DE PASSE du client (CLIEN_MDP, cmdGenereMdP :2086, GenrereMdP ModGeneral.bas:2375 :
/// 6 caractères tirés au sort, posé à tout client standard ni PC ni WEB, :4182 et :4431). Il sert à identifier le client à la borne de commande
/// (RIG_FactExterne/FactService.cs:735, CommandeBorneLyon.cs:416, comparé en clair). La V3 ne garde aucun mot de passe (SOC-001 CA08, colonne
/// retirée de rec.Client, REC-012_fiches-partagees.sql:157) : un client créé par la V3 n'en a pas et ne s'identifie pas à la borne. RIG_DEV
/// (copie du 04/12/2026) : 174 clients standard en ont un, 1 compte WEB, 2 340 comptes PC ; EXPRESSO_CLIENT_MDP absent (champ masqué).
/// Hors VB6 (vérifié) : le remplissage par un registre d'entreprises, absent de frmClient.frm.
/// TRACE : famille « client », « a cree » ou « a modifie ».
/// </summary>
public static class EcritureClients
{
    /// <summary>Le nom de l'écran au journal des gestes : la fiche client de RIG v2, où le geste se valide.</summary>
    public const string Ecran = "Fiche client";

    /// <summary>Le code du processus de la demande écrite (PROC_FCLIENT.cs:72, :74).</summary>
    public const string CodeProcessus = "GCLIENT";

    /// <summary>Le numéro de compte du client d'attente (RigMetier\Facture\Client.cs:22).</summary>
    public const string CompteClientAttente = "99999999";

    /// <summary>La largeur d'un numéro de compte d'un client en compte (RIG_DEV : les 21 380 comptes C ont 8 caractères).</summary>
    public const int LongueurCompte = 8;

    /// <summary>« Compléter » (frmClient.frm cmdCompleteCompte :2006) : le plus grand numéro de compte en compte (type C, à 8 chiffres) qui commence
    /// par le préfixe, plus 1. Sans compte sous ce préfixe, le préfixe complété de zéros (VB6 : préfixe + « 00000 », soit 8 chiffres pour un
    /// préfixe de 3). Rend null s'il ne reste aucun numéro à 8 chiffres.</summary>
    private static async Task<(string? Numero, string Motif)> CompleterCompteAsync(GesteEnCours geste, string prefixe, CancellationToken ct)
    {
        string? plusGrand = null;
        await using (var r = await geste.LireAsync(
            "SELECT MAX(NumeroCompte) FROM rec.Client WHERE Type = 'C' AND LEN(NumeroCompte) = @largeur AND NumeroCompte NOT LIKE '%[^0-9]%' AND NumeroCompte LIKE @prefixe + '%'",
            ct, new SqlParameter("@largeur", LongueurCompte), new SqlParameter("@prefixe", prefixe)))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) plusGrand = r.GetString(0);
        if (plusGrand is null)
        {
            var defaut = prefixe.PadRight(LongueurCompte, '0');
            return (defaut, $"Numéro de compte incomplet : « {prefixe} » ({LongueurCompte} chiffres attendus). Aucun compte ne commence par ce préfixe : « Compléter » propose « {defaut} ». Vérifiez-le, puis Créer.");
        }
        var suivant = (long.Parse(plusGrand, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
        if (suivant.Length > LongueurCompte)
            return (null, $"Numéro de compte incomplet : « {prefixe} ». Il ne reste aucun numéro libre à {LongueurCompte} chiffres sous ce préfixe.");
        suivant = suivant.PadLeft(LongueurCompte, '0');
        return (suivant, $"Numéro de compte incomplet : « {prefixe} » ({LongueurCompte} chiffres attendus). « Compléter » propose « {suivant} » (le plus grand compte sous ce préfixe, plus 1). Vérifiez-le, puis Créer.");
    }

    /// <summary>Le numéro de PC d'un compte PC sans procédure reliée (frmClient.frm:5526, « *NA* ») : rien à chercher, rien à relier.</summary>
    public const string SansProcedure = "*NA*";

    /// <summary>Le groupe des comptes reliés à une PRÉVENTION (frmClient.frm:2974, groupe « Préventions » ; tout autre groupe relie une procédure collective).</summary>
    public const string GroupePrevention = "PR";

    /// <summary>Le message de VB6 pour un numéro de PC qui ne désigne ni une procédure ni une prévention (frmClient.frm:2987-3004).</summary>
    public const string PcIntrouvable = "Cette procédure ou prévention est introuvable. Veuillez vérifier votre saisie.";

    /// <summary>Le message de RIG v2 sur un abrégé déjà porté (OPE_IDENTIFICATION.cs:179).</summary>
    public const string AbregeDejaPris = "Veuillez choisir un abrégé différent.";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Enregistrer];

    // Les champs de la fiche et leur colonne de rec.Client (REC-012_fiches-partagees.sql:129-171), leur longueur.
    private static readonly (string Champ, string Colonne, int Longueur)[] Textes =
    [
        (RoutesClients.ChampAbrege, "Abrege", 10), (RoutesClients.ChampNom, "Nom", 255), (RoutesClients.ChampPrenom, "Prenom", 60),
        (RoutesClients.ChampCompte, "NumeroCompte", 15), (RoutesClients.ChampEtat, "Statut", 1), (RoutesClients.ChampGroupe, "Groupe", 5),
        (RoutesClients.ChampMail, "Email", 255), (RoutesClients.ChampSiren, "Siren", 9), (RoutesClients.ChampTelephone, "Telephone", 20),
        (RoutesClients.ChampPortable, "TelephonePortable", 20), (RoutesClients.ChampModePaiement, "ModePaiement", 8),
        (RoutesClients.ChampNotes, "BlocNotes", 2500),
    ];

    /// <summary>Crée (Ids vide) ou modifie (Ids = [id]) le client des Valeurs du geste.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        int? id = null;
        if (geste.Demande.Ids is [var texteId])
        {
            if (!int.TryParse(texteId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lu)) return IssueGeste.Refuser($"Client illisible : « {texteId} ».");
            id = lu;
        }
        else if (geste.Demande.Ids.Length > 1) return IssueGeste.Refuser("Une seule fiche client se valide à la fois.");

        var colonnes = Textes.Select(t => t.Colonne).Concat(["SeuilCompte", "ReleveFacture", "Type", "Civilite", "EstComptePc", "EstCompteWeb", "EtatEdi"]).ToArray();
        var avant = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (id is { } idClient)
        {
            await using var r = await geste.LireAsync($"SELECT {string.Join(", ", colonnes)} FROM rec.Client WITH (UPDLOCK) WHERE Id = @id", ct, new SqlParameter("@id", idClient));
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Le client n° {idClient} n'existe pas dans la base de ce greffe.");
            for (var i = 0; i < r.FieldCount; i++) avant[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i) is string s ? s.Trim() : r.GetValue(i);
            if (avant["Type"] as string != "C") return IssueGeste.Refuser("Seuls les clients en compte (type C) se modifient par cette fiche.");
            // Client.Sauve (:475-480) : le client d'attente ne se modifie pas.
            if (avant["NumeroCompte"] as string == CompteClientAttente) return IssueGeste.Refuser("Il est interdit de modifier le client d'attente.");
        }
        else
        {
            avant["Type"] = "C";
            avant["Statut"] = "A";
            avant["EstComptePc"] = false;
            avant["EstCompteWeb"] = false;
        }

        var apres = new Dictionary<string, object?>(avant, StringComparer.Ordinal);
        // Les contrôles de champs se RASSEMBLENT : chaque champ fautif passe en rouge, tous ensemble (lot 21 du plan-0b5d53ce, 05/12/2026). La clé
        // de chaque erreur est le libellé nu du champ ; l'écran la traduit en « Section › libellé » (EcrivainClientsExpresso.ClesFiche).
        var erreurs = new List<ChampEnErreur>();
        foreach (var (champ, colonne, longueur) in Textes)
            if (DemandeClotureeV2.Saisi(geste, champ) is { } v)
            {
                if (v.Length > longueur) erreurs.Add(new ChampEnErreur(champ, $"« {champ} » : {longueur} caractères au plus."));
                apres[colonne] = v.Length == 0 ? null : v;
            }
        // Le montant se lit comme on le tape (« 1 500,00 » ou « 1500.00 ») : CriteresConsultation.Montant, le lecteur du socle.
        if (DemandeClotureeV2.Saisi(geste, RoutesClients.ChampProvision) is { } provision)
        {
            if (provision.Length == 0) apres["SeuilCompte"] = null;
            else if (CriteresConsultation.Montant(provision) is { } montant) apres["SeuilCompte"] = montant;
            else erreurs.Add(new ChampEnErreur(RoutesClients.ChampProvision, $"« {RoutesClients.ChampProvision} » n'est pas un montant : {provision}."));
        }
        if (DemandeClotureeV2.Saisi(geste, RoutesClients.ChampReleveFacture) is { } releve) apres["ReleveFacture"] = releve is "1" or "true" or "True" or "oui";
        // Les CONTACTS (lot 21, 07/12/2026) : contrôlés ici, AVANT toute écriture ; écrits après le client, dans sa transaction.
        var (contacts, contactsModifies) = await LireContactsSaisisAsync(geste, id, erreurs, ct);
        string Texte(string c) => apres.GetValueOrDefault(c) as string ?? "";

        // OPE_IDENTIFICATION : les obligatoires, l'état parmi A, B, S (OPE_CRITERES.cs:53-63), le compte et l'abrégé figés. Chaque contrôle qui
        // échoue range SA clé ; les contrôles suivent sans s'arrêter, pour que chaque champ fautif soit rouge d'un coup.
        foreach (var (champ, colonne) in new[] { (RoutesClients.ChampAbrege, "Abrege"), (RoutesClients.ChampNom, "Nom"), (RoutesClients.ChampGroupe, "Groupe"),
                                                 (RoutesClients.ChampEtat, "Statut") })
            if (Texte(colonne).Length == 0) erreurs.Add(new ChampEnErreur(champ, CreationV2.Obligatoire(champ)));
        if (Texte("NumeroCompte").Length == 0) erreurs.Add(new ChampEnErreur(RoutesClients.ChampCompte, "Le numéro du compte est obligatoire"));
        if (Texte("Statut") is { Length: > 0 } statut && statut is not ("A" or "B" or "S"))
            erreurs.Add(new ChampEnErreur(RoutesClients.ChampEtat, $"État du compte inconnu : « {statut} » (A actif, B bloqué, S en sommeil)."));
        if (id is not null && Texte("NumeroCompte").Length > 0 && Texte("NumeroCompte") != (avant["NumeroCompte"] as string ?? ""))
            erreurs.Add(new ChampEnErreur(RoutesClients.ChampCompte, "Le numéro du compte d'un client enregistré ne se modifie pas."));
        if (id is not null && Texte("Abrege").Length > 0 && Texte("Abrege") != (avant["Abrege"] as string ?? "") && avant["EtatEdi"] is string edi && edi.Length > 0 && edi != "1")
            erreurs.Add(new ChampEnErreur(RoutesClients.ChampAbrege, "L'abrégé d'un client transmis à Infogreffe ne se modifie pas."));
        if (Texte("Groupe").Length > 0 && await DemandeClotureeV2.TableAsync(geste, "v2.CLIENT_GROUPE_REF", ct))
            await using (var r = await geste.LireAsync("SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = @g", ct, new SqlParameter("@g", Texte("Groupe"))))
                if (!await r.ReadAsync(ct)) erreurs.Add(new ChampEnErreur(RoutesClients.ChampGroupe, $"Le groupe « {Texte("Groupe")} » n'est pas dans la liste des groupes de clients (CLIENT_GROUPE_REF)."));
        if (Texte("Abrege").Length > 0)
            await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.Client WHERE Abrege = @a AND (@id IS NULL OR Id <> @id)", ct,
                             new SqlParameter("@a", Texte("Abrege")), new SqlParameter("@id", (object?)id ?? DBNull.Value)))
                if (await r.ReadAsync(ct)) erreurs.Add(new ChampEnErreur(RoutesClients.ChampAbrege, AbregeDejaPris));

        // COMPTE PC (lot 21 ; frmClient.frm : chkCptePC_Click :1616-1648, cmdValider :2172-2190, txtNumPC_Validate :2960-3006, m_MAJ_PC :6291-6312).
        // Une demande sans la case « Compte PC » garde le type du compte : un client neuf est standard.
        var estPcAvant = avant.GetValueOrDefault("EstComptePc") is true;
        var estPc = DemandeClotureeV2.Saisi(geste, RoutesClients.ChampComptePc) is { } casePc ? EstOui(casePc) : estPcAvant;
        apres["EstComptePc"] = estPc;
        var numeroPc = DemandeClotureeV2.Saisi(geste, RoutesClients.ChampNumeroPc) ?? "";
        // Le lien existant du client (null : aucune procédure ni prévention reliée ; « *NA* » : reliée sans numéro).
        var pcLie = id is { } lie && (estPc || estPcAvant) ? await NumeroPcLieAsync(geste, lie, Texte("Groupe"), ct) : null;
        if (estPcAvant && !estPc && pcLie is not null)
            erreurs.Add(new ChampEnErreur(RoutesClients.ChampComptePc, "Vous ne pouvez changer un compte PC vers un compte standard."));
        // COMPTE WEB (lot 45 ; chkWeb_Click :1708-1760) : une demande sans la case garde le type ; un compte PC relié ne devient pas WEB (:1714-1718) ;
        // PC et WEB à la fois : RIG v2 décoche l'autre case (:1642-1645, :1734), la V3 le montre en rouge.
        var estWeb = DemandeClotureeV2.Saisi(geste, RoutesClients.ChampCompteWeb) is { } caseWeb ? EstOui(caseWeb) : avant.GetValueOrDefault("EstCompteWeb") is true;
        apres["EstCompteWeb"] = estWeb;
        if (estWeb && estPcAvant && pcLie is not null)
            erreurs.Add(new ChampEnErreur(RoutesClients.ChampCompteWeb, "Vous ne pouvez changer un compte PC vers un compte WEB. Soit vous le supprimez s'il n'a pas d'écriture (en cas d'erreur de création), soit vous devez le solder puis le clôturer."));
        else if (estWeb && estPc)
            erreurs.Add(new ChampEnErreur(RoutesClients.ChampCompteWeb, "Un client ne peut être à la fois compte PC et compte WEB : décochez l'une des deux cases."));
        if (estPc && pcLie is null)
        {
            if (numeroPc.Length == 0)
                erreurs.Add(new ChampEnErreur(RoutesClients.ChampNumeroPc, "Il est obligatoire de relier ce compte PC à une procédure collective."));
            else if (numeroPc != SansProcedure)
            {
                var procedure = await ProcedureDuNumeroAsync(geste, numeroPc, Texte("Groupe"), ct);
                if (procedure is null)
                    erreurs.Add(new ChampEnErreur(RoutesClients.ChampNumeroPc, PcIntrouvable));
                else if (procedure.IdClient is { } autre && autre != id && procedure.CompteClient != CompteClientAttente)
                    erreurs.Add(new ChampEnErreur(RoutesClients.ChampNumeroPc, $"Cette procédure est déjà liée à un autre client ({procedure.AbregeClient})."));
            }
        }
        else if (estPc && numeroPc.Length > 0 && numeroPc != pcLie)
            erreurs.Add(new ChampEnErreur(RoutesClients.ChampNumeroPc, "Le numéro de PC d'un compte déjà relié ne se modifie pas."));
        if (estPc && numeroPc.Length > 0 && numeroPc != SansProcedure && Texte("Abrege").Length > 0)
        {
            // frmClient.frm:2180-2190 : l'abrégé est les 8 derniers caractères du numéro de PC. VB6 propose de le changer ; la V3 le montre en rouge.
            var huit = numeroPc[^Math.Min(8, numeroPc.Length)..];
            if (!string.Equals(huit, Texte("Abrege"), StringComparison.OrdinalIgnoreCase))
                erreurs.Add(new ChampEnErreur(RoutesClients.ChampAbrege, $"Le nom abrégé d'un compte PC est les 8 derniers caractères de son numéro de PC : « {huit} »."));
        }
        // L'adresse par défaut (rec.ClientAdresse, ParDefaut = 1) : lue et contrôlée AVANT toute écriture, comme le reste de la fiche.
        var adresseAvant = id is { } idAdresse ? await AdresseParDefautAsync(geste, idAdresse, ct) : null;
        var adresse = AdresseDemandee(geste, adresseAvant, erreurs);
        var adresseChangee = adresse is not null && (adresseAvant is null || adresse.Ligne != adresseAvant.Ligne
            || adresse.Complement != adresseAvant.Complement || adresse.CodePostal != adresseAvant.CodePostal || adresse.Ville != adresseAvant.Ville);
        // fix-ok: cause MESUREE (fiche client) : la fiche n'écrit que l'adresse par défaut ; les types T (toque) et B (boîte greffe) de rec.ClientAdresse
        // n'ont aucun écrivain (GuichetCommandesWeb.cs:643 les lit). Lues et contrôlées ici, une par type, AVANT toute écriture.
        var toqueAvant = id is { } idToque ? await SecondaireAsync(geste, idToque, CasesToque, ct) : null;
        var toque = SecondaireDemandee(geste, CasesToque, toqueAvant, erreurs);
        var boiteAvant = id is { } idBoite ? await SecondaireAsync(geste, idBoite, CasesBoite, ct) : null;
        var boite = SecondaireDemandee(geste, CasesBoite, boiteAvant, erreurs);
        var secondairesChangees = toque?.Modifie is true || boite?.Modifie is true;
        // « Compléter » (frmClient.frm cmdCompleteCompte :2006) : le numéro d'un NOUVEAU client se complète à 8 chiffres (RIG_DEV : les 21 380
        // comptes C ont 8 caractères). Le préfixe tapé n'est pas enregistré : le refus le remplace par le numéro proposé (ResultatGeste.Remplacements).
        Dictionary<string, string>? remplacements = null;
        if (id is null && Texte("NumeroCompte") is { Length: > 0 } prefixe && prefixe.Length < LongueurCompte && prefixe.All(char.IsAsciiDigit))
        {
            var (numero, motif) = await CompleterCompteAsync(geste, prefixe, ct);
            erreurs.Add(new ChampEnErreur(RoutesClients.ChampCompte, motif));
            if (numero is not null) remplacements = new Dictionary<string, string> { [RoutesClients.ChampCompte] = numero };
        }
        if (erreurs.Count > 0)
            return remplacements is null ? IssueGeste.Refuser([.. erreurs]) : (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]) with { Remplacements = remplacements };

        // Client.Sauve (:482-484) : les valeurs par défaut ; PROC_FCLIENT (:64-67) : la transmission à Infogreffe à refaire.
        // fix-ok: mesure au banc le 28/11/2026 (sonde PROC_GCLIENT, exception remontee) : « KeyNotFoundException : The given key 'ModePaiement'
        // was not present » -- « apres[c] ??= v » LIT l'indexeur d'abord ; un client neuf n'a pas encore ces cles.
        if (apres.GetValueOrDefault("ModePaiement") is null) apres["ModePaiement"] = "CH";
        if (apres.GetValueOrDefault("Civilite") is null) apres["Civilite"] = "PM";
        var changees = colonnes.Where(c => !Equals(apres.GetValueOrDefault(c), avant.GetValueOrDefault(c))).ToList();
        if (id is not null && changees.Count == 0 && !adresseChangee && !secondairesChangees && !contactsModifies) return IssueGeste.Refuser("Aucune modification : rien n'est enregistré.");
        if ((id is null || changees.Contains("Nom") || changees.Contains("Statut")) && apres["EstComptePc"] is false && Texte("Groupe") != "GR")
            apres["EtatEdi"] = "1";

        var ecrites = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var c in colonnes) ecrites[c] = apres.GetValueOrDefault(c);
        ecrites["DateDerniereModification"] = geste.Maintenant;
        ecrites["IdCompteRattachement"] = geste.Agent.Id;
        // Une adresse seule qui change ne touche pas rec.Client : pas de UPDATE, mais la fiche est modifiée (verbe, demande, trace).
        var verbe = "a modifie";
        if (id is null)
        {
            // Le premier solde d'un client en compte hors PC, à son utilisateur RIG v2 (Client.Sauve, Client.cs:570-596). Un compte PC n'en reçoit pas
            // (RIG_DEV : 0 solde sur 2 980 comptes PC, requêtes R2-R3 du lot 54).
            // fix-ok: cause mesurée (lot 54 du plan-0b5d53ce) -- la V3 datait le solde du 1er du mois ; la VB6 (CLIENT.cls:472-485) et le .NET
            // (Client.cs:586-596) le datent du solde LE PLUS RÉCENT de la table, tous clients confondus, le 1er du mois seulement si la table est vide.
            var utilisateur = estPc ? null : await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
            if (!estPc && utilisateur is null)
                return IssueGeste.Refuser("Votre compte n'a pas d'identifiant RIG v2 (soc.Compte.IdV2) : le premier solde du client porte son utilisateur. Rien n'est enregistré.");
            // frmClient.frm:5355 (« Nouveau Client SEULEMENT ») : un client neuf est assujetti à la TVA (chkAssujetiTva = Checked). CreationPcV2
            // et FacturationV2 le posent aussi. Sans cette ligne, rec.Client.AssujettiTva restait NULL (mesuré : client C21R9A, base de dev, 08/12/2026).
            ecrites["AssujettiTva"] = true;
            id = await geste.InsererAsync("rec.Client", "Id", ecrites, ct);
            if (utilisateur is { } utilisateurV2)
            {
                DateTime dateSolde;
                await using (var r = await geste.LireAsync("SELECT MAX(CLISO_DATE_SOLDE) FROM v2.CLIENT_SOLDE", ct))
                    dateSolde = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetDateTime(0) : new DateTime(geste.Maintenant.Year, geste.Maintenant.Month, 1);
                await geste.InsererAsync("v2.CLIENT_SOLDE", "CLISO_ID_CLISO", new Dictionary<string, object?>
                {
                    ["CLISO_DATE_SOLDE"] = dateSolde, ["CLISO_MONTANT"] = 0m, ["CLISO_ID_CLIEN"] = id.Value, ["CLISO_ID_UTLST"] = utilisateurV2,
                }, ct);
            }
            verbe = "a cree";
        }
        else if (changees.Count > 0)
        {
            var modifiees = ecrites.Keys.Where(c => c is "DateDerniereModification" or "IdCompteRattachement" || !Equals(ecrites[c], avant.GetValueOrDefault(c))).ToArray();
            await geste.EcrireAsync($"UPDATE rec.Client SET {string.Join(", ", modifiees.Select(c => $"{c} = @{c}"))} WHERE Id = @id", ct,
                [.. modifiees.Select(c => new SqlParameter("@" + c, ecrites[c] ?? DBNull.Value)), new SqlParameter("@id", id.Value)]);
        }

        // m_MAJ_PC (frmClient.frm:6291-6312) : la procédure ou la prévention saisie se relie au client, une fois, à la création ou au passage en compte PC.
        if (estPc && pcLie is null && numeroPc.Length > 0 && numeroPc != SansProcedure)
            await LierProcedureAsync(geste, id.Value, numeroPc, Texte("Groupe"), ct);

        // fix-ok: cause MESUREE (lecture de la fiche, Textes plus haut : seules les colonnes de rec.Client y sont écrites) : l'adresse par défaut
        // (rec.ClientAdresse, ParDefaut = 1, lue par la facture à EcritureFactures.cs:141) n'était ni lue ni écrite par la fiche. Écrite ici, dans
        // la transaction du client : la ligne existante se corrige, sinon une ligne neuve (type P, ParDefaut).
        if (adresseChangee && adresse is not null)
        {
            if (adresse.Id is { } idLigne)
                await geste.EcrireAsync("UPDATE rec.ClientAdresse SET LigneAdresse = @ligne, SuiteAdresse = @complement, CodePostal = @cp, Localite = @ville WHERE Id = @id", ct,
                    new SqlParameter("@ligne", adresse.Ligne), new SqlParameter("@complement", (object?)Vide(adresse.Complement) ?? DBNull.Value),
                    new SqlParameter("@cp", (object?)Vide(adresse.CodePostal) ?? DBNull.Value), new SqlParameter("@ville", (object?)Vide(adresse.Ville) ?? DBNull.Value),
                    new SqlParameter("@id", idLigne));
            else
                await geste.InsererAsync("rec.ClientAdresse", "Id", new Dictionary<string, object?>
                {
                    ["IdClient"] = id.Value, ["LigneAdresse"] = adresse.Ligne, ["SuiteAdresse"] = Vide(adresse.Complement),
                    ["CodePostal"] = Vide(adresse.CodePostal), ["Localite"] = Vide(adresse.Ville), ["ParDefaut"] = true, ["TypeAdresse"] = "P",
                }, ct);
        }

        // Les contacts (frmClient.frm, lvwContacts) : la liste saisie remplace ceux de la base (ajout, correction, retrait), dans la transaction du client.
        if (contacts is not null) await EcrireContactsAsync(geste, id.Value, contacts, ct);

        // Les adresses secondaires (toque, boîte greffe), une par type, dans la transaction du client (frmClient.frm, lvwAdresse).
        if (toque?.Modifie is true) await EcrireSecondaireAsync(geste, id.Value, CasesToque, toque, ct);
        if (boite?.Modifie is true) await EcrireSecondaireAsync(geste, id.Value, CasesBoite, boite, ct);

        // La demande GCLIENT de PROC_FCLIENT (PROC_FCLIENT.cs:176-179) finit QUALIFIÉE : CreateDemande la crée à Q (Demande.cs:499) et le moteur
        // la clôture dans son état (Processus.moteur.cs:470, :1217) ; RIG_DEV : 9 sur 9 à Q (lot 54). La V3 l'écrivait validée.
        var abrege = Texte("Abrege");
        var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus,
            verbe == "a cree" ? $"Création de client {abrege}" : $"Modification du client {abrege}", null, ct, etat: "Q");
        if (demande is null) return IssueGeste.Refuser(refus!);

        var idTexte = id.Value.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Client {abrege} {(verbe == "a cree" ? "créé" : "modifié")} (demande n°{demande.Numero}).", [idTexte],
            new TraceGeste("client", $"le client {abrege}", idTexte, verbe, verbe == "a cree" ? null : AvecSecondaire(AvecSecondaire(AvecAdresse(avant, adresseAvant), CasesToque, toqueAvant), CasesBoite, boiteAvant),
                AvecSecondaire(AvecSecondaire(AvecAdresse(ecrites, adresse), CasesToque, toque), CasesBoite, boite)));
    }

    /// <summary>Une case cochée : « oui », « 1 » ou « true » (la fiche de RIG v2 et la liste la passent ainsi).</summary>
    /// <summary>Un contact saisi : son Id (null pour une ligne neuve) et ses huit colonnes, dans l'ordre de <see cref="RoutesClients.ColonnesContacts"/>.</summary>
    internal sealed record ContactSaisi(int? Id, string Nom, string Prenom, string Fonction, string Service, string Telephone, string Fax, string Email, string Portable);

    /// <summary>Longueur maximale de chaque colonne de rec.ClientContact (REC-012), dans l'ordre de <see cref="RoutesClients.ColonnesContacts"/>.</summary>
    private static readonly int[] LongueursContacts = [100, 100, 50, 50, 20, 20, 100, 20];

    /// <summary>
    /// Les contacts saisis (RoutesClients.ChampContacts : un tableau JSON, une clé par titre de colonne, « id » pour une ligne enregistrée).
    /// Contrôlés comme frmClient.frm : une ligne sans nom NI prénom est refusée (cmdAddContact_Click, :1797-1800) ; une ligne vide et neuve est
    /// ignorée ; un « id » qui n'est pas un contact de CE client est refusé ; la longueur de chaque colonne est celle de la table. Null si
    /// l'écran n'envoie pas la liste (une fiche n'envoie que ce qui change). Chaque erreur va sous la clé du champ, avant toute écriture.
    /// </summary>
    internal static async Task<(IReadOnlyList<ContactSaisi>? Lignes, bool Modifie)> LireContactsSaisisAsync(GesteEnCours geste, int? idClient, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        // Une valeur VIDE n'est pas une liste : l'écran la renvoie vide pour une ligne neuve dont la liste n'a jamais été touchée. Rien à lire, rien à écrire
        // (sinon JsonSerializer refuse « " » et la fiche dit « illisible » à tout client créé sans contact : constaté à l'écran, lot 21, 07/12/2026).
        if (DemandeClotureeV2.Saisi(geste, RoutesClients.ChampContacts) is not { } texte || string.IsNullOrWhiteSpace(texte)) return (null, false);
        List<Dictionary<string, JsonElement>>? lignes;
        try { lignes = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(texte, new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
        catch (JsonException) { erreurs.Add(new ChampEnErreur(RoutesClients.ChampContacts, "La liste des contacts est illisible.")); return (null, false); }

        // Les contacts enregistrés, colonne par colonne (même ordre que RoutesClients.ColonnesContacts) : ce qui les distingue de la liste saisie.
        var existants = new Dictionary<int, string[]>();
        if (idClient is { } client)
        {
            await using var r = await geste.LireAsync("SELECT Id, Nom, Prenom, Fonction, Service, Telephone, Fax, Email, Portable FROM rec.ClientContact WHERE IdClient = @id", ct,
                new SqlParameter("@id", client));
            while (await r.ReadAsync(ct))
                existants[r.GetInt32(0)] = Enumerable.Range(1, 8).Select(i => r.IsDBNull(i) ? "" : r.GetString(i).Trim()).ToArray();
        }

        var voulus = new List<ContactSaisi>();
        foreach (var ligne in lignes ?? [])
        {
            var cellules = RoutesClients.ColonnesContacts.Select(titre => CelluleContact(ligne, titre)).ToArray();
            int? idLigne = null;
            var idTexte = CelluleContact(ligne, "id");
            if (idTexte.Length > 0)
            {
                if (!int.TryParse(idTexte, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lu) || !existants.ContainsKey(lu))
                {
                    erreurs.Add(new ChampEnErreur(RoutesClients.ChampContacts, "Un contact n'appartient pas à ce client : le rafraîchir et recommencer."));
                    continue;
                }
                idLigne = lu;
            }
            if (idLigne is null && cellules.All(c => c.Length == 0)) continue;
            if (cellules[0].Length == 0 && cellules[1].Length == 0)
            {
                erreurs.Add(new ChampEnErreur(RoutesClients.ChampContacts, "Aucune donnée obligatoire n'a été saisie pour un contact : un nom ou un prénom."));
                continue;
            }
            for (var i = 0; i < cellules.Length; i++)
                if (cellules[i].Length > LongueursContacts[i])
                    erreurs.Add(new ChampEnErreur(RoutesClients.ChampContacts, $"Contact « {RoutesClients.ColonnesContacts[i]} » : {LongueursContacts[i]} caractères au plus."));
            voulus.Add(new ContactSaisi(idLigne, cellules[0], cellules[1], cellules[2], cellules[3], cellules[4], cellules[5], cellules[6], cellules[7]));
        }
        // La liste modifie la base si une ligne neuve a du contenu, si une ligne enregistrée change, ou si une ligne enregistrée disparaît.
        var modifie = existants.Keys.Any(k => voulus.All(v => v.Id != k))
            || voulus.Any(v => v.Id is not { } k || !existants[k].SequenceEqual(new[] { v.Nom, v.Prenom, v.Fonction, v.Service, v.Telephone, v.Fax, v.Email, v.Portable }));
        return (voulus, modifie);
    }

    /// <summary>Une cellule de la liste des contacts, rognée ; un nombre JSON (un « id » écrit sans guillemets) se lit comme son texte.</summary>
    private static string CelluleContact(Dictionary<string, JsonElement> ligne, string titre) =>
        !ligne.TryGetValue(titre, out var e) ? "" : e.ValueKind switch
        {
            JsonValueKind.String => e.GetString()?.Trim() ?? "",
            JsonValueKind.Number => e.ToString(),
            _ => "",
        };

    /// <summary>
    /// Écrit la liste des contacts du client dans la transaction du geste : une ligne retirée est supprimée (DELETE rec.ClientContact), une ligne
    /// avec un « id » est corrigée, une ligne neuve est insérée (rec.ClientContact, IdClient). Les colonnes vides s'écrivent NULL, comme la fiche V2.
    /// </summary>
    internal static async Task EcrireContactsAsync(GesteEnCours geste, int idClient, IReadOnlyList<ContactSaisi> voulus, CancellationToken ct)
    {
        var existants = new List<int>();
        await using (var r = await geste.LireAsync("SELECT Id FROM rec.ClientContact WHERE IdClient = @id", ct, new SqlParameter("@id", idClient)))
            while (await r.ReadAsync(ct)) existants.Add(r.GetInt32(0));
        var gardes = voulus.Where(v => v.Id is not null).Select(v => v.Id!.Value).ToHashSet();
        foreach (var retire in existants.Where(e => !gardes.Contains(e)))
            await geste.EcrireAsync("DELETE FROM rec.ClientContact WHERE Id = @id AND IdClient = @client", ct,
                new SqlParameter("@id", retire), new SqlParameter("@client", idClient));
        foreach (var v in voulus)
        {
            var colonnes = new (string Colonne, string Valeur)[] { ("Nom", v.Nom), ("Prenom", v.Prenom), ("Fonction", v.Fonction), ("Service", v.Service),
                ("Telephone", v.Telephone), ("Fax", v.Fax), ("Email", v.Email), ("Portable", v.Portable) };
            if (v.Id is { } idContact)
                await geste.EcrireAsync($"UPDATE rec.ClientContact SET {string.Join(", ", colonnes.Select(c => $"{c.Colonne} = @{c.Colonne}"))} WHERE Id = @id AND IdClient = @client", ct,
                    [.. colonnes.Select(c => new SqlParameter("@" + c.Colonne, (object?)Vide(c.Valeur) ?? DBNull.Value)), new SqlParameter("@id", idContact), new SqlParameter("@client", idClient)]);
            else
            {
                var donnees = new Dictionary<string, object?> { ["IdClient"] = idClient };
                foreach (var c in colonnes) donnees[c.Colonne] = Vide(c.Valeur);
                await geste.InsererAsync("rec.ClientContact", "Id", donnees, ct);
            }
        }
    }

    internal static bool EstOui(string valeur) => valeur.Trim().ToLowerInvariant() is "oui" or "1" or "true";

    /// <summary>La procédure (groupe autre que PR) ou la prévention (PR) reliée au client, « *NA* » si elle n'a pas de numéro ; null si le client
    /// n'en a aucune (frmClient.frm:5517-5528, à l'ouverture de la fiche).</summary>
    internal static async Task<string?> NumeroPcLieAsync(GesteEnCours geste, int idClient, string groupe, CancellationToken ct)
    {
        var sql = groupe == GroupePrevention
            ? "SELECT TOP (1) ISNULL(NumeroPrevention, '') FROM pcol.Prevention WHERE IdClient = @id"
            : "SELECT TOP (1) ISNULL(NumeroProcedure, '') FROM pcol.ProcedureCollective WHERE IdClient = @id";
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", idClient));
        if (!await r.ReadAsync(ct)) return null;
        var numero = r.GetString(0).Trim();
        return numero.Length == 0 ? SansProcedure : numero;
    }

    /// <summary>La procédure (ou la prévention, groupe PR) de ce numéro, avec son client ; null si elle n'existe pas (frmClient.frm:2974-2987).</summary>
    internal static async Task<ProcedureDuClient?> ProcedureDuNumeroAsync(GesteEnCours geste, string numero, string groupe, CancellationToken ct)
    {
        var sql = groupe == GroupePrevention
            ? "SELECT p.IdClient AS PREVE_ID_CLIEN, ISNULL(c.Abrege, ''), ISNULL(c.NumeroCompte, '') FROM pcol.Prevention AS p LEFT JOIN rec.Client AS c ON c.Id = p.IdClient WHERE p.NumeroPrevention = @numero"
            : "SELECT p.IdClient AS PRCLL_ID_CLIEN, ISNULL(c.Abrege, ''), ISNULL(c.NumeroCompte, '') FROM pcol.ProcedureCollective AS p LEFT JOIN rec.Client AS c ON c.Id = p.IdClient WHERE p.NumeroProcedure = @numero";
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@numero", numero));
        if (!await r.ReadAsync(ct)) return null;
        return new ProcedureDuClient(r.IsDBNull(0) ? null : r.GetInt32(0), r.GetString(1), r.GetString(2));
    }

    /// <summary>Relie la procédure ou la prévention au client (frmClient.frm:6292-6304), puis pose le payeur par défaut du greffe sur les factures et
    /// les ventilations du client qui n'en ont pas (frmClient.frm:6309-6311 ; GRPAR_ID_PAYEUR_DEFAUT, soc.ParametreGreffe comme EcritureFactures.cs:230).
    /// Sans payeur par défaut au greffe, rien n'est posé (VB6 écrirait NULL sur des lignes déjà sans payeur).</summary>
    internal static async Task LierProcedureAsync(GesteEnCours geste, int idClient, string numero, string groupe, CancellationToken ct)
    {
        if (groupe == GroupePrevention)
            await geste.EcrireAsync("UPDATE pcol.Prevention SET IdClient = @client WHERE NumeroPrevention = @numero", ct,
                new SqlParameter("@client", idClient), new SqlParameter("@numero", numero));
        else
            await geste.EcrireAsync("UPDATE pcol.ProcedureCollective SET IdClient = @client WHERE NumeroProcedure = @numero", ct,
                new SqlParameter("@client", idClient), new SqlParameter("@numero", numero));

        var lu = await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_ID_PAYEUR_DEFAUT", ct);
        if (lu is null || !int.TryParse(Convert.ToString(lu, CultureInfo.InvariantCulture)?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var payeur))
            return;
        await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_ID_PYEUR = @payeur WHERE FACTU_ID_CLIEN = @client AND FACTU_ID_PYEUR IS NULL", ct,
            new SqlParameter("@payeur", payeur), new SqlParameter("@client", idClient));
        await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_ID_PYEUR = @payeur WHERE VENTI_ID_CLIEN = @client AND VENTI_ID_PYEUR IS NULL", ct,
            new SqlParameter("@payeur", payeur), new SqlParameter("@client", idClient));
    }

    /// <summary>La procédure ou la prévention d'un numéro de PC et son client : IdClient null = libre ; CompteClient = le compte d'attente est libre aussi.</summary>
    internal sealed record ProcedureDuClient(int? IdClient, string AbregeClient, string CompteClient);

    /// <summary>L'adresse par défaut d'un client : Id = sa ligne de rec.ClientAdresse (null : le client n'en a pas encore une).</summary>
    private sealed record AdresseDefaut(int? Id, string Ligne, string Complement, string CodePostal, string Ville);

    /// <summary>L'adresse par défaut du client (ParDefaut = 1), null s'il n'en a pas.</summary>
    private static async Task<AdresseDefaut?> AdresseParDefautAsync(GesteEnCours geste, int idClient, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) a.Id, a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite
            FROM rec.ClientAdresse AS a WITH (UPDLOCK) WHERE a.IdClient = @id AND a.ParDefaut = 1 ORDER BY a.Id
            """, ct, new SqlParameter("@id", idClient));
        if (!await r.ReadAsync(ct)) return null;
        return new AdresseDefaut(r.GetInt32(0), FormeLigne.Texte(r, "LigneAdresse"), FormeLigne.Texte(r, "SuiteAdresse"),
            FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Localite"));
    }

    /// <summary>L'adresse que la demande porte, champ par champ (un champ absent garde la base) ; null : ni saisie ni existante. Contrôles en
    /// rouge, avant toute écriture : la ligne est obligatoire (rec.ClientAdresse.LigneAdresse, NOT NULL) et une adresse existante ne se vide pas ;
    /// longueurs de la table (ligne 255, complément 255, code postal 32, ville 255).</summary>
    private static AdresseDefaut? AdresseDemandee(GesteEnCours geste, AdresseDefaut? avant, List<ChampEnErreur> erreurs)
    {
        var ligne = DemandeClotureeV2.Saisi(geste, RoutesClients.ChampLigneAdresse) ?? avant?.Ligne ?? "";
        var complement = DemandeClotureeV2.Saisi(geste, RoutesClients.ChampComplementAdresse) ?? avant?.Complement ?? "";
        var codePostal = DemandeClotureeV2.Saisi(geste, RoutesClients.ChampCodePostal) ?? avant?.CodePostal ?? "";
        var ville = DemandeClotureeV2.Saisi(geste, RoutesClients.ChampVille) ?? avant?.Ville ?? "";
        if (ligne.Length == 0)
        {
            if (avant is not null)
                erreurs.Add(new ChampEnErreur(RoutesClients.ChampLigneAdresse, $"« {RoutesClients.ChampLigneAdresse} » est obligatoire : l'adresse du client ne se vide pas."));
            else if (complement.Length + codePostal.Length + ville.Length > 0)
                erreurs.Add(new ChampEnErreur(RoutesClients.ChampLigneAdresse, $"« {RoutesClients.ChampLigneAdresse} » est obligatoire dès qu'une autre case de l'adresse est remplie."));
            return null;
        }
        if (ligne.Length > 255) erreurs.Add(new ChampEnErreur(RoutesClients.ChampLigneAdresse, $"« {RoutesClients.ChampLigneAdresse} » : 255 caractères au plus."));
        if (complement.Length > 255) erreurs.Add(new ChampEnErreur(RoutesClients.ChampComplementAdresse, $"« {RoutesClients.ChampComplementAdresse} » : 255 caractères au plus."));
        if (codePostal.Length > 32) erreurs.Add(new ChampEnErreur(RoutesClients.ChampCodePostal, $"« {RoutesClients.ChampCodePostal} » : 32 caractères au plus."));
        if (ville.Length > 255) erreurs.Add(new ChampEnErreur(RoutesClients.ChampVille, $"« {RoutesClients.ChampVille} » : 255 caractères au plus."));
        return new AdresseDefaut(avant?.Id, ligne, complement, codePostal, ville);
    }

    /// <summary>Une adresse secondaire du client telle que la demande la porte : Id = sa ligne de rec.ClientAdresse (null : pas encore écrite) ;
    /// Supprimer = la case « Supprimer » ; Modifie = à écrire ou à retirer (adresse neuve, champ changé, case cochée).</summary>
    private sealed record AdresseSecondaire(int? Id, string Ligne, string Complement, string CodePostal, string Ville, bool Supprimer, bool Modifie);

    /// <summary>Les libellés de la fiche d'une adresse secondaire, et son type dans rec.ClientAdresse (TypeAdresse, ParDefaut = 0).</summary>
    private sealed record CasesSecondaire(string Type, string Nom, string Ligne, string Complement, string CodePostal, string Ville, string Supprimer);

    /// <summary>La toque : TypeAdresse « T » (GuichetCommandesWeb.cs:74 et :643 ; frmClient.frm:1463, « Toq »).</summary>
    private static readonly CasesSecondaire CasesToque = new("T", "toque", RoutesClients.ChampLigneToque, RoutesClients.ChampComplementToque,
        RoutesClients.ChampCodePostalToque, RoutesClients.ChampVilleToque, RoutesClients.ChampSupprimerToque);

    /// <summary>La boîte greffe : TypeAdresse « B » (GuichetCommandesWeb.cs:74 et :643 ; frmClient.frm:1525, « Bg »).</summary>
    private static readonly CasesSecondaire CasesBoite = new("B", "boîte greffe", RoutesClients.ChampLigneBoite, RoutesClients.ChampComplementBoite,
        RoutesClients.ChampCodePostalBoite, RoutesClients.ChampVilleBoite, RoutesClients.ChampSupprimerBoite);

    /// <summary>L'adresse secondaire de ce type, lue (null : le client n'en a pas) ; ni à retirer ni à écrire.</summary>
    private static async Task<AdresseSecondaire?> SecondaireAsync(GesteEnCours geste, int idClient, CasesSecondaire cases, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) a.Id, a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite
            FROM rec.ClientAdresse AS a WITH (UPDLOCK) WHERE a.IdClient = @id AND a.ParDefaut = 0 AND a.TypeAdresse = @type ORDER BY a.Id
            """, ct, new SqlParameter("@id", idClient), new SqlParameter("@type", cases.Type));
        if (!await r.ReadAsync(ct)) return null;
        return new AdresseSecondaire(r.GetInt32(0), FormeLigne.Texte(r, "LigneAdresse"), FormeLigne.Texte(r, "SuiteAdresse"),
            FormeLigne.Texte(r, "CodePostal"), FormeLigne.Texte(r, "Localite"), false, false);
    }

    /// <summary>L'adresse secondaire que la demande porte, champ par champ (un champ absent garde la base). Contrôles en rouge, avant toute écriture.
    /// « Supprimer » retire une adresse existante ; sans adresse à retirer, c'est un refus. La ligne est obligatoire (rec.ClientAdresse.LigneAdresse,
    /// NOT NULL) ; une adresse existante ne se vide pas sans « Supprimer ». Longueurs de la table : 255, 255, 32, 255.</summary>
    private static AdresseSecondaire? SecondaireDemandee(GesteEnCours geste, CasesSecondaire cases, AdresseSecondaire? avant, List<ChampEnErreur> erreurs)
    {
        if (DemandeClotureeV2.Saisi(geste, cases.Supprimer) is { } coche && EstOui(coche))
        {
            if (avant is null)
            {
                erreurs.Add(new ChampEnErreur(cases.Supprimer, $"Il n'y a pas de {cases.Nom} à supprimer."));
                return null;
            }
            return avant with { Supprimer = true, Modifie = true };
        }
        var ligne = DemandeClotureeV2.Saisi(geste, cases.Ligne) ?? avant?.Ligne ?? "";
        var complement = DemandeClotureeV2.Saisi(geste, cases.Complement) ?? avant?.Complement ?? "";
        var codePostal = DemandeClotureeV2.Saisi(geste, cases.CodePostal) ?? avant?.CodePostal ?? "";
        var ville = DemandeClotureeV2.Saisi(geste, cases.Ville) ?? avant?.Ville ?? "";
        if (ligne.Length == 0)
        {
            if (avant is not null)
                erreurs.Add(new ChampEnErreur(cases.Ligne, $"« {cases.Ligne} » est obligatoire : pour retirer cette adresse, cochez « {cases.Supprimer} »."));
            else if (complement.Length + codePostal.Length + ville.Length > 0)
                erreurs.Add(new ChampEnErreur(cases.Ligne, $"« {cases.Ligne} » est obligatoire dès qu'une autre case de l'adresse est remplie."));
            return null;
        }
        if (ligne.Length > 255) erreurs.Add(new ChampEnErreur(cases.Ligne, $"« {cases.Ligne} » : 255 caractères au plus."));
        if (complement.Length > 255) erreurs.Add(new ChampEnErreur(cases.Complement, $"« {cases.Complement} » : 255 caractères au plus."));
        if (codePostal.Length > 32) erreurs.Add(new ChampEnErreur(cases.CodePostal, $"« {cases.CodePostal} » : 32 caractères au plus."));
        if (ville.Length > 255) erreurs.Add(new ChampEnErreur(cases.Ville, $"« {cases.Ville} » : 255 caractères au plus."));
        var modifie = avant is null || ligne != avant.Ligne || complement != avant.Complement || codePostal != avant.CodePostal || ville != avant.Ville;
        return new AdresseSecondaire(avant?.Id, ligne, complement, codePostal, ville, false, modifie);
    }

    /// <summary>Écrit une adresse secondaire dans la transaction du client : retirée si « Supprimer », corrigée si elle existe, sinon ajoutée
    /// (ParDefaut = 0, le type de sa case).</summary>
    private static async Task EcrireSecondaireAsync(GesteEnCours geste, int idClient, CasesSecondaire cases, AdresseSecondaire adresse, CancellationToken ct)
    {
        if (adresse.Supprimer)
            await geste.EcrireAsync("DELETE FROM rec.ClientAdresse WHERE Id = @id", ct, new SqlParameter("@id", adresse.Id!.Value));
        else if (adresse.Id is { } idLigne)
            await geste.EcrireAsync("UPDATE rec.ClientAdresse SET LigneAdresse = @ligne, SuiteAdresse = @complement, CodePostal = @cp, Localite = @ville WHERE Id = @id", ct,
                new SqlParameter("@ligne", adresse.Ligne), new SqlParameter("@complement", (object?)Vide(adresse.Complement) ?? DBNull.Value),
                new SqlParameter("@cp", (object?)Vide(adresse.CodePostal) ?? DBNull.Value), new SqlParameter("@ville", (object?)Vide(adresse.Ville) ?? DBNull.Value),
                new SqlParameter("@id", idLigne));
        else
            await geste.InsererAsync("rec.ClientAdresse", "Id", new Dictionary<string, object?>
            {
                ["IdClient"] = idClient, ["LigneAdresse"] = adresse.Ligne, ["SuiteAdresse"] = Vide(adresse.Complement),
                ["CodePostal"] = Vide(adresse.CodePostal), ["Localite"] = Vide(adresse.Ville), ["ParDefaut"] = false, ["TypeAdresse"] = cases.Type,
            }, ct);
    }

    /// <summary>La trace porte l'adresse secondaire avec la fiche ; une adresse retirée y figure vide.</summary>
    private static Dictionary<string, object?> AvecSecondaire(Dictionary<string, object?> fiche, CasesSecondaire cases, AdresseSecondaire? adresse)
    {
        var copie = new Dictionary<string, object?>(fiche, StringComparer.Ordinal);
        if (adresse is null) return copie;
        copie[cases.Ligne] = adresse.Supprimer ? null : adresse.Ligne;
        copie[cases.Complement] = adresse.Supprimer ? null : Vide(adresse.Complement);
        copie[cases.CodePostal] = adresse.Supprimer ? null : Vide(adresse.CodePostal);
        copie[cases.Ville] = adresse.Supprimer ? null : Vide(adresse.Ville);
        return copie;
    }

    /// <summary>Une valeur vide s'écrit NULL (seule la ligne de l'adresse est obligatoire).</summary>
    private static string? Vide(string texte) => texte.Length == 0 ? null : texte;

    /// <summary>La trace porte l'adresse par défaut avec la fiche ; sans adresse, la fiche seule.</summary>
    private static Dictionary<string, object?> AvecAdresse(Dictionary<string, object?> fiche, AdresseDefaut? adresse)
    {
        var copie = new Dictionary<string, object?>(fiche, StringComparer.Ordinal);
        if (adresse is null) return copie;
        copie[RoutesClients.ChampLigneAdresse] = adresse.Ligne;
        copie[RoutesClients.ChampComplementAdresse] = Vide(adresse.Complement);
        copie[RoutesClients.ChampCodePostal] = Vide(adresse.CodePostal);
        copie[RoutesClients.ChampVille] = Vide(adresse.Ville);
        return copie;
    }
}
