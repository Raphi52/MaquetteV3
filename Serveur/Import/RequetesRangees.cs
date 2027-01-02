using System.Text.RegularExpressions;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Import;

/// <summary>
/// LES REQUETES SQL RANGEES DANS LES PARAMETRES D'UNE EDITION (lot 34 du plan-ed72ac5b). RIG v2 ecrit dans la demande d'edition (attribut SQL ou REQUETE_SQL de sa
/// liste de parametres) la requete que son service d'edition joue ; elle nomme ses tables (DEMANDE_EDITION, DEPOT_PC, PROCEDURE_COLLECTIVE...), que la base V3 n'a
/// plus. La V3 ne l'a jamais jouee : elle la reconnaissait, mot pour mot, et refaisait sa lecture. L'import garde donc ce qu'elle DIT, et non son texte :
///   - le bordereau d'une commande : « BORDEREAU_COMMANDE:numero », « BORDEREAU_NON_OPPOSITION:numero » (<see cref="DocumentsCommande"/>) ;
///   - la liste des editions d'un lot : « EDITIONS_DU_LOT » (<see cref="DocumentsCommande"/>) ;
///   - le bordereau des lettres recommandees d'un lot : « RECOMMANDES_DU_LOT » (<see cref="BordereauLrar"/>) ;
///   - les depots PC crees en masse : « DEPOTS_PC:'numero source', ... » (<see cref="ListeDepotsPc"/>) ;
///   - le registre des procedures collectives : « REGISTRE_PC:type|du|au|fonction|abrege » (<see cref="RegistreDesPc"/>) ;
///   - une autre requete (retouchee a la main, ou d'un etat que la V3 ne fabrique pas) : l'attribut reste, vide. La V3 ne la reconnaissait pas non plus.
/// Les gestes de la V3 ecrivent la meme forme. Le reste de la liste de parametres est repris au caractere pres.
/// </summary>
public static class RequetesRangees
{
    /// <summary>Un texte sans ses blancs, comme le SQL le compare (RIG v2 coupe ses requetes de plusieurs facons).</summary>
    private static string SansBlancs(string sql) => Regex.Replace(sql, @"\s+", "");

    private static string Texte(string s) => "N'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>Le type d'un registre des PC : la fin de sa requete, ses deux dates remplacees par « J » et la fin de mission d'un organe otee.</summary>
    private static string TypesDeRegistre => string.Join(" ", RegistreDesPc.Types.Select(t =>
    {
        var jour = new DateTime(1900, 1, 1);
        var requete = SansBlancs(RegistreDesPc.RequeteV2(new RegistreDesPc.Choix(t, jour, jour))).Replace("01/01/1900", "J", StringComparison.Ordinal);
        var fin = requete[requete.LastIndexOf("PRCLL_EXTERIEUR=0", StringComparison.Ordinal)..];
        return $"WHEN RIGHT(x.Registre, {fin.Length}) = {Texte(fin)} THEN {Texte(t)}";
    }));

