using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// L'AVIS D'ADMISSION D'UNE CREANCE (maquette Crystal ETCREA_Avis.rpt de RIG v2 ; RIG_DEV : 68 997 editions ETCREA_Avis_3801, 19 877 depuis
/// 2025, la plus demandee des maquettes Crystal), fabrique par la V3 depuis sa base. Lot 4 du plan-72560f4a (19/12/2026).
///
/// SOURCE : RIG v2 remplit une table temporaire par creance (EditionCreances.CRY_RemplirTableTemporaire_Admission,
/// RIG\DLL\Processus\PROC_INTEGCREANCE\Edition des Créances\EditionCreances.cs:335-441) puis genere l'etat par destinataire
/// (CRY_EditionDestinataire et CRY_GenerationCrystal, :859-966) ; ce que l'avis imprime, et d'ou la V3 le lit :
///   - l'expediteur et la ville : GreffeAdresseComplete = PRMED_ADRESSE_MIN, GreffeVille = PRMED_VILLE_MIN (:942-946, GreffeEditions) ;
///   - la date : DATE_EDITION = CRNPC_DATE_ENVOI de la creance (:405-408) ;
///   - « Nos réf : » NUM_PC / NUM_ROLE (l'instance d'une admission est vide : rien apres la barre) ; « Vos réf : » CREPC_REFERENCES ;
///   - le mandataire de la phrase « Je vous informe que … » : RDCLQJ, le nom d'edition du premier organe RDC, LQJ, LIQ, MDJ ou MJ en mission
///     (CreanceToEdit.MandataireLiquidateur, CreanceToEdit.cs:132-141 ; l'ordre de GERER_PC) ; le nom de la PC : NOM_AFFAIRE ;
///   - le creancier : DEMANDEUR_NOM = CREPC_NOM ; les montants admis par rang (chirographaire, privilegie, super-privilegie, rejete) et par
///     echeance (echu, a echoir, provisionnel), la nature : CRNPC_ADMIS_* , CRNPC_REJETE, CRNPC_NATURE_CREANCE_ADM (:374-382) ;
///   - le destinataire et son adresse : les parametres Destinataire et AdrDesti de l'edition (:863-867).
/// LA MISE EN PAGE ET LES TEXTES FIXES sont ceux de la variante du greffe 3801 (ETCREA_Avis_3801.rpt, rangee sur le poste par
/// RigGreffe.GetRapportCrystal, absente des sources), releves sur l'avis que RIG v2 a produit le 20/03/2026 (RIG_DEV, edition 4427267,
/// document GED 185A5E56-048F-42F3-8388-9AC45F2F391D) : memes mots, memes positions a quelques points pres. ECART NOMME : les variantes des
/// autres greffes (ETCREA_Avis_0203 a _9761) ne sont pas reprises ; un greffe qui en a une recoit la mise en page de 3801.
/// Banc : tests\EditionsCheck (le PDF de la V3 compare, mot a mot et champ par champ, a celui de RIG v2 sur la meme creance).
/// </summary>
public static class AvisAdmissionCreance
{
    /// <summary>La maquette de RIG v2 que cet avis remplace (le NOMRPT des editions posees par CreancesPcV2.AvisAsync).</summary>
    public const string Maquette = "ETCREA_Avis.rpt";

    /// <summary>Le destinataire de l'avis (DMNED_DESIGNATION_DESTINATAIRE, les lignes de DMNED_BLOC_ADRESSE_DESTINATAIRE).</summary>
    public sealed record Destinataire(string Designation, IReadOnlyList<string> Adresse);

    /// <summary>Ce que l'avis imprime de la creance, de sa PC et de son mandataire.</summary>
    public sealed record Donnees(int IdCreance, string NumPc, string NumRole, string NomAffaire, string Creancier, string ReferencesCreancier,
        string Mandataire, DateTime DateEdition, decimal? ChiroEchu, decimal? ChiroNonEchu, decimal? ChiroProvisionnel, decimal? PriviEchu,
        decimal? PriviNonEchu, decimal? PriviProvisionnel, decimal? SuperPrivi, decimal? Rejete, string Nature);

