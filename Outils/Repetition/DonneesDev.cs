using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Outils.Copie;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Courriels;

namespace RigV3.Repetition;

/// <summary>Ce que la preparation des donnees de developpement fait (commande « donnees-dev »).</summary>
public sealed record OptionsDonneesDev
{
    /// <summary>La base V2 lue (SELECT seul) : RIG_DEV sur SQL-DEV\DEV par defaut.</summary>
    public required string Source { get; init; }
    /// <summary>Une source hors de ce poste : son nom de base, l'accord donne pour CETTE base.</summary>
    public string? Accord { get; init; }
    /// <summary>Copie reduite et fermee sur ses cles (200 et l'elargissement : 24 min pour RIG_DEV le 29/11/2026 ; les tables du socle, elles, sont copiees en entier).</summary>
    public long? MaxLignes { get; init; } = 200;
    /// <summary>Le code du greffe inscrit au catalogue : 3801 (Grenoble) pour RIG_DEV, celui de ses agents.</summary>
    public string Greffe { get; init; } = "3801";
    public required string DossierRapport { get; init; }
    public required string DossierMigrations { get; init; }
    /// <summary>Le fichier qui dit quelles bases servent (relu par donnees-dev.ps1).</summary>
    public required string Fichier { get; init; }
    /// <summary>Refaire les bases meme si celles du fichier sont la (les anciennes sont supprimees APRES la reussite).</summary>
    public bool Refaire { get; init; }
    public TextWriter? Sortie { get; init; }
}

/// <summary>Les bases de developpement pretes, et l'agent sous lequel l'app les ouvre. Ecrit dans
/// <see cref="OptionsDonneesDev.Fichier"/>, relu par donnees-dev.ps1 pour lancer le serveur et poser les variables de l'app.</summary>
/// <param name="Serveur">Le serveur SQL de ce poste (Docker), tel que le catalogue l'ecrit (Data Source).</param>
/// <param name="Commune">La base commune du serveur V3 (ConnectionStrings:RigV3) : le catalogue y porte le greffe.</param>
/// <param name="Compte">Le compte de l'agent, tel que RIG_DEV l'ecrit : RIGV3_COMPTE, ecoute par un serveur en Development seulement.</param>
public sealed record DonneesDev(
    string Serveur, string Copie, string BaseV3, string Commune, string Greffe, string NomGreffe,
    string Compte, string NomAgent, string Source, long? MaxLignes, DateTime PrepareesLe, string? Rapport)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
}

/// <summary>
/// LES DONNEES DE DEVELOPPEMENT : l'app branchee sur une copie de RIG_DEV TELLE QUELLE au lieu de Metier/JeuDemo.cs.
///  1. La repetition du transfert, gardee (<see cref="Repetition.RepeterAsync"/>) : copie de la source telle quelle sur ce poste
///     (la source est LUE ; vrais noms, vrais documents), puis le transfert dans une base V3 neuve (comptes, droits,
///     reglages, compteurs : les reprises de la phase 1) et le controle des deux bases.
///  2. La base commune du serveur, a jour des migrations, et le greffe inscrit a son catalogue (SOC-007) : serveur local,
///     base V2 = la copie, base V3 = la base transferee.
///  3. L'agent : un compte actif de la base V3, administrateur d'Amitel, avec un service et des roles (les quatre controles
///     de SOC-001), qui gere les droits si possible (ecran « Comptes des agents »). La session Windows du poste n'est pas
///     forcement un tel compte de RIG_DEV : l'app l'ouvre donc par RIGV3_COMPTE (serveur en Development).
///     Il est aussi inscrit dans la base commune, ou les routes communes (aiguillage, supervision) le jugent.
///  4. Le fichier <see cref="OptionsDonneesDev.Fichier"/>. Les bases d'une preparation precedente sont supprimees APRES la
///     reussite : un echec laisse l'ancien jeu en service.
///  5. Les modeles de courriel du greffe (<see cref="ReprendreCourrielsAsync"/>, plan « RIG v3 complet », lot 20, 28/11/2026) : ni le
///     transfert ni ses reprises ne les copient (RepriseCourriels n'etait appelee que par son banc, tests/SocleCourrielsCheck), la
///     messagerie de la copie n'en avait donc aucun. Ils sont repris de la copie, avec leurs listes de diffusion.
/// Deja pretes (fichier lu, ses trois bases presentes) et sans <see cref="OptionsDonneesDev.Refaire"/> : rien n'est refait, sauf les
/// modeles de courriel d'un jeu prepare avant le lot 20 (sa base V3 n'a aucun modele de la V2) : ils sont repris une fois.
/// Tout s'ecrit sur le serveur des bancs de ce poste (<see cref="BaseJetable.ExigerServeurLocal"/>), jamais ailleurs.
/// </summary>
public static class PreparationDonneesDev
{
    /// <summary>Le fichier par defaut : %LOCALAPPDATA%\RigV3\donnees-dev.json (un reglage du poste, pas du depot).</summary>
    public static string FichierParDefaut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");

    /// <summary>Prefixe de la base commune : celui des bases de repetition, que « supprimer » accepte.</summary>
    public const string PrefixeCommune = "rigv3_rep_dev_commun_";

