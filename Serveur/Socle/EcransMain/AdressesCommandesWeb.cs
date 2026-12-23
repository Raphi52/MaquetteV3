using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

// NéoRIG 75b5223b3. Les références aux fichiers sans chemin ci-dessous concernent cette version.
// RigV3Desktop c0cf8be3 : ReglesLuesParLaV3.cs:564-580,1576-1579, REC-012_fiches-partagees.sql:33-56.
public static partial class AdressesCommandesWeb
{
    internal const string AccesRefuse = "Commande inaccessible pour cet agent ou ce greffe.";

    // ServiceDroits.cs:124-144,182-198 et TraitementCommandes.cs:161. Relire le droit sur la connexion du greffe
    // même pour une commande affichée avant la désactivation du compte ou le retrait de son rôle.
    // LE DROIT : la fonction PROC_COMMANDES_WEB n'existe ni dans RIG v2 (PROCESSUS_ET_FONCTIONALITE de RIG_DEV) ni dans NéoRIG, et aucun compte repris ne
    // l'a (0 sur la copie de dev, 22/12/2026) : exigée seule, elle refusait « Valider » à tout agent réel (403). Comme les autres écrans
    // (DroitsDesGestes.cs), le droit est celui du même travail dans RIG v2 : REQUI, la commande de documents, dont cet écran reprend les écritures.
    // PROC_COMMANDES_WEB reste acceptée pour un greffe qui la donnerait à part.
    // fix-ok: cause mesurée -- soc.Droit de la copie de dev : 0 compte pour PROC_COMMANDES_WEB, 94 pour REQUI.
    internal static async Task<bool> AutoriseAsync(SqlConnection cn, Appelant agent, string greffe, CancellationToken ct,
        GesteEnCours? geste = null)
        => await GreffeAutoriseAsync(cn,agent,ct,geste) is { } code && code == greffe;

    private static async Task<string?> GreffeAutoriseAsync(SqlConnection cn, Appelant agent, CancellationToken ct, GesteEnCours? geste)
    {
        const string sql = """
            SELECT TOP (1) c.CodeGreffe FROM soc.Compte c JOIN soc.Droit d ON d.IdCompte=c.Id
            WHERE c.Id=@id AND c.CompteWindows=@compte AND c.Desactive=0
              AND d.Fonction IN ('REQUI','PROC_COMMANDES_WEB')
            """;
        SqlParameter[] p = [new("@id",agent.Id),new("@compte",agent.CompteWindows)];
        await using var r = geste is null ? await LectureV2.LireAsync(cn,sql,ct,p) : await geste.LireAsync(sql,ct,p);
        return await r.ReadAsync(ct) ? Texte(r,"CodeGreffe") : null;
    }

    // RigV3Desktop daf4571d, LectureCommandesWeb.cs:321,336-355,561-584 et BaseNonInscrits.cs:148-163.
    // Contrôler aussi les validées, sous le verrou des commandes en écriture. Un code absent, inconnu,
    // de test ou fusionné dans CE greffe ne désigne pas un autre greffe actif.
    internal static async Task<bool> DestinationsValidesAsync(SqlConnection cn, GesteEnCours? geste,
        string greffe, IEnumerable<string?> codes, CancellationToken ct)
    {
        var aVerifier = codes.Where(c => c is not null && c != greffe).ToHashSet(StringComparer.Ordinal);
        if (aVerifier.Count == 0) return true;
        Task<SqlDataReader> Lire(string sql, params SqlParameter[] p) => geste is null
            ? LectureV2.LireAsync(cn,sql,ct,p) : geste.LireAsync(sql,ct,p);
        await using var r = await Lire("""
            SELECT g.Code FROM ref.Greffe g
            WHERE g.Code <> @greffe AND ISNULL(g.Etat,'') <> '0'
              AND NOT EXISTS (SELECT 1 FROM ref.AncienCodeGreffe a WHERE a.Code=g.Code AND a.NouveauCode=@greffe)
            """,new SqlParameter("@greffe",greffe));
        while (await r.ReadAsync(ct))
            if (aVerifier.Contains(r.GetString(0).Trim())) return false;
        return true;
    }

    private static string? Vide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? Texte(SqlDataReader r, string colonne) => Vide(r[colonne] as string);
    private static string Joindre(params string?[] champs) => string.Join(" ", champs.Where(s => !string.IsNullOrWhiteSpace(s)));
    private static bool France(string? pays) => (Vide(pays)?.ToUpperInvariant() ?? "FRA") == "FRA";
    private static bool CodeComplet(string? cp) => cp is { Length:5 } && cp.All(char.IsAsciiDigit);

