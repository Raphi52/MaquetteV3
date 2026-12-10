using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES ORDONNANCES AU TRÉSOR DE L'EXPRESSO (lot 24 du plan-0b5d53ce, « Expresso 5/6 », 10/12/2026). Descripteur : PROC_PCORDTRESOR
// (Pont/EcransGeneres/ExpressoPc.cs) ; lignes : LecteurOrdonnancesTresor (LecteurComptesPc.cs). Mode d'emploi : EcrivainEcran.cs.
//
// SOURCE FAISANT FOI : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmOrdonnanceTresor.frm.
//   - LA LIGNE COCHÉE (VerifLigne :5508-5599), relue dans la transaction : toutes ses écritures TPG non demandées comptabilisées (« Une ou
//     plusieurs écritures de cette procédure n'ont pas été comptabilisées. ») ; pas créditrice pour le TPG (« Cette procédure est créditrice pour
//     le TPG. Il peut s'agir d'une anomalie. Edition bloquée. ») ; en gestion simplifiée des tiers payeurs (GRPAR_GESTION_TP_SIMPLIFIE), aucune
//     facture ni ventilation à un autre payeur que le TPG ; en gestion globale (réglage EXPRESSO_DEMANDE_TPG_GLOBALE), aucune demande en cours
//     non payée (la dernière demande des factures pas après la dernière des ventilations). Une ligne refusée reste en rouge ; les autres partent.
//   - « VALIDER LA DEMANDE » (cmdValider_Click :3142-3190 -> m_ValiderDemande :1682-1905), POUR CHAQUE PC COCHÉE :
//     · le payeur TPG (« SELECT * FROM PAYEUR WHERE PYEUR_ABREGE = 'TPG' ») et le réglage ORDOTPG_TYPE_INSTN (défaut « OP » ; vide : « Le
//       paramètrage nécéssaire à la création des ordonnances est incomplet. ») ;
//     · la PC, son entreprise (la désignation, sinon prénom et patronyme ; la civilité hors PP, PM et ND), son adresse, son client, sa
//       clôture (une PC sans entreprise : « Les données de la PC … sont incomplètes. ») ;
//     · si le greffe génère les ordonnances (GRPAR_GENERATION_OP_TPG, M_CreationOrdonnance :1655-1680), CreeOrdoPartieDecision (:1908-2085) :
//       l'INSTANCE sur l'affaire du dernier article du compte (RecupDernierAffrePC :2126-2148 ; aucune : « Il est impossible de trouver un id
//       affaire pour la PC avec l'id … »), la PC, le code affaire (ORDOTPG_CODE_AFFAIRE, suffixé « _JC » pour une PC non clôturée quand
//       ORDOTPG_TYPE_INSTN = JC ; ses qualifications et son type de rôle lus dans CODE_AFFAIRE, sinon CP / GD), le nom courant « <greffier> #
//       <entreprise> » (GRPAR_TPG_NOM_GREFFIER), enrôlement, saisine et acte du jour, un numéro source GUID, le numéro de rôle et le répertoire
//       général (JGAFF), la nature (ORDOTPG_NATURE_AFFAIRE), l'acte (ORDOTPG_CODE_ACTE_PROCE), état Z, info 3, VAX 0101, transmission F, type
//       RP ; ses MOTS DIRECTEURS (MotsDirecteursV2.GenererAsync) ; la DÉCISION (ordre 1, du jour, catégorie I, numéro de répertoire de son type
//       -- JGOP sans type --, ORDOTPG_TYPE_DECISION, sens ACCTT ou REJTT) ; les deux PARTIES (le demandeur : le client du greffe et son adresse,
//       PM, sinon le greffier, ME ; le défendeur : l'entreprise, son adresse ; présentation EP, qualifiants D et F) ; l'ÉVÈNEMENT
//       (ORDOTPG_CODE_EVE_PRO, survenu, texte « Le <jour>, <développé du code 4NOTOPTPG> », ordre 1) ;
//     · m_ValiderArticle (:2376-2399) et m_ValiderVenti (:2402-2425) : les factures (qui ont des articles) et les ventilations TPG du compte non
//       encore demandées (toutes en gestion globale) passent « demandées au Trésor » à cet instant (FACTU_DATE_DEMANDE_TPG,
//       VENTI_DATE_DEMANDE_TPG).
// NON REPRIS (nommés, reste du lot 24 au chef) : les DESTINATAIRES des éditions lot 2 (DESTINATAIRES_EDITIONS_LOT2, XML calculé par le composant
// VB6 RIG_CliSerL_JudGen.clsDestinatairesLot2 : la V3 n'en a pas de copie) ; les ÉDITIONS de l'outil, lancées par leurs propres boutons sur une
// date de demande (ordonnance originale et pour expédition, état des frais, notification, récapitulatifs simple et détaillé, répartition
// Chorus, imprimés LRAR et leurs demandes d'édition, GenererLRAR2 et sa demande ORDOSIGN) ; la sauvegarde de la sélection
// (EXPRESSO_ORDOTPG_SAVE) ; les filtres juge-commissaire, mandataire, dates d'ouverture et de clôture, articles (m_OptionsSuppl).
// ÉCART NOMMÉ : RIG v2 n'a pas de transaction (chaque INSERT part seul, une erreur au milieu laisse une ordonnance incomplète) ; la V3 écrit
// chaque PC dans la transaction du geste.
// ============================================================

