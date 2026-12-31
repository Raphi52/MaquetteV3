using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Encaissements » (PROC_ENCAISS, écran fait main web/src/ecrans/EcranEncaissements.tsx) : le geste « Valider » d'une saisie
/// d'encaissement de RIG v2 -- l'encaissement et ses ventilations. Joué par la route POST RoutesEncaissements.Enregistrer
/// (ModuleEncaissements.cs) dans la transaction et le journal des gestes du socle (EcrivainsEcrans.JouerAsync) : écritures v2.* seulement.
/// Plan « RIG v3 complet, mesuré par le banc du parcours complet », lot 12, 28/11/2026 ; la lecture : LectureEncaissements.cs.
///
/// SOURCE (ancien RIG, D:\RigApplication\Source) :
///   - les refus de la saisie : OPE_FORM_SAISIE.DoVerifier (:298-314 ; le signe permis par le mode, :138-139 : négatif seulement pour RBT,
///     REG, PV, PROFI, positif sauf RBT ; pour un mode de type VI, la date ni avant GetDateVirementMini -- RigMetier\Facture\
///     Encaissement.cs:276-296, le dernier solde validé de CLIENT_SOLDE et le mois qui suit la dernière TVA validée de
///     PARAMETRE_FACTURATION -- ni après le jour) ; OPE_VENTILATIONS.DoVerifier (:141-154 : la somme des ventilations égale au montant,
///     leur signe celui de l'encaissement, au moins une sur l'affaire de départ, aucun client en sommeil) ;
///     GridViewEncaissementVentilations.DoVerifier (:242-256 : une affaire et un client à chaque ventilation, aucun montant nul, aucun
///     couple affaire/client en double) ; PROC_ENCAISS.DoVerifier (:123-138 : « Antédatage impossible » quand un client ventilé a un relevé
///     validé à la date de l'encaissement ou après) ; le mode, un de MODE_PAIEMENT utilisable en saisie (le combo de la saisie) ;
///   - l'écriture : PROC_ENCAISS.DoSauveBeforeEtape (:148-198) -- Encaissement.Sauve (Encaissement.cs:344-412 : la date saisie gardée,
///     ForcageDateEncaiss ; l'utilisateur ; le payeur coupé à sa longueur ; chaque ventilation à la date de l'encaissement) après
///     CreateEncaissement (:139-149 : montant, date, utilisateur, GUID), puis la demande close « Création de l'encaissement numéro
///     &lt;id&gt;, de &lt;payeur&gt;, du jj/mm/aaaa » au code ENCAISS, sur l'affaire de départ (:173-177, :190 ; DemandeClotureeV2).
/// NON REPRIS (nommés, compte rendu du lot 12) : l'arrivée que RIG v2 crée à l'ouverture de la saisie (PROC_ENCAISS.cs:81-84 :
/// ENCMT_ID_ARRV reste vide) ; la provision reprise du mode PV (ENCAISSEMENT_REPRIS) : refusée ; la
/// modification d'un encaissement existant.
/// NF525 (lot 22 du plan-0b5d53ce, 09/12/2026) : l'encaissement écrit entre dans la file FILE_TRAITEMENT, comme le pose le déclencheur
/// trg_AfterInsertEncaissement de RIG v2, que son service de certification signe (SignatureNf525V2.cs).
/// TRACE : famille « encaissement », « a cree ».
/// </summary>
public static class EcritureEncaissements
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    public const string Ecran = "Encaissements";

    /// <summary>Le code du processus de la demande écrite (Processus.MetierCodeProcessus de PROC_ENCAISS).</summary>
    public const string CodeProcessus = "ENCAISS";

    /// <summary>Les gestes écrits : tout autre type est refusé par la route (rien d'écrit).</summary>
    public static readonly IReadOnlyCollection<TypeGeste> Gestes = [TypeGeste.Creer];

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    // fix-ok: fichier neuf du lot 12 ; ses retouches suivent des causes mesurees : CS0136 (« id » deja declare, dotnet msbuild -t:Compile
    // le 28/11/2026) et PARAMETRE_FACTURATION lue seulement si sa colonne PMFCT_DATE_MISE_A_JOUR existe (table des bancs sans elle).
    private sealed record Ventilation(int Affaire, int Client, decimal Montant);

    // Le contrat du pont est en euros, point décimal, sans séparateur de milliers. Aucun arrondi d'une saisie.
    private static bool MontantValide(string texte, out decimal montant)
    {
        montant = 0;
        var chiffres = texte.AsSpan();
        if (chiffres.StartsWith("-")) chiffres = chiffres[1..];
        var point = chiffres.IndexOf('.');
        if (point >= 0)
        {
            var centimes = chiffres[(point + 1)..];
            if (centimes.Length is < 1 or > 2 || centimes.ContainsAnyExceptInRange('0', '9')) return false;
            chiffres = chiffres[..point];
        }
        return !chiffres.IsEmpty && !chiffres.ContainsAnyExceptInRange('0', '9')
               && decimal.TryParse(texte, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out montant)
               && montant is >= -90071992547409.91m and <= 90071992547409.91m;
    }

    /// <summary>Enregistre l'encaissement et ses ventilations des Valeurs du geste.</summary>
    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, CancellationToken ct)
    {
        string S(string cle) => DemandeClotureeV2.Saisi(geste, cle) ?? "";
        var mode = S(RoutesEncaissements.ChampMode).ToUpperInvariant();
        if (mode.Length == 0) return IssueGeste.Refuser(CreationV2.Obligatoire(RoutesEncaissements.ChampMode));
        if (!MontantValide(S(RoutesEncaissements.ChampMontant), out var montant) || montant == 0)
            return IssueGeste.Refuser("Montant encaissé non nul attendu, avec deux décimales au maximum.");
        var recu = S(RoutesEncaissements.ChampRecu);
        if (recu is not ("" or "oui" or "non")) return IssueGeste.Refuser("Choix d'émission du reçu illisible.");
        var adresse = S(RoutesEncaissements.ChampAdresseRecu).ReplaceLineEndings("\n");
        if (recu == "oui" && (adresse.Length is 0 or > 255 || adresse.Contains('|') || adresse.Count(c => c == '\n') >= 8))
            return IssueGeste.Refuser("Adresse du reçu requise, sur 8 lignes et 255 caractères au maximum, sans barre verticale.");
        var date = geste.Maintenant.Date;
        if (S(RoutesEncaissements.ChampDate) is { Length: > 0 } texteDate)
        {
            if (!DateTime.TryParseExact(texteDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
                return IssueGeste.Refuser($"« {RoutesEncaissements.ChampDate} » n'est pas une date : {texteDate}.");
        }
        int? affaireInitiale = null;
        if (S(RoutesEncaissements.ChampAffaireInitiale) is { Length: > 0 } texteAffaire)
        {
            if (!int.TryParse(texteAffaire, NumberStyles.Integer, CultureInfo.InvariantCulture, out var a))
                return IssueGeste.Refuser($"Affaire de départ illisible : « {texteAffaire} ».");
            affaireInitiale = a;
        }
        var ventilations = new List<Ventilation>();
        for (var n = 1; geste.Demande.Valeurs.TryGetValue(RoutesEncaissements.ChampVentilation(n), out var texte); n++)
        {
            var parts = texte.Split('|');
            if (parts.Length != 3 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var affaire)
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var client)
                || !MontantValide(parts[2], out var m))
                return IssueGeste.Refuser($"Ventilation {n} illisible : « {texte} » (affaire|client|montant).");
            ventilations.Add(new Ventilation(affaire, client, m));
        }
        if (geste.Demande.Valeurs.Keys.Count(k => k.StartsWith("Ventilation ", StringComparison.OrdinalIgnoreCase)) != ventilations.Count)
            return IssueGeste.Refuser("Numérotation des ventilations incomplète.");

        var (typeMode, refusMode) = await ModeAsync(geste, mode, montant, ct);
        if (typeMode is null) return IssueGeste.Refuser(refusMode!);
        if (typeMode == "VI")
        {
            var mini = await DateVirementMiniAsync(geste, ct);
            if (date < mini)
                return IssueGeste.Refuser("La date du virement doit être postérieure à la date de la dernière validation des relevés de comptes et à la date de la " +
                                          $"dernière validation de TVA. L'antédatage du virement ne peut se faire qu'à partir de {mini.ToString("D", Francais)}.");
            if (date.Date > geste.Maintenant.Date) return IssueGeste.Refuser("La date du virement ne peut être postérieure à la date du jour.");
        }

        // Les ventilations (GridViewEncaissementVentilations.DoVerifier, OPE_VENTILATIONS.DoVerifier).
        if (ventilations.Count == 0) return IssueGeste.Refuser("Aucune ventilation : RIG v2 n'enregistre pas un encaissement sans ventilation (Encaissement.Sauve, :385-388).");
        if (ventilations.Any(v => v.Montant == 0m))
            return IssueGeste.Refuser("Une ou plusieurs ventilations ont le montant à zéro");
        if (ventilations.GroupBy(v => (v.Affaire, v.Client)).Any(g => g.Count() > 1))
            return IssueGeste.Refuser("Plusieurs ventilations ont été détectées sur le même couple Affaire/Client");
        if (ventilations.Sum(v => v.Montant) != montant)
            return IssueGeste.Refuser("La somme des ventilations déclarées n'est pas égale au montant de l'encaissement");
        if (ventilations.Any(v => montant * v.Montant < 0))
            return IssueGeste.Refuser($"Vous ne pouvez pas saisir un montant {(montant > 0 ? "négatif" : "positif")} pour cette ventilation.");
        if (affaireInitiale is { } initiale && ventilations.All(v => v.Affaire != initiale))
            return IssueGeste.Refuser($"Au moins une des ventilations doit être liée à l'affaire numéro {initiale}");
        var clients = new Dictionary<int, (string Abrege, string Statut, bool ComptePc)>();
        foreach (var v in ventilations)
        {
            await using (var r = await geste.LireAsync("SELECT 1 FROM rcs.Affaire WHERE Id = @a", ct, new SqlParameter("@a", v.Affaire)))
                if (!await r.ReadAsync(ct)) return IssueGeste.Refuser("Une ou plusieurs ventilations ne sont pas liées à une Affaire, Demande, Facture ou Instance");
            if (clients.ContainsKey(v.Client)) continue;
            await using var c = await geste.LireAsync("SELECT ISNULL(RTRIM(Abrege), ''), ISNULL(Statut, ''), EstComptePc FROM fac.ClientNomme WHERE Id = @c", ct, new SqlParameter("@c", v.Client));
            if (!await c.ReadAsync(ct)) return IssueGeste.Refuser("Une ou plusieurs ventilations ne sont pas liées à un Client");
            clients[v.Client] = (c.GetString(0), c.GetString(1), c.GetBoolean(2));
        }
        if (clients.Values.FirstOrDefault(c => c.Statut == "S") is { Abrege.Length: > 0 } sommeil)
            return IssueGeste.Refuser($"Le client {sommeil.Abrege} est en sommeil, vous ne pouvez modifier la ventilation sur ce client.");
        // Encaissement.appliquerTiersPayeur : un compte PC sans payeur possible (procédure sans adresse) arrête l'enregistrement, comme RIG v2.
        foreach (var idPc in clients.Where(c => c.Value.ComptePc).Select(c => c.Key))
            if (await TiersPayeurCompteAsync(geste, idPc, ct) is (null, { } refusPayeur)) return IssueGeste.Refuser(refusPayeur);
        // PROC_ENCAISS.DoVerifier (:123-138) : le dernier relevé validé d'un client ventilé, à la date de l'encaissement ou après.
        if (await DemandeClotureeV2.TableAsync(geste, "fac.SoldeClient", ct))
        {
            DateTime? releve = null;
            foreach (var idClient in clients.Keys)
                await using (var r = await geste.LireAsync("""
                    SELECT TOP (1) DateSolde FROM fac.SoldeClient WHERE IdClient = @c AND DateSolde <= @jour ORDER BY DateSolde DESC
                    """, ct, new SqlParameter("@c", idClient), new SqlParameter("@jour", geste.Maintenant.Date)))
                    if (await r.ReadAsync(ct) && r.GetDateTime(0) is var d && d >= date && (releve is null || d > releve)) releve = d;
            if (releve is { } dernier)
                return IssueGeste.Refuser("Antédatage impossible : un ou plusieurs clients ventilés ont leur dernière relevé validé après la date de virement que vous voulez " +
                                          $"saisir. Veuillez choisir une date postérieure à {dernier.ToString("dd/MM/yyyy", Francais)}");
        }

        // L'écriture : Encaissement.Sauve puis ses ventilations, à sa date (:396-401).
        var payeur = S(RoutesEncaissements.ChampPayeur);
        if (recu == "oui" && payeur.Length == 0) return IssueGeste.Refuser("Renseignez le payeur du reçu.");
        if (payeur.Length > 100) payeur = payeur[..100];
        var id = await EcrireAsync(geste, montant, date, payeur, S(RoutesEncaissements.ChampTitre), mode, S(RoutesEncaissements.ChampBanque),
            S(RoutesEncaissements.ChampCommentaire), [.. ventilations.Select(v => (v.Affaire, v.Client, v.Montant))], ct);

        var (demande, refus) = await DemandeClotureeV2.EcrireAsync(geste, CodeProcessus,
            $"Création de l'encaissement numéro {id}, de {payeur}, du {date.ToString("dd/MM/yyyy", Francais)}", affaireInitiale, ct);
        if (demande is null) return IssueGeste.Refuser(refus!);

        EditionGeste[] editions = [];
        if (recu == "oui")
        {
            try
            {
                editions = await EcrireRecuAsync(geste, id, demande.Id, affaireInitiale ?? ventilations[0].Affaire,
                    ventilations[0].Client, adresse, ct);
            }
            catch (Exception e) when (e is SqlException or IOException or InvalidOperationException or ArgumentException)
            {
                // IssueGeste.Refus annule aussi le paiement, ses ventilations et le document dans la même transaction.
                var motif = e is SqlException sql ? $"archivage, erreur SQL {sql.Number}" : $"production PDF, {e.GetType().Name}";
                return IssueGeste.Refuser($"Échec du reçu ({motif}). Aucun encaissement enregistré.");
            }
            if (editions is not [{ Produite: true }])
                return IssueGeste.Refuser("Le reçu n'a pas pu être archivé. Aucun encaissement enregistré.");
        }
        var idTexte = id.ToString(CultureInfo.InvariantCulture);
        return new IssueGeste.Fait($"Encaissement n°{id} de {CriteresConsultation.Euros(montant)} enregistré ({mode}, {ventilations.Count} ventilation(s) ; demande n°{demande.Numero}).",
            [new TraceGeste("encaissement", $"l'encaissement n°{id} de {payeur}", idTexte, "a cree", null,
                new { Montant = montant, Mode = mode, Date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Payeur = payeur,
                      Ventilations = ventilations.Select(v => new { v.Affaire, v.Client, v.Montant }) })], [idTexte]) { Editions = editions };
    }

    // PROC_ENCAISS.DoGenererLesDemandesEditions (:140-146) joint un PDF en EMISSION_SIMPLE. RecuEncaissement.EditPdf
    // prend le premier client ventilé et les champs du paiement. Comme FacturationV2.EcrireRecuAsync, rattacher
    // l'édition au GUID de l'encaissement, sans substituer l'adresse du fichier client à celle choisie.
    private static async Task<EditionGeste[]> EcrireRecuAsync(GesteEnCours geste, int id, int demande, int affaire, int client,
        string adresse, CancellationToken ct)
    {
        var libelle = $"Reçu de l'encaissement pour l'affaire numéro {affaire}";
        string guid, payeur;
        byte[] pdf;
        await using (var r = await geste.LireAsync("""
            SELECT e.ENCMT_GUID, e.ENCMT_DESIGNATION_PAYEUR, e.ENCMT_DATE_ENCAISSEMENT, e.ENCMT_MONTANT,
                   e.ENCMT_NUMERO_TITRE, e.ENCMT_DESIGNATION_BANQUE, m.Libelle AS LibelleMode, c.Nom, c.Abrege
            FROM v2.ENCAISSEMENT e JOIN fac.ModePaiement m ON m.Code = e.ENCMT_MODE_PAIEMENT
            JOIN fac.ClientNomme c ON c.Id = @client WHERE e.ENCMT_ID_ENCMT = @id
            """, ct, new SqlParameter("@client", client), new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) return [];
            string T(string nom) => FormeLigne.Texte(r, nom).Trim();
            guid = Convert.ToString(r["ENCMT_GUID"], CultureInfo.InvariantCulture) ?? "";
            payeur = T("ENCMT_DESIGNATION_PAYEUR");
            if (guid.Length == 0 || payeur.Length == 0) return [];
            using var doc = new DocumentPdf(libelle, payeur);
            doc.NouvellePage();
            var normal = DocumentPdf.Police(12);
            var gras = DocumentPdf.Police(12, true);
            doc.Texte(50, 55, "Reçu d’encaissement", DocumentPdf.Police(22, true));
            doc.Texte(50, 96, $"N° {id}     ·     {r.GetDateTime(2):dd/MM/yyyy}     ·     Affaire n° {affaire}", normal);
            doc.Trait(50, 125, 545, 125);
            var y = doc.Paragraphe(50, 150, 490, payeur, gras, 17);
            y = doc.Paragraphe(50, y + 3, 490, adresse, normal, 16);
            y = doc.Paragraphe(50, y + 24, 490, $"Client   {T("Abrege")}   {T("Nom")}", normal, 17);
            y = doc.Paragraphe(50, y + 12, 490, T("LibelleMode"), gras, 17);
            if (T("ENCMT_NUMERO_TITRE") is { Length: > 0 } titre) y = doc.Paragraphe(50, y, 490, $"Titre n° {titre}", normal, 17);
            if (T("ENCMT_DESIGNATION_BANQUE") is { Length: > 0 } banque) y = doc.Paragraphe(50, y, 490, banque, normal, 17);
            doc.Trait(50, y + 20, 545, y + 20);
            doc.Texte(50, y + 38, $"Montant     {DocumentPdf.Montant(r.GetDecimal(3))} €", DocumentPdf.Police(17, true));
            pdf = doc.Enregistrer();
        }
        var numero = await EditionsV2.RangerPdfAsync(geste, pdf, ct);
        await EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle,
            "ENCAISSEMENT", guid, null, null, ct, new Dictionary<string, object?>
            {
                ["DMNED_TYPE_DESTINATAIRE"] = "LIBRE", ["DMNED_DESIGNATION_DESTINATAIRE"] = payeur,
                ["DMNED_BLOC_ADRESSE_DESTINATAIRE"] = adresse.Replace('\n', '|'),
                ["DMNED_NUM_DOCUMENT_EDITION"] = numero, ["DMNED_PHASE_TRAITEMENT"] = "E", ["DMNED_IMPRESSION"] = false,
            });
        return await EditionsV2.DuGesteAsync(geste, [demande], ct);
    }

    /// <summary>
    /// Le mode de paiement <paramref name="mode"/> : un de la liste de la saisie (MODE_PAIEMENT utilisable en saisie) et le signe qu'il
    /// permet (OPE_FORM_SAISIE.cs:138-139) ; rend son type (R_MODEPAIEME_TYPE), ou le refus de RIG v2. Partagé avec l'encaissement saisi
    /// dans la facture d'un dépôt (FacturationV2.cs, OPE_FACTU_ENCAISS).
    /// </summary>
    // fix-ok: extraction, pas un correctif -- le controle du mode et l'ecriture de l'encaissement sortis tels quels de JouerAsync pour
    // l'encaissement de la facture d'un depot (lot 3, plan-0b5d53ce, 03/12/2026) : memes refus, memes colonnes.
    internal static async Task<(string? TypeMode, string? Refus)> ModeAsync(GesteEnCours geste, string mode, decimal montant, CancellationToken ct)
    {
        string typeMode;
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL(RTRIM(TypeMode), '') FROM fac.ModePaiement WHERE Code = @mode AND EstActif = 1
            """, ct, new SqlParameter("@mode", mode)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Le mode de paiement « {mode} » n'est pas dans la liste des modes utilisables en saisie (table MODE_PAIEMENT).");
            typeMode = r.GetString(0);
        }
        if (montant < 0 && mode is not ("RBT" or "REG" or "PV" or "PROFI"))
            return (null, "Vous ne pouvez pas saisir de montant négatif pour ce mode de paiement.");
        if (montant > 0 && mode == "RBT") return (null, "Vous ne pouvez pas saisir de montant positif pour ce mode de paiement.");
        if (mode == "PV")
            return (null, "Un encaissement de provision reprise (mode PV, ENCAISSEMENT_REPRIS) ne se saisit pas encore dans la V3 : rien n'est enregistré.");
        return (typeMode, null);
    }

    /// <summary>Encaissement.Sauve (Encaissement.cs:344-412) puis ses ventilations, à sa date (:396-401) ; rend l'identifiant de
    /// l'encaissement. Les textes sont coupés à la longueur de leur colonne (payeur 100, titre 32, banque 100, commentaire 255).</summary>
    internal static async Task<int> EcrireAsync(GesteEnCours geste, decimal montant, DateTime date, string? payeur, string? titre, string mode,
        string? banque, string? commentaire, IReadOnlyList<(int Affaire, int Client, decimal Montant)> ventilations, CancellationToken ct)
    {
        static string? Coupe(string? v, int longueur) => v is { Length: > 0 } t ? (t.Length > longueur ? t[..longueur] : t) : null;
        var id = await geste.InsererAsync("v2.ENCAISSEMENT", "ENCMT_ID_ENCMT", new Dictionary<string, object?>
        {
            ["ENCMT_MONTANT"] = montant, ["ENCMT_DATE_ENCAISSEMENT"] = date, ["ENCMT_DESIGNATION_PAYEUR"] = Coupe(payeur, 100),
            ["ENCMT_NUMERO_TITRE"] = Coupe(titre, 32), ["ENCMT_MODE_PAIEMENT"] = mode,
            ["ENCMT_DESIGNATION_BANQUE"] = Coupe(banque, 100), ["ENCMT_ID_UTLST"] = await DemandeClotureeV2.UtilisateurV2Async(geste, ct),
            ["ENCMT_GUID"] = Guid.NewGuid().ToString().ToUpperInvariant(), ["ENCMT_COMMENTAIRE"] = Coupe(commentaire, 255),
        }, ct);
        // NF525 : la file que le déclencheur de RIG v2 remplit (trg_AfterInsertEncaissement, SignatureNf525V2.cs).
        await SignatureNf525V2.NouvelEncaissementAsync(geste, id, ct);
        foreach (var v in ventilations)
        {
            var valeurs = new Dictionary<string, object?>
            {
                ["VENTI_MONTANT"] = v.Montant, ["VENTI_DATE_VENTILATION"] = date, ["VENTI_ID_CLIEN"] = v.Client, ["VENTI_ID_AFFRE"] = v.Affaire,
                ["VENTI_ID_ENCMT"] = id,
            };
            if ((await TiersPayeurCompteAsync(geste, v.Client, ct)).Payeur is { } tiers) valeurs["VENTI_ID_PYEUR"] = tiers;
            await geste.InsererAsync("v2.VENTILATION", "VENTI_ID_VENTI", valeurs, ct);
        }
        return id;
    }

    /// <summary>Le tiers payeur à poser sur la ventilation d'un compte PC (Encaissement._GetIdTiersPayeurCompte, Encaissement.cs:775-792 du tag
    /// 2026.6.6) : celui de la procédure, du greffe, ou le débiteur créé pour elle. Ni l'un ni l'autre pour un autre client, ou un compte PC sans
    /// procédure ni prévention (RIG v2 laisse alors la ventilation sans payeur). Le refus : le débiteur ne peut pas être créé.</summary>
    private static async Task<(int? Payeur, string? Refus)> TiersPayeurCompteAsync(GesteEnCours geste, int client, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT 1 FROM fac.ClientNomme WHERE Id = @c AND EstComptePc = 1", ct, new SqlParameter("@c", client)))
            if (!await r.ReadAsync(ct)) return (null, null);
        var (payeur, refus) = await EcritureFactures.TiersPayeurPcAsync(geste, client, ct);
        if (payeur is not null) return (payeur, null);
        await using var p = await geste.LireAsync("SELECT 1 WHERE EXISTS (SELECT 1 FROM pcol.ProcedureCollective WHERE IdClient = @c) " +
            "OR EXISTS (SELECT 1 FROM pcol.Prevention WHERE IdClient = @c)", ct, new SqlParameter("@c", client));
        return (null, await p.ReadAsync(ct) ? refus : null);
    }

    /// <summary>Encaissement.GetDateVirementMini (:276-296) : le plus récent du dernier solde de CLIENT_SOLDE (tous clients) et du premier jour
    /// du mois qui suit la dernière TVA validée (PARAMETRE_FACTURATION, identifiant « TmmAAAA9 », ex. T0220269 : Encaissement.cs:361-382 du tag 2026.6.6) ; DateTime.MinValue sans l'un ni l'autre.</summary>
    private static async Task<DateTime> DateVirementMiniAsync(GesteEnCours geste, CancellationToken ct)
    {
        var mini = DateTime.MinValue;
        if (await DemandeClotureeV2.TableAsync(geste, "fac.SoldeClient", ct))
            await using (var r = await geste.LireAsync("SELECT MAX(DateSolde) FROM fac.SoldeClient", ct))
                if (await r.ReadAsync(ct) && !r.IsDBNull(0)) mini = r.GetDateTime(0);
        await using (var r = await geste.LireAsync("SELECT TOP (1) Code FROM fac.ReglageFacturation WHERE Code LIKE 'T%' AND Valeur = 'Validée' ORDER BY DateEffet DESC", ct))
                // fix-ok: l'année se lisait sur deux chiffres (« 20 » de T0220269 rendait février 2020) : aucune date n'était plus refusée.
                if (await r.ReadAsync(ct) && r.GetString(0).Trim() is { Length: >= 7 } t
                    && int.TryParse(t[1..3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var mois)
                    && int.TryParse(t[3..7], NumberStyles.None, CultureInfo.InvariantCulture, out var an) && mois is >= 1 and <= 12 && an is >= 1900 and < 9999)
                {
                    var tva = new DateTime(an, mois, 1).AddMonths(1);
                    if (tva > mini) mini = tva;
                }
        return mini;
    }
}
