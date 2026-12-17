using System.Globalization;
using System.Xml.Linq;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// La composition de l'extrait Kbis d'un dossier, celle que RIG v2 garde dans KBIS_XML : les mêmes éléments, aux mêmes noms, faits des mêmes
/// tables (LectureExtraitKbis.cs). FeuilleNationaleKbis.cs en tire les lignes imprimées. Passer par cette composition plutôt que d'écrire les
/// lignes tout de suite permet de comparer chaque moitié à RIG v2 : celle-ci au XML qu'il garde, l'autre à ce que sa feuille en imprime
/// (tests/EcransMainBaseCheck/ExtraitKbisV2.cs).
///
/// SOURCE (ancien RIG ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier) : _Dossier\DossierRCS.cs:2848-3170 (GetKbisXmlExtrait et ses
/// parties), _Dossier\InscritPM.cs:429-534, _Dossier\InscritPP.cs, _Dossier\Capital.cs:54, _Dossier\AffectationPatrimoine.cs:158,
/// Dirigeant\Dirigeant.cs:466-556, DirigeantPP.cs:410, RepresentantPM.cs:405, Etablissement\Etablissement.cs:910-1075, BrancheActivite.cs:277,
/// Entourage.cs:435-500, EtablissementsHorsRessort.cs:222, Mention\MentionObservation.cs:400, ADRESSE\AdresseBase.cs:1097, KBisXml\DossierXml.cs:33-407.
///
/// Laissé de côté, parce que la feuille ne l'imprime pas : dépôts, bilans, historique, bénéficiaires effectifs, éléments « Fermeture »,
/// « Sexe », codes INSEE. Et les intervenants d'une mention de transformation transfrontalière (codes K700 à K703, MentionObservation.cs:418) :
/// aucun des 470 extraits gardés sur RIG_DEV n'en a.
/// </summary>
internal sealed class ComposeurExtraitKbis
{
    private readonly TablesExtrait t;
    private readonly Rangee dossier;
    private readonly bool type1, morale, radie;
    private readonly string type;

    private ComposeurExtraitKbis(TablesExtrait tables)
    {
        (t, dossier) = (tables, tables.Dossier);
        type = dossier.T("TypeRcs");
        type1 = type == "AC" || type.EndsWith('1');
        morale = t.Morale;
        radie = dossier.D("DateRadiation") is not null;
    }

    public static XElement Composer(TablesExtrait tables) => new ComposeurExtraitKbis(tables).Dossier();

    // ================= Les briques =================

    /// <summary>Un élément qui a du contenu ; null sinon, et un null ne s'écrit pas (comme la sérialisation de RIG v2).</summary>
    private static XElement? X(string nom, params object?[] contenu)
    {
        var plein = contenu.Where(c => c is not null).ToArray();
        return plein.Length == 0 ? null : new XElement(nom, plein);
    }

    private static XElement? V(string nom, string valeur) => valeur.Length == 0 ? null : new XElement(nom, valeur);
    private static XElement? J(string nom, DateTime? jour) => jour is { } j ? new XElement(nom, j.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) : null;
    private static XElement Oui(string nom, bool valeur) => new(nom, valeur ? "true" : "false");

    /// <summary>Un code et son libellé (DossierXml.cs:33) : « IMPO » est une valeur que RIG v2 ne transmet pas.</summary>
    private static XElement? Code(string nom, string code, string libelle) => code is "" or "IMPO" ? null : new XElement(nom, new XElement("Code", code), new XElement("Libelle", libelle));

    /// <summary>L'origine du fonds et le mode d'exploitation sont obligatoires : « Divers » à défaut (DossierXml.cs:225 et 283).</summary>
    private static XElement CodeOuDivers(string code, string libelle) => Code("Type", code, libelle) ?? Code("Type", "DIV", "Divers")!;

    private static XElement? Greffe(string nom, Rangee r) => r.T("CodeGreffe").Length == 0 && r.T("VilleGreffe").Length == 0 ? null
        : new XElement(nom, new XElement("Code", r.T("CodeGreffe")), new XElement("Libelle", r.T("VilleGreffe")));

    private static XElement? Siren(string siren) => siren.Length == 9 && siren.All(char.IsAsciiDigit) ? new XElement("Siren", siren) : null;

    // ================= Les adresses et les communes =================

