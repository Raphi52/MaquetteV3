using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA RECLAMATION ET LE REFUS D'UNE DEMANDE COMME RIG v2 (plan-0b5d53ce, lot 5, 03/12/2026) : l'etape « Réclamation ou refus » que les
/// procedures de depot partagent (etpReclamRefus). Premier utilisateur : EcrivainComptesAnnuels.cs (PROC_DCA) ; les depots d'actes, de
/// beneficiaires et les formalites ont la meme etape (lots 6, 7, 11, 12 : meme modele).
///
/// SOURCE (ancien RIG ; ETP_RECLAM_REFUS = D:\RigApplication\Source\RIG\DLL\EtapeRCS\Rig_Etape_Demande\ETP_RECLAM_REFUS ; RigMetier =
/// D:\RigApplication\Source\Outils\DLL\RigMetier) :
///   - l'agent choisit un MOTIF dans CODE_MOTIF (OPE_MOTIF_EVT.cboTypeMotif, OPE_MOTIF_EVT.cs:63) : son texte est d'office le libelle
///     developpe du code (R_CODEMOTIF_DEVELOPPE_EDIT, :134-142), modifiable ; un code « 9PAY... » exige le montant manquant (:144) ; la liste
///     ne propose que les motifs du processus (R_CODEMOTIF_DCA_RECL pour une reclamation, R_CODEMOTIF_DCA_REF pour un refus, lus dans RIG_DEV
///     le 03/12/2026 : 9LIB, INPMANQ, CONFI... ; INAUTRE, RQUESTION et WPS non utilisables en saisie) ;
///   - les boutons « Réclamer » et « Refuser » ne s'activent qu'avec un motif non survenu (ETP_RECLAM_REFUS.cs:443) ;
///   - a l'enregistrement (EvenementAttendu.Sauve, Demande\EvenementAttendu.cs:114-133) : l'EVENEMENT ATTENDU de la demande (EVNAT_ID_DMND),
///     cree a la premiere reclamation avec le type d'evenement de la procedure (TypeEvenement, « PDCA » pour le DCA, PROC_DCA.cs:598),
///     etat « 1 », date de transmission, frais de reclamation a zero ; un DETAIL par decision (DoBeforeSauveBeforeOperation,
///     ETP_RECLAM_REFUS.cs:305-314 : une ligne neuve des que la derniere a un identifiant) -- date de traitement, etat futur de la demande
///     (N reclamee, O refusee), date de reception vide, frais a zero ; le MOTIF (numero d'ordre suivant, non survenu) ;
///   - la reponse a une reclamation (la demande reclamee validee ensuite) : la date de reception est obligatoire et chaque motif survenu
///     (DoDoitEtreTraitee et le controle :479-480) -- la date se pose sur le dernier detail, les motifs passent survenus.
///   Mesure dans RIG_DEV (03/12/2026) : le refus D2603700844 (STAR 2.0, demande 6979195) porte l'evenement PDCA 275340 (etat 1, frais 0),
///   son detail O (date de traitement, sans reception) et le motif 9LIB d'ordre 1 non survenu ; la reclamation D2617300030 a trois details N,
///   les deux premiers dates de reception, et ses motifs 9PAYINPI (survenu, montant manquant 24) et 9LIB.
///   - la RECLAMATION OU LE REFUS A FACTURER plus tard (DossierRCS.AddReclamationRefus, _Dossier\DossierRCS.cs:329-340) : dossier, demande,
///     exercice, date, code processus, etat (N ou O), mode d'envoi (LS lettre simple, LRAR, D dematerialise) -- relu par la facture du depot
///     suivant (« Ajout frais réclamation », « Ajout frais refus » : FacturationV2.ReclamationsRefusAsync).
/// </summary>
internal static class ReclamationRefusV2
{
    /// <summary>L'etape et ses champs, au mot pres du descripteur (FonctionsRetrouvees.cs, PROC_DCA).</summary>
    internal const string Etape = "Réclamation ou refus";

    internal const string ChampDecision = "Décision", ChampCodeMotif = "Code du motif", ChampMotif = "Motif", ChampMontantManquant = "Montant manquant",
                          ChampDateReception = "Date de réception";

