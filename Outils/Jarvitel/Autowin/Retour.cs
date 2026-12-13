using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Supervision;
using static RigV3.Contrats.Socle.EtatJarvitel;
using static RigV3.Jarvitel.Autowin.PontLocal;

namespace RigV3.Jarvitel.Autowin;

internal sealed record Bilan(bool Ok, string Etat, object? Observations = null, string? Copie = null);
internal sealed record Retour(string Action, string Diagnostic, string? Question = null, string? Message = null,
    string[]? Options = null, int? Recommandation = null, string? Motif = null);

// Pas d'extrait de texte, de pile, de compte, de greffe ou même de numéro de suivi dans le contexte.
// La liste fermée de thèmes est le vocabulaire d'observation du banc, jamais une liste d'actions.
internal static class Synthese
{
    internal static string[] Themes(string texte)
    {
        var t = texte.ToLowerInvariant();
        List<string> themes = [];
        void Ajouter(string nom, string motif)
        {
            if (Regex.IsMatch(t, motif, RegexOptions.CultureInvariant)) themes.Add(nom);
        }
        Ajouter("export", @"\b(export(s|er|ation)?|csv)\b");
        Ajouter("tableur", @"\b(tableur|excel)\b");
        Ajouter("saut de ligne", @"\b(multiligne[s]?|plusieurs lignes|deux lignes|sauts? de ligne|retours? (à la ligne|chariot)|ligne[s]? en trop)\b");
        Ajouter("guillemets", @"\bguillemets?\b");
        Ajouter("séparateur", @"\b(séparateur[s]?|virgule[s]?|colonnes?)\b");
        Ajouter("cellule", @"\b(cellule[s]?|champ[s]?)\b");
        Ajouter("liste", @"\bliste[s]?\b");
        Ajouter("impression", @"\b(imprimer|impression|pdf)\b");
        Ajouter("saisie", @"\b(saisie|saisir)\b");
        Ajouter("blocage", @"\b(bloqu[eé]|fig[eé]|plantage|erreur|échoue|échec)\b");
        Ajouter("choix métier", @"\b(choix|arbitrage|métier|règle|préférence|préférer)\b");
        Ajouter("conserver", @"\b(garder|conserver|préserver|maintenir)\b");
        Ajouter("suspendre", @"\b(suspendre|attendre|refuser|abandonner|sans changement|ne pas modifier)\b");
        return themes.ToArray();
    }
}

internal sealed class Traitement(SuivisJarvitel file, string pilote, bool autoriserCsv)
{
    private const string Composant = "web/src/composants/ListeModerne.tsx";
    private const string Verification = "Outils/Jarvitel/Verification/bin/Debug/net10.0/RigV3.Verification.dll";
    private sealed record Essai(string Id, string Fichier, string Source, string Fonction);
    private sealed record Travail(ReservationJarvitel Bail, string Ticket, Essai? Essai);
    private Travail? actif;
    // Autowin peut rejouer la commande de prise pendant la revue de la même copie.
    // Un nouveau complément arrivé entre-temps appartient à un autre réveil.
    private readonly HashSet<string> executions = new(StringComparer.OrdinalIgnoreCase);
    private (Requete Depot, ReservationJarvitel Bail, Bilan Bilan)? dernier;
    private static readonly Bilan Refus = new(false, "retour refusé ou périmé");

    internal async Task<Bilan> Traiter(Requete requete)
    {
        if (requete.Action == "bilan")
        {
            if (dernier is not { } d || d.Depot != (requete with { Action = "rendre" }) ||
                file.Lire(d.Bail.Suivi) is not { } dossier) return Refus;
            // Le déclarant peut avoir répondu entre la soumission et le contrôle. Retrouver
            // la trace de CETTE révision, sans confondre son état avec celui du nouveau travail.
            var trace = dossier.Carnet.LastOrDefault(t => t.Revision == d.Bail.Revision);
            return d.Bilan.Etat switch
            {
                "précision demandée" when trace is { Etat: Attente, Motif: "Précision demandée." } => d.Bilan,
                nameof(ADecider) when trace?.Etat == ADecider => d.Bilan,
                nameof(LivreVerifie) when trace?.Etat == LivreVerifie &&
                    dossier.Preuves.Any(p => p.Revision == d.Bail.Revision && p.Pilote == pilote) => d.Bilan,
                _ => Refus
            };
        }
        if (requete is { Action: "prendre", Retour: null, Copie: null, Ticket: { } execution } &&
            Guid.TryParseExact(execution, "N", out _)) return await Prendre(execution);

        if (requete.Action != "rendre" || actif is not { } travail || travail.Ticket != requete.Ticket)
            return Refus;

        actif = null; // toute soumission identifiée est consommée, même si les contrôles échouent
        Bilan resultat;
        try
        {
            file.Renouveler(travail.Bail, TimeSpan.FromMinutes(5));
            var retour = JsonSerializer.Deserialize<Retour>(requete.Retour ?? "", Json) ?? throw new JsonException();
            resultat = await Appliquer(travail, retour, requete.Copie);
        }
        catch (Exception e) when (EchecControle(e))
        {
            resultat = Suspendre(travail.Bail, e is ConflitJarvitel ? "La livraison locale ou son contrôle a échoué."
                : "La proposition ne respecte pas les contrôles du pilote.");
        }
        dernier = (requete, travail.Bail, resultat);
        return resultat;
    }

