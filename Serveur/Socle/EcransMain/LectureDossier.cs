using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// Un dossier RCS par son NUMÉRO DE GESTION : l'identité du bandeau de la page et les champs de son extrait Kbis. LECTURE SEULE
/// (LectureV2). Dans la base V3 : DOSSIER_RCS = rec.DossierRcs, ENTREPRISE = rec.Entreprise, ADRESSE_BASE = rec.Adresse
/// (Serveur/Recopie/FichesV3.cs) ; les autres tables, v2.* telles quelles.
///
/// SOURCE (ancien RIG ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier) : PROC_VDOSSIER, dont la grille des dossiers
/// (OPE_SELECT_DOSSIERRCS.cs:15-22, proc_vdossier.md:381-384) montre numéro, SIREN, immatriculation, radiation, désignation et adresse.
///   - L'INSCRIT (_Dossier\DossierRCS.cs:686-747) : personne morale si INSCRIT_PM a une ligne du dossier, sinon personne physique par
///     INSCRIT_PP. Plusieurs lignes : la plus récente, comme l'extrait (LecteurKbisInterne).
///   - LA DÉSIGNATION (DossierRCS.cs:619) : INSPM_DENOMINATION_USAGE (InscritPM.cs:143) ; d'une personne physique, le nom d'usage, sinon
///     le patronyme, puis le prénom d'usage, sinon les prénoms d'état civil (Divers\Metier.cs:329-355). Sans inscrit : la fiche
///     rec.Entreprise (LecteurKbisInterne.Designation).
///   - L'ADRESSE : celle de l'ÉTABLISSEMENT RÉFÉRENT (DossierRCS.cs:874-893, la même règle que DestinataireDossierV2, qui ne se lit que
///     dans un geste d'écriture) : personne morale de type 1 -> le siège (SPM ou HRM non supprimé), sauf siège étranger
///     (InscritPM.cs:124-137) ; type 2, agent commercial, personne physique ou siège étranger -> le premier établissement du ressort
///     (:934-950). Écrite comme AdresseBase.ReturnAdresseCompleteMinouMaj (ADRESSE\AdresseBase.cs:928-992) : sur une ligne, la voie en
///     toutes lettres.
///   - L'EXTRAIT KBIS : la section de l'édition interne (LecteurKbisInterne.ExtraitKbisAsync), RÉUTILISÉE telle quelle. Elle ne lit que le
///     siège : une personne physique n'y a donc ni adresse ni activité. Le COMPLÉMENT vient des mêmes tables : le greffe en tête
///     (TableRef\CODE_GREFFE.cs:241-345 : nom, ville, adresse) est celui de la BASE ouverte, jamais celui du siège ; la ville du registre
///     est celle du greffe du siège quand il est hors ressort ; l'établissement principal est le premier du ressort, son commencement
///     d'activité ETBLS_DATE_DEBUT (« ACTVT_DATE_DEBUT jamais rempli », Etablissement\Etablissement.cs:1048-1049) ; le registre suit la
///     lettre du numéro (DossierRCS.cs:2960-2967 : AC, RSAC ; I, RSEIRL ; sinon RCS) ; la personne physique, les lignes de la feuille
///     nationale (wwwroot/kbis, « IDENTIFICATION DE LA PERSONNE PHYSIQUE »).
/// Non lu (nommé) : les dirigeants autres que le premier, les observations, les établissements secondaires -- comme l'édition interne.
///
/// Chaque table v2.* est parcourue UNE fois : la base V3 n'y a que les clés primaires.
/// </summary>
public static class LectureDossier
{
    private const string Requete = $"""
        SELECT TOP (1) s.Id, s.NumeroGestion, s.TypeRcs, s.Siren, s.DateImmatriculation, s.NumeroAnterieur, s.DateCessation, s.DateRadiation, s.DateMaj,
               {LecteurKbisInterne.Designation} AS NomEntreprise,
               COALESCE(fj.R_FORMEJURID_LIBELLE_ECRAN, NULLIF(pm.INSPM_FORME_JURIDIQUE_UTI, ''), e.FormeJuridique) AS Forme, fj.R_FORMEJURID_SIEGE_ETRANGER,
               pm.INSPM_ID_INSPM, pm.INSPM_DENOMINATION_USAGE, pm.INSPM_SIGLE, pm.INSPM_NOM_COMMERCIAL,
               pp.INSPP_ID_INSPP, pp.INSPP_PATRONYME, pp.INSPP_PRENOMS_ETAT_CIVIL, pp.INSPP_NOM_USAGE, pp.INSPP_PRENOM_USAGE, pp.INSPP_NOM_COMMERCIAL,
               pp.INSPP_DATE_NAISSANCE, pp.INSPP_LIEU_NAISSANCE, pp.INSPP_DEPARTEMENT_NAISS, pp.INSPP_PAYS, pp.INSPP_ID_ADRBS,
               py.R_PAYS_LIBELLE_ECRAN, na.R_NATIONALIT_LIBELLE_ECRAN, cv.R_CIVILITE_LIBELLE_ECRAN
        FROM rec.DossierRcs AS s
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        OUTER APPLY (SELECT TOP (1) p.INSPM_ID_INSPM, p.INSPM_DENOMINATION_USAGE, p.INSPM_SIGLE, p.INSPM_NOM_COMMERCIAL, p.INSPM_FORME_JURIDIQUE_UTI
                     FROM v2.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.Id ORDER BY p.INSPM_ID_INSPM DESC) AS pm
        OUTER APPLY (SELECT TOP (1) p.INSPP_ID_INSPP, p.INSPP_CIVILITE, p.INSPP_PATRONYME, p.INSPP_PRENOMS_ETAT_CIVIL, p.INSPP_NOM_USAGE, p.INSPP_PRENOM_USAGE,
                            p.INSPP_NOM_COMMERCIAL, p.INSPP_DATE_NAISSANCE, p.INSPP_LIEU_NAISSANCE, p.INSPP_DEPARTEMENT_NAISS, p.INSPP_PAYS,
                            p.INSPP_NATIONALITE, p.INSPP_ID_ADRBS
                     FROM v2.INSCRIT_PP AS p WHERE p.INSPP_ID_DSRCS = s.Id ORDER BY p.INSPP_ID_INSPP DESC) AS pp
        LEFT JOIN v2.FORME_JURIDIQUE_UTI AS fj ON fj.R_FORMEJURID_VALEUR = COALESCE(NULLIF(pm.INSPM_FORME_JURIDIQUE_UTI, ''), e.FormeJuridique)
        LEFT JOIN v2.PAYS AS py ON py.R_PAYS_VALEUR = pp.INSPP_PAYS
        LEFT JOIN v2.NATIONALITE AS na ON na.R_NATIONALIT_VALEUR = pp.INSPP_NATIONALITE
        LEFT JOIN v2.CIVILITE AS cv ON cv.R_CIVILITE_VALEUR = CASE WHEN pm.INSPM_ID_INSPM IS NOT NULL THEN 'PM' ELSE pp.INSPP_CIVILITE END
        WHERE s.NumeroGestion = @numero
        ORDER BY s.Id DESC
        """;

