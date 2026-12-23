using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES AVIS RCS POUR LA BANQUE DE FRANCE (EDI « BDF_RCS ») refaits par la V3 (lot 3 du plan-72560f4a, 19/12/2026).
//
// La V2 : Edi\DLL\EdiMetier\EdiBanqueFrance\EdiBanqueFranceAvisRCSEdiSortant.cs (306 lignes), joue par l'automate EDI
// chaque soir vers 20 h (EDI_GREFFE_2025 de SQL-DEV\DEV, lu le 19/12/2026 : 378 des 388 fichiers BDF_RCS de 2025 construits
// entre 20 h et 21 h, 528 201 flux de 39 greffes). RIG ecrit l'avis (texte deja au format Banque de France, lignes de 350
// caracteres) dans EDI_BDF_RCS a l'etat « 2 » (a envoyer) ; l'automate :
//   1. EXTRAIT chaque avis a envoyer d'un dossier qui a son SIREN definitif : un flux par avis, « #NUSIREN# » remplace par le
//      SIREN du dossier ; l'avis passe a « 3 » (envoye) ;
//   2. CONSTRUIT un fichier BDF_RCS_<numero sur 10 chiffres>1.txt avec les flux de tous les greffes : entete « 01 », par
//      greffe « 05 » + code + « 04 » ... « 95 » + nombre d'avis, fin « 99 » + nombre de greffes + nombre d'avis, chaque ligne
//      d'entete de 350 caracteres ; chaque avis recoit le numero et la date du fichier (DBDRC_ID_TRANSMISSION, DBDRC_DATE_ENVOI) ;
//   3. ENVOIE le fichier par CFT au partenaire « FB29 » (EdiSortantEnvoyerFichier) : PAS refait ici, la V3 depose le fichier.
// La V3 lit et ecrit la base V3 du greffe (v2.EDI_BDF_RCS, rcs.Dossier) et la base commune (edi.*). Banc de preuve, qui
// compare au code V2 joue sur les memes donnees : tests\EchangesCheck. Planification : EnvoiAvisRcsBanqueDeFrance.cs.
// ============================================================

/// <summary>Ce que l'extraction d'un greffe a fait : avis a extraire, flux ecrits, et les erreurs (une par avis en echec).</summary>
public sealed record BilanExtraction(string Greffe, int AExtraire, int Extraits, IReadOnlyList<string> Erreurs);

/// <summary>Le fichier construit : son numero, son nom, ses octets, le nombre de flux et ou il a ete depose.</summary>
public sealed record FichierConstruit(int Id, string Nom, byte[] Contenu, int Flux, string? Chemin, IReadOnlyList<string> Erreurs);

public static class AvisRcsBanqueDeFrance
{
    /// <summary>Le code de l'EDI (EDI_SORTANT.EDISOR_CODE_EDI de la V2).</summary>
    public const string CodeEdi = "BDF_RCS";

    /// <summary>Le partenaire CFT de la Banque de France (EDI_SORTANT.EDISOR_CFT_IDF de « BDF_RCS », EDI_GREFFE_2025, lu le 19/12/2026).</summary>
    public const string IdfCftParDefaut = "FB29";

    /// <summary>Largeur d'une ligne d'entete du fichier (EdiBanqueFranceAvisRCSEdiSortant.cs:171).</summary>
    public const int Largeur = 350;

    /// <summary>Etats de l'avis dans EDI_BDF_RCS (eEtatTraitement de RIG v2, RigMetier\TableRef\ETAT_TRAITMENT.cs:12).</summary>
    public const string AEnvoyer = "2", Envoye = "3";

    private const string Classe = "EdiBanqueFranceAvisRCSEdiSortant";

    /// <summary>
    /// Les avis a extraire, comme _EdiBdfRcsAExtraire de la V2 (:118-146) : a l'etat « a envoyer », d'un dossier du registre
    /// au SIREN connu et definitif. La V2 fait une jointure sans ordre ; la V3 les prend par identifiant (l'ordre de la cle).
    /// </summary>
    private const string SqlAExtraire = """
        SELECT e.DBDRC_ID_DBDRC
        FROM v2.EDI_BDF_RCS AS e
        WHERE e.DBDRC_ETAT = @aEnvoyer
          AND EXISTS (SELECT 1 FROM rcs.Dossier AS d
                      WHERE d.Genre = 'Rcs' AND d.NumeroGestion = e.DBDRC_NUM_GESTION AND d.Siren IS NOT NULL AND d.EstSirenProvisoire = 0)
        """;

