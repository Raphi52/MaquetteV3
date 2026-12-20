using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Retour de notification démat » (PROC_RNSURVDEMAT) : les lettres recommandees electroniques des surveillances revenues par La Poste et
/// pas encore validees dans RIG. La validation : EcrivainRetourNotificationDemat.cs. Lot 14 du plan-0b5d53ce (04/12/2026, conv-2360).
///
/// SOURCE (ancien RIG) : PROC_RETOURLRAR lance avec DEMAT_SURVEILLANCES=1 (PROCESSUS_ET_FONCTIONALITE de RIG_DEV, code RNSURVDEMAT ;
/// PROC_RETOURLRAR.cs:113-125 : seules les etapes des surveillances demat). Sa recherche, OPE_RETOURLRAR_DEMAT_SURVEILLANCES.
/// _RechercheSurveillanceDemat (:42-115), traduite sur les fiches reprises (DOSSIER_RCS -> rec.DossierRcs, ACTION_RCS -> rec.ActionRegistre,
/// Serveur/Recopie/FichesV3.cs) : l'UNION de ses trois requetes, au mot pres de leurs jointures --
///   1. avec injonction : le pli (LRAR_INFOS) suivi en demat (LRAR_DEMAT), emis par une demande d'edition d'un evenement de procedure
///      (EVT_PROC) d'une instance qui porte une relance RCS, sa diligence, son action et son dossier ;
///   2. sans injonction : emis par une demande d'edition d'une demande qui porte l'action de la diligence relancee ;
///   3. sans injonction ni action : emis par une demande d'edition d'une demande du dossier, la diligence lue dans ses parametres
///      (« IdDiligenceRcs= ») ;
/// toutes : LRARI_TYPE « CIPREMIUM_LRAR », LRARI_MODE_TRAITEMENT « SURV », LRARI_DATE_VALIDATION_RIG vide, date et modalite de reception
/// posees ; la plus recente en tete (ORDER BY LRARI_DATE_RECEPTION DESC).
/// LES LIGNES EN ROUGE (ne se cochent pas), avec le message de RIG v2 (:144-173) : une diligence SDCA sans exercice ou a plusieurs
/// exercices (« Aucun exercice trouve... », « Plusieurs exercices trouves... » ; la V2 l'ecarte de l'arbre et l'avertit) ; une affaire deja
/// retiree du role (un evenement RETROLE* : « Modalite de reception enregistree. Affaire deja retiree du role... », solution vide, le pli en
/// lecture seule, TreeViewInstancesInjonction.cs:426-436) ; aucune suite parametree pour un non reclame, refuse ou incomplet d'une injonction
/// (ApresAvise ni LS ni CITA : solution vide, le pli en lecture seule).
/// LA SOLUTION (TreeViewInstancesInjonction.SetSolution, :381-431) : RECEPTION « Reception » (et « et cloture de la surveillance » pour
/// R123-125) ; NPAI d'une injonction « Retrait du role par ordonnance|mention dossier & envoi d'un nouveau LRAR.|mention d'office de
/// cessation d'activite. » (parametres ModaliteRetraitRole et TraitementNpai), sinon « Mention d'office de cessation d'activite » ; non
/// reclame, refuse, incomplet d'une injonction « LS au dirigeant » ou « Citation » (ApresAvise), sinon « Aucune » ; pli perdu ou non envoye
/// d'une injonction « Citation » (FT 304), sinon « Aucune ». GROUPE : la case de type de reception de la recherche
/// (OPE_RETOURLRAR_TYPE_RECEPTION.Designer.cs:95-127) ; une modalite inconnue (INCONNU de eTypeReceptionLrar) avec les non reclames.
/// Id = « numero du pli:id de la diligence ».
/// </summary>
internal sealed class LecteurRetourNotificationDemat : ILecteurEcran
{
    public string Procedure => "PROC_RNSURVDEMAT";

    internal const string Recu = "Reçu", Npai = "NPAI", NonReclame = "Non réclamé, refusé, incomplet", PliPerdu = "Pli perdu ou non envoyé par la Poste";