    public static async Task<DonneesDev> PreparerAsync(OptionsDonneesDev o, CancellationToken ct = default)
    {
        void Noter(string ligne) => o.Sortie?.WriteLine($"{DateTime.Now:HH:mm:ss} {ligne}");
        var serveur = BaseJetable.ServeurDesBancs();
        var chaine = (string nom) => new SqlConnectionStringBuilder(serveur) { InitialCatalog = nom }.ConnectionString;
        var precedentes = Lire(o.Fichier);
        if (precedentes is not null && !o.Refaire)
        {
            var manque = await BaseManquanteAsync(serveur, precedentes, ct);
            if (manque is null)
            {
                Noter($"donnees de developpement deja pretes ({precedentes.PrepareesLe:dd/MM/yyyy HH:mm}) : {precedentes.BaseV3}, agent {precedentes.Compte} ; --refaire pour les refaire");
                // 5. Un jeu prepare avant le lot 20 : ses modeles de courriel, une fois (jamais recopies ensuite).
                if (await ReprendreCourrielsAsync(chaine(precedentes.Copie), chaine(precedentes.BaseV3), seulementSiAbsents: true, ct) is { } bilan)
                    Noter($"modeles de courriel repris de la copie : {Bilan(bilan)}");
                return precedentes;
            }
            Noter($"la base {manque} du jeu precedent n'existe plus : le jeu est refait");
        }

        // 1. La repetition du transfert, gardee : la copie et la base V3 servent de donnees.
        var rep = await Repetition.RepeterAsync(new OptionsRepetition
        {
            Sources = [o.Source],
            Accord = o.Accord,
            DossierRapport = o.DossierRapport,
            DossierMigrations = o.DossierMigrations,
            MaxLignes = o.MaxLignes,
            // Les tables que les reprises de la phase 1 lisent (comptes, droits, reglages, compteurs, categories, anciens numeros : 21 au 24/11), EN
            // ENTIER : reduites a 200 lignes, un agent perdait ses roles (HABILIT_UTILISATEUR_ROLE_USER : 2 900 lignes dans
            // RIG_DEV) et les compteurs leurs valeurs (NUMERO_METIER : 26 561). Mesure du 2026-11-24.
            // Les tables des modeles de courriel aussi (etape 5) : une liste de diffusion sans son modele serait refusee.
            // Et les parametres d'edition : une edition V2 posee par un geste en lit le sien (EditionsV2.cs, PARAMETRE_EDITION).
            TablesEntieres = [.. TablesDuSocle(), .. TablesDesCourriels, .. TablesDesEditions, .. TablesDesTarifs],
            Elargir = Elargissement,
            Garder = true,
            Sortie = o.Sortie,
        }, ct);
        var b = rep.Bases.Single();
        if (b.Etat != "fini" || b.Copie is null || b.BaseV3 is null)
        {
            foreach (var nom in new[] { b.BaseV3, b.Copie }.OfType<string>()) await Repetition.SupprimerAsync(chaine(nom));
            throw new InvalidOperationException($"la repetition du transfert s'est arretee ({b.Etat}) : {b.Motif}");
        }
        var commune = $"{PrefixeCommune}{DateTime.UtcNow:yyyyMMdd_HHmmss}";
        try
        {
            // 2. La base commune et le catalogue.
            await using (var master = new SqlConnection(chaine("master")))
            {
                await master.OpenAsync(ct);
                await using var cmd = new SqlCommand($"CREATE DATABASE [{commune}] COLLATE {BaseJetable.Collation};", master);
                await cmd.ExecuteNonQueryAsync(ct);
            }
            await Migrateur.AppliquerAsync(chaine(commune), o.DossierMigrations, ct: ct);

            // 3. L'agent, lu dans la base V3 transferee.
            var (compte, nomAgent, idCompte) = await ChoisirAgentAsync(chaine(b.BaseV3), ct);
            var nomGreffe = new SqlConnectionStringBuilder(o.Source).InitialCatalog;
            await InscrireDansLaCommuneAsync(chaine(commune), o.Greffe, nomGreffe, b.Copie, b.BaseV3, idCompte, ct);
            Noter($"base commune {commune} : greffe {o.Greffe} « {nomGreffe} » au catalogue (base V3 {b.BaseV3}, base V2 {b.Copie}) ; agent {compte} ({nomAgent})");

            // 5. Les modeles de courriel du greffe.
            var courriels = await ReprendreCourrielsAsync(chaine(b.Copie), chaine(b.BaseV3), seulementSiAbsents: false, ct);
            Noter($"modeles de courriel repris de la copie : {(courriels is null ? "aucun dans la copie" : Bilan(courriels))}");

            // 4. Le fichier, puis l'ancien jeu supprime.
            var pretes = new DonneesDev(new SqlConnectionStringBuilder(serveur).DataSource, b.Copie, b.BaseV3, commune, o.Greffe, nomGreffe,
                compte, nomAgent, $"{new SqlConnectionStringBuilder(o.Source).DataSource} / {new SqlConnectionStringBuilder(o.Source).InitialCatalog}",
                o.MaxLignes, DateTime.Now, Directory.EnumerateFiles(o.DossierRapport, "repetition-*.md").OrderBy(f => f).LastOrDefault());
            Directory.CreateDirectory(Path.GetDirectoryName(o.Fichier)!);
            await File.WriteAllTextAsync(o.Fichier, JsonSerializer.Serialize(pretes, DonneesDev.Json), ct);
            if (precedentes is not null)
                foreach (var nom in new[] { precedentes.Commune, precedentes.BaseV3, precedentes.Copie }.Where(EstBaseDeRepetition))
                {
                    await Repetition.SupprimerAsync(chaine(nom));
                    Noter($"ancien jeu : {nom} supprimee");
                }
            return pretes;
        }
        catch
        {
            foreach (var nom in new[] { commune, b.BaseV3, b.Copie }) await Repetition.SupprimerAsync(chaine(nom));
            throw;
        }
    }

    /// <summary>
    /// Le compte sous lequel l'app ouvre le greffe : il doit passer les quatre controles de la V2 (SOC-001 : connu, un role,
    /// actif, un service) ; parmi eux, un administrateur d'Amitel (il voit tout), qui gere les droits si possible.
    /// </summary>
    public static async Task<(string Compte, string Nom, int Id)> ChoisirAgentAsync(string baseV3, CancellationToken ct)
    {
        await using var cn = new SqlConnection(baseV3);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) c.CompteWindows, LTRIM(RTRIM(c.Prenom + ' ' + c.Nom)), c.Id
            FROM soc.Compte c
            WHERE c.Desactive = 0 AND c.IdService IS NOT NULL AND c.EstAmitel = 1 AND c.EstAdministrateur = 1
              AND EXISTS (SELECT 1 FROM soc.CompteRole r WHERE r.IdCompte = c.Id)
            ORDER BY CASE WHEN EXISTS (SELECT 1 FROM soc.CompteRole r WHERE r.IdCompte = c.Id AND r.Role = @gestion) THEN 0 ELSE 1 END, c.Id;
            """, cn);
        cmd.Parameters.AddWithValue("@gestion", RigV3.Contrats.Socle.RoutesDroits.RoleGestionDesDroits);
        await using var l = await cmd.ExecuteReaderAsync(ct);
        if (!await l.ReadAsync(ct))
            throw new InvalidOperationException("aucun compte actif de la base V3 n'est administrateur d'Amitel avec un service et un role : " +
                                                "l'app ne pourrait s'ouvrir sous aucun agent qui voit tous les ecrans");
        return (l.GetString(0), l.GetString(1), l.GetInt32(2));
    }

    /// <summary>
    /// La base commune, dans une transaction : le greffe au catalogue (serveur = celui de la commune, base V2 = la copie,
    /// base V3 = <paramref name="baseV3"/>, sur le meme serveur), puis l'agent <paramref name="idCompte"/> de la base V3 avec
    /// son service et ses roles -- les routes communes (aiguillage, supervision) le jugent la. Un role que les migrations
    /// ont deja pose (GestionDesHabilitations, SOC-002) n'est pas recopie.
    /// </summary>
    public static async Task InscrireDansLaCommuneAsync(string commune, string greffe, string nomGreffe, string copie, string baseV3,
                                                       int idCompte, CancellationToken ct)
    {
        BaseJetable.ExigerServeurLocal(commune);
        if (!EstNomSimple(baseV3)) throw new InvalidOperationException($"nom de base V3 refuse : « {baseV3} »");
        var v3 = $"[{baseV3}]";
        await using var cn = new SqlConnection(commune);
        await cn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using var cmd = new SqlCommand($"""
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES (@greffe, @nomGreffe, @serveur, @copie, @v3, SYSDATETIME(), 0, 0, 'Romance Standard Time', @auteur, SYSDATETIME());

