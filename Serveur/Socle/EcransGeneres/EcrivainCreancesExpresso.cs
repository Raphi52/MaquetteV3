using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES CRÉANCES D'UNE PC DANS L'EXPRESSO (lot 24 du plan-0b5d53ce, « Expresso 5/6 », 10/12/2026). Descripteur : PROC_CREANCEPC
// (Pont/EcransGeneres/ExpressoPc.cs) ; lignes : LecteurCreancesPc (LecteurComptesPc.cs). Mode d'emploi : EcrivainEcran.cs.
//
// SOURCE FAISANT FOI : D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmCreanceNouvelle.frm (« Ajout d'une nouvelle créance »,
// ouvert par frmCreancesReedit « Edition / Ajout » de frmGestionCreances), cmdValider_Click :911-1068 :
//   - LES CONTRÔLES (:921-1006), au mot près : « Le nom du créancier est obligatoire. » ; « L'adresse du créancier est obligatoire. » ;
//     « Représenté » : « Puisque la case 'Représenté' est cochée, le nom du mandataire est obligatoire. » / « … l'adresse du mandataire est
//     obligatoire. » ; « Au moins un montant doit être saisi pour cette créance. » ; une CONTESTATION (état 2) : « La date de saisine doit être
//     supérieure ou égale à la date de l'acte. », « Pour une créance contestée, un montant contesté doit obligatoirement être saisi. », « … un
//     type de classement doit obligatoirement être choisi. », « … une audience doit obligatoirement être choisie. », « L'heure de l'audience
//     est obligatoire. », « … le lieu où se déroulera l'audience doit être saisie. » ; la PC (Form_Activate :1202-1253 : sa date d'ouverture,
//     sinon de sauvegarde, sinon « La date d'ouverture et la date de solution sont vides pour la PC … »).
//   - L'ÉCRITURE (:1010-1060) : la créance transitoire (PlugsEtcrea.insertionGenerique, Bin Client Serveur Local\RIG_CliSerL_OutilsJud\
//     PlugsEtcrea.cls : date de création, numéro de PC, civilité « ND » à défaut, nom (128), références (32), mandataire, montants (0 -> NULL),
//     observations, état (le premier caractère de l'état choisi), heure de convocation, nature admise, nom du débiteur = le nom de la PC,
//     contestée, fichier « AMITEL ») ; sa date d'acte, et pour une contestation son cabinet, son type de classement et son lieu (:1026-1036) ;
//     puis son INTÉGRATION aussitôt (frmGestionCreances.m_InsertionCreanceRIG / m_InsertionContestRIG) -- par le socle de la V3, sans le
//     recopier (lots 8 et 27 : CreancesPcV2.IntegrerAdmissionAsync, ContestationsCreancesV2.PreparerAsync et EcrireAsync, la demande validée
//     comme EcrivainIntegrationCreances, les avis d'admission CreancesPcV2.AvisAsync) ; enfin la date de saisine de l'instance de la créance
//     (« UPDATE INSTANCE SET INSTN_DATE_SAISINE_GREFFE = … where instn_id_crtra = … », :1052).
// ÉCARTS NOMMÉS : RIG v2 choisit l'adresse du créancier et du mandataire dans sa boîte d'adresses (une ADRESSE_BASE déjà écrite, son id dans
// CRTRA_ID_ADRBS_CR) ; la saisie de la V3 porte les lignes de l'adresse (CRTRA_LIGNE_ADRESSE_CR, _CP_CR, _VILLE_CR), dont l'intégration du socle
// crée la fiche (« LE MANDATAIRE ET L'ADRESSE EN LIGNES », CreancesPcV2.cs). Le cabinet se désigne par sa date et son code (ou son numéro), comme
// « Saisir l'audience » du lot 27. Les contrôles propres à l'intégration (paramètres ETCREA, débiteur de la PC) passent après l'écriture de la
// transitoire : un refus annule tout le geste, mais « Vérifier » ne les joue pas.
// NON REPRIS (reste du lot 24, nommé au chef) : la MODIFICATION d'une créance intégrée (m_maj_creance :1070-1200 ; « Modifier une creance »,
// PROC_MODCREANCE, en couvre les montants), sa SUPPRESSION et ses rééditions (frmCreancesReedit cmdSuppr_Click), le contrôle des créances en
// attente (frmCreanceControle), la création d'un mandataire (cmdCreerAvocat_Click).
// ============================================================

