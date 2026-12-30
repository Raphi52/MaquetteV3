using System.Globalization;
using static RigV3.Serveur.Socle.EcransGeneres.DirigeantsV2;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using static RigV3.Serveur.Socle.EcransGeneres.CreationV2;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LA MODIFICATION D'UN COMMERCANT (MA1) OU D'UN AGENT COMMERCIAL (MAC), lot 4 du plan-30d57fd7, 26/12/2026 : le meme moteur que MB1 et MD1
/// (EcrivainModificationRcs.JouerAsync) ; ici, ce qui n'est vrai que d'une personne physique : son domicile, son nom d'usage, son conjoint collaborateur, sa cessation
/// temporaire, ses articles, son annonce et ses editions.
///
/// SOURCE : ULT_CMPMNTOBS.cls (:2320-2372 le conjoint, les adresses du domicile et de l'etablissement), ULT_GERBODIMR.cls (:612-618 et :1780-2290 les descriptifs), ULT_NDMTXT.cs
/// (le nom de domaine) de la version livree le 15/12/2026 ; et les lignes ecrites par RIG v2 dans RIG_DEV, 953 MA1 et 82 MAC validees depuis 2025.
/// EVENEMENTS (demandes depuis 2025) : AACT 383, TSPP 289, DOMI 267, NOCOP 92, SACT 74, CTEM 62, ENSE 35, NODET 31, MDDA 26, MORCA 22, COLL 21, OETSC 20, RUE 10, RACT 9, MORAP 8, NUSA 8,
/// MDAP 7, TETS 5, NOPA, RUEPP et SNCOP 4, AACTS 3. L'etablissement (EPP, APA) se remplace comme celui d'une societe (EcrivainModificationRcs.Societe.cs).
/// UNE CESSATION TEMPORAIRE ne ferme pas l'etablissement (8 dossiers sur 8) : elle met le dossier en sommeil, a sa date.
/// LA FACTURE : un micro-entrepreneur ne paie que ses reclamations et un etablissement ouvert ; les autres, l'inscription modificative 43 et la taxe de l'annonce.
/// </summary>
internal sealed partial class EcrivainModificationRcs
{
    internal const string EtapeCommercant = "Commerçant", ChampParDecision = "Par décision municipale (RUEPP)", ChampNouvelUsage = "Nouveau nom d'usage", ChampNouveauPatronyme = "Nouveau nom de naissance",
                          ChampConjoint = "Conjoint collaborateur", ChampConjointCivilite = "Conjoint — civilité", ChampConjointNom = "Conjoint — nom", ChampConjointPrenoms = "Conjoint — prénoms",
                          ChampCtem = "Cessation temporaire d'activité (CTEM)", ColonneMention = ColonneTexteMention;

    /// <summary>Ce qui arrive au conjoint collaborateur, dans l'ordre et les mots de RIG v2.</summary>
    internal static readonly string[] ChangementsConjoint = ["Ajout", "Suppression", "Modification"];

    private static string[] ChampsCommercant => [.. ChampsAdresse, ChampParDecision, ChampNouvelUsage, ChampNouveauPatronyme, ChampConjoint, ChampConjointCivilite, ChampConjointNom, ChampConjointPrenoms, ChampCtem];

    /// <summary>Les codes que l'ecran « Modification d'un commerçant » propose dans « Autres évènements » : ceux qui se deduisent de leur code, et ceux dont l'agent precise la date ou le texte.</summary>
    internal static string[] CodesAutresCommercant => ["MORCA", "MORAP", "MORCE", "RACT", "RUEDI", "DOMI", "RUEPP", "NUSA", "NOPA", "COLL", "CTEM", "MDAP", .. CodesEtablissementCommercant];
    internal static string[] CodesEtablissementCommercant => ["AACT", "SACT", "AACTS", "TSPP", "NOCOP", "SNCOP", "ENSE", "NODET", "MDDA", "OETSC", "TETS", "FETS", "RUE"];

