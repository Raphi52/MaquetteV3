using System.Globalization;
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
///     = le compte de l'agent, REC-013 CA02) ; un client « C » hors PC NEUF reçoit un premier solde à 0 au premier jour du mois
///     (:534-560, v2.CLIENT_SOLDE, son utilisateur V2 : soc.Compte.IdV2 ; un agent sans identifiant V2 est refusé, comme
///     EcrivainRelevesClients.cs).
/// COMPTE PC (lot 21 ; frmClient.frm : chkCptePC_Click :1616-1648, m_MAJ_PC :6291-6312) : la case, le numéro de la procédure ou de la
/// prévention, son lien (PRCLL_ID_CLIEN / PREVE_ID_CLIEN) et les payeurs par défaut des factures et ventilations sans payeur. Un compte PC
/// ne reçoit pas de premier solde (txtSolde masqué, :1650-1654).
/// ÉCARTS À LA VB6, nommés : (a) la confirmation du changement de type (chkCptePC_Click) n'est pas posée : la V3 ne demande pas de
/// confirmation par champ ; (b) un abrégé qui n'est pas les 8 derniers caractères du numéro : VB6 propose la correction (:2180-2190), la V3
/// la montre en rouge ; (c) le numéro se saisit tel quel : la mise en forme automatique (ModGeneral.bas:1267, m_AutoCreeNumPC) n'est pas
/// portée ; (d) le groupe PR désigne une prévention : VB6 le teste à l'ouverture (frmClient.frm:2973) et à la sauvegarde (m_MAJ_PC), la V3 le
/// teste partout.
/// ADRESSE PAR DÉFAUT (lot 21, 07/12/2026) : la ligne, le complément, le code postal et la ville de rec.ClientAdresse ParDefaut = 1, celle que la
/// facture prend (EcritureFactures.cs:141). Contrôlée en rouge AVANT toute écriture, écrite dans la transaction du client (type P, comme la
/// principale de frmClient.frm). Pays : non saisi par cette fiche. Lien à rec.Adresse (IdAdresse, le dialogue oAdresse) : non fait, écart nommé.
/// AUTRES ADRESSES (lot 21, même fiche) : la TOQUE (type T) et la BOÎTE GREFFE (type B) de rec.ClientAdresse, ParDefaut = 0, une par type, en LISTE
/// (lvwAdresse, frmClient.frm:1463 « Toq », :1525 « Bg ») : ajout, modification, retrait ; contrôles en rouge, écriture dans la transaction du client.
/// Retirer une ligne supprime l'adresse (cmdAdresse(2)). Les types T et B : GuichetCommandesWeb.cs:74 et :643.
/// CONTACTS (lot 21, 07/12/2026) : la liste entière de rec.ClientContact, éditée dans la fiche (sous-liste SousListe, Pont/EcransGeneres/Descripteur.cs) :
/// une ligne neuve s'ajoute, une ligne se réécrit, une ligne retirée supprime le contact (lvwContacts, frmClient.frm:699 ; ValideContact*, :4894-4975,
/// :6096-6130). COMPLÉTER (lot 21) : le numéro de compte d'un nouveau client se propose à partir du préfixe tapé (cmdCompleteCompte, frmClient.frm:2006),
/// par ICompleteurEcran (EcrivainClientsExpresso.cs) : rien n'est écrit.
/// NON REPRIS (décision, pas un oubli) : le mot de passe web et l'indicateur « client WEB » (chkWeb :1708, cmdGenereMdP :2086 ; aucune colonne de mot de
/// passe dans la V3, SOC-001 CA08 : un secret, décision de l'utilisateur avant tout stockage).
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

    /// <summary>Le numéro de PC d'un compte PC sans procédure reliée (frmClient.frm:5526, « *NA* ») : rien à chercher, rien à relier.</summary>
    public const string SansProcedure = "*NA*";

    /// <summary>Le groupe des comptes reliés à une PRÉVENTION (frmClient.frm:2974, groupe « Préventions » ; tout autre groupe relie une procédure collective).</summary>
    public const string GroupePrevention = "PR";

    /// <summary>Les colonnes d'un contact (rec.ClientContact) : pour chaque libellé de la sous-liste (RoutesClients.ColonnesContacts), sa colonne et sa
    /// longueur maximale. Le dépassement se refuse en rouge AVANT toute écriture (le SQL le refuserait sans dire quel champ). Lot 21 (07/12/2026).</summary>
    public static readonly IReadOnlyDictionary<string, (string Colonne, int Longueur)> ColonnesContact =
        new Dictionary<string, (string Colonne, int Longueur)>(StringComparer.Ordinal)
        {
            ["Nom"] = ("Nom", 100), ["Prénom"] = ("Prenom", 100), ["Fonction"] = ("Fonction", 50), ["Service"] = ("Service", 50),
            ["Téléphone"] = ("Telephone", 20), ["Fax"] = ("Fax", 20), ["Courriel"] = ("Email", 100), ["Portable"] = ("Portable", 20),
        };

    /// <summary>La requête des contacts d'un client (rec.ClientContact) : « Id », puis une colonne par libellé de RoutesClients.ColonnesContacts.
    /// verrou : la lecture précède une écriture de la même transaction (UPDLOCK). Lot 21 (07/12/2026).</summary>
    internal static string SqlContacts(bool verrou)
    {
        var colonnes = string.Join(", ", RoutesClients.ColonnesContacts.Select(l => "c." + ColonnesContact[l].Colonne));
        return $"SELECT c.Id, {colonnes} FROM rec.ClientContact AS c{(verrou ? " WITH (UPDLOCK)" : "")} WHERE c.IdClient = @id ORDER BY c.Id";
    }

    /// <summary>Une ligne de contact lue (SqlContacts) : son Id dans la base et ses cellules, par libellé de colonne.</summary>
    internal static LigneSousListe LigneContact(SqlDataReader r) => new(r.GetInt32(0),
        RoutesClients.ColonnesContacts.ToDictionary(l => l, l => FormeLigne.Texte(r, ColonnesContact[l].Colonne), StringComparer.Ordinal));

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

        var colonnes = Textes.Select(t => t.Colonne).Concat(["SeuilCompte", "ReleveFacture", "Type", "Civilite", "EstComptePc", "EtatEdi"]).ToArray();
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
        // Les AUTRES ADRESSES (la toque et la boîte greffe, rec.ClientAdresse ParDefaut = 0) : la liste entière, lue et contrôlée AVANT toute écriture
        // (frmClient.frm, lvwAdresse : une par type). Lot 21 (07/12/2026) : des champs fixes avant, une liste maintenant (ordre du chef).
        var autresEnBase = id is { } idAutres ? await AutresAdressesEnBaseAsync(geste, idAutres, ct) : new List<LigneSousListe>();
        var autres = AutresAdressesDemandees(geste, autresEnBase, erreurs);
        var autresChangees = autres is not null
            && SousListeEcran.Ecrire(autres, RoutesClients.ColonnesAutresAdresses) != SousListeEcran.Ecrire(autresEnBase, RoutesClients.ColonnesAutresAdresses);
        // Les contacts (rec.ClientContact, frmClient.frm lvwContacts) : la liste entière, lue et contrôlée AVANT toute écriture. Lot 21 (07/12/2026).
        var contactsEnBase = id is { } idContacts ? await ContactsEnBaseAsync(geste, idContacts, ct) : new List<LigneSousListe>();
        var contacts = ContactsDemandes(geste, contactsEnBase, erreurs);
        var contactsChanges = contacts is not null
            && SousListeEcran.Ecrire(contacts, RoutesClients.ColonnesContacts) != SousListeEcran.Ecrire(contactsEnBase, RoutesClients.ColonnesContacts);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // Client.Sauve (:482-484) : les valeurs par défaut ; PROC_FCLIENT (:64-67) : la transmission à Infogreffe à refaire.
        // fix-ok: mesure au banc le 28/11/2026 (sonde PROC_GCLIENT, exception remontee) : « KeyNotFoundException : The given key 'ModePaiement'
        // was not present » -- « apres[c] ??= v » LIT l'indexeur d'abord ; un client neuf n'a pas encore ces cles.
        if (apres.GetValueOrDefault("ModePaiement") is null) apres["ModePaiement"] = "CH";
        if (apres.GetValueOrDefault("Civilite") is null) apres["Civilite"] = "PM";
        var changees = colonnes.Where(c => !Equals(apres.GetValueOrDefault(c), avant.GetValueOrDefault(c))).ToList();
        if (id is not null && changees.Count == 0 && !adresseChangee && !autresChangees && !contactsChanges) return IssueGeste.Refuser("Aucune modification : rien n'est enregistré.");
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
            // Client.Sauve (:534-560) : le premier solde d'un client en compte, à son utilisateur RIG v2. Un compte PC n'en reçoit pas
            // (frmClient.frm:1650-1654 : txtSolde est masqué quand la case « Compte PC » est cochée).
            var utilisateur = estPc ? null : await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
            if (!estPc && utilisateur is null)
                return IssueGeste.Refuser("Votre compte n'a pas d'identifiant RIG v2 (soc.Compte.IdV2) : le premier solde du client porte son utilisateur. Rien n'est enregistré.");
            ecrites["EstCompteWeb"] = false;
            id = await geste.InsererAsync("rec.Client", "Id", ecrites, ct);
            if (utilisateur is { } utilisateurV2)
                await geste.InsererAsync("v2.CLIENT_SOLDE", "CLISO_ID_CLISO", new Dictionary<string, object?>
                {
                    ["CLISO_DATE_SOLDE"] = new DateTime(geste.Maintenant.Year, geste.Maintenant.Month, 1), ["CLISO_MONTANT"] = 0m,
                    ["CLISO_ID_CLIEN"] = id.Value, ["CLISO_ID_UTLST"] = utilisateurV2,
                }, ct);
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

        // Les autres adresses (toque, boîte greffe) et les contacts, dans la transaction du client : la liste demandée remplace celle de la base.
        if (autres is not null) await EcrireAutresAdressesAsync(geste, id.Value, autres, autresEnBase, ct);
        if (contacts is not null) await EcrireContactsAsync(geste, id.Value, contacts, contactsEnBase, ct);

        var abrege = Texte("Abrege");
        var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus,
            verbe == "a cree" ? $"Création de client {abrege}" : $"Modification du client {abrege}", null, ct);
        if (demande is null) return IssueGeste.Refuser(refus!);

        var idTexte = id.Value.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Client {abrege} {(verbe == "a cree" ? "créé" : "modifié")} (demande n°{demande.Numero}).", [idTexte],
            new TraceGeste("client", $"le client {abrege}", idTexte, verbe,
                verbe == "a cree" ? null : AvecContacts(AvecAutres(AvecAdresse(avant, adresseAvant), autres is null ? null : autresEnBase), contacts is null ? null : contactsEnBase),
                AvecContacts(AvecAutres(AvecAdresse(ecrites, adresse), autres), contacts)));
    }

    /// <summary>Une case cochée : « oui », « 1 » ou « true » (la fiche de RIG v2 et la liste la passent ainsi).</summary>
    internal static bool EstOui(string valeur) => valeur.Trim().ToLowerInvariant() is "oui" or "1" or "true";

    /// <summary>La procédure (groupe autre que PR) ou la prévention (PR) reliée au client, « *NA* » si elle n'a pas de numéro ; null si le client
    /// n'en a aucune (frmClient.frm:5517-5528, à l'ouverture de la fiche).</summary>
    internal static async Task<string?> NumeroPcLieAsync(GesteEnCours geste, int idClient, string groupe, CancellationToken ct)
    {
        var sql = groupe == GroupePrevention
            ? "SELECT TOP (1) ISNULL(PREVE_NUM_PRV, '') FROM v2.PREVENTION WHERE PREVE_ID_CLIEN = @id"
            : "SELECT TOP (1) ISNULL(PRCLL_NUM_PC, '') FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_CLIEN = @id";
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@id", idClient));
        if (!await r.ReadAsync(ct)) return null;
        var numero = r.GetString(0).Trim();
        return numero.Length == 0 ? SansProcedure : numero;
    }

    /// <summary>La procédure (ou la prévention, groupe PR) de ce numéro, avec son client ; null si elle n'existe pas (frmClient.frm:2974-2987).</summary>
    internal static async Task<ProcedureDuClient?> ProcedureDuNumeroAsync(GesteEnCours geste, string numero, string groupe, CancellationToken ct)
    {
        var sql = groupe == GroupePrevention
            ? "SELECT p.PREVE_ID_CLIEN, ISNULL(c.Abrege, ''), ISNULL(c.NumeroCompte, '') FROM v2.PREVENTION AS p LEFT JOIN rec.Client AS c ON c.Id = p.PREVE_ID_CLIEN WHERE p.PREVE_NUM_PRV = @numero"
            : "SELECT p.PRCLL_ID_CLIEN, ISNULL(c.Abrege, ''), ISNULL(c.NumeroCompte, '') FROM v2.PROCEDURE_COLLECTIVE AS p LEFT JOIN rec.Client AS c ON c.Id = p.PRCLL_ID_CLIEN WHERE p.PRCLL_NUM_PC = @numero";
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
            await geste.EcrireAsync("UPDATE v2.PREVENTION SET PREVE_ID_CLIEN = @client WHERE PREVE_NUM_PRV = @numero", ct,
                new SqlParameter("@client", idClient), new SqlParameter("@numero", numero));
        else
            await geste.EcrireAsync("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_CLIEN = @client WHERE PRCLL_NUM_PC = @numero", ct,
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

    /// <summary>Les contacts du client dans la base, verrouillés pour la transaction (SqlContacts) : ce que la liste demandée remplace. Lot 21 (07/12/2026).</summary>
    private static async Task<List<LigneSousListe>> ContactsEnBaseAsync(GesteEnCours geste, int idClient, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(SqlContacts(verrou: true), ct, new SqlParameter("@id", idClient));
        var lignes = new List<LigneSousListe>();
        while (await r.ReadAsync(ct)) lignes.Add(LigneContact(r));
        return lignes;
    }

    /// <summary>La liste des contacts que la fiche demande : null si le geste ne la porte pas (rien à faire). Sinon ses lignes, contrôlées en rouge AVANT
    /// toute écriture : une ligne sans nom, prénom ni moyen de contact se refuse (frmClient.frm, cmdAddContact « Ajout impossible »), un Id qui n'est pas
    /// un contact de CE client, une cellule plus longue que sa colonne. Une valeur illisible se refuse : rien ne se devine. Lot 21 (07/12/2026).</summary>
    private static IReadOnlyList<LigneSousListe>? ContactsDemandes(GesteEnCours geste, IReadOnlyList<LigneSousListe> enBase, List<ChampEnErreur> erreurs)
    {
        // Lue par son libellé nu, comme les autres champs de la fiche (EcrivainClientsExpresso.FicheAsync ne transmet que les libellés nus).
        if (DemandeClotureeV2.Saisi(geste, RoutesClients.ChampContacts) is not { } valeur) return null;
        IReadOnlyList<LigneSousListe>? lignes = valeur.Trim().Length == 0
            ? new List<LigneSousListe>()
            : SousListeEcran.Lire(valeur, RoutesClients.ColonnesContacts);
        if (lignes is null)
        {
            erreurs.Add(new ChampEnErreur(GesteEcran.Cle(RoutesClients.SectionContacts, RoutesClients.ChampContacts),
                "La liste des contacts ne se lit pas : rien n'est enregistré."));
            return null;
        }
        var idsEnBase = enBase.Select(l => l.Id).ToHashSet();
        string[] moyens = ["Nom", "Prénom", "Téléphone", "Fax", "Courriel", "Portable"];
        for (var i = 0; i < lignes.Count; i++)
        {
            var ligne = lignes[i];
            var rang = i + 1;
            ChampEnErreur Cellule(string colonne, string message) =>
                new(GesteEcran.Cle(RoutesClients.SectionContacts, $"{RoutesClients.ChampContacts} › {rang} › {colonne}"), message);
            if (ligne.Id is { } idLigne && !idsEnBase.Contains(idLigne))
            {
                erreurs.Add(Cellule("Nom", "Ce contact n'appartient pas à ce client."));
                continue;
            }
            if (!moyens.Any(m => ligne.Cellule(m).Length > 0))
                erreurs.Add(Cellule("Nom", "Aucune donnée obligatoire n'a été saisie pour ce contact : un nom, un prénom ou un moyen de le joindre."));
            foreach (var colonne in RoutesClients.ColonnesContacts)
                if (ligne.Cellule(colonne).Length > ColonnesContact[colonne].Longueur)
                    erreurs.Add(Cellule(colonne, $"« {colonne} » ne doit pas dépasser {ColonnesContact[colonne].Longueur} caractères."));
        }
        return lignes;
    }

    /// <summary>Écrit les contacts du client dans la transaction du geste, comme frmClient.frm : une ligne existante se réécrit (ValideContactOldClt,
    /// :4894-4915), une ligne neuve s'insère (ValideContactNewClt, :4955-4975), un contact absent de la liste se supprime (ValideContactOldClt_Suppr,
    /// :6096-6130). Lot 21 (07/12/2026).</summary>
    private static async Task EcrireContactsAsync(GesteEnCours geste, int idClient, IReadOnlyList<LigneSousListe> lignes,
                                                  IReadOnlyList<LigneSousListe> enBase, CancellationToken ct)
    {
        foreach (var supprime in enBase.Where(b => lignes.All(l => l.Id != b.Id)))
            await geste.EcrireAsync("DELETE FROM rec.ClientContact WHERE Id = @id AND IdClient = @client", ct,
                new SqlParameter("@id", supprime.Id!.Value), new SqlParameter("@client", idClient));
        foreach (var ligne in lignes)
        {
            var valeurs = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var colonne in RoutesClients.ColonnesContacts)
                valeurs[ColonnesContact[colonne].Colonne] = (object?)Vide(ligne.Cellule(colonne)) ?? DBNull.Value;
            if (ligne.Id is { } idLigne)
            {
                var colonnes = valeurs.Keys.ToArray();
                await geste.EcrireAsync($"UPDATE rec.ClientContact SET {string.Join(", ", colonnes.Select(c => $"{c} = @{c}"))} " +
                                        "WHERE Id = @id AND IdClient = @client", ct,
                    [.. colonnes.Select(c => new SqlParameter("@" + c, valeurs[c])), new SqlParameter("@id", idLigne), new SqlParameter("@client", idClient)]);
            }
            else
            {
                var neuve = new Dictionary<string, object?>(valeurs, StringComparer.Ordinal) { ["IdClient"] = idClient };
                await geste.InsererAsync("rec.ClientContact", "Id", neuve, ct);
            }
        }
    }

    /// <summary>La trace porte les contacts avec la fiche : chacun en une phrase (nom, prénom, téléphone) ; sans liste, la fiche seule. Lot 21 (07/12/2026).</summary>
    private static Dictionary<string, object?> AvecContacts(Dictionary<string, object?> fiche, IReadOnlyList<LigneSousListe>? lignes)
    {
        var copie = new Dictionary<string, object?>(fiche, StringComparer.Ordinal);
        if (lignes is null) return copie;
        copie[RoutesClients.ChampContacts] = string.Join(" ; ", lignes.Select(l => string.Join(" ", new[] { l.Cellule("Nom"), l.Cellule("Prénom"), l.Cellule("Téléphone") }
            .Where(s => s.Length > 0))));
        return copie;
    }

    /// <summary>Le code TypeAdresse d'une autre adresse, pour son libellé de liste : « Toque » = « T », « Boîte greffe » = « B » (GuichetCommandesWeb.cs:74
    /// et :643) ; null pour un autre libellé. Lot 21 (07/12/2026).</summary>
    private static string? CodeTypeAutreAdresse(string libelle) => libelle switch { "Toque" => "T", "Boîte greffe" => "B", _ => null };

    /// <summary>La requête des autres adresses d'un client (rec.ClientAdresse, ParDefaut = 0) : « Id », le type, puis la ligne, le complément, le code
    /// postal et la ville. verrou : la lecture précède une écriture de la même transaction (UPDLOCK). Lot 21 (07/12/2026).</summary>
    internal static string SqlAutresAdresses(bool verrou) =>
        "SELECT a.Id, a.TypeAdresse, a.LigneAdresse, a.SuiteAdresse, a.CodePostal, a.Localite " +
        $"FROM rec.ClientAdresse AS a{(verrou ? " WITH (UPDLOCK)" : "")} WHERE a.IdClient = @id AND a.ParDefaut = 0 AND a.TypeAdresse IN ('T', 'B') " +
        "ORDER BY a.Id";

    /// <summary>Une autre adresse lue (SqlAutresAdresses) : son Id et ses cellules, le type rendu en libellé de liste (« T » devient « Toque »).</summary>
    internal static LigneSousListe LigneAutreAdresse(SqlDataReader r)
    {
        var code = FormeLigne.Texte(r, "TypeAdresse");
        return new LigneSousListe(r.GetInt32(0), new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Type"] = code switch { "T" => "Toque", "B" => "Boîte greffe", _ => code },
            ["Ligne"] = FormeLigne.Texte(r, "LigneAdresse"), ["Complément"] = FormeLigne.Texte(r, "SuiteAdresse"),
            ["Code postal"] = FormeLigne.Texte(r, "CodePostal"), ["Ville"] = FormeLigne.Texte(r, "Localite"),
        });
    }

    /// <summary>Les autres adresses d'un client dans la base, verrouillées pour la transaction : ce que la liste demandée remplace. Lot 21 (07/12/2026).</summary>
    private static async Task<List<LigneSousListe>> AutresAdressesEnBaseAsync(GesteEnCours geste, int idClient, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(SqlAutresAdresses(verrou: true), ct, new SqlParameter("@id", idClient));
        var lignes = new List<LigneSousListe>();
        while (await r.ReadAsync(ct)) lignes.Add(LigneAutreAdresse(r));
        return lignes;
    }

    /// <summary>La liste des autres adresses que la fiche demande : null si le geste ne la porte pas. Sinon ses lignes, contrôlées en rouge AVANT toute
    /// écriture : un type (toque ou boîte greffe), une seule adresse par type (frmClient.frm, lvwAdresse), une adresse enregistrée qui ne change pas de
    /// type, une ligne obligatoire (rec.ClientAdresse.LigneAdresse, NOT NULL), des longueurs de la table (255, 255, 32, 255). Une valeur illisible se
    /// refuse : rien ne se devine. Lot 21 (07/12/2026).</summary>
    private static IReadOnlyList<LigneSousListe>? AutresAdressesDemandees(GesteEnCours geste, IReadOnlyList<LigneSousListe> enBase, List<ChampEnErreur> erreurs)
    {
        // Lue par son libellé nu, comme les autres champs de la fiche : EcrivainClientsExpresso.FicheAsync ne transmet que les libellés nus.
        if (DemandeClotureeV2.Saisi(geste, RoutesClients.ChampAutresAdresses) is not { } valeur) return null;
        IReadOnlyList<LigneSousListe>? lignes = valeur.Trim().Length == 0
            ? new List<LigneSousListe>()
            : SousListeEcran.Lire(valeur, RoutesClients.ColonnesAutresAdresses);
        if (lignes is null)
        {
            erreurs.Add(new ChampEnErreur(GesteEcran.Cle(RoutesClients.SectionAutresAdresses, RoutesClients.ChampAutresAdresses),
                "La liste des autres adresses ne se lit pas : rien n'est enregistré."));
            return null;
        }
        var typeEnBase = enBase.ToDictionary(l => l.Id!.Value, l => l.Cellule("Type"));
        var typesVus = new HashSet<string>(StringComparer.Ordinal);
        (string Colonne, int Longueur)[] longueurs = [("Ligne", 255), ("Complément", 255), ("Code postal", 32), ("Ville", 255)];
        for (var i = 0; i < lignes.Count; i++)
        {
            var ligne = lignes[i];
            var rang = i + 1;
            ChampEnErreur Cellule(string colonne, string message) =>
                new(GesteEcran.Cle(RoutesClients.SectionAutresAdresses, $"{RoutesClients.ChampAutresAdresses} › {rang} › {colonne}"), message);
            var type = ligne.Cellule("Type");
            if (CodeTypeAutreAdresse(type) is null)
            {
                erreurs.Add(Cellule("Type", "Choisissez une toque ou une boîte greffe."));
                continue;
            }
            if (ligne.Id is { } idLigne && !typeEnBase.ContainsKey(idLigne))
            {
                erreurs.Add(Cellule("Type", "Cette adresse n'appartient pas à ce client."));
                continue;
            }
            if (ligne.Id is not null && typeEnBase[ligne.Id.Value] != type)
            {
                erreurs.Add(Cellule("Type", "Le type d'une adresse enregistrée ne se modifie pas : retirez-la, puis ajoutez l'autre type."));
                continue;
            }
            if (!typesVus.Add(type))
                erreurs.Add(Cellule("Type", $"Ce client a déjà une {type.ToLowerInvariant()} : une seule par type."));
            if (ligne.Cellule("Ligne").Length == 0)
                erreurs.Add(Cellule("Ligne", "« Ligne » est obligatoire : pour retirer une adresse, retirez sa ligne."));
            foreach (var (colonne, longueur) in longueurs)
                if (ligne.Cellule(colonne).Length > longueur)
                    erreurs.Add(Cellule(colonne, $"« {colonne} » : {longueur} caractères au plus."));
        }
        return lignes;
    }

    /// <summary>Écrit les autres adresses du client dans la transaction du geste, comme frmClient.frm : une ligne retirée de la liste supprime son
    /// adresse, une ligne existante se réécrit, une ligne neuve s'insère (ParDefaut = 0, son type). Lot 21 (07/12/2026).</summary>
    private static async Task EcrireAutresAdressesAsync(GesteEnCours geste, int idClient, IReadOnlyList<LigneSousListe> lignes,
                                                        IReadOnlyList<LigneSousListe> enBase, CancellationToken ct)
    {
        foreach (var retiree in enBase.Where(b => lignes.All(l => l.Id != b.Id)))
            await geste.EcrireAsync("DELETE FROM rec.ClientAdresse WHERE Id = @id AND IdClient = @client AND ParDefaut = 0", ct,
                new SqlParameter("@id", retiree.Id!.Value), new SqlParameter("@client", idClient));
        foreach (var ligne in lignes)
        {
            if (ligne.Id is { } idLigne)
                await geste.EcrireAsync("UPDATE rec.ClientAdresse SET LigneAdresse = @ligne, SuiteAdresse = @complement, CodePostal = @cp, Localite = @ville " +
                                        "WHERE Id = @id AND IdClient = @client AND ParDefaut = 0", ct,
                    new SqlParameter("@ligne", ligne.Cellule("Ligne")), new SqlParameter("@complement", (object?)Vide(ligne.Cellule("Complément")) ?? DBNull.Value),
                    new SqlParameter("@cp", (object?)Vide(ligne.Cellule("Code postal")) ?? DBNull.Value),
                    new SqlParameter("@ville", (object?)Vide(ligne.Cellule("Ville")) ?? DBNull.Value),
                    new SqlParameter("@id", idLigne), new SqlParameter("@client", idClient));
            else
                await geste.InsererAsync("rec.ClientAdresse", "Id", new Dictionary<string, object?>
                {
                    ["IdClient"] = idClient, ["LigneAdresse"] = ligne.Cellule("Ligne"), ["SuiteAdresse"] = Vide(ligne.Cellule("Complément")),
                    ["CodePostal"] = Vide(ligne.Cellule("Code postal")), ["Localite"] = Vide(ligne.Cellule("Ville")), ["ParDefaut"] = false,
                    ["TypeAdresse"] = CodeTypeAutreAdresse(ligne.Cellule("Type")),
                }, ct);
        }
    }

    /// <summary>La trace porte les autres adresses avec la fiche : chacune en une phrase (type, ligne, code postal, ville) ; sans liste, la fiche seule.
    /// Lot 21 (07/12/2026).</summary>
    private static Dictionary<string, object?> AvecAutres(Dictionary<string, object?> fiche, IReadOnlyList<LigneSousListe>? lignes)
    {
        var copie = new Dictionary<string, object?>(fiche, StringComparer.Ordinal);
        if (lignes is null) return copie;
        copie[RoutesClients.ChampAutresAdresses] = string.Join(" ; ", lignes.Select(l => string.Join(" ", new[] { l.Cellule("Type"), l.Cellule("Ligne"), l.Cellule("Code postal"), l.Cellule("Ville") }
            .Where(s => s.Length > 0))));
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
