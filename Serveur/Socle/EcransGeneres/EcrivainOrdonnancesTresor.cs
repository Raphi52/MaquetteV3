using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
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
// Les colonnes que RIG v2 laisse à leur DEFAULT (INSTN_TOP_EXPERIAN, DCJDC_REDIGEE_GREFFE, PRT_COPIE_DECISION…) : CreationV2.InsererAsync les pose
// (CreationV2.DefautsRigDev), la copie V3 de la base de dev n'ayant aucun DEFAULT dans le schéma v2.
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
        var instance = await CreationV2.InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN", new Dictionary<string, object?>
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
        await CreationV2.InsererAsync(geste, "v2.DECISION_JUDICIAIRE", "DCJDC_ID_DCJDC", new Dictionary<string, object?>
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
        await CreationV2.InsererAsync(geste, "v2.EVENEMENT_PROCEDURE", "EVNPR_ID_EVNPR", new Dictionary<string, object?>
        {
            ["EVNPR_NUMERO_SOURCE"] = Guid.NewGuid().ToString("D").ToUpperInvariant(), ["EVNPR_ID_INSTN"] = instance, ["EVNPR_CODE_EVE_PRO"] = Dq(codeEve),
            ["EVNPR_DATE"] = jour, ["EVNPR_TYPE_EVE_PRO"] = Dq(typeEve), ["EVNPR_SURVENU"] = "1", ["EVNPR_TEXTE"] = texte, ["EVNPR_NUM_ORDRE"] = (short)1,
        }, ct);
        return (instance, role, null);
    }

    private static Task<int> InsererPartieAsync(GesteEnCours geste, int instance, int? adresse, string civilite, string designation, string qualif, CancellationToken ct)
        => CreationV2.InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", new Dictionary<string, object?>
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