    /// <summary>La mention d'un evenement porte son code, sauf le domicile d'un commercant (CODE_MENTION « DOMIP »).</summary>
    private static string CodeMention(string code) => code == "DOMI" ? "DOMIP" : code;

    /// <summary>L'ecran PROC_MA1 : le meme geste, pour les demandes d'une personne physique.</summary>
    internal sealed class Commercant : IEcrivainEcran
    {
        public string Procedure => LecteurModificationCommercant.CodeEcran;
        public string Ecran => "Modification d'un commerçant";
        public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Creer];
        public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => EcrivainModificationRcs.JouerAsync(geste, LecteurModificationCommercant.Codes, ct);
    }

    /// <summary>Ce que l'etape « Commerçant » change a la personne.</summary>
    private sealed class ChangementCommercant
    {
        public AdresseSaisie? Domicile;
        public bool ParDecision, Cessation;
        public string NomUsage = "", Patronyme = "", Conjoint = "", ConjointEcrit = "";
        public string CodeDomicile => ParDecision ? "RUEPP" : "DOMI";
    }

    private static async Task<ChangementCommercant> LireCommercantAsync(GesteEnCours geste, DossierModifie dossier, Societe societe, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var c = new ChangementCommercant();
        string S(string champ) => Saisi(geste, EtapeCommercant, champ);
        void Rouge(string champ, string message) => erreurs.Add(IssueGeste.Champ(EtapeCommercant, champ, message));
        if (!dossier.Physique)
        {
            if (ChampsCommercant.FirstOrDefault(x => S(x).Length > 0) is { } rempli) Rouge(rempli, $"Le dossier {FormeLigne.NumeroGestion(dossier.Gestion)} est celui d'une société : l'étape « {EtapeCommercant} » ne la concerne pas.");
            return c;
        }
        async Task AjouterAsync(string code, string champ, int? rang = null)
        {
            if (await CompatibleAsync(geste, code, dossier.Types, ct) is { } refus) Rouge(champ, char.ToUpperInvariant(refus[0]) + refus[1..]);
            if (rang is { } r) societe.Evenements.Insert(r, (code, EtapeCommercant, champ)); else societe.Evenements.Add((code, EtapeCommercant, champ));
        }
        c.ParDecision = Coche(S(ChampParDecision));
        if (ChampsAdresse.Any(x => S(x).Length > 0))
        {
            var (pays, refusPays) = await DirigeantsV2.PaysAsync(geste, S(ColonnePaysAdresse), ct);
            if (refusPays is not null) Rouge(ColonnePaysAdresse, char.ToUpperInvariant(refusPays[0]) + refusPays[1..]);
            foreach (var x in new[] { ChampVoie, ChampCodePostal, ChampCommune }.Where(x => S(x).Length == 0 && !(x == ChampCodePostal && pays != "FRA") && !(x == ChampVoie && S(ChampComplement).Length > 0))) Rouge(x, Obligatoire($"{EtapeCommercant} › {x}"));
            if (pays == "FRA" && S(ChampCodePostal).Length > 0 && !(S(ChampCodePostal).Length == 5 && S(ChampCodePostal).All(char.IsAsciiDigit))) Rouge(ChampCodePostal, $"« {S(ChampCodePostal)} » n'est pas un code postal : cinq chiffres.");
            if (await PersonnesRcs.TypeVoieInconnuAsync(geste, S(ChampTypeVoie), ct) is { } typeInconnu) Rouge(ChampTypeVoie, typeInconnu);
            c.Domicile = new AdresseSaisie(S(ChampNumeroVoie), S(ChampTypeVoie), S(ChampVoie), S(ChampComplement), S(ChampCodePostal), S(ChampCommune), pays ?? "FRA", S(ColonneAvantVoie));
            if (await MemeAdresseAsync(geste, await DomicileAsync(geste, dossier.Id, ct), c.Domicile, ct)) Rouge(ChampVoie, "Il habite déjà à cette adresse : un nouveau domicile la change.");
            await AjouterAsync(c.CodeDomicile, ChampVoie, 0);
        }
        else if (c.ParDecision) Rouge(ChampParDecision, "Saisissez l'adresse que la commune a renommée, ou décochez cette case.");
        if (S(ChampNouvelUsage) is { Length: > 0 } usage) { c.NomUsage = usage; societe.NomUsageRetire = usage == Retiree; await AjouterAsync("NUSA", ChampNouvelUsage); }
        if (S(ChampNouveauPatronyme) is { Length: > 0 } patronyme) { c.Patronyme = patronyme; await AjouterAsync("NOPA", ChampNouveauPatronyme); }
        c.Conjoint = S(ChampConjoint);
        if (c.Conjoint.Length > 0)
        {
            if (!ChangementsConjoint.Contains(c.Conjoint)) Rouge(ChampConjoint, $"« {c.Conjoint} » : {string.Join(", ", ChangementsConjoint)}.");
            foreach (var x in new[] { ChampConjointCivilite, ChampConjointNom, ChampConjointPrenoms }.Where(x => S(x).Length == 0)) Rouge(x, Obligatoire($"{EtapeCommercant} › {x}"));
            if (await PersonnesRcs.CiviliteInconnueAsync(geste, S(ChampConjointCivilite).ToUpperInvariant(), ct) is { } civilite) Rouge(ChampConjointCivilite, civilite);
            c.ConjointEcrit = $"{await DeveloppeAsync(geste, "ref.Civilite", S(ChampConjointCivilite).ToUpperInvariant(), ct)} {S(ChampConjointNom).ToUpperInvariant()} {S(ChampConjointPrenoms)}".Trim();
            await AjouterAsync("COLL", ChampConjoint);
        }
        else if (new[] { ChampConjointCivilite, ChampConjointNom, ChampConjointPrenoms }.FirstOrDefault(x => S(x).Length > 0) is { } seul) Rouge(seul, $"Dites ce qui change (« {ChampConjoint} »), ou videz ce champ.");
        c.Cessation = Coche(S(ChampCtem));
        if (c.Cessation)
        {
            if (await CessationAsync(geste, dossier.Id, ct) is { } deja) Rouge(ChampCtem, $"Son activité a déjà cessé le {deja:dd/MM/yyyy} : une cessation ne s'inscrit qu'une fois.");
            await AjouterAsync("CTEM", ChampCtem);
        }
        return c;
    }

    private static async Task<int?> DomicileAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdAdresseDomicile FROM rcs.DossierPhysique WHERE IdDossier = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }

    /// <summary>Les patrimoines qu'un commercant affecte a son activite (AFFECTATION_PATRIMOINE) : la mention de la declaration modifiee (MDAP) les nomme.</summary>
    private static async Task<List<string>> PatrimoinesAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        List<string> noms = [];
        await using var r = await geste.LireAsync("SELECT Denomination FROM rcs.PatrimoineAffecte WHERE IdDossier = @d AND ISNULL(EstSupprime, 0) = 0 AND Denomination IS NOT NULL ORDER BY Ordre, Id", ct, new SqlParameter("@d", dossier));
        while (await r.ReadAsync(ct)) noms.Add(r.GetString(0).Trim());
        return noms;
    }

    /// <summary>Le domicile, le nom, le conjoint : l'inscrit personne physique et le texte de leurs mentions.</summary>
    private static async Task EcrireCommercantAsync(GesteEnCours geste, DossierModifie dossier, ChangementCommercant c, Societe s, Func<string, DateTime> effetDe, DateTime jour, CancellationToken ct)
    {
        if (c.Domicile is { } d)
        {
            var ancien = await DomicileAsync(geste, dossier.Id, ct);
            var nouveau = await AdresseAsync(geste, d.Numero, d.TypeVoie, d.Voie, d.Complement, d.CodePostal, d.Commune, ct, d.Pays, d.Avant);
            await geste.EcrireAsync("UPDATE rcs.DossierPhysique SET IdAdresseDomicile = @a WHERE IdDossier = @d", ct, new SqlParameter("@a", nouveau), new SqlParameter("@d", dossier.Id));
            var mention = CodeMention(c.CodeDomicile);
            s.Jeton(mention, "[ADR_ETAB_PP_ANC]", ancien is { } a ? await EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, a, ct) : "");
            s.Jeton(mention, "[ADR_ETAB_PP]", await EcrivainImmatriculation.AdresseSurUneLigneAsync(geste, nouveau, ct));
        }
        if (c.NomUsage.Length + c.Patronyme.Length > 0)
        {
            var (patronyme, usage) = ("", "");
            await using (var r = await geste.LireAsync("SELECT TOP (1) Patronyme, NomUsage FROM rcs.InscritPhysique WHERE IdDossier = @d ORDER BY IdInscrit", ct, new SqlParameter("@d", dossier.Id)))
                if (await r.ReadAsync(ct)) (patronyme, usage) = (FormeLigne.Texte(r, "Patronyme").Trim(), FormeLigne.Texte(r, "NomUsage").Trim());
            var change = new Dictionary<string, object?>();
            if (c.NomUsage.Length > 0) change["NomUsage"] = c.NomUsage == Retiree ? null : c.NomUsage;
            if (c.Patronyme.Length > 0) change["Patronyme"] = c.Patronyme;
            await PersonnesRcs.ChangerInscritAsync(geste, dossier.Id, change, change, ct);
            s.Jeton("NUSA", "[NOM_USAGE_ANC]", usage); s.Jeton("NUSA", "[NOM_USAGE]", c.NomUsage == Retiree ? "" : c.NomUsage);
            s.Jeton("NOPA", "[PATRONYME_ANC]", patronyme); s.Jeton("NOPA", "[PATRONYME]", c.Patronyme);
        }
        if (dossier.Physique) s.Jeton("MDAP", "[DAP_DENO]", string.Join(", ", await PatrimoinesAsync(geste, dossier.Id, ct)));
        if (c.Conjoint.Length > 0)
        {
            await geste.EcrireAsync("UPDATE rcs.DossierPhysique SET EstConjointCollaborateur = @c WHERE IdDossier = @d", ct, new SqlParameter("@c", c.Conjoint != "Suppression"), new SqlParameter("@d", dossier.Id));
            s.Jeton("COLL", "[CO_COLL]", $"{c.Conjoint} du conjoint collaborateur :\r\n{c.ConjointEcrit}");
        }
        if (c.Cessation)
        {
            s.Jeton("CTEM", "[DATE_CESSATION]", $"{effetDe("CTEM"):dd/MM/yyyy}");
            await geste.EcrireAsync("UPDATE rcs.Dossier SET EtatDossier = '2', DateCessation = @e, DateFormaliteCessation = @j WHERE Id = @d", ct,
                new SqlParameter("@e", effetDe("CTEM")), new SqlParameter("@j", jour), new SqlParameter("@d", dossier.Id));
        }
    }

    /// <summary>Le nom de domaine que porte un etablissement (null : aucun) ; ceux qu'une formalite a retires n'en sont plus.</summary>
    private static async Task<string> NomDomaineAsync(GesteEnCours geste, int etablissement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) RTRIM(Nom) FROM rcs.NomDomaine WHERE IdEtablissement = @e AND ISNULL(Etat, '') <> 'Supprime' ORDER BY Id DESC", ct, new SqlParameter("@e", etablissement));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetString(0) : "";
    }

    /// <summary>La mention du nom de domaine (ULT_NDMTXT.cs) : ajoute, supprime (deux blancs, comme RIG v2) ou modifie.</summary>
    private static string TexteNomDomaine(string ancien, string nouveau, string adresse, DateTime effet) =>
        ancien.Length == 0 ? $"Ajout du nom de domaine : {nouveau} concernant l'établissement sis : {adresse} à compter du {effet:dd/MM/yyyy}"
        : nouveau.Length == 0 ? $"Suppression du nom de domaine  : {ancien} concernant l'établissement sis : {adresse} à compter du {effet:dd/MM/yyyy}"
        : TexteNomDomaine(ancien, "", adresse, effet) + "\r\n" + TexteNomDomaine("", nouveau, adresse, effet);

    /// <summary>Le nom de domaine change : « Nouveau » ou « Remplace » sur l'etablissement recopie (<paramref name="copie"/>), « Supprime » sur l'ancien quand il est retire.</summary>
    private static async Task ChangerNomDomaineAsync(GesteEnCours geste, int dossier, int? ancien, int copie, string saisi, CancellationToken ct)
    {
        if (saisi.Length == 0) return;
        var avant = await NomDomaineAsync(geste, copie, ct);
        if (saisi == Retiree)
        {
            await geste.EcrireAsync(ancien is null ? "UPDATE rcs.NomDomaine SET Etat = 'Supprime' WHERE IdEtablissement = @c" : "DELETE FROM rcs.NomDomaine WHERE IdEtablissement = @c", ct, new SqlParameter("@c", copie));
            if (ancien is { } a) await geste.EcrireAsync("UPDATE rcs.NomDomaine SET Etat = 'Supprime' WHERE IdEtablissement = @a", ct, new SqlParameter("@a", a));
        }
        else if (avant.Length > 0)
            await geste.EcrireAsync("UPDATE rcs.NomDomaine SET Nom = @n, Etat = 'Remplace' WHERE IdEtablissement = @c AND ISNULL(Etat, '') <> 'Supprime'", ct, new SqlParameter("@n", saisi), new SqlParameter("@c", copie));
        else
            await geste.InsererAsync("rcs.NomDomaine", "Id", new Dictionary<string, object?> { ["IdDossier"] = dossier, ["IdEtablissement"] = copie, ["Nom"] = saisi, ["Etat"] = "Nouveau" }, ct);
    }

    /// <summary>L'etablissement d'un commercant dont la mention d'office est rapportee : il rouvre sur place, « O » (4 MORCA sur 4).
    /// Une radiation d'office rapportée ne le rattache pas à sa demande (15 MORAP sur 15 depuis 2024) : <paramref name="idAction"/> est null, son action d'ouverture reste.</summary>
    private static Task RouvrirCommercantAsync(GesteEnCours geste, int dossier, int? idAction, CancellationToken ct) => geste.EcrireAsync("""
        UPDATE rcs.Etablissement SET EstSupprime = 0, DateFin = NULL, Etat = 'O', Ordre = 1, IdActionOuverture = CASE WHEN TypeAdresse = 'APA' OR @a IS NULL THEN IdActionOuverture ELSE @a END
        WHERE Id = (SELECT TOP (1) Id FROM rcs.Etablissement WHERE IdDossier = @d AND TypeAdresse IN ('EPP', 'APA') ORDER BY EstSupprime, Id DESC)
        """, ct, new SqlParameter("@a", System.Data.SqlDbType.Int) { Value = (object?)idAction ?? DBNull.Value }, new SqlParameter("@d", dossier));

    /// <summary>Micro-entrepreneur (DSSRC_AUTO_ENTREPRENEUR) : ses formalites sont gratuites.</summary>
    private static async Task<bool> MicroAsync(GesteEnCours geste, int dossier, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT ISNULL(EstAutoEntrepreneur, 0) FROM rcs.Dossier WHERE Id = @d", ct, new SqlParameter("@d", dossier));
        return await r.ReadAsync(ct) && r.GetBoolean(0);
    }

    /// <summary>Les articles d'une personne physique : aucun, et donc pas de facture, pour une rue renommee, ni pour un micro-entrepreneur qui n'ouvre pas d'etablissement (ses reclamations restent dues).</summary>
    private static List<FacturationV2.ArticleDemande> ArticlesCommercant(string demande, string[] codes, bool micro, bool reclamee, string? taxe, bool depot, bool inpi, string nomme)
    {
        var rapportee = codes.Any(c => c is "MORCA" or "MORAP" or "MORCE");
        List<FacturationV2.ArticleDemande> articles = [];
        if (demande == LecteurModificationCommercant.CodeAgent)
        {
            if (codes.All(c => c is "RUE" or "RUEDI") && !reclamee) return articles;
            articles.Add(new("21-RCMAC", 1, nomme));
            if (rapportee) articles.AddRange([new("21-44", 2), new("806", 1), new("21-1", 1), new("822", 1) { TauxGarde = true }]);
            else if (!codes.All(c => c is "RUE" or "RUEDI" or "RUEPP")) articles.AddRange([new("21-62", 1), new("21-63", 4), new("802", 1)]);
            return articles;
        }
        // Un entrepreneur individuel à responsabilité limitée (MI1, 3 demandes depuis 2025) : son titre et 79, ce qu'il dépose compris.
        if (demande == LecteurModificationCommercant.CodeEirl) return [new("21-MI1", 1, nomme), new("21-79", 1)];
        // Un commerçant secondaire ne paie pas, qu'il le modifie ou le devienne (5 sur 5 depuis 2025).
        if (demande is LecteurModificationCommercant.CodeSecondaire or "MA1A2") return articles;
        var ouvre = codes.Contains("OETSC");
        // La declaration d'affectation modifiee : son article 65, meme pour un micro-entrepreneur (ULT_ART_EIRL_M.cs : l'article 231 d'alors) ; seule, ni 43 ni annonce (2 MDAP sur 2, et 8 avec d'autres evenements).
        var patrimoine = codes.Contains("MDAP");
        if (!reclamee && !rapportee && !depot && !patrimoine && (micro && !ouvre || codes.All(c => c is "RUE" or "RUEPP"))) return articles;
        articles.Add(new("21-RCMPP", 1, nomme));
        // La radiation d'office rapportée d'un micro-entrepreneur : le titre seul (4 MORAP sur 6 depuis 2025 ; les deux autres portent des lettres que l'agent a ajoutées).
        if (codes.Contains("MORAP") && micro) return articles;
        if (rapportee && micro)
        {
            // Un micro-entrepreneur : 1, 801, 1 et 806 (5 MORCA sur 6) ; après une réclamation, ses propres frais portent déjà le premier 1 (6923430, 6934327).
            if (!reclamee) articles.Add(new("21-1", 1));
            articles.AddRange([new("801", 1), new("21-1", 1), new("806", 1)]);
        }
        else if (rapportee) articles.AddRange([new("21-44", (short)(codes.Contains("MORCE") ? 1 : 2)), new("822", 1) { TauxGarde = true }, new("806", 1), new("21-1", 1)]);
        else if (micro || codes.All(c => c == "MDAP")) { if (patrimoine) articles.Add(new("21-65", 1)); return articles; } // Le titre seul, avec un établissement ouvert (5 OETSC sur 6) ou un dépôt d'actes (9 sur 9).
        else if (ouvre && codes.All(c => c == "OETSC")) articles.Add(new("21-39", 1));
        else if ( !codes.All(c => c is "RUE" or "RUEPP")) articles.Add(new("21-43", 1));
        if (patrimoine) articles.Add(new("21-65", 1));
        if (taxe is not null) articles.Add(new(taxe, 1) { SansPrix = true, TauxGarde = true });
        // Le dépôt d'un commerçant n'est pas facturé (6 modifications payantes sur 6 depuis 2025).
        return articles;
    }
}
