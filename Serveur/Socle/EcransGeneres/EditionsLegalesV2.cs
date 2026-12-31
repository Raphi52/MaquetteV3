using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'IMPRESSION LEGALE D'UNE DECISION : la minute, puis les lettres d'envoi, grosses, copies et expeditions de ses destinataires (lot 21 du plan-9ec7f16d,
/// 23/12/2026). Commune a « Impression légale » (EcrivainImpressionLegale) et « Publicités en attente » (EcrivainPublicitesEnAttente).
///
/// SOURCE (ancien RIG) : Outils\DLL\RigReda\Public\DocumentREDA.cs, _TraiterImpressionLégale (:1877-2120) et ses demandes d'edition
/// (CreerDemandeEditionDecision :2122-2230, CreerDemandeEditionNotification :2309-2440) ; les destinataires : DestinataireREDA.cs (ChargerDestinatairesParDefaut :730-822,
/// ControlEditionMandataire :825-885) et DestinatairePlus.cs:198-215 (tous ceux de l'instance). Dans l'ordre :
///   1. LA MINUTE (Editions\MinutesAudience.DemandeMinuteAsync) ;
///   2. les editions SUPPLEMENTAIRES du greffe : le nombre ecrit dans les supplements de la decision (« 1;DIR » : une) ;
///   3. par destinataire, sa lettre d'envoi (JGTL), sa grosse (JGTG, sauf decision valant vente), sa copie (JGTC), son expedition (JGTE) : les parties, leurs mandataires
///      et les destinataires divers selon leur edition (LecteurDestinatairesRedaction), un mandataire de plusieurs parties une seule fois ; puis ceux de l'instance que
///      les supplements nomment (« ADJ;MDJ;PROC », leur code sans « INST_ ») ;
///   4. sans aucune copie, une copie gardee mais non imprimee (« Toujours générer au moins une copie », :2046-2085).
/// Au coffre et non imprimee quand le greffe et le destinataire en ont un (HasCoffreFort, RigGreffe.cs:2154 : le reglage COFFRE_FORT_DATE_APPLICATION).
///
/// MESURE sur les demandes EPENATTENTE de RIG_DEV du 24/03/2026 (7029612, 7029569, 7029556, 7029549, 7029538, 7029537) : memes editions, memes destinataires, meme papier,
/// memes numeros. Deux constats qui priment sur le code source lu : aucune lettre d'envoi pour un destinataire venu des supplements (« L » de DestinataireREDA.cs:807), et
/// un papier NORMAL sur toute edition non imprimee. Rien n'est envoye ni imprime : ce sont des demandes d'edition, que « Visualiser » fait assembler par le Word du poste.
/// </summary>
internal static class EditionsLegalesV2
{
    /// <summary>Ce qui a ete pose : <paramref name="Posees"/> editions dont <paramref name="Imprimees"/> a imprimer, <paramref name="AuCoffre"/> au coffre.</summary>
    internal sealed record Bilan(int Posees, int Imprimees, int AuCoffre)
    {
        public static Bilan operator +(Bilan a, Bilan b) => new(a.Posees + b.Posees, a.Imprimees + b.Imprimees, a.AuCoffre + b.AuCoffre);

        /// <summary>« 7 éditions au tableau (minute, grosses, copies, expéditions, lettres), 3 à imprimer, 2 au coffre ».</summary>
        public string Phrase => $"{Posees} édition{(Posees > 1 ? "s" : "")} légale{(Posees > 1 ? "s" : "")} au tableau des éditions, {Imprimees} à imprimer"
                                + (AuCoffre == 0 ? "" : $", {AuCoffre} au coffre");
    }

    /// <summary>Un seul document (<paramref name="Lettre"/> : G, C ou E) pour les destinataires <paramref name="Cles"/> (<see cref="CleChoix"/>), au lieu de l'impression legale entiere :
    /// « Première Grosse », « Grosse supplémentaire », « Copie », « Expédition » de la Redaction (OPE_REDA_4 et 5, LancerTableauEdition) ; <paramref name="AvecLettre"/> : leur
    /// lettre d'envoi (GenererLettreEnvoi).</summary>
    internal sealed record Choix(char Lettre, IReadOnlyList<string> Cles, bool AvecLettre);

