using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Series;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Passage;

/// <summary>
/// CE QUE FAIT CHAQUE ETAPE DU PASSAGE (<see cref="MoteurPassage"/> les enchaine). Chacune se juge sur les bases, jamais sur la memoire du processus : relancee apres une
/// coupure, elle reconnait ce qui est fait. Une etape rend ce qu'elle a constate, ou leve <see cref="EchecEtape"/>.
/// </summary>
internal sealed class Etapes(OptionsPassage o, RapportPassage r) : IAsyncDisposable
{
    private readonly CatalogueGreffes catalogue = o.Catalogue();
    private FicheGreffe? fiche;
    private DateTime passage;
    private SqlConnection? verrou;
    private bool rigV2Fermee;

    private FicheGreffe Fiche => fiche ?? throw new EchecEtape("le greffe n'est pas controle");

    // Sans pool : la mise en lecture seule ferme toutes les sessions de la base, une connexion gardee au pool en sortirait morte.
    private string ConnexionV2 => SansPool(catalogue.ConnexionBase(Fiche.Serveur, Fiche.BaseV2));
    private string ConnexionV3 => SansPool(catalogue.ConnexionBase(Fiche.Serveur, Fiche.BaseV3));
    private static string SansPool(string c) => new SqlConnectionStringBuilder(c) { Pooling = false }.ConnectionString;

    private static async Task<SqlConnection> OuvrirAsync(string chaine, CancellationToken ct)
    {
        var cn = new SqlConnection(chaine);
        try { await cn.OpenAsync(ct); return cn; }
        catch { await cn.DisposeAsync(); throw; }
    }

    // =================================================================================================================================== avant

    /// <summary>Ce que demande la copie des pieces d'avance (<see cref="MoteurPassage.CopierPiecesAsync"/>) : le reste du feu peut encore etre rouge.</summary>
    private static readonly string[] PourLesPieces = ["catalogue", "fuseau", "base V3", "base V3 a jour", "base V3 du greffe", "base RIG v2", "base commune de RIG v2", "pieces numerisees"];

    public async Task<string> ControlerAvantAsync(CancellationToken ct, bool piecesSeules = false)
    {
        var verdict = await Feu.JugerAsync(o, ct);
        if (piecesSeules) verdict = verdict with { Constats = [.. verdict.Constats.Where(c => PourLesPieces.Contains(c.Critere))], Reserves = [] };
        fiche = verdict.Fiche;
        if (fiche is not null)
        {
            r.Nom = fiche.Nom; r.EstOutreMer = fiche.EstOutreMer; r.Fuseau = fiche.Fuseau; r.Serveur = fiche.Serveur; r.BaseV2 = fiche.BaseV2; r.BaseV3 = fiche.BaseV3;
        }
        r.Reserves.AddRange(verdict.Reserves);
        // Un passage coupe net a laisse RIG v2 en lecture seule : tout echec, celui-ci compris, la rouvre.
        if (verdict.Constats.Any(c => c.Ok && c.Critere == "catalogue") && fiche is { ArchiveLe: null }) rigV2Fermee = await FermeeParUnPassageAsync(ct);
        if (!verdict.Vert) throw new EchecEtape(verdict.Manques);

        var maintenant = Fuseaux.MaintenantLocal(Fiche.Fuseau!);
        var voulue = Fiche.PassageLocal ?? o.PassageLocal ?? maintenant;
        passage = new DateTime(voulue.Year, voulue.Month, voulue.Day, voulue.Hour, voulue.Minute, 0);
        r.PassageLocal = passage;
        r.PassageUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(passage, DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById(Fiche.Fuseau!));

        // Un seul passage du greffe a la fois : un verrou de session, qu'un processus mort rend.
        verrou = await OuvrirAsync(ConnexionV3, ct);
        await using var cmd = new SqlCommand("sp_getapplock", verrou) { CommandType = CommandType.StoredProcedure };
        cmd.Parameters.AddRange([new("@Resource", "rigv3-passage"), new("@LockMode", "Exclusive"), new("@LockOwner", "Session"), new("@LockTimeout", SqlDbType.Int) { Value = 0 }]);
        var retour = cmd.Parameters.Add("@r", SqlDbType.Int);
        retour.Direction = ParameterDirection.ReturnValue;
        await cmd.ExecuteNonQueryAsync(ct);
        if ((int)retour.Value < 0) throw new EchecEtape($"un passage du greffe {Fiche.Code} tourne deja : attendre sa fin");

        return $"feu vert ; passage a {passage:yyyy-MM-dd HH:mm} heure locale ({r.PassageUtc:yyyy-MM-dd HH:mm} UTC)" + (rigV2Fermee ? " ; un passage coupe a laisse RIG v2 en lecture seule, il reprend" : "");
    }

