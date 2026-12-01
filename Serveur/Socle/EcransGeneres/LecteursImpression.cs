using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

// ============================================================
// LES DEUX ECRANS DU SERVICE D'IMPRESSION DE RIG v2, LUS DANS LES TABLES DES BASES COMMUNES REPRISES (lot 6 du plan « Copie de
// dev de RIG v3 enrichie », 29/11/2026) : « File d'impression » (PROC_PAPERCUT, commun.PAPERCUT) et « Suivi d'impression »
// (PROC_SUIVI_IMPRESSION, commun.TRAVAIL_IMPRESSION). Les deux tables vivent dans la base COMMUNE de la V2 (COMMUN_RIG et la base du
// service d'impression) ; la V3 les reprend au schema commun de la base du greffe (Base\migrations\REC-001_base-commune.sql,
// Serveur\Recopie\RepriseCommune.cs) et les lit par Serveur\Recopie\LectureCommune.cs, filtrees comme la V2 (banc :
// tests\RepriseCommuneCheck). Mode d'emploi des lecteurs : LecteurEcran.cs ; les gestes : EcrivainsImpression.cs.
//
// LE GREFFE : celui de la base (LectureCommune.GreffeAsync, le dernier passage de la reprise commune). Une base qui n'a jamais recu
// de reprise commune n'a rien dans ces tables : ses deux ecrans sont branches et vides.
// ============================================================

/// <summary>
/// « File d'impression » (PROC_PAPERCUT) : la VUE GLOBALE de RIG v2, seule etape du processus (PROC_PAPERCUT.Designer.cs:26-35 --
/// ETP_RECHERCHE et ETP_RESULTAT existent mais n'y sont pas montees). Une FILE : une ligne par imprimante.
///
/// SOURCE (ancien RIG) : Source\RIG\DLL\Processus\PROC_PAPERCUT\ETP_PAPERCUT\OPE_VUE_GLOBALE.cs, _RefreshDgv (:158-167) :
///   SELECT TOP 1000 PPC_NOM_IMPRIMANTE, COUNT(distinct PPC_ID_TRVIMPR) AS NB_IMPRESSION, SUM(PPC_NB_FEUILLES) AS NB_FEUILLES
///   FROM [COMMUN_RIG].[dbo].[PAPERCUT] WHERE PPC_UTILISATEUR = <l'utilisateur Windows> AND PPC_DATE_IMPRESSION IS NULL
///   AND PPC_NE_PAS_IMPRIMER = 0 GROUP BY PPC_NOM_IMPRIMANTE ORDER BY PPC_NOM_IMPRIMANTE ASC
/// La V3 lit les documents par LectureCommune.FileImpressionAsync (non imprimes, ceux du greffe : la V2 borne la file aux
/// imprimantes du greffe, IMPRIMANTE_WINDOWS.RIMPW_CODE_GREFFE, OPE_RECHERCHE.cs:30 -- la V3 aux travaux du greffe), puis compte
/// comme _RefreshDgv : PPC_NE_PAS_IMPRIMER = 0, impressions = travaux distincts, feuilles = leur somme.
///
/// L'UTILISATEUR : la V2 ne montre que la file de l'agent connecte (AmiEnvironment.UserName, :159). Un lecteur ne recoit pas
/// l'agent (ILecteurEcran) : la V3 montre la file de CHAQUE agent du greffe, une ligne par imprimante ET par agent (l'agent dans la
/// ligne), et l'ecrivain n'agit que sur la file de l'agent qui joue le geste, comme la V2 (EcrivainsImpression.cs). Triees par
/// imprimante, comme la V2, puis par agent.
///
/// ETAT : « En attente » (AFaire) ; « Impression demandée » (EnCours) quand un lot PaperCut de cette imprimante et de cet agent
/// attend le service d'impression -- le travail que le service ecrit quand il recoit « Imprimer » (ServiceImpression.svc.cs:82-120,
/// ImprimePapercut : DescriptionLot.ImpressionPapercut = true ; Travail.cs:119-143 : TRAVAIL_IMPRESSION, statut AttenteTraitement),
/// reconnu a sa description XML, a un statut d'un travail en cours (TravailImpressionBD.IsEnCours, TravailImpressionBD.cs:18-25).
/// Un document imprime sort de la liste (PPC_DATE_IMPRESSION posee par le service) : « Imprimée » n'est jamais rendu.
/// NON REPRIS (nomme) : PAPERCUT_ACTIF (FORM_PAPERCUT.cs:29-33, GRF_PARAM_TEST de la table des greffes) : la V3 le garde dans
/// soc.GreffeInfoV2 de la base COMMUNE V3, qu'un lecteur ne recoit pas -- l'ecran s'ouvre ; le TOP 1000 des imprimantes.
/// </summary>
internal sealed class LecteurFileImpression : ILecteurEcran
{
    public string Procedure => "PROC_PAPERCUT";

