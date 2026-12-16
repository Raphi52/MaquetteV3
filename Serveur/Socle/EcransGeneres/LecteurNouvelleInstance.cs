using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Correction d'instance » (PROC_XAFF, forme Fiche) : RETROUVER une instance par son numero de role, puis la CORRIGER. Modes
/// d'emploi : LecteurEcran.cs (lecture, recherche, fiche) ; l'enregistrement : EcrivainNouvelleInstance.cs. Plan « RIG v3 100 %
/// fonctionnel », lot 5, 26/11/2026.
///
/// POURQUOI UNE FICHE ET NON UNE SAISIE : malgre son libelle de menu, PROC_XAFF ne cree pas d'instance. Son etape d'entree
/// (ETP_INSTANCE_RECHERCHE) retrouve une instance EXISTANTE par son numero (OPE_INSTANCE_RECHERCHE.cs, txtNumeroMetier ->
/// Instance.GetInstancesByNumRole, ULT_TEXT_NUMERO_METIER.cs:435-470), la seule etape propre au PROC la corrige
/// (ETP_CORRECT_INSTANCE, MetierObligatoire), et MetierCreateAffaire = false (PROC_XAFF.Designer.cs). La creation numerotee
/// d'une instance est dans PROC_IPE et PROC_CORDJRCS (OPE_INSTANCE.CallPrepSauve).
///
/// FILTRE DE LA LISTE : les numeros de role de l'etape de recherche, « Instance=JROP, JRIP, JRCT, JRPC, JRREF, JRJC, JRMDE,
/// JRORC » (PROC_XAFF.Designer.cs, EtapeRechercheInstance.MetierParamNumMetiers), lus comme
/// CODE_AFFAIRE.R_CODEAFFAIR_TYPE_NUM_ROLE in (...) (RechercheInstance.cs:150-154). Le mode PR (JRPR, JRMC, PROC_XAFF.cs:46-48)
/// n'a pas d'entree au menu. ORDRE : numero de role decroissant (FormRechercheInstance.cs:633).
///
/// RECHERCHE (IRechercheEcran) : « Numéro de rôle » et « Nom courant », les deux premiers criteres de la recherche d'instance
/// de RIG v2 (FormRechercheInstance.cs:425-426), cherches dans les colonnes (blancs du numero retires, FormateNumRole :996),
/// comme PROC_MJUD (LecteurInstanceJudiciaire.cs).
///
/// GROUPES : « Référé » = type JRREF ; « Fond » = les sept autres.
/// REGLE D'ETAT :
///   - « Verrouillée » (EnAttente) : une autre demande tient l'instance (VerrouDemandeV2, sequenceur 2J) ;
///   - « Corrigée » (Validee) : une demande XAFF ou XAFFPR validee sur l'instance (DOSSIER_DEMANDE 2J, V), ou un geste
///     « a modifie » de cet ecran au journal des gestes ;
///   - « À corriger » (AFaire) : toute autre.
///
/// FICHE (IFicheEcran) : « Corriger l'instance » (les onze champs que OPE_CORRECT_INSTANCE relie, OPE_CORRECT_INSTANCE.cs:33-43 ; un code
/// se lit « code · libellé », il se corrige par son code seul),
/// aux titres de son Designer), puis les sous-listes que PROC_XAFF.SetPhase charge (PROC_XAFF.cs:76-155), lues et saisissables par
/// EtapesInstanceV2 (lot 42 du plan-0b5d53ce, 09/12/2026) : parties, appels d'affaire, decision judiciaire, chef de demande, calendrier
/// de procedure, evenements survenus, futurs et expires.
/// </summary>
internal sealed class LecteurNouvelleInstance : IRechercheEcran, IFicheEcran
{
    public string Procedure => "PROC_XAFF";

    internal const string Refere = "Référé", Fond = "Fond";
    internal const string CritereRole = "Numéro de rôle", CritereNom = "Nom courant";

    /// <summary>Les sections et champs de la fiche, aux titres du descripteur (Ouvrir.cs) et du Designer de RIG v2.</summary>
    internal const string SectionInstance = "Corriger l'instance";

    internal const string ChampRole = "Numéro de rôle", ChampCodeAffaire = "Code affaire", ChampNature = "Nature de l'affaire",
                          ChampNatureParticuliere = "Nature particulière de l'affaire", ChampActe = "Acte de saisine",
                          ChampEnrolement = "Date d'enrôlement", ChampSaisine = "Date saisine tribunal", ChampPremiereAudience = "Date première audience",
                          ChampNomCourant = "Nom courant", ChampDateActe = "Date acte introductif", ChampDelivrance = "Délivrance de l'acte",
                          ChampTexteActe = "Texte sur l'acte introductif";