    public async Task PreparerReouvertureAsync(CancellationToken ct)
    {
        fiche = await catalogue.LireAsync(o.CodeGreffe, ct) ?? throw new EchecEtape($"le greffe « {o.CodeGreffe} » n'est pas au catalogue commun");
        if (!o.Exploitation && !RigV3.Base.BaseJetable.EstServeurLocal($"Server={fiche.Serveur}")) throw new EchecEtape($"l'instance du greffe ({fiche.Serveur}) n'est pas sur ce poste : --exploitation chez Amitel");
        if (fiche.ArchiveLe is { } le) throw new EchecEtape($"le greffe {fiche.Code} est passe le {le:yyyy-MM-dd HH:mm} : son archive ne se rouvre pas");
        if (!await FermeeParUnPassageAsync(ct)) throw new EchecEtape($"aucun passage coupe n'a laisse {fiche.BaseV2} en lecture seule : rien a rouvrir");
        rigV2Fermee = true;
    }

    /// <summary>RIG v2 est en lecture seule ET un passage avait commence sa mise en archive : c'est lui qui l'a fermee.</summary>
    private async Task<bool> FermeeParUnPassageAsync(CancellationToken ct)
    {
        try
        {
            await using var v3 = await OuvrirAsync(ConnexionV3, ct);
            return await ValeurAsync<int>(v3, "SELECT CASE WHEN OBJECT_ID(N'soc.PassageEtape') IS NOT NULL AND DATABASEPROPERTYEX(@b, 'Updateability') = N'READ_ONLY' THEN 1 ELSE 0 END;", ct, ("@b", Fiche.BaseV2)) == 1
                   && await ValeurAsync<int>(v3, "SELECT COUNT(*) FROM soc.PassageEtape WHERE Etape = @e;", ct, ("@e", EtapesPassage.Archive)) > 0;
        }
        catch (SqlException) { return false; }   // la base V3 ne s'ouvre pas : le feu l'a dit
    }

    // =================================================================================================================================== reprises

    public async Task<string> OuvrirChainesAsync(CancellationToken ct)
    {
        await using var v3 = await OuvrirAsync(ConnexionV3, ct);
        if (await ValeurAsync<int>(v3, "SELECT COUNT(*) FROM soc.Certification;", ct) > 0) return "deja ouvertes par le passage precedent";
        var ouverture = await new ServiceChaines(o.Coffre).OuvrirAsync(v3, Fiche.Code, Fiche.Fuseau!, o.Auteur, null, ct);
        return $"7 chaines ouvertes le {ouverture.OuverteLe:yyyy-MM-dd HH:mm:ss}, evenement 260 en premier maillon, cle {ouverture.EmpreinteCle}";
    }