    /// <summary>Le groupe du descripteur (ModifierEnvois.cs), au mot pres : la vue globale n'en a pas.</summary>
    internal const string Imprimantes = "Imprimantes";

    /// <summary>Le separateur de l'Id d'une ligne « agent|imprimante » : un compte Windows ne peut pas contenir « | ».</summary>
    internal const char Separateur = '|';

    /// <summary>La marque d'un lot PaperCut dans la description XML du travail (DescriptionLot.ImpressionPapercut, DataContract).</summary>
    internal const string MarquePaperCut = "<ImpressionPapercut>true</ImpressionPapercut>";

    /// <summary>Les statuts d'un travail en cours (TravailImpressionBD.IsEnCours : ni echoue, ni annule, ni reussi, ni refuse).</summary>
    internal const string StatutsEnCours = "'Indetermine', 'AttenteTraitement', 'Recuperation', 'RecuperationReussie', 'AttenteImpression', " +
                                           "'LancementImpression', 'Impression'";

    // Les lots PaperCut en cours du greffe : la derniere demande de chaque imprimante et de chaque agent.
    private const string DemandesEnCours = $"""
        SELECT t.TRVIMPR_NOM_IMPRIMANTE, t.TRVIMPR_UTILISATEUR, MAX(t.TRVIMPR_DATE_SOUMISSION) AS Demandee
        FROM commun.TRAVAIL_IMPRESSION AS t
        WHERE t.TRVIMPR_CODE_GREFFE = @g AND t.TRVIMPR_STATUS IN ({StatutsEnCours})
          AND t.TRVIMPR_DESCRIPTION_LOT LIKE '%{MarquePaperCut}%'
        GROUP BY t.TRVIMPR_NOM_IMPRIMANTE, t.TRVIMPR_UTILISATEUR
        """;

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (await LectureCommune.GreffeAsync(baseGreffe, ct) is not { } greffe) return new LignesLues([], 0);
        var documents = await LectureCommune.FileImpressionAsync(baseGreffe, greffe,
            new CriteresFileImpression(NonImprimesSeuls: true, Plafond: int.MaxValue), ct);
        var demandes = new Dictionary<(string, string), DateTime>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, DemandesEnCours, ct, new SqlParameter("@g", greffe)))
            while (await r.ReadAsync(ct))
                demandes[(Cle(r.GetString(0)), Cle(r.IsDBNull(1) ? "" : r.GetString(1)))] = r.GetDateTime(2);

        var files = documents
            .Where(d => !d.Vrai("PPC_NE_PAS_IMPRIMER"))
            .GroupBy(d => (Imprimante: d.Texte("PPC_NOM_IMPRIMANTE") ?? "", Agent: d.Texte("PPC_UTILISATEUR") ?? ""),
                     (cle, docs) => (cle.Imprimante, cle.Agent, Impressions: docs.Select(d => d.Entier("PPC_ID_TRVIMPR")).Distinct().Count(),
                                     Feuilles: docs.Sum(d => d.Entier("PPC_NB_FEUILLES") ?? 0)))
            .OrderBy(f => f.Imprimante, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Agent, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var lignes = files.Take(plafond).Select(f =>
        {
            var demandee = demandes.TryGetValue((Cle(f.Imprimante), Cle(f.Agent)), out var le) ? le : (DateTime?)null;
            var precisions = FormeLigne.Joindre(f.Impressions > 1 ? $"{f.Impressions} impressions" : $"{f.Impressions} impression",
                                                f.Feuilles > 1 ? $"{f.Feuilles} feuilles" : $"{f.Feuilles} feuille",
                                                $"utilisateur {f.Agent}",
                                                demandee is { } d ? $"impression demandée le {FormeLigne.Date(d)} à {d:HH\\:mm}" : null);
            return new LigneLue(f.Imprimante, precisions, Imprimantes, demandee is null ? "AFaire" : "EnCours", [])
            {
                Id = f.Agent + Separateur + f.Imprimante,
            };
        }).ToList();
        return new LignesLues(lignes, files.Count);
    }

    /// <summary>La cle d'une imprimante ou d'un agent : la base compare sans casse ni blancs de fin (collation de la V2).</summary>
    internal static string Cle(string valeur) => valeur.TrimEnd().ToUpperInvariant();
}

