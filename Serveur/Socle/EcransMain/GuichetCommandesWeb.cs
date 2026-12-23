using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB) : LA SAISIE AU GUICHET écrite dans la base du greffe. Lot 3 du plan « Commandes web : parité
/// complète avec NéoRIG à jour » (03/12/2026). Joués par les routes RoutesGuichetCommandesWeb (ModuleCommandesWeb.cs) dans la transaction
/// et le journal des gestes du socle (GesteFaitMain) : écritures v2.* et rec.* seulement.
///
/// SOURCE : NéoRIG, origin/dev de D:\RIG-V3 (lu sans y toucher), qui reprend le REQUI de RIG v2 (frmRechLET.cs, PROC_RECH_LET.cs) :
///   - CRÉER (« Nouvelle commande », « Ajouter une commande ») : SaisirCommandeManuelleService.CreerAsync
///     (src\RIG.Application\Rcs\CommandesWeb\SaisirCommandeManuelleService.cs:69-128) -- la famille contrôlée (Verifier :198-210,
///     CommandesWebErrors.FamilleInconnue) ; la numérotation du greffe sérialisée (CommandeManuelleRepository.cs:19-31 : sp_getapplock,
///     que le socle refuse -- EXEC -- : ici la lecture des références sous UPDLOCK, HOLDLOCK, qui fait attendre l'autre guichet de la même
///     façon) ; la référence « MAN-nnnn » suivante (NumeroCommandeManuelle.Suivante, références lues :33-45, chiffres seuls) ; le premier
///     dossier crée la demande REQUI (CodeProcessusSaisieGuichet.Requi), qualifiée « Q » et en cours (DemandeCycleDeVie.CreerAsync :90-162),
///     nommée « Guichet — saisie du jj/mm/aaaa » (NomDemandeCommandeWeb.cs:17-28) ; une commande ajoutée au groupement en partage la
///     référence et la REQUI (DemandeDuGroupementAsync :112-122 ; sinon GroupementManuelIntrouvable) et prend le n° de suivi suivant
///     (« », « 2 », « 3 »…, UQ_CMDWB_COMMANDE, InsererAsync :47-91) ; la commande naît « à saisir » (S), produit « MAN », un exemplaire ;
///   - ANNULER : SaisirCommandeManuelleService.AnnulerAsync (:167-196) -- la commande MAN pas encore traitée (S, A, T) supprimée
///     (SupprimerNonTraiteeAsync :131-152, sinon SaisieManuelleNonModifiable), la REQUI abandonnée avec la dernière commande qui la porte
///     (DemandeCycleDeVie.AbandonnerAsync : qualifiée « Q » -> supprimée « X », plus en cours) ;
///   - VALIDER : CommandesWebViewModel.ValiderSaisieAsync (:1688-1858) puis ValiderSaisieGuichetService.ValiderAsync (:75-205) -- les
///     clients d'abord (ClientsCommandeManuelleRegle.Resoudre, ClientsCommandeManuelle.cs:66-86 : FactureManquante, DestinataireManquant),
///     le panier (SaisieGuichet.Creer, SaisieGuichet.cs:115-150 : panier vide, dossier vide, quantité nulle, inscriptions sans adresse,
///     type inconnu, doublon) ; chaque dossier reçoit sa commande dans le groupement et ses informations saisies (PreparerLesCommandesAsync
///     :1866-1920 : la dénomination et le SIREN du dossier, le requérant = le client facturé ; EnregistrerAsync :132-163, « S » -> « A ») ;
///     puis les contrôles avant écriture (LireEtControlerAsync :115-167 : commande MAN, transition, même REQUI, processus REQUI, cible lue) ;
///     les écritures (EcrireAsync :170-219) : l'AFFAIRE « REQUI » (SaisieGuichetRepository.CreerAffaireAsync), les lignes COMMANDE de
///     chaque dossier (EcrireLignesCommandeAsync ; DossierSaisi.LignesCommande, SaisieGuichet.cs:67-92 ; provenance « REQUI », remise au
///     guichet), une demande LPLURI par dossier « REQUI de la n° - nom » (NomDemandeLpluri :55-64) rattachée à l'affaire, au dossier, à son
///     entreprise et à son n° de gestion (RattacherDemandeAsync), la commande validée « V » sur elle ; le client facturé (EXPRIMER) et le
///     destinataire (INFO_DESTINATAIRE, DestinataireClient.cs) sur la REQUI (EcrireClientsAsync, CommandeWebTraitementRepository.cs:190-222 :
///     un destinataire sans adresse refuse, sauf remise au guichet -- TraitementCommandeWebErrors.ClientSansAdresse) ; la REQUI reprend le
///     premier dossier et porte les numéros des LPLURI (NomDemandeRequi.cs) ; les LPLURI closes « V » ;
///   - LA FACTURE (ValiderSaisieAsync :1806-1834) : non facturable, la REQUI se clôt tout de suite ; sinon les articles de toute la saisie
///     sur la REQUI (ArticlesFactureCommandeManuelle.PourSaisie, ArticlesFactureCommandeManuelle.cs:58-91 ; frais postaux :
///     FraisPostauxCommandeManuelle, ClientsCommandeManuelle.cs:38-55), tarifés comme TarificationGuichet.cs:15-90 (correspondance,
///     article actif, composition d'un titre, titre lié) -- un article absent n'écrit rien (Facture_ArticleAbsent) ; puis la facture.
///     ÉCART ASSUMÉ (IFacturationV2 / FacturationV2.cs) : NéoRIG ouvre PROC_FACTURE_EXE de RIG v2 sur la REQUI ; la V3 écrit la facture
///     elle-même par les règles de Facture.Sauve qu'elle a déjà (EcritureFactures.FacturerDemandeAsync), derrière un point de sauvegarde :
///     une facture refusée laisse la saisie validée et la REQUI ouverte, « à facturer », comme NéoRIG quand la fenêtre V2 est fermée sans
///     facturer (Facture_AReprendre) ; faite, la REQUI se clôt (TerminerFacturationAsync) ;
///   - LE CLIENT : ChoisirClientGuichetService (src\RIG.Application\Rcs\CommandesWeb\ClientsGuichet\ChoisirClientGuichetService.cs) et
///     ClientDiversRepository.cs -- l'intéressé (l'entreprise du dossier, son adresse), le premier dirigeant non supprimé d'un dossier qui
///     n'est ni A1, A2, I1 ni I2 (« prénom nom », ou la dénomination d'une personne morale : ClientDiversRegle.IdentiteDirigeant), ou un
///     nouveau client divers tapé (ClientDiversRegle.Preparer : NomManquant, AdresseIncomplete) ; un client divers identique est repris
///     (même nom à la même adresse, et même civilité et prénom pour un client tapé ; jamais un client en compte ni le compte d'attente
///     EcritureClients.CompteClientAttente), réactivé s'il dormait ; sinon créé comme la V2 et comme la facture d'un dépôt de la V3
///     (FacturationV2.EcrireAsync) : type « D », abrégé TEMPO puis « DI » + identifiant sur 8 chiffres, mode « CH », compte du greffe
///     (GRPAR_COMPTE_CLT_DIVERS, sinon 41100100), adresse par défaut recopiée (CreationPcV2.AjouterAdresseClientAsync), l'agent rattaché
///     (rec.Client.IdCompteRattachement, comme EcritureClients) ; la RECHERCHE (RechercherClientsService.cs, ClientRepository.cs) : deux
///     caractères au moins, début du nom ou abrégé égal, clients actifs, 30 au plus.
///   - LES ÉDITIONS (EditionValidationCommandeWeb.EditerLotAsync) : les documents sur chaque LPLURI, la lettre et la facture sur la REQUI, par
///     l'écrivain du REQUI que la saisie partage avec « Réquisitions » (EcritureDocumentsRequi.cs) ; un échec ne défait pas la validation et se dit.
/// NON REPRIS (nommés) : le mail des documents de la saisie ; le certificat de
/// non-opposition (contrôle de délivrance, lot 8 du plan) et les non-inscrits (lot 4) refusent ; la décomposition de la voie d'un
/// client tapé (procédure V2 RigInsertAdresseBaseEx : la V3 garde la voie telle que tapée, comme EcrivainNonInscrits).
/// TRACE : famille « demande » (la saisie), « client » (le client retenu).
/// </summary>
// fix-ok: fichier neuf du lot 3 (plan-d8defb72) ; cause de depart mesuree : NouvelleCommande, EnregistrerSaisie et AnnulerSaisie etaient
// refuses en base (Pont/EcranCommandesWebBase.cs, SansEcriture) et Valider d'une commande MAN rendait SansClients, rien d'ecrit.
public static class GuichetCommandesWeb
{
    /// <summary>Les gestes de chaque route : tout autre type est refusé, rien d'écrit.</summary>
    public static readonly IReadOnlyCollection<TypeGeste> GestesCreer = [TypeGeste.Creer], GestesAnnuler = [TypeGeste.Supprimer],
                                                         GestesValider = [TypeGeste.Decider], GestesClient = [TypeGeste.Agir];

    /// <summary>Les processus des demandes de la saisie (CodeProcessusSaisieGuichet.cs:18-22).</summary>
    public const string Requi = "REQUI", Lpluri = "LPLURI";

    /// <summary>SaisieGuichet.LongueurMaxNomDemande.</summary>
    public const int LongueurMaxNomDemande = 255;

    // ------------------------------------------------------------------------- les messages de NéoRIG, au mot près

    /// <summary>CommandesWebErrors (CommandesWebErrors.cs:12-89).</summary>
    public const string FamilleInconnue = "Choisissez le type de la commande.";
    public const string SirenInvalide = "Le SIREN doit comporter 9 chiffres.";
    public const string NonModifiable = "Cette commande n'est plus modifiable. Actualisez la liste.";
    public const string GroupementIntrouvable = "Ce groupement de commandes au guichet n'existe plus. Créez une nouvelle commande.";
    public const string CritereTropCourt = "Tapez au moins deux lettres du nom ou l'abrégé du client.";
    public const string SaisieIncomplete = "Un dossier n'est pas encore enregistré. Enregistrez la saisie avant de la valider.";
    public const string CommandeHorsGuichet = "Un dossier de la saisie n'a pas été saisi au guichet. Retirez-le de la saisie.";
    public const string DemandesDifferentes = "Les dossiers de cette saisie ne sont pas rattachés à la même demande. Créez une nouvelle saisie.";

    /// <summary>ClientsCommandeManuelleErrors (ClientsCommandeManuelle.cs:25-34).</summary>
    public const string FactureManquante = "Choisissez un client à facturer, ou cochez « Non facturable ».";
    public const string DestinataireManquant = "Choisissez un destinataire : les documents lui sont adressés, même remis au guichet.";

    /// <summary>TraitementCommandeWebErrors.ClientSansAdresse (TraitementCommandeWeb.cs:121-123).</summary>
    public const string ClientSansAdresse = "Le destinataire choisi n'a pas d'adresse par défaut : complétez sa fiche client, ou cochez « Remise au guichet ».";