    public async Task<string> ReprendreComptesAsync(CancellationToken ct)
    {
        await using var v2 = await OuvrirAsync(ConnexionV2, ct);
        await using var v3 = await OuvrirAsync(ConnexionV3, ct);
        var reglages = await RepriseReglages.ReprendreAsync(v2, v3, ct);
        var debut = $"{reglages.Reglages} reglages, {reglages.Parametres} parametres du greffe, {reglages.Modeles} modeles de courriel";
        var empreinte = await EmpreinteAsync(v2, TablesDesComptes, ct);
        if (await ValeurAsync<int>(v3, "SELECT COUNT(*) FROM soc.Compte;", ct) > 0)
        {
            // Les comptes se reprennent une fois, dans une base V3 sans compte : des tables importees les visent deja.
            if (await EmpreinteGardeeAsync(v3, EtapesPassage.Comptes, ct) != empreinte)
                throw new EchecEtape($"les comptes ou les droits ont change dans {Fiche.BaseV2} depuis leur reprise : recreer {Fiche.BaseV3} (RigV3.Migrations --creer) puis relancer");
            return $"{debut} ; comptes et droits deja repris, inchanges dans RIG v2";
        }
        await NoterAsync(v3, EtapesPassage.Comptes, empreinte, null, ct);
        var b = await RepriseDroits.ReprendreAsync(ConnexionV2, ConnexionV3, ct);
        var detail = $"{debut} ; {b.Comptes} comptes, {b.Services} services, {b.Roles} roles, {b.Droits} droits";
        await NoterAsync(v3, EtapesPassage.Comptes, empreinte, detail, ct);
        return detail;
    }

    public async Task<string> ImporterAsync(CancellationToken ct)
    {
        await using var v3 = await OuvrirAsync(ConnexionV3, ct);
        var dejaCommence = await ValeurAsync<int>(v3, "SELECT COUNT(*) FROM imp.ImportDomaine d JOIN imp.Import i ON i.Id = d.IdImport WHERE i.Mode = N'Import' AND d.Etat = N'Fini';", ct) > 0;
        // Les domaines deja importes par un passage coupe restent ; seuls les manquants s'ajoutent.
        var import = await ImporterAsync(new OptionsImport(ConnexionV2, ConnexionV3) { SeulementNouveaux = true, TailleLot = o.TailleLot, Suivre = Suivre }, ct);
        var suite = "";
        if (dejaCommence)
        {
            // Un agent a pu travailler dans RIG v2 entre les deux passages : une ligne corrigee la-bas ne se voit qu'en comparant tout.
            var controle = await MoteurImport.ImporterAsync(new OptionsImport(ConnexionV2, ConnexionV3) { ControleSeul = true, Suivre = Suivre }, ct);
            if (controle.Etat == "Ecart")
            {
                import = await ImporterAsync(new OptionsImport(ConnexionV2, ConnexionV3) { Refaire = true, TailleLot = o.TailleLot, Suivre = Suivre }, ct);
                suite = $" ; RIG v2 avait change depuis le passage precedent ({controle.Ecarts.Count} ecart(s)) : import refait";
            }
            else if (controle.CodeSortie != 0) throw new EchecEtape($"controle de l'import precedent {controle.Etat} : {controle.Motif}");
            else suite = " ; le passage precedent avait deja importe le reste, sans ecart";
        }
        r.IdImport = import.IdImport;
        r.LignesImportees = import.Tables.Sum(t => t.Ecrites);
        return $"{import.Tables.Count} table(s) importee(s), {r.LignesImportees} lignes, {import.Domaines.Sum(d => d.Controles)} controles sans ecart" +
               (import.InstantaneLe is { } le ? $", RIG v2 fige au {le:yyyy-MM-dd HH:mm:ss}" : "") + suite;
    }

    private async Task<RapportImport> ImporterAsync(OptionsImport options, CancellationToken ct)
    {
        var import = await MoteurImport.ImporterAsync(options, ct);
        if (import.CodeSortie == 0) return import;
        r.Ecarts.AddRange(import.Ecarts.Take(20).Select(x => new EcartPassage("donnees", x.Texte)));
        throw new EchecEtape($"import {import.Etat} : {import.Motif}");
    }

    private void Suivre(string m) => o.Suivre?.Invoke("           " + m);

