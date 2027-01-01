using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES AVIS JUDICIAIRES POUR LA BANQUE DE FRANCE (EDI « BDF_JUD ») refaits par la V3 (lot 14 du plan-9ec7f16d, 23/12/2026).
//
// La V2 : Edi\DLL\EdiMetier\EdiBanqueFrance\EdiBanqueFranceAvisJUDEdiSortant.cs, joué chaque soir à 18 h (EDI_GREFFE_2025 : 374 fichiers, tous construits à
// 18:00). Un jugement écrit une ligne EDI_BDF ; l'automate :
//   1. EXTRAIT chaque ligne sans numéro de fichier, d'effet échu, dont la procédure existe : l'avis de 350 caractères par ligne (10 entête, 21 état civil d'une
//      personne physique, 25 jugement, 26 narratif par tranches de 300, 90 nombre de lignes). Un débiteur NON INSCRIT reçoit un numéro de gestion « 2026F00020 » :
//      celui de son SIREN (ou de sa procédure) s'il en a déjà un, sinon le suivant de l'année. La ligne porte le numéro du FLUX en attendant celui du fichier ;
//   2. CONSTRUIT « BDF_JUD_<n° sur 10 chiffres>1.txt » : comme celui des avis RCS, mais chaque greffe actif SANS avis y a aussi son bloc, vide (« 950000 »).
// La V3 lit la base V3 du greffe (v2.EDI_BDF, procédures, inscrits, non-inscrits, rcs.Adresse, ref.*) et écrit la base commune. Rien n'est envoyé ici : le
// dépôt chez le partenaire est TransportFichiers.cs. Banc : tests\EchangesCheck\BanqueDeFrance.cs (témoin V2, et le vrai fichier du 17/02/2026).
//
// DEUX ÉCARTS VOULUS. Une donnée illisible (adresse effacée, pays inconnu, date de naissance non numérique) fait lever la V2, qui garde alors une ligne 21
// COUPÉE, hors format : la V3 n'écrit pas la ligne 21, comme pour une donnée manquante, et le dit au journal. Deux établissements d'un non-inscrit : la V2 prend
// celui que SQL Server rend, la V3 le premier créé.
// ============================================================

/// <summary>Le fichier à lignes de 350 caractères que reçoit la Banque de France, commun aux avis RCS et aux avis judiciaires.</summary>
internal static class FichierBanqueDeFrance
{
    internal static string Ligne(string texte) => FluxSortants.Alphanumerique(texte, AvisRcsBanqueDeFrance.Largeur);

    private static string Nombre(int n) => n.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0');