/// <summary>
/// « PC demandées au Trésor » (PROC_PCTPG, frmPCTPG.frm « Gestion des PC demandées au TPG ») : redemander au Trésor les comptes PC cochés, une ligne
/// par compte et par demande (LecteurPcDemandeesTpg, LecteurComptesPc.cs).
///
/// SOURCE FAISANT FOI : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmPCTPG.frm, cmdValider_Click :1076-1145, la liste « bordereau »
/// (une date de demande, les PC cochées) :
///   - la confirmation de RIG v2 (:1126-1128), au mot près, avant le geste (descripteur) ;
///   - pour chaque PC cochée (:1131-1141) : « UPDATE FACTURE SET FACTU_DATE_DEMANDE_TPG = NULL WHERE FACTU_ID_CLIEN = … AND FACTU_DATE_DEMANDE_TPG = … » et
///     de même VENTI_DATE_DEMANDE_TPG des ventilations : les écritures repartent dans la liste des ordonnances au Trésor ;
///   - puis m_supprimerInstance (:1147-1286) : l'ordonnance de cette demande (RechercherInstanceOrdo, ModGeneral.bas:2200-2241 : l'instance de la PC
///     enrôlée à la date de la demande, sinon le même jour, au rôle OP ou JC, qui porte l'évènement ORDOTPG_CODE_EVE_PRO -- défaut 4NOTOPTPG -- ou
///     ORDOTPG_CODE_EVE_PRO_JC -- défaut NOTIFAFT --, la plus récente) ; RIG v2 DEMANDE « Voulez-vous supprimer l'instance … liée à la PC … ? » :
///     les deux réponses sont les deux gestes de l'écran -- « Redemander au TPG » (Oui) supprime l'évènement, les parties, la décision, les mots
///     directeurs, les destinataires lot 2 et l'instance, rend au compteur le numéro de répertoire général (JGAFF), celui de la décision (le type de
///     numéro de son type de décision) et le numéro de rôle (le type du code affaire), dans l'année du rôle (« Annulation demande TPG »), et date la PC
///     (PRCLL_DATE_MAJ) ; « … en gardant l'ordonnance » (Non) ne touche pas l'instance.
/// ÉCARTS NOMMÉS : RIG v2 fait chaque UPDATE seul, puis la suppression de l'instance dans sa transaction ; la V3 fait tout dans la transaction du
/// geste (un numéro non rendu annule tout). RIG v2 supprime les mots directeurs sans leurs dates d'audience (RIG_MOTS_DIRECTEUR_DATE_AUDIENCE, clé
/// étrangère vers RIG_MOTS_DIRECTEUR_PCINST dans RIG_DEV, lue le 10/12/2026) : la V3 les supprime d'abord, comme frmCreancesReedit cmdSuppr_Click
/// (:617-627). Une ordonnance dont la décision a une ligne TPG_ORDONNANCE (écrite par le processus PROC_ORDOTPG de RIG .NET, pas par Expresso) ne se
/// supprime pas : sa ligne est refusée en rouge, où RIG v2 s'arrêterait sur l'erreur de la clé étrangère.
/// NON REPRIS (nommés au chef) : les deux courriels d'annulation (EnvoyerMailAnnulTPG, :1306-1394 -- envoyés directement par SMTP, sans file que
/// la V3 pourrait poser) ; le détail d'une PC ou d'une facture (m_RemplirLsv, lsvPCTPG : annuler UNE écriture) ; « Editer » (cmdImpr_Click
/// :891-1025, un document Word de la liste ouvert sur le poste, sans écriture : la liste de l'écran le montre avec ses totaux).
/// </summary>
internal sealed class EcrivainPcDemandeesTpg : IEcrivainEcran
{
    public string Procedure => "PROC_PCTPG";
    public string Ecran => "PC demandées au Trésor";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Redemander = "Redemander au TPG", RedemanderGarder = "Redemander au TPG en gardant l'ordonnance";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var nom = geste.Demande.Nom;
        if (nom != Redemander && nom != RedemanderGarder)
            return IssueGeste.Refuser($"Geste « {nom} » inconnu des PC demandées au Trésor : « {Redemander} » ou « {RedemanderGarder} ».");
        var supprimer = nom == Redemander;
        if (geste.Demande.Ids.Length == 0) return IssueGeste.Refuser("Aucune PC n'est cochée dans la liste : cochez les demandes à refaire.");

