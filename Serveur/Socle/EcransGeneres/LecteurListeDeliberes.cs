using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Délibérés » (PROC_LISTE_DELIBERES) : les affaires en delibere depuis plus de N jours a une date de reference, sans decision
/// depuis. Un ETAT en lecture seule (aucune ecriture dans RIG v2). Mode d'emploi : LecteurEcran.cs. Plan « RIG v3 100 %
/// fonctionnel », lot 7, 26/11/2026.
///
/// SOURCE (ancien RIG) : il n'y a pas de fiche proc_*.md ; le code fait foi -- Source\Judiciaire\Exe\PROC_LISTE_DELIBERES\
/// frmListeDelibere.cs (NewTraitement, :154-262) et frmListeDelibere.Designer.cs (les valeurs par defaut) :
///   - les instances des types coches (Contentieux « 07 » seul coche par defaut, Designer :513-521), enrolees au plus tard a la
///     date de reference (:162), dont la DERNIERE DATE DE DELIBERE existe -- le plus recent AUDNC_DATE de leurs appels dont le code
///     plumitif est un delibere non repousse (R_CODEPLUMIT_DELIBERE = 1, R_CODEPLUMIT_DELIBERE_REPOUSSE = 0), au plus tard a la
///     date de reference (getDerniereDateDelib, :139-144) -- et SANS decision judiciaire datee (DCJDC_DATE, sinon
///     DCJDC_DATE_PREVUE) depuis ce delibere et avant la date de reference (getDerniereDJ, :145-151) ;
///   - retenues si la date de reference moins la date du delibere atteint la duree (60 jours par defaut, Designer :557 ; :176) ;
///   - la date de reference par defaut : le dernier jour du mois precedent (constructeur, :61-63) ;
///   - colonnes (Designer :126-200) : n° de role, n° joints (l'instance principale et les jointes, :178-190), nom de l'affaire,
///     date du delibere, code plumitif du delibere (:191-199), duree, type et date de la decision prevue (la premiere DJ depuis le
///     delibere, sinon la date de la derniere audience, :207-236), juge de l'instance, localisation. ORDRE : role decroissant (:170).
/// Une ligne, un etat « À rendre » (AFaire) : la liste ne retient que des deliberes non rendus.
///
/// LA RECHERCHE (IRechercheEcran : la forme Etat envoie le texte et les parametres a la base, web/src/ecrans/formes/FormeEtat.tsx:9-13) :
/// les criteres de RIG v2, qui relance sa requete (NewTraitement, :154-262) :
///   - « Délibérés au » : la date de reference (dtpReference, :161-171) ; vide = le dernier jour du mois precedent (:61-63) ;
///   - « Durée du délibéré en jours » (txtDureeDelib, :176) ; vide = 60. Une duree qui n'est pas un entier : RIG v2 refuse de
///     chercher (« La durée du délibéré est incorrect, veuillez la corriger », :90-94) -- la V3 ne rend aucune ligne ;
///   - les types d'instance, trois cases comme RIG v2 (chkbContentieux « 07 », chkbProcedureCollective « 08 », chkbRefere « 09 »,
///     Designer :491-521 ; TypeInstanceGenererSQL, :352-372) : les cases cochees ; aucune cochee = Contentieux, la case cochee par
///     defaut de RIG v2 (Designer :513) -- les cases de la V3 partent decochees, RIG v2 refuse « aucun type » (:96-99) ;
///   - « Juge de l'instance » (rcboJuge, :173-175) : le juge ACTIF de ce libelle (« NOM Prenom », la liste de RIG v2, :67) ;
///   - « Date d'enrôlement min » (dtpEnrolement, :176-178) : enrolee ce jour ou apres ;
///   - le texte : le numero de role ou le nom de l'affaire.
///
/// LES GESTES (EcrivainListeDeliberes.cs, lot 1 du plan-f4fb097f) : « Editer le résultat » (le document Word de RIG v2, AfficherWord,
/// :263-322) est écrit par la V3 (DocumentWord.cs), rangé en GED et mis dans la file des editions ; « Délibérés repoussés non rendus »
/// (un classeur Excel sur le poste, _GenererExcelDeliberer, :568-590) n'est pas produit par la V3.
/// </summary>
internal sealed class LecteurListeDeliberes : IRechercheEcran
{
    public string Procedure => "PROC_LISTE_DELIBERES";

