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
/// CONTROLES, avant toute ecriture, chaque pli refuse sur sa ligne en rouge (IssueGeste.Ligne) :
///   1. au moins un pli : « Vous devez sélectionner au moins un dossier à traiter. » (:174-176) ;
///   2. le pli est encore a valider (la recherche du lecteur, relue dans la transaction pour ce pli et cette diligence) ;
///   3. il se coche dans RIG v2 (LecteurRetourNotificationDemat.Pli.Erreur : exercice SDCA, affaire retiree du role, solution vide) ;
///   4. NPAI : refuse, voir NON REPRIS.
/// CE QUI S'ECRIT, par pli :
///   - v2.DEMANDE : la demande du retour, « LRAR <modalite> <numero> » (eTypeReceptionLrar, Description), numero indicatif = le numero de
///     role d'une injonction, sinon le numero de gestion, numeros « pli;gestion[;role] », le dossier, validee (createDemande puis
///     node.Demande.Cloturer("V"), :300) -- avec son arrivee et sa ligne du rapport general (RelancesRsurv.DemandeAsync). Son processus est
///     RETOURLRAR, celui de la DLL (ProcessusEtFonctionnalite de PROC_RETOURLRAR), pas le code du menu : mesure dans RIG_DEV le
///     04/12/2026, les 7 436 demandes « LRAR ... » sont RETOURLRAR (« LRAR NPAI EDT0004408950 », 2026OP00990,
///     « EDT0004408950;2020B00454;2026OP00990 », V) ;
///   - v2.LRAR_INFOS : LRARI_DATE_VALIDATION_RIG = maintenant, date et modalite de reception relues (:215-226) ; LRARI_SLN_CITATION = 1 pour
///     une solution « Citation » (:276-278) ;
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
/// NON REPRIS (nomme, refuse en rouge) : le NPAI -- retrait du role par ordonnance ou par mention (Instance.TraitementModaliteRetraitDeRole,
/// sa decision et ses editions), mention d'office de cessation d'activite CES40 (une formalite d'office : action RCS, mention, etablissements
/// fermes, liasse EDI CFE), et leurs factures (GenererFacture, GenererFactureMOF) ; le renvoi manuel d'un pli perdu (clic droit,
/// TreeViewInstancesInjonction.ValiderLrarEnCoursEvent) ; le changement de modalite a la main (FT 622, LRARI_UTIL_MODIF) : la V3 valide la
/// modalite que La Poste a donnee ; les editions de la validation (GenererLesEditions : retrait du role). Le NPAI part au LOT 31 du
/// plan-0b5d53ce (decision du chef, 04/12/2026) : 178 des 589 plis a valider de RIG_DEV (30 %, mesure le 04/12/2026).
/// PREUVE SUR UNE COPIE DE DEV A PLIS RIG_DEV (04/12/2026 ; la copie du 01/12 n'en avait aucun, d'ou les cas de DonneesDev.Elargissement) :
/// EDT0004398040 (CAIRN GROUP, recu, injonction 2026OP00640) valide en D2633800001 « LRAR Réception EDT0004398040 », RETOURNOT ajoute,
/// l'INJLIMITE existante gardee -- ce que RIG v2 a ecrit pour son jumeau EDT0004398044 (meme dossier, D2609200030, 02/04/2026).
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
    internal const string NpaiNonRepris = "NPAI : le retrait du rôle et la mention d'office de cessation d'activité ne sont pas encore repris par RIG v3 : décochez la ligne.";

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

        // 2 a 4. Chaque pli coche, relu dans la transaction.
        var plis = new List<Pli>();
        var erreurs = new List<ChampEnErreur>();
        foreach (var id in ids)
        {
            var separation = id.LastIndexOf(':');
            Pli? pli = null;
            if (separation > 0 && int.TryParse(id[(separation + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var diligence))
                pli = await PliAsync(geste, id[..separation], diligence, ct);
            if (pli is null) erreurs.Add(IssueGeste.Ligne(id, PlusAValider));
            else if (pli.Erreur is { } erreur) erreurs.Add(IssueGeste.Ligne(id, erreur));
            else if (pli.TypeDate == "NPAI") erreurs.Add(IssueGeste.Ligne(id, NpaiNonRepris));
            else plis.Add(pli);
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);

        var codeRetour = await FacturationV2.ReglageAsync(geste, "SURV_CEP_RETOUR_NOTIFICATION", ct) is { Length: > 0 } cr ? cr : "RETOURNOT";
        var codeLimite = await FacturationV2.ReglageAsync(geste, "SURV_CEP_DT_LIMITE_DEPOT", ct) is { Length: > 0 } cl ? cl : "INJLIMITE";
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

            // Le pli.
            var citation = p.Solution == "Citation";
            await geste.EcrireAsync($"""
                UPDATE v2.LRAR_INFOS SET LRARI_DATE_VALIDATION_RIG = @quand, LRARI_DATE_RECEPTION = @d, LRARI_TYPE_DATE = @t{(citation ? ", LRARI_SLN_CITATION = 1" : "")}
                WHERE LRARI_NUM_LRAR = @n
                """, ct, new SqlParameter("@quand", geste.Maintenant), new SqlParameter("@d", p.DateReception), new SqlParameter("@t", p.TypeDate),
                new SqlParameter("@n", p.Numero));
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
                new { Modalite = p.TypeDate, Date = FormeLigne.Date(p.DateReception), Valide = false },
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

    /// <summary>L'instance a deja un evenement de date limite de depot (« s'il existe deja un INJLIMITE c'est que l'injonction a ete generee
    /// avec la saisie manuelle de cette date », :248-251).</summary>
    private static async Task<bool> LimiteAsync(GesteEnCours geste, int instance, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c", ct,
            new SqlParameter("@i", instance), new SqlParameter("@c", code));
        return await r.ReadAsync(ct) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) > 0;
    }
}
