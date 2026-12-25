using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Ce que le greffe regle dans RIG v2 (PARAMETRAGE, KBISXML_*) : la version annoncee, celle du schema d'Infogreffe, les beneficiaires.</summary>
public sealed record ReglagesKbis(string VersionSchema = "V2024.03", string Schema = "Centralisation_0.34.xsd", bool AvecBeneficiaires = true)
{
    /// <summary>« Centralisation_0.34.xsd » : 34. A partir de 35, une adresse occultee part avec son signe au lieu du texte de l'article R. 123-54-1.</summary>
    public int Numero => Schema.Split('.') is [_, var n, ..] && int.TryParse(n, out var v) ? v : 0;
}

// ============================================================
// LE KBIS XML COMPLET, celui que le greffe envoie a Infogreffe a chaque changement d'un dossier (lot 16 du plan-9ec7f16d, 23/12/2026).
//
// RIG v2 : DossierRCS.GetKbisXmlDossier (Outils\DLL\RigMetier\_Dossier\DossierRCS.cs:2790-3190) et les parties de chaque classe (Etablissement.cs:902-1090, BrancheActivite.cs:282, Entourage.cs:435,
// Dirigeant.cs:467-560, RepresentantPM.cs:405, InscritPM.cs:429, InscritPP.cs:438, Capital.cs:54, DepotRcs.cs:483-640, Exercice.cs:397, InscriptionRCS.cs:159, MentionObservation.cs:400-460,
// Beneficiaire_Effectif.cs:639-1330, AffectationPatrimoine.cs:158, KBisXml\DossierXml.cs), dans l'ordre des elements de son schema (DossierXmlGenere.cs).
//
// POURQUOI PAS ComposeurExtraitKbis (EcransMain) : lui sert l'extrait IMPRIME. Il laisse de cote ce que la feuille ne dit pas (depots, bilans, historique, beneficiaires, SIRET, NAF, dirigeants
// supprimes) et ne lit pas une adresse occultee. Celui-ci dit tout, dans l'ordre et sous la forme exacte que le schema controle. Ils partagent les noms de communes.
//
// L'EUID (RIG v2 depuis 07/2026, DossierRCS.ObtenirEuidSiegeFR) : celui du dossier est garde ; a defaut il est demande a Infogreffe quand le service est regle (InfogreffeEuid.cs), sinon calcule, comme
// RIG v2 pour une societe neuve. Sur les 9 975 EUID gardes dans RIG_DEV (lus le 24/12/2026), 9 930 sont ceux du calcul ; les 45 autres sont ceux de societes deja connues d'un autre greffe.
// Banc : tests\EchangesCheck\InfogreffeKbis.cs, face aux Kbis XML que RIG v2 garde dans KBIS_XML.
// ============================================================
internal sealed partial class ComposeurKbisXml
{
    private readonly DossierKbis t;
    private readonly ListesKbis l;
    private readonly ReglagesKbis reglages;
    private readonly string greffe, type;
    private readonly LigneKbis dossier;
    private readonly bool type1, radie;

