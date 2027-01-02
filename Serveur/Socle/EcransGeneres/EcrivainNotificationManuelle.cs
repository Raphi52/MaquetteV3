using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Notification à un autre greffe » (PROC_NOTIF) : prévenir à la main un autre greffe d'une formalité déjà inscrite (un établissement chez lui, l'ancien siège), avec la lettre, le
/// Kbis et la facture. Lot 32 du plan-30d57fd7, 02/01/2027 ; 9 saisies du greffe depuis 2025. Lignes et choix : LecteurNotificationManuelle.cs.
///
/// SOURCE : le processus NOTIF du moteur VB6 de RIG v2 (MODELE_PROCESSUS 1254 de RIG_DEV) :
///   - LA FORMALITÉ : une inscription déjà au dossier ; la demande neuve vise cette action, jamais une action neuve (9 sur 9) ; ses numéros : « chronologique-dépôt » ;
///   - LA NOTIFICATION (ULT_9NOTIFXMAN.cls:115-167, :313) : le greffe, sa qualité, le type, l'annonce à la date d'effet du premier évènement de la formalité, le client facturé pour
///     mandataire ; état 2 (à envoyer) si le greffe échange par fichier, vide sinon ; son règlement : en compte, sinon par lettre-chèque (« Lettres-chèques des notifications ») ;
///   - LA FACTURE (ULT_ADD_NOTIFX.cls, TarifNotif) : le titre NOTIFRCS au nom de l'entreprise, puis l'émolument et le débours du type (<see cref="Articles"/>) ;
///   - LES ÉDITIONS : la facture FACT_3_IMP et le Kbis KBISXML_1_PDF, au client ; la lettre ANOTIF_1_IMP (règle NOTIF_IG), « Ne pas imprimer » : elle part avec la notification.
/// RIEN NE PART D'ICI : la ligne attend NotificationsEmises.cs, éteint par défaut.
/// ÉCART NOMMÉ : un greffe par saisie. RIG v2 en permettait plusieurs ; les 9 saisies n'en ont qu'un.
/// </summary>
internal sealed class EcrivainNotificationManuelle : IEcrivainEcran
{
    public string Procedure => "PROC_NOTIF";
    public string Ecran => "Notification à un autre greffe";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    /// <summary>Le code du processus de RIG v2.</summary>
    internal const string Code = "NOTIF";

    /// <summary>Les étapes et leurs champs, au mot près du descripteur (Pont/EcransGeneres/NotificationGreffe.cs).</summary>
    internal const string EtapeDossier = "Dossier RCS", ChampGestion = "Numéro de gestion", ChampFormalite = "Formalité à notifier",
                          EtapeNotification = "Notification", ChampGreffe = "Greffe à prévenir", ChampQualite = "Qualité de ce greffe", ChampType = "Type de notification", ChampAnnonce = "Évènement annoncé",
                          ChampCommentaire = "Commentaire", ChampCheque = "Chèque du client à l'ordre du greffe prévenu";

    // Les greffes qui échangent les notifications du registre sans celles des procédures collectives (les tribunaux judiciaires d'Alsace-Moselle) : la base V3 ne reprend de CODE_GREFFE
    // que R_CODEGREFFE_EDI_NOTIF_PC (ref.Greffe.ANotificationEdiPc). RIG_DEV, 02/01/2027 : R_CODEGREFFE_EDI_NOTIF n'en diffère, oui contre non, que sur eux.
    private static readonly string[] EdiDuRegistreSeul = ["5751", "5752", "5753", "6751", "6851", "6852"];

