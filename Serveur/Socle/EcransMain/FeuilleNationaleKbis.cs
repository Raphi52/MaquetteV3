using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RigV3.Contrats.EcransMain;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// Les rubriques imprimées d'un extrait Kbis : la FEUILLE NATIONALE que RIG v2 applique à son KBIS_XML, réécrite règle par règle --
/// wwwroot/kbis/KbisFromXMLHarmoniseXMLPreformat - xsd 0.35 - xsl 1.24.xsl (le modèle « match Dossier » et ceux qu'il appelle). .NET ne sait
/// pas la jouer telle quelle : elle est en XSLT 2.0. Chaque méthode porte le nom du modèle qu'elle remplace ; les titres et les mots sont ceux
/// de ses clés « section-* », « info-* » et « libelle-* ».
///
/// PREUVE : tests/EcransMainBaseCheck/ExtraitKbisV2.cs la joue sur tous les extraits gardés par RIG v2 et compare, ligne à ligne, avec ce que la
/// vraie feuille en tire.
///
/// Le code NAF et le SIRET (modèle « siretNAF ») n'y sont pas : RIG v2 met « Diffusabilite » à faux avant d'imprimer (Outils\DLL\RigKBIS\KbisXml.cs:192
/// et 217), et la feuille les tait. Le code NAF se lit dans « Informations du dossier ».
///
/// Laissé de côté (nommé) : les numéros de Nouvelle-Calédonie (greffe 9812) et de Tahiti, les sanctions d'un élément « SanctionPersonnelle » et
/// les intervenants d'une observation, que RIG v2 n'écrit pas dans son XML.
/// </summary>
public sealed partial class FeuilleNationaleKbis
{
    private readonly XElement dossier, personne;
    private readonly string statut, registre, inscription;
    private readonly bool bcd, pm, pp, secondaire;
    private readonly DateTime? radiation;
    private readonly DateTime aujourdhui;
    private readonly List<XElement> observations, ouverts;
    private readonly List<RubriqueKbisLue> rubriques = [];
    private List<LigneKbisLue> lignes = [];

    private FeuilleNationaleKbis(XElement xml, DateTime jour)
    {
        (dossier, aujourdhui) = (xml, jour);
        var lettre = T(xml, "Identifiant/NumeroGestion/Statut");
        personne = Un(xml, lettre switch { "AC" => "Extrait/Personne/PersonneRSAC", "I" => "Extrait/Personne/PersonneRSEIRL", _ => "Extrait/Personne/PersonneRCS" }) ?? new XElement("Vide");
        var societe = Un(personne, "PersonneMorale") is not null;
        statut = lettre switch { "B" or "C" or "D" => "BCD", "AC" => societe ? "M" : "P", _ => lettre };
        registre = lettre switch { "AC" => "RSAC", "I" => "RSEIRL", _ => "RCS" };
        (bcd, pm, pp) = (statut == "BCD", statut is "BCD" or "M", statut is "A" or "P" or "I");
        inscription = T(personne, "ImmatriculationRCS/TypeInscription");
        secondaire = inscription == "S";
        radiation = D(xml, "Extrait/Personne/Radiation/DateRadiation");
        // selectObservationVisible : révélables et non supprimées, dans leur ordre.
        observations = [.. Tous(xml, "Extrait/Observation").Where(o => T(o, "RevelableExtraits") == "true" && Un(o, "DateSuppression") is null).OrderBy(o => N(o, "OrdreAffichage"))];
        ouverts = [.. Tous(xml, "Extrait/Etablissement/EtablissementDansRessort").Where(e => T(e, "Ferme") == "false" && T(e, "Type") != "SIE").OrderBy(e => N(e, "OrdreAffichage"))];
    }

    /// <summary>Les rubriques de la composition <paramref name="xml"/> (ComposeurExtraitKbis, ou un KBIS_XML de RIG v2).</summary>
    /// <param name="jour">Le jour de l'extrait : la clôture du premier exercice ne s'imprime que trois ans.</param>
    public static RubriqueKbisLue[] Rubriques(XElement xml, DateTime jour)
    {
        var f = new FeuilleNationaleKbis(xml, jour);
        f.Identification();
        f.GestionDirectionAdmin();
        f.ConjointCollaborateur();
        f.FusionScission("FS_RESULT", "SOCIETE RESULTANT D'UNE FUSION OU D'UNE SCISSION");
        f.FusionScission("FS_AUGM", "FUSION(S) OU SCISSION(S) AYANT ENTRAINE UNE AUGMENTATION DE CAPITAL");
        f.ActiviteRsac();
        f.EtablissementRcs();
        f.MesureProtection();
        f.Mentions("JUDICIAIRE");
        f.Section("MENTIONS DES DECISIONS INTERVENUES DANS DES PROCEDURES DE SAUVEGARDE, DE REDRESSEMENT JUDICIAIRE, DE LIQUIDATION JUDICIAIRE, DE REGLEMENT JUDICIAIRE OU DE LIQUIDATION DES BIENS");
        f.Mentions("DISSOLUTION");
        f.Section("DISSOLUTION OU DECISION PRONONCANT LA NULLITE");
        f.MentionRadiation();
        f.AutresMentions();
        return [.. f.rubriques];
    }

    // ================= Lire la composition =================

