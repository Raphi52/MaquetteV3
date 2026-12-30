using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'ANNONCE BODACC D'UNE ACTION RCS COMME RIG v2 (plan-0b5d53ce, lot 4, socle « courriers, certificats et BODACC », 03/12/2026) : la ligne
/// v2.BODACC « a envoyer » et son detail v2.BODACC_RCS_XML, rattachees a l'action du registre (ACTION_RCS.ACTRC_ID_BDCRC, rcs.Action.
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
/// LECTURE V3 : l'inscrit PM est rcs.InscritMoral ; un dossier qui n'en a pas (RIG v2 s'arreterait sur InscritPM nul) prend la denomination, la
/// forme et le sigle de son entreprise (rcs.Identite, la fiche ENTREPRISE de RIG v2). L'etablissement referent d'une personne morale :
/// le premier siege (type SPM ou HRM) non supprime de rcs.Etablissement, comme InjonctionsIsurv.DossierAsync ; le code du greffe : celui de
/// la base, INFO_GREFFE.CODE_GREFFE (le _codeGreffe de RIG v2, InfoGreffe), a defaut celui de sa reprise V3 (commun.Reprise) -- CodeGreffeAsync,
/// seule lecture du code greffe des ecrans (decision du lot 47 du plan-0b5d53ce). Le descriptif d'un DCA : DescriptifDca.
/// L'ADRESSE DU SIEGE : le premier siege (SPM, HRM) ; le DCA la remplace par celle de l'etablissement referent (ActionRcs.cs:343 : le seul
/// avis de RigMetier qui la pose, EcrivainComptesAnnuels via DestinataireDossierV2.ReferentAsync -- le premier etablissement du ressort
/// d'une societe etrangere ou d'un dossier de type 2).
/// </summary>
internal static class BodaccV2
{
    /// <summary>L'etat « a envoyer » et « en attente du SIREN » (Bodacc.ETAT_BODACC, Bodacc.cs:19, :22).</summary>
    internal const string AEnvoyer = "1", AttenteSiren = "7";

    // fix-ok: repasse Opus du lot 4 (lot 47 du plan-0b5d53ce, 11/12/2026) -- cause lue : ActionRcs.AddBodaccDCA (ActionRcs.cs:344-346) ecrit
    // aussi le descriptif de la presentation simplifiee, en dernier ; il vivait a part dans EcrivainComptesAnnuels.Descriptif.
    /// <summary>Le descriptif d'un DCA (ActionRcs.AddBodaccDCA, RigMetier\ActionRcs\ActionRcs.cs:344-346) : bilan confidentiel, resultat
    /// confidentiel, presentation simplifiee -- chacun ecrit apres le precedent, le dernier l'emporte.</summary>
    internal static string? DescriptifDca(bool bilanConfidentiel, bool resultatConfidentiel, bool presentationSimplifiee = false) =>
        presentationSimplifiee ? "Les comptes annuels sont accompagnés d'une présentation simplifiée du bilan et de l'annexe ainsi que d'une déclaration de publication simplifiée en application du troisième alinéa de l'article L. 232-25."
        : resultatConfidentiel ? "Les comptes annuels sont accompagnés d'une déclaration de confidentialité en application du premier ou deuxième alinéa de l'article L. 232-25."
        : bilanConfidentiel ? "Les comptes annuels sont accompagnés d'une déclaration de confidentialité en application du premier alinéa de l'article L. 232-25."
        : null;

    /// <summary>Ce que l'annonce reprend de l'evenement et du dossier, lu avant toute ecriture.</summary>
    internal sealed record Annonce(string Type, double? Cout, string? Monnaie, string? Tarif, string Etat, string? Categorie, string StatutRcs,
                                   string? Denomination, string? Forme, string? Sigle, int? AdresseSiege, string? CodeGreffe)
    {
        /// <summary>Les oppositions du detail (« . » d'un DCA ; l'article du code de commerce d'une fusion ou d'un apport : DAS).</summary>
        public string Oppositions { get; init; } = ".";

        /// <summary>BDCRCX_TYPE_FORMALITE : le code processus du depot d'actes (OPE_BODACC.cs:97) ; null pour un DCA.</summary>
        public string? TypeFormalite { get; init; }

        /// <summary>Le capital et sa monnaie (InscritPM.Capital, ou NINSC_MONTANT / NINSC_MONNAIE d'un non-inscrit : OPE_BODACC.cs:104-117).</summary>
        public decimal? Capital { get; init; }
        public string? MonnaieCapital { get; init; }

        /// <summary>BDCCR_AP_SUR_NI : l'annonce porte sur un non-inscrit (OPE_BODACC.cs:111, :118).</summary>
        public bool SurNonInscrit { get; init; }
    }

    // fix-ok: reprise Opus du lot 6 (lot 49 du plan-0b5d53ce, 12/12/2026) -- cause mesuree en relisant ETP_DEPOT.cs:738-789 et OPE_BODACC.cs du
    // 02/12/2026 : le type de l'annonce d'un depot d'actes etait fige a A0107, PFUTR avait d'autres oppositions, RIMPO et WI 2439 manquaient.
    /// <summary>Le code du rapport relatif a l'impot sur les benefices (ETP_DEPOT.CodeEvenementRapportImpotBenefices, ETP_DEPOT.cs:608, WI 1156) :
    /// son annonce est un BODACC C au schema CBC, type C0399 dans RIG_DEV (R_CODEEVENEM_BODACC_PM1).</summary>
    internal const string RapportImpotBenefices = "RIMPO";

    /// <summary>Les codes evenement d'un depot d'actes qui generent une annonce (ETP_DEPOT.CodesEvenementsBODACC, ETP_DEPOT.cs:606).</summary>
    internal static readonly string[] CodesDepotActes = ["PSCIS", "PFUTR", "PFUS", "APAF", "PTRAT", RapportImpotBenefices];

    /// <summary>Le type BODACC d'un code qui n'en porte pas dans R_CODEEVENEM_BODACC_PM1 (ETP_DEPOT._typeBodaccParDefaut, ETP_DEPOT.cs:618).</summary>
    internal const string TypeDepotActesParDefaut = "A0107";

    /// <summary>Les oppositions de l'annonce d'un depot d'actes selon son code (ETP_DEPOT._GestionOperationExerciceBodacc, ETP_DEPOT.cs:768-775 :
    /// PFUTR suit PFUS, APAF et PTRAT ; tout autre code, RIMPO compris, « . »).</summary>
    internal static string OppositionsDepotActes(string code) => code switch
    {
        "PFUS" or "APAF" or "PTRAT" or "PFUTR" => "Art. L.236-15 du code de commerce",
        "PSCIS" => "Art. L.236-21 du code de commerce",
        _ => ".",
    };

    /// <summary>L'avis de l'article R. 232-24 que RIG v2 pre-remplit dans le descriptif d'une annonce CBC (OPE_BODACC.DescriptifBodaccRapportImpotBenefices,
    /// PROC_DAS\ETP_BODACC\OPE_BODACC.cs:14) : {0} la ville du siege, {1} le SIREN, {2} la ville du greffe.</summary>
    internal const string DescriptifRapportImpotBenefices = "La société ayant son siège à {0}, dont le numéro unique d'identification est {1}, a déposé au greffe du tribunal de commerce de {2}, où elle est immatriculée au registre du commerce et des sociétés, le rapport relatif à l'impôt sur les bénéfices en application des dispositions des articles L. 232-6, L. 232-6-1, L. 233-28-1 ou L. 233-28-2 du code de commerce.";

