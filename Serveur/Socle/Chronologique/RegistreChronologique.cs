using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Numerotation;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Editions;
using static RigV3.Serveur.Socle.Editions.DonneesEdition;
using TraceGeste = RigV3.Serveur.Socle.EcransGeneres.TraceGeste;

namespace RigV3.Serveur.Socle.Chronologique;

// fix-ok: fichier NEUF ecrit en plusieurs passes (lot 16, 21/12/2026), pas un correctif a l'aveugle -- compilation : TraceGeste ambigu entre
// Chaines et EcransGeneres, cle du greffe lue par ServiceChaines.ContexteAsync ; puis les contre-epreuves du banc (controle des numeros et
// selection de RIG v2 reinjectes), chaque fois restaurees a l'identique (cmp).
/// <summary>
/// CERTIFIER LE REGISTRE CHRONOLOGIQUE SANS LAISSER DE TROU ENTRE DEUX EDITIONS (SED-018, lot 16 du plan-78e3a1ea, 21/12/2026).
///
/// RIG v2 (processus REGR, ULT_R9CREG.cls) : le registre prend les formalites non certifiees des dossiers RCS (hors I1, I2, AC), de la fin
/// du registre precedent (MAX(RGAUT_DATE_MAX) : « ne pas mettre de trou dans le registreAuthentique ») a la derniere formalite du jour
/// choisi, par numero chronologique ; il recoit un numero RGCH (NUM-013), ses bornes (RGAUT_MIN/MAX, RGAUT_DATE_MIN/MAX) et rattache ses
/// formalites ; « brouillon » : le registre « non certifie », sans numero ni rattachement.
///
/// LA V3, dans la transaction d'UN geste (EcrivainsEcrans.JouerAsync) et sous un verrou applicatif (deux editions ne se croisent pas) :
///   1. le PRECEDENT : le dernier registre certifie de la V3, sinon le dernier de RIG v2 (v2.REGISTRE_AUTHENTIQUE) dont la V3 prend la
///      suite ; le registre commence EXACTEMENT a sa fin -- l'agent ne choisit que la fin, comme dans RIG v2 ;
///   2. les FORMALITES : toutes celles qui ne sont certifiees nulle part (ni par RIG v2 : INSRC_ID_RGAUT, ni par la V3 :
///      sed.FormaliteRegistre) jusqu'a la fin du jour choisi -- y compris celles datees AVANT le debut (une formalite saisie apres coup avec
///      une date passee) : RIG v2 les laissait hors de tout registre (sa selection part de la fin du precedent), la V3 les RATTRAPE et les
///      nomme ;
///   3. les NUMEROS (NUM-013) : de la suite du registre precedent (son dernier numero + 1, ou le premier de l'annee) au plus grand numero
///      chronologique du registre, chaque numero RC1 est porte par une formalite, declare manquant avec son motif (num.NumeroManquant), ou
///      rendu en attente d'etre redonne (num.NumeroRendu). Un numero qui n'est rien de cela est un TROU : le registre certifie est refuse,
///      au mot pres, rien n'est ecrit ni consomme ; le brouillon l'imprime « sans formalité ni motif » ;
///   4. le DOCUMENT : une edition « Registre chronologique certifié » (document interne, sans demande : la trace est le journal des gestes),
///      son flux dans la GED, la maquette V3 si le greffe ne l'a pas (MaquetteRegistreChronologique) ; le SEUL moteur des documents
///      (MoteurEditions.ProduireUneAsync, lot 1) le fusionne, le met en page, le range et le passe « émise » ;
///   5. la CERTIFICATION (pas pour le brouillon) : le numero RGCH, puis le maillon signe (sed.RegistreChronologique) avec la cle ECDSA P-256
///      du greffe des chaines signees (SOC-018 : ServiceChaines.ContexteAsync, cle publique dans soc.CleSignature) ; sa pre-image porte la
///      signature du registre precedent, ses bornes, ses numeros, l'empreinte SHA-256 du PDF et celle de la liste de ses formalites, qui sont
///      rattachees (sed.FormaliteRegistre : une formalite n'est certifiee qu'une fois).
/// Le controle (<see cref="ControlerAsync"/>) refait chaque signature avec la cle publique en base et verifie la suite : rangs, chainage,
/// continuite (le debut de chaque registre = la fin du precedent), formalites et documents inchanges.
/// </summary>
internal static class RegistreChronologique
{
    /// <summary>L'ecran du journal des gestes (le processus REGR de RIG v2).</summary>
    internal const string Ecran = "Registres du RCS";

    internal const string Famille = "registre-chronologique", Destinataire = "Document interne";
    internal const string LibelleCertifie = "Registre chronologique certifié", LibelleBrouillon = "Registre chronologique non certifié";

    /// <summary>Les types de dossier hors du registre chronologique (ULT_R9CREG.cls : DSSRC_TYPE_RCS not in ('I1','I2','AC')).</summary>
    internal const string TypesHors = "('I1', 'I2', 'AC')";

    /// <summary>Le nom de la chaine dans la pre-image d'un registre (distinct des 7 chaines NF525 : FAC, ENC, GTF, GTE, DUP, JNP, JP).</summary>
    internal const string Chaine = "RGC";

    private const string Verrou = "rigv3:registre-chronologique";
    private const int TrousNommes = 10;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal sealed record Formalite(int Id, string? Numero, DateTime Date, string Type, string Gestion, string Denomination, bool Rattrapee);

    /// <summary>Le registre que le prochain continue : V3 (son id, son rang, sa signature) ou RIG v2 (IdV3 null, rang 0, sans signature).</summary>
    internal sealed record Precedent(int? IdV3, int Rang, string Numero, DateTime Au, string? Dernier, string? Signature);

    internal sealed record NumeroExplique(string Numero, string Motif);

    // ===================================================================== EDITER