    /// <summary>Un destinataire de l'instance, tel que l'ecran le renvoie : son code et sa valeur.</summary>
    internal static string CleChoix(EditionsEvenementV2.Destinataire e) => $"{e.Code}/{e.Valeur}";

    /// <summary>La nature du depot d'une grosse demandee seule : « COURRIER » (RIG_DEV, 48 grosses sur 48 au coffre depuis 2025), jamais celle de la decision.</summary>
    private const string CoffreDeLaGrosse = "COURRIER";

    /// <summary>La marque d'un destinataire ajoute par l'agent au tableau des editions (TreeViewDestinataire.cs:1005 et :1876) : toutes les grosses au coffre la portent (48 sur 48).</summary>
    private const string AjouteParLAgent = "ADRESSE_POSTALE_DESTINATAIRE=\"\" ";

    /// <summary>Une edition d'un destinataire : la lettre G, C, E ou L de RIG v2.</summary>
    private sealed record Sorte(string TypeDocument, string Nom, string CleReda, string Reglage);

    private static readonly Dictionary<char, Sorte> Sortes = new()
    {
        ['L'] = new("JGTL", "Lettre d'envoi", "Notification", ""), ['G'] = new("JGTG", "GROSSE", "Grosse", "REDA_TYPE_PAPIER_GROSSE"),
        ['C'] = new("JGTC", "COPIE", "Copie", "REDA_TYPE_PAPIER_COPIE"), ['E'] = new("JGTE", "EXPEDITION", "Expedition", "REDA_TYPE_PAPIER_EXPEDITION"),
    };

    /// <summary>Pose les editions legales de la decision <paramref name="idDecision"/> sur la demande <paramref name="idDemande"/>.
    /// <paramref name="avecEvenements"/> : la demande porte deja les editions de ses evenements, a accorder (OPE_LIST_EVE_PRO_EN_ATTENTE.cs:1305-1382).</summary>
    internal static async Task<Bilan> PoserAsync(GesteEnCours geste, int idDemande, string numeroDemande, int idDecision, bool avecEvenements, CancellationToken ct,
                                                 Choix? choix = null)
    {
        var bilan = new Bilan(0, 0, 0);
        var minute = await Editions.MinutesAudience.DemandeMinuteAsync(geste.Base, geste.Transaction, idDecision, ct);
        if (await DecisionAsync(geste, idDecision, ct) is not { } d) return bilan;
        // « Publicités en attente » garde aussi la minute non imprimee (3 055 depuis 2025 dans RIG_DEV) : elle decoupe ses editions par destinataire
        // (OPE_LIST_EVE_PRO_EN_ATTENTE.cs:1296-1299), ce qui remet NE_PAS_GENERER a 0 (DemandeEdition.cs:2637).
        if (choix is null && (minute.Garder || avecEvenements))
        {
            await EcrireAsync(new EditionsEvenementV2.Destinataire(), minute.Libelle, "Minute", minute.Imprimer, minute.Colonnes, null);
            bilan += new Bilan(1, minute.Imprimer ? 1 : 0, 0);
        }

        var reglages = await ReglagesAsync(geste, ct);
        var coffre = reglages.ContainsKey("COFFRE_FORT_DATE_APPLICATION");
        var (nbG, codesG) = Supplement(d.SupplementGrosse, d.Acteurs);
        var (nbC, codesC) = Supplement(d.SupplementCopie, d.Acteurs);
        var (nbE, codesE) = Supplement(d.SupplementExpedition, d.Acteurs);

        // Les editions du greffe (« Interne »), puis chaque destinataire.
        var copies = 0;
        if (choix is not null)
        {
            foreach (var qui in d.Acteurs.Where(a => choix.Cles.Contains(CleChoix(a))).DistinctBy(CleChoix))
            {
                if (choix.AvecLettre) await PoserUneAsync(qui, 'L', 1, true);
                await PoserUneAsync(qui, choix.Lettre, 1, true);
            }
            // Une grosse s'annote sur la decision : une copie a jour, non imprimee (GenererCopieAnnotation, OPE_REDA_5:466-486).
            if (choix.Lettre == 'G') await PoserUneAsync(new(), 'C', 1, false);
            return bilan;
        }
        foreach (var (lettre, nombre) in new[] { ('G', nbG), ('C', nbC), ('E', nbE) }) if (nombre > 0) await PoserUneAsync(new(), lettre, nombre, true);
        var faits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (qui, edition) in await PartiesAsync(geste, idDecision, d.Acteurs, ct))
        {
            faits.Add(Cle(qui));
            foreach (var lettre in "LGCE".Where(edition.Contains)) await PoserUneAsync(qui, lettre, 1, true);
        }
        // Un destinataire deja enregistre sur la decision (DESTINATAIRE_DIVERS : la grille y range ceux des supplements) n'est pas ajoute une seconde fois,
        // meme sans edition (« X ») : sa cle est sa designation (DestinataireREDA.cs:798, :236-251).
        var enregistres = await EnregistresAsync(geste, idDecision, ct);
        foreach (var qui in d.Acteurs)
        {
            if (enregistres.Contains(qui.Libelle)) continue;
            var code = qui.Code.Replace("INST_", "", StringComparison.Ordinal);
            var edition = string.Concat(new[] { ('G', codesG), ('C', codesC), ('E', codesE) }.Where(s => s.Item2.Contains(code)).Select(s => s.Item1));
            if (edition.Length == 0 || !faits.Add(Cle(qui))) continue;
            foreach (var lettre in edition) await PoserUneAsync(qui, lettre, 1, true);
        }
        if (copies == 0) await PoserUneAsync(new(), 'C', 1, false);
        if (avecEvenements) await AccorderAsync(geste, idDemande, coffre, ct);
        return bilan;

