using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Recommandes;

/// <summary>
/// LRAR : SAISIR UNE LETTRE RECOMMANDEE POUR UN DOSSIER RCS (lot 7 du plan-9ec7f16d, 23/12/2026), le processus LRAR de RIG v2 (moteur VB6, 1 860 lettres du greffe
/// depuis 2025). L'agent donne le dossier ; le destinataire est propose, il le corrige, ajoute ses references, et l'imprime de La Poste sort.
///
/// SOURCE : la definition du processus dans RIG_DEV (M_ETAPE, M_OPERATION, M_ULT ; `RigV3.Repetition modele-processus --codes LRAR`) et ses programmes :
///   - LE DESTINATAIRE PROPOSE (etape LRAR, RCHDS ; ULT_0LTRECDS.cls) : la denomination d'usage de l'inscrit PM, ou la civilite, le nom et le prenom d'usage de
///     l'inscrit PP ; l'adresse de l'etablissement SPM, EPP, HRM ou HRP (APA pour un agent commercial) ; references 1 = le n° de gestion ;
///   - LES CONTROLES : l'adresse est obligatoire ; « Impossible de générer un recommandé pour une adresse à l'étranger » (ULT_LRVRFADRB.cls) ;
///   - CE QUI S'ECRIT (mesure sur 20 lettres tirees au sort, `lignes-demande`) : la demande LRAR validee du dossier (son n° de gestion en indicatif, le n° du
///     recommande en « les numeros »), son arrivee en mode PTT, son affaire, la COLLECTION « LRAR » du jour, la LETTRE_RECOMMANDEE (taux R1, lettre, avec ou sans
///     accuse), et les editions : l'imprime ILRAR (bac SB3) et le courrier NPAI de l'agent (ECOURRIER_2, ou _3 pour les impots), « Document interne ».
/// EN PLUS DE RIG v2, voulu : l'imprime est PRODUIT par le moteur commun et le pli entre au suivi des recommandes (LettresRecommandees.EcrireLettreAsync : une
/// DEMANDE_EDITION et sa ligne LRAR_INFOS) -- RIG v2 n'inscrivait pas ces plis, leur retour ne pouvait pas s'enregistrer.
/// </summary>
internal static class LettreDossier
{
    /// <summary>Le nom d'ecran du journal des gestes et le code du processus de RIG v2.</summary>
    internal const string Code = "LRAR";

    internal const string Etranger = "Impossible de générer un recommandé pour une adresse à l'étranger", SaisieNom = "Saisissez le nom ou la dénomination du destinataire.",
                          SansDossier = "Choisissez le dossier RCS (son n° de gestion ou son SIREN).";

    private sealed record Lu(DossierDeLettre Vue, int? IdAdresse, bool Etranger);

    /// <summary>Le dossier <paramref name="numero"/> (n° de gestion ou SIREN) et le destinataire que RIG v2 propose ; null : aucun dossier.</summary>
    internal static async Task<DossierDeLettre?> ProposerAsync(SqlConnection cn, string numero, CancellationToken ct) => (await LireAsync(cn, null, numero, ct))?.Vue;

    /// <summary>L'entreprise d'un dossier (n° de gestion ou SIREN), telle que le registre la nomme, et l'adresse de son siège ; null : aucun dossier. Lue aussi par le paraphe des livres.</summary>
    internal sealed record Entreprise(string Designation, int? IdAdresse);

    internal static async Task<Entreprise?> EntrepriseAsync(GesteEnCours geste, string numero, CancellationToken ct)
        => await LireAsync(geste.Base, geste.Transaction, numero, ct) is { } lu
            ? new Entreprise(lu.Vue.Denomination.Length > 0 ? lu.Vue.Denomination : $"{lu.Vue.Nom} {lu.Vue.Prenom}".Trim(), lu.IdAdresse) : null;