    // fix-ok: extension, pas un correctif (lot 11, plan-0b5d53ce, 03/12/2026) -- la B1_C de RIG v2 a trois decisions (Rejeter, Retourner,
    // Attendre : ULT_1ACTREPR.cls:97-103) et le socle n'en connaissait que deux ; parametre facultatif, le DCA garde son message au mot pres.
    /// <summary>Les decisions (les boutons de RIG v2), au mot pres de la liste du descripteur. « Mettre en attente » (le bouton « Attendre » du
    /// moteur VB6, ULT_1ACTREPR.cls:97-103 ; Demande.eEtatDemande.EnAttente « W », RigMetier Demande\Demande.cs:27) : ajoute par le lot 11
    /// (formalites RCS), admis par MotifAsync seulement quand l'appelant le demande.</summary>
    internal const string Reclamer = "Réclamer", Refuser = "Refuser", Attendre = "Mettre en attente";

    /// <summary>Les saisies de l'etape, que l'ecrivain lit en plus des siennes.</summary>
    internal static readonly string[] Saisies =
        [.. new[] { ChampDecision, ChampCodeMotif, ChampMotif, ChampMontantManquant, ChampDateReception }.Select(c => GesteEcran.Cle(Etape, c))];

    /// <summary>Le motif retenu : son code, son texte (saisi, sinon le libelle developpe du code), le montant manquant d'un « 9PAY... ».</summary>
    internal sealed record MotifSaisi(string Code, string Texte, decimal? MontantManquant);

    private static string Saisi(GesteEnCours geste, string champ, string etape = Etape) => (geste.Valeur(etape, champ) ?? "").Trim();

    /// <summary>La decision saisie : « Réclamer », « Refuser », ou vide (valider le depot).</summary>
    internal static string Decision(GesteEnCours geste, string etape = Etape) => Saisi(geste, ChampDecision, etape);

    /// <summary>
    /// CONTROLE, avant toute ecriture : la decision et son motif (OPE_MOTIF_EVT). La decision est l'une des deux ; le code du motif est
    /// obligatoire (ETP_RECLAM_REFUS.cs:443), existe dans v2.CODE_MOTIF, est utilisable en saisie et ouvert a la decision pour la procedure
    /// (<paramref name="colonneReclamation"/>, <paramref name="colonneRefus"/> : R_CODEMOTIF_DCA_RECL, R_CODEMOTIF_DCA_REF) ; un « 9PAY... »
    /// a son montant manquant. Les erreurs sont celles des champs de l'etape (en rouge), toutes a la fois. <paramref name="attenteAdmise"/> :
    /// « Mettre en attente » est aussi une decision, son motif est un motif de reclamation (l'element attendu : 5RCR_1 G5MTF1).
    /// <paramref name="etape"/> : la section ou l'ecran range sa decision et son motif -- « Réclamation ou refus » par defaut, « Décision »
    /// pour la fiche des mentions en marge (PROC_MMA, lot 12 du plan-0b5d53ce, 04/12/2026 : extension, pas un correctif).
    /// </summary>
    internal static async Task<(MotifSaisi? Motif, IReadOnlyList<ChampEnErreur> Erreurs)> MotifAsync(GesteEnCours geste, string colonneReclamation,
        string colonneRefus, CancellationToken ct, bool attenteAdmise = false, string etape = Etape)
    {
        var erreurs = new List<ChampEnErreur>();
        var decision = Decision(geste, etape);
        if (!(decision is Reclamer or Refuser || attenteAdmise && decision == Attendre))
            erreurs.Add(IssueGeste.Champ(etape, ChampDecision, attenteAdmise
                ? $"« {decision} » n'est pas une décision : « {Reclamer} », « {Refuser} » ou « {Attendre} »."
                : $"« {decision} » n'est pas une décision : « {Reclamer} » ou « {Refuser} »."));
        var code = Saisi(geste, ChampCodeMotif, etape).ToUpperInvariant();
        if (code.Length == 0)
            erreurs.Add(IssueGeste.Champ(etape, ChampCodeMotif, "Le motif est obligatoire : RIG v2 n'active « Réclamer » et « Refuser » qu'avec un motif."));
        if (erreurs.Count > 0) return (null, erreurs);

        var colonne = decision == Refuser ? colonneRefus : colonneReclamation;
        var (developpe, refuse) = await TexteDuMotifAsync(geste, code, colonne, decision, ct);
        if (refuse is not null) erreurs.Add(IssueGeste.Champ(etape, ChampCodeMotif, refuse));
        decimal? manquant = null;
        var texteManquant = Saisi(geste, ChampMontantManquant, etape);
        if (texteManquant.Length > 0)
        {
            if (!decimal.TryParse(texteManquant.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m))
                erreurs.Add(IssueGeste.Champ(etape, ChampMontantManquant, $"« {texteManquant} » n'est pas un montant."));
            else manquant = decimal.Round(m, 2);
        }
        else if (code.StartsWith("9PAY", StringComparison.Ordinal))
            erreurs.Add(IssueGeste.Champ(etape, ChampMontantManquant, "Le montant manquant est obligatoire pour ce motif."));
        if (erreurs.Count > 0) return (null, erreurs);
        var texte = Saisi(geste, ChampMotif, etape);
        return (new MotifSaisi(code, texte.Length > 0 ? texte : developpe ?? code, manquant), []);
    }

