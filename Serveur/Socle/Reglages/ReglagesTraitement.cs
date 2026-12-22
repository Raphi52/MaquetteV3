using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Reglages;

/// <summary>Comment une fonction de RIG v2 lit un reglage de traitement (le texte de sa cle dans GRF_PARAM_TEST).</summary>
public enum RegleTraitement
{
    /// <summary>Actif si le texte vaut exactement « 1 » (GetParametre(...) == "1") : absent, il est inactif.</summary>
    EgalUn,
    /// <summary>Actif sauf si le texte vaut « 0 » (FUSION_IMAGES_DEMAT : != "0") : absent, il est actif.</summary>
    SaufZero,
    /// <summary>Actif si le texte est vide ou vaut « 1 » (ArriveeNumerisationAllowed, OPE_DEMANDE.cs:284-287) : absent, il est actif.</summary>
    VideOuUn,
}

/// <summary>Un reglage de traitement que lit une fonction de RIG v2 : sa cle, ce qu'il change, sa regle et la ligne qui le lit.</summary>
public sealed record ReglageTraitementV2(string Cle, string Libelle, RegleTraitement Regle, string SourceV2)
{
    /// <summary>Ce que la fonction de RIG v2 tire du texte <paramref name="valeur"/> (« » si la cle est absente).</summary>
    public bool Actif(string valeur) => Regle switch
    {
        RegleTraitement.EgalUn => valeur == "1",
        RegleTraitement.SaufZero => valeur != "0",
        RegleTraitement.VideOuUn => string.IsNullOrWhiteSpace(valeur) || valeur == "1",
        _ => throw new ArgumentOutOfRangeException(nameof(valeur)),
    };

    public string RegleEnClair => Regle switch
    {
        RegleTraitement.EgalUn => "actif si « 1 », sinon inactif (absent : inactif)",
        RegleTraitement.SaufZero => "actif sauf si « 0 » (absent : actif)",
        _ => "actif si vide ou « 1 » (absent : actif)",
    };
}

/// <summary>
/// LES REGLAGES DE TRAITEMENT PROPRES A CHAQUE GREFFE (TRA-020, lot 5 du plan-78e3a1ea). Dans RIG v2, chaque greffe porte dans SA ligne
/// de COMMUN_RIG.dbo.GREFFE une liste « CLE=valeur;CLE=valeur » (colonne GRF_PARAM_TEST, lue par RigGreffe.ParamTest, RigGreffe.cs:507-524)
/// qui choisit, greffe par greffe, le chemin d'un traitement : nouvelles commandes web, tribunal digital, service Word, impression PaperCut...
/// Elle est saisie en texte libre par l'outil d'exploitation PROC_GREFFE (OPE_EDITER_GREFFE.cs:56) ; la reprise SOC-003 l'a gardee dans
/// la base commune V3, ligne <c>soc.GreffeInfoV2 (CodeGreffe, 'GRF_PARAM_TEST')</c>, colonne Texte (RepriseCatalogue.cs:69-80).
///
/// CE QUE FAIT CETTE CLASSE, comme AmiSystem.ListeParametre (Outils\AmiDLL\AmiSystem\ListeParametre.cs) :
///   - LIRE (<see cref="Lire"/>) : guillemets d'entourage otes (_DeleteQuote), morceaux coupes au « ; », chaque morceau sans ses espaces de
///     bord coupe au PREMIER « = » (SetParametreUnique) ; la cle se compare sans casse, sans accent et sans espace de bord (_ClefUpperKey) ;
///     une cle repetee : la derniere valeur gagne (SetParametre) ; une cle absente vaut « » (GetParametre). Un morceau sans « = » (forme
///     « /g 9999 » des lignes de commande) n'est pas une cle de traitement : il reste dans le texte, ignore.
///   - ECRIRE UNE CLE (<see cref="Poser"/>) : la V2 reecrit tout le texte a la main ; la V3 change la SEULE cle visee, les autres morceaux
///     restent au caractere pres et dans leur ordre ; une cle absente s'ajoute a la fin ; une valeur nulle retire la cle (DelParametre).
///   - QUI LIT QUOI : <see cref="Connus"/>, chaque cle que lit une fonction de RIG v2, avec sa regle (== "1", != "0", vide ou "1") et la
///     ligne qui la lit. Une fonction de la V3 lit le sien par <see cref="LireAsync"/> puis <see cref="ListeTraitement.Actif"/>.
/// </summary>
public static class ReglagesTraitement
{
    /// <summary>La colonne de la ligne commune du greffe (COMMUN_RIG.dbo.GREFFE.GRF_PARAM_TEST, varchar(max)).</summary>
    public const string Colonne = "GRF_PARAM_TEST";