    private static async Task<Lu?> LireAsync(SqlConnection cn, SqlTransaction? tx, string numero, CancellationToken ct)
    {
        var cle = numero.Replace(" ", "", StringComparison.Ordinal).Trim().ToUpperInvariant();
        await using var r = await LectureV2.LireAsync(cn, tx, """
            SELECT TOP (1) s.Id, s.NumeroGestion, s.TypeRcs, s.DateRadiation, pm.INSPM_ID_INSPM, pm.INSPM_DENOMINATION_USAGE, pp.INSPP_CIVILITE,
                   COALESCE(NULLIF(pp.INSPP_NOM_USAGE, ''), pp.INSPP_PATRONYME) AS Nom, COALESCE(NULLIF(pp.INSPP_PRENOM_USAGE, ''), pp.INSPP_PRENOMS_ETAT_CIVIL) AS Prenom,
                   a.Id AS IdAdresse, a.NumeroVoie, a.TypeVoie, a.NomVoie, a.SuiteAdresse, a.CodePostal, a.Localite, a.Pays
            FROM rcs.Dossier AS s
            OUTER APPLY (SELECT TOP (1) p.* FROM v2.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.Id ORDER BY p.INSPM_ID_INSPM DESC) AS pm
            OUTER APPLY (SELECT TOP (1) p.* FROM v2.INSCRIT_PP AS p WHERE p.INSPP_ID_DSRCS = s.Id AND pm.INSPM_ID_INSPM IS NULL ORDER BY p.INSPP_ID_INSPP DESC) AS pp
            OUTER APPLY (SELECT TOP (1) e.ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT AS e
                         WHERE e.ETBLS_ID_DSRCS = s.Id AND e.ETBLS_TYPE_ADRESSE IN ('SPM', 'EPP', 'HRM', 'HRP', 'APA') AND ISNULL(e.ETBLS_SUPPRIME, 0) = 0
                         ORDER BY CASE e.ETBLS_TYPE_ADRESSE WHEN 'SPM' THEN 0 WHEN 'EPP' THEN 1 WHEN 'HRM' THEN 2 WHEN 'HRP' THEN 3 ELSE 4 END, e.ETBLS_NUM_ORDRE) AS et
            LEFT JOIN rcs.Adresse AS a ON a.Id = et.ETBLS_ID_ADRBS
            WHERE s.NumeroGestion = @n OR s.Siren = @n
            ORDER BY CASE WHEN s.NumeroGestion = @n THEN 0 ELSE 1 END, CASE WHEN s.DateRadiation IS NULL THEN 0 ELSE 1 END, s.Id DESC
            """, ct, new SqlParameter("@n", cle));
        if (!await r.ReadAsync(ct)) return null;
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        var morale = r["INSPM_ID_INSPM"] is not DBNull;
        int? adresse = r["IdAdresse"] is int i ? i : null;
        var vue = new DossierDeLettre(r.GetInt32(0), T("NumeroGestion"), morale ? "" : T("INSPP_CIVILITE"), morale ? "" : T("Nom"), morale ? "" : T("Prenom"),
            morale ? T("INSPM_DENOMINATION_USAGE") : "",
            adresse is null ? null : new AdresseLettre(T("NumeroVoie"), T("TypeVoie"), T("NomVoie"), T("SuiteAdresse"), T("CodePostal"), T("Localite")),
            T("NumeroGestion"), FormeLigne.DateDe(r, "DateRadiation") is { } radie ? $"Ce dossier est radié depuis le {radie:dd/MM/yyyy}." : null);
        return new Lu(vue, adresse, T("Pays") is not ("" or "FRA"));
    }

