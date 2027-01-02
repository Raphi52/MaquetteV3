using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// Un segment (SegmentSerpent.cs) : des rubriques « code, longueur, valeur » bout à bout, coupées en lignes de 76 caractères. « AA » décrit le débiteur, « PS » une inscription, dont les mentions en marge prennent
/// soixante rubriques de 64 caractères.
/// </summary>
internal sealed class SegmentExperian(bool debiteur)
{
    // Code sur deux caractères, puis longueur maximale : SegmentSerpent.Definitions.cs, dans son ordre.
    private const string DuDebiteur = "BA1 BK10 BM64 BN64 BT8 BU4 BV32 BW40 BY6 BZ26 CB32 CC32 CD32 CE44 CF40 CG32 CH2 CI64 CN32 DQ8 DS2 G42 G54 D13 D23 ET64 EV10 SM30 D35 BX2";
    private const string DeLInscription = "IN1 IO2 IQ9 IZ8 JA8 JB8 JC8 IJ10 IP4 JF160 JG32 JK10 JL20 JM50 JN50 JP15 JQ50 JS15 LO3 JT4 JU1 JV8 JZ64 IK64 JW64 JX64 JY64 KC1 KL64 II64 KM8 MG8 KV64 KX32 KY8 KZ4 LA20 " +
        "JR32 LB5 LC27 LD10 LE10 LF15 LG10 LH10 LI8 LJ64 LK64 LL64 MU896 LN8 1B160 1D10 1E20 1F50 1G50 1H15 2B160 2D10 2E20 2F50 2G50 2H15 3B160 3D10 3E20 3F50 3G50 3H15 4B160 " +
        "4D10 4E20 4F50 4G50 4H15 5B160 5D10 5E20 5F50 5G50 5H15 6B160 6D10 6E20 6F50 6G50 6H15 7B160 7D10 7E20 7F50 7G50 7H15 8B160 8D10 8E20 8F50 8G50 8H15 9B160 9D10 9E20 9F50 " +
        "9G50 9H15 RN9 RQ8 IX1 JO20 X064 Y0160 Z010 DF2000 CA200 CR20 KF20 LQ10 LP4 H020 K02000 L0200 M06 N050 P010 Q050 H120 212000 312000 L1200 M16 N150 4110 Q150 H220 222000 " +
        "322000 L2200 M26 N250 4210 Q250 H320 232000 332000 L3200 M36 N350 4310 Q350 H420 242000 342000 L4200 M46 N450 4410 Q450 H520 252000 352000 L5200 M56 N550 4510 Q550 H620 " +
        "262000 362000 L6200 M66 N650 4610 Q650 H720 272000 372000 L7200 M76 N750 4710 Q750 H820 282000 382000 L8200 M86 N850 4810 Q850 H920 292000 392000 L9200 M96 N950 4910 Q950 " +
        "U0200 U1200 DI2000 IA500 IH8 IB200 IC15 W250 W3200 W48 W650 1X1 1O20 X164 Y1160 2X1 2O20 X264 Y2160 3X1 3O20 X364 Y3160 4X1 4O20 X464 Y4160 5X1 5O20 X564 Y5160 6X1 6O20 " +
        "X664 Y6160 7X1 7O20 X764 Y7160 8X1 8O20 X864 Y8160 9X1 9O20 X964 Y9160 WB500 G91 G38 G08 G820 K11 K21 K31 K41 K51 K61 K71 711 7264 73160 74160 75500 769 774 7820 79160 " +
        "Z110 Z210 Z310 Z410 Z510 Z610 Z710 Z810 Z910 BO2000 JE4000";
    private const string Ensuite = "G13 G23 G610";
    private const int Mentions = 60, LongueurMention = 64, LongueurLigne = 76;

    private static readonly (string Code, int Longueur)[] Debiteur = Lire(DuDebiteur), Avant = Lire(DeLInscription), Apres = Lire(Ensuite);
    private static readonly Dictionary<string, int> Longueurs = Debiteur.Concat(Avant).Concat(Apres).ToDictionary(x => x.Code, x => x.Longueur);

    private static (string, int)[] Lire(string liste) => [.. liste.Split(' ').Select(x => (x[..2], int.Parse(x[2..], CultureInfo.InvariantCulture)))];

    private readonly Dictionary<string, string> valeurs = [];
    private readonly string[] mentions = new string[Mentions];
    private int suivante = 1;