    private sealed record Formalite(int IdAction, string Chrono, string? Depot, string? Annonce, DateTime? DateEffet, bool Notifiable);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => CreationV2.Saisi(geste, etape, champ);
        var erreurs = new List<ChampEnErreur>();
        void Rouge(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));

        // ------------------------------------------------ LA NOTIFICATION
        string Choisi(string champ) => S(EtapeNotification, champ).ToUpperInvariant();
        var (greffe, qualite, type, annonce) = (Choisi(ChampGreffe), Choisi(ChampQualite), Choisi(ChampType), Choisi(ChampAnnonce));
        foreach (var (champ, valeur) in new[] { (ChampGreffe, greffe), (ChampQualite, qualite), (ChampType, type) })
            if (valeur.Length == 0) Rouge(EtapeNotification, champ, CreationV2.Obligatoire(champ));
        var (nomGreffe, edi) = ("", false);
        if (greffe.Length > 0)
        {
            await using (var r = await geste.LireAsync("SELECT COALESCE(NULLIF(RTRIM(Libelle), ''), Code), ANotificationEdiPc FROM ref.Greffe WHERE Code = @c AND EstActif = 1", ct, new SqlParameter("@c", greffe)))
                if (await r.ReadAsync(ct)) (nomGreffe, edi) = (r.GetString(0), r.GetBoolean(1) || EdiDuRegistreSeul.Contains(greffe));
            if (nomGreffe.Length == 0) Rouge(EtapeNotification, ChampGreffe, $"Le greffe « {greffe} » n'existe pas.");
            else if (greffe == (await BodaccV2.CodeGreffeAsync(geste, ct))?.Trim()) Rouge(EtapeNotification, ChampGreffe, "C'est votre greffe : choisissez celui à prévenir.");
        }
        if (qualite.Length > 0 && EvenementsNotifiables.Destinataires.All(d => d.Code != qualite)) Rouge(EtapeNotification, ChampQualite, $"« {qualite} » n'est pas une qualité de greffe.");
        if (type.Length > 0)
            await using (var r = await geste.LireAsync("SELECT 1 FROM edi.TypeNotification WHERE Code = @t AND EstActif = 1", ct, new SqlParameter("@t", type)))
                if (!await r.ReadAsync(ct)) Rouge(EtapeNotification, ChampType, $"Le type de notification « {type} » n'existe pas.");
        if (annonce.Length > 0 && !EvenementsNotifiables.Annonces.ContainsKey(annonce)) Rouge(EtapeNotification, ChampAnnonce, $"L'évènement « {annonce} » n'existe pas.");

        // ------------------------------------------------ LA FORMALITÉ
        var (gestion, chrono) = (S(EtapeDossier, ChampGestion), S(EtapeDossier, ChampFormalite));
        DepotsRcsV2.EntiteRcs? dossier = null;
        Formalite? formalite = null;
        if (gestion.Length == 0) Rouge(EtapeDossier, ChampGestion, CreationV2.Obligatoire(ChampGestion));
        else if ((dossier = await DepotsRcsV2.TrouverAsync(geste, gestion, ct)) is not { EstDossier: true }) Rouge(EtapeDossier, ChampGestion, $"Aucun dossier RCS ne porte « {gestion} » dans ce greffe.");
        else if (chrono.Length == 0) Rouge(EtapeDossier, ChampFormalite, CreationV2.Obligatoire(ChampFormalite));
        else if ((formalite = await FormaliteAsync(geste, dossier.Id, chrono, qualite, type, ct)) is null) Rouge(EtapeDossier, ChampFormalite, $"Ce dossier n'a pas de formalité « {chrono} ».");
        // ULT_9NOTIFXMAN.cls : « L'évènement choisi ne provoque pas de notification ».
        else if (!formalite.Notifiable) Rouge(EtapeDossier, ChampFormalite, $"Aucun évènement de la formalité {formalite.Chrono} ne se notifie à un autre greffe.");
        else if (annonce.Length == 0 && type.Length > 0 && qualite.Length > 0)
        {
            annonce = formalite.Annonce ?? "";
            if (annonce.Length > 0) geste.Proposer(EtapeNotification, ChampAnnonce, annonce);
            else Rouge(EtapeNotification, ChampAnnonce, CreationV2.Obligatoire(ChampAnnonce));
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // ------------------------------------------------ LA FACTURE, préparée avant toute écriture
        var cheque = EditionsRcsV2.Coche(S(EtapeNotification, ChampCheque));
        var (facturation, refusFacturation) = await FacturationV2.PreparerAsync(geste, dossier, Code, Articles(type, greffe, cheque, dossier!.Designation), geste.Maintenant, false, ct);
        if (facturation is null) return refusFacturation!;

        // ------------------------------------------------ LES ÉCRITURES
        var affaire = await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant }, ct);
        var (demande, refusDemande) = await DemandeClotureeV2.EcrireAsync(geste, Code, null, affaire, ct, modeArrivee: "PTT");
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        await DemandesRcs.LierAsync(geste, demande.Id, ct, ("IdDossier", dossier.IdDossier), ("IdAction", formalite!.IdAction));
        await geste.EcrireAsync("UPDATE rcs.Demande SET NumeroIndicatif = @g WHERE Id = @d", ct, new SqlParameter("@g", dossier.Numero), new SqlParameter("@d", demande.Id));
        await FormaliteOfficeV2.NumerosDeLaDemandeAsync(geste, demande.Id, formalite.Chrono, ct, formalite.Depot);
        var (facture, idClientCree, refusFacture) = await FacturationV2.EcrireAsync(geste, facturation, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, affaire), ct);
        if (facture is null) return IssueGeste.Refuser(refusFacture!);
        await DemandesRcs.DemandeurAsync(geste, demande.Id, facture.Facture.Client, ct);
        var notification = await NotifierAsync(geste, new Notifiee(formalite, dossier.IdDossier, demande.Id, greffe, qualite, type, annonce, edi, cheque, facture.Facture.Client), ct);

        var (client, compte) = (await EcrivainParaphes.DestinataireClientAsync(geste, facture.Facture.Client, ct), await DemandesRcs.CompteAsync(geste, ct));
        await LignesEditionV2.AjouterAsync(geste, demande.Id, "FACT_3_IMP", 1, null, "sceau-et-signature", ct, rectoVerso: true, idDestinataire: client, idCompte: compte);
        await LignesEditionV2.AjouterAsync(geste, demande.Id, "KBISXML_1_PDF", 1, null, "sceau-et-signature", ct, bac: "SB", rectoVerso: true, idDestinataire: client, idCompte: compte);
        var interne = await EditionsALaDemande.DestinataireAsync(geste, new Dictionary<string, object?>
        {
            ["Nom"] = "Document interne", ["ComplementNom"] = "Ne pas imprimer", ["BlocAdresse"] = "Document interne|Ne pas imprimer|   | - |", ["EstAdresseLibre"] = true, ["TypeAdresse"] = "I",
        }, ct);
        await LignesEditionV2.AjouterAsync(geste, demande.Id, EcrivainImmatriculation.EditionNotification, 1, null, "sceau-et-signature", ct, idDestinataire: interne, idCompte: compte, regleDestinataire: "NOTIF_IG");

        return IssueGeste.Ecrit($"{dossier.Designation} notifié au greffe de {nomGreffe} ({EvenementsNotifiables.Annonces[annonce]}, formalité {formalite.Chrono}) : demande {demande.Numero} validée ; {facture.Message()} ; " +
                                $"{(edi ? "la notification attend l'échange entre greffes" : "ce greffe n'échange pas par fichier, la lettre est à lui envoyer")} ; éditions mises dans la file : facture, Kbis, lettre de notification.",
            [demande.Id.ToString(CultureInfo.InvariantCulture)],
        [
            new TraceGeste("demande", $"la notification de {dossier.Designation} au greffe {greffe}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Demande = demande.Numero, Notification = notification, Greffe = greffe, Type = type, Evenement = annonce, Formalite = formalite.Chrono, Facture = facture.Facture.Numero }),
            .. facture.Traces(idClientCree),
        ]);
    }

    /// <summary>
    /// Ce que RIG v2 facture (ULT_ADD_NOTIFX.cls, TarifNotif), en codes de la période 21 que FacturationV2 passe au tarif du jour : le titre, puis la notification 46 (immatriculation) ou
    /// 47 (modification, radiation) et son débours 48 ou 49. Le client qui paie le greffe prévenu par chèque ne doit plus la notification. Conforme aux 9 saisies du greffe.
    /// </summary>
    internal static IReadOnlyList<FacturationV2.ArticleDemande> Articles(string type, string greffe, bool cheque, string designation)
    {
        var codes = type switch
        {
            "PI2" or "PR2" or "PM1" or "PTM" or "PTP" or "PEH" => new List<string> { "46", "48" },
            "MI2" or "MM2" or "MR2" or "MM1" or "MTM" or "MTP" or "MEH" or "STM" => ["47", "49"],
            "MR1" or "MTS" or "STS" => ["49"],
            "PTS" => ["48"],
            "PM2" => ["46"],
            _ => [],
        };
        // Un greffe d'outre-mer.
        if (type is "PM2" or "PR1" && string.CompareOrdinal(greffe, "9700") >= 0) codes.Add("48");
        if (cheque) codes.RemoveAll(c => c is "46" or "47");
        return [new("21-NOTIFRCS", 1, designation) { TraiterCodeTitre = false }, .. codes.Select(c => new FacturationV2.ArticleDemande($"21-{c}", 1))];
    }

    /// <summary>La formalité <paramref name="chrono"/> du dossier : son action, son dépôt, l'annonce que provoque son premier évènement notifiable, la date d'effet du tout premier.</summary>
    private static async Task<Formalite?> FormaliteAsync(GesteEnCours geste, int dossier, string chrono, string qualite, string type, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT a.Id, i.NumeroChrono, p.NumeroDepot, e.TypeEvenement, e.DateEffet
            FROM rcs.Action AS a JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre LEFT JOIN rcs.Depot AS p ON p.Id = a.IdDepot LEFT JOIN rcs.EvenementRegistre AS e ON e.IdAction = a.Id
            WHERE a.IdDossier = @d AND i.NumeroChrono = @n ORDER BY a.Id DESC, e.Ordre, e.Id
            """, ct, new SqlParameter("@d", dossier), new SqlParameter("@n", chrono));
        Formalite? f = null;
        while (await r.ReadAsync(ct))
        {
            if (f is not null && f.IdAction != r.GetInt32(0)) break;
            f ??= new Formalite(r.GetInt32(0), r.GetString(1).Trim(), r.IsDBNull(2) ? null : r.GetString(2).Trim(), null, r.IsDBNull(4) ? null : r.GetDateTime(4), false);
            if (!f.Notifiable && !r.IsDBNull(3) && EvenementsNotifiables.Annonce(r.GetString(3), qualite, type) is { } annonce) f = f with { Annonce = annonce, Notifiable = true };
        }
        return f;
    }

    private sealed record Notifiee(Formalite Formalite, int IdDossier, int IdDemande, string Greffe, string Qualite, string Type, string Annonce, bool Edi, bool Cheque, int Client);

    /// <summary>La notification et son annonce ; rend son numéro. Le mandataire est le client facturé, comme RIG v2 : c'est à lui que le greffe prévenu répond.</summary>
    private static async Task<int> NotifierAsync(GesteEnCours geste, Notifiee n, CancellationToken ct)
    {
        // Jamais par lettre-chèque : le client a réglé l'autre greffe par chèque, l'entreprise est un micro-entrepreneur, ou ce greffe échange par fichier et il est un client en compte.
        var reglement = n.Cheque ? "AReglerEdi" : "ARegler";
        await using (var r = await geste.LireAsync("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM rcs.Dossier WHERE Id = @s AND EstAutoEntrepreneur = 1) THEN 1
                        WHEN @edi = 1 AND EXISTS (SELECT 1 FROM fac.ClientNomme WHERE CodeGreffe = @g AND Groupe = 'GR' AND Statut = 'A' AND Type = 'C') THEN 1 ELSE 0 END
            """, ct, new SqlParameter("@s", n.IdDossier), new SqlParameter("@edi", n.Edi), new SqlParameter("@g", n.Greffe)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) == 1) reglement = "AReglerEdi";

        var (civilite, nom, prenom) = ("", "", "");
        await using (var r = await geste.LireAsync("SELECT Civilite, Nom, Prenom FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", n.Client)))
            if (await r.ReadAsync(ct)) (civilite, nom, prenom) = (FormeLigne.Texte(r, "Civilite").Trim(), FormeLigne.Texte(r, "Nom").Trim(), FormeLigne.Texte(r, "Prenom").Trim());
        // MandataireNotification (ULT_9NOTIFXMAN.cls) : un prénom fait une personne physique, « MR NOM Prénom » ; tout le reste est « PM ».
        var physique = prenom.Length > 0;
        static object? Court(string t, int max) => t.Length == 0 ? null : t.Length > max ? t[..max] : t;
        var id = await geste.InsererAsync("edi.NotificationGreffe", "Id", new Dictionary<string, object?>
        {
            ["Domaine"] = "Rcs", ["TypeNotification"] = n.Type, ["CodeGreffe"] = n.Greffe, ["TypeDestinataire"] = n.Qualite, ["Etat"] = n.Edi ? "2" : null, ["IdAction"] = n.Formalite.IdAction,
            ["IdDossier"] = n.IdDossier, ["IdDemande"] = n.IdDemande, ["Commentaire"] = Court(CreationV2.Saisi(geste, EtapeNotification, ChampCommentaire), 4000), ["CreeLe"] = geste.Maintenant, ["Reglement"] = reglement,
            ["Mandataire"] = Court(physique ? $"{civilite} {nom} {prenom}".Trim() : nom, 500), ["CiviliteMandataire"] = physique ? Court(civilite, 7) : "PM", ["NomMandataire"] = physique ? Court(nom, 70) : null, ["PrenomMandataire"] = physique ? Court(prenom, 70) : null,
            ["IdAdresseMandataire"] = (await FacturationV2.AdresseClientAsync(geste, n.Client, ct))?.IdAdresse, ["DestinatairePaiement"] = n.Cheque ? "M" : "G",
        }, ct);
        await geste.InsererAsync("edi.NotificationObjet", "Id", new Dictionary<string, object?> { ["IdNotificationGreffe"] = id, ["Evenement"] = n.Annonce, ["DateEffet"] = n.Formalite.DateEffet }, ct);
        await using var lu = await geste.LireAsync("SELECT Identifiant FROM edi.NotificationGreffe WHERE Id = @i", ct, new SqlParameter("@i", id));
        return await lu.ReadAsync(ct) ? lu.GetInt32(0) : id;
    }
}
