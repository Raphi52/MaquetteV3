using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Correction du casier judiciaire » (PROC_CJRECT) : les casiers que le casier judiciaire national a rejetes, a corriger, et ceux
/// corriges depuis trente jours. La correction : EcrivainCorrectionCasier.cs. Lot 14 du plan-0b5d53ce (04/12/2026).
///
/// SOURCE (ancien RIG) : le processus VB6 CJRECT (MODELE_PROCESSUS 1000 de RIG_DEV, lu le 04/12/2026) ouvre sur son etape d'entree, le
/// choix du casier par son numero (ULT E_CJN_NUM, ULT_EHEURTIER_SURV\ULT_E_CJN_NUM.cls) ou par l'Id que sa recherche rend (E_CJN_RECH),
/// sans liste. La V3 montre la file de travail que ce choix sert : les casiers a l'etat « rejet casier (a corriger) » (ETAT_CJN 2 de
/// RIG_DEV, 62 casiers), avec le libelle de leur rejet tel que l'ULT R0CODANO le compose (ULT_CMEUNIER_CJN\ULT_R0CODANO.cls : les codes
/// de deux caracteres de CSRJD_CODE_REJET, « 00 » ignore, leurs libelles de CODE_REJET ; aucun libelle trouve : « Code(s) rejet(s)
/// inconnu(s) : <code> » -- la V2 les separe par « | », la ligne par « , »).
/// ETAT DE LA LIGNE : rejete (CSRJD_ETAT_CJN = « 2 ») -> A faire ; rejete mais corrige par une demande CJRECT validee apres la reception du
/// rejet (DMND_ID_AUTRE = le casier, la valeur que E_CJN_ENT y ecrit) -> En cours (le casier) ; corrige et sorti du rejet -> Corrige (toutes
/// les etapes obligatoires). GROUPE : le registre (CSRJD_CODE_MOTIF : IRC « Inscrit au RCS », IRAC « Agent Commercial », la liste de l'ULT
/// « Registre » ; vide : « Registre a saisir »). ORDRE : les rejets d'abord (le plus recent en tete), puis les corrections.
/// RECHERCHE (IRechercheEcran) : tout casier, comme l'entree de RIG v2 -- « Numero de casier » au format de E_CJN_NUM (FormatNumero : un
/// numero de cinq chiffres au plus prend l'annee en cours et « CJ »), « Patronyme » contenu ; le texte cherche l'un ou l'autre.
/// </summary>
internal sealed class LecteurCorrectionCasier : IRechercheEcran
{
    public string Procedure => "PROC_CJRECT";

