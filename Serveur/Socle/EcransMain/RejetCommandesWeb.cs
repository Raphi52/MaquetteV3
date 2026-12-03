using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB) : le geste REJETER une commande, écrit dans la base du greffe, puis la NOTIFICATION du rejet à
/// Infogreffe par courriel. Route POST RoutesTraitementCommandesWeb.Rejeter (ModuleCommandesWeb.cs), jouée dans la transaction et le
/// journal des gestes du socle (GesteFaitMain), le courriel APRÈS la transaction validée. Lot 1 du plan « Commandes web : parité
/// complète avec NéoRIG à jour » (plan-d8defb72, 03/12/2026) ; Mettre en attente et Valider : EcritureCommandesWeb.cs.
///
/// SOURCE : NéoRIG (D:\RIG-V3, branche origin/dev du 02/12/2026, commit 4982f561f, lu sans y toucher) :
///   - le geste : TraiterCommandeWebService.RejeterAsync (src\RIG.Application\Rcs\CommandesWeb\TraiterCommandeWebService.cs:360-378) puis
///     TraiterAsync (:380-555) : le motif normalisé avant toute lecture (:405-406), la commande relue dans la transaction (:417-419,
///     absente : CommandesWebErrors.Introuvable), une saisie au guichet refusée (:424-425, CommandesWebErrors.SaisieAuGuichet), la
///     transition vérifiée (:427-428), l'écriture SOUS CONDITION DE L'ÉTAT LU (:493-507, 0 ligne : TraitementCommandeWebErrors.DejaTraitee),
///     puis la demande (:532-533, CloturerDemandeAsync :562-598) ;
///   - les règles (src\RIG.Domain\Rcs\CommandesWeb\TraitementCommandeWeb.cs) : une commande À TRAITER (A) ou EN ATTENTE (T) se rejette,
///     une commande validée, rejetée ou saisie au guichet (V, R, S) « n'est plus à traiter » (EstAutorisee :62-67, Verifier :70-76) ;
///     l'état cible est Rejetée, R (EtatCible :41-47) ; le motif est OBLIGATOIRE pour un rejet, sans espaces de bord, au plus 500
///     caractères (NormaliserMotif :82-96 ; MotifRejetRequis :142-144, MotifTropLong :146-148) ;
///   - l'écriture (src\RIG.Infrastructure\Persistence\Repositories\CommandeWebTraitementRepository.cs, EnregistrerTraitementAsync
///     :48-64) : CMDWB_ETAT = R, CMDWB_MOTIF = le motif, CMDWB_DATE_TRAITEMENT = maintenant (seule la mise en attente la laisse vide,
///     TraiterCommandeWebService.cs:501), CMDWB_ID_UTLST = l'opérateur (soc.Compte.IdV2, vide s'il n'en a pas, IdentifierOperateurAsync
///     :779-791), CMDWB_DATE_MODIFICATION = maintenant, WHERE CMDWB_ETAT = l'état lu ;
///   - LA DEMANDE : un rejet n'en CRÉE AUCUNE (seule la validation en crée une, :523). Il CLÔT la demande de réception de la commande
///     (CMDWB_ID_DMND), « refusée » (O), et seulement si elle est encore EN COURS (CloturerDemandeAsync :562-598) : absente,
///     DemandeErrors.Introuvable ; d'un autre processus que CMD_WEB (CodeProcessusCommandeWeb.cs:20-28), DemandeAutreProcessus ; plus en
///     cours (la réception de RIG v2 la clôt à la volée), laissée telle quelle ; sinon son nom (NomDemandeCommandeWeb), son auteur et
///     l'opérateur y sont écrits (TracerDemandeAsync, CommandeWebTraitementRepository.cs:127-143), puis elle passe à O et n'est plus en
///     cours (DemandeCycleDeVie.CloturerAsync, src\RIG.Application\Common\Demande\DemandeCycleDeVie.cs:235-277 : état connu, transition
///     permise par MatriceTransitionsDemande.cs, DemandeRepository.MettreAJourEtatAsync :159-177), et sa ligne de rapport ouverte est
///     soldée (CloturerLigneRapportAsync, DemandeRepository.cs:268-281). L'auteur (DMND_NOM_UTILISATEUR) est le nom de l'agent, comme
///     toutes les demandes que la V3 écrit (CreationV2.CreerDemandeAsync) ; NéoRIG y met son login ;
///   - LA NOTIFICATION : NéoRIG publie le rejet une fois enregistré (TraiterCommandeWebService.cs:367-371,
///     src\RIG.Infrastructure\Notifications\Messaging\NotificationRejetCommandeWebRebus.cs) et son service RIG.Email en fait un mail à
///     Infogreffe (src\RIG.Email\Handlers\SendRejetCommandeWebMailHandler.cs, src\RIG.Email\Messages\MailRejetCommandeWeb.cs, gabarits
///     src\RIG.Email\Messages\Templates\RejetCommandeWebMail.html et Ligne.html, Documentation\rig-email-rejet-commande-web.md). La V3 le
///     remet par le SOCLE DES COURRIELS (ServiceCourriels.EnvoyerComposeAsync) : hors production, un .eml dans la boîte de dépôt, jamais
///     un vrai courriel (OptionsCourriels.Decider). La boîte d'Infogreffe et l'expéditeur viennent de la configuration du serveur
///     (<see cref="CleDestinataire"/>, <see cref="CleExpediteur"/> ; NéoRIG : Mail:DestinataireRejetsCommandesWeb et Smtp:From), vides
///     par défaut comme dans NéoRIG (appsettings.json) : le rejet n'est alors pas notifié, et le message le dit.
///     UN ÉCHEC DE NOTIFICATION NE DÉFAIT PAS LE REJET (NotificationRejetCommandeWebTolerante.cs) : NéoRIG le journalise seulement ; la
///     V3 le journalise ET LE DIT dans le message de l'écran (<see cref="NonNotifie"/>).
/// NON REPRIS (nommé) : la LETTRE DE REJET -- NéoRIG ne l'édite pas : sa case « Éditer la lettre de rejet (inactif) » est inactive et
/// masquée (DetailCommandeWebNode.cs:1827-1836 ; Libelles.resx:266-286, Delivrance_LettreRejetExplication : « le rejet d'une commande
/// prévient Infogreffe par email ») ; le rejet d'une commande d'une enveloppe (TraiterLotCommandesWebService.RejeterAsync, lot 6).
/// TRACE : famille « demande », « a modifie ».
/// </summary>
// fix-ok: pas un correctif -- fichier neuf du lot 1 (plan-d8defb72), ecrit en plusieurs passes (lignes citees de NéoRIG verifiees par
// grep -n sur origin/dev, parametres SQL types). Cause de depart mesuree : « Decider Rejeter » etait refuse en base (SansEcriture).
public static class RejetCommandesWeb
{
    /// <summary>TraitementCommandeWebErrors.MotifRejetRequis (TraitementCommandeWeb.cs:142-144), au mot près : rien d'écrit.</summary>
    public const string MotifRejetRequis = "Indiquez le motif du rejet : il est communiqué au demandeur.";

