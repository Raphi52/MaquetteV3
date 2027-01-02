using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LA FUSION D'UNE MAQUETTE WORD DU GREFFE avec les donnees d'une edition (SED-001, lot 1 du plan-78e3a1ea, 18/12/2026) : la maquette .docx
/// (edi.Maquette.NumeroDocumentWord, rangee dans GED_RIG) recoit ses champs de fusion, et ses regions se repetent sur les donnees. Le
/// resultat est un .docx que <see cref="RenduPdf"/> met en PDF. Aucune bibliotheque payante : la maquette est lue en XML (WordprocessingML,
/// ECMA-376 Part 1, 17.16 « Fields and Hyperlinks »).
///
/// SOURCE (ancien RIG) : la fusion « docx » du service d'edition, RigEditionLot2\Fusion\FusionRigAspose\FusionDocx.cs (FusionnerDocx,
/// :34-182) et ses sources de donnees (DataSource\XmlMailMergeDataSourceRoot.cs, EtapeMailMergeDataSource.cs, OperationMailMergeDataSource.cs,
/// NettoyageChaineHelper.cs) :
///   - un champ est un MERGEFIELD ; son nom est le premier mot de son code (« MERGEFIELD AffichagePC-InfosPC-NomAffaire  Content » : le nom
///     est « AffichagePC-InfosPC-NomAffaire », comme Word et Aspose le lisent) ;
///   - une REGION va de « TableStart:X » a « TableEnd:X » (Aspose ExecuteWithRegions) : a la racine, X est l'ETAPE du flux de LIBELLE X,
///     sinon X filtre (chiffres de fin retires, « _ » en espaces, casse du flux), sinon X sans « _ » ; a defaut, la 1re OPERATION de ce nom
///     (operation « orpheline », XmlMailMergeDataSourceRoot.GetDataSource) ; dans une etape, X est une de ses OPERATION (meme nom, filtre, ou
///     sans espaces ni « _ ») ; une region sans donnee disparait ; avec n lignes, elle se repete n fois ;
///   - un champ « Etape-Operation-Ult » dans une etape : l'operation puis l'ULT dont le LIBELLE, sans espaces ni « _ » et sans casse, est le
///     morceau du nom (EtapeMailMergeDataSource.GetValue) ; dans une operation : l'ULT du dernier morceau (exact, puis le libelle qui commence
///     le nom, puis le libelle qui le finit -- OperationMailMergeDataSource._GetUltLibelle et _GetUltLibelleParSuffixe) ;
///   - un champ hors region, ou qu'aucune region ne donne : les donnees simples (FusionDocx.PreparerDonneesGreffe et AjouterDonneesXmlSimples :
///     NomMin, VilleMaj, Date, DesignationDestinataire..., puis « Etape-Operation-Ult » avec et sans espaces, puis l'ULT seule) ; inconnu, il
///     est vide (CleanupOptions.RemoveUnusedFields) ;
///   - une valeur est decodee (HttpUtility.UrlDecode) puis nettoyee (NettoyageChaineHelper.Nettoyer : « ;cr;;lf; », « ;lf; », « ;cr; », « | »
///     et « &lt;br&gt; » en saut de ligne, « ;tab; » en tabulation, blancs de bord retires) ; un « &lt;br&gt; » restant, en toute casse, est un
///     saut de ligne (FusionDocx, :82).
/// Le texte du champ prend la mise en forme de son resultat dans la maquette (celle que Word montre), comme Aspose.
///
/// ECARTS NOMMES (docs\reconstruction\editions-moteur.md) : les images de fusion (sceau, logo : ElementFusionMergingCallback), le datamatrix
/// « {#...#} » et le code-barre images ne sont pas poses -- le champ reste vide ; la normalisation des regions dupliquees mal fermees
/// (« TS:X TS:X TE:X donnees TE:X », Bug #17) n'est pas reprise ; une region qui commence dans le corps et finit dans un tableau (ou
/// l'inverse) garde son contenu, fusionne avec les donnees simples ; les champs DT(...) ne sont pas lus.
/// </summary>
internal static class FusionMaquette
{
    internal static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <summary>L'espace de noms de la marque posee sur la course qui remplace un champ, le temps de la fusion (jamais dans le resultat).</summary>
    private static readonly XNamespace Rig = "urn:rigv3:fusion";
    internal static readonly XName Champ = Rig + "champ";

    /// <summary>La course apres laquelle un paragraphe se coupe : un retour chariot dans une valeur en est un pour Aspose.</summary>
    private static readonly XName Coupure = Rig + "coupure";

    /// <summary>La course qui retient le bord d'une region dont le paragraphe porte autre chose (<see cref="RepeterCommeAspose"/>).</summary>
    private static readonly XName Bord = Rig + "bord";

    /// <summary>Les marques des champs que la mise en page calcule : le numero de la page et leur nombre.</summary>
    internal const string ChampPage = "#PAGE", ChampPages = "#NUMPAGES";

    private const string Debut = "TableStart:", Fin = "TableEnd:";

    /// <summary>Les parties du document qui portent du texte : le corps, les en-tetes, les pieds de page.</summary>
    internal static bool EstPartieTexte(string nom) => Regex.IsMatch(nom, @"^word/(document|header\d*|footer\d*)\.xml$", RegexOptions.IgnoreCase);

    /// <summary>La maquette <paramref name="maquette"/> (.docx) fusionnee avec <paramref name="donnees"/> : un .docx.</summary>
    internal static byte[] Fusionner(byte[] maquette, DonneesFusion donnees)
    {
        using var zipEntree = new ZipArchive(new MemoryStream(maquette), ZipArchiveMode.Read);
        using var sortie = new MemoryStream();
        using (var zipSortie = new ZipArchive(sortie, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entree in zipEntree.Entries)
            {
                byte[] octets;
                using (var flux = entree.Open())
                using (var copie = new MemoryStream())
                {
                    flux.CopyTo(copie);
                    octets = copie.ToArray();
                }
                if (EstPartieTexte(entree.FullName)) octets = FusionnerPartie(octets, donnees);
                using var cible = zipSortie.CreateEntry(entree.FullName, CompressionLevel.Optimal).Open();
                cible.Write(octets);
            }
        }
        return sortie.ToArray();
    }