    /// <summary>
    /// Edite le registre jusqu'au jour <paramref name="q"/>.Au dans la transaction de <paramref name="geste"/> ; <paramref name="chaines"/>
    /// donne la cle du greffe. Rend l'edition produite, ou le refus (le geste est alors annule en entier).
    /// </summary>
    internal static async Task<IssueGeste> EditerAsync(GesteEnCours geste, string codeGreffe, EditionRegistreChronologique q, ServiceChaines chaines,
                                                     CancellationToken ct)
    {
        var aujourdhui = DateOnly.FromDateTime(geste.Maintenant);
        if (q.Au > aujourdhui)
            return IssueGeste.Refuser($"Le registre s'édite jusqu'à aujourd'hui ({aujourdhui:dd/MM/yyyy}) au plus : le {q.Au:dd/MM/yyyy} n'est pas encore passé.");
        await VerrouAsync(geste, ct);

        var precedent = await PrecedentAsync(geste.Base, geste.Transaction, ct);
        var fin = q.Au.ToDateTime(TimeOnly.MinValue).AddDays(1);
        var formalites = await NonCertifieesAsync(geste.Base, geste.Transaction, fin, ct);
        if (formalites.Count == 0)
            return IssueGeste.Refuser($"Aucune formalité à inscrire au registre jusqu'au {q.Au:dd/MM/yyyy} : toutes sont déjà certifiées. Aucun registre n'est produit.");
        var au = formalites.Max(f => f.Date);
        // Le debut : la fin exacte du precedent ; sans precedent, la plus ancienne formalite (la periode proposee par ULT_1CCREGCHRO.cls).
        var du = precedent?.Au ?? formalites.Min(f => f.Date);
        formalites = [.. formalites.Select(f => f with { Rattrapee = precedent is not null && f.Date <= du }).OrderBy(f => f.Numero, StringComparer.Ordinal).ThenBy(f => f.Id)];
        var numeros = formalites.Where(f => !string.IsNullOrEmpty(f.Numero)).Select(f => f.Numero!).ToList();
        var (premier, dernier) = (numeros.Count > 0 ? numeros.Min(StringComparer.Ordinal) : null, numeros.Count > 0 ? numeros.Max(StringComparer.Ordinal) : null);

        var (expliques, trous) = await NumerosAsync(geste.Base, geste.Transaction, formalites, precedent, ct);
        if (!q.Brouillon && trous.Count > 0)
            return IssueGeste.Refuser(MotifTrous(trous));

        string? numero = null;
        ContexteSignature? cle = null;
        if (!q.Brouillon)
        {
            try { cle = await chaines.ContexteAsync(geste.Base, geste.Transaction, ct); }
            catch (ChainesNonOuvertes)
            {
                return IssueGeste.Refuser("Les chaînes signées de la V3 ne sont pas ouvertes dans la base de ce greffe : le registre ne peut pas être certifié " +
                                          "(elles s'ouvrent au passage). Un registre non certifié (brouillon) reste possible.");
            }
            var attribue = await geste.AttribuerNumeroAsync(new DemandeNumero(RoutesRegistreChronologique.SerieRegistre), ct);
            if (attribue.Code != CodesNumerotation.Ok || string.IsNullOrEmpty(attribue.Numero))
                return IssueGeste.Refuser($"Le numéro du registre (série {RoutesRegistreChronologique.SerieRegistre}) n'est pas donné : {attribue.Message}");
            numero = attribue.Numero;
        }

        var libelle = q.Brouillon ? LibelleBrouillon : LibelleCertifie;
        var maquetteDeposee = await MaquetteAsync(geste, ct);
        var flux = Flux(numero, precedent, du, au, premier, dernier, formalites, expliques, trous, geste.Agent.NomAffiche, geste.Maintenant);
        var numeroFlux = await EditionsV2.FluxAsync(geste, Texte(flux), ct);
        var idEdition = await EditionsV2.DemandeEditionAsync(geste, null, EditionsV2.SansParametre(libelle, MoteurEditions.TypesProduits[0]), libelle,
            null, null, null, null, ct, new Dictionary<string, object?>
            {
                ["DMNED_CODE_MAQUETTE"] = MaquetteRegistreChronologique.Code, ["DMNED_NUM_DOCUMENT_FLUX"] = numeroFlux, ["DMNED_PHASE_TRAITEMENT"] = "I",
                ["DMNED_IMPRESSION"] = false, ["DMNED_AFF_AVANT_IMPRESSION"] = false, ["DMNED_DESIGNATION_DESTINATAIRE"] = Destinataire,
                ["DMNED_CODE_PROCESSUS"] = RoutesRegistreChronologique.Fonction, ["DMNED_LIBELLE_SOURCE"] = "Registre chronologique",
            });
        var production = await MoteurEditions.ProduireUneAsync(geste, codeGreffe, idEdition, ct);
        if (production.Edition is null || production.Trace is null || production.Document is null)
            return IssueGeste.Refuser(production.Motif ?? "Le registre chronologique n'est pas produit.");

        var traces = new List<TraceGeste>();
        if (maquetteDeposee)
            traces.Add(new TraceGeste("demande", $"la maquette « {MaquetteRegistreChronologique.Libelle} »", MaquetteRegistreChronologique.Code, "a cree",
                                      null, new { Code = MaquetteRegistreChronologique.Code, Origine = "RIG v3" }));
        traces.Add(new TraceGeste("demande", $"l'édition « {libelle} »", idEdition.ToString(Inv), "a cree", null,
            new { Formalites = formalites.Count, Du = du, Au = au, Premier = premier, Dernier = dernier, Brouillon = q.Brouillon }));
        traces.Add(production.Trace);
        var pages = production.Pages > 1 ? $"{production.Pages} pages" : "1 page";
        var rattrapees = formalites.Count(f => f.Rattrapee);
        var detail = $"{Formalites(formalites.Count)}" + (premier is null ? "" : $" ({premier} à {dernier})") +
                     (rattrapees > 0 ? $", dont {rattrapees} rattrapée(s) d'avant le {Instant(du)}" : "");
        if (q.Brouillon)
        {
            var avecTrous = trous.Count > 0 ? $" {trous.Count} numéro(s) sans formalité ni motif y sont nommés." : "";
            return new IssueGeste.Fait($"Registre chronologique non certifié produit : {detail}, {pages}.{avecTrous}", [.. traces], ["", idEdition.ToString(Inv)])
            {
                Editions = [production.Edition],
            };
        }

        // La certification : le maillon signe, puis ses formalites.
        var pdf = await PdfAsync(geste, production.Document, ct)
                  ?? throw new InvalidOperationException($"Le registre {numero} vient d'être produit mais son document {production.Document} est illisible.");
        var maillon = new Maillon(precedent?.IdV3 is null ? 1 : precedent.Rang + 1, numero!, du, au, premier, dernier, formalites.Count, rattrapees,
            expliques.Count, idEdition, production.Document, SHA256.HashData(pdf), EmpreinteFormalites(formalites), precedent?.Numero,
            ALaSeconde(geste.Maintenant), Borne(geste.Agent.CompteWindows, 80));
        var signature = Signatures.Signer(cle!.Cle, Preimage(maillon, precedent?.IdV3 is null ? null : precedent.Signature));
        var idRegistre = await InsererAsync(geste, maillon, signature, cle.IdCle, formalites, ct);
        traces.Add(new TraceGeste(Famille, $"le registre chronologique n° {numero}", idRegistre.ToString(Inv), "a valide", null, new
        {
            Numero = numero, Rang = maillon.Rang, Du = Instant(du), Au = Instant(au), Premier = premier, Dernier = dernier, Formalites = formalites.Count,
            Rattrapees = rattrapees, Manquants = expliques.Count, SuiteDe = precedent?.Numero, Document = production.Document,
            EmpreintePdf = Convert.ToHexStringLower(maillon.EmpreintePdf), Signature = signature,
        }));
        var suite = precedent is null ? "premier registre" : $"suite du registre n° {precedent.Numero}";
        return new IssueGeste.Fait($"Registre chronologique n° {numero} certifié ({suite}) : {detail}, du {Instant(du)} au {Instant(au)}, {pages}.",
                                   [.. traces], [numero!, idEdition.ToString(Inv)])
        {
            Editions = [production.Edition],
        };
    }

