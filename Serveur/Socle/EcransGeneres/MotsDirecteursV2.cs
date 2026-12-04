using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES MOTS DIRECTEURS D'UNE INSTANCE, COMME RIG v2 : Instance.GenererMotDirecteur (D:\RigApplication\Source\Outils\DLL\RigMetier\
/// JUDICIAIRE\Instance.cs:5489-5560) et EnregistrerMotDirecteur (:5373-5485), sur la collection Mots (JUDICIAIRE\Mots.cs : AjouterChaine
/// :74-191, AnalyseChaine :193-280, PlacerSeparateur :283-301, Standardiser :311-350, converti :352-485, AjouterMot :487-760, isArticle
/// :775-781) et RigMotsDirecteurPCInst (ExtraireMotDirecteur :31-44, UneSeuleChaine :64-101, RecupererChamp :103-136). La chaine de
/// recherche de l'instance (RIG_MOTS_DIRECTEUR_PCINST.MDPCI_MOTS) que la recherche des affaires lit (LecteurInstanceJudiciaire, codes NR et
/// NI ; LecteurMotsDirecteurs). Plan-0b5d53ce, lot 5 (03/12/2026) : un manque du socle (« aucune creation d'instance de la V3 ne les
/// ecrit », InjonctionsIsurv.cs) ajoute ici, appele par les injonctions des surveillances (PROC_ISURV._AfterSauve, PROC_ISURV.cs:725-731).
///
/// CE QUI EST EXTRAIT (GenererMotDirecteur), dans l'ordre : le role (NR) ; le nom courant, « . » remplace par « - » (NI), puis sa chaine
/// unique ; pour chaque partie, dans l'ordre : DEMANDERESSE (D...) son nom (MN, puis sa chaine unique), son adresse (MA), le nom de son
/// avocat postulant (MM), son SIREN (MS) ; DEFENDERESSE (F...) son nom (FN, chaine unique), son adresse (FA), son avocat postulant (MF), le
/// juge de l'instance (JU), son SIREN (FS) ; INTERVENANTE (I...) son nom (MI, chaine unique), le juge de l'instance (JU), son SIREN (FS) ; la
/// date de la derniere audience (DA, gardee a part : MDPCI_DATE_AUD) ; de la derniere decision, sa date (sinon sa date prevue, DD) et son
/// juge (JG). « La société » en tete d'une chaine est ote (ExtraireMotDirecteur).
/// CE QUI S'ECRIT (EnregistrerMotDirecteur) : la chaine des mots INDISPENSABLES, chacun « code + mot » une seule fois, separes par un espace
/// (MDPCI_MOTS) ; la date de la derniere audience (MDPCI_DATE_AUD) ; une ligne RIG_MOTS_DIRECTEUR_DATE_AUDIENCE par appel de l'instance (date
/// de l'audience, sa chambre sinon le code du cabinet). Un enregistrement qui existe deja est complete (ses mots gardes, les dates
/// d'audience reecrites).
/// Verifie mot pour mot sur RIG_DEV : l'instance 2026OP00174 (id 494519, 4 223 caracteres) -- banc EcransGeneresBaseCheck.
/// </summary>
internal static partial class MotsDirecteursV2
{
    /// <summary>Une partie de l'instance : sa qualite (D, F, I...), son id, son nom, le texte de son adresse, le nom de son avocat
    /// postulant, son SIREN.</summary>
    internal sealed record Partie(string Qualite, int Id, string Designation, string? Adresse, string? Avocat, string? Siren);

    /// <summary>Ce que GenererMotDirecteur lit de l'instance.</summary>
    internal sealed record Entree(string Role, string? NomCourant, IReadOnlyList<Partie> Parties, string? Juge, DateTime? DerniereAudience,
                                  DateTime? DateDecision, string? JugeDecision);