    // Les filtres communs des trois requetes (:51-56, :70-74, :90-94).
    private const string Communs = """
        li.LRARI_TYPE IN ('CIPREMIUM_LRAR') AND li.LRARI_MODE_TRAITEMENT = 'SURV' AND li.LRARI_DATE_VALIDATION_RIG IS NULL
        AND li.LRARI_DATE_RECEPTION IS NOT NULL AND li.LRARI_TYPE_DATE IS NOT NULL /*pli*/
        """;

    // La diligence des parametres de la demande (« IdDiligenceRcs=<id> », le dernier parametre que RelancesRsurv.DemandeAsync et PROC_RSURV
    // ecrivent ; la V2 la decoupe par REPLACE/SUBSTRING, :82-86). Le separateur « ; » s'ecrit CHAR(59) : une lecture V2 ne porte aucun
    // point-virgule (LectureV2.ExigerLecture). fix-ok: mesure au banc du 04/12/2026 -- « Lecture V2 refusee : seule une requete SELECT
    // seule est permise » sur ';' (t.Contains(';'), LectureV2.cs:23) ; les autres retouches de ce fichier neuf sont sa construction.
    private const string DiligenceDesParametres = """
        TRY_CAST(SUBSTRING(d.DMND_TEXTE_PARAMETRE, CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE) + 15,
                           CHARINDEX(CHAR(59), d.DMND_TEXTE_PARAMETRE + CHAR(59), CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE))
                           - CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE) - 15) AS int)
        """;

