using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES COMPTES DES PROCÉDURES COLLECTIVES DANS L'EXPRESSO (lot 24 du plan-0b5d53ce, « Expresso 5/6 », 10/12/2026). Descripteurs :
// Pont/EcransGeneres/ExpressoPc.cs ; lignes : LecteurComptesPc.cs. Mode d'emploi : EcrivainEcran.cs (une transaction par geste, le journal
// des gestes du socle, les contrôles avant toute écriture, les champs et lignes en rouge).
//
// SOURCE FAISANT FOI : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso ; les objets qu'il crée :
// OutilsAffaire, OutilsArrivee et OutilsDemande (Source\VB6\Bin Client Serveur Local\RIG_CliSerL_Outils\OutilsDemande.cls:341-431 : la
// demande FACT à l'état V, focus 1, état de processus 1, éditée, validée maintenant) -- par le socle (CreationV2.CreerDemandeAvecArriveeAsync :
// numéro DMD, arrivée ARRD, catégorie FACT, ligne du rapport général close à V ; décision du plan, lot 5), comme le lot 22 ; ENCAISSEMENT et
// VENTILATION (GestesGestionCommerciale.InsererEncaissementAsync, ENCAISSEMENT.cls Insertion :518-578 ; NF525 par SignatureNf525V2).
//
// « Provision multi-compte PC » (PROC_PCENCAISS, frmPCEncaiss.frm) -- EcrivainProvisionMultiComptePc :
//   - L'ENCAISSEMENT (m_VerifierSaisie :1300-1328, cboReglement_Validate :729-772, txtMontant_Validate :1724-1777) : le tiers payeur, un
//     payeur PRINCIPAL (RedimForm :629-666, « SELECT * FROM PAYEUR WHERE PYEUR_IS_PRINCIPAL = 1 ») ; le mode, un mode de saisie hors RBT et PV
//     (m_cboInit :676-715 ; « Le mode de paiement saisie n'est pas valide. ») ; le montant (« Le champs MONTANT ne peut être vide. »,
//     « Un encaissement ne peut avoir un montant égal à 0. », « Vous ne pouvez pas ajouter un encaissement négatif. ») ; le payeur hors
//     espèces (« Le payeur n'est pas renseigné. ») ; la date d'encaissement d'un virement seulement (type VI, sinon maintenant), pas après
//     aujourd'hui ni avant le mois qui suit la dernière TVA validée (CmdValiderGlobal_Click :1366-1385).
//   - LA GRILLE (m_RemplirGrid :1059-1189) : les comptes PC actifs qui ont une facture ou une ventilation du tiers payeur jusqu'à la date du
//     relevé (TPG : demandées au Trésor ce jour-là avec « Date d'envoi exacte », sinon avant le lendemain) ; restant dû = facturé (TPG : les
//     seules factures demandées au Trésor) - ventilé ; seuls les comptes au restant dû positif. La V3 propose la grille au premier « Suivant »
//     (ResultatGeste.Propositions), comme RIG v2 la remplit après « Suite » ; « Proposition automatique » (cmdPropAuto_Click :851-929,
//     m_TrouverCombinaison :931-986) remplit les montants des comptes dont les restants dus soldent le montant, sinon la meilleure
//     combinaison qui ne le dépasse pas.
//   - LES CONTRÔLES DE LA VENTILATION (CmdValiderGlobal_Click :1330-1385) : un compte et un montant valide par ligne (« Vérifiez qu'un compte et
//     un montant valide (>0) soit saisi pour chaque ventilation. ») ; le total égal au montant (« Le total des ventilations saisi est
//     supérieur au montant de l'encaissement. » / « … inférieur … ») ; « À clôturer » seulement si |montant + solde global| <= rompu
//     (GridVentilation_Click :1619-1664 : « Ce compte ne peut être cloturé. Au moins un autre tiers-payeur est en dû sur ce compte. »).
//   - L'ÉCRITURE (m_Creation_Demande :1191-1298, CmdValiderGlobal_Click :1387-1459) : l'affaire « VENTILATION du mandataire : <payeur> », son
//     arrivée et sa demande FACT « VENTILATION du mandataire <payeur> » ; l'encaissement (date, banque, payeur, arrivée, utilisateur, mode,
//     montant, titre ; commentaire « TPG » pour le TPG) ; une ventilation par compte ventilé (affaire, client, tiers payeur, date d'encaissement,
//     demande au Trésor = aujourd'hui pour le TPG) ; un compte « À clôturer » passe en sommeil (CLIENT.Statut = « S », date de modification).
// « Saisie rapide de factures PC » et « … d'actes d'huissiers » (PROC_FACTPCMASSE, PROC_FACTPCMASSEACTE, frmFactPCEnMasse.frm, strMode « ACTE »)
//   -- EcrivainFacturesPc : UNE facture par geste ; la grille de RIG v2 est le mode « Par lot » de la saisie (une ligne par facture, chacune
//   dans sa transaction, refusée en rouge sans arrêter les autres, comme cmdFacturer_Click :140-247 qui compte les factures non créées).
//   - LES CONTRÔLES (SSDBRFactures_BeforeColUpdate :545-735, m_VerifCompte :737-766, m_VerifArticle :768-821, SSDBRFactures_BeforeUpdate
//     :836-855, SSDBRFactures_KeyDown/KeyPress :880-934, m_ChargePayeurs :500-541) : le compte, un client compte PC actif (« Aucun client PC
//     actif ne correspond à cet abrégé ! », un numéro de PC « 26RJ0080 » se lit par m_AutoCreeNumPC) ; l'article, principal ou titre, actif,
//     en vigueur (« Aucun article ne correspond à ce code ! ») ; le commentaire si GRPAR_COMMENTAIRE_COMPTE_PC (« La saisie de la ligne en
//     cours n'est pas complète. Le commentaire est obligatoire. ») ; aucun montant négatif ; un titre, ou un article HUIS/NOTI/JOUR (PUHT,
//     BODACC, TTC), ou le mode actes (PUHT, BODACC, TTC) ne se saisit pas ; le TTC saisi recalcule le PUHT et ne descend pas sous les
//     débours et le BODACC ; le tiers payeur, un payeur principal ou « DEBITEUR » (« Aucun tiers payeur ne correspond à cet abrégé. ») ;
//     sans payeur par défaut du greffe, l'outil est bloqué (« Aucun payeur par défaut n'a été défini pour le greffe. »).
//   - L'ÉCRITURE (m_NouvelleFactTotal :1004-1318) : l'affaire « FACTURE du compte client : <compte> - Saisie en masse », son arrivée, sa demande
//     FACT facturée « FACTURE du Cmpt N° <compte> » ; l'article (PR : PUHT, débours en « autres », BODACC, INPI à 0, TTC saisis ; LIBRE : le
//     commentaire en libellé, « . » en commentaire ; TI : le titre à 0 puis sa composition aux prix de l'article) ; la facture par le socle
//     (FacturationV2.EcrireAsync, EcritureFactures.FacturerDemandeAsync : le tiers payeur choisi -- DEBITEUR : le payeur du client, créé s'il
//     manque, EcritureFactures.PayeurDuClientAsync --, la NF525) ; la référence (EXPRESSO_SAISIRREFRAPIDE = 1) ; la désignation sans « PM »
//     (:1156-1159) ; la ligne d'édition FACT_3_IMP de la demande (m_CreerLigneEdition, sinon frmGenererLigneEdition.Generer_Ligne_Edition :1257-1264 ;
//     GestesGestionCommerciale.LigneEditionFactureAsync).
// « Tiers payeur par défaut » (PROC_PAYEURAFFECT, frmAffectPyeurPC.frm) -- EcrivainTiersPayeurDefautPc : la PC ou la prévention par son numéro
//   ou l'abrégé de son compte (txtNumPC_Validate :446-556) ; « Ce N° de PC n'existe pas. » ; le compte ne se change que si la PC est au compte
//   d'attente 99999999 (:520-531), un compte PC actif de type C (TxtAbregeclient_Validate :320-403 : « La saisie d'un client est obligatoire. »,
//   « Un abrégé client ne peut faire plus de 8 caractères. », « L'abrégé saisi est soit erroné, soit correspond à un client en sommeil, soit à
//   un client qui n'est pas de type PC. ») qu'aucune autre PC n'utilise ; le payeur, principal ou « DEBITEUR » (créé s'il manque, cmdValider_Click
//   :249-253) ; la gestion simplifiée des tiers payeurs bloque l'outil (Form_Activate :281-301). L'écriture : « UPDATE PROCEDURE_COLLECTIVE SET
//   PRCLL_ID_PYEUR, PRCLL_ID_CLIEN » ou « UPDATE PREVENTION SET PREVE_ID_PYEUR, PREVE_ID_CLIEN » (:255-262).
// « Liste des encaissements PC » (PROC_PCLENCAISS, frmPCListeEncaiss.frm, cmdImprimer_Click :146-189) -- EcrivainListeEncaissementsPc : l'état
//   Crystal Expresso_PCListeEncaiss.rpt sur la requête de RIG v2, posé dans la file des éditions.
//
// ÉCARTS ET NON REPRIS (nommés) : RIG v2 crée l'affaire, l'arrivée et la demande sur une autre connexion, hors de sa transaction ; la V3 écrit
// tout dans la transaction du geste. La trace JET 320 de l'abandon d'une saisie (cmdAnnuler_Click) n'a pas d'objet : rien n'est écrit. Le
// récapitulatif de la saisie rapide (m_EditerRecap :1320-1437, Expresso_RecapFactMasse.rpt, après toutes les factures du lot) : la V3 n'a pas
// de geste de fin de lot -- les factures créées sont dans la liste de l'écran (reste au chef). « Tiers payeur par défaut » : RIG v2 avertit puis
// DEMANDE CONFIRMATION avant de donner à la PC un compte déjà utilisé par une autre PC ; la saisie de la V3 n'a pas de question : elle le refuse.
// Saisie rapide : sans payeur par défaut du greffe, RIG v2 grise tout l'outil ; la V3 ne refuse (au même message) que la facture sans payeur saisi
// ni payeur de sa PC -- les autres ont leur payeur sans lui.
// ============================================================

