using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Editions;

namespace SoclePassageCheck;

/// <summary>
/// LES ENTREES QUE CE POSTE N'A PAS, FABRIQUEES (lot 8 du plan-30d57fd7) : une base commune de RIG v2 (COMMUN_RIG), une base VidiGED et le fichier de son support, les
/// gabarits REDA et les modeles d'edition en lot d'un greffe. Chacune se branche par le reglage que l'exploitant posera : le jour ou les vraies sont la, seule la valeur
/// du reglage change. Les parametres et les documents sont inventes ; les noms de table et de colonne sont ceux de RIG v2 (migrations REC-001, REC-013, REC-016 ;
/// VidiGedReadOnly.cs:57-111).
/// </summary>
internal sealed class EntreesFabriquees(string dossier)
{
    public static readonly Guid Ordonnance = Guid.Parse("8A550000-0000-4000-8000-000000000001");
    public static readonly Guid Requete = Guid.Parse("8A550000-0000-4000-8000-000000000002");
    /// <summary>Une piece que RIG v2 pointe et que VidiGED n'a plus.</summary>
    public static readonly Guid Perdue = Guid.Parse("8A550000-0000-4000-8000-000000000003");

    public static readonly IReadOnlyDictionary<Guid, byte[]> Documents = new Dictionary<Guid, byte[]>
    {
        [Ordonnance] = Encoding.UTF8.GetBytes("%PDF-1.4 ordonnance d'essai " + new string('o', 5000)),
        [Requete] = Encoding.UTF8.GetBytes("%PDF-1.4 requete d'essai " + new string('r', 9000)),
    };

    public string Reda { get; } = Path.Combine(dossier, "reda");
    public string LotUn { get; } = Path.Combine(dossier, "maquettes");
    /// <summary>Le fichier du support, a l'endroit ou la copie le met ; VidiGED, lui, ecrit <see cref="SupportEcrit"/>.</summary>
    public string Support { get; } = Path.Combine(dossier, "vidiged", "cd1.bin");
    public const string SupportEcrit = @"\\serveur-de-rig-v2\vidiged";
    public string OptionSupports => $"{SupportEcrit}=>{Path.GetDirectoryName(Support)}";