    private static IEnumerable<XElement> Tous(XElement? e, string chemin)
        => e is null ? [] : chemin.Split('/').Aggregate((IEnumerable<XElement>)[e], (lus, nom) => lus.Elements(nom));
    private static XElement? Un(XElement? e, string chemin) => Tous(e, chemin).FirstOrDefault();
    private static string T(XElement? e, string chemin) => Un(e, chemin)?.Value ?? "";
    private static bool Vrai(XElement? e, string chemin) => Tous(e, chemin).Any(x => x.Value == "true");
    private static int N(XElement e, string chemin) => int.TryParse(T(e, chemin), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : int.MinValue;
    private static DateTime? D(XElement? e, string chemin)
        => DateTime.TryParseExact(T(e, chemin), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Jour(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";
    private static string Siren(string siren) => siren.Length == 9 ? $"{siren[..3]} {siren[3..6]} {siren[6..]}" : siren;
    private static readonly NumberFormatInfo Francs = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = " ", NumberGroupSizes = [3] };
    private static string Somme(string montant) => decimal.TryParse(montant, NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? m.ToString("N2", Francs) : montant;

    /// <summary>« --06-30 » → « 30 juin ».</summary>
    private static string JourEtMois(string cloture)
        => cloture.Split('-') is [_, _, var mois, var jour] && int.TryParse(mois, CultureInfo.InvariantCulture, out var m) && m is >= 1 and <= 12
            ? $"{jour} {CultureInfo.GetCultureInfo("fr-FR").DateTimeFormat.GetMonthName(m)}" : "";

    /// <summary>accord-greffe : « d'Amiens », « du Mans », « de Lyon ».</summary>
    private static string DuGreffe(string ville)
        => ville.Length > 0 && "AEIOUY".Contains(ville[0]) ? "d'" + ville : ville.StartsWith("le ", StringComparison.OrdinalIgnoreCase) ? "du " + ville[3..] : "de " + ville;

    private const string Accents = "ŠŽšžŸÀÁÂÃÄÅÇÈÉÊËÌÍÎÏÐÑÒÓÔÕÖÙÚÛÜÝàáâãäåçèéêëìíîïðñòóôõöùúûüýÿ", SansAccents = "SZszYAAAAAACEEEEIIIIDNOOOOOUUUUYaaaaaaceeeeiiiidnooooouuuuyy";

    /// <summary>upperFirstLetter : la première lettre en majuscule, sans son accent.</summary>
    private static string Majuscule(string texte)
        => texte.Length == 0 ? "" : char.ToUpperInvariant(Accents.IndexOf(texte[0]) is >= 0 and var i ? SansAccents[i] : texte[0]) + texte[1..];

    [GeneratedRegex(@"^\s*(-|:)\s*")]
    private static partial Regex Tiret();

    private static string SansTiret(string texte) => Tiret().Replace(texte, "").TrimStart();

    // ================= Écrire les lignes =================

    /// <summary>Une suite de blancs n'en vaut qu'un à l'impression ; une ligne sans texte ne s'imprime pas.</summary>
    private static string Serre(string texte) => string.Join(' ', texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private void Ajouter(string titre, string libelle, string genre, bool gras = false, bool retrait = false)
    {
        if (Serre(libelle) is { Length: > 0 } texte) lignes.Add(new LigneKbisLue(Serre(titre), texte, genre, gras, retrait));
    }

    private void Info(string titre, string libelle, bool gras = false, bool retrait = false) => Ajouter(titre, libelle, "", gras, retrait);
    private void Seul(string libelle, bool gras = false, bool retrait = false) => Ajouter("", libelle, "seul", gras, retrait);
    private void Suite(string libelle) => Ajouter("", libelle, "suite");
    private void Filet() => lignes.Add(new LigneKbisLue("", "", "filet"));

    /// <summary>Deux lignes blanches de suite n'en font qu'une, et aucune n'ouvre ni ne ferme une rubrique.</summary>
    private void Saut()
    {
        if (lignes.Count > 0 && lignes[^1].Genre != "saut") lignes.Add(new LigneKbisLue("", "", "saut"));
    }

    /// <summary>Ferme la rubrique en cours ; sans aucun texte, elle ne s'imprime pas.</summary>
    private void Section(string titre)
    {
        while (lignes.Count > 0 && lignes[^1].Genre == "saut") lignes.RemoveAt(lignes.Count - 1);
        if (lignes.Any(l => l.Libelle.Length > 0)) rubriques.Add(new RubriqueKbisLue(titre, [.. lignes]));
        lignes = [];
    }

    // ================= Les observations =================

    private IEnumerable<XElement> Visibles(string genre) => observations.Where(o => T(o, "TypeAgrege") == genre);

    /// <summary>mentions, observationsSansTitre : « - Mention n° F22/000094 du 03/01/2022 », son premier texte, puis les suivants.</summary>
    private void Mentions(string genre) => Mentions(Visibles(genre));

    private void Mentions(IEnumerable<XElement> choisies)
    {
        foreach (var o in choisies)
        {
            var titre = "- Mention" + (T(o, "Numero") is { Length: > 0 } n ? " n° " + n : "") + (D(o, "Date") is { } d ? " du " + Jour(d) : "");
            var premier = true;
            foreach (var texte in Tous(o, "Texte"))
            {
                if (premier) Info(titre, SansTiret(texte.Value)); else Suite(SansTiret(texte.Value));
                premier = false;
            }
        }
    }

    /// <summary>mentionCAPE : le premier contrat d'appui.</summary>
    private void MentionCape() => Mentions(Visibles("CAPE").Take(1));

    // ================= Les personnes et les adresses =================

    /// <summary>adresse : ses lignes, le code postal, la ville, et le pays hors de France. Plusieurs adresses s'écrivent champ par champ, comme
    /// la feuille le fait de toutes celles qu'on lui donne.</summary>
    private static string Adresse(params IEnumerable<XElement> adresses)
    {
        var lues = adresses.ToList();
        string Champ(string nom) => string.Join(' ', lues.SelectMany(a => a.Elements(nom)).Select(x => x.Value));
        var ailleurs = lues.SelectMany(a => a.Elements("Pays")).ToList() is { Count: > 0 } pays && pays.All(p => T(p, "Code") != "FR")
            ? $"({string.Join(' ', pays.Select(p => T(p, "Libelle")))})" : "";
        return Serre(string.Join(' ', Champ("Ligne1"), Champ("Ligne2"), Champ("Ligne3"), Champ("CodePostal"), Champ("BureauDistributeur"), ailleurs));
    }

    private static string Domicile(XElement p)
        => Un(p, "Identification/AdresseDomicile") is not { } domicile ? "" : !Vrai(p, "OccultationAdresseDomicile") ? Adresse(domicile)
            : "Confidentialité des informations relatives à l’adresse personnelle en application de l’article R. 123-54-1 du code de commerce";

    private void NomPrenoms(XElement? identification, string titre, bool gras = false, bool retrait = false)
        => Info(titre, $"{(Un(identification, "Nom/NomPatronymique") is { } nom ? nom.Value : T(identification, "Nom/NomUsage"))} {T(identification, "Prenoms")}", gras, retrait);

    private void NomUsage(XElement? identification, bool retrait = false)
    {
        if (Un(identification, "Nom/NomPatronymique") is not null) Info("Nom d'usage", T(identification, "Nom/NomUsage"), retrait: retrait);
    }

    /// <summary>infoNaissance : « Le 29/06/2008 à Grenoble (38) », le pays hors de France.</summary>
    private void Naissance(XElement? identification, bool retrait = false)
    {
        var (date, lieu) = (Un(identification, "DateNaissance"), Un(identification, "LieuNaissance"));
        var quand = D(date, "Date") is { } d ? "Le " + Jour(d) : $"{T(date, "Mois")} {T(date, "Annee")}".Trim() is { Length: > 0 } periode ? "En " + periode : "";
        var arrondissement = int.TryParse(T(lieu, "ArrondissementNaissance"), CultureInfo.InvariantCulture, out var n) ? n == 1 ? "1er" : $"{n}ème" : "";
        var commune = T(lieu, "CommuneNaissance");
        var departement = T(lieu, "DepartementNaissance") is { Length: > 0 } dpt ? dpt
            : commune.Length < 3 ? "" : int.TryParse(commune[..2], CultureInfo.InvariantCulture, out var debut) && debut > 95 ? commune[..3] : commune[..2];
        var pays = Un(lieu, "PaysNaissance") is { } p && T(p, "Code") != "FR" ? T(p, "Libelle") : "";
        var ou = Serre($"{T(lieu, "LieuNaissance")} {arrondissement} {(departement.Length > 0 ? $"({departement})" : "")} {(pays.Length > 0 ? $"({pays})" : "")}");
        Info(quand.Length > 0 && ou.Length > 0 ? "Date et lieu de naissance" : quand.Length > 0 ? "Date de naissance" : "Lieu de naissance",
             quand.Length > 0 && ou.Length > 0 ? $"{quand} à {ou}" : quand + ou, retrait: retrait);
    }

    private void Nationalite(XElement? identification, bool retrait = false) => Info("Nationalité", T(identification, "Nationalite/Libelle"), retrait: retrait);

    private static readonly string[] SansNaissance = ["INDIVISAIRE", "LOUEUR", "MANDANT", "MANDATAIRE", "PROPRIO_INDIVIS", "HERIT", "PRECEDENT_EXPLOIT", "PRECEDENT_PROPRIO", "PRECEDENT_PROEXP"],
        SansForme = ["PERS_APPUI", "INDIVISAIRE", "LOUEUR", "MANDANT", "MANDATAIRE", "PROPRIO_INDIVIS", "PRECEDENT_EXPLOIT", "PRECEDENT_PROPRIO", "PRECEDENT_PROEXP"];
    private static bool Precedent(string genre) => genre is "PRECEDENT_EXPLOIT" or "PRECEDENT_PROEXP";
    private static bool Indivis(string genre) => genre is "INDIVISAIRE" or "LOUEUR" or "PROPRIO_INDIVIS";

    /// <param name="genre">Le rôle d'un intervenant du fonds ; vide pour un dirigeant.</param>
    /// <param name="mode">« origine » ou « exploitation » pour un intervenant du fonds ; vide sinon.</param>
    private void PersonnePhysique(XElement p, bool retrait = false, string genre = "", string[]? fonctions = null, string mode = "")
    {
        fonctions ??= [];
        var identification = Un(p, "Identification");
        NomPrenoms(identification, "Nom, prénoms", retrait: retrait);
        NomUsage(identification, retrait);
        if (genre is not ("MANDANT" or "MANDATAIRE")) Info("Pseudonyme", T(identification, "Pseudonyme"), retrait: retrait);
        // D'un liquidateur, ni naissance ni nationalité.
        if (!SansNaissance.Contains(genre) && fonctions is not ["LIQh"])
        {
            Naissance(identification, retrait);
            Nationalite(identification, retrait);
        }
        if (!Precedent(genre))
            Info(fonctions.Contains("CACSUPh") || fonctions.Contains("CACTITh") ? "Domicile personnel ou adresse professionnelle"
                : mode == "exploitation" ? genre is "HERIT" or "PERS_APPUI" ? "Domicile personnel" : "Domicile" : fonctions.Contains("LIQh") ? "Domicile" : "Domicile personnel",
                Domicile(p), retrait: retrait);
        if (Un(p, "Immatriculation") is { } i && !Indivis(genre) && genre is not ("HERIT" or "PERS_ENGAGE_ETS" or "PERS_APRES_DECES"))
            Info(mode.Length > 0 && Precedent(genre) ? "Numéro unique d'identification" : "Immatriculation au RCS, numéro",
                Siren(T(i, "Siren")) + (Precedent(genre) ? "" : $" {T(i, "RegistreImmatriculation")} {T(i, "LieuRegistre")}"), retrait: retrait);
    }

    private void PersonneMorale(XElement p, string titreDenomination, bool retrait = false, string genre = "", string[]? fonctions = null, string mode = "")
    {
        var membre = fonctions?.Contains("MEMh") == true;
        var identification = Un(p, "Identification");
        Info(titreDenomination, T(identification, "Denomination"), retrait: retrait);
        if (membre) Info("Sigle", T(identification, "Sigle"), retrait: retrait);
        if (T(identification, "FormeJuridique/Libelle").Length > 0 && T(identification, "FormeJuridique/Code") != "ZZZh" && !SansForme.Contains(genre)) FormeJuridique(identification, retrait);
        Info(membre || (mode.Length > 0 && genre is "MANDANT" or "MANDATAIRE") ? "Adresse du siège social" : "Adresse", Adresse(Tous(p, "Adresse")), retrait: retrait);
        if (Indivis(genre)) return;
        if (Un(p, "ImmatriculationFrance") is { } i)
        {
            var (siren, code, rcs) = (T(i, "Siren"), T(i, "Greffe/Code"), T(i, "RegistreImmatriculation"));
            Info(mode.Length > 0 && Precedent(genre) ? "Numéro unique d'identification" : siren.Length == 0 ? "Immatriculation au RCS"
                    : code.Length > 0 || rcs == "RCS" ? "Immatriculation au RCS, numéro" : "Numéro et lieu d'immatriculation",
                Siren(siren) + (Precedent(genre) ? "" : $" {rcs} {(code.Length > 0 ? T(i, "Greffe/Libelle") : T(i, "LieuRegistre"))}"), retrait: retrait);
        }
        if (mode.Length == 0 && Un(p, "ImmatriculationEtranger") is { } x)
            Info("Numéro et lieu d'immatriculation", T(x, "NumeroRegistre") + (Precedent(genre) ? "" : $" {T(x, "RegistreImmatriculation")} {T(x, "LieuRegistre")}"), retrait: retrait);
    }

    private void FormeJuridique(XElement? identification, bool retrait = false)
        => Info(T(identification, "FormeJuridique/Code") == "EPICh" ? "Forme de l'entreprise" : "Forme juridique",
                T(identification, "FormeJuridique/Libelle") + (Vrai(identification, "AssocieUnique") ? " (Société à associé unique)" : ""), retrait: retrait);

    // ================= IDENTIFICATION =================

    private string Sigle => registre switch { "RSAC" => "R.S.A.C.", "RSEIRL" => "R.S.E.I.R.L.", _ => "R.C.S." };
    private XElement? SiegeAilleurs => Un(dossier, "Extrait/Etablissement/SiegeOuEtablissementPrincipalPPHorsRessort");

    private void Identification()
    {
        if (Un(personne, "PersonneMorale") is { } societe)
        {
            Immatriculation();
            IdentificationMorale(societe);
            Section("IDENTIFICATION DE LA PERSONNE MORALE");
        }
        else if (Un(personne, "PersonnePhysique") is { } physique)
        {
            Immatriculation();
            IdentificationPhysique(physique);
            Section("IDENTIFICATION DE LA PERSONNE PHYSIQUE");
        }
    }

    /// <summary>informationPersonneMorale et informationPersonnePhysique, puis les dates : immatriculation, transfert, radiation.</summary>
    private void Immatriculation()
    {
        var siren = T(dossier, "Extrait/Personne/DonneesInsee/Siren");
        var ville = secondaire ? T(SiegeAilleurs, "SiegeFrance/Greffe/Libelle") : T(dossier, "Extrait/Personne/Identifiant/Greffe/Libelle");
        Info($"Immatriculation au {registre}, numéro", siren.Length > 0 ? $"{Siren(siren)} {Sigle} {ville}"
            : radiation is null && N(dossier, "Identifiant/NumeroGestion/Millesime") > 2010 ? "En cours d'attribution" : "");
        if (!secondaire)
        {
            var immatriculation = Un(personne, "Immatriculation" + registre);
            Info("Date d'immatriculation", Jour(D(immatriculation, "DateImmatriculation")));
            if (T(personne, "Transfert/TransfertArrivee/AncienGreffe/Libelle") is { Length: > 0 } ancien && (pm || statut == "A"))
                Info("Transfert du", $"{Sigle} {DuGreffe(ancien)}{(D(personne, "Transfert/TransfertArrivee/DateTransfert") is { } le ? " en date du " + Jour(le) : "")}");
            if (bcd && radiation is null && D(immatriculation, "DatePremiereImmatriculation") is { } origine && origine < D(immatriculation, "DateImmatriculation"))
                Info("Date d'immatriculation d'origine", Jour(origine));
            Info("Immatriculation radiée le", Jour(radiation));
        }
        Saut();
    }

    private void IdentificationMorale(XElement societe)
    {
        var identification = Un(societe, "Identification");
        Info("Dénomination ou raison sociale", T(identification, "Denomination"), gras: true);
        Info("Sigle", T(identification, "Sigle"));
        var site = "Nom de domaine du ou des sites Internet";
        foreach (var domaine in Tous(identification, "SiteInternet")) { Info(site, domaine.Value); site = ""; }
        if (T(identification, "FormeJuridique/Code") != "ZZZh") FormeJuridique(identification);
        Mentions("FORME_EPIC");
        if (Vrai(societe, "Indicateurs/EconomieSocialeSolidaire")) Suite("Entreprise de l'économie sociale et solidaire");
        if (Vrai(societe, "Indicateurs/SocieteAMission")) Suite("Société à mission");
        var (capital, variable) = (Un(societe, "Capital"), T(societe, "Capital/Type") == "V");
        void Montant(string titre, string champ) { if (T(capital, champ) is { Length: > 0 } m) Info(titre, $"{Somme(m)} {T(capital, "Devise/Libelle")}"); }
        Montant("Capital social", variable ? "MontantActuel" : "Montant");
        if (variable) Montant("Capital variable (minimum)", "Montant");
        Mentions("CAPITAL");
        Saut();
        Mentions("LEGISLATION");
        var ailleurs = SiegeAilleurs;
        Info("Pays, lieu et numéro d'immatriculation", $"{T(ailleurs, "SiegeEtranger/Immatriculation/NumeroRegistre")} {T(ailleurs, "SiegeEtranger/Immatriculation/LieuRegistre")}");
        Saut();
        if (bcd) Siege(societe, ailleurs);
        else Info("Adresse du siège", Adresse(Tous(dossier, "Extrait/Etablissement/EtablissementDansRessort").Where(e => T(e, "Ferme") == "false" && T(e, "Type") == "SIE").SelectMany(e => Tous(e, "Adresse"))));
    }

    /// <summary>Ce que la feuille n'imprime que d'une société du registre du commerce : son siège, son activité, sa durée, ses clôtures.</summary>
    private void Siege(XElement societe, XElement? ailleurs)
    {
        // L'identifiant européen : celui du dossier ; à défaut, le greffe du siège et le SIREN.
        void Euid(XElement? greffe)
        {
            var (code, siren) = (T(greffe, "Code"), T(dossier, "Extrait/Personne/DonneesInsee/Siren"));
            if (radiation is null && Un(ailleurs, "SiegeEtranger") is null)
                Info("Numéro d’identification Européen - EUID", T(societe, "EUIDSiegeFR") is { Length: > 0 } lu ? lu : siren.Length > 0 && code.Length > 0 ? $"FR{code}.{siren}" : "");
        }
        if (!secondaire) Euid(Un(dossier, "Extrait/Personne/Identifiant/Greffe"));
        var ici = Tous(dossier, "Extrait/Etablissement/EtablissementDansRessort").Where(e => T(e, "Ferme") == "false" && T(e, "Type") is "SIE" or "SEP").ToList();
        Info("Adresse du siège", ici.Count > 0 ? Adresse(Tous(ici[0], "Adresse")) : Adresse(Tous(ailleurs, "Adresse")));
        if (secondaire) Euid(Un(ailleurs, "SiegeFrance/Greffe"));
        Domiciliation(ici.Select(e => Un(e, "Domiciliataire")).FirstOrDefault(d => d is not null) ?? Un(ailleurs, "Domiciliataire"));
        Saut();
        Info("Activités principales", Majuscule(T(societe, "ActivitePrincipaleEntreprise")));
        if (T(dossier, "Identifiant/NumeroGestion/Statut") == "C")
            Info("Nature de(s) activité(s)", Vrai(societe, "ActiviteCivile") ? "Civile" : Vrai(societe, "ActiviteCommerciale") ? "Commerciale" : "");
        if (Vrai(personne, "Activite/SansActiviteDepuisImmatriculation")) Seul("Personne morale immatriculée sans exercer d'activité");
        var fin = Un(societe, "Constitution/FinSociete");
        Info("Durée de la personne morale", D(fin, "DateFinSociete") is { } echeance ? "Jusqu'au " + Jour(echeance) : Vrai(fin, "DureeIllimitee") ? "Durée illimitée" : T(fin, "Complement"));
        Info("Date de clôture de l'exercice social", JourEtMois(T(societe, "DateCloture/DateCloture")));
        if (D(societe, "DateCloture/DateClotureExceptionnelle") is { } premiere && D(personne, "ImmatriculationRCS/DateImmatriculation") is { } debut && debut.AddYears(3) > aujourdhui.Date)
            Info("Date de clôture du 1er exercice social", Jour(premiere));
        Saut();
        Mentions("ACTE_EPIC");
        MentionCape();
    }

    private void IdentificationPhysique(XElement physique)
    {
        var identification = Un(physique, "Identification");
        NomPrenoms(identification, "Nom, prénoms", gras: true);
        NomUsage(identification);
        Info("Pseudonyme", T(identification, "Pseudonyme"));
        Naissance(identification);
        Mentions("DECES");
        Nationalite(identification);
        if (Un(identification, "AdresseDomicile") is { } domicile)
        {
            var rattache = Vrai(physique, "Indicateurs/Forain") && Un(domicile, "Ligne1") is null && Un(domicile, "Ligne2") is null && Un(domicile, "Ligne3") is null;
            if (rattache && Un(domicile, "BureauDistributeur") is { } commune) Info("Commune de rattachement", commune.Value);
            else Info("Domicile personnel", Adresse(domicile));
        }
        Saut();
        Mentions("TUTELLE_CURATELLE");
        Saut();
        Mentions("SANCTION");
        if (statut is "A" or "P") MentionCape();
        if (statut == "A" && secondaire) Info("Adresse de l'établissement principal", Adresse(Tous(SiegeAilleurs, "Adresse")));
    }

    /// <summary>siegeDomiciliation.</summary>
    /// <param name="physique">L'établissement d'une personne physique.</param>
    /// <param name="avecMentions">Les mentions de domiciliation remplacent le domiciliataire.</param>
    private void Domiciliation(XElement? domiciliataire, bool physique = false, bool avecMentions = true)
    {
        if (Vrai(domiciliataire, "ProvisoireAuDomicileDuRepresentantLegal"))
        {
            if (physique) Info("Domiciliation en commun", "Au domicile du représentant légal (domiciliation provisoire)");
            else Seul("Siège installé au domicile du représentant légal");
            return;
        }
        if (avecMentions && Visibles("DOMICILIATION").Any()) { Mentions("DOMICILIATION"); return; }
        if (domiciliataire is null) return;
        var (nom, siren, ville) = (T(domiciliataire, "Denomination"), T(domiciliataire, "Siren"), T(domiciliataire, "GreffeImmatriculation/Libelle"));
        if (nom.Length + siren.Length + ville.Length > 0) Seul("Domiciliation en commun");
        Info("Nom ou dénomination du domiciliataire", nom);
        if (siren.Length > 0) Info("Immatriculation au RCS, numéro", Siren(siren) + (ville.Length > 0 ? $" {Sigle} {ville}" : ""));
    }

    // ================= GESTION, DIRECTION... =================

    private static readonly string[] Anonymes = ["SAh", "SAOSh", "SAPOh", "SAPh", "SAEMh", "SAHLMh", "SASPh", "COIFAh", "COIFAVh", "COICAFAVh", "COIHLMFAh", "COIHLMFAVh", "SPLh", "SPLAh", "SPLAFAh"];
    private static readonly string[] FormesAdministrateur = [.. Anonymes, "SACAh", "SAHLMCh", "GIEh", "GIEVh", "COIFACh"], FormesSurveillance = [.. Anonymes, "SADIRh", "SAHLMDh", "COIFADVh"];

    /// <summary>gestionDirectionAdmin : un dirigeant personne morale a un « représentant permanent » dans quelques formes de sociétés, et
    /// ailleurs une « personne ayant le pouvoir de diriger ».</summary>
    private void GestionDirectionAdmin()
    {
        var forme = T(personne, "PersonneMorale/Identification/FormeJuridique/Code");
        bool Permanent(string[] fonctions) => (fonctions.Contains("ADMh") && FormesAdministrateur.Contains(forme)) || (fonctions.Contains("MEMCONSURh") && FormesSurveillance.Contains(forme))
            || (fonctions.Contains("GERh") && forme == "GEIEh") || (fonctions.Contains("SOCGESh") && forme is "SPPICAVh" or "SPPICAVCAh" or "SPPICAVASh");
        if (!pm) return;
        if (Vrai(personne, "PersonneMorale/Indicateurs/CarenceGerance"))
            Seul("Absence de représentant légal. Voir in fine, rubrique \"observations et renseignements complémentaires\".");
        var dirigeants = Tous(dossier, "Extrait/Representant").Where(r => Vrai(r, "Actif")).OrderBy(r => N(r, "OrdreAffichage")).ToList();
        foreach (var d in dirigeants)
        {
            var qualites = Tous(d, "Fonction").Where(f => Vrai(f, "Actif")).OrderBy(f => N(f, "OrdreAffichage")).Select(f => Un(f, "Qualite")!).ToList();
            var nommees = qualites.Where(q => T(q, "Code") != "ZZZh").Select((q, i) => i == 0 ? Majuscule(T(q, "Libelle")) : T(q, "Libelle"));
            Seul(string.Join(" - ", nommees), gras: true);
            string[] codes = [.. qualites.Select(q => T(q, "Code"))];
            if (Un(d, "PersonneMorale") is { } societe)
            {
                PersonneMorale(societe, codes.Contains("MEMh") ? "Raison sociale ou dénomination" : "Dénomination", retrait: true, fonctions: codes);
                foreach (var r in Tous(societe, "RepresentantPermanent").OrderBy(r => N(r, "OrdreAffichage")))
                {
                    Seul(Permanent(codes) ? "Représentant permanent" : "Personne ayant le pouvoir de diriger, gérer ou engager à titre habituel", retrait: true);
                    if (Un(r, "RepresentantPermanentPP") is { } p) PersonnePhysique(p, retrait: true);
                    if (Un(r, "RepresentantPermanentPM") is { } m) PersonneMorale(m, "Dénomination", retrait: true);
                }
            }
            else if (Un(d, "PersonnePhysique") is { } physique)
            {
                PersonnePhysique(physique, retrait: true, fonctions: codes);
                Seul(T(physique, "CapaciteEngagerSociete") switch
                {
                    "NON" => "Le représentant ne peut pas engager la société vis à vis de tiers",
                    "SEUL" => "Ayant pouvoir d'engager seul la société",
                    "CONJOINTEMENT" => "Ayant pouvoir d'engager conjointement la société",
                    _ => "",
                }, retrait: true);
            }
            Suite(T(d, "Complement"));
            if (d != dirigeants[^1]) Filet();
        }
        if (dirigeants.Count > 0 && bcd && !secondaire && (Visibles("SANCTION").Any() || Visibles("TUTELLE_CURATELLE").Any()))
        {
            Filet();
            Mentions("SANCTION");
            Saut();
            Mentions("TUTELLE_CURATELLE");
        }
        Section(bcd ? "GESTION, DIRECTION, ADMINISTRATION, CONTROLE, ASSOCIES OU MEMBRES" : "ADMINISTRATION");
    }

    private void ConjointCollaborateur()
    {
        var conjoints = dossier.Descendants("ConjointCollaborateur").Where(c => c.Parent?.Name.LocalName is "PersonneMorale" or "PersonnePhysique"
            && (!c.Ancestors("Representant").Any() || c.Parent.Parent is { Name.LocalName: "Representant" } r && Vrai(r, "Actif"))).ToList();
        // Le domicile du conjoint ne se redit pas quand c'est celui de la personne.
        var domiciles = Adresse(dossier.Descendants("Identification").Where(i => i.Parent?.Name.LocalName is "PersonneMorale" or "PersonnePhysique").Descendants("AdresseDomicile"));
        foreach (var identification in conjoints.Where(c => Un(c, "DateFinCollaboration") is null).Select(c => Un(c, "Identification")))
        {
            NomPrenoms(identification, "Nom, prénoms");
            NomUsage(identification);
            Info("Pseudonyme", T(identification, "Pseudonyme"));
            Naissance(identification);
            Nationalite(identification);
            if (Adresse(Tous(identification, "AdresseDomicile")) is var domicile && domicile != domiciles) Info("Domicile", domicile);
        }
        Section($"IDENTIFICATION DU CONJOINT, DE LA PERSONNE LIEE PAR UN PACTE CIVIL DE SOLIDARITE OU VIVANT EN CONCUBINAGE AVEC {(pm ? "LE GERANT ASSOCIE UNIQUE OU GERANT ASSOCIE MAJORITAIRE" : "LE CHEF D'ENTREPRISE")}, QUI EXERCE UNE ACTIVITE PROFESSIONNELLE REGULIERE DANS L'ENTREPRISE");
    }

    private void FusionScission(string genre, string titre)
    {
        if (bcd) Mentions(genre);
        Section(titre);
    }

    // ================= ACTIVITE ET ETABLISSEMENTS =================

    private int Branches => ouverts.Sum(e => Tous(e, "ActiviteFonds").Count(a => T(a, "Ferme") == "false"));

    /// <summary>L'activité d'un agent commercial, que la feuille lit dans la personne : il n'a pas d'établissement au registre.</summary>
    private void ActiviteRsac()
    {
        if (registre != "RSAC") return;
        Info("Adresse professionnelle", Adresse(Tous(personne, "AdresseProfessionnelle")));
        Mentions("CESS_PARTIELLE");
        CessationActivite();
        Activite(new XElement("ActiviteFonds", new XElement("NomCommercial", T(personne, "NomCommercial")), new XElement("Enseigne", T(personne, "Enseigne")),
            new XElement("Activite", T(personne, "ActivitesPrincipalesExercees")), new XElement("DateDebut", T(personne, "Activite/DateDebutActivite"))), premiere: true);
        Section("RENSEIGNEMENTS RELATIFS A L'ACTIVITE");
    }

    private void CessationActivite()
    {
        if (!Visibles("CESS_TOTALE").Any()) Info("Sans activité à compter du", Jour(D(personne, "Activite/DateCessationActivite")));
        Mentions("CESS_TOTALE");
    }

    private string TitreEtablissement(XElement etablissement)
        => "RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET " + (T(etablissement, "Type") switch
        {
            "PRI" when bcd && Un(SiegeAilleurs, "SiegeEtranger") is not null => "AU PREMIER ETABLISSEMENT IMMATRICULE EN FRANCE",
            "PRI" => "A L'ETABLISSEMENT PRINCIPAL",
            "SEP" when bcd => "A L'ETABLISSEMENT PRINCIPAL",
            _ => "A L'ETABLISSEMENT SECONDAIRE",
        });

    /// <summary>etablissementRCS : le premier établissement ouvert, puis les autres ; sans aucun, la cessation d'activité ; puis le hors ressort.</summary>
    private void EtablissementRcs()
    {
        if (registre != "RCS") return;
        if (ouverts.Count == 0 && (D(personne, "Activite/DateCessationActivite") is not null || Visibles("CESS_TOTALE").Any()))
        {
            var ferme = statut == "A" ? Tous(dossier, "Extrait/Etablissement/EtablissementDansRessort").Where(e => T(e, "Ferme") == "true" && T(e, "Type") != "SIE").MinBy(e => N(e, "OrdreAffichage")) : null;
            Info("Adresse de l'établissement", Adresse(Tous(ferme, "Adresse")));
            CessationActivite();
            Section(ferme is null ? "RENSEIGNEMENTS RELATIFS A L'ACTIVITE ET A L'ETABLISSEMENT PRINCIPAL" : TitreEtablissement(ferme));
        }
        if (ouverts.Count > 0)
        {
            Etablissement(ouverts[0], premier: true);
            Section(TitreEtablissement(ouverts[0]));
            foreach (var autre in ouverts.Skip(1))
            {
                Etablissement(autre, premier: false);
                if (autre != ouverts[^1]) Filet();
            }
            Section(ouverts.Count == 2 ? "RENSEIGNEMENTS RELATIFS A L'AUTRE ETABLISSEMENT DANS LE RESSORT" : "RENSEIGNEMENTS RELATIFS AUX AUTRES ETABLISSEMENTS DANS LE RESSORT");
        }
        HorsRessort();
    }

    private void HorsRessort()
    {
        var france = Tous(dossier, "Extrait/Etablissement/InscriptionHorsRessortFrance").ToList();
        foreach (var i in france.Where(i => !Vrai(i, "Supprime")).OrderBy(i => N(i, "GreffeInscription/Code")))
        {
            var ville = "R.C.S. " + T(i, "GreffeInscription/Libelle");
            if (Vrai(i, "EtablissementPrincipal")) Info(ville, "Etablissement principal"); else Seul(ville);
        }
        Saut();
        var europe = Tous(dossier, "Extrait/Etablissement/InscriptionHorsRessortUE").Where(i => !Vrai(i, "Supprime")).OrderBy(i => T(i, "Adresse/Pays/Code"), StringComparer.Ordinal).ToList();
        if (europe.Count > 0) Seul("Etablissements situés et immatriculés dans un autre Etat membre de l’Union européenne ou de l’EEE");
        foreach (var i in europe)
        {
            if (i != europe[0]) Saut();
            Info("Adresse", Adresse(Tous(i, "Adresse")));
            Info("Activité principale", Majuscule(T(i, "Activite")));
            Info("Pays, lieu et numéro d'immatriculation", $"{T(i, "Immatriculation/NumeroRegistre")} {T(i, "Immatriculation/RegistreImmatriculation")} {T(i, "Immatriculation/LieuRegistre")}");
        }
        Section(france.Count == 1 ? "IMMATRICULATION HORS RESSORT" : "IMMATRICULATIONS HORS RESSORT");
    }

    /// <summary>etablissementDansRessort.</summary>
    private void Etablissement(XElement e, bool premier)
    {
        if (premier && secondaire)
        {
            Info("Date d'immatriculation", Jour(D(personne, "ImmatriculationRCS/DateImmatriculation")));
            Info("Immatriculation radiée le", Jour(radiation));
        }
        // Un ambulant domicilié hors de France : la commune où il exerce, pas une adresse.
        var ambulantEtranger = dossier.Descendants("AdresseDomicile").Any(a => Un(a, "Pays/Code") is { } p && p.Value != "FR")
            && dossier.Descendants("EtablissementDansRessort").Any(x => Tous(x, "ActiviteFonds").FirstOrDefault(a => T(a, "Ferme") == "false") is { } a && Vrai(a, "NonSedentaire"));
        if (!ambulantEtranger) Info("Adresse de l'établissement", Adresse(Tous(e, "Adresse")));
        Saut();
        if (pp) Domiciliation(Un(e, "Domiciliataire"), physique: true, avecMentions: ouverts.Count == 1);
        else if (T(e, "Type") == "PRI" && Un(SiegeAilleurs, "SiegeEtranger") is not null) Domiciliation(Un(e, "Domiciliataire"));
        Saut();
        if (ambulantEtranger) Info("Commune ou s'exerce l'activité principale", T(e, "Adresse/BureauDistributeur"));
        Saut();
        Mentions("CESS_PARTIELLE");
        CessationActivite();
        var activites = Tous(e, "ActiviteFonds").Where(a => T(a, "Ferme") == "false").OrderBy(a => N(a, "OrdreAffichage")).ToList();
        foreach (var i in activites.SelectMany(a => Tous(a, "ModeExploitation/Intervenant")).Where(i => Vrai(i, "DiffusableExtrait") && Engage(i)).OrderBy(i => N(i, "OrdreAffichage")))
        {
            Intervenant(i, "", "Dénomination");
            Saut();
        }
        Saut();
        foreach (var a in activites)
        {
            Activite(a, premiere: a == activites[0]);
            if (a != activites[^1]) Seul("______________________________________");
        }
    }

    /// <summary>Une personne qui engage l'établissement : elle s'imprime avec lui, pas avec son mode d'exploitation.</summary>
    private static bool Engage(XElement intervenant) => T(intervenant, "Type/Code") is "" or "PERS_ENGAGE_ETS" or "FONDE_POUVOIRS";

    private void Intervenant(XElement i, string mode, string titreDenomination)
    {
        Seul(T(i, "Type/Libelle"));
        if (Un(i, "PersonneMorale") is { } m) PersonneMorale(m, titreDenomination, genre: T(i, "Type/Code"), mode: mode);
        if (Un(i, "PersonnePhysique") is { } p) PersonnePhysique(p, genre: T(i, "Type/Code"), mode: mode);
        if (mode.Length > 0) Suite(T(i, "Complement"));
    }

    /// <summary>activite : le fonds d'un établissement ou d'une de ses branches.</summary>
    private void Activite(XElement a, bool premiere)
    {
        if (premiere)
        {
            Info("Nom commercial", T(a, "NomCommercial"));
            Info("Enseigne", T(a, "Enseigne"));
            if (pp && ouverts.Count == 1) Mentions("INTERNET");
        }
        Saut();
        Info("Nom de domaine du site Internet", T(a, "SiteInternet"));
        Info(premiere ? "Activité(s) exercée(s)" : "Branche d'activité", Majuscule(T(a, "Activite")));
        var (ambulante, saisonniere) = (Vrai(a, "ActiviteAmbulante"), T(a, "ActiviteSaisonniere") == "S");
        Info("Type d'activité", ambulante ? "Activité ambulante" : saisonniere ? "Activité Saisonnière" : "");
        if (ambulante && saisonniere) Suite("Activité Saisonnière");
        if (Vrai(a, "NonSedentaire")) Suite("Activité non sédentaire");
        Info("Date de commencement d'activité", Jour(D(a, "DateDebut")));
        Saut();
        foreach (var c in Tous(a, "ConditionsExercice"))
        {
            if (Vrai(c, "AttentePiece")) { Seul("En attente de la production de la pièce justifiant de la capacité"); continue; }
            Seul("Déclaration, autorisation, titre ou diplôme");
            Info("Autorité", T(c, "Autorite"));
            Info("Date de délivrance", Jour(D(c, "DateDelivrance")));
            Info("Date d'échéance", Jour(D(c, "DateEcheance")));
        }
        Saut();
        if (ouverts.Count == 1 && Branches <= 1) Mentions("AUTORIS_DIPLOME");
        Saut();
        if (registre != "RCS") return;
        OrigineOuExploitation(Un(a, "OrigineFondsActivite"), "Origine du fonds ou de l'activité", "origine");
        Saut();
        OrigineOuExploitation(Un(a, "ModeExploitation"), "Mode d'exploitation", "exploitation");
        Saut();
    }

    private void OrigineOuExploitation(XElement? fonds, string titre, string mode)
    {
        var (code, libelle, complement) = (T(fonds, "Type/Code"), T(fonds, "Type/Libelle"), T(fonds, "ComplementInformation"));
        var origine = mode == "origine";
        var intervenants = Tous(fonds, "Intervenant").Where(i => Vrai(i, "DiffusableExtrait") && (origine || !Engage(i))).OrderBy(i => N(i, "OrdreAffichage")).ToList();
        var (parution, bail) = (Un(fonds, "ParutionJournal"), Un(fonds, "LocationGeranceMandat"));
        if ((code == "DIV" || libelle.Length == 0) && complement.Length > 0) Info(titre, complement);
        else if (code.Length > 0 && code != "DIV" && libelle.Length > 0)
        {
            Info(titre, libelle);
            Suite(complement);
        }
        else if (bail is not null || (origine ? parution is not null : Tous(fonds, "Intervenant").Any(i => Vrai(i, "DiffusableExtrait")))) Seul(titre);
        foreach (var i in intervenants)
        {
            if (origine && code == "CES" && T(i, "Type/Code") == "CEDANT")
            {
                Seul(T(i, "Type/Libelle"));
                Info("Désignation du cédant", T(i, "PersonneMorale/Identification/Denomination"));
                if (Un(i, "PersonnePhysique/Identification") is { } cedant) NomPrenoms(cedant, "Désignation du cédant");
                Suite(T(i, "Complement"));
            }
            else
                Intervenant(i, mode, T(i, "Type/Code") is not ("INDIVISAIRE" or "MANDANT" or "MANDATAIRE") ? "Dénomination" : origine ? "Raison sociale ou dénomination" : "Dénomination sociale");
            Saut();
        }
        if (origine && code is "ACH" or "ACB" or "ASB" or "LIC" or "PAR" or "AFS" or "TAD" or "LAC")
        {
            Info("Nom du journal d'annonces légales", T(parution, "Journal"));
            var (du, au, rectifie) = (D(parution, "Date"), D(parution, "DateFin"), D(parution, "DateRectificatif"));
            Info("Date de parution", $"{(au is null ? "" : "du ")}{Jour(du)}{(au is null ? "" : " au " + Jour(au))}{(rectifie is null ? "" : " rectifié le " + Jour(rectifie))}");
            Suite(T(parution, "Complement"));
        }
        if (bail is null) return;
        Info("Date du contrat", $"{(D(bail, "DateDebut") is { } debut ? "Début " + Jour(debut) : "")} {(D(bail, "DateFin") is { } terme ? "Terme " + Jour(terme) : "")}");
        Seul(T(bail, "RenouvellementTaciteReconduction") switch { "TACITE" => "Contrat renouvelable par tacite reconduction", "ILLIMITE" => "Contrat indéfiniment renouvelable", _ => "" });
        if (T(bail, "Commentaire") is { Length: > 0 } commentaire) Suite($"({commentaire})");
    }

    // ================= FIN DE L'EXTRAIT =================

    /// <summary>mesureProtectionEntrepreneurIndividuel : l'insaisissabilité, puis le patrimoine affecté d'un EIRL.</summary>
    private void MesureProtection()
    {
        if (!pp) return;
        Mentions("INSAISISSABILITE");
        Mentions("EIRL");
        var patrimoines = Visibles("EIRL").Any() ? [] : personne.Descendants("DeclarationAffectationPatrimoine").Where(a => Un(a, "DateRenoncement") is null).OrderBy(a => N(a, "OrdreAffichage")).ToList();
        if (patrimoines.Count > 0) Seul("Entrepreneur individuel à responsabilité limitée (EIRL)");
        foreach (var a in patrimoines)
        {
            Info("Dénomination utilisée pour l'activité", T(a, "Denomination"));
            Info("Objet de l'activité professionnelle", T(a, "Objet"));
            Info("Adresse de l'établissement principal où est exercé l'activité ou du local d'habitation où l'entreprise est fixée", Adresse(Tous(a, "AdresseActivite")));
            Info("Date de clôture de l'exercice comptable", JourEtMois(T(a, "DateCloture")));
            if (T(a, "TypeRegistreDepot") == "RM") Info("Immatriculation au répertoire des métiers", T(a, "RegistreDepot/Libelle"));
            Saut();
        }
        Section("MESURE(S) DE PROTECTION DE L'ENTREPRENEUR INDIVIDUEL");
    }

    private void MentionRadiation()
    {
        if (radiation is null && !Visibles("RADIATION").Any()) return;
        Info("Date de radiation", Jour(radiation));
        Mentions("RADIATION");
        Info("Date de cessation totale de l'activité", Jour(D(personne, "Activite/DateCessationActivite")));
        Section("RADIATION");
    }

    /// <summary>autresMentionObservation : ce que les rubriques d'avant n'ont pas déjà dit.</summary>
    private void AutresMentions()
    {
        var diplomes = ouverts.Count != 1 || Branches > 1;
        Mentions(observations.Where(o => T(o, "TypeAgrege") switch
        {
            "DIVERS" => pm || pp,
            "RESTRUCTURATION" => pm,
            "INTERNET" => pm || ouverts.Count != 1,
            "TUTELLE_CURATELLE" or "SANCTION" => bcd && secondaire,
            "AUTORIS_DIPLOME" => diplomes,
            "LEGISLATION" => pp,
            "DOMICILIATION" => ouverts.Count != 1,
            _ => false,
        }));
        Section("OBSERVATIONS ET RENSEIGNEMENTS COMPLEMENTAIRES");
    }
}
