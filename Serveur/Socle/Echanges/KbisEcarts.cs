using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// CE QUI A CHANGE ENTRE DEUX KBIS SUCCESSIFS D'UN DOSSIER (lot 39 du plan-9ec7f16d, 25/12/2026) : la matiere du registre des corrections internes (CORRINT_1, FluxCorrectionsInternes.cs).
/// SOURCE : RigMetier\KBisXml\KbisXml.cs (Diff), DossierXml.cs (un Diff par type du Kbis) et KbisXmlDiff.cs (GetChangementChamp). Le texte rendu est celui que RIG v2 garde dans KBIS_XML_DIFF ; le banc le
/// compare a celui du code de RIG v2 compile tel quel (tests\EchangesCheck\KbisEcarts.cs). Ses singularites sont reprises : chacune est dite a sa place.
/// CE QUI N'Y EST PAS : les agents commerciaux, les EIRL et les non-inscrits (PersonneRSAC, PersonneRSEIRL, NonInscrit), que le registre ecarte avant de comparer (type de registre autre que RCS).
/// LA OU RIG v2 S'ARRETE sur une donnee absente (exception avalee : le dossier entier disparait du registre), la V3 dit l'ecart.
/// </summary>
internal sealed partial class KbisEcarts
{
    private const string Extrait = ".Dossier.Extrait", EtabRessort = Extrait + ".Etablissement.EtablissementDansRessort", Fonds = EtabRessort + ".ActiviteFonds", CheminPersonne = Extrait + ".Personne",
        CheminPm = CheminPersonne + ".PersonneRCS.PersonneMorale", CheminPp = CheminPersonne + ".PersonneRCS.PersonnePhysique", CheminRepresentant = Extrait + ".Representant";

    private const string Observations = "OBSERVATIONS ET RENSEIGNEMENTS COMPLEMENTAIRES",
        Procedures = "MENTIONS DES DECISIONS INTERVENUES DANS DES PROCEDURES DE SAUVEGARDE, DE REDRESSEMENT JUDICIAIRE, DE LIQUIDATION JUDICIAIRE, DE REGLEMENT JUDICIAIRE OU DE LIQUIDATION DES BIENS",
        Gestion = "GESTION, DIRECTION, ADMINISTRATION, CONTRÔLE, ASSOCIES OU MEMBRES", SectionPm = "IDENTIFICATION DE LA PERSONNE MORALE", SectionPp = "IDENTIFICATION DE LA PERSONNE PHYSIQUE",
        SectionSiege = "RENSEIGNEMENTS RELATIFS A LA PERSONNE MORALE", SectionPrincipal = "RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL",
        SectionSecondaire = "RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT SECONDAIRE", SectionAutres = "RENSEIGNEMENTS RELATIFS AUX AUTRES ETABLISSEMENTS DANS LE RESSORT",
        SectionHorsRessort = "IMMATRICULATIONS HORS RESSORT", SectionPatrimoine = "RENSEIGNEMENTS RELATIFS A L'AFFECTATION DU PATRIMOINE",
        SectionConjoint = "IDENTIFICATION DU CONJOINT OU DE LA PERSONNE LIEE PAR UN PACTE CIVIL DE SOLIDARITE QUI COLLABORE A L'ACTIVITE COMMERCIALE";

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Le premier etablissement secondaire rencontre (ExtraitType.NumeroChronoEtablissementSecondaire) : les suivants vont dans « autres etablissements dans le ressort ».</summary>
    private string secondaire = "";