    /// <summary>CommandesWebErrors.SaisieAuGuichet (CommandesWebErrors.cs:71-74), au mot près.</summary>
    public const string SaisieAuGuichet = "Un dossier saisi au guichet ne se traite pas seul ici : cette action n'est pas encore disponible pour lui.";

    /// <summary>DemandeErrors.Introuvable (DemandeErrors.cs:10-12), au mot près.</summary>
    public const string DemandeIntrouvable = "La demande demandée n'existe pas.";

    /// <summary>TraitementCommandeWebErrors.DemandeAutreProcessus (TraitementCommandeWeb.cs:150-153), au mot près.</summary>
    public const string DemandeAutreProcessus = "La demande liée à cette commande appartient à un autre traitement : la commande n'a pas été "
                                              + "traitée. Signalez-la à l'administrateur.";

    /// <summary>DemandeErrors.MiseAJourSansEffet (DemandeErrors.cs:67-72), au mot près.</summary>
    public static string DemandeSansEffet(int id) => string.Format(CultureInfo.InvariantCulture,
        "La demande {0} n'a pas pu être mise à jour : elle a été modifiée ou supprimée par un autre traitement.", id);

    /// <summary>DemandeErrors.EtatInconnu (DemandeErrors.cs:31-36), au mot près.</summary>
    public static string EtatDemandeInconnu(string code) => string.Format(CultureInfo.InvariantCulture,
        "La demande est dans l'état « {0} », que la V3 ne connaît pas. Aucune transition n'est possible depuis cet état.",
        string.IsNullOrWhiteSpace(code) ? "(vide)" : code);