    public async Task<string> ReprendreCompteursAsync(CancellationToken ct)
    {
        await using var v2 = await OuvrirAsync(ConnexionV2, ct);
        await using var v3 = await OuvrirAsync(ConnexionV3, ct);
        // Avant la reprise : un numero donne entre les deux rendrait l'empreinte differente, donc une reprise refaite, jamais un compteur perime.
        var empreinte = await EmpreinteAsync(v2, TablesDesCompteurs, ct);
        var refaite = false;
        if (await ValeurAsync<int>(v3, "SELECT COUNT(*) FROM num.Compteur;", ct) > 0)
        {
            if (await EmpreinteGardeeAsync(v3, EtapesPassage.Compteurs, ct) == empreinte) return "deja repris, RIG v2 n'a donne aucun numero depuis";
            await EffacerCompteursAsync(v3, ct);
            refaite = true;
        }
        await NoterAsync(v3, EtapesPassage.Compteurs, empreinte, null, ct);
        var b = await RepriseNumerotation.ReprendreAsync(v3, null, Fiche.BaseV2, ct: ct);
        if (b.Code != 0)
        {
            r.Ecarts.AddRange(b.Ecarts.Take(20).Select(x => new EcartPassage("numeros", $"{x.Type} {x.Annee} jour {x.Jour} {x.Quoi} : RIG v2 {x.V2}, V3 {x.V3}")));
            throw new EchecEtape($"num.Reprendre code {b.Code} : {b.Message}");
        }
        var signales = await RepriseNumerotation.ReleverHeritageAsync(v3, null, Fiche.BaseV2, b.IdReprise, ct);
        var detail = $"{b.LignesV2} lignes de NUMERO_METIER, {b.Compteurs} compteurs a leur derniere valeur, {signales} valeur(s) a signaler au referent (num.Signalement)" +
                     (refaite ? " ; RIG v2 avait numerote depuis le passage precedent : repris de nouveau" : "");
        await NoterAsync(v3, EtapesPassage.Compteurs, empreinte, detail, ct);
        return detail;
    }

    /// <summary>num.Reprendre ne prend qu'une base V3 sans compteur : ceux du passage manque s'effacent. Jamais si la V3 a donne un numero
    /// (la reprise, elle, n'ecrit a num.Journal ni attribution ni reattribution).</summary>
    private async Task EffacerCompteursAsync(SqlConnection v3, CancellationToken ct)
    {
        if (await ValeurAsync<int>(v3, "SELECT COUNT(*) FROM num.Journal WHERE Evenement IN (N'attribution', N'reattribution');", ct) > 0)
            throw new EchecEtape($"{Fiche.BaseV3} a deja donne des numeros : ses compteurs ne se refont pas ; recreer la base (RigV3.Migrations --creer)");
        await using var tx = (SqlTransaction)await v3.BeginTransactionAsync(ct);
        foreach (var t in new[] { "num.NumeroRendu", "num.Signalement", "num.ValeurHeritee", "num.CodeLiaison", "num.OrdreFiche", "num.Compteur" })
            await ExecuterAsync(v3, $"DELETE FROM {t};", ct, tx);
        await tx.CommitAsync(ct);
    }

    public async Task<string> ReprendreEchangesAsync(CancellationToken ct)
    {
        await using var v3 = await OuvrirAsync(ConnexionV3, ct);
        var bilan = await RepriseCommune.ReprendreAsync(o.Sources, v3, Fiche.Code, o.Auteur, ct);
        var rates = bilan.Tables.Where(t => t.Issue == RepriseCommune.Ecart || t.Issue != RepriseCommune.Reprise && RepriseCommune.Indispensables.Contains(t.Table)).ToList();
        if (rates.Count > 0) throw new EchecEtape(string.Join(" ; ", rates.Select(t => $"{t.Table} {t.Issue} : {t.Detail}")));
        var parametres = await LectureCommune.ParametresEchangesAsync(v3, Fiche.Code, ct);   // leve si un parametre obligatoire du greffe manque
        var laissees = bilan.Tables.Where(t => t.Issue != RepriseCommune.Reprise).Select(t => t.Table).ToList();
        if (laissees.Count > 0) r.Reserves.Add($"tables communes laissees vides, absentes de la source reglee : {string.Join(", ", laissees)}");
        return $"{parametres.Rows.Count} parametres d'echange du greffe, {bilan.Tables.Count - laissees.Count} tables communes ({bilan.Tables.Sum(t => t.Ecrites)} lignes) copiees et comparees";
    }

