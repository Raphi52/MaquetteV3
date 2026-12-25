using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES CHIFFRES CLÉS DES COMPTES ANNUELS, REÇUS D'INFOGREFFE (EDI « CHIFFRES_CLES », lot 6 du plan-30d57fd7, 25/12/2026) : le greffe envoie l'image d'un bilan, un prestataire la saisit, et ses
/// montants reviennent chaque nuit, tous greffes ensemble (BILINTERGRF_*). 81 432 bilans pour le greffe 3801 depuis 2025 (EDI_GREFFE_2025). RIG v2 : Edi\DLL\EdiMetier\EdiChiffresCles.
///   1. LE FICHIER : des lignes de 90 caractères ; la colonne 23 dit l'enregistrement (1 le bilan, 2 la dénomination, 3 l'adresse, 4 une ligne de montants). Un bilan = un flux. Une ligne
///      mal formée met SON bilan en erreur, pas le fichier.
///   2. L'INTÉGRATION : le dossier par son numéro de gestion (à défaut son SIREN, s'il est seul), l'exercice par sa date de clôture, le dépôt par son numéro. Les huit chiffres vont sur
///      l'exercice (rcs.Exercice, qui réunit EXERCICE et CHIFFRES_SEUILS), la date de saisie sur l'acte du bilan. Un bilan non saisi (« motif de non-saisie » autre que 00 et 01) pose son motif
///      sur l'acte : il apparaît alors dans l'écran des bilans rejetés (VDCAREJ).
///   3. L'ERREUR dit ce que le greffe a cette année-là, et qui doit corriger (« GREFFE » ou « AMITEL »), au mot près de RIG v2.
/// ÉCARTS VOULUS : l'export et l'origine des chiffres (CHPSL_EXPORT, CHPSL_ORIGINE_INFO), que le modèle neuf n'a pas, ne sont pas écrits ; les trois pièces jointes de contrôle (« Resultats.txt »,
/// anciens et nouveaux chiffres) ne sont pas gardées, la référence du flux dit toujours quels chiffres une seconde saisie a changés ; le mode « Verification » de RIG v2, éteint, n'est pas repris.
/// </summary>
public static class ChiffresClesRecus
{
    public const string Code = "CHIFFRES_CLES";
    private const int LongueurLigne = 90;

    /// <summary>eCodeMotifRejet (RigMetier\Depot\ChiffresSeuils.cs) : pourquoi un bilan n'a pas été saisi. Un code inconnu vaut « 00 ».</summary>
    private static readonly Dictionary<string, string> Motifs = new(StringComparer.Ordinal)
    {
        ["00"] = "Bilan saisi sans anomalie", ["01"] = "Bilan saisi avec des incohérences comptables à la source du document (issues du remettant)", ["02"] = "Actif, Passif ou Compte de Résultat nul",
        ["03"] = "Bilan incomplet (des pages manquent)", ["04"] = "Bilan complet non détaillé (seuls les totaux et sous totaux sont renseignés)", ["05"] = "Bilan reçu en double exemplaire",
        ["06"] = "Bilan intermédiaire - Situation provisoire", ["07"] = "Bilan illisible", ["08"] = "Bilan consolidé", ["09"] = "Déclaration d’impôts", ["10"] = "Document autre que bilan",
        ["11"] = "Bilan de clôture de liquidation", ["12"] = "Société financière", ["13"] = "Société d'assurance", ["14"] = "Société immobilière", ["15"] = "Société étrangère",
        ["16"] = "Le numéro RCS du dépôt ne correspond pas à l'image", ["17"] = "La date de clôture ne correspond pas à l'image", ["18"] = "La devise ne correspond pas à l'image",
        ["A7"] = "Bilans présentant un cadre gris très foncés (dans lesquels sont inscrits en général les totaux)", ["B7"] = "Bilans manuscrits", ["C7"] = "Bilans présentant des caractères trop gras",
        ["D7"] = "Bilans scannés en biais ou qui présentent des pages rognées", ["E7"] = "Bilans numérisés trop clairement (comme une imprimante dont la cartouche est presque vide)", ["F7"] = "Autres",
    };

