using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurRetourNotificationDemat;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Retour de notification démat » (PROC_RNSURVDEMAT) : « Valider » enregistre le retour de chaque pli coche, comme RIG v2. La liste et
/// la solution de chaque pli : LecteurRetourNotificationDemat.cs. Mode d'emploi : EcrivainEcran.cs. Lot 14 du plan-0b5d53ce (04/12/2026).
///
/// SOURCE (ancien RIG) : PROC_RETOURLRAR, etape ETP_RETOURLRAR_SURVEILLANCES (DEMAT_SURVEILLANCES=1) --
/// OPE_RETOURLRAR_SURVEILLANCES.cs : Verifier (:173-186), DoPreparationObjetsBeforeOperation et createDemande (:382-403, :640-649),
/// SauveUnitaire (:192-304), et DiligenceRcs.CloreDiligence (RigMetier\Surveillances\DiligenceRcs.cs:447-541).
/// LE CHANGEMENT DE MODALITE A LA MAIN (FT 622) : RIG v2 laisse l'agent changer la modalite d'un pli dans sa liste deroulante
/// (TreeViewInstancesInjonction.Designer.cs:235-255, sept modalites ; la racine « Liste des LRAR » la change pour tous,
/// TreeViewInstancesInjonction.cs:355-379) et en recalcule la solution (SetSolution, :381-431). Ici : la saisie de l'action « Modalité de
/// réception » (vide : celle de La Poste), pour tous les plis coches -- un pli seul en le cochant seul, ou par lot. Le pli se valide avec
/// la modalite choisie (sa solution, son libelle et son « a gerer » de PARAM_LRAR_INFOS, :207-211), et LRARI_UTIL_MODIF dit « Modifié
/// par <NOM Prenom (abrege)> le <date heure>. Valeur initiale: <modalite de La Poste> » (:219-221 ; Utilisateur.NomPrenomAbrege,
/// RigMetier\Habilitation\Utilisateur.cs:104, ici le compte de l'agent, soc.Compte). Mesure dans RIG_DEV le 04/12/2026 : 16 plis des
/// surveillances changes a la main en 2026 (« Modifié par SEIVE Hugo (hugo.seive) le 07/04/2026 15:36:55. Valeur initiale: RECEPTION »),
/// dont 7 en NPAI et 9 vers les autres modalites.
/// fix-ok: geste manquant, pas un correctif a l'aveugle -- objection du controle final du 04/12/2026 : FT 622 (OPE_RETOURLRAR_SURVEILLANCES
/// .cs:219-221) n'etait pas repris alors que RIG_DEV s'en sert (16 plis en 2026, requete sur LRAR_INFOS.LRARI_UTIL_MODIF) ; les retouches
/// de ce fichier pour ce geste sont l'en-tete, la saisie et l'ecriture de LRARI_UTIL_MODIF.
/// CONTROLES, avant toute ecriture, chaque pli refuse sur sa ligne en rouge (IssueGeste.Ligne) :
///   1. au moins un pli : « Vous devez sélectionner au moins un dossier à traiter. » (:174-176) ;
///   2. la modalite saisie est une des sept de la liste (sinon le champ « Modalité de réception » en rouge) ;
///   3. le pli est encore a valider (la recherche du lecteur, relue dans la transaction pour ce pli et cette diligence) ;
///   4. il se coche dans RIG v2 (LecteurRetourNotificationDemat.Pli.Erreur, avec la modalite choisie : exercice SDCA, affaire retiree du
///      role, solution vide) ;
///   5. un NPAI (de La Poste ou choisi, ou le retour assimile d'une S123-125) : le dossier existe ; pour une injonction, le reglage de
///      retrait du role NPAI de la nature (RegularisationInjonctionV2.PreparerNpaiAsync) ; la formalite CES40 peut s'ecrire
///      (FormaliteOfficeV2.ControlerAsync : ses tables, le code mention CES40, le greffe signataire).
/// CE QUI S'ECRIT, par pli :
///   - rcs.Demande : la demande du retour, « LRAR <modalite> <numero> » (eTypeReceptionLrar, Description), numero indicatif = le numero de
///     role d'une injonction, sinon le numero de gestion, numeros « pli;gestion[;role] », le dossier, validee (createDemande puis
///     node.Demande.Cloturer("V"), :300) -- avec son arrivee et sa ligne du rapport general (RelancesRsurv.DemandeAsync). Son processus est
///     RETOURLRAR, celui de la DLL (ProcessusEtFonctionnalite de PROC_RETOURLRAR), pas le code du menu : mesure dans RIG_DEV le
///     04/12/2026, les 7 436 demandes « LRAR ... » sont RETOURLRAR (« LRAR NPAI EDT0004408950 », 2026OP00990,
///     « EDT0004408950;2020B00454;2026OP00990 », V) ;
///   - v2.LRAR_INFOS : LRARI_DATE_VALIDATION_RIG = maintenant, date et modalite de reception relues ou choisies (:215-226),
///     LRARI_UTIL_MODIF pour une modalite changee (ci-dessus) ; LRARI_SLN_CITATION = 1 pour une solution « Citation » (:276-278) ;
///   - une modalite « pas a gerer » (PARAM_LRAR_INFOS.PRMLI_A_GERER = 0) remet en emission les demandes d'edition du pli (:228-238) :
///     DMNED_DATE_PRE_EMISSION 01/01/1900, DMNED_NUM_GROUPE et DMNED_LOT vides, DMNED_PHASE_TRAITEMENT « E » ;
///   - une INJONCTION (gestion INJ, :242-280) : l'evenement survenu de retour de notification (reglage SURV_CEP_RETOUR_NOTIFICATION, RETOURNOT
///     par defaut : Surveillances.GetCodeEveProRetourNotification) sur l'instance, a la date de reception, avec son futur lie
///     (AddEvenementProcedureSurvenu cree le futur du code, EvenementsProcedureV2.SurvenuAsync) et le texte « <modalite> <date> » ; a
///     reception, si l'instance n'a pas d'evenement de date limite de depot (reglage SURV_CEP_DT_LIMITE_DEPOT, INJLIMITE par defaut),
///     EVNPR_SIGNIF_A_PERSONNE = 1 et la date limite de depot future, a un mois de la reception, liee au retour (:247-254) ;
///   - une surveillance R123-125 recue (:282-285, CloreDiligence) : les relances non facturees hors injonction passent facturees
///     (RLCRC_FACTURE = 1), la diligence close regularisee (DLGRC_DATE_REGULARISATION = maintenant, DLGRC_ETAT_DILIGENCE « 9 »).
///   - LE NPAI (lot 43 du plan-0b5d53ce, 11/12/2026, conv-750), et le retour « Incomplet » ou « Non reclame » d'une S123-125 que RIG v2 traite
///     comme lui (NodeRetourLRAR.EstRetourAssimileNpai, NodeRetourLRAR.cs:66-72) :
///     . LA MENTION D'OFFICE DE CESSATION CES40 (doitGenererMentionSurDossier, :363-373 : une injonction au parametre DLGPA_NPAI
///       « MENTION » et a TraitementNpai « MENTION », :313 ; le dossier sans CES40 diffusable ni date de cessation, Surveillances
///       .CanGenererMentionCessation, Surveillances.cs:436-439 ; une seule par dossier dans le lot) : la demande MOF « NPAI - Mention
///       d'office » fille de la demande du retour, numeros « pli;gestion[;role] » (createDemandeMentionCessation, :652-658), la formalite
///       d'office a la date de reception (Demande.CreerFormaliteOfficeRcs, Demande.cs:1216), le dossier en cessation, ses etablissements
///       fermes, sa facture 203/204 (FacturerMofNpai) et ses editions -- FormaliteOfficeV2.MentionCessationAsync ;
///     . pour une INJONCTION, ensuite (l'ordre des ecritures de RIG v2 : la mention et sa facture, puis l'instance) : le retrait du role
///       (Instance.TraitementModaliteRetraitDeRole, Instance.cs:4934-4951, origine NPAI : l'evenement RetraitRoleMentionNPAI survenu ou
///       l'ordonnance RetraitRoleOrdoNPAI prevue a la reception, l'appel a venir classe « RET », la note « Retrait du rôle suite à retour
///       NPAI ») sans retrait deja fait (ExistRetraitDuRole), sa facture judiciaire au client des parties (GenererFacture, :87-130 : tarifee
///       pour une ordonnance ou DLGPA_TARIFER), les editions de l'evenement ou de l'ordonnance et, au mode de facturation « F » hors
///       ordonnance, la facture LOT2_FACTURE source INSTANCE (:494-512) -- RegularisationInjonctionV2.PreparerNpaiAsync et RetirerAsync ;
///     . le dossier qui porte deja sa CES40 diffusable : rien de plus que le retour, et l'avertissement de RIG v2 (« Il existe déjà une
///       mention 'CES40' sur le dossier ... en date du ..., il n'en sera pas créé une seconde. », Verifier :193-201).
/// Trace : famille « affaire », « a modifie », le pli avant et apres ; la mention CES40 et la facture, « a cree ».
/// NON REPRIS (nomme) : la liasse CFE XML de la mention (EdiCfeGeneration, DoAfterSauve :416-449 -- un generateur de RIG v2 ; le passage
/// CFE est ecrit avec son emission EDI) ; le NPAI « LRAR » (TraitementNpai LRAR, :515-517 : « todo » dans RIG v2, rien n'y est ecrit) ; la
/// demande MOF qu'une injonction a DLGPA_NPAI « MENTION » mais TraitementNpai autre cree sans la clore (:398-400) : la V3 ne la cree pas.
/// Banc : PROC_RNSURVDEMAT.gestes et Jeux/Apres/PROC_RNSURVDEMAT.gestes (NPAI d'injonction, NPAI d'une surveillance, S123-125 incomplet).
/// 178 des 589 plis a valider de RIG_DEV sont des NPAI (30 %, mesure le 04/12/2026).
/// PREUVE DU NPAI SUR UNE COPIE JETABLE DE LA COPIE DE DEV DE RIG_DEV (11/12/2026, conv-750) : EDT0004408386 (SDIVBE47-1, relance et
/// radiation, dossier 2019B00464), recu, change a la main en « NPAI » -- D2634500005 « NPAI - Mention d'office », MOF, V, indicatif
/// 2019B00464, numeros « EDT0004408386;2019B00464 », fille de D2634500004 « LRAR NPAI EDT0004408386 » (RETOURLRAR) ; action MOF 1/2 ;
/// inscription F26/009986 M, envoi INPI 0, sans etat INPI ; evenement CES40 a la date de reception ; mention CES40 diffusable, ordre 1, au
/// texte du jour ; passage CFE G / 0 / O, emission EDI, liaison = DMND_NUM_LIAISON ; info CFE : signataire et correspondance le greffe, la
/// meme adresse ; dossier « 2 », cessation au jour ; editions « Modification d'office au RCS », K-bis, « Bdx de num formalité » -- la
/// forme de D2609700004 de RIG_DEV (lot43-rigdev/resultats.txt Q3). Ecarts nommes : le texte de RIG_DEV a deux espaces avant « à compter »
/// (son code d'avril ; Demande.cs:1229-1235 aujourd'hui n'en met qu'un) ; DMNED_IMPRESSION a 0 dans RIG_DEV apres le passage de la file. Le renvoi manuel d'un pli perdu (clic droit « Renvoyer le pli perdu », FT 926,
/// TreeViewInstancesInjonction.cs:104-108, pour une nature au parametre RenvoiPliPerduManuel) : sans usage dans RIG_DEV (mesure le
/// 04/12/2026 : RenvoiPliPerduManuel pose sur aucune nature, aucun pli des surveillances renvoye, LRARI_NUM_LRAR_RENVOYE vide).
/// PREUVE SUR DEUX COPIES DE DEV A PLIS RIG_DEV, refaites chacune a neuf le 04/12/2026 (la copie du 01/12 n'en avait aucun, d'ou les cas
/// de DonneesDev.Elargissement) :
///   - 1re copie : EDT0004398040 (CAIRN GROUP, recu, injonction 2026OP00640) valide en D2633800001 « LRAR Réception EDT0004398040 »,
///     RETOURNOT ajoute, l'INJLIMITE existante gardee -- ce que RIG v2 a ecrit pour son jumeau EDT0004398044 (meme dossier, D2609200030) ;
///   - 2e copie, modalite changee a la main : EDT0004398124 « Réception » -> « Refusé » en D2633800001 (citation, RETOURNOT au 16/03/2026,
///     instance 2026OP00661), la forme de RIG v2 pour EDT0004397938 (D2609700038, « Refusé », citation 1, LRARI_UTIL_MODIF « Modifié par
///     SEIVE Hugo (hugo.seive) le 07/04/2026 15:36:55. Valeur initiale: RECEPTION ») ; puis, depuis l'ecran, EDT0004398040 « Réception » ->
///     « Pli perdu » en D2633800002 (citation, RETOURNOT de 2026OP00640), le pli relu ensuite absent de la liste (38 plis restants).
/// </summary>
internal sealed class EcrivainRetourNotificationDemat : IEcrivainEcran
{
    public string Procedure => "PROC_RNSURVDEMAT";

