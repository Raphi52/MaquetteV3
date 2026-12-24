using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Serveur.Socle.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// CREER COMME RIG v2 : ce que les saisies de creation du verbe « Ouvrir » partagent (plan « RIG v3 100 % fonctionnel », lot 5,
/// 26/11/2026) -- les valeurs par defaut de RIG_DEV, la lecture d'un champ saisi, une instance numerotee avec ses deux parties,
/// la demande V2 qui la porte. Chaque ecrivain (Ecrivain*.cs) cite ce qu'il en prend.
///
/// LES VALEURS PAR DEFAUT : RIG_DEV porte des DEFAULT sur ses tables (sys.default_constraints de SQL-DEV\DEV, lu le
/// 26/11/2026) que la base V3 du greffe ne recopie pas (aucune contrainte DEFAULT sur v2.* dans la copie de dev, meme jour) :
/// une ligne neuve les recoit ici, pour les colonnes que la table porte (les tables des jeux des bancs n'en ont qu'une partie).
/// </summary>
internal static class CreationV2
{
    /// <summary>Les DEFAULT de RIG_DEV, par table (SQL-DEV\DEV, sys.default_constraints, 26/11/2026).</summary>
    internal static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> DefautsRigDev =
        new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.OrdinalIgnoreCase)
        {
            ["v2.INSTANCE"] = new Dictionary<string, object>
            {
                ["INSTN_AVIS_MP"] = false, ["INSTN_DEMAT_TIMBRE_AJ"] = false, ["INSTN_ETAT_TRANSMISSION"] = "F",
                ["INSTN_EXONERATION_TIMBRE_AJ"] = false, ["INSTN_IP_EUROPEENNE"] = false, ["INSTN_NAT_AFF_PART"] = "0A",
                ["INSTN_PRESENCE_MP"] = false, ["INSTN_REPRISE_TGI"] = false, ["INSTN_TIMBRE_AJ"] = false,
                ["INSTN_TOP_EXPERIAN"] = false, ["INSTN_TYPE_INSTANCE"] = "CX",
            },
            ["v2.PARTIE"] = new Dictionary<string, object>
            {
                ["PRT_AIDE_JURIDIC_PARTIELLE"] = false, ["PRT_AIDE_JURIDIC_TOTALE"] = false, ["PRT_COPIE_DECISION"] = true,
                ["PRT_EDITION_JUGEMENT"] = "D", ["PRT_IDEM_PRESENTATION"] = false, ["PRT_MANDATAIRE_EDITION_JUGEMENT"] = "D",
                ["PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT"] = "X",
            },
            ["v2.DEMANDE"] = new Dictionary<string, object>
            {
                ["DMND_ARRIVEE_SAISIE"] = false, ["DMND_EDITION"] = false, ["DMND_EN_COURS"] = false, ["DMND_FACTURE"] = false,
                ["DMND_FOCUS"] = false, ["DMND_INHIBEE"] = false,
            },
            ["v2.PROCEDURE_COLLECTIVE"] = new Dictionary<string, object>
            {
                ["PRCLL_ETAT_TRANSMISSION"] = "M", ["PRCLL_EXTERIEUR"] = false, ["PRCLL_FORFAIT_FACTURE"] = false,
                ["PRCLL_INSCRIT_REGISTRE_METIER"] = false, ["PRCLL_NE_PAS_TRANSFERER"] = false, ["PRCLL_NON_DIFFUSABLE"] = false,
                ["PRCLL_PC_PRINCIPALE"] = false, ["PRCLL_PROCEDURE_INSOLVABILITE"] = false, ["PRCLL_REPRISE_TGI"] = false,
                ["PRCLL_TAE"] = false, ["PRCLL_TC_SPECIALISE"] = false, ["PRCLL_TOP_CENTRA_INFOG"] = false, ["PRCLL_TOP_EXPERIAN"] = false,
            },
            ["v2.PREVENTION"] = new Dictionary<string, object>
            {
                ["PREVE_PRV_PRINCIPALE"] = false, ["PREVE_TAE"] = false, ["PREVE_TOP_EXPERIAN"] = false,
            },
            ["v2.EVENEMENT_PROCEDURE"] = new Dictionary<string, object>
            {
                ["EVNPR_AVEC_PIECE_NUMERISE"] = false, ["EVNPR_DELAI_EXPIRE"] = false, ["EVNPR_SURVENU"] = false,
            },
            ["v2.DEPOT_PC"] = new Dictionary<string, object> { ["DPTPC_TOP_EXPERIAN"] = false },
            // Lot 54 du plan-0b5d53ce (12/12/2026) : le tiers payeur d'Expresso (frmPayeurFiche.frm:360-362) laisse PYEUR_IS_ACTIF a son DEFAULT
            // (RigDatabase\dbo\Tables\PAYEUR.sql:14, DEFAULT ((1)) ; :10, PYEUR_IS_PRINCIPAL DEFAULT ((0))) ; la copie V3 de la base de dev refusait
            // l'ajout d'un tiers payeur (erreur 515 sur PYEUR_IS_ACTIF, capture e08 et journal du serveur, meme jour).
            ["v2.PAYEUR"] = new Dictionary<string, object> { ["PYEUR_IS_ACTIF"] = true, ["PYEUR_IS_PRINCIPAL"] = false },
            // Lot 24 du plan-0b5d53ce (10/12/2026, lus dans la copie rigv3_rep_RIGDEV_20261204_110028) : la créance transitoire d'Expresso
            // (PlugsEtcrea.insertionGenerique) et la décision de l'ordonnance au Trésor (frmOrdonnanceTresor CreeOrdoPartieDecision) les laissent à
            // leur DEFAULT ; la copie V3 de la base de dev refusait leur insertion (erreur 515 sur CRTRA_INTEG_APRES, mesurée le même jour).
            ["v2.CREANCE_TRANSITOIRE"] = new Dictionary<string, object> { ["CRTRA_INTEG_APRES"] = false },
            ["v2.DECISION_JUDICIAIRE"] = new Dictionary<string, object>
            {
                ["DCJDC_AVEC_PIECE_NUMERISE"] = false, ["DCJDC_COPIE_EXECUTOIRE_DEMANDEUR"] = false, ["DCJDC_DEBAT_PUBLIC"] = false,
                ["DCJDC_DECISION_PUBLIQUE"] = false, ["DCJDC_ETAT_DIFFUSION"] = "0", ["DCJDC_ETAT_REDACTION"] = "0", ["DCJDC_ETAT_STABILITE"] = "0",
                ["DCJDC_EXECUTION_PROVISOIRE"] = "0", ["DCJDC_POST_DECISION"] = false, ["DCJDC_REDIGEE_GREFFE"] = true,
            },
            // Lot 3 du plan-2e5c5f29 (21/12/2026, sys.default_constraints de RIG_DEV) : CHFDM_MONNAIE DEFAULT ('EUR'). Le chef de demande d'une
            // ordonnance du juge-commissaire (CHEF_DEMANDE 243730 de la MJUD D2606900627, code 30J0) porte EUR ; la V3 l'ecrivait NULL.
            ["v2.CHEF_DEMANDE"] = new Dictionary<string, object> { ["CHFDM_MONNAIE"] = "EUR" },
            ["rcs.Depot"] = new Dictionary<string, object>
            {
                ["EstConfidentiel"] = false, ["EstDispenseAnnexe"] = false, ["EstEnvoyeInpi"] = false,
                ["EstGratuit"] = false,
                ["EstPresentationSimplifiee"] = false, ["EstResultatConfidentiel"] = false, ["EstSaisieSimplifiee"] = false,
                ["EstSansBodacc"] = false,
            },
            ["rcs.ActeDepose"] = new Dictionary<string, object>
            {
                ["EstNumeriseTransfere"] = false, ["EstCommandable"] = false, ["EtatInpi"] = "1", ["EstSansDocument"] = false,
            },
            // Lot 9 (27/11/2026, « Valider » de Suivi dematerialisation) : les colonnes NOT NULL a DEFAULT de ces deux tables (lues
            // dans sys.default_constraints de RIG_DEV ce jour), que la base V3 garde sans leur defaut (PROC_REGJUD.sql:47-50).
            ["v2.DEMANDE_EDITION"] = new Dictionary<string, object>
            {
                ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)1, ["DMNED_IMPRESSION"] = true, ["DMNED_PAPIER_TRAME"] = false, ["DMNED_AGRAFAGE"] = false,
                ["DMNED_RECTO_VERSO"] = false, ["DMNED_AFF_AVANT_IMPRESSION"] = false, ["DMNED_GROUPAGE_AUTOMATIQUE"] = true,
                ["DMNED_RESUME"] = false, ["DMNED_READ_ONLY"] = false, ["DMNED_ENVOI_PAR_MAIL"] = false, ["DMNED_HAS_NUMLRAR"] = false,
                ["DMNED_IS_NON_SUPPRESSIBLE"] = false, ["DMNED_HAS_NUMLR"] = false, ["DMNED_MASQUER_COFFRE_FORT"] = false,
            },
            ["v2.GED_RIG"] = new Dictionary<string, object> { ["GDRG_VIDIGED_X"] = 0 },
        };

    /// <summary>
    /// Ajoute une ligne a <paramref name="table"/> : <paramref name="valeurs"/>, completees des DEFAULT de RIG_DEV pour les
    /// colonnes que la table porte et que l'ecrivain ne donne pas. Rend l'identifiant (GesteEnCours.InsererAsync).
    /// </summary>
    internal static async Task<int> InsererAsync(GesteEnCours geste, string table, string colonneId, IReadOnlyDictionary<string, object?> valeurs,
                                                 CancellationToken ct)
    {
        var completes = new Dictionary<string, object?>(valeurs, StringComparer.OrdinalIgnoreCase);
        if (DefautsRigDev.TryGetValue(table, out var defauts))
        {
            var presentes = await geste.ColonnesAsync(table, ct);
            foreach (var (colonne, valeur) in defauts)
                if (presentes.Contains(colonne) && !completes.ContainsKey(colonne)) completes[colonne] = valeur;
            // Une demande nee validee est datee (declencheur T_DEMANDE_VALIDATION_INS de RIG v2, DEMANDE.sql:219-234), que la base V3 n'a pas.
            if (table == "v2.DEMANDE" && presentes.Contains("DMND_DATE_VALIDATION") && completes.GetValueOrDefault("DMND_ETAT_DEMANDE") is "V"
                && completes.GetValueOrDefault("DMND_DATE_VALIDATION") is null or DBNull)
                completes["DMND_DATE_VALIDATION"] = geste.Maintenant;
        }
        return await geste.InsererAsync(table, colonneId, completes, ct);
    }

    /// <summary>
    /// LA DATE D'UNE DEMANDE QUI VIENT DE PASSER A « V » : validation et modification, si elle n'en a pas encore (declencheur T_DEMANDE_VALIDATION de RIG v2,
    /// DEMANDE.sql:189-215, que la base V3 n'a pas). A appeler apres tout changement d'etat : une demande dans un autre etat n'est pas touchee, une demande deja
    /// datee garde sa date. Une demande creee validee est datee par <see cref="InsererAsync"/>. Le banc EcransGeneresCheck (ValidationDatee.cs) refuse les oublis.
    /// Lot 37 du plan-9ec7f16d (24/12/2026) : 0 demande validee sans date sur 13 867 INTCREA dans RIG_DEV.
    /// </summary>
    internal static async Task DaterValidationAsync(GesteEnCours geste, int idDemande, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE", ct);
        if (!colonnes.Contains("DMND_DATE_VALIDATION")) return;
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE SET DMND_DATE_VALIDATION = @m{(colonnes.Contains("DMND_DATE_MODIFICATION") ? ", DMND_DATE_MODIFICATION = @m" : "")}
            WHERE DMND_ID_DMND = @d AND DMND_ETAT_DEMANDE = 'V' AND DMND_DATE_VALIDATION IS NULL
            """, ct, new SqlParameter("@m", geste.Maintenant), new SqlParameter("@d", idDemande));
    }

    /// <summary>La valeur saisie (blancs retires) du champ <paramref name="libelle"/> de <paramref name="section"/> ; vide si absente.</summary>
    internal static string Saisi(GesteEnCours geste, string section, string libelle) => geste.Valeur(section, libelle)?.Trim() ?? "";

    /// <summary>Une date saisie (« 2026-03-31 », le format des champs date de l'ecran) ; null si vide ou illisible.</summary>
    internal static DateTime? Date(string valeur)
        => DateTime.TryParseExact(valeur, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>« « X » est obligatoire. » : le refus du moteur de RIG v2 pour un champ MetierObligatoire vide (celui des ecrans
    /// generes depuis le lot 2, EcrivainInstanceJudiciaire.cs).</summary>
    internal static string Obligatoire(string libelle) => $"« {libelle} » est obligatoire.";

    /// <summary>Un numero de la serie <paramref name="type"/> pour l'annee <paramref name="annee"/> ; null et <paramref name="refus"/>
    /// si la base ne le donne pas (type inconnu, serie pleine : le message de num.Attribuer).</summary>
    internal static async Task<(string? Numero, string? Refus)> NumeroAsync(GesteEnCours geste, string type, int annee, CancellationToken ct)
    {
        var n = await geste.AttribuerNumeroAsync(new DemandeNumero(type, annee), ct);
        return n.Code == CodesNumerotation.Ok && !string.IsNullOrEmpty(n.Numero)
            ? (n.Numero, null)
            : (null, $"Numérotation {type} {annee} : {n.Message ?? "aucun numéro donné"} (code {n.Code}).");
    }

    // ------------------------------------------------------------ L'INSTANCE ET SES PARTIES

    /// <summary>Une partie saisie : civilite, designation, SIREN (OPE_PARTIE.Designer.cs : Civilité et Désignation obligatoires).</summary>
    internal sealed record PartieSaisie(string Civilite, string Designation, string Siren);

    /// <summary>Ce qu'une saisie d'instance donne : les champs obligatoires de l'etape « Instance » de RIG v2
    /// (Rig_Etape_Instance\INSTANCE\Saisie\ETP_INSTANCE\OPE_INSTANCE.Designer.cs, MetierObligatoire : Code affaire, Nature affaire,
    /// Nature particulière de affaire, Acte de saisine, Saisine tribunal, Date de l'acte).</summary>
    internal sealed record InstanceSaisie(string CodeAffaire, string NatureAffaire, string NatureParticuliere, string ActeSaisine,
                                          DateTime? DateActe, DateTime Saisine, DateTime Enrolement, string? Note);

    /// <summary>L'instance creee : son id, ses numeros, son nom courant.</summary>
    internal sealed record InstanceCreee(int Id, string NumRole, string? NumRepGeneral, string NomCourant, string TypeInstance);

    /// <summary>Le code affaire de RIG v2 (v2.CODE_AFFAIRE) : le type de numero de role, le type d'instance, le repertoire.</summary>
    internal sealed record CodeAffaire(string Valeur, string TypeNumRole, string TypeInstance, bool NumRepertoire, string? NatAffPart, string? IsoActe);

    /// <summary>Le code affaire <paramref name="code"/>, et l'ISO de l'acte <paramref name="acte"/> (01 = assignation) ; null s'il n'existe pas.</summary>
    internal static async Task<CodeAffaire?> CodeAffaireAsync(GesteEnCours geste, string code, string acte, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT ca.R_CODEAFFAIR_VALEUR, ca.R_CODEAFFAIR_TYPE_NUM_ROLE, ca.R_CODEAFFAIR_TYPE_INSTANCE,
                   CONVERT(bit, ISNULL(ca.R_CODEAFFAIR_NUM_REPERTOIRE, 0)) AS Repertoire, ca.R_CODEAFFAIR_NAT_AFF_PART,
                   (SELECT TOP (1) ap.R_CODEACTEPR_ISO FROM v2.CODE_ACTE_PROCE AS ap WHERE ap.R_CODEACTEPR_VALEUR = @acte) AS Iso
            FROM v2.CODE_AFFAIRE AS ca WHERE ca.R_CODEAFFAIR_VALEUR = @code
            """, ct, new SqlParameter("@code", code), new SqlParameter("@acte", acte));
        if (!await r.ReadAsync(ct)) return null;
        return new CodeAffaire(FormeLigne.Texte(r, "R_CODEAFFAIR_VALEUR"), FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_NUM_ROLE"),
            FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_INSTANCE"), r["Repertoire"] is true,
            r["R_CODEAFFAIR_NAT_AFF_PART"] is string n ? n.Trim() : null, r["Iso"] is string i ? i.Trim() : null);
    }

    /// <summary>
    /// Le nom courant d'une instance neuve : « demandeur # défendeur », tronque a 250 caracteres (Instance.GetNomCourantInstance et
    /// _GetNomInstance, Instance.cs:864-905 ; cSeparateurNonCourant = " # ", :796 ; INSTN_NOM_COURANT varchar(250) dans RIG_DEV).
    /// </summary>
    internal static string NomCourant(string? demandeur, string? defendeur)
    {
        const int Longueur = 250;
        if (string.IsNullOrEmpty(demandeur) && string.IsNullOrEmpty(defendeur)) return "<Aucune partie saisie - Nom inconnu>";
        var dem = string.IsNullOrEmpty(demandeur) ? "<Inconnu>" : demandeur;
        var def = defendeur ?? "";
        var sep = def.Length > 0 ? " # " : "";
        if (dem.Length + sep.Length + def.Length <= Longueur) return dem + sep + def;
        var dispo = Longueur - sep.Length;
        if (dem.Length > dispo / 2 && def.Length > dispo / 2) { dem = dem[..(dispo / 2)]; def = def[..(dispo - dem.Length)]; }
        else if (dem.Length > def.Length) dem = dem[..(dispo - def.Length)];
        else def = def[..(dispo - dem.Length)];
        return dem + sep + def;
    }

    /// <summary>
    /// LE NOM D'UNE PARTIE PERSONNE MORALE, comme Outils.RecupNomAvecFormeJuridique (Source\Outils\DLL\RigMetier\JUDICIAIRE\Fonctions
    /// diverses\Outils.cs:35-136), que Partie.GenererNomPartie (Partie.cs:1196-1222) applique a la designation d'un dossier PM : la forme
    /// juridique lue dans FORME_JURIDIQUE_UTI (genre, AComptaC = « GIE », abrege d'edition) ; un GIE prend toujours son article
    /// et sa forme ; sinon le reglage PRT_LA_SOCIETE du greffe (PARAMETRAGE, repris dans soc.Reglage) : « 1 » -> « la société X »
    /// (128 caracteres) ; « 3 » -> « X forme » si la forme n'est pas deja dans X ; autre -> « la forme X » (« le » au masculin, l'article
    /// seul si X commence deja par la forme), « la Société X » sans forme. <paramref name="majuscule"/> : l'article en majuscule
    /// (premiereLettrePMenMajuscule). Ajoute au socle par le lot 5 du plan-0b5d53ce (03/12/2026) pour le defendeur des injonctions
    /// (PROC_ISURV.cs:300, GenererNomPartie(dossier, greffe, false)).
    /// <paramref name="reglage"/> : le reglage de la societe lu (PRT_LA_SOCIETE pour une partie ; PCPRV_LA_SOCIETE pour le nom d'une
    /// PC et d'une prevention, ProcedureCollective.cs:3621, Prevention.cs:821, lot 25 du plan-0b5d53ce).
    /// </summary>
    internal static async Task<string> NomAvecFormeJuridiqueAsync(GesteEnCours geste, string designation, string? formeJuridique, bool majuscule,
        CancellationToken ct, string reglage = "PRT_LA_SOCIETE")
    {
        var genreMasculin = false;
        var estGie = false;
        var forme = formeJuridique ?? "";
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "ref.FormeJuridique", ct);
        if (forme.Length > 0 && colonnes.Contains("LibelleAbrege") && colonnes.Contains("EstMasculin") && colonnes.Contains("AComptaC"))
        {
            await using var r = await geste.LireAsync("""
                SELECT EstMasculin, AComptaC, LibelleAbrege FROM ref.FormeJuridique WHERE Code = @f
                """, ct, new SqlParameter("@f", forme));
            if (await r.ReadAsync(ct))
            {
                genreMasculin = r["EstMasculin"] is true;
                estGie = r["AComptaC"] is true;
                forme = FormeLigne.Texte(r, "LibelleAbrege");
            }
        }
        string? laSociete;
        await using (var r = await geste.LireAsync("SELECT Valeur FROM soc.Reglage WHERE Code = @code", ct, new SqlParameter("@code", reglage)))
            laSociete = await r.ReadAsync(ct) ? FormeLigne.Texte(r, "Valeur").Trim() : null;

        string Article() => majuscule ? (genreMasculin ? "Le " : "La ") : (genreMasculin ? "le " : "la ");
        var maj = designation.ToUpper(CultureInfo.GetCultureInfo("fr-FR"));
        var formeMaj = forme.ToUpper(CultureInfo.GetCultureInfo("fr-FR"));
        if (estGie)
            return designation.Length >= forme.Length && maj.Contains(formeMaj + " ", StringComparison.Ordinal)
                ? Article() + designation : Article() + forme + " " + designation;
        if (laSociete == "1")
        {
            if (maj.StartsWith("SOCIÉTÉ ", StringComparison.Ordinal)) return (majuscule ? "La " : "la ") + designation;
            var texte = (majuscule ? "La société " : "la société ") + designation;
            return texte.Length > 128 ? texte[..128] : texte;
        }
        if (laSociete == "3")
            return forme.Length > 0 && !(" " + maj + " ").Contains(" " + formeMaj + " ", StringComparison.Ordinal) ? designation + " " + forme : designation;
        if (forme.Length > 0)
            return designation.Length >= forme.Length && maj.StartsWith(formeMaj + " ", StringComparison.Ordinal)
                ? Article() + designation : Article() + forme + " " + designation;
        return (majuscule ? "La Société " : "la Société ") + designation;
    }

    /// <summary>
    /// Les controles de dates de l'etape « Instance » (VerifierDates, OPE_INSTANCE.cs:1325-1350), aux messages de RIG v2. Pour une
    /// assignation (ISO 01), la date de l'acte est celle des defendeurs (OPE_INSTANCE.cs:1326-1329) : non controlee ici, la
    /// saisie n'en porte pas.
    /// </summary>
    internal static string? VerifierDates(InstanceSaisie i)
    {
        var erreurs = new List<string>();
        if (i.DateActe > i.Enrolement) erreurs.Add("La date de l'acte doit être inférieure ou égale à la date d'enrôlement");
        if (i.Saisine > i.Enrolement) erreurs.Add("La date de saisine du Tribunal doit être inférieure ou égale à la date d'enrôlement");
        if (i.DateActe > i.Saisine) erreurs.Add("La date de l'acte doit être inférieure ou égale à la date de saisine du Tribunal");
        return erreurs.Count == 0 ? null : string.Join(". ", erreurs) + ".";
    }

    /// <summary>
    /// Ecrit une instance neuve et ses deux parties, comme OPE_INSTANCE.CallPrepSauve (Rig_Etape_Instance\INSTANCE\Saisie\
    /// ETP_INSTANCE\OPE_INSTANCE.cs:1460-1495) et Instance.CreateInstance (Instance.cs:3372-3385) :
    ///   - INSTN_ID_AFFRE = l'affaire de la demande ; INSTN_ETAT_INSTANCE « 0 », INSTN_ETAT_INFO « 1 » ; INSTN_NAT_AFF_PART et
    ///     INSTN_TYPE_INSTANCE copies du code affaire quand ils manquent ; INSTN_NUMERO_SOURCE un GUID en majuscules ;
    ///   - le numero de role : la serie R_CODEAFFAIR_TYPE_NUM_ROLE du code affaire, annee de la saisine du tribunal
    ///     (Numerotation.Generer, :1477) ; le repertoire general JGAFF, meme annee, si R_CODEAFFAIR_NUM_REPERTOIRE (:1491-1494) ;
    ///   - le nom courant des parties (NomCourant) ;
    ///   - les parties : Partie.CreatePartie (Partie.cs:428-451), numero d'ordre 1, PRT_NOM = la designation, editions de jugement
    ///     « D » ; qualifiant <paramref name="qualifDemandeur"/> / <paramref name="qualifDefendeur"/> (Partie.cs:823-830).
    /// NON REPRIS (nomme par l'ecrivain) : le dossier judiciaire JRDSJ d'une instance RP sans PC (:1461-1466) -- refuse par
    /// l'appelant si le code affaire est de type RP ; la facture de la demande (:1478-1487).
    /// </summary>
    internal static async Task<(InstanceCreee? Instance, string? Refus)> CreerInstanceAsync(GesteEnCours geste, CodeAffaire code, InstanceSaisie i,
        int idAffaire, PartieSaisie demandeur, string qualifDemandeur, PartieSaisie defendeur, string qualifDefendeur, CancellationToken ct)
    {
        var annee = i.Saisine.Year;
        var (role, refusRole) = await NumeroAsync(geste, code.TypeNumRole, annee, ct);
        if (role is null) return (null, refusRole);
        string? repertoire = null;
        if (code.NumRepertoire)
        {
            var (rep, refusRep) = await NumeroAsync(geste, "JGAFF", annee, ct);
            if (rep is null) return (null, refusRep);
            repertoire = rep;
        }
        var nom = NomCourant(demandeur.Designation, defendeur.Designation);
        var id = await InsererAsync(geste, "v2.INSTANCE", "INSTN_ID_INSTN", new Dictionary<string, object?>
        {
            ["INSTN_ID_AFFRE"] = idAffaire, ["INSTN_CODE_AFFAIRE"] = code.Valeur, ["INSTN_NATURE_AFFAIRE"] = i.NatureAffaire,
            ["INSTN_NAT_AFF_PART"] = i.NatureParticuliere.Length > 0 ? i.NatureParticuliere : code.NatAffPart ?? "0A",
            ["INSTN_CODE_ACTE_PROCE"] = i.ActeSaisine, ["INSTN_DATE_ACTE"] = i.DateActe, ["INSTN_DATE_SAISINE_GREFFE"] = i.Saisine,
            ["INSTN_DATE_ENROLEMENT"] = i.Enrolement, ["INSTN_TYPE_INSTANCE"] = code.TypeInstance, ["INSTN_ETAT_INSTANCE"] = "0",
            ["INSTN_ETAT_INFO"] = "1", ["INSTN_NUM_ROLE"] = role, ["INSTN_NUM_REP_GENERAL"] = repertoire, ["INSTN_NOM_COURANT"] = nom,
            ["INSTN_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant(),
            ["INSTN_NOTE_AUDIENCE"] = string.IsNullOrWhiteSpace(i.Note) ? null : i.Note,
        }, ct);
        // Le numero source de chaque partie (Partie.cs:410, :1412) : les editions la designent par lui (PART_D, PART_AVF). Sans lui, une partie sans mandataire n'est destinataire d'aucun
        // courrier (EditionsEvenementV2, « si elle a un numero source ») ; RIG_DEV : 0 partie sans numero source depuis 2025. Lot 37 du plan-9ec7f16d.
        var avecSource = (await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct)).Contains("PRT_NUMERO_SOURCE");
        foreach (var (p, qualif) in new[] { (demandeur, qualifDemandeur), (defendeur, qualifDefendeur) })
        {
            var partie = new Dictionary<string, object?>
            {
                ["PRT_ID_INSTN"] = id, ["PRT_NUM_ORDRE"] = (short)1, ["PRT_CIVILITE"] = p.Civilite, ["PRT_DESIGNATION"] = p.Designation,
                ["PRT_NOM"] = p.Designation, ["PRT_SIREN"] = p.Siren.Length > 0 ? p.Siren.Replace(" ", "", StringComparison.Ordinal) : null,
                ["PRT_QUALIF_PARTIE"] = qualif, ["PRT_EDITION_JUGEMENT"] = "D", ["PRT_MANDATAIRE_EDITION_JUGEMENT"] = "D",
                ["PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT"] = "D",
            };
            if (avecSource) partie["PRT_NUMERO_SOURCE"] = Guid.NewGuid().ToString().ToUpperInvariant();
            await InsererAsync(geste, "v2.PARTIE", "PRT_ID_PRT", partie, ct);
        }
        return (new InstanceCreee(id, role, repertoire, nom, code.TypeInstance), null);
    }

    // ------------------------------------------------------------ UNE SAISIE D'INSTANCE (IPE, CORDJRCS)

    /// <summary>Les etapes et champs des saisies d'instance (descripteurs PROC_IPE et PROC_CORDJRCS, Ouvrir.cs), au mot pres.</summary>
    internal const string EtapeInstance = "Instance", EtapeDemandeur = "Demandeur", EtapeDefendeur = "Défendeur";

    internal const string ChampCodeAffaire = "Code affaire", ChampNature = "Nature affaire", ChampNatureParticuliere = "Nature particulière de l'affaire",
                          ChampActe = "Acte de saisine", ChampDateActe = "Date de l'acte", ChampSaisine = "Saisine tribunal",
                          ChampNote = "Note sur l'affaire", ChampCivilite = "Civilité", ChampDesignation = "Désignation", ChampSiren = "N° de Siren";

    /// <summary>Ce qui distingue deux processus qui creent une instance par l'etape « Instance » de RIG v2 : le code processus de
    /// la demande, le type d'instance des codes affaire proposes, les qualifiants des parties, et les mots du message.</summary>
    internal sealed record SaisieInstanceV2(string CodeProcessus, string TypeInstance, string QualifDemandeur, string QualifDefendeur,
                                            string Objet, string ObjetUn, string NonRepris);

    /// <summary>
    /// CREER une instance numerotee, ses deux parties et sa demande (laissee interrompue), pour <paramref name="saisie"/>.
    /// CONTROLES DE RIG v2, avant toute ecriture (un refus n'ecrit rien) :
    ///   1. les champs obligatoires (MetierObligatoire) de l'etape « Instance » (OPE_INSTANCE.Designer.cs) -- la date de l'acte
    ///      n'est pas exigee pour une assignation (ISO 01, OPE_INSTANCE.cs:1326-1329) -- et de chaque partie (Civilité,
    ///      Désignation, OPE_PARTIE.Designer.cs) ;
    ///   2. le code affaire est un de ceux que la liste de RIG v2 propose au processus (type d'instance, OPE_INSTANCE.cs:1649-1664) ;
    ///   3. VerifierDates (OPE_INSTANCE.cs:1325-1350), l'enrolement etant maintenant (PROC_IPE.cs:155, PROC_CORDJRCS.cs:214) ;
    ///   4. la numerotation donne ses numeros (num.Attribuer : type inconnu ou serie pleine = refus, rien d'ecrit).
    /// CE QUI S'ECRIT : CreerDemandeAsync (etat I), CreerInstanceAsync, RattacherAsync (DoSauveAfterEtape : PROC_IPE.cs:304-307,
    /// PROC_CORDJRCS.cs:251-258). La demande reste INTERROMPUE : l'etat que RIG v2 laisse a une saisie sauvee avant ses
    /// dernieres etapes (decision, facturation) ; la reprendre dans RIG v2 les termine.
    /// </summary>
    internal static async Task<IssueGeste> CreerSaisieInstanceAsync(GesteEnCours geste, SaisieInstanceV2 saisie, CancellationToken ct)
    {
        string S(string etape, string champ) => Saisi(geste, etape, champ);
        foreach (var (etape, champ) in new[]
                 {
                     (EtapeInstance, ChampCodeAffaire), (EtapeInstance, ChampNature), (EtapeInstance, ChampNatureParticuliere),
                     (EtapeInstance, ChampActe), (EtapeInstance, ChampSaisine), (EtapeDemandeur, ChampCivilite),
                     (EtapeDemandeur, ChampDesignation), (EtapeDefendeur, ChampCivilite), (EtapeDefendeur, ChampDesignation),
                 })
            if (S(etape, champ).Length == 0) return IssueGeste.Refuser(Obligatoire($"{etape} › {champ}"));
        if (Date(S(EtapeInstance, ChampSaisine)) is not { } saisine)
            return IssueGeste.Refuser($"« {EtapeInstance} › {ChampSaisine} » : date illisible ({S(EtapeInstance, ChampSaisine)}).");
        var dateActeSaisie = S(EtapeInstance, ChampDateActe);
        var dateActe = Date(dateActeSaisie);
        if (dateActeSaisie.Length > 0 && dateActe is null)
            return IssueGeste.Refuser($"« {EtapeInstance} › {ChampDateActe} » : date illisible ({dateActeSaisie}).");

        var codeSaisi = S(EtapeInstance, ChampCodeAffaire);
        var code = await CodeAffaireAsync(geste, codeSaisi, S(EtapeInstance, ChampActe), ct);
        if (code is null) return IssueGeste.Refuser($"Code affaire inconnu dans la base du greffe : « {codeSaisi} ».");
        if (code.TypeInstance != saisie.TypeInstance)
            return IssueGeste.Refuser($"Le code affaire « {codeSaisi} » n'est pas proposé pour {saisie.ObjetUn} (type d'instance {saisie.TypeInstance}).");
        if (dateActe is null && code.IsoActe != "01") return IssueGeste.Refuser(Obligatoire($"{EtapeInstance} › {ChampDateActe}"));

        var instance = new InstanceSaisie(code.Valeur, S(EtapeInstance, ChampNature), S(EtapeInstance, ChampNatureParticuliere),
            S(EtapeInstance, ChampActe), dateActe, saisine, geste.Maintenant, S(EtapeInstance, ChampNote));
        if (VerifierDates(instance) is { } dates) return IssueGeste.Refuser(dates);

        // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la saisie d'instance creait sa demande « I » sans arrivee ni ligne du
        // rapport (CreerDemandeAsync seul) ; CreerDemandeAvecArriveeAsync les pose (Demande.cs:476-517), ligne close a « I » (la saisie sauvee).
        var (demande, refusDemande) = await CreerDemandeAvecArriveeAsync(geste, saisie.CodeProcessus, "I", ct);
        if (demande is null) return IssueGeste.Refuser(refusDemande!);
        var (creee, refus) = await CreerInstanceAsync(geste, code, instance, demande.IdAffaire,
            new PartieSaisie(S(EtapeDemandeur, ChampCivilite), S(EtapeDemandeur, ChampDesignation), S(EtapeDemandeur, ChampSiren)), saisie.QualifDemandeur,
            new PartieSaisie(S(EtapeDefendeur, ChampCivilite), S(EtapeDefendeur, ChampDesignation), S(EtapeDefendeur, ChampSiren)), saisie.QualifDefendeur, ct);
        if (creee is null) return IssueGeste.Refuser(refus!);
        var id = creee.Id.ToString(CultureInfo.InvariantCulture);
        await RattacherAsync(geste, demande, creee.NomCourant, creee.NumRole, $"{creee.NumRole} {creee.NumRepGeneral}".Trim(),
            VerrouDemandeV2.SequenceurInstance, id, ct);

        // fix-ok: mesure le 26/11/2026 -- la serie DMD a la structure « LAQC » (num.Compteur de la copie de dev) : son numero porte
        // le quantieme du jour ; il va au journal des gestes, pas dans le message, que le banc compare au mot pres.
        return IssueGeste.Ecrit(
            $"{saisie.Objet} {creee.NumRole} créée dans la base du greffe (répertoire général {creee.NumRepGeneral ?? "—"}) ; sa demande " +
            $"reste interrompue : {saisie.NonRepris} ne sont pas reprises par la V3, reprendre la demande dans RIG v2.",
            [demande.Id.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("affaire", $"{saisie.Objet.ToLowerInvariant()} {creee.NumRole}", id, "a cree", null,
                new { NumeroRole = creee.NumRole, Repertoire = creee.NumRepGeneral, creee.NomCourant, Demande = demande.Numero, CodeAffaire = code.Valeur }));
    }

    // ------------------------------------------------------------ LA DEMANDE V2

    /// <summary>La demande creee : son id et son numero.</summary>
    internal sealed record DemandeCreee(int Id, string Numero, int IdAffaire);

    /// <summary>
    /// L'affaire et la demande V2 d'un geste de creation, comme le moteur de RIG v2 : une affaire neuve (AFFRE_DATE_CREATION),
    /// une demande numerotee dans la serie DMD (Demande.cs:493 et :669, Numerotation.Generer(codeGreffe, "DMD", 0, 0, "")), au
    /// code du processus et a l'etat <paramref name="etat"/>, avec son nom et ses numeros (PROC_IPE.cs:304-307 ;
    /// PROC_NPC.cs:150-154), et ses DOSSIER_DEMANDE (sequenceur, valeur) -- 2J = l'instance (VerrouDemandeV2). L'auteur : le nom
    /// de l'agent dans DMND_NOM_UTILISATEUR (la colonne que le verrou de RIG v2 cite).
    /// </summary>
    internal static async Task<(DemandeCreee? Demande, string? Refus)> CreerDemandeAsync(GesteEnCours geste, string codeProcessus, string etat,
        CancellationToken ct)
    {
        var (numero, refus) = await NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (null, refus);
        var affaire = await geste.InsererAsync("v2.AFFAIRE", "AFFRE_ID_AFFRE",
            new Dictionary<string, object?> { ["AFFRE_DATE_CREATION"] = geste.Maintenant }, ct);
        var id = await InsererAsync(geste, "v2.DEMANDE", "DMND_ID_DMND", new Dictionary<string, object?>
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_ETAT_DEMANDE"] = etat, ["DMND_CODE_PROSS"] = codeProcessus,
            ["DMND_ID_AFFRE"] = affaire, ["DMND_DATE_CREATION"] = geste.Maintenant, ["DMND_EN_COURS"] = false,
            ["DMND_NOM_UTILISATEUR"] = geste.Agent.NomAffiche,
        }, ct);
        return (new DemandeCreee(id, numero, affaire), null);
    }

    /// <summary>La valeur d'etat « qualifiee, en cours » de RIG v2 (Demande.EtatQualifiee, Demande.cs:45).</summary>
    internal const string EtatQualifiee = "Q";

    /// <summary>
    /// L'ETAT DE SORTIE de la ligne du rapport general d'une demande creee a l'etat <paramref name="etat"/> : la demande est close a cet
    /// etat (LRPGN_ETAT_DEMANDE_SORTIE). « Q » (qualifiee, en cours : Demande.CreateDemande, Demande.cs:476-517) laisse la ligne ouverte,
    /// comme la demande d'« Envoyer vers XDCA » (OPE_REJETS_BILANS.cs:252-256, EcrivainBilansRejetes). Null = ouverte.
    /// </summary>
    internal static string? EtatSortieDeCreation(string etat) => etat == EtatQualifiee ? null : etat;

    /// <summary>
    /// LA DEMANDE D'UNE CREATION avec ce que Demande.CreateDemande ecrit avec elle (Demande.cs:476-517) : son arrivee, sa categorie et sa
    /// ligne du rapport general (EnregistrerDemandeAsync), dans le meme geste. Les creations de demande du socle passent par ici (lot 18 du
    /// plan-0b5d53ce) ; les exceptions mesurees n'y passent pas : l'INTCREA, cree par Demande.CreateDemandeSeule (sans arrivee,
    /// IntegrationCreances.cs:131), et l'immatriculation, qui pose son arrivee a l'etat final (EcrivainImmatriculation.RapportAsync).
    /// Un refus de la numerotation d'arrivee rend (null, refus) : le geste est annule en entier.
    /// </summary>
    internal static async Task<(DemandeCreee? Demande, string? Refus)> CreerDemandeAvecArriveeAsync(GesteEnCours geste, string codeProcessus,
        string etat, CancellationToken ct)
    {
        var (demande, refus) = await CreerDemandeAsync(geste, codeProcessus, etat, ct);
        if (demande is null) return (null, refus);
        var (_, refusArrivee) = await EnregistrerDemandeAsync(geste, demande.Id, codeProcessus, EtatSortieDeCreation(etat), ct);
        return refusArrivee is null ? (demande, null) : (null, refusArrivee);
    }

    /// <summary>
    /// La meme chose pour une demande inseree directement, avec ses valeurs propres (ecrivains qui ne passent pas par CreerDemandeAsync) :
    /// rend son id, ou le refus de la numerotation d'arrivee.
    /// </summary>
    internal static async Task<(int? Id, string? Refus)> InsererDemandeAvecArriveeAsync(GesteEnCours geste, string codeProcessus, string etat,
        IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var id = await InsererAsync(geste, "v2.DEMANDE", "DMND_ID_DMND", valeurs, ct);
        var (_, refusArrivee) = await EnregistrerDemandeAsync(geste, id, codeProcessus, EtatSortieDeCreation(etat), ct);
        return refusArrivee is null ? (id, null) : (null, refusArrivee);
    }

    /// <summary>Le nom, le numero indicatif et les numeros de la demande (PROC_IPE.cs:304-307), et son lien au sequenceur.</summary>
    internal static async Task RattacherAsync(GesteEnCours geste, DemandeCreee demande, string nom, string indicatif, string numeros,
                                              string sequenceur, string valeur, CancellationToken ct)
    {
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_NUM_INDICATIF = LEFT(@indicatif, 14), DMND_LES_NUMEROS = LEFT(@numeros, 128)
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", nom), new SqlParameter("@indicatif", indicatif), new SqlParameter("@numeros", numeros),
            new SqlParameter("@id", demande.Id));
        await geste.InsererAsync("v2.DOSSIER_DEMANDE", "DSSDM_ID_DSSDM", new Dictionary<string, object?>
        {
            ["DSSDM_ID_DMND"] = demande.Id, ["DSSDM_CODE_SEQUENCEUR"] = sequenceur, ["DSSDM_VALEUR_SEQUENCEUR"] = valeur,
        }, ct);
    }

    // fix-ok: ajouts au socle, pas un correctif a l'aveugle (lot 5, plan-0b5d53ce, 03/12/2026) -- cause mesuree : le controle a releve que
    // l'arrivee, la categorie et la ligne du rapport general d'une demande etaient nommees « manque du socle » (EcrivainBilansRejetes.cs:32-34,
    // InjonctionsIsurv.cs:75) sans etre ajoutees ici, et le nom d'une partie PM sans sa forme juridique (InjonctionsIsurv.cs:73) ; ecrits
    // depuis Demande.cs:476-517, LigneRappGene.cs:53-92, Arrivee.cs:28-42, Metier.cs:116-140 et Outils.cs:35-136.
    /// <summary>
    /// CE QUE Demande.CreateDemande ECRIT AVEC LA DEMANDE (Source\Outils\DLL\RigMetier\Demande\Demande.cs:476-517, « nécessaire pour l'écran
    /// de recherche de demande », :479 et :509), pour une demande que la V3 cree et valide (ou cloture) dans le meme geste. Ajoute au socle
    /// par le lot 5 du plan-0b5d53ce (03/12/2026, manque commun a toutes les demandes de la V3) ; l'ecrivain l'appelle apres avoir cree sa
    /// demande (CreerDemandeAsync, RelancesRsurv.DemandeAsync...) :
    ///   - l'ARRIVEE (Arrivee.CreateArrivee, Demande\Arrivee.cs:28-42) : mode « AUT », date et heure du geste, numero de la serie ARRD du
    ///     jour (Numerotation.Generer(greffe, « ARRD », annee, quantieme), la serie d'EcritureArrivee.cs), et son lien DMND_ID_ARRV ;
    ///   - la CATEGORIE (Metier.CategorieId, Divers\Metier.cs:116-140 : la CATEGORIE dont CTGR_REFERENCE est le code du processus) -- dans la
    ///     base V3, le type de demande rec.TypeDemande par sa Reference (REC-019, Recopie\FichesV3.cs:220), ECRIT SOUS SON NUMERO RIG v2 : celui
    ///     que rec.Correspondance de la base donne a ce type (CATEGORIE, comme TypesDemande.NumeroV2Async, Recopie\TypesDemande.cs:20-27 ; le DCA
    ///     175 de la V3 est la CATEGORIE 892 de RIG_DEV, le FACT 191 la 910). Une base sans aucune correspondance de CATEGORIE (nee dans la V3,
    ///     un banc) n'a pas d'autre numero que celui de la V3 : il est ecrit ; un type sans equivalent dans une base qui en a (cree dans la V3
    ///     seule, CA03) n'est pas ecrit -- son numero designerait une autre categorie de RIG v2. Aucun type : rien, comme RIG v2 ;
    ///   - l'AGENT de la demande (MajUtilisateur, Demande.cs:605-619 : DMND_ID_UTLST = l'utilisateur RIG v2 de l'agent, soc.Compte.IdV2),
    ///     s'il n'y est pas deja ;
    ///   - la LIGNE DU RAPPORT GENERAL (LigneRappGene.CreateLigneRappGene, Demande\LigneRappGene.cs:53-74 : la demande, l'agent, la date du
    ///     jour, ligne 1, l'heure de debut, le poste), close aussitot (LigneRappGene.Cloturer, :82-92 : heure de fin, etat de sortie
    ///     <paramref name="etatSortie"/>) -- les colonnes d'EcritureDemandes.cs:77 ; l'agent : son identifiant RIG v2 (soc.Compte.IdV2) ; le
    ///     poste (DMND_NOM_UTILISATEUR de RIG v2, « machine/session ») : « RIG v3/<compte Windows> », la V3 n'a pas de poste cote serveur ;
    ///   - le VERROU DE L'AFFAIRE (VerrouillageAffaire, :499 ; Facture\Affaire.cs:235-257 : AFFRE_ID_UTLST_EN_COURS = l'agent) que Cloturer
    ///     leve dans le meme geste (DeverrouillageAffaire) : rien ne reste.
    /// <paramref name="etatSortie"/> null : la demande RESTE OUVERTE, comme celle d'« Envoyer vers XDCA » que RIG v2 ne cloture pas
    /// (OPE_REJETS_BILANS.cs:252-256) -- la ligne du rapport reste ouverte (ni heure de fin ni etat de sortie) et l'affaire verrouillee.
    /// Une table ou une colonne que la base du greffe n'a pas (base de banc partielle) n'est pas ecrite. Rend le numero d'arrivee (null sans
    /// table ARRIVEE), ou le refus de sa numerotation. <paramref name="arriveeReprise"/> : l'arrivee d'une autre demande, liee sans en creer une.
    /// <paramref name="categorieDe"/> : le processus dont la categorie est prise, quand ce n'est pas celui de la demande.
    /// </summary>
    internal static async Task<(string? Arrivee, string? Refus)> EnregistrerDemandeAsync(GesteEnCours geste, int idDemande, string codeProcessus,
        string? etatSortie, CancellationToken ct, int? arriveeReprise = null, string? categorieDe = null, string modeArrivee = "AUT")
    {
        var maintenant = geste.Maintenant;
        var colDemande = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE", ct);
        string? numeroArrivee = null;
        var colArrivee = await RelancesRsurv.ColonnesAsync(geste, "v2.ARRIVEE", ct);
        if (arriveeReprise is not null)
        {
            if (colDemande.Contains("DMND_ID_ARRV"))
                await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_ARRV = @a WHERE DMND_ID_DMND = @d", ct, new SqlParameter("@a", arriveeReprise), new SqlParameter("@d", idDemande));
        }
        else if (colArrivee.Count > 0)
        {
            var n = await geste.AttribuerNumeroAsync(new DemandeNumero("ARRD", maintenant.Year, maintenant.DayOfYear), ct);
            if (n.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(n.Numero))
                return (null, $"Numérotation ARRD : {n.Message ?? "aucun numéro donné"} (code {n.Code}). Rien n'est enregistré.");
            numeroArrivee = n.Numero;
            var arrivee = new Dictionary<string, object?>
            {
                ["ARRV_NUM_ARRIVEE"] = n.Numero, ["ARRV_MODE_ARRIVEE"] = modeArrivee, ["ARRV_DATEHEURE"] = maintenant, ["ARRV_PAIEMENT_JOINT"] = false,
            };
            var idArrivee = await geste.InsererAsync("v2.ARRIVEE", "ARRV_ID_ARRV",
                arrivee.Where(v => colArrivee.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
            if (colDemande.Contains("DMND_ID_ARRV"))
                await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_ARRV = @a WHERE DMND_ID_DMND = @d", ct,
                    new SqlParameter("@a", idArrivee), new SqlParameter("@d", idDemande));
        }
        if (colDemande.Contains("DMND_ID_CTGR") && await DemandeClotureeV2.ColonneAsync(geste, "rec.TypeDemande", "Reference", ct))
        {
            int? categorie;
            await using (var r = await geste.LireAsync("SELECT TOP (1) Id FROM rec.TypeDemande WHERE Reference = @p ORDER BY Id", ct,
                             new SqlParameter("@p", categorieDe ?? codeProcessus)))
                categorie = await r.ReadAsync(ct) ? Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture) : null;
            // fix-ok: cause mesuree (decision du lot 47 du plan-0b5d53ce, signalee par le lot 22, 11/12/2026) -- la copie de dev portait
            // DMND_ID_CTGR = 175 (rec.TypeDemande.Id du DCA) sur les DCA de la V3, la ou RIG v2 ecrit 892, son numero de CATEGORIE (rec.Correspondance).
            if (categorie is { } c && await NumeroCategorieV2Async(geste, c, ct) is { } numero)
                await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_CTGR = @c WHERE DMND_ID_DMND = @d", ct,
                    new SqlParameter("@c", numero), new SqlParameter("@d", idDemande));
        }
        var idV2 = await IdV2Async(geste, ct);
        // fix-ok: lot 51 (reprise Opus du lot 18, plan-0b5d53ce, 15/12/2026) -- cause mesuree : l'agent de la demande (DMND_ID_UTLST) manquait ;
        // CreateDemande le pose (MajUtilisateur, Demande.cs:503 et :605-619). Copie de RIG_DEV du 04/12 : 1 demande a arrivee AUT sur 2 891
        // sans agent ; demandes AUT de la V3 depuis le 04/12 : 336 sur 375 sans agent. Une demande qui en porte deja un le garde.
        if (idV2 is { } utilisateur && colDemande.Contains("DMND_ID_UTLST"))
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_UTLST = @u WHERE DMND_ID_DMND = @d AND DMND_ID_UTLST IS NULL", ct,
                new SqlParameter("@u", utilisateur), new SqlParameter("@d", idDemande));
        await EcrireLigneRapportAsync(geste, idDemande, idV2, 1, etatSortie, ct);
        // Le verrou de l'affaire d'une demande qui reste ouverte (VerrouillageAffaire, Affaire.cs:246).
        if (etatSortie is null && idV2 is { } agent && (await RelancesRsurv.ColonnesAsync(geste, "v2.AFFAIRE", ct)).Contains("AFFRE_ID_UTLST_EN_COURS"))
            await geste.EcrireAsync("""
                UPDATE v2.AFFAIRE SET AFFRE_ID_UTLST_EN_COURS = @agent
                WHERE AFFRE_ID_AFFRE = (SELECT DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_ID_DMND = @d)
                """, ct, new SqlParameter("@agent", agent), new SqlParameter("@d", idDemande));
        return (numeroArrivee, null);
    }

    /// <summary>Le numero RIG v2 (CATEGORIE.CTGR_ID_CTGR) du type de demande V3 <paramref name="idType"/> : sa correspondance dans la base
    /// (rec.Correspondance, la plus recente) ; sans aucune correspondance de CATEGORIE dans la base, son identifiant V3 ; null pour un type
    /// sans equivalent dans une base qui en a (voir EnregistrerDemandeAsync).</summary>
    internal static async Task<int?> NumeroCategorieV2Async(GesteEnCours geste, int idType, CancellationToken ct)
    {
        if ((await EditionsV2.ColonnesAsync(geste, "rec.Correspondance", ct)).Count == 0) return idType;
        await using var r = await geste.LireAsync("""
            SELECT (SELECT TOP (1) c.IdV2 FROM rec.Correspondance AS c WHERE c.TableV3 = N'rec.TypeDemande' AND c.IdV3 = @id AND c.TableV2 = N'CATEGORIE'
                    ORDER BY c.Le DESC) AS Numero,
                   CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM rec.Correspondance AS c WHERE c.TableV3 = N'rec.TypeDemande' AND c.TableV2 = N'CATEGORIE')
                                     THEN 1 ELSE 0 END) AS AvecNumerosV2
            """, ct, new SqlParameter("@id", idType.ToString(CultureInfo.InvariantCulture)));
        if (!await r.ReadAsync(ct)) return idType;
        if (r["Numero"] is string n && int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out var numero)) return numero;
        return r["AvecNumerosV2"] is true ? null : idType;
    }

    // fix-ok: ajout au socle (lot 11, plan-0b5d53ce, 03/12/2026) -- cause mesuree : une demande DEJA arrivee (guichet, flux INPI) traitee par
    // la V3 n'avait aucune ligne du rapport general ; EnregistrerDemandeAsync ne sert qu'une demande que la V3 cree (il pose une arrivee).
    /// <summary>
    /// LA LIGNE DU RAPPORT GENERAL d'une session de l'agent sur une demande DEJA ARRIVEE (son arrivee et sa categorie existent : le flux INPI
    /// ou l'arrivee au guichet les a posees) : numero = les lignes de la demande + 1 (LigneRappGene.CompterLignesRappGene + 1,
    /// PROC_DBEN\Signalements\OPE_SIGNALEMENTS.cs:274-276), close aussitot a l'etat de sortie <paramref name="etatSortie"/>. Mesure dans
    /// RIG_DEV (B1_C depuis 2025) : la ligne 1 est celle du flux EDI (« Q »), puis une ligne par session de l'agent, close a l'etat de la
    /// demande (N, W, O, V) -- 158 refus sur 158 ont leur ligne « O ». Ajoute au socle par le lot 11 du plan-0b5d53ce (03/12/2026).
    /// </summary>
    internal static async Task LigneRapportAsync(GesteEnCours geste, int idDemande, string etatSortie, CancellationToken ct)
    {
        if ((await RelancesRsurv.ColonnesAsync(geste, "v2.LIGNE_RAPP_GENE", ct)).Count == 0) return;
        int lignes;
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = @d", ct, new SqlParameter("@d", idDemande)))
            lignes = await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
        await EcrireLigneRapportAsync(geste, idDemande, await IdV2Async(geste, ct), lignes + 1, etatSortie, ct);
    }

    /// <summary>
    /// LA SESSION OUVERTE d'une demande créée à l'état Q (sa ligne 1, ouverte par EnregistrerDemandeAsync) se ferme à l'état de sortie : la
    /// demande d'un processus lancé sur un dossier n'a qu'UNE ligne du rapport, ouverte à sa création et close à sa validation (RIG_DEV,
    /// D2608301388 : ligne 1, de 15:59:29 à 16:08:25, sortie V). Une demande reçue garde sa ligne (flux EDI) et y ajoute la session
    /// (LigneRapportAsync). Sans table de rapport, rien.
    /// </summary>
    internal static async Task CloreSessionAsync(GesteEnCours geste, int idDemande, string etatSortie, CancellationToken ct)
    {
        if ((await RelancesRsurv.ColonnesAsync(geste, "v2.LIGNE_RAPP_GENE", ct)).Count == 0) return;
        await geste.EcrireAsync("""
            UPDATE v2.LIGNE_RAPP_GENE SET LRPGN_HEURE_FIN = @maintenant, LRPGN_ETAT_DEMANDE_SORTIE = @etat
            WHERE LRPGN_ID_DMND = @demande AND LRPGN_HEURE_FIN IS NULL
            """, ct, new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@etat", etatSortie),
            new SqlParameter("@demande", idDemande));
    }

    /// <summary>L'identifiant RIG v2 de l'agent du geste (soc.Compte.IdV2), null s'il n'en a pas.</summary>
    internal static async Task<int?> IdV2Async(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct,
            new SqlParameter("@c", geste.Agent.CompteWindows));
        return await r.ReadAsync(ct) && r["IdV2"] is int v ? v : null;
    }

    /// <summary>Une ligne du rapport general (LigneRappGene.CreateLigneRappGene, LigneRappGene.cs:53-74, puis Cloturer, :82-92) : la demande,
    /// l'agent, le jour, la ligne <paramref name="numLigne"/>, l'heure de debut, le poste ; close (heure de fin, etat de sortie) si
    /// <paramref name="etatSortie"/> n'est pas null. Une colonne que la base n'a pas n'est pas ecrite ; sans table, rien.</summary>
    internal static async Task EcrireLigneRapportAsync(GesteEnCours geste, int idDemande, int? idV2, int numLigne, string? etatSortie, CancellationToken ct)
    {
        var colLigne = await RelancesRsurv.ColonnesAsync(geste, "v2.LIGNE_RAPP_GENE", ct);
        if (colLigne.Count == 0) return;
        var maintenant = geste.Maintenant;
        var ligne = new Dictionary<string, object?>
        {
            ["LRPGN_ID_DMND"] = idDemande, ["LRPGN_ID_UTLST"] = idV2, ["LRPGN_DATE_EFFECTIVE"] = maintenant.Date, ["LRPGN_NUM_LIGNE"] = numLigne,
            ["LRPGN_HEURE_DEBUT_SAISIE"] = maintenant, ["LRPGN_HEURE_FIN"] = etatSortie is null ? null : maintenant,
            ["LRPGN_ETAT_DEMANDE_SORTIE"] = etatSortie ?? "", ["LRPGN_SERVEUR_APPLI"] = $"RIG v3/{geste.Agent.CompteWindows}",
        };
        await geste.InsererAsync("v2.LIGNE_RAPP_GENE", "LRPGN_ID_LRPGN",
            ligne.Where(v => colLigne.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
    }
}