    /// <summary>Ecrit la lettre de <paramref name="s"/> et produit son imprime, dans la transaction de <paramref name="geste"/>. Refus : rien d'ecrit.</summary>
    internal static async Task<IssueGeste> SaisirAsync(GesteEnCours geste, string codeGreffe, SaisieLettreDossier s, CancellationToken ct)
    {
        const string section = "Lettre";
        static string N(string? t) => t?.Trim() ?? "";
        if (N(s.Dossier).Length == 0) return IssueGeste.Refuser(IssueGeste.Champ(section, "Dossier RCS", SansDossier));
        if (await LireAsync(geste.Base, geste.Transaction, s.Dossier!, ct) is not { } lu)
            return IssueGeste.Refuser(IssueGeste.Champ(section, "Dossier RCS", $"Aucun dossier RCS ne porte « {N(s.Dossier)} » dans ce greffe."));
        var type = N(s.Type).ToUpperInvariant();
        if (type.Length > 0 && type is not (RoutesRecommandes.AvecAccuse or RoutesRecommandes.Simple))
            return IssueGeste.Refuser(IssueGeste.Champ(section, LettresRecommandees.ChampType, $"« {LettresRecommandees.ChampType} » : LRAR ou LR."));
        var avecAccuse = type != RoutesRecommandes.Simple;
        var npai = N(s.CourrierNpai).ToUpperInvariant();
        if (npai is not ("" or RoutesRecommandes.CourrierNpai or RoutesRecommandes.CourrierNpaiImpots))
            return IssueGeste.Refuser(IssueGeste.Champ(section, "Courrier NPAI", $"« {npai} » n'est pas un courrier NPAI de RIG."));

        var erreurs = new List<ChampEnErreur>();
        var (denomination, nom, prenom, civilite, complement) = (N(s.Denomination), N(s.Nom), N(s.Prenom), N(s.Civilite), N(s.Complement));
        if (denomination.Length == 0 && nom.Length == 0) erreurs.Add(IssueGeste.Champ(section, "Destinataire", SaisieNom));
        var a = s.Adresse is { } x ? new AdresseLettre(N(x.Numero), N(x.TypeVoie).ToUpperInvariant(), N(x.Voie), N(x.Complement), N(x.CodePostal), N(x.Commune)) : null;
        if (a is null || a.Voie.Length + a.Complement.Length == 0 || a.CodePostal.Length == 0 || a.Commune.Length == 0) erreurs.Add(IssueGeste.Champ(section, "Adresse", LettresRecommandees.SaisieAdresse));
        // Les colonnes de LETTRE_RECOMMANDEE : 15 caracteres par reference, comme la case de l'imprime.
        foreach (var (champ, valeur, max) in new[] { ("Référence 1", N(s.Reference1), 15), ("Référence 2", N(s.Reference2), 15), ("Référence 3", N(s.Reference3), 15), ("Dénomination", denomination, 70), ("Nom", nom, 70), ("Prénom", prenom, 35), ("Complément", complement, 70) })
            if (valeur.Length > max) erreurs.Add(IssueGeste.Champ(section, champ, $"« {champ} » : {max} caractères au plus ({valeur.Length} saisis)."));
        if (erreurs.Count > 0) return IssueGeste.Refuser([.. erreurs]);
        // L'adresse du dossier, gardee telle quelle (son identifiant, son pays) ; corrigee par l'agent, elle est saisie en France.
        var inchangee = lu.IdAdresse is not null && lu.Vue.Adresse == a;
        if (inchangee && lu.Etranger) return IssueGeste.Refuser(IssueGeste.Champ(section, "Adresse", Etranger));
        if (!inchangee && a!.TypeVoie.Length > 0)
        {
            await using var voie = await geste.LireAsync("SELECT COUNT(*) FROM ref.TypeVoie WHERE Code = @c", ct, new SqlParameter("@c", a.TypeVoie));
            if (await voie.ReadAsync(ct) && voie.GetInt32(0) == 0) return IssueGeste.Refuser(IssueGeste.Champ(section, "Adresse", $"« {a.TypeVoie} » n'est pas un type de voie de RIG (R, AV, BD, PL…)."));
        }
        if (!avecAccuse && await LettresRecommandees.PlageNonCommandeeAsync(geste.Base, geste.Transaction, ct)) return IssueGeste.Refuser(LettresRecommandees.SansPlage);

        var idAdresse = inchangee ? lu.IdAdresse!.Value : await DirigeantsV2.AdresseAsync(geste, a!.Numero, a.TypeVoie, a.Voie, a.Complement, a.CodePostal, a.Commune, ct);
        var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE", new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        // Une demande que RIG v2 ne nomme pas.
        var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, Code, null, affaire, ct, modeArrivee: "PTT");
        if (demande is null) return IssueGeste.Refuser(refus!);

        var designation = denomination.Length > 0 ? denomination : string.Join(" ", new[] { civilite is "PM" or "ND" ? "" : civilite, nom, prenom }.Where(p => p.Length > 0));
        var lignes = (await EditionsEvenement.BlocAdresseAsync(geste, idAdresse, ct)).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (complement.Length > 0) lignes.Insert(0, complement);
        var (lettre, refusLettre) = await LettresRecommandees.EcrireLettreAsync(geste, codeGreffe, avecAccuse, demande.Id, demande.Numero, designation, lignes, designation, ct,
            [N(s.Reference1), N(s.Reference2), N(s.Reference3)]);
        if (lettre is null) return IssueGeste.Refuser(refusLettre!);
        // RIG v2 l'ecrit comme La Poste l'imprime : « 2C 034 738 4568 0 ».
        var numero = Editions.BordereauLrar.Identifiant(lettre.Numero);