    // CoordonneesDestinataireDialogue.cs:153-183, ReferentielPostal.cs:9-22,47-48.
    // Chaque procédure est facultative sur la copie V3. On reste sur la connexion du greffe.
    public static async Task<LocaliteCommande[]> LocalitesAsync(SqlConnection cn, Appelant agent, string greffe,
        RechercheLocalitesCommande recherche, CancellationToken ct)
    {
        var cp = Vide(recherche.CodePostal);
        if (!France(recherche.Pays) || !CodeComplet(cp) || !await AutoriseAsync(cn,agent,greffe,ct)) return [];
        if (await LectureV2.ValeurAsync(cn,"SELECT OBJECT_ID('dbo.RigChargerCodePostal','P')",ct) is not null)
        {
            // ReferentielPostalRepository.cs:41-66, CodeGreffe.cs:16. Colonnes : libellé, localité, INSEE.
            await using var cmd = new SqlCommand("dbo.RigChargerCodePostal",cn) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.Add("@codePostal",SqlDbType.VarChar,5).Value = cp;
            cmd.Parameters.Add("@codeGreffeRessort",SqlDbType.Char,4).Value = DBNull.Value;
            await using var lecteur = await cmd.ExecuteReaderAsync(ct);
            var postales = new List<LocaliteCommande>();
            while (await lecteur.ReadAsync(ct))
            {
                if (Vide(lecteur[0] as string) is not { } libelle || Vide(lecteur[1] as string) is not { } localite ||
                    Vide(lecteur[2] as string) is not { } insee) continue;
                int debut = libelle.LastIndexOf('('), fin = libelle.LastIndexOf(')');
                if (debut >= 0 && fin > debut && libelle[(debut+1)..fin].Trim() == cp)
                    postales.Add(new(cp!,localite,insee));
            }
            return [.. postales.Distinct()];
        }
        // RigV3Desktop daf4571d, EcrivainInscriptionsEndettement.cs:2716-2732.
        var liste = new List<LocaliteCommande>();
        await using var r = await LectureV2.LireAsync(cn, """
            SELECT DISTINCT COALESCE(NULLIF(RTRIM(LocalitePostale),''),Nom) AS Ville,
                CodeInsee AS Insee FROM ref.Commune
            WHERE CodePostal=@cp AND ISNULL(EstPerime,0)=0 ORDER BY Ville,Insee
            """,ct,new SqlParameter("@cp",cp));
        while (await r.ReadAsync(ct))
            if (Texte(r,"Ville") is { } ville && Texte(r,"Insee") is { } code) liste.Add(new(cp!,ville,code));
        return [.. liste];
    }

