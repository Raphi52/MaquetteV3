using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CE QUE LES RELANCES DE RIG v2 ECRIVENT EN PLUS DE LA RELANCE, partage par les ecrivains des relances
/// (EcrivainRelancesComptesAnnuels, EcrivainRelancesBeneficiaires) : le moteur PROC_RSURV
/// (SURVEILLANCES\PROC_RSURV\PROC_RSURV.cs) est le meme pour toutes les natures de diligence, regle par nature, processus
/// RSURV et numero de relance dans NATURE_DILIGENCE_PARAM. Plan « RIG v3 100 % fonctionnel », lot 8, 26/11/2026 (code
/// sorti tel quel d'EcrivainRelancesComptesAnnuels.cs, ou il etait ecrit pour la seule nature SDCA).
///   - les reglages de la relance N (type de relance, delai, parametre d'edition, file d'impression) ;
///   - la date limite (NatureDiligence.CalculDateLimiteRelance) ;
///   - la demande RSURV validee d'un dossier, ou celle du lot (Demande.CreateDemande puis Cloturer(Validee)) ;
///   - le courrier de la relance (v2.DEMANDE_EDITION, GenererLesEditionsRelance, PROC_RSURV.cs:320-380).
/// </summary>
internal static class RelancesRsurv
{
    /// <summary>Les reglages de la relance N d'une nature, processus RSURV : type de relance, delai, parametre d'edition et file
    /// d'impression. Une base sans la table de reglages les laisse vides : relance « S », sans limite ni courrier.</summary>
    internal sealed record Reglages(string Type, string? Delai, string? CodeEdition, string? File)
    {
        /// <summary>Le reglage DestinataireRelance (« D » : le courrier va au premier dirigeant, PROC_RSURV.cs:391-402 ; « S » ou rien : a
        /// la societe). RIG_DEV (03/12/2026) : SDCA relance 2 = « S ». Lot 5 du plan-0b5d53ce.</summary>
        public string? Destinataire { get; init; }
    }

    /// <summary>Le destinataire du courrier de relance : sa designation et le bloc de son adresse (« ligne|ligne »).</summary>
    internal sealed record DestinataireCourrier(string Designation, string Bloc);

    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- le courrier de relance n'avait ni adresse ni destinataire
    // « premier dirigeant » (NON REPRIS d'EcrivainRelancesComptesAnnuels) : DestinataireAsync les lit comme GenererLesEditionsRelance,
    // CourrierAsync les pose ; sans eux (bloc null), l'ecriture d'avant est inchangee (bancs PROC_DCA_RELANCE et PROC_DBE_*).
    /// <summary>
    /// Le destinataire du courrier de relance du dossier (GenererLesEditionsRelance, PROC_RSURV.cs:372-405) : la designation du dossier
    /// <paramref name="designation"/> (DesignationShortAvecCivilite) et l'adresse de son ETABLISSEMENT REFERENT (DossierRCS.EtablissementReferent,
    /// _Dossier\DossierRCS.cs:868-940 : une personne morale de type « 1 » son siege SPM ou HRM, sinon le premier etablissement du ressort --
    /// EPP, EPM, ESM, APA, puis EC, puis SPM, par numero d'ordre -- non supprime) ; une personne morale dont le premier representant legal
    /// vivant (GetDirigeantsRepresentantLegauxVivants, :1254-1262 : fonction R_FONCTIONDI_REP_LEGAL, non supprime, par numero d'ordre) est une
    /// personne physique a la meme adresse : sa designation s'ajoute a la ligne suivante ; reglage DestinataireRelance « D » : le courrier va a
    /// ce premier dirigeant, a son adresse (DesignationShortSansCivilite). Un dossier sans etablissement referent garde un bloc vide (signale a
    /// l'ecran dans RIG v2, FT 15679, et editable). Le siege a l'etranger (IsSiegeEtranger) : le premier etablissement du ressort
    /// (AdresseReferentAsync).
    /// </summary>
    internal static async Task<DestinataireCourrier> DestinataireAsync(GesteEnCours geste, int idDossier, string designation, string? reglage,
        CancellationToken ct)
    {
        var (adresseReferent, pm) = await AdresseReferentAsync(geste, idDossier, ct);
        var bloc = adresseReferent is { } a ? await EditionsEvenement.BlocAdresseAsync(geste, a, ct) : "";

        // Le premier representant legal vivant.
        (int? Adresse, bool Pp, string AvecCivilite, string SansCivilite)? premier = null;
        if (await Scalaire(geste, "SELECT OBJECT_ID(N'v2.DIRIGEANT')", ct) is not DBNull and not null
            && await Scalaire(geste, "SELECT OBJECT_ID(N'v2.FONCTION_DIRIGEANT')", ct) is not DBNull and not null
            && (await ColonnesAsync(geste, "v2.FONCTION_DIRIGEANT", ct)).Contains("R_FONCTIONDI_REP_LEGAL"))
        {
            var pp = (await ColonnesAsync(geste, "v2.DIRIGEANT_PP", ct)).Contains("DRGPP_NOM_USAGE");
            var pmCol = (await ColonnesAsync(geste, "v2.DIRIGEANT_PM", ct)).Contains("DRGPM_DENOMINATION_STATUT");
            await using var r = await geste.LireAsync($"""
                SELECT TOP (1) g.DRGNT_ID_ADRBS,
                       {(pp ? "CONVERT(bit, CASE WHEN p.DRGPP_ID_DRGNT IS NOT NULL THEN 1 ELSE 0 END)" : "CONVERT(bit, 0)")} AS Pp,
                       {(pp ? "LTRIM(RTRIM(CONCAT(p.DRGPP_CIVILITE, ' ', p.DRGPP_NOM_USAGE, ' ', p.DRGPP_PRENOM_USAGE)))" : "''")} AS AvecCivilite,
                       {(pp ? "LTRIM(RTRIM(CONCAT(p.DRGPP_NOM_USAGE, ' ', p.DRGPP_PRENOM_USAGE)))" : "''")} AS SansCivilitePp,
                       {(pmCol ? "ISNULL(m.DRGPM_DENOMINATION_STATUT, '')" : "''")} AS DenominationPm
                FROM v2.DIRIGEANT AS g JOIN v2.FONCTION_DIRIGEANT AS f ON f.R_FONCTIONDI_VALEUR = g.DRGNT_FONCTION_DIRIGEANT AND f.R_FONCTIONDI_REP_LEGAL = 1
                {(pp ? "LEFT JOIN v2.DIRIGEANT_PP AS p ON p.DRGPP_ID_DRGNT = g.DRGNT_ID_DRGNT" : "")}
                {(pmCol ? "LEFT JOIN v2.DIRIGEANT_PM AS m ON m.DRGPM_ID_DRGNT = g.DRGNT_ID_DRGNT" : "")}
                WHERE g.DRGNT_ID_DSRCS = @d AND ISNULL(g.DRGNT_SUPPRIME, 0) = 0
                ORDER BY g.DRGNT_NUM_ORDRE, g.DRGNT_ID_DRGNT
                """, ct, new SqlParameter("@d", idDossier));
            if (await r.ReadAsync(ct))
            {
                var estPp = r.GetBoolean(1);
                premier = (r.IsDBNull(0) ? null : r.GetInt32(0), estPp, estPp ? r.GetString(2) : r.GetString(4), estPp ? r.GetString(3) : r.GetString(4));
            }
        }
        if (pm && premier is { Pp: true } dirigeant && adresseReferent is not null && dirigeant.Adresse is { } adresseDirigeant
            && (adresseDirigeant == adresseReferent || await EditionsEvenement.BlocAdresseAsync(geste, adresseDirigeant, ct) == bloc))
            designation += "\r\n" + dirigeant.AvecCivilite;
        if (reglage == "D" && premier is { Adresse: { } adresse } choisi)
            return new DestinataireCourrier(choisi.SansCivilite, await EditionsEvenement.BlocAdresseAsync(geste, adresse, ct));
        return new DestinataireCourrier(designation, bloc);
    }

