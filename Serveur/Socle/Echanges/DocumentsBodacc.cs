using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES DEUX ÉDITIONS DES BORDEREAUX BODACC DU REGISTRE (lot 26 du plan-30d57fd7, 01/01/2027) : la liste de contrôle d'un bordereau (maquettes ABORENV*X) et le rapport d'une transmission (ATRANSBOD).
///
/// SOURCE : RIG v2 2026.6.6, VB6\Bin Ult\ULT_CPETIOT\ULT_7BORBODDTB.cls (le détail par type et tarif), ULT_BORBODXML.cls (une annonce, ligne par ligne), clsBodaccXMLAdresse.cls (TexteAdresse),
/// ULT_7BOTREDT.cls (le rapport). Les maquettes ne sont plus dans les sources : la mise en page est relevée sur les documents de RIG_DEV (docs/reconstruction/couverture-v2/tirages-lot26.md).
/// RIG v2 imprime ce que l'annonce a figé, sans le nettoyage de l'avis : ici aussi.
/// </summary>
internal static class DocumentsBodacc
{
    /// <summary>Une ligne imprimée d'une annonce : « libellé......valeur », la valeur en gras ou non. Libellé vide : la ligne est la valeur seule.</summary>
    internal sealed record Ligne(string Libelle, string Valeur, bool EstGras = false)
    {
        public override string ToString() => Libelle.Length == 0 ? Valeur : Points(Libelle) + Valeur;
    }

    internal sealed record Annonce(string Type, decimal Cout, string Monnaie, IReadOnlyList<Ligne> Lignes);

    internal sealed record Liste(string Numero, string Type, string JusquAu, DateTime EditeLe, IReadOnlyList<Annonce> Annonces);

    internal sealed record Transmis(string Numero, string Type, string JusquAu, int Nombre);

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>gclngBODACC_EDC_LongueurLibelle.</summary>
    private const int LongueurLibelle = 35;

    private static string Points(string libelle) => libelle.Length < LongueurLibelle ? libelle.PadRight(LongueurLibelle, '.') : libelle[..LongueurLibelle];

    /// <summary>La maquette de RIG v2 et le titre de chaque type de bordereau : sa liste, puis son rapport.</summary>
    private static (string Maquette, string Avis, string Rapport, string Document) Textes(string type) => BordereauxRegistre.TypeActuel(type) switch
    {
        "AP" => ("ABORENVAPX_1_IMP", "AVIS PREALABLES", "Bodacc A RCS Avis préalables :", "AP"),
        "AU" => ("ABORENVAMX_1_IMP", "BODACC A RCS URGENT", "Bodacc A RCS urgents :", "A U"),
        "ANU" => ("ABORENVAX_1_IMP", "BODACC A RCS NON URGENT", "Bodacc A RCS non urgents :", "A NU"),
        "B" => ("ABORENVBX_1_IMP", "BODACC B RCS", "Bodacc B RCS modifications :", "B"),
        "BR" => ("ABORENVBRX_1_IMP", "BODACC B RCS RADIATION", "Bodacc B RCS radiations :", "BR"),
        "C" => ("ABORENVCX_1_IMP", "BODACC C RCS", "Bodacc C RCS dépôts de comptes annuels :", "C"),
        "CBC" => ("ABORENVCBX_1_IMP", "BODACC CBC RCS", "Bodacc CBC RCS rapports impôt sur les bénéfices :", "CBC"),
        _ => throw new InvalidOperationException($"Type de bordereau « {type} » hors du registre."),
    };

    internal const string MaquetteRapport = "ATRANSBOD_1_IMP", LibelleRapport = "Rapport sur l'envoi au BODACC";

    // ------------------------------------------------------------------------------------------------ CE QUE LA LISTE DIT