    /// <summary>Une partie (document, en-tete, pied) fusionnee ; ses champs PAGE et NUMPAGES restent marques pour la mise en page.</summary>
    internal static byte[] FusionnerPartie(byte[] xml, DonneesFusion donnees)
    {
        var doc = XDocument.Load(new MemoryStream(xml), LoadOptions.PreserveWhitespace);
        var racine = doc.Root ?? throw new InvalidDataException("Partie Word vide.");
        Marquer(racine, donnees.CommeAspose);
        if (donnees.CommeAspose) RefermerApresLesDonnees(racine);
        FusionnerPortee(racine, Contexte.Racine(donnees));
        if (donnees.CommeAspose) CalculerConditions(racine);
        foreach (var saut in racine.Descendants(W + "r").Where(r => r.Attribute(Coupure) is not null).ToList()) Couper(saut);
        if (donnees.CommeAspose) racine.Descendants(W + "r").Where(r => r.Elements().All(e => e.Name == W + "rPr")).ToList().ForEach(r => r.Remove());
        // Une marque de region sans partenaire (TableStart sans TableEnd) disparait, comme Aspose la retire.
        foreach (var reste in racine.Descendants(W + "r").Where(r => r.Attribute(Champ) is { } a && EstRegion(a.Value)).ToList()) reste.Remove();
        using var sortie = new MemoryStream();
        using (var ecrivain = XmlWriter.Create(sortie, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
            doc.Save(ecrivain);
        return sortie.ToArray();
    }

    // ================================================================ 1. LES CHAMPS EN MARQUES

    /// <summary>Chaque champ de la partie devient UNE course marquee (<see cref="Champ"/>) a la place de son code et de son resultat ; un champ
    /// qui n'est pas de fusion garde son resultat (texte que Word montre), sauf PAGE et NUMPAGES, marques, et une case a cocher de formulaire,
    /// rendue « ☐ » ou « ☒ ». <paramref name="autresIntacts"/> : le resultat s'ouvre dans Word, les champs qui ne sont pas de fusion restent des champs (Aspose n'y touche pas).</summary>
    private static void Marquer(XElement racine, bool autresIntacts)
    {
        foreach (var simple in racine.Descendants(W + "fldSimple").Reverse().ToList())
        {
            var courses = simple.Elements(W + "r").ToList();
            if (autresIntacts && !EstDeFusion((string?)simple.Attribute(W + "instr") ?? "")) continue;
            var marque = MarqueDe((string?)simple.Attribute(W + "instr") ?? "", courses.FirstOrDefault()?.Element(W + "rPr"), null);
            if (marque is not null) simple.ReplaceWith(marque);
            else simple.ReplaceWith(courses);
        }

        var aRetirer = new HashSet<XElement>();
        var pile = new Stack<ChampOuvert>();
        foreach (var course in racine.Descendants(W + "r").ToList())
        {
            var car = course.Element(W + "fldChar");
            var type = (string?)car?.Attribute(W + "fldCharType");
            if (type == "begin")
            {
                pile.Push(new ChampOuvert(course, car!.Element(W + "ffData")));
                pile.Peek().Siennes.Add(course);
                aRetirer.Add(course);
                continue;
            }
            if (pile.Count == 0) continue;
            var champ = pile.Peek();
            if (type == "separate")
            {
                champ.Separe = true;
                champ.Siennes.Add(course);
                aRetirer.Add(course);
                continue;
            }
            if (type == "end")
            {
                aRetirer.Add(course);
                pile.Pop();
                if (autresIntacts && !EstDeFusion(champ.Code.ToString()))
                {
                    foreach (var r in champ.Siennes.Append(course)) aRetirer.Remove(r);
                    continue;
                }
                // Un champ sans resultat, dont la marque d'ouverture n'a pas de mise en forme (LOT2_CERT_FAILLITE, dans ses « IF ») : celle de son code, comme Word.
                var rPr = (champ.Resultat.FirstOrDefault() ?? champ.Debut).Element(W + "rPr")
                          ?? (champ.Resultat.Count > 0 ? null : champ.Siennes.FirstOrDefault(r => r.Elements(W + "instrText").Any(t => !string.IsNullOrWhiteSpace(t.Value)))?.Element(W + "rPr"));
                var marque = MarqueDe(champ.Code.ToString(), rPr, champ.Formulaire);
                if (marque is not null)
                {
                    champ.Debut.AddBeforeSelf(marque);
                    foreach (var r in champ.Resultat) aRetirer.Add(r);
                }
                continue;
            }
            if (!champ.Separe)
            {
                // Une tabulation dans le code finit le nom du champ : « Partieintervenant-Partie(tabulations)-civilité » est, pour RIG v2, un champ « Partieintervenant-Partie » sans donnee
                // (G38DBENOTIFASTREINT, 4447620) ; oubliee, la V3 recollait les deux morceaux et imprimait le dirigeant.
                foreach (var t in course.Elements().Where(e => e.Name == W + "instrText" || e.Name == W + "tab")) champ.Code.Append(t.Name == W + "tab" ? "\t" : t.Value);
                champ.Siennes.Add(course);
                aRetirer.Add(course);
            }
            else champ.Resultat.Add(course);
        }
        foreach (var r in aRetirer) r.Remove();
    }

    private sealed class ChampOuvert(XElement debut, XElement? formulaire)
    {
        public XElement Debut { get; } = debut;
        public XElement? Formulaire { get; } = formulaire;
        public StringBuilder Code { get; } = new();
        public bool Separe { get; set; }
        public List<XElement> Resultat { get; } = [];

        /// <summary>Les courses du champ hors de son resultat : ses marques et son code.</summary>
        public List<XElement> Siennes { get; } = [];
    }

    private static bool EstDeFusion(string code) => code.TrimStart().StartsWith("MERGEFIELD", StringComparison.OrdinalIgnoreCase);

    /// <summary>La course qui remplace le champ de code <paramref name="code"/> ; null pour un champ dont on garde le resultat.</summary>
    private static XElement? MarqueDe(string code, XElement? rPr, XElement? formulaire)
    {
        var morceaux = code.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        var nature = morceaux.Length > 0 ? morceaux[0].ToUpperInvariant() : "";
        switch (nature)
        {
            case "MERGEFIELD":
                return Marque(NomDuChamp(morceaux.Length > 1 ? morceaux[1] : ""), rPr);
            case "PAGE":
                return Marque(ChampPage, rPr);
            case "NUMPAGES":
                return Marque(ChampPages, rPr);
            case "FORMCHECKBOX":
                var coche = formulaire?.Descendants(W + "checked").FirstOrDefault() is { } c ? Vrai(c) : formulaire?.Descendants(W + "default").FirstOrDefault() is { } d && Vrai(d);
                return Course(coche ? "☒" : "☐", rPr);
            default:
                return null;
        }
    }

    private static bool Vrai(XElement e) => (string?)e.Attribute(W + "val") is not ("0" or "false" or "off");

    /// <summary>Le nom d'un MERGEFIELD : son premier mot, ou ce qu'il met entre guillemets.</summary>
    internal static string NomDuChamp(string arguments)
    {
        var a = arguments.Trim();
        if (a.StartsWith('"'))
        {
            var fin = a.IndexOf('"', 1);
            return (fin > 0 ? a[1..fin] : a[1..]).Trim();
        }
        return a.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
    }

    private static XElement Marque(string nom, XElement? rPr) => new(W + "r", new XAttribute(Champ, nom), rPr is null ? null : new XElement(rPr));

    private static bool EstRegion(string nom) => nom.StartsWith(Debut, StringComparison.OrdinalIgnoreCase) || nom.StartsWith(Fin, StringComparison.OrdinalIgnoreCase);

    // ================================================================ 2. LES REGIONS, PUIS LES CHAMPS

    /// <summary>La fin d'une region interne posee AVANT ses donnees passe apres elles, comme RIG v2 (FusionDocx._NormaliserRegionsMailMergeDupliquees, commit ae2c2f5fe) : l'ancien .html a ete converti
    /// en « TableStart:EXT TableStart:INT TableEnd:INT donnees TableEnd:EXT », et les donnees ne sortaient que pour la premiere occurrence (3801_HEVEPC : une ligne d'un historique de 79).</summary>
    private static void RefermerApresLesDonnees(XElement racine)
    {
        var champs = racine.Descendants(W + "r").Where(r => r.Attribute(Champ) is { } a && !a.Value.StartsWith('#')).ToList();
        string? Region(int i, string prefixe) => (string)champs[i].Attribute(Champ)! is var v && v.StartsWith(prefixe, StringComparison.OrdinalIgnoreCase) ? v[prefixe.Length..] : null;
        var aDeplacer = new List<(XElement Interne, XElement Externe)>();
        for (var i = 0; i < champs.Count - 2; i++)
        {
            if (Region(i, Debut) is not { } externe || Region(i + 1, Debut) is not { } interne || Region(i + 2, Fin) is not { } ferme || !Pareil(interne, ferme)) continue;
            if (FinDe([racine], champs[i], externe) is not { } fin) continue;
            if (champs.Skip(i + 3).TakeWhile(c => c != fin).Any(c => !EstRegion((string)c.Attribute(Champ)!))) aDeplacer.Add((champs[i + 2], fin));
        }
        foreach (var (interne, externe) in aDeplacer)
        {
            interne.Remove();
            externe.AddBeforeSelf(interne);
        }
    }

    /// <summary>Fusionne les regions de <paramref name="portee"/> (la plus externe d'abord, son contenu ensuite pour chaque ligne), puis ses
    /// champs avec <paramref name="contexte"/>.</summary>
    private static void FusionnerPortee(XElement portee, Contexte contexte)
    {
        while (ProchaineRegion(portee) is var (debut, fin, nom) && debut is not null)
        {
            if (fin is null)
            {
                debut.Remove();
                continue;
            }
            Repeter(debut, fin, contexte.Lignes(nom), contexte);
        }
        foreach (var marque in portee.DescendantsAndSelf(W + "r").Where(r => r.Attribute(Champ) is { } a && !EstRegion(a.Value) && !a.Value.StartsWith('#')).ToList())
            marque.ReplaceWith(Courses(contexte.Valeur((string)marque.Attribute(Champ)!), marque.Element(W + "rPr"), contexte.CommeAspose));
    }

    /// <summary>Les champs « IF "a" &lt;&gt; "b" "si oui" "si non" » dont les champs de fusion viennent de recevoir leur valeur (LOT2_CERT_FAILLITE) : la branche retenue remplace le champ, comme le fait
    /// Aspose pendant la fusion. Un champ d'une autre forme reste un champ, que Word calcule.</summary>
    private static void CalculerConditions(XElement racine)
    {
        foreach (var debut in racine.Descendants(W + "r").Where(r => TypeDeChamp(r) == "begin").Reverse().ToList())
        {
            // Les plus internes d'abord (de la fin vers le debut) : un « IF » dans un « IF » est deja son resultat.
            if (debut.ElementsAfterSelf().FirstOrDefault(e => TypeDeChamp(e) is not null and not "separate") is not { } fin || TypeDeChamp(fin) != "end") continue;
            var champ = debut.ElementsAfterSelf().TakeWhile(e => e != fin).ToList();
            if (Branche(champ.TakeWhile(e => TypeDeChamp(e) != "separate")) is not { } branche) continue;
            debut.AddBeforeSelf(branche);
            foreach (var e in champ.Append(debut).Append(fin)) e.Remove();
        }
    }

    private static string? TypeDeChamp(XElement r) => (string?)r.Element(W + "fldChar")?.Attribute(W + "fldCharType");

    /// <summary>Les courses de la branche retenue d'un champ « IF » ; null si son code n'est pas de cette forme. Un guillemet ne compte que dans le code du champ : celui d'une valeur fusionnee est du texte.</summary>
    private static List<XElement>? Branche(IEnumerable<XElement> code)
    {
        var arguments = new List<(string Texte, List<XElement> Courses)>();
        bool cite = false, ouvert = false;
        void Ajouter(string texte, XElement course)
        {
            if (!ouvert) arguments.Add(("", []));
            ouvert = true;
            arguments[^1] = (arguments[^1].Texte + texte, arguments[^1].Courses);
            arguments[^1].Courses.Add(course);
        }
        foreach (var course in code)
        {
            var rPr = course.Element(W + "rPr");
            if (!course.Elements(W + "instrText").Any())
            {
                if (course.Name == W + "r" && course.Elements().Any(e => e.Name != W + "rPr") || course.Attribute(Coupure) is not null) Ajouter(string.Concat(course.Elements(W + "t").Select(t => t.Value)), new XElement(course));
                continue;
            }
            foreach (var morceau in Regex.Split(string.Concat(course.Elements(W + "instrText").Select(t => t.Value)), "(\"|\\s+)"))
            {
                if (morceau.Length == 0) continue;
                if (morceau == "\"")
                {
                    if (!cite && !ouvert) arguments.Add(("", []));
                    (cite, ouvert) = (!cite, !cite);
                }
                else if (cite || !string.IsNullOrWhiteSpace(morceau)) Ajouter(morceau, Course(morceau, rPr));
                else ouvert = false;
            }
        }
        if (arguments.Count is not (5 or 6) || !arguments[0].Texte.Equals("IF", StringComparison.OrdinalIgnoreCase)) return null;
        var egaux = arguments[1].Texte == arguments[3].Texte;
        return arguments[2].Texte switch
        {
            "=" => egaux ? arguments[4].Courses : arguments.ElementAtOrDefault(5).Courses ?? [],
            "<>" => egaux ? arguments.ElementAtOrDefault(5).Courses ?? [] : arguments[4].Courses,
            _ => null,
        };
    }

    /// <summary>Coupe le paragraphe de <paramref name="saut"/> : ce qui le suit passe dans un paragraphe neuf, de meme mise en forme.</summary>
    private static void Couper(XElement saut)
    {
        if (saut.Parent is { } p && p.Name == W + "p")
        {
            var suite = saut.ElementsAfterSelf().ToList();
            // Deplaces, pas copies : la coupure suivante du meme paragraphe est parmi eux (deux retours dans une adresse, 3801_CONVOC_JC_LRAR, 4447464).
            foreach (var e in suite) e.Remove();
            p.AddAfterSelf(new XElement(W + "p", p.Element(W + "pPr") is { } pPr ? new XElement(pPr) : null, suite));
        }
        saut.Remove();
    }

    /// <summary>La premiere region de la portee (dans l'ordre du document) et sa fin au meme niveau d'imbrication du meme nom.</summary>
    private static (XElement? Debut, XElement? Fin, string Nom) ProchaineRegion(XElement portee)
    {
        var marques = portee.Descendants(W + "r").Where(r => r.Attribute(Champ) is { } a && EstRegion(a.Value)).ToList();
        var debut = marques.FirstOrDefault(m => ((string)m.Attribute(Champ)!).StartsWith(Debut, StringComparison.OrdinalIgnoreCase));
        if (debut is null) return (null, null, "");
        var nom = ((string)debut.Attribute(Champ)!)[Debut.Length..].Trim();
        return (debut, FinDe([portee], debut, nom), nom);
    }

    /// <summary>La marque qui ferme, dans <paramref name="portees"/>, la region <paramref name="nom"/> ouverte par <paramref name="debut"/> ; null si elle manque.</summary>
    private static XElement? FinDe(IEnumerable<XElement> portees, XElement debut, string nom)
    {
        var profondeur = 0;
        foreach (var m in portees.SelectMany(p => p.Descendants(W + "r")).Where(r => r.Attribute(Champ) is { } a && EstRegion(a.Value)).SkipWhile(m => m != debut).Skip(1))
        {
            var valeur = (string)m.Attribute(Champ)!;
            if (valeur.StartsWith(Debut, StringComparison.OrdinalIgnoreCase) && Pareil(valeur[Debut.Length..], nom)) profondeur++;
            else if (valeur.StartsWith(Fin, StringComparison.OrdinalIgnoreCase) && Pareil(valeur[Fin.Length..], nom))
            {
                if (profondeur == 0) return m;
                profondeur--;
            }
        }
        return null;
    }

    private static bool Pareil(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Repete la region (<paramref name="debut"/> a <paramref name="fin"/>) une fois par ligne de <paramref name="lignes"/> : dans un
    /// paragraphe, les courses entre les marques ; dans une ligne de tableau, la ligne ; sinon les paragraphes (et tableaux) qui la portent.</summary>
    private static void Repeter(XElement debut, XElement fin, IReadOnlyList<Contexte> lignes, Contexte parent)
    {
        var pDebut = debut.Ancestors(W + "p").FirstOrDefault();
        var pFin = fin.Ancestors(W + "p").FirstOrDefault();
        var trDebut = debut.Ancestors(W + "tr").FirstOrDefault();
        var trFin = fin.Ancestors(W + "tr").FirstOrDefault();

        if (debut.Parent is { } meme && meme == fin.Parent)
        {
            var contenu = debut.ElementsAfterSelf().TakeWhile(e => e != fin).ToList();
            foreach (var ligne in lignes)
            {
                var copie = new XElement(W + "tmp", contenu.Select(e => new XElement(e)));
                FusionnerPortee(copie, ligne);
                fin.AddBeforeSelf(copie.Elements());
            }
            foreach (var e in contenu) e.Remove();
            debut.Remove();
            fin.Remove();
            if (parent.CommeAspose && meme.Name == W + "p") RetirerSiVide(meme);
            return;
        }
        if (parent.CommeAspose && RepeterCommeAspose(debut, fin, lignes, parent)) return;
        if (trDebut is not null && trDebut == trFin && pDebut != pFin)
        {
            debut.Remove();
            fin.Remove();
            foreach (var ligne in lignes)
            {
                var copie = new XElement(W + "tmp", new XElement(trDebut));
                FusionnerPortee(copie, ligne);
                trDebut.AddBeforeSelf(copie.Elements());
            }
            trDebut.Remove();
            return;
        }
        // Les blocs qui portent la region : du paragraphe du debut a celui de la fin (tableaux entre eux compris), freres dans le meme conteneur.
        if (pDebut is not null && pFin is not null && (pDebut == pFin || pDebut.Parent == pFin.Parent && pDebut.IsBefore(pFin)))
        {
            var blocs = new List<XElement> { pDebut };
            if (pDebut != pFin) blocs.AddRange(pDebut.ElementsAfterSelf().TakeWhile(e => e != pFin).Append(pFin));
            debut.Remove();
            fin.Remove();
            foreach (var ligne in lignes)
            {
                var copie = new XElement(W + "tmp", blocs.Select(b => new XElement(b)));
                FusionnerPortee(copie, ligne);
                blocs[0].AddBeforeSelf(copie.Elements());
            }
            foreach (var b in blocs) b.Remove();
            return;
        }
        // Une region a cheval sur des conteneurs differents : ses marques tombent, son contenu se fusionne avec les donnees simples.
        debut.Remove();
        fin.Remove();
    }

    /// <summary>La region coupee EXACTEMENT a ses marques, comme Aspose (ExecuteWithRegions, UseWholeParagraphAsRegion = false : AmiAsposeWord.cs, SetAsposeForMailMerge). Une maquette
    /// convertie de l'ancien .html ferme une region et ouvre la suivante dans le MEME paragraphe (« TableEnd:CREANCIER_PP TableStart:CREANCIER_PM ») : repeter les paragraphes
    /// entiers emporterait la voisine. Mesure sur les recepisses d'inscription 4448284 et 4448419 de RIG_DEV (24/12/2026) : le paragraphe ou deux morceaux se rejoignent
    /// prend la mise en forme du dernier, ou garde celle du premier quand la region n'en laisse aucun ; une region sans donnee qui ne laisse rien de son paragraphe l'emporte. Faux : une autre disposition, que l'appelant traite.</summary>
    private static bool RepeterCommeAspose(XElement debut, XElement fin, IReadOnlyList<Contexte> lignes, Contexte parent)
    {
        var (pDebut, pFin) = (debut.Ancestors(W + "p").FirstOrDefault(), fin.Ancestors(W + "p").FirstOrDefault());
        if (pDebut is null || pFin is null) return false;
        if (pDebut != pFin && pDebut.Parent == pFin.Parent && debut.Parent == pDebut && fin.Parent == pFin && pDebut.IsBefore(pFin))
        {
            var milieu = pDebut.ElementsAfterSelf().TakeWhile(e => e != pFin).ToList();
            var modele = new List<XElement> { Paragraphe(pDebut, debut.ElementsAfterSelf()) };
            modele.AddRange(milieu);
            modele.Add(Paragraphe(pFin, fin.ElementsBeforeSelf()));
            // Le morceau d'un paragraphe qui porte autre chose que la region ne disparait pas avec une region voisine sans donnee : une course le retient, le temps de la fusion.
            if (debut.ElementsBeforeSelf().Any(Porte)) modele[0].Add(new XElement(W + "r", new XAttribute(Bord, "")));
            if (fin.ElementsAfterSelf().Any(Porte)) modele[^1].Add(new XElement(W + "r", new XAttribute(Bord, "")));
            // Une region qui tient exactement dans ses paragraphes se repete par paragraphes entiers : rien ne se joint d'une occurrence a la suivante (deux sommes de 3801_IP_ACCTT separees par
            // une ligne blanche, 4447829 ; deux dirigeants de 3801_LETTRE_HUIS_DIR, chacun a sa ligne, 4447185). Sauf celle qu'une autre contient et dont le dernier paragraphe n'a que sa
            // marque de fin : ce paragraphe vide ne se repete pas (treize etablissements de 3801_01LJTCEXT sans ligne blanche entre eux, 4447184). Ce qui precede la region n'y change rien : apres
            // « - », chaque creancier de 3801_ORDO_JCRPGELSOM (4447787) reprend les deux paragraphes de la region, le premier vide.
            var entiers = (parent.EstRacine || fin.ElementsBeforeSelf().Any(Compte)) && !fin.ElementsAfterSelf().Any(Compte) && milieu.All(e => e.Name == W + "p");
            var rien = true;
            var sortie = new List<XElement>();
            // Ce qui precede et ce qui suit la region ne se copie pas, il se deplace : une marque que l'appelant tient (celle d'une region voisine) reste la meme.
            var apres = Detacher(fin.ElementsAfterSelf());
            XElement? courant = Paragraphe(pDebut, []);
            courant.Add(Detacher(debut.ElementsBeforeSelf().Where(e => e.Name != W + "pPr")));
            foreach (var (ligne, occurrence) in lignes.Select((l, n) => (l, n)))
            {
                var copie = new XElement(W + "tmp", modele.Select(e => new XElement(e)));
                FusionnerPortee(copie, ligne);
                foreach (var bord in copie.Descendants(W + "r").Where(r => r.Attribute(Bord) is not null).ToList()) bord.Remove();
                var blocs = copie.Elements().ToList();
                rien &= blocs.Count == 0;
                for (var i = 0; i < blocs.Count; i++)
                {
                    var bloc = blocs[i];
                    if (i == 0 && bloc.Name == W + "p" && courant is not null && !(entiers && occurrence > 0))
                    {
                        Joindre(courant, bloc, bloc.Elements());
                        // Entre deux occurrences, un paragraphe qui ne portait que les marques disparait ; deux tableaux qui se touchent alors n'en font qu'un (3801_EX_COURRIER, 4448049 : un
                        // tableau de trois rangees pour trois defendeurs).
                        if (occurrence > 0 && blocs.Count > 1 && blocs[1].Name == W + "tbl" && courant.Elements().All(e => e.Name == W + "pPr")) courant = null;
                        continue;
                    }
                    if (courant is not null) sortie.Add(courant);
                    courant = bloc.Name == W + "p" ? new XElement(bloc) : null;
                    if (courant is not null) continue;
                    if (bloc.Name == W + "tbl" && sortie.LastOrDefault() is { } avant && avant.Name == W + "tbl") avant.Add(bloc.Elements(W + "tr").Select(r => new XElement(r)));
                    else sortie.Add(new XElement(bloc));
                }
            }
            courant ??= new XElement(W + "p");
            // Le paragraphe qui reste garde la mise en forme de ce qu'il porte deja : le dernier bloc de la region lui a donne la sienne, s'il en est sorti un. Une partie sans avocat n'en a pas
            // (zone vide, 3801_CONVOC_CX 4448139 ; zone vide seule dans le dernier paragraphe d'une autre, LOT2_RECU 4448367) : elle reste a son retrait, pas a celui de l'avocat. Sans rien
            // avant elle, la zone vide emporte le premier morceau : la mise en forme est celle du paragraphe de fin (recepisse 4448284). Mesure le 02/01/2027 sur 112 editions de 70 maquettes.
            if (!courant.Elements().Any(Porte)) Joindre(courant, pFin, []);
            courant.Add(apres);
            sortie.Add(courant);
            foreach (var e in milieu) e.Remove();
            pFin.Remove();
            pDebut.ReplaceWith(sortie);
            // ReplaceWith copie un element deja place ; ceux-ci ne le sont pas, « courant » est donc bien celui du document.
            if (rien) RetirerSiVide(courant);
            return true;
        }
        var (trDebut, trFin) = (debut.Ancestors(W + "tr").FirstOrDefault(), fin.Ancestors(W + "tr").FirstOrDefault());
        if (trDebut is null || trFin is null || trDebut.Parent != trFin.Parent || trDebut == trFin && pDebut.Parent == pFin.Parent) return false;
        var rangees = trDebut.ElementsAfterSelf().TakeWhile(_ => trDebut != trFin).TakeWhile(e => e != trFin).Prepend(trDebut).ToList();
        if (trDebut != trFin) rangees.Add(trFin);
        // Une region des memes rangees, avant celle-ci ou apres elle, n'est pas dans ses lignes : ses donnees sont celles du parent (3801_EX_COURRIER : les mandataires suivent la partie
        // dans sa rangee, et sont, dans le flux, a cote d'elle).
        List<XElement> Dehors() => [.. rangees.SelectMany(r => r.Descendants(W + "r")).Where(r => r.Attribute(Champ) is not null && (r.IsBefore(debut) || r.IsAfter(fin)))];
        while (Dehors().FirstOrDefault(r => ((string)r.Attribute(Champ)!).StartsWith(Debut, StringComparison.OrdinalIgnoreCase)) is { } voisine)
        {
            var nom = ((string)voisine.Attribute(Champ)!)[Debut.Length..].Trim();
            if (FinDe(rangees, voisine, nom) is { } finVoisine && finVoisine != fin && (voisine.IsAfter(fin) || finVoisine.IsBefore(debut))) Repeter(voisine, finVoisine, parent.Lignes(nom), parent);
            else voisine.Remove();
        }
        foreach (var marque in Dehors().Where(r => !EstRegion((string)r.Attribute(Champ)!) && !((string)r.Attribute(Champ)!).StartsWith('#')))
            marque.ReplaceWith(Courses(parent.Valeur((string)marque.Attribute(Champ)!), marque.Element(W + "rPr"), true));
        debut.Remove();
        fin.Remove();
        foreach (var ligne in lignes)
        {
            var copie = new XElement(W + "tmp", rangees.Select(r => new XElement(r)));
            FusionnerPortee(copie, ligne);
            trDebut.AddBeforeSelf(copie.Elements());
        }
        var tableau = trDebut.Parent!;
        foreach (var r in rangees) r.Remove();
        if (!tableau.Elements(W + "tr").Any()) tableau.Remove();
        return true;

        static bool Compte(XElement e) => e.Name != W + "pPr" && e.Name != W + "bookmarkStart" && e.Name != W + "bookmarkEnd" && e.Name != W + "proofErr";

        static XElement Paragraphe(XElement p, IEnumerable<XElement> contenu)
            => new(W + "p", p.Element(W + "pPr") is { } pPr ? new XElement(pPr) : null, contenu.Where(e => e.Name != W + "pPr").Select(e => new XElement(e)));

        static List<XElement> Detacher(IEnumerable<XElement> elements)
        {
            var l = elements.ToList();
            foreach (var e in l) e.Remove();
            return l;
        }

        // La marque de fin de paragraphe porte sa mise en forme : le paragraphe joint prend celle du morceau qui le termine.
        static void Joindre(XElement courant, XElement suivant, IEnumerable<XElement> contenu)
        {
            courant.Element(W + "pPr")?.Remove();
            if (suivant.Element(W + "pPr") is { } pPr) courant.AddFirst(new XElement(pPr));
            courant.Add(contenu.Where(e => e.Name != W + "pPr").Select(e => new XElement(e)));
        }
    }

    /// <summary>Vrai pour ce qui fait qu'un paragraphe n'est pas vide : tout sauf sa mise en forme, les signets et une course qui n'a que des blancs. Une course sans rien (une valeur vide)
    /// compte : le champ a recu sa donnee.</summary>
    private static bool Porte(XElement e)
        => e.Name != W + "pPr" && e.Name != W + "bookmarkStart" && e.Name != W + "bookmarkEnd" && e.Name != W + "proofErr"
           && !(e.Name == W + "r" && e.Attribute(Champ) is null && e.Elements(W + "t").Any() && e.Elements().All(x => x.Name == W + "rPr" || x.Name == W + "t" && string.IsNullOrWhiteSpace(x.Value)));

    /// <summary>Retire un paragraphe dont une region sans donnee n'a rien laisse que des blancs (3801_DEPOT_INS, 4447018) ; le dernier d'une cellule reste (une cellule finit par un paragraphe).</summary>
    private static void RetirerSiVide(XElement p)
    {
        if (p.Parent is null || p.Elements().Any(Porte)) return;
        if (p.Parent.Name != W + "body" && p.Parent.Name != W + "tmp" && p.ElementsBeforeSelf().LastOrDefault()?.Name != W + "p" && !p.ElementsAfterSelf().Any()) return;
        p.Remove();
    }

    /// <summary>Les courses d'une valeur : son texte, ses sauts de ligne (« \v ») et ses tabulations, dans la mise en forme du champ.</summary>
    /// <param name="commeAspose">Une valeur vide laisse une course vide, retiree a la fin : son paragraphe a recu une donnee, il reste (<see cref="RetirerSiVide"/>).</param>
    private static IEnumerable<XElement> Courses(string valeur, XElement? rPr, bool commeAspose = false)
    {
        if (valeur.Length == 0)
        {
            if (commeAspose) yield return new XElement(W + "r");
            yield break;
        }
        if (commeAspose && valeur.IndexOf('\r', StringComparison.Ordinal) is >= 0 and var retour)
        {
            foreach (var c in Courses(valeur[..retour], rPr, true)) yield return c;
            yield return new XElement(W + "r", new XAttribute(Coupure, ""));
            foreach (var c in Courses(valeur[(retour + 1)..], rPr, true)) yield return c;
            yield break;
        }
        var morceaux = Regex.Split(valeur, "(\v|\t|\r\n|\n)");
        var enfants = new List<XElement>();
        foreach (var m in morceaux)
        {
            if (m.Length == 0) continue;
            if (m is "\v" or "\r\n" or "\n") enfants.Add(new XElement(W + "br"));
            else if (m == "\t") enfants.Add(new XElement(W + "tab"));
            else enfants.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), m));
        }
        yield return new XElement(W + "r", rPr is null ? null : new XElement(rPr), enfants);
    }

