using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LA LETTRE D'ENVOI d'une grosse, d'une copie ou d'une expedition (DEMANDE_EDITION de type JGTL, generation REDA_LETTRE, source DECISION_JUD ; lot 25 du
/// plan-9ec7f16d, 24/12/2026). L'impression legale la demande pour chaque destinataire (EcransGeneres\EditionsLegalesV2.cs).
///
/// SOURCE (ancien RIG) : RigEditionLot2\REDA\LettreAccompagnementREDA.cs, GenerrerLettreAccompagnement (:113-163), avec les parametres que pose
/// DocumentREDA.CreerDemandeEditionNotification (DocumentREDA.cs:2401-2427). Un .docx fusionne (AmiAsposeWord.FusionnerChampsSimples) : la V3 le
/// fusionne sans Aspose ni Word (<see cref="FusionDocx"/>), « Visualiser » l'ouvre donc sur un poste sans Word d'automatisation.
/// Les champs : le destinataire et son adresse (ceux de l'edition), le role, la date et le nom de la decision, ce que le pli contient
/// (<see cref="NomExemplaire"/>, les editions du meme destinataire sur la meme demande), les demandeurs et les defendeurs (un par ligne, tous malgre le
/// nom « PremierDemandeur »), la ville et l'adresse du greffe (PARAM_EDITIONS), la date de creation de l'edition.
/// NON REPRIS : la lettre du processus LDEC (« ProcessusLDEC »), un autre modele (LDEC_LETTRE).
/// </summary>
public static class LettreEnvoiReda
{
    /// <summary>Le type de document des lettres d'envoi dans DEMANDE_EDITION, et leur gabarit dans soc.GabaritReda (SOC-125).</summary>
    public const string TypeDocument = "JGTL", TypeGabarit = "LettreEnvoi", Partie = "Corps";

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>La lettre, ou pourquoi elle ne se fabrique pas.</summary>
    public sealed record Lettre(string Nom, byte[]? Contenu, string? Motif);

    /// <summary>« Visualiser » une lettre d'envoi pas encore produite ; null si ce n'en est pas une.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int idEdition, CancellationToken ct)
    {
        await using (var cmd = new SqlCommand("""
            SELECT 1 FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id AND DMNED_TYPE_DOCUMENT = @t AND DMNED_CODE_ENTITE_SOURCE = 'DECISION_JUD' AND DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, cn))
        {
            cmd.Parameters.AddWithValue("@id", idEdition);
            cmd.Parameters.AddWithValue("@t", TypeDocument);
            if (await cmd.ExecuteScalarAsync(ct) is null) return null;
        }
        var l = await PreparerAsync(cn, idEdition, ct);
        return l.Contenu is { } contenu ? new DocumentEdition(l.Nom, null, contenu)
                                        : new DocumentEdition("", null, null, l.Motif);
    }

    /// <summary>Parmi <paramref name="ids"/>, les lettres d'envoi pas encore produites que la V3 fabrique (le modele du greffe est repris).</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0 || await GabaritsReda.DocumentEntierAsync(cn, TypeGabarit, Partie, ct) is null) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT DMNED_ID_DMNED FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND DMNED_TYPE_DOCUMENT = @t AND DMNED_CODE_ENTITE_SOURCE = 'DECISION_JUD' AND DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        cmd.Parameters.AddWithValue("@t", TypeDocument);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }

    /// <summary>La lettre de l'edition <paramref name="idEdition"/>, produite ou non (le banc refait celles de RIG v2).</summary>
    public static async Task<Lettre> PreparerAsync(SqlConnection cn, int idEdition, CancellationToken ct)
    {
        static Lettre Refus(string motif) => new("", null, motif);
        var donnees = new FusionDocx.Donnees();
        int idInstance;
        string nom;
        await using (var cmd = new SqlCommand("""
            SELECT e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_BLOC_ADRESSE_DESTINATAIRE, e.DMNED_DATE_CREATION, dj.Id AS DCJDC_ID_DCJDC, dj.IdInstance AS DCJDC_ID_INSTN, dj.DateDecision AS DCJDC_DATE,
                   i.NumeroRole AS INSTN_NUM_ROLE, td.NomDecision AS R_TYPEDECISI_NOM_DECISION, td.LibelleDeveloppe AS R_TYPEDECISI_DEVELOPPE_EDIT, pe.PRMED_DE_NOM_MAJ, pe.PRMED_NOM_MAJ, pe.PRMED_ADRESSE_MIN,
                   (SELECT STRING_AGG(RTRIM(x.DMNED_TYPE_DOCUMENT), ' ') FROM v2.DEMANDE_EDITION AS x
                    WHERE x.DMNED_ID_DMND = e.DMNED_ID_DMND AND x.DMNED_VALEUR_ID_SOURCE = e.DMNED_VALEUR_ID_SOURCE AND x.DMNED_CODE_ENTITE_SOURCE = e.DMNED_CODE_ENTITE_SOURCE
                      AND ISNULL(x.DMNED_CODE_ENTITE_DESTINATAIRE, '') = ISNULL(e.DMNED_CODE_ENTITE_DESTINATAIRE, '')
                      AND ISNULL(x.DMNED_VALEUR_ID_DESTINATAIRE, '') = ISNULL(e.DMNED_VALEUR_ID_DESTINATAIRE, '')
                      AND ISNULL(x.DMNED_DESIGNATION_DESTINATAIRE, '') = ISNULL(e.DMNED_DESIGNATION_DESTINATAIRE, '')) AS Pli
            FROM v2.DEMANDE_EDITION AS e
            JOIN pcol.Decision AS dj ON dj.Id = TRY_CONVERT(int, e.DMNED_VALEUR_ID_SOURCE)
            JOIN pcol.Instance AS i ON i.Id = dj.IdInstance
            LEFT JOIN pcol.TypeDecision AS td ON td.Code = dj.TypeDecision
            OUTER APPLY (SELECT TOP (1) p.PRMED_DE_NOM_MAJ, p.PRMED_NOM_MAJ, p.PRMED_ADRESSE_MIN FROM v2.PARAM_EDITIONS AS p) AS pe
            WHERE e.DMNED_ID_DMNED = @id AND e.DMNED_CODE_ENTITE_SOURCE = 'DECISION_JUD'
            """, cn))
        {
            cmd.Parameters.AddWithValue("@id", idEdition);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return Refus($"La lettre d'envoi {idEdition} ne nomme aucune décision de la base.");
            string T(string colonne) => (r[colonne] as string ?? "").Trim();
            string Jour(string colonne) => r[colonne] is DateTime d ? d.ToString("d", Fr) : "";
            idInstance = Convert.ToInt32(r["DCJDC_ID_INSTN"], CultureInfo.InvariantCulture);
            nom = $"$doc_{idInstance}_{r["DCJDC_ID_DCJDC"]}.docx";
            donnees.Avec("LibelleDestinataire", T("DMNED_DESIGNATION_DESTINATAIRE")).Avec("AdresseDestinataire", Lignes(T("DMNED_BLOC_ADRESSE_DESTINATAIRE")))
                   .Avec("NumRole", T("INSTN_NUM_ROLE")).Avec("DateDJ", Jour("DCJDC_DATE")).Avec("NomExemplaire", NomExemplaire(T("Pli")))
                   .Avec("TypeDecision", T("R_TYPEDECISI_NOM_DECISION")).Avec("LibelleDecision", T("R_TYPEDECISI_DEVELOPPE_EDIT"))
                   .Avec("DeVilleTexte", T("PRMED_DE_NOM_MAJ")).Avec("VilleEntete", T("PRMED_NOM_MAJ")).Avec("VilleTexte", T("PRMED_NOM_MAJ"))
                   .Avec("AdressePiedPage", Lignes(T("PRMED_ADRESSE_MIN"))).Avec("DateCreation", Jour("DMNED_DATE_CREATION"));
        }
        donnees.Avec("PremierDemandeur", await PartiesAsync(cn, idInstance, 'D', ct)).Avec("PremierDefendeur", await PartiesAsync(cn, idInstance, 'F', ct));
        if (await GabaritsReda.DocumentEntierAsync(cn, TypeGabarit, Partie, ct) is not { } modele)
            return Refus("Le modèle de la lettre d'envoi (LettreEnvoiAspose.docx) n'est pas repris pour ce greffe. Reprendre les gabarits du greffe (RigV3.Repetition gabarits-reda) avant d'imprimer.");
        return new Lettre(nom, FusionDocx.Fusionner(modele, donnees), null);
    }

    /// <summary>_GetNomExemplaire (LettreAccompagnementREDA.cs:47-76) : ce que le pli contient, des types d'edition du destinataire (« JGTL JGTG »).</summary>
    internal static string NomExemplaire(string pli) => string.Concat("GCE".Where(l => pli.Contains("JGT" + l, StringComparison.Ordinal))) switch
    {
        "G" => "la copie exécutoire",
        "GC" => "la copie exécutoire et la copie",
        "GCE" => "la copie exécutoire, la copie certifiée conforme et la copie",
        "GE" => "la copie exécutoire et la copie certifiée conforme",
        "C" => "la copie",
        "CE" => "la copie certifiée conforme et la copie",
        "E" => "la copie certifiée conforme",
        _ => "un exemplaire",
    };

    /// <summary>Un bloc d'adresse de la base (« | », « &lt;BR&gt; ») en lignes.</summary>
    private static string Lignes(string bloc) => Regex.Replace(bloc, @"\||<BR\s*/?>|\r\n", "\n", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>_GetPremierDemandeur / _GetPremierDefendeur (:78-111) : « - Civilité Nom » par partie de cette qualite, chacune suivie d'un saut de paragraphe.</summary>
    private static async Task<string> PartiesAsync(SqlConnection cn, int idInstance, char qualite, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT p.Civilite AS PRT_CIVILITE, c.LibelleDeveloppe, p.Denomination AS PRT_DESIGNATION FROM pcol.PartieNommee AS p LEFT JOIN ref.Civilite AS c ON c.Code = p.Civilite
            WHERE p.IdInstance = @i AND p.QualitePartie LIKE @q ORDER BY p.Ordre
            """, cn);
        cmd.Parameters.AddWithValue("@i", idInstance);
        cmd.Parameters.AddWithValue("@q", qualite + "%");
        var texte = "";
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            texte += "- " + Regex.Replace($"{FluxModelesHtml.PremiereMajuscule(r[1] as string)} {r[2] as string}", " {2,}", " ").Trim(' ') + FusionDocx.Paragraphe;
        return texte;
    }
}
