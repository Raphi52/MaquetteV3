using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LE CONTROLE DES PIECES JOINTES (EDI « DEMAT_PJ_CONTROLE ») : les reponses de l'oceriseur integrees par la V3 (lot 8 du plan-e9308773).
//
// La V2 : Edi\DLL\EdiMetier\EdiDematPjControle\EdiDematPjControleEdiEntrant.cs (290 lignes). RIG demande a un service d'Amitel de lire
// une piece d'une liasse (statuts constitutifs : denomination, capital...) ; la reponse arrive en JSON dans un partage
// (\\GED2\Echange_Conformite_Depots$\RECV, nomme « <greffe>_....json »). L'automate :
//   1. TRAITER (:84-176) : un fichier par reponse ; un flux pour le greffe de son nom, RIG_ID = l'id du controle (reponse.id), reference
//      « TypePiece=<type> », le JSON remis en forme (AmiJson.FormatJson puis RemoveEmptyLines, FDDA 18016) ; le fichier va dans
//      « Traités » (un fichier mal nomme ou qui n'est pas du JSON, dans « Rejetés ») ;
//   2. INTEGRER (:178-288) : la ligne DEMAT_PJ_CONTROLE du greffe passe « Terminé » (ou « Erreur » si la reponse porte une erreur, avec
//      son code et son message), garde le JSON et la date ; la reference du flux dit la demande de la liasse, le type de la piece et le
//      taux d'exactitude (FDDA 17958).
// La V3 fait 1 et 2 depuis sa base (edi.* commune, v2.DEMAT_PJ_CONTROLE, v2.DEMAT_LIASSE_CFE, v2.DEMANDE, v2.DEMAT_CREFO_PJ du greffe). La
// DEMANDE de controle (l'envoi de la piece a l'oceriseur, DematPjControle.EnvoyerControle) n'est pas refaite : c'est un envoi.
// Banc : tests\EchangesCheck\Demat.cs (16 controles reels de la copie de dev, compares a ce que RIG v2 en a ecrit).
// ============================================================

public static class DematControlePieces
{
    public const string CodeEdi = "DEMAT_PJ_CONTROLE";

    /// <summary>eEtatDematPjControle de la V2 (RigMetier\RCS\Demat\DematPjControle.cs:14-19), ecrit par son rang : EnAttente 0, EnCours 1, Termine 2, Erreur 3.</summary>
    public const string Termine = "2", Erreur = "3";

    /// <summary>Les sous-dossiers du partage (eTypeDirectoryPjControle, DematPjControle.cs:48-57).</summary>
    public const string DossierTraites = "Traités", DossierRejetes = "Rejetés";

    /// <summary>Le controle annonce par le nom du fichier et son JSON : le greffe (4 premiers caracteres) et la reponse lue (null si illisible).</summary>
    public sealed record Reponse(string Greffe, string Texte, JsonObject? Json)
    {
        /// <summary>FichierReponse.CheckCreateFicent (DematPjControle.cs:622-627) : le nom commence par « <greffe>_ ».</summary>
        public static bool NomValide(string nomSansExtension) => nomSansExtension.Length >= 5 && nomSansExtension[4] == '_';
    }

