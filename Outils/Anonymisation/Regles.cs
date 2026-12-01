using System.Text.RegularExpressions;

namespace RigV3.Outils.Anonymisation;

/// <summary>Ce que la copie fait d'une colonne.</summary>
public enum Traitement
{
    /// <summary>Recopiee telle quelle : numeros, dates des affaires, montants, codes (SOC-021 CA03).</summary>
    Garder,
    /// <summary>Chaque mot remplace (noms, prenoms, adresses, textes libres) : longueur et forme gardees.</summary>
    Mots,
    /// <summary>Comme <see cref="Mots"/>, extension du domaine gardee.</summary>
    Courriel,
    /// <summary>Nom de fichier : comme <see cref="Mots"/>, extension connue (« .pdf ») gardee.</summary>
    Fichier,
    /// <summary>Chiffres permutes ensemble, deux premiers gardes.</summary>
    Telephone,
    /// <summary>Autre jour de la meme annee.</summary>
    DateNaissance,
    /// <summary>NULL (ou vide si la colonne n'accepte pas NULL) : les secrets (mots de passe).</summary>
    Vider,
    /// <summary>XML : chaque attribut ou element traite par la regle de la colonne qu'il porte.</summary>
    Xml,
    /// <summary>Colonne binaire qui porte un document : document FICTIF du meme format, a la meme taille (Documents.cs).
    /// La source n'en rend que la signature (format et taille).</summary>
    Document,
    /// <summary>Libelle du parametrage : seuls les noms qu'il cite apres un titre (« cloture Me DUPONT », « SCP Jean MARTIN »)
    /// sont remplaces, comme <see cref="Mots"/> ; le reste du libelle est garde (<see cref="CatalogueRegles.NomsCites"/>).</summary>
    Libelle,
}

/// <summary>
/// La regle d'une colonne et d'ou elle vient (le rapport la cite : c'est ce que relit le delegue a
/// la protection des donnees, SOC-021 T01). <paramref name="ColonneTable"/> : pour <see cref="Traitement.Xml"/>,
/// la colonne de la MEME ligne qui nomme la table decrite par le XML (AUDIT.AUDIT_TABLE).
/// </summary>
public sealed record Regle(Traitement Traitement, string Origine, string? ColonneTable = null)
{
    public bool Anonymise => Traitement != Traitement.Garder;
}

/// <summary>
/// LES REGLES PAR TABLE ET COLONNE (SOC-021 T01, T02).
///
/// 1. Le CATALOGUE : les tables de la story (CLIENT, UTILISATEUR, AUDIT, EMAIL_ENVOI_TRACE,
///    EMAIL_ENVOYE, ADRESSE_BASE, PARTIE, DIRIGEANT_PP) et les tables signees qui recopient le client
///    (FACTURE, ENCAISSEMENT), colonne par colonne, avec la raison de chaque choix -- y compris
///    ce qui est GARDE et pourquoi.
/// 2. Pour toute autre colonne, le NOM : decoupe en segments (« DRGPP_NOM_USAGE » -> DRGPP, NOM,
///    USAGE), un segment personnel (NOM, PRENOM, MAIL, TEL, NAISSANCE, ADRESSE, TEXTE…) donne la
///    regle ; un segment technique (CODE, TYPE, ROLE…) la leve, SAUF dans un compose (ETAT_CIVIL,
///    DENOMINATION_STATUT, NOM_DOMAINE, NOM_IMPRIMANTE : voir Composes) ; un secret (PWD, MDP…) n'est
///    jamais leve ; un nom avec « FICHIER » est un nom de fichier (extension gardee). Par defaut, ce qui
///    ressemble a une donnee personnelle est TRAITE (on prefere abimer un libelle que laisser
///    passer un nom) et le rapport le dit « a relire ». Une regle qui garde a tort une colonne de
///    prenoms se voit au controle (ControleCopie.MesurerGardeesAsync).
/// 3. Des REMPLACEMENTS « TABLE.COLONNE=traitement » (option --regles) : la relecture du delegue
///    s'applique sans toucher au code. Ils priment sur le reste.
/// 4. Une colonne BINAIRE (binary, varbinary, image) est un DOCUMENT, remplace par un document fictif (Documents.cs),
///    sauf un binaire technique : colonne de cle (primaire, unique, etrangere), ou nom a segment technique (EMPREINTE,
///    HASH, CLE, SIGNATURE…) ET taille declaree bornee -- une empreinte, une cle ou une signature de chaine a une taille
///    fixe, un document non. Une regle de texte posee sur un binaire le fait document (on prefere abimer).
/// </summary>
public sealed partial class CatalogueRegles
{
    private readonly Dictionary<(string Table, string Colonne), Regle> _explicites = new(new ComparateurCle());
    private readonly Dictionary<(string Table, string Colonne), Regle> _remplacements = new(new ComparateurCle());

    public CatalogueRegles(IEnumerable<KeyValuePair<string, Traitement>>? remplacements = null)
    {
        Remplir();
        foreach (var (cle, t) in remplacements ?? [])
        {
            var point = cle.LastIndexOf('.');
            if (point <= 0 || point == cle.Length - 1)
                throw new ArgumentException($"Remplacement « {cle} » : attendu TABLE.COLONNE=traitement.");
            _remplacements[(cle[..point], cle[(point + 1)..])] = new Regle(t, "remplacement (--regles)");
        }
    }

    /// <summary>Lit un fichier de remplacements : une ligne « TABLE.COLONNE=traitement », # commente.</summary>
    public static IEnumerable<KeyValuePair<string, Traitement>> LireRemplacements(string fichier)
    {
        foreach (var brute in File.ReadAllLines(fichier))
        {
            var ligne = brute.Split('#')[0].Trim();
            if (ligne.Length == 0) continue;
            var egal = ligne.IndexOf('=');
            if (egal <= 0 || !Enum.TryParse<Traitement>(ligne[(egal + 1)..].Trim(), ignoreCase: true, out var t))
                throw new ArgumentException($"{fichier} : ligne illisible « {ligne} » (attendu TABLE.COLONNE=Garder|Mots|Courriel|Fichier|Telephone|DateNaissance|Vider|Xml|Document|Libelle).");
            yield return new(ligne[..egal].Trim(), t);
        }
    }

    /// <summary>
    /// La regle d'une colonne. <paramref name="table"/> sans schema (« CLIENT ») ; <paramref name="typeSql"/>
    /// le type de base (varchar, datetime, xml…) : une regle de texte ne s'applique qu'a un texte.
    /// <paramref name="longueur"/> : la taille declaree (sys.columns.max_length, -1 = max) ; elle ne compte que pour un
    /// binaire (une taille bornee peut etre une empreinte ; inconnue, il est un document).
    /// </summary>
    public Regle Pour(string table, string colonne, string typeSql, int longueur = -1)
    {
        var regle = _remplacements.GetValueOrDefault((table, colonne))
                    ?? _parLesCles.GetValueOrDefault((table, colonne))
                    ?? _explicites.GetValueOrDefault((table, colonne))
                    ?? _libelles.GetValueOrDefault((table, colonne))
                    ?? ParLeNom(colonne, typeSql, longueur);
        return Compatible(regle, typeSql);
    }

