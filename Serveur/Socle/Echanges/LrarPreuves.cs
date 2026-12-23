using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

public static partial class RetoursLrar
{
    // CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs:574-609, 658-740, 1260-1291.
    // Le centre a déjà extrait le JSON et le PDF. Sa connexion reste en lecture seule.
    public const string CodePreuves = "POSTE_PREUVE_DEPOT";
    private const string Depot = "PreuveDepot", Avis = "AvisReception";

    private static PliPostal VerifierReference(FluxEntrantAIntegrer f, string greffe, int id, string nature)
    {
        var p = new ParametresV2(f.Reference);
        if (id <= 0 || p.Lire("Greffe") != greffe || p.Lire("IdEnveloppe") != id.ToString(CultureInfo.InvariantCulture)
            || nature is not (Depot or Avis) || string.IsNullOrWhiteSpace(p.Lire("Json")))
            throw new InvalidDataException("Référence de pièce LRAR incohérente.");

        // Le même code-barres figure dans le JSON d'origine (lignes 382-434).
        if (f.Flux is not { Length: > 0 }) throw new InvalidDataException("JSON de La Poste absent.");
        var pli = LireJson(f.Flux);
        if (NumeroEnveloppe(pli.CodeBarres) != id) throw new InvalidDataException("Le code-barres du JSON ne correspond pas au pli.");
        return pli;
    }

    private static async Task<Issue> IntegrerPieceAsync(SqlConnection plieuse, SqlConnection bg, string greffe,
        FluxEntrantAIntegrer f, ParametresGreffe parametres, DateTime maintenant, CancellationToken ct)
    {
        var id = f.RigId ?? 0;
        var nature = new ParametresV2(f.Reference).Lire("TypeFichier") ?? "";
        var postal = VerifierReference(f, greffe, id, nature);
        DateTime? date;
        string? cip, numDemande;
        await using (var cmd = new SqlCommand("""
            SELECT IENV_CODEGREFFE, IENV_DELETED, IENV_TYPE_TIMBRE, IENV_DATE_AFFRANCHISSEMENT, IENV_DATE_DISTRIBUTION, IENV_CIP_ID_PLI,
                   IENV_NUM_DEMANDE
            FROM dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE=@id
            """, plieuse))
        {
            cmd.Parameters.AddWithValue("@id", id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct) || Texte(r, 0) != greffe || greffe.StartsWith("99", StringComparison.Ordinal)
                || r[1] is not false || Texte(r, 2) != "3")
                throw new InvalidDataException("Enveloppe recommandée du greffe introuvable, supprimée ou de développement.");
            // La V2 pose la remise du JSON sur l'enveloppe quand le centre ne l'a pas (TraiterFichier) ; la V3 n'y écrit pas.
            date = nature == Depot ? Date(r, 3) : Date(r, 4) ?? (postal.RemisLe is { Year: > 2000 } remis ? remis : null);
            cip = Texte(r, 5)?.TrimEnd();
            numDemande = Texte(r, 6)?.TrimEnd();
        }

