using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB, écran fait main web/src/ecrans/EcranCommandesWeb.tsx) : les gestes METTRE EN ATTENTE et
/// VALIDER une commande, écrits dans la base du greffe. Joués par les routes POST RoutesTraitementCommandesWeb.MettreEnAttente et
/// .Valider (ModuleCommandesWeb.cs) dans la transaction et le journal des gestes du socle (EcrivainsEcrans.JouerAsync, sa version pour
/// un écran fait main) : mêmes gardes d'écriture (v2.* seulement). Plan « RIG v3 complet, mesuré par le banc du parcours complet »,
/// lot 7, 28/11/2026 ; la lecture : LectureCommandesWeb.cs.
///
/// SOURCE : PAS D'ÉCRAN RIG v2 (LectureCommandesWeb.cs ; D:\RigApplication\Source\Edi\Exe\SuiviCommandeWeb n'a qu'une fenêtre vide) :
/// l'écran et la table COMMANDE_WEB sont ceux de NéoRIG (D:\RIG-V3, lu sans y toucher), dont la V3 reprend les règles :
///   - les gestes : TraiterCommandeWebService (src\RIG.Application\Rcs\CommandesWeb\TraiterCommandeWebService.cs) MettreEnAttenteAsync
///     (:310-315) et ValiderAsync (:147-180), puis TraiterAsync (:345-551) : le motif normalisé avant toute écriture (:371), la cible
///     vérifiée (:374, VerifierCible), la commande relue dans la transaction (:382-384, absente : CommandesWebErrors.Introuvable), une
///     saisie au guichet refusée -- elle se valide dans son ensemble, GuichetCommandesWeb.cs (:422-425, CommandesWebErrors.SaisieAuGuichet,
///     mise en attente comprise) --, la transition vérifiée (:387), le Kbis rejoué sur le dossier retenu, disparu :
///     CommandesWebErrors.CibleDisparue (:437-445, DeciderKbisAsync :835-845) ;
///   - les règles (src\RIG.Domain\Rcs\CommandesWeb\TraitementCommandeWeb.cs) : une commande À TRAITER (A) se met en attente ou se valide,
///     une commande EN ATTENTE (T) se valide mais ne se remet pas en attente (« Cette commande est déjà en attente : validez-la ou
///     rejetez-la. »), une commande validée, rejetée ou saisie au guichet (V, R, S) « Cette commande n'est plus à traiter… » (EstAutorisee
///     :62-67, Verifier :70-76, messages :134-140) ; le motif est facultatif, sans espaces de bord, vide = NULL, au plus 500 caractères
///     (NormaliserMotif :82-96) ; Valider exige une cible (VerifierCible :102-105, CibleNonRetenue :155-157) ;
///   - l'écriture (src\RIG.Infrastructure\Persistence\Repositories\CommandeWebTraitementRepository.cs, EnregistrerTraitementAsync
///     :48-63) : CMDWB_ETAT, CMDWB_MOTIF, CMDWB_DATE_TRAITEMENT (NULL pour une mise en attente, maintenant pour une validation,
///     TraiterCommandeWebService.cs:457-460), CMDWB_ID_UTLST = l'opérateur (son identifiant RIG v2, soc.Compte.IdV2 ; vide s'il n'en a
///     pas, IdentifierOperateurAsync :778-790), CMDWB_DATE_MODIFICATION = maintenant, SOUS CONDITION de l'état lu (WHERE … CMDWB_ETAT =
///     l'état lu) : 0 ligne = traitée entre-temps sur un autre poste (:464-465), même refus ;
///   - la DEMANDE : une mise en attente n'y touche pas (CloturerDemandeAsync :558-561) ; une validation (CreerDemandeDeValidationAsync
///     :629-668) abandonne la demande de réception encore ouverte (AbandonnerReceptionAsync :700-706 ; DemandeCycleDeVie.AbandonnerAsync :
///     qualifiée « Q » -> supprimée « X », sinon seulement plus en cours), crée la demande de la validation au processus CMD_WEB
///     (CodeProcessusCommandeWeb.cs:20-28), nommée « Infogreffe - N° … du jj/mm/aaaa » (NomDemandeCommandeWeb.cs:17-38), avec son auteur
///     et l'opérateur (TracerDemandeAsync, CommandeWebTraitementRepository.cs:127-143), rattachée au dossier retenu et à son numéro de
///     gestion (RenseignerCibleAsync :70-96), close validée « V », et la commande pointe sur elle (ChangerDemandeAsync :145-148). L'affaire
///     et le numéro DMD de la demande : CreationV2.CreerDemandeAsync, comme le moteur de RIG v2.
/// Types des colonnes : Documentation\scripts\1824-creer-commande-web.sql:47-52 (CMDWB_ID_DMND :27).
/// L'ÉDITION DE LA VALIDATION (lot 19 du plan « RIG v3 complet », 28/11/2026) : ses documents sont POSÉS DANS LA FILE DES ÉDITIONS
/// (v2.DEMANDE_EDITION, phase C), que le service d'édition de RIG v2 relit (décision des lots 1 et 3 du plan) -- comme NéoRIG
/// (TraiterCommandeWebService.cs:15-35, :160-170 ; EditionValidationDemandeEditionV2.cs:277-315, :509-660) :
///   - les documents viennent du CHOIX de l'agent (RoutesTraitementCommandesWeb.ChampTypes, ChampQuantite, ChampCertificats) et sont
///     composés comme DocumentsValidation.Pour (DocumentsValidation.cs:240-280) : l'état d'endettement (LOT2_ETAT_END_RSM, les types
///     cochés, la quantité), les certificats de non-faillite (ACNF_1_IMP) et de non-inscription au RSAC (CNIRC_2_IMP)
///     (CodeModeleDocCertificat.cs:44-89), puis la lettre d'accompagnement (EFORMA1_3_IMP). Une liste qui ne porte que la lettre est
///     REFUSÉE avant toute écriture (TraiterCommandeWebService.cs:433-438, <see cref="RienADelivrer"/>) ; sans choix décrit, la
///     validation n'édite rien et le dit ;
///   - l'état d'endettement s'écrit comme le REQUI que NéoRIG reprend (EditionEtatEndettementRequi.cs:130-230) : la lettre d'abord
///     (une ligne d'édition lot un, LIGNE_EDITION, sur un INFO_DESTINATAIRE tiré de la livraison du flux, puis sa DEMANDE_EDITION
///     RIG_LOT_UN qui la désigne), puis la COMMANDE_ETAT_ENDETTEMENT (types commandés, commande directe « 4 », origine ENTREPRISE) et
///     la DEMANDE_EDITION de l'état, au paramétrage du greffe (PARAMETRE_EDITION LOT2_ETAT_END_RSM), source CMD_ETAT_END ;
///   - les certificats, comme EditionCertificatsRequi.cs:355-420, :530-556 : l'entreprise sur la demande (DMND_ID_AUTRE), la
///     pseudo-variable DATE_CERTIFICAT, une ligne lot un et sa demande d'édition par document, la lettre en tête et de rang dernier ;
///   - les réglages du greffe (soc.Reglage, le PARAMETRAGE de RIG v2) : la signature de la lettre (NOM_FICHIER_SIGNATURE), le sceau
///     des certificats (NOM_FICHIER_SCEAU_ET_SIGNATURE), le recto verso (REQUI_RECTO_VERSO) ; un réglage ou une maquette absents : rien
///     n'est édité, et le message le dit ;
///   - CE QUI ACCOMPAGNE L'ÉDITION (lot 2 du plan « Commandes web : parité complète avec NéoRIG à jour », 03/12/2026 :
///     EnvoisCommandesWeb.cs) : l'adresse du mail contrôlée avant toute écriture, le modèle et l'adresse du mail de chaque document sur sa
///     demande d'édition puis une ligne DEMANDE_EDITION_EMAIL par document (RIG v2 l'envoie avec le PDF) ; l'imprimante choisie (sinon
///     REQUI_PRINTER_DEFAULT), la file d'impression du greffe (REQUI_EDITION) et son groupe (GROUPE_IMPRESSION), FileEdition.ResoudreAsync ;
///     la pseudo-variable « AUTRES INSCRIPTIONS », le débiteur et l'adresse de la commande d'état (EditionEtatEndettementRequi.cs:93-205) ;
///   - les certificats des familles 5 et 13 sont indivisibles de leur validation. Tout échec de leur édition
///     refuse le geste entier. Les autres familles conservent leur point de sauvegarde et leur avertissement.
///     Règles et modèles : DecisionsCommandesWeb.cs. Guichet et rejets gardent leur chemin dédié.
/// TRACE : famille « demande », « a modifie ».
/// </summary>
// fix-ok: pas un correctif a l'aveugle -- lot 19 (plan-f4fb097f) ecrit l'edition de la validation en plusieurs passes. Cause mesuree :
// capture lot7\commandes-web-7, « Aucun document n'a été édité pour cette demande » apres Valider -- ValiderAsync ne posait aucune
// DEMANDE_EDITION (message SansEdition) ; NéoRIG les pose apres la validation (EditionValidationDemandeEditionV2.EditerAsync).
public static partial class EcritureCommandesWeb
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Commandes web";

    /// <summary>La longueur de CMDWB_MOTIF (TransitionsCommandeWeb.LongueurMaxMotif).</summary>
    public const int LongueurMaxMotif = 500;

    /// <summary>Le processus des demandes de commande web (CodeProcessusCommandeWeb.CommandeWeb).</summary>
    public const string Processus = "CMD_WEB";

    // Les messages de NéoRIG, au mot près (TraitementCommandeWeb.cs:134-157, CommandesWebErrors.cs:35-37 et :62-64,
    // ClientsCommandeManuelle.cs:25-27).
    public const string Introuvable = "Cette commande n'existe plus. Actualisez la liste.";
    public const string DejaTraitee = "Cette commande n'est plus à traiter : elle a été traitée entre-temps, sur un autre poste. Actualisez la liste.";
    public const string DejaEnAttente = "Cette commande est déjà en attente : validez-la ou rejetez-la.";
    public static readonly string MotifTropLong = $"Le motif ne peut pas dépasser {LongueurMaxMotif} caractères.";
    public const string CibleNonRetenue = "Rattachez d'abord la commande à un dossier ou à un non-inscrit : l'état est édité sur ses inscriptions.";
    public const string CibleDisparue = "Le dossier retenu n'existe plus. Relancez la recherche et retenez une autre cible.";

    public const string SansControleDelivrance = "Contrôle de délivrance manquant : vérifiez la commande sur le dossier retenu.";

    /// <summary>TraitementCommandeWebErrors.RienADelivrer (TraitementCommandeWeb.cs:160-162), au mot près : rien d'écrit.</summary>
    public const string RienADelivrer = "Aucun document à délivrer : mettez au moins un exemplaire, ou rejetez la commande.";

    /// <summary>EditionValidationErrors.NonEditable (IEditionValidationCommandeWeb.cs:99-101), au mot près : la commande reste validée.</summary>
    public static string NonEditable(string motif) => $"La commande est validée, mais ses documents n'ont pas été édités : {motif}. Éditez-les depuis RIG V2.";

    /// <summary>EditionValidationErrors.EchecTechnique (IEditionValidationCommandeWeb.cs:114-116), au mot près, et sa cause.</summary>
    public static string EchecTechnique(string cause) => "La commande est validée, mais l'édition des documents a échoué. Vérifiez le Tableau des "
                                                         + $"éditions de RIG V2 ou contactez Amitel. ({cause})";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Decider];

    /// <summary>Met en attente la commande Ids[0], avec le motif saisi.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!int.TryParse(geste.Demande.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser(Introuvable);
        // Le motif d'abord, sans base (TraiterCommandeWebService.cs:371).
        var motif = geste.Demande.Valeurs.TryGetValue(RoutesTraitementCommandesWeb.ChampMotif, out var saisi) && !string.IsNullOrWhiteSpace(saisi)
            ? saisi.Trim() : null;
        if (motif is { Length: > LongueurMaxMotif }) return IssueGeste.Refuser(MotifTropLong);

        string etat, reference;
        await using (var r = await geste.LireAsync(
            "SELECT CMDWB_ETAT, CMDWB_REFERENCE_COMMANDE, CMDWB_MOTIF, CMDWB_ORIGINE FROM v2.COMMANDE_WEB WITH (UPDLOCK) WHERE CMDWB_ID_CMDWB = @id",
            ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(Introuvable);
            etat = FormeLigne.Texte(r, "CMDWB_ETAT").Trim();
            reference = FormeLigne.Texte(r, "CMDWB_REFERENCE_COMMANDE").Trim();
            // Une saisie au guichet ne se traite pas commande par commande (TraiterCommandeWebService.cs:422-425) : GuichetCommandesWeb.cs.
            if (FormeLigne.Texte(r, "CMDWB_ORIGINE").Trim() == "MAN") return IssueGeste.Refuser(RejetCommandesWeb.SaisieAuGuichet);
        }
        if (etat == "T") return IssueGeste.Refuser(DejaEnAttente);
        if (etat != "A") return IssueGeste.Refuser(DejaTraitee);

        var operateur = await OperateurAsync(geste, ct);
        var ecrites = await geste.EcrireAsync("""
            UPDATE v2.COMMANDE_WEB
            SET CMDWB_ETAT = 'T', CMDWB_MOTIF = @motif, CMDWB_DATE_TRAITEMENT = NULL, CMDWB_ID_UTLST = @operateur,
                CMDWB_DATE_MODIFICATION = @maintenant
            WHERE CMDWB_ID_CMDWB = @id AND CMDWB_ETAT = 'A'
            """, ct,
            new SqlParameter("@motif", (object?)motif ?? DBNull.Value), new SqlParameter("@operateur", (object?)operateur ?? DBNull.Value),
            new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", id));
        if (ecrites == 0) return IssueGeste.Refuser(DejaTraitee);

        var nom = reference.Length > 0 ? reference : id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Commande {nom} mise en attente.", [id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("demande", $"la commande web {nom}", id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Etat = "A" }, new { Etat = "T", Motif = motif }));
    }

    /// <summary>
    /// Valide la commande Ids[0] sur le dossier RCS retenu (Valeurs[ChampDossier], son identifiant) ou, à sa place, sur le NON-INSCRIT retenu
    /// (Valeurs[ChampNonInscrit]), comme NéoRIG (CibleRattachement) : la demande porte alors son numéro et AUCUN dossier RCS
    /// (CommandeWebTraitementRepository.RenseignerCibleAsync :70-112), l'entreprise est celle de son répertoire, les certificats ont leurs
    /// maquettes (CodeModeleDocCertificat.Pour) et les éditions aucune source de dossier (EcritureRequiV2.DossierAsync, :108-116).
    /// </summary>
    public static async Task<IssueGeste> ValiderAsync(GesteEnCours geste, string greffe, CancellationToken ct, string? commun = null)
        => await AdressesCommandesWeb.AutoriseAsync(geste.Base, geste.Agent, greffe, ct, geste)
            ? await ValiderAsync(geste, greffe, false, ct, commun)
            : IssueGeste.Refuser(AdressesCommandesWeb.AccesRefuse);

    // Le compte interne désactivé n'est jamais un agent connecté. Seule la passe du serveur utilise cette entrée.
    internal static Task<IssueGeste> ValiderAutomateAsync(GesteEnCours geste, string greffe, CancellationToken ct)
        => geste.Agent.CompteWindows == AutomateCommandesWeb.CompteWindows
            ? ValiderAsync(geste, greffe, true, ct)
            : Task.FromResult<IssueGeste>(IssueGeste.Refuser(AdressesCommandesWeb.AccesRefuse));

    private sealed record Preparation(int Id, string Etat, string Reference, string Origine, int Famille,
        DateTime DateCommande, int? Reception, byte[]? Flux, bool NonInscrit, int IdCible, string Gestion,
        int? Entreprise, string Designation, string Siren, DecisionsCommandesWeb.Calcul? Decision,
        List<DocumentValidation>? Documents, Dictionary<string, EnvoisCommandesWeb.Mail> Mails);

    // L'aperçu s'arrête après ces lectures, avant tout numéro, écriture ou demande de sortie.
    private static async Task<(Preparation? Donnees, string? Refus)> PreparerPiecesAsync(GesteEnCours geste,
        string greffe, bool automate, bool apercu, CancellationToken ct)
    {
        if (geste.Demande.Ids.Length != 1 || !int.TryParse(geste.Demande.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return (null, Introuvable);
        // L'adresse du mail d'abord, avant toute écriture (TraiterCommandeWebService.cs:159-162) : EnvoisCommandesWeb.Resoudre.
        var (mails, refusMail) = EnvoisCommandesWeb.Resoudre(geste.Demande.Valeurs);
        if (refusMail is not null) return (null, refusMail);
        // La cible ensuite, sans base (TraiterCommandeWebService.cs:374).
        var valeurs = geste.Demande.Valeurs;
        var nonInscrit = !string.IsNullOrWhiteSpace(valeurs.GetValueOrDefault(RoutesTraitementCommandesWeb.ChampNonInscrit));
        var cible = valeurs.GetValueOrDefault(nonInscrit ? RoutesTraitementCommandesWeb.ChampNonInscrit : RoutesTraitementCommandesWeb.ChampDossier);
        if (string.IsNullOrWhiteSpace(cible)) return (null, CibleNonRetenue);
        if (!int.TryParse(cible.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var idCible)) return (null, CibleDisparue);

        string etat, reference, origine;
        int famille;
        DateTime dateCommande;
        int? demandeReception;
        byte[]? flux;
        // Le flux reçu porte l'adresse de livraison des documents ; une table de banc peut ne pas avoir sa colonne.
        var colonneFlux = (await EditionsV2.ColonnesAsync(geste, "v2.COMMANDE_WEB", ct)).Contains("CMDWB_FLUX");
        await using (var r = await geste.LireAsync($"""
            SELECT CMDWB_ETAT, CMDWB_REFERENCE_COMMANDE, CMDWB_ORIGINE, CMDWB_FAMILLE, CMDWB_DATE_COMMANDE, CMDWB_ID_DMND, CMDWB_CODE_GREFFE,
                   {(colonneFlux ? "CMDWB_FLUX" : "CAST(NULL AS varbinary(max)) AS CMDWB_FLUX")}
            FROM v2.COMMANDE_WEB WITH (UPDLOCK) WHERE CMDWB_ID_CMDWB = @id
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return (null, Introuvable);
            if (FormeLigne.Texte(r, "CMDWB_CODE_GREFFE").Trim() != greffe) return (null, AdressesCommandesWeb.AccesRefuse);
            etat = FormeLigne.Texte(r, "CMDWB_ETAT").Trim();
            reference = FormeLigne.Texte(r, "CMDWB_REFERENCE_COMMANDE").Trim();
            origine = FormeLigne.Texte(r, "CMDWB_ORIGINE").Trim();
            famille = r["CMDWB_FAMILLE"] is DBNull ? 0 : Convert.ToInt32(r["CMDWB_FAMILLE"], CultureInfo.InvariantCulture);
            dateCommande = FormeLigne.DateDe(r, "CMDWB_DATE_COMMANDE") ?? geste.Maintenant;
            demandeReception = r["CMDWB_ID_DMND"] is DBNull ? null : Convert.ToInt32(r["CMDWB_ID_DMND"], CultureInfo.InvariantCulture);
            flux = r["CMDWB_FLUX"] as byte[];
        }
        // Une saisie au guichet se valide dans son ensemble, avec ses clients (TraiterCommandeWebService.cs:422-425) : GuichetCommandesWeb.cs.
        if (origine == "MAN") return (null, RejetCommandesWeb.SaisieAuGuichet);
        // EstAutorisee (:62-67) : A et T se valident ; V, R, S non.
        if (etat is not ("A" or "T")) return (null, DejaTraitee);
        DecisionsCommandesWeb.Calcul? decision = null;
        List<DocumentValidation>? documents;
        if (famille is 5 or 13)
        {
            if (geste.Demande.Ids.Length != 1) return (null, "Une seule commande par contrôle de certificat.");
            decision = await DecisionsCommandesWeb.CalculerAsync(geste.Base, geste, greffe, id, valeurs, geste.Maintenant, ct);
            var controle = decision.Vue;
            if (controle.Refus is not null) return (null, controle.Refus);
            string? version = valeurs.GetValueOrDefault(ChampsDecisionCommandeWeb.Version);
            if (string.IsNullOrEmpty(version)) return (null, SansControleDelivrance);
            if (version != controle.Version)
                return (null, "Les données ou le choix ont changé. Relancez le contrôle de délivrance.");
            if (!apercu && controle.ConfirmationRequise && (automate || valeurs.GetValueOrDefault(ChampsDecisionCommandeWeb.Confirmation) != "1"
                || famille == 5 && !valeurs.ContainsKey(RoutesTraitementCommandesWeb.ChampCertificatDeFaillite)))
                return (null, $"Confirmation explicite requise. {controle.Reserve}");
            if (famille == 5 && !valeurs.ContainsKey(RoutesTraitementCommandesWeb.ChampCertificats))
                return (null, RienADelivrer);
            if (mails.Keys.Except(controle.Pieces.Select(p => p.Maquette)).Any())
                return (null, "Le courriel désigne une pièce qui ne sera pas délivrée.");
            var (sortie, erreur) = await EnvoisCommandesWeb.ResoudreAsync(geste, ct);
            if (sortie is null) return (null, erreur!);
            documents = [.. decision.Pieces.Select(p => new DocumentValidation(p.Vue.Maquette, p.Vue.Exemplaires, [], p))];
        }
        else
        {
            if (!await AdressesCommandesWeb.DestinationsValidesAsync(geste.Base, geste, greffe, [FluxCommandeWeb.Lire(flux).CodeGreffe], ct))
                return (null, AdressesCommandesWeb.AccesRefuse);
            if (valeurs.ContainsKey(ChampsDecisionCommandeWeb.Version) || valeurs.ContainsKey(ChampsDecisionCommandeWeb.Confirmation)
                || valeurs.ContainsKey(ChampsDecisionCommandeWeb.SousTypes) || valeurs.ContainsKey(ChampsDecisionCommandeWeb.Opposition)
                || valeurs.ContainsKey(RoutesTraitementCommandesWeb.ChampCertificats) || valeurs.ContainsKey(RoutesTraitementCommandesWeb.ChampCertificatDeFaillite))
                return (null, "La commande ne correspond plus au certificat contrôlé.");
            documents = Composer(valeurs, famille);
        }
        if (documents is not null && !Delivrable(documents)) return (null, RienADelivrer);

        string gestion, designation, siren;
        int? entreprise;
        if (nonInscrit && (await EditionsV2.ColonnesAsync(geste, "v2.NON_INSCRIT", ct)).Count == 0) return (null, CibleDisparue);
        await using (var r = await geste.LireAsync($"""
            SELECT d.NumeroGestion, d.IdIdentite, ISNULL({(nonInscrit ? LectureEntreprisesRequi.Nom : "e.Denomination")}, '') AS Denomination,
                   ISNULL(NULLIF(e.SirenDeclare, ''), ISNULL(d.Siren, '')) AS Siren
            FROM {(nonInscrit ? LectureEntreprisesRequi.FicheNonInscrit : "rcs.Dossier")} AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @d
            """, ct, new SqlParameter("@d", idCible)))
        {
            if (!await r.ReadAsync(ct)) return (null, CibleDisparue);
            gestion = FormeLigne.Texte(r, "NumeroGestion").Trim();
            entreprise = r["IdIdentite"] is DBNull ? null : Convert.ToInt32(r["IdIdentite"], CultureInfo.InvariantCulture);
            designation = FormeLigne.Texte(r, "Denomination").Trim();
            siren = FormeLigne.Texte(r, "Siren").Trim();
        }

        return (new(id, etat, reference, origine, famille, dateCommande, demandeReception, flux, nonInscrit, idCible,
            gestion, entreprise, designation, siren, decision, documents, mails), null);
    }

    private static async Task<IssueGeste> ValiderAsync(GesteEnCours geste, string greffe, bool automate, CancellationToken ct, string? commun = null)
    {
        var (lu, erreurLecture) = await PreparerPiecesAsync(geste, greffe, automate, false, ct);
        if (lu is null) return IssueGeste.Refuser(erreurLecture!);
        var (id, etat, reference, origine, famille, dateCommande, demandeReception, flux, nonInscrit, idCible,
            gestion, entreprise, designation, siren, decision, documents, mails) = lu;
        var valeurs = geste.Demande.Valeurs;
        bool avecChoix = valeurs.ContainsKey(RoutesEnvoisCommandesWeb.ChampPieces);
        if (avecChoix && await AppliquerPiecesAsync(geste, greffe, lu, commun, ct) is { } anomalie)
            return IssueGeste.Refuser(anomalie);

        var operateur = await OperateurAsync(geste, ct);
        var ecrites = await geste.EcrireAsync("""
            UPDATE v2.COMMANDE_WEB
            SET CMDWB_ETAT = 'V', CMDWB_MOTIF = NULL, CMDWB_DATE_TRAITEMENT = @maintenant, CMDWB_ID_UTLST = @operateur,
                CMDWB_DATE_MODIFICATION = @maintenant
            WHERE CMDWB_ID_CMDWB = @id AND CMDWB_ETAT = @etat
            """, ct,
            new SqlParameter("@operateur", (object?)operateur ?? DBNull.Value), new SqlParameter("@maintenant", geste.Maintenant),
            new SqlParameter("@id", id), new SqlParameter("@etat", etat));
        if (ecrites == 0) return IssueGeste.Refuser(DejaTraitee);

        // AbandonnerReceptionAsync (:700-706) : la demande de réception encore ouverte n'a rien produit.
        if (demandeReception is { } reception)
            await geste.EcrireAsync("""
                UPDATE v2.DEMANDE
                SET DMND_ETAT_DEMANDE = CASE WHEN DMND_ETAT_DEMANDE = 'Q' THEN 'X' ELSE DMND_ETAT_DEMANDE END, DMND_EN_COURS = 0
                WHERE DMND_ID_DMND = @reception AND DMND_EN_COURS = 1 AND LTRIM(RTRIM(DMND_CODE_PROSS)) = @processus
                """, ct, new SqlParameter("@reception", reception), new SqlParameter("@processus", Processus));

        // CreerDemandeDeValidationAsync (:629-668) : la demande de la validation, nommée, rattachée au dossier, close validée.
        var (demande, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, Processus, "V", ct); // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la demande de la validation de commande web n'avait ni arrivee ni ligne du rapport (CreationV2.cs:386)
        if (demande is null) return IssueGeste.Refuser($"{refus} La commande n'est pas validée.");
        var nomDemande = NomDemande(origine, reference, dateCommande);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_ID_UTLST = @operateur, DMND_ID_DSRCS = @dossier,
                                  DMND_NUM_INDICATIF = LEFT(@gestion, 14)
            WHERE DMND_ID_DMND = @demande
            """, ct, new SqlParameter("@nom", nomDemande), new SqlParameter("@operateur", (object?)operateur ?? DBNull.Value),
            new SqlParameter("@dossier", SqlDbType.Int) { Value = nonInscrit ? DBNull.Value : idCible }, new SqlParameter("@gestion", gestion),
            new SqlParameter("@demande", demande.Id));
        await geste.EcrireAsync("UPDATE v2.COMMANDE_WEB SET CMDWB_ID_DMND = @demande WHERE CMDWB_ID_CMDWB = @id", ct,
            new SqlParameter("@demande", demande.Id), new SqlParameter("@id", id));

        // NéoRIG 75b5223b3, TraiterLotCommandesWebService.cs:69-129. Les choix sont conservés
        // avec la validation. Le geste d'édition du groupe s'exécute dans sa propre transaction.
        if (await PartageEnveloppeAsync(geste, greffe, id, origine, reference, ct))
        {
            var retenue = await RetenirEditionAsync(geste, greffe, id, demande.Id, documents, ct, automate);
            if (retenue is not IssueGeste.Fait fait) return retenue;
            return fait with
            {
                Message = $"Commande {reference} validée et rattachée au {(nonInscrit ? "non-inscrit" : "dossier")} {gestion} (demande {demande.Numero}).",
                Ids = [id.ToString(CultureInfo.InvariantCulture), demande.Numero],
                Traces = [new TraceGeste("demande", $"la commande web {reference}", id.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Etat = etat, Demande = demandeReception },
                    new { Etat = "V", Dossier = gestion, Demande = demande.Numero, AttenteEnveloppe = true, Controle = decision?.Vue,
                          Projet = valeurs.GetValueOrDefault(ChampsDecisionCommandeWeb.Projet), Confirme = decision?.Vue.ConfirmationRequise })]
            };
        }

        var (livraison, erreurAdresse) = await AdressesCommandesWeb.LivraisonEffectiveAsync(geste, greffe, id,
            flux is null ? null : FluxCommandeWeb.Lire(flux), ct);
        if (erreurAdresse is not null) return IssueGeste.Refuser($"Validation refusée : {erreurAdresse}.");
        // Le socle annule toute la transaction sur Refus (EcrivainEcran.cs:627-633).
        var validee = new Validee(demande.Id, demande.Numero, nonInscrit ? null : idCible, gestion, entreprise, designation, siren, famille,
                                  livraison, operateur);
        var (editees, echec) = decision is null
            ? await EditerAsync(geste, validee, documents, mails, ct)
            : await EcrireEditionsAsync(geste, validee, documents!, mails, ct);
        if (avecChoix && echec is not null) return IssueGeste.Refuser(echec);
        if (decision is not null && (echec is not null || !await EditionsConformesAsync(geste, demande.Id, documents!, ct)))
            return IssueGeste.Refuser($"Certificats non édités : {echec ?? "pièce manquante"}. Aucune validation enregistrée.");
        // Le mail, APRÈS l'édition et sans pouvoir la défaire (TraiterCommandeWebService.cs:181-187) : EnvoisCommandesWeb.DemanderAsync.
        var echecMail = mails.Count == 0 ? null
            : echec is null ? await EnvoisCommandesWeb.DemanderAsync(geste, demande.Id, ct)
            : EnvoisCommandesWeb.NonEnvoye("les documents n'ont pas été édités");

        var nom = reference.Length > 0 ? reference : id.ToString(CultureInfo.InvariantCulture);
        var edition = echec ?? $"{editees.Count} document(s) dans la file des éditions : {string.Join(", ", editees)}. Ils attendent le "
                               + "service d'édition de RIG v2.";
        // Documents non édités ou mail non demandé : la commande est validée, et l'écran le dit en avertissement
        // (CommandesWebViewModel.cs:2377-2383, :2416-2427).
        return new IssueGeste.Fait(EnvoisCommandesWeb.Dire($"Commande {nom} validée et rattachée au {(nonInscrit ? "non-inscrit" : "dossier")} {gestion} (demande {demande.Numero}). {edition}",
                                                            mails, echecMail),
            [new TraceGeste("demande", $"la commande web {nom}", id.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Etat = etat, Demande = demandeReception },
                new { Etat = "V", Dossier = gestion, Demande = demande.Numero, Editions = editees, EchecEdition = echec,
                      Mails = mails.ToDictionary(m => m.Key, m => m.Value.Modele), EchecMail = echecMail,
                      Controle = decision?.Vue, Projet = valeurs.GetValueOrDefault(ChampsDecisionCommandeWeb.Projet),
                      Confirme = decision?.Vue.ConfirmationRequise })],
            [id.ToString(CultureInfo.InvariantCulture), demande.Numero])
        { Avertissement = echec is not null || echecMail is not null };
    }

    // ------------------------------------------------------------------------------------------ l'édition de la validation (lot 19)

    /// <summary>La maquette de l'état d'endettement (DocumentsValidation.MaquetteEtatEndettement).</summary>
    public const string MaquetteEtatEndettement = "LOT2_ETAT_END_RSM";

    /// <summary>La lettre d'accompagnement (DocumentsValidation.MaquetteLettre).</summary>
    public const string MaquetteLettre = "EFORMA1_3_IMP";

    /// <summary>R_CODEMODELE_LIBELLE_ECRAN d'EFORMA1_3_IMP, repris tel quel (EditionEtatEndettementRequi.LibelleDeLaLettre).</summary>
    public const string LibelleLettre = "lettre d'envoi REQUI ";

    /// <summary>Le libellé de l'état dans la file (EditionEtatEndettementRequi.cs:30).</summary>
    public const string LibelleEtat = "Editer un état d'inscriptions - nouvelle génération";

    /// <summary>Le moteur de l'état quand le greffe ne le paramètre pas (PRMED_TYPE_GENERATION).</summary>
    internal const string GenerationEtat = "FUSION_RIG";

    private const string ParametreSignature = "NOM_FICHIER_SIGNATURE";
    private const string ParametreSceau = "NOM_FICHIER_SCEAU_ET_SIGNATURE";

    internal sealed record DocumentValidation(string Maquette, int Exemplaires, IReadOnlyList<string> Types,
        DecisionsCommandesWeb.Piece? Certificat = null, CorrectionPiece? Correction = null)
    {
        internal bool Lettre => Maquette == MaquetteLettre || Certificat?.Vue.Lettre == true;
    }

    /// <summary>Ce que l'édition sait de la validation écrite ; <c>Dossier</c> nul : un non-inscrit, <c>Gestion</c> est alors son numéro.</summary>
    private sealed record Validee(int Demande, string NumeroDemande, int? Dossier, string Gestion, int? Entreprise, string Designation,
                                  string Siren, int Famille, FluxCommandeWeb? Flux, int? Operateur);

    /// <summary>Les états d'endettement. Les certificats sont composés sur les données du greffe par DecisionsCommandesWeb.</summary>
    internal static List<DocumentValidation>? Composer(IReadOnlyDictionary<string, string> valeurs, int famille)
    {
        string[] champs = [RoutesTraitementCommandesWeb.ChampTypes, RoutesTraitementCommandesWeb.ChampQuantite];
        if (!champs.Any(valeurs.ContainsKey)) return null;
        static int Entier(string? v) => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
        var documents = new List<DocumentValidation>();
        if (famille is 2 or 11 or 12)
        {
            string[] types = [.. (valeurs.GetValueOrDefault(RoutesTraitementCommandesWeb.ChampTypes) ?? "")
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.ToUpperInvariant()).Distinct(StringComparer.Ordinal)];
            var quantite = Entier(valeurs.GetValueOrDefault(RoutesTraitementCommandesWeb.ChampQuantite));
            if (types.Length > 0 && quantite > 0) documents.Add(new(MaquetteEtatEndettement, quantite, types));
        }
        documents.Add(new(MaquetteLettre, 1, []));
        return documents;
    }

    /// <summary>
    /// Pose les documents de la validation dans la file des éditions, derrière un point de sauvegarde de la transaction du geste : rend
    /// les libellés posés, ou le message de NéoRIG qui dit pourquoi rien ne l'est (la validation, elle, reste écrite).
    /// </summary>
    private static async Task<(List<string> Editees, string? Echec)> EditerAsync(GesteEnCours geste, Validee v, List<DocumentValidation>? documents,
                                                                               IReadOnlyDictionary<string, EnvoisCommandesWeb.Mail> mails, CancellationToken ct)
    {
        const string Point = "EditionCommandeWeb";
        await geste.Transaction.SaveAsync(Point, ct);
        try
        {
            var (editees, motif) = await EcrireEditionsAsync(geste, v, documents ?? [], mails, ct);
            if (motif is null) return (editees, null);
            await geste.Transaction.RollbackAsync(Point, ct);
            return ([], NonEditable(motif));
        }
        catch (SqlException e)
        {
            // Un échec, ou une exception, de l'édition ne défait pas la validation : il est rendu à l'écran (TraiterCommandeWebService.cs:28-33).
            await geste.Transaction.RollbackAsync(Point, ct);
            return ([], EchecTechnique(e.Message));
        }
    }

    /// <summary>Les contrôles de NéoRIG avant toute écriture (EditionEtatEndettementRequi.PreparerAsync, EditionCertificatsRequi.PreparerAsync)
    /// puis les écritures ; rend le motif d'un contrôle refusé, sans rien avoir écrit.</summary>
    private static async Task<(List<string> Editees, string? Motif)> EcrireEditionsAsync(GesteEnCours geste, Validee v,
                                                                                        List<DocumentValidation> documents,
                                                                                        IReadOnlyDictionary<string, EnvoisCommandesWeb.Mail> mails,
                                                                                        CancellationToken ct)
    {
        var etat = documents.FirstOrDefault(d => d.Maquette == MaquetteEtatEndettement && d.Certificat is null);
        var lettre = documents.FirstOrDefault(d => d.Maquette == MaquetteLettre && d.Certificat?.Fusion is null);
        var certificats = documents.Where(d => d.Certificat is { Fusion: null, Vue.Lettre: false }).ToList();
        var substitutions = documents.Where(d => d.Certificat?.Fusion is not null).ToList();
        if (documents.Count == 0) return ([], "aucun document à éditer");
        // Saisie au guichet exclue plus haut : sans flux, pas de destinataire (EditionValidationDemandeEditionV2.cs:521-525).
        if (v.Flux is null) return ([], "aucun flux reçu");
        if (v.Entreprise is not { } entreprise) return ([], "l'entreprise du dossier rattaché est introuvable");
        await using (var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ct, new SqlParameter("@d", v.Demande)))
            if (await r.ReadAsync(ct)) return ([], "ses documents ont déjà été édités");

        ParametreEtat? parametre = null;
        if (etat is not null && (parametre = await ParametreEtatAsync(geste, ct)) is null)
            return ([], $"la maquette {MaquetteEtatEndettement} n'est pas paramétrée");
        var signature = lettre is null ? null : await ReglageAsync(geste, ParametreSignature, ct);
        if (lettre is not null && string.IsNullOrWhiteSpace(signature)) return ([], $"le paramètre {ParametreSignature} n'est pas renseigné");
        var sceau = certificats.Count == 0 ? null : await ReglageAsync(geste, ParametreSceau, ct);
        if (certificats.Count > 0 && string.IsNullOrWhiteSpace(sceau)) return ([], $"le paramètre {ParametreSceau} n'est pas renseigné");
        var libelles = await LibellesModelesAsync(geste, certificats.Select(c => c.Maquette), ct);
        var absents = certificats.Select(c => c.Maquette).Where(m => !libelles.ContainsKey(m)).Distinct(StringComparer.Ordinal).ToList();
        if (absents.Count > 0) return ([], $"la maquette {string.Join(", ", absents)} n'est pas paramétrée dans ce greffe");
        var rectoVerso = await ReglageAsync(geste, "REQUI_RECTO_VERSO", ct) != "0";
        // L'imprimante choisie et la file du greffe (FileEdition.ResoudreAsync) : une imprimante non déclarée, une file absente n'éditent rien.
        var (sortie, refusSortie) = await EnvoisCommandesWeb.ResoudreAsync(geste, ct);
        if (sortie is null) return ([], refusSortie);
        var imprimante = sortie.Imprimante;

        // Les certificats se composent depuis l'entité de la demande (EditionCertificatsRequi.cs:365-376) et portent leur date.
        if (certificats.Count > 0 || substitutions.Count > 0)
        {
            if (!(await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct)).Contains("DMND_ID_AUTRE"))
                return ([], "rattachement de l'entreprise indisponible");
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_AUTRE = @e WHERE DMND_ID_DMND = @d", ct,
                new SqlParameter("@e", entreprise), new SqlParameter("@d", v.Demande));
            // NéoRIG 75b5223b3 EditionCertificatsRequi.cs:410-429. Le CNO ne porte pas DATE_CERTIFICAT.
            async Task Variable(string nom, string valeur) => await geste.InsererAsync("v2.PSEUDO_VARIABLE", "PSDVR_CPT", new Dictionary<string, object?>
            {
                ["PSDVR_ID_DEMANDE"] = v.Demande, ["PSDVR_NOM_VARIABLE"] = nom, ["PSDVR_VALEUR_VARIABLE"] = valeur,
            }, ct);
            if (v.Famille == 5 && certificats.Count > 0) await Variable("DATE_CERTIFICAT", geste.Maintenant.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
            if (certificats.Select(c => c.Certificat?.Etablissement).FirstOrDefault(id => id.HasValue) is { } site)
                await Variable("ETBLS_PARUTION", EditionsV2.Texte(site));
        }

        var destinataire = Destinataire(v.Flux);
        var idDestinataire = await DestinataireAsync(geste, destinataire, ct);
        var rangement = await sortie.RangerAsync(geste, ct);
        Dictionary<string, object?> Sortir(string maquette)
            => new(rangement.Concat(EnvoisCommandesWeb.Colonnes(mails.GetValueOrDefault(maquette))), StringComparer.OrdinalIgnoreCase);
        var editees = new List<string>();
        // La lettre d'envoi s'écrit EN PREMIER (le plus petit identifiant, en tête de l'enveloppe) ; son rang : 1 devant un état,
        // le dernier derrière des certificats (EditionCertificatsRequi.cs:402-416).
        if (lettre is not null)
        {
            await Lot1Async(geste, v, destinataire, idDestinataire, MaquetteLettre, LibelleLettre, lettre.Exemplaires, signature!, "NORMAL",
                            etat is not null ? 1 : certificats.Count + 1, rectoVerso, imprimante, Sortir(MaquetteLettre), ct);
            editees.Add(LibelleLettre.Trim());
        }
        var rang = 0;
        foreach (var certificat in certificats)
        {
            var champs = Sortir(certificat.Maquette);
            champs["DMNED_AFF_AVANT_IMPRESSION"] = certificat.Certificat!.Vue.AvantImpression;
            await Lot1Async(geste, v, destinataire, idDestinataire, certificat.Maquette, libelles[certificat.Maquette], certificat.Exemplaires,
                            sceau!, "SECURISE", ++rang, rectoVerso, imprimante, champs, ct);
            editees.Add(libelles[certificat.Maquette]);
        }
        // NéoRIG 75b5223b3, EditionCertificatsRequi.cs:472-545. La lettre dédiée précède son certificat.
        foreach (var document in substitutions)
        {
            var piece = document.Certificat!;
            var f = piece.Fusion!;
            if (f.Procedure is { } idProcedure)
                await TracerFailliteAsync(geste, idProcedure, ct);
            await EditionsV2.DemandeEditionAsync(geste, v.Demande, EditionsV2.SansParametre(piece.Vue.Libelle, f.Generation),
                piece.Vue.Libelle, f.Source, f.Identifiant, sortie.File, imprimante, ct,
                Entete(v, destinataire, document.Exemplaires, f.RectoVerso, f.Papier,
                    $"<PARAMETRES HAS_OBSERVATION=\"0\" NUM_DEMANDE=\"{v.NumeroDemande}\" />", new(Sortir(document.Maquette))
                    {
                        ["DMNED_CODE_MAQUETTE"] = document.Maquette, ["DMNED_CODE_PROCESSUS"] = f.Processus,
                        ["DMNED_LIBELLE_SOURCE"] = v.NumeroDemande, ["DMNED_LES_NUMEROS"] = f.Numero ?? v.Gestion,
                        ["DMNED_AFF_AVANT_IMPRESSION"] = piece.Vue.AvantImpression,
                    }));
            editees.Add(piece.Vue.Libelle);
        }
        if (etat is not null)
        {
            // Les inscriptions du débiteur (EditionEtatEndettementRequi.cs:93-119, :185-205) : EnvoisCommandesWeb.DebiteurAsync.
            var debiteur = await EnvoisCommandesWeb.DebiteurAsync(geste, entreprise, etat.Types, ct);
            if (debiteur.AutresInscriptions)
                await geste.InsererAsync("v2.PSEUDO_VARIABLE", "PSDVR_CPT", new Dictionary<string, object?>
                {
                    ["PSDVR_ID_DEMANDE"] = v.Demande, ["PSDVR_NOM_VARIABLE"] = EnvoisCommandesWeb.AutresInscriptions,
                    ["PSDVR_VALEUR_VARIABLE"] = EnvoisCommandesWeb.ValeurAutresInscriptions,
                }, ct);
            var commande = await geste.InsererAsync("v2.COMMANDE_ETAT_ENDETTEMENT", "CMDEND_ID_CMDEND", new Dictionary<string, object?>
            {
                ["CMDEND_ID_DMND"] = v.Demande, ["CMDEND_TYPE_INS_CMND"] = string.Join(",", etat.Types), ["CMDEND_KBIS"] = false,
                ["CMDEND_CERTIF_NON_FAILLITE"] = false, ["CMDEND_ETAT_TRAITEMENT"] = "4", ["CMDEND_ORIGINE"] = "ENTREPRISE",
                ["CMDEND_ID_ENTRP"] = entreprise, ["CMDEND_ID_DBEND"] = debiteur.Id, ["CMDEND_ID_ADRBS_CONCERNANT"] = debiteur.Adresse,
            }, ct);
            await EditionsV2.DemandeEditionAsync(geste, v.Demande, EditionsV2.SansParametre(LibelleEtat, parametre!.TypeGeneration), LibelleEtat,
                "CMD_ETAT_END", EditionsV2.Texte(commande), sortie.File, imprimante, ct, Entete(v, destinataire, etat.Exemplaires, parametre.RectoVerso,
                    parametre.TypePapier, $"<PARAMETRES HAS_OBSERVATION=\"0\" NUM_DEMANDE=\"{v.NumeroDemande}\" />", new(Sortir(MaquetteEtatEndettement))
                    {
                        ["DMNED_CODE_MAQUETTE"] = parametre.Maquette, ["DMNED_CODE_PROCESSUS"] = parametre.Processus,
                        // Le débiteur à l'adresse retenue nomme la source, sinon le dossier (EditionEtatEndettementRequi.cs:113-119).
                        ["DMNED_LIBELLE_SOURCE"] = debiteur.Id is null ? v.Designation : debiteur.Nom ?? "",
                        ["DMNED_LES_NUMEROS"] = v.Siren.Length > 0 ? v.Siren : null,
                    }));
            editees.Add(LibelleEtat);
        }
        foreach (var piece in documents.Where(d => d.Correction is not null))
            if (await RattacherCorrectionAsync(geste, v, piece, ct) is { } erreur)
                return ([], erreur);
        return (editees, null);
    }

    // Vérifier dans la transaction ce que le service d'édition trouvera réellement, y compris les exemplaires.
    private static async Task<bool> EditionsConformesAsync(GesteEnCours geste, int demande, List<DocumentValidation> pieces, CancellationToken ct)
    {
        var attendues = pieces.Select(p => (p.Maquette, p.Exemplaires)).ToList();
        await using var lignes = await geste.LireAsync("""
            SELECT DMNED_CODE_MAQUETTE, DMNED_NOMBRE_EXEMPLAIRE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND=@demande
            """, ct, new SqlParameter("@demande", demande));
        while (await lignes.ReadAsync(ct))
            if (lignes.IsDBNull(0) || lignes.IsDBNull(1) ||
                !attendues.Remove((lignes.GetString(0).Trim(), Convert.ToInt32(lignes[1], CultureInfo.InvariantCulture))))
                return false;
        return attendues.Count == 0;
    }

    // NéoRIG 75b5223b3, src/RIG.Infrastructure/Edition/EditionCertificatsRequi.cs:523-545.
    private static async Task TracerFailliteAsync(GesteEnCours geste, int procedure, CancellationToken ct)
    {
        int ordre;
        string? type;
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL(MAX(EVNPR_NUM_ORDRE),0)+1,
                (SELECT R_CODEEVEPRO_TYPE_EVE_PRO FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR='CERTFAILL')
            FROM v2.EVENEMENT_PROCEDURE WITH (UPDLOCK,HOLDLOCK) WHERE EVNPR_ID_PRCLL=@id
            """, ct, new SqlParameter("@id", procedure)))
        {
            await r.ReadAsync(ct);
            ordre = r.GetInt32(0);
            type = r[1] as string;
        }
        await geste.InsererAsync("v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", new Dictionary<string, object?>
        {
            ["EVNPR_ID_PRCLL"] = procedure, ["EVNPR_NUM_ORDRE"] = checked((short)ordre),
            ["EVNPR_NUMERO_SOURCE"] = Guid.NewGuid().ToString("D").ToUpperInvariant(),
            ["EVNPR_CODE_EVE_PRO"] = "CERTFAILL", ["EVNPR_TYPE_EVE_PRO"] = type, ["EVNPR_DATE"] = geste.Maintenant.Date,
            ["EVNPR_AUTEUR"] = geste.Agent.CompteWindows, ["EVNPR_TEXTE"] = $"Certificat de faillite délivré par {geste.Agent.CompteWindows}",
        }, ct);
    }

    /// <summary>Une ligne lot un (LIGNE_EDITION) et la demande d'édition RIG_LOT_UN qui la désigne, sourcée sur le dossier
    /// (EditionCertificatsRequi.AjouterAsync :530-556, EcritureRequiV2.Entete et Sourcer) ; sur un non-inscrit, sans source ni numéros.</summary>
    private static async Task Lot1Async(GesteEnCours geste, Validee v, (string Nom, string Bloc, string? CodePostal, string? Localite) destinataire,
                                        int idDestinataire, string maquette, string libelle, int exemplaires, string sceau, string bac, int numOrdre,
                                        bool rectoVerso, string imprimante, Dictionary<string, object?> sortie, CancellationToken ct)
    {
        var ligne = await LignesEditionV2.AjouterAsync(geste, v.Demande, maquette, (short)numOrdre, imprimante, sceau.Trim(), ct, (short)exemplaires, bac,
                                                       rectoVerso, idDestinataire, v.Operateur);
        await EditionsV2.DemandeEditionAsync(geste, v.Demande, EditionsV2.SansParametre(libelle, "RIG_LOT_UN"), libelle, v.Dossier is null ? null : "DOSSIER_RCS",
            v.Dossier is { } dossier ? EditionsV2.Texte(dossier) : null, sortie.GetValueOrDefault("DMNED_LOT") as string, imprimante, ct, Entete(v, destinataire, exemplaires, rectoVerso, bac,
                $"<PARAMETRES GARDER_EDITION_LOT1=\"1\" NUM_DEMANDE=\"{v.NumeroDemande}\" />", new(sortie, StringComparer.OrdinalIgnoreCase)
                {
                    ["DMNED_CODE_MAQUETTE"] = maquette, ["DMNED_CODE_PROCESSUS"] = "REQUI", ["DMNED_ID_LGEDT"] = ligne,
                    ["DMNED_LIBELLE_SOURCE"] = v.NumeroDemande, ["DMNED_LES_NUMEROS"] = v.Dossier is null ? null : v.Gestion,
                }));
    }

    /// <summary>EcritureRequiV2.Entete (EcritureRequiV2.cs:57-91) : ce qu'une demande d'édition de la validation porte en plus des
    /// valeurs de création de RIG v2 (EditionsV2.DemandeEditionAsync).</summary>
    private static Dictionary<string, object?> Entete(Validee v, (string Nom, string Bloc, string? CodePostal, string? Localite) destinataire,
                                                      int exemplaires, bool rectoVerso, string papier, string parametres,
                                                      Dictionary<string, object?> propres)
    {
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["DMNED_TYPE_PAPIER"] = papier, ["DMNED_TYPE_DESTINATAIRE"] = "LIBRE", ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)exemplaires,
            ["DMNED_RECTO_VERSO"] = rectoVerso, ["DMNED_PARAMETRE_GENERATION"] = parametres,
            ["DMNED_DESIGNATION_DESTINATAIRE"] = destinataire.Nom, ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = destinataire.Bloc,
            ["DMNED_NB_TENTATIVES"] = 0, ["DMNED_MODE_ENVOI"] = 8,
        };
        foreach (var (colonne, valeur) in propres) valeurs[colonne] = valeur;
        return valeurs;
    }

    /// <summary>DestinataireLivraison.Depuis (EditionEtatEndettementRequi.cs:250-262) : le nom (1re ligne), le bloc (lignes et ville
    /// séparées par « | »), le code postal et la localité, tronqués aux colonnes d'INFO_DESTINATAIRE.</summary>
    private static (string Nom, string Bloc, string? CodePostal, string? Localite) Destinataire(FluxCommandeWeb flux)
    {
        static string Couper(string s, int n) => s.Length <= n ? s : s[..n];
        var nom = flux.LignesLivraison.FirstOrDefault() ?? "";
        return (Couper(nom, 255), Couper(string.Join("|", flux.Livraison), 800),
                flux.CodePostalLivraison is { } cp ? Couper(cp, 9) : null, flux.LocaliteLivraison is { } l ? Couper(l, 35) : null);
    }

    /// <summary>EcritureRequiV2.Destinataire (EcritureRequiV2.cs:35-45) : l'INFO_DESTINATAIRE que partagent les lignes de la demande.</summary>
    private static async Task<int> DestinataireAsync(GesteEnCours geste, (string Nom, string Bloc, string? CodePostal, string? Localite) d,
                                                     CancellationToken ct)
    {
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.INFO_DESTINATAIRE", ct);
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["INFDS_TRANSMISSION"] = "IMP", ["INFDS_DATE_EN_TETE"] = geste.Maintenant, ["INFDS_NOM_DESTINATAIRE"] = d.Nom,
            ["INFDS_FORMAT_NON_STRUCTURE"] = true, ["INFDS_BLOC_ADRESSE"] = d.Bloc, ["INFDS_CODE_POSTAL"] = d.CodePostal,
            ["INFDS_LOCALITE_POSTALE"] = d.Localite, ["INFDS_CLIENT"] = false,
            // Les DEFAULT de RIG_DEV (INFO_DESTINATAIRE, lu le 28/11/2026), que la base V3 ne recopie pas.
            ["INFDS_LOT_PRET"] = false, ["INFDS_LOT_TRANSMIS"] = false,
        };
        // INFDS_TRANSMISSION fait la ligne : toujours écrite (une table qui ne l'a pas lève, rien d'écrit).
        return await geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS",
            valeurs.Where(x => x.Key == "INFDS_TRANSMISSION" || presentes.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value), ct);
    }

    /// <summary>Le paramètre d'édition de l'état (PARAMETRE_EDITION LOT2_ETAT_END_RSM) ; null s'il n'existe pas.</summary>
    internal sealed record ParametreEtat(string TypeGeneration, string Maquette, string? Processus, string TypePapier, bool RectoVerso);

    internal static async Task<ParametreEtat?> ParametreEtatAsync(GesteEnCours geste, CancellationToken ct, string code = MaquetteEtatEndettement)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct);
        if (!colonnes.Contains("PRMED_CODE")) return null;
        string C(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        await using var r = await geste.LireAsync($"""
            SELECT {C("PRMED_TYPE_GENERATION")}, {C("PRMED_CODE_MAQUETTE")}, {C("PRMED_CODE_PROCESSUS")}, {C("PRMED_TYPE_PAPIER")}, {C("PRMED_RECTO_VERSO")}
            FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @code
            """, ct, new SqlParameter("@code", code));
        if (!await r.ReadAsync(ct)) return null;
        string Ou(string colonne, string defaut) => FormeLigne.Texte(r, colonne).Trim() is { Length: > 0 } t ? t : defaut;
        return new ParametreEtat(Ou("PRMED_TYPE_GENERATION", GenerationEtat), Ou("PRMED_CODE_MAQUETTE", code),
                                 FormeLigne.Texte(r, "PRMED_CODE_PROCESSUS").Trim() is { Length: > 0 } pr ? pr : null, Ou("PRMED_TYPE_PAPIER", "SECURISE"),
                                 r["PRMED_RECTO_VERSO"] is bool rv && rv);
    }

    /// <summary>Un réglage du greffe (soc.Reglage, le PARAMETRAGE de RIG v2 repris : SOC-003_reglages.sql) ; null s'il n'existe pas.</summary>
    internal static async Task<string?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && r["Valeur"] is string valeur ? valeur.Trim() : null;
    }

    /// <summary>Le libellé de chaque maquette au référentiel du greffe (CODE_MODELE_DOC) : une maquette absente n'est pas déployée.</summary>
    internal static async Task<Dictionary<string, string>> LibellesModelesAsync(GesteEnCours geste, IEnumerable<string> maquettes, CancellationToken ct)
    {
        var libelles = new Dictionary<string, string>(StringComparer.Ordinal);
        var demandees = maquettes.Distinct(StringComparer.Ordinal).ToList();
        if (demandees.Count == 0 || (await EditionsV2.ColonnesAsync(geste, "v2.CODE_MODELE_DOC", ct)).Count == 0) return libelles;
        var parametres = demandees.Select((m, i) => new SqlParameter($"@m{i}", m)).ToArray();
        await using var r = await geste.LireAsync($"""
            SELECT R_CODEMODELE_VALEUR, R_CODEMODELE_LIBELLE_ECRAN FROM v2.CODE_MODELE_DOC
            WHERE R_CODEMODELE_VALEUR IN ({string.Join(", ", parametres.Select(p => p.ParameterName))})
            """, ct, parametres);
        while (await r.ReadAsync(ct))
            libelles[FormeLigne.Texte(r, "R_CODEMODELE_VALEUR").Trim()] = FormeLigne.Texte(r, "R_CODEMODELE_LIBELLE_ECRAN").Trim();
        return libelles;
    }

    /// <summary>NomDemandeCommandeWeb.Pour (NomDemandeCommandeWeb.cs:17-38) : l'origine, la référence sans son préfixe, la date.</summary>
    internal static string NomDemande(string origine, string reference, DateTime dateCommande)
    {
        var date = dateCommande.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var tiret = reference.IndexOf('-', StringComparison.Ordinal);
        var sansPrefixe = tiret > 0 && (reference.StartsWith("IG-", StringComparison.OrdinalIgnoreCase)
                                        || reference.StartsWith("SL-", StringComparison.OrdinalIgnoreCase)
                                        || reference.StartsWith("MAN-", StringComparison.OrdinalIgnoreCase))
            ? reference[(tiret + 1)..] : reference;
        return origine switch
        {
            "SL" => $"Site local - N° {sansPrefixe} du {date}",
            "MAN" => $"Guichet — saisie du {date}",
            _ => $"Infogreffe - N° {sansPrefixe} du {date}",
        };
    }

    /// <summary>L'opérateur dans les tables de RIG v2 : l'utilisateur V2 du compte (soc.Compte.IdV2), vide s'il n'en a pas.</summary>
    internal static async Task<int?> OperateurAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct,
                                                  new SqlParameter("@c", geste.Agent.CompteWindows));
        return await r.ReadAsync(ct) && r["IdV2"] is int v ? v : null;
    }
}