    /// <summary>« Autres motifs » : les motifs suivants de la MEME decision (OPE_MOTIF_EVT s'ajoute autant de fois que l'agent le veut), un par ligne : « CODE », « CODE : texte », et le
    /// montant manquant d'un « 9PAY » apres son code (« 9PAYINPI 24,00 »). Mesure dans RIG_DEV depuis 2025 : 2 299 des 8 983 DCA reclames ou refuses en ont plus que de decisions.</summary>
    internal const string ChampAutresMotifs = "Autres motifs";

    /// <summary>Les motifs de « Autres motifs », controles comme le premier (<see cref="MotifAsync"/>) ; la premiere ligne fausse est nommee.</summary>
    internal static async Task<(IReadOnlyList<MotifSaisi> Motifs, string? Refus)> AutresMotifsAsync(GesteEnCours geste, string colonneReclamation, string colonneRefus, CancellationToken ct)
    {
        var motifs = new List<MotifSaisi>();
        var decision = Decision(geste);
        foreach (var ligne in Saisi(geste, ChampAutresMotifs).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var deux = ligne.Split(':', 2, StringSplitOptions.TrimEntries);
            var mots = deux[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (mots.Length is 0 or > 2) return ([], $"« {ligne} » : un code de motif par ligne, suivi s'il le faut de « : » et de son texte.");
            var code = mots[0].ToUpperInvariant();
            var (developpe, refuse) = await TexteDuMotifAsync(geste, code, decision == Refuser ? colonneRefus : colonneReclamation, decision, ct);
            if (refuse is not null) return ([], refuse);
            decimal? manquant = null;
            if (mots.Length == 2)
            {
                if (!decimal.TryParse(mots[1].Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m)) return ([], $"« {mots[1]} » n'est pas le montant manquant du motif {code}.");
                manquant = decimal.Round(m, 2);
            }
            else if (code.StartsWith("9PAY", StringComparison.Ordinal)) return ([], $"Le montant manquant du motif {code} est obligatoire : « {code} 24,00 ».");
            motifs.Add(new MotifSaisi(code, deux.Length == 2 && deux[1].Length > 0 ? deux[1] : developpe ?? code, manquant));
        }
        return (motifs, null);
    }

    /// <summary>Le texte d'office du motif <paramref name="code"/> (son libelle developpe), ou pourquoi il ne peut pas servir a cette decision.</summary>
    private static async Task<(string? Developpe, string? Refus)> TexteDuMotifAsync(GesteEnCours geste, string code, string colonne, string decision, CancellationToken ct)
    {
        if (!await  DemandeClotureeV2.TableAsync(geste, "v2.CODE_MOTIF", ct)) return (null, null);
        var avecColonne = await DemandeClotureeV2.ColonneAsync(geste, "v2.CODE_MOTIF", colonne, ct);
        await using var r = await geste.LireAsync($"""
            SELECT ISNULL(R_CODEMOTIF_DEVELOPPE_EDIT, R_CODEMOTIF_LIBELLE_ECRAN) AS Texte,
                   CONVERT(bit, ISNULL(R_CODEMOTIF_UTILISABLE_SAISIE, 1)) AS Utilisable,
                   {(avecColonne ? $"CONVERT(bit, ISNULL({colonne}, 0))" : "CONVERT(bit, 1)")} AS Ouvert
            FROM v2.CODE_MOTIF WHERE R_CODEMOTIF_VALEUR = @c
            """, ct, new SqlParameter("@c", code));
        return !await r.ReadAsync(ct) ? (null, $"Aucun motif « {code} » dans les motifs du greffe (CODE_MOTIF).")
            : r["Utilisable"] is false ? (null, $"Le motif « {code} » n'est pas utilisable en saisie.")
            : r["Ouvert"] is false ? (null, $"Le motif « {code} » n'est pas proposé pour {(decision == Reclamer ? "une réclamation" : decision == Attendre ? "une mise en attente" : "un refus")} de ce dépôt.")
            : (r.IsDBNull(0) ? null : r.GetString(0).Trim(), null);
    }

    /// <summary>L'evenement attendu de la demande <paramref name="idDemande"/> (EVNAT_ID_DMND) du type <paramref name="type"/> ; null s'il n'y
    /// en a pas.</summary>
    internal static async Task<int?> EvenementAsync(GesteEnCours geste, int idDemande, string type, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.EVENEMENT_ATTENDU", ct)) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) EVNAT_ID_EVNAT FROM v2.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = @d AND EVNAT_TYPE_EVENEMENT = @t ORDER BY EVNAT_ID_EVNAT
            """, ct, new SqlParameter("@d", idDemande), new SqlParameter("@t", type));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }

    /// <summary>Ce qu'une decision a ecrit : l'evenement attendu, son detail, le motif.</summary>
    internal sealed record DecisionEcrite(int IdEvenement, bool EvenementCree, int IdDetail, int IdMotif);

    /// <summary>
    /// ECRIT la decision <paramref name="etat"/> (« N » reclamee, « O » refusee) de la demande : l'evenement attendu (cree s'il manque, type
    /// <paramref name="type"/>), la date de reception <paramref name="reception"/> sur le detail precedent qui n'en a pas (une nouvelle
    /// reclamation ou un refus apres une reclamation : l'exemple D2617300030 de RIG_DEV), le detail neuf et le motif. <paramref name="frais"/> : les frais de reclamation
    /// d'une demande de l'INPI, sur le detail et l'evenement (OPE_EVT_ATTENDU_DETAIL.cs:93-98) ; null : aucun, comme au guichet.
    /// </summary>
    internal static async Task<DecisionEcrite> EcrireAsync(GesteEnCours geste, int idDemande, string type, string etat, MotifSaisi motif,
        DateTime? reception, CancellationToken ct, decimal? frais = null, IReadOnlyList<MotifSaisi>? autres = null)
    {
        var existant = await EvenementAsync(geste, idDemande, type, ct);
        var evenement = existant ?? await geste.InsererAsync("v2.EVENEMENT_ATTENDU", "EVNAT_ID_EVNAT", new Dictionary<string, object?>
        {
            ["EVNAT_ID_DMND"] = idDemande, ["EVNAT_TYPE_EVENEMENT"] = type, ["EVNAT_ETAT"] = true, ["EVNAT_DATE_TRANSMIS"] = geste.Maintenant,
            ["EVNAT_FRAIS_RECLAMATION"] = frais ?? 0m,
        }, ct);
        if (existant is not null)
        {
            await geste.EcrireAsync("UPDATE v2.EVENEMENT_ATTENDU SET EVNAT_DATE_TRANSMIS = @m, EVNAT_FRAIS_RECLAMATION = ISNULL(@f, EVNAT_FRAIS_RECLAMATION) WHERE EVNAT_ID_EVNAT = @e", ct,
                new SqlParameter("@m", geste.Maintenant), new SqlParameter("@f", System.Data.SqlDbType.Decimal) { Precision = 18, Scale = 2, Value = (object?)frais ?? DBNull.Value },
                new SqlParameter("@e", evenement));
            if (reception is { } date) await ReceptionAsync(geste, evenement, date, survenus: false, ct);
        }
        var detail = await geste.InsererAsync("v2.EVENEMENT_ATTENDU_DETAIL", "EVATDT_ID_EVATDT", new Dictionary<string, object?>
        {
            ["EVATDT_ID_EVNAT"] = evenement, ["EVATDT_DATE_TRAITEMENT"] = geste.Maintenant, ["EVATDT_ETAT_DEMANDE"] = etat,
            ["EVATDT_FRAIS_RECLAMATION"] = frais ?? 0m,
        }, ct);
        short ordre;
        await using (var r = await geste.LireAsync("SELECT ISNULL(MAX(MTFEV_NUM_ORDRE), 0) + 1 FROM v2.MOTIF_EVENEMENT WHERE MTFEV_ID_EVNAT = @e", ct,
                         new SqlParameter("@e", evenement)))
        {
            await r.ReadAsync(ct);
            ordre = Convert.ToInt16(r.GetValue(0), CultureInfo.InvariantCulture);
        }
        Task<int> EcrireMotifAsync(MotifSaisi m, short rang) => geste.InsererAsync("v2.MOTIF_EVENEMENT", "MTFEV_ID_MTFEV", new Dictionary<string, object?>
        {
            ["MTFEV_ID_EVNAT"] = evenement, ["MTFEV_CODE_MOTIF"] = m.Code, ["MTFEV_NUM_ORDRE"] = rang, ["MTFEV_TEXTE_MOTIF"] = m.Texte,
            ["MTFEV_ETAT_SURVENU"] = false, ["MTFEV_MONTANT_MANQUANT"] = m.MontantManquant,
        }, ct);
        var idMotif = await EcrireMotifAsync(motif, ordre);
        foreach (var m in autres ?? []) await EcrireMotifAsync(m, ++ordre);
        return new DecisionEcrite(evenement, existant is null, detail, idMotif);
    }

    /// <summary>La reponse a une reclamation : la date de reception sur le dernier detail qui n'en a pas ; <paramref name="survenus"/> (la
    /// demande validee) : tous les motifs passent survenus (DoDoitEtreTraitee, ETP_RECLAM_REFUS.cs:290-303).</summary>
    internal static async Task ReceptionAsync(GesteEnCours geste, int evenement, DateTime reception, bool survenus, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE v2.EVENEMENT_ATTENDU_DETAIL SET EVATDT_DATE_RECEPTION = @r
            WHERE EVATDT_ID_EVATDT = (SELECT MAX(EVATDT_ID_EVATDT) FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = @e AND EVATDT_DATE_RECEPTION IS NULL)
            """, ct, new SqlParameter("@r", reception.Date), new SqlParameter("@e", evenement));
        if (survenus)
            await geste.EcrireAsync("UPDATE v2.MOTIF_EVENEMENT SET MTFEV_ETAT_SURVENU = 1 WHERE MTFEV_ID_EVNAT = @e AND MTFEV_ETAT_SURVENU = 0", ct,
                new SqlParameter("@e", evenement));
    }