    // Le document ne prend pas les libellés de l'avis (BodaccRedaction) : RIG v2 y imprime la forme développée (« Société à responsabilité limitée »), la catégorie
    // telle qu'à l'écran et le type de voie court (« Za »), relevés sur ses documents gardés (docs/reconstruction/couverture-v2/tirages-lot26.md).
    private const string SqlAnnonces = """
        SELECT b.Id, b.TypeAnnonce, b.NatureAnnonce, ISNULL(b.Cout, 0) AS Cout, b.Monnaie AS MonnaieTarif, COALESCE(NULLIF(b.NumeroAvisPrealable, ''), NULLIF(i.NumeroChrono, ''), p.NumeroDepot) AS Chrono,
            b.IdAnnoncePrecedente, v.NumeroAnnonce AS AnnoncePrecedente, v.DatePublication AS PublieePrecedente, v.NumeroParution AS ParutionPrecedente, v.NumeroFacture AS FacturePrecedente,
            COALESCE(NULLIF(d.NumeroGestion, ''), CONVERT(varchar(20), d.NumeroNonInscrit)) AS Gestion, d.Siren, d.DateImmatriculation, x.*, c.Libelle AS Categorie, fj.LibelleDeveloppe AS Forme,
            g.LibelleDeveloppe AS NomGreffe
        FROM edi.Annonce AS b INNER JOIN edi.AnnonceContenu AS x ON x.IdAnnonce = b.Id
        LEFT JOIN rcs.Action AS a ON a.IdAnnonceBodacc = b.Id LEFT JOIN rcs.Dossier AS d ON d.Id = ISNULL(a.IdDossier, a.IdNonInscrit)
        LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre LEFT JOIN rcs.Depot AS p ON p.Id = a.IdDepot
        LEFT JOIN edi.Annonce AS v ON v.Id = b.IdAnnoncePrecedente
        LEFT JOIN edi.CategorieAnnonce AS c ON c.Code = x.CategorieAnnonce LEFT JOIN ref.FormeJuridique AS fj ON fj.Code = x.FormeJuridique LEFT JOIN ref.Greffe AS g ON g.Code = x.CodeGreffe
        WHERE b.IdBordereau = @b ORDER BY b.Id
        """;

    private const string SqlPersonnes = """
        SELECT p.IdAnnonceContenu, p.Role, p.Administration, p.Siren, p.EstNonInscrite, p.EstPersonneMorale, p.Denomination, p.NomPatronymique, p.Prenoms, p.NomUsage, g.LibelleDeveloppe AS NomGreffe
        FROM edi.AnnoncePersonne AS p INNER JOIN edi.AnnonceContenu AS x ON x.Id = p.IdAnnonceContenu INNER JOIN edi.Annonce AS b ON b.Id = x.IdAnnonce LEFT JOIN ref.Greffe AS g ON g.Code = p.CodeGreffe
        WHERE b.IdBordereau = @b ORDER BY p.Id
        """;

    private const string SqlAdresses = """
        SELECT a.Id, a.PreAdresse, a.NumeroVoie, a.ComplementNumero, t.LibelleEdition AS TypeVoie, a.NomVoie, a.SuiteAdresse, a.BoitePostale, a.Cedex, a.DivisionTerritoriale, a.CodePostal, a.Localite, a.Pays,
            y.Libelle AS LibellePays
        FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie LEFT JOIN ref.Pays AS y ON y.Code = a.Pays
        WHERE a.Id IN (SELECT s.Id FROM edi.Annonce AS b INNER JOIN edi.AnnonceContenu AS x ON x.IdAnnonce = b.Id CROSS APPLY (VALUES (x.IdAdresseSiege), (x.IdAdresseEtablissement)) AS s(Id) WHERE b.IdBordereau = @b)
        """;

    private static async Task<List<Dictionary<string, object>>> LignesAsync(GesteEnCours geste, string sql, int bordereau, CancellationToken ct)
    {
        var lignes = new List<Dictionary<string, object>>();
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@b", bordereau));
        while (await r.ReadAsync(ct))
        {
            // AnnonceContenu porte aussi un Id : celui de l'annonce est lu le premier.
            var l = new Dictionary<string, object>();
            for (var i = 0; i < r.FieldCount; i++) l.TryAdd(r.GetName(i) == "Id" && l.ContainsKey("Id") ? "IdContenu" : r.GetName(i), r.GetValue(i));
            lignes.Add(l);
        }
        return lignes;
    }