    /// <summary>Le groupe et l'etat du descripteur (Surveiller.cs), au mot pres.</summary>
    internal const string Groupe = "Délibérés non rendus";

    /// <summary>Les valeurs par defaut de RIG v2 (frmListeDelibere.Designer.cs:513-521, :557).</summary>
    internal const int DureeParDefaut = 60;

    /// <summary>Les parametres du descripteur (Surveiller.cs), au mot pres : les libelles de frmListeDelibere.Designer.cs.</summary>
    internal const string CritereReference = "Délibérés au", CritereDuree = "Durée du délibéré en jours", CritereContentieux = "Contentieux",
                          CriterePc = "Procédures Collectives", CritereRefere = "Référés", CritereJuge = "Juge de l'instance",
                          CritereEnrolement = "Date d'enrôlement min";

    /// <summary>Les cases des types d'instance et leur code (Tag, Designer :491, :505, :521).</summary>
    private static readonly (string Case, string Type)[] Types = [(CritereContentieux, "07"), (CriterePc, "08"), (CritereRefere, "09")];

    public IReadOnlyCollection<string> Criteres { get; } =
        [CritereReference, CritereDuree, CritereContentieux, CriterePc, CritereRefere, CritereJuge, CritereEnrolement];

    // La date de delibere d'une instance (getDerniereDateDelib, :139-144), au plus tard a @ref.
    private const string DateDelib = """
        (SELECT MAX(a.AUDNC_DATE) FROM v2.APPEL_AFFAIRE AS aa JOIN v2.AUDIENCE_CABINET AS a ON a.AUDNC_ID_ADNC = aa.APPAF_ID_ADNC
         JOIN v2.CODE_PLUMITIF AS cp ON cp.R_CODEPLUMIT_VALEUR = aa.APPAF_CODE_PLUMITIF
         WHERE aa.APPAF_ID_INSTN = i.INSTN_ID_INSTN AND cp.R_CODEPLUMIT_DELIBERE = 1 AND cp.R_CODEPLUMIT_DELIBERE_REPOUSSE = 0 AND a.AUDNC_DATE <= @ref)
        """;