    internal string Type => debiteur ? "AA" : "PS";

    /// <summary>Les mentions ne tiennent pas : l'inscription part tronquée, et reste en erreur.</summary>
    internal bool EstDeborde { get; private set; }

    /// <summary>Donne sa valeur à une rubrique ; vide, elle ne s'écrit pas.</summary>
    internal string? this[string code] { set { if (Rubrique(code, Longueurs[code], value) is { } r) valeurs[code] = r; } }

    private static string? Rubrique(string code, int longueur, string? valeur)
    {
        var v = valeur ?? "";
        foreach (var saut in (string[])["\r\n", "\n", "\r", "\t"]) v = v.Replace(saut, " ", StringComparison.Ordinal).TrimEnd(' ');
        if (v.Length == 0) return null;
        if (v.Length > longueur) v = v[..longueur];
        return string.Create(CultureInfo.InvariantCulture, $"{code}{v.Length:0000}{v}");
    }

    private void Mention(int rang, string valeur)
    {
        if (Rubrique($"{(char)('A' + (rang - 1) / 10)}{rang % 10}", LongueurMention, valeur) is { } r) mentions[rang - 1] = r;
    }

    /// <summary>AjouterMention : une entête « ##type date nombre de lignes », puis le texte par 64 caractères. Il faut qu'une rubrique reste libre ensuite, sinon l'inscription est en erreur.</summary>
    /// <returns>Faux : plus de place, les mentions suivantes ne partent pas.</returns>
    internal bool AjouterMention(string type, string texte, string date)
    {
        if (suivante is -1 or >= Mentions) return false;
        while (texte.Contains("  ", StringComparison.Ordinal)) texte = texte.Replace("  ", " ", StringComparison.Ordinal);
        var (entete, rang, position) = (suivante, suivante + 1, 0);
        for (; position < texte.Length && rang <= Mentions; position += LongueurMention) Mention(rang++, texte.Substring(position, Math.Min(LongueurMention, texte.Length - position)));
        if (position >= texte.Length && rang > Mentions)
        {
            EstDeborde = true;
            suivante = -1;
            return false;
        }
        Mention(entete, string.Create(CultureInfo.InvariantCulture, $"##{(type is "GAG" or "ALI" or "DIM" or "DOM" or "ADR" ? type : "Z03")}{(date.Length == 0 ? new string(' ', 8) : date)}{position / LongueurMention}"));
        suivante = rang;
        return true;
    }

    /// <summary>Les lignes du segment et son compte de rubriques. Comme RIG v2 : les mentions n'y comptent pas, le domicile élu (JW) compte deux fois et sa fin (JY) aucune.</summary>
    internal (List<string> Lignes, int Rubriques) Lignes()
    {
        string De((string Code, int)[] liste) => string.Concat(liste.Select(x => valeurs.GetValueOrDefault(x.Code)));
        var texte = ((debiteur ? De(Debiteur) : De(Avant) + string.Concat(mentions) + De(Apres)).Replace('|', ' ')) + "**0000";
        var lignes = new List<string>();
        for (var i = 0; i < texte.Length; i += LongueurLigne) lignes.Add("0141" + texte.Substring(i, Math.Min(LongueurLigne, texte.Length - i)).PadRight(LongueurLigne));
        return (lignes, valeurs.Count + (valeurs.ContainsKey("JW") ? 1 : 0) - (valeurs.ContainsKey("JY") ? 1 : 0));
    }
}

/// <summary>
/// Ce que RIG v2 lit pour un dossier : Infogreffe_Segment_AA_PS (le débiteur) et Infogreffe_Segment_PS (l'inscription), avec leurs fonctions InfoGreffe_*. Là où la vue rend plusieurs lignes dont RIG v2 garde
/// « la première » sans la choisir (domicile élu, acte, bien principal, bénéficiaire), la V3 prend la plus ancienne.
/// </summary>
internal sealed class SegmentsExperian
{
    private const string ZeroEuro = "000000000000000";

    private readonly SqlConnection cn;
    private readonly Dictionary<string, string> types, pays, paysDeuxLettres, paysExperian, formes, voies, biens;

    private SegmentsExperian(SqlConnection cn, List<Dictionary<string, string>> listes)
        => (this.cn, types, pays, paysDeuxLettres, paysExperian, formes, voies, biens) = (cn, listes[0], listes[1], listes[2], listes[3], listes[4], listes[5], listes[6]);

