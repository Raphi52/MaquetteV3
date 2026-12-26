using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LA REPONSE DU CASIER JUDICIAIRE AU DOSSIER NUMERIQUE (lot 40 du plan-9ec7f16d, 25/12/2026) : la nouveaute de RIG v2 2026.6.5. Chaque reponse connue (0 : neant, 1 : a communiquer au juge) devient un
// document en annexe de la formalite ; les trois listes imprimees du retour ne le sont plus. Une demande rejetee porte desormais ses motifs en clair (rcs.DemandeCasier.LibelleRejet), sa liste a disparu.
//
// SOURCE (RIG v2 2026.6.5) : Edi\DLL\EdiMetier\EdiCasierJudiciaire\CasierJudiciaireEdiEntrant.cs.
//   - agent commercial (IRAC) sans casier : UN document par casier, « Retour casier <identite> (néant) » (_DeposerCasierNeantAC) ;
//   - tout le reste : UN document par formalite, une page par casier, « Retours casiers » (_DeposerReponsesGroupeesEnGed) ;
//   - formalite pas encore inscrite (_DeterminerTraitementDocument) : demande encore ouverte, la reponse est enregistree et le document attend le passage suivant ; demande close, aucun document ;
//   - pas de passage CFE : le flux passe en erreur ; depot rate (Word, PDF, base) : rien n'est classe, le flux reste a integrer et l'essai recommence au passage suivant.
// LE DOCUMENT : le bulletin ACSCJN_1_IMP du greffe (FluxEditionsRcs), fabrique par ModelesLotUn, converti par Word puis Aspose comme les recommandes (CourrierLrar.cs) ; sans eux sur le serveur, rien n'est
//   classe et le journal le dit. LE RANGEMENT : ArchivageDepotsRecus.RangerPdfAsync, comme toute piece recue ; l'annexe est celle que « Pièces » du dossier lit (EcransMain\LecturePiecesDossier.cs).
// Compare au code de RIG v2 compile tel quel et a ce qu'il a vraiment classe : tests\EchangesCheck\CasierDossierNumerique.cs.
// ECARTS : le nom de l'auteur d'une annexe est l'agent de l'EDI ; le geste « redeposer » d'EdiAdmin (outil d'Amitel, hors du greffe) n'est pas repris ; une naissance inconnue reste vide (RIG v2 : 01/01/1800).
// ============================================================

/// <summary>Le document d'une reponse prete a classer : ses octets d'abord, sa conversion en PDF ensuite.</summary>
internal delegate Task<byte[]> ConversionPdf(byte[] document, CancellationToken ct);

internal static class CasierDossierNumerique
{
    internal const string Source = "EdiCasierJudiciaire", Bulletin = "ACSCJN_1_IMP", Reference = "PASSAGE_CFE_GED_ANNEXES.PSSDT_VIDI_GUID";

    /// <summary>« Retours casiers » : le document commun aux casiers d'une formalite.</summary>
    internal const string LibelleGroupe = "Retours casiers";

    private const string ReferencePiece = "GuidReponseB2", Differe = "DepotDiffere";

    internal enum Sort { ADeposer, ADifferer, AucunDocument }

    /// <summary>Un casier et sa formalite : l'action, le passage CFE et l'action RCS que ce passage designe, la demande de la formalite.</summary>
    internal sealed record Casier(int Id, Guid? Guid, int? Action, bool ActionInscrite, int? DossierAction, string GestionAction, int? Passage, bool PassageInscrit, int? DossierPassage, string Gestion, string NumeroLiaison,
                                  DateTime? DateFormalite, string? EtatDemande, string LibelleEtat)
    {
        /// <summary>_DeterminerTraitementDocument : « O » refusee, « T » terminee, « X » supprimee ; sans action ni demande, le chemin normal, qui dit l'anomalie.</summary>
        public Sort Sort => Action is null || ActionInscrite || EtatDemande is null ? Sort.ADeposer : EtatDemande is "O" or "T" or "X" ? Sort.AucunDocument : Sort.ADifferer;

        /// <summary>Ce qui empechera toujours le classement ; null : rien.</summary>
        public string? Empechement => Passage is null ? "sans passage CFE : dépôt au dossier numérique impossible" : !PassageInscrit ? "passage CFE sans inscription au registre : dépôt au dossier numérique impossible" : null;
    }