    /// <summary>SaisieGuichetErrors (SaisieGuichet.cs:156-187).</summary>
    public const string PanierVide = "La saisie ne porte aucun dossier.";
    public static string DossierVide(string nom) => $"Le dossier « {nom} » ne porte aucun produit.";
    public static string QuantiteNulle(string nom) => $"Le dossier « {nom} » commande un produit en quantité nulle ou négative.";
    public static string AdresseManquante(string nom) => $"Le dossier « {nom} » porte des inscriptions sans adresse : leurs titres seraient en quantité nulle.";
    public static string TypeInconnu(string code) => $"Type d'inscription inconnu : « {code} ».";
    public static string Doublon(string nom) => $"Le dossier « {nom} » est déjà dans la saisie.";

    /// <summary>ClientDiversErrors (ClientDivers.cs:26-49) et Client_AucunTrouve (Libelles.resx).</summary>
    public const string NomManquant = "Saisissez le nom du client.";
    public const string AdresseIncomplete = "Saisissez l'adresse du client : voie, code postal et ville.";
    public const string SansAdresse = "Cette personne n'a pas d'adresse en base : elle ne peut pas être retenue comme client.";
    public const string AucunInteresse = "Retenez d'abord le dossier ou le non-inscrit de la commande.";
    public const string AucunDirigeant = "Ce dossier n'a pas de dirigeant à retenir comme client.";
    public const string AucunTrouve = "Aucun client actif ne correspond.";
    public static string Plafond(int n) => $"Seuls les {n} premiers clients sont affichés : précisez le nom.";

    /// <summary>Libelles.resx de NéoRIG : SaisieManuelle_Creee, SaisieManuelle_AjouteeAuGroupement, SaisieManuelle_Annulee, Saisie_Validee,
    /// Facture_Faite, Facture_ArticleAbsent.</summary>
    public static string Creee(string reference) => $"Commande {reference} créée : cochez un dossier dans la recherche, puis ses produits ; « Valider » valide toute la saisie.";
    public static string AjouteeAuGroupement(string reference) => $"Commande ajoutée au groupement {reference} : cochez un dossier dans la recherche, puis ses produits ; « Valider » valide toute la saisie.";
    public static string Annulee(string reference) => $"Commande {reference} annulée.";
    public static string Validee(int dossiers, string reference) => $"Saisie validée : {dossiers} dossier(s) sous la référence {reference}.";
    public static string FactureFaite(string bandeau) => $"{bandeau} Facture faite : la demande est close.";
    public static string ArticleAbsent(string bandeau, string code) => $"{bandeau} Article {code} absent du référentiel : la facture n'a pas été ouverte, la demande reste ouverte.";

    /// <summary>La facture refusée par les règles de Facture.Sauve (EcritureFactures) : la saisie reste validée, sa REQUI « à facturer »
    /// (Facture_AReprendre de NéoRIG, sans la fenêtre V2 que la V3 n'ouvre pas).</summary>
    public static string FactureAReprendre(string bandeau, string cause) => $"{bandeau} Facture non faite : la demande reste ouverte, à facturer depuis l'écran Factures ({cause}).";

    /// <summary>Les documents de la saisie posés dans la file des éditions.</summary>
    public static string Editees(int nombre) => $"{nombre} document(s) dans la file des éditions.";

    // ------------------------------------------------------------------------- 1. CRÉER UNE COMMANDE AU GUICHET