    // Les etablissements vivants du dossier ; DansLeRessort : le critere de _LoadEtablissementPremierEtblsRessort (DossierRCS.cs:936).
    private const string RequeteEtablissements = """
        SELECT et.ETBLS_ID_ETBLS, et.ETBLS_TYPE_ADRESSE, et.ETBLS_NUM_ORDRE, et.ETBLS_CODE_GREFFE, et.ETBLS_ID_ADRBS, et.ETBLS_DATE_DEBUT,
               et.ETBLS_NOM_COMMERCIAL, et.ETBLS_ENSEIGNE, ac.ACTVT_ACTIVITE_DECLAREE,
               COALESCE(ofd.R_ORIGINEFON_LIBELLE_ECRAN, et.ETBLS_ORIGINE_FONDS) AS Origine,
               COALESCE(me.R_MODEEXPLOI_LIBELLE_ECRAN, et.ETBLS_MODE_EXPLOITATION) AS Exploitation,
               CASE WHEN et.ETBLS_CODE_GREFFE IS NULL OR et.ETBLS_CODE_GREFFE = (SELECT TOP (1) i.CODE_GREFFE_POURADRESSE FROM v2.INFO_GREFFE AS i)
                    THEN 1 ELSE 0 END AS DansLeRessort
        FROM v2.ETABLISSEMENT AS et
        LEFT JOIN v2.ACTIVITE AS ac ON ac.ACTVT_ID_ACTVT = et.ETBLS_ID_ACTVT
        LEFT JOIN v2.ORIGINE_FONDS AS ofd ON ofd.R_ORIGINEFON_VALEUR = et.ETBLS_ORIGINE_FONDS
        LEFT JOIN v2.MODE_EXPLOITATION AS me ON me.R_MODEEXPLOI_VALEUR = et.ETBLS_MODE_EXPLOITATION
        WHERE et.ETBLS_ID_DSRCS = @id AND et.ETBLS_SUPPRIME = 0 AND et.ETBLS_TYPE_ADRESSE IN ('SPM', 'HRM', 'EPP', 'EPM', 'ESM', 'APA', 'EC')
        ORDER BY et.ETBLS_ID_ETBLS
        """;