    // fix-ok: cette copie de la regle n'appliquait pas le siege etranger (InscritPM.IsSiegeEtranger) ; une seule regle desormais,
    // DestinataireDossierV2.AdresseReferentAsync (PROC_DCA_INJ.gestes blocs 8, 10 et 11 ; PROC_DCA.gestes bloc 52, lot 5, 03/12/2026).
    /// <summary>L'adresse (ADRBS) de l'ETABLISSEMENT REFERENT du dossier (DossierRCS.EtablissementReferent, _Dossier\DossierRCS.cs:874-893 :
    /// DestinataireDossierV2.AdresseReferentAsync) et si le dossier est une personne morale ; adresse null : aucun etablissement referent
    /// adresse. La lettre recommandee d'un refus DCA (PROC_DCA.cs:1245-1247) porte la meme adresse.</summary>
    internal static async Task<(int? Adresse, bool PersonneMorale)> AdresseReferentAsync(GesteEnCours geste, int idDossier, CancellationToken ct)
    {
        var adresseReferent = await DestinataireDossierV2.AdresseReferentAsync(geste, idDossier, ct);
        var pm = await Scalaire(geste, """
            SELECT CONVERT(bit, CASE WHEN ISNULL(e.Patronyme, '') = '' THEN 1 ELSE 0 END)
            FROM rec.DossierRcs AS d LEFT JOIN rec.Entreprise AS e ON e.Id = d.IdEntreprise WHERE d.Id = @d
            """, ct, new SqlParameter("@d", idDossier)) is true;
        return (adresseReferent, pm);
    }

    /// <summary>Les reglages de la relance <paramref name="relance"/> de la nature <paramref name="nature"/> (NATURE_DILIGENCE_PARAM,
    /// processus RSURV) ; type « S » sans reglage TypeRelance (PROC_RSURV.cs:334-335).</summary>
    internal static async Task<Reglages> ReglagesAsync(GesteEnCours geste, string nature, int relance, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        if (await Scalaire(geste, "SELECT OBJECT_ID(N'v2.NATURE_DILIGENCE_PARAM')", ct) is not DBNull and not null)
            await using (var r = await geste.LireAsync("""
                SELECT NADIP_CODE_PARAM, NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM
                WHERE NADIP_NATURE_DILIGENCE = @nature AND NADIP_CODE_PROCESSUS = 'RSURV' AND NADIP_NUM_ORDRE = @num
                  AND NADIP_CODE_PARAM IN ('TypeRelance', 'DelaiRelance', 'CodeParamEdition', 'FileImpression', 'DestinataireRelance')
                """, ct, new SqlParameter("@nature", nature), new SqlParameter("@num", relance)))
                while (await r.ReadAsync(ct)) valeurs[FormeLigne.Texte(r, "NADIP_CODE_PARAM")] = FormeLigne.Texte(r, "NADIP_VALEUR_PARAM");
        string? Lu(string code) => valeurs.TryGetValue(code, out var v) && v.Length > 0 ? v : null;
        return new Reglages(Lu("TypeRelance") ?? "S", Lu("DelaiRelance"), Lu("CodeParamEdition"), Lu("FileImpression")) { Destinataire = Lu("DestinataireRelance") };
    }