    /// <param name="franceADefaut">Le pays est forcé à la France s'il est vide (dossier radié, établissement supprimé, entourage).</param>
    private XElement? Adresse(string nom, int? id, bool franceADefaut = false)
    {
        if (id is not { } cle || t.Adresses.GetValueOrDefault(cle) is not { } a) return null;
        string Ligne(params string[] morceaux) => string.Join(' ', morceaux.SelectMany(m => a.T(m).Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        var suite = string.Join(' ', new[] { a.T("BoitePostale") is { Length: > 0 } bp ? "BP " + bp : "", a.T("SuiteAdresse") }.Where(m => m.Length > 0));
        var (codePostal, ville) = (a.T("CodePostal"), Commune(LectureExtraitKbis.Ville(a), "", a.T("CodePostal")));
        XElement?[] lignes = [V("Ligne1", a.T("PreAdresse")), V("Ligne2", Ligne("NumeroVoie", "ComplementNumero", "Voie", "NomVoie")), V("Ligne3", suite),
            codePostal.Length <= 6 ? V("CodePostal", codePostal) : null, V("BureauDistributeur", codePostal.Length <= 6 ? ville : $"{codePostal} {ville}")];
        if (lignes.All(l => l is null)) return null;
        return X(nom, [.. lignes, a.T("Pays").Length == 0 && franceADefaut ? Code("Pays", "FR", "France") : Code("Pays", a.T("CodePaysKbis"), a.T("PaysKbis"))]);
    }

    /// <summary>Le nom d'une commune en minuscules accentuées (TableRef\COMMUNE.cs:330) : celui de la table COMMUNE, dans le département du lieu
    /// de naissance ou du code postal ; à défaut, une majuscule à chaque mot.</summary>
    private string Commune(string nom, string departement, string codePostal)
    {
        if (nom.Length == 0) return "";
        var debut = codePostal.Length >= 3 && codePostal[..2] is "97" or "98" ? codePostal[..3] : codePostal.Length >= 2 ? codePostal[..2] : codePostal;
        var trouvee = t.Communes[LectureExtraitKbis.NomDeCommune(nom)].FirstOrDefault(c => departement.Length > 0 ? c.T("Departement") == departement
            : c.T("CodePostal").StartsWith(debut, StringComparison.Ordinal));
        return trouvee?.T("NomMinuscule") is { Length: > 0 } minuscule ? minuscule : Majuscules(nom);
    }

    private static readonly HashSet<string> MotsEnMinuscules = ["en", "et", "sur", "de", "du", "des", "au", "aux", "le", "la", "les", "un", "une", "qui", "par", "née"];
    private static readonly HashSet<string> MotsEnMajuscules = ["scp", "sarl", "sci", "rn", "zi", "za", "zac", "bp", "ii", "iii", "iv", "vi", "vii", "viii", "ix", "xi", "xii",
        "xiii", "xiv", "xv", "xvi", "xvii", "xviii", "xix", "xx", "xxi"];

    /// <summary>« SAINT-MARTIN D'HERES » → « Saint-Martin d'Heres » (AmiSystem\AmiString.cs:569) : une lettre seule avant une apostrophe reste
    /// en minuscule.</summary>
    private static string Majuscules(string texte)
    {
        var mots = string.Concat(texte.Trim().ToLower(CultureInfo.GetCultureInfo("fr-FR")).Select(c => c is '-' or '\'' or ',' or '.' or '"' ? $" {c} " : c.ToString())).Split(' ');
        for (var i = 0; i < mots.Length; i++)
        {
            var mot = mots[i];
            if (mot.Length == 0) continue;
            if (MotsEnMajuscules.Contains(mot)) mots[i] = mot.ToUpperInvariant();
            else if (i == 0 || (!MotsEnMinuscules.Contains(mot) && (mot.Length > 1 || i == mots.Length - 1 || (mots[i + 1] != "'" && mots[i - 1] != "'"))))
                mots[i] = char.ToUpper(mot[0], CultureInfo.GetCultureInfo("fr-FR")) + mot[1..];
        }
        var retour = string.Join(' ', mots);
        foreach (var signe in "-',.\"") retour = retour.Replace($" {signe} ", signe.ToString(), StringComparison.Ordinal);
        return retour;
    }

    // ================= Les personnes =================

    /// <param name="adresse">Le domicile déjà composé ; null s'il n'y en a pas, ou s'il ne doit pas se voir.</param>
    private XElement IdentificationPhysique(Rangee p, XElement? adresse, bool nomSeul = false)
    {
        var (nom, usage, lieu) = (p.T("Patronyme"), p.T("NomUsage"), p.T("LieuNaissance"));
        var arrondissement = p.T("ArrondissementNaissance");
        return X("Identification",
            X("Nom", new XElement("NomPatronymique", nom), usage == nom ? null : V("NomUsage", usage)), new XElement("Prenoms", p.T("Prenoms")),
            nomSeul ? null : V("Pseudonyme", p.T("Pseudonyme")),
            nomSeul ? null : X("DateNaissance", J("Date", p.D("Naissance")) ?? (p.T("AnneeNaissance") is { Length: 4 } annee ? V("Annee", annee) : null)),
            nomSeul || lieu.Length == 0 ? null : X("LieuNaissance", V("DepartementNaissance", p.T("DepartementNaissance")),
                V("LieuNaissance", Commune(lieu, p.T("DepartementNaissance"), "")), arrondissement is "0" or "00" ? null : V("ArrondissementNaissance", arrondissement),
                Code("PaysNaissance", p.T("CodePaysNaissance"), p.T("PaysNaissance"))),
            nomSeul ? null : Code("Nationalite", p.T("CodeNationalite"), p.T("Nationalite")),
            nomSeul ? null : adresse)!;
    }

    private static XElement IdentificationMorale(string denomination, Rangee p, bool associeUnique, IEnumerable<XElement>? sites = null)
        => X("Identification", new XElement("Denomination", denomination), V("Sigle", p.T("Sigle")), Code("FormeJuridique", p.T("CodeForme"), p.T("Forme")), Oui("AssocieUnique", associeUnique), sites)!;

    /// <summary>Immatriculée en France, ou dans un registre étranger (greffe « 9999 »).</summary>
    private static XElement? Immatriculation(Rangee p)
        => p.T("Greffe") != "9999"
            ? X("ImmatriculationFrance", Siren(p.T("Siren")), p.T("Siren").Length > 0 ? new XElement("RegistreImmatriculation", "RCS") : null, Greffe("Greffe", p))
            : X("ImmatriculationEtranger", V("RegistreImmatriculation", p.T("RegistreEtranger")), V("LieuRegistre", p.T("LieuEtranger")), V("NumeroRegistre", p.T("NumeroEtranger")));

    // ================= Le dossier =================

    private XElement Dossier()
    {
        var lettre = string.Concat(dossier.T("NumeroGestion").Where(char.IsAsciiLetter));
        var chiffres = dossier.T("NumeroGestion");
        var numero = new XElement("NumeroGestion", new XElement("Millesime", chiffres.Length >= 4 ? chiffres[..4] : ""), new XElement("Statut", lettre));
        return new XElement("Dossier", new XElement("Identifiant", numero), X("Extrait",
        [
            X("Personne", X("Identifiant", Greffe("Greffe", t.Greffe)),
                X("DonneesInsee", Siren(dossier.T("Siren"))),
                radie ? X("Radiation", J("DateRadiation", dossier.D("DateRadiation"))) : null,
                lettre switch { "AC" => PersonneRsac(), "I" => PersonneRseirl(), _ => PersonneRcs() }),
            .. morale && type1 ? t.Dirigeants.Select(Representant) : [],
            .. Etablissements(),
            .. t.Mentions.Select(Observation),
        ]));
    }

    private XElement? Immatriculation(string nom, string? inscription)
        => X(nom, inscription is null ? null : new XElement("TypeInscription", inscription), J("DateImmatriculation", dossier.D("DateImmatriculation")),
             J("DatePremiereImmatriculation", dossier.D("DatePremiereImmatriculation")));

    private XElement? PersonneRcs()
        => X("PersonneRCS", Immatriculation("ImmatriculationRCS", type1 ? "P" : "S"), Transfert(), Activite(null), morale ? PersonneMorale() : t.Physique ? PersonnePhysique(type1) : null);

    private XElement? PersonneRsac()
    {
        var professionnel = t.Etablissements.Where(e => !e.B("Supprime") && e.T("TypeAdresse") == "APA").OrderBy(e => e.N("Ordre")).FirstOrDefault();
        return X("PersonneRSAC", Immatriculation("ImmatriculationRSAC", null), professionnel is null ? null : V("NomCommercial", professionnel.T("NomCommercial")), professionnel is null ? null : V("Enseigne", professionnel.T("Enseigne")),
            Adresse("AdresseProfessionnelle", professionnel?.N("IdAdresse")), professionnel is null ? null : V("ActivitesPrincipalesExercees", professionnel.T("Activite")),
            Activite(professionnel?.D("Debut")),
            morale ? X("PersonneMorale", IdentificationMorale(dossier.T("INSPM_DENOMINATION_USAGE"), dossier, dossier.B("INSPM_ASSOCIE_UNIQUE")), Capital())
                   : t.Physique ? PersonnePhysique(conjoint: true) : null);
    }

    private XElement? PersonneRseirl() => X("PersonneRSEIRL", Immatriculation("ImmatriculationRSEIRL", null), t.Physique ? PersonnePhysique(conjoint: true) : null);

    private XElement? Activite(DateTime? debut)
        => X("Activite", Oui("SansActiviteDepuisImmatriculation", dossier.B("ProvisoirementSans")), J("DateDebutActivite", debut), J("DateCessationActivite", dossier.D("DateCessation")));

    private XElement? PersonneMorale()
    {
        var cloture = dossier.T("INSPM_CLOTURE_STATUTAIRE");
        var clotureLue = type1 && cloture.Length == 4 && cloture.All(char.IsAsciiDigit);
        var duree = dossier.D("INSPM_EXPIRATION_PM") is { } fin && !dossier.B("INSPM_ABSENCE_DUREE") ? J("DateFinSociete", fin)
            : dossier.T("INSPM_CODE_DUREE_SOCIETE") == "IL" ? Oui("DureeIllimitee", true) : V("Complement", dossier.T("Duree"));
        bool Societe(string colonne) => type.StartsWith('B') && dossier.B(colonne);
        return X("PersonneMorale",
            IdentificationMorale(dossier.T("INSPM_DENOMINATION_USAGE"), dossier, dossier.B("INSPM_ASSOCIE_UNIQUE"), t.Domaines.Select(d => new XElement("SiteInternet", d.T("Nom")))),
            type1 ? V("ActivitePrincipaleEntreprise", dossier.T("ACTVT_ACTIVITE_DECLAREE")) : null,
            type.StartsWith('C') && t.Premier is { } premier ? Oui(premier.B("ETBLS_COMMERCIAL") ? "ActiviteCommerciale" : "ActiviteCivile", true) : null,
            type1 ? X("Constitution", X("FinSociete", duree)) : null, Capital(),
            clotureLue ? X("DateCloture", new XElement("DateCloture", $"--{cloture[2..]}-{cloture[..2]}"), J("DateClotureExceptionnelle", t.PremiereCloture)) : null,
            X("Indicateurs", dossier.B("INSPM_CARENCE_DIRI") ? Oui("CarenceGerance", true) : null, Societe("INSPM_ECO_SOCI_SOLI") ? Oui("EconomieSocialeSolidaire", true) : null,
                Societe("INSPM_SOCI_A_MISSION") ? Oui("SocieteAMission", true) : null),
            V("EUIDSiegeFR", dossier.T("Euid")));
    }

    private XElement? Capital()
    {
        var (montant, minimum, variable) = (dossier.M("CPTL_MONTANT"), dossier.M("CPTL_MINIMUM_STATUTAIRE"), dossier.B("CPTL_VARIABLE"));
        static XElement? Somme(string nom, decimal? somme) => somme is { } s ? new XElement(nom, s.ToString(CultureInfo.InvariantCulture)) : null;
        return !type1 || (montant is null && !(variable && minimum is not null)) ? null
            : X("Capital", new XElement("Type", variable ? "V" : "F"), Somme("Montant", variable ? minimum ?? montant : montant), variable ? Somme("MontantActuel", montant) : null,
                Code("Devise", dossier.T("CodeMonnaie"), dossier.T("Monnaie")));
    }

    private XElement? PersonnePhysique(bool conjoint)
        => X("PersonnePhysique",
            [
                IdentificationPhysique(dossier, Adresse("AdresseDomicile", dossier.N("IdAdresse"), radie), nomSeul: !type1),
                conjoint && t.Conjoints.FirstOrDefault(c => c.N("MTRMN_ID_INSPP") == dossier.N("INSPP_ID_INSPP")) is { } c ? Conjoint(c) : null,
                X("Indicateurs", Oui("Forain", dossier.B("INSPP_FORAIN"))),
                .. t.Patrimoines.Select(a => X("DeclarationAffectationPatrimoine", Ordre(a.N("AFFPA_NUM_ORDRE")), V("Denomination", a.T("AFFPA_DENOMINATION")), V("Objet", a.T("AFFPA_OBJET")),
                    a.T("AFFPA_DATE_CLOTURE") is { Length: 4 } jour && jour.All(char.IsAsciiDigit) ? new XElement("DateCloture", $"--{jour[2..]}-{jour[..2]}") : null,
                    J("DateRenoncement", a.D("AFFPA_DATE_RENONCEMENT")), Adresse("AdresseActivite", a.N("IdAdresse")))),
            ]);

    private XElement? Conjoint(Rangee c) => X("ConjointCollaborateur", IdentificationPhysique(c, Adresse("AdresseDomicile", c.N("IdAdresse"), radie)));

    /// <summary>Un élément supprimé est rangé à partir de 100 000 ; l'ordre transmis ne dépasse pas 99 999.</summary>
    private static XElement Ordre(int? ordre) => new("OrdreAffichage", ordre is >= 100000 ? ordre - 10000 : ordre ?? 0);

    /// <summary>L'ancien siège d'un autre ressort, le plus récent ; à défaut l'ancien premier établissement français (DossierRCS.cs:3060-3096).</summary>
    private XElement? Transfert()
    {
        if (!type1) return null;
        var ailleurs = t.Etablissements.Where(t.HorsDuRessort).ToList();
        var ancien = ailleurs.LastOrDefault(e => e.T("TypeAdresse") is "ASM" or "AHRM" or "ASP" or "AHRP" or "AEPP"
                         || (e.B("Supprime") && e.T("TypeAdresse") is "SPM" or "HRM" or "HRP" or "EPP"))
                     ?? ailleurs.LastOrDefault(e => e.T("TypeAdresse") == "AEPM" && e.T("ETBLS_CATEGORIE_ETBLS_CFE") == "PEF");
        return ancien is null ? null : X("Transfert", X("TransfertArrivee", Greffe("AncienGreffe", ancien),
            J("DateTransfert", t.Transferts.FirstOrDefault(v => v.N("EVNRC_ID_ACTRC") == ancien.N("ETBLS_ID_ACTRC_FIN"))?.D("EVNRC_DATE_EFFET"))));
    }

    // ================= Les dirigeants =================

    private XElement Representant(Rangee d)
    {
        var societe = d.N("DRGPM_ID_DRGPM");
        return X("Representant", Ordre(d.N("DRGNT_NUM_ORDRE")), Oui("Actif", true),
            X("Fonction", new XElement("OrdreAffichage", 1), Oui("Actif", true),
                new XElement("Qualite", new XElement("Code", d.T("CodeFonction") is "IMPO" ? "" : d.T("CodeFonction")), new XElement("Libelle", d.T("Fonction")))),
            societe is null
                ? d.N("DRGPP_ID_DRGPP") is null ? null : X("PersonnePhysique", Domiciliee(d),
                    t.Conjoints.FirstOrDefault(c => c.N("MTRMN_ID_MTRMN") == d.N("IdConjoint")) is { } c ? Conjoint(c) : null, V("CapaciteEngagerSociete", d.T("Pouvoir")))
                : Morale("PersonneMorale", d, d.B("AssocieUnique"), Permanents(new Queue<Rangee>(t.Representants.Where(r => r.N("RPPM_ID_DRGPM") == societe)))),
            V("Complement", societe is null ? d.T("DRGPP_TEXTE_RPPP") : d.T("DRGPM_TEXTE_RPPM")))!;
    }

    /// <summary>L'identification d'un dirigeant ou d'un représentant permanent, et le signe que la feuille remplace par la mention de
    /// confidentialité quand son adresse est occultée : le domicile est alors vide, jamais lu.</summary>
    private object[] Domiciliee(Rangee p)
        => p.B("Occultee") ? [IdentificationPhysique(p, new XElement("AdresseDomicile")), Oui("OccultationAdresseDomicile", true)]
                           : [IdentificationPhysique(p, Adresse("AdresseDomicile", p.N("IdAdresse"), radie))];

    private XElement? Morale(string nom, Rangee p, bool associeUnique, IEnumerable<XElement> permanents)
        => X(nom, [IdentificationMorale(p.T("Denomination"), p, associeUnique), Immatriculation(p), Adresse("Adresse", p.N("IdAdresse"), radie), .. permanents]);

    /// <summary>RIG v2 tient les représentants à plat ; l'extrait les range : après une personne morale, les suivants la représentent
    /// (Dirigeant.cs:521-556).</summary>
    private List<XElement> Permanents(Queue<Rangee> suite)
    {
        var niveau = new List<XElement>();
        while (suite.TryDequeue(out var r))
            niveau.Add(X("RepresentantPermanent", new XElement("OrdreAffichage", niveau.Count + 1),
                r.B("EstMorale") ? Morale("RepresentantPermanentPM", r, false, Permanents(suite)) : X("RepresentantPermanentPP", Domiciliee(r)))!);
        return niveau;
    }

    // ================= Les établissements =================

    private IEnumerable<XElement?> Etablissements()
    {
        var ordre = 0;
        foreach (var e in t.Transmis)
        {
            ordre++;
            var (genre, supprime) = (e.T("TypeAdresse"), e.B("Supprime"));
            if (t.DansLeRessort(e) || genre == "EC" || (!t.SiegeEtranger && genre == "ESM") || (genre == "AESM" && !t.HorsDuRessort(e)))
                yield return X("Etablissement", DansLeRessort(e, ordre));
            else if (genre is "EPM" or "AEPM" or "ESM" or "AESM" or "AHRM" or "AEC")
                yield return X("Etablissement", X("InscriptionHorsRessortFrance", Greffe("GreffeInscription", e), Oui("EtablissementPrincipal", genre != "AEC"), Oui("Supprime", supprime)));
            else if (!supprime && genre is "SPM" or "HRM" or "HRP" && Adresse("Adresse", e.N("IdAdresse"), radie) is { } siege)
                yield return X("Etablissement", X("SiegeOuEtablissementPrincipalPPHorsRessort", siege, t.Adresses[e.N("IdAdresse")!.Value].T("Pays") == "FRA"
                    ? new XElement("SiegeFrance", Greffe("Greffe", e))
                    : new XElement("SiegeEtranger", X("Immatriculation", V("RegistreImmatriculation", e.T("ETBLS_CODE_REGISTRE_BRIS")), V("LieuRegistre", e.T("ETBLS_LIEU_ETRANGER")),
                                                                         V("NumeroRegistre", e.T("ETBLS_NUM_ETRANGER"))))));
        }
        foreach (var h in type1 ? t.HorsRessort.Where(h => h.T("HRRSS_TYPE_RCS") is "A2" or "I2" or "B2" or "C2" or "D2" or "AC") : [])
        {
            if (h.T("CodeGreffe").Length > 0 && h.T("Greffe") != "9999")
                yield return X("Etablissement", X("InscriptionHorsRessortFrance", Greffe("GreffeInscription", h), Oui("EtablissementPrincipal", false), Oui("Supprime", h.B("Supprime"))));
            else if (h.B("Europe"))
                yield return X("Etablissement", X("InscriptionHorsRessortUE", Adresse("Adresse", h.N("IdAdresse")) ?? X("Adresse", Code("Pays", h.T("CodePays"), h.T("Pays"))),
                    X("Immatriculation", V("RegistreImmatriculation", h.T("HRRSS_CODE_REGISTRE_BRIS")), V("LieuRegistre", $"{h.T("HRRSS_LIEU_REGISTRE")} {h.T("Pays")}".Trim()),
                        V("NumeroRegistre", h.T("HRRSS_NUM_ETRANGER"))), V("Activite", h.T("HRRSS_ACTIVITE")), Oui("Supprime", h.B("Supprime"))));
        }
    }

    private XElement? DansLeRessort(Rangee e, int ordre)
    {
        var genre = e.T("TypeAdresse") switch
        {
            "SPM" or "ASM" or "HRM" or "AHRM" => "SIE",
            "EPM" or "AEPM" or "ESM" or "AESM" or "EPP" or "AEPP" or "HRP" or "AHRP" => "PRI",
            "EC" or "AEC" or "APS" or "AAPS" => "SEC",
            _ => "",
        };
        return X("EtablissementDansRessort",
        [
            new XElement("OrdreAffichage", ordre), new XElement("Type", genre),
            Adresse("Adresse", e.N("IdAdresse"), radie || e.B("Supprime")) ?? X("Adresse", Code("Pays", "FR", "France")),
            e.T("ETBLS_STATUT_LOCAL") switch
            {
                "D" => X("Domiciliataire", V("Denomination", e.T("ETBLS_DOMICILIATAIRE")), Siren(e.T("ETBLS_SIREN_DOMICI")), e.T("CodeGreffeDomiciliation").Length == 0 ? null
                    : new XElement("GreffeImmatriculation", new XElement("Code", e.T("CodeGreffeDomiciliation")), new XElement("Libelle", e.T("VilleDomiciliation")))),
                "P" => X("Domiciliataire", Oui("ProvisoireAuDomicileDuRepresentantLegal", true)),
                _ => null,
            },
            Oui("Ferme", e.B("Supprime")), genre == "SIE" ? null : Fonds(e, 0, e),
            .. genre == "SIE" ? [] : t.Branches.Where(b => b.N("IdEtablissement") == e.N("Id")).Select((b, i) => Fonds(b, i + 1, e)),
        ]);
    }

    /// <summary>L'activité d'un établissement (<paramref name="ordre"/> 0) ou une de ses branches : son fonds, son origine, son exploitation.</summary>
    private XElement? Fonds(Rangee f, int ordre, Rangee etablissement)
    {
        var branche = ordre > 0;
        var (cle, id) = (branche ? "IdBranche" : "IdEtablissement", f.N("Id"));
        Rangee? Lien(List<Rangee> lues, string colonne) => branche ? lues.FirstOrDefault(m => m.N("IdBranche") == id) : f.N(colonne) is { } i ? lues.FirstOrDefault(m => m.N("Id") == i) : null;
        var (mutation, location) = (Lien(t.Mutations, "IdMutation"), Lien(t.Locations, "IdLocation"));
        // Ceux du fonds, puis celui que nomment la mutation et la location ; « IMPO » ne se transmet pas.
        var entourages = t.Entourages.Where(e => e.B("Propre") && e.N(cle) == id)
            .Concat(new[] { mutation, location }.Where(m => m?.N("IdEntourage") is not null).SelectMany(m => t.Entourages.Where(e => e.N("Id") == m!.N("IdEntourage"))))
            .Where(e => e.T("CodeRole") != "IMPO").ToList();
        var origines = entourages.Where(e => e.T("Role") == "PE" && mutation is not null).Concat(entourages.Where(e => e.T("Role") == "LF" && location is not null)).ToList();
        var exploitants = entourages.Where(e => e.T("Role") is not ("PPRO" or "ACQ") && (e.T("Role") != "PE" || mutation is null) && (e.T("Role") != "LF" || location is null)).ToList();
        var complement = V("ComplementInformation", string.Join(' ', new[] { f.T("TexteOrigine"), mutation?.T("TexteActe") ?? "", location?.T("TexteActe") ?? "" }.Where(x => x.Length > 0)));
        var parution = Parution(mutation ?? location);
        var bail = location is null ? null : X("LocationGeranceMandat", J("DateDebut", location.D("Effet")), J("DateFin", location.D("Expiration")),
            new XElement("RenouvellementTaciteReconduction", location.B("Tacite") ? "TACITE" : "AUCUN"), V("Commentaire", location.T("Derogation")));
        var sansOrigine = type.StartsWith('D') && f.T("CodeOrigine").Length == 0 && complement is null && origines.Count == 0 && parution is null && bail is null;
        var exploitation = V("ComplementInformation", f.T("TexteExploitation"));
        // Ambulante : d'une societe ; non sedentaire : d'une personne physique.
        var ambulante = morale ? f.B("Ambulante") : branche && etablissement.B("ETBLS_AMBULANT");
        return X("ActiviteFonds",
        [
            new XElement("OrdreAffichage", ordre), V("NomCommercial", f.T("NomCommercial")), V("Enseigne", f.T("Enseigne")), V("Activite", f.T("Activite")),
            ambulante ? Oui("ActiviteAmbulante", true) : null, f.B("Saisonniere") ? new XElement("ActiviteSaisonniere", "S") : null,
            t.Physique && f.B("Ambulante") ? Oui("NonSedentaire", true) : null, J("DateDebut", f.D("Debut")), .. ConditionsExercice(f, cle),
            Oui("Ferme", etablissement.B("Supprime") && !branche),
            sansOrigine ? null : X("OrigineFondsActivite", [CodeOuDivers(f.T("CodeOrigine"), f.T("Origine")), complement, .. origines.Select(Intervenant), parution, bail]),
            f.T("CodeExploitation").Length == 0 && exploitation is null && exploitants.Count == 0 ? null
                : X("ModeExploitation", [CodeOuDivers(f.T("CodeExploitation"), f.T("Exploitation")), exploitation, .. exploitants.Select(Intervenant)]),
            V("SiteInternet", f.T("ETBLS_NOM_DOMAINE")),
        ]);
    }

    private IEnumerable<XElement?> ConditionsExercice(Rangee f, string cle)
        => f.B("AttentePiece") ? [X("ConditionsExercice", Oui("AttentePiece", true))]
            : t.Conditions.Where(c => c.N(cle) == f.N("Id")).Select(c => X("ConditionsExercice", new XElement("Autorite", c.T("ACTCE_AUTORITE")),
                J("DateDelivrance", c.D("ACTCE_DATE_DELIVRANCE")), J("DateEcheance", c.D("ACTCE_DATE_ECHEANCE"))));

    /// <summary>Le journal d'annonces légales et ses dates (MutationFonds.cs:94-137) : « au », « rectificatif du », « et aussi le ».</summary>
    private static XElement? Parution(Rangee? acte)
    {
        if (acte?.D("Parution") is not { } premiere) return null;
        var (lien, seconde) = (acte.T("LienParution").ToUpperInvariant(), acte.D("Parution2"));
        return X("ParutionJournal", V("Journal", acte.T("Journal")), J("Date", premiere), lien == "AU" ? J("DateFin", seconde) : null, lien == "RE" ? J("DateRectificatif", seconde) : null,
            lien == "ET" && seconde is { } aussi ? new XElement("Complement", "et aussi le " + aussi.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)) : null);
    }

    private XElement? Intervenant(Rangee e, int rang)
    {
        var nomme = e.T("Denomination") is { Length: > 0 } d ? d : $"{e.T("Patronyme")} {e.T("Prenoms")} {e.T("NomUsage")}".Trim();
        return X("Intervenant", new XElement("OrdreAffichage", rang + 1), new XElement("Type", new XElement("Code", e.T("CodeRole")), new XElement("Libelle", e.T("LibelleRole"))),
            Oui("DiffusableExtrait", true),
            e.B("EstPhysique")
                ? X("PersonnePhysique", IdentificationPhysique(e, Adresse("AdresseDomicile", e.N("IdAdresse"), franceADefaut: true)),
                    X("Immatriculation", Siren(e.T("Siren")), e.T("Siren").Length > 0 ? new XElement("RegistreImmatriculation", "RCS") : null, V("LieuRegistre", e.T("VilleGreffe"))))
                : X("PersonneMorale", IdentificationMorale(nomme, e, false), Immatriculation(e), Adresse("Adresse", e.N("IdAdresse"), franceADefaut: true)),
            V("Complement", e.T("Complement")));
    }

    // ================= Les observations =================

    private static XElement? Observation(Rangee m)
    {
        var textes = m.T("Texte").Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        return textes.Length == 0 ? null : X("Observation",
            [new XElement("OrdreAffichage", m.N("MNTOB_NUM_ORDRE") ?? 0), new XElement("TypeAgrege", m.T("TypeAgrege") is { Length: > 0 } genre ? genre : "DIVERS"),
             Oui("RevelableExtraits", m.B("MNTOB_DIFFUSABLE")), V("Numero", m.T("MNTOB_NUM_MENTION")), J("Date", m.D("MNTOB_DATE_MENTION")), .. textes.Select(x => new XElement("Texte", x))]);
    }
}
