using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;
using Etapes = RigV3.Serveur.Socle.EcransGeneres.EtapesInstanceV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Nouvelle ordonnance présidentielle » (PROC_OPE, lot 2 du plan-9ec7f16d, 22/12/2026) : ENREGISTRER une requête au président COMME RIG v2
/// la valide -- l'instance numérotée et son dossier judiciaire, ses parties, la décision préparée et son ordonnance, ses événements et leurs
/// codes-barres, sa facture, sa demande OPE validée -- et TRAITER une requête reçue du Tribunal digital (OPE_TRIDIG). La liste :
/// LecteurOrdonnancesPresident.cs. Le commun : CreationV2, EtapesInstanceV2 (parties, décision), EcrivainInjonctionsDePayer (événements,
/// lien RCS, Tribunal digital), FacturationV2.
///
/// CE QUE FAIT DÉJÀ LA V3 AILLEURS, et que cet écran ne refait pas (RIG_DEV, 4 454 demandes OPE validées depuis 2025, lu le 22/12/2026) :
/// 3 905 viennent des injonctions en masse (POP5 et INJRBE, filles d'une ISURV : InjonctionsIsurv.cs), 57 de la caducité des injonctions de
/// payer (IPCADSO : EcrivainSurveillanceIp.cs). Restent les requêtes saisies une à une : OPRAG 198, OPINJFEP 106, OPNMA 33, OPFMA 22, OPAUT 15...
///
/// SOURCE (ancien RIG, D:\RigApplication\Source\RIG\DLL) :
///   - PROC_OPE.DoInitObject (Processus\PROC_OPE\PROC_OPE.cs:212-268) : l'instance enrôlée maintenant ; demandeur obligatoire, défendeur et
///     intervenant facultatifs (Designer :137, :150, :164), la décision préparée obligatoire (:127), le chef de demande masqué (:252) ;
///   - OPE_INSTANCE (EtapeJudiciaire\Rig_Etape_Instance\INSTANCE\Saisie\ETP_INSTANCE\OPE_INSTANCE.cs) : les codes affaire de type RP qui ne sont pas d'une
///     PC (MAJListeCodeAffairePossible : R_CODEAFFAIR_OP_PC = 0), la nature et l'acte proposés par le code affaire ; à la sauvegarde
///     (CallPrepSauve) le dossier judiciaire JRDSJ d'une RP sans PC, le rôle de la série du code affaire et le répertoire JGAFF, à l'année
///     de la saisine ; Instance.Sauve : le texte de l'acte (ConstruireTexteActeSaisine, Instance.cs:3843-3863), le nom courant ;
///   - LES ARTICLES (DoGenererLesArticlesValidee, PROC_OPE.cs:97-176) : aucun pour un code de OPE_LISTE_CODE_AFFAIRE_FACT_MANUELLE ; sinon OPREQDAS et
///     les tarifs du réglage quand le code affaire a un événement RCS au paramétrage d'opération (CODE_EVENEMENT_RCS.
///     R_CODEEVENEM_PARAMETRE_OP_RCS -> PARAMETRAGE_OP_RCS) et que la décision est acceptée, sinon OPREQ, commentés du nom courant ; puis
///     OPREQSUP : demandeurs sans avocat + défendeurs « copie de la décision » sans avocat + copies aux intervenants - 1 + avocats postulants
///     distincts ; préfixes « 16- » et « 18- » selon la saisine (:27-41) ;
///   - LE CLIENT proposé (OPE_FACTU_GESTCOM.cs:640-725) : l'avocat puis la partie n° 1, demanderesse, ou défenderesse pour une saisine
///     d'office (ISO 20) ou une requête du parquet ;
///   - L'ÉDITION DE LA FACTURE (:1530-1533) : absente du tableau et NON imprimée d'office quand l'OPE est validée (RIG_DEV : 328 FACT_3_IMP) ;
///   - LE TRIBUNAL DIGITAL (PROC_OPE.cs:68-74, :270-303) : acceptée, la demande OPE_TRIDIG reçoit l'instance (origine TRIDIG) et passe « V » ; REFUSÉE,
///     RIG_DEV (19 refus sur 19) garde la demande à « O » SANS instance ni rôle, la formalité « R » REFUS_GREFFE et son motif, l'article OPREQREFUS
///     quand l'agent facture (6 sur 13 depuis 2023), l'édition nommée « Refus - <nom de la demande> » (:1578-1586).
///
/// COMPARÉ À RIG_DEV (demande 7021723, D2607700698, OPRAG du 18/03/2026) : parties, décision, événements NOP et OPPIECES avec pièce, éditions
/// « Code barre : NOP », « Code barre : OPPIECES », l'ordonnance non imprimée (le juge signe en démat), la facture ; dossiers 2J, 2V (le premier
/// événement) et 2W (la décision).
///
/// CONTRÔLES, avant toute écriture : les champs obligatoires ; le code affaire (type RP, utilisable en saisie, hors PC) ; VerifierDates
/// (OPE_INSTANCE.cs:1325-1350) ; le défendeur quand le code affaire l'exige (R_CODEAFFAIR_DEFENDEUR_OBLIGATOIRE) ; chaque partie et la décision par
/// les contrôles de leurs étapes ; les événements ; la facture (client, tarifs, encaissement). Chaque refus nomme son champ.
///
/// NON REPRIS (nommé) : la caducité d'une IP sur requête (IPCAD) et le recours sur une ordonnance (nature particulière autre que « 0A ») -- aucune
/// demande OPE de ces cas dans RIG_DEV depuis 2020, l'écran les refuse en le disant ; le courriel « Réception d'un dossier
/// concernant une ordonnance sur requête » (OPE_INSTANCE.EnvoiMail : un envoi hors du greffe, éteint).
/// </summary>
internal sealed partial class EcrivainOrdonnancePresident : IEcrivainEcran
{
    internal const string NomEcran = "Nouvelle ordonnance présidentielle";

    internal const string CodeProcessus = "OPE", CodeTribunalDigital = "OPE_TRIDIG";

    /// <summary>Les étapes et champs du descripteur PROC_OPE (Pont/EcransGeneres/OrdonnancesPresident.cs) propres à l'écran, au mot près.</summary>
    internal const string EtapeIntervenant = "Intervenant", EtapeDecision = "Décision";

    internal const string ChampAutres = "Autres parties", ChampCopie = "Copie de la décision", ChampCopiesSupplementaires = "Copies facturées aux intervenants",
                          ChampCopieExecutoire = "Copie exécutoire au demandeur";

    /// <summary>Le déposant de la pièce numérisée (EVNPR_NOM_DEPOSANT_GED, ou EVNPR_ID_DEPOSANT_GED pour un avocat) : l'agent le nomme (RIG_DEV : 18 pièces d'ordonnance
    /// sur 22 au nom saisi, 2 à l'avocat).</summary>
    internal const string ChampDeposant = "Déposant de la pièce";

    /// <summary>« Pièce numérisée » : la pièce de la requête (OPPIECES) seule, sans celle de la notification (NOP) -- 33 des 138 ordonnances à deux événements depuis 2025 ; RIG v2 la coche événement par événement.</summary>
    internal const string PieceRequeteSeule = "Celle de la requête seulement", EvenementNotification = "NOP";

    internal const string NePasFacturer = "Ne pas facturer";

    /// <summary>Le réglage des codes affaire dont RIG v2 ne propose aucun article (PROC_OPE.cs:76-77).</summary>
    internal const string ReglageFactureManuelle = "OPE_LISTE_CODE_AFFAIRE_FACT_MANUELLE";