    internal static async Task<SegmentsExperian> OuvrirAsync(SqlConnection cn, CancellationToken ct)
    {
        var listes = new List<Dictionary<string, string>>();
        await using var cmd = new SqlCommand("""
            SELECT Code, LEFT(CodeCommandeWeb, 2) FROM rcs.TypeSurete WHERE CodeCommandeWeb IS NOT NULL;
            SELECT Code, CodeInfogreffe FROM ref.Pays WHERE CodeInfogreffe IS NOT NULL;
            SELECT Code, CodeDeuxLettres FROM ref.Pays WHERE CodeDeuxLettres IS NOT NULL;
            SELECT CodeGreffe, LEFT(CodePartenaire, 2) FROM edi.EquivalenceCode WHERE Partenaire = N'Experian' AND Liste = N'ref.Pays';
            SELECT Code, CodeInfogreffe FROM ref.FormeJuridique WHERE CodeInfogreffe IS NOT NULL;
            SELECT Code, Libelle FROM ref.TypeVoie WHERE Libelle IS NOT NULL;
            SELECT CodeGreffe, CodePartenaire FROM edi.EquivalenceCode WHERE Partenaire = N'Experian' AND Liste = N'rcs.TypeBien';
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        do
        {
            var liste = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (await r.ReadAsync(ct)) liste[r.GetString(0).TrimEnd()] = r.GetString(1);
            listes.Add(liste);
        } while (await r.NextResultAsync(ct));
        return new SegmentsExperian(cn, listes);
    }

    // ===================================================================== LE DÉBITEUR (« AA »)

    internal async Task<SegmentExperian> DebiteurAsync(int partie, CancellationToken ct)
    {
        var d = (await LireAsync("""
            SELECT i.Civilite, i.Patronyme, i.Prenoms, i.Denomination, i.Sigle, i.FormeJuridique, i.SirenDeclare, i.DateNaissance, i.PaysNaissance, p.Designation, p.CodeGreffe, p.MatriculeEmployeur, p.Activite,
                p.CodeInseeNaissance, p.ChambreMetiers, a.NumeroVoie, a.ComplementNumero, a.TypeVoie, a.NomVoie, a.CodePostal, a.Localite, a.Pays, b.NumeroVoie AS NumeroVoie2, b.ComplementNumero AS ComplementNumero2,
                b.TypeVoie AS TypeVoie2, b.NomVoie AS NomVoie2, b.CodePostal AS CodePostal2, b.Localite AS Localite2, b.Pays AS Pays2,
                CASE WHEN EXISTS (SELECT 1 FROM rcs.BienGreve AS g WHERE g.IdSurete = p.IdSurete)
                    THEN (SELECT TOP (1) q.CodeGreffe FROM rcs.PartieSurete AS q WHERE q.IdSurete = p.IdSurete AND q.Qualite = N'Debiteur' ORDER BY q.Id) END AS GreffeDuGage
            FROM rcs.PartieSurete AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite LEFT JOIN rcs.Adresse AS a ON a.Id = p.IdAdresse LEFT JOIN rcs.Adresse AS b ON b.Id = p.IdAdresseDomicile WHERE p.Id = @id
            """, partie, ct))[0].SingleOrDefault() ?? throw new InvalidOperationException($"débiteur {partie} introuvable");
        var nom = Vide(d["Designation"]) ? d["Denomination"] : d["Designation"];
        var siren = Partie(d["SirenDeclare"], 0, 9);
        var naissance = Code(paysDeuxLettres, d["PaysNaissance"]);
        var insee = d["CodeInseeNaissance"].TrimEnd();
        var enFrance = naissance.Equals("FR", StringComparison.OrdinalIgnoreCase);
        return new SegmentExperian(debiteur: true)
        {
            ["BA"] = Est(d["FormeJuridique"], "PM") ? "M" : "P",
            ["BK"] = siren.Trim() is { Length: > 0 } chiffres && chiffres.All(char.IsAsciiDigit) ? siren : "",
            ["BM"] = Nom(d),
            ["BN"] = Partie(nom, 64, 64),
            ["BT"] = (d["NumeroVoie"] + (Vide(d["ComplementNumero"]) ? "" : " " + d["ComplementNumero"])).Trim(' '),
            ["BU"] = d["TypeVoie"], ["BV"] = d["NomVoie"], ["BY"] = d["CodePostal"], ["BX"] = Code(paysExperian, d["Pays"]), ["BZ"] = d["Localite"],
            ["CN"] = d["Sigle"], ["ET"] = d["Activite"], ["EV"] = Code(formes, d["FormeJuridique"]),
            ["G4"] = (Vide(d["CodeGreffe"]) || Est(d["CodeGreffe"], "9999") ? "N" : "P") + (Est(d["Civilite"], "PM") ? "M" : "P"),
            ["G5"] = d["GreffeDuGage"], ["DQ"] = d["DateNaissance"], ["DS"] = naissance,
            ["D1"] = enFrance ? Partie(insee, 0, 2) : "", ["D2"] = enFrance ? insee[^Math.Min(3, insee.Length)..] : "",
            ["CC"] = (d["NumeroVoie2"] + " " + d["ComplementNumero2"]).Trim(' '), ["CD"] = d["TypeVoie2"], ["CE"] = d["NomVoie2"], ["CG"] = d["CodePostal2"], ["CH"] = Code(paysDeuxLettres, d["Pays2"]),
            ["CI"] = d["Localite2"], ["D3"] = d["ChambreMetiers"], ["SM"] = d["MatriculeEmployeur"],
        };
    }

    // ===================================================================== L'INSCRIPTION (« PS »)

    private const string Adresse = "a.NumeroVoie, a.ComplementNumero, a.TypeVoie, a.NomVoie, a.CodePostal, a.Localite, a.Pays";

    private const string Inscription = $"""
        SELECT u.TypeSurete, u.NumeroInscription, u.DateInscription, u.DatePeremption, u.ModifieeLe, CONVERT(nvarchar(15), CONVERT(money, u.MontantTotal)) AS MontantTotal, u.Monnaie, u.TauxInteret, u.DateExpiration,
            u.CreancesFutures, u.AvecArticle244, u.AvecDispositionsParticulieres, u.SontChosesAlienables, u.SontPartsAlienables, u.AvecActionResolutoire, u.AvecPacteCommissoire, u.AvecProprieteIndustrielle,
            u.EstDispenseEscompteur, u.QualiteDebiteur, u.DateEnvoiRecommande, u.DateOpposition, v.NumeroInscription AS Precedente, v.DateInscription AS PrecedenteLe, n.Nom AS Navire, n.Abrege, n.NumeroEnregistrement,
            n.DateImmatriculation, n.Port, n.Registre, CONVERT(nvarchar(15), CONVERT(float, n.Jauge)) AS Jauge, n.Nationalite, n.NomGardien,
            (SELECT TOP (1) i.SirenDeclare FROM rcs.PartieSurete AS e JOIN rcs.Identite AS i ON i.Id = e.IdIdentite WHERE e.IdSurete = u.Id AND e.Qualite = N'SocieteEmettrice' ORDER BY e.Id) AS SirenEmettrice
        FROM rcs.Surete AS u LEFT JOIN rcs.Surete AS v ON v.Id = u.IdSuretePrecedente LEFT JOIN rcs.Navire AS n ON n.Id = u.IdNavire
        WHERE u.Id = @id AND (u.DatePeremption > @jour OR u.DatePeremption IS NULL) AND NOT EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS f WHERE f.IdSurete = u.Id AND f.Nature = N'Radiation');
        SELECT p.Ordre, p.Qualite, i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.Denomination, i.FormeJuridique, i.SirenDeclare, p.Designation, p.NumeroDepot, p.DateDepot, p.DomicileElu, p.SuiteDomicileElu, {Adresse}
        FROM rcs.PartieSurete AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite LEFT JOIN rcs.Adresse AS a ON a.Id = p.IdAdresse WHERE p.IdSurete = @id AND p.Qualite IN (N'Creancier', N'Autre') ORDER BY p.Id;
        SELECT g.Id, g.Ordre, g.CategorieBien, g.TypeBien, g.Description, g.NumeroImmatriculation, g.DesignationContrat, g.AutresElements, CONVERT(nvarchar(15), CONVERT(money, g.PrixMateriel)) AS PrixMateriel,
            CONVERT(nvarchar(15), CONVERT(money, g.PrixMarchandise)) AS PrixMarchandise, CONVERT(nvarchar(15), CONVERT(money, g.PrixElementIncorporel)) AS PrixElementIncorporel,
            CONVERT(nvarchar(15), CONVERT(money, g.PrixTotal)) AS PrixTotal, {Adresse}
        FROM rcs.BienGreve AS g LEFT JOIN rcs.Adresse AS a ON a.Id = g.IdAdresse WHERE g.IdSurete = @id ORDER BY g.Id;
        SELECT n.IdBienGreve, n.CodeGreffe, n.Nombre, CONVERT(nvarchar(15), CONVERT(money, n.ValeurNominale)) AS ValeurNominale, n.Monnaie, n.Numeros, n.EstCreancierAgree, i.Denomination, i.SirenDeclare, i.FormeJuridique, {Adresse}
        FROM rcs.PartsNanties AS n JOIN rcs.BienGreve AS g ON g.Id = n.IdBienGreve JOIN rcs.Identite AS i ON i.Id = n.IdIdentite LEFT JOIN rcs.Adresse AS a ON a.Id = n.IdAdresse WHERE g.IdSurete = @id ORDER BY n.Id;
        SELECT TOP (1) c.TypeActe, c.DateActe, c.Auteur, c.ReponseImpaye, c.DureeValidite FROM rcs.ActeSurete AS c WHERE c.IdSurete = @id ORDER BY c.Id;
        SELECT f.TypeMention, f.Texte, f.DateEffet FROM rcs.FormaliteSurete AS f WHERE f.IdSurete = @id AND f.Nature = N'Mention' ORDER BY f.DateEffet, f.Id;
        """;

    /// <summary>Le segment de l'inscription ; rien si elle est radiée, périmée, ou si elle porte le même numéro que la précédente du dossier.</summary>
    internal async Task<(string Numero, SegmentExperian Segment)?> InscriptionAsync(int id, DateTime jour, string precedent, CancellationToken ct)
    {
        var lues = await LireAsync(Inscription, id, ct, jour);
        if (lues[0] is not [var u]) return null;
        var numero = Numero(u["NumeroInscription"]);
        if (numero == precedent) return null;
        var (parties, lesBiens, type) = (lues[1], lues[2], u["TypeSurete"]);
        var s = new SegmentExperian(debiteur: false);
        (s["IO"], s["IQ"], s["IZ"], s["JA"], s["MG"]) = (Code(types, Partie(type, 0, 2)), numero, u["DateInscription"], u["ModifieeLe"], u["DatePeremption"]);
        (s["RQ"], s["RN"]) = (u["PrecedenteLe"], Numero(u["Precedente"]));
        Creanciers(s, parties);
        Biens(s, lesBiens);
        Creance(s, u, lues[4].FirstOrDefault() ?? Ligne.Aucune, type);
        PartsNanties(s, u, lesBiens.FirstOrDefault(), lues[3], type);
        // La vue ne joint le bénéficiaire que pour deux types ; sans lui, RIG v2 écrit « 0 » au propriétaire (rubrique 71) et rien d'autre.
        if (Est(type, "D", "WA") && parties.FirstOrDefault(p => p["Qualite"] == "Autre") is { } beneficiaire)
        {
            (s["IA"], s["IH"], s["IC"]) = (Nom(beneficiaire), beneficiaire["DateDepot"], beneficiaire["NumeroDepot"]);
            s["IB"] = string.Join(' ', Partie(beneficiaire["NumeroVoie"], 0, 8), Partie(beneficiaire["ComplementNumero"], 0, 4), beneficiaire["TypeVoie"], beneficiaire["NomVoie"], Partie(beneficiaire["CodePostal"], 0, 5),
                                  Partie(beneficiaire["Localite"], 0, 27), Code(pays, beneficiaire["Pays"]));
        }
        s["71"] = "0";
        (s["W2"], s["W3"], s["W4"], s["W6"]) = (u["Abrege"], u["Navire"], u["DateImmatriculation"], u["NumeroEnregistrement"]);
        s["BO"] = string.Concat(new[] { ("Port", "Port"), ("Gardien", "NomGardien"), ("Jauge", "Jauge"), ("Nationalite", "Nationalite"), ("Registre", "Registre") }.Where(x => !Vide(u[x.Item2])).Select(x => $"{x.Item1} : {u[x.Item2]}; "));
        foreach (var m in lues[5])
            if (!s.AjouterMention(m["TypeMention"], Partie(m["Texte"], 0, 8000), m["DateEffet"])) break;
        return (numero, s);
    }

    private void Creanciers(SegmentExperian s, List<Ligne> parties)
    {
        var creanciers = parties.Where(p => p["Qualite"] == "Creancier").ToList();
        // RIG v2 relit le neuvième créancier à la place du dixième : on le répète comme lui.
        foreach (var rang in Enumerable.Range(0, 10))
        {
            if (creanciers.FirstOrDefault(p => p["Ordre"] == Math.Min(rang + 1, 9).ToString(CultureInfo.InvariantCulture)) is not { } c) continue;
            var nature = Est(c["Civilite"], "PM") ? "M" : "P";
            (s[$"X{rang}"], s[$"Y{rang}"], s[$"Z{rang}"]) = (c["Prenoms"], c["NomUsage"], Code(pays, c["Pays"]));
            var (voie, forme) = ((c["NumeroVoie"] + " " + c["ComplementNumero"]).Trim(' '), Code(formes, c["FormeJuridique"]));
            if (rang > 0)
            {
                (s[$"{rang}X"], s[$"{rang}B"], s[$"{rang}D"], s[$"{rang}E"], s[$"{rang}F"]) = (nature, c["Denomination"], voie, c["TypeVoie"], c["NomVoie"]);
                (s[$"{rang}G"], s[$"{rang}H"], s[$"{rang}O"]) = (c["Localite"], c["CodePostal"], forme);
                continue;
            }
            // Deux espaces, comme la vue de RIG v2.
            var nom = c.Connue("Denomination") ? ((Est(c["Civilite"], "PM", "ND") ? "" : c["Civilite"]) + "  " + c["Denomination"]).Trim(' ') : "";
            (s["IX"], s["JF"], s["JG"], s["IJ"]) = (nature, Partie(nom, 0, 145), Partie(nom, 145, nom.Length), c["SirenDeclare"]);
            (s["JK"], s["JL"], s["JM"], s["JN"], s["JP"], s["JO"]) = (voie, c["TypeVoie"], c["NomVoie"], c["Localite"], c["CodePostal"], forme);
        }
        if (creanciers.FirstOrDefault() is not { } premier) return;
        var domicile = Partie(premier["DomicileElu"], 0, 3000) + " " + premier["SuiteDomicileElu"];
        (s["JW"], s["JX"], s["JY"]) = (Partie(domicile, 0, 64), Partie(domicile, 64, 64), Partie(domicile, 128, 64));
    }

    private void Biens(SegmentExperian s, List<Ligne> lus)
    {
        foreach (var rang in Enumerable.Range(0, 10))
        {
            var ordre = (rang + 1).ToString(CultureInfo.InvariantCulture);
            var b = rang == 0 ? lus.FirstOrDefault(x => (x["Ordre"] == ordre || x["Ordre"] == "") && !Vide(x["TypeBien"]) && !Est(x["TypeBien"], "SUC"))
                : lus.FirstOrDefault(x => x["Ordre"] == ordre && !Vide(x["TypeBien"]) && !Est(x["TypeBien"], "FC", "FCI", "FA", "FAG"));
            if (b is null) continue;
            var (description, autres, lePays) = rang == 0 ? ("MU", "K0", "P0") : ($"2{rang}", $"3{rang}", $"4{rang}");
            (s[$"H{rang}"], s[description], s[autres], s[lePays], s[$"Q{rang}"]) = (Code(biens, b["TypeBien"]), b["Description"], b["AutresElements"], Code(pays, b["Pays"]), b["NumeroImmatriculation"]);
            (s[$"L{rang}"], s[$"M{rang}"], s[$"N{rang}"]) = ($"{b["NumeroVoie"]} {b["ComplementNumero"]} {b["TypeVoie"]} {b["NomVoie"]}".Trim(' '), b["CodePostal"], b["Localite"]);
        }
        var principal = lus.FirstOrDefault() ?? Ligne.Aucune;
        (s["G6"], s["DI"], s["U1"]) = (principal["CategorieBien"], principal["DesignationContrat"], Montant(principal["PrixTotal"]));
        s["U0"] = string.Join("; ", new[] { ("du materiel", "PrixMateriel"), ("des marchandises", "PrixMarchandise"), ("des elements incorporels ", "PrixElementIncorporel") }
            .Select(x => (x.Item1, Prix: Montant(principal[x.Item2]))).Where(x => x.Prix != ZeroEuro).Select(x => $"Prix vente {x.Item1} : {x.Prix}E"));
    }

    private static void Creance(SegmentExperian s, Ligne u, Ligne acte, string type)
    {
        static string Oui(string valeur) => valeur == "1" ? "1" : "0";
        (s["JS"], s["LO"], s["LN"], s["JE"], s["DF"]) = (Montant(u["MontantTotal"]), u["Monnaie"], u["DateExpiration"], u["TauxInteret"], u["CreancesFutures"]);
        (s["K1"], s["K2"], s["K3"], s["K4"]) = (Oui(u["SontChosesAlienables"]), Oui(u["AvecPacteCommissoire"]), Oui(u["SontPartsAlienables"]), Oui(u["AvecDispositionsParticulieres"]));
        (s["K5"], s["K6"], s["K7"]) = (Oui(u["AvecArticle244"]), Oui(u["AvecActionResolutoire"]), Oui(u["AvecProprieteIndustrielle"]));
        (s["G9"], s["G8"], s["G3"], s["G0"]) = (Oui(u["EstDispenseEscompteur"]), u["QualiteDebiteur"], u["DateEnvoiRecommande"], u["DateOpposition"]);
        var (titre, libelle) = Titre(Partie(acte["TypeActe"], 0, 4).TrimEnd().ToUpperInvariant());
        (s["JU"], s["JZ"], s["JV"], s["CR"], s["CA"], s["KC"]) = (titre, libelle, acte["DateActe"], acte["DureeValidite"], acte["Auteur"], acte["Auteur"]);
        if (Est(type, "P")) (s["KL"], s["II"], s["KM"]) = (Partie(acte["ReponseImpaye"], 0, 32), Partie(acte["ReponseImpaye"], 32, 64), u["DateInscription"]);
    }

    /// <summary>Les parts nanties du bien principal ; la valeur nominale et le SIREN ne viennent d'elles que pour trois types d'inscription.</summary>
    private void PartsNanties(SegmentExperian s, Ligne u, Ligne? principal, List<Ligne> parts, string type)
    {
        var n = principal is null ? null : parts.FirstOrDefault(x => x["IdBienGreve"] == principal["Id"]);
        var deParts = Est(type, "G", "K", "NP");
        s["LJ"] = n?["EstCreancierAgree"] == "1" ? "Vrai" : "Faux";
        s["LD"] = deParts ? n?["SirenDeclare"] : u["SirenEmettrice"];
        if (n is null) return;
        (s["G2"], s["KF"], s["KV"], s["LP"]) = (n["Monnaie"], Code(formes, n["FormeJuridique"]), n["Denomination"], n["CodeGreffe"]);
        (s["LE"], s["LG"]) = (n["Nombre"].Replace(" ", "", StringComparison.Ordinal), n["Numeros"].Replace(" ", "", StringComparison.Ordinal));
        s["LF"] = deParts && n["ValeurNominale"] != "" ? Montant(n["ValeurNominale"]) : "";
        (s["KY"], s["KZ"], s["LB"], s["LC"], s["LQ"]) = (Partie(n["NumeroVoie"], 0, 8), Partie(n["ComplementNumero"], 0, 4), Partie(n["CodePostal"], 0, 5), Partie(n["Localite"], 0, 27), Code(pays, n["Pays"]));
        s["LA"] = Partie((Code(voies, n["TypeVoie"]) + (n.Connue("NomVoie") ? " " + n["NomVoie"] : "")).TrimStart(' '), 0, 20);
    }

    // ===================================================================== LES FONCTIONS InfoGreffe_* DE RIG v2

    private static bool Vide(string valeur) => valeur.TrimEnd(' ').Length == 0;

    private static bool Est(string valeur, params string[] codes) => codes.Contains(valeur.TrimEnd(' '), StringComparer.OrdinalIgnoreCase);

    private static string Partie(string valeur, int debut, int longueur) => debut >= valeur.Length ? "" : valeur.Substring(debut, Math.Min(longueur, valeur.Length - debut));

    private static string Code(Dictionary<string, string> liste, string code) => Vide(code) ? "" : liste.GetValueOrDefault(code.TrimEnd(' '), "");

    /// <summary>Le nom du débiteur et du bénéficiaire : la même règle dans les deux vues.</summary>
    private static string Nom(Ligne p)
    {
        var (civilite, patronyme) = (p["Civilite"], p["Patronyme"]);
        if (Est(civilite, "PM") || (Vide(civilite) && Vide(patronyme))) return Partie(Vide(p["Designation"]) ? p["Denomination"] : p["Designation"], 0, 64);
        var nom = Vide(patronyme) ? p["Designation"] : patronyme + " " + p["Prenoms"];
        return Vide(civilite) ? nom : civilite + " " + nom;
    }

    /// <summary>InfoGreffe_FormatNumeroInscription : « 2024G00123 » devient le type d'Experian, l'année sur deux chiffres, le rang.</summary>
    internal string Numero(string numero)
    {
        var n = Partie(numero, 2, 9);
        var type = Partie(n, 3, 1) is [var c] && char.IsAsciiDigit(c) ? Partie(n, 2, 1) : Partie(n, 2, 2);
        return types.TryGetValue(type.TrimEnd(' '), out var experian) ? Partie(experian + Partie(n, 0, 2) + Partie(n, 4, 5), 0, 9) : "";
    }

    /// <summary>InfoGreffe_FormatMontant, sur un montant à deux décimales : quinze chiffres, en centimes.</summary>
    private static string Montant(string montant)
    {
        if (montant.Length == 0) return ZeroEuro;
        var centimes = montant.Replace(".", "", StringComparison.Ordinal).PadLeft(15, '0');
        return centimes.Contains('-', StringComparison.Ordinal) ? "-" + centimes.Replace("-", "", StringComparison.Ordinal) : centimes;
    }

    /// <summary>InfoGreffe_ReadCodeTitreCodeActe et InfoGreffe_ReadLibelleTitreCodeActe, fautes d'orthographe comprises : Experian reçoit ces libellés.</summary>
    private static (string Code, string Libelle) Titre(string acte) => acte switch
    {
        "ADM" => ("", "Acte administratif"), "ANT" => ("N", "Acte notarié"), "SSP" => ("S", "Acte sous-seing privé"), "ARR" => ("", "Arrêt de la cour d'appel"), "AMR" => ("", "Avis de mise en recouvrement"),
        "BAO" => ("", "Billet à ordre"), "BR" => ("8", "Bordereau de radiation"), "CHE" => ("", "Chèque impayé"), "CONT" => ("", "Contraite"), "DEN" => ("", "Dénonce"), "EFF" => ("Z", "Effet de commerce"),
        "ENG" => ("", "Engagement"), "EE" => ("", "Etat exécutoire"), "IND" => ("", "Indéterminé"), "IP" => ("", "Injonction de payer"), "JGT" => ("J", "Jugement"), "LDC" => ("", "Lettre de change"),
        "LI" => ("", "Loyer impayé"), "ORD" => ("O", "Ordonance"), "OIP" => ("O", "Ordonance d'injonction de payer"), "ORDR" => ("O", "Ordonance de référé"), "SIGN" => ("", "Signification"),
        "TH" => ("", "Taxation d'honoraire"), "TRA" => ("", "Traite impayée"), "WAR" => ("", "Warrant à ordre"), _ => ("", ""),
    };

    // ===================================================================== LIRE

    /// <summary>Une ligne lue, en texte : vide si absente, une date en AAAAMMJJ, un oui/non en 1 ou 0.</summary>
    private sealed class Ligne(Dictionary<string, string> valeurs)
    {
        internal static readonly Ligne Aucune = new([]);

        internal string this[string colonne] => valeurs.GetValueOrDefault(colonne, "");

        internal bool Connue(string colonne) => valeurs.ContainsKey(colonne);
    }

    private async Task<List<List<Ligne>>> LireAsync(string sql, int id, CancellationToken ct, DateTime? jour = null)
    {
        await using var cmd = new SqlCommand(sql, cn);
        cmd.Parameters.Add("@id", SqlDbType.Int).Value = id;
        if (jour is { } j) cmd.Parameters.Add("@jour", SqlDbType.Date).Value = j;
        var resultats = new List<List<Ligne>>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        do
        {
            var lignes = new List<Ligne>();
            while (await r.ReadAsync(ct))
            {
                var valeurs = new Dictionary<string, string>();
                for (var c = 0; c < r.FieldCount; c++)
                    if (!r.IsDBNull(c))
                        valeurs[r.GetName(c)] = r.GetValue(c) switch
                        {
                            DateTime d => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture), bool b => b ? "1" : "0", var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                        };
                lignes.Add(new Ligne(valeurs));
            }
            resultats.Add(lignes);
        } while (await r.NextResultAsync(ct));
        return resultats;
    }
}
