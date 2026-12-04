using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Contrôle des scans » (PROC_CONTROLE_VIDIGED, web/src/ecrans/EcranControleVidiged.tsx) : « Actualiser » de RIG v2, lu dans les tables
/// communes de la base du greffe (commun.CONTROLE_VIDIGED et _EN_COURS, reprises de COMMUN_RIG) par LectureCommune.ControlesVidigedAsync
/// et ControlesEnCoursAsync. Lot 5 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026).
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_CONTROLE_VIDIGED\PROC\OPE_RESULTATS.cs :
///   - Actualiser (:58-75) : GetAllControlVidigedBD(greffes, bases) (ControleVidigedBD.cs:82-91), puis « Obsolète uniquement » =
///     CTRVD_INFO vide, sinon CTRVD_INFO renseigné (:63-68) ; autant de pages que 1 + total / Top (:72) ;
///   - _ActualiserResultats (:77-112) : la page montre les lignes de rang (page - 1) x Top à page x Top, et parmi elles, avec « Depuis »,
///     celles archivées APRES cette date (:89) ; le rang (Count) est celui de la liste filtrée (:91) ; la somme des tailles porte sur
///     toute la liste filtrée (:104), le badge « visibles / total résultats » (:108) ;
///   - les critères (OPE_CRITERES.cs) : les greffes cochés et les quatre bases DEPOT, FORMALITE, INSCRIPTION, REQUISITION (:51-56), Top
///     10 000 à l'ouverture (:36). Sans greffe coché, la V3 prend le greffe de la base (commun.Reprise) : RIG v2 n'ouvre l'écran que sur
///     les cases vides, et ne cherche rien sans greffe (GetControlVidigedBDList :101-103).
/// Les traitements en cours (CONTROLE_VIDIGED_EN_COURS) sont rendus à part : c'est là que « Poursuivre » reprend (SaveDernierTraite
/// :157-172) ; RIG v2 ne les montre pas, la V3 les montre pour que « Reprendre de zéro » se relise.
/// </summary>
public static class LectureControleVidiged
{
    /// <summary>Les bases VidiGED que RIG v2 propose au contrôle (OPE_CRITERES.cs:51-56).</summary>
    public static readonly string[] Bases = ["DEPOT", "FORMALITE", "INSCRIPTION", "REQUISITION"];

    /// <summary>« Actualiser » avec <paramref name="criteres"/> sur la base du greffe.</summary>
    public static async Task<ControlesVidigedLus> LireAsync(SqlConnection baseGreffe, CriteresControleVidiged criteres, CancellationToken ct)
    {
        var greffeV2 = await LectureCommune.GreffeAsync(baseGreffe, ct);
        var greffes = Liste(criteres.Greffes) is { Length: > 0 } choisis ? choisis : greffeV2 is null ? [] : [greffeV2];
        var bases = Liste(criteres.Bases) is { Length: > 0 } b ? b : Bases;
        var plafond = criteres.Plafond > 0 ? criteres.Plafond : 10000;

        var filtrees = (await LectureCommune.ControlesVidigedAsync(baseGreffe, greffes, bases, ct))
            .Where(l => criteres.ObsoleteUniquement ? string.IsNullOrEmpty(l.Texte("CTRVD_INFO")) : !string.IsNullOrEmpty(l.Texte("CTRVD_INFO")))
            .ToList();
        var pages = 1 + filtrees.Count / plafond;
        var page = Math.Clamp(criteres.Page, 1, pages);
        var lignes = filtrees
            .Select((l, rang) => (l, rang))
            .Where(x => x.rang >= (page - 1) * plafond && x.rang < page * plafond)
            .Where(x => criteres.Depuis is not { } depuis || x.l.Date("CTRVD_DATE_ARCHIVAGE") is { } archive && archive > depuis)
            .Select(x => new ControleVidigedLu(x.l.Entier("CTRVD_KEY_CTRVD")!.Value, x.rang + 1, (Guid)x.l["CTRVD_GUID"]!,
                x.l.Texte("CTRVD_GREFFE") ?? "", x.l.Texte("CTRVD_TYPE") ?? "", x.l.Texte("CTRVD_CD") ?? "", x.l.Entier("CTRVD_ID_CD")!.Value,
                x.l.Date("CTRVD_DATE")!.Value, x.l.Date("CTRVD_DATE_ARCHIVAGE"), x.l.Entier("CTRVD_TAILLE")!.Value, x.l.Texte("CTRVD_INFO") ?? ""))
            .ToArray();
        var somme = filtrees.Sum(l => (long)l.Entier("CTRVD_TAILLE")!.Value);

        var enCours = (await LectureCommune.ControlesEnCoursAsync(baseGreffe, greffes, ct))
            .Select(e => new ControleEnCoursLu(e.Entier("CTRVE_ID_CTRVE")!.Value, (Guid)e["CTRVE_GUID_BASE"]!, e.Texte("CTRVE_GREFFE") ?? "",
                e.Texte("CTRVE_TYPE") ?? "", e.Entier("CTRVE_ID_DERNIER_TRAITEMENT"), e.Texte("CTRVE_INFO") ?? ""))
            .ToArray();

        var connus = new SortedSet<string>(StringComparer.Ordinal);
        if (greffeV2 is not null) connus.Add(greffeV2);
        await using (var r = await LectureV2.LireAsync(baseGreffe, """
                         SELECT c.CTRVD_GREFFE FROM commun.CONTROLE_VIDIGED AS c WHERE c.CTRVD_GREFFE IS NOT NULL
                         UNION SELECT e.CTRVE_GREFFE FROM commun.CONTROLE_VIDIGED_EN_COURS AS e WHERE e.CTRVE_GREFFE IS NOT NULL
                         """, ct))
            while (await r.ReadAsync(ct)) connus.Add(r.GetString(0));

        return new ControlesVidigedLus(greffeV2, greffes, bases, lignes, filtrees.Count, pages, somme, enCours, [.. connus], Bases);
    }

    /// <summary>Les valeurs cochées, sans vide ni doublon.</summary>
    public static string[] Liste(IEnumerable<string>? valeurs)
        => (valeurs ?? []).Select(v => v.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
}