    public async Task<string> ReprendreGabaritsAsync(CancellationToken ct)
    {
        await using var v3 = await OuvrirAsync(ConnexionV3, ct);
        var reda = await GabaritsReda.ReprendreAsync(v3, o.GabaritsReda ?? GabaritsReda.DossierParDefaut(Fiche.Code), ct);
        if (reda.Lus == 0) throw new EchecEtape($"gabarits REDA : {reda.Motif ?? "aucun gabarit connu dans le dossier"}");
        var lots = await ModelesLotUn.ReprendreAsync(v3, o.ModelesLotUn ?? ModelesLotUn.DossierParDefaut(Fiche.Code), o.ModelesCommuns ?? ModelesLotUn.DossierParDefaut("Commun"), ct);
        if (lots.Lus == 0) throw new EchecEtape("modeles d'edition en lot : aucun modele connu dans le dossier du greffe ni dans le dossier commun");
        if (lots.Absents.Count > 0) r.Reserves.Add($"modeles d'edition en lot que ni le greffe ni le dossier commun n'ont : {string.Join(", ", lots.Absents)}");
        return $"{reda.Lus} gabarits REDA ({reda.Ajoutes} ajoutes), {lots.Lus} modeles d'edition en lot ({lots.Ajoutes} ajoutes)";
    }

    public async Task<string> ReprendrePiecesAsync(CancellationToken ct)
    {
        await using var v2 = await OuvrirAsync(ConnexionV2, ct);
        await using var v3 = await OuvrirAsync(ConnexionV3, ct);
        await using var commun = await OuvrirAsync(o.Sources.Commun ?? throw new EchecEtape($"aucune base commune de RIG v2 reglee ({SourcesCommunes.ReglageCommun})"), ct);
        var b = await ImportPiecesNumerisees.ReprendreAsync(v3, commun, Fiche.Code, ct, v2, o.Supports);
        if (b.Refus.Count > 0)
        {
            r.Ecarts.AddRange(b.Refus.Take(20).Select(x => new EcartPassage("pieces", x)));
            throw new EchecEtape($"{b.Refus.Count} refus : {b.Refus[0]}");
        }
        if (b.Illisibles.Count > o.PiecesIllisibles)
            throw new EchecEtape($"{b.Illisibles.Count} piece(s) au fichier illisible, {o.PiecesIllisibles} acceptee(s) (--pieces-illisibles) : {string.Join(" ; ", b.Illisibles.Take(5))}");
        if (b.Illisibles.Count > 0) r.Reserves.Add($"{b.Illisibles.Count} piece(s) numerisee(s) au fichier illisible, acceptees : {string.Join(" ; ", b.Illisibles.Take(20))}");
        if (b.Absentes.Count > 0) r.Reserves.Add($"{b.Absentes.Count} piece(s) que VidiGED n'a plus, RIG v2 ne les ouvre pas non plus : {string.Join(" ; ", b.Absentes.Take(20))}");
        await NoterAsync(v3, EtapesPassage.Pieces, (b.Illisibles.Count + b.Absentes.Count).ToString(CultureInfo.InvariantCulture), $"{b.Ajoutees} copiees", ct);
        return $"{b.Ajoutees} piece(s) copiee(s) et relue(s) a l'octet, {b.DejaPresentes} deja la, {b.Absentes.Count} absente(s) de VidiGED, {b.Illisibles.Count} illisible(s)";
    }

    // =================================================================================================================================== controle

