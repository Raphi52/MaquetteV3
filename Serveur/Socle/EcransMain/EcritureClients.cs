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
/// ADRESSE ET CONTACT PRINCIPAUX (lot 21, 07/12/2026) : FAITS. L'adresse « Pr » de lvwAdresse et le premier contact de lvwContacts, écrits dans
/// rec.ClientAdresse (ParDefaut, type P) et rec.ClientContact, lus par la facturation (FacturationV2.AdresseClientAsync). « Compléter »
/// (cmdCompleteCompte :2006) : FAIT, à la création (NumeroSuivantAsync, proposé dans le champ vide).
/// RESTE, nommé : (a) les AUTRES adresses (types T, B et les autres lignes de lvwAdresse) et les autres contacts : une liste à éditer, que le
/// socle ne sait pas faire dans une fiche (TypeChamp.Tableau est lu seul) ; (b) le lien au référentiel postal rec.Adresse, et la ville déduite du
/// code postal : la base postale MediaPoste (FIC_HEXCOM) n'est pas dans la base V3 (EcrivainIntegrationCreances.cs:62), la ville reste saisie.
/// NON REPRIS (décision à prendre) : le mot de passe web et l'indicateur « client WEB » (chkWeb :1708, cmdGenereMdP :2086) : aucune colonne de
/// mot de passe dans la V3 (SOC-001 CA08) ; un secret, qui exige le signal de l'utilisateur.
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
        // L'ADRESSE et le CONTACT PRINCIPAUX (frmClient.frm, lvwAdresse « Pr » et le premier de lvwContacts) : la fiche ne renvoie que ce qui change
        // (une valeur absente garde la sienne). Leurs contrôles de longueur rejoignent ceux du client : chaque champ fautif passe en rouge.
        var adresseAvant = await LireAdresseAsync(geste, id, ct);
        var contactAvant = await LireContactAsync(geste, id, ct);
        string Saisie(string champ, string actuelle, int longueur)
        {
            if (DemandeClotureeV2.Saisi(geste, champ) is not { } saisi) return actuelle;
            var v = saisi.Trim();
            if (v.Length > longueur) erreurs.Add(new ChampEnErreur(champ, $"« {champ} » : {longueur} caractères au plus."));
            return v;
        }
        var adresseApres = new AdressePrincipale(adresseAvant.Id,
            Saisie(RoutesClients.ChampAdresse, adresseAvant.Ligne, 255), Saisie(RoutesClients.ChampComplement, adresseAvant.Suite, 255),
            Saisie(RoutesClients.ChampCodePostal, adresseAvant.CodePostal, 32), Saisie(RoutesClients.ChampVille, adresseAvant.Ville, 255),
            Saisie(RoutesClients.ChampPays, adresseAvant.Pays, 32));
        var contactApres = new ContactPrincipal(contactAvant.Id,
            Saisie(RoutesClients.ChampNomContact, contactAvant.Nom, 100), Saisie(RoutesClients.ChampPrenomContact, contactAvant.Prenom, 100),
            Saisie(RoutesClients.ChampFonction, contactAvant.Fonction, 50), Saisie(RoutesClients.ChampService, contactAvant.Service, 50),
            Saisie(RoutesClients.ChampTelephoneContact, contactAvant.Telephone, 20), Saisie(RoutesClients.ChampFax, contactAvant.Fax, 20),
            Saisie(RoutesClients.ChampCourrielContact, contactAvant.Email, 100), Saisie(RoutesClients.ChampPortableContact, contactAvant.Portable, 20));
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
        if (erreurs.Count > 0)
        {
            var refusDeChamps = (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]);
            // « Compléter » (frmClient.frm:2006-2044, cmdCompleteCompte) : un compte neuf SANS numéro reçoit le suivant de la série. Le refus rend la
            // proposition, que la fiche pose dans le champ vide, avec le motif en rouge (même forme que EcrivainImmatriculation).
            if (id is null && Texte("NumeroCompte").Length == 0)
                return refusDeChamps with { Propositions = new Dictionary<string, string> { [RoutesClients.ChampCompte] = await NumeroSuivantAsync(geste, ct) } };
            return refusDeChamps;
        }

        // Client.Sauve (:482-484) : les valeurs par défaut ; PROC_FCLIENT (:64-67) : la transmission à Infogreffe à refaire.
        // fix-ok: mesure au banc le 28/11/2026 (sonde PROC_GCLIENT, exception remontee) : « KeyNotFoundException : The given key 'ModePaiement'
        // was not present » -- « apres[c] ??= v » LIT l'indexeur d'abord ; un client neuf n'a pas encore ces cles.
        if (apres.GetValueOrDefault("ModePaiement") is null) apres["ModePaiement"] = "CH";
        if (apres.GetValueOrDefault("Civilite") is null) apres["Civilite"] = "PM";
        var changees = colonnes.Where(c => !Equals(apres.GetValueOrDefault(c), avant.GetValueOrDefault(c))).ToList();
        // Une adresse ou un contact modifiés comptent comme la fiche : « Aucune modification » ne vaut que si rien ne change, client compris.
        if (id is not null && changees.Count == 0 && adresseApres == adresseAvant && contactApres == contactAvant)
            return IssueGeste.Refuser("Aucune modification : rien n'est enregistré.");
        if ((id is null || changees.Contains("Nom") || changees.Contains("Statut")) && apres["EstComptePc"] is false && Texte("Groupe") != "GR")
            apres["EtatEdi"] = "1";

        var ecrites = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var c in colonnes) ecrites[c] = apres.GetValueOrDefault(c);
        ecrites["DateDerniereModification"] = geste.Maintenant;
        ecrites["IdCompteRattachement"] = geste.Agent.Id;
        string verbe;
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
        else
        {
            var modifiees = ecrites.Keys.Where(c => c is "DateDerniereModification" or "IdCompteRattachement" || !Equals(ecrites[c], avant.GetValueOrDefault(c))).ToArray();
            await geste.EcrireAsync($"UPDATE rec.Client SET {string.Join(", ", modifiees.Select(c => $"{c} = @{c}"))} WHERE Id = @id", ct,
                [.. modifiees.Select(c => new SqlParameter("@" + c, ecrites[c] ?? DBNull.Value)), new SqlParameter("@id", id.Value)]);
            verbe = "a modifie";
        }

        // L'adresse et le contact PRINCIPAUX : écrits seulement s'ils changent (le client neuf a son identifiant depuis son insertion).
        await EcrireAdresseAsync(geste, id.Value, adresseAvant, adresseApres, ct);
        await EcrireContactAsync(geste, id.Value, contactAvant, contactApres, ct);

        // m_MAJ_PC (frmClient.frm:6291-6312) : la procédure ou la prévention saisie se relie au client, une fois, à la création ou au passage en compte PC.
        if (estPc && pcLie is null && numeroPc.Length > 0 && numeroPc != SansProcedure)
            await LierProcedureAsync(geste, id.Value, numeroPc, Texte("Groupe"), ct);

        var abrege = Texte("Abrege");
        var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus,
            verbe == "a cree" ? $"Création de client {abrege}" : $"Modification du client {abrege}", null, ct);
        if (demande is null) return IssueGeste.Refuser(refus!);

        var idTexte = id.Value.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Client {abrege} {(verbe == "a cree" ? "créé" : "modifié")} (demande n°{demande.Numero}).", [idTexte],
            new TraceGeste("client", $"le client {abrege}", idTexte, verbe, verbe == "a cree" ? null : avant, ecrites));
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

    /// <summary>Le numéro que « Compléter » propose à un compte neuf SANS numéro (frmClient.frm:2006-2044, cmdCompleteCompte) : le plus grand numéro de
    /// client, plus un ; « 00000 » s'il n'en existe aucun. ÉCARTS À LA VB6, nommés : (a) la VB6 complète la saisie tapée (LIKE saisie%) ; la fiche ne
    /// pose une valeur que dans un champ VIDE, donc la V3 propose sans préfixe ; (b) le compte d'attente (CompteClientAttente, 99999999) n'entre pas
    /// dans le calcul : la VB6 proposerait 100000000 dans une base qui le porte. VB6 trie les numéros en texte puis les convertit (CLng) : la V3 les
    /// trie en nombre et ignore ceux qui ne sont pas numériques (même résultat pour des numéros de même longueur).</summary>
    internal static async Task<string> NumeroSuivantAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) LTRIM(RTRIM(NumeroCompte)) FROM rec.Client
            WHERE Type = 'C' AND LEN(LTRIM(RTRIM(NumeroCompte))) BETWEEN 1 AND 18 AND LTRIM(RTRIM(NumeroCompte)) NOT LIKE '%[^0-9]%'
              AND LTRIM(RTRIM(NumeroCompte)) <> @attente
            ORDER BY CAST(LTRIM(RTRIM(NumeroCompte)) AS bigint) DESC
            """, ct, new SqlParameter("@attente", CompteClientAttente));
        if (!await r.ReadAsync(ct)) return "00000";
        return (long.Parse(r.GetString(0), CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>L'adresse principale d'un client : sa ligne dans rec.ClientAdresse, la première par ParDefaut puis Id, comme la facturation la lit
    /// (FacturationV2.AdresseClientAsync). Id nul et champs vides : le client n'a pas d'adresse.</summary>
    internal sealed record AdressePrincipale(int? Id, string Ligne, string Suite, string CodePostal, string Ville, string Pays)
    {
        /// <summary>Vrai si une de ses valeurs est saisie : une adresse neuve ne s'écrit qu'à ce prix.</summary>
        public bool Renseignee => Ligne.Length + Suite.Length + CodePostal.Length + Ville.Length + Pays.Length > 0;
    }

    /// <summary>Le contact principal d'un client : sa ligne dans rec.ClientContact, la première par Id (CLICO_*).</summary>
    internal sealed record ContactPrincipal(int? Id, string Nom, string Prenom, string Fonction, string Service, string Telephone, string Fax,
        string Email, string Portable)
    {
        /// <summary>Vrai si une de ses valeurs est saisie : un contact neuf ne s'écrit qu'à ce prix.</summary>
        public bool Renseigne => new[] { Nom, Prenom, Fonction, Service, Telephone, Fax, Email, Portable }.Any(v => v.Length > 0);
    }

    private static async Task<AdressePrincipale> LireAdresseAsync(GesteEnCours geste, int? idClient, CancellationToken ct)
    {
        if (idClient is not { } id) return new AdressePrincipale(null, "", "", "", "", "");
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) Id, LigneAdresse, SuiteAdresse, CodePostal, Localite, Pays FROM rec.ClientAdresse
            WHERE IdClient = @id ORDER BY ParDefaut DESC, Id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return new AdressePrincipale(null, "", "", "", "", "");
        return new AdressePrincipale(r.GetInt32(0), TexteLu(r, 1), TexteLu(r, 2), TexteLu(r, 3), TexteLu(r, 4), TexteLu(r, 5));
    }

    private static async Task<ContactPrincipal> LireContactAsync(GesteEnCours geste, int? idClient, CancellationToken ct)
    {
        if (idClient is not { } id) return new ContactPrincipal(null, "", "", "", "", "", "", "", "");
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) Id, Nom, Prenom, Fonction, Service, Telephone, Fax, Email, Portable FROM rec.ClientContact
            WHERE IdClient = @id ORDER BY Id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return new ContactPrincipal(null, "", "", "", "", "", "", "", "");
        return new ContactPrincipal(r.GetInt32(0), TexteLu(r, 1), TexteLu(r, 2), TexteLu(r, 3), TexteLu(r, 4), TexteLu(r, 5), TexteLu(r, 6),
            TexteLu(r, 7), TexteLu(r, 8));
    }

    /// <summary>Une colonne texte lue, sans blancs de fin ; NULL se lit vide.</summary>
    private static string TexteLu(SqlDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i).Trim();

    /// <summary>L'adresse principale : une ligne mise à jour, ou créée (ParDefaut, type P) pour un client qui n'en a pas. Rien ne s'écrit si rien ne change.</summary>
    private static async Task EcrireAdresseAsync(GesteEnCours geste, int idClient, AdressePrincipale avant, AdressePrincipale apres, CancellationToken ct)
    {
        if (apres == avant) return;
        if (avant.Id is { } idAdresse)
        {
            await geste.EcrireAsync("""
                UPDATE rec.ClientAdresse SET LigneAdresse = @ligne, SuiteAdresse = @suite, CodePostal = @codePostal, Localite = @ville, Pays = @pays
                WHERE Id = @id
                """, ct, new SqlParameter("@ligne", apres.Ligne), new SqlParameter("@suite", SansVide(apres.Suite)),
                new SqlParameter("@codePostal", SansVide(apres.CodePostal)), new SqlParameter("@ville", SansVide(apres.Ville)),
                new SqlParameter("@pays", SansVide(apres.Pays)), new SqlParameter("@id", idAdresse));
        }
        else if (apres.Renseignee)
        {
            await geste.InsererAsync("rec.ClientAdresse", "Id", new Dictionary<string, object?>
            {
                ["IdClient"] = idClient, ["LigneAdresse"] = apres.Ligne, ["SuiteAdresse"] = NullSiVide(apres.Suite),
                ["CodePostal"] = NullSiVide(apres.CodePostal), ["Localite"] = NullSiVide(apres.Ville), ["ParDefaut"] = true,
                ["TypeAdresse"] = "P", ["Pays"] = NullSiVide(apres.Pays),
            }, ct);
        }
    }

    /// <summary>Le contact principal : une ligne mise à jour, ou créée pour un client qui n'en a pas. Rien ne s'écrit si rien ne change.</summary>
    private static async Task EcrireContactAsync(GesteEnCours geste, int idClient, ContactPrincipal avant, ContactPrincipal apres, CancellationToken ct)
    {
        if (apres == avant) return;
        if (avant.Id is { } idContact)
        {
            await geste.EcrireAsync("""
                UPDATE rec.ClientContact SET Nom = @nom, Prenom = @prenom, Fonction = @fonction, Service = @service, Telephone = @telephone,
                       Fax = @fax, Email = @email, Portable = @portable
                WHERE Id = @id
                """, ct, new SqlParameter("@nom", SansVide(apres.Nom)), new SqlParameter("@prenom", SansVide(apres.Prenom)),
                new SqlParameter("@fonction", SansVide(apres.Fonction)), new SqlParameter("@service", SansVide(apres.Service)),
                new SqlParameter("@telephone", SansVide(apres.Telephone)), new SqlParameter("@fax", SansVide(apres.Fax)),
                new SqlParameter("@email", SansVide(apres.Email)), new SqlParameter("@portable", SansVide(apres.Portable)),
                new SqlParameter("@id", idContact));
        }
        else if (apres.Renseigne)
        {
            await geste.InsererAsync("rec.ClientContact", "Id", new Dictionary<string, object?>
            {
                ["IdClient"] = idClient, ["Nom"] = NullSiVide(apres.Nom), ["Prenom"] = NullSiVide(apres.Prenom),
                ["Fonction"] = NullSiVide(apres.Fonction), ["Service"] = NullSiVide(apres.Service), ["Telephone"] = NullSiVide(apres.Telephone),
                ["Fax"] = NullSiVide(apres.Fax), ["Email"] = NullSiVide(apres.Email), ["Portable"] = NullSiVide(apres.Portable),
            }, ct);
        }
    }

    /// <summary>Une valeur de colonne : NULL pour un texte vide (la colonne est NULL, comme la V2 la laisse).</summary>
    private static string? NullSiVide(string valeur) => valeur.Length == 0 ? null : valeur;

    /// <summary>Le paramètre SQL d'un texte vide : DBNull, pour une mise à jour qui efface la valeur.</summary>
    private static object SansVide(string valeur) => valeur.Length == 0 ? DBNull.Value : valeur;
}
