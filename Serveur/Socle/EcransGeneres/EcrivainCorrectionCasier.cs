using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Correction du casier judiciaire » (PROC_CJRECT) : « Valider » ecrit le casier corrige et valide sa demande CJRECT, comme le processus
/// VB6 de RIG v2. Mode d'emploi : EcrivainEcran.cs ; la liste des rejets : LecteurCorrectionCasier.cs. Par lot (une ligne par casier, les
/// champs communs saisis une fois) : le meme ecrivain, ligne par ligne. Lot 14 du plan-0b5d53ce (04/12/2026, conv-2360).
///
/// SOURCE (ancien RIG) : le modele du processus CJRECT (MODELE_PROCESSUS 1000 de RIG_DEV, MDPRC_LIBELLE « Corriger le casier
/// judiciaire », lu le 04/12/2026 : ADAPTATEUR_ETAPE, ADAPTATEUR_OPERATION, ADAPTATEUR_ULT) et ses ULT VB6
/// (Source\VB6\Bin Ult) : E_CJN (OCSEQ_CJ, IDSELCAS : E_CJN_ENT, E_CJN_NUM, E_CJN_RECH ; ECJN_SOM ; CJN_OK), XCASIERJUD (36 ULT,
/// table de sortie CASIER_JUDICIAIRE), XCASIERFIN (1CC_CNAISS). Ticket Azure DevOps #215 (AmitelGTC, projet RIG -- System.TeamProject
/// « RIG », zone RIG\RCS, lu par az boards le 04/12/2026 ; la demande du lot le disait NeoRIG --, « [CJRECT] Ajouter une table mairie pour
/// l'envoi des demandes d'extrait d'acte de naissance », ouvert). Les .cls cites : Source\VB6\Bin Ult\ULT_EHEURTIER\ULT_EHEURTIER_SURV, sauf
/// ULT_GERNAISS.cls (Source\VB6\Bin Ult\ULT_CPETIOT).
/// fix-ok: forme seulement (04/12/2026, objection du controle final) -- les .cls VB6 etaient cites sans ligne et le projet du ticket mis en
/// doute : lignes relues dans les fichiers, projet lu par az boards (System.TeamProject = RIG) ; aucun code de ce fichier ne change.
///
/// CONTROLES, tous joues avant d'ecrire, chacun sur son champ en rouge (lot 1) -- un champ vide garde la valeur du casier (le lot ne
/// saisit que ce qui change ; « Verifier » en quittant l'etape 1 pose ces valeurs dans les champs, ResultatGeste.Propositions) :
///   1. le casier : numero obligatoire, au format de E_CJN_NUM (LecteurCorrectionCasier.NumeroCasier), et un casier de ce numero
///      (ULT_E_CJN_NUM.cls:47 : SELECT CSRJD_ID_CSRJD FROM CASIER_JUDICIAIRE WHERE CSRJD_NUM_CHRONO = ...) ;
///   2. sexe, patronyme et prenoms de l'etat civil obligatoires (ADPUL_OBLIGATOIRE 1 de leurs ULT 1CD03, 1AP11, 1AP13), le sexe dans la liste
///      de l'ULT (« F » Feminin, « M » Masculin, ADPUL_REQUETE_SQL) ;
///   3. la naissance obligatoire (ULT_GERNAISS.cls:23 et :123-130 : « si casier judiciaire, les infos sont obligatoires », la case #CJN du
///      XCASIERJUD) : le pays ; en France la date, le lieu et le departement ; a l'etranger le lieu, et la date ou, sans elle et la case
///      « Date non controlee » cochee, la date non controlee (le departement est vide, comme GERNAISS le vide) ; l'arrondissement saisi
///      entre 1 et 20 (ULT 1LI02 : « si ville de Lyon Paris Marseille avec controle > 0 et < 21 ») ; le pays connu de PAYS (ULT G1ADR21) ;
///   4. le registre et l'etat du casier obligatoires (1CD03 « Registre », 1CD01 « Etat Casier », ADPUL_OBLIGATOIRE 1), dans leurs listes ;
///   5. CONTROLES A LA PLACE DE L'AGENT : ce que le casier judiciaire national rejette (CODE_REJET de RIG_DEV, ses libelles au mot pres) --
///      12 « nom patronymique alphabetique », 14 « prenoms alphabetiques », 33 « nom d'usage alphabetique », 49 a 52 noms et prenoms des
///      parents alphabetiques, 22 « ville etrangere alphabetique », 25 « date naissance posterieure a date jour », 34 « code insee
///      naissance inconnu » (un lieu francais sans commune : le code « 00000 » que 0GCOMINSEE enverrait) ;
///   6. la demande d'acte de naissance a la mairie (XCASIERFIN, ULT 1CC_CNAISS, son edition CJRECTCOUR « Demande de certificat de
///      naissance » du tableau 406) : refusee en rouge, voir NON REPRIS.
/// CE QUI S'ECRIT (ULT 4ECS « maj table par : Ecrasement simple » de la table CASIER_JUDICIAIRE) :
///   - v2.CASIER_JUDICIAIRE : les champs de la correction ; CSRJD_COM_INSEE recalcule comme l'ULT 0GCOMINSEE (ULT_0GCOMINSEE.cls:51-116, Postvalidation : la commune
///      de COMMUNE au nom normalise -- majuscules, « - » et « ' » en blanc --, au debut de code postal du departement et a l'arrondissement
///      saisi ; sinon « ST » en « SAINT », sans arrondissement ; sinon le seul nom ; « 00000 » a l'etranger ou introuvable ; 2A et 2B en
///      20) ; CSRJD_ETAT_CJN : « 0 » (a envoyer par la poste) quand l'etat est vide ou « 1 » et que la commune de naissance est traitee
///      par courrier (ULT 0CJNPOSTE, ULT_0CJNPOSTE.cls:44-59 : R_COMMUNE_CJN_COURRIER de la commune du lieu dont LEFT(code postal, 3) = le departement, au mot pres
///      de sa requete) ;
///   - v2.DEMANDE : la demande CJRECT validee (MDETP_SI_VALIDER), avec son affaire (CreationV2.CreerDemandeAsync) ; DMND_ID_AUTRE = le
///      casier (ULT_E_CJN_ENT.cls:33 : UPDATE DEMANDE SET DMND_ID_AUTRE = l'Id du casier), DMND_NUM_INDICATIF = son numero,
///      DMND_NOM = « PATRONYME Prenoms ne(e) NOM D'USAGE » (les 8 892 demandes CJRECT de RIG_DEV, lues le 04/12/2026 : « LELONG Aude
///      Christine Blandine nee DUBRULLE ») ; l'arrivee, la categorie et la ligne du rapport general (CreationV2.EnregistrerDemandeAsync).
/// Trace : famille « dossier », « a modifie », les champs avant et apres.
/// NON REPRIS (nomme) : la demande d'acte de naissance a la mairie -- l'edition CJRECTCOUR du moteur VB6 (son tableau d'editions, ses
/// LIGNE_EDITION) n'est pas reecrite par la V3, et son destinataire n'existe pas dans RIG v2 (ticket #215 : la table des mairies est a
/// creer) ; aucune n'a ete produite dans RIG_DEV (0 demande d'edition sur 8 892 demandes CJRECT). La case cochee est refusee en rouge.
/// </summary>
internal sealed partial class EcrivainCorrectionCasier : IEcrivainEcran
{
    public string Procedure => "PROC_CJRECT";

