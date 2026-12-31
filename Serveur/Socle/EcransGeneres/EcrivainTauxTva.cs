using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using static RigV3.Serveur.Socle.EcransGeneres.LecteurTauxTva;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// « Taux de TVA » (PROC_ARTTVA) : CREER, MODIFIER et SUPPRIMER un taux de TVA du greffe, dans la grille. Mode d'emploi : EcrivainEcran.cs ;
/// les lignes : LecteurTauxTva.cs. Lot 15 du plan-0b5d53ce (04/12/2026, conv-2364), Expresso 1/6. Les cellules arrivent par libelle de
/// colonne (« Code », « Taux de TVA »...) ; ce que l'agent doit corriger revient EN ROUGE sur sa cellule (ChampEnErreur de la colonne).
///
/// SOURCE (ancien RIG) : Source\VB6\Exe\Rig\RIG_Factu_Expresso\frmTauxTva.frm (frmArticleGestionTauxTva) et la classe qu'elle appelle,
/// Source\VB6\Bin Client Serveur Local\RIG_CliSerL_FactMet\ARTICLE_TVA.cls.
/// CREER (CreationTaux, frmTauxTva.frm) : les controles, au mot pres, tous joues avant de refuser (la V2 s'arrete au premier) --
///   « Création impossible car il n'y a aucun code saisi. » ; « Création/Modification impossible car il n'y a aucun taux saisi. » ;
///   « Création impossible car la date d'application du taux de TVA est antérieure à la date du jour. » (date du jour par defaut,
///   Presentation : dtDateAppli.Value = Now) ; « Le code de TVA existe déja dans la base. » (DonneListeTauxTva parcouru). Le taux : chiffres
///   seuls, jamais negatif (txtTaux_KeyPress), au plus 100 -- un taux plus fort est RAMENE a 100 (txtTaux_LostFocus), comme la V2 ; deux
///   decimales (« #0.00 »). Les comptes (cboCpte_Validate, cboCpteEmol_Validate) : TVA « Vous devez utiliser des comptes dont la racine est
///   '445'. », emoluments « Vous devez utiliser des comptes de classe 7. » ; complete a 8 chiffres par des zeros, sinon « Le n° de compte
///   doit être composé de 8 chiffres. » ; 44551000 et 44567000 : « Le compte … existe déjà et son usage est réservé. ». Un compte absent
///   du plan comptable (COMPTA_COMPTE) : la V2 demande « Le compte … n'existe pas en compta. Confirmez-vous sa création ? » et le cree
///   (m_CreationCpteCompta : DIV, sens D en 4456 / C sinon, « Création automatique via l'outil des taux de Tva. » ; m_CreationCpteEmolCompta :
///   « Emolument HT à <taux> », PRO, C, CCPTE_ID_TVA = le taux) -- la V3 pose la question par la case « Créer les comptes absents » de la
///   section « Création des comptes » ; decochee, le compte est en rouge avec la question de la V2.
///   ECRITURE : ARTICLE_TVA.Insertion (ARTICLE_TVA.cls:77-108) -- code, libelle, taux, date d'application, compte, compte d'emoluments.
///   ECART NOMME : la V2 ecrit un compte vide quand elle vient de creer le compte (cboCpte.ListIndex reste -1 apres m_CreationCpteCompta,
///   CreationTaux : « If cboCpte.ListIndex > 0 … Else Compte = "" »), et n'ecrit jamais le compte d'emoluments a la creation (CompteEmol
///   n'est pas pose avant Insertion) ; la V3 ecrit les deux comptes saisis -- ceux que la grille de la V2 montre apres la creation.
/// MODIFIER (ModificationTaux) : le code, le taux et la date d'application sont en lecture seule hors creation (Presentation :
///   txtCode, txtTaux et dtDateAppli Enabled = False) -- un changement est refuse en rouge ; le libelle et les deux comptes, avec les
///   memes controles et la meme creation de compte. ECRITURE : ARTICLE_TVA.MiseAJour (ARTICLE_TVA.cls:123-147), toutes les colonnes.
/// SUPPRIMER (SuppressionTaux) : refuse « Impossible de supprimer ce taux car il est utilisé par au moins un groupe d'article. » si un
///   ARTICLE_GROUPE le porte (EtatSupprimable, ARTICLE_TVA.cls:229-262) ; la confirmation de la V2 est celle de la grille. ECRITURE :
///   « DELETE ARTICLE_TVA WHERE ARTTV_ID_ARTTV = … » (ARTICLE_TVA.cls:156-170).
/// NON REPRIS (nommes) : le courriel d'erreur a Amitel (EnvoyerMailErreur, sur une panne de la base) -- la V3 annule le geste et le dit.
/// TRACE : famille « reglage », « a cree » / « a modifie » / « a supprime », avant et apres.
/// </summary>
internal sealed class EcrivainTauxTva : IEcrivainEcran
{
    public string Procedure => "PROC_ARTTVA";
    public string Ecran => "Taux de TVA";
    public IReadOnlyCollection<TypeGeste> Gestes { get; } = [TypeGeste.Ajouter, TypeGeste.Modifier, TypeGeste.Supprimer];