/// <summary>« Créances d'une PC » (PROC_CREANCEPC) : ajouter une créance admise ou contestée et l'intégrer (voir l'en-tête).</summary>
internal sealed class EcrivainCreancesPc : IEcrivainEcran
{
    public string Procedure => "PROC_CREANCEPC";
    public string Ecran => "Créances d'une PC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string EtapePc = "Procédure", EtapeCreancier = "Créancier", EtapeMontants = "Montants", EtapeAudience = "Audience";
    internal const string ChampPc = "N° de PC", ChampEtat = "Etat", ChampCivilite = "Civilité", ChampNom = "Nom", ChampAdresse = "Adresse",
                          ChampCp = "Code postal", ChampVille = "Ville", ChampReference = "Référence", ChampRepresente = "Représenté",
                          ChampCivMand = "Civilité du mandataire", ChampNomMand = "Nom du mandataire", ChampAdrMand = "Adresse du mandataire",
                          ChampCpMand = "Code postal du mandataire", ChampVilleMand = "Ville du mandataire", ChampRefMand = "Référence du mandataire",
                          ChampNature = "Nature", ChampObservation = "Observation", ChampDateActe = "Date acte", ChampDateSaisine = "Date saisine",
                          ChampDateCabinet = "Date du cabinet", ChampCabinet = "Cabinet", ChampHeure = "Heure", ChampClassement = "Type de classement",
                          ChampLieu = "Lieu audience";