    private static readonly string Requete = $$"""
        SELECT TOP (@plafond) i.INSTN_ID_INSTN AS Id, i.INSTN_NUM_ROLE AS Role, i.INSTN_NOM_COURANT AS NomAffaire, d.DateDelib,
               DATEDIFF(day, d.DateDelib, @ref) AS Duree, LTRIM(RTRIM(j.JUG_NOM + ISNULL(' ' + j.JUG_PRENOM, ''))) AS Juge,
               (SELECT TOP (1) cp.R_CODEPLUMIT_VALEUR FROM v2.APPEL_AFFAIRE AS aa JOIN v2.AUDIENCE_CABINET AS a ON a.AUDNC_ID_ADNC = aa.APPAF_ID_ADNC
                JOIN v2.CODE_PLUMITIF AS cp ON cp.R_CODEPLUMIT_VALEUR = aa.APPAF_CODE_PLUMITIF
                WHERE aa.APPAF_ID_INSTN = i.INSTN_ID_INSTN AND cp.R_CODEPLUMIT_DELIBERE = 1 AND cp.R_CODEPLUMIT_DELIBERE_REPOUSSE = 0
                  AND a.AUDNC_DATE <= @ref ORDER BY a.AUDNC_DATE DESC) AS CodePlumitif,
               STUFF((SELECT ',' + x.INSTN_NUM_ROLE FROM v2.INSTANCE AS x
                      WHERE x.INSTN_ID_INSTN_INSTANCE_PRINCIPA = i.INSTN_ID_INSTN OR x.INSTN_ID_INSTN = i.INSTN_ID_INSTN_INSTANCE_PRINCIPA
                      ORDER BY x.INSTN_ID_INSTN FOR XML PATH('')), 1, 1, '') AS Joints,
               dj.TypeDj, dj.DateDj, dj.Localisation,
               (SELECT TOP (1) a.AUDNC_DATE FROM v2.APPEL_AFFAIRE AS aa JOIN v2.AUDIENCE_CABINET AS a ON a.AUDNC_ID_ADNC = aa.APPAF_ID_ADNC
                WHERE aa.APPAF_ID_INSTN = i.INSTN_ID_INSTN ORDER BY a.AUDNC_DATE DESC) AS DerniereAudience,
               CASE WHEN dj.IdDj IS NULL THEN 0 ELSE 1 END AS AvecDj,
               COUNT(*) OVER () AS Total
        FROM v2.INSTANCE AS i
        LEFT JOIN v2.JUGE AS j ON j.JUG_ID_JUG = i.INSTN_ID_JUG
        CROSS APPLY (SELECT {{DateDelib}} AS DateDelib) AS d
        OUTER APPLY (SELECT TOP (1) x.DCJDC_ID_DCJDC AS IdDj, td.R_TYPEDECISI_SYNONYME AS TypeDj, ISNULL(x.DCJDC_DATE, x.DCJDC_DATE_PREVUE) AS DateDj,
                            x.DCJDC_LOCALISATION AS Localisation
                     FROM v2.DECISION_JUDICIAIRE AS x JOIN v2.TYPE_DECISION AS td ON td.R_TYPEDECISI_VALEUR = x.DCJDC_TYPE_DECISION
                     WHERE x.DCJDC_ID_INSTN = i.INSTN_ID_INSTN AND ISNULL(x.DCJDC_DATE, x.DCJDC_DATE_PREVUE) >= d.DateDelib
                     ORDER BY ISNULL(x.DCJDC_DATE, x.DCJDC_DATE_PREVUE)) AS dj
        WHERE i.INSTN_TYPE_INSTANCE IN (/*types*/) AND i.INSTN_DATE_ENROLEMENT <= @ref AND d.DateDelib IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM v2.DECISION_JUDICIAIRE AS x WHERE x.DCJDC_ID_INSTN = i.INSTN_ID_INSTN
                          AND ISNULL(x.DCJDC_DATE, x.DCJDC_DATE_PREVUE) >= d.DateDelib AND ISNULL(x.DCJDC_DATE, x.DCJDC_DATE_PREVUE) < @ref)
          AND DATEDIFF(day, d.DateDelib, @ref) >= @duree /*filtres*/
        ORDER BY i.INSTN_NUM_ROLE DESC, i.INSTN_ID_INSTN DESC
        """;

    public Task<LignesLues> LireAsync(SqlConnection baseGreffe, DateTime aujourdhui, int plafond, CancellationToken ct)
        => ChercherAsync(baseGreffe, new RechercheEcran(null, new Dictionary<string, string>()), aujourdhui, plafond, ct);

    // fix-ok: second controle du lot 7 (26/11/2026) -- les criteres de frmListeDelibere.cs (:161-178) n'atteignaient pas la base : ce
    // lecteur n'etait pas IRechercheEcran, alors que la forme Etat envoie ses parametres a un lecteur qui cherche (FormeEtat.tsx:9-13).
    // Une seule cause, portee par trois remplacements (en-tete et criteres, requete parametree, recherche).
    public Task<LignesLues> ChercherAsync(SqlConnection baseGreffe, RechercheEcran recherche, DateTime aujourdhui, int plafond, CancellationToken ct)
    {
        // La date de reference : saisie, sinon le dernier jour du mois precedent (frmListeDelibere.cs:61-63).
        var reference = CriteresConsultation.Date(recherche.Critere(CritereReference)) ?? new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddDays(-1);
        var duree = DureeParDefaut;
        // Une duree illisible : RIG v2 ne cherche pas (:90-94).
        if (recherche.Critere(CritereDuree) is { } saisie && !int.TryParse(saisie, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out duree))
            return Task.FromResult(new LignesLues([], 0));
        var types = Types.Where(t => recherche.Critere(t.Case) == "oui").Select(t => t.Type).DefaultIfEmpty("07").ToList();
        var filtres = new FiltresRecherche();
        if (!string.IsNullOrWhiteSpace(recherche.Texte))
            filtres.Ajouter("i.INSTN_NUM_ROLE LIKE @texte OR i.INSTN_NOM_COURANT LIKE @texte", ("@texte", FormeLigne.Contient(recherche.Texte)));
        // Le juge et la date d'enrolement minimale : l'en-tête du document de « Editer le résultat » les écrit (frmListeDelibere.cs:266-296),
        // et chaque ligne les porte dans son identifiant (IdLigne), pour que le geste n'ait que ses lignes.
        var juge = recherche.Critere(CritereJuge);
        if (juge is not null)
            filtres.Ajouter("i.INSTN_ID_JUG IN (SELECT JUG_ID_JUG FROM v2.JUGE WHERE JUG_ACTIF = 1 AND JUG_NOM + ISNULL(' ' + JUG_PRENOM, '') = @juge)",
                            ("@juge", juge));
        var enrolement = CriteresConsultation.Date(recherche.Critere(CritereEnrolement));
        if (enrolement is { } depuis)
            filtres.Ajouter("i.INSTN_DATE_ENROLEMENT >= @enrolement", ("@enrolement", depuis.Date));
        var sql = Requete.Replace("/*types*/", string.Join(", ", types.Select((_, k) => $"@type{k}")), StringComparison.Ordinal)
                         .Replace("/*filtres*/", filtres.EnSuite, StringComparison.Ordinal);
        return LectureEcran.LireAsync(baseGreffe, sql, r => Ligne(r, reference.Date, duree, types, enrolement?.Date, juge), ct, filtres.Parametres(
            [new SqlParameter("@plafond", plafond), new SqlParameter("@ref", reference.Date), new SqlParameter("@duree", duree),
             .. types.Select((t, k) => new SqlParameter($"@type{k}", t))]));
    }

