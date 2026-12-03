using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'ANNONCE BODACC D'UNE ACTION RCS COMME RIG v2 (plan-0b5d53ce, lot 4, socle « courriers, certificats et BODACC », 03/12/2026) : la ligne
/// v2.BODACC « a envoyer » et son detail v2.BODACC_RCS_XML, rattachees a l'action du registre (ACTION_RCS.ACTRC_ID_BDCRC, rec.ActionRegistre.
/// IdAnnonceBodacc), que le flux BODACC de RIG v2 reprend (bordereau, XML, envoi). La V3 n'appelle aucun service : elle pose l'annonce.
/// Premier utilisateur : EcrivainComptesAnnuels.cs (DCA d'une personne morale).
///
/// SOURCE (ancien RIG ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier) : DossierRCS.AddDCA appelle ActionRcs.AddBodaccDCA pour
/// une personne morale (_Dossier\DossierRCS.cs:268-272) ; AddBodaccDCA (ActionRcs\ActionRcs.cs:257-333) :
///   - l'en-tete (Bodacc) : le type BODACC de personne morale de l'evenement (CODE_EVENEMENT_RCS.R_CODEEVENEM_BODACC_PM1), le montant, la
///     monnaie et le code du tarif en cours de ce type (TYPE_BODACC.R_TYPEBODACC_TARIF_EN_COURS -> CODE_TARIF_BODACC), l'etat « 1 » a
///     envoyer, « 7 » en attente du SIREN quand le dossier n'en a pas (Bodacc.ETAT_BODACC, Bodacc\Bodacc.cs:18-28), l'annonce « C » ;
///     les cases a 0 de la table (prealable, etat electronique, AP sur NI, controle qualite verifie) ;
///   - le detail (BodaccRCSXml) : la lettre du type RCS (TypeRcs.Lettre : B pour B1..D2), la denomination d'usage (200 caracteres), la
///     forme juridique et le sigle de l'inscrit PM, l'adresse de l'etablissement referent (le siege, FT 14179 : EtablissementReferent,
///     DossierRCS.cs:868-890), le descriptif, les oppositions « . », la categorie BODACC de personne morale de l'evenement
///     (R_CODEEVENEM_BODACC_CATEGORIE_PM), la date de cloture, le code du greffe.
///   Lu dans RIG_DEV le 03/12/2026 (action 1550632, DCA D2632700087 de NVO RH) : C0331, 25, EUR, tarif 6, etat 1, annonce C ; B, « NVO RH »,
///   AS, siege 864223, « . », DCA, 31/12/2025, code greffe 9995.
/// LECTURE V3 : l'inscrit PM est v2.INSCRIT_PM ; un dossier qui n'en a pas (RIG v2 s'arreterait sur InscritPM nul) prend la denomination, la
/// forme et le sigle de son entreprise (rec.Entreprise, la fiche ENTREPRISE de RIG v2). L'etablissement referent d'une personne morale :
/// le premier siege (type SPM ou HRM) non supprime de v2.ETABLISSEMENT, comme InjonctionsIsurv.DossierAsync ; le code du greffe, celui de sa
/// reprise (commun.Reprise.CodeGreffe, comme EcrivainBornes).
/// NON REPRIS (nomme) : l'etablissement « premier du ressort » d'une societe etrangere ou d'un dossier de type 2 (IsSiegeEtranger, isType1) --
/// la V3 prend le siege ; le descriptif de la presentation simplifiee (pas de case dans la saisie V3).
/// </summary>
internal static class BodaccV2
{
    /// <summary>L'etat « a envoyer » et « en attente du SIREN » (Bodacc.ETAT_BODACC, Bodacc.cs:19, :22).</summary>
    internal const string AEnvoyer = "1", AttenteSiren = "7";

    /// <summary>Le descriptif d'un DCA (ActionRcs.cs:326-327) : bilan confidentiel, ou resultat confidentiel (qui l'emporte, ecrit apres).</summary>
    internal static string? DescriptifDca(bool bilanConfidentiel, bool resultatConfidentiel) =>
        resultatConfidentiel ? "Les comptes annuels sont accompagnés d'une déclaration de confidentialité en application du premier ou deuxième alinéa de l'article L. 232-25."
        : bilanConfidentiel ? "Les comptes annuels sont accompagnés d'une déclaration de confidentialité en application du premier alinéa de l'article L. 232-25."
        : null;

    /// <summary>Ce que l'annonce reprend de l'evenement et du dossier, lu avant toute ecriture.</summary>
    internal sealed record Annonce(string Type, double? Cout, string? Monnaie, string? Tarif, string Etat, string? Categorie, string StatutRcs,
                                   string? Denomination, string? Forme, string? Sigle, int? AdresseSiege, string? CodeGreffe);