    /// <summary>La date limite d'apres le reglage DelaiRelance (« Jour=15 », « Mois=1 », « Annee=1 ») : la derniere cle lue
    /// l'emporte, comme NatureDiligence.CalculDateLimiteRelance (NatureDiligence.cs:233-249) ; null sans reglage.</summary>
    internal static DateTime? Limite(string? delai, DateTime jour)
    {
        if (string.IsNullOrWhiteSpace(delai)) return null;
        var cles = delai.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=', 2))
                        .Where(x => x.Length == 2).ToDictionary(x => x[0].Trim(), x => x[1].Trim(), StringComparer.Ordinal);
        DateTime? limite = null;
        if (cles.TryGetValue("Jour", out var j) && int.TryParse(j, CultureInfo.InvariantCulture, out var nj)) limite = jour.AddDays(nj);
        if (cles.TryGetValue("Mois", out var m) && int.TryParse(m, CultureInfo.InvariantCulture, out var nm)) limite = jour.AddMonths(nm);
        if (cles.TryGetValue("Annee", out var a) && int.TryParse(a, CultureInfo.InvariantCulture, out var na)) limite = jour.AddYears(na);
        return limite;
    }

    /// <summary>Une demande RSURV validee (Demande.CreateDemande puis Cloturer(Validee), PROC_RSURV.cs:344-348 et :245-247) : du
    /// dossier <paramref name="idDossier"/>, ou celle du lot (null) ; <paramref name="idAction"/> = l'action RCS que la demande
    /// porte (trt.Dmnd.AddActionRcs, l. 163), null sinon. <paramref name="processus"/> : le code de la demande du moteur qui la
    /// cree -- « RSURV » pour une relance, « ISURV » pour le lot des injonctions (InjonctionsIsurv.cs).</summary>
    /// <paramref name="etat"/> : « V » (validee), ou « T » (terminee) pour la relance d'une ligne DECOCHEE de la recherche (PROC_RSURV._ValiderLesRelances,
    /// PROC_RSURV.cs:340 du 02/12/2026 : « trtRelance.EstCoche ? Validee : Terminee ») -- sans date de validation, que seul l'etat V pose (le
    /// declencheur de DEMANDE, BaseDeDonnées\RigDatabase\dbo\Tables\DEMANDE.sql:205-208).
    internal static async Task<(int? Id, string? Numero, string? Refus)> DemandeAsync(GesteEnCours geste, int? idDossier, string nom, string? indicatif,
        int? mere, string? parametres, int? idAction, CancellationToken ct, string processus = "RSURV", string etat = "V")
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (null, null, refus);
        var valeurs = new Dictionary<string, object?>
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_ETAT_DEMANDE"] = etat, ["DMND_CODE_PROSS"] = processus,
            ["DMND_ID_DSRCS"] = idDossier, ["DMND_NOM"] = nom.Length > 255 ? nom[..255] : nom,
            ["DMND_NUM_INDICATIF"] = indicatif, ["DMND_LES_NUMEROS"] = indicatif, ["DMND_ID_DMND_MERE"] = mere,
            ["DMND_TEXTE_PARAMETRE"] = parametres, ["DMND_DATE_CREATION"] = geste.Maintenant,
            ["DMND_DATE_VALIDATION"] = etat == "V" ? geste.Maintenant : null,
            ["DMND_EN_COURS"] = false, ["DMND_NOM_UTILISATEUR"] = geste.Agent.NomAffiche,
        };
        if (idAction is not null) valeurs["DMND_ID_ACTRC"] = idAction;
        // L'arrivee, la categorie et la ligne du rapport general que Demande.CreateDemande cree avec elle (Demande.cs:476-517), la ligne
        // close a l'etat de cloture (Cloturer) : CreationV2.InsererDemandeAvecArriveeAsync (lot 5, puis lot 18 du plan-0b5d53ce).
        var (id, refusArrivee) = await CreationV2.InsererDemandeAvecArriveeAsync(geste, processus, etat, valeurs, ct);
        if (id is null) return (null, null, refusArrivee);
        return (id.Value, numero, null);
    }

    /// <summary>Le courrier de la relance (v2.DEMANDE_EDITION) du dossier <paramref name="idDossier"/>, si le parametre d'edition
    /// de ses reglages existe ; son libelle (celui du parametre + la nature, PROC_RSURV.cs:366), null sinon.</summary>
    /// <paramref name="bloc"/> : le bloc d'adresse du destinataire (DestinataireAsync, DMNED_BLOC_ADRESSE_DESTINATAIRE) ; null : non pose.
    internal static Task<string?> CourrierAsync(GesteEnCours geste, int idDemande, int idDossier, string designation, string nature,
        Reglages reglages, CancellationToken ct, string? bloc = null)
        => reglages.CodeEdition is null
            ? Task.FromResult<string?>(null)
            : EditionAsync(geste, idDemande, reglages.CodeEdition, $" {nature}", "DOSSIER_RCS", idDossier.ToString(CultureInfo.InvariantCulture),
                           reglages.File, designation, ct, bloc);

    /// <summary>
    /// Une demande d'edition (v2.DEMANDE_EDITION) par son parametre d'edition <paramref name="code"/>, comme
    /// DemandeEdition.CreateDemandeEditionByParametreGeneration (DemandeEdition.cs:2579-2600) : le libelle du parametre (suivi de
    /// <paramref name="suffixe"/>), son type de generation et son code CFECP, l'entite source <paramref name="entite"/> et son id, la
    /// file <paramref name="lot"/>. Null si la base n'a pas ce parametre : RIG v2 ne cree alors aucune edition (la fabrique rend null).
    /// Le courrier d'une relance (RSURV, entite DOSSIER_RCS) et l'ordonnance d'une injonction (ISURV, entite DECI_JUDICIAIRE,
    /// PROC_ISURV.cs:420-426) passent par ici.
    /// </summary>
    // fix-ok: extension mesuree, pas un correctif -- l'injonction ISURV (lot 8, 26/11/2026) ecrit son ordonnance par la meme fabrique
    // que le courrier de relance (CreateDemandeEditionByParametreGeneration) : la meme ecriture, partagee plutot que recopiee ; idem
    // pour la demande d'un autre processus (DemandeAsync, « ISURV ») et le libelle du groupe de la nature (GroupeAsync).
    internal static async Task<string?> EditionAsync(GesteEnCours geste, int idDemande, string code, string suffixe, string entite, string idSource,
        string? lot, string? designation, CancellationToken ct, string? bloc = null)
    {
        if (await Scalaire(geste, "SELECT OBJECT_ID(N'v2.PARAMETRE_EDITION')", ct) is DBNull or null) return null;
        // Les colonnes du parametre que la table du greffe porte (une base de banc n'en a qu'une partie).
        var colonnesParametre = await ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct);
        string Colonne(string nom) => colonnesParametre.Contains(nom) ? nom : $"NULL AS {nom}";
        (string Libelle, bool RectoVerso, bool Afficher, object? Cfecp, string TypeGeneration)? parametre = null;
        await using (var r = await geste.LireAsync($"""
            SELECT PRMED_LIBELLE, PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_CFECP,
                   {Colonne("PRMED_TYPE_GENERATION")}, {Colonne("PRMED_LISTE")}
            FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @code
            """, ct, new SqlParameter("@code", code)))
            if (await r.ReadAsync(ct))
                parametre = (FormeLigne.Texte(r, "PRMED_LIBELLE"), r["PRMED_RECTO_VERSO"] is true, r["PRMED_AFFICHER_AVANT_IMPRESSION"] is true,
                             r["PRMED_CODE_CFECP"] is DBNull ? null : r["PRMED_CODE_CFECP"],
                             TypeGeneration(FormeLigne.Texte(r, "PRMED_TYPE_GENERATION"), FormeLigne.Texte(r, "PRMED_LISTE")));
        if (parametre is not { } p) return null;
        var libelle = $"{p.Libelle}{suffixe}";
        var valeurs = ValeursEdition(geste, idDemande);
        valeurs["DMNED_RECTO_VERSO"] = p.RectoVerso;
        valeurs["DMNED_AFF_AVANT_IMPRESSION"] = p.Afficher;
        valeurs["DMNED_LIBELLE_DOCUMENT"] = libelle;
        valeurs["DMNED_CODE_ENTITE_SOURCE"] = entite;
        valeurs["DMNED_VALEUR_ID_SOURCE"] = idSource;
        valeurs["DMNED_CODE_CFECP"] = p.Cfecp;
        valeurs["DMNED_LOT"] = lot;
        valeurs["DMNED_DESIGNATION_DESTINATAIRE"] = designation;
        if (bloc is not null) valeurs["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = bloc;
        // Le type de generation du parametre (CreateDemandeEditionByParametreGeneration, DemandeEdition.cs:2588-2589).
        valeurs["DMNED_TYPE_GENERATION"] = p.TypeGeneration;
        // Les colonnes que la table du greffe porte (une base de banc n'en a qu'une partie) : celles de RIG v2 sinon.
        var presentes = await ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
            valeurs.Where(v => presentes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        return libelle;
    }

    /// <summary>Les valeurs qu'une demande d'edition neuve porte dans RIG v2 (DemandeEdition.CreateDemandeEdition : media, etat
    /// d'emission, phase, utilisateur, une impression d'un exemplaire), pour la demande <paramref name="idDemande"/> ; l'appelant
    /// complete le document, la source et le destinataire. Le courrier de relance (EditionAsync) et les editions d'un evenement
    /// (EditionsEvenement.cs) partent de la.</summary>
    // fix-ok: extraction mesuree, pas un correctif -- les editions d'un evenement (lot 8, 27/11/2026, objection du controle final :
    // OPE_TRAITEMENTS.cs:822-835 cree ces editions) ecrivent les memes valeurs par defaut que le courrier de relance ; partagees ici
    // plutot que recopiees. EditionAsync garde son comportement (mêmes cles, memes valeurs ; banc PROC_DCA_RELANCE et PROC_DBE_*).
    internal static Dictionary<string, object?> ValeursEdition(GesteEnCours geste, int idDemande) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["DMNED_ID_DMND"] = idDemande, ["DMNED_DATE_CREATION"] = geste.Maintenant, ["DMNED_TYPE_PAPIER"] = "NORMAL",
        ["DMNED_MEDIA"] = "IMPR", ["DMNED_ETAT_EMISSION"] = "N", ["DMNED_PHASE_TRAITEMENT"] = "C",
        ["DMNED_UTILISATEUR"] = geste.Agent.CompteWindows, ["DMNED_INTERLOCUTEUR"] = geste.Agent.CompteWindows,
        ["DMNED_NOMBRE_EXEMPLAIRE"] = 1, ["DMNED_IMPRESSION"] = true, ["DMNED_PAPIER_TRAME"] = false, ["DMNED_AGRAFAGE"] = false,
        ["DMNED_RECTO_VERSO"] = false, ["DMNED_AFF_AVANT_IMPRESSION"] = false,
        ["DMNED_GROUPAGE_AUTOMATIQUE"] = true, ["DMNED_RESUME"] = false, ["DMNED_READ_ONLY"] = false,
        // Mesure le 26/11/2026 (banc reuni au lot 6 de main, erreur 515 « Cannot insert the value NULL into column
        // 'DMNED_MASQUER_COFFRE_FORT' ») -- RIG_DEV donne a ces colonnes NOT NULL le defaut ((0)) (INFORMATION_SCHEMA de
        // SQL-DEV\DEV), que la base V3 n'a pas repris : la V2 les laisse a ce defaut, ecrit ici en clair (comme
        // EcrivainRegistresJudiciaires).
        ["DMNED_ENVOI_PAR_MAIL"] = false, ["DMNED_HAS_NUMLRAR"] = false, ["DMNED_IS_NON_SUPPRESSIBLE"] = false,
        ["DMNED_HAS_NUMLR"] = false, ["DMNED_MASQUER_COFFRE_FORT"] = false,
    };

    /// <summary>« ... : 2 courriers « … », « … » en file d'édition. », ou l'absence de parametre d'edition (pas de reglage
    /// CodeParamEdition, ou un reglage qui designe un parametre absent de la base : RIG v2 ne cree alors aucun courrier).</summary>
    internal static string Courriers(IReadOnlyCollection<string> courriers)
        => courriers.Count == 0
            ? "aucun courrier, pas de paramètre d'édition pour cette relance dans la base du greffe."
            : $"{courriers.Count} courrier{(courriers.Count > 1 ? "s" : "")} « {string.Join(" », « ", courriers.Distinct())} » en file d'édition.";

    /// <summary>Le libelle du groupe de la nature <paramref name="nature"/> (NATURE_DILIGENCE.R_NATUREDILI_ID_NDILGRP ->
    /// NATURE_DILIGENCE_GROUPE : « Surveillances Président » pour SDBE dans RIG_DEV) ; la nature elle-meme si la base ne le porte
    /// pas. Le nom de la demande du lot d'une relance (PROC_RSURV.cs:225-226) et d'une injonction (PROC_ISURV.cs:651-652).</summary>
    internal static async Task<string> GroupeAsync(GesteEnCours geste, string nature, CancellationToken ct)
    {
        if (await Scalaire(geste, "SELECT OBJECT_ID(N'v2.NATURE_DILIGENCE_GROUPE')", ct) is DBNull or null
            || await Scalaire(geste, "SELECT COL_LENGTH('v2.NATURE_DILIGENCE', 'R_NATUREDILI_ID_NDILGRP')", ct) is DBNull or null)
            return nature;
        return await Scalaire(geste, """
            SELECT gr.NDILGRP_LIBELLE FROM v2.NATURE_DILIGENCE AS n
            JOIN v2.NATURE_DILIGENCE_GROUPE AS gr ON gr.NDILGRP_ID_NDILGRP = n.R_NATUREDILI_ID_NDILGRP
            WHERE n.R_NATUREDILI_VALEUR = @nature
            """, ct, new SqlParameter("@nature", nature)) is string libelle && libelle.Trim().Length > 0 ? libelle.Trim() : nature;
    }

    /// <summary>Une ligne de la liste des dossiers relances (DossierRcsAspose, Rig_Etape_Surveillance\Classes\DossierRcsAspose.cs) : un
    /// exercice relance -- numero de gestion, denomination (InscritPM.Denomination), cloture et limite de depot.</summary>
    // fix-ok: extension, pas un correctif (lot 18, plan-0b5d53ce, 04/12/2026) -- cause mesuree : le constructeur de la liste n'ecrivait que
    // DateCloture, donc aucun dossier SANS exercice (liste SDBE) ne pouvait sortir comme RIG v2 le fait (PROC_RSURV.cs:611-620, branche sans
    // exercice : DateImmat seule) ; le XML et le flux sont desormais la meme chose pour les deux natures.
    /// <summary>Une ligne de la liste : un exercice (<paramref name="Cloture"/> et sa limite de depot), ou un dossier SANS exercice (la relance
    /// des beneficiaires, sa date d'immatriculation : RIG v2 _AjouterLigneListeEditee, PROC_RSURV.cs:616-620, DossierRcsAspose.DateImmat).</summary>
    internal sealed record LigneListe(string NumGestion, string Denomination, DateTime? Cloture, DateTime? Limite, DateTime? Immatriculation = null);

    // fix-ok: extension, pas un correctif (lot 5, plan-0b5d53ce, 03/12/2026) -- la liste des dossiers relances etait absente de la V3
    // (EcrivainRelancesComptesAnnuels, « un document produit sur le poste ») : RIG v2 la pose en DEMANDE_EDITION a fusionner par son
    // service, ses donnees dans la GED (mesure sur RIG_DEV, demandes d'edition 4448594 et 4427164) ; la V3 pose la meme.
    /// <summary>
    /// LA LISTE DES DOSSIERS RELANCES de la relance <paramref name="relance"/> de la nature <paramref name="nature"/>, sur la demande du lot
    /// <paramref name="idDemandeLot"/> (numero <paramref name="numeroLot"/>), comme CreateDemandeEditionListeDossierRcs (PROC_RSURV.cs:466-500)
    /// et DemandeEdition.CreateDemandeEditionForDocWord (RigMetier\Edition\DemandeEdition.cs:728-760) : si le reglage EditionListAspose de la
    /// nature (RSURV, sans numero) vaut « 1 » et que le parametre d'edition de CodeParamEditionListAspose existe (LRNDCA_1_LIST_IMP dans
    /// RIG_DEV), une demande d'edition FUSION_ASPOSE, phase « I » (PHASE_TRAITEMENT_INITIAL, DemandeEditionPourServices.cs:17), non
    /// imprimee (:495), libelle source « SDCA. n occurence(s) » (:493), maquette, libelle et reglages du parametre
    /// (CreateDemandeEditionWithParametreEdition, :~2570), et son FLUX : le XML d'AsposeHelper.ToXML (AmiAspose\AsposeHelper.cs) --
    /// en-tete (TypeEtNomGreffeMaj), pied (PRMED_ADRESSE_MIN, « | » en « - »), titre (« Surveillance des SDCA », la relance et sa date, le
    /// nombre de lignes, la demande mere, les criteres : CriteresRechercheSurveillance.ToString), puis une ligne DossierRcsAspose par
    /// exercice --, zippe dans une GED_RIG de reference DEMANDE_EDITION.DMNED_NUM_DOCUMENT_FLUX (GedRig.CreateGedRig puis ZipFile). Le
    /// service des editions de RIG v2 fusionne la maquette et produit le document Word. Le libelle du document, null sans liste.
    /// Le XML est en ISO-8859-1 comme le declare son en-tete ; un caractere hors de ce jeu s'ecrit en entite numerique (RIG v2 l'ecrit dans
    /// la page de code du poste, ou il n'est plus de l'ISO-8859-1).
    /// </summary>
    internal static async Task<string?> ListeDossiersAsync(GesteEnCours geste, int idDemandeLot, string numeroLot, string nature, int relance,
        IReadOnlyList<LigneListe> lignes, CancellationToken ct, string processus = "RSURV")
    {
        if (lignes.Count == 0 || await Scalaire(geste, "SELECT OBJECT_ID(N'v2.NATURE_DILIGENCE_PARAM')", ct) is DBNull or null
            || await Scalaire(geste, "SELECT OBJECT_ID(N'v2.PARAMETRE_EDITION')", ct) is DBNull or null) return null;
        var criteres = new Dictionary<string, string>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync("""
            SELECT NADIP_CODE_PARAM, NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM
            WHERE NADIP_NATURE_DILIGENCE = @nature AND NADIP_CODE_PROCESSUS = @processus AND NADIP_NUM_ORDRE IS NULL
            """, ct, new SqlParameter("@nature", nature), new SqlParameter("@processus", processus)))
            while (await r.ReadAsync(ct)) criteres[FormeLigne.Texte(r, "NADIP_CODE_PARAM")] = FormeLigne.Texte(r, "NADIP_VALEUR_PARAM").Trim();
        string Critere(string code) => criteres.TryGetValue(code, out var v) ? v : "";
        if (Critere("EditionListAspose") != "1" || Critere("CodeParamEditionListAspose").Length == 0) return null;

        var colonnes = await ColonnesAsync(geste, "v2.PARAMETRE_EDITION", ct);
        string Colonne(string nom) => colonnes.Contains(nom) ? nom : $"NULL AS {nom}";
        Dictionary<string, object?>? parametre = null;
        await using (var r = await geste.LireAsync($"""
            SELECT {Colonne("PRMED_LIBELLE_DOCUMENT")}, {Colonne("PRMED_CODE_MAQUETTE")},
                   {Colonne("PRMED_LOT")}, {Colonne("PRMED_AFFICHER_AVANT_IMPRESSION")}, {Colonne("PRMED_AGRAFAGE")}, {Colonne("PRMED_GROUPAGE_AUTOMATIQUE")},
                   {Colonne("PRMED_IMPRIMANTE")}, {Colonne("PRMED_NOMBRE_EXEMPLAIRES")}, {Colonne("PRMED_READ_ONLY")}, {Colonne("PRMED_RECTO_VERSO")},
                   {Colonne("PRMED_TYPE_PAPIER")}, {Colonne("PRMED_CODE_PROCESSUS")}, {Colonne("PRMED_NATURE_EDITION")}, {Colonne("PRMED_CODE_ENTITE_SOURCE")}
            FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = @code
            """, ct, new SqlParameter("@code", Critere("CodeParamEditionListAspose"))))
            if (await r.ReadAsync(ct))
            {
                parametre = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (var i = 0; i < r.FieldCount; i++) parametre[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            }
        if (parametre is null) return null;
        object? P(string nom) => parametre.GetValueOrDefault(nom);
        var libelle = P("PRMED_LIBELLE_DOCUMENT") as string ?? "";

        // Les champs simples (PROC_RSURV.cs:474-483) et le titre, critères compris (CriteresRechercheSurveillance.ToString, :455-505).
        var entete = await GreffeNomAsync(geste, ct) ?? "";
        var pied = await PiedListeAsync(geste, ct);
        var titre = $"Surveillance des {nature}\r\nRelance {relance} en date du {FormeLigne.Date(geste.Maintenant)}\r\n"
                  + $"Nombre de dossiers : {lignes.Count}\r\nNuméro de la demande mère : {numeroLot}\r\nCritères : {CriteresTexte(criteres)}";
        // Les attributs dans l'ordre des proprietes de DossierRcsAspose (NumGestion, Denomination, DateImmat, ..., DateCloture, DateLimite) :
        // une ligne sans exercice porte sa date d'immatriculation (vide si elle n'en a pas), une ligne d'exercice sa cloture et sa limite.
        var lignesXml = new List<IReadOnlyList<(string Nom, string Valeur)>>();
        foreach (var l in lignes)
        {
            var attributs = new List<(string Nom, string Valeur)> { ("NumGestion", l.NumGestion), ("Denomination", l.Denomination) };
            if (l.Cloture is { } cloture)
            {
                attributs.Add(("DateCloture", FormeLigne.Date(cloture)));
                if (l.Limite is { } limite) attributs.Add(("DateLimite", FormeLigne.Date(limite)));
            }
            else attributs.Add(("DateImmat", FormeLigne.Date(l.Immatriculation)));
            lignesXml.Add(attributs);
        }
        var xml = EditionsV2.XmlListeAspose([("EntetePage", entete), ("PiedPage", pied), ("Titre", titre)], lignesXml);

        // Le flux dans la GED (GedRig.CreateGedRig, ZipFile), comme RIG v2 : EditionsV2.FluxAsync.
        var numeroFlux = await EditionsV2.FluxAsync(geste, xml, ct);

        var valeurs = ValeursEdition(geste, idDemandeLot);
        valeurs["DMNED_TYPE_GENERATION"] = "FUSION_ASPOSE";
        valeurs["DMNED_PHASE_TRAITEMENT"] = "I";
        valeurs["DMNED_LIBELLE_DOCUMENT"] = libelle;
        valeurs["DMNED_LIBELLE_SOURCE"] = $"{nature}. {lignes.Count} occurence(s)";
        valeurs["DMNED_NUM_DOCUMENT_FLUX"] = numeroFlux;
        valeurs["DMNED_IMPRESSION"] = false;
        valeurs["DMNED_ENVOI_PAR_MAIL"] = false;
        valeurs["DMNED_CODE_MAQUETTE"] = P("PRMED_CODE_MAQUETTE");
        valeurs["DMNED_CODE_PROCESSUS"] = P("PRMED_CODE_PROCESSUS");
        valeurs["DMNED_NATURE_EDITION"] = P("PRMED_NATURE_EDITION");
        valeurs["DMNED_CODE_ENTITE_SOURCE"] = P("PRMED_CODE_ENTITE_SOURCE");
        valeurs["DMNED_LOT"] = (P("PRMED_LOT") as string)?.Replace("USER", geste.Agent.CompteWindows.ToUpperInvariant(), StringComparison.Ordinal);
        valeurs["DMNED_IMPRIMANTE"] = P("PRMED_IMPRIMANTE");
        if (P("PRMED_AFFICHER_AVANT_IMPRESSION") is bool afficher) valeurs["DMNED_AFF_AVANT_IMPRESSION"] = afficher;
        if (P("PRMED_AGRAFAGE") is bool agrafage) valeurs["DMNED_AGRAFAGE"] = agrafage;
        if (P("PRMED_GROUPAGE_AUTOMATIQUE") is bool groupage) valeurs["DMNED_GROUPAGE_AUTOMATIQUE"] = groupage;
        if (P("PRMED_READ_ONLY") is bool lecture) valeurs["DMNED_READ_ONLY"] = lecture;
        if (P("PRMED_RECTO_VERSO") is bool recto) valeurs["DMNED_RECTO_VERSO"] = recto;
        if (P("PRMED_NOMBRE_EXEMPLAIRES") is { } exemplaires) valeurs["DMNED_NOMBRE_EXEMPLAIRE"] = Convert.ToInt32(exemplaires, CultureInfo.InvariantCulture);
        if (P("PRMED_TYPE_PAPIER") is string papier && papier.Trim().Length > 0) valeurs["DMNED_TYPE_PAPIER"] = papier;
        var presentes = await ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
            valeurs.Where(v => presentes.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        // Une ligne d'exercice se compte en exercices (SDCA), une ligne de dossier sans exercice en dossiers (SDBE).
        var unite = lignes.All(x => x.Cloture is null) ? "dossier" : "exercice";
        return $"« {libelle} » ({lignes.Count} {unite}{(lignes.Count > 1 ? "s" : "")})";
    }

    // fix-ok: lot 18 (plan-0b5d53ce, 04/12/2026) -- cause mesurée : le pied de page et le XML de la liste SDBE étaient seuls ici ; la liste SRBE
    // (EcrivainRappelsRbe.cs:36) a besoin des mêmes ; le constructeur XML est passé à EditionsV2.XmlListeAspose, le pied à PiedListeAsync.
    /// <summary>Une colonne de l'unique ligne de PARAM_EDITIONS, les parametres d'edition du greffe (RIG v2 : ParametresEdition, RigGreffe.cs:1650-1669) ;
    /// vide sans la table.</summary>
    internal static async Task<string> ParamEditionAsync(GesteEnCours geste, string colonne, CancellationToken ct)
    {
        return await Scalaire(geste, "SELECT CASE WHEN OBJECT_ID(N'v2.PARAM_EDITIONS') IS NULL THEN NULL ELSE 1 END", ct) is DBNull or null ? ""
             : await Scalaire(geste, $"SELECT TOP (1) {colonne} FROM v2.PARAM_EDITIONS", ct) as string ?? "";
    }

    /// <summary>Le pied de page d'une liste : l'adresse minimale des editions (PRMED_ADRESSE_MIN), « | » et « &lt;BR&gt; » devenus « - »
    /// (PROC_RSURV.cs:474-483 ; PROC_SRBE_RAPPEL.cs:227).</summary>
    internal static async Task<string> PiedListeAsync(GesteEnCours geste, CancellationToken ct) =>
        (await ParamEditionAsync(geste, "PRMED_ADRESSE_MIN", ct)).Replace("|", " - ").Replace("<BR>", " - ");

    /// <summary>RigGreffe.ParametresEdition.TypeEtNomGreffeMaj (RigTools\TOOLS\RigGreffe.cs:1576-1586) : le type du greffe en majuscules
    /// (TYPE_GREFFE.R_TYPEGREFFE_NOM_GREFFE_MAJ du CODE_GREFFE du greffe), une espace, PARAM_EDITIONS.PRMED_DE_NOM_MAJ (« | » devenus
    /// « &lt;BR&gt; », :1543) ; vide sans type trouve. Le code du greffe : INFO_GREFFE.CODE_GREFFE, comme l'etat du bordereau LR de RIG v2
    /// (MetierProcBordlr.cs). Null : une de ces tables manque a la base. Venue d'EcrivainPublicationsBodacc, supprime de main (4beff5fb) :
    /// l'en-tete de la liste des dossiers relances en est le seul lecteur.</summary>
    private static async Task<string?> GreffeNomAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using (var t = await geste.LireAsync("""
            SELECT CONVERT(bit, CASE WHEN OBJECT_ID(N'v2.INFO_GREFFE') IS NULL OR OBJECT_ID(N'v2.CODE_GREFFE') IS NULL
                                       OR OBJECT_ID(N'v2.TYPE_GREFFE') IS NULL OR OBJECT_ID(N'v2.PARAM_EDITIONS') IS NULL THEN 0 ELSE 1 END)
            """, ct))
            if (!await t.ReadAsync(ct) || !t.GetBoolean(0)) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) CASE WHEN tg.R_TYPEGREFFE_VALEUR IS NULL THEN ''
                                ELSE ISNULL(tg.R_TYPEGREFFE_NOM_GREFFE_MAJ, '') + ' '
                                   + ISNULL((SELECT TOP (1) REPLACE(pe.PRMED_DE_NOM_MAJ, '|', '<BR>') FROM v2.PARAM_EDITIONS AS pe), '') END
            FROM v2.INFO_GREFFE AS ig
            LEFT JOIN v2.CODE_GREFFE AS cg ON cg.R_CODEGREFFE_VALEUR = ig.CODE_GREFFE
            LEFT JOIN v2.TYPE_GREFFE AS tg ON tg.R_TYPEGREFFE_VALEUR = cg.R_CODEGREFFE_TYPE_GREFFE
            """, ct);
        return await r.ReadAsync(ct) ? (r.IsDBNull(0) ? "" : r.GetString(0)) : "";
    }

    /// <summary>CriteresRechercheSurveillance.ToString (CriteresRechercheSurveillance.cs:453-505) pour les criteres par defaut de la nature
    /// (GetCriteresRechercheSurveillanceByNatDil, :513-628) : types de dossier (TypeDossier « B,D » -> « B1/D1 »), delai supplementaire, et
    /// en mode « jusqu'a ce jour » (JusquaCeJourOuPeriode « 1 ») les N derniers exercices ; l'ecran de la V3 n'a pas d'autre critere.</summary>
    internal static string CriteresTexte(IReadOnlyDictionary<string, string> criteres)
    {
        string Critere(string code) => criteres.TryGetValue(code, out var v) ? v : "";
        var types = Critere("TypeDossier").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var libelles = new[] { ("A", "A1"), ("B", "B1"), ("C", "C1"), ("D", "D1"), ("AC", "AC") }.Where(t => types.Contains(t.Item1)).Select(t => t.Item2);
        var texte = $"Sociétés {string.Join("/", libelles)}.";
        texte += $" Délai supplémentaire accordé : {(int.TryParse(Critere("DelaiSupplementaire"), CultureInfo.InvariantCulture, out var delai) ? delai : 0)} jrs.";
        if (Critere("JusquaCeJourOuPeriode") == "1")
            texte += $"\r\nRelances des {Critere("NbDernierExercARelancer")} dernières années d'exercies "
                   + (Critere("RelancerExercPrecExercDejaDepose") == "1" ? " + relance des exercices précédants un exercice déposé." : "");
        return texte;
    }

    /// <summary>Les colonnes de <paramref name="table"/> dans la base du greffe.</summary>
    internal static async Task<HashSet<string>> ColonnesAsync(GesteEnCours geste, string table, CancellationToken ct)
    {
        var colonnes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var r = await geste.LireAsync("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@table)", ct,
                                                  new SqlParameter("@table", table));
        while (await r.ReadAsync(ct)) colonnes.Add(r.GetString(0));
        return colonnes;
    }

    /// <summary>La premiere valeur d'un SELECT dans la transaction du geste ; null sans ligne.</summary>
    internal static async Task<object?> Scalaire(GesteEnCours geste, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        await using var r = await geste.LireAsync(sql, ct, p);
        return await r.ReadAsync(ct) ? r.GetValue(0) : null;
    }

    /// <summary>Les types de generation de RIG v2 (DemandeEdition.eTypeGeneration, DemandeEdition.cs:160-206), par valeur.</summary>
    private static readonly string[] TypesGeneration =
        ["0", "EMISSION_SIMPLE", "FUSION_CRYSTAL", "FUSION_CRYSTAL_NET", "FUSION_RIG", "5", "KBIS", "REPORT_SQL", "RIG_LOT_UN", "FACTURE",
         "FUSION_ASPOSE", "REDA_CREATE", "REDA_EDITION", "REDA_DEPEND", "REDA_LETTRE", "BORDEREAU"];

    /// <summary>Le type de generation que la V2 ecrit : celui du parametre d'edition (sa colonne, ou l'attribut TYPE_GENERATION de
    /// sa liste XML), lu comme Enum.TryParse sans casse ni nombre hors enum (GetTypeGenerationFromString, DemandeEdition.cs:207-211),
    /// « 0 » s'il ne se lit pas ; INFOGREFFE est un alias de FUSION_RIG (l. 172).</summary>
    internal static string TypeGeneration(string colonne, string liste)
    {
        var brut = colonne.Length > 0 ? colonne
                 : System.Text.RegularExpressions.Regex.Match(liste, "TYPE_GENERATION=\"([^\"]*)\"") is { Success: true } m ? m.Groups[1].Value : "";
        brut = brut.Trim();
        if (brut.Equals("INFOGREFFE", StringComparison.OrdinalIgnoreCase)) return "FUSION_RIG";
        if (int.TryParse(brut, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            return n >= 0 && n < TypesGeneration.Length ? TypesGeneration[n] : n.ToString(CultureInfo.InvariantCulture);
        return TypesGeneration.FirstOrDefault(t => t.Equals(brut, StringComparison.OrdinalIgnoreCase) && !char.IsAsciiDigit(t[0])) ?? "0";
    }
}
