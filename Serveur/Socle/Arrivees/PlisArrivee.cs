using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Demandes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.Arrivees;

/// <summary>
/// ENREGISTRER UN PLI À L'ARRIVÉE ET CRÉER SES DEMANDES (TRA-004, lot 6 du plan-78e3a1ea, 20/12/2026) : la saisie PROC_ARRIVEE de RIG v2,
/// d'un seul geste (transaction et journal du socle, EcrivainsEcrans.JouerAsync), joué par la route RoutesArrivees.Plis (ModuleArrivees.cs).
///
/// CE QUE RIG v2 ÉCRIT, et la V3 avec lui (RIG_DEV, pli A2616200061 du 11/06/2026 et ses demandes D2616200073 / D2616200074, lus le 20/12) :
///   1. la DEMANDE DU PROCESSUS ARRIVEE (Processus(createDemande) : Demande.CreateDemande, sa propre arrivée et sa propre affaire, catégorie
///      ARRIVEE : PROC_ARRIVEE.DoInitObject, :68-71) -- ici DemandesDuGreffe.CreerAsync (point d'entrée du lot 2), validée « V », sa ligne du
///      rapport close à V ; son arrivée prend le mode et la date du pli (OPE_ARRIVEE.ultModeArrivee_ChangementValeur / ultDateArrivee_, :58-75),
///      DMND_ID_AUTRE = l'affaire du pli et son nom vient de ses demandes (_SauverDemandeArrivee et _GetNomDemande, PROC_ARRIVEE.cs:136-176) ;
///   2. le PLI (OPE_ARRIVEE.DoChargerDonnees, :54-57 ; Arrivee.CreateArrivee, Arrivee.cs:28-42) : numéro de la série ARRD du jour (NUM-016,
///      num.Compteur ARRD par jour ; ARRV_NUM_ARRIVEE), mode (MODE_ARRIVEE utilisable en saisie, PTT par défaut), date (celle saisie à minuit,
///      sinon l'instant), case « A » (:28-31), et SON affaire (Affaire.CreateAffaire, :56) ;
///   3. chaque DEMANDE SAISIE (OPE_DEMANDE.DoChargerDonnees :120-131 et DoSauve :144-158 ; Demande.CreateDemandeSeule, Demande.cs:668-695) :
///      numéro DMD, l'arrivée et l'affaire du pli, fille de la demande d'arrivée, ARRIVEE_SAISIE, EDITION, ETAT_PROSS « 1 » ; le type choisi
///      donne la catégorie, le code processus, les libellés et l'état (niveau 4 : qualifiée « Q », sinon arrivée « A » :
///      ultTypeDemande_ChangementValeur, :217-226) ; le dossier RCS donne DMND_ID_DSRCS, le numéro indicatif, l'adresse et le nom par
///      défaut (MetierDossierRcs, :75-91) ; sa ligne du rapport général reste OUVERTE (CreateLigneRappGene(false), :340-342) ;
///   4. NUMÉRISATION cochée (FDDA 16402) : l'utilisateur désigné devient l'agent de la demande (:146-151) et une ligne de dématérialisation
///      attend l'archivage -- DEMAT_DAS pour un DAS, sinon DEMAT_LIASSE_CFE d'origine ARRIVEE -- avec DMND_TEXTE_PARAMETRE
///      « TypeDemat=…;IdDemat=… » (_AddLigneDemat et _GetParametresDemat, :372-430) ; la case n'est ouverte qu'aux types IMMAT, MODIF, RADIA,
///      RADINS, DAS et à leurs formalités (_categoriesNumerisation, :25 ; :228-246) ;
///   5. les ÉDITIONS à la validation (PROC_ARRIVEE.DoGenererLesDemandesEditions, :77-130) : l'attestation provisoire de dépôt
///      (LOT2_ATTES_PROV) si la case est cochée, le bordereau de numérisation (LOT2_ARRIVEE_1_IMP, ARRIVEE_NB_EX_BDXNUM exemplaires) si la
///      numérisation l'est -- sur la demande d'arrivée, destinataire = la demande saisie ; sans paramètre d'édition, RIG v2 n'en pose pas
///      (« TODO : on fait quoi ? ») et la V3 non plus, en le disant.
/// REFUS (rien d'écrit, aucun numéro consommé) : mode absent de la liste ; aucune demande (ETP_ARRIVEE en porte toujours une) ou plus de 99 ;
/// type ou nom manquant (MetierObligatoire, OPE_DEMANDE.Designer.cs:105, :166) ; type hors de la liste (ULT_COMBO_CATEGORIE :
/// CTGR_SAISIE_ARRIVEE = 1 et un abrégé) ; dossier inconnu ; dossier inadapté au type (ultTypeDemande_VerifierSaisie, :264-277, au mot près) ;
/// numérisation sur un type qui ne l'ouvre pas ; utilisateur désigné inconnu.
/// NON REPRIS (docs/reconstruction/transverse-arrivees.md) : la facturation de l'étape ETP_FACTU_ARRIVEE et EXPRIMER (le client), l'action
/// RCS des types RCS (_CreateActionRcs), la recherche par SIREN ou numéro de liasse (le dossier se donne par son numéro de gestion), le
/// réglage ArriveeNumerisationAllowed du greffe, « Valider et relancer ».
/// </summary>
public static class PlisArrivee
{
    /// <summary>Le nom de l'écran au journal des gestes (celui d'EcritureArrivee).</summary>
    public const string Ecran = EcritureArrivee.Ecran;

