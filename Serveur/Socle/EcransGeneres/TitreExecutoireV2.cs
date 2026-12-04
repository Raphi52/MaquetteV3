using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE TITRE EXECUTOIRE d'une injonction de payer : l'ordonnance NUMERISEE relue dans VidiGED, revetue de la formule executoire et du
/// sceau du greffe, rangee en GED et mise en file d'edition. Lot 20 du plan-0b5d53ce, 04/12/2026 ; branche sur la surveillance des IP
/// (EcrivainSurveillanceIp, « Titre exécutoire ») et le 2e executoire du suivi IP (EcrivainSuiviIp).
///
/// SOURCE (ancien RIG) :
///   1. LA PIECE : la ligne v2.VIDIGED_INDEX de la 1re decision de l'IP (EcrivainSurveillanceIp.OrdonnanceNumeriseeAsync) -- son GUID
///      VidiGED, la page ou finit l'ordonnance (VGIDX_NUMERO_DERNIERE_PAGE_ORDO, sinon VGIDX_NB_PAGES), la hauteur du document et la fin
///      du datamatrix (VidigedIndex.CreateDemandeEditionTitreExecutoireIP, RigMetier\JUDICIAIRE\VidigedIndex.cs:353-356) ;
///   2. LE PDF DANS VIDIGED (FichierVidiged.GetFichier, :336 ; le service de fichiers le lit par RigServiceClient.MetierRig.Vidiged,
///      dont la lecture directe est RigMetierService\Vidiged\VidiGedReadOnly.cs:37-111, la meme que RigTools\TOOLS\RigVidiged.cs:379-430) :
///      la base VidiGED JUDICIAIRE du greffe au catalogue VIDIGED_BASE de COMMUN_RIG (RigVidigedbase.GetRigVidigedbase : serveur, base,
///      compte direct, mot de passe dechiffre par RigStringTools.RigDecrypter, RigTools\TOOLS\RigStringTools.cs:79-96, cle
///      CLE_CRYPTAGE_VIDIGED, RigVidiged.cs:18) -- dans la V3 : commun.VIDIGED_BASE (Base\migrations\REC-013_vidiged-base.sql) ; puis la
///      requete CD / FORMAT_DOCUMENT / DOCUMENT / CODE_FORMAT_DOCUMENT du GUID (les non detruits d'abord, la ligne dont l'extension est
///      celle du fichier source), et le fichier du support CD.CHEMIN lu a OFFSET + 71 sur LONGUEUR - 1 octets ; une ligne compressee ou
///      illisible : null (« je ne connais pas la compression ») ;
///   3. LA FORMULE ET LE SCEAU (AmiAsposePdf.TagPdfAllPage, AmiDLL\AmiAspose\AmiAsposePdf.Tag.cs:52-330, iTextSharp) : sur la page de
///      l'ordonnance, le texte en pied a gauche (marge 6 mm, Arial demande mais non enregistre dans iTextSharp : Times Roman,
///      AmiAsposePdf.FormuleExecutoire.cs:20-23 ; 10 pt ramenes a l'A4), coupe aux espaces a la largeur laissee par le sceau
///      (_DecouperFormule, :19-61), lignes de GetPixelFromPoint (AmiAsposePdf.ItextSharp.cs:400-412), a partir de 10 mm sous la fin du
///      datamatrix (:142-161, puis 5 points de plus, :248-251) ; le sceau a droite (marge 20 points), a sa hauteur maxi (ELMFS_HAUTEUR_MAX_MM),
///      le haut au meme niveau que le texte (:290-326) ; s'il manque de la place, la page est reduite en hauteur, le haut fixe (UnzoomY,
///      AmiAsposePdf.ItextSharp.cs:867-960, :163-205). Le sceau : l'element de fusion du parametre TYPE_SCEAU_TITRE_EXECUTOIRE_IP (une IP)
///      ou TYPE_SCEAU_COPIE_EXECUTOIRE, « SCEAU_SEUL » par defaut, son document GED (VidigedIndex.cs:372-386) ;
///   4. LA GED ET L'EDITION (VidigedIndex.cs:392-427) : ORDOSIGN_EDITION_TITRE_EXECUTOIRE_IP a 1 ou 2 (RIG_DEV : 1) -- le PDF tel quel en
///      GED (GedRig.CreateGedRig : une archive ZIP, GDRG_REFERENCE « DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION », GED_RIG
///      349F0C3E-EE37-4A42-8B4D-1CC7AA8C94E8 de RIG_DEV, « <guid>.pdf ») ; l'edition EMISSION_SIMPLE generee (phase « E »), « Titre
///      exécutoire IP » (« OP » pour une RP), source VIDIGED_INDEX, recto verso, imprimee sur l'imprimante de l'agent, un exemplaire,
///      papier SECURISE si IP_EXECUTOIRE_PAPIER_SECURISE = 1 (OPE_TRAITEMENTS.cs:1033-1037 ; OPE_IPSUIVI.cs:2202-2206) ; RIG_DEV : DEMANDE_EDITION
///      4215024 (IPSUIVI) et 3108582 (SURVIP) -- « Document interne », libelle source = VGIDX_LIBELLE, numeros « role repertoire ».
///
/// ISSUES (RecupPieceNum, OPE_TRAITEMENTS.cs:1048-1068 ; OPE_IPSUIVI.cs:2208-2217) : un document ABSENT de VidiGED (aucune ligne,
/// compresse, support illisible) laisse l'IP se traiter SANS titre, son role dans « Impossible de récupérer les fichiers vidiged pour
/// les instances suivantes : » (:866-867) ; toute autre erreur (base VidiGED hors du catalogue ou injoignable, document qui n'est pas un
/// PDF -- « On ne sait pas passer en PDF », TranformationFormat.cs:283-289 --, PDF illisible) interrompt le traitement de l'IP
/// (« Traitements interrompus », :1042-1044) : la V3 refuse la ligne avec la cause, rien n'est ecrit pour elle.
///
/// NON REPRIS, NOMMES (refus de la ligne) : la detection de la fin du texte dans l'image de la page quand VidiGED ne la donne pas
/// (DetecterPositionFinTexte, Aspose ; RIG_DEV : 1 ordonnance IP sur 16 000 depuis 2016, en 2022) ; la reduction d'une page en paysage ;
/// ORDOSIGN_EDITION_TITRE_EXECUTOIRE_IP a 0, ou RIG v2 repasse le PDF en image par son service de fichiers (FichierDisque.GetFichierPDF
/// pdfImage, VidigedIndex.cs:396-400). Ecart de mesure, nomme : la coupure des lignes mesure le texte avec PDFsharp et non GDI+
/// (System.Drawing, _RechercherPositionMax) ; une ligne peut se couper un mot plus tot ou plus tard.
/// </summary>
internal static class TitreExecutoireV2
{
    /// <summary>CLE_CRYPTAGE_VIDIGED de RIG v2 (RigTools\TOOLS\RigVidiged.cs:18 ; RigMetierService\Vidiged\VidiGedReadOnly.cs:14).</summary>
    private const string CleCryptageVidiged = "Az5y2b9u3j4q4z1d54f5";