    public string Ecran => "Correction du casier judiciaire";

    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];

    // Les etapes et les champs du descripteur (Pont/EcransGeneres/Surveillances.cs), au mot pres.
    internal const string EtapeCasier = "Casier", EtapeIdentite = "Identité", EtapeNaissance = "Naissance", EtapeFiliation = "Filiation",
        EtapeCasierJudiciaire = "Casier judiciaire", EtapeCourriers = "Courriers";
    internal const string ChampNumero = "Numéro de casier", ChampSexe = "Sexe", ChampPatronyme = "Patronyme", ChampPrenoms = "Prénoms de l'état civil",
        ChampUsage = "Nom d'usage", ChampDate = "Date de naissance", ChampCaseNc = "Date non contrôlée", ChampDateNc = "Date de naissance non contrôlée",
        ChampLieu = "Lieu de naissance", ChampArrondissement = "Arrondissement de naissance", ChampDepartement = "Département de naissance",
        ChampPays = "Pays de naissance", ChampNomPere = "Nom du père", ChampPrenomsPere = "Prénoms du père", ChampNomMere = "Nom de la mère",
        ChampPrenomsMere = "Prénoms de la mère", ChampRegistre = "Registre", ChampEtat = "État du casier",
        ChampActeNaissance = "Demande d'acte de naissance à la mairie";

    /// <summary>Le sexe (liste de l'ULT 1CD03 « sexe », ADPUL_REQUETE_SQL) : libelle de l'ecran -> code ecrit.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Sexes = new Dictionary<string, string>(StringComparer.Ordinal)
    { ["Masculin"] = "M", ["Féminin"] = "F" };

    /// <summary>Le registre (liste de l'ULT 1CD03 « Registre ») : libelle -> CSRJD_CODE_MOTIF.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Registres = new Dictionary<string, string>(StringComparer.Ordinal)
    { [LecteurCorrectionCasier.Rcs] = "IRC", [LecteurCorrectionCasier.AgentCommercial] = "IRAC" };

    /// <summary>L'etat du casier (domaine ETAT_CJN de RIG_DEV, R_ETATCJN_LIBELLE_ECRAN lu le 04/12/2026) : libelle -> CSRJD_ETAT_CJN.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Etats = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["à envoyer par la poste"] = "0", ["à envoyer CJN"] = "1", ["rejet casier (à corriger)"] = "2", ["à communiquer juge"] = "3",
        ["consulter parquet"] = "4", ["régularisation en cours"] = "5", ["modification en cours"] = "6", ["radiation en cours"] = "7",
        ["pas de casier"] = "8", ["terminer, à archiver"] = "9",
    };

    // Les libelles de CODE_REJET de RIG_DEV (lus le 04/12/2026), au mot pres : ce que le casier national rejette.
    internal const string RejetPatronyme = "nom patronymique alphabétique", RejetPrenoms = "prénoms alphabétiques",
        RejetUsage = "nom d'usage alphabétique", RejetNomPere = "nom père alphabétique", RejetPrenomPere = "prénom père alphabétique",
        RejetNomMere = "nom mère alphabétique", RejetPrenomMere = "prénom mère alphabétique", RejetVille = "ville étrangère alphabétique",
        RejetDateFuture = "date naissance postérieure à date jour", RejetInsee = "code insee naissance inconnu", RejetPays = "code pays inconnu";

    internal const string NumeroIllisible = "Le numéro de casier se saisit AAAACJnnnnn, ou son seul numéro d'ordre (cinq chiffres au plus).";
    internal const string ArrondissementHors = "L'arrondissement de naissance se saisit entre 1 et 20.";
    internal const string ActeNonRepris = "La demande d'acte de naissance à la mairie n'est pas encore reprise par RIG v3 (ticket 215 : RIG v2 n'a pas la table des mairies pour son destinataire) : décochez la case.";

    internal static string Introuvable(string numero) => $"Aucun casier ne porte le numéro {numero}.";

    private const string CasierSql = """
        SELECT CSRJD_ID_CSRJD, CSRJD_NUM_CHRONO, CSRJD_SEXE, CSRJD_PATRONYME, CSRJD_PRENOMS_ETAT_CIVIL, CSRJD_NOM_USAGE, CSRJD_DATE_NAISSANCE,
               CSRJD_DATE_NAISSANCE_NC, CSRJD_LIEU_NAISSANCE, CSRJD_ARROND_NAISSANCE, CSRJD_DEPARTEMENT_NAISS, CSRJD_PAYS, CSRJD_NOM_PERE,
               CSRJD_PRENOMS_PERE, CSRJD_NOM_MERE, CSRJD_PRENOMS_MERE, CSRJD_CODE_MOTIF, CSRJD_ETAT_CJN, CSRJD_COM_INSEE
        FROM v2.CASIER_JUDICIAIRE WITH (UPDLOCK, HOLDLOCK) WHERE CSRJD_NUM_CHRONO = @n
        """;

    // Les valeurs du casier par champ de l'ecran (etape, libelle, colonne).
    private static readonly (string Etape, string Champ, string Colonne)[] Correspondances =
    [
        (EtapeIdentite, ChampSexe, "CSRJD_SEXE"), (EtapeIdentite, ChampPatronyme, "CSRJD_PATRONYME"), (EtapeIdentite, ChampPrenoms, "CSRJD_PRENOMS_ETAT_CIVIL"),
        (EtapeIdentite, ChampUsage, "CSRJD_NOM_USAGE"), (EtapeNaissance, ChampDate, "CSRJD_DATE_NAISSANCE"), (EtapeNaissance, ChampDateNc, "CSRJD_DATE_NAISSANCE_NC"),
        (EtapeNaissance, ChampLieu, "CSRJD_LIEU_NAISSANCE"), (EtapeNaissance, ChampArrondissement, "CSRJD_ARROND_NAISSANCE"),
        (EtapeNaissance, ChampDepartement, "CSRJD_DEPARTEMENT_NAISS"), (EtapeNaissance, ChampPays, "CSRJD_PAYS"),
        (EtapeFiliation, ChampNomPere, "CSRJD_NOM_PERE"), (EtapeFiliation, ChampPrenomsPere, "CSRJD_PRENOMS_PERE"),
        (EtapeFiliation, ChampNomMere, "CSRJD_NOM_MERE"), (EtapeFiliation, ChampPrenomsMere, "CSRJD_PRENOMS_MERE"),
        (EtapeCasierJudiciaire, ChampRegistre, "CSRJD_CODE_MOTIF"), (EtapeCasierJudiciaire, ChampEtat, "CSRJD_ETAT_CJN"),
    ];

    public async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string etape, string champ) => CreationV2.Saisi(geste, etape, champ);

        // 1. Le casier.
        var saisi = S(EtapeCasier, ChampNumero);
        if (saisi.Length == 0)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeCasier, ChampNumero, CreationV2.Obligatoire(ChampNumero)));
        if (LecteurCorrectionCasier.NumeroCasier(saisi, geste.Maintenant) is not { } numero)
            return IssueGeste.Refuser(IssueGeste.Champ(EtapeCasier, ChampNumero, NumeroIllisible));
        var casier = new Dictionary<string, object?>(StringComparer.Ordinal);
        await using (var r = await geste.LireAsync(CasierSql, ct, new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct))
            {
                await r.CloseAsync();
                return IssueGeste.Refuser(IssueGeste.Champ(EtapeCasier, ChampNumero, Introuvable(numero)));
            }
            for (var i = 0; i < r.FieldCount; i++) casier[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        }
        var idCasier = Convert.ToInt32(casier["CSRJD_ID_CSRJD"], CultureInfo.InvariantCulture);

        // Les valeurs du casier, telles que l'ecran les montre (propositions), et les valeurs retenues (saisie, sinon le casier).
        string Actuelle(string colonne) => casier[colonne] switch
        {
            null => "",
            DateTime d => FormeLigne.DateFiche(d),
            var v => Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim() ?? "",
        };
        string Montree(string champ, string colonne) => champ switch
        {
            ChampSexe => Sexes.FirstOrDefault(x => x.Value == Actuelle(colonne)).Key ?? Actuelle(colonne),
            ChampRegistre => Registres.FirstOrDefault(x => x.Value == Actuelle(colonne)).Key ?? "",
            ChampEtat => Etats.FirstOrDefault(x => x.Value == Actuelle(colonne)).Key ?? "",
            _ => Actuelle(colonne),
        };
        var propositions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (etape, champ, colonne) in Correspondances)
            if (S(etape, champ).Length == 0 && Montree(champ, colonne) is { Length: > 0 } montree)
            {
                propositions[GesteEcran.Cle(etape, champ)] = montree;
                geste.Proposer(etape, champ, montree);
            }
        string V(string etape, string champ) => S(etape, champ) is { Length: > 0 } s ? s : propositions.GetValueOrDefault(GesteEcran.Cle(etape, champ), "");

        // 2 a 6. Les controles, chacun sur son champ.
        var erreurs = new List<ChampEnErreur>();
        void Erreur(string etape, string champ, string message) => erreurs.Add(IssueGeste.Champ(etape, champ, message));
        void Alphabetique(string etape, string champ, string rejet)
        {
            if (V(etape, champ) is { Length: > 0 } v && !Alphabet().IsMatch(v)) Erreur(etape, champ, rejet);
        }

        var sexeSaisi = V(EtapeIdentite, ChampSexe);
        var sexe = Sexes.TryGetValue(sexeSaisi, out var code) ? code : sexeSaisi is "M" or "F" ? sexeSaisi : null;
        if (sexeSaisi.Length == 0) Erreur(EtapeIdentite, ChampSexe, CreationV2.Obligatoire(ChampSexe));
        else if (sexe is null) Erreur(EtapeIdentite, ChampSexe, "sexe 'M' ou 'F'");
        if (V(EtapeIdentite, ChampPatronyme).Length == 0) Erreur(EtapeIdentite, ChampPatronyme, CreationV2.Obligatoire(ChampPatronyme));
        Alphabetique(EtapeIdentite, ChampPatronyme, RejetPatronyme);
        if (V(EtapeIdentite, ChampPrenoms).Length == 0) Erreur(EtapeIdentite, ChampPrenoms, CreationV2.Obligatoire(ChampPrenoms));
        Alphabetique(EtapeIdentite, ChampPrenoms, RejetPrenoms);
        Alphabetique(EtapeIdentite, ChampUsage, RejetUsage);

        var pays = V(EtapeNaissance, ChampPays).ToUpperInvariant();
        var france = pays.Length == 0 || pays == "FRA";
        var dateSaisie = V(EtapeNaissance, ChampDate);
        var date = CreationV2.Date(dateSaisie);
        var lieu = V(EtapeNaissance, ChampLieu);
        var departement = france ? V(EtapeNaissance, ChampDepartement) : "";
        var arrondissement = V(EtapeNaissance, ChampArrondissement);
        var dateNc = V(EtapeNaissance, ChampDateNc);
        var caseNc = S(EtapeNaissance, ChampCaseNc) is "true" or "1" or "oui" or "Oui" || (dateSaisie.Length == 0 && dateNc.Length > 0);
        if (pays.Length == 0) Erreur(EtapeNaissance, ChampPays, CreationV2.Obligatoire(ChampPays));
        else if (!await ExisteAsync(geste, "SELECT COUNT(*) FROM v2.PAYS WHERE R_PAYS_VALEUR = @v", pays, ct)) Erreur(EtapeNaissance, ChampPays, RejetPays);
        if (dateSaisie.Length > 0 && date is null) Erreur(EtapeNaissance, ChampDate, "format date de naissance");
        else if (date > geste.Maintenant.Date) Erreur(EtapeNaissance, ChampDate, RejetDateFuture);
        else if (date is null && (france || !caseNc)) Erreur(EtapeNaissance, ChampDate, CreationV2.Obligatoire(ChampDate));
        else if (date is null && dateNc.Length == 0) Erreur(EtapeNaissance, ChampDateNc, CreationV2.Obligatoire(ChampDateNc));
        if (lieu.Length == 0) Erreur(EtapeNaissance, ChampLieu, CreationV2.Obligatoire(ChampLieu));
        else if (!france && !Alphabet().IsMatch(lieu)) Erreur(EtapeNaissance, ChampLieu, RejetVille);
        if (france && departement.Length == 0) Erreur(EtapeNaissance, ChampDepartement, CreationV2.Obligatoire(ChampDepartement));
        var arrondissementLu = arrondissement.Length == 0
            || (int.TryParse(arrondissement, NumberStyles.None, CultureInfo.InvariantCulture, out var arr) && arr is >= 1 and <= 20);
        if (!arrondissementLu) Erreur(EtapeNaissance, ChampArrondissement, ArrondissementHors);

        Alphabetique(EtapeFiliation, ChampNomPere, RejetNomPere);
        Alphabetique(EtapeFiliation, ChampPrenomsPere, RejetPrenomPere);
        Alphabetique(EtapeFiliation, ChampNomMere, RejetNomMere);
        Alphabetique(EtapeFiliation, ChampPrenomsMere, RejetPrenomMere);

        var registreSaisi = V(EtapeCasierJudiciaire, ChampRegistre);
        if (registreSaisi.Length == 0) Erreur(EtapeCasierJudiciaire, ChampRegistre, CreationV2.Obligatoire(ChampRegistre));
        else if (!Registres.ContainsKey(registreSaisi)) Erreur(EtapeCasierJudiciaire, ChampRegistre, $"« {registreSaisi} » n'est pas un registre du casier.");
        var etatSaisi = V(EtapeCasierJudiciaire, ChampEtat);
        if (etatSaisi.Length == 0) Erreur(EtapeCasierJudiciaire, ChampEtat, CreationV2.Obligatoire(ChampEtat));
        else if (!Etats.ContainsKey(etatSaisi)) Erreur(EtapeCasierJudiciaire, ChampEtat, $"« {etatSaisi} » n'est pas un état du casier.");

        if (S(EtapeCourriers, ChampActeNaissance) is "true" or "1" or "oui" or "Oui") Erreur(EtapeCourriers, ChampActeNaissance, ActeNonRepris);

        // Le code INSEE (0GCOMINSEE) : un lieu francais introuvable est rejete par le casier national (34). Il ne se cherche qu'avec un
        // lieu, un departement et un arrondissement lisibles (sinon leur champ est deja en rouge).
        // fix-ok: fichier neuf du lot 14 (retouches de construction) -- 0GCOMINSEE filtre la commune sur l'arrondissement saisi
        // (R_COMMUNE_ARRONDISSEMENT = Format(arr, "00")) : un arrondissement hors 1-20 ne trouve aucune commune et mettait aussi le lieu
        // en rouge (34) pour une seule faute (casier 1400107 de PROC_CJRECT.sql, LYON arrondissement 25).
        var lieuComplet = france && lieu.Length > 0 && departement.Length > 0 && arrondissementLu;
        var insee = lieuComplet ? await InseeAsync(geste, lieu, departement, arrondissement, ct) : "00000";
        if (lieuComplet && insee == "00000") Erreur(EtapeNaissance, ChampLieu, RejetInsee);

        if (erreurs.Count > 0) return (IssueGeste.Refus)IssueGeste.Refuser([.. erreurs]) with { Propositions = propositions };

        // L'etat : « a envoyer par la poste » pour une commune traitee par courrier (0CJNPOSTE).
        var etat = Etats[etatSaisi];
        var parPoste = (etat is "1") && lieu.Length > 0 && await CourrierAsync(geste, lieu, departement, ct);
        if (parPoste) etat = "0";

        var apres = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["CSRJD_SEXE"] = sexe, ["CSRJD_PATRONYME"] = V(EtapeIdentite, ChampPatronyme), ["CSRJD_PRENOMS_ETAT_CIVIL"] = V(EtapeIdentite, ChampPrenoms),
            ["CSRJD_NOM_USAGE"] = Nul(V(EtapeIdentite, ChampUsage)), ["CSRJD_DATE_NAISSANCE"] = date,
            ["CSRJD_DATE_NAISSANCE_NC"] = date is null ? Nul(dateNc) : casier["CSRJD_DATE_NAISSANCE_NC"],
            ["CSRJD_LIEU_NAISSANCE"] = lieu, ["CSRJD_ARROND_NAISSANCE"] = Nul(arrondissement.Length > 0 ? int.Parse(arrondissement, CultureInfo.InvariantCulture).ToString("00", CultureInfo.InvariantCulture) : ""),
            ["CSRJD_DEPARTEMENT_NAISS"] = Nul(departement), ["CSRJD_PAYS"] = pays, ["CSRJD_COM_INSEE"] = insee,
            ["CSRJD_NOM_PERE"] = Nul(V(EtapeFiliation, ChampNomPere)), ["CSRJD_PRENOMS_PERE"] = Nul(V(EtapeFiliation, ChampPrenomsPere)),
            ["CSRJD_NOM_MERE"] = Nul(V(EtapeFiliation, ChampNomMere)), ["CSRJD_PRENOMS_MERE"] = Nul(V(EtapeFiliation, ChampPrenomsMere)),
            ["CSRJD_CODE_MOTIF"] = Registres[registreSaisi], ["CSRJD_ETAT_CJN"] = etat,
        };
        var parametres = apres.Select(p => new SqlParameter("@" + p.Key, p.Value ?? DBNull.Value)).Append(new SqlParameter("@id", idCasier)).ToArray();
        await geste.EcrireAsync($"UPDATE v2.CASIER_JUDICIAIRE SET {string.Join(", ", apres.Keys.Select(c => $"{c} = @{c}"))} WHERE CSRJD_ID_CSRJD = @id",
                                ct, parametres);

        // La demande CJRECT validee, son affaire, son arrivee et sa ligne du rapport general.
        // fix-ok: lot 18 (plan-0b5d53ce) -- cause mesuree par grep : la demande CJRECT creee ici posait son arrivee par un appel explicite apres
        // la mise a jour ; CreerDemandeAvecArriveeAsync la pose a la creation, dans le meme geste (CreationV2.cs:386).
        var (demande, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, "CJRECT", "V", ct);
        if (demande is null) return IssueGeste.Refuser(refus ?? "Numérotation DMD : aucun numéro donné. Rien n'est enregistré.");
        var usage = V(EtapeIdentite, ChampUsage);
        var nom = $"{V(EtapeIdentite, ChampPatronyme)} {V(EtapeIdentite, ChampPrenoms)}" + (usage.Length > 0 ? $" {(sexe == "F" ? "née" : "né")} {usage}" : "");
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = LEFT(@nom, 255), DMND_NUM_INDICATIF = LEFT(@numero, 14), DMND_ID_AUTRE = @casier, DMND_DATE_VALIDATION = @quand
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", nom), new SqlParameter("@numero", numero), new SqlParameter("@casier", idCasier),
            new SqlParameter("@quand", geste.Maintenant), new SqlParameter("@id", demande.Id));

        var avant = Correspondances.ToDictionary(c => c.Colonne, c => Actuelle(c.Colonne));
        var changes = apres.Where(p => (p.Value is DateTime d ? FormeLigne.DateFiche(d) : Convert.ToString(p.Value, CultureInfo.InvariantCulture) ?? "")
                                       != (casier.TryGetValue(p.Key, out var a) ? a is DateTime da ? FormeLigne.DateFiche(da) : Convert.ToString(a, CultureInfo.InvariantCulture)?.Trim() ?? "" : ""))
                           .Select(p => p.Key).ToList();
        var etatLibelle = Etats.First(x => x.Value == etat).Key;
        var message = $"Casier {numero} corrigé (demande {demande.Numero}) : état « {etatLibelle} »"
                      + (parPoste ? ", la commune de naissance étant traitée par courrier par le casier national" : "")
                      + (changes.Count == 0 ? " ; aucune valeur changée." : $" ; {changes.Count} valeur{(changes.Count > 1 ? "s" : "")} changée{(changes.Count > 1 ? "s" : "")}.");
        return IssueGeste.Ecrit(message, [idCasier.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste("dossier", $"le casier judiciaire {numero}", idCasier.ToString(CultureInfo.InvariantCulture), "a modifie",
                avant.Where(a => changes.Contains(a.Key)).ToDictionary(),
                apres.Where(a => changes.Contains(a.Key)).ToDictionary(a => a.Key, a => a.Value is DateTime d ? FormeLigne.DateFiche(d) : a.Value)));
    }

    private static object? Nul(string valeur) => valeur.Length == 0 ? null : valeur;

    // Lettres (accents compris), blancs, traits d'union et apostrophes : ce que le casier national tient pour alphabetique.
    [GeneratedRegex(@"^[\p{L}][\p{L} '\-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Alphabet();

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string sql, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>Le nom de commune normalise comme 0GCOMINSEE : majuscules, sans blancs aux bords, « - » et « ' » en blanc, blancs doubles
    /// en simple.</summary>
    internal static string Ville(string lieu)
        => lieu.ToUpperInvariant().Trim().Replace("-", " ", StringComparison.Ordinal).Replace("'", " ", StringComparison.Ordinal)
               .Replace("  ", " ", StringComparison.Ordinal).Replace(" - ", " ", StringComparison.Ordinal);

    /// <summary>Le code INSEE de la commune de naissance (ULT 0GCOMINSEE, en tete) ; « 00000 » introuvable.</summary>
    private static async Task<string> InseeAsync(GesteEnCours geste, string lieu, string departement, string arrondissement, CancellationToken ct)
    {
        var ville = Ville(lieu);
        var arr = arrondissement.Length > 0 && int.TryParse(arrondissement, NumberStyles.None, CultureInfo.InvariantCulture, out var a)
            ? a.ToString("00", CultureInfo.InvariantCulture) : null;
        async Task<string?> Premier(string sql, string nom)
        {
            await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", nom), new SqlParameter("@d", departement),
                new SqlParameter("@l", departement.Length), new SqlParameter("@a", (object?)arr ?? DBNull.Value));
            return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0).Trim() : null;
        }
        // 1. le nom, le debut du code postal et l'arrondissement saisi ; 2. « ST » en « SAINT », sans arrondissement ; 3. le seul nom.
        var code = await Premier("""
            SELECT TOP (1) R_COMMUNE_CODE_INSEE FROM v2.COMMUNE WHERE R_COMMUNE_COMMUNE = @v AND LEFT(R_COMMUNE_CODE_POSTAL, @l) = @d
              AND (@a IS NULL OR R_COMMUNE_ARRONDISSEMENT = @a) ORDER BY R_COMMUNE_CODE_INSEE
            """, ville);
        if (code is null)
        {
            var saint = (" " + ville + " ").Replace(" STE ", " SAINTE ", StringComparison.Ordinal).Replace(" STS ", " SAINTS ", StringComparison.Ordinal)
                                         .Replace(" ST ", " SAINT ", StringComparison.Ordinal).Trim();
            code = await Premier("""
                SELECT TOP (1) R_COMMUNE_CODE_INSEE FROM v2.COMMUNE WHERE R_COMMUNE_COMMUNE = @v AND LEFT(R_COMMUNE_CODE_POSTAL, @l) = @d
                  AND R_COMMUNE_ARRONDISSEMENT IS NULL ORDER BY R_COMMUNE_CODE_INSEE
                """, saint)
                ?? await Premier("""
                SELECT TOP (1) R_COMMUNE_CODE_INSEE FROM v2.COMMUNE WHERE R_COMMUNE_COMMUNE = @v AND R_COMMUNE_ARRONDISSEMENT IS NULL
                ORDER BY R_COMMUNE_CODE_INSEE
                """, saint);
        }
        return (code ?? "00000").Replace("2A", "20", StringComparison.Ordinal).Replace("2B", "20", StringComparison.Ordinal);
    }

    /// <summary>La commune de naissance est traitee par courrier par le casier national (ULT 0CJNPOSTE, au mot pres de sa requete).</summary>
    private static async Task<bool> CourrierAsync(GesteEnCours geste, string lieu, string departement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) CAST(R_COMMUNE_CJN_COURRIER AS int) FROM v2.COMMUNE WHERE R_COMMUNE_COMMUNE = @v AND LEFT(R_COMMUNE_CODE_POSTAL, 3) = @d
            """, ct, new SqlParameter("@v", lieu), new SqlParameter("@d", departement));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetInt32(0) == 1;
    }
}