    /// <summary>Les fonctions du « mandataire liquidateur » de l'avis (CreanceToEdit.cs:134-135).</summary>
    private static readonly string[] FonctionsMandataire = ["RDC", "LQJ", "LIQ", "MDJ", "MJ"];

    /// <summary>La creance PC <paramref name="idCreance"/> telle que l'avis l'imprime ; null si elle n'existe pas. <paramref name="maintenant"/> :
    /// l'heure du greffe recue de la route (SED-015 CA05), la « date du jour » d'une creance jamais envoyee.</summary>
    public static async Task<Donnees?> LireAsync(SqlConnection cn, int idCreance, DateTime maintenant, CancellationToken ct)
    {
        int idPc;
        Donnees d;
        await using (var cmd = new SqlCommand("""
            SELECT p.PRCLL_ID_PRCLL, ISNULL(p.PRCLL_NUM_PC, ''), ISNULL(p.PRCLL_NOM_AFFAIRE, ''), ISNULL(cr.CREPC_NOM, ''), ISNULL(cr.CREPC_REFERENCES, ''),
                   c.CRNPC_DATE_ENVOI, c.CRNPC_ADMIS_CHIRO_ECHU, c.CRNPC_ADMIS_CHIRO_NONECHU, c.CRNPC_ADMIS_CHIRO_PROVISIONNEL, c.CRNPC_ADMIS_PRIVI_ECHU,
                   c.CRNPC_ADMIS_PRIVI_NONECHU, c.CRNPC_ADMIS_PRIVI_PROVISIONNEL, c.CRNPC_ADMIS_SUPER_PRIVI_ECHU, c.CRNPC_REJETE,
                   ISNULL(c.CRNPC_NATURE_CREANCE_ADM, '')
            FROM v2.CREANCE_PC AS c
            JOIN v2.CREANCIER_PC AS cr ON cr.CREPC_ID_CREPC = c.CRNPC_ID_CREPC
            JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = c.CRNPC_ID_PRCLL
            WHERE c.CRNPC_ID_CRNPC = @id
            """, cn))
        {
            cmd.Parameters.AddWithValue("@id", idCreance);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            decimal? M(int i) => r.IsDBNull(i) ? null : Convert.ToDecimal(r.GetValue(i), CultureInfo.InvariantCulture);
            idPc = r.GetInt32(0);
            // Une creance jamais envoyee prend la date du jour (« if (creance.CRNPC_DATE_ENVOI.isNull) … = DateTime.Now », :405-407) : celle du greffe.
            d = new Donnees(idCreance, r.GetString(1).Trim(), "", r.GetString(2).Trim(), r.GetString(3).Trim(), r.GetString(4).Trim(), "",
                r.IsDBNull(5) ? maintenant : r.GetDateTime(5), M(6), M(7), M(8), M(9), M(10), M(11), M(12), M(13), r.GetString(14).Trim());
        }
        return d with { Mandataire = await MandataireAsync(cn, idPc, ct) };
    }

    /// <summary>Le nom d'edition du premier organe RDC, LQJ, LIQ, MDJ ou MJ en mission de la PC (CreanceToEdit.MandataireLiquidateur), dans
    /// l'ordre de GERER_PC ; le nom complet d'un mandataire (Outils.FormerNomComplet) : l'abrege d'edition de sa civilite, sauf PM et ND, son nom
    /// et son complement de nom.</summary>
    private static async Task<string> MandataireAsync(SqlConnection cn, int idPc, CancellationToken ct)
    {
        var fonctions = string.Join(", ", FonctionsMandataire.Select(f => $"'{f}'"));
        await using var cmd = new SqlCommand($"""
            SELECT TOP (1) ISNULL(m.MNDPC_CIVILITE, ''), ISNULL(cv.LibelleAbrege, ''), ISNULL(m.MNDPC_NOM, ''), ISNULL(m.MNDPC_COMPLEMENT_NOM, '')
            FROM v2.GERER_PC AS g
            JOIN v2.MANDATAIRE_PC AS m ON m.MNDPC_ID_MNDPC = g.GRRPC_ID_MNDPC
            LEFT JOIN ref.Civilite AS cv ON cv.Code = m.MNDPC_CIVILITE
            WHERE g.GRRPC_ID_PRCLL = @pc AND g.GRRPC_FONCTION_PC IN ({fonctions}) AND ISNULL(g.GRRPC_FIN_MISSION, 0) = 0
            ORDER BY g.GRRPC_NUM_ORDRE, g.GRRPC_ID_MNDPC
            """, cn);
        cmd.Parameters.AddWithValue("@pc", idPc);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return "";
        var (civ, abrege, nom, complement) = (r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetString(3).Trim());
        var debut = civ is "PM" or "ND" or "" ? "" : abrege + " ";
        return (debut + nom + " " + complement).Trim();
    }

