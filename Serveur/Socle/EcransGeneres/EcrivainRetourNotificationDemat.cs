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
/// dont 7 en NPAI (refuses ici, NON REPRIS) et 9 vers les autres modalites.
/// fix-ok: geste manquant, pas un correctif a l'aveugle -- objection du controle final du 04/12/2026 : FT 622 (OPE_RETOURLRAR_SURVEILLANCES
/// .cs:219-221) n'etait pas repris alors que RIG_DEV s'en sert (16 plis en 2026, requete sur LRAR_INFOS.LRARI_UTIL_MODIF) ; les retouches
/// de ce fichier pour ce geste sont l'en-tete, la saisie et l'ecriture de LRARI_UTIL_MODIF.
/// CONTROLES, avant toute ecriture, chaque pli refuse sur sa ligne en rouge (IssueGeste.Ligne) :
///   1. au moins un pli : « Vous devez sélectionner au moins un dossier à traiter. » (:174-176) ;
///   2. la modalite saisie est une des sept de la liste (sinon le champ « Modalité de réception » en rouge) ;
///   3. le pli est encore a valider (la recherche du lecteur, relue dans la transaction pour ce pli et cette diligence) ;
///   4. il se coche dans RIG v2 (LecteurRetourNotificationDemat.Pli.Erreur, avec la modalite choisie : exercice SDCA, affaire retiree du
///      role, solution vide) ;
///   5. NPAI (de La Poste ou choisi) : refuse, voir NON REPRIS.
/// CE QUI S'ECRIT, par pli :
///   - v2.DEMANDE : la demande du retour, « LRAR <modalite> <numero> » (eTypeReceptionLrar, Description), numero indicatif = le numero de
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
/// Trace : famille « affaire », « a modifie », le pli avant et apres.
/// NPAI d'une SURVEILLANCE sans injonction (S123-125, et « incomplet » ou « non reclame » de la meme nature : EstRetourAssimileNpai,
/// NodeRetourLRAR.cs:66-72) : la mention d'office de cessation CES40 s'ECRIT si le dossier n'a ni mention CES40 diffusable ni date de
/// cessation (Surveillances.CanGenererMentionCessation, Surveillances.cs:436-439 ; doitGenererMentionSurDossier, OPE:366-373), par
/// FormaliteOfficeV2 (EcrivainRadiationsOffice.cs), avec la demande MOF fille « NPAI - Mention d'office » validee. Le pli d'un dossier qui
/// porte deja la CES40 ou la cessation se valide comme un retour ordinaire, sans mention ni demande, comme RIG v2. Banc :
/// PROC_RNSURVDEMAT.gestes (2C1400000005 : la CES40 ecrite sur 1400405) et Jeux/Apres (2C1400000010 sur 1400408, CES40 deja diffusable).
/// NON REPRIS (nomme, refuse en rouge, rien n'est ecrit pour le pli) :
///   - le NPAI d'une INJONCTION (instance) : le retrait du role par ordonnance ou par mention (Instance.TraitementModaliteRetraitDeRole,
///     Instance.cs:4934 ; OPE_RETOURLRAR_SURVEILLANCES.cs:308-328), la mention CES40 selon la nature (DLGPA_NPAI), et la facture (GenererFacture, :87-130) ;
///   - la facture MOF d'une nature qui facture sa mention (FacturerMofNpai = 1, Surveillances.GenererFactureMentionCessation,
///     Surveillances.cs:511-528) : refusee en rouge tant qu'elle n'est pas reprise, et la mention CES40 n'est alors pas ecrite non plus.
/// Le client divers existe (FacturationV2.ClientDiversAsync). Les editions de la validation (GenererLesEditions) restent a reprendre.
/// Le NPAI part au LOT 31 du plan-0b5d53ce (decision du chef, 04/12/2026) : 178 des 589 plis a valider de RIG_DEV
/// (30 %, mesure le 04/12/2026). Le renvoi manuel d'un pli perdu (clic droit « Renvoyer le pli perdu », FT 926,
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
    /// <summary>NPAI d'une injonction (instance) : le retrait du rôle, la mention CES40 selon la nature, et leurs factures (OPE_RETOURLRAR_SURVEILLANCES.cs:308-328).</summary>
    internal const string NpaiInjonctionNonRepris = "NPAI d'une injonction : le retrait du rôle (par ordonnance ou par mention), la mention d'office CES40 selon la nature et leurs factures ne sont pas encore repris par RIG v3 : décochez la ligne.";
    /// <summary>NPAI d'une surveillance dont la nature facture sa mention d'office (FacturerMofNpai = 1, Surveillances.cs:511-528) : la facture MOF
    /// au client divers n'est pas encore reprise. RIG v2 l'ecrit avec la mention : la mention CES40 n'est donc pas ecrite non plus.</summary>
    internal const string FactureMofNonReprise = "NPAI : la facture MOF de la mention d'office CES40 (nature qui facture son NPAI) n'est pas encore reprise par RIG v3 : décochez la ligne.";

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

        // 3 a 5. Chaque pli coche, relu dans la transaction, avec la modalite choisie.
        var plis = new List<Pli>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            var separation = id.LastIndexOf(':');
            Pli? pli = null;
            if (separation > 0 && int.TryParse(id[(separation + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var diligence))
                pli = await PliAsync(geste, id[..separation], diligence, ct);
            if (pli is not null && modalite is not null && modalite != pli.TypeDate) pli = await ChangerModaliteAsync(geste, pli, modalite, ct);
            if (pli is null) erreurs.Add(IssueGeste.Ligne(id, PlusAValider));
            else if (pli.Erreur is { } erreur) erreurs.Add(IssueGeste.Ligne(id, erreur));
            // fix-ok: NPAI d'une surveillance refuse a tort : RIG ecrit la mention CES40 (OPE_RETOURLRAR_SURVEILLANCES.cs:347-363), FormaliteOfficeV2.
            else if (pli.Injonction && EstNpai(pli)) erreurs.Add(IssueGeste.Ligne(id, NpaiInjonctionNonRepris));
            else if (!pli.Injonction && EstNpai(pli) && await MentionCessationAFaireAsync(geste, pli.IdDossier, ct)
                     && await FactureMofRequiseAsync(geste, pli.Nature, ct))
                erreurs.Add(IssueGeste.Ligne(id, FactureMofNonReprise));
            else plis.Add(pli);
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var codeRetour = await FacturationV2.ReglageAsync(geste, "SURV_CEP_RETOUR_NOTIFICATION", ct) is { Length: > 0 } cr ? cr : "RETOURNOT";
        var codeLimite = await FacturationV2.ReglageAsync(geste, "SURV_CEP_DT_LIMITE_DEPOT", ct) is { Length: > 0 } cl ? cl : "INJLIMITE";
        var auteur = plis.Any(p => p.ModaliteInitiale is not null) ? await NomPrenomAbregeAsync(geste, ct) : "";
        var messages = new List<string>();
        var traces = new List<TraceGeste>();
        foreach (var p in plis)
        {
            var dit = new List<string>();
            // La demande du retour, validee.
            var numeros = $"{p.Numero};{p.NumeroGestion}" + (p.Injonction ? $";{p.Role}" : "");
            var (idDemande, numeroDemande, refus) = await RelancesRsurv.DemandeAsync(geste, p.IdDossier, $"LRAR {Description(p.TypeDate)} {p.Numero}",
                p.Injonction ? p.Role : p.NumeroGestion, null, null, null, ct, ProcessusDemande);
            if (idDemande is null) return IssueGeste.Refuser(refus ?? "Numérotation DMD : aucun numéro donné. Rien n'est enregistré.");
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = LEFT(@n, 128) WHERE DMND_ID_DMND = @id", ct,
                new SqlParameter("@n", numeros), new SqlParameter("@id", idDemande));

            // Le pli, et la modalite changee a la main (FT 622, :219-221).
            var citation = p.Solution == "Citation";
            var changee = p.ModaliteInitiale is { } initiale
                ? $"Modifié par {auteur} le {geste.Maintenant.ToString(Francais)}. Valeur initiale: {initiale}" : null;
            await geste.EcrireAsync($"""
                UPDATE v2.LRAR_INFOS SET LRARI_DATE_VALIDATION_RIG = @quand, LRARI_DATE_RECEPTION = @d, LRARI_TYPE_DATE = @t{(citation ? ", LRARI_SLN_CITATION = 1" : "")}{(changee is null ? "" : ", LRARI_UTIL_MODIF = @modif")}
                WHERE LRARI_NUM_LRAR = @n
                """, ct, new SqlParameter("@quand", geste.Maintenant), new SqlParameter("@d", p.DateReception), new SqlParameter("@t", p.TypeDate),
                new SqlParameter("@n", p.Numero), new SqlParameter("@modif", (object?)changee ?? DBNull.Value));
            if (p.ModaliteInitiale is { } avant) dit.Add($"modalité changée de « {Description(avant)} » en « {Description(p.TypeDate)} »");
            if (!p.Injonction && EstNpai(p) && await MentionCessationAFaireAsync(geste, p.IdDossier, ct))
            {
                // La mention d'office de cessation CES40 et sa formalite, avec la demande MOF fille (OPE_RETOURLRAR_SURVEILLANCES.cs:347-363).
                var dossier = await FormaliteOfficeV2.DossierAsync(geste, p.IdDossier, ct);
                if (dossier is null) return IssueGeste.Refuser($"Dossier {p.NumeroGestion} introuvable : la mention CES40 n'est pas écrite. Rien n'est enregistré.");
                var (ecrite, refusCes40) = await FormaliteOfficeV2.CesseAsync(geste, dossier, p.DateReception, idDemande.Value, $"{p.Numero};{p.NumeroGestion}", ct);
                if (ecrite is null) return IssueGeste.Refuser(refusCes40 ?? "La mention CES40 n'a pas pu être écrite. Rien n'est enregistré.");
                dit.Add($"mention d'office de cessation CES40 (formalité {ecrite.Chrono}), demande MOF {ecrite.NumeroDemande}");
            }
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
                    UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_TEXTE = @texte{(limiteDeja ? "" : ", EVNPR_SIGNIF_A_PERSONNE = 1")} WHERE EVNPR_ID_EVNPR = @id
                    """, ct, new SqlParameter("@texte", p.Reception), new SqlParameter("@id", retour.IdSurvenu));
                dit.Add($"évènement {codeRetour} de l'instance {p.Role}");
                if (!limiteDeja)
                {
                    var limite = p.DateReception.Date.AddMonths(1);
                    idLimite = await EvenementsProcedureV2.FuturAsync(geste, instance, codeLimite, retour.NumeroSource, limite, ct);
                    dit.Add($"date limite de dépôt {codeLimite} au {FormeLigne.Date(limite)}");
                }
                if (citation) dit.Add("citation notée sur le pli");
            }
            else if (p.TypeDate == "RECEPTION" && p.Nature == "S123-125")
            {
                // CloreDiligence, sans injonction.
                await geste.EcrireAsync("""
                    UPDATE v2.RELANCE_RCS SET RLCRC_FACTURE = 1 WHERE RLCRC_ID_DLGRC = @g AND ISNULL(RLCRC_FACTURE, 0) = 0 AND RLCRC_ID_INSTN IS NULL
                    """, ct, new SqlParameter("@g", p.IdDiligence));
                await geste.EcrireAsync("""
                    UPDATE v2.DILIGENCE_RCS SET DLGRC_DATE_REGULARISATION = @quand, DLGRC_ETAT_DILIGENCE = '9' WHERE DLGRC_ID_DLGRC = @g
                    """, ct, new SqlParameter("@quand", geste.Maintenant), new SqlParameter("@g", p.IdDiligence));
                dit.Add("surveillance S123-125 close régularisée");
            }
            messages.Add($"Pli {p.Numero} ({p.Reception}) validé, demande {numeroDemande}" + (dit.Count > 0 ? " : " + string.Join(", ", dit) : "") + ".");
            traces.Add(new TraceGeste("affaire", $"le retour de notification du recommandé {p.Numero}", p.Numero, "a modifie",
                new { Modalite = p.ModaliteInitiale ?? p.TypeDate, Date = FormeLigne.Date(p.DateReception), Valide = false },
                new { Modalite = p.TypeDate, Date = FormeLigne.Date(p.DateReception), Valide = true, Solution = p.Solution, Demande = numeroDemande,
                      EvenementRetour = idRetour, DateLimite = idLimite }));
        }
        return IssueGeste.Ecrit(string.Join(" ", messages), [.. plis.Select(p => p.Id)], [.. traces]);
    }

    private static readonly string PliSql = PlisSql.Replace("/*pli*/", "AND li.LRARI_NUM_LRAR = @numero AND g.DLGRC_ID_DLGRC = @diligence", StringComparison.Ordinal);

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
        await using (var r = await geste.LireAsync("SELECT PRMLI_LIBELLE, PRMLI_A_GERER FROM v2.PARAM_LRAR_INFOS WHERE PRMLI_CODE = @c", ct,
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

    /// <summary>Un pli assimile a un NPAI (EstRetourAssimileNpai, NodeRetourLRAR.cs:66-72) : le NPAI, et pour une surveillance S123-125 le
    /// « incomplet » et le « non réclamé » (sans remise, :70-71).</summary>
    internal static bool EstNpai(Pli p) => p.TypeDate == "NPAI" || ((p.TypeDate is "INCOMPLET" or "NON_RECLAME") && p.Nature == "S123-125");

    /// <summary>Vrai si la nature facture sa mention d'office : FacturerMofNpai (NatureDiligence.parametre.cs:334-341) vaut « 1 ». Lu comme le
    /// lecteur des plis le fait (critere metier, sans numero d'ordre).</summary>
    private static async Task<bool> FactureMofRequiseAsync(GesteEnCours geste, string nature, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) q.NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM AS q
            WHERE q.NADIP_NATURE_DILIGENCE = @nature AND q.NADIP_CODE_PARAM = 'FacturerMofNpai' AND q.NADIP_TYPE_PARAM = 'CritereMetier'
              AND q.NADIP_NUM_ORDRE IS NULL
            ORDER BY q.NADIP_ID_NADIP
            """, ct, new SqlParameter("@nature", nature));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0) == "1";
    }

    /// <summary>Vrai si la formalite d'office de cessation CES40 reste a faire sur ce dossier : ni date de cessation, ni mention CES40
    /// diffusable (Surveillances.CanGenererMentionCessation, Surveillances.cs:436-439 ; HasMentionCessationCES40Diffusable, DossierRCS.cs:2061).
    /// Un dossier introuvable compte comme « a faire » : le refus est la seule issue sure.</summary>
    private static async Task<bool> MentionCessationAFaireAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT CASE WHEN d.DateCessation IS NULL AND NOT EXISTS (SELECT 1 FROM v2.MENTION_OBSERVATION AS m
                WHERE m.MNTOB_ID_DSRCS = d.Id AND m.MNTOB_CODE_MENTION = 'CES40' AND m.MNTOB_DIFFUSABLE = 1) THEN 1 ELSE 0 END
            FROM rec.DossierRcs AS d WHERE d.Id = @dossier
            """, ct, new SqlParameter("@dossier", idDossier));
        return !await r.ReadAsync(ct) || Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>L'instance a deja un evenement de date limite de depot (« s'il existe deja un INJLIMITE c'est que l'injonction a ete generee
    /// avec la saisie manuelle de cette date », :248-251).</summary>
    private static async Task<bool> LimiteAsync(GesteEnCours geste, int instance, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c", ct,
            new SqlParameter("@i", instance), new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) > 0;
    }
}
