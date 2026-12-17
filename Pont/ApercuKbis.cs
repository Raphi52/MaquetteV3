using System.Globalization;

namespace RigV3Desktop.Pont;

/// <summary>Une ligne de l'extrait : son titre (colonne en italique) et sa valeur.</summary>
public sealed record LigneKbisVue(string Titre, string Libelle);

/// <summary>Une section de l'extrait, avec ses seules lignes renseignees.</summary>
public sealed record SectionKbisVue(string Titre, LigneKbisVue[] Lignes);

/// <summary>Ce que l'apercu Kbis affiche, valeurs deja mises en forme.</summary>
/// <param name="Fraicheur">La date du jour, « dd/MM/yyyy ».</param>
/// <param name="Horodatage">L'heure du rendu, « dd/MM/yyyy HH:mm:ss », au pied de page.</param>
public sealed record VueKbis(string GreffeLibelle, string GreffeAdresse, string Gestion, string Fraicheur,
                             SectionKbisVue[] Sections, string VilleRcs, string Horodatage, string Numero)
{
    /// <summary>L'en-tête de la feuille nationale, pour l'extrait d'un vrai dossier ; null sur la démonstration.</summary>
    public EnTeteNationalVue? National { get; init; }
}

/// <summary>L'en-tête de l'extrait d'un vrai dossier, au registre qui le tient (RCS, agents commerciaux, EIRL).</summary>
/// <param name="Registre">« Registre du Commerce et des Sociétés ».</param>
/// <param name="Sigle">« R.C.S. ».</param>
public sealed record EnTeteNationalVue(string Titre, string Registre, string Sigle);

/// <summary>
/// Ce que la base du greffe sait d'un VRAI dossier et que le formulaire ne demande pas (Pont/ApercuKbisDossier.cs ;
/// Serveur/Socle/EcransMain/LectureDossier.cs). Avec lui, l'extrait porte les lignes et les libellés de la feuille nationale de
/// RIG v2 (wwwroot/kbis, KbisFromXMLHarmoniseXMLPreformat) ; sans lui, celui de la démonstration ne change pas.
/// </summary>
/// <param name="Greffe">Le greffe qui tient le dossier : jamais le repli d'Amiens.</param>
/// <param name="Registre">« RCS », « RSAC » ou « RSEIRL ».</param>
/// <param name="VilleRegistre">La ville du greffe qui a immatriculé le siège.</param>
/// <param name="Physique">La personne physique ; null pour une personne morale.</param>
public sealed record ComplementKbis(Greffe Greffe, string Registre, bool Secondaire, string VilleRegistre, string Radiation, PersonnePhysiqueKbis? Physique,
                                    string AdresseEtablissement, string NomCommercial, string Enseigne);

public sealed record PersonnePhysiqueKbis(string NomPrenoms, string NomUsage, string Naissance, string Nationalite, string Domicile);

