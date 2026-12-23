using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Les lignes de « Dépôts reçus au coffre-fort » (PROC_DCOFFRE ; lot 7 du plan-9ec7f16d, 23/12/2026) : les documents à traiter (demande DCOFFRE qualifiée et sa fiche DEMAT_CFEC_AJMJ, comme la
/// grille de PROC_TRANSDOC), le plus ancien d'abord, puis les acceptés (V) et les refusés (O), le plus récent d'abord. Le geste : EcrivainDepotsCoffre.cs.
/// </summary>
public sealed class LecteurDepotsCoffre : ILecteurEcran
{
    public string Procedure => "PROC_DCOFFRE";

    private const string Requete = """
        SELECT TOP (@plafond) d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_ETAT_DEMANDE, d.DMND_DATE_CREATION, f.CFECAJ_NUMERO_AFF, f.CFECAJ_NOM_DEPOSANT, f.CFECAJ_DATE_DEPOT, f.CFECAJ_DATE_TRAITEMENT_RIG,
               t.CFECAJTD_LIBELLE_ECRAN, t.CFECAJTD_CODE_EVE_PRO, COUNT(*) OVER () AS Total
        FROM v2.DEMANDE AS d
        CROSS APPLY (SELECT TOP (1) x.* FROM v2.DEMAT_CFEC_AJMJ AS x WHERE x.CFECAJ_ID_DMND = d.DMND_ID_DMND ORDER BY x.CFECAJ_ID_CFECAJ) AS f
        LEFT JOIN v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT AS t ON t.CFECAJTD_VALEUR = f.CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT
        WHERE d.DMND_CODE_PROSS = 'DCOFFRE' AND d.DMND_ETAT_DEMANDE IN ('Q', 'V', 'O')
        ORDER BY CASE d.DMND_ETAT_DEMANDE WHEN 'Q' THEN 0 ELSE 1 END, CASE d.DMND_ETAT_DEMANDE WHEN 'Q' THEN d.DMND_DATE_CREATION END, d.DMND_DATE_CREATION DESC, d.DMND_ID_DMND
        """;

    /// <summary>Le document recu : la piece numerisee de sa fiche (CFECAJ_GUID_VIDIGED, DematCfecAjmj.FichierPdf) ; null si la demande n'en a pas, ou si la GED de la base V3 ne l'a pas.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection baseGreffe, string demande, CancellationToken ct)
    {
        string piece;
        await using (var r = await LectureV2.LireAsync(baseGreffe, """
            SELECT TOP (1) f.CFECAJ_GUID_VIDIGED FROM v2.DEMAT_CFEC_AJMJ AS f JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = f.CFECAJ_ID_DMND
            WHERE d.DMND_NUM_DEMANDE = @n AND d.DMND_CODE_PROSS = 'DCOFFRE' ORDER BY f.CFECAJ_ID_CFECAJ
            """, ct, new SqlParameter("@n", demande)))
            piece = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "CFECAJ_GUID_VIDIGED") : "";
        return Guid.TryParse(piece, out var guid) ? await PiecesNumerisees.DocumentAsync(baseGreffe, guid, ct) : null;
    }

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, r =>
        {
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            var (groupe, etat, faites) = T("DMND_ETAT_DEMANDE") switch
            {
                "V" => ("Traités", "Validee", new[] { 0, 1, 3 }), "O" => ("Traités", "Rejetee", new[] { 0 }), _ => ("À traiter", "AFaire", Array.Empty<int>()),
            };
            var affaire = EcrivainDepotsCoffre.NumeroPc(T("CFECAJ_NUMERO_AFF"));
            var saisies = new Dictionary<string, string> { [GesteEcran.Cle(DepotsPcV2.EtapeDocument, EcrivainDepotsCoffre.ChampDemande)] = T("DMND_NUM_DEMANDE") };
            if (affaire.Length > 0) saisies[GesteEcran.Cle(EcrivainDepotsEvenementPc.EtapeProcedure, EcrivainDepotsEvenementPc.ChampNumero)] = affaire;
            if (T("CFECAJTD_CODE_EVE_PRO") is { Length: > 0 } code) saisies[GesteEcran.Cle(EcrivainDepotsEvenementPc.EtapeEvenement, EcrivainDepotsEvenementPc.ChampCode)] = code;
            if (FormeLigne.DateDe(r, "CFECAJ_DATE_DEPOT") is { } depot) saisies[GesteEcran.Cle(DepotsPcV2.EtapeDocument, EcrivainDepotsCoffre.ChampDateDepot)] = depot.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return new LigneLue(T("DMND_NOM") is { Length: > 0 } nom ? nom : $"Demande {T("DMND_NUM_DEMANDE")}",
                FormeLigne.Joindre($"Demande {T("DMND_NUM_DEMANDE")}", affaire.Length > 0 ? $"procédure {affaire}" : null, T("CFECAJTD_LIBELLE_ECRAN"), T("CFECAJ_NOM_DEPOSANT") is { Length: > 0 } d ? $"déposé par {d}" : null,
                    $"reçu le {FormeLigne.Date(FormeLigne.DateDe(r, "DMND_DATE_CREATION"))}", etat switch { "Validee" => "accepté", "Rejetee" => "refusé", _ => null }),
                groupe, etat, faites) { Id = T("DMND_ID_DMND"), Saisies = etat == "AFaire" ? saisies : new Dictionary<string, string>() };
        }, ct, new SqlParameter("@plafond", plafond));
}