    // NumeroDeVoie, ReferentielPostal.cs:84-111,144-161. Le numéro saisi n'est jamais celui d'une fiche.
    [GeneratedRegex(@"^\s*\d+(?:[A-Z]\b|\s*(?:BIS|TER|QUATER|QUINQUIES)\b)?", RegexOptions.IgnoreCase, 100)]
    private static partial Regex Numero();
    private static string Comparable(string s) => string.Concat(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToUpperInvariant();

    public static async Task<VoieCommande[]> VoiesAsync(SqlConnection cn, Appelant agent, string greffe,
        RechercheVoiesCommande recherche, CancellationToken ct)
    {
        var saisie = Vide(recherche.Saisie) ?? "";
        var numero = Numero().Match(saisie).Value.Trim();
        var cherche = Comparable(saisie[numero.Length..].Trim());
        if (cherche.Length == 0 || Vide(recherche.CodeInsee) is not { } insee) return [];
        var localites = await LocalitesAsync(cn,agent,greffe,new(recherche.CodePostal,recherche.Pays),ct);
        if (!localites.Any(l => l.CodeInsee == insee)) return [];
        var voies = new List<(string Mot, string Libelle)>();
        if (await LectureV2.ValeurAsync(cn,"SELECT OBJECT_ID('dbo.RigChargerVoieDeLaCommune','P')",ct) is not null)
        {
            // ReferentielPostalRepository.cs:23-38,55-66. Garder l'ordre du mot directeur et ignorer la ligne vide.
            await using var cmd = new SqlCommand("dbo.RigChargerVoieDeLaCommune",cn) { CommandType = CommandType.StoredProcedure };
            cmd.Parameters.AddWithValue("@codeINSEE",insee);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                if (Vide(r[3] as string) is { } libelle) voies.Add((Vide(r[0] as string) ?? "",libelle));
        }
        else
        {
            await using var r = await LectureV2.LireAsync(cn, """
                SELECT DISTINCT a.NomVoie, COALESCE(t.Libelle,a.TypeVoie) AS Genre
                FROM rcs.Adresse a LEFT JOIN ref.TypeVoie t ON t.Code=a.TypeVoie
                WHERE a.CodeInsee=@commune AND a.CodePostal=@cp AND (a.Pays IS NULL OR a.Pays='FRA')
                  AND a.NomVoie IS NOT NULL AND a.TypeVoie IS NOT NULL AND a.EstInconnue=0
                ORDER BY a.NomVoie, Genre
                """,ct,new SqlParameter("@commune",insee),new SqlParameter("@cp",recherche.CodePostal.Trim()));
            while (await r.ReadAsync(ct))
                if (Texte(r,"NomVoie") is { } nom) voies.Add((nom,Joindre(Texte(r,"Genre"),nom)));
        }
        // CoordonneesDestinataireDialogue.cs:188-209, ReferentielPostal.cs:84-98.
        var proposees = voies.Where(v => Comparable(v.Mot).StartsWith(cherche,StringComparison.Ordinal))
            .Concat(voies.Where(v => Comparable(v.Libelle).Contains(cherche,StringComparison.Ordinal)))
            .Select(v => v.Libelle).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToArray();
        if (proposees is [var seule] && Comparable(seule) == cherche) return [];
        return [.. proposees.Select(libelle => new VoieCommande(libelle,Joindre(numero,libelle)))];
    }

    // CoordonneesDestinataireRepository.cs:19-53,92-101. L'adresse EDI sert à la saisie.
    // LivraisonEffective.cs:18-57. Seule la correction change ce qu'on imprime.
    private sealed record Source(string Etat, int? Correction, string? Nom, AdresseLivraison Adresse,
        DestinataireCommande Effectif, FluxCommandeWeb Flux, bool FluxAbsent);

    private static async Task<Source?> SourceAsync(SqlConnection cn, int id, string greffe, GesteEnCours? geste, CancellationToken ct)
    {
        var sql = $"""
            SELECT c.CMDWB_ETAT, c.CMDWB_NOM_REQUERANT, c.CMDWB_ID_ADRBS_CORRIGEE, c.CMDWB_FLUX,
                   a.Id, a.NumeroVoie, a.ComplementNumero, a.TypeVoie, a.NomVoie, a.PreAdresse, a.SuiteAdresse,
                   a.BoitePostale, a.CodePostal, a.Localite, a.Pays, t.Libelle AS Genre,
                   p.CodeDeuxLettres AS Iso2
            FROM v2.COMMANDE_WEB c {(geste is null ? "" : "WITH (UPDLOCK)")}
            LEFT JOIN rcs.Adresse a ON a.Id=COALESCE(c.CMDWB_ID_ADRBS_CORRIGEE,c.CMDWB_ID_ADRBS)
            LEFT JOIN ref.TypeVoie t ON t.Code=a.TypeVoie
            LEFT JOIN ref.Pays p ON p.Code=a.Pays
            WHERE c.CMDWB_ID_CMDWB=@id AND c.CMDWB_CODE_GREFFE=@greffe
            """;
        SqlParameter[] p = [new("@id",id),new("@greffe",greffe)];
        Source? source;
        await using (var r = geste is null ? await LectureV2.LireAsync(cn,sql,ct,p) : await geste.LireAsync(sql,ct,p))
            source = await r.ReadAsync(ct) ? LireSource(r) : null;
        if (source is null || !await DestinationsValidesAsync(cn,geste,greffe,[source.Flux.CodeGreffe],ct)) return null;
        return source;
    }

    internal static DestinataireCommande LivraisonCorrigee(SqlDataReader r, FluxCommandeWeb flux, string? pays)
    {
        string? T(string champ) => Texte(r, champ);
        var voie = Joindre(T("NumeroVoie"), T("ComplementNumero"), T("TypeVoie"), T("NomVoie"));
        return new AdresseLivraison(T("PreAdresse"), voie, T("SuiteAdresse"), T("BoitePostale"),
            T("CodePostal"), T("Localite"), T("Pays")).SousLeNom(flux.NomRequerant, pays, flux.EmailLivraison);
    }

    private static Source? LireSource(SqlDataReader r)
    {
        var correction = r["CMDWB_ID_ADRBS_CORRIGEE"] as int?;
        if (correction.HasValue && r["Id"] is DBNull) return null;
        var brut = r["CMDWB_FLUX"] as byte[];
        var flux = FluxCommandeWeb.Lire(brut);
        var pays = PaysDuFlux(brut,flux);
        var nom = Texte(r,"CMDWB_NOM_REQUERANT") ?? flux.NomRequerant;
        string? T(string champ) => Texte(r,champ);
        string? Voie(string? type) => Vide(Joindre(T("NumeroVoie"),T("ComplementNumero"),type,T("NomVoie")));
        var adresse = r["Id"] is DBNull ? DepuisFlux(flux,pays) :
            new AdresseLivraison(T("PreAdresse"),Voie(T("Genre")?.ToLowerInvariant() ?? T("TypeVoie")),T("SuiteAdresse"),
                T("BoitePostale"),T("CodePostal"),T("Localite"),T("Pays") ?? "FRA");
        var effectif = correction.HasValue
            ? LivraisonCorrigee(r, flux, T("Iso2") ?? (France(adresse.Pays) ? "FR" : adresse.Pays))
            : new DestinataireCommande(flux.NomRequerant, [.. flux.LignesLivraison], flux.CodePostalLivraison, flux.LocaliteLivraison, pays, flux.EmailLivraison);
        flux = flux with { LignesLivraison = effectif.Lignes, CodePostalLivraison = effectif.CodePostal, LocaliteLivraison = effectif.Localite };
        return new(T("CMDWB_ETAT")!,correction,nom,adresse,effectif,flux with { Livraison = effectif.Livraison },brut is not { Length: > 0 });
    }

    // FluxCommandeWeb.cs:31-50 (NéoRIG) : le code pays concerne la livraison et non la réquisition.
    private static string? PaysDuFlux(byte[]? brut, FluxCommandeWeb flux)
    {
        if (brut is not { Length: > 0 } || flux.Illisible) return null;
        using var lecteur = XmlReader.Create(new MemoryStream(brut),new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit });
        var livraison = XDocument.Load(lecteur).Descendants().FirstOrDefault(e => e.Name.LocalName=="coordonneesLivraison");
        return Vide(livraison?.Descendants().FirstOrDefault(e => e.Name.LocalName=="codePays")?.Value)?.ToUpperInvariant();
    }