    /// <summary>L'avis de la creance <paramref name="idCreance"/> au destinataire <paramref name="destinataire"/>, en PDF ; null si la creance
    /// n'existe pas.</summary>
    public static async Task<byte[]?> PdfAsync(SqlConnection cn, int idCreance, Destinataire destinataire, string titre, DateTime maintenant,
                                               CancellationToken ct)
        => await LireAsync(cn, idCreance, maintenant, ct) is { } d ? Pdf(d, await GreffeEditions.ParametresAsync(cn, ct), destinataire, titre) : null;

    // Les textes fixes de la maquette ETCREA_Avis_3801, au mot pres (avis du 20/03/2026).
    private const string Article = "Art. R 624-3 du code de commerce";
    private const string Recours = "Art. L 624-3 du code commerce : Le recours contre les décisions du juge-commissaire prises en application de la présente "
        + "section est ouvert au créancier, au débiteur ou au mandataire judiciaire. Toutefois, le créancier dont la créance est discutée en tout ou en partie et "
        + "qui n'a pas répondu au mandataire judiciaire dans le délai mentionné à l'article L. 622-27 ne peut pas exercer de recours contre la décision du "
        + "juge-commissaire lorsque celle-ci confirme la proposition du mandataire judiciaire. Les conditions et les formes du recours prévu au premier alinéa "
        + "sont fixées par décret en Conseil d'Etat.";
    private const string Discussion = "Art. L 622-27 : S'il y a discussion sur tout ou partie d'une créance autre que celles mentionnées à l'article L. 625-1, "
        + "le mandataire judiciaire en avise le créancier intéressé en l'invitant à faire connaître ses explications. Le défaut de réponse dans le délai de "
        + "trente jours interdit toute contestation ultérieure de la proposition du mandataire judiciaire.";
    private const string Appel = "Art. R 624-7 : Le recours contre les décisions du Juge-Commissaire statuant sur l'admission des créances est formé devant la "
        + "cour d'appel.";

    /// <summary>La largeur du champ du destinataire (points) : il passe a la ligne entre 480 et 520 points du bord gauche.</summary>
    private const double LargeurDestinataire = 190;

    /// <summary>Les colonnes de la grille des montants : leur intitule et le bord droit de leurs montants (points).</summary>
    private static readonly (string Intitule, double X, double Droite)[] Colonnes = [("échu", 191.4, 240), ("à échoir", 254.5, 300), ("provisionnel", 314.7, 362)];