    private readonly Dictionary<(string Table, string Colonne), Regle> _parLesCles = new(new ComparateurCle());
    private readonly Dictionary<(string Table, string Colonne), Regle> _libelles = new(new ComparateurCle());

    /// <summary>
    /// LES DEUX COTES D'UNE CLE ETRANGERE PRENNENT LA MEME REGLE (SOC-021 CA02). Les valeurs fictives
    /// dependent de la valeur seule : une colonne et celle qu'elle reference, traitees pareil, restent
    /// egales -- le lien tient. Traitees differemment, il casse. Mesure sur RIG_DEV (2026-11-21) :
    /// DEMANDE_EDITION.DMNED_LOT reference LOT.LOT_NOM, que son nom fait anonymiser ; sans cet
    /// alignement, la cle ne se verifie plus dans la copie. Le cote anonymise l'emporte (on prefere
    /// abimer un libelle que garder un nom) ; un remplacement relu reste prioritaire.
    /// fix-ok: inventaire de RIG_DEV croise avec sys.foreign_key_columns (2026-11-21) -- 1 cle texte sur 155
    /// traitee d'un seul cote (DMNED_LOT garde, LOT_NOM anonymise) ; le banc la rejoue avec la vraie cle.
    /// </summary>
    public void AlignerSurLesCles(SchemaSource schema)
    {
        var tables = schema.Tables.ToDictionary(t => t.Id);
        // UN BINAIRE DE CLE N'EST PAS UN DOCUMENT : il identifie une ligne (cle primaire, index unique, cle etrangere). Remplace
        // par un document fictif, qui ne depend que du format et de la taille, deux lignes y deviendraient egales.
        var cles = schema.Index.Where(i => i.Primaire || i.Unique).SelectMany(i => i.Colonnes.Where(c => !c.Inclus).Select(c => (i.Table, c.Colonne)))
            .Concat(schema.Cles.SelectMany(k => k.Colonnes.Select(c => (k.Table, c.Colonne)).Concat(k.Colonnes.Select(c => (Table: k.Reference, Colonne: c.Referencee)))))
            .ToHashSet();
        // LES LIBELLES DU PARAMETRAGE (lot 10, 2026-12-01) : dans une table de reference (colonnes R_, copiee en entier dans la copie de
        // dev), une colonne de texte que les regles GARDENT -- hors cle, le code que les ecrans lisent (R_TYPECLASSE_VALEUR) -- est un
        // libelle : les noms qu'il cite apres un titre sont remplaces (Traitement.Libelle), le reste du libelle reste lisible. Une colonne
        // deja traitee par son nom (R_ABREGEPIEC_NOM_PIECE) le reste, entiere.
        foreach (var t in schema.Tables.Where(CopieAnonymisee.EstReference))
            foreach (var c in t.Colonnes.Where(c => !c.Calculee && EstTexte(c.Type) && !cles.Contains((t.Id, c.Nom))))
                if (!_remplacements.ContainsKey((t.Nom, c.Nom)) && !_explicites.ContainsKey((t.Nom, c.Nom)) && !ParLeNom(c.Nom, c.Type, c.Longueur).Anonymise)
                    _libelles[(t.Nom, c.Nom)] = new Regle(Traitement.Libelle,
                        "libelle du parametrage (table de reference) : les noms qu'il cite apres un titre (Me, Maître, SCP, MJ…) remplaces, le reste et le code gardes");
        foreach (var (id, nom) in cles)
            if (tables.TryGetValue(id, out var t) && t.Colonnes.FirstOrDefault(c => c.Nom == nom) is { } c && EstBinaire(c.Type)
                && !_remplacements.ContainsKey((t.Nom, nom)) && !_explicites.ContainsKey((t.Nom, nom)))
                _parLesCles[(t.Nom, nom)] = new Regle(Traitement.Garder, "binaire technique : colonne de cle (primaire, unique ou etrangere), elle identifie une ligne -- ce n'est pas un document");
        string TypeDe(TableSql t, string c) => t.Colonnes.FirstOrDefault(x => x.Nom == c)?.Type ?? "varchar";
        int LongueurDe(TableSql t, string c) => t.Colonnes.FirstOrDefault(x => x.Nom == c)?.Longueur ?? -1;
        var paires = schema.Cles
            .Where(k => tables.ContainsKey(k.Table) && tables.ContainsKey(k.Reference))
            .SelectMany(k => k.Colonnes.Select(c => (T: tables[k.Table], C: c.Colonne, R: tables[k.Reference], RC: c.Referencee, Cle: k.Nom)))
            .ToList();
        // Une chaine de cles (A -> B -> C) peut demander plusieurs tours ; borne : le nombre de paires.
        for (var tour = 0; tour <= paires.Count; tour++)
        {
            var change = false;
            foreach (var p in paires)
            {
                var a = Pour(p.T.Nom, p.C, TypeDe(p.T, p.C), LongueurDe(p.T, p.C));
                var b = Pour(p.R.Nom, p.RC, TypeDe(p.R, p.RC), LongueurDe(p.R, p.RC));
                if (a.Traitement == b.Traitement) continue;
                var (modele, table, colonne) = b.Anonymise ? (b, p.T.Nom, p.C) : (a, p.R.Nom, p.RC);
                if (_remplacements.ContainsKey((table, colonne)) || _parLesCles.ContainsKey((table, colonne))) continue;
                _parLesCles[(table, colonne)] = modele with
                {
                    Origine = $"cle etrangere {p.Cle} ({p.T.Nom}.{p.C} -> {p.R.Nom}.{p.RC}) : meme regle des deux cotes, le lien tient",
                };
                change = true;
            }
            if (!change) break;
        }
    }

    /// <summary>
    /// La regle d'un attribut ou d'un element d'un XML de la ligne d'une table (le journal AUDIT garde la
    /// ligne entiere : un attribut par colonne). Table inconnue : par le nom seul ; type inconnu : texte.
    /// </summary>
    public Regle PourXml(string? table, string nom)
    {
        if (table is not null && (_remplacements.GetValueOrDefault((table, nom)) ?? _explicites.GetValueOrDefault((table, nom))) is { } r)
            return r.Traitement == Traitement.Xml ? r with { Traitement = Traitement.Mots } : r;
        var parNom = ParLeNom(nom, "varchar");
        return parNom;
    }