/// <summary>Ce que les gestes des comptes PC partagent : le numéro de PC, les payeurs et comptes, la demande FACT d'Expresso, la grille saisie.</summary>
internal static class ComptesPcExpresso
{
    /// <summary>Le numéro complet d'une PC saisie en abrégé (m_AutoCreeNumPC, ModGeneral.bas:1267-1306 : « 26RJ0080 » -> « 2026RJ0080 ») ;
    /// null si la saisie n'est pas un numéro de PC (DetectComptePC, :1368-1420).</summary>
    internal static string? NumeroPc(string saisie, DateTime aujourdhui)
        => LecteurLettresChequesComptes.NumeroPc(saisie, aujourdhui) is { } n ? n.Cle[..4] + n.Nature.ToUpperInvariant() + n.Cle[4..] : null;

    /// <summary>L'abrégé d'un compte PC saisi : un numéro de PC perd son siècle (« Mid(m_AutoCreeNumPC(x), 3) », frmFactPCEnMasse.frm:741) ;
    /// sinon la saisie telle quelle.</summary>
    internal static string AbregeCompte(string saisie, DateTime aujourdhui)
        => NumeroPc(saisie, aujourdhui) is { } complet ? complet[2..] : saisie.Trim().ToUpperInvariant();

    internal sealed record Payeur(int Id, string Abrege, string Libelle);

    /// <summary>Un payeur PRINCIPAL par son abrégé (« SELECT * FROM PAYEUR WHERE PYEUR_IS_PRINCIPAL = 1 »).</summary>
    internal static async Task<Payeur?> PayeurPrincipalAsync(GesteEnCours geste, string abrege, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) Id, Abrege, ISNULL(Libelle, '') FROM fac.PayeurNomme
            WHERE EstPrincipal = 1 AND UPPER(LTRIM(RTRIM(Abrege))) = UPPER(@a) ORDER BY Id
            """, ct, new SqlParameter("@a", abrege.Trim()));
        return await r.ReadAsync(ct) ? new Payeur(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim()) : null;
    }

    internal sealed record ComptePc(int Id, string Abrege, string Designation, string? Civilite, string? Groupe, string? Statut, string? Type,
                                    string? NumeroCompte);

    /// <summary>Un client compte PC par son abrégé, ou par son identifiant ; sa désignation « civilité nom prénom » (Designation_Facturation,
    /// frmFactPCEnMasse.frm:1156).</summary>
    internal static async Task<ComptePc?> CompteAsync(GesteEnCours geste, string? abrege, int? id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) Id, Abrege, LTRIM(RTRIM(CONCAT(ISNULL(RTRIM(Civilite), ''), ' ', ISNULL(RTRIM(Nom), ''), ' ', ISNULL(RTRIM(Prenom), '')))),
                   Civilite, Groupe, Statut, Type, NumeroCompte
            FROM fac.ClientNomme WHERE {(id is null ? "Abrege = @x AND EstComptePc = 1" : "Id = @x")} ORDER BY Id
            """, ct, new SqlParameter("@x", (object?)id ?? abrege ?? ""));
        if (!await r.ReadAsync(ct)) return null;
        string? T(int i) => r.IsDBNull(i) ? null : r.GetString(i).Trim() is { Length: > 0 } t ? t : null;
        return new ComptePc(r.GetInt32(0), r.GetString(1).Trim(), System.Text.RegularExpressions.Regex.Replace(r.GetString(2), " +", " "),
            T(3), T(4), T(5), T(6), T(7));
    }

    /// <summary>
    /// L'affaire, l'arrivée et la demande FACT validée qu'Expresso crée avant d'écrire (OutilsAffaire, OutilsArrivee, OutilsDemande.Creer :
    /// libellé de l'affaire et utilisateur créateur, demande nommée, éditée, facturée si <paramref name="facturee"/>,
    /// validée maintenant), par le socle. Rend la demande et son arrivée, ou le refus de la numérotation.
    /// </summary>
    internal static async Task<(CreationV2.DemandeCreee? Demande, int? Arrivee, string? Refus)> DemandeFactAsync(GesteEnCours geste, string libelleAffaire,
        string nomDemande, bool facturee, CancellationToken ct)
    {
        var (demande, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, "FACT", "V", ct);
        if (demande is null) return (null, null, refus ?? "La demande n'a pas pu être créée : rien n'est enregistré.");
        await geste.EcrireAsync("UPDATE rcs.Affaire SET Libelle = LEFT(@libelle, 255), IdCompteCreateur = @agent WHERE Id = @id", ct,
            new SqlParameter("@libelle", libelleAffaire), new SqlParameter("@agent", (object?)await DemandesRcs.CompteAsync(geste, ct) ?? DBNull.Value), new SqlParameter("@id", demande.IdAffaire));
        await geste.EcrireAsync("UPDATE rcs.Demande SET Nom = LEFT(@nom, 255), EstArriveeSaisie = 0, EstEditee = 1, EstFacturee = @facturee, ValideeLe = @maintenant WHERE Id = @id", ct,
            new SqlParameter("@nom", nomDemande), new SqlParameter("@facturee", facturee), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
        int? arrivee = null;
        await using (var r = await geste.LireAsync("SELECT IdArrivee FROM rcs.Demande WHERE Id = @id", ct, new SqlParameter("@id", demande.Id)))
            arrivee = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
        return (demande, arrivee, null);
    }

    /// <summary>Une valeur de GREFFE_PARAMETRE (soc.ParametreGreffe en V3) ; null si absente.</summary>
    internal static async Task<string?> ParametreGreffeAsync(GesteEnCours geste, string colonne, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "soc.ParametreGreffe", ct)) return null;
        await using var r = await geste.LireAsync("SELECT TOP (1) CONVERT(nvarchar(200), Valeur) FROM soc.ParametreGreffe WHERE Colonne = @c", ct,
            new SqlParameter("@c", colonne));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : null;
    }

    /// <summary>Un booléen de GREFFE_PARAMETRE (« 1 », « True ») ; faux s'il est absent.</summary>
    internal static async Task<bool> OptionGreffeAsync(GesteEnCours geste, string colonne, CancellationToken ct)
        => await ParametreGreffeAsync(geste, colonne, ct) is { } v && (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));

    /// <summary>Le rompu du greffe (GRPAR_ROMPU), 0 sans paramètre.</summary>
    internal static async Task<decimal> RompuAsync(GesteEnCours geste, CancellationToken ct)
        => CriteresConsultation.Montant(await ParametreGreffeAsync(geste, "GRPAR_ROMPU", ct)) ?? 0m;

    /// <summary>m_RenvoyerDernierMoisTVA (ModGeneral.bas) : le premier jour du mois qui suit la dernière période de TVA validée (PARAMETRE_FACTURATION
    /// « T<mm><aaaa> », la requête de GestesGestionCommerciale.TesterDateAsync) ; null sans période validée.</summary>
    internal static async Task<DateTime?> ApresDerniereTvaAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Code FROM fac.ReglageFacturation WHERE Code LIKE 'T%4' ORDER BY DateEffet DESC, Id DESC", ct);
        if (await r.ReadAsync(ct) && r.GetString(0) is { Length: >= 7 } ident
            && int.TryParse(ident.AsSpan(1, 2), CultureInfo.InvariantCulture, out var mois) && int.TryParse(ident.AsSpan(3, 4), CultureInfo.InvariantCulture, out var annee)
            && mois is >= 1 and <= 12)
            return new DateTime(annee, mois, 1).AddMonths(1);
        return null;
    }

    /// <summary>Une ligne d'une liste saisie (TypeChamp.ListeEditable) : son rang (1 = la première) et ses cellules par titre de colonne.</summary>
    internal sealed record LigneListe(int Rang, IReadOnlyDictionary<string, string> Cellules)
    {
        public string this[string colonne] => Cellules.TryGetValue(colonne, out var v) ? v.Trim() : "";
    }

    /// <summary>Les lignes de la liste saisie <paramref name="texte"/> (le tableau JSON d'objets de web/src/ecrans/formes/ListeEditable.tsx) ; une
    /// ligne toute vide ne compte pas ; null si le texte ne se lit pas.</summary>
    internal static List<LigneListe>? Lignes(string texte)
    {
        if (texte.Trim().Length == 0) return [];
        List<Dictionary<string, JsonElement>>? lues;
        try { lues = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(texte); }
        catch (JsonException) { return null; }
        var lignes = new List<LigneListe>();
        for (var i = 0; i < (lues?.Count ?? 0); i++)
        {
            var cellules = lues![i].Where(c => c.Key != "id")
                .ToDictionary(c => c.Key, c => c.Value.ValueKind == JsonValueKind.String ? c.Value.GetString() ?? "" : c.Value.ToString(), StringComparer.Ordinal);
            if (cellules.Values.Any(v => v.Trim().Length > 0)) lignes.Add(new LigneListe(i + 1, cellules));
        }
        return lignes;
    }

    /// <summary>Une liste saisie en texte JSON (une ligne par objet, une clé par colonne), pour proposer une grille. Les colonnes accentuées
    /// (« N° PC », « Restant dû ») restent en clair, comme la grille que l'écran renvoie ; les caractères sensibles du HTML restent échappés.</summary>
    internal static string EnJson(IEnumerable<IReadOnlyDictionary<string, string>> lignes) => JsonSerializer.Serialize(lignes, EnClair);

    private static readonly JsonSerializerOptions EnClair = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    internal static string Montant(decimal m) => m.ToString("0.00", CultureInfo.InvariantCulture);

    internal static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}

