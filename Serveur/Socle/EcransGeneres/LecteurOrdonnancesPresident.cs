using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Nouvelle ordonnance présidentielle » (PROC_OPE, forme Saisie) : les requêtes au président saisies ou reçues du Tribunal digital, sous le
/// formulaire de création (EcrivainOrdonnancePresident.cs). Mode d'emploi : LecteurEcran.cs. Lot 2 du plan-9ec7f16d, 22/12/2026.
///
/// SOURCE (ancien RIG) : PROC_OPE (RIG\DLL\Processus\PROC_OPE) -- une saisie est une DEMANDE de code OPE, ou OPE_TRIDIG (« ModeTriDig »,
/// PROC_OPE.cs:68-74) ; son instance est celle de l'affaire de la demande.
/// ÉCARTÉES : les demandes OPE qui ont une demande mère -- les injonctions en masse (ISURV), que « Injonctions comptes annuels » et « Injonctions
/// bénéficiaires » montrent (RIG_DEV depuis 2025 : 3 905 sur 4 454).
/// GROUPES : « Saisie directe » = OPE ; « Tribunal digital » = OPE_TRIDIG.
/// RÈGLE D'ÉTAT (DMND_ETAT_DEMANDE) et MARCHES FRANCHIES (0 Instance, 1 Demandeur, 4 Décision, obligatoires ; 2 Défendeur, 3 Intervenant) :
///   V = Enregistrée (les obligatoires, et les facultatives présentes) ; O = Refusée ; W = En attente du tribunal, comme une OPE_TRIDIG à
///   traiter ; N = réclamée, En cours jusqu'à la réponse (« Réclamation › Demande réclamée ») ; I, ou en cours = En cours d'après ce que la base porte (À saisir sans rien). ORDRE : la plus récente d'abord.
/// </summary>
internal sealed class LecteurOrdonnancesPresident : ILecteurEcran
{
    public string Procedure => "PROC_OPE";

    internal const string SaisieDirecte = "Saisie directe", TribunalDigital = "Tribunal digital";

    private const string Requete = """
        SELECT TOP (@plafond) d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS, d.Etat AS DMND_ETAT_DEMANDE, d.Nom AS DMND_NOM, i.Id AS INSTN_ID_INSTN, i.NumeroRole AS INSTN_NUM_ROLE,
               i.NomCourant AS INSTN_NOM_COURANT, i.TypeAffaire AS INSTN_CODE_AFFAIRE, i.DateSaisine AS INSTN_DATE_SAISINE_GREFFE,
               CASE WHEN EXISTS (SELECT 1 FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = i.Id AND p.PRT_QUALIF_PARTIE LIKE 'D%') THEN 1 ELSE 0 END AS Demandeur,
               CASE WHEN EXISTS (SELECT 1 FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = i.Id AND p.PRT_QUALIF_PARTIE LIKE 'F%') THEN 1 ELSE 0 END AS Defendeur,
               CASE WHEN EXISTS (SELECT 1 FROM v2.PARTIE AS p WHERE p.PRT_ID_INSTN = i.Id AND p.PRT_QUALIF_PARTIE LIKE 'I%') THEN 1 ELSE 0 END AS Intervenant,
               CASE WHEN EXISTS (SELECT 1 FROM v2.DECISION_JUDICIAIRE AS dj WHERE dj.DCJDC_ID_INSTN = i.Id) THEN 1 ELSE 0 END AS Decision,
               COUNT(*) OVER () AS Total
        FROM rcs.DemandeLiee AS d
        OUTER APPLY (SELECT TOP (1) x.* FROM pcol.Instance AS x WHERE x.IdAffaire = d.IdAffaire ORDER BY x.Id) AS i
        WHERE d.CodeFonction IN ('OPE', 'OPE_TRIDIG') AND d.IdDemandeMere IS NULL
          AND (d.Etat IN ('V', 'O', 'W', 'I', 'N') OR d.EstEnCours = 1)
        ORDER BY d.Id DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete, Ligne, ct, new SqlParameter("@plafond", plafond));

    private static LigneLue Ligne(SqlDataReader r)
    {
        bool Vrai(string c) => Convert.ToInt32(r[c], CultureInfo.InvariantCulture) == 1;
        var etatV2 = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE").Trim();
        var faites = new List<int>();
        if (etatV2 == "V" || r["INSTN_ID_INSTN"] is not DBNull) faites.Add(0);
        if (etatV2 == "V" || Vrai("Demandeur")) faites.Add(1);
        if (Vrai("Defendeur")) faites.Add(2);
        if (Vrai("Intervenant")) faites.Add(3);
        if (etatV2 == "V" || Vrai("Decision")) faites.Add(4);
        var etat = etatV2 switch { "V" => "Validee", "O" => "Rejetee", "W" => "EnAttente", _ => faites.Count == 0 ? "AFaire" : "EnCours" };
        var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
        var nom = FormeLigne.Texte(r, "INSTN_NOM_COURANT") is { Length: > 0 } courant ? courant : FormeLigne.Texte(r, "DMND_NOM");
        var numero = FormeLigne.Texte(r, "DMND_NUM_DEMANDE");
        var saisine = FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE");
        var precisions = FormeLigne.Joindre(role.Length > 0 ? $"Rôle {role}" : $"demande {numero}",
            FormeLigne.Texte(r, "INSTN_CODE_AFFAIRE") is { Length: > 0 } code ? code : null,
            saisine is null ? null : $"saisine du {FormeLigne.Date(saisine)}", etatV2 == "I" ? "interrompue" : etatV2 == "N" ? $"réclamée (demande {numero})" : null);
        return new LigneLue(nom.Length > 0 ? nom : $"Demande {numero}", precisions,
            FormeLigne.Texte(r, "DMND_CODE_PROSS").Trim() == EcrivainOrdonnancePresident.CodeTribunalDigital ? TribunalDigital : SaisieDirecte, etat, [.. faites])
        { Id = FormeLigne.Texte(r, "DMND_ID_DMND") };
    }
}