    private static readonly Dictionary<string, string> Types = new(StringComparer.Ordinal) { ["C"] = "Complet", ["S"] = "Simplifié", ["K"] = "Consolidé", ["B"] = "Banque", ["A"] = "Assurance" };

    /// <summary>Un chiffre clé : sa colonne sur l'exercice, son nom dans la référence, ses postes (code, colonne) d'un bilan simplifié (2033) et complet (2050) -- ChiffreCle.cs, Poste.cs.</summary>
    private sealed record Chiffre(string Colonne, string Nom, (string Poste, int Colonne)[] Simplifie, (string Poste, int Colonne)[] Complet)
    {
        /// <summary>Les postes selon le type du bilan ; « FJ » porte le chiffre d'affaires France, export et total.</summary>
        public (string Poste, int Colonne)[] Postes(string type) => type == "S" ? Simplifie : Complet;
    }

    // Dans l'ordre où RIG v2 les compare (_VerifierChiffres).
    private static readonly Chiffre[] Chiffres =
    [
        new("ChiffreAffaires", "Chiffre d'affaire", [("210", 1), ("214", 1), ("218", 1)], [("FJ", 3)]),
        new("NombreSalaries", "Nombre de salariés", [("376", 1)], [("YP", 1)]),
        new("CapitalSocial", "Capital social", [("120", 3)], [("DA", 1)]),
        new("CapitauxPropres", "Total des capitaux propres", [("142", 3)], [("DL", 1)]),
        new("AutresFondsPropres", "Total autres fonds propres", [], [("DO", 1)]),
        new("TotalActif", "Actif", [("110", 1)], [("CO", 3)]),
        new("Resultat", "Résultat", [("136", 3)], [("HN", 1)]),
    ];

    // ===================================================================== LE FICHIER