/// <summary>« Provision multi-compte PC » (PROC_PCENCAISS) : un encaissement ventilé sur plusieurs comptes PC d'un tiers payeur (voir l'en-tête).</summary>
internal sealed class EcrivainProvisionMultiComptePc : IEcrivainEcran
{
    public string Procedure => "PROC_PCENCAISS";
    public string Ecran => "Provision multi-compte PC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string EtapeEncaissement = "Encaissement", EtapeVentilation = "Ventilation";
    internal const string ChampTiers = "Tiers payeur", ChampReleve = "Date d'envoi du relevé", ChampExacte = "Date d'envoi exacte",
                          ChampMode = "Mode de paiement", ChampMontant = "Montant", ChampPayeur = "Payeur", ChampBanque = "Banque", ChampTitre = "N° de titre",
                          ChampDate = "Date d'encaissement", ChampAuto = "Proposition automatique", ChampComptes = "Comptes PC";
    internal const string ColCompte = "Compte", ColNumPc = "N° PC", ColDu = "Restant dû", ColMontant = "Montant", ColCloturer = "À clôturer";

    /// <summary>Un compte PC de la grille (m_RemplirGrid) : son restant dû pour le tiers payeur et son solde global (m_RetournerSolde).</summary>
    internal sealed record CompteDu(int Client, string Abrege, string NumPc, decimal Du, decimal SoldeGlobal);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string champ) => CreationV2.Saisi(geste, EtapeEncaissement, champ);
        var erreurs = new List<ChampEnErreur>();
        void Erreur(string champ, string message) => erreurs.Add(IssueGeste.Champ(EtapeEncaissement, champ, message));

        ComptesPcExpresso.Payeur? tiers = null;
        if (S(ChampTiers) is not { Length: > 0 } abregeTiers) Erreur(ChampTiers, CreationV2.Obligatoire(ChampTiers));
        else if ((tiers = await ComptesPcExpresso.PayeurPrincipalAsync(geste, abregeTiers, ct)) is null)
            Erreur(ChampTiers, "Aucun tiers payeur principal ne correspond à cet abrégé.");
        var releve = CreationV2.Date(S(ChampReleve)) ?? CriteresConsultation.Date(S(ChampReleve));
        if (releve is null) Erreur(ChampReleve, S(ChampReleve).Length == 0 ? CreationV2.Obligatoire(ChampReleve) : "La date d'envoi du relevé ne se lit pas (jj/mm/aaaa).");
        var exacte = CriteresConsultation.OuiNon(S(ChampExacte)) == true;

        // Le mode (m_cboInit : hors RBT et PV, utilisable en saisie) et son type (RecupTypePaiement : VI ouvre la date d'encaissement).
        string? mode = null, typeMode = null, libelleMode = null;
        if (S(ChampMode) is not { Length: > 0 } codeMode) Erreur(ChampMode, "Le mode de réglement n'est pas renseigné.");
        else
        {
            var code = codeMode.Split(" - ", 2)[0].Trim();
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) Code, TypeMode, ISNULL(Libelle, '') FROM fac.ModePaiement
                WHERE Code = @m AND TypeMode <> 'RBT' AND Code <> 'PV' AND EstActif = 1
                """, ct, new SqlParameter("@m", code));
            if (await r.ReadAsync(ct)) { mode = r.GetString(0).Trim(); typeMode = r.IsDBNull(1) ? "" : r.GetString(1).Trim(); libelleMode = r.GetString(2).Trim(); }
            else Erreur(ChampMode, "Le mode de paiement saisie n'est pas valide.");
        }
        decimal montant = 0;
        if (S(ChampMontant) is not { Length: > 0 } texteMontant) Erreur(ChampMontant, "Le champs MONTANT ne peut être vide.");
        else if (CriteresConsultation.Montant(texteMontant) is not { } m) Erreur(ChampMontant, "Votre saisie n'est pas compatible avec le type de la zone.");
        else if (decimal.Round(m, 2) == 0m) Erreur(ChampMontant, "Un encaissement ne peut avoir un montant égal à 0.");
        else if (m < 0) Erreur(ChampMontant, "Vous ne pouvez pas ajouter un encaissement négatif.");
        else montant = decimal.Round(m, 2, MidpointRounding.AwayFromZero);
        // m_VerifierSaisie (:1302) : le payeur, hors espèces (« esp » dans le libellé du mode).
        if (mode is not null && !$"{mode} - {libelleMode}".Contains("esp", StringComparison.OrdinalIgnoreCase) && S(ChampPayeur).Length == 0)
            Erreur(ChampPayeur, "Le payeur n'est pas renseigné.");
        // La date d'encaissement : un virement seulement (cboReglement_Validate :763-770), sinon maintenant ; contrôlée si elle n'est pas du jour.
        var date = geste.Maintenant.Date;
        if (typeMode == "VI" && S(ChampDate) is { Length: > 0 } texteDate)
        {
            if ((CreationV2.Date(texteDate) ?? CriteresConsultation.Date(texteDate)) is not { } d) Erreur(ChampDate, "La date d'encaissement ne se lit pas (jj/mm/aaaa).");
            else date = d.Date;
        }
        if (date != geste.Maintenant.Date)
        {
            if (date > geste.Maintenant.Date) Erreur(ChampDate, "La date de l'encaissement ne peut être supérieure à la date du jour.");
            else if (await ComptesPcExpresso.ApresDerniereTvaAsync(geste, ct) is { } ouverte && date < ouverte)
                Erreur(ChampDate, "La date de l'encaissement ne peut être inférieure à la dernière période de TVA validée.");
        }
        if (erreurs.Count > 0) return IssueGeste.Refuser($"Encaissement non enregistré : {erreurs.Count} champ{(erreurs.Count > 1 ? "s" : "")} à corriger, en rouge.", erreurs);

        // La grille (m_RemplirGrid) : les comptes PC débiteurs du tiers payeur à la date du relevé.
        var comptes = await ComptesDusAsync(geste, tiers!, releve!.Value, exacte, ct);
        var saisie = CreationV2.Saisi(geste, EtapeVentilation, ChampComptes);
        var lignes = ComptesPcExpresso.Lignes(saisie);
        if (lignes is null)
            return IssueGeste.Refuser("La grille des comptes ne se lit pas : ressaisissez-la.",
                [IssueGeste.Champ(EtapeVentilation, ChampComptes, "La grille des comptes ne se lit pas : ressaisissez-la.")]);
        if (lignes.Count == 0)
        {
            if (comptes.Count == 0)
                return IssueGeste.Refuser($"Aucun compte PC n'a de restant dû pour le tiers payeur {tiers!.Abrege} au {ComptesPcExpresso.Jour(releve.Value)}.",
                    [IssueGeste.Champ(EtapeEncaissement, ChampReleve, $"Aucun compte PC n'a de restant dû pour le tiers payeur {tiers.Abrege} à cette date.")]);
            // La grille de RIG v2 après « Suite » : proposée dans le champ resté vide, montants vides (ou ceux de la proposition automatique).
            var choisis = CriteresConsultation.OuiNon(S(ChampAuto)) == true ? Combinaison(comptes, montant) : [];
            var grille = comptes.Select((c, i) => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
            {
                [ColCompte] = c.Abrege, [ColNumPc] = c.NumPc, [ColDu] = ComptesPcExpresso.Montant(c.Du),
                [ColMontant] = choisis.Contains(i) ? ComptesPcExpresso.Montant(c.Du) : "", [ColCloturer] = "",
            });
            var proposition = ComptesPcExpresso.EnJson(grille);
            geste.Proposer(EtapeVentilation, ChampComptes, proposition);
            return (IssueGeste.Refus)IssueGeste.Refuser($"{comptes.Count} compte{(comptes.Count > 1 ? "s" : "")} PC du tiers payeur {tiers!.Abrege} à ventiler : saisissez le montant de chaque compte.",
                [IssueGeste.Champ(EtapeVentilation, ChampComptes, "Saisissez le montant ventilé sur chaque compte.")])
                with { Propositions = new Dictionary<string, string> { [GesteEcran.Cle(EtapeVentilation, ChampComptes)] = proposition } };
        }

        // Les contrôles de la ventilation (CmdValiderGlobal_Click :1330-1364), ligne par ligne.
        var rompu = await ComptesPcExpresso.RompuAsync(geste, ct);
        var ventilees = new List<(CompteDu Compte, decimal Montant, bool Cloturer)>();
        var refus = new List<string>();
        foreach (var l in lignes)
        {
            var texte = l[ColMontant];
            if (texte.Length == 0 || CriteresConsultation.Montant(texte) is { } zero && zero == 0m)
            {
                if (CriteresConsultation.OuiNon(l[ColCloturer]) == true) refus.Add($"Ligne {l.Rang} : un compte non ventilé ne se clôture pas.");
                continue;
            }
            var abrege = l[ColCompte];
            if (comptes.FirstOrDefault(c => c.Abrege.Equals(abrege, StringComparison.OrdinalIgnoreCase)) is not { } compte)
            {
                refus.Add($"Ligne {l.Rang} ({abrege}) : ce compte n'a pas de restant dû pour le tiers payeur {tiers!.Abrege} à la date du relevé.");
                continue;
            }
            if (CriteresConsultation.Montant(texte) is not { } m || m <= 0m)
            {
                refus.Add($"Ligne {l.Rang} ({abrege}) : Vérifiez qu'un compte et un montant valide (>0) soit saisi pour chaque ventilation.");
                continue;
            }
            var montantLigne = decimal.Round(m, 2, MidpointRounding.AwayFromZero);
            var cloturer = CriteresConsultation.OuiNon(l[ColCloturer]) == true;
            if (cloturer && Math.Abs(montantLigne + compte.SoldeGlobal) > rompu)
                refus.Add($"Ligne {l.Rang} ({abrege}) : Ce compte ne peut être cloturé. Au moins un autre tiers-payeur est en dû sur ce compte.");
            else ventilees.Add((compte, montantLigne, cloturer));
        }
        if (refus.Count == 0 && ventilees.Count == 0) refus.Add("Une ou plusieurs des ventilations saisies sont incorrectes : saisissez le montant ventilé sur au moins un compte.");
        var total = ventilees.Sum(v => v.Montant);
        if (refus.Count == 0 && total > montant) refus.Add("Le total des ventilations saisi est supérieur au montant de l'encaissement.");
        if (refus.Count == 0 && total < montant) refus.Add("Le total des ventilations saisi est inférieur au montant de l'encaissement.");
        if (refus.Count > 0)
            return IssueGeste.Refuser(string.Join(" ", refus), [IssueGeste.Champ(EtapeVentilation, ChampComptes, string.Join(" ", refus))]);

        // L'écriture (m_Creation_Demande, puis l'encaissement, ses ventilations et les comptes clôturés).
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var (demande, arrivee, refusDemande) = await ComptesPcExpresso.DemandeFactAsync(geste, $"VENTILATION du mandataire : {tiers!.Abrege}",
            $"VENTILATION du mandataire {tiers.Abrege}", facturee: false, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        var tpg = tiers.Abrege.Equals("TPG", StringComparison.OrdinalIgnoreCase);
        var encaissement = await GestesGestionCommerciale.InsererEncaissementAsync(geste, montant, date, mode!, S(ChampTitre), S(ChampBanque), S(ChampPayeur),
            tpg ? "TPG" : null, arrivee, utilisateur, ct);
        var traces = new List<TraceGeste>();
        foreach (var (compte, montantLigne, cloturer) in ventilees)
        {
            await geste.InsererAsync("v2.VENTILATION", "VENTI_ID_VENTI", new Dictionary<string, object?>
            {
                ["VENTI_ID_PYEUR"] = tiers.Id, ["VENTI_ID_ENCMT"] = encaissement, ["VENTI_ID_AFFRE"] = demande.IdAffaire, ["VENTI_ID_CLIEN"] = compte.Client,
                ["VENTI_MONTANT"] = montantLigne, ["VENTI_DATE_DEMANDE_TPG"] = tpg ? geste.Maintenant.Date : null, ["VENTI_DATE_VENTILATION"] = date,
            }, ct);
            if (cloturer)
            {
                await geste.EcrireAsync("UPDATE fac.Client SET Statut = 'S', ModifieLe = @m WHERE Id = @id", ct,
                    new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", compte.Client));
                traces.Add(new TraceGeste("client", $"le compte PC {compte.Abrege}", compte.Client.ToString(CultureInfo.InvariantCulture), "a modifie",
                    new { Statut = "A" }, new { Statut = "S", Geste = "clôture à la provision multi-compte" }));
            }
        }
        var cle = encaissement.ToString(CultureInfo.InvariantCulture);
        traces.Insert(0, new TraceGeste("encaissement", $"l'encaissement n° {cle}", cle, "a cree", null,
            new { Montant = montant, Mode = mode, TiersPayeur = tiers.Abrege, Demande = demande.Numero, Affaire = demande.IdAffaire,
                  Ventilations = string.Join(", ", ventilees.Select(v => $"{v.Compte.Abrege} {ComptesPcExpresso.Montant(v.Montant)}")) }));
        var clotures = ventilees.Where(v => v.Cloturer).Select(v => v.Compte.Abrege).ToList();
        return new IssueGeste.Fait($"Encaissement n° {cle} de {CriteresConsultation.Euros(montant)} ({mode}) ventilé sur {ventilees.Count} compte" +
                                   $"{(ventilees.Count > 1 ? "s" : "")} PC du tiers payeur {tiers.Abrege} : " +
                                   string.Join(", ", ventilees.Select(v => $"{v.Compte.Abrege} {CriteresConsultation.Euros(v.Montant)}")) +
                                   (clotures.Count > 0 ? $" ; mis en sommeil : {string.Join(", ", clotures)}" : "") + ".",
            [.. traces], [cle]);
    }

    /// <summary>m_RemplirGrid (:1059-1189) : les comptes PC actifs du tiers payeur, leur restant dû positif et leur solde global (m_RetournerSolde
    /// :1910-1941), par numéro de PC.</summary>
    internal static async Task<List<CompteDu>> ComptesDusAsync(GesteEnCours geste, ComptesPcExpresso.Payeur tiers, DateTime releve, bool exacte,
        CancellationToken ct)
    {
        var tpg = tiers.Abrege.Equals("TPG", StringComparison.OrdinalIgnoreCase);
        var jour = releve.Date;
        var fin = jour.AddDays(1).AddSeconds(-1); // CDInf : 23:59:59 du jour
        var filtreTpg = !tpg ? "" : exacte
            ? "AND ((f.FACTU_DATE_DEMANDE_TPG >= @jour AND f.FACTU_DATE_DEMANDE_TPG < @lendemain) OR (v.VENTI_DATE_DEMANDE_TPG >= @jour AND v.VENTI_DATE_DEMANDE_TPG < @lendemain))"
            : "AND ((f.FACTU_DATE_DEMANDE_TPG < @lendemain) OR (v.VENTI_DATE_DEMANDE_TPG < @lendemain))";
        var factTpg = !tpg ? "" : exacte ? "AND f.FACTU_DATE_DEMANDE_TPG >= @jour AND f.FACTU_DATE_DEMANDE_TPG <= @fin" : "AND f.FACTU_DATE_DEMANDE_TPG IS NOT NULL";
        var ventTpg = tpg && exacte ? "AND v.VENTI_DATE_DEMANDE_TPG >= @jour AND v.VENTI_DATE_DEMANDE_TPG <= @fin" : "";
        var comptes = new List<CompteDu>();
        await using var r = await geste.LireAsync($"""
            SELECT pc.NumeroProcedure AS PRCLL_NUM_PC, pc.Id, pc.Abrege,
                   (SELECT COUNT(*) FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = pc.Id AND f.FACTU_ID_PYEUR = @p AND f.FACTU_DATE_CREATION <= @fin {factTpg}) AS Nb,
                   ISNULL((SELECT SUM(ROUND(f.FACTU_MONTANT_TTC, 2)) FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = pc.Id AND f.FACTU_ID_PYEUR = @p
                           AND f.FACTU_DATE_CREATION <= @fin {factTpg}), 0) AS Ttc,
                   ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = pc.Id AND v.VENTI_ID_PYEUR = @p
                           AND v.VENTI_DATE_VENTILATION <= @fin {ventTpg}), 0) AS Encaisse,
                   ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v WHERE v.VENTI_ID_CLIEN = pc.Id AND v.VENTI_DATE_VENTILATION <= @fin), 0)
                   - ISNULL((SELECT SUM(f.FACTU_MONTANT_TTC) FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = pc.Id AND f.FACTU_DATE_CREATION <= @fin), 0) AS SoldeGlobal
            FROM (
                SELECT DISTINCT p.NumeroProcedure, c.Id, c.Abrege
                FROM pcol.ProcedureCollective AS p INNER JOIN fac.ClientNomme AS c ON p.IdClient = c.Id
                LEFT JOIN v2.FACTURE AS f ON f.FACTU_ID_CLIEN = c.Id
                LEFT JOIN v2.VENTILATION AS v ON v.VENTI_ID_CLIEN = c.Id
                WHERE c.Statut = 'A' AND c.EstComptePc = 1
                  AND ((f.FACTU_ID_PYEUR = @p AND f.FACTU_DATE_CREATION <= @fin) OR (v.VENTI_ID_PYEUR = @p AND v.VENTI_DATE_VENTILATION <= @fin))
                  {filtreTpg}) AS pc
            ORDER BY pc.NumeroProcedure
            """, ct, new SqlParameter("@p", tiers.Id), new SqlParameter("@fin", fin), new SqlParameter("@jour", jour), new SqlParameter("@lendemain", jour.AddDays(1)));
        while (await r.ReadAsync(ct))
        {
            var nb = r.GetInt32(3);
            var ttc = Convert.ToDecimal(r.GetValue(4), CultureInfo.InvariantCulture);
            var encaisse = Convert.ToDecimal(r.GetValue(5), CultureInfo.InvariantCulture);
            if (!(nb > 0 || encaisse < 0)) continue;
            var du = ttc - encaisse;
            if (du > 0)
                comptes.Add(new CompteDu(r.GetInt32(1), r.GetString(2).Trim(), FormeLigne.Texte(r, "PRCLL_NUM_PC"), decimal.Round(du, 2),
                    decimal.Round(Convert.ToDecimal(r.GetValue(6), CultureInfo.InvariantCulture), 2)));
        }
        return comptes;
    }

    /// <summary>La proposition automatique (cmdPropAuto_Click, m_TrouverCombinaison :931-986) : les comptes, dans l'ordre de la grille, dont les
    /// restants dus soldent exactement <paramref name="montant"/> ; sinon la meilleure combinaison qui ne le dépasse pas (strMeilleureCombi).
    /// Rend les rangs choisis.</summary>
    internal static HashSet<int> Combinaison(IReadOnlyList<CompteDu> comptes, decimal montant)
    {
        var soldes = comptes.Select(c => (long)decimal.Round(c.Du * 100m)).ToArray();
        var cible = (long)decimal.Round(montant * 100m);
        var courante = new List<int>();
        List<int> meilleure = [];
        long meilleurMontant = 0;
        var pas = 0;
        bool Chercher(int depart, long cumul)
        {
            if (++pas > 500_000) return false; // RIG v2 a un bouton « Interrompre » : la V3 s'arrête d'elle-même sur la meilleure trouvée
            if (cumul == cible) { meilleure = [.. courante]; return true; }
            if (cumul > meilleurMontant) { meilleurMontant = cumul; meilleure = [.. courante]; }
            for (var i = depart; i < soldes.Length; i++)
            {
                if (cumul + soldes[i] > cible) continue;
                courante.Add(i);
                if (Chercher(i + 1, cumul + soldes[i])) return true;
                courante.RemoveAt(courante.Count - 1);
            }
            return false;
        }
        Chercher(0, 0);
        return [.. meilleure];
    }
}

/// <summary>La saisie rapide de factures PC (frmFactPCEnMasse.frm) : une facture par geste, la grille de RIG v2 étant le mode « Par lot » (voir
/// l'en-tête). <see cref="Actes"/> : le mode « ACTE » (Saisie rapide d'actes d'huissiers).</summary>
internal abstract class EcrivainFacturesPc : IEcrivainEcran
{
    public abstract string Procedure { get; }
    public abstract string Ecran { get; }
    protected abstract bool Actes { get; }
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string Etape = "Facture";
    internal const string ChampCompte = "Compte", ChampArticle = "Code article", ChampCommentaire = "Commentaire", ChampReference = "Référence",
                          ChampPuht = "PUHT", ChampDebours = "Débours", ChampBodacc = "BODACC", ChampTtc = "TTC", ChampPayeur = "T. Payeur";

    /// <summary>m_ChargePayeurs (:526-534), au mot près.</summary>
    internal const string SansPayeurGreffe = "Aucun payeur par défaut n'a été défini pour le greffe. Veuillez sélectionner un payeur par défaut dans l'outil de gestion des paramètres globaux.";

    /// <summary>Un article de la grille (ARTICLE.ChargementSQL) : son code greffe, son type, son libellé, ses prix et son taux.</summary>
    private sealed record ArticleLu(int Id, string Code, string Type, string Libelle, decimal PrixHt, decimal Debours, decimal Inpi, decimal Bodacc, double Taux);

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string champ) => CreationV2.Saisi(geste, Etape, champ);
        var erreurs = new List<ChampEnErreur>();
        void Erreur(string champ, string message) => erreurs.Add(IssueGeste.Champ(Etape, champ, message));

        // m_ChargePayeurs (:526-534) : le payeur par défaut du greffe ; RIG v2 bloque l'outil sans lui -- la V3 ne refuse que la facture qui en a
        // besoin (ni payeur saisi, ni payeur de la PC), plus bas : écart nommé en tête.
        var payeurGreffe = CriteresConsultation.Entier(await ComptesPcExpresso.ParametreGreffeAsync(geste, "GRPAR_ID_PAYEUR_DEFAUT", ct)) is { } g && g > 0 ? g : (int?)null;

        // Le compte (m_VerifCompte).
        ComptesPcExpresso.ComptePc? compte = null;
        if (S(ChampCompte) is not { Length: > 0 } saisiCompte) Erreur(ChampCompte, "La saisie de la ligne en cours n'est pas complète.");
        else if ((compte = await ComptesPcExpresso.CompteAsync(geste, ComptesPcExpresso.AbregeCompte(saisiCompte, geste.Maintenant), null, ct)) is not { Statut: "A" })
        {
            compte = null;
            Erreur(ChampCompte, "Aucun client PC actif ne correspond à cet abrégé !");
        }
        // L'article (m_VerifArticle) ; en mode actes, l'article par défaut EXPRESSO_ART_HUISSIER quand il manque (:600-602).
        var codeArticle = S(ChampArticle);
        if (codeArticle.Length == 0 && Actes) codeArticle = await FacturationV2.ReglageAsync(geste, "EXPRESSO_ART_HUISSIER", ct) ?? "";
        ArticleLu? article = null;
        if (codeArticle.Length == 0) Erreur(ChampArticle, "La saisie de la ligne en cours n'est pas complète.");
        else if ((article = await ArticleAsync(geste, codeArticle, ct)) is null) Erreur(ChampArticle, "Aucun article ne correspond à ce code !");

        // Le commentaire obligatoire (Form_Load :290-296, SSDBRFactures_BeforeUpdate :848-853).
        var commentaire = S(ChampCommentaire).Replace("¨", "", StringComparison.Ordinal);
        if (commentaire.Length > 255) commentaire = commentaire[..255];
        if (commentaire.Length == 0 && await ComptesPcExpresso.OptionGreffeAsync(geste, "GRPAR_COMMENTAIRE_COMPTE_PC", ct))
            Erreur(ChampCommentaire, "La saisie de la ligne en cours n'est pas complète. Le commentaire est obligatoire.");

        // Les montants saisis : jamais négatifs (KeyPress :928) ; certains ne se saisissent pas (KeyDown :896-917, m_CreateGrille :470-474).
        decimal? Lu(string champ)
        {
            if (S(champ) is not { Length: > 0 } t) return null;
            if (CriteresConsultation.Montant(t) is not { } m) { Erreur(champ, "Votre saisie n'est pas compatible avec le type de la zone."); return null; }
            if (m < 0) { Erreur(champ, "Un montant ne peut pas être négatif."); return null; }
            return decimal.Round(m, 2, MidpointRounding.AwayFromZero);
        }
        var puht = Lu(ChampPuht);
        var debours = Lu(ChampDebours);
        var bodacc = Lu(ChampBodacc);
        var ttc = Lu(ChampTtc);
        if (article is { Type: "TI" })
            foreach (var (champ, valeur) in new[] { (ChampPuht, puht), (ChampDebours, debours), (ChampBodacc, bodacc), (ChampTtc, ttc) })
                if (valeur is not null) Erreur(champ, "Un article titre garde les prix de sa composition : ce montant ne se saisit pas.");
        if (article is { Type: "PR" })
        {
            var bloque = Actes || article.Code.StartsWith("HUIS", StringComparison.OrdinalIgnoreCase) || article.Code.StartsWith("NOTI", StringComparison.OrdinalIgnoreCase)
                         || article.Code.StartsWith("JOUR", StringComparison.OrdinalIgnoreCase);
            if (bloque)
                foreach (var (champ, valeur) in new[] { (ChampPuht, puht), (ChampBodacc, bodacc), (ChampTtc, ttc) })
                    if (valeur is not null)
                        Erreur(champ, Actes ? "En saisie d'actes d'huissiers, seuls les débours se saisissent." : "Pour cet article (HUIS, NOTI, JOUR), seuls les débours se saisissent.");
        }

        // Le tiers payeur (colonne 9 : un payeur principal ou DEBITEUR ; vide : celui de la PC, sinon le payeur par défaut du greffe).
        var saisiPayeur = S(ChampPayeur).ToUpperInvariant();
        ComptesPcExpresso.Payeur? principal = null;
        if (saisiPayeur.Length > 0 && saisiPayeur != "DEBITEUR" && (principal = await ComptesPcExpresso.PayeurPrincipalAsync(geste, saisiPayeur, ct)) is null)
            Erreur(ChampPayeur, "Aucun tiers payeur ne correspond à cet abrégé. Si le tiers payeur souhaité est le débiteur lui-même, saisissez 'DEBITEUR'.");
        // La ligne d'édition de la facture exige l'adresse PAR DÉFAUT du client (insertion_infodest, frmGenererLigneEdition.frm:192-262) ; sans
        // elle, RIG v2 lève « Erreur à la création de la ligne d'édition » et annule la facture (m_NouvelleFactTotal :1261-1263, :1302-1305).
        if (compte is not null && !await AdresseParDefautAsync(geste, compte.Id, ct))
            Erreur(ChampCompte, "Erreur à la création de la ligne d'édition : le compte n'a pas d'adresse par défaut.");
        if (erreurs.Count > 0 || compte is null || article is null)
            return IssueGeste.Refuser($"Facture non créée : {erreurs.Count} champ{(erreurs.Count > 1 ? "s" : "")} à corriger, en rouge.", erreurs);

        // Les lignes de la facture (m_NouvelleFactTotal :1166-1249).
        var lignes = new List<FacturationV2.LigneTarifee>();
        if (article.Type == "TI")
        {
            lignes.Add(new FacturationV2.LigneTarifee(article.Code, 1, commentaire, null, "TI", article.Libelle, 0m, article.Taux, 0m, 0m, 0m, 0m));
            foreach (var (code, quantite) in await CompositionAsync(geste, article.Id, ct))
                if (await ArticleAsync(geste, code, ct, parCodeRig: true) is { } c)
                {
                    var t = decimal.Round(c.PrixHt * quantite * (decimal)(1 + c.Taux / 100), 2, MidpointRounding.AwayFromZero)
                            + (c.Bodacc + c.Inpi + c.Debours) * quantite;
                    lignes.Add(new FacturationV2.LigneTarifee(c.Code, quantite, commentaire, null, c.Type, c.Libelle, c.PrixHt, c.Taux, c.Bodacc * quantite,
                        c.Inpi * quantite, c.Debours * quantite, t) { Composant = true });
                }
        }
        else
        {
            // Les montants de la ligne (SSDBRFactures_BeforeColUpdate :612-707) : ceux de l'article, remplacés par les saisis ; le TTC saisi
            // recalcule le PUHT (:687-697), sinon le TTC suit le PUHT (:660-664).
            var d = debours ?? article.Debours + article.Inpi;
            var b = bodacc ?? article.Bodacc;
            var taux = (decimal)article.Taux;
            decimal p, total;
            if (ttc is { } saisiTtc && !Actes)
            {
                if (decimal.Round(saisiTtc - d - b, 2) < 0)
                    return IssueGeste.Refuser("Le TTC ne peut pas être inférieur aux débours et au BODACC.",
                        [IssueGeste.Champ(Etape, ChampTtc, "Le TTC ne peut pas être inférieur aux débours et au BODACC.")]);
                p = decimal.Round((saisiTtc - d - b) / (1 + taux / 100), 2, MidpointRounding.AwayFromZero);
                total = saisiTtc;
            }
            else
            {
                p = Actes ? article.PrixHt : puht ?? article.PrixHt;
                total = decimal.Round(p * (1 + taux / 100) + d + b, 2, MidpointRounding.AwayFromZero);
            }
            var libre = article.Code.Equals("LIBRE", StringComparison.OrdinalIgnoreCase);
            lignes.Add(new FacturationV2.LigneTarifee(article.Code, 1, libre ? "." : commentaire, null, "PR", libre ? commentaire : article.Libelle,
                p, article.Taux, b, 0m, d, total));
        }

        // Le tiers payeur retenu (:1121-1137) : DEBITEUR -> le payeur du client (créé s'il manque) ; vide -> celui de la PC ou de la prévention,
        // sinon le payeur par défaut du greffe.
        int payeur;
        if (saisiPayeur == "DEBITEUR")
        {
            var (idDebiteur, refusDebiteur) = await PayeurDebiteurPrevuAsync(geste, compte.Id, ct);
            if (idDebiteur is null && refusDebiteur is not null) return IssueGeste.Refuser(refusDebiteur, [IssueGeste.Champ(Etape, ChampPayeur, refusDebiteur)]);
            payeur = idDebiteur ?? 0;
        }
        else if ((principal?.Id ?? await PayeurDeLaPcAsync(geste, compte.Id, ct) ?? payeurGreffe) is { } retenu) payeur = retenu;
        else return IssueGeste.Refuser(SansPayeurGreffe, [IssueGeste.Champ(Etape, ChampPayeur, SansPayeurGreffe)]);

        // L'écriture : l'affaire, l'arrivée et la demande FACT facturée, puis la facture (socle FacturationV2).
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var (demande, _, refusDemande) = await ComptesPcExpresso.DemandeFactAsync(geste, $"FACTURE du compte client : {compte.Abrege} - Saisie en masse",
            $"FACTURE du Cmpt N° {compte.Abrege}", facturee: true, ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        if (payeur == 0)
        {
            var (cree, refusCree) = await EcritureFactures.PayeurDuClientAsync(geste, compte.Id, ct);
            if (cree is null) return IssueGeste.Refuser(refusCree!, [IssueGeste.Champ(Etape, ChampPayeur, refusCree!)]);
            payeur = cree.Value;
        }
        var (montantTva, montantTtc) = EcritureFactures.Montants(lignes.Select(l => (l.PrixUht, (decimal)l.Taux, l.Quantite, l.Bodacc, l.Inpi, l.Autre)));
        var client = new FacturationV2.ClientChoisi(compte.Id, compte.Abrege, compte.Type ?? "C", compte.Civilite ?? "", compte.Designation, null, null, ComptePc: true);
        var preparation = new FacturationV2.Preparation(client, null, lignes, [], [], null, montantTtc);
        var (facturation, _, refusFacture) = await FacturationV2.EcrireAsync(geste, preparation,
            new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire), ct, payeurFacture: payeur);
        if (facturation is null) return IssueGeste.Refuser(refusFacture ?? "La facture n'a pas pu être créée : rien n'est enregistré.");
        var numero = facturation.Facture.Numero;

        // La désignation sans « PM » (:1156-1159) et la référence de la ligne (EXPRESSO_SAISIRREFRAPIDE = 1, :1160).
        var designation = compte.Designation.StartsWith("PM ", StringComparison.OrdinalIgnoreCase) ? compte.Designation[3..] : compte.Designation;
        var references = await FacturationV2.ReglageAsync(geste, "EXPRESSO_SAISIRREFRAPIDE", ct) == "1" && S(ChampReference) is { Length: > 0 } reference
            ? (reference.Length > 255 ? reference[..255] : reference) : null;
        await geste.EcrireAsync("""
            UPDATE v2.FACTURE SET FACTU_DESIGNATION_FACTURATION = LEFT(@designation, 255), FACTU_REFERENCES_CLIENT = ISNULL(@references, FACTU_REFERENCES_CLIENT)
            WHERE FACTU_NUMERO_FACTURE = @numero
            """, ct, new SqlParameter("@designation", designation), new SqlParameter("@references", (object?)references ?? DBNull.Value),
            new SqlParameter("@numero", numero));
        // La ligne d'édition de la facture (m_CreerLigneEdition, sinon frmGenererLigneEdition.Generer_Ligne_Edition) : FACT_3_IMP de la demande.
        var destinataire = await GestesGestionCommerciale.DestinataireFactureAsync(geste, compte.Id, geste.Maintenant, ct)
            ?? throw new InvalidOperationException($"Compte {compte.Abrege} : adresse par défaut contrôlée puis introuvable dans la même transaction.");
        await GestesGestionCommerciale.LigneEditionFactureAsync(geste, demande.Id, destinataire, ct);
        var traces = facturation.Traces(null).ToList();
        traces.Add(new TraceGeste("demande", $"la demande {demande.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Nom = $"FACTURE du Cmpt N° {compte.Abrege}", Affaire = demande.IdAffaire, Mode = Actes ? "actes d'huissiers" : "factures PC" }));
        return new IssueGeste.Fait($"Compte {compte.Abrege} : facture n° {numero} de {CriteresConsultation.Euros(facturation.Facture.Ttc)} TTC " +
                                   $"(article {article.Code}{(article.Type == "TI" ? " et sa composition" : "")}, tiers payeur {await AbregePayeurAsync(geste, payeur, ct)}), " +
                                   "sa ligne d'édition FACT_3_IMP.", [.. traces], [numero]);
    }

    /// <summary>ARTICLE.ChargementSQL(code, date) : l'article principal ou titre, actif, en vigueur, par son code greffe (la liste de la grille,
    /// m_ChargeArticles :470-498), sinon par son code RIG ; ses charges (DE, IN, BO) et son taux (ArticlesTarifaires, comme FacturationV2).</summary>
    private static async Task<ArticleLu?> ArticleAsync(GesteEnCours geste, string code, CancellationToken ct, bool parCodeRig = false)
    {
        int id;
        string codeGreffe, type, libelle;
        decimal prix;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) Id AS Id, LTRIM(RTRIM(CodeArticle)),
                   LTRIM(RTRIM(TypeArticle)), ISNULL(Libelle, ''), ISNULL(PrixUnitaire, 0)
            FROM fac.Article
            WHERE CodeArticle = @c
              AND Statut = 'A' AND DateApplication <= @le {(parCodeRig ? "" : "AND TypeArticle IN ('PR', 'TI')")}
            ORDER BY DateApplication DESC
            """, ct, new SqlParameter("@c", code.Trim()), new SqlParameter("@le", geste.Maintenant.Date.AddDays(1).AddSeconds(-1))))
        {
            if (!await r.ReadAsync(ct)) return null;
            id = r.GetInt32(0);
            codeGreffe = r.GetString(1);
            type = r.IsDBNull(2) ? "" : r.GetString(2);
            libelle = r.GetString(3);
            prix = r.GetDecimal(4);
        }
        return new ArticleLu(id, codeGreffe, type, libelle, prix, (decimal)await ArticlesTarifaires.ChargeAsync(geste, id, "DE", ct),
            (decimal)await ArticlesTarifaires.ChargeAsync(geste, id, "IN", ct), (decimal)await ArticlesTarifaires.ChargeAsync(geste, id, "BO", ct),
            await ArticlesTarifaires.TauxTvaAsync(geste, id, ct));
    }

    /// <summary>La composition d'un titre (« SELECT … FROM ARTICLE_COMPOSITION … ORDER BY X_ARTCP_CLASSEMENT, ARTCL_CODE_ARTICLE_RIG », :1212).</summary>
    private static async Task<List<(string Code, int Quantite)>> CompositionAsync(GesteEnCours geste, int idTitre, CancellationToken ct)
    {
        var composition = new List<(string, int)>();
        var classement = await DemandeClotureeV2.ColonneAsync(geste, "fac.ArticleComposant", "Ordre", ct);
        await using var r = await geste.LireAsync($"""
            SELECT f.CodeArticle AS CodeArticle, ISNULL(c.Quantite, 1) FROM fac.ArticleComposant AS c
            INNER JOIN fac.Article AS f ON f.Id = c.IdArticleCompris
            WHERE c.IdArticle = @t ORDER BY {(classement ? "c.Ordre, " : "")}f.CodeArticle
            """, ct, new SqlParameter("@t", idTitre));
        while (await r.ReadAsync(ct))
            if (!r.IsDBNull(0)) composition.Add((r.GetString(0).Trim(), Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture)));
        return composition;
    }

    /// <summary>Le payeur de la PC ou de la prévention du compte (colonne 9 pré-remplie, :573-586) ; null s'il n'y en a pas.</summary>
    private static async Task<int?> PayeurDeLaPcAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) IdPayeur AS PRCLL_ID_PYEUR FROM pcol.ProcedureCollective WHERE IdClient = @c AND IdPayeur IS NOT NULL ORDER BY Id", ct,
                         new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        await using (var r = await geste.LireAsync("SELECT TOP (1) IdPayeur AS PREVE_ID_PYEUR FROM pcol.Prevention WHERE IdClient = @c AND IdPayeur IS NOT NULL ORDER BY Id", ct,
                         new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return null;
    }

    /// <summary>Le payeur DEBITEUR du client s'il existe déjà (« SELECT * FROM PAYEUR WHERE PYEUR_ID_CLIEN = », :1124) ; sinon 0 : il sera créé
    /// (CreateDebiteur) après les contrôles, par EcritureFactures.PayeurDuClientAsync. Sans adresse du client, le refus de RIG v2.</summary>
    private static async Task<(int? Id, string? Refus)> PayeurDebiteurPrevuAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM fac.PayeurNomme WHERE IdClient = @c ORDER BY Id", ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct)) return (r.GetInt32(0), null);
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM fac.AdresseDeClient WHERE IdClient = @c", ct, new SqlParameter("@c", client)))
            if (await r.ReadAsync(ct) && r.GetInt32(0) == 0)
                return (null, "Erreur lors de la création du tiers payeur de la PC à partir de son client ! L'adresse du client n'a pas été trouvé !");
        return (0, null);
    }

    private static async Task<bool> AdresseParDefautAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM fac.AdresseDeClient WHERE IdClient = @c AND ParDefaut = 1", ct, new SqlParameter("@c", client));
        return await r.ReadAsync(ct) && r.GetInt32(0) > 0;
    }

    private static async Task<string> AbregePayeurAsync(GesteEnCours geste, int payeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(Abrege, '') FROM fac.PayeurNomme WHERE Id = @p", ct, new SqlParameter("@p", payeur));
        return await r.ReadAsync(ct) ? r.GetString(0).Trim() : payeur.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>« Saisie rapide de factures PC » (PROC_FACTPCMASSE, frmFactPCEnMasse.frm).</summary>
internal sealed class EcrivainFacturesPcEnMasse : EcrivainFacturesPc
{
    public override string Procedure => "PROC_FACTPCMASSE";
    public override string Ecran => "Saisie rapide de factures PC";
    protected override bool Actes => false;
}

/// <summary>« Saisie rapide d'actes d'huissiers » (PROC_FACTPCMASSEACTE, frmFactPCEnMasse.frm en strMode « ACTE », frmLeft.frm:846-850).</summary>
internal sealed class EcrivainActesHuissiersPc : EcrivainFacturesPc
{
    public override string Procedure => "PROC_FACTPCMASSEACTE";
    public override string Ecran => "Saisie rapide d'actes d'huissiers";
    protected override bool Actes => true;
}

/// <summary>« Tiers payeur par défaut » (PROC_PAYEURAFFECT, frmAffectPyeurPC.frm) : le compte et le payeur par défaut d'une PC (voir l'en-tête).</summary>
internal sealed class EcrivainTiersPayeurDefautPc : IEcrivainEcran
{
    public string Procedure => "PROC_PAYEURAFFECT";
    public string Ecran => "Tiers payeur par défaut";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string EtapeProcedure = "Procédure", EtapeCompte = "Compte PC et payeur";
    internal const string ChampPc = "N° PC", ChampCompte = "Compte", ChampPayeur = "Payeur";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        // Form_Activate (:281-301) : la gestion simplifiée des tiers payeurs limite l'outil à la consultation.
        if (await ComptesPcExpresso.OptionGreffeAsync(geste, "GRPAR_GESTION_TP_SIMPLIFIE", ct))
            return IssueGeste.Refuser("Vous utilisez actuellement le mode 'Gestion simplifiée des tiers-payeurs'. Cet outil est donc limité à la consultation " +
                                      "afin d'éviter d'avoir plusieurs tiers-payeur sur une même PC.");
        var saisiPc = CreationV2.Saisi(geste, EtapeProcedure, ChampPc);
        if (saisiPc.Length == 0) return IssueGeste.Refuser("Ce N° de PC n'existe pas.", [IssueGeste.Champ(EtapeProcedure, ChampPc, CreationV2.Obligatoire(ChampPc))]);
        // txtNumPC_Validate (:462-475) : la PC par son numéro ou l'abrégé de son compte, sinon la prévention.
        var numero = ComptesPcExpresso.NumeroPc(saisiPc, geste.Maintenant) ?? saisiPc.ToUpperInvariant();
        var (id, numeroLu, clientPc, payeurPc, prevention) = await ProcedureAsync(geste, numero, ct);
        if (id is null) return IssueGeste.Refuser("Ce N° de PC n'existe pas.", [IssueGeste.Champ(EtapeProcedure, ChampPc, "Ce N° de PC n'existe pas.")]);

        var erreurs = new List<ChampEnErreur>();
        var actuel = clientPc is { } c0 ? await ComptesPcExpresso.CompteAsync(geste, null, c0, ct) : null;
        // Le compte : il ne se change que si la PC est au compte d'attente 99999999 (:520-531).
        var client = clientPc;
        var saisiCompte = CreationV2.Saisi(geste, EtapeCompte, ChampCompte);
        if (saisiCompte.Length == 0) erreurs.Add(IssueGeste.Champ(EtapeCompte, ChampCompte, "La saisie d'un client est obligatoire."));
        else
        {
            var abrege = ComptesPcExpresso.AbregeCompte(saisiCompte, geste.Maintenant);
            if (actuel is not null && actuel.Abrege.Equals(abrege, StringComparison.OrdinalIgnoreCase)) { /* inchangé */ }
            else if (actuel is not null && actuel.NumeroCompte != "99999999")
                erreurs.Add(IssueGeste.Champ(EtapeCompte, ChampCompte, $"Cette PC a déjà son compte ({actuel.Abrege}) : RIG v2 ne le change que pour une PC au compte d'attente 99999999."));
            else if (abrege.Length > 8) erreurs.Add(IssueGeste.Champ(EtapeCompte, ChampCompte, "Un abrégé client ne peut faire plus de 8 caractères."));
            else if (await ComptesPcExpresso.CompteAsync(geste, abrege, null, ct) is not { Statut: not "S", Type: "C" } nouveau)
                erreurs.Add(IssueGeste.Champ(EtapeCompte, ChampCompte, "L'abrégé saisi est soit erroné, soit correspond à un client en sommeil, soit à un client qui n'est pas de type PC."));
            else if (await NombreProceduresAsync(geste, nouveau.Id, prevention, ct) is var n and > 0)
                erreurs.Add(IssueGeste.Champ(EtapeCompte, ChampCompte, $"Ce compte PC ({nouveau.Abrege}) est déjà utilisé par {n}{(n > 1 ? " autres PC." : " autre PC.")} " +
                                                                    "Un compte PC ne peux être lié qu'a une seule PC métier."));
            else client = nouveau.Id;
        }
        // Le payeur : un payeur principal ou DEBITEUR.
        var saisiPayeur = CreationV2.Saisi(geste, EtapeCompte, ChampPayeur).ToUpperInvariant();
        ComptesPcExpresso.Payeur? principal = null;
        if (saisiPayeur.Length == 0) erreurs.Add(IssueGeste.Champ(EtapeCompte, ChampPayeur, CreationV2.Obligatoire(ChampPayeur)));
        else if (saisiPayeur != "DEBITEUR" && (principal = await ComptesPcExpresso.PayeurPrincipalAsync(geste, saisiPayeur, ct)) is null)
            erreurs.Add(IssueGeste.Champ(EtapeCompte, ChampPayeur, "Aucun tiers payeur ne correspond à cet abrégé. Si le tiers payeur souhaité est le débiteur lui-même, saisissez 'DEBITEUR'."));
        if (erreurs.Count > 0) return IssueGeste.Refuser($"Affectation non enregistrée : {erreurs.Count} champ{(erreurs.Count > 1 ? "s" : "")} à corriger, en rouge.", erreurs);
        if (client is not { } idClient) return IssueGeste.Refuser("Cette PC n'a pas de compte : saisissez-le.", [IssueGeste.Champ(EtapeCompte, ChampCompte, "La saisie d'un client est obligatoire.")]);

        int payeur;
        if (principal is not null) payeur = principal.Id;
        else
        {
            var (debiteur, refus) = await EcritureFactures.PayeurDuClientAsync(geste, idClient, ct);
            if (debiteur is null) return IssueGeste.Refuser(refus!, [IssueGeste.Champ(EtapeCompte, ChampPayeur, refus!)]);
            payeur = debiteur.Value;
        }
        if (!prevention && payeur != payeurPc && await MotifPayeurVerrouilleAsync(geste, idClient, id.Value, ct) is { } verrou)
            return IssueGeste.Refuser(verrou, [IssueGeste.Champ(EtapeCompte, ChampPayeur, verrou)]);
        await geste.EcrireAsync(prevention
            ? "UPDATE pcol.Prevention SET IdPayeur = @p, IdClient = @c WHERE Id = @id"
            : "UPDATE pcol.ProcedureCollective SET IdPayeur = @p, IdClient = @c WHERE Id = @id", ct,
            new SqlParameter("@p", payeur), new SqlParameter("@c", idClient), new SqlParameter("@id", id.Value));
        var objet = prevention ? $"la prévention {numeroLu}" : $"la PC {numeroLu}";
        var compte = await ComptesPcExpresso.CompteAsync(geste, null, idClient, ct);
        return IssueGeste.Ecrit($"{(prevention ? "Prévention" : "PC")} {numeroLu} : payeur par défaut {saisiPayeur} (écritures futures), compte {compte?.Abrege}.",
            [id.Value.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("affaire", objet, id.Value.ToString(CultureInfo.InvariantCulture), "a modifie",
                new { Payeur = payeurPc, Client = clientPc }, new { Payeur = payeur, PayeurAbrege = saisiPayeur, Client = idClient, Compte = compte?.Abrege }));
    }

    /// <summary>
    /// Le tiers payeur d'une PC engagée dans une demande au Trésor ne se change plus (lot 24 du plan-30d57fd7, 31/12/2026) : le motif, ou null.
    /// RIG v2 2026.6.6, TpgDemandeTresor.MotifPayeurVerrouille (:251-398), que l'étape « Facture » appelle quand elle change le payeur par défaut de
    /// la PC (OPE_FACTURE_INFOS.cs:201) ; la V3 le change ici. Une demande établie, transmise ou payée ; sinon une demande de l'ancien processus
    /// (FACTU_DATE_DEMANDE_TPG) que les ventilations du Trésor ne couvrent pas. RIG v2 lie aussi une demande par ses écritures (TPG_ECRITURE), que
    /// la V3 ne tient pas : la procédure de la ligne de demande suffit, elle y est toujours.
    /// </summary>
    private static async Task<string?> MotifPayeurVerrouilleAsync(GesteEnCours geste, int client, int pc, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.NumeroDemande FROM fac.LigneDemandeTresor AS l INNER JOIN fac.DemandeTresor AS d ON d.Id = l.IdDemandeTresor
            WHERE l.IdProcedure = @pc AND d.Etat IN ('E', 'T', 'P') ORDER BY d.Etat, d.Id DESC
            """, ct, new SqlParameter("@pc", pc)))
            if (await r.ReadAsync(ct))
                return $"Cette PC est engagée dans la demande au Trésor {r.GetString(0)} : son tiers payeur ne peut plus être modifié. Il le redeviendra lorsque cette demande aura été annulée.";
        if (!(await EditionsV2.ColonnesAsync(geste, "v2.FACTURE", ct)).Contains("FACTU_DATE_DEMANDE_TPG")) return null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) x.Jour
            FROM (SELECT f.FACTU_DATE_DEMANDE_TPG AS Jour, SUM(f.FACTU_MONTANT_TTC) AS Facture,
                         ISNULL((SELECT SUM(v.VENTI_MONTANT) FROM v2.VENTILATION AS v INNER JOIN fac.PayeurNomme AS p ON p.Id = v.VENTI_ID_PYEUR
                                 WHERE v.VENTI_ID_CLIEN = @c AND p.Abrege = 'TPG' AND v.VENTI_DATE_DEMANDE_TPG = f.FACTU_DATE_DEMANDE_TPG), 0) AS Regle
                  FROM v2.FACTURE AS f WHERE f.FACTU_ID_CLIEN = @c AND f.FACTU_DATE_DEMANDE_TPG IS NOT NULL GROUP BY f.FACTU_DATE_DEMANDE_TPG) AS x
            WHERE x.Facture > 0 AND x.Regle < x.Facture ORDER BY x.Jour DESC
            """, ct, new SqlParameter("@c", client)))
            return await r.ReadAsync(ct)
                ? $"Cette PC est engagée dans une demande au Trésor du {r.GetDateTime(0):dd/MM/yyyy}, faite dans l'ancien processus et non soldée : son tiers payeur ne peut plus être modifié. " +
                  "Il le redeviendra lorsque cette demande aura été réglée."
                : null;
    }

    /// <summary>La PC (puis la prévention) par son numéro ou l'abrégé de son compte : son id, son numéro, son client, son payeur.</summary>
    private static async Task<(int? Id, string Numero, int? Client, int? Payeur, bool Prevention)> ProcedureAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) p.Id AS PRCLL_ID_PRCLL, p.NumeroProcedure AS PRCLL_NUM_PC, p.IdClient AS PRCLL_ID_CLIEN, p.IdPayeur AS PRCLL_ID_PYEUR FROM pcol.ProcedureCollective AS p
            LEFT JOIN fac.ClientNomme AS c ON c.Id = p.IdClient WHERE p.NumeroProcedure = @n OR c.Abrege = @n ORDER BY p.Id
            """, ct, new SqlParameter("@n", numero)))
            if (await r.ReadAsync(ct))
                return (r.GetInt32(0), FormeLigne.Texte(r, "PRCLL_NUM_PC"), CriteresConsultation.EntierDe(r, "PRCLL_ID_CLIEN"), CriteresConsultation.EntierDe(r, "PRCLL_ID_PYEUR"), false);
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) p.Id AS PREVE_ID_PREVE, p.NumeroPrevention AS PREVE_NUM_PRV, p.IdClient AS PREVE_ID_CLIEN, p.IdPayeur AS PREVE_ID_PYEUR FROM pcol.Prevention AS p
            LEFT JOIN fac.ClientNomme AS c ON c.Id = p.IdClient WHERE p.NumeroPrevention = @n OR c.Abrege = @n ORDER BY p.Id
            """, ct, new SqlParameter("@n", numero)))
            if (await r.ReadAsync(ct))
                return (r.GetInt32(0), FormeLigne.Texte(r, "PREVE_NUM_PRV"), CriteresConsultation.EntierDe(r, "PREVE_ID_CLIEN"), CriteresConsultation.EntierDe(r, "PREVE_ID_PYEUR"), true);
        return (null, numero, null, null, false);
    }

    /// <summary>NombrePcUtilisantCeCOmpte (:405-420) : les PC (ou préventions) déjà au compte.</summary>
    private static async Task<int> NombreProceduresAsync(GesteEnCours geste, int client, bool prevention, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(prevention ? "SELECT COUNT(*) FROM pcol.Prevention WHERE IdClient = @c" : "SELECT COUNT(*) FROM pcol.ProcedureCollective WHERE IdClient = @c",
            ct, new SqlParameter("@c", client));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
    }
}