    /// <summary>DemandeErrors.TransitionInterdite (DemandeErrors.cs:74-80) vers Refusée, au mot près.</summary>
    public static string TransitionInterdite(string source) => string.Format(CultureInfo.InvariantCulture,
        "Le passage de l'état « {0} » à l'état « {1} » n'est pas autorisé.", source, DemandeRefusee);

    /// <summary>Traitement_Rejetee de l'écran de NéoRIG (Libelles.resx:841-842).</summary>
    public static string Rejetee(string reference) => $"Commande {reference} rejetée.";

    /// <summary>
    /// Le rejet enregistré mais NON NOTIFIÉ, et sa cause : NéoRIG le journalise (NotificationRejetCommandeWebTolerante.cs:37-40, « Email de
    /// rejet NON envoyé … Le rejet reste enregistré ; le mail est perdu. ») ; la V3 le dit aussi à l'écran.
    /// </summary>
    public static string NonNotifie(string cause) => $"Infogreffe n'est pas prévenu : {cause}. Le rejet reste enregistré ; le courriel est "
                                                    + "perdu, prévenez Infogreffe autrement.";

    /// <summary>Le courriel déposé hors production (OptionsCourriels.Decider) : son destinataire et son fichier.</summary>
    public static string Depose(string destinataire, string? fichier) => $"Le courriel à Infogreffe ({destinataire}) n'est pas remis hors "
                                                                        + $"production : il est rangé dans {fichier}.";

    /// <summary>Le courriel remis au serveur de messagerie.</summary>
    public static string Notifie(string destinataire) => $"Infogreffe en est prévenu par courriel ({destinataire}).";

    /// <summary>La boîte d'Infogreffe qui reçoit les rejets (NéoRIG : Mail:DestinataireRejetsCommandesWeb, MailOptions).</summary>
    public const string CleDestinataire = "Courriels:DestinataireRejetsCommandesWeb";

    /// <summary>L'expéditeur du courriel de rejet (NéoRIG : Smtp:From du service RIG.Email).</summary>
    public const string CleExpediteur = "Courriels:ExpediteurRejetsCommandesWeb";

    /// <summary>Le nom du courriel dans la trace et soc.CourrielEnvoye (NéoRIG : MailTemplate.RejetCommandeWeb).</summary>
    public const string TypeCourriel = "REJET_COMMANDE_WEB";

    /// <summary>L'état « refusée » d'une demande (EtatDemande.Refusee, EtatDemande.cs : « O »).</summary>
    public const string DemandeRefusee = "O";

    /// <summary>Les états de demande que NéoRIG connaît (EtatDemandeConversion.Depuis) ; ceux d'où une demande peut passer à Refusée
    /// (MatriceTransitionsDemande.cs : Qualifiée, Interrompue, En attente, En attente de pièces, Réclamée, Arrivée, Réservée).</summary>
    private static readonly HashSet<string> EtatsDemande = new(StringComparer.Ordinal) { "Q", "V", "W", "X", "A", "N", "R", "I", "T", "O", "Y" };
    private static readonly HashSet<string> EtatsVersRefusee = new(StringComparer.Ordinal) { "Q", "I", "W", "Y", "N", "A", "R" };

    /// <summary>Le motif tel qu'il sera enregistré (NormaliserMotif :82-96) : sans espaces de bord, null s'il est vide.</summary>
    internal static string? Motif(IReadOnlyDictionary<string, string> valeurs)
        => valeurs.TryGetValue(RoutesTraitementCommandesWeb.ChampMotif, out var saisi) && !string.IsNullOrWhiteSpace(saisi) ? saisi.Trim() : null;

    // ------------------------------------------------------------------------------------------------ le rejet, dans la transaction

