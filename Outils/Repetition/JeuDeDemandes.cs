using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Outils.Copie;
using RigV3.Serveur.Import;

namespace RigV3.Repetition;

/// <summary>
/// UN JEU DE DEV A SOI, AVEC DE VRAIES DEMANDES DU REGISTRE ENTIERES (lot 1 du plan-30d57fd7, 23/12/2026) : ce que « rejouer-formalite » exige. Le jeu
/// partage est une copie reduite : les demandes qu'on veut rejouer n'y sont pas, ou sans leur facture, leurs editions ni leur annonce, et la comparaison les
/// disait « non comparees ». Ici : les trois bases du jeu partage dupliquees (<see cref="RestaurerAsync"/>), puis chaque demande nommee avec son dossier
/// entier, sa facture, ses editions, son depot, son annonce et ses arrivees, lus dans la base V2 (SELECT seul, CompleterCopie.cs), et le registre
/// reimporte de la copie completee. Rejoue avec d'autres demandes, il les ajoute au meme jeu. Le jeu partage n'est que lu.
/// </summary>
public static partial class JeuDeCopie
{
    public static Task<DonneesDev> DemandesAsync(DonneesDev partage, IReadOnlyCollection<int> demandes, string source, string? accord, string fichier, string dossierMigrations, TextWriter sortie, CancellationToken ct, bool affaires = false, IReadOnlyCollection<int>? editions = null, bool judiciaires = false) =>
        CasAsync(partage,
        [
            .. demandes.Count > 0 && !judiciaires ? PreparationDonneesDev.DemandesEntieres(demandes) : [], .. affaires && demandes.Count > 0 ? PreparationDonneesDev.AffairesEntieres(demandes) : [],
            .. demandes.Count > 0 && !judiciaires ? RejouerFormalite.InscriptionsEntieres(demandes) : [],
            .. judiciaires && demandes.Count > 0 ? PreparationDonneesDev.DemandesJudiciaires(demandes) : [],
            // Des courriers judiciaires tires au sort, avec leur affaire (lot 13 du plan-9ec7f16d) : ce que « EditionsCheck --donnees » exige.
            .. (editions ?? []).Chunk(150).SelectMany(lot => PreparationDonneesDev.AffairesDesEditions($"editions tirees au sort {lot[0]}", string.Join(", ", lot), 4)),
        ], source, accord, fichier, dossierMigrations, sortie, ct, judiciaires || editions is { Count: > 0 });

