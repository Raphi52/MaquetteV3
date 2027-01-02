using System.Diagnostics;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;

namespace RigV3.Temoins;

/// <summary>Un arret explique : le message est pour la personne qui lance, sans pile.</summary>
public sealed class ErreurTemoins(string message) : Exception(message);

/// <summary>
/// LA BASE FIGEE : les sauvegardes de trois bases du SQL Server Docker de ce poste (la copie V2 que l'import lit, la base V3, la base
/// commune) et l'agent qui les lit. Aucun fil ne les connait ni ne les ecrit ; chaque passage en restaure SES copies, puis les supprime.
/// </summary>
/// <param name="Commit">Le code de reference dont les migrations et l'import ont prepare la base V3.</param>
/// <param name="NomCopie">Le nom qu'avait la copie V2 (imp.Import le garde : l'import refuse une autre base V2).</param>
public sealed record JeuFige(string Id, DateTime FigeLe, string Commit, string Greffe, string NomGreffe, string Compte, string NomCopie,
                             string SauvegardeCopie, string SauvegardeV3, string SauvegardeCommune)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Hors du depot : les reponses portent des noms de personnes. RIGV3_TEMOINS = un autre dossier.</summary>
    public static string Dossier => Environment.GetEnvironmentVariable("RIGV3_TEMOINS") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "temoins");

    private static string Fichier => Path.Combine(Dossier, "jeu.json");

    public static JeuFige Lire() => File.Exists(Fichier)
        ? JsonSerializer.Deserialize<JeuFige>(File.ReadAllText(Fichier), Json)!
        : throw new ErreurTemoins($"Aucune base figee sur ce poste ({Fichier}). La preparer (36 minutes, une seule fois) : " +
                                  "dotnet run --project Outils\\Temoins\\RigV3.Temoins.csproj -- figer");

    public void Ecrire()
    {
        Directory.CreateDirectory(Dossier);
        File.WriteAllText(Fichier, JsonSerializer.Serialize(this, Json));
    }
}

/// <summary>Les trois bases d'UN passage, restaurees du jeu fige sous un nom a elles, supprimees a la fin. Leur nom est celui d'une base
/// jetable (BaseJetable.NomDeReste) : un passage coupe laisse des restes que le banc suivant supprime apres 24 h.</summary>
public sealed class BasesDuPassage : IAsyncDisposable
{
    public string Copie { get; }
    public string V3 { get; }
    public string Commune { get; }
    public string ConnexionCopie => Connexion(Copie);
    public string ConnexionV3 => Connexion(V3);
    public string ConnexionCommune => Connexion(Commune);

    /// <summary>La date que le catalogue exige (SOC-007 CA06), la meme a chaque passage et loin de l'heure d'un appel : une date du jour ferait
    /// differer deux passages (mesure le 21/12/2026).</summary>
    private static readonly DateTime ModificationFixe = new(2026, 1, 1);

    private BasesDuPassage()
    {
        string Nom(string role) => $"{BaseJetable.Prefixe}Temoins{role}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}";
        (Copie, V3, Commune) = (Nom("V2"), Nom("V3"), Nom("Commune"));
    }

