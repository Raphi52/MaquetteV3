using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES MOTS DIRECTEURS D'UNE INSTANCE (v2.RIG_MOTS_DIRECTEUR_PCINST et v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE), calcules et enregistres
/// comme Instance.GenererMotDirecteur : la recherche judiciaire de RIG v2 (RigOcxRecherche) retrouve une instance par eux. Socle du
/// plan-0b5d53ce, lot 9 (03/12/2026, decision du chef : « mots directeurs : le lot 9 les ajoute au socle ») ; branches sur les
/// oppositions des injonctions de payer (EcrivainSurveillanceIp.CreerOpAsync) et sur l'instance au fond (EcrivainSuiviIp).
///
/// SOURCE (ancien RIG), D:\RigApplication\Source\Outils\DLL\RigMetier\JUDICIAIRE\ :
///   - Instance.cs:5489-5564, GenererMotDirecteur : numero de role (NR), nom courant (NI, « . » -> « - ») puis UneSeuleChaine("NI") ;
///     par partie, dans l'ordre : DEMANDEUR (D%) nom (MN) + UneSeuleChaine("MN"), adresse (MA), nom du mandataire (MM), SIREN (MS) ;
///     DEFENDEUR (F%) nom (FN) + UneSeuleChaine("FN"), adresse (FA) et mandataire (MF) s'ils existent, juge de l'instance (JU), SIREN
///     (FS) ; INTERVENANT (I%) nom (MI) + UneSeuleChaine("MI"), juge (JU), SIREN (FS, le type du defendeur, :5531) ; la date de la
///     derniere audience des appels (DA) ; la derniere decision (num_ordre desc) : sa date, sinon sa date prevue (DD), et le nom de son
///     juge (JG) ;
///   - Instance.cs:5373-5484, EnregistrerMotDirecteur : rien sans mot ; la chaine des mots INDISPENSABLES « <code><mot> » separes d'un
///     blanc, sans doublon (Contains « <code><mot> »), ajoutee a celle de l'enregistrement existant de l'instance ; la date DA va a
///     MDPCI_DATE_AUD ; les dates d'audience des appels sont reecrites (MDAUD_DATE_AUDIENCE, MDAUD_CHAMBRE = la chambre, sinon le
///     cabinet) ;
///   - RigMotsDirecteurPCInst.cs:31-44 (ExtraireMotDirecteur : « La société » de tete retiree), :65-102 (UneSeuleChaine), :104-136
///     (RecupererChamp : nom du mandataire, nom du juge, adresse « n° complement type nom CP localite ») ;
///   - Mots.cs:62-190 (AjouterChaine : le traitement de chaque type), :193-262 (AnalyseChaine), :264-300 (PlacerSeparateur,
///     EstSeparateur), :302-336 (Standardiser), :338-460 (converti), :462-760 (AjouterMot : le code et « indispensable » de chaque
///     type), :771-776 (isArticle) ; AmiString.IsNumerique (AmiSystem\AmiString.cs:1112-1115).
/// Mesure de reference (RIG_DEV, 03/12/2026) : l'OP 2026OP01076 (instance 497499, IPCADSO) porte « NR2026op01076 NIjuge NIcharge
/// NIinjonctions NIpaye NIsa NIsamse NIjugecharge ... MNjuge ... FNsa FNsamse FNla FNlasa FNlasasamse FNsasamse FA2 ... FS056502248
/// MIelmbarki MIsamir MIelmbarkisamir FS948280490 DD19/03/2026 JGjeannel » ; le banc rejoue ce calcul (PROC_IPSUIVI.gestes).
///
/// ECART VOULU : RIG v2 enregistre les mots APRES la validation, sur sa propre connexion, et un echec n'y fait qu'un courriel a la
/// hotline (OPE_IPSUIVI.cs:1570-1588, OPE_TRAITEMENTS.cs:556) ; la V3 les ecrit dans la transaction du geste (EcrivainEcran.cs) : une
/// instance creee a toujours ses mots. Une partie sans designation n'arrete pas le calcul (RIG v2 : NullReferenceException avalee,
/// aucun mot enregistre).
/// </summary>
internal static partial class MotsDirecteursV2
{
    /// <summary>Les types de chaine que GenererMotDirecteur traite (Mots.enuTypeMots), avec leur code (AjouterMot).</summary>
    private enum TypeMots { NumRole, NomInstance, NomDemandeur, AdresseDemandeur, NomMandataireDem, SirenDemandeur, NomDefendeur, AdresseDefendeur,
                            NomMandataireDef, Juge, SirenDefendeur, NomIntervenant, DateAudience, DateDecision, NomJugeRapporteur }

