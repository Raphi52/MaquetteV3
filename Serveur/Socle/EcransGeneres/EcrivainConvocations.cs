using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Citer par huissier » des « Convocations » (PROC_GCONV) sur les instances cochees du cabinet (LecteurConvocations.cs : une
/// ligne = instance-demande d'edition-relance-exercice). Mode d'emploi : EcrivainEcran.cs. Plan « RIG v3 100 % fonctionnel », lot 7,
/// 26/11/2026 ; editions de la citation le 27/11/2026.
///
/// SOURCE (ancien RIG, Source\RIG\DLL\Processus\PROC_GCONV\PROC_GCONV\ETP_CITATIONS\OPE_CITATIONS.cs ; proc_gconv.md, Detail OPE) :
///   - LES LIGNES : une LRAR revenue « RECEPTION » ou « NPAI » est grisee, non cochable (:94-95, TreeViewAudience.cs:286-287) ;
///   - LES CONTROLES (Verifier, :251-320), dans l'ordre : la maquette du code de citation (SURV_CEP_CITATION_HUISS, « CITATION » par
///     defaut, Surveillances.cs:423-425) doit avoir un destinataire de type huissier (CEP_EDITION.CEPED_DESTI_MODE_ENVOI, sauts de
///     ligne lus comme « ; », vide = « DI » ; « H », « H,... » ou « HUI ») ; l'huissier est obligatoire pour chaque instance cochee ;
///     une instance cochee deux fois est refusee (doublons de numero de role). Messages au mot pres ;
///   - L'HUISSIER : saisi une fois pour les lignes cochees -- RIG v2 le recopie de la ligne racine sur les lignes vides
///     (TreeViewAudience.cs:186-201) ; un identifiant numerique est un intervenant (INTERVENANT_PC_REPER), sinon un destinataire
///     institutionnel (DTINS_CODE) (:347-349). La liste de RIG v2 ne propose que ceux de la base : un autre est refuse ;
///   - LA DEMANDE (DoPreparationObjetsBeforeOperation, :241-249 ; createDemande, :500-505) : une demande « GCONV instance <role> » par
///     instance, au code GCONV, numerotee dans la serie DMD, sans affaire (Demande.CreateDemande(nom, indicatif, code, cnx),
///     Demande.cs:546 ; lu dans RIG_DEV le 27/11/2026 : DMND_CODE_PROSS = 'GCONV', DMND_ID_AFFRE NULL), avec le role et le dossier RCS ;
///     validee a la sauvegarde (Cloturer("V"), :330), donc ecrite a l'etat « V » ;
///   - L'EVENEMENT (:245, Sauve :323-332) : un evenement de procedure SURVENU au code de citation, date du jour, ajoute a l'instance
///     (EvenementsProcedureV2.SurvenuAsync, sans futur : la citation n'en cree pas) ;
///   - LES EDITIONS (GenererLesEditions, :334-459), dans la file des editions (EditionsEvenementV2) : les editions de l'evenement
///     (CreateDemandeEdition, :359), rattachees a la demande ; l'evenement n'est pas encore sauve quand elles se calculent
///     (DoGenererLesEditions avant DoSauver, :519-522), d'ou « (EP sans n° ordre) » dans leur libelle source -- c'est ce qu'ont les
///     editions d'une citation de RIG_DEV (demandes d'edition 4448155 a 4448158, lues le 27/11/2026). Puis, pour chacune : un
///     huissier INTERVENANT s'ajoute coche quand l'edition vise un huissier (« INST_H » coche, :367-381) ; tout autre huissier coche
///     est decoche (:384-386) ; un huissier qui a un nom de coffre fait passer l'edition au coffre, sans impression (:388-391) ; la case
///     « Éditer le Kbis » ajoute, POUR CHAQUE edition, un KBIS du dossier RCS (reglage LOT1_KBISXML_1_PDF, type RIG_LOT_UN, source
///     DOSSIER_RCS, imprime, memes destinataires, au coffre si l'edition l'est, :436-457).
///   - LA FACTURE de la citation (plan-0b5d53ce, lot 16, 04/12/2026) : les ARTICLES de l'evenement (node.eveProACreerCITATION.
///     CreateArticles(), EvenementProcedure.cs:2443-2493 : FacturationV2.ArticlesEvenementAsync, sans date -- la correspondance se
///     fait au tarif de la saisine -- le premier portant Instance.CommentaireFacturation, Instance.cs:379-387 : « role nom courant »).
///     Ses CONTROLES (Verifier, :286-304), quand la diligence n'est PAS tarifee (DiligenceRcsParametre.DLGPA_TARIFER) et que
///     l'evenement porte des articles : le dossier RCS de la relance (« La récupération du dossier RCS pour l'instance X a échoué. »)
///     et son premier dirigeant representant legal vivant (DossierRCS.GetDirigeantsRepresentantLegauxVivants, DossierRCS.cs:1254-1256 :
///     « La récupération du 1er dirigeant du dossier N pour l'instance X a échoué. ») -- la ligne de l'instance en rouge, rien
///     d'ecrit. Son EDITION (GenererLesEditions, :461-489), pour la meme condition : une demande « Facture » du reglage LOT2_FACTURE
///     (RIG_LOT_UN, source INSTANCE = le numero source de l'instance, sans impression, hors tableau), adressee au premier dirigeant
///     par un INFO_DESTINATAIRE (InfoDestinataire.CreateInfoDestinataire(nom, bloc, adresse, false), InfoDestinataire.cs:94-113 :
///     Dirigeant.NomDestinataire, Dirigeant.cs:403-420, et le bloc « adresse|adresse » que RIG v2 ecrit en passant l'adresse comme
///     designation) ; RIG v2 la calcule avant la facture et la pose meme si la facture n'est pas creee. La FACTURE (GenererFacture,
///     :214-238, apres l'evenement, Sauve :323-332) : le client tire des parties (Client.CreateClientInstance, Client.cs:806-900 :
///     FacturationV2.ClientInstanceAsync) et, SEULEMENT s'il est a creer (« if (ClientCreated) », :224), la facture ou la tarification
///     selon la diligence (Facture.CreateFactureSimpleFactureOuTarife(DLGPA_TARIFER, affaire, demande, articles, client, saisine, role,
///     commentaire), :228-230 : FacturationV2.FacturerInstanceAsync), la demande GCONV passant dans l'affaire de l'instance. Une erreur
///     de facture n'arrete pas la citation (catch, :237-243) : le message la dit, et le courriel « Erreur création facture GCONV » part a
///     la hotline judiciaire apres la validation (lot 55 : GesteEnCours.EnvoyerApres). Mesure du 04/12/2026 sur
///     RIG_DEV : 786 demandes GCONV portent des articles depuis 2024 (763 factures) ; la citation 2026OP00960 (saisine du 27/02/2026,
///     demande D2615200067) est facturee 24-INJCIT et sa composition 24-35, 24-12, 24-902, references client = le role, commentaire =
///     « 2026OP00960 Le PRESIDENT ... », et son edition « Facture » va a « M. BOUZRIBA Driss » ; 747 demandes ont cette edition.
///
///   - la COPIE CONFORME de l'ordonnance (:397-449 du tag 2026.6.6 ; lot 24 du plan-30d57fd7) : la piece numerisee de la premiere decision de
///     l'instance (VIDIGED_INDEX), rangee en GED (CreateDemandeEditionPieceNumerisee), suit CHAQUE edition de la citation : ses
///     destinataires, au papier SURV_GCONV_PAPIER_ORDO, en « COPIE_CONFORME ». Une edition au coffre emmene sa copie, a la categorie de coffre
///     de la nature de la piece, sinon celle de la citation. Sans piece, l'instance est citee et le message le dit (:274-284) ;
///   - le KBIS porte le sceau et la signature (SCEAU, tag 2026.6.6 : sans lui, il sort sans signature).
///
/// CE QUE LA V3 NE REPREND PAS (nomme, rien en silence, avec la raison) :
///   - ce que EditionsEvenementV2 ne calcule pas (son en-tete) : une maquette qui en a besoin REFUSE la citation, avec son nom ;
///   - l'adresse d'un huissier INTERVENANT (interv.Adresse.AdresseMultiLignesPourEdition, :352) : la V3 ne recompose pas l'adresse
///     d'edition d'un intervenant ; son destinataire s'ajoute sans adresse.
/// LA DEMANDE GCONV validee porte sa date de validation, son arrivee et sa ligne du rapport general (SauvegardeInstanceV2.ValiderAsync ;
/// RIG_DEV, 188 demandes GCONV validees en 2026, toutes avec ; lot 16 du plan-0b5d53ce, 04/12/2026).
/// </summary>
internal sealed class EcrivainConvocations : IEcrivainEcran
{
    public string Procedure => "PROC_GCONV";

    public string Ecran => "Convocations";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Decider];

    /// <summary>Le geste (le Valider du descripteur, Surveiller.cs) et ses parametres, au mot pres. La case Kbis est
    /// CheckBoxEditerKbis de RIG v2 (OPE_CITATIONS.cs:436).</summary>
    internal const string Citer = "Citer par huissier", ParametreHuissier = "Huissier", ParametreKbis = "Éditer le Kbis";

    /// <summary>Le reglage d'edition du KBIS de la citation (OPE_CITATIONS.cs:437).</summary>
    internal const string ReglageKbis = "LOT1_KBISXML_1_PDF";

    /// <summary>Le reglage d'edition de la facture de la citation et son libelle (OPE_CITATIONS.cs:474-475).</summary>
    internal const string ReglageFacture = "LOT2_FACTURE", LibelleFacture = "Facture";

    /// <summary>La hotline judiciaire, destinataire et expeditrice du courriel d'une facture de citation en echec (OPE_CITATIONS.cs:239-242).</summary>
    internal const string HotlineJudiciaire = "JudiciaireHotline@amitel.fr";

    /// <param name="Tarifer">DiligenceRcsParametre.DLGPA_TARIFER de la diligence de la relance (faux sans parametre).</param>
    private sealed record Ligne(int IdInstance, string Role, string? TypeDate, int? IdDossier, EditionsEvenementV2.Instance Instance,
                                bool Tarifer, int IdAffaire, DateTime? Saisine, string NomCourant, string RepGeneral, string? NumeroGestion);

    /// <summary>Ce que la facture d'une ligne retient AVANT toute ecriture : ses articles, et le premier dirigeant a qui va son edition
    /// (null : pas d'edition -- diligence tarifee ou aucun article).</summary>
    private sealed record FactureLigne(IReadOnlyList<FacturationV2.ArticleDemande> Articles, string Commentaire, Dirigeant? Destinataire);

    /// <summary>Le premier dirigeant representant legal vivant : Dirigeant.NomDestinataire (Dirigeant.cs:403-420) et son adresse.</summary>
    private sealed record Dirigeant(string Nom, int? IdAdresse);

    /// <summary>La piece numerisee de l'ordonnance, son libelle d'edition et sa categorie de coffre (VGPRM_EXPERIAN_COFFRE de sa nature).</summary>
    private sealed record Ordonnance(int Id, Guid Guid, string Extension, string Libelle, string LibelleSource, string? CategorieCoffre);

    private sealed record Huissier(string Nom, bool EstIntervenant, string Adresse, string Email, string NomCoffre);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var d = geste.Demande;
        if (d.Nom != Citer) return IssueGeste.Refuser($"Le geste « {d.Nom} » n'existe pas aux convocations de RIG v2.");
        if (d.Ids.Length == 0) return IssueGeste.Refuser("Cochez au moins une instance.");
        var lignes = new List<Ligne>();
        // L'id de chaque ligne cochee : un refus qui la vise la met en rouge (lot 16 du plan-0b5d53ce).
        var idDe = new Dictionary<Ligne, string>(ReferenceEqualityComparer.Instance);
        foreach (var id in d.Ids)
        {
            if (await LireLigneAsync(geste, id, ct) is not { } l)
                return IssueGeste.Refuser(IssueGeste.Ligne(id, $"L'instance « {id} » n'est pas une convocation de la base du greffe."));
            if (l.TypeDate is "RECEPTION" or "NPAI")
                return IssueGeste.Refuser(IssueGeste.Ligne(id, $"La LRAR de l'instance {l.Role} est revenue ({l.TypeDate}) : sa ligne est grisée, elle ne se cite pas."));
            lignes.Add(l);
            idDe[l] = id;
        }

        // Verifier (OPE_CITATIONS.cs:251-320).
        var code = await CodeCitationAsync(geste, ct);
        if (!await MaquetteAvecHuissierAsync(geste, code, ct))
            return IssueGeste.Refuser("Il faut paramétrer un destinataire de type H sur la maquette du code événement CITATION.");
        var saisi = d.Valeurs.TryGetValue(ParametreHuissier, out var h) ? h.Trim() : "";
        if (saisi.Length == 0) return IssueGeste.Refuser(new ChampEnErreur(ParametreHuissier, "La saisie de l'huissier est obligatoire pour l'instance " + lignes[0].Role));
        var doublons = lignes.GroupBy(l => l.Role).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (doublons.Count > 0)
        {
            var liste = string.Join(";", doublons);
            // Chaque ligne d'une instance cochee plusieurs fois passe en rouge : l'agent en decoche une.
            return IssueGeste.Refuser(doublons.Count > 1 ? $"Les instances suivantes {liste} ont été cochées plusieurs fois."
                                                         : $"L'instance suivante {liste} a été cochée plusieurs fois.",
                [.. lignes.Where(l => doublons.Contains(l.Role)).Select(l => IssueGeste.Ligne(idDe[l], $"L'instance suivante {l.Role} a été cochée plusieurs fois."))]);
        }
        if (await HuissierAsync(geste, saisi, ct) is not { } huissier)
            return IssueGeste.Refuser(new ChampEnErreur(ParametreHuissier, $"L'huissier « {saisi} » n'est pas dans la base du greffe."));
        var kbis = d.Valeurs.TryGetValue(ParametreKbis, out var k) && k == "oui";
        (SortedDictionary<string, string> Parametres, string CodeDocument, bool Impression)? reglageKbis = null;
        if (kbis)
        {
            reglageKbis = await EditionsEvenementV2.ReglageEditionAsync(geste, ReglageKbis, ct);
            if (reglageKbis is null) return IssueGeste.Refuser($"Le réglage d'édition {ReglageKbis} du Kbis n'est pas dans la base du greffe.");
            // RIG v2 lit node.Dossier sans garde (:442) ; son message pour un dossier introuvable (:301).
            if (lignes.FirstOrDefault(l => l.IdDossier is null) is { } sansDossier)
                return IssueGeste.Refuser(IssueGeste.Ligne(idDe[sansDossier], "La récupération du dossier RCS pour l'instance " + sansDossier.Role + " a échoué."));
        }

        // La facture de chaque ligne, controlee avant toute ecriture (Verifier, :286-304 ; voir l'en-tete, LA FACTURE).
        // fix-ok: objection du juge (lot 16, plan-0b5d53ce, 04/12/2026), mesuree -- la citation ne facturait rien au motif « pas de moteur de
        // facturation », faux depuis le socle du lot 5 ; RIG_DEV : 786 demandes GCONV avec articles depuis 2024, 763 factures (D2615200067 :
        // 24-INJCIT + 24-35, 24-12, 24-902) et 747 editions « Facture ». Controles, edition et facture ajoutes en une passe.
        var facturees = new List<string>();
        var factures = new Dictionary<Ligne, FactureLigne>(ReferenceEqualityComparer.Instance);
        (SortedDictionary<string, string> Parametres, string CodeDocument, bool Impression)? reglageFacture = null;
        foreach (var l in lignes)
        {
            var commentaire = CommentaireFacturation(l);
            var (articles, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, l.IdInstance, code, null, commentaire, ct);
            if (articles is null) return IssueGeste.Refuser(IssueGeste.Ligne(idDe[l], refusArticles!));
            Dirigeant? destinataire = null;
            if (!l.Tarifer && articles.Count > 0)
            {
                if (l.IdDossier is not { } idDossier)
                    return IssueGeste.Refuser(IssueGeste.Ligne(idDe[l], "La récupération du dossier RCS pour l'instance " + l.Role + " a échoué."));
                destinataire = await PremierDirigeantAsync(geste, idDossier, ct);
                if (destinataire is null)
                    return IssueGeste.Refuser(IssueGeste.Ligne(idDe[l], $"La récupération du 1er dirigeant du dossier {l.NumeroGestion} pour l'instance {l.Role} a échoué."));
                // RIG v2 lit param.PRMED_LISTEXML sans garde (:474) : sans le reglage, la citation ne se valide pas.
                reglageFacture ??= await EditionsEvenementV2.ReglageEditionAsync(geste, ReglageFacture, ct);
                if (reglageFacture is null)
                    return IssueGeste.Refuser(IssueGeste.Ligne(idDe[l], $"Le réglage d'édition {ReglageFacture} de la facture n'est pas dans la base du greffe."));
            }
            factures[l] = new FactureLigne(articles, commentaire, destinataire);
        }

        // DoPreparationObjetsBeforeOperation, GenererLesEditions puis Sauve (:241-249, :334-459, :323-332).
        var traces = new List<TraceGeste>();
        var editions = 0;
        var sansCopie = new List<string>();
        var papier = await ReglageAsync(geste, "SURV_GCONV_PAPIER_ORDO", ct);
        foreach (var l in lignes)
        {
            var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
            if (numero is null) return IssueGeste.Refuser(refus!);
            var idDemande = await DemandesRcs.CreerAsync(geste, new Dictionary<string, object?>
            {
                ["NumeroDemande"] = numero, ["Etat"] = "V", ["CodeFonction"] = "GCONV", ["CreeLe"] = geste.Maintenant,
                ["EstEnCours"] = false, ["NomAgent"] = geste.Agent.NomAffiche, ["Nom"] = "GCONV instance " + l.Role,
                ["NumeroIndicatif"] = l.Role, ["Numeros"] = l.Role, ["IdDossier"] = l.IdDossier,
            }, ct);
            if (await SauvegardeInstanceV2.ValiderAsync(geste, idDemande, "GCONV", ct) is { } refusValidation) return IssueGeste.Refuser(refusValidation);

            var ecrits = await EvenementsProcedureV2.SurvenuAsync(geste, l.IdInstance, code, geste.Maintenant.Date, avecFutur: false, ct);
            var calcul = await EditionsEvenementV2.CalculerAsync(geste, l.Instance,
                new EditionsEvenementV2.Evenement(code, ecrits.NumeroSource, geste.Maintenant.Date, null, await AvecPieceAsync(geste, ecrits.IdSurvenu, ct)),
                "la citation", ct);
            if (calcul.NonRepris is { } nonRepris) return IssueGeste.Refuser(nonRepris);

            var ordonnance = await OrdonnanceAsync(geste, l.IdInstance, ct);
            if (ordonnance is null) sansCopie.Add(l.Role);
            var ids = new List<int>();
            foreach (var e in calcul.Editions)
            {
                AjusterHuissier(e, huissier);
                var depot = await EditionsEvenementV2.DeposerAsync(geste, idDemande, e, ct);
                ids.Add(depot.Id);
                if (ordonnance is not null) ids.Add(await CopieConformeAsync(geste, idDemande, l, ordonnance, e, depot, papier, ct));
                if (reglageKbis is not { } rk) continue;
                var edKbis = new EditionsEvenementV2.Edition
                {
                    Parametres = new SortedDictionary<string, string>(rk.Parametres, StringComparer.Ordinal), Destinataires = e.Destinataires,
                    Impression = true, TypeGeneration = "RIG_LOT_UN", LibelleImpose = "KBIS",
                };
                edKbis.Parametres["SCEAU"] = "sceau-et-signature";
                edKbis.Colonnes["DMNED_CODE_ENTITE_SOURCE"] = "DOSSIER_RCS";
                edKbis.Colonnes["DMNED_VALEUR_ID_SOURCE"] = l.IdDossier!.Value.ToString(CultureInfo.InvariantCulture);
                edKbis.Colonnes["DMNED_IMPRESSION"] = true;
                if (depot.Coffre)
                {
                    edKbis.Colonnes["DMNED_ENVOI_AU_COFFRE"] = true;
                    edKbis.Colonnes["DMNED_IMPRESSION"] = depot.Impression;
                    edKbis.Colonnes["DMNED_CODE_CFECP"] = depot.CodeCfecp;
                }
                ids.Add((await EditionsEvenementV2.DeposerAsync(geste, idDemande, edKbis, ct)).Id);
            }
            // L'edition de la facture, apres celles de l'evenement (#region facture, :461-489).
            var facture = factures[l];
            if (facture.Destinataire is { } dirigeant)
                ids.Add(await EditionFactureAsync(geste, idDemande, numero, l, dirigeant, reglageFacture!.Value.Parametres, ct));
            editions += ids.Count;
            traces.Add(new TraceGeste("affaire", $"la citation du rôle {l.Role}", ecrits.IdSurvenu.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Instance = l.Role, Evenement = code, Date = geste.Maintenant.Date, Huissier = huissier.Nom, Demande = numero, Editions = ids }));

            // La facture (GenererFacture, :214-238), apres l'evenement : seulement pour un client des parties a creer (:224).
            if (facture.Articles.Count == 0) continue;
            var (client, cree) = await FacturationV2.ClientInstanceAsync(geste, l.IdInstance, ct);
            if (client is null || !cree)
            {
                facturees.Add($"{l.Role} pas de facture : le client des parties {(client is null ? "n'existe pas (aucune partie avec une adresse)" : "est déjà un client du greffe")}");
                continue;
            }
            var (ecrite, idClientCree, motif) = await FacturationV2.FacturerInstanceAsync(geste, l.Tarifer, l.IdAffaire,
                new FacturationV2.DemandeAFacturer(idDemande, numero, l.IdAffaire), facture.Articles, client, l.Saisine ?? geste.Maintenant.Date, l.Role, facture.Commentaire, ct);
            if (ecrite is null)
            {
                facturees.Add($"{l.Role} facture non créée : {motif}");
                // Le courriel « Erreur création facture GCONV » a la hotline judiciaire (catch de GenererFacture, OPE_CITATIONS.cs:237-243 :
                // de et a JudiciaireHotline@amitel.fr), apres la validation de la citation (GesteEnCours.EnvoyerApres, lot 55).
                var texte = $"Greffe : {await BodaccV2.CodeGreffeAsync(geste, ct)}, utilisateur : {geste.Agent.CompteWindows}\r\n"
                            + $"Erreur dans la sauvegarde de la facture de l'instance {l.Role}\r\n\r\n\r\n Détails de l'erreur : \r\n"
                            + $"Erreur lors de la facturation : {motif}";
                geste.EnvoyerApres(new Courriels.CourrielCompose("HOTLINE_FACTURE_GCONV", HotlineJudiciaire, HotlineJudiciaire, "Erreur création facture GCONV",
                    texte, System.Net.WebUtility.HtmlEncode(texte).Replace("\r\n", "<br/>", StringComparison.Ordinal), Mode: "AUTO",
                    Origine: $"Convocations : facture de la citation de l'instance {l.Role}", Agent: geste.Agent.CompteWindows));
            }
            else
            {
                facturees.Add($"{l.Role} {ecrite.Message()}");
                traces.AddRange(ecrite.Traces(idClientCree, numero));
            }
        }
        var n = lignes.Count;
        var file = editions switch
        {
            0 => "Aucune édition n'est paramétrée pour la citation.",
            1 => "1 édition placée dans la file des éditions.",
            _ => $"{editions} éditions placées dans la file des éditions.",
        };
        var factu = facturees.Count == 0 ? "" : $" Facture : {string.Join(" ; ", facturees)}.";
        var copies = sansCopie.Count == 0 ? "" : $" La copie de l'ordonnance n'a pas été trouvée et ne pourra pas être imprimée pour {(sansCopie.Count > 1 ? "les instances" : "l'instance")} {string.Join(", ", sansCopie)}.";
        return IssueGeste.Ecrit($"{n} citation{(n > 1 ? "s" : "")} par huissier enregistrée{(n > 1 ? "s" : "")} ({huissier.Nom}). {file}{factu}{copies}",
                                [.. d.Ids], [.. traces]);
    }

    /// <summary>La piece numerisee de la premiere decision de l'instance (VidigedIndex.GetVidigedIndexParDJ, VidigedIndex.cs:200-207) ; null sans piece.</summary>
    private static async Task<Ordonnance?> OrdonnanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.VIDIGED_INDEX", ct);
        if (!colonnes.Contains("VGIDX_ID_DCJDC") || !colonnes.Contains("VGIDX_GUID_DOCUMENT")) return null;
        var parametrage = await EditionsV2.ColonnesAsync(geste, "v2.VIDIGED_PARAMETRAGE", ct);
        string C(string colonne) => colonnes.Contains(colonne) ? $"x.{colonne}" : $"NULL AS {colonne}";
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) x.VGIDX_ID_VGIDX, CONVERT(varchar(36), x.VGIDX_GUID_DOCUMENT) AS Guid, {C("VGIDX_EXTENSION")}, {C("VGIDX_LIBELLE")}, n.Libelle AS Nature, n.Coffre
            FROM (SELECT TOP (1) Id FROM pcol.Decision WHERE IdInstance = @i
                  ORDER BY CASE WHEN COALESCE(DateDecision, DatePrevue) IS NULL THEN 1 ELSE 0 END, COALESCE(DateDecision, DatePrevue), TypeDecision, Id) AS d
            JOIN v2.VIDIGED_INDEX AS x ON x.VGIDX_ID_DCJDC = d.Id
            {(parametrage.Count == 0 ? "CROSS JOIN (SELECT CAST(NULL AS varchar(255)) AS Libelle, CAST(NULL AS varchar(50)) AS Coffre) AS n" : $"""
            OUTER APPLY (SELECT TOP (1) VGPRM_LIBELLE AS Libelle, {(parametrage.Contains("VGPRM_EXPERIAN_COFFRE") ? "VGPRM_EXPERIAN_COFFRE" : "CAST(NULL AS varchar(50))")} AS Coffre
                         FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = x.VGIDX_NATURE_DOC) AS n
            """)}
            ORDER BY x.VGIDX_ID_VGIDX
            """, ct, new SqlParameter("@i", idInstance));
        if (!await r.ReadAsync(ct) || !Guid.TryParse(FormeLigne.Texte(r, "Guid"), out var guid) || guid == Guid.Empty) return null;
        string? Texte(string colonne) => FormeLigne.Texte(r, colonne).Trim() is { Length: > 0 } t ? t : null;
        return new Ordonnance(Convert.ToInt32(r["VGIDX_ID_VGIDX"], CultureInfo.InvariantCulture), guid, Texte("VGIDX_EXTENSION") ?? "pdf",
            Texte("Nature") is { } nature ? nature + " numérisée" : "Document numérisé", FormeLigne.Texte(r, "VGIDX_LIBELLE"), Texte("Coffre"));
    }

    /// <summary>La copie conforme qui suit une edition de la citation (voir l'en-tete) : son document en GED, puis sa demande d'edition.</summary>
    private static async Task<int> CopieConformeAsync(GesteEnCours geste, int idDemande, Ligne l, Ordonnance o, EditionsEvenementV2.Edition citation,
        EditionsEvenementV2.Depot depot, string? papier, CancellationToken ct)
    {
        var login = geste.Agent.CompteWindows;
        var document = Guid.NewGuid().ToString("D").ToUpperInvariant();
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = document, ["GDRG_GUID_VIDIGED"] = o.Guid, ["GDRG_BASE_VIDIGED"] = TitreExecutoireV2.BaseJudiciaire,
            ["GDRG_EXTENSION"] = o.Extension, ["GDRG_REFERENCE"] = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION",
            ["GDRG_LOGIN_NT_ARCHIVAGE"] = login.Length > 35 ? login[..35] : login, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        var copie = new EditionsEvenementV2.Edition
        {
            TypeGeneration = "EMISSION_SIMPLE", LibelleImpose = o.Libelle, LibelleSource = o.LibelleSource, Impression = depot.Impression || !depot.Coffre,
            Destinataires = [.. citation.Destinataires.Select(d => d.Copie())], Cible = citation.Cible?.Copie(), SansListeDestinataires = citation.SansListeDestinataires,
            Coffre = depot.Coffre,
        };
        foreach (var (colonne, valeur) in new (string, object?)[]
        {
            ("DMNED_CODE_ENTITE_SOURCE", "VIDIGED_INDEX"), ("DMNED_VALEUR_ID_SOURCE", o.Id.ToString(CultureInfo.InvariantCulture)),
            ("DMNED_NUM_DOCUMENT_EDITION", document), ("DMNED_PHASE_TRAITEMENT", "E"), ("DMNED_PARAMETRAGE_COPIE_CONFORME", "COPIE_CONFORME"),
            ("DMNED_TYPE_PAPIER", papier is { Length: > 0 } ? papier : "NORMAL"), ("DMNED_IMPRIMANTE", await TitreExecutoireV2.ImprimanteAgentAsync(geste, ct)),
            ("DMNED_LES_NUMEROS", string.Join(" ", l.Role, l.RepGeneral).Trim()), ("DMNED_CODE_CFECP", depot.Coffre ? o.CategorieCoffre ?? depot.CodeCfecp : null),
        })
            copie.Colonnes[colonne] = valeur;
        if (citation.Cible is null) copie.Colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = EditionsEvenementV2.DocumentInterne;
        return (await EditionsEvenementV2.DeposerAsync(geste, idDemande, copie, ct)).Id;
    }

    private static async Task<string?> ReglageAsync(GesteEnCours geste, string code, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT Valeur FROM soc.Reglage WHERE Code = @c", ct, new SqlParameter("@c", code)) as string;

    /// <summary>Instance.CommentaireFacturation (Instance.cs:379-387) de l'instance sauvee : « role nom courant », a la longueur
    /// d'ARTUT_COMMENTAIRE (255) ; sans nom courant, le role seul (GetNomCourantInstance d'une instance sans partie).</summary>
    private static string CommentaireFacturation(Ligne l)
    {
        var commentaire = (l.Role + " " + l.NomCourant).Trim();
        return commentaire.Length > 255 ? commentaire[..255] : commentaire;
    }

    /// <summary>
    /// L'edition « Facture » de la citation (OPE_CITATIONS.cs:461-489) : le reglage LOT2_FACTURE (CreateDemandeEdition(demande,
    /// RIG_LOT_UN, PRMED_LISTEXML, "Facture")), source INSTANCE = le numero source de l'instance, sans impression, adressee au premier
    /// dirigeant par son INFO_DESTINATAIRE (InfoDestinataire.CreateInfoDestinataire(nom, bloc, adresse, false), InfoDestinataire.cs:94-113 :
    /// transmission IMP, ni client, ni lot pret, ni lot transmis ; bloc = le bloc passe en designation, « | », le bloc de l'adresse).
    /// Absente du tableau des editions (IsEditionAbsenteDuTableau) : elle s'enregistre comme les editions hors liste de RIG_DEV (demande
    /// 4432685, citation D2615200067) -- au document interne, parametres de generation HAS_OBSERVATION et NUM_DEMANDE, groupee
    /// (CreateDemandeEdition, DemandeEdition.cs:554-558), libelle source = le nom courant de l'instance, numeros = role et repertoire.
    /// </summary>
    private static async Task<int> EditionFactureAsync(GesteEnCours geste, int idDemande, string numeroDemande, Ligne l, Dirigeant dirigeant,
        SortedDictionary<string, string> parametres, CancellationToken ct)
    {
        int? info = null;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.INFO_DESTINATAIRE", ct);
        if (colonnes.Count > 0)
        {
            var bloc = dirigeant.IdAdresse is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "";
            info = await geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS", new Dictionary<string, object?>
            {
                ["INFDS_NOM_DESTINATAIRE"] = dirigeant.Nom, ["INFDS_CLIENT"] = false, ["INFDS_TRANSMISSION"] = "IMP", ["INFDS_FORMAT_NON_STRUCTURE"] = false,
                ["INFDS_LOT_PRET"] = false, ["INFDS_LOT_TRANSMIS"] = false,
                ["INFDS_BLOC_ADRESSE"] = dirigeant.IdAdresse is null ? bloc : (bloc.Length > 75 ? bloc[..75] : bloc) + "|" + bloc,
            }.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        }
        var e = new EditionsEvenementV2.Edition
        {
            Parametres = new SortedDictionary<string, string>(parametres, StringComparer.Ordinal), TypeGeneration = "RIG_LOT_UN",
            LibelleImpose = LibelleFacture, SansListeDestinataires = true, Impression = false, LibelleSource = l.NomCourant,
        };
        e.Colonnes["DMNED_CODE_ENTITE_SOURCE"] = "INSTANCE";
        e.Colonnes["DMNED_VALEUR_ID_SOURCE"] = l.Instance.NumeroSource;
        e.Colonnes["DMNED_IMPRESSION"] = false;
        e.Colonnes["DMNED_ID_INFDS"] = info;
        e.Colonnes["DMNED_DESIGNATION_DESTINATAIRE"] = "Document interne";
        e.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;
        e.Colonnes["DMNED_LES_NUMEROS"] = string.Join(" ", l.Role, l.RepGeneral);
        e.Colonnes["DMNED_PARAMETRE_GENERATION"] = DepotsPcV2.Generation(new Dictionary<string, string>
        {
            ["HAS_OBSERVATION"] = await DepotsPcV2.ObservationAsync(geste, ReglageFacture, ct), ["NUM_DEMANDE"] = numeroDemande,
        });
        return (await EditionsEvenementV2.DeposerAsync(geste, idDemande, e, ct)).Id;
    }

    /// <summary>DossierRCS.PremierDirigeantRepresentantLegalVivant (DossierRCS.cs:1254-1262 : fonction representant legal, non supprime,
    /// par numero d'ordre) et son Dirigeant.NomDestinataire (Dirigeant.cs:403-420) : une PM, sa denomination d'usage et son nom
    /// commercial ; une PP, l'abrege d'edition de sa civilite (CIVILITE.LibelleAbrege, sinon le code), son nom et son prenom
    /// d'usage. Null sans dirigeant.</summary>
    private static async Task<Dirigeant?> PremierDirigeantAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) dg.IdAdresse, dg.EstPhysique, dg.Denomination, dg.NomCommercial, COALESCE(c.LibelleAbrege, dg.Civilite) AS Civilite, dg.NomUsage, dg.Prenom
            FROM rcs.DirigeantNomme AS dg JOIN rcs.FonctionDirigeant AS f ON f.Code = dg.Fonction AND f.EstRepresentantLegal = 1 LEFT JOIN ref.Civilite AS c ON c.Code = dg.Civilite
            WHERE dg.IdDossier = @d AND dg.EstSupprime = 0
            ORDER BY dg.Ordre, dg.Id
            """, ct, new SqlParameter("@d", idDossier));
        if (!await r.ReadAsync(ct)) return null;
        string T(string colonne) => FormeLigne.Texte(r, colonne);
        var nom = r["EstPhysique"] is true ? $"{T("Civilite")} {T("NomUsage")} {T("Prenom")}" : $"{T("Denomination")} {T("NomCommercial")}";
        return new Dirigeant(nom.Trim(), r["IdAdresse"] is int adresse ? adresse : null);
    }

    /// <summary>L'huissier choisi dans les destinataires d'une edition (OPE_CITATIONS.cs:364-391) : un intervenant s'ajoute coche si
    /// l'edition vise un huissier ; tout autre huissier coche est decoche ; un nom de coffre fait passer l'edition au coffre.</summary>
    private static void AjusterHuissier(EditionsEvenementV2.Edition e, Huissier huissier)
    {
        if (huissier.EstIntervenant && e.Destinataires.Any(x => x.ParDefaut == "1" && x.Code == "INST_H"))
            e.Destinataires.Add(new EditionsEvenementV2.Destinataire
            {
                ParDefaut = "1", Code = "INST_H", Valeur = huissier.Nom, Libelle = huissier.Nom, Adresse = huissier.Adresse, Email = huissier.Email,
                NomCoffre = huissier.NomCoffre,
            });
        foreach (var autre in e.Destinataires.Where(x => x.ParDefaut == "1" && x.Code == "INST_H" && x.Valeur != huissier.Nom))
            autre.ParDefaut = "0";
        if (huissier.NomCoffre.Length > 0)
        {
            e.Colonnes["DMNED_ENVOI_AU_COFFRE"] = true;
            e.Colonnes["DMNED_IMPRESSION"] = false;
        }
    }

    /// <summary>Le code d'evenement de la citation (Surveillances.GetCodeEveProCitationHuissier, Surveillances.cs:423-425).</summary>
    private static async Task<string> CodeCitationAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = 'SURV_CEP_CITATION_HUISS'", ct);
        return await r.ReadAsync(ct) && FormeLigne.Texte(r, "Valeur") is { Length: > 0 } v ? v : "CITATION";
    }

    /// <summary>Un destinataire de type huissier sur la maquette du code (Verifier, OPE_CITATIONS.cs:252-263).</summary>
    private static async Task<bool> MaquetteAvecHuissierAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        var modes = new List<string>();
        await using (var r = await geste.LireAsync("SELECT CEPED_DESTI_MODE_ENVOI FROM v2.CEP_EDITION WHERE CEPED_CODE_EVE_PRO = @c", ct,
                         new SqlParameter("@c", code)))
            while (await r.ReadAsync(ct)) modes.Add(FormeLigne.Texte(r, "CEPED_DESTI_MODE_ENVOI"));
        return modes.Any(m => (m.Length == 0 ? "DI" : m.Replace("\r\n", ";", StringComparison.Ordinal)).Split(';')
                                 .Any(x => x == "H" || x.StartsWith("H,", StringComparison.Ordinal) || x == "HUI"));
    }

    /// <summary>L'huissier saisi : un intervenant (id numerique) ou un destinataire institutionnel (OPE_CITATIONS.cs:347-354) -- son
    /// nom, son courriel et son nom de coffre (les colonnes brutes, :353-354).</summary>
    private static async Task<Huissier?> HuissierAsync(GesteEnCours geste, string saisi, CancellationToken ct)
    {
        var numerique = int.TryParse(saisi, NumberStyles.None, CultureInfo.InvariantCulture, out var id);
        await using var r = numerique
            ? await geste.LireAsync("""
                SELECT Denomination AS Nom, '' AS Adresse, Courriel AS Email, NomCoffre AS Coffre
                FROM rcs.IntervenantHabituel WHERE Id = @id
                """, ct, new SqlParameter("@id", id))
            : await geste.LireAsync("""
                SELECT DTINS_CODE AS Nom, DTINS_BLOC_ADRESSE AS Adresse, DTINS_ADRESSE_MAIL AS Email, DTINS_NOM_COFFRE AS Coffre
                FROM v2.DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_CODE = @c
                """, ct, new SqlParameter("@c", saisi));
        return await r.ReadAsync(ct)
            ? new Huissier(FormeLigne.Texte(r, "Nom"), numerique, FormeLigne.Texte(r, "Adresse"), FormeLigne.Texte(r, "Email"), FormeLigne.Texte(r, "Coffre"))
            : null;
    }

    /// <summary>La piece numerisee de l'evenement ecrit (EVNPR_AVEC_PIECE_NUMERISE, posee d'apres son code).</summary>
    private static async Task<bool> AvecPieceAsync(GesteEnCours geste, int idEvenement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT APieceNumerisee AS EVNPR_AVEC_PIECE_NUMERISE FROM pcol.Evenement WHERE Id = @id", ct,
                                                  new SqlParameter("@id", idEvenement));
        return await r.ReadAsync(ct) && r[0] is true;
    }

    /// <summary>Une ligne du lecteur (« instance-demande d'edition-relance-exercice ») : l'instance (son affaire, sa saisine, son nom
    /// courant et son repertoire, pour la facture), le retour de sa LRAR, le dossier RCS de sa relance (le meme chemin que
    /// LecteurConvocations : diligence, action, dossier) et la tarification de sa diligence (DiligenceRcs.DiligenceRcsParametre).</summary>
    private static async Task<Ligne?> LireLigneAsync(GesteEnCours geste, string id, CancellationToken ct)
    {
        var parts = id.Split('-');
        if (parts.Length < 3 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var instance)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var edition)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var relance)) return null;
        await using var r = await geste.LireAsync("""
            SELECT i.NumeroRole AS INSTN_NUM_ROLE, l.TypeRetour AS LRARI_TYPE_DATE, s.Id AS IdDossier, s.NumeroGestion, i.NumeroSource AS INSTN_NUMERO_SOURCE, i.NatureAffaire AS INSTN_NATURE_AFFAIRE,
                   i.NatureParticuliere AS INSTN_NAT_AFF_PART, i.TypeActeProcedure AS INSTN_CODE_ACTE_PROCE, i.IdAffaire AS INSTN_ID_AFFRE, i.DateSaisine AS INSTN_DATE_SAISINE_GREFFE, i.NomCourant AS INSTN_NOM_COURANT,
                   i.NumeroRepertoire AS INSTN_NUM_REP_GENERAL, CONVERT(bit, ISNULL(p.EstTarifee, 0)) AS Tarifer
            FROM pcol.Instance AS i WITH (UPDLOCK, HOLDLOCK)
            JOIN v2.DEMANDE_EDITION AS de ON de.DMNED_ID_DMNED = @edition
            JOIN edi.LettreRecommandee AS l ON l.Numero = de.DMNED_NUM_LRAR AND l.TypeLettre IS NOT NULL
            LEFT JOIN rcs.Relance AS rr ON rr.Id = @relance
            LEFT JOIN rcs.Diligence AS g ON g.Id = rr.IdDiligence
            LEFT JOIN rcs.ParametreDiligence AS p ON p.Id = g.IdParametreDiligence
            LEFT JOIN rcs.Action AS ar ON ar.Id = g.IdActionRcs
            LEFT JOIN rcs.Dossier AS s ON s.Id = ar.IdDossier
            WHERE i.Id = @instance
            """, ct, new SqlParameter("@instance", instance), new SqlParameter("@edition", edition), new SqlParameter("@relance", relance));
        if (!await r.ReadAsync(ct)) return null;
        string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
        return new Ligne(instance, role, Texte("LRARI_TYPE_DATE"), r["IdDossier"] is DBNull ? null : Convert.ToInt32(r["IdDossier"], CultureInfo.InvariantCulture),
            new EditionsEvenementV2.Instance(instance, role, Texte("INSTN_NUMERO_SOURCE"), Texte("INSTN_NATURE_AFFAIRE"), Texte("INSTN_NAT_AFF_PART"),
                                             Texte("INSTN_CODE_ACTE_PROCE")),
            r["Tarifer"] is true, (int)r["INSTN_ID_AFFRE"],
            FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE"), FormeLigne.Texte(r, "INSTN_NOM_COURANT"), FormeLigne.Texte(r, "INSTN_NUM_REP_GENERAL"),
            Texte("NumeroGestion"));
    }
}