    internal static async Task<Casier?> LireAsync(SqlConnection baseGreffe, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT c.GuidReponse, a.Id, i.Id, a.IdDossier, da.NumeroGestion, p.Id, pi.Id, pa.IdDossier, dp.NumeroGestion, ISNULL(NULLIF(p.NumeroLiaison, ''), p.AncienNumeroLiaison), pi.DateFormalite, m.Etat, ISNULL(e.R_ETATDEMAND_LIBELLE_ECRAN, m.Etat)
            FROM rcs.DemandeCasier AS c
            LEFT JOIN rcs.Action AS a ON a.Id = c.IdAction LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre LEFT JOIN rcs.Dossier AS da ON da.Id = a.IdDossier
            LEFT JOIN rcs.PassageCfe AS p ON p.Id = a.IdPassageCfe
            OUTER APPLY (SELECT TOP (1) x.IdDossier, x.IdInscriptionRegistre FROM rcs.Action AS x WHERE x.IdPassageCfe = p.Id ORDER BY x.Id) AS pa
            LEFT JOIN rcs.InscriptionRegistre AS pi ON pi.Id = pa.IdInscriptionRegistre LEFT JOIN rcs.Dossier AS dp ON dp.Id = pa.IdDossier
            OUTER APPLY (SELECT TOP (1) RTRIM(d.DMND_ETAT_DEMANDE) AS Etat FROM v2.DEMANDE AS d WHERE d.DMND_ID_ACTRC = a.Id AND d.DMND_CODE_PROSS = a.CodeProcessus ORDER BY d.DMND_ID_DMND) AS m
            LEFT JOIN v2.ETAT_DEMANDE AS e ON e.R_ETATDEMAND_VALEUR = m.Etat
            WHERE c.Id = @id
            """, baseGreffe);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string T(int n) => r.IsDBNull(n) ? "" : r.GetString(n).Trim();
        return new Casier(id, r[0] as Guid?, r[1] as int?, !r.IsDBNull(2), r[3] as int?, T(4), r[5] as int?, !r.IsDBNull(6), r[7] as int?, T(8), T(9), r[10] as DateTime?, r[11] as string, T(12));
    }

    /// <summary>Une reponse prete : son flux recu, ses champs, son casier, la reference du flux.</summary>
    internal sealed record Reponse(FluxEntrantAIntegrer Flux, Dictionary<string, string> Champs, Casier Casier, References References)
    {
        public bool AuJuge => Champs["Reponse"] == "1";
    }

    /// <summary>Classe le document commun a <paramref name="reponses"/> (une seule pour un agent commercial) et finit leurs flux. Leve une exception si le document n'est pas classe : les flux restent a integrer.</summary>
    internal static async Task DeposerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, IReadOnlyList<Reponse> reponses, string libelle, Func<DateTime> maintenant, ConversionPdf enPdf, CancellationToken ct)
    {
        // Word travaille hors de toute transaction. La piece de chaque flux ne porte que son casier ; seul de sa formalite, c'est le document classe.
        var pieces = new List<byte[]>();
        foreach (var r in reponses) pieces.Add(await FabriquerAsync(baseGreffe, greffe, [r], enPdf, ct));
        var document = reponses.Count == 1 ? pieces[0] : await FabriquerAsync(baseGreffe, greffe, reponses, enPdf, ct);

        var (premier, le) = (reponses[0].Casier, maintenant());
        Guid guid;
        await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
        {
            var g = MessagesExtelia.Geste(baseGreffe, tx, le, new Numerotation.Compteur.DistributeurNumeros());
            // Deja classe : la meme annexe montre le nouveau document (« rejeu = ecraser »).
            int? annexe = null;
            if (premier.Guid is { } ancien)
                await using (var r = await g.LireAsync("SELECT TOP (1) PSSDT_ID_PSSDT FROM v2.PASSAGE_CFE_GED_ANNEXES WHERE PSSDT_VIDI_GUID = @g ORDER BY PSSDT_ID_PSSDT", ct, new SqlParameter("@g", ancien)))
                    if (await r.ReadAsync(ct)) annexe = r.GetInt32(0);
            annexe ??= await g.InsererAsync("v2.PASSAGE_CFE_GED_ANNEXES", "PSSDT_ID_PSSDT", new Dictionary<string, object?>
            {
                ["PSSDT_ID_PSSCF"] = premier.Passage, ["PSSDT_LIBELLE_PIECE"] = libelle.Length > 256 ? libelle[..256] : libelle, ["PSSDT_IS_DEMAT"] = false, ["PSSDT_NOM_UTILISATEUR_CREATION"] = g.Agent.CompteWindows,
                ["PSSDT_DATE_CREATION"] = le, ["PSSDT_DATE_PIECE"] = le, ["PSSDT_VIDI_SOURCE"] = Source,
            }, ct);
            var piece = await ArchivageDepotsRecus.RangerPdfAsync(g, document, ArchivageDepotsRecus.BaseFormalite, libelle, Reference, annexe.Value, premier.DossierPassage, le, ct);
            guid = piece.Guid;
            await g.EcrireAsync("UPDATE v2.PASSAGE_CFE_GED_ANNEXES SET PSSDT_VIDI_GUID = @guid, PSSDT_VIDI_DATE_ARCHIVAGE = @le, PSSDT_VIDI_EXTENTION = '.pdf', PSSDT_VIDI_TAILLE_DOC = @taille, PSSDT_VIDI_NB_PAGE = @pages WHERE PSSDT_ID_PSSDT = @id", ct,
                new SqlParameter("@guid", guid), new SqlParameter("@le", le), new SqlParameter("@taille", piece.Taille), new SqlParameter("@pages", piece.Pages), new SqlParameter("@id", annexe.Value));
            foreach (var r in reponses) await g.EcrireAsync("UPDATE rcs.DemandeCasier SET GuidReponse = @guid WHERE Id = @id", ct, new SqlParameter("@guid", guid), new SqlParameter("@id", r.Casier.Id));
            await tx.CommitAsync(ct);
        }

        // Coupe entre les deux bases : les flux restent a integrer, et l'annexe deja la sera remplacee.
        await using var edi = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        for (var n = 0; n < reponses.Count; n++)
        {
            var r = reponses[n];
            await using (var cmd = new SqlCommand("DELETE FROM edi.PieceJointeEntrant WHERE IdFlux = @id", commune, edi))
            {
                cmd.Parameters.AddWithValue("@id", r.Flux.Id);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            await FluxEntrants.AjouterPieceAsync(commune, edi, r.Flux.Id, $"Retour casier ({(r.AuJuge ? "à communiquer juge" : "néant")}).pdf", "PDF", ReferencePiece, pieces[n], le, ct);
            var references = r.References.Avec(("NumDossier", r.Casier.Gestion), ("NumLiaison", r.Casier.NumeroLiaison), (ReferencePiece, guid.ToString()), ("Reponse", Dit(r.AuJuge)), (Differe, ""));
            await FluxEntrants.FinirFluxAsync(commune, r.Flux.Id, EtatsFluxEntrant.Integre, r.Flux.RigId, references.ToString(), null, le, ct, edi);
        }
        await edi.CommitAsync(ct);
    }

    internal static string Dit(bool auJuge) => auJuge ? "A communiquer juge" : "Néant";

    /// <summary>« Depot differe » : la reponse est enregistree, le document attend l'inscription ; le flux reste a integrer.</summary>
    internal static Task DiffererAsync(SqlConnection commune, Reponse r, CancellationToken ct)
        => FluxEntrants.ModifierFluxAsync(commune, null, r.Flux.Id, null, r.References.Avec((Differe, r.Casier.LibelleEtat)).ToString(), null, ct);

    private static async Task<byte[]> FabriquerAsync(SqlConnection baseGreffe, string greffe, IReadOnlyList<Reponse> reponses, ConversionPdf enPdf, CancellationToken ct)
    {
        var modele = await ModelesLotUn.ModeleAsync(baseGreffe, Bulletin, ct) ?? throw new InvalidOperationException($"le modèle {Bulletin} du greffe n'est pas repris dans la base (edi.ModeleLotUn)");
        var flux = await FluxEditionsRcs.BulletinsCasierAsync(baseGreffe, greffe, [.. reponses.Select(r => (r.Casier.Id, (IReadOnlyDictionary<string, string>)r.Champs))], ct);
        var (octets, _) = await ModelesLotUn.FabriquerAsync(baseGreffe, modele, new ModelesLotUn.Edition(0, 0, Bulletin, LibelleGroupe, "", "", null, "", null), flux, reponses[0].Flux.CreeLe, ct);
        return await enPdf(octets, ct);
    }

    /// <summary>Le document de RIG v2 passe par Word, puis Aspose ; un modele .docx, par Aspose seul.</summary>
    internal static async Task<byte[]> EnPdfAsync(byte[] document, CancellationToken ct)
        => await CourrierLrar.PdfAsync(document.AsSpan().StartsWith("PK"u8) ? await CourrierLrar.DocxEnDocAsync(document, ct) : await CourrierLrar.ConvertirDocAsync(document, ct), ct);
}

/// <summary>Les references d'un flux de casier (ListeParametre de RIG v2) : « Motif=IRC;Identite=…;NumDossier=… », dans l'ordre ou elles sont posees.</summary>
internal sealed class References
{
    private readonly List<(string Cle, string Valeur)> _valeurs = [];

    public References(string? texte = null)
    {
        foreach (var morceau in (texte ?? "").Split(';').Select(m => m.Trim()))
            if (morceau.IndexOf('=', StringComparison.Ordinal) is > 0 and var i) Poser(morceau[..i], morceau[(i + 1)..]);
    }

    private void Poser(string cle, string valeur)
    {
        var i = _valeurs.FindIndex(v => string.Equals(v.Cle, cle, StringComparison.OrdinalIgnoreCase));
        if (i >= 0) _valeurs[i] = (_valeurs[i].Cle, valeur); else _valeurs.Add((cle, valeur));
    }

    public string this[string cle] => _valeurs.Find(v => string.Equals(v.Cle, cle, StringComparison.OrdinalIgnoreCase)).Valeur ?? "";

    /// <summary>Les memes, celles-ci posees ou ecrasees ; une valeur vide retire la sienne.</summary>
    public References Avec(params (string Cle, string? Valeur)[] ajouts)
    {
        var copie = new References(ToString());
        foreach (var (cle, valeur) in ajouts) copie.Poser(cle, valeur ?? "");
        copie._valeurs.RemoveAll(v => v.Valeur.Length == 0);
        return copie;
    }

    public override string ToString() => string.Join(";", _valeurs.Select(v => $"{v.Cle}={v.Valeur}"));
}