    /// <summary>
    /// L'identifiant d'une ligne : « instance|aaaammjj|duree|types|aaaammjj|juge » -- l'instance, puis la date de reference, la duree et les
    /// types d'instance de la recherche qui l'a trouvee, puis sa date d'enrolement minimale et son juge (vides sans critere). « Editer le résultat »
    /// en tire l'en-tête de son document et ses lignes, comme RIG v2 (frmListeDelibere.cs:266-296, EcrivainListeDeliberes.cs).
    /// </summary>
    // fix-ok: extension, pas un correctif -- mesure dans web/src/ecrans/formes/FormeEtat.tsx:84 : la forme Etat envoie au geste les identifiants
    // des lignes affichees ET ses parametres (valeurs) ; l'en-tete doit suivre la recherche qui a produit ces lignes, pas la saisie courante,
    // donc le juge et la date d'enrolement sont portes par chaque identifiant.
    internal static string IdLigne(string instance, DateTime reference, int duree, IEnumerable<string> types, DateTime? enrolement, string? juge)
    {
        var depuis = enrolement is { } d ? d.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : "";
        return FormattableString.Invariant($"{instance}|{reference:yyyyMMdd}|{duree}|{string.Join(",", types)}|{depuis}|{juge}");
    }

    /// <summary>Les types d'instance de RIG v2 et le libelle de leur case (frmListeDelibere.Designer.cs:491-521), pour le titre Word.</summary>
    internal static string LibelleType(string type) => Types.FirstOrDefault(t => t.Type == type).Case ?? type;

    /// <summary>
    /// La requête du DOCUMENT (« Editer le résultat ») : la même que celle de la liste (<see cref="Requete"/>), restreinte aux affaires des
    /// lignes du geste, avec la date de référence, la durée et les types de leur recherche. Une ligne de plus ou de moins que les identifiants
    /// veut dire que la base a changé depuis l'affichage : le geste refuse (EcrivainListeDeliberes).
    /// </summary>
    internal static (string Sql, SqlParameter[] Parametres) RequeteDocument(DateTime reference, int duree, string types, IReadOnlyList<int> instances)
    {
        var typesCherches = types.Split(',');
        var parametres = new List<SqlParameter>
        {
            new("@plafond", instances.Count), new("@ref", reference.Date), new("@duree", duree),
        };
        parametres.AddRange(typesCherches.Select((t, k) => new SqlParameter($"@type{k}", t)));
        var noms = new List<string>();
        for (var k = 0; k < instances.Count; k++)
        {
            noms.Add($"@instance{k}");
            parametres.Add(new SqlParameter($"@instance{k}", instances[k]));
        }
        var sql = Requete.Replace("/*types*/", string.Join(", ", typesCherches.Select((_, k) => $"@type{k}")), StringComparison.Ordinal)
                         .Replace("/*filtres*/", $" AND i.INSTN_ID_INSTN IN ({string.Join(", ", noms)})", StringComparison.Ordinal);
        return (sql, parametres.ToArray());
    }

