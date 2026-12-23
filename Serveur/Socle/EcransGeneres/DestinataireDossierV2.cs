using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE DESTINATAIRE D'UN COURRIER ADRESSE A UN DOSSIER RCS, COMME RIG v2 (lot 7 du plan-0b5d53ce, 03/12/2026) : la designation et le bloc
/// adresse que les relances (PROC_RSURV.GenererLesEditionsRelance, SURVEILLANCES\PROC_RSURV\PROC_RSURV.cs:383-404) et les rappels RBE
/// (PROC_SRBE_RAPPEL.cs:175-176) posent sur leur demande d'edition (DMNED_DESIGNATION_DESTINATAIRE, DMNED_BLOC_ADRESSE_DESTINATAIRE).
/// SOURCE (RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier) :
///   - L'ETABLISSEMENT REFERENT (DossierRCS._LoadEtablissementReferent, _Dossier\DossierRCS.cs:874-893) : dossier AC, personne
///     physique, dossier de type 2 ou siege etranger -> le premier etablissement du ressort ; personne morale de type 1 -> le siege
///     (ETABLISSEMENT SPM ou HRM non supprime, :907-918). Premier etablissement du ressort (:934-950) : EPP, EPM, ESM, APA, puis EC, puis
///     SPM, non supprime, du greffe (ETBLS_CODE_GREFFE vide ou celui de INFO_GREFFE.CODE_GREFFE_POURADRESSE), par numero d'ordre ;
///     siege etranger : la forme juridique « siege etranger » toujours, ou parfois avec un siege hors de France (SiegeAsync) ;
///   - LE BLOC ADRESSE (AdresseBase.AdresseMultiLignesPourEdition) : EditionsEvenement.BlocAdresseAsync ;
///   - LE PREMIER DIRIGEANT (DossierRCS.GetDirigeantsRepresentantLegauxVivants, premier par numero d'ordre) : une personne morale dont
///     le premier dirigeant est une personne physique domiciliee a l'adresse de l'etablissement referent recoit le courrier « designation
///     <retour> civilite nom prenom du dirigeant » (PROC_RSURV.cs:387-396) ; le reglage DestinataireRelance « D » adresse le courrier AU
///     premier dirigeant, a son adresse (:398-405).
/// </summary>
internal static class DestinataireDossierV2
{
    /// <summary>La designation et le bloc adresse du courrier ; un bloc vide quand le dossier n'a pas d'etablissement referent adresse
    /// (« signalé à l'écran mais reste éditable », FT 15679, PROC_RSURV.cs:384-385).</summary>
    internal sealed record Destinataire(string Designation, string Bloc);

    /// <summary>L'adresse (rcs.Adresse) de l'etablissement referent du dossier <paramref name="idDossier"/> ; null sans etablissement adresse.</summary>
    internal static async Task<int?> AdresseReferentAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        => (await ReferentAsync(geste, idDossier, ct))?.IdAdresse;

    /// <summary>L'etablissement referent (son id) et son adresse, null sans adresse ; <paramref name="SiegeEtranger"/> : le dossier est une
    /// personne morale de type 1 au siege etranger (InscritPM.IsSiegeEtranger, SiegeAsync).</summary>
    internal sealed record Referent(int IdEtablissement, int? IdAdresse, bool SiegeEtranger = false);

    /// <summary>L'etablissement referent du dossier <paramref name="idDossier"/> (en tete) ; null sans etablissement. La fermeture de
    /// l'etablissement referent d'une mention d'office (DossierRCS.FermerEtablissementReferentRadiation, :1150-1166 ; FormaliteOfficeV2) et
    /// l'adresse des courriers (AdresseReferentAsync) le lisent ici.</summary>
    internal static Task<Referent?> ReferentAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
        => ReferentAsync(geste.Base, geste.Transaction, idDossier, ct);

