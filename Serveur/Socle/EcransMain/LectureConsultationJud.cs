using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransMain.LectureDemandes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Consultation judiciaire » (web/src/ecrans/EcranConsultationJud.tsx) : les enrolements dematerialises recus par le RPVA,
/// lus dans la base V3 du greffe. LECTURE SEULE (LectureV2). Plan « RIG v3 100 % fonctionnel », lot 6, 26/11/2026 (marche du
/// lot 17).
///
/// SOURCE (ancien RIG) : PROC_CJUD en mode CJUDINFOG (fiche proc_cjud.md:97-118, :249-283) -- l'objet est l'enregistrement
/// DEMAT_RPJC_ENR de la demande (OPE_CJUDINFOG.cs:66-73, DematRPJCEnr.GetDematRPJCEnrByDemande). Les champs de l'ecran V2 :
///   - l'etat du flux Etat (ULT_COMBO_ETAT_DEMAT, OPE_CJUDINFOG.cs:96), libelle de eDematEtat
///     (Outils\DLL\RigMetier\JUDICIAIRE\DematEtat.cs:13-49) ;
///   - le traitement du greffe Suite (ult_ComboBoxEtatTraitement, :83) : « A » Accepté, « R » Refusé
///     (ULT_COMBO_ACCEPTE_REFUSE.cs:20-21) ; vide tant que le greffe ne l'a pas traite (« En attente ») ;
///   - le type et le motif de rejet (TypeRejet, MotifRejet, :84), les dates de creation et de
///     traitement (ult_DateCreation, ult_DateTraitement) ;
///   - l'instance creee a l'acceptation (IdInstance : role et nom courant) et la demande RIG qui porte l'enregistrement
///     (IdDemande).
/// LE XML (« Visualiser le XML », ult_ButtonvisuXML, OPE_CJUDINFOG.cs:119-128) : la V2 ecrit Flux de la base du greffe
/// dans un fichier .xml et l'ouvre (PROC_CJUD.cs:437-455, RPJCE_FLUXGetFile). RIG v3 le lit A LA DEMANDE (LireXmlAsync), un
/// enrolement a la fois : la liste ne transporte pas les flux. Les octets sont de l'UTF-8 (XmlDocument.Load de la V2 sans
/// declaration ; les flux de RIG_DEV n'en ont pas, mesure le 26/11/2026).
/// LES ANOMALIES (ETP_CJUDINFOG.Anomalie) : calculees comme la V2 en lisant ce meme XML pour creer l'instance
/// (Instance.CreateInstanceFromXmlRPJCEnr, PROC_CJUD.cs:457-479), avec le XML : AnomaliesEnrolement.cs (lot 17 du plan « RIG v3
/// complet », 28/11/2026).
/// NON LU, nomme : le nombre de pieces (ult_LabelNbPiece, OPE_CJUDINFOG.cs:106-113) vient du flux entrant de la base EDI du
/// greffe (FluxEntrant.GetFluxEntrant, CodeGreffeEdi), absente de la base V3.
/// ORDRE : du plus recent au plus ancien (date de creation), comme une file de reception.
/// </summary>
public static class LectureConsultationJud
{
    /// <summary>Le nombre d'enrolements montres.</summary>
    public const int Plafond = 500;

    /// <summary>Libelles de eDematEtat (DematEtat.cs:17-47), par code.</summary>
    internal static readonly IReadOnlyDictionary<string, string> EtatsDemat = new Dictionary<string, string>
    {
        ["1"] = "Intégré avec succès", ["2"] = "Traité par le greffe", ["3"] = "Envoyé", ["4"] = "Validé",
        ["8"] = "Erreur d'envoi", ["9"] = "Rejeté", ["10"] = "Ne pas envoyer",
    };

    private const string Requete = """
        SELECT TOP (@plafond) r.Id, r.NumeroExterne, r.Etat, r.Suite,
               r.TypeRejet, r.RecuLe, r.TraiteLe, r.MotifRejet,
               i.NumeroRole AS INSTN_NUM_ROLE, i.NomCourant AS INSTN_NOM_COURANT, d.NumeroDemande AS DMND_NUM_DEMANDE, COUNT(*) OVER () AS Total
        FROM edi.EnrolementRecu AS r
        LEFT JOIN pcol.Instance AS i ON i.Id = r.IdInstance
        LEFT JOIN rcs.Demande AS d ON d.Id = r.IdDemande
        ORDER BY r.RecuLe DESC, r.Id DESC
        """;

    /// <summary>Les enrolements RPJC du greffe, au plus <paramref name="plafond"/>.</summary>
    public static async Task<EnrolementsLus> LireAsync(SqlConnection baseGreffe, CancellationToken ct, int plafond = Plafond)
    {
        var lignes = new List<EnrolementLu>();
        var total = 0;
        await using var lu = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond });
        while (await lu.ReadAsync(ct))
        {
            total = Convert.ToInt32(lu["Total"], CultureInfo.InvariantCulture);
            var etat = Chaine(lu, "Etat");
            lignes.Add(new EnrolementLu(Convert.ToInt32(lu["Id"], CultureInfo.InvariantCulture), Chaine(lu, "NumeroExterne"),
                Chaine(lu, "INSTN_NUM_ROLE"), Chaine(lu, "INSTN_NOM_COURANT"), EtatsDemat.TryGetValue(etat, out var libelle) ? libelle : etat,
                Traitement(Chaine(lu, "Suite")), Chaine(lu, "TypeRejet"), lu["RecuLe"] as DateTime?,
                lu["TraiteLe"] as DateTime?, Chaine(lu, "MotifRejet"), Chaine(lu, "DMND_NUM_DEMANDE")));
        }
        return new EnrolementsLus([.. lignes], total);
    }

    /// <summary>Le XML de l'enrolement <paramref name="id"/> (Flux) : Existe faux s'il n'est pas dans la base, Xml null
    /// s'il n'a pas de flux.</summary>
    public static async Task<FluxEnrolementLu> LireXmlAsync(SqlConnection baseGreffe, int id, CancellationToken ct)
    {
        await using var lu = await LectureV2.LireAsync(baseGreffe, "SELECT Flux FROM edi.EnrolementRecu WHERE Id = @id", ct,
            new SqlParameter("@id", SqlDbType.Int) { Value = id });
        if (!await lu.ReadAsync(ct)) return new FluxEnrolementLu(id, false, null);
        if (lu["Flux"] is not byte[] flux) return new FluxEnrolementLu(id, true, null);
        await lu.CloseAsync();
        using var texte = new StreamReader(new MemoryStream(flux), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        // Les anomalies : RIG v2 les calcule en lisant ce meme flux pour creer l'instance (AnomaliesEnrolement.cs, lot 17).
        return new FluxEnrolementLu(id, true, await texte.ReadToEndAsync(ct)) { Anomalies = await AnomaliesEnrolement.CalculerAsync(baseGreffe, flux, ct) };
    }

    /// <summary>« A » Accepté, « R » Refusé (ULT_COMBO_ACCEPTE_REFUSE.cs:20-21) ; rien : pas encore traite.</summary>
    private static string Traitement(string code) => code switch { "A" => "Accepté", "R" => "Refusé", _ => "En attente" };
}