        async Task PoserUneAsync(EditionsEvenementV2.Destinataire qui, char lettre, int exemplaires, bool imprimer)
        {
            if (lettre == 'G' && d.ValantVente) return;
            if (lettre == 'C') copies++;
            var s = Sortes[lettre];
            var auCoffre = lettre != 'L' && coffre && qui.NomCoffre.Length > 0;
            var imprimee = imprimer && !auCoffre;
            var papier = lettre == 'L' || !imprimee ? "NORMAL" : reglages.GetValueOrDefault(s.Reglage) is { Length: > 0 } p ? p : "NORMAL";
            await EcrireAsync(qui, $"{d.Role} {s.Nom}", s.CleReda, imprimee, new Dictionary<string, object?>
            {
                ["DMNED_TYPE_DOCUMENT"] = s.TypeDocument, ["DMNED_READ_ONLY"] = lettre != 'L', ["DMNED_TYPE_PAPIER"] = papier,
                ["DMNED_TYPE_GENERATION"] = lettre == 'L' ? "REDA_LETTRE" : "REDA_EDITION",
                ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)(lettre == 'L' && int.TryParse(reglages.GetValueOrDefault("REDA_NB_LETTRE_ENVOI"), out var nb) ? nb : exemplaires),
                ["DMNED_RECTO_VERSO"] = papier == "SECURISE" || reglages.GetValueOrDefault("REDA_RECTO_VERSO") == "1",
                ["DMNED_AGRAFAGE"] = reglages.GetValueOrDefault("REDA_AGRAFAGE") == "1", ["DMNED_IMPRIMANTE"] = minute.Imprimante,
                ["DMNED_TRIBUNAL_DIGITAL_NATURE_DOC"] = d.NatureTribunalDigital,
            }, !auCoffre ? null : choix?.Lettre == 'G' ? CoffreDeLaGrosse : d.TypeCoffre, auCoffre);
            bilan += new Bilan(1, imprimee ? 1 : 0, auCoffre ? 1 : 0);
        }

        async Task EcrireAsync(EditionsEvenementV2.Destinataire qui, string libelle, string cle, bool imprimee, IReadOnlyDictionary<string, object?> colonnes, string? typeCoffre,
                               bool auCoffre = false)
        {
            qui = qui.Copie();
            qui.ParDefaut = "1";
            var e = new EditionsEvenementV2.Edition { LibelleImpose = libelle, Cible = qui, Impression = imprimee, Coffre = auCoffre, LibelleSource = d.Type };
            e.Parametres["CODE_ENTITE_SOURCE"] = "DECISION_JUD";
            e.Parametres["VALEUR_ENTITE_SOURCE"] = idDecision.ToString(CultureInfo.InvariantCulture);
            foreach (var (colonne, valeur) in colonnes) e.Colonnes[colonne] = valeur;
            if (!imprimee) e.Colonnes["DMNED_TYPE_PAPIER"] = "NORMAL";
            e.Colonnes["DMNED_CODE_CFECP"] = typeCoffre;
            e.Colonnes["DMNED_GROUPAGE_AUTOMATIQUE"] = true;
            e.Colonnes["DMNED_PARAMETRE_GENERATION"] = $"<PARAMETRES {(typeCoffre == CoffreDeLaGrosse ? AjouteParLAgent : "")}LISTE_ENTITE_DESTINATION=\"\" NE_PAS_GENERER=\"0\" NUM_DEMANDE=\"{numeroDemande}\" REDA_KEY=\"{cle}\" />";
            await EditionsEvenementV2.EcrireParDestinataireAsync(geste, idDemande, numeroDemande, $"{d.Role} {d.Repertoire}".Trim(), e, ct);
        }
    }

    private static string Cle(EditionsEvenementV2.Destinataire e) => $"{e.Libelle}\n{e.Adresse}";

    /// <summary>
    /// Les editions des evenements de la demande et les editions legales du MEME destinataire, accordees (OPE_LIST_EVE_PRO_EN_ATTENTE.cs:1305-1382) : au coffre toutes deux
    /// avec le code de depot de la decision ; par courriel toutes deux quand celle de l'evenement l'est (sauf la lettre d'envoi) ; la lettre d'envoi non imprimee quand un
    /// evenement ecrit deja a ce destinataire, retiree quand c'est une notification (NOTIF).
    /// </summary>
    private static async Task AccorderAsync(GesteEnCours geste, int idDemande, bool coffre, CancellationToken ct)
    {
        var colonnes = await EditionsV2.ColonnesAsync(geste, "v2.DEMANDE_EDITION", ct);
        // Une edition de la demande au meme destinataire que la ligne ecrite (le socle n'ecrit que « v2.DEMANDE_EDITION » nommee, sans alias).
        static string Autre(string sorte) => $"""
            FROM v2.DEMANDE_EDITION AS x WHERE x.DMNED_ID_DMND = @d AND {sorte}
              AND x.DMNED_CODE_ENTITE_DESTINATAIRE = v2.DEMANDE_EDITION.DMNED_CODE_ENTITE_DESTINATAIRE AND x.DMNED_VALEUR_ID_DESTINATAIRE = v2.DEMANDE_EDITION.DMNED_VALEUR_ID_DESTINATAIRE
            """;
        const string legale = "x.DMNED_TYPE_DOCUMENT LIKE 'JGT[GCEL]'", evenement = "ISNULL(x.DMNED_TYPE_DOCUMENT, '') NOT LIKE 'JGT_'";
        var modes = colonnes.Contains("DMNED_MODE_ENVOI") ? await EditionsEvenementV2.ModeEnvoiAsync(geste, false, null, true, false, ct) : null;
        SqlParameter Demande() => new("@d", idDemande);
        if (coffre && new[] { "DMNED_NOM_COFFRE_FORT", "DMNED_CODE_CFECP", "DMNED_ENVOI_AU_COFFRE" }.All(colonnes.Contains))
            await geste.EcrireAsync($"""
                UPDATE v2.DEMANDE_EDITION SET DMNED_ENVOI_AU_COFFRE = 1, DMNED_IMPRESSION = 0{(modes is null ? "" : ", DMNED_MODE_ENVOI = @mode")},
                       DMNED_CODE_CFECP = ISNULL(DMNED_CODE_CFECP, (SELECT TOP (1) x.DMNED_CODE_CFECP {Autre(legale)} AND x.DMNED_ENVOI_AU_COFFRE = 1))
                WHERE DMNED_ID_DMND = @d AND ISNULL(DMNED_TYPE_DOCUMENT, '') NOT LIKE 'JGT_' AND NULLIF(DMNED_NOM_COFFRE_FORT, '') IS NOT NULL
                  AND EXISTS (SELECT 1 {Autre(legale)} AND x.DMNED_ENVOI_AU_COFFRE = 1)
                """, ct, [Demande(), .. modes is null ? Array.Empty<SqlParameter>() : [new SqlParameter("@mode", modes)]]);
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE_EDITION SET DMNED_ENVOI_PAR_MAIL = 1, DMNED_IMPRESSION = (SELECT TOP (1) x.DMNED_IMPRESSION {Autre(evenement)} AND x.DMNED_ENVOI_PAR_MAIL = 1)
                   {(colonnes.Contains("DMNED_EMAIL_TYPE") ? $", DMNED_EMAIL_TYPE = (SELECT TOP (1) x.DMNED_EMAIL_TYPE {Autre(evenement)} AND x.DMNED_ENVOI_PAR_MAIL = 1)" : "")}
            WHERE DMNED_ID_DMND = @d AND DMNED_TYPE_DOCUMENT LIKE 'JGT[GCE]' AND EXISTS (SELECT 1 {Autre(evenement)} AND x.DMNED_ENVOI_PAR_MAIL = 1)
            """, ct, Demande());
        await geste.EcrireAsync($"""
            UPDATE v2.DEMANDE_EDITION SET DMNED_IMPRESSION = 0{(modes is null ? "" : ", DMNED_MODE_ENVOI = 0")}
            WHERE DMNED_ID_DMND = @d AND DMNED_TYPE_DOCUMENT = 'JGTL' AND EXISTS (SELECT 1 {Autre(evenement)})
            """, ct, Demande());
        await geste.EcrireAsync($"DELETE FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @d AND DMNED_TYPE_DOCUMENT = 'JGTL' AND EXISTS (SELECT 1 {Autre("x.DMNED_TYPE_DOCUMENT = 'NOTIF'")})", ct, Demande());
    }

    /// <summary>_NbDestiDecisionSupp (DocumentREDA.cs:1209-1236) : « 1;DIR;PROC » = une edition du greffe, et le dirigeant et le procureur ; « 1+DEM » ajoute au nombre un
    /// par destinataire de l'instance de ce code.</summary>
    internal static (int Nombre, HashSet<string> Codes) Supplement(string valeur, IReadOnlyList<EditionsEvenementV2.Destinataire> acteurs)
    {
        var nombre = 0;
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var morceau in valeur.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (morceau.Contains('+'))
                foreach (var m in morceau.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    nombre += int.TryParse(m, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? Math.Max(0, n)
                        : acteurs.Count(a => a.Code == m || a.Code == "INST_" + m);
            else if (int.TryParse(morceau, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) nombre += Math.Max(0, n);
            else codes.Add(morceau);
        return (nombre, codes);
    }

    /// <summary>Les parties, leurs mandataires et les destinataires divers, avec leur edition ; un mandataire de plusieurs parties recoit une fois l'union de ses editions
    /// (ControlEditionMandataire). La personne est celle de la liste de l'instance (code « PART_POD »...) ; un destinataire divers absent d'elle garde son nom et son adresse
    /// (CreateEntiteXMLAutreDestinataire, :2280-2291).</summary>
    private static async Task<List<(EditionsEvenementV2.Destinataire Qui, string Edition)>> PartiesAsync(GesteEnCours geste, int idDecision,
        IReadOnlyList<EditionsEvenementV2.Destinataire> acteurs, CancellationToken ct)
    {
        var resultat = new List<(EditionsEvenementV2.Destinataire Qui, string Edition)>();
        foreach (var l in await LecteurDestinatairesRedaction.DeLaDecisionAsync((s, p) => geste.LireAsync(s, ct, p), idDecision, ct))
        {
            // Les destinataires que les supplements nomment viennent de la liste complete de l'instance (PoserAsync, 3).
            if (l.Sorte == 'I' || !l.EditionCalculee.Any("GCEL".Contains)) continue;
            EditionsEvenementV2.Destinataire? qui;
            if (l.Sorte == 'D')
            {
                // Celui de l'instance qui porte son code, le seul ou celui de son nom ; sans aucun de ce code, le premier de ce nom (DocumentREDA.cs:2203-2218).
                var duCode = acteurs.Where(a => l.CodeInstitutionnel.Length > 0 && a.Code == l.CodeInstitutionnel).ToList();
                var adresse = l.Adresse.ReplaceLineEndings("|").Replace(" / ", "|", StringComparison.Ordinal);
                qui = duCode.Count == 1 ? duCode[0] : (duCode.Count == 0 ? acteurs : duCode).FirstOrDefault(a => a.Libelle == l.Nom)
                      ?? acteurs.FirstOrDefault(a => a.Libelle == l.Nom && a.Adresse == adresse) ?? new() { Libelle = l.Nom, Adresse = adresse };
            }
            else
            {
                var (q, valeur) = await PersonneAsync(geste, l.IdDestinataire, l.Sorte, ct);
                var code = l.Sorte switch { 'M' => $"PART_PO{q}", 'L' => $"PART_PL{q}", _ => $"PART_{q}" } + (l.RoleJoint is null ? "" : "J");
                qui = acteurs.FirstOrDefault(a => a.Code == code && a.Valeur == valeur) ?? acteurs.FirstOrDefault(a => a.Valeur == valeur);
                if (qui is null) continue;
                // RIG v2 prend le PREMIER destinataire de la liste qui porte ce nom (DocumentREDA.cs:2204-2207) : le debiteur d'une affaire rattachee a sa procedure
                // recoit comme « PC », avant la partie (RIG_DEV, demande 6765155 : 2025F01093).
                qui = acteurs.First(a => a.Libelle == qui.Libelle);
            }
            var rang = l.Sorte is 'M' or 'L' ? resultat.FindIndex(r => r.Qui.Valeur == qui.Valeur && r.Qui.Code.StartsWith("PART_P", StringComparison.Ordinal)) : -1;
            if (rang < 0) resultat.Add((qui, l.EditionCalculee));
            else resultat[rang] = (resultat[rang].Qui, string.Concat("LGCE".Where(c => resultat[rang].Edition.Contains(c) || l.EditionCalculee.Contains(c))));
        }
        return resultat;
    }

    /// <summary>Les designations des destinataires divers enregistres sur la decision.</summary>
    private static async Task<HashSet<string>> EnregistresAsync(GesteEnCours geste, int idDecision, CancellationToken ct)
        => [.. (await LecteurDestinatairesRedaction.DeLaDecisionAsync((s, p) => geste.LireAsync(s, ct, p), idDecision, ct)).Where(l => l.Sorte == 'D').Select(l => l.Nom)];

    /// <summary>La lettre de la qualite d'une partie et la valeur de son destinataire dans la liste de l'instance (EditionsEvenementV2.PartiesAsync).</summary>
    private static async Task<(string Qualite, string Valeur)> PersonneAsync(GesteEnCours geste, int idPartie, char sorte, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"""
            SELECT LEFT(PRT_QUALIF_PARTIE, 1) AS Q, CONVERT(varchar(40), {(sorte switch { 'M' => "PRT_ID_MNDTR_POS", 'L' => "PRT_ID_MNDTR_PLAI", _ => "PRT_NUMERO_SOURCE" })}) AS V
            FROM v2.PARTIE WHERE PRT_ID_PRT = @p
            """, ct, new SqlParameter("@p", idPartie));
        return await r.ReadAsync(ct) ? (FormeLigne.Texte(r, "Q"), FormeLigne.Texte(r, "V")) : ("", "");
    }

    private sealed record Decision(string Role, string Repertoire, string Type, string? TypeCoffre, string? NatureTribunalDigital, bool ValantVente,
                                   string SupplementGrosse, string SupplementCopie, string SupplementExpedition)
    {
        public IReadOnlyList<EditionsEvenementV2.Destinataire> Acteurs { get; init; } = [];
    }

    /// <summary>La decision, ses supplements (ceux de son document REDA, sinon de son type : DocumentREDA.cs:404-406, :546-548) et tous les destinataires de son instance.</summary>
    private static async Task<Decision?> DecisionAsync(GesteEnCours geste, int idDecision, CancellationToken ct)
    {
        var document = await EditionsV2.ColonnesAsync(geste, "v2.DOCUMENT_DOSSIER", ct);
        var decision = await EditionsV2.ColonnesAsync(geste, "v2.DECISION_JUDICIAIRE", ct);
        string C(ICollection<string> cols, string alias, string col) => cols.Contains(col) ? $"{alias}.{col}" : "CAST(NULL AS varchar(50))";
        string S(string doc, string td) => $"COALESCE({C(document, "dd", doc)}, td.{td})";
        Decision d;
        int idInstance;
        await using (var r = await geste.LireAsync($"""
            SELECT dj.DCJDC_ID_INSTN, dj.DCJDC_TYPE_DECISION, {C(decision, "dj", "DCJDC_NUM_REPERTOIRE")} AS Repertoire, i.NumeroRole AS INSTN_NUM_ROLE,
                   td.NaturePieceCoffre AS Coffre, td.NaturePieceTribunalDigital AS Nature,
                   CAST(ISNULL({(document.Contains("DCMDS_VALANT_VENTE") ? "dd.DCMDS_VALANT_VENTE" : "0")}, 0) AS bit) AS Vente,
                   {S("DCMDS_SUPPLEMENT_GROSSE", "SupplementGrosse")} AS G, {S("DCMDS_SUPPLEMENT_COPIE", "SupplementCopie")} AS C,
                   {S("DCMDS_SUPPLEMENT_EXPEDI", "SupplementExpedition")} AS E
            FROM v2.DECISION_JUDICIAIRE AS dj JOIN pcol.Instance AS i ON i.Id = dj.DCJDC_ID_INSTN
            LEFT JOIN pcol.TypeDecision AS td ON td.Code = dj.DCJDC_TYPE_DECISION
            {(document.Count == 0 ? "" : """
            OUTER APPLY (SELECT TOP (1) x.* FROM v2.DOCUMENT_DOSSIER AS x WHERE x.DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND x.DCMDS_VALEUR_ID_METIER = dj.DCJDC_ID_DCJDC
                         ORDER BY x.DCMDS_ID_DCMDS DESC) AS dd
            """)}
            WHERE dj.DCJDC_ID_DCJDC = @dj
            """, ct, new SqlParameter("@dj", idDecision)))
        {
            if (!await r.ReadAsync(ct)) return null;
            string? N(string c) => FormeLigne.Texte(r, c).Trim() is { Length: > 0 } t ? t : null;
            idInstance = Convert.ToInt32(r["DCJDC_ID_INSTN"], CultureInfo.InvariantCulture);
            d = new Decision(FormeLigne.Texte(r, "INSTN_NUM_ROLE").Trim(), N("Repertoire") ?? "", FormeLigne.Texte(r, "DCJDC_TYPE_DECISION").Trim(), N("Coffre"), N("Nature"),
                r["Vente"] is true, N("G") ?? "", N("C") ?? "", N("E") ?? "");
        }
        return d with
        {
            Acteurs = await EditionsEvenementV2.ListeAsync(geste, new EditionsEvenementV2.Instance(idInstance, d.Role, null, null, null, null),
                new EditionsEvenementV2.Acteurs(Parties: true), ct),
        };
    }

    /// <summary>Les reglages REDA et du coffre du greffe (PARAMETRAGE de RIG v2) ; un reglage sans valeur est absent.</summary>
    private static async Task<Dictionary<string, string>> ReglagesAsync(GesteEnCours geste, CancellationToken ct)
    {
        var reglages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'soc.Reglage')", ct) is null or DBNull) return reglages;
        await using var r = await geste.LireAsync("SELECT Code, Valeur FROM soc.Reglage WHERE Code LIKE 'REDA[_]%' OR Code = 'COFFRE_FORT_DATE_APPLICATION'", ct);
        while (await r.ReadAsync(ct))
            if (FormeLigne.Texte(r, "Valeur").Trim() is { Length: > 0 } v) reglages.TryAdd(FormeLigne.Texte(r, "Code").Trim(), v);
        return reglages;
    }
}