/// <summary>« Liste des encaissements PC » (PROC_PCLENCAISS, frmPCListeEncaiss.frm) : « Visualiser » pose l'état de la période (voir l'en-tête).</summary>
internal sealed class EcrivainListeEncaissementsPc : IEcrivainEcran
{
    public string Procedure => "PROC_PCLENCAISS";
    public string Ecran => "Liste des encaissements PC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de la liste des encaissements PC : RIG v2 n'a que « {Visualiser} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        var (du, au) = LecteurListeEncaissementsPc.Periode(valeurs.Critere(LecteurListeEncaissementsPc.CriterePeriode), geste.Maintenant);
        if (au < du) return IssueGeste.Refuser("La date de fin ne peut pas être inférieure à la date de début.",
            [new ChampEnErreur(LecteurListeEncaissementsPc.CriterePeriode, "La date de fin ne peut pas être inférieure à la date de début.")]);
        var (n, total) = await LecteurListeEncaissementsPc.CompterAsync(geste, du, au, ct);
        // « If Not rstRecordset.EOF » (:171) : sans encaissement, RIG v2 n'ouvre pas l'état.
        if (n == 0) return IssueGeste.Refuser("Aucun encaissement PC n'a été trouvé sur cette période.");
        var titre = $"Liste des encaissements PC du {ComptesPcExpresso.Jour(du)} au {ComptesPcExpresso.Jour(au)}";
        var requete = "select encmt_montant, encmt_date_encaissement, encmt_designation_payeur, pyeur_abrege, pyeur_libelle, encmt_mode_paiement," +
                      "venti_montant , clien_abrege, clien_nom from encaissement inner join ventilation on encmt_id_encmt = venti_id_encmt " +
                      "inner join client on venti_id_clien = clien_id_clien inner join payeur on pyeur_id_pyeur = venti_id_pyeur " +
                      "inner join procedure_collective on prcll_id_clien = clien_id_clien Where clien_is_compte_pc = 1 " +
                      $"and encmt_date_encaissement between '{du:yyyy-MM-dd} 00:00:00' and '{au:yyyy-MM-dd} 23:59:59'" +
                      "order by pyeur_abrege, prcll_num_pc, encmt_date_encaissement";
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("PCLENCAISS", titre, "Expresso_PCListeEncaiss.rpt", requete, n, total), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{titre} : {n} ventilation{(n > 1 ? "s" : "")}, {CriteresConsultation.Euros(total)}, placée dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Etat = "Expresso_PCListeEncaiss.rpt", Lignes = n, Total = total })], [cle])
            { Editions = [edition] };
    }
}