    public async Task<string> ControlerEcartsAsync(CancellationToken ct)
    {
        await using var v2 = await OuvrirAsync(ConnexionV2, ct);
        await using var v3 = await OuvrirAsync(ConnexionV3, ct);
        var ecarts = new List<EcartPassage>();

        var controle = await MoteurImport.ImporterAsync(new OptionsImport(ConnexionV2, ConnexionV3) { ControleSeul = true, Suivre = Suivre }, ct);
        if (controle.Etat == "Ecart") ecarts.AddRange(controle.Ecarts.Select(x => new EcartPassage("donnees", x.Texte)));
        else if (controle.CodeSortie != 0) throw new EchecEtape($"controle de l'import {controle.Etat} : {controle.Motif}");
        var jamais = await MoteurImport.JamaisImporteesAsync(ConnexionV3, ct);
        if (jamais.Count > 0) ecarts.Add(new("donnees", $"table(s) jamais importee(s) : {string.Join(", ", jamais)}"));

        ecarts.AddRange((await RepriseReglages.ComparerAsync(v2, v3, ct)).Select(x => new EcartPassage("reglages", $"{x.Table} {x.Cle} {x.Colonne}")));
        if (await EmpreinteGardeeAsync(v3, EtapesPassage.Comptes, ct) != await EmpreinteAsync(v2, TablesDesComptes, ct))
            ecarts.Add(new("comptes", $"comptes ou droits changes dans {Fiche.BaseV2} depuis leur reprise"));
        if (await EmpreinteGardeeAsync(v3, EtapesPassage.Compteurs, ct) != await EmpreinteAsync(v2, TablesDesCompteurs, ct))
            ecarts.Add(new("numeros", $"{Fiche.BaseV2} a donne des numeros depuis la reprise des compteurs"));
        var manquantes = await ImportPiecesNumerisees.ManquantesAsync(v3, v2, ct);
        var connues = int.Parse(await EmpreinteGardeeAsync(v3, EtapesPassage.Pieces, ct) ?? "0", CultureInfo.InvariantCulture);
        if (manquantes != connues) ecarts.Add(new("pieces", $"{manquantes} piece(s) numerisee(s) absente(s) de la V3, {connues} connue(s) de l'etape « {EtapesPassage.Pieces} »"));
        if (await ValeurAsync<short>(v3, "SELECT TOP (1) Code FROM soc.EvenementTechnique WHERE Chaine = 'JNP' ORDER BY Seq;", ct) is var premier && premier != ServiceChaines.CodeInitialisation)
            ecarts.Add(new("chaines", $"le premier maillon du journal non purgeable est {premier}, pas l'evenement 260"));

        if (ecarts.Count > 0)
        {
            r.Ecarts.AddRange(ecarts.Take(50));
            throw new EchecEtape($"{ecarts.Count} ecart(s) entre RIG v2 et la V3 : {string.Join(" ; ", ecarts.Take(5).Select(x => $"{x.Comparateur} — {x.Detail}"))}");
        }
        return $"{controle.Domaines.Sum(d => d.Controles)} controles sur {controle.Tables.Count} table(s), reglages, comptes, compteurs, pieces et chaines : aucun ecart";
    }

    // =================================================================================================================================== bascule

    public async Task<string> ArchiverAsync(CancellationToken ct)
    {
        await using (var v3 = await OuvrirAsync(ConnexionV3, ct))
            await NoterAsync(v3, EtapesPassage.Archive, null, null, ct);   // avant le geste : un poste eteint juste apres doit pouvoir savoir qui a ferme RIG v2
        rigV2Fermee = true;
        await BasculerV2Async("READ_ONLY", ct);
        var controle = await ControlerEcartsAsync(ct);
        await using (var v3 = await OuvrirAsync(ConnexionV3, ct))
            await NoterAsync(v3, EtapesPassage.Archive, null, controle, ct);
        return $"{Fiche.BaseV2} en lecture seule ; rejoue sur elle : {controle}";
    }

    public async Task<string> OuvrirAuxAgentsAsync(CancellationToken ct)
    {
        var apres = await catalogue.OuvrirAuxAgentsAsync(Fiche.Code, passage, o.Auteur, ct);
        rigV2Fermee = false;                                               // passe : elle reste en archive
        var ancienne = RegleAiguillage.Aiguiller("affaire d'avant", apres.PassageLocal, passage.AddYears(-1), passage, null, apres.ArchiveLe);
        if (ancienne.Logiciel != Logiciels.V3) r.Reserves.Add($"aiguillage inattendu : {ancienne.Motif}");
        return $"greffe passe : {apres.PassageLocal:yyyy-MM-dd HH:mm} heure locale ({apres.Fuseau}), {apres.BaseV2} en archive depuis le {apres.ArchiveLe:yyyy-MM-dd HH:mm:ss}, toutes ses affaires se traitent dans la V3";
    }