    /// <summary>Y a-t-il des avis a extraire dans ce greffe ? (la tache de nuit ne depose rien sinon).</summary>
    public static async Task<bool> AvisAExtraireAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"SELECT CASE WHEN EXISTS ({SqlAExtraire}) THEN 1 ELSE 0 END;", baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@aEnvoyer", SqlDbType.VarChar, 2) { Value = AEnvoyer });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    /// <summary>
    /// ExtraireRig(greffe) de la V2 (:51-114) : un flux par avis a envoyer, ecrit dans la base commune ; l'avis passe « envoye ».
    /// Un avis en echec n'arrete pas les autres : il reste « a envoyer » et son erreur est rendue. <paramref name="maintenant"/>
    /// date les flux (DateTime.Now de la V2).
    /// </summary>
    public static async Task<BilanExtraction> ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe,
                                                            Func<DateTime> maintenant, CancellationToken ct)
    {
        var ids = new List<int>();
        await using (var cmd = new SqlCommand(SqlAExtraire + " ORDER BY e.DBDRC_ID_DBDRC;", baseGreffe))
        {
            cmd.Parameters.Add(new SqlParameter("@aEnvoyer", SqlDbType.VarChar, 2) { Value = AEnvoyer });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        }
        var erreurs = new List<string>();
        var extraits = 0;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await ExtraireAsync(baseGreffe, commune, greffe, id, maintenant(), erreurs, ct);
                extraits++;
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException)
            {
                // La V2 annule la transaction EDI, journalise et passe a l'avis suivant (:108-112) : l'avis reste « a envoyer ».
                erreurs.Add($"{Classe}.ExtraireRig : avis {id} du greffe {greffe} non extrait : {e.Message}");
            }
        }
        if (extraits != ids.Count)
            erreurs.Add($"{Classe}.ExtraireRig : le nombre d'avis RCS traités {extraits} est différent du nombre à traiter {ids.Count} pour le greffe {greffe}");
        return new BilanExtraction(greffe, ids.Count, extraits, erreurs);
    }

    private static async Task ExtraireAsync(SqlConnection baseGreffe, SqlConnection commune, string greffe, int id, DateTime le,
                                            List<string> erreurs, CancellationToken ct)
    {
        string numGestion, processus, avis;
        await using (var cmd = new SqlCommand(
            "SELECT DBDRC_NUM_GESTION, DBDRC_CODE_PROCESSUS, DBDRC_AVIS FROM v2.EDI_BDF_RCS WHERE DBDRC_ID_DBDRC = @id;", baseGreffe))
        {
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"Impossible de charger l'avis RCS d'id {id} sur le greffe {greffe}");
            (numGestion, processus, avis) = (r.GetString(0), r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2));
        }
        // DossierRCS.GetDossierRCSByNumGestion de la V2 (RigMetier\_Dossier\DossierRCS.cs:397) : le dossier de ce numero de gestion.
        string? siren = null;
        var dossierTrouve = false;
        await using (var cmd = new SqlCommand("SELECT TOP (1) Siren FROM rcs.Dossier WHERE Genre = 'Rcs' AND NumeroGestion = @n ORDER BY Id;", baseGreffe))
        {
            cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 10) { Value = numGestion });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) (dossierTrouve, siren) = (true, r.IsDBNull(0) ? null : r.GetString(0));
        }

        byte[]? flux = null;
        string? reference = null, erreur = null;
        var etat = EtatsFluxSortant.Extrait;
        if (dossierTrouve)
        {
            flux = FluxSortants.Ansi.GetBytes(avis.Replace("#NUSIREN#", siren ?? "").TrimEnd('\r', '\n'));
            reference = processus + " / " + siren + " / " + numGestion;
            if (reference.Length > 1024) reference = reference[..1024];   // FLUSOR_REFERENCE.VerifieLongueurMax(true)
        }
        else
        {
            etat = EtatsFluxSortant.ErreurIntegration;
            erreur = $"Erreur durant la récupération du dossier RCS n°{numGestion}";
            erreurs.Add($"{Classe}.ExtraireRig : {erreur}");
        }

        await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
        {
            await FluxSortants.EcrireAsync(commune, tx, CodeEdi, greffe, id, etat, flux, "TXT", reference, erreur, le, ct);
            await tx.CommitAsync(ct);
        }
        // Puis l'avis passe « envoye », hors de la transaction EDI comme dans la V2 (:99-105) -- meme quand le dossier manquait.
        try
        {
            await using var maj = new SqlCommand("UPDATE v2.EDI_BDF_RCS SET DBDRC_ETAT = @envoye WHERE DBDRC_ID_DBDRC = @id;", baseGreffe);
            maj.Parameters.Add(new SqlParameter("@envoye", SqlDbType.VarChar, 2) { Value = Envoye });
            maj.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            await maj.ExecuteNonQueryAsync(ct);
        }
        catch (SqlException e)
        {
            // La V2 journalise et compte l'avis comme extrait (:102-104) : le flux est ecrit, il partira.
            erreurs.Add($"{Classe}.ExtraireRig : l'avis {id} du greffe {greffe} n'a pas pu passer « envoyé » : {e.Message}");
        }
    }

    /// <summary>
    /// ConstruireFichier() de la V2 (:157-245) : les flux extraits de tous les greffes actifs reunis en UN fichier, inscrit dans la
    /// base commune, depose dans <paramref name="dossierSortie"/> (rien n'est envoye), puis chaque avis recoit le numero et la date
    /// du fichier dans la base de son greffe. Rien a reunir : aucun fichier (null). <paramref name="ouvrirBaseGreffe"/> ouvre la
    /// base V3 d'un greffe (CatalogueGreffes.OuvrirBaseV3Async).
    /// </summary>
    public static async Task<FichierConstruit?> ConstruireAsync(SqlConnection commune, IReadOnlyCollection<string> greffesActifs,
                                                                Func<string, CancellationToken, Task<SqlConnection>> ouvrirBaseGreffe,
                                                                string? dossierSortie, string idfCft, Func<DateTime> maintenant,
                                                                CancellationToken ct)
    {
        var erreurs = new List<string>();
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        // Deux serveurs ou deux passages ne construisent pas le meme fichier : le second attend, puis ne trouve plus rien.
        await using (var verrou = new SqlCommand("EXEC sp_getapplock @Resource = N'edi-construire-BDF_RCS', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = -1;", commune, tx))
            await verrou.ExecuteNonQueryAsync(ct);
        var flux = await FluxSortants.AReunirAsync(commune, tx, CodeEdi, greffesActifs, ct);
        if (flux.Count == 0) return null;

        var genereLe = maintenant();
        var id = await FluxSortants.InscrireFichierAsync(commune, tx, CodeEdi, "TXT", idfCft, maintenant(), ct);
        var chrono = FluxSortants.Numerique(id.ToString(CultureInfo.InvariantCulture), 10) + "1";
        var nom = "BDF_RCS_" + chrono + ".txt";

        // Le fichier, ligne a ligne comme la V2 (WriteLine : CRLF) ; les lignes d'entete sur 350 caracteres.
        var texte = new StringBuilder();
        void Ligne(string ligne) => texte.Append(ligne).Append("\r\n");
        Ligne(FluxSortants.Alphanumerique("01" + maintenant().ToString("yyyyMMdd", CultureInfo.InvariantCulture) + chrono, Largeur));
        string? greffeEnCours = null;
        int fluxDuGreffe = 0, greffes = 0;
        var integres = new List<FluxAReunir>();
        foreach (var f in flux)
        {
            if (greffeEnCours != f.CodeGreffe)
            {
                greffes++;
                if (greffeEnCours is not null) Ligne(FluxSortants.Alphanumerique("95" + fluxDuGreffe.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0'), Largeur));
                fluxDuGreffe = 0;
                greffeEnCours = f.CodeGreffe;
                // FLUSOR_CODE_GREFFE est un char(4) dans la V2 : un code plus court y est complete par des blancs.
                Ligne(FluxSortants.Alphanumerique("05" + greffeEnCours.PadRight(4) + "04", Largeur));
            }
            Ligne(FluxSortants.Ansi.GetString(f.Flux));
            fluxDuGreffe++;
            integres.Add(f);
        }
        Ligne(FluxSortants.Alphanumerique("95" + fluxDuGreffe.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0'), Largeur));
        Ligne(FluxSortants.Alphanumerique("99" + greffes.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0')
                                               + flux.Count.ToString(CultureInfo.InvariantCulture).PadLeft(4, '0'), Largeur));
        var contenu = FluxSortants.Ansi.GetBytes(texte.ToString());

        // Le fichier est d'abord ecrit sous un nom provisoire, renomme une fois la base a jour : un fichier du dossier de sortie
        // est toujours un fichier inscrit, et un fichier inscrit est dans le dossier.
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
            await FluxSortants.FinirFichierAsync(commune, tx, id, nom, contenu, chemin, [.. integres.Select(f => f.Id)], genereLe, ct);
            await tx.CommitAsync(ct);
        }
        catch when (provisoire is not null)
        {
            File.Delete(provisoire);
            throw;
        }
        if (provisoire is not null) File.Move(provisoire, chemin!, overwrite: false);

        // Chaque avis recoit le numero et la date du fichier, dans la base de son greffe (:225-230), hors transaction comme la V2.
        foreach (var parGreffe in integres.Where(f => f.RigId is not null).GroupBy(f => f.CodeGreffe))
        {
            try
            {
                await using var baseGreffe = await ouvrirBaseGreffe(parGreffe.Key, ct);
                await using var maj = new SqlCommand("""
                    UPDATE v2.EDI_BDF_RCS SET DBDRC_ID_TRANSMISSION = @fichier, DBDRC_DATE_ENVOI = @le
                    WHERE DBDRC_ID_DBDRC IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ','));
                    """, baseGreffe);
                maj.Parameters.Add(new SqlParameter("@fichier", SqlDbType.Int) { Value = id });
                maj.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = genereLe });
                maj.Parameters.Add(new SqlParameter("@ids", SqlDbType.VarChar, -1) { Value = string.Join(',', parGreffe.Select(f => f.RigId)) });
                await maj.ExecuteNonQueryAsync(ct);
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException or BaseGreffeInjoignable or GreffeInconnu)
            {
                erreurs.Add($"{Classe}.ConstruireFichier : le fichier {nom} est construit, mais les avis du greffe {parGreffe.Key} n'ont pas reçu son numéro : {e.Message}");
            }
        }
        return new FichierConstruit(id, nom, contenu, integres.Count, chemin, erreurs);
    }
}
