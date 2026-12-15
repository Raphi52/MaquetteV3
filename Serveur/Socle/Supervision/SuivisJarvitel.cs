using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RigV3.Contrats.Socle;
using static RigV3.Contrats.Socle.EtatJarvitel;

namespace RigV3.Serveur.Socle.Supervision;

public sealed class ConflitJarvitel(string motif) : InvalidOperationException(motif);

/// <summary>
/// Un dossier par suivi SOC-022 ou erreur déjà journalisée. La file est dérivée des dossiers : impossible de
/// valider un message sans son travail, ou deux travaux pour la même révision. Les agents locaux de confiance
/// ouvrent le même répertoire que le serveur. Seules les projections EchangeJarvitel sortent vers le déclarant.
/// </summary>
public sealed class SuivisJarvitel
{
    private readonly string dossier;
    private readonly TimeProvider horloge;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string Automate = "Jarvitel";

    public SuivisJarvitel(string dossier, TimeProvider? horloge = null)
    {
        if (!DossierValide(dossier)) throw new ArgumentException("Répertoire de pilote local attendu.", nameof(dossier));
        this.dossier = Path.GetFullPath(dossier);
        this.horloge = horloge ?? TimeProvider.System;
    }

    internal static bool DossierValide(string dossier)
    {
        if (!Path.IsPathFullyQualified(dossier)) return false;
        try
        {
            var chemin = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dossier));
            return string.Equals(Path.GetDirectoryName(chemin), Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
                                 StringComparison.OrdinalIgnoreCase) &&
                   Path.GetFileName(chemin).StartsWith("jarvitel-", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return false; }
    }

    public DossierJarvitel[] Lister() => Transaction((f, _) =>
        f.Values.OrderByDescending(d => d.Carnet[^1].Instant).ToArray());

    public DossierJarvitel? Lire(string suivi) => Transaction((f, _) => f.GetValueOrDefault(suivi));

    public DossierJarvitel Signaler(DefautSignale defaut)
    {
        if (!RoutesJarvitel.CompteDeTest(defaut.Compte) || string.IsNullOrWhiteSpace(defaut.CodeGreffe))
            throw new ArgumentException("Il manque la session d'essai.");
        if (defaut.Suivi is null || Suivis.Normaliser(defaut.Suivi) != defaut.Suivi)
            throw new ArgumentException("Suivi invalide.");
        return Transaction((f, maintenant) =>
        {
            var phrase = Texte(defaut.Phrase);
            if (defaut.DerniereErreur is { } suivi)
            {
                var parcours = EmpreinteSession(defaut.Compte!, defaut.CodeGreffe, suivi);
                // Un parcours peut avoir plusieurs lignes, même si le client réemploie un en-tête.
                // DerniereErreur désigne alors la dernière ligne admissible de cette session.
                var incident = f.Values.SelectMany(d => (d.Incident?.Erreurs ?? [])
                    .Where(e => e.Parcours == parcours).Select(e => new { Dossier = d, e.Id }))
                    .MaxBy(x => x.Id)?.Dossier;
                if (incident is not null)
                {
                    var cle = EmpreinteSession(defaut.Compte!, defaut.CodeGreffe, defaut.Suivi);
                    return f[incident.Suivi] = Rattacher(incident, maintenant, defaut.Suivi, cle, phrase);
                }
            }
            return Ouvrir(f, maintenant, defaut.Suivi, defaut.Compte, defaut.CodeGreffe, OrigineJarvitel.Signalement,
                          "Signalement SOC-022 reçu.", phrase);
        });
    }

    // Ni changement de suivi, ni remise en attente d'une correction déjà prise ou livrée.
    private static DossierJarvitel Rattacher(DossierJarvitel d, DateTimeOffset maintenant, string suivi, string cle, string phrase)
    {
        var incident = d.Incident!;
        if (incident.Fils.Any(fil => fil.Destinataire == cle)) return d;
        var premier = incident.Fils.Length == 0;
        var message = new MessageJarvitel(maintenant, SourceJarvitel.Declarant, phrase);
        var fil = new FilIncidentJarvitel(suivi, cle, premier ? [] : [message]);
        return Tracer(d with
        {
            Incident = incident with { Fils = [.. incident.Fils, fil] },
            Messages = premier ? [.. d.Messages, message] : d.Messages
        }, maintenant, d.Etat, Automate, Rattache);
    }

    internal static string EmpreinteSession(string compte, string greffe, string suivi)
        => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new[] { compte.ToUpperInvariant(), greffe.ToUpperInvariant(), suivi })));

    internal void Detecter(string signature, string version, OccurrenceJarvitel erreur, string origine)
        => Transaction((f, maintenant) =>
        {
            var d = f.Values.SingleOrDefault(d => d.Incident is { } i && i.Signature == signature && i.Version == version);
            if (d is null)
            {
                var suivi = Suivis.Nouveau();
                var nouveau = Ouvrir(f, maintenant, suivi, null, null, OrigineJarvitel.Detection,
                    $"Erreur {origine} de RIG {version} · signature {signature}.", null);
                return f[suivi] = nouveau with { Incident = new(signature, version, [erreur], []) };
            }
            var incident = d.Incident!;
            if (incident.Erreurs.Any(e => e.Id == erreur.Id)) return d;
            return f[d.Suivi] = d with { Incident = incident with { Erreurs = [.. incident.Erreurs, erreur] } };
        });

    /// <summary>Une erreur n'attribue jamais le droit de consulter le carnet à un utilisateur.</summary>
    public DossierJarvitel Detecter(string suivi, string? greffe, string motif)
        => Transaction((f, maintenant) => Ouvrir(f, maintenant, suivi, null, greffe, OrigineJarvitel.Detection, Texte(motif), null));

    private static DossierJarvitel Ouvrir(Dictionary<string, DossierJarvitel> f, DateTimeOffset maintenant, string suivi,
        string? compte, string? greffe, OrigineJarvitel origine, string motif, string? phrase)
    {
        if (suivi is null || Suivis.Normaliser(suivi) != suivi) throw new ArgumentException("Suivi invalide.");
        if (f.TryGetValue(suivi, out var existant))
        {
            if (existant.Origine != origine || !Meme(existant.Greffe, greffe) || !Meme(existant.Compte, compte))
                throw new ConflitJarvitel("Suivi déjà attribué.");
            return existant;
        }
        return f[suivi] = new(suivi, compte, greffe, origine, 1, Attente,
            phrase is null ? [] : [new(maintenant, SourceJarvitel.Declarant, phrase)],
            [new(maintenant, 1, Attente, compte ?? Automate, motif)], null, []);
    }

    public EchangeJarvitel[] MesEchanges(string compte, string greffe)
        => Lister().SelectMany(d => Echanges(d, compte, greffe)).ToArray();

    public EchangeJarvitel? Echange(string suivi, string compte, string greffe)
        => MesEchanges(compte, greffe).SingleOrDefault(e => e.Suivi == suivi);

    public EchangeJarvitel? Completer(string suivi, string compte, string greffe, ComplementJarvitel demande)
        => Transaction((f, maintenant) =>
        {
            var d = f.Values.SingleOrDefault(d => Echanges(d, compte, greffe).Any(e => e.Suivi == suivi));
            if (d is null) return null;
            if (d.Incident is { } i && i.Fils[0].Suivi != suivi)
            {
                // La révision change et le bail expire. Seul le fil qui vient de parler reçoit la suite.
                var fils = i.Fils.ToArray();
                var index = Array.FindIndex(fils, fil => fil.Suivi == suivi);
                var actif = fils[index];
                fils[index] = fils[0] with { Messages = d.Messages };
                fils[0] = actif with { Messages = [] };
                d = d with { Messages = actif.Messages, Incident = i with { Fils = fils } };
            }
            ExigerRevision(d, demande.Revision);
            if (d.Etat == Refuse) throw new ConflitJarvitel("Intervention refusée.");
            // Un complément invalide le travail sur l'ancienne version, mais ne tranche jamais une décision.
            var suite = d with { Revision = d.Revision + 1, Reservation = null,
                Messages = [.. d.Messages, new(maintenant, SourceJarvitel.Declarant, Texte(demande.Texte))] };
            f[d.Suivi] = Tracer(suite, maintenant, d.Etat == ADecider ? ADecider : Attente,
                                d.Incident is null ? compte : Automate, "Complément reçu.");
            return new EchangeJarvitel(suivi, suite.Revision, f[d.Suivi].Etat, suite.Messages);
        });

    private static IEnumerable<EchangeJarvitel> Echanges(DossierJarvitel d, string compte, string greffe)
    {
        if (Appartient(d, compte, greffe)) yield return Public(d);
        if (d.Incident is not { } i) yield break;
        foreach (var fil in i.Fils)
            if (fil.Destinataire == EmpreinteSession(compte, greffe, fil.Suivi))
                yield return new(fil.Suivi, d.Revision, d.Etat, fil == i.Fils[0] ? d.Messages : fil.Messages);
    }

    private static bool Meme(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static bool Appartient(DossierJarvitel d, string compte, string greffe)
        => d.Origine == OrigineJarvitel.Signalement && d.Compte is not null && d.Greffe is not null &&
           Meme(d.Compte, compte) && Meme(d.Greffe, greffe);
    private static EchangeJarvitel Public(DossierJarvitel d) => new(d.Suivi, d.Revision, d.Etat, d.Messages);

    private const string Question = "Précision demandée.";
    private const string Rattache = "Signalement SOC-022 rattaché.";

    // La question rend la main au déclarant, sans bail ni arbitrage de l'exploitation.
    // Completer crée une nouvelle révision en attente et remplace cette dernière trace.
    // Un autre signalement rattaché ensuite n'y répond pas : sa trace ne compte pas.
    public static bool APrendre(DossierJarvitel d) => d.Etat == Attente &&
        d.Carnet.LastOrDefault(t => t is not { Auteur: Automate, Motif: Rattache })
            is not { Auteur: Automate, Motif: Question };

    public DossierJarvitel Questionner(ReservationJarvitel bail, string diagnostic, string question)
        => Transaction((f, maintenant) =>
        {
            var d = Reserve(f, bail);
            if (d.Etat != Analyse || !d.Messages.Any(m => m.Source == SourceJarvitel.Declarant))
                throw new ConflitJarvitel("Aucun déclarant en attente de réponse.");
            var analyse = Tracer(d, maintenant, Analyse, Automate, diagnostic);
            return f[d.Suivi] = Tracer(analyse with { Reservation = null }, maintenant, Attente,
                                        Automate, Question, Texte(question));
        });

    // Conserver l'état technique et son reçu dans le carnet. Seul l'échec courant
    // peut ensuite donner lieu à une décision, jamais celui d'une ancienne tentative.
    public DossierJarvitel ArbitrerEchec(PreuveJarvitel preuve)
        => Transaction((f, maintenant) =>
        {
            if (!f.TryGetValue(preuve.Suivi, out var d) || d.Revision != preuve.Revision ||
                d.Etat is not (RetourArriere or Echec) || d.Preuves.LastOrDefault() != preuve)
                throw new ConflitJarvitel("Échec étranger au suivi courant.");
            var motif = d.Carnet[^1].Motif;
            return f[d.Suivi] = Tracer(d, maintenant, ADecider, Automate,
                motif + " Vérifier la cible locale avant de reprendre ou suspendre la livraison. " +
                "Recommandation : suspendre en cas de doute sur la version servie.", motif);
        });

    public ReservationJarvitel? Reserver(TimeSpan duree, string? suivi = null, int? revision = null)
        => Transaction((f, maintenant) =>
        {
            var d = f.Values.Where(d => APrendre(d) && (suivi is null || suivi == d.Suivi)
                && (revision is null || revision == d.Revision)).MinBy(d => d.Carnet[^1].Instant);
            if (d is null) return null;
            var bail = new ReservationJarvitel(d.Suivi, d.Revision, Guid.NewGuid(), Fin(maintenant, duree));
            f[d.Suivi] = Tracer(d with { Reservation = bail }, maintenant, Analyse, Automate, "Prise en charge.");
            return bail;
        });

    public ReservationJarvitel Renouveler(ReservationJarvitel bail, TimeSpan duree)
        => Transaction((f, maintenant) =>
        {
            var d = Reserve(f, bail);
            var suite = d.Reservation! with { Expiration = Fin(maintenant, duree) };
            f[d.Suivi] = d with { Reservation = suite };
            return suite;
        });

    private static DateTimeOffset Fin(DateTimeOffset debut, TimeSpan duree)
        => duree > TimeSpan.Zero && duree <= TimeSpan.FromMinutes(30)
            ? debut + duree : throw new ArgumentOutOfRangeException(nameof(duree));

    private static DossierJarvitel Reserve(Dictionary<string, DossierJarvitel> f, ReservationJarvitel bail)
    {
        if (!f.TryGetValue(bail.Suivi, out var d) || d.Reservation?.Jeton != bail.Jeton || d.Revision != bail.Revision)
            throw new ConflitJarvitel("Réservation périmée ou inconnue.");
        return d;
    }

    public DossierJarvitel Publier(ReservationJarvitel bail, string texte)
        => Transaction((f, maintenant) =>
        {
            var d = Reserve(f, bail);
            return f[d.Suivi] = Tracer(d, maintenant, d.Etat, Automate, "Message public.", Texte(texte));
        });

    public DossierJarvitel Avancer(ReservationJarvitel bail, EtatJarvitel etat, string motif, string? messagePublic = null,
                                    ConseilJarvitel? conseil = null)
        => Transaction((f, maintenant) =>
        {
            var d = Reserve(f, bail);
            if ((d.Etat, etat) is not ((Analyse, Correction) or (Correction, Tests) or
                (Analyse or Correction or Tests, ADecider or Echec)))
                throw new ConflitJarvitel("Transition interdite ou preuve requise.");
            if (etat is ADecider or Echec) d = d with { Reservation = null };
            if (conseil is not null)
            {
                if (etat != ADecider || conseil.Options is not { Length: > 0 and <= 8 })
                    throw new ArgumentException("Choix de décision invalides.");
                conseil = new(conseil.Options.Select(o => new OptionJarvitel(Texte(o.Choix), Texte(o.Consequence))).ToArray(),
                    conseil.Recommandation is null ? null : Texte(conseil.Recommandation));
            }
            return f[d.Suivi] = Tracer(d, maintenant, etat, Automate, motif, messagePublic, conseil);
        });

    public DossierJarvitel Decider(string suivi, int revision, string auteur, string motif)
        => Decider(new(suivi, revision, DecisionJarvitel.Trancher, motif), auteur);

    // Écrire la décision ET rendre le travail réservable sous le même verrou que Reserver.
    // Une question n'expose que son champ public. Le reste du carnet ne passe jamais dans Messages.
    public DossierJarvitel Decider(DecisionJarvitel demande, string auteur)
        => Transaction((f, maintenant) =>
        {
            var (suivi, revision, action, texte) = demande;
            if (suivi is null || Suivis.Normaliser(suivi) != suivi || string.IsNullOrWhiteSpace(texte) ||
                texte.Length > RoutesSupervision.PhraseAuPlus || Nettoyage.Texte(texte, RoutesSupervision.PhraseAuPlus) != texte)
                throw new ArgumentException("Décision invalide ou contenu sensible.");
            if (!f.TryGetValue(suivi, out var d) || d.Etat != ADecider)
                throw new ConflitJarvitel("Ce suivi n'attend pas de décision.");
            ExigerRevision(d, revision);
            var etat = action switch
            {
                DecisionJarvitel.Repondre or DecisionJarvitel.Trancher => Attente,
                DecisionJarvitel.Refuser => Refuse,
                // Une détection peut avoir reçu un SOC-022. Seul l'échange actif a un destinataire.
                DecisionJarvitel.Preciser when d.Messages.Any(m => m.Source == SourceJarvitel.Declarant) => ADecider,
                _ => throw new ArgumentException("Action indisponible.")
            };
            var trace = new TraceJarvitel(maintenant, checked(revision + 1), etat, Texte(auteur), texte) { Action = action };
            return f[suivi] = d with
            {
                Revision = trace.Revision, Etat = etat, Carnet = [.. d.Carnet, trace],
                Messages = action == DecisionJarvitel.Preciser
                    ? [.. d.Messages, new(maintenant, SourceJarvitel.Jarvitel, texte)] : d.Messages
            };
        });

    public DossierJarvitel Reprendre(string suivi, int revision, string auteur, string motif)
        => Transaction((f, maintenant) =>
        {
            if (!f.TryGetValue(suivi, out var d) || d.Etat is not (Echec or RetourArriere))
                throw new ConflitJarvitel("Ce suivi ne peut pas être relancé.");
            ExigerRevision(d, revision);
            return f[suivi] = Tracer(d with { Revision = revision + 1 }, maintenant, Attente, Texte(auteur), motif);
        });

    // Appels du processus local de confiance, depuis la racine du dépôt. Le vérificateur de livraison
    // (Outils/Jarvitel/Verification) est la seule source du reçu : aucun JSON donné par le modèle.
    public async Task<DossierJarvitel> LivrerAsync(ReservationJarvitel bail, string pilote, string essai,
                                                  CancellationToken ct = default, string? messageApresVerification = null)
    {
        if (messageApresVerification is not null) Texte(messageApresVerification);
        var (etat, preuve, bilan) = await ControlerAsync(bail, pilote, essai, null, ct);
        return etat == LivreVerifie
            ? await ConfirmerAsync(bail, preuve, CancellationToken.None, messageApresVerification)
            : Conclure(bail, preuve, etat, bilan, null);
    }

    public async Task<DossierJarvitel> ConfirmerAsync(ReservationJarvitel bail, PreuveJarvitel preuve,
                                                     CancellationToken ct = default, string? messageApresVerification = null)
    {
        if (preuve.Suivi != bail.Suivi || preuve.Revision != bail.Revision || !Empreinte(preuve.Preuve))
            throw new ConflitJarvitel("Preuve étrangère au travail.");
        var (etat, relue, bilan) = await ControlerAsync(bail, preuve.Pilote, preuve.Essai, preuve.Preuve, ct);
        return Conclure(bail, relue, etat, bilan, messageApresVerification);
    }

    private static bool Empreinte(string? s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigitLower);

    private async Task<(EtatJarvitel, PreuveJarvitel, LivraisonJarvitel)> ControlerAsync(ReservationJarvitel bail, string pilote,
        string essai, string? empreinte, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Empreinte(pilote) || !Empreinte(essai) || Transaction((f, _) => Reserve(f, bail).Etat) != Tests)
            throw new ConflitJarvitel("Essai ou étape de vérification invalide.");
        const string outil = "Outils/Jarvitel/Verification/bin/Debug/net10.0/RigV3.Verification.dll";
        if (!File.Exists(outil)) throw new ConflitJarvitel("Vérificateur local absent.");
        var commande = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { outil, empreinte is null ? "livrer" : "verifier", pilote, bail.Suivi,
                             bail.Revision.ToString(CultureInfo.InvariantCulture), essai }
        };
        if (empreinte is not null) commande.ArgumentList.Add(empreinte);
        // Une fois la bascule commencée, laisser l'outil aller jusqu'au contrôle ou au retour arrière.
        using var processus = Process.Start(commande) ?? throw new ConflitJarvitel("Vérificateur indisponible.");
        var sortie = await processus.StandardOutput.ReadToEndAsync();
        await processus.WaitForExitAsync();
        if (processus.ExitCode is not (0 or 3 or 4) || (empreinte is not null && processus.ExitCode != 0))
            throw new ConflitJarvitel($"Livraison non confirmée (code {processus.ExitCode}).");

        using var enveloppe = JsonDocument.Parse(sortie, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var resultat = enveloppe.RootElement.GetProperty("resultat");
        string? Champ(string nom) => resultat.GetProperty(nom).GetString();
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(resultat.GetRawText())));
        if (sha != enveloppe.RootElement.GetProperty("preuve").GetString() || (empreinte is not null && sha != empreinte)
            || Champ("pilote") != pilote || Champ("essai") != essai || Champ("suivi") != bail.Suivi
            || resultat.GetProperty("revision").GetInt32() != bail.Revision)
            throw new ConflitJarvitel("Reçu étranger à l'essai ou illisible.");
        var etat = (processus.ExitCode, Champ("etat")) switch
        {
            (0, "livre_verifie") when Empreinte(Champ("version")) && Champ("servie") == Champ("version") => LivreVerifie,
            (3, "restaure") when Empreinte(Champ("precedente")) && Champ("servie") == Champ("precedente") => RetourArriere,
            (4, "echec_restauration") => Echec,
            _ => throw new ConflitJarvitel("État ou version locale non confirmé.")
        };
        var commandes = resultat.GetProperty("commandes").Deserialize<ControleJarvitel[]>(Json);
        if (commandes is not { Length: > 0 } || !Empreinte(Champ("version")))
            throw new ConflitJarvitel("Reçu de livraison incomplet.");
        return (etat, new(bail.Suivi, bail.Revision, pilote, essai, sha),
            new(pilote, sha, Champ("version")!, Champ("servie"), commandes));
    }

    private DossierJarvitel Conclure(ReservationJarvitel bail, PreuveJarvitel preuve, EtatJarvitel etat,
                                     LivraisonJarvitel bilan, string? message)
        => Transaction((f, maintenant) =>
        {
            // Le déclarant peut avoir complété l'échange pendant les tests. Refuser tout reçu périmé.
            var d = Reserve(f, bail);
            if (d.Etat != Tests) throw new ConflitJarvitel("Tests interrompus.");
            var motif = etat switch
            {
                LivreVerifie => "Version livrée contrôlée sur l'instance d'essai.",
                RetourArriere => "Version précédente restaurée et contrôlée.",
                _ => "Échec de la restauration."
            };
            return f[d.Suivi] = Tracer(d with { Reservation = null, Preuves = [.. d.Preuves, preuve] },
                                       maintenant, etat, Automate, motif, message, livraison: bilan);
        });

    private static void ExigerRevision(DossierJarvitel d, int revision)
    {
        if (d.Revision != revision) throw new ConflitJarvitel("Révision dépassée.");
    }

    private static string Texte(string texte)
        => !string.IsNullOrWhiteSpace(texte) && texte.Trim().Length <= RoutesSupervision.PhraseAuPlus
            ? Nettoyage.Texte(texte.Trim(), RoutesSupervision.PhraseAuPlus)! : throw new ArgumentException("Texte invalide.");

    private static DossierJarvitel Tracer(DossierJarvitel d, DateTimeOffset maintenant, EtatJarvitel etat,
                                         string auteur, string motif, string? message = null,
                                         ConseilJarvitel? conseil = null, LivraisonJarvitel? livraison = null)
        => d with
        {
            Etat = etat,
            Carnet = [.. d.Carnet, new(maintenant, d.Revision, etat, auteur, Texte(motif))
                { Conseil = conseil, Livraison = livraison }],
            Messages = message is null ? d.Messages : [.. d.Messages, new(maintenant, SourceJarvitel.Jarvitel, Texte(message))]
        };

    // Le verrou interprocessus ne porte jamais sur le fichier remplacé. Une interruption avant le renommage
    // laisse l'ancienne version intacte. Une lecture corrompue ne doit jamais recréer une file vide.
    private T Transaction<T>(Func<Dictionary<string, DossierJarvitel>, DateTimeOffset, T> operation)
    {
        var rep = Directory.CreateDirectory(dossier);
        if (rep.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Répertoire redirigé.");
        using var verrou = Verrouiller();
        var chemin = Path.Combine(dossier, "suivis.json");
        Dictionary<string, DossierJarvitel> f;
        try
        {
            f = JsonSerializer.Deserialize<Dictionary<string, DossierJarvitel>>(File.ReadAllBytes(chemin), Json)
                ?? throw new JsonException("File invalide.");
        }
        catch (FileNotFoundException) { f = []; }

        var avant = f.ToArray();
        var maintenant = horloge.GetUtcNow();
        foreach (var (cle, d) in avant)
            if (d.Reservation is { } bail && bail.Expiration <= maintenant)
                f[cle] = Tracer(d with { Reservation = null }, maintenant, Attente, Automate, "Réservation expirée.");

        var resultat = operation(f, maintenant);
        if (avant.Length == f.Count && avant.All(x => ReferenceEquals(x.Value, f[x.Key]))) return resultat;

        var temporaire = Path.Combine(dossier, Path.GetRandomFileName());
        using (var sortie = new FileStream(temporaire, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(sortie, f, Json);
            sortie.Flush(flushToDisk: true);
        }
        File.Move(temporaire, chemin, overwrite: true);
        return resultat;
    }

    private FileStream Verrouiller()
    {
        var debut = Stopwatch.StartNew();
        var chemin = Path.Combine(dossier, "suivis.lock");
        while (true)
        {
            try { return new FileStream(chemin, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException e) when ((e.HResult & 0xffff) is 32 or 33 && debut.Elapsed < TimeSpan.FromSeconds(2))
            {
                Thread.Sleep(10);
            }
        }
    }
}