    /// <summary>Comme <see cref="ReferentAsync(GesteEnCours, int, CancellationToken)"/>, hors d'un geste : l'adresse du dossier que le moteur commun
    /// imprime dans un document (ExtracteurDossierRcs : l'etape « Info sur le Dossier RCS » de RIG v2, OPE_DOSSIER_RCS.cs:122-127).</summary>
    internal static async Task<Referent?> ReferentAsync(SqlConnection cn, SqlTransaction? tx, int idDossier, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(cn, tx, "v2.ETABLISSEMENT", ct)) return null;
        string typeRcs;
        bool pm;
        await using (var r = await LectureV2.LireAsync(cn, tx, """
            SELECT s.TypeRcs, CASE WHEN ISNULL(e.Patronyme, '') = '' THEN 1 ELSE 0 END AS Pm
            FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite WHERE s.Id = @d
            """, ct, new SqlParameter("@d", idDossier)))
        {
            if (!await r.ReadAsync(ct)) return null;
            typeRcs = FormeLigne.Texte(r, "TypeRcs");
            pm = Convert.ToInt32(r["Pm"], CultureInfo.InvariantCulture) == 1;
        }
        // fix-ok: sans siege, la V3 passait au premier etablissement du ressort ; RIG v2 garde le siege, nul (EtablissementSiege,
        // DossierRCS.cs:885), donc aucune adresse -- mesure au banc (PROC_DCA_INJ.gestes, bloc 11, 1800611, 03/12/2026).
        var etranger = false;
        if (typeRcs != "AC" && pm && typeRcs.EndsWith('1'))
        {
            var siege = await SiegeAsync(cn, tx, idDossier, ct);
            if (!siege.Etranger) return siege.IdEtablissement is { } idSiege ? new Referent(idSiege, siege.IdAdresse) : null;
            etranger = true;
        }
        const string greffe = "(et.ETBLS_CODE_GREFFE IS NULL OR et.ETBLS_CODE_GREFFE = (SELECT TOP (1) CodeGreffePourAdresse FROM ref.InformationGreffe))";
        await using (var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT TOP (1) et.ETBLS_ID_ETBLS, et.ETBLS_ID_ADRBS FROM v2.ETABLISSEMENT AS et
            WHERE et.ETBLS_ID_DSRCS = @d AND et.ETBLS_SUPPRIME = 0 AND et.ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', 'SPM') AND {greffe}
            ORDER BY CASE WHEN et.ETBLS_TYPE_ADRESSE IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN et.ETBLS_TYPE_ADRESSE = 'EC' THEN 2 ELSE 3 END, et.ETBLS_NUM_ORDRE
            """, ct, new SqlParameter("@d", idDossier)))
            return await r.ReadAsync(ct)
                ? new Referent(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture), r.IsDBNull(1) ? null : Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture), etranger)
                : null;
    }

    /// <summary>
    /// Le siege (EtablissementSiege) et s'il est etranger, comme InscritPM.IsSiegeEtranger (_Dossier\InscritPM.cs:124-137) : la forme
    /// juridique de l'inscrit PM le dit TOUJOURS (SiegeEtranger « 1 »), ou PARFOIS (« 2 ») quand le siege est au greffe
    /// « 9999 » ou a une adresse hors de France (AdresseBase.isEtrangere, ADRESSE\AdresseBase.cs:842-846 : seul le pays « FRA » est la
    /// France ; un pays vide n'en est pas un, TableRef\PAYS.cs:32) ; jamais sans forme juridique.
    /// fix-ok: le pays seul decidait (« FRA », « FR », « FRANCE ») ; mesure au banc (PROC_DCA_INJ.gestes, bloc 10, 03/12/2026) : une forme
    /// « siege etranger » au siege en France adressait le defendeur au siege (1800697) au lieu du premier etablissement du ressort (1800698).
    /// Sans siege, ou siege sans adresse, IdAdresse est null : le referent d'une personne morale de type 1 non etrangere reste ce siege.
    /// </summary>
    private static async Task<(int? IdEtablissement, int? IdAdresse, bool Etranger)> SiegeAsync(SqlConnection cn, SqlTransaction? tx, int idDossier, CancellationToken ct)
    {
        string? formeEtrangere = null;
        if (await DemandeClotureeV2.ColonneAsync(cn, tx, "ref.FormeJuridique", "SiegeEtranger", ct)
            && await DemandeClotureeV2.ColonneAsync(cn, tx, "v2.INSCRIT_PM", "INSPM_FORME_JURIDIQUE_UTI", ct))
            await using (var f = await LectureV2.LireAsync(cn, tx, """
                SELECT TOP (1) fj.SiegeEtranger FROM v2.INSCRIT_PM AS pm
                JOIN ref.FormeJuridique AS fj ON fj.Code = pm.INSPM_FORME_JURIDIQUE_UTI
                WHERE pm.INSPM_ID_DSRCS = @d
                """, ct, new SqlParameter("@d", idDossier)))
                if (await f.ReadAsync(ct) && !f.IsDBNull(0)) formeEtrangere = f.GetValue(0).ToString();
        var pays = await DemandeClotureeV2.ColonneAsync(cn, tx, "rcs.Adresse", "Pays", ct);
        var greffe = await DemandeClotureeV2.ColonneAsync(cn, tx, "v2.ETABLISSEMENT", "ETBLS_CODE_GREFFE", ct);
        await using var r = await LectureV2.LireAsync(cn, tx, $"""
            SELECT TOP (1) et.ETBLS_ID_ADRBS, et.ETBLS_ID_ETBLS,
                   CASE WHEN {(pays ? "a.Id IS NOT NULL AND ISNULL(a.Pays, '') <> 'FRA'" : "1 = 0")} THEN 1
                        WHEN {(greffe ? "et.ETBLS_CODE_GREFFE = '9999'" : "1 = 0")} THEN 1 ELSE 0 END AS HorsFrance
            FROM v2.ETABLISSEMENT AS et
            LEFT JOIN rcs.Adresse AS a ON a.Id = et.ETBLS_ID_ADRBS
            WHERE et.ETBLS_ID_DSRCS = @d AND et.ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM') AND et.ETBLS_SUPPRIME = 0 ORDER BY et.ETBLS_ID_ETBLS
            """, ct, new SqlParameter("@d", idDossier));
        int? idAdresse = null, idEtablissement = null;
        var horsFrance = false;
        if (await r.ReadAsync(ct))
        {
            idAdresse = r.IsDBNull(0) ? null : Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture);
            idEtablissement = Convert.ToInt32(r.GetValue(1), CultureInfo.InvariantCulture);
            horsFrance = Convert.ToInt32(r["HorsFrance"], CultureInfo.InvariantCulture) == 1;
        }
        return (idEtablissement, idAdresse, formeEtrangere == "1" || (formeEtrangere == "2" && horsFrance));
    }

    /// <summary>
    /// Le destinataire du courrier au dossier <paramref name="idDossier"/> de designation <paramref name="designation"/>
    /// (DesignationShortAvecCivilite) : l'etablissement referent et, pour une personne morale, son premier dirigeant personne physique
    /// domicilie a la meme adresse ; <paramref name="auPremierDirigeant"/> (reglage DestinataireRelance « D ») : au premier dirigeant.
    /// </summary>
    internal static async Task<Destinataire> DestinataireAsync(GesteEnCours geste, int idDossier, string designation, bool auPremierDirigeant,
        CancellationToken ct)
    {
        var referent = await AdresseReferentAsync(geste, idDossier, ct);
        var bloc = referent is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "";
        bool pm;
        await using (var r = await geste.LireAsync("""
            SELECT CASE WHEN ISNULL(e.Patronyme, '') = '' THEN 1 ELSE 0 END FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite WHERE s.Id = @d
            """, ct, new SqlParameter("@d", idDossier)))
            pm = await r.ReadAsync(ct) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) == 1;
        var premier = await PremierDirigeantAsync(geste, idDossier, ct);
        if (pm && premier is { Pp: true } d && referent is not null && d.IdAdresse is { } adresseDirigeant
            && (adresseDirigeant == referent || await EditionsEvenement.BlocAdresseAsync(geste, adresseDirigeant, ct) == bloc || await MemeVoieAsync(geste, referent.Value, adresseDirigeant, ct)))
            designation += "\r\n" + d.AvecCivilite;
        if (auPremierDirigeant && premier is { IdAdresse: { } adresse } p)
            return new Destinataire(p.SansCivilite, await EditionsEvenement.BlocAdresseAsync(geste, adresse, ct));
        return new Destinataire(designation, bloc);
    }

    /// <summary>AdresseBase.CompareTo (ADRESSE\AdresseBase.cs:1337-1375) : numero, type et nom de voie, code postal et ville, sans casse ni accents ; le complement du numero (« 12 B »,
    /// « 12 bis ») n'est PAS compare. Mesure : relance SDCA 6893753. Une voie vide ne se compare pas.</summary>
    private static async Task<bool> MemeVoieAsync(GesteEnCours geste, int a, int b, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "rcs.Adresse", ct);
        string[] comparees = ["NumeroVoie", "TypeVoie", "NomVoie", "CodePostal", "Localite"];
        if (!colonnes.IsSupersetOf(comparees)) return false;
        return await RelancesRsurv.Scalaire(geste, $"""
            SELECT 1 FROM rcs.Adresse AS x JOIN rcs.Adresse AS y ON y.Id = @b
            WHERE x.Id = @a AND ISNULL(x.NomVoie, '') <> '' AND {string.Join(" AND ", comparees.Select(c => $"LTRIM(RTRIM(ISNULL(x.{c}, ''))) = LTRIM(RTRIM(ISNULL(y.{c}, ''))) COLLATE Latin1_General_CI_AI"))}
            """, ct, new SqlParameter("@a", a), new SqlParameter("@b", b)) is not null;
    }

    /// <summary>La civilite d'une personne telle que RIG v2 l'ecrit (CIVILITE.AbregeEdit, TableRef\CIVILITE.cs:63 : « M. », « Mme » ; rien pour « PM » et « ND »), en SQL sur la
    /// colonne <paramref name="code"/> ; le code tel quel si la base n'a pas la table des civilites.</summary>
    internal static async Task<string> CiviliteAbregeeAsync(GesteEnCours geste, string code, CancellationToken ct)
        => (await EditionsV2.ColonnesAsync(geste, "ref.Civilite", ct)).Contains("LibelleAbrege")
            ? $"CASE WHEN {code} IN ('PM', 'ND') THEN '' ELSE ISNULL((SELECT TOP (1) cv.LibelleAbrege FROM ref.Civilite AS cv WHERE cv.Code = {code}), {code}) END" : code;

    private sealed record Dirigeant(bool Pp, string AvecCivilite, string SansCivilite, int? IdAdresse);

    /// <summary>Le premier dirigeant representant legal vivant (FONCTION_DIRIGEANT.R_FONCTIONDI_REP_LEGAL, non supprime, par numero
    /// d'ordre) : DesignationShortAvecCivilite / SansCivilite (Dirigeant.cs:159) et son adresse ; null sans dirigeant.</summary>
    private static async Task<Dirigeant?> PremierDirigeantAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        if (!await DemandeClotureeV2.TableAsync(geste, "v2.DIRIGEANT", ct) || !await DemandeClotureeV2.TableAsync(geste, "v2.FONCTION_DIRIGEANT", ct))
            return null;
        var civilites = await CiviliteAbregeeAsync(geste, "pp.DRGPP_CIVILITE", ct);
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) dg.DRGNT_ID_ADRBS, pp.DRGPP_ID_DRGPP, {civilites} AS DRGPP_CIVILITE, pp.DRGPP_NOM_USAGE, pp.DRGPP_PATRONYME, pp.DRGPP_PRENOM_USAGE,
                   pp.DRGPP_PRENOMS_ETAT_CIVIL, pm.DRGPM_DENOMINATION_USAGE, pm.DRGPM_DENOMINATION_STATUT
            FROM v2.DIRIGEANT AS dg
            JOIN v2.FONCTION_DIRIGEANT AS f ON f.R_FONCTIONDI_VALEUR = dg.DRGNT_FONCTION_DIRIGEANT AND f.R_FONCTIONDI_REP_LEGAL = 1
            LEFT JOIN v2.DIRIGEANT_PP AS pp ON pp.DRGPP_ID_DRGNT = dg.DRGNT_ID_DRGNT
            LEFT JOIN v2.DIRIGEANT_PM AS pm ON pm.DRGPM_ID_DRGNT = dg.DRGNT_ID_DRGNT
            WHERE dg.DRGNT_ID_DSRCS = @d AND dg.DRGNT_SUPPRIME = 0
            ORDER BY dg.DRGNT_NUM_ORDRE, dg.DRGNT_ID_DRGNT
            """, ct, new SqlParameter("@d", idDossier));
        if (!await r.ReadAsync(ct)) return null;
        string? Opt(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } s ? s : null;
        var pp = r["DRGPP_ID_DRGPP"] is not DBNull;
        var sans = pp ? $"{Opt("DRGPP_NOM_USAGE") ?? Opt("DRGPP_PATRONYME")} {Opt("DRGPP_PRENOM_USAGE") ?? Opt("DRGPP_PRENOMS_ETAT_CIVIL")}".Trim()
                      : Opt("DRGPM_DENOMINATION_USAGE") ?? Opt("DRGPM_DENOMINATION_STATUT") ?? "";
        var avec = pp && Opt("DRGPP_CIVILITE") is { } civilite ? $"{civilite} {sans}" : sans;
        return new Dirigeant(pp, avec, sans, r["DRGNT_ID_ADRBS"] is DBNull ? null : Convert.ToInt32(r["DRGNT_ID_ADRBS"], CultureInfo.InvariantCulture));
    }
}
