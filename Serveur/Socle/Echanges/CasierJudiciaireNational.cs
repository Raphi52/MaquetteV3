using System.Data;
using System.Globalization;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// LE CASIER JUDICIAIRE NATIONAL (lot 17 du plan-9ec7f16d). SOURCE (RIG v2) : Edi\DLL\EdiMetier\EdiCasierJudiciaire (EDI « CASIER_JUD »), l'extrait B2 des inscrits.
//   DEMANDE : chaque casier a envoyer (Etat = '1', hors evenement de procedure) devient une ligne a largeur fixe (403 caracteres) d'un fichier
//   « NCJ-TF-B2_<date>_INTERGREFFE » ; RETOUR : un fichier de rejets (lignes de 413) ou de reponses (440) dit pour chaque demande : rejetee, neant, a communiquer au juge.
// ECARTS : RIG v2 reunit tous les greffes dans un fichier du soir, la V3 en fait un par greffe (meme format, l'en-tete compte ses lignes) ; les trois listes
// papier (reponses, rejets, agents commerciaux sans casier, processus TRCJNRET) ne partent plus d'elles-memes, comme dans RIG v2 2026.6.5 : la reponse va au dossier numerique
// (CasierDossierNumerique.cs) et le rejet garde ses motifs sur la demande ; l'ecran « Retours du casier judiciaire » les edite encore a la demande (EcrivainRetoursCasier.cs) ; les initiales de l'agent apres le service manquent (elles
// ne sont pas reprises dans la V3) ; une ligne de retour inconnue est dite au journal et n'arrete plus tout le fichier.
public static class CasierJudiciaireNational
{
    public const string CodeEdi = "CASIER_JUD";
    private const int LongueurDemande = 403, LongueurRejet = 413, LongueurReponse = 440, LongueurEnteteRejet = 26;
    private const string AEnvoyer = "1", AVerifierGreffe = "2", ACommuniquerJuge = "3", EnCours = "5", Neant = "8";

    /// <summary>Encoding.GetEncoding(1251) puis ASCII : « é » devient « e », un caractere sans equivalent « ? » (ModuleCasierJudiciaire.FormatData).</summary>
    private static readonly Encoding Cyrillique = CodePagesEncodingProvider.Instance.GetEncoding(1251)!;

    private static string Case(string? texte, int longueur)
    {
        var net = Encoding.ASCII.GetString(Cyrillique.GetBytes(texte ?? ""));
        return net.Length > longueur ? net[..longueur] : net.PadRight(longueur);
    }

    /// <summary>LIBELLE_ERREUR de la base EDI de RIG v2, EDI « CASIER_JUD » (lue le 23/12/2026).</summary>
    private static readonly Dictionary<string, string> Anomalies = new()
    {
        ["01"] = "Demandeur obligatoire", ["03"] = "Demandeur inconnu", ["08"] = "Demandeur non habilité", ["10"] = "Motif inexistant", ["11"] = "Nom patronymique obligatoire", ["12"] = "Nom patronymique alphabétique",
        ["13"] = "Prénom obligatoire", ["14"] = "Prénoms alphabétiques", ["15"] = "Jour de naissance obligatoire", ["16"] = "Mois de naissance obligatoire", ["17"] = "Format jour de naissance", ["18"] = "Format mois de naissance",
        ["19"] = "Format année de naissance", ["20"] = "Sexe 'M' ou 'F'", ["22"] = "Ville étrangère alphabétique", ["25"] = "Date de naissance postérieure à date du jour", ["33"] = "Nom d'usage alphabétique",
        ["34"] = "Code INSEE naissance inconnu", ["35"] = "Code INSEE naissance interdit", ["36"] = "Code pays ou code INSEE obligatoires", ["37"] = "Code pays et code INSEE exclusifs", ["38"] = "Code pays inconnu",
        ["40"] = "Format date de naissance", ["41"] = "Format date de naissance", ["43"] = "Code pays interdit", ["49"] = "Nom père alphabétique", ["50"] = "Prénom père alphabétique", ["51"] = "Nom mère obligatoire",
        ["52"] = "Prénom mère alphabétique", ["60"] = "Motif non renseigné", ["63"] = "Année de naissance obligatoire", ["64"] = "Sexe obligatoire", ["91"] = "Structure fichier", ["92"] = "Enregistrement de type inconnu",
        ["93"] = "Format enregistrement en-tête", ["94"] = "type de demande erroné", ["95"] = "Différence entre le nombre d'enregistrements annoncés et le nombre d'enregistrement réels", ["96"] = "Caractères non autorisés",
        ["97"] = "Longueur enregistrement erroné",
    };