    /// <summary>
    /// La regle d'une valeur d'un XML porte par un DOCUMENT (flux d'une commande web CMDWB_FLUX, flux EDI, XML de la GED :
    /// Documents.cs) -- sa structure est gardee, ses valeurs non. Son schema n'est pas celui d'une table de la base : a
    /// l'inverse d'une colonne, une valeur que rien ne reconnait est REMPLACEE (on prefere abimer un libelle que laisser passer
    /// un nom, une adresse ou un numero) :
    ///  1. un segment personnel du nom (NOM, ADRESSE, MAIL, TEL, NAISSANCE…, et les composes) donne sa regle, meme a cote d'un
    ///     segment technique ; un segment de fichier (FICHIER, CHEMIN, REPERTOIRE) en fait un nom de fichier ; un segment de
    ///     numero (NUM, NUMERO, NO, REF, REFERENCE) la fait remplacer, meme a cote d'un segment technique (« Num role ») ;
    ///  2. sinon un segment technique (TYPE, CODE, NATURE, ETAT…) ou de forme (<see cref="FormesDeDocument"/> : DATE, NB…)
    ///     garde la valeur : types d'inscription (typePrivilege), natures, codes, dates, compteurs ;
    ///  3. sinon une valeur qui n'est qu'une date, une heure ou un booleen est gardee ;
    ///  4. tout le reste est remplace mot a mot : numeros (siren, referenceCommande), references, denominations, libelles.
    /// <paramref name="nom"/> : le nom local de l'element ou de l'attribut (« typePrivilege ») ; « » pour un commentaire.
    /// fix-ok: 2026-11-29 -- le flux d'une commande web devenait « &lt;document-anonymise&gt; » : l'etat d'endettement ne
    /// se validait plus en dev (ses types d'inscription sont les typePrivilege du flux) ; structure mesuree sur RIG_DEV
    /// (documentParIdentifiantCommande : referenceCommande, dateHeureCommande, coordonneesLivraison/adresseLigne1-4, codePostal,
    /// identifiantPrivilegeNantissement/siren, nomDenoRequisition, adresseRequisition, typePrivilege x 28, nbExemplaires).
    /// </summary>
    public Traitement PourXmlDocument(string nom, string valeur)
    {
        var lu = Lire(nom);
        var segments = Segments(nom);
        if (lu.Marqueur is { } marqueur) return lu.NomDeFichier ? Traitement.Fichier : Personnels[marqueur];
        if (segments.Any(s => s is "FICHIER" or "FICHIERS" or "CHEMIN" or "REPERTOIRE")) return Traitement.Fichier;
        // fix-ok: sonde RIG_DEV du 2026-11-29 -- « Num role » (62) et « NumRole » (48), numeros de role des affaires, gardes par
        // le segment technique ROLE dans les XML d'edition de la GED.
        if (segments.Any(s => s is "NUM" or "NUMERO" or "NUMEROS" or "NO" or "REF" or "REFERENCE")) return Traitement.Mots;
        if (segments.Any(s => Techniques.Contains(s) || FormesDeDocument.Contains(s))) return Traitement.Garder;
        return DateOuBooleen().IsMatch(valeur.Trim()) ? Traitement.Garder : Traitement.Mots;
    }

    /// <summary>
    /// Un CHAMP d'un XML de document : un attribut le NOMME, un autre porte sa VALEUR -- les XML d'edition archives dans la GED,
    /// « &lt;ULT LIBELLE="Date Naissance" VALEUR="…"/&gt; » (sonde RIG_DEV du 2026-11-29 : 73 598 champs dans 257 XML). Le nom du
    /// champ est garde (c'est le schema du document, pas une personne) ; sa valeur prend la regle de CE nom
    /// (<see cref="PourXmlDocument"/>) : une date de naissance est remplacee, une date d'evenement gardee.
    /// fix-ok: sonde RIG_DEV du 2026-11-29 -- l'attribut « VALEUR » ne disant rien, une date y etait gardee : les champs « Date
    /// Naissance » (72), « date naissance dirigeant » (31), « date naissance » (16) passaient en clair ; vu rouge au banc.
    /// </summary>
    public static bool NommeUnChamp(string attribut) => attribut.ToUpperInvariant() is "LIBELLE" or "NOM" or "NAME" or "CHAMP";

    /// <inheritdoc cref="NommeUnChamp"/>
    public static bool ValeurDUnChamp(string attribut) => attribut.ToUpperInvariant() is "VALEUR" or "VALUE";

    /// <summary>Les segments d'un nom d'element qui disent la FORME d'une valeur de document, pas une personne : dates et heures
    /// (dateHeureCommande), compteurs (nbExemplaires, nbDocumentsTotal), pays et devise (codes, gardes aussi dans les tables),
    /// version et famille d'un flux.</summary>
    private static readonly HashSet<string> FormesDeDocument = new(StringComparer.OrdinalIgnoreCase)
    {
        "DATE", "HEURE", "NB", "NOMBRE", "QUANTITE", "PAYS", "DEVISE", "VERSION", "FAMILLE",
    };

    /// <summary>Une date (2025-11-12, 2025-11-12T10:42:00.000+01:00, 12/11/2025), une heure (10:42, 10:42:00) ou un booleen.</summary>
    [GeneratedRegex(@"^(?:\d{4}-\d{2}-\d{2}(?:[T ]\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?)?(?:Z|[+-]\d{2}:?\d{2})?|\d{2}/\d{2}/\d{4}|\d{2}:\d{2}(?::\d{2})?|(?i:true|false))$")]
    private static partial Regex DateOuBooleen();

    /// <summary>
    /// Les colonnes que le nom designe comme personnelles mais qu'un segment technique ou le catalogue garde : le
    /// rapport les liste « a relire ». Une colonne qui n'est pas du texte (cle entiere, indicateur, date) ne porte pas
    /// de nom : elle n'y est pas -- sauf un telephone range dans un nombre, que les regles de texte ne touchent pas.
    /// </summary>
    public string? Suspicion(string table, string colonne, string typeSql, int longueur = -1)
    {
        if (_remplacements.ContainsKey((table, colonne))) return null;
        // Un binaire GARDE est toujours a relire : la regle le croit technique (cle, empreinte), le controle le verifie.
        if (EstBinaire(typeSql))
            return Pour(table, colonne, typeSql, longueur) is { Anonymise: false } garde ? $"binaire GARDÉ : {garde.Origine}" : null;
        if (_parLesCles.ContainsKey((table, colonne)) || _libelles.ContainsKey((table, colonne))) return null;
        var nom = Lire(colonne);
        if (_explicites.TryGetValue((table, colonne), out var r))
            return r.Traitement == Traitement.Garder && nom.Marqueur is { } m ? $"segment « {m} », gardee par le catalogue : {r.Origine}" : null;
        if (nom.Marqueur is null || ParLeNom(colonne, typeSql).Anonymise) return null;
        if (!EstTexte(typeSql) && typeSql != "xml")
            return Personnels[nom.Marqueur] == Traitement.Telephone && EstNombre(typeSql)
                ? $"telephone « {nom.Marqueur} » dans une colonne {typeSql} : gardee" : null;
        return nom.Technique is { } technique ? $"segment personnel « {nom.Marqueur} » mais segment technique « {technique} » : gardee" : null;
    }