        // Les demandes cochées, relues dans la transaction AVANT toute écriture : chaque refus sur sa ligne.
        var erreurs = new List<ChampEnErreur>();
        var aRefaire = new List<(string Cle, int Client, DateTime Demande, int IdPc, string NumPc, Ordonnance? Ordo)>();
        foreach (var cle in geste.Demande.Ids.Distinct())
        {
            if (LecteurPcDemandeesTpg.LireId(cle) is not { } id) { erreurs.Add(IssueGeste.Ligne(cle, "Cette ligne ne désigne pas une demande au Trésor : relisez la liste.")); continue; }
            int? idPc = null;
            string numPc = "";
            int ecritures = 0;
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) p.PRCLL_ID_PRCLL, p.PRCLL_NUM_PC,
                       (SELECT COUNT(*) FROM v2.FACTURE WHERE FACTU_ID_CLIEN = @c AND FACTU_DATE_DEMANDE_TPG = @d)
                       + (SELECT COUNT(*) FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = @c AND VENTI_DATE_DEMANDE_TPG = @d)
                FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_CLIEN = @c ORDER BY p.PRCLL_ID_PRCLL
                """, ct, new SqlParameter("@c", id.Client), new SqlParameter("@d", id.Demande)))
                if (await r.ReadAsync(ct)) { idPc = r.GetInt32(0); numPc = FormeLigne.Texte(r, "PRCLL_NUM_PC"); ecritures = r.GetInt32(2); }
            if (idPc is null || ecritures == 0)
            { erreurs.Add(IssueGeste.Ligne(cle, "Aucune écriture de ce compte n'est plus demandée au Trésor à cette date : relisez la liste.")); continue; }
            Ordonnance? ordo = null;
            if (supprimer && (ordo = await OrdonnanceAsync(geste, idPc.Value, id.Demande, ct)) is { Bloquee: true })
            {
                erreurs.Add(IssueGeste.Ligne(cle, $"L'ordonnance {ordo.Role} de la PC {numPc} a déjà sa demande au Trésor (TPG_ORDONNANCE) : elle ne se supprime pas ici. " +
                                                  $"Redemandez au TPG en gardant l'ordonnance."));
                continue;
            }
            aRefaire.Add((cle, id.Client, id.Demande, idPc.Value, numPc, ordo));
        }
        if (aRefaire.Count == 0)
            return IssueGeste.Refuser(erreurs.Count == 1 ? erreurs[0].Message : $"{erreurs.Count} demandes refusées, en rouge : rien n'est modifié.", erreurs);

        var traces = new List<TraceGeste>();
        var faits = new List<string>();
        foreach (var (cle, client, demande, idPc, numPc, ordo) in aRefaire)
        {
            var factures = await geste.EcrireAsync("UPDATE v2.FACTURE SET FACTU_DATE_DEMANDE_TPG = NULL WHERE FACTU_ID_CLIEN = @c AND FACTU_DATE_DEMANDE_TPG = @d", ct,
                new SqlParameter("@c", client), new SqlParameter("@d", demande));
            var ventilations = await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_DATE_DEMANDE_TPG = NULL WHERE VENTI_ID_CLIEN = @c AND VENTI_DATE_DEMANDE_TPG = @d", ct,
                new SqlParameter("@c", client), new SqlParameter("@d", demande));
            traces.Add(new TraceGeste("facture", $"les écritures de la PC {numPc} demandées au Trésor le {ComptesPcExpresso.Jour(demande)}", cle, "a modifie",
                new { DemandeTpg = demande }, new { DemandeTpg = (DateTime?)null, Factures = factures, Ventilations = ventilations }));
            var fait = $"PC {numPc} : {factures} facture{(factures > 1 ? "s" : "")} et {ventilations} encaissement{(ventilations > 1 ? "s" : "")} à redemander";
            if (ordo is not null)
            {
                if (await SupprimerOrdonnanceAsync(geste, ordo, numPc, ct) is { } refus) return IssueGeste.Refuser(refus);
                traces.Add(new TraceGeste("affaire", $"l'ordonnance au Trésor {ordo.Role}", ordo.Instance.ToString(CultureInfo.InvariantCulture), "a supprime",
                    new { Role = ordo.Role, Repertoire = ordo.Repertoire, Decision = ordo.NumeroDecision, Pc = numPc }, null));
                fait += $", ordonnance {ordo.Role} supprimée et son numéro rendu";
            }
            faits.Add(fait);
        }
        var message = string.Join(" ; ", faits) + "." + (erreurs.Count > 0 ? $" {erreurs.Count} demande{(erreurs.Count > 1 ? "s" : "")} refusée{(erreurs.Count > 1 ? "s" : "")}, en rouge." : "");
        return new IssueGeste.Fait(message, [.. traces], [.. aRefaire.Select(a => a.Cle)]) { Erreurs = [.. erreurs] };
    }

    /// <summary>L'ordonnance d'une demande (RechercherInstanceOrdo) : son instance, ses numéros, sa décision ; <see cref="Bloquee"/> si une ligne
    /// TPG_ORDONNANCE tient sa décision.</summary>
    internal sealed record Ordonnance(int Instance, string Role, string? TypeRole, string? Repertoire, int? Decision, string? NumeroDecision,
                                      string? TypeNumeroDecision, bool Bloquee);

    /// <summary>RechercherInstanceOrdo (ModGeneral.bas:2200-2241) puis la lecture de m_supprimerInstance (:1172-1206) ; null sans instance ou sans
    /// numéro de rôle (« If strRoleComplet = "" Then Exit Sub »).</summary>
    private static async Task<Ordonnance?> OrdonnanceAsync(GesteEnCours geste, int idPc, DateTime demande, CancellationToken ct)
    {
        var codeOp = await FacturationV2.ReglageAsync(geste, "ORDOTPG_CODE_EVE_PRO", ct) ?? "4NOTOPTPG";
        var codeJc = await FacturationV2.ReglageAsync(geste, "ORDOTPG_CODE_EVE_PRO_JC", ct) ?? "NOTIFAFT";
        int? instance = null;
        foreach (var condition in new[] { "i.INSTN_DATE_ENROLEMENT = @d", "CONVERT(date, i.INSTN_DATE_ENROLEMENT) = CONVERT(date, @d)" })
        {
            await using var r = await geste.LireAsync($"""
                SELECT TOP (1) i.INSTN_ID_INSTN FROM v2.INSTANCE AS i INNER JOIN v2.EVENEMENT_PROCEDURE AS e ON e.EVNPR_ID_INSTN = i.INSTN_ID_INSTN
                WHERE i.INSTN_ID_PRCLL = @pc AND {condition} AND (i.INSTN_NUM_ROLE LIKE '%OP%' OR i.INSTN_NUM_ROLE LIKE '%JC%')
                  AND (e.EVNPR_CODE_EVE_PRO = @op OR e.EVNPR_CODE_EVE_PRO = @jc)
                ORDER BY e.EVNPR_DATE DESC
                """, ct, new SqlParameter("@pc", idPc), new SqlParameter("@d", demande), new SqlParameter("@op", codeOp), new SqlParameter("@jc", codeJc));
            if (await r.ReadAsync(ct)) { instance = r.GetInt32(0); break; }
        }
        if (instance is null) return null;
        string role = "", typeRole = "", repertoire = "";
        await using (var r = await geste.LireAsync("""
            SELECT i.INSTN_NUM_ROLE, i.INSTN_NUM_REP_GENERAL, c.R_CODEAFFAIR_TYPE_NUM_ROLE FROM v2.INSTANCE AS i
            INNER JOIN v2.CODE_AFFAIRE AS c ON c.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE WHERE i.INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", instance.Value)))
            if (await r.ReadAsync(ct))
            {
                role = FormeLigne.Texte(r, "INSTN_NUM_ROLE").Trim();
                repertoire = FormeLigne.Texte(r, "INSTN_NUM_REP_GENERAL").Trim();
                typeRole = FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_NUM_ROLE").Trim();
            }
        if (role.Length == 0) return null;
        int? decision = null;
        string numero = "", typeNumero = "";
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.DCJDC_ID_DCJDC, d.DCJDC_NUM_REPERTOIRE, t.R_TYPEDECISI_NUM_REPERTOIRE FROM v2.TYPE_DECISION AS t
            INNER JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_TYPE_DECISION = t.R_TYPEDECISI_VALEUR WHERE d.DCJDC_ID_INSTN = @i
            """, ct, new SqlParameter("@i", instance.Value)))
            if (await r.ReadAsync(ct))
            {
                decision = r.GetInt32(0);
                numero = FormeLigne.Texte(r, "DCJDC_NUM_REPERTOIRE").Trim();
                typeNumero = FormeLigne.Texte(r, "R_TYPEDECISI_NUM_REPERTOIRE").Trim();
            }
        var bloquee = false;
        if (await DemandeClotureeV2.TableAsync(geste, "v2.TPG_ORDONNANCE", ct))
            await using (var r = await geste.LireAsync("""
                SELECT TOP (1) 1 FROM v2.TPG_ORDONNANCE AS o INNER JOIN v2.DECISION_JUDICIAIRE AS d ON d.DCJDC_ID_DCJDC = o.TPGOR_ID_DCJDC WHERE d.DCJDC_ID_INSTN = @i
                """, ct, new SqlParameter("@i", instance.Value)))
                bloquee = await r.ReadAsync(ct);
        static string? Vide(string s) => s.Length == 0 ? null : s;
        return new Ordonnance(instance.Value, role, Vide(typeRole), Vide(repertoire), decision, Vide(numero), Vide(typeNumero), bloquee);
    }

    /// <summary>m_supprimerInstance (:1192-1283) : l'instance et ce qui en dépend, puis ses trois numéros rendus et la PC datée ; le refus d'une
    /// restitution (tout le geste est annulé), sinon null.</summary>
    private static async Task<string?> SupprimerOrdonnanceAsync(GesteEnCours geste, Ordonnance o, string numPc, CancellationToken ct)
    {
        var i = new SqlParameter("@i", o.Instance);
        await geste.EcrireAsync("DELETE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i", ct, i);
        await geste.EcrireAsync("DELETE FROM v2.PARTIE WHERE PRT_ID_INSTN = @i", ct, new SqlParameter("@i", o.Instance));
        await geste.EcrireAsync("DELETE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i", ct, new SqlParameter("@i", o.Instance));
        if (await DemandeClotureeV2.TableAsync(geste, "v2.RIG_MOTS_DIRECTEUR_PCINST", ct))
        {
            if (await DemandeClotureeV2.TableAsync(geste, "v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE", ct))
                await geste.EcrireAsync("""
                    DELETE FROM v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE WHERE MDAUD_ID_MDPCI IN (SELECT MDPCI_ID_MDPCI FROM v2.RIG_MOTS_DIRECTEUR_PCINST WHERE MDPCI_ID_INSTN = @i)
                    """, ct, new SqlParameter("@i", o.Instance));
            await geste.EcrireAsync("DELETE FROM v2.RIG_MOTS_DIRECTEUR_PCINST WHERE MDPCI_ID_INSTN = @i", ct, new SqlParameter("@i", o.Instance));
        }
        if (await DemandeClotureeV2.TableAsync(geste, "v2.DESTINATAIRES_EDITIONS_LOT2", ct))
            await geste.EcrireAsync("DELETE FROM v2.DESTINATAIRES_EDITIONS_LOT2 WHERE DESED_ID_INSTN = @i", ct, new SqlParameter("@i", o.Instance));
        await geste.EcrireAsync("DELETE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct, new SqlParameter("@i", o.Instance));

        // 3 - Libération des numéros (:1218-1270), dans l'année du rôle (« Left(strRoleComplet, 4) »).
        var annee = int.TryParse(o.Role.AsSpan(0, Math.Min(4, o.Role.Length)), NumberStyles.None, CultureInfo.InvariantCulture, out var a) ? a : geste.Maintenant.Year;
        if (o.Repertoire is { } rep && await RendreAsync(geste, "JGAFF", rep, annee, ct) is { } r1)
            return $"Une erreur est survenue lors de la libération du n° de repertoire de l'instance {o.Role} ({r1}) : rien n'est modifié.";
        if (o.NumeroDecision is { } dec && o.TypeNumeroDecision is { } typeDec && await RendreAsync(geste, typeDec, dec, annee, ct) is { } r2)
            return $"Une erreur est survenue lors de la libération du n° de décision judiciaire liée à l'instance {o.Role} ({r2}) : rien n'est modifié.";
        if (o.TypeRole is { } typeRole && await RendreAsync(geste, typeRole, o.Role, annee, ct) is { } r3)
            return $"Une erreur est survenue lors de la libération du n° de JC {o.Role} ({r3}) : rien n'est modifié.";
        await geste.EcrireAsync("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_DATE_MAJ = @jour WHERE PRCLL_NUM_PC = @num", ct,
            new SqlParameter("@jour", geste.Maintenant.Date), new SqlParameter("@num", numPc));
        return null;
    }

    private static async Task<string?> RendreAsync(GesteEnCours geste, string type, string numero, int annee, CancellationToken ct)
    {
        var rendu = await geste.RestituerNumeroAsync(new DemandeRestitution(type, numero, "Annulation demande TPG", annee), ct);
        return rendu.Code < 0 ? $"code {rendu.Code}{(rendu.Message is { Length: > 0 } m ? " : " + m : "")}" : null;
    }
}