    /// <summary>SaisirCommandeManuelleService.CreerAsync : la commande « à saisir », sa REQUI (ou celle de son groupement).</summary>
    public static async Task<IssueGeste> CreerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!int.TryParse(Valeur(geste, RoutesGuichetCommandesWeb.ChampFamille), NumberStyles.None, CultureInfo.InvariantCulture, out var famille)
            || famille is not (2 or 5 or 11 or 12 or 13))
            return IssueGeste.Refuser(FamilleInconnue);
        var groupement = Valeur(geste, RoutesGuichetCommandesWeb.ChampGroupement) is { Length: > 0 } g ? g : null;
        var greffe = await CodeGreffeAsync(geste, ct);
        var operateur = await EcritureCommandesWeb.OperateurAsync(geste, ct);

        // La numérotation du greffe, sérialisée jusqu'à la fin du geste (CommandeManuelleRepository.VerrouillerNumerotationAsync).
        var references = new List<string>();
        await using (var r = await geste.LireAsync("""
            SELECT CMDWB_REFERENCE_COMMANDE FROM v2.COMMANDE_WEB WITH (UPDLOCK, HOLDLOCK)
            WHERE CMDWB_ORIGINE = 'MAN' AND CMDWB_CODE_GREFFE = @g AND CMDWB_REFERENCE_COMMANDE LIKE 'MAN-%'
            """, ct, new SqlParameter("@g", greffe)))
            while (await r.ReadAsync(ct)) references.Add(FormeLigne.Texte(r, "CMDWB_REFERENCE_COMMANDE").Trim());

        string reference;
        int demande;
        string? numeroDemande = null;
        if (groupement is null)
        {
            reference = ReferenceSuivante(references);
            var (creee, refus) = await DemandeAsync(geste, Requi, EcritureCommandesWeb.NomDemande("MAN", reference, geste.Maintenant), operateur, ct);
            if (creee is null) return IssueGeste.Refuser(refus!);
            (demande, numeroDemande) = creee.Value;
        }
        else
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) CMDWB_ID_DMND FROM v2.COMMANDE_WEB
                WHERE CMDWB_CODE_GREFFE = @g AND CMDWB_ORIGINE = 'MAN' AND CMDWB_REFERENCE_COMMANDE = @r AND CMDWB_ETAT IN ('S', 'A', 'T')
                ORDER BY CMDWB_ID_CMDWB
                """, ct, new SqlParameter("@g", greffe), new SqlParameter("@r", groupement));
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(GroupementIntrouvable);
            demande = Convert.ToInt32(r["CMDWB_ID_DMND"], CultureInfo.InvariantCulture);
            reference = groupement;
        }

        var id = await InsererCommandeAsync(geste, greffe, reference, demande, famille, operateur, ct);
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit(groupement is null ? Creee(reference) : AjouteeAuGroupement(reference), [idTexte, reference],
            new TraceGeste("demande", $"la commande au guichet {reference}", idTexte, "a cree", null,
                new { Reference = reference, Famille = famille, Etat = "S", Demande = numeroDemande ?? demande.ToString(CultureInfo.InvariantCulture),
                      Groupement = groupement }));
    }

    /// <summary>NumeroCommandeManuelle.Suivante : « MAN- » et le numéro qui suit le plus haut (chiffres seuls, quatre au moins).</summary>
    internal static string ReferenceSuivante(IEnumerable<string> references)
    {
        var plusHaut = references.Select(r => r.Length > 4 && r.StartsWith("MAN-", StringComparison.OrdinalIgnoreCase)
                                              && int.TryParse(r.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 0)
                                 .DefaultIfEmpty(0).Max();
        return "MAN-" + (plusHaut + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    /// <summary>CommandeManuelleRepository.InsererAsync : la commande « à saisir », au n° de suivi libre de sa référence.</summary>
    private static async Task<int> InsererCommandeAsync(GesteEnCours geste, string greffe, string reference, int demande, int famille, int? operateur,
                                                        CancellationToken ct)
    {
        var suivis = new HashSet<string>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync("""
            SELECT CMDWB_NUMERO_SUIVI FROM v2.COMMANDE_WEB WITH (UPDLOCK, HOLDLOCK) WHERE CMDWB_CODE_GREFFE = @g AND CMDWB_REFERENCE_COMMANDE = @r
            """, ct, new SqlParameter("@g", greffe), new SqlParameter("@r", reference)))
            while (await r.ReadAsync(ct)) suivis.Add(FormeLigne.Texte(r, "CMDWB_NUMERO_SUIVI"));
        var suivi = "";
        for (var rang = 2; suivis.Contains(suivi); rang++) suivi = rang.ToString(CultureInfo.InvariantCulture);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.COMMANDE_WEB", ct);
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["CMDWB_ID_DMND"] = demande, ["CMDWB_CODE_GREFFE"] = greffe, ["CMDWB_ORIGINE"] = "MAN", ["CMDWB_REFERENCE_COMMANDE"] = reference,
            ["CMDWB_NUMERO_SUIVI"] = suivi, ["CMDWB_DATE_COMMANDE"] = geste.Maintenant, ["CMDWB_FAMILLE"] = (byte)famille,
            ["CMDWB_TYPE_PRODUIT"] = "MAN", ["CMDWB_NB_EXEMPLAIRES"] = (short)1, ["CMDWB_SITE_LOCAL"] = false, ["CMDWB_ETAT"] = "S",
            ["CMDWB_ID_UTLST"] = operateur, ["CMDWB_DATE_CREATION"] = geste.Maintenant, ["CMDWB_DATE_MODIFICATION"] = geste.Maintenant,
        };
        return await geste.InsererAsync("v2.COMMANDE_WEB", "CMDWB_ID_CMDWB", valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }

    /// <summary>
    /// DemandeCycleDeVie.CreerAsync (:90-162) : une demande numérotée dans la série DMD (CreationV2.NumeroAsync), qualifiée « Q », en cours,
    /// au processus, avec son nom, son auteur et l'opérateur ; sans affaire (l'affaire de la saisie naît à sa validation).
    /// </summary>
    private static async Task<((int Id, string Numero)? Demande, string? Refus)> DemandeAsync(GesteEnCours geste, string processus, string nom, int? operateur,
                                                                                             CancellationToken ct)
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (null, refus);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct);
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_ETAT_DEMANDE"] = "Q", ["DMND_CODE_PROSS"] = processus, ["DMND_DATE_CREATION"] = geste.Maintenant,
            ["DMND_EN_COURS"] = true, ["DMND_NOM"] = Couper(nom, LongueurMaxNomDemande), ["DMND_NOM_UTILISATEUR"] = Couper(geste.Agent.NomAffiche, 255),
            ["DMND_ID_UTLST"] = operateur,
        };
        var id = await CreationV2.InsererAsync(geste, "v2.DEMANDE", "DMND_ID_DMND",
            valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree : la REQUI naissait sans arrivee ni ligne du rapport. RIG v2 la cree par
        // Demande.CreateDemande (RCS\Exe\PROC_REQUI\frmREQUI.cs:155 ; commande web : Edi\DLL\EdiMetier\EdiCmdWeb\Integrer_Rig\EdiTraitementCommande.cs:267),
        // qui pose l'arrivee, la categorie et la ligne du rapport. Demande ouverte (« Q », en cours) : etat null, la ligne reste ouverte.
        var (_, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, id, processus, null, ct);
        if (refusArrivee is not null) return (null, refusArrivee);
        return ((id, numero), null);
    }

    // ------------------------------------------------------------------------- 2. ANNULER UNE COMMANDE AU GUICHET

    /// <summary>SaisirCommandeManuelleService.AnnulerAsync : la commande pas encore traitée supprimée, la REQUI abandonnée avec la dernière.</summary>
    public static async Task<IssueGeste> AnnulerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!int.TryParse(geste.Demande.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return IssueGeste.Refuser(NonModifiable);
        int demande;
        string reference;
        await using (var r = await geste.LireAsync("""
            SELECT CMDWB_ID_DMND, CMDWB_REFERENCE_COMMANDE FROM v2.COMMANDE_WEB WITH (UPDLOCK)
            WHERE CMDWB_ID_CMDWB = @id AND CMDWB_ORIGINE = 'MAN' AND CMDWB_ETAT IN ('S', 'A', 'T')
            """, ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(NonModifiable);
            demande = Convert.ToInt32(r["CMDWB_ID_DMND"], CultureInfo.InvariantCulture);
            reference = FormeLigne.Texte(r, "CMDWB_REFERENCE_COMMANDE").Trim();
        }
        // L'état est rejoué dans le WHERE : un traitement concurrent fait rendre zéro ligne.
        if (await geste.EcrireAsync("DELETE FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = @id AND CMDWB_ORIGINE = 'MAN' AND CMDWB_ETAT IN ('S', 'A', 'T')",
                                    ct, new SqlParameter("@id", id)) == 0)
            return IssueGeste.Refuser(NonModifiable);
        var abandonnee = false;
        await using (var r = await geste.LireAsync("SELECT TOP (1) 1 FROM v2.COMMANDE_WEB WHERE CMDWB_ID_DMND = @d", ct, new SqlParameter("@d", demande)))
            abandonnee = !await r.ReadAsync(ct);
        // La REQUI porte aussi les autres dossiers de sa saisie : elle ne s'abandonne qu'avec le dernier.
        if (abandonnee) await CloreAsync(geste, demande, "X", ct);
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit(Annulee(reference), [idTexte],
            new TraceGeste("demande", $"la commande au guichet {reference}", idTexte, "a supprime", new { Reference = reference, Demande = demande },
                new { DemandeAbandonnee = abandonnee }));
    }

    /// <summary>La demande close à <paramref name="etat"/> (« X » abandon d'une qualifiée, « V » validée), plus en cours, et sa ligne de
    /// rapport soldée si la base l'a (DemandeCycleDeVie.AbandonnerAsync / CloturerAsync) ; rend le nombre de demandes closes.</summary>
    private static async Task<int> CloreAsync(GesteEnCours geste, int demande, string etat, CancellationToken ct)
    {
        var closes = await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = CASE WHEN @etat = 'X' AND DMND_ETAT_DEMANDE <> 'Q' THEN DMND_ETAT_DEMANDE ELSE @etat END,
                                  DMND_EN_COURS = 0
            WHERE DMND_ID_DMND = @d AND DMND_EN_COURS = 1
            """, ct, new SqlParameter("@etat", etat), new SqlParameter("@d", demande));
        var rapport = await EditionsV2.ColonnesAsync(geste, "v2.LIGNE_RAPP_GENE", ct);
        if (closes > 0 && rapport.Contains("LRPGN_HEURE_FIN") && rapport.Contains("LRPGN_ETAT_DEMANDE_SORTIE"))
            await geste.EcrireAsync("""
                UPDATE v2.LIGNE_RAPP_GENE SET LRPGN_HEURE_FIN = @maintenant, LRPGN_ETAT_DEMANDE_SORTIE = @etat WHERE LRPGN_ID_DMND = @d AND LRPGN_HEURE_FIN IS NULL
                """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@etat", etat), new SqlParameter("@d", demande));
        return closes;
    }

    // ------------------------------------------------------------------------- 3. VALIDER LA SAISIE

    /// <summary>Un produit de la table COMMANDE (LigneCommandeSaisie) : CMMDE_TYPE et sa quantité.</summary>
    internal sealed record LigneCommande(string Type, int Quantite);

    /// <summary>Une case du panneau des types (CasesTypeInscription.Toutes, CasesTypeInscription.cs:34-68) : son code de case, les codes RIG
    /// qu'elle couvre, et son CMMDE_TYPE (DossierSaisi.CodeCommandeParCase, SaisieGuichet.cs:27-54).</summary>
    private sealed record CaseGuichet(string Code, string[] CodesRig, string TypeCommande);

    private static readonly CaseGuichet[] Cases =
    [
        new("PE/CN", ["P", "E"], "PECN"), new("D", ["D"], "D"), new("F", ["F"], "F"), new("W", ["W"], "W"), new("WA", ["WA"], "WA"),
        new("IN", ["I"], "IN"), new("U", ["U"], "U"), new("SP", ["SP"], "SP"), new("X", ["X"], "X"), new("G", ["G"], "G"),
        new("PNOM", ["O"], "PNOM"), new("K", ["K"], "K"), new("SS", ["S"], "SS"), new("PT", ["T"], "PT"), new("PV", ["V"], "PV"),
        new("PN/NJ/FA/PNAG", ["N", "J", "A", "B"], "NJA"), new("NP", ["NP", "Y"], "NP"), new("Z", ["Z"], "SCZ"), new("CB", ["C"], "CB"),
        new("L/R", ["L", "R"], "L"), new("HF", ["H"], "HF"), new("JF", ["JF"], "JF"), new("SF", ["SF"], "SF"), new("Q", ["Q"], "Q"),
        new("SM", ["SM"], "SM"),
    ];

    /// <summary>CaseTypeInscription.Couvre : le code RIG reçu, ou le code de la case.</summary>
    private static bool Couvre(CaseGuichet c, string code)
        => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase) || c.CodesRig.Contains(code, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// DossierSaisi.LignesCommande (SaisieGuichet.cs:67-92) : les certificats (CNF ; CNRCS ; un non-RSAC écrit CNRAC PUIS CNRCS, comme la V2),
    /// puis une ligne par case d'inscription couverte, à la quantité commune. (La non-opposition, CNO, n'est pas validée en base : lot 8.)
    /// </summary>
    internal static List<LigneCommande> LignesCommande(DossierGuichet d)
    {
        var lignes = new List<LigneCommande>();
        foreach (var (cle, types) in new (string, string[])[] { ("NonFaillite", ["CNF"]), ("NonRcs", ["CNRCS"]), ("NonRsac", ["CNRAC", "CNRCS"]) })
            if (d.Certificats.GetValueOrDefault(cle) is var q and > 0) lignes.AddRange(types.Select(t => new LigneCommande(t, q)));
        lignes.AddRange(Cases.Where(c => d.Types.Any(t => Couvre(c, t))).Select(c => new LigneCommande(c.TypeCommande, d.Quantite)));
        return lignes;
    }

    /// <summary>DossierSaisi.NomDemandeLpluri (SaisieGuichet.cs:55-64) : « REQUI de la [n°] - [nom] », 252 caractères puis « ... ».</summary>
    internal static string NomLpluri(string numeroRequi, string nom) => Tronquer($"REQUI de la {numeroRequi} - {nom}");

    /// <summary>NomDemandeRequi.Pour : les numéros des LPLURI séparés par « ; », tronqués comme la V2.</summary>
    internal static string NomRequi(IEnumerable<string> numeros) => Tronquer(string.Join(';', numeros));

    private static string Tronquer(string nom) => nom.Length <= LongueurMaxNomDemande ? nom : nom[..(LongueurMaxNomDemande - 3)] + "...";

    /// <summary>
    /// Le panier (SaisieGuichet.Creer, SaisieGuichet.cs:115-150), sans base : dossier vide, quantité nulle, inscriptions sans adresse, type
    /// inconnu, doublon ; le certificat de non-opposition, que la V3 ne valide pas en base (contrôle de délivrance, lot 8).
    /// </summary>
    internal static string? ControlerPanier(IReadOnlyList<DossierGuichet> dossiers)
    {
        if (dossiers.Count == 0) return PanierVide;
        var cibles = new HashSet<int>();
        foreach (var d in dossiers)
        {
            var certificats = d.Certificats.Where(c => c.Value != 0).ToList();
            if (d.Famille == 13) return EcritureCommandesWeb.SansControleDelivrance;
            if (certificats.Count == 0 && d.Types.Length == 0) return DossierVide(d.Nom);
            if (certificats.Any(c => c.Value < 1) || (d.Types.Length > 0 && d.Quantite < 1)) return QuantiteNulle(d.Nom);
            if (d.Types.Length > 0 && d.NombreAdresses < 1) return AdresseManquante(d.Nom);
            if (d.Types.FirstOrDefault(t => !Cases.Any(c => Couvre(c, t))) is { } inconnu) return TypeInconnu(inconnu);
            if (!cibles.Add(d.Dossier)) return Doublon(d.Nom);
        }
        return null;
    }

    /// <summary>ClientsCommandeManuelleRegle.Resoudre (ClientsCommandeManuelle.cs:66-86) : le facturé, le destinataire (le facturé sauf
    /// « Autre destinataire »), un destinataire seul portant aussi la facturation ; ou le refus.</summary>
    internal static (ClientChoisiGuichet? Facture, ClientChoisiGuichet? Destinataire, string? Refus) Resoudre(ClientsGuichet c)
    {
        var destinataire = c.DestinataireDistinct ? c.Destinataire : c.Facture;
        if (c.Facture is null && !c.SansFacture) return (null, null, FactureManquante);
        if (destinataire is null) return (null, null, DestinataireManquant);
        return (c.Facture ?? destinataire, destinataire, null);
    }

    /// <summary>Un dossier relu avant écriture : sa commande, son état lu, son n° de gestion et son entreprise.</summary>
    private sealed record DossierLu(DossierGuichet Saisi, int Commande, string Etat, string Gestion, int? Entreprise);

    /// <summary>Valide toute la saisie de la commande Ids[0] : ses dossiers, ses clients, sa facture (ValiderSaisieGuichetService).</summary>
    public static async Task<IssueGeste> ValiderAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (!int.TryParse(geste.Demande.Ids.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var affichee))
            return IssueGeste.Refuser(EcritureCommandesWeb.Introuvable);
        List<DossierGuichet> dossiers;
        ClientsGuichet clients;
        try
        {
            dossiers = JsonSerializer.Deserialize<List<DossierGuichet>>(Valeur(geste, RoutesGuichetCommandesWeb.ChampDossiers) is { Length: > 0 } d ? d : "[]", Json) ?? [];
            clients = JsonSerializer.Deserialize<ClientsGuichet>(Valeur(geste, RoutesGuichetCommandesWeb.ChampClients) is { Length: > 0 } c ? c : "null", Json)
                      ?? new ClientsGuichet(null, null, false, false, false);
        }
        catch (JsonException e) { return IssueGeste.Refuser($"La saisie envoyée est illisible : {e.Message}"); }
        dossiers = [.. dossiers.Select(d => d with { Types = d.Types ?? [], Certificats = d.Certificats ?? [], Nom = (d.Nom ?? "").Trim(), Siren = d.Siren ?? "" })];

        // L'ordre de l'écran de NéoRIG (ValiderSaisieAsync :1691-1717) : un dossier au moins, les clients, puis chaque dossier.
        if (dossiers.Count == 0) return IssueGeste.Refuser(PanierVide);
        var (facture, destinataire, refusClients) = Resoudre(clients);
        if (refusClients is not null) return IssueGeste.Refuser(refusClients);
        if (ControlerPanier(dossiers) is { } refusPanier) return IssueGeste.Refuser(refusPanier);
        foreach (var d in dossiers)
            if (Chiffres(d.Siren) is { Length: > 0 } s && s.Length != 9) return IssueGeste.Refuser(SirenInvalide);

        // La commande affichée : celle du guichet, sa référence et sa REQUI.
        string reference, origine;
        int requi;
        await using (var r = await geste.LireAsync("""
            SELECT CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_ID_DMND FROM v2.COMMANDE_WEB WITH (UPDLOCK) WHERE CMDWB_ID_CMDWB = @id
            """, ct, new SqlParameter("@id", affichee)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(EcritureCommandesWeb.Introuvable);
            origine = FormeLigne.Texte(r, "CMDWB_ORIGINE").Trim();
            reference = FormeLigne.Texte(r, "CMDWB_REFERENCE_COMMANDE").Trim();
            requi = Convert.ToInt32(r["CMDWB_ID_DMND"], CultureInfo.InvariantCulture);
        }
        if (origine != "MAN") return IssueGeste.Refuser(CommandeHorsGuichet);
        // La commande affichée porte toujours un dossier : sans lui, elle resterait « à traiter » après la validation (:1871-1876).
        if (!dossiers.Any(d => d.Commande == affichee))
        {
            var libre = dossiers.FindIndex(d => d.Commande is null);
            if (libre < 0) return IssueGeste.Refuser(NonModifiable);
            dossiers[libre] = dossiers[libre] with { Commande = affichee };
        }

        // PreparerLesCommandesAsync : chaque dossier reçoit sa commande dans le groupement, puis ses informations saisies (S -> A).
        var greffe = await CodeGreffeAsync(geste, ct);
        var operateur = await EcritureCommandesWeb.OperateurAsync(geste, ct);
        var requerant = Couper(Valeur(geste, RoutesGuichetCommandesWeb.ChampRequerant) ?? "", 255);
        for (var i = 0; i < dossiers.Count; i++)
        {
            var d = dossiers[i];
            var id = d.Commande ?? await InsererCommandeAsync(geste, greffe, reference, requi, d.Famille, operateur, ct);
            dossiers[i] = d with { Commande = id };
            var enregistrees = await geste.EcrireAsync("""
                UPDATE v2.COMMANDE_WEB
                SET CMDWB_FAMILLE = @famille, CMDWB_SIREN = @siren, CMDWB_DENOMINATION = @denomination, CMDWB_NOM_REQUERANT = @requerant,
                    CMDWB_ETAT = CASE WHEN CMDWB_ETAT = 'S' THEN 'A' ELSE CMDWB_ETAT END, CMDWB_ID_UTLST = @operateur, CMDWB_DATE_MODIFICATION = @maintenant
                WHERE CMDWB_ID_CMDWB = @id AND CMDWB_ORIGINE = 'MAN' AND CMDWB_ETAT IN ('S', 'A', 'T')
                """, ct, new SqlParameter("@famille", (byte)d.Famille), new SqlParameter("@siren", (object?)Vide(Chiffres(d.Siren)) ?? DBNull.Value),
                new SqlParameter("@denomination", (object?)Vide(Couper(d.Nom, 255)) ?? DBNull.Value), new SqlParameter("@requerant", (object?)Vide(requerant) ?? DBNull.Value),
                new SqlParameter("@operateur", (object?)operateur ?? DBNull.Value), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", id));
            if (enregistrees == 0) return IssueGeste.Refuser(NonModifiable);
        }

        // LireEtControlerAsync : chaque commande relue, la même REQUI, son processus, chaque dossier encore là.
        var lus = new List<DossierLu>();
        foreach (var d in dossiers)
        {
            string etat, origineLue;
            int demande;
            await using (var r = await geste.LireAsync("""
                SELECT CMDWB_ORIGINE, CMDWB_ETAT, CMDWB_ID_DMND FROM v2.COMMANDE_WEB WITH (UPDLOCK) WHERE CMDWB_ID_CMDWB = @id
                """, ct, new SqlParameter("@id", d.Commande!.Value)))
            {
                if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(EcritureCommandesWeb.Introuvable);
                origineLue = FormeLigne.Texte(r, "CMDWB_ORIGINE").Trim();
                etat = FormeLigne.Texte(r, "CMDWB_ETAT").Trim();
                demande = Convert.ToInt32(r["CMDWB_ID_DMND"], CultureInfo.InvariantCulture);
            }
            if (origineLue != "MAN") return IssueGeste.Refuser(CommandeHorsGuichet);
            if (etat == "S") return IssueGeste.Refuser(SaisieIncomplete);
            if (etat is not ("A" or "T")) return IssueGeste.Refuser(EcritureCommandesWeb.DejaTraitee);
            if (demande != requi) return IssueGeste.Refuser(DemandesDifferentes);
            await using (var r = await geste.LireAsync("SELECT NumeroGestion, IdIdentite FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", d.Dossier)))
            {
                if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(EcritureCommandesWeb.CibleDisparue);
                lus.Add(new DossierLu(d, d.Commande.Value, etat, FormeLigne.Texte(r, "NumeroGestion").Trim(),
                                      r["IdIdentite"] is DBNull ? null : Convert.ToInt32(r["IdIdentite"], CultureInfo.InvariantCulture)));
            }
        }
        string numeroRequi;
        await using (var r = await geste.LireAsync("SELECT DMND_NUM_DEMANDE, DMND_CODE_PROSS FROM v2.DEMANDE WITH (UPDLOCK) WHERE DMND_ID_DMND = @d", ct,
                         new SqlParameter("@d", requi)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(RejetCommandesWeb.DemandeIntrouvable);
            if (FormeLigne.Texte(r, "DMND_CODE_PROSS").Trim() != Requi) return IssueGeste.Refuser(RejetCommandesWeb.DemandeAutreProcessus);
            numeroRequi = FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim();
        }

        // EcrireAsync : l'affaire, les lignes COMMANDE, une LPLURI par dossier et sa commande validée.
        var colonnesAffaire = await EditionsV2.ColonnesAsync(geste, "v2.AFFAIRE", ct);
        var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?>
        {
            ["AFFRE_LIBELLE"] = Requi, ["AFFRE_DATE_CREATION"] = geste.Maintenant, ["AFFRE_ID_UTLST_CREATION"] = operateur,
        }.Where(v => colonnesAffaire.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        var commandes = new List<object>();
        foreach (var d in lus)
            foreach (var ligne in LignesCommande(d.Saisi))
            {
                await geste.InsererAsync("v2.COMMANDE", "CMMDE_ID_CMMDE", new Dictionary<string, object?>
                {
                    ["CMMDE_DATE"] = geste.Maintenant, ["CMMDE_TYPE"] = ligne.Type, ["CMMDE_QTE"] = checked((short)ligne.Quantite), ["CMMDE_ID_DMND"] = requi,
                    ["CMMDE_ID_DSRCS"] = d.Saisi.Dossier, ["CMMDE_PROVENANCE"] = Requi, ["CMMDE_GUICHET"] = clients.RemiseAuGuichet,
                }, ct);
                commandes.Add(new { Dossier = d.Gestion, ligne.Type, ligne.Quantite });
            }
        var lpluris = new List<(int Id, string Numero)>();
        foreach (var d in lus)
        {
            var (lpluri, refus) = await DemandeAsync(geste, Lpluri, NomLpluri(numeroRequi, d.Saisi.Nom), operateur, ct);
            if (lpluri is null) return IssueGeste.Refuser(refus!);
            await RattacherAsync(geste, lpluri.Value.Id, affaire, d, ct);
            var validees = await geste.EcrireAsync("""
                UPDATE v2.COMMANDE_WEB
                SET CMDWB_ETAT = 'V', CMDWB_MOTIF = NULL, CMDWB_DATE_TRAITEMENT = @maintenant, CMDWB_ID_UTLST = @operateur, CMDWB_DATE_MODIFICATION = @maintenant,
                    CMDWB_ID_DMND = @lpluri
                WHERE CMDWB_ID_CMDWB = @id AND CMDWB_ETAT = @etat
                """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@operateur", (object?)operateur ?? DBNull.Value),
                new SqlParameter("@lpluri", lpluri.Value.Id), new SqlParameter("@id", d.Commande), new SqlParameter("@etat", d.Etat));
            if (validees == 0) return IssueGeste.Refuser(EcritureCommandesWeb.DejaTraitee);
            lpluris.Add(lpluri.Value);
        }

        // EcrireClientsAsync : le destinataire (INFO_DESTINATAIRE) et le client facturé (EXPRIMER), uniques, sur la REQUI.
        var (infoDestinataire, toque) = await DestinataireAsync(geste, destinataire!, ct);
        if (infoDestinataire is null && !clients.RemiseAuGuichet) return IssueGeste.Refuser(ClientSansAdresse);
        if (!clients.SansFacture) await ExprimerAsync(geste, requi, facture!.Id, ct);

        // La REQUI reprend le premier dossier, comme la V2, et porte le nom des LPLURI (TracerDemandeAsync) ; les LPLURI se closent.
        await RattacherAsync(geste, requi, affaire, lus[0], ct);
        var tracee = await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = @nom, DMND_NOM_UTILISATEUR = LEFT(@auteur, 255), DMND_ID_UTLST = ISNULL(@operateur, DMND_ID_UTLST)
            WHERE DMND_ID_DMND = @d AND DMND_EN_COURS = 1
            """, ct, new SqlParameter("@nom", NomRequi(lpluris.Select(l => l.Numero))), new SqlParameter("@auteur", geste.Agent.NomAffiche),
            new SqlParameter("@operateur", System.Data.SqlDbType.Int) { Value = (object?)operateur ?? DBNull.Value }, new SqlParameter("@d", requi));
        if (tracee == 0) return IssueGeste.Refuser(RejetCommandesWeb.DemandeSansEffet(requi));
        foreach (var (lpluri, _) in lpluris)
            if (await CloreAsync(geste, lpluri, "V", ct) == 0) return IssueGeste.Refuser(RejetCommandesWeb.DemandeSansEffet(lpluri));

        // La facture, sur la REQUI : non facturable, elle se clôt ; sinon ses articles, puis la facture derrière un point de sauvegarde.
        var bandeau = Validee(lus.Count, reference);
        string message;
        string? numeroFacture = null;
        object articles = Array.Empty<object>();
        if (clients.SansFacture)
        {
            await CloreAsync(geste, requi, "V", ct);
            message = bandeau;
        }
        else
        {
            var fraisPostauxDus = !clients.RemiseAuGuichet && !toque;
            var (lignes, absent) = await TarifierAsync(geste, ArticlesPourSaisie(lus.Select(l => l.Saisi), fraisPostauxDus), ct);
            if (absent is not null) message = ArticleAbsent(bandeau, absent);
            else
            {
                await EcrireArticlesAsync(geste, lignes, affaire, numeroRequi, facture!.Id, operateur, ct);
                articles = lignes.Select(l => new { l.Code, l.Quantite, l.Ttc }).ToArray();
                const string Point = "FactureGuichet";
                await geste.Transaction.SaveAsync(Point, ct);
                try
                {
                    var (f, refus) = await EcritureFactures.FacturerDemandeAsync(geste, numeroRequi, ct);
                    if (f is null)
                    {
                        await geste.Transaction.RollbackAsync(Point, ct);
                        message = FactureAReprendre(bandeau, refus!);
                    }
                    else
                    {
                        await CloreAsync(geste, requi, "V", ct);
                        numeroFacture = f.Numero;
                        message = $"{FactureFaite(bandeau)} Facture n°{f.Numero} : {CriteresConsultation.Euros(f.Ttc)} TTC.";
                    }
                }
                catch (SqlException e)
                {
                    await geste.Transaction.RollbackAsync(Point, ct);
                    message = FactureAReprendre(bandeau, e.Message);
                }
            }
        }
        // Une édition qui échoue ne défait pas la saisie validée : elle se dit (CommandesWebViewModel.cs:1782-1786, EditerLotAsync en échec -> Avertissement).
        var (documents, echecEdition) = await EditerAsync(geste, lus, lpluris, requi, numeroRequi, infoDestinataire, toque, !clients.RemiseAuGuichet,
                                                          numeroFacture is not null, operateur, ct);
        message = $"{message} {echecEdition ?? Editees(documents.Count)}";

        var ids = lus.Select(l => l.Commande.ToString(CultureInfo.InvariantCulture)).Append(numeroRequi);
        if (numeroFacture is not null) ids = ids.Append(numeroFacture);
        return new IssueGeste.Fait(message,
            [new TraceGeste("demande", $"la saisie au guichet {reference}", requi.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Requi = numeroRequi, Commandes = lus.Select(l => new { Id = l.Commande, l.Etat }) },
                new { Requi = numeroRequi, Affaire = affaire, Lpluri = lpluris.Select(l => l.Numero), Commandes = commandes, Facture = facture?.Id,
                      Destinataire = destinataire!.Id, InfoDestinataire = infoDestinataire, clients.SansFacture, clients.RemiseAuGuichet,
                      Articles = articles, NumeroFacture = numeroFacture, Editions = documents.Select(d => new { d.Modele, d.Nombre }), EchecEdition = echecEdition })],
            [.. ids])
        { Avertissement = echecEdition is not null || (!clients.SansFacture && numeroFacture is null) };
    }

    /// <summary>EditerLotAsync : les documents de chaque LPLURI, la lettre et la facture sur la REQUI, derrière un point de sauvegarde ; rend ce
    /// qui est posé, ou le message qui dit pourquoi rien ne l'est (la saisie, elle, reste validée).</summary>
    private static async Task<(List<EcritureDocumentsRequi.Document> Documents, string? Echec)> EditerAsync(GesteEnCours geste, List<DossierLu> lus,
        List<(int Id, string Numero)> lpluris, int requi, string numeroRequi, int? info, bool toque, bool lettre, bool facture, int? operateur, CancellationToken ct)
    {
        const string Point = "EditionGuichet";
        await geste.Transaction.SaveAsync(Point, ct);
        var poses = new List<EcritureDocumentsRequi.Document>();
        try
        {
            var destinataire = await EcritureDocumentsRequi.LireDestinataireAsync(geste, info, toque, ct);
            var (sortie, refus) = await EcritureDocumentsRequi.SortieAsync(geste, destinataire, operateur, ct);
            if (sortie is null) return ([], EcritureCommandesWeb.NonEditable(refus!));
            poses.AddRange(await EcritureDocumentsRequi.SurLaRequiAsync(geste, sortie, requi, numeroRequi, lettre, facture, ct));
            for (var i = 0; i < lus.Count; i++)
            {
                if (await EcritureDocumentsRequi.LireCibleAsync(geste, false, lus[i].Saisi.Dossier, ct) is not { Entreprise: not null } cible)
                {
                    await geste.Transaction.RollbackAsync(Point, ct);
                    return ([], EcritureCommandesWeb.NonEditable($"l'entreprise du dossier {lus[i].Gestion} est introuvable"));
                }
                var d = lus[i].Saisi;
                poses.AddRange(await EcritureDocumentsRequi.SurLaLpluriAsync(geste, sortie, lpluris[i].Id, lpluris[i].Numero, new(i + 1, cible)
                {
                    NonFaillite = d.Certificats.GetValueOrDefault("NonFaillite"), NonRcs = d.Certificats.GetValueOrDefault("NonRcs"),
                    NonRsac = d.Certificats.GetValueOrDefault("NonRsac"),
                    DateNonFaillite = geste.Maintenant, DateNonRcs = geste.Maintenant, DateNonRsac = geste.Maintenant,
                    Inscriptions = [.. EcritureDocumentsRequi.Cases.Where(x => x.Codes.Any(code => d.Types.Any(t => Cases.Any(k => Couvre(k, t) && k.CodesRig.Contains(code)))))
                                                             .Select(x => (x, d.Quantite))],
                }, ct));
            }
            return (poses, null);
        }
        catch (SqlException e)
        {
            await geste.Transaction.RollbackAsync(Point, ct);
            return ([], EcritureCommandesWeb.EchecTechnique(e.Message));
        }
    }

    /// <summary>SaisieGuichetRepository.RattacherDemandeAsync : l'affaire, le dossier RCS, son entreprise (si la base a la colonne), son n° de gestion.</summary>
    private static async Task RattacherAsync(GesteEnCours geste, int demande, int affaire, DossierLu d, CancellationToken ct)
    {
        var autre = (await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct)).Contains("DMND_ID_AUTRE");
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE SET DMND_ID_AFFRE = @affaire, DMND_ID_DSRCS = @dossier, DMND_NUM_INDICATIF = LEFT(@gestion, 14)
                                  {(autre ? ", DMND_ID_AUTRE = @entreprise" : "")}
            WHERE DMND_ID_DMND = @d
            """, ct, new SqlParameter("@affaire", affaire), new SqlParameter("@dossier", d.Saisi.Dossier), new SqlParameter("@gestion", d.Gestion),
            new SqlParameter("@entreprise", System.Data.SqlDbType.Int) { Value = (object?)d.Entreprise ?? DBNull.Value }, new SqlParameter("@d", demande));
    }

    /// <summary>
    /// DestinataireClient.LireAsync (DestinataireClient.cs:15-50) : l'INFO_DESTINATAIRE du client destinataire, tirée de son adresse par
    /// défaut structurée (rec.ClientAdresse -> rcs.Adresse) ; null sans adresse. Et la règle des frais postaux (EcrireClientsAsync :208-220) :
    /// le destinataire servi par toque ou boîte (adresse de type T ou B, ou adresse par défaut à type spécial).
    /// </summary>
    internal static async Task<(int? Id, bool Toque)> DestinataireAsync(GesteEnCours geste, ClientChoisiGuichet client, CancellationToken ct)
    {
        var typesVoie = (await EditionsV2.ColonnesAsync(geste, "ref.TypeVoie", ct)).Contains("Libelle");
        Dictionary<string, object?>? valeurs = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) c.Civilite, c.Nom, c.Prenom, a.Id AS IdAdresse, a.TypeSpecial, a.ValeurSpecial, a.PreAdresse, a.NumeroVoie, a.ComplementNumero,
                   {(typesVoie ? "(SELECT TOP (1) tv.Libelle FROM ref.TypeVoie AS tv WHERE tv.Code = a.TypeVoie)" : "a.TypeVoie")} AS LibelleVoie,
                   a.NomVoie, a.SuiteAdresse, a.BoitePostale, a.CodePostal, a.Localite, a.Cedex, a.Pays
            FROM rec.Client AS c JOIN rec.ClientAdresse AS ca ON ca.IdClient = c.Id AND ca.ParDefaut = 1 JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse
            WHERE c.Id = @c ORDER BY ca.Id
            """, ct, new SqlParameter("@c", client.Id)))
            if (await r.ReadAsync(ct))
            {
                string T(string colonne) => FormeLigne.Texte(r, colonne).Trim();
                string Joindre(params string[] morceaux) => string.Join(" ", morceaux.Where(m => m.Length > 0));
                var civilite = T("Civilite");
                var bloc = new StringBuilder(Joindre(civilite == "PM" ? "" : civilite, T("Nom"), T("Prenom"))).Append('|');
                var special = T("TypeSpecial");
                if (special.Length > 0)
                {
                    bloc.Append(special switch { "B" => "Boîte Greffe", "C" => "Case", "T" => "Toque", "O" => "Boîte Ordre", _ => "" });
                    if (T("ValeurSpecial").Length > 0) bloc.Append(" n° ").Append(T("ValeurSpecial"));
                    bloc.Append('|');
                }
                if (T("PreAdresse").Length > 0) bloc.Append(T("PreAdresse")).Append('|');
                bloc.Append(Joindre(T("NumeroVoie"), T("ComplementNumero"), T("LibelleVoie"), T("NomVoie"))).Append('|');
                if (T("BoitePostale").Length > 0) bloc.Append(Joindre("BP " + T("BoitePostale"), T("SuiteAdresse"))).Append('|');
                else if (T("SuiteAdresse").Length > 0) bloc.Append(T("SuiteAdresse")).Append('|');
                // Une toque ou une boîte sans voie n'a ni code postal ni localité, comme en V2.
                if (T("ValeurSpecial").Length == 0 || T("NomVoie").Length > 0)
                {
                    bloc.Append(Joindre(T("CodePostal"), T("Localite")));
                    if (T("Cedex").Length > 0) bloc.Append(" CEDEX").Append(T("Cedex") == "." ? "" : " " + T("Cedex"));
                }
                if (T("Pays").Length > 0 && T("Pays") != "FRA") bloc.Append('|').Append(T("Pays"));
                valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["INFDS_TRANSMISSION"] = "IMP", ["INFDS_DATE_EN_TETE"] = geste.Maintenant, ["INFDS_CIVILITE"] = Vide(Couper(civilite, 7)),
                    ["INFDS_NOM_DESTINATAIRE"] = Couper(Joindre(T("Nom"), T("Prenom")), 99), ["INFDS_FORMAT_NON_STRUCTURE"] = true,
                    ["INFDS_BLOC_ADRESSE"] = Couper(bloc.ToString(), 799), ["INFDS_CLIENT"] = true,
                    ["INFDS_REFERENCES_CLIENT"] = Vide(Couper(client.Reference?.Trim() ?? "", 35)), ["INFDS_ALATTENTION"] = Vide(Couper(client.Attention?.Trim() ?? "", 35)),
                    ["INFDS_ID_ADRBS"] = Convert.ToInt32(r["IdAdresse"], CultureInfo.InvariantCulture), ["INFDS_ID_CLIEN"] = client.Id,
                    // Les 4 385 destinataires REQUI de RIG_DEV du 01/01/2025 au 24/03/2026 : « P » sans type spécial, et le code postal à part
                    // (insertion_infodest, frmRechLET.cs:2926-2940).
                    ["INFDS_TYPE_ADRESSE"] = Vide(special) ?? "P", ["INFDS_CODE_POSTAL"] = Vide(Couper(T("CodePostal"), 9)),
                    ["INFDS_BOITE_POSTALE"] = Vide(T("BoitePostale")),
                    // Les DEFAULT de RIG_DEV (INFO_DESTINATAIRE), que la base V3 ne recopie pas (EcritureCommandesWeb.DestinataireAsync).
                    ["INFDS_LOT_PRET"] = false, ["INFDS_LOT_TRANSMIS"] = false,
                };
            }
        bool toque;
        await using (var r = await geste.LireAsync("""
            SELECT CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM rec.ClientAdresse WHERE IdClient = @c AND TypeAdresse IN ('T', 'B'))
                                       OR EXISTS (SELECT 1 FROM rec.ClientAdresse AS ca JOIN rcs.Adresse AS a ON a.Id = ca.IdAdresse
                                                  WHERE ca.IdClient = @c AND ca.ParDefaut = 1 AND LTRIM(RTRIM(ISNULL(a.TypeSpecial, ''))) <> '')
                                     THEN 1 ELSE 0 END)
            """, ct, new SqlParameter("@c", client.Id)))
            toque = await r.ReadAsync(ct) && r.GetBoolean(0);
        if (valeurs is null) return (null, toque);
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.INFO_DESTINATAIRE", ct);
        var id = await geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS",
            valeurs.Where(v => v.Key == "INFDS_TRANSMISSION" || presentes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        return (id, toque);
    }

    /// <summary>EXPRIMER (X_EXPRM_ID_DMND, X_EXPRM_ID_CLIEN) : le client facturé de la demande, avec les DEFAULT de RIG_DEV que la base V3 ne
    /// recopie pas (désignation et localité vides, catégorie « COMPTE », adresse « P »), pour les colonnes que la table porte. Repris par la provision
    /// d'un compte (EcrivainProvisionsClients, lot 45).</summary>
    internal static async Task ExprimerAsync(GesteEnCours geste, int demande, int client, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.EXPRIMER", ct);
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["X_EXPRM_ID_DMND"] = demande, ["X_EXPRM_ID_CLIEN"] = client, ["X_EXPRM_DESIGNATION"] = "", ["X_EXPRM_LOCALITE_POSTALE"] = "",
            ["X_EXPRM_CATEGORIE_CLIENT"] = "COMPTE", ["X_EXPRM_TYPE_ADRESSE"] = "P",
        }.Where(v => v.Key is "X_EXPRM_ID_DMND" or "X_EXPRM_ID_CLIEN" || colonnes.Contains(v.Key)).ToList();
        await geste.EcrireAsync($"INSERT INTO v2.EXPRIMER ({string.Join(", ", valeurs.Select(v => v.Key))}) VALUES ({string.Join(", ", valeurs.Select(v => "@" + v.Key))})",
            ct, [.. valeurs.Select(v => new SqlParameter("@" + v.Key, v.Value ?? DBNull.Value))]);
    }

    // ------------------------------------------------------------------------- 4. LES ARTICLES DE LA FACTURE

    /// <summary>Un article à facturer (ArticleAFacturer) : code de saisie V2, quantité, commentaire.</summary>
    internal sealed record ArticleAFacturer(string Code, int Quantite, string? Commentaire = null);

    /// <summary>ArticlesFactureCommandeManuelle.TitreParType (ArticlesFactureCommandeManuelle.cs:29-39) : le titre de chaque type d'inscription.</summary>
    internal static readonly IReadOnlyDictionary<string, string> TitreParType = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["N"] = "PNFCE", ["J"] = "PNNJE", ["V"] = "PNVFE", ["A"] = "PNFAE", ["B"] = "PNAGE", ["O"] = "PNMOE", ["S"] = "PNSSE", ["M"] = "PNANE",
        ["T"] = "PNPTE", ["P"] = "PNPEE", ["C"] = "PNCBE", ["L"] = "24-PNLR", ["W"] = "PNWWE", ["I"] = "PNMIE", ["D"] = "PNDCE", ["F"] = "PNPDE",
        ["K"] = "PNGSE", ["U"] = "PNINS", ["G"] = "PNGDE", ["JF"] = "PNGDE", ["NP"] = "PNGDE", ["SF"] = "PNGDE", ["SP"] = "PNGDE", ["SM"] = "PNGDE",
        ["WA"] = "PNGDE", ["Y"] = "PNSCE", ["X"] = "PNXE", ["H"] = "PNHFE", ["Q"] = "PNHFE", ["Z"] = "PNNJE",
    };

    /// <summary>Les codes RIG que « Tout » coche hors Papeete (PanneauTypesInscription, EtatCompletHorsPapeeteEnPremier et
    /// EtatCompletCommunes, CasesTypeInscription.cs:144-149) : toutes les cases simples, sans le Proxénétisme (X).</summary>
    internal static readonly string[] CodesEtatComplet = [.. Cases.Where(c => c.Code != "X").SelectMany(c => c.CodesRig)];

    /// <summary>
    /// ArticlesFactureCommandeManuelle.PourSaisie (:58-91) : les familles de certificats d'abord -- non-inscription (212), non-faillite
    /// (24-1, 24-2), chacune un titre « REQUI » commenté des dossiers, ses articles et un 801, sommés sur la saisie -- puis chaque dossier à
    /// inscriptions : « Tout » donne un 24-PCOMPLET, sinon un titre par type, au nombre inscriptions x adresses, et son 802 ; les frais
    /// postaux (80x hors 806 à 809) tombent quand ils ne sont pas dus (FraisPostauxCommandeManuelle.Garder).
    /// </summary>
    internal static List<ArticleAFacturer> ArticlesPourSaisie(IEnumerable<DossierGuichet> dossiers, bool fraisPostauxDus)
    {
        var saisie = dossiers.ToList();
        var articles = new List<ArticleAFacturer>();
        void Famille(string[] codes, IEnumerable<(string Nom, int Quantite)> quantites)
        {
            var portes = quantites.Where(q => q.Quantite > 0).ToList();
            if (portes.Count == 0) return;
            var total = portes.Sum(q => q.Quantite);
            var liste = string.Join("/", portes.Select(p => p.Nom).Distinct().Select(n => n.Length > 40 ? n[..40] : n));
            articles.Add(new ArticleAFacturer("REQUI", total, liste.Length > 0 ? liste : null));
            articles.AddRange(codes.Select(code => new ArticleAFacturer(code, total)));
            articles.Add(new ArticleAFacturer("801", total));
        }
        Famille(["212"], saisie.Select(d => (d.Nom, d.Certificats.GetValueOrDefault("NonRcs") + d.Certificats.GetValueOrDefault("NonRsac"))));
        Famille(["24-1", "24-2"], saisie.Select(d => (d.Nom, d.Certificats.GetValueOrDefault("NonFaillite"))));
        foreach (var d in saisie.Where(d => d.Types.Length > 0 && d.Quantite >= 1))
        {
            IEnumerable<string> types = d.Types.Distinct(StringComparer.OrdinalIgnoreCase);
            var titres = d.Quantite * d.NombreAdresses;
            if (CodesEtatComplet.All(code => d.Types.Contains(code, StringComparer.OrdinalIgnoreCase)))
            {
                articles.Add(new ArticleAFacturer("24-PCOMPLET", titres, d.Nom));
                types = types.Where(t => !CodesEtatComplet.Contains(t, StringComparer.OrdinalIgnoreCase));
            }
            foreach (var type in types)
                if (TitreParType.TryGetValue(type, out var titre)) articles.Add(new ArticleAFacturer(titre, titres, d.Nom));
            // Même sans titre (E, R) : la V2 pose le 802 de chaque dossier à inscriptions.
            articles.Add(new ArticleAFacturer("802", d.Quantite));
        }
        return [.. articles.Where(a => fraisPostauxDus || !EstFraisPostal(a.Code))];
    }

    /// <summary>FraisPostauxCommandeManuelle.EstFraisPostal : un code 80x, hors 806 à 809.</summary>
    internal static bool EstFraisPostal(string code) => code.Length >= 2 && code.StartsWith("80", StringComparison.Ordinal) && code is not ("806" or "807" or "808" or "809");

    /// <summary>Une ligne d'ARTICLE_UTILISE chiffrée ; <c>Titre</c> : le rang de la ligne du titre auquel elle se lie (ARTUT_ID_TITRE_LIE).</summary>
    internal sealed record LigneArticle(string Code, int Quantite, string? Commentaire, string Type, string Libelle, decimal PrixUht, double Taux,
                                        decimal Bodacc, decimal Inpi, decimal Autre, decimal Ttc, int? Titre);

    /// <summary>
    /// TarificationGuichet.EcrireAsync (TarificationGuichet.cs:15-62), sans rien écrire : chaque code passe par sa correspondance
    /// (FacturationV2.CorrespondanceAsync), l'article actif le plus récent (ArticlesTarifaires.ArticleAsync), chiffré comme
    /// ArticleUtilise.CreateArticleUtilise (taux, débours BODACC, INPI, autres, TTC au centime) ; un titre se déploie en sa composition, chaque
    /// article lié à lui ; un article qui n'est pas un titre suit le dernier titre. Rend le premier code absent : rien ne sera écrit.
    /// </summary>
    internal static async Task<(List<LigneArticle> Lignes, string? Absent)> TarifierAsync(GesteEnCours geste, List<ArticleAFacturer> demandes, CancellationToken ct)
    {
        var lignes = new List<LigneArticle>();
        int? dernierTitre = null;
        foreach (var demande in demandes)
        {
            var code = await FacturationV2.CorrespondanceAsync(geste, demande.Code, geste.Maintenant, ct);
            if (code is null || await ArticlesTarifaires.ArticleAsync(geste, code, ct) is not { } article) return ([], demande.Code);
            var titre = await LigneAsync(geste, code, article, demande.Quantite, demande.Commentaire, article.Type == "TI" ? null : dernierTitre, ct);
            lignes.Add(titre);
            if (article.Type != "TI") continue;
            dernierTitre = lignes.Count - 1;
            foreach (var (codeEnfant, quantite) in await FacturationV2.CompositionAsync(geste, article.Id, ct))
            {
                if (await ArticlesTarifaires.ArticleAsync(geste, codeEnfant, ct) is not { } compose) return ([], codeEnfant);
                lignes.Add(await LigneAsync(geste, codeEnfant, compose, demande.Quantite * quantite, null, dernierTitre, ct));
            }
        }
        return (lignes, null);
    }

    private static async Task<LigneArticle> LigneAsync(GesteEnCours geste, string code, ArticlesTarifaires.ArticleLu article, int quantite, string? commentaire,
                                                       int? titre, CancellationToken ct)
    {
        var taux = await ArticlesTarifaires.TauxTvaAsync(geste, article.Id, ct);
        var bodacc = (decimal)await ArticlesTarifaires.ChargeAsync(geste, article.Id, "BO", ct) * quantite;
        var inpi = (decimal)await ArticlesTarifaires.ChargeAsync(geste, article.Id, "IN", ct) * quantite;
        var autre = (decimal)await ArticlesTarifaires.ChargeAsync(geste, article.Id, "DE", ct) * quantite;
        var ttc = decimal.Round(article.PrixUnitaire * quantite * (decimal)(1 + taux / 100), 2, MidpointRounding.ToEven) + bodacc + inpi + autre;
        string libelle;
        await using (var r = await geste.LireAsync("SELECT ISNULL(ARTCL_LIBELLE, '') FROM v2.ARTICLE WHERE ARTCL_ID_ARTCL = @id", ct, new SqlParameter("@id", article.Id)))
            libelle = await r.ReadAsync(ct) ? r.GetString(0) : "";
        return new LigneArticle(code, quantite, commentaire, article.Type, libelle, article.PrixUnitaire, taux, bodacc, inpi, autre, ttc, titre);
    }

    /// <summary>Les articles sur la REQUI et son affaire, au client facturé, dans l'ordre où la facture les imprime (ARTUT_ID_ARTUT, Editions/Facture.cs) :
    /// chaque titre, que le tarif rend toujours avant les siens, puis les articles liés à lui, comme RIG v2.</summary>
    internal static async Task EcrireArticlesAsync(GesteEnCours geste, List<LigneArticle> lignes, int affaire, string numeroRequi, int client, int? operateur,
                                                  CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.ARTICLE_UTILISE", ct);
        var ids = new int?[lignes.Count];
        for (var i = 0; i < lignes.Count; i++)
        {
            var l = lignes[i];
            var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["ARTUT_ID_AFFRE"] = affaire, ["ARTUT_NUM_DEMANDE"] = numeroRequi, ["ARTUT_CODE_ARTICLE"] = l.Code, ["ARTUT_DATE_CREATION"] = geste.Maintenant,
                ["ARTUT_ID_CLIEN"] = client, ["ARTUT_QUANTITE"] = checked((short)l.Quantite), ["ARTUT_PRIX_UHT"] = l.PrixUht, ["ARTUT_TAUX_TVA"] = (float)l.Taux,
                ["ARTUT_MONTANT_BODACC"] = l.Bodacc, ["ARTUT_MONTANT_INPI"] = l.Inpi, ["ARTUT_MONTANT_AUTRE"] = l.Autre, ["ARTUT_MONTANT_TTC"] = l.Ttc,
                ["ARTUT_LIBELLE"] = l.Libelle, ["ARTUT_COMMENTAIRE"] = l.Commentaire, ["ARTUT_ID_UTLST"] = operateur,
                ["ARTUT_ID_TITRE_LIE"] = l.Titre is { } t ? ids[t] : null,
            };
            ids[i] = await geste.InsererAsync("v2.ARTICLE_UTILISE", "ARTUT_ID_ARTUT",
                valeurs.Where(v => colonnes.Contains(v.Key) && (v.Key != "ARTUT_COMMENTAIRE" || v.Value is not null))
                       .ToDictionary(v => v.Key, v => v.Value), ct);
        }
    }

    // ------------------------------------------------------------------------- 5. LE CLIENT DE LA SAISIE

    /// <summary>
    /// ChoisirClientGuichetService : retenir l'intéressé (Mode « Interesse ») ou le dirigeant (« Dirigeant ») du dossier Valeurs[Dossier],
    /// ou créer le client tapé (« Nouveau ») ; un client divers identique est repris. Ids du résultat : [id du client, son abrégé].
    /// </summary>
    public static async Task<IssueGeste> ChoisirClientAsync(GesteEnCours geste, CancellationToken ct)
    {
        var mode = Valeur(geste, RoutesGuichetCommandesWeb.ChampMode) ?? "";
        (string Civilite, string Nom, string? Prenom) identite;
        int adresse;
        bool identiteComplete;
        if (mode == "Nouveau")
        {
            // ClientDiversRegle.Preparer (ClientDivers.cs:118-131).
            var nom = Vide(Valeur(geste, RoutesGuichetCommandesWeb.ChampNom));
            if (nom is null) return IssueGeste.Refuser(NomManquant);
            var (voie, cp, ville) = (Vide(Valeur(geste, RoutesGuichetCommandesWeb.ChampVoie)), Vide(Valeur(geste, RoutesGuichetCommandesWeb.ChampCodePostal)),
                                     Vide(Valeur(geste, RoutesGuichetCommandesWeb.ChampVille)));
            if (voie is null || cp is null || ville is null) return IssueGeste.Refuser(AdresseIncomplete);
            identite = Identite(Valeur(geste, RoutesGuichetCommandesWeb.ChampCivilite), nom, Valeur(geste, RoutesGuichetCommandesWeb.ChampPrenom));
            adresse = await AdresseAsync(geste, Couper(voie, 70), Vide(Valeur(geste, RoutesGuichetCommandesWeb.ChampComplement)), Couper(cp, 10), Couper(ville, 70), ct);
            identiteComplete = true;
        }
        else if (mode is "Interesse" or "Dirigeant")
        {
            if (!int.TryParse(Valeur(geste, RoutesGuichetCommandesWeb.ChampDossier), NumberStyles.None, CultureInfo.InvariantCulture, out var dossier))
                return IssueGeste.Refuser(mode == "Interesse" ? AucunInteresse : AucunDirigeant);
            // Relue ici plutôt que reprise de l'écran : la cible a pu changer depuis l'ouverture de la fenêtre (ChoisirClientGuichetService :119).
            var personne = mode == "Interesse" ? await InteresseAsync(geste.Base, geste.Transaction, dossier, ct) : await DirigeantAsync(geste.Base, geste.Transaction, dossier, ct);
            if (personne is null) return IssueGeste.Refuser(mode == "Interesse" ? AucunInteresse : AucunDirigeant);
            if (personne.Value.Adresse is not { } a) return IssueGeste.Refuser(SansAdresse);
            identite = (personne.Value.Civilite, personne.Value.Nom, null);
            adresse = a;
            identiteComplete = false;
        }
        else return IssueGeste.Refuser($"Choix du client inconnu : « {mode} ».");

        // ClientDiversRepository.ReprendreAsync : le client divers identique le plus récent, réactivé s'il était en sommeil.
        int? repris = null;
        string? statut = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) c.Id, c.Statut FROM rec.Client AS c
            WHERE c.Type <> 'C' AND c.NumeroCompte <> @attente AND RTRIM(c.Nom) = @nom
                  AND EXISTS (SELECT 1 FROM rec.ClientAdresse AS a WHERE a.IdClient = c.Id AND a.IdAdresse = @adresse)
                  {(identiteComplete ? "AND ISNULL(RTRIM(c.Civilite), '') = @civilite AND ISNULL(RTRIM(c.Prenom), '') = @prenom" : "")}
            ORDER BY c.Id DESC
            """, ct, new SqlParameter("@attente", EcritureClients.CompteClientAttente), new SqlParameter("@nom", identite.Nom),
            new SqlParameter("@adresse", adresse), new SqlParameter("@civilite", identite.Civilite), new SqlParameter("@prenom", identite.Prenom ?? "")))
            if (await r.ReadAsync(ct))
            {
                repris = r.GetInt32(0);
                statut = FormeLigne.Texte(r, "Statut").Trim();
            }
        int id;
        string verbe;
        if (repris is { } existant)
        {
            id = existant;
            // Repris (réactivé s'il dormait) : le journal le dit « a modifie » s'il est réactivé, « a valide » (retenu tel quel) sinon.
            if (statut == "S") await geste.EcrireAsync("UPDATE rec.Client SET Statut = 'A' WHERE Id = @id", ct, new SqlParameter("@id", id));
            verbe = statut == "S" ? "a modifie" : "a valide";
        }
        else
        {
            // ClientDiversRepository.CreerAsync : abrégé TEMPO, puis « DI » + l'identifiant ; l'adresse par défaut recopiée.
            var compte = await DemandeClotureeV2.ParametreGreffeAsync(geste, "GRPAR_COMPTE_CLT_DIVERS", ct) is { } c && Convert.ToString(c, CultureInfo.InvariantCulture)?.Trim() is { Length: > 0 } lu
                ? lu : "41100100";
            id = await geste.InsererAsync("rec.Client", "Id", new Dictionary<string, object?>
            {
                ["Abrege"] = "TEMPO", ["NumeroCompte"] = compte, ["Nom"] = identite.Nom, ["Prenom"] = identite.Prenom, ["Type"] = "D",
                ["Civilite"] = identite.Civilite, ["Statut"] = "A", ["ModePaiement"] = "CH", ["AssujettiTva"] = true, ["ReleveFacture"] = false,
                ["EstComptePc"] = false, ["EstCompteWeb"] = false, ["DateDerniereModification"] = geste.Maintenant, ["IdCompteRattachement"] = geste.Agent.Id,
            }, ct);
            var abrege = id <= 99_999_999 ? "DI" + id.ToString("D8", CultureInfo.InvariantCulture) : "D" + id.ToString(CultureInfo.InvariantCulture);
            await geste.EcrireAsync("UPDATE rec.Client SET Abrege = @a WHERE Id = @id", ct, new SqlParameter("@a", abrege), new SqlParameter("@id", id));
            await CreationPcV2.AjouterAdresseClientAsync(geste, id, adresse, ct);
            verbe = "a cree";
        }
        string abregeLu;
        await using (var r = await geste.LireAsync("SELECT ISNULL(RTRIM(Abrege), '') FROM rec.Client WHERE Id = @id", ct, new SqlParameter("@id", id)))
            abregeLu = await r.ReadAsync(ct) ? r.GetString(0) : "";
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        return IssueGeste.Ecrit($"Client {abregeLu} ({identite.Nom}) {(verbe == "a cree" ? "créé comme client divers et retenu" : "repris et retenu")}.", [idTexte, abregeLu],
            new TraceGeste("client", $"le client {abregeLu}", idTexte, verbe, verbe == "a modifie" ? new { Statut = "S" } : null,
                new { Abrege = abregeLu, identite.Nom, identite.Civilite, identite.Prenom, Adresse = adresse, Mode = mode, Retenu = true,
                      Statut = verbe == "a modifie" ? "A" : null }));
    }

    /// <summary>ClientDiversRegle.Identite : civilité « PM » à défaut, nom et prénom tronqués aux longueurs de CLIENT.</summary>
    private static (string Civilite, string Nom, string? Prenom) Identite(string? civilite, string nom, string? prenom)
        => (Couper(Vide(civilite) ?? "PM", 5), Couper(nom.Trim(), 255), Vide(prenom) is { } p ? Couper(p, 60) : null);

    /// <summary>L'adresse tapée d'un nouveau client, en France : une adresse identique est reprise (RigInsertAdresseBaseEx de la V2 la
    /// reprend aussi), sinon créée comme celle d'un non-inscrit (EcrivainNonInscrits : la voie telle que tapée).</summary>
    private static async Task<int> AdresseAsync(GesteEnCours geste, string voie, string? complement, string codePostal, string ville, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM rcs.Adresse
            WHERE NumeroVoie IS NULL AND RTRIM(NomVoie) = @voie AND ISNULL(RTRIM(SuiteAdresse), '') = @suite AND RTRIM(CodePostal) = @cp AND RTRIM(Localite) = @ville
            ORDER BY Id DESC
            """, ct, new SqlParameter("@voie", voie), new SqlParameter("@suite", complement ?? ""), new SqlParameter("@cp", codePostal), new SqlParameter("@ville", ville)))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return await geste.InsererAsync("rcs.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NomVoie"] = voie, ["SuiteAdresse"] = complement is null ? null : Couper(complement, 255), ["CodePostal"] = codePostal, ["Localite"] = ville,
            ["Pays"] = "FRA",
        }, ct);
    }

    // ------------------------------------------------------------------------- 6. LES LECTURES DU CHOIX DU CLIENT

    /// <summary>RechercherClientsService.RechercherAsync et ClientRepository.RechercherAsync : deux caractères au moins ; les clients actifs
    /// dont le nom commence par le texte (index IDX_CLIEN_NOM) ou d'abrégé égal, par nom, 30 au plus, avec leur adresse par défaut.</summary>
    public static async Task<ClientsGuichetLus> RechercherClientsAsync(SqlConnection cn, string? texte, CancellationToken ct)
    {
        var critere = (texte ?? "").Trim();
        if (critere.Length < 2) return new([], CritereTropCourt, false);
        var motif = critere.Replace("!", "!!", StringComparison.Ordinal).Replace("%", "!%", StringComparison.Ordinal)
                           .Replace("_", "!_", StringComparison.Ordinal).Replace("[", "![", StringComparison.Ordinal) + "%";
        var lignes = new List<ClientGuichetLu>();
        await using (var r = await LectureV2.LireAsync(cn, """
            SELECT TOP (@max) c.Id, ISNULL(RTRIM(c.Abrege), '') AS Abrege, LTRIM(RTRIM(CONCAT(RTRIM(c.Nom), ' ', RTRIM(c.Prenom)))) AS Nom, c.Type,
                   a.LigneAdresse, a.CodePostal, a.Localite, a.TypeAdresse
            FROM rec.Client AS c
            OUTER APPLY (SELECT TOP (1) ca.LigneAdresse, ca.CodePostal, ca.Localite, ca.TypeAdresse FROM rec.ClientAdresse AS ca
                         WHERE ca.IdClient = c.Id AND ca.ParDefaut = 1 ORDER BY ca.Id) AS a
            WHERE c.Statut = 'A' AND (c.Nom LIKE @motif ESCAPE '!' OR c.Abrege = @critere)
            ORDER BY c.Nom, c.Id
            """, ct, new SqlParameter("@max", ClientsGuichetLus.Maximum + 1), new SqlParameter("@motif", motif), new SqlParameter("@critere", critere)))
            while (await r.ReadAsync(ct))
            {
                string T(string c) => FormeLigne.Texte(r, c).Trim();
                var adresse = string.Join(" ", new[] { T("LigneAdresse"), T("CodePostal"), T("Localite") }.Where(x => x.Length > 0));
                lignes.Add(new ClientGuichetLu(r.GetInt32(0), T("Abrege"), T("Nom"), adresse.Length > 0 ? adresse : null, T("TypeAdresse") is "T" or "B", T("Type") == "C"));
            }
        var plafond = lignes.Count > ClientsGuichetLus.Maximum;
        return new([.. lignes.Take(ClientsGuichetLus.Maximum)], lignes.Count == 0 ? AucunTrouve : plafond ? Plafond(ClientsGuichetLus.Maximum) : null, plafond);
    }

    /// <summary>ChoisirClientGuichetService.ProposerAsync : l'intéressé et le dirigeant du dossier (null : aucun), les civilités saisissables.</summary>
    public static async Task<PropositionsGuichetLues> ProposerAsync(SqlConnection cn, int? dossier, CancellationToken ct)
    {
        var civilites = new List<CiviliteLue>();
        await using (var r = await LectureV2.LireAsync(cn, """
            SELECT RTRIM(Code), ISNULL(NULLIF(RTRIM(Libelle), ''), RTRIM(Code)) FROM ref.Civilite
            WHERE EstActif = 1 ORDER BY Code
            """, ct))
            while (await r.ReadAsync(ct)) civilites.Add(new CiviliteLue(r.GetString(0), r.GetString(1)));
        if (dossier is not { } d) return new(null, null, [.. civilites]);
        var interesse = await InteresseAsync(cn, null, d, ct);
        var dirigeant = await DirigeantAsync(cn, null, d, ct);
        PersonneGuichetLue? Lue((string Civilite, string Nom, int? Adresse, string? Ligne)? p)
            => p is { } x ? new PersonneGuichetLue(x.Nom, x.Civilite, x.Adresse is null ? null : x.Ligne) : null;
        return new(Lue(interesse), Lue(dirigeant), [.. civilites]);
    }

    /// <summary>ClientDiversRepository.LireInteresseAsync : la désignation et la civilité de l'entreprise du dossier, son adresse.</summary>
    private static async Task<(string Civilite, string Nom, int? Adresse, string? Ligne)?> InteresseAsync(SqlConnection cn, SqlTransaction? tx, int dossier, CancellationToken ct)
    {
        string civilite, nom;
        int? adresse;
        await using (var r = await Lire(cn, tx, """
            SELECT e.Civilite, COALESCE(NULLIF(LTRIM(RTRIM(e.Denomination)), ''), LTRIM(RTRIM(CONCAT(e.Patronyme, ' ', e.Prenom)))) AS Nom, e.IdAdresse
            FROM rcs.Dossier AS d JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @d
            """, ct, new SqlParameter("@d", dossier)))
        {
            if (!await r.ReadAsync(ct)) return null;
            civilite = FormeLigne.Texte(r, "Civilite").Trim();
            nom = FormeLigne.Texte(r, "Nom").Trim();
            adresse = r["IdAdresse"] is DBNull ? null : Convert.ToInt32(r["IdAdresse"], CultureInfo.InvariantCulture);
        }
        if (nom.Length == 0) return null;
        var (c, n, _) = Identite(civilite, nom, null);
        return await ProposerAsync(cn, tx, c, n, adresse, ct);
    }

    /// <summary>ClientDiversRepository.LireDirigeantAsync : le premier dirigeant non supprimé, par numéro d'ordre, d'un dossier qui n'est ni
    /// A1, A2, I1 ni I2 (ClientDiversRegle.DirigeantProposable) ; « prénom nom », le nom d'usage avant l'état civil, ou la dénomination.</summary>
    private static async Task<(string Civilite, string Nom, int? Adresse, string? Ligne)?> DirigeantAsync(SqlConnection cn, SqlTransaction? tx, int dossier, CancellationToken ct)
    {
        string? civilite = null, nom = null;
        int? adresse = null;
        await using (var r = await Lire(cn, tx, """
            SELECT TOP (1) d.TypeRcs, dg.DRGNT_ID_ADRBS, pp.DRGPP_CIVILITE, pp.DRGPP_NOM_USAGE, pp.DRGPP_PRENOM_USAGE, pp.DRGPP_PATRONYME,
                   pp.DRGPP_PRENOMS_ETAT_CIVIL, pm.DRGPM_DENOMINATION_USAGE
            FROM rcs.Dossier AS d
            JOIN v2.DIRIGEANT AS dg ON dg.DRGNT_ID_DSRCS = d.Id AND dg.DRGNT_SUPPRIME = 0
            LEFT JOIN v2.DIRIGEANT_PP AS pp ON pp.DRGPP_ID_DRGNT = dg.DRGNT_ID_DRGNT
            LEFT JOIN v2.DIRIGEANT_PM AS pm ON pm.DRGPM_ID_DRGNT = dg.DRGNT_ID_DRGNT
            WHERE d.Id = @d AND LTRIM(RTRIM(ISNULL(d.TypeRcs, ''))) NOT IN ('', 'A1', 'A2', 'I1', 'I2')
            ORDER BY dg.DRGNT_NUM_ORDRE, dg.DRGNT_ID_DRGNT
            """, ct, new SqlParameter("@d", dossier)))
            if (await r.ReadAsync(ct))
            {
                string? V(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } s ? s : null;
                var personne = string.Join(' ', new[] { V("DRGPP_PRENOM_USAGE") ?? V("DRGPP_PRENOMS_ETAT_CIVIL"), V("DRGPP_NOM_USAGE") ?? V("DRGPP_PATRONYME") }
                                                .Where(p => p is not null));
                (civilite, nom) = personne.Length > 0 ? (V("DRGPP_CIVILITE"), personne) : (null, V("DRGPM_DENOMINATION_USAGE"));
                adresse = r["DRGNT_ID_ADRBS"] is DBNull ? null : Convert.ToInt32(r["DRGNT_ID_ADRBS"], CultureInfo.InvariantCulture);
            }
        if (nom is null) return null;
        var (c, n, _) = Identite(civilite, nom, null);
        return await ProposerAsync(cn, tx, c, n, adresse, ct);
    }

    /// <summary>ClientDiversRepository.ProposerAsync et AdresseClient.Depuis : l'adresse sur une ligne ; sans voie ni (code postal et
    /// localité), l'adresse est inutilisable et la personne ne peut pas être retenue.</summary>
    private static async Task<(string Civilite, string Nom, int? Adresse, string? Ligne)> ProposerAsync(SqlConnection cn, SqlTransaction? tx, string civilite,
                                                                                                    string nom, int? adresse, CancellationToken ct)
    {
        if (adresse is not { } id) return (civilite, nom, null, null);
        await using var r = await Lire(cn, tx, """
            SELECT LTRIM(RTRIM(CONCAT(a.PreAdresse, ' ', a.NumeroVoie, ' ', a.ComplementNumero, ' ', a.TypeVoie, ' ', a.NomVoie))) AS Ligne,
                   a.CodePostal, a.Localite, a.Cedex, a.Pays
            FROM rcs.Adresse AS a WHERE a.Id = @a
            """, ct, new SqlParameter("@a", id));
        if (!await r.ReadAsync(ct)) return (civilite, nom, null, null);
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        var ligne = string.Join(" ", T("Ligne").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var localite = T("Localite") + (T("Localite").Length > 0 && T("Cedex").Length > 0 ? " CEDEX " + T("Cedex") : "");
        if (ligne.Length == 0 && (T("CodePostal").Length == 0 || localite.Length == 0)) return (civilite, nom, null, null);
        var surUneLigne = string.Join(", ", new[] { ligne, $"{T("CodePostal")} {localite}".Trim(), T("Pays") is "" or "FRA" ? "" : T("Pays") }.Where(x => x.Length > 0));
        return (civilite, nom, id, surUneLigne);
    }

    private static async Task<SqlDataReader> Lire(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        if (tx is null) return await LectureV2.LireAsync(cn, sql, ct, p);
        // Dans la transaction du geste : la lecture de GesteEnCours.LireAsync (un SELECT seul), sur sa connexion.
        LectureV2.ExigerLecture(sql);
        var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddRange(p);
        return await cmd.ExecuteReaderAsync(ct);
    }

    // ------------------------------------------------------------------------- outils

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static string? Valeur(GesteEnCours geste, string champ)
        => geste.Demande.Valeurs.TryGetValue(champ, out var v) ? v?.Trim() : null;

    private static string? Vide(string? valeur) => string.IsNullOrWhiteSpace(valeur) ? null : valeur.Trim();

    private static string Couper(string valeur, int longueur) => valeur.Length <= longueur ? valeur : valeur[..longueur];

    private static string Chiffres(string valeur) => new([.. valeur.Where(char.IsAsciiDigit)]);

    /// <summary>Le code du greffe de la base (commun.Reprise, comme EcritureActualites), sinon celui du compte de l'agent.</summary>
    internal static async Task<string> CodeGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM commun.Reprise WHERE CodeGreffe IS NOT NULL ORDER BY ReprisLe DESC, Id DESC", ct))
            if (await r.ReadAsync(ct) && FormeLigne.Texte(r, "CodeGreffe").Trim() is { Length: > 0 } code) return code;
        await using (var r = await geste.LireAsync("SELECT CodeGreffe FROM soc.Compte WHERE Id = @id", ct, new SqlParameter("@id", geste.Agent.Id)))
            if (await r.ReadAsync(ct) && FormeLigne.Texte(r, "CodeGreffe").Trim() is { Length: > 0 } code) return code;
        return "";
    }
}