    internal const string SectionCompta = "Création des comptes", ChampCreerComptes = "Créer les comptes absents";
    internal const string CodeVide = "Création impossible car il n'y a aucun code saisi.";
    internal const string TauxVide = "Création/Modification impossible car il n'y a aucun taux saisi.";
    internal const string DatePassee = "Création impossible car la date d'application du taux de TVA est antérieure à la date du jour.";
    internal const string CodeExiste = "Le code de TVA existe déja dans la base.";
    internal const string RacineTva = "Vous devez utiliser des comptes dont la racine est '445'.";
    internal const string ClasseSept = "Vous devez utiliser des comptes de classe 7.";
    internal const string HuitChiffres = "Le n° de compte doit être composé de 8 chiffres.";
    internal const string Utilise = "Impossible de supprimer ce taux car il est utilisé par au moins un groupe d'article.";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    public Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct) => geste.Demande.Type switch
    {
        TypeGeste.Ajouter => CreerAsync(geste, ct),
        TypeGeste.Supprimer => SupprimerAsync(geste, ct),
        _ => ModifierAsync(geste, ct),
    };

    private sealed record Taux(int Id, string Code, string Libelle, double Valeur, DateTime? Application, string Compte, string CompteEmol);

    private static string? Cellule(GesteEnCours geste, string colonne) => geste.Demande.Valeurs.TryGetValue(colonne, out var v) ? v : null;

    private static bool CreerComptes(GesteEnCours geste)
        => CriteresConsultation.OuiNon(geste.Valeur(SectionCompta, ChampCreerComptes)) == true;

    private static async Task<IssueGeste> CreerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var erreurs = new List<ChampEnErreur>();
        var code = Cellule(geste, ColCode)?.Trim() ?? "";
        if (code.Length == 0) erreurs.Add(new(ColCode, CodeVide));
        else if (code.Length > 10) erreurs.Add(new(ColCode, $"Le code de TVA a 10 caractères au plus (ARTTV_CODE) : « {code} » en a {code.Length}."));
        else if (await CodeExisteAsync(geste, code, ct)) erreurs.Add(new(ColCode, CodeExiste));
        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? "";
        if (libelle.Length > 60) erreurs.Add(new(ColLibelle, $"Le libellé d'un taux a 60 caractères au plus (ARTTV_LIBELLE) : il en a {libelle.Length}."));
        double? taux = null;
        if (Cellule(geste, ColTaux)?.Trim() is not { Length: > 0 } saisie) erreurs.Add(new(ColTaux, TauxVide));
        else if (CriteresConsultation.Montant(saisie) is not { } lu || lu < 0)
            erreurs.Add(new(ColTaux, $"Le taux de TVA se saisit en chiffres, sans signe moins (RIG v2 refuse toute autre touche) : « {saisie} »."));
        else taux = (double)Math.Min(decimal.Round(lu, 2), 100m); // txtTaux_LostFocus : « si > on se ramène à 100 % »
        var application = geste.Maintenant.Date;
        if (Cellule(geste, ColDate)?.Trim() is { Length: > 0 } date)
        {
            if (CriteresConsultation.Date(date) is not { } d) erreurs.Add(new(ColDate, $"Date d'application illisible : « {date} »."));
            else if (d.Date < geste.Maintenant.Date) erreurs.Add(new(ColDate, DatePassee));
            else application = d.Date;
        }
        var compte = await CompteAsync(geste, Cellule(geste, ColCompte), ColCompte, erreurs, ct);
        var emol = await CompteAsync(geste, Cellule(geste, ColCompteEmol), ColCompteEmol, erreurs, ct);
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());

        var id = await geste.InsererAsync("v2.ARTICLE_TVA", "ARTTV_ID_ARTTV", new Dictionary<string, object?>
        {
            ["ARTTV_CODE"] = code, ["ARTTV_LIBELLE"] = libelle, ["ARTTV_TAUX_TVA"] = (float)taux!.Value, ["ARTTV_DATE_APPLICATION"] = application,
            ["ARTTV_COMPTE"] = compte.Numero, ["ARTTV_COMPTE_EMOL"] = emol.Numero,
        }, ct);
        var crees = await CreerComptesAsync(geste, id, libelle, taux.Value, compte, emol, ct);
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        var trace = new TraceGeste("reglage", $"le taux de TVA {code}", idTexte, "a cree", null,
            new { Code = code, Libelle = libelle, Taux = LecteurTauxTva.Taux(taux.Value), Application = FormeLigne.Date(application), Compte = compte.Numero,
                  CompteEmoluments = emol.Numero, ComptesCrees = crees });
        return IssueGeste.Ecrit($"Taux de TVA {code} créé : {EnPourcent(taux.Value)}, applicable depuis le {FormeLigne.Date(application)}"
            + (crees.Length > 0 ? $" ; compte{(crees.Length > 1 ? "s" : "")} créé{(crees.Length > 1 ? "s" : "")} en comptabilité : {string.Join(", ", crees)}." : "."), [idTexte], trace);
    }

    private static async Task<IssueGeste> ModifierAsync(GesteEnCours geste, CancellationToken ct)
    {
        var idTexte = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(idTexte) is not { } n || await TauxAsync(geste, n, ct) is not { } t)
            return IssueGeste.Refuser($"Taux de TVA introuvable dans la base du greffe ({idTexte}).");
        var erreurs = new List<ChampEnErreur>();
        if (Cellule(geste, ColCode) is { } code && code.Trim() != t.Code)
            erreurs.Add(new(ColCode, $"Le code d'un taux existant ne se modifie pas : « {t.Code} » est en lecture seule hors création (RIG v2)."));
        if (Cellule(geste, ColTaux) is { } saisie && CriteresConsultation.Montant(saisie) is var lu && (lu is null || Math.Round((double)lu.Value, 2) != Math.Round(t.Valeur, 2)))
            erreurs.Add(new(ColTaux, $"Le taux d'un taux existant ne se modifie pas ({EnPourcent(t.Valeur)}) : créez un nouveau taux avec sa date d'application (RIG v2)."));
        if (Cellule(geste, ColDate) is { } date && CriteresConsultation.Date(date)?.Date != t.Application?.Date)
            erreurs.Add(new(ColDate, $"La date d'application d'un taux existant ne se modifie pas (RIG v2) : elle reste le {FormeLigne.Date(t.Application)}."));
        var libelle = Cellule(geste, ColLibelle)?.Trim() ?? t.Libelle;
        if (libelle.Length > 60) erreurs.Add(new(ColLibelle, $"Le libellé d'un taux a 60 caractères au plus (ARTTV_LIBELLE) : il en a {libelle.Length}."));
        var compte = Cellule(geste, ColCompte) is { } c ? await CompteAsync(geste, c, ColCompte, erreurs, ct) : new CompteSaisi(t.Compte, false);
        var emol = Cellule(geste, ColCompteEmol) is { } e ? await CompteAsync(geste, e, ColCompteEmol, erreurs, ct) : new CompteSaisi(t.CompteEmol, false);
        if (erreurs.Count > 0) return IssueGeste.Refuser(erreurs.ToArray());
        if (libelle == t.Libelle && compte.Numero == t.Compte && emol.Numero == t.CompteEmol)
            return IssueGeste.Refuser($"Rien à enregistrer : le taux {t.Code} garde son libellé et ses comptes.");

        await geste.EcrireAsync("""
            UPDATE fac.TauxTva SET Libelle = @libelle, NumeroCompteTva = @compte, NumeroCompteEmolument = @emol
            WHERE Id = @id
            """, ct, new SqlParameter("@libelle", libelle), new SqlParameter("@compte", compte.Numero), new SqlParameter("@emol", emol.Numero),
            new SqlParameter("@id", t.Id));
        var crees = await CreerComptesAsync(geste, t.Id, libelle, t.Valeur, compte, emol, ct);
        var trace = new TraceGeste("reglage", $"le taux de TVA {t.Code}", idTexte, "a modifie",
            new { Libelle = t.Libelle, Compte = t.Compte, CompteEmoluments = t.CompteEmol },
            new { Libelle = libelle, Compte = compte.Numero, CompteEmoluments = emol.Numero, ComptesCrees = crees });
        return IssueGeste.Ecrit($"Taux de TVA {t.Code} enregistré : {(libelle.Length > 0 ? libelle : "sans libellé")}, compte {Ou(compte.Numero)}, émoluments {Ou(emol.Numero)}"
            + (crees.Length > 0 ? $" ; créé{(crees.Length > 1 ? "s" : "")} en comptabilité : {string.Join(", ", crees)}." : "."), [idTexte], trace);
    }

    private static async Task<IssueGeste> SupprimerAsync(GesteEnCours geste, CancellationToken ct)
    {
        var idTexte = geste.Demande.Ids.FirstOrDefault() ?? "";
        if (CriteresConsultation.Entier(idTexte) is not { } n || await TauxAsync(geste, n, ct) is not { } t)
            return IssueGeste.Refuser($"Taux de TVA introuvable dans la base du greffe ({idTexte}).");
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM fac.GroupeArticle WHERE IdTauxTva = @id", ct, new SqlParameter("@id", t.Id)))
        {
            await r.ReadAsync(ct);
            if (r.GetInt32(0) > 0) return IssueGeste.Refuser(IssueGeste.Ligne(idTexte, Utilise));
        }
        await geste.EcrireAsync("DELETE FROM fac.TauxTva WHERE Id = @id", ct, new SqlParameter("@id", t.Id));
        var trace = new TraceGeste("reglage", $"le taux de TVA {t.Code}", idTexte, "a supprime",
            new { t.Code, t.Libelle, Taux = LecteurTauxTva.Taux(t.Valeur), Application = FormeLigne.Date(t.Application), t.Compte }, null);
        return IssueGeste.Ecrit($"Taux de TVA {t.Code} supprimé ({EnPourcent(t.Valeur)}).", [idTexte], trace);
    }

    /// <summary>Un compte saisi et controle : son numero (8 chiffres, ou vide) et s'il faut le creer au plan comptable.</summary>
    private sealed record CompteSaisi(string Numero, bool ACreer);

    /// <summary>cboCpte_Validate / cboCpteEmol_Validate : racine, 8 chiffres (complete par des zeros), comptes reserves, compte absent du plan
    /// comptable (cree si la case « Créer les comptes absents » est cochee, la question de la V2 sinon).</summary>
    private static async Task<CompteSaisi> CompteAsync(GesteEnCours geste, string? saisie, string colonne, List<ChampEnErreur> erreurs, CancellationToken ct)
    {
        var texte = (saisie ?? "").Trim();
        if (texte.Length == 0) return new CompteSaisi("", false);
        var tva = colonne == ColCompte;
        if (tva ? !texte.StartsWith("445", StringComparison.Ordinal) : !texte.StartsWith('7')) { erreurs.Add(new(colonne, tva ? RacineTva : ClasseSept)); return new CompteSaisi(texte, false); }
        var numero = texte.Length < 8 ? texte.PadRight(8, '0') : texte;
        if (numero.Length != 8 || !numero.All(char.IsAsciiDigit)) { erreurs.Add(new(colonne, HuitChiffres)); return new CompteSaisi(texte, false); }
        if (tva && numero is "44551000" or "44567000") { erreurs.Add(new(colonne, $"Le compte {numero} existe déjà et son usage est réservé.")); return new CompteSaisi(numero, false); }
        await using (var r = await geste.LireAsync("SELECT OBJECT_ID(N'v2.COMPTA_COMPTE')", ct))
            if (!await r.ReadAsync(ct) || r.IsDBNull(0)) return new CompteSaisi(numero, false); // pas de plan comptable dans la base : la combo de la V2 est vide
        await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.COMPTA_COMPTE WHERE CCPTE_NUMERO_COMPTE = @n", ct, new SqlParameter("@n", numero)))
        {
            await r.ReadAsync(ct);
            if (r.GetInt32(0) > 0) return new CompteSaisi(numero, false);
        }
        if (!CreerComptes(geste))
            erreurs.Add(new(colonne, $"Le compte {numero} n'existe pas en compta. Confirmez-vous sa création ? Cochez « {ChampCreerComptes} »."));
        return new CompteSaisi(numero, true);
    }

    /// <summary>m_CreationCpteCompta et m_CreationCpteEmolCompta (frmTauxTva.frm) : les comptes absents, crees au plan comptable.</summary>
    private static async Task<string[]> CreerComptesAsync(GesteEnCours geste, int idTaux, string libelle, double taux, CompteSaisi compte, CompteSaisi emol,
                                                          CancellationToken ct)
    {
        var crees = new List<string>();
        int? agent = await AgentV2Async(geste, ct);
        // COMPTA_COMPTE n'a pas d'identifiant (cle : CCPTE_NUMERO_COMPTE, INFORMATION_SCHEMA de RIG_DEV) : l'INSERT de la V2, tel quel.
        async Task CreerAsync(string numero, string libelleCompte, string nature, string sens, int? idTva)
        {
            await geste.EcrireAsync("""
                INSERT INTO v2.COMPTA_COMPTE (CCPTE_NUMERO_COMPTE, CCPTE_LIBELLE, CCPTE_NATURE, CCPTE_CENTRALISABLE, CCPTE_POINTABLE, CCPTE_SENS_SAISIE,
                    CCPTE_ID_TVA, CCPTE_ID_UTILISATEUR, CCPTE_DATE_MODIF, CCPTE_BLOC_NOTES, CCPTE_REPORT_AUTO)
                VALUES (@numero, @libelle, @nature, 0, 0, @sens, @tva, @agent, @maintenant, 'Création automatique via l''outil des taux de Tva.', 1)
                """, ct, new SqlParameter("@numero", numero), new SqlParameter("@libelle", libelleCompte), new SqlParameter("@nature", nature),
                new SqlParameter("@sens", sens), new SqlParameter("@tva", (object?)idTva ?? DBNull.Value), new SqlParameter("@agent", (object?)agent ?? DBNull.Value),
                new SqlParameter("@maintenant", geste.Maintenant));
            crees.Add(numero);
        }
        // m_CreationCpteCompta : le libelle saisi du taux, DIV, D pour un 4456 (achat), C sinon, sans taux lie.
        if (compte.ACreer) await CreerAsync(compte.Numero, libelle, "DIV", compte.Numero.StartsWith("4456", StringComparison.Ordinal) ? "D" : "C", null);
        // m_CreationCpteEmolCompta : « Emolument HT à <taux> », PRO, C, lie au taux.
        if (emol.ACreer) await CreerAsync(emol.Numero, $"Emolument HT à {taux.ToString("0.##", Francais)}", "PRO", "C", idTaux);
        return [.. crees];
    }

    private static async Task<bool> CodeExisteAsync(GesteEnCours geste, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT COUNT(*) FROM fac.TauxTva WHERE Code = @code", ct, new SqlParameter("@code", code));
        await r.ReadAsync(ct);
        return r.GetInt32(0) > 0;
    }

    private static async Task<Taux?> TauxAsync(GesteEnCours geste, int id, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT Id AS ARTTV_ID_ARTTV, Code AS ARTTV_CODE, Libelle AS ARTTV_LIBELLE, CAST(Taux AS float) AS Taux, DateApplication AS ARTTV_DATE_APPLICATION, NumeroCompteTva AS ARTTV_COMPTE, NumeroCompteEmolument AS ARTTV_COMPTE_EMOL
            FROM fac.TauxTva WITH (UPDLOCK) WHERE Id = @id
            """, ct, new SqlParameter("@id", id));
        if (!await r.ReadAsync(ct)) return null;
        return new Taux(r.GetInt32(0), FormeLigne.Texte(r, "ARTTV_CODE"), FormeLigne.Texte(r, "ARTTV_LIBELLE"), r.IsDBNull(3) ? 0 : r.GetDouble(3),
            FormeLigne.DateDe(r, "ARTTV_DATE_APPLICATION"), FormeLigne.Texte(r, "ARTTV_COMPTE"), FormeLigne.Texte(r, "ARTTV_COMPTE_EMOL"));
    }

    /// <summary>L'utilisateur RIG v2 de l'agent (soc.Compte.IdV2) : l'auteur d'un compte cree (CCPTE_ID_UTILISATEUR = g_IdUtlst).</summary>
    private static async Task<int?> AgentV2Async(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct, new SqlParameter("@c", geste.Agent.CompteWindows));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }

    private static string EnPourcent(double taux) => $"{taux.ToString("0.00", Francais)} %";

    private static string Ou(string compte) => compte.Length > 0 ? compte : "aucun";
}
