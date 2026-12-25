using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using SocleCourrielsCheck;

// Section « ECHANGES JUDICIAIRES », LES COURRIELS D'INFORMATION (Serveur\Socle\Echanges\CourrielsEchanges.cs), lot 29 du plan-9ec7f16d. Les sections « avocats »,
// « tribunal » et « annonces » integrent de vrais dossiers avec un serveur de messagerie jetable du poste (127.0.0.1) : ici, ce qu'il a recu.
//   A. un courriel par demande ou saisine integree, aucun pour celles qui n'en ont pas ;
//   B. chaque phrase remise est lue dans le code de RIG v2, aux noms, numeros et dates pres ;
//   C. les adresses : le greffe, l'assistance, le journal ; rien sans expediteur.
internal static partial class BancJudiciaire
{
    private const string Expediteur = "edi@banc.local", AuGreffe = "greffe@banc.local", ALAssistance = "assistance@banc.local", AuPrestataire = "prestataire@banc.local";

    private static ServeurSmtpJetable messagerie = null!;

    private static ServiceCourriels Boite(Banc b)
    {
        var commune = new BaseRig(b.ChaineCommune);
        return new(new OptionsCourriels { Remise = OptionsCourriels.RemiseSmtp, SmtpHote = "127.0.0.1", SmtpPort = messagerie.Port }, new CatalogueGreffes(commune, Configuration()), commune, NullLogger<ServiceCourriels>.Instance);
    }

    private static (string, string?)[] AdressesDuBanc(string section) =>
        [($"Echanges:{section}:CourrielExpediteur", Expediteur), ($"Echanges:{section}:{Greffe}:CourrielInfo", AuGreffe), ($"Echanges:{section}:CourrielAssistance", ALAssistance), ($"Echanges:{section}:{Greffe}:CourrielPrestataire", AuPrestataire)];