    internal static async Task<Liste> ListeAsync(GesteEnCours geste, int bordereau, CancellationToken ct)
    {
        string numero, type, jusquAu;
        await using (var r = await geste.LireAsync("SELECT Numero, TypeBordereau, BorneFin FROM edi.Bordereau WHERE Id = @b", ct, new SqlParameter("@b", bordereau)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Bordereau {bordereau} introuvable.");
            (numero, type, jusquAu) = (r.GetString(0).Trim(), FormeLigne.Texte(r, "TypeBordereau").Trim(), FormeLigne.Texte(r, "BorneFin").Trim());
        }
        var personnes = (await LignesAsync(geste, SqlPersonnes, bordereau, ct)).ToLookup(p => (int)p["IdAnnonceContenu"]);
        var adresses = (await LignesAsync(geste, SqlAdresses, bordereau, ct)).ToDictionary(a => (int)a["Id"], Adresse);
        var annonces = (await LignesAsync(geste, SqlAnnonces, bordereau, ct)).Select(a => Rediger(a, [.. personnes[(int)a["IdContenu"]]], adresses)).ToList();
        return new Liste(numero, type, jusquAu, geste.Maintenant, annonces);
    }

    private static string T(Dictionary<string, object> l, string cle) => l[cle] is DBNull ? "" : Convert.ToString(l[cle], CultureInfo.InvariantCulture)!;
    private static string Jour(object v) => v is DateTime d ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
    private static string Euros(object v) => v is DBNull ? "" : DocumentPdf.Montant(Convert.ToDecimal(v, CultureInfo.InvariantCulture));
    private static string Siren(string siren) => siren.Length == 9 ? $"{siren[..3]} {siren[3..6]} {siren[6..]}" : siren;

    /// <summary>ConstruireTexteBodaccXML : une valeur vide n'a pas de ligne, un point ou un espace en a une.</summary>
    private static Annonce Rediger(Dictionary<string, object> a, IReadOnlyList<Dictionary<string, object>> personnes, Dictionary<int, string> adresses)
    {
        var lignes = new List<Ligne>();
        void L(string libelle, string valeur, string complement = "", bool gras = false) { if (valeur.Length > 0) lignes.Add(new Ligne(libelle, valeur + complement, gras)); }
        void Groupe(string titre, string role, Func<Dictionary<string, object>, string> texte)
        {
            var siens = personnes.Where(p => T(p, "Role") == role).ToList();
            if (siens.Count == 0) return;
            lignes.Add(new Ligne("", titre));
            lignes.AddRange(siens.Select(p => new Ligne("", "- " + texte(p))));
        }
        var type = T(a, "TypeAnnonce");
        if (T(a, "NatureAnnonce") is "M" or "S" && a["IdAnnoncePrecedente"] is not DBNull)
            lignes.Add(new Ligne("", $"{(T(a, "NatureAnnonce") == "M" ? "Rectificatif" : "Annulation")} de l'annonce N° {T(a, "AnnoncePrecedente")} publiée le {Jour(a["PublieePrecedente"])} " +
                                     $"dans le journal N° {T(a, "ParutionPrecedente")} concernant la facture N° {T(a, "FacturePrecedente")}"));
        L("Type de Bodacc", type, gras: true);
        L("N° chrono", T(a, "Chrono"), gras: true);
        L("N° de gestion", T(a, "Gestion"), gras: true);
        L("Type RCS", T(a, "StatutRcs"));
        if (T(a, "Siren") is { Length: > 0 } siren) L("N° SIREN", Siren(siren), " RCS " + T(a, "NomGreffe"));
        else L("N° SIREN", "Pas de N° SIREN");
        L("Date d'immatriculation", Jour(a["DateImmatriculation"]));
        L("Tarif", Euros(a["Cout"]) + " " + T(a, "MonnaieTarif"), gras: true);
        lignes.Add(new Ligne("", ""));
        if (a["EstRadiation"] is true) L("Radiation au RCS", ".");
        L("Nom commercial", T(a, "NomCommercial"));
        L("Patronyme", T(a, "NomPatronymique"));
        L("Prénoms", T(a, "Prenoms"));
        L("Nom d'usage", T(a, "NomUsage"));
        L("Pseudonyme", T(a, "Pseudonyme"));
        L("Raison sociale", T(a, "Denomination"));
        L("Forme juridique", T(a, "Forme"));
        L("Sigle", T(a, "Sigle"));
        Groupe("Co-acquéreur(s) :", "ACQ", Citee);
        L("Capital", (Euros(a["MontantCapital"]) + " " + T(a, "Monnaie")).Trim(), a["EstCapitalVariable"] is true ? " (variable)" : "");
        Groupe("Administration :", "DIRI", p => T(p, "Administration"));
        L("Adresse du siège", a["IdAdresseSiege"] is int s ? adresses.GetValueOrDefault(s, "") : "");
        L("Adresse de l'établissement", a["IdAdresseEtablissement"] is int e ? adresses.GetValueOrDefault(e, "") : "");
        L("Qualité de l'établissement", T(a, "TypeAdresse"));
        L("Libellé de l'activité", T(a, "Activite"));
        L("Date de début d'activité", Jour(a["DateDebutActivite"]));
        L("Date d'effet", Jour(a["DateEffet"]));
        L("Date de cessation d'activité", Jour(a["DateCessationActivite"]));
        L("Date de clôture", Jour(a["DateCloture"]));
        L("Origine du fonds", T(a, "OrigineFonds"));
        L("Oppositions", T(a, "Oppositions"));
        L("Déclaration de créances", T(a, "DeclarationCreances"));
        L("Journal de parution", T(a, "TitreJournal"));
        L("Date de parution", Jour(a["DateJournal"]));
        Groupe("Précédent(s) propriétaire(s) :", "PPRO", Citee);
        Groupe("Précédent(s) exploitant(s) :", "PE", Citee);
        L("Descriptif", T(a, "Descriptif"));
        L(type.StartsWith('C') ? "Type de dépôt" : "Catégorie", T(a, "Categorie").Trim());
        return new Annonce(type, Convert.ToDecimal(a["Cout"], CultureInfo.InvariantCulture), T(a, "MonnaieTarif"), lignes);
    }

    /// <summary>ConstruireTexteEntourage.</summary>
    private static string Citee(Dictionary<string, object> p)
    {
        var usage = T(p, "NomUsage");
        var nom = p["EstPersonneMorale"] is true ? T(p, "Denomination") : $"{T(p, "NomPatronymique")} {T(p, "Prenoms")}{(usage.Length > 0 ? " nom d'usage " + usage : "")}".Trim();
        return (p["EstNonInscrite"] is true ? nom + " non inscrit au RCS" : $"{nom} N° SIREN {T(p, "Siren")}{(T(p, "NomGreffe") is { Length: > 0 } g ? " RCS " + g : "")}").Trim();
    }

    /// <summary>TexteAdresse.</summary>
    private static string Adresse(Dictionary<string, object> a)
    {
        var voie = T(a, "TypeVoie");
        if (voie.Length > 0) voie = char.ToUpper(voie[0], Fr) + voie[1..];
        var cedex = T(a, "Cedex");
        return string.Join(' ', new[]
        {
            T(a, "PreAdresse"), T(a, "NumeroVoie"), T(a, "ComplementNumero"), voie, T(a, "NomVoie"), T(a, "SuiteAdresse"), T(a, "BoitePostale") is { Length: > 0 } bp ? "BP " + bp : "",
            cedex == "." ? "Cedex" : cedex.Length > 0 ? "Cedex " + cedex : "", T(a, "DivisionTerritoriale") is { Length: > 0 } div ? "div. territoriale " + div : "", T(a, "CodePostal"), T(a, "Localite"),
            T(a, "Pays") is "" or "FRA" ? "" : T(a, "LibellePays"),
        }.Where(s => s.Length > 0)).Trim();
    }

    // ------------------------------------------------------------------------------------------------ LA MISE EN PAGE

    private const double Gauche = 72, Droite = 530, Bas = 790;
    private static readonly XFont Titre;

    // Avant toute police (DocumentPdf.cs) : un document BODACC peut être le premier PDF que le serveur écrit.
    static DocumentsBodacc()
    {
        PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        Titre = new XFont("Times New Roman", 15, XFontStyleEx.BoldItalic);
    }

    private static void EnTete(DocumentPdf d, GreffeEditions.Tribunal g)
    {
        d.NouvellePage();
        const double points = 555;
        var nom = g.NomGreffeMaj.Length > 0 ? g.NomGreffeMaj.ToUpper(Fr) : "GREFFE DU TRIBUNAL DE COMMERCE";
        var ville = " " + g.Ville.ToUpper(Fr);
        d.Texte(Gauche, 36, nom, Titre);
        Pointer(d, Gauche + d.Mesurer(nom, Titre) + 3, 36, points);
        Pointer(d, Gauche, 56, points - d.Mesurer(ville, Titre));
        d.TexteADroite(points, 56, ville, Titre);
    }

    private static void Pointer(DocumentPdf d, double x, double y, double jusque)
    {
        var nombre = (int)((jusque - x) / d.Mesurer(".", Titre));
        if (nombre > 0) d.Texte(x, y, new string('.', nombre), Titre);
    }

    private static void Cadre(DocumentPdf d, double y, params string[] lignes)
    {
        d.Cadre(197, y, 226, 16 + 20 * lignes.Length, 1);
        for (var i = 0; i < lignes.Length; i++)
            d.Texte(197, y + 8 + 20 * i, lignes[i], lignes[i].StartsWith('(') ? new XFont("Times New Roman", 11, XFontStyleEx.Italic) : DocumentPdf.Police(13, gras: true), 226, XStringAlignment.Center);
    }

    /// <summary>Un intitulé maigre suivi de sa valeur en gras.</summary>
    private static void Valeur(DocumentPdf d, double x, double y, string intitule, string valeur)
    {
        var (maigre, gras) = (DocumentPdf.Police(12), DocumentPdf.Police(12, gras: true));
        d.Texte(x, y, intitule, maigre);
        d.Texte(x + d.Mesurer(intitule + " ", maigre) + 2, y, valeur, gras);
    }

    /// <summary>La liste de contrôle : le récapitulatif par type et tarif, puis chaque annonce.</summary>
    internal static byte[] Controle(GreffeEditions.Tribunal greffe, Liste l)
    {
        var (_, avis, _, _) = Textes(l.Type);
        var (maigre, gras) = (DocumentPdf.Police(12), DocumentPdf.Police(12, gras: true));
        var edite = $"Date d'édition de la liste le {l.EditeLe.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}";
        using var d = new DocumentPdf($"Liste des avis BODACC {l.Numero}", "Document interne de contrôle");
        EnTete(d, greffe);
        Cadre(d, 100, "LISTE DES AVIS BODACC", "A TELETRANSMETTRE", "(document interne de contrôle)");
        Valeur(d, Gauche, 230, "N° de la liste :", l.Numero);
        d.Texte(Gauche, 246, edite, maigre);
        Valeur(d, Gauche, 330, "Formalités jusqu'au :", l.JusquAu);
        d.Texte(Gauche, 378, "Type d'avis :", maigre);
        d.Texte(250, 378, avis, new XFont("Times New Roman", 12, XFontStyleEx.Bold | XFontStyleEx.Underline));
        d.Texte(Gauche, 426, "Détail des insertions :", maigre);
        var y = 458.0;
        foreach (var g in l.Annonces.GroupBy(a => (a.Type, a.Cout, a.Monnaie)).OrderBy(g => g.Key.Type, StringComparer.Ordinal).ThenBy(g => g.Key.Cout))
        {
            if (y > Bas - 40) { EnTete(d, greffe); y = 110; }
            d.Texte(Gauche, y, $"{g.Count()}", gras);
            d.Texte(Gauche + 24, y, g.Count() > 1 ? "insertions" : "insertion", maigre);
            d.Texte(Gauche + 84, y, $"N° {g.Key.Type}", gras);
            d.Texte(Gauche + 144, y, $"à {DocumentPdf.Montant(g.Key.Cout)}", maigre);
            d.Texte(276, y, ":", maigre);
            d.TexteADroite(380, y, $"{DocumentPdf.Montant(g.Sum(a => a.Cout))} {g.Key.Monnaie}", maigre);
            y += 15;
        }
        y += 24;
        d.Texte(Gauche, y, "Montant total", gras);
        d.Texte(276, y, ":", gras);
        d.TexteADroite(380, y, $"{DocumentPdf.Montant(l.Annonces.Sum(a => a.Cout))} {l.Annonces.Select(a => a.Monnaie).FirstOrDefault(m => m.Length > 0) ?? "EUR"}", gras);

        EnTete(d, greffe);
        Cadre(d, 110, "LISTE DES AVIS BODACC", "A TELETRANSMETTRE", "(document de contrôle interne)");
        Valeur(d, Gauche, 210, "N° de la liste :", l.Numero);
        d.Texte(Gauche, 226, edite, maigre);
        y = 262;
        var (courier, courierGras) = (new XFont("Courier New", 9.5, XFontStyleEx.Regular), new XFont("Courier New", 9.5, XFontStyleEx.Bold));
        const double interligne = 11;
        void Place(double hauteur) { if (y + hauteur <= Bas) return; EnTete(d, greffe); y = 100; }
        foreach (var (annonce, i) in l.Annonces.Select((a, i) => (a, i)))
        {
            // L'annonce ne se coupe pas dans ses huit premières lignes : elles disent de qui elle parle.
            Place(8 * interligne);
            if (i > 0) { d.Trait(Gauche - 2, y, Droite, y, 1.5); y += 10; }
            foreach (var ligne in annonce.Lignes)
            {
                if (ligne.EstGras)
                {
                    Place(interligne);
                    d.Texte(Gauche, y, Points(ligne.Libelle), courier);
                    d.Texte(Gauche + d.Mesurer(new string('.', LongueurLibelle), courier), y, ligne.Valeur, courierGras);
                    y += interligne;
                }
                else if (ligne.ToString() is { Length: > 0 } texte)
                    foreach (var morceau in d.Couper(texte, courier, Droite - Gauche)) { Place(interligne); d.Texte(Gauche, y, morceau, courier); y += interligne; }
                else y += interligne;
            }
            y += 12;
        }
        Place(40);
        d.Trait(Gauche - 2, y, Droite, y, 1.5);
        Valeur(d, Gauche, y + 14, "Nombre total d'insertions :", l.Annonces.Count.ToString(CultureInfo.InvariantCulture));
        return d.Enregistrer();
    }

    /// <summary>Le rapport d'une transmission : les bordereaux partis, par type, et leurs totaux.</summary>
    internal static byte[] Rapport(GreffeEditions.Tribunal greffe, DateTime le, IReadOnlyList<Transmis> bordereaux)
    {
        XFont Arial(XFontStyleEx style) => new("Arial", 9, style);
        var (maigre, gras) = (Arial(XFontStyleEx.Regular), Arial(XFontStyleEx.Bold));
        using var d = new DocumentPdf(LibelleRapport, "Document interne");
        EnTete(d, greffe);
        Cadre(d, 104, "RAPPORT SUR", "L'ENVOI ELECTRONIQUE", "AU BODACC");
        d.TexteADroite(500, 220, $"Le {le.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} à {le.ToString("HH:mm", CultureInfo.InvariantCulture)}", DocumentPdf.Police(12));
        var y = 280.0;
        void Place() { if (y > Bas) { EnTete(d, greffe); y = 100; } }
        foreach (var groupe in BordereauxRegistre.Lignes.Where(l => l.Code != BordereauxRegistre.BUrgent).Select(l => bordereaux.Where(b => BordereauxRegistre.TypeActuel(b.Type) == l.Type).ToList()).Where(g => g.Count > 0))
        {
            Place();
            d.Texte(Gauche, y, Textes(groupe[0].Type).Rapport, Arial(XFontStyleEx.Bold | XFontStyleEx.Underline));
            y += 18;
            foreach (var b in groupe)
            {
                Place();
                d.Texte(Gauche, y, "Fichier N° ", maigre);
                var x = Gauche + d.Mesurer("Fichier N° ", maigre) + 2;
                d.Texte(x, y, b.Numero, gras);
                d.Texte(x + d.Mesurer(b.Numero, gras) + 2, y, $" : formalités jusqu'au {b.JusquAu} - {b.Nombre} insertion{(b.Nombre > 1 ? "s" : "")}", maigre);
                y += 13;
            }
            y += 12;
        }
        foreach (var (intitule, nombre) in new[] { ("Nombre total de fichiers : ", bordereaux.Count), ("Nombre total d'insertions : ", bordereaux.Sum(b => b.Nombre)) })
        {
            Place();
            d.Texte(Gauche, y, intitule, maigre);
            d.Texte(Gauche + d.Mesurer(intitule, maigre) + 2, y, nombre.ToString(CultureInfo.InvariantCulture), gras);
            y += 13;
        }
        return d.Enregistrer();
    }

    // ------------------------------------------------------------------------------------------------ LE DÉPÔT

    /// <summary>Le greffe imprimé en tête : celui du catalogue, comme le greffe connecté de RIG v2.</summary>
    private static async Task<GreffeEditions.Tribunal> GreffeAsync(GesteEnCours geste, string code, CancellationToken ct)
        => await GreffeEditions.TribunalAsync(geste.Base, code, ct, geste.Transaction) ?? throw new InvalidOperationException($"Le greffe {code} n'a pas de tribunal dans ref.Greffe.");

    /// <summary>« Bodacc A NU : doc. de contrôle » ; BORCOR y ajoute le numéro du bordereau.</summary>
    internal static async Task<int> DeposerControleAsync(GesteEnCours geste, string codeGreffe, int demande, string groupe, int bordereau, bool regenere, CancellationToken ct)
    {
        var l = await ListeAsync(geste, bordereau, ct);
        var (maquette, _, _, document) = Textes(l.Type);
        return await DeposerAsync(geste, demande, groupe, maquette, $"Bodacc {document} : doc. de contrôle{(regenere ? $" ({l.Numero})" : "")}", Controle(await GreffeAsync(geste, codeGreffe, ct), l), ct);
    }

    internal static async Task<int> DeposerRapportAsync(GesteEnCours geste, string codeGreffe, int demande, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var bordereaux = new List<Transmis>();
        await using (var r = await geste.LireAsync("""
            SELECT r.Numero, r.TypeBordereau, r.BorneFin, (SELECT COUNT(*) FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id) AS Nombre
            FROM edi.Bordereau AS r WHERE r.Id IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ',')) ORDER BY r.Id
            """, ct, new SqlParameter("@ids", string.Join(',', ids))))
            while (await r.ReadAsync(ct)) bordereaux.Add(new Transmis(r.GetString(0).Trim(), FormeLigne.Texte(r, "TypeBordereau").Trim(), FormeLigne.Texte(r, "BorneFin").Trim(), r.GetInt32(3)));
        return await DeposerAsync(geste, demande, Guid.NewGuid().ToString(), MaquetteRapport, LibelleRapport, Rapport(await GreffeAsync(geste, codeGreffe, ct), geste.Maintenant, bordereaux), ct);
    }

    private static async Task<int> DeposerAsync(GesteEnCours geste, int demande, string groupe, string maquette, string libelle, byte[] pdf, CancellationToken ct)
        => await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle, "DEMANDE", demande.ToString(CultureInfo.InvariantCulture), null, "Production", ct,
            new Dictionary<string, object?>
            {
                ["DMNED_PHASE_TRAITEMENT"] = "P", ["DMNED_NUM_GROUPE"] = groupe, ["DMNED_DESIGNATION_DESTINATAIRE"] = EditionsEvenementV2.DocumentInterne, ["DMNED_CODE_MAQUETTE"] = maquette,
                ["DMNED_NUM_DOCUMENT_EDITION"] = await EditionsV2.RangerPdfAsync(geste, pdf, ct),
            });
}