    /// <summary>Les plis a valider (en tete) ; /*pli*/ : un pli et sa diligence (l'ecrivain, @numero et @diligence).</summary>
    private const string PlisSql = $"""
        SELECT p.*, n.R_NATUREDILI_LIBELLE_ECRAN AS LibelleNature, ge.NDILGEST_TYPE_GESTION AS Gestion, e.Denomination,
               pl.PRMLI_LIBELLE, pl.PRMLI_A_GERER, li2.LRARI_NUM_LRAR_RENVOYE, li2.LRARI_ID_ENVELOPPE,
               (SELECT COUNT(*) FROM v2.EXERCICE AS x WHERE x.EXRCC_ID_DLGRC = p.IdDiligence) AS Exercices,
               CASE WHEN EXISTS (SELECT 1 FROM v2.EVENEMENT_PROCEDURE AS rt WHERE rt.EVNPR_ID_INSTN = p.IdInstance
                                 AND rt.EVNPR_CODE_EVE_PRO LIKE 'RETROLE%') THEN 1 ELSE 0 END AS Retire,
               (SELECT TOP (1) q.NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM AS q WHERE q.NADIP_NATURE_DILIGENCE = p.Nature
                AND q.NADIP_CODE_PARAM = 'ModaliteRetraitRole' AND q.NADIP_TYPE_PARAM = 'CritereMetier' AND q.NADIP_NUM_ORDRE IS NULL ORDER BY q.NADIP_ID_NADIP) AS ModaliteRetraitRole,
               (SELECT TOP (1) q.NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM AS q WHERE q.NADIP_NATURE_DILIGENCE = p.Nature
                AND q.NADIP_CODE_PARAM = 'TraitementNpai' AND q.NADIP_TYPE_PARAM = 'CritereMetier' AND q.NADIP_NUM_ORDRE IS NULL ORDER BY q.NADIP_ID_NADIP) AS TraitementNpai,
               (SELECT TOP (1) q.NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM AS q WHERE q.NADIP_NATURE_DILIGENCE = p.Nature
                AND q.NADIP_CODE_PARAM = 'ApresAvise' AND q.NADIP_TYPE_PARAM = 'CritereMetier' AND q.NADIP_NUM_ORDRE IS NULL ORDER BY q.NADIP_ID_NADIP) AS ApresAvise
        FROM (
            SELECT i.INSTN_ID_INSTN AS IdInstance, s.Id AS IdDossier, g.DLGRC_ID_DLGRC AS IdDiligence, g.DLGRC_NATURE_DILIGENCE AS Nature,
                   i.INSTN_NUM_ROLE AS Role, s.NumeroGestion, s.IdEntreprise, li.LRARI_NUM_LRAR AS Numero, li.LRARI_DATE_RECEPTION AS DateReception,
                   li.LRARI_TYPE_DATE AS TypeDate
            FROM v2.LRAR_INFOS AS li
            INNER JOIN v2.LRAR_DEMAT AS ld ON li.LRARI_NUM_LRAR = ld.LRDMT_NUM_LRAR
            INNER JOIN v2.DEMANDE_EDITION AS de ON li.LRARI_NUM_LRAR = de.DMNED_NUM_LRAR
            INNER JOIN v2.EVENEMENT_PROCEDURE AS ev ON de.DMNED_VALEUR_ID_SOURCE = ev.EVNPR_NUMERO_SOURCE AND de.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'
            INNER JOIN v2.INSTANCE AS i ON i.INSTN_ID_INSTN = ev.EVNPR_ID_INSTN
            INNER JOIN v2.RELANCE_RCS AS rr ON rr.RLCRC_ID_INSTN = i.INSTN_ID_INSTN
            INNER JOIN v2.DILIGENCE_RCS AS g ON rr.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
            INNER JOIN rec.ActionRegistre AS a ON g.DLGRC_ID_ACTRC = a.Id
            INNER JOIN rec.DossierRcs AS s ON a.IdDossier = s.Id
            WHERE {Communs}
            UNION
            SELECT NULL, s.Id, g.DLGRC_ID_DLGRC, g.DLGRC_NATURE_DILIGENCE, NULL, s.NumeroGestion, s.IdEntreprise, li.LRARI_NUM_LRAR,
                   li.LRARI_DATE_RECEPTION, li.LRARI_TYPE_DATE
            FROM v2.LRAR_INFOS AS li
            INNER JOIN v2.DEMANDE_EDITION AS de ON li.LRARI_NUM_LRAR = de.DMNED_NUM_LRAR
            INNER JOIN v2.DEMANDE AS d ON de.DMNED_ID_DMND = d.DMND_ID_DMND
            INNER JOIN rec.ActionRegistre AS a ON d.DMND_ID_ACTRC = a.Id
            INNER JOIN v2.DILIGENCE_RCS AS g ON a.Id = g.DLGRC_ID_ACTRC
            INNER JOIN v2.RELANCE_RCS AS rr ON rr.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
            INNER JOIN rec.DossierRcs AS s ON a.IdDossier = s.Id
            WHERE {Communs}
            UNION
            SELECT NULL, s.Id, g.DLGRC_ID_DLGRC, g.DLGRC_NATURE_DILIGENCE, NULL, s.NumeroGestion, s.IdEntreprise, li.LRARI_NUM_LRAR,
                   li.LRARI_DATE_RECEPTION, li.LRARI_TYPE_DATE
            FROM v2.LRAR_INFOS AS li
            INNER JOIN v2.DEMANDE_EDITION AS de ON li.LRARI_NUM_LRAR = de.DMNED_NUM_LRAR
            INNER JOIN v2.DEMANDE AS d ON de.DMNED_ID_DMND = d.DMND_ID_DMND
            INNER JOIN rec.DossierRcs AS s ON d.DMND_ID_DSRCS = s.Id
            INNER JOIN v2.DILIGENCE_RCS AS g ON CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE) > 0 AND g.DLGRC_ID_DLGRC = {DiligenceDesParametres}
            INNER JOIN v2.RELANCE_RCS AS rr ON rr.RLCRC_ID_DLGRC = g.DLGRC_ID_DLGRC
            WHERE {Communs}
        ) AS p
        JOIN v2.LRAR_INFOS AS li2 ON li2.LRARI_NUM_LRAR = p.Numero
        LEFT JOIN rec.Entreprise AS e ON e.Id = p.IdEntreprise
        LEFT JOIN v2.NATURE_DILIGENCE AS n ON n.R_NATUREDILI_VALEUR = p.Nature
        LEFT JOIN v2.NATURE_DILIGENCE_GESTION AS ge ON ge.NDILGEST_ID_NDILGEST = n.R_NATUREDILI_ID_NDILGEST
        LEFT JOIN v2.PARAM_LRAR_INFOS AS pl ON pl.PRMLI_CODE = p.TypeDate
        """;

