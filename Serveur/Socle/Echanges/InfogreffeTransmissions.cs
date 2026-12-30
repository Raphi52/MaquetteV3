using System.Data;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES DOSSIERS TRANSMIS A INFOGREFFE ET SES RETOURS (lot 16 du plan-9ec7f16d, 23/12/2026).
//
// RIG v2 (Edi\DLL\EdiMetier\EdiGEIDEDeCIx, EdiGEIDEDeCIxRCS, EdiGEIDEDeCIxJudVI, EdiGEIDEDeCIxJudDE, EdiJudiciaire) signale a Infogreffe chaque piece
// numerisee du greffe : l'index part, l'image est lue ensuite par Infogreffe.
//   1. EXTRAIRE : un acte ou un bilan depose (DEMAT_GEIDE_RCS), une piece d'une affaire (DEMAT_GEIDE_JUDVI), une decision redigee (DEMAT_GEIDE_JUDDE) devient un
//      flux « demandeCentralisation » ;
//   2. CONSTRUIRE : les flux d'un greffe, par paquets, dans un fichier GEID_DEMANDE_CENTRALISATION_INDEX au nom Extelia ;
//   3. RECEVOIR : l'accuse de reception (FW_ARFIC), le compte rendu du fichier (FW_CTFIC), puis la reponse piece par piece (GEID_REPONSE_CENTRALISATION) ;
//   4. ACCUSER : chaque fichier recu d'Infogreffe est accuse par un FW_ARFIC.
// Les accuses et comptes rendus des commandes web (CMD_WEB) et des Kbis (KBISXML) sont du meme format : ils entrent ici aussi.
//
// CE QUE LA V3 FAIT DE PLUS : un fichier de retour deja recu ne change rien ; deux passages ne creent pas deux flux d'une meme piece.
// CE QU'ELLE NE FAIT PAS : envoyer. Le fichier est depose dans le dossier de sortie, le transport n'est pas branche.
// Volumes depuis 09/2024 (EDI_GREFFE_2025, 40 greffes) et comparaison : docs\reconstruction\couverture-v2\traitements.md ; banc : tests\EchangesCheck\Infogreffe.cs.
// ============================================================

/// <summary>Un type de fichier echange avec Infogreffe : ses codes Extelia, lus dans EDI_SORTANT, EXTELIA_FICHIER_TYPE et EXTELIA_PLATEFORME_TYPE de EDI_GREFFE_2025
/// le 23/12/2026 (les memes pour tous les greffes ; aucun secret).</summary>
public sealed record TypeFichierInfogreffe(string CodeEdi, string TypeFichier, string Plateforme, string CodeNumTransmission, string Destinataire);

public sealed record BilanExtractionInfogreffe(string CodeEdi, int AExtraire, int Extraits, IReadOnlyList<string> Erreurs);

public sealed record FichierInfogreffeConstruit(int Id, string Nom, int Flux, string Chemin, string? Erreur);

/// <summary>Un retour recu : le fichier inscrit, ce qu'il etait, s'il l'etait deja, s'il est refuse, et ce qui est a dire a l'agent.</summary>
public sealed record BilanRetourInfogreffe(string Fichier, string? CodeEdi, int? IdFichier, int Flux, bool DejaRecu, bool EstRefuse, IReadOnlyList<string> Erreurs);

public static partial class TransmissionsInfogreffe
{
    public const string CodeRcs = "DEMAT_GEIDE_RCS", CodeJudiciaire = "DEMAT_GEIDE_JUDVI", CodeDecision = "DEMAT_GEIDE_JUDDE", CodeKbis = "KBISXML", CodeNonInscrits = "KBIS_XML_NI";

    /// <summary>EDISOR_CFT_IDF : le meme partenaire de transfert pour tous ces fichiers.</summary>
    public const string IdfCft = "PINTGREF";

    private const string DestinataireGeide = "00200001", DestinataireKbis = "00210001", DestinataireCommandes = "00190001";

    public static readonly IReadOnlyDictionary<string, TypeFichierInfogreffe> Envois = new[]
    {
        new TypeFichierInfogreffe(CodeRcs, "DECIX", "GEID", "DECIXGEID", DestinataireGeide),
        new TypeFichierInfogreffe(CodeJudiciaire, "DECIX", "GEID", "DECIXGEID", DestinataireGeide),
        new TypeFichierInfogreffe(CodeDecision, "DECIX", "GEID", "DECIXGEID", DestinataireGeide),
        new TypeFichierInfogreffe(CodeKbis, "DECDG", "CDGF", "DECDGCDGF", DestinataireKbis),
        new TypeFichierInfogreffe(CodeNonInscrits, "DECDG", "CDGF", "DECDGCDGF", DestinataireKbis),
        new TypeFichierInfogreffe(CodeComptesClients, "DECDG", "CDGF", "DECDGCDGF", DestinataireKbis),
    }.ToDictionary(e => e.CodeEdi, StringComparer.Ordinal);

    /// <summary>Les accuses que le greffe renvoie : l'EDI du fichier recu, puis l'accuse (EDI_ENTRANT.EDIENT_CODE_EDI_SORTANT_AR).</summary>
    public static readonly IReadOnlyDictionary<string, TypeFichierInfogreffe> Accuses = new Dictionary<string, TypeFichierInfogreffe>(StringComparer.Ordinal)
    {
        [CommandesInfogreffe.CodeEdi] = new("CMD_WEB_AR", "ARFIC", "COWE", "ARFICCOWE", DestinataireCommandes),
        ["DEMAT_GEIDE_RC"] = new("DEMAT_GEIDE_AR", "ARFIC", "GEID", "ARFICGEID", DestinataireGeide),
        ["KBISXML_CI"] = new("KBISXML_CI_AR", "ARFIC", "CDGF", "ARFICCDGF", DestinataireKbis),
    };

    /// <summary>L'EDI d'un fichier recu, selon son type et sa plateforme (EDI_ENTRANT).</summary>
    private static readonly IReadOnlyDictionary<(string Type, string Plateforme), string> Retours = new Dictionary<(string, string), string>
    {
        [("ARFIC", "GEID")] = "DEMAT_GEIDE_AR", [("CTFIC", "GEID")] = "DEMAT_GEIDE_CT", [("RECEN", "GEID")] = "DEMAT_GEIDE_RC",
        [("ARFIC", "COWE")] = "CMD_WEB_AR", [("CTFIC", "COWE")] = "CMD_WEB_CT",
        [("ARFIC", "CDGF")] = "KBISXML_AR", [("CTFIC", "CDGF")] = "KBISXML_CT", [("RECDG", "CDGF")] = "KBISXML_CI",
    };

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    // ================================================================================================= 1. EXTRAIRE