    /// <summary>
    /// ConstruireFichier() des deux EDI (EdiBanqueFranceAvisRCSEdiSortant.cs:157-245, EdiBanqueFranceAvisJUDEdiSortant.cs, « Construire fichier ») : les flux de
    /// tous les greffes en UN fichier, inscrit dans la base commune, déposé dans <paramref name="dossierSortie"/>, puis <paramref name="noter"/> écrit son numéro
    /// et sa date dans la base de chaque greffe (@fichier, @le, @ids). <paramref name="greffesVides"/> : un greffe actif sans avis a son bloc vide. <paramref name="anomalie"/> : un flux hors format est écarté en
    /// erreur d'intégration, les autres partent ; tous écartés, aucun fichier (avis RCS seulement, comme RIG v2 2026.6.6).
    /// </summary>
    internal static async Task<FichierConstruit?> ConstruireAsync(SqlConnection commune, string codeEdi, bool greffesVides, string noter, string classe,
        IReadOnlyCollection<string> actifs, Func<string, CancellationToken, Task<SqlConnection>> ouvrirBaseGreffe, string? dossierSortie, string idfCft,
        Func<DateTime> maintenant, CancellationToken ct, Func<string, string?>? anomalie = null)
    {
        var erreurs = new List<string>();
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        // Deux serveurs ou deux passages ne construisent pas le même fichier : le second attend, puis ne trouve plus rien.
        await using (var verrou = new SqlCommand("EXEC sp_getapplock @Resource = @cle, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = -1;", commune, tx))
        {
            verrou.Parameters.AddWithValue("@cle", "edi-construire-" + codeEdi);
            await verrou.ExecuteNonQueryAsync(ct);
        }
        var flux = await FluxSortants.AReunirAsync(commune, tx, codeEdi, actifs, ct);
        if (flux.Count == 0) return null;
        if (anomalie is not null)
        {
            var conformes = new List<FluxAReunir>();
            foreach (var f in flux)
                if (anomalie(FluxSortants.Ansi.GetString(f.Flux).TrimEnd('\r', '\n')) is { } a)
                {
                    erreurs.Add($"{classe}.ConstruireFichier : flux {f.Id} du greffe {f.CodeGreffe} écarté du fichier {codeEdi} : {a}");
                    await FluxSortants.EcarterAsync(commune, tx, f.Id, erreurs[^1], ct);
                }
                else conformes.Add(f);
            if (conformes.Count == 0)
            {
                await tx.CommitAsync(ct);
                return new FichierConstruit(0, "", [], 0, null, erreurs);   // pas de fichier vide, mais les erreurs vont au journal
            }
            flux = conformes;
        }

        var genereLe = maintenant();
        var id = await FluxSortants.InscrireFichierAsync(commune, tx, codeEdi, "TXT", idfCft, maintenant(), ct);
        var chrono = FluxSortants.Numerique(id.ToString(CultureInfo.InvariantCulture), 10) + "1";
        var nom = codeEdi + "_" + chrono + ".txt";

        // Ligne à ligne comme la V2 (WriteLine : CRLF) ; les lignes d'entête sur 350 caractères.
        var texte = new StringBuilder();
        void Ecrire(string ligne) => texte.Append(ligne).Append("\r\n");
        Ecrire(Ligne("01" + maintenant().ToString("yyyyMMdd", CultureInfo.InvariantCulture) + chrono));
        var parGreffe = flux.GroupBy(f => f.CodeGreffe).ToDictionary(g => g.Key, g => g.ToList());
        var greffes = (greffesVides ? actifs.Union(parGreffe.Keys) : parGreffe.Keys).Order(StringComparer.Ordinal).ToList();
        foreach (var greffe in greffes)
        {
            var avis = parGreffe.GetValueOrDefault(greffe) ?? [];
            // FLUSOR_CODE_GREFFE est un char(4) dans la V2 : un code plus court y est complété par des blancs.
            Ecrire(Ligne("05" + greffe.PadRight(4) + "04"));
            foreach (var f in avis) Ecrire(FluxSortants.Ansi.GetString(f.Flux));
            Ecrire(Ligne("95" + Nombre(avis.Count)));
        }
        Ecrire(Ligne("99" + Nombre(greffes.Count) + Nombre(flux.Count)));
        var contenu = FluxSortants.Ansi.GetBytes(texte.ToString());

        // Écrit sous un nom provisoire, renommé une fois la base à jour : un fichier du dossier de sortie est toujours un fichier inscrit.
        string? chemin = null, provisoire = null;
        if (!string.IsNullOrWhiteSpace(dossierSortie))
        {
            Directory.CreateDirectory(dossierSortie);
            chemin = Path.Combine(dossierSortie, nom);
            provisoire = chemin + ".encours";
            await File.WriteAllBytesAsync(provisoire, contenu, ct);
        }
        try
        {
            await FluxSortants.FinirFichierAsync(commune, tx, id, nom, contenu, chemin, [.. flux.Select(f => f.Id)], genereLe, ct);
            await tx.CommitAsync(ct);
        }
        catch when (provisoire is not null)
        {
            File.Delete(provisoire);
            throw;
        }
        if (provisoire is not null) File.Move(provisoire, chemin!, overwrite: false);

        // Chaque avis reçoit le numéro et la date du fichier, dans la base de son greffe, hors transaction comme la V2.
        foreach (var (greffe, avis) in parGreffe)
        {
            try
            {
                await using var baseGreffe = await ouvrirBaseGreffe(greffe, ct);
                await using var maj = new SqlCommand(noter, baseGreffe);
                maj.Parameters.Add(new SqlParameter("@fichier", SqlDbType.Int) { Value = id });
                maj.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = genereLe });
                maj.Parameters.Add(new SqlParameter("@ids", SqlDbType.VarChar, -1) { Value = string.Join(',', avis.Where(f => f.RigId is not null).Select(f => f.RigId)) });
                await maj.ExecuteNonQueryAsync(ct);
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException or BaseGreffeInjoignable or GreffeInconnu)
            {
                erreurs.Add($"{classe}.ConstruireFichier : le fichier {nom} est construit, mais les avis du greffe {greffe} n'ont pas reçu son numéro : {e.Message}");
            }
        }
        return new FichierConstruit(id, nom, contenu, flux.Count, chemin, erreurs);
    }
}

