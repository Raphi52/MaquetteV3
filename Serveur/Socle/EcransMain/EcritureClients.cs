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
/// NON REPRIS (nommés, compte rendu du lot 12) : le type de compte PC ou prévention et son lien à la PC (OPE_IDENTIFICATION.cs:114-136,
/// :219-293 : le client créé est un compte standard) ; le mot de passe web (aucune colonne dans la V3, SOC-001 CA08) ; les adresses et
/// les contacts de la fiche (OPE_ADRESSE, OPE_CONTACT : autres opérations) ; la proposition d'un numéro de compte (« Compléter »,
/// :157-168) et le remplissage par une entreprise du registre (:195-212).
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
        foreach (var (champ, colonne, longueur) in Textes)
            if (DemandeClotureeV2.Saisi(geste, champ) is { } v)
            {
                if (v.Length > longueur) return IssueGeste.Refuser($"« {champ} » : {longueur} caractères au plus.");
                apres[colonne] = v.Length == 0 ? null : v;
            }
        if (DemandeClotureeV2.Saisi(geste, RoutesClients.ChampProvision) is { } provision)
        {
            if (provision.Length > 0 && !decimal.TryParse(provision, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                return IssueGeste.Refuser($"« {RoutesClients.ChampProvision} » n'est pas un montant : {provision}.");
            apres["SeuilCompte"] = provision.Length == 0 ? null : decimal.Parse(provision, NumberStyles.Number, CultureInfo.InvariantCulture);
        }
        if (DemandeClotureeV2.Saisi(geste, RoutesClients.ChampReleveFacture) is { } releve) apres["ReleveFacture"] = releve is "1" or "true" or "True" or "oui";
        if (id is null) apres.TryAdd("ReleveFacture", false); // frmClient.frm : Releve_Facture = chkRelFact.Value (décoché = 0), jamais NULL à la création
        string Texte(string c) => apres.GetValueOrDefault(c) as string ?? "";

        // OPE_IDENTIFICATION : les obligatoires, l'état parmi A, B, S (OPE_CRITERES.cs:53-63), le compte et l'abrégé figés.
        foreach (var (champ, colonne) in new[] { (RoutesClients.ChampAbrege, "Abrege"), (RoutesClients.ChampNom, "Nom"), (RoutesClients.ChampGroupe, "Groupe"),
                                                 (RoutesClients.ChampEtat, "Statut") })
            if (Texte(colonne).Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(champ));
        if (Texte("NumeroCompte").Length == 0) return IssueGeste.Refuser("Le numéro du compte est obligatoire");
        // frmClient.frm ValideNumCompte (:5118-5218) : le compte 41100000 est réservé au compte collectif (tout geste) ; à la création, il fait
        // 8 caractères, ne commence pas par 8 (il sort du calcul de TVA) et n'existe pas déjà (rec.Client n'a pas d'index unique sur ce numéro).
        // fix-ok: cause lue dans frmClient.frm (:5118-5218) : la V3 acceptait un numéro de 1 à 15 caractères, le 41100000 et les doublons.
        if (Texte("NumeroCompte") == "41100000")
            return IssueGeste.Refuser("L'usage du compte 41100000 est réservé au compte collectif client. Veuillez saisir un numéro de compte client différent.");
        if (id is null)
        {
            if (Texte("NumeroCompte").Length != 8) return IssueGeste.Refuser("Le champs N° de compte doit obligatoirement être de 8 caractères.");
            if (Texte("NumeroCompte").StartsWith('8'))
                return IssueGeste.Refuser("Les comptes ayant un n° commençant par '8' ne sont pas pris en compte dans le calcul de TVA. Veuillez contacter votre administrateur AMITEL pour créer ce type de compte.");
            await using var doublon = await geste.LireAsync("SELECT TOP (1) Id FROM rec.Client WHERE NumeroCompte = @c", ct, new SqlParameter("@c", Texte("NumeroCompte")));
            if (await doublon.ReadAsync(ct)) return IssueGeste.Refuser("Le numéro de compte saisi existe déjà dans la base de données. Veuillez saisir un numéro différent.");
        }
        if (Texte("Statut") is not ("A" or "B" or "S")) return IssueGeste.Refuser($"État du compte inconnu : « {Texte("Statut")} » (A actif, B bloqué, S en sommeil).");
        if (id is not null && Texte("NumeroCompte") != (avant["NumeroCompte"] as string ?? ""))
            return IssueGeste.Refuser("Le numéro du compte d'un client enregistré ne se modifie pas.");
        if (id is not null && Texte("Abrege") != (avant["Abrege"] as string ?? "") && avant["EtatEdi"] is string edi && edi.Length > 0 && edi != "1")
            return IssueGeste.Refuser("L'abrégé d'un client transmis à Infogreffe ne se modifie pas.");
        if (await DemandeClotureeV2.TableAsync(geste, "v2.CLIENT_GROUPE_REF", ct))
            await using (var r = await geste.LireAsync("SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = @g", ct, new SqlParameter("@g", Texte("Groupe"))))
                if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Le groupe « {Texte("Groupe")} » n'est pas dans la liste des groupes de clients (CLIENT_GROUPE_REF).");
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.Client WHERE Abrege = @a AND (@id IS NULL OR Id <> @id)", ct,
                         new SqlParameter("@a", Texte("Abrege")), new SqlParameter("@id", (object?)id ?? DBNull.Value)))
            if (await r.ReadAsync(ct)) return IssueGeste.Refuser(AbregeDejaPris);

        // Client.Sauve (:482-484) : les valeurs par défaut ; PROC_FCLIENT (:64-67) : la transmission à Infogreffe à refaire.
        // fix-ok: mesure au banc le 28/11/2026 (sonde PROC_GCLIENT, exception remontee) : « KeyNotFoundException : The given key 'ModePaiement'
        // was not present » -- « apres[c] ??= v » LIT l'indexeur d'abord ; un client neuf n'a pas encore ces cles.
        if (apres.GetValueOrDefault("ModePaiement") is null) apres["ModePaiement"] = "CH";
        if (apres.GetValueOrDefault("Civilite") is null) apres["Civilite"] = "PM";
        var changees = colonnes.Where(c => !Equals(apres.GetValueOrDefault(c), avant.GetValueOrDefault(c))).ToList();
        if (id is not null && changees.Count == 0) return IssueGeste.Refuser("Aucune modification : rien n'est enregistré.");
        if ((id is null || changees.Contains("Nom") || changees.Contains("Statut")) && apres["EstComptePc"] is false && Texte("Groupe") != "GR")
            apres["EtatEdi"] = "1";

        var ecrites = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var c in colonnes.Where(c => c != "EstComptePc" || id is null)) ecrites[c] = apres.GetValueOrDefault(c);
        ecrites["DateDerniereModification"] = geste.Maintenant;
        ecrites["IdCompteRattachement"] = geste.Agent.Id;
        string verbe;
        if (id is null)
        {
            // Client.Sauve (:534-560) : le premier solde d'un client en compte, à son utilisateur RIG v2.
            if (await DemandeClotureeV2.UtilisateurV2Async(geste, ct) is not { } utilisateur)
                return IssueGeste.Refuser("Votre compte n'a pas d'identifiant RIG v2 (soc.Compte.IdV2) : le premier solde du client porte son utilisateur. Rien n'est enregistré.");
            ecrites["EstCompteWeb"] = false;
            ecrites["EstComptePc"] = false;
            id = await geste.InsererAsync("rec.Client", "Id", ecrites, ct);
            await geste.InsererAsync("v2.CLIENT_SOLDE", "CLISO_ID_CLISO", new Dictionary<string, object?>
            {
                ["CLISO_DATE_SOLDE"] = new DateTime(geste.Maintenant.Year, geste.Maintenant.Month, 1), ["CLISO_MONTANT"] = 0m,
                ["CLISO_ID_CLIEN"] = id.Value, ["CLISO_ID_UTLST"] = utilisateur,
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

        var abrege = Texte("Abrege");
        var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus,
            verbe == "a cree" ? $"Création de client {abrege}" : $"Modification du client {abrege}", null, ct);
        if (demande is null) return IssueGeste.Refuser(refus!);

        var idTexte = id.Value.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Client {abrege} {(verbe == "a cree" ? "créé" : "modifié")} (demande n°{demande.Numero}).", [idTexte],
            new TraceGeste("client", $"le client {abrege}", idTexte, verbe, verbe == "a cree" ? null : avant, ecrites));
    }
}