    /// <summary>TraiterFichier : un flux par bilan, à son greffe. Un greffe qui n'est pas servi ici ne reçoit rien.</summary>
    public static async Task<(bool Pris, IReadOnlyList<string> Messages)> RecevoirAsync(SqlConnection commune, string nom, byte[] contenu, string? origine, IReadOnlyCollection<string> greffes, DateTime le,
        CancellationToken ct)
    {
        var messages = new List<string>();
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("SELECT TOP (1) Id FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND Etat = @traite AND HASHBYTES('SHA2_256', Contenu) = @h;", commune, tx))
        {
            deja.Parameters.AddWithValue("@edi", Code);
            deja.Parameters.AddWithValue("@traite", EtatsFichierEntrant.Traite);
            deja.Parameters.AddWithValue("@h", SHA256.HashData(contenu));
            if (await deja.ExecuteScalarAsync(ct) is int id) return (false, [$"{Code} : le fichier {nom} a déjà été reçu (fichier {id}), il n'est pas repris"]);
        }
        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, Code, nom, "TXT", contenu, EtatsFichierEntrant.Recu, le, origine, null, null, ct);
        var bilans = Lire(contenu);
        foreach (var (x, erreur) in bilans)
        {
            var greffe = V(x, "CodeGreffe");
            if (greffe.Length == 0) { messages.Add($"{Code} : fichier {nom}, un bilan sans code greffe n'est pas repris. {erreur}"); continue; }
            if (!greffes.Contains(greffe)) continue;
            var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, Code, greffe, "XML", new UTF8Encoding(false).GetBytes(new XDocument(x).ToString()), null, erreur is null ? Reference(x) : null, le, ct);
            if (erreur is null) continue;
            await FluxEntrants.ModifierFluxAsync(commune, tx, flux, EtatsFluxEntrant.ErreurIntegration, null, erreur, ct);
            messages.Add($"{Code} : fichier {nom}, greffe {greffe} : {erreur}");
        }
        var vide = bilans.Count == 0 ? $"Le contenu du fichier texte {nom} est vide." : null;
        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, vide is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, vide, le, null, null, ct);
        await tx.CommitAsync(ct);
        if (vide is not null) messages.Add($"{Code} : {vide}");
        return (vide is null, messages);
    }

    /// <summary>Les bilans du fichier, dans leur ordre ; l'erreur d'un bilan est celle de ses lignes mal formées.</summary>
    internal static List<(XElement Bilan, string? Erreur)> Lire(byte[] contenu)
    {
        var bilans = new List<(XElement Bilan, string? Erreur)>();
        XElement? bilan = null;
        var erreurs = new StringBuilder();
        void Clore()
        {
            if (bilan is not null) bilans.Add((bilan, erreurs.Length > 0 ? erreurs.ToString() : null));
            erreurs.Clear();
        }
        foreach (var ligne in FluxSortants.Ansi.GetString(contenu).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 22))
        {
            var genre = ligne[22];
            if (genre == '1')
            {
                Clore();
                bilan = new XElement("Bilan");
            }
            if (bilan is null) continue;
            if (ligne.Length != LongueurLigne)
            {
                if (genre is >= '1' and <= '4')
                    erreurs.AppendLine($"- {genre switch { '1' => "La ligne contenant les informations du bilan", '2' => "La ligne contenant la désignation de l'entreprise", '3' => "La ligne contenant l'addresse de l'entreprise", _ => "Une ligne contenant des montants" }} n'a pas le bon nombre de caractères ({ligne.Length} au lieu de {LongueurLigne}) : {ligne.Trim()}");
                continue;
            }
            string S(int debut, int longueur) => ligne.Substring(debut, longueur);
            switch (genre)
            {
                case '1':
                    var (type, motif) = (S(74, 1), S(72, 2));
                    bilan.Add(new XElement("CodeGreffe", S(27, 4)), new XElement("Siret", S(0, 14)), new XElement("NumeroGestion", S(37, 10)), new XElement("TypeBilan", type),
                        new XElement("LibelleTypeBilan", Types.GetValueOrDefault(type, "Aucun")), new XElement("TypeBilanConfidentiel", S(79, 1)),
                        // RIG v2 rend toujours ce libellé : son énumération ne lit pas le chiffre reçu.
                        new XElement("LibelleTypeBilanConfi", "Bilan non confidentiel"), new XElement("CodeMotifNonSaisie", motif), new XElement("LibelleMotifNonSaisie", Motifs.GetValueOrDefault(motif, Motifs["00"])),
                        new XElement("NumeroLot", S(23, 4)), new XElement("NumeroChronoDepot", S(31, 6)), new XElement("PremierChiffreNumeroDepot", S(47, 1)), new XElement("CodeActivite", S(48, 4)),
                        new XElement("DateClotureExercice", S(14, 8)), new XElement("DateClotureExerciceN-1", S(52, 8)), new XElement("DureeExerciceN", S(60, 2)), new XElement("DureeExerciceN-1", S(62, 2)),
                        new XElement("DateEnvoiBilan", S(64, 8)), new XElement("CodeDevise", S(75, 3)), new XElement("CodeOrigineDevise", S(78, 1)));
                    break;
                case '2': bilan.Element("NumeroLot")?.AddBeforeSelf(new XElement("DenominationEntreprise", S(23, 60).Trim())); break;
                case '3': bilan.Element("NumeroLot")?.AddBeforeSelf(new XElement("AdresseEntreprise", S(23, 60).Trim())); break;
                case '4':
                    var code = V(bilan, "TypeBilan") == "S" ? 3 : 2;
                    bilan.Add(new XElement("LigneSaisies", new XElement("NumeroPage", S(23, 2)), new XElement("CodePoste", S(25, code)),
                        Enumerable.Range(0, 4).Select(i => new XElement("MontantColonne" + (i + 1), Montant(S(25 + code + 15 * i, 15)).ToString(CultureInfo.InvariantCulture)))));
                    break;
            }
        }
        Clore();
        return bilans;
    }

    /// <summary>FormatToMontant : un nombre négatif porte son signe sur son dernier chiffre (« } » 0, « J » 1 ... « R » 9).</summary>
    private static decimal Montant(string recu)
    {
        var signe = recu.IndexOfAny(['}', 'J', 'K', 'L', 'M', 'N', 'O', 'P', 'Q', 'R']);
        if (signe > 0) recu = "-" + recu.Replace(recu[signe], recu[signe] == '}' ? '0' : (char)('1' + recu[signe] - 'J'));
        return decimal.TryParse(recu.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var m) ? m : 0m;
    }

    private static string V(XElement x, string nom) => x.Element(nom)?.Value ?? "";

    private static DateTime? Jour(string aaaammjj) => DateTime.TryParseExact(aaaammjj, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static string Fr(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Reference(XElement x)
    {
        var p = new ParametresV2().Fixer("Siren", V(x, "Siret")[..9]).Fixer("NumGestion", V(x, "NumeroGestion")).Fixer("ChronoDepot", V(x, "NumeroChronoDepot")).Fixer("TypeBilan", V(x, "TypeBilan"));
        if (V(x, "TypeBilanConfidentiel") != "0") p.Fixer("TypeBilanConfi", V(x, "TypeBilanConfidentiel"));
        if (V(x, "CodeMotifNonSaisie") != "00") p.Fixer("MotifNonSaisie", V(x, "CodeMotifNonSaisie"));
        // Une date illisible est, chez RIG v2, sa date nulle : le 01/01/1800.
        return p.Fixer("DateClotureExercice", Fr(Jour(V(x, "DateClotureExercice")) ?? new DateTime(1800, 1, 1))).Fixer("Denomination", V(x, "DenominationEntreprise")).ToString();
    }

    // ===================================================================== L'INTÉGRATION

    private sealed class Refus(string message, bool greffe, bool annule = false) : Exception(message)
    {
        public bool Greffe => greffe;
        public bool Annule => annule;
    }

    private sealed record DepotLu(int Id, string Numero);
    private sealed record ExerciceLu(int Id, DateTime Cloture, bool AvecChiffres, List<DepotLu> Depots);

    /// <summary>IntegrerRig : chaque bilan dans SA transaction ; rend les erreurs.</summary>
    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var f in await FluxEntrants.AIntegrerAsync(commune, Code, greffe, ct))
        {
            ct.ThrowIfCancellationRequested();
            var (etat, erreur, exercice, reference) = (EtatsFluxEntrant.Integre, (string?)null, (int?)null, new ParametresV2(f.Reference));
            await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
            {
                var g = new GesteEnCours(baseGreffe, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
                    new Appelant(0, DematComptesAnnuels.AgentEdi, DematComptesAnnuels.AgentEdi, false, false, false), maintenant(), null!);
                try
                {
                    var x = XDocument.Parse(Encoding.UTF8.GetString(f.Flux ?? []).TrimStart('\uFEFF')).Root!;
                    (exercice, erreur) = await BilanAsync(g, x, reference, ct);
                    if (erreur is not null) etat = EtatsFluxEntrant.ErreurIntegration;
                    await tx.CommitAsync(ct);
                }
                catch (Refus r)
                {
                    await tx.RollbackAsync(ct);
                    (etat, erreur) = r.Annule ? (EtatsFluxEntrant.Annule, "Motif d'annulation : " + r.Message) : (EtatsFluxEntrant.ErreurIntegration, r.Message);
                    reference.Fixer("Correction", r.Greffe ? "Greffe" : "Amitel");
                }
                catch (Exception e) when (e is SqlException or XmlException or FormatException or ArgumentException or OverflowException or InvalidOperationException)
                {
                    if (tx.Connection is not null) await tx.RollbackAsync(CancellationToken.None);
                    (etat, erreur) = (EtatsFluxEntrant.ErreurIntegration, $"Une erreur est survenue durant la lecture du xml contenu dans le flux entrant ({e.Message})");
                }
            }
            await FluxEntrants.FinirFluxAsync(commune, f.Id, etat, exercice, reference.ToString(), erreur, maintenant(), ct);
            if (etat == EtatsFluxEntrant.ErreurIntegration) erreurs.Add($"{Code} : bilan {reference.Lire("NumGestion")} ({reference.Lire("Denomination")}) : {erreur}");
        }
        return erreurs;
    }

    private static async Task<List<object?[]>> LignesAsync(GesteEnCours g, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var lignes = new List<object?[]>();
        await using var r = await g.LireAsync(sql, ct, p);
        while (await r.ReadAsync(ct)) lignes.Add([.. Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? null : r.GetValue(i))]);
        return lignes;
    }

    /// <summary>_GetExercices, et Exercice.DepotsBilans : les dépôts de comptes annuels de TOUS les exercices du dossier clos le même jour.</summary>
    private static async Task<List<ExerciceLu>> ExercicesAsync(GesteEnCours g, int dossier, DateTime cloture, bool memeAnnee, CancellationToken ct)
    {
        var exercices = new List<ExerciceLu>();
        foreach (var e in await LignesAsync(g, $"SELECT Id, DateCloture, CASE WHEN Monnaie IS NULL THEN 0 ELSE 1 END FROM rcs.Exercice WHERE IdDossier = @d AND {(memeAnnee ? "YEAR(DateCloture) = YEAR(@c)" : "DateCloture = @c")} ORDER BY Id DESC",
                     ct, new SqlParameter("@d", dossier), new SqlParameter("@c", cloture)))
        {
            var depots = await LignesAsync(g, """
                SELECT p.Id, RTRIM(p.NumeroDepot) FROM rcs.Depot AS p JOIN rcs.Exercice AS e ON e.Id = p.IdExercice JOIN rcs.CategorieDepot AS c ON c.Code = p.CategorieDepot AND c.EstComptesAnnuels = 1
                WHERE e.IdDossier = @d AND e.DateCloture = @c ORDER BY p.NumeroDepot
                """, ct, new SqlParameter("@d", dossier), new SqlParameter("@c", e[1]));
            exercices.Add(new((int)e[0]!, (DateTime)e[1]!, (int)e[2]! == 1, [.. depots.Select(p => new DepotLu((int)p[0]!, (string)p[1]!))]));
        }
        return exercices;
    }

    /// <summary>_GetInfosErreur : ce que le dossier a cette année-là, et qui doit corriger.</summary>
    private static async Task<Refus> RefuserAsync(GesteEnCours g, string message, int dossier, DateTime cloture, string chrono, CancellationToken ct)
    {
        const string Saut = "\r\n";
        var exercices = await ExercicesAsync(g, dossier, cloture, true, ct);
        var annee = cloture.Year.ToString(CultureInfo.InvariantCulture);
        if (exercices.Count == 0) return new($"{message}{Saut}{Saut}Aucun autre exercice n'a été trouvé en {annee}{Saut}{Saut}-> Correction : AMITEL", false);
        var plusieurs = exercices.Any(e => e.Depots.Count > 1);
        var sansChiffres = exercices.All(e => !e.AvecChiffres);
        var trouves = exercices.SelectMany(e => e.Depots.Select(d => (e.Cloture, d.Numero))).Where(d => d.Numero.Contains("/" + chrono, StringComparison.Ordinal)).ToList();
        var detail = string.Concat(exercices.Select(e => $"{Saut}-> Exercice clos le {Fr(e.Cloture)} (Chiffres clés : {(e.AvecChiffres ? "Oui" : "Non")}" +
            (e.Depots.Count switch { 0 => " - Dépôt : Aucun)", 1 => $" - Dépôt : {e.Depots[0].Numero})", _ => $" - Dépôts : {string.Join(", ", e.Depots.Select(d => d.Numero))})" })));
        var texte = (exercices.Count == 1 ? "1 exercice a été trouvé en " : exercices.Count + " exercices ont été trouvés en ") + annee + detail + Saut + Saut
            + (plusieurs ? $"Au moins un exercice de {annee} possède plusieurs dépots. Vérifier s'il s'agit d'un problème annule/remplace non finalisé.{Saut}" : "")
            + (sansChiffres ? $"Tous les exercices de {annee} sont sans chiffres clés.{Saut}" : "")
            + (trouves.Count > 0 ? $"Au moins un exercice de {annee} possède un dépôt qui correspond au numéro chrono d'Infogreffe (exercice clos le {string.Join(", ", trouves.Where(t => t.Cloture == trouves[0].Cloture).Select(t => Fr(t.Cloture)))}){Saut}" : "");
        var auGreffe = plusieurs || sansChiffres || trouves.Count > 0;
        return new($"{message}{Saut}{Saut}{texte.Trim()}{Saut}{Saut}-> Correction : {(auGreffe ? "GREFFE" : "AMITEL")}", auGreffe);
    }

    private static async Task<(int? Exercice, string? Erreur)> BilanAsync(GesteEnCours g, XElement x, ParametresV2 reference, CancellationToken ct)
    {
        var (type, gestion, chrono, motif) = (V(x, "TypeBilan"), V(x, "NumeroGestion"), V(x, "NumeroChronoDepot"), V(x, "CodeMotifNonSaisie"));
        if (type is not ("C" or "S")) throw new Refus($"Le type de bilan '{type} ({Types.GetValueOrDefault(type, "Aucun")})' n'est pas géré.", false, true);
        if (V(x, "CodeDevise") != "EUR") throw new Refus($"La devise n'est pas de l'EURO ({V(x, "CodeDevise")})", false);
        var dossiers = await LignesAsync(g, "SELECT TOP (1) Id, RTRIM(NumeroGestion) FROM rcs.Dossier WHERE NumeroGestion = @n ORDER BY Id", ct, new SqlParameter("@n", gestion));
        if (dossiers.Count == 0) dossiers = await LignesAsync(g, "SELECT Id, RTRIM(NumeroGestion) FROM rcs.Dossier WHERE Siren = @s", ct, new SqlParameter("@s", V(x, "Siret")[..9]));
        if (dossiers.Count != 1) throw new Refus($"Le dossiers Rcs '{gestion}' n'a pas pu être chargé.", false);
        var dossier = (int)dossiers[0][0]!;
        if (Jour(V(x, "DateClotureExercice")) is not { } cloture) throw new Refus("La date de cloture d'exercice n'a pas pu être récupérée dans le fichier d'Infogreffe.", false);

        var exercices = await ExercicesAsync(g, dossier, cloture, false, ct);
        if (exercices.Count == 0) throw await RefuserAsync(g, $"Aucun exercice du dossier n°{dossiers[0][1]} ne correspond à la date de cloture du {Fr(cloture)}", dossier, cloture, chrono, ct);
        bool Attendu(DepotLu d) => d.Numero.Contains("/" + chrono, StringComparison.Ordinal);
        if (exercices.Count > 1)
        {
            if (exercices.Find(e => e.Depots.Any(Attendu)) is not { } bon)
                throw await RefuserAsync(g, $"{exercices.Count} exercices ont été trouvés rattachés au dossier Rcs correspondant à la date de cloture du {Fr(cloture)} (ids : {string.Join(", ", exercices.Select(e => e.Id))})" +
                    $"\r\n\r\nAucun de ces exercices n'est rattaché à un dépot correspondant au numéro de chrono d'Infogreffe \"{chrono}\"", dossier, cloture, chrono, ct);
            exercices = [bon];
        }
        var exercice = exercices[0];
        if (exercice.Depots.Count == 0) throw await RefuserAsync(g, $"Aucun dépot ne correspond à l'exercice clos le {Fr(cloture)}", dossier, cloture, chrono, ct);
        if (exercice.Depots.Find(Attendu) is not { } depot)
            throw await RefuserAsync(g, exercice.Depots.Count > 1
                ? $"{exercice.Depots.Count} dépots ont été trouvés rattachés à l'exercice clos le {Fr(cloture)} ({string.Join(", ", exercice.Depots.OrderByDescending(d => d.Id).Select(d => d.Numero))}). Aucun de ces dépôts ne correspond au numéro chrono d'Infogreffe \"{chrono}\""
                : $"Le numéro chrono du dépot \"{exercice.Depots[0].Numero}\" rattaché à l'exercice clos le {Fr(cloture)} ne correspond pas au numéro chrono d'Infogreffe \"{chrono}\"", dossier, cloture, chrono, ct);

        var actes = (await LignesAsync(g, "SELECT Id FROM rcs.ActeDepose WHERE IdDepot = @d AND TypeActe = 'BILA'", ct, new SqlParameter("@d", depot.Id))).Select(l => (int)l[0]!).ToList();
        var rejet = motif is not ("00" or "01") && Motifs.ContainsKey(motif);
        var erreur = actes.Count == 1 ? null : "Impossible de déterminer l'acte à mettre en rejet correspondant à la saisie de bilan";
        string? update = null;
        if (!rejet)
        {
            var valeurs = Chiffres.ToDictionary(c => c.Colonne, c => c.Postes(type).Sum(p => Valeur(x, p.Poste, p.Colonne)));
            if (exercice.AvecChiffres)
            {
                var avant = (await LignesAsync(g, $"SELECT {string.Join(", ", Chiffres.Select(c => c.Colonne))} FROM rcs.Exercice WHERE Id = @e", ct, new SqlParameter("@e", exercice.Id)))[0];
                var differents = Chiffres.Where((c, i) => EstDifferent(x, c, type, avant[i] is { } v ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null, valeurs[c.Colonne])).Select(c => c.Nom).ToList();
                update = "true" + (differents.Count == 0 ? "" : $" ({differents.Count} {(differents.Count > 1 ? "chiffres clés" : "chiffre clé")} : {string.Join(", ", differents)})");
            }
            await g.EcrireAsync($"UPDATE rcs.Exercice SET {string.Join(", ", Chiffres.Select(c => $"{c.Colonne} = @{c.Colonne}"))}{(exercice.AvecChiffres ? "" : ", Monnaie = 'EUR', DureeBilan = @duree")} WHERE Id = @e", ct,
                [.. Chiffres.Select(c => new SqlParameter("@" + c.Colonne, c.Colonne == "NombreSalaries" ? (int)valeurs[c.Colonne] : valeurs[c.Colonne])), new("@duree", V(x, "DureeExerciceN")), new("@e", exercice.Id)]);
        }
        if (actes.Count == 1)
            await g.EcrireAsync("""
                UPDATE rcs.ActeDepose SET SaisieBilanTermineeLe = @le, CodeRejetBilan = @code, MotifRejetBilan = @motif, FormePiece = CASE WHEN @code <> '' OR ISNULL(FormePiece, '') <> '' THEN FormePiece ELSE @forme END WHERE Id = @a
                """, ct, new SqlParameter("@le", g.Maintenant), new SqlParameter("@code", rejet ? motif.TrimStart('0') : ""), new SqlParameter("@motif", rejet ? Motifs[motif] : ""),
                new SqlParameter("@forme", type == "S" ? "B33" : "B50"), new SqlParameter("@a", actes[0]));

        reference.Fixer("NumDepot", depot.Numero);
        if (exercice.Depots.Count > 1) reference.Fixer("AnnuleRemplace", "true");
        reference.Fixer("IdDossierRcs", dossier.ToString(CultureInfo.InvariantCulture)).Fixer("IdExercice", exercice.Id.ToString(CultureInfo.InvariantCulture));
        if (rejet) reference.Fixer("IdActeDepose", actes.Count == 1 ? actes[0].ToString(CultureInfo.InvariantCulture) : "????").Fixer("Rejet", $"<{motif}>{Motifs[motif]}");
        if (update is not null) reference.Fixer("Update", update);
        return (rejet ? null : exercice.Id, erreur);
    }

    private static decimal Valeur(XElement x, string poste, int colonne)
        => x.Elements("LigneSaisies").FirstOrDefault(l => V(l, "CodePoste") == poste) is { } ligne ? decimal.Parse(V(ligne, "MontantColonne" + colonne), NumberStyles.Number, CultureInfo.InvariantCulture) : 0m;

    /// <summary>ChiffreCle.Check : la valeur du greffe diffère-t-elle vraiment ? Une valeur absente, en milliers d'euros ou à 5 près ne compte pas.</summary>
    private static bool EstDifferent(XElement x, Chiffre c, string type, decimal? greffe, decimal recue)
    {
        if (greffe is not { } v) return false;
        var codes = c.Simplifie.Concat(c.Complet).Select(p => p.Poste).ToHashSet(StringComparer.Ordinal);
        if (!x.Elements("LigneSaisies").Any(l => codes.Contains(V(l, "CodePoste")))) return v != 0;
        if (v == recue) return false;
        static int Chiffres(decimal d) => Math.Abs((long)d).ToString(CultureInfo.InvariantCulture).Length;
        if (Chiffres(v * 1000) == Chiffres(recue)) return Math.Abs(v * 1000 - recue) > 10;
        return Math.Abs(v - recue) > 5;
    }
}

