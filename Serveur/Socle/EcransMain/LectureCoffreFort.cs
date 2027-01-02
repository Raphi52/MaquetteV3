using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Coffre-fort » (PROC_COFFRE_FORT, web/src/ecrans/EcranCoffreFort.tsx) : l'HISTORIQUE des dépôts au coffre-fort électronique,
/// lu dans la base V3 du greffe (v2.DEMAT_CFEC, recopiée, la liste fermée DEMAT_ETAT, pcol.MandataireNomme). LECTURE SEULE (LectureV2). Plan
/// « RIG v3 100 % fonctionnel », lot 20, 27/11/2026, marche du lot 17.
///
/// SOURCE (ancien RIG) : D:\RigApplication\Source\RIG\DLL\Processus\PROC_COFFRE_FORT\Historique\Recherche.
///   - La REQUETE (OPE_RECHERCHE_HISTORIQUE.cs:79-83) : DEMAT_CFEC JOIN DEMAT_ETAT (CFEC_ETAT = R_DEMATETAT_VALEUR : un dépôt d'un
///     état inconnu n'est pas montré), LEFT JOIN MANDATAIRE_PC (CFEC_ID_DESTINATAIRE) ; à l'ouverture, aucun critère (entité,
///     date de traitement, audience, destinataire : :84-152, ils restent les filtres de l'écran, sur place).
///   - ORDRE : CFEC_DATE_TRAITEMENT_RIG, CFEC_DATE_ACCUSE_RECEPTION, CFEC_DATE_DEPOT, CFEC_DATE_RECEPTION_AR, CFEC_DATE_LECTURE
///     (:155) ; la V2 n'en montre que les premières (nbMaxHisto, OPE_RESULTAT_HISTORIQUE.cs:288-292) et dit « n résultat(s) sur N ».
///     La V3 lit le même ordre À L'ENVERS (31/12/2026) : au-delà du plafond, la V2 montrait les dépôts de 2015 et cachait ceux du jour.
///   - Les COLONNES (OPE_RESULTAT_HISTORIQUE.cs:293-360) : Détail Id. = CFEC_ID_CFEC ; Numéro instance = CFEC_NUM_ENTITE ; Etat =
///     CFEC_ETAT + « - libellé » ou « - erreur » ; Nature doc = CFEC_NATURE_DOC ; Date avis de dépôt coffre = CFEC_DATE_DEPOT ;
///     Date AR destinataire = CFEC_DATE_ACCUSE_RECEPTION ; Date lecture destinataire = CFEC_DATE_LECTURE ; Date traitement RIG =
///     CFEC_DATE_TRAITEMENT_RIG ; Date AR Infogreffe = CFEC_DATE_RECEPTION_AR ; Nom du document = CFEC_NOM_DOCUMENT_DS_COFFRE ;
///     DestWord = type de destinataire et abrégé du mandataire (:82). La couleur (:356-358) : état 8 ou 9 en rouge, 3 ou 4 en vert,
///     sans date de dépôt en orange.
///   - « Date envoi infogreffe » (:347-351) et l'historique des envois : la base commune (edi.FluxSortant, edi.FichierSortant,
///     edi.Transport), où le service du coffre-fort (Echanges/CoffreFortDepots.cs) les écrit ; un envoi de RIG v2 n'y est pas, sa date reste vide.
///   - Le nom d'une institution (GetNomDestinataire) : v2.DESTINATAIRE_INSTITUTIONNEL, par le type de destinataire.
/// La liste « À transmettre » : TransmissionCoffreFort.cs.
/// </summary>
public static class LectureCoffreFort
{
    /// <summary>Au plus autant de dépôts (le plafond des écrans faits main).</summary>
    public const int Plafond = RoutesEcransMain.Plafond;

    private static readonly string Requete = $"""
        SELECT TOP (@plafond) c.CFEC_ID_CFEC, c.CFEC_NUM_ENTITE, c.CFEC_TYPE_ENTITE, c.CFEC_NATURE_DOC, c.CFEC_TYPE_DE_DESTINATAIRE,
               m.Abrege AS MNDPC_ABREGE, ISNULL(m.Denomination, n.DTINS_LIBELLE) AS MNDPC_NOM, ISNULL(m.NomCoffre, n.DTINS_NOM_COFFRE) AS NomCoffre, c.CFEC_ETAT, et.Libelle AS EtatLibelle, c.CFEC_ERREUR, c.CFEC_NOM_DOCUMENT_DS_COFFRE,
               c.CFEC_IDENTIFIANT_DEPOT, c.CFEC_DATE_TRAITEMENT_RIG, c.CFEC_DATE_RECEPTION_AR, c.CFEC_DATE_DEPOT,
               c.CFEC_DATE_ACCUSE_RECEPTION, c.CFEC_DATE_LECTURE, COUNT(*) OVER () AS Total
        FROM v2.DEMAT_CFEC AS c
        INNER JOIN {ListeDeCodes.Fermees["DEMAT_ETAT"]} AS et ON c.CFEC_ETAT = et.Code
        LEFT JOIN pcol.MandataireNomme AS m ON c.CFEC_ID_DESTINATAIRE = m.Id
        LEFT JOIN v2.DESTINATAIRE_INSTITUTIONNEL AS n ON ISNULL(c.CFEC_ID_DESTINATAIRE, 0) = 0 AND n.DTINS_CODE = c.CFEC_TYPE_DE_DESTINATAIRE
        ORDER BY c.CFEC_DATE_TRAITEMENT_RIG DESC, c.CFEC_DATE_ACCUSE_RECEPTION DESC, c.CFEC_DATE_DEPOT DESC, c.CFEC_DATE_RECEPTION_AR DESC, c.CFEC_DATE_LECTURE DESC,
                 c.CFEC_ID_CFEC DESC
        """;

