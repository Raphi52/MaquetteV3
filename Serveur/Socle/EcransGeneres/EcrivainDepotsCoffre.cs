using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Dépôts reçus au coffre-fort » (PROC_DCOFFRE) : un administrateur ou un mandataire judiciaire a déposé un document au coffre-fort du greffe ; l'agent l'accepte (il devient un
/// dépôt de la procédure, avec son événement, son certificat et sa facture) ou le refuse. Lot 7 du plan-9ec7f16d, 23/12/2026 ; 1 264 documents acceptés et 95 refusés depuis 2025.
///
/// SOURCE (ancien RIG) : RIG\DLL\Processus\PROC_TRANSDOC\PROC_TRANSDOC\PROC_DCOFFRE\PROC_DCOFFRE_GED.cs et son étape
/// RIG\DLL\EtapeJudiciaire\Rig_Etape_Instance\PROCEDURE_COLLECTIVE\Saisie\ETP_DCOFFRE\OPE_DCOFFRE.cs :
///   - LE DOCUMENT : sa demande DCOFFRE qualifiée et sa fiche DEMAT_CFEC_AJMJ ; le type du dépôt donne le code de l'événement (DEMAT_CFEC_AJMJ_TYPE_DEPOT, _ChargerEvePro), daté du jour ;
///   - LA PIÈCE : l'événement reçoit le document même si son code n'en prévoit pas (13 des 20 dépôts tirés) ; sa nature est celle du code, ou celle que l'agent choisit, son déposant un organe de la procédure ;
///   - ACCEPTÉ : les étapes du dépôt sur une procédure collective ou une prévention (EcrivainDepotsEvenementPc.DeposerAsync), sur la demande reçue : elle est validée, son nom suit celui de
///     l'affaire ; la fiche est traitée (état 2, « A », date) ; le document part à la numérisation avec son événement, son dépôt et son certificat (DEMAT_CFEC_AJMJ_VIDIGED, état 2) ;
///   - REFUSÉ : la demande passe à l'état O, « REJET (motif) … » ; la fiche est traitée (« R », motif).
/// CONTRÔLES (DoVerifier) : le document a une nature et un déposant ; le document consulté avant de l'accepter ou de le refuser.
/// ÉCART NOMMÉ : le courriel du refus au mandataire (_EnvoiEmailAuMandatairePC) n'est pas envoyé -- tout échange reste éteint ; le message le dit.
/// </summary>
internal sealed class EcrivainDepotsCoffre : IEcrivainEcran
{
    public string Procedure => "PROC_DCOFFRE";
    public string Ecran => "Dépôts reçus au coffre-fort";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    internal const string ChampDemande = "N° de la demande", ChampVu = "Document consulté", ChampDateDepot = "Date du dépôt", ChampNature = "Nature du document", EtapeRefus = "Réclamation ou refus", ChampDecision = "Décision", ChampMotif = "Motif du refus", Refuser = "Refuser le document";

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        const string etape = DepotsPcV2.EtapeDocument;
        string S(string champ) => Saisi(geste, etape, champ);
        if (S(ChampDemande) is not { Length: > 0 } numero) return IssueGeste.Refuser(IssueGeste.Champ(etape, ChampDemande, Obligatoire(ChampDemande)));
        DepotsPcV2.DocumentRecu recu;
        string affaire, codeEvenement, coffre;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) d.Id AS DMND_ID_DMND, d.Etat AS DMND_ETAT_DEMANDE, d.Nom AS DMND_NOM, d.IdAffaire AS DMND_ID_AFFRE, f.CFECAJ_ID_CFECAJ, f.CFECAJ_DATE_DEPOT, f.CFECAJ_NUMERO_AFF, f.CFECAJ_COFFRE_DEPOSANT, t.CFECAJTD_CODE_EVE_PRO
            FROM rcs.Demande AS d JOIN v2.DEMAT_CFEC_AJMJ AS f ON f.CFECAJ_ID_DMND = d.Id
            LEFT JOIN v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT AS t ON t.CFECAJTD_VALEUR = f.CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT
            WHERE d.NumeroDemande = @n AND d.CodeFonction = 'DCOFFRE' ORDER BY f.CFECAJ_ID_CFECAJ
            """, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser(IssueGeste.Champ(etape, ChampDemande, $"La demande « {numero} » n'est pas un document reçu au coffre-fort."));
            if (FormeLigne.Texte(r, "DMND_ETAT_DEMANDE") != "Q") return IssueGeste.Refuser(IssueGeste.Champ(etape, ChampDemande, $"Le document de la demande {numero} est déjà traité."));
            recu = new DepotsPcV2.DocumentRecu(r.GetInt32(0), numero, FormeLigne.Texte(r, "DMND_NOM"), r["DMND_ID_AFFRE"] is int a ? a : null, Convert.ToInt32(r["CFECAJ_ID_CFECAJ"], CultureInfo.InvariantCulture),
                (FormeLigne.DateDe(r, "CFECAJ_DATE_DEPOT") ?? geste.Maintenant).Date);
            (affaire, codeEvenement, coffre) = (NumeroPc(FormeLigne.Texte(r, "CFECAJ_NUMERO_AFF")), FormeLigne.Texte(r, "CFECAJTD_CODE_EVE_PRO").Trim(), FormeLigne.Texte(r, "CFECAJ_COFFRE_DEPOSANT").Trim());
        }
        // Ce que RIG v2 remplit en ouvrant le document : la procédure du déposant, l'événement de son type de dépôt daté du jour, la date du dépôt.
        var propositions = new Dictionary<string, string>();
        void Proposer(string section, string champ, string valeur)
        {
            if (valeur.Length == 0 || Saisi(geste, section, champ).Length > 0) return;
            propositions[GesteEcran.Cle(section, champ)] = valeur;
            geste.Proposer(section, champ, valeur);
        }
        var jour = geste.Maintenant.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Proposer(etape, ChampDateDepot, recu.DateDepot.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (Saisi(geste, EtapeRefus, ChampDecision) != Refuser)
        {
            Proposer(EcrivainDepotsEvenementPc.EtapeProcedure, EcrivainDepotsEvenementPc.ChampNumero, affaire);
            Proposer(EcrivainDepotsEvenementPc.EtapeEvenement, EcrivainDepotsEvenementPc.ChampCode, codeEvenement);
            Proposer(EcrivainDepotsEvenementPc.EtapeEvenement, EcrivainDepotsEvenementPc.ChampDate, jour);
            // Le déposant : l'organe en mission sur la procédure dont le coffre est celui du dépôt.
            await using var r = await geste.LireAsync("""
                SELECT TOP (1) CONCAT(RTRIM(g.FonctionOrgane), ' ', RTRIM(m.Abrege)) AS Organe FROM pcol.ProcedureCollective AS p JOIN pcol.MandataireDesigne AS g ON g.IdProcedure = p.Id
                JOIN pcol.MandataireJudiciaire AS m ON m.Id = g.IdMandataireJudiciaire WHERE p.NumeroProcedure = @n AND m.NomCoffre = @c AND ISNULL(g.EstMissionTerminee, 0) = 0 ORDER BY g.Ordre
                """, ct, new SqlParameter("@n", Saisi(geste, EcrivainDepotsEvenementPc.EtapeProcedure, EcrivainDepotsEvenementPc.ChampNumero) is { Length: > 0 } pc ? pc : affaire), new SqlParameter("@c", coffre));
            if (coffre.Length > 0 && await r.ReadAsync(ct)) Proposer(EcrivainDepotsEvenementPc.EtapeEvenement, DepotsPcV2.ChampDeposant, r.GetString(0).Trim());
        }
        IssueGeste Rouge(params ChampEnErreur[] erreurs) => (IssueGeste.Refus)IssueGeste.Refuser(erreurs) with { Propositions = propositions };
        if (!EditionsRcsV2.Coche(S(ChampVu)))
            return Rouge(IssueGeste.Champ(etape, ChampVu, "Le document n'a pas été visualisé. Vous devez visualiser le document pour pouvoir valider le processus."));
        if (Saisi(geste, EtapeRefus, ChampDecision) == Refuser)
            return Saisi(geste, EtapeRefus, ChampMotif) is { Length: > 0 } motif ? await RefuserAsync(geste, recu, motif, ct) : Rouge(IssueGeste.Champ(EtapeRefus, ChampMotif, "Le motif du refus est obligatoire."));
        if (S(ChampDateDepot) is { Length: > 0 } saisie)
        {
            if (Date(saisie) is not { } date || date.Date > geste.Maintenant.Date) return Rouge(IssueGeste.Champ(etape, ChampDateDepot, $"« {ChampDateDepot} » : une date lisible, au plus tard aujourd'hui."));
            recu = recu with { DateDepot = date.Date };
        }
        // Le document entre au dossier avec son événement : il lui faut une nature et un déposant (DoVerifier : « Nature document AJMJ non renseignée », « Nom déposant AJMJ non renseigné »).
        if (Saisi(geste, EcrivainDepotsEvenementPc.EtapeEvenement, EcrivainDepotsEvenementPc.ChampCode) is { Length: > 0 } code && await DepotsPcV2.CodeAsync(geste, code, ct) is { } lu)
        {
            if (S(ChampNature).Length == 0 && string.IsNullOrWhiteSpace(lu.NatureDocGed))
                return Rouge(IssueGeste.Champ(etape, ChampNature, "La nature du document doit être renseignée pour l'intégration du document en GED."));
            if (S(ChampNature) is { Length: > 0 } nature)
            {
                await using var natures = await geste.LireAsync("SELECT COUNT(*) FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = @n", ct, new SqlParameter("@n", nature));
                if (!await natures.ReadAsync(ct) || natures.GetInt32(0) == 0) return Rouge(IssueGeste.Champ(etape, ChampNature, $"« {nature} » n'est pas une nature de document de la liste (paramétrage de la GED)."));
            }
            recu = recu with { Nature = S(ChampNature) };
            if (Saisi(geste, EcrivainDepotsEvenementPc.EtapeEvenement, DepotsPcV2.ChampDeposant).Length == 0)
                return Rouge(IssueGeste.Champ(EcrivainDepotsEvenementPc.EtapeEvenement, DepotsPcV2.ChampDeposant, "Le nom de déposant doit être renseigné pour l'intégration du document en GED (« MDJ », « LIQ », « ADJ »…)."));
        }
        var issue = await EcrivainDepotsEvenementPc.DeposerAsync(geste, recu, ct);
        return issue is IssueGeste.Refus refus && propositions.Count > 0 ? refus with { Propositions = propositions } : issue;
    }

    /// <summary>« 2025RJ534 » du déposant, « 2025RJ0534 » au greffe : quatre chiffres.</summary>
    internal static string NumeroPc(string saisi) =>
        Regex.Match(saisi.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant(), @"^(\d{4})([A-Z]+)(\d{1,4})$") is { Success: true } m ? $"{m.Groups[1].Value}{m.Groups[2].Value}{m.Groups[3].Value.PadLeft(4, '0')}" : saisi.Trim();

    private static async Task<IssueGeste> RefuserAsync(GesteEnCours geste, DepotsPcV2.DocumentRecu recu, string motif, CancellationToken ct)
    {
        await geste.EcrireAsync("UPDATE rcs.Demande SET Etat = 'O', ValideeLe = @j, Nom = LEFT(CONCAT('REJET (', @m, ') ', Nom), 255) WHERE Id = @d", ct,
            new SqlParameter("@j", geste.Maintenant), new SqlParameter("@m", motif), new SqlParameter("@d", recu.IdDemande));
        await DepotsPcV2.FicheTraiteeAsync(geste, recu, "R", motif, ct);
        return IssueGeste.Ecrit($"Document de la demande {recu.Numero} refusé : {motif}. Aucun courriel n'est parti au mandataire (envois éteints) : prévenez-le.", [recu.IdDemande.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("demande", $"le document reçu au coffre-fort {recu.Nom}", recu.IdDemande.ToString(CultureInfo.InvariantCulture), "a modifie", new { Etat = "Q" }, new { Etat = "O", Motif = motif }));
    }
}

/// <summary>Ce que le dépôt d'un document reçu au coffre-fort ajoute au dépôt sur une procédure collective (OPE_DCOFFRE.cs, ValidationSauver et _MiseAttenteEnGedPieceJointe).</summary>
internal static partial class DepotsPcV2
{
    internal const string EtapeDocument = "Document reçu", CodeCoffre = "DCOFFRE";

    /// <summary>Le document reçu : sa demande qualifiée, son affaire si elle en a une, sa fiche DEMAT_CFEC_AJMJ, la date de son dépôt.</summary>
    internal sealed record DocumentRecu(int IdDemande, string Numero, string Nom, int? IdAffaire, int IdFiche, DateTime DateDepot)
    {
        /// <summary>La nature choisie par l'agent (VIDIGED_PARAMETRAGE, NATURE_DOC) ; vide : celle du code de l'événement.</summary>
        public string Nature { get; init; } = "";
    }

    private static async Task<DemandeCreee> ReprendreAsync(GesteEnCours geste, DocumentRecu recu, CancellationToken ct)
    {
        var affaire = recu.IdAffaire ?? await geste.InsererAsync("rcs.Affaire", "Id", new Dictionary<string, object?> { ["CreeLe"] = geste.Maintenant }, ct);
        await geste.EcrireAsync("UPDATE rcs.Demande SET Etat = 'V', ValideeLe = @j, ModifieeLe = @j, IdAffaire = @a, NomAgent = @u WHERE Id = @d", ct,
            new SqlParameter("@j", geste.Maintenant), new SqlParameter("@a", affaire), new SqlParameter("@u", geste.Agent.AuteurV2), new SqlParameter("@d", recu.IdDemande));
        // Un rattachement que l'arrivée du document avait posé est refait par celui du dépôt.
        await geste.EcrireAsync("DELETE FROM rcs.DemandeObjet WHERE IdDemande = @d AND Nature IN (N'Procedure', N'Prevention', N'DepotProcedure')", ct, new SqlParameter("@d", recu.IdDemande));
        return new DemandeCreee(recu.IdDemande, recu.Numero, affaire);
    }

    /// <summary>Les éditions d'un document reçu, dans l'ordre de RIG v2 (celles de l'événement, le certificat, la facture) ; le certificat reste au dossier, ni imprimé ni renvoyé au coffre ;
    /// l'événement édité se rattache à la demande (rcs.DemandeObjet).</summary>
    internal static async Task ClasserEditionsAsync(GesteEnCours geste, DepotEcrit depot, int? certificat, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_ORDRE_GROUPE = n.Rang, DMNED_GROUPAGE_AUTOMATIQUE = 1
            FROM (SELECT DMNED_ID_DMNED, ROW_NUMBER() OVER (ORDER BY CASE DMNED_CODE_ENTITE_SOURCE WHEN 'EVT_PROC' THEN 0 WHEN 'DEPOT_PC' THEN 1 ELSE 2 END, DMNED_ID_DMNED) AS Rang FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d) AS n
            WHERE n.DMNED_ID_DMNED = v2.DEMANDE_EDITION.DMNED_ID_DMNED
            """, ct, new SqlParameter("@d", depot.IdDemande));
        if (certificat is { } c)
            await geste.EcrireAsync("UPDATE v2.DEMANDE_EDITION SET DMNED_IMPRESSION = 0, DMNED_ENVOI_AU_COFFRE = 0 WHERE DMNED_ID_DMNED = @e", ct, new SqlParameter("@e", c));
        await geste.EcrireAsync("""
            INSERT INTO rcs.DemandeObjet (IdDemande, Nature, IdEvenement)
            SELECT @d, N'Evenement', @v WHERE EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC')
            """, ct, new SqlParameter("@d", depot.IdDemande), new SqlParameter("@v", depot.IdEvenement));
    }

    /// <summary>Le document reçu, proposé au tableau d'édition pour être imprimé (RIG v2 2026.6, #1403 et #1986 : OPE_DCOFFRE._GenererLesEditionsPieces, PieceNumImpression.CreerDemandeEdition) :
    /// « Pièce coffre AJMJ - nature (1 pièce) », après les autres éditions, document interne, impression décochée, recto verso. Un document absent des archives ou ni PDF ni TIF n'y est pas.</summary>
    internal static async Task EditionPieceRecueAsync(GesteEnCours geste, DocumentRecu recu, CodeAvecDepot code, Pc pc, bool prevention, int idDemande, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.GED_RIG')", ct) is null or DBNull) return;
        if (await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) g.GDRG_NUM_DOCUMENT FROM v2.DEMAT_CFEC_AJMJ AS f JOIN v2.GED_RIG AS g ON g.GDRG_NUM_DOCUMENT = f.CFECAJ_GUID_VIDIGED
            WHERE f.CFECAJ_ID_CFECAJ = @f AND (g.GDRG_EXTENSION LIKE '%pdf%' OR g.GDRG_EXTENSION LIKE '%tif%')
            """, ct, new SqlParameter("@f", recu.IdFiche)) is not string document) return;
        var nature = recu.Nature.Length > 0 ? recu.Nature : code.NatureDocGed?.Trim() ?? "";
        var libelle = nature.Length == 0 ? "Nature non renseignée" : await RelancesRsurv.Scalaire(geste,
            "SELECT TOP (1) NULLIF(RTRIM(VGPRM_LIBELLE), '') FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_CODE = @n", ct, new SqlParameter("@n", nature)) as string ?? nature;
        var titre = $"Pièce coffre AJMJ - {libelle} (1 pièce)";
        var table = prevention ? "pcol.Prevention" : "pcol.ProcedureCollective";
        var source = (await EditionsV2.ColonnesAsync(geste, table, ct)).Contains("NumeroSource")
            ? await RelancesRsurv.Scalaire(geste, $"SELECT NULLIF(NumeroSource, '') FROM {table} WHERE Id = @i", ct, new SqlParameter("@i", pc.Id)) as string : null;
        await EditionsV2.DemandeEditionAsync(geste, idDemande, EditionsV2.SansParametre(titre, "EMISSION_SIMPLE"), titre, source is null ? null : prevention ? "PREVENTION" : "PROC_COLL", source, null, null, ct,
            new Dictionary<string, object?>
            {
                ["DMNED_NUM_DOCUMENT_EDITION"] = document, ["DMNED_PHASE_TRAITEMENT"] = "G", ["DMNED_IMPRESSION"] = false, ["DMNED_RECTO_VERSO"] = true,
                ["DMNED_DESIGNATION_DESTINATAIRE"] = EditionsEvenementV2.DocumentInterne, ["DMNED_LES_NUMEROS"] = pc.Numero,
                ["DMNED_NUM_ORDRE_GROUPE"] = await RelancesRsurv.Scalaire(geste, "SELECT COUNT(*) + 1 FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d", ct, new SqlParameter("@d", idDemande)),
            });
    }

    /// <summary>L'édition « Facture » du dépôt facturé : source la procédure, au client facturé, par le programme de facture de RIG (FACT_3_IMP, RIG_LOT_UN), sans impression directe.
    /// Tout dépôt sur procédure facturé l'édite dans RIG v2, reçu au coffre-fort ou non (4 DEPPC et 15 DCOFFRE sur les 19 facturés tirés).</summary>
    internal static async Task<int?> EditionFactureAsync(GesteEnCours geste, Pc pc, bool prevention, DepotEcrit depot, int client, CancellationToken ct)
    {
        if (await EditionsEvenementV2.ReglageEditionAsync(geste, EcrivainChangementJuge.ReglageFacture, ct) is not { } reglage) return null;
        string nom;
        await using (var r = await geste.LireAsync("SELECT Civilite, Nom, Prenom FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", client)))
            nom = await r.ReadAsync(ct) ? $"{(FormeLigne.Texte(r, "Civilite").Trim() is var c && c is "PM" or "ND" ? "" : c)} {FormeLigne.Texte(r, "Nom").Trim()} {FormeLigne.Texte(r, "Prenom").Trim()}".Trim() : "";
        var table = prevention ? "pcol.Prevention" : "pcol.ProcedureCollective";
        var numeroSource = (await EditionsV2.ColonnesAsync(geste, table, ct)).Contains("NumeroSource")
            ? await RelancesRsurv.Scalaire(geste, $"SELECT NumeroSource FROM {table} WHERE Id = @i", ct, new SqlParameter("@i", pc.Id)) as string : null;
        var e = new EditionsEvenementV2.Edition
        {
            Parametres = new SortedDictionary<string, string>(reglage.Parametres, StringComparer.Ordinal), TypeGeneration = "RIG_LOT_UN", LibelleImpose = "Facture", SansListeDestinataires = true,
            Impression = false, LibelleSource = pc.Nom,
        };
        foreach (var (colonne, valeur) in new (string, object?)[]
                 {
                     ("DMNED_CODE_ENTITE_SOURCE", prevention ? "PREVENTION" : "PROC_COLL"), ("DMNED_VALEUR_ID_SOURCE", numeroSource), ("DMNED_VALEUR_ID_DESTINATAIRE", client.ToString(CultureInfo.InvariantCulture)),
                     ("DMNED_TYPE_DESTINATAIRE", "ENTITE"), ("DMNED_DESIGNATION_DESTINATAIRE", nom), ("DMNED_BLOC_ADRESSE_DESTINATAIRE", (await FacturationV2.AdresseClientAsync(geste, client, ct))?.Bloc),
                     ("DMNED_IMPRESSION", false), ("DMNED_GROUPAGE_AUTOMATIQUE", true), ("DMNED_READ_ONLY", true), ("DMNED_LES_NUMEROS", pc.Numero),
                     ("DMNED_PARAMETRE_GENERATION", Generation(new Dictionary<string, string> { ["HAS_OBSERVATION"] = await ObservationAsync(geste, EcrivainChangementJuge.ReglageFacture, ct), ["NUM_DEMANDE"] = depot.NumeroDemande })),
                 })
            e.Colonnes[colonne] = valeur;
        return (await EditionsEvenementV2.DeposerAsync(geste, depot.IdDemande, e, ct)).Id;
    }

    /// <summary>La fiche du document traitée par le greffe : état 2 (eDematEtat.TraiteGreffe), acceptée (« A ») ou refusée (« R », motif).</summary>
    internal static Task<int> FicheTraiteeAsync(GesteEnCours geste, DocumentRecu recu, string decision, string? motif, CancellationToken ct) =>
        geste.EcrireAsync("UPDATE v2.DEMAT_CFEC_AJMJ SET CFECAJ_DEMAT_ETAT = '2', CFECAJ_ETAT_TRAITEMENT_RIG = @e, CFECAJ_DATE_TRAITEMENT_RIG = @j, CFECAJ_MOTIF_REJET = @m WHERE CFECAJ_ID_CFECAJ = @f", ct,
            new SqlParameter("@e", decision), new SqlParameter("@j", geste.Maintenant), new SqlParameter("@m", (object?)motif ?? DBNull.Value), new SqlParameter("@f", recu.IdFiche));

    /// <summary>La fiche acceptée, et le document mis en attente de numérisation avec son événement, son dépôt et son certificat (DEMAT_CFEC_AJMJ_VIDIGED).</summary>
    internal static async Task TraiterDocumentAsync(GesteEnCours geste, DocumentRecu recu, CodeAvecDepot code, DepotEcrit depot, Deposant? deposant, int? certificat, CancellationToken ct)
    {
        await FicheTraiteeAsync(geste, recu, "A", null, ct);
        await geste.InsererAsync("v2.DEMAT_CFEC_AJMJ_VIDIGED", "CFECAJV_ID_CFECAJV", new Dictionary<string, object?>
        {
            ["CFECAJV_ID_CFECAJ"] = recu.IdFiche, ["CFECAJV_ID_EVNPR"] = depot.IdEvenement, ["CFECAJV_ID_DPTPC"] = depot.IdDepot, ["CFECAJV_ID_DMNED"] = certificat, ["CFECAJV_DEMAT_ETAT"] = "2", ["CFECAJV_FORCER_VIDIGED_SANS_DMNED"] = false,
            ["CFECAJV_DATE_CREATION"] = geste.Maintenant, ["CFECAJV_NATURE_DOC"] = code.NatureDocGed, ["CFECAJV_TYPE_DEPOSANT"] = deposant is null ? code.TypeDeposantGed : TypeDeposant(deposant), ["CFECAJV_ID_DEPOSANT"] = deposant?.IdMandataire,
        }, ct);
    }
}