/// <summary>Le passage des chiffres clés : éteint tant que « Echanges:ChiffresCles:Greffes » est vide ; les fichiers déposés dans « Echanges:ChiffresCles:DossierReception ». Rien n'est envoyé.</summary>
public sealed class EchangeChiffresCles(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:ChiffresCles:Greffes", CleDossier = "Echanges:ChiffresCles:DossierReception", NomTraitement = "echanges-chiffres-cles", ChargeRecevoir = "recevoir", ChargeIntegrer = "integrer";

    public override string Nom => NomTraitement;

    private List<string> EnAttente() => Dossier(CleDossier) is { } d && Directory.Exists(d)
        ? [.. Directory.EnumerateFiles(d).Where(f => Path.GetFileName(f).StartsWith("BILINTERGRF_", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)] : [];

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var dues = new List<string>();
        if (greffe.Code == (await ActifsAsync(ct)).FirstOrDefault() && EnAttente().Count > 0) dues.Add(ChargeRecevoir);
        if (await FluxEntrants.FluxAIntegrerAsync(cn, ChiffresClesRecus.Code, greffe.Code, ct)) dues.Add(ChargeIntegrer);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge == ChargeIntegrer)
        {
            await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
            return await ChiffresClesRecus.IntegrerAsync(cn, baseGreffe, greffe, Maintenant, ct);
        }
        if (charge != ChargeRecevoir) throw ChargeInconnue(charge);
        var (erreurs, actifs) = (new List<string>(), await ActifsAsync(ct));
        foreach (var fichier in EnAttente())
        {
            byte[] contenu;
            try { contenu = await File.ReadAllBytesAsync(fichier, ct); }
            catch (IOException) { continue; }   // encore en cours d'écriture : au passage suivant
            var (pris, messages) = await ChiffresClesRecus.RecevoirAsync(cn, Path.GetFileName(fichier), contenu, fichier, actifs, Maintenant(), ct);
            erreurs.AddRange(messages);
            var rangement = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(fichier)!, pris ? TransportFichiers.DossierTraites : TransportFichiers.DossierRejetes)).FullName;
            File.Move(fichier, Path.Combine(rangement, Path.GetFileName(fichier)), overwrite: true);
        }
        return erreurs;
    }
}
