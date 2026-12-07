using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Numerotation.Series;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA FORMALITE RCS D'OFFICE : la mention de cessation CES40 (NPAI d'une surveillance, lot 31 du plan-0b5d53ce, 07/12/2026).
/// Ce que RIG v2 écrit quand une surveillance revient NPAI et que son dossier n'a ni mention CES40 diffusable ni date de cessation.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - l'appel : RIG\DLL\Processus\PROC_RETOURLRAR\ETP_RETOURLRAR_SURVEILLANCES\OPE_RETOURLRAR_SURVEILLANCES.cs:317-337 (NPAI, avec
///     retrait du rôle pour une injonction) et :347-363 (retour assimilé NPAI sans injonction) : mention, demande MOF close « V », facture
///     seulement si la nature le prévoit (FacturerMofNpai) ;
///   - la demande MOF fille « NPAI - Mention d'office » : Surveillances.CreateDemandeMentionCessation (Outils\DLL\RigMetier\Surveillances\
///     Surveillances.cs:443-451), créée par createDemandeMentionCessation (OPE_RETOURLRAR_SURVEILLANCES.cs:583-590) ;
///   - la formalité : Surveillances.GenererMentionCessation (Surveillances.cs:456-507) : la mention CES40 (AddMentionObservation, diffusable),
///     CreerFormaliteOfficeRcs (RigMetier\Demande\Demande.cs:1184-1250 : observation, action, inscription, évènement, passage CFE), l'info CFE
///     signée par le greffe (PassageCfe.AddInfoCfeSignataireGreffe, RigMetier\ActionRcs\PassageCfe.cs), le dossier en cessation (état « 2 »,
///     DSSRC_DATE_CESSATION, DSSRC_DATE_FORMALITE_CESS, DossierRCS.UpdateDatesMaj), et la fermeture des établissements (sauf SPM, EPP, HRM et
///     ceux déjà supprimés : type préfixé « A », destination « F », supprimé, ID_ACTRC_FIN, numéro d'ordre + 100000) ;
///   - le numéro de liaison du passage CFE : série LIAI (PassageCfe.cs:161, Numerotation.Generer ; V3 : NumerosSpeciaux.LiaisonAsync) ;
///   - le numéro d'inscription : série RC1, RC5 (I1, I2) ou RC6 (AC) (DossierRCS.TypeNumeroMetierRcs, DossierRCS.cs:776-786) ;
///   - le numéro d'arrivée de l'action : série RA1 (ActionRcs.AddActionRcs, comme DepotsRcsV2 et EcrivainImmatriculation).
/// NON REPRIS ici (nommé au chef, pas en silence) : la facture MOF au client divers (Surveillances.GenererFactureMentionCessation,
/// Surveillances.cs:511-528) et les éditions de la mention (certificat MOF, K-bis, bordereau : Surveillances.cs:530 et suivants).
/// </summary>
internal static class FormaliteOfficeV2
{
    /// <summary>Le code de la mention de cessation (MENTION_OBSERVATION.MNTOB_CODE_MENTION) et de son évènement.</summary>
    internal const string CodeCes40 = "CES40";

    /// <summary>Le code processus de la formalité d'office (action MOF) et de sa demande fille.</summary>
    internal const string ProcessusMof = "MOF";

    /// <summary>Le libellé de la demande fille de la mention (createDemandeMentionCessation, OPE_RETOURLRAR_SURVEILLANCES.cs:587).</summary>
    internal const string LibelleDemandeNpai = "NPAI - Mention d'office";

    /// <summary>Le dossier de la formalité : son id, son numéro de gestion et son type RCS (DSSRC_TYPE_RCS).</summary>
    internal sealed record Dossier(int Id, string NumeroGestion, string TypeRcs);

    /// <summary>Ce que la formalité a écrit : l'action MOF, son numéro d'inscription, le numéro de la demande fille.</summary>
    internal sealed record Ecrite(int IdAction, string Chrono, string NumeroDemande, int IdDemande);