    public string Ecran => "Retour de notification démat";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    /// <summary>Le processus de la demande du retour (en tete : RETOURLRAR, mesure dans RIG_DEV).</summary>
    internal const string ProcessusDemande = "RETOURLRAR";

    internal const string AucunPli = "Vous devez sélectionner au moins un dossier à traiter.";
    internal const string PlusAValider = "Ce recommandé n'est plus à valider : il est déjà validé, ou ce n'est pas une notification démat d'une surveillance.";

    /// <summary>La saisie de l'action : la modalite choisie a la main a la place de celle de La Poste (vide : celle de La Poste).</summary>
    internal const string ModaliteSaisie = "Modalité de réception";

    /// <summary>Les modalites de la liste deroulante de RIG v2 (TreeViewInstancesInjonction.Designer.cs:246-254), dans son ordre.</summary>
    internal static readonly string[] Modalites = ["RECEPTION", "NPAI", "NON_RECLAME", "REFUSE", "INCOMPLET", "PLI_PERDU", "PAS_ENVOYE"];

    internal static string ModaliteInconnue(string saisie)
        => $"« {saisie} » n'est pas une modalité de réception : {string.Join(", ", Modalites.Select(Description))}.";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>La description de la modalite (eTypeReceptionLrar, RigMetier\Edition\eTypeReceptionLrar.cs), au mot pres.</summary>
    internal static string Description(string typeDate) => typeDate switch
    {
        "RECEPTION" => "Réception", "NPAI" => "NPAI", "NON_RECLAME" => "Non réclamé", "REFUSE" => "Refusé", "INCOMPLET" => "Incomplet",
        "PLI_PERDU" => "Pli perdu", "PAS_ENVOYE" => "Pli non envoyé", _ => "Type de retour inconnu",
    };

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var ids = geste.Demande.Ids.Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return IssueGeste.Refuser(AucunPli);

