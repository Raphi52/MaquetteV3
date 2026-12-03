using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'IMPORT D'UN FICHIER DE CREANCES et la SUPPRESSION d'un fichier importe (« Intégrer des créances », PROC_INTEGCREANCE ; regles en
/// tete de EcrivainIntegrationCreances). Lot 8 du plan-0b5d53ce (03/12/2026). Une creance lue (FichiersCreancesV2) est sauvee comme
/// RIG v2 la sauve : CreanceFromFile.ToCreanceTransitoire (D:\RigApplication\Source\RIG\DLL\Processus\PROC_INTEGCREANCE\INTCREA\
/// 0 Integration des fichiers\IntegrationFichier\CreanceFromFile.cs:847-1091) puis CreanceTransitoire.Sauve (Outils\DLL\RigMetier\
/// JUDICIAIRE\Creances\CreanceTransitoire.cs:534-607) :
///   - le n° de PC mis au format du greffe (NUMERO_METIER JPC/JPCEX : Numerotation._FormaterNumeroMetier, Numerotation.cs:295-378, puis
///     Numero.GetNumero, Numero.cs:98-172), tronque a 10 et coupe au premier caractere qui n'est ni lettre ni chiffre (:868-901) ;
///   - les civilites par defaut du parametrage des creances (ETCREA_CR_CIVILITE_CREANCIER / _MANDATAIRE, ParametrageCreance.cs:366-370) ;
///   - les montants nuls laisses vides, sauf l'« ordonnance pour 0 » de Billioud (AllowZeroAmounts) ; une creance declaree sans admis
///     ni rejete IGNOREE (Refusee, CreanceTransitoire.cs:227-238) ;
///   - l'adresse du creancier (code postal OU ville) et celle du mandataire (code postal ET ville) creees dans rec.Adresse (la fiche
///     ADRESSE_BASE reprise ; AdresseBase.CreateAndInsertAdresseBase, Forcer : une adresse identique est reprise) ;
///   - le mandataire actif de meme nom (et de meme adresse) repris, sinon cree (Mandataire.CreateMandataire, Mandataire.cs:539-558) ;
///   - les erreurs d'integration (CRTRA_ERREUR_INTEGRATION) au mot pres, jointes par « | » ; le lieu de contestation par defaut
///     (ETCREA_LIEU_CONTEST) sur une contestation ; « AMITEL » pour un nom de fichier vide.
/// </summary>
internal static class ImportFichierCreances
{
    /// <summary>L'objet du courriel a la hotline judiciaire (OPE_INTEGRER_INTEGCREANCE.cs:252).</summary>
    internal const string ObjetHotline = "Erreur intégration de fichier de créances (PROC INTEGCREANCE)";

    /// <summary>CreanceTransitoire.DEFAULT_FILE_NAME (CreanceTransitoire.cs:38).</summary>
    private const string FichierParDefaut = "AMITEL";

    // CollecterLesTroncations (CreanceTransitoire.cs:614-660) : les colonnes verifiees, dans l'ordre de la table, leur libelle et leur longueur.
    private static readonly (string Colonne, string Libelle, int Longueur)[] Troncations =
    [
        ("CRTRA_NATURE_ERREUR", "Nature erreur", 100), ("CRTRA_NUM_PC", "Numéro PC", 10), ("CRTRA_CIVILITE_CR", "Créancier _ Civilité", 7),
        ("CRTRA_NOM_CR", "Créancier - Nom", 512), ("CRTRA_CP_CR", "Créancier_ Code postal", 32), ("CRTRA_REFERENCES_CR", "Créancier - Références", 32),
        ("CRTRA_CIVILITE_MAND", "Mandataire - Civilité", 7), ("CRTRA_NOM_MAND", "Mandataire - Nom", 128),
        ("CRTRA_LIGNE_ADRESSE_MAND", "Mandataire - Ligne adress", 255), ("CRTRA_CP_MAND", "Mandataire - Code postal", 32),
        ("CRTRA_REF_MAND", "Mandataire - Références", 32), ("CRTRA_NATURE_CREANCE_ADM", "Nature Créance", 128), ("CRTRA_OBSERVATIONS", "Observations", 1000),
        ("CRTRA_ARTICLE", "Article", 20), ("CRTRA_HEURE_CONVOC", "Heure convocation", 20), ("CRTRA_NATURE_PRIVI", "Nature privilège", 50),
        ("CRTRA_NATURE_CHIRO", "Nature chirographaire", 50), ("CRTRA_NATURE_PROVI", "Nature provisionnelle", 50),
        ("CRTRA_NATURE_NONECHU", "Nature non échu", 50), ("CRTRA_NATURE_CONTESTATION", "Nature contestation", 50),
        ("CRTRA_NOM_DEBITEUR", "Débiteur - Nom", 100), ("CRTRA_NOM_FICHIER", "Nom de fichier", 80),
        ("CRTRA_LIEU_CONTEST_CREANCE", "Créance - Lieu de contestation", 255), ("CRTRA_PAYS_CR", "Créancier - Pays", 3),
        ("CRTRA_PAYS_MAND", "Mandataire - Pays", 3), ("CRTRA_SIREN", "Numéro SIREN", 9), ("CRTRA_TYPE_FICHIER", "Type de ce fichier", 10),
    ];