    /// <summary>Apres un echec : la base RIG v2, si ce passage (ou un passage coupe) l'a fermee, rouverte en ecriture et relue. Vrai : les agents peuvent y travailler. Sans jeton
    /// d'annulation : un arret demande doit rouvrir quand meme.</summary>
    public async Task<bool> RouvrirAsync()
    {
        if (!rigV2Fermee) return true;
        var debut = DateTime.UtcNow;
        try
        {
            // Une coupure de reseau a pu cacher le succes de l'ouverture : le catalogue fait foi.
            if ((await catalogue.LireAsync(Fiche.Code))?.ArchiveLe is { } le)
                throw new EchecEtape($"le catalogue dit le greffe passe le {le:yyyy-MM-dd HH:mm} : {Fiche.BaseV2} reste en archive");
            await BasculerV2Async("READ_WRITE", CancellationToken.None);
            await using (var v3 = await OuvrirAsync(ConnexionV3, CancellationToken.None))
                await ExecuterAsync(v3, "DELETE FROM soc.PassageEtape WHERE Etape = N'archive';", CancellationToken.None);
            rigV2Fermee = false;
            r.Etapes.Add(new EtapeJouee(EtapesPassage.Reouverture, debut, (long)(DateTime.UtcNow - debut).TotalMilliseconds, EtatsEtape.Faite, $"{Fiche.BaseV2} rouverte en ecriture : le greffe travaille dans RIG v2"));
            return true;
        }
        catch (Exception x) when (x is SqlException or EchecEtape or InvalidOperationException)
        {
            r.Etapes.Add(new EtapeJouee(EtapesPassage.Reouverture, debut, (long)(DateTime.UtcNow - debut).TotalMilliseconds, EtatsEtape.Echec, x.Message));
            r.Erreurs.Add($"{Fiche.BaseV2} n'a pas pu etre rouverte : {x.Message}");
            return false;
        }
    }

    /// <summary>Le seul geste du passage sur la base RIG v2 : son mode, jamais son contenu. Les sessions encore ouvertes sont fermees.</summary>
    private async Task BasculerV2Async(string mode, CancellationToken ct)
    {
        await using var master = await OuvrirAsync(SansPool(catalogue.ConnexionBase(Fiche.Serveur, "master")), ct);
        await ExecuterAsync(master, $"ALTER DATABASE {Q(Fiche.BaseV2)} SET {mode} WITH ROLLBACK IMMEDIATE;", ct);
        if (await ValeurAsync<string>(master, "SELECT CAST(DATABASEPROPERTYEX(@b, 'Updateability') AS nvarchar(20));", ct, ("@b", Fiche.BaseV2)) != mode)
            throw new EchecEtape($"{Fiche.BaseV2} n'est pas passee en {mode}");
    }

    // =================================================================================================================================== empreintes

    // Ce qu'une simple connexion a RIG v2 ecrit (dernier serveur, disponibilite) ne compte pas comme un changement de compte.
    private static readonly (string Table, string[] Sauf)[] TablesDesComptes =
    [
        ("UTILISATEUR", ["UTLST_LAST_SERVER", "UTLST_LAST_SESSIONID", "UTLST_P100_DISPONIBILITE", "UTLST_TEXTE_DISPONIBILITE"]),
        ("SERVICE", []), ("HABILIT_ROLE_USER", []), ("PROCESSUS_ET_FONCTIONALITE", []), ("HABILIT_ROLE_USER_PROCESSUS", []), ("HABILIT_UTILISATEUR_ROLE_USER", []),
        ("UTILISATEUR_A_POUR_ROLE", []), ("COMPOSER_HABILITATION", []), ("EXPRESSO_MENU", []), ("EXPRESSO_DROITS", []), ("CATEGORIE", []),
    ];
    private static readonly (string Table, string[] Sauf)[] TablesDesCompteurs = [("NUMERO_METIER", []), ("NUMERO_CHRONO_MANQUANT", []), ("GREFFE_NUMERO_LIAISON", [])];

