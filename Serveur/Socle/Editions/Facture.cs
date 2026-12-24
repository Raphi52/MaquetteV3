using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LA FACTURE (FACT_3_IMP, l'edition la plus demandee de RIG v2 : 72 117 depuis 2025 dans RIG_DEV), fabriquee par la V3 depuis sa base. Lot 2 du
/// plan-e9308773 (19/12/2026).
///
/// CE QUE FAIT RIG v2 (relu dans D:\RigApplication\Source) : le service d'edition prend la demande d'edition FACT_3_IMP (type RIG_LOT_UN,
/// Outils\DLL\RigEditionLot2\Generation\PlugIn_G_RIG_LOT_UN.cs:36-52) et la passe a FusionFacture (Outils\DLL\RigMoteurCPP\FusionFacture.cs) :
///   1. la facture de la demande (Facture.GetFactureByNumDemande ; sinon celle du parametre NUM_DEMANDE de l'edition) ;
///   2. son FLUX XML « DOCUMENT / ETAPE / OPERATION / ULT » (Facture.GenererFluxXML, Outils\DLL\RigMetier\Facture\Facture.cs:1046-1834),
///      « Duplicata » si la facture est deja comptabilisee ; il est range en GED (FACTU_NUMERO_GED_DONNEES_XML) ;
///   3. la fusion Aspose de la maquette FACT_3_IMP.docx du greffe (\\ged2\PartageEdition$\&lt;greffe&gt;\maquettes, sinon Commun ;
///      RigGreffe.GetMaquetteLot1) par ce flux (FusionDocx.FusionnerFactureXmlDocx : chaque ETAPE est une region, chaque OPERATION une
///      sous-region, chaque ULT un champ ; la valeur est decodee comme une URL, « | » y passe a la ligne, les blancs sont reduits) ;
///   4. le document Word passe en PDF (PlugIn_G_RIG_LOT_UN.cs:84-95), range en GED.
/// La V3 refait 2 a l'identique depuis SA base (<see cref="FluxAsync"/> : tables reprises v2.*, le client rec.Client, l'adresse rcs.Adresse,
/// l'auteur soc.Compte, les reglages soc.Reglage et soc.ParametreGreffe), et 3-4 en dessinant en PDF la mise en page de la maquette Commun du
/// 16/10/2026 (<see cref="Pdf"/> : la maquette n'est pas un modele « RIG .html », le moteur du lot 1 ne s'y applique pas).
/// NON REPRIS, NOMMES : le logo ISO du pied (une image, aucun mot) ; l'espacement des lettres du titre du greffe ; les maquettes propres a un
/// greffe (6901 a la sienne en .ht2 ; 9995 a change la sienne le 16/12/2026 : un logo a la place du nom du greffe).
/// Banc : tests\EditionsCheck\Factures.cs (le flux compare champ par champ au flux que RIG v2 a range en GED, le PDF mot a mot au sien).
/// </summary>
public static class Facture
{
    /// <summary>Le code de maquette de RIG v2.</summary>
    public const string Maquette = "FACT_3_IMP";

    /// <summary>Le flux XML de RIG v2 (Facture.GenererFluxXML), ou ce qui manque a la facture pour le faire (RIG v2 leve alors une exception
    /// et l'edition passe en erreur).</summary>
    public sealed record Flux(XDocument? Document, string? Manque);

    // Les montants comme RIG v2 les ecrit (.NET Framework, culture fr-FR du service d'edition) : virgule decimale, espace insecable entre les
    // milliers. Les dates en jj/mm/aaaa.
    private static readonly NumberFormatInfo Nombres = new()
    {
        NumberDecimalSeparator = ",", NumberGroupSeparator = "\u00A0", NumberGroupSizes = [3], NumberDecimalDigits = 2, NegativeSign = "-",
        NumberNegativePattern = 1,
    };
    private static readonly CultureInfo Fr = CreerCulture();

    private static CultureInfo CreerCulture()
    {
        var c = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
        c.NumberFormat = Nombres;
        return c;
    }

    private static string Date(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    // ======================================================================================================== 1. LE FLUX (GenererFluxXML)

    /// <summary>La base lue : seule (« Visualiser »), ou dans la transaction du geste qui vient d'ecrire la facture (EcritureFactures.RangerFluxAsync).</summary>
    public readonly record struct Lecture(SqlConnection Base, SqlTransaction? Transaction = null)
    {
        public static implicit operator Lecture(SqlConnection cn) => new(cn);
        internal SqlCommand Commande(string sql) => new(sql, Base, Transaction);
    }

    private sealed record LigneFacture(string Numero, string NumDemande, DateTime Creation, DateTime? Comptabilisation, decimal Ttc, string Designation,
        string LigneAdresse, string SuiteAdresse, string CodePostal, string Localite, string Pays, string References, string Alattention, int IdClient,
        int? IdAdresse, int? IdAuteur);

    private sealed record Article(int Id, string Code, string Libelle, string Commentaire, decimal Puht, int Quantite, double TauxTva, decimal Inpi,
        decimal Bodacc, decimal Autre, DateTime Creation, string NumDemande)
    {
        public decimal Debours => Inpi + Bodacc + Autre;
    }

    /// <summary>L'article du tarif d'un article utilise (ArticleUtilise.ArticleOrigine : le code, « LIBRE#… » lu « LIBRE », en vigueur a la
    /// creation de l'article utilise, actif) : son type (PR, TI) et s'il regroupe les articles qui le suivent sur la facture.</summary>
    private sealed record Origine(string Type, bool Regroupe);

    /// <summary>Une ligne du « Resume de l'affaire » (SynthesisLine).</summary>
    private sealed record Mouvement(DateTime Date, string Libelle, string Debit, string Credit, bool Total);

    /// <summary>
    /// Le flux XML de la facture <paramref name="numero"/> lu dans la base V3, tel que RIG v2 le produit (Facture.GenererFluxXML) : « Duplicata »
    /// si la facture est comptabilisee (FusionFacture._fusionFacturePartage3), titre « Avoir » si son montant est negatif. Le total de l'affaire
    /// est date du jour, comme RIG v2 (DateTime.Now) : <paramref name="maintenant"/>, l'heure du greffe recue de la route (SED-015 CA05), jamais
    /// l'horloge du serveur relue ici.
    /// <paramref name="editeeLe"/> : la date de l'edition a refaire, quand ce n'est pas maintenant -- RIG v2 decide « Duplicata » au moment ou
    /// il fabrique (comptabilisee a cette date) ; null, maintenant (« Visualiser » d'une edition que RIG v2 n'a pas produite).
    /// </summary>
    public static async Task<Flux> FluxAsync(Lecture cn, string numero, DateTime? editeeLe, DateTime maintenant, CancellationToken ct)
    {
        if (await FactureAsync(cn, numero, ct) is not { } f) return new Flux(null, $"La facture {numero} n'est pas dans la base du greffe.");
        var duplicata = f.Comptabilisation is { } compta && (editeeLe is null || compta <= editeeLe);

        // Le greffe des editions (INFO_GREFFE.CODE_GREFFE) : sa monnaie et son adresse.
        var codeGreffe = await GreffeEditions.CodeGreffeAsync(cn.Base, ct, cn.Transaction);
        var greffe = await CodeGreffeAsync(cn, codeGreffe, ct);
        var symbole = greffe.Symbole;
        var franc = symbole == "F";
        var formatMontant = franc ? "{0:N0}" : "{0:N}";

        if (f.IdAdresse is not { } idAdresse || await AdresseAsync(cn, idAdresse, ct) is not { } adresse)
            return new Flux(null, "L'adresse de la facture n'a pas été trouvée. Vérifier l'adresse du client.");
        if (await ClientAsync(cn, f.IdClient, ct) is not { } client) return new Flux(null, $"Le client {f.IdClient} de la facture n'est pas dans la base du greffe.");
        if (f.IdAuteur is not { } idAuteur || await AuteurAsync(cn, idAuteur, ct) is not { } auteur)
            return new Flux(null, "La facture n'a pas d'auteur connu (FACTU_ID_UTLST) : RIG v2 ne la fusionne pas (Facture.cs:1811).");
        if (await DemandeAsync(cn, f.NumDemande, ct) is not { IdAffaire: { } idAffaire } demande)
            return new Flux(null, $"La demande {f.NumDemande} de la facture n'a pas d'affaire.");
        var articles = await ArticlesAsync(cn, f.Numero, ct);
        var origines = new Dictionary<int, Origine?>();
        foreach (var a in articles) origines[a.Id] = await OrigineAsync(cn, a, ct);

        var document = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"));
        var racine = new XElement("DOCUMENT", new XAttribute("LIBELLE", "FACTUREXML"));
        document.Add(racine);
        var titre = duplicata ? (f.Ttc < 0 ? "Duplicata de l'AVOIR" : "Duplicata de la FACTURE") : (f.Ttc < 0 ? "Avoir" : "Facture");
        Poser(racine, "FACTURE/TITRE/TITRE", titre);
        Poser(racine, "FACTURE/TITRE/NUMERO", f.Numero);
        Poser(racine, "FACTURE/TITRE/DATE", Date(f.Creation));
        Poser(racine, "FACTURE/TITRE/ADRESSEGREFFE", greffe.AdresseComplete);

        // --- Le client (GenererFluxClient, Facture.cs:1532-1649).
        var complete = f.Designation.Length > 2 && f.Designation.ToUpperInvariant().StartsWith("PM ", StringComparison.Ordinal) ? f.Designation[2..] : f.Designation;
        complete += "|";
        if (adresse.TypeSpecial != "")
        {
            complete += adresse.TypeSpecial switch { "T" => "Toque", "B" => "Boîte Greffe", "C" => "Case", "O" => "Boîte Ordre", _ => "" };
            if (adresse.ValeurSpecial != "") complete += $" n° {adresse.ValeurSpecial}";
            complete += "|";
        }
        if (adresse.PreAdresse != "") complete += adresse.PreAdresse + "|";
        // Jamais vide (deux espaces au moins) : RIG v2 l'ajoute toujours.
        complete += $"{string.Concat(adresse.NumeroVoie, " ", adresse.Complement).Trim()} {adresse.TypeVoie} {adresse.NomVoie.Trim()}" + "|";
        if (adresse.BoitePostale != "")
            complete += $"BP {adresse.BoitePostale}" + (adresse.SuiteAdresse != "" ? " " + adresse.SuiteAdresse : "") + "|";
        else if (adresse.SuiteAdresse != "") complete += adresse.SuiteAdresse + "|";
        complete += $"{adresse.CodePostal} {adresse.Localite}".Trim();
        if (adresse.Cedex != "") complete += " CEDEX " + adresse.Cedex;
        Poser(racine, "CLIENT/ADRESSE/DESIGNATION", f.Designation.Trim());
        Poser(racine, "CLIENT/ADRESSE/LIGNE_ADRESSE", f.LigneAdresse.Trim());
        Poser(racine, "CLIENT/ADRESSE/SUITE_ADRESSE", f.SuiteAdresse.Trim());
        Poser(racine, "CLIENT/ADRESSE/CODE_POSTAL", f.CodePostal.Trim());
        var localite = f.Localite;
        if (f.Pays != "" && f.Pays != "FRA" && await PaysAsync(cn, f.Pays, ct) is { } pays) localite += " - " + pays;
        Poser(racine, "CLIENT/ADRESSE/LOCALITE_POSTALE", localite);
        Poser(racine, "CLIENT/ADRESSE/ADRESSE_COMPLETE", complete);
        Poser(racine, "CLIENT/ADRESSE/ALATTENTION", f.Alattention != "" ? "A l'attention de " + f.Alattention : "");
        Poser(racine, "CLIENT/ADRESSE/REFERENCE", f.References);
        Poser(racine, "CLIENT/ADRESSE/ABREGE", client.Abrege);
        Poser(racine, "CLIENT/ADRESSE/NUMEROCOMPTE", client.NumeroCompte);

        // --- Les articles (GenererFluxArticle, Facture.cs:1352-1509).
        decimal totalHt = 0, totalInpi = 0, puhtRegroupe = 0, thtRegroupe = 0, tauxRegroupe = 0, inpiRegroupe = 0;
        var regroupe = false;
        var noeud = "";
        var qteTitre = 1;
        var tva = new double[5, 3];
        string M(object v) => string.Format(Fr, formatMontant, v);
        void FinRegroupement()
        {
            Poser(racine, noeud + "/LIGNE/PUHT", M(puhtRegroupe));
            Poser(racine, noeud + "/LIGNE/THT", M(thtRegroupe));
            Poser(racine, noeud + "/LIGNE/MONTANT_TVA", M(0));
            Poser(racine, noeud + "/LIGNE/TAUX_TVA", M(tauxRegroupe));
            Poser(racine, noeud + "/LIGNE/INPI", M(inpiRegroupe));
        }
        foreach (var a in articles)
        {
            var origine = origines[a.Id];
            var type = origine is null ? "PR" : origine.Type;
            if (regroupe)
            {
                if (type == "TI")
                {
                    FinRegroupement();
                    regroupe = false;
                    (puhtRegroupe, thtRegroupe, tauxRegroupe, inpiRegroupe) = (0, 0, 0, 0);
                }
                else
                {
                    // Division entiere, comme RIG v2 (ARTUT_QUANTITE / QteTitre, deux int).
                    puhtRegroupe += a.Puht * (a.Quantite / qteTitre);
                    thtRegroupe += a.Puht * a.Quantite;
                    tauxRegroupe = (decimal)a.TauxTva;
                    inpiRegroupe += a.Debours;
                    totalHt += a.Puht * a.Quantite;
                    totalInpi += a.Debours;
                }
            }
            if (!regroupe)
            {
                noeud = "ARTICLE" + a.Id.ToString(CultureInfo.InvariantCulture);
                var libelle = PremiereLettreEnMajuscule(a.Libelle) + (string.IsNullOrEmpty(a.Commentaire) ? "" : "-" + a.Commentaire);
                if (type == "PR")
                {
                    Poser(racine, noeud + "/LIGNE/CODE", a.Code.StartsWith('8') || a.Code.StartsWith('9') ? "" : await NomenclatureAsync(cn, a.Code, ct));
                    Poser(racine, noeud + "/LIGNE/LIBELLE", libelle);
                    Poser(racine, noeud + "/LIGNE/TEXTE", "");
                    Poser(racine, noeud + "/LIGNE/QTE", a.Quantite.ToString(CultureInfo.InvariantCulture));
                    if (a.Puht == 0 && a.Debours == 0)
                    {
                        Poser(racine, noeud + "/LIGNE/PUHT", M(a.Puht));
                        Poser(racine, noeud + "/LIGNE/THT", M(0));
                        Poser(racine, noeud + "/LIGNE/INPI", M(0));
                    }
                    else
                    {
                        Poser(racine, noeud + "/LIGNE/PUHT", a.Puht == 0 ? "" : M(a.Puht));
                        Poser(racine, noeud + "/LIGNE/THT", a.Puht == 0 ? "" : M(a.Puht * a.Quantite));
                        Poser(racine, noeud + "/LIGNE/INPI", a.Debours == 0 ? "" : string.Format(Fr, "{0:N}", a.Debours));
                    }
                    Poser(racine, noeud + "/LIGNE/MONTANT_TVA", M(0));
                    Poser(racine, noeud + "/LIGNE/TAUX_TVA", M(a.TauxTva));
                    totalHt += a.Puht * a.Quantite;
                    totalInpi += a.Debours;
                }
                else
                {
                    Poser(racine, noeud + "/LIGNE/CODE", "");
                    Poser(racine, noeud + "/LIGNE/LIBELLE", "");
                    Poser(racine, noeud + "/LIGNE/TEXTE", libelle);
                    regroupe = origine?.Regroupe ?? false;
                    if (!regroupe)
                        foreach (var champ in (string[])["QTE", "PUHT", "THT", "MONTANT_TVA", "TAUX_TVA", "INPI"]) Poser(racine, noeud + "/LIGNE/" + champ, "");
                    else
                    {
                        Poser(racine, noeud + "/LIGNE/QTE", a.Quantite.ToString(CultureInfo.InvariantCulture));
                        qteTitre = a.Quantite;
                    }
                }
            }
            AjouterTva(tva, a.TauxTva, (double)a.Puht * a.Quantite);
        }
        if (regroupe) FinRegroupement();
        foreach (var e in racine.Elements("ETAPE").Where(e => ((string?)e.Attribute("LIBELLE") ?? "").StartsWith("ARTICLE", StringComparison.Ordinal)))
            e.SetAttributeValue("LIBELLE", "ARTICLE");
        string taux = "", montantsTva = "";
        for (var i = 0; i < 5; i++)
        {
            if (tva[i, 0] == 0) continue;
            if (taux != "") { taux += "|"; montantsTva += "|"; }
            taux += "TVA " + Math.Round(tva[i, 0], 2).ToString(Fr) + " % :";
            montantsTva += (franc ? Math.Round(tva[i, 2], 0) : Math.Round(tva[i, 2], 2)).ToString(Fr) + " " + symbole;
        }
        if (taux == "") taux = "TVA 0 % :";
        if (montantsTva == "") montantsTva = "0.00 " + symbole;
        Poser(racine, "TOTAL ARTICLE/TOTAL/TOTAL_AUTRE", M(0));
        Poser(racine, "TOTAL ARTICLE/TOTAL/TOTAL_TTC", M(f.Ttc));
        Poser(racine, "TOTAL ARTICLE/TOTAL/TOTAL_BODACC", M(0));
        Poser(racine, "TOTAL ARTICLE/TOTAL/TOTAL_INPI", M(totalInpi));
        Poser(racine, "TOTAL ARTICLE/TOTAL/TOTAL_TVA", montantsTva);
        Poser(racine, "TOTAL ARTICLE/TOTAL/TOTAL_PUHT", M(totalHt));
        Poser(racine, "TOTAL ARTICLE/TOTAL/TAUX_TVA", taux);

        // --- L'affaire (GenererFluxAffaire et GetSynthesisTab, Facture.cs:1091-1239 et 1310-1350).
        var mouvements = await SyntheseAsync(cn, f, articles, idAffaire, symbole, franc, maintenant, ct);
        var idx = 0;
        foreach (var m in mouvements.Where(m => !m.Total))
        {
            var op = "AFFAIRE/MOUVEMENT" + idx.ToString(CultureInfo.InvariantCulture);
            Poser(racine, op + "/DATE", Date(m.Date));
            Poser(racine, op + "/LIBELLE", m.Libelle);
            Poser(racine, op + "/DEBIT", m.Debit);
            Poser(racine, op + "/CREDIT", m.Credit);
            idx++;
        }
        foreach (var o in racine.Elements("ETAPE").Where(e => ((string?)e.Attribute("LIBELLE") ?? "").StartsWith("AFFAIRE", StringComparison.Ordinal))
                     .Elements("OPERATION").Where(o => ((string?)o.Attribute("LIBELLE") ?? "").StartsWith("MOUVEMENT", StringComparison.Ordinal)))
            o.SetAttributeValue("LIBELLE", "MOUVEMENT");
        Poser(racine, "AFFAIRE/GENERAL/AFFAIRE_ID", idAffaire.ToString(CultureInfo.InvariantCulture));
        var resume = mouvements.First(m => m.Total);
        // RIG v2 relit les totaux qu'il vient d'ecrire (« {0:N} », Convert.ToDouble) : la meme aller-retour en texte.
        var debit = double.Parse(resume.Debit, NumberStyles.Number, Fr);
        var credit = double.Parse(resume.Credit, NumberStyles.Number, Fr);
        Poser(racine, "AFFAIRE/TOTAL/DATE", Date(maintenant));
        Poser(racine, "AFFAIRE/TOTAL/LIBELLE", resume.Libelle);
        Poser(racine, "AFFAIRE/TOTAL/DEBIT", debit - credit > 0 ? string.Format(Fr, formatMontant, debit - credit) : "");
        Poser(racine, "AFFAIRE/TOTAL/CREDIT", debit - credit < 0 ? string.Format(Fr, formatMontant, credit - debit) : "");
        var solde = debit - credit;

        // --- Le milieu et le coupon (GenererInfoFactureComplement, Facture.cs:1675-1833).
        await ComplementAsync(cn, racine, f, client, auteur, articles, idAffaire, demande.Id, solde, symbole, franc, ct);
        // --- La publicite (GenererFluxInfoFacture, Facture.cs:1651-1667).
        var pub = client.Type == "C"
            ? (await ParametreAsync(cn, "GRPAR_PUB_COMPTE_LIGNE1", ct), await ParametreAsync(cn, "GRPAR_PUB_COMPTE_LIGNE2", ct))
            : (await ParametreAsync(cn, "GRPAR_PUB_DIVERS_LIGNE1", ct), await ParametreAsync(cn, "GRPAR_PUB_DIVERS_LIGNE2", ct));
        Poser(racine, "FACTURE/PUBLICITE/TEXTEPUB", string.IsNullOrEmpty(pub.Item2) ? pub.Item1 : pub.Item1 + "|" + pub.Item2);
        return new Flux(document, null);
    }

    private static async Task<List<Mouvement>> SyntheseAsync(Lecture cn, LigneFacture f, List<Article> articles, int idAffaire, string symbole, bool franc,
                                                             DateTime maintenant, CancellationToken ct)
    {
        var formatLigne = franc ? "{0:# ### ##0 " + symbole + "}" : "{0:# ### ##0.00 " + symbole + "}";
        var formatSimple = franc ? "{0:N0} " : "{0:N} ";
        var lignes = new List<Mouvement>();
        decimal debit = 0, credit = 0, montant = 0;
        if (articles.Count > 0)
        {
            montant = (decimal)MontantTtc(articles);
            lignes.Add(new Mouvement(f.Creation, (montant < 0 ? "Avoir N° " : "Facture N° ") + f.Numero, string.Format(Fr, formatLigne, montant), "", false));
        }
        debit += montant;
        // Les autres factures de l'affaire pour le meme client (Affaire.Factures : FACTURE jointe a DEMANDE par son numero, DMND_ID_AFFRE).
        await using (var cmd = cn.Commande("""
            SELECT f.FACTU_NUMERO_FACTURE, f.FACTU_DATE_CREATION, ISNULL(f.FACTU_MONTANT_TTC, 0)
            FROM v2.FACTURE AS f INNER JOIN v2.DEMANDE AS d ON d.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE
            WHERE d.DMND_ID_AFFRE = @a AND f.FACTU_ID_CLIEN = @c AND f.FACTU_NUMERO_FACTURE <> @n
            ORDER BY f.FACTU_NUMERO_FACTURE
            """))
        {
            cmd.Parameters.AddWithValue("@a", idAffaire);
            cmd.Parameters.AddWithValue("@c", f.IdClient);
            cmd.Parameters.AddWithValue("@n", f.Numero);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var m = r.GetDecimal(2);
                debit += m;
                lignes.Add(new Mouvement(r.GetDateTime(1), (m < 0 ? "Avoir N° " : "Facture N° ") + r.GetString(0), string.Format(Fr, formatLigne, m), "", false));
            }
        }
        // Les encaissements de l'affaire, et de chacun ses ventilations sur l'affaire pour le client de la facture.
        var encaissements = new List<(int Id, decimal Montant, string Titre, string Source, string IdExterne, string Payeur, string Mode)>();
        await using (var cmd = cn.Commande("""
            SELECT e.ENCMT_ID_ENCMT, ISNULL(e.ENCMT_MONTANT, 0), ISNULL(e.ENCMT_NUMERO_TITRE, ''), ISNULL(e.ENCMT_EXT_SOURCE, ''), ISNULL(e.ENCMT_EXT_ID, ''),
                   ISNULL(e.ENCMT_DESIGNATION_PAYEUR, ''), ISNULL(mp.R_MODEPAIEME_LIBELLE_ECRAN, '')
            FROM v2.ENCAISSEMENT AS e LEFT JOIN v2.MODE_PAIEMENT AS mp ON mp.R_MODEPAIEME_VALEUR = e.ENCMT_MODE_PAIEMENT
            WHERE e.ENCMT_ID_ENCMT IN (SELECT v.VENTI_ID_ENCMT FROM v2.VENTILATION AS v WHERE v.VENTI_ID_AFFRE = @a)
            ORDER BY e.ENCMT_ID_ENCMT
            """))
        {
            cmd.Parameters.AddWithValue("@a", idAffaire);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                encaissements.Add((r.GetInt32(0), r.GetDecimal(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6)));
        }
        foreach (var e in encaissements)
        {
            var ventilations = new List<(int Affaire, int Client, decimal Montant, DateTime Date)>();
            await using (var cmd = cn.Commande("""
                SELECT ISNULL(VENTI_ID_AFFRE, 0), ISNULL(VENTI_ID_CLIEN, 0), ISNULL(VENTI_MONTANT, 0), VENTI_DATE_VENTILATION
                FROM v2.VENTILATION WHERE VENTI_ID_ENCMT = @e ORDER BY VENTI_ID_VENTI
                """))
            {
                cmd.Parameters.AddWithValue("@e", e.Id);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) ventilations.Add((r.GetInt32(0), r.GetInt32(1), r.GetDecimal(2), r.IsDBNull(3) ? DateTime.MinValue : r.GetDateTime(3)));
            }
            foreach (var v in ventilations.Where(v => v.Affaire == idAffaire && v.Client == f.IdClient))
            {
                var libelle = ventilations.Count == 1 || e.Source == "INPI"
                    ? e.Mode
                    : $"Ventilation sur {e.Mode} (montant total : {string.Format(Fr, formatLigne, e.Montant)})";
                if (e.Titre != "") libelle += $" N° {e.Titre}";
                else if (e.Source != "" && e.IdExterne != "") libelle += $" N° {e.IdExterne}";
                if (e.Payeur != "") libelle += $" ({e.Payeur})";
                credit += v.Montant;
                lignes.Add(new Mouvement(v.Date, libelle, "", string.Format(Fr, formatLigne, v.Montant), false));
            }
        }
        // Les articles tarifes d'autres demandes de l'affaire : RIG v2 ne les ajoute jamais (Facture.cs:1196-1222 : ils sont pris dans
        // Affaire.ListeArticlesUtilises, que la condition exige vide pour leur demande).
        lignes.Add(new Mouvement(maintenant, "Solde de l'affaire", string.Format(Fr, formatSimple, debit), string.Format(Fr, formatSimple, credit), true));
        return [.. lignes.OrderBy(l => l.Date)];
    }

    /// <summary>Le montant TTC d'une facture recalcule sur ses articles (Facture.CalculMontantTTC(), Facture.cs:1290-1308), en decimal puis double.</summary>
    private static double MontantTtc(List<Article> articles)
    {
        decimal ttc = 0;
        if (articles.Count > 0)
            foreach (var taux in articles.Select(a => a.TauxTva).Distinct())
                ttc += articles.Where(a => a.Puht > 0 && a.TauxTva == taux).Sum(a => a.Puht * a.Quantite) * (decimal)(1 + (taux / 100));
        ttc += articles.Where(a => a.Bodacc != 0 || a.Inpi != 0 || a.Autre != 0).Sum(a => a.Inpi + a.Bodacc + a.Autre);
        return (double)ttc;
    }

    private static void AjouterTva(double[,] t, double taux, double ht)
    {
        if (ht == 0) return;
        for (var i = 0; i < 5; i++)
        {
            if (t[i, 0] == 0 && t[i, 1] == 0 && t[i, 2] == 0)
            {
                (t[i, 0], t[i, 1], t[i, 2]) = (taux, ht, taux / 100 * ht);
                break;
            }
            if (t[i, 0] == taux)
            {
                t[i, 1] += ht;
                t[i, 2] = taux / 100 * t[i, 1];
                break;
            }
        }
    }

    private static async Task ComplementAsync(Lecture cn, XElement racine, LigneFacture f, (string Type, string Abrege, string NumeroCompte) client,
        string auteur, List<Article> articles, int idAffaire, int idDemande, double solde, string symbole, bool franc, CancellationToken ct)
    {
        var format = (franc ? "{0:N0} " : "{0:N} ") + symbole;
        string Montant(double m) => string.Format(Fr, format, m);
        var texte = "";
        if (client.Type.ToLowerInvariant() != "c")
        {
            decimal? walli = null, inpi = null;
            await using (var cmd = cn.Commande("SELECT AFFRE_WALLI_MONTANT_TTC, AFFRE_INPI_MONTANT_TTC FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = @a"))
            {
                cmd.Parameters.AddWithValue("@a", idAffaire);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct)) (walli, inpi) = (r.IsDBNull(0) ? null : r.GetDecimal(0), r.IsDBNull(1) ? null : r.GetDecimal(1));
            }
            var ventilationsInpi = await CompterAsync(cn, """
                SELECT COUNT(*) FROM v2.VENTILATION AS v INNER JOIN v2.INPI_REVERSEMENTS AS i ON i.INPIRV_ID_ENCMT = v.VENTI_ID_ENCMT WHERE v.VENTI_ID_AFFRE = @a
                """, idAffaire, ct);
            var montantWalli = walli is { } w ? (double)w : 0;
            var montantInpi = inpi is not { } ip || ventilationsInpi > 0 ? 0 : (double)ip;
            var rompu = double.TryParse(await ParametreAsync(cn, "GRPAR_ROMPU", ct), NumberStyles.Number, CultureInfo.InvariantCulture, out var ro) ? ro : 0;
            if (Math.Abs(solde) >= rompu)
            {
                var txtMontant = Montant(Math.Abs(solde));
                if (solde - montantWalli - montantInpi > 0.05)
                {
                    if (montantWalli > 0 && ventilationsInpi == 0)
                    {
                        texte = "En attente d'un versement de " + Montant(Math.Abs(montantWalli)) + " par portefeuille électronique" + Environment.NewLine;
                        txtMontant = Montant(Math.Abs(solde - montantWalli));
                    }
                    if (montantInpi > 0 && ventilationsInpi == 0)
                    {
                        texte = "En attente d'un versement de " + Montant(Math.Abs(montantInpi)) + " par guichet-unique.inpi.fr" + Environment.NewLine;
                        txtMontant = Montant(Math.Abs(solde - montantInpi));
                    }
                    texte += "Facture à régler, montant restant dû : ";
                    Poser(racine, "FACTURE/MILIEU/MONTANT", txtMontant);
                    Poser(racine, "FACTURE/BAS/MONTANT", txtMontant);
                    if (await GreffeEditions.ReglageAsync(cn.Base, "PAIEMENT_EN_LIGNE", cn.Transaction, ct) is { Length: > 0 } url)
                        Poser(racine, "FACTURE/MILIEU/INFO_PAIEMENT", Environment.NewLine + "Règlement complémentaire de " + txtMontant + " sur " + url
                            + " rubrique « Payer en ligne », ou par chèque adressé au greffe" + Environment.NewLine);
                }
                else
                {
                    var demandesFacture = articles.Select(a => a.NumDemande).Distinct().ToHashSet(StringComparer.Ordinal);
                    var demandesAffaire = new List<(string Numero, string Etat)>();
                    await using (var cmd = cn.Commande("""
                        SELECT ISNULL(DMND_NUM_DEMANDE, ''), ISNULL(DMND_ETAT_DEMANDE, '') FROM v2.DEMANDE WHERE DMND_ID_AFFRE = @a ORDER BY DMND_ID_DMND
                        """))
                    {
                        cmd.Parameters.AddWithValue("@a", idAffaire);
                        await using var r = await cmd.ExecuteReaderAsync(ct);
                        while (await r.ReadAsync(ct)) demandesAffaire.Add((r.GetString(0), r.GetString(1)));
                    }
                    // « !("T,V,R,O,X").Contains(etat) » : une demande sans etat (« ») est aussi ecartee, comme dans RIG v2.
                    static bool Ouverte(string etat) => !"T,V,R,O,X".Contains(etat, StringComparison.Ordinal);
                    var autres = demandesAffaire.Where(d => Ouverte(d.Etat) && !demandesFacture.Contains(d.Numero)).ToList();
                    if (autres.Count == 0)
                    {
                        if (montantWalli > 0 && ventilationsInpi == 0)
                        {
                            texte = "En attente d'un versement de " + Montant(Math.Abs(montantWalli > solde ? solde : montantWalli)) + " par portefeuille électronique"
                                    + Environment.NewLine + "Vous n'avez rien à payer" + Environment.NewLine;
                            if (Math.Abs(montantWalli - solde) > 0.05)
                                texte += "Pour information, " + Montant(Math.Abs(montantWalli - solde)) + " sera reversé sur votre portefeuille électronique";
                        }
                        else if (montantInpi > 0 && ventilationsInpi == 0)
                        {
                            texte = "En attente d'un versement de " + Montant(Math.Abs(montantInpi > solde ? solde : montantInpi)) + " par guichet-unique.inpi.fr"
                                    + Environment.NewLine + "Vous n'avez rien à payer" + Environment.NewLine;
                            if (Math.Abs(montantInpi - solde) > 0.05
                                && ventilationsInpi == await CompterAsync(cn, "SELECT COUNT(*) FROM v2.VENTILATION WHERE VENTI_ID_AFFRE = @a", idAffaire, ct))
                                texte += "Le remboursement vous sera reversé par le site guichet-unique.inpi.fr";
                        }
                        else
                        {
                            texte = "Facture soldée, montant à rembourser : ";
                            Poser(racine, "FACTURE/MILIEU/MONTANT", txtMontant);
                        }
                    }
                    else
                    {
                        var reservees = demandesAffaire.Where(d => d.Numero != f.NumDemande && Ouverte(d.Etat)).Select(d => d.Numero).ToList();
                        if (autres.Count > 1)
                            texte = $"Facture soldée, le montant disponible {txtMontant} est reservé pour les demandes {string.Join(", ", reservees)}";
                        else texte = $"Facture soldée, le montant disponible {txtMontant} est reservé pour la demande {reservees.FirstOrDefault()}";
                    }
                    Poser(racine, "FACTURE/BAS/MONTANT", (franc ? "0 " : "0,00 ") + symbole);
                }
            }
            else
            {
                texte = "Facture soldée";
                if (montantInpi > 0 && ventilationsInpi == 0) texte += Environment.NewLine + "Le remboursement vous sera reversé par le site guichet-unique.inpi.fr";
                // Inverse dans RIG v2 (Facture.cs:1793-1794) : « 0 » en euros, « 0,00 » en francs. Repris tel quel.
                Poser(racine, "FACTURE/BAS/MONTANT", (franc ? "0,00 " : "0 ") + symbole);
            }
        }
        else
        {
            texte = "Facture portée à votre compte";
            Poser(racine, "FACTURE/BAS/MONTANT", "En compte");
        }
        Poser(racine, "FACTURE/MILIEU/TEXTE", texte);
        Poser(racine, "FACTURE/BAS/CORRES", auteur);
        var adresseGreffe = await ParametreAsync(cn, "GRPAR_GREFFE_ADR_COMPLETE", ct);
        var tvaIntra = await ParametreAsync(cn, "GRPAR_NUM_TVA_INTRACOMM", ct);
        Poser(racine, "FACTURE/BAS/DESIGNATION_COMPLETE", adresseGreffe + (string.IsNullOrEmpty(tvaIntra) ? "" : "|N° TVA intracommunautaire : " + tvaIntra));
        if (await GreffeEditions.ReglageAsync(cn.Base, "FACTU_EPAIEMENT", cn.Transaction, ct) == "1")
        {
            // Le n° ePaiement : les 6 derniers chiffres hexadecimaux du SHA-1 de l'identifiant de la demande (Facture.cs:1821-1831).
            var sha1 = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(idDemande.ToString(CultureInfo.InvariantCulture))));
            Poser(racine, "FACTURE/BAS/EPAIEMENTLIB", "N° ePaiement…...");
            Poser(racine, "FACTURE/BAS/EPAIEMENT", (sha1.Length > 6 ? sha1[^6..] : sha1).ToUpperInvariant());
        }
    }

    /// <summary>AddOrUpdateRigNode de RIG v2 (Facture.cs:33-62) : l'etape, l'operation et l'ULT de <paramref name="chemin"/>, crees au besoin.</summary>
    private static void Poser(XElement racine, string chemin, string? valeur)
    {
        var p = chemin.Split('/');
        var etape = racine.Elements("ETAPE").FirstOrDefault(e => (string?)e.Attribute("LIBELLE") == p[0]);
        if (etape is null) racine.Add(etape = new XElement("ETAPE", new XAttribute("LIBELLE", p[0])));
        var operation = etape.Elements("OPERATION").FirstOrDefault(o => (string?)o.Attribute("LIBELLE") == p[1]);
        if (operation is null) etape.Add(operation = new XElement("OPERATION", new XAttribute("LIBELLE", p[1])));
        var ult = operation.Elements("ULT").FirstOrDefault(u => (string?)u.Attribute("LIBELLE") == p[2]);
        if (ult is null) operation.Add(ult = new XElement("ULT", new XAttribute("LIBELLE", p[2])));
        ult.Value = valeur ?? "";
    }

    private static string PremiereLettreEnMajuscule(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        s = s.Trim();
        return s[..1].ToUpper(CultureInfo.GetCultureInfo("fr-FR")) + s[1..];
    }

    // ---------------------------------------------------------------------------------------------------------- lectures de la base V3

    private static async Task<LigneFacture?> FactureAsync(Lecture cn, string numero, CancellationToken ct)
    {
        await using var cmd = cn.Commande("""
            SELECT FACTU_NUMERO_FACTURE, ISNULL(FACTU_NUM_DEMANDE, ''), FACTU_DATE_CREATION, FACTU_DATE_COMPTABILISATION, ISNULL(FACTU_MONTANT_TTC, 0),
                   ISNULL(FACTU_DESIGNATION_FACTURATION, ''), ISNULL(FACTU_LIGNE_ADRESSE_FACTURATION, ''), ISNULL(FACTU_SUITE_ADRESSE_FACTURATION, ''),
                   ISNULL(FACTU_CODE_POSTAL_FACTURATION, ''), ISNULL(FACTU_LOCALITE_POSTALE_FACTURATION, ''), ISNULL(FACTU_PAYS_FACTURATION, ''),
                   ISNULL(FACTU_REFERENCES_CLIENT, ''), ISNULL(FACTU_ALATTENTION, ''), ISNULL(FACTU_ID_CLIEN, 0), FACTU_ID_ADRBS, FACTU_ID_UTLST
            FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE = @n
            """);
        cmd.Parameters.AddWithValue("@n", numero);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new LigneFacture(r.GetString(0), r.GetString(1), r.GetDateTime(2), r.IsDBNull(3) ? null : r.GetDateTime(3), r.GetDecimal(4), r.GetString(5),
            r.GetString(6), r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12), r.GetInt32(13),
            r.IsDBNull(14) ? null : r.GetInt32(14), r.IsDBNull(15) ? null : r.GetInt32(15));
    }

    private sealed record AdresseBase(string TypeSpecial, string ValeurSpecial, string PreAdresse, string NumeroVoie, string Complement, string TypeVoie,
        string NomVoie, string BoitePostale, string SuiteAdresse, string CodePostal, string Localite, string Cedex);

    /// <summary>L'adresse de base de la facture (ADRESSE_BASE de RIG v2, reprise en rcs.Adresse sous le meme identifiant) ; le type de voie en
    /// clair (TYPE_VOIE.Libelle, rogne ; vide s'il n'existe pas).</summary>
    private static async Task<AdresseBase?> AdresseAsync(Lecture cn, int id, CancellationToken ct)
    {
        await using var cmd = cn.Commande("""
            SELECT ISNULL(a.TypeSpecial, ''), ISNULL(a.ValeurSpecial, ''), ISNULL(a.PreAdresse, ''), ISNULL(a.NumeroVoie, ''), ISNULL(a.ComplementNumero, ''),
                   ISNULL(LTRIM(RTRIM(t.Libelle)), ''), ISNULL(a.NomVoie, ''), ISNULL(a.BoitePostale, ''), ISNULL(a.SuiteAdresse, ''),
                   ISNULL(a.CodePostal, ''), ISNULL(a.Localite, ''), ISNULL(a.Cedex, '')
            FROM rcs.Adresse AS a LEFT JOIN ref.TypeVoie AS t ON t.Code = a.TypeVoie
            WHERE a.Id = @id
            """);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new AdresseBase(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6),
            r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11));
    }

    private static async Task<(string Type, string Abrege, string NumeroCompte)?> ClientAsync(Lecture cn, int id, CancellationToken ct)
    {
        await using var cmd = cn.Commande("SELECT ISNULL(Type, ''), ISNULL(Abrege, ''), ISNULL(NumeroCompte, '') FROM rec.Client WHERE Id = @id");
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetString(0), r.GetString(1), r.GetString(2)) : null;
    }

    /// <summary>Le correspondant du coupon : l'auteur de la facture (UTILISATEUR de RIG v2, repris en soc.Compte par son IdV2), « civilite nom »
    /// (Utilisateur.CiviliteNom, rogne) ; ses initiales si le reglage INITIALES_POUR_INTERLOCUTEUR vaut 1 -- la V3 ne les a pas reprises : elle
    /// rend alors son abrege (ecart nomme ; le reglage vaut 0 sur RIG_DEV).</summary>
    private static async Task<string?> AuteurAsync(Lecture cn, int idV2, CancellationToken ct)
    {
        var initiales = await GreffeEditions.ReglageAsync(cn.Base, "INITIALES_POUR_INTERLOCUTEUR", cn.Transaction, ct) == "1";
        await using var cmd = cn.Commande("SELECT TOP (1) ISNULL(Civilite, ''), ISNULL(Nom, ''), ISNULL(Abrege, '') FROM soc.Compte WHERE IdV2 = @id ORDER BY Id");
        cmd.Parameters.AddWithValue("@id", idV2);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return initiales ? r.GetString(2) : string.Concat(r.GetString(0), " ", r.GetString(1)).Trim();
    }

    /// <summary>La demande de la facture (par son numero ; la plus ancienne si la base en porte deux) : son identifiant et son affaire.</summary>
    private static async Task<(int Id, int? IdAffaire)?> DemandeAsync(Lecture cn, string numero, CancellationToken ct)
    {
        await using var cmd = cn.Commande("SELECT TOP (1) DMND_ID_DMND, DMND_ID_AFFRE FROM v2.DEMANDE WHERE DMND_NUM_DEMANDE = @n ORDER BY DMND_ID_DMND");
        cmd.Parameters.AddWithValue("@n", numero);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1)) : null;
    }

    private static async Task<List<Article>> ArticlesAsync(Lecture cn, string numero, CancellationToken ct)
    {
        var liste = new List<Article>();
        await using var cmd = cn.Commande("""
            SELECT ARTUT_ID_ARTUT, ISNULL(ARTUT_CODE_ARTICLE, ''), ISNULL(ARTUT_LIBELLE, ''), ISNULL(ARTUT_COMMENTAIRE, ''), ISNULL(ARTUT_PRIX_UHT, 0),
                   ISNULL(ARTUT_QUANTITE, 0), ISNULL(ARTUT_TAUX_TVA, 0), ISNULL(ARTUT_MONTANT_INPI, 0), ISNULL(ARTUT_MONTANT_BODACC, 0),
                   ISNULL(ARTUT_MONTANT_AUTRE, 0), ARTUT_DATE_CREATION, ISNULL(ARTUT_NUM_DEMANDE, '')
            FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE = @n ORDER BY ARTUT_ID_ARTUT
            """);
        cmd.Parameters.AddWithValue("@n", numero);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            liste.Add(new Article(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDecimal(4), Convert.ToInt32(r.GetValue(5), CultureInfo.InvariantCulture),
                Convert.ToDouble(r.GetValue(6), CultureInfo.InvariantCulture), r.GetDecimal(7), r.GetDecimal(8), r.GetDecimal(9),
                r.IsDBNull(10) ? DateTime.MinValue : r.GetDateTime(10), r.GetString(11)));
        return liste;
    }

    private static async Task<Origine?> OrigineAsync(Lecture cn, Article a, CancellationToken ct)
    {
        var code = a.Code.Length > 6 && a.Code.StartsWith("LIBRE#", StringComparison.Ordinal) ? "LIBRE" : a.Code;
        await using var cmd = cn.Commande("""
            SELECT TOP (1) ISNULL(LTRIM(RTRIM(ARTCL_TYPE_ARTICLE)), ''), ISNULL(ARTCL_REGROUPE_FACTURE, 0) FROM v2.ARTICLE
            WHERE ARTCL_CODE_ARTICLE_RIG = @c AND ARTCL_DATE_APPLICATION <= @d AND ARTCL_STATUT = 'A' ORDER BY ARTCL_DATE_APPLICATION DESC
            """);
        cmd.Parameters.AddWithValue("@c", code);
        cmd.Parameters.AddWithValue("@d", a.Creation);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new Origine(r.GetString(0), r.GetBoolean(1)) : null;
    }

    /// <summary>Le code imprime d'un article : la nomenclature de l'article du tarif en vigueur aujourd'hui (Article.GetArticleNomencalutre), sinon son code.</summary>
    private static async Task<string> NomenclatureAsync(Lecture cn, string code, CancellationToken ct)
    {
        await using var cmd = cn.Commande("""
            SELECT TOP (1) ARTCL_NOMENCLATURE FROM v2.ARTICLE
            WHERE ARTCL_CODE_ARTICLE_RIG = @c AND ARTCL_DATE_APPLICATION <= GETDATE() AND ARTCL_STATUT = 'A' ORDER BY ARTCL_DATE_APPLICATION DESC
            """);
        cmd.Parameters.AddWithValue("@c", code);
        return await cmd.ExecuteScalarAsync(ct) is string n && n.Length > 0 ? n : code;
    }

    private static async Task<string?> PaysAsync(Lecture cn, string code, CancellationToken ct)
    {
        await using var cmd = cn.Commande("SELECT TOP (1) Libelle FROM ref.Pays WHERE Code = @c");
        cmd.Parameters.AddWithValue("@c", code);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>Le symbole de la monnaie du greffe et son adresse (CODE_GREFFE.GetAdresseComplete(« | »), CODE_GREFFE.cs:293-356).</summary>
    private static async Task<(string Symbole, string AdresseComplete)> CodeGreffeAsync(Lecture cn, string code, CancellationToken ct)
    {
        await using var cmd = cn.Commande("""
            SELECT ISNULL(m.Symbole, ''), ISNULL(g.NumeroVoie, ''), ISNULL(g.ComplementNumero, ''),
                   ISNULL(t.Libelle, ''), ISNULL(g.NomVoie, ''), ISNULL(g.BoitePostale, ''),
                   ISNULL(g.SuiteAdresse, ''), ISNULL(g.CodePostal, ''), ISNULL(g.LocalitePostale, ''),
                   ISNULL(g.Cedex, ''), ISNULL(g.Pays, ''), ISNULL(p.Libelle, '')
            FROM ref.Greffe AS g
            LEFT JOIN ref.Monnaie AS m ON m.Code = g.Monnaie
            LEFT JOIN ref.TypeVoie AS t ON t.Code = g.TypeVoie
            LEFT JOIN ref.Pays AS p ON p.Code = g.Pays
            WHERE g.Code = @c
            """);
        cmd.Parameters.AddWithValue("@c", code);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return ("", "");
        string S(int i) => r.GetString(i);
        var resultat = "";
        var ligne2 = (S(1).Trim() != "" ? S(1).Trim() + " " : "") + (S(2) != "" ? S(2).Trim() + " " : "") + (S(3) != "" ? S(3).Trim() + " " : "") + (S(4) != "" ? S(4).Trim() : "");
        if (ligne2 != "") resultat += ligne2.Trim() + "|";
        var ligne3 = (S(5) != "" ? "BP " + S(5).Trim() + " " : "") + (S(6) != "" ? S(6).Trim() : "");
        if (ligne3 != "") resultat += ligne3.Trim() + "|";
        var ligne4 = (S(7) != "" ? S(7).Trim() + " " : "") + (S(8) != "" ? S(8).Trim() + " " : "") + (S(9) != "" ? "CEDEX " + S(9).Trim() + " " : "");
        if (ligne4 != "") resultat += ligne4.Trim() + "|";
        if (S(10) != "" && S(10) != "FRA" && S(11).Trim() != "") resultat += S(11).Trim() + "|";
        return (S(0), resultat.Trim());
    }

    /// <summary>Un parametre du greffe (GREFFE_PARAMETRE de RIG v2, repris en soc.ParametreGreffe, SOC-003) ; vide s'il n'existe pas.</summary>
    private static async Task<string> ParametreAsync(Lecture cn, string colonne, CancellationToken ct)
    {
        await using var cmd = cn.Commande("SELECT TOP (1) CONVERT(nvarchar(4000), Valeur) FROM soc.ParametreGreffe WHERE Colonne = @c");
        cmd.Parameters.AddWithValue("@c", colonne);
        return await cmd.ExecuteScalarAsync(ct) as string ?? "";
    }

    private static async Task<int> CompterAsync(Lecture cn, string requete, int idAffaire, CancellationToken ct)
    {
        await using var cmd = cn.Commande(requete);
        cmd.Parameters.AddWithValue("@a", idAffaire);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    // ======================================================================================================== 2. LE DOCUMENT (la maquette)

    /// <summary>
    /// La valeur d'un champ comme la fusion Aspose de RIG v2 la lit dans le flux (OperationMailMergeDataSource.GetValue, Outils\DLL\RigFusionLot1\
    /// ASPOSE\XML\OperationMailMergeDataSource.cs:31-40) : decodee comme une URL (un « + » devient un blanc), « | » passe a la ligne, les blancs
    /// reduits a un seul, rognee. Rend ses lignes.
    /// </summary>
    public static string[] Champ(XElement? operation, string champ)
    {
        var ult = operation?.Elements("ULT").FirstOrDefault(u => (string?)u.Attribute("LIBELLE") == champ.ToUpperInvariant());
        if (ult is null) return [];
        var v = HttpUtility.UrlDecode(ult.Value).Replace("|", "\v", StringComparison.Ordinal);
        v = Regex.Replace(v, "( |\n|\t)+", " ").Trim();
        return [.. v.Split('\v', '\r').Select(l => l.Trim()).Where(l => l.Length > 0)];
    }

    private static string Un(XElement? operation, string champ) => string.Join(" ", Champ(operation, champ));

    private static IEnumerable<XElement> Operations(XDocument flux, string etape, string operation)
        => flux.Root!.Elements("ETAPE").Where(e => (string?)e.Attribute("LIBELLE") == etape)
               .Elements("OPERATION").Where(o => (string?)o.Attribute("LIBELLE") == operation);

    // Les polices : Times New Roman (le corps, comme la maquette) et Arial (les mentions des decrets). Le titre du greffe de la maquette est en
    // Garamond gras italique espace : le resolveur de polices de PDFsharp ne connait pas Garamond (« No appropriate font found for family name
    // 'Garamond' », mesure le 19/12/2026, GARA*.TTF installes) ; il est en Times New Roman gras italique (ecart de forme, aucun mot ne change).
    private static XFont Times(double taille, XFontStyleEx style = XFontStyleEx.Regular) => new("Times New Roman", taille, style);

    // Les chasses de Garamond gras (GARABD.TTF de Windows, en em, lues avec fontTools le 19/12/2026) des caracteres d'un nom de greffe : la
    // maquette aligne ce nom a droite sur une tabulation a points de conduite, et le nombre de points depend de sa largeur en Garamond.
    private static readonly Dictionary<char, double> ChassesGaramondGras = new()
    {
        ['A'] = 0.65625, ['B'] = 0.67725, ['C'] = 0.67725, ['D'] = 0.78125, ['E'] = 0.70850, ['F'] = 0.61475, ['G'] = 0.72900, ['H'] = 0.86475,
        ['I'] = 0.39600, ['J'] = 0.375, ['K'] = 0.67725, ['L'] = 0.63525, ['M'] = 0.91650, ['N'] = 0.84375, ['O'] = 0.79150, ['P'] = 0.61475,
        ['Q'] = 0.79150, ['R'] = 0.69775, ['S'] = 0.51025, ['T'] = 0.6875, ['U'] = 0.76025, ['V'] = 0.66650, ['W'] = 0.89600, ['X'] = 0.6875,
        ['Y'] = 0.65625, ['Z'] = 0.66650, [' '] = 0.25, ['-'] = 0.33350, ['\''] = 0.28125, ['.'] = 0.26025,
        ['À'] = 0.65625, ['Â'] = 0.65625, ['Ç'] = 0.67725, ['É'] = 0.70850, ['È'] = 0.70850, ['Ê'] = 0.70850, ['Ë'] = 0.70850, ['Î'] = 0.39600,
        ['Ï'] = 0.39600, ['Ô'] = 0.79150, ['Ù'] = 0.76025, ['Û'] = 0.76025, ['Ü'] = 0.76025,
    };

    /// <summary>
    /// Le nombre de points de conduite devant le nom du greffe, comme la maquette les imprime : le nom (Garamond gras 17, lettres espacees de
    /// 2 points) finit a 465,4 points ; les points (Garamond 7 : 0,21875 em, 1,53 point) remplissent depuis 72 points jusqu'a 6 points avant lui.
    /// Mesure sur les factures de RIG_DEV (GRENOBLE : nom de 351 a 465 points, 178 points de conduite de 72 a 344) ; un caractere hors de la
    /// table compte comme un « N ».
    /// </summary>
    internal static int PointsDeConduite(string nom)
    {
        var largeur = nom.ToUpperInvariant().Sum(c => (ChassesGaramondGras.TryGetValue(c, out var w) ? w : 0.84375) * 17 + 2);
        return Math.Max(0, (int)Math.Floor((465.4 - largeur - 72 - 6) / (0.21875 * 7)));
    }

    // La largeur d'un texte, pour placer ce qui s'aligne sur lui (le renvoi « (1) », le nom du greffe et ses points de conduite). Un contexte de
    // mesure de PDFsharp, partage : cree apres le premier DocumentPdf (son constructeur statique regle les polices de Windows).
    private static XGraphics? _mesure;
    private static readonly Lock VerrouMesure = new();

    private static double Largeur(string texte, XFont police)
    {
        lock (VerrouMesure)
        {
            _mesure ??= XGraphics.CreateMeasureContext(new XSize(DocumentPdf.Largeur, DocumentPdf.Hauteur), XGraphicsUnit.Point, XPageDirection.Downwards);
            return _mesure.MeasureString(texte, police).Width;
        }
    }

    /// <summary>
    /// Le PDF de la facture : la maquette FACT_3_IMP.docx (Commun, 16/10/2026) remplie par <paramref name="flux"/>. <paramref name="nomGreffe"/> :
    /// le nom du greffe en majuscules du haut de page (PARAM_EDITIONS.PRMED_NOM_MAJ, le champ NomMaj) ; <paramref name="personnalisation"/> :
    /// l'observation de l'edition (DMNED_OBSERVATION), imprimee sous le milieu. Les en-tete et pied de page se repetent sur chaque page.
    /// </summary>
    public static byte[] Pdf(XDocument flux, string nomGreffe, string? personnalisation)
    {
        using var mesure = new DocumentPdf("", "");
        var pages = Dessiner(mesure, flux, nomGreffe, personnalisation, 0);
        using var doc = new DocumentPdf($"Facture {Un(Operations(flux, "FACTURE", "TITRE").FirstOrDefault(), "NUMERO")}", Maquette);
        Dessiner(doc, flux, nomGreffe, personnalisation, pages);
        return doc.Enregistrer();
    }

    /// <summary>Le bas du corps d'une page : au-dela, la suite passe a la page suivante (le pied commence a 690 points).</summary>
    private const double BasDuCorps = 680;

    private static int Dessiner(DocumentPdf doc, XDocument flux, string nomGreffe, string? personnalisation, int total)
    {
        var titre = Operations(flux, "FACTURE", "TITRE").FirstOrDefault();
        var bas = Operations(flux, "FACTURE", "BAS").FirstOrDefault();
        var milieu = Operations(flux, "FACTURE", "MILIEU").FirstOrDefault();
        var publicite = Operations(flux, "FACTURE", "PUBLICITE").FirstOrDefault();
        var adresse = Operations(flux, "CLIENT", "ADRESSE").FirstOrDefault();
        var totaux = Operations(flux, "TOTAL ARTICLE", "TOTAL").FirstOrDefault();
        var page = 0;

        void Page()
        {
            doc.NouvellePage();
            page++;
            EnTete(doc, titre, nomGreffe);
            Pied(doc, titre, bas, adresse, publicite, page, total);
        }

        Page();
        var normal = Times(10);
        var gras = Times(10, XFontStyleEx.Bold);
        // Le destinataire : l'adresse complete, puis « A l'attention de ».
        var y = 177.5;
        foreach (var l in Champ(adresse, "ADRESSE_COMPLETE").Concat(Champ(adresse, "ALATTENTION")))
        {
            doc.Texte(362, y, l, normal);
            y += 11.5;
        }
        y += 29.5;
        doc.Texte(71, y, "Référence", gras);
        doc.Texte(124, y, ":", gras);
        doc.Texte(132, y, Un(adresse, "REFERENCE"), gras);
        y += 11.5;
        doc.Texte(71, y, "Client", gras);
        doc.Texte(124, y, ":", gras);
        doc.Texte(132, y, Un(adresse, "ABREGE"), gras);
        y += 14;

        // Le tableau des articles. Colonnes : Decret, Libelle, Qte, Prix unitaire, Montant HT, Debours.
        double[] bords = [42, 92, 382, 412, 458, 503, 551];
        void EnTeteArticles()
        {
            doc.Cadre(bords[0], y, bords[^1] - bords[0], 28);
            for (var i = 1; i < bords.Length - 1; i++) doc.Trait(bords[i], y, bords[i], y + 28);
            doc.Texte(bords[0], y + 9, "Décret", gras, 39, XStringAlignment.Center);
            doc.Texte(82, y + 10, "*", Times(6));
            doc.Texte(94, y + 9, "Libellé", gras);
            doc.Texte(bords[2], y + 9, "Qté", gras, bords[3] - bords[2], XStringAlignment.Center);
            doc.Texte(bords[3], y + 3, "Prix", gras, bords[4] - bords[3], XStringAlignment.Center);
            doc.Texte(bords[3], y + 15, "Unitaire", gras, bords[4] - bords[3], XStringAlignment.Center);
            doc.Texte(bords[4], y + 3, "Montant", gras, bords[5] - bords[4], XStringAlignment.Center);
            doc.Texte(bords[4], y + 15, "HT", gras, bords[5] - bords[4], XStringAlignment.Center);
            doc.Texte(bords[5], y + 3, "Débours", gras, bords[6] - bords[5], XStringAlignment.Center);
            y += 28;
        }
        EnTeteArticles();
        var petite = Times(7);
        var libellePolice = Times(8);
        // Le titre d'un groupe d'articles (le champ TEXTE, articles de type TI) est en gras dans la maquette.
        var titrePolice = Times(8, XFontStyleEx.Bold);
        foreach (var ligne in Operations(flux, "ARTICLE", "LIGNE"))
        {
            var lignes = Champ(ligne, "LIBELLE").SelectMany(l => doc.Couper(l, libellePolice, bords[2] - bords[1] - 4).Select(c => (Texte: c, Police: libellePolice)))
                .Concat(Champ(ligne, "TEXTE").SelectMany(l => doc.Couper(l, titrePolice, bords[2] - bords[1] - 4).Select(c => (Texte: c, Police: titrePolice))))
                .ToList();
            var hauteur = Math.Max(1, lignes.Count) * 9.3 + 2;
            if (y + hauteur > BasDuCorps)
            {
                Page();
                y = 160;
                EnTeteArticles();
            }
            doc.Cadre(bords[0], y, bords[^1] - bords[0], hauteur);
            for (var i = 1; i < bords.Length - 1; i++) doc.Trait(bords[i], y, bords[i], y + hauteur);
            var milieuLigne = y + (hauteur - 9) / 2;
            doc.Texte(bords[0], milieuLigne, Un(ligne, "CODE"), petite, bords[1] - bords[0], XStringAlignment.Center);
            var yl = y + 1;
            foreach (var (texte, police) in lignes)
            {
                doc.Texte(bords[1] + 2, yl, texte, police);
                yl += 9.3;
            }
            doc.Texte(bords[2], milieuLigne, Un(ligne, "QTE"), petite, bords[3] - bords[2], XStringAlignment.Center);
            doc.Texte(bords[3], milieuLigne, Un(ligne, "PUHT"), petite, bords[4] - bords[3] - 2, XStringAlignment.Far);
            doc.Texte(bords[4], milieuLigne, Un(ligne, "THT"), petite, bords[5] - bords[4] - 2, XStringAlignment.Far);
            doc.Texte(bords[5], milieuLigne, Un(ligne, "INPI"), petite, bords[6] - bords[5] - 2, XStringAlignment.Far);
            y += hauteur;
        }

        // Les totaux. Le taux de TVA porte le renvoi « (1) » en exposant.
        var tauxTva = Champ(totaux, "TAUX_TVA");
        var montantsTva = Champ(totaux, "TOTAL_TVA");
        var hauteurTotaux = (3 + Math.Max(1, tauxTva.Length)) * 11.5;
        if (y + 18 + hauteurTotaux > BasDuCorps) { Page(); y = 160; }
        y += 10;
        var t9 = Times(9);
        var t9g = Times(9, XFontStyleEx.Bold);
        void Total(string libelle, string montant, XFont police, bool euro)
        {
            doc.Texte(351, y, libelle, police);
            doc.Texte(430, y, montant, police, 104, XStringAlignment.Far);
            if (euro && montant.Length > 0) doc.Texte(536, y, "€", police);
            y += 11.5;
        }
        Total("Total  HT:", Un(totaux, "TOTAL_PUHT"), t9, true);
        for (var i = 0; i < Math.Max(tauxTva.Length, montantsTva.Length); i++)
        {
            var libelle = i < tauxTva.Length ? tauxTva[i] : "";
            doc.Texte(351, y, libelle, t9);
            if (i == 0) doc.Texte(351 + Largeur(libelle, t9) + 2, y - 2.5, "(1)", Times(6));
            var m = i < montantsTva.Length ? montantsTva[i] : "";
            // Le montant de TVA porte deja sa monnaie dans le flux (« 3,23 € ») : le symbole a sa place, apres le montant aligne.
            var euro = m.EndsWith(" €", StringComparison.Ordinal);
            doc.Texte(430, y, euro ? m[..^2] : m, t9, 104, XStringAlignment.Far);
            if (euro) doc.Texte(536, y, "€", t9);
            y += 11.5;
        }
        Total("Total débours non soumis à TVA :", Un(totaux, "TOTAL_INPI"), t9, true);
        Total("TOTAL TTC :", Un(totaux, "TOTAL_TTC"), t9g, true);
        doc.Trait(351, y - 1.5, 405, y - 1.5);
        doc.Trait(512, y - 1.5, 542, y - 1.5);

        // Le resume de l'affaire.
        var mouvements = Operations(flux, "AFFAIRE", "MOUVEMENT").ToList();
        double[] colonnes = [36, 84, 432, 488, 559];
        y += 50;
        if (y + 40 > BasDuCorps) { Page(); y = 160; }
        doc.Texte(71, y, "Résumé de l'affaire :", gras);
        y += 16;
        void EnTeteResume()
        {
            doc.Cadre(colonnes[0], y, colonnes[^1] - colonnes[0], 11.5);
            for (var i = 1; i < colonnes.Length - 1; i++) doc.Trait(colonnes[i], y, colonnes[i], y + 11.5);
            doc.Texte(colonnes[0], y, "Date", gras, colonnes[1] - colonnes[0], XStringAlignment.Center);
            doc.Texte(colonnes[1], y, "Libellé", gras, colonnes[2] - colonnes[1], XStringAlignment.Center);
            doc.Texte(colonnes[2], y, "Débit", gras, colonnes[3] - colonnes[2], XStringAlignment.Center);
            doc.Texte(colonnes[3], y, "Crédit", gras, colonnes[4] - colonnes[3], XStringAlignment.Center);
            y += 11.5;
        }
        EnTeteResume();
        var t8 = Times(8);
        var t8g = Times(8, XFontStyleEx.Bold);
        void LigneResume(string date, string libelle, string debit, string credit, XFont police, XFont policeLibelle)
        {
            if (y + 9.7 > BasDuCorps) { Page(); y = 160; EnTeteResume(); }
            doc.Cadre(colonnes[0], y, colonnes[^1] - colonnes[0], 9.7);
            for (var i = 1; i < colonnes.Length - 1; i++) doc.Trait(colonnes[i], y, colonnes[i], y + 9.7);
            doc.Texte(colonnes[0] + 2, y, date, police);
            doc.Texte(colonnes[1] + 2, y, libelle, policeLibelle);
            doc.Texte(colonnes[2], y, debit, police, colonnes[3] - colonnes[2] - 7, XStringAlignment.Far);
            doc.Texte(colonnes[3], y, credit, police, colonnes[4] - colonnes[3] - 7, XStringAlignment.Far);
            y += 9.7;
        }
        foreach (var m in mouvements)
            LigneResume(Un(m, "DATE"), Un(m, "LIBELLE"), Un(m, "DEBIT"), Un(m, "CREDIT"), t8, t8);
        var totalAffaire = Operations(flux, "AFFAIRE", "TOTAL").FirstOrDefault();
        LigneResume(Un(titre, "DATE"), "Solde de l'affaire", Un(totalAffaire, "DEBIT"), Un(totalAffaire, "CREDIT"), t8g, Times(8, XFontStyleEx.BoldItalic));

        // Le milieu, un paragraphe centre comme la maquette : le texte en gras, le montant en gras souligne, l'information de paiement en romain.
        y += 14;
        var t13 = Times(13, XFontStyleEx.Bold);
        (string Texte, XFont Police, bool Souligne)[] morceaux =
            [(Un(milieu, "TEXTE"), t13, false), (Un(milieu, "MONTANT"), t13, true), (Un(milieu, "INFO_PAIEMENT"), normal, false)];
        foreach (var ligneMilieu in CouperMorceaux(morceaux, 470))
        {
            var hauteurLigne = ligneMilieu.Max(m => m.Police.Size) * 1.15;
            if (y + hauteurLigne > BasDuCorps) { Page(); y = 160; }
            var taille = ligneMilieu.Max(m => m.Police.Size);
            var x = 62 + (470 - ligneMilieu.Sum(m => m.Largeur + m.Espace) + ligneMilieu[^1].Espace) / 2;
            foreach (var m in ligneMilieu)
            {
                var haut = y + (taille - m.Police.Size) * 0.89;
                doc.Texte(x, haut, m.Mot, m.Police);
                if (m.Souligne) doc.Trait(x, haut + m.Police.Size * 1.02, x + m.Largeur + (m.SouligneEspace ? m.Espace : 0), haut + m.Police.Size * 1.02, 0.7);
                x += m.Largeur + m.Espace;
            }
            y += hauteurLigne;
        }
        if (!string.IsNullOrWhiteSpace(personnalisation))
        {
            y += 6;
            foreach (var l in doc.Couper(Regex.Replace(HttpUtility.HtmlDecode(personnalisation), @"\s+", " ").Trim(), normal, 480))
            {
                if (y + 12 > BasDuCorps) { Page(); y = 160; }
                doc.Texte(57, y, l, normal);
                y += 12;
            }
        }
        return page;
    }

    /// <summary>Un mot d'un paragraphe a plusieurs polices : sa police, sa largeur, l'espace qui le suit (celui de sa police), souligne ou non
    /// (et l'espace qui le suit, quand le mot suivant l'est aussi).</summary>
    private sealed record MotPlace(string Mot, XFont Police, bool Souligne, double Largeur, double Espace, bool SouligneEspace);

    /// <summary>Les lignes d'un paragraphe fait de morceaux de polices differentes, coupees aux blancs dans <paramref name="largeur"/>.</summary>
    private static List<List<MotPlace>> CouperMorceaux(IEnumerable<(string Texte, XFont Police, bool Souligne)> morceaux, double largeur)
    {
        var mots = morceaux.SelectMany(m => m.Texte.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => (Mot: t, m.Police, m.Souligne))).ToList();
        var lignes = new List<List<MotPlace>>();
        var courante = new List<MotPlace>();
        var occupee = 0.0;
        for (var i = 0; i < mots.Count; i++)
        {
            var (mot, police, souligne) = mots[i];
            var place = new MotPlace(mot, police, souligne, Largeur(mot, police), Largeur(" ", police),
                souligne && i + 1 < mots.Count && mots[i + 1].Souligne);
            if (courante.Count > 0 && occupee + place.Largeur > largeur)
            {
                lignes.Add(courante);
                (courante, occupee) = ([], 0);
            }
            courante.Add(place);
            occupee += place.Largeur + place.Espace;
        }
        if (courante.Count > 0) lignes.Add(courante);
        return lignes;
    }

    private static void EnTete(DocumentPdf doc, XElement? titre, string nomGreffe)
    {
        var grand = Times(17, XFontStyleEx.BoldItalic);
        doc.Texte(71, 34, "GREFFE DU TRIBUNAL DE COMMERCE", grand);
        // Le nom du greffe, aligne a droite sur une tabulation a points de conduite.
        var largeurNom = Largeur(nomGreffe, grand);
        var points = new string('.', PointsDeConduite(nomGreffe));
        doc.Texte(72, 61.5, points, Times(7));
        doc.Texte(Math.Max(72 + Largeur(points, Times(7)) + 4, 465.4 - largeurNom), 52, nomGreffe, grand);
        var titreFacture = $"{Un(titre, "TITRE")} N° {Un(titre, "NUMERO")}";
        doc.Texte(0, 95, titreFacture, Times(22, XFontStyleEx.Bold), DocumentPdf.Largeur, XStringAlignment.Center);
        doc.Texte(0, 120, $"du {Un(titre, "DATE")}", Times(16, XFontStyleEx.Bold), DocumentPdf.Largeur, XStringAlignment.Center);
    }

    // Les libelles du coupon, avec les points de conduite de leur tabulation tels que la maquette les imprime (mesures sur les factures de
    // RIG_DEV du 10/12/2026, Times New Roman 8).
    private static readonly string[] Coupon = ["N° Facture ..........", "Date Facture .......", "Montant à payer..", "Client ..................", "Correspondant ...."];

    private static void Pied(DocumentPdf doc, XElement? titre, XElement? bas, XElement? adresse, XElement? publicite, int page, int total)
    {
        var y = 688.5;
        foreach (var l in Champ(publicite, "TEXTEPUB"))
        {
            doc.Texte(0, y, l, Times(10, XFontStyleEx.Bold), DocumentPdf.Largeur, XStringAlignment.Center);
            y += 11.5;
        }
        var arial = new XFont("Arial", 6, XFontStyleEx.Regular);
        doc.Texte(37, 718.5, "(*) Décrets n° 2007-812 du 10 mai 2007 et n° 2016-230 du 26 février 2016", arial);
        doc.Texte(35, 725.4, "(1) TVA acquittée d'après les encaissements", arial);
        doc.Trait(36, 733, 559, 733);
        var t8 = Times(8);
        var t8g = Times(8, XFontStyleEx.Bold);
        doc.Texte(39, 733.5, "Page", t8g);
        doc.Texte(57, 733.5, $"{page}/{(total > 0 ? total : page)}", t8);
        doc.Texte(417, 733.5, "Coupon à joindre avec votre règlement", t8g);
        var yd = 742.8;
        foreach (var l in Champ(bas, "DESIGNATION_COMPLETE").SelectMany(l => doc.Couper(l, t8, 225)))
        {
            doc.Texte(179, yd, l, t8);
            yd += 9.2;
        }
        string[] valeurs = [Un(titre, "NUMERO"), Un(titre, "DATE"), Un(bas, "MONTANT"), Un(adresse, "ABREGE"), Un(bas, "CORRES")];
        var yc = 742.8;
        for (var i = 0; i < Coupon.Length; i++)
        {
            doc.Texte(408, yc, Coupon[i], t8);
            doc.Texte(485, yc, valeurs[i], t8);
            yc += 9.2;
            if (i == 0)
            {
                // Le n° ePaiement, quand le greffe l'imprime (reglage FACTU_EPAIEMENT) ; sinon une ligne vide.
                doc.Texte(408, yc, Un(bas, "EPAIEMENTLIB"), t8);
                doc.Texte(485, yc, Un(bas, "EPAIEMENT"), t8);
                yc += 9.2;
            }
        }
    }

    // ======================================================================================================== 3. « VISUALISER »

    /// <summary>
    /// Le PDF de la facture <paramref name="numero"/> fabrique depuis la base V3, ou ce qui manque pour le faire. Le nom du greffe du haut de page
    /// est PARAM_EDITIONS.PRMED_NOM_MAJ (le champ NomMaj de la maquette). <paramref name="maintenant"/> : l'heure du greffe (SED-015 CA05).
    /// </summary>
    public static async Task<(byte[]? Pdf, string? Manque)> PdfAsync(SqlConnection cn, string numero, string? personnalisation, DateTime maintenant,
                                                                      CancellationToken ct)
    {
        var flux = await FluxAsync(cn, numero, null, maintenant, ct);
        if (flux.Document is not { } document) return (null, flux.Manque);
        return (Pdf(document, await NomGreffeAsync(cn, ct), personnalisation), null);
    }

    public static async Task<string> NomGreffeAsync(SqlConnection cn, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) ISNULL(PRMED_NOM_MAJ, '') FROM v2.PARAM_EDITIONS", cn);
        return (Convert.ToString(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) ?? "").Replace("|", " ", StringComparison.Ordinal).Trim();
    }

    /// <summary>
    /// Le document d'une edition FACT_3_IMP que RIG v2 n'a pas produit (DMNED_NUM_DOCUMENT_EDITION vide) : la facture de sa demande, sinon celle de
    /// la demande de son parametre NUM_DEMANDE (PlugIn_G_RIG_LOT_UN.cs:40-48), fabriquee par la V3 ; null pour une autre edition. Un document sans
    /// contenu porte le motif quand la facture manque ou est incomplete. <paramref name="maintenant"/> : l'heure du greffe (SED-015 CA05).
    /// </summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int idEdition, DateTime maintenant, CancellationToken ct)
    {
        string? numeroDemande = null, parametres = null, observation = null;
        await using (var cmd = new SqlCommand("""
            SELECT d.DMND_NUM_DEMANDE, CONVERT(nvarchar(max), de.DMNED_PARAMETRE_GENERATION), CONVERT(nvarchar(max), de.DMNED_OBSERVATION)
            FROM v2.DEMANDE_EDITION AS de LEFT JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
            WHERE de.DMNED_ID_DMNED = @e AND de.DMNED_CODE_MAQUETTE = @m AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL
            """, cn))
        {
            cmd.Parameters.AddWithValue("@e", idEdition);
            cmd.Parameters.AddWithValue("@m", Maquette);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            (numeroDemande, parametres, observation) = (r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2));
        }
        var nom = $"{idEdition.ToString(CultureInfo.InvariantCulture)}_{Maquette}.pdf";
        var numero = await NumeroFactureAsync(cn, numeroDemande, ct);
        if (numero is null && parametres is { Length: > 0 } && MoteurModelesHtml.ListeParametres(parametres).TryGetValue("NUM_DEMANDE", out var ancienne))
            numero = await NumeroFactureAsync(cn, ancienne, ct);
        if (numero is null) return new DocumentEdition(nom, null, null, $"Aucune facture associée à la demande {numeroDemande}.");
        var (pdf, manque) = await PdfAsync(cn, numero, observation, maintenant, ct);
        return pdf is null ? new DocumentEdition(nom, null, null, manque) : new DocumentEdition(nom, "application/pdf", pdf);
    }

    /// <summary>Parmi <paramref name="ids"/>, les editions FACT_3_IMP non produites dont la demande porte une facture : « Visualiser » s'y offre.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i.ToString(CultureInfo.InvariantCulture)}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT de.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION AS de JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
            WHERE de.DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND de.DMNED_CODE_MAQUETTE = @m AND de.DMNED_NUM_DOCUMENT_EDITION IS NULL
              AND EXISTS (SELECT 1 FROM v2.FACTURE AS f WHERE f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE)
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        cmd.Parameters.AddWithValue("@m", Maquette);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }

    private static async Task<string?> NumeroFactureAsync(SqlConnection cn, string? numeroDemande, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(numeroDemande)) return null;
        await using var cmd = new SqlCommand("SELECT TOP (1) FACTU_NUMERO_FACTURE FROM v2.FACTURE WHERE FACTU_NUM_DEMANDE = @d ORDER BY FACTU_NUMERO_FACTURE", cn);
        cmd.Parameters.AddWithValue("@d", numeroDemande);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }
}