    public static string Connexion(string nom) => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = nom }.ConnectionString;

    public static async Task<BasesDuPassage> RestaurerAsync(JeuFige jeu, Action<string> noter, CancellationToken ct = default)
    {
        var bases = new BasesDuPassage();
        try
        {
            var chrono = Stopwatch.StartNew();
            await Task.WhenAll(Sauvegardes.RestaurerAsync(jeu.SauvegardeCopie, bases.Copie, ct),
                               Sauvegardes.RestaurerAsync(jeu.SauvegardeV3, bases.V3, ct),
                               Sauvegardes.RestaurerAsync(jeu.SauvegardeCommune, bases.Commune, ct));
            // Le catalogue commun et le journal d'import nomment les bases du jeu : sans cela le serveur ouvrirait une base partagee.
            await ExecuterAsync(bases.ConnexionCommune, "UPDATE soc.Greffe SET Nom = @nom, BaseV2 = @copie, BaseV3 = @v3, Serveur = @serveur, ModifiePar = N'RigV3.Temoins', ModifieLe = @le WHERE CodeGreffe = @greffe;", ct,
                ("@nom", jeu.NomGreffe), ("@le", ModificationFixe), ("@copie", bases.Copie), ("@v3", bases.V3), ("@serveur", new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource), ("@greffe", jeu.Greffe));
            await ExecuterAsync(bases.ConnexionV3, "UPDATE imp.Import SET BaseV2 = @copie WHERE BaseV2 = @avant;", ct, ("@copie", bases.Copie), ("@avant", jeu.NomCopie));
            // La base figee est une copie REDUITE : une immatriculation exterieure, un creancier ou une entree de leur repertoire (lot 28), y cite une adresse restee sur RIG_DEV (aucune cle en V2 : le code qui l'a preparee ne
            // la suivait pas ; RIG_DEV n'en a aucune sans adresse, mesure le 24/12/2026). Une adresse vide la remplace, pour l'ancien code comme pour le nouveau : l'import refuserait
            // sinon la ligne entiere (rcs.ImmatriculationExterieure).
            await ExecuterAsync(bases.ConnexionCopie, """
                SET IDENTITY_INSERT dbo.ADRESSE_BASE ON;
                INSERT dbo.ADRESSE_BASE (ADRBS_ID_ADRBS, ADRBS_ETAT_INFO) SELECT h.IdAdresse, '1' FROM (SELECT HRRSS_ID_ADRBS FROM dbo.HORS_RESSORT UNION SELECT CREND_ID_ADRBS FROM dbo.CREANCIER UNION SELECT CRRPR_ID_ADRBS FROM dbo.CREANCIER_REPERTO
                    UNION SELECT BDCRCX_ID_ADRBS_EC FROM dbo.BODACC_RCS_XML) AS h (IdAdresse)
                WHERE h.IdAdresse IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.ADRESSE_BASE AS a WHERE a.ADRBS_ID_ADRBS = h.IdAdresse);
                SET IDENTITY_INSERT dbo.ADRESSE_BASE OFF;
                """, ct);
            // Meme cause : une inscription y cite un registre scelle reste sur RIG_DEV (rcs.InscriptionRegistre.IdRegistreAuthentique est une cle depuis RCS-012). Un registre sans dates,
            // que rien ne montre ni ne continue, le remplace (RIG v2 veut une ligne d'edition differente par registre : une ligne sans contenu ni demande, au numero
            // negatif ; rcs.RegistreAuthentique.IdLigneEdition est une cle depuis EDI-044, lot 34).
            await ExecuterAsync(bases.ConnexionCopie, """
                ALTER TABLE dbo.REGISTRE_AUTHENTIQUE NOCHECK CONSTRAINT ALL;
                SET IDENTITY_INSERT dbo.REGISTRE_AUTHENTIQUE ON;
                INSERT dbo.REGISTRE_AUTHENTIQUE (RGAUT_ID_RGAUT, RGAUT_ID_LGEDT, RGAUT_TYPE_REGISTRE, RGAUT_ETAT_REGISTRE, RGAUT_NUM_REGISTRE)
                SELECT DISTINCT i.INSRC_ID_RGAUT, -i.INSRC_ID_RGAUT, 'F', '1', CONCAT('X', i.INSRC_ID_RGAUT) FROM dbo.INSCRIPTION_RCS AS i
                WHERE i.INSRC_ID_RGAUT IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.REGISTRE_AUTHENTIQUE AS r WHERE r.RGAUT_ID_RGAUT = i.INSRC_ID_RGAUT);
                SET IDENTITY_INSERT dbo.REGISTRE_AUTHENTIQUE OFF;
                SET IDENTITY_INSERT dbo.LIGNE_EDITION ON;
                INSERT dbo.LIGNE_EDITION (LGEDT_ID_LGEDT, LGEDT_CODE_MODELE_DOC, LGEDT_TRANSMISSION, LGEDT_NUM_ORDRE, LGEDT_NOMBRE)
                SELECT r.RGAUT_ID_LGEDT, 'HORS_COPIE', '', 0, 0 FROM dbo.REGISTRE_AUTHENTIQUE AS r WHERE r.RGAUT_ID_LGEDT < 0;
                SET IDENTITY_INSERT dbo.LIGNE_EDITION OFF;
                """, ct);
            // Meme cause (lot 22 du plan-ed72ac5b) : 148 des 223 preventions y citent un dossier du registre et 138 une entreprise restes sur RIG_DEV, ou aucune n'en manque (2 338 preventions, mesure le
            // 31/12/2026). pcol.Prevention en fait des cles : le dossier absent est retire du lien (rien a montrer, comme avant), l'entreprise absente devient une fiche sans contenu.
            await ExecuterAsync(bases.ConnexionCopie, """
                UPDATE p SET PREVE_ID_DSRCS = NULL FROM dbo.PREVENTION AS p
                WHERE p.PREVE_ID_DSRCS IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.DOSSIER_RCS AS d WHERE d.DSSRC_ID_DSRCS = p.PREVE_ID_DSRCS);
                SET IDENTITY_INSERT dbo.ENTREPRISE ON;
                INSERT dbo.ENTREPRISE (ENTRP_ID_RPRTR, ENTRP_CIVILITE, ENTRP_DESIGNATION, ENTRP_COMPLEMENT_DESIGN, ENTRP_ETAT_INFO)
                SELECT DISTINCT p.PREVE_ID_RPRTR, 'PM', 'ENTREPRISE HORS DE LA COPIE', '', '1' FROM dbo.PREVENTION AS p
                WHERE p.PREVE_ID_RPRTR IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.ENTREPRISE AS e WHERE e.ENTRP_ID_RPRTR = p.PREVE_ID_RPRTR);
                SET IDENTITY_INSERT dbo.ENTREPRISE OFF;
                """, ct);
            // Meme cause (lot 7) : une facture y cite un client, une ligne de memoire du Tresor une decision et une lettre de reclamation une facture restes sur RIG_DEV, ou aucun n'en manque
            // (mesure le 31/12/2026). La V3 en fait des cles (fac.Facture, fac.LigneDemandeTresor, fac.FraisAFacturer) : le client absent (obligatoire) devient une fiche
            // sans contenu, les deux autres liens sont retires (rien a montrer, comme avant).
            await ExecuterAsync(bases.ConnexionCopie, """
                SET IDENTITY_INSERT dbo.CLIENT ON;
                INSERT dbo.CLIENT (CLIEN_ID_CLIEN, CLIEN_TYPE, CLIEN_STATUT, CLIEN_CIVILITE, CLIEN_NOM)
                SELECT DISTINCT f.FACTU_ID_CLIEN, 'D', 'A', 'PM', 'CLIENT HORS DE LA COPIE' FROM dbo.FACTURE AS f
                WHERE NOT EXISTS (SELECT 1 FROM dbo.CLIENT AS c WHERE c.CLIEN_ID_CLIEN = f.FACTU_ID_CLIEN);
                SET IDENTITY_INSERT dbo.CLIENT OFF;
                UPDATE l SET OTJLI_ID_DCJDC = NULL FROM dbo.OTIJ_LIGNE AS l
                WHERE l.OTJLI_ID_DCJDC IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.DECISION_JUDICIAIRE AS d WHERE d.DCJDC_ID_DCJDC = l.OTJLI_ID_DCJDC);
                UPDATE r SET RRAFA_NUMERO_FACTURE = NULL FROM dbo.RECLAMATION_REFUS_A_FACTURER AS r
                WHERE r.RRAFA_NUMERO_FACTURE IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.FACTURE AS f WHERE f.FACTU_NUMERO_FACTURE = r.RRAFA_NUMERO_FACTURE);
                """, ct);
            // Meme cause (lot 24) : une annonce de journal y cite un bordereau reste sur RIG_DEV, ou aucun n'en manque (mesure le 01/01/2027). La V3 en fait une cle (edi.Annonce) : le lien est
            // retire (rien a montrer, comme avant), le numero du bordereau reste sur l'annonce.
            await ExecuterAsync(bases.ConnexionCopie, """
                UPDATE p SET PBLCT_ID_BRDRJ = NULL FROM dbo.PUBLICITE AS p
                WHERE p.PBLCT_ID_BRDRJ IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.BORDEREAU_JAL AS b WHERE b.BRDRJ_ID_BRDRJ = p.PBLCT_ID_BRDRJ);
                """, ct);
            // Meme cause (lot 33) : un depot dematerialise y cite une demande, un dossier, une instance ou une audience restes sur RIG_DEV (433 depots, 83 renvois, 81 avocats, mesure le 01/01/2027).
            // edi.DepotDemat, edi.DemandeRenvoi et edi.StructureAvocat en font des cles : le lien est retire. La suite d'un renvoi absent, et le renvoi dont le depot est absent,
            // n'ont plus rien a quoi se rattacher : ils quittent la copie du passage.
            await ExecuterAsync(bases.ConnexionCopie, """
                UPDATE x SET DMTDAS_ID_DMND_PJ = NULL FROM dbo.DEMAT_DAS AS x WHERE x.DMTDAS_ID_DMND_PJ IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.DEMANDE AS v WHERE v.DMND_ID_DMND = x.DMTDAS_ID_DMND_PJ);
                UPDATE x SET DMTLCF_ID_DSRCS = NULL FROM dbo.DEMAT_LIASSE_CFE AS x WHERE x.DMTLCF_ID_DSRCS IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.DOSSIER_RCS AS v WHERE v.DSSRC_ID_DSRCS = x.DMTLCF_ID_DSRCS);
                UPDATE x SET DMTRSM_ID_DMND = NULL FROM dbo.DEMAT_RSM AS x WHERE x.DMTRSM_ID_DMND IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.DEMANDE AS v WHERE v.DMND_ID_DMND = x.DMTRSM_ID_DMND);
                UPDATE x SET RAPTU_ID_AUDNC = NULL FROM dbo.DEMAT_RAPTURE AS x WHERE x.RAPTU_ID_AUDNC IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.AUDIENCE_CABINET AS v WHERE v.AUDNC_ID_ADNC = x.RAPTU_ID_AUDNC);
                UPDATE x SET RAPTU_ID_INSTN = NULL FROM dbo.DEMAT_RAPTURE AS x WHERE x.RAPTU_ID_INSTN IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.INSTANCE AS v WHERE v.INSTN_ID_INSTN = x.RAPTU_ID_INSTN);
                UPDATE x SET WDMND_ID_INSTN = NULL FROM dbo.WEB_DEMANDE AS x WHERE x.WDMND_ID_INSTN IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.INSTANCE AS v WHERE v.INSTN_ID_INSTN = x.WDMND_ID_INSTN);
                UPDATE x SET RPJCR_ID_AUDIENCE_CHOISIE = NULL FROM dbo.DEMAT_RPJC_REN AS x WHERE x.RPJCR_ID_AUDIENCE_CHOISIE IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.AUDIENCE_CABINET AS v WHERE v.AUDNC_ID_ADNC = x.RPJCR_ID_AUDIENCE_CHOISIE);
                UPDATE x SET CNBFC_ID_RPJCI = NULL FROM dbo.CNBF_CORRESP_STRUCTURE AS x WHERE x.CNBFC_ID_RPJCI IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.DEMAT_RPJC_INS AS v WHERE v.RPJCI_ID_RPJCI = x.CNBFC_ID_RPJCI);
                DELETE x FROM dbo.DEMAT_RPJC_REN_HISTO AS x WHERE NOT EXISTS (SELECT 1 FROM dbo.DEMAT_RPJC_REN AS v WHERE v.RPJCR_ID_RPJCR = x.RPJCRH_ID_RPJCR);
                DELETE x FROM dbo.DEMAT_TRIBUNAL_DIGITAL_REN AS x WHERE NOT EXISTS (SELECT 1 FROM dbo.DEMAT_TRIBUNAL_DIGITAL_CREFO AS v WHERE v.DTDCREFO_ID_DTDREN = x.DTDREN_ID_DTDREN);
                """, ct);
            // L'agent des temoins lit TOUT : la fonction « Commandes web », nee dans la V3, n'est donnee a personne dans une base transferee, et
            // ses routes n'ouvrent qu'a un agent DU greffe (AdressesCommandesWeb.AutoriseAsync). Dans la copie du passage seulement.
            await ExecuterAsync(bases.ConnexionV3, """
                UPDATE soc.Compte SET CodeGreffe = @greffe WHERE CompteWindows = @compte;
                IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'PROC_COMMANDES_WEB') INSERT soc.Fonction (Code, Libelle, TypeV2) VALUES ('PROC_COMMANDES_WEB', 'Commandes web', 'V3');
                INSERT soc.CompteFonction (IdCompte, Fonction, Origine, Detail) SELECT c.Id, f.Code, 'ancien', 'agent des temoins' FROM soc.Compte c CROSS JOIN soc.Fonction f
                WHERE c.CompteWindows = @compte AND NOT EXISTS (SELECT 1 FROM soc.CompteFonction x WHERE x.IdCompte = c.Id AND x.Fonction = f.Code);
                """, ct, ("@greffe", jeu.Greffe), ("@compte", jeu.Compte));
            await using var cn = new SqlConnection(bases.ConnexionCommune);
            await cn.OpenAsync(ct);
            await using var cmd = new SqlCommand("SELECT COUNT(*) FROM soc.Greffe WHERE BaseV3 <> @v3 OR BaseV2 <> @copie;", cn);
            cmd.Parameters.AddWithValue("@v3", bases.V3);
            cmd.Parameters.AddWithValue("@copie", bases.Copie);
            if ((int)(await cmd.ExecuteScalarAsync(ct))! != 0)
                throw new ErreurTemoins("Le catalogue de la base figee nomme une base qui n'est pas celle du passage : rien n'est appele.");
            noter($"base figee du {jeu.FigeLe:dd/MM/yyyy HH:mm} restauree en {chrono.Elapsed.TotalSeconds:0} s ({bases.V3})");
            return bases;
        }
        catch (InvalidOperationException e)
        {
            await bases.DisposeAsync();
            throw new ErreurTemoins($"{e.Message} : refaire la base figee (figer).");
        }
        catch (SqlException e)
        {
            // Le serveur ne repond pas : rien a supprimer non plus. Des bases restees sont prises par le banc suivant (BaseJetable, apres 24 h).
            try { await bases.DisposeAsync(); } catch (SqlException) { }
            throw new ErreurTemoins($"Le SQL Server Docker de ce poste refuse la base du passage ({e.Message}) : demarre ? (docker compose up -d)");
        }
        catch { await bases.DisposeAsync(); throw; }
    }

    internal static async Task ExecuterAsync(string connexion, string sql, CancellationToken ct, params (string Nom, object Valeur)[] parametres)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await using var master = new SqlConnection(Connexion("master"));
        await master.OpenAsync();
        foreach (var nom in new[] { Commune, V3, Copie }) await BaseJetable.SupprimerAvecInstantanesAsync(master, nom);
    }
}
