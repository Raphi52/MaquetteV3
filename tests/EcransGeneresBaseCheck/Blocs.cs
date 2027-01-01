using System.IO;
using System.Text.RegularExpressions;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;

// La lecture des jeux .gestes et .recherches de tests/EcransGeneresBaseCheck/Jeux/ (format : en-tete de Program.cs, 6).
// Fichier PARTAGE (28/11/2026) : EcransGeneresBaseCheck joue tous les blocs, tests/ParcoursCompletCheck rejoue le premier
// geste fait de chaque ecran du menu par le pont. Un seul analyseur, pour que les deux bancs lisent les memes jeux de la
// meme facon (il vivait au bas de Program.cs).

/// <summary>Un bloc d'un jeu .gestes ou .recherches (format : en-tete de Program.cs, 6).</summary>
sealed class Bloc
{
    public GesteEcran? Geste { get; set; }
    public string? Resultat { get; set; }
    public string? Message { get; set; }
    /// <summary>« contient: » (lot 10 du plan-0b5d53ce) : des morceaux que le message doit porter, quand le message entier ne se fige pas
    /// (un numero de demande date du jour).</summary>
    public List<string> Contient { get; } = [];
    // fix-ok: extension, pas un correctif (lot 18, plan-0b5d53ce, 04/12/2026) -- cause mesuree : le recapitulatif SDBE est un fichier rendu au poste
    // dont le NOM porte l'horodatage ; « fichier: » (nom exact) ne peut pas le prouver, et le banc n'avait aucune clé pour son contenu.
    /// <summary>« fichier-contient: » (lot 18 du plan-0b5d53ce) : un morceau que le fichier rendu au poste porte (son contenu, RTF compris), le nom
    /// commence par « Injonctions traitées le » -- un nom date du jour ne se fige pas. Repetable.</summary>
    public List<string> FichierContient { get; } = [];
    /// <summary>« flux-liste-contient: » (lot 18 du plan-0b5d53ce, 04/12/2026) : un morceau que le XML de la derniere liste SRBE rangee en GED porte
    /// (EditionsV2.XmlListeAspose, dans l'archive de EditionsV2.FluxAsync). Repetable.</summary>
    public List<string> FluxListeContient { get; } = [];
    public List<string>? Lignes { get; set; }
    public string? Fiche { get; set; }
    public List<(string Cle, string Valeur)> ValeursFiche { get; } = [];
    public List<(string Sql, string Attendu)> Controles { get; } = [];
    /// <summary>« fichier: » : le nom du fichier que le geste rend, et ses lignes attendues (non vides, sans blancs de fin).</summary>
    public string? Fichier { get; set; }
    public List<string> LignesFichier { get; } = [];
    /// <summary>« document: <nom> » (lot 18 du plan-0b5d53ce) : le document Word que le geste range en GED, rendu par l'edition (Ids[0]) ; son nom
    /// de fichier dans l'archive, et ses lignes attendues : chaque paragraphe de l'en-tete de page, puis du corps, puis chaque ligne du tableau
    /// (cellules séparées par « | »), relues par DocumentWordLu.cs.</summary>
    public string? Document { get; set; }
    public List<string> LignesDocument { get; } = [];
    public string? Agent { get; set; }
    /// <summary>« reglage: CODE = valeur » (lot 5 du plan-0b5d53ce) : un reglage du greffe (soc.Reglage) pose AVANT le geste, et garde
    /// pour les blocs suivants -- un geste qui depend d'un reglage (le refus DCA en recommande, DCA_LRAR_REFUS) et son jumeau.</summary>
    public List<(string Code, string Valeur)> Reglages { get; } = [];
    /// <summary>« erreur: » (lot 1 du plan-0b5d53ce) : les champs ou lignes que le refus met en rouge (ResultatGeste.Erreurs), dans l'ordre ;
    /// Id null pour un champ. Aucune ligne « erreur: » : les erreurs ne sont pas comparees.</summary>
    public List<(string Champ, string? Id, string Message)> Erreurs { get; } = [];
    /// <summary>« proposition: » (lot 3 du plan-0b5d53ce) : ce qu'un « Vérifier » pose dans les champs (ResultatGeste.Propositions), une ligne
    /// de valeur par entree, dans l'ordre ; aucune entree : les propositions ne sont pas comparees.</summary>
    public List<(string Cle, string Ligne)> Propositions { get; } = [];
    /// <summary>« proposition: aucune » (lot 25 du plan-0b5d53ce) : le refus ne propose RIEN (son jumeau, sans proposition attendue) ;
    /// sans cette ligne, l'absence de proposition n'est pas comparee.</summary>
    public bool PropositionsAucune { get; set; }
    /// <summary>« remplace: » (lot 21 du plan-0b5d53ce, 07/12/2026) : ce que le refus remplace dans un champ saisi (ResultatGeste.Remplacements), une
    /// ligne par entree, dans l'ordre ; « remplace: aucun » : rien n'est remplace (le jumeau).</summary>
    public List<(string Cle, string Valeur)> Remplacements { get; } = [];
    public bool RemplacementsAucun { get; set; }
    /// <summary>« ouvre: <code> = <groupe> › <id> › <nom> » (lot 19 du plan-0b5d53ce) : l'ecran que le geste fait ouvrir et sa fiche
    /// (ResultatGeste.Ouvrir, « Envoyer au VGED ») ; absent : le geste n'ouvre AUCUN ecran.</summary>
    public (string Code, string Fiche)? Ouvre { get; set; }
    /// <summary>« prealable: <PROCEDURE> › <repère> » (lot 18 du plan-9ec7f16d, 26/12/2026) : le bloc « fait » dont celui-ci lit l'écriture, désigné par un
    /// morceau de son message. EcransGeneresBaseCheck joue tous les jeux dans l'ordre et n'en a pas besoin ; ParcoursCompletCheck, qui ne joue qu'UN geste par
    /// écran, le joue d'abord. Répétable, dans l'ordre.</summary>
    public List<(string Procedure, string Repere)> Prealables { get; } = [];
    public string? Texte { get; set; }
    public Dictionary<string, string> Criteres { get; } = new(StringComparer.Ordinal);
}