    public static readonly ReglageTraitementV2 TribunalDigital = new("TRIBUNAL_DIGITAL", "Tribunal digital (dépôts en ligne)", RegleTraitement.EgalUn,
        "RigGreffe.cs:548 (et RIG_PARAMETRE DESACTIVER_IDENUM à faux)");
    public static readonly ReglageTraitementV2 ImprimerSiTd = new("IMPRIMER_SI_TD", "Imprimer aussi ce qui part au coffre-fort", RegleTraitement.EgalUn, "RigGreffe.cs:554");
    public static readonly ReglageTraitementV2 WordParLaBase = new("WORD_BY_BD", "Service Word passant par la base", RegleTraitement.EgalUn, "RigGreffe.cs:562");
    public static readonly ReglageTraitementV2 NouvellesCommandesWeb = new("CMDWEB_NEW", "Nouvelles commandes web", RegleTraitement.EgalUn, "RigGreffe.cs:571");
    public static readonly ReglageTraitementV2 NouveauDasBeneficiaires = new("NewProcDasBen", "Nouveau traitement des DAS bénéficiaires", RegleTraitement.EgalUn, "RigGreffe.cs:599");
    public static readonly ReglageTraitementV2 AncienneSaisieAdresse = new("OLD_OCX_ADRESSE", "Ancienne saisie d'adresse", RegleTraitement.EgalUn, "RigGreffe.cs:531");
    public static readonly ReglageTraitementV2 PaperCut = new("PAPERCUT_ACTIF", "Impression par PaperCut", RegleTraitement.EgalUn, "RigPrint\\Enveloppe.cs:262");
    public static readonly ReglageTraitementV2 AncienTableauDestinataires = new("OLD_TAB", "Ancien tableau des destinataires", RegleTraitement.EgalUn, "PROC_TABLEAU_LOT_2\\OPE_TABLOT2.cs:91");
    public static readonly ReglageTraitementV2 NouvelleSignature = new("XSIGN_APP", "Nouvelle application de signature", RegleTraitement.EgalUn, "RCS\\Exe\\Signature\\Signature.cs:24");
    public static readonly ReglageTraitementV2 ImpressionDirecte = new("SVC_IMP_DIRECT", "Service d'impression : fichiers lus sur place", RegleTraitement.EgalUn, "ServiceImpression.svc.cs:23");
    public static readonly ReglageTraitementV2 ImpressionSansBase = new("SVRIMPNODB", "Service d'impression sans trace en base", RegleTraitement.EgalUn, "TravailImpressionBD.cs:86");
    public static readonly ReglageTraitementV2 LignesEnGed = new("LIGNE_EN_GED_RIG", "Lignes rangées dans la GED du greffe", RegleTraitement.EgalUn, "ServiceFichiers\\RemoteOperationFichier.cs:713");
    public static readonly ReglageTraitementV2 CachePdfGed = new("CACHE_GED_RIG_PDF", "Copie PDF des documents de la GED", RegleTraitement.EgalUn, "ServiceFichiers\\METIER\\GedRig.cs:240");
    public static readonly ReglageTraitementV2 RedactionPdfImage = new("REDA_PDF_IMAGE", "Rédaction : PDF en images", RegleTraitement.EgalUn, "RigTools\\TOOLS\\FusionDocPdf.cs:63");
    public static readonly ReglageTraitementV2 MaquettesConverties = new("MAQ_ASPOSE_AUTO", "Maquettes HTML converties à l'affichage", RegleTraitement.EgalUn, "RigAffichageDoc\\Traitement.cs:218");
    public static readonly ReglageTraitementV2 DcaSimplifiee = new("DCA_PRESENTATION_SIMPLIFIEE", "Comptes annuels en présentation simplifiée", RegleTraitement.EgalUn, "FluxGeneriqueDca.cs:259");
    public static readonly ReglageTraitementV2 AlerteMemoire = new("ALERTE_DEPASSEMENT_MEMOIRE", "Alerte de dépassement de mémoire", RegleTraitement.EgalUn, "RigControls\\DebugControls.cs:36");
    public static readonly ReglageTraitementV2 FusionImagesDemat = new("FUSION_IMAGES_DEMAT", "Images d'un dépôt dématérialisé réunies en une", RegleTraitement.SaufZero, "PlugInTraitementPDF_DEMAT_1_PDF.cs:23");
    public static readonly ReglageTraitementV2 NumerisationArrivee = new("ArriveeNumerisationAllowed", "Numérisation à l'arrivée du courrier", RegleTraitement.VideOuUn, "PROC_ARRIVEE\\OPE_DEMANDE.cs:284-287");