    /// <summary>L'etat de quelques petites tables de RIG v2 en un SHA-256 : toutes leurs lignes, toutes leurs colonnes sauf celles nommees. Une table absente compte comme vide.</summary>
    private static async Task<string> EmpreinteAsync(SqlConnection v2, (string Table, string[] Sauf)[] tables, CancellationToken ct)
    {
        using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach (var (table, sauf) in tables)
        {
            var colonnes = new List<string>();
            await using (var l = await LectureV2.LireAsync(v2, "SELECT c.name FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID(N'dbo.' + @t) " +
                                                               "AND t.name NOT IN (N'text', N'ntext', N'image', N'xml', N'timestamp') ORDER BY c.column_id", ct, new SqlParameter("@t", table)))
                while (await l.ReadAsync(ct)) colonnes.Add(l.GetString(0));
            var retenues = string.Join(", ", colonnes.Except(sauf, StringComparer.OrdinalIgnoreCase).Select(Q));
            sha.AppendData(System.Text.Encoding.UTF8.GetBytes($"{table}({retenues})"));
            if (colonnes.Count == 0) continue;
            await using var lignes = await LectureV2.LireAsync(v2, $"SELECT {retenues} FROM dbo.{Q(table)} ORDER BY {retenues}", ct);
            while (await lignes.ReadAsync(ct))
                for (var i = 0; i < lignes.FieldCount; i++)
                    sha.AppendData(System.Text.Encoding.UTF8.GetBytes(lignes.IsDBNull(i) ? "\u0001" : "\u0002" + (lignes.GetValue(i) is byte[] b ? Convert.ToHexString(b) : Convert.ToString(lignes.GetValue(i), CultureInfo.InvariantCulture))));
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }

    private static Task<string?> EmpreinteGardeeAsync(SqlConnection v3, string etape, CancellationToken ct)
        => ValeurAsync<string>(v3, "SELECT Empreinte FROM soc.PassageEtape WHERE Etape = @e;", ct, ("@e", etape));

    /// <summary>Note l'etape dans la base V3 : commencee (<paramref name="detail"/> null), ou finie.</summary>
    private static async Task NoterAsync(SqlConnection v3, string etape, string? empreinte, string? detail, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            IF @detail IS NULL
            BEGIN
                DELETE FROM soc.PassageEtape WHERE Etape = @etape;
                INSERT INTO soc.PassageEtape (Etape, Empreinte) VALUES (@etape, @empreinte);
            END
            ELSE
            BEGIN
                UPDATE soc.PassageEtape SET FiniLe = SYSDATETIME(), Empreinte = @empreinte, Detail = @detail WHERE Etape = @etape;
                IF @@ROWCOUNT = 0 INSERT INTO soc.PassageEtape (Etape, FiniLe, Empreinte, Detail) VALUES (@etape, SYSDATETIME(), @empreinte, @detail);
            END;
            """, v3);
        cmd.Parameters.Add(new SqlParameter("@etape", SqlDbType.NVarChar, 30) { Value = etape });
        cmd.Parameters.Add(new SqlParameter("@empreinte", SqlDbType.NVarChar, 64) { Value = (object?)empreinte ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@detail", SqlDbType.NVarChar, -1) { Value = (object?)detail ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string Q(string nom) => "[" + nom.Replace("]", "]]") + "]";

    private static async Task ExecuterAsync(SqlConnection cn, string sql, CancellationToken ct, SqlTransaction? tx = null)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 600 };
        await cmd.ExecuteNonQueryAsync(ct);
    }

    internal static async Task<T?> ValeurAsync<T>(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object Valeur)[] parametres)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
        foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur);
        var v = await cmd.ExecuteScalarAsync(ct);
        return v is null or DBNull ? default : (T)Convert.ChangeType(v, typeof(T), CultureInfo.InvariantCulture);
    }

    public async ValueTask DisposeAsync()
    {
        if (verrou is not null) await verrou.DisposeAsync();
    }
}