/// <summary>
/// Pont de l'apercu d'un extrait Kbis (web/src/composants/ApercuKbis.tsx), mise
/// en page NATIONALE de RIG v2.
///
/// Les regles du @code de Components/ApercuKbis.razor sont DEPLACEES ici telles
/// quelles : greffe tire du code greffe saisi, dates relues en culture invariante,
/// capital en « N2 » fr-FR, section sans ligne renseignee non affichee (comme la
/// XSL). Les VALEURS viennent du formulaire par la fonction <c>Lire</c> de
/// l'accueil, qui ne traverse pas vers React : la coquille appelle <see cref="Vue"/>
/// a chaque rendu (chaque frappe re-rend l'extrait) et passe le resultat a React.
/// Metier/ n'est pas modifie.
/// </summary>
public static class ApercuKbis
{
    /// <param name="forme">La forme juridique de l'affaire (INSCRIT_PM.FORME_JURIDIQUE_UTI), celle que
    /// la puce « Forme juridique » du bandeau montre : la fiche sommaire, ecrasee par ce qu'une tache a
    /// ecrit. Vide si l'affaire n'en a pas -- la ligne disparait. Le « Type de dossier » du formulaire
    /// (Personne morale...) n'est PAS une forme juridique : le Kbis l'imprimait a sa place jusqu'au
    /// 20/11/2026 (004176 : « Personne morale » sur le Kbis, « Societe civile immobiliere » au bandeau).</param>
    /// <param name="reel">Ce qu'un vrai dossier y ajoute ; null pour la démonstration.</param>
    public static VueKbis Vue(string numero, string siren, string denomination, string forme,
                              Func<string, string, string> lire, ComplementKbis? reel = null)
    {
        string Val(string etape, string colonne, string defaut = "")
        {
            var v = lire(etape, colonne);
            return string.IsNullOrWhiteSpace(v) ? defaut : v;
        }

        // L'entete vient du champ « Code greffe » du formulaire (colonne v2
        // ETABLISSEMENT.CODE_GREFFE). Tant qu'il n'est pas saisi, le greffe par
        // defaut (Amiens) tient lieu de repli : l'entete ne se vide jamais.
        // Un vrai dossier porte le greffe de sa base.
        var greffeDuDossier = reel?.Greffe ?? Greffes.Trouver(Val("SIEGE", "ETBLS_CODE_GREFFE"));
        var villeRcs = greffeDuDossier.Ville;

        string Capital()
        {
            var montant = Val("CAPITAL", "CPTL_MONTANT");
            if (montant.Length == 0) return "";
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var texte = decimal.TryParse(montant, NumberStyles.Number, CultureInfo.InvariantCulture, out var m)
                ? m.ToString("N2", fr) : montant;
            var variable = Val("CAPITAL", "CPTL_VARIABLE") == "Oui" ? " (variable)" : "";
            return $"{texte} {Val("CAPITAL", "CPTL_MONNAIE", "EUR")}{variable}";
        }

        var enTete = EnTete(reel);
        // Les lignes d'un vrai dossier que la démonstration n'a pas : sans valeur, une ligne ne s'affiche pas.
        var radiee = ("Immatriculation radiée le", reel?.Radiation ?? "");
        (string, string)[] etablissement =
        [
            ("Adresse de l'établissement", reel?.AdresseEtablissement ?? ""),
            ("Nom commercial", reel?.NomCommercial ?? ""),
            ("Enseigne", reel?.Enseigne ?? ""),
        ];
        var sections = new[]
        {
            // Une personne physique n'a ni dénomination, ni forme, ni capital, ni siège.
            reel?.Physique is { } personne ? Section("IDENTIFICATION DE LA PERSONNE PHYSIQUE",
            [
                ("Immatriculation au RCS, numero", Immatriculation(siren, reel, enTete!)),
                ("Date d'immatriculation", Date(Val("IDENTITE", "DSSRC_DATE_IMMAT"))),
                radiee,
                ("Nom, prénoms", personne.NomPrenoms),
                ("Nom d'usage", personne.NomUsage),
                ("Date et lieu de naissance", personne.Naissance),
                ("Nationalité", personne.Nationalite),
                ("Domicile personnel", personne.Domicile),
            ])
            : Section("IDENTIFICATION DE LA PERSONNE MORALE",
            [
                ("Immatriculation au RCS, numero", reel is null ? siren + " R.C.S. " + villeRcs : Immatriculation(siren, reel, enTete!)),
                ("Date d'immatriculation", Date(Val("IDENTITE", "DSSRC_DATE_IMMAT"))),
                radiee,
                ("Denomination ou raison sociale", Val("IDENTITE", "INSPM_DENOMINATION_STATUT", denomination)),
                ("Forme juridique", forme),
                ("Capital social", Capital()),
                ("Adresse du siege", Val("SIEGE", "ETBLS_ID_ADRBS")),
                ("Date de debut", Date(Val("SIEGE", "ETBLS_DATE_DEBUT"))),
            ]),
            Section("GESTION, DIRECTION, ADMINISTRATION, CONTROLE, ASSOCIES OU MEMBRES",
            [
                ("Qualite", Val("DIRIGEANTS", "DRGNT_FONCTION_DIRIGEANT")),
                ("Date d'entree en fonction", Date(Val("DIRIGEANTS", "DRGNT_DATE_ENTREE"))),
                ("SIREN", Val("DIRIGEANTS", "DRGNT_NUM_SIREN")),
            ]),
            Section("RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL",
            [
                .. etablissement,
                ("Activite(s) exercee(s)", Val("ACTIVITE", "ACTVT_ACTIVITE_DECLAREE")),
                ("Date de commencement d'activite", Date(Val("ACTIVITE", "ACTVT_DATE_DEBUT"))),
                ("Code NAF", Val("ACTIVITE", "ACTVT_CODE_NAF")),
                ("Origine du fonds ou de l'activite", Val("SIEGE", "ETBLS_ORIGINE_FONDS")),
                ("Mode d'exploitation", Val("SIEGE", "ETBLS_MODE_EXPLOITATION")),
            ]),
        };

        return new VueKbis(
            greffeDuDossier.Libelle, greffeDuDossier.Adresse,
            Val("IDENTITE", "DSSRC_NUM_GESTION", "—"),
            DateTime.Today.ToString("dd/MM/yyyy"),
            (reel is null ? sections.OfType<SectionKbisVue>() : sections.OfType<SectionKbisVue>().Select(s => Nationale(s, reel.Registre))).ToArray(),
            villeRcs, DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"), numero) { National = enTete };
    }

    /// <summary>« 908 738 420 R.C.S. Grenoble » : la ville est celle du greffe qui a immatriculé le siège. Vide sans SIREN.</summary>
    private static string Immatriculation(string siren, ComplementKbis reel, EnTeteNationalVue enTete)
        => siren.Length == 0 ? "" : $"{siren} {enTete.Sigle} {(reel.VilleRegistre.Length > 0 ? reel.VilleRegistre : reel.Greffe.Ville)}".TrimEnd();

    /// <summary>Le titre et le registre de la feuille nationale (ses clés titre-RCS, titre-RCS-SEC, titre-RSAC, titre-RSEIRL).</summary>
    private static EnTeteNationalVue? EnTete(ComplementKbis? reel) => reel?.Registre switch
    {
        null => null,
        "RSAC" => new("EXTRAIT D'IMMATRICULATION AU REGISTRE SPECIAL DES AGENTS COMMERCIAUX", "Registre Spécial des Agents Commerciaux", "R.S.A.C."),
        "RSEIRL" => new("EXTRAIT D'IMMATRICULATION AU REGISTRE SPECIAL DES ENTREPRENEURS INDIVIDUELS A RESPONSABILITE LIMITEE",
                        "Registre Spécial des Entrepreneurs Individuels à Responsabilité Limitée", "R.S.E.I.R.L."),
        _ => new($"EXTRAIT D'IMMATRICULATION {(reel.Secondaire ? "SECONDAIRE" : "PRINCIPALE")} AU REGISTRE DU COMMERCE ET DES SOCIETES",
                 "Registre du Commerce et des Sociétés", "R.C.S."),
    };

    /// <summary>Les libellés que la démonstration écrit sans accent, tels que la feuille nationale les porte (ses clés info-*).</summary>
    private static readonly Dictionary<string, string> TitresNationaux = new(StringComparer.Ordinal)
    {
        ["Denomination ou raison sociale"] = "Dénomination ou raison sociale", ["Adresse du siege"] = "Adresse du siège", ["Date de debut"] = "Date de début",
        ["Qualite"] = "Qualité", ["Date d'entree en fonction"] = "Date d'entrée en fonction", ["Activite(s) exercee(s)"] = "Activité(s) exercée(s)",
        ["Date de commencement d'activite"] = "Date de commencement d'activité", ["Origine du fonds ou de l'activite"] = "Origine du fonds ou de l'activité",
    };

    private static SectionKbisVue Nationale(SectionKbisVue section, string registre)
        => section with
        {
            Lignes = [.. section.Lignes.Select(l => l with
            {
                Titre = l.Titre == "Immatriculation au RCS, numero" ? $"Immatriculation au {registre}, numéro" : TitresNationaux.GetValueOrDefault(l.Titre, l.Titre),
            })],
        };

    private static string Date(string v)
        => DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("dd/MM/yyyy") : v;

    // Comme la XSL : une section sans aucune ligne renseignee n'est pas affichee,
    // et une ligne sans libelle non plus.
    private static SectionKbisVue? Section(string titre, (string Titre, string Libelle)[] lignes)
    {
        var pleines = lignes.Where(l => !string.IsNullOrWhiteSpace(l.Libelle))
                            .Select(l => new LigneKbisVue(l.Titre, l.Libelle)).ToArray();
        return pleines.Length == 0 ? null : new SectionKbisVue(titre, pleines);
    }
}