public static class AvisJudiciairesBanqueDeFrance
{
    /// <summary>Le code de l'EDI (EDI_SORTANT.EDISOR_CODE_EDI de la V2).</summary>
    public const string CodeEdi = "BDF_JUD";

    private const string Classe = "EdiBanqueFranceAvisJUDEdiSortant";

    /// <summary>_EdiBdfAExtraire de la V2 : sans numéro de fichier, d'effet échu, d'une procédure connue.</summary>
    private const string AExtraire = """
        FROM v2.EDI_BDF AS e WHERE e.EDIBDF_NUMFICHIER IS NULL AND e.EDIBDF_DATE_EFFET_JGT <= @le
          AND EXISTS (SELECT 1 FROM pcol.ProcedureCollective AS p WHERE p.NumeroProcedure = e.EDIBDF_NUM_PC)
        """;

    public static async Task<bool> AvisAExtraireAsync(SqlConnection baseGreffe, DateTime le, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) 1 " + AExtraire, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = le });
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>ExtraireRig(greffe) : un flux par avis ; un avis en échec reste à extraire et n'arrête pas les autres.</summary>
    public static async Task<BilanExtraction> ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, Func<DateTime> maintenant, CancellationToken ct)
    {
        var ids = new List<int>();
        await using (var cmd = new SqlCommand("SELECT e.EDIBDF_ID_EDIBDF " + AExtraire + " ORDER BY e.EDIBDF_NUM_GESTION, e.EDIBDF_ID_EDIBDF;", baseGreffe))
        {
            cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = maintenant() });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        }
        var (erreurs, extraits) = (new List<string>(), 0);
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            try { await ExtraireAsync(baseGreffe, commune, greffe, id, maintenant(), erreurs, ct); extraits++; }
            catch (Exception e) when (e is SqlException or InvalidOperationException)
            {
                erreurs.Add($"{Classe}.ExtraireRig : avis judiciaire {id} du greffe {greffe} non extrait : {e.Message}");
            }
        }
        if (extraits != ids.Count)
            erreurs.Add($"{Classe}.ExtraireRig : Le nombre d'avis judiciaires traités {extraits} est différent du nombre à traiter {ids.Count} pour le greffe {greffe}");
        return new BilanExtraction(greffe, ids.Count, extraits, erreurs);
    }

    private static async Task ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, int id, DateTime le, List<string> erreurs, CancellationToken ct)
    {
        // Le verrou tient le compteur « F » du greffe : deux passages ne donnent pas le même numéro à deux non-inscrits.
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        await using (var verrou = new SqlCommand("EXEC sp_getapplock @Resource = N'edi-extraire-BDF_JUD', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = -1;", baseGreffe, tx))
            await verrou.ExecuteNonQueryAsync(ct);
        var a = await LireAsync(baseGreffe, tx, "SELECT * FROM v2.EDI_BDF WHERE EDIBDF_ID_EDIBDF = @id AND EDIBDF_NUMFICHIER IS NULL;", ct, ("@id", id));
        if (a is null) return;   // pris par un autre passage

        var (pc, siren, gestion) = (a.T("EDIBDF_NUM_PC"), a.T("EDIBDF_NUM_SIREN"), a.T("EDIBDF_NUM_GESTION"));
        if (gestion.Length == 0) gestion = await NumeroNonInscritAsync(baseGreffe, tx, siren, pc, le.Year, ct);

        var lignes = new List<string> { FichierBanqueDeFrance.Ligne("10  " + FluxSortants.Alphanumerique(gestion, 10) + "N" + (a.T("EDIBDF_TYPE_ENTITE") is { Length: > 0 } t ? t : " ") + siren) };
        var p = await PersonneAsync(baseGreffe, tx, pc, ct);
        if (p.Rubrique21.Length > 0) lignes.Add(p.Rubrique21);
        if (p.Erreur is not null) erreurs.Add($"{Classe}.CreerRubrique21 : avis {id}, procédure {pc} : {p.Erreur}");
        string Jour(string colonne) => a.D(colonne)?.ToString("yyyyMMdd", CultureInfo.InvariantCulture) ?? new string(' ', 8);
        lignes.Add(FichierBanqueDeFrance.Ligne("25" + FluxSortants.Alphanumerique(a.T("EDIBDF_CODE_JGT_BDF"), 3) + Jour("EDIBDF_DATE_EFFET_JGT") + Jour("EDIBDF_DATE_ECH_JGT")
            + Jour("EDIBDF_DATE_CESS_PAIEMENT") + FluxSortants.Alphanumerique(pc, 10) + a.T("EDIBDF_CODE_ACTION")));
        var narratif = a.T("EDIBDF_NARRATIF_JGT").Trim().Replace("\r\n", " ");
        for (var i = 0; i * 300 < narratif.Length; i++)
            lignes.Add(FichierBanqueDeFrance.Ligne("26" + (i + 1).ToString("00", CultureInfo.InvariantCulture) + narratif[(i * 300)..Math.Min(narratif.Length, (i + 1) * 300)]));
        lignes.Add(FichierBanqueDeFrance.Ligne("90" + (lignes.Count - 1).ToString("0000", CultureInfo.InvariantCulture)));

        var entite = a.T("EDIBDF_TYPE_ENTITE");
        var reference = a.T("EDIBDF_CODE_JGT_BDF") + " / " + a.T("EDIBDF_CODE_EVE_PRO_RIG") + (entite.Length > 0 ? " / " + entite : " ") + " / " + pc + " / " + gestion
            + " / " + a.T("EDIBDF_CODE_ACTION") + " / " + (p.Denomination.Length > 0 ? p.Denomination : "???") + " (" + (p.EstMorale ? "PM" : "PP") + (p.EstNonInscrit ? " NI" : "") + ")"
            + (p.Message.Length > 0 ? " / " + p.Message : " ");

        int flux;
        await using (var edi = (SqlTransaction)await commune.BeginTransactionAsync(ct))
        {
            flux = await FluxSortants.EcrireAsync(commune, edi, CodeEdi, greffe, id, EtatsFluxSortant.Extrait, FluxSortants.Ansi.GetBytes(string.Join("\r\n", lignes)), "TXT",
                FluxEntrants.Couper(reference, FluxEntrants.LongueurReference), null, le, ct);
            await edi.CommitAsync(ct);
        }
        // La ligne porte le numéro du flux jusqu'à la construction du fichier : c'est ce qui la sort de la sélection. Une coupure avant cette écriture la laisse
        // à extraire, et le même flux est repris (FluxSortants.EcrireAsync), pas doublé.
        await using var maj = new SqlCommand("""
            UPDATE v2.EDI_BDF SET EDIBDF_NUMFICHIER = @flux, EDIBDF_NUM_GESTION = CASE WHEN CHARINDEX('F', @g) > 1 THEN @g ELSE EDIBDF_NUM_GESTION END WHERE EDIBDF_ID_EDIBDF = @id;
            """, baseGreffe, tx);
        maj.Parameters.Add(new SqlParameter("@flux", SqlDbType.BigInt) { Value = flux });
        maj.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 10) { Value = gestion });
        maj.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        await maj.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Le numéro de gestion d'un non-inscrit : celui d'un avis précédent du même SIREN (de la même procédure sans SIREN), sinon le suivant de l'année.</summary>
    private static async Task<string> NumeroNonInscritAsync(SqlConnection cn, SqlTransaction tx, string siren, string pc, int annee, CancellationToken ct)
    {
        var cle = siren.Length > 0 ? "EDIBDF_NUM_SIREN" : "EDIBDF_NUM_PC";
        var deja = await LireAsync(cn, tx, $"SELECT TOP (1) EDIBDF_NUM_GESTION AS N FROM v2.EDI_BDF WHERE {cle} = @v AND EDIBDF_NUM_GESTION IS NOT NULL ORDER BY EDIBDF_ID_EDIBDF;",
            ct, ("@v", siren.Length > 0 ? siren : pc));
        if (deja is not null) return deja.T("N");
        var maxi = (await LireAsync(cn, tx, "SELECT MAX(EDIBDF_NUM_GESTION) AS N FROM v2.EDI_BDF WHERE EDIBDF_NUM_GESTION LIKE @f;", ct, ("@f", $"{annee}F%")))!.T("N");
        return maxi.Length == 0 ? $"{annee}F00001" : maxi[..5] + (int.Parse(maxi.AsSpan(5, 5), CultureInfo.InvariantCulture) + 1).ToString("00000", CultureInfo.InvariantCulture);
    }

    private sealed record Personne(string Rubrique21 = "", string Denomination = "", bool EstMorale = false, bool EstNonInscrit = false, string Message = "", string? Erreur = null);

    /// <summary>
    /// CreerRubrique21 de la V2 : l'état civil du débiteur, personne physique inscrite ou non inscrite. Une donnée obligatoire manquante : pas de ligne 21. Une
    /// personne morale n'en a pas. Les deux branches de la V2 (INSCRIT_PP, NON_INSCRIT) sont la même suite de champs, lue ici sous les mêmes noms.
    /// </summary>
    private static async Task<Personne> PersonneAsync(SqlConnection cn, SqlTransaction tx, string pc, CancellationToken ct)
    {
        var l = await LireAsync(cn, tx, """
            SELECT TOP (1) pm.IdInscrit AS Morale, pm.Denomination AS DenominationMorale, pp.IdInscrit AS Physique, n.Id AS NonInscrit,
                   n.Denomination AS DenominationNonInscrit, x.*, a.Id AS Adresse, a.NumeroVoie, a.NomVoie, a.CodePostal, a.Localite, a.CodeInsee,
                   v.Libelle AS TypeVoie, pn.CodeDeuxLettres AS PaysNaissance, pa.CodeDeuxLettres AS PaysAdresse, pa.Code AS PaysAdresseConnu
            FROM pcol.ProcedureCollective AS p
            LEFT JOIN rcs.Dossier AS d ON d.Id = p.IdDossier AND d.Genre = N'Rcs'
            LEFT JOIN rcs.InscritMoral AS pm ON pm.IdDossier = d.Id
            LEFT JOIN rcs.InscritPhysique AS pp ON pp.IdDossier = d.Id
            LEFT JOIN rcs.NonInscrit AS n ON n.IdDossier = p.IdDossier
            LEFT JOIN rcs.Etablissement AS et ON et.IdDossier = n.IdDossier
            OUTER APPLY (SELECT pp.Patronyme, pp.Prenoms, pp.NomUsage, pp.Civilite, pp.DateNaissance AS NeLe, pp.NaissanceNonControlee AS NeVers, pp.PaysNaissance AS Pays,
                                pp.LieuNaissance AS Lieu, pp.DepartementNaissance AS Departement, pp.ArrondissementNaissance AS Arrondissement, pp.IdAdresseDomicile AS IdAdresse
                         WHERE pp.IdDossier IS NOT NULL
                         UNION ALL
                         SELECT n.Patronyme, n.Prenoms, n.NomUsage, n.Civilite, n.DateNaissance, n.NaissanceNonControlee, n.PaysNaissance, n.LieuNaissance,
                                n.DepartementNaissance, n.ArrondissementNaissance, et.IdAdresse
                         WHERE pp.IdDossier IS NULL) AS x
            LEFT JOIN rcs.Adresse AS a ON a.Id = x.IdAdresse
            LEFT JOIN ref.TypeVoie AS v ON v.Code = a.TypeVoie
            LEFT JOIN ref.Pays AS pn ON pn.Code = x.Pays
            LEFT JOIN ref.Pays AS pa ON pa.Code = a.Pays
            WHERE p.NumeroProcedure = @pc ORDER BY p.Id, et.Id;
            """, ct, ("@pc", pc));
        if (l is null) return new Personne();
        if (l["Morale"] is not null) return new Personne(Denomination: l.T("DenominationMorale"), EstMorale: true);
        var nonInscrit = l["Physique"] is null;
        if (nonInscrit && l["NonInscrit"] is null)
            return new Personne("21" + new string(' ', 5), Message: "La personne n'est ni une PP ni un NI alors que ce n'est pas une PM.");

        if (l.T("Patronyme").Length == 0)
            return nonInscrit ? new Personne(Denomination: l.T("DenominationNonInscrit"), EstMorale: true, EstNonInscrit: true) : new Personne();
        var personne = new Personne(Denomination: l.T("Patronyme"), EstNonInscrit: nonInscrit);
        if (l.T("Prenoms").Length == 0) return personne;
        personne = personne with { Denomination = (l.T("Patronyme") + " " + l.T("Prenoms")).Trim() };

        var ligne = new StringBuilder("21     ");
        void Champ(string valeur, int longueur) => ligne.Append(FluxSortants.Alphanumerique(valeur, longueur));
        Champ(l.T("Patronyme"), 52);
        Champ(l.T("Prenoms"), 27);
        Champ(l.T("Civilite") == "MR" ? "" : l.T("NomUsage"), 32);
        if (l.D("NeLe") is { } ne) ligne.Append(ne.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        else if (l.T("NeVers").Length == 0) return personne;
        else if (int.TryParse(l.T("NeVers"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var vers)) ligne.Append(vers.ToString("00000000", CultureInfo.InvariantCulture));
        else return personne with { Erreur = $"date de naissance illisible (« {l.T("NeVers")} »), ligne d'état civil omise" };
        if (l.T("PaysNaissance").Length == 0) return personne;
        Champ(l.T("PaysNaissance"), 2);
        var francais = l.T("Pays") == "FRA";
        var insee = francais ? await CommuneInseeAsync(cn, tx, l.T("Lieu"), l.T("Departement"), l.T("Arrondissement"), ct) : "";
        if (francais && insee.Length == 0) return personne;
        Champ(insee, 5);
        if (l.T("Lieu").Length == 0) return personne;   // hors de France, le lieu est la seule commune connue
        Champ(l.T("Lieu"), 32);
        if (l["IdAdresse"] is null) return personne;
        if (l["Adresse"] is null || l["PaysAdresseConnu"] is null) return personne with { Erreur = "adresse introuvable ou de pays inconnu, ligne d'état civil omise" };
        Champ(string.Join(' ', new[] { l.T("NumeroVoie"), l.T("TypeVoie"), l.T("NomVoie") }.Where((v, i) => v.Length > 0 || (i == 2 && l.T("NumeroVoie").Length + l.T("TypeVoie").Length > 0))), 96);
        // Le code postal et le pays manquants ne sont pas remplacés par des blancs, comme dans la V2 : la suite de la ligne se décale (défaut signalé dans traitements.md).
        if (l.T("CodePostal").Length > 0) Champ(l.T("CodePostal"), 5);
        else if (francais) return personne;
        if (l.T("Localite").Length == 0) return personne;
        Champ(l.T("Localite"), 36);
        Champ(l.T("CodeInsee"), 5);
        if (l.T("PaysAdresse").Length > 0) Champ(l.T("PaysAdresse"), 2);
        else if (!francais) return personne;
        ligne.Append(l.T("Civilite") switch { "MR" or "ME" => "M", "MLLE" or "MME" => "F", _ => "I" });
        return personne with { Rubrique21 = FichierBanqueDeFrance.Ligne(ligne.ToString()) };
    }

    /// <summary>
    /// COMMUNE.GetCOMMUNE de la V2 (RigMetier\TableRef\COMMUNE.cs:22-40, :139-201) : le nom sans tiret, apostrophe ni accent, « ST » en toutes lettres ;
    /// l'arrondissement de Paris, Lyon ou Marseille (le premier à défaut) ; en métropole par le début du code INSEE, outre-mer par celui du code postal ; sans
    /// département, seulement si le nom est unique. Rend le code INSEE, vide si la commune n'est pas trouvée.
    /// </summary>
    internal static async Task<string> CommuneInseeAsync(SqlConnection cn, SqlTransaction? tx, string nom, string departement, string arrondissement, CancellationToken ct)
    {
        if (nom.Length == 0) return "";
        nom = nom.Replace('-', ' ').Replace('\'', ' ').Trim();
        foreach (var (lettres, sans) in new[] { ("éèëêÉÈÊ", "e"), ("öôÔÖ", "o"), ("ïÏÎ", "i"), ("çÇ", "c"), ("œ", "oe"), ("âÂäÄàÀ", "a"), ("üùÜÙ", "u") })
            nom = Regex.Replace(nom, $"[{lettres}]", sans);
        if (nom.StartsWith("ST ", StringComparison.CurrentCulture)) nom = "SAINT " + nom[3..];
        if (nom.StartsWith("STE ", StringComparison.CurrentCulture)) nom = "SAINTE " + nom[4..];
        var ville = new (string Nom, int Dernier)[] { ("PARIS", 20), ("LYON", 9), ("MARSEILLE", 16) }
            .FirstOrDefault(v => string.Equals(nom, v.Nom, StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(nom, $"(?i){v.Nom} [0-9]"));
        if (ville.Nom is null) arrondissement = "";
        else
        {
            if (!string.Equals(nom, ville.Nom, StringComparison.OrdinalIgnoreCase)) (arrondissement, nom) = (nom[(ville.Nom.Length + 1)..].Trim(), ville.Nom);
            var chiffres = Regex.Match(arrondissement, "[0-9]+").Value;
            arrondissement = !int.TryParse(chiffres, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n == 0 || n > ville.Dernier ? "01" : chiffres.PadLeft(2, '0');
        }
        var lues = new List<string>();
        await using var cmd = new SqlCommand(string.IsNullOrWhiteSpace(departement)
            ? "SELECT TOP (2) CodeInsee FROM ref.Commune WHERE Nom = @nom;"
            : $"""
               SELECT TOP (1) CodeInsee FROM ref.Commune WHERE Nom = @nom AND LEFT({(departement.Length == 2 ? "CodeInsee" : "CodePostal")}, LEN(@dpt)) = @dpt
                 AND (@ardt = N'' OR RIGHT(CodePostal, 2) = @ardt) ORDER BY EstPerime, Id;
               """, cn, tx);
        cmd.Parameters.AddWithValue("@nom", nom);
        cmd.Parameters.AddWithValue("@dpt", departement.Replace("'", ""));
        cmd.Parameters.AddWithValue("@ardt", arrondissement);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) lues.Add(r.IsDBNull(0) ? "" : r.GetString(0));
        return lues.Count == 1 ? lues[0] : "";
    }

    /// <summary>ConstruireFichier() : voir <see cref="FichierBanqueDeFrance"/> ; un greffe actif sans avis a son bloc vide.</summary>
    public static Task<FichierConstruit?> ConstruireAsync(SqlConnection commune, IReadOnlyCollection<string> actifs, Func<string, CancellationToken, Task<SqlConnection>> ouvrirBaseGreffe,
                                                          string? dossierSortie, string idfCft, Func<DateTime> maintenant, CancellationToken ct)
        => FichierBanqueDeFrance.ConstruireAsync(commune, CodeEdi, greffesVides: true, """
            UPDATE v2.EDI_BDF SET EDIBDF_NUMFICHIER = @fichier, EDIBDF_DATE_INSERTION_DANS_FICHIER = @le
            WHERE EDIBDF_ID_EDIBDF IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ','));
            """, Classe, actifs, ouvrirBaseGreffe, dossierSortie, idfCft, maintenant, ct);

    internal static async Task<LigneLue?> LireAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (n, v) in p)
            if (v is string s) cmd.Parameters.Add(new SqlParameter(n, SqlDbType.VarChar, 8000) { Value = s }); else cmd.Parameters.AddWithValue(n, v);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? LigneLue.De(r) : null;
    }
}