    private const string RequeteAdresses = """
        SELECT a.Id, a.TypeSpecial, a.ValeurSpecial, a.PreAdresse, a.NumeroVoie, a.ComplementNumero, tv.R_TYPEVOIE_LIBELLE_ECRAN AS Voie, a.NomVoie,
               a.BoitePostale, a.SuiteAdresse, a.CodePostal, a.Localite, a.Cedex, a.Pays, py.R_PAYS_LIBELLE_ECRAN AS LibellePays
        FROM rec.Adresse AS a
        LEFT JOIN v2.TYPE_VOIE AS tv ON tv.R_TYPEVOIE_VALEUR = a.TypeVoie
        LEFT JOIN v2.PAYS AS py ON py.R_PAYS_VALEUR = a.Pays
        WHERE a.Id IN (/*ids*/)
        """;

    // Les memes colonnes d'adresse, sous les memes noms : une seule mise en forme (Ligne).
    private const string RequeteGreffes = """
        SELECT g.R_CODEGREFFE_VALEUR, g.R_CODEGREFFE_NOM_GREFFE, g.R_CODEGREFFE_VILLE, NULL AS TypeSpecial, NULL AS ValeurSpecial, NULL AS PreAdresse,
               g.R_CODEGREFFE_NUM_VOIE AS NumeroVoie, g.R_CODEGREFFE_COMPLEMENT_NO AS ComplementNumero, tv.R_TYPEVOIE_LIBELLE_ECRAN AS Voie,
               g.R_CODEGREFFE_NOM_VOIE AS NomVoie, g.R_CODEGREFFE_BOITE_POSTALE AS BoitePostale, g.R_CODEGREFFE_SUITE_ADRESSE AS SuiteAdresse,
               g.R_CODEGREFFE_CODE_POSTAL AS CodePostal, g.R_CODEGREFFE_LOCALITE_POSTALE AS Localite, g.R_CODEGREFFE_CEDEX AS Cedex,
               NULL AS Pays, NULL AS LibellePays
        FROM v2.CODE_GREFFE AS g
        LEFT JOIN v2.TYPE_VOIE AS tv ON tv.R_TYPEVOIE_VALEUR = g.R_CODEGREFFE_TYPE_VOIE
        WHERE g.R_CODEGREFFE_VALEUR IN (@a, @b)
        """;

    private sealed record Etablissement(string Type, int Ordre, string CodeGreffe, int? IdAdresse, DateTime? Debut, string NomCommercial, string Enseigne,
                                        string Activite, string Origine, string Exploitation, bool DansLeRessort);