    /// <summary>Les reglages de traitement que lit une fonction de RIG v2 (grep « ParamTest.GetParametre( » du depot V2, 18/12/2026). Hors
    /// liste : FULL_DEMAT (RigGreffe.cs:581-591, toujours vrai depuis le 29/05/2020) et CACHE_GED_RIG_PS (lecture en commentaire).</summary>
    public static IReadOnlyList<ReglageTraitementV2> Connus { get; } =
    [
        TribunalDigital, ImprimerSiTd, WordParLaBase, NouvellesCommandesWeb, NouveauDasBeneficiaires, AncienneSaisieAdresse, PaperCut,
        AncienTableauDestinataires, NouvelleSignature, ImpressionDirecte, ImpressionSansBase, LignesEnGed, CachePdfGed, RedactionPdfImage,
        MaquettesConverties, DcaSimplifiee, AlerteMemoire, FusionImagesDemat, NumerisationArrivee,
    ];

    /// <summary>La cle comparee comme _ClefUpperKey (AmiString.NoAccentPourCompareSql) : sans espace de bord, sans accent, en majuscules.</summary>
    public static string CleComparee(string cle)
    {
        var decomposee = cle.Trim().Normalize(NormalizationForm.FormD);
        var sans = new StringBuilder(decomposee.Length);
        foreach (var c in decomposee)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sans.Append(c);
        return sans.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    /// <summary>Le texte sans ses guillemets d'entourage (_DeleteQuote : meme caractere « " » ou « ' » au debut et a la fin).</summary>
    private static string SansGuillemets(string texte)
        => texte.Length >= 2 && texte[0] == texte[^1] && texte[0] is '"' or '\'' ? texte[1..^1] : texte;

    /// <summary>Les morceaux « cle=valeur » du texte, dans l'ordre ; un morceau sans « = » a une cle nulle.</summary>
    private static IEnumerable<(string? Cle, string Valeur)> Morceaux(string texte)
    {
        foreach (var brut in SansGuillemets(texte).Split(';'))
        {
            var morceau = brut.Trim();
            if (morceau.Length == 0) continue;
            var egal = morceau.IndexOf('=', StringComparison.Ordinal);
            yield return egal < 0 ? (null, morceau) : (morceau[..egal], morceau[(egal + 1)..]);
        }
    }

    /// <summary>Lit le texte d'une liste de reglages de traitement.</summary>
    public static ListeTraitement Lire(string? texte)
    {
        var valeurs = new Dictionary<string, (string Cle, string Valeur)>(StringComparer.Ordinal);
        foreach (var (cle, valeur) in Morceaux(texte ?? ""))
        {
            if (cle is null) continue;
            var comparee = CleComparee(cle);
            // SetParametre : une cle deja vue garde son ecriture d'origine et prend la nouvelle valeur.
            valeurs[comparee] = valeurs.TryGetValue(comparee, out var deja) ? (deja.Cle, valeur) : (cle, valeur);
        }
        return new ListeTraitement(texte ?? "", valeurs);
    }

    /// <summary>
    /// Le texte apres avoir pose <paramref name="cle"/> a <paramref name="valeur"/> (null : la retire). Les autres morceaux restent tels
    /// quels, dans leur ordre ; chaque morceau de la cle (une cle repetee en a plusieurs) prend la valeur, ou disparait ; une cle absente
    /// s'ajoute a la fin. Les guillemets d'entourage tombent (la V2 les ote a la lecture).
    /// </summary>
    public static string Poser(string? texte, string cle, string? valeur)
    {
        var comparee = CleComparee(cle);
        var morceaux = new List<string>();
        var trouvee = false;
        foreach (var brut in SansGuillemets(texte ?? "").Split(';'))
        {
            var morceau = brut.Trim();
            if (morceau.Length == 0) continue;
            var egal = morceau.IndexOf('=', StringComparison.Ordinal);
            if (egal >= 0 && CleComparee(morceau[..egal]) == comparee)
            {
                trouvee = true;
                if (valeur is not null) morceaux.Add(morceau[..egal] + "=" + valeur);
                continue;
            }
            morceaux.Add(brut);
        }
        if (!trouvee && valeur is not null) morceaux.Add(cle.Trim() + "=" + valeur);
        return string.Join(";", morceaux);
    }

    /// <summary>Pourquoi la liste ne peut pas garder cette cle ou cette valeur ; null si elle le peut. Un « ; » couperait la valeur en deux
    /// morceaux ; une cle vide ou avec « = » ne se relirait pas ; un saut de ligne casserait la saisie de PROC_GREFFE (une ligne).</summary>
    public static string? Refus(string cle, string? valeur)
    {
        if (cle.Trim().Length == 0 || cle.Contains('=') || cle.Contains(';') || cle.Any(char.IsControl))
            return $"La clé « {cle} » ne peut pas entrer dans la liste du greffe : ni vide, ni « = », ni « ; ».";
        if (valeur is not null && (valeur.Contains(';') || valeur.Any(char.IsControl)))
            return $"La valeur « {valeur} » ne peut pas entrer dans la liste du greffe : un « ; » ou un saut de ligne la couperait.";
        return null;
    }

    /// <summary>Le texte de la liste du greffe <paramref name="code"/> dans la base commune ; null si sa ligne n'existe pas.</summary>
    internal static async Task<string?> TexteAsync(SqlConnection commune, SqlTransaction? tx, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT COALESCE(Texte, CONVERT(nvarchar(max), Valeur), N'') FROM soc.GreffeInfoV2 {(tx is null ? "" : "WITH (UPDLOCK)")}
            WHERE CodeGreffe = @c AND Colonne = @col
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@c", System.Data.SqlDbType.VarChar, 20) { Value = code });
        cmd.Parameters.Add(new SqlParameter("@col", System.Data.SqlDbType.VarChar, 128) { Value = Colonne });
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>Les reglages de traitement du greffe <paramref name="code"/>, lus dans la base commune (<paramref name="commune"/>) :
    /// la porte d'une fonction de la V3 qui en lit un. Un greffe sans liste : toutes les cles absentes.</summary>
    public static async Task<ListeTraitement> LireAsync(SqlConnection commune, string code, CancellationToken ct = default)
        => Lire(await TexteAsync(commune, null, code, ct));

    /// <summary>Ecrit le texte de la liste du greffe dans <paramref name="tx"/> (la ligne se cree si la reprise ne l'a pas posee).</summary>
    internal static async Task EcrireAsync(SqlConnection commune, SqlTransaction tx, string code, string texte, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE soc.GreffeInfoV2 SET Texte = @t, Valeur = NULL WHERE CodeGreffe = @c AND Colonne = @col;
            IF @@ROWCOUNT = 0
                INSERT INTO soc.GreffeInfoV2 (CodeGreffe, Colonne, Valeur, Texte, TypeV2, ReprisLe)
                VALUES (@c, @col, NULL, @t, 'varchar(max)', SYSDATETIME());
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@c", System.Data.SqlDbType.VarChar, 20) { Value = code });
        cmd.Parameters.Add(new SqlParameter("@col", System.Data.SqlDbType.VarChar, 128) { Value = Colonne });
        cmd.Parameters.Add(new SqlParameter("@t", System.Data.SqlDbType.NVarChar, -1) { Value = texte });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>La vue d'une liste : chaque reglage connu (present ou non), puis chaque cle qu'aucune fonction ne lit, dans l'ordre du texte.</summary>
    public static ReglagesTraitementGreffe Vue(string code, ListeTraitement liste, bool peutModifier)
    {
        var connus = Connus.Select(r =>
        {
            var present = liste.Contient(r.Cle);
            var valeur = liste.Valeur(r.Cle);
            return new ReglageTraitement(present ? liste.Ecriture(r.Cle) : r.Cle, r.Libelle, valeur, present, r.Actif(valeur), r.RegleEnClair, r.SourceV2);
        });
        var cles = Connus.Select(r => CleComparee(r.Cle)).ToHashSet(StringComparer.Ordinal);
        var autres = liste.Cles.Where(c => !cles.Contains(CleComparee(c)))
            .Select(c => new ReglageTraitement(c, "Lu par aucune fonction de RIG v2", liste.Valeur(c), true, null, null, null));
        return new ReglagesTraitementGreffe(code, liste.Texte, [.. connus, .. autres], peutModifier);
    }
}

/// <summary>Une liste de reglages de traitement lue (<see cref="ReglagesTraitement.Lire"/>).</summary>
public sealed class ListeTraitement
{
    private readonly Dictionary<string, (string Cle, string Valeur)> valeurs;

    internal ListeTraitement(string texte, Dictionary<string, (string Cle, string Valeur)> valeurs)
    {
        Texte = texte;
        this.valeurs = valeurs;
    }

    /// <summary>Le texte tel qu'il est garde.</summary>
    public string Texte { get; }

    /// <summary>Les cles presentes, ecrites comme dans le texte, dans l'ordre de leur premiere apparition.</summary>
    public IEnumerable<string> Cles => valeurs.Values.Select(v => v.Cle);

    public bool Contient(string cle) => valeurs.ContainsKey(ReglagesTraitement.CleComparee(cle));

    /// <summary>Le texte de la cle, « » si elle est absente (ListeParametre.GetParametre).</summary>
    public string Valeur(string cle) => valeurs.TryGetValue(ReglagesTraitement.CleComparee(cle), out var v) ? v.Valeur : "";

    /// <summary>L'ecriture de la cle dans le texte (sa casse d'origine) ; la cle donnee si elle est absente.</summary>
    public string Ecriture(string cle) => valeurs.TryGetValue(ReglagesTraitement.CleComparee(cle), out var v) ? v.Cle : cle;

    /// <summary>Ce que la fonction de RIG v2 tire de ce reglage pour ce greffe.</summary>
    public bool Actif(ReglageTraitementV2 reglage) => reglage.Actif(Valeur(reglage.Cle));
}