/// <summary>Une ligne lue, par nom de colonne ; un texte vide pour un null, comme DBString.Valeur de la V2.</summary>
internal sealed class LigneLue
{
    private readonly Dictionary<string, object?> valeurs = new(StringComparer.OrdinalIgnoreCase);

    internal static LigneLue De(SqlDataReader r)
    {
        var l = new LigneLue();
        for (var i = 0; i < r.FieldCount; i++) l.valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
        return l;
    }

    internal object? this[string colonne] => valeurs[colonne];
    internal string T(string colonne) => valeurs[colonne] switch { null => "", string s => s, var v => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" };
    internal DateTime? D(string colonne) => valeurs[colonne] as DateTime?;
}

/// <summary>
/// LES AVIS JUDICIAIRES, LE SOIR : « extraire » à partir de 18:00 (heure du greffe, celle de la V2), « construire » à partir de 18:05, jusqu'à la fin de nuit commune
/// aux avis RCS. Mêmes greffes, même partenaire et même dossier que les avis RCS (EnvoiAvisRcsBanqueDeFrance.cs) : la base V2 d'un greffe se coupe pour les deux.
/// </summary>
public sealed class EnvoiAvisJudiciairesBanqueDeFrance : EchangePlanifie
{
    public const string NomTraitement = "echanges-bdf-jud", ChargeExtraire = "extraire", ChargeConstruire = "construire";