    private static XElement Course(string texte, XElement? rPr)
        => new(W + "r", rPr is null ? null : new XElement(rPr), new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), texte));

    // ================================================================ 3. LES DONNEES : le flux ETAPE / OPERATION / ULT et les valeurs simples

    /// <summary>NettoyageChaineHelper.Nettoyer de RIG v2, avec « &lt;br&gt; » en toute casse (FusionDocx, :82).</summary>
    internal static string Nettoyer(string valeur)
    {
        var v = valeur.Replace(";cr;;lf;", "\v").Replace(";lf;;cr;", "\v").Replace(";lf;", "\v").Replace(";cr;", "\v").Replace(";tab;", "\t")
                      .Replace("|", "\v");
        v = Regex.Replace(v, @"<\s*br\s*/?\s*>", "\v", RegexOptions.IgnoreCase);
        return v.Trim();
    }

    /// <summary>La valeur d'un ULT : decodee (HttpUtility.UrlDecode) puis nettoyee. Un code-barres complet reste tel quel : ses « + », « % » et « | » sont des
    /// valeurs du code, que le decodage et le nettoyage effaceraient (23/12/2026 : le recommande 4449470 de RIG_DEV sortait illisible).</summary>
    internal static string ValeurUlt(XElement ult)
    {
        var valeur = (string?)ult.Attribute("VALEUR") ?? "";
        return (string?)ult.Attribute("LIBELLE") == "code barre" && CodeBarre128.Lire(valeur) is not null ? valeur : Nettoyer(WebUtility.UrlDecode(valeur));
    }

    /// <summary>_FiltrerCaracteresSpeciauxNomChamps de RIG v2 : sans les chiffres de fin (si <paramref name="sansChiffres"/>), le dernier
    /// morceau apres « . », les « _ » en espaces.</summary>
    internal static string Filtrer(string nom, bool sansChiffres = true)
    {
        var n = nom;
        if (sansChiffres) n = n.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return (n.Split('.').LastOrDefault() ?? "").Replace("_", " ");
    }

    /// <summary>Un libelle sans espaces ni « _ », pour comparer sans casse (EtapeMailMergeDataSource).</summary>
    internal static string Compact(string s) => s.Replace(" ", "").Replace("_", "");

    private static string Libelle(XElement e) => (string?)e.Attribute("LIBELLE") ?? "";

    private static bool Egal(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Le contexte d'un champ : la racine du flux, ou la ligne (ETAPE ou OPERATION) d'une region.</summary>
    internal sealed class Contexte
    {
        private readonly DonneesFusion _donnees;
        private readonly Dictionary<string, string> _simples;
        private readonly XElement? _noeud;

        internal bool CommeAspose => _donnees.CommeAspose;

        internal bool EstRacine => _noeud is null;

        private Contexte(DonneesFusion donnees, Dictionary<string, string> simples, XElement? noeud)
            => (_donnees, _simples, _noeud) = (donnees, simples, noeud);

        /// <summary>La racine : les donnees simples (greffe, destinataire, date) puis celles du flux (AjouterDonneesXmlSimples).</summary>
        internal static Contexte Racine(DonneesFusion donnees)
        {
            var simples = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (cle, valeur) in donnees.Simples) simples.TryAdd(cle, Nettoyer(valeur));
            foreach (var etape in donnees.Flux?.Elements("ETAPE") ?? [])
                foreach (var operation in etape.Elements("OPERATION"))
                    foreach (var ult in operation.Elements("ULT"))
                    {
                        var cle = Libelle(etape) + "-" + Libelle(operation) + "-" + Libelle(ult);
                        var valeur = ValeurUlt(ult);
                        if (cle.Trim().Length == 0) continue;
                        simples.TryAdd(cle, valeur);
                        simples.TryAdd(cle.Replace(" ", ""), valeur);
                        if (Libelle(ult).Trim().Length > 0) simples.TryAdd(Libelle(ult), valeur);
                    }
            return new Contexte(donnees, simples, null);
        }

        private Contexte Ligne(XElement noeud) => new(_donnees, _simples, noeud);

        /// <summary>Les lignes de la region <paramref name="nom"/> vue de ce contexte (vide : la region disparait).</summary>
        internal IReadOnlyList<Contexte> Lignes(string nom)
        {
            if (_donnees.Flux is not { } flux) return [];
            List<XElement> trouves;
            if (_noeud is null)
            {
                var etapes = flux.Elements("ETAPE").ToList();
                trouves = etapes.Where(e => Libelle(e) == nom).ToList();
                if (trouves.Count == 0) trouves = etapes.Where(e => Egal(Libelle(e), Filtrer(nom))).ToList();
                if (trouves.Count == 0) trouves = etapes.Where(e => Egal(Libelle(e), nom.Replace("_", " ").Trim())).ToList();
                if (trouves.Count == 0)
                {
                    var operations = flux.Descendants("OPERATION").ToList();
                    var orpheline = operations.FirstOrDefault(o => Egal(Libelle(o), Filtrer(nom)))
                                    ?? operations.FirstOrDefault(o => Egal(Libelle(o), nom.Replace("_", " ").Trim()));
                    trouves = orpheline is null ? [] : [orpheline];
                }
            }
            else
            {
                var cherche = _noeud.Name == "OPERATION"
                    ? Filtrer(nom.Split('-').FirstOrDefault(m => m.Length > 0) ?? nom)
                    : nom;
                var operations = _noeud.Elements("OPERATION").ToList();
                trouves = operations.Where(o => Libelle(o) == cherche).ToList();
                if (trouves.Count == 0) trouves = operations.Where(o => Egal(Libelle(o), Filtrer(cherche))).ToList();
                if (trouves.Count == 0) trouves = operations.Where(o => Egal(Compact(Libelle(o)), Compact(Filtrer(cherche)))).ToList();
                if (trouves.Count == 0 && _noeud.Name == "OPERATION") trouves = operations.Where(o => Libelle(o) == nom).ToList();
            }
            return [.. trouves.Select(Ligne)];
        }

        /// <summary>La valeur du champ <paramref name="champ"/> ; vide s'il n'est nulle part.</summary>
        internal string Valeur(string champ)
        {
            if (_noeud is { Name.LocalName: "OPERATION" } operation)
            {
                if (champ.Contains('-') || champ.Contains('.'))
                {
                    var dernier = champ.Replace("-", ".").Split('.').LastOrDefault() ?? "";
                    var v = UltCommencant(operation, Filtrer(dernier, sansChiffres: false));
                    if (v.Length == 0) v = UltCommencant(operation, Filtrer(dernier));
                    // Vide ou absent dans CETTE operation : vide, jamais la valeur d'une autre (OperationMailMergeDataSource.GetValue rend vrai). Mesure sur le recepisse 4448292 :
                    // l'auteur du seul troisieme acte ne s'imprime pas sur les deux premiers.
                    return v.Length > 0 ? v : UltFinissant(operation, champ);
                }
                else
                {
                    var ult = operation.Elements("ULT").FirstOrDefault(u => Libelle(u) == champ)
                              ?? operation.Elements("ULT").FirstOrDefault(u => Egal(Libelle(u), Filtrer(champ)));
                    if (ult is not null) return ValeurUlt(ult);
                }
            }
            else if (_noeud is { Name.LocalName: "ETAPE" } etape && champ.Split('-') is { Length: >= 3 } morceaux)
            {
                var operation2 = etape.Elements("OPERATION").FirstOrDefault(o => Egal(Compact(Libelle(o)), Compact(morceaux[1].Trim())));
                var ult = operation2?.Elements("ULT").FirstOrDefault(u => Egal(Compact(Libelle(u)), Compact(morceaux[2].Trim())));
                // L'operation trouvee sans cette ULT : vide, comme RIG v2 (EtapeMailMergeDataSource.GetValue).
                if (operation2 is not null) return ult is null ? "" : ValeurUlt(ult);
            }
            // Un champ que la region ne donne pas est retire avec elle (RemoveUnusedFields d'ExecuteWithRegions) : les donnees simples, fusionnees apres, ne le trouvent plus.
            // 3801_EX_COURRIER, « Président du Tribunal de Commerce de [NomMin] » dans la region Mesure : RIG v2 imprime « de , ».
            if (CommeAspose && _noeud is not null) return "";
            return _simples.TryGetValue(champ, out var simple) ? simple
                 : _simples.TryGetValue(champ.Replace("_", " "), out simple) ? simple : "";
        }

        /// <summary>_GetUltLibelle : l'ULT dont le libelle compacte est le nom ; sinon la derniere dont le libelle le commence, a la casse pres. Deux ULT du meme nom et de
        /// valeurs differentes : vide.</summary>
        private static string UltCommencant(XElement operation, string nom)
        {
            var cible = Compact(nom);
            string? valeur = null;
            var complet = false;
            foreach (var ult in operation.Elements("ULT"))
            {
                var l = Compact(Libelle(ult));
                if (!cible.StartsWith(l, StringComparison.Ordinal)) continue;
                var exact = nom == l;
                if (exact && complet && valeur != ValeurUlt(ult)) return "";
                if (complet) continue;
                (complet, valeur) = (exact, ValeurUlt(ult));
            }
            return valeur ?? "";
        }

        /// <summary>_GetUltLibelleParSuffixe : le plus long libelle (lettres et chiffres seuls) qui finit le nom complet du champ.</summary>
        private static string UltFinissant(XElement operation, string champ)
        {
            static string Fort(string s) => Regex.Replace(s, "[^A-Za-z0-9]", "").ToLowerInvariant();
            var cible = Fort(champ);
            XElement? meilleur = null;
            foreach (var ult in operation.Elements("ULT"))
            {
                var l = Fort(Libelle(ult));
                if (l.Length < 3 || !cible.EndsWith(l, StringComparison.Ordinal)) continue;
                if (meilleur is null || l.Length > Fort(Libelle(meilleur)).Length) meilleur = ult;
            }
            return meilleur is null ? "" : ValeurUlt(meilleur);
        }
    }
}

/// <summary>
/// Les DONNEES d'une fusion : <paramref name="Simples"/> (le greffe, le destinataire, la date : FusionDocx.PreparerDonneesGreffe) et le
/// <paramref name="Flux"/> (l'element DOCUMENT : ETAPE / OPERATION / ULT, le fichier de donnees de RIG v2) ; null sans flux.
/// </summary>
internal sealed record DonneesFusion(IReadOnlyDictionary<string, string> Simples, XElement? Flux)
{
    /// <summary>Les regions coupees exactement a leurs marques, comme la fusion Word des modeles « RIG .html » passes a Word (<see cref="ModelesWord"/>).</summary>
    public bool CommeAspose { get; init; }
}