    /// <summary>Le dossier RCS <paramref name="numero"/> (blancs retirés) de la base du greffe <paramref name="greffe"/> ; null si aucun ne
    /// le porte.</summary>
    public static async Task<DossierLu?> LireAsync(SqlConnection baseGreffe, string greffe, string numero, CancellationToken ct)
    {
        int id;
        int? adresseInscrit;
        string gestion, type, siren, designation, siegeEtranger;
        bool morale;
        IdentiteDossierLue identite;
        PersonnePhysiqueLue? physique;
        await using (var r = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@numero", CriteresConsultation.Numero(numero))))
        {
            if (!await r.ReadAsync(ct)) return null;
            string T(string c) => FormeLigne.Texte(r, c).Trim();
            string Premier(string a, string b) => T(a) is { Length: > 0 } v ? v : T(b);
            id = Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture);
            (gestion, type, siren, siegeEtranger) = (T("NumeroGestion"), T("TypeRcs"), T("Siren"), T("R_FORMEJURID_SIEGE_ETRANGER"));
            morale = r["INSPM_ID_INSPM"] is not DBNull;
            var estPhysique = !morale && r["INSPP_ID_INSPP"] is not DBNull;
            adresseInscrit = estPhysique ? CriteresConsultation.EntierDe(r, "INSPP_ID_ADRBS") : null;
            var nomPrenom = $"{Premier("INSPP_NOM_USAGE", "INSPP_PATRONYME")} {Premier("INSPP_PRENOM_USAGE", "INSPP_PRENOMS_ETAT_CIVIL")}".Trim();
            designation = (morale ? T("INSPM_DENOMINATION_USAGE") : nomPrenom) is { Length: > 0 } nom ? nom : T("NomEntreprise");
            physique = !estPhysique ? null : new PersonnePhysiqueLue(
                $"{Premier("INSPP_PATRONYME", "INSPP_NOM_USAGE")} {Premier("INSPP_PRENOMS_ETAT_CIVIL", "INSPP_PRENOM_USAGE")}".Trim(),
                T("INSPP_NOM_USAGE") == T("INSPP_PATRONYME") ? "" : T("INSPP_NOM_USAGE"),
                Naissance(FormeLigne.DateDe(r, "INSPP_DATE_NAISSANCE"), T("INSPP_LIEU_NAISSANCE"), T("INSPP_DEPARTEMENT_NAISS"),
                          T("INSPP_PAYS") is "" or "FRA" ? "" : T("R_PAYS_LIBELLE_ECRAN")),
                T("R_NATIONALIT_LIBELLE_ECRAN"), "");
            identite = new IdentiteDossierLue(T("Forme"), T("INSPM_SIGLE"), morale ? T("INSPM_NOM_COMMERCIAL") : T("INSPP_NOM_COMMERCIAL"),
                T("R_CIVILITE_LIBELLE_ECRAN"), "", T("NumeroAnterieur"), FormeLigne.DateDe(r, "DateImmatriculation"), FormeLigne.DateDe(r, "DateCessation"),
                FormeLigne.DateDe(r, "DateRadiation"), FormeLigne.DateDe(r, "DateMaj"));
        }

        var etablissements = await EtablissementsAsync(baseGreffe, id, ct);
        var siege = morale ? etablissements.FirstOrDefault(e => e.Type is "SPM" or "HRM") : null;
        // EtablissementPremierEtblsRessort (DossierRCS.cs:934-950) : HRM n'en est jamais un.
        var premier = etablissements.Where(e => e.DansLeRessort && e.Type != "HRM")
                                    .OrderBy(e => e.Type switch { "EPP" or "EPM" or "ESM" or "APA" => 1, "EC" => 2, _ => 3 }).ThenBy(e => e.Ordre)
                                    .FirstOrDefault();

        var adresses = await AdressesAsync(baseGreffe, [siege?.IdAdresse, premier?.IdAdresse, adresseInscrit], ct);
        string Adresse(int? idAdresse) => idAdresse is { } a && adresses.TryGetValue(a, out var lue) ? lue.Texte : "";
        // InscritPM.IsSiegeEtranger : toujours (1), ou parfois (2) quand le siege est au greffe « 9999 » ou hors de France.
        var etranger = siegeEtranger == "1" || (siegeEtranger == "2" && siege is not null
            && (siege.CodeGreffe == "9999" || (siege.IdAdresse is { } s && adresses.TryGetValue(s, out var lieu) && lieu.Pays != "FRA")));
        var referent = morale && type != "AC" && type.EndsWith('1') && !etranger ? siege : premier;

        // Le siege hors ressort est immatricule ailleurs : sa ville, pas celle de ce greffe.
        var codeRegistre = siege is { CodeGreffe.Length: > 0, DansLeRessort: false } ? siege.CodeGreffe : greffe;
        var greffes = await GreffesAsync(baseGreffe, greffe, codeRegistre, ct);
        var enTete = greffes.GetValueOrDefault(greffe, new GreffeLu("", "", ""));
        var registre = string.Concat(gestion.Where(char.IsAsciiLetter)) switch { "AC" => "RSAC", "I" => "RSEIRL", _ => "RCS" };
        return new DossierLu(id, gestion, siren, designation, identite with { Adresse = Adresse(referent?.IdAdresse) },
            await LecteurKbisInterne.ExtraitKbisAsync(baseGreffe, id, ct),
            new ComplementKbisLu(enTete, registre, type.EndsWith('2'), greffes.GetValueOrDefault(codeRegistre, enTete).Ville, Adresse(siege?.IdAdresse),
                physique is null ? null : physique with { Domicile = Adresse(adresseInscrit) },
                premier is null ? null : new EtablissementLu(Adresse(premier.IdAdresse), premier.NomCommercial, premier.Enseigne, premier.Activite, premier.Debut,
                                                             premier.Origine, premier.Exploitation)));
    }

