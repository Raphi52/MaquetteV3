using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Import par la plieuse de test. La file du greffe (v2.*) et le centre simulé (dbo.*)
/// résident dans la même base jetable. Une seule transaction couvre donc aussi la panne entre
/// réception et changement de phase. Aucun accès à la connexion des retours.</summary>
public sealed class EnvoiLrar(IConfiguration configuration, BaseRig commune, ILogger<EnvoiLrar> log) : ITraitementDeFond, ITachePlanifiee
{
    public const string CleGreffe = "Echanges:LrarEnvoi:Greffe";
    public const string CleBase = "Echanges:LrarEnvoi:BaseTest";
    public string Nom => "echanges-lrar-envoi-local";
    string ITachePlanifiee.Traitement => Nom;
    private readonly string? actif = configuration[CleGreffe]?.Trim();

    public Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<string>>(greffe.Code == actif && greffe.BaseV3CreeeLe != null ? ["import"] : []);

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        if (element.Charge != "import") throw new InvalidOperationException("Import LRAR inconnu.");
        if (string.IsNullOrEmpty(actif) || element.CodeGreffe != actif) return;
        var bilan = await PasserAsync(DateTime.Now, ct);
        log.LogInformation("Plieuse locale {Greffe} : {Nombre} plis reçus, {Attente} en attente", actif, bilan.Recus, bilan.Attente.Count);
        foreach (var motif in bilan.Attente) log.LogWarning("Plieuse locale {Greffe} : {Motif}", actif, motif);
        if (GreffesGagi(configuration).Length == 0) return;
        await using var cn = await commune.OuvrirAsync(ct);
        foreach (var erreur in await PasserGagiAsync(cn, DateTime.Now, ct)) log.LogWarning("Plieuse locale, greffes GAGI : {Motif}", erreur);
    }

    // Les greffes GAGI n'ont ni base RIG ni fiche au catalogue : le centre local les sert a son passage (PlieuseGagi.cs).
    /// <summary>Les greffes GAGI que le centre local sert, separes par des virgules. Vide : aucun.</summary>
    public const string CleGagi = "Echanges:Gagi:Greffes";

    /// <summary>Le dossier de leurs ZIP « IMPEXT.*.zip », et celui ou vont les reponses. Obligatoires avec <see cref="CleGagi"/>.</summary>
    public const string CleGagiReception = "Echanges:Gagi:DossierReception", CleGagiSortie = "Echanges:Gagi:DossierSortie";

    internal static string[] GreffesGagi(IConfiguration configuration)
        => (configuration[CleGagi] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Un passage pour les greffes GAGI : recevoir et accuser, creer les plis, rendre suivi, statuts et preuves. Rend les erreurs.</summary>
    public async Task<IReadOnlyList<string>> PasserGagiAsync(SqlConnection edi, DateTime maintenant, CancellationToken ct)
    {
        string Dossier(string cle) => configuration[cle] is { Length: > 0 } d ? d.Trim() : throw new InvalidOperationException($"{CleGagi} : {cle} doit dire où sont les fichiers.");
        string reception = Dossier(CleGagiReception), sortie = Dossier(CleGagiSortie);
        var erreurs = new List<string>();
        await using var centre = await OuvrirCentreLocalAsync(ct);
        async Task Deposer(PlieuseGagi.Fichier f)
        {
            Directory.CreateDirectory(sortie);
            await File.WriteAllBytesAsync(Path.Combine(sortie, f.Nom), f.Contenu, ct);
        }
        async Task<string?> Pays(string code)
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) MajusculeSansAccent FROM ref.Pays WHERE CodeInfogreffe=@c ORDER BY Code", centre);
            cmd.Parameters.AddWithValue("@c", code);
            return await cmd.ExecuteScalarAsync(ct) as string;
        }
        if (Directory.Exists(reception))
            foreach (var fichier in Directory.EnumerateFiles(reception, "*.zip").Order(StringComparer.OrdinalIgnoreCase).ToList())
            {
                var (accuse, _, erreur) = await PlieuseGagi.RecevoirAsync(edi, Path.GetFileName(fichier), await File.ReadAllBytesAsync(fichier, ct), fichier, maintenant, ct);
                await Deposer(accuse);
                if (erreur is not null) erreurs.Add($"{Path.GetFileName(fichier)} : {erreur}");
                var rangement = Path.Combine(reception, erreur is null ? DematControlePieces.DossierTraites : DematControlePieces.DossierRejetes);
                Directory.CreateDirectory(rangement);
                File.Move(fichier, Path.Combine(rangement, Path.GetFileName(fichier)), overwrite: true);
            }
        foreach (var greffe in GreffesGagi(configuration))
        {
            erreurs.AddRange((await PlieuseGagi.IntegrerAsync(centre, edi, centre, greffe, Pays, maintenant, ct)).Erreurs);
            await PlieuseGagi.SuivreAsync(centre, edi, centre, greffe, maintenant, ct);
            await PlieuseGagi.StatutsAsync(centre, edi, centre, greffe, maintenant, ct);
            foreach (var f in await PlieuseGagi.ConstruireAsync(edi, greffe, maintenant, ct)) await Deposer(f);
        }
        return erreurs;
    }

    /// <summary>La base du centre simule, sur le poste et jetable : le garde-fou de l'envoi. Aucune autre base n'est acceptee.</summary>
    private async Task<SqlConnection> OuvrirCentreLocalAsync(CancellationToken ct)
    {
        var b = new SqlConnectionStringBuilder(configuration[CleBase]);
        BaseJetable.ExigerServeurLocal(b.ConnectionString);
        if (!Regex.IsMatch(b.DataSource, @"\A127\.0\.0\.1,[0-9]{1,5}\z") || b.FailoverPartner.Length != 0
            || b.AttachDBFilename.Length != 0 || !Regex.IsMatch(b.InitialCatalog, @"\Arigv3_banc_LrarPlieuse_\d{8}_\d{6}_[a-f0-9]{8}\z"))
            throw new InvalidOperationException("La simulation LRAR exige la base jetable LrarPlieuse sur le poste.");
        var cn = new SqlConnection(b.ConnectionString);
        try { await cn.OpenAsync(ct); } catch { await cn.DisposeAsync(); throw; }
        return cn;
    }

    public sealed record Bilan(int Recus, IReadOnlyList<string> Attente);

    public async Task<Bilan> PasserAsync(DateTime maintenant, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(actif)) return new(0, []);
        await using var cn = await OuvrirCentreLocalAsync(ct);
        var attente = await Socle.Editions.CourrierLrar.PreparerAsync(cn, actif, maintenant, ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var centre = new Plieuse(cn, tx, actif);
        await centre.Verrouiller(ct);
        int recus = 0;
        foreach (var file in await centre.Files(ct))
        {
            var pieces = await Lire(cn, tx, file, maintenant, ct);
            var groupe = Guid.NewGuid().ToString().ToUpperInvariant();
            foreach (var pli in Grouper(pieces, file, actif))
            {
                var premiere = pli.Pieces[0];
                try
                {
                    if (!premiere.Ligne) await VerifierCompositionAsync(cn, tx, pli, ct);
                    if (premiere.Ligne && premiere.Processus == "CMD_WEB" && pli.Pieces.Length < 2)
                        throw new InvalidDataException("Commande web incomplète.");
                    if (string.IsNullOrWhiteSpace(premiere.Adresse) || string.IsNullOrWhiteSpace(premiere.Nom))
                        throw new InvalidDataException("Destinataire incomplet.");
                    if (!premiere.Ligne && premiere.Modele == null)
                    {
                        // Importation.cs:202-217. Pas de lettre d'envoi exploitable.
                        await using var erreur = new SqlCommand("""
                            UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='PZ'
                            WHERE DMNED_ID_DMND=@d AND DMNED_DESIGNATION_DESTINATAIRE=@nom AND DMNED_LOT=@lot
                              AND DMNED_PHASE_TRAITEMENT LIKE '%P%'
                            """, cn, tx);
                        erreur.Parameters.AddWithValue("@d", premiere.Demande);
                        erreur.Parameters.AddWithValue("@nom", premiere.Nom);
                        erreur.Parameters.AddWithValue("@lot", premiere.Lot);
                        await erreur.ExecuteNonQueryAsync(ct);
                        throw new InvalidDataException("Lettre sans code maquette (PZ).");
                    }
                    var numero = await Numero(cn, tx, premiere, ct);
                    var id = await centre.Recevoir(pli, file, ct);
                    await Confirmer(cn, tx, pli, id, numero, groupe, file.Nom, maintenant, ct);
                    recus++;
                }
                catch (InvalidDataException ex)
                {
                    // Seulement les refus avant insertion. Toute anomalie d'écriture annule la transaction.
                    attente.Add($"{premiere.Type} {premiere.Id} : {ex.Message}");
                }
            }
        }
        await tx.CommitAsync(ct);
        return new(recus, attente);
    }

    // TraitementEditionPlieuse.DelaiIsExpired:45-69. Le reliquat d'heures est enlevé en premier.
    // AmiDateTime.GetJoursFeries:93 exclut la Pentecôte de sa liste par défaut.
    public static DateTime Seuil(DateTime maintenant, int heures)
    {
        if (heures == 0) return maintenant.AddSeconds(-30);
        static bool Ouvre(DateTime d) => JoursOuvres.EstOuvre(d) || d.Date == JoursOuvres.Paques(d.Year).AddDays(50);
        var jour = maintenant.AddHours(-(heures % 24));
        var reste = heures / 24 + (Ouvre(jour) ? 0 : 1);
        while (reste > 0)
        {
            jour = jour.AddDays(-1);
            if (Ouvre(jour)) reste--;
        }
        return jour;
    }

    internal sealed record FileImport(string Nom, int Lot, string Algo, int Id, int? Garde, bool ParProcessus);
    internal sealed record Piece(int Id, int Demande, string NumDemande, string Processus, DateTime Date, int Affaire, int Dossier,
        string Lot, string? Numero, string Nom, string Adresse, int Mode, string? Modele, string? Document, int Exemplaires,
        bool RectoVerso, string Bac, bool Differe, int? Destinataire, int Traitement, int Ordre, string Reference, string ProcessusEdition)
    {
        public bool Ligne => Destinataire != null;
        public string Type => Ligne ? "LigneEdition" : "DemandeEdition";
    }
    internal sealed record Pli(string Adresse, Piece[] Pieces)
    {
        internal void VerifierLien(int notification, int annexe)
        {
            var lettre = Array.FindIndex(Pieces, p => p.Id == notification);
            var jointe = Array.FindIndex(Pieces, p => p.Id == annexe);
            if (lettre < 0 || jointe <= lettre || Pieces[lettre].Demande != Pieces[jointe].Demande
                || Pieces[lettre].Nom != Pieces[jointe].Nom || Pieces[lettre].Adresse != Pieces[jointe].Adresse
                || Pieces[lettre].Mode != Pieces[jointe].Mode || !Pieces[jointe].Differe)
                throw new InvalidDataException("Ordonnance incomplète ou destinataires différents.");
        }
    }

    // EnveloppeAImprimer:20-39,104-146. Le contrôle porte sur toutes les éditions de la demande,
    // avant sélection des recommandés. Exception de la V2 pour une réclamation en un seul groupe.
    private const string Editions = """
        WITH pretes AS (
            SELECT e.*, COUNT(*) OVER(PARTITION BY DMNED_ID_DMND,DMNED_LOT) AS Nb
            FROM v2.GROUPE_IMPRESSION g JOIN v2.DEMANDE_EDITION e ON g.GPIMP_NUM_GROUPE=e.DMNED_NUM_GROUPE
            WHERE g.GPIMP_NOM_LOT=@file AND DMNED_PHASE_TRAITEMENT='P'
        )
        SELECT e.DMNED_ID_DMNED, d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS, d.ValideeLe AS DMND_DATE_VALIDATION,
               d.IdAffaire AS DMND_ID_AFFRE,d.IdDossier AS DMND_ID_DSRCS,e.DMNED_LOT,e.DMNED_NUM_LRAR,e.DMNED_DESIGNATION_DESTINATAIRE,
               e.DMNED_BLOC_ADRESSE_DESTINATAIRE,e.DMNED_MODE_ENVOI,e.DMNED_CODE_MAQUETTE,e.DMNED_NUM_DOCUMENT_EDITION,
               e.DMNED_NOMBRE_EXEMPLAIRE,e.DMNED_RECTO_VERSO,e.DMNED_TYPE_PAPIER,e.DMNED_IMPRESSION,NULL,0,0,
               LEFT(CONCAT(LEFT(ref.Valeur,IIF(34-LEN(ref.Initiales)<0,0,34-LEN(ref.Initiales))),'/',ref.Initiales),35),
               e.DMNED_CODE_PROCESSUS
        FROM pretes e JOIN rcs.DemandeLiee d ON d.Id=e.DMNED_ID_DMND
        LEFT JOIN soc.Compte u ON u.IdV2=d.IdCompte
        LEFT JOIN rcs.Dossier s ON s.Id=d.IdDossier
        -- EntiteMere.cs:217-221,301-305. L'événement se recherche par numéro source.
        -- Les initiales de l'agent sont celles de sa fiche (UTLST_INITIALES, « PBO ») ; calculées seulement si la reprise ne les a pas (SOC-124).
        OUTER APPLY (
            SELECT TOP (1) inst.INSTN_NUM_ROLE FROM v2.INSTANCE inst
            WHERE (e.DMNED_CODE_ENTITE_SOURCE='INSTANCE' AND
                  CASE WHEN TRY_CONVERT(int,e.DMNED_VALEUR_ID_SOURCE)>0
                       THEN IIF(inst.INSTN_ID_INSTN=TRY_CONVERT(int,e.DMNED_VALEUR_ID_SOURCE),1,0)
                       ELSE IIF(inst.INSTN_NUMERO_SOURCE=e.DMNED_VALEUR_ID_SOURCE,1,0) END=1)
               OR (e.DMNED_CODE_ENTITE_SOURCE='EVT_PROC' AND EXISTS (
                    SELECT 1 FROM v2.EVENEMENT_PROCEDURE ev
                    WHERE ev.EVNPR_NUMERO_SOURCE=e.DMNED_VALEUR_ID_SOURCE AND ev.EVNPR_ID_INSTN=inst.INSTN_ID_INSTN))
            ORDER BY inst.INSTN_ID_INSTN
        ) i
        -- La référence imprimée sous l'expéditeur : « référence/initiales », 35 caractères (Importation.cs:107-108,195-231 et
        -- DemandeEdition.GetNumeroReferenceCourrier, DemandeEdition.cs:1124-1158, V2 ddc54e7cd du 04/11/2026). La référence descend du
        -- rôle de l'entité mère au n° indicatif, au n° de gestion du dossier RCS (DossierRCS.NumeroRole) puis au n° de demande ; elle est
        -- rognée, jamais le « / » ni les initiales. Avant ce correctif (lot 26 du plan-78e3a1ea), la V3 suivait la V2 d'avant le 04/11 :
        -- sans rôle, ni « / » ni référence.
        CROSS APPLY (
            SELECT COALESCE(NULLIF(u.Initiales,''),UPPER(LEFT(u.Prenom,1)+LEFT(u.Nom,1)),'') Initiales,
                   LTRIM(RTRIM(COALESCE(NULLIF(LTRIM(RTRIM(i.INSTN_NUM_ROLE)),''),NULLIF(LTRIM(RTRIM(d.NumeroIndicatif)),''),
                                        NULLIF(LTRIM(RTRIM(s.NumeroGestion)),''),d.NumeroDemande,''))) Valeur
        ) ref
        CROSS APPLY (
            SELECT COUNT(*) attendues FROM v2.DEMANDE_EDITION x
            WHERE x.DMNED_ID_DMND=e.DMNED_ID_DMND AND x.DMNED_LOT=e.DMNED_LOT AND x.DMNED_LOT LIKE 'AMI%'
              AND x.DMNED_IMPRESSION=1 AND x.DMNED_ID_DMNED_REEDITEE IS NULL
        ) lot
        CROSS APPLY (
            SELECT COUNT(CASE WHEN x.DMNED_LOT LIKE 'AMI%' AND x.DMNED_PHASE_TRAITEMENT<>'E' THEN 1 END) restantes,
                   COUNT(CASE WHEN x.DMNED_LOT LIKE 'AMI%' AND x.DMNED_PHASE_TRAITEMENT='P' THEN 1 END) pretes,
                   COUNT(DISTINCT CASE WHEN x.DMNED_PHASE_TRAITEMENT<>'E' THEN ISNULL(x.DMNED_NUM_GROUPE,'') END) groupes
            FROM v2.DEMANDE_EDITION x WHERE x.DMNED_ID_DMND=d.Id
        ) a
        WHERE e.DMNED_MODE_ENVOI>=0 AND e.DMNED_MODE_ENVOI & 64=64 AND e.DMNED_ID_DMNED_REEDITEE IS NULL
          AND (lot.attendues=0 OR lot.attendues=e.Nb OR (a.restantes=e.Nb AND a.pretes=e.Nb AND a.groupes=1))
        ORDER BY e.DMNED_ID_DMNED
        """;

    // TraitementEdition.GetTraitementEditionNonFini:110 et SelectLigneEdition:383.
    // Une ligne non différée peut accompagner le recommandé (Importation.cs:397).
    private const string Lignes = """
        SELECT l.LGEDT_ID_LGEDT,d.Id AS DMND_ID_DMND,d.NumeroDemande AS DMND_NUM_DEMANDE,d.CodeFonction AS DMND_CODE_PROSS,d.ValideeLe AS DMND_DATE_VALIDATION,
               d.IdAffaire AS DMND_ID_AFFRE,d.IdDossier AS DMND_ID_DSRCS,f.FLEDT_NOM_RIG,NULL,i.INFDS_NOM_DESTINATAIRE,i.INFDS_BLOC_ADRESSE,i.INFDS_MODE_ENVOI,
               l.LGEDT_CODE_MODELE_DOC,l.LGEDT_NUM_GED_DOCUMENT,l.LGEDT_NOMBRE,l.LGEDT_RECTO_VERSO,l.LGEDT_IMP_BAC,l.LGEDT_DIFFERE,
               i.INFDS_ID_INFDS,t.TRTED_ID_TRTED,l.LGEDT_NUM_ORDRE,'',''
        FROM v2.FILE_EDITION f JOIN v2.TRAITEMENT_EDITION t ON t.TRTED_ID_FLEDT=f.FLEDT_ID_FLEDT
        JOIN v2.INFO_DESTINATAIRE i ON i.INFDS_ID_TRTED=t.TRTED_ID_TRTED
        JOIN v2.LIGNE_EDITION l ON l.LGEDT_ID_INFDS=i.INFDS_ID_INFDS
        JOIN rcs.DemandeLiee d ON d.Id=l.LGEDT_ID_DMND
        WHERE f.FLEDT_NOM_RIG=@file AND t.TRTED_FIN_TRANSMISSION=0 AND i.INFDS_LOT_TRANSMIS=0
          AND (i.INFDS_TYPE_ADRESSE='P' OR i.INFDS_TYPE_ADRESSE IS NULL)
        ORDER BY t.TRTED_ID_TRTED,d.Id,l.LGEDT_ID_INFDS,l.LGEDT_NUM_ORDRE,l.LGEDT_ID_LGEDT
        """;

    private static async Task<List<Piece>> Lire(SqlConnection cn, SqlTransaction tx, FileImport file, DateTime maintenant, CancellationToken ct)
    {
        var reglages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var cmd = new SqlCommand("""
            SELECT Code,Valeur FROM soc.Reglage WHERE Code LIKE 'DELAI[_]%' OR Code='LRAR_PREMIUM_LOT1_ACTIF';
            """, cn, tx);
        await using (var rr = await cmd.ExecuteReaderAsync(ct))
        {
            do
            {
                while (await rr.ReadAsync(ct)) reglages.TryAdd(rr.GetString(0).Trim(), rr[1].ToString()!.Trim());
            } while (await rr.NextResultAsync(ct));
        }
        if (file.Lot == 1 && reglages.GetValueOrDefault("LRAR_PREMIUM_LOT1_ACTIF") != "1") return [];
        int Heures(string code) => int.TryParse(reglages.GetValueOrDefault("DELAI_" + code), out var h) ? h : 0;
        cmd.CommandText = file.Lot == 1 ? Lignes : Editions;
        cmd.Parameters.AddWithValue("@file", file.Nom);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        int N(int i) => r.IsDBNull(i) ? 0 : Convert.ToInt32(r[i], CultureInfo.InvariantCulture);
        string S(int i) => r[i].ToString()!.TrimEnd();
        var pieces = new List<Piece>();
        while (await r.ReadAsync(ct))
        {
            var heures = Heures(S(3));
            if (heures == 0 && file.Lot == 2) heures = Heures(file.Nom);
            if (r.IsDBNull(4) || r.GetDateTime(4) >= Seuil(maintenant, heures)) continue;
            pieces.Add(new(N(0),N(1),S(2),S(3),r.GetDateTime(4),N(5),N(6),S(7),r.IsDBNull(8) ? null : S(8),
                S(9),S(10),N(11),r.IsDBNull(12) ? null : S(12),r.IsDBNull(13) ? null : S(13),N(14),N(15)!=0,S(16),
                N(17)!=0,r.IsDBNull(18) ? null : N(18),N(19),N(20),S(21),S(22)));
        }
        return pieces;
    }

    internal static IEnumerable<Pli> Grouper(List<Piece> pieces, FileImport file, string greffe)
    {
        if (file.Lot == 1)
        {
            foreach (var g in pieces.GroupBy(p => (p.Traitement, p.NumDemande)))
            {
                var p = g.First();
                if ((p.Mode & 64) == 0) continue;
                var cle = file.Algo == "AFFAIRE_DOSSIER_RCS" ? $"{p.Affaire}_{p.Dossier}" : p.Demande.ToString(CultureInfo.InvariantCulture);
                var lignes = p.Adresse.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(l => Regex.Replace(l, "  +", " ")).Where(l => !Regex.IsMatch(l, @"^[0-9]{4}[A-Z][0-9]{5} / [0-9]{3} ?[0-9]{3} ?[0-9]{3}$"));
                yield return new($"{cle}#|{greffe}#|{p.Nom}|{string.Join('|', lignes)}", g.ToArray());
            }
            yield break;
        }
        // Importation.cs:57-66 : c'est bien l'identifiant qui l'emporte sur DMNED_NUM_ORDRE_GROUPE.
        foreach (var g in pieces.GroupBy(p => file.Algo switch
        {
            "AFFAIRE_DOSSIER_RCS" => (p.Affaire, p.Dossier, "", "", p.Numero),
            "BLOC_ADRESSE_DESTINATAIRE" => (0, 0, p.Nom, p.Adresse, p.Numero),
            "ID_DMNED" => (p.Id, 0, "", "", p.Numero),
            _ => throw new InvalidOperationException("Regroupement de la plieuse inconnu.")
        }))
        {
            var p = g.First();
            yield return new($"{p.Id}#|{greffe}#|{p.Nom}|{p.Adresse}", g.ToArray());
        }
    }

    // Le nombre d'éditions encore présentes ne suffit pas si l'une a disparu
    // ou changé d'adresse depuis la préparation. Contrôler aussi le sens annexe → lettre.
    private static async Task VerifierCompositionAsync(SqlConnection cn, SqlTransaction tx, Pli pli, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT a.IdNotification,a.IdEdition FROM rec.AnnexeOrdonnance a
            WHERE EXISTS (SELECT 1 FROM OPENJSON(@ids) WITH (Id int '$') i WHERE i.Id IN (a.IdNotification,a.IdEdition))
            """, cn, tx);
        cmd.Parameters.AddWithValue("@ids", System.Text.Json.JsonSerializer.Serialize(pli.Pieces.Select(p => p.Id)));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) pli.VerifierLien(r.GetInt32(0), r.GetInt32(1));
    }

    private static async Task<string> Numero(SqlConnection cn, SqlTransaction tx, Piece p, CancellationToken ct)
    {
        var numero = p.Ligne ? $"IFD{p.Destinataire:D10}" : $"EDT{p.Id:D10}";
        await using var cmd = new SqlCommand("""
            SELECT LRARI_NUM_LRAR,LRARI_TYPE,LRARI_ID_ENVELOPPE,LRARI_SMARTDATA,LRARI_ID_PLI_CIP
            FROM v2.LRAR_INFOS WITH (UPDLOCK)
            WHERE LRARI_NUM_LRAR=@numero OR LRARI_NUM_LRAR=@existant
            ORDER BY CASE WHEN LRARI_NUM_LRAR=@existant THEN 0 ELSE 1 END
            """, cn, tx);
        cmd.Parameters.AddWithValue("@numero", numero);
        cmd.Parameters.AddWithValue("@existant", p.Numero ?? "");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return numero;
        if (r.GetString(1) != "CIPREMIUM_LRAR" || !r.IsDBNull(2) || !r.IsDBNull(3) || !r.IsDBNull(4))
            throw new InvalidDataException("Lettre déjà attribuée ou incompatible.");
        return r.GetString(0);
    }

    private static async Task Confirmer(SqlConnection cn, SqlTransaction tx, Pli pli, int id, string numero,
        string groupe, string file, DateTime date, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            IF EXISTS (SELECT 1 FROM v2.LRAR_INFOS WHERE LRARI_ID_ENVELOPPE=@id)
                THROW 51000,'Numéro de pli déjà attribué',1;
            UPDATE v2.LRAR_INFOS SET LRARI_ID_ENVELOPPE=@id WHERE LRARI_NUM_LRAR=@numero AND LRARI_ID_ENVELOPPE IS NULL;
            IF @@ROWCOUNT=0 INSERT v2.LRAR_INFOS(LRARI_NUM_LRAR,LRARI_TYPE,LRARI_SLN_CITATION,LRARI_ID_ENVELOPPE)
                VALUES(@numero,'CIPREMIUM_LRAR',0,@id);
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@numero", numero);
        cmd.Parameters.AddWithValue("@g", groupe);
        cmd.Parameters.AddWithValue("@file", file);
        cmd.Parameters.AddWithValue("@date", date);
        await cmd.ExecuteNonQueryAsync(ct);
        var piece = cmd.Parameters.Add("@piece", SqlDbType.Int);
        foreach (var p in pli.Pieces)
        {
            piece.Value = p.Id;
            cmd.CommandText = p.Ligne ? """
                UPDATE v2.LIGNE_EDITION SET LGEDT_ETAT_EDT='E',LGEDT_ETAT='1',LGEDT_DATE_EDT=@date WHERE LGEDT_ID_LGEDT=@piece;
                IF @@ROWCOUNT<>1 THROW 51001,'Ligne absente',1;
                UPDATE v2.INFO_DESTINATAIRE SET INFDS_LOT_TRANSMIS=1
                WHERE INFDS_ID_INFDS=(SELECT LGEDT_ID_INFDS FROM v2.LIGNE_EDITION WHERE LGEDT_ID_LGEDT=@piece);
                """ : """
                IF NOT EXISTS (SELECT 1 FROM v2.GROUPE_IMPRESSION WHERE GPIMP_NUM_GROUPE=@g)
                    INSERT v2.GROUPE_IMPRESSION(GPIMP_NUM_GROUPE,GPIMP_PHASE_TRAITEMENT) VALUES(@g,'E');
                UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT='E', DMNED_NUM_LRAR=@numero, DMNED_NUM_GROUPE=@g, DMNED_LOT=@file
                    WHERE DMNED_ID_DMNED=@piece AND DMNED_PHASE_TRAITEMENT='P';
                IF @@ROWCOUNT<>1 THROW 51002,'Édition indisponible',1;
                """;
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }
}