    /// <summary>Un mot (Mot.cs) : sa chaine, son code de type, s'il est indispensable, la partie dont il vient.</summary>
    internal sealed record Mot(string Chaine, string CodeType, bool Indispensable, string? IdPartie)
    {
        public bool Indispensable { get; set; } = Indispensable;
    }

    private const string ListeInutiles = "_de_du_une_la_les_le_des_et_au_en_aux_sur_tout_tt_tous_toutes_toute_tte_etc_ou_se_dans_avec_ses_ces_ce_elle_elles_de_en_il_ils_on_et_";
    private const string Separateurs = ".,-' ()/\\;:!?*%$+&\"";

    [GeneratedRegex(@"^[-+]?\d*[.,]?\d*$")]
    private static partial Regex Numerique();

    private static bool EstNumerique(string s) => Numerique().IsMatch(s);
    private static bool EstSeparateur(string c) => c.IndexOfAny(Separateurs.ToCharArray()) >= 0;
    private static string Droite(string s) => s.Length == 0 ? "" : s[^1..];

    /// <summary>Mots.Standardiser (:302-336), dans son ordre : les accents MINUSCULES d'abord, puis la minuscule, puis les abreviations.</summary>
    internal static string Standardiser(string s)
    {
        foreach (var (a, b) in new[] { ("é", "e"), ("è", "e"), ("ê", "e"), ("ë", "e"), ("ù", "u"), ("û", "u"), ("ü", "u"), ("à", "a"), ("â", "a"),
                                       ("ä", "a"), ("ÿ", "y"), ("î", "i"), ("ï", "i"), ("ô", "o"), ("ö", "o") })
            s = s.Replace(a, b, StringComparison.Ordinal);
        s = s.ToLower(CultureInfo.GetCultureInfo("fr-FR"));
        foreach (var (a, b) in new[] { ("batiment", "bt"), ("saint", "st"), ("sainte", "ste"), ("etablissement", "ets"), ("monsieur", "mr"),
                                       ("madame", "mme"), ("mademoiselle", "mlle"), ("societe anonyme", "sa"),
                                       ("groupement agricole d exploitation en commun", "gaec"), ("societe a responsabilite limitee", "sarl"),
                                       ("societe civile de moyen", "scm"), ("societe de fait", "sdf"), ("societe civile professionnelle", "bt"),
                                       ("societe civile immobiliere", "sci"), ("societe", "ste"), ("croix", "cx"), (".", "") })
            s = s.Replace(a, b, StringComparison.Ordinal);
        return s;
    }

    /// <summary>Mots.PlacerSeparateur (:264-287) : un blanc a la place de chaque suite de separateurs ; et, demande, entre chiffres et
    /// lettres.</summary>
    private static string PlacerSeparateur(string s, bool separerNumeriqueAlpha)
    {
        if (s.Length <= 2) return s;
        var r = "";
        for (var i = 0; i < s.Length; i++)
        {
            var c = s.Substring(i, 1);
            if (separerNumeriqueAlpha && EstNumerique(Droite(r)) != EstNumerique(c) && !EstSeparateur(Droite(r)) && !EstSeparateur(c) && r.Length > 0)
                r += " " + c;
            else if (EstSeparateur(c) && !EstSeparateur(Droite(r))) r += " ";
            else if (!EstSeparateur(c)) r += c;
        }
        return r.TrimEnd();
    }

