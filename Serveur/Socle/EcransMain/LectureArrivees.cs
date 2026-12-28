using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransMain.LectureDemandes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Arrivée du courrier » (PROC_ARRIVEE, web/src/ecrans/EcranArrivee.tsx) et « Télétransmissions » (PROC_TELETRANS,
/// EcranTeletransmission.tsx : les arrivees de mode EDI) : le courrier arrive au greffe, lu dans la base V3 du greffe
/// (v2.ARRIVEE, copie telle quelle, et rcs.Demande). LECTURE SEULE (LectureV2).
///
/// SOURCE (ancien RIG) : RIG v2 n'a PAS de liste des arrivees. PROC_ARRIVEE est la SAISIE d'une arrivee (proc_arrivee.md
/// :214-216 : une OPE_ARRIVEE, puis jusqu'a 99 OPE_DEMANDE) ; l'ecran de la V3 en liste les resultats avec les blocs de
/// criteres de cette saisie (OPE_ARRIVEE.Designer.cs, OPE_DEMANDE.Designer.cs). Ses filtres portent donc sur les colonnes
/// que la saisie ECRIT, et ce sont celles-ci qui sont citees :
///   numero ARRV_NUM_ARRIVEE (attribue par Arrivee, OPE_ARRIVEE.cs:27-34), date et heure ARRV_DATEHEURE et mode
///   ARRV_MODE_ARRIVEE (OPE_ARRIVEE.cs:58-75), expediteur ARRV_NOM, references ARRV_REFERENCES, case ARRV_CASE_COURRIER,
///   paiement joint ARRV_PAIEMENT_JOINT (table ARRIVEE de RIG_DEV) ; libelle du mode = MODE_ARRIVEE.R_MODEARRIVE_LIBELLE_ECRAN
///   (le combo RCS.ULT_COMBO_MODE_ARRIVEE) ;
///   la DEMANDE saisie pour l'arrivee : chaque demande est reliee a son arrivee par DMND_ID_ARRV (OPE_DEMANDE.cs:120-124) ;
///   une demande saisie a pour mere la demande de l'arrivee (DMND_ID_DMND_MERE, OPE_DEMANDE.cs:147) : la ligne montre la
///   premiere demande SAISIE (une fille), a defaut la demande de l'arrivee (une arrivee EDI n'a que la sienne). Son numero
///   DMND_NUM_DEMANDE, son type DMND_LIBELLE_ECRAN (la categorie choisie, OPE_DEMANDE.cs:220-259), l'utilisateur designe
///   DMND_ID_UTLST (OPE_DEMANDE.cs:149-153, fiche soc.Compte) ;
///   « Reste a numeriser » : une demande de l'arrivee a une ligne de dematerialisation (DEMAT_LIASSE_CFE ou DEMAT_DAS, creee
///   par _AddLigneDemat quand la case Numerisation est cochee, OPE_DEMANDE.cs:378-422) encore EN ATTENTE D'ARCHIVAGE en GED
///   (*_ARCHIVAGE_ETAT = '1', varchar(2) dans RIG_DEV ; eDematArchivageEtat.AttenteArchivage, Demat.cs:53-61 ; posee a la creation, Bug 16648, :393/:412) ;
///   « Attestation » : une demande de l'arrivee a une demande d'edition « Attestation provisoire de depot » (maquette
///   LOT2_ATTES_PROV, PROC_ARRIVEE.cs:82 ; DMNED_VALEUR_ID_SOURCE = l'id de la demande, proc_arrivee.md:117-123). La saisie d'un pli la
///   pose sur la DEMANDE D'ARRIVÉE, mère des demandes saisies (PROC_ARRIVEE.cs:84-92 : DMNED_ID_DMND et DMNED_VALEUR_ID_SOURCE = la mère,
///   DMNED_REFERENCE_DESTINATAIRE = le numéro de la demande saisie ; RIG_DEV, éditions 7029154 et 7029139 lues le 20/12/2026) : elle compte
///   aussi pour le pli de cette demande (TRA-005, lot 6 du plan-78e3a1ea ; sans ce second cas, aucun pli de RIG v2 ne montrait son attestation).
/// FILTRES (ceux de l'ecran, sur ces colonnes) : N arrivee ou N demande contient ; expediteur, references, case contient ;
/// mode egal ; date d'arrivee du..au (jours entiers) ; paiement joint ; reste a numeriser. ORDRE : la plus recente en tete.
/// </summary>
// fix-ok: cause mesurée (TRA-005, lot 6) -- l'attestation d'un pli de RIG v2 est sur la demande d'arrivée (RIG_DEV, éditions 7029154/7029139) ; le nom de la demande est lu pour le registre ; une contre-épreuve restaurée à l'identique.
public static class LectureArrivees
{
    /// <summary>Le mode d'une arrivee teletransmise (MODE_ARRIVEE « EDI », RIG_DEV).</summary>
    public const string ModeEdi = "EDI";

    private const string Trouvees = """
        SELECT x.ARRV_NUM_ARRIVEE, x.ARRV_DATEHEURE, x.ARRV_MODE_ARRIVEE, x.ARRV_NOM, x.ARRV_REFERENCES, x.ARRV_CASE_COURRIER,
               x.ARRV_PAIEMENT_JOINT, x.Total, m.Libelle AS ModeLibelle,
               dm.NumeroDemande, dm.LibelleEcran, dm.Nom AS NomDemande, u.Nom AS UtilisateurNom, u.Prenom AS UtilisateurPrenom,
               CASE WHEN EXISTS (SELECT 1 FROM rcs.Demande AS d2
                                 JOIN v2.DEMANDE_EDITION AS ed ON ed.DMNED_VALEUR_ID_SOURCE = CONVERT(varchar(12), d2.Id)
                                 WHERE d2.IdArrivee = x.ARRV_ID_ARRV AND ed.DMNED_CODE_MAQUETTE = 'LOT2_ATTES_PROV')
        {1}
                    THEN 1 ELSE 0 END AS Attestation,
               CASE WHEN {0} THEN 1 ELSE 0 END AS ANumeriser
        FROM (SELECT TOP (@plafond) a.ARRV_ID_ARRV, a.ARRV_NUM_ARRIVEE, a.ARRV_DATEHEURE, a.ARRV_MODE_ARRIVEE, a.ARRV_NOM,
                     a.ARRV_REFERENCES, a.ARRV_CASE_COURRIER, a.ARRV_PAIEMENT_JOINT, COUNT(*) OVER () AS Total
              FROM v2.ARRIVEE AS a
              WHERE 1 = 1
        """;

    private const string Affichage = """

              ORDER BY a.ARRV_DATEHEURE DESC, a.ARRV_ID_ARRV DESC) AS x
        LEFT JOIN rcs.ModeArrivee AS m ON m.Code = x.ARRV_MODE_ARRIVEE
        OUTER APPLY (SELECT TOP (1) d.NumeroDemande, d.LibelleEcran, d.Nom, d.IdCompte FROM rcs.DemandeLiee AS d
                     WHERE d.IdArrivee = x.ARRV_ID_ARRV
                     ORDER BY CASE WHEN d.IdDemandeMere IS NULL THEN 1 ELSE 0 END, d.Id) AS dm
        LEFT JOIN soc.Compte AS u ON u.Id = dm.IdCompte
        ORDER BY x.ARRV_DATEHEURE DESC, x.ARRV_ID_ARRV DESC
        """;

    /// <summary>L'attestation posee sur la demande d'arrivee, mere de la demande saisie (voir l'en-tete), quand DEMANDE_EDITION porte
    /// DMNED_ID_DMND et DMNED_REFERENCE_DESTINATAIRE (toute base de greffe ; une base de banc partielle peut ne pas les avoir).</summary>
    private const string AttestationSurLaMere = """
                      OR EXISTS (SELECT 1 FROM rcs.DemandeLiee AS d3
                                 JOIN v2.DEMANDE_EDITION AS ea ON ea.DMNED_ID_DMND = d3.IdDemandeMere AND ea.DMNED_REFERENCE_DESTINATAIRE = d3.NumeroDemande
                                 WHERE d3.IdArrivee = x.ARRV_ID_ARRV AND ea.DMNED_CODE_MAQUETTE = 'LOT2_ATTES_PROV')
        """;

    /// <summary>Une demande de l'arrivee {0} a une ligne de dematerialisation en attente d'archivage (Demat.cs:59-61).</summary>
    private const string EnAttenteDArchivage = """
        EXISTS (SELECT 1 FROM rcs.Demande AS dn WHERE dn.IdArrivee = {0}.ARRV_ID_ARRV AND (
                    EXISTS (SELECT 1 FROM v2.DEMAT_LIASSE_CFE AS l WHERE l.DMTLCF_ID_DMND = dn.Id AND l.DMTLCF_ARCHIVAGE_ETAT = '1')
                 OR EXISTS (SELECT 1 FROM v2.DEMAT_DAS AS s WHERE s.DMTDAS_ID_DMND = dn.Id AND s.DMTDAS_ARCHIVAGE_ETAT = '1')))
        """;

    /// <summary>Les arrivees qui repondent a <paramref name="r"/>, et la liste des modes d'arrivee.</summary>
    public static async Task<ArriveesLues> LireAsync(SqlConnection baseGreffe, RechercheArrivees r, CancellationToken ct)
    {
        var modes = new List<ModeArriveeLu>();
        await using (var lu = await LectureV2.LireAsync(baseGreffe,
                         "SELECT Code, Libelle FROM rcs.ModeArrivee ORDER BY Libelle", ct))
            while (await lu.ReadAsync(ct)) modes.Add(new ModeArriveeLu(Chaine(lu, "Code"), Chaine(lu, "Libelle")));

        // Les colonnes lues en plus par le lot 6 (attestation sur la mere) : presentes dans toute base de greffe, lues
        // seulement si la table les porte -- une base de banc partielle (jeux d'EcransMainBaseCheck, de la sonde PROC_ARRIVEE) ne les a pas.
        bool avecMere;
        await using (var lu = await LectureV2.LireAsync(baseGreffe, """
                         SELECT CASE WHEN COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_DMND') IS NOT NULL
                                      AND COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_REFERENCE_DESTINATAIRE') IS NOT NULL THEN 1 ELSE 0 END
                         """, ct))
        {
            await lu.ReadAsync(ct);
            avecMere = lu.GetInt32(0) == 1;
        }
        var sql = new StringBuilder(string.Format(CultureInfo.InvariantCulture, Trouvees, string.Format(CultureInfo.InvariantCulture, EnAttenteDArchivage, "x"),
            avecMere ? AttestationSurLaMere.TrimEnd() : ""));
        var p = new List<SqlParameter> { new("@plafond", SqlDbType.Int) { Value = Math.Clamp(r.Plafond, 1, RoutesEcransMain.Plafond) } };
        if (!string.IsNullOrWhiteSpace(r.Numero))
        {
            // Un seul ensemble, jamais « LIKE OR EXISTS (... LIKE) » : SQL Server relisait alors l'index des numeros de demande a chaque arrivee
            // (15 ms x 14 678 arrivees de la copie du 26/12/2026 : la recherche expirait ; 40 ms ainsi).
            sql.Append(" AND a.ARRV_ID_ARRV IN (SELECT n.ARRV_ID_ARRV FROM v2.ARRIVEE AS n WHERE n.ARRV_NUM_ARRIVEE LIKE @numero"
                       + " UNION SELECT dd.IdArrivee FROM rcs.Demande AS dd WHERE dd.NumeroDemande LIKE @numero)");
            p.Add(Texte("@numero", Contient(r.Numero)));
        }
        Contenant(sql, p, "a.ARRV_NOM", "@nom", r.Nom);
        Contenant(sql, p, "a.ARRV_REFERENCES", "@references", r.References);
        Contenant(sql, p, "a.ARRV_CASE_COURRIER", "@case", r.Case);
        if (!string.IsNullOrWhiteSpace(r.Mode))
        {
            sql.Append(" AND a.ARRV_MODE_ARRIVEE = @mode");
            p.Add(Texte("@mode", r.Mode.Trim()));
        }
        if (r.Du is { } du)
        {
            sql.Append(" AND a.ARRV_DATEHEURE >= @du");
            p.Add(new SqlParameter("@du", SqlDbType.DateTime) { Value = du.ToDateTime(TimeOnly.MinValue) });
        }
        if (r.Au is { } au)
        {
            sql.Append(" AND a.ARRV_DATEHEURE < @lendemainAu");
            p.Add(new SqlParameter("@lendemainAu", SqlDbType.DateTime) { Value = au.AddDays(1).ToDateTime(TimeOnly.MinValue) });
        }
        if (r.PaiementJoint) sql.Append(" AND a.ARRV_PAIEMENT_JOINT = 1");
        if (r.NonNumerise) sql.Append(" AND " + string.Format(CultureInfo.InvariantCulture, EnAttenteDArchivage, "a"));
        sql.Append(Affichage);

        var lignes = new List<ArriveeLue>();
        var total = 0;
        await using (var lu = await LectureV2.LireAsync(baseGreffe, sql.ToString(), ct, [.. p]))
        {
            while (await lu.ReadAsync(ct))
            {
                total = Convert.ToInt32(lu["Total"], CultureInfo.InvariantCulture);
                var mode = Chaine(lu, "ARRV_MODE_ARRIVEE");
                lignes.Add(new ArriveeLue(
                    Chaine(lu, "ARRV_NUM_ARRIVEE"), lu["ARRV_DATEHEURE"] as DateTime?, mode,
                    Chaine(lu, "ModeLibelle") is { Length: > 0 } libelle ? libelle : mode,
                    Chaine(lu, "ARRV_NOM"), Chaine(lu, "ARRV_REFERENCES"), Chaine(lu, "ARRV_CASE_COURRIER"), lu["ARRV_PAIEMENT_JOINT"] is true,
                    Chaine(lu, "NumeroDemande"), Chaine(lu, "LibelleEcran"),
                    string.Join(" ", new[] { Chaine(lu, "UtilisateurNom"), Chaine(lu, "UtilisateurPrenom") }.Where(m => m.Length > 0)),
                    Numerise: Convert.ToInt32(lu["ANumeriser"], CultureInfo.InvariantCulture) == 0,
                    Attestation: Convert.ToInt32(lu["Attestation"], CultureInfo.InvariantCulture) == 1) { NomDemande = Chaine(lu, "NomDemande") });
            }
        }
        return new ArriveesLues([.. lignes], total, lignes.Count(a => !a.Numerise), [.. modes]);
    }

    private static void Contenant(StringBuilder sql, List<SqlParameter> p, string colonne, string nom, string? valeur)
    {
        if (string.IsNullOrWhiteSpace(valeur)) return;
        sql.Append($" AND {colonne} LIKE {nom}");
        p.Add(Texte(nom, Contient(valeur)));
    }
}