/// <summary>La lecture des jeux .gestes et .recherches : des blocs separes par « --- », des lignes « cle: valeur ».</summary>
// fix-ok: extension, pas un correctif (lot 18 du plan-0b5d53ce, 05/12/2026) -- cause mesuree : le banc ne relisait pas le Word range en GED
// (aucune cle « document: » dans Cles) et ses dates ne disaient pas la date de reference des delibéres (Dates ne connaissait que J, M, A, D, F,
// et aucune forme aaaammjj pour un identifiant de geste). Les deux s'ajoutent ici ; les cles et les jetons existants ne changent pas.
/// <summary>Les reglages d'Infogreffe des serveurs qui jouent les blocs (EcransGeneresBaseCheck et ParcoursCompletCheck) : sans eux, « Annuler » une commande web ne peut pas preparer son refus.</summary>
static class ReglagesInfogreffe
{
    public static void Poser(Microsoft.Extensions.Configuration.IConfiguration reglages, string greffe)
    {
        foreach (var (cle, valeur) in new[] { ("CodeNumTransmission", "1"), ("TypeFichier", "RECOM"), ("Plateforme", "COWE"), ("Version", "1.0"), ("CodeDestinataire", "90010000"), (greffe + ":CodeClient", "9001"), (greffe + ":CodeAbonne", "9002"), (greffe + ":CodeGreffeExtelia", greffe) })
            reglages["Echanges:Infogreffe:" + cle] = valeur;
    }
}

static class Blocs
{
    private static readonly string[] Cles = ["geste:", "ids:", "valeur:", "resultat:", "message:", "lignes:", "fiche:", "controle:", "agent:", "texte:", "critere:", "fichier:",
                                             "erreur:", "verifier:", "proposition:", "remplace:", "reglage:", "contient:", "fichier-contient:", "flux-liste-contient:", "document:", "ouvre:", "prealable:"];

    /// <summary>« cle = valeur » (le premier « = » precede d'un blanc ; une valeur vide est permise).</summary>
    private static (string, string) Paire(string texte)
    {
        var i = texte.IndexOf(" =", StringComparison.Ordinal);
        return i < 0 ? (texte.Trim(), "") : (texte[..i].Trim(), texte[(i + 2)..].Trim());
    }