            DECLARE @service int;
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom)
            SELECT s.CodeGreffe, s.Abrege, s.Nom FROM {v3}.soc.Service s JOIN {v3}.soc.Compte c ON c.IdService = s.Id WHERE c.Id = @id;
            SET @service = SCOPE_IDENTITY();
            INSERT INTO soc.Role (Nom, Libelle, ReserveAmitel, ReserveAdministrateur)
            SELECT r.Nom, r.Libelle, r.ReserveAmitel, r.ReserveAdministrateur
            FROM {v3}.soc.Role r
            WHERE r.Nom IN (SELECT cr.Role FROM {v3}.soc.CompteRole cr WHERE cr.IdCompte = @id)
              AND NOT EXISTS (SELECT 1 FROM soc.Role x WHERE x.Nom = r.Nom);
            INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur, EstAssistance)
            SELECT c.CompteWindows, c.Nom, c.Prenom, c.Abrege, c.Civilite, c.CodeGreffe, @service, 0, c.EstAmitel, c.EstAdministrateur, c.EstAssistance
            FROM {v3}.soc.Compte c WHERE c.Id = @id;
            DECLARE @compte int = SCOPE_IDENTITY();
            INSERT INTO soc.CompteRole (IdCompte, Role)
            SELECT @compte, cr.Role FROM {v3}.soc.CompteRole cr WHERE cr.IdCompte = @id;
            """, cn, tx);
        cmd.Parameters.AddWithValue("@greffe", greffe);
        cmd.Parameters.AddWithValue("@nomGreffe", nomGreffe);
        cmd.Parameters.AddWithValue("@serveur", new SqlConnectionStringBuilder(commune).DataSource);
        cmd.Parameters.AddWithValue("@copie", copie);
        cmd.Parameters.AddWithValue("@v3", baseV3);
        cmd.Parameters.AddWithValue("@auteur", $@"{Environment.UserDomainName}\{Environment.UserName}");
        cmd.Parameters.AddWithValue("@id", idCompte);
        await cmd.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static bool EstNomSimple(string nom) => nom.Length > 0 && nom.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>Les tables V2 que lit la reprise des modeles de courriel (RepriseCourriels, SOC-006 T05).</summary>
    public static readonly string[] TablesDesCourriels = ["EMAIL_MODEL", "LISTE_DISTRIBUTION_MAIL", "EMAIL_MODEL_LISTE_DISTRIB_DEFAUT"];

    /// <summary>Les parametres d'edition du greffe, en entier (945 lignes, 0,8 Mo dans RIG_DEV le 29/11/2026) : coupee a 200 lignes, la
    /// copie n'avait pas LOT2_ETAT_END_RSM, et un etat d'endettement valide sur la copie de dev n'editait rien (« la maquette
    /// LOT2_ETAT_END_RSM n'est pas paramétrée », EcritureCommandesWeb.cs ; lot 8 du plan « copie de dev enrichie »).</summary>
    public static readonly string[] TablesDesEditions = ["PARAMETRE_EDITION"];

    /// <summary>Les TARIFS du greffe, en entier (ARTICLE 6 090 lignes, ARTICLE_COMPOSITION 10 138, ARTICLE_CORRESP 4 035, le reste moins de
    /// 200 dans RIG_DEV le 03/12/2026) : coupee a 200 lignes, la copie n'avait que 16 articles anciens, et un DCA valide sur la copie de
    /// dev etait refuse, « aucun article a facturer » (21-DCA, 801, 821... absents) -- la facture d'un depot tarife ses articles a la
    /// periode tarifaire de l'arrivee (FacturationV2.cs ; lot 3 du plan-0b5d53ce).</summary>
    public static readonly string[] TablesDesTarifs =
        ["ARTICLE", "ARTICLE_COMPOSITION", "ARTICLE_GROUPE", "ARTICLE_TVA", "ARTICLE_CORRESP", "ARTICLE_CORRESP_PERIODE", "TYPE_BODACC", "CODE_TARIF_BODACC"];

    /// <summary>Les procedures collectives que l'ecran de cloture propose a l'examen (LectureCloture.AExaminer, OPE_SELECT_PC.cs:441-454) :
    /// non exterieures, non cloturees, un evenement 4CLO futur, aucune instance de cloture (codes des reglages CLOT_CODE_AFFAIRE*).</summary>
    private const string PcAExaminer = """
        PRCLL_EXTERIEUR = 0 AND PRCLL_CODE_CLOTURE IS NULL
        AND EXISTS (SELECT 1 FROM dbo.EVENEMENT_PROCEDURE e WHERE e.EVNPR_ID_PRCLL = PRCLL_ID_PRCLL AND e.EVNPR_CODE_EVE_PRO LIKE '4CLO%'
                    AND e.EVNPR_SURVENU = 0 AND e.EVNPR_DELAI_EXPIRE = 0)
        AND NOT EXISTS (SELECT 1 FROM dbo.INSTANCE i WHERE i.INSTN_ID_PRCLL = PRCLL_ID_PRCLL AND i.INSTN_CODE_AFFAIRE IN
                        (SELECT p.PARAM_VALEUR FROM dbo.PARAMETRAGE p WHERE p.PARAM_CODE IN ('CLOT_CODE_AFFAIRE_SO', 'CLOT_CODE_AFFAIRE', 'CLOT_CODE_AFFAIRE_AV2006')))
        """;

    /// <summary>Les PC que « Changer le juge-commissaire » traite sans les refuser (LecteurChangementJuge.ErreursBloquantes,
    /// ChangementJugeCommissairePc.cs:195-221) : non exterieures, au forfait facture (aucun controle du client), un juge-commissaire
    /// titulaire en mission qui n'y est qu'une fois, aucun changement en attente d'ordonnance.</summary>
    private const string PcJugeNonBloquee = """
        PRCLL_EXTERIEUR = 0 AND PRCLL_FORFAIT_FACTURE = 1
        AND EXISTS (SELECT 1 FROM dbo.ETRE_JUGE_COMM ej JOIN dbo.JUGE j ON j.JUG_ID_JUG = ej.ETJCM_ID_JUG
                    WHERE ej.ETJCM_ID_PRCLL = PRCLL_ID_PRCLL AND ej.ETJCM_FIN_MISSION = 0 AND ej.ETJCM_FONCTION_PC IN ('JCT', 'JC'))
        AND NOT EXISTS (SELECT 1 FROM dbo.ETRE_JUGE_COMM ej WHERE ej.ETJCM_ID_PRCLL = PRCLL_ID_PRCLL AND ej.ETJCM_FIN_MISSION = 0
                        GROUP BY ej.ETJCM_ID_JUG HAVING COUNT(*) > 1)
        AND NOT EXISTS (SELECT 1 FROM dbo.ETRE_JUGE_COMM_EN_ATTENTE a WHERE a.ETJCMA_ID_PRCLL = PRCLL_ID_PRCLL AND a.ETJCMA_DATE_ORDOSIGN IS NULL)
        """;

    /// <summary>Un depot d'evenement au coffre-fort, valide par le prestataire (etat 4 : re-transmissible), dont l'evenement a son document
    /// numerise (VIDIGED_INDEX hors audience et cabinet) : ce que « Re-transmettre » exige (EcritureCoffreFort.cs).</summary>
    // fix-ok: causes mesurees le 29/11/2026 sur la copie de dev (lot 8) puis sur RIG_DEV par ces memes filtres : Surveillance BODACC et Rappels
    // RBE a 0 ligne (2 et 15 311 dans RIG_DEV, hors des 200 premieres), « Document non numérisé » au coffre-fort (14 sur 14 numerises dans
    // RIG_DEV), maquette LOT2_ETAT_END_RSM absente (PARAMETRE_EDITION coupee a 200 de ses 945 lignes).
    private const string DepotEvenementNumerise =
        "CFEC_TYPE_ENTITE = 'EVENEMENT_PROCEDURE' AND CFEC_ETAT = '4' " +
        "AND EXISTS (SELECT 1 FROM dbo.VIDIGED_INDEX x WHERE x.VGIDX_ID_EVNPR = CFEC_ID_ENTITE AND x.VGIDX_TYPE_ENTITE NOT IN ('AUDIENCE', 'CABINET'))";

    /// <summary>Les commandes web que lit l'ecran des commandes (LectureCommandesWeb : familles 2, 5, 11, 12, 13), validees, avec leur flux XML.</summary>
    private const string CommandesWebValidees = "CMDWB_FLUX IS NOT NULL AND CMDWB_FAMILLE IN (2, 5, 11, 12, 13) AND CMDWB_ETAT = 'V'";

    /// <summary>Les 20 instances A CITER par huissier les plus recentes : ce que l'ecran « Convocations » met dans « Citations à envoyer »
    /// (LecteurConvocations.Ligne ; OPE_CITATIONS.cs) -- un appel a une audience de cabinet, une relance RCS, un evenement edite avec sa LRAR
    /// marquee pour la citation (LRARI_SLN_CITATION), ni recue ni NPAI, et pas encore d'evenement CITATION. RIG_DEV le 04/12/2026 : 1 457
    /// instances de cette chaine en 2026, dont 59 a citer (12 a l'audience du 09/04/2026, 15 au 26/03/2026) ; 0 dans la copie du 01/12.
    /// Lot 16 du plan-0b5d53ce.
    /// fix-ok: cause mesuree le 04/12/2026 -- la 1re version prenait les 20 instances les plus recentes de la chaine, toutes deja citees par
    /// RIG v2 (audience 29029 : GET .../PROC_GCONV/lignes sur la copie, 20 lignes « Citées ») : aucune n'etait a citer.</summary>
    private const string ConvocationsACiter = """
        SELECT TOP (20) i.INSTN_ID_INSTN FROM dbo.AUDIENCE_CABINET a
        JOIN dbo.APPEL_AFFAIRE aa ON aa.APPAF_ID_ADNC = a.AUDNC_ID_ADNC
        JOIN dbo.INSTANCE i ON i.INSTN_ID_INSTN = aa.APPAF_ID_INSTN
        WHERE EXISTS (SELECT 1 FROM dbo.RELANCE_RCS r WHERE r.RLCRC_ID_INSTN = i.INSTN_ID_INSTN)
          AND EXISTS (SELECT 1 FROM dbo.EVENEMENT_PROCEDURE e
                      JOIN dbo.DEMANDE_EDITION d ON d.DMNED_VALEUR_ID_SOURCE = e.EVNPR_NUMERO_SOURCE AND d.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'
                      JOIN dbo.LRAR_INFOS l ON l.LRARI_NUM_LRAR = d.DMNED_NUM_LRAR
                      WHERE e.EVNPR_ID_INSTN = i.INSTN_ID_INSTN AND l.LRARI_SLN_CITATION = 1 AND ISNULL(l.LRARI_TYPE_DATE, '') NOT IN ('RECEPTION', 'NPAI'))
          AND NOT EXISTS (SELECT 1 FROM dbo.EVENEMENT_PROCEDURE c WHERE c.EVNPR_ID_INSTN = i.INSTN_ID_INSTN AND c.EVNPR_CODE_EVE_PRO = 'CITATION')
        ORDER BY a.AUDNC_DATE DESC, i.INSTN_ID_INSTN
        """;

    /// <summary>Les 20 demandes TARIFEES les plus recentes : des articles non factures, dans l'affaire de la demande, avec un client -- ce
    /// que « Valider la facture » lit et ecrit (LectureFactures.cs, EcritureFactures.cs).</summary>
    private const string DemandesTarifees = """
        SELECT TOP (20) d.DMND_NUM_DEMANDE FROM dbo.DEMANDE d
        WHERE d.DMND_ID_AFFRE IS NOT NULL AND EXISTS (SELECT 1 FROM dbo.ARTICLE_UTILISE t WHERE t.ARTUT_NUM_DEMANDE = d.DMND_NUM_DEMANDE
              AND t.ARTUT_ID_AFFRE = d.DMND_ID_AFFRE AND t.ARTUT_ID_CLIEN IS NOT NULL AND NULLIF(t.ARTUT_NUMERO_FACTURE, '') IS NULL)
        ORDER BY d.DMND_ID_DMND DESC
        """;

    /// <summary>La colonne <paramref name="colonne"/> des 20 demandes facturees les plus recentes dont une edition de facture a abouti
    /// (phase E, P, G ou GT) : la liste de la Refacturation (LecteurRefacturation.cs, OPE_REVIEW.cs:72-88).</summary>
    private static string DemandesFactureesEditees(string colonne) => $"""
        SELECT TOP (20) d.{colonne} FROM dbo.DEMANDE d
        WHERE EXISTS (SELECT 1 FROM dbo.FACTURE x WHERE x.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE)
          AND EXISTS (SELECT 1 FROM dbo.DEMANDE_EDITION de WHERE de.DMNED_ID_DMND = d.DMND_ID_DMND AND de.DMNED_CODE_PROCESSUS = 'FACT'
                      AND de.DMNED_PHASE_TRAITEMENT IN ('E', 'P', 'G', 'GT'))
        ORDER BY d.DMND_ID_DMND DESC
        """;

    /// <summary>Les 40 recommandes electroniques des surveillances revenus de La Poste et pas encore valides, les plus recents : ce que
    /// lit l'ecran « Retour de notification démat » (LecteurRetourNotificationDemat.PlisSql ; OPE_RETOURLRAR_DEMAT_SURVEILLANCES.cs:46-98).
    /// 589 dans RIG_DEV le 04/12/2026, 0 dans la copie du 01/12 (251 plis copies, aucun en mode SURV). Lot 14 du plan-0b5d53ce.</summary>
    private const string PlisSurveillancesDemat = """
        SELECT TOP (40) li.LRARI_NUM_LRAR FROM dbo.LRAR_INFOS li
        WHERE li.LRARI_TYPE = 'CIPREMIUM_LRAR' AND li.LRARI_MODE_TRAITEMENT = 'SURV' AND li.LRARI_DATE_VALIDATION_RIG IS NULL
          AND li.LRARI_DATE_RECEPTION IS NOT NULL AND li.LRARI_TYPE_DATE IS NOT NULL
          AND EXISTS (SELECT 1 FROM dbo.LRAR_DEMAT ld WHERE ld.LRDMT_NUM_LRAR = li.LRARI_NUM_LRAR)
        ORDER BY li.LRARI_DATE_RECEPTION DESC, li.LRARI_NUM_LRAR
        """;

    /// <summary>Les diligences de ces plis, par les trois chemins de la recherche de RIG v2 : la relance de l'instance de l'evenement edite
    /// (injonction), l'action de la demande editee, la diligence des parametres de la demande (« IdDiligenceRcs= », CHAR(59) pour « ; »).</summary>
    private const string DiligencesDesPlisDemat = $"""
        SELECT rr.RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS rr
        JOIN dbo.EVENEMENT_PROCEDURE ev ON ev.EVNPR_ID_INSTN = rr.RLCRC_ID_INSTN
        JOIN dbo.DEMANDE_EDITION de ON de.DMNED_VALEUR_ID_SOURCE = ev.EVNPR_NUMERO_SOURCE AND de.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'
        WHERE de.DMNED_NUM_LRAR IN ({PlisSurveillancesDemat})
        UNION SELECT g.DLGRC_ID_DLGRC FROM dbo.DILIGENCE_RCS g
        JOIN dbo.DEMANDE d ON d.DMND_ID_ACTRC = g.DLGRC_ID_ACTRC JOIN dbo.DEMANDE_EDITION de ON de.DMNED_ID_DMND = d.DMND_ID_DMND
        WHERE de.DMNED_NUM_LRAR IN ({PlisSurveillancesDemat})
        UNION SELECT TRY_CAST(SUBSTRING(d.DMND_TEXTE_PARAMETRE, CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE) + 15,
                     CHARINDEX(CHAR(59), d.DMND_TEXTE_PARAMETRE + CHAR(59), CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE))
                     - CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE) - 15) AS int)
        FROM dbo.DEMANDE d JOIN dbo.DEMANDE_EDITION de ON de.DMNED_ID_DMND = d.DMND_ID_DMND
        WHERE CHARINDEX('IdDiligenceRcs=', d.DMND_TEXTE_PARAMETRE) > 0 AND de.DMNED_NUM_LRAR IN ({PlisSurveillancesDemat})
        """;

    /// <summary>
    /// L'ELARGISSEMENT DE LA COPIE (OptionsCopie.Elargir ; lot 2 du plan « copie de dev enrichie », 29/11/2026). La copie reduite ne
    /// garde que les 200 premieres lignes de chaque table et leurs parents ; une copie complete de RIG_DEV ne tient pas sur ce poste
    /// (mesure du 29/11/2026 : 860 tables, 129,7 millions de lignes, 63 Go ; la copie lit 26 000 lignes/s, soit 83 min pour
    /// les lignes seules, avant le transfert -- estime a 2 h 20 au moins, docs\reconstruction\recopie.md). Elle s'elargit :
    ///  - les tables de reference en entier (CODE_EVE_PRO avait 200 de ses 645 codes, dont 9 des 35 codes avec depot) ;
    ///  - les liens sans cle etrangere dans RIG_DEV, fermes vers le parent : la demande d'une facture (0 des 200 factures copiees ne
    ///    l'avait, 200 dans RIG_DEV), le courriel et la ligne d'edition d'une trace d'envoi ;
    ///  - les lignes ENFANTS des lignes copiees, pour les liens metier : les parties d'une instance (export Excel des instances), les
    ///    lignes d'une facture, les pieces d'un depot, la ventilation d'un encaissement, et d'une procedure collective ses instances,
    ///    evenements, juges-commissaires et mandataires ; les evenements d'une instance ;
    ///  - des lignes choisies pour chaque cas qu'un geste du parcours exige (<see cref="CasCopie"/>), mesures sur RIG_DEV le 29/11/2026.
    /// </summary>
    public static ElargissementCopie Elargissement { get; } = new()
    {
        ReferencesEntieres = true,
        LiensNonDeclares =
        [
            new("FACTURE", ["FACTU_NUM_DEMANDE"], "DEMANDE", ["DMND_NUM_DEMANDE"]),
            new("EMAIL_ENVOI_TRACE", ["EMTRC_ID_EMAILENV"], "EMAIL_ENVOYE", ["EMAILENV_ID_EMAILENV"]),
            new("EMAIL_ENVOI_TRACE", ["EMTRC_ID_LGEDT"], "LIGNE_EDITION", ["LGEDT_ID_LGEDT"]),
            // La demande d'un article (aucune cle etrangere dans RIG_DEV) : la facture d'une demande tarifee se lit et s'emet par elle.
            new("ARTICLE_UTILISE", ["ARTUT_NUM_DEMANDE"], "DEMANDE", ["DMND_NUM_DEMANDE"]),
            // L'adresse de base d'une adresse de client (CLIAD_ID_ADRBS, sans cle dans CLIENT_ADRESSE.sql) : avec l'enfant CLIENT_ADRESSE
            // ci-dessous.
            new("CLIENT_ADRESSE", ["CLIAD_ID_ADRBS"], "ADRESSE_BASE", ["ADRBS_ID_ADRBS"]),
        ],
        Enfants =
        [
            new("PARTIE", ["PRT_ID_INSTN"], "INSTANCE", ["INSTN_ID_INSTN"]),
            new("EVENEMENT_PROCEDURE", ["EVNPR_ID_INSTN"], "INSTANCE", ["INSTN_ID_INSTN"]),
            new("ARTICLE_UTILISE", ["ARTUT_NUMERO_FACTURE"], "FACTURE", ["FACTU_NUMERO_FACTURE"]),
            new("ACTE_DEPOSE", ["ACTDP_ID_DPTRC"], "DEPOT_RCS", ["DPTRC_ID_DPTRC"]),
            new("VENTILATION", ["VENTI_ID_ENCMT"], "ENCAISSEMENT", ["ENCMT_ID_ENCMT"]),
            new("INSTANCE", ["INSTN_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            new("EVENEMENT_PROCEDURE", ["EVNPR_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            new("ETRE_JUGE_COMM", ["ETJCM_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            new("ETRE_JUGE_COMM_EN_ATTENTE", ["ETJCMA_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            new("GERER_PC", ["GRRPC_ID_PRCLL"], "PROCEDURE_COLLECTIVE", ["PRCLL_ID_PRCLL"]),
            // Le dossier d'une annonce BODACC (rec.ActionRegistre.IdAnnonceBodacc) : sans lui, « Modifier l'annonce » de la Surveillance
            // BODACC est refuse (« Sans dossier RCS »).
            new("ACTION_RCS", ["ACTRC_ID_BDCRC"], "BODACC", ["BDCCR_ID_BDCRC"]),
            // Les adresses d'un client copie (une facture, une ventilation l'amenent comme parent, sans elles) : sans elles, la facture d'un
            // depot ne reconnait pas le client divers du siege et en cree un second (FacturationV2.SiegeAsync, Client.Sauve de RIG v2 :
            // GetClientTypeClientAutreQueC lit CLIENT_ADRESSE) -- mesure le 03/12/2026, lot 3 du plan-0b5d53ce : DI00571350 (NVO RH)
            // copie sans son adresse 864223, un DCA valide sur la copie a cree DI00578736.
            // fix-ok: cause mesuree par l'ecran Factures (GET /ecrans-main/3801/factures/2023B01379, qui lit rec.ClientAdresse) : copie du
            // 03/12 06:37 sans cette regle, DI00571350 « adresse: "" » ; copie du 03/12 11:10 avec elle, « 10 Rue du Louvasset 38500 VOIRON »,
            // et le DCA de NVO RH y facture DI00571350, le client de la facture RIG v2 26-022773.
            new("CLIENT_ADRESSE", ["CLIAD_ID_CLIEN"], "CLIENT", ["CLIEN_ID_CLIEN"]),
        ],
        Cas =
        [
            // Comptabilisation : des factures a comptabiliser, reliees a leur demande et a son affaire (3 438 dans RIG_DEV).
            new("factures a comptabiliser reliees a leur demande", "FACTURE",
                "FACTU_DATE_COMPTABILISATION IS NULL AND FACTU_NUM_DEMANDE IN (SELECT d.DMND_NUM_DEMANDE FROM dbo.DEMANDE d " +
                "JOIN dbo.AFFAIRE a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE)", 40),
            new("procedures collectives a examiner pour la cloture", "PROCEDURE_COLLECTIVE", PcAExaminer, 30),   // 603 dans RIG_DEV
            new("procedures collectives avec juge-commissaire non bloquees", "PROCEDURE_COLLECTIVE", PcJugeNonBloquee, 30),   // 9 830
            // Convocations (PROC_GCONV), lot 16 du plan-0b5d53ce (04/12/2026) : la chaine que l'ecran lit n'etait pas dans la copie du 01/12
            // (aucune instance relancee avec appel au cabinet et LRAR). Les appels au cabinet de 20 instances a citer, leurs relances, les
            // editions de leurs evenements (la LRAR suit par sa cle) et les exercices de leurs diligences ; audiences, instances,
            // diligences, actions et dossiers suivent par leurs cles, les evenements et les parties par les enfants d'une instance.
            new("convocations a citer : appels au cabinet", "APPEL_AFFAIRE",
                $"APPAF_ID_INSTN IN ({ConvocationsACiter}) AND APPAF_ID_ADNC IS NOT NULL", 60),
            new("convocations a citer : relances RCS", "RELANCE_RCS", $"RLCRC_ID_INSTN IN ({ConvocationsACiter})", 60),
            new("convocations a citer : editions des evenements", "DEMANDE_EDITION",
                $"DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC' AND DMNED_VALEUR_ID_SOURCE IN (SELECT e.EVNPR_NUMERO_SOURCE FROM dbo.EVENEMENT_PROCEDURE e " +
                $"WHERE e.EVNPR_ID_INSTN IN ({ConvocationsACiter}))", 400),
            new("convocations a citer : exercices des diligences", "EXERCICE",
                $"EXRCC_ID_DLGRC IN (SELECT r.RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS r WHERE r.RLCRC_ID_INSTN IN ({ConvocationsACiter}))", 60),
            // Le PARAMETRAGE DES EDITIONS en entier (meme lot) : la citation lit les editions de son code d'evenement (CEP_EDITION), leurs
            // parametres et maquettes, l'huissier institutionnel (DESTINATAIRE_INSTITUTIONNEL, H_LAPORTE dans RIG_DEV) et les lots. Coupes
            // a 200 lignes, la citation etait refusee « Il faut paramétrer un destinataire de type H sur la maquette du code événement
            // CITATION » (copie du 04/12/2026, 02:56). Moins d'1 Mo dans RIG_DEV : 1 454, 943, 1 092, 26 et 61 lignes, chacune a sa cle.
            new("parametrage des editions : editions des codes d'evenement", "CEP_EDITION", "1 = 1", 5000),
            new("parametrage des editions : parametres", "PARAMETRE_EDITION", "1 = 1", 5000),
            new("parametrage des editions : maquettes", "MAQUETTE", "1 = 1", 5000),
            new("parametrage des editions : destinataires institutionnels", "DESTINATAIRE_INSTITUTIONNEL", "1 = 1", 500),
            new("parametrage des editions : lots", "LOT", "1 = 1", 500),
            // Courriels envoyes : toutes les etapes des envois partis (27 envois, 263 traces dans RIG_DEV).
            new("courriels envoyes", "EMAIL_ENVOI_TRACE",
                "EMTRC_CORRELATION_ID IN (SELECT t.EMTRC_CORRELATION_ID FROM dbo.EMAIL_ENVOI_TRACE t WHERE t.EMTRC_ETAPE = 'EMAIL_ENVOYE')", 500),
            new("commandes web validees avec leur flux", "COMMANDE_WEB", CommandesWebValidees, 50),   // 44
            new("editions des commandes web validees", "DEMANDE_EDITION",
                $"DMNED_ID_DMND IN (SELECT c.CMDWB_ID_DMND FROM dbo.COMMANDE_WEB c WHERE {CommandesWebValidees.Replace("CMDWB_", "c.CMDWB_")})", 200),   // 69
            // Voir un PDF : les archives PDF les plus recentes, de 2 Mo au plus (16 285 PDF archives dans RIG_DEV, aucun parmi les 200 premiers).
            new("archives GED en PDF", "GED_RIG",
                "LOWER(LTRIM(RTRIM(GDRG_EXTENSION))) = 'pdf' AND GDRG_FICHIER IS NOT NULL AND DATALENGTH(GDRG_FICHIER) <= 2000000", 20,
                "GDRG_DATE_ARCHIVAGE DESC"),
            // Lot 8 du meme plan (29/11/2026), mesures sur RIG_DEV ; sur la copie d'avant, ces trois ecrans montraient 0 ligne ou refusaient.
            // Surveillance BODACC : les annonces a corriger au controle qualite (LecteurRejetsBodacc.cs ; 2 dans RIG_DEV, ids 715481 et
            // 735977, la copie s'arretait a l'id 200).
            new("annonces BODACC a corriger au controle qualite", "BODACC",
                "BDCCR_CONTROLE_QUALITE IS NOT NULL AND BDCCR_CONTROLE_QUALITE_VERIFIE = 0 AND BDCCR_DATE_PUBLICITE >= '20080101' " +
                "AND BDCCR_TYPE_BODACC IN (SELECT t.R_TYPEBODACC_VALEUR FROM dbo.TYPE_BODACC t WHERE t.R_TYPEBODACC_BORDEREAU IN ('AP', 'ANU', 'AU', 'B', 'BR', 'C'))", 20),
            // Rappels RBE : les demandes de rappel et de relance du registre des beneficiaires (LecteurRappelsRbe.cs ; 15 311 dans RIG_DEV,
            // la premiere a l'id 4 670 554).
            new("demandes de rappel du registre des beneficiaires", "DEMANDE",
                "DMND_CODE_PROSS IN ('SRBE', 'SRBE_RAPPEL', 'SRBE_OLD') AND DMND_ETAT_DEMANDE <> 'X' AND DMND_ID_DSRCS IS NOT NULL", 30),
            // Coffre-fort, « Re-transmettre » : des depots d'evenement valides, et le document numerise de leur evenement (EcritureCoffreFort.cs,
            // VIDIGED_INDEX) ; les 14 depots d'evenement de la copie avaient le leur dans RIG_DEV, pas dans la copie : « Document non numérisé ».
            new("depots d'evenement au coffre-fort, au document numerise", "DEMAT_CFEC", DepotEvenementNumerise, 20),
            new("documents numerises des depots d'evenement", "VIDIGED_INDEX",
                $"VGIDX_TYPE_ENTITE NOT IN ('AUDIENCE', 'CABINET') AND VGIDX_ID_EVNPR IN (SELECT TOP (20) c.CFEC_ID_ENTITE FROM dbo.DEMAT_CFEC c " +
                $"WHERE {DepotEvenementNumerise.Replace("CFEC_", "c.CFEC_")} ORDER BY c.CFEC_ID_CFEC DESC)", 40),
            // Lot 7 du meme plan (29/11/2026), mesures sur RIG_DEV par ces filtres (lecture seule) : la copie n'avait aucun article tarife
            // non facture (RIG_DEV : 8 069 sur 2 499 demandes) ni aucune edition de facture aboutie (RIG_DEV : 320 330 factures
            // reeditables) -- « Valider la facture » et la Refacturation n'y etaient pas jouables. Les articles non factures des 20
            // demandes tarifees (95 dans RIG_DEV) ; les factures des 20 demandes facturees et editees (20) et leurs editions FACT (20).
            new("articles des demandes tarifees non facturees", "ARTICLE_UTILISE",
                $"NULLIF(ARTUT_NUMERO_FACTURE, '') IS NULL AND ARTUT_NUM_DEMANDE IN ({DemandesTarifees})", 200),
            new("factures dont une edition a abouti", "FACTURE", $"FACTU_NUM_DEMANDE IN ({DemandesFactureesEditees("DMND_NUM_DEMANDE")})", 100),
            new("editions de facture de ces factures", "DEMANDE_EDITION",
                $"DMNED_CODE_PROCESSUS = 'FACT' AND DMNED_ID_DMND IN ({DemandesFactureesEditees("DMND_ID_DMND")})", 100),
            // Lot 14 du plan-0b5d53ce (04/12/2026) : « Retour de notification démat » montrait 0 pli sur la copie (aucun LRAR_INFOS en mode
            // SURV parmi les 251 copies). Les plis, leur suivi demat, leurs editions et l'evenement edite, puis les relances et les
            // exercices de leurs diligences (sans exercice, un pli SDCA est rouge « Aucun exercice trouvé ») ; les parents suivent. Mesure
            // sur RIG_DEV par ces filtres : 40 plis, 328 lignes de suivi, 114 editions, 37 evenements, 77 relances, 37 exercices.
            // fix-ok: cause mesuree le 04/12/2026 -- la copie du 01/12 a 0 LRAR_INFOS en mode SURV (251 plis copies, les 200 premiers et
            // leurs parents), RIG_DEV en a 589 a valider : aucun cas ne les amenait ; le plafond du suivi passe a 400 (328 mesures).
            new("recommandes demat des surveillances a valider", "LRAR_INFOS", $"LRARI_NUM_LRAR IN ({PlisSurveillancesDemat})", 40),
            new("suivi demat de ces recommandes", "LRAR_DEMAT", $"LRDMT_NUM_LRAR IN ({PlisSurveillancesDemat})", 400),
            new("editions de ces recommandes", "DEMANDE_EDITION", $"DMNED_NUM_LRAR IN ({PlisSurveillancesDemat})", 120),
            new("evenements edites par ces recommandes", "EVENEMENT_PROCEDURE",
                $"EVNPR_NUMERO_SOURCE IN (SELECT de.DMNED_VALEUR_ID_SOURCE FROM dbo.DEMANDE_EDITION de WHERE de.DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC' " +
                $"AND de.DMNED_NUM_LRAR IN ({PlisSurveillancesDemat}))", 80),
            new("relances des diligences de ces recommandes", "RELANCE_RCS", $"RLCRC_ID_DLGRC IN ({DiligencesDesPlisDemat})", 200),
            new("exercices des diligences de ces recommandes", "EXERCICE", $"EXRCC_ID_DLGRC IN ({DiligencesDesPlisDemat})", 200),
        ],
    };

    private static string Bilan(BilanRepriseCourriels b)
        => $"{b.Modeles} modele(s), {b.Listes} liste(s) de diffusion, {b.ListesParDefaut} liste(s) par defaut";

    /// <summary>
    /// L'etape 5 : les modeles de courriel de la copie V2 <paramref name="copie"/> (EMAIL_MODEL, LISTE_DISTRIBUTION_MAIL,
    /// EMAIL_MODEL_LISTE_DISTRIB_DEFAUT) repris dans la base V3 <paramref name="baseV3"/> par la reprise du socle
    /// (<see cref="RepriseCourriels.ReprendreAsync"/>), puis compares ligne par ligne (<see cref="RepriseCourriels.ComparerAsync"/>, CA01) : un
    /// ecart leve. Rend null sans rien ecrire si la copie n'a aucun modele, ou si <paramref name="seulementSiAbsents"/> et que la base V3 a
    /// deja un modele de la copie (deja repris : un jeu n'est repris qu'une fois). La reprise remplace les trois tables de la V3 ; un modele
    /// cree dans la V3 (type absent de la copie) est remis apres elle, sans ses listes. Rien d'autre n'est touche : ni les comptes, ni les
    /// preferences des agents (soc.Compte et suivantes).
    /// fix-ok: cause mesuree le 28/11/2026 -- le serveur de dev (port 5080, base rigv3_rep_RIGDEV_v3_20261124_072234) rendait pour
    /// /socle/greffes/3801/modeles-courriel le seul modele « CAPTURE_LOT14 » cree par une capture, aucun des 41 de RIG_DEV.dbo.EMAIL_MODEL :
    /// RepriseCourriels.ReprendreAsync n'avait qu'un appelant, tests/SocleCourrielsCheck/Program.cs:234.
    /// </summary>
    public static async Task<BilanRepriseCourriels?> ReprendreCourrielsAsync(string copie, string baseV3, bool seulementSiAbsents, CancellationToken ct)
    {
        BaseJetable.ExigerServeurLocal(copie);
        BaseJetable.ExigerServeurLocal(baseV3);
        await using var v2 = new SqlConnection(copie);
        await using var v3 = new SqlConnection(baseV3);
        await v2.OpenAsync(ct);
        await v3.OpenAsync(ct);

        // La copie se LIT (un SELECT seul) ; une copie sans la table n'a aucun modele.
        var typesV2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT EMAILMOD_TYPE FROM dbo.EMAIL_MODEL WHERE OBJECT_ID('dbo.EMAIL_MODEL') IS NOT NULL", v2))
        {
            try
            {
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) typesV2.Add(r.GetString(0).Trim());
            }
            catch (SqlException e) when (e.Number == 208) { }   // Invalid object name : la copie n'a pas EMAIL_MODEL
        }
        if (typesV2.Count == 0) return null;

        var typesV3 = new List<string>();
        await using (var cmd = new SqlCommand("SELECT Type FROM soc.ModeleMessage", v3))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) typesV3.Add(r.GetString(0));
        if (seulementSiAbsents && typesV3.Any(typesV2.Contains)) return null;

        // Les modeles crees dans la V3 (absents de la copie) : lus EN MEMOIRE avant la reprise, qui remplace la table, puis remis aussitot
        // apres elle, avant tout controle (un ecart leve ensuite ne les perd pas).
        // fix-ok: cause mesuree le 28/11/2026 -- une table temporaire « SELECT * INTO #ModelesV3 … WHERE Type IN (@t0) » creee par une
        // commande PARAMETREE vit dans le sp_executesql de cette commande : la remise rendait « Invalid object name '#ModelesV3' » APRES la
        // reprise validee, et le modele CAPTURE_LOT14 de la base de dev (cree par une capture du lot 14) a ete perdu.
        var propres = typesV3.Where(t => !typesV2.Contains(t)).ToArray();
        var gardes = new System.Data.DataTable();
        if (propres.Length > 0)
        {
            await using var garde = new SqlCommand(
                $"SELECT * FROM soc.ModeleMessage WHERE Type IN ({string.Join(", ", propres.Select((_, i) => $"@t{i}"))})", v3);
            garde.Parameters.AddRange(propres.Select((t, i) => new SqlParameter($"@t{i}", t)).ToArray());
            await using var r = await garde.ExecuteReaderAsync(ct);
            gardes.Load(r);
        }
        var bilan = await RepriseCourriels.ReprendreAsync(v2, v3, ct);
        if (gardes.Rows.Count > 0)
        {
            using var remise = new SqlBulkCopy(v3, SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.CheckConstraints, null)
            {
                DestinationTableName = "soc.ModeleMessage",
            };
            foreach (System.Data.DataColumn c in gardes.Columns) remise.ColumnMappings.Add(c.ColumnName, c.ColumnName);
            await remise.WriteToServerAsync(gardes, ct);
        }
        // Le controle de la reprise (CA01) : les modeles remis, absents de la copie par definition, n'y sont pas des ecarts.
        var ecarts = (await RepriseCourriels.ComparerAsync(v2, v3, ct))
            .Where(e => !(e.Table == "EMAIL_MODEL" && e.Colonne == "(ligne)" && propres.Contains(e.Cle, StringComparer.OrdinalIgnoreCase))).ToList();
        if (ecarts.Count > 0)
            throw new InvalidOperationException($"modeles de courriel : {ecarts.Count} ecart(s) entre la copie et la base V3 apres leur reprise, dont " +
                                                string.Join(" ; ", ecarts.Take(3).Select(e => $"{e.Table} {e.Cle} {e.Colonne} : « {e.ValeurV2} » / « {e.ValeurV3} »")));
        return bilan;
    }

    /// <summary>Les tables V2 que lisent les reprises du transfert (IRepriseTransfert : comptes et droits, reglages,
    /// compteurs), trouvees comme le transfert les trouve : une reprise ajoutee y entre seule.</summary>
    public static IReadOnlyCollection<string> TablesDuSocle()
        => [.. ReglesTransfert.Decouvrir().Reprises.SelectMany(r => r.Regles).Select(r => r.Table).Distinct(StringComparer.OrdinalIgnoreCase)];

    public static DonneesDev? Lire(string fichier)
        => File.Exists(fichier) ? JsonSerializer.Deserialize<DonneesDev>(File.ReadAllText(fichier), DonneesDev.Json) : null;

    /// <summary>La premiere des trois bases du jeu qui n'existe pas sur le serveur des bancs ; null si les trois sont la.</summary>
    private static async Task<string?> BaseManquanteAsync(string serveur, DonneesDev d, CancellationToken ct)
    {
        await using var cn = new SqlConnection(new SqlConnectionStringBuilder(serveur) { InitialCatalog = "master" }.ConnectionString);
        await cn.OpenAsync(ct);
        foreach (var nom in new[] { d.Copie, d.BaseV3, d.Commune })
        {
            await using var cmd = new SqlCommand("SELECT DB_ID(@n);", cn);
            cmd.Parameters.AddWithValue("@n", nom);
            if (await cmd.ExecuteScalarAsync(ct) is null or DBNull) return nom;
        }
        return null;
    }

    /// <summary>Seules les bases de repetition se suppriment ici (comme la commande « supprimer »).</summary>
    private static bool EstBaseDeRepetition(string nom)
        => nom.StartsWith("rigv3_rep_", StringComparison.OrdinalIgnoreCase) && EstNomSimple(nom);
}