    internal static IReadOnlyDictionary<string, string> LibellesAnomalies => Anomalies;

    private static string Libelle(string code) => Anomalies.GetValueOrDefault(code, "Code erreur inconnu");

    // ================================================================================================= LA DEMANDE

    public static async Task<bool> DemandesDuesAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 FROM rcs.DemandeCasier WHERE IdEvenement IS NULL AND Etat = @e", baseGreffe);
        cmd.Parameters.AddWithValue("@e", AEnvoyer);
        return await cmd.ExecuteScalarAsync(ct) is not null || (await FluxSortants.AReunirAsync(commune, null, CodeEdi, [greffe], ct)).Count > 0;
    }

    /// <summary>Les champs du flux, dans l'ordre de CasierJudiciaireXml.</summary>
    private static readonly string[] Champs =
    [
        "IdCasierJudiciaire", "IdentifiantDemandeur", "NumGestion", "TypeRC", "NumChrono", "Service", "CodeMotifDemande", "NomPatronymique", "Prenoms", "NomUsageOuEpouse", "DateNaissance", "DateNaissanceNc",
        "VilleEtrangere", "CodeINSEE", "CodeISOPaysNaissance", "Sexe", "NomPere", "PrenomPere", "NomMere", "PrenomMere", "CodeAnomalie", "LibelleAnomalie", "Reponse", "idFlusor",
    ];

    /// <summary>Le flux d'une demande (CasierJudiciaireXml serialise) ; null si le casier n'existe pas.</summary>
    internal static async Task<Dictionary<string, string>?> ComposerAsync(SqlConnection baseGreffe, string greffe, int casier, int idFlux, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT c.*, d.NumeroGestion, d.TypeRcs, g.CodeCasierJudiciaire AS Demandeur, p.CodeNumerique AS Pays
            FROM rcs.DemandeCasierNommee AS c LEFT JOIN rcs.Action AS a ON a.Id = c.IdAction LEFT JOIN rcs.Dossier AS d ON d.Id = a.IdDossier
            LEFT JOIN ref.Greffe AS g ON g.Code = @g LEFT JOIN ref.Pays AS p ON p.Code = c.PaysNaissance
            WHERE c.Id = @id
            """, baseGreffe);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@id", casier);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        string T(string colonne) => r[colonne] is DBNull ? "" : Convert.ToString(r[colonne], CultureInfo.InvariantCulture)!;
        var motif = T("Registre") is { Length: > 0 } m ? m : "IRC";
        return new Dictionary<string, string>
        {
            ["IdCasierJudiciaire"] = casier.ToString(CultureInfo.InvariantCulture), ["IdentifiantDemandeur"] = T("Demandeur"), ["NumGestion"] = T("NumeroGestion"), ["TypeRC"] = T("TypeRcs"), ["NumChrono"] = T("Numero"),
            ["Service"] = motif switch { "IRC" => "REGISTRE DU COMMERCE", "IRAC" => "AGENTS COMMERCIAUX", _ => "INCONNU" }, ["CodeMotifDemande"] = motif, ["NomPatronymique"] = T("Patronyme"),
            ["Prenoms"] = T("Prenoms"), ["NomUsageOuEpouse"] = T("NomUsage"),
            // La date nulle de RIG v2 (DBDateTime.ValeurNull).
            ["DateNaissance"] = (r["DateNaissance"] as DateTime? ?? new DateTime(1800, 1, 1)).ToString("s", CultureInfo.InvariantCulture), ["DateNaissanceNc"] = T("NaissanceNonControlee"),
            ["VilleEtrangere"] = T("Nationalite") is "" or "FRA" ? "" : T("LieuNaissance"), ["CodeINSEE"] = T("CommuneNaissance"), ["CodeISOPaysNaissance"] = T("PaysNaissance") == "FRA" ? "000" : T("Pays"), ["Sexe"] = T("Sexe"),
            ["NomPere"] = T("NomPere"), ["PrenomPere"] = T("PrenomsPere"), ["NomMere"] = T("NomMere"), ["PrenomMere"] = T("PrenomsMere"), ["CodeAnomalie"] = "", ["LibelleAnomalie"] = "", ["Reponse"] = "",
            ["idFlusor"] = idFlux.ToString(CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Le XmlSerializer de .NET Framework : la declaration sans encodage, xsd avant xsi, « &lt;Champ /&gt; » pour un texte vide.</summary>
    internal static byte[] Ecrire(IReadOnlyDictionary<string, string> flux)
    {
        var sb = new StringBuilder("<?xml version=\"1.0\"?>\r\n<CasierJudiciaireXml xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\r\n");
        foreach (var champ in Champs)
            sb.Append("  ").Append(new System.Xml.Linq.XElement(champ, flux[champ].Length == 0 ? null : flux[champ])).Append("\r\n");
        return new UTF8Encoding(false).GetBytes(sb.Append("</CasierJudiciaireXml>").ToString());
    }

    internal static Dictionary<string, string> Lire(byte[] flux)
    {
        var racine = MessagesExtelia.Lire(flux).DocumentElement!;
        return Champs.ToDictionary(c => c, c => MessagesExtelia.Valeur(racine, c));
    }

    /// <summary>La ligne d'une demande dans le fichier (ConstruireFichier) : 403 caracteres.</summary>
    internal static string Ligne(IReadOnlyDictionary<string, string> f, string greffe)
    {
        var naissance = f["DateNaissanceNc"].Length > 0 ? f["DateNaissanceNc"] : DateTime.Parse(f["DateNaissance"], CultureInfo.InvariantCulture).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        return "2" + string.Concat(new (string Valeur, int Longueur)[]
        {
            (f["IdentifiantDemandeur"], 15), (f["NumChrono"] + (f["NumGestion"].Length > 0 ? "-" + f["NumGestion"] : ""), 24), ($"{greffe}-{f["IdCasierJudiciaire"]}-{f["idFlusor"]}", 32), (f["Service"], 32),
            (f["CodeMotifDemande"], 5), (f["NomPatronymique"], 30), (f["Prenoms"], 62), (f["NomUsageOuEpouse"], 30), (naissance, 8), (f["VilleEtrangere"], 45), (f["CodeINSEE"], 5), (f["CodeISOPaysNaissance"], 3), (f["Sexe"], 1),
            (f["NomPere"], 30), (f["PrenomPere"], 25), (f["NomMere"], 30), (f["PrenomMere"], 25),
        }.Select(c => Case(c.Valeur, c.Longueur)));
    }

    private static string Reference(IReadOnlyDictionary<string, string> f)
        => FluxEntrants.Couper($"{f["CodeMotifDemande"]} / {(f["NomPatronymique"] + " " + f["Prenoms"]).Trim()}{(f["NumGestion"].Length > 0 ? " / " + f["NumGestion"] : "")}", FluxEntrants.LongueurReference)!;

    /// <summary>ExtraireRig puis ConstruireFichier : les casiers a envoyer, un fichier depose et NON ENVOYE. Rend son chemin (null : rien a demander).</summary>
    public static async Task<(string? Chemin, int Demandes)> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, string? idfCft, string dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
    {
        var casiers = new List<int>();
        await using (var cmd = new SqlCommand("SELECT Id FROM rcs.DemandeCasier WHERE IdEvenement IS NULL AND Etat = @e ORDER BY Id", baseGreffe))
        {
            cmd.Parameters.AddWithValue("@e", AEnvoyer);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) casiers.Add(r.GetInt32(0));
        }
        foreach (var casier in casiers)
        {
            var le = maintenant();
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            // Le numero du flux est dans la demande : inscrit d'abord, rempli ensuite.
            var idFlux = await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, casier, EtatsFluxSortant.Extrait, null, "XML", null, null, le, ct);
            var flux = await ComposerAsync(baseGreffe, greffe, casier, idFlux, ct) ?? throw new InvalidOperationException($"Impossible de charger le casier judiciaire d'id {casier} sur le greffe {greffe}");
            if (flux["IdentifiantDemandeur"].Length == 0) throw new InvalidOperationException($"Le greffe {greffe} n'a pas de code au casier judiciaire (ref.Greffe.CodeCasierJudiciaire) : aucune demande ne part.");
            await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, casier, EtatsFluxSortant.Extrait, Ecrire(flux), "XML", Reference(flux), null, le, ct);
            await using (var maj = new SqlCommand("UPDATE rcs.DemandeCasier SET EnvoyeeLe = @le, Etat = @e WHERE Id = @id", baseGreffe))
            {
                maj.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = le });
                maj.Parameters.AddWithValue("@e", EnCours);
                maj.Parameters.AddWithValue("@id", casier);
                await maj.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
        }

        await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
        {
            var flux = await FluxSortants.AReunirAsync(commune, tx, CodeEdi, [greffe], ct);
            if (flux.Count == 0) return (null, 0);
            var le = maintenant();
            var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, CodeEdi, "TXT", idfCft, le, ct);
            var texte = new StringBuilder("1").Append(Case($"0000-{idFichier}", 12)).Append("02").Append(flux.Count.ToString("D5", CultureInfo.InvariantCulture)).Append("\r\n");
            foreach (var f in flux)
                texte.Append(Ligne(Lire(f.Flux), greffe) is { Length: LongueurDemande } ligne ? ligne : throw new InvalidOperationException($"La demande {f.RigId} n'a pas {LongueurDemande} caractères")).Append("\r\n");
            var octets = new UTF8Encoding(false).GetBytes(texte.ToString());
            var nom = $"NCJ-TF-B2_{le.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)}_INTERGREFFE";
            Directory.CreateDirectory(dossierSortie);
            var chemin = Path.Combine(dossierSortie, nom);
            await FluxSortants.FinirFichierAsync(commune, tx, idFichier, nom, octets, chemin, [.. flux.Select(f => f.Id)], le, ct);
            await File.WriteAllBytesAsync(chemin, octets, ct);
            await tx.CommitAsync(ct);
            return (chemin, flux.Count);
        }
    }

    // ================================================================================================= LE RETOUR

    /// <summary>TraiterFichier : un flux par ligne de rejet ou de reponse, rattache a sa demande ; un rejet du fichier entier met le fichier envoye en erreur.
    /// Rend le refus (null : pris) et ce qu'il faut dire.</summary>
    public static async Task<(string? Refus, IReadOnlyList<string> ADire)> RecevoirAsync(SqlConnection commune, string nom, byte[] contenu, string? origine, DateTime maintenant, CancellationToken ct)
    {
        var aDire = new List<string>();
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        if (await MessagesExtelia.DejaRecuAsync(commune, tx, CodeEdi, contenu, ct) is not null) return (null, aDire);
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, CodeEdi, nom, "TXT", contenu, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        string? erreur = null, inconnue = null;
        await tx.SaveAsync("flux", ct);
        try
        {
            using var lecteur = new StringReader(Encoding.UTF8.GetString(contenu).TrimStart('\uFEFF'));
            var lignes = new List<string>();
            while (lecteur.ReadLine() is { } l) lignes.Add(l);
            var entete = lignes.FirstOrDefault() ?? throw new InvalidDataException("Le fichier ne contient aucune ligne.");
            if (entete.Length is not (LongueurEnteteRejet or LongueurReponse)) throw new InvalidDataException($"Le type d'entête de fichier n'a pas pu être déterminé (taille = {entete.Length}).");
            var rejets = entete.Length == LongueurEnteteRejet;
            if (rejets && !entete[1..13].Contains('-')) throw new InvalidDataException("L'entête de fichier n'a pas pu être décodée car le symbole '-' est introuvable.");
            if (lignes.Count == 1)
            {
                var fautes = rejets ? string.Join("\r\n", new[] { entete[20..22], entete[22..24], entete[24..26] }.Where(Anomalie).Select(c => $"{Libelle(c)} (code anomalie n°{c})")) : "";
                var numero = rejets ? entete[1..13].Trim().Split('-', 2)[1].Trim() : "";
                await using var cmd = new SqlCommand("UPDATE edi.FichierSortant SET Etat = @e, Erreur = @m WHERE Id = @id AND CodeEdi = @edi", commune, tx);
                cmd.Parameters.AddWithValue("@e", EtatsFichierSortant.ErreurConstruction);
                cmd.Parameters.AddWithValue("@m", $"Le fichier de rejet '{nom}' a signalé une erreur de structure dans ce fichier sortant : {fautes}");
                cmd.Parameters.AddWithValue("@id", int.TryParse(numero, out var id) ? id : 0);
                cmd.Parameters.AddWithValue("@edi", CodeEdi);
                if (await cmd.ExecuteNonQueryAsync(ct) == 0) throw new InvalidDataException($"Rejet d'un fichier sortant non trouvé en base de données : {fautes} / {entete}");
                aDire.Add($"Casier judiciaire : le fichier de demandes n°{numero} est rejeté en entier ({fautes.Replace("\r\n", " ; ")}).");
            }
            foreach (var ligne in lignes.Skip(1).Where(l => l.Length > 0))
            {
                var identifiant = ligne.Length == (rejets ? LongueurRejet : LongueurReponse) ? (rejets ? ligne[40..72] : ligne[52..84]).Trim() : "";
                var (demande, greffe, rigId) = int.TryParse(identifiant.Split('-').ElementAtOrDefault(2), out var idFlux) ? await DemandeAsync(commune, tx, idFlux, ct) : default;
                if (demande is null)
                {
                    aDire.Add($"Casier judiciaire, {nom} : une ligne ne correspond à aucune demande de la V3 (« {identifiant} », {ligne.Length} caractères). Une demande partie de RIG v2 se retrouve dans RIG v2.");
                    continue;
                }
                if (rejets)
                {
                    var codes = Enumerable.Range(0, 5).Select(i => ligne.Substring(403 + 2 * i, 2)).ToList();
                    (demande["CodeAnomalie"], demande["LibelleAnomalie"]) = (string.Concat(codes), string.Join(" - ", codes.Where(Anomalie).Select(Libelle)));
                }
                else if (ligne[415] is '0' or '1') demande["Reponse"] = ligne[415].ToString();
                else
                {
                    // Une reponse inconnue : le fichier est en erreur, les autres lignes sont prises, et cette demande le dira en s'integrant (« -1 », ModuleCasierJudiciaire.GetReponse).
                    demande["Reponse"] = "-1";
                    inconnue = $"Erreur durant la lecture de la réponse associée au flux sortant d'id. {idFlux} (« {ligne[415]} », valeur attendue : 0 ou 1)";
                }
                await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, CodeEdi, greffe!, "XML", Ecrire(demande), rigId,
                    new References().Avec(("Motif", demande["CodeMotifDemande"]), ("Identite", $"{demande["NomPatronymique"]} {demande["Prenoms"]}".Trim()), ("NumDossier", demande["NumGestion"])).ToString(), maintenant, ct);
            }
        }
        catch (Exception e) when (e is InvalidDataException or XmlException)
        {
            await tx.RollbackAsync("flux", ct);
            (erreur, aDire) = (e.Message, []);
        }
        erreur ??= inconnue;
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, maintenant, null, null, ct);
        await tx.CommitAsync(ct);
        return (erreur, aDire);
    }

    private static bool Anomalie(string code) => code.Trim() is { Length: > 0 } and not "00";

    private static async Task<(Dictionary<string, string>? Demande, string? Greffe, int? RigId)> DemandeAsync(SqlConnection commune, SqlTransaction tx, int idFlux, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Flux, CodeGreffe, RigId FROM edi.FluxSortant WHERE Id = @id AND CodeEdi = @edi AND Flux IS NOT NULL", commune, tx);
        cmd.Parameters.AddWithValue("@id", idFlux);
        cmd.Parameters.AddWithValue("@edi", CodeEdi);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (Lire((byte[])r[0]), r.GetString(1), r[2] as int?) : default;
    }

    /// <summary>IntegrerRig (RIG v2 2026.6.5) : l'etat du casier apres un rejet (a verifier par le greffe, avec ses motifs) ou une reponse (neant, a communiquer au juge), puis son document au dossier
    /// numerique de la formalite (CasierDossierNumerique.cs) ; les dirigeants d'une formalite sont classes ensemble, une fois tous les flux lus.</summary>
    /// <param name="signaler">Recoit l'exception entiere d'un document refuse (SOC-017 CA03) : le bilan n'en porte que la phrase.</param>
    /// <param name="enPdf">La conversion en PDF ; par defaut, celle du dossier numerique.</param>
    internal static async Task<BilanRpva> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, Func<DateTime> maintenant, Action<Exception> signaler, CancellationToken ct, ConversionPdf? enPdf = null)
    {
        var (integres, aDire, groupes) = (0, new List<string>(), new List<(int Passage, List<CasierDossierNumerique.Reponse> Reponses)>());
        async Task ClasserAsync(IReadOnlyList<CasierDossierNumerique.Reponse> reponses, string libelle)
        {
            try
            {
                await CasierDossierNumerique.DeposerAsync(commune, baseGreffe, greffe, reponses, libelle, maintenant, enPdf ?? CasierDossierNumerique.EnPdfAsync, ct);
                integres += reponses.Count;
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                signaler(e);
                // La cause reste aussi sur chaque flux, qui garde son etat « a integrer » : FinirFluxAsync l'efface quand le document est classe.
                foreach (var r in reponses) await FluxEntrants.ModifierFluxAsync(commune, null, r.Flux.Id, null, null, e.Message, ct);
                aDire.Add($"{CodeEdi}, flux {string.Join(", ", reponses.Select(r => r.Flux.Id))} : réponse enregistrée, document pas encore au dossier numérique ({e.Message}) ; nouvel essai au prochain passage");
            }
        }
        foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, CodeEdi, greffe, ct))
        {
            ct.ThrowIfCancellationRequested();
            var le = maintenant();
            var f = Lire(flux.Flux ?? []);
            var references = new References(flux.Reference);
            var id = int.Parse(f["IdCasierJudiciaire"], CultureInfo.InvariantCulture);
            async Task FinirAsync(string? erreur, References r)
            {
                await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, flux.RigId, r.ToString(), erreur, le, ct);
                if (erreur is null) integres++; else aDire.Add($"{CodeEdi}, flux entrant {flux.Id} : {erreur}");
            }
            if (await CasierDossierNumerique.LireAsync(baseGreffe, id, ct) is not { } casier) { await FinirAsync($"Erreur de récupération du casier judiciaire d'id {id} sur le greffe {greffe}", references); continue; }
            var (rejet, connue) = (f["CodeAnomalie"].Length > 0, f["Reponse"] is "0" or "1");
            await using (var cmd = new SqlCommand("UPDATE rcs.DemandeCasier SET RecueLe = @le, Etat = ISNULL(@e, Etat), CodesRejet = @c, LibelleRejet = @l, RejeteeLe = @r WHERE Id = @id", baseGreffe))
            {
                // La date d'une reponse est celle du flux : elle ne bouge pas tant qu'il attend.
                cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = !rejet && connue ? flux.CreeLe : le });
                cmd.Parameters.Add(new SqlParameter("@e", SqlDbType.NVarChar, 2) { Value = rejet ? AVerifierGreffe : f["Reponse"] switch { "0" => Neant, "1" => ACommuniquerJuge, _ => DBNull.Value } });
                cmd.Parameters.Add(new SqlParameter("@c", SqlDbType.VarChar, 10) { Value = rejet ? f["CodeAnomalie"] : DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@l", SqlDbType.NVarChar, 500) { Value = rejet ? FluxEntrants.Couper(f["LibelleAnomalie"], 500)! : DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@r", SqlDbType.DateTime) { Value = rejet ? le : DBNull.Value });
                cmd.Parameters.AddWithValue("@id", id);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            if (rejet) { await FinirAsync(null, references.Avec(("Reponse", "Rejet"))); continue; }
            if (!connue) { await FinirAsync($"Casier id {id} : réponse du casier national « {f["Reponse"]} » non gérée (valeur attendue : 0 ou 1)", references); continue; }

            var reponse = new CasierDossierNumerique.Reponse(flux, f, casier, references);
            switch (casier.Sort)
            {
                case CasierDossierNumerique.Sort.ADifferer: await CasierDossierNumerique.DiffererAsync(commune, reponse, ct); break;
                case CasierDossierNumerique.Sort.AucunDocument: await FinirAsync(null, references.Avec(("Reponse", CasierDossierNumerique.Dit(reponse.AuJuge)))); break;
                case var _ when casier.Empechement is { } empechement:
                    await FinirAsync($"Casier id {id} : {empechement}", references.Avec(("IdDossierRcs", casier.DossierAction?.ToString(CultureInfo.InvariantCulture) ?? references["IdDossierRcs"]), ("NumDossier", casier.GestionAction.Length > 0 ? casier.GestionAction : references["NumDossier"])));
                    break;
                case var _ when !reponse.AuJuge && f["CodeMotifDemande"].Equals("IRAC", StringComparison.OrdinalIgnoreCase): await ClasserAsync([reponse], $"Retour casier {references["Identite"]} (néant)"); break;
                default:
                    var groupe = groupes.Find(g => g.Passage == casier.Passage).Reponses;
                    if (groupe is null) groupes.Add((casier.Passage!.Value, groupe = []));
                    groupe.Add(reponse);
                    break;
            }
        }
        foreach (var (_, reponses) in groupes)
        {
            ct.ThrowIfCancellationRequested();
            await ClasserAsync(reponses, CasierDossierNumerique.LibelleGroupe);
        }
        return new BilanRpva(integres, aDire.Count, aDire);
    }
}

/// <summary>LE CASIER JUDICIAIRE. ETEINT PAR DEFAUT : a remplir pour l'allumer, « Echanges:CasierJudiciaire:Greffes », DossierReception, IdfCft.</summary>
public sealed class EchangeCasierJudiciaire(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                            ILogger<EchangeCasierJudiciaire> log) : EchangeJudiciaire(catalogue, commune, numeros, journal, supervision, configuration, log)
{
    public const string NomTraitement = "echanges-casier-judiciaire";

    public override string Nom => NomTraitement;
    protected override string Section => "CasierJudiciaire";

    /// <summary>Un retour porte les demandes de tous les greffes : le premier greffe actif le prend, chacun integre les siennes.</summary>
    protected override bool EstDuGreffe(string nomFichier, string greffe) => true;

    protected override Task<bool> AIntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => FluxEntrants.FluxAIntegrerAsync(commune, CasierJudiciaireNational.CodeEdi, greffe, ct);
    protected override Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => CasierJudiciaireNational.DemandesDuesAsync(commune, baseGreffe, greffe, ct);

    protected override async Task<string?> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string chemin, CancellationToken ct)
    {
        var (refus, aDire) = await CasierJudiciaireNational.RecevoirAsync(commune, nom, contenu, chemin, DateTime.Now, ct);
        foreach (var texte in aDire) await DireAsync(greffe, texte);
        return refus;
    }

    protected override async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var bilan = await CasierJudiciaireNational.IntegrerAsync(commune, baseGreffe, greffe, () => DateTime.Now,
            e => Log.LogWarning(e, "Casier judiciaire, greffe {Greffe} : document non classé au dossier numérique", greffe), ct);
        if (bilan.Integres > 0) Log.LogInformation("Casier judiciaire, greffe {Greffe} : {Integres} réponses et rejets intégrés", greffe, bilan.Integres);
        return bilan.ADire;
    }

    protected override async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var (chemin, demandes) = await CasierJudiciaireNational.PreparerAsync(commune, baseGreffe, greffe, Reglage("IdfCft"), DossierSortie, () => DateTime.Now, ct);
        if (chemin is not null) Log.LogInformation("Casier judiciaire : {Chemin} construit ({Demandes} demandes), non envoyé", chemin, demandes);
        return [];
    }
}