    public static List<Bloc> Lire(string[] lignes)
    {
        var blocs = new List<Bloc>();
        var b = new Bloc();
        string? suite = null;   // « lignes », « fiche » ou « fichier » : les lignes qui suivent leur appartiennent
        TypeGeste type = default;
        string? nom = null;
        var verifier = false;
        var ids = new List<string>();
        var valeurs = new Dictionary<string, string>(StringComparer.Ordinal);
        void Clore()
        {
            if (b.Resultat is not null) b.Geste = new GesteEcran(type, [.. ids], new Dictionary<string, string>(valeurs)) { Nom = nom, Verifier = verifier };
            if (b.Resultat is not null || b.Lignes is not null || b.Texte is not null || b.Criteres.Count > 0) blocs.Add(b);
            b = new Bloc(); suite = null; nom = null; verifier = false; ids.Clear(); valeurs.Clear();
        }
        foreach (var brute in lignes)
        {
            var l = brute.Trim();
            if (l.Length == 0 || l.StartsWith('#')) continue;
            if (l == "---") { Clore(); continue; }
            var cle = Cles.FirstOrDefault(c => l.StartsWith(c, StringComparison.Ordinal));
            if (cle is null)
            {
                if (suite == "lignes") b.Lignes!.Add(l);
                else if (suite == "fiche") b.ValeursFiche.Add(Paire(l));
                else if (suite == "fichier") b.LignesFichier.Add(l);
                else if (suite == "document") b.LignesDocument.Add(l);
                else throw new InvalidOperationException($"Ligne hors bloc : « {l} »");
                continue;
            }
            var v = l[cle.Length..].Trim();
            suite = null;
            switch (cle)
            {
                case "geste:":
                    var mots = v.Split(' ', 2);
                    type = Enum.Parse<TypeGeste>(mots[0]);
                    nom = mots.Length > 1 ? mots[1] : null;
                    break;
                case "ids:": ids.AddRange(v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)); break;
                // Une cle repetee : une valeur de plusieurs lignes (une zone de texte, « Facturation › Articles »), jointes par « \n ».
                case "valeur:": var (k, x) = Paire(v); valeurs[k] = valeurs.TryGetValue(k, out var avant) ? avant + "\n" + x : x; break;
                case "resultat:": b.Resultat = v; break;
                case "message:": b.Message = v; break;
                case "contient:": b.Contient.Add(v); break;
                case "fichier-contient:": b.FichierContient.Add(v); break;
                case "flux-liste-contient:": b.FluxListeContient.Add(v); break;
                case "lignes:": b.Lignes = []; suite = "lignes"; break;
                case "fiche:": b.Fiche = v; suite = "fiche"; break;
                case "fichier:": b.Fichier = v; suite = "fichier"; break;
                case "document:": b.Document = v; suite = "document"; break;
                case "controle:":
                    var i = v.LastIndexOf(" => ", StringComparison.Ordinal);
                    if (i < 0) throw new InvalidOperationException($"« controle: » sans valeur attendue (« <SQL> => <valeur> », jamais vide) : « {l} »");
                    b.Controles.Add((v[..i].Trim(), v[(i + 4)..].Trim()));
                    break;
                case "agent:": b.Agent = v; break;
                case "reglage:": var (rc, rv) = Paire(v); b.Reglages.Add((rc, rv)); break;
                case "texte:": b.Texte = v; break;
                case "critere:": var (c, y) = Paire(v); b.Criteres[c] = y; break;
                case "verifier:": verifier = v == "oui"; break;
                case "proposition:":
                    if (v == "aucune") b.PropositionsAucune = true;
                    else b.Propositions.Add(Paire(v));
                    break;
                // « remplace: » (lot 21 du plan-0b5d53ce, 07/12/2026) : ce que le refus REMPLACE dans un champ saisi (ResultatGeste.Remplacements).
                case "remplace:":
                    if (v == "aucun") b.RemplacementsAucun = true;
                    else b.Remplacements.Add(Paire(v));
                    break;
                case "prealable:":
                    var morceaux = v.Split(" › ", 2, StringSplitOptions.TrimEntries);
                    if (morceaux.Length != 2) throw new InvalidOperationException($"« prealable: » sans repère (« <PROCEDURE> › <morceau de son message> ») : « {l} »");
                    b.Prealables.Add((morceaux[0], morceaux[1]));
                    break;
                case "ouvre:": b.Ouvre = Paire(v); break;
                case "erreur:":
                    var (champ, message) = Paire(v);
                    b.Erreurs.Add(champ.StartsWith("ligne ", StringComparison.Ordinal) ? ("", champ["ligne ".Length..].Trim(), message) : (champ, null, message));
                    break;
            }
        }
        Clore();
        return blocs;
    }

    /// <summary>Une ligne au format des .attendu et des blocs « lignes: » : « Nom | Precisions | Groupe | Etat | [faites] ».</summary>
    public static string Texte(string nom, string precisions, string groupe, string etat, IEnumerable<int> faites)
        => $"{nom} | {precisions} | {groupe} | {etat} | [{string.Join(",", faites)}]";

    /// <summary>Le geste au jour du banc : les dates relatives (<see cref="Dates"/>) de ses identifiants et de ses valeurs saisies, les memes ici et au parcours complet.</summary>
    public static GesteEcran AuJour(GesteEcran geste, DateTime jour)
        => geste with { Ids = geste.Ids.Select(i => Dates(i, jour)).ToArray(), Valeurs = geste.Valeurs.ToDictionary(v => v.Key, v => Dates(v.Value, jour)) };

    /// <summary>Les lignes d'un fichier d'essai (.gestes, .attendu, .recherches) a l'annee du banc : {AN} et {AA}, l'annee sur quatre et deux chiffres, dans les numeros que la V3 attribue
    /// (« {AN}C000001 », « V3-{AA}-000015 », « F{AA}/000001 »). Ecrits en dur, 170 controles sont tombes au premier janvier 2027 (lot 24 du plan-30d57fd7).
    /// Un numero d'arrivee suit l'annee de la date d'arrivee saisie : une date fixe garde la serie de son annee, et se note en clair.
    /// Les dates relatives d'un critere de recherche se posent ici ; celles des lignes et des gestes, a leur comparaison (<see cref="Dates"/>).
    /// Une ligne datee d'un {N-n} d'avant le 1er janvier n'est pas attendue : l'ecran s'ouvre sur la periode du 1er janvier a aujourd'hui (PROC_PCLENCAISS, PROC_REJET).</summary>
    public static string[] Fichier(string chemin, DateTime jour)
        => [.. File.ReadAllLines(chemin)
            .Where(l => !Regex.Matches(l, @"\{N([+-]\d+)\}").Any(m => jour.AddDays(int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Year < jour.Year))
            .Select(l => (l.StartsWith("critere:", StringComparison.Ordinal) ? Dates(l, jour) : l).Replace("{AN}", $"{jour:yyyy}", StringComparison.Ordinal).Replace("{AA}", $"{jour:yy}", StringComparison.Ordinal))];

    /// <summary>Une date relative au jour du banc dans une ligne attendue : {J-5}, {M-16}, {A+1} (jours, mois, annees), le premier
    /// ou le dernier jour d'un mois {D-1}, {F-1} (lot 9 : « le mois precedent complet » de PROC_STATCA, OPE_RECHERCHE.cs:37-58).
    /// {QUANTIEME} : l'annee sur deux chiffres et le jour de l'annee sur trois, comme dans les numeros de demande « D26338xxxxx »
    /// (plan-0b5d53ce, 04/12/2026 : ecrits en dur au 337, ces numeros rendaient le banc rouge des minuit).
    /// {R+0} = la date de reference de « Délibérés » (le dernier jour du mois precedent, frmListeDelibere.cs:61-63), {R-90} = 90 jours avant ;
    /// le suffixe :iso rend la date en aaaammjj, comme un identifiant de ligne (LecteurListeDeliberes.IdLigne), {R+0:iso} ; le suffixe :tiret
    /// en jj-mm-aaaa, comme les « Journée du 10-12-2026 » de la comptabilisation des journées d'Expresso (lot 23 du plan-0b5d53ce,
    /// FrmComptabilisation.frm:464, Format(…, "DD-MM-YYYY")), {J-1:tiret}. Un second decalage, en jours, suit le premier : {D-1+5} = le 6 du mois
    /// precedent (« DATEADD(DAY, 5, @mois) » d'un jeu, que ni {J-n} ni {R+n} ne disent tous les mois).
    /// {N-30} = {J-30}, dans une ligne que <see cref="Fichier"/> n'attend que si cette date est de l'annee du banc.</summary>
    public static string Dates(string ligne, DateTime jour) => Regex.Replace(
        ligne.Replace("{QUANTIEME}", $"{jour:yy}{jour.DayOfYear:000}", StringComparison.Ordinal), @"\{([JMADFRN])([+-]\d+)([+-]\d+)?(:iso|:tiret|:saisie)?\}", m =>
    {
        var n = int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        var mois = new DateTime(jour.Year, jour.Month, 1).AddMonths(n);
        var date = m.Groups[1].Value switch
        {
            "J" or "N" => jour.AddDays(n), "M" => jour.AddMonths(n), "D" => mois, "F" => mois.AddMonths(1).AddDays(-1),
            "R" => new DateTime(jour.Year, jour.Month, 1).AddDays(n - 1), _ => jour.AddYears(n),
        };
        if (m.Groups[3].Success) date = date.AddDays(int.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture));
        return m.Groups[4].Value switch
        {
            ":iso" => date.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture),
            // Le format d'un champ date de saisie, celui d'une proposition.
            ":saisie" => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ":tiret" => date.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture),
            _ => FormeLigne.Date(date),
        };
    });
}