    // CoordonneesDestinataire.cs:35-57. La première ligne après le nom commençant par un chiffre, sinon la dernière.
    private static AdresseLivraison DepuisFlux(FluxCommandeWeb flux, string? pays)
    {
        var suite = flux.LignesLivraison.Skip(flux.NomRequerant is null ? 0 : 1).ToArray();
        var i = Array.FindIndex(suite, s => char.IsAsciiDigit(s[0]));
        if (i < 0) i = suite.Length - 1;
        return new(Vide(string.Join(" ",suite.Take(i))),i < 0 ? null : suite[i],Vide(string.Join(" ",suite.Skip(i+1))),null,
            flux.CodePostalLivraison,flux.LocaliteLivraison,pays);
    }

    private static bool Modifiable(string etat) => etat is "A" or "T" or "S"; // CoordonneesDestinataireService.cs:20-22

    public static async Task<AdresseCommandeLue?> LireAsync(SqlConnection cn, Appelant agent, string greffe, int id, CancellationToken ct)
    {
        if (!await AutoriseAsync(cn,agent,greffe,ct) || await SourceAsync(cn,id,greffe,null,ct) is not { } s) return null;
        var pays = new List<PaysLivraison>();
        await using var r = await LectureV2.LireAsync(cn, """
            SELECT Code, Libelle, EstCee, CodeDeuxLettres FROM ref.Pays
            WHERE EstActif=1 AND Libelle IS NOT NULL ORDER BY Libelle
            """,ct);
        while (await r.ReadAsync(ct))
            pays.Add(new(r.GetString(0).Trim(),r.GetString(1).Trim(),r[2] is true,Texte(r,"CodeDeuxLettres")));
        var adresse = s.Adresse;
        if (adresse.Pays is null or { Length:2 })
            adresse = adresse with { Pays = adresse.Pays is null ? "FRA" : pays.Find(x => x.Iso2 == adresse.Pays)?.Code ?? adresse.Pays };
        return new(id,s.Nom,adresse,s.Correction,Modifiable(s.Etat),s.Effectif,[.. pays]);
    }