    /// <summary>Rejette la commande Ids[0] avec le motif saisi (Valeurs[ChampMotif]).</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!int.TryParse(geste.Demande.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser(EcritureCommandesWeb.Introuvable);
        // Le motif d'abord, sans base (TraiterCommandeWebService.cs:405-406) : obligatoire pour un rejet.
        var motif = Motif(geste.Demande.Valeurs);
        if (motif is null) return IssueGeste.Refuser(MotifRejetRequis);
        if (motif.Length > EcritureCommandesWeb.LongueurMaxMotif) return IssueGeste.Refuser(EcritureCommandesWeb.MotifTropLong);

        var operateur = await EcritureCommandesWeb.OperateurAsync(geste, ct);
        string etat, reference, origine;
        DateTime dateCommande;
        int? idDemande;
        await using (var r = await geste.LireAsync("""
            SELECT CMDWB_ETAT, CMDWB_REFERENCE_COMMANDE, CMDWB_ORIGINE, CMDWB_DATE_COMMANDE, CMDWB_ID_DMND
            FROM v2.COMMANDE_WEB WITH (UPDLOCK) WHERE CMDWB_ID_CMDWB = @id
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(EcritureCommandesWeb.Introuvable);
            etat = FormeLigne.Texte(r, "CMDWB_ETAT").Trim();
            reference = FormeLigne.Texte(r, "CMDWB_REFERENCE_COMMANDE").Trim();
            origine = FormeLigne.Texte(r, "CMDWB_ORIGINE").Trim();
            dateCommande = FormeLigne.DateDe(r, "CMDWB_DATE_COMMANDE") ?? geste.Maintenant;
            idDemande = r["CMDWB_ID_DMND"] is DBNull ? null : Convert.ToInt32(r["CMDWB_ID_DMND"], CultureInfo.InvariantCulture);
        }
        // Une saisie au guichet ne se traite pas commande par commande (:424-425), puis la transition (:427-428).
        if (origine == "MAN") return IssueGeste.Refuser(SaisieAuGuichet);
        if (etat is not ("A" or "T")) return IssueGeste.Refuser(EcritureCommandesWeb.DejaTraitee);

        var ecrites = await geste.EcrireAsync("""
            UPDATE v2.COMMANDE_WEB
            SET CMDWB_ETAT = 'R', CMDWB_MOTIF = @motif, CMDWB_DATE_TRAITEMENT = @maintenant, CMDWB_ID_UTLST = @operateur,
                CMDWB_DATE_MODIFICATION = @maintenant
            WHERE CMDWB_ID_CMDWB = @id AND CMDWB_ETAT = @etat
            """, ct,
            new SqlParameter("@motif", motif), new SqlParameter("@operateur", (object?)operateur ?? DBNull.Value),
            new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", id), new SqlParameter("@etat", etat));
        if (ecrites == 0) return IssueGeste.Refuser(EcritureCommandesWeb.DejaTraitee);

        var nomDemande = reference.Length == 0 ? null : EcritureCommandesWeb.NomDemande(origine, reference, dateCommande);
        var (refus, demande) = await CloturerDemandeAsync(geste, idDemande, nomDemande, operateur, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);

        var nom = reference.Length > 0 ? reference : id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit(Rejetee(nom), [id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("demande", $"la commande web {nom}", id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Etat = etat }, new { Etat = "R", Motif = motif, Demande = demande }));
    }

    /// <summary>
    /// CloturerDemandeAsync (TraiterCommandeWebService.cs:562-598) pour un rejet : la demande de réception de la commande, close
    /// « refusée » si elle est encore en cours, laissée telle quelle sinon. Rend le refus (rien d'écrit : la transaction est annulée), ou
    /// ce que la trace garde de la demande.
    /// </summary>
    private static async Task<(string? Refus, string? Demande)> CloturerDemandeAsync(GesteEnCours geste, int? idDemande, string? nom,
                                                                                     int? operateur, CancellationToken ct)
    {
        if (idDemande is not { } id) return (DemandeIntrouvable, null);
        string etat, processus, numero;
        bool enCours;
        await using (var r = await geste.LireAsync("""
            SELECT DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_NUM_DEMANDE FROM v2.DEMANDE WITH (UPDLOCK) WHERE DMND_ID_DMND = @d
            """, ct, new SqlParameter("@d", id)))
        {
            if (!await r.ReadAsync(ct)) return (DemandeIntrouvable, null);
            etat = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE").Trim().ToUpperInvariant();
            processus = FormeLigne.Texte(r, "DMND_CODE_PROSS").Trim();
            enCours = r["DMND_EN_COURS"] is true;
            numero = FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim();
        }
        if (processus != EcritureCommandesWeb.Processus) return (DemandeAutreProcessus, null);
        // Déjà close par la réception de RIG v2 (clôture à la volée) : la réécrire changerait sa trace sans rien apporter (:581-589).
        if (!enCours) return (null, $"{numero} laissée telle quelle ({etat}, plus en cours)");

        // DemandeCycleDeVie.CloturerAsync : un état connu, et une transition permise vers Refusée.
        if (!EtatsDemande.Contains(etat)) return (EtatDemandeInconnu(etat), null);
        if (!EtatsVersRefusee.Contains(etat)) return (TransitionInterdite(etat), null);
        // TracerDemandeAsync : l'auteur, le nom de la fiche (s'il est connu), l'opérateur (s'il est connu), sur la demande en cours.
        var tracees = await geste.EcrireAsync("""
            UPDATE v2.DEMANDE
            SET DMND_NOM_UTILISATEUR = LEFT(@auteur, 255), DMND_NOM = ISNULL(LEFT(@nom, 255), DMND_NOM), DMND_ID_UTLST = ISNULL(@operateur, DMND_ID_UTLST)
            WHERE DMND_ID_DMND = @d AND DMND_EN_COURS = 1
            """, ct, new SqlParameter("@auteur", geste.Agent.NomAffiche),
            new SqlParameter("@nom", SqlDbType.VarChar, 255) { Value = (object?)nom ?? DBNull.Value },
            new SqlParameter("@operateur", SqlDbType.Int) { Value = (object?)operateur ?? DBNull.Value }, new SqlParameter("@d", id));
        if (tracees == 0) return (DemandeSansEffet(id), null);
        var closes = await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = @refusee, DMND_EN_COURS = 0 WHERE DMND_ID_DMND = @d AND DMND_EN_COURS = 1
            """, ct, new SqlParameter("@refusee", DemandeRefusee), new SqlParameter("@d", id));
        if (closes == 0) return (DemandeSansEffet(id), null);
        // La ligne de rapport encore ouverte est soldée, si la base du greffe a la table (une table de banc peut ne pas l'avoir).
        var rapport = await EditionsV2.ColonnesAsync(geste, "v2.LIGNE_RAPP_GENE", ct);
        if (rapport.Contains("LRPGN_HEURE_FIN") && rapport.Contains("LRPGN_ETAT_DEMANDE_SORTIE"))
            await geste.EcrireAsync("""
                UPDATE v2.LIGNE_RAPP_GENE SET LRPGN_HEURE_FIN = @maintenant, LRPGN_ETAT_DEMANDE_SORTIE = @refusee
                WHERE LRPGN_ID_DMND = @d AND LRPGN_HEURE_FIN IS NULL
                """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@refusee", DemandeRefusee),
                new SqlParameter("@d", id));
        return (null, $"{numero} close refusée ({etat} -> {DemandeRefusee})");
    }