    /// <summary>Les dépôts de l'historique, au plus <paramref name="plafond"/>.</summary>
    public static async Task<DepotsCoffreLus> LireAsync(SqlConnection baseGreffe, CancellationToken ct, int plafond = Plafond)
    {
        var lignes = new List<DepotCoffreLu>();
        var total = 0;
        await using var r = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond });
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], CultureInfo.InvariantCulture);
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            lignes.Add(new DepotCoffreLu(Convert.ToInt32(r["CFEC_ID_CFEC"], CultureInfo.InvariantCulture), T("CFEC_NUM_ENTITE"),
                T("CFEC_TYPE_ENTITE"), T("CFEC_NATURE_DOC"), T("CFEC_TYPE_DE_DESTINATAIRE"), T("MNDPC_ABREGE"), T("MNDPC_NOM"),
                T("CFEC_ETAT"), T("EtatLibelle"), T("CFEC_ERREUR"), T("CFEC_NOM_DOCUMENT_DS_COFFRE"), T("CFEC_IDENTIFIANT_DEPOT"),
                FormeLigne.DateDe(r, "CFEC_DATE_TRAITEMENT_RIG"), FormeLigne.DateDe(r, "CFEC_DATE_RECEPTION_AR"), FormeLigne.DateDe(r, "CFEC_DATE_DEPOT"),
                FormeLigne.DateDe(r, "CFEC_DATE_ACCUSE_RECEPTION"), FormeLigne.DateDe(r, "CFEC_DATE_LECTURE")) { Coffre = T("NomCoffre") });
        }
        return new DepotsCoffreLus([.. lignes], total);
    }

    private const string RequeteEnvois = """
        SELECT f.RigId, f.CreeLe, x.Nom, t.DeposeLe, COALESCE(f.Erreur, x.Erreur) AS Erreur
        FROM edi.FluxSortant AS f LEFT JOIN edi.FichierSortant AS x ON x.Id = f.IdFichier LEFT JOIN edi.Transport AS t ON t.IdFichier = x.Id
        WHERE f.CodeEdi = @edi AND f.CodeGreffe = @greffe AND f.Etat <> 0 AND f.RigId IN (SELECT CONVERT(int, value) FROM OPENJSON(@ids))
        ORDER BY f.Id DESC
        """;

    /// <summary>Les dépôts <paramref name="lus"/> avec leurs envois, lus dans la base commune (un envoi annulé, état 0, n'est pas compté : OPE_RESULTAT_HISTORIQUE.cs:319-324).</summary>
    public static async Task<DepotsCoffreLus> AvecEnvoisAsync(DepotsCoffreLus lus, SqlConnection commune, string greffe, CancellationToken ct)
    {
        if (lus.Lignes.Length == 0) return lus;
        var envois = new List<(int Depot, EnvoiDepotCoffre Envoi)>();
        await using (var r = await LectureV2.LireAsync(commune, RequeteEnvois, ct, new SqlParameter("@edi", DepotsCoffreFort.CodeEnvoi), new SqlParameter("@greffe", greffe),
                         new SqlParameter("@ids", JsonSerializer.Serialize(lus.Lignes.Select(l => l.Id)))))
            while (await r.ReadAsync(ct))
                envois.Add((Convert.ToInt32(r["RigId"], CultureInfo.InvariantCulture), new(Convert.ToDateTime(r["CreeLe"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Nom").Trim(),
                    FormeLigne.DateDe(r, "DeposeLe"), FormeLigne.Texte(r, "Erreur").Trim())));
        var parDepot = envois.ToLookup(e => e.Depot, e => e.Envoi);
        return lus with { Lignes = [.. lus.Lignes.Select(l => l with { Envois = [.. parDepot[l.Id]] })] };
    }
}