    // Un seul point d'entrée de l'édition pour les plis individuels et groupés. Les anciens bancs
    // sans colonne de correction continuent de livrer le flux original.
    internal static async Task<(FluxCommandeWeb? Flux, string? Refus)> LivraisonEffectiveAsync(GesteEnCours geste,
        string greffe, int id, FluxCommandeWeb? recu, CancellationToken ct)
    {
        if (!(await EditionsV2.ColonnesAsync(geste,"v2.COMMANDE_WEB",ct)).Contains("CMDWB_ID_ADRBS_CORRIGEE"))
            return (recu,null);
        // Le greffe vient de la validation ou du pli déjà autorisé, y compris pour le compte interne de l'automate.
        if (await SourceAsync(geste.Base,id,greffe,geste,ct) is not { } s) return (null,AccesRefuse);
        if (s.FluxAbsent || s.Flux.Illisible) return (null,"livraison absente ou illisible");
        // EditionsCommandeWebV2.cs:144-151. La correction reste autorisée pour un pays étranger.
        if (s.Effectif.CodePays is { Length: > 0 } pays && pays != "FR")
            return (null,"l'édition ne prend pas en charge une adresse à l'étranger");
        return (s.Flux,null);
    }

    // ControleCoordonneesDestinataire.cs:36-60,95-115. Le référentiel propose, il n'impose ni ville ni voie.
    private static string? Refus(AdresseLivraison a)
    {
        if (a.Voie is null && a.BoitePostale is null) return "Indiquez la voie ou la boîte postale du destinataire.";
        if (a.Localite is null) return "La localité du destinataire est obligatoire.";
        if (France(a.Pays) && !CodeComplet(a.CodePostal)) return "Une adresse en France demande un code postal de 5 chiffres.";
        if (a.Complement?.Length > 255 || a.Voie?.Length > 70 || a.LieuDit?.Length > 255 || a.BoitePostale?.Length > 7 ||
            a.CodePostal?.Length > 10 || a.Localite.Length > 70 || a.Pays?.Length > 3)
            return "Un champ dépasse la longueur que la base accepte.";
        return null;
    }

    public static async Task<IssueGeste> CorrigerAsync(GesteEnCours geste, string greffe, CorrectionCommande demande, CancellationToken ct)
    {
        int id = demande.IdCommande;
        if (geste.Demande.Ids is not [var cle] || cle != id.ToString(CultureInfo.InvariantCulture) ||
            !await AutoriseAsync(geste.Base,geste.Agent,greffe,ct,geste) ||
            await SourceAsync(geste.Base,id,greffe,geste,ct) is not { } s)
            return IssueGeste.Refuser(AccesRefuse);
        if (!Modifiable(s.Etat)) return IssueGeste.Refuser("Cette commande est déjà traitée : son adresse ne se modifie plus.");
        if (s.Correction != demande.IdCorrection) return IssueGeste.Refuser("Les coordonnées ont changé. Relisez la commande.");
        if (await AutreValideeDansLePliAsync(geste,greffe,id,ct))
            return IssueGeste.Refuser("Une autre commande de cette enveloppe est déjà validée à l'adresse actuelle : " +
                "la corriger ici enverrait l'enveloppe avec deux adresses.");
        int? nouvelle = null;
        if (demande.Adresse is { } saisie)
        {
            var a = new AdresseLivraison(Vide(saisie.Complement),Vide(saisie.Voie),Vide(saisie.LieuDit),Vide(saisie.BoitePostale),
                Vide(saisie.CodePostal),Vide(saisie.Localite),Vide(saisie.Pays)?.ToUpperInvariant() ?? "FRA");
            if (Refus(a) is { } refus) return IssueGeste.Refuser(refus);
            if (!France(a.Pays))
            {
                await using var pays = await geste.LireAsync("""
                    SELECT 1 FROM ref.Pays WHERE Code=@p AND EstActif=1 AND Libelle IS NOT NULL
                    """,ct,new SqlParameter("@p",a.Pays));
                if (!await pays.ReadAsync(ct)) return IssueGeste.Refuser("Ce pays n'est pas dans le référentiel des pays.");
            }
            nouvelle = await ReprendreOuCreerAsync(geste,a,ct);
        }
        if (nouvelle == s.Correction) return IssueGeste.Refuser("L'adresse est déjà celle demandée.");
        // CoordonneesDestinataireRepository.cs:55-89. On ne touche ni au flux ni à l'adresse reçue ou partagée.
        if (await geste.EcrireAsync("""
            UPDATE v2.COMMANDE_WEB SET CMDWB_ID_ADRBS_CORRIGEE=@adresse
            WHERE CMDWB_ID_CMDWB=@id AND CMDWB_CODE_GREFFE=@greffe AND CMDWB_ETAT=@etat
            """,ct,new SqlParameter("@adresse",(object?)nouvelle ?? DBNull.Value),new SqlParameter("@id",id),
                new SqlParameter("@greffe",greffe),new SqlParameter("@etat",s.Etat)) != 1)
            return IssueGeste.Refuser(AccesRefuse);
        return IssueGeste.Ecrit(nouvelle.HasValue ? "Adresse corrigée." : "Adresse reçue rétablie.",[cle],
            new TraceGeste("demande","la commande web",cle,"a modifie",new { Adresse = s.Correction },new { Adresse = nouvelle }));
    }