    /// <summary>Le processus de la demande d'arrivée, et sa catégorie (PROC_ARRIVEE.DoInitObject, :68).</summary>
    public const string ProcessusArrivee = "ARRIVEE";

    /// <summary>Les types qui ouvrent la case « Numérisation », eux ou leur activité (OPE_DEMANDE._categoriesNumerisation, :25).</summary>
    public static readonly IReadOnlyCollection<string> TypesNumerises = ["IMMAT", "MODIF", "RADIA", "RADINS", "DAS"];

    /// <summary>L'attestation provisoire de dépôt (PROC_ARRIVEE.cs:82) et le bordereau de numérisation (:101).</summary>
    public const string ParametreAttestation = "LOT2_ATTES_PROV", ParametreBordereau = "LOT2_ARRIVEE_1_IMP";

    /// <summary>Le nombre de bordereaux de numérisation (réglage du greffe, soc.Reglage : PARAMETRAGE de RIG v2, PROC_ARRIVEE.cs:115-119 ; 1 sans réglage).</summary>
    public const string ReglageExemplaires = "ARRIVEE_NB_EX_BDXNUM";

    /// <summary>Un type de demande saisi à l'arrivée (rec.TypeDemande, la CATEGORIE de RIG v2).</summary>
    internal sealed record TypeSaisi(int Id, string Reference, string Nom, string Libelle, string LibelleEcran, int Niveau, string FamilleDossier,
                                     string ReferenceActivite)
    {
        /// <summary>La case « Numérisation » est ouverte (:228-246).</summary>
        public bool Numerisable => TypesNumerises.Contains(Reference) || TypesNumerises.Contains(ReferenceActivite);
    }

    /// <summary>Un dossier RCS désigné par son numéro de gestion.</summary>
    private sealed record DossierSaisi(int Id, string NumeroGestion, string TypeRcs, string Designation, int? IdAdresse);

    /// <summary>Une demande contrôlée, prête à écrire.</summary>
    private sealed record DemandePrete(int Rang, DemandeDuPli Saisie, TypeSaisi Type, DossierSaisi? Dossier, string Nom);