    /// <summary>Le segment personnel du nom d'une colonne (« PRENOMS », « ETAT_CIVIL »), ou null.</summary>
    public static string? Marqueur(string colonne) => Lire(colonne).Marqueur;

    /// <summary>Le nom de la colonne designe le NOM d'une personne (JUG_NOM, PRT_DESIGNATION, UTLST_LOGIN, ENCMT_DESIGNATION_PAYEUR) --
    /// pas une adresse, une date, un texte libre : ce qu'une colonne « abrege » ou « client » recopie (ControleCopie.MesurerNomsGardesAsync).</summary>
    public static bool NommeUnePersonne(string colonne) => Lire(colonne).Marqueur is { } m && NomsDePersonne.Contains(m);

    /// <summary>Le nom de la colonne designe une COORDONNEE ou une IDENTITE de personne (prenom, adresse, courriel, telephone,
    /// naissance, compte) : une table qui en traite une decrit des personnes (JUGE, EXPERT, CREANCIER) ; une table de categories,
    /// de communes ou de modeles, qui n'a qu'un « NOM », non.</summary>
    public static bool DecritUnePersonne(string colonne) => Lire(colonne).Marqueur is { } m && CoordonneesDePersonne.Contains(m);

    /// <summary>Le nom de la colonne a un segment technique (CODE, TYPE, ECRAN…) : un code ou un libelle d'ecran que les ecrans
    /// lisent, garde tel quel (CA03).</summary>
    public static bool EstUnCode(string colonne) => Segments(colonne).Any(Techniques.Contains);

    private static readonly HashSet<string> NomsDePersonne = new(StringComparer.OrdinalIgnoreCase)
    {
        "NOM", "NOMS", "PRENOM", "PRENOMS", "PATRONYME", "SURNOM", "PSEUDONYME", "PSEUDO", "DESIGNATION", "DENOMINATION",
        "ENSEIGNE", "LOGIN", "PAYEUR", "DESTINATAIRE", "EXPEDITEUR", "SIGNATAIRE", "CONJOINT", "INITIALES", "ETAT_CIVIL",
    };

    private static readonly HashSet<string> CoordonneesDePersonne = new(StringComparer.OrdinalIgnoreCase)
    {
        "PRENOM", "PRENOMS", "PATRONYME", "ETAT_CIVIL", "CONJOINT", "ADRESSE", "VOIE", "RUE", "MAIL", "EMAIL", "COURRIEL", "MEL",
        "MAILS", "TEL", "TELEPHONE", "PORTABLE", "FAX", "MOBILE", "GSM", "TELECOPIE", "NAISSANCE", "NAISS", "NAIS", "LOGIN",
        "IBAN", "BIC", "RIB",
    };

    /// <summary>
    /// LES NOMS QU'UN LIBELLE CITE APRES UN TITRE (traitement <see cref="Traitement.Libelle"/>). Mesure RIG_DEV du 2026-12-01 : des
    /// libelles de tables de reference nomment des mandataires -- TYPE_CLASSEMENT (16 libelles « cloture Me … », « contestation
    /// SCP … »), CODE_MENTION (« jugement remplacant Me … par Me … »), CODE_EVE_PRO.R_CODEEVEPRO_MASQUE_NARRATIF (« Me Prenom
    /// NOM ») ; les autres titres de ces tables ne citent personne (« Maitre [Libre] », « Scp d'avocats », « gerant SELARL »).
    /// Un nom = un ou plusieurs mots a MAJUSCULE initiale (« Bruno SAPIN », « GUYON-DAVAL ») juste apres le titre ; un mot en
    /// minuscule, un crochet ou une ponctuation l'arrete.
    /// fix-ok: sonde RIG_DEV du 2026-12-01 -- les libelles des tables de reference (copiees en entier dans la copie de dev) etaient
    /// GARDES (« nom sans segment personnel », ou segment technique ECRAN/EDIT) : 16 libelles de TYPE_CLASSEMENT citaient un
    /// mandataire en clair ; et JUGE.JUG_ABREGE, sans segment personnel, recopiait JUG_NOM sur 816 juges sur 1 014.
    /// </summary>
    public static IEnumerable<(int Debut, int Longueur)> NomsCites(string libelle)
        => NomApresTitre().Matches(libelle).Select(m => (m.Groups["nom"].Index, m.Groups["nom"].Length));

    /// <summary>Les titres qui precedent un nom de personne dans un libelle, tels qu'ecrits (sensibles a la casse).</summary>
    public static readonly string[] TitresDeNom = ["Me", "ME", "Maître", "Maitre", "MAÎTRE", "MAITRE", "SCP", "MJ", "SELARL", "SELAS", "SELAFA"];