    // Décision d'Arthur Lepley (2026-12-20, conv-2956). NéoRIG 75b5223b3 corrige l'adresse commande par commande
    // sans regarder l'enveloppe (CoordonneesDestinataireService.cs:20-22) : un membre déjà validé du pli garderait
    // l'ancienne adresse. La correction est donc refusée tant qu'un autre membre est validé (V).
    // Même clé de pli que EcritureCommandesWeb.GroupeAsync, comparée aussi en C# (accents, casse, espaces).
    private static async Task<bool> AutreValideeDansLePliAsync(GesteEnCours geste, string greffe, int id, CancellationToken ct)
    {
        string origine, reference;
        await using (var r = await geste.LireAsync("""
            SELECT CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB=@id AND CMDWB_CODE_GREFFE=@g
            """,ct,new SqlParameter("@id",id),new SqlParameter("@g",greffe)))
        {
            if (!await r.ReadAsync(ct)) return false;
            origine = r.GetString(0).Trim();
            reference = r[1] as string ?? "";
        }
        if (string.IsNullOrWhiteSpace(reference)) return false;
        await using var m = await geste.LireAsync("""
            SELECT CMDWB_ORIGINE, CMDWB_REFERENCE_COMMANDE, CMDWB_ETAT FROM v2.COMMANDE_WEB WITH (UPDLOCK)
            WHERE CMDWB_ID_CMDWB<>@id AND CMDWB_CODE_GREFFE=@g AND CMDWB_ORIGINE=@origine AND CMDWB_REFERENCE_COMMANDE=@ref
            """,ct,new SqlParameter("@id",id),new SqlParameter("@g",greffe),new SqlParameter("@origine",origine),
            new SqlParameter("@ref",reference));
        while (await m.ReadAsync(ct))
            if (m.GetString(0).Trim() == origine && (m[1] as string ?? "") == reference && m.GetString(2).Trim() == "V") return true;
        return false;
    }

    // RigV3Desktop c0cf8be3, GuichetCommandesWeb.cs:902-919 : voie libre dans NomVoie.
    // Contrairement au guichet le pays, la BP, le complément et le lieu-dit font partie de la clé.
    private static async Task<int> ReprendreOuCreerAsync(GesteEnCours geste, AdresseLivraison a, CancellationToken ct)
    {
        var valeurs = new Dictionary<string,object?>
        {
            ["PreAdresse"]=a.Complement, ["NomVoie"]=a.Voie, ["SuiteAdresse"]=a.LieuDit, ["BoitePostale"]=a.BoitePostale,
            ["CodePostal"]=a.CodePostal, ["Localite"]=a.Localite, ["Pays"]=a.Pays,
        };
        var memes = string.Join(" AND ",valeurs.Keys.Select(c => $"ISNULL({c},'') COLLATE Latin1_General_100_BIN2=ISNULL(@{c},'')"));
        await using (var r = await geste.LireAsync($"""
            SELECT TOP (1) Id FROM rcs.Adresse WHERE NumeroVoie IS NULL AND ComplementNumero IS NULL AND TypeVoie IS NULL
                AND EstInconnue=0 AND Cedex IS NULL AND TypeSpecial IS NULL AND ValeurSpecial IS NULL
                AND DivisionTerritoriale IS NULL AND {memes} ORDER BY Id
            """,ct,[.. valeurs.Select(x => new SqlParameter("@"+x.Key,x.Value ?? DBNull.Value))]))
            if (await r.ReadAsync(ct)) return r.GetInt32(0);
        return await geste.InsererAsync("rcs.Adresse","Id",valeurs,ct);
    }
}