    /// <summary>Le dossier (rec.DossierRcs), ou null s'il n'existe pas.</summary>
    internal static async Task<Dossier?> DossierAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT d.Id, d.NumeroGestion, d.TypeRcs FROM rec.DossierRcs AS d WHERE d.Id = @id", ct,
            new SqlParameter("@id", id));
        return await r.ReadAsync(ct) ? new Dossier(r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2)) : null;
    }

    /// <summary>Le numéro d'inscription de la série RC qui convient au type de dossier (DossierRCS.TypeNumeroMetierRcs, :776-786).</summary>
    internal static string TypeNumeroMetierRcs(string typeRcs) => typeRcs switch
    {
        "AC" => "RC6",
        "I1" or "I2" => "RC5",
        _ => "RC1",
    };

    /// <summary>
    /// Écrit la mention CES40 d'un dossier et sa formalité d'office, dans la transaction du geste (GenererMentionCessation,
    /// Surveillances.cs:456-507). <paramref name="idDemandeMere"/> : la demande RETOURLRAR dont la demande MOF est fille ;
    /// <paramref name="lesNumeros"/> : ses numéros (le pli et le numéro de gestion). <paramref name="dateEffet"/> : la date de réception du pli.
    /// Rend l'écrit, ou le motif du refus (rien n'est écrit alors : la transaction du geste est annulée par l'appelant).
    /// </summary>
    internal static async Task<(Ecrite? Ecrite, string? Refus)> CesseAsync(GesteEnCours geste, Dossier d, DateTime dateEffet, int idDemandeMere,
        string lesNumeros, CancellationToken ct)
    {
        var maintenant = geste.Maintenant;

        // 1. Le greffe : son libellé et son adresse (v2.CODE_GREFFE), signataire et correspondance de l'info CFE (PassageCfe.cs, InfoCfe).
        var greffe = await GreffeAsync(geste, ct);
        if (greffe is null) return (null, "Greffe introuvable (commun.Reprise, v2.CODE_GREFFE) : la mention CES40 n'est pas écrite. Rien n'est enregistré.");

        // 2. Les numéros : l'inscription (RC selon le type du dossier), la liaison CFE (LIAI), l'arrivée de l'action (RA1).
        var (chrono, refusChrono) = await CreationV2.NumeroAsync(geste, TypeNumeroMetierRcs(d.TypeRcs), maintenant.Year, ct);
        if (chrono is null) return (null, refusChrono);
        var (liaison, refusLiaison) = await LiaisonAsync(geste, ct);
        if (liaison is null) return (null, refusLiaison);
        var (arrivee, refusArrivee) = await CreationV2.NumeroAsync(geste, "RA1", maintenant.Year, ct);
        if (arrivee is null) return (null, refusArrivee);

        // 3. L'adresse du greffe (ADRESSE_BASE), puis l'info CFE qui la porte.
        var idAdresse = await AdresseGreffeAsync(geste, greffe, ct);
        var idInfo = await CreationV2.InsererAsync(geste, "v2.INFO_CFE", "INFCF_ID_INFCF", new Dictionary<string, object?>
        {
            ["INFCF_SIGNATAIRE"] = greffe.Libelle, ["INFCF_DATE_SIGNATURE"] = maintenant, ["INFCF_ID_ADRBS_SIGNATAIRE"] = idAdresse,
            ["INFCF_DENOMINATION_CORRESPONDANCE"] = greffe.Libelle.Length > 100 ? greffe.Libelle[..100] : greffe.Libelle,
            ["INFCF_ID_ADRBS_CORRESPONDANCE"] = idAdresse, ["INFCF_DATE_ENREG"] = maintenant, ["INFCF_DATE_MAJ"] = maintenant,
        }, ct);

        // 4. Le passage au CFE (liasse O, émission EDI, état 0 : CreerFormaliteOfficeRcs, Demande.cs:1240-1244).
        var idPassage = await CreationV2.InsererAsync(geste, "v2.PASSAGE_CFE", "PSSGC_ID_PSSCF", new Dictionary<string, object?>
        {
            ["PSSGC_ID_INFCF"] = idInfo, ["PSSGC_CFE"] = "G", ["PSSGC_ETAT_CFE"] = "0", ["PSSGC_NUM_LIAISON"] = liaison,
            ["PSSGC_TYPE_LIASSE_CFE"] = "O", ["PSSGC_EMISSION_EDI"] = true, ["PSSGC_DATE_CFE"] = maintenant, ["PSSGC_DATE_MAJ"] = maintenant,
            ["PSSGC_DIRECT"] = false, ["PSSGC_RM"] = false, ["PSSGC_IS_DEMAT"] = false, ["PSSGC_CCI"] = false, ["PSSGC_CA"] = false,
        }, ct);

        // 5. L'inscription de modification (INSCRIPTION_RCS, type « M »), puis l'action MOF qui la porte.
        var idInscription = await CreationV2.InsererAsync(geste, "v2.INSCRIPTION_RCS", "INSRC_ID_INSRC", new Dictionary<string, object?>
        {
            ["INSRC_NUM_CHRONO"] = chrono, ["INSRC_TYPE_INS_RCS"] = "M", ["INSRC_DATE_FORMALITE"] = maintenant, ["INSRC_ETAT_INFO"] = "1",
        }, ct);
        var idAction = await geste.InsererAsync("rec.ActionRegistre", "Id", new Dictionary<string, object?>
        {
            ["IdDossier"] = d.Id, ["IdInscriptionRegistre"] = idInscription, ["IdPassageCfe"] = idPassage, ["NumeroArrivee"] = arrivee,
            ["DateArrivee"] = maintenant, ["CodeProcessus"] = ProcessusMof, ["EtatInfo"] = "1", ["EtatAction"] = "1", ["SurNotification"] = false,
        }, ct);

        // 6. La mention : son texte par défaut (v2.CODE_MENTION, [DATE_CESSATION] remplacé), son observation, puis la mention diffusable.
        var texte = await TexteMentionAsync(geste, maintenant, ct);
        var idObservation = await CreationV2.InsererAsync(geste, "v2.OBSERVATION_RCS", "OBSRC_ID_OBSRC",
            new Dictionary<string, object?> { ["OBSRC_TEXTE_MENTION"] = texte }, ct);
        var ordre = await NombreAsync(geste, "SELECT COUNT(*) FROM v2.MENTION_OBSERVATION WHERE MNTOB_ID_DSRCS = @d", d.Id, ct) + 1;
        await CreationV2.InsererAsync(geste, "v2.MENTION_OBSERVATION", "MNTOB_ID_MNOBS", new Dictionary<string, object?>
        {
            ["MNTOB_ID_DSRCS"] = d.Id, ["MNTOB_ID_OBSRC"] = idObservation, ["MNTOB_ID_ACTRC"] = idAction, ["MNTOB_CODE_MENTION"] = CodeCes40,
            ["MNTOB_NUM_ORDRE"] = (short)ordre, ["MNTOB_DATE_MENTION"] = maintenant, ["MNTOB_NUM_MENTION"] = chrono, ["MNTOB_ETAT_INFO"] = "1",
            ["MNTOB_DIFFUSABLE"] = true, ["MNTOB_DIFFUSABLE_HISTO"] = true, ["MNTOB_ARTICLE60_A_ENVOYER"] = true,
        }, ct);

        // 7. L'évènement CES40, à la date de réception du pli (GenererMentionCessation(..., node.DateReception)).
        await CreationV2.InsererAsync(geste, "v2.EVENEMENT_RCS", "EVNRC_ID_EVNRC", new Dictionary<string, object?>
        {
            ["EVNRC_ID_ACTRC"] = idAction, ["EVNRC_NUM_ORDRE"] = (short)1, ["EVNRC_CODE_EVENEMENT_RCS"] = CodeCes40, ["EVNRC_DATE_EFFET"] = dateEffet,
            ["EVNRC_OBJET_DEPOT"] = false, // RIG : BIT NOT NULL DEFAULT 0 (RigDatabase EVENEMENT_RCS.sql), posé à la main ici.
        }, ct);

        // 8. Le dossier en cessation (état « 2 », date de cessation et de formalité), puis ses établissements fermés.
        await geste.EcrireAsync("""
            UPDATE rec.DossierRcs SET EtatDossier = '2', DateCessation = @quand, DateFormaliteCessation = @quand,
                DateMaj = @quand, DateMajInfogreffe = @quand, DateMajIntergreffe = @quand
            WHERE Id = @id
            """, ct, new SqlParameter("@quand", maintenant), new SqlParameter("@id", d.Id));
        await geste.EcrireAsync("""
            UPDATE v2.ETABLISSEMENT SET ETBLS_TYPE_ADRESSE = 'A' + ETBLS_TYPE_ADRESSE, ETBLS_DESTINATION_ETBLS_CFE = 'F', ETBLS_SUPPRIME = 1,
                ETBLS_ID_ACTRC_FIN = @action, ETBLS_NUM_ORDRE = ETBLS_NUM_ORDRE + 100000
            WHERE ETBLS_ID_DSRCS = @dossier AND ETBLS_TYPE_ADRESSE NOT IN ('SPM', 'EPP', 'HRM') AND ISNULL(ETBLS_SUPPRIME, 0) = 0
            """, ct, new SqlParameter("@action", idAction), new SqlParameter("@dossier", d.Id));

        // 9. La demande MOF fille, validée, qui porte l'action (createDemandeMentionCessation ; Cloturer(« V ») après la mention).
        var (idDemande, numeroDemande, refusDemande) = await RelancesRsurv.DemandeAsync(geste, d.Id, LibelleDemandeNpai, d.NumeroGestion,
            idDemandeMere, null, idAction, ct, ProcessusMof);
        if (idDemande is null) return (null, refusDemande ?? "Numérotation DMD : aucun numéro donné. Rien n'est enregistré.");
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = LEFT(@n, 128) WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@n", lesNumeros), new SqlParameter("@id", idDemande));

        return (new Ecrite(idAction, chrono, numeroDemande!, idDemande.Value), null);
    }

    /// <summary>Le greffe de la session : son code (commun.Reprise) et son libellé, son adresse (v2.CODE_GREFFE).</summary>
    internal sealed record GreffeInfo(string Code, string Libelle, string? Numero, string? Complement, string? TypeVoie, string? NomVoie,
        string? CodePostal, string? Localite, string? Pays, string? Suite, string? BoitePostale, string? Cedex);

    internal static async Task<GreffeInfo?> GreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        var code = await BodaccV2.CodeGreffeAsync(geste, ct);
        if (string.IsNullOrEmpty(code)) return null;
        await using var r = await geste.LireAsync("""
            SELECT R_CODEGREFFE_LIBELLE_ECRAN, R_CODEGREFFE_NUM_VOIE, R_CODEGREFFE_COMPLEMENT_NO, R_CODEGREFFE_TYPE_VOIE, R_CODEGREFFE_NOM_VOIE,
                R_CODEGREFFE_CODE_POSTAL, R_CODEGREFFE_LOCALITE_POSTALE, R_CODEGREFFE_PAYS, R_CODEGREFFE_SUITE_ADRESSE,
                R_CODEGREFFE_BOITE_POSTALE, R_CODEGREFFE_CEDEX
            FROM v2.CODE_GREFFE WHERE R_CODEGREFFE_VALEUR = @g
            """, ct, new SqlParameter("@g", code));
        if (!await r.ReadAsync(ct)) return null;
        string? Texte(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        return new GreffeInfo(code, Texte(0) ?? "", Texte(1), Texte(2), Texte(3), Texte(4), Texte(5), Texte(6), Texte(7), Texte(8), Texte(9),
            Texte(10));
    }

    /// <summary>L'adresse du greffe : ADRESSE_BASE de la V2, qui est rec.Adresse en V3 (FichesV3.cs:89, REC-016), comme
    /// AdresseBase.CreateAndInsertAdresseBase (PassageCfe.cs, AddInfoCfeSignataireGreffe). Rend son identifiant.</summary>
    private static async Task<int> AdresseGreffeAsync(GesteEnCours geste, GreffeInfo g, CancellationToken ct)
        => await CreationV2.InsererAsync(geste, "rec.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NumeroVoie"] = g.Numero, ["ComplementNumero"] = g.Complement, ["TypeVoie"] = g.TypeVoie, ["NomVoie"] = g.NomVoie,
            ["CodePostal"] = g.CodePostal, ["Localite"] = g.Localite, ["Pays"] = g.Pays, ["SuiteAdresse"] = g.Suite,
            ["BoitePostale"] = g.BoitePostale, ["Cedex"] = g.Cedex, ["EtatInfo"] = "1",
        }, ct);

    /// <summary>Le texte par défaut de la mention CES40 (v2.CODE_MENTION), « [DATE_CESSATION] » remplacé par la date du jour (dd/MM/yyyy).</summary>
    private static async Task<string> TexteMentionAsync(GesteEnCours geste, DateTime maintenant, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT R_CODEMENTIO_TEXTE_PAR_DEFAUT FROM v2.CODE_MENTION WHERE R_CODEMENTIO_VALEUR = @c", ct,
            new SqlParameter("@c", CodeCes40));
        var texte = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : "";
        return texte.Replace("[DATE_CESSATION]", maintenant.ToString("d", CultureInfo.GetCultureInfo("fr-FR")), StringComparison.Ordinal);
    }

    /// <summary>Le numéro de liaison du passage au CFE (série LIAI, NumerosSpeciaux.LiaisonAsync : le code de liaison du greffe, puis la clé).</summary>
    private static async Task<(string? Numero, string? Refus)> LiaisonAsync(GesteEnCours geste, CancellationToken ct)
    {
        string? code;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) c.CodeGreffe FROM num.Compteur AS c
            WHERE c.Type = 'LIAI' AND EXISTS (SELECT 1 FROM num.CodeLiaison AS l WHERE l.Code = ISNULL(c.Lettre, '') + ISNULL(c.CodeGreffe, ''))
            ORDER BY c.Annee DESC, c.Jour DESC
            """, ct))
            code = await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : null;
        if (string.IsNullOrEmpty(code))
            return (null, "Numéro de liaison : le compteur LIAI ne porte aucun code de liaison du greffe (num.CodeLiaison) ; rien n'a été donné.");
        var brut = await geste.AttribuerNumeroAsync(new DemandeNumero("LIAI", CodeGreffe: code), ct);
        if (brut.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(brut.Numero)) return (null, brut.Message ?? "Numéro de liaison : aucun numéro donné.");
        var fini = FinitionV2.AvecCleLiaison(brut.Numero);
        return fini.Contains('*') || fini == brut.Numero
            ? (null, $"Numéro de liaison {brut.Numero} : la clé ne se calcule pas.")
            : (fini, null);
    }

    private static async Task<int> NombreAsync(GesteEnCours geste, string sql, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : 0;
    }
}