    internal static readonly string PliSql = PlisSql.Replace("/*pli*/", "AND li.LRARI_NUM_LRAR = @numero AND g.DLGRC_ID_DLGRC = @diligence", StringComparison.Ordinal);

    // NodeRetourLRAR.cs:79-89 et TreeViewInstancesInjonction.cs:89-118. Le menu V2
    // appelle aussi « Preuve de dépôt » l'avis classé dans la GED. Distinguer les deux PDF.
    private const string LienPiece = "pj.Numero = l.Numero AND pj.IdEnveloppe = l.LRARI_ID_ENVELOPPE";
    private static readonly string Requete = $"""
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total,
               (SELECT STRING_AGG(pj.Nature, ',') WITHIN GROUP (ORDER BY pj.Nature DESC)
                FROM edi.PieceLrar pj WHERE {LienPiece}) AS Pieces
        FROM ({PlisSql.Replace("/*pli*/", "", StringComparison.Ordinal)}) AS l
        ORDER BY l.DateReception DESC, l.Numero, l.IdDiligence
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, r => Ligne(Pli.Lire(r)) with
            { PiecesLrar = (r["Pieces"] as string)?.Split(',') }, ct, new SqlParameter("@plafond", plafond));

    // Recontrôler le retour à l'ouverture, y compris sa diligence et sa validation depuis la lecture de la liste.
    private static readonly string DocumentSql = $"""
        SELECT pj.Contenu FROM edi.PieceLrar pj
        WHERE pj.Nature = @nature AND EXISTS (
            SELECT 1 FROM ({PliSql}) l
            WHERE {LienPiece})
        """;

    internal static async Task<DocumentEdition?> PieceAsync(SqlConnection cn, string id, string nature, CancellationToken ct)
    {
        if (nature is not ("PreuveDepot" or "AvisReception") || id.Split(':') is not [var numero, var texte]
            || numero.Length is 0 or > 13 || !int.TryParse(texte, NumberStyles.None, CultureInfo.InvariantCulture, out var diligence))
            return null;
        await using var r = await LectureV2.LireAsync(cn, DocumentSql, ct, new SqlParameter("@numero", numero),
            new SqlParameter("@diligence", diligence), new SqlParameter("@nature", nature));
        return await r.ReadAsync(ct) ? new DocumentEdition($"{nature}.pdf", "application/pdf", (byte[])r[0]) : null;
    }

    /// <summary>Un pli lu (PlisSql), avec ce que RIG v2 en deduit.</summary>
    internal sealed record Pli(int? IdInstance, int IdDossier, int IdDiligence, string Nature, string LibelleNature, string Gestion, string Role,
                               string NumeroGestion, string Designation, string Numero, DateTime DateReception, string TypeDate, string LibelleReception,
                               bool AGerer, string Renvoi, int Exercices, bool Retire, string ModaliteRetraitRole, string TraitementNpai, string ApresAvise)
    {
        internal static Pli Lire(SqlDataReader r) => new(
            r["IdInstance"] is int i ? i : null, Convert.ToInt32(r["IdDossier"], CultureInfo.InvariantCulture),
            Convert.ToInt32(r["IdDiligence"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Nature"), FormeLigne.Texte(r, "LibelleNature"),
            FormeLigne.Texte(r, "Gestion"), FormeLigne.Texte(r, "Role"), FormeLigne.Texte(r, "NumeroGestion"), FormeLigne.Texte(r, "Denomination"),
            FormeLigne.Texte(r, "Numero"), FormeLigne.DateDe(r, "DateReception") ?? default, FormeLigne.Texte(r, "TypeDate"),
            FormeLigne.Texte(r, "PRMLI_LIBELLE"), r["PRMLI_A_GERER"] is not bool g || g, FormeLigne.Texte(r, "LRARI_NUM_LRAR_RENVOYE"),
            Convert.ToInt32(r["Exercices"], CultureInfo.InvariantCulture), Convert.ToInt32(r["Retire"], CultureInfo.InvariantCulture) == 1,
            FormeLigne.Texte(r, "ModaliteRetraitRole"), FormeLigne.Texte(r, "TraitementNpai"), FormeLigne.Texte(r, "ApresAvise"));

        internal string Id => $"{Numero}:{IdDiligence.ToString(CultureInfo.InvariantCulture)}";

        /// <summary>La modalite que La Poste a donnee, quand l'agent l'a changee a la main (NodeRetourLRAR.TypeDateInitial) ; null sinon.</summary>
        internal string? ModaliteInitiale { get; init; }

        internal bool Injonction => Gestion == EcrivainConsoleSurveillances.GestionInjonction;

        /// <summary>Ce qui empeche de cocher le pli, au message de RIG v2 (en tete) ; null sinon.</summary>
        internal string? Erreur
        {
            get
            {
                var lie = $"lié au dossier {NumeroGestion}" + (IdInstance is null ? "" : $" et à l'instance {Role}");
                if (Nature == "SDCA" && Exercices == 0) return $"Aucun exercice trouvé sur une diligence {lie}";
                if (Nature == "SDCA" && Exercices > 1) return $"Plusieurs exercices trouvés sur une diligence {lie}";
                if (Retire) return $"Modalité de réception enregistrée. Affaire déjà retirée du rôle {lie}";
                if (Solution.Length == 0) return "Aucune suite n'est paramétrée pour ce retour (ApresAvise de la surveillance) : RIG v2 ne le valide pas.";
                return null;
            }
        }

        /// <summary>La solution de RIG v2 (TreeViewInstancesInjonction.SetSolution, en tete).</summary>
        internal string Solution => TypeDate switch
        {
            _ when Retire => "",
            "RECEPTION" => "Réception" + (Nature == "S123-125" ? " et clôture de la surveillance" : ""),
            "NPAI" when Injonction => "Retrait du rôle par " + (ModaliteRetraitRole == "ORDO" ? "ordonnance" : ModaliteRetraitRole == "MENTION" ? "mention dossier" : "")
                                      + " & " + (TraitementNpai == "LRAR" ? " envoi d'un nouveau LRAR." : TraitementNpai == "MENTION" ? "mention d'office de cessation d'activité." : ""),
            "NPAI" => "Mention d'office de cessation d'activité",
            "NON_RECLAME" or "REFUSE" or "INCOMPLET" when Injonction => ApresAvise == "LS" ? "LS au dirigeant" : ApresAvise == "CITA" ? "Citation" : "",
            "PLI_PERDU" or "PAS_ENVOYE" when Injonction => "Citation",
            _ => "Aucune",
        };

        /// <summary>Le groupe de la ligne : la case de type de reception (en tete).</summary>
        internal string Groupe => TypeDate switch
        {
            "RECEPTION" => Recu, "NPAI" => Npai, "PLI_PERDU" or "PAS_ENVOYE" => PliPerdu, _ => NonReclame,
        };

        /// <summary>« <libelle de la modalite> <date> » (PARAM_LRAR_INFOS.RecupLibReception + date, OPE_RETOURLRAR_SURVEILLANCES.cs:208-209).</summary>
        internal string Reception => $"{(LibelleReception.Length > 0 ? LibelleReception : TypeDate)} {FormeLigne.Date(DateReception)}";
    }

    private static LigneLue Ligne(Pli p)
        => new($"Pli {p.Numero} · {(p.Designation.Length > 0 ? p.Designation : FormeLigne.NumeroGestion(p.NumeroGestion))}",
               FormeLigne.Joindre(p.Reception, p.Nature, p.IdInstance is null ? null : $"rôle {p.Role}",
                                  p.Renvoi.Length > 0 ? $"renvoyé sous le n° {p.Renvoi}" : null, p.Solution.Length > 0 ? p.Solution : null),
               p.Groupe, "AFaire", [])
        { Id = p.Id, Erreur = p.Erreur };
}