    /// <summary>MAX_PAQUET_FLUX_SORTANTS (GEIDEDeCIxRCSEdiSortant.cs) ; NombreMaxFluxParFichier des deux judiciaires.</summary>
    public static int Paquet(string codeEdi) => codeEdi is CodeJudiciaire or CodeDecision ? 1500 : 998;

    /// <summary>
    /// GEIDEDeCIxRCSEdiSortant._ListeActeDeposeAExtraire : les actes « a envoyer » dont l'image existe, d'un depot non remplace. Un depot de comptes
    /// confidentiels attend que toutes ses pieces soient pretes (bilan et declaration ; plus le compte de resultat s'il est confidentiel).
    /// L'attente de replication des bases d'outre-mer (VidiGED) n'a pas d'objet : les images sont dans la base du greffe.
    /// </summary>
    private const string ActesAEnvoyer = """
        SELECT a.Id FROM rcs.ActeDepose AS a
        JOIN rcs.Depot AS d ON d.Id = a.IdDepot
        JOIN rcs.CategorieDepot AS c ON c.Code = d.CategorieDepot
        WHERE a.EtatInfogreffe = '1' AND a.GuidDocument IS NOT NULL AND a.EstImageATransferer = 1 AND d.NumeroDepotRemplace IS NULL
          AND (c.EstComptesAnnuels <> 1
               OR ((d.EstConfidentiel <> 1
                    OR (SELECT COUNT(*) FROM rcs.ActeDepose AS t WHERE t.IdDepot = d.Id AND t.TypeActe IN ('BILA', 'CONFI') AND t.EtatInfogreffe = '1'
                        AND t.GuidDocument IS NOT NULL AND t.EstImageATransferer = 1) = 2)
                   AND (d.EstResultatConfidentiel <> 1
                    OR (SELECT COUNT(*) FROM rcs.ActeDepose AS t WHERE t.IdDepot = d.Id AND t.TypeActe IN ('BILA', 'CONFI', 'RESUL') AND t.EtatInfogreffe = '1'
                        AND t.GuidDocument IS NOT NULL AND t.EstImageATransferer = 1) = 3)))
        ORDER BY a.Id
        """;

    /// <summary>GEIDEDeCIxJudVIEdiSortant._DematsGEIDAExtraire : les pieces validees dont la nature part a Infogreffe, quatre heures apres le dernier geste
    /// de l'affaire, de la procedure ou du depot ; une piece qui accompagne une decision attend la date de celle-ci.</summary>
    private const string PiecesAEnvoyer = """
        SELECT VGIDX_ID_VGIDX FROM v2.VIDIGED_INDEX
        JOIN v2.VIDIGED_PARAMETRAGE ON VGIDX_NATURE_DOC = VGPRM_CODE AND VGPRM_TYPE = 'NATURE_DOC' AND ISNULL(VGPRM_EXPERIAN_GEIDE, '') <> ''
        LEFT JOIN v2.INSTANCE ON VGIDX_ID_ENTITE = INSTN_ID_INSTN AND VGIDX_TYPE_ENTITE = 'INSTANCE'
        LEFT JOIN pcol.ProcedureCollective ON VGIDX_ID_ENTITE = pcol.ProcedureCollective.Id AND VGIDX_TYPE_ENTITE = 'PROCEDURE_COLLECTIVE'
        LEFT JOIN v2.DEMAT_GEIDE_PARAMETRAGE ON GEIDE_VALEUR = VGPRM_EXPERIAN_GEIDE
        LEFT JOIN pcol.Evenement ON pcol.Evenement.Id = VGIDX_ID_EVNPR
        LEFT JOIN v2.DEPOT_PC ON DPTPC_ID_EVNPR = pcol.Evenement.Id
        LEFT JOIN v2.DECISION_JUDICIAIRE ON DCJDC_ID_DCJDC = VGIDX_ID_DCJDC
        WHERE VGIDX_ETAT IN ('V', 'VR') AND ISNULL(VGIDX_ETAT_DEMAT_GEID, 1) = 1
          AND ((INSTN_TOP_EXPERIAN = 1 AND INSTN_DATE_EXPERIAN <= DATEADD(hour, -4, @le) AND ((GEIDE_EST_DEPOT = 1 AND DPTPC_ID_DPTPC IS NULL) OR GEIDE_EST_DEPOT = 0))
               OR (pcol.ProcedureCollective.EstEnvoyeeExperian = 1 AND pcol.ProcedureCollective.EnvoyeeExperianLe <= DATEADD(hour, -4, @le) AND ((GEIDE_EST_DEPOT = 1 AND DPTPC_ID_DPTPC IS NULL) OR GEIDE_EST_DEPOT = 0))
               OR (DPTPC_TOP_EXPERIAN = 1 AND DPTPC_DATE_EXPERIAN <= DATEADD(hour, -4, @le) AND GEIDE_EST_DEPOT = 1 AND DPTPC_ID_DPTPC IS NOT NULL))
          AND (GEIDE_DONNEES_DECISION = 0 OR (GEIDE_DONNEES_DECISION = 1 AND VGIDX_ID_DCJDC IS NOT NULL
               AND ISNULL(ISNULL(DCJDC_DATE, DCJDC_DATE_PREVUE), '20990101') < CAST(@le AS date)))
        """;

    /// <summary>GEIDEDeCIxJudDEEdiSortant._DematsGEIDAExtraire : les decisions redigees (etat 5) d'une affaire, sans piece jointe ni document numerise qui les porte deja.</summary>
    private const string DecisionsAEnvoyer = """
        SELECT GEIDEDE_ID_GEIDEDE FROM v2.DEMAT_GEIDE_DDE_EDITION
        JOIN v2.INSTANCE ON INSTN_ID_INSTN = GEIDEDE_ID_ENTITE
        JOIN v2.DOCUMENT_DOSSIER ON GEIDEDE_ID_DCJDC = DCMDS_VALEUR_ID_METIER
        JOIN v2.DECISION_JUDICIAIRE ON GEIDEDE_ID_DCJDC = DCJDC_ID_DCJDC
        LEFT JOIN v2.VIDIGED_INDEX ON GEIDEDE_ID_DCJDC = VGIDX_ID_DCJDC
        LEFT JOIN v2.VIDIGED_PARAMETRAGE ON VGIDX_NATURE_DOC = VGPRM_CODE AND VGPRM_TYPE = 'NATURE_DOC' AND ISNULL(VGPRM_EXPERIAN_GEIDE, '') <> ''
        WHERE ISNULL(GEIDEDE_ETAT_DEMAT_GEID, 1) = 1 AND INSTN_DATE_EXPERIAN <= DATEADD(hour, -4, @le) AND INSTN_TOP_EXPERIAN = 1 AND DCMDS_PIECES_JOINTES = 0
          AND NOT EXISTS (SELECT 1 FROM v2.VIDIGED_DJ WHERE VGDDJ_ID_DCJDC = GEIDEDE_ID_DCJDC) AND DCJDC_ETAT_REDACTION = 5 AND VGPRM_EXPERIAN_GEIDE IS NULL
        """;