    private sealed class Mot(string code, string chaine, string? idPartie, bool indispensable)
    {
        public string Code { get; } = code;
        public string Chaine { get; } = chaine;
        public string? IdPartie { get; } = idPartie;
        public bool Indispensable { get; set; } = indispensable;
    }

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    private const string Inutiles = "_de_du_une_la_les_le_des_et_au_en_aux_sur_tout_tt_tous_toutes_toute_tte_etc_ou_se_dans_avec_ses_ces_ce_elle_elles_de_en_il_ils_on_et_";

    /// <summary>La chaine MDPCI_MOTS et la date de la derniere audience (DA) que RIG v2 enregistre pour <paramref name="e"/>.</summary>
    internal static (string Mots, DateTime? DateAudience) Calculer(Entree e)
    {
        var mots = new List<Mot>();
        Extraire(mots, e.Role, "NR");
        Extraire(mots, e.NomCourant is { Length: > 0 } nc ? nc.Replace(".", "-", StringComparison.Ordinal) : null, "NI");
        UneSeuleChaine(mots, "NI", null);
        foreach (var p in e.Parties)
        {
            var id = p.Id.ToString(CultureInfo.InvariantCulture);
            if (p.Qualite.StartsWith('D'))
            {
                Extraire(mots, p.Designation.Replace(".", "-", StringComparison.Ordinal), "MN", id);
                UneSeuleChaine(mots, "MN", id);
                Extraire(mots, p.Adresse, "MA");
                Extraire(mots, p.Avocat, "MM");
                Extraire(mots, p.Siren, "MS");
            }
            else if (p.Qualite.StartsWith('F'))
            {
                Extraire(mots, p.Designation.Replace(".", "-", StringComparison.Ordinal), "FN", id);
                UneSeuleChaine(mots, "FN", id);
                Extraire(mots, p.Adresse, "FA");
                Extraire(mots, p.Avocat, "MF");
                Extraire(mots, e.Juge, "JU");
                Extraire(mots, p.Siren, "FS");
            }
            else if (p.Qualite.StartsWith('I'))
            {
                Extraire(mots, p.Designation.Replace(".", "-", StringComparison.Ordinal), "MI", id);
                UneSeuleChaine(mots, "MI", id);
                Extraire(mots, e.Juge, "JU");
                Extraire(mots, p.Siren, "FS");   // enuMotsSirenDefendeur, comme RIG v2 (Instance.cs:5531)
            }
        }
        if (e.DerniereAudience is { } da) Extraire(mots, da.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), "DA");
        if (e.DateDecision is { } dd) Extraire(mots, dd.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), "DD");
        Extraire(mots, e.JugeDecision, "JG");

        var audience = mots.LastOrDefault(m => m.Code == "DA");
        return (Chaine(mots), audience is null ? null : DateTime.ParseExact(audience.Chaine, "dd/MM/yyyy", CultureInfo.InvariantCulture));
    }

    /// <summary>EnregistrerMotDirecteur (Instance.cs:5390-5418, ProcedureCollective.cs:5716-5744, Prevention.cs:2623-2651) : les dates rangees
    /// a part, chaque mot indispensable une seule fois, « code + mot » separes par un espace.</summary>
    private static string Chaine(List<Mot> mots)
    {
        var md = new System.Text.StringBuilder();
        foreach (var m in mots)
        {
            if (m.Code is "DA" or "DO" or "PO" or "DC" or "PC" or "DS" or "PS" or "DS2" or "DAT" or "DSA" or "DRP") continue;
            if (m.Indispensable && !md.ToString().Contains(m.Code + m.Chaine + " ", StringComparison.Ordinal)) md.Append(m.Code).Append(m.Chaine).Append(' ');
        }
        return md.ToString().Trim();
    }

    // Les options d'AnalyseChaine par type (AjouterChaine, Mots.cs:74-191) : separer chiffres et lettres, nombres en toutes lettres, sigles,
    // standardiser, date.
    private static (bool Separer, bool EnLettres, bool Sigle, bool Standardiser, bool Date) Options(string code) => code switch
    {
        "NR" or "NI" or "MM" or "MF" or "MS" or "FS" => (false, false, true, true, false),
        "NP" or "NV" or "NA" or "PA" or "DE" => (false, false, true, true, false),   // PC et prevention (MotsDirecteursPcV2.cs)
        "SE" => (true, false, false, false, false),
        "MN" or "FN" or "MI" or "JG" or "JU" or "DI" => (true, true, true, true, false),
        "MA" or "FA" => (true, false, true, true, false),
        "DA" or "DD" => (false, false, true, true, true),
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "type de mot directeur non repris"),
    };

    // Les codes dont le mot est indispensable d'office (AjouterMot : NR, NP, NV, SE, dates) ; les autres le sont s'ils ne sont pas un article.
    private static bool ToujoursIndispensable(string code) => code is "NR" or "DA" or "DD" or "NP" or "NV" or "SE";

    /// <summary>ExtraireMotDirecteur puis AjouterChaine / AnalyseChaine.</summary>
    private static void Extraire(List<Mot> mots, string? chaine, string code, string? idPartie = null)
    {
        if (chaine is { Length: >= 11 } && chaine[..10] == "La société") chaine = chaine[10..].Trim();
        if (string.IsNullOrEmpty(chaine)) return;
        var (separer, enLettres, sigle, standardiser, date) = Options(code);
        // AjouterMot ne porte l'id de la partie que pour MN, MA, FN et MI (Mots.cs:505-540).
        var id = code is "MN" or "MA" or "FN" or "MI" ? idPartie : null;
        Mot? dernier = null;
        void Ajouter(string s) { if (s.Length > 0) mots.Add(dernier = new Mot(code, s, id, ToujoursIndispensable(code) || !EstArticle(s))); }
        if (date) { Ajouter(chaine); return; }
        if (code == "NI") chaine = chaine.Replace("#", "", StringComparison.Ordinal);   // enuMotsNomInstance (Mots.cs:91-93)
        var total = chaine;
        if (standardiser) chaine = Standardiser(chaine);
        if (chaine.Length == 0) return;
        chaine = PlacerSeparateur(chaine, separer) + " ";
        string? sigleEnCours = null;
        while (chaine.Length > 0)
        {
            var pos = chaine.IndexOf(' ', StringComparison.Ordinal);
            var mot = chaine[..pos];
            chaine = chaine[(pos + 1)..];
            if (EstNumerique(mot) && enLettres && int.TryParse(mot, NumberStyles.Integer, CultureInfo.InvariantCulture, out var nombre) && nombre != 0)
            {
                chaine = EnLettres(nombre) + " " + chaine;
                pos = chaine.IndexOf(' ', StringComparison.Ordinal);
                mot = chaine[..pos];
                chaine = chaine[(pos + 1)..];
            }
            if (sigle && mot.Length < 1) { sigleEnCours += mot; continue; }
            if (sigle && !string.IsNullOrEmpty(sigleEnCours)) { Ajouter(sigleEnCours); sigleEnCours = null; }
            Ajouter(mot);
        }
        if (!string.IsNullOrEmpty(sigleEnCours)) Ajouter(sigleEnCours);
        if (dernier is not null && Standardiser(dernier.Chaine) == Standardiser(total)) dernier.Indispensable = true;
    }

    /// <summary>RigMotsDirecteurPCInst.UneSeuleChaine (:64-101) : les mots du code mis bout a bout, de chacun aux suivants.</summary>
    private static void UneSeuleChaine(List<Mot> mots, string code, string? idPartie)
    {
        var nouveaux = new List<Mot>();
        var designation = "";
        var n = mots.Count;
        for (var i = 0; i < n; i++)
        {
            if (mots[i].Code != code) continue;
            if (string.IsNullOrEmpty(idPartie)) idPartie = mots[i].IdPartie;
            if (idPartie != mots[i].IdPartie) { designation = ""; continue; }
            designation += mots[i].Chaine;
            nouveaux.Add(new Mot(code, designation, null, true));
            var chaine = "";
            for (var j = i; j < n; j++)
                if (mots[j].Code == code && idPartie == mots[j].IdPartie)
                {
                    chaine += mots[j].Chaine;
                    nouveaux.Add(new Mot(code, chaine, null, true));
                }
        }
        mots.AddRange(nouveaux);
    }

    private static bool EstArticle(string s) => Inutiles.Contains("_" + s.Trim() + "_", StringComparison.Ordinal) || (s.Length == 1 && !EstNumerique(s));

    /// <summary>AmiString.IsNumerique : « ^[-+]?\d*[.,]?\d*$ » (une chaine vide l'est).</summary>
    private static bool EstNumerique(string s) => Numerique().IsMatch(s);

    private static bool EstSeparateur(char c) => ".,-' ()/\\;:!?*%$+&\"".Contains(c);

    /// <summary>PlacerSeparateur (Mots.cs:283-301).</summary>
    private static string PlacerSeparateur(string chaine, bool separer)
    {
        if (chaine.Length <= 2) return chaine;
        var sb = new System.Text.StringBuilder();
        foreach (var c in chaine)
        {
            var dernier = sb.Length > 0 ? sb[^1].ToString() : "";
            if (separer && sb.Length > 0 && EstNumerique(dernier) != EstNumerique(c.ToString()) && !EstSeparateur(sb[^1]) && !EstSeparateur(c))
                sb.Append(' ').Append(c);
            else if (EstSeparateur(c) && (sb.Length == 0 || !EstSeparateur(sb[^1]))) sb.Append(' ');
            else if (!EstSeparateur(c)) sb.Append(c);
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Standardiser (Mots.cs:311-350) : accents otes, minuscules, abreviations, points supprimes.</summary>
    private static string Standardiser(string s)
    {
        foreach (var (de, vers) in new[] { ("é", "e"), ("è", "e"), ("ê", "e"), ("ë", "e"), ("ù", "u"), ("û", "u"), ("ü", "u"), ("à", "a"), ("â", "a"),
                                           ("ä", "a"), ("ÿ", "y"), ("î", "i"), ("ï", "i"), ("ô", "o"), ("ö", "o") })
            s = s.Replace(de, vers, StringComparison.Ordinal);
        s = s.ToLower(Francais);   // string.ToLower() du poste RIG v2, en francais
        foreach (var (de, vers) in new[] { ("batiment", "bt"), ("saint", "st"), ("sainte", "ste"), ("etablissement", "ets"), ("monsieur", "mr"),
                                           ("madame", "mme"), ("mademoiselle", "mlle"), ("societe anonyme", "sa"),
                                           ("groupement agricole d exploitation en commun", "gaec"), ("societe a responsabilite limitee", "sarl"),
                                           ("societe civile de moyen", "scm"), ("societe de fait", "sdf"), ("societe civile professionnelle", "bt"),
                                           ("societe civile immobiliere", "sci"), ("societe", "ste"), ("croix", "cx"), (".", "") })
            s = s.Replace(de, vers, StringComparison.Ordinal);
        return s;
    }

    /// <summary>converti (Mots.cs:352-485) : un nombre en toutes lettres, chaque mot suivi d'un espace.</summary>
    private static string EnLettres(int chiffre)
    {
        string[] unites = ["", "un ", "deux ", "trois ", "quatre ", "cinq ", "six ", "sept ", "huit ", "neuf "];
        string[] dixAvec = ["dix ", "onze ", "douze ", "treize ", "quatorze ", "quinze ", "seize ", "dix-sept ", "dix-huit ", "dix-neuf "];
        string[] dizaines = ["", "", "vingt ", "trente ", "quarante ", "cinquante ", "soixante ", "soixante ", "quatre-vingt ", "quatre-vingt "];
        string[] cents = ["", "cent ", "deux cent", "trois cent", "quatre cent", "cinq cent", "six cent", "sept cent", "huit cent", "neuf cent"];
        var lettre = "";
        var reste = chiffre;
        for (var i = 1000000000; i >= 1; i /= 1000)
        {
            var y = reste / i;
            if (y != 0)
            {
                var centaine = y / 100;
                var dizaine = (y - centaine * 100) / 10;
                var unite = y - centaine * 100 - dizaine * 10;
                if (centaine == 1) lettre += "cent ";
                else if (centaine > 1) lettre += cents[centaine] + (dizaine == 0 && unite == 0 ? "s " : " ");
                var dix = dizaine is 1 or 7 or 9;
                lettre += dizaines[dizaine];
                lettre += dix ? dixAvec[unite] : unites[unite];
                lettre += i switch { 1000000000 => y > 1 ? "milliards " : "milliard ", 1000000 => y > 1 ? "millions " : "million ", 1000 => "mille ", _ => "" };
            }
            reste -= y * i;
        }
        return lettre.Length == 0 ? "zero" : lettre;
    }

    [GeneratedRegex(@"^[-+]?\d*[.,]?\d*$")]
    private static partial Regex Numerique();

    // ------------------------------------------------------------ L'ECRITURE (Instance.GenererMotDirecteur, EnregistrerMotDirecteur)

    /// <summary>
    /// Calcule et enregistre les mots directeurs de l'instance <paramref name="idInstance"/> dans la transaction du geste (RIG v2 les
    /// enregistre apres la sauvegarde, dans sa propre transaction, PROC_ISURV.cs:725-731) ; rend la chaine enregistree, null si l'instance
    /// n'a aucun mot (EnregistrerMotDirecteur ne l'ecrit pas, :5379).
    /// </summary>
    internal static async Task<string?> GenererAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        string role = "", nomCourant = "";
        string? juge = null;
        await using (var r = await geste.LireAsync("""
            SELECT i.INSTN_NUM_ROLE, i.INSTN_NOM_COURANT, j.JUG_NOM FROM v2.INSTANCE AS i LEFT JOIN v2.JUGE AS j ON j.JUG_ID_JUG = i.INSTN_ID_JUG
            WHERE i.INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", idInstance)))
            if (await r.ReadAsync(ct))
            {
                role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
                nomCourant = FormeLigne.Texte(r, "INSTN_NOM_COURANT");
                juge = FormeLigne.Texte(r, "JUG_NOM") is { Length: > 0 } nomJuge ? nomJuge : null;
            }
        var parties = new List<Partie>();
        await using (var r = await geste.LireAsync("""
            SELECT p.PRT_ID_PRT, ISNULL(p.PRT_QUALIF_PARTIE, '') AS Q, ISNULL(p.PRT_DESIGNATION, '') AS D, p.PRT_SIREN, m.MNDTR_NOM,
                   a.NumeroVoie, a.ComplementNumero, a.TypeVoie, a.NomVoie, a.CodePostal, a.Localite
            FROM v2.PARTIE AS p LEFT JOIN v2.MANDATAIRE AS m ON m.MNDTR_ID_MNDTR = p.PRT_ID_MNDTR_POS LEFT JOIN rec.Adresse AS a ON a.Id = p.PRT_ID_ADRBS
            WHERE p.PRT_ID_INSTN = @i ORDER BY p.PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct))
            {
                string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
                // RecupererChamp (:121-128) : chaque morceau non vide suivi d'un espace.
                var adresse = string.Concat(new[] { "NumeroVoie", "ComplementNumero", "TypeVoie", "NomVoie", "CodePostal", "Localite" }
                    .Select(c => Texte(c) is { } t ? t + " " : ""));
                parties.Add(new Partie(FormeLigne.Texte(r, "Q"), r.GetInt32(0), FormeLigne.Texte(r, "D"), adresse.Length > 0 ? adresse : null,
                                       Texte("MNDTR_NOM"), Texte("PRT_SIREN")));
            }
        DateTime? audience = null;
        var appels = new List<(DateTime Date, string? Chambre)>();
        await using (var r = await geste.LireAsync("""
            SELECT c.AUDNC_DATE, ISNULL(c.AUDNC_CHAMBRE, c.AUDNC_CODE_CABINET) AS Chambre FROM v2.APPEL_AFFAIRE AS aa
            JOIN v2.AUDIENCE_CABINET AS c ON c.AUDNC_ID_ADNC = aa.APPAF_ID_ADNC WHERE aa.APPAF_ID_INSTN = @i ORDER BY aa.APPAF_ID_APPAF
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct))
                if (FormeLigne.DateDe(r, "AUDNC_DATE") is { } d) appels.Add((d, FormeLigne.Texte(r, "Chambre") is { Length: > 0 } ch ? ch : null));
        if (appels.Count > 0) audience = appels.Max(a => a.Date);
        DateTime? dateDecision = null;
        string? jugeDecision = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(d.DCJDC_DATE, d.DCJDC_DATE_PREVUE) AS Le, j.JUG_NOM FROM v2.DECISION_JUDICIAIRE AS d
            LEFT JOIN v2.JUGE AS j ON j.JUG_ID_JUG = d.DCJDC_ID_JUG WHERE d.DCJDC_ID_INSTN = @i ORDER BY d.DCJDC_NUM_ORDRE DESC
            """, ct, new SqlParameter("@i", idInstance)))
            if (await r.ReadAsync(ct))
            {
                dateDecision = FormeLigne.DateDe(r, "Le");
                jugeDecision = FormeLigne.Texte(r, "JUG_NOM") is { Length: > 0 } j ? j : null;
            }
        var (mots, dateAudience) = Calculer(new Entree(role, nomCourant, parties, juge, audience, dateDecision, jugeDecision));
        if (mots.Length == 0) return null;

        int? existant = null;
        string? anciens = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) MDPCI_ID_MDPCI, MDPCI_MOTS FROM v2.RIG_MOTS_DIRECTEUR_PCINST WHERE MDPCI_ID_INSTN = @i", ct,
                         new SqlParameter("@i", idInstance)))
            if (await r.ReadAsync(ct)) { existant = r.GetInt32(0); anciens = FormeLigne.Texte(r, "MDPCI_MOTS"); }
        int id;
        if (existant is { } e)
        {
            // Un enregistrement existant : ses mots gardes, les nouveaux ajoutes une fois (:5383-5413).
            var complete = (anciens ?? "") + " ";
            foreach (var mot in mots.Split(' '))
                if (!complete.Contains(mot + " ", StringComparison.Ordinal)) complete += (complete.EndsWith(' ') ? "" : " ") + mot + " ";
            mots = complete.Trim();
            await geste.EcrireAsync("UPDATE v2.RIG_MOTS_DIRECTEUR_PCINST SET MDPCI_MOTS = @m, MDPCI_DATE_AUD = ISNULL(@d, MDPCI_DATE_AUD) WHERE MDPCI_ID_MDPCI = @id", ct,
                new SqlParameter("@m", mots), new SqlParameter("@d", (object?)dateAudience ?? DBNull.Value), new SqlParameter("@id", e));
            await geste.EcrireAsync("DELETE FROM v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE WHERE MDAUD_ID_MDPCI = @id", ct, new SqlParameter("@id", e));
            id = e;
        }
        else
            id = await geste.InsererAsync("v2.RIG_MOTS_DIRECTEUR_PCINST", "MDPCI_ID_MDPCI", new Dictionary<string, object?>
            {
                ["MDPCI_ID_INSTN"] = idInstance, ["MDPCI_MOTS"] = mots, ["MDPCI_DATE_AUD"] = dateAudience,
            }, ct);
        foreach (var (date, chambre) in appels)
            await geste.InsererAsync("v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE", "MDAUD_ID_MDAUD", new Dictionary<string, object?>
            {
                ["MDAUD_ID_MDPCI"] = id, ["MDAUD_DATE_AUDIENCE"] = date, ["MDAUD_CHAMBRE"] = chambre,
            }, ct);
        return mots;
    }
}