    /// <summary>
    /// Les cellules d'une ligne du document, dans l'ordre des colonnes de la grille de RIG v2 (frmListeDelibere.Designer.cs:120-205) : le
    /// numéro de ligne (numLigne), puis les valeurs de NewTraitement (:154-262) : rôle, n° joints, nom, date du délibéré, code plumitif, durée,
    /// type et date de la décision prévue (sinon la dernière audience, sans type ni localisation), juge, localisation. Un nom vide reste vide :
    /// RIG v2 n'écrit pas « Instance n° … » (la liste de la V3 le fait pour qu'une ligne ait un titre).
    /// </summary>
    internal static string[] CellulesDocument(SqlDataReader r, int numero)
    {
        var avecDj = Convert.ToInt32(r["AvecDj"], CultureInfo.InvariantCulture) == 1;
        return
        [
            numero.ToString(CultureInfo.InvariantCulture), FormeLigne.Texte(r, "Role"), FormeLigne.Texte(r, "Joints"),
            FormeLigne.Texte(r, "NomAffaire"), FormeLigne.Date(FormeLigne.DateDe(r, "DateDelib")), FormeLigne.Texte(r, "CodePlumitif"),
            Convert.ToInt32(r["Duree"], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            avecDj ? FormeLigne.Texte(r, "TypeDj") : "",
            FormeLigne.Date(avecDj ? FormeLigne.DateDe(r, "DateDj") : FormeLigne.DateDe(r, "DerniereAudience")),
            FormeLigne.Texte(r, "Juge"), avecDj ? FormeLigne.Texte(r, "Localisation") : "",
        ];
    }

    private static LigneLue Ligne(SqlDataReader r, DateTime reference, int dureeCherchee, IEnumerable<string> types, DateTime? enrolement, string? juge)
    {
        var role = FormeLigne.Texte(r, "Role");
        var dateDelib = FormeLigne.DateDe(r, "DateDelib");
        var duree = Convert.ToInt32(r["Duree"], CultureInfo.InvariantCulture);
        var avecDj = Convert.ToInt32(r["AvecDj"], CultureInfo.InvariantCulture) == 1;
        // Sans DJ depuis le delibere : la date prevue est celle de la derniere audience, sans type ni localisation (:224-236).
        var datePrevue = avecDj ? FormeLigne.DateDe(r, "DateDj") : FormeLigne.DateDe(r, "DerniereAudience");
        var nom = FormeLigne.Texte(r, "NomAffaire") is { Length: > 0 } n ? n : $"Instance n° {role}";
        // Les dates (delibere, reference) sont dans les colonnes ; les precisions disent la duree, que la liste mesure.
        // fix-ok: lu dans tests/EcransGeneresBaseCheck/Program.cs:413 -- un .attendu n'ecrit une date que relative au jour ({J-5},
        // {M-1}) ; la reference « dernier jour du mois precedent » ne s'y ecrit pas, donc une date dans les precisions ne se
        // verifiait pas. La duree, elle, ne depend que du jeu.
        var precisions = FormeLigne.Joindre($"Rôle {role}", $"{duree} jours de délibéré",
            FormeLigne.Texte(r, "Juge") is { Length: > 0 } j ? $"juge {j}" : null);
        return new LigneLue(nom, precisions, Groupe, "AFaire", [])
        {
            Id = IdLigne(FormeLigne.Texte(r, "Id"), reference, dureeCherchee, types, enrolement, juge),
            Valeurs =
            [
                role, FormeLigne.Texte(r, "Joints"), nom, FormeLigne.DateFiche(dateDelib), FormeLigne.Texte(r, "CodePlumitif"),
                duree.ToString(CultureInfo.InvariantCulture), avecDj ? FormeLigne.Texte(r, "TypeDj") : "", FormeLigne.DateFiche(datePrevue),
                FormeLigne.Texte(r, "Juge"), avecDj ? FormeLigne.Texte(r, "Localisation") : "",
            ],
        };
    }
}