    /// <summary>L'avis en PDF, une page.</summary>
    public static byte[] Pdf(Donnees d, GreffeEditions.Parametres greffe, Destinataire destinataire, string titre)
    {
        using var pdf = new DocumentPdf(titre, $"{Maquette} — créance {d.IdCreance.ToString(CultureInfo.InvariantCulture)}");
        pdf.NouvellePage();
        var normal = DocumentPdf.Police(9.5);
        var gras = DocumentPdf.Police(9.5, gras: true);
        const double pas = 10.9;

        // L'expediteur.
        pdf.Texte(32.2, 25.5, "Expéditeur :", normal);
        var y = 36.4;
        foreach (var l in greffe.AdresseMin) { pdf.Texte(32.2, y, l, normal); y += pas; }

        // Les references et le destinataire.
        pdf.Texte(66, 164.6, "Nos réf :", gras);
        pdf.Texte(103.2, 163.0, d.NumPc, DocumentPdf.Police(11.5, gras: true));
        pdf.Texte(166.1, 163.0, "/" + (d.NumRole.Length > 0 ? " " + d.NumRole : ""), DocumentPdf.Police(11.5, gras: true));
        pdf.Texte(66, 176.0, "Vos réf :", normal);
        if (d.ReferencesCreancier.Length > 0) pdf.Texte(103.2, 176.0, d.ReferencesCreancier, normal);
        y = 162.8;
        // Le champ du destinataire a la largeur de la maquette : un nom long passe a la ligne (« SELARL MJ ALPES représentée par Me » puis
        // « Caroline LEPRETRE », avis 4427265 du 20/03/2026).
        foreach (var l in new[] { destinataire.Designation }.Concat(destinataire.Adresse).Where(l => l.Trim().Length > 0))
            foreach (var morceau in pdf.Couper(l.Trim(), gras, LargeurDestinataire))
            {
                pdf.Texte(312, y, morceau, gras);
                y += pas;
            }
        pdf.Texte(312, 246.8, $"{greffe.VilleMin}, le {d.DateEdition.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}", gras);

        // Le titre et le corps.
        pdf.Texte(0, 275.8, "AVIS", DocumentPdf.Police(13.5, gras: true), DocumentPdf.Largeur, XStringAlignment.Center);
        pdf.Texte(0, 290.8, Article, normal, DocumentPdf.Largeur, XStringAlignment.Center);
        y = pdf.Paragraphe(39.8, 319.5, 520, $"Je vous informe que {d.Mandataire} a établi et déposé au Greffe la liste des créances déclarées au passif "
                                               + $"de la procédure collective de {d.NomAffaire}.", normal, pas);
        y = pdf.Paragraphe(39.8, y + pas, 520, "Vous trouverez ci-dessous le montant pour lequel votre créance est admise ainsi que les sûretés et "
                                               + "privilèges dont elle est assortie.", normal, pas);
        pdf.Paragraphe(39.8, y + pas, 520, "Au vu des propositions du mandataire judiciaire, le Juge-Commissaire a décidé qu'au passif du débiteur, "
                                          + $"l'intéressé(e) {d.Creancier} soit :", normal, pas);

        // La grille des montants : rangs en lignes, echeances en colonnes ; la nature sur la ligne du privilege.
        foreach (var (intitule, x, _) in Colonnes) pdf.Texte(x, 424.7, intitule, normal);
        pdf.Texte(453.4, 424.7, "nature", normal);
        (string Rang, double Y, decimal?[] Montants)[] lignes =
        [
            ("Admis à titre chirographaire", 440.3, [d.ChiroEchu, d.ChiroNonEchu, d.ChiroProvisionnel]),
            ("Admis à titre privilégié", 452.9, [d.PriviEchu, d.PriviNonEchu, d.PriviProvisionnel]),
            ("Admis à titre super-privilégié", 465.2, [d.SuperPrivi, null, null]),
            ("Rejeté", 477.8, [d.Rejete, null, null]),
        ];
        foreach (var (rang, ly, montants) in lignes)
        {
            pdf.Texte(41.8, ly, rang, normal);
            for (var i = 0; i < montants.Length; i++)
                if (montants[i] is { } m && m != 0)
                    pdf.Texte(Colonnes[i].Droite - 70, ly, DocumentPdf.Montant(m), normal, 70, XStringAlignment.Far);
        }
        if (d.Nature.Length > 0) pdf.Texte(374.8, 453.4, d.Nature, DocumentPdf.Police(8.5));

        // Les articles du code de commerce et la signature.
        var petit = DocumentPdf.Police(8);
        y = pdf.Paragraphe(39, 564.5, 520, Recours, petit, 9.8);
        y = pdf.Paragraphe(39, y + 9.8, 520, Discussion, petit, 9.8);
        pdf.Paragraphe(39, y + 9.8, 520, Appel, petit, 9.8);
        pdf.Texte(406.5, 701, "Le greffier", normal);
        return pdf.Enregistrer();
    }
}