    /// <summary>KbisXml.Diff : les changements de <paramref name="avant"/> a <paramref name="apres"/>, par section ; vide si rien ne change, ou si l'un des deux Kbis manque ou ne se lit pas.</summary>
    internal static string Comparer(string? avant, string? apres)
    {
        if (string.IsNullOrEmpty(avant) || string.IsNullOrEmpty(apres)) return "";
        XElement? a, b;
        try { (a, b) = (XDocument.Parse(avant).Root, XDocument.Parse(apres).Root); }
        catch (System.Xml.XmlException) { return ""; }
        // Les sauts de ligne a l'interieur des valeurs ne passent pas (RegEx.SupprimerSautLigne).
        var ecarts = new KbisEcarts().Dossier(E(a, "Extrait"), E(b, "Extrait")).Select(e => e.EnXml().Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal)).ToList();
        if (ecarts.Count == 0) return "";
        // « titre » trie comme Windows compare les mots (List.Sort de RIG v2) : l'apostrophe et le tiret ne comptent pas, « LA PERSONNE » vient avant « L'ACTIVITE ».
        static string Section(string e) => TitreDeSection().Match(e).Groups[1].Value;
        var tries = ecarts.GroupBy(Section).OrderBy(g => g.Key.Replace("'", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal), StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.None)).SelectMany(g => g);
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?><racine>" + string.Concat(tries) + "</racine>";
    }

    [GeneratedRegex("titre=\"([^\"]+)\"")]
    private static partial Regex TitreDeSection();

    // ------------------------------------------------------------------------------------------------------------- UN CHANGEMENT (KbisXmlDiff.GetChangementChamp)

    /// <summary>Un changement tel que KBIS_XML_DIFF le porte.</summary>
    internal sealed record Ecart(string Section, string Chemin, string Libelle, string Ancienne, string Nouvelle, string AncienChamp, string NouveauChamp)
    {
        public string EnXml()
        {
            static string Net(string s) => s.Replace("\n", "", StringComparison.Ordinal).Replace("\t", "", StringComparison.Ordinal);
            return $"<section titre=\"{Net(Section)}\"><chemin>{Net(Chemin)}</chemin><libelle>{Net(Libelle)}</libelle><ancienneValeur>{Net(Ancienne)}</ancienneValeur><nouvelleValeur>{Net(Nouvelle)}</nouvelleValeur>"
                + (AncienChamp != NouveauChamp ? $"<ancienChamp>{AncienChamp}</ancienChamp><nouveauChamp>{NouveauChamp}</nouveauChamp>" : $"<champ>{NouveauChamp}</champ>") + "</section>";
        }
    }

    private static bool Differentes(string a, string b)
        => string.Compare(Blancs().Replace(a, " ").Trim(), Blancs().Replace(b, " ").Trim(), Fr, CompareOptions.IgnoreCase) != 0;

    [GeneratedRegex("[ ]+")]
    private static partial Regex Blancs();

    [GeneratedRegex("[0-9a-zA-Z]+")]
    private static partial Regex Lettres();

    private static IEnumerable<Ecart> Changement(string champ, string chemin, string? valeur1, string? valeur2, string libelle, string section) => Changement(champ, champ, chemin, valeur1, valeur2, libelle, section);

    private static IEnumerable<Ecart> Changement(string ancien, string nouveau, string chemin, string? valeur1, string? valeur2, string libelle, string section)
    {
        if (string.IsNullOrEmpty(valeur1)) ancien = "";
        if (string.IsNullOrEmpty(valeur2)) nouveau = "";
        var (v1, v2) = ((valeur1 ?? "").Trim(), (valeur2 ?? "").Trim());
        if (!Differentes(v1, v2) || !new[] { libelle, chemin, v1, v2 }.Any(Lettres().IsMatch)) yield break;
        if (section.Length == 0) section = chemin;
        static bool Est(string v, string mot) => v.Equals(mot, StringComparison.OrdinalIgnoreCase);
        // Une case cochee ou decochee se dit par le nom du champ, a la place de sa valeur.
        if (Est(v1, "true") || Est(v2, "false")) (v1, nouveau, v2, ancien) = (nouveau, "", "", "");
        if (Est(v1, "false") || Est(v2, "true")) (v2, ancien, v1, nouveau) = (nouveau, "", "", "");
        static string Mot(string v) => v switch { "TACITE" => "Renouvelable par tacite reconduction", "AUCUN" => "Aucun renouvellement", _ => v };
        (v1, v2) = (Mot(v1), Mot(v2));
        if (v1.Length > 0 || v2.Length > 0) yield return new Ecart(section, chemin, libelle, v1, v2, ancien, nouveau);
    }

    // ------------------------------------------------------------------------------------------------------------- LIRE UN KBIS (les valeurs que XmlSerializer donne a DossierXmlGenere.cs)

    private static XElement? E(XElement? e, string chemin)
    {
        foreach (var nom in chemin.Split('/')) e = e?.Elements().FirstOrDefault(x => x.Name.LocalName == nom);
        return e;
    }

    private static List<XElement> Tous(XElement? e, string nom) => e is null ? [] : [.. e.Elements().Where(x => x.Name.LocalName == nom)];

    /// <summary>Un texte ; null : l'element n'y est pas.</summary>
    private static string? T(XElement? e, string chemin) => E(e, chemin)?.Value;

    /// <summary>Une case : false quand elle n'y est pas, ou <paramref name="absente"/>.</summary>
    private static string B(XElement? e, string nom, bool absente = false) => (E(e, nom) is { } x ? x.Value.Trim() is "true" or "1" : absente) ? "True" : "False";

    private static DateTime D(XElement? e, string nom) => DateTime.TryParse(T(e, nom), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : DateTime.MinValue;

    private static string Court(DateTime d) => d.ToString("dd/MM/yyyy", Fr);

    /// <summary>Une date dite seulement si elle est posee.</summary>
    private static string Jour(XElement? e, string nom) => D(e, nom) is var d && d > DateTime.MinValue ? Court(d) : "";

    private static int Rang(XElement e) => int.TryParse(T(e, "NumeroChrono"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;

    /// <summary>« ligne 1 ligne 2 ligne 3 code ville  » : un blanc apres chaque partie, meme absente.</summary>
    private static string Lignes(XElement? adresse) => adresse is null ? "" : string.Concat(new[] { "Ligne1", "Ligne2", "Ligne3", "CodePostal", "BureauDistributeur" }.Select(l => T(adresse, l) + " "));

    /// <summary>AdresseType.getDescription : les seules parties presentes, et le pays.</summary>
    private static string Adresse(XElement? a)
        => string.Concat(new[] { "Ligne1", "Ligne2", "Ligne3", "CodePostal", "BureauDistributeur" }.Select(l => T(a, l) is { } v ? v + " " : "")) + (E(a, "Pays") is { } p ? T(p, "Libelle") + " " : "");

    /// <summary>Le premier element choisi, retire de <paramref name="liste"/>.</summary>
    private static XElement? Prendre(List<XElement> liste, Predicate<XElement> choix)
    {
        if (liste.Find(choix) is not { } trouve) return null;
        liste.Remove(trouve);
        return trouve;
    }

    // ------------------------------------------------------------------------------------------------------------- LE DOSSIER (ExtraitType.Diff)

    private IEnumerable<Ecart> Dossier(XElement? a, XElement? b)
    {
        if (a is null) return [];
        var ecarts = new List<Ecart>();
        ecarts.AddRange(ParNumero(a, b, "Etablissement", Etablissement));
        if (E(a, "Personne") is not null || E(b, "Personne") is not null) ecarts.AddRange(Personne(E(a, "Personne"), E(b, "Personne")));
        ecarts.AddRange(ParNumero(a, b, "Observation", Observation));
        ecarts.AddRange(ParNumero(a, b, "Representant", Representant));
        return ecarts;
    }

    /// <summary>Ceux du meme numero d'abord, dans l'ordre d'avant ; puis les disparus ; puis les nouveaux.</summary>
    private static List<Ecart> ParNumero(XElement a, XElement? b, string nom, Func<XElement?, XElement?, IEnumerable<Ecart>> comparer)
    {
        var (apres, disparus, ecarts) = (Tous(b, nom), new List<XElement>(), new List<Ecart>());
        foreach (var x in Tous(a, nom))
            if (Prendre(apres, y => Rang(y) == Rang(x)) is { } y) ecarts.AddRange(comparer(x, y)); else disparus.Add(x);
        foreach (var x in disparus) ecarts.AddRange(comparer(x, null));
        foreach (var y in apres) ecarts.AddRange(comparer(null, y));
        return ecarts;
    }

    /// <summary>ObservationType : une mention nouvelle est toujours dans les observations, meme judiciaire (RIG v2 lit la section sur la mention d'avant, vide).</summary>
    private static IEnumerable<Ecart> Observation(XElement? a, XElement? b)
    {
        static string Texte(XElement? o) => o is null || B(o, "RevelableExtraits") == "False" ? ""
            : $"(b) -mention n° {T(o, "Numero")} du {Court(D(o, "Date"))} (/b) {string.Concat(Tous(o, "Texte").Select(t => t.Value + "\r\n"))}";
        return Changement("l'observation", Extrait, Tous(a, "Texte").Count > 0 ? Texte(a) : "", Texte(b), "", T(a, "TypeAgrege") == "JUDICIAIRE" ? Procedures : Observations);
    }

    // ------------------------------------------------------------------------------------------------------------- LA PERSONNE

    private static XElement? Morale(XElement? personne) => E(personne, "PersonneRCS/PersonneMorale");

    private static XElement? Physique(XElement? personne) => E(personne, "PersonneRCS/PersonnePhysique");

    private static string SectionPersonne(XElement p) => Morale(p) is not null ? SectionPm : Physique(p) is not null ? SectionPp : Gestion;

    private static string LibellePersonne(XElement p) => (E(Morale(p), "Identification") is { } i ? T(i, "Denomination") + " " + (E(i, "FormeJuridique") is { } f ? T(f, "Libelle") + " " : "") : "")
        + Lignes(E(Physique(p), "Identification/AdresseDomicile"));

    private static List<Ecart> Personne(XElement? a, XElement? b)
    {
        static string Nom(XElement p) => T(Morale(p), "Identification/Denomination") + (E(Physique(p), "Identification/Nom") is { } n ? T(n, "NomPatronymique") + " " + T(Physique(p), "Identification/Prenoms") : "");
        if (a is null) return [.. Changement("", "la personne", Extrait, "", Nom(b!), LibellePersonne(b!), SectionPersonne(b!))];
        if (b is null) return [.. Changement("la personne", "", Extrait, Nom(a), "", LibellePersonne(a), SectionPersonne(a))];
        var (section, libelle) = (SectionPersonne(a), LibellePersonne(a));
        var l = new List<Ecart>();
        l.AddRange(Changement("Siren", CheminPersonne, T(a, "DonneesInsee/Siren"), T(b, "DonneesInsee/Siren"), "", section));
        l.AddRange(Changement("Greffe", CheminPersonne + ".Identifiant.Greffe", T(a, "Identifiant/Greffe/Libelle"), T(b, "Identifiant/Greffe/Libelle"), "", section));
        var (ra, rb) = (E(a, "Radiation"), E(b, "Radiation"));
        l.AddRange(Changement("la date d'effet de radiation", CheminPersonne + ".Radiation", Jour(ra, "DateEffetRadiation"), Jour(rb, "DateEffetRadiation"), "", "RADIATION"));
        l.AddRange(Changement("la date de radiation", CheminPersonne + ".Radiation", Jour(ra, "DateRadiation"), Jour(rb, "DateRadiation"), "", "RADIATION"));
        l.AddRange(Changement("le motif de radiation", CheminPersonne + ".Radiation", T(ra, "MotifRadiation/Libelle"), T(rb, "MotifRadiation/Libelle"), "", "RADIATION"));
        var (x, y) = (E(a, "PersonneRCS"), E(b, "PersonneRCS"));
        if (x is null && y is null) return l;

        var chemin = CheminPersonne + ".PersonneRCS";
        var (aa, ab) = (E(x, "Activite"), E(y, "Activite"));
        l.AddRange(Changement("la date de cessation d'activité", chemin + ".Activite", Jour(aa, "DateCessationActivite"), Jour(ab, "DateCessationActivite"), "", section));
        l.AddRange(Changement("la date de début d'activité", chemin + ".Activite", Jour(aa, "DateDebutActivite"), Jour(ab, "DateDebutActivite"), "", section));
        l.AddRange(Changement("la date de début de première activité", chemin + ".Activite", Jour(aa, "DateDebutPremiereActivite"), Jour(ab, "DateDebutPremiereActivite"), "", section));
        // Sans l'element, « sans activite » vaut vrai (constructeur d'ActivitePersonneType).
        l.AddRange(Changement("Sans activité depuis l'immatriculation", chemin + ".Activite", aa is null ? "" : B(aa, "SansActiviteDepuisImmatriculation", true), ab is null ? "" : B(ab, "SansActiviteDepuisImmatriculation", true), "", section));
        var (ia, ib) = (E(x, "ImmatriculationRCS"), E(y, "ImmatriculationRCS"));
        l.AddRange(Changement("la date d'immatriculation", chemin + ".ImmatriculationRCS", Jour(ia, "DateImmatriculation"), Jour(ib, "DateImmatriculation"), libelle, section));
        l.AddRange(Changement("la date de première immatriculation", chemin + ".ImmatriculationRCS", Jour(ia, "DatePremiereImmatriculation"), Jour(ib, "DatePremiereImmatriculation"), libelle, section));
        // Une procedure sans date de jugement donne « 01/01/0001 » dans RIG v2.
        var (ca, cb) = (E(x, "ProcedureCollective"), E(y, "ProcedureCollective"));
        l.AddRange(Changement("la date du jugement", CheminPersonne, ca is null ? "" : Court(D(ca, "DateJugementOuverture")), cb is null ? "" : Court(D(cb, "DateJugementOuverture")), "", section));
        l.AddRange(Changement("le dernier état de la procedure", CheminPersonne, T(ca, "DernierEtatProcedure"), T(cb, "DernierEtatProcedure"), "", section));
        l.AddRange(Changement("", CheminPersonne, ca is null ? "" : B(ca, "DiffusablePCL", true), cb is null ? "" : B(cb, "DiffusablePCL", true), "", section));
        l.AddRange(Transfert(E(x, "Transfert"), E(y, "Transfert"), libelle, section));
        if (Morale(a) is not null || Morale(b) is not null) l.AddRange(PersonneMorale(Morale(a), Morale(b), libelle, section));
        if (Physique(a) is not null || Physique(b) is not null) l.AddRange(PersonnePhysique(Physique(a), Physique(b), libelle, section));
        return l;
    }

    private static List<Ecart> Transfert(XElement? a, XElement? b, string libelle, string section)
    {
        var l = new List<Ecart>();
        var (x, y) = (E(a, "TransfertArrivee"), E(b, "TransfertArrivee"));
        const string chemin = CheminPersonne + ".PersonneRCS.Transfert.TransfertArrivee";
        // « Adresse » devient « Adresse du siege » jusque dans le chemin et la valeur (Replace de RIG v2).
        static IEnumerable<Ecart> DuSiege(IEnumerable<Ecart> ecarts) => ecarts.Select(e => e with { Chemin = Siege(e.Chemin), Ancienne = Siege(e.Ancienne), Nouvelle = Siege(e.Nouvelle), Libelle = Siege(e.Libelle) });
        static string Siege(string s) => s.Replace("Adresse", "Adresse du siège", StringComparison.Ordinal);
        if (E(x, "AdresseAncienSiege") is { } ancien) l.AddRange(DuSiege(Changement("l'adresse de l'établissement", EtabRessort + ".Adresse", Adresse(ancien), Adresse(E(y, "AdresseAncienSiege")), libelle, section)));
        if (x is not null || y is not null)
        {
            l.AddRange(Changement("le statut de l'ancien dossier", chemin, T(x, "AncienDossier/Statut"), T(y, "AncienDossier/Statut"), libelle, section));
            l.AddRange(Changement("l'ancien greffe", chemin, T(x, "AncienGreffe/Libelle"), T(y, "AncienGreffe/Libelle"), libelle, section));
            l.AddRange(Changement("Date de dépôt d'acte", chemin, Jour(x, "DateDepotActe"), Jour(y, "DateDepotActe"), libelle, section));
            l.AddRange(Changement("Date de transfert", chemin, Jour(x, "DateTransfert"), Jour(y, "DateTransfert"), libelle, section));
            l.AddRange(Changement("Numéro d'acte", chemin, T(x, "NumeroActe"), T(y, "NumeroActe"), libelle, section));
            l.AddRange(Parution(E(x, "ParutionJournal"), E(y, "ParutionJournal"), chemin + ".ParutionJournal", libelle, section));
        }
        (x, y) = (E(a, "TransfertDepart"), E(b, "TransfertDepart"));
        foreach (var (champ, nom) in new[] { ("Statut nouveau dossier", "NouveauDossier/Statut"), ("Millésime nouveau dossier", "NouveauDossier/Millesime"), ("Chrono nouveau dossier", "NouveauDossier/Chrono"), ("Nouveau greffe", "NouveauGreffe/Libelle") })
            l.AddRange(Changement(champ, CheminPm, T(x, nom), T(y, nom), libelle, section));
        l.AddRange(DuSiege(Changement("l'adresse de l'établissement", EtabRessort + ".Adresse", Adresse(E(x, "NouvelleAdresseSiege")), Adresse(E(y, "NouvelleAdresseSiege")), libelle, section)));
        return l;
    }

    private static List<Ecart> PersonneMorale(XElement? a, XElement? b, string libelle, string section)
    {
        var l = new List<Ecart>();
        var (v1, v2) = (T(a, "ActivitePrincipaleEntreprise"), T(b, "ActivitePrincipaleEntreprise"));
        l.AddRange(Changement("l'activité principale de l'entreprise", CheminPm, v1, v2, "", section));
        // Sans capital, RIG v2 compare encore l'activite sous le nom du capital : la societe sans capital dont l'activite change a les deux lignes.
        static string Montant(XElement? p) => (double.TryParse(T(p, "Capital/Montant"), NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : 0d).ToString(Fr) + " ";
        if (E(a, "Capital") is not null) v1 = Montant(a) + T(a, "Capital/Devise/Libelle");
        if (E(b, "Capital/Devise") is not null) v2 = Montant(b) + T(b, "Capital/Devise/Libelle");
        l.AddRange(Changement("Montant du capital ou montant minimum statutaire si société à capital variable", CheminPm + ".Capital", v1, v2, "", section));

        var (x, y) = (E(a, "Constitution"), E(b, "Constitution"));
        l.AddRange(Changement("Date de dépôt d'acte", CheminPm, Jour(x, "DateDepotActe"), Jour(y, "DateDepotActe"), "", section));
        static string Fin(XElement? f) => E(f, "DateFinSociete") is not null ? "(b)Jusqu'au :(/b) " + Court(D(f, "DateFinSociete")) + " " : B(f, "DureeIllimitee") == "True" ? "Durée illimitée " : "";
        var (fa, fb) = (E(x, "FinSociete"), E(y, "FinSociete"));
        l.AddRange(Changement(fa is not null && fb is not null && Fin(fa).Length + Fin(fb).Length == 0 ? "Fin de société" : "la durée de la personne morale", CheminPm, Fin(fa) + T(fa, "Complement"), Fin(fb) + T(fb, "Complement"), "", section));
        foreach (var (champ, nom) in new[] { ("Greffe", "Greffe/Libelle"), ("Numéro d'acte", "NumeroActe"), ("Ancien numéro d'acte", "NumeroActeOld"), ("Origine", "Origine") }) l.AddRange(Changement(champ, CheminPm, T(x, nom), T(y, nom), "", section));
        if (E(x, "ParutionJournal") is { } parution) l.AddRange(Parution(parution, E(y, "ParutionJournal"), CheminPersonne + ".PersonneRCS.Transfert.TransfertArrivee.ParutionJournal", libelle, section));

        l.AddRange(Changement("la date d'agrément", CheminPm, Jour(a, "DateAgrement"), Jour(b, "DateAgrement"), "", section));
        l.AddRange(Changement("la date de clôture", CheminPm, T(a, "DateCloture/DateCloture"), T(b, "DateCloture/DateCloture"), "", section));
        l.AddRange(Changement("la date de clôture exceptionnelle", CheminPm, Jour(E(a, "DateCloture"), "DateClotureExceptionnelle"), Jour(E(b, "DateCloture"), "DateClotureExceptionnelle"), "", section));
        if (E(a, "Identification") is not null || E(b, "Identification") is not null) l.AddRange(IdentiteMorale(E(a, "Identification"), E(b, "Identification"), CheminPm, section));
        (x, y) = (E(a, "Indicateurs"), E(b, "Indicateurs"));
        l.AddRange(Changement("", "", B(x, "CarenceGerance"), B(y, "CarenceGerance"), libelle, section));
        l.AddRange(Changement("", "", Jour(x, "DateCapitauxPropresInferieursMoitieCapitalSocial"), Jour(y, "DateCapitauxPropresInferieursMoitieCapitalSocial"), libelle, section));
        l.AddRange(Changement("Date de dissolution", "", Jour(x, "DateDissolution"), Jour(y, "DateDissolution"), libelle, section));
        return l;
    }

    private static List<Ecart> IdentiteMorale(XElement? a, XElement? b, string chemin, string section) =>
    [
        .. Changement("Associé unique", chemin + ".Identification", a is null ? "" : B(a, "AssocieUnique"), b is null ? "" : B(b, "AssocieUnique"), "", section),
        .. Changement("la dénomination", chemin + ".Identification", T(a, "Denomination"), T(b, "Denomination"), "", section),
        .. Changement("la forme juridique", chemin + ".Identification.FormeJuridique", T(a, "FormeJuridique/Libelle"), T(b, "FormeJuridique/Libelle"), "", section),
    ];

    private static List<Ecart> PersonnePhysique(XElement? a, XElement? b, string libelle, string section)
    {
        var l = new List<Ecart>();
        l.AddRange(Apparier(Tous(a, "ConjointCollaborateur"), Tous(b, "ConjointCollaborateur"), (x, y) => Rang(x) == Rang(y), (x, y) =>
        [
            .. Changement("Date de fin de collaboration", CheminPp + ".ConjointCollaborateur.Identification", Jour(x, "DateFinCollaboration"), Jour(y, "DateFinCollaboration"), libelle, SectionConjoint),
            .. E(x, "Identification") is not null || E(y, "Identification") is not null ? IdentitePhysique(E(x, "Identification"), E(y, "Identification"), libelle, section) : [],
        ]));
        l.AddRange(Apparier(Tous(a, "DeclarationAffectationPatrimoine"), Tous(b, "DeclarationAffectationPatrimoine"), (x, y) => T(x, "Denomination") == T(y, "Denomination"), (x, y) =>
        {
            static string Dite(XElement? d) => d is null ? "" : T(d, "Denomination") + " " + Lignes(E(d, "AdresseActivite"));
            return Changement("la déclaration d'affectation au patrimoine", CheminPp + ".DeclarationAffectationPatrimoine", Dite(x), Dite(y), libelle, SectionPatrimoine);
        }));
        if (E(a, "Identification") is not null || E(b, "Identification") is not null) l.AddRange(IdentitePhysique(E(a, "Identification"), E(b, "Identification"), libelle, section));
        var (i, j) = (E(a, "Indicateurs"), E(b, "Indicateurs"));
        foreach (var nom in new[] { "EIRL", "Forain" }) l.AddRange(Changement(nom, CheminPp + ".Indicateurs", i is null ? "" : B(i, nom), j is null ? "" : B(j, nom), "", section));
        return l;
    }

    /// <summary>Ceux que <paramref name="pareils"/> rapproche ; un disparu se compare au premier nouveau restant ; puis les nouveaux.</summary>
    private static List<Ecart> Apparier(List<XElement> avant, List<XElement> apres, Func<XElement, XElement, bool> pareils, Func<XElement?, XElement?, IEnumerable<Ecart>> comparer)
    {
        var (l, seuls) = (new List<Ecart>(), new List<XElement>());
        foreach (var x in avant) if (Prendre(apres, y => pareils(x, y)) is { } y) l.AddRange(comparer(x, y)); else seuls.Add(x);
        foreach (var x in seuls) l.AddRange(comparer(x, Prendre(apres, _ => true)));
        foreach (var y in apres) l.AddRange(comparer(null, y));
        return l;
    }

    private static string LieuNaissance(XElement? identite) => E(identite, "LieuNaissance") is { } n && T(n, "LieuNaissance") is { } lieu
        ? $"(b)Né à :(/b) {lieu} {T(n, "ArrondissementNaissance")}{(T(n, "DepartementNaissance") is { Length: > 0 } d ? $" ({d})" : "")}" : "";

    /// <summary>La date de naissance, ou ce qu'on en sait (l'annee, le mois) : le premier element saisi.</summary>
    private static string Naissance(XElement? identite, bool heure) => E(identite, "DateNaissance")?.Elements().FirstOrDefault() is not { } n ? ""
        : n.Name.LocalName == "Date" && DateTime.TryParse(n.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? Court(d) + (heure ? " 00:00:00" : "") : n.Value;

    private static List<Ecart> IdentitePhysique(XElement? a, XElement? b, string libelle, string section)
    {
        const string chemin = CheminPp + ".Identification";
        IEnumerable<Ecart> Un(string champ, string nom) => Changement(champ, chemin, T(a, nom), T(b, nom), libelle, section);
        return
        [
            .. Un("Civilité", "Civilite"), .. Changement("Date de naissance", chemin, Naissance(a, true), Naissance(b, true), libelle, section),
            .. Changement("Lieu de naissance", chemin + ".LieuNaissance", LieuNaissance(a), LieuNaissance(b), "", section), .. Un("Nationalité", "Nationalite/Libelle"), .. Un("Nom patronymique", "Nom/NomPatronymique"),
            .. Un("Nom d'usage", "Nom/NomUsage"), .. Un("Prénoms", "Prenoms"), .. Un("Pseudonyme", "Pseudonyme"), .. Un("Sexe", "Sexe"),
            .. Changement("l'adresse du domicile", EtabRessort + ".Adresse", Adresse(E(a, "AdresseDomicile")), Adresse(E(b, "AdresseDomicile")), libelle, section),
        ];
    }

    private static IEnumerable<Ecart> Parution(XElement? a, XElement? b, string chemin, string libelle, string section)
    {
        static string Dite(XElement? p) => (T(p, "Journal") is { } j ? "(b) Paru dans (/b)" + j : "") + (Jour(p, "Date") is { Length: > 0 } d ? "(b), le (/b)" + d : "") + (Jour(p, "DateFin") is { Length: > 0 } f ? "(b) jusqu'à (/b)" + f : "")
            + (Jour(p, "DateRectificatif") is { Length: > 0 } r ? "(b), rectifié le (/b)" + r : "") + (T(p, "Complement") is { } c ? " " + c : "");
        return Changement("la parution au journal", chemin, Dite(a), Dite(b), libelle, section);
    }

    // ------------------------------------------------------------------------------------------------------------- LES REPRESENTANTS

    private static string Fonction(XElement? r) => T(r, "Fonction/Qualite/Libelle") ?? "";

    private static string LibelleRepresentant(XElement r) => (T(r, "Fonction/Qualite/Libelle") is { } f ? f + " " : "") + (T(r, "PersonneMorale/Identification/Denomination") is { } d ? d + " " : "")
        + (T(r, "PersonnePhysique/Identification/Nom/NomPatronymique") is { } n ? n + " " : "") + (T(r, "PersonnePhysique/Identification/Prenoms") is { } p ? p + " " : "");

    private static string DescriptionRepresentant(XElement r)
    {
        var s = new StringBuilder(T(r, "Fonction/Qualite/Libelle") is { } f ? $"(b){f} (/b) " : "");
        if (E(r, "PersonneMorale") is { } pm)
        {
            if (T(pm, "Identification/Denomination") is { } d) s.Append(d).Append(' ');
            if (E(pm, "Adresse") is { } a) s.Append("(b) Demeurant : (/b) ").Append(Lignes(a));
        }
        if (E(r, "PersonnePhysique/Identification") is not { } i) return s.ToString();
        if (T(i, "Nom/NomPatronymique") is { } nom) s.Append(nom).Append(' ').Append(T(i, "Prenoms") is { } p ? p + " " : "");
        if (E(i, "DateNaissance") is { } ne && E(i, "LieuNaissance") is { } lieu)
            s.Append("(b) Né : (/b) ").Append(ne.Elements().FirstOrDefault()?.Name.LocalName == "Date" ? Naissance(i, false) + " " : "").Append(T(lieu, "LieuNaissance")).Append(' ').Append(T(lieu, "ArrondissementNaissance")).Append(' ');
        if (E(i, "Nationalite") is { } n) s.Append("(b) Nationalité : (/b) ").Append(T(n, "Libelle")).Append(' ');
        if (E(i, "AdresseDomicile") is { } domicile) s.Append("(b) Demeurant : (/b) ").Append(Lignes(domicile));
        return s.ToString();
    }

    private static IEnumerable<Ecart> Representant(XElement? a, XElement? b)
    {
        if (a is null || b is null)
            return Changement(a is null ? "" : "Representant", b is null ? "" : "Representant", CheminRepresentant, a is null ? "" : DescriptionRepresentant(a), b is null ? "" : DescriptionRepresentant(b), LibelleRepresentant(b ?? a!), Gestion);
        // Son complement et sa qualite sont sous son nom d'apres ; le reste sous celui d'avant.
        var (avant, apres) = (LibelleRepresentant(a), LibelleRepresentant(b));
        List<Ecart> l = [.. Changement("complément", CheminRepresentant, T(a, "Complement"), T(b, "Complement"), apres, Gestion), .. Changement("la qualité", CheminRepresentant, Fonction(a), Fonction(b), apres, Gestion)];
        if (E(a, "PersonneMorale") is { } pm) l.AddRange(RepresentantMoral(pm, E(b, "PersonneMorale"), avant));
        var (x, y) = (E(a, "PersonnePhysique"), E(b, "PersonnePhysique"));
        if (x is null && y is null) return l;
        // « La capacite d'engager la societe » n'a pas de nom de champ : seule sa valeur s'imprime.
        l.AddRange(Changement("", CheminRepresentant, T(x, "CapaciteEngagerSociete"), T(y, "CapaciteEngagerSociete"), avant, Gestion));
        if (E(x, "Identification") is not null || E(y, "Identification") is not null) l.AddRange(IdentiteRepresentant(E(x, "Identification"), E(y, "Identification"), avant));
        l.AddRange(Apparier(Tous(x, "ConjointCollaborateur"), Tous(y, "ConjointCollaborateur"), (c, d) => Rang(c) == Rang(d), (c, d) =>
        [
            .. Changement("Date de fin de collaboration", CheminRepresentant + ".PersonneMorale.ConjointCollaborateur.Identification", Jour(c, "DateFinCollaboration"), Jour(d, "DateFinCollaboration"), avant, Gestion),
            // Un conjoint nouveau ne dit pas son identite.
            .. E(c, "Identification") is { } i ? IdentiteRepresentant(i, E(d, "Identification"), avant) : [],
        ]));
        return l;
    }

    /// <summary>RepresentantPersonneMoraleType : ce que la societe representante n'avait pas avant (adresse, identite, representants permanents) n'est pas dit.</summary>
    private static List<Ecart> RepresentantMoral(XElement a, XElement? b, string libelle)
    {
        const string chemin = CheminRepresentant + ".PersonneMorale";
        var l = new List<Ecart>();
        if (E(a, "Adresse") is { } adresse) l.AddRange(Changement("l'adresse de l'établissement", chemin + ".Adresse", Adresse(adresse), Adresse(E(b, "Adresse")), libelle, Gestion));
        if (E(a, "Identification") is { } identite) l.AddRange(IdentiteMorale(identite, E(b, "Identification") ?? new XElement("Identification"), chemin, Gestion));
        var (avant, apres) = (Tous(a, "RepresentantPermanent"), Tous(b, "RepresentantPermanent"));
        if (avant.Count == 0) return l;
        static XElement? Pm(XElement? r) => E(r, "RepresentantPermanentPM");
        static XElement? Pp(XElement? r) => E(r, "RepresentantPermanentPP/Identification");
        static bool Meme(XElement x, XElement y) => (E(Pm(x), "Identification") is not null && E(Pm(y), "Identification") is not null && T(Pm(x), "Identification/Denomination") == T(Pm(y), "Identification/Denomination"))
            || (E(Pp(x), "Nom") is not null && E(Pp(y), "Nom") is not null && T(Pp(x), "Nom/NomPatronymique") == T(Pp(y), "Nom/NomPatronymique") && T(Pp(x), "Prenoms") == T(Pp(y), "Prenoms"));
        IEnumerable<Ecart> Un(XElement? x, XElement? y) =>
        [
            .. Pm(x) is { } p ? RepresentantMoral(p, Pm(y), libelle) : [],
            .. Pp(x) is not null || Pp(y) is not null ? IdentiteRepresentant(Pp(x), Pp(y), libelle) : [],
        ];
        foreach (var x in avant) l.AddRange(Un(x, Prendre(apres, y => Meme(x, y))));
        foreach (var y in apres) l.AddRange(Un(null, y));
        return l;
    }

    private static List<Ecart> IdentiteRepresentant(XElement? a, XElement? b, string libelle)
    {
        const string chemin = CheminRepresentant + ".PersonnePhysique";
        IEnumerable<Ecart> Un(string champ, string nom, string ou = chemin) => Changement(champ, ou, T(a, nom), T(b, nom), libelle, Gestion);
        return
        [
            .. Changement("l'adresse du domicile", chemin + ".Identification.AdresseDomicile", Adresse(E(a, "AdresseDomicile")), Adresse(E(b, "AdresseDomicile")), libelle, Gestion), .. Un("Civilité", "Civilite"),
            .. Changement("Lieu de naissance", chemin + ".Identification.LieuNaissance", LieuNaissance(a), LieuNaissance(b), libelle, Gestion), .. Un("la nationalité", "Nationalite/Libelle"),
            .. Un("nom patronymique", "Nom/NomPatronymique", chemin + ".Identification.Nom"), .. Un("nom d'usage", "Nom/NomUsage"), .. Un("prénoms", "Prenoms"), .. Un("pseudonyme", "Pseudonyme"), .. Un("sexe", "Sexe"),
            .. Changement("la date de naissance", chemin, Naissance(a, false), Naissance(b, false), libelle, Gestion),
        ];
    }

    // ------------------------------------------------------------------------------------------------------------- LES ETABLISSEMENTS

    private static readonly string[] Natures = ["EtablissementDansRessort", "InscriptionHorsRessortFrance", "InscriptionHorsRessortUE", "SiegeOuEtablissementPrincipalPPHorsRessort"];

    private static XElement? Nature(XElement? etablissement) => etablissement?.Elements().FirstOrDefault(x => Natures.Contains(x.Name.LocalName));

    private static string LibelleEtablissement(XElement? e) => Nature(e) is { } n && n.Name.LocalName != Natures[1] ? Lignes(E(n, "Adresse")).Trim() : "";

    /// <summary>getSection1 et getSection2 : la section d'un etablissement ; le siege d'une societe n'a pas de libelle.</summary>
    private (string Section, bool Siege) SectionEtablissement(XElement e)
    {
        var n = Nature(e);
        return (n?.Name.LocalName, T(n, "Type")) switch
        {
            ("EtablissementDansRessort", "SIE") => (SectionSiege, true),
            ("EtablissementDansRessort", "PRI" or "SEP") or ("SiegeOuEtablissementPrincipalPPHorsRessort", _) => (SectionPrincipal, false),
            ("EtablissementDansRessort", "SEC") when !EstSecondaire(e) => (SectionAutres, false),
            ("InscriptionHorsRessortFrance" or "InscriptionHorsRessortUE", _) => (SectionHorsRessort, false),
            _ => (SectionSecondaire, false),
        };
    }

    private static string Numero(XElement? e) => e is null ? "0" : Rang(e).ToString(CultureInfo.InvariantCulture);

    private bool EstSecondaire(XElement? e) => secondaire.Length == 0 || secondaire == Numero(e);

    private IEnumerable<Ecart> Etablissement(XElement? a, XElement? b)
    {
        var (x, y) = (Nature(a), Nature(b));
        if (x is null && y is null) return [];
        if (x is null || y is null)
        {
            var seul = (x is null ? b : a)!;
            var (sectionSeul, siege) = SectionEtablissement(seul);
            var valeur = DescriptionEtablissement(Nature(seul)!);
            if (siege) valeur = valeur.Replace("Adresse", "Adresse du siège", StringComparison.Ordinal);
            var dit = siege ? "" : LibelleEtablissement(seul);
            return x is null ? Changement("", "l'établissement", Extrait, "", valeur, dit, sectionSeul) : Changement("l'établissement", "", Extrait, valeur, "", dit, sectionSeul);
        }
        var section = SectionEtablissement(b!).Section;
        var libelle = LibelleEtablissement(a);
        var l = Selon(x, x.Name == y.Name ? y : null, a, b, libelle, section);
        if (x.Name != y.Name) l.AddRange(Selon(null, y, a, b, libelle, section));
        return l;
    }

    private List<Ecart> Selon(XElement? x, XElement? y, XElement? a, XElement? b, string libelle, string section)
        => Array.IndexOf(Natures, (x ?? y)!.Name.LocalName) switch { 0 => DansRessort(x, y, a, b, libelle, section), 1 => HorsRessortFrance(x, y, libelle, section), 2 => HorsRessortUe(x, y, libelle, section), _ => SiegeHorsRessort(x, y, libelle, section) };

    private static string DescriptionEtablissement(XElement n)
    {
        string? L(string chemin) => T(n, chemin);
        var adresse = E(n, "Adresse") is { } a ? "(b) Adresse : (/b) " + Lignes(a) : "";
        switch (Array.IndexOf(Natures, n.Name.LocalName))
        {
            case 0:
                var s = adresse + (Jour(n, "DateDebut") is { Length: > 0 } d ? "(b) Début d'activité : (/b) " + d + " " : "") + (L("ActiviteFonds/Enseigne") is { } e ? "(b) Enseigne : (/b) " + e + " " : "")
                    + (L("ActiviteFonds/OrigineFondsActivite/Type/Libelle") is { } o ? "(b) Origine : (/b) " + o + " " : "") + (L("ActiviteFonds/ModeExploitation/Type/Libelle") is { } m ? "(b) Mode d'exploitation : (/b) " + m : "");
                return Net(s);
            case 1: return E(n, "GreffeInscription") is null ? "" : "(b) Greffe : (/b)" + L("GreffeInscription/Libelle");
            case 2: return E(n, "Immatriculation") is null ? "" : "(b)Immatriculation :(/b)" + L("Immatriculation/LieuRegistre");
            default:
                return adresse + (L("SiegeEtranger/Activite") is { Length: > 0 } act ? "(b) Activité : (/b)" + act : "")
                    + (E(n, "SiegeEtranger/Immatriculation") is { } i ? "(b) Immatriculation : (/b)" + T(i, "LieuRegistre") + " " + T(i, "NumeroRegistre") : "")
                    + (E(n, "SiegeFrance/Greffe") is null ? "" : "(b) Greffe : (/b)" + L("SiegeFrance/Greffe/Libelle"));
        }
    }

    /// <summary>Les commentaires entre accolades et les blancs multiples retires.</summary>
    private static string Net(string s) => Blancs().Replace(Accolades().Replace(s, ""), " ");

    [GeneratedRegex("{[^}]*}")]
    private static partial Regex Accolades();

    private List<Ecart> DansRessort(XElement? x, XElement? y, XElement? a, XElement? b, string libelle, string section)
    {
        var l = new List<Ecart>();
        var apres = Tous(y, "ActiviteFonds");
        foreach (var f in Tous(x, "ActiviteFonds"))
        {
            var pareille = MemeActivite(f, apres);
            l.AddRange(Activite(f, pareille, libelle, section));
            if (pareille is not null) apres.Remove(pareille);
        }
        foreach (var f in apres) l.AddRange(Activite(null, f, libelle, section));
        l.AddRange(Changement("l'adresse de l'établissement", EtabRessort + ".Adresse", Adresse(E(x, "Adresse")), Adresse(E(y, "Adresse")), libelle, section));
        l.AddRange(Changement("la date de début d'activité", EtabRessort, Jour(x, "DateDebut"), Jour(y, "DateDebut"), libelle, section));
        l.AddRange(Domiciliataire(E(x, "Domiciliataire"), E(y, "Domiciliataire"), libelle, section));
        if (T(x, "Type") == "SIE" || T(y, "Type") == "SIE") l = [.. l.Select(e => e with { Libelle = "" })];
        else if ((T(x, "Type") == "SEC" || T(y, "Type") == "SEC") && EstSecondaire(a)) secondaire = Numero(b);
        return l;
    }

    /// <summary>GetActivite : la meme enseigne (ou aucune, des deux cotes) ; a defaut, si une societe l'exploite, le meme exploitant puis la meme activite.</summary>
    private static XElement? MemeActivite(XElement f, List<XElement> liste)
    {
        if (liste.Find(g => T(g, "Enseigne") == T(f, "Enseigne")) is { } enseigne) return enseigne;
        static XElement? Exploitant(XElement g) => E(g, "ModeExploitation/Intervenant/PersonneMorale");
        if (Exploitant(f) is not { } societe) return null;
        return liste.Find(g => Exploitant(g) is { } s && T(s, "Identification/Denomination") == T(societe, "Identification/Denomination")) ?? liste.Find(g => T(g, "Activite") == T(f, "Activite"));
    }

    private static List<Ecart> Activite(XElement? a, XElement? b, string libelle, string section)
    {
        if (a is null || b is null) return [.. Changement(a is null ? "" : "l'activité", b is null ? "" : "l'activité", Fonds, a is null ? "" : DescriptionActivite(a), b is null ? "" : DescriptionActivite(b), libelle, section)];
        List<Ecart> l = [.. Changement("l'activité", Fonds, T(a, "Activite"), T(b, "Activite"), libelle, section), .. Changement("l'activité ambulante", Fonds, B(a, "ActiviteAmbulante"), B(b, "ActiviteAmbulante"), libelle, section)];
        // « Mode d'exploitation » : le nom que RIG v2 donne aussi au domicile elu et a l'origine du fonds.
        if (E(a, "ElectionDomicileOppositions") is { } election) l.AddRange(Changement("Mode d'exploitation", Fonds + ".ElectionDomicileOppositions", T(election, "Nom"), T(b, "ElectionDomicileOppositions/Nom"), libelle, section));
        l.AddRange(Changement("l'enseigne", Fonds, T(a, "Enseigne"), T(b, "Enseigne"), libelle, section));
        if (E(a, "ModeExploitation") is { } mode) l.AddRange(Exploitation(mode, E(b, "ModeExploitation"), "ModeExploitation", libelle, section));
        l.AddRange(Changement("Nom commercial", Fonds, T(a, "NomCommercial"), T(b, "NomCommercial"), libelle, section));
        l.AddRange(Changement("Non sédentaire", Fonds, B(a, "NonSedentaire"), B(b, "NonSedentaire"), libelle, section));
        if (E(a, "OrigineFondsActivite") is { } origine) l.AddRange(Exploitation(origine, E(b, "OrigineFondsActivite"), "OrigineFondsActivite", libelle, section));
        return l;
    }

    private static string DescriptionActivite(XElement f)
    {
        var (o, p) = (E(f, "OrigineFondsActivite"), E(f, "OrigineFondsActivite/ParutionJournal"));
        return Net((T(f, "Activite") is { Length: > 0 } a ? "(b) Activité : (/b) " + a : "") + (T(f, "Enseigne") is { Length: > 0 } e ? "(b) Enseigne : (/b) " + e + " " : "")
            + (T(f, "ModeExploitation/Type/Libelle") is { } m ? "(b) Mode d'exploitation : (/b) " + m : "") + (T(o, "Type/Libelle") is { } t ? "(b) Origine : (/b) " + t + " " : "")
            + (p is null ? "" : "(b) Parution : (/b)" + (T(p, "Journal") is { Length: > 0 } j ? "dans " + j + " " : "") + (Jour(p, "Date") is { Length: > 0 } d ? "le " + d + " " : "") + T(o, "ComplementInformation")));
    }

    /// <summary>ModeExploitationEtablissementType et OrigineFondsActiviteEtablissementType : le complement, les intervenants, la location-gerance, la parution (l'origine seule), le type.</summary>
    private static List<Ecart> Exploitation(XElement a, XElement? b, string quoi, string libelle, string section)
    {
        const string champ = "Mode d'exploitation";
        List<Ecart> l = [.. Changement(champ, $"{Fonds}.{quoi}", T(a, "ComplementInformation"), T(b, "ComplementInformation"), libelle, section)];
        var apres = Tous(b, "Intervenant");
        IEnumerable<Ecart> Intervenant(XElement? x, XElement? y) => Changement("l'intervenant", Fonds + ".OrigineFondsActivite.Intervenant", DescriptionIntervenant(x), DescriptionIntervenant(y), libelle, section);
        foreach (var i in Tous(a, "Intervenant"))
        {
            var pareil = MemeIntervenant(i, apres, parAdresse: quoi == "ModeExploitation");
            l.AddRange(Intervenant(i, pareil));
            if (pareil is not null) apres.Remove(pareil);
        }
        foreach (var i in apres) l.AddRange(Intervenant(null, i));
        var (x, y) = (E(a, "LocationGeranceMandat"), E(b, "LocationGeranceMandat"));
        // Une location-gerance nouvelle : RIG v2 calcule l'ecart du mode d'exploitation sans l'ecrire.
        if (x is not null || (y is not null && quoi != "ModeExploitation"))
        {
            const string chemin = Fonds + ".OrigineFondsActivite.Intervenant.LocationGeranceMandat";
            static string Date(XElement? g, string nom) => g is null ? "" : Court(D(g, nom));
            l.AddRange(Changement("Commentaire", chemin, T(x, "Commentaire"), T(y, "Commentaire"), libelle, section));
            l.AddRange(Changement("Date de début", chemin, Date(x, "DateDebut"), Date(y, "DateDebut"), libelle, section));
            l.AddRange(Changement("Date de fin", chemin, Date(x, "DateFin"), Date(y, "DateFin"), libelle, section));
            l.AddRange(Changement("", chemin, T(x, "RenouvellementTaciteReconduction"), T(y, "RenouvellementTaciteReconduction"), libelle, section));
        }
        if (quoi != "ModeExploitation") l.AddRange(Parution(E(a, "ParutionJournal"), E(b, "ParutionJournal"), Fonds + ".OrigineFondsActivite.ParutionJournal", libelle, section));
        l.AddRange(Changement(champ, Fonds + ".ModeExploitation.Type", T(a, "Type/Libelle"), T(b, "Type/Libelle"), libelle, section));
        return l;
    }

    /// <summary>getIntervenant : pour un mode d'exploitation, la meme adresse, a defaut la meme denomination (la derniere) ; pour une origine, la meme denomination. Une personne : le meme nom (le dernier).</summary>
    private static XElement? MemeIntervenant(XElement i, List<XElement> liste, bool parAdresse)
    {
        if (E(i, "PersonneMorale") is { } pm)
        {
            static string Ou(XElement p) => string.Join('\0', new[] { "Ligne1", "Ligne2", "Ligne3", "CodePostal", "BureauDistributeur" }.Select(l => T(p, "Adresse/" + l) ?? "\u0001"));
            var societes = liste.Where(t => E(t, "PersonneMorale") is not null).ToList();
            bool MemeNom(XElement t) => T(t, "PersonneMorale/Identification/Denomination") == T(pm, "Identification/Denomination");
            return parAdresse ? (E(pm, "Adresse") is null ? null : societes.Find(t => Ou(E(t, "PersonneMorale")!) == Ou(pm))) ?? societes.FindLast(MemeNom) : societes.Find(MemeNom);
        }
        return E(i, "PersonnePhysique/Identification/Nom") is null ? null
            : liste.FindLast(t => E(t, "PersonnePhysique/Identification/Nom") is not null && T(t, "PersonnePhysique/Identification/Nom/NomPatronymique") == T(i, "PersonnePhysique/Identification/Nom/NomPatronymique"));
    }

    private static string DescriptionIntervenant(XElement? i)
    {
        static string Ou(XElement? a) => a is null ? "" : "(b) Adresse : (/b) " + Lignes(a)[..^1] + (E(a, "Pays") is { } p ? " " + T(p, "Libelle") : "");
        var s = T(i, "Type/Libelle") is { } t ? t + " " : "";
        if (E(i, "PersonneMorale") is { } pm)
            s += (T(pm, "Identification/Denomination") is { } d ? d + " " : "") + (T(pm, "Identification/FormeJuridique/Libelle") is { } f ? f + " " : "") + Ou(E(pm, "Adresse"))
                + (E(pm, "ImmatriculationFrance") is { } imm ? "(b) Numéro d'immatriculation : (/b)" + T(imm, "Siren") + (E(imm, "Greffe") is { } g ? " " + T(g, "Libelle") : "") : "");
        if (E(i, "PersonnePhysique/Identification") is { } pp) s += (T(pp, "Nom/NomPatronymique") is { } n ? n + " " : "") + Ou(E(pp, "AdresseDomicile"));
        return s;
    }

    private static List<Ecart> Domiciliataire(XElement? a, XElement? b, string libelle, string section)
    {
        const string chemin = Extrait + ".Etablissement.SiegeOuEtablissementPrincipalPPHorsRessort.Domiciliataire";
        IEnumerable<Ecart> Un(string champ, string nom) => Changement(champ, chemin, T(a, nom), T(b, nom), libelle, section);
        return [.. Un("Complément", "Complement"), .. Un("la dénomination", "Denomination"), .. Un("Greffe", "GreffeImmatriculation/Libelle"),
            .. Changement("Provisoire au domicile du représentant légal", chemin, B(a, "ProvisoireAuDomicileDuRepresentantLegal"), B(b, "ProvisoireAuDomicileDuRepresentantLegal"), libelle, section), .. Un("Siren", "Siren")];
    }

    /// <summary>Sans greffe d'un cote, RIG v2 y laisse la valeur de la case d'avant (« False ») : elle se lit alors comme une case.</summary>
    private static List<Ecart> HorsRessortFrance(XElement? a, XElement? b, string libelle, string section)
    {
        const string chemin = Extrait + ".Etablissement.InscriptionHorsRessortFrance";
        var (v1, v2) = (B(a, "EtablissementPrincipal"), B(b, "EtablissementPrincipal"));
        return [.. Changement("Etablissement principal", chemin, v1, v2, libelle, section),
            .. Changement("Greffe", chemin, E(a, "GreffeInscription") is null ? v1 : T(a, "GreffeInscription/Libelle"), E(b, "GreffeInscription") is null ? v2 : T(b, "GreffeInscription/Libelle"), libelle, section),
            .. Changement("Supprimé", chemin, B(a, "Supprime"), B(b, "Supprime"), libelle, section)];
    }

    private static List<Ecart> HorsRessortUe(XElement? a, XElement? b, string libelle, string section)
    {
        const string chemin = Extrait + ".Etablissement.InscriptionHorsRessortUE", registre = Fonds + ".OrigineFondsActivite.Intervenant.PersonneMorale.ImmatriculationEtranger";
        IEnumerable<Ecart> Un(string champ, string nom) => Changement(champ, registre, T(a, "Immatriculation/" + nom), T(b, "Immatriculation/" + nom), libelle, section);
        return [.. Changement("Activité", chemin, T(a, "Activite"), T(b, "Activite"), libelle, section), .. Changement("l'adresse de l'établissement", EtabRessort + ".Adresse", Adresse(E(a, "Adresse")), Adresse(E(b, "Adresse")), libelle, section),
            .. Un("Lieu de registre", "LieuRegistre"), .. Un("Numéro de registre", "NumeroRegistre"), .. Un("Registre d'immatriculation", "RegistreImmatriculation"), .. Changement("Supprimé", chemin, B(a, "Supprime"), B(b, "Supprime"), libelle, section)];
    }

    /// <summary>SiegeOuEtablissementPrincipalPPHorsRessortType. Pour un siege etranger, RIG v2 compare l'activite d'apres au greffe d'avant (la variable n'est pas remise a vide) : un siege etranger inchange y a
    /// donc une ligne « Greffe » portant son activite. L'immatriculation etrangere est comparee sans etre ecrite.</summary>
    private static List<Ecart> SiegeHorsRessort(XElement? a, XElement? b, string libelle, string section)
    {
        const string chemin = Extrait + ".Etablissement.SiegeOuEtablissementPrincipalPPHorsRessort";
        List<Ecart> l = [.. Changement("l'adresse de l'établissement", chemin + ".Adresse", Adresse(E(a, "Adresse")), Adresse(E(b, "Adresse")), libelle, section)];
        if (E(a, "Domiciliataire") is not null || E(b, "Domiciliataire") is not null) l.AddRange(Domiciliataire(E(a, "Domiciliataire"), E(b, "Domiciliataire"), libelle, section));
        var (ea, eb) = (E(a, "SiegeEtranger"), E(b, "SiegeEtranger"));
        string? reste = "";
        if (E(ea, "Immatriculation") is not null) l.AddRange(Changement("Activité", chemin, T(ea, "Activite"), reste = T(eb, "Activite"), libelle, section));
        else if (E(eb, "Immatriculation") is not null) l.AddRange(Changement("Activité", chemin, "", T(eb, "Activite"), libelle, section));
        l.AddRange(Changement("Greffe", chemin, T(a, "SiegeFrance/Greffe/Libelle"), E(b, "SiegeFrance/Greffe") is null ? reste : T(b, "SiegeFrance/Greffe/Libelle"), libelle, section));
        return l;
    }
}