    /// <summary>Joue le pli <paramref name="pli"/> dans le geste <paramref name="geste"/>.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, PliArrivee pli, CancellationToken ct)
    {
        // ---- Les contrôles, tous avant la première écriture : un refus ne consomme aucun numéro.
        var (mode, libelleMode, refusMode) = await ModeAsync(geste, pli.Mode, ct);
        if (refusMode is not null) return IssueGeste.Refuser(refusMode);
        var demandes = pli.Demandes ?? [];
        if (demandes.Length == 0)
            return IssueGeste.Refuser("Un pli porte au moins une demande : saisissez son type et son nom (RIG v2 ouvre toujours une demande sous l'arrivée).");
        if (demandes.Length > RoutesArrivees.DemandesAuPlus)
            return IssueGeste.Refuser($"Un pli porte au plus {RoutesArrivees.DemandesAuPlus} demandes ({demandes.Length} saisies).");
        var pretes = new List<DemandePrete>();
        for (var i = 0; i < demandes.Length; i++)
        {
            var (prete, refus) = await ControlerAsync(geste, i + 1, demandes[i], ct);
            if (prete is null) return IssueGeste.Refuser(refus!);
            pretes.Add(prete);
        }

        // ---- 1. La demande du processus ARRIVEE (point d'entrée du lot 2) : sa propre arrivée, sa propre affaire, validée.
        var nomArrivee = NomDemandeArrivee(pretes);
        var (mere, refusMere) = await DemandesDuGreffe.CreerAsync(geste, ProcessusArrivee, "V", nomArrivee, null, ct);
        if (mere is null) return IssueGeste.Refuser(refusMere ?? "La demande d'arrivée n'est pas créée.");
        var instant = Instant(geste.Maintenant, pli.Date);
        // Son arrivée prend le mode et la date du pli (ultModeArrivee / ultDateArrivee mettent à jour les deux arrivées).
        // fix-ok: cause mesurée (banc TransverseArrivees, 20/12/2026) -- « UPDATE a ... FROM v2.ARRIVEE AS a » était refusé par la garde
        // d'écriture du socle (« un ecran genere n'ecrit que v2.* ... (ecrit : a) ») ; les autres retouches de ce fichier : les colonnes
        // DATE_CREATION / ETAT_TRAITEMENT des créations V2 (DematDAS.cs:92-97, DematLiasseCfe.cs:106-111) et une contre-épreuve restaurée.
        await geste.EcrireAsync("""
            UPDATE v2.ARRIVEE SET ARRV_MODE_ARRIVEE = @mode, ARRV_DATEHEURE = @instant
            WHERE ARRV_ID_ARRV = (SELECT DMND_ID_ARRV FROM v2.DEMANDE WHERE DMND_ID_DMND = @d)
            """, ct, new SqlParameter("@mode", mode), new SqlParameter("@instant", instant), new SqlParameter("@d", mere.Id));
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_DATE_VALIDATION = @m WHERE DMND_ID_DMND = @d AND DMND_DATE_VALIDATION IS NULL", ct,
            new SqlParameter("@m", geste.Maintenant), new SqlParameter("@d", mere.Id));

