using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Entreprises;

/// <summary>Ce qu'un geste sur une entreprise a fait, pour le journal et la réponse.</summary>
/// <param name="IdEntreprise">L'entreprise à relire après le geste (la gardée, la nouvelle, la corrigée) : une identité de sa personne.</param>
/// <param name="Verbe">Le verbe du journal des gestes (contrainte CK_Journal_Verbe de soc.Journal) ; null : rien n'a changé.</param>
internal sealed record IssueEntreprise(bool Fait, string? Message, int? IdEntreprise, string? Verbe = null, string? Objet = null,
                                       string? IdObjet = null, object? Avant = null, object? Apres = null, string[]? Avertissements = null)
{
    public static IssueEntreprise Refus(string message) => new(false, message, null);
}

/// <summary>
/// TRA-015 : RAPPROCHER, DISSOCIER, CORRIGER une entreprise, dans la base V3 du greffe, dans LA transaction du geste (<see cref="GesteEnCours"/> :
/// celle de l'écran « Rapprocher des entreprises », ou celle que la route ouvre -- le journal des gestes y est écrit avant la validation,
/// ModuleEntreprises.JouerAsync). Un refus n'écrit rien. L'entreprise est une PERSONNE et ses noms datés (rcs.Personne, rcs.Identite ;
/// LectureEntreprises.cs, docs/reconstruction/modele-v3/personnes.md) : ces deux tables ne s'écrivent que par PersonnesRcs.cs.
///
/// RAPPROCHER (RIG v2 : processus RCS_RAPP, « rapprochement de deux entreprises ») -- l'agent désigne le dossier rapproché et un dossier
/// de l'entreprise destination (ULT R0RAPPINFO, DESTINATION.ID_DSRCS). Refus de ULT_RAPP_VERIF.cls, au mot près :
///   « Une nouvelle entreprise doit être sélectionnée. » ; « RAPPROCHEMENT IMPOSSIBLE : Les deux entreprises sont identiques. » (la même
///   personne) ; hors agents commerciaux et EIRL (AC, I1, I2), le dossier rapproché doit être radié (état « 5 ») et du même genre que le
///   dossier destination : personne physique (A1, A2) avec personne physique, personne morale avec personne morale.
/// Effet de ULT_1RAPPROCHE.cls (SupprimerDossier / Supprimer_N_Dossier) : les dossiers de l'entreprise rapprochée, leurs procédures
/// collectives et préventions, ses parties, ses débiteurs d'inscriptions et ses débiteurs EDI passent sur l'entreprise destination (son
/// identité courante) ; AVOIR_INSCRIPTION est vidé pour les deux (Avoir_Inscription) ; l'entreprise rapprochée est SUPPRIMÉE -- sa personne :
/// ses noms deviennent des noms passés de la gardée (PersonnesRcs.ReunirAsync), comme une fiche que l'import réunit. Le journal garde sa
/// personne et ses identités entières, et chaque ligne reportée (« Avant ») : c'est par lui qu'on retrouve ce qui a été fusionné.
/// Écarts « à valider » (docs\reconstruction\transverse-entreprises-agents.md) : les procédures collectives et préventions qui citent
/// l'entreprise rapprochée SANS citer un de ses dossiers passent aussi (RIG v2 les laissait pointer vers l'entreprise supprimée) ; les noms
/// de la rapprochée ne sont pas effacés (RIG v2 supprimait la fiche) ; le rapprochement d'un NON-INSCRIT (cas « NI » de RCS_RAPP :
/// suppression du non-inscrit, de ses établissements et dirigeants) n'est pas repris -- refusé avec son motif ; la renumérotation des
/// débiteurs Docapost (DEBITEUR_TRANSCOD_NUMDEB, courriel à la hotline) non plus.
///
/// DISSOCIER (RCS_DISS) -- le dossier désigné quitte son entreprise, qui doit en garder au moins un autre (ULT_G0DISS.cls, refus de
/// ULT_DISS_VERIF.cls) ; il reçoit une NOUVELLE entreprise (ULT 9RMD dans RIG v2 ; PersonnesRcs.SeparerAsync : une autre personne) avec ses
/// procédures collectives (ULT_9DISS.cls : celles du dossier qui citaient l'ancienne). Les parties et les inscriptions de privilèges restent
/// sur l'ancienne : RIG v2 le signale sans refuser (avertissements repris). La nouvelle entreprise reprend l'identité de l'ancienne (adresse
/// comprise), ou celle que l'agent saisit.
///
/// CORRIGER (XENTREP) -- l'identité de l'entreprise (civilité, dénomination, nom, prénom, nom d'usage, sigle, SIREN, forme juridique,
/// code NAF) ; puis, comme ULT_XENTREP.cls, l'inscription de son premier débiteur repasse à l'état VAX « 0101 » (à retransmettre). Une
/// identité ne se modifie plus : la correction est un nom de plus, courant, que tous ses dossiers visent (PersonnesRcs.ChangerPersonneAsync).
/// La civilité et la dénomination sont obligatoires (NOT NULL de ENTREPRISE) ; le SIREN saisi suit le contrôle de RIG v2 (ULT_G1SIR02.cls,
/// EcrivainImmatriculation.ControleSiren) ; la civilité et la forme juridique sont celles des listes du greffe (ref.Civilite,
/// ref.FormeJuridique : RIG v2 n'avait pas de contrainte, la V3 en a une). Une valeur trop longue est REFUSÉE (RIG v2 la tronquait en
/// silence, Entreprise.TronqueChaines : écart « à valider »). La réindexation des mots directeurs (RIG_MOTS_DIRECTEURS_ENTRP) n'est pas
/// reprise : la recherche de la V3 a son propre index.
/// </summary>
internal static class GestesEntreprises
{
    public const string MessageDestination = "Une nouvelle entreprise doit être sélectionnée.";
    public const string MessageIdentiques = "RAPPROCHEMENT IMPOSSIBLE : Les deux entreprises sont identiques.";
    public const string MessageNonRadie = "RAPPROCHEMENT IMPOSSIBLE : le dossier rapproché doit obligatoirement être radié (sauf agents commerciaux et Eirl).";
    public const string MessagePpVersPm = "RAPPROCHEMENT IMPOSSIBLE : une Personne Physique ne peut pas être rapprochée d'une Personne Morale. Veuillez sélectionner un autre dossier.";
    public const string MessagePmVersPp = "RAPPROCHEMENT IMPOSSIBLE : une Personne Morale ne peut pas être rapprochée d'une Personne Physique. Veuillez sélectionner un autre dossier.";
    public const string MessageNonInscrit = "RAPPROCHEMENT IMPOSSIBLE dans la V3 : l'entreprise rapprochée a un non-inscrit, et le rapprochement d'un non-inscrit n'est pas encore repris (faites-le dans RIG v2).";
    public const string MessageSansEntreprise = "L'entreprise sélectionnée n'est reliée ni à un NI, ni à un DOSSIER. Rapprochement impossible.";
    public const string MessageNonDissociable = "DISSOCIATION IMPOSSIBLE : L'entreprise sélectionnée doit avoir au minimum deux dossiers, deux non inscrits ou un dossier et un non inscrit.";
    public const string AvertissementPrivileges = "Attention : les inscriptions de privilèges ne seront pas reportées sur la nouvelle entreprise.";
    public const string AvertissementParties = "Attention : les parties ne seront pas reportées sur la nouvelle entreprise.";
    public const string EtatVaxARetransmettre = "0101";