/// <summary>
/// « Suivi d'impression » (PROC_SUIVI_IMPRESSION) : les travaux du service d'impression. Une FILE : un travail par ligne.
///
/// SOURCE (ancien RIG) : Source\Outils\Exe\Processus\PROC_SUIVI_IMPRESSION (pas de fiche proc_*.md), et le suivi des impressions de
/// RIG (Source\RIG\OUTILS\Batch\PROC_BATCH\SuiviImpressions : memes colonnes, OPE_RESULTAT_IMP.cs:83-200 ; ses etats et ses gestes) :
///   - la recherche : OPE_RECHERCHE.cs, Rechercher (:100-164), le greffe impose a un agent qui n'est pas d'Amitel (:58-61), au plus
///     200 travaux (_TOP_MAX_DEFAUT, :17) -- lue par LectureCommune.TravauxImpressionAsync, au greffe de la base ;
///   - la grille : OPE_RESULTAT.cs, LoadImpressions (:251-284) et ses colonnes (:53-170), triee par date de soumission decroissante
///     (:51). La ligne porte ce que la grille montre : libelle (TRVIMPR_TITRE), etat (TRVIMPR_STATUS, tel quel), date et heure de
///     soumission, imprimante, programme appelant, utilisateur, serveur appelant (machine emettrice), serveur de traitement, nombre de
///     documents et de pages, duree (fin - soumission, :273-278 ; la V2 ecrit « ss s » ou « mm min ss s », sans les heures : la V3
///     les ajoute au-dela d'une heure), erreur (TRVIMPR_RAISON_ECHEC). La colonne Greffe n'est visible que chez Amitel (:97) : un
///     greffe par base, la V3 ne l'ecrit pas.
/// ETAT : TRVIMPR_STATUS (EnumStatusTravail, IServiceImpression.cs:120-146), regroupe comme les cases d'etat du suivi de RIG v2
/// (OPE_ETATS_IMP.cs:72-75 ; leurs statuts, OPE_RECHERCHE_IMP.cs:160-178) : « En cours » (Indetermine et les statuts d'un travail en
/// cours, TravailImpressionBD.IsEnCours) que la V3 coupe en deux -- en attente (AttenteTraitement, Recuperation, RecuperationReussie,
/// AttenteImpression, Indetermine) = AFaire, en impression (LancementImpression, Impression) = EnCours ; « Réussi » (ImpressionReussie)
/// = Validee ; « En erreur » (ImpressionEchouee, RecuperationEchouee, Refuse) = Rejetee, en rouge comme la V2 (_IsEnErreur,
/// OPE_RESULTAT_IMP.cs:258-262) ; « Annulé » (Annule) = Annulee, son etat a part, ni rouge ni en erreur.
/// NON REPRIS (nomme) : les criteres -- la forme File n'en transmet aucun (LecteurTraitementsEdition.cs) : la V3 montre les 200
/// travaux les plus recents du greffe, ou RIG v2 s'ouvre sur ceux du jour (Du = aujourd'hui, OPE_RECHERCHE.cs:93) ; l'« Affichage »
/// (erreurs apres le dernier succes, jamais reussies) et « Inclure file edition » ; le double clic qui montre la description XML.
/// </summary>
internal sealed class LecteurSuiviImpression : ILecteurEcran
{
    public string Procedure => "PROC_SUIVI_IMPRESSION";