        // ---- 2. Le pli : son numéro ARRD du jour, son mode, sa date, sa case, et son affaire.
        var (arrivee, refusNumero) = await CreerArriveeAsync(geste, mode!, instant, ct);
        if (arrivee is null) return IssueGeste.Refuser(refusNumero!);
        var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE", ct);
        if (colonnes.Contains("DMND_ID_AUTRE"))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_AUTRE = @a WHERE DMND_ID_DMND = @d", ct,
                new SqlParameter("@a", affaire), new SqlParameter("@d", mere.Id));

        // ---- 3 à 5. Les demandes saisies, leur numérisation, leurs éditions.
        var traces = new List<TraceGeste>
        {
            new("demande", $"l'arrivée {arrivee.Numero}", Texte(arrivee.Id), "a cree", null,
                new { Numero = arrivee.Numero, Mode = mode, DateHeure = instant.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), Case = EcritureArrivee.CaseCourrier, Affaire = affaire }),
            new("demande", $"la demande d'arrivée {mere.Numero}", Texte(mere.Id), "a cree", null,
                new { Numero = mere.Numero, Processus = ProcessusArrivee, Etat = "V", Nom = nomArrivee, AffaireDuPli = affaire }),
        };
        var numeros = new List<string> { arrivee.Numero, mere.Numero };
        var editions = new List<EditionGeste>();
        var sansParametre = new SortedSet<string>(StringComparer.Ordinal);
        var idAgent = await CreationV2.IdV2Async(geste, ct);
        foreach (var d in pretes)
        {
            var (id, numero, refus) = await CreerDemandeAsync(geste, d, arrivee.Id, affaire, mere.Id, idAgent, colonnes, ct);
            if (numero is null) return IssueGeste.Refuser(refus!);
            numeros.Add(numero);
            traces.Add(new TraceGeste("demande", $"la demande {numero} « {Tronque(d.Nom, 60)} »", Texte(id), "a cree", null, new
            {
                Numero = numero, Type = d.Type.Reference, Etat = EtatInitial(d.Type), Nom = d.Nom, Dossier = d.Dossier?.NumeroGestion,
                Arrivee = arrivee.Numero, Mere = mere.Numero, d.Saisie.Numerisation, UtilisateurDesigne = d.Saisie.Numerisation ? d.Saisie.UtilisateurDesigne : null,
                d.Saisie.AttestationDepot,
            }));
            if (d.Saisie.AttestationDepot)
                await EditionAsync(geste, ParametreAttestation, mere.Id, numero, d.Nom, bordereau: false, editions, sansParametre, ct);
            if (d.Saisie.Numerisation)
                await EditionAsync(geste, ParametreBordereau, mere.Id, numero, d.Nom, bordereau: true, editions, sansParametre, ct);
        }

        var message = $"Pli n°{arrivee.Numero} enregistré ({libelleMode}, {instant:dd/MM/yyyy}) : "
                      + (pretes.Count == 1 ? $"demande {numeros[2]} créée" : $"{pretes.Count} demandes créées ({string.Join(", ", numeros.Skip(2))})")
                      + $", demande d'arrivée {mere.Numero}.";
        if (editions.Count > 0) message += editions.Count == 1 ? " 1 édition mise dans la file." : $" {editions.Count} éditions mises dans la file.";
        if (sansParametre.Count > 0)
            message += $" Aucun paramètre d'édition {string.Join(", ", sansParametre)} dans la base du greffe : ce document n'est pas posé (comme RIG v2).";
        return new IssueGeste.Fait(message, [.. traces], [.. numeros]) { Editions = [.. editions], Avertissement = sansParametre.Count > 0 };
    }

    // ------------------------------------------------------------ L'ARRIVÉE (partagée avec EcritureArrivee, « Enregistrer une arrivée »)

    /// <summary>Le mode saisi (vide : PTT), en majuscules, s'il est dans MODE_ARRIVEE et utilisable en saisie ; sinon le refus.</summary>
    internal static async Task<(string? Mode, string? Libelle, string? Refus)> ModeAsync(GesteEnCours geste, string? saisi, CancellationToken ct)
    {
        var mode = (string.IsNullOrWhiteSpace(saisi) ? EcritureArrivee.ModeParDefaut : saisi.Trim()).ToUpperInvariant();
        await using var r = await geste.LireAsync(
            "SELECT R_MODEARRIVE_LIBELLE_ECRAN FROM v2.MODE_ARRIVEE WHERE R_MODEARRIVE_VALEUR = @mode AND R_MODEARRIVE_UTILISABLE_SAISIE = 1",
            ct, new SqlParameter("@mode", mode));
        return await r.ReadAsync(ct)
            ? (mode, FormeLigne.Texte(r, "R_MODEARRIVE_LIBELLE_ECRAN").Trim(), null)
            : (null, null, $"Le mode d'arrivée « {mode} » n'est pas dans la liste des modes utilisables en saisie (table MODE_ARRIVEE).");
    }

    /// <summary>LA DATE (OPE_ARRIVEE :52, :67-75) : celle de la saisie à minuit si ce n'est pas le jour ; le jour même, l'instant (Arrivee.cs:33).</summary>
    internal static DateTime Instant(DateTime maintenant, DateOnly? date)
        => date is { } jour && jour.ToDateTime(TimeOnly.MinValue) != maintenant.Date ? jour.ToDateTime(TimeOnly.MinValue) : maintenant;

    /// <summary>L'arrivée créée : son identifiant et son numéro.</summary>
    internal sealed record ArriveeCreee(int Id, string Numero);

    /// <summary>
    /// L'ARRIVÉE d'un pli (Arrivee.CreateArrivee, Arrivee.cs:28-42) : le numéro de la série ARRD du jour du geste (toujours le jour de la saisie,
    /// :34 ; NUM-016), son mode, son instant, sa case « A » (OPE_ARRIVEE.cs:30), sans paiement joint. Le refus de la numérotation sinon.
    /// </summary>
    internal static async Task<(ArriveeCreee? Arrivee, string? Refus)> CreerArriveeAsync(GesteEnCours geste, string mode, DateTime instant, CancellationToken ct)
    {
        var maintenant = geste.Maintenant;
        var n = await geste.AttribuerNumeroAsync(new DemandeNumero(EcritureArrivee.Serie, maintenant.Year, maintenant.DayOfYear), ct);
        if (n.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(n.Numero))
            return (null, $"Numérotation {EcritureArrivee.Serie} : {n.Message ?? "aucun numéro donné"} (code {n.Code}). L'arrivée n'est pas enregistrée.");
        var id = await geste.InsererAsync("v2.ARRIVEE", "ARRV_ID_ARRV", new Dictionary<string, object?>
        {
            ["ARRV_NUM_ARRIVEE"] = n.Numero, ["ARRV_MODE_ARRIVEE"] = mode, ["ARRV_DATEHEURE"] = instant,
            ["ARRV_CASE_COURRIER"] = EcritureArrivee.CaseCourrier, ["ARRV_PAIEMENT_JOINT"] = false,
        }, ct);
        return (new ArriveeCreee(id, n.Numero), null);
    }

    // ------------------------------------------------------------ LES DEMANDES DU PLI

    /// <summary>Les contrôles d'une demande saisie (son rang dans le pli : « demande n°2 ») ; la demande prête, ou le refus.</summary>
    private static async Task<(DemandePrete? Prete, string? Refus)> ControlerAsync(GesteEnCours geste, int rang, DemandeDuPli d, CancellationToken ct)
    {
        var ou = $"(demande n°{rang} du pli)";
        if (string.IsNullOrWhiteSpace(d.TypeDemande)) return (null, $"« Type de demande » est obligatoire {ou}.");
        var type = await TypeAsync(geste.Base, geste.Transaction, d.TypeDemande.Trim(), ct);
        if (type is null)
            return (null, $"Le type de demande « {d.TypeDemande.Trim()} » n'est pas dans la liste des types saisis à l'arrivée {ou}.");
        DossierSaisi? dossier = null;
        if (!string.IsNullOrWhiteSpace(d.Dossier))
        {
            dossier = await DossierAsync(geste, d.Dossier, ct);
            if (dossier is null) return (null, $"Dossier RCS {d.Dossier.Trim()} introuvable dans la base du greffe {ou}.");
            // ultTypeDemande_VerifierSaisie (:264-277), au mot près.
            var famille = type.FamilleDossier.ToUpperInvariant();
            if (type.Niveau > 1 && famille.Length > 0 && !famille.Contains(dossier.TypeRcs, StringComparison.Ordinal))
                return (null, $"Le dossier (de type {dossier.TypeRcs}) est inadapté à ce type de demande ({famille}). {ou}");
        }
        var nom = string.IsNullOrWhiteSpace(d.Nom) ? dossier?.Designation ?? "" : d.Nom.Trim();
        if (nom.Length == 0) return (null, $"« Nom de la demande » est obligatoire {ou}.");
        if (d.Numerisation && !type.Numerisable)
            return (null, $"La numérisation n'est pas offerte au type « {type.Nom} » : RIG v2 la réserve aux types {string.Join(", ", TypesNumerises)} et à leurs formalités {ou}.");
        if (d.Numerisation && d.UtilisateurDesigne is { } designe)
        {
            await using var r = await geste.LireAsync("SELECT 1 FROM soc.Compte WHERE IdV2 = @u AND Desactive = 0", ct, new SqlParameter("@u", designe));
            if (!await r.ReadAsync(ct)) return (null, $"L'utilisateur désigné ({designe}) n'est pas un agent actif du greffe {ou}.");
        }
        return (new DemandePrete(rang, d, type, dossier, nom.Length > 255 ? nom[..255] : nom), null);
    }

    /// <summary>Le type de référence <paramref name="reference"/> s'il est offert à l'arrivée (ULT_COMBO_CATEGORIE : CTGR_SAISIE_ARRIVEE = 1, un abrégé).</summary>
    internal static async Task<TypeSaisi?> TypeAsync(SqlConnection cn, SqlTransaction? tx, string reference, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT TOP (1) t.Id, t.Reference, ISNULL(t.Nom, t.LibelleEcran) AS Nom, ISNULL(t.Libelle, t.LibelleEcran) AS Libelle, t.LibelleEcran, t.Niveau,
                   ISNULL(t.FamilleDossier, '') AS FamilleDossier, ISNULL(a.Reference, '') AS Activite
            FROM rec.TypeDemande AS t LEFT JOIN rec.TypeDemande AS a ON a.Id = t.IdActivite
            WHERE {OffertALArrivee} AND t.Reference = @r ORDER BY t.Niveau DESC, t.Id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@r", reference);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new TypeSaisi(r.GetInt32(0), FormeLigne.Texte(r, "Reference").Trim(), FormeLigne.Texte(r, "Nom").Trim(), FormeLigne.Texte(r, "Libelle").Trim(),
                             FormeLigne.Texte(r, "LibelleEcran").Trim(), Convert.ToInt32(r["Niveau"], CultureInfo.InvariantCulture),
                             FormeLigne.Texte(r, "FamilleDossier").Trim(), FormeLigne.Texte(r, "Activite").Trim());
    }

    /// <summary>Le filtre de la liste des types de RIG v2 (ULT_COMBO_CATEGORIE.cs : WHERE CTGR_SAISIE_ARRIVEE = 1 AND NOT CTGR_ABREGE IS NULL).</summary>
    internal const string OffertALArrivee = "t.SaisieArrivee = 1 AND t.Abrege IS NOT NULL";

    private static async Task<DossierSaisi?> DossierAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) s.Id, s.NumeroGestion, s.TypeRcs, e.Denomination, e.Patronyme, e.Prenom, e.IdAdresse
            FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite WHERE s.Genre = 'Rcs' AND s.NumeroGestion = @n ORDER BY s.Id
            """, ct, new SqlParameter("@n", numero.Replace(" ", "", StringComparison.Ordinal).Trim()));
        if (!await r.ReadAsync(ct)) return null;
        // DesignationEtatCivilSansCivilite (MetierDossierRcs, :81) : la dénomination, sinon « patronyme prénom » d'une personne physique.
        var patronyme = FormeLigne.Texte(r, "Patronyme").Trim();
        var designation = patronyme.Length > 0 ? $"{patronyme} {FormeLigne.Texte(r, "Prenom").Trim()}".Trim() : FormeLigne.Texte(r, "Denomination").Trim();
        return new DossierSaisi(r.GetInt32(0), FormeLigne.Texte(r, "NumeroGestion").Trim(), FormeLigne.Texte(r, "TypeRcs").Trim().ToUpperInvariant(),
                                designation, r["IdAdresse"] as int?);
    }

    /// <summary>L'état d'une demande saisie : qualifiée au niveau 4, arrivée sinon (ultTypeDemande_ChangementValeur, :223).</summary>
    internal static string EtatInitial(TypeSaisi type) => type.Niveau == 4 ? "Q" : "A";

    /// <summary>
    /// _GetNomDemande (PROC_ARRIVEE.cs:142-166) : une seule demande, son nom ; plusieurs, pour chacune le numéro de gestion de son dossier,
    /// sinon son nom (au-delà de 10 caractères : les 10 premiers et « ... »), séparés par « / » ; 255 caractères au plus (VerifieLongueurMax).
    /// </summary>
    private static string NomDemandeArrivee(IReadOnlyList<DemandePrete> demandes)
    {
        var nom = demandes.Count == 1
            ? demandes[0].Nom
            : string.Join("/", demandes.Select(d => d.Dossier is { } dossier ? dossier.NumeroGestion : d.Nom.Length < 11 ? d.Nom : d.Nom[..10] + "..."));
        return nom.Length > 255 ? nom[..255] : nom;
    }

    /// <summary>Une demande saisie sous le pli (3 et 4 de l'en-tête) ; son id et son numéro, ou le refus de la numérotation DMD.</summary>
    private static async Task<(int Id, string? Numero, string? Refus)> CreerDemandeAsync(GesteEnCours geste, DemandePrete d, int idArrivee, int idAffaire,
        int idMere, int? idAgent, HashSet<string> colonnes, CancellationToken ct)
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (0, null, refus);
        var utilisateur = d.Saisie.Numerisation && d.Saisie.UtilisateurDesigne is { } designe ? designe : idAgent;
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_ETAT_DEMANDE"] = EtatInitial(d.Type), ["DMND_EN_COURS"] = false,
            ["DMND_CODE_PROSS"] = d.Type.Reference, ["DMND_LIBELLE"] = Tronque(d.Type.Libelle, 70), ["DMND_LIBELLE_ECRAN"] = Tronque(d.Type.LibelleEcran, 35),
            ["DMND_ID_CTGR"] = await CreationV2.NumeroCategorieV2Async(geste, d.Type.Id, ct),
            ["DMND_ID_ARRV"] = idArrivee, ["DMND_ID_AFFRE"] = idAffaire, ["DMND_ID_DMND_MERE"] = idMere,
            ["DMND_ARRIVEE_SAISIE"] = true, ["DMND_EDITION"] = true, ["DMND_ETAT_PROSS"] = "1",
            ["DMND_NOM"] = d.Nom, ["DMND_NUM_INDICATIF"] = d.Dossier?.NumeroGestion, ["DMND_ID_DSRCS"] = d.Dossier?.Id, ["DMND_ID_ADRBS"] = d.Dossier?.IdAdresse,
            ["DMND_ID_UTLST"] = utilisateur, ["DMND_DATE_CREATION"] = geste.Maintenant, ["DMND_NOM_UTILISATEUR"] = geste.Agent.NomAffiche,
        };
        var id = await CreationV2.InsererAsync(geste, "v2.DEMANDE", "DMND_ID_DMND",
            valeurs.Where(v => colonnes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        // Sa ligne du rapport général, ouverte (CreateLigneRappGene(false) : RIG_DEV, D2616200074, ligne 1 sans heure de fin).
        await CreationV2.EcrireLigneRapportAsync(geste, id, idAgent, 1, null, ct);
        if (d.Saisie.Numerisation) await NumeriserAsync(geste, d, id, colonnes, ct);
        return (id, numero, null);
    }

    /// <summary>La ligne de dématérialisation en attente d'archivage (« 1 », eDematArchivageEtat.AttenteArchivage) et DMND_TEXTE_PARAMETRE.</summary>
    private static async Task NumeriserAsync(GesteEnCours geste, DemandePrete d, int idDemande, HashSet<string> colonnes, CancellationToken ct)
    {
        int idDemat;
        string typeDemat;
        if (d.Type.Reference == "DAS")
        {
            var colDas = await EditionsV2.ColonnesAsync(geste, "v2.DEMAT_DAS", ct);
            var das = new Dictionary<string, object?>
            {
                ["DMTDAS_ID_DMND"] = idDemande, ["DMTDAS_NUM_CREFO"] = "0", ["DMTDAS_SIREN"] = null, ["DMTDAS_NUM_GESTION"] = d.Dossier?.NumeroGestion,
                ["DMTDAS_ARCHIVAGE_ETAT"] = "1", ["DMTDAS_CODE_EMETTEUR"] = "ARRIVEE",
                // DematDAS.CreateDematDAS (DematDAS.cs:92-97) : la date de création et l'état « intégrée » (eDematEtatTraitement.IntegreSucces).
                ["DMTDAS_DATE_CREATION"] = geste.Maintenant, ["DMTDAS_ETAT_TRAITEMENT"] = "1",
            };
            idDemat = await CreationV2.InsererAsync(geste, "v2.DEMAT_DAS", "DMTDAS_ID_DMTDAS", das.Where(v => colDas.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            typeDemat = "DAS";
        }
        else
        {
            var colCfe = await EditionsV2.ColonnesAsync(geste, "v2.DEMAT_LIASSE_CFE", ct);
            var cfe = new Dictionary<string, object?>
            {
                ["DMTLCF_ID_DMND"] = idDemande, ["DMTLCF_ID_DSRCS"] = d.Dossier?.Id, ["DMTLCF_NUM_GESTION"] = d.Dossier?.NumeroGestion,
                ["DMTLCF_ARCHIVAGE_ETAT"] = "1", ["DMTLCF_ORIGINE"] = "ARRIVEE",
                // DematLiasseCfe.CreateDematLiasseCfe (DematLiasseCfe.cs:106-111) : la date de création et l'état « intégrée ».
                ["DMTLCF_DATE_CREATION"] = geste.Maintenant, ["DMTLCF_ETAT_TRAITEMENT"] = "1",
            };
            idDemat = await CreationV2.InsererAsync(geste, "v2.DEMAT_LIASSE_CFE", "DMTLCF_ID_DMTLCF", cfe.Where(v => colCfe.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            // _GetParametresDemat (:415-429) : DCA a son type ; les autres types numérisés sont des formalités (FOR).
            typeDemat = d.Type.Reference == "DCA" ? "DCA" : "FOR";
        }
        if (colonnes.Contains("DMND_TEXTE_PARAMETRE"))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_TEXTE_PARAMETRE = @p WHERE DMND_ID_DMND = @d", ct,
                new SqlParameter("@p", $"TypeDemat={typeDemat};IdDemat={Texte(idDemat)}"), new SqlParameter("@d", idDemande));
    }

    /// <summary>
    /// Une édition de PROC_ARRIVEE.DoGenererLesDemandesEditions (:80-125) : sur la demande d'arrivée, destinataire = la demande saisie, source
    /// « Arrivée » (entité DEMANDE, id de la demande d'arrivée) ; le bordereau porte aussi le type de document ARRIVEE, le numéro de la demande en
    /// observation et ARRIVEE_NB_EX_BDXNUM exemplaires. Sans paramètre d'édition, rien (noté dans <paramref name="sansParametre"/>).
    /// </summary>
    private static async Task EditionAsync(GesteEnCours geste, string code, int idMere, string numero, string nom, bool bordereau, List<EditionGeste> editions,
        SortedSet<string> sansParametre, CancellationToken ct)
    {
        var parametre = await EditionsV2.ParametreAsync(geste, code, ct);
        var reprise = parametre is null ? null : await EditionsV2.RepriseParametreAsync(geste, code, ct);
        if (parametre is null || reprise is null)
        {
            sansParametre.Add(code);
            return;
        }
        var (libelle, autres) = reprise.Value;
        autres.TryAdd("DMNED_CODE_MAQUETTE", code);
        autres["DMNED_REFERENCE_DESTINATAIRE"] = numero;
        autres["DMNED_DESIGNATION_DESTINATAIRE"] = nom;
        autres["DMNED_LIBELLE_SOURCE"] = "Arrivée";
        if (bordereau)
        {
            autres["DMNED_TYPE_DOCUMENT"] = "ARRIVEE";
            autres["DMNED_OBSERVATION"] = numero;
            autres["DMNED_NOMBRE_EXEMPLAIRE"] = await ExemplairesAsync(geste, ct);
        }
        var id = await EditionsV2.DemandeEditionAsync(geste, idMere, parametre, libelle, "DEMANDE", Texte(idMere),
            autres.TryGetValue("DMNED_LOT", out var lot) ? lot as string : null, autres.TryGetValue("DMNED_IMPRIMANTE", out var imp) ? imp as string : null,
            ct, autres);
        editions.Add(new EditionGeste(libelle, nom, autres.TryGetValue("DMNED_LOT", out var file) ? file as string ?? "" : "", EditionsV2.Phase("C")) { IdEdition = id });
    }

    /// <summary>ARRIVEE_NB_EX_BDXNUM (Parametrage.GetParametrage, PROC_ARRIVEE.cs:115-119), un réglage du greffe : soc.Reglage (SOC-003, la
    /// table PARAMETRAGE de RIG v2 reprise). 1 sans réglage, ou s'il n'est pas un nombre positif.</summary>
    private static async Task<short> ExemplairesAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Valeur FROM soc.Reglage WHERE Code = @c", ct,
            new SqlParameter("@c", SqlDbType.NVarChar, 100) { Value = ReglageExemplaires });
        return await r.ReadAsync(ct) && short.TryParse(Convert.ToString(r[0], CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0
            ? n : (short)1;
    }

    private static string Texte(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static string Tronque(string texte, int longueur) => texte.Length > longueur ? texte[..longueur] : texte;
}