    /// <summary>Les majuscules qui ouvrent un nom (A-Z et les majuscules accentuees du francais).</summary>
    public const string MajusculesDeNom = "ABCDEFGHIJKLMNOPQRSTUVWXYZÀÂÄÇÉÈÊËÎÏÔÖÙÛÜŸ";

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:Me|ME|Ma[iî]tre|MA[IÎ]TRE|SCP|MJ|SELARL|SELAS|SELAFA)[ \t]+(?<nom>\p{Lu}[\p{L}\p{N}'’]*(?:(?:-|[ \t]+)\p{Lu}[\p{L}\p{N}'’]*)*)")]
    private static partial Regex NomApresTitre();

    private static Regle Compatible(Regle r, string typeSql)
    {
        var texte = EstTexte(typeSql);
        return r.Traitement switch
        {
            Traitement.Garder => r,
            Traitement.Vider => r,
            Traitement.Document when EstBinaire(typeSql) => r,
            Traitement.Document => Garde(r, typeSql),
            // Une regle de texte (nom, adresse, champ libre) sur un binaire : le binaire porte ce texte, c'est un document.
            _ when EstBinaire(typeSql) => r with { Traitement = Traitement.Document, Origine = $"{r.Origine} -- colonne binaire : document fictif" },
            Traitement.Xml when typeSql == "xml" => r,
            Traitement.Xml => texte ? r with { Traitement = Traitement.Mots } : Garde(r, typeSql),
            Traitement.DateNaissance when EstDate(typeSql) || texte => r,
            _ when texte => r,
            _ when typeSql == "xml" => r with { Traitement = Traitement.Xml },
            _ => Garde(r, typeSql),
        };
    }

    private static Regle Garde(Regle r, string typeSql)
        => new(Traitement.Garder, $"{r.Origine} -- non applicable au type {typeSql} : gardee");

    public static bool EstTexte(string t) => t is "varchar" or "nvarchar" or "char" or "nchar" or "text" or "ntext" or "sysname";
    /// <summary>Un binaire (rowversion/timestamp a part : un compteur de version, recopie, voir Copie.cs).</summary>
    public static bool EstBinaire(string t) => t is "binary" or "varbinary" or "image";
    public static bool EstDate(string t) => t is "datetime" or "datetime2" or "smalldatetime" or "date" or "datetimeoffset";
    private static bool EstNombre(string t) => t is "bigint" or "int" or "decimal" or "numeric" or "float" or "real" or "money";

    // ------------------------------------------------------------------ par le nom

    private static readonly HashSet<string> Techniques = new(StringComparer.OrdinalIgnoreCase)
    {
        "LOGIQUE", "FICHIER", "FICHIERS", "TABLE", "ROLE", "PROC", "PROCEDURE", "CHAMP", "COLONNE", "MODELE",
        "MAQUETTE", "SERVEUR", "IMPRIMANTE", "REPERTOIRE", "CHEMIN", "TYPE", "CODE", "FORMAT", "CLE", "ETAT",
        "STATUT", "NATURE", "CATEGORIE", "PARAMETRE", "SCHEMA", "INDEX", "VUE", "BASE", "DOMAINE", "CLASSE",
        "MENU", "ECRAN", "ONGLET", "BOUTON", "REQUETE", "SQL", "ID", "DLL", "EXE",
    };

    private static readonly Dictionary<string, Traitement> Personnels = new(StringComparer.OrdinalIgnoreCase)
    {
        // Les secrets : vides, jamais permutes (une valeur derivee d'un mot de passe reste un risque).
        ["PASSWORD"] = Traitement.Vider, ["MDP"] = Traitement.Vider, ["PWD"] = Traitement.Vider,
        ["PASSE"] = Traitement.Vider, ["SECRET"] = Traitement.Vider,
        ["MAIL"] = Traitement.Courriel, ["EMAIL"] = Traitement.Courriel, ["COURRIEL"] = Traitement.Courriel,
        ["MEL"] = Traitement.Courriel, ["MAILS"] = Traitement.Courriel,
        ["TEL"] = Traitement.Telephone, ["TELEPHONE"] = Traitement.Telephone, ["PORTABLE"] = Traitement.Telephone,
        ["FAX"] = Traitement.Telephone, ["MOBILE"] = Traitement.Telephone, ["GSM"] = Traitement.Telephone,
        ["TELECOPIE"] = Traitement.Telephone,
        ["NAISSANCE"] = Traitement.DateNaissance, ["NAISS"] = Traitement.DateNaissance, ["NAIS"] = Traitement.DateNaissance,
        ["NOM"] = Traitement.Mots, ["NOMS"] = Traitement.Mots, ["PRENOM"] = Traitement.Mots, ["PRENOMS"] = Traitement.Mots,
        ["ETAT_CIVIL"] = Traitement.Mots, // un compose (voir Composes) : jamais un segment seul
        ["PATRONYME"] = Traitement.Mots, ["SURNOM"] = Traitement.Mots, ["PSEUDONYME"] = Traitement.Mots,
        ["PSEUDO"] = Traitement.Mots, ["DESIGNATION"] = Traitement.Mots, ["DENOMINATION"] = Traitement.Mots,
        ["ENSEIGNE"] = Traitement.Mots, ["ADRESSE"] = Traitement.Mots, ["VOIE"] = Traitement.Mots,
        ["RUE"] = Traitement.Mots, ["LIEU"] = Traitement.Mots, ["LOGIN"] = Traitement.Mots,
        ["PAYEUR"] = Traitement.Mots, ["DESTINATAIRE"] = Traitement.Mots, ["EXPEDITEUR"] = Traitement.Mots,
        ["SIGNATAIRE"] = Traitement.Mots, ["CONJOINT"] = Traitement.Mots, ["INITIALES"] = Traitement.Mots,
        ["ALATTENTION"] = Traitement.Mots, ["ATTENTION"] = Traitement.Mots, ["IBAN"] = Traitement.Mots,
        ["BIC"] = Traitement.Mots, ["RIB"] = Traitement.Mots,
        // Les champs libres (SOC-021 CA04) : remplaces mot a mot, leur volume reste.
        ["COMMENTAIRE"] = Traitement.Mots, ["COMMENTAIRES"] = Traitement.Mots, ["NOTE"] = Traitement.Mots,
        ["NOTES"] = Traitement.Mots, ["OBSERVATION"] = Traitement.Mots, ["OBSERVATIONS"] = Traitement.Mots,
        ["TEXTE"] = Traitement.Mots, ["LIBRE"] = Traitement.Mots, ["MESSAGE"] = Traitement.Mots,
        ["CORPS"] = Traitement.Mots, ["BLOC"] = Traitement.Mots, ["REMARQUE"] = Traitement.Mots,
        ["REMARQUES"] = Traitement.Mots,
    };

    /// <summary>
    /// LES COMPOSES : deux segments qui, ensemble, designent une personne alors que l'un d'eux, seul, serait technique.
    /// Le segment technique d'un compose ne leve plus rien ; un compose sans autre segment personnel en est un.
    /// fix-ok: refus du chef (2026-11-21), mesure sur RIG_DEV par la porte de lecture (empreintes) -- « ETAT » levait
    /// CSRJD/INSPP/BENEF/RPPM/BDCRCX_PRENOMS_ETAT_CIVIL (80 a 96 % de valeurs a prenom) ; « STATUT » levait
    /// INSPM_DENOMINATION_STATUT (61 % de noms) ; « DOMAINE » levait ETBLS_NOM_DOMAINE (sites des etablissements) ;
    /// « IMPRIMANTE » levait GPIMP_NOM_IMPRIMANTE (4 noms d'imprimantes sur 26 sont des noms d'agents).
    /// </summary>
    private static readonly (string Avant, string Apres, string Sens)[] Composes =
    [
        ("ETAT", "CIVIL", "l'etat civil d'une personne"),
        ("DENOMINATION", "STATUT", "denomination statutaire d'une societe"),
        ("NOM", "DOMAINE", "nom de domaine internet (le nom de la societe s'y lit)"),
        ("NOM", "IMPRIMANTE", "nom d'une imprimante (souvent celui de l'agent qui s'en sert)"),
    ];

    /// <summary>Ce que dit le nom d'une colonne : son segment personnel, le segment technique qui le leve, et si c'est
    /// un nom de fichier (segment « FICHIER » a cote d'un segment de nom).</summary>
    private readonly record struct LectureNom(string? Marqueur, string? Technique, bool NomDeFichier, string? Compose);

    private static LectureNom Lire(string colonne)
    {
        var s = Segments(colonne);
        // Les composes presents, par la position de leur premier segment.
        var debuts = Enumerable.Range(0, Math.Max(0, s.Length - 1))
            .SelectMany(i => Composes.Where(k => s[i] == k.Avant && s[i + 1] == k.Apres).Select(k => (i, Nom: $"{k.Avant}_{k.Apres}", k.Sens))).ToList();
        bool DansCompose(int i) => debuts.Any(d => d.i == i || d.i == i - 1);
        var marqueur = s.FirstOrDefault(Personnels.ContainsKey) ?? debuts.Select(d => d.Nom).FirstOrDefault(Personnels.ContainsKey);
        var compose = debuts.Select(d => $"{d.Nom} : {d.Sens}").FirstOrDefault();
        var fichier = marqueur is not null && Personnels[marqueur] == Traitement.Mots && s.Any(x => x is "FICHIER" or "FICHIERS");
        var technique = Enumerable.Range(0, s.Length).Where(i => Techniques.Contains(s[i]) && !DansCompose(i) && !(fichier && s[i] is "FICHIER" or "FICHIERS"))
            .Select(i => s[i]).FirstOrDefault();
        return new LectureNom(marqueur, technique, fichier, compose);
    }

    /// <summary>
    /// Les segments d'un binaire TECHNIQUE (empreinte, cle, signature de chaine, identifiant), qui ne porte pas de personne --
    /// a condition que sa taille declaree soit bornee : une IMAGE de signature manuscrite, en varbinary(max) ou image, est un
    /// document. Regle du chef (lot 18, 2026-11-22) ; aucun binaire de RIG_DEV ne la remplit (12 colonnes, toutes documents).
    /// </summary>
    private static readonly HashSet<string> BinairesTechniques = new(StringComparer.OrdinalIgnoreCase)
    {
        "EMPREINTE", "HASH", "HACHAGE", "CHECKSUM", "CLE", "KEY", "SEL", "SALT", "SIGN", "SIGNATURE", "JETON", "TOKEN",
        "ID", "GUID", "UUID", "VERSION", "ROWVERSION", "IV", "NONCE",
    };

    private static Regle Binaire(string colonne, string typeSql, int longueur)
    {
        var technique = Segments(colonne).FirstOrDefault(BinairesTechniques.Contains);
        var bornee = typeSql != "image" && longueur > 0;
        if (technique is not null && bornee)
            return new Regle(Traitement.Garder, $"binaire technique : segment « {technique} », taille bornee ({longueur} octets) -- empreinte, cle ou signature de chaine, ne porte pas de personne");
        return new Regle(Traitement.Document,
            "binaire : document ou contenu qui peut porter une personne -- document fictif du meme format, a la meme taille" +
            (technique is null ? "" : $" (segment « {technique} », mais taille non bornee : un document)"));
    }

    private static Regle ParLeNom(string colonne, string typeSql, int longueur = -1)
    {
        if (EstBinaire(typeSql)) return Binaire(colonne, typeSql, longueur);
        if (typeSql == "xml") return new Regle(Traitement.Xml, "colonne XML : chaque valeur par le nom de son attribut ou element");
        var nom = Lire(colonne);
        if (nom.Marqueur is not { } marqueur) return new Regle(Traitement.Garder, "nom sans segment personnel");
        var t = Personnels[marqueur];
        // Un secret (PWD, MDP…) n'est jamais leve : INFO_GREFFE.PWD_SQL est un mot de passe, pas un mot de la langue SQL.
        if (t == Traitement.Vider) return new Regle(t, $"nom de colonne : secret « {marqueur} », vide quel que soit le reste du nom");
        if (nom.NomDeFichier)
            return new Regle(Traitement.Fichier, $"nom de fichier : segments « {marqueur} » et « FICHIER » (mesure RIG_DEV : 7 colonnes sur 38 portent des noms ; toutes traitees, extension gardee)");
        if (nom.Technique is { } technique)
            return new Regle(Traitement.Garder, $"segment « {marqueur} » leve par le segment technique « {technique} » (a relire)");
        if (t == Traitement.DateNaissance && !EstDate(typeSql)) t = Traitement.Mots;
        return new Regle(t, $"nom de colonne : segment « {marqueur} »{(nom.Compose is { } k ? $" (compose « {k} »)" : "")} (a relire)");
    }

    /// <summary>« DRGPP_NOM_USAGE » -> DRGPP, NOM, USAGE ; « NomUsage » (XML) -> NOM, USAGE.</summary>
    public static string[] Segments(string nom)
        => [.. Decoupe().Split(nom).Where(s => s.Length > 0).Select(s => s.ToUpperInvariant())];

    [GeneratedRegex(@"[_\W]+|(?<=\p{Ll})(?=\p{Lu})")]
    private static partial Regex Decoupe();

    // ------------------------------------------------------------------ le catalogue

    private void Ajouter(string table, Traitement t, string raison, params string[] colonnes)
    {
        foreach (var c in colonnes) _explicites[(table, c)] = new Regle(t, "catalogue : " + raison);
    }

    private void Remplir()
    {
        // CLIENT (D:\RigApplication\...\Tables\CLIENT.sql:4-5,20-22,33) : nom, prenom, courriel, telephones, naissance.
        Ajouter("CLIENT", Traitement.Mots, "nom du client", "CLIEN_NOM", "CLIEN_PRENOM", "CLIEN_ABREGE");
        Ajouter("CLIENT", Traitement.Courriel, "courriel du client", "CLIEN_EMAIL");
        Ajouter("CLIENT", Traitement.Telephone, "telephone du client", "CLIEN_TELEPHONE", "CLIEN_TELEPHONE_PORTABLE", "CLIEN_FAX");
        Ajouter("CLIENT", Traitement.DateNaissance, "date de naissance du client", "CLIEN_DATE_NAISSANCE");
        Ajouter("CLIENT", Traitement.Mots, "champ libre (CA04)", "CLIEN_BLOC_NOTES");
        Ajouter("CLIENT", Traitement.Vider, "mot de passe du compte web", "CLIEN_MDP");
        Ajouter("CLIENT", Traitement.Garder, "numero (CA03)", "CLIEN_SIREN", "CLIEN_NUMERO_COMPTE", "CLIEN_COMPTE_COLLECTIF");

        // UTILISATEUR (UTILISATEUR.sql:10-11) : les agents.
        Ajouter("UTILISATEUR", Traitement.Mots, "nom de l'agent", "UTLST_NOM", "UTLST_PRENOM", "UTLST_ABREGE", "UTLST_INITIALES", "UTLST_LOGIN");
        Ajouter("UTILISATEUR", Traitement.Telephone, "telephone de l'agent", "UTLST_TEL_DIRECT");
        Ajouter("UTILISATEUR", Traitement.Mots, "champ libre (CA04)", "UTLST_TEXTE_DISPONIBILITE");
        Ajouter("UTILISATEUR", Traitement.Vider, "mot de passe", "UTLST_PASSWORD");

        // AUDIT (AUDIT.sql:8-9) : la ligne entiere avant et apres, en XML (un attribut par colonne).
        _explicites[("AUDIT", "AUDIT_XML")] = new Regle(Traitement.Xml, "catalogue : ligne journalisee (CA04), regle de chaque colonne", "AUDIT_TABLE");
        _explicites[("AUDIT", "AUDIT_XML_NEW")] = new Regle(Traitement.Xml, "catalogue : ligne journalisee (CA04), regle de chaque colonne", "AUDIT_TABLE");
        Ajouter("AUDIT", Traitement.Mots, "champ libre (CA04) : texte de la modification", "AUDIT_FULL_TEXT_MODIF");
        Ajouter("AUDIT", Traitement.Mots, "compte de l'agent (memes mots que UTLST_LOGIN)", "AUDIT_LOGIN");
        Ajouter("AUDIT", Traitement.Garder, "table et numero de la fiche (CA03)", "AUDIT_TABLE", "AUDIT_ID_TABLE");

        // EMAIL_ENVOI_TRACE (RIG_Send_Email\SQL\EMAIL_ENVOI_TRACE.sql:14-18) : trace des courriels.
        Ajouter("EMAIL_ENVOI_TRACE", Traitement.Courriel, "adresses de la trace (CA04)",
            "EMTRC_FROM", "EMTRC_TO", "EMTRC_BCC", "EMTRC_REPLY", "EMTRC_COMMAND_LINE");
        Ajouter("EMAIL_ENVOI_TRACE", Traitement.Mots, "champ libre de la trace (CA04)",
            "EMTRC_SUJET", "EMTRC_PIECES", "EMTRC_URLS", "EMTRC_ERREUR_MESSAGE", "EMTRC_STACKTRACE", "EMTRC_UTILISATEUR_WINDOWS");

        // EMAIL_ENVOYE : les courriels envoyes (objet, corps, adresses).
        Ajouter("EMAIL_ENVOYE", Traitement.Courriel, "adresses du courriel (CA04)", "EMAILENV_FROM", "EMAILENV_REPLY", "EMAILENV_COPY_TO", "EMAILENV_TO");
        Ajouter("EMAIL_ENVOYE", Traitement.Mots, "champ libre du courriel (CA04)", "EMAILENV_SUJET", "EMAILENV_CORPS");

        // ADRESSE_BASE : numero et voie remplaces ; commune, code postal, pays gardes (routage et
        // geographie des tests : seuls, ils ne designent personne).
        Ajouter("ADRESSE_BASE", Traitement.Mots, "adresse",
            "ADRBS_NUM_VOIE", "ADRBS_NOM_VOIE", "ADRBS_PRE_ADRESSE", "ADRBS_SUITE_ADRESSE", "ADRBS_BOITE_POSTALE",
            "ADRBS_LIEU_RATTACHE", "ADRBS_VALEUR_SPECIAL");
        Ajouter("ADRESSE_BASE", Traitement.Garder, "code ou commune : seul, il ne designe personne",
            "ADRBS_COMPLEMENT_NO", "ADRBS_TYPE_VOIE", "ADRBS_CODE_POSTAL", "ADRBS_LOCALITE_POSTALE", "ADRBS_PAYS",
            "ADRBS_CODE_ROUTAGE", "ADRBS_CEDEX", "ADRBS_DIVISION_TERRIT", "ADRBS_CODE_INSEE", "ADRBS_TYPE_SPECIAL");

        // PARTIE : les parties des affaires judiciaires.
        Ajouter("PARTIE", Traitement.Mots, "nom de la partie", "PRT_NOM", "PRT_DESIGNATION", "PRT_ABREGE", "PRT_REFERENCES");
        Ajouter("PARTIE", Traitement.DateNaissance, "date de naissance de la partie", "PRT_DATE_NAISSANCE");
        Ajouter("PARTIE", Traitement.Courriel, "courriel de la partie", "PRT_ADRESSE_MAIL");
        Ajouter("PARTIE", Traitement.Telephone, "telephone de la partie", "PRT_TELEPHONE", "PRT_FAX", "PRT_PORTABLE");
        Ajouter("PARTIE", Traitement.Mots, "champ libre (CA04)", "PRT_TEXTE_ASSISTANCE", "PRT_TEXTE_ESQUALITE", "PRT_TEXTE_COMPLEMENTAIRE");
        Ajouter("PARTIE", Traitement.Garder, "numero (CA03)", "PRT_SIREN", "PRT_NUMERO_SOURCE", "PRT_AIDE_JURIDIC_NUM");

        // DIRIGEANT_PP : les dirigeants personnes physiques (publies au registre : anonymises aussi, notes de SOC-021).
        Ajouter("DIRIGEANT_PP", Traitement.Mots, "nom du dirigeant",
            "DRGPP_PATRONYME", "DRGPP_PRENOMS_ETAT_CIVIL", "DRGPP_NOM_USAGE", "DRGPP_PRENOM_USAGE", "DRGPP_NOM_CONJOINT",
            "DRGPP_PSEUDONYME", "DRGPP_PRENOM_PSEUDO", "DRGPP_SURNOM", "DRGPP_LIEU_NAISSANCE", "DRGPP_DATE_NAISSANCE_NC",
            "DRGPP_NUM_PIECE_IDENT");
        Ajouter("DIRIGEANT_PP", Traitement.DateNaissance, "date de naissance du dirigeant", "DRGPP_DATE_NAISSANCE");
        Ajouter("DIRIGEANT_PP", Traitement.Mots, "champ libre (CA04)", "DRGPP_TEXTE_RPPP");
        Ajouter("DIRIGEANT_PP", Traitement.Garder, "numero (CA03)", "DRGPP_NUM_SIREN", "DRGPP_NUM_GESTION");
        Ajouter("DIRIGEANT_PP", Traitement.Garder, "code du departement ou de l'arrondissement : seul, il ne designe personne",
            "DRGPP_DEPARTEMENT_NAISS", "DRGPP_ARROND_NAISSANCE");

        // FACTURE : le client recopie sur la facture (la facture est signee : CA05).
        Ajouter("FACTURE", Traitement.Mots, "client recopie sur la facture",
            "FACTU_DESIGNATION_FACTURATION", "FACTU_LIGNE_ADRESSE_FACTURATION", "FACTU_SUITE_ADRESSE_FACTURATION",
            "FACTU_ALATTENTION", "FACTU_REFERENCES_CLIENT", "FACTU_COMMENTAIRE");
        Ajouter("FACTURE", Traitement.Garder, "numero, commune ou pays (CA03)",
            "FACTU_NUMERO_FACTURE", "FACTU_NUM_DEMANDE", "FACTU_CODE_POSTAL_FACTURATION", "FACTU_LOCALITE_POSTALE_FACTURATION",
            "FACTU_PAYS_FACTURATION", "FACTU_CLIEN_SIREN", "FACTU_CLIEN_TVA_INTRA", "FACTU_CLIEN_SIRET", "FACTU_NUMERO_GED_DONNEES_XML");
        Ajouter("FACTURE", Traitement.Garder, "signature gardee telle quelle : elle ne vaut plus (CA05)", "FACTU_SIGN_ELEC");

        // ENCAISSEMENT : le payeur (le reglement est signe : CA05).
        Ajouter("ENCAISSEMENT", Traitement.Mots, "payeur", "ENCMT_DESIGNATION_PAYEUR", "ENCMT_COMMENTAIRE");
        Ajouter("ENCAISSEMENT", Traitement.Garder, "banque ou compte du greffe : pas une personne",
            "ENCMT_DESIGNATION_BANQUE", "ENCMT_COMPTE_BANCAIRE_REMIS");
        Ajouter("ENCAISSEMENT", Traitement.Garder, "numero (CA03)", "ENCMT_NUMERO_TITRE", "ENCMT_GUID", "ENCMT_EXT_ID");
        Ajouter("ENCAISSEMENT", Traitement.Garder, "signature gardee telle quelle : elle ne vaut plus (CA05)", "ENCMT_SIGN_ELEC");

        // IMPRIMANTE_EDITION : son « nom logique » est le nom de l'imprimante, celui de GROUPE_IMPRESSION.GPIMP_NOM_IMPRIMANTE
        // et TAG_POSTSCRIPT.TAGPS_NOM_IMPRIMANTE (compose NOM_IMPRIMANTE) : meme regle, le meme faux nom des trois cotes.
        // Mesure RIG_DEV (2026-11-21) : 4 imprimantes sur 26 portent le nom d'un agent.
        Ajouter("IMPRIMANTE_EDITION", Traitement.Mots, "nom de l'imprimante (comme NOM_IMPRIMANTE)", "IMPED_NOM_LOGIQUE");

        // LES COLONNES QUI RECOPIENT UN NOM (lot 10, 2026-12-01). Sans segment personnel, elles etaient gardees : la copie de dev montrait
        // le nom en clair (JUG_ABREGE, vu au lot 7). Mesure ControleCopie.MesurerNomsGardesAsync sur RIG_DEV entier : part des lignes
        // remplies qui recopient le nom traite de leur ligne (egal, ou son debut). Meme regle que ce nom : une valeur egale prend le
        // MEME faux nom des deux cotes (le juge s'appelle pareil dans JUG_NOM et JUG_ABREGE, comme CLIEN_ABREGE et UTLST_ABREGE).
        // fix-ok: sonde RIG_DEV du 2026-12-01 -- ces colonnes n'avaient aucun segment personnel ; JUG_ABREGE = JUG_NOM sur 816 juges sur 1 014.
        Ajouter("JUGE", Traitement.Mots, "abrege du juge : recopie JUG_NOM (RIG_DEV : 85 % des lignes, 823 noms)", "JUG_ABREGE");
        Ajouter("PARQUETIER", Traitement.Mots, "abrege du parquetier : recopie PRQTR_NOM (RIG_DEV : 91 %)", "PRQTR_ABREGE");
        Ajouter("EXPERT", Traitement.Mots, "abrege de l'expert : recopie EXPRT_NOM (RIG_DEV : 52 %, 220 noms)", "EXPRT_ABREGE");
        Ajouter("MANDATAIRE", Traitement.Mots, "abrege du mandataire : recopie MNDTR_NOM ou son debut (RIG_DEV : 41 %)", "MNDTR_ABREGE");
        Ajouter("MANDATAIRE_PC", Traitement.Mots, "abrege du mandataire de la PC : recopie MNDPC_NOM (RIG_DEV : 40 %, 340 noms)", "MNDPC_ABREGE");
        Ajouter("GREFFIER_ASSERMENTE", Traitement.Mots, "abrege du greffier : recopie GRASS_NOM (RIG_DEV : 8 sur 22)", "GRASS_ABREGE");
        Ajouter("CREANCIER", Traitement.Mots, "abrege du creancier : recopie CREND_NOM (RIG_DEV : 33 %)", "CREND_ABREGE");
        Ajouter("CREANCIER_REPERTO", Traitement.Mots, "abrege du creancier : recopie CRRPR_NOM (RIG_DEV : 39 %)", "CRRPR_ABREGE");
        Ajouter("EDI_IM_CREANCIER", Traitement.Mots, "creancier importe : recopie IMCRN_NOM (RIG_DEV : abrege 100 %, groupe 34 %)", "IMCRN_ABREGE", "IMCRN_GROUPE_APPARTENANCE");
        Ajouter("INTERVENANT_PC_REPER", Traitement.Mots, "abrege de l'intervenant : recopie INTRPR_NOM (RIG_DEV : 3 sur 3)", "INTRPR_ABREGE");
        Ajouter("REPERTORIE", Traitement.Mots, "abrege de la partie du repertoire : recopie PRTRP_DESIGNATION (RIG_DEV : 26 %)", "PRTRP_ABREGE");
        Ajouter("ENCAISSEMENT_RECUS_REJETES", Traitement.Mots, "client du reglement rejete : recopie ENCRR_DESIGNATION_PAYEUR (RIG_DEV : 77 %)", "ENCRR_CLIENT");
        Ajouter("DEMAT_PAIEMENT", Traitement.Mots, "compte du client qui paie en ligne, tire de son nom (RIG_DEV : 48 % recopient DMTPMT_NOM_PAYEUR)", "DMTPMT_CLIENT_COMPTE");
        Ajouter("ENTREPRISE", Traitement.Mots, "complement de designation : recopie ENTRP_DESIGNATION (RIG_DEV : 31 %)", "ENTRP_COMPLEMENT_DESIGN");
        Ajouter("REPRESENTANT_PM", Traitement.Mots, "titre de sejour (piece d'identite ; RIG_DEV : 5 sur 6 portent les prenoms)", "RPPM_TITRE_SEJOUR");
        Ajouter("SURVEILLANCE_DEPOSITAIRE", Traitement.Mots, "« a l'intention de » : une personne (RIG_DEV : 1 222 noms, 6 % egaux a SVDPT_NOM)", "SVDPT_INTENTION");
    }

    /// <summary>Les colonnes que le catalogue nomme (le banc verifie que chaque table de la story y est).</summary>
    public IEnumerable<(string Table, string Colonne, Regle Regle)> Explicites
        => _explicites.Select(e => (e.Key.Table, e.Key.Colonne, e.Value));

    private sealed class ComparateurCle : IEqualityComparer<(string Table, string Colonne)>
    {
        public bool Equals((string Table, string Colonne) a, (string Table, string Colonne) b)
            => string.Equals(a.Table, b.Table, StringComparison.OrdinalIgnoreCase)
               && string.Equals(a.Colonne, b.Colonne, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string Table, string Colonne) c)
            => HashCode.Combine(c.Table.ToUpperInvariant(), c.Colonne.ToUpperInvariant());
    }
}