    /// <summary>Les montants de la saisie et leur colonne de CREANCE_TRANSITOIRE (PlugsEtcrea.insertionGenerique).</summary>
    internal static readonly (string Libelle, string Colonne)[] Montants =
    [
        ("Priv. échu", "CRTRA_ADMIS_PRIVI_ECHU"), ("Priv. non échu", "CRTRA_ADMIS_PRIVI_NONECHU"), ("Provisionnel privilégié", "CRTRA_ADMIS_PRIVI_PROVISIONNEL"),
        ("Chiro. échu", "CRTRA_ADMIS_CHIRO_ECHU"), ("Chiro. non échu", "CRTRA_ADMIS_CHIRO_NONECHU"), ("Provisionnel chirographaire", "CRTRA_ADMIS_CHIRO_PROVISIONNEL"),
        ("Super privilégié", "CRTRA_ADMIS_SUPER_PRIVI_ECHU"), ("Rejeté", "CRTRA_REJETE"),
    ];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => CreationV2.Saisi(geste, etape, champ);
        var erreurs = new List<ChampEnErreur>();
        void Erreur(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));

        // La PC (Form_Activate :1209-1225).
        var saisiPc = S(EtapePc, ChampPc);
        var numero = ComptesPcExpresso.NumeroPc(saisiPc, geste.Maintenant) ?? saisiPc.ToUpperInvariant();
        string? nomPc = null;
        DateTime? ouverture = null;
        var pcTrouvee = false;
        if (saisiPc.Length == 0) Erreur(EtapePc, ChampPc, CreationV2.Obligatoire(ChampPc));
        else
        {
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) PRCLL_NOM_AFFAIRE, ISNULL(PRCLL_DATE_SAUVEGARDE, PRCLL_DATE_OUVERTURE) FROM v2.PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC = @n
                """, ct, new SqlParameter("@n", numero));
            if (await r.ReadAsync(ct)) { pcTrouvee = true; nomPc = FormeLigne.Texte(r, "PRCLL_NOM_AFFAIRE"); ouverture = r.IsDBNull(1) ? null : r.GetDateTime(1); }
        }
        if (saisiPc.Length > 0 && !pcTrouvee) Erreur(EtapePc, ChampPc, "Le n° de PC indiqué n'existe pas dans RIG.");
        else if (pcTrouvee && ouverture is null)
            Erreur(EtapePc, ChampPc, $"La date d'ouverture et la date de solution sont vides pour la PC {numero}. Cette information est indispensable pour déterminer " +
                                     "quel type d'édition doit être fait.");
        // L'état (cboEtatCreance : « 1 - Admise », « 2 - Contestée » ; Left(…, 1)).
        var etat = S(EtapePc, ChampEtat) is { Length: > 0 } etatSaisi ? etatSaisi[..1] : "";
        if (etat is not ("1" or "2")) Erreur(EtapePc, ChampEtat, "L'état de la créance : « 1 - Admise » ou « 2 - Contestée ».");
        var contestee = etat == "2";

        // Le créancier et son mandataire (:921-956).
        if (S(EtapeCreancier, ChampNom).Length == 0) Erreur(EtapeCreancier, ChampNom, "Le nom du créancier est obligatoire.");
        if (S(EtapeCreancier, ChampAdresse).Length == 0) Erreur(EtapeCreancier, ChampAdresse, "L'adresse du créancier est obligatoire.");
        // L'adresse de RIG v2 vient de sa boîte d'adresses (une ADRESSE_BASE, code postal et ville compris) ; celle de la V3 est saisie en lignes, que
        // l'intégration exige complètes (ContestationsCreancesV2.PreparerAsync : « l'adresse du créancier (ou du mandataire) est manquante ») : le code
        // postal et la ville se contrôlent ici, sur leur champ, avant toute écriture (mesuré au banc du 10/12/2026 : le refus tombait sur « N° de PC »).
        foreach (var champ in new[] { ChampCp, ChampVille })
            if (S(EtapeCreancier, champ).Length == 0) Erreur(EtapeCreancier, champ, "L'adresse du créancier est obligatoire : son code postal et sa ville.");
        var represente = CriteresConsultation.OuiNon(S(EtapeCreancier, ChampRepresente)) == true;
        if (represente && S(EtapeCreancier, ChampNomMand).Length == 0)
            Erreur(EtapeCreancier, ChampNomMand, "Puisque la case 'Représenté' est cochée, le nom du mandataire est obligatoire.");
        if (represente && S(EtapeCreancier, ChampAdrMand).Length == 0)
            Erreur(EtapeCreancier, ChampAdrMand, "Puisque la case 'Représenté' est cochée, l'adresse du mandataire est obligatoire.");
        if (represente)
            foreach (var champ in new[] { ChampCpMand, ChampVilleMand })
                if (S(EtapeCreancier, champ).Length == 0)
                    Erreur(EtapeCreancier, champ, "Puisque la case 'Représenté' est cochée, l'adresse du mandataire est obligatoire : son code postal et sa ville.");

        // Les montants (:958-962) : 0 ou vide -> NULL (insertionGenerique, IIf(… = 0, "", …)).
        var montants = new Dictionary<string, decimal?>();
        foreach (var (libelle, colonne) in Montants)
        {
            montants[colonne] = null;
            if (S(EtapeMontants, libelle) is not { Length: > 0 } texteMontant) continue;
            if (CriteresConsultation.Montant(texteMontant) is not { } m || m < 0) { Erreur(EtapeMontants, libelle, "Votre saisie n'est pas compatible avec le type de la zone."); continue; }
            if (decimal.Round(m, 2) != 0m) montants[colonne] = decimal.Round(m, 2, MidpointRounding.AwayFromZero);
        }
        if (montants.Values.All(m => m is null) && !erreurs.Any(x => x.Champ.StartsWith(EtapeMontants, StringComparison.Ordinal)))
            Erreur(EtapeMontants, Montants[0].Libelle, "Au moins un montant doit être saisi pour cette créance.");

        // Les dates et l'audience (:964-1006).
        DateTime? Date(string champ, bool requise = false)
        {
            if (S(EtapeAudience, champ) is not { Length: > 0 } texteDate) return null;
            var d = CreationV2.Date(texteDate) ?? CriteresConsultation.Date(texteDate);
            if (d is null) Erreur(EtapeAudience, champ, "La date ne se lit pas (jj/mm/aaaa).");
            return d;
        }
        var dateActe = Date(ChampDateActe) ?? geste.Maintenant.Date;
        var dateSaisine = Date(ChampDateSaisine) ?? geste.Maintenant.Date;
        int? idCabinet = null;
        string heure = S(EtapeAudience, ChampHeure).Replace("h", ":", StringComparison.OrdinalIgnoreCase), classement = "", lieu = "";
        if (contestee)
        {
            if (dateActe.Date > dateSaisine.Date) Erreur(EtapeAudience, ChampDateSaisine, "La date de saisine doit être supérieure ou égale à la date de l'acte.");
            if (montants["CRTRA_REJETE"] is null) Erreur(EtapeMontants, "Rejeté", "Pour une créance contestée, un montant contesté doit obligatoirement être saisi.");
            classement = S(EtapeAudience, ChampClassement).Split(" - ", 2)[0].Trim();
            if (classement.Length == 0) Erreur(EtapeAudience, ChampClassement, "Pour une créance contestée, un type de classement doit obligatoirement être choisi.");
            else
            {
                await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.TYPE_CLASSEMENT WHERE R_TYPECLASSE_VALEUR = @c", ct, new SqlParameter("@c", classement));
                if (await r.ReadAsync(ct) && r.GetInt32(0) == 0) Erreur(EtapeAudience, ChampClassement, $"« {classement} » n'est pas un type de classement de la base du greffe.");
            }
            // L'audience : le cabinet choisi (cmdAudience_Click :779-807, AUDIENCE_CABINET) -- son numéro, ou sa date et son code.
            var cabinet = S(EtapeAudience, ChampCabinet);
            var dateCabinet = Date(ChampDateCabinet);
            if (cabinet.Length == 0) Erreur(EtapeAudience, ChampCabinet, "Pour une créance contestée, une audience doit obligatoirement être choisie.");
            else
            {
                var parNumero = int.TryParse(cabinet, NumberStyles.None, CultureInfo.InvariantCulture, out var n);
                await using var r = await geste.LireAsync(parNumero
                    ? "SELECT TOP (1) AUDNC_ID_ADNC, AUDNC_HEURE FROM v2.AUDIENCE_CABINET WHERE AUDNC_ID_ADNC = @n"
                    : "SELECT TOP (1) AUDNC_ID_ADNC, AUDNC_HEURE FROM v2.AUDIENCE_CABINET WHERE AUDNC_AUDIENCE = 0 AND ISNULL(AUDNC_CODE_CABINET, '') = @c AND AUDNC_DATE = @d ORDER BY AUDNC_ID_ADNC",
                    ct, new SqlParameter("@n", n), new SqlParameter("@c", cabinet), new SqlParameter("@d", (object?)dateCabinet ?? DBNull.Value));
                if (await r.ReadAsync(ct))
                {
                    idCabinet = r.GetInt32(0);
                    if (heure.Length == 0) heure = FormeLigne.Texte(r, "AUDNC_HEURE").Trim();
                }
                else Erreur(EtapeAudience, ChampCabinet, parNumero ? $"Aucun cabinet n° {cabinet} dans la base du greffe." :
                    dateCabinet is null ? "Le cabinet se désigne par son numéro, ou par son code et la « Date du cabinet »." : $"Aucun cabinet « {cabinet} » le {dateCabinet:dd/MM/yyyy}.");
            }
            if (heure.Length == 0) Erreur(EtapeAudience, ChampHeure, "L'heure de l'audience est obligatoire.");
            else if (!System.Text.RegularExpressions.Regex.IsMatch(heure, "^([01]?[0-9]|2[0-3]):[0-5][0-9]$"))
                Erreur(EtapeAudience, ChampHeure, "L'heure saisie n'est pas valide. Elle doit être de la forme 'hh:mm'");
            lieu = S(EtapeAudience, ChampLieu);
            if (lieu.Length == 0) lieu = await ComptesPcExpresso.ParametreGreffeAsync(geste, "GRPAR_LIEU_CONTEST_CREANCE", ct) ?? "";
            if (lieu.Length == 0) lieu = await FacturationV2.ReglageAsync(geste, ContestationsCreancesV2.RegLieu, ct) ?? "";
            if (lieu.Length == 0) Erreur(EtapeAudience, ChampLieu, "Pour une créance contestée, le lieu où se déroulera l'audience doit être saisie.");
        }
        if (erreurs.Count > 0)
            return IssueGeste.Refuser($"Créance non enregistrée : {erreurs.Count} champ{(erreurs.Count > 1 ? "s" : "")} à corriger, en rouge.", erreurs);

        // La créance transitoire (PlugsEtcrea.insertionGenerique ; puis sa date d'acte et, contestée, son audience, :1026-1043).
        static object? Dq(string s, int n) => s.Trim().Length == 0 ? null : (s.Trim().Length > n ? s.Trim()[..n] : s.Trim());
        var valeurs = new Dictionary<string, object?>
        {
            ["CRTRA_DATE_CREATION"] = geste.Maintenant, ["CRTRA_NUM_PC"] = numero.Length > 10 ? numero[..10] : numero,
            ["CRTRA_CIVILITE_CR"] = Dq(S(EtapeCreancier, ChampCivilite), 10) ?? "ND", ["CRTRA_NOM_CR"] = Dq(S(EtapeCreancier, ChampNom), 128),
            ["CRTRA_LIGNE_ADRESSE_CR"] = Dq(S(EtapeCreancier, ChampAdresse).Replace("\r", "", StringComparison.Ordinal).Replace('\n', ' '), 255),
            ["CRTRA_CP_CR"] = Dq(S(EtapeCreancier, ChampCp), 32), ["CRTRA_VILLE_CR"] = Dq(S(EtapeCreancier, ChampVille), 255),
            ["CRTRA_REFERENCES_CR"] = Dq(S(EtapeCreancier, ChampReference), 32),
            ["CRTRA_CIVILITE_MAND"] = represente ? Dq(S(EtapeCreancier, ChampCivMand), 10) ?? "ND" : "ND",
            ["CRTRA_NOM_MAND"] = represente ? Dq(S(EtapeCreancier, ChampNomMand), 128) : null,
            ["CRTRA_LIGNE_ADRESSE_MAND"] = represente ? Dq(S(EtapeCreancier, ChampAdrMand).Replace("\r", "", StringComparison.Ordinal).Replace('\n', ' '), 255) : null,
            ["CRTRA_CP_MAND"] = represente ? Dq(S(EtapeCreancier, ChampCpMand), 32) : null, ["CRTRA_VILLE_MAND"] = represente ? Dq(S(EtapeCreancier, ChampVilleMand), 255) : null,
            ["CRTRA_REF_MAND"] = represente ? Dq(S(EtapeCreancier, ChampRefMand), 32) : null, ["CRTRA_TOTAL_DECLARE"] = null,
            ["CRTRA_OBSERVATIONS"] = Dq(S(EtapeMontants, ChampObservation), 1000), ["CRTRA_ETAT_CREANCE"] = etat, ["CRTRA_HEURE_CONVOC"] = Dq(heure, 20),
            ["CRTRA_NATURE_CREANCE_ADM"] = Dq(S(EtapeMontants, ChampNature), 128), ["CRTRA_NOM_DEBITEUR"] = Dq(nomPc ?? "", 100),
            ["CRTRA_CREANCE_IS_CONTESTE"] = contestee, ["CRTRA_NOM_FICHIER"] = "AMITEL", ["CRTRA_DATE_ACTE"] = dateActe.Date,
            ["CRTRA_ID_CAB"] = contestee ? idCabinet : null, ["CRTRA_TYPE_CLASSEMENT"] = contestee ? Dq(classement, 10) : null,
            ["CRTRA_LIEU_CONTEST_CREANCE"] = contestee ? Dq(lieu, 255) : null,
        };
        foreach (var (colonne, montant) in montants) valeurs[colonne] = montant;
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.CREANCE_TRANSITOIRE", ct);
        // CRTRA_INTEG_APRES, que RIG v2 laisse à son DEFAULT (0) : CreationV2.DefautsRigDev.
        var id = await CreationV2.InsererAsync(geste, "v2.CREANCE_TRANSITOIRE", "CRTRA_ID_CRTRA",
            valeurs.Where(v => colonnes.Count == 0 || colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        var t = await CreancesPcV2.TransitoireAsync(geste, id, ct)
            ?? throw new InvalidOperationException($"Créance transitoire {id} : introuvable juste après son insertion.");

        var traces = new List<TraceGeste>();
        string message;
        var demandes = new List<int>();
        if (contestee)
        {
            // m_InsertionContestRIG : l'instance de la contestation, ses parties, son appel, ses évènements, sa facture (ContestationsCreancesV2).
            var (prevu, refusControle) = await ContestationsCreancesV2.PreparerAsync(geste, t, new ContestationsCreancesV2.Audience(null, "", "", "", "", "", "", null), ct);
            if (prevu is null)
                return IssueGeste.Refuser(string.Join(" ", refusControle.Select(x => x.Message)),
                    [.. refusControle.Select(x => IssueGeste.Champ(EtapePc, ChampPc, x.Message))]);
            var (integree, refus) = await ContestationsCreancesV2.EcrireAsync(geste, prevu, editionDuDebiteur: true, ct);
            if (refus is not null) return refus;
            if (integree is null) return IssueGeste.Refuser("La contestation n'a pas pu être intégrée : rien n'est enregistré.");
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V' WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", integree.Demande.Id));
            traces.Add(integree.Trace);
            demandes.Add(integree.Demande.Id);
            message = $"Contestation de {t.Nom} sur la PC {numero} (contesté {CriteresConsultation.Euros(montants["CRTRA_REJETE"])}) intégrée : instance {integree.NumRole}" +
                      (integree.NumRepertoire is { Length: > 0 } rep ? $" (répertoire {rep})" : "") + $", évènements {string.Join(", ", integree.Evenements)}, " +
                      $"{integree.Editions} édition{(integree.Editions > 1 ? "s" : "")} dans la file des éditions, {integree.Facture}.";
        }
        else
        {
            // m_InsertionCreanceRIG : la créance PC et son créancier (CreancesPcV2), puis la demande validée et les avis d'admission.
            var (creance, erreur, _) = await CreancesPcV2.IntegrerAdmissionAsync(geste, t, ct);
            if (creance is null) return IssueGeste.Refuser(CreancesPcV2.EchecIntegration(erreur ?? "intégration impossible"));
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ETAT_DEMANDE = 'V' WHERE DMND_ID_DMND = @id", ct, new SqlParameter("@id", creance.Demande.Id));
            traces.Add(CreancesPcV2.Trace(t, creance));
            demandes.Add(creance.Demande.Id);
            var admis = montants.Where(m => m.Key != "CRTRA_REJETE" && m.Value is not null).Sum(m => m.Value!.Value);
            message = $"Créance n° {creance.NumeroOrdre} de la PC {creance.NumPc} ajoutée pour {t.Nom} (admis {CriteresConsultation.Euros(admis)}).";
            var (avis, refusAvis) = await CreancesPcV2.AvisAsync(geste, [(t, creance)], ct);
            if (refusAvis is not null) return IssueGeste.Refuser(refusAvis);
            if (avis is not null)
            {
                traces.Add(new TraceGeste("demande", $"la demande {avis.Demande.Numero} ({avis.Nom})", avis.Demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                    new { Pc = avis.NumPc, Editions = avis.Editions }));
                message += $" Avis d'admission : {avis.Editions - 1} avis et le bordereau dans la file des éditions (demande {avis.Demande.Numero}).";
                demandes.Add(avis.Demande.Id);
            }
        }
        // La date de saisine de l'instance de la créance (:1052).
        if (await DemandeClotureeV2.ColonneAsync(geste, "v2.INSTANCE", "INSTN_ID_CRTRA", ct))
            await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_DATE_SAISINE_GREFFE = @d WHERE INSTN_ID_CRTRA = @id", ct,
                new SqlParameter("@d", dateSaisine.Date), new SqlParameter("@id", id));
        return new IssueGeste.Fait(message, [.. traces], [id.ToString(CultureInfo.InvariantCulture)])
        {
            Editions = await EditionsV2.DuGesteAsync(geste, [.. demandes], ct),
        };
    }
}
