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

    /// <summary>Le groupe d'un registre (CSRJD_CODE_MOTIF).</summary>
    internal static string Groupe(string codeMotif) => codeMotif switch { "IRC" => Rcs, "IRAC" => AgentCommercial, _ => SansRegistre };

    // Les libelles des codes rejet (ULT_R0CODANO.cls) et la derniere correction CJRECT validee du casier.
    private const string Requete = """
        SELECT TOP (@plafond) l.*, COUNT(*) OVER () AS Total
        FROM (
        SELECT c.CSRJD_ID_CSRJD, c.CSRJD_NUM_CHRONO, c.CSRJD_PATRONYME, c.CSRJD_PRENOMS_ETAT_CIVIL, c.CSRJD_CODE_MOTIF, c.CSRJD_ETAT_CJN,
               c.CSRJD_CODE_REJET, c.CSRJD_DATE_RECEP_REJET, cor.Corrige, ej.R_ETATCJN_LIBELLE_ECRAN AS EtatLibelle, rj.Libelles
        FROM v2.CASIER_JUDICIAIRE AS c
        OUTER APPLY (SELECT MAX(d.DMND_DATE_VALIDATION) AS Corrige FROM v2.DEMANDE AS d
                     WHERE d.DMND_CODE_PROSS = 'CJRECT' AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_ID_AUTRE = c.CSRJD_ID_CSRJD) AS cor
        OUTER APPLY (SELECT TOP (1) e.R_ETATCJN_LIBELLE_ECRAN FROM v2.ETAT_CJN AS e WHERE e.R_ETATCJN_VALEUR = c.CSRJD_ETAT_CJN) AS ej
        OUTER APPLY (SELECT STRING_AGG(cr.R_CODEREJET_LIBELLE_ECRAN, ', ') WITHIN GROUP (ORDER BY cr.R_CODEREJET_VALEUR) AS Libelles
                     FROM v2.CODE_REJET AS cr
                     WHERE cr.R_CODEREJET_VALEUR <> '00'
                       AND cr.R_CODEREJET_VALEUR IN (SUBSTRING(c.CSRJD_CODE_REJET, 1, 2), SUBSTRING(c.CSRJD_CODE_REJET, 3, 2),
                                                     SUBSTRING(c.CSRJD_CODE_REJET, 5, 2), SUBSTRING(c.CSRJD_CODE_REJET, 7, 2),
                                                     SUBSTRING(c.CSRJD_CODE_REJET, 9, 2))) AS rj
        WHERE /*filtre*/
        ) AS l
        ORDER BY CASE WHEN l.CSRJD_ETAT_CJN = '2' THEN 0 ELSE 1 END, l.CSRJD_DATE_RECEP_REJET DESC, l.Corrige DESC, l.CSRJD_ID_CSRJD DESC
        """;

    // La file : les rejets, et les casiers corriges depuis trente jours.
    private const string File = "(c.CSRJD_ETAT_CJN = '2' OR cor.Corrige >= DATEADD(DAY, -30, @aujourdhui))";

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*filtre*/", File, StringComparison.Ordinal), Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@aujourdhui", System.Data.SqlDbType.DateTime) { Value = aujourdhui.Date });

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var f = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            f.Ajouter("c.CSRJD_NUM_CHRONO = @texteNumero OR c.CSRJD_PATRONYME LIKE @texte",
                ("@texteNumero", NumeroCasier(recherche.Texte, aujourdhui) ?? recherche.Texte.Trim()), ("@texte", FormeLigne.Contient(recherche.Texte)));
        if (recherche.Criteres.TryGetValue(CritereNumero, out var numero) && !string.IsNullOrWhiteSpace(numero))
            f.Ajouter("c.CSRJD_NUM_CHRONO = @numero", ("@numero", NumeroCasier(numero, aujourdhui) ?? numero.Trim()));
        if (recherche.Criteres.TryGetValue(CriterePatronyme, out var patronyme) && !string.IsNullOrWhiteSpace(patronyme))
            f.Ajouter("c.CSRJD_PATRONYME LIKE @patronyme", ("@patronyme", FormeLigne.Contient(patronyme)));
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
        var etat = FormeLigne.Texte(r, "CSRJD_ETAT_CJN");
        var rejet = FormeLigne.DateDe(r, "CSRJD_DATE_RECEP_REJET");
        var corrige = FormeLigne.DateDe(r, "Corrige");
        var motif = LibelleRejet(FormeLigne.Texte(r, "CSRJD_CODE_REJET"), FormeLigne.Texte(r, "Libelles"));
        var (etatLigne, faites) = etat == "2"
            ? corrige is { } c && (rejet is null || c >= rejet) ? ("EnCours", new[] { 0 }) : ("AFaire", Array.Empty<int>())
            : corrige is not null ? ("Validee", new[] { 0, 1, 2, 4 }) : ("AFaire", Array.Empty<int>());
        var precisions = FormeLigne.Joindre(
            FormeLigne.Texte(r, "CSRJD_NUM_CHRONO") is { Length: > 0 } chrono ? "Casier " + chrono : "Casier sans numéro",
            etat == "2" ? $"rejet du {FormeLigne.Date(rejet)}" + (motif.Length > 0 ? " : " + motif : "") : null,
            corrige is not null ? $"corrigé le {FormeLigne.Date(corrige)}" : null,
            etat == "2" ? null : FormeLigne.Texte(r, "EtatLibelle"));
        return new LigneLue(FormeLigne.Joindre(FormeLigne.Texte(r, "CSRJD_PATRONYME"), FormeLigne.Texte(r, "CSRJD_PRENOMS_ETAT_CIVIL")).Replace(" · ", " ", StringComparison.Ordinal),
                            precisions, Groupe(FormeLigne.Texte(r, "CSRJD_CODE_MOTIF")), etatLigne, faites)
        { Id = FormeLigne.Texte(r, "CSRJD_ID_CSRJD") };
    }
}