    /// <summary>RIGVIDIGED.eBaseVidiged.JUDICIAIRE (FichierVidiged.GetFichier, VidigedIndex.cs:336).</summary>
    internal const string BaseJudiciaire = "JUDICIAIRE";

    /// <summary>Le message de RIG v2 qui liste les IP dont le document n'est pas dans VidiGED (OPE_TRAITEMENTS.cs:867).</summary>
    internal const string FichiersVidigedAbsents = "Impossible de récupérer les fichiers vidiged pour les instances suivantes : ";

    static TitreExecutoireV2() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    /// <summary>La piece numerisee (v2.VIDIGED_INDEX).</summary>
    internal sealed record Piece(int Id, string Guid, string Libelle, int? NbPages, int? DernierePageOrdo, int? Hauteur, int? FinDatamatrix);

    /// <summary>Le titre pret a ecrire : le PDF revetu, la piece, le type de l'instance (IP, RP...).</summary>
    internal sealed record Titre(Piece Piece, byte[] Pdf, string TypeInstance, int IdInstance);

    /// <summary>La piece et son PDF lu dans VidiGED.</summary>
    internal sealed record Lu(Piece Piece, byte[] Pdf);

    /// <summary>
    /// La piece <paramref name="idPiece"/> et son PDF dans VidiGED (FichierVidiged.GetFichier) : (lu, -, -) ; (null, absent, -) si le document
    /// n'y est pas (FichierNonTrouve : l'IP se traite sans titre) ; (null, -, refus) pour toute autre erreur. RIEN n'est ecrit. La
    /// surveillance lit le PDF AVANT de chercher la signification (RecupPieceNum, OPE_TRAITEMENTS.cs:1053-1068), le suivi APRES
    /// (OPE_IPSUIVI.cs:2228-2298) : chaque ecran appelle <see cref="LireAsync"/> et <see cref="ApposerAsync"/> dans son ordre.
    /// </summary>
    internal static async Task<(Lu? Lu, bool Absent, string? Refus)> LireAsync(GesteEnCours geste, int idPiece, CancellationToken ct)
    {
        Piece? piece = null;
        await using (var r = await geste.LireAsync("""
            SELECT VGIDX_ID_VGIDX, VGIDX_GUID_DOCUMENT, VGIDX_LIBELLE, VGIDX_NB_PAGES, VGIDX_NUMERO_DERNIERE_PAGE_ORDO, VGIDX_HAUTEUR_DOCUMENT,
                   VGIDX_POSITION_DATAMATRIX_FIN
            FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX = @id
            """, ct, new SqlParameter("@id", idPiece)))
            if (await r.ReadAsync(ct))
            {
                int? E(string c) => r[c] is DBNull ? null : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                piece = new Piece(idPiece, Convert.ToString(r["VGIDX_GUID_DOCUMENT"], CultureInfo.InvariantCulture) ?? "",
                                  FormeLigne.Texte(r, "VGIDX_LIBELLE"), E("VGIDX_NB_PAGES"), E("VGIDX_NUMERO_DERNIERE_PAGE_ORDO"),
                                  E("VGIDX_HAUTEUR_DOCUMENT"), E("VGIDX_POSITION_DATAMATRIX_FIN"));
            }
        if (piece is null || piece.Guid.Length == 0) return (null, true, null);
        var (pdf, absent, refus) = await LirePdfAsync(geste, piece.Guid, ct);
        return pdf is null ? (null, absent, refus) : (new Lu(piece, pdf), false, null);
    }

    /// <summary>
    /// Appose <paramref name="texte"/> et le sceau sur le PDF lu (VidigedIndex.cs:350-391) : (titre, -) ou (null, refus). RIEN n'est ecrit.
    /// </summary>
    internal static async Task<(Titre? Titre, string? Refus)> ApposerAsync(GesteEnCours geste, Lu lu, int idInstance, string texte, CancellationToken ct)
    {
        var typeInstance = (await RelancesRsurv.Scalaire(geste, "SELECT INSTN_TYPE_INSTANCE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ct,
                                                          new SqlParameter("@i", idInstance)) as string ?? "").Trim();
        // Le reglage de rangement en GED (VidigedIndex.cs:394-404) : 1 ou 2, le PDF tel quel.
        var rangement = await CreationPcV2.ParametreAsync(geste, "ORDOSIGN_EDITION_TITRE_EXECUTOIRE_IP", ct);
        if (rangement is not ("1" or "2"))
            return (null, $"Le paramètre ORDOSIGN_EDITION_TITRE_EXECUTOIRE_IP vaut « {rangement ?? "absent"} » : RIG v2 repasse alors le titre en PDF image par son service de fichiers (FichierDisque.GetFichierPDF, VidigedIndex.cs:396-400), que RIG v3 ne reprend pas. Avec 1 ou 2 (RIG_DEV : 1), le titre est rangé tel quel.");
        // Le sceau (VidigedIndex.cs:372-386).
        var (sceau, refusSceau) = await SceauAsync(geste, typeInstance, ct);
        if (refusSceau is not null) return (null, refusSceau);
        try
        {
            var (revetu, refusTag) = Apposer(lu.Pdf, lu.Piece, texte, sceau);
            return revetu is null ? (null, refusTag) : (new Titre(lu.Piece, revetu, typeInstance, idInstance), null);
        }
        catch (Exception e) when (e is PdfReaderException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return (null, $"Le PDF de l'ordonnance numérisée (VidiGED {lu.Piece.Guid}) n'a pas pu être revêtu de la formule exécutoire : {e.Message}");
        }
    }