    /// <summary>
    /// CONTROLE, avant toute ecriture : l'annonce de l'evenement <paramref name="evenement"/> pour le dossier <paramref name="dossier"/> --
    /// son type BODACC de personne morale et le tarif en cours, la categorie ; le dossier (SIREN, inscrit PM, siege). RIG v2 ne pose pas
    /// d'annonce sans type BODACC (codeEvenement.TypeBodaccPM1, ActionRcs.cs:262) : rend le refus qui le dit.
    /// </summary>
    internal static async Task<(Annonce? Annonce, string? Refus)> PreparerAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, string evenement,
        CancellationToken ct)
    {
        var (annonce, refus) = await EvenementAsync(geste, evenement, ct);
        if (annonce is null) return (null, refus);
        return await DossierAsync(geste, annonce, dossier, ct);
    }

    /// <summary>
    /// CONTROLE, avant toute ecriture : le type BODACC de personne morale de l'evenement <paramref name="evenement"/>, sa categorie et le tarif
    /// en cours de ce type (ActionRcs.cs:262-275) -- la partie de <see cref="PreparerAsync"/> qui ne lit pas le dossier, seule possible avant
    /// qu'une immatriculation l'ait cree (EcrivainImmatriculation.cs). Rend le refus de RIG v2 sans type BODACC.
    /// </summary>
    internal static async Task<(Annonce? Annonce, string? Refus)> EvenementAsync(GesteEnCours geste, string evenement, CancellationToken ct)
    {
        var evts = await EditionsV2.ColonnesAsync(geste, "v2.CODE_EVENEMENT_RCS", ct);
        var types = await EditionsV2.ColonnesAsync(geste, "v2.TYPE_BODACC", ct);
        var tarifs = await EditionsV2.ColonnesAsync(geste, "v2.CODE_TARIF_BODACC", ct);
        if (!evts.Contains("R_CODEEVENEM_BODACC_PM1") || (await EditionsV2.ColonnesAsync(geste, "v2.BODACC", ct)).Count == 0)
            return (null, SansType(evenement));
        string T(HashSet<string> c, string alias, string nom) => c.Contains(nom) ? $"{alias}.{nom}" : "NULL";
        Annonce? annonce = null;
        await using (var r = await geste.LireAsync($"""
            SELECT RTRIM(e.R_CODEEVENEM_BODACC_PM1) AS Type, {T(evts, "e", "R_CODEEVENEM_BODACC_CATEGORIE_PM")} AS Categorie,
                   {(types.Contains("R_TYPEBODACC_TARIF_EN_COURS") && tarifs.Count > 0 ? "t.R_CODETARIFB_VALEUR" : "NULL")} AS Tarif,
                   {(tarifs.Count > 0 ? T(tarifs, "t", "R_CODETARIFB_MONTANT") : "NULL")} AS Montant,
                   {(tarifs.Count > 0 ? T(tarifs, "t", "R_CODETARIFB_MONNAIE") : "NULL")} AS Monnaie
            FROM v2.CODE_EVENEMENT_RCS AS e
            {(types.Contains("R_TYPEBODACC_TARIF_EN_COURS") && tarifs.Count > 0
                ? "LEFT JOIN v2.TYPE_BODACC AS b ON b.R_TYPEBODACC_VALEUR = e.R_CODEEVENEM_BODACC_PM1 LEFT JOIN v2.CODE_TARIF_BODACC AS t ON t.R_CODETARIFB_VALEUR = b.R_TYPEBODACC_TARIF_EN_COURS"
                : "")}
            WHERE e.R_CODEEVENEM_VALEUR = @e
            """, ct, new SqlParameter("@e", evenement)))
            if (await r.ReadAsync(ct) && FormeLigne.Texte(r, "Type") is { Length: > 0 } type)
                annonce = new Annonce(type, r["Montant"] is DBNull ? null : Convert.ToDouble(r["Montant"], CultureInfo.InvariantCulture),
                    Opt(r, "Monnaie"), Opt(r, "Tarif"), "", Opt(r, "Categorie"), "", null, null, null, null, null);
        return annonce is null ? (null, SansType(evenement)) : (annonce, null);
    }

    /// <summary>L'annonce <paramref name="annonce"/> completee du dossier <paramref name="dossier"/> (SIREN, inscrit PM, siege).</summary>
    private static async Task<(Annonce? Annonce, string? Refus)> DossierAsync(GesteEnCours geste, Annonce annonce, DepotsRcsV2.EntiteRcs dossier,
        CancellationToken ct)
    {
        // Le dossier : SIREN, inscrit PM (sinon l'entreprise), siege, lettre du type RCS (B1..D2 -> B, TYPE_RCS.Lettre).
        var pm = await EditionsV2.ColonnesAsync(geste, "v2.INSCRIT_PM", ct);
        var etab = await EditionsV2.ColonnesAsync(geste, "v2.ETABLISSEMENT", ct);
        var aPm = pm.Contains("INSPM_ID_DSRCS");
        string P(string nom) => aPm && pm.Contains(nom) ? $"pm.{nom}" : "NULL";
        var siege = etab.Contains("ETBLS_ID_DSRCS") && etab.Contains("ETBLS_TYPE_ADRESSE")
            ? $"(SELECT TOP (1) et.ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT AS et WHERE et.ETBLS_ID_DSRCS = d.Id AND et.ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM'){(etab.Contains("ETBLS_SUPPRIME") ? " AND et.ETBLS_SUPPRIME = 0" : "")} ORDER BY et.ETBLS_ID_ETBLS)"
            : "NULL";
        await using (var r = await geste.LireAsync($"""
            SELECT CONVERT(bit, CASE WHEN NULLIF(LTRIM(RTRIM(d.Siren)), '') IS NULL THEN 0 ELSE 1 END) AS AvecSiren,
                   CONVERT(bit, {(aPm ? "CASE WHEN pm.INSPM_ID_DSRCS IS NULL THEN 0 ELSE 1 END" : "0")}) AS AvecPm,
                   {P("INSPM_DENOMINATION_USAGE")} AS DenominationPm, {P("INSPM_FORME_JURIDIQUE_UTI")} AS FormePm, {P("INSPM_SIGLE")} AS SiglePm,
                   e.Denomination, e.FormeJuridique, e.Sigle, {siege} AS Siege,
                   (SELECT TOP (1) rp.CodeGreffe FROM commun.Reprise AS rp ORDER BY rp.ReprisLe DESC, rp.Id DESC) AS CodeGreffe
            FROM rec.DossierRcs AS d LEFT JOIN rec.Entreprise AS e ON e.Id = d.IdEntreprise
            {(aPm ? "OUTER APPLY (SELECT TOP (1) x.* FROM v2.INSCRIT_PM AS x WHERE x.INSPM_ID_DSRCS = d.Id ORDER BY x.INSPM_ID_INSPM) AS pm" : "")}
            WHERE d.Id = @d
            """, ct, new SqlParameter("@d", dossier.Id)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Aucun dossier RCS ne porte l'identifiant {dossier.Id} dans la base du greffe.");
            var avecPm = r["AvecPm"] is true;
            var denomination = avecPm ? Opt(r, "DenominationPm") : Opt(r, "Denomination");
            annonce = annonce with
            {
                Etat = r["AvecSiren"] is true ? AEnvoyer : AttenteSiren,
                StatutRcs = dossier.TypeRcs.Length > 0 ? dossier.TypeRcs[..1] : "",
                Denomination = denomination is { Length: > 200 } ? denomination[..200] : denomination,
                Forme = avecPm ? Opt(r, "FormePm") : Opt(r, "FormeJuridique"),
                Sigle = avecPm ? Opt(r, "SiglePm") : Opt(r, "Sigle"),
                AdresseSiege = r["Siege"] is DBNull ? null : Convert.ToInt32(r["Siege"], CultureInfo.InvariantCulture),
                CodeGreffe = Opt(r, "CodeGreffe"),
            };
        }
        return (annonce, null);
    }

    private static string? Opt(SqlDataReader r, string colonne) => FormeLigne.Texte(r, colonne) is { Length: > 0 } s ? s.Trim() : null;

    /// <summary>Le refus d'un evenement sans type BODACC de personne morale.</summary>
    internal static string SansType(string evenement)
        => $"L'événement RCS « {evenement} » n'a pas de type BODACC de personne morale (CODE_EVENEMENT_RCS) : RIG v2 ne peut pas poser son annonce, rien n'est enregistré.";

    /// <summary>
    /// ECRIT l'annonce preparee de l'action <paramref name="idAction"/> : la ligne v2.BODACC, son detail v2.BODACC_RCS_XML (date de cloture
    /// et descriptif de l'evenement), et le lien de l'action (rec.ActionRegistre.IdAnnonceBodacc, ACTRC_ID_BDCRC). Rend l'id de l'annonce.
    /// </summary>
    internal static async Task<int> EcrireAsync(GesteEnCours geste, Annonce a, int idAction, DateTime? dateCloture, string? descriptif,
        CancellationToken ct)
    {
        var entete = await EditionsV2.ColonnesAsync(geste, "v2.BODACC", ct);
        var id = await geste.InsererAsync("v2.BODACC", "BDCCR_ID_BDCRC", new Dictionary<string, object?>
        {
            ["BDCCR_TYPE_BODACC"] = a.Type, ["BDCCR_COUT_BODACC"] = a.Cout, ["BDCCR_MONNAIE"] = a.Monnaie, ["BDCCR_TARIF_BO_APPLIQUE"] = a.Tarif,
            ["BDCCR_ETAT_BODACC"] = a.Etat, ["BDCCR_TYPE_ANNONCE"] = "C", ["BDCCR_BODACC_PREALABLE"] = false, ["BDCCR_ETAT_ELECT"] = false,
            ["BDCCR_AP_SUR_NI"] = false, ["BDCCR_CONTROLE_QUALITE_VERIFIE"] = false,
        }.Where(v => entete.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        var detail = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML", ct);
        if (detail.Count > 0)
            await geste.InsererAsync("v2.BODACC_RCS_XML", "BDCRCX_ID_BDCRCX", new Dictionary<string, object?>
            {
                ["BDCRCX_ID_BDCRC"] = id, ["BDCRCX_STATUT_RCS"] = a.StatutRcs, ["BDCRCX_DENOMINATION_USAGE"] = a.Denomination,
                ["BDCRCX_FORME_JURIDIQUE_UTI"] = a.Forme, ["BDCRCX_SIGLE"] = a.Sigle, ["BDCRCX_ID_ADRBS_SP"] = a.AdresseSiege,
                ["BDCRCX_DESCRIPTIF"] = descriptif, ["BDCRCX_OPPOSITIONS"] = ".", ["BDCRCX_BODACC_CATEGORIE"] = a.Categorie,
                ["BDCRCX_DATE_CLOTURE"] = dateCloture, ["BDCRCX_CODE_GREFFE"] = a.CodeGreffe, ["BDCRCX_VARIABLE"] = false, ["BDCRCX_RADIATION"] = false,
            }.Where(v => detail.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        await geste.EcrireAsync("UPDATE rec.ActionRegistre SET IdAnnonceBodacc = @b WHERE Id = @a", ct,
            new SqlParameter("@b", id), new SqlParameter("@a", idAction));
        return id;
    }

    /// <summary>Ce que l'annonce d'une IMMATRICULATION publie en plus (lot 11 du plan-0b5d53ce) : le capital, l'activite, le debut
    /// d'activite et une phrase par dirigeant (<see cref="PhraseDirigeant"/>).</summary>
    internal sealed record Immatriculation(decimal? Capital, string? Monnaie, bool CapitalVariable, string? Activite, DateTime? DebutActivite,
                                           IReadOnlyList<string> Administration);

    /// <summary>
    /// La phrase BODACC d'un dirigeant personne physique a l'immatriculation (PublierDirigeantPP, VB6\Bin Ult\ULT_CPETIOT\ULT_GERBODIMR.cls:
    /// 3229-3260) : « fonction developpee : PATRONYME Prenoms nom d'usage : X. », premiere lettre en majuscule. Lu dans RIG_DEV (BODACC
    /// 743799 de A PLUS DANS LE BUS) : « Président : BREBION Arnaud Jean-Claude nom d'usage : BREBION. ».
    /// </summary>
    internal static string PhraseDirigeant(string fonctionDeveloppee, string patronyme, string prenoms, string? nomUsage)
    {
        var texte = string.Join(" ", new[] { $"{fonctionDeveloppee} :", patronyme, prenoms, string.IsNullOrWhiteSpace(nomUsage) ? "" : $"nom d'usage : {nomUsage}" }
            .Where(m => m.Trim().Length > 0).Select(m => m.Trim())).Trim();
        return texte.Length == 0 ? "" : char.ToUpper(texte[0], CultureInfo.GetCultureInfo("fr-FR")) + texte[1..] + ".";
    }

    /// <summary>
    /// ECRIT l'annonce d'une immatriculation (le type BODACC de l'evenement de creation, A0020 pour CCREB dans RIG_DEV) : la ligne v2.BODACC,
    /// son detail v2.BODACC_RCS_XML et un v2.BODACC_RCS_XML_DET « DIRI » par dirigeant, puis le lien de l'action. Le detail suit ce que RIG v2
    /// ecrit pour une B1_C (GERBODIMR « Gère le bodacc Immat-Modif-Rad » ; lu dans RIG_DEV le 03/12/2026, BODACC 743799 : statut B, denomination,
    /// forme, montant du capital et variable, activite declaree, adresse du siege, debut d'activite, categorie CPMI, code greffe, sans
    /// oppositions ni date de cloture). <paramref name="a"/> est complete par l'ecrivain (etat, statut, denomination, forme, sigle, siege).
    /// </summary>
    internal static async Task<int> EcrireImmatriculationAsync(GesteEnCours geste, Annonce a, int idAction, Immatriculation i, CancellationToken ct)
    {
        var entete = await EditionsV2.ColonnesAsync(geste, "v2.BODACC", ct);
        var id = await geste.InsererAsync("v2.BODACC", "BDCCR_ID_BDCRC", new Dictionary<string, object?>
        {
            ["BDCCR_TYPE_BODACC"] = a.Type, ["BDCCR_COUT_BODACC"] = a.Cout, ["BDCCR_MONNAIE"] = a.Monnaie, ["BDCCR_TARIF_BO_APPLIQUE"] = a.Tarif,
            ["BDCCR_ETAT_BODACC"] = a.Etat, ["BDCCR_TYPE_ANNONCE"] = "C", ["BDCCR_BODACC_PREALABLE"] = false, ["BDCCR_ETAT_ELECT"] = false,
            ["BDCCR_AP_SUR_NI"] = false, ["BDCCR_CONTROLE_QUALITE_VERIFIE"] = false,
        }.Where(v => entete.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        var detail = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML", ct);
        if (detail.Count > 0)
        {
            var idDetail = await geste.InsererAsync("v2.BODACC_RCS_XML", "BDCRCX_ID_BDCRCX", new Dictionary<string, object?>
            {
                ["BDCRCX_ID_BDCRC"] = id, ["BDCRCX_STATUT_RCS"] = a.StatutRcs, ["BDCRCX_DENOMINATION_USAGE"] = a.Denomination,
                ["BDCRCX_FORME_JURIDIQUE_UTI"] = a.Forme, ["BDCRCX_SIGLE"] = a.Sigle, ["BDCRCX_ID_ADRBS_SP"] = a.AdresseSiege,
                ["BDCRCX_MONTANT"] = i.Capital, ["BDCRCX_MONNAIE"] = i.Capital is null ? null : i.Monnaie, ["BDCRCX_VARIABLE"] = i.CapitalVariable,
                ["BDCRCX_ACTIVITE_DECLAREE"] = i.Activite, ["BDCRCX_DATE_DEBUT_ACTIVITE"] = i.DebutActivite, ["BDCRCX_RADIATION"] = false,
                ["BDCRCX_BODACC_CATEGORIE"] = a.Categorie, ["BDCRCX_CODE_GREFFE"] = a.CodeGreffe,
            }.Where(v => detail.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            var det = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML_DET", ct);
            if (det.Contains("BDCRCXD_ID_BDCRCX"))
                foreach (var phrase in i.Administration.Where(p => p.Length > 0))
                    await geste.InsererAsync("v2.BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCXD", new Dictionary<string, object?>
                    {
                        ["BDCRCXD_ID_BDCRCX"] = idDetail, ["BDCRCXD_TYPE_DETAIL"] = "DIRI", ["BDCRCXD_ADMINISTRATION"] = phrase,
                        ["BDCRCXD_NON_INSCRIT"] = false, ["BDCRCXD_PM"] = false,
                    }.Where(v => det.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        }
        await geste.EcrireAsync("UPDATE rec.ActionRegistre SET IdAnnonceBodacc = @b WHERE Id = @a", ct,
            new SqlParameter("@b", id), new SqlParameter("@a", idAction));
        return id;
    }

    /// <summary>Le code du greffe de la base (celui de sa reprise, commun.Reprise.CodeGreffe), comme <see cref="PreparerAsync"/>.</summary>
    internal static async Task<string?> CodeGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if (await EditionsV2.ColonnesAsync(geste, "commun.Reprise", ct) is not { Count: > 0 }) return null;
        await using var r = await geste.LireAsync("SELECT TOP (1) rp.CodeGreffe FROM commun.Reprise AS rp ORDER BY rp.ReprisLe DESC, rp.Id DESC", ct);
        return await r.ReadAsync(ct) ? Opt(r, "CodeGreffe") : null;
    }

    /// <summary>Le compte rendu du message du geste.</summary>
    internal static string Message(Annonce a) => a.Etat == AttenteSiren
        ? $"annonce BODACC {a.Type} en attente du SIREN" : $"annonce BODACC {a.Type} à envoyer";
}