    private static bool EchecControle(Exception e) => e is JsonException or IOException or UnauthorizedAccessException
        or InvalidOperationException or ArgumentException or KeyNotFoundException or FormatException
        or System.ComponentModel.Win32Exception;

    private async Task<Bilan> Prendre(string execution)
    {
        if (dernier is { } soumis && soumis.Depot.Ticket == execution) return new(true, "déjà soumis");
        var dossiers = file.Lister();
        if (executions.Contains(execution) || ReveilJarvitel.Suivant(dossiers) is not { } suivi ||
            file.Reserver(ReveilJarvitel.DureeReservation, suivi.Suivi, suivi.Revision) is not { } bail)
            return new(true, "vide");

        executions.Add(execution);
        try
        {
            // Une détection peut avoir été rattachée entre-temps au fil d'un déclarant.
            var detection = !suivi.Messages.Any(m => m.Source == SourceJarvitel.Declarant);
            var observations = detection ? [Synthese.Themes(suivi.Carnet[0].Motif)]
                : suivi.Messages.Where(m => m.Source == SourceJarvitel.Declarant).Select(m => Synthese.Themes(m.Texte)).ToArray();
            var decision = suivi.Carnet.Zip(suivi.Carnet.Skip(1))
                .LastOrDefault(pair => pair.First.Etat == ADecider && pair.Second.Etat == Attente).Second;
            string[]? choix = decision == null ? null : Synthese.Themes(decision.Motif);
            var sujets = observations.SelectMany(x => x).ToHashSet();
            // Autorisation externe explicite, limitée au cas couvert par le banc de reproduction.
            // Une décision libre n'élargit jamais cette autorisation.
            bool cible = autoriserCsv && sujets.Contains("export") && sujets.Contains("saut de ligne") &&
                !sujets.Overlaps(["impression", "saisie"]) && choix?.Contains("suspendre") != true &&
                (!sujets.Contains("choix métier") || choix?.Contains("conserver") == true);
            var essai = cible ? await Preparer(bail) : null;
            file.Renouveler(bail, ReveilJarvitel.DureeReservation);
            actif = new(bail, execution, essai);
            return new(true, "analyse", new
            {
                origine = detection ? "détection automatique sans déclarant" : "signalement",
                observations = observations.TakeLast(6), choix, questionsPosees = suivi.Messages
                    .Count(m => m.Source == SourceJarvitel.Jarvitel && m.Texte.EndsWith('?')),
                correctionPossible = cible
            }, essai?.Fonction);
        }
        catch (Exception e) when (EchecControle(e))
        {
            return Suspendre(bail, "Impossible de préparer la copie locale et sa base de contrôle.");
        }
    }

    private Bilan Suspendre(ReservationJarvitel bail, string motif)
    {
        try
        {
            file.Avancer(bail, ADecider, motif +
                " Choix 1 : conserver la version en place et examiner le banc. Choix 2 : reprendre sur une nouvelle copie. " +
                "Recommandation : choix 1, aucun résultat fiable ne permet de conclure.",
                "Le contrôle n’a pas abouti. Une décision est nécessaire avant de reprendre.");
            return new(false, nameof(ADecider));
        }
        catch (ConflitJarvitel) { return Refus; } // le nouveau dossier ne doit jamais recevoir cet échec
    }