        // 2. La modalite choisie a la main, une des sept de la liste.
        string? modalite = null;
        if (geste.Demande.Valeurs.TryGetValue(ModaliteSaisie, out var saisie) && saisie.Trim() is { Length: > 0 } choisie)
        {
            modalite = Array.Find(Modalites, m => Description(m) == choisie);
            if (modalite is null) return IssueGeste.Refuser(new ChampEnErreur(ModaliteSaisie, ModaliteInconnue(choisie)));
        }

        // 3 a 5. Chaque pli coche, relu dans la transaction, avec la modalite choisie ; le NPAI prepare (lecture seule).
        var plis = new List<Pli>();
        var npais = new Dictionary<string, Npai>(StringComparer.Ordinal);
        var cessations = new HashSet<int>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            var separation = id.LastIndexOf(':');
            Pli? pli = null;
            if (separation > 0 && int.TryParse(id[(separation + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var diligence))
                pli = await PliAsync(geste, id[..separation], diligence, ct);
            if (pli is not null && modalite is not null && modalite != pli.TypeDate) pli = await ChangerModaliteAsync(geste, pli, modalite, ct);
            if (pli is null) { erreurs.Add(IssueGeste.Ligne(id, PlusAValider)); continue; }
            if (pli.Erreur is { } erreur) { erreurs.Add(IssueGeste.Ligne(id, erreur)); continue; }
            if (EstRetourAssimileNpai(pli))
            {
                var (npai, refusNpai) = await PreparerNpaiAsync(geste, pli, cessations, ct);
                if (npai is null) { erreurs.Add(IssueGeste.Ligne(id, refusNpai!)); continue; }
                npais[pli.Id] = npai;
            }
            plis.Add(pli);
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var codeRetour = await FacturationV2.ReglageAsync(geste, "SURV_CEP_RETOUR_NOTIFICATION", ct) is { Length: > 0 } cr ? cr : "RETOURNOT";
        var codeLimite = await FacturationV2.ReglageAsync(geste, "SURV_CEP_DT_LIMITE_DEPOT", ct) is { Length: > 0 } cl ? cl : "INJLIMITE";
        var auteur = plis.Any(p => p.ModaliteInitiale is not null) ? await NomPrenomAbregeAsync(geste, ct) : "";
        var messages = new List<string>();
        var traces = new List<TraceGeste>();
        var avertissements = new List<string>();
        foreach (var p in plis)
        {
            var dit = new List<string>();
            var npai = npais.GetValueOrDefault(p.Id);
            if (npai?.Avertissement is { } attention) avertissements.Add(attention);
            // La demande du retour, validee.
            var numeros = $"{p.Numero};{p.NumeroGestion}" + (p.Injonction ? $";{p.Role}" : "");
            var (idDemande, numeroDemande, refus) = await RelancesRsurv.DemandeAsync(geste, p.IdDossier, $"LRAR {Description(p.TypeDate)} {p.Numero}",
                p.Injonction ? p.Role : p.NumeroGestion, null, null, null, ct, ProcessusDemande);
            if (idDemande is null) return IssueGeste.Refuser(refus ?? "Numérotation DMD : aucun numéro donné. Rien n'est enregistré.");
            await geste.EcrireAsync("UPDATE rcs.Demande SET Numeros = LEFT(@n, 128) WHERE Id = @id", ct,
                new SqlParameter("@n", numeros), new SqlParameter("@id", idDemande));

            // Le pli, et la modalite changee a la main (FT 622, :219-221).
            var citation = p.Solution == "Citation";
            var changee = p.ModaliteInitiale is { } initiale
                ? $"Modifié par {auteur} le {geste.Maintenant.ToString(Francais)}. Valeur initiale: {initiale}" : null;
            await geste.EcrireAsync($"""
                UPDATE edi.LettreRecommandee SET DateValidation = @quand, DateRetour = @d, TypeRetour = @t{(citation ? ", EstCitation = 1" : "")}{(changee is null ? "" : ", ModifiePar = @modif")}
                WHERE Numero = @n AND TypeLettre IS NOT NULL
                """, ct, new SqlParameter("@quand", geste.Maintenant), new SqlParameter("@d", p.DateReception), new SqlParameter("@t", p.TypeDate),
                new SqlParameter("@n", p.Numero), new SqlParameter("@modif", (object?)changee ?? DBNull.Value));
            if (p.ModaliteInitiale is { } avant) dit.Add($"modalité changée de « {Description(avant)} » en « {Description(p.TypeDate)} »");
            if (!p.AGerer)
            {
                var remises = await geste.EcrireAsync("""
                    UPDATE v2.DEMANDE_EDITION SET DMNED_DATE_PRE_EMISSION = @jamais, DMNED_NUM_GROUPE = NULL, DMNED_PHASE_TRAITEMENT = 'E', DMNED_LOT = NULL
                    WHERE DMNED_NUM_LRAR = @n
                    """, ct, new SqlParameter("@jamais", new DateTime(1900, 1, 1)), new SqlParameter("@n", p.Numero));
                if (remises > 0) dit.Add($"{remises} demande{(remises > 1 ? "s" : "")} d'édition remise{(remises > 1 ? "s" : "")} en file d'émission");
            }

            int? idRetour = null, idLimite = null;
            if (p.Injonction && p.IdInstance is { } instance)
            {
                // Le retour de notification, et a reception la date limite de depot a un mois.
                var retour = await EvenementsProcedureV2.SurvenuAsync(geste, instance, codeRetour, p.DateReception, true, ct);
                idRetour = retour.IdSurvenu;
                var limiteDeja = p.TypeDate != "RECEPTION" || await LimiteAsync(geste, instance, codeLimite, ct);
                await geste.EcrireAsync($"""
                    UPDATE pcol.Evenement SET Texte = @texte{(limiteDeja ? "" : ", EstSignifieAPersonne = 1")} WHERE Id = @id
                    """, ct, new SqlParameter("@texte", p.Reception), new SqlParameter("@id", retour.IdSurvenu));
                dit.Add($"évènement {codeRetour} de l'instance {p.Role}");
                if (!limiteDeja)
                {
                    var limite = p.DateReception.Date.AddMonths(1);
                    idLimite = await EvenementsProcedureV2.FuturAsync(geste, instance, codeLimite, retour.NumeroSource, limite, ct);
                    dit.Add($"date limite de dépôt {codeLimite} au {FormeLigne.Date(limite)}");
                }
                if (citation) dit.Add("citation notée sur le pli");
                if (p.TypeDate == "NPAI" && npai is not null)
                {
                    // La mention CES40 (TraitementNpai « MENTION »), puis le retrait du role et sa facture (:308-328) ; ses editions (:463-512).
                    if (npai.Cessation)
                    {
                        var (cessation, refusCessation) = await CessationAsync(geste, p, npai, idDemande.Value, ct);
                        if (cessation is null) return IssueGeste.Refuser(refusCessation!);
                        dit.Add(cessation.Message);
                        traces.AddRange(cessation.Traces);
                    }
                    if (npai.Retrait is { } aRetirer)
                    {
                        var retrait = await RegularisationInjonctionV2.RetirerAsync(geste, aRetirer, idDemande.Value, numeroDemande!, p.DateReception, ct);
                        if (retrait.Refus is not null) return IssueGeste.Refuser(retrait.Refus);
                        dit.AddRange(retrait.Parties);
                        traces.AddRange(retrait.Traces);
                        var editions = retrait.Editions.ToList();
                        if (npai.Nature.ParType("ModeFactu", "CritereMetier")?.Trim() == "F" && retrait.Articles > 0
                            && aRetirer.Modalite != RegularisationInjonctionV2.Modalite.Ordonnance
                            && await FactureInstanceAsync(geste, idDemande.Value, instance, npai.Dossier, ct) is { } facture)
                            editions.Add(facture);
                        if (editions.Count > 0) dit.Add($"éditions : {string.Join(", ", editions)}");
                    }
                }
                // L'instance enregistree renumerote ses evenements (Instance.cs:484-506) : le retour passe avant la date limite, a venir. RIG_DEV : 2 638 retours sur 2 638 ont le rang 2 apres
                // une injonction et sa date limite, jamais le 3.
                await EvenementsProcedureV2.RenumeroterAsync(geste, instance, ct);
            }
            else if (npai is { Cessation: true })
            {
                // Le NPAI d'une surveillance, ou le retour assimile d'une S123-125 : la mention d'office de cessation CES40 (:341-356).
                var (cessation, refusCessation) = await CessationAsync(geste, p, npai, idDemande.Value, ct);
                if (cessation is null) return IssueGeste.Refuser(refusCessation!);
                dit.Add(cessation.Message);
                traces.AddRange(cessation.Traces);
            }
            else if (p.TypeDate == "RECEPTION" && p.Nature == "S123-125")
            {
                // CloreDiligence, sans injonction.
                await geste.EcrireAsync("""
                    UPDATE rcs.Relance SET EstFacturee = 1 WHERE IdDiligence = @g AND ISNULL(EstFacturee, 0) = 0 AND IdInstance IS NULL
                    """, ct, new SqlParameter("@g", p.IdDiligence));
                await geste.EcrireAsync("""
                    UPDATE rcs.Diligence SET DateRegularisation = @quand, EtatDiligence = '9' WHERE Id = @g
                    """, ct, new SqlParameter("@quand", geste.Maintenant), new SqlParameter("@g", p.IdDiligence));
                dit.Add("surveillance S123-125 close régularisée");
            }
            messages.Add($"Pli {p.Numero} ({p.Reception}) validé, demande {numeroDemande}" + (dit.Count > 0 ? " : " + string.Join(", ", dit) : "") + ".");
            traces.Add(new TraceGeste("affaire", $"le retour de notification du recommandé {p.Numero}", p.Numero, "a modifie",
                new { Modalite = p.ModaliteInitiale ?? p.TypeDate, Date = FormeLigne.Date(p.DateReception), Valide = false },
                new { Modalite = p.TypeDate, Date = FormeLigne.Date(p.DateReception), Valide = true, Solution = p.Solution, Demande = numeroDemande,
                      EvenementRetour = idRetour, DateLimite = idLimite }));
        }
        var issue = (IssueGeste.Fait)IssueGeste.Ecrit(string.Join(" ", messages) + (avertissements.Count > 0 ? " Attention : " + string.Join(" ", avertissements) : ""),
            [.. plis.Select(p => p.Id)], [.. traces]);
        return issue with { Avertissement = avertissements.Count > 0 };
    }

    /// <summary>Ce que le NPAI d'un pli fera, lu avant toute ecriture : la nature, le dossier, le retrait du role d'une injonction (null sans
    /// lui), la mention CES40 a creer, et l'avertissement de RIG v2 quand le dossier la porte deja.</summary>
    internal sealed record Npai(RechercheSurveillancesV2.Nature Nature, FormaliteOfficeV2.Dossier Dossier, RegularisationInjonctionV2.Preparation? Retrait,
        bool Cessation, string? Avertissement);

    /// <summary>
    /// La preparation du NPAI d'un pli (DoPreparationObjetsBeforeOperation, :382-403 ; Verifier, :187-201) : pour une injonction, le retrait
    /// du role sans retrait deja fait (ExtractCodeModaliteRetraitDeRole, codes NPAI) ; la mention CES40 si doitGenererMentionSurDossier
    /// (:363-373 : une injonction au parametre DLGPA_NPAI « MENTION », le dossier sans CES40 diffusable ni date de cessation, pas deja
    /// cree dans ce lot) -- et pour une injonction si TraitementNpai vaut « MENTION » (:313) ; ses controles (FormaliteOfficeV2.ControlerAsync).
    /// L'avertissement : une CES40 attendue (TraitementNpai « MENTION », relance et radiation, S123-125) que le dossier porte deja.
    /// </summary>
    private static async Task<(Npai? Npai, string? Refus)> PreparerNpaiAsync(GesteEnCours geste, Pli p, HashSet<int> cessations, CancellationToken ct)
    {
        var nature = await RechercheSurveillancesV2.NatureAsync(geste, p.Nature, ct);
        if (await FormaliteOfficeV2.DossierAsync(geste, p.IdDossier, ct) is not { } dossier)
            return (null, $"Le dossier {p.NumeroGestion} du pli n'existe plus dans la base du greffe : rien n'est enregistré.");
        RegularisationInjonctionV2.Preparation? retrait = null;
        if (p.Injonction && p.TypeDate == "NPAI" && p.IdInstance is { } instance)
        {
            var (prepare, refus) = await RegularisationInjonctionV2.PreparerNpaiAsync(geste, instance, p.IdDiligence, p.Nature, p.DateReception, ct);
            if (prepare is null) return (null, refus);
            retrait = prepare;
        }
        var (peut, existante) = await FormaliteOfficeV2.PeutRecevoirCessationAsync(geste, dossier, ct);
        var attendue = p.TraitementNpai == "MENTION" || p.Gestion == EcrivainConsoleSurveillances.GestionRelanceRadiation || p.Nature == "S123-125";
        var avertissement = attendue && existante is { } date ? FormaliteOfficeV2.Ces40Existante(dossier.Numero, date) : null;
        var cessation = peut && !cessations.Contains(dossier.Id)
                        && (!p.Injonction || (await NpaiDiligenceAsync(geste, p.IdDiligence, ct) == "MENTION" && p.TraitementNpai == "MENTION"));
        if (cessation)
        {
            if (await FormaliteOfficeV2.ControlerAsync(geste, FormaliteOfficeV2.CodeCessation, FormaliteOfficeV2.CodeCessation, ct) is { } refus)
                return (null, refus);
            cessations.Add(dossier.Id);
        }
        return (new Npai(nature, dossier, retrait, cessation, avertissement), null);
    }

    /// <summary>Le parametre NPAI de la diligence (DiligenceRcsParametre.DLGPA_NPAI, :366) ; vide sans lui.</summary>
    private static async Task<string> NpaiDiligenceAsync(GesteEnCours geste, int idDiligence, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste, "rcs.ParametreDiligence", ct)).Contains("Npai")) return "";
        return (await RelancesRsurv.Scalaire(geste, """
            SELECT p.Npai FROM rcs.Diligence AS g JOIN rcs.ParametreDiligence AS p ON p.Id = g.IdParametreDiligence WHERE g.Id = @d
            """, ct, new SqlParameter("@d", idDiligence)) as string)?.Trim() ?? "";
    }

    /// <summary>La mention d'office de cessation du pli (createDemandeMentionCessation, :652-658 : « NPAI - Mention d'office », numeros
    /// « pli;gestion[;role] », fille de la demande du retour ; GenererMentionCessation a la date de reception, sa facture MOF et ses
    /// editions : FormaliteOfficeV2.MentionCessationAsync).</summary>
    private static Task<(FormaliteOfficeV2.Cessation? Cessation, string? Refus)> CessationAsync(GesteEnCours geste, Pli p, Npai npai, int idDemande,
        CancellationToken ct)
        => FormaliteOfficeV2.MentionCessationAsync(geste, npai.Dossier, "NPAI - Mention d'office",
            $"{p.Numero};{p.NumeroGestion}" + (p.Injonction ? $";{p.Role}" : ""), idDemande, p.DateReception, npai.Nature, ct);

    /// <summary>La facture de l'instance (GenererLesEditions, :494-512) : LOT2_FACTURE « Facture » sur la demande du retour, source INSTANCE,
    /// non imprimee, au destinataire du dossier (le premier dirigeant d'une personne morale, l'inscrit sinon) ; null sans le parametre.</summary>
    private static async Task<string?> FactureInstanceAsync(GesteEnCours geste, int idDemande, int idInstance, FormaliteOfficeV2.Dossier d, CancellationToken ct)
    {
        if (await EditionsV2.ParametreAsync(geste, "LOT2_FACTURE", ct) is not { } parametre) return null;
        var source = await RelancesRsurv.Scalaire(geste, "SELECT NumeroSource AS INSTN_NUMERO_SOURCE FROM pcol.Instance WHERE Id = @i", ct,
            new SqlParameter("@i", idInstance)) as string;
        var destinataire = await DestinataireDossierV2.DestinataireAsync(geste, d.Id, d.AvecCivilite, d.PersonneMorale, ct);
        await EditionsV2.DemandeEditionAsync(geste, idDemande, parametre, "Facture", "INSTANCE", source, null, null, ct, new Dictionary<string, object?>
        {
            ["DMNED_IMPRESSION"] = false, ["DMNED_TYPE_GENERATION"] = "RIG_LOT_UN", ["DMNED_DESIGNATION_DESTINATAIRE"] = destinataire.Designation,
            ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = destinataire.Bloc,
        });
        return "Facture";
    }

    private static async Task<Pli?> PliAsync(GesteEnCours geste, string numero, int diligence, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(PliSql, ct, new SqlParameter("@numero", numero), new SqlParameter("@diligence", diligence));
        return await r.ReadAsync(ct) ? Pli.Lire(r) : null;
    }

    /// <summary>Le pli avec la modalite <paramref name="modalite"/> choisie a la main : son libelle et son « a gerer » de PARAM_LRAR_INFOS
    /// (RecupLibReception et GetPARAM_LRAR_INFOS sur node.TypeDate, :207-211 ; une modalite absente reste « a gerer », comme le lecteur),
    /// sa solution recalculee (Pli.Solution, SetSolution) et la modalite de La Poste gardee.</summary>
    private static async Task<Pli> ChangerModaliteAsync(GesteEnCours geste, Pli pli, string modalite, CancellationToken ct)
    {
        string libelle = "";
        var aGerer = true;
        await using (var r = await geste.LireAsync("SELECT Libelle AS PRMLI_LIBELLE, EstAGerer AS PRMLI_A_GERER FROM edi.TypeRetourRecommande WHERE Code = @c", ct,
                         new SqlParameter("@c", modalite)))
            if (await r.ReadAsync(ct))
            {
                libelle = FormeLigne.Texte(r, "PRMLI_LIBELLE");
                aGerer = r["PRMLI_A_GERER"] is not bool g || g;
            }
        return pli with { TypeDate = modalite, LibelleReception = libelle, AGerer = aGerer, ModaliteInitiale = pli.TypeDate };
    }

    /// <summary>Utilisateur.NomPrenomAbrege de l'agent (« NOM Prenom (abrege) », RigMetier\Habilitation\Utilisateur.cs:104) : son compte
    /// soc.Compte, repris de UTILISATEUR (Serveur/Recopie/FichesV3.cs:250-252 : Nom, Prenom, Abrege = UTLST_NOM, UTLST_PRENOM, UTLST_ABREGE).</summary>
    private static async Task<string> NomPrenomAbregeAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Nom, Prenom, Abrege FROM soc.Compte WHERE Id = @agent", ct, new SqlParameter("@agent", geste.Agent.Id));
        return await r.ReadAsync(ct)
            ? $"{FormeLigne.Texte(r, "Nom")} {FormeLigne.Texte(r, "Prenom")} ({FormeLigne.Texte(r, "Abrege")})"
            : geste.Agent.NomAffiche;
    }

    /// <summary>Vrai pour un NPAI, et pour le retour « Incomplet » ou « Non réclamé » d'une S123-125 : RIG v2 les traite comme un NPAI
    /// (NodeRetourLRAR.EstRetourAssimileNpai, NodeRetourLRAR.cs:66-72), donc avec sa mention d'office CES40, et pour une injonction avec
    /// le retrait du rôle.</summary>
    internal static bool EstRetourAssimileNpai(Pli pli)
        => pli.TypeDate == "NPAI" || (pli.Nature == "S123-125" && (pli.TypeDate == "INCOMPLET" || pli.TypeDate == "NON_RECLAME"));

    /// <summary>L'instance a deja un evenement de date limite de depot (« s'il existe deja un INJLIMITE c'est que l'injonction a ete generee
    /// avec la saisie manuelle de cette date », :248-251).</summary>
    private static async Task<bool> LimiteAsync(GesteEnCours geste, int instance, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM pcol.Evenement WHERE IdInstance = @i AND TypeEvenement = @c", ct,
            new SqlParameter("@i", instance), new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) > 0;
    }
}