    /// <summary>
    /// Range le titre en GED et le met en file d'edition sur la demande <paramref name="idDemande"/> (VidigedIndex.cs:406-427) ; rend
    /// l'id de l'edition. <paramref name="destinataire"/> : celui de la notification de l'evenement (EditionsEvenement.Bilan.Notification,
    /// OPE_TRAITEMENTS.cs:828-835), sinon le document interne (IPSUIVI : RIG_DEV 4215024).
    /// </summary>
    internal static async Task<int> EcrireAsync(GesteEnCours geste, int idDemande, Titre titre, string lesNumeros,
                                                EditionsEvenementV2.Destinataire? destinataire, CancellationToken ct)
    {
        var numeroGed = await RangerAsync(geste, titre, ct);

        // L'edition (DemandeEdition.CreateDemandeEdition EMISSION_SIMPLE, puis les colonnes posees, :408-427).
        var securise = await CreationPcV2.ParametreAsync(geste, "IP_EXECUTOIRE_PAPIER_SECURISE", ct) == "1";
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        var ligne = RelancesRsurv.ValeursEdition(geste, idDemande);
        ligne["DMNED_TYPE_GENERATION"] = "EMISSION_SIMPLE";
        ligne["DMNED_PHASE_TRAITEMENT"] = "E";                                                   // PHASE_TRAITEMENT_GENERE (:411)
        ligne["DMNED_LIBELLE_DOCUMENT"] = "Titre exécutoire " + (titre.TypeInstance == "IP" ? "IP" : titre.TypeInstance == "RP" ? "OP" : "");
        ligne["DMNED_MEDIA"] = "IMPR";
        ligne["DMNED_CODE_ENTITE_SOURCE"] = "VIDIGED_INDEX";
        ligne["DMNED_VALEUR_ID_SOURCE"] = titre.Piece.Id.ToString(CultureInfo.InvariantCulture);
        ligne["DMNED_NUM_DOCUMENT_EDITION"] = numeroGed;
        ligne["DMNED_RECTO_VERSO"] = true;
        ligne["DMNED_AGRAFAGE"] = false;
        ligne["DMNED_AFF_AVANT_IMPRESSION"] = false;
        ligne["DMNED_IMPRESSION"] = true;
        ligne["DMNED_IMPRIMANTE"] = await ImprimanteAsync(geste, ct);
        ligne["DMNED_LOT"] = null;
        ligne["DMNED_TYPE_PAPIER"] = securise ? "SECURISE" : "NORMAL";
        ligne["DMNED_NOMBRE_EXEMPLAIRE"] = 1;
        ligne["DMNED_TYPE_DESTINATAIRE"] = destinataire is null ? null : "ENTITE";                // RIG_DEV : ENTITE (SURVIP 3108582), NULL (IPSUIVI 4215024)
        ligne["DMNED_DESIGNATION_DESTINATAIRE"] = destinataire is null || destinataire.EstDocumentInterne ? EditionsEvenementV2.DocumentInterne : destinataire.Libelle;
        if (destinataire is { EstDocumentInterne: false } d)
        {
            ligne["DMNED_CODE_ENTITE_DESTINATAIRE"] = d.Code.Length == 0 ? null : d.Code;
            ligne["DMNED_VALEUR_ID_DESTINATAIRE"] = d.Valeur.Length == 0 ? null : d.Valeur;
            ligne["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = d.Adresse.Length == 0 ? null : d.Adresse;
        }
        ligne["DMNED_LIBELLE_SOURCE"] = titre.Piece.Libelle.Length == 0 ? null : titre.Piece.Libelle;
        ligne["DMNED_LES_NUMEROS"] = lesNumeros;
        return await geste.InsererAsync("v2.DEMANDE_EDITION", "DMNED_ID_DMNED",
            ligne.Where(c => colonnes.Contains(c.Key)).ToDictionary(c => c.Key, c => c.Value), ct);
    }

    /// <summary>
    /// Range le titre en GED (GedRig.CreateGedRig puis Sauve, VidigedIndex.cs:392-405) : le PDF dans une archive ZIP, sous un nom de fichier
    /// temporaire « &lt;guid&gt;.pdf » ; rend le numero du document GED, que l'edition porte (DMNED_NUM_DOCUMENT_EDITION). La surveillance et
    /// le suivi des IP (<see cref="EcrireAsync"/>) et la copie executoire de la signature des ordonnances (EcrivainOrdonnancesASigner).
    /// </summary>
    // fix-ok: extraction, pas un correctif -- lot 20 du plan-0b5d53ce (04/12/2026, 3e passage) : la signature des ordonnances range la copie
    // executoire du premier demandeur comme le titre d'une IP (_nouvellePieceFormuleExecutoire, OPE_LISTE_ORDONNANCES.cs:3651-3687, appelle
    // le meme VidigedIndex.CreateDemandeEditionTitreExecutoireIP) ; le corps de la GED est sorti d'EcrireAsync tel quel, memes colonnes.
    internal static async Task<string> RangerAsync(GesteEnCours geste, Titre titre, CancellationToken ct)
    {
        var nomFichier = $"{Guid.NewGuid():D}.pdf";
        byte[] archive;
        using (var memoire = new MemoryStream())
        {
            using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
            await using (var entree = zip.CreateEntry(nomFichier).Open())
                await entree.WriteAsync(titre.Pdf, ct);
            archive = memoire.ToArray();
        }
        var numeroGed = Guid.NewGuid().ToString("D").ToUpperInvariant();
        var login = geste.Agent.CompteWindows;
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numeroGed, ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = nomFichier, ["GDRG_EXTENSION"] = "pdf",
            ["GDRG_REFERENCE"] = "DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION", ["GDRG_LOGIN_NT_ARCHIVAGE"] = login.Length > 35 ? login[..35] : login,
            ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        return numeroGed;
    }

    /// <summary>L'imprimante par defaut de l'agent (UTLST_IMPRIMANTE_DEFAUT), que RIG v2 pose sur le titre et la piece numerisee.</summary>
    internal static Task<string?> ImprimanteAgentAsync(GesteEnCours geste, CancellationToken ct) => ImprimanteAsync(geste, ct);

    /// <summary>La formule de la COPIE EXECUTOIRE du premier demandeur a la signature d'une ordonnance (_nouvellePieceFormuleExecutoire,
    /// OPE_LISTE_ORDONNANCES.cs:3655-3661, au mot pres) : le corps de la formule, deux retours a la ligne, puis « Certifiée conforme à la
    /// décision et revêtue de la formule exécutoire par le greffier, le &lt;jour&gt;. ».</summary>
    internal static string TexteSignature(DateTime jour)
        => Formule + Fdl + Fdl + "Certifiée conforme à la décision et revêtue de la formule exécutoire par le greffier, le " + Jour(jour) + ". ";

    /// <summary>« role repertoire » de l'instance (GenererLesNumeros, Edition\DemandeEdition.cs:1494 ; RIG_DEV 4215024 : « 2025IP01031
    /// 2025013780 »).</summary>
    internal static async Task<string> LesNumerosAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        await using var r = await geste.LireAsync(
            $"SELECT INSTN_NUM_ROLE, {(colonnes.Contains("INSTN_NUM_REP_GENERAL") ? "INSTN_NUM_REP_GENERAL" : "CAST(NULL AS varchar(20))")} AS Rep FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i",
            ct, new SqlParameter("@i", idInstance));
        if (!await r.ReadAsync(ct)) return "";
        var role = FormeLigne.Texte(r, "INSTN_NUM_ROLE").Trim();
        return FormeLigne.Texte(r, "Rep").Trim() is { Length: > 0 } rep ? $"{role} {rep}" : role;
    }