    /// <summary>
    /// EdiDematPjControleEdiEntrant._ConstruireFichierEntrant puis TraiterFichier (:47-176) pour UNE reponse deposee : le fichier inscrit
    /// (type TXT, nom « <nom>.json », IDF = le dossier de reception, IDT = l'id du controle), puis son flux. Rend le bilan ; le fichier du
    /// disque est range par l'appelant (Traités / Rejetés). Un nom sans « <greffe>_ » est refuse sans rien inscrire.
    /// </summary>
    public static async Task<BilanReceptionDemat> RecevoirAsync(SqlConnection commune, string cheminFichier, string dossierReception, DateTime maintenant,
                                                               CancellationToken ct)
    {
        var nomSansExtension = Path.GetFileNameWithoutExtension(cheminFichier);
        var nom = nomSansExtension + ".json";
        if (!Reponse.NomValide(nomSansExtension))
            return new BilanReceptionDemat(nom, null, 0, $"le nom du fichier « {Path.GetFileName(cheminFichier)} » ne commence pas par « <code greffe>_ » : rejeté");
        var octets = await File.ReadAllBytesAsync(cheminFichier, ct);
        var texte = Utf8(octets);
        var json = Lire(texte);
        var id = json?["id"] is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToJsonString()) : null;
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, CodeEdi, nom, "TXT", octets, EtatsFichierEntrant.Recu, maintenant,
            cheminFichier, dossierReception, id, ct);
        string? erreur = null;
        var flux = 0;
        if (json is null)
            erreur = "Impossible de récupérer la réponse (ReponseControle = null)";
        else if (!int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idControle))
            erreur = $"Impossible d'enregistrer le flux entrant correspondant au fichier '{nom}' : l'identifiant du contrôle « {id} » n'est pas un nombre";
        else
        {
            // Le JSON remis en forme (AmiJson.FormatJson + RemoveEmptyLines), reecrit en UTF-8 : c'est lui que le flux garde.
            var forme = FormatJson(texte);
            var reference = new ParametresV2().Fixer("TypePiece", Texte(json["typePiece"]) ?? "????");
            await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, CodeEdi, nomSansExtension[..4], "TXT", new UTF8Encoding(false).GetBytes(forme), idControle,
                reference.ToString(), maintenant, ct);
            flux = 1;
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur,
            maintenant, null, null, ct);
        await tx.CommitAsync(ct);
        return new BilanReceptionDemat(nom, idFichier, flux, erreur);
    }

    /// <summary>IntegrerRig(greffe) (:184-196) : chaque flux « extrait » de ce greffe. <paramref name="horloge"/> : le DateTime.Now de la V2.</summary>
    public static async Task<BilanIntegrationDemat> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, Func<DateTime> horloge,
                                                                 CancellationToken ct)
    {
        var erreurs = new List<string>();
        var flux = await FluxEntrants.AIntegrerAsync(commune, CodeEdi, greffe, ct);
        var traites = 0;
        foreach (var f in flux)
        {
            ct.ThrowIfCancellationRequested();
            if (await IntegrerAsync(commune, baseGreffe, f, horloge(), erreurs, ct)) traites++;
        }
        if (traites != flux.Count)
            erreurs.Add($"EdiDematPjControleEdiEntrant.IntegrerRig : le nombre de flux entrants intégrés {traites} est différent du nombre à intégrer {flux.Count} pour le greffe {greffe}");
        return new BilanIntegrationDemat(greffe, flux.Count, traites, erreurs);
    }

    /// <summary>IntegrerRig(flux) de la V2 (:197-288).</summary>
    private static async Task<bool> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, FluxEntrantAIntegrer f, DateTime le, List<string> erreurs,
                                                  CancellationToken ct)
    {
        var texte = f.Flux is null ? "" : Utf8(f.Flux);
        var json = Lire(texte, out var erreurLecture);
        var reference = new ParametresV2(f.Reference);
        var etatFlux = EtatsFluxEntrant.Integre;
        string? erreur = null;
        var idControle = f.RigId;
        if (json is null)
            (etatFlux, erreur) = (EtatsFluxEntrant.ErreurIntegration, "Une erreur est survenue durant la lecture du json contenu dans le flux entrant (" + erreurLecture + ")");
        else
        {
            await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
            try
            {
                var controle = await ControleAsync(baseGreffe, tx, idControle, ct);
                if (controle is null)
                {
                    await tx.RollbackAsync(ct);
                    (etatFlux, erreur) = (EtatsFluxEntrant.ErreurIntegration, $"La dematPjControle d'id {idControle} n'a pas pu être chargée.");
                }
                else
                {
                    // La liasse controlee (Demat.GetDemat(eTypeDemat.DematLiasseCfe, DMCTLPJ_ID_DEMAT)) : sa demande, le type de la piece, le taux.
                    if (controle.LiasseTrouvee)
                    {
                        if (controle.NumDemande is not null) reference.Fixer("NumDemande", controle.NumDemande).Fixer("NomDemande", controle.NomDemande);
                        if (controle.TypeCrefo is not null) reference.Fixer("TypeCrefoPJ", controle.TypeCrefo);
                        reference.Fixer("TauxExactitude", TexteTaux(TauxExactitude(json)) + "%");
                    }
                    var etat = Termine;
                    int? code = null;
                    string? message = null;
                    if (json["erreur"] is JsonObject err && Texte(err["message"]) is { } m && !string.IsNullOrWhiteSpace(m))
                    {
                        etat = Erreur;
                        code = err["code"] is JsonValue c && c.TryGetValue<int>(out var ci) ? ci : 0;
                        message = m;
                        reference.Fixer("Erreur", code.Value.ToString(CultureInfo.InvariantCulture) + " (" + message + ")");   // FDDA 17705
                    }
                    await using (var maj = new SqlCommand("""
                        UPDATE v2.DEMAT_PJ_CONTROLE SET DMCTLPJ_ETAT_TRAITEMENT = @etat, DMCTLPJ_CODE_ERREUR = @code, DMCTLPJ_MESSAGE_ERREUR = LEFT(@message, 2048),
                               DMCTLPJ_RESULTAT = @resultat, DMCTLPJ_DATE_TRAITEMENT = @le
                        WHERE DMCTLPJ_ID_DMCTLPJ = @id;
                        """, baseGreffe, tx))
                    {
                        maj.Parameters.Add(new SqlParameter("@etat", SqlDbType.VarChar, 2) { Value = etat });
                        maj.Parameters.Add(new SqlParameter("@code", SqlDbType.Int) { Value = (object?)code ?? DBNull.Value });
                        maj.Parameters.Add(new SqlParameter("@message", SqlDbType.VarChar, -1) { Value = (object?)message ?? DBNull.Value });
                        maj.Parameters.Add(new SqlParameter("@resultat", SqlDbType.VarChar, -1) { Value = texte });
                        maj.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = le });
                        maj.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idControle! });
                        await maj.ExecuteNonQueryAsync(ct);
                    }
                    await tx.CommitAsync(ct);
                }
            }
            catch (SqlException e)
            {
                await tx.RollbackAsync(CancellationToken.None);
                (etatFlux, erreur) = (EtatsFluxEntrant.ErreurIntegration, e.Message + "\r\n\r\n" + e.StackTrace);
                erreurs.Add($"EdiDematPjControleEdiEntrant.IntegrerRig : flux {f.Id} : {e.Message}");
            }
        }
        try
        {
            await FluxEntrants.FinirFluxAsync(commune, f.Id, etatFlux, null, reference.ToString(), erreur, le, ct);
            return true;
        }
        catch (SqlException e)
        {
            erreurs.Add($"EdiDematPjControleEdiEntrant.IntegrerRig : le flux entrant {f.Id} n'a pas pu être noté : {e.Message}");
            return false;
        }
    }

    private sealed record ControleLu(bool LiasseTrouvee, string? NumDemande, string? NomDemande, string? TypeCrefo);

    /// <summary>La ligne DEMAT_PJ_CONTROLE, la liasse controlee (DEMAT_LIASSE_CFE) et sa demande, et le type de la piece (DEMAT_CREFO_PJ).</summary>
    private static async Task<ControleLu?> ControleAsync(SqlConnection baseGreffe, SqlTransaction tx, int? idControle, CancellationToken ct)
    {
        if (idControle is null) return null;
        await using var cmd = new SqlCommand("""
            SELECT l.DMTLCF_ID_DMTLCF, m.DMND_NUM_DEMANDE, m.DMND_NOM, p.DMCOPJ_TYPE_PJ_CREFO, m.DMND_ID_DMND
            FROM v2.DEMAT_PJ_CONTROLE AS c
            LEFT JOIN v2.DEMAT_LIASSE_CFE AS l ON l.DMTLCF_ID_DMTLCF = c.DMCTLPJ_ID_DEMAT
            LEFT JOIN v2.DEMANDE AS m ON m.DMND_ID_DMND = l.DMTLCF_ID_DMND
            LEFT JOIN v2.DEMAT_CREFO_PJ AS p ON p.DMCOPJ_ID_DMCOPJ = c.DMCTLPJ_ID_DMCOPJ
            WHERE c.DMCTLPJ_ID_DMCTLPJ = @id;
            """, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idControle.Value });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string? T(int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);
        // DBString.Valeur de la V2 rend « » pour NULL : une demande sans nom s'ecrit « NomDemande= ».
        return new ControleLu(!r.IsDBNull(0), r.IsDBNull(4) ? null : T(1) ?? "", r.IsDBNull(4) ? null : T(2) ?? "", r.IsDBNull(3) ? null : T(3));
    }

    /// <summary>
    /// GetTauxExactitude de la V2 (DematPjControle.cs:447-484, FDDA 17958), au type pres : float pour les taux, arrondi au pair le plus proche
    /// (Math.Round). La date de cloture est ignoree ; « Ignoré » (0) et « En aveugle » (5) ne comptent pas. Une similitude absente fait
    /// lever la V2 (cast d'un int? null) : -1. Aucune similitude : 0/0 = NaN.
    /// </summary>
    public static double TauxExactitude(JsonObject reponse)
    {
        float identique = 0, proche = 0;
        var similitudes = 0;
        if (reponse["donneesExtraites"] is not JsonArray donnees) return -1d;
        foreach (var d in donnees.OfType<JsonObject>())
        {
            if (Texte(d["donneeAExtraire"]) == "DateClotureExercice") continue;
            similitudes++;
            if (d["similitudeTrouvee"] is not JsonValue v || !v.TryGetValue<int>(out var trouvee)) return -1d;
            switch (trouvee)
            {
                case 0 or 5: similitudes--; break;   // « Ignoré », « En aveugle » ; une similitude attendue « Aucune » (0) est aussi « Ignoré »
                case 1: identique++; break;
                case 2: proche++; break;
            }
        }
        var tauxIdentique = identique / similitudes * 100;
        var tauxProche = proche / similitudes * 100;
        var incidenceProche = 50 * (tauxProche / 100);
        return Math.Round((double)tauxIdentique, 0) + Math.Round((double)incidenceProche, 0);
    }

    /// <summary>double.ToString() sur le poste de la V2 (.NET Framework, francais) : NaN s'y ecrit « Non numérique » (relu dans EDI_GREFFE_2024).</summary>
    public static string TexteTaux(double taux) => double.IsNaN(taux) ? "Non numérique" : taux.ToString(CultureInfo.GetCultureInfo("fr-FR"));

    /// <summary>AmiJson.FormatJson (Outils\AmiDLL\AmiSystem\AmiJson.cs:43-94) puis RemoveEmptyLines (AmiString.cs:1209-1213, lignes jointes par « \n »).</summary>
    public static string FormatJson(string json)
    {
        const string Indentation = "    ";
        var indent = 0;
        var entreGuillemets = false;
        var sb = new StringBuilder();
        for (var i = 0; i < json.Length; i++)
        {
            var ch = json[i];
            switch (ch)
            {
                case '{' or '[':
                    sb.Append(ch);
                    if (!entreGuillemets) { sb.Append("\r\n"); for (var k = 0; k < indent + 1; k++) sb.Append(Indentation); indent++; }
                    break;
                case '}' or ']':
                    if (!entreGuillemets) { sb.Append("\r\n"); indent--; for (var k = 0; k < indent; k++) sb.Append(Indentation); }
                    sb.Append(ch);
                    break;
                case '"':
                    sb.Append(ch);
                    var echappe = false;
                    var j = i;
                    while (j > 0 && json[--j] == '\\') echappe = !echappe;
                    if (!echappe) entreGuillemets = !entreGuillemets;
                    break;
                case ',':
                    sb.Append(ch);
                    if (!entreGuillemets) { sb.Append("\r\n"); for (var k = 0; k < indent; k++) sb.Append(Indentation); }
                    break;
                case ':':
                    sb.Append(ch);
                    if (!entreGuillemets) sb.Append(' ');
                    break;
                default:
                    sb.Append(ch);
                    break;
            }
        }
        var texte = sb.ToString();
        return texte.Length == 0 ? texte
            : string.Join("\n", texte.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Where(l => !string.IsNullOrWhiteSpace(l)));
    }

    private static string Utf8(byte[] octets) => new UTF8Encoding(false).GetString(octets).TrimStart('\uFEFF');

    private static JsonObject? Lire(string texte) => Lire(texte, out _);

    private static JsonObject? Lire(string texte, out string? erreur)
    {
        erreur = null;
        try { return JsonNode.Parse(texte) as JsonObject; }
        catch (JsonException e) { erreur = e.Message; return null; }
    }

    private static string? Texte(JsonNode? n) => n is JsonValue v ? (v.TryGetValue<string>(out var s) ? s : v.ToJsonString()) : null;
}