    /// <summary>Les types de dossier que RIG v2 rapproche sans exiger la radiation (agents commerciaux, EIRL).</summary>
    private static readonly HashSet<string> SansRadiation = ["AC", "I1", "I2"];

    public static string MessageDossierIntrouvable(int id) => $"Dossier introuvable dans la base du greffe (n° {id}).";
    public static string MessageEntrepriseIntrouvable(int id) => $"Entreprise introuvable dans la base du greffe (n° {id}).";
    public static string MessageCiviliteInconnue(string code) => $"La civilité « {code} » n'est pas dans la liste des civilités : rien n'est enregistré.";
    public static string MessageFormeInconnue(string code) => $"La forme juridique « {code} » n'est pas dans la liste des formes juridiques : rien n'est enregistré.";

    // ---------------------------------------------------------------- rapprocher

    public static async Task<IssueEntreprise> RapprocherAsync(GesteEnCours geste, DemandeRapprochement d, CancellationToken ct)
    {
        var (cn, tx) = (geste.Base, geste.Transaction);
        if (await LectureEntreprises.DossierAsync(cn, tx, d.IdDossier, ct) is not { } rapproche) return IssueEntreprise.Refus(MessageDossierIntrouvable(d.IdDossier));
        if (d.IdDossierDestination is not { } idDest || await LectureEntreprises.DossierAsync(cn, tx, idDest, ct) is not { IdEntreprise: { } idVisee } destination
            || await LectureEntreprises.FicheAsync(cn, tx, idVisee, ct) is not { } gardee)
            return IssueEntreprise.Refus(MessageDestination);
        if (rapproche.IdEntreprise is not { } idRapprochee || await LectureEntreprises.FicheAsync(cn, tx, idRapprochee, ct) is not { } ancienne)
            return IssueEntreprise.Refus(MessageSansEntreprise);
        // Les identifiants des fiches sont ceux des identites courantes : egaux, c'est la meme personne.
        if (ancienne.Id == gardee.Id) return IssueEntreprise.Refus(MessageIdentiques);
        if (ancienne.Citations.NonInscrits > 0) return IssueEntreprise.Refus(MessageNonInscrit);

        // RCS_RAPP, cas DOSSIER et N_DOSSIERS : TOUS les dossiers de l'entreprise rapprochée passent ; chacun suit la règle du dossier
        // rapproché (ULT_RAPP_VERIF.cls, Verification).
        foreach (var dossier in ancienne.Dossiers)
        {
            if (SansRadiation.Contains(dossier.TypeRcs ?? "")) continue;
            if (!dossier.Radie) return IssueEntreprise.Refus(MessageNonRadie);
            if (dossier.PersonnePhysique && !destination.Dossier.PersonnePhysique) return IssueEntreprise.Refus(MessagePpVersPm);
            if (!dossier.PersonnePhysique && destination.Dossier.PersonnePhysique) return IssueEntreprise.Refus(MessagePmVersPp);
        }

        // Ce qui la vise, par l'une de ses identités (PersonnesRcs.MemePersonne), lu AVANT la réunion : après, ses identités sont celles de la gardée.
        var (idAncienne, idGardee) = (ancienne.Id, gardee.Id);
        var personneAncienne = (await LectureEntreprises.PersonneAsync(cn, tx, idAncienne, ct))!.Value;
        var personneGardee = (await LectureEntreprises.PersonneAsync(cn, tx, idGardee, ct))!.Value;
        var ligne = await LignesPersonneAsync(cn, tx, personneAncienne, ct);
        // La première écriture passe par PersonnesRcs : un « Vérifier » s'arrête là, ses contrôles passés, rien d'écrit.
        await PersonnesRcs.ReunirAsync(geste, personneAncienne, personneGardee, ct);
        var deLAncienne = $"IN ({Liste(ligne.Identites)})";
        var dossiers = await ReporterAsync(cn, tx, "rec.DossierRcs", "Id", "IdEntreprise", $"IdEntreprise {deLAncienne}", idAncienne, idGardee, ct);
        var procedures = await ReporterV2Async(cn, tx, "v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_ID_RPRTR",
            $"PRCLL_ID_RPRTR {deLAncienne} OR PRCLL_ID_DSRCS IN ({Liste(dossiers)})", idAncienne, idGardee, ct);
        var preventions = await ReporterV2Async(cn, tx, "v2.PREVENTION", "PREVE_ID_PREVE", "PREVE_ID_RPRTR",
            $"PREVE_ID_RPRTR {deLAncienne} OR PREVE_ID_DSRCS IN ({Liste(dossiers)})", idAncienne, idGardee, ct);
        var parties = await ReporterV2Async(cn, tx, "v2.PARTIE", "PRT_ID_PRT", "PRT_ID_RPRTR", $"PRT_ID_RPRTR {deLAncienne}", idAncienne, idGardee, ct);
        var debiteurs = await ReporterV2Async(cn, tx, "v2.DEBITEUR_END", "DBEND_ID_DBEND", "DBEND_ID_RPRTR", $"DBEND_ID_RPRTR {deLAncienne}", idAncienne, idGardee, ct);
        var ediIs = await ReporterV2Async(cn, tx, "v2.EDI_IS_DEBITEUR", "ISDEB_ID_ISDEB", "ISDEB_ID_RPRTR", $"ISDEB_ID_RPRTR {deLAncienne}", idAncienne, idGardee, ct);
        var ediIm = await ReporterV2Async(cn, tx, "v2.EDI_IM_DEBITEUR", "IMDEB_ID_IMDEB", "IMDEB_ID_RPRTR", $"IMDEB_ID_RPRTR {deLAncienne}", idAncienne, idGardee, ct);
        // Après la réunion, toutes les identités des deux entreprises sont celles de la gardée.
        if (await LectureEntreprises.TableV2Async(cn, tx, "v2.AVOIR_INSCRIPTION", ct))
            await Executer(cn, tx, $"DELETE FROM v2.AVOIR_INSCRIPTION WHERE {PersonnesRcs.MemePersonne("X_AVINS_ID_RPRTR", "@gardee")};", idAncienne, idGardee, ct);

        var objet = $"l'entreprise {Nom(ancienne)} rapprochée de {Nom(gardee)}";
        return new IssueEntreprise(true, null, idGardee, "a supprime", objet, idAncienne.ToString(),
            Avant: new { entreprise = ligne.Lignes, dossiers, procedures, preventions, parties, debiteurs, ediIs, ediIm },
            Apres: new { entrepriseGardee = idGardee, rapprochement = $"{ancienne.Denomination} -> {gardee.Denomination}" });
    }