    // fix-ok: extension, pas un correctif (lot 13, plan-0b5d53ce, 03/12/2026) -- fonction neuve ; EcrireAsync est inchangee.
    /// <summary>
    /// L'evenement attendu « RETOURNER » d'un REFUS (OPE_EVT_ATTENDU.DoAfterSauve, RIG\DLL\EtapeRCS\Rig_Etape_Demande\ETP_RECLAM_REFUS\
    /// OPE_EVT_ATTENDU.cs:74-83 : apres un refus, si la demande n'en a pas, un evenement RETOURNER date de la date de travail, etat 1, sans
    /// frais). Mesure dans RIG_DEV le 03/12/2026 : tous les refus depuis 2025 le portent (CINS 77/77, DCA 699/699, DAS 315/315). Ecrit par
    /// les inscriptions (lot 13) ; le DCA et le DAS de la V3 ne l'appellent pas encore. Rend son id, ou null s'il existait deja.
    /// </summary>
    internal static async Task<int?> RetournerAsync(GesteEnCours geste, int idDemande, DateTime dateTravail, CancellationToken ct)
    {
        if (await EvenementAsync(geste, idDemande, "RETOURNER", ct) is not null) return null;
        return await geste.InsererAsync("v2.EVENEMENT_ATTENDU", "EVNAT_ID_EVNAT", new Dictionary<string, object?>
        {
            ["EVNAT_ID_DMND"] = idDemande, ["EVNAT_TYPE_EVENEMENT"] = "RETOURNER", ["EVNAT_ETAT"] = true, ["EVNAT_DATE_TRANSMIS"] = dateTravail.Date,
        }, ct);
    }