    /// <summary>Le groupe du descripteur (Surveiller.cs), au mot pres.</summary>
    internal const string Impressions = "Impressions";

    /// <summary>Au plus 200 travaux (_TOP_MAX_DEFAUT, OPE_RECHERCHE.cs:17).</summary>
    private const int TopMax = 200;

    public async Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        if (await LectureCommune.GreffeAsync(baseGreffe, ct) is not { } greffe) return new LignesLues([], 0);
        var travaux = await LectureCommune.TravauxImpressionAsync(baseGreffe, greffe,
            new CriteresSuiviImpression(Plafond: Math.Min(plafond, TopMax)), ct);
        return new LignesLues([.. travaux.Select(Ligne)], travaux.Count);
    }

    private static LigneLue Ligne(LigneCommune t)
    {
        var id = t.Entier("TRVIMPR_ID")!.Value.ToString(CultureInfo.InvariantCulture);
        var statut = t.Texte("TRVIMPR_STATUS") ?? "";
        var soumis = t.Date("TRVIMPR_DATE_SOUMISSION");
        var fin = t.Date("TRVIMPR_DATE_FIN");
        var docs = t.Entier("TRVIMPR_NB_FICHIERS") ?? 0;
        var pages = t.Entier("TRVIMPR_NB_PAGES") ?? 0;
        var titre = t.Texte("TRVIMPR_TITRE");
        var precisions = FormeLigne.Joindre(
            statut,
            soumis is { } s ? $"le {FormeLigne.Date(s)} à {s:HH\\:mm}" : null,
            t.Texte("TRVIMPR_NOM_IMPRIMANTE"),
            Rempli(t.Texte("TRVIMPR_PROGRAMME_EMETTEUR")) is { } programme ? $"programme {programme}" : null,
            Rempli(t.Texte("TRVIMPR_UTILISATEUR")),
            Rempli(t.Texte("TRVIMPR_MACHINE_EMETTRICE")) is { } appelant ? $"appelé de {appelant}" : null,
            Rempli(t.Texte("TRVIMPR_MACHINE_SERVEUR")) is { } serveur ? $"traité par {serveur}" : null,
            docs > 1 ? $"{docs} docs" : $"{docs} doc",
            pages > 1 ? $"{pages} pages" : $"{pages} page",
            soumis is { } debut && fin is { } f ? Duree(f - debut) : null,
            Rempli(t.Texte("TRVIMPR_RAISON_ECHEC")) is { } erreur ? $"erreur : {erreur}" : null);
        return new LigneLue(Rempli(titre) is { } libelle ? $"Travail {id} · {libelle}" : $"Travail {id}", precisions, Impressions, Etat(statut), [])
        {
            Id = id,
        };
    }

    /// <summary>L'etat du descripteur d'un statut du service d'impression (en tete).</summary>
    internal static string Etat(string statut) => statut switch
    {
        "AttenteTraitement" or "Recuperation" or "RecuperationReussie" or "AttenteImpression" or "Indetermine" => "AFaire",
        "LancementImpression" or "Impression" => "EnCours",
        "ImpressionReussie" => "Validee",
        "Annule" => Annulee,
        _ => "Rejetee",
    };

    /// <summary>L'etat d'un travail annule (Surveiller.cs) : « Annulé », a part (OPE_ETATS_IMP.cs:73).</summary>
    internal const string Annulee = "Annulee";

    /// <summary>Un travail en cours au service d'impression (TravailImpressionBD.IsEnCours, TravailImpressionBD.cs:18-28) : ni en echec,
    /// ni annule, ni reussi, ni refuse. Indetermine en est.</summary>
    internal static bool EnCours(string statut)
        => statut is not ("ImpressionEchouee" or "RecuperationEchouee" or "Annule" or "ImpressionReussie" or "Refuse");

    // La duree de la grille (OPE_RESULTAT.cs:274-277), les heures en plus.
    private static string Duree(TimeSpan d) => d.TotalSeconds < 60 ? $"{(int)d.TotalSeconds} s"
        : d.TotalHours < 1 ? $"{d.Minutes} min {d.Seconds:00} s" : $"{(int)d.TotalHours} h {d.Minutes:00} min";

    private static string? Rempli(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();
}
