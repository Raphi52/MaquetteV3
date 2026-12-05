using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CREER UNE PROCEDURE COLLECTIVE COMME RIG v2 (plan « RIG v3 100 % fonctionnel », lot 5, 26/11/2026) : le debiteur, le numero
/// de PC, le client « compte PC » et la ligne v2.PROCEDURE_COLLECTIVE. Ecrivains : EcrivainNouvellesProcedures.cs (PROC_NPC, PC
/// exterieure) et EcrivainNouvellesFormalites.cs (PROC_NF, PC ouverte sur une instance : InstancePortee).
///
/// SOURCE (ancien RIG) :
///   - LE DEBITEUR : un dossier RCS (rec.DossierRcs, numero de gestion) ou, a defaut, un non-inscrit (v2.NON_INSCRIT) -- la
///     PC en recoit l'entreprise (PRCLL_ID_RPRTR, NOT NULL sur RIG_DEV) et le lien (PRCLL_ID_DSRCS / PRCLL_ID_NINSC) :
///     CreateProcedureCollective(DossierRCS | NonInscrit), ProcedureCollective.cs:2870-2899, setters :1342 et :1538 ;
///   - LES DATES : une PC porte la date de son jugement dans UNE des quatre colonnes que l'etape saisit (ouverture,
///     sauvegarde, retablissement professionnel, traitement de sortie de crise : OPE_PROCEDURE_COLLECTIVE.cs:194-197) ; son
///     ETAT et son TYPE en sont recalcules a la sauvegarde (recupEtatPC / recupTypePC, ProcedureCollective.cs:2961-2965,
///     :3189-3262) : ouverture → etat 1, type 1 (6 avant 1986, 9 avant le 14/07/1967) ; sortie de crise → 15 ; sauvegarde
///     → 10 ; retablissement professionnel → 14. Etat info 1 (processusRIG, Metier.cs:16 ; Sauve :2973-2979), compteur de
///     mise a jour 1 (cree a 0, :2905, puis +1 a la sauvegarde, :2968-2969), numero source GUID (:2906) ;
///   - LE NUMERO : a la preparation de la sauvegarde, si la PC n'en a pas (OPE_PROCEDURE_COLLECTIVE.cs:1076-1108) : serie
///     JPC, ou JPCEX pour une PC exterieure ; annee de la premiere date posee parmi retablissement professionnel, sauvegarde,
///     sortie de crise, ouverture ; SANS date, pas de numero (la PC s'enregistre sans) ;
///   - LE CLIENT : la PC neuve recoit un client « compte PC » cree depuis son entreprise (OPE_FACTU_GESTCOM.cs:1128-1129,
///     Client.CreateClientCompteFromEntreprise, Client.cs:907-975) : assujetti TVA, groupe PC, mode de paiement CH, compte
///     41100199, releve de facture, statut A, type C, compte PC ; nom = la designation (personne morale : civilite « PM »,
///     Entreprise.cs:317, :303), sinon « civilite designation » ; bloc-notes « Client crée automatiquement dans la demande
///     <n° de demande> » ; abrege = les 8 derniers caracteres du numero de demande (Client.cs:936-940), puis du numero de PC
///     une fois donne -- et si un client porte deja cet abrege, la PC prend CE client (OPE_PROCEDURE_COLLECTIVE.cs:1099-1105) ;
///     son adresse : celle de l'entreprise, sinon refus « Impossible de trouver l'adresse du client à facturer » (Client.cs:958-963),
///     recopiee en CLIENT_ADRESSE type P, par defaut (ClientAdresse.cs:22-47, Client.cs:687-697) ;
///   - LA DEMANDE : validee, nom = nom de l'affaire (NomDemande, ProcedureCollective.cs:538-541), indicatif et numeros = numero
///     de PC (PROC_NPC.cs:150-154), sequenceur 2P (ProcedureCollective.cs:812).
///
///   - LES ETABLISSEMENTS ET DIRIGEANTS recopies du debiteur (CopierDebiteurAsync, UpdateEtablissementsPcAndDirigeantsPcOEntrepriseChanged,
///     ProcedureCollective.cs:3354-3570) et leur nombre (PRCLL_NOMBRE_ETABLISSEMENT, Sauve :2971) ; cette copie ne pose pas l'adresse de la
///     PC (PRCLL_ID_ADRBS n'y est ecrit que nul, :3572). Les organes, chiffres, evenements, note, facture et notification : l'ecrivain
///     (EcrivainNouvellesProcedures.cs) ; l'historique des etats n'est pas ecrit par une creation (Sauve :2988-3003, PROC_MPCS seulement).
///
/// LE NOM D'AFFAIRE PROPOSE (lot 25 du plan-0b5d53ce) : pour une personne morale, sa designation avec la forme juridique (NomProposeAsync,
/// CreationV2.NomAvecFormeJuridiqueAsync, reglage PCPRV_LA_SOCIETE, ProcedureCollective.cs:3621 : RecupNomAvecFormeJuridique, Outils.cs:31).
/// Posé dans le champ vide par le refus « nom obligatoire » (EcrivainNouvellesProcedures.NomVideAsync) : l'agent le valide, il reste obligatoire.
/// </summary>
internal static class CreationPcV2
{
    /// <summary>La nature du jugement : la colonne de date qu'elle remplit, l'etat et le type que la V2 en calcule.</summary>
    internal sealed record Nature(string Libelle, string Colonne, string Etat, int RangAnnee);

    /// <summary>Les quatre dates de l'etape « Procédure collective » (OPE_PROCEDURE_COLLECTIVE.cs:194-197), au libelle de l'ecran.
    /// RangAnnee : l'ordre dans lequel la numerotation lit les dates (OPE_PROCEDURE_COLLECTIVE.cs:1084-1092).</summary>
    internal static readonly Nature[] Natures =
    [
        new("Ouverture (redressement ou liquidation)", "PRCLL_DATE_OUVERTURE", "1", 4),
        new("Sauvegarde", "PRCLL_DATE_SAUVEGARDE", "10", 2),
        new("Rétablissement professionnel", "PRCLL_DATE_RETABL_PROF", "14", 1),
        new("Traitement de sortie de crise", "PRCLL_DATE_TRAITEMENT_SORTIE_CRISE", "15", 3),
    ];

    /// <summary>Le type de PC que recupTypePC donne pour la seule date <paramref name="n"/> (ProcedureCollective.cs:3237-3252).</summary>
    internal static string TypePc(Nature n, DateTime date) => n.Colonne switch
    {
        "PRCLL_DATE_OUVERTURE" when date < new DateTime(1967, 7, 14) => "9",
        "PRCLL_DATE_OUVERTURE" when date < new DateTime(1986, 1, 1) => "6",
        "PRCLL_DATE_OUVERTURE" => "1",
        _ => n.Etat,
    };

    /// <summary>Le debiteur : l'entreprise et le dossier RCS ou le non-inscrit qui la porte. FormeJuridique : ENTRP_FORME_JURIDIQUE_UTI
    /// (rec.Entreprise.FormeJuridique), vide sans forme.</summary>
    internal sealed record Debiteur(bool EstDossier, int Id, string Numero, int IdEntreprise, string Civilite, string Designation, int? IdAdresse,
                                    string FormeJuridique = "");