        int? collection = null;
        if (await DemandeClotureeV2.TableAsync(geste, "v2.COLLECTION", ct))
            collection = await geste.InsererAsync("v2.COLLECTION", "CLLCT_ID_CLLCT", new Dictionary<string, object?> { ["CLLCT_LIBELLE"] = "LRAR", ["CLLCT_DATE_CREATION"] = geste.Maintenant.Date }, ct);
        await geste.InsererAsync("v2.LETTRE_RECOMMANDEE", "LTREC_ID_LTREC", new Dictionary<string, object?>
        {
            ["LTREC_ID_ADRBS"] = idAdresse, ["LTREC_ID_DSRCS"] = lu.Vue.IdDossier, ["LTREC_ID_CLLCT"] = collection, ["LTREC_NUM_RECOMMANDE"] = numero, ["LTREC_DATE"] = geste.Maintenant.Date,
            ["LTREC_CIVILITE"] = Vide(civilite), ["LTREC_NOM"] = Vide(nom), ["LTREC_PRENOM"] = Vide(prenom), ["LTREC_DENOMINATION"] = Vide(denomination), ["LTREC_COMPLEMENT_NOM"] = Vide(complement),
            ["LTREC_REFERENCES_1"] = Vide(N(s.Reference1)), ["LTREC_REFERENCES_2"] = Vide(N(s.Reference2)), ["LTREC_REFERENCES_3"] = Vide(N(s.Reference3)),
            ["LTREC_AVEC_ACCUSE_RECEPTION"] = avecAccuse, ["LTREC_TAUX_RECOMMANDATION"] = "R1", ["LTREC_LETTRE"] = true,
        }, ct);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ID_DSRCS = @s, DMND_NUM_INDICATIF = @g, DMND_LES_NUMEROS = @n, DMND_ID_AUTRE = @c, DMND_FOCUS = 1, DMND_DATE_MODIFICATION = DMND_DATE_CREATION WHERE DMND_ID_DMND = @d
            """, ct, new SqlParameter("@s", lu.Vue.IdDossier), new SqlParameter("@g", lu.Vue.Numero), new SqlParameter("@n", numero), new SqlParameter("@c", (object?)collection ?? DBNull.Value),
            new SqlParameter("@d", demande.Id));
        await EditionsV2Async(geste, demande.Id, avecAccuse, npai, ct);

        return new IssueGeste.Fait($"Lettre recommandée{(avecAccuse ? " avec AR" : "")} n° {numero} enregistrée au dossier {lu.Vue.Numero} pour {designation}, imprimé produit (demande {demande.Numero}).",
            [.. lettre.Traces, new TraceGeste("dossier", $"la lettre recommandée {numero} du dossier {lu.Vue.Numero}", demande.Id.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Demande = demande.Numero, Dossier = lu.Vue.Numero, Destinataire = designation, References = new[] { s.Reference1, s.Reference2, s.Reference3 }, CourrierNpai = npai })],
            [EditionsV2.Texte(lettre.IdEdition)]) { Editions = [lettre.Edition] };
    }

    /// <summary>Les lignes d'edition du tableau de RIG v2 : l'imprime (rang 1 sans accuse, 2 avec), le courrier NPAI (rang 3, ou 4 pour les impots), chacune a son destinataire.</summary>
    private static async Task EditionsV2Async(GesteEnCours geste, int demande, bool avecAccuse, string npai, CancellationToken ct)
    {
        var utilisateur = await DemandeClotureeV2.UtilisateurV2Async(geste, ct);
        var imprime = await DestinataireAsync(geste, null, ct);
        await LignesEditionV2.AjouterAsync(geste, demande, avecAccuse ? "ILRAR_2_IMP" : "ILRAR_1_IMP", (short)(avecAccuse ? 2 : 1), null, "sceau-et-signature", ct, bac: "SB3", idDestinataire: imprime, idUtilisateur: utilisateur);
        if (npai.Length == 0) return;
        // « Document interne | Ne pas expédier » : la regle de destinataire PROXIMITE du moteur.
        var interne = await DestinataireAsync(geste, "Document interne|Ne pas expédier|   | - |", ct);
        var impots = npai == RoutesRecommandes.CourrierNpaiImpots;
        var ligne = await LignesEditionV2.AjouterAsync(geste, demande, impots ? "ECOURRIER_3_IMP" : "ECOURRIER_2_IMP", (short)(impots ? 4 : 3), null, "sceau-et-signature", ct, idDestinataire: interne, idUtilisateur: utilisateur);
        if (await DemandeClotureeV2.ColonneAsync(geste, "v2.LIGNE_EDITION", "LGEDT_REGLE_DESTINATAIRE", ct))
            await geste.EcrireAsync("UPDATE v2.LIGNE_EDITION SET LGEDT_REGLE_DESTINATAIRE = 'PROXIMITE' WHERE LGEDT_ID_LGEDT = @l", ct, new SqlParameter("@l", ligne));
    }

    private static Task<int> DestinataireAsync(GesteEnCours geste, string? interne, CancellationToken ct)
        => geste.InsererAsync("v2.INFO_DESTINATAIRE", "INFDS_ID_INFDS", new Dictionary<string, object?>
        {
            ["INFDS_TRANSMISSION"] = "IMP", ["INFDS_FORMAT_NON_STRUCTURE"] = true, ["INFDS_CLIENT"] = interne is null, ["INFDS_LOT_PRET"] = false, ["INFDS_LOT_TRANSMIS"] = false,
            ["INFDS_NOM_DESTINATAIRE"] = interne is null ? null : "Document interne", ["INFDS_COMPLEMENT_NOM"] = interne is null ? null : "Ne pas expédier",
            ["INFDS_BLOC_ADRESSE"] = interne, ["INFDS_TYPE_ADRESSE"] = interne is null ? null : "I",
        }, ct);

    private static string? Vide(string t) => t.Length == 0 ? null : t;
}