    private static async Task CourrielsAsync(Banc b, string sourcesV2, Action<bool, string> exigerBrut, string? seul)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "Courriels : " + quoi);
        var envoyes = await Lire(b.Greffe, "SELECT * FROM soc.CourrielEnvoye ORDER BY Id");
        string S(Dictionary<string, object?> e) => (string)e["Sujet"]!;
        string T(Dictionary<string, object?> e) => (string)e["Corps"]!;
        var traces = (await Lire(b.Greffe, "SELECT DISTINCT Etape FROM soc.TraceEnvoi")).Select(t => (string)t["Etape"]!).ToList();
        Exiger(envoyes.Count > 0 && messagerie.Recus.Count == envoyes.Count && messagerie.Recus.All(r => r.De.Contains(Expediteur, StringComparison.Ordinal)), $"{messagerie.Recus.Count} courriels reçus par le serveur jetable du poste, tous tracés ({string.Join(", ", traces)})");

        // --- A et C. Combien, et a qui.
        int Nombre(string motif) => envoyes.Count(e => Regex.IsMatch(S(e), motif));
        int A(string adresse) => messagerie.Recus.Count(r => r.Pour.Any(p => p.Contains(adresse, StringComparison.Ordinal)));
        if (seul is null or "avocats")
        {
            var (enr, ins, ren, cnc) = (Nombre("^Demande enrôlement RPJC"), Nombre("^Demande (d'inscription|de modification) d'un mandataire"), Nombre(@"^Demande de renvoi RPJC \d"), Nombre("^(Transmission|Rejet automatique transmission) conclusions"));
            Exiger(enr >= Tirage && ins > 0 && ren >= Tirage && cnc >= Tirage, $"avocats : {enr} enrôlements, {ins} inscriptions (une inscription rejetée d'office n'en a pas), {ren} renvois, {cnc} conclusions dits au greffe ; {Nombre("^REJET EXTELIA")} rejet de la plateforme et {Nombre("^(Info|Erreur MAJ)")} renvoi à vérifier dits à l'assistance");
        }
        if (seul is null or "tribunal")
            Exiger(Nombre("^Demande \".*\" du Tribunal Digital") >= Tirage && Nombre("^Problème \"") == 1, $"tribunal digital : {Nombre("^Demande \".*\" du Tribunal Digital")} saisines dites au greffe, {Nombre("^Problème \"")} affaire introuvable à l'assistance");
        if (seul is null or "annonces")
            Exiger(Nombre("Envoi des annonces légales") >= Tirage && Nombre("^Intégration de") == 1 && Nombre("^ATTENTION") == 1 && Nombre($"^{Greffe} - ATTENTION") == 1,
                $"annonces légales : {Nombre("Envoi des annonces légales")} bordereaux annoncés au journal et à son prestataire, un seul courriel pour tous les retours d'un passage, un retour déjà reçu dit au greffe et à l'assistance");
        Exiger(A(AuGreffe) + A(ALAssistance) + A(AuPrestataire) >= envoyes.Count, $"adresses : {A(AuGreffe)} au greffe, {A(ALAssistance)} à l'assistance, {A(AuPrestataire)} au prestataire du journal");

        // --- B. Les mots de RIG v2. Le code source dit les phrases, les donnees le reste.
        var metier = Path.Combine(sourcesV2, "Edi", "DLL", "EdiMetier");
        var source = string.Concat(new[] { "EdiRPJC", "EdiRPJCEnr", "EdiRPJCIns", "EdiRPJCRen", "EdiRPJCTrCnc", "EdiJalJud", "EdiFluxGeneriqueJud" }
            .SelectMany(d => Directory.GetFiles(Path.Combine(metier, d), "*.cs", SearchOption.AllDirectories)).Select(File.ReadAllText)).Replace("\\\"", "\"", StringComparison.Ordinal);
        source = Regex.Replace(source, "\"\\s*\\+\\s*\"", "");
        var journaux = (await Lire(b.Rig, "SELECT DTINS_LIBELLE l FROM DESTINATAIRE_INSTITUTIONNEL WHERE DTINS_LIBELLE <> ''")).Select(l => ((string)l["l"]!).Trim()).ToList();
        // Une phrase au singulier ou au pluriel est montee de plusieurs morceaux dans RIG v2 : chaque morceau y est lu, dans l'ordre, et aucun ne fait moins de cinq lettres.
        bool Lue(string phrase)
        {
            if (phrase.Length == 0 || source.Contains(phrase, StringComparison.Ordinal)) return true;
            for (var n = phrase.Length - 1; n >= 5; n--)
                if (source.Contains(phrase[..n], StringComparison.Ordinal)) return Lue(phrase[n..]);
            return false;
        }
        var absentes = new SortedSet<string>(StringComparer.Ordinal);
        var lues = 0;
        foreach (var e in envoyes)
        {
            // Les donnees : une note d'audience deja la, la liste des differences, la reference d'une inscription, un motif de rejet, le nom d'une saisine.
            var texte = Regex.Replace(T(e), "(DEJA ETE FAITE SUR CET APPEL D'AFFAIRE : ).*|(ancienne valeur = ).*|(Motif du rejet ).*|(motif suivant :\r\n).*", m => m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + m.Groups[4].Value, RegexOptions.Singleline);
            var sujet = Regex.Replace(S(e), "(mandataire RPJC : ).*( - Greffe)", "$1$2");
            var tout = Regex.Replace(sujet + "\r\n" + texte, "\"[^\"]*\" du Tribunal", "\" du Tribunal");
            tout = Regex.Replace(tout.Replace(b.Greffe.Database, "", StringComparison.Ordinal), @"ITPCL\w+\.xml", "1");
            foreach (var j in journaux) tout = tout.Replace(j, "", StringComparison.Ordinal);
            foreach (var phrase in Regex.Split(tout, @"\b[A-Z]?\d[\d/:. ]*|[\r\n()"",;]+").Select(p => p.Trim(' ', '.', '-', ':')).Where(p => p.Length >= 8 && !p.Contains("Tribunal de", StringComparison.Ordinal)))
            {
                lues++;
                if (!Lue(phrase)) absentes.Add(phrase);
            }
        }
        foreach (var p in absentes.Take(12)) Console.WriteLine("INFO  : phrase absente de RIG v2 : " + p);
        Exiger(lues > 50 && absentes.Count == 0, $"{lues} phrases remises, toutes lues dans le code de RIG v2 ({absentes.Count} absentes)");

        // --- C, suite. L'interrupteur.
        var avant = messagerie.Recus.Count;
        var unCourriel = CourrielsEchanges.Enrolement(Greffe, "BANC", "1", DateTime.Now);
        var sansExpediteur = await CourrielsEchanges.EnvoyerAsync(Boite(b), Greffe, "Rpva", new(null, AuGreffe, ALAssistance, null, null), [unCourriel], default);
        var sansAdresse = await CourrielsEchanges.EnvoyerAsync(Boite(b), Greffe, "Rpva", new(Expediteur, null, null, null, null), [unCourriel], default);
        Exiger(messagerie.Recus.Count == avant && sansExpediteur.Count == 0 && sansAdresse.Count == 0, "éteint par défaut : sans expéditeur, ou sans adresse du greffe, rien ne part");
        var refuse = await CourrielsEchanges.EnvoyerAsync(Boite(b), Greffe, "Rpva", new(Expediteur, "refuse@banc.local", null, null, null), [unCourriel], default);
        Exiger(refuse.Count == 1 && refuse[0].Contains("non envoyé", StringComparison.Ordinal), "un courriel refusé par la messagerie se dit et n'annule rien");
        messagerie.Recus.Clear();
        await Lire(b.Greffe, "DELETE FROM soc.CourrielEnvoye");
    }
}