    /// <summary>« Le registre aurait un trou : F26/000003 n'a ni formalité ni motif de numéro manquant. … »</summary>
    internal static string MotifTrous(IReadOnlyList<string> trous)
    {
        var noms = string.Join(", ", trous.Take(TrousNommes)) + (trous.Count > TrousNommes ? $" et {trous.Count - TrousNommes} autre(s)" : "");
        return trous.Count == 1
            ? $"Le registre aurait un trou : le numéro {noms} n'est porté par aucune formalité et n'est pas déclaré manquant. " +
              "Déclarez-le manquant avec son motif (Numéros chrono manquants, NUM-013) ou attendez sa formalité : rien n'est certifié."
            : $"Le registre aurait des trous : les numéros {noms} ne sont portés par aucune formalité et ne sont pas déclarés manquants. " +
              "Déclarez-les manquants avec leur motif (Numéros chrono manquants, NUM-013) ou attendez leurs formalités : rien n'est certifié.";
    }

    private static string Formalites(int n) => n == 1 ? "1 formalité" : $"{n} formalités";

    // ===================================================================== LIRE

    /// <summary>Le registre que le prochain continue : le dernier de la V3, sinon le dernier de RIG v2 (REGISTRE_AUTHENTIQUE, s'il est la).</summary>
    internal static async Task<Precedent?> PrecedentAsync(SqlConnection cn, SqlTransaction? tx, CancellationToken ct)
    {
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) Id, Rang, Numero, Au, Dernier, Signature FROM sed.RegistreChronologique ORDER BY Rang DESC
            """, cn, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
                return new Precedent(r.GetInt32(0), r.GetInt32(1), r.GetString(2), r.GetDateTime(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetString(5));
        if (!await LecteurArticles.TableAsync(cn, tx, "v2.REGISTRE_AUTHENTIQUE", ct)) return null;
        // RIG v2 prend MAX(RGAUT_DATE_MAX) de tous ses registres (ULT_R9CREG.cls) : le dernier par sa fin.
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) RTRIM(RGAUT_NUM_REGISTRE), RGAUT_DATE_MAX, RTRIM(RGAUT_MAX)
            FROM v2.REGISTRE_AUTHENTIQUE WHERE RGAUT_DATE_MAX IS NOT NULL ORDER BY RGAUT_DATE_MAX DESC, RGAUT_ID_RGAUT DESC
            """, cn, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            if (await r.ReadAsync(ct))
                return new Precedent(null, 0, r.IsDBNull(0) ? "" : r.GetString(0), r.GetDateTime(1), r.IsDBNull(2) ? null : r.GetString(2), null);
        return null;
    }

    /// <summary>Les formalites du registre que rien n'a certifiees, datees avant <paramref name="fin"/> (exclue), par numero.</summary>
    internal static async Task<List<Formalite>> NonCertifieesAsync(SqlConnection cn, SqlTransaction? tx, DateTime? fin, CancellationToken ct)
    {
        var avecRgaut = await ColonneAsync(cn, tx, "v2.INSCRIPTION_RCS", "INSRC_ID_RGAUT", ct);
        var avecTypes = await LecteurArticles.TableAsync(cn, tx, "v2.TYPE_INS_RCS", ct);
        await using var cmd = new SqlCommand($"""
            SELECT i.INSRC_ID_INSRC, NULLIF(RTRIM(i.INSRC_NUM_CHRONO), ''), i.INSRC_DATE_FORMALITE,
                   {(avecTypes ? "ISNULL(t.R_TYPEINSRCS_SIMPLIFIE_EDIT, ISNULL(i.INSRC_TYPE_INS_RCS, ''))" : "ISNULL(i.INSRC_TYPE_INS_RCS, '')")},
                   ISNULL(d.NumeroGestion, ''), ISNULL(e.Denomination, '')
            FROM v2.INSCRIPTION_RCS AS i
            {Rattachement}
            LEFT JOIN rec.Entreprise AS e ON e.Id = d.IdEntreprise
            {(avecTypes ? "LEFT JOIN v2.TYPE_INS_RCS AS t ON t.R_TYPEINSRCS_VALEUR = i.INSRC_TYPE_INS_RCS" : "")}
            WHERE i.INSRC_DATE_FORMALITE IS NOT NULL AND (@fin IS NULL OR i.INSRC_DATE_FORMALITE < @fin)
              {(avecRgaut ? "AND i.INSRC_ID_RGAUT IS NULL" : "")}
              AND NOT EXISTS (SELECT 1 FROM sed.FormaliteRegistre AS f WHERE f.IdInscription = i.INSRC_ID_INSRC)
            ORDER BY i.INSRC_NUM_CHRONO, i.INSRC_ID_INSRC
            """, cn, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@fin", (object?)fin ?? DBNull.Value);
        var lues = new List<Formalite>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            lues.Add(new Formalite(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetDateTime(2), S(r, 3), S(r, 4), S(r, 5), false));
        return lues;
    }

    /// <summary>Le dossier RCS d'une inscription (sa premiere action), hors des types que le registre ne prend pas.</summary>
    private const string Rattachement = $"""
        CROSS APPLY (SELECT TOP (1) a.IdDossier FROM rec.ActionRegistre AS a WHERE a.IdInscriptionRegistre = i.INSRC_ID_INSRC ORDER BY a.Id) AS a
        JOIN rec.DossierRcs AS d ON d.Id = a.IdDossier AND ISNULL(d.TypeRcs, '') NOT IN {TypesHors}
        """;

    private static async Task<bool> ColonneAsync(SqlConnection cn, SqlTransaction? tx, string table, string colonne, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT COL_LENGTH(@t, @c)", cn, tx);
        cmd.Parameters.AddWithValue("@t", table);
        cmd.Parameters.AddWithValue("@c", colonne);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }

    private static string S(SqlDataReader r, int k) => r.IsDBNull(k) ? "" : Convert.ToString(r.GetValue(k), Inv)!.Trim();

    /// <summary>
    /// Les numeros chronologiques du registre (NUM-013) : de la suite du precedent au plus grand numero du registre, annee par annee, ceux
    /// qu'aucune formalite ne porte -- declares manquants (avec leur motif) ou rendus (en attente d'etre redonnes) : expliques ; les autres :
    /// des trous. Un numero illisible (hors du format du compteur RC1) n'entre pas dans le compte.
    /// </summary>
    internal static async Task<(List<NumeroExplique> Expliques, List<string> Trous)> NumerosAsync(SqlConnection cn, SqlTransaction? tx,
        IReadOnlyList<Formalite> formalites, Precedent? precedent, CancellationToken ct)
    {
        var lus = await LireNumerosAsync(cn, tx, [.. formalites.Select(f => f.Numero).Where(n => n is not null).Cast<string>(), .. precedent?.Dernier is { } d ? [d] : Array.Empty<string>()], ct);
        int? anneePrecedent = null, chronoPrecedent = null;
        if (precedent?.Dernier is { } dernier && lus.TryGetValue(dernier, out var p)) (anneePrecedent, chronoPrecedent) = (p.Annee, p.Chrono);
        var expliques = new List<NumeroExplique>();
        var trous = new List<string>();
        foreach (var annee in formalites.Where(f => f.Numero is not null && lus.ContainsKey(f.Numero)).GroupBy(f => lus[f.Numero!].Annee).OrderBy(g => g.Key))
        {
            var chronos = annee.Select(f => lus[f.Numero!].Chrono).ToList();
            var bas = chronos.Min();
            if (anneePrecedent == annee.Key && chronoPrecedent is { } c) bas = Math.Min(bas, c + 1);
            else if (anneePrecedent is { } ap && ap < annee.Key) bas = Math.Min(bas, await DebutAsync(cn, tx, annee.Key, ct) ?? bas);
            var haut = chronos.Max();
            await using var cmd = new SqlCommand($"""
                WITH N AS (SELECT TOP (@haut - @bas + 1) @bas - 1 + ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS Chrono
                           FROM sys.all_objects AS x CROSS JOIN sys.all_objects AS y),
                     C AS (SELECT n.Chrono, num.Composer(c.Structure, c.CodageAnnee, c.Lettre, c.Separateur, c.TailleChrono, c.CodeGreffe, c.Annee, 0, n.Chrono) AS Numero
                           FROM N AS n JOIN num.Compteur AS c ON c.Type = @serie AND c.Annee = @annee AND c.Jour = 0)
                SELECT c.Numero, m.Motif, CASE WHEN r.Chrono IS NULL THEN 0 ELSE 1 END
                FROM C AS c
                LEFT JOIN num.NumeroManquant AS m ON m.Serie = @serie AND m.Annee = @annee AND m.Chrono = c.Chrono
                LEFT JOIN num.NumeroRendu AS r ON r.Serie = @serie AND r.Annee = @annee AND r.Jour = 0 AND r.Chrono = c.Chrono
                WHERE NOT EXISTS (SELECT 1 FROM v2.INSCRIPTION_RCS AS i {Rattachement} WHERE i.INSRC_NUM_CHRONO = c.Numero)
                ORDER BY c.Chrono
                """, cn, tx) { CommandTimeout = 120 };
            cmd.Parameters.AddWithValue("@bas", bas);
            cmd.Parameters.AddWithValue("@haut", haut);
            cmd.Parameters.AddWithValue("@annee", (short)annee.Key);
            cmd.Parameters.AddWithValue("@serie", RoutesRegistreChronologique.SerieChrono);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var numero = r.GetString(0);
                if (!r.IsDBNull(1)) expliques.Add(new NumeroExplique(numero, "manquant : " + r.GetString(1)));
                else if (r.GetInt32(2) == 1) expliques.Add(new NumeroExplique(numero, "rendu, en attente d'être redonné"));
                else trous.Add(numero);
            }
        }
        return (expliques, trous);
    }

    /// <summary>Les numeros lus au format du compteur RC1 de leur annee (num.LireNumero, comme num.DeclarerManquant) : numero -> (annee, chrono).</summary>
    private static async Task<Dictionary<string, (int Annee, int Chrono)>> LireNumerosAsync(SqlConnection cn, SqlTransaction? tx, IReadOnlyCollection<string> numeros,
                                                                                         CancellationToken ct)
    {
        var lus = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        if (numeros.Count == 0) return lus;
        await using var cmd = new SqlCommand("""
            SELECT v.Numero, x.Annee, x.Chrono
            FROM (SELECT DISTINCT LTRIM(RTRIM(value)) AS Numero FROM STRING_SPLIT(@numeros, '|')) AS v
            CROSS APPLY (SELECT TOP (1) c.Annee, l.Chrono
                         FROM num.Compteur AS c
                         CROSS APPLY num.LireNumero(v.Numero, c.Structure, c.CodageAnnee, c.Lettre, c.Separateur, c.TailleChrono,
                                                    DATALENGTH(ISNULL(c.CodeGreffe, ''))) AS l
                         WHERE c.Type = @serie AND c.Jour = 0
                           AND (l.CodeAnnee = '' OR RIGHT(CAST(c.Annee AS varchar(5)), LEN(l.CodeAnnee)) = l.CodeAnnee)
                         ORDER BY c.Annee DESC) AS x
            WHERE v.Numero <> ''
            """, cn, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@numeros", string.Join("|", numeros.Distinct(StringComparer.Ordinal)));
        cmd.Parameters.AddWithValue("@serie", RoutesRegistreChronologique.SerieChrono);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lus[r.GetString(0)] = (Convert.ToInt32(r.GetValue(1), Inv), r.GetInt32(2));
        return lus;
    }

    /// <summary>Le premier chrono de l'annee (num.Compteur.Debut de RC1) ; null sans compteur.</summary>
    private static async Task<int?> DebutAsync(SqlConnection cn, SqlTransaction? tx, int annee, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT Debut FROM num.Compteur WHERE Type = @serie AND Annee = @annee AND Jour = 0", cn, tx);
        cmd.Parameters.AddWithValue("@serie", RoutesRegistreChronologique.SerieChrono);
        cmd.Parameters.AddWithValue("@annee", (short)annee);
        return await cmd.ExecuteScalarAsync(ct) is int debut ? Math.Max(debut, 1) : null;
    }

    /// <summary>L'etat : le dernier registre certifie (ou celui de RIG v2), d'ou partira le prochain, ce qui attend.</summary>
    internal static async Task<EtatRegistreChronologique> EtatAsync(SqlConnection cn, CancellationToken ct)
    {
        var precedent = await PrecedentAsync(cn, null, ct);
        RegistreCertifie? dernier = null;
        if (precedent?.IdV3 is { } id) dernier = (await RegistresAsync(cn, ct)).Single(r => r.Id == id).Lu;
        var attente = await NonCertifieesAsync(cn, null, null, ct);
        return new EtatRegistreChronologique(dernier, precedent is { IdV3: null } ? precedent.Numero : null, precedent?.Au, attente.Count,
                                             attente.Count > 0 ? attente.Min(f => f.Date) : null);
    }

    // ===================================================================== CERTIFIER

    /// <summary>Ce que signe un registre certifie.</summary>
    internal sealed record Maillon(int Rang, string Numero, DateTime Du, DateTime Au, string? Premier, string? Dernier, int Formalites, int Rattrapees,
        int Manquants, int IdEdition, string Document, byte[] EmpreintePdf, byte[] EmpreinteFormalites, string? SuiteDe, DateTime CertifieLe, string CertifiePar);

    /// <summary>
    /// La pre-image d'un registre : la chaine « RGC », le rang, « O »/« N » et la signature du registre precedent de la V3, puis ses champs ;
    /// chaque champ « longueur:valeur; » comme les pre-images des chaines signees (Serveur\Socle\Chaines\Signatures.cs, Preimages), dates au
    /// millieme et empreintes en hexadecimal. La meme fonction signe et verifie.
    /// </summary>
    internal static string Preimage(Maillon m, string? precedente)
    {
        var sb = new StringBuilder();
        void Champ(string v) => sb.Append(v.Length.ToString(Inv)).Append(':').Append(v).Append(';');
        Champ(Chaine);
        Champ(m.Rang.ToString(Inv));
        Champ(precedente is null ? "N" : "O");
        Champ(precedente ?? "");
        foreach (var c in new[]
                 {
                     m.Numero, Instant(m.Du), Instant(m.Au), m.Premier ?? "", m.Dernier ?? "", m.Formalites.ToString(Inv), m.Rattrapees.ToString(Inv),
                     m.Manquants.ToString(Inv), m.IdEdition.ToString(Inv), m.Document, Convert.ToHexStringLower(m.EmpreintePdf),
                     Convert.ToHexStringLower(m.EmpreinteFormalites), m.SuiteDe ?? "", Instant(m.CertifieLe), m.CertifiePar,
                 })
            Champ(c);
        return sb.ToString();
    }

    /// <summary>L'empreinte de la liste des formalites d'un registre : SHA-256 de « id|numero|date|rattrapee » par ligne, par id croissant.</summary>
    internal static byte[] EmpreinteFormalites(IEnumerable<Formalite> formalites)
        => SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", formalites.OrderBy(f => f.Id)
            .Select(f => $"{f.Id.ToString(Inv)}|{f.Numero ?? ""}|{Instant(f.Date)}|{(f.Rattrapee ? 1 : 0)}"))));

    private static async Task<int> InsererAsync(GesteEnCours geste, Maillon m, string signature, int idCle, IReadOnlyList<Formalite> formalites,
                                                CancellationToken ct)
    {
        int id;
        await using (var cmd = new SqlCommand("""
            INSERT INTO sed.RegistreChronologique (Rang, Numero, Du, Au, Premier, Dernier, Formalites, Rattrapees, Manquants, IdEdition, Document,
                EmpreintePdf, EmpreinteFormalites, SuiteDe, Signature, IdCle, CertifieLe, CertifiePar)
            OUTPUT inserted.Id
            VALUES (@rang, @numero, @du, @au, @premier, @dernier, @formalites, @rattrapees, @manquants, @edition, @document, @pdf, @liste, @suite,
                    @signature, @cle, @le, @par)
            """, geste.Base, geste.Transaction))
        {
            cmd.Parameters.AddWithValue("@rang", m.Rang);
            cmd.Parameters.AddWithValue("@numero", m.Numero);
            cmd.Parameters.Add(new SqlParameter("@du", System.Data.SqlDbType.DateTime2) { Value = m.Du });
            cmd.Parameters.Add(new SqlParameter("@au", System.Data.SqlDbType.DateTime2) { Value = m.Au });
            cmd.Parameters.AddWithValue("@premier", (object?)m.Premier ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@dernier", (object?)m.Dernier ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@formalites", m.Formalites);
            cmd.Parameters.AddWithValue("@rattrapees", m.Rattrapees);
            cmd.Parameters.AddWithValue("@manquants", m.Manquants);
            cmd.Parameters.AddWithValue("@edition", m.IdEdition);
            cmd.Parameters.AddWithValue("@document", m.Document);
            cmd.Parameters.Add(new SqlParameter("@pdf", System.Data.SqlDbType.Binary, 32) { Value = m.EmpreintePdf });
            cmd.Parameters.Add(new SqlParameter("@liste", System.Data.SqlDbType.Binary, 32) { Value = m.EmpreinteFormalites });
            cmd.Parameters.AddWithValue("@suite", (object?)m.SuiteDe ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@signature", signature);
            cmd.Parameters.AddWithValue("@cle", idCle);
            cmd.Parameters.Add(new SqlParameter("@le", System.Data.SqlDbType.DateTime2) { Value = m.CertifieLe });
            cmd.Parameters.AddWithValue("@par", m.CertifiePar);
            id = (int)(await cmd.ExecuteScalarAsync(ct))!;
        }
        foreach (var f in formalites)
        {
            await using var cmd = new SqlCommand("""
                INSERT INTO sed.FormaliteRegistre (IdInscription, IdRegistre, Numero, DateFormalite, Rattrapee) VALUES (@i, @r, @n, @d, @ra)
                """, geste.Base, geste.Transaction);
            cmd.Parameters.AddWithValue("@i", f.Id);
            cmd.Parameters.AddWithValue("@r", id);
            cmd.Parameters.AddWithValue("@n", (object?)f.Numero ?? DBNull.Value);
            cmd.Parameters.Add(new SqlParameter("@d", System.Data.SqlDbType.DateTime2) { Value = f.Date });
            cmd.Parameters.AddWithValue("@ra", f.Rattrapee);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        return id;
    }

    /// <summary>Deux editions du registre ne se croisent pas : un verrou applicatif tenu jusqu'a la fin de la transaction du geste.</summary>
    private static async Task VerrouAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @r int;
            EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 30000;
            SELECT @r;
            """, geste.Base, geste.Transaction);
        cmd.Parameters.AddWithValue("@res", Verrou);
        var code = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), Inv);
        if (code < 0) throw new InvalidOperationException($"Le registre chronologique est en cours d'édition par un autre agent (verrou : {code}).");
    }

    /// <summary>Le PDF d'un document de GED_RIG (l'archive ZIP de RIG v2), lu dans la transaction du geste.</summary>
    private static async Task<byte[]?> PdfAsync(GesteEnCours geste, string numero, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) CONVERT(varbinary(max), GDRG_FICHIER) FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n ORDER BY GDRG_ID_GED_RIG DESC
            """, geste.Base, geste.Transaction);
        cmd.Parameters.AddWithValue("@n", numero);
        return await cmd.ExecuteScalarAsync(ct) is byte[] archive ? Dezipper(archive) : null;
    }

    internal static byte[]? Dezipper(byte[] archive)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            var entree = zip.Entries.FirstOrDefault(e => e.Name.Length > 0);
            if (entree is null) return null;
            using var flux = entree.Open();
            using var copie = new MemoryStream();
            flux.CopyTo(copie);
            return copie.ToArray();
        }
        catch (InvalidDataException) { return null; }
    }

    // ===================================================================== CONTROLER

    private sealed record RegistreLu(int Id, Maillon Maillon, string Signature, int IdCle, RegistreCertifie Lu);

    private static async Task<List<RegistreLu>> RegistresAsync(SqlConnection cn, CancellationToken ct)
    {
        var lus = new List<RegistreLu>();
        await using var cmd = new SqlCommand("""
            SELECT Id, Rang, Numero, Du, Au, Premier, Dernier, Formalites, Rattrapees, Manquants, IdEdition, Document, EmpreintePdf,
                   EmpreinteFormalites, SuiteDe, Signature, IdCle, CertifieLe, CertifiePar
            FROM sed.RegistreChronologique ORDER BY Rang
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string? Txt(int k) => r.IsDBNull(k) ? null : r.GetString(k);
            var m = new Maillon(r.GetInt32(1), r.GetString(2), r.GetDateTime(3), r.GetDateTime(4), Txt(5), Txt(6), r.GetInt32(7), r.GetInt32(8),
                r.GetInt32(9), r.GetInt32(10), r.GetString(11), (byte[])r[12], (byte[])r[13], Txt(14), r.GetDateTime(17), r.GetString(18));
            var lu = new RegistreCertifie(m.Rang, m.Numero, m.Du, m.Au, m.Premier, m.Dernier, m.Formalites, m.Rattrapees, m.Manquants, m.IdEdition,
                m.Document, Convert.ToHexStringLower(m.EmpreintePdf), r.GetString(15), m.CertifieLe, m.CertifiePar);
            lus.Add(new RegistreLu(r.GetInt32(0), m, r.GetString(15), r.GetInt32(16), lu));
        }
        return lus;
    }

    /// <summary>
    /// Le controle de la suite des registres certifies : chaque signature refaite avec la cle PUBLIQUE en base (ALTERE si elle ne correspond
    /// plus) ; les rangs 1, 2, 3... sans manque et chaque registre signe avec la signature de celui d'avant (RUPTURE) ; le debut de chaque
    /// registre = la fin du precedent (TROU) ; ses formalites telles qu'elles ont ete certifiees, toujours la avec le meme numero et la meme
    /// date (FORMALITE) ; son PDF intact dans la GED (DOCUMENT). Lecture seule.
    /// </summary>
    internal static async Task<ControleRegistreChronologique> ControlerAsync(SqlConnection cn, CancellationToken ct)
    {
        var registres = await RegistresAsync(cn, ct);
        var cles = new Dictionary<int, System.Security.Cryptography.ECDsa>();
        await using (var cmd = new SqlCommand("SELECT Id, ClePublique FROM soc.CleSignature", cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) cles[r.GetInt32(0)] = Signatures.ClePublique((byte[])r[1]);
        var defauts = new List<DefautRegistre>();
        var formalites = 0;
        RegistreLu? avant = null;
        foreach (var reg in registres)
        {
            var nom = reg.Maillon.Numero;
            var attendu = avant is null ? 1 : avant.Maillon.Rang + 1;
            if (reg.Maillon.Rang != attendu)
                defauts.Add(new DefautRegistre("RUPTURE", nom, $"Le registre n° {nom} est au rang {reg.Maillon.Rang} : le rang {attendu} manque à la suite."));
            // La signature : sur le registre d'avant (le premier : sans precedent). Juste sur un AUTRE precedent : le registre est intact, la
            // suite est rompue (un registre retire ou deplace) ; juste sur aucun : il a ete modifie apres sa certification.
            var cle = cles.GetValueOrDefault(reg.IdCle);
            bool Signe(string? precedente) => cle is not null && Signatures.Verifier(cle, Preimage(reg.Maillon, precedente), reg.Signature);
            if (!Signe(avant?.Signature))
            {
                var ailleurs = Signe(null) || registres.Any(x => x != reg && x != avant && Signe(x.Signature));
                defauts.Add(ailleurs
                    ? new DefautRegistre("RUPTURE", nom, $"Le registre n° {nom} n'est pas signé à la suite du registre qui le précède : un registre a été retiré ou déplacé.")
                    : new DefautRegistre("ALTERE", nom, $"La signature du registre n° {nom} ne correspond plus à ce qu'il porte : il a été modifié après sa certification."));
            }
            if (avant is not null && reg.Maillon.Du != avant.Maillon.Au)
                defauts.Add(new DefautRegistre("TROU", nom, $"Le registre n° {nom} commence le {Instant(reg.Maillon.Du)}, le précédent (n° {avant.Maillon.Numero}) " +
                                                          $"finit le {Instant(avant.Maillon.Au)} : la période entre les deux n'est dans aucun registre."));
            // Les formalites : celles certifiees, et ce que la base en dit aujourd'hui.
            var certifiees = new List<Formalite>();
            await using (var cmd = new SqlCommand("""
                SELECT f.IdInscription, f.Numero, f.DateFormalite, f.Rattrapee, i.INSRC_ID_INSRC, NULLIF(RTRIM(i.INSRC_NUM_CHRONO), ''), i.INSRC_DATE_FORMALITE
                FROM sed.FormaliteRegistre AS f LEFT JOIN v2.INSCRIPTION_RCS AS i ON i.INSRC_ID_INSRC = f.IdInscription
                WHERE f.IdRegistre = @r ORDER BY f.IdInscription
                """, cn))
            {
                cmd.Parameters.AddWithValue("@r", reg.Id);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var f = new Formalite(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetDateTime(2), "", "", "", r.GetBoolean(3));
                    certifiees.Add(f);
                    if (r.IsDBNull(4))
                        defauts.Add(new DefautRegistre("FORMALITE", nom, $"La formalité {f.Numero ?? f.Id.ToString(Inv)} du registre n° {nom} n'existe plus."));
                    else if (!string.Equals(r.IsDBNull(5) ? null : r.GetString(5), f.Numero, StringComparison.Ordinal) || r.IsDBNull(6) || r.GetDateTime(6) != f.Date)
                        defauts.Add(new DefautRegistre("FORMALITE", nom, $"La formalité {f.Numero ?? f.Id.ToString(Inv)} du registre n° {nom} a changé depuis sa " +
                                                                      $"certification (numéro ou date)."));
                }
            }
            formalites += certifiees.Count;
            if (certifiees.Count != reg.Maillon.Formalites || !EmpreinteFormalites(certifiees).AsSpan().SequenceEqual(reg.Maillon.EmpreinteFormalites))
                defauts.Add(new DefautRegistre("FORMALITE", nom, $"Les formalités rattachées au registre n° {nom} ne sont plus celles qu'il a certifiées " +
                                                              $"({certifiees.Count} pour {reg.Maillon.Formalites})."));
            await using (var cmd = new SqlCommand("""
                SELECT TOP (1) CONVERT(varbinary(max), GDRG_FICHIER) FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n ORDER BY GDRG_ID_GED_RIG DESC
                """, cn))
            {
                cmd.Parameters.AddWithValue("@n", reg.Maillon.Document);
                var pdf = await cmd.ExecuteScalarAsync(ct) is byte[] archive ? Dezipper(archive) : null;
                if (pdf is null)
                    defauts.Add(new DefautRegistre("DOCUMENT", nom, $"Le document du registre n° {nom} ({reg.Maillon.Document}) est absent de la GED ou illisible."));
                else if (!SHA256.HashData(pdf).AsSpan().SequenceEqual(reg.Maillon.EmpreintePdf))
                    defauts.Add(new DefautRegistre("DOCUMENT", nom, $"Le document du registre n° {nom} n'est plus celui qui a été certifié (empreinte SHA-256 différente)."));
            }
            avant = reg;
        }
        return new ControleRegistreChronologique(registres.Count, formalites, [.. defauts]);
    }

    // ===================================================================== LE DOCUMENT

    /// <summary>
    /// Le FLUX du registre (DOCUMENT/ETAPE/OPERATION/ULT, comme ceux de RIG v2) : l'etape « Registre » (operation « Registre » : Titre, Numero,
    /// Suite, Du, Au, Premier, Dernier, Nombre, Rattrapees, EditeLe, Par, Manquants : le titre de la liste des numeros sans formalite, ou
    /// « … : aucun. »), une etape « Formalite » par formalite dans l'ordre des numeros
    /// (Numero, Date, Type, Gestion, Denomination, Note), une etape « Manquant » par numero sans formalite (Numero, Motif).
    /// </summary>
    internal static XElement Flux(string? numero, Precedent? precedent, DateTime du, DateTime au, string? premier, string? dernier,
                                  IReadOnlyList<Formalite> formalites, IReadOnlyList<NumeroExplique> expliques, IReadOnlyList<string> trous, string agent,
                                  DateTime maintenant)
    {
        var flux = Document("REGISTRE_CHRONOLOGIQUE");
        var rattrapees = formalites.Count(f => f.Rattrapee);
        flux.Add(Etape("Registre", Operation("Registre",
            ("Titre", numero is null ? "Registre des formalités non certifié (brouillon)" : "Registre des formalités certifié par le Greffier"),
            ("Numero", numero ?? "sans numéro (brouillon)"),
            ("Suite", precedent is null ? "Premier registre." : $"Suite du registre n° {precedent.Numero}, clos le {Instant(precedent.Au)}."),
            ("Du", Instant(du)), ("Au", Instant(au)), ("Premier", premier ?? ""), ("Dernier", dernier ?? ""),
            ("Nombre", Formalites(formalites.Count)),
            ("Rattrapees", rattrapees == 0 ? "Aucune formalité rattrapée." : $"{rattrapees} formalité(s) datée(s) avant le {Instant(du)}, absente(s) du registre précédent, rattrapée(s) ici."),
            ("EditeLe", maintenant.ToString("dd/MM/yyyy HH:mm", Inv)), ("Par", agent),
            ("Manquants", expliques.Count + trous.Count == 0 ? "Numéros sans formalité : aucun." : "Numéros sans formalité :"))));
        foreach (var f in formalites)
            flux.Add(Etape("Formalite", Operation("Formalite",
                ("Numero", f.Numero ?? ""), ("Date", Instant(f.Date)), ("Type", f.Type), ("Gestion", f.Gestion), ("Denomination", f.Denomination),
                ("Note", f.Rattrapee ? "rattrapée" : ""))));
        foreach (var m in expliques.Select(e => (e.Numero, e.Motif)).Concat(trous.Select(t => (Numero: t, Motif: "sans formalité ni motif (trou)"))).OrderBy(x => x.Numero, StringComparer.Ordinal))
            flux.Add(Etape("Manquant", Operation("Manquant", ("Numero", m.Numero), ("Motif", m.Motif))));
        return flux;
    }

    /// <summary>« 16/03/2026 16:39:36.000 » : la date exacte d'une borne, au millieme comme RGAUT_DATE_MIN/MAX (ULT_R9CREG.cls, CONVERT 121).</summary>
    internal static string Instant(DateTime d) => d.ToString("dd/MM/yyyy HH:mm:ss.fff", Inv);

    private static DateTime ALaSeconde(DateTime d) => new(d.Ticks - d.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);

    private static string Borne(string s, int n) => s.Length <= n ? s : s[..n];

    /// <summary>
    /// La maquette du registre dans la base du greffe : deja la (celle du greffe, ou celle posee par un registre precedent), rien ; sinon la
    /// V3 la depose -- son .docx dans GED_RIG (archive ZIP « &lt;guid&gt;.docx ») et sa ligne v2.MAQUETTE, comme RegistreArrivees.MaquetteAsync
    /// (les quatre bit obligatoires de la v2.MAQUETTE de RIG_DEV : USE_DOCX a 1, les trois autres a 0). Rend vrai si elle vient d'etre deposee.
    /// </summary>
    private static async Task<bool> MaquetteAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using (var r = await geste.LireAsync("SELECT 1 FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE = @c", ct,
                         new SqlParameter("@c", MaquetteRegistreChronologique.Code)))
            if (await r.ReadAsync(ct)) return false;
        var numero = Guid.NewGuid().ToString().ToUpperInvariant();
        var nom = $"{numero}.docx";
        byte[] archive;
        using (var memoire = new MemoryStream())
        {
            using (var zip = new ZipArchive(memoire, ZipArchiveMode.Create, leaveOpen: true))
            using (var entree = zip.CreateEntry(nom, CompressionLevel.Optimal).Open())
                entree.Write(MaquetteRegistreChronologique.Docx());
            archive = memoire.ToArray();
        }
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numero, ["GDRG_EXTENSION"] = "docx", ["GDRG_FICHIER"] = archive, ["GDRG_NOM_FICHIER"] = nom,
            ["GDRG_REFERENCE"] = "MAQUETTE.MQTT_NUM_DOCUMENT_DOCX",
            ["GDRG_LOGIN_NT_ARCHIVAGE"] = geste.Agent.CompteWindows, ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant,
        }, ct);
        var valeurs = new Dictionary<string, object>
        {
            ["MQTT_CODE_MAQUETTE"] = MaquetteRegistreChronologique.Code, ["MQTT_LIBELLE"] = MaquetteRegistreChronologique.Libelle,
            ["MQTT_NUM_DOCUMENT_DOCX"] = numero, ["MQTT_EXTENSION"] = "docx", ["MQTT_TYPE_MAQUETTE"] = "RIG",
            ["MQTT_CODE_PROCESSUS_COMPATIBLE"] = RoutesRegistreChronologique.Fonction,
            ["MQTT_USE_DOCX"] = true, ["MQTT_ENTETE_FORMAT_PLIEUSE"] = false, ["MQTT_IS_ENVOI_MAIL_FORMAT_ORIGINE"] = false, ["MQTT_AFFICHER_VDOSSIER"] = false,
            ["MQTT_INFO_ERREUR_CONVERSION"] = "Maquette fournie par RIG v3 (registre chronologique, SED-018) : celle de RIG v2 (LCHRORC_3_IMP) est un état VB6.",
        };
        var presentes = await EditionsV2.ColonnesAsync(geste, "v2.MAQUETTE", ct);
        var colonnes = valeurs.Keys.Where(presentes.Contains).ToList();
        await geste.EcrireAsync($"INSERT INTO v2.MAQUETTE ({string.Join(", ", colonnes)}) VALUES ({string.Join(", ", colonnes.Select(c => "@" + c))})", ct,
            [.. colonnes.Select(c => new SqlParameter("@" + c, valeurs[c]))]);
        return true;
    }
}
