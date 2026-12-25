using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Base;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// LES FLUX REÇUS, SUR DES FICHIERS FABRIQUÉS (lot 6 du plan-30d57fd7) : toujours joués, sans les vraies données. Chaque refus a son jumeau accepté. Aucun nom réel.
internal static partial class BancDemat
{
    /// <summary>« --recus-fabriques » : inscriptions en masse, archivage en GED, chiffres clés, et les trois échanges éteints par défaut.</summary>
    public static async Task RecusFabriquesAsync(string racine, Action<bool, string> exiger)
    {
        await using var commune = await BaseJetable.CreerAsync("RecusEdi");
        await using var greffe = await BaseJetable.CreerAsync("RecusGreffe");
        var (cxEdi, cn) = (commune.Connexion, greffe.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        await Jouer(cn, """
            IF SCHEMA_ID('v2') IS NULL EXEC('CREATE SCHEMA v2');
            CREATE TABLE v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR varchar(3), R_TYPEINSCRI_PARIS varchar(20));
            INSERT INTO v2.TYPE_INSCRIPTION VALUES ('C', '08'), ('S', '01');
            CREATE TABLE v2.EDI_IM_CREANCIER (IMCRN_ID_IMCRN int IDENTITY, IMCRN_ID_ADRBS int, IMCRN_NUMERO_EDI varchar(8), IMCRN_CIVILITE varchar(8), IMCRN_NOM varchar(128), IMCRN_ABREGE varchar(16), IMCRN_GROUPE_APPARTENANCE varchar(100),
                IMCRN_DATE_DERNIERE_MODIFICATION datetime, IMCRN_SUITE_ADRESSE varchar(128));
            CREATE TABLE v2.EDI_IM_LOT (IMLOT_ID_IMLOT int IDENTITY, IMLOT_NUMERO_EDI varchar(16), IMLOT_ID_IMCRN int, IMLOT_ETAT_TRAITEMENT varchar(1), IMLOT_DATE_ARRIVEE datetime, IMLOT_ID_TRANSMISSION_ARRIVE int);
            CREATE TABLE v2.EDI_IM_INSCRIPTION (IMINS_ID_IMINS int IDENTITY, IMINS_ID_IMLOT int, IMINS_NUMERO_EDI varchar(15), IMINS_ETAT_TRAITEMENT varchar(1), IMINS_TYPE_INSCRIPTION varchar(3), IMINS_DATE_EXPIRATION datetime,
                IMINS_DESCRIPTION_BIEN varchar(2000), IMINS_MONTANT_TOTAL decimal(18, 2), IMINS_MONNAIE varchar(3), IMINS_REFERENCE_CONTRAT varchar(32), IMINS_TEXTE_COMMENTAIRE varchar(2000), IMINS_COMMENTAIRE_PUBLIABLE bit);
            CREATE TABLE v2.EDI_IM_ORIGINE (IMORI_ID_IMORI int IDENTITY, IMORI_ID_IMINS int, IMORI_ID_ADRBS int, IMORI_CIVILITE varchar(8), IMORI_DESIGNATION varchar(128), IMORI_PATRONYME varchar(70), IMORI_PRENOMS varchar(64),
                IMORI_DENOMINATION varchar(128), IMORI_NUM_SIREN varchar(9), IMORI_DATE_EXPIRATION datetime, IMORI_DESCRIPTION_BIEN varchar(2000), IMORI_MONTANT_TOTAL decimal(18, 2), IMORI_MONNAIE varchar(3));
            CREATE TABLE v2.EDI_IM_DEBITEUR (IMDEB_ID_IMDEB int IDENTITY, IMDEB_ID_IMINS int, IMDEB_ID_ADRBS int, IMDEB_CIVILITE varchar(8), IMDEB_DESIGNATION varchar(128), IMDEB_PATRONYME varchar(70), IMDEB_PRENOMS varchar(64),
                IMDEB_DENOMINATION varchar(128), IMDEB_NUM_SIREN varchar(9), IMDEB_NUM_ORDRE smallint, IMDEB_NUMERO_EDI varchar(8), IMDEB_FORME_JURIDIQUE_UTI varchar(10), IMDEB_LIBELLE_FORME_JURI varchar(92), IMDEB_ACTIVITE varchar(64));
            CREATE TABLE v2.INSCRIPTION_PARAMETRE (INEDTP_PARAM_NOM varchar(50), INEDTP_TYPE_INSCRIPTION varchar(10), INEDTP_PARAM_VALEUR varchar(200), INEDTP_PARAM_DATE_ACTIVATION datetime);
            INSERT INTO v2.INSCRIPTION_PARAMETRE VALUES ('EtatBienConDescription', NULL, '1', '20200101');
            ALTER TABLE rcs.Adresse NOCHECK CONSTRAINT ALL;
            DELETE FROM edi.EquivalenceCode;
            INSERT INTO edi.EquivalenceCode (Partenaire, Liste, CodeGreffe, CodePartenaire) VALUES ('InscriptionsRecues', 'ref.TypeVoie', 'AV', 'AVEN'), ('InscriptionsRecues', 'ref.FormeJuridique', '5499', 'SARL');
            """);
        await using var edi = new SqlConnection(cxEdi);
        await edi.OpenAsync();
        await using var bg = new SqlConnection(cn);
        await bg.OpenAsync();
        await InscriptionsFabriqueesAsync(cn, cxEdi, edi, bg, exiger);
        await ChiffresFabriquesAsync(cxEdi, cn, edi, bg, exiger);
        await ArchivageFabriqueAsync(cn, bg, exiger);
        await GelAvoirsAsync(cxEdi, edi, exiger);
        await EteintsAsync(cxEdi, cn, exiger);
    }

    private static string Fixe(string code, ChampFixe[] champs, params (string Nom, string Valeur)[] valeurs)
    {
        var ligne = new string(' ', 2560).ToCharArray();
        code.CopyTo(0, ligne, 0, 2);
        foreach (var (nom, v) in valeurs)
        {
            var c = champs.Single(x => x.Nom == nom);
            (c.SansZeros ? v.PadLeft(c.Longueur, '0') : v.PadRight(c.Longueur)).CopyTo(0, ligne, c.Debut, c.Longueur);
        }
        return new string(ligne);
    }

    private static async Task InscriptionsFabriqueesAsync(string cn, string cxEdi, SqlConnection edi, SqlConnection bg, Action<bool, string> exiger)
    {
        string Requerant(string numero) => Fixe("10", InscriptionsRecues.ChampsRequerant, ("IdentifiantRequerant", numero), ("RaisonSoc1", "BAIL EXEMPLE"), ("NumVoie", "1"), ("TypeVoie", "AVEN"), ("NomVoie", "DES ESSAIS"),
            ("CodePostal", "38000"), ("BureauDistributeur", "GRENOBLE"), ("DateDerniereModification", "20260101"));
        string Ligne(string requerant, string lot, string numero, string type, params (string, string)[] plus) => Fixe("50", InscriptionsRecues.ChampsInscription, [("NumRequerant", requerant), ("NumLot", lot), ("NumPublication", numero),
            ("CodeGreffe", Greffe), ("NumDebiteur", "D1"), ("StatutDebiteur", "S"), ("RaisonSoc1", "SOCIETE FICTIVE"), ("CodePostal", "38000"), ("BureauDistributeur", "GRENOBLE"), ("NomVoie", "DU BANC"), ("TypeVoie", "AVEN"),
            ("TypePublicite", type), ("Montant", "1234567"), ("Devise", "EUR"), ("DateFinContrat", "20310131"), ("DescriptionBien", "UN BIEN"), .. plus]);
        byte[] Fichier(params string[] lignes) => FluxSortants.Ansi.GetBytes(string.Join("\r\n", lignes.Prepend(("01" + "PUBLICITES".PadRight(25) + "20260210").PadRight(2560)).Append("99".PadRight(2560))) + "\r\n");
        var numeros = new DistributeurNumeros();
        Task<(bool Pris, IReadOnlyList<string> Messages)> Recevoir(byte[] f, string nom) => InscriptionsRecues.RecevoirAsync(edi, InscriptionsRecues.CodeMasse, nom, f, null, [Greffe], DateTime.Now, default);
        Task<IReadOnlyList<string>> Integrer() => InscriptionsRecues.IntegrerAsync(edi, bg, InscriptionsRecues.CodeMasse, Greffe, numeros, () => new DateTime(2026, 2, 10, 8, 0, 0), default);

        var bon = Fichier(Requerant("R1"), Ligne("R1", "9001", "101", "08"), Ligne("R1", "9001", "102", "08", ("StatutDebiteur", "A"), ("RaisonSoc1", "FICTIF"), ("RaisonSoc2", "Jeanne"), ("LibelleFormeJuri", "Madame")), Ligne("R1", "9002", "103", "01"));
        var recu = await Recevoir(bon, "bon.rcv");
        var erreurs = await Integrer();
        var lus = string.Join(" ; ", (await Lignes(cn, "SELECT l.IMLOT_NUMERO_EDI l, i.IMINS_NUMERO_EDI n, i.IMINS_TYPE_INSCRIPTION t, CONVERT(varchar(20), i.IMINS_MONTANT_TOTAL) m, d.IMDEB_CIVILITE c, ISNULL(d.IMDEB_DENOMINATION, d.IMDEB_DESIGNATION) d, CONVERT(int, i.IMINS_COMMENTAIRE_PUBLIABLE) p FROM v2.EDI_IM_INSCRIPTION i JOIN v2.EDI_IM_LOT l ON l.IMLOT_ID_IMLOT = i.IMINS_ID_IMLOT JOIN v2.EDI_IM_DEBITEUR d ON d.IMDEB_ID_IMINS = i.IMINS_ID_IMINS ORDER BY i.IMINS_NUMERO_EDI"))
            .Select(l => string.Join("/", l.Values)));
        exiger(recu.Pris && erreurs.Count == 0 && lus == "E9001/101/C/12345.67/PM/SOCIETE FICTIVE/0 ; E9001/102/C/12345.67/MME/FICTIF Jeanne/0 ; E9002/103/S/12345.67/PM/SOCIETE FICTIVE/1",
            $"inscriptions fabriquées : deux lots, une société, une personne, une sécurité sociale au commentaire publiable ({lus}) {string.Join(" | ", erreurs.Take(2))}");
        var second = await Recevoir(bon, "encore.rcv");
        var repris = await Recevoir([.. bon, (byte)'\n'], "un octet de plus.rcv");
        await Integrer();
        exiger(!second.Pris && repris.Pris && await Combien(cn, "v2.EDI_IM_INSCRIPTION") == 3 && await Combien(cn, "v2.EDI_IM_LOT") == 2 && await Combien(cn, "v2.EDI_IM_CREANCIER") == 1, "inscriptions fabriquées : le même fichier est refusé, le même contenu renommé n'ajoute rien");
        // Un créancier inconnu : la ligne en erreur, sa voisine écrite.
        await Recevoir(Fichier(Requerant("R1"), Ligne("R9", "9003", "104", "08"), Ligne("R1", "9004", "105", "08")), "inconnu.rcv");
        erreurs = await Integrer();
        exiger(erreurs.Count == 1 && erreurs[0].Contains("R9") && await Combien(cn, "v2.EDI_IM_INSCRIPTION WHERE IMINS_NUMERO_EDI = '105'") == 1 && await Combien(cn, "v2.EDI_IM_INSCRIPTION WHERE IMINS_NUMERO_EDI = '104'") == 0,
            $"inscriptions fabriquées : créancier inconnu refusé et dit, sa voisine est écrite ({string.Join(" | ", erreurs)})");
        var illisible = await Recevoir("ceci n'est pas un fichier d'inscriptions"u8.ToArray(), "faux.rcv");
        exiger(!illisible.Pris && illisible.Messages.Count == 1 && await Combien(cxEdi, "edi.FluxEntrant WHERE Etat = 1") == 0, $"inscriptions fabriquées : un fichier illisible est refusé avec son motif ({string.Join(" | ", illisible.Messages)})");
    }

    private static async Task ChiffresFabriquesAsync(string cxEdi, string cn, SqlConnection edi, SqlConnection bg, Action<bool, string> exiger)
    {
        await Jouer(cn, """
            ALTER TABLE rcs.Depot NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.ActeDepose NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Dossier NOCHECK CONSTRAINT ALL; ALTER TABLE rcs.Exercice NOCHECK CONSTRAINT ALL;
            IF NOT EXISTS (SELECT 1 FROM rcs.CategorieDepot WHERE Code = 'B') INSERT INTO rcs.CategorieDepot (Code, Libelle, EstActif, EstComptesAnnuels) VALUES ('B', 'Comptes annuels', 1, 1);
            """);
        await PoserAsync(cn, "rcs.Dossier", "Id, NumeroGestion, Siren, Genre", "1, '2020B00001', '111111111', 'Rcs'");
        foreach (var (id, cloture) in new[] { (1, "20251231"), (2, "20241231") }) await PoserAsync(cn, "rcs.Exercice", "Id, IdDossier, DateCloture", $"{id}, 1, '{cloture}'");
        await PoserAsync(cn, "rcs.Depot", "Id, NumeroDepot, DateDepot, CategorieDepot, IdExercice", "1, 'B2026/000011', '20260105', 'B', 1");
        await PoserAsync(cn, "rcs.Depot", "Id, NumeroDepot, DateDepot, CategorieDepot, IdExercice", "2, 'B2025/000012', '20250105', 'B', 2");
        await PoserAsync(cn, "rcs.ActeDepose", "Id, IdDepot, Ordre, TypeActe", "1, 1, 1, 'BILA'");
        await PoserAsync(cn, "rcs.ActeDepose", "Id, IdDepot, Ordre, TypeActe", "2, 2, 1, 'BILA'");
        // Un bilan simplifié : « 1 » le bilan, « 2 » la dénomination, « 3 » l'adresse, « 4 » les montants ; un négatif porte son signe sur son dernier chiffre (« 15J » = -151).
        string Bilan(string cloture, string chrono, string motif, string type = "S", string siret = "11111111100011", string gestion = "2020B00001")
            => (siret + cloture + "1" + "0001" + Greffe + chrono + gestion + "0" + "0000" + "20231231" + "12" + "12" + "20260120" + motif + type + "EUR" + "O" + "0").PadRight(90);
        string Tete(char genre, string texte) => ("11111111100011" + "20251231" + genre + texte).PadRight(90);
        string Montant(string page, string poste, params string[] colonnes) => Tete('4', page + poste + string.Concat(Enumerable.Range(0, 4).Select(i => (i < colonnes.Length ? colonnes[i] : "").PadLeft(15, '0'))));
        byte[] Fichier(params string[] lignes) => Encoding.Latin1.GetBytes(string.Join("\r\n", lignes) + "\r\n");
        async Task<string> Etat() => string.Join(" ; ", (await Lignes(cxEdi, "SELECT Etat e, Reference r, Erreur m FROM edi.FluxEntrant WHERE CodeEdi = 'CHIFFRES_CLES' ORDER BY Id")).Select(l => $"{l["e"]}"));
        var bon = Fichier(Bilan("20251231", "000011", "00"), Tete('2', "SOCIETE FICTIVE"), Montant("02", "210", "1000"), Montant("02", "214", "500"), Montant("01", "110", "9000"), Montant("01", "136", "0", "0", "15J"), Montant("02", "376", "7"),
            Bilan("20241231", "000012", "07"), Bilan("20230630", "000099", "00"), Bilan("20251231", "000011", "00", "K"), Bilan("20251231", "000011", "00") + "TROP LONGUE");
        var (pris, _) = await ChiffresClesRecus.RecevoirAsync(edi, "BILINTERGRF_X", bon, null, [Greffe], DateTime.Now, default);
        var erreurs = await ChiffresClesRecus.IntegrerAsync(edi, bg, Greffe, () => new DateTime(2026, 2, 1, 6, 0, 0), default);
        var e = (await Lignes(cn, "SELECT CONVERT(int, ChiffreAffaires) c, CONVERT(int, TotalActif) a, CONVERT(int, Resultat) r, NombreSalaries n, DureeBilan d, Monnaie m FROM rcs.Exercice WHERE Id = 1")).Single();
        var actes = string.Join(" ", (await Lignes(cn, "SELECT CodeRejetBilan c, FormePiece f FROM rcs.ActeDepose ORDER BY Id")).Select(l => $"[{l["c"]}/{l["f"]}]"));
        exiger(pris && string.Join("/", e.Values) == "1500/9000/-151/7/12/EUR" && actes == "[/B33] [7/]", $"chiffres clés fabriqués : chiffres posés ({string.Join("/", e.Values)}), bilan illisible marqué « 7 » sur son acte ({actes})");
        exiger(erreurs.Count == 1 && erreurs[0].Contains("Aucun exercice du dossier n°2020B00001") && erreurs[0].Contains("Correction : AMITEL") && await Etat() == "2 ; 2 ; 7 ; 0",
            $"chiffres clés fabriqués : exercice absent en erreur, bilan consolidé annulé ({await Etat()}) {string.Join(" | ", erreurs)}");
        await ChiffresClesRecus.RecevoirAsync(edi, "BILINTERGRF_Y", Fichier(Bilan("20251231", "000011", "00"), Montant("02", "210", "2000"), Montant("01", "110", "9002")), null, [Greffe], DateTime.Now, default);
        await ChiffresClesRecus.IntegrerAsync(edi, bg, Greffe, () => new DateTime(2026, 2, 2, 6, 0, 0), default);
        var reference = (string)(await Lignes(cxEdi, "SELECT TOP (1) Reference r FROM edi.FluxEntrant WHERE CodeEdi = 'CHIFFRES_CLES' ORDER BY Id DESC")).Single()["r"]!;
        exiger(reference.EndsWith("Update=true (3 chiffres clés : Chiffre d'affaire, Nombre de salariés, Résultat)", StringComparison.Ordinal), $"chiffres clés fabriqués : une seconde saisie dit ce qu'elle change, un écart de 2 euros n'en est pas un ({reference[(reference.IndexOf("Update", StringComparison.Ordinal))..]})");
        var courte = await ChiffresClesRecus.RecevoirAsync(edi, "BILINTERGRF_Z", Fichier(Bilan("20251231", "000011", "00"), Tete('4', "ligne courte").TrimEnd()), null, [Greffe], DateTime.Now, default);
        exiger(courte.Pris && courte.Messages.Count == 1 && courte.Messages[0].Contains("n'a pas le bon nombre de caractères"), "chiffres clés fabriqués : une ligne mal formée met son bilan en erreur, pas le fichier");
    }

    /// <summary>Une ligne du modèle neuf : ses colonnes utiles, et une valeur neutre dans chaque colonne obligatoire.</summary>
    private static Task PoserAsync(string cn, string table, string colonnes, string valeurs) => Jouer(cn, $"""
            DECLARE @c nvarchar(max) = N'', @v nvarchar(max) = N'';
            SELECT @c += ', ' + QUOTENAME(c.name), @v += CASE WHEN t.name IN ('bit', 'int', 'smallint', 'tinyint', 'decimal', 'money') THEN ', 0' WHEN t.name LIKE '%date%' THEN ', ''20260101''' ELSE ', N''X''' END
            FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID('{table}') AND c.is_nullable = 0 AND c.default_object_id = 0 AND c.is_computed = 0 AND c.is_identity = 0
                AND c.name NOT IN (SELECT LTRIM(value) FROM STRING_SPLIT('{colonnes}', ','));
            DECLARE @i bit = CASE WHEN EXISTS (SELECT 1 FROM sys.identity_columns WHERE object_id = OBJECT_ID('{table}')) THEN 1 ELSE 0 END;
            DECLARE @s nvarchar(max) = CASE @i WHEN 1 THEN 'SET IDENTITY_INSERT {table} ON; ' ELSE '' END + 'INSERT INTO {table} ({colonnes}' + @c + ') VALUES ({valeurs.Replace("'", "''")}' + @v + ');';
            EXEC(@s);
            """);

    /// <summary>Un dépôt d'actes : ses pièces par nature, une qualification oubliée, un acte dont l'agent a changé la nature.</summary>
    private static async Task ArchivageFabriqueAsync(string cn, SqlConnection bg, Action<bool, string> exiger)
    {
        await Jouer(cn, """
            CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY, GDRG_NUM_DOCUMENT varchar(50), GDRG_GUID_VIDIGED uniqueidentifier, GDRG_BASE_VIDIGED varchar(20), GDRG_EXTENSION varchar(10), GDRG_NOM_FICHIER varchar(255),
                GDRG_FICHIER varbinary(max), GDRG_FICHIER_PDF varbinary(max), GDRG_DATE_FICHIER_PDF datetime, GDRG_REFERENCE varchar(100), GDRG_LOGIN_NT_ARCHIVAGE varchar(35), GDRG_DATE_ARCHIVAGE datetime);
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int, DMND_ETAT_DEMANDE varchar(2), DMND_ID_ACTRC int);
            CREATE TABLE v2.DEMAT_DAS (DMTDAS_ID_DMTDAS int, DMTDAS_ID_DMND int, DMTDAS_ARCHIVAGE_ETAT varchar(2), DMTDAS_DATE_ARCHIVAGE datetime, DMTDAS_NUMERO_NATIONAL_INPI varchar(20));
            CREATE TABLE v2.DEMAT_CREFO_PJ (DMCOPJ_ID_DMCOPJ int, DMCOPJ_ID_DMTDAS int, DMCOPJ_ID_DMTLCF int, DMCOPJ_TYPE_PJ_CREFO varchar(20), DMCOPJ_NUM_ORDRE int, DMCOPJ_NOM_FICHIER varchar(255), DMCOPJ_GUID_GED_RIG uniqueidentifier, DMCOPJ_SUPPRIME bit);
            CREATE TABLE v2.TYPE_PJ_CREFO (R_TYPEPJCREF_VALEUR varchar(20), R_TYPEPJCREF_CATEG_PJ varchar(20), R_TYPEPJCREF_ABREGE_PIECE varchar(10), R_TYPEPJCREF_NUM_ORDRE int);
            INSERT INTO v2.TYPE_PJ_CREFO VALUES ('PV', '2-ACTE', 'PVAG', 1), ('STATUTS', '2-ACTE', 'STAT', 2), ('ID', '3-JUSTIF', NULL, 1), ('A-QUALIFIER', '9', NULL, 9);
            INSERT INTO v2.DEMANDE VALUES (1, 'V', 1), (2, 'V', 2), (3, 'Q', 3);
            INSERT INTO v2.DEMAT_DAS VALUES (1, 1, '1', NULL, 'J1'), (2, 2, '1', NULL, 'J2'), (3, 3, '1', NULL, 'J3');
            INSERT INTO v2.DEMAT_CREFO_PJ VALUES (1, 1, NULL, 'PV', 1, 'pv.pdf', NULL, 0), (2, 1, NULL, 'STATUTS', 2, 'statuts.pdf', NULL, 0), (3, 1, NULL, 'ID', 3, 'id.pdf', NULL, 0), (4, 1, NULL, 'PV', 4, 'retiree.pdf', NULL, 1),
                (5, 2, NULL, 'A-QUALIFIER', 1, 'x.pdf', NULL, 0), (6, 3, NULL, 'PV', 1, 'pv.pdf', NULL, 0);
            DELETE FROM rcs.ActeDepose; DELETE FROM rcs.Depot;
            """);
        await Jouer(cn, "ALTER TABLE rcs.Action NOCHECK CONSTRAINT ALL");
        foreach (var n in new[] { 1, 2, 3 })
        {
            await PoserAsync(cn, "rcs.Depot", "Id, NumeroDepot, DateDepot, CategorieDepot", $"{n}, 'A2026/{n}', '20260105', 'B'");
            await PoserAsync(cn, "rcs.Action", "Id, IdDossier, IdDepot", $"{n}, 1, {n}");
            await PoserAsync(cn, "rcs.ActeDepose", "Id, IdDepot, Ordre, TypeActe", $"{n}0, {n}, 1, 'PVAG'");
            await PoserAsync(cn, "rcs.ActeDepose", "Id, IdDepot, Ordre, TypeActe", $"{n}1, {n}, 2, 'DGER'");
        }
        var pieces = Path.Combine(Path.GetTempPath(), $"rigv3-archivage-{Guid.NewGuid():N}");
        try
        {
            string Dossier(int id) => Directory.CreateDirectory(Path.Combine(pieces, Greffe, DematActes.Code, id.ToString("D10", CultureInfo.InvariantCulture))).FullName;
            foreach (var (nom, pages) in new[] { ("pv.pdf", 2), ("statuts.pdf", 3), ("id.pdf", 4) }) File.WriteAllBytes(Path.Combine(Dossier(1), nom), Blanc(pages, pages));
            File.WriteAllBytes(Path.Combine(Dossier(2), "x.pdf"), Blanc(1, 1));
            var erreurs = await Archiver(bg, ArchivageDepotsRecus.Actes, pieces);
            var actes = string.Join(" ", (await Lignes(cn, "SELECT NombrePages p FROM rcs.ActeDepose ORDER BY Id")).Select(l => l["p"] ?? "-"));
            var etats = string.Join(" ", (await Lignes(cn, "SELECT DMTDAS_ARCHIVAGE_ETAT e FROM v2.DEMAT_DAS ORDER BY DMTDAS_ID_DMTDAS")).Select(l => l["e"]));
            exiger(erreurs.Count == 1 && erreurs[0].Contains("A-QUALIFIER") && etats == "2 6 1" && actes == "3 4 - - - -" && await Combien(cn, "rcs.Depot WHERE NombrePages = 4 AND GuidBordereauMandataire IS NOT NULL") == 1,
                $"archivage fabriqué : chaque acte sa pièce avec sa page de garde (dont celui que l'agent a renommé), les autres sur le dépôt ; pièce à qualifier refusée, demande non validée laissée (états {etats}, pages {actes})");
        }
        finally { if (Directory.Exists(pieces)) Directory.Delete(pieces, true); }
    }

    /// <summary>Le service du Trésor joué par une doublure locale : une publication neuve, la même encore, un registre illisible, puis une nouvelle.</summary>
    private static async Task GelAvoirsAsync(string cxEdi, SqlConnection edi, Action<bool, string> exiger)
    {
        var ecoute = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        ecoute.Start();
        var port = ((System.Net.IPEndPoint)ecoute.LocalEndpoint).Port;
        ecoute.Stop();
        using var service = new System.Net.HttpListener();
        service.Prefixes.Add($"http://127.0.0.1:{port}/");
        service.Start();
        var (date, registre, telecharges) = ("\"2026-01-30T11:42:02.123\"", """{"Publications":{"DatePublication":"x","PublicationDetail":[{"IdRegistre":1},{"IdRegistre":2}]}}""", 0);
        var sert = Task.Run(async () =>
        {
            while (service.IsListening)
            {
                System.Net.HttpListenerContext c;
                try { c = await service.GetContextAsync(); } catch (Exception e) when (e is System.Net.HttpListenerException or ObjectDisposedException) { return; }
                if (c.Request.Url!.AbsolutePath == "/registre") telecharges++;
                var octets = Encoding.UTF8.GetBytes(c.Request.Url.AbsolutePath == "/date" ? date : registre);
                await c.Response.OutputStream.WriteAsync(octets);
                c.Response.Close();
            }
        });
        Task<string?> Passer() => EchangeGelAvoirs.TelechargerAsync(edi, Greffe, $"http://127.0.0.1:{port}/date", $"http://127.0.0.1:{port}/registre", "essai", () => DateTime.Now, default);
        async Task<string> Dernier() => (string)(await Lignes(cxEdi, "SELECT TOP (1) CONCAT(Etat, '|', Reference) r FROM edi.FluxEntrant WHERE CodeEdi = 'GEL_AVOIRS' ORDER BY Id DESC")).Single()["r"]!;
        var premier = await Passer();
        var garde = await Dernier();
        await Passer();
        exiger(premier is null && garde == "2|DatePublication=30/01/2026 11:42:02;Publications=2" && telecharges == 1, $"gel des avoirs : registre gardé avec sa date et ses publications, rien de neuf ne se retélécharge pas ({garde})");
        (date, registre) = ("2026-02-13T10:00:00", "pas du json");
        var casse = await Passer();
        registre = """{"Publications":{"PublicationDetail":[{"IdRegistre":1}]}}""";
        var repris = await Passer();
        exiger(casse is not null && casse.Contains("registre du gel des avoirs n'a pas pu") && repris is null && await Dernier() == "2|DatePublication=13/02/2026 10:00:00;Publications=1", "gel des avoirs : un registre illisible est dit et n'efface rien, la publication est reprise au passage suivant");
        service.Stop();
        await sert;
    }

    /// <summary>Les échanges de ce lot, sans un réglage : aucun greffe actif, rien n'est dû, rien n'est écrit.</summary>
    private static async Task EteintsAsync(string cxEdi, string cn, Action<bool, string> exiger)
    {
        var vide = new ConfigurationBuilder().Build();
        var (baseRig, supervision) = (new BaseRig(cxEdi), new ReglagesSupervision());
        var (catalogue, journal) = (new CatalogueGreffes(baseRig, vide), new JournalErreurs(baseRig, Microsoft.Extensions.Logging.Abstractions.NullLogger<JournalErreurs>.Instance));
        EchangePlanifie[] echanges = [new EchangeInscriptions(catalogue, baseRig, new DistributeurNumeros(), journal, supervision, vide), new EchangeArchivageDepots(catalogue, baseRig, journal, supervision, vide),
            new EchangeChiffresCles(catalogue, baseRig, journal, supervision, vide), new EchangeGelAvoirs(catalogue, baseRig, journal, supervision, vide)];
        var avant = await Combien(cxEdi, "edi.FluxEntrant");
        foreach (var e in echanges) await e.TraiterAsync(new ElementFile(1, e.Nom, Greffe, "integrer", 0), default);
        exiger(echanges.All(e => !e.EstActif(Greffe)) && await Combien(cxEdi, "edi.FluxEntrant") == avant, "éteints par défaut : inscriptions, archivage, chiffres clés et gel des avoirs, aucun greffe actif sans réglage");
    }
}