    // fix-ok: ajout, pas un correctif -- lot 25 (plan-0b5d53ce, 04/12/2026) : le nom d'affaire proposé avec la forme juridique manquait
    // (aucun appel de NomAvecFormeJuridiqueAsync dans la création de PC, mesuré par grep ; l'ancien RIG le pose
    // au choix du débiteur, ProcedureCollective.cs:3621, et Prevention.cs:821).

    /// <summary>Le reglage de la societe qui donne la forme du NOM d'une PC et d'une prevention (ProcedureCollective.cs:3621, Prevention.cs:821).</summary>
    internal const string ReglageNomPc = "PCPRV_LA_SOCIETE";

    /// <summary>
    /// LE NOM D'AFFAIRE PROPOSE au choix du debiteur, comme RIG v2 le pose sur la PC et la prevention : pour une PERSONNE MORALE (civilite
    /// « PM », « ND » ou absente, ProcedureCollective.cs:3615-3616 ; Prevention.cs:818-819) dont l'entreprise a une designation, sa designation
    /// avec la forme juridique (CreationV2.NomAvecFormeJuridiqueAsync, reglage PCPRV_LA_SOCIETE). Null pour une personne physique ou sans
    /// designation : RIG v2 y laisse le nom vide. L'agent le valide ou le modifie, il reste obligatoire.
    /// </summary>
    internal static async Task<string?> NomProposeAsync(GesteEnCours geste, Debiteur d, CancellationToken ct)
        => d.Designation.Length > 0 && d.Civilite is "PM" or "ND" or ""
            ? await CreationV2.NomAvecFormeJuridiqueAsync(geste, d.Designation, d.FormeJuridique, majuscule: true, ct, ReglageNomPc)
            : null;

    /// <summary>
    /// Le debiteur de numero <paramref name="numero"/> : un dossier RCS par son numero de gestion, sinon un non-inscrit par son
    /// numero (l'ordre de la recherche de RIG v2, comme DepotsRcsV2.TrouverAsync) ; null si rien ne le porte, ou si son
    /// entreprise manque (PRCLL_ID_RPRTR est obligatoire).
    /// </summary>
    internal static async Task<Debiteur?> DebiteurAsync(GesteEnCours geste, string numero, CancellationToken ct)
        => await DossierAsync(geste, "d.NumeroGestion = @n", numero, ct) ?? await NonInscritAsync(geste, "n.NINSC_NUM_NON_INSCRIT = @n", numero, ct);

    /// <summary>
    /// Le debiteur que porte une PARTIE d'instance (PROC_NF, PROC_NF.cs:74-75) : son dossier RCS (PRT_ID_DSRCS, l'identifiant V2
    /// que rec.DossierRcs garde en Id) s'il en a un, sinon son non-inscrit (PRT_ID_NINSC) ; null si ni l'un ni l'autre, ou si
    /// l'entreprise manque.
    /// </summary>
    internal static async Task<Debiteur?> DebiteurDePartieAsync(GesteEnCours geste, int? idDossier, int? idNonInscrit, CancellationToken ct)
        => idDossier is { } d ? await DossierAsync(geste, "d.Id = @n", d, ct)
         : idNonInscrit is { } n ? await NonInscritAsync(geste, "n.NINSC_ID_NINSC = @n", n, ct)
         : null;