    private sealed record Parametres(string CiviliteCreancier, string CiviliteMandataire, string? LieuContestation, string Auteur);

    private static IssueGeste Refuser(string message) => IssueGeste.Refuser(new ChampEnErreur(EcrivainIntegrationCreances.ChampFichier, message));

    /// <summary>« Importer un nouveau fichier » : la saisie « Fichier de créances » = « nom|contenu en base64 » (champ Fichier de l'ecran).</summary>
    internal static async Task<IssueGeste> ImporterAsync(GesteEnCours geste, CancellationToken ct)
    {
        var saisie = geste.Demande.Valeurs.GetValueOrDefault(EcrivainIntegrationCreances.ChampFichier)?.Trim() ?? "";
        if (saisie.Length == 0) return Refuser(CreationV2.Obligatoire(EcrivainIntegrationCreances.ChampFichier));
        var barre = saisie.IndexOf('|');
        var nom = barre < 0 ? "" : Path.GetFileName(saisie[..barre].Trim());
        byte[] octets;
        try
        {
            octets = Convert.FromBase64String(barre < 0 ? saisie : saisie[(barre + 1)..]);
        }
        catch (FormatException)
        {
            return Refuser("Le fichier envoyé par l'écran est illisible : choisissez-le de nouveau.");
        }
        if (string.IsNullOrWhiteSpace(nom)) return Refuser("Le nom de fichier est vide.");
        // FichierDejaIntegre (CreanceTransitoireStat.cs:139-144).
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_NOM_FICHIER = @n", ct, new SqlParameter("@n", nom)))
        {
            await r.ReadAsync(ct);
            if (r.GetInt32(0) > 0) return Refuser("Un fichier ayant le même nom a déjà été intégré.");
        }
        var codeGreffe = await CodeGreffeAsync(geste, ct);
        FichiersCreancesV2.FichierLu lu;
        try
        {
            lu = FichiersCreancesV2.Lire(nom, octets, codeGreffe);
        }
        catch (FichiersCreancesV2.FormatNonReconnu e)
        {
            return Refuser(e.Message);
        }
        catch (FichiersCreancesV2.FichierIllisible e)
        {
            return Illisible(geste, nom, codeGreffe, e.Message);
        }

        var parametres = new Parametres(await CreationPcV2.ParametreAsync(geste, "ETCREA_CR_CIVILITE_CREANCIER", ct) ?? "",
            await CreationPcV2.ParametreAsync(geste, "ETCREA_CR_CIVILITE_MANDATAIRE", ct) ?? "",
            await CreationPcV2.ParametreAsync(geste, "ETCREA_LIEU_CONTEST", ct), await AuteurAsync(geste, ct));
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.CREANCE_TRANSITOIRE", ct);
        var ids = new List<int>();
        try
        {
            foreach (var c in lu.Creances) ids.Add(await SauverAsync(geste, c, lu.Type, parametres, colonnes, ct));
        }
        catch (FichiersCreancesV2.FichierIllisible e)
        {
            return Illisible(geste, nom, codeGreffe, e.Message);
        }
        // ArchiveFile (OPE_INTEGRER_INTEGCREANCE.cs:273-276) : rien d'importe.
        if (ids.Count == 0) return Refuser("Aucune créance n'a pu être importée. Veuillez verifier le fichier à intégrer ou contacter AMITEL.");

        var statistiques = await StatistiquesAsync(geste, Couper(nom, 80), ct);
        var message = $"{ids.Count} créance{S(ids.Count)} du fichier « {nom} » (format {lu.Type}) importée{S(ids.Count)} en attente d'intégration. " +
                      "Statistiques : " + string.Join(" ; ", statistiques.Select(s => s.Texte)) + ".";
        return IssueGeste.Ecrit(message, [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))],
            new TraceGeste("affaire", $"le fichier de créances « {nom} »", null, "a cree", null,
                new { Fichier = nom, Format = lu.Type, Creances = ids, Statistiques = statistiques.Select(s => s.Texte).ToArray() }));
    }

    /// <summary>Le refus d'un fichier que RIG v2 ne sait pas lire (OPE_INTEGRER_INTEGCREANCE.cs:239-252) : son message, et le courriel a la
    /// hotline judiciaire, rendu tel quel sans etre envoye.</summary>
    private static IssueGeste Illisible(GesteEnCours geste, string nom, string? codeGreffe, string erreur)
    {
        var courriel = $"Greffe : {codeGreffe} — Erreur lors de l'intégration du fichier de créance {nom} : {erreur} — Utilisateur : {geste.Agent.NomAffiche}, " +
                       $"le {geste.Maintenant.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.GetCultureInfo("fr-FR"))}";
        return Refuser($"Une erreur s'est produite durant l'interprétation du fichier : {nom} {erreur} Courriel à la hotline judiciaire « {ObjetHotline} » " +
                       $"(« {courriel} ») : non envoyé, la V3 n'appelle aucun service extérieur.");
    }

    private static string S(int n) => n > 1 ? "s" : "";

    private static string Couper(string? s, int n) => s is null ? "" : s.Length > n ? s[..n] : s;

    /// <summary>DBString : une chaine vide est NULL.</summary>
    private static string? Nul(string? s) => string.IsNullOrEmpty(s) ? null : s;

    /// <summary>Le code du greffe de la base (commun.Reprise, comme BodaccV2) ; null sans reprise (un banc).</summary>
    internal static async Task<string?> CodeGreffeAsync(GesteEnCours geste, CancellationToken ct)
    {
        if ((await EditionsV2.ColonnesAsync(geste, "commun.Reprise", ct)).Count == 0) return null;
        await using var g = await geste.LireAsync("SELECT TOP (1) CodeGreffe FROM commun.Reprise ORDER BY ReprisLe DESC, Id DESC", ct);
        return await g.ReadAsync(ct) && !g.IsDBNull(0) ? g.GetString(0).Trim() : null;
    }

    /// <summary>L'auteur de l'import : « NOM Prénom » de l'utilisateur (UTLST_NOM + " " + UTLST_PRENOM, CreanceFromFile.cs:862-866 ; RIG_DEV
    /// porte « SANTOS Mélanie », lu le 03/12/2026), le compte V3 de l'agent (soc.Compte) ; son nom affiche sans compte.</summary>
    private static async Task<string> AuteurAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Nom, Prenom FROM soc.Compte WHERE CompteWindows = @c", ct, new SqlParameter("@c", geste.Agent.CompteWindows));
        var nom = await r.ReadAsync(ct) ? $"{FormeLigne.Texte(r, "Nom")} {FormeLigne.Texte(r, "Prenom")}".Trim() : "";
        return nom.Length > 0 ? nom : geste.Agent.NomAffiche;
    }

    /// <summary>ToCreanceTransitoire puis Sauve, pour la creance <paramref name="c"/> ; rend l'identifiant de la creance transitoire.</summary>
    private static async Task<int> SauverAsync(GesteEnCours geste, FichiersCreancesV2.CreanceLue c, string type, Parametres p,
                                               IReadOnlySet<string> colonnes, CancellationToken ct)
    {
        // _AddError (CreanceTransitoire.cs:49-57) : sans doublon, joint par « | » a la sauvegarde (:591-597).
        var erreurs = new List<string>();
        void Erreur(string? texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return;
            var t = texte.Trim().Replace("\r\n", "");
            if (!string.Join("\r\n", erreurs).Contains(t, StringComparison.Ordinal)) erreurs.Add(t);
        }

        // Le n° de PC (CreanceFromFile.cs:868-901).
        var numPc = c.NumPC ?? "";
        if (numPc.Length > 10 && numPc[6] == '0' && int.TryParse(numPc[6..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var chrono))
            numPc = numPc[..6] + chrono.ToString("0000", CultureInfo.InvariantCulture);
        var numero = await NumeroPcAsync(geste, numPc, await FacturationV2.PapeeteAsync(geste, ct), ct) ?? numPc;
        var erreurIntegration = "";
        if (numero.Length > 10)
        {
            erreurIntegration = $"Le n° PC : {numero}, a été tronqué";
            numero = numero[..10];
        }
        numero = new string([.. numero.TakeWhile(char.IsLetterOrDigit)]);

        var v = new Dictionary<string, object?>
        {
            ["CRTRA_DATE_CREATION"] = geste.Maintenant, ["CRTRA_NOM_FICHIER"] = Nul(c.NomFichier), ["CRTRA_TYPE_FICHIER"] = type,
            ["CRTRA_AUTEUR_IMPORT"] = Nul(Couper(p.Auteur, 128)), ["CRTRA_NUM_PC"] = Nul(numero), ["CRTRA_ETAT_CREANCE"] = Nul(c.EtatCreance),
            ["CRTRA_ARTICLE"] = Nul(c.Article), ["CRTRA_DATE_CONVOCATION"] = DateConvocation(c.DateConvocJuge), ["CRTRA_HEURE_CONVOC"] = Nul(c.HeureConvocJuge),
            ["CRTRA_NATURE_PRIVI"] = Nul(c.NaturePriviAdmis), ["CRTRA_NATURE_CHIRO"] = Nul(c.NatureChiroAdmis), ["CRTRA_NATURE_PROVI"] = Nul(c.NatureProviAdmis),
            ["CRTRA_NATURE_NONECHU"] = Nul(c.NatureNonEchu), ["CRTRA_NATURE_CONTESTATION"] = Nul(c.NatureContestation),
            ["CRTRA_NATURE_CREANCE_ADM"] = Nul(c.NatureCreanceAdmiseVisibleDansEditionRIG), ["CRTRA_NOM_DEBITEUR"] = Nul(c.NomDebiteur),
            ["CRTRA_CREANCE_IS_CONTESTE"] = c.IsContestation, ["CRTRA_DEFAUT_REPONSE"] = c.IsDefautReponse,
            // bit NOT NULL de RIG_DEV, sans DEFAULT en base : la V2 ecrit son defaut objet, faux (RigBaseGreffe\GREFFE\CREANCE_TRANSITOIRE.cs:494-498,
            // :687). Absent du SSDT lu ; mesure sur la base de dev le 03/12/2026 (erreur SQL 515 sans lui).
            ["CRTRA_INTEG_APRES"] = false,
        };
        var observations = c.ObservationCreancier;

        // Le creancier (:920-934).
        var civiliteCr = string.IsNullOrWhiteSpace(c.CiviCreancier) ? "ND" : c.CiviCreancier;
        var ligneCr = Couper(c.Adr1Creancier, 255);
        var suiteCr = Couper(c.Adr2Creancier, 255);
        var cpCr = Couper(c.CpCreancier, 32);
        var villeCr = Couper(c.VilleCreancier, 255);
        var paysCr = string.IsNullOrWhiteSpace(c.PaysCreancier) ? null : await PaysAsync(geste, c.PaysCreancier, ct);

        // Les montants (:936-989) : nuls laisses vides, sauf l'« ordonnance pour 0 » (AllowZeroAmounts).
        object? M(double d) => c.AllowZeroAmounts || d != 0 ? (decimal)d : null;
        v["CRTRA_TOTAL_DECLARE"] = M(c.TotalDeclare);
        v["CRTRA_ADMIS_PRIVI_ECHU"] = M(c.PriviEchuAdmis);
        v["CRTRA_ADMIS_PRIVI_NONECHU"] = M(c.PriviNonEchuAdmis);
        v["CRTRA_ADMIS_CHIRO_ECHU"] = M(c.ChiroEchuAdmis);
        v["CRTRA_ADMIS_CHIRO_NONECHU"] = M(c.ChiroNonEchuAdmis);
        v["CRTRA_ADMIS_CHIRO_PROVISIONNEL"] = M(c.ChiroProviAdmis);
        v["CRTRA_ADMIS_SUPER_PRIVI_ECHU"] = M(c.SuperPrivi);
        v["CRTRA_ADMIS_PRIVI_PROVISIONNEL"] = M(c.PriviProviAdmis);
        v["CRTRA_REJETE"] = M(c.Rejete);
        string? natureErreur = null;
        if (!c.AllowZeroAmounts)
        {
            // Declaree, rien d'admis ni de rejete : creance ignoree (:981-983, Refusee).
            if (c.TotalDeclare > 0 && c.PriviEchuAdmis == 0 && c.PriviNonEchuAdmis == 0 && c.ChiroEchuAdmis == 0 && c.ChiroNonEchuAdmis == 0
                && c.ChiroProviAdmis == 0 && c.SuperPrivi == 0 && c.PriviProviAdmis == 0 && c.Rejete == 0)
                natureErreur = Ignoree(geste);
            if (string.IsNullOrEmpty((observations ?? "").Trim())) observations = c.ObservationMandataire;
        }

        // Le mandataire (:992-1004) et les civilites par defaut (:1006-1012).
        var civiliteMand = string.IsNullOrWhiteSpace(c.CiviMandataire) ? "ND" : c.CiviMandataire;
        var nomMand = c.NomMandataire ?? "";
        var ligneMand = Couper(c.Adr1Mandataire, 255);
        var suiteMand = Couper(c.Adr2Mandataire, 255);
        var cpMand = Couper(c.CpMandataire, 32);
        var villeMand = Couper(c.VilleMandataire, 255);
        var paysMand = string.IsNullOrWhiteSpace(c.PaysMandataire) ? null : await PaysAsync(geste, c.PaysMandataire, ct);
        if (string.IsNullOrWhiteSpace(civiliteCr) || civiliteCr == "ND") civiliteCr = p.CiviliteCreancier;
        if (string.IsNullOrWhiteSpace(civiliteMand) || civiliteMand == "ND") civiliteMand = p.CiviliteMandataire;

        // ChargerMandataire (CreanceTransitoire.cs:303-330) : son adresse, le mandataire actif de meme nom, sinon un neuf.
        int? idMandataire = null, idAdresseMand = null;
        string? civiliteMandFinale = null;
        if (nomMand.Length > 0)
        {
            if (nomMand.Length > 128)
            {
                Erreur("Mandataire - Nom trop long : " + nomMand);
                nomMand = nomMand[..128];
            }
            // ChargerAdresseMandataire (:336-415) : code postal ET ville.
            int? adresse = null;
            if (cpMand.Length > 0 && villeMand.Length > 0)
            {
                (villeMand, paysMand) = France(villeMand, paysMand);
                var (l, s, vi, cp) = Longueurs("Mandataire", ligneMand, suiteMand, villeMand, cpMand, Erreur);
                villeMand = vi;
                adresse = await AdresseAsync(geste, l.Trim(), cp.Trim(), vi.Trim(), paysMand, s.Trim(), ct);
            }
            (idMandataire, civiliteMandFinale, idAdresseMand) = await MandataireAsync(geste, civiliteMand, nomMand, adresse, ct);
        }

        // ChargerAdresseCreancier (:442-525) : code postal OU ville.
        int? idAdresseCr = null;
        if (cpCr.Length > 0 || villeCr.Length > 0)
        {
            (villeCr, paysCr) = France(villeCr, paysCr);
            var (l, s, vi, cp) = Longueurs("Créancier", ligneCr, suiteCr, villeCr, cpCr, Erreur);
            villeCr = vi;
            idAdresseCr = await AdresseAsync(geste, l.Trim(), cp.Trim(), vi.Trim(), paysCr, s.Trim(), ct);
        }

        v["CRTRA_CIVILITE_CR"] = Nul(civiliteCr);
        v["CRTRA_NOM_CR"] = Nul(c.NomCreancier);
        v["CRTRA_LIGNE_ADRESSE_CR"] = Nul(ligneCr);
        v["CRTRA_SUITE_ADRESSE_CR"] = Nul(suiteCr);
        v["CRTRA_CP_CR"] = Nul(cpCr);
        v["CRTRA_VILLE_CR"] = Nul(villeCr);
        v["CRTRA_REFERENCES_CR"] = Nul(Couper(c.RefCreancier, 32));
        v["CRTRA_PAYS_CR"] = Nul(paysCr);
        v["CRTRA_CIVILITE_MAND"] = civiliteMandFinale;
        v["CRTRA_NOM_MAND"] = Nul(nomMand);
        v["CRTRA_LIGNE_ADRESSE_MAND"] = Nul(ligneMand);
        v["CRTRA_SUITE_ADRESSE_MAND"] = Nul(suiteMand);
        v["CRTRA_CP_MAND"] = Nul(cpMand);
        v["CRTRA_VILLE_MAND"] = Nul(villeMand);
        v["CRTRA_REF_MAND"] = Nul(Couper(c.RefMandataire, 32));
        v["CRTRA_PAYS_MAND"] = Nul(paysMand);
        v["CRTRA_OBSERVATIONS"] = Nul(observations);
        v["CRTRA_NATURE_ERREUR"] = natureErreur;
        v["CRTRA_ID_ADRBS_CR"] = idAdresseCr;
        v["CRTRA_ID_MNDTR"] = idMandataire;
        v["CRTRA_ID_ADRBS_MAND"] = idAdresseMand;

        // Sauve (:534-607) : les troncatures (CollecterLesTroncations), le mandataire sans adresse, le nom de fichier par defaut, le lieu
        // de contestation par defaut, puis les erreurs.
        Erreur(erreurIntegration);
        foreach (var (colonne, libelle, longueur) in Troncations)
            if (v.TryGetValue(colonne, out var x) && x is string t && t.Length > longueur)
            {
                Erreur($"Dépassement pour {libelle} : {t}");
                v[colonne] = t[..longueur];
            }
        if (idMandataire is not null && idAdresseMand is null) Erreur("Mandataire sans adresse!");
        v["CRTRA_NOM_FICHIER"] ??= FichierParDefaut;
        if (c.IsContestation && !string.IsNullOrWhiteSpace(p.LieuContestation)) v["CRTRA_LIEU_CONTEST_CREANCE"] = p.LieuContestation;
        v["CRTRA_ERREUR_INTEGRATION"] = erreurs.Count == 0 ? null : string.Join(" | ", erreurs);
        return await CreationPcV2.InsererPresentesAsync(geste, "v2.CREANCE_TRANSITOIRE", "CRTRA_ID_CRTRA", colonnes, v, ct);
    }

    /// <summary>
    /// ChargerMandataire (CreanceTransitoire.cs:303-330), une fois l'adresse du mandataire faite : le mandataire actif de meme nom (et de
    /// meme adresse), sinon un neuf. Sert a l'import du fichier et a l'integration d'une transitoire qui n'a que les lignes du mandataire
    /// (« nouveau mandataire non sauvegardé », IntegrationCreances.cs:146-150). Rend son id, sa civilite et son adresse.
    /// </summary>
    internal static async Task<(int Id, string? Civilite, int? IdAdresse)> MandataireAsync(GesteEnCours geste, string civilite, string nom, int? adresse,
                                                                                         CancellationToken ct)
    {
        // GetListMandataireActifByNameAndIdAdrbs (Mandataire.cs:401-430), le plus recent d'abord. Sans adresse, la V2 cherche sur
        // l'adresse 0 (la valeur d'un DBInt vide, CreanceTransitoire.cs:320) : la V3 cherche sur le nom seul et cree sans adresse.
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) MNDTR_ID_MNDTR, MNDTR_CIVILITE, MNDTR_ID_ADRBS FROM v2.MANDATAIRE
            WHERE MNDTR_ACTIF = 1 AND MNDTR_NOM = @nom{(adresse is null ? "" : " AND MNDTR_ID_ADRBS = @adr")}
            ORDER BY MNDTR_ID_MNDTR DESC
            """, ct, new SqlParameter("@nom", nom), new SqlParameter("@adr", (object?)adresse ?? DBNull.Value)))
            if (await r.ReadAsync(ct))
                return (r.GetInt32(0), Nul(FormeLigne.Texte(r, "MNDTR_CIVILITE").Trim()), CriteresConsultation.EntierDe(r, "MNDTR_ID_ADRBS"));
        // CreateMandataire, sauve avec la creance (Sauve, :552-566) : actif (DEFAULT de RIG_DEV), un numero source neuf. Sans civilite,
        // la V2 ecrit '' : MNDTR_CIVILITE est NOT NULL (SSDT MANDATAIRE.sql) et DBString.ToSQL rend '' pour une colonne non nullable
        // (DBObject.cs:120). fix-ok: mesure sur la base de dev le 03/12/2026 -- l'import y echouait (erreur SQL 515, NULL refuse).
        var civiliteFinale = string.IsNullOrWhiteSpace(civilite) ? null : civilite;
        var id = await geste.InsererAsync("v2.MANDATAIRE", "MNDTR_ID_MNDTR", new Dictionary<string, object?>
        {
            ["MNDTR_CIVILITE"] = civiliteFinale ?? "", ["MNDTR_NOM"] = nom.Trim(), ["MNDTR_ID_ADRBS"] = adresse,
            ["MNDTR_NUMERO_SOURCE"] = Guid.NewGuid().ToString(), ["MNDTR_ACTIF"] = true,
        }, ct);
        return (id, civiliteFinale, adresse);
    }

    /// <summary>Une ville « … France » : le pays FRA et la ville sans « France » (:343-349, :449-455).</summary>
    internal static (string Ville, string? Pays) France(string ville, string? pays)
    {
        var v = ville.Trim();
        if (!v.EndsWith(" France", StringComparison.OrdinalIgnoreCase)) return (ville, pays);
        return (v.Length > 7 ? v[..^7] : ville, "FRA");
    }

    /// <summary>Les longueurs d'ADRESSE_BASE (:352-367, :458-473) : voie et ville a 70, suite a 255, code postal a 10 ; chaque depassement nomme.</summary>
    private static (string Ligne, string Suite, string Ville, string Cp) Longueurs(string qui, string ligne, string suite, string ville, string cp,
                                                                                    Action<string> erreur)
    {
        if (ligne.Length > 70) { erreur($"Dépassement pour {qui} - Adresse : {ligne}"); ligne = ligne[..70]; }
        if (suite.Length > 255) { erreur($"Dépassement pour {qui} - Adresse Suite : {suite}"); suite = suite[..255]; }
        if (ville.Length > 70) { erreur($"Dépassement pour {qui} - Ville : {ville}"); ville = ville[..70]; }
        if (cp.Length > 10) { erreur($"Dépassement pour {qui} - Code postal : {cp}"); cp = cp[..10]; }
        return (ligne, suite, ville, cp);
    }

    /// <summary>« Créance ignorée le 03/12/2026 à 9h05 par agent » (Refusee, CreanceTransitoire.cs:231-233 : le compte Windows de l'agent).</summary>
    private static string Ignoree(GesteEnCours geste)
    {
        var compte = geste.Agent.CompteWindows;
        compte = compte[(compte.LastIndexOf('\\') + 1)..];
        return string.Format(CultureInfo.GetCultureInfo("fr-FR"), "Créance ignorée le {0:dd/MM/yyyy} à {0:H:mm} par {1}", geste.Maintenant, compte).Replace(':', 'h');
    }

    /// <summary>_StringToDateTime (CreanceFromFile.cs:1093-1098) : la date du poste francais, sinon vide.</summary>
    private static DateTime? DateConvocation(string? s)
        => !string.IsNullOrWhiteSpace(s) && DateTime.TryParse(s, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.None, out var d) ? d : null;

    /// <summary>PAYS.GetPaysByMajusculeSansAccent (PAYS.cs:149-157) : le code du pays ecrit en toutes lettres ; null s'il n'est pas connu.</summary>
    private static async Task<string?> PaysAsync(GesteEnCours geste, string pays, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.PAYS", ct);
        if (!colonnes.Contains("R_PAYS_MAJUSCULE_SANS_ACCENT") || !colonnes.Contains("R_PAYS_VALEUR_NFEAI_EMIS")) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) R_PAYS_VALEUR FROM v2.PAYS WHERE R_PAYS_MAJUSCULE_SANS_ACCENT = @p OR R_PAYS_VALEUR_NFEAI_EMIS = @p
            """, ct, new SqlParameter("@p", SansAccents(pays).ToUpperInvariant()));
        return await r.ReadAsync(ct) ? Nul(FormeLigne.Texte(r, "R_PAYS_VALEUR")) : null;
    }

    private static string SansAccents(string s)
    {
        var d = s.Normalize(System.Text.NormalizationForm.FormD);
        return new string([.. d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]).Normalize(System.Text.NormalizationForm.FormC);
    }

    /// <summary>
    /// AdresseBase.CreateAndInsertAdresseBase(…, Forcer = true) (AdresseBase.cs:202-321, :397-405) : pays vide = FRA ; en France, le code
    /// postal garde ses premiers chiffres ; une adresse identique de la base est reprise (GetAdresseBase, :323-345), sinon elle est creee
    /// (etat info « 1 »).
    /// </summary>
    internal static async Task<int> AdresseAsync(GesteEnCours geste, string voie, string cp, string ville, string? pays, string suite, CancellationToken ct)
    {
        var p = string.IsNullOrEmpty(pays) ? "FRA" : pays;
        if (p == "FRA" && cp.Length > 0) cp = new string([.. cp.TakeWhile(char.IsDigit)]);
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) Id FROM rec.Adresse
            WHERE ISNULL(NomVoie, '') = @voie AND ISNULL(CodePostal, '') = @cp AND ISNULL(Localite, '') = @ville AND ISNULL(Pays, '') = @pays
              AND ISNULL(SuiteAdresse, '') = @suite AND NumeroVoie IS NULL AND ComplementNumero IS NULL AND TypeVoie IS NULL AND PreAdresse IS NULL
              AND BoitePostale IS NULL AND Cedex IS NULL AND TypeSpecial IS NULL AND ValeurSpecial IS NULL
            ORDER BY Id
            """, ct, new SqlParameter("@voie", voie), new SqlParameter("@cp", cp), new SqlParameter("@ville", ville), new SqlParameter("@pays", p),
                     new SqlParameter("@suite", suite)))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return await geste.InsererAsync("rec.Adresse", "Id", new Dictionary<string, object?>
        {
            ["NomVoie"] = Nul(voie), ["CodePostal"] = Nul(cp), ["Localite"] = Nul(ville), ["Pays"] = p, ["SuiteAdresse"] = Nul(suite), ["EtatInfo"] = "1",
        }, ct);
    }

    /// <summary>
    /// Le n° de PC au format du greffe : Numerotation._FormaterNumeroMetier(n°, « IN ('JPC','JPCEX') ») puis Numero.GetNumero ; null si
    /// aucune structure ne le reconnait ou si son annee est avant 1953 (1800 a Papeete), comme la V2. Une annee illisible leve, comme
    /// int.Parse dans la V2 (Numero.cs:162) : tout le fichier est refuse.
    /// </summary>
    private static async Task<string?> NumeroPcAsync(GesteEnCours geste, string saisie, bool papeete, CancellationToken ct)
    {
        // Les structures JPC/JPCEX : NUMERO_METIER de la V2, sinon num.Compteur, sa reprise dans la base V3 (NUM-001, NUM-005 : memes
        // colonnes) -- mesure sur la base de dev le 03/12/2026 : v2.NUMERO_METIER n'y a aucune ligne JPC, le n° « 2023RJ21 » restait tel quel.
        var structures = new List<(string Structure, int Annee, string Lettre, int Chrono, string Separateur)>();
        async Task LireStructures(string sql)
        {
            await using var r = await geste.LireAsync(sql, ct);
            while (await r.ReadAsync(ct))
                structures.Add((FormeLigne.Texte(r, "Structure"), CriteresConsultation.EntierDe(r, "CodageAnnee") ?? 0, FormeLigne.Texte(r, "Lettre"),
                    CriteresConsultation.EntierDe(r, "TailleChrono") ?? 0, FormeLigne.Texte(r, "Separateur")));
        }
        if ((await EditionsV2.ColonnesAsync(geste, "v2.NUMERO_METIER", ct)).Count > 0)
            await LireStructures("""
                SELECT DISTINCT NMMTR_STRUCTURE_NUMERO AS Structure, NMMTR_CODAGE_ANNEE AS CodageAnnee, NMMTR_LETTRE_CATEGORIE AS Lettre,
                       NMMTR_TAILLE_CHRONO AS TailleChrono, NMMTR_SEPARATEUR AS Separateur
                FROM v2.NUMERO_METIER WHERE NMMTR_TYPE_METIER IN ('JPC', 'JPCEX')
                """);
        if (structures.Count == 0 && (await EditionsV2.ColonnesAsync(geste, "num.Compteur", ct)).Count > 0)
            await LireStructures("""
                SELECT DISTINCT Structure, CodageAnnee, Lettre, TailleChrono, Separateur FROM num.Compteur WHERE Type IN ('JPC', 'JPCEX')
                """);
        var texte = saisie.ToUpperInvariant();
        string? formate = null;
        foreach (var (structure, codageAnnee, lettre, tailleChrono, separateur) in structures)
        {
            var motif = "^" + string.Concat(structure.Select(ch => ch switch
            {
                'S' => "(" + separateur + ")", 'A' => @"([\d]{0," + codageAnnee + "})", 'C' => @"([\d]{1," + tailleChrono + "})", 'G' => @"([\d]{4})",
                'K' => "(.)", 'L' => "(" + lettre + "){1}", 'Q' => @"([\d]{3})", _ => "(" + ch + ")",
            })) + "$";
            var m = Regex.Match(texte, motif);
            if (!m.Success || m.Groups.Count != structure.Length + 1) continue;
            string annee = "", chrono = "", greffe = "", k = "", quantieme = "";
            for (var i = 0; i < structure.Length; i++)
                switch (structure[i])
                {
                    case 'A': annee = m.Groups[i + 1].Value; break;
                    case 'C': chrono = m.Groups[i + 1].Value; break;
                    case 'G': greffe = m.Groups[i + 1].Value; break;
                    case 'K': k = m.Groups[i + 1].Value; break;
                    case 'Q': quantieme = m.Groups[i + 1].Value; break;
                }
            var y = geste.Maintenant.Year;
            var an = annee.Length == 0 ? y : int.Parse(annee, CultureInfo.InvariantCulture);
            if (annee.Length > 0 && an < 100) an += (y / 100 - (an > y % 100 ? 1 : 0)) * 100;
            var modulo = 10;
            for (var i = 0; i < codageAnnee; i++) modulo *= 10;
            an %= modulo;
            var numeroChrono = int.Parse("0" + chrono, CultureInfo.InvariantCulture);
            var numeroQuantieme = int.Parse("0" + quantieme, CultureInfo.InvariantCulture);
            formate = string.Concat(structure.Select(ch => ch switch
            {
                'S' => separateur, 'A' => an.ToString("D" + codageAnnee, CultureInfo.InvariantCulture),
                'C' => numeroChrono.ToString("D" + tailleChrono, CultureInfo.InvariantCulture), 'G' => greffe, 'K' => k, 'L' => lettre,
                'Q' => numeroQuantieme.ToString("D3", CultureInfo.InvariantCulture), _ => ch.ToString(),
            }));
            break;
        }
        if (formate is null) return null;
        var g = Regex.Match(formate, "([0-9]*)([A-Z]*)([0-9]*)");
        if (!int.TryParse(g.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var anneeNumero))
            throw new FichiersCreancesV2.FichierIllisible("Le format de la chaîne d'entrée est incorrect.");
        return anneeNumero < (papeete ? 1800 : 1953) ? null : formate;
    }

    /// <summary>Une ligne de la grille des fichiers de RIG v2 (CreanceTransitoireStat.GetFileList, CreanceTransitoireStat.cs:146-174).</summary>
    internal sealed record Statistique(DateTime DateIntegration, string NumPc, int Admissions, int Contestations, int DefautsReponse, int Total)
    {
        public string Texte => $"PC {(NumPc.Length > 0 ? NumPc : "non renseignée")}, intégré le {DateIntegration:dd/MM/yyyy} : {Admissions} admission{S(Admissions)}, " +
                              $"{Contestations} contestation{S(Contestations)}, {DefautsReponse} défaut{S(DefautsReponse)} de réponse, total {Total}";
    }

    /// <summary>Les statistiques du fichier <paramref name="nom"/> : la requete de GetFileList restreinte a ce fichier.</summary>
    internal static async Task<List<Statistique>> StatistiquesAsync(GesteEnCours geste, string nom, CancellationToken ct)
    {
        var lignes = new List<Statistique>();
        await using var r = await geste.LireAsync("""
            SELECT CONVERT(date, CRTRA_DATE_CREATION) AS DateIntegration, ISNULL(CRTRA_NUM_PC, '') AS NumPC,
                   SUM(CASE WHEN CRTRA_CREANCE_IS_CONTESTE <> 1 THEN 1 ELSE 0 END) AS NbAdmissions,
                   SUM(CASE WHEN CRTRA_CREANCE_IS_CONTESTE = 1 THEN 1 ELSE 0 END) AS NbContestations,
                   SUM(CASE WHEN CRTRA_DEFAUT_REPONSE = 1 THEN 1 ELSE 0 END) AS NbDefauts, COUNT(*) AS NbTotal
            FROM v2.CREANCE_TRANSITOIRE
            WHERE CRTRA_DATE_INSERTION_RIG IS NULL AND CRTRA_NOM_FICHIER = @n
            GROUP BY CONVERT(date, CRTRA_DATE_CREATION), ISNULL(CRTRA_NUM_PC, '')
            ORDER BY DateIntegration DESC, NumPC
            """, ct, new SqlParameter("@n", nom));
        while (await r.ReadAsync(ct))
            lignes.Add(new Statistique(r.GetDateTime(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5)));
        return lignes;
    }

    /// <summary>« Supprimer le fichier » des creances cochees : chaque fichier (nom, PC, jour d'import) a ses creances en attente ignorees
    /// (OPE_INTEGRER_INTEGCREANCE.cs:398-424).</summary>
    internal static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, IReadOnlyList<int> ids, CancellationToken ct)
    {
        var fichiers = new List<(string Nom, string Pc, DateTime Jour)>();
        foreach (var id in ids)
        {
            await using var r = await geste.LireAsync("""
                SELECT ISNULL(CRTRA_NOM_FICHIER, '') AS Nom, ISNULL(CRTRA_NUM_PC, '') AS Pc, CONVERT(date, CRTRA_DATE_CREATION) AS Jour
                FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = @id AND CRTRA_DATE_INSERTION_RIG IS NULL
                """, ct, new SqlParameter("@id", id));
            if (await r.ReadAsync(ct) && !fichiers.Contains((r.GetString(0), r.GetString(1), r.GetDateTime(2))))
                fichiers.Add((r.GetString(0), r.GetString(1), r.GetDateTime(2)));
        }
        if (fichiers.Count == 0) return IssueGeste.Refuser("Aucune créance cochée n'attend son intégration : aucun fichier n'est supprimé.");
        var motif = Ignoree(geste);
        var traces = new List<TraceGeste>();
        var textes = new List<string>();
        foreach (var (nom, pc, jour) in fichiers)
        {
            var n = await geste.EcrireAsync("""
                UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_NATURE_ERREUR = @motif, CRTRA_DATE_INSERTION_RIG = @maintenant
                WHERE CRTRA_DATE_INSERTION_RIG IS NULL AND ISNULL(CRTRA_NOM_FICHIER, '') = @nom AND ISNULL(CRTRA_NUM_PC, '') = @pc
                  AND CONVERT(date, CRTRA_DATE_CREATION) = @jour
                """, ct, new SqlParameter("@motif", motif), new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@nom", nom),
                new SqlParameter("@pc", pc), new SqlParameter("@jour", jour));
            textes.Add($"« {nom} » (PC {(pc.Length > 0 ? pc : "non renseignée")}, intégré le {jour:dd/MM/yyyy}) : {n} créance{S(n)} ignorée{S(n)}");
            traces.Add(new TraceGeste("affaire", $"le fichier de créances « {nom} »", null, "a modifie", new { Fichier = nom, Pc = pc, Jour = jour, EnAttente = n },
                new { Erreur = motif, Ignorees = n }));
        }
        return IssueGeste.Ecrit($"Fichier{S(fichiers.Count)} supprimé{S(fichiers.Count)} : {string.Join(" ; ", textes)}.",
            [.. ids.Select(i => i.ToString(CultureInfo.InvariantCulture))], [.. traces]);
    }
}