    // ---------------------------------------------------------------- dissocier

    public static async Task<IssueEntreprise> DissocierAsync(GesteEnCours geste, DemandeDissociation d, CancellationToken ct)
    {
        var (cn, tx) = (geste.Base, geste.Transaction);
        if (await LectureEntreprises.DossierAsync(cn, tx, d.IdDossier, ct) is not { } lu) return IssueEntreprise.Refus(MessageDossierIntrouvable(d.IdDossier));
        if (lu.IdEntreprise is not { } idVisee || await LectureEntreprises.FicheAsync(cn, tx, idVisee, ct) is not { } ancienne)
            return IssueEntreprise.Refus(MessageNonDissociable);
        if (!ancienne.Dissociable) return IssueEntreprise.Refus(MessageNonDissociable);
        var identite = Normaliser(d.Identite ?? IdentiteDe(ancienne));
        if ((Controler(identite) ?? await ListesAsync(cn, tx, identite, ct)) is { } refus) return IssueEntreprise.Refus(refus);
        var idAncienne = ancienne.Id;

        // La nouvelle entreprise : une autre personne, sous l'identité retenue, qui reprend le reste de l'ancienne (adresse, naissance).
        var idNouvelle = await PersonnesRcs.SeparerAsync(geste, idAncienne, Colonnes(identite), ct);
        await Executer(cn, tx, "UPDATE rec.DossierRcs SET IdEntreprise = @gardee WHERE Id = @dossier;", idAncienne, idNouvelle, ct, ("@dossier", d.IdDossier));
        var procedures = await ReporterV2Async(cn, tx, "v2.PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL", "PRCLL_ID_RPRTR",
            $"PRCLL_ID_DSRCS = @dossier AND {PersonnesRcs.MemePersonne("PRCLL_ID_RPRTR", "@ancienne")}", idAncienne, idNouvelle, ct, ("@dossier", d.IdDossier));

        // ULT_DISS_VERIF.cls : ce qui reste sur l'ancienne entreprise, signalé sans refuser.
        var avertissements = new List<string>();
        if (ancienne.Citations.DebiteursInscriptions > 0
            || await LectureEntreprises.CompterAsync(cn, tx, "v2.AVOIR_INSCRIPTION", "X_AVINS_ID_RPRTR", idAncienne, ct) > 0)
            avertissements.Add(AvertissementPrivileges);
        if (ancienne.Citations.Parties > 0) avertissements.Add(AvertissementParties);

        var objet = $"l'entreprise {identite.Denomination} dissociée de {Nom(ancienne)} (dossier {lu.Dossier.NumeroGestion})";
        return new IssueEntreprise(true, null, idNouvelle, "a cree", objet, idNouvelle.ToString(),
            Avant: new { dossier = d.IdDossier, entreprise = idAncienne },
            Apres: new { dossier = d.IdDossier, entreprise = idNouvelle, identite, procedures },
            Avertissements: [.. avertissements]);
    }