    /// <summary>Mots.converti (:338-460) : un nombre en toutes lettres, chaque mot suivi d'un blanc.</summary>
    internal static string EnLettres(int chiffre)
    {
        string[] centaines = ["", "cent ", "deux cent", "trois cent", "quatre cent", "cinq cent", "six cent", "sept cent", "huit cent", "neuf cent"];
        string[] unites = ["", "un ", "deux ", "trois ", "quatre ", "cinq ", "six ", "sept ", "huit ", "neuf "];
        string[] dixUnites = ["dix ", "onze ", "douze ", "treize ", "quatorze ", "quinze ", "seize ", "dix-sept ", "dix-huit ", "dix-neuf "];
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
                else if (centaine > 1) lettre += centaines[centaine] + (dizaine == 0 && unite == 0 ? "s " : " ");
                var dix = dizaine is 1 or 7 or 9;
                lettre += dizaine switch
                {
                    2 => "vingt ", 3 => "trente ", 4 => "quarante ", 5 => "cinquante ", 6 or 7 => "soixante ", 8 or 9 => "quatre-vingt ", _ => "",
                };
                lettre += dix ? dixUnites[unite] : unites[unite];
                lettre += i switch
                {
                    1000000000 => y > 1 ? "milliards " : "milliard ",
                    1000000 => y > 1 ? "millions " : "million ",
                    1000 => "mille ",
                    _ => "",
                };
            }
            reste -= y * i;
        }
        return lettre.Length == 0 ? "zero" : lettre;
    }

    /// <summary>Mots.isArticle (:771-776) : un mot vide de sens (la liste des inutiles), ou une lettre seule.</summary>
    private static bool EstArticle(string mot)
        => ListeInutiles.Contains("_" + mot.Trim() + "_", StringComparison.Ordinal) || (mot.Length == 1 && !EstNumerique(mot));

    /// <summary>La collection des mots d'un calcul (Mots.listeMot), et le traitement de chaque type (AjouterChaine, AnalyseChaine,
    /// AjouterMot).</summary>
    internal sealed class Collection
    {
        public List<Mot> Mots { get; } = [];

        /// <summary>RigMotsDirecteurPCInst.ExtraireMotDirecteur (:31-44) puis Mots.AjouterChaine (:62-190).</summary>
        private void Extraire(string? chaine, TypeMots type, string? idPartie = null)
        {
            if (chaine is { Length: >= 11 } && chaine[..10] == "La société") chaine = chaine[10..].Trim();
            chaine ??= "";
            if (chaine.Length == 0) return;
            // (separer chiffres et lettres, en toutes lettres, sigle, standardiser, date) de chaque type (AjouterChaine).
            var (separer, lettres, date) = type switch
            {
                TypeMots.NomDemandeur or TypeMots.NomDefendeur or TypeMots.NomIntervenant or TypeMots.Juge or TypeMots.NomJugeRapporteur => (true, true, false),
                TypeMots.AdresseDemandeur or TypeMots.AdresseDefendeur => (true, false, false),
                TypeMots.DateAudience or TypeMots.DateDecision => (false, false, true),
                _ => (false, false, false),
            };
            if (type == TypeMots.NomInstance) chaine = chaine.Replace("#", "", StringComparison.Ordinal);
            var parPartie = type is TypeMots.NomDemandeur or TypeMots.NomDefendeur or TypeMots.NomIntervenant ? idPartie : null;
            Analyser(chaine, separer, lettres, type, date, parPartie);
        }

        /// <summary>Mots.AnalyseChaine (:193-262) : toujours avec detection de sigle et standardisation pour les types de l'instance.</summary>
        private void Analyser(string chaine, bool separer, bool lettres, TypeMots type, bool date, string? idPartie)
        {
            var total = chaine;
            if (date)
            {
                Ajouter(chaine, type, idPartie);
                return;
            }
            chaine = Standardiser(chaine);
            if (chaine.Length == 0) return;
            chaine = PlacerSeparateur(chaine, separer) + " ";
            Mot? dernier = null;
            while (chaine.Length > 0)
            {
                var pos = chaine.IndexOf(' ', StringComparison.Ordinal);
                var courant = chaine[..pos];
                chaine = chaine[(pos + 1)..];
                if (lettres && EstNumerique(courant) && int.TryParse(courant, NumberStyles.Integer, CultureInfo.InvariantCulture, out var nombre) && nombre != 0)
                {
                    chaine = EnLettres(nombre) + " " + chaine;
                    pos = chaine.IndexOf(' ', StringComparison.Ordinal);
                    courant = chaine[..pos];
                    chaine = chaine[(pos + 1)..];
                }
                // Detection de sigle (toujours demandee ici) : un mot vide ne s'ajoute pas (strSigle ne recoit que des vides).
                if (courant.Length >= 1) dernier = Ajouter(courant, type, idPartie);
            }
            // « Standardiser(objMot.chaine) == Standardiser(strTotal) » : la chaine d'un seul mot est indispensable (meme un article).
            if (dernier is not null && Standardiser(dernier.Chaine) == Standardiser(total)) dernier.Indispensable = true;
        }

        /// <summary>Mots.AjouterMot (:462-760) : le code du type ; indispensable d'office pour un numero ou une date, sinon hors articles.</summary>
        private Mot? Ajouter(string chaine, TypeMots type, string? idPartie)
        {
            if (chaine.Length == 0) return null;
            var (code, toujours) = type switch
            {
                TypeMots.NumRole => ("NR", true), TypeMots.NomInstance => ("NI", false), TypeMots.NomDemandeur => ("MN", false),
                TypeMots.AdresseDemandeur => ("MA", false), TypeMots.NomDefendeur => ("FN", false), TypeMots.AdresseDefendeur => ("FA", false),
                TypeMots.NomIntervenant => ("MI", false), TypeMots.NomMandataireDem => ("MM", false), TypeMots.SirenDemandeur => ("MS", false),
                TypeMots.NomMandataireDef => ("MF", false), TypeMots.SirenDefendeur => ("FS", false), TypeMots.DateAudience => ("DA", true),
                TypeMots.DateDecision => ("DD", true), TypeMots.NomJugeRapporteur => ("JG", false), TypeMots.Juge => ("JU", false),
                _ => throw new ArgumentOutOfRangeException(nameof(type)),
            };
            var mot = new Mot(chaine, code, toujours || !EstArticle(chaine), idPartie);
            Mots.Add(mot);
            return mot;
        }

        /// <summary>RigMotsDirecteurPCInst.UneSeuleChaine (:65-102) : les mots d'un type (et d'une partie) mis bout a bout, a partir de
        /// chacun ; tous indispensables, ajoutes apres.</summary>
        private void UneSeuleChaine(string codeType, string? idPartie = null)
        {
            string? designation = null;
            var nouveaux = new List<Mot>();
            for (var i = 0; i < Mots.Count; i++)
            {
                if (Mots[i].CodeType != codeType) continue;
                if (string.IsNullOrEmpty(idPartie)) idPartie = Mots[i].IdPartie;
                if (idPartie == Mots[i].IdPartie)
                {
                    designation += Mots[i].Chaine;
                    nouveaux.Add(new Mot(designation!, codeType, true, null));
                    var chaine = "";
                    for (var j = i; j < Mots.Count; j++)
                        if (Mots[j].CodeType == codeType && idPartie == Mots[j].IdPartie)
                        {
                            chaine += Mots[j].Chaine;
                            nouveaux.Add(new Mot(chaine, codeType, true, null));
                        }
                }
                else designation = "";
            }
            Mots.AddRange(nouveaux);
        }

        /// <summary>Instance.GenererMotDirecteur (:5489-5559), sur ce que <see cref="Lire"/> a lu.</summary>
        internal void Generer(Lue l)
        {
            Extraire(l.NumRole, TypeMots.NumRole);
            Extraire(string.IsNullOrEmpty(l.NomCourant) ? null : l.NomCourant.Replace(".", "-", StringComparison.Ordinal), TypeMots.NomInstance);
            UneSeuleChaine("NI");
            foreach (var p in l.Parties)
            {
                var designation = p.Designation.Replace(".", "-", StringComparison.Ordinal);
                switch (p.Qualite)
                {
                    case 'D':
                        Extraire(designation, TypeMots.NomDemandeur, p.Id);
                        UneSeuleChaine("MN", p.Id);
                        Extraire(p.Adresse, TypeMots.AdresseDemandeur);
                        Extraire(p.Mandataire, TypeMots.NomMandataireDem);
                        Extraire(p.Siren, TypeMots.SirenDemandeur);
                        break;
                    case 'F':
                        Extraire(designation, TypeMots.NomDefendeur, p.Id);
                        UneSeuleChaine("FN", p.Id);
                        Extraire(p.Adresse, TypeMots.AdresseDefendeur);
                        Extraire(p.Mandataire, TypeMots.NomMandataireDef);
                        Extraire(l.Juge, TypeMots.Juge);
                        Extraire(p.Siren, TypeMots.SirenDefendeur);
                        break;
                    case 'I':
                        Extraire(designation, TypeMots.NomIntervenant, p.Id);
                        UneSeuleChaine("MI", p.Id);
                        Extraire(l.Juge, TypeMots.Juge);
                        Extraire(p.Siren, TypeMots.SirenDefendeur);
                        break;
                }
            }
            if (l.DerniereAudience is { } da) Extraire(da.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), TypeMots.DateAudience);
            if (l.DateDecision is { } dd) Extraire(dd.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), TypeMots.DateDecision);
            if (l.DecisionLue) Extraire(l.JugeDecision, TypeMots.NomJugeRapporteur);
        }

        /// <summary>La chaine enregistree (EnregistrerMotDirecteur, :5388-5419) : les mots indispensables « <code><mot> », sans doublon,
        /// apres ceux de <paramref name="existants"/> ; la date DA a part.</summary>
        internal (string Mots, DateTime? DateAudience) Chaine(string? existants)
        {
            var md = existants is null ? "" : existants + " ";
            string? dateAudience = null;
            foreach (var m in Mots)
            {
                if (m.CodeType == "DA") { dateAudience = m.Chaine; continue; }
                if (m.Indispensable && !md.Contains(m.CodeType + m.Chaine + " ", StringComparison.Ordinal)) md += m.CodeType + m.Chaine + " ";
            }
            return (md.Trim(), dateAudience is null ? null : DateTime.ParseExact(dateAudience, "dd/MM/yyyy", CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Une partie de l'instance, et ce que RecupererChamp en lit (adresse, nom du mandataire).</summary>
    internal sealed record PartieLue(string Id, char Qualite, string Designation, string? Siren, string? Adresse, string? Mandataire);

    /// <summary>Ce que GenererMotDirecteur lit de l'instance.</summary>
    internal sealed record Lue(string? NumRole, string? NomCourant, string? Juge, IReadOnlyList<PartieLue> Parties, DateTime? DerniereAudience,
                               bool DecisionLue, DateTime? DateDecision, string? JugeDecision, IReadOnlyList<(DateTime Date, string? Chambre)> Audiences);

    /// <summary>Ce qu'un calcul a enregistre : la chaine des mots, et s'il a cree l'enregistrement.</summary>
    internal sealed record Enregistres(int Id, string Mots, bool Cree);

    /// <summary>Lit l'instance <paramref name="idInstance"/> (role, nom courant, juge, parties, appels, derniere decision) dans la base.</summary>
    internal static async Task<Lue?> LireAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        var colIns = await RelancesRsurv.ColonnesAsync(geste, "v2.INSTANCE", ct);
        string Col(HashSet<string> cols, string c, string type = "varchar(255)") => cols.Contains(c) ? c : $"CAST(NULL AS {type}) AS {c}";
        string? role, nom;
        int? idJuge;
        await using (var r = await geste.LireAsync($"""
            SELECT INSTN_NUM_ROLE, {Col(colIns, "INSTN_NOM_COURANT")}, {Col(colIns, "INSTN_ID_JUG", "int")}
            FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", idInstance)))
        {
            if (!await r.ReadAsync(ct)) return null;
            role = r["INSTN_NUM_ROLE"] as string;
            nom = r["INSTN_NOM_COURANT"] as string;
            idJuge = r["INSTN_ID_JUG"] is DBNull ? null : Convert.ToInt32(r["INSTN_ID_JUG"], CultureInfo.InvariantCulture);
        }
        var juge = await NomJugeAsync(geste, idJuge, ct);

        var colPrt = await RelancesRsurv.ColonnesAsync(geste, "v2.PARTIE", ct);
        var brutes = new List<(int Id, string Qualite, string Designation, string? Siren, int? Adresse, int? Mandataire)>();
        await using (var r = await geste.LireAsync($"""
            SELECT PRT_ID_PRT, PRT_QUALIF_PARTIE, {Col(colPrt, "PRT_DESIGNATION")}, {Col(colPrt, "PRT_SIREN")},
                   {Col(colPrt, "PRT_ID_ADRBS", "int")}, {Col(colPrt, "PRT_ID_MNDTR_POS", "int")}
            FROM v2.PARTIE WHERE PRT_ID_INSTN = @i ORDER BY {(colPrt.Contains("PRT_NUM_ORDRE") ? "PRT_NUM_ORDRE, " : "")}PRT_ID_PRT
            """, ct, new SqlParameter("@i", idInstance)))
            while (await r.ReadAsync(ct))
                brutes.Add((Convert.ToInt32(r["PRT_ID_PRT"], CultureInfo.InvariantCulture), FormeLigne.Texte(r, "PRT_QUALIF_PARTIE"),
                            FormeLigne.Texte(r, "PRT_DESIGNATION"), r["PRT_SIREN"] as string,
                            r["PRT_ID_ADRBS"] is DBNull ? null : Convert.ToInt32(r["PRT_ID_ADRBS"], CultureInfo.InvariantCulture),
                            r["PRT_ID_MNDTR_POS"] is DBNull ? null : Convert.ToInt32(r["PRT_ID_MNDTR_POS"], CultureInfo.InvariantCulture)));
        var parties = new List<PartieLue>();
        foreach (var b in brutes)
        {
            if (b.Qualite.Length == 0 || b.Qualite[0] is not ('D' or 'F' or 'I')) continue;
            parties.Add(new PartieLue(b.Id.ToString(CultureInfo.InvariantCulture), b.Qualite[0], b.Designation, b.Siren,
                                      await AdresseAsync(geste, b.Adresse, ct), await NomMandataireAsync(geste, b.Mandataire, ct)));
        }

        // Les appels a l'audience (ListeAppelAffaire) : la derniere date (DA) et les dates d'audience a reecrire.
        var audiences = new List<(DateTime Date, string? Chambre)>();
        if (await TableAsync(geste, "v2.APPEL_AFFAIRE", ct) && await TableAsync(geste, "v2.AUDIENCE_CABINET", ct))
        {
            var colAud = await RelancesRsurv.ColonnesAsync(geste, "v2.AUDIENCE_CABINET", ct);
            await using var r = await geste.LireAsync($"""
                SELECT a.AUDNC_DATE, {Col(colAud, "AUDNC_CHAMBRE")}, {Col(colAud, "AUDNC_CODE_CABINET")}
                FROM v2.APPEL_AFFAIRE AS p JOIN v2.AUDIENCE_CABINET AS a ON a.AUDNC_ID_ADNC = p.APPAF_ID_ADNC
                WHERE p.APPAF_ID_INSTN = @i ORDER BY p.APPAF_ID_APPAF
                """, ct, new SqlParameter("@i", idInstance));
            while (await r.ReadAsync(ct))
                if (r["AUDNC_DATE"] is DateTime d)
                    audiences.Add((d, (r["AUDNC_CHAMBRE"] as string) ?? (r["AUDNC_CODE_CABINET"] as string)));
        }

        // La derniere decision (« order by dcjdc_num_ordre desc », :5543).
        var decisionLue = false;
        DateTime? dateDecision = null;
        int? idJugeDecision = null;
        if (await TableAsync(geste, "v2.DECISION_JUDICIAIRE", ct))
        {
            var colDj = await RelancesRsurv.ColonnesAsync(geste, "v2.DECISION_JUDICIAIRE", ct);
            await using var r = await geste.LireAsync($"""
                SELECT TOP (1) {Col(colDj, "DCJDC_DATE", "datetime")}, {Col(colDj, "DCJDC_DATE_PREVUE", "datetime")}, {Col(colDj, "DCJDC_ID_JUG", "int")}
                FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i
                ORDER BY {(colDj.Contains("DCJDC_NUM_ORDRE") ? "DCJDC_NUM_ORDRE DESC, " : "")}DCJDC_ID_DCJDC DESC
                """, ct, new SqlParameter("@i", idInstance));
            if (await r.ReadAsync(ct))
            {
                decisionLue = true;
                dateDecision = r["DCJDC_DATE"] as DateTime? ?? r["DCJDC_DATE_PREVUE"] as DateTime?;
                idJugeDecision = r["DCJDC_ID_JUG"] is DBNull ? null : Convert.ToInt32(r["DCJDC_ID_JUG"], CultureInfo.InvariantCulture);
            }
        }
        return new Lue(role, nom, juge, parties, audiences.Count == 0 ? null : audiences.Max(a => a.Date), decisionLue, dateDecision,
                       await NomJugeAsync(geste, idJugeDecision, ct), audiences);
    }

    /// <summary>
    /// Calcule et enregistre les mots directeurs de l'instance <paramref name="idInstance"/> (GenererMotDirecteur puis
    /// EnregistrerMotDirecteur), dans la transaction du geste. Null : la base n'a pas la table des mots directeurs, ou aucun mot.
    /// </summary>
    internal static async Task<Enregistres?> GenererAsync(GesteEnCours geste, int idInstance, CancellationToken ct)
    {
        if (!await TableAsync(geste, "v2.RIG_MOTS_DIRECTEUR_PCINST", ct)) return null;
        var lue = await LireAsync(geste, idInstance, ct);
        if (lue is null) return null;
        var mots = new Collection();
        mots.Generer(lue);
        if (mots.Mots.Count == 0) return null;

        var colMd = await RelancesRsurv.ColonnesAsync(geste, "v2.RIG_MOTS_DIRECTEUR_PCINST", ct);
        int? existant = null;
        string? existants = null;
        await using (var r = await geste.LireAsync("SELECT TOP (1) MDPCI_ID_MDPCI, MDPCI_MOTS FROM v2.RIG_MOTS_DIRECTEUR_PCINST WHERE MDPCI_ID_INSTN = @i ORDER BY MDPCI_ID_MDPCI",
                                                   ct, new SqlParameter("@i", idInstance)))
            if (await r.ReadAsync(ct))
            {
                existant = Convert.ToInt32(r["MDPCI_ID_MDPCI"], CultureInfo.InvariantCulture);
                existants = r["MDPCI_MOTS"] as string ?? "";
            }
        var (chaine, dateAudience) = mots.Chaine(existants);
        int id;
        if (existant is { } e)
        {
            id = e;
            var dateAud = dateAudience is not null && colMd.Contains("MDPCI_DATE_AUD") ? ", MDPCI_DATE_AUD = @da" : "";
            await geste.EcrireAsync($"UPDATE v2.RIG_MOTS_DIRECTEUR_PCINST SET MDPCI_MOTS = @m{dateAud} WHERE MDPCI_ID_MDPCI = @id", ct,
                new SqlParameter("@m", chaine), new SqlParameter("@da", (object?)dateAudience ?? DBNull.Value), new SqlParameter("@id", id));
            if (await TableAsync(geste, "v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE", ct))
                await geste.EcrireAsync("DELETE FROM v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE WHERE MDAUD_ID_MDPCI = @id", ct, new SqlParameter("@id", id));
        }
        else
        {
            var valeurs = new Dictionary<string, object?> { ["MDPCI_ID_INSTN"] = idInstance, ["MDPCI_MOTS"] = chaine };
            if (dateAudience is not null && colMd.Contains("MDPCI_DATE_AUD")) valeurs["MDPCI_DATE_AUD"] = dateAudience;
            id = await geste.InsererAsync("v2.RIG_MOTS_DIRECTEUR_PCINST", "MDPCI_ID_MDPCI", valeurs, ct);
        }
        // Les dates d'audience des appels (RigMotsDirecteurDateAudience, :5434-5444 / :5459-5470) : la chambre, sinon le cabinet.
        if (lue.Audiences.Count > 0 && await TableAsync(geste, "v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE", ct))
        {
            // Les colonnes que la table porte (une base de banc peut n'en avoir qu'une partie ; RIG_DEV les a toutes).
            var colAud = await RelancesRsurv.ColonnesAsync(geste, "v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE", ct);
            foreach (var (date, chambre) in lue.Audiences)
                await geste.InsererAsync("v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE", "MDAUD_ID_MDAUD",
                    new Dictionary<string, object?> { ["MDAUD_ID_MDPCI"] = id, ["MDAUD_DATE_AUDIENCE"] = date, ["MDAUD_CHAMBRE"] = chambre }
                        .Where(v => colAud.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value), ct);
        }
        return new Enregistres(id, chaine, existant is null);
    }

    private static async Task<bool> TableAsync(GesteEnCours geste, string table, CancellationToken ct)
        => await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(@t)", ct, new SqlParameter("@t", table)) is not (null or DBNull);

    /// <summary>RecupererChamp d'un juge (Juge.JUG_NOM) ; null sans juge ou sans nom.</summary>
    private static async Task<string?> NomJugeAsync(GesteEnCours geste, int? id, CancellationToken ct)
        => id is null || !await TableAsync(geste, "v2.JUGE", ct) ? null
         : await RelancesRsurv.Scalaire(geste, "SELECT JUG_NOM FROM v2.JUGE WHERE JUG_ID_JUG = @i", ct, new SqlParameter("@i", id)) is string { Length: > 0 } s ? s : null;

    /// <summary>RecupererChamp d'un mandataire (Mandataire.MNDTR_NOM) ; null sans mandataire ou sans nom.</summary>
    private static async Task<string?> NomMandataireAsync(GesteEnCours geste, int? id, CancellationToken ct)
        => id is null || !await TableAsync(geste, "v2.MANDATAIRE", ct) ? null
         : await RelancesRsurv.Scalaire(geste, "SELECT MNDTR_NOM FROM v2.MANDATAIRE WHERE MNDTR_ID_MNDTR = @i", ct, new SqlParameter("@i", id)) is string { Length: > 0 } s ? s : null;

    /// <summary>RecupererChamp d'une adresse (:124-132) : n° de voie, complement, type, nom de voie, code postal, localite, chacun suivi
    /// d'un blanc s'il est renseigne. Dans la base V3, ADRESSE_BASE est la fiche rec.Adresse (Recopie/FichesV3.cs:90-91 : NumeroVoie,
    /// ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite).</summary>
    private static async Task<string?> AdresseAsync(GesteEnCours geste, int? id, CancellationToken ct)
    {
        if (id is null || !await TableAsync(geste, "rec.Adresse", ct)) return null;
        var col = await RelancesRsurv.ColonnesAsync(geste, "rec.Adresse", ct);
        string[] champs = ["NumeroVoie", "ComplementNumero", "TypeVoie", "NomVoie", "CodePostal", "Localite"];
        await using var r = await geste.LireAsync($"SELECT {string.Join(", ", champs.Select(c => col.Contains(c) ? $"CONVERT(nvarchar(255), {c}) AS {c}" : $"CAST(NULL AS nvarchar(255)) AS {c}"))} FROM rec.Adresse WHERE Id = @i",
                                                  ct, new SqlParameter("@i", id));
        if (!await r.ReadAsync(ct)) return null;
        return string.Concat(champs.Select(c => r[c] is string { Length: > 0 } v ? v + " " : ""));
    }
}