    // ------------------------------------------------------------------------------------- la notification, après la transaction

    /// <summary>
    /// Après le rejet ENREGISTRÉ : le courriel à Infogreffe (TraiterCommandeWebService.cs:367-371). Ne lève jamais (sauf annulation) :
    /// un échec est journalisé et DIT à la suite du message du rejet, qui reste enregistré (NotificationRejetCommandeWebTolerante.cs).
    /// </summary>
    internal static async Task<ResultatGeste> NotifierAsync(GesteEnregistre fait, CancellationToken ct)
    {
        string issue;
        try
        {
            issue = await EnvoyerAsync(fait, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Toute panne de la notification est dite : le rejet est déjà enregistré (NotificationRejetCommandeWebTolerante.cs:33-41).
        catch (Exception e)
#pragma warning restore CA1031
        {
            fait.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RejetCommandesWeb)).LogError(e,
                "Courriel de rejet NON envoyé — commande web {IdCommande} du greffe {Greffe}. Le rejet reste enregistré.",
                fait.Resultat.Ids.FirstOrDefault(), fait.Greffe);
            issue = NonNotifie(e.Message);
        }
        return fait.Resultat with { Message = $"{fait.Resultat.Message} {issue}" };
    }

    private static async Task<string> EnvoyerAsync(GesteEnregistre fait, CancellationToken ct)
    {
        var configuration = fait.Services.GetRequiredService<IConfiguration>();
        var destinataire = configuration[CleDestinataire]?.Trim() ?? "";
        var expediteur = configuration[CleExpediteur]?.Trim() ?? "";
        // MailRejetCommandeWeb.Render :26-30 : sans boîte Infogreffe, le rejet ne peut pas être notifié.
        if (destinataire.Length == 0) return NonNotifie($"aucune boîte Infogreffe n'est configurée sur le serveur ({CleDestinataire})");
        if (expediteur.Length == 0) return NonNotifie($"aucun expéditeur n'est configuré sur le serveur ({CleExpediteur})");

        // Ce que le mail affiche, lu au moment du rejet (NotificationRejetCommandeWebRebus.cs:34-55).
        var id = int.Parse(fait.Resultat.Ids[0], NumberStyles.None, CultureInfo.InvariantCulture);
        string reference, siren;
        DateTime dateCommande;
        byte[]? flux;
        var colonneFlux = (await ColonnesAsync(fait.Base, ct)).Contains("CMDWB_FLUX");
        await using (var r = await LectureV2.LireAsync(fait.Base, $"""
            SELECT CMDWB_REFERENCE_COMMANDE, CMDWB_DATE_COMMANDE, CMDWB_SIREN,
                   {(colonneFlux ? "CMDWB_FLUX" : "CAST(NULL AS varbinary(max)) AS CMDWB_FLUX")}
            FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = @id
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return NonNotifie($"la commande web {id} est introuvable");
            reference = FormeLigne.Texte(r, "CMDWB_REFERENCE_COMMANDE").Trim();
            dateCommande = FormeLigne.DateDe(r, "CMDWB_DATE_COMMANDE") ?? DateTime.MinValue;
            siren = FormeLigne.Texte(r, "CMDWB_SIREN").Trim();
            flux = r["CMDWB_FLUX"] as byte[];
        }
        var lu = FluxCommandeWeb.Lire(flux);
        var rejet = new RejetANotifier(reference, dateCommande, Propre(lu.TypeProduit), Propre(siren) ?? Propre(lu.SirenDocument),
                                       Propre(lu.Denomination), Propre(lu.NomRequerant), Propre(lu.EmailLivraison),
                                       Motif(fait.Geste.Valeurs) ?? "", fait.Greffe, DateTimeOffset.Now);
        var mail = Rendre(rejet);

        var envoi = await fait.Services.GetRequiredService<ServiceCourriels>().EnvoyerComposeAsync(fait.Greffe,
            new CourrielCompose(TypeCourriel, expediteur, destinataire, mail.Sujet, mail.Texte, mail.Html, Mode: "AUTO",
                                Origine: $"Commandes web : rejet de la commande {reference}", Agent: fait.Agent.CompteWindows), ct);
        return envoi.Etat switch
        {
            EtatsCourriel.Envoye => Notifie(destinataire),
            EtatsCourriel.Ignore => Depose(destinataire, envoi.FichierDepot),
            _ => NonNotifie(envoi.Erreur ?? "le courriel n'a pas pu partir"),
        };
    }

    private static async Task<HashSet<string>> ColonnesAsync(SqlConnection cn, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await LectureV2.LireAsync(cn, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('v2.COMMANDE_WEB')", ct);
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return colonnes;
    }

    private static string? Propre(string? valeur) => string.IsNullOrWhiteSpace(valeur) ? null : valeur.Trim();

    // ------------------------------------------------------------------------------------------------- le mail, rendu comme NéoRIG

    /// <summary>Ce que le mail affiche, figé au moment du rejet : MessageRejetCommandeWeb de NéoRIG
    /// (src\RIG.Infrastructure\Notifications\RabbitMq\MessageRejetCommandeWeb.cs:24-38), sans le login de l'opérateur, que le mail ne
    /// montre pas.</summary>
    internal sealed record RejetANotifier(string ReferenceCommande, DateTime DateCommande, string? TypeProduit, string? Siren,
                                          string? Denomination, string? NomRequerant, string? EmailRequerant, string Motif, string CodeGreffe,
                                          DateTimeOffset EmisLe);

    /// <summary>Le mail rendu : objet, texte, HTML (MailSortant de NéoRIG).</summary>
    internal sealed record MailRejet(string Sujet, string Texte, string Html);

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>
    /// MailRejetCommandeWeb.Render (src\RIG.Email\Messages\MailRejetCommandeWeb.cs:22-63), au mot près : l'objet, le texte, et le HTML du
    /// gabarit RejetCommandeWebMail.html, chaque valeur échappée (MailTemplate.Echapper) et chaque jeton rempli (un jeton sans valeur
    /// fait échouer le rendu, MailTemplate.Rendre).
    /// </summary>
    internal static MailRejet Rendre(RejetANotifier message)
    {
        var sujet = $"Commande {message.ReferenceCommande} rejetée par le greffe {message.CodeGreffe}";
        var commande = LignesCommande(message);
        var requerant = LignesRequerant(message);

        var texte = new StringBuilder();
        texte.AppendLine("Bonjour,");
        texte.AppendLine(CultureInfo.InvariantCulture,
            $"Le greffe {message.CodeGreffe} a rejeté la commande {message.ReferenceCommande}, pour le motif suivant :");
        texte.AppendLine();
        texte.AppendLine(message.Motif);
        texte.AppendLine();
        texte.AppendLine("Merci de prendre contact avec le requérant pour traiter ce rejet.");
        texte.AppendLine();
        texte.AppendLine("Commande");
        foreach (var (libelle, valeur) in commande) texte.AppendLine(CultureInfo.InvariantCulture, $"  {libelle} : {valeur}");
        texte.AppendLine("Requérant");
        foreach (var (libelle, valeur) in requerant) texte.AppendLine(CultureInfo.InvariantCulture, $"  {libelle} : {valeur}");
        texte.AppendLine();
        texte.AppendLine("Message émis automatiquement par RIG.");

        var html = Remplir(GabaritRejet, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["REFERENCE"] = Echapper(message.ReferenceCommande),
            ["GREFFE"] = Echapper(message.CodeGreffe),
            ["MOTIF"] = Echapper(message.Motif),
            ["LIGNES_COMMANDE"] = Lignes(commande),
            ["LIGNES_REQUERANT"] = Lignes(requerant),
            ["DATE_EMISSION"] = message.EmisLe.ToLocalTime().ToString("dd/MM/yyyy à HH:mm", Francais),
        });
        return new MailRejet(sujet, texte.ToString(), html);
    }

    /// <summary>Ce qui a été commandé (MailRejetCommandeWeb.cs:72-84) ; une ligne sans valeur est absente, pas vide.</summary>
    private static List<(string Libelle, string Valeur)> LignesCommande(RejetANotifier message)
    {
        List<(string, string)> lignes =
        [
            ("Référence", message.ReferenceCommande),
            ("Date de la commande", message.DateCommande.ToString("dd/MM/yyyy", Francais)),
        ];
        if (!string.IsNullOrWhiteSpace(message.TypeProduit)) lignes.Add(("Produit", message.TypeProduit));
        if (!string.IsNullOrWhiteSpace(message.Denomination)) lignes.Add(("Entreprise", message.Denomination));
        if (!string.IsNullOrWhiteSpace(message.Siren)) lignes.Add(("SIREN", message.Siren));
        return lignes;
    }

    /// <summary>Qui contacter (MailRejetCommandeWeb.cs:86-93). Un email absent du flux est DIT, pour qu'Infogreffe ne le cherche pas.</summary>
    private static List<(string Libelle, string Valeur)> LignesRequerant(RejetANotifier message)
    {
        List<(string, string)> lignes = [];
        if (!string.IsNullOrWhiteSpace(message.NomRequerant)) lignes.Add(("Nom", message.NomRequerant));
        lignes.Add(("Email", string.IsNullOrWhiteSpace(message.EmailRequerant) ? "absent de la commande reçue" : message.EmailRequerant));
        return lignes;
    }

    private static string Lignes(List<(string Libelle, string Valeur)> lignes)
        => string.Concat(lignes.Select(l => Remplir(GabaritLigne, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LIBELLE"] = Echapper(l.Libelle),
            ["VALEUR"] = Echapper(l.Valeur),
        })));

    /// <summary>MailTemplate.Echapper (MailTemplate.cs) : ce qui ferait sortir une valeur de son emplacement dans le HTML.</summary>
    internal static string Echapper(string? valeur) => (valeur ?? string.Empty)
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal);

    /// <summary>MailTemplate.Rendre (MailTemplate.cs) : chaque jeton {{NOM}} par sa valeur ; un jeton sans valeur fait échouer le rendu.</summary>
    private static string Remplir(string gabarit, IReadOnlyDictionary<string, string> valeurs)
        => System.Text.RegularExpressions.Regex.Replace(gabarit, @"\{\{(?<nom>[A-Z0-9_]+)\}\}", m =>
            valeurs.TryGetValue(m.Groups["nom"].Value, out var v)
                ? v
                : throw new InvalidOperationException($"Gabarit du mail de rejet : aucune valeur fournie pour le jeton {m.Value}."));

    /// <summary>src\RIG.Email\Messages\Templates\Ligne.html de NéoRIG (origin/dev 4982f561f), recopié tel quel.</summary>
    private const string GabaritLigne = """
        <tr>
          <td style="padding:3px 16px 3px 0;color:#6b7280;white-space:nowrap;">{{LIBELLE}}</td>
          <td style="padding:3px 0;font-weight:600;">{{VALEUR}}</td>
        </tr>

        """;

    /// <summary>src\RIG.Email\Messages\Templates\RejetCommandeWebMail.html de NéoRIG (origin/dev 4982f561f, dernier changement
    /// 1fff48861), recopié tel quel sans son commentaire d'en-tête (les consignes de modification du gabarit, aucune donnée du mail).</summary>
    private const string GabaritRejet = """
        <html>
          <body style="margin:0;padding:16px;background:#f4f5f7;font-family:Segoe UI,Arial,sans-serif;color:#1c1f23;">
            <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="max-width:620px;border-collapse:collapse;background:#ffffff;border:1px solid #dfe2e6;">
              <tr>
                <td style="border-top:4px solid #b3261e;padding:18px 22px 6px 22px;">
                  <div style="font-size:11px;letter-spacing:.12em;text-transform:uppercase;color:#6b7280;">Rejet d'une commande web — greffe {{GREFFE}}</div>
                  <div style="font-size:19px;font-weight:600;color:#b3261e;padding-top:4px;">Commande {{REFERENCE}} rejetée</div>
                </td>
              </tr>
              <tr>
                <td style="padding:12px 22px 0 22px;font-size:14px;line-height:1.5;">
                  Bonjour,<br />
                  Le greffe {{GREFFE}} a rejeté cette commande, pour le motif suivant :
                </td>
              </tr>
              <tr>
                <td style="padding:10px 22px 0 22px;">
                  <div style="border-left:3px solid #b3261e;background:#fbeeed;padding:10px 14px;font-size:14px;white-space:pre-wrap;">{{MOTIF}}</div>
                </td>
              </tr>
              <tr>
                <td style="padding:12px 22px 0 22px;font-size:14px;line-height:1.5;">
                  Merci de prendre contact avec le requérant pour traiter ce rejet.
                </td>
              </tr>
              <tr>
                <td style="padding:14px 22px 0 22px;">
                  <div style="font-size:11px;letter-spacing:.12em;text-transform:uppercase;color:#6b7280;padding-bottom:6px;">Commande</div>
                  <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="border-collapse:collapse;font-size:14px;">
                    {{LIGNES_COMMANDE}}
                  </table>
                </td>
              </tr>
              <tr>
                <td style="padding:14px 22px 0 22px;">
                  <div style="font-size:11px;letter-spacing:.12em;text-transform:uppercase;color:#6b7280;padding-bottom:6px;">Requérant</div>
                  <table role="presentation" cellpadding="0" cellspacing="0" width="100%" style="border-collapse:collapse;font-size:14px;">
                    {{LIGNES_REQUERANT}}
                  </table>
                </td>
              </tr>
              <tr>
                <td style="padding:18px 22px 20px 22px;">
                  <div style="border-top:1px solid #e7e9ec;padding-top:10px;font-size:12px;color:#8b919a;">Message émis automatiquement par RIG le {{DATE_EMISSION}}.</div>
                </td>
              </tr>
            </table>
          </body>
        </html>

        """;
}