    private ComposeurKbisXml(DossierKbis tables, ListesKbis listes, string greffe, ReglagesKbis reglages)
    {
        (t, l, this.greffe, this.reglages, dossier) = (tables, listes, greffe, reglages, tables.Dossier);
        type = dossier.T("TypeRcs");
        type1 = type == "AC" || type.EndsWith('1');
        radie = dossier.D("DateRadiation") is not null;
    }

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;
    private static readonly StringComparer Francais = StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), false);

    /// <summary>DBDateTime.ValeurNull : la date que RIG v2 ecrit quand le schema en veut une et que la base n'en a pas.</summary>
    private static readonly DateTime SansDate = new(1800, 1, 1);

    /// <summary>L'EUID que ce greffe calcule ; null s'il ne se calcule pas (siege etranger ou inconnu, SIREN absent ou provisoire).</summary>
    internal static string? EuidCalcule(DossierKbis tables, ListesKbis listes, string greffe, ReglagesKbis reglages) => new ComposeurKbisXml(tables, listes, greffe, reglages).Euid();

    public static XElement Composer(DossierKbis tables, ListesKbis listes, string greffe, ReglagesKbis reglages) => new ComposeurKbisXml(tables, listes, greffe, reglages).Dossier();

    /// <summary>La forme gardee en base (KbisXml.corrigeXmlPourBase) : l'espace de noms sous le prefixe « infogreffe », les elements sans prefixe.</summary>
    public static string TexteDeBase(XElement dossier)
    {
        var texte = new StringBuilder();
        using (var x = XmlWriter.Create(texte, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", NewLineHandling = NewLineHandling.None, OmitXmlDeclaration = true })) dossier.WriteTo(x);
        return "<?xml version=\"1.0\"?>\r\n<Dossier xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:infogreffe=\"" + Espace + "\">" + texte.ToString()["<Dossier>".Length..];
    }

    public const string Espace = "http://www.infogreffe.fr/fr/Centralisation/Dossier/v0";

    // ================================================================================================= les briques

    private static XElement X(string nom, params object?[] contenu) => new(nom, contenu.Where(c => c is not null));
    /// <summary>Un texte, meme vide ; null : pas d'element.</summary>
    private static XElement? T(string nom, string? texte) => texte is null ? null : texte.Length == 0 ? new XElement(nom) : new XElement(nom, texte);
    private static XElement J(string nom, DateTime jour) => new(nom, jour.ToString("yyyy-MM-dd", C));
    private static XElement? J(string nom, DateTime? jour) => jour is { } j ? J(nom, j) : null;
    private static XElement B(string nom, bool valeur) => new(nom, valeur ? "true" : "false");
    private static XElement? SiVrai(string nom, bool valeur) => valeur ? B(nom, true) : null;
    private static string? Gauche(string texte, int longueur) => texte.Length == 0 ? null : texte.Length > longueur ? texte[..longueur] : texte;

    /// <summary>GetKBisXmlCodeLibelle : « IMPO » ne se transmet pas ; un element obligatoire sans code dit « Divers ».</summary>
    private static XElement? Code(string nom, CodeKbis? c, bool divers = false)
        => c is null || c.Infogreffe == "IMPO" ? divers ? X(nom, T("Code", "DIV"), T("Libelle", "Divers")) : null
            : c.Infogreffe.Length == 0 ? null : X(nom, T("Code", Gauche(c.Infogreffe, 10)), T("Libelle", Gauche(c.Libelle, 200) ?? ""));

    /// <summary>GetKBisXmlCodeLibelle2 et Cplt : obligatoires, ils s'ecrivent meme vides.</summary>
    private static XElement CodeObligatoire(string nom, CodeKbis? c, int longueur)
        => X(nom, T("Code", c is null || c.Infogreffe == "IMPO" ? "" : Gauche(c.Infogreffe, longueur) ?? ""), T("Libelle", c is null || c.Infogreffe == "IMPO" ? "" : Gauche(c.Libelle, 200) ?? ""));

    private XElement? Greffe(string nom, string code) => l["Greffe", code] is { } g ? X(nom, T("Code", g.Infogreffe), T("Libelle", g.Libelle)) : null;
    private XElement? Naf(LigneKbis? activite) => activite is null || (l["Naf", activite.T("Naf")] ?? l["Ape", activite.T("Ape")]) is not { } c ? null : X("NAF", T("Code", Gauche(c.Infogreffe, 5) ?? ""), T("Libelle", Gauche(c.Libelle, 200) ?? ""));
    private static string? Siren(string siren) => siren.Length == 9 && int.TryParse(siren, out _) ? siren : null;

    /// <summary>Numero.GetNumero : le millesime, la lettre et le chrono sur cinq chiffres ; null si ce n'en est pas un, ou si c'est celui d'un non-inscrit la ou on ne l'attend pas.</summary>
    private static XElement? Numero(string nom, string numero, bool nonInscrit = false)
    {
        if (Regex.Match(numero.ToUpperInvariant(), "^([0-9]{2,4})([A-Z]+)([0-9]{1,5})$") is not { Success: true } m || (m.Groups[2].Value == "NI") != nonInscrit) return null;
        var an = m.Groups[1].Value.Length == 4 ? m.Groups[1].Value : (int.Parse(m.Groups[1].Value, C) > 50 ? "19" : "20") + m.Groups[1].Value;
        return int.Parse(an, C) < 1953 ? null : X(nom, T("Millesime", an), T("Statut", m.Groups[2].Value), T("Chrono", m.Groups[3].Value.PadLeft(5, '0')));
    }

    /// <summary>Numero.GetNumeroSerpent : la fin d'un numero (« A2025/003203 » : 003203) ; « 0 » si ce n'est pas un nombre.</summary>
    private static string Serpent(string numero, int debut, int longueur)
    {
        var fin = numero.Length <= debut ? "" : numero.Substring(debut, Math.Min(longueur, numero.Length - debut));
        return int.TryParse(fin, out _) ? fin : "0";
    }

    // ================================================================================================= les adresses

    private LigneKbis? Lieu(LigneKbis? l, string colonne = "IdAdresse") => l?.N(colonne) is { } id ? t.Adresses.GetValueOrDefault(id) : null;

    private static string Voie(LigneKbis a, ListesKbis l) => Regex.Replace($"{a.T("NumeroVoie")} {a.T("ComplementNumero")} {l["Voie", a.T("TypeVoie")]?.Libelle ?? a.T("TypeVoie")} {a.T("NomVoie")}".Trim(), "[ ]{2,}", " ");
    private static string Suite(LigneKbis a) => ((a.T("BoitePostale").Length > 0 ? "BP " + a.T("BoitePostale") + " " : "") + a.T("SuiteAdresse")).Replace("  ", " ").Trim();

    /// <summary>AdresseBase.GetKBisXmlAdresse.</summary>
    /// <param name="facultative">Sans aucune ligne, elle ne s'ecrit pas.</param>
    /// <param name="franceADefaut">Le pays vide est la France (dossier radie, ligne supprimee, entourage).</param>
    private XElement? Adresse(string nom, LigneKbis? a, bool facultative, bool franceADefaut = false, bool occultee = false)
    {
        if (a is null) return null;
        if (occultee && reglages.Numero < 35)
            return X(nom, T("Ligne1", "Confidentialité des informations relatives à l’adresse personnelle"), l["Pays", "ZZZ"] is { Infogreffe.Length: > 0 } secret
                ? X("Pays", T("Code", secret.Infogreffe), T("Libelle", "en application de l’article R. 123-54-1 du code de commerce")) : null);
        var (codePostal, localite) = (a.T("CodePostal"), a.T("Localite") + (a.T("Cedex") switch { "" => "", "." => " CEDEX", var n => " CEDEX " + n }));
        var ville = l.NomMinuscule(localite, "", codePostal);
        XElement?[] lignes = [T("Ligne1", Gauche(a.T("PreAdresse").Trim(), 200)), T("Ligne2", Gauche(Voie(a, l), 200)), T("Ligne3", Gauche(Suite(a), 200)), codePostal.Length <= 6 ? T("CodePostal", a.Plein("CodePostal")) : null,
            T("BureauDistributeur", Gauche(codePostal.Length <= 6 ? ville : codePostal + " " + ville, 50))];
        var pays = l["Pays", a.T("Pays")] ?? (franceADefaut ? l["Pays", "FRA"] : null);
        return facultative && lignes.All(x => x is null) ? null : X(nom, [.. lignes, Code("Pays", pays), T("Commune", a.Plein("CodeInsee"))]);
    }

    private bool EnFrance(LigneKbis a) => l["Pays", a.T("Pays")] is { } p && p.Code is "FRA" or "";

    // ================================================================================================= les personnes

    /// <summary>GetKBisXmlIdentificationPP.</summary>
    private XElement Physique(LigneKbis p, XElement? adresse, bool nomSeul = false)
    {
        var (nom, usage, lieu, annee, civilite) = (p.T("Patronyme"), p.T("NomUsage"), p.T("LieuNaissance"), p.T("AnneeNaissance").Trim(), l["Civilite", p.T("Civilite")]);
        var debut = X("Identification", X("Nom", T("NomPatronymique", nom), usage.Length > 0 && usage != nom ? T("NomUsage", usage) : null), T("Prenoms", p.T("Prenoms")));
        if (nomSeul) return debut;
        if (p.T("Pseudonyme").Length > 0) debut.Add(T("Pseudonyme", $"{p.T("Pseudonyme")} {p.T("PrenomPseudonyme")}".Trim()));
        debut.Add(p.D("DateNaissance") is { } ne ? X("DateNaissance", J("Date", ne)) : annee.Length == 4 ? X("DateNaissance", int.TryParse(annee, out var an) ? T("Annee", an.ToString(C)) : null) : null,
            lieu.Length == 0 ? null : X("LieuNaissance", T("CommuneNaissance", l.InseeNaissance(lieu, p.T("PaysCommune"), p.T("Departement"), p.T("Arrondissement"))),
                T("DepartementNaissance", l["Departement", p.T("Departement")] is { } dpt ? Gauche(dpt.Code, 3) ?? "" : null), T("LieuNaissance", l.NomMinuscule(lieu, l["Departement", p.T("Departement")]?.Code ?? "", "")),
                T("ArrondissementNaissance", p.T("Arrondissement") is "0" or "00" || string.IsNullOrWhiteSpace(p.T("Arrondissement")) ? null : p.T("Arrondissement")), Code("PaysNaissance", l["Pays", p.T("PaysNaissance")])),
            Code("Nationalite", l["Nationalite", p.T("Nationalite")]),
            civilite is { Infogreffe.Length: > 0 } ? new[] { T("Civilite", civilite.Infogreffe), T("Sexe", civilite.Plus.B("EstSexeMasculin") ? "M" : civilite.Plus.B("EstSexeFeminin") ? "F" : "") } : null, adresse);
        return debut;
    }

    /// <summary>GetKBisXmlIdentificationPM. <paramref name="bris"/> : la ligne porte les champs du registre europeen, ecrits meme vides.</summary>
    private XElement Morale(string? denomination, string? sigle, string forme, bool associeUnique, LigneKbis? bris = null, IEnumerable<LigneKbis>? domaines = null)
        => X("Identification", [T("Denomination", denomination), bris is null ? null : X("DenominationBRIS", T("Libelle", bris.T("LibelleDenomination")), T("CodeLangue", bris.T("LangueDenomination"))),
            T("Sigle", sigle is { Length: > 80 } ? sigle[..80] : sigle), .. (domaines ?? []).Select(d => T("SiteInternet", d.T("Nom"))), Code("FormeJuridique", l["Forme", forme]),
            T("FormeJuridiqueBRIS", bris?.Plein("FormeBris")), B("AssocieUnique", associeUnique)]);

    private XElement ImmatriculationEtranger(string nom, LigneKbis p)
        => X(nom, T("RegistreImmatriculation", p.Plein("RegistreEtranger")?.Trim()), T("LieuRegistre", Gauche(p.T("LieuEtranger"), 256)), X("NomRegistreBRIS", T("Libelle", p.T("LibelleRegistre")), T("CodeLangue", p.T("LangueRegistre"))),
            T("NumeroRegistre", Gauche(p.T("NumeroEtranger"), 50)), T("EUID", p.Plein("Euid")?.Trim().ToUpperInvariant()));

    private XElement Immatriculation(LigneKbis p, bool registreEuropeen)
        => p.T("Greffe") != "9999" || l["Greffe", "9999"] is null ? X("ImmatriculationFrance", T("Siren", Siren(p.T("Siren"))), T("RegistreImmatriculation", p.T("Siren").Length > 0 ? "RCS" : null), Greffe("Greffe", p.T("Greffe")))
            : registreEuropeen ? ImmatriculationEtranger("ImmatriculationEtranger", p) : X("ImmatriculationEtranger");

    private XElement? Conjoint(LigneKbis? s, bool franceADefaut, bool occultee) => s is null ? null
        : X("ConjointCollaborateur", T("NumeroChrono", "1"), B("Conjoint", false), Physique(s, Adresse("AdresseDomicile", Lieu(s), true, franceADefaut, occultee)));

    // ================================================================================================= le dossier

    private XElement Dossier()
    {
        var depots = t.Depots;
        return X("Dossier",
        [
            T("VersionSchema", reglages.VersionSchema),
            X("Identifiant", T("Greffe", greffe), Numero("NumeroGestion", dossier.T("NumeroGestion")), Numero("AncienNumeroGestion", dossier.T("NumeroAnterieur")), T("NumeroEnvoi", "1")),
            Extrait(),
            .. depots.Where(d => !EstDca(d)).OrderBy(d => d.T("NumeroDepot"), Francais).Select(DepotActes),
            .. Bilans(), .. Historique(),
            .. reglages.AvecBeneficiaires && reglages.Numero >= 25 ? t.Beneficiaires.Select(Beneficiaire) : [],
            .. t.Signalements.Where(s => s.T("TypeDivergence") == Absence).DistinctBy(s => (s.N("IdDivergence"), s.D("CreeLe"))).Select(s => Signalement("SignalementAbsenceBE", s)),
        ]);
    }

    /// <summary>« Aucun beneficiaire declare » : la divergence du dossier, pas celle d'un beneficiaire (DIVREF 8).</summary>
    private const string Absence = "BE_DIV_ABS";

    private XElement Signalement(string nom, LigneKbis s) => X(nom, J("DateSignalement", s.D("CreeLe") ?? SansDate), CodeObligatoire("RubriqueDivergence", l["Divergence", s.T("TypeDivergence")], 100));

    private bool EstDca(LigneKbis depot) => l["Depot", depot.T("CategorieDepot")]?.Plus.B("EstComptesAnnuels") ?? false;

    private XElement Extrait()
    {
        var lettre = Regex.Match(dossier.T("NumeroGestion"), "[A-Z]+").Value;
        var transmis = Transmis().Select((e, i) => Etablissement(e, i + 1));
        var ailleurs = type1 ? t.HorsRessort.Select(HorsRessort) : [];
        var derniere = t.Mentions.Where(m => l["Mention", m.T("TypeMention")]?.Infogreffe is "K700" or "K701" or "K702" or "K703").MaxBy(m => m.N("Id"));
        return X("Extrait",
        [
            X("Personne",
                X("Identifiant", Greffe("Greffe", greffe), Numero("NumeroGestion", dossier.T("NumeroGestion"))),
                Siren(dossier.T("Siren")) is null && Naf(t.Activite) is null ? null
                    : X("DonneesInsee", T("Siren", Siren(dossier.T("Siren"))), SiVrai("SirenProvisoire", Siren(dossier.T("Siren")) is not null && dossier.B("EstSirenProvisoire")), Naf(t.Activite)),
                radie ? X("Radiation", J("DateRadiation", dossier.D("DateRadiation")), X("MotifRadiation", T("Code", "R_CF_OBS"), T("Libelle", ""))) : null,
                lettre switch { "A" or "B" or "C" or "D" => PersonneRcs(), "AC" => PersonneRsac(), "I" => PersonneRseirl(), _ => null }),
            .. t.Morale is not null && type1 ? t.Dirigeants.Select(Representant) : [],
            .. transmis, .. ailleurs, .. t.Mentions.Select(m => Observation(m, m == derniere)),
        ]);
    }

    private XElement Immatriculation(string nom, string? inscription) => X(nom, T("TypeInscription", inscription), J("DateImmatriculation", dossier.D("DateImmatriculation")), J("DatePremiereImmatriculation", dossier.D("DatePremiereImmatriculation")));

    private XElement ActivitePersonne(DateTime? debut) => X("Activite", B("SansActiviteDepuisImmatriculation", dossier.B("EstSansActivite")), J("DateDebutActivite", debut), J("DateDebutPremiereActivite", dossier.D("DateDebutActivite")),
        J("DateCessationActivite", dossier.D("DateCessation")));

    private XElement PersonneRcs()
        => X("PersonneRCS", Immatriculation("ImmatriculationRCS", type1 ? "P" : "S"), Transfert(), ActivitePersonne(null), t.Physique is { } p ? PersonnePhysique(p, conjoint: type1) : t.Morale is { } m ? PersonneMorale(m) : null);

    private XElement PersonneRsac()
    {
        var pro = t.Etablissements.FirstOrDefault(e => !e.B("Supprime") && e.T("TypeAdresse") == "APA");
        return X("PersonneRSAC", Immatriculation("ImmatriculationRSAC", null), T("Nic", pro?.Plein("Nic")), T("NomCommercial", pro?.Plein("NomCommercial")), T("Enseigne", pro?.Plein("Enseigne")),
            Adresse("AdresseProfessionnelle", Lieu(pro), true), ActivitePersonne(type == "AC" ? pro?.D("Debut") : null), T("ActivitesPrincipalesExercees", pro is null ? null : ActiviteDe(pro)?.T("Activite")),
            t.Physique is { } p ? PersonnePhysique(p, conjoint: true) : t.Morale is { } m ? X("PersonneMorale", Morale(m.Plein("Denomination"), m.Plein("Sigle"), m.T("FormeJuridique"), m.B("EstAssocieUnique"), null, t.Domaines), Capital(m)) : null);
    }

    private XElement PersonneRseirl() => X("PersonneRSEIRL", Immatriculation("ImmatriculationRSEIRL", null), t.Physique is { } p ? PersonnePhysique(p, conjoint: true) : null);

    private XElement PersonnePhysique(LigneKbis p, bool conjoint)
        => X("PersonnePhysique",
        [
            Physique(p, type1 ? Adresse("AdresseDomicile", Lieu(p), true, radie) : null, nomSeul: !type1),
            conjoint && (p.B("EstConjointCollaborateur") || p.B("EstConjointSalarie")) ? Conjoint(t.Situations.FirstOrDefault(s => s.N("IdDossier") == dossier.N("Id")), radie, occultee: false) : null,
            X("Indicateurs", B("Forain", p.B("EstForain")), B("EIRL", dossier.B("EstEirl")), B("AutoEntrepreneur", dossier.B("EstAutoEntrepreneur"))),
            .. t.Patrimoines.Select(Patrimoine),
        ]);

    private XElement Patrimoine(LigneKbis a)
    {
        var (lieu, cloture) = (a.T("LieuRegistre"), a.T("Cloture"));
        return X("DeclarationAffectationPatrimoine", T("Identifiant", (a.N("Numero") ?? -1).ToString(C)), T("OrdreAffichage", Ordre(a.N("Ordre"))), T("Denomination", a.Plein("Denomination")), T("Objet", a.Plein("Objet")),
            T("DateCloture", JourMois(cloture)), T("TypeRegistreDepot", l["Registre", a.T("Registre")]?.Infogreffe ?? ""),
            lieu.Length == 4 ? Code("GreffeDepot", l["Greffe", lieu]) : lieu.Length == 5 ? Code("RegistreDepot", ChambresMetiers.Du(lieu)) : null, T("NumeroDepotOld", a.T("NumeroDepot") is { Length: > 6 } n ? n.Substring(6, Math.Min(6, n.Length - 6)) : null),
            T("NumeroDepot", a.Plein("NumeroDepot")), J("DateDepot", a.D("DateDepot")), a.T("Opposabilite").Length > 0 ? B("Opposabilite", a.B("Opposabilite")) : null, J("DateRenoncement", a.D("Renoncement")),
            Adresse("AdresseActivite", Lieu(a), true));
    }

    private static string? JourMois(string jjmm) => jjmm.Length == 4 && jjmm.All(char.IsAsciiDigit) ? $"--{jjmm[2..]}-{jjmm[..2]}" : null;

    /// <summary>Un element supprime est range a partir de 100 000 ; l'ordre transmis ne depasse pas 99 999.</summary>
    private static string Ordre(int? ordre) => (ordre is >= 100000 ? ordre - 10000 : ordre ?? -1)!.Value.ToString(C);

    private XElement PersonneMorale(LigneKbis m)
    {
        var fin = m.D("DateExpiration") is { } expiration && !m.B("EstSansDuree") ? J("DateFinSociete", expiration)
            : m.T("DureeSociete") == "IL" ? B("DureeIllimitee", true) : l["Duree", m.T("DureeSociete")] is { } duree ? T("Complement", duree.Libelle) : null;
        var (estB, cloture) = (type.StartsWith('B'), JourMois(m.T("ClotureStatutaire")));
        XElement?[] indicateurs = [J("DateDissolution", m.D("DateDissolution")), SiVrai("CarenceGerance", m.B("EstSansDirigeant")), SiVrai("EconomieSocialeSolidaire", estB && m.B("EstEconomieSociale")),
            t.Beneficiaires.Count == 0 ? null : T("TypeDeclarationBE", l["Forme", m.T("FormeJuridique")]?.Plus.T("TypeBeneficiaire") switch { "1" => "BE_SOC", "2" => "BE_GIE", "3" => "BE_PLA", _ => "AUTRE" }),
            SiVrai("SocieteAMission", estB && m.B("EstMission")), estB && m.B("EstMission") ? J("DateSocieteAMission", m.D("DateEffetMission")) : null];
        var premier = type.StartsWith('C') ? Premier() : null;
        return X("PersonneMorale", Morale(m.Plein("Denomination"), m.Plein("Sigle"), m.T("FormeJuridique"), m.B("EstAssocieUnique"), null, t.Domaines), T("ActivitePrincipaleEntreprise", t.Activite?.T("Activite")),
            premier is null ? B("ActiviteCivile", false) : B(premier.B("EstCommercial") ? "ActiviteCommerciale" : "ActiviteCivile", true),
            type1 && fin is not null ? X("Constitution", X("FinSociete", fin)) : null, type1 ? Capital(m) : null,
            type1 && cloture is not null ? X("DateCloture", T("DateCloture", cloture), J("DateClotureExceptionnelle", t.Exercices.LastOrDefault(e => e.T("TypeExercice") == "1")?.D("DateCloture"))) : null,
            J("DateAgrement", m.D("DateAgrement")), indicateurs.Any(i => i is not null) ? X("Indicateurs", indicateurs) : null, reglages.Numero >= 34 ? T("EUIDSiegeFR", Euid()) : null);
    }

    private static XElement? Somme(string nom, decimal? montant) => montant is { } m ? new XElement(nom, m.ToString("0.####", C)) : null;

    private XElement? Capital(LigneKbis m)
    {
        var (montant, minimum, variable) = (m.M("MontantCapital"), m.M("CapitalMinimum"), m.B("EstCapitalVariable"));
        return montant is null && !(variable && minimum is not null) ? null
            : X("Capital", T("Type", variable ? "V" : "F"), Somme("Montant", variable ? minimum ?? montant : montant), Code("Devise", l["Monnaie", m.T("MonnaieCapital")]), variable ? Somme("MontantActuel", montant) : null);
    }

    /// <summary>L'EUID garde sur le dossier ; sinon calcule (DossierRCS.CalculerEuidSiegeFR) : le greffe du siege francais, et le SIREN.</summary>
    private string? Euid()
    {
        if (dossier.Plein("Euid") is { } garde) return garde;
        if (t.EuidSuspendu) return null;
        if (dossier.T("Siren").Length == 0 || dossier.B("EstSirenProvisoire") || Siege() is not { } siege || Lieu(siege) is not { } lieu || l["Pays", lieu.T("Pays")]?.Code != "FRA") return null;
        var code = siege.Plein("Greffe") ?? l.CommuneParInsee(lieu.T("CodeInsee"))?.Plein("CodeGreffe") ?? greffe;
        return $"FR{l["Greffe", code]?.Infogreffe ?? code}.{dossier.T("Siren")}";
    }

    private LigneKbis? Siege() => t.Etablissements.FirstOrDefault(e => !e.B("Supprime") && e.T("TypeAdresse") is "SPM" or "HRM");

    private LigneKbis? Premier() => t.Etablissements.Where(e => !e.B("Supprime") && (e.T("Greffe").Length == 0 || e.T("Greffe") == l.Ressort) && e.T("TypeAdresse") is "EPP" or "EPM" or "ESM" or "APA" or "EC" or "SPM")
        .OrderBy(e => e.T("TypeAdresse") switch { "EC" => 2, "SPM" => 3, _ => 1 }).ThenBy(e => e.N("Ordre")).FirstOrDefault();

    /// <summary>InscritPM.IsSiegeEtranger : la forme juridique l'a toujours (1), ou quand le siege est hors de France (2).</summary>
    private bool SiegeEtranger => t.Morale is { } m && l["Forme", m.T("FormeJuridique")]?.Plus.T("SiegeEtranger") switch
    {
        "1" => true,
        "2" => Siege() is { } s && (s.T("Greffe") == "9999" || (Lieu(s) is { } a && !EnFrance(a))),
        _ => false,
    };

    private bool HorsDuRessort(LigneKbis e) => l["Greffe", e.T("Greffe")] is { } g && g.Code != l.Ressort && g.Code != "9999";

    private XElement? Transfert()
    {
        if (!type1) return null;
        var ailleurs = t.Etablissements.Where(HorsDuRessort).OrderBy(e => e.N("Id")).ToList();
        var ancien = ailleurs.LastOrDefault(e => e.T("TypeAdresse") is "ASM" or "AHRM" or "ASP" or "AHRP" or "AEPP" || (e.B("Supprime") && e.T("TypeAdresse") is "SPM" or "HRM" or "HRP" or "EPP"))
                     ?? ailleurs.LastOrDefault(e => e.T("TypeAdresse") == "AEPM" && e.T("Categorie") == "PEF");
        if (ancien is null) return null;
        var transfert = t.Evenements.FirstOrDefault(v => v.N("IdAction") == (ancien.N("IdActionFin") ?? 0) && v.T("Texte").Contains("TRANSFERT", StringComparison.OrdinalIgnoreCase));
        return X("Transfert", X("TransfertArrivee", J("DateTransfert", transfert?.D("DateEffet")), Greffe("AncienGreffe", ancien.T("Greffe")), Numero("AncienDossier", ancien.T("NumeroGestion")), Adresse("AdresseAncienSiege", Lieu(ancien), true)));
    }

    // ================================================================================================= les dirigeants

    private XElement Representant(LigneKbis d)
    {
        var (physique, supprime) = (d.B("EstPhysique"), d.B("EstSupprime"));
        var france = radie || supprime;
        return X("Representant", T("NumeroChrono", (d.N("Numero") ?? -1).ToString(C)), T("OrdreAffichage", Ordre(d.N("Ordre"))), B("Actif", !supprime),
            X("Fonction", T("NumeroChrono", "1"), T("OrdreAffichage", "1"), B("Actif", !supprime), CodeObligatoire("Qualite", l["Fonction", d.T("Fonction")], 10), J("DateEffetPriseFonction", d.D("DateEntree")),
                J("DateEffetFinFonction", d.D("DateFin"))),
            physique
                ? X("PersonnePhysique", Physique(d, Adresse("AdresseDomicile", Lieu(d), true, france, d.B("EstAdresseOccultee"))),
                    d.T("TypeConjoint").Length > 0 && t.Situations.FirstOrDefault(s => s.N("Id") == d.N("IdSituationMatrimoniale")) is { } s ? Conjoint(s, france, s.B("EstAdresseOccultee")) : null,
                    T("CapaciteEngagerSociete", d.T("EngagementSociete") switch { "C" => "CONJOINTEMENT", "N" => "NON", "S" => "SEUL", _ => null }), Occultee(d))
                : PersonneMorale("PersonneMorale", d, d.B("EstAssocieUnique"), france, Permanents(new Queue<LigneKbis>(t.Representants.Where(r => r.N("IdDirigeant") == d.N("Id"))), france)),
            T("Complement", d.T("TexteRepresentation")));
    }

    private XElement? Occultee(LigneKbis p) => SiVrai("OccultationAdresseDomicile", reglages.Numero >= 35 && p.B("EstAdresseOccultee"));

    private XElement PersonneMorale(string nom, LigneKbis p, bool associeUnique, bool france, IEnumerable<XElement> permanents)
        => X(nom, [Morale(p.T("Denomination"), p.T("Sigle"), p.T("FormeJuridique"), associeUnique), Immatriculation(p, registreEuropeen: false), Adresse("Adresse", Lieu(p), true, france), .. permanents]);

    /// <summary>Dirigeant.GetKBisXMLRepresentantPermanent : tenus a plat, ranges ici ; apres une societe, les suivants la representent.</summary>
    private List<XElement> Permanents(Queue<LigneKbis> suite, bool france)
    {
        var niveau = new List<XElement>();
        while (suite.TryDequeue(out var r))
            niveau.Add(X("RepresentantPermanent", T("OrdreAffichage", (niveau.Count + 1).ToString(C)), l["Civilite", r.T("Civilite")]?.Plus.B("EstToujoursPersonneMorale") ?? false
                ? PersonneMorale("RepresentantPermanentPM", r, false, france, Permanents(suite, france))
                : X("RepresentantPermanentPP", Physique(r, Adresse("AdresseDomicile", Lieu(r), true, france, r.B("EstAdresseOccultee"))), Occultee(r))));
        return niveau;
    }

    // ================================================================================================= les etablissements

    /// <summary>Un seul par numero Infogreffe, le vivant s'il existe ; le siege, le principal, puis les autres (DossierRCS.cs:1050-1072).</summary>
    private IEnumerable<LigneKbis> Transmis() => type.StartsWith('I') ? [] : t.Etablissements
        .Where(e => e.T("TypeAdresse") is not ("SPP" or "ASP" or "APA" or "AAPA") && !e.T("TypeAdresse").StartsWith('X') && !e.T("TypeAdresse").Contains("NQ", StringComparison.Ordinal))
        .GroupBy(e => e.N("Numero")).Select(g => g.OrderBy(e => (e.B("Supprime") ? 2 : 0) + (e.T("TypeAdresse") is "SPM" or "ASM" ? 1 : 2)).ThenByDescending(e => e.N("Id")).First())
        .OrderBy(e => (e.B("Supprime") ? 100000 : 0) + e.T("TypeAdresse") switch { "SPM" or "ASM" or "HRM" or "AHRM" => 1, "EC" or "AEC" or "APS" or "AAPS" => (e.N("Ordre") ?? 0) + 2, _ => 2 });

    private XElement? Etablissement(LigneKbis e, int ordre)
    {
        var (genre, supprime, lieu) = (e.T("TypeAdresse").ToUpperInvariant(), e.B("Supprime"), Lieu(e));
        var numero = T("NumeroChrono", (e.N("Numero") ?? -1).ToString(C));
        if (l["Greffe", e.T("Greffe")] is not { } g || g.Code == l.Ressort || genre == "EC" || (!SiegeEtranger && genre == "ESM") || (genre == "AESM" && !HorsDuRessort(e))) return X("Etablissement", numero, DansLeRessort(e, ordre));
        if (genre is "EPM" or "AEPM" or "ESM" or "AESM" or "AHRM" or "AEC")
            return X("Etablissement", numero, X("InscriptionHorsRessortFrance", Greffe("GreffeInscription", e.T("Greffe")), B("EtablissementPrincipal", genre != "AEC"), B("Supprime", supprime)));
        if (supprime || genre is not ("SPM" or "HRM" or "HRP") || lieu is null) return null;
        return X("Etablissement", numero, X("SiegeOuEtablissementPrincipalPPHorsRessort", Adresse("Adresse", lieu, false, radie), EnFrance(lieu) ? X("SiegeFrance", Greffe("Greffe", e.T("Greffe")))
            : X("SiegeEtranger", ImmatriculationEtranger("Immatriculation", e), t.Morale is { } m ? Morale(m.Plein("Denomination"), m.Plein("Sigle"), m.T("FormeJuridique"), m.B("EstAssocieUnique"), e, t.Domaines) : null)));
    }

    private XElement? HorsRessort(LigneKbis h)
    {
        if (h.T("TypeRcs") is not ("A2" or "I2" or "B2" or "C2" or "D2" or "AC")) return null;
        var (numero, pays) = (T("NumeroChrono", (h.N("Numero") ?? -1).ToString(C)), l["Pays", h.T("Pays")]);
        if (l["Greffe", h.T("Greffe")] is { } g && g.Code != "9999")
            return X("Etablissement", numero, X("InscriptionHorsRessortFrance", Greffe("GreffeInscription", h.T("Greffe")), B("EtablissementPrincipal", false), B("Supprime", h.B("Supprime"))));
        if (pays is null || !pays.Plus.B("EstCee")) return null;
        var lieu = Lieu(h) is { } a ? X("Adresse", T("Ligne1", Voie(a, l)), T("Ligne2", Suite(a)), T("Ligne3", a.T("PreAdresse").Trim()), T("CodePostal", a.T("CodePostal")), T("BureauDistributeur", a.T("Localite")), Code("Pays", l["Pays", a.T("Pays")]))
            : X("Adresse", Code("Pays", pays));
        return X("Etablissement", numero, X("InscriptionHorsRessortUE", lieu,
            X("Immatriculation", T("RegistreImmatriculation", h.Plein("RegistreEtranger")?.Trim()), T("LieuRegistre", Gauche($"{h.T("LieuRegistre")} {pays.Libelle}", 256)),
                h.Plein("LibelleRegistre") is not null && h.Plein("LangueRegistre") is not null ? X("NomRegistreBRIS", T("Libelle", h.T("LibelleRegistre")), T("CodeLangue", h.T("LangueRegistre"))) : null,
                T("NumeroRegistre", Gauche(h.T("NumeroEtranger"), 50)), T("EUID", h.Plein("Euid")?.Trim().ToUpperInvariant())),
            X("DenominationSuccursale", T("Libelle", h.T("LibelleDenomination")), T("CodeLangue", h.T("LangueDenomination"))), T("Activite", h.T("Activite")), B("Supprime", h.B("Supprime"))));
    }

    private LigneKbis? ActiviteDe(LigneKbis e) => e.N("IdActivite") is { } id ? t.Activites.FirstOrDefault(a => a.N("Id") == id) : null;

    private XElement DansLeRessort(LigneKbis e, int ordre)
    {
        var genre = e.T("TypeAdresse") switch
        {
            "SPM" or "ASM" or "HRM" or "AHRM" => "SIE",
            "EPM" or "AEPM" or "ESM" or "AESM" or "EPP" or "AEPP" or "HRP" or "AHRP" => "PRI",
            "EC" or "AEC" or "APS" or "AAPS" => "SEC",
            _ => null,
        };
        var (activite, supprime) = (ActiviteDe(e), e.B("Supprime"));
        XElement?[] insee = [T("Nic", Regex.IsMatch(e.T("Nic"), @"[\d]{5}") ? e.T("Nic") : null), genre == "SIE" ? null : Naf(activite)];
        return X("EtablissementDansRessort",
        [
            T("OrdreAffichage", ordre.ToString(C)), T("Type", genre), J("DateDebut", e.D("Debut")), insee.Any(i => i is not null) ? X("DonneesInsee", insee) : null,
            Adresse("Adresse", Lieu(e), false, radie || supprime) ?? X("Adresse", Code("Pays", l["Pays", "FRA"])),
            e.T("StatutLocal") switch
            {
                "D" => X("Domiciliataire", T("Denomination", e.Plein("Domiciliataire")), T("Siren", Siren(e.T("SirenDomiciliataire"))), Greffe("GreffeImmatriculation", e.T("GreffeDomiciliataire")), B("ProvisoireAuDomicileDuRepresentantLegal", false)),
                "P" => X("Domiciliataire", B("ProvisoireAuDomicileDuRepresentantLegal", true)),
                _ => null,
            },
            B("Ferme", supprime), supprime ? Fermeture(e) : null,
            .. genre == "SIE" ? [] : t.Branches.Where(b => b.N("IdEtablissement") == e.N("Id")).Select((b, i) => Fonds(b, i + 1, e, null)).Prepend(Fonds(e, 0, e, activite)),
        ]);
    }

    private XElement Fermeture(LigneKbis e) => X("Fermeture", J("Date", e.D("Fin") ?? SansDate), Code("Motif", l["Fermeture", e.T("MotifFermeture")]));

    /// <summary>L'activite d'un etablissement (<paramref name="ordre"/> 0) ou une de ses branches : son fonds, son origine, son exploitation.</summary>
    private XElement Fonds(LigneKbis f, int ordre, LigneKbis etablissement, LigneKbis? activite)
    {
        var branche = ordre > 0;
        var (cle, id, exercice) = (branche ? "IdBranche" : "IdEtablissement", f.N("Id"), branche ? f : activite);
        LigneKbis? Lien(List<LigneKbis> lues, string colonne) => branche ? lues.FirstOrDefault(m => m.N("IdBranche") == id) : f.N(colonne) is { } i ? lues.FirstOrDefault(m => m.N("Id") == i) : null;
        var (mutation, location) = (Lien(t.Mutations, "IdMutation"), Lien(t.Locations, "IdLocation"));
        var entourages = t.Entourages.Where(e => e.B("Propre") && e.N(cle) == id)
            .Concat(new[] { mutation, location }.Where(m => m?.N("IdEntourage") is not null).SelectMany(m => t.Entourages.Where(e => e.N("Id") == m!.N("IdEntourage")))).ToList();
        var origines = entourages.Where(e => e.T("Role") == "PE" && mutation is not null).Concat(entourages.Where(e => e.T("Role") == "LF" && location is not null)).Select(Intervenant).ToList();
        var exploitants = entourages.Where(e => l["Role", e.T("Role")]?.Infogreffe != "IMPO" && e.T("Role") is not ("PPRO" or "ACQ") && (e.T("Role") != "PE" || mutation is null) && (e.T("Role") != "LF" || location is null))
            .Select(Intervenant).ToList();
        var complement = Gauche($"{f.T("TexteOrigine")} {mutation?.T("TexteActe")} {location?.T("TexteActe")}".Replace("  ", " ").Trim(), 2000);
        var (origine, exploitation, parution) = (l["Origine", f.T("Origine")], l["Exploitation", f.T("Exploitation")], Parution(mutation ?? location));
        var bail = location is null ? null : X("LocationGeranceMandat", T("RenouvellementTaciteReconduction", location.B("Tacite") ? "TACITE" : "AUCUN"), T("Commentaire", location.Plein("Derogation")), J("DateDebut", location.D("Effet")),
            J("DateFin", location.D("Expiration")));
        var sansOrigine = type.StartsWith('D') && origine is null && complement is null && origines.Count == 0 && parution is null && bail is null;
        var texteExploitation = Gauche(f.T("TexteExploitation"), 2000);
        return X("ActiviteFonds",
        [
            T("OrdreAffichage", ordre.ToString(C)), T("NomCommercial", f.Plein("NomCommercial")), T("Enseigne", f.Plein("Enseigne")), T("Activite", exercice?.T("Activite") ?? ""),
            SiVrai("ActiviteAmbulante", t.Morale is not null ? exercice?.B("Ambulante") ?? false : branche && etablissement.B("EstAmbulant")),
            exercice is null || !(exercice.B("Saisonniere") || exercice.B("Permanente")) ? null : T("ActiviteSaisonniere", exercice.B("Saisonniere") ? "S" : "P"),
            SiVrai("NonSedentaire", t.Physique is not null && (exercice?.B("Ambulante") ?? false)), J("DateDebut", f.D("Debut")), .. Conditions(f, cle),
            B("Ferme", !branche && etablissement.B("Supprime")), !branche && etablissement.B("Supprime") ? Fermeture(etablissement) : null,
            sansOrigine ? null : X("OrigineFondsActivite", [Code("Type", origine, divers: true), T("ComplementInformation", complement), .. origines, parution, bail]),
            mutation?.T("Election") is { Length: > 0 } election and not "-1" ? X("ElectionDomicileOppositions", T("Commentaire", election)) : null,
            exploitation is null && texteExploitation is null && exploitants.Count == 0 ? null : X("ModeExploitation", [Code("Type", exploitation, divers: true), T("ComplementInformation", texteExploitation), .. exploitants]),
            branche ? null : T("SiteInternet", f.Plein("NomDomaine")),
        ]);
    }

    private IEnumerable<XElement> Conditions(LigneKbis f, string cle)
        => f.B("AttentePiece") ? [X("ConditionsExercice", T("NumeroChrono", "1"), B("AttentePiece", true))]
            : t.Conditions.Where(c => c.N(cle) == f.N("Id")).Select((c, i) => X("ConditionsExercice", T("NumeroChrono", (i + 1).ToString(C)), T("Autorite", c.T("Autorite")), J("DateDelivrance", c.D("Delivrance") ?? SansDate),
                J("DateEcheance", c.D("Echeance"))));

    private XElement? Parution(LigneKbis? acte)
    {
        if (acte?.D("Parution") is not { } premiere) return null;
        var (lien, seconde) = (acte.T("Lien").ToUpperInvariant(), acte.D("Seconde") ?? SansDate);
        return X("ParutionJournal", T("Journal", l["Journal", acte.T("Journal")] is { } j ? Gauche(j.Libelle, 160) ?? "" : ""), J("Date", premiere), lien == "AU" ? J("DateFin", seconde) : null, lien == "RE" ? J("DateRectificatif", seconde) : null,
            lien == "ET" ? T("Complement", "et aussi le " + seconde.ToString("dd/MM/yyyy", C)) : null);
    }

    private static string Nomme(LigneKbis e) => e.T("Denomination") is { Length: > 0 } d ? d : $"{e.T("Patronyme")} {e.T("Prenoms")} {e.T("NomUsage")}";

    private XElement? Intervenant(LigneKbis e, int rang)
    {
        var role = l["Role", e.T("Role")];
        if (role?.Infogreffe == "IMPO") return null;
        return X("Intervenant", T("OrdreAffichage", (rang + 1).ToString(C)), CodeObligatoire("Type", role, 20), B("DiffusableExtrait", true), e.T("SensDate") == "R" ? J("DateRadiation", e.D("DateEntourage") ?? SansDate) : null,
            e.T("SensDate") == "M" ? J("DateModification", e.D("DateEntourage") ?? SansDate) : null,
            l["Civilite", e.T("Civilite")]?.Plus.B("EstToujoursPersonnePhysique") ?? false
                ? X("PersonnePhysique", Physique(e, Adresse("AdresseDomicile", Lieu(e), true, true)), Siren(e.T("Siren")) is null && e.T("Siren").Length == 0 && l["Greffe", e.T("Greffe")] is not { Libelle.Length: > 0 } ? null
                    : X("Immatriculation", T("Siren", Siren(e.T("Siren"))), T("RegistreImmatriculation", e.T("Siren").Length > 0 ? "RCS" : null), T("LieuRegistre", l["Greffe", e.T("Greffe")] is { Libelle.Length: > 0 } g ? g.Libelle : null)))
                : X("PersonneMorale", Morale(Nomme(e), e.T("Sigle"), e.T("FormeJuridique"), false, e), Immatriculation(e, registreEuropeen: true), Adresse("Adresse", Lieu(e), true, true)),
            T("Complement", e.Plein("Complement")));
    }

    // ================================================================================================= les mentions, les depots, les bilans

    private static readonly string[] Lignes = ["\r\n"];

    private XElement? Observation(LigneKbis m, bool transfrontaliere)
    {
        var (textes, code, numero) = (m.T("Texte").Split(Lignes, StringSplitOptions.RemoveEmptyEntries), l["Mention", m.T("TypeMention")], Serpent(m.T("NumeroMention"), 5, 5));
        return textes.Length == 0 ? null : X("Observation",
        [
            T("NumeroChrono", (m.N("Numero") ?? -1).ToString(C)), T("OrdreAffichage", (m.N("Ordre") ?? -1).ToString(C)), T("TypeAgrege", code?.Plus.Plein("AgregatInfogreffe") ?? "DIVERS"),
            T("Code", code is { Infogreffe.Length: > 0 } ? code.Infogreffe : "K200"), B("RevelableExtraits", m.B("EstDiffusable")), numero == "0" ? null : T("NumeroOld", int.Parse(numero, C).ToString(C)), T("Numero", m.Plein("NumeroMention")),
            J("Date", m.D("DateMention")), .. textes.Select(x => T("Texte", x)),
            .. !transfrontaliere ? [] : t.Entourages.Where(e => e.B("Bris")).Select(e => X("Intervenant", CodeObligatoire("Type", l["Role", e.T("Role")], 20), B("DiffusableExtrait", true),
                X("PersonneMorale", Morale(Nomme(e), e.T("Sigle"), e.T("FormeJuridique"), false, e), ImmatriculationEtranger("ImmatriculationEtranger", e), Adresse("Adresse", Lieu(e), true, true)))),
        ]);
    }

    /// <summary>Les evenements d'un depot que RIG v2 dit decisions : ceux des depots d'actes, ou ceux des comptes annuels.</summary>
    private IEnumerable<CodeKbis> Decisions(LigneKbis depot, string activite) => t.Evenements.Where(v => v.N("IdAction") == depot.N("IdAction"))
        .Select(v => l["Evenement", v.T("TypeEvenement")]).OfType<CodeKbis>().Where(v => $";{v.Plus.T("ActivitesCompatibles")};".Contains($";{activite};", StringComparison.OrdinalIgnoreCase));

    private XElement? DepotActes(LigneKbis d)
    {
        var actes = t.Actes.Where(a => a.N("IdDepot") == d.N("Id")).ToList();
        if (actes.Count == 0) return null;
        bool Secret(LigneKbis a) => l["Acte", a.T("TypeActe")]?.Plus.B("EstConfidentielRne") ?? false;
        var dits = reglages.Numero >= 35 ? actes : actes.Where(a => l["Acte", a.T("TypeActe")] is not null && !Secret(a));
        var patrimoine = t.Patrimoines.Where(p => p.N("IdAction") == d.N("IdAction") || p.N("IdActionFin") == d.N("IdAction")).OrderBy(p => p.N("Ordre")).FirstOrDefault() ?? t.Patrimoines.LastOrDefault();
        return X("DepotActes",
        [
            J("DateDepot", d.D("DateDepot") ?? SansDate), T("NumeroDepotOld", Serpent(d.T("NumeroDepot"), 6, 99)), T("NumeroDepot", d.T("NumeroDepot")), T("IdentifiantDeclarationAffectationPatrimoine", patrimoine?.T("Numero")),
            B("Diffusable", !d.B("EstConfidentiel")), .. Decisions(d, "DACT").Select(v => X("Decision", T("Nature", v.Plus.Plein("DecisionInfogreffe")), T("Libelle", v.Libelle.Length > 0 ? v.Libelle : null))),
            .. dits.Select(a => X("Acte", T("NumeroChrono", (a.N("Numero") ?? -1).ToString(C)), T("OrdreAffichage", (a.N("Ordre") ?? -1).ToString(C)), T("Type", l["Acte", a.T("TypeActe")]?.Infogreffe ?? ""), J("Date", a.D("DateActe")),
                SiVrai("NonCommandable", a.B("EstSansDocument")), reglages.Numero < 35 ? null : Secret(a) ? B("AdresseDirigeantComplete", true)
                    : actes.Any(x => Secret(x) && x.T("TypeActe") == a.T("TypeActe") + "CONF") ? B("AdresseDirigeantOccultee", true) : null)),
        ]);
    }

    private IEnumerable<XElement> Bilans()
        => from cloture in t.Exercices.Where(e => e.D("DateCloture") is not null).GroupBy(e => e.D("DateCloture")!.Value)
           let depots = t.Depots.Where(d => t.Exercices.Any(e => e.N("Id") == d.N("IdExercice") && e.D("DateCloture")?.Date == cloture.Key.Date)).OrderBy(d => d.T("NumeroDepot"), Francais).ToList()
           let bilans = depots.Where(EstDca).ToList()
           let prorogations = depots.Where(d => d.T("CategorieDepot") == "P").ToList()
           where bilans.Count + prorogations.Count > 0
           select X("Bilan", [J("DateCloture", cloture.Key), .. bilans.Select(DepotBilan), .. prorogations.Select(d => X("Prorogation", J("DateProrogationAccordee", ExerciceDe(d)?.D("DateLimiteAssemblee") ?? SansDate),
               Serpent(d.T("NumeroDepot"), 6, 99) is "0" ? null : T("NumeroDepotActeOld", Serpent(d.T("NumeroDepot"), 6, 99)), T("NumeroDepotActe", d.Plein("NumeroDepot")), J("DateDepotActe", d.D("DateDepot"))))]);

    private LigneKbis? ExerciceDe(LigneKbis depot) => t.Exercices.FirstOrDefault(e => e.N("Id") == depot.N("IdExercice"));

    private XElement DepotBilan(LigneKbis d)
    {
        var (exercice, sansDocument) = (ExerciceDe(d), t.Actes.FirstOrDefault(a => a.N("IdDepot") == d.N("Id"))?.B("EstSansDocument") ?? false);
        static string? Rond(LigneKbis e, string colonne) => e.M(colonne) is { } m ? Math.Round(m).ToString("0", C) : null;
        var chiffres = exercice is null || (exercice.M("NombreSalaries") is null && exercice.M("ChiffreAffaires") is null && exercice.M("Resultat") is null) ? null
            : X("ChiffresCles", T("Devise", l["Monnaie", exercice.T("Monnaie")]?.Infogreffe), T("Effectif", Rond(exercice, "NombreSalaries")), T("ChiffreDAffaire", Rond(exercice, "ChiffreAffaires")), T("Resultat", Rond(exercice, "Resultat")));
        return X("DepotBilan", T("NumeroDepot", d.T("NumeroDepot")), T("NumeroDepotOld", Serpent(d.T("NumeroDepot"), 6, 99)), J("DateDepot", d.D("DateDepot") ?? SansDate),
            int.TryParse(exercice?.T("Duree"), out var duree) ? T("DureeExercice", duree.ToString(C)) : null, T("Type", Decisions(d, "DCA").FirstOrDefault() is { } v ? v.Plus.T("DecisionInfogreffe") : "CS"),
            T("FormatRemise", l["Arrivee", d.T("ModeArrivee")]?.Infogreffe ?? "P"),
            d.T("NumeroDepotRemplace").Length > 0 ? T("Commentaire", "ce dépôt est annulé et remplacé par le dépôt n° " + d.T("NumeroDepotRemplace"))
                : d.T("NumeroDepotAnnule").Length > 0 ? T("Commentaire", "ce dépôt annule et remplace le dépôt n° " + d.T("NumeroDepotAnnule")) : null,
            T("IdentifiantDeclarationAffectationPatrimoine", t.Patrimoines.LastOrDefault()?.T("Numero")), B("Diffusable", d.T("NumeroDepotRemplace").Length == 0), chiffres,
            d.B("EstConfidentiel") ? B("Confidentialite", true) : d.B("EstResultatConfidentiel") ? B("ConfidentialiteCompteResultat", true) : B("CompteSimplifie", d.B("EstPresentationSimplifiee")), SiVrai("NonCommandable", sansDocument));
    }

    // ================================================================================================= l'historique

    /// <summary>Un passage du registre, une mention hors formalite, un depot ou une divergence, avec de quoi le ranger.</summary>
    private sealed record Passage(DateTime Date, long Ordre, string? Formalite, string? Liasse, List<XElement> Evenements, bool Diffusable, bool Inpi, string[]? Textes)
    {
        public XElement Element(long? ordre) => X("Historique", [J("DateEnregistrementGreffe", Date), T("NumeroFormalite", Formalite), T("OrdreAffichage", ordre?.ToString(C)), T("NumeroLiasse", Liasse), .. Evenements,
            B("DiffusableHistorique", Diffusable), B("DiffusableINPI", Inpi), .. (Textes ?? []).Select(x => T("Texte", x))]);

        public bool Radie => Textes is [var premier, ..] && premier.StartsWith("Radiation", StringComparison.CurrentCulture);
    }

    /// <summary>Un agent commercial et une EIRL ne vont jamais a l'INPI.</summary>
    private bool PourInpi => type is not ("" or "AC" or "I1" or "I2");

    private IEnumerable<XElement> Historique()
    {
        var actions = t.Actions.ToDictionary(a => a.N("Id")!.Value);
        var passages = new List<Passage>();
        foreach (var a in t.Actions.Where(a => a.N("IdInscription") is not null))
        {
            var liasse = !string.IsNullOrWhiteSpace(a.T("Liasse")) ? a.T("Liasse") : a.T("AncienneLiasse");
            var textes = t.Mentions.Where(m => m.N("IdAction") == a.N("Id") && m.B("EstDiffusableHistorique")).SelectMany(m => m.T("Texte").Split(Lignes, StringSplitOptions.RemoveEmptyEntries)).ToArray();
            var evenements = Evenements(a.N("Id")!.Value);
            if (evenements.Count == 0 && textes.Length == 0) continue;
            var le = a.D("DateFormalite") ?? SansDate;
            passages.Add(new Passage(le, 1, a.T("NumeroChrono"), Regex.IsMatch(liasse, "^[a-zA-Z0-9]{5}[0-9]{7}$") ? liasse : null, evenements, true, PourInpi && !a.B("EstEnvoyeeInpi") && le >= new DateTime(2012, 9, 1), textes));
        }
        foreach (var m in t.Mentions)
        {
            var action = m.N("IdAction") is { } id ? actions.GetValueOrDefault(id) : null;
            if (action?.N("IdInscription") is not null) continue;
            var depot = action is null ? null : t.Depots.FirstOrDefault(d => d.N("IdAction") == action.N("Id"));
            passages.Add(new Passage(m.D("DateMention") ?? SansDate, 2 + (m.N("Ordre") ?? -1), m.Plein("NumeroMention"), null, depot is null ? [] : [EvenementDepot(depot)], m.B("EstDiffusableHistorique"), false,
                m.T("Texte").Split(Lignes, StringSplitOptions.RemoveEmptyEntries)));
        }
        passages.Sort((x, y) => x.Date.Date.CompareTo(y.Date.Date) is not 0 and var d ? d : x.Ordre.CompareTo(y.Ordre) is not 0 and var o ? o : Francais.Compare(x.Formalite, y.Formalite) is not 0 and var f ? f : x.Radie ? 1 : y.Radie ? -1 : 0);
        var depots = t.Depots.OrderBy(d => CodeDepot(d), StringComparer.Ordinal).ThenBy(d => d.D("DateDepot")?.Date).ThenBy(d => d.T("NumeroDepot"), Francais)
            .Select(d => new Passage(d.D("DateDepot") ?? SansDate, 0, null, null, [EvenementDepot(d)], false, PourInpi && !d.B("EstEnvoyeInpi"), null).Element(null));
        return passages.Select((p, i) => p.Element(i + 1)).Concat(depots)
            .Concat(t.Divergences.Select(v => new Passage(v.D("CreeLe") ?? SansDate, 0, null, null, v.N("IdAction") is { } a ? Evenements(a) : [], false, false, null).Element(null)));
    }

    /// <summary>4600 depot d'actes, 4602 comptes annuels, 4603 comptes annules et remplaces.</summary>
    private string CodeDepot(LigneKbis d) => !EstDca(d) ? "4600" : d.T("NumeroDepotRemplace").Length > 0 ? "4603" : "4602";

    private XElement EvenementDepot(LigneKbis d)
    {
        var dca = EstDca(d);
        return X("Evenement", T("NumeroEvenement", $"{d.T("Id")}_{(dca ? "DCA" + (d.T("NumeroDepotRemplace").Length > 0 ? "_X" : "") : "DAS")}"), T("CodeEvenement", CodeDepot(d)), T(dca ? "BilanNumeroDepot" : "ActeNumeroDepot", d.T("NumeroDepot")),
            J("DateEffet", d.D("DateDepot")));
    }

    private static readonly Regex SurEtablissement = new("4014|4100|4106|4107|4108|4110|4111|4112|4113|4114|4116|4117|4502"), SurDirigeant = new("4200|4201|4202|4203|4204|4205|4206");

    /// <summary>EvenementRcs.GetKbisXmlEvenementTous : un evenement sur un etablissement ou un dirigeant se dit autant de fois qu'il y en a de concernes.</summary>
    private List<XElement> Evenements(int action)
    {
        var dits = new List<XElement>();
        foreach (var v in t.Evenements.Where(v => v.N("IdAction") == action))
        {
            if (l["Evenement", v.T("TypeEvenement")] is not { Infogreffe.Length: > 0 } code) continue;
            var ferme = code.Infogreffe == "4101";
            var (nom, numeros) = ferme ? ("EtablissementNumeroChrono", t.Etablissements.Where(e => e.N("IdActionFin") == action && e.N("Numero") != -1).Select(e => e.N("Numero")).Distinct())
                : SurEtablissement.IsMatch(code.Infogreffe) ? ("EtablissementNumeroChrono", t.Etablissements.Where(e => e.N("IdAction") == action).Select(e => e.N("Numero")).Distinct())
                : SurDirigeant.IsMatch(code.Infogreffe) ? ("RepresentantNumeroChrono", t.Dirigeants.Where(d => d.N("IdAction") == action).Select(d => d.N("Numero"))) : ("", []);
            var evenement = $"{v.T("Id")}_{v.T("TypeEvenement")}";
            XElement Dit(int? n) => X("Evenement", T("NumeroEvenement", n is { } i ? $"{evenement}_{i.ToString(C)}" : evenement), T("CodeEvenement", code.Infogreffe), n is { } j ? T(nom, j.ToString(C)) : null, J("DateEffet", v.D("DateEffet")));
            dits.AddRange(numeros.Order().Select(n => (int?)n).DefaultIfEmpty(null).Select(Dit));
        }
        return dits;
    }

    // ================================================================================================= les beneficiaires effectifs

    private XElement Beneficiaire(LigneKbis b)
    {
        // Cinq chiffres au plus : le schema n'en prend pas davantage.
        var numero = b.N("Id")!.Value is >= 100000 and var grand ? grand % 100000 : b.N("Id")!.Value;
        return X("Beneficiaire", [T("NumeroChrono", numero.ToString(C)), Physique(b, Adresse("AdresseDomicile", Lieu(b), true)), X("ListeControle", [.. Controles(b)]),
            .. t.Signalements.Where(s => s.T("TypeDivergence") != Absence && s.N("IdBeneficiaireEffectif") == b.N("Id")).Select(s => Signalement("SignalementDivergence", s)), J("DateEffet", b.D("DateEffet") ?? SansDate)]);
    }

    private static readonly (string Code, string Libelle) Direct = ("DIRECT", "en détention directe"), Indivision = ("IND_INDIV", "en détention indirecte par le biais d'une indivision"),
        ParSociete = ("IND_PM", "en détention indirecte par le biais d'une ou plusieurs personnes morales"), Indirect = ("INDIRECT", "en détention indirecte");

    private IEnumerable<XElement> Controles(LigneKbis b)
    {
        XElement Controle(string code, string libelle, string? total, params XElement?[] detentions) => X("Controle", [X("TypeControle", T("Code", code), T("Libelle", libelle)), total is null ? null : Somme("PctTotal", b.M(total)), .. detentions]);
        XElement? Detention((string Code, string Libelle) lien, string? pleine, string? nue, string? usufruit, string total, bool societe = false)
        {
            XElement?[] parts = [pleine is null ? null : Somme("PleinePropriete", b.M(pleine)), nue is null ? null : Somme("NuePropriete", b.M(nue)), usufruit is null ? null : Somme("Usufruit", b.M(usufruit)), Somme("Global", b.M(total))];
            return parts.All(p => p is null) ? null : X("Detention", X("TypeLien", T("Code", lien.Code), T("Libelle", lien.Libelle)), X("Pourcentage", parts), societe ? T("ModaliteControle", "") : null);
        }
        bool Dit(params string[] colonnes) => colonnes.Any(c => b.M(c) is not null);
        var dits = new List<XElement>();
        if (Dit("PartCapital", "CapitalDirect", "CapitalDirectPlein", "CapitalDirectNu", "CapitalIndivision", "CapitalIndivisionPlein", "CapitalIndivisionNu", "CapitalSociete", "CapitalSocietePlein", "CapitalSocieteNu"))
        {
            var (code, libelle) = b.B("EstTitulaire") ? ("TIT_CAPITAL", "titulaire du capital")
                : b.B("AVocation") ? ("VOC_TITULAIRE", "vocation par l'effet d'un acte juridique à devenir titulaire de plus de 25% du capital") : ("DET_CAPITAL", "détention du capital");
            dits.Add(Controle(code, libelle, "PartCapital", Detention(Direct, "CapitalDirectPlein", "CapitalDirectNu", null, "CapitalDirect"), Detention(Indivision, "CapitalIndivisionPlein", "CapitalIndivisionNu", null, "CapitalIndivision"),
                Detention(ParSociete, "CapitalSocietePlein", "CapitalSocieteNu", null, "CapitalSociete", societe: true)));
        }
        if (Dit("PartVotes", "VotesDirect", "VotesDirectPlein", "VotesDirectNu", "VotesDirectUsufruit", "VotesIndivision", "VotesIndivisionPlein", "VotesIndivisionNu", "VotesIndivisionUsufruit", "VotesSociete", "VotesSocietePlein",
                "VotesSocieteNu", "VotesSocieteUsufruit", "VotesIndirect"))
            dits.Add(Controle("DET_VOTE", "détention de droits de vote", "PartVotes", Detention(Direct, "VotesDirectPlein", "VotesDirectNu", "VotesDirectUsufruit", "VotesDirect"),
                Detention(Indivision, "VotesIndivisionPlein", "VotesIndivisionNu", "VotesIndivisionUsufruit", "VotesIndivision"), Detention(Indirect, null, null, null, "VotesIndirect"),
                Detention(ParSociete, "VotesSocietePlein", "VotesSocieteNu", "VotesSocieteUsufruit", "VotesSociete", societe: true)));
        if (Dit("PartPlacement", "PartPlacementDirecte", "PartPlacementIndirecte"))
            dits.Add(Controle("DET_PARTS_ACTIONS", "détention de parts ou actions du placement collectif", "PartPlacement", Detention(Direct, null, null, null, "PartPlacementDirecte"), Detention(Indirect, null, null, null, "PartPlacementIndirecte")));
        if (b.B("PeutNommer")) dits.Add(Controle("POUV_NOM", "Pouvoir de nommer ou de révoquer la majorité des membres des organes d’administration", null));
        if (b.B("DecideEnAssemblee")) dits.Add(Controle("DETERM_DECISIONS", "Détermination en fait des décisions dans les assemblées générales", null));
        if (b.B("ParAutreMoyen")) dits.Add(Controle("POUV_CTRL", "Autre pouvoir de contrôle sur les organes d’administration", null));
        if (b.B("EstGestionDeleguee"))
            dits.Add(X("Representant", X("DirigeantSocieteGestion", X("Identification", T("Denomination", b.T("DenominationGestion")), B("AssocieUnique", false)),
                X("ImmatriculationFrance", T("Siren", b.T("SirenGestion")), X("Greffe", T("Code", b.T("CodeGreffe")), T("Libelle", ""))), Adresse("Adresse", Lieu(b, "IdAdresseGestion"), true, true))));
        if (dits.Count == 0 && b.B("EstRepresentantLegal")) dits.Add(X("Representant", B("RepresentantLegal", true)));
        return dits;
    }
}

/// <summary>Les controles qu'Infogreffe fait sur un Kbis recu, en clair : LIBELLE_ERREUR de la base EDI de RIG v2 (KBISXML_CI), lue le 23/12/2026 dans EDI_GREFFE_2025.
/// Les codes que le partenaire n'explique pas (« . ») n'y sont pas : leur code est affiche.</summary>
public static class ControlesKbis
{
    private static readonly Dictionary<string, string> Libelles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ERR1"] = "Incohérence sur le Numéro d'envoi du dossier.",
        ["ERR2"] = "Le statut du dossier (A, B, C, D, AC, I) est incorrect.",
        ["ERR3"] = "Le numéro SIREN du dossier n'est pas valide.",
        ["ERR4"] = "Un numéro SIREN contenu dans le dossier (representants, intervenants, ...) n'est pas valide.",
        ["ERR5"] = "Le numéro SIRET(NIC) de l'établissement n'est pas valide.",
        ["ERR6"] = "Le NIC existe déjà sur un autre établissement de ce dossier.",
        ["ERR7"] = "Le SIREN existe sur un autre dossier vivant du Greffe.",
        ["ERR8"] = "Incohérence entre le type d'inscription (principale ou secondaire) et les types d'établissements transmis (siège, siège étranger, établissement principal, établissement secondaire ).",
        ["ERR9"] = "Localisation des établissements dans le ressort",
        ["ERR10"] = "Donnée codifiée non présente dans le référentiel.",
        ["ERR11"] = "Aucun dirigeant en fonction dans le dossier.",
        ["ERR12"] = "Forme juridique absente.",
        ["ERR13"] = "Un dossier de type AC, I ne peut pas contenir d'établissements.",
        ["ERR14"] = "Plusieurs DAP contiennent le même identifiant.",
        ["ERR15"] = "Intégrité id DAP entre données EIRL et dépôts.",
        ["ERR16"] = "Le dépôt doit être obligatoirement lié à une DAP.",
        ["ERR17"] = "Société ne déposant pas de bilans ou d'actes.",
        ["ERR18"] = "La personne doit avoir plus de 16 ans (date de naissance).",
        ["ERR19"] = "La date de naissance est inférieure à la date minimum acceptable.",
        ["ERR20"] = "La date doit-être obligatoirement inférieure à la date du jour.",
        ["ERR21"] = "La date est inférieure à la date minimum acceptable.",
        ["ERR22"] = "La date est supérieure à la date maximum acceptable.",
        ["ERR23"] = "Cohérence version/type dossier.",
        ["ERR24"] = "Référentiels SES_EMETTEUR,  GREFFE_EDI.",
        ["ERR25"] = "Le caractère sédentaire ne peut-être présent que pour une personne physique.",
        ["ERR26"] = "Validité du numéro de dépôt.",
        ["ERR27"] = "Information n'ayant pas lieu d'être pour un dossier secondaire.",
        ["ERR28"] = "Un dirigeant ne peut pas figurer dans un dossier personne physique.",
        ["ERR29"] = "Date d'immatriculation ou date debut activite ou No identification ou adresse n'est pas renseignée.",
        ["ERR30"] = "Sanctions personnelles (lien manquant vers observation et/ou representant)",
        ["ERR31"] = "Un dossier de type A ne peut pas contenir un établissement de type siège.",
        ["ERR32"] = "Date parution journal trop lointaine dans le futur.",
        ["ERR33"] = "Il existe des balises texte illimité tronquées en base.",
        ["ERR34"] = "Le nom patronymique est obligatoire pour les personnes physiques.",
        ["ERR35"] = "Dates devant être <= à date du jour + MM (paramétré en base).",
        ["ERR36"] = "Complément d'information autorisé sur certains codes qualité.",
        ["ERR37"] = "Problème d'unicité d'un chrono.",
        ["ERR42"] = "Contrôle de validité de l'identifiant de l'evenement",
        ["ERR43"] = "L'identifiant de l'evenement est obligatoire",
        ["ERR44"] = "Le montant capital doit être renseigné.",
        ["ERR45"] = "Controle informations personne physique",
        ["ERR46"] = "Résultat de l'exercice invalide",
        ["ERR47"] = "Le code postal est obligatoire",
        ["ERR49"] = "Greffe supprimé",
        ["ERR52"] = "Erreur bénéficiaire effectif",
        ["ERR53"] = "Erreur bénéficiaire effectif",
        ["ERR55"] = "Erreur BRIS",
        ["ERR61"] = "Site internet incorrect",
        ["ERR63"] = "Erreur BRIS",
        ["ERR65"] = "Erreur BRIS",
        ["ERR66"] = "Erreur BRIS",
        ["ERR67"] = "Date de naissance obligatoire",
        ["ERR999"] = "Exception java",
    };

    public static string Libelle(string code) => Libelles.GetValueOrDefault(code, code);
}
