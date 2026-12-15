using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Rédaction en masse » (PROC_REDA_MASSE) : « Valider au greffe » attribue le numero de minute des decisions cochees deja generees
/// (brouillon ou revision) et les passe « révisé à rendre » ; « Enregistrer délibéré et prononcé » change seulement les appels du
/// delibere et du prononce ; dans la base du greffe. Mode d'emploi : EcrivainEcran.cs ; la liste : LecteurRedactionEnMasse.cs. Plan
/// « RIG v3 100 % fonctionnel », lot 10, 27/11/2026 ; plan-0b5d53ce, lot 10, 03/12/2026 (liberation de la minute, evenement de procedure,
/// delibere et prononce, demandes).
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_REDA_MASSE\ (proc_reda_masse.md, Detail OPE) -- la case « Validation greffe »
/// de la grille et le pipeline GenererLesDemandesEdition (PROC_REDA_MASSE.cs:204-272), dans cet ordre, par decision :
///   1. LE DELIBERE ET LE PRONONCE (:216-223) : les colonnes boutons « Date délibéré » / « Date prononcé » de la grille choisissent un
///      APPEL de l'instance (FormAppelAffaire, OPE_LISTE_DJ_REDA_MASSE.cs:585-639) ; la decision est sauvee si l'un a change
///      (DCJDC_ID_APPAF_DELIBERER, DCJDC_ID_APPAF_PRONONCER). La V3 saisit la DATE de l'audience (« Date de délibéré », « Date de
///      prononcé », les parametres de l'ecran, valables pour chaque decision cochee) et y retrouve l'appel de l'instance ;
///   2. LA VALIDATION GREFFE : DocumentREDA.ValidationGreffe -> _AttribuerNumeroMinute (Outils\DLL\RigReda\Public\DocumentREDA.cs:
///      1675-1748) :
///      a. une minute deja attribuee est d'abord LIBEREE (_RestituerMinutes, :1624-1673) : l'evenement de procedure du type de decision
///         a la date de la decision est supprime, sauf s'il a un depot (« ne sera pas supprimé car il a un dépôt lié », un avertissement) ;
///         le numero est rendu (Numerotation.Restituer, « Annulation REDA » ; en V3 num.Restituer) ; minute et date de la decision
///         s'effacent ;
///      b. la date de la decision ET sa date prevue = la date de l'audience du prononce ; le numero de minute
///         « Numerotation.Generer(R_TYPEDECISI_NUM_REPERTOIRE, annee, quantieme) » (en V3 num.Attribuer, serie par jour) ;
///      c. l'EVENEMENT DE PROCEDURE du type de decision (R_TYPEDECISI_CODE_EVE_PRO, :1720-1736) : survenu a la date de la decision, texte
///         « Le <date>, <type d'evenement> » -- EvenementsProcedureV2.SurvenuAsync, sans futur (CreateEvenementProcedure puis Sauve) ;
///         un code « avec dépôt » n'est pas cree (« ne sera pas créé car en REDA on ne gère pas les EP avec un dépôt », un avertissement) ;
///   3. a la sauvegarde, MajEtatDocs (:385-393) : DocumentREDA.UpdateEtats(ReviseARendre) -- etat de redaction 3, diffusion 1 (non
///      diffusable), stabilite 2 (modifiable avant signature), puis Instance.UpdateCentralisation ;
///   4. LES DEMANDES : la demande de l'instance (Instance.CreateAndLockDemande(false, « REDA_MASSE »), PROC_REDA_MASSE.cs:68-87 : nom
///      courant, role, sequenceur 2J) cloturee validee avec pour mere la demande du processus (_CloturerDemande, :140-149) ; la demande du
///      processus, nommee « REDA en masse » (DoInitObject, PROC_REDA_MASSE.cs:47-51), validee. EditionsV2.DemandeValideeAsync et
///      DemandeProcessusValideeAsync, comme PROC_ORDOSIGN. (RIG_DEV : D1909801241 « REDA en masse » ; les dernieres demandes REDA_MASSE de
///      RIG_DEV datent de 2019 et portent le role dans leurs numeros et aucune mere : le code d'alors ; la V3 suit le code d'aujourd'hui,
///      ou CreateAndLockDemande ne pose pas de numeros et MajDemande, :399-416, n'est jamais appelee.)
/// CONTROLES, avant toute ecriture (au mot pres de RIG v2) :
///   1. un geste connu, au moins une decision cochee, chacune dans la liste de l'audience ;
///   2. la validation n'est permise qu'a l'etat 1 ou 2, ou avec la generation (CanCheckValidation, OPE_LISTE_DJ_REDA_MASSE.cs:873-875) :
///      une decision a l'etat 0 doit d'abord etre generee (voir NON REPRIS) ; une decision a l'etat 3 a deja sa minute ;
///   3. la date saisie du delibere ou du prononce : un appel de l'instance a une audience de ce jour, un seul (la fenetre de RIG v2 n'offre
///      que les appels de l'instance) -- en rouge sur le champ ;
///   4. VerifierSaisie (:1231-1268) : « Veuillez saisir un Modèle de Document pour la(les) décision(s) suivante(s): » (le modele du
///      document REDA, DCMDS_CODE_MODELE_DOCUMENT) et « Veuillez saisir un appel affaire de délibéré et/ou de prononcé pour la(les)
///      décision(s) suivante(s): » (DCJDC_ID_APPAF_DELIBERER et _PRONONCER), suivis des numeros de role (RIG v2 passe a la ligne avant
///      eux : le message d'un geste tient sur une ligne) ; chaque decision en defaut en rouge sur sa ligne ;
///   5. _AttribuerNumeroMinute : « Le type de numérotation métier n'a pu être déterminé » (type de decision sans serie, :1678-1681) ; une
///      minute a liberer sans date de decision (RIG v2 rendrait le numero sur l'annee 1) se refuse en le disant.
/// Traces : famille « affaire », « a modifie », l'etat de redaction, la date, la minute avant et apres, l'evenement, la demande.
///
/// LA GENERATION DU DOCUMENT WORD (« Générer la décision », lot 50 du plan-0b5d53ce, 12/12/2026) -- la case « Génération décision » d'une
/// decision a l'etat 0 (CanCheckGeneration, OPE_LISTE_DJ_REDA_MASSE.cs:863-866 ; pipeline PROC_REDA_MASSE.cs:241-256) :
///   - controles : le delibere et le prononce, puis le modele (« absence de délibéré et/ou de prononcé: », « modèle de document non
///     spécifié: », :345-351 ; chaque decision en rouge sur sa ligne) ; le modele = celui du document deja produit, sinon le parametre
///     « Modèle de document » (la colonne de la grille, ULT_COMBO_MODELE_DOCUMENT : un modele actif), sinon celui du type (:438-445) ;
///   - ecriture : DocumentREDA.GenererDocument (DocumentREDA.cs:474-514) -> REDAGenererDoc.CreateDocument (Outils\DLL\RigReda\Internal\
///     REDAGenererDoc.cs:210-233) : un DOCUMENT_DOSSIER vide (CreateDocumentDossier puis Sauve, ses defauts : GREFFE\DOCUMENT_DOSSIER.cs:
///     110-162), puis le MESSAGE BATCH « REDA » pour REDA_GenererDoc -- Fonction=CreateDocument, CodeGreffe, idDecision, idDocumentDossier,
///     GuidDocument, DateDelivranceGrosse (DateDelivranceGrosseDefaut, :247-262), CodeModeleDocument, entre guillemets, priorite
///     d'affichage -- dans la file de RIG v2 (MessagesBatchV2.EnfilerRedaAsync, lot 18) ; les demandes comme a la validation ;
///   - la REPRISE : RIG v2 attend le document (.Wait(), :228) puis pose signataires et brouillon ; la V3 rend la main. Le document produit
///     (DCMDS_NUM_DOCUMENT_0 et _1) est repris au geste suivant par le chemin de RIG v2 « document existant » (:490-496) : « Générer la
///     décision » le passe en brouillon (UpdateEtats(Brouillon), :435-437), « Valider au greffe » le valide directement (une decision a
///     l'etat 0 se valide avec sa generation, CanCheckValidation :873-875). En cours ou en erreur (DOCUMENT_DOSSIER_ERREUR active), la
///     decision est refusee en rouge avec l'etat du document.
/// NON REPRIS (nomme au chef, lot 50) : ce que RIG v2 fait APRES le retour du moteur dans la meme fenetre -- les signataires du document
/// (_CreateDocument, :517-540 : DCMDS_SIGNATAIRE_1/2, DCMDS_ID_JUG, DCMDS_ID_GRASS) et les annotations de copie executoire
/// (AnnotationsCopieExecutoireDelivree, :511) -- que le chemin « document existant » de RIG v2 ne pose pas non plus ; l'IMPRESSION DE LA
/// MINUTE (ImpressionREDA.TraiterImpression(MinuteSeuleEnMasse) : GenererEdition, :285-319, puis la demande d'edition du document produit)
/// et les DEPENS (RegenererDocument(..., regenererDepens), :278-283) : RIG v2 attend le document d'edition rendu par le moteur pour ecrire
/// sa demande d'edition ; les poser sans ce retour laisserait une demande d'edition sans document. Le COURRIEL d'attribution et d'annulation de la minute
/// (Outils.GestionEnvoiMailMinuteAttributionOuAnnulation, JUDICIAIRE\Fonctions diverses\Outils.cs:246-288) : RIG v2 l'envoie lui-meme
/// en SMTP (RigGreffe.SendMail, RigTools\TOOLS\RigGreffe.cs:1135-1140) a l'adresse REDA_MAIL_NUM_MINUTE_TO, sans file que la V3
/// pourrait remplir ; le socle des courriels de la V3 (ServiceCourriels) ne part qu'APRES la transaction, ce que la route des ecrans
/// generes ne fait pas (ModuleEcransGeneres.cs:62-80) : le message le dit, « simulé ».
/// </summary>
// fix-ok: pas un correctif -- lot 10 du plan-0b5d53ce (03/12/2026) reecrit ce geste en plusieurs passes ; cause de depart mesuree : la
// validation refusait toute minute deja attribuee (« la valider dans RIG v2 ») et n'ecrivait ni l'evenement de procedure de
// _AttribuerNumeroMinute (DocumentREDA.cs:1720-1736) ni les demandes (PROC_REDA_MASSE.cs:68-87, :140-149).
internal sealed class EcrivainRedactionEnMasse : IEcrivainEcran
{
    public string Procedure => "PROC_REDA_MASSE";
    public string Ecran => "Rédaction en masse";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Decider];

    /// <summary>Les gestes du descripteur, au mot pres : la case « Validation greffe » de la grille, et l'enregistrement seul des appels
    /// changes (une ligne « ToSave » sans case cochee, GetDecisionsATraiter, OPE_LISTE_DJ_REDA_MASSE.cs:1188-1196).</summary>
    internal const string Valider = "Valider au greffe", Enregistrer = "Enregistrer délibéré et prononcé";

    /// <summary>La case « Génération décision » de la grille (OPE_LISTE_DJ_REDA_MASSE.cs:863-866 : une decision a l'etat 0), en geste (lot 50).</summary>
    internal const string Generer = "Générer la décision";

    /// <summary>Les parametres de l'ecran qui choisissent le delibere et le prononce (le descripteur, au mot pres).</summary>
    internal const string ChampDelibere = "Date de délibéré", ChampPrononce = "Date de prononcé";

    /// <summary>La colonne « Modèle de document » de la grille (OPE_LISTE_DJ_REDA_MASSE.cs:179-184, ULT_COMBO_MODELE_DOCUMENT), en parametre de
    /// l'ecran : vide, le modele par defaut du type de decision (R_TYPEDECISI_CODE_MODELE_DOC, s'il est actif, :438-445).</summary>
    internal const string ChampModele = "Modèle de document";

    /// <summary>L'entite des documents REDA d'une decision (DocumentREDA.cCodeEntite) et les valeurs par defaut d'un DOCUMENT_DOSSIER neuf
    /// (DocumentDossier.CreateDocumentDossier puis Sauve, REDAGenererDoc.cs:212-213 ; les defauts de GREFFE\DOCUMENT_DOSSIER.cs:110-162).</summary>
    private const string EntiteReda = "REDA_DECI_JUD";

    private static readonly (string Colonne, object Valeur)[] DefautsDocument =
    [
        ("DCMDS_POUR_LE_PRESIDENT", false), ("DCMDS_VALANT_VENTE", false), ("DCMDS_PIECES_JOINTES", (short)0), ("DCMDS_SUPPLEMENT_GROSSE", "0"),
        ("DCMDS_SUPPLEMENT_COPIE", "0"), ("DCMDS_SUPPLEMENT_EXPEDI", "0"), ("DCMDS_POUR_LE_GREFFIER", false),
    ];

    /// <summary>Le code processus de RIG v2 (PROC_REDA_MASSE.Designer.cs:47) et le nom de l'appelant des courriels de minute (:18).</summary>
    private const string CodeProcessus = "REDA_MASSE";

    private sealed record Decision(int Id, int IdInstance, string Role, string Nom, int? IdAffaire, string Etat, string Minute, DateTime? Date,
                                   string Serie, string Modele, int? Delibere, int? Prononce, DateTime? DatePrononce, string CodeEve, string ModeleType);

    /// <summary>Le document REDA d'une decision : aucun, demande au moteur et pas encore produit, en erreur (la derniere erreur active de
    /// DOCUMENT_DOSSIER_ERREUR, DocumentDossier.GetLastErreurActive), ou produit (ses deux documents, DCMDS_NUM_DOCUMENT_0 et _1, REDAGenererDoc.
    /// cs:236-238).</summary>
    private enum EtatDocument { Aucun, EnCours, Erreur, Produit }

    private sealed record DocumentReda(int? Id, EtatDocument Etat, string? Erreur);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom is not (Valider or Enregistrer or Generer)) return IssueGeste.Refuser($"Geste inconnu de l'écran « {Ecran} » : {nom}.");
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0)
            return IssueGeste.Refuser(nom switch
            {
                Valider => "Aucune décision cochée : rien n'est validé.",
                Generer => "Aucune décision cochée : rien n'est généré.",
                _ => "Aucune décision cochée : rien n'est enregistré.",
            });

        // 3. Les dates saisies : un format faux se refuse avant tout.
        var champs = new List<ChampEnErreur>();
        var dateDelibere = DateSaisie(geste, ChampDelibere, champs);
        var datePrononce = DateSaisie(geste, ChampPrononce, champs);
        if (champs.Count > 0) return IssueGeste.Refuser([.. champs]);
        const string RienASaisir = "Saisissez la date de délibéré ou de prononcé à enregistrer.";
        if (nom == Enregistrer && dateDelibere is null && datePrononce is null)
            return IssueGeste.Refuser(RienASaisir, [new ChampEnErreur(ChampDelibere, RienASaisir), new ChampEnErreur(ChampPrononce, RienASaisir)]);

        // Le modele saisi (la colonne de la grille) : un modele de document de la base du greffe, actif -- en rouge sinon.
        var modeleSaisi = geste.Demande.Valeurs.GetValueOrDefault(ChampModele)?.Trim() ?? "";
        if (nom == Generer && modeleSaisi.Length > 0 && !await ModeleActifAsync(geste, modeleSaisi, ct))
            return IssueGeste.Refuser([new ChampEnErreur(ChampModele, $"« {modeleSaisi} » n'est pas un modèle de document actif de la base du greffe.")]);

        var decisions = new List<Decision>();
        var documents = new Dictionary<int, DocumentReda>();
        var lignes = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            var d = await DecisionAsync(geste, id, ct);
            if (d is null) return IssueGeste.Refuser($"Décision introuvable parmi celles à rédiger de l'audience ({id}).");
            // Une decision a l'etat 0 se valide AVEC sa generation (CanCheckValidation, :873-875) : RIG v2 attend le document du moteur, la
            // V3 reprend celui qu'il a produit (le chemin « document existant » de DocumentREDA.GenererDocument, DocumentREDA.cs:490-496).
            var document = nom == Enregistrer || d.Etat != "0" ? null : documents[d.Id] = await DocumentAsync(geste, d.Id, ct);
            if (nom == Valider && d.Etat == "0" && document!.Etat != EtatDocument.Produit)
                lignes.Add(IssueGeste.Ligne(id, PasProduit(d, document)));
            else if (nom == Generer && d.Etat != "0")
                lignes.Add(IssueGeste.Ligne(id, $"La décision du rôle {d.Role} est déjà générée : une décision déjà générée ne se régénère pas."));
            else if (nom == Generer && document!.Etat is EtatDocument.EnCours or EtatDocument.Erreur)
                lignes.Add(IssueGeste.Ligne(id, PasProduit(d, document)));
            else if (nom == Valider && d.Etat == "3") lignes.Add(IssueGeste.Ligne(id, $"La décision du rôle {d.Role} a déjà sa minute validée ({d.Minute})."));
            else if (await VerrouDemandeV2.MotifAsync(geste.Base, geste.Transaction, "Instance", VerrouDemandeV2.SequenceurInstance,
                         d.IdInstance.ToString(CultureInfo.InvariantCulture), ct) is { } verrou)
                lignes.Add(IssueGeste.Ligne(id, verrou));
            decisions.Add(d);
        }
        if (lignes.Count > 0) return IssueGeste.Refuser(lignes.Count == 1 ? lignes[0].Message : string.Join(" ", lignes.Select(l => l.Message)), lignes);

        // 1. Les appels des dates saisies, instance par instance (FormAppelAffaire : les appels de l'instance).
        var appels = new Dictionary<int, (int? Delibere, int? Prononce, DateTime? DatePrononce)>();
        foreach (var d in decisions)
        {
            var delibere = d.Delibere;
            var prononce = d.Prononce;
            var jourPrononce = d.DatePrononce;
            if (dateDelibere is { } jd)
            {
                var (appel, erreur) = await AppelAsync(geste, d, jd, ct);
                if (erreur is not null) champs.Add(new ChampEnErreur(ChampDelibere, erreur));
                else delibere = appel;
            }
            if (datePrononce is { } jp)
            {
                var (appel, erreur) = await AppelAsync(geste, d, jp, ct);
                if (erreur is not null) champs.Add(new ChampEnErreur(ChampPrononce, erreur));
                else (prononce, jourPrononce) = (appel, jp);
            }
            appels[d.Id] = (delibere, prononce, jourPrononce);
        }
        if (champs.Count > 0) return IssueGeste.Refuser([.. champs.DistinctBy(c => c.Champ + c.Message)]);
        // Rien a enregistrer : RIG v2 ne marque la ligne « ToSave » que si l'appel choisi change (:601, :630).
        if (nom == Enregistrer && decisions.All(d => appels[d.Id].Delibere == d.Delibere && appels[d.Id].Prononce == d.Prononce))
            return IssueGeste.Refuser(decisions.Count > 1 ? "Ces décisions ont déjà ce délibéré et ce prononcé : rien n'est enregistré."
                                                          : $"La décision du rôle {decisions[0].Role} a déjà ce délibéré et ce prononcé : rien n'est enregistré.");

        // La generation (PROC_REDA_MASSE.cs:241-256) : le delibere et le prononce, puis le modele -- les listes de RIG v2 (:345-351), chaque
        // decision en defaut en rouge sur sa ligne. Le modele : celui du document deja produit, sinon le parametre, sinon celui du type.
        var modeles = decisions.ToDictionary(d => d.Id, d => d.Modele.Length > 0 ? d.Modele : modeleSaisi.Length > 0 ? modeleSaisi : d.ModeleType);
        if (nom == Generer)
        {
            var sansAppel = decisions.Where(d => appels[d.Id].Delibere is null || appels[d.Id].Prononce is null).ToList();
            if (sansAppel.Count > 0) return Lignes("absence de délibéré et/ou de prononcé: ", sansAppel);
            var sansModele = decisions.Where(d => modeles[d.Id].Length == 0).ToList();
            if (sansModele.Count > 0) return Lignes("modèle de document non spécifié: ", sansModele);
        }

        if (nom == Valider)
        {
            // 4. VerifierSaisie : la liste des roles en defaut, comme RIG v2 (qui passe a la ligne avant elle : le message d'un geste tient
            // sur une ligne) ; chaque decision en defaut en rouge sur sa ligne.
            var sansModele = decisions.Where(d => d.Modele.Length == 0).ToList();
            if (sansModele.Count > 0)
                return Lignes("Veuillez saisir un Modèle de Document pour la(les) décision(s) suivante(s): ", sansModele);
            var sansAppel = decisions.Where(d => appels[d.Id].Delibere is null || appels[d.Id].DatePrononce is null).ToList();
            if (sansAppel.Count > 0)
                return Lignes("Veuillez saisir un appel affaire de délibéré et/ou de prononcé pour la(les) décision(s) suivante(s): ", sansAppel);
            // 5. _AttribuerNumeroMinute.
            foreach (var d in decisions)
            {
                if (d.Serie.Length == 0)
                    return IssueGeste.Refuser($"Rôle {d.Role} : Le type de numérotation métier n'a pu être déterminé", [IssueGeste.Ligne(Id(d), $"Rôle {d.Role} : Le type de numérotation métier n'a pu être déterminé")]);
                if (d.Minute.Length > 0 && d.Date is null)
                {
                    var motif = $"La décision du rôle {d.Role} porte la minute {d.Minute} sans date de décision : son année est inconnue, la minute ne peut pas être libérée.";
                    return IssueGeste.Refuser(motif, [IssueGeste.Ligne(Id(d), motif)]);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------- les ecritures
        var traces = new List<TraceGeste>();
        var minutes = new List<string>();
        var liberees = new List<string>();
        var avertissements = new List<string>();
        var evenements = 0;
        int? idMere = null;
        // Une demande par INSTANCE (DemandesRedaMasse.Any(dem => dem.Instance.ID == ...), PROC_REDA_MASSE.cs:73-82) : deux decisions de la
        // meme instance partagent la sienne.
        var demandesInstance = new Dictionary<int, string>();
        async Task<(string Numero, IssueGeste? Refus)> DemandeAsync(Decision d)
        {
            if (idMere is null)
            {
                var (mere, _, refusMere) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus, "REDA en masse", ct);
                if (refusMere is not null) return ("", IssueGeste.Refuser(refusMere));
                idMere = mere;
            }
            if (!demandesInstance.TryGetValue(d.IdInstance, out var numero))
            {
                var (idDemande, numeroCree, refusDemande) = await DemandeInstanceAsync(geste, d, supprimee: false, ct);
                if (refusDemande is not null) return ("", IssueGeste.Refuser(refusDemande));
                await EditionsV2.LierAsync(geste, idDemande, idMere, [], ct);
                demandesInstance[d.IdInstance] = numero = numeroCree!;
            }
            return (numero, null);
        }
        var demandees = new List<string>();
        var reprises = new List<string>();
        foreach (var d in decisions)
        {
            var (delibere, prononce, jourPrononce) = appels[d.Id];
            // 1. Le delibere et le prononce, s'ils changent (:216-223).
            var appelsChanges = delibere != d.Delibere || prononce != d.Prononce;
            if (appelsChanges)
                await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ID_APPAF_DELIBERER = @del, DCJDC_ID_APPAF_PRONONCER = @pro WHERE DCJDC_ID_DCJDC = @id", ct,
                    new SqlParameter("@del", (object?)delibere ?? DBNull.Value), new SqlParameter("@pro", (object?)prononce ?? DBNull.Value), new SqlParameter("@id", d.Id));
            if (nom == Enregistrer)
            {
                // Une decision dont les appels ne changent pas n'est pas sauvee (la ligne n'est pas « ToSave », :601, :630) : ni trace.
                if (appelsChanges)
                    traces.Add(new TraceGeste("affaire", $"le délibéré et le prononcé de la décision du rôle {d.Role}", Id(d), "a modifie",
                        new { Delibere = d.Delibere, Prononce = d.Prononce }, new { Delibere = delibere, Prononce = prononce }));
                continue;
            }

            if (nom == Generer)
            {
                var document = documents[d.Id];
                if (document.Etat == EtatDocument.Produit)
                {
                    // Le document que le moteur a deja produit : « continuer avec ce document existant » (DocumentREDA.GenererDocument, :490-496) --
                    // UpdateEtats(Brouillon) : redaction 1, diffusion 1 (non diffusable), stabilite 1 (modifiable sans restriction), puis la
                    // centralisation de l'instance (:435-437, :463-464).
                    await geste.EcrireAsync("""
                        UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ETAT_REDACTION = '1', DCJDC_ETAT_DIFFUSION = '1', DCJDC_ETAT_STABILITE = '1'
                        WHERE DCJDC_ID_DCJDC = @id
                        """, ct, new SqlParameter("@id", d.Id));
                    await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_TOP_EXPERIAN = 0, INSTN_DATE_MAJ_INFOG = @m WHERE INSTN_ID_INSTN = @i", ct,
                        new SqlParameter("@m", geste.Maintenant), new SqlParameter("@i", d.IdInstance));
                    reprises.Add(d.Role);
                    traces.Add(new TraceGeste("affaire", $"la rédaction de la décision du rôle {d.Role}", Id(d), "a modifie",
                        new { EtatRedaction = d.Etat }, new { EtatRedaction = "1", DocumentDossier = document.Id }));
                }
                else
                {
                    // REDAGenererDoc.CreateDocument (:210-233) : un DOCUMENT_DOSSIER vide, puis le message « REDA » de la fonction CreateDocument.
                    // RIG v2 l'attend (.Wait()) puis pose signataires et brouillon ; la V3 rend la main, et reprend le document produit au
                    // geste suivant (ci-dessus, ou « Valider au greffe »).
                    var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DOCUMENT_DOSSIER", ct);
                    var idDocument = await geste.InsererAsync("v2.DOCUMENT_DOSSIER", "DCMDS_ID_DCMDS",
                        DefautsDocument.Where(v => colonnes.Contains(v.Colonne)).ToDictionary(v => v.Colonne, v => (object?)v.Valeur), ct);
                    var grosse = await DateGrosseAsync(geste, jourPrononce!.Value, ct);
                    var (idMessage, refusMessage) = await MessagesBatchV2.EnfilerRedaAsync(geste,
                    [
                        ("Fonction", "CreateDocument"), ("idDecision", Id(d)), ("idDocumentDossier", idDocument.ToString(CultureInfo.InvariantCulture)),
                        ("GuidDocument", Guid.NewGuid().ToString().ToUpperInvariant()),
                        ("DateDelivranceGrosse", grosse.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)), ("CodeModeleDocument", modeles[d.Id]),
                    ], ct);
                    if (refusMessage is not null) return IssueGeste.Refuser(refusMessage);
                    demandees.Add($"{d.Role} (document n° {idDocument}, modèle {modeles[d.Id]})");
                    traces.Add(new TraceGeste("affaire", $"le document de la décision du rôle {d.Role}", Id(d), "a cree", null,
                        new { DocumentDossier = idDocument, Modele = modeles[d.Id], MessageReda = idMessage }));
                }
                var (_, refusDemandeGeneration) = await DemandeAsync(d);
                if (refusDemandeGeneration is not null) return refusDemandeGeneration;
                continue;
            }

            // 2a. La minute deja attribuee est liberee (_RestituerMinutes).
            if (d.Minute.Length > 0)
            {
                if (d.CodeEve.Length > 0 && await EvenementAsync(geste, d.IdInstance, d.CodeEve, d.Date!.Value, ct) is { } ancien)
                {
                    if (ancien.AvecDepot)
                        avertissements.Add($"Attention, l’événement de procédure \"{ancien.Libelle}\" ne sera pas supprimé car il a un dépôt lié.");
                    else
                        await geste.EcrireAsync("DELETE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @e", ct, new SqlParameter("@e", ancien.Id));
                }
                var rendu = await geste.RestituerNumeroAsync(new DemandeRestitution(d.Serie, d.Minute, "Annulation REDA", d.Date!.Value.Year), ct);
                if (rendu.Code < 0)
                    return IssueGeste.Refuser($"La procédure stockée RESTITUER_NUMERO a renvoyé le code d'erreur {rendu.Code}. Le numéro de minute {d.Minute}n'a pas été restitué");
                await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_NUM_REPERTOIRE = NULL, DCJDC_DATE = NULL WHERE DCJDC_ID_DCJDC = @id", ct,
                    new SqlParameter("@id", d.Id));
                liberees.Add(d.Minute);
            }

            // 2b. La date de l'audience du prononce, la minute de sa serie, du quantieme de ce jour.
            var date = jourPrononce!.Value.Date;
            var numero = await geste.AttribuerNumeroAsync(new DemandeNumero(d.Serie, date.Year, date.DayOfYear), ct);
            if (numero.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(numero.Numero))
                return IssueGeste.Refuser($"Numéro de minute {d.Serie} du rôle {d.Role} : {numero.Message ?? "aucun numéro donné"} (code {numero.Code}).");
            // 3. UpdateEtats(ReviseARendre) et Instance.UpdateCentralisation.
            await geste.EcrireAsync("""
                UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_DATE = @date, DCJDC_DATE_PREVUE = @date, DCJDC_NUM_REPERTOIRE = @minute,
                    DCJDC_ETAT_REDACTION = '3', DCJDC_ETAT_DIFFUSION = '1', DCJDC_ETAT_STABILITE = '2'
                WHERE DCJDC_ID_DCJDC = @id
                """, ct, new SqlParameter("@date", date), new SqlParameter("@minute", numero.Numero), new SqlParameter("@id", d.Id));
            await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_TOP_EXPERIAN = 0, INSTN_DATE_MAJ_INFOG = @m WHERE INSTN_ID_INSTN = @i", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@i", d.IdInstance));
            minutes.Add(numero.Numero);

            // 2c. L'evenement de procedure du type de decision, a la date de la decision.
            string? evenement = null;
            if (d.CodeEve.Length > 0 && await CodeEveAsync(geste, d.CodeEve, ct) is { } code)
            {
                if (code.AvecDepot)
                    avertissements.Add($"Attention, l’événement de procédure \"{code.Libelle}\" ne sera pas créé car en REDA on ne gère pas les EP avec un dépôt.");
                else
                {
                    var ecrit = await EvenementsProcedureV2.SurvenuAsync(geste, d.IdInstance, d.CodeEve, date, avecFutur: false, ct);
                    await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_TEXTE = @t WHERE EVNPR_ID_EVNPR = @e", ct,
                        new SqlParameter("@t", $"Le {FormeLigne.Date(date)}, {code.Type}"), new SqlParameter("@e", ecrit.IdSurvenu));
                    evenement = d.CodeEve;
                    evenements++;
                }
            }

            // 4. La demande de l'instance, validee, fille de la demande du processus.
            var (numeroDemande, refusDemande) = await DemandeAsync(d);
            if (refusDemande is not null) return refusDemande;

            traces.Add(new TraceGeste("affaire", $"la rédaction de la décision du rôle {d.Role}", Id(d), "a modifie",
                new { EtatRedaction = d.Etat, Minute = d.Minute, Date = d.Date is { } avant ? FormeLigne.Date(avant) : "", Delibere = d.Delibere, Prononce = d.Prononce },
                new
                {
                    EtatRedaction = "3", Minute = numero.Numero, Date = FormeLigne.Date(date), Delibere = delibere, Prononce = prononce,
                    MinuteLiberee = d.Minute, Evenement = evenement ?? "", Demande = numeroDemande,
                }));
        }

        var nombre = decisions.Count;
        if (nom == Generer)
        {
            var textes = new List<string>();
            if (demandees.Count > 0)
                textes.Add((demandees.Count > 1 ? $"Génération demandée au moteur de rédaction de RIG v2 pour {demandees.Count} décisions : {string.Join(", ", demandees)}."
                                                : $"Génération demandée au moteur de rédaction de RIG v2 pour la décision du rôle {demandees[0]}.")
                           + " Message « REDA » en file pour REDA_GenererDoc, qui compose le document Word et le range en GED ;"
                           + " la décision passe en brouillon quand elle est reprise après sa génération (« Générer la décision » ou « Valider au greffe »).");
            if (reprises.Count > 0)
                textes.Add((reprises.Count > 1 ? $"Documents déjà produits par RIG v2 repris : décisions des rôles {string.Join(", ", reprises)} en brouillon."
                                               : $"Document déjà produit par RIG v2 repris : décision du rôle {reprises[0]} en brouillon."));
            textes.Add("Demande « REDA en masse » validée.");
            return IssueGeste.Ecrit(string.Join(" ", textes), [.. decisions.Select(Id)], [.. traces]);
        }
        if (nom == Enregistrer)
        {
            var changees = decisions.Where(d => appels[d.Id].Delibere != d.Delibere || appels[d.Id].Prononce != d.Prononce).ToList();
            // Les demandes (_CloturerDemande, PROC_REDA_MASSE.cs:144-153) : une instance chargee sans generation, validation ni impression
            // (HasTraitement faux, :326-331 : seul l'enregistrement des appels, :221-227) voit sa demande cloturee SUPPRIMEE (« X »,
            // Demande.EtatSupprimee, Demande.cs:47 ; Cloturer : etat, plus en cours, sans mere ni tables liees, :738-748) ; la demande du
            // processus, « REDA en masse », est validee comme apres une validation.
            var (_, _, refusMere) = await EditionsV2.DemandeProcessusValideeAsync(geste, CodeProcessus, "REDA en masse", ct);
            if (refusMere is not null) return IssueGeste.Refuser(refusMere);
            var instances = decisions.DistinctBy(d => d.IdInstance).ToList();
            foreach (var d in instances)
            {
                var (_, _, refusDemande) = await DemandeInstanceAsync(geste, d, supprimee: true, ct);
                if (refusDemande is not null) return IssueGeste.Refuser(refusDemande);
            }
            return IssueGeste.Ecrit((changees.Count > 1 ? $"Délibéré et prononcé enregistrés pour {changees.Count} décisions."
                                                        : $"Délibéré et prononcé enregistrés pour la décision du rôle {changees[0].Role}.")
                + " Demande « REDA en masse » validée ; " + (instances.Count > 1 ? $"les demandes des {instances.Count} instances sont supprimées"
                                                                                 : "la demande de l'instance est supprimée")
                + " : rien n'y est généré, validé ni imprimé.",
                [.. changees.Select(Id)], [.. traces]);
        }
        var message = (nombre > 1 ? $"{nombre} minutes validées au greffe ({string.Join(", ", minutes)})" : $"Minute {minutes[0]} validée au greffe")
            + " : révisé à rendre."
            + (liberees.Count == 0 ? "" : liberees.Count == 1 ? $" Minute {liberees[0]} libérée." : $" Minutes {string.Join(", ", liberees)} libérées.")
            + (evenements == 0 ? "" : evenements == 1 ? " 1 événement de procédure." : $" {evenements} événements de procédure.")
            + (avertissements.Count == 0 ? "" : " " + string.Join(" ", avertissements.Distinct()))
            + " Courriel de minute simulé, rien n'est envoyé (REDA_MAIL_NUM_MINUTE_TO)."
            + " L'impression de la minute n'est pas produite par la V3 (moteur REDA de RIG v2).";
        return IssueGeste.Ecrit(message, [.. decisions.Select(Id)], [.. traces]);
    }

    private static string Id(Decision d) => d.Id.ToString(CultureInfo.InvariantCulture);

    /// <summary>La demande de l'instance de <paramref name="d"/> (Instance.CreateAndLockDemande(false, « REDA_MASSE »), PROC_REDA_MASSE.cs:
    /// 77 -> Demande.CreateDemande(idAffaire, nom, indicatif, processus) : nom courant, role, sequenceur 2J, sans « les numéros »),
    /// cloturee validee, ou SUPPRIMEE (« X », sans date de validation : Cloturer ne la pose pas).</summary>
    private static async Task<(int Id, string? Numero, string? Refus)> DemandeInstanceAsync(GesteEnCours geste, Decision d, bool supprimee, CancellationToken ct)
    {
        var (id, numero, refus) = await EditionsV2.DemandeValideeAsync(geste, CodeProcessus,
            new EditionsV2.ObjetDemande(d.IdAffaire, d.Nom, d.Role, "", VerrouDemandeV2.SequenceurInstance, d.IdInstance.ToString(CultureInfo.InvariantCulture)), ct);
        if (refus is not null) return (0, null, refus);
        await geste.EcrireAsync(supprimee
            ? "UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = NULL, DMND_ETAT_DEMANDE = 'X', DMND_DATE_VALIDATION = NULL WHERE DMND_ID_DMND = @d"
            : "UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = NULL WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@d", id));
        return (id, numero, null);
    }

    /// <summary>Le refus de VerifierSaisie : le message de RIG v2 suivi des roles, et chaque decision en defaut en rouge sur sa ligne.</summary>
    private static IssueGeste Lignes(string message, List<Decision> fautives)
        => IssueGeste.Refuser(message + string.Join(", ", fautives.Select(d => d.Role)), [.. fautives.Select(d => IssueGeste.Ligne(Id(d), message + d.Role))]);

    /// <summary>La date saisie du parametre <paramref name="champ"/> ; null s'il est vide ; un format faux s'ajoute a <paramref name="champs"/>.</summary>
    private static DateTime? DateSaisie(GesteEnCours geste, string champ, List<ChampEnErreur> champs)
    {
        var saisie = geste.Demande.Valeurs.GetValueOrDefault(champ)?.Trim() ?? "";
        if (saisie.Length == 0) return null;
        if (AudiencesV2.Date(saisie) is { } d) return d;
        champs.Add(new ChampEnErreur(champ, $"« {saisie} » n'est pas une date (jj/mm/aaaa)."));
        return null;
    }

    /// <summary>La decision <paramref name="id"/> parmi celles a rediger (etat 0 a 3, type renseigne) ; null sinon.</summary>
    private static async Task<Decision?> DecisionAsync(GesteEnCours geste, string id, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return null;
        // Le modele par defaut du type, s'il est actif (OPE_LISTE_DJ_REDA_MASSE.cs:438-445) ; une base sans ces colonnes (un banc) n'en a pas.
        var modeleType = (await EditionsV2.ColonnesAsync(geste, "v2.TYPE_DECISION", ct)).Contains("R_TYPEDECISI_CODE_MODELE_DOC")
                         && (await EditionsV2.ColonnesAsync(geste, "v2.MODELE_DOCUMENT", ct)).Contains("MDDCM_ACTIF")
            ? "(SELECT m.MDDCM_CODE_MODELE_DOCUMENT FROM v2.MODELE_DOCUMENT AS m WHERE m.MDDCM_CODE_MODELE_DOCUMENT = td.R_TYPEDECISI_CODE_MODELE_DOC AND m.MDDCM_ACTIF = 1)"
            : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT d.DCJDC_ID_DCJDC, d.DCJDC_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, i.INSTN_ID_AFFRE, d.DCJDC_ETAT_REDACTION,
                   d.DCJDC_NUM_REPERTOIRE, d.DCJDC_DATE, td.R_TYPEDECISI_NUM_REPERTOIRE, td.R_TYPEDECISI_CODE_EVE_PRO, doc.DCMDS_CODE_MODELE_DOCUMENT,
                   d.DCJDC_ID_APPAF_DELIBERER, d.DCJDC_ID_APPAF_PRONONCER, apr.AUDNC_DATE AS Prononce, {modeleType} AS ModeleType
            FROM v2.DECISION_JUDICIAIRE AS d
            JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.DCJDC_ID_INSTN
            LEFT JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = d.DCJDC_TYPE_DECISION
            LEFT JOIN v2.APPEL_AFFAIRE AS app ON app.APPAF_ID_APPAF = d.DCJDC_ID_APPAF_PRONONCER
            LEFT JOIN v2.AUDIENCE_CABINET AS apr ON apr.AUDNC_ID_ADNC = app.APPAF_ID_ADNC
            OUTER APPLY (SELECT TOP (1) x.DCMDS_CODE_MODELE_DOCUMENT FROM v2.DOCUMENT_DOSSIER AS x
                         WHERE x.DCMDS_VALEUR_ID_METIER = d.DCJDC_ID_DCJDC AND x.DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' ORDER BY x.DCMDS_ID_DCMDS DESC) AS doc
            WHERE d.DCJDC_ID_DCJDC = @id AND d.DCJDC_ETAT_REDACTION IN ('0', '1', '2', '3') AND d.DCJDC_TYPE_DECISION IS NOT NULL
            """, ct, new SqlParameter("@id", n));
        if (!await r.ReadAsync(ct)) return null;
        int? Entier(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
        return new Decision(n, Convert.ToInt32(r["DCJDC_ID_INSTN"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "INSTN_NUM_ROLE"),
            FormeLigne.Texte(r, "INSTN_NOM_COURANT"), Entier("INSTN_ID_AFFRE"), FormeLigne.Texte(r, "DCJDC_ETAT_REDACTION"),
            FormeLigne.Texte(r, "DCJDC_NUM_REPERTOIRE"), FormeLigne.DateDe(r, "DCJDC_DATE"), FormeLigne.Texte(r, "R_TYPEDECISI_NUM_REPERTOIRE"),
            FormeLigne.Texte(r, "DCMDS_CODE_MODELE_DOCUMENT"), Entier("DCJDC_ID_APPAF_DELIBERER"), Entier("DCJDC_ID_APPAF_PRONONCER"),
            FormeLigne.DateDe(r, "Prononce"), FormeLigne.Texte(r, "R_TYPEDECISI_CODE_EVE_PRO"), FormeLigne.Texte(r, "ModeleType").Trim());
    }

    /// <summary>Un modele de document actif de la base du greffe (la liste ULT_COMBO_MODELE_DOCUMENT, MODELE_DOCUMENT).</summary>
    private static async Task<bool> ModeleActifAsync(GesteEnCours geste, string code, CancellationToken ct)
        => (await EditionsV2.ColonnesAsync(geste, "v2.MODELE_DOCUMENT", ct)).Contains("MDDCM_ACTIF")
           && await RelancesRsurv.Scalaire(geste, "SELECT 1 FROM v2.MODELE_DOCUMENT WHERE MDDCM_CODE_MODELE_DOCUMENT = @c AND MDDCM_ACTIF = 1", ct,
                                           new SqlParameter("@c", code)) is not (null or DBNull);

    /// <summary>DocumentREDA.DateDelivranceGrosseDefaut (DocumentREDA.cs:247-262) : la date du prononce, ou le jour quand le parametre
    /// REDA_DELIVRANCE_GROSSE_DATE_DU_JOUR est actif et que le prononce est passe.</summary>
    private static async Task<DateTime> DateGrosseAsync(GesteEnCours geste, DateTime prononce, CancellationToken ct)
        => await CreationPcV2.ParametreAsync(geste, "REDA_DELIVRANCE_GROSSE_DATE_DU_JOUR", ct) is { Length: > 0 } p && p != "0" && geste.Maintenant >= prononce
            ? geste.Maintenant.Date : prononce.Date;

    /// <summary>
    /// Le document REDA de la decision <paramref name="idDecision"/> : celui de son entite (DocumentDossier.GetDocumentDossier(« REDA_DECI_JUD »,
    /// id), DocumentDossier.cs:51-62), sinon celui qu'un message « REDA » CreateDocument de la V3 a demande pour elle (son idDocumentDossier :
    /// le moteur ne pose l'entite qu'en le produisant). Son etat : en erreur (la derniere erreur active, GetLastErreurActive), produit (ses deux
    /// documents, REDAGenererDoc.cs:236-238), sinon en cours.
    /// </summary>
    private static async Task<DocumentReda> DocumentAsync(GesteEnCours geste, int idDecision, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DOCUMENT_DOSSIER", ct);
        int? id = null;
        if (colonnes.Contains("DCMDS_CODE_ENTITE"))
            id = await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) DCMDS_ID_DCMDS FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_CODE_ENTITE = @e AND DCMDS_VALEUR_ID_METIER = @d ORDER BY DCMDS_ID_DCMDS DESC
                """, ct, new SqlParameter("@e", EntiteReda), new SqlParameter("@d", idDecision)) is int trouve ? trouve : null;
        if (id is null && (await EditionsV2.ColonnesAsync(geste, "rec.FileMessageBatch", ct)).Contains("Parametres")
            && await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) Parametres FROM rec.FileMessageBatch
                WHERE Libelle = 'REDA' AND Programme = @p AND Parametres LIKE @motif ORDER BY Id DESC
                """, ct, new SqlParameter("@p", MessagesBatchV2.ProgrammeReda),
                new SqlParameter("@motif", $"\"Fonction=CreateDocument;%;idDecision={idDecision.ToString(CultureInfo.InvariantCulture)};%")) is string parametres
            && System.Text.RegularExpressions.Regex.Match(parametres, @";idDocumentDossier=(\d+);") is { Success: true } m)
            id = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        if (id is null) return new(null, EtatDocument.Aucun, null);

        if ((await EditionsV2.ColonnesAsync(geste, "v2.DOCUMENT_DOSSIER_ERREUR", ct)).Contains("DCDERR_DERNIERE_ERREUR_ACTIVE"))
        {
            await using var e = await geste.LireAsync("""
                SELECT TOP (1) DCDERR_DATE_ERREUR, DCDERR_CLASSE, DCDERR_FONCTION, DCDERR_MACRO, DCDERR_ERREUR FROM v2.DOCUMENT_DOSSIER_ERREUR
                WHERE DCDERR_ID_DCMDS = @id AND DCDERR_DERNIERE_ERREUR_ACTIVE = 1 ORDER BY DCDERR_ID_DCDERR DESC
                """, ct, new SqlParameter("@id", id.Value));
            if (await e.ReadAsync(ct))
                return new(id, EtatDocument.Erreur, $"Date : {Convert.ToDateTime(e["DCDERR_DATE_ERREUR"], CultureInfo.InvariantCulture).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}, Classe : {FormeLigne.Texte(e, "DCDERR_CLASSE")}, Fonction : "
                    + $"{FormeLigne.Texte(e, "DCDERR_FONCTION")}, Macro : {FormeLigne.Texte(e, "DCDERR_MACRO")}, Description : {FormeLigne.Texte(e, "DCDERR_ERREUR")}");
        }
        var produit = colonnes.Contains("DCMDS_NUM_DOCUMENT_0") && colonnes.Contains("DCMDS_NUM_DOCUMENT_1")
            && await RelancesRsurv.Scalaire(geste, """
                SELECT 1 FROM v2.DOCUMENT_DOSSIER WHERE DCMDS_ID_DCMDS = @id AND DCMDS_NUM_DOCUMENT_0 IS NOT NULL AND DCMDS_NUM_DOCUMENT_1 IS NOT NULL
                """, ct, new SqlParameter("@id", id.Value)) is not (null or DBNull);
        return new(id, produit ? EtatDocument.Produit : EtatDocument.EnCours, null);
    }

    /// <summary>Pourquoi la decision ne se valide ou ne se genere pas encore : son document REDA manque, se genere, ou est en erreur.</summary>
    private static string PasProduit(Decision d, DocumentReda document) => document.Etat switch
    {
        EtatDocument.EnCours => $"Le document de la décision du rôle {d.Role} est en cours de génération par RIG v2 (document n° {document.Id}) : il est repris une fois produit.",
        EtatDocument.Erreur => $"Le document de la décision du rôle {d.Role} est en erreur dans RIG v2 (document n° {document.Id}) : {document.Erreur}.",
        _ => $"La décision du rôle {d.Role} n'est pas encore générée : « {Generer} » d'abord.",
    };

    /// <summary>L'appel de l'instance de <paramref name="d"/> a une audience du <paramref name="jour"/> (FormAppelAffaire n'offre que les
    /// appels de l'instance) ; sinon le message du champ en rouge.</summary>
    private static async Task<(int? Appel, string? Erreur)> AppelAsync(GesteEnCours geste, Decision d, DateTime jour, CancellationToken ct)
    {
        var trouves = new List<int>();
        await using (var r = await geste.LireAsync("""
            SELECT ap.APPAF_ID_APPAF FROM v2.APPEL_AFFAIRE AS ap JOIN v2.AUDIENCE_CABINET AS a ON a.AUDNC_ID_ADNC = ap.APPAF_ID_ADNC
            WHERE ap.APPAF_ID_INSTN = @i AND CONVERT(date, a.AUDNC_DATE) = @jour ORDER BY ap.APPAF_ID_APPAF
            """, ct, new SqlParameter("@i", d.IdInstance), new SqlParameter("@jour", jour)))
            while (await r.ReadAsync(ct)) trouves.Add(Convert.ToInt32(r[0], CultureInfo.InvariantCulture));
        return trouves.Count switch
        {
            1 => (trouves[0], null),
            0 => (null, $"Le rôle {d.Role} n'est appelé à aucune audience du {FormeLigne.Date(jour)}."),
            _ => (null, $"Le rôle {d.Role} est appelé {trouves.Count} fois à l'audience du {FormeLigne.Date(jour)} : choisir l'appel dans RIG v2."),
        };
    }

    /// <summary>Un code d'evenement de procedure : son libelle (« synonyme : libellé »), son type d'evenement, et s'il est « avec dépôt ».</summary>
    private sealed record CodeEve(string Libelle, string Type, bool AvecDepot);

    private static async Task<CodeEve?> CodeEveAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        // Une base sans ces colonnes (un banc) les lit vides.
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVE_PRO", ct);
        string Colonne(string c) => colonnes.Contains(c) ? c : "NULL";
        await using var r = await geste.LireAsync($"""
            SELECT {Colonne("R_CODEEVEPRO_SYNONYME")} AS Synonyme, {Colonne("R_CODEEVEPRO_LIBELLE_ECRAN")} AS Libelle,
                   {Colonne("R_CODEEVEPRO_TYPE_EVE_PRO")} AS TypeEve, CONVERT(bit, ISNULL({Colonne("R_CODEEVEPRO_AVEC_DEPOT")}, 0)) AS AvecDepot
            FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        return new CodeEve($"{FormeLigne.Texte(r, "Synonyme")} : {FormeLigne.Texte(r, "Libelle")}", FormeLigne.Texte(r, "TypeEve"), r["AvecDepot"] is true);
    }

    /// <summary>L'evenement de procedure du code de la decision a sa date (_RestituerMinutes, :1628-1635 : « top 1 », sans ordre) ;
    /// null s'il n'y en a pas.</summary>
    private static async Task<(int Id, string Libelle, bool AvecDepot)?> EvenementAsync(GesteEnCours geste, int idInstance, string code, DateTime date,
                                                                                    CancellationToken ct)
    {
        int? id = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c AND EVNPR_DATE = @d
            ORDER BY EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@i", idInstance), new SqlParameter("@c", code), new SqlParameter("@d", date)))
            if (await r.ReadAsync(ct)) id = Convert.ToInt32(r[0], CultureInfo.InvariantCulture);
        if (id is null) return null;
        var c = await CodeEveAsync(geste, code, ct);
        return (id.Value, c?.Libelle ?? code, c?.AvecDepot == true);
    }
}