    /// <summary>La liste de parametres <c>{0}</c>, sa requete remplacee par sa forme. Chaque palier est un agregat : SQL Server le calcule une fois, au lieu de recopier son
    /// expression dans le suivant (erreur 8632, « expression services limit »). Une liste sans requete, presque toutes, sort tout de suite.</summary>
    public static readonly Conversion EnForme = new("la requete SQL de RIG v2 devient ce qu'elle dit (RequetesRangees)", $$"""
        CASE WHEN {0} NOT LIKE N'% SQL="%' AND {0} NOT LIKE N'% REQUETE[_]SQL="%' THEN CONVERT(nvarchar(max), {0}) ELSE
        (SELECT CASE WHEN f.Forme IS NULL THEN p.Liste ELSE STUFF(p.Liste, d.Debut, l.Longueur, f.Forme) END
         FROM (SELECT MAX(u.Liste) AS Liste FROM (SELECT CONVERT(nvarchar(max), {0}) AS Liste) AS u) AS p
         CROSS APPLY (SELECT MAX(u.Debut) AS Debut FROM (SELECT CASE WHEN CHARINDEX(N' REQUETE_SQL="', p.Liste) > 0 THEN CHARINDEX(N' REQUETE_SQL="', p.Liste) + 14
                                  WHEN CHARINDEX(N' SQL="', p.Liste) > 0 THEN CHARINDEX(N' SQL="', p.Liste) + 6 END AS Debut) AS u) AS d
         CROSS APPLY (SELECT MAX(u.Longueur) AS Longueur FROM (SELECT CASE WHEN CHARINDEX(N'"', p.Liste, d.Debut) > d.Debut THEN CHARINDEX(N'"', p.Liste, d.Debut) - d.Debut END AS Longueur) AS u) AS l
         CROSS APPLY (SELECT MAX(u.Requete) AS Requete FROM (SELECT RTRIM(SUBSTRING(p.Liste, d.Debut, l.Longueur)) AS Requete) AS u) AS q
         CROSS APPLY (SELECT MAX(u.Net) AS Net, MAX(u.Suivi) AS Suivi, MAX(u.Du) AS Du FROM (SELECT REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(q.Requete, N'&#xA' + NCHAR(59), N''), N'&#xD' + NCHAR(59), N''), N'&#x9' + NCHAR(59), N''), N' ', N''), NCHAR(13), N''), NCHAR(10), N''), NCHAR(9), N'') AS Net,
                             RIGHT(q.Requete, NULLIF(CHARINDEX(N'''=)', REVERSE(q.Requete)), 0) - 1) AS Suivi,
                             PATINDEX(N'%''[0-9][0-9]/[0-9][0-9]/[0-9][0-9][0-9][0-9]'',103)%', q.Requete) AS Du) AS u) AS n
         CROSS APPLY (SELECT MAX(u.Commande) AS Commande, MAX(u.Premier) AS Premier, MAX(u.Dernier) AS Dernier, MAX(u.Organe) AS Organe FROM (SELECT LEFT(n.Suivi, NULLIF(LEN(n.Suivi), 0) - 1) AS Commande,
                             CASE WHEN n.Du > 0 THEN SUBSTRING(q.Requete, n.Du + 1, 10) END AS Premier,
                             CASE WHEN n.Du > 0 THEN SUBSTRING(q.Requete, n.Du + PATINDEX(N'%''[0-9][0-9]/[0-9][0-9]/[0-9][0-9][0-9][0-9]'',103)%', SUBSTRING(q.Requete, n.Du + 17, LEN(q.Requete))) + 17, 10) END AS Dernier,
                             CASE WHEN q.Requete LIKE N'%[_]ABREGE = ''%'' and %' THEN SUBSTRING(q.Requete, PATINDEX(N'%[_]ABREGE = ''%', q.Requete) + 11, LEN(q.Requete)) END AS Organe) AS u) AS c
         CROSS APPLY (SELECT MAX(u.Bordereau) AS Bordereau, MAX(u.Registre) AS Registre FROM (SELECT REPLACE(n.Net, CONCAT(N')=''', c.Commande, N''''), N')=''''') AS Bordereau,
                             REPLACE(REPLACE(REPLACE(REPLACE(n.Net, c.Premier, N'J'), c.Dernier, N'J'), N'andETJCM_FIN_MISSION=0', N''), N'andGRRPC_FIN_MISSION=0', N'') AS Registre) AS u) AS x
         CROSS APPLY (SELECT MAX(u.Type) AS Type FROM (SELECT CASE {{TypesDeRegistre}} END AS Type) AS u) AS r
         CROSS APPLY (SELECT CASE
             WHEN l.Longueur IS NULL OR q.Requete NOT LIKE N'%select%' THEN NULL
             WHEN x.Bordereau IN ({{Texte(SansBlancs(DocumentsCommande.RequeteBordereauV2("", false)))}},
                                  {{Texte(SansBlancs(DocumentsCommande.RequeteBordereauV2("", true)))}}) THEN {{Texte(DocumentsCommande.FormeBordereau)}} + c.Commande
             WHEN x.Bordereau = {{Texte(SansBlancs(DocumentsCommande.RequeteNonOppositionV2("")))}} THEN {{Texte(DocumentsCommande.FormeNonOpposition)}} + c.Commande
             WHEN n.Net = {{Texte(SansBlancs(DocumentsCommande.RequeteListeV2))}} THEN {{Texte(DocumentsCommande.FormeListe)}}
             WHEN n.Net LIKE N'SELECTDMNED_ID_DMNED,DMNED_DESIGNATION_DESTINATAIRE,%INNERJOINLRAR_INFOSON%' THEN N'RECOMMANDES_DU_LOT'
             WHEN n.Net LIKE N'select[[]DPTPC_DATE],[[]DPTPC_NUM_DEPOT],%where[[]DPTPC_NUMERO_SOURCE]in(%)'
                 THEN {{Texte(ListeDepotsPc.Forme)}} + REPLACE(RIGHT(q.Requete, CHARINDEX(N'(', REVERSE(q.Requete)) - 1), N')', N'')
             WHEN n.Net LIKE N'SELECTdistinct(PRCLL_ID_PRCLL),PRCLL_NUM_PC,%' AND r.Type IS NOT NULL
                 THEN CONCAT({{Texte(RegistreDesPc.FormeRangee)}}, r.Type, N'|', c.Premier, N'|', c.Dernier, N'|',
                             CASE WHEN n.Net LIKE N'%GRRPC[_]Fonction[_]PC=''RDC''OR%' THEN {{Texte(RegistreDesPc.FonctionMandataires)}}
                                  WHEN n.Net LIKE N'%[_]Fonction[_]PC=''%' THEN LEFT(SUBSTRING(n.Net, PATINDEX(N'%[_]Fonction[_]PC=''%', n.Net) + 14, 20), CHARINDEX(N'''', SUBSTRING(n.Net, PATINDEX(N'%[_]Fonction[_]PC=''%', n.Net) + 14, 20)) - 1) END,
                             N'|', REPLACE(LEFT(c.Organe, CHARINDEX(N''' and ', c.Organe) - 1), N'''''', N''''))
             ELSE N'' END AS Forme) AS f) END
        """);
}