/// <summary>« Ordonnances au Trésor » (PROC_PCORDTRESOR) : la demande au Trésor des comptes PC cochés (voir l'en-tête).</summary>
internal sealed class EcrivainOrdonnancesTresor : IEcrivainEcran
{
    public string Procedure => "PROC_PCORDTRESOR";
    public string Ecran => "Ordonnances au Trésor";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Valider = "Valider la demande";

    /// <summary>Une PC à demander, relue dans la transaction : son compte, ses montants TPG non demandés, l'état de ses écritures.</summary>
    internal sealed record PcTresor(int Client, string Abrege, string NumPc, int IdPc, string? CodeCloture, decimal Facture, decimal Encaisse,
                                    bool Comptabilisees, int? IdEntreprise, string Civilite, string Designation, int? IdAdresse)
    {
        public decimal Solde => Encaisse - Facture;
    }

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Valider)
            return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu des ordonnances au Trésor : « {Valider} ».");
        var ids = geste.Demande.Ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n > 0).Distinct().ToList();
        if (ids.Count == 0) return IssueGeste.Refuser("Aucune procédure n'est sélectionnée dans la liste. Sélectionnez au moins une procédure.");

        int idTpg;
        await using (var r = await geste.LireAsync("SELECT TOP (1) PYEUR_ID_PYEUR FROM v2.PAYEUR WHERE PYEUR_ABREGE = 'TPG' ORDER BY PYEUR_ID_PYEUR", ct))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Aucun tiers payeur « TPG » dans la base du greffe : aucune demande au Trésor n'est possible.");
            idTpg = r.GetInt32(0);
        }
        var typeInstn = await FacturationV2.ReglageAsync(geste, "ORDOTPG_TYPE_INSTN", ct) ?? "OP";
        if (typeInstn.Length == 0)
            return IssueGeste.Refuser("Le paramètrage nécéssaire à la création des ordonnances est incomplet. Veuillez contacter l'équipe Judiciaire d'Amitel pour compléter votre paramètrage");
        var globale = await FacturationV2.ReglageAsync(geste, "EXPRESSO_DEMANDE_TPG_GLOBALE", ct) is "1" or "True" or "true";
        var simplifiee = await ComptesPcExpresso.OptionGreffeAsync(geste, "GRPAR_GESTION_TP_SIMPLIFIE", ct);
        var creerOrdonnance = await ComptesPcExpresso.ParametreGreffeAsync(geste, "GRPAR_GENERATION_OP_TPG", ct) is not { } gen || gen is "1" or "True" or "true";

        // VerifLigne, pour chaque PC cochée, AVANT toute écriture.
        var erreurs = new List<ChampEnErreur>();
        var aDemander = new List<(PcTresor Pc, int? Affaire)>();
        foreach (var id in ids)
        {
            var cle = id.ToString(CultureInfo.InvariantCulture);
            if (await LecteurOrdonnancesTresor.PcAsync(geste, id, globale, ct) is not { } pc)
            { erreurs.Add(IssueGeste.Ligne(cle, "Ce compte n'a plus d'écriture TPG à demander au Trésor : relisez la liste.")); continue; }
            if (!pc.Comptabilisees)
            { erreurs.Add(IssueGeste.Ligne(cle, "Une ou plusieurs écritures de cette procédure n'ont pas été comptabilisées.")); continue; }
            if (pc.Solde > 0)
            { erreurs.Add(IssueGeste.Ligne(cle, "Cette procédure est créditrice pour le TPG. Il peut s'agir d'une anomalie. Edition bloquée.")); continue; }
            if (simplifiee && await AutrePayeurAsync(geste, pc.Client, ct) is { } autre)
            { erreurs.Add(IssueGeste.Ligne(cle, autre)); continue; }
            if (globale && await DemandeEnCoursAsync(geste, pc.Client, ct) is { } enCours)
            {
                erreurs.Add(IssueGeste.Ligne(cle, $"ATTENTION : Une demande a été faite pour cette procédure le {ComptesPcExpresso.Jour(enCours)}, mais n'a apparemment pas encore " +
                                                  "été payée par le TPG. Si vous souhaitez malgré tout demander cette procédure, vous devez annuler la demande en cours."));
                continue;
            }
            if (pc.IdEntreprise is null)
            {
                erreurs.Add(IssueGeste.Ligne(cle, $"Les données de la PC {pc.Abrege} sont incomplètes. Cette procédure n'est pas être reliée correctement à un dossier RCS."));
                continue;
            }
            int? affaire = null;
            if (creerOrdonnance)
            {
                await using var r = await geste.LireAsync("""
                    SELECT TOP (1) a.ARTUT_ID_AFFRE FROM v2.ARTICLE_UTILISE AS a INNER JOIN v2.PROCEDURE_COLLECTIVE AS p ON a.ARTUT_ID_CLIEN = p.PRCLL_ID_CLIEN
                    WHERE p.PRCLL_ID_PRCLL = @pc AND a.ARTUT_ID_AFFRE IS NOT NULL ORDER BY a.ARTUT_ID_ARTUT DESC
                    """, ct, new SqlParameter("@pc", pc.IdPc));
                if (await r.ReadAsync(ct)) affaire = r.GetInt32(0);
                else { erreurs.Add(IssueGeste.Ligne(cle, $"Il est impossible de trouver un id affaire pour la PC avec l'id {pc.IdPc}")); continue; }
            }
            aDemander.Add((pc, affaire));
        }
        if (aDemander.Count == 0)
            return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} procédures refusées, en rouge : rien n'est demandé au Trésor.", erreurs);

        var maintenant = geste.Maintenant;
        var jour = maintenant.Date;
        var greffier = await ComptesPcExpresso.ParametreGreffeAsync(geste, "GRPAR_TPG_NOM_GREFFIER", ct) ?? "";
        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var (pc, affaire) in aDemander)
        {
            string? role = null;
            if (creerOrdonnance)
            {
                var (instance, numero, refus) = await CreerOrdonnanceAsync(geste, pc, affaire!.Value, typeInstn, greffier, jour, ct);
                if (instance is null) return IssueGeste.Refuser(refus!);
                role = numero;
                traces.Add(new TraceGeste("affaire", $"l'ordonnance au Trésor {numero}", instance.Value.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Role = numero, Pc = pc.NumPc, Compte = pc.Abrege, Affaire = affaire, Solde = pc.Solde }));
            }
            // m_ValiderArticle et m_ValiderVenti : les écritures TPG du compte passent demandées au Trésor à cet instant.
            var factures = await geste.EcrireAsync($"""
                UPDATE v2.FACTURE SET FACTU_DATE_DEMANDE_TPG = @maintenant
                WHERE FACTU_ID_CLIEN = @c AND FACTU_ID_PYEUR = @tpg {(globale ? "" : "AND FACTU_DATE_DEMANDE_TPG IS NULL")}
                  AND EXISTS (SELECT 1 FROM v2.ARTICLE_UTILISE AS a WHERE a.ARTUT_NUMERO_FACTURE = FACTU_NUMERO_FACTURE)
                """, ct, new SqlParameter("@maintenant", maintenant), new SqlParameter("@c", pc.Client), new SqlParameter("@tpg", idTpg));
            var ventilations = await geste.EcrireAsync($"""
                UPDATE v2.VENTILATION SET VENTI_DATE_DEMANDE_TPG = @maintenant
                WHERE VENTI_ID_CLIEN = @c AND VENTI_ID_PYEUR = @tpg {(globale ? "" : "AND VENTI_DATE_DEMANDE_TPG IS NULL")}
                  AND EXISTS (SELECT 1 FROM v2.ENCAISSEMENT AS e INNER JOIN v2.MODE_PAIEMENT AS m ON m.R_MODEPAIEME_VALEUR = e.ENCMT_MODE_PAIEMENT
                              WHERE e.ENCMT_ID_ENCMT = VENTI_ID_ENCMT)
                """, ct, new SqlParameter("@maintenant", maintenant), new SqlParameter("@c", pc.Client), new SqlParameter("@tpg", idTpg));
            traces.Add(new TraceGeste("facture", $"les écritures TPG du compte {pc.Abrege}", pc.Client.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { DemandeTpg = (DateTime?)null }, new { DemandeTpg = maintenant, Factures = factures, Ventilations = ventilations }));
            faits.Add($"PC {pc.NumPc} ({pc.Abrege}) : {CriteresConsultation.Euros(-pc.Solde)} demandés au Trésor" + (role is not null ? $", ordonnance {role}" : "") +
                      $" ({factures} facture{(factures > 1 ? "s" : "")}, {ventilations} encaissement{(ventilations > 1 ? "s" : "")})");
        }
        var message = string.Join(" ; ", faits) + "." + (erreurs.Count > 0 ? $" {erreurs.Count} procédure{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. aDemander.Select(a => a.Pc.Client.ToString(CultureInfo.InvariantCulture))]) { Erreurs = [.. erreurs] };
    }

    /// <summary>CreeOrdoPartieDecision (:1908-2085) : l'instance, ses mots directeurs, sa décision, ses parties et son évènement. Rend l'instance
    /// et son numéro de rôle, ou le refus de la numérotation.</summary>
    private static async Task<(int? Instance, string? Role, string? Refus)> CreerOrdonnanceAsync(GesteEnCours geste, PcTresor pc, int affaire, string typeInstn,
        string greffier, DateTime jour, CancellationToken ct)
    {
        // m_ValiderDemande (:1800-1835) : PC clôturée -> paramètres OP ; sinon JC si ORDOTPG_TYPE_INSTN = JC.
        var suffixe = pc.CodeCloture is { Length: > 0 } || typeInstn != "JC" ? "" : "_JC";
        var typeRole = suffixe.Length == 0 ? "JROP" : "JRJC";
        async Task<string> R(string code, string defaut) => await FacturationV2.ReglageAsync(geste, code + suffixe, ct) ?? defaut;
        var codeAffaire = await R("ORDOTPG_CODE_AFFAIRE", "POP4");
        var nature = await R("ORDOTPG_NATURE_AFFAIRE", "DIV");
        var typeDecision = await R("ORDOTPG_TYPE_DECISION", "OP2");
        var acte = await R("ORDOTPG_CODE_ACTE_PROCE", "Q");
        var codeEve = await R("ORDOTPG_CODE_EVE_PRO", "4NOTOPTPG");
        // :1844-1854 : le code affaire trouvé donne ses qualifications et son type de rôle ; absent, CP / GD. Les qualifications se lisent par le
        // socle du lot 27 (ContestationsCreancesV2.QualifsAsync), qui tolère une base sans R_CODEAFFAIR_QUALIF_* (les bancs de la V3).
        string? qualifJuridiction = "CP", qualifProcedure = "GD";
        if (await CreationV2.CodeAffaireAsync(geste, codeAffaire, acte, ct) is { } code)
        {
            typeRole = code.TypeNumRole;
            (qualifJuridiction, qualifProcedure) = await ContestationsCreancesV2.QualifsAsync(geste, codeAffaire, ct);
        }
        var (role, refusRole) = await CreationV2.NumeroAsync(geste, typeRole, jour.Year, ct);
        if (role is null) return (null, null, refusRole ?? "Une erreur est survenue lors de la numérotation de l'OP");
        var (repertoire, refusRep) = await CreationV2.NumeroAsync(geste, "JGAFF", jour.Year, ct);
        if (repertoire is null) return (null, null, refusRep ?? "Une erreur est survenue lors de la numérotation de l'OP");
        static object? Dq(string? s) => string.IsNullOrEmpty(s) ? null : s;
        var instance = await geste.InsererAsync("v2.INSTANCE", "INSTN_ID_INSTN", new Dictionary<string, object?>
        {
            ["INSTN_ID_AFFRE"] = affaire, ["INSTN_ID_PRCLL"] = pc.IdPc, ["INSTN_CODE_AFFAIRE"] = Dq(codeAffaire),
            ["INSTN_NOM_COURANT"] = Dq($"{greffier} # {pc.Designation}"), ["INSTN_DATE_ENROLEMENT"] = jour, ["INSTN_DATE_SAISINE_GREFFE"] = jour,
            ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString("D").ToUpperInvariant(), ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire,
            ["INSTN_QUALIF_JURIDICTION"] = Dq(qualifJuridiction), ["INSTN_QUALIF_PROCEDURE"] = Dq(qualifProcedure), ["INSTN_NATURE_AFFAIRE"] = Dq(nature),
            ["INSTN_CODE_ACTE_PROCE"] = Dq(acte), ["INSTN_DATE_ACTE"] = jour, ["INSTN_ETAT_INSTANCE"] = "Z", ["INSTN_ETAT_INFO"] = "3",
            ["INSTN_ETAT_VAX"] = "0101", ["INSTN_ETAT_TRANSMISSION"] = "F", ["INSTN_TYPE_INSTANCE"] = "RP",
        }, ct);
        await MotsDirecteursV2.GenererAsync(geste, instance, ct);

        // La décision (:1985-2015).
        // « strTYPEDECISI_ACCEPTE = "" & R_TYPEDECISI_ACCEPTE » puis « = "0" » (:1992-2012) : la colonne est un bit dans RIG_DEV (lue le 10/12/2026), que la
        // concaténation VB6 rend « Vrai » ou « Faux », jamais « 0 » -- le sens écrit est donc REJTT, sauf une base où la colonne serait un texte « 0 ».
        string? typeNumDecision = "JGOP";
        var accepte = "";
        await using (var r = await geste.LireAsync("SELECT R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_ACCEPTE FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t", ct,
                         new SqlParameter("@t", typeDecision)))
            if (await r.ReadAsync(ct))
            {
                typeNumDecision = r.IsDBNull(0) ? "" : Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture)?.Trim();
                accepte = r.IsDBNull(1) ? "" : r.GetValue(1) is bool b ? (b ? "Vrai" : "Faux") : Convert.ToString(r.GetValue(1), CultureInfo.InvariantCulture) ?? "";
            }
        string? numeroDecision = null;
        if (typeNumDecision is { Length: > 0 } t)
        {
            var (n, refus) = await CreationV2.NumeroAsync(geste, t, jour.Year, ct);
            if (n is null) return (null, null, refus ?? "Une erreur est survenue lors de la numérotation de l'OP");
            numeroDecision = n;
        }
        await geste.InsererAsync("v2.DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC", new Dictionary<string, object?>
        {
            ["DCJDC_ID_INSTN"] = instance, ["DCJDC_NUM_ORDRE"] = (short)1, ["DCJDC_DATE"] = jour, ["DCJDC_DATE_PREVUE"] = jour, ["DCJDC_CAT_DECISION"] = "I",
            ["DCJDC_NUM_REPERTOIRE"] = numeroDecision, ["DCJDC_TYPE_DECISION"] = Dq(typeDecision), ["DCJDC_AVANT_DIRE_DROIT"] = "0", ["DCJDC_RESSORT"] = "0",
            ["DCJDC_CONTRADICTOIRE"] = "0", ["DCJDC_NUMERO_SOURCE"] = Guid.NewGuid().ToString("D").ToUpperInvariant(),
            ["DCJDC_SENS_GENERAL"] = accepte == "0" ? "ACCTT" : "REJTT",
        }, ct);

        // Les parties (:2018-2048) : le demandeur (le client du greffe et son adresse, sinon le greffier) et le défendeur (l'entreprise).
        int? adresseGreffe = null;
        string? nomGreffe = null;
        if (await BodaccV2.CodeGreffeAsync(geste, ct) is { Length: > 0 } codeGreffe)
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) c.Nom, ca.IdAdresse FROM rec.Client AS c INNER JOIN rec.ClientAdresse AS ca ON ca.IdClient = c.Id
                WHERE c.CodeGreffe = @g ORDER BY c.Id, ca.Id
                """, ct, new SqlParameter("@g", codeGreffe)))
                if (await r.ReadAsync(ct)) { nomGreffe = FormeLigne.Texte(r, "Nom"); adresseGreffe = CriteresConsultation.EntierDe(r, "IdAdresse"); }
        await InsererPartieAsync(geste, instance, nomGreffe is not null ? adresseGreffe : null, nomGreffe is not null ? "PM" : "ME", nomGreffe ?? greffier, "D", ct);
        await InsererPartieAsync(geste, instance, pc.IdAdresse, pc.Civilite, pc.Designation, "F", ct);

        // L'évènement (:2050-2068) : le texte du code 4NOTOPTPG, le code du réglage.
        string texte = $"Le {ComptesPcExpresso.Jour(jour)}, ", typeEve = "";
        await using (var r = await geste.LireAsync("SELECT R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_DEVELOPPE_EDIT FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = '4NOTOPTPG'", ct))
            if (await r.ReadAsync(ct)) { typeEve = FormeLigne.Texte(r, "R_CODEEVEPRO_TYPE_EVE_PRO"); texte += FormeLigne.Texte(r, "R_CODEEVEPRO_DEVELOPPE_EDIT"); }
        await geste.InsererAsync("v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", new Dictionary<string, object?>
        {
            ["EVNPR_NUMERO_SOURCE"] = Guid.NewGuid().ToString("D").ToUpperInvariant(), ["EVNPR_ID_INSTN"] = instance, ["EVNPR_CODE_EVE_PRO"] = Dq(codeEve),
            ["EVNPR_DATE"] = jour, ["EVNPR_TYPE_EVE_PRO"] = Dq(typeEve), ["EVNPR_SURVENU"] = "1", ["EVNPR_TEXTE"] = texte, ["EVNPR_NUM_ORDRE"] = (short)1,
        }, ct);
        return (instance, role, null);
    }

    private static Task<int> InsererPartieAsync(GesteEnCours geste, int instance, int? adresse, string civilite, string designation, string qualif, CancellationToken ct)
        => geste.InsererAsync("v2.PARTIE", "PRT_ID_PRT", new Dictionary<string, object?>
        {
            ["PRT_ID_INSTN"] = instance, ["PRT_NUM_ORDRE"] = (short)1, ["PRT_ID_ADRBS"] = adresse, ["PRT_CIVILITE"] = civilite.Length == 0 ? null : civilite,
            ["PRT_DESIGNATION"] = designation, ["PRT_NOM"] = designation, ["PRT_MODE_PRESENTATION"] = "EP", ["PRT_QUALIF_PARTIE"] = qualif,
            ["PRT_NUMERO_SOURCE"] = Guid.NewGuid().ToString("D").ToUpperInvariant(),
        }, ct);

    /// <summary>La gestion simplifiée (VerifLigne :5530-5560) : une facture ou une ventilation à un autre payeur que le TPG ; null sinon.</summary>
    private static async Task<string?> AutrePayeurAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) 1 FROM v2.FACTURE AS f LEFT JOIN v2.PAYEUR AS p ON p.PYEUR_ID_PYEUR = f.FACTU_ID_PYEUR WHERE f.FACTU_ID_CLIEN = @c AND p.PYEUR_ABREGE <> 'TPG'
            """, ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct))
                return "Cette procédure a au moins une facture attribuée à un tiers payeur autre que TPG. Vous ne pouvez pas faire de demande pour cette procédure " +
                       "en utilisant la gestion simplifée des tiers-payeurs.";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) 1 FROM v2.VENTILATION AS v LEFT JOIN v2.PAYEUR AS p ON p.PYEUR_ID_PYEUR = v.VENTI_ID_PYEUR WHERE v.VENTI_ID_CLIEN = @c AND p.PYEUR_ABREGE <> 'TPG'
            """, ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct))
                return "Cette procédure a au moins un encaissment attribué à un tiers payeur autre que TPG. Vous ne pouvez pas faire de demande pour cette procédure " +
                       "en utilisant la gestion simplifée des tiers-payeurs.";
        return null;
    }

    /// <summary>La gestion globale (VerifLigne :5563-5590) : la date de la demande en cours non payée (la dernière demande des factures pas après la
    /// dernière des ventilations) ; null sinon.</summary>
    private static async Task<DateTime?> DemandeEnCoursAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT (SELECT MAX(FACTU_DATE_DEMANDE_TPG) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = @c AND FACTU_DATE_DEMANDE_TPG IS NOT NULL),
                   (SELECT MAX(VENTI_DATE_DEMANDE_TPG) FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = @c AND VENTI_DATE_DEMANDE_TPG IS NOT NULL)
            """, ct, new SqlParameter("@c", client));
        if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return null;
        var facture = r.GetDateTime(0);
        var venti = r.IsDBNull(1) ? new DateTime(1900, 1, 1) : r.GetDateTime(1);
        return (facture.Date - venti.Date).TotalDays >= 0 ? facture : null;
    }
}