    public string Procedure => "PROC_OPE";
    public string Ecran => NomEcran;
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    private sealed record CodeOrdonnance(string Valeur, bool Saisissable, bool SurPc, string? Nature, string? Acte, string? TypeDecision, bool DefendeurExige,
                                         string? EvenementRcs);

    /// <summary>Une partie prête à écrire : sa liste, l'étape dont viennent ses erreurs, sa saisie pour EtapesInstanceV2, son lien RCS, son avocat.</summary>
    private sealed record PartiePrevue(string Liste, string Etape, Dictionary<string, string> Saisie, EcrivainInjonctionsDePayer.LienDefendeur Lien, int? Avocat,
                                       bool Copie)
    {
        public string Civilite => Saisie.GetValueOrDefault(Etapes.ChampCivilite, "");
        public string Designation => Saisie.GetValueOrDefault(Etapes.ChampDesignation, "");
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // Une requête incomplète se réclame ; sa réponse reprend la demande réclamée, l'instance et les parties qu'elle porte (EcrivainOrdonnancePresident.Reclamation.cs).
        if (ReclamationRefusV2.Decision(geste, EtapeReclamation).Length > 0) return await ReclamerAsync(geste, ct);
        Reprise? reprise = null;
        var reception = Date(Saisi(geste, EtapeReclamation, ReclamationRefusV2.ChampDateReception));
        if (Saisi(geste, EtapeReclamation, ChampDemandeReclamee) is { Length: > 0 } numeroReclame)
        {
            if ((reprise = await RepriseAsync(geste, numeroReclame, ct)) is null) return IssueGeste.Refuser(Introuvable(numeroReclame));
            if (reception is null) return IssueGeste.Refuser(IssueGeste.Champ(EtapeReclamation, ReclamationRefusV2.ChampDateReception, "La date de réception de la réponse est obligatoire."));
        }
        string S(string etape, string champ) => Saisi(geste, etape, champ) is { Length: > 0 } v ? v : etape == EtapeInstance ? reprise?.Champs.GetValueOrDefault(champ) ?? "" : "";
        const string EtapeTri = EcrivainInjonctionsDePayer.EtapeTribunalDigital;

        // Le Tribunal digital : la requête reprise et la réponse.
        EcrivainInjonctionsDePayer.Formalite? formalite = null;
        var reponse = S(EtapeTri, EcrivainInjonctionsDePayer.ChampReponse);
        if (S(EtapeInstance, EcrivainInjonctionsDePayer.ChampDemandeTribunalDigital) is { Length: > 0 } numeroTri)
        {
            formalite = await EcrivainInjonctionsDePayer.FormaliteAsync(geste, numeroTri, ct, CodeTribunalDigital);
            if (formalite is null)
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, EcrivainInjonctionsDePayer.ChampDemandeTribunalDigital,
                    $"Aucune requête du tribunal digital en attente ne porte le numéro de demande « {numeroTri} » (demande {CodeTribunalDigital} et sa formalité non traitée)."));
            if (reponse is not ("" or EcrivainInjonctionsDePayer.Accepter or EcrivainInjonctionsDePayer.Refuser))
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeTri, EcrivainInjonctionsDePayer.ChampReponse,
                    $"« {EcrivainInjonctionsDePayer.Accepter} » ou « {EcrivainInjonctionsDePayer.Refuser} » attendu."));
        }
        else if (reponse.Length > 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeTri, EcrivainInjonctionsDePayer.ChampReponse,
                $"La réponse au tribunal digital se donne pour une requête reçue du tribunal digital : saisir « {EtapeInstance} › {EcrivainInjonctionsDePayer.ChampDemandeTribunalDigital} »."));
        var mode = S(FacturationV2.Etape, FacturationV2.ChampModeFacturation);
        if (mode is not ("" or FacturationV2.ModeFacturer or FacturationV2.ModeTarifer or NePasFacturer))
            return IssueGeste.Refuser(IssueGeste.Champ(FacturationV2.Etape, FacturationV2.ChampModeFacturation,
                $"« {FacturationV2.ModeFacturer} », « {FacturationV2.ModeTarifer} » ou « {NePasFacturer} » attendu."));
        if (formalite is not null && reponse == EcrivainInjonctionsDePayer.Refuser) return await RefuserAsync(geste, formalite, mode, ct);

        // 1. L'instance : le code affaire d'abord, qui propose la nature et l'acte non saisis.
        var erreurs = new List<ChampEnErreur>();
        void Erreur(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        var codeSaisi = CodeSeul(S(EtapeInstance, ChampCodeAffaire));
        CodeOrdonnance? ordonnance = null;
        if (codeSaisi.Length == 0) Erreur(EtapeInstance, ChampCodeAffaire, Obligatoire($"{EtapeInstance} › {ChampCodeAffaire}"));
        else if ((ordonnance = await CodeAsync(geste, codeSaisi, ct)) is null)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampCodeAffaire, $"Code affaire inconnu dans la base du greffe : « {codeSaisi} »."));
        var nature = CodeSeul(S(EtapeInstance, ChampNature)) is { Length: > 0 } n ? n : ordonnance?.Nature ?? "";
        var acte = CodeSeul(S(EtapeInstance, ChampActe)) is { Length: > 0 } a0 ? a0 : ordonnance?.Acte ?? "";
        if (ordonnance is not null)
        {
            if (nature.Length == 0) Erreur(EtapeInstance, ChampNature, Obligatoire($"{EtapeInstance} › {ChampNature}"));
            if (acte.Length == 0) Erreur(EtapeInstance, ChampActe, Obligatoire($"{EtapeInstance} › {ChampActe}"));
        }
        // Une assignation arrive sans date d'acte (RIG_DEV, 7036658) : son texte reste alors le seul nom de l'acte.
        foreach (var champ in new[] { ChampDateActe, ChampSaisine })
            if (S(EtapeInstance, champ).Length == 0 && champ == ChampDateActe) continue;
            else if (S(EtapeInstance, champ).Length == 0) Erreur(EtapeInstance, champ, Obligatoire($"{EtapeInstance} › {champ}"));
            else if (Date(S(EtapeInstance, champ)) is null) Erreur(EtapeInstance, champ, $"« {EtapeInstance} › {champ} » : date illisible ({S(EtapeInstance, champ)}).");

        // 2. Les parties : le demandeur est obligatoire, le défendeur selon le code affaire.
        var parties = new List<PartiePrevue>();
        foreach (var (liste, etape) in new[] { (Etapes.Demandeur, EtapeDemandeur), (Etapes.Defendeur, EtapeDefendeur), (Etapes.Intervenant, EtapeIntervenant) })
        {
            var saisie = Etapes.Saisissables[Etapes.SectionParties].Select(c => (Champ: c, Valeur: S(etape, c))).Where(x => x.Valeur.Length > 0)
                               .ToDictionary(x => x.Champ, x => x.Valeur, StringComparer.Ordinal);
            // Les parties d'une demande réclamée sont déjà écrites ; une étape saisie en ajoute une.
            var ecrites = reprise?.Parties.Where(p => p.Liste == liste).ToList() ?? [];
            parties.AddRange(ecrites);
            if (saisie.Count > 0 && ecrites.Count > 0)
                Erreur(etape, ChampDesignation, $"« {ecrites[0].Designation} » est déjà enregistrée par la réclamation : laissez cette étape vide (une partie de plus se saisit dans « {ChampAutres} »).");
            else if (ecrites.Count > 0) { }
            else if (saisie.Count > 0) parties.Add(await PartieAsync(geste, liste, etape, saisie, S(etape, ChampCopie), erreurs, ct));
            else if (liste == Etapes.Demandeur || (liste == Etapes.Defendeur && ordonnance?.DefendeurExige == true))
                foreach (var champ in new[] { ChampCivilite, ChampDesignation }) Erreur(etape, champ, Obligatoire($"{etape} › {champ}"));
            foreach (var ligne in S(etape, ChampAutres).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (LireAutre(ligne) is { } autre)
                {
                    autre.Remove(ChampCopie, out var copieAutre);
                    parties.Add(await PartieAsync(geste, liste, etape, autre, copieAutre ?? "", erreurs, ct, ChampAutres));
                }
                else Erreur(etape, ChampAutres, $"la ligne « {ligne} » est illisible : une partie par ligne, « civilité ; désignation ; SIREN ; adresse ; code postal ; ville ; avocat ; copie (oui, non) ; date de naissance ; greffe » (les deux premiers obligatoires).");
            }
        }
        var typeSaisi = CodeSeul(S(EtapeDecision, Etapes.ChampTypeDecision)) is { Length: > 0 } t0 ? t0 : ordonnance?.TypeDecision ?? "";
        if (typeSaisi.Length == 0 && ordonnance is not null) Erreur(EtapeDecision, Etapes.ChampTypeDecision, Obligatoire($"{EtapeDecision} › {Etapes.ChampTypeDecision}"));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        // 3. Le code affaire et les dates.
        var code = (await CodeAffaireAsync(geste, ordonnance!.Valeur, acte, ct))!;
        if (code.TypeInstance != "RP" || ordonnance.SurPc || !ordonnance.Saisissable)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampCodeAffaire,
                $"Le code affaire « {code.Valeur} » n'est pas proposé pour une ordonnance présidentielle (type d'instance RP, hors procédure collective, utilisable en saisie)."));
        if (code.Valeur == "IPCAD")
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampCodeAffaire,
                "La caducité d'une injonction de payer se traite depuis « Injonctions de payer », sur l'injonction elle-même : cet écran ne la reprend pas."));
        var naturePart = CodeSeul(S(EtapeInstance, ChampNatureParticuliere)) is { Length: > 0 } np ? np : code.NatAffPart is { Length: > 0 } cp ? cp : "0A";
        if (naturePart != "0A")
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampNatureParticuliere,
                $"Nature particulière « {naturePart} » : un recours reprend les parties de l'ordonnance d'origine, ce que cet écran ne fait pas (« 0A » attendu)."));
        var dateActe = Date(S(EtapeInstance, ChampDateActe));
        var saisine = Date(S(EtapeInstance, ChampSaisine))!.Value;
        if (VerifierDates(new InstanceSaisie(code.Valeur, nature, naturePart, acte, dateActe ?? saisine, saisine, geste.Maintenant, null)) is { } dates)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeInstance, ChampSaisine, dates));

        // 4. Les étapes Partie et Décision jouent leurs contrôles sur une instance encore sans identifiant (0) : rien n'est écrit.
        var prevue = new Etapes.Cible(0, "neuve", code.TypeInstance, code.Valeur, Xaff: false);
        foreach (var p in parties.Except(reprise?.Parties ?? [])) await PreparerPartieAsync(geste, prevue, p, erreurs, ct);
        var decisionSaisie = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Etapes.ChampTypeDecision] = typeSaisi,
            [Etapes.ChampDatePrevue] = S(EtapeDecision, Etapes.ChampDatePrevue) is { Length: > 0 } dp ? dp : geste.Maintenant.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
        foreach (var champ in new[] { Etapes.ChampSensGeneral, Etapes.ChampJuge, Etapes.ChampGreffier, Etapes.ChampPieceDecision })
            if (S(EtapeDecision, champ) is { Length: > 0 } v) decisionSaisie[champ] = v;
        await PreparerDecisionAsync(geste, prevue, decisionSaisie, erreurs, ct);
        var (copieExecutoire, copieIllisible) = EcrivainInjonctionsDePayer.OuiNon(S(EtapeDecision, ChampCopieExecutoire), false);
        if (copieIllisible) Erreur(EtapeDecision, ChampCopieExecutoire, "« Oui » ou « Non » attendu.");
        var copies = 0;
        if (S(EtapeDecision, ChampCopiesSupplementaires) is { Length: > 0 } cs && !int.TryParse(cs, NumberStyles.None, CultureInfo.InvariantCulture, out copies))
            Erreur(EtapeDecision, ChampCopiesSupplementaires, $"« {ChampCopiesSupplementaires} » : un nombre attendu ({cs}).");
        const string EtapeEve = EcrivainInjonctionsDePayer.EtapeEvenements;
        var (ajoutes, refusEvenements) = await EcrivainInjonctionsDePayer.EvenementsSaisisAsync(geste, S(EtapeEve, EcrivainInjonctionsDePayer.ChampEvenements),
            geste.Maintenant.Date, ct);
        if (ajoutes is null) Erreur(EtapeEve, EcrivainInjonctionsDePayer.ChampEvenements, refusEvenements!);
        var pieceRequeteSeule = S(EtapeEve, EcrivainInjonctionsDePayer.ChampPieceNumerisee) == PieceRequeteSeule;
        var (avecPieces, pieceIllisible) = pieceRequeteSeule ? (true, false) : EcrivainInjonctionsDePayer.OuiNon(S(EtapeEve, EcrivainInjonctionsDePayer.ChampPieceNumerisee), true);
        if (pieceIllisible) Erreur(EtapeEve, EcrivainInjonctionsDePayer.ChampPieceNumerisee, $"« Oui », « Non » ou « {PieceRequeteSeule} » attendu.");
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        var creation = await EcrivainInjonctionsDePayer.CodesCreationAsync(geste, code.Valeur, ct);
        var deposant = S(EtapeEve, ChampDeposant);
        var avocatDeposant = deposant.Length == 0 ? null : await Etapes.MandataireAsync(geste, CodeSeul(deposant), ct);

        // 5. La facture, préparée et contrôlée avant toute écriture.
        var demandeurs = parties.Where(p => p.Liste == Etapes.Demandeur).ToList();
        var defendeurs = parties.Where(p => p.Liste == Etapes.Defendeur).ToList();
        var nom = NomCourant(demandeurs[0].Designation, defendeurs.FirstOrDefault()?.Designation);
        FacturationV2.Preparation? facturation = null;
        var clientDefendeur = await OfficeOuParquetAsync(geste, acte, ct);
        if (mode != NePasFacturer)
        {
            var articles = await ArticlesAsync(geste, ordonnance, typeSaisi, demandeurs, defendeurs, copies, saisine, nom, ct);
            if (reprise is { Reclamations: > 0 } reclamee) articles.Add(new(Prefixe(saisine) + "JRECLAM", reclamee.Reclamations));
            if (articles.Count > 0 || S(FacturationV2.Etape, FacturationV2.ChampArticles).Length > 0)
            {
                var client = await ClientAsync(geste, clientDefendeur ? defendeurs.FirstOrDefault() : demandeurs[0], ct);
                (facturation, var refusFacturation) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, saisine, inpi: false, ct, clientPropose: client);
                if (facturation is null) return refusFacturation!;
            }
        }

        // ÉCRITURES. 6. La demande (neuve, ou celle du tribunal digital) et l'instance numérotée.
        DemandeCreee demande;
        if (reprise is not null)
        {
            demande = reprise.Demande;
            if (await ReclamationRefusV2.EvenementAsync(geste, demande.Id, TypeReclamation, ct) is { } attendu)
                await ReclamationRefusV2.ReceptionAsync(geste, attendu, reception!.Value, survenus: true, ct);
        }
        else if (formalite is null)
        {
            var (creee, refusDemande) = await CreerDemandeAvecArriveeAsync(geste, CodeProcessus, "V", ct);
            if (creee is null) return IssueGeste.Refuser(refusDemande!);
            demande = creee;
        }
        else
            demande = new DemandeCreee(formalite.IdDemande, formalite.Numero, formalite.IdAffaire ?? await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE",
                new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct));
        var (instance, refusInstance) = await InstanceAsync(geste, code, nature, naturePart, acte, dateActe, saisine, demande.IdAffaire, nom, demandeurs[0].Designation, reprise?.IdInstance, ct);
        if (instance is null) return IssueGeste.Refuser(refusInstance!);
        var cible = prevue with { Id = instance.Id, Role = instance.NumRole };
        var id = instance.Id.ToString(CultureInfo.InvariantCulture);
        var traces = new List<TraceGeste>
        {
            new("affaire", $"l'ordonnance présidentielle {instance.NumRole}", id, "a cree", null,
                new { NumeroRole = instance.NumRole, Repertoire = instance.NumRepGeneral, instance.NomCourant, Demande = demande.Numero, CodeAffaire = code.Valeur,
                      TribunalDigital = formalite is null ? null : "A" }),
        };

        // 7. Les parties, une à une (le rang de chacune se lit après la précédente), leur lien RCS, puis la décision.
        foreach (var p in parties.Except(reprise?.Parties ?? []))
        {
            traces.AddRange((await Etapes.EcrireAsync(geste, cible, await PreparerPartieAsync(geste, cible, p, erreurs, ct), ct)).Traces);
            await LierAsync(geste, instance.Id, p, ct);
        }
        var decision = await Etapes.EcrireAsync(geste, cible, await PreparerDecisionAsync(geste, cible, decisionSaisie, erreurs, ct), ct);
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        traces.AddRange(decision.Traces);
        // L'adresse saisie du client est celle de sa partie : une seule ADRESSE_BASE, comme RIG v2 (FacturationV2.ClientChoisi.Adresse).
        if (facturation?.Client is { Adresse: not null } divers
            && await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) PRT_ID_ADRBS FROM v2.PARTIE WHERE PRT_ID_INSTN = @i AND PRT_QUALIF_PARTIE = @q ORDER BY PRT_NUM_ORDRE", ct,
                   new SqlParameter("@i", instance.Id), new SqlParameter("@q", clientDefendeur ? "F" : "D")) is int adresseClient)
            facturation = facturation with { Client = divers with { IdAdresseSiege = adresseClient, Adresse = null } };
        if (copieExecutoire)
            await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_COPIE_EXECUTOIRE_DEMANDEUR = 1 WHERE DCJDC_ID_INSTN = @i", ct, new SqlParameter("@i", instance.Id));
        if (copies > 0)
            await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_NB_COPIE_FACT_INTERV = @n WHERE DCJDC_ID_INSTN = @i", ct,
                new SqlParameter("@n", copies), new SqlParameter("@i", instance.Id));
        await SauvegardeInstanceV2.SauverAsync(geste, instance.Id, [], [], ct);

        // 8. La demande : nom, rôle, « rôle répertoire », lien 2J, validée (DoSauveAfterEtape, PROC_OPE.cs:316-325).
        await RattacherAsync(geste, demande, instance.NomCourant, instance.NumRole, $"{instance.NumRole} {instance.NumRepGeneral}".Trim(),
            VerrouDemandeV2.SequenceurInstance, id, ct);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V', DMND_EN_COURS = 0, DMND_DATE_VALIDATION = @maintenant, DMND_ID_AFFRE = @affaire WHERE DMND_ID_DMND = @d
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@affaire", demande.IdAffaire), new SqlParameter("@d", demande.Id));
        if (formalite is not null) await TraiterFormaliteAsync(geste, formalite, instance.Id, null, null, ct);

        // 9. Les événements de création du code affaire, puis ceux de l'agent, avec le code-barre de leur pièce ; 2V : le premier qui a sa pièce (6766067 : OPPIECES), sauf sans
        // pièce (6922849 : NOP et OPPIECES sans pièce, dossiers 2J et 2W seuls).
        var bilans = new List<EditionsEvenement.Bilan>();
        var evenements = new List<string>();
        var evenementLie = false;
        foreach (var (codeEve, dateEve, ajoute) in creation.Select(c => (c, geste.Maintenant.Date, false)).Concat(ajoutes!.Select(a => (a.Code, a.Date, true))))
        {
            var ecrit = await EvenementsProcedureV2.SurvenuAsync(geste, instance.Id, codeEve, dateEve, avecFutur: ajoute, ct);
            var piece = ecrit.Evenements[0].AvecPieceNumerisee && avecPieces && !(pieceRequeteSeule && codeEve == EvenementNotification);
            if (ecrit.Evenements[0].AvecPieceNumerisee && !piece)
                await geste.EcrireAsync("UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_AVEC_PIECE_NUMERISE = 0 WHERE EVNPR_ID_EVNPR = @e", ct, new SqlParameter("@e", ecrit.IdSurvenu));
            if (piece && deposant.Length > 0)
                await geste.EcrireAsync("""
                    UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_TYPE_DEPOSANT_GED = @type, EVNPR_NOM_DEPOSANT_GED = @nom, EVNPR_ID_DEPOSANT_GED = @avocat WHERE EVNPR_ID_EVNPR = @e
                    """, ct, new SqlParameter("@type", avocatDeposant is null ? "AUTRE" : "MANDATAIRE"), Entier("@avocat", avocatDeposant?.Id),
                    new SqlParameter("@nom", System.Data.SqlDbType.VarChar, 128) { Value = avocatDeposant is null ? deposant : DBNull.Value }, new SqlParameter("@e", ecrit.IdSurvenu));
            if (!evenementLie && (evenementLie = piece))
                await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
                {
                    ["DSSDM_ID_DMND"] = demande.Id, ["DSSDM_CODE_SEQUENCEUR"] = EcritureCloture.SequenceurEvenement,
                    ["DSSDM_VALEUR_SEQUENCEUR"] = ecrit.IdSurvenu.ToString(CultureInfo.InvariantCulture),
                }, ct);
            bilans.Add(await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, ecrit.IdSurvenu, ct, codeBarre: piece));
            evenements.Add($"{codeEve} du {FormeLigne.Date(dateEve)}{(ecrit.CodeFutur is { } futur ? $" ({futur} attendu)" : "")}");
        }
        // L'ordonnance de la décision et son dossier 2W (OPE_PREP_DECISION.DoGenererLesDemandesEditions).
        var editions = await Etapes.EditionsAsync(geste, decision, demande.Id, demande.Numero, ct);

        // 10. La facture ou la tarification.
        var courriel = await CourrielFactureAsync(geste, clientDefendeur ? defendeurs.FirstOrDefault() : demandeurs[0], ct);
        var (compteFacture, tracesFacture, refusFacture) = await FacturerAsync(geste, facturation, mode, demande, instance.Id, instance.NumRole, null, ct, courriel);
        if (refusFacture is not null) return IssueGeste.Refuser(refusFacture);
        traces.AddRange(tracesFacture);
        await MotsDirecteursV2.GenererAsync(geste, instance.Id, ct);

        var precisions = new List<string>();
        if (reprise is not null) precisions.Add($"demande réclamée {demande.Numero} reprise, réponse reçue le {FormeLigne.Date(reception)}");
        if (formalite is not null) precisions.Add($"requête du tribunal digital {formalite.Numero} acceptée");
        precisions.Add($"{parties.Count} partie{(parties.Count > 1 ? "s" : "")}");
        precisions.AddRange(decision.Precisions);
        if (evenements.Count > 0) precisions.Add($"événement{(evenements.Count > 1 ? "s" : "")} {string.Join(", ", evenements)}");
        precisions.AddRange(editions);
        precisions.Add(compteFacture);
        return IssueGeste.Ecrit(
            $"Ordonnance présidentielle {instance.NumRole} enregistrée dans la base du greffe (répertoire général {instance.NumRepGeneral ?? "—"}) : "
            + string.Join(" ; ", precisions) + "." + EditionsEvenement.Message(bilans),
            [demande.Id.ToString(CultureInfo.InvariantCulture)], [.. traces]);
    }

    // ------------------------------------------------------------------ LE TRIBUNAL DIGITAL

    /// <summary>Le refus d'une requête du tribunal digital (en-tête) : la formalité « R », la demande « O » sans instance, OPREQREFUS et les
    /// réclamations de la demande (JRECLAM) quand l'agent facture, au client saisi ou au demandeur saisi.</summary>
    private static async Task<IssueGeste> RefuserAsync(GesteEnCours geste, EcrivainInjonctionsDePayer.Formalite formalite, string mode, CancellationToken ct)
    {
        const string EtapeTri = EcrivainInjonctionsDePayer.EtapeTribunalDigital;
        var typeRejet = Saisi(geste, EtapeTri, EcrivainInjonctionsDePayer.ChampTypeRejet) is { Length: > 0 } t ? t : EcrivainInjonctionsDePayer.TypeRejetGreffe;
        if (typeRejet != EcrivainInjonctionsDePayer.TypeRejetGreffe)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeTri, EcrivainInjonctionsDePayer.ChampTypeRejet,
                $"« {typeRejet} » n'est pas un type de rejet de RIG v2 : sa liste n'a que « {EcrivainInjonctionsDePayer.TypeRejetGreffe} » (Refusé par le greffe.), posé d'office."));
        var motif = Saisi(geste, EtapeTri, EcrivainInjonctionsDePayer.ChampMotifRejet);
        if (motif.Length == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeTri, EcrivainInjonctionsDePayer.ChampMotifRejet, Obligatoire($"{EtapeTri} › {EcrivainInjonctionsDePayer.ChampMotifRejet}")));
        var nomDemande = await RelancesRsurv.Scalaire(geste, "SELECT DMND_NOM FROM v2.DEMANDE WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@d", formalite.IdDemande)) as string ?? "";
        FacturationV2.Preparation? facturation = null;
        if (mode != NePasFacturer)
        {
            var saisine = Date(Saisi(geste, EtapeInstance, ChampSaisine)) ?? geste.Maintenant.Date;
            var prefixe = Prefixe(saisine);
            var designation = Saisi(geste, EtapeDemandeur, ChampDesignation);
            var articles = new List<FacturationV2.ArticleDemande> { new(prefixe + "OPREQREFUS", 1, designation.Length > 0 ? designation : nomDemande) };
            if (await EcrivainInjonctionsDePayer.ReclamationsAsync(geste, formalite.IdDemande, ct) is var reclamations and > 0)
                articles.Add(new(prefixe + "JRECLAM", reclamations));
            var erreurs = new List<ChampEnErreur>();
            var saisie = Etapes.Saisissables[Etapes.SectionParties].Select(c => (Champ: c, Valeur: Saisi(geste, EtapeDemandeur, c))).Where(x => x.Valeur.Length > 0)
                               .ToDictionary(x => x.Champ, x => x.Valeur, StringComparer.Ordinal);
            var client = saisie.Count == 0 ? null : await ClientAsync(geste, await PartieAsync(geste, Etapes.Demandeur, EtapeDemandeur, saisie, "", erreurs, ct), ct);
            if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
            (facturation, var refus) = await FacturationV2.PreparerAsync(geste, null, CodeProcessus, articles, saisine, inpi: false, ct, clientPropose: client);
            if (facturation is null) return refus!;
        }
        await TraiterFormaliteAsync(geste, formalite, null, typeRejet, motif, ct);
        var idAffaire = formalite.IdAffaire ?? await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE",
            new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'O', DMND_EN_COURS = 0, DMND_DATE_VALIDATION = @maintenant, DMND_ID_AFFRE = @affaire WHERE DMND_ID_DMND = @d
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@affaire", idAffaire), new SqlParameter("@d", formalite.IdDemande));
        await LigneRapportAsync(geste, formalite.IdDemande, "O", ct);
        var (compte, traces, refusFacture) = await FacturerAsync(geste, facturation, mode, new DemandeCreee(formalite.IdDemande, formalite.Numero, idAffaire), null, "",
            "Refus - " + nomDemande, ct);
        if (refusFacture is not null) return IssueGeste.Refuser(refusFacture);
        return IssueGeste.Ecrit($"Requête du tribunal digital {formalite.Numero} refusée dans la base du greffe, sans instance ; {compte}.",
            [formalite.IdDemande.ToString(CultureInfo.InvariantCulture)],
            [new TraceGeste("demande", $"la requête du tribunal digital {formalite.Numero}", formalite.IdDemande.ToString(CultureInfo.InvariantCulture), "a modifie", null,
                new { Numero = formalite.Numero, TypeRejet = typeRejet, Motif = motif }), .. traces]);
    }

    /// <summary>La formalité traitée (OPE_TRIBUNAL_DIGITAL.cs:86-96), et l'origine démat de l'instance acceptée. La réponse part par le flux du
    /// Tribunal digital, éteint par défaut : rien n'est envoyé ici.</summary>
    internal static async Task TraiterFormaliteAsync(GesteEnCours geste, EcrivainInjonctionsDePayer.Formalite formalite, int? idInstance, string? typeRejet, string? motif,
        CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO SET DTDCREFO_ETAT_DEMAT = '2', DTDCREFO_DATE_TRAITEMENT_RIG = @maintenant, DTDCREFO_ETAT_TRAITEMENT_RIG = @etat,
                   DTDCREFO_TYPE_REJET = @type, DTDCREFO_MOTIF_REJET = @motif, DTDCREFO_ID_INSTN = @i
            WHERE DTDCREFO_ID_DTDCREFO = @f
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@etat", typeRejet is null ? "A" : "R"),
            new SqlParameter("@type", (object?)typeRejet ?? DBNull.Value), new SqlParameter("@motif", (object?)motif ?? DBNull.Value), Entier("@i", idInstance),
            new SqlParameter("@f", formalite.IdFormalite));
        if (idInstance is { } id)
            await geste.EcrireAsync("""
                UPDATE v2.INSTANCE SET INSTN_DEMAT_ORIGINE = (SELECT TOP (1) o.DEMOR_VALEUR FROM v2.DEMAT_ORIGINE AS o WHERE o.DEMOR_TRIDIG = 1)
                WHERE INSTN_ID_INSTN = @i AND OBJECT_ID(N'v2.DEMAT_ORIGINE') IS NOT NULL
                """, ct, new SqlParameter("@i", id));
    }

    // ------------------------------------------------------------------ L'INSTANCE

    /// <summary>L'instance neuve et son dossier judiciaire (en-tête, OPE_INSTANCE et Instance.Sauve).</summary>
    private static async Task<(InstanceCreee? Instance, string? Refus)> InstanceAsync(GesteEnCours geste, CodeAffaire code, string nature, string naturePart, string acte,
        DateTime? dateActe, DateTime saisine, int idAffaire, string nom, string nomDossier, int? idReclamee, CancellationToken ct)
    {
        var (dossier, refusDossier) = await NumeroAsync(geste, "JRDSJ", saisine.Year, ct);
        if (dossier is null) return (null, refusDossier);
        var (role, refusRole) = await NumeroAsync(geste, code.TypeNumRole, saisine.Year, ct);
        if (role is null) return (null, refusRole);
        string? repertoire = null;
        if (code.NumRepertoire)
        {
            (repertoire, var refusRepertoire) = await NumeroAsync(geste, "JGAFF", saisine.Year, ct);
            if (repertoire is null) return (null, refusRepertoire);
        }
        var idDossier = await geste.InsererAsync("v2.DOSSIER_JUDICIAIRE", "DSJUD_ID_DSJUD",
            new Dictionary<string, object?> { ["DSJUD_NUM_DOSSIER"] = dossier, ["DSJUD_NOM_DOSSIER"] = nomDossier }, ct);
        var texteActe = await RelancesRsurv.Scalaire(geste, "SELECT R_CODEACTEPR_DEVELOPPE_EDIT FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_VALEUR = @a", ct,
                                                     new SqlParameter("@a", acte)) is string developpe && developpe.Trim().Length > 0
            ? developpe.Trim() + (dateActe is { } le ? $" du {FormeLigne.Date(le)}" : "") : null;
        var note = Saisi(geste, EtapeInstance, ChampNote);
        var colonnes = new Dictionary<string, object?>
        {
            ["INSTN_ID_AFFRE"] = idAffaire, ["INSTN_CODE_AFFAIRE"] = code.Valeur, ["INSTN_NATURE_AFFAIRE"] = nature, ["INSTN_NAT_AFF_PART"] = naturePart,
            ["INSTN_CODE_ACTE_PROCE"] = acte, ["INSTN_DATE_ACTE"] = dateActe, ["INSTN_TEXTE_ACTE"] = texteActe, ["INSTN_DATE_SAISINE_GREFFE"] = saisine,
            ["INSTN_DATE_ENROLEMENT"] = geste.Maintenant.Date, ["INSTN_TYPE_INSTANCE"] = code.TypeInstance, ["INSTN_ETAT_INSTANCE"] = "0", ["INSTN_ETAT_INFO"] = "1",
            ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire, ["INSTN_NOM_COURANT"] = nom, ["INSTN_ID_DSJUD"] = idDossier,
            ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(), ["INSTN_NOTE_AUDIENCE"] = note.Length > 0 ? note : null,
        };
        if (idReclamee is not { } id) id = await InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN", colonnes, ct);
        else
        {
            // L'instance d'une demande réclamée garde sa source (la lettre de réclamation la cite) et sa note ; elle reçoit ici ses numéros.
            colonnes.Remove("INSTN_NUMERO_SOURCE");
            if (note.Length == 0) colonnes.Remove("INSTN_NOTE_AUDIENCE");
            var k = 0;
            var valeurs = colonnes.ToDictionary(c => c.Key, _ => $"@v{k++}");
            await geste.EcrireAsync($"UPDATE v2.INSTANCE SET {string.Join(", ", valeurs.Select(v => $"{v.Key} = {v.Value}"))} WHERE INSTN_ID_INSTN = @i", ct,
                [new SqlParameter("@i", id), .. colonnes.Select(c => new SqlParameter(valeurs[c.Key], c.Value ?? DBNull.Value))]);
        }
        return (new InstanceCreee(id, role, repertoire, nom, code.TypeInstance), null);
    }

    private static async Task<CodeOrdonnance?> CodeAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT R_CODEAFFAIR_VALEUR, CONVERT(bit, ISNULL(R_CODEAFFAIR_UTILISABLE_SAISIE, 1)) AS Saisissable, CONVERT(bit, ISNULL(R_CODEAFFAIR_OP_PC, 0)) AS SurPc,
                   R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_CODE_ACTE_PRO, R_CODEAFFAIR_TYPE_DECISION,
                   CONVERT(bit, ISNULL(R_CODEAFFAIR_DEFENDEUR_OBLIGATOIRE, 0)) AS Defendeur, R_CODEAFFAIR_CODE_EVE_RCS
            FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c
            """, ct, new SqlParameter("@c", code));
        if (!await r.ReadAsync(ct)) return null;
        string? T(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } v ? v : null;
        return new(T("R_CODEAFFAIR_VALEUR")!, r["Saisissable"] is true, r["SurPc"] is true, T("R_CODEAFFAIR_NATURE_AFF"), T("R_CODEAFFAIR_CODE_ACTE_PRO"),
                   T("R_CODEAFFAIR_TYPE_DECISION"), r["Defendeur"] is true, T("R_CODEAFFAIR_CODE_EVE_RCS"));
    }

    /// <summary>Un code saisi : son code seul (une liste montre « code · libellé »).</summary>
    private static string CodeSeul(string saisi) => saisi.Split(" · ", 2)[0].Trim();

    // ------------------------------------------------------------------ LES PARTIES

    /// <summary>Une partie saisie, complétée comme l'étape Partie de RIG v2 le fait en choisissant un dossier RCS : son SIREN la lie au dossier (ou au
    /// non-inscrit), qui donne la civilité et la désignation non saisies (Partie.GenererNomPartie) ; représentée par son avocat (« R ») ou présente
    /// (« A ») ; copie de la décision : oui pour un demandeur, un intervenant et un défendeur représenté, non pour un défendeur sans avocat (RIG_DEV,
    /// parties des OPE saisies depuis 2025 : 468 demandeurs sur 474, 90 défendeurs représentés sur 99, 140 défendeurs sans avocat sur 161).</summary>
    private static async Task<PartiePrevue> PartieAsync(GesteEnCours geste, string liste, string etape, Dictionary<string, string> saisie, string copieSaisie,
        List<ChampEnErreur> erreurs, CancellationToken ct, string? champErreur = null)
    {
        var lien = await EcrivainInjonctionsDePayer.LienDefendeurAsync(geste, saisie.GetValueOrDefault(Etapes.ChampSiren, ""), ct);
        if (lien.IdDossier is { } dossier && (!saisie.ContainsKey(Etapes.ChampCivilite) || !saisie.ContainsKey(Etapes.ChampDesignation))
            && await FacturationV2.NomEntrepriseAsync(geste, dossier, null, null, ct) is { } entreprise && entreprise.Nom.Length > 0)
        {
            var physique = entreprise.Civilite is not ("" or "PM");
            saisie.TryAdd(Etapes.ChampCivilite, physique ? entreprise.Civilite : "PM");
            if (!saisie.ContainsKey(Etapes.ChampDesignation))
                saisie[Etapes.ChampDesignation] = physique ? entreprise.Nom : await NomAvecFormeJuridiqueAsync(geste, entreprise.Nom, await FormeAsync(geste, dossier, ct), majuscule: true, ct);
        }
        foreach (var champ in new[] { Etapes.ChampCivilite, Etapes.ChampDesignation })
            if (!saisie.ContainsKey(champ)) erreurs.Add(IssueGeste.Champ(etape, champErreur ?? champ, Obligatoire($"{etape} › {champ}")));
        var avocat = saisie.GetValueOrDefault(Etapes.ChampPostulant, "");
        saisie.TryAdd(Etapes.ChampRepresentation, avocat.Length > 0 ? "R" : "A");
        var (copie, illisible) = EcrivainInjonctionsDePayer.OuiNon(copieSaisie, liste != Etapes.Defendeur || avocat.Length > 0);
        if (illisible) erreurs.Add(IssueGeste.Champ(etape, ChampCopie, "« Oui » ou « Non » attendu."));
        saisie[Etapes.ChampCopieDecision] = FormeLigne.Case(copie);
        saisie[Etapes.ChampListePartie] = liste;
        return new(liste, etape, saisie, lien, avocat.Length > 0 ? (await Etapes.MandataireAsync(geste, CodeSeul(avocat), ct))?.Id : null, copie);
    }

    private static async Task<string?> FormeAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT e.FormeJuridique FROM rcs.Dossier AS d JOIN rcs.Identite AS e ON e.Id = d.IdIdentite WHERE d.Id = @d", ct,
                                        new SqlParameter("@d", idDossier)) as string;

    /// <summary>Une autre partie : « civilité ; désignation ; SIREN ; adresse ; code postal ; ville ; avocat ; copie (oui, non) ; date de naissance ; greffe ».</summary>
    private static Dictionary<string, string>? LireAutre(string ligne)
    {
        string[] champs = [Etapes.ChampCivilite, Etapes.ChampDesignation, Etapes.ChampSiren, Etapes.ChampAdresse, Etapes.ChampCodePostal, Etapes.ChampVille, Etapes.ChampPostulant, ChampCopie,
                           Etapes.ChampDateNaissance, Etapes.ChampGreffePartie];
        var valeurs = ligne.Split(';', StringSplitOptions.TrimEntries);
        if (valeurs.Length < 2 || valeurs.Length > champs.Length || valeurs[0].Length == 0 || valeurs[1].Length == 0) return null;
        var partie = valeurs.Select((v, k) => (Champ: champs[k], Valeur: v)).Where(x => x.Valeur.Length > 0).ToDictionary(x => x.Champ, x => x.Valeur, StringComparer.Ordinal);
        // Tapée dans une ligne de texte, la naissance s'écrit jj/mm/aaaa ; les champs de date la rendent aaaa-mm-jj.
        if (partie.TryGetValue(Etapes.ChampDateNaissance, out var naissance) && DateTime.TryParseExact(naissance, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var le))
            partie[Etapes.ChampDateNaissance] = le.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return partie;
    }

    private static Task<Etapes.Plan> PreparerPartieAsync(GesteEnCours geste, Etapes.Cible cible, PartiePrevue p, List<ChampEnErreur> erreurs, CancellationToken ct)
        => PreparerAsync(geste, cible, Etapes.SectionParties, p.Saisie, p.Etape, erreurs, ct);

    private static Task<Etapes.Plan> PreparerDecisionAsync(GesteEnCours geste, Etapes.Cible cible, Dictionary<string, string> saisie, List<ChampEnErreur> erreurs,
        CancellationToken ct) => PreparerAsync(geste, cible, Etapes.SectionDecision, saisie, EtapeDecision, erreurs, ct);

    /// <summary>Les contrôles d'une étape commune, ses erreurs portées sur l'étape de CET écran.</summary>
    private static async Task<Etapes.Plan> PreparerAsync(GesteEnCours geste, Etapes.Cible cible, string section, Dictionary<string, string> saisie, string etape,
        List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var siennes = new List<ChampEnErreur>();
        var plan = await Etapes.PreparerAsync(geste, cible, new Dictionary<string, Dictionary<string, string>> { [section] = saisie }, siennes, ct);
        var prefixe = GesteEcran.Cle(section, "");
        erreurs.AddRange(siennes.Select(e => e with { Champ = e.Champ.StartsWith(prefixe, StringComparison.Ordinal) ? GesteEcran.Cle(etape, e.Champ[prefixe.Length..]) : e.Champ }));
        return plan;
    }

    /// <summary>Le lien RCS de la partie qui vient d'être écrite, et l'adresse du dossier quand aucune n'est saisie.</summary>
    private static async Task LierAsync(GesteEnCours geste, int idInstance, PartiePrevue p, CancellationToken ct)
    {
        // La première partie de chaque liste édite pour son plaidant (« D »), les suivantes non (« X ») : 1 865 et 67 parties d'ordonnance sur 1 932 (RIG_DEV, depuis 2024).
        await geste.EcrireAsync("""
            UPDATE v2.PARTIE SET PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT = 'X' WHERE PRT_NUM_ORDRE > 1 AND PRT_ID_PRT = (SELECT MAX(x.PRT_ID_PRT) FROM v2.PARTIE AS x WHERE x.PRT_ID_INSTN = @i)
            """, ct, new SqlParameter("@i", idInstance));
        if (p.Lien.IdDossier is null && p.Lien.IdNonInscrit is null) return;
        await geste.EcrireAsync("""
            UPDATE v2.PARTIE SET PRT_ID_DSRCS = @dossier, PRT_ID_NINSC = @ninsc, PRT_ID_RPRTR = @rprtr, PRT_ID_ADRBS = ISNULL(PRT_ID_ADRBS, @adresse)
            WHERE PRT_ID_PRT = (SELECT MAX(x.PRT_ID_PRT) FROM v2.PARTIE AS x WHERE x.PRT_ID_INSTN = @i)
            """, ct, Entier("@dossier", p.Lien.IdDossier), Entier("@ninsc", p.Lien.IdNonInscrit), Entier("@rprtr", p.Lien.IdEntreprise),
            Entier("@adresse", p.Lien.IdAdresse), new SqlParameter("@i", idInstance));
    }

    private static SqlParameter Entier(string nom, int? valeur) => new(nom, System.Data.SqlDbType.Int) { Value = (object?)valeur ?? DBNull.Value };

    // ------------------------------------------------------------------ LA FACTURE

    private static string Prefixe(DateTime saisine) => saisine < new DateTime(2016, 5, 1) ? "" : saisine < new DateTime(2018, 5, 1) ? "16-" : "18-";

    /// <summary>DoGenererLesArticlesValidee (en-tête).</summary>
    private static async Task<List<FacturationV2.ArticleDemande>> ArticlesAsync(GesteEnCours geste, CodeOrdonnance code, string typeDecision, List<PartiePrevue> demandeurs,
        List<PartiePrevue> defendeurs, int copies, DateTime saisine, string nom, CancellationToken ct)
    {
        var articles = new List<FacturationV2.ArticleDemande>();
        if ((await FacturationV2.ReglageAsync(geste, ReglageFactureManuelle, ct) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Contains(code.Valeur, StringComparer.Ordinal))
            return articles;
        var prefixe = Prefixe(saisine);
        var refusee = await RelancesRsurv.Scalaire(geste, "SELECT R_TYPEDECISI_ACCEPTE FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t", ct,
                                                   new SqlParameter("@t", typeDecision)) is false;
        var tarifs = refusee || code.EvenementRcs is null ? null : await TarifsDepotAsync(geste, code.EvenementRcs, ct);
        articles.Add(new(prefixe + (tarifs is null ? "OPREQ" : "OPREQDAS"), 1, nom));
        foreach (var tarif in (tarifs ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)) articles.Add(new(tarif, 1));
        var facturees = demandeurs.Concat(defendeurs.Where(p => p.Copie)).ToList();
        var supplementaires = facturees.Count(p => p.Avocat is null) + copies - 1 + facturees.Where(p => p.Avocat is not null).Select(p => p.Avocat).Distinct().Count();
        if (supplementaires > 0) articles.Add(new(prefixe + "OPREQSUP", supplementaires));
        return articles;
    }

    /// <summary>Les tarifs du dépôt au registre (PARAMETRAGE_OP_RCS) de l'événement RCS du code affaire ; vide sans tarif, null sans paramétrage.</summary>
    private static async Task<string?> TarifsDepotAsync(GesteEnCours geste, string evenementRcs, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.PARAMETRAGE_OP_RCS')", ct) is null or DBNull) return null;
        await using var r = await geste.LireAsync("""
            SELECT ISNULL(p.R_PARAMOPRCS_CODES_TARIF_DEPOT_RCS, '') FROM v2.CODE_EVENEMENT_RCS AS e
            JOIN v2.PARAMETRAGE_OP_RCS AS p ON p.R_PARAMOPRCS_VALEUR = e.R_CODEEVENEM_PARAMETRE_OP_RCS WHERE e.R_CODEEVENEM_VALEUR = @e
            """, ct, new SqlParameter("@e", evenementRcs));
        return await r.ReadAsync(ct) ? r.GetString(0) : null;
    }

    /// <summary>Une saisine d'office (ISO 20) ou une requête (ISO 02) du parquet (auteur 3) : CODE_ACTE_PROCE.cs:45-67.</summary>
    private static async Task<bool> OfficeOuParquetAsync(GesteEnCours geste, string acte, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT R_CODEACTEPR_ISO, R_CODEACTEPR_AUTEUR_SAISINE FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_VALEUR = @a", ct,
            new SqlParameter("@a", acte));
        if (!await r.ReadAsync(ct)) return false;
        var iso = FormeLigne.Texte(r, "R_CODEACTEPR_ISO").Trim();
        return iso == "20" || (iso == "02" && FormeLigne.Texte(r, "R_CODEACTEPR_AUTEUR_SAISINE").Trim() == "3");
    }

    /// <summary>Le client proposé de la partie (en-tête, LE CLIENT) : son avocat, sinon elle-même ; null sans partie.</summary>
    private static async Task<FacturationV2.ClientChoisi?> ClientAsync(GesteEnCours geste, PartiePrevue? partie, CancellationToken ct)
    {
        if (partie is null) return null;
        if (partie.Avocat is { } avocat && await FacturationV2.MandataireAsync(geste, avocat, ct) is { } mandataire) return mandataire.Client;
        var (civilite, nom) = await FacturationV2.NomEntrepriseAsync(geste, partie.Lien.IdDossier, partie.Lien.IdNonInscrit, partie.Lien.IdEntreprise, ct) is { Nom.Length: > 0 } e
            ? e : (partie.Civilite, partie.Designation);
        if (nom.StartsWith("la société ", StringComparison.OrdinalIgnoreCase)) nom = nom[11..].Trim();
        string V(string champ) => partie.Saisie.GetValueOrDefault(champ, "");
        if (V(Etapes.ChampAdresse).Length > 0)
            return await FacturationV2.ClientDiversAsync(geste, civilite, nom, null, new FacturationV2.AdresseSaisie(V(Etapes.ChampAdresse), V(Etapes.ChampCodePostal), V(Etapes.ChampVille)), ct);
        return partie.Lien.IdAdresse is { } adresse ? await FacturationV2.ClientDiversAsync(geste, civilite, nom, null, adresse, ct)
                                                    : FacturationV2.ClientDiversSansAdresse(civilite, nom);
    }

    /// <summary>Le courriel de l'édition de la facture (ClientAFacturer.EMAIL, OPE_FACTU_GESTCOM.cs:1450-1493) : celui du client que l'agent a choisi (CLIEN_EMAIL) ; pour le client
    /// proposé, celui de l'avocat qui représente la partie (MNDTR_ADRESSE_MAIL, vide sur sa fiche : aucun), sinon celui de la partie.</summary>
    private static async Task<string?> CourrielFactureAsync(GesteEnCours geste, PartiePrevue? partie, CancellationToken ct)
    {
        if (Saisi(geste, FacturationV2.Etape, FacturationV2.ChampClient) is { Length: > 0 } abrege)
            return await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) Email FROM rec.Client WHERE Abrege = @a ORDER BY Id", ct, new SqlParameter("@a", CodeSeul(abrege))) as string;
        if (partie?.Avocat is { } avocat)
            return await RelancesRsurv.Scalaire(geste, "SELECT MNDTR_ADRESSE_MAIL FROM v2.MANDATAIRE WHERE MNDTR_ID_MNDTR = @i", ct, new SqlParameter("@i", avocat)) as string;
        return partie?.Saisie.GetValueOrDefault(Etapes.ChampCourriel);
    }

    /// <summary>La facture (références = le rôle, OPE_INSTANCE.cs:1478-1487) et son édition, non imprimée d'office (en-tête), ou la tarification.
    /// <paramref name="libelleRefus"/> : le libellé source de l'édition d'une requête refusée, sans instance.</summary>
    internal static async Task<(string Compte, IReadOnlyList<TraceGeste> Traces, string? Refus)> FacturerAsync(GesteEnCours geste, FacturationV2.Preparation? preparation,
        string mode, DemandeCreee demande, int? idInstance, string role, string? libelleRefus, CancellationToken ct, string? courriel = null)
    {
        if (preparation is null) return ("sans facture", [], null);
        var aFacturer = new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire);
        if (mode == FacturationV2.ModeTarifer)
        {
            var (tarification, idCree) = await FacturationV2.TarifierAsync(geste, preparation, aFacturer, ct);
            return (tarification.Message(), [.. tarification.Traces(idCree)], null);
        }
        var (facture, idClientCree, refus) = await FacturationV2.EcrireAsync(geste, preparation, aFacturer, ct);
        if (facture is null) return ("", [], refus);
        if (role.Length > 0)
            await geste.EcrireAsync("""
                UPDATE v2.FACTURE SET FACTU_REFERENCES_CLIENT = CASE WHEN ISNULL(FACTU_REFERENCES_CLIENT, '') = '' THEN @r ELSE LEFT(@r + ' - ' + FACTU_REFERENCES_CLIENT, 100) END
                WHERE FACTU_NUMERO_FACTURE = @f
                """, ct, new SqlParameter("@r", role), new SqlParameter("@f", facture.Facture.Numero));
        var edition = await FacturationV2.EditionFactureInstanceAsync(geste, idInstance ?? 0, demande.Id, demande.Numero, facture.Facture.Numero, facture.Facture.Client, preparation.Client, ct);
        // L'edition de la facture ne passe pas par le tableau (absente, en-tete) : groupee, en lecture seule, sans mode d'envoi (RIG_DEV, 7019581, 7021723 et 7021735).
        var modes = (await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct)).Contains("DMNED_MODE_ENVOI");
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE_EDITION SET DMNED_IMPRESSION = @imprimer, DMNED_GROUPAGE_AUTOMATIQUE = 1, DMNED_READ_ONLY = 1, {(modes ? "DMNED_MODE_ENVOI = NULL, " : "")}DMNED_LIBELLE_SOURCE = ISNULL(@libelle, DMNED_LIBELLE_SOURCE),
                   DMNED_ADRESSE_MAIL_DESTINATAIRE = ISNULL(@courriel, DMNED_ADRESSE_MAIL_DESTINATAIRE)
            WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'INSTANCE' AND DMNED_LIBELLE_DOCUMENT = 'Facture'
            """, ct, new SqlParameter("@imprimer", libelleRefus is not null), new SqlParameter("@libelle", (object?)libelleRefus ?? DBNull.Value),
            new SqlParameter("@courriel", courriel?.Trim() is { Length: > 0 } c ? c : DBNull.Value), new SqlParameter("@d", demande.Id));
        return ($"{facture.Message()} ; {edition}", [.. facture.Traces(idClientCree)], null);
    }
}