    // ---------------------------------------------------------------- corriger

    public static async Task<IssueEntreprise> CorrigerAsync(GesteEnCours geste, CorrectionEntreprise d, CancellationToken ct)
    {
        var (cn, tx) = (geste.Base, geste.Transaction);
        if (await LectureEntreprises.FicheAsync(cn, tx, d.Id, ct) is not { } avant) return IssueEntreprise.Refus(MessageEntrepriseIntrouvable(d.Id));
        if (Controler(d.Identite) is { } refus) return IssueEntreprise.Refus(refus);
        var avantIdentite = IdentiteDe(avant);
        var apresIdentite = Normaliser(d.Identite);
        if (avantIdentite == apresIdentite) return new IssueEntreprise(true, null, avant.Id);   // rien n'a changé : rien n'est écrit
        if (await ListesAsync(cn, tx, apresIdentite, ct) is { } inconnue) return IssueEntreprise.Refus(inconnue);

        var nouvelle = await PersonnesRcs.ChangerPersonneAsync(geste, avant.Id, Colonnes(apresIdentite), ct);
        // ULT_XENTREP.cls : « update inscription set inedt_etat_vax='0101' where inedt_id_inscr in (select top 1 dbend_id_inscr from
        // debiteur_end where dbend_id_rprtr=...) » ; l'ordre, absent de RIG v2, est fixé ici par le numéro du débiteur ; le débiteur est
        // celui de l'une des identités de la personne.
        int? inscription = null;
        if (await LectureEntreprises.TableV2Async(cn, tx, "v2.DEBITEUR_END", ct))
        {
            await using var vax = new SqlCommand($"""
                DECLARE @ins int = (SELECT TOP (1) DBEND_ID_INSCR FROM v2.DEBITEUR_END WHERE {PersonnesRcs.MemePersonne("DBEND_ID_RPRTR", "@id")}
                                    AND DBEND_ID_INSCR IS NOT NULL ORDER BY DBEND_ID_DBEND);
                UPDATE rec.Inscription SET EtatVax = @etat WHERE Id = @ins;
                SELECT CASE WHEN @@ROWCOUNT > 0 THEN @ins END;
                """, cn, tx);
            vax.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = nouvelle });
            vax.Parameters.Add(new SqlParameter("@etat", SqlDbType.VarChar, 4) { Value = EtatVaxARetransmettre });
            inscription = await vax.ExecuteScalarAsync(ct) as int?;
        }
        return new IssueEntreprise(true, null, nouvelle, "a modifie", $"l'entreprise {Nom(avant)}", d.Id.ToString(),
            Avant: avantIdentite, Apres: new { identite = apresIdentite, inscriptionARetransmettre = inscription });
    }

    // ---------------------------------------------------------------- l'identité

    /// <summary>Les bornes de ENTREPRISE de RIG v2 (REC-012_fiches-partagees.sql), plus étroites que celles de rcs.Identite.</summary>
    private static readonly (string Libelle, Func<IdentiteEntreprise, string?> Lire, int Max)[] Bornes =
    [
        ("La civilité", i => i.Civilite, 7), ("La dénomination", i => i.Denomination, 512), ("Le nom", i => i.Patronyme, 70),
        ("Le prénom", i => i.Prenom, 70), ("Le nom d'usage", i => i.NomUsage, 70), ("Le sigle", i => i.Sigle, 128),
        ("La forme juridique", i => i.FormeJuridique, 10), ("Le code NAF", i => i.CodeNaf, 6),
    ];

    /// <summary>Le motif du refus d'une identité ; null si elle s'enregistre.</summary>
    internal static string? Controler(IdentiteEntreprise i)
    {
        if (string.IsNullOrWhiteSpace(i.Civilite)) return "La civilité est obligatoire.";
        if (string.IsNullOrWhiteSpace(i.Denomination)) return "La dénomination est obligatoire.";
        foreach (var (libelle, lire, max) in Bornes)
            if ((lire(i)?.Trim().Length ?? 0) is var n && n > max) return $"{libelle} dépasse {max} caractères ({n} saisis) : rien n'est enregistré.";
        var siren = Siren(i.Siren);
        return siren is null ? null : EcrivainImmatriculation.ControleSiren(siren);
    }

    /// <summary>La civilité et la forme juridique d'une identité contrôlée et normalisée sont-elles dans les listes du greffe (FK_Identite_Civilite,
    /// FK_Identite_FormeJuridique) ? Le motif du refus, null si oui.</summary>
    private static async Task<string?> ListesAsync(SqlConnection cn, SqlTransaction tx, IdentiteEntreprise i, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = @civilite) THEN 1 ELSE 0 END AS bit),
                   CAST(CASE WHEN @forme IS NULL OR EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = @forme) THEN 1 ELSE 0 END AS bit);
            """, cn, tx);
        cmd.Parameters.Add(new SqlParameter("@civilite", SqlDbType.NVarChar, 7) { Value = i.Civilite });
        cmd.Parameters.Add(new SqlParameter("@forme", SqlDbType.NVarChar, 10) { Value = (object?)i.FormeJuridique ?? DBNull.Value });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return !r.GetBoolean(0) ? MessageCiviliteInconnue(i.Civilite!) : !r.GetBoolean(1) ? MessageFormeInconnue(i.FormeJuridique!) : null;
    }

    private static IdentiteEntreprise Normaliser(IdentiteEntreprise i)
        => new(Vide(i.Civilite), Vide(i.Denomination), Vide(i.Patronyme), Vide(i.Prenom), Vide(i.NomUsage), Vide(i.Sigle), Siren(i.Siren),
               Vide(i.FormeJuridique), Vide(i.CodeNaf));

    /// <summary>L'identité actuelle d'une entreprise lue, telle qu'on la corrige (l'écran « Rapprocher des entreprises » y pose la saisie).</summary>
    internal static IdentiteEntreprise IdentiteDe(FicheEntreprise f)
        => new(f.Civilite, f.Denomination, Vide(f.Patronyme), Vide(f.Prenom), Vide(f.NomUsage), Vide(f.Sigle), Siren(f.Siren),
               Vide(f.FormeJuridique), Vide(f.CodeNaf));

    /// <summary>Les colonnes de rcs.Identite d'une identité normalisée ; le SIREN saisi est le SIREN écrit (SirenDeclare), celui de la personne
    /// suit la règle de PersonnesRcs.</summary>
    private static Dictionary<string, object?> Colonnes(IdentiteEntreprise i) => new()
    {
        ["Civilite"] = i.Civilite, ["Denomination"] = i.Denomination, ["Patronyme"] = i.Patronyme, ["Prenom"] = i.Prenom, ["NomUsage"] = i.NomUsage,
        ["Sigle"] = i.Sigle, ["SirenDeclare"] = i.Siren, ["FormeJuridique"] = i.FormeJuridique, ["CodeNaf"] = i.CodeNaf,
    };

    private static string? Siren(string? s) => Vide(s?.Replace(" ", "", StringComparison.Ordinal));
    private static string? Vide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ---------------------------------------------------------------- les reports

    /// <summary>Reporte sur <c>@gardee</c> la colonne <paramref name="colonne"/> des lignes de <paramref name="table"/> (table de RIG v2
    /// nommee avec son schema, « v2.PARTIE ») que <paramref name="ou"/> désigne ; rend leurs clés. Sans la table : rien.</summary>
    private static async Task<int[]> ReporterV2Async(SqlConnection cn, SqlTransaction tx, string table, string cle, string colonne, string ou,
                                                     int ancienne, int gardee, CancellationToken ct, params (string Nom, int Valeur)[] autres)
        => await LectureEntreprises.TableV2Async(cn, tx, table, ct)
            ? await ReporterAsync(cn, tx, table, cle, colonne, ou, ancienne, gardee, ct, autres)
            : [];

    private static async Task<int[]> ReporterAsync(SqlConnection cn, SqlTransaction tx, string table, string cle, string colonne, string ou,
                                                   int ancienne, int gardee, CancellationToken ct, params (string Nom, int Valeur)[] autres)
    {
        await using var cmd = new SqlCommand($"""
            DECLARE @ids TABLE (Id int);
            UPDATE {table} SET [{colonne}] = @gardee OUTPUT INSERTED.[{cle}] INTO @ids WHERE {ou};
            SELECT Id FROM @ids ORDER BY Id;
            """, cn, tx);
        Parametres(cmd, ancienne, gardee, autres);
        var ids = new List<int>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        return [.. ids];
    }

    private static async Task Executer(SqlConnection cn, SqlTransaction tx, string sql, int ancienne, int gardee, CancellationToken ct,
                                       params (string Nom, int Valeur)[] autres)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        Parametres(cmd, ancienne, gardee, autres);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static void Parametres(SqlCommand cmd, int ancienne, int gardee, (string Nom, int Valeur)[] autres)
    {
        cmd.Parameters.Add(new SqlParameter("@ancienne", SqlDbType.Int) { Value = ancienne });
        cmd.Parameters.Add(new SqlParameter("@gardee", SqlDbType.Int) { Value = gardee });
        foreach (var (nom, valeur) in autres) cmd.Parameters.Add(new SqlParameter(nom, SqlDbType.Int) { Value = valeur });
    }

    /// <summary>La personne <paramref name="personne"/> et chacune de ses identités, colonne par colonne, pour le journal (« Avant » d'un
    /// rapprochement) ; et les numéros de ces identités.</summary>
    private static async Task<(object Lignes, int[] Identites)> LignesPersonneAsync(SqlConnection cn, SqlTransaction tx, int personne, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT * FROM rcs.Personne WHERE Id = @p; SELECT * FROM rcs.Identite WHERE IdPersonne = @p ORDER BY Id;", cn, tx);
        cmd.Parameters.Add(new SqlParameter("@p", SqlDbType.Int) { Value = personne });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var personneLue = (await LireLignesAsync(r, ct)).FirstOrDefault();
        await r.NextResultAsync(ct);
        var identites = await LireLignesAsync(r, ct);
        return (new { personne = personneLue, identites }, [.. identites.Select(l => (int)l["Id"]!)]);
    }

    private static async Task<List<Dictionary<string, object?>>> LireLignesAsync(SqlDataReader r, CancellationToken ct)
    {
        var lignes = new List<Dictionary<string, object?>>();
        while (await r.ReadAsync(ct))
        {
            var ligne = new Dictionary<string, object?>();
            for (var i = 0; i < r.FieldCount; i++) ligne[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            lignes.Add(ligne);
        }
        return lignes;
    }

    /// <summary>« 0 » quand la liste est vide : <c>IN (0)</c> ne désigne aucune ligne (les identifiants commencent à 1).</summary>
    private static string Liste(int[] ids) => ids.Length == 0 ? "0" : string.Join(",", ids);

    private static string Nom(FicheEntreprise f)
        => f.Dossiers.Length > 0 ? $"{f.Denomination} ({string.Join(", ", f.Dossiers.Select(x => x.NumeroGestion))})" : f.Denomination;
}