    /// <summary>
    /// Le descriptif CBC pre-rempli (OPE_BODACC._DescriptifBodaccCbc, OPE_BODACC.cs:129-143) : la localite postale de l'adresse du siege du dossier,
    /// son SIREN en groupes de trois (Siren.Format), la ville du greffe (CODE_GREFFE.Ville du code du greffe). Une donnee introuvable
    /// reste vide, comme RIG v2 (« l'agent la complète à la saisie »).
    /// </summary>
    internal static async Task<string> DescriptifRapportImpotAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite, CancellationToken ct)
    {
        string ville = "", siren = "", villeGreffe = "";
        if (entite.EstDossier)
        {
            // L'ADRESSE_BASE de RIG v2 est rcs.Adresse dans la base V3 (ADRBS_LOCALITE_POSTALE : Localite ; DestinataireDossierV2.cs).
            var etab = await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct);
            var siege = etab.Contains("IdDossier") && etab.Contains("TypeAdresse") && await DemandeClotureeV2.ColonneAsync(geste, "rcs.Adresse", "Localite", ct)
                ? $"""
                  (SELECT TOP (1) a.Localite FROM rcs.Etablissement AS et JOIN rcs.Adresse AS a ON a.Id = et.IdAdresse
                   WHERE et.IdDossier = d.Id AND et.TypeAdresse IN ('SPM', 'HRM'){(etab.Contains("EstSupprime") ? " AND et.EstSupprime = 0" : "")} ORDER BY et.Id)
                  """
                : "NULL";
            await using var r = await geste.LireAsync($"SELECT d.Siren, {siege} AS Ville FROM rcs.Dossier AS d WHERE d.Id = @d", ct, new SqlParameter("@d", entite.Id));
            if (await r.ReadAsync(ct))
            {
                ville = Opt(r, "Ville") ?? "";
                var chiffres = new string((Opt(r, "Siren") ?? "").Where(char.IsDigit).ToArray());
                siren = chiffres.Length == 9 ? $"{chiffres[..3]} {chiffres[3..6]} {chiffres[6..]}" : chiffres;
            }
        }
        if (await CodeGreffeAsync(geste, ct) is { Length: > 0 } code && await DemandeClotureeV2.ColonneAsync(geste, "ref.Greffe", "Ville", ct))
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) Ville FROM ref.Greffe WHERE Code = @c", ct, new SqlParameter("@c", code));
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) villeGreffe = r.GetString(0).Trim();
        }
        return string.Format(CultureInfo.InvariantCulture, DescriptifRapportImpotBenefices, ville, siren, villeGreffe);
    }

    /// <summary>
    /// TaxeBodaccInpi (Outils\DLL\RigMetier\Bodacc\TaxeBodaccInpi.cs:22-33, :71-75 ; WI 2439) : pour une demande venue de l'INPI, a partir de la date
    /// DATE_DEBUT_BODACC_INPI (decision INPI/DILA du 25/11/2026), l'INPI encaisse les frais BODACC -- ni taxe facturee, ni cout de l'annonce. La date
    /// est le PARAM_VALEUR_DATE du parametre COMMUN de RIG v2 (COMMUN_RIG.RIG_PARAMETRE, repris dans commun.RIG_PARAMETRE : REC-016), la ligne du
    /// greffe d'abord, sinon la ligne commune (RigParametre.GetRigParametre(nom, "", codeGreffe), RigParametreAttribute.cs:56-60) ; absente ou
    /// sans date : rien n'est encaisse par l'INPI. Avant cette date, RIG v2 lit le panier du greffe dans le flux (PanierGreffeInpi) : la V3 ne le
    /// lit pas, et garde la taxe et le cout (le cas « panier absent ou illisible » de RIG v2). Vrai : l'INPI encaisse.
    /// </summary>
    // fix-ok: lot 49 (plan-0b5d53ce) -- cause mesuree : la 1re ecriture lisait DATE_DEBUT_BODACC_INPI dans soc.Reglage (les PARAMETRAGE du greffe),
    // alors que RIG v2 la lit dans COMMUN_RIG.RIG_PARAMETRE (TaxeBodaccInpi.GetDateDebutEncaissementInpi, :22-25) : la date n'etait jamais trouvee.
    internal static async Task<bool> EncaisseeParInpiAsync(GesteEnCours geste, bool inpi, CancellationToken ct)
    {
        if (!inpi || !await DemandeClotureeV2.ColonneAsync(geste, ArticlesInscriptionV2.Table, "PARAM_VALEUR_DATE", ct)) return false;
        DateTime? debut = null;
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) PARAM_VALEUR_DATE FROM {ArticlesInscriptionV2.Table}
            WHERE PARAM_NOM = 'DATE_DEBUT_BODACC_INPI' AND (PARAM_CODE_GREFFE = @g OR PARAM_CODE_GREFFE IS NULL)
            ORDER BY CASE WHEN PARAM_CODE_GREFFE IS NULL THEN 1 ELSE 0 END, PARAM_ID
            """, ct, new SqlParameter("@g", await CodeGreffeAsync(geste, ct) ?? "")))
            if (await r.ReadAsync(ct) && !r.IsDBNull(0)) debut = r.GetDateTime(0);
        return debut is { } d && geste.Maintenant >= d;
    }

    /// <summary>
    /// CONTROLE, avant toute ecriture : l'annonce d'un DEPOT D'ACTES (ETP_DEPOT._GestionOperationExerciceBodacc, ETP_DEPOT.cs:738-789 ;
    /// OPE_BODACC._ChargerDonnees, PROC_DAS\ETP_BODACC\OPE_BODACC.cs:89-112) : type d'annonce C, le type BODACC du code
    /// (R_CODEEVENEM_BODACC_PM1, sinon A0107, :750-754 -- regle de la PR 1641 du 13/11/2026, WI 1156 ; la table des codes de RIG_DEV porte B0003
    /// pour APAF, C0399 pour RIMPO ; les DAS APAF de RIG_DEV poses avant elle, D2604301593 et D2608301332, sont encore en A0107), etat 7 pour un
    /// dossier sans SIREN sinon 1, les oppositions du code, la categorie VAAUM -- vide pour RIMPO, dont le schema CBC n'a pas de typeDepot (:778) --,
    /// le tarif PRECEDENT du type si
    /// la date d'arrivee est avant BODACC_DATE_APPLICATION_TARIF, sinon le tarif en cours ; le cout a 0 d'une demande de l'INPI dont l'INPI
    /// encaisse les frais (<paramref name="inpi"/>, OPE_BODACC.DoBeforeSauve :82-88) ; le detail du dossier (inscrit PM, capital, siege) ou du
    /// non-inscrit (denomination, forme, sigle, capital, adresse : AP sur NI). Un type absent de TYPE_BODACC : RIG v2 laisse le type vide et ne
    /// tarife pas l'annonce (_UpdateTarificationBodacc lit son TypeBodacc) -- refus nomme.
    /// </summary>
    internal static async Task<(Annonce? Annonce, string? Refus)> PreparerDepotActesAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs entite,
        string code, DateTime dateArrivee, bool inpi, CancellationToken ct)
    {
        var types = await EditionsV2.ColonnesAsync(geste, "v2.TYPE_BODACC", ct);
        var tarifs = await EditionsV2.ColonnesAsync(geste, "v2.CODE_TARIF_BODACC", ct);
        var typeBodacc = TypeDepotActesParDefaut;
        if (await DemandeClotureeV2.ColonneAsync(geste, "rcs.TypeEvenementRegistre", "RubriqueBodaccMorale", ct))
        {
            await using var r = await geste.LireAsync("SELECT RTRIM(RubriqueBodaccMorale) FROM rcs.TypeEvenementRegistre WHERE Code = @c", ct,
                new SqlParameter("@c", code));
            if (await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0) is { Length: > 0 } lu) typeBodacc = lu;
        }
        var sansType = $"Le type BODACC « {typeBodacc} » de l'évènement {code} n'existe pas dans la base du greffe : RIG v2 ne peut pas poser l'annonce du dépôt, rien n'est enregistré.";
        if (types.Count == 0 || (await EditionsV2.ColonnesAsync(geste, "v2.BODACC", ct)).Count == 0) return (null, sansType);
        var application = await FacturationV2.ReglageAsync(geste, "BODACC_DATE_APPLICATION_TARIF", ct) is { } d
                          && DateTime.TryParseExact(d, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var lue) ? lue : (DateTime?)null;
        var colonneTarif = application is { } a && dateArrivee < a ? "R_TYPEBODACC_TARIF_PRECEDENTE" : "R_TYPEBODACC_TARIF_EN_COURS";
        var coutNul = await EncaisseeParInpiAsync(geste, inpi, ct);
        Annonce? annonce = null;
        await using (var r = await geste.LireAsync($"""
            SELECT b.R_TYPEBODACC_VALEUR AS Type, {(types.Contains(colonneTarif) && tarifs.Count > 0 ? "t.R_CODETARIFB_VALEUR" : "NULL")} AS Tarif,
                   {(types.Contains(colonneTarif) && tarifs.Contains("R_CODETARIFB_MONTANT") ? "t.R_CODETARIFB_MONTANT" : "NULL")} AS Montant,
                   {(types.Contains(colonneTarif) && tarifs.Contains("R_CODETARIFB_MONNAIE") ? "t.R_CODETARIFB_MONNAIE" : "NULL")} AS Monnaie
            FROM v2.TYPE_BODACC AS b
            {(types.Contains(colonneTarif) && tarifs.Count > 0 ? $"LEFT JOIN v2.CODE_TARIF_BODACC AS t ON t.R_CODETARIFB_VALEUR = b.{colonneTarif}" : "")}
            WHERE b.R_TYPEBODACC_VALEUR = @type
            """, ct, new SqlParameter("@type", typeBodacc)))
            if (await r.ReadAsync(ct))
                annonce = new Annonce(typeBodacc, coutNul ? 0 : r["Montant"] is DBNull ? null : Convert.ToDouble(r["Montant"], CultureInfo.InvariantCulture),
                    Opt(r, "Monnaie"), Opt(r, "Tarif"), "", code == RapportImpotBenefices ? "" : "VAAUM", "", null, null, null, null, null)
                { Oppositions = OppositionsDepotActes(code), TypeFormalite = "DAS" };
        if (annonce is null) return (null, sansType);
        if (entite.EstDossier)
        {
            var (complete, refus) = await CompleterDossierAsync(geste, entite, annonce, ct);
            if (complete is null) return (null, refus);
            var capital = await CapitalAsync(geste, entite.Id, ct);
            return (complete with { Capital = capital.Montant, MonnaieCapital = capital.Monnaie }, null);
        }
        var ni = await EditionsV2.ColonnesAsync(geste, "rcs.NonInscrit", ct);
        string N(string nom) => ni.Contains(nom) ? $"n.{nom}" : "NULL";
        var codeGreffeNi = await CodeGreffeAsync(geste, ct);
        await using (var r = await geste.LireAsync($"""
            SELECT {N("Denomination")} AS Denomination, {N("FormeJuridique")} AS Forme, {N("Sigle")} AS Sigle,
                   {N("MontantCapital")} AS Montant, {N("MonnaieCapital")} AS Monnaie, {N("IdAdresse")} AS Adresse
            FROM rcs.NonInscrit AS n WHERE n.Id = @n
            """, ct, new SqlParameter("@n", entite.Id)))
        {
            if (!await r.ReadAsync(ct)) return (null, DepotsRcsV2.Introuvable(entite.Numero));
            var denomination = Opt(r, "Denomination");
            return (annonce with
            {
                Etat = AEnvoyer, StatutRcs = "", Denomination = denomination is { Length: > 200 } ? denomination[..200] : denomination,
                Forme = Opt(r, "Forme"), Sigle = Opt(r, "Sigle"), AdresseSiege = r["Adresse"] is DBNull ? null : Convert.ToInt32(r["Adresse"], CultureInfo.InvariantCulture),
                CodeGreffe = codeGreffeNi, Capital = r["Montant"] is DBNull ? null : Convert.ToDecimal(r["Montant"], CultureInfo.InvariantCulture),
                MonnaieCapital = Opt(r, "Monnaie"), SurNonInscrit = true,
            }, null);
        }
    }

    /// <summary>Le capital de la societe du dossier (InscritPM.Capital, OPE_BODACC.cs:104-107) ; rien si elle n'en declare pas.</summary>
    private static async Task<(decimal? Montant, string? Monnaie)> CapitalAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT MontantCapital, MonnaieCapital AS Monnaie FROM rcs.DossierMorale WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) ? (r.IsDBNull(0) ? null : r.GetDecimal(0), Opt(r, "Monnaie")) : (null, null);
    }

    /// <summary>
    /// CONTROLE, avant toute ecriture : l'annonce de l'evenement <paramref name="evenement"/> pour le dossier <paramref name="dossier"/> --
    /// son type BODACC de personne morale et le tarif en cours, la categorie ; le dossier (SIREN, inscrit PM, siege). RIG v2 ne pose pas
    /// d'annonce sans type BODACC (codeEvenement.TypeBodaccPM1, ActionRcs.cs:262) : rend le refus qui le dit.
    /// </summary>
    internal static async Task<(Annonce? Annonce, string? Refus)> PreparerAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, string evenement,
        CancellationToken ct, string? colonneDuType = null)
    {
        var (annonce, refus) = await EvenementAsync(geste, evenement, ct, colonneDuType: colonneDuType);
        if (annonce is null) return (null, refus);
        return await CompleterDossierAsync(geste, dossier, annonce, ct);
    }

    // fix-ok: reunion du 04/12/2026 (lot 11) -- main (lot 6) et le lot 11 avaient chacun coupe PreparerAsync en deux ; garde la version de
    // main (CompleterDossierAsync, une seule copie) et n'y ajoute que EvenementAsync, que l'immatriculation lit avant que son dossier existe.
    /// <summary>
    /// CONTROLE, avant toute ecriture : le type BODACC de personne morale de l'evenement <paramref name="evenement"/>, sa categorie et le tarif
    /// en cours de ce type (ActionRcs.cs:262-275) -- la partie de <see cref="PreparerAsync"/> qui ne lit pas le dossier, seule possible avant
    /// qu'une immatriculation l'ait cree (EcrivainImmatriculation.cs). Rend le refus de RIG v2 sans type BODACC.
    /// </summary>
    internal static async Task<(Annonce? Annonce, string? Refus)> EvenementAsync(GesteEnCours geste, string evenement, CancellationToken ct,
        bool personnePhysique = false, string? colonneDuType = null)
    {
        var evts = await EditionsV2.ColonnesAsync(geste, "rcs.TypeEvenementRegistre", ct);
        var types = await EditionsV2.ColonnesAsync(geste, "v2.TYPE_BODACC", ct);
        var tarifs = await EditionsV2.ColonnesAsync(geste, "v2.CODE_TARIF_BODACC", ct);
        // Une personne physique (l'immatriculation d'un commercant, lot 29) : le type et la categorie PP de l'evenement (ICRE et IRCRE de RIG_DEV :
        // R_CODEEVENEM_BODACC_PP1 = A0010, R_CODEEVENEM_BODACC_CATEGORIE_PP = CPP ; leurs colonnes PM sont vides).
        var (colonneType, colonneCategorie) = personnePhysique ? ("RubriqueBodaccPhysique", "CategorieBodaccPhysique")
                                                               : ("RubriqueBodaccMorale", "CategorieBodaccMorale");
        // Le type d'un dossier B2 est dans sa propre colonne (ULT_GERBODIMR.cls:505 : R_CODEEVENEM_BODACC_PM2).
        if (colonneDuType is not null) colonneType = colonneDuType;
        if (!evts.Contains(colonneType) || (await EditionsV2.ColonnesAsync(geste, "v2.BODACC", ct)).Count == 0)
            return (null, SansType(evenement));
        string T(HashSet<string> c, string alias, string nom) => c.Contains(nom) ? $"{alias}.{nom}" : "NULL";
        Annonce? annonce = null;
        await using (var r = await geste.LireAsync($"""
            SELECT RTRIM(e.{colonneType}) AS Type, {T(evts, "e", colonneCategorie)} AS Categorie,
                   {(types.Contains("R_TYPEBODACC_TARIF_EN_COURS") && tarifs.Count > 0 ? "t.R_CODETARIFB_VALEUR" : "NULL")} AS Tarif,
                   {(tarifs.Count > 0 ? T(tarifs, "t", "R_CODETARIFB_MONTANT") : "NULL")} AS Montant,
                   {(tarifs.Count > 0 ? T(tarifs, "t", "R_CODETARIFB_MONNAIE") : "NULL")} AS Monnaie
            FROM rcs.TypeEvenementRegistre AS e
            {(types.Contains("R_TYPEBODACC_TARIF_EN_COURS") && tarifs.Count > 0
                ? $"LEFT JOIN v2.TYPE_BODACC AS b ON b.R_TYPEBODACC_VALEUR = e.{colonneType} LEFT JOIN v2.CODE_TARIF_BODACC AS t ON t.R_CODETARIFB_VALEUR = b.R_TYPEBODACC_TARIF_EN_COURS"
                : "")}
            WHERE e.Code = @e
            """, ct, new SqlParameter("@e", evenement)))
            if (await r.ReadAsync(ct) && FormeLigne.Texte(r, "Type") is { Length: > 0 } type)
                annonce = new Annonce(type, r["Montant"] is DBNull ? null : Convert.ToDouble(r["Montant"], CultureInfo.InvariantCulture),
                    Opt(r, "Monnaie"), Opt(r, "Tarif"), "", Opt(r, "Categorie"), "", null, null, null, null, null);
        return annonce is null ? (null, SansType(evenement)) : (annonce, null);
    }

    /// <summary>Le detail d'une annonce sur un DOSSIER RCS : SIREN (l'etat), inscrit PM (sinon l'entreprise), siege, lettre du type RCS.</summary>
    private static async Task<(Annonce? Annonce, string? Refus)> CompleterDossierAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, Annonce annonce,
        CancellationToken ct)
    {
        // Le dossier : SIREN, inscrit PM (sinon l'entreprise), siege, lettre du type RCS (B1..D2 -> B, TYPE_RCS.Lettre).
        var etab = await EditionsV2.ColonnesAsync(geste, "rcs.Etablissement", ct);
        var codeGreffe = await CodeGreffeAsync(geste, ct);
        var siege = etab.Contains("IdDossier") && etab.Contains("TypeAdresse")
            ? $"(SELECT TOP (1) et.IdAdresse FROM rcs.Etablissement AS et WHERE et.IdDossier = d.Id AND et.TypeAdresse IN ('SPM', 'HRM'){(etab.Contains("EstSupprime") ? " AND et.EstSupprime = 0" : "")} ORDER BY et.Id)"
            : "NULL";
        await using (var r = await geste.LireAsync($"""
            SELECT CONVERT(bit, CASE WHEN NULLIF(LTRIM(RTRIM(d.Siren)), '') IS NULL THEN 0 ELSE 1 END) AS AvecSiren,
                   CONVERT(bit, CASE WHEN pm.IdDossier IS NULL THEN 0 ELSE 1 END) AS AvecPm,
                   pm.Denomination AS DenominationPm, pm.FormeJuridique AS FormePm, pm.Sigle AS SiglePm,
                   e.Denomination, e.FormeJuridique, e.Sigle, {siege} AS Siege
            FROM rcs.Dossier AS d LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            LEFT JOIN rcs.InscritMoral AS pm ON pm.IdDossier = d.Id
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
                CodeGreffe = codeGreffe,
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
    /// et descriptif de l'evenement), et le lien de l'action (rcs.Action.IdAnnonceBodacc, ACTRC_ID_BDCRC). Rend l'id de l'annonce.
    /// </summary>
    internal static async Task<int> EcrireAsync(GesteEnCours geste, Annonce a, int idAction, DateTime? dateCloture, string? descriptif,
        CancellationToken ct)
    {
        var id = await EnteteAsync(geste, a, a.SurNonInscrit, ct);
        var detail = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML", ct);
        if (detail.Count > 0)
            await geste.InsererAsync("v2.BODACC_RCS_XML", "BDCRCX_ID_BDCRCX", new Dictionary<string, object?>
            {
                ["BDCRCX_ID_BDCRC"] = id, ["BDCRCX_STATUT_RCS"] = a.StatutRcs, ["BDCRCX_DENOMINATION_USAGE"] = a.Denomination,
                ["BDCRCX_FORME_JURIDIQUE_UTI"] = a.Forme, ["BDCRCX_SIGLE"] = a.Sigle, ["BDCRCX_ID_ADRBS_SP"] = a.AdresseSiege,
                ["BDCRCX_DESCRIPTIF"] = descriptif, ["BDCRCX_OPPOSITIONS"] = a.Oppositions, ["BDCRCX_BODACC_CATEGORIE"] = a.Categorie,
                ["BDCRCX_DATE_CLOTURE"] = dateCloture, ["BDCRCX_CODE_GREFFE"] = a.CodeGreffe, ["BDCRCX_VARIABLE"] = false, ["BDCRCX_RADIATION"] = false,
                ["BDCRCX_TYPE_FORMALITE"] = a.TypeFormalite, ["BDCRCX_MONTANT"] = a.Capital, ["BDCRCX_MONNAIE"] = a.MonnaieCapital,
            }.Where(v => detail.Contains(v.Key) && (v.Value is not null || v.Key is not ("BDCRCX_TYPE_FORMALITE" or "BDCRCX_MONTANT" or "BDCRCX_MONNAIE")))
             .ToDictionary(v => v.Key, v => v.Value), ct);
        // fix-ok: extension, pas un correctif (lot 6 du plan-0b5d53ce, 03/12/2026) -- mesure sur RIG_DEV (APAF D2608301332, action 1549928) :
        // l'annonce d'un depot d'actes porte A0107, categorie VAAU(M), « Art. L.236-15 du code de commerce », formalite DAS et le capital
        // 900000 EUR ; ce socle n'ecrivait que l'annonce d'un DCA (« . », sans formalite ni capital). Le DCA garde exactement son ecriture.
        await geste.EcrireAsync("UPDATE rcs.Action SET IdAnnonceBodacc = @b WHERE Id = @a", ct,
            new SqlParameter("@b", id), new SqlParameter("@a", idAction));
        return id;
    }

    /// <summary>Ce que l'annonce d'une IMMATRICULATION publie en plus (lot 11 du plan-0b5d53ce) : le capital, l'activite, le debut
    /// d'activite et une phrase par dirigeant (<see cref="PhraseDirigeant"/>).</summary>
    internal sealed record Immatriculation(decimal? Capital, string? Monnaie, bool CapitalVariable, string? Activite, DateTime? DebutActivite,
                                           IReadOnlyList<string> Administration, string? NomCommercial = null);

    /// <summary>Ce que l'annonce de l'immatriculation d'un COMMERCANT (A0010, A1_C ; lot 29 du plan-0b5d53ce) publie a la place du siege et de la
    /// denomination : son identite, son nom commercial et l'adresse de son etablissement principal. Lu dans RIG_DEV le 08/12/2026 (BODACC 743901 de
    /// la demande 7035488, relevé du chef conv-687) : statut A, BDCRCX_PATRONYME, _PRENOMS_ETAT_CIVIL, _NOM_USAGE (le patronyme), _NOM_COMMERCIAL,
    /// _ID_ADRBS_EP, l'activite declaree et le debut d'activite, categorie CPP ; ni siege, ni denomination, ni capital, ni dirigeant.</summary>
    internal sealed record Commercant(string Patronyme, string Prenoms, string NomUsage, string? NomCommercial, int AdresseEtablissement);

    /// <summary>
    /// La phrase BODACC d'un dirigeant personne morale, comme RIG v2 la publie (ULT_GERBODIMR.cls, PublierDirigeantPM, lu le 05/12/2026) :
    /// « Fonction : forme dénomination représenté(e) par <représentant> », majuscule initiale et point final. <paramref name="representant"/> :
    /// le représentant permanent mis en forme (patronyme, prénoms, nom d'usage), ou null s'il n'y en a pas.
    /// </summary>
    internal static string PhraseDirigeantPm(string fonctionDeveloppee, string forme, string denomination, string? representant)
    {
        var texte = $"{fonctionDeveloppee} : {(forme.Length > 0 ? forme + " " : "")}{denomination}".Trim();
        if (!string.IsNullOrWhiteSpace(representant)) texte = $"{texte} représenté(e) par {representant.Trim()}";
        return texte.Length == 0 ? "" : char.ToUpper(texte[0], CultureInfo.GetCultureInfo("fr-FR")) + texte[1..] + ".";
    }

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
    /// <paramref name="descriptif"/> : le texte publie d'une annonce de transfert (ITRCB, RIG_DEV : BDCRCX_DESCRIPTIF) ; sans lui, aucun.
    /// </summary>
    internal static async Task<int> EcrireImmatriculationAsync(GesteEnCours geste, Annonce a, int idAction, Immatriculation i, CancellationToken ct,
        string? descriptif = null, Commercant? commercant = null, FondsPublie? fonds = null)
    {
        var id = await EnteteAsync(geste, a, false, ct);
        var detail = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML", ct);
        if (detail.Count > 0)
        {
            var valeurs = new Dictionary<string, object?>
            {
                ["BDCRCX_ID_BDCRC"] = id, ["BDCRCX_STATUT_RCS"] = a.StatutRcs, ["BDCRCX_DENOMINATION_USAGE"] = a.Denomination,
                ["BDCRCX_FORME_JURIDIQUE_UTI"] = a.Forme, ["BDCRCX_SIGLE"] = a.Sigle, ["BDCRCX_ID_ADRBS_SP"] = a.AdresseSiege,
                ["BDCRCX_MONTANT"] = i.Capital, ["BDCRCX_MONNAIE"] = i.Capital is null ? null : i.Monnaie, ["BDCRCX_VARIABLE"] = i.CapitalVariable,
                ["BDCRCX_ACTIVITE_DECLAREE"] = i.Activite, ["BDCRCX_DATE_DEBUT_ACTIVITE"] = i.DebutActivite, ["BDCRCX_RADIATION"] = false,
                ["BDCRCX_BODACC_CATEGORIE"] = a.Categorie, ["BDCRCX_CODE_GREFFE"] = a.CodeGreffe, ["BDCRCX_DESCRIPTIF"] = descriptif, ["BDCRCX_NOM_COMMERCIAL"] = i.NomCommercial,
            };
            // Un commerçant (lot 29) : son identité, son nom commercial et l'adresse de son établissement principal, sans siège.
            if (commercant is not null)
            {
                valeurs["BDCRCX_PATRONYME"] = commercant.Patronyme;
                valeurs["BDCRCX_PRENOMS_ETAT_CIVIL"] = commercant.Prenoms;
                valeurs["BDCRCX_NOM_USAGE"] = commercant.NomUsage;
                valeurs["BDCRCX_NOM_COMMERCIAL"] = commercant.NomCommercial;
                valeurs["BDCRCX_ID_ADRBS_EP"] = commercant.AdresseEtablissement;
            }
            if (fonds is { Vente: true } vente)
            {
                (valeurs["BDCRCX_ID_ADRBS_EP"], valeurs["BDCRCX_TYPE_ADRESSE"]) = (vente.AdresseEtablissement, vente.TypeAdresse);
                (valeurs["BDCRCX_JOURNAL_TITRE"], valeurs["BDCRCX_JOURNAL_DATE"], valeurs["BDCRCX_ORIGINE_FONDS"]) = (vente.Journal, vente.Parution, vente.Origine);
                (valeurs["BDCRCX_OPPOSITIONS"], valeurs["BDCRCX_DECLARATION_CREANCES"]) = (vente.Oppositions, vente.DeclarationCreances);
            }
            var idDetail = await geste.InsererAsync("v2.BODACC_RCS_XML", "BDCRCX_ID_BDCRCX",
                valeurs.Where(v => detail.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            var det = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML_DET", ct);
            if (det.Contains("BDCRCXD_ID_BDCRCX"))
                foreach (var phrase in i.Administration.Where(p => p.Length > 0))
                    await geste.InsererAsync("v2.BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCXD", new Dictionary<string, object?>
                    {
                        ["BDCRCXD_ID_BDCRCX"] = idDetail, ["BDCRCXD_TYPE_DETAIL"] = "DIRI", ["BDCRCXD_ADMINISTRATION"] = phrase,
                        ["BDCRCXD_NON_INSCRIT"] = false, ["BDCRCXD_PM"] = false,
                    }.Where(v => det.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            if (det.Contains("BDCRCXD_ID_BDCRCX") && fonds?.Ancien is { } ancien) await DetailAncienAsync(geste, det, idDetail, fonds.Vente ? "PPRO" : "PE", ancien, ct);
        }
        await geste.EcrireAsync("UPDATE rcs.Action SET IdAnnonceBodacc = @b WHERE Id = @a", ct,
            new SqlParameter("@b", id), new SqlParameter("@a", idAction));
        return id;
    }

    /// <summary>L'en-tete v2.BODACC d'une annonce « a envoyer » (ActionRcs.cs:257-333) : type, cout, monnaie, tarif, etat, annonce C, cases a 0 ;
    /// <paramref name="surNonInscrit"/> : BDCCR_AP_SUR_NI. Commun au DCA, a l'immatriculation et a la modification (lot 32 : extrait tel quel).
    /// Puis L'IDENTIFIANT CLIENT de l'avis initial, pose des la validation dans la transaction de l'action (ActionRcs.Sauve, RigMetier\ActionRcs\
    /// ActionRcs.cs:780-786 ; Bodacc.PoserIdentifiantClientSiAbsent et CalculerIdentifiantClient, Bodacc\Bodacc.cs:259-274) : le code du greffe
    /// suivi du numero de l'annonce sur 10 chiffres -- « 99950000743937 » pour l'annonce 743937 du DCA D2632700087 de RIG_DEV.</summary>
    // fix-ok: cause lue et mesuree (lot 47 du plan-0b5d53ce, 11/12/2026) -- le DCA de la V3 sur NVO RH (annonce 746030 de la copie de dev)
    // laissait BDCCR_IDENTIFIANT_CLIENT nul, l'annonce 743937 de RIG v2 sur le meme dossier le porte ; ActionRcs.Sauve le pose.
    private static async Task<int> EnteteAsync(GesteEnCours geste, Annonce a, bool surNonInscrit, CancellationToken ct)
    {
        var entete = await EditionsV2.ColonnesAsync(geste, "v2.BODACC", ct);
        var id = await geste.InsererAsync("v2.BODACC", "BDCCR_ID_BDCRC", new Dictionary<string, object?>
        {
            ["BDCCR_TYPE_BODACC"] = a.Type, ["BDCCR_COUT_BODACC"] = a.Cout, ["BDCCR_MONNAIE"] = a.Monnaie, ["BDCCR_TARIF_BO_APPLIQUE"] = a.Tarif,
            ["BDCCR_ETAT_BODACC"] = a.Etat, ["BDCCR_TYPE_ANNONCE"] = "C", ["BDCCR_BODACC_PREALABLE"] = false, ["BDCCR_ETAT_ELECT"] = false,
            ["BDCCR_AP_SUR_NI"] = surNonInscrit, ["BDCCR_CONTROLE_QUALITE_VERIFIE"] = false,
        }.Where(v => entete.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        if (entete.Contains("BDCCR_IDENTIFIANT_CLIENT") && a.CodeGreffe is { Length: > 0 } greffe)
            await geste.EcrireAsync("""
                UPDATE v2.BODACC SET BDCCR_IDENTIFIANT_CLIENT = @i
                WHERE BDCCR_ID_BDCRC = @b AND BDCCR_IDENTIFIANT_CLIENT IS NULL AND ISNULL(BDCCR_TYPE_ANNONCE, 'C') IN ('C', '')
                """, ct, new SqlParameter("@i", IdentifiantClient(greffe, id)), new SqlParameter("@b", id));
        return id;
    }

    /// <summary>Bodacc.CalculerIdentifiantClient (Bodacc.cs:259-261) : le code du greffe, puis le numero de l'annonce sur 10 chiffres.</summary>
    internal static string IdentifiantClient(string codeGreffe, long idAnnonce) => codeGreffe + idAnnonce.ToString("0000000000", CultureInfo.InvariantCulture);

    /// <summary>
    /// L'article de la TAXE BODACC d'une annonce preparee : celui de son tarif quand le montant est positif (CODE_TARIF_BODACC.CodeArticle :
    /// 1 -> 831, 2 -> 832, 3 -> 833, 4 -> 834, 5 -> 830, 6 -> 835 -- la table de EcrivainComptesAnnuels.TaxeBodaccAsync) ; null sans taxe. Lu dans RIG_DEV
    /// le 07/12/2026 (lot 32) : une MB1 avec annonce B0003 (tarif 3, 116 EUR) porte l'article 833 sous son titre RCMPM (1 361 des 1 362 DSTE,
    /// TSSEP et CAPI seuls validés depuis 2025 avec annonce), une MB1 sans annonce ne le porte jamais (0 sur 271).
    /// </summary>
    internal static string? ArticleTaxe(Annonce a) => a.Cout is > 0
        ? a.Tarif switch { "1" => "831", "2" => "832", "3" => "833", "4" => "834", "5" => "830", "6" => "835", _ => null }
        : null;

    /// <summary>Ce que l'annonce d'une MODIFICATION publie en plus de l'en-tete (lot 32 du plan-0b5d53ce, MB1 ; VB6\Bin Ult\ULT_CPETIOT\
    /// ULT_GERBODIMR.cls) : le descriptif de chaque evenement, dans l'ordre (« Modification de l'administration. » :2426, « Nouveau siège. » :2310,
    /// « Modification du capital. » :1993), le capital modifie (:1996-2010), l'adresse du nouveau siege (BodaccTransfertEtab :2338-2343) et une
    /// phrase par dirigeant modifie (BodaccDirigeantPP :2490-2525, <see cref="PhraseModificationDirigeant"/>).</summary>
    internal sealed record Modification(string Descriptif, decimal? Capital, string? Monnaie, bool CapitalVariable, int? NouveauSiege,
                                        IReadOnlyList<string> Administration)
    {
        /// <summary>L'activite, la date de debut et le nom commercial de l'etablissement principal, publies quand la modification le touche (PublierActivite :3097,
        /// PublierDateDebut :3078, PublierNomComm :2928).</summary>
        public string? Activite { get; init; }
        public DateTime? DateDebut { get; init; }
        public string? NomCommercial { get; init; }
        /// <summary>La date d'effet, publiee pour la seule reprise d'activite d'un commercant (RACT : 9 annonces MA1 sur 9 depuis 2025 ; aucun autre evenement).</summary>
        public DateTime? DateEffet { get; init; }

        /// <summary>Le fonds achete, apporte ou pris en location-gerance (EcrivainModificationRcs.Fonds.cs), et le siege publie avec lui.</summary>
        public FondsPublie? Fonds { get; init; }
        public int? AdresseSiege { get; init; }

        /// <summary>Un commercant : son etat civil a la place de la denomination ; l'adresse de son etablissement (0 : aucune) seulement s'il en change.</summary>
        public Commercant? Personne { get; init; }
    }

    /// <summary>
    /// La phrase BODACC d'un dirigeant personne physique qui part ou arrive (BodaccDirigeantPP, ULT_GERBODIMR.cls:2490-2525) : « PATRONYME
    /// Prenoms nom d'usage : X n'est plus <fonction developpee>. » (partant, type P) ou « ... devient <fonction developpee>. » (nouveau, type N),
    /// sans majuscule ajoutee. Lu dans RIG_DEV (action 1537853) : « MATHIEU Sylvie Lucienne nom d'usage : GIRARD n'est plus président. ».
    /// </summary>
    internal static string PhraseModificationDirigeant(string patronyme, string prenoms, string? nomUsage, bool part, string fonctionDeveloppee)
    {
        var texte = string.Join(" ", new[] { patronyme, prenoms, string.IsNullOrWhiteSpace(nomUsage) ? "" : $"nom d'usage : {nomUsage.Trim()}",
                                             part ? "n'est plus" : "devient", fonctionDeveloppee }
            .Where(m => m.Trim().Length > 0).Select(m => m.Trim()));
        return texte + ".";
    }

    /// <summary>
    /// ECRIT l'annonce d'une RADIATION (B0010 « RADPP » d'un commercant, B0020 « RADPM » d'une societe : RIG_DEV, 3 283 annonces de RA1, RB1 et RD1 depuis 2025) :
    /// l'en-tete, le detail -- l'identite, l'etablissement et la date de cessation d'une personne physique ; la denomination, la forme et le siege d'une
    /// societe --, « radiation » vraie, puis le lien de l'action. Lot 9 du plan-9ec7f16d, 23/12/2026.
    /// </summary>
    internal static async Task<int> EcrireRadiationAsync(GesteEnCours geste, Annonce a, int idAction, Commercant? commercant, DateTime? cessation, CancellationToken ct)
    {
        var id = await EnteteAsync(geste, a, false, ct);
        var detail = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML", ct);
        if (detail.Count > 0)
            await geste.InsererAsync("v2.BODACC_RCS_XML", "BDCRCX_ID_BDCRCX", new Dictionary<string, object?>
            {
                ["BDCRCX_ID_BDCRC"] = id, ["BDCRCX_STATUT_RCS"] = a.StatutRcs, ["BDCRCX_DENOMINATION_USAGE"] = a.Denomination, ["BDCRCX_FORME_JURIDIQUE_UTI"] = a.Forme,
                ["BDCRCX_SIGLE"] = a.Sigle, ["BDCRCX_ID_ADRBS_SP"] = a.AdresseSiege, ["BDCRCX_ID_ADRBS_EP"] = commercant?.AdresseEtablissement, ["BDCRCX_PATRONYME"] = commercant?.Patronyme,
                ["BDCRCX_PRENOMS_ETAT_CIVIL"] = commercant?.Prenoms, ["BDCRCX_NOM_USAGE"] = commercant?.NomUsage, ["BDCRCX_NOM_COMMERCIAL"] = commercant?.NomCommercial,
                ["BDCRCX_DATE_CESSATION_ACTIVITE"] = commercant is null ? null : cessation,
                ["BDCRCX_VARIABLE"] = false, ["BDCRCX_RADIATION"] = true, ["BDCRCX_BODACC_CATEGORIE"] = a.Categorie, ["BDCRCX_CODE_GREFFE"] = a.CodeGreffe,
            }.Where(v => detail.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        await geste.EcrireAsync("UPDATE rcs.Action SET IdAnnonceBodacc = @b WHERE Id = @a", ct, new SqlParameter("@b", id), new SqlParameter("@a", idAction));
        return id;
    }

    /// <summary>Un avis prealable (BOAP, etape 4RBOAP ; lot 39 du plan-9ec7f16d, 25/12/2026) : A0002 pour une personne morale, A0001 pour une personne physique, au tarif du type ; la categorie dit une personne morale ou
    /// physique et un etablissement principal ou non (16 et 5 des 21 annonces tirees au sort). L'inscrit, son siege et son capital viennent du dossier.</summary>
    internal static async Task<(Annonce? Annonce, string? Refus)> AvisPrealableAsync(GesteEnCours geste, DepotsRcsV2.EntiteRcs dossier, bool physique, bool principal, CancellationToken ct)
    {
        var type = physique ? "A0001" : "A0002";
        var types = await EditionsV2.ColonnesAsync(geste, "v2.TYPE_BODACC", ct);
        var tarifs = await EditionsV2.ColonnesAsync(geste, "v2.CODE_TARIF_BODACC", ct);
        var annonce = new Annonce(type, null, null, null, "", (physique ? "VPPA" : "VPMA") + (principal ? "C" : "S"), "", null, null, null, null, null) { Oppositions = "" };
        if (types.Contains("R_TYPEBODACC_TARIF_EN_COURS") && tarifs.Contains("R_CODETARIFB_MONTANT") && tarifs.Contains("R_CODETARIFB_MONNAIE"))
            await using (var r = await geste.LireAsync("""
                SELECT RTRIM(t.R_CODETARIFB_VALEUR) AS Tarif, t.R_CODETARIFB_MONTANT AS Montant, RTRIM(t.R_CODETARIFB_MONNAIE) AS Monnaie FROM v2.TYPE_BODACC AS b
                JOIN v2.CODE_TARIF_BODACC AS t ON t.R_CODETARIFB_VALEUR = b.R_TYPEBODACC_TARIF_EN_COURS WHERE b.R_TYPEBODACC_VALEUR = @t
                """, ct, new SqlParameter("@t", type)))
                if (await r.ReadAsync(ct))
                    annonce = annonce with { Cout = r["Montant"] is DBNull ? null : Convert.ToDouble(r["Montant"], CultureInfo.InvariantCulture), Monnaie = Opt(r, "Monnaie"), Tarif = Opt(r, "Tarif") };
        var (complete, refus) = await CompleterDossierAsync(geste, dossier, annonce, ct);
        if (complete is null) return (null, refus);
        if (physique) return (complete with { Denomination = null, Forme = null, Sigle = null }, null);
        // Une immatriculation secondaire s'annonce sous le greffe de son siege (BDCRCX_CODE_GREFFE de l'avis 732576 : 9201, HORS_RESSORT).
        if (dossier.TypeRcs.EndsWith('2'))
            await using (var r = await geste.LireAsync("SELECT TOP (1) RTRIM(CodeGreffe) AS CodeGreffe FROM rcs.ImmatriculationExterieure WHERE IdDossier = @d AND EstSupprimee = 0 AND EstAncienSiege = 0 ORDER BY Ordre, Id", ct, new SqlParameter("@d", dossier.Id)))
                if (await r.ReadAsync(ct) && Opt(r, "CodeGreffe") is { } siege) complete = complete with { CodeGreffe = siege };
        var (montant, monnaie) = await CapitalAsync(geste, dossier.Id, ct);
        return (complete with { Capital = montant, MonnaieCapital = montant is null ? null : monnaie }, null);
    }

    /// <summary>L'ancien proprietaire d'un fonds vendu (le detail « PPRO »).</summary>
    internal sealed record PrecedentProprietaire(bool Morale, string? Denomination, string? Patronyme, string? Prenoms, string? Usage, string? Siren, string? Greffe, string? Gestion)
    {
        public bool NonInscrit { get; init; }
    }

    /// <summary>Le fonds repris qu'annonce une immatriculation (B1_A, B1_L, A1_A, A1_L ; lot 11 du plan-30d57fd7) : l'établissement, le journal, l'origine et les oppositions d'une vente ; l'ancien exploitant (« PPRO » d'une vente, « PE » sinon).</summary>
    internal sealed record FondsPublie(int? AdresseEtablissement, string? TypeAdresse, string? Journal, DateTime? Parution, string? Origine, string? Oppositions, string? DeclarationCreances, bool Vente, PrecedentProprietaire? Ancien);

    private static Task<int> DetailAncienAsync(GesteEnCours geste, HashSet<string> det, int idDetail, string type, PrecedentProprietaire p, CancellationToken ct) =>
        geste.InsererAsync("v2.BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCXD", new Dictionary<string, object?>
        {
            ["BDCRCXD_ID_BDCRCX"] = idDetail, ["BDCRCXD_TYPE_DETAIL"] = type, ["BDCRCXD_SIREN"] = p.Siren, ["BDCRCXD_CODE_GREFFE"] = p.Greffe, ["BDCRCXD_NON_INSCRIT"] = p.NonInscrit,
            ["BDCRCXD_DENOMINATION_USAGE"] = p.Denomination, ["BDCRCXD_PATRONYME"] = p.Patronyme, ["BDCRCXD_PRENOMS"] = p.Prenoms, ["BDCRCXD_NOM_USAGE"] = p.Usage, ["BDCRCXD_PM"] = p.Morale,
            ["BDCRCXD_STATUT_RCS"] = p.Gestion is { Length: > 4 } g && char.IsLetter(g[4]) ? g[4..5] : null, ["BDCRCXD_NUM_GESTION"] = p.Gestion,
        }.Where(v => det.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);

    /// <summary>Le fonds qu'annonce un avis prealable ; <paramref name="Patronyme"/> et la suite : l'acheteur commercant.</summary>
    internal sealed record FondsAchete(string Activite, DateTime? Debut, int IdAdresse, string Qualite, string Journal, DateTime Parution, string Origine, string Oppositions, string Descriptif,
                                       string? Patronyme, string? Prenoms, string? Usage, PrecedentProprietaire Ancien);

    /// <summary>ECRIT un avis prealable : l'en-tete, prealable et numerote ; le detail de l'acheteur et du fonds ; l'ancien proprietaire ; le lien de l'action. Rend l'id de l'annonce.</summary>
    internal static async Task<int> EcrireAvisPrealableAsync(GesteEnCours geste, Annonce a, int idAction, string numeroAvis, FondsAchete f, CancellationToken ct)
    {
        var id = await EnteteAsync(geste, a, false, ct);
        var entete = await EditionsV2.ColonnesAsync(geste, "v2.BODACC", ct);
        await geste.EcrireAsync($"UPDATE v2.BODACC SET BDCCR_BODACC_PREALABLE = 1{(entete.Contains("BDCCR_NUM_AP") ? ", BDCCR_NUM_AP = @n" : "")} WHERE BDCCR_ID_BDCRC = @b", ct, new SqlParameter("@n", numeroAvis), new SqlParameter("@b", id));
        var detail = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML", ct);
        if (detail.Count > 0)
        {
            var idDetail = await geste.InsererAsync("v2.BODACC_RCS_XML", "BDCRCX_ID_BDCRCX", new Dictionary<string, object?>
            {
                ["BDCRCX_ID_BDCRC"] = id, ["BDCRCX_STATUT_RCS"] = a.StatutRcs, ["BDCRCX_DENOMINATION_USAGE"] = a.Denomination, ["BDCRCX_FORME_JURIDIQUE_UTI"] = a.Forme, ["BDCRCX_SIGLE"] = a.Sigle,
                ["BDCRCX_MONTANT"] = a.Capital, ["BDCRCX_MONNAIE"] = a.MonnaieCapital, ["BDCRCX_VARIABLE"] = false, ["BDCRCX_ACTIVITE_DECLAREE"] = f.Activite, ["BDCRCX_ID_ADRBS_SP"] = a.AdresseSiege, ["BDCRCX_ID_ADRBS_EP"] = f.IdAdresse,
                ["BDCRCX_TYPE_ADRESSE"] = f.Qualite, ["BDCRCX_PATRONYME"] = f.Patronyme, ["BDCRCX_PRENOMS_ETAT_CIVIL"] = f.Prenoms, ["BDCRCX_NOM_USAGE"] = f.Usage, ["BDCRCX_DESCRIPTIF"] = f.Descriptif, ["BDCRCX_DATE_DEBUT_ACTIVITE"] = f.Debut,
                ["BDCRCX_RADIATION"] = false, ["BDCRCX_JOURNAL_TITRE"] = f.Journal, ["BDCRCX_JOURNAL_DATE"] = f.Parution, ["BDCRCX_ORIGINE_FONDS"] = f.Origine, ["BDCRCX_OPPOSITIONS"] = f.Oppositions, ["BDCRCX_BODACC_CATEGORIE"] = a.Categorie,
                ["BDCRCX_CODE_GREFFE"] = a.CodeGreffe,
            }.Where(v => detail.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            var det = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML_DET", ct);
            if (det.Contains("BDCRCXD_ID_BDCRCX"))
                await DetailAncienAsync(geste, det, idDetail, "PPRO", f.Ancien, ct);
        }
        await geste.EcrireAsync("UPDATE rcs.Action SET IdAnnonceBodacc = @b WHERE Id = @a", ct, new SqlParameter("@b", id), new SqlParameter("@a", idAction));
        return id;
    }

    /// <summary>
    /// ECRIT l'annonce d'une MODIFICATION (le type BODACC des evenements, B0003 « MODIF » pour DSTE, TSSEP et CAPI dans RIG_DEV) : l'en-tete
    /// v2.BODACC, le detail v2.BODACC_RCS_XML (statut, denomination, forme, sigle, descriptif, categorie, code greffe ; le capital s'il est
    /// modifie, le nouveau siege s'il est transfere -- ni l'un ni l'autre sinon, comme les BODACC 743830 et 743764 de RIG_DEV) et un detail
    /// « DIRI » par dirigeant modifie, puis le lien de l'action. Rend l'id de l'annonce.
    /// </summary>
    internal static async Task<int> EcrireModificationAsync(GesteEnCours geste, Annonce a, int idAction, Modification m, CancellationToken ct)
    {
        var id = await EnteteAsync(geste, a, false, ct);
        var detail = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML", ct);
        if (detail.Count > 0)
        {
            var idDetail = await geste.InsererAsync("v2.BODACC_RCS_XML", "BDCRCX_ID_BDCRCX", new Dictionary<string, object?>
            {
                ["BDCRCX_ID_BDCRC"] = id, ["BDCRCX_STATUT_RCS"] = a.StatutRcs, ["BDCRCX_DENOMINATION_USAGE"] = a.Denomination,
                ["BDCRCX_FORME_JURIDIQUE_UTI"] = a.Forme, ["BDCRCX_SIGLE"] = a.Sigle, ["BDCRCX_ID_ADRBS_SP"] = m.NouveauSiege ?? m.AdresseSiege,
                ["BDCRCX_MONTANT"] = m.Capital, ["BDCRCX_MONNAIE"] = m.Capital is null ? null : m.Monnaie, ["BDCRCX_VARIABLE"] = m.Capital is not null && m.CapitalVariable,
                ["BDCRCX_DESCRIPTIF"] = m.Descriptif, ["BDCRCX_ACTIVITE_DECLAREE"] = m.Activite, ["BDCRCX_DATE_DEBUT_ACTIVITE"] = m.DateDebut, ["BDCRCX_DATE_EFFET"] = m.DateEffet, ["BDCRCX_NOM_COMMERCIAL"] = m.NomCommercial, ["BDCRCX_RADIATION"] = false, ["BDCRCX_BODACC_CATEGORIE"] = a.Categorie, ["BDCRCX_CODE_GREFFE"] = a.CodeGreffe,
                ["BDCRCX_PATRONYME"] = m.Personne?.Patronyme, ["BDCRCX_PRENOMS_ETAT_CIVIL"] = m.Personne?.Prenoms, ["BDCRCX_NOM_USAGE"] = m.Personne?.NomUsage, ["BDCRCX_ID_ADRBS_EP"] = m.Fonds?.AdresseEtablissement ?? (m.Personne is { AdresseEtablissement: > 0 } p ? p.AdresseEtablissement : null),
                ["BDCRCX_TYPE_ADRESSE"] = m.Fonds?.TypeAdresse, ["BDCRCX_JOURNAL_TITRE"] = m.Fonds?.Journal, ["BDCRCX_JOURNAL_DATE"] = m.Fonds?.Parution, ["BDCRCX_ORIGINE_FONDS"] = m.Fonds?.Origine,
                ["BDCRCX_OPPOSITIONS"] = m.Fonds?.Oppositions, ["BDCRCX_DECLARATION_CREANCES"] = m.Fonds?.DeclarationCreances,
            }.Where(v => detail.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            var det = await EditionsV2.ColonnesAsync(geste, "v2.BODACC_RCS_XML_DET", ct);
            if (det.Contains("BDCRCXD_ID_BDCRCX") && m.Fonds?.Ancien is { } ancien) await DetailAncienAsync(geste, det, idDetail, m.Fonds.Vente ? "PPRO" : "PE", ancien, ct);
            if (det.Contains("BDCRCXD_ID_BDCRCX"))
                foreach (var phrase in m.Administration.Where(p => p.Length > 0))
                    await geste.InsererAsync("v2.BODACC_RCS_XML_DET", "BDCRCXD_ID_BDCRCXD", new Dictionary<string, object?>
                    {
                        ["BDCRCXD_ID_BDCRCX"] = idDetail, ["BDCRCXD_TYPE_DETAIL"] = "DIRI", ["BDCRCXD_ADMINISTRATION"] = phrase,
                        ["BDCRCXD_NON_INSCRIT"] = false, ["BDCRCXD_PM"] = false,
                    }.Where(v => det.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        }
        await geste.EcrireAsync("UPDATE rcs.Action SET IdAnnonceBodacc = @b WHERE Id = @a", ct,
            new SqlParameter("@b", id), new SqlParameter("@a", idAction));
        return id;
    }

    // fix-ok: cause mesuree (lot 47 du plan-0b5d53ce, 11/12/2026) -- le code greffe etait lu du seul commun.Reprise, vide sur la copie de dev :
    // les annonces BODACC des DCA de la V3 y portaient BDCRCX_CODE_GREFFE nul, contre « 9995 » (INFO_GREFFE.CODE_GREFFE de RIG_DEV) pour
    // celles de RIG v2 (action 1550632). DepotsPcV2 (lot 37) lisait deja INFO_GREFFE d'abord -- mesure du 09/12/2026 : la PUBLICITE 37388
    // de RIG_DEV porte « 9995 » + « 2025RJ0620 » + sa source (OPE_PUBLICITE.cs:820-825) : une seule lecture, ici (decision du plan).
    /// <summary>
    /// LE CODE DU GREFFE DE LA BASE, seule lecture pour les ecrans : INFO_GREFFE.CODE_GREFFE (le _codeGreffe de RIG v2, celui que ses annonces
    /// et ses identifiants client portent : 9995 sur RIG_DEV) ; a defaut, le greffe de la reprise V3 (commun.Reprise, la plus recente). Null
    /// sans l'un ni l'autre (un banc sans greffe).
    /// </summary>
    internal static async Task<string?> CodeGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT TOP (1) RTRIM(CodeGreffe) FROM ref.InformationGreffe", ct))
            if (await r.ReadAsync(ct) && r.GetString(0) is { Length: > 0 } code) return code;
        if (await EditionsV2.ColonnesAsync(geste, "commun.Reprise", ct) is not { Count: > 0 }) return null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) rp.CodeGreffe FROM commun.Reprise AS rp ORDER BY rp.ReprisLe DESC, rp.Id DESC", ct))
            return await r.ReadAsync(ct) ? Opt(r, "CodeGreffe") : null;
    }

    /// <summary>Le compte rendu du message du geste.</summary>
    internal static string Message(Annonce a) => a.Etat == AttenteSiren
        ? $"annonce BODACC {a.Type} en attente du SIREN" : $"annonce BODACC {a.Type} à envoyer";
}