    /// <summary>Les frais du refus sur l'evenement attendu (PROC_DCA.DoAfterSauveAfterEtape, PROC_DCA.cs:613-634) : le TTC de la facture du refus
    /// moins les frais de reclamation de ses details reclames.</summary>
    internal static async Task FraisRefusAsync(GesteEnCours geste, int evenement, decimal ttcFacture, CancellationToken ct)
        // La garde d'ecriture du socle (ExigerEcritureV2) lit la table apres UPDATE : pas d'alias. EVNAT_FRAIS_RECLAMATION, que le detail n'a
        // pas, est celle de la ligne mise a jour (le repli de RIG v2 quand le detail n'a pas ses frais).
        // fix-ok: mesure au banc le 03/12/2026 (lot 11, refus d'une immatriculation facture, erreur SQL 8124) -- la colonne de la ligne mise a
        // jour (EVNAT_FRAIS_RECLAMATION) etait dans le SUM avec une colonne du detail : SQL Server refuse un agregat qui melange une reference
        // externe et une colonne interne. Le DCA ne l'avait jamais joue (DCA_GENERE_FACTURE_REFUS = 0 au banc). Meme somme, la reference
        // externe sortie de l'agregat : les frais des details, plus ceux de l'evenement pour chaque detail qui n'en a pas.
        => await geste.EcrireAsync("""
            UPDATE v2.EVENEMENT_ATTENDU SET EVNAT_FRAIS_REFUS = @ttc
                - ISNULL((SELECT SUM(d.EVATDT_FRAIS_RECLAMATION) FROM v2.EVENEMENT_ATTENDU_DETAIL AS d
                          WHERE d.EVATDT_ID_EVNAT = @e AND d.EVATDT_ETAT_DEMANDE = 'N'), 0)
                - ISNULL(EVNAT_FRAIS_RECLAMATION, 0) * (SELECT COUNT(*) FROM v2.EVENEMENT_ATTENDU_DETAIL AS d
                                                        WHERE d.EVATDT_ID_EVNAT = @e AND d.EVATDT_ETAT_DEMANDE = 'N' AND d.EVATDT_FRAIS_RECLAMATION IS NULL)
            WHERE EVNAT_ID_EVNAT = @e
            """, ct, new SqlParameter("@ttc", ttcFacture), new SqlParameter("@e", evenement));

    /// <summary>La reclamation ou le refus a facturer plus tard (DossierRCS.AddReclamationRefus, DossierRCS.cs:329-340) ; null si la base n'a
    /// pas la table.</summary>
    internal static async Task<int?> AFacturerAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, int idDemande, int? idExercice,
        string codeProcessus, string etat, string modeEnvoi, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.RECLAMATION_REFUS_A_FACTURER", ct)) return null;
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.RECLAMATION_REFUS_A_FACTURER", ct);
        return await geste.InsererAsync("v2.RECLAMATION_REFUS_A_FACTURER", "RRAFA_ID_RRAFA", new Dictionary<string, object?>
        {
            [entite.EstDossier ? "RRAFA_ID_DSRCS" : "RRAFA_ID_NINSC"] = entite.Id, ["RRAFA_ID_DMND"] = idDemande, ["RRAFA_ID_EXRCC"] = idExercice,
            ["RRAFA_DATE_CREATION"] = geste.Maintenant, ["RRAFA_CODE_PROSS"] = codeProcessus, ["RRAFA_CODE_ETAT"] = etat, ["RRAFA_MODE_ENVOI"] = modeEnvoi,
        }.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }
}