    /// <param name="v3">Une base V3 a jour : la base commune prend les colonnes de son schema commun, qui sont celles de COMMUN_RIG.</param>
    public async Task PoserAsync(BaseJetable commun, BaseJetable vidiged, BaseJetable v3, IEnumerable<string> greffes)
    {
        Directory.CreateDirectory(Reda);
        Directory.CreateDirectory(LotUn);
        Directory.CreateDirectory(Path.GetDirectoryName(Support)!);
        foreach (var type in GabaritsReda.Types)
            foreach (var partie in new[] { "Entete", "Fin" })
                await File.WriteAllTextAsync(Path.Combine(Reda, GabaritsReda.NomFichier(partie, type)), $"gabarit d'essai {partie} {type}");
        foreach (var code in ModelesLotUn.Processus.Keys.Take(3))
            await File.WriteAllTextAsync(Path.Combine(LotUn, code + ".ht2"), $"<html><body>modele d'essai {code}</body></html>");

        // VidiGED : un document va de OFFSET + 71 sur LONGUEUR - 1 octets.
        await ExecuterAsync(vidiged.Connexion, """
            CREATE TABLE dbo.CD (ID_CD int NOT NULL PRIMARY KEY, CHEMIN varchar(260) NOT NULL);
            CREATE TABLE dbo.CODE_FORMAT_DOCUMENT (CODE_FORMAT_DOCUMENT varchar(10) NOT NULL PRIMARY KEY, EXTENSION varchar(10) NOT NULL);
            CREATE TABLE dbo.[DOCUMENT] (ID_DOC int NOT NULL PRIMARY KEY, GUID varchar(40) NOT NULL, NOM_DOC_SOURCE varchar(260) NULL, DATE_SUPPRESSION datetime NULL);
            CREATE TABLE dbo.FORMAT_DOCUMENT (ID_DOC int NOT NULL, ID_CD int NOT NULL, CODE_FORMAT_DOCUMENT varchar(10) NOT NULL, COMPRESSION bit NOT NULL, OFFSET int NOT NULL, LONGUEUR int NOT NULL);
            INSERT INTO dbo.CODE_FORMAT_DOCUMENT VALUES ('PDF', '.pdf');
            """);
        await ExecuterAsync(vidiged.Connexion, "INSERT INTO dbo.CD VALUES (1, @c)", ("@c", SupportEcrit + @"\cd1.bin"));
        await using (var bin = File.Create(Support))
        {
            bin.Write(new byte[71]);
            var id = 0;
            foreach (var (guid, octets) in Documents)
            {
                await ExecuterAsync(vidiged.Connexion, "INSERT INTO dbo.[DOCUMENT] VALUES (@id, @g, 'piece.pdf', NULL); INSERT INTO dbo.FORMAT_DOCUMENT VALUES (@id, 1, 'PDF', 0, @o, @l);",
                    ("@id", ++id), ("@g", guid.ToString("D")), ("@o", (int)bin.Position - 71), ("@l", octets.Length + 1));
                bin.Write(octets);
                bin.WriteByte(0);
            }
        }

        // La base commune : ses tables, vides, sauf les deux dont le passage ne se passe pas.
        foreach (var t in RepriseCommune.Tables)
            await ExecuterAsync(commun.Connexion, $"SELECT TOP (0) * INTO dbo.[{t.Nom}] FROM [{v3.Nom}].commun.[{t.Nom}];");
        // Les deux mots de passe du catalogue ne vivent que dans RIG v2 (migration SOC-118) : la copie de la table de la V3 ne les a pas.
        await ExecuterAsync(commun.Connexion, "ALTER TABLE dbo.VIDIGED_BASE ADD VIDB_PWD_BD varchar(40) NOT NULL, VIDB_PWD_DIRECT varchar(40) NULL;");
        await ExecuterAsync(commun.Connexion, "INSERT INTO dbo.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_INT) VALUES (@d, 48), (@v, 7); INSERT INTO dbo.RIG_PARAMETRE (PARAM_NOM, PARAM_VALEUR_BOOL) VALUES (@i, 0);",
            ("@d", RetoursLrar.ParametreDelai), ("@v", DepotsInpi.ParametreVersement), ("@i", RetoursLrar.ParametreIgnorer));
        var b = new SqlConnectionStringBuilder(vidiged.Connexion);
        foreach (var g in greffes)
            await ExecuterAsync(commun.Connexion, """
                INSERT INTO dbo.VIDIGED_BASE (VIDB_CODE_GREFFE, VIDB_NOM, VIDB_NOMBASE_BD, VIDB_SERVEUR_BD, VIDB_USER_BD, VIDB_PWD_BD, VIDB_WRITABLE, VIDB_USER_DIRECT, VIDB_PWD_DIRECT, VIDB_REPLIQUEE)
                VALUES (@g, 'JUDICIAIRE', @b, @s, @u, @p, 0, @u, @p, 0);
                """, ("@g", g), ("@b", b.InitialCatalog), ("@s", b.DataSource), ("@u", b.UserID), ("@p", Chiffrer(b.Password)));
    }

    /// <summary>L'inverse de RigStringTools.RigDecrypter : le mot de passe du serveur du banc, ecrit comme RIG v2 l'ecrit.</summary>
    private static string Chiffrer(string s) => string.Concat(s.Select((c, i) => ((int)(c ^ "Az5y2b9u3j4q4z1d54f5"[i % 20])).ToString("X2")));

    private static async Task ExecuterAsync(string chaine, string sql, params (string Nom, object Valeur)[] parametres)
    {
        await using var cn = new SqlConnection(chaine);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync();
    }
}