    // ------------------------------------------------------------------------------------------------------------- LE TEXTE DE LA FORMULE

    private const string Fdl = "\r\n";                                                           // Environment.NewLine de RIG v2

    /// <summary>Le corps de la formule executoire, au mot pres (OPE_TRAITEMENTS.cs:1103-1108 ; OPE_IPSUIVI.cs:2270-2297).</summary>
    private const string Formule =
        "En conséquence, la République Française mande et ordonne à tous Huissiers de Justice sur ce requis, de mettre " +
        "la présente décision à exécution. Aux Procureurs Généraux et aux Procureurs de la République près les " +
        "tribunaux judiciaires d'y tenir la main. A tous Commandants et Officiers de la force publique de prêter " +
        "main forte lorsqu'ils en seront légalement requis. En foi de quoi la présente décision a été signée par le juge " +
        "délégué et le greffier.";

    private static string Jour(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);  // ToShortDateString (fr-FR)

    /// <summary>La signification survenue de l'IP (ISIGNI, IPSIGNIF : TypeEvenement.IPSignification, EvenementProcedure.cs:609-614) :
    /// sa date et « à personne » / « non à personne » / rien (EVNPR_SIGNIF_A_PERSONNE) ; null sans elle.</summary>
    private static async Task<(DateTime Date, string APersonne)?> SignificationAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var colonnes = await RelancesRsurv.ColonnesAsync(geste, "v2.EVENEMENT_PROCEDURE", ct);
        await using var r = await geste.LireAsync($"""
            SELECT TOP (1) EVNPR_DATE, {(colonnes.Contains("EVNPR_SIGNIF_A_PERSONNE") ? "EVNPR_SIGNIF_A_PERSONNE" : "CAST(NULL AS bit)")} AS APersonne
            FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 AND EVNPR_CODE_EVE_PRO IN ('ISIGNI', 'IPSIGNIF')
            ORDER BY EVNPR_ID_EVNPR
            """, ct, new SqlParameter("@i", idInstance));
        if (!await r.ReadAsync(ct) || FormeLigne.DateDe(r, "EVNPR_DATE") is not { } date) return null;
        return (date, r["APersonne"] is bool b ? b ? "à personne" : "non à personne" : "");
    }

    /// <summary>Un evenement d'opposition de l'IP (IOIP, IPOPOS : TypeEvenement.IPReceptionOpposition), survenu ou non.</summary>
    private static async Task<bool> OppositionAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT TOP (1) 1 FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO IN ('IOIP', 'IPOPOS')",
                                        ct, new SqlParameter("@i", idInstance)) is not (null or DBNull);

    /// <summary>
    /// La formule de la SURVEILLANCE des IP (RecupPieceNum, OPE_TRAITEMENTS.cs:1070-1112) ; null sans signification survenue ou sans
    /// evenement d'opposition : RIG v2 ne reedite alors rien (:1077-1078, :1089-1090).
    /// </summary>
    internal static async Task<string?> TexteSurveillanceAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        if (await SignificationAsync(geste, idInstance, ct) is not { } s || !await OppositionAsync(geste, idInstance, ct)) return null;
        var jour = Jour(geste.Maintenant);
        return Fdl + $"Signification faite {s.APersonne} par acte d’Huissier de Justice le {Jour(s.Date)}." + Fdl +
               $"Vu sans opposition le {jour}." + Fdl + Fdl + Formule + Fdl + Fdl +
               $"Certifiée conforme à la décision et revêtue de la formule exécutoire par le greffier, le {jour}.";
    }

    /// <summary>
    /// La formule du 2e EXECUTOIRE du suivi IP (RecupPieceNum, OPE_IPSUIVI.cs:2221-2297, secondExecut) : decision acceptee d'une IP
    /// nouvelle loi -- la date de la decision, ou celle de sa 1re notification survenue (IPNOTPAR, IPNOTATT) ; sinon la signification
    /// survenue, l'opposition et la date du titre executoire deja delivre (ult_Titre_Executoire : l'evenement IPExecu survenu,
    /// :947-952). (texte, null) ; (null, null) quand RIG v2 ne reedite rien ; (null, refus) quand la date du 1er titre manque.
    /// </summary>
    internal static async Task<(string? Texte, string? Refus)> TexteSecondExecutoireAsync(GesteEnCours geste, int idInstance, bool nouvelleLoiAcceptee,
                                                                                       CancellationToken ct)
    {
        var jour = Jour(geste.Maintenant);
        if (nouvelleLoiAcceptee)
        {
            var dateDecision = await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) DCJDC_DATE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i ORDER BY DCJDC_NUM_ORDRE, DCJDC_ID_DCJDC
                """, ct, new SqlParameter("@i", idInstance)) as DateTime?;
            var notification = await RelancesRsurv.Scalaire(geste, """
                SELECT TOP (1) EVNPR_DATE FROM v2.EVENEMENT_PROCEDURE
                WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 AND EVNPR_CODE_EVE_PRO IN ('IPNOTPAR', 'IPNOTATT') ORDER BY EVNPR_DATE, EVNPR_ID_EVNPR
                """, ct, new SqlParameter("@i", idInstance)) as DateTime?;
            if ((notification ?? dateDecision) is not { } executoire) return (null, null);
            return (Fdl + Formule + Fdl + Fdl +
                    $"Certifiée conforme à la décision et revêtue de la formule exécutoire par le greffier, le {Jour(executoire)}." + Fdl +
                    $"Seconde copie conforme revêtue de la formule exécutoire délivrée le {jour}.", null);
        }
        if (await SignificationAsync(geste, idInstance, ct) is not { } s || !await OppositionAsync(geste, idInstance, ct)) return (null, null);
        // ult_Titre_Executoire : posee pour UN evenement IPExecu survenu (IEXECU, IPEXECUT, IPEXECUTLR -- typeEvenementPro, :616-619) ; sans
        // lui ou avec plusieurs, RIG v2 ecrirait « le 01/01/0001 » (Convert.ToDateTime(null)) : la V3 refuse.
        var executoires = new List<DateTime>();
        await using (var r = await geste.LireAsync("""
            SELECT EVNPR_DATE FROM v2.EVENEMENT_PROCEDURE
            WHERE EVNPR_ID_INSTN = @i AND EVNPR_SURVENU = 1 AND EVNPR_CODE_EVE_PRO IN ('IEXECU', 'IPEXECUT', 'IPEXECUTLR') AND EVNPR_DATE IS NOT NULL
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct)) executoires.Add(r.GetDateTime(0));
        if (executoires.Count != 1)
            return (null, $"Le 2e exécutoire reprend la date du titre exécutoire déjà délivré : l'IP en a {executoires.Count} (événements IEXECU, IPEXECUT, IPEXECUTLR survenus), il en faut un (OPE_IPSUIVI.cs:947-952).");
        var ult = Jour(executoires[0]);
        return (Fdl + $"Signification faite {s.APersonne} par acte d’Huissier de Justice le {Jour(s.Date)}." + Fdl +
                $"Vu sans opposition le {ult}." + Fdl + Fdl + Formule + Fdl + Fdl +
                $"Certifiée conforme à la décision et revêtue de la formule exécutoire par le greffier, le {ult}." + Fdl +
                $"Seconde copie conforme revêtue de la formule exécutoire délivrée le {jour}.", null);
    }

    // ------------------------------------------------------------------------------------------------------------- LE PDF DANS VIDIGED

    /// <summary>Le PDF du document <paramref name="guid"/> de la base VidiGED JUDICIAIRE du greffe : (octets, -, -), ou (null, absent, -)
    /// s'il n'y est pas, ou (null, -, refus) si la base ne peut pas etre lue.</summary>
    internal static async Task<(byte[]? Pdf, bool Absent, string? Refus)> LirePdfAsync(GesteEnCours geste, string guid, CancellationToken ct)
    {
        var greffe = await BodaccV2.CodeGreffeAsync(geste, ct);
        if (greffe is null)
            return (null, false, "Le greffe de la base est inconnu (aucune reprise des bases communes, commun.Reprise) : RIG v3 ne sait pas quelle base VidiGED lire.");
        if ((await EditionsV2.ColonnesAsync(geste, "commun.VIDIGED_BASE", ct)).Count == 0)
            return (null, false, "Le catalogue des bases VidiGED (commun.VIDIGED_BASE, Base\\migrations\\REC-013_vidiged-base.sql) est absent de la base du greffe : jouez ses migrations.");
        string? serveur = null, nomBase = null, compte = null, motDePasse = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) VIDB_SERVEUR_BD, VIDB_NOMBASE_BD, VIDB_USER_DIRECT, VIDB_PWD_DIRECT FROM commun.VIDIGED_BASE
            WHERE VIDB_CODE_GREFFE = @g AND VIDB_NOM = @n ORDER BY VIDB_ID_VIDB
            """, ct, new SqlParameter("@g", greffe), new SqlParameter("@n", BaseJudiciaire)))
            if (await r.ReadAsync(ct))
            {
                serveur = FormeLigne.Texte(r, "VIDB_SERVEUR_BD").Trim();
                nomBase = FormeLigne.Texte(r, "VIDB_NOMBASE_BD").Trim();
                compte = FormeLigne.Texte(r, "VIDB_USER_DIRECT").Trim();
                motDePasse = Dechiffrer(FormeLigne.Texte(r, "VIDB_PWD_DIRECT"));
            }
        if (serveur is null)
            return (null, false, $"La base VidiGED {BaseJudiciaire} du greffe {greffe} n'est pas au catalogue commun.VIDIGED_BASE (repris de COMMUN_RIG) : RIG v3 ne sait pas où lire l'ordonnance numérisée.");

        string? chemin = null;
        int offset = 0, longueur = 0;
        bool compression = false;
        var cs = new SqlConnectionStringBuilder
        {
            DataSource = serveur, InitialCatalog = nomBase, UserID = compte, Password = motDePasse ?? "", ApplicationName = "Vidiged",
            TrustServerCertificate = true, ConnectTimeout = 15,
        };
        try
        {
            await using var cn = new SqlConnection(cs.ConnectionString);
            await cn.OpenAsync(ct);
            await using var cmd = new SqlCommand("""
                SELECT CODE_FORMAT_DOCUMENT.EXTENSION, CD.CHEMIN, FORMAT_DOCUMENT.COMPRESSION, FORMAT_DOCUMENT.OFFSET, FORMAT_DOCUMENT.LONGUEUR,
                       DOCUMENT.NOM_DOC_SOURCE
                FROM CD
                INNER JOIN FORMAT_DOCUMENT ON CD.ID_CD = FORMAT_DOCUMENT.ID_CD
                INNER JOIN [DOCUMENT] ON FORMAT_DOCUMENT.ID_DOC = [DOCUMENT].ID_DOC
                INNER JOIN CODE_FORMAT_DOCUMENT ON FORMAT_DOCUMENT.CODE_FORMAT_DOCUMENT = CODE_FORMAT_DOCUMENT.CODE_FORMAT_DOCUMENT
                WHERE [DOCUMENT].GUID = @guid
                ORDER BY ISNULL(DATE_SUPPRESSION, GETDATE() + 1) DESC
                """, cn);
            // Un texte simple, comme le litteral de RIG v2 (DBString.ToSQL) : un nvarchar convertirait la colonne de DOCUMENT, ligne par ligne.
            cmd.Parameters.Add(new SqlParameter("@guid", System.Data.SqlDbType.VarChar, 40) { Value = guid });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            // VidiGedReadOnly.cs:80-96 : la derniere ligne lue, sauf celle dont l'extension est celle du fichier source, qui arrete la lecture.
            while (await r.ReadAsync(ct))
            {
                chemin = Convert.ToString(r["CHEMIN"], CultureInfo.InvariantCulture)?.Trim();
                offset = Convert.ToInt32(r["OFFSET"], CultureInfo.InvariantCulture) + 71;
                longueur = Convert.ToInt32(r["LONGUEUR"], CultureInfo.InvariantCulture) - 1;
                compression = r["COMPRESSION"] is bool c ? c : Convert.ToInt32(r["COMPRESSION"], CultureInfo.InvariantCulture) != 0;
                var source = Convert.ToString(r["NOM_DOC_SOURCE"], CultureInfo.InvariantCulture) ?? "";
                if (string.Equals((Convert.ToString(r["EXTENSION"], CultureInfo.InvariantCulture) ?? "").Trim(), Path.GetExtension(source), StringComparison.OrdinalIgnoreCase)) break;
            }
        }
        catch (SqlException e)
        {
            return (null, false, $"La base VidiGED {BaseJudiciaire} du greffe ({serveur}, {nomBase}) n'a pas pu être lue : {e.Message}");
        }
        if (chemin is null || compression || longueur <= 0) return (null, true, null);
        byte[] octets;
        try
        {
            await using var f = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            f.Seek(offset, SeekOrigin.Begin);
            octets = new byte[longueur];
            await f.ReadExactlyAsync(octets, ct);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
            return (null, true, null);                                                           // « Erreur de lecture » : null (:103-106)
        }
        if (!octets.AsSpan().StartsWith("%PDF"u8))
            return (null, false, $"Le document VidiGED {guid} n'est pas un PDF : RIG v2 ne sait pas le passer en PDF (TranformationFormat.cs:283-289).");
        return (octets, false, null);
    }

    /// <summary>RigStringTools.RigDecrypter (RigTools\TOOLS\RigStringTools.cs:79-96) : chaque paire hexadecimale, XOR la cle.</summary>
    internal static string? Dechiffrer(string chiffre)
    {
        if (string.IsNullOrEmpty(chiffre)) return null;
        var clair = new System.Text.StringBuilder(chiffre.Length / 2);
        for (int i = 0, k = 0; i + 1 < chiffre.Length; i += 2, k++)
        {
            if (k == CleCryptageVidiged.Length) k = 0;
            clair.Append((char)(Convert.ToInt32(chiffre.Substring(i, 2), 16) ^ CleCryptageVidiged[k]));
        }
        return clair.ToString();
    }

    /// <summary>RigStringTools.RigCrypter (:69-77), pour les bancs qui posent un catalogue : chaque caractere XOR la cle, en hexadecimal.</summary>
    internal static string Chiffrer(string clair)
        => string.Concat(clair.Select((c, i) => ((int)(c ^ CleCryptageVidiged[i % CleCryptageVidiged.Length])).ToString("X2", CultureInfo.InvariantCulture)));

    // ------------------------------------------------------------------------------------------------------------- LE SCEAU

    /// <summary>L'image du sceau et ses tailles (ELEMENT_FUSION), ou null si l'element n'existe pas (RIG v2 continue sans sceau, :384-386).</summary>
    internal sealed record Sceau(byte[] Image, int HauteurMaxMm, int LargeurMaxMm, int RognerMm);

    private static async Task<(Sceau? Sceau, string? Refus)> SceauAsync(GesteEnCours geste, string typeInstance, CancellationToken ct)
    {
        var code = typeInstance == "IP" ? "TYPE_SCEAU_TITRE_EXECUTOIRE_IP" : "TYPE_SCEAU_COPIE_EXECUTOIRE";
        var reference = await CreationPcV2.ParametreAsync(geste, code, ct) is { Length: > 0 } p ? p : "SCEAU_SEUL";
        if ((await EditionsV2.ColonnesAsync(geste, "v2.ELEMENT_FUSION", ct)).Count == 0) return (null, null);
        string? document = null;
        int hauteur = 0, largeur = 0, rogner = 0;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ELMFS_NUM_DOCUMENT, ELMFS_HAUTEUR_MAX_MM, ELMFS_LARGEUR_MAX_MM, ELMFS_ROGNER_MM FROM v2.ELEMENT_FUSION
            WHERE ELMFS_REFERENCE = @r ORDER BY ELMFS_PAR_DEFAUT DESC, ELMFS_ID_ELMFS
            """, ct, new SqlParameter("@r", reference)))
            if (await r.ReadAsync(ct))
            {
                int E(string c) => r[c] is DBNull ? 0 : Convert.ToInt32(r[c], CultureInfo.InvariantCulture);
                document = FormeLigne.Texte(r, "ELMFS_NUM_DOCUMENT").Trim();
                (hauteur, largeur, rogner) = (E("ELMFS_HAUTEUR_MAX_MM"), E("ELMFS_LARGEUR_MAX_MM"), E("ELMFS_ROGNER_MM"));
            }
        if (document is null) return (null, null);
        byte[]? archive = null;
        var nom = "";
        await using (var r = await geste.LireAsync("SELECT TOP (1) GDRG_FICHIER, GDRG_NOM_FICHIER FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @d", ct,
                         new SqlParameter("@d", document)))
            if (await r.ReadAsync(ct))
            {
                archive = r["GDRG_FICHIER"] as byte[];
                nom = FormeLigne.Texte(r, "GDRG_NOM_FICHIER");
            }
        if (archive is null)
            return (null, $"Le sceau « {reference} » (document GED {document}) n'a pas de fichier dans la GED du greffe : le titre exécutoire ne peut pas le porter.");
        var image = FichierGed.Extraire(archive, nom, out var motif);
        return image is null ? (null, $"Le sceau « {reference} » n'a pas pu être lu dans la GED : {motif}") : (new Sceau(image, hauteur, largeur, rogner), null);
    }

    // ------------------------------------------------------------------------------------------------------------- LA FORMULE ET LE SCEAU

    /// <summary>Aspose.Pdf.PageSize.A4.Height (MilimetreToPixel, AmiAsposePdf.Calcul.cs:9-14).</summary>
    private const double HauteurA4 = 842;

    private static double Mm(double mm) => mm * HauteurA4 / 297.0;

    /// <summary>GetPixelFromPoint (AmiAsposePdf.ItextSharp.cs:400-412).</summary>
    private static int PixelDePoint(int point) => point switch
    {
        6 => 8, 7 => 9, 8 => 11, 9 => 12, 10 => 13, 11 => 15, 12 => 16, 13 => 17, 14 => 19, 15 => 21, 16 => 22, 17 => 23, 18 => 24,
        19 => 26, 20 => 26, 21 => 29, 22 => 29, 23 => 32, 24 => 32, 25 => 35, 26 => 35, 27 => 36, 28 => 37, 29 => 38, 30 => 40,
        31 => 42, 32 => 42, 33 => 45, 34 => 45, _ => 48,
    };

    /// <summary>
    /// TagPdfAllPage (AmiAsposePdf.Tag.cs:52-330) pour le titre executoire : pied de page a gauche, sceau a droite, sur la page de
    /// l'ordonnance (OrdoLast). Rend le PDF revetu, ou null et le refus.
    /// </summary>
    internal static (byte[]? Pdf, string? Refus) Apposer(byte[] pdf, Piece piece, string texte, Sceau? sceau)
    {
        const double FontePoints = 10, MargeTexteMm = 6, MargeDroite = 20, MargePied = 10, EspaceDatamatrix = 10;
        var numeroOrdo = piece.DernierePageOrdo ?? piece.NbPages ?? -1;                         // :355
        int nombrePages;
        double largeur, hauteur, hauteurPage1;
        int rotation;
        using (var lu = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import))
        {
            nombrePages = lu.PageCount;
            hauteurPage1 = lu.Pages[0].Height.Point;
            var p = numeroOrdo >= 1 && numeroOrdo <= nombrePages ? lu.Pages[numeroOrdo - 1] : null;
            largeur = p?.Width.Point ?? 0;
            hauteur = p?.Height.Point ?? 0;
            rotation = p?.Rotate ?? 0;
        }
        // _calcOrdo(OrdoLast) : la page de l'ordonnance ; sans elle (-1), la derniere -- mais alors la fin du datamatrix ne vaut pas pour
        // elle (useEndDatamatrix exige pageNo == NumeroPageOrdonnance, :142) et RIG v2 detecte la fin du texte dans l'image.
        if (numeroOrdo < 1 || piece.FinDatamatrix is null or 0)
            return (null, $"La fin du texte de l'ordonnance numérisée {piece.Libelle} n'est pas connue de VidiGED (page de l'ordonnance ou fin du datamatrix vide) : RIG v2 la détecte dans l'image de la page (DetecterPositionFinTexte, Aspose), que RIG v3 ne reprend pas.");
        if (numeroOrdo > nombrePages)
            return (null, $"La page de l'ordonnance numérisée ({numeroOrdo}) dépasse son PDF ({nombrePages} page{(nombrePages > 1 ? "s" : "")}) : RIG v2 n'y poserait aucune formule.");

        var hauteurDocument = piece.Hauteur is > 0 ? piece.Hauteur.Value : hauteurPage1;          // :86-87
        var coef = hauteur / hauteurDocument;
        var rapport = HauteurA4 / Math.Max(hauteur, largeur);
        var taille = FontePoints / rapport;
        var fonte = new XFont("Times New Roman", taille);
        var lignes = Decouper(texte, largeur - (Mm(sceau?.LargeurMaxMm ?? 0) + 0 + Mm(MargeTexteMm) + MargeDroite), fonte);
        var hauteurLigne = PixelDePoint((int)Math.Ceiling(taille));
        var hauteurTexte = (double)((int)(hauteurLigne * 1.3) * lignes.Count);                  // :125-136

        // La place sous le datamatrix (:142-161) ; s'il en manque, la page est reduite (:163-205).
        var fin = (double)piece.FinDatamatrix.Value;
        var depuisHaut = fin + Mm(EspaceDatamatrix);
        var reserveSceau = Mm(sceau?.HauteurMaxMm ?? 0) - Mm(sceau?.RognerMm ?? 0);
        var necessaire = Math.Max(reserveSceau, hauteurTexte);
        var restante = (hauteurDocument - depuisHaut) * coef - Mm(MargePied);
        if (necessaire > restante)
        {
            if (rotation % 360 != 0)
                return (null, $"La page {numeroOrdo} de l'ordonnance numérisée est tournée ({rotation}°) et manque de place pour la formule : la réduction d'une page en paysage (UnzoomY) n'est pas reprise par RIG v3.");
            var manque = (necessaire - restante) / rapport;
            var ratio = hauteur / (hauteur + manque);
            pdf = Reduire(pdf, numeroOrdo, ratio);
            depuisHaut = fin * ratio + Mm(EspaceDatamatrix);
        }
        var basTexte = (hauteurDocument - depuisHaut) * coef - 5;                                // depuis le bas de page (:248-251)

        using var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
        var page = doc.Pages[numeroOrdo - 1];
        using (var gfx = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append))
        {
            // Le texte : la derniere ligne la plus basse, une ligne de hauteurLigne au-dessus de l'autre (:258-270).
            var x = Mm(MargeTexteMm) / rapport;
            for (var i = 0; i < lignes.Count; i++)
                gfx.DrawString(lignes[i], fonte, XBrushes.Black, x, hauteur - (basTexte - hauteurLigne * (i + 1)), XStringFormats.BaseLineLeft);
            // Le sceau : a droite, sa hauteur maxi ramenee a l'A4, le haut au niveau du texte (:274-326).
            if (sceau is not null)
            {
                using var image = XImage.FromStream(new MemoryStream(sceau.Image));
                var reserve = sceau.HauteurMaxMm > 0 ? Mm(sceau.HauteurMaxMm) : 0;
                var zoom = (sceau.HauteurMaxMm > 0 ? reserve / image.PixelHeight : 1.0) / rapport;
                var (l, h) = (image.PixelWidth * zoom, image.PixelHeight * zoom);
                var xSceau = largeur - l - 0 - MargeDroite;
                var bas = basTexte - reserve / rapport;
                gfx.DrawImage(image, xSceau, hauteur - (bas + h), l, h);
            }
        }
        using var sortie = new MemoryStream();
        doc.Save(sortie, false);
        return (sortie.ToArray(), null);
    }

    /// <summary>_DecouperFormule / _RechercherPositionMax (AmiAsposePdf.FormuleExecutoire.cs:19-61) : chaque ligne du texte, suivie d'une
    /// espace, coupee a la derniere espace qui tient dans la largeur (moins 20 points, la mesure GDI+ ramenee par 33/45).</summary>
    internal static List<string> Decouper(string texte, double largeurMax, XFont fonte)
    {
        var mesure = XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards);
        bool Tient(string s) => mesure.MeasureString(s, fonte).Width * 96 / 72 * 33 <= (largeurMax - 20) * 45;
        var lignes = new List<string>();
        foreach (var brute in texte.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            var reste = brute + " ";
            while (reste.Length > 0)
            {
                var pos = reste.Length;
                while (pos > 0 && !(Tient(reste[..pos]) && reste[pos - 1] == ' ')) pos--;
                if (pos == 0) pos = reste.Length;                                                  // un mot plus large que la page : entier
                lignes.Add(reste[..pos]);
                reste = reste[pos..];
            }
        }
        return lignes;
    }

    /// <summary>UnzoomY (AmiAsposePdf.ItextSharp.cs:867-960) pour une page en portrait : la page <paramref name="numero"/> redessinee a
    /// <paramref name="ratio"/> de sa hauteur, le haut fixe, sa largeur inchangee ; les autres pages telles quelles.</summary>
    private static byte[] Reduire(byte[] pdf, int numero, double ratio)
    {
        using var source = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
        using var forme = XPdfForm.FromStream(new MemoryStream(pdf));
        using var sortie = new PdfDocument();
        for (var i = 0; i < source.PageCount; i++)
        {
            if (i + 1 != numero) { sortie.AddPage(source.Pages[i]); continue; }
            var p = sortie.AddPage();
            p.Width = source.Pages[i].Width;
            p.Height = source.Pages[i].Height;
            forme.PageNumber = numero;
            using var gfx = XGraphics.FromPdfPage(p);
            gfx.DrawImage(forme, 0, 0, p.Width.Point, p.Height.Point * ratio);
        }
        using var flux = new MemoryStream();
        sortie.Save(flux, false);
        return flux.ToArray();
    }

    /// <summary>L'imprimante par defaut de l'agent (UTLST_IMPRIMANTE_DEFAUT, VidigedIndex.cs:420 ; OPE_TRAITEMENTS.cs:1114) : sa preference
    /// « Imprimante » dans la V3, comme EcrivainSuiviDematerialisation.</summary>
    private static async Task<string?> ImprimanteAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Valeur FROM soc.Preference WHERE IdCompte = @id AND Nom = 'Imprimante'", ct,
                                                  new SqlParameter("@id", geste.Agent.Id));
        return await r.ReadAsync(ct) ? EcrivainSuiviDematerialisation.TexteJson(r.GetString(0)) : null;
    }
}