    public IReadOnlyCollection<string> Criteres { get; } = [CritereRole, CritereNom];

    internal const string TypesXaff = "('JROP', 'JRIP', 'JRCT', 'JRPC', 'JRREF', 'JRJC', 'JRMDE', 'JRORC')";

    private static readonly string Requete = $$"""
        SELECT TOP (@plafond) i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, i.INSTN_DATE_ENROLEMENT,
               ca.R_CODEAFFAIR_TYPE_NUM_ROLE, ca.R_CODEAFFAIR_LIBELLE_ECRAN, v.DMND_NUM_DEMANDE AS Verrou,
               CASE WHEN EXISTS (SELECT 1 FROM v2.DEMANDE AS d JOIN v2.DOSSIER_DEMANDE AS dd ON dd.DSSDM_ID_DMND = d.DMND_ID_DMND
                                 WHERE dd.DSSDM_CODE_SEQUENCEUR = '{{VerrouDemandeV2.SequenceurInstance}}'
                                   AND dd.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(100), i.INSTN_ID_INSTN)
                                   AND d.DMND_CODE_PROSS IN ('XAFF', 'XAFFPR') AND d.DMND_ETAT_DEMANDE = 'V')
                      OR EXISTS (SELECT 1 FROM soc.Journal AS j
                                 WHERE j.Ecran = @ecran AND j.Verbe = 'a modifie' AND j.IdObjet = CONVERT(varchar(40), i.INSTN_ID_INSTN))
                    THEN 1 ELSE 0 END AS Corrigee,
               COUNT(*) OVER () AS Total
        FROM v2.INSTANCE AS i
        JOIN v2.CODE_AFFAIRE AS ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
        OUTER APPLY (SELECT TOP (1) d.DMND_NUM_DEMANDE FROM v2.DEMANDE AS d
                     JOIN v2.DOSSIER_DEMANDE AS dd ON dd.DSSDM_ID_DMND = d.DMND_ID_DMND
                     WHERE dd.DSSDM_CODE_SEQUENCEUR = '{{VerrouDemandeV2.SequenceurInstance}}'
                       AND dd.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(100), i.INSTN_ID_INSTN)
                       AND (d.DMND_EN_COURS = 1 OR d.DMND_ETAT_DEMANDE IN ('W', 'I', 'N'))
                     ORDER BY d.DMND_ID_DMND) AS v
        WHERE ca.R_CODEAFFAIR_TYPE_NUM_ROLE IN {{TypesXaff}} /*recherche*/
        ORDER BY i.INSTN_NUM_ROLE DESC, i.INSTN_ID_INSTN DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => LectureEcran.LireAsync(baseGreffe, Requete.Replace("/*recherche*/", ""), Ligne, ct,
            new SqlParameter("@plafond", plafond), new SqlParameter("@ecran", EcrivainNouvelleInstance.NomEcran));

    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        var parametres = new List<SqlParameter> { new("@plafond", plafond), new("@ecran", EcrivainNouvelleInstance.NomEcran) };
        var filtres = new List<string>();
        string Role(string v) => FormeLigne.Contient(v.Replace(" ", "", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
        {
            filtres.Add("(i.INSTN_NUM_ROLE LIKE @texteRole OR i.INSTN_NOM_COURANT LIKE @texteNom)");
            parametres.Add(new SqlParameter("@texteRole", Role(recherche.Texte)));
            parametres.Add(new SqlParameter("@texteNom", FormeLigne.Contient(recherche.Texte)));
        }
        if (recherche.Critere(CritereRole) is { } role)
        {
            filtres.Add("i.INSTN_NUM_ROLE LIKE @role");
            parametres.Add(new SqlParameter("@role", Role(role)));
        }
        if (recherche.Critere(CritereNom) is { } nom)
        {
            filtres.Add("i.INSTN_NOM_COURANT LIKE @nom");
            parametres.Add(new SqlParameter("@nom", FormeLigne.Contient(nom)));
        }
        var sql = Requete.Replace("/*recherche*/", filtres.Count == 0 ? "" : " AND " + string.Join(" AND ", filtres));
        return LectureEcran.LireAsync(baseGreffe, sql, Ligne, ct, [.. parametres]);
    }

    private static LigneLue Ligne(SqlDataReader r)
    {
        var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
        var nomCourant = FormeLigne.Texte(r, "INSTN_NOM_COURANT");
        var verrou = FormeLigne.Texte(r, "Verrou");
        var corrigee = Convert.ToInt32(r["Corrigee"], CultureInfo.InvariantCulture) == 1;
        var enrolement = FormeLigne.DateDe(r, "INSTN_DATE_ENROLEMENT");
        var precisions = FormeLigne.Joindre(
            role.Length > 0 ? $"Rôle {role}" : null,
            FormeLigne.Texte(r, "R_CODEAFFAIR_LIBELLE_ECRAN"),
            enrolement is null ? null : $"enrôlée le {FormeLigne.Date(enrolement)}",
            verrou.Length > 0 ? $"bloquée par la demande {verrou}" : null);
        return new LigneLue(nomCourant.Length > 0 ? nomCourant : $"Instance n° {(role.Length > 0 ? role : FormeLigne.Texte(r, "INSTN_ID_INSTN"))}",
            precisions, FormeLigne.Texte(r, "R_CODEAFFAIR_TYPE_NUM_ROLE") == "JRREF" ? Refere : Fond,
            verrou.Length > 0 ? "EnAttente" : corrigee ? "Validee" : "AFaire", [])
        { Id = FormeLigne.Texte(r, "INSTN_ID_INSTN") };
    }

    // ------------------------------------------------------------------ LA FICHE

    /// <summary>L'instance telle que OPE_CORRECT_INSTANCE la relie (OPE_CORRECT_INSTANCE.cs:33-43).</summary>
    /// <param name="CodeAffaireBrut">Les codes tels que v2.INSTANCE les porte (INSTN_CODE_AFFAIRE, INSTN_NATURE_AFFAIRE, INSTN_CODE_ACTE_PROCE) :
    /// la fiche les montre avec leur libelle, l'ecrivain les compare et les revalide (EcrivainNouvelleInstance, lot 16 du plan-0b5d53ce).</param>
    internal sealed record InstanceXaff(int Id, string Role, string TypeInstance, string CodeAffaire, string Nature, string NatureParticuliere,
                                        string Acte, DateTime? Enrolement, DateTime? Saisine, DateTime? PremiereAudience, string NomCourant,
                                        DateTime? DateActe, string Delivrance, string TexteActe, string CodeAffaireBrut, string NatureBrute,
                                        string ActeBrut)
    {
        /// <summary>Les valeurs de la fiche, par champ (format des champs de l'ecran).</summary>
        public IReadOnlyDictionary<string, string> Valeurs => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ChampRole] = Role, [ChampCodeAffaire] = CodeAffaire, [ChampNature] = Nature, [ChampNatureParticuliere] = NatureParticuliere,
            [ChampActe] = Acte, [ChampEnrolement] = FormeLigne.DateFiche(Enrolement), [ChampSaisine] = FormeLigne.DateFiche(Saisine),
            [ChampPremiereAudience] = FormeLigne.DateFiche(PremiereAudience), [ChampNomCourant] = NomCourant,
            [ChampDateActe] = FormeLigne.DateFiche(DateActe), [ChampDelivrance] = Delivrance, [ChampTexteActe] = TexteActe,
        };
    }

    /// <summary>
    /// Les champs que la V3 enregistre (EcrivainNouvelleInstance) : les onze de OPE_CORRECT_INSTANCE (OPE_CORRECT_INSTANCE.cs:33-43), le
    /// numero de role excepte (il nomme l'instance). Code affaire, nature, nature particuliere et acte de saisine se corrigent depuis le
    /// lot 16 du plan-0b5d53ce (04/12/2026), revalides comme RIG v2 contre les listes du code affaire (ComboCodeAffaire_ChangementValeur,
    /// OPE_CORRECT_INSTANCE.cs:46-93 ; CODE_AFFAIRE.GetLstNaturesAffairesPossible et GetLstCodesActesProcePossible, TableRef    /// CODE_AFFAIRE.cs:89-157).
    /// </summary>
    internal static readonly IReadOnlySet<string> Modifiables = new HashSet<string>(StringComparer.Ordinal)
    {
        ChampCodeAffaire, ChampNature, ChampNatureParticuliere, ChampActe,
        ChampEnrolement, ChampSaisine, ChampPremiereAudience, ChampNomCourant, ChampDateActe, ChampDelivrance, ChampTexteActe,
    };

    /// <summary>L'instance <paramref name="id"/> de XAFF (dans la transaction d'un geste si <paramref name="tx"/>, verrouillee en
    /// ecriture) ; null si elle n'existe pas ou n'est pas d'un type de numero de role de XAFF.</summary>
    internal static async Task<InstanceXaff?> LireInstanceAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        var sql = $"""
            SELECT i.INSTN_ID_INSTN, i.INSTN_NUM_ROLE, i.INSTN_TYPE_INSTANCE, i.INSTN_CODE_AFFAIRE, ca.R_CODEAFFAIR_LIBELLE_ECRAN,
                   i.INSTN_NATURE_AFFAIRE, na.R_NATUREAFFA_LIBELLE_ECRAN, i.INSTN_NAT_AFF_PART, i.INSTN_CODE_ACTE_PROCE,
                   ac.R_CODEACTEPR_LIBELLE_ECRAN, i.INSTN_DATE_ENROLEMENT, i.INSTN_DATE_SAISINE_GREFFE, i.INSTN_PREMIERE_AUDIENCE,
                   i.INSTN_NOM_COURANT, i.INSTN_DATE_ACTE, i.INSTN_DELIVRANCE, i.INSTN_TEXTE_ACTE
            FROM v2.INSTANCE AS i {(tx is null ? "" : "WITH (UPDLOCK, HOLDLOCK)")}
            JOIN v2.CODE_AFFAIRE AS ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE
            LEFT JOIN v2.NATURE_AFFAIRE AS na ON na.R_NATUREAFFA_VALEUR = i.INSTN_NATURE_AFFAIRE
            LEFT JOIN v2.CODE_ACTE_PROCE AS ac ON ac.R_CODEACTEPR_VALEUR = i.INSTN_CODE_ACTE_PROCE
            WHERE i.INSTN_ID_INSTN = @id AND ca.R_CODEAFFAIR_TYPE_NUM_ROLE IN {TypesXaff}
            """;
        LectureV2.ExigerLecture(sql);
        await using var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new InstanceXaff(id, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), FormeLigne.Texte(r, "INSTN_TYPE_INSTANCE"),
            FormeLigne.Joindre(FormeLigne.Texte(r, "INSTN_CODE_AFFAIRE"), FormeLigne.Texte(r, "R_CODEAFFAIR_LIBELLE_ECRAN")),
            FormeLigne.Joindre(FormeLigne.Texte(r, "INSTN_NATURE_AFFAIRE"), FormeLigne.Texte(r, "R_NATUREAFFA_LIBELLE_ECRAN")),
            FormeLigne.Texte(r, "INSTN_NAT_AFF_PART"),
            FormeLigne.Joindre(FormeLigne.Texte(r, "INSTN_CODE_ACTE_PROCE"), FormeLigne.Texte(r, "R_CODEACTEPR_LIBELLE_ECRAN")),
            FormeLigne.DateDe(r, "INSTN_DATE_ENROLEMENT"), FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE"),
            FormeLigne.DateDe(r, "INSTN_PREMIERE_AUDIENCE"), FormeLigne.Texte(r, "INSTN_NOM_COURANT"), FormeLigne.DateDe(r, "INSTN_DATE_ACTE"),
            FormeLigne.Texte(r, "INSTN_DELIVRANCE"), FormeLigne.Texte(r, "INSTN_TEXTE_ACTE"), FormeLigne.Texte(r, "INSTN_CODE_AFFAIRE"),
            FormeLigne.Texte(r, "INSTN_NATURE_AFFAIRE"), FormeLigne.Texte(r, "INSTN_CODE_ACTE_PROCE"));
    }

    public async Task<FicheEcran?> LireFicheAsync(SqlConnection baseGreffe, string id, DateTime maintenant, CancellationToken ct)
    {
        if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        if (await LireInstanceAsync(baseGreffe, null, n, ct) is not { } i) return null;
        var verrou = await VerrouDemandeV2.MotifAsync(baseGreffe, null, "Instance", VerrouDemandeV2.SequenceurInstance, id, ct);
        var champs = i.Valeurs.Select(v => new ChampFiche(v.Key, v.Value) { Modifiable = verrou is null && Modifiables.Contains(v.Key) }).ToArray();
        // Les sous-listes que PROC_XAFF.SetPhase charge, saisissables (lot 42 du plan-0b5d53ce) : EtapesInstanceV2.SectionsAsync.
        var etapes = await EtapesInstanceV2.SectionsAsync(baseGreffe, new EtapesInstanceV2.Cible(n, i.Role, i.TypeInstance, i.CodeAffaireBrut, Xaff: true),
                                                          maintenant, verrou is null, ct);
        return new FicheEcran(Procedure, id, i.NomCourant.Length > 0 ? i.NomCourant : $"Instance n° {i.Role}",
            [new SectionFiche(SectionInstance, champs), .. etapes])
        {
            LectureSeule = verrou is not null,
            Motif = verrou,
        };
    }
}