    internal const string CritereNumero = "Numéro de casier", CriterePatronyme = "Patronyme";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereNumero, CriterePatronyme];

    internal const string Rcs = "Inscrit au RCS", AgentCommercial = "Agent Commercial", SansRegistre = "Registre à saisir";

    /// <summary>Le groupe d'un registre (Registre).</summary>
    internal static string Groupe(string codeMotif) => codeMotif switch { "IRC" => Rcs, "IRAC" => AgentCommercial, _ => SansRegistre };

    // Les libelles des codes rejet (ULT_R0CODANO.cls) et la derniere correction CJRECT validee du casier.
    private static readonly string Requete = """
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total
        FROM (
        SELECT c.Id, c.Numero, c.Patronyme, c.Prenoms, c.Registre, c.Etat,
               c.CodesRejet, c.RejeteeLe, cor.Corrige, ej.Libelle AS EtatLibelle, rj.Libelles
        FROM rcs.DemandeCasierNommee AS c
        OUTER APPLY (SELECT MAX(d.ValideeLe) AS Corrige FROM rcs.DemandeObjet AS o JOIN rcs.Demande AS d ON d.Id = o.IdDemande
                     WHERE o.IdDemandeCasier = c.Id AND d.CodeFonction = 'CJRECT' AND d.Etat = 'V') AS cor
        LEFT JOIN /*etats*/ AS ej ON ej.Code = c.Etat
        OUTER APPLY (SELECT STRING_AGG(cr.Libelle, ', ') WITHIN GROUP (ORDER BY cr.Code) AS Libelles
                     FROM rcs.MotifRejetCasier AS cr
                     WHERE cr.Code <> '00'
                       AND cr.Code IN (SUBSTRING(c.CodesRejet, 1, 2), SUBSTRING(c.CodesRejet, 3, 2),
                                                     SUBSTRING(c.CodesRejet, 5, 2), SUBSTRING(c.CodesRejet, 7, 2),
                                                     SUBSTRING(c.CodesRejet, 9, 2))) AS rj
        WHERE /*filtre*/
        ) AS l
        ORDER BY CASE WHEN l.Etat = '2' THEN 0 ELSE 1 END, l.RejeteeLe DESC, l.Corrige DESC, l.Id DESC
        """.Replace("/*etats*/", ListeDeCodes.Fermees["ETAT_CJN"], StringComparison.Ordinal);

    // La file : les rejets, et les casiers corriges depuis trente jours.
    private const string File = "(c.Etat = '2' OR cor.Corrige >= DATEADD(DAY, -30, @aujourdhui))";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", File, StringComparison.Ordinal), Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = aujourdhui.Date });

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("c.Numero = @texteNumero OR c.Patronyme LIKE @texte",
                ("@texteNumero", NumeroCasier(recherche.Texte, aujourdhui) ?? recherche.Texte.Trim()), ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Criteres.TryGetValue(CritereNumero, out var numero) && !string.IsNullOrWhiteSpace(numero))
            f.Ajouter("c.Numero = @numero", ("@numero", NumeroCasier(numero, aujourdhui) ?? numero.Trim()));
        if (recherche.Criteres.TryGetValue(CriterePatronyme, out var patronyme) && !string.IsNullOrWhiteSpace(patronyme))
            f.Ajouter("c.Patronyme LIKE @patronyme", ("@patronyme", FormeLigne.Contient(patronyme)));
        if (f.Vide) return LireAsync(baseGreffe, aujourdhui, plafond, ct);
        return LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", "1 = 1" + f.EnSuite, StringComparison.Ordinal), Ligne, ct,
            f.Parametres(new SqlParameter("@plafond", plafond)));
    }

    /// <summary>
    /// Le numero de casier tel que RIG v2 le formate (ULT_E_CJN_NUM.cls, FormatNumero) : blancs retires ; un numero de cinq chiffres au
    /// plus devient « annee en cours + CJ + numero » ; sans « CJ », illisible (null) ; avant « CJ », l'annee (deux chiffres : 55-99 -> 19xx,
    /// sinon 20xx ; rien : l'annee en cours) ; apres, le numero d'ordre sur cinq chiffres. « 12 » -> « 2026CJ00012 ».
    /// </summary>
    internal static string? NumeroCasier(string saisi, DateTime aujourdhui)
    {
        var n = saisi.Replace(" ", "", StringComparison.Ordinal).Trim().ToUpperInvariant();
        if (n.Length == 0) return null;
        if (n.Length <= 5 && n.All(char.IsAsciiDigit)) n = aujourdhui.Year.ToString(CultureInfo.InvariantCulture) + "CJ" + n;
        var l = n.IndexOf("CJ", StringComparison.Ordinal);
        if (l < 0) return null;
        var annee = l == 0 ? aujourdhui.Year.ToString(CultureInfo.InvariantCulture) : n[..l];
        if (!annee.All(char.IsAsciiDigit)) return null;
        if (annee.Length < 4)
        {
            var a = int.Parse(annee, CultureInfo.InvariantCulture);
            annee = (a > 54 && a < 100 ? 1900 + a : 2000 + a).ToString(CultureInfo.InvariantCulture);
        }
        var chrono = n[(l + 2)..];
        if (chrono.Length == 0 || !chrono.All(char.IsAsciiDigit) || chrono.Length > 5) return null;
        return annee + "CJ" + int.Parse(chrono, CultureInfo.InvariantCulture).ToString("00000", CultureInfo.InvariantCulture);
    }

    /// <summary>Le libelle du rejet (ULT_R0CODANO.cls) : les libelles trouves, sinon « Code(s) rejet(s) inconnu(s) : <code> » ; vide sans code.</summary>
    internal static string LibelleRejet(string codeRejet, string libelles)
    {
        if (libelles.Length > 0) return libelles;
        var codes = Enumerable.Range(0, codeRejet.Length / 2).Select(i => codeRejet.Substring(i * 2, 2)).Where(c => c != "00");
        return codes.Any() ? "Code(s) rejet(s) inconnu(s) : " + codeRejet : "";
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var etat = FormeLigne.Texte(r, "Etat");
        var rejet = FormeLigne.DateDe(r, "RejeteeLe");
        var corrige = FormeLigne.DateDe(r, "Corrige");
        var motif = LibelleRejet(FormeLigne.Texte(r, "CodesRejet"), FormeLigne.Texte(r, "Libelles"));
        var (etatLigne, faites) = etat == "2"
            ? corrige is { } c && (rejet is null || c >= rejet) ? ("EnCours", new[] { 0 }) : ("AFaire", Array.Empty<int>())
            : corrige is not null ? ("Validee", new[] { 0, 1, 2, 4 }) : ("AFaire", Array.Empty<int>());
        var precisions = FormeLigne.Joindre(
            FormeLigne.Texte(r, "Numero") is { Length: > 0 } chrono ? "Casier " + chrono : "Casier sans numéro",
            etat == "2" ? $"rejet du {FormeLigne.Date(rejet)}" + (motif.Length > 0 ? " : " + motif : "") : null,
            corrige is not null ? $"corrigé le {FormeLigne.Date(corrige)}" : null,
            etat == "2" ? null : FormeLigne.Texte(r, "EtatLibelle"));
        return new LigneLue(FormeLigne.Joindre(FormeLigne.Texte(r, "Patronyme"), FormeLigne.Texte(r, "Prenoms")).Replace(" · ", " ", StringComparison.Ordinal),
                            precisions, Groupe(FormeLigne.Texte(r, "Registre")), etatLigne, faites)
        { Id = FormeLigne.Texte(r, "Id") };
    }
}