        // L'absence de pièce ne termine pas le flux : la prochaine passe pourra le reprendre.
        if (f.Pieces.Count == 0) return Issue.EnAttente;
        if (f.Pieces is not [var piece] || !piece.Nom.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(piece.Type, "PDF", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Une seule pièce PDF est attendue.");
        if (date == null) throw new InvalidDataException(nature == Depot ? "Date d’affranchissement absente." : "Date de distribution absente.");
        var dater = false;
        if (nature == Avis)
        {
            var delai = await parametres.DelaiAsync(greffe, ct);
            dater = await PasDeStatutPosterieurAsync(plieuse, id, date.Value, ct);
            if (dater && (maintenant - date.Value).TotalHours < delai) return Issue.EnAttente;
        }

        var pages = Plieuse.VerifierPdf(piece.Contenu);
        // Une seule transaction dans le greffe. Si la mise à jour du flux commun
        // échoue ensuite, la relecture retrouve la pièce et ne redatera pas la lettre.
        await using var tx = (SqlTransaction)await bg.BeginTransactionAsync(ct);
        var lettre = await LettreAsync(bg, id, ct, tx);
        if (lettre == null || string.IsNullOrEmpty(lettre.Numero)
            || (!string.IsNullOrWhiteSpace(lettre.PliCip) && lettre.PliCip.TrimEnd() != cip))
            throw new InvalidDataException("Aucune LRAR Premium correspondant à l’enveloppe et au pli CIP.");

        // @date est un datetime (AddWithValue) : il sert aussi v2.LRAR_INFOS. edi.PieceLrar.DatePiece est en datetime2(3)
        // (EDI-900_regles-modele) : comparé tel quel, un datetime se lit au 1/300 s (.0033333) et ne retrouve plus la valeur
        // qu'il a lui-même inscrite (.003). La comparaison se fait donc à la précision de la colonne.
        await using var sauver = new SqlCommand("""
            IF EXISTS (SELECT 1 FROM edi.PieceLrar WITH (UPDLOCK,HOLDLOCK) WHERE IdEnveloppe=@id AND Nature=@nature)
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM edi.PieceLrar WHERE IdEnveloppe=@id AND Nature=@nature AND Numero=@n
                    AND DatePiece=CONVERT(datetime2(3),@date) AND DATALENGTH(Contenu)=DATALENGTH(@pdf) AND Contenu=@pdf)
                    THROW 51004, 'Une pièce différente existe déjà pour ce pli.', 1;
            END
            ELSE
            BEGIN
                INSERT edi.PieceLrar (IdEnveloppe,Nature,Numero,IdFlux,Nom,DatePiece,Contenu)
                    VALUES (@id,@nature,@n,@flux,@nom,@date,@pdf);
                IF @dater=1
                    UPDATE v2.LRAR_INFOS SET LRARI_DATE_RECEPTION=@date, LRARI_TYPE_DATE=COALESCE(NULLIF(LRARI_TYPE_DATE,''),'RECEPTION'),
                        LRARI_MODE_TRAITEMENT=@mode
                    WHERE LRARI_NUM_LRAR=@n AND LRARI_ID_ENVELOPPE=@id
                      -- Une date saisie par un agent (LRARI_UTIL_MODIF) fait foi : V2 ae2c2f5fe, Entrant:1280-1284.
                      AND (LRARI_DATE_RECEPTION IS NULL OR ISNULL(LRARI_UTIL_MODIF,'')='');
                SELECT 1;
            END
            """, bg, tx);
        sauver.Parameters.AddWithValue("@id", id);
        sauver.Parameters.AddWithValue("@nature", nature);
        sauver.Parameters.AddWithValue("@n", lettre.Numero);
        sauver.Parameters.AddWithValue("@flux", f.Id);
        sauver.Parameters.AddWithValue("@nom", piece.Nom);
        sauver.Parameters.AddWithValue("@date", date.Value);
        sauver.Parameters.Add("@pdf", SqlDbType.VarBinary, -1).Value = piece.Contenu;
        sauver.Parameters.AddWithValue("@dater", dater);
        var mode = dater && await DiligenceAsync(bg, lettre.Numero, ct, tx) != null ? "SURV" : lettre.Mode ?? "INDEFINI";
        sauver.Parameters.AddWithValue("@mode", mode);
        // Classer une seule fois : une pièce déjà gardée (flux rejoué, ZIP reçu deux fois) est déjà dans le dossier.
        if (await sauver.ExecuteScalarAsync(ct) is 1 && nature == Avis)
        {
            await ClasserAvisAsync(bg, tx, id, lettre.Numero, cip, numDemande, date.Value, piece.Nom, piece.Contenu, pages, maintenant, ct);
            if (piece.Nom.Contains("RR_", StringComparison.Ordinal)) await StatutLivreAsync(plieuse, bg, tx, id, lettre.Numero, date.Value, maintenant, ct);
        }
        await tx.CommitAsync(ct);
        return Issue.Integre;
    }

    // CmdPlieuseRetourLaPosteEdiEntrant.cs:147,180-184. Le centre peut déjà avoir
    // pris le remboursement avant la bascule. Ne jamais l'écrire là-bas.
    private static async Task<bool> RemboursementAsync(SqlConnection plieuse, SqlConnection bg, SqlTransaction tx,
        string greffe, Lettre lettre, Statut statut, CancellationToken ct)
    {
        await using var lu = new SqlCommand("SELECT 1 FROM dbo.REMBOURSEMENT_ENVELOPPE WHERE RMB_ID_IMP_ENVELOPPE=@id", plieuse);
        lu.Parameters.AddWithValue("@id", lettre.IdEnveloppe!.Value);
        if (await lu.ExecuteScalarAsync(ct) != null) return false;
        await using var cmd = new SqlCommand("""
            INSERT edi.DemandeLrar (IdEnveloppe,Nature,CodeGreffe,Numero,DateStatut)
            SELECT @id,'Remboursement',@g,@n,@date WHERE NOT EXISTS (
                SELECT 1 FROM edi.DemandeLrar WITH (UPDLOCK,HOLDLOCK) WHERE IdEnveloppe=@id AND Nature='Remboursement')
            """, bg, tx);
        cmd.Parameters.AddWithValue("@id", lettre.IdEnveloppe.Value);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@n", lettre.Numero);
        cmd.Parameters.AddWithValue("@date", statut.DateChangement);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }

    /// <summary>LrarInfo.NB_MAX_RENVOI_AUTOMATIQUE_PLI_PERDU (V2 ae2c2f5fe) : au-delà, le pli n'est plus renvoyé, le greffe est prévenu.</summary>
    public const int RenvoisAutomatiquesMax = 3;

    /// <summary>GetNumLrarEnvoisPrecedents : les lettres dont celle-ci est le renvoi, de proche en proche ; une boucle s'arrête.</summary>
    private static async Task<int> RenvoisFaitsAsync(SqlConnection bg, SqlTransaction tx, string numero, CancellationToken ct)
    {
        var vus = new HashSet<string>(StringComparer.Ordinal) { numero };
        for (var suivant = numero; ;)
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) LRARI_NUM_LRAR FROM v2.LRAR_INFOS WHERE LRARI_NUM_LRAR_RENVOYE=@n ORDER BY LRARI_NUM_LRAR", bg, tx);
            cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 13) { Value = suivant });
            if (await cmd.ExecuteScalarAsync(ct) is not string precedent || !vus.Add(precedent)) return vus.Count - 1;
            suivant = precedent;
        }
    }

    // LrarInfo.RenvoyerPliPerdu:266-323, NatureDiligence.parametre.cs:392-395,423-433,
    // GroupeImpression.cs:63-70. Conserver le projet de réédition hors DEMANDE_EDITION.
    // Le numéro de remplacement n'existe qu'après émission effective, jamais simulée ici.
    private static async Task<bool> RenvoiAutoriseAsync(SqlConnection bg, SqlTransaction tx, int diligence, CancellationToken ct)
    {
        await using var param = new SqlCommand("""
            SELECT TOP (1) p.Valeur FROM rcs.Diligence d
            JOIN rcs.ReglageDiligence p ON p.Niveau='Nature' AND TRIM(p.NatureDiligence)=TRIM(d.NatureDiligence)
            WHERE d.Id=@d AND TRIM(p.TypeParametre)='Maquette' AND p.Ordre IS NULL
              AND TRIM(p.Nom)='RenvoiPliPerduAutomatique' ORDER BY p.Id
            """, bg, tx);
        param.Parameters.AddWithValue("@d", diligence);
        var valeur = await param.ExecuteScalarAsync(ct) as string;
        // AmiString.ToBool:1310-1324.
        return valeur == "1" || string.Equals(valeur, "vrai", StringComparison.OrdinalIgnoreCase) || (bool.TryParse(valeur, out var oui) && oui);
    }

    private static async Task<bool> RenvoiAsync(SqlConnection bg, SqlTransaction tx, string greffe, Lettre lettre,
        int diligence, DateTime date, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @groupe varchar(40) = (
                SELECT TOP (1) GPIMP_NUM_GROUPE FROM v2.GROUPE_IMPRESSION
                WHERE GPIMP_PHASE_TRAITEMENT='I' AND GPIMP_DATE_FIN IS NULL AND GPIMP_NOM_LOT=(
                    SELECT TOP (1) DMNED_LOT FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_LRAR=@n ORDER BY DMNED_ID_DMNED)
                ORDER BY GPIMP_DATE_DEBUT DESC);
            DECLARE @editions nvarchar(max) = (
                SELECT DMNED_ID_DMNED AS SourceId, DMNED_MODE_ENVOI AS ModeEnvoi,
                    COALESCE(@groupe,DMNED_NUM_GROUPE) AS Groupe, DMNED_ID_DSRCS AS Dossier, 'P' AS Phase
                FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_LRAR=@n ORDER BY DMNED_ID_DMNED FOR JSON PATH, INCLUDE_NULL_VALUES);
            INSERT edi.DemandeLrar (IdEnveloppe,Nature,CodeGreffe,Numero,DateStatut,IdDiligence,Editions)
            SELECT @id,'Renvoi',@g,@n,@date,@d,@editions WHERE @editions <> '[]' AND NOT EXISTS (
                SELECT 1 FROM edi.DemandeLrar WITH (UPDLOCK,HOLDLOCK) WHERE IdEnveloppe=@id AND Nature='Renvoi')
            """, bg, tx);
        cmd.Parameters.AddWithValue("@id", lettre.IdEnveloppe!.Value);
        cmd.Parameters.AddWithValue("@n", lettre.Numero);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@d", diligence);
        cmd.Parameters.AddWithValue("@date", date);
        return await cmd.ExecuteNonQueryAsync(ct) == 1;
    }
}