    /// <summary>Les demandes du registre que des editions tirees au sort exigent entieres (--registre) : la leur quand elle n'est pas judiciaire, celle qu'une attestation provisoire
    /// nomme par sa reference, et une demande par inscription du debiteur d'un etat d'endettement commande (l'inscription entiere suit la demande).</summary>
    internal static async Task<int[]> DemandesDuRegistreAsync(string source, IReadOnlyCollection<int> editions, CancellationToken ct)
    {
        await using var cn = new SqlConnection(source);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT CONVERT(int, value) AS Id INTO #e FROM STRING_SPLIT(@editions, ',');
            SELECT d.DMND_ID_DMND FROM dbo.DEMANDE_EDITION AS e JOIN #e ON #e.Id = e.DMNED_ID_DMNED JOIN dbo.DEMANDE AS d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
            WHERE (d.DMND_ID_ACTRC IS NOT NULL OR d.DMND_ID_DSRCS IS NOT NULL OR d.DMND_ID_INSCR IS NOT NULL)
              AND NOT EXISTS (SELECT 1 FROM dbo.DOSSIER_DEMANDE AS s WHERE s.DSSDM_ID_DMND = d.DMND_ID_DMND AND s.DSSDM_CODE_SEQUENCEUR IN ('2J', '2P', '2V', '2W', '2R'))
            UNION
            SELECT d.DMND_ID_DMND FROM dbo.DEMANDE_EDITION AS e JOIN #e ON #e.Id = e.DMNED_ID_DMNED JOIN dbo.DEMANDE AS d ON d.DMND_NUM_DEMANDE = e.DMNED_REFERENCE_DESTINATAIRE
            WHERE e.DMNED_CODE_MAQUETTE = 'LOT2_ATTES_PROV'
            UNION
            SELECT MIN(d.DMND_ID_DMND) FROM dbo.DEMANDE_EDITION AS e JOIN #e ON #e.Id = e.DMNED_ID_DMNED JOIN dbo.COMMANDE_ETAT_ENDETTEMENT AS c ON c.CMDEND_ID_DMND = e.DMNED_ID_DMND
            JOIN dbo.DEBITEUR_END AS b ON b.DBEND_ID_RPRTR = c.CMDEND_ID_ENTRP JOIN dbo.DEMANDE AS d ON d.DMND_ID_INSCR = b.DBEND_ID_INSCR GROUP BY b.DBEND_ID_INSCR
            """, cn) { CommandTimeout = 1800 };
        cmd.Parameters.Add("@editions", System.Data.SqlDbType.VarChar, -1).Value = string.Join(',', editions);
        List<int> ids = [];
        await using var lecteur = await cmd.ExecuteReaderAsync(ct);
        while (await lecteur.ReadAsync(ct)) ids.Add(Convert.ToInt32(lecteur.GetValue(0), System.Globalization.CultureInfo.InvariantCulture));
        return [.. ids];
    }

    /// <summary>Le meme jeu, complete de <paramref name="cas"/> (les lots recus d'INS_M : RejouerInscriptionsMasse.cs) ; <paramref name="audiences"/> : les audiences se reimportent aussi.</summary>
    internal static async Task<DonneesDev> CasAsync(DonneesDev partage, CasCopie[] cas, string source, string? accord, string fichier, string dossierMigrations, TextWriter sortie, CancellationToken ct, bool audiences = false)
    {
        void Noter(string ligne) => sortie.WriteLine($"{DateTime.Now:HH:mm:ss} {ligne}");
        var jeu = PreparationDonneesDev.Lire(fichier) ?? await RestaurerAsync(partage, "Jeu a part pour rejouer des demandes", fichier, Noter, ct);
        // Le jeu nomme son serveur, l'outil ecrit sur celui de RIGV3_SQL. Mesure le 23/12/2026 : sans RIGV3_SQL, un jeu restaure sur un autre port, sous les memes noms de bases, a fait migrer et reimporter le jeu PARTAGE.
        if (new SqlConnectionStringBuilder(Chaine("master")).DataSource is var vise && !string.Equals(vise.Replace(" ", ""), jeu.Serveur.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"le jeu de {fichier} est sur {jeu.Serveur}, RIGV3_SQL vise {vise} : rien n'est ecrit.");
        // Les migrations de CE depot : sans elles, l'import du registre etait refuse dans une copie de travail en avance sur le jeu partage (23/12/2026, « table absente de la base V3 »).
        await PreparationDonneesDev.MettreAJourAsync(Chaine(jeu.Copie), Chaine(jeu.BaseV3), Chaine(jeu.Commune), dossierMigrations, Noter, ct);
        // A partir d'ici, la copie peut porter des lignes que le registre n'a pas : la marque reste tant qu'un import n'a pas fini, et l'appel suivant le reprend.
        // fix-ok: cause mesuree le 24/12/2026 (chef, conv-3115) -- coupe pendant l'import, l'outil repondait ensuite « ces demandes y sont deja » : les lignes etaient bien dans la copie, et un import FINI d'avant suffisait a DejaImporteAsync.
        var marque = MarqueImport(fichier);
        var aReprendre = File.Exists(marque) || await ImportCoupeAsync(jeu, ct);
        await File.WriteAllTextAsync(marque, "import du registre a finir : relancer la meme commande", ct);
        var elargissement = PreparationDonneesDev.Elargissement with { ReferencesEntieres = false, Cas = cas, Grappes = [] };
        var bilan = await CompleterCopie.CompleterAsync(new OptionsCompleter
        {
            Source = source, Accord = accord, Copie = Chaine(jeu.Copie), BaseV3 = Chaine(jeu.BaseV3), Elargir = elargissement, Sortie = sortie,
        }, ct);
        Noter(bilan is null ? "ces demandes y sont deja" : $"{bilan.Copie} lignes ajoutees a la copie, {bilan.V3} a la base V3, {bilan.Refusees} rejetees");
        foreach (var n in bilan?.Notes ?? []) Noter("  note : " + n);
        // Rien de neuf au registre (des tarifs seuls) : rien a reimporter. Un jeu ou l'on a deja rejoue porte des lignes de la V3 : de nouvelles demandes se prennent dans un jeu neuf.
        if (!aReprendre && bilan?.Tables.Any(t => t.Copie > 0 && (Registre.Tables.Any(r => r.V2 == t.Table) || t.Table is "DILIGENCE_RCS" or "RELANCE_RCS")) != true && !audiences && await DejaImporteAsync(jeu, ct)) { File.Delete(marque); return jeu; }
        if (aReprendre) Noter("l'import du registre avait ete coupe : il est repris");
        // Les tables du modele neuf (rcs.*) ne se completent pas ligne a ligne : leur domaine se reimporte de la copie.
        // Les pieces (doc) avec lui : doc.Piece vise rcs.Divergence, et --refaire rcs seul est refuse (mesure le 24/12/2026, lot 33 du plan-9ec7f16d).
        // Et les domaines que le jeu partage a importes depuis et qui visent le registre : les procedures collectives (pcol), sans quoi « --refaire rcs » est refuse (mesure le 30/12/2026).
        var refaits = await MoteurImport.DomainesARefaireAsync(Chaine(jeu.BaseV3), audiences ? [Registre.Schema, Audiences.Schema, "doc"] : [Registre.Schema, "doc"], ct: ct);
        async Task ImporterAsync(OptionsImport options, string quoi)
        {
            var import = await MoteurImport.ImporterAsync(options with { Suivre = m => Noter("  import : " + m) }, ct);
            foreach (var e in import.Ecarts.Take(20)) Noter("  ecart : " + e.Texte);
            if (import.Etat != "Fini") throw new InvalidOperationException($"{quoi} ({import.Etat}) : {import.Motif}");
        }
        // Les migrations jouees plus haut apportent des listes que le registre vise (ref.Motif, lot 29) et que le jeu partage n'avait pas encore importees.
        if (await MoteurImport.DomainesACompleterAsync(Chaine(jeu.BaseV3), refaits, ct: ct) is { Count: > 0 } vises)
            await ImporterAsync(new OptionsImport(Chaine(jeu.Copie), Chaine(jeu.BaseV3)) { SeulementNouveaux = true, Domaines = vises }, $"tables nouvelles de {string.Join(", ", vises)} non importees");
        await ImporterAsync(new OptionsImport(Chaine(jeu.Copie), Chaine(jeu.BaseV3)) { Refaire = true, Domaines = refaits }, "registre non reimporte");
        File.Delete(marque);
        return jeu;
    }

    /// <summary>A cote du fichier du jeu : un import commence et pas fini.</summary>
    private static string MarqueImport(string fichier) => fichier + ".import-a-finir";

    /// <summary>Le dernier import de ce jeu n'est pas alle au bout (processus arrete, delai depasse) : un jeu coupe avant que la marque existe se reconnait aussi.</summary>
    private static async Task<bool> ImportCoupeAsync(DonneesDev jeu, CancellationToken ct)
    {
        await using var cn = new SqlConnection(Chaine(jeu.BaseV3));
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("SELECT TOP (1) Etat FROM imp.Import WHERE Mode = N'Import' AND BaseV2 = @b ORDER BY Id DESC", cn);
        cmd.Parameters.AddWithValue("@b", jeu.Copie);
        return await cmd.ExecuteScalarAsync(ct) is string etat and not "Fini";
    }

    /// <summary>Le registre de ce jeu a ete reimporte depuis sa copie : un import termine lance par cet outil.</summary>
    private static async Task<bool> DejaImporteAsync(DonneesDev jeu, CancellationToken ct)
    {
        await using var cn = new SqlConnection(Chaine(jeu.BaseV3));
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM imp.Import WHERE EstRefait = 1 AND Etat = N'Fini' AND BaseV2 = @b", cn);
        cmd.Parameters.AddWithValue("@b", jeu.Copie);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }
}