    /// <summary>Ce qui reste a extraire pour un EDI : les lignes du greffe a l'etat « a envoyer », chacune une fois.</summary>
    public static async Task<IReadOnlyList<int>> AExtraireAsync(SqlConnection baseGreffe, string codeEdi, DateTime maintenant, CancellationToken ct, SqlConnection? commune = null, string greffe = "")
    {
        await using var cmd = new SqlCommand(codeEdi switch
        {
            CodeRcs => ActesAEnvoyer, CodeJudiciaire => PiecesAEnvoyer, CodeDecision => DecisionsAEnvoyer, CodeKbis => KbisAEnvoyer, CodeNonInscrits => NonInscritsAEnvoyer, CodeComptesClients => ComptesAEnvoyer,
            _ => throw new ArgumentOutOfRangeException(nameof(codeEdi), codeEdi, "Cet échange n'extrait rien."),
        }, baseGreffe) { CommandTimeout = 300 };
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = maintenant });
        var ecartes = codeEdi == CodeNonInscrits && commune is not null ? await NonInscritsDuJourAsync(commune, greffe, maintenant, ct) : [];
        // Une affaire a plusieurs depots ou documents rend la meme piece plusieurs fois : RIG v2 la reprenait alors en boucle sur le meme flux.
        var ids = new List<int>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) if (r.GetInt32(0) is var id && !ids.Contains(id) && !ecartes.Contains(id)) ids.Add(id);
        return ids;
    }

    /// <summary>Ce qu'une ligne du greffe devient : son index (le numero du flux y est pose ensuite), sa reference, et pourquoi elle ne part pas.</summary>
    private sealed record IndexCompose(XElement? Index, string? Reference, string? Erreur, bool Annule = false, bool SansFlux = false);

    /// <summary>Le noeud ou RIG v2 ecrit le numero du flux.</summary>
    private const string NoeudNumero = "identifiantCentralisation";

    /// <summary>
    /// ExtraireRig(greffe) : chaque ligne a envoyer devient son flux, dans une transaction de chaque base. Une ligne en echec garde son motif (flux en erreur, etat
    /// « 8 » cote greffe) et n'arrete pas les autres ; une panne ne marque rien, la ligne est reprise au passage suivant.
    /// </summary>
    public static async Task<BilanExtractionInfogreffe> ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, GreffeInfogreffe codes, string codeEdi,
                                                                      string schemas, Func<DateTime> horloge, CancellationToken ct, ReglagesKbis? kbis = null)
    {
        var ids = await AExtraireAsync(baseGreffe, codeEdi, horloge(), ct, commune, greffe);
        var (extraits, erreurs) = (0, new List<string>());
        var listes = codeEdi == CodeNonInscrits && ids.Count > 0 ? await ListesKbis.LireAsync(baseGreffe, ct) : null;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (await (EstUnKbis(codeEdi) ? ExtraireKbisAsync(baseGreffe, commune, greffe, codeEdi, id, kbis ?? new ReglagesKbis(), listes, horloge(), ct)
                        : codeEdi == CodeComptesClients ? ExtraireCompteAsync(baseGreffe, commune, greffe, id, schemas, horloge(), ct) : ExtraireUneAsync(baseGreffe, commune, greffe, codes, codeEdi, id, schemas, horloge(), ct)) is { } erreur) erreurs.Add($"{codeEdi} {id.ToString(C)} : {erreur}");
                else extraits++;
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException or FormatException or ArgumentException)
            {
                erreurs.Add($"{codeEdi} {id.ToString(C)} : {e.Message}");
            }
        }
        return new BilanExtractionInfogreffe(codeEdi, ids.Count, extraits, erreurs);
    }

    private static async Task<string?> ExtraireUneAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, GreffeInfogreffe codes, string codeEdi, int id, string schemas,
                                                        DateTime le, CancellationToken ct)
    {
        var compose = codeEdi switch
        {
            CodeRcs => await IndexActeAsync(baseGreffe, greffe, codes, id, le, ct),
            CodeJudiciaire => await IndexPieceAsync(baseGreffe, greffe, codes, id, le, ct),
            _ => await IndexDecisionAsync(baseGreffe, greffe, codes, id, le, ct),
        };
        // « Donnee decision » sans historique de centralisation : RIG v2 retire l'affaire de l'envoi et n'ecrit aucun flux (GEIDEDeCIxJudDEEdiSortant.ExtraireRig).
        if (compose.SansFlux)
        {
            await ExecuterAsync(baseGreffe, null, "UPDATE i SET INSTN_TOP_EXPERIAN = 0 FROM v2.INSTANCE AS i JOIN v2.DEMAT_GEIDE_DDE_EDITION AS d ON d.GEIDEDE_ID_ENTITE = i.INSTN_ID_INSTN WHERE d.GEIDEDE_ID_GEIDEDE = @id;", ct, ("@id", id));
            return compose.Erreur;
        }
        var erreur = compose.Erreur;
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using var txGreffe = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        var flux = await FluxSortants.EcrireAsync(commune, tx, codeEdi, greffe, id, EtatsFluxSortant.Extrait, null, "XML", FluxEntrants.Couper(compose.Reference, FluxEntrants.LongueurReference), null, le, ct);
        byte[]? octets = null;
        if (compose.Index is not null)
        {
            compose.Index.Descendants(NoeudNumero).Single().Value = flux.ToString(C);
            octets = Octets(compose.Index);
            // Les pieces judiciaires sont validees une a une (doc.ValiderXML) ; les actes ne le sont que dans leur fichier.
            if (erreur is null && codeEdi != CodeRcs && Valider(Enveloppe(Envois[codeEdi], codes, le, [compose.Index]), schemas, SchemaIndex(codeEdi)) is { } invalide)
                erreur = "Erreur de parsing du xml : " + invalide;
        }
        await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Flux = @x, Etat = @etat, Erreur = @err WHERE Id = @id;", ct, ("@x", octets), ("@id", flux), ("@err", erreur),
            ("@etat", erreur is null ? EtatsFluxSortant.Extrait : compose.Annule ? EtatFluxAnnule : EtatsFluxSortant.ErreurExtraction));
        // Un nouvel envoi remplace les essais refuses : ils quittent la liste des erreurs a traiter.
        if (codeEdi != CodeRcs)
            await ExecuterAsync(commune, tx, "UPDATE edi.FluxSortant SET Etat = @annule WHERE CodeEdi = @edi AND CodeGreffe = @g AND RigId = @rig AND Etat IN (6, 7) AND IdFichier IS NOT NULL;", ct,
                ("@annule", EtatFluxAnnule), ("@edi", codeEdi), ("@g", greffe), ("@rig", id));
        var etat = erreur is null ? EtatsGeide.Envoye : EtatsGeide.ErreurEnvoi;
        await ExecuterAsync(baseGreffe, txGreffe, codeEdi switch
        {
            CodeRcs => "UPDATE rcs.ActeDepose SET EtatInfogreffe = @e, EnvoyeInfogreffeLe = @le WHERE Id = @id;",
            // Une piece sans decision ou sans depot est retentee pendant quinze jours : l'agent peut encore la rattacher.
            CodeJudiciaire => """
                UPDATE v2.VIDIGED_INDEX SET VGIDX_ETAT_DEMAT_GEID = CASE WHEN @annule = 1 AND DATEADD(day, 15, VGIDX_DATE_RECEPTION) >= @le THEN '1' ELSE @e END,
                    VGIDX_ERREUR_ENVOI_IMPOSSIBLE = ISNULL(@motif, VGIDX_ERREUR_ENVOI_IMPOSSIBLE), VGIDX_MOTIF_REJET_DEMAT_CT = NULL, VGIDX_DATE_RECEPTION_DEMAT_CT = NULL,
                    VGIDX_ETAT_DEMAT_GEID_RECEN = NULL, VGIDX_MOTIF_REJET_DEMAT_RECEN = NULL, VGIDX_DATE_RECEPTION_DEMAT_RECEN = NULL WHERE VGIDX_ID_VGIDX = @id;
                """,
            _ => "UPDATE v2.DEMAT_GEIDE_DDE_EDITION SET GEIDEDE_ETAT_DEMAT_GEID = @e WHERE GEIDEDE_ID_GEIDEDE = @id;",
        }, ct, ("@e", etat), ("@le", le), ("@id", id), ("@annule", compose.Annule), ("@motif", erreur));
        await tx.CommitAsync(ct);
        await txGreffe.CommitAsync(ct);
        return erreur;
    }

    /// <summary>FluxSortantEtat.Annule (EdiTools\FluxSortant.cs).</summary>
    private const int EtatFluxAnnule = 0;

    /// <summary>eEtatDematGed (RigMetier\TableRef\ETAT_TRAITMENT.cs) et DematGEIDEEtat (RigMetier\JUDICIAIRE\VidigedIndex.cs) : les memes numeros.</summary>
    private static class EtatsGeide
    {
        public const string AEnvoyer = "1", Envoye = "3", Valide = "4", Recu = "5", ErreurEnvoi = "8", Rejete = "9", ValideCompteRendu = "10", RejeteCompteRendu = "11";
    }

    // ------------------------------------------------------------------------------------------------ l'index, commun aux trois

    private static XElement Index(string greffe, GreffeInfogreffe codes, DateTime le, XElement identifiant, IEnumerable<XElement> standard, params XElement[] suite)
        => new("demandeCentralisation",
            new XElement("referenceCentralisation", new XElement("emetteurCentralisation", codes.CodeClient + codes.CodeAbonne), new XElement(NoeudNumero, "0")),
            new XElement("dateHeureDemande", le.ToString("s", C)), new XElement("codeGreffeEdiDepositaire", "G" + codes.CodeGreffeExtelia),
            new XElement("identifiantDocumentGeide", identifiant), new XElement("infoCentralisation", new XElement("centralisationStandard", standard)), suite);

    /// <summary>GEIDEDeCIxRCSXmlSortant et son objInfosBase : l'index d'un acte ou d'un bilan depose.</summary>
    private static async Task<IndexCompose> IndexActeAsync(SqlConnection cn, string greffe, GreffeInfogreffe codes, int id, DateTime le, CancellationToken ct)
    {
        var l = await LigneAsync(cn, """
            SELECT TOP (1) a.Ordre, a.TypeActe, p.Libelle, p.CodeInfogreffe, a.GuidDocument, a.NombrePages, a.EmpreinteMd5, a.NumeroInfogreffe, d.NumeroDepot, d.DateDepot,
                   c.EstComptesAnnuels, d.EstConfidentiel, d.EstResultatConfidentiel, d.EstPresentationSimplifiee, e.DateCloture, r.Id AS IdAction, s.NumeroGestion, n.Numero AS NonInscrit
            FROM rcs.ActeDepose AS a JOIN rcs.Depot AS d ON d.Id = a.IdDepot
            LEFT JOIN rcs.CategorieDepot AS c ON c.Code = d.CategorieDepot LEFT JOIN rcs.TypeActe AS p ON p.Code = a.TypeActe LEFT JOIN rcs.Exercice AS e ON e.Id = d.IdExercice
            LEFT JOIN rcs.Action AS r ON r.IdDepot = d.Id LEFT JOIN rcs.Dossier AS s ON s.Id = r.IdDossier LEFT JOIN rcs.NonInscrit AS n ON n.IdDossier = r.IdNonInscrit
            WHERE a.Id = @id ORDER BY r.Id
            """, id, ct) ?? throw new InvalidOperationException("l'acte déposé est introuvable");
        var (numero, piece, libelle, le2) = (l.Texte("NumeroDepot"), l.Texte("TypeActe"), l.Texte("Libelle"), l.Date("DateDepot") ?? throw new InvalidOperationException("le dépôt n'a pas de date"));
        var bilan = l.Oui("EstComptesAnnuels");
        var nonInscrit = l.Texte("NonInscrit");
        var reference = $"{(bilan ? "BILAN" : "ACTE")} ({piece}{(nonInscrit.Length > 0 ? "-NI" : "")}) | {numero} du {le2.ToString(bilan ? "dd-MM-yyyy" : "d/M/yyyy", C)} | {l.Guid("GuidDocument")} | {libelle} ({l.Texte("CodeInfogreffe")}) | CAB : {id.ToString(C)}";
        if (l.Vide("IdAction") || (nonInscrit.Length == 0 && l.Vide("NumeroGestion")))
            return new IndexCompose(null, reference, $"Greffe {greffe} - Aucune action du registre trouvée pour le dépôt {numero} de l'acte déposé {id.ToString(C)}");
        if (numero.Length < 12) return new IndexCompose(null, reference, $"Le numéro de dépôt {numero} ne se lit pas");
        var gestion = nonInscrit.Length > 0 ? nonInscrit.Replace("NI", "F", StringComparison.Ordinal) : l.Texte("NumeroGestion");
        var chrono = numero.Substring(6, 6);
        XElement identifiant;
        string commentaire;
        if (bilan)
        {
            var cloture = l.Date("DateCloture");
            var (confidentiel, resultat, simplifie) = (l.Oui("EstConfidentiel"), l.Oui("EstResultatConfidentiel"), l.Oui("EstPresentationSimplifiee"));
            var composante = confidentiel && piece == "CONFI" ? "DECL_CONF"
                : resultat ? piece switch { "RESUL" => "COMPTE_RES", "CONFI" => "DECL_CF_CR", _ => "COMPLET" }
                : simplifie ? piece switch { "BILAS" => "COMPLET", "SIMPL" => "DECL_SIMPL", _ => "COMPLET_CF" } : "COMPLET";
            identifiant = new XElement("identifiantBilan", new XElement("codeGreffe", greffe), new XElement("numeroGestion", gestion),
                new XElement("millesime", (cloture?.Year ?? 0).ToString(C)), new XElement("numeroDepot", chrono), new XElement("codeComposante", composante),
                confidentiel ? new XElement("confidentialite", "1") : resultat ? new XElement("confidentialiteCompteResultat", "1") : simplifie ? new XElement("publicationSimplifiee", "1") : null);
            commentaire = $"BILAN : {numero} du {le2.ToString("dd-MM-yyyy", C)} - {libelle}{(cloture is { } fin ? " Clôt le " + fin.ToString("dd-MM-yyyy", C) : "")} CAB : {id.ToString(C)}";
        }
        else
        {
            var ordre = l.Texte("Ordre");
            identifiant = new XElement("identifiantActe", new XElement("codeGreffe", greffe), new XElement("numeroGestion", gestion), new XElement("millesime", le2.Year.ToString(C)),
                new XElement("numeroDepot", chrono), new XElement("chronoActe", l.Entier("NumeroInfogreffe") is > 0 and int n ? n.ToString(C) : ordre));
            commentaire = $"ACTE : {numero} du {le2.ToString("d/M/yyyy", C)} - {libelle} (n° d'ordre {ordre}) CAB : {id.ToString(C)}";
        }
        var empreinte = l.Texte("EmpreinteMd5");
        return new IndexCompose(Index(greffe, codes, le, identifiant,
            [
                new XElement("identifiantGeideLocale", $"id={l.Guid("GuidDocument")}&codegreffe={greffe}&type={(bilan ? "B" : "A")}"),
                new XElement("nbPages", Math.Min(l.Entier("NombrePages") ?? 0, 999).ToString(C)),   // type_numeriquePositif3 du schema
                .. empreinte.Length > 0 ? new[] { new XElement("empreinteMD5", empreinte) } : [],
            ],
            new XElement("infoComplementaires", new XElement(bilan ? "infoBilan" : "infoActe", "")), new XElement("commentaire", commentaire)), reference, null);
    }

    /// <summary>Ce que GEIDEDeCIxJudXmlSortant lit d'une piece ou d'une decision (objInfosBase).</summary>
    private sealed record PieceJudiciaire(int Id, DateTime Date, string TypeEntite, int IdEntite, string Nature, string Guid, int Pages, string Type, string CopieConforme, int IdEvenement, int IdDecision,
                                          int IdDeposant, string TypeDeposant);

    /// <summary>GEIDEDeCIxJudVIEdiSortant.ExtraireRig : une piece numerisee d'une affaire ou d'une procedure.</summary>
    private static async Task<IndexCompose> IndexPieceAsync(SqlConnection cn, string greffe, GreffeInfogreffe codes, int id, DateTime le, CancellationToken ct)
    {
        var l = await LigneAsync(cn, """
            SELECT x.*, p.VGPRM_EXPERIAN_GEIDE, p.VGPRM_COPIE_CONFORME_CENTRALISATION FROM v2.VIDIGED_INDEX AS x
            LEFT JOIN v2.VIDIGED_PARAMETRAGE AS p ON p.VGPRM_TYPE = 'NATURE_DOC' AND p.VGPRM_CODE = x.VGIDX_NATURE_DOC WHERE x.VGIDX_ID_VGIDX = @id
            """, id, ct) ?? throw new InvalidOperationException("la pièce est introuvable");
        var (libelle, recue, entite, type) = (l.Texte("VGIDX_LIBELLE"), l.Date("VGIDX_DATE_RECEPTION") ?? default, l.Entier("VGIDX_ID_ENTITE") ?? 0, l.Texte("VGIDX_TYPE_ENTITE"));
        // RIG v2 ouvre l'image pour la compter ; ici elle l'est a son arrivee, un nombre absent dit une image illisible.
        if ((l.Entier("VGIDX_NB_PAGES") ?? 0) <= 0) return new IndexCompose(null, libelle, "Fichier non convertible en pdf : son nombre de pages est inconnu");
        var decision = l.Entier("VGIDX_ID_DCJDC") ?? 0;
        if (l.Vide("VGIDX_ID_DCJDC") && string.Equals(type, "INSTANCE", StringComparison.OrdinalIgnoreCase))
        {
            // La seule decision de l'affaire rendue avant l'arrivee de la piece est la sienne.
            var rendues = await EntiersAsync(cn, """
                SELECT DCJDC_ID_DCJDC FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @id AND DCJDC_TYPE_DECISION IS NOT NULL AND ISNULL(DCJDC_DATE, DCJDC_DATE_PREVUE) <= @le
                """, ct, ("@id", entite), ("@le", recue));
            if (rendues.Count == 1) decision = rendues[0];
        }
        return await IndexJudiciaireAsync(cn, greffe, codes, le, libelle, new PieceJudiciaire(id, recue, type, entite, l.Texte("VGPRM_EXPERIAN_GEIDE"), l.Guid("VGIDX_GUID_DOCUMENT"),
            l.Entier("VGIDX_NB_PAGES")!.Value, "P", l.Texte("VGPRM_COPIE_CONFORME_CENTRALISATION"), l.Entier("VGIDX_ID_EVNPR") ?? 0, decision, l.Entier("VGIDX_ID_DEPOSANT") ?? 0, l.Texte("VGIDX_TYPE_DEPOSANT")), ct);
    }

    /// <summary>GEIDEDeCIxJudDEEdiSortant.ExtraireRig : une decision redigee dans RIG.</summary>
    private static async Task<IndexCompose> IndexDecisionAsync(SqlConnection cn, string greffe, GreffeInfogreffe codes, int id, DateTime le, CancellationToken ct)
    {
        var l = await LigneAsync(cn, """
            SELECT d.*, i.INSTN_NUM_ROLE, j.DCJDC_TYPE_DECISION, j.DCJDC_DATE, g.GEIDE_DONNEES_DECISION, h.EXPHC_ID_EXPHC FROM v2.DEMAT_GEIDE_DDE_EDITION AS d
            LEFT JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = d.GEIDEDE_ID_ENTITE LEFT JOIN v2.DECISION_JUDICIAIRE AS j ON j.DCJDC_ID_DCJDC = d.GEIDEDE_ID_DCJDC
            LEFT JOIN v2.DEMAT_GEIDE_PARAMETRAGE AS g ON g.GEIDE_VALEUR = d.GEIDEDE_NATURE_DOC
            LEFT JOIN v2.EXPERIAN_HISTO_CENTRALISATION AS h ON h.EXPHC_INSTN_ID_INSTN = d.GEIDEDE_ID_ENTITE AND h.EXPHC_DCJDC_ID_DCJDC = d.GEIDEDE_ID_DCJDC
            WHERE d.GEIDEDE_ID_GEIDEDE = @id
            """, id, ct) ?? throw new InvalidOperationException("la décision à transmettre est introuvable");
        var nature = l.Texte("GEIDEDE_NATURE_DOC");
        if (l.Vide("GEIDE_DONNEES_DECISION")) throw new InvalidOperationException($"aucun paramétrage DEMAT_GEIDE_PARAMETRAGE pour la nature de document {nature}");
        if (l.Oui("GEIDE_DONNEES_DECISION") && l.Vide("EXPHC_ID_EXPHC")) return new IndexCompose(null, null, null, SansFlux: true);
        var reference = $"{nature} - {l.Texte("INSTN_NUM_ROLE")} - DJ {l.Texte("GEIDEDE_ID_DCJDC")} - {l.Texte("DCJDC_TYPE_DECISION")} - {(l.Date("DCJDC_DATE") is { } d ? d.ToString("dd/MM/yyyy HH:mm:ss", C) : "DATE=null")}";
        return await IndexJudiciaireAsync(cn, greffe, codes, le, reference, new PieceJudiciaire(0, l.Date("GEIDEDE_DATE_RECEPTION") ?? default, "INSTANCE", l.Entier("GEIDEDE_ID_ENTITE") ?? 0, nature,
            l.Guid("GEIDEDE_GUID_DOCUMENT"), l.Entier("GEIDEDE_NB_PAGES") ?? 0, "J", "", 0, l.Entier("GEIDEDE_ID_DCJDC") ?? 0, 0, ""), ct);
    }

    /// <summary>GEIDEDeCIxJudXmlSortant.CreateIdentifiantDocumentJudiciaire et CreateCentralisationStandard.</summary>
    private static async Task<IndexCompose> IndexJudiciaireAsync(SqlConnection cn, string greffe, GreffeInfogreffe codes, DateTime le, string reference, PieceJudiciaire p, CancellationToken ct)
    {
        if (await LigneAsync(cn, "SELECT TOP (1) * FROM v2.DEMAT_GEIDE_PARAMETRAGE WHERE GEIDE_VALEUR = @t", 0, ct, ("@t", p.Nature)) is not { } nature)
            return new IndexCompose(null, reference, $"Un paramétrage est manquant dans la table DEMAT_GEIDE_PARAMETRAGE pour la nature de document : {p.Nature}");
        var decision = nature.Oui("GEIDE_DONNEES_DECISION");
        var numero = decision && p.IdDecision > 0 ? $"{greffe}DJ{p.IdDecision.ToString(C)}" : p.IdEvenement > 0 ? $"{greffe}EV{p.IdEvenement.ToString(C)}" : $"{greffe}ID{p.Id.ToString(C)}";
        var affaire = p.TypeEntite.ToUpperInvariant() switch
        {
            "INSTANCE" => await TexteAsync(cn, "SELECT INSTN_NUM_ROLE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id", p.IdEntite, ct),
            "PROCEDURE_COLLECTIVE" => await TexteAsync(cn, "SELECT NumeroProcedure AS PRCLL_NUM_PC FROM pcol.ProcedureCollective WHERE Id = @id", p.IdEntite, ct),
            _ => "",
        };
        var (depot, sansDepot) = (nature.Oui("GEIDE_EST_DEPOT") && p.IdEvenement > 0, false);
        if (depot)
        {
            if (await TexteAsync(cn, "SELECT TOP (1) DPTPC_NUM_DEPOT FROM v2.DEPOT_PC WHERE DPTPC_ID_EVNPR = @id ORDER BY DPTPC_ID_DPTPC", p.IdEvenement, ct, absent: null) is { } n) affaire = n;
            else (depot, sansDepot) = (false, true);
        }
        XElement? donnees = null;
        if (depot) donnees = new XElement("donneesDecision", new XElement("numeroHistorique", "1"));
        else if (decision)
        {
            var historique = await EntiersAsync(cn, "SELECT TOP (1) EXPHC_NUM_HISTO FROM v2.EXPERIAN_HISTO_CENTRALISATION WHERE EXPHC_INSTN_ID_INSTN = @id AND EXPHC_DCJDC_ID_DCJDC = @dj", ct,
                ("@id", p.IdEntite), ("@dj", p.IdDecision));
            if (historique.Count > 0) donnees = new XElement("donneesDecision", new XElement("numeroHistorique", historique[0].ToString(C)));
        }
        else if (p.TypeDeposant == "MANDATAIRE") donnees = await RepresentantAsync(cn, p, ct);
        // IsSignatureElectronique : la premiere ligne de signature de la decision est signee par le greffier ; seulement pour une piece numerisee.
        var signee = p is { Type: "P", IdDecision: > 0 }
            && await TexteAsync(cn, "SELECT TOP (1) OODDS_ETAT FROM v2.OODRIVE_DOCUMENT_SIGNE WHERE OODDS_ID_DCJDC = @id ORDER BY OODDS_ID_OODDS", p.IdDecision, ct) == "SIGNE_GREFFIER";
        var index = Index(greffe, codes, le, new XElement("identifiantDocumentJudiciaire", new XElement("codeGreffe", greffe), new XElement("numeroAffaire", affaire), new XElement("natureDocument", p.Nature),
                new XElement("descriptionDocument", nature.Texte("GEIDE_LIBELLE")), new XElement("dateDocument", p.Date.ToString("yyyy-MM-dd", C)), new XElement("numeroDocumentGeide", numero),
                donnees is null ? null : new XElement("donneesComplementaires", donnees)),
            [
                new XElement("identifiantGeideLocale", $"id={p.Guid}&codegreffe={greffe}&type={p.Type}&CC={(signee ? "" : p.CopieConforme)}"), new XElement("nbPages", p.Pages.ToString(C)),
                new XElement("signatureElectronique", signee ? "O" : "N"), new XElement("pdfText", signee ? "O" : "N"),
            ]);
        // Deux envois que le centre refuserait a coup sur : RIG v2 les annule, seulement pour les pieces numerisees.
        return p.Type != "P" ? new IndexCompose(index, reference, null)
            : decision && p.IdDecision <= 0 ? new IndexCompose(index, reference, "Envoi impossible doc type DJ non lié à une DJ", Annule: true)
            : sansDepot ? new IndexCompose(index, reference, "Envoi impossible doc type dépot sans dépot", Annule: true)
            : new IndexCompose(index, reference, null);
    }

    /// <summary>CreateDonneesRepresentant : l'avocat qui depose, et la partie qu'il represente.</summary>
    private static async Task<XElement?> RepresentantAsync(SqlConnection cn, PieceJudiciaire p, CancellationToken ct)
    {
        var l = await LigneAsync(cn, """
            SELECT TOP (1) ISNULL(m.MNDTR_NUMERO_CNBF, m.MNDTR_NUMERO_CNBF_STRUCTURE) AS Cnbf, t.PRT_QUALIF_PARTIE, t.PRT_SIREN, t.PRT_CIVILITE, t.PRT_DESIGNATION
            FROM v2.PARTIE AS t JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = t.PRT_ID_INSTN JOIN v2.MANDATAIRE AS m ON m.MNDTR_ID_MNDTR = @id AND m.MNDTR_ID_MNDTR IN (t.PRT_ID_MNDTR_POS, t.PRT_ID_MNDTR_PLAI)
            WHERE i.INSTN_ID_INSTN = @instance ORDER BY t.PRT_QUALIF_PARTIE, t.PRT_ID_PRT
            """, p.IdDeposant, ct, ("@instance", p.IdEntite));
        if (l is null || l.Texte("Cnbf").Length == 0) return null;
        var (civilite, designation) = (l.Texte("PRT_CIVILITE"), l.Texte("PRT_DESIGNATION"));
        return new XElement("donneesRepresentant", new XElement("cnbfAvocat", l.Texte("Cnbf")), new XElement("typePartie", l.Texte("PRT_QUALIF_PARTIE").StartsWith('D') ? "DEM" : "DEF"),
            l.Texte("PRT_SIREN") is { Length: > 0 } siren ? new XElement("sirenPartie", siren)
                : new XElement("denoOuNomPrenomPartie", FluxEntrants.Couper(civilite == "PM" ? designation : $"{civilite} {designation}", 100)));
    }

    // ================================================================================================= 2. CONSTRUIRE

    /// <summary>
    /// ConstruireFichier(greffe) : les flux extraits du greffe, par paquets, dans un fichier au nom Extelia, valide par le schema d'Infogreffe et depose dans
    /// <paramref name="dossierSortie"/>. Un fichier que son schema refuse est garde en erreur et n'est PAS depose (RIG v2 ne l'envoie pas non plus).
    /// </summary>
    public static async Task<IReadOnlyList<FichierInfogreffeConstruit>> ConstruireAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe, GreffeInfogreffe codes,
                                                                                         string codeEdi, string schemas, string dossierSortie, Func<DateTime> horloge, CancellationToken ct)
    {
        var (type, fichiers) = (Envois[codeEdi], new List<FichierInfogreffeConstruit>());
        while (true)
        {
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var flux = (await FluxSortants.AReunirAsync(commune, tx, codeEdi, [greffe], ct)).Take(Paquet(codeEdi)).ToList();
            if (flux.Count == 0) return fichiers;
            var le = horloge();
            if (EstUnKbis(codeEdi) || codeEdi == CodeComptesClients)
            {
                fichiers.Add(await DeposerAsync(commune, tx, ouvrirCommune, greffe, codes, type, "zip",
                    nom => codeEdi == CodeComptesClients ? ZipDesComptes(nom, codes, le, flux, schemas) : ZipDesKbis(nom, codes, le, flux, schemas), flux, dossierSortie, le, ct));
                continue;
            }
            var octets = Enveloppe(type, codes, le, flux.Select(f => Lire(f.Flux)));
            var erreur = Valider(octets, schemas, SchemaIndex(codeEdi));
            fichiers.Add(await DeposerAsync(commune, tx, ouvrirCommune, greffe, codes, type, "xml", _ => (octets, erreur is null ? null : "Erreur de parsing du xml : " + erreur), flux, dossierSortie, le, ct));
        }
    }

    /// <summary>Inscrit un fichier construit sous son nom Extelia et le depose ; l'ecriture est provisoire tant que la base n'a pas tout inscrit.</summary>
    internal static async Task<FichierInfogreffeConstruit> DeposerAsync(SqlConnection commune, SqlTransaction tx, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, string greffe, GreffeInfogreffe codes,
                                                                        TypeFichierInfogreffe type, string extension, Func<string, (byte[] Octets, string? Erreur)> contenu, IReadOnlyList<FluxAReunir> flux, string dossierSortie, DateTime le, CancellationToken ct,
                                                                        Func<int, Task>? avantFin = null)
    {
        var numero = await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, type.CodeNumTransmission, greffe, ct);
        var nom = DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, type.TypeFichier, -1, type.Plateforme, extension);
        var (octets, erreur) = contenu(nom);
        var id = await FluxSortants.InscrireFichierAsync(commune, tx, type.CodeEdi, extension.ToUpperInvariant(), IdfCft, le, ct);
        var chemin = Path.Combine(dossierSortie, nom);
        await FluxSortants.FinirFichierAsync(commune, tx, id, nom, octets, erreur is null ? chemin : null, [.. flux.Select(f => f.Id)], le, ct);
        if (erreur is not null) await ExecuterAsync(commune, tx, "UPDATE edi.FichierSortant SET Etat = @e, Erreur = @m WHERE Id = @id;", ct, ("@e", EtatsFichierSortant.ErreurConstruction), ("@m", erreur), ("@id", id));
        if (avantFin is not null) await avantFin(id);
        if (erreur is null)
        {
            Directory.CreateDirectory(dossierSortie);
            await File.WriteAllBytesAsync(chemin + ".tmp", octets, ct);
        }
        await tx.CommitAsync(ct);
        if (erreur is null) File.Move(chemin + ".tmp", chemin, overwrite: true);
        return new FichierInfogreffeConstruit(id, nom, flux.Count, chemin, erreur);
    }

    private const string RacineIndex = "GEID_DEMANDE_CENTRALISATION_INDEX", SchemaIndexCommun = "geid_demande_centralisation_index.xsd";

    /// <summary>EdiSortantParametre.SCHEMAVAL : deux exemplaires du meme schema, un par famille d'echange.</summary>
    private static string SchemaIndex(string codeEdi) => codeEdi == CodeRcs ? Path.Combine("EdiGEIDEDeCIxRCS", SchemaIndexCommun) : SchemaIndexCommun;

    private static byte[] Enveloppe(TypeFichierInfogreffe type, GreffeInfogreffe codes, DateTime le, IEnumerable<XElement> index)
        => Document(RacineIndex, SchemaIndexCommun, [new("version", "V2011.01"), new("emetteur", codes.CodeClient + codes.CodeAbonne), new("destinataire", type.Destinataire),
            new("dateHeureGenerationXml", le.ToString("s", C)), .. index]);

    /// <summary>ExteliaXmlDocument : l'en-tete, le schema annonce puis l'espace de noms, dans l'ordre et l'indentation de RIG v2 (UTF-8 sans marque).</summary>
    private static byte[] Document(string racine, string? schema, IEnumerable<XElement> contenu)
    {
        const string xsi = "http://www.w3.org/2001/XMLSchema-instance";
        using var ms = new MemoryStream();
        // Sans schema annonce : le message vient d'un autre ecrivain de RIG v2 (AmiSerialisation), qui dit « utf-8 » en minuscules.
        ms.Write(schema is null ? "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n"u8 : "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n"u8);
        using (var x = XmlWriter.Create(ms, Forme))
        {
            x.WriteStartElement(racine);
            if (schema is not null) x.WriteAttributeString("xsi", "noNamespaceSchemaLocation", xsi, schema);
            foreach (var e in contenu) e.WriteTo(x);
            x.WriteEndElement();
        }
        return ms.ToArray();
    }

    private static readonly XmlWriterSettings Forme = new() { Encoding = new UTF8Encoding(false), Indent = true, NewLineChars = "\r\n", OmitXmlDeclaration = true };

    private static byte[] Octets(XElement element)
    {
        using var ms = new MemoryStream();
        using (var x = XmlWriter.Create(ms, Forme)) element.WriteTo(x);
        return ms.ToArray();
    }

    private static XElement Lire(byte[] octets)
    {
        using var lecteur = XmlReader.Create(new MemoryStream(octets), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, IgnoreWhitespace = true });
        var lu = XElement.Load(lecteur);
        // RIG v2 ecrit « <infoActe></infoActe> » dans un flux et « <infoActe /> » dans le fichier qui le reprend.
        foreach (var vide in lu.Descendants().Where(e => !e.HasElements && e.Value.Length == 0)) vide.RemoveNodes();
        return lu;
    }

    private static string? Valider(byte[] xml, string schemas, string schema) => DepotsInpi.Valider(xml, Path.Combine(schemas, schema));

    // ================================================================================================= lire et ecrire

    private sealed class Ligne(Dictionary<string, object?> valeurs)
    {
        public bool Vide(string c) => valeurs[c] is null;
        public string Texte(string c) => valeurs[c] is { } v ? Convert.ToString(v, C)! : "";
        public int? Entier(string c) => valeurs[c] is { } v ? Convert.ToInt32(v, C) : null;
        public bool Oui(string c) => valeurs[c] is { } v && Convert.ToBoolean(v, C);
        public DateTime? Date(string c) => valeurs[c] as DateTime?;
        /// <summary>Un identifiant de document, dans la forme ou RIG v2 l'ecrit : Guid.ToString() du champ uniqueidentifier.</summary>
        public string Guid(string c) => valeurs[c] is System.Guid g ? g.ToString() : Texte(c);
    }

    private static SqlCommand Commande(SqlConnection cn, SqlTransaction? tx, string sql, (string Nom, object? Valeur)[] p)
    {
        var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p)
            cmd.Parameters.Add(valeur switch
            {
                byte[] o => new SqlParameter(nom, SqlDbType.VarBinary, -1) { Value = o },
                null when nom == "@x" => new SqlParameter(nom, SqlDbType.VarBinary, -1) { Value = DBNull.Value },
                null => new SqlParameter(nom, SqlDbType.NVarChar, -1) { Value = DBNull.Value },
                DateTime d => new SqlParameter(nom, SqlDbType.DateTime) { Value = d },
                _ => new SqlParameter(nom, valeur),
            });
        return cmd;
    }

    private static async Task<int> ExecuterAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = Commande(cn, tx, sql, p);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<Ligne?> LigneAsync(SqlConnection cn, string sql, int id, CancellationToken ct, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = Commande(cn, null, sql, [("@id", id), .. p]);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < r.FieldCount; i++) valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return new Ligne(valeurs);
    }

    private static async Task<string?> TexteAsync(SqlConnection cn, string sql, int id, CancellationToken ct, string? absent = "")
    {
        await using var cmd = Commande(cn, null, sql, [("@id", id)]);
        return await cmd.ExecuteScalarAsync(ct) switch { null => absent, DBNull => "", var v => Convert.ToString(v, C) };
    }

    private static async Task<List<int>> EntiersAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object? Valeur)[] p)
    {
        await using var cmd = Commande(cn, null, sql, p);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lus = new List<int>();
        while (await r.ReadAsync(ct)) if (!r.IsDBNull(0)) lus.Add(r.GetInt32(0));
        return lus;
    }
}