/// <summary>
/// « État des comptes PC » (PROC_PCETAT, frmEtatCptPC.frm, menu PCETAT de frmLeft.frm:831-835) : « Visualiser » (cmdImprimer_Click :176-366) pose
/// l'état Crystal de RIG v2 -- Expresso_EtatCptesPC.rpt par PC, Expresso_EtatCptesPCParPayeur.rpt par tiers payeur -- titré « Etat des comptes PC
/// arrêté au &lt;date&gt; », dans la file des éditions (EditionsEtatsV2.PoserAsync, comme la liste des encaissements PC). Sa requête relit les lignes
/// de la table ##ETAT_CPTE_PC de RIG v2 (LecteurEtatComptesPc.Requete) ; sans ligne, RIG v2 n'ouvre rien (« If Not rstEtat.EOF ») : la V3 le dit.
/// NON REPRIS (nommé) : l'état des comptes PRÉVENTIONS (binPrev, groupe PR) -- l'onglet « Préventions » d'Expresso n'est pas rangé dans ce lot.
/// </summary>
internal sealed class EcrivainEtatComptesPc : IEcrivainEcran
{
    public string Procedure => "PROC_PCETAT";
    public string Ecran => "État des comptes PC";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Agir];

    internal const string Visualiser = "Visualiser";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (geste.Demande.Nom != Visualiser) return IssueGeste.Refuser($"Geste « {geste.Demande.Nom} » inconnu de l'état des comptes PC : RIG v2 n'a que « {Visualiser} ».");
        var valeurs = new RechercheEcran(null, geste.Demande.Valeurs);
        if (valeurs.Critere(LecteurEtatComptesPc.CritereArrete) is { Length: > 0 } texteArrete && CriteresConsultation.Date(texteArrete) is null)
            return IssueGeste.Refuser("La date d'arrêté ne se lit pas (jj/mm/aaaa).", [new ChampEnErreur(LecteurEtatComptesPc.CritereArrete, "La date d'arrêté ne se lit pas (jj/mm/aaaa).")]);
        var o = LecteurEtatComptesPc.Lire(valeurs, geste.Maintenant);
        if (o.Tiers is { } tiers && tiers != "DEBITEUR" && await ComptesPcExpresso.PayeurPrincipalAsync(geste, tiers, ct) is null)
            return IssueGeste.Refuser("Aucun tiers payeur principal ne correspond à cet abrégé.",
                [new ChampEnErreur(LecteurEtatComptesPc.CritereTiers, "Aucun tiers payeur principal ne correspond à cet abrégé.")]);
        var rompu = o.AuRompu ? await ComptesPcExpresso.RompuAsync(geste, ct) : 0m;
        int n = 0;
        decimal total = 0m;
        await using (var r = await geste.LireAsync($"SELECT COUNT(*), ISNULL(SUM(e.FACTURE - e.ENCAISS), 0) FROM ({LecteurEtatComptesPc.Requete(o, v2: false, rompu, "TOP (100) PERCENT ")}) AS e", ct))
            if (await r.ReadAsync(ct)) { n = r.GetInt32(0); total = Convert.ToDecimal(r.GetValue(1), CultureInfo.InvariantCulture); }
        if (n == 0) return IssueGeste.Refuser(EditionsEtatsV2.AucunElement + " : aucun compte PC n'a d'écriture à la date d'arrêté.");
        var titre = $"Etat des comptes PC arrêté au {ComptesPcExpresso.Jour(o.Arrete)}";
        var rpt = o.ParPayeur ? "Expresso_EtatCptesPCParPayeur.rpt" : "Expresso_EtatCptesPC.rpt";
        var (idEdition, edition) = await EncaissementsExpresso.PoserEditionAsync(geste,
            new EditionsEtatsV2.Etat("PCETAT", titre, rpt, LecteurEtatComptesPc.Requete(o, v2: true, rompu), n, total), "", ct);
        var cle = idEdition.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"{titre} ({(o.ParPayeur ? "par tiers payeur" : "par PC")}) : {n} ligne{(n > 1 ? "s" : "")}, solde dû {CriteresConsultation.Euros(total)}, placé dans la file des éditions.",
            [new TraceGeste("demande", $"l'édition « {titre} »", cle, "a cree", null, new { Etat = rpt, Lignes = n, Total = total })], [cle])
            { Editions = [edition] };
    }
}