    private static string Phrase(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte) || texte.Length > 180 || texte != Nettoyage.Texte(texte, 180) ||
            !Regex.IsMatch(texte, @"\A[\p{L}\p{M} ,’'()«»\-–:;.!?""“”]{5,180}\z") ||
            Regex.IsMatch(texte, @"(?i)https?:|www\.|mot de passe|jeton|clé api|cmd\.exe|powershell|javascript:"))
            throw new JsonException("Phrase invalide.");
        return texte.Trim();
    }

    private async Task<Bilan> Appliquer(Travail travail, Retour r, string? copie)
    {
        var bail = travail.Bail;
        var diagnostic = Phrase(r.Diagnostic);
        switch (r)
        {
            case { Action: "question", Message: null, Options: null, Recommandation: null, Motif: null } when copie is null:
                var question = Phrase(r.Question);
                if (!Regex.IsMatch(question, @"\A(Quell?e?s?|Que|Où|Quand|Comment|Pouvez-vous) [\p{L} ,’'\-]+\?\z") ||
                    Regex.IsMatch(question, @"(?i)corrig|livr|répar|résolu|succès|réussi|vérifi|valid|commande|exécut|secret|passe|identif|nom\b|adresse|téléphone|courriel"))
                    throw new JsonException();
                file.Questionner(bail, diagnostic, question);
                return new(true, "précision demandée");

            case { Action: "decision", Question: null, Message: null } when copie is null:
                string motif;
                if (r is { Options: [var a, var b], Recommandation: 1 or 2, Motif: null } &&
                    !string.Equals(Phrase(a), Phrase(b), StringComparison.OrdinalIgnoreCase))
                    motif = $"{diagnostic} Choix 1 : {a} Choix 2 : {b} Recommandation : choix {r.Recommandation}.";
                else if (r is { Options: null, Recommandation: null })
                    motif = $"{diagnostic} Aucune solution fiable. {Phrase(r.Motif)}";
                else throw new JsonException();
                file.Avancer(bail, ADecider, motif, "Une décision est nécessaire. Le suivi reste ouvert.");
                return new(true, nameof(ADecider));

            case { Action: "proposition", Question: null, Options: null, Recommandation: null, Motif: null }
                when travail.Essai is { } essai && copie is { Length: > 0 and <= 2000 }:
                var message = Phrase(r.Message);
                file.Avancer(bail, Correction, diagnostic);
                // Aucun chemin ni commande fournis par le modèle. Le vérificateur refuse tout
                // changement de structure avant de construire ou d'exécuter la page.
                var fonction = copie.TrimEnd().ReplaceLineEndings(essai.Fonction.Contains("\r\n") ? "\r\n" : "\n");
                var proposition = essai.Source.Replace(essai.Fonction, fonction, StringComparison.Ordinal);
                string temp = essai.Fichier + "." + Guid.NewGuid().ToString("N");
                File.WriteAllText(temp, proposition);
                File.Move(temp, essai.Fichier, true);
                file.Avancer(bail, Tests, "Reproduction, tests de l’export, livraison locale et relecture de la preuve.");
                var livre = await file.LivrerAsync(bail, pilote, essai.Id, messageApresVerification: message);
                if (livre.Etat == LivreVerifie) return new(true, nameof(LivreVerifie));
                file.ArbitrerEchec(livre.Preuves[^1]);
                return new(false, nameof(ADecider));

            default: throw new JsonException("Retour non autorisé.");
        }
    }

    private async Task<Essai> Preparer(ReservationJarvitel bail)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { Verification, "preparer", pilote, bail.Suivi, bail.Revision.ToString(CultureInfo.InvariantCulture) }
        };
        using var p = Process.Start(info)!;
        var texte = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) throw new ConflitJarvitel("Préparation refusée.");
        using var doc = JsonDocument.Parse(texte, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var resultat = doc.RootElement;
        var initial = resultat.GetProperty("base");
        var id = resultat.GetProperty("essai").GetString();
        if (id == null || id != Sha(initial.GetRawText()) || initial.GetProperty("pilote").GetString() != pilote ||
            initial.GetProperty("suivi").GetString() != bail.Suivi || initial.GetProperty("revision").GetInt32() != bail.Revision)
            throw new ConflitJarvitel("Base étrangère.");
        var fichier = Path.Combine(resultat.GetProperty("copie").GetString()!, Composant);
        var source = File.ReadAllText(fichier);
        if (Sha(source) != initial.GetProperty("source").GetString()) throw new ConflitJarvitel("Copie périmée.");
        int debut = source.IndexOf("export function texteCsv(", StringComparison.Ordinal);
        int fin = source.IndexOf("\n}", debut, StringComparison.Ordinal);
        if (fin <= debut) throw new ConflitJarvitel("Fonction absente.");
        return new(id, fichier, source, source[debut..(fin + 2)]);
    }

    private static string Sha(string texte) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texte)));
}