    public const string CleHeure = "Echanges:BanqueDeFrance:HeureJudiciaire", CleHeureFichier = "Echanges:BanqueDeFrance:HeureFichierJudiciaire";

    private readonly TimeSpan heure, heureFichier, fin;
    private readonly string? dossierSortie;
    private readonly string idfCft;

    public EnvoiAvisJudiciairesBanqueDeFrance(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision,
                                              IConfiguration configuration, TimeProvider? horloge = null)
        : base(catalogue, commune, journal, supervision, configuration, EnvoiAvisRcsBanqueDeFrance.CleGreffes, horloge)
    {
        heure = Heure(CleHeure, new TimeSpan(18, 0, 0));
        heureFichier = Heure(CleHeureFichier, new TimeSpan(18, 5, 0));
        fin = Heure(EnvoiAvisRcsBanqueDeFrance.CleFin, new TimeSpan(6, 0, 0));
        dossierSortie = Dossier(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie);
        idfCft = configuration[EnvoiAvisRcsBanqueDeFrance.CleIdfCft] is { Length: > 0 } i ? i.Trim() : AvisRcsBanqueDeFrance.IdfCftParDefaut;
    }

    public override string Nom => NomTraitement;

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var charges = new List<string>();
        if (Dans(local.TimeOfDay, heure, fin))
        {
            await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe.Code, ct);
            if (await AvisJudiciairesBanqueDeFrance.AvisAExtraireAsync(baseGreffe, Maintenant(), ct)) charges.Add(ChargeExtraire);
        }
        if (Dans(local.TimeOfDay, heureFichier, fin) && (await FluxSortants.AReunirAsync(cn, null, AvisJudiciairesBanqueDeFrance.CodeEdi, [greffe.Code], ct)).Count > 0)
            charges.Add(ChargeConstruire);
        return charges;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge == ChargeConstruire)
            return (await AvisJudiciairesBanqueDeFrance.ConstruireAsync(cn, await ActifsAsync(ct), Catalogue.OuvrirBaseV3Async, dossierSortie, idfCft, Maintenant, ct))?.Erreurs ?? [];
        if (charge != ChargeExtraire) throw ChargeInconnue(charge);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        return (await AvisJudiciairesBanqueDeFrance.ExtraireAsync(baseGreffe, cn, greffe, Maintenant, ct)).Erreurs;
    }
}