    private static async Task<Debiteur?> DossierAsync(GesteEnCours geste, string filtre, object valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) d.Id, d.NumeroGestion, e.Id AS IdEntreprise, e.Civilite, e.Denomination, e.IdAdresse, e.FormeJuridique
            FROM rec.DossierRcs AS d JOIN rec.Entreprise AS e ON e.Id = d.IdEntreprise
            WHERE {filtre} ORDER BY d.Id
            """, ct, new SqlParameter("@n", valeur));
        return await r.ReadAsync(ct) ? Lire(r, true, "Id", "NumeroGestion") : null;
    }

    private static async Task<Debiteur?> NonInscritAsync(GesteEnCours geste, string filtre, object valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) n.NINSC_ID_NINSC, n.NINSC_NUM_NON_INSCRIT, e.Id AS IdEntreprise, e.Civilite, e.Denomination, e.IdAdresse, e.FormeJuridique
            FROM v2.NON_INSCRIT AS n JOIN rec.Entreprise AS e ON e.Id = n.NINSC_ID_RPRTR
            WHERE {filtre} ORDER BY n.NINSC_ID_NINSC
            """, ct, new SqlParameter("@n", valeur));
        return await r.ReadAsync(ct) ? Lire(r, false, "NINSC_ID_NINSC", "NINSC_NUM_NON_INSCRIT") : null;
    }

    private static Debiteur Lire(SqlDataReader r, bool estDossier, string colonneId, string colonneNumero)
        => new(estDossier, Convert.ToInt32(r[colonneId], CultureInfo.InvariantCulture), FormeLigne.Texte(r, colonneNumero),
               Convert.ToInt32(r["IdEntreprise"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Civilite"),
               FormeLigne.Texte(r, "Denomination"), r["IdAdresse"] is int a ? a : null, FormeLigne.Texte(r, "FormeJuridique"));

    /// <summary>Le refus d'un numero qui ne designe aucun debiteur.</summary>
    internal static string DebiteurIntrouvable(string numero)
        => $"Aucun dossier RCS ni non-inscrit ne porte le numéro « {numero} » dans la base du greffe (ou son entreprise manque).";

    /// <summary>Ce que la saisie donne pour la PC.</summary>
    internal sealed record PcSaisie(Debiteur Debiteur, string NomAffaire, Nature? Nature, DateTime? Date, bool Exterieure,
                                    string? JuridictionExterieure);

    /// <summary>La PC creee : son id, son numero (null sans date), son client.</summary>
    internal sealed record PcCreee(int Id, string? Numero, int IdClient, string Abrege, bool ClientExistant, DemandeCreee Demande,
                                   int Etablissements = 0, int Dirigeants = 0);

    /// <summary>
    /// ECRIT la demande <paramref name="codeProcessus"/> validee, le numero de PC, le client « compte PC » (ou celui qui porte
    /// deja l'abrege), son adresse, la PC, puis rattache la demande a la PC. Un refus : rien d'ecrit (la transaction du geste
    /// annule tout).
    /// </summary>
    internal static async Task<(PcCreee? Pc, string? Refus)> CreerAsync(GesteEnCours geste, string codeProcessus, PcSaisie s,
                                                                        CancellationToken ct, InstancePortee? instance = null)
    {
        // L'adresse du client a facturer, avant toute ecriture (Client.cs:958-963).
        if (s.Debiteur.IdAdresse is not { } idAdresse)
            return (null, "Impossible de trouver l'adresse du client à facturer.");
        string? numero = null;
        if (s.Nature is not null && s.Date is { } date)
        {
            var (n, refus) = await NumeroAsync(geste, s.Exterieure ? "JPCEX" : "JPC", date.Year, ct);
            if (n is null) return (null, refus);
            numero = n;
        }

        // fix-ok: lot 18 (plan-0b5d53ce), ajout au socle -- cause mesuree par grep : les demandes creees ici (PC, NPR) n'avaient ni arrivee
        // ni ligne du rapport (CreerDemandeAsync seul, CreationV2.cs:386) ; CreerDemandeAvecArriveeAsync les pose dans le meme geste (Demande.cs:476-517).
        var (demande, refusDemande) = await CreerDemandeAvecArriveeAsync(geste, codeProcessus, "V", ct);
        if (demande is null) return (null, refusDemande);

        var source = numero ?? demande.Numero;
        var abrege = source.Length >= 8 ? source[^8..] : $"ID:{demande.Id}";
        int? existant = null;
        if (numero is not null)
            await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.Client WHERE Abrege = @a ORDER BY Id", ct,
                             new SqlParameter("@a", abrege)))
                if (await r.ReadAsync(ct)) existant = r.GetInt32(0);
        var idClient = existant ?? await CreerClientAsync(geste, s.Debiteur, abrege, demande.Numero, idAdresse, ct);

        var valeurs = new Dictionary<string, object?>
        {
            ["PRCLL_NUM_PC"] = numero, ["PRCLL_ID_RPRTR"] = s.Debiteur.IdEntreprise, ["PRCLL_ID_CLIEN"] = idClient,
            [s.Debiteur.EstDossier ? "PRCLL_ID_DSRCS" : "PRCLL_ID_NINSC"] = s.Debiteur.Id,
            ["PRCLL_NOM_AFFAIRE"] = s.NomAffaire, ["PRCLL_EXTERIEUR"] = s.Exterieure,
            ["PRCLL_JURIDICTION_EXTERIEURE"] = s.Exterieure ? s.JuridictionExterieure : null,
            ["PRCLL_ETAT_PC"] = s.Nature is { } n2 && s.Date is not null ? n2.Etat : "N",
            ["PRCLL_TYPE_PC"] = s.Nature is { } n3 && s.Date is { } d3 ? TypePc(n3, d3) : "0",
            ["PRCLL_ETAT_INFO"] = "1", ["PRCLL_DATE_MAJ"] = geste.Maintenant, ["PRCLL_COMPTEUR_MAJ"] = (short)1,
            ["PRCLL_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
        };
        if (s.Nature is { } n4 && s.Date is { } d4) valeurs[n4.Colonne] = d4.Date;
        var id = await InsererAsync(geste, "v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", valeurs, ct);
        // Le debiteur choisi : ses etablissements et dirigeants recopies sur la PC, et leur nombre (OPE_ENTREPRISE.cs:334-361).
        var copie = await CopierDebiteurAsync(geste, id, s.Debiteur, ct);

        if (instance is null)
            await RattacherAsync(geste, demande, s.NomAffaire, numero ?? "", numero ?? "", DepotsPcV2.SequenceurPc,
                id.ToString(CultureInfo.InvariantCulture), ct);
        else
        {
            // PROC_NF : la demande est celle de l'INSTANCE (MetierBase) -- nom courant (Instance.NomDemande, Instance.cs:440-443),
            // indicatif = numero de role, numeros = « role repertoire » (Demande_NumIndicatif / Demande_LesNumeros, Instance.cs:420-436,
            // poses a la selection, PROC_NF.cs:52-53, avant que l'instance ait sa PC) ; son verrou sur l'instance (2J, Lock,
            // ISqlLockable.cs:17-19 → SetOldLock) ; puis le setter Instance.procedureCollective ecrit INSTN_ID_PRCLL (Instance.cs:1075-1085).
            await RattacherAsync(geste, demande, instance.NomCourant, instance.Role, $"{instance.Role} {instance.Repertoire}".Trim(),
                VerrouDemandeV2.SequenceurInstance, instance.Id.ToString(CultureInfo.InvariantCulture), ct);
            await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_ID_PRCLL = @pc WHERE INSTN_ID_INSTN = @i", ct,
                new SqlParameter("@pc", id), new SqlParameter("@i", instance.Id));
        }
        return (new PcCreee(id, numero, idClient, abrege, existant is not null, demande, copie.Etablissements, copie.Dirigeants), null);
    }

    // ------------------------------------------------------------ LA PREVENTION (PROC_NPC mode NPR ; lot 8, plan-0b5d53ce, 03/12/2026)

    /// <summary>La prevention saisie (etape « Prévention », OPE_PREVENTION.Designer.cs : Nom de l'affaire :149 et Type Prévention :240
    /// obligatoires ; Ouverture :232 ; Catégorie juridique :118).</summary>
    internal sealed record PreventionSaisie(Debiteur Debiteur, string NomAffaire, string Type, DateTime? Ouverture, string? CategorieJuridique);

    /// <summary>La prevention creee : son id, son numero, son client « compte » et son payeur, sa demande, ce qui a ete recopie du debiteur.</summary>
    internal sealed record PreventionCreee(int Id, string Numero, int IdClient, string Abrege, bool ClientExistant, int IdPayeur, DemandeCreee Demande,
                                           int Etablissements, int Dirigeants);

    /// <summary>
    /// L'ADRESSE DE LA PREVENTION avant toute ecriture : celle du premier etablissement que la copie du debiteur donnera (OPE_ETABLISSEMENT_PC.
    /// UpdateAdressePC, :108-116 : PREVE_ID_ADRBS = ETBPC_ID_ADRBS de l'etablissement d'ordre 1), soit le premier etablissement vivant du
    /// debiteur dans l'ordre de CopierDebiteurAsync (type d'adresse decroissant). Null s'il n'y en a pas : RIG v2 refuse alors la prevention
    /// (OPE_PREVENTION.cs:410-418, DoVerifier).
    /// </summary>
    internal static async Task<int?> AdressePreventionAsync(GesteEnCours geste, Debiteur d, CancellationToken ct)
    {
        if ((await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT", ct)).Count == 0
            || !(await EditionsV2.ColonnesAsync(geste, "v2.TYPE_ADRESSE", ct)).Contains("R_TYPEADRESS_ANCIEN_ETABLISSEMENT")) return null;
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) e.ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT AS e
            JOIN v2.TYPE_ADRESSE AS t ON t.R_TYPEADRESS_VALEUR = e.ETBLS_TYPE_ADRESSE AND ISNULL(t.R_TYPEADRESS_ANCIEN_ETABLISSEMENT, 0) = 0
            WHERE e.ETBLS_ID_{(d.EstDossier ? "DSRCS" : "NINSC")} = @d AND ISNULL(e.ETBLS_SUPPRIME, 0) = 0 AND e.ETBLS_TYPE_ADRESSE <> 'XPP'
            ORDER BY e.ETBLS_TYPE_ADRESSE DESC, e.ETBLS_ID_ETBLS
            """, ct, new SqlParameter("@d", d.Id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>
    /// ECRIT la prevention de PROC_NPC en mode NPR (PROC_NPC.cs:96-144 ; Prevention.CreatePrevention, Prevention.cs:2146-2157 ; OPE_PREVENTION.cs:
    /// 430-505) : la demande NPR validee (Demande_NumIndicatif = Demande_LesNumeros = PREVE_NUM_PRV, NomDemande = PREVE_NOM_AFFAIRE, Prevention.cs:
    /// 265-280 ; sequenceur 2R, OPE_PREVENTION.cs:509-518), le numero JPRV de l'annee d'ouverture (sinon de l'annee en cours, :435-445), la
    /// prevention (etat info 1, compteur 1, numero source, non inscrite au RM, ni principale, ni Experian, ni TAE : CreatePrevention ; mesure sur
    /// RIG_DEV : 2011PR0127-0129, 2020PR0038, compteur 1), ses etablissements et dirigeants recopies du debiteur (CopierDebiteurAsync), son adresse
    /// (celle du premier etablissement, <paramref name="adresse"/>), son client « compte » de groupe PR (Client.CreateClientCompteFromEntreprise,
    /// Client.cs:926-927 et :956-957 ; abrege = les 8 derniers caracteres du numero, client existant de meme abrege repris : OPE_PREVENTION.cs:
    /// 447-452) et son tiers payeur (CreateAndSauveTiersPayeur_ForPRV, Payeur.cs:216-235, OPE_PREVENTION.cs:462-464). Pas de facture (PROC_NPC.cs:
    /// 136 : MetierFacture = false).
    /// </summary>
    internal static async Task<(PreventionCreee? Prv, string? Refus)> CreerPreventionAsync(GesteEnCours geste, PreventionSaisie s, int adresse,
                                                                                           CancellationToken ct)
    {
        var (numero, refus) = await NumeroAsync(geste, "JPRV", (s.Ouverture ?? geste.Maintenant).Year, ct);
        if (numero is null) return (null, refus);
        var (demande, refusDemande) = await CreerDemandeAvecArriveeAsync(geste, "NPR", "V", ct);
        if (demande is null) return (null, refusDemande);

        var abrege = numero.Length >= 8 ? numero[^8..] : numero;
        int? existant = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.Client WHERE Abrege = @a ORDER BY Id", ct, new SqlParameter("@a", abrege)))
            if (await r.ReadAsync(ct)) existant = r.GetInt32(0);
        var idClient = existant ?? await CreerClientAsync(geste, s.Debiteur, abrege, demande.Numero, adresse, ct, groupe: "PR");
        var (payeur, refusPayeur) = await RigV3.Serveur.Socle.EcransMain.EcritureFactures.PayeurDuClientAsync(geste, idClient, ct);
        if (payeur is null) return (null, refusPayeur);

        var id = await InsererAsync(geste, "v2.PREVENTION", "PREVE_ID_PREVE", new Dictionary<string, object?>
        {
            ["PREVE_NUM_PRV"] = numero, ["PREVE_ID_RPRTR"] = s.Debiteur.IdEntreprise, [s.Debiteur.EstDossier ? "PREVE_ID_DSRCS" : "PREVE_ID_NINSC"] = s.Debiteur.Id,
            ["PREVE_ID_ADRBS"] = adresse, ["PREVE_ID_CLIEN"] = idClient, ["PREVE_ID_PYEUR"] = payeur, ["PREVE_NOM_AFFAIRE"] = s.NomAffaire,
            ["PREVE_TYPE_PRV"] = s.Type, ["PREVE_DATE_OUVERTURE"] = s.Ouverture?.Date, ["PREVE_CATEGORIE_JURIDIQUE"] = s.CategorieJuridique,
            ["PREVE_ETAT_INFO"] = "1", ["PREVE_DATE_MAJ"] = geste.Maintenant, ["PREVE_COMPTEUR_MAJ"] = (short)1,
            ["PREVE_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(), ["PREVE_INSCRIT_REGISTRE_METIER"] = false,
            ["PREVE_PRV_PRINCIPALE"] = false, ["PREVE_TOP_EXPERIAN"] = false, ["PREVE_TAE"] = false,
        }, ct);
        var copie = await CopierDebiteurAsync(geste, id, s.Debiteur, ct, prevention: true);
        await RattacherAsync(geste, demande, s.NomAffaire, numero, numero, SequenceurPrevention, id.ToString(CultureInfo.InvariantCulture), ct);
        return (new PreventionCreee(id, numero, idClient, abrege, existant is not null, payeur.Value, demande, copie.Etablissements, copie.Dirigeants), null);
    }

    /// <summary>Le sequenceur de la prevention dans DOSSIER_DEMANDE (Prevention.CodeSequenceur, Prevention.cs:23).</summary>
    internal const string SequenceurPrevention = "2R";

    /// <summary>La trace de la prevention creee (famille « affaire »).</summary>
    internal static TraceGeste TracePrevention(PreventionCreee p, PreventionSaisie s) =>
        new("affaire", $"prévention {p.Numero}", p.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Prevention = p.Numero, s.NomAffaire, Debiteur = s.Debiteur.Numero, s.Type, s.Ouverture, s.CategorieJuridique, Client = p.Abrege,
                  p.ClientExistant, Payeur = p.IdPayeur, Demande = p.Demande.Numero });

    // ------------------------------------------------------------ LES ETABLISSEMENTS ET DIRIGEANTS DU DEBITEUR (lot 8, plan-0b5d53ce, 03/12/2026)
    // fix-ok: ajout, pas un correctif (lot 8, plan-0b5d53ce, 03/12/2026) -- l'en-tete nommait comme non faits les etablissements et dirigeants
    // copies de l'entreprise ; ils s'ecrivent ici, pour toute PC creee (PROC_NPC, PROC_NF), comme le choix du debiteur de RIG v2.

    /// <summary>
    /// ProcedureCollective.UpdateEtablissementsPcAndDirigeantsPcOEntrepriseChanged (Outils\DLL\RigMetier\JUDICIAIRE\ProcedureCollective.cs:
    /// 3354-3570), appele par le choix du debiteur (OPE_ENTREPRISE.cs:334-361) puis Sauve (:2971, PRCLL_NOMBRE_ETABLISSEMENT = le nombre
    /// d'etablissements PC) :
    ///   - LES DIRIGEANTS d'un dossier RCS : ceux dont la fonction se copie au judiciaire (R_FONCTIONDI_COPIE_AU_JUDICIAIRE), non supprimes,
    ///     par numero d'ordre (:3366-3402) -- civilite « PM » et denomination, sigle, texte RPPM, nationalite pour une personne morale
    ///     (DIRIGEANT_PM), sinon civilite, patronyme, prenoms, nom d'usage, nationalite, naissance et pays (DIRIGEANT_PP) ; fonction, SIREN,
    ///     numero de gestion, dates d'entree et de fin, adresse (CreateDirigeantPC, DirigeantPC.cs:346-361). Un dossier A1, A2 ou I1 avec le
    ///     parametre CREATION_DIRIGEANT_PP = 1 recoit a la place UN dirigeant : la personne physique inscrite (INSCRIT_PP, :3403-3416). Un
    ///     non-inscrit : ses dirigeants, par date d'entree decroissante (:3434-3449) ;
    ///   - LES ETABLISSEMENTS : ceux du dossier (ou du non-inscrit) non supprimes, d'un type d'adresse connu qui n'est ni un ancien
    ///     etablissement ni « XPP », par type d'adresse decroissant (:3457-3460) ; type, etat info, commercial, dates, salaries, NIC,
    ///     adresse, code greffe s'il n'est pas celui du greffe, activite et code NAF (de l'etablissement, ceux du dossier pour un siege
    ///     « S* »), enseigne, sigle de l'entreprise, nom commercial, numero de gestion hors ressort (:3462-3505) ; l'etablissement « EPM »
    ///     a l'adresse du siege qui suit un siege « SPM » ou « EPP » ne s'ajoute pas : il donne son enseigne et son nom commercial au premier
    ///     (:3463-3473) ; puis les etablissements HORS RESSORT vivants (« HPC », :3507-3515).
    /// Une table absente de la base (un banc) ne copie rien. Rend le nombre d'etablissements et de dirigeants copies.
    /// </summary>
    internal static async Task<(int Etablissements, int Dirigeants)> CopierDebiteurAsync(GesteEnCours geste, int idPc, Debiteur d, CancellationToken ct,
                                                                                         bool prevention = false)
    {
        // La prevention (PROC_NPC mode NPR) recoit la meme copie (Prevention.UpdateEtablissementsPcAndDirigeantsPcOEntrepriseChanged,
        // Prevention.cs:593-821), sur ses colonnes *_ID_PREVE (Prevention.Sauve, :2405-2430).
        var porteur = prevention ? "PREVE" : "PRCLL";
        var lien = d.EstDossier ? "DSRCS" : "NINSC";
        string? codeGreffe = null;
        await using (var g = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct))
            if (await g.ReadAsync(ct) && !g.IsDBNull(0)) codeGreffe = g.GetString(0).Trim();
        var dirigeants = 0;

        // LES DIRIGEANTS.
        var colDir = await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PC", ct);
        if (colDir.Count > 0 && (await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT", ct)).Count > 0)
        {
            var lignes = new List<Dictionary<string, object?>>();
            var creerPP = false;
            if (d.EstDossier)
            {
                var type = "";
                await using (var r = await geste.LireAsync("SELECT TypeRcs FROM rec.DossierRcs WHERE Id = @d", ct, new SqlParameter("@d", d.Id)))
                    if (await r.ReadAsync(ct)) type = FormeLigne.Texte(r, "TypeRcs").Trim();
                creerPP = type is "A1" or "A2" or "I1" && await ParametreAsync(geste, "CREATION_DIRIGEANT_PP", ct) == "1";
            }
            if (creerPP && (await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PP", ct)).Count > 0)
            {
                await using var r = await geste.LireAsync("""
                    SELECT TOP (1) INSPP_CIVILITE, INSPP_ID_ADRBS, INSPP_PATRONYME, INSPP_PRENOMS_ETAT_CIVIL, INSPP_NOM_USAGE, INSPP_NATIONALITE,
                           INSPP_DATE_NAISSANCE, INSPP_LIEU_NAISSANCE, INSPP_DEPARTEMENT_NAISS, INSPP_PAYS
                    FROM v2.INSCRIT_PP WHERE INSPP_ID_DSRCS = @d ORDER BY INSPP_ID_INSPP
                    """, ct, new SqlParameter("@d", d.Id));
                if (await r.ReadAsync(ct))
                    lignes.Add(new Dictionary<string, object?>
                    {
                        ["DRGPC_CIVILITE"] = Val(r, "INSPP_CIVILITE") ?? "", ["DRGPC_ID_ADRBS"] = Val(r, "INSPP_ID_ADRBS"),
                        ["DRGPC_PATRONYME"] = Val(r, "INSPP_PATRONYME"), ["DRGPC_PRENOMS"] = Val(r, "INSPP_PRENOMS_ETAT_CIVIL"),
                        ["DRGPC_NOM_USAGE"] = Val(r, "INSPP_NOM_USAGE"), ["DRGPC_NATIONALITE"] = Val(r, "INSPP_NATIONALITE"),
                        ["DRGPC_DATE_NAISSANCE"] = Val(r, "INSPP_DATE_NAISSANCE"), ["DRGPC_LIEU_NAISSANCE"] = Val(r, "INSPP_LIEU_NAISSANCE"),
                        ["DRGPC_DEPARTEMENT_NAISS"] = Val(r, "INSPP_DEPARTEMENT_NAISS"), ["DRGPC_PAYS"] = Val(r, "INSPP_PAYS"),
                    });
            }
            else if (!creerPP && (!d.EstDossier || (await EditionsV2.ColonnesAsync(geste, "v2.FONCTION_DIRIGEANT", ct)).Contains("R_FONCTIONDI_COPIE_AU_JUDICIAIRE")))
            {
                var pm = (await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PM", ct)).Count > 0;
                var pp = (await EditionsV2.ColonnesAsync(geste, "v2.DIRIGEANT_PP", ct)).Count > 0;
                var copieJud = d.EstDossier
                    ? "JOIN v2.FONCTION_DIRIGEANT AS f ON f.R_FONCTIONDI_VALEUR = g.DRGNT_FONCTION_DIRIGEANT AND f.R_FONCTIONDI_COPIE_AU_JUDICIAIRE = 1 " +
                      "WHERE g.DRGNT_ID_DSRCS = @d AND ISNULL(g.DRGNT_SUPPRIME, 0) = 0 ORDER BY g.DRGNT_NUM_ORDRE, g.DRGNT_ID_DRGNT"
                    : "WHERE g.DRGNT_ID_NINSC = @d ORDER BY g.DRGNT_DATE_ENTREE DESC, g.DRGNT_ID_DRGNT";
                await using var r = await geste.LireAsync($"""
                    SELECT g.DRGNT_FONCTION_DIRIGEANT, g.DRGNT_NUM_SIREN, g.DRGNT_NUM_GESTION, g.DRGNT_DATE_ENTREE, g.DRGNT_SUPPRIM_DATE_FIN,
                           g.DRGNT_ID_ADRBS,
                           {(pm ? "pm.DRGPM_DENOMINATION_USAGE, pm.DRGPM_SIGLE, pm.DRGPM_TEXTE_RPPM, pm.DRGPM_NATIONALITE" : "CAST(NULL AS varchar(1)) AS DRGPM_DENOMINATION_USAGE, NULL AS DRGPM_SIGLE, NULL AS DRGPM_TEXTE_RPPM, NULL AS DRGPM_NATIONALITE")},
                           {(pp ? "pp.DRGPP_CIVILITE, pp.DRGPP_PATRONYME, pp.DRGPP_PRENOMS_ETAT_CIVIL, pp.DRGPP_NOM_USAGE, pp.DRGPP_NATIONALITE, pp.DRGPP_DATE_NAISSANCE, pp.DRGPP_LIEU_NAISSANCE, pp.DRGPP_DEPARTEMENT_NAISS, pp.DRGPP_PAYS" : "CAST(NULL AS varchar(1)) AS DRGPP_CIVILITE, NULL AS DRGPP_PATRONYME, NULL AS DRGPP_PRENOMS_ETAT_CIVIL, NULL AS DRGPP_NOM_USAGE, NULL AS DRGPP_NATIONALITE, NULL AS DRGPP_DATE_NAISSANCE, NULL AS DRGPP_LIEU_NAISSANCE, NULL AS DRGPP_DEPARTEMENT_NAISS, NULL AS DRGPP_PAYS")}
                    FROM v2.DIRIGEANT AS g
                    {(pm ? "LEFT JOIN v2.DIRIGEANT_PM AS pm ON pm.DRGPM_ID_DRGNT = g.DRGNT_ID_DRGNT" : "")}
                    {(pp ? "LEFT JOIN v2.DIRIGEANT_PP AS pp ON pp.DRGPP_ID_DRGNT = g.DRGNT_ID_DRGNT" : "")}
                    {copieJud}
                    """, ct, new SqlParameter("@d", d.Id));
                while (await r.ReadAsync(ct))
                {
                    var personneMorale = d.EstDossier && Val(r, "DRGPM_DENOMINATION_USAGE") is not null;
                    var ligne = new Dictionary<string, object?>
                    {
                        ["DRGPC_CIVILITE"] = personneMorale ? "PM" : Val(r, "DRGPP_CIVILITE") ?? "",
                        ["DRGPC_FONCTION_DIRIGEANT"] = Val(r, "DRGNT_FONCTION_DIRIGEANT"), ["DRGPC_NUM_SIREN"] = Val(r, "DRGNT_NUM_SIREN"),
                        ["DRGPC_NUM_GESTION"] = Val(r, "DRGNT_NUM_GESTION"), ["DRGPC_DATE_ENTREE"] = Val(r, "DRGNT_DATE_ENTREE"),
                        ["DRGPC_DATE_FIN"] = Val(r, "DRGNT_SUPPRIM_DATE_FIN"), ["DRGPC_ID_ADRBS"] = Val(r, "DRGNT_ID_ADRBS"),
                        ["DRGPC_ID_ADRESSE_BASE"] = Val(r, "DRGNT_ID_ADRBS"),
                    };
                    if (personneMorale)
                    {
                        ligne["DRGPC_DENOMINATION"] = Val(r, "DRGPM_DENOMINATION_USAGE"); ligne["DRGPC_SIGLE"] = Val(r, "DRGPM_SIGLE");
                        ligne["DRGPC_TEXTE_REPPM"] = Val(r, "DRGPM_TEXTE_RPPM"); ligne["DRGPC_NATIONALITE"] = Val(r, "DRGPM_NATIONALITE");
                    }
                    else
                    {
                        ligne["DRGPC_PATRONYME"] = Val(r, "DRGPP_PATRONYME"); ligne["DRGPC_PRENOMS"] = Val(r, "DRGPP_PRENOMS_ETAT_CIVIL");
                        ligne["DRGPC_NOM_USAGE"] = Val(r, "DRGPP_NOM_USAGE"); ligne["DRGPC_NATIONALITE"] = Val(r, "DRGPP_NATIONALITE");
                        ligne["DRGPC_DATE_NAISSANCE"] = Val(r, "DRGPP_DATE_NAISSANCE"); ligne["DRGPC_LIEU_NAISSANCE"] = Val(r, "DRGPP_LIEU_NAISSANCE");
                        ligne["DRGPC_DEPARTEMENT_NAISS"] = Val(r, "DRGPP_DEPARTEMENT_NAISS"); ligne["DRGPC_PAYS"] = Val(r, "DRGPP_PAYS");
                    }
                    lignes.Add(ligne);
                }
            }
            foreach (var ligne in lignes)
            {
                ligne["DRGPC_ID_" + porteur] = idPc;
                ligne["DRGPC_NUM_ORDRE"] = (short)(++dirigeants);
                ligne["DRGPC_CONSENT_TRANSMISS_ELECT"] = false;
                ligne["DRGPC_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant();
                await InsererPresentesAsync(geste, "v2.DIRIGEANT_PC", "DRGPC_ID_DRGPC", colDir, ligne, ct);
            }
        }

        // LES ETABLISSEMENTS.
        var etablissements = 0;
        var colEtab = await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT_PC", ct);
        var colSource = await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT", ct);
        if (colEtab.Count > 0 && colSource.Count > 0 && (await EditionsV2.ColonnesAsync(geste, "v2.TYPE_ADRESSE", ct)).Contains("R_TYPEADRESS_ANCIEN_ETABLISSEMENT"))
        {
            string? sigle = null;
            await using (var r = await geste.LireAsync("SELECT Sigle FROM rec.Entreprise WHERE Id = @e", ct, new SqlParameter("@e", d.IdEntreprise)))
                if (await r.ReadAsync(ct)) sigle = Val(r, "Sigle") as string;
            // L'activite du dossier (ou du non-inscrit) : celle d'un siege.
            (object? Activite, object? Naf) activiteDossier = (null, null);
            var activites = (await EditionsV2.ColonnesAsync(geste, "v2.ACTIVITE", ct)).Count > 0;
            if (activites)
                await using (var r = await geste.LireAsync($"""
                    SELECT TOP (1) ACTVT_ACTIVITE_DECLAREE, ACTVT_CODE_NAF FROM v2.ACTIVITE WHERE ACTVT_ID_{lien} = @d AND ACTVT_SUPPRIM_DATE_FIN IS NULL
                    ORDER BY ACTVT_ID_ACTVT
                    """, ct, new SqlParameter("@d", d.Id)))
                    if (await r.ReadAsync(ct)) activiteDossier = (Val(r, "ACTVT_ACTIVITE_DECLAREE"), Val(r, "ACTVT_CODE_NAF"));
            var sources = new List<Dictionary<string, object?>>();
            await using (var r = await geste.LireAsync($"""
                SELECT e.ETBLS_TYPE_ADRESSE, e.ETBLS_ETAT_INFO, e.ETBLS_COMMERCIAL, e.ETBLS_DATE_DEBUT, e.ETBLS_SUPPRIM_DATE_FIN, e.ETBLS_NB_SALARIES,
                       e.ETBLS_NIC, e.ETBLS_ID_ADRBS, e.ETBLS_CODE_GREFFE, e.ETBLS_ENSEIGNE, e.ETBLS_NOM_COMMERCIAL, e.ETBLS_NUM_GESTION,
                       {(activites ? "a.ACTVT_ACTIVITE_DECLAREE, a.ACTVT_CODE_NAF" : "CAST(NULL AS varchar(1)) AS ACTVT_ACTIVITE_DECLAREE, NULL AS ACTVT_CODE_NAF")}
                FROM v2.ETABLISSEMENT AS e
                JOIN v2.TYPE_ADRESSE AS t ON t.R_TYPEADRESS_VALEUR = e.ETBLS_TYPE_ADRESSE AND ISNULL(t.R_TYPEADRESS_ANCIEN_ETABLISSEMENT, 0) = 0
                {(activites ? "LEFT JOIN v2.ACTIVITE AS a ON a.ACTVT_ID_ACTVT = e.ETBLS_ID_ACTVT" : "")}
                WHERE e.ETBLS_ID_{lien} = @d AND ISNULL(e.ETBLS_SUPPRIME, 0) = 0 AND e.ETBLS_TYPE_ADRESSE <> 'XPP'
                ORDER BY e.ETBLS_TYPE_ADRESSE DESC, e.ETBLS_ID_ETBLS
                """, ct, new SqlParameter("@d", d.Id)))
                while (await r.ReadAsync(ct))
                {
                    var ligne = new Dictionary<string, object?>(StringComparer.Ordinal);
                    for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
                    sources.Add(ligne);
                }
            var siege = sources.FirstOrDefault(e => (e["ETBLS_TYPE_ADRESSE"] as string)?.Trim() is "SPM" or "EPP")?["ETBLS_ID_ADRBS"];
            var siegeVu = false;
            var lignes = new List<Dictionary<string, object?>>();
            foreach (var e in sources)
            {
                var type = (e["ETBLS_TYPE_ADRESSE"] as string ?? "").Trim();
                if (type is "SPM" or "EPP") siegeVu = true;
                else if (type == "EPM" && siegeVu && Equals(e["ETBLS_ID_ADRBS"], siege) && d.EstDossier)
                {
                    if (lignes.FirstOrDefault() is { } premier)
                    {
                        premier["ETBPC_ENSEIGNE"] = e["ETBLS_ENSEIGNE"]; premier["ETBPC_NOM_COMMERCIAL"] = e["ETBLS_NOM_COMMERCIAL"]; premier["ETBPC_SIGLE"] = sigle;
                    }
                    continue;
                }
                var horsGreffe = (e["ETBLS_CODE_GREFFE"] as string ?? "").Trim() is { Length: > 0 } cg && codeGreffe is not null && cg != codeGreffe;
                var ligne = new Dictionary<string, object?>
                {
                    ["ETBPC_TYPE_ADRESSE"] = e["ETBLS_TYPE_ADRESSE"], ["ETBPC_ETAT_INFO"] = e["ETBLS_ETAT_INFO"] ?? "1",
                    ["ETBPC_COMMERCIAL"] = e["ETBLS_COMMERCIAL"], ["ETBPC_DATE_DEBUT"] = e["ETBLS_DATE_DEBUT"], ["ETBPC_DATE_FIN"] = e["ETBLS_SUPPRIM_DATE_FIN"],
                    ["ETBPC_NB_SALARIES"] = e["ETBLS_NB_SALARIES"], ["ETBPC_NIC"] = e["ETBLS_NIC"], ["ETBPC_ID_ADRBS"] = e["ETBLS_ID_ADRBS"],
                    ["ETBPC_CODE_GREFFE"] = horsGreffe ? e["ETBLS_CODE_GREFFE"] : null,
                    ["ETBPC_ACTIVITE"] = e["ACTVT_ACTIVITE_DECLAREE"], ["ETBPC_CODE_NAF"] = e["ACTVT_CODE_NAF"],
                    ["ETBPC_ENSEIGNE"] = e["ETBLS_ENSEIGNE"], ["ETBPC_SIGLE"] = sigle, ["ETBPC_NOM_COMMERCIAL"] = e["ETBLS_NOM_COMMERCIAL"],
                    ["ETBPC_NUM_GESTION_HORS_RESSORT"] = horsGreffe ? e["ETBLS_NUM_GESTION"] : "",
                };
                if (type.StartsWith('S'))
                {
                    if (activiteDossier.Activite is not null) ligne["ETBPC_ACTIVITE"] = activiteDossier.Activite;
                    if (activiteDossier.Naf is not null) ligne["ETBPC_CODE_NAF"] = activiteDossier.Naf;
                }
                lignes.Add(ligne);
            }
            if ((await EditionsV2.ColonnesAsync(geste, "v2.HORS_RESSORT", ct)).Count > 0)
                await using (var r = await geste.LireAsync($"""
                    SELECT HRRSS_ETAT_INFO, HRRSS_NUM_GESTION, HRRSS_CODE_GREFFE FROM v2.HORS_RESSORT
                    WHERE HRRSS_ID_{lien} = @d AND ISNULL(HRRSS_SUPPRIME, 0) = 0 ORDER BY HRRSS_NUM_ORDRE, HRRSS_ID_HRRSS
                    """, ct, new SqlParameter("@d", d.Id)))
                    while (await r.ReadAsync(ct))
                        lignes.Add(new Dictionary<string, object?>
                        {
                            ["ETBPC_TYPE_ADRESSE"] = d.EstDossier ? "HPC" : null, ["ETBPC_ETAT_INFO"] = d.EstDossier ? Val(r, "HRRSS_ETAT_INFO") ?? "1" : "1",
                            ["ETBPC_NUM_GESTION_HORS_RESSORT"] = Val(r, "HRRSS_NUM_GESTION"), ["ETBPC_CODE_GREFFE"] = Val(r, "HRRSS_CODE_GREFFE"),
                        });
            foreach (var ligne in lignes)
            {
                ligne["ETBPC_ID_" + porteur] = idPc;
                ligne["ETBPC_NUM_ORDRE"] = (short)(++etablissements);
                await InsererPresentesAsync(geste, "v2.ETABLISSEMENT_PC", "ETBPC_ID_ETBPC", colEtab, ligne, ct);
            }
            // Une prevention ne garde pas ce nombre : Prevention.Sauve le pose APRES avoir sauve la prevention (:2399-2430) -- mesure sur RIG_DEV
            // le 03/12/2026, PREVE_NOMBRE_ETABLISSEMENT nul sur les 8 dernieres preventions.
            if (!prevention && (await EditionsV2.ColonnesAsync(geste, "v2.PROCEDURE_COLLECTIVE", ct)).Contains("PRCLL_NOMBRE_ETABLISSEMENT"))
                await geste.EcrireAsync("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NOMBRE_ETABLISSEMENT = @n WHERE PRCLL_ID_PRCLL = @pc", ct,
                    new SqlParameter("@n", etablissements), new SqlParameter("@pc", idPc));
        }
        return (etablissements, dirigeants);
    }

    private static object? Val(SqlDataReader r, string colonne) => r[colonne] is DBNull ? null : r[colonne] is string t ? (t.Trim().Length == 0 ? null : t) : r[colonne];

    /// <summary>La valeur du parametrage <paramref name="code"/> du greffe : PARAMETRAGE de RIG v2, repris dans soc.Reglage (SOC-003,
    /// FacturationV2.ReglageAsync), sinon v2.PARAMETRAGE s'il existe ; null s'il n'existe pas. fix-ok: lu le 03/12/2026 (lot 8) -- la base V3
    /// range PARAMETRAGE dans soc.Reglage : la seule lecture de v2.PARAMETRAGE ne trouvait rien hors d'un banc.</summary>
    internal static async Task<string?> ParametreAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        if (await FacturationV2.ReglageAsync(geste, code, ct) is { } reglage) return reglage;
        if ((await EditionsV2.ColonnesAsync(geste, "v2.PARAMETRAGE", ct)).Count == 0) return null;
        await using var r = await geste.LireAsync("SELECT TOP (1) PARAM_VALEUR FROM v2.PARAMETRAGE WHERE PARAM_CODE = @c", ct, new SqlParameter("@c", code));
        return await r.ReadAsync(ct) ? FormeLigne.Texte(r, "PARAM_VALEUR").Trim() : null;
    }

    /// <summary>Insere <paramref name="ligne"/> dans <paramref name="table"/>, restreinte aux colonnes que la table porte (<paramref name="colonnes"/>).</summary>
    internal static Task<int> InsererPresentesAsync(GesteEnCours geste, string table, string colonneId, IReadOnlySet<string> colonnes,
                                                    IReadOnlyDictionary<string, object?> ligne, CancellationToken ct)
        => InsererAsync(geste, table, colonneId, ligne.Where(c => colonnes.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value), ct);

    /// <summary>L'instance qui recoit la PC creee (PROC_NF) : son id, son numero de role, son repertoire general, son nom courant.</summary>
    internal sealed record InstancePortee(int Id, string Role, string Repertoire, string NomCourant);

    /// <summary>Le client « compte PC » de Client.CreateClientCompteFromEntreprise (Client.cs:907-975) et son adresse par defaut.</summary>
    private static async Task<int> CreerClientAsync(GesteEnCours geste, Debiteur d, string abrege, string numeroDemande, int idAdresse,
                                                    CancellationToken ct, string groupe = "PC")
    {
        var nom = d.Civilite == "PM" ? d.Designation : $"{d.Civilite.Trim()} {d.Designation}";
        var id = await geste.InsererAsync("rec.Client", "Id", new Dictionary<string, object?>
        {
            ["Abrege"] = abrege, ["NumeroCompte"] = "41100199", ["Nom"] = nom.Length > 255 ? nom[..255] : nom, ["Type"] = "C",
            ["Civilite"] = "", ["Statut"] = "A", ["Groupe"] = groupe, ["ModePaiement"] = "CH", ["AssujettiTva"] = true,
            ["ReleveFacture"] = true, ["EstComptePc"] = true, ["EstCompteWeb"] = false, ["DateDerniereModification"] = geste.Maintenant,
            ["BlocNotes"] = $"Client crée automatiquement dans la demande {numeroDemande}",
        }, ct);
        await AjouterAdresseClientAsync(geste, id, idAdresse, ct);
        return id;
    }

    /// <summary>
    /// Client.AddClientAdresse : l'adresse <paramref name="idAdresse"/> (rec.Adresse) devient l'adresse par defaut du client
    /// <paramref name="idClient"/>. CreateClientAdresse (ClientAdresse.cs:22-47) : ligne = numero, complement, type de voie, nom de voie
    /// (« . » si vide), puis « BP » ; localite suivie de « CEDEX » ; type P ; la premiere adresse d'un client est celle par defaut. Le
    /// libelle du type de voie vient de v2.TYPE_VOIE (R_TYPEVOIE_LIBELLE_ECRAN) quand la base la porte, sinon son code. Partage avec le
    /// client divers de la facture d'un depot (FacturationV2.cs).
    /// </summary>
    // fix-ok: extraction, pas un correctif -- l'adresse du client de CreerClientAsync sortie telle quelle (memes colonnes, meme ordre)
    // pour le client divers de la facture d'un depot (lot 3, plan-0b5d53ce, 03/12/2026) ; trois editions pour un seul deplacement. Puis
    // (controle final du lot 3) ses lignes lues a part, AdresseClientAsync : la reprise normalisee du client divers les compare sans ecrire.
    internal static async Task AjouterAdresseClientAsync(GesteEnCours geste, int idClient, int idAdresse, CancellationToken ct)
    {
        var adresse = await AdresseClientAsync(geste, idAdresse, ct);
        adresse["IdClient"] = idClient;
        await geste.InsererAsync("rec.ClientAdresse", "Id", adresse, ct);
    }

    /// <summary>Les colonnes de l'adresse de client que <see cref="AjouterAdresseClientAsync"/> ecrit pour l'adresse <paramref name="idAdresse"/>
    /// (CreateClientAdresse, ClientAdresse.cs:22-47), sans IdClient ; rien n'est ecrit.</summary>
    internal static async Task<Dictionary<string, object?>> AdresseClientAsync(GesteEnCours geste, int idAdresse, CancellationToken ct)
    {
        var typesVoie = false;
        await using (var t = await geste.LireAsync("SELECT CONVERT(bit, CASE WHEN OBJECT_ID(N'v2.TYPE_VOIE') IS NULL THEN 0 ELSE 1 END)", ct))
            if (await t.ReadAsync(ct)) typesVoie = t.GetBoolean(0);
        var libelleVoie = typesVoie
            ? "(SELECT TOP (1) tv.R_TYPEVOIE_LIBELLE_ECRAN FROM v2.TYPE_VOIE AS tv WHERE tv.R_TYPEVOIE_VALEUR = a.TypeVoie)"
            : "a.TypeVoie";
        Dictionary<string, object?> adresse;
        await using (var r = await geste.LireAsync($"""
            SELECT a.NumeroVoie, a.ComplementNumero, {libelleVoie} AS LibelleVoie, a.NomVoie, a.CodePostal, a.Localite, a.Pays,
                   a.SuiteAdresse, a.BoitePostale, a.Cedex
            FROM rec.Adresse AS a WHERE a.Id = @a
            """, ct, new SqlParameter("@a", idAdresse)))
        {
            await r.ReadAsync(ct);
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var ligne = string.Join(" ", new[] { T("NumeroVoie"), T("ComplementNumero"), T("LibelleVoie"), T("NomVoie") }.Where(x => x.Length > 0));
            if (ligne.Length == 0) ligne = ".";
            if (T("BoitePostale").Length > 0) ligne += " BP " + T("BoitePostale");
            var localite = T("Localite") + (T("Cedex").Length > 0 ? " CEDEX " + T("Cedex") : "");
            adresse = new Dictionary<string, object?>
            {
                ["IdAdresse"] = idAdresse, ["TypeAdresse"] = "P", ["ParDefaut"] = true,
                ["LigneAdresse"] = ligne, ["SuiteAdresse"] = T("SuiteAdresse"), ["CodePostal"] = T("CodePostal"),
                ["Localite"] = localite, ["Pays"] = T("Pays"),
            };
        }
        return adresse;
    }

    /// <summary>La juridiction exterieure <paramref name="code"/> si la table de reference la porte (ULT_COMBO_JURIDICTION_EXTERIEURE.cs:17).</summary>
    internal static async Task<bool> JuridictionExisteAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT 1 FROM v2.JURIDICTION_EXTERIEURE WHERE R_JURIDICTIO_VALEUR = @c", ct,
            new SqlParameter("@c", code));
        return await r.ReadAsync(ct);
    }

    /// <summary>La trace de la PC creee (famille « affaire » du journal des gestes : celle des affaires judiciaires).</summary>
    internal static TraceGeste Trace(PcCreee pc, PcSaisie s) =>
        new("affaire", $"procédure collective {pc.Numero ?? "sans numéro"}", pc.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
            new { Pc = pc.Numero, s.NomAffaire, Debiteur = s.Debiteur.Numero, Nature = s.Nature?.Libelle, s.Exterieure,
                  Juridiction = s.JuridictionExterieure, Client = pc.Abrege, pc.ClientExistant, Demande = pc.Demande.Numero });
}