    /// <summary>« le 29/06/2008 à GRENOBLE (38) », comme le modèle infoNaissance de la feuille nationale ; le pays, hors de France.</summary>
    private static string Naissance(DateTime? date, string lieu, string departement, string pays)
        => Joindre(date is null ? "" : $"le {FormeLigne.Date(date)}", lieu.Length == 0 ? "" : $"à {lieu}",
                   lieu.Length == 0 || departement.Length == 0 ? "" : $"({departement})", pays.Length == 0 ? "" : $"({pays})");

    private static string Joindre(params string[] morceaux) => string.Join(" ", morceaux.Where(x => x.Length > 0));

    private static async Task<List<Etablissement>> EtablissementsAsync(SqlConnection baseGreffe, int id, CancellationToken ct)
    {
        var lus = new List<Etablissement>();
        await using var r = await LectureV2.LireAsync(baseGreffe, RequeteEtablissements, ct, new SqlParameter("@id", id));
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        while (await r.ReadAsync(ct))
            lus.Add(new Etablissement(T("ETBLS_TYPE_ADRESSE"), CriteresConsultation.EntierDe(r, "ETBLS_NUM_ORDRE") ?? 0, T("ETBLS_CODE_GREFFE"),
                CriteresConsultation.EntierDe(r, "ETBLS_ID_ADRBS"), FormeLigne.DateDe(r, "ETBLS_DATE_DEBUT"), T("ETBLS_NOM_COMMERCIAL"), T("ETBLS_ENSEIGNE"),
                T("ACTVT_ACTIVITE_DECLAREE"), T("Origine"), T("Exploitation"), Convert.ToInt32(r["DansLeRessort"], CultureInfo.InvariantCulture) == 1));
        return lus;
    }

    /// <summary>Ces adresses, sur une ligne, et leur pays. « Informations du dossier » lit les siennes ici : une adresse s'écrit de la même façon
    /// dans le bandeau, sur l'extrait et dans la fiche.</summary>
    internal static async Task<Dictionary<int, (string Texte, string Pays)>> AdressesAsync(SqlConnection baseGreffe, IEnumerable<int?> ids, CancellationToken ct)
    {
        var lues = new Dictionary<int, (string, string)>();
        var cles = ids.OfType<int>().Distinct().ToArray();
        if (cles.Length == 0) return lues;
        await using var r = await LectureV2.LireAsync(baseGreffe, RequeteAdresses.Replace("/*ids*/", string.Join(", ", cles), StringComparison.Ordinal), ct);
        while (await r.ReadAsync(ct)) lues[Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture)] = (Ligne(r), FormeLigne.Texte(r, "Pays").Trim());
        return lues;
    }

    private static async Task<Dictionary<string, GreffeLu>> GreffesAsync(SqlConnection baseGreffe, string greffe, string registre, CancellationToken ct)
    {
        var lus = new Dictionary<string, GreffeLu>(StringComparer.Ordinal);
        await using var r = await LectureV2.LireAsync(baseGreffe, RequeteGreffes, ct, new SqlParameter("@a", greffe), new SqlParameter("@b", registre));
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        while (await r.ReadAsync(ct)) lus[T("R_CODEGREFFE_VALEUR")] = new GreffeLu(T("R_CODEGREFFE_NOM_GREFFE"), T("R_CODEGREFFE_VILLE"), Ligne(r));
        return lus;
    }

    /// <summary>L'adresse de la ligne lue, sur une ligne : l'ordre et les mots de AdresseBase.ReturnAdresseCompleteMinouMaj.</summary>
    private static string Ligne(SqlDataReader r)
    {
        string T(string c) => FormeLigne.Texte(r, c).Trim();
        var special = T("TypeSpecial") switch { "T" => "Toque", "C" => "Case", "B" => "Boîte Greffe", "O" => "Boîte Ordre", _ => "" };
        if (special.Length > 0 && T("ValeurSpecial").Length > 0) special += " n° " + T("ValeurSpecial");
        var cedex = T("Cedex") switch { "" => "", "." => "CEDEX", var n => "CEDEX " + n };
        return Joindre(special, T("PreAdresse"), T("NumeroVoie"), T("ComplementNumero"), T("Voie"), T("NomVoie"),
                       T("BoitePostale") is { Length: > 0 } bp ? "BP " + bp : "", T("SuiteAdresse"), T("CodePostal"), T("Localite"), cedex,
                       T("Pays") is "" or "FRA" ? "" : T("LibellePays"));
    }
}
